using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Photon.Pun;
using Photon.Realtime;
using Apocrife.Core;
using DungeonKit;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Состояние забега в данж: точка возврата, сид/состояние забега, головоломки,
    /// финальное голосование и переходы. В онлайне состояние хост-авторитетно
    /// синхронизируется через OnlineWorldSync/OnlineDataChannel (Photon PUN2).
    /// </summary>
    public class DungeonRunState : MonoBehaviour
    {
        public const int ObjectivesTotal = 3;
        public const int SolvedAllMask = 7; // биты 0 и 1 — печати, бит 2 — комната рычагов

        private static DungeonRunState _instance;

        public static DungeonRunState Instance
        {
            get { return Ensure(); }
        }

        [Header("Точка возврата в обычный мир")]
        public bool HasReturnPoint;
        public string ReturnScene = "";
        public Vector3 ReturnPosition;
        public Vector3 ReturnRotation;

        [Header("Текущий забег")]
        public int RunId;
        public int Seed;
        public int SolvedMask;
        public int LeverProgress;
        /// <summary>Биты нажатых в текущей попытке рычагов (бит 0 — рычаг 1).</summary>
        public int LeverPressedMask;
        /// <summary>Порядок нажатий в текущей попытке, например "2,1,3".</summary>
        public string LeverPressedSequence = "";
        /// <summary>Показана ошибка порядка; сброс через пару секунд.</summary>
        public bool LeverError;
        /// <summary>Забег завершён выбором «Вернуться в обычный мир»: следующий вход создаст новый.</summary>
        public bool RunCompleted;
        public bool IsRunStateReady;
        public string LocalVote = "";
        public string LastVotePayload = "";

        public int SolvedCount
        {
            get
            {
                int count = 0;
                if ((SolvedMask & 1) != 0) count++;
                if ((SolvedMask & 2) != 0) count++;
                if ((SolvedMask & 4) != 0) count++;
                return count;
            }
        }

        public bool FinalUnlocked { get { return (SolvedMask & SolvedAllMask) == SolvedAllMask; } }
        public bool IsVoteOpen { get { return _voteOpen; } }

        private bool _offlineNewRunPending;
        private bool _hostFreshRunPrepared;
        private DungeonGenerator _pendingGenerator;
        private float _pendingBuildTimer;
        private bool _builtCurrentScene;

        private bool _voteOpen;
        private int _voteRunId;
        private int _resolvedRunId;
        private readonly Dictionary<int, string> _votes = new Dictionary<int, string>();
        private float _voteCheckTimer;

        private float _leverResetTimer;

        private bool _transitionStarted;
        private bool _pendingOfflineReturnApply;
        private string _pendingOfflineReturnScene = "";
        private Vector3 _pendingOfflineReturnPos;
        private Vector3 _pendingOfflineReturnRot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            Ensure();
        }

        public static DungeonRunState Ensure()
        {
            if (_instance != null) return _instance;

            GameObject go = new GameObject("DungeonRunState");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            _instance = go.AddComponent<DungeonRunState>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            if (Application.isPlaying) DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this) _instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;

            _pendingGenerator = null;
            _builtCurrentScene = false;
            _pendingBuildTimer = 0f;
            DungeonExitUI.CloseIfOpen();

            if (scene.name == "Dungeon")
            {
                LocalVote = "";
                LastVotePayload = "";
                _transitionStarted = false;
                _voteOpen = false;
                _votes.Clear();

                if (!OnlineSession.IsOnline)
                {
                    // Новый забег — только если забега ещё нет, он завершён выбором
                    // «Вернуться в обычный мир» или запущен через «Продолжить исследовать».
                    // Простой выход через решётку сохраняет текущий забег.
                    if (_offlineNewRunPending || RunCompleted || RunId == 0 || Seed == 0)
                    {
                        RunId++;
                        Seed = 0;
                        SolvedMask = 0;
                        LeverProgress = 0;
                        ClearLeverAttempt();
                        LeverError = false;
                        _leverResetTimer = 0f;
                        RunCompleted = false;
                    }
                    _offlineNewRunPending = false;
                    IsRunStateReady = true;
                }
                else if (OnlineSession.IsHost)
                {
                    if (_hostFreshRunPrepared)
                    {
                        IsRunStateReady = true;
                    }
                    else
                    {
                        IsRunStateReady = Seed != 0 && !RunCompleted;
                    }
                }
                else
                {
                    IsRunStateReady = false;
                    OnlineWorldSync.SendDungeonRequest("run_state_req", "");
                }
            }
            else
            {
                // Выход в главное меню в офлайне — начинаем следующую игру с чистого забега.
                if (!OnlineSession.IsOnline && scene.name == "MainMenu")
                    ResetForNewSession();

                if (_pendingOfflineReturnApply && !OnlineSession.IsOnline &&
                    scene.name == _pendingOfflineReturnScene)
                {
                    StartCoroutine(ApplyOfflineReturnPosition());
                }
            }
        }

        // ------------------------------------------------------------------ вход / возврат

        /// <summary>Запомнить сцену и позицию персонажа перед входом в Dungeon.</summary>
        public void CaptureEntryPoint()
        {
            Scene sc = SceneManager.GetActiveScene();
            if (sc.name == "Dungeon") return;

            Transform player = PlayerLookup.Find();
            if (player == null && OnlineSession.IsOnline && OnlineSession.LocalPlayer != null)
                player = OnlineSession.LocalPlayer.transform;

            if (player == null)
            {
                Debug.LogWarning("[DungeonRunState] Не найден персонаж для запоминания точки входа.");
                return;
            }

            ReturnScene = sc.name;
            ReturnPosition = player.position;
            ReturnRotation = player.eulerAngles;
            HasReturnPoint = true;
        }

        /// <summary>Вернуть локального игрока в его точку входа (обычный мир).</summary>
        public bool ReturnToWorldLocal()
        {
            if (!HasReturnPoint || string.IsNullOrEmpty(ReturnScene))
            {
                Debug.LogWarning("[DungeonRunState] Точка возврата не сохранена.");
                DungeonExitUI.ShowMessage("Точка возврата не сохранена");
                return false;
            }

            DungeonExitUI.CloseIfOpen();

            if (OnlineSession.IsOnline)
            {
                OnlineWorldSync.RequestSceneChangeAt(ReturnScene, ReturnPosition, ReturnRotation);
                return true;
            }

            if (PersistentObject.Instance != null)
            {
                PersistentObject.Instance.LoadSceneAt(ReturnScene, ReturnPosition, ReturnRotation);
                return true;
            }

            _pendingOfflineReturnApply = true;
            _pendingOfflineReturnScene = ReturnScene;
            _pendingOfflineReturnPos = ReturnPosition;
            _pendingOfflineReturnRot = ReturnRotation;
            SceneManager.LoadScene(ReturnScene);
            return true;
        }

        private IEnumerator ApplyOfflineReturnPosition()
        {
            yield return null;
            yield return null;

            Transform player = PlayerLookup.Find();
            if (player == null && UniversalCharacterMeshCustomizer.Instance != null)
                player = UniversalCharacterMeshCustomizer.Instance.transform;

            if (player != null)
            {
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.position = _pendingOfflineReturnPos;
                player.rotation = Quaternion.Euler(_pendingOfflineReturnRot);
                if (cc != null) cc.enabled = true;
            }

            _pendingOfflineReturnApply = false;
        }

        // ------------------------------------------------------------------ запуск данжа / сборка

        /// <summary>Вызывается DungeonGenerator.Start() при buildOnStart.</summary>
        public void BeginDungeonBuild(DungeonGenerator generator)
        {
            if (generator == null) return;

            _pendingGenerator = generator;
            _builtCurrentScene = false;
            _pendingBuildTimer = 0f;

            if (!OnlineSession.IsOnline)
            {
                _pendingGenerator = null;
                _builtCurrentScene = true;

                // Если забег продолжается (ранний выход через решётку), строим ту же карту.
                if (Seed != 0)
                {
                    generator.BuildWithSeed(Seed);
                }
                else
                {
                    generator.Build();
                    Seed = generator.ActualSeed;
                }

                IsRunStateReady = true;
                return;
            }

            if (OnlineSession.IsHost)
            {
                if (_hostFreshRunPrepared)
                {
                    _hostFreshRunPrepared = false;
                    IsRunStateReady = true;
                }
                else if (RunId == 0 || Seed == 0 || RunCompleted)
                {
                    // Новый забег создаётся, только если его ещё нет или предыдущий
                    // был завершён выбором «Вернуться в обычный мир».
                    // Вход хоста в уже идущий забег второго игрока не пересоздаёт данж.
                    HostCreateNewRun(true);
                }
                else
                {
                    IsRunStateReady = true;
                }

                TryBuildPending();
            }
            else
            {
                IsRunStateReady = false;
                OnlineWorldSync.SendDungeonRequest("run_state_req", "");
            }
        }

        private void TryBuildPending()
        {
            if (_pendingGenerator == null || _builtCurrentScene) return;
            if (OnlineSession.IsOnline && !IsRunStateReady) return;

            DungeonGenerator gen = _pendingGenerator;
            _pendingGenerator = null;
            _builtCurrentScene = true;

            if (OnlineSession.IsOnline)
                gen.BuildWithSeed(Seed);
            else
            {
                gen.Build();
                Seed = gen.ActualSeed;
            }

            OnlineWorldSync.NotifySceneBuilt("Dungeon");
        }

        private void Update()
        {
            UpdateLeverReset();

            if (_pendingGenerator != null && !_builtCurrentScene)
            {
                _pendingBuildTimer += Time.unscaledDeltaTime;
                if (IsRunStateReady)
                {
                    TryBuildPending();
                }
                else if (_pendingBuildTimer > 6f)
                {
                    Debug.LogWarning("[DungeonRunState] Не получено состояние данжа от хоста — строю локально.");
                    if (RunId == 0) RunId = 1;
                    Seed = GenerateSeed();
                    SolvedMask = 0;
                    LeverProgress = 0;
                    IsRunStateReady = true;
                    TryBuildPending();
                }
            }

            if (OnlineSession.IsOnline && OnlineSession.IsHost && _voteOpen && _voteRunId == RunId)
            {
                _voteCheckTimer -= Time.unscaledDeltaTime;
                if (_voteCheckTimer <= 0f)
                {
                    _voteCheckTimer = 0.5f;
                    ReconcileVotes();
                    CheckVotesComplete();
                }
            }
        }

        // ------------------------------------------------------------------ головоломки (локально / хост)

        public bool IsSealSolved(int sealIndex)
        {
            if (sealIndex < 0 || sealIndex > 1) return false;
            return (SolvedMask & (1 << sealIndex)) != 0;
        }

        public void TryActivateSeal(int sealIndex)
        {
            if (sealIndex < 0 || sealIndex > 1) return;
            if ((SolvedMask & (1 << sealIndex)) != 0) return;

            if (!OnlineSession.IsOnline)
            {
                SolvedMask |= 1 << sealIndex;
                return;
            }

            if (OnlineSession.IsHost)
                HostSetSeal(sealIndex);
            else
                OnlineWorldSync.SendDungeonRequest("seal", sealIndex.ToString());
        }

        public bool PressLever(int leverIndex)
        {
            if (leverIndex < 1 || leverIndex > 3) return false;
            if ((SolvedMask & 4) != 0) return false;
            if (LeverError) return false;
            if (IsLeverPressed(leverIndex)) return false;

            if (!OnlineSession.IsOnline)
            {
                return ApplyLeverPress(leverIndex);
            }

            if (OnlineSession.IsHost)
            {
                HostPressLever(leverIndex);
                return true;
            }

            OnlineWorldSync.SendDungeonRequest("lever", leverIndex.ToString());
            return true;
        }

        /// <summary>Нажат ли рычаг в текущей попытке.</summary>
        public bool IsLeverPressed(int leverIndex)
        {
            if (leverIndex < 1 || leverIndex > 3) return false;
            return (LeverPressedMask & (1 << (leverIndex - 1))) != 0;
        }

        /// <summary>
        /// Нажать рычаг. Рычаги можно нажимать в любом порядке; когда нажаты все три,
        /// проверяется последовательность. При ошибке — сообщение на экран и сброс через пару секунд.
        /// </summary>
        private bool ApplyLeverPress(int leverIndex)
        {
            if (leverIndex < 1 || leverIndex > 3) return false;
            if ((SolvedMask & 4) != 0) return false;
            if (LeverError) return false;

            int bit = 1 << (leverIndex - 1);
            if ((LeverPressedMask & bit) != 0) return false; // уже нажат в этой попытке

            LeverPressedMask |= bit;
            LeverPressedSequence = string.IsNullOrEmpty(LeverPressedSequence)
                ? leverIndex.ToString()
                : LeverPressedSequence + "," + leverIndex;
            LeverProgress = CountPressedLevers();

            if (LeverPressedMask == 7)
            {
                int[] order = GetLeverOrder(Seed);
                if (SequenceMatchesOrder(order))
                {
                    SolvedMask |= 4;
                    ClearLeverAttempt();
                    LeverError = false;
                }
                else
                {
                    LeverError = true;
                    _leverResetTimer = 2f;
                    InteractionUI.ShowHint("Неверный порядок рычагов", 2f);
                }
            }

            return true;
        }

        private int CountPressedLevers()
        {
            int count = 0;
            for (int i = 0; i < 3; i++)
            {
                if ((LeverPressedMask & (1 << i)) != 0) count++;
            }
            return count;
        }

        private bool SequenceMatchesOrder(int[] order)
        {
            if (order == null || order.Length < 3) return false;
            if (string.IsNullOrEmpty(LeverPressedSequence)) return false;

            string[] parts = LeverPressedSequence.Split(',');
            if (parts.Length != 3) return false;

            for (int i = 0; i < 3; i++)
            {
                int value;
                if (!int.TryParse(parts[i], out value)) return false;
                if (value != order[i]) return false;
            }
            return true;
        }

        private void ClearLeverAttempt()
        {
            LeverPressedMask = 0;
            LeverPressedSequence = "";
            LeverProgress = 0;
        }

        private void UpdateLeverReset()
        {
            if (!LeverError) return;

            // Клиент ждёт сброс от хоста.
            if (OnlineSession.IsOnline && !OnlineSession.IsHost) return;

            _leverResetTimer -= Time.unscaledDeltaTime;
            if (_leverResetTimer > 0f) return;

            _leverResetTimer = 0f;
            LeverError = false;
            ClearLeverAttempt();

            if (OnlineSession.IsOnline && OnlineSession.IsHost)
                PublishRunStateHost();
        }

        private void HostSetSeal(int sealIndex)
        {
            if (!OnlineSession.IsOnline || !OnlineSession.IsHost) return;
            if ((SolvedMask & (1 << sealIndex)) != 0) return;
            SolvedMask |= 1 << sealIndex;
            PublishRunStateHost();
        }

        private void HostPressLever(int leverIndex)
        {
            if (!OnlineSession.IsOnline || !OnlineSession.IsHost) return;
            if ((SolvedMask & 4) != 0) return;
            if (!ApplyLeverPress(leverIndex)) return;
            PublishRunStateHost();
        }

        private void PublishRunStateHost()
        {
            if (!OnlineSession.IsOnline || !OnlineSession.IsHost) return;
            IsRunStateReady = true;
            OnlineWorldSync.PublishDungeonState(Snapshot());
        }

        public string Snapshot()
        {
            return RunId + "|" + Seed + "|" + SolvedMask + "|" + LeverProgress + "|" +
                   LeverPressedMask + "|" + (LeverPressedSequence ?? "") + "|" + (LeverError ? "1" : "0") +
                   "|" + (RunCompleted ? "1" : "0");
        }

        public void ApplyRunState(string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            string[] p = value.Split('|');
            if (p.Length < 4) return;

            int rid, seed, solved, progress;
            if (!int.TryParse(p[0], out rid) || !int.TryParse(p[1], out seed) ||
                !int.TryParse(p[2], out solved) || !int.TryParse(p[3], out progress))
                return;

            int pressedMask = 0;
            string sequence = "";
            bool leverError = false;
            bool runCompleted = false;
            if (p.Length >= 5) int.TryParse(p[4], out pressedMask);
            if (p.Length >= 6) sequence = p[5];
            if (p.Length >= 7) leverError = p[6] == "1";
            if (p.Length >= 8) runCompleted = p[7] == "1";

            bool errorJustShown = leverError && !LeverError;

            RunId = rid;
            Seed = seed;
            SolvedMask = solved;
            LeverProgress = Mathf.Clamp(progress, 0, 3);
            LeverPressedMask = pressedMask;
            LeverPressedSequence = sequence ?? "";
            LeverError = leverError;
            RunCompleted = runCompleted;
            IsRunStateReady = Seed != 0;

            if (errorJustShown)
                InteractionUI.ShowHint("Неверный порядок рычагов", 2f);

            if (_pendingGenerator != null)
                TryBuildPending();
        }

        public static void OnNetworkRunState(string value)
        {
            Ensure().ApplyRunState(value);
        }

        // ------------------------------------------------------------------ сид и порядок рычагов

        private static int GenerateSeed()
        {
            int s = UnityEngine.Random.Range(1, int.MaxValue);
            return s == 0 ? 1 : s;
        }

        /// <summary>Детерминированная перестановка 1..3 из сида (одинаковая у всех игроков).</summary>
        public static int[] GetLeverOrder(int seed)
        {
            int[] arr = { 1, 2, 3 };
            uint h = unchecked((uint)(seed * 397) ^ 0x5EED1234u);
            for (int i = arr.Length - 1; i > 0; i--)
            {
                h = unchecked(h * 1664525u + 1013904223u);
                int j = (int)(h % (uint)(i + 1));
                int tmp = arr[i];
                arr[i] = arr[j];
                arr[j] = tmp;
            }
            return arr;
        }

        // ------------------------------------------------------------------ хост: новый забег и запросы

        private void HostCreateNewRun(bool clearSceneState)
        {
            if (!OnlineSession.IsOnline || !OnlineSession.IsHost) return;

            RunId++;
            Seed = GenerateSeed();
            SolvedMask = 0;
            LeverProgress = 0;
            ClearLeverAttempt();
            LeverError = false;
            RunCompleted = false;
            _hostFreshRunPrepared = false;
            _leverResetTimer = 0f;
            LocalVote = "";
            LastVotePayload = "";
            _votes.Clear();
            _voteOpen = false;
            _voteRunId = RunId;
            _resolvedRunId = 0;

            if (clearSceneState)
                OnlineWorldSync.ClearDungeonSceneState();

            IsRunStateReady = true;
            OnlineWorldSync.PublishDungeonState(Snapshot());
        }

        private void HostPrepareNewRunForVote()
        {
            RunId++;
            Seed = GenerateSeed();
            SolvedMask = 0;
            LeverProgress = 0;
            ClearLeverAttempt();
            LeverError = false;
            RunCompleted = false;
            _leverResetTimer = 0f;
            LocalVote = "";
            LastVotePayload = "";
            _votes.Clear();
            _voteOpen = false;
            _voteRunId = RunId;
            _resolvedRunId = 0;
            _hostFreshRunPrepared = true;

            OnlineWorldSync.ClearDungeonSceneState();
            OnlineWorldSync.PublishDungeonState(Snapshot());
        }

        public static void HostHandleRequest(int sender, string type, string payload)
        {
            DungeonRunState inst = Ensure();
            if (!OnlineSession.IsOnline || !OnlineSession.IsHost) return;
            if (string.IsNullOrEmpty(type)) return;

            if (type == "run_state_req")
            {
                if (inst.RunId == 0 || inst.Seed == 0 || inst.RunCompleted)
                    inst.HostCreateNewRun(true);
                OnlineWorldSync.SendDungeonEventToActor(sender, "run_state", inst.Snapshot());
                if (inst._voteOpen && inst._voteRunId == inst.RunId)
                    OnlineWorldSync.SendDungeonEventToActor(sender, "vote_state", inst.BuildVoteStatePayload());
                return;
            }

            if (type == "seal")
            {
                int idx;
                if (int.TryParse(payload, out idx)) inst.HostSetSeal(idx);
                return;
            }

            if (type == "lever")
            {
                int idx;
                if (int.TryParse(payload, out idx)) inst.HostPressLever(idx);
                return;
            }

            if (type == "vote")
            {
                inst.HostHandleVote(sender, payload);
                return;
            }

            if (type == "vote_sync_req")
            {
                if (inst._voteOpen && inst._voteRunId == inst.RunId)
                    OnlineWorldSync.SendDungeonEventToActor(sender, "vote_state", inst.BuildVoteStatePayload());
                return;
            }
        }

        public static void OnNetworkEvent(int sender, string type, string payload)
        {
            DungeonRunState inst = Ensure();
            if (string.IsNullOrEmpty(type)) return;

            if (type == "run_state")
                inst.ApplyRunState(payload);
            else if (type == "vote_state")
                inst.ApplyVoteState(payload);
            else if (type == "vote_result")
                inst.ApplyVoteResultLocal(payload);
        }

        // ------------------------------------------------------------------ финал и голосование

        public void OpenAltar()
        {
            if (!FinalUnlocked)
            {
                DungeonExitUI.ShowMessage("Решено головоломок: " + SolvedCount + " из " + ObjectivesTotal);
                return;
            }

            DungeonExitUI.OpenAltar();

            if (!OnlineSession.IsOnline)
            {
                DungeonExitUI.UpdateVote("Выберите, что делать дальше", true, "");
                return;
            }

            if (OnlineSession.IsHost)
            {
                if (_voteOpen && _voteRunId == RunId)
                    ApplyVoteState(BuildVoteStatePayload());
                else
                    DungeonExitUI.UpdateVote("Выберите вариант для общего голосования", true, "");
            }
            else
            {
                OnlineWorldSync.SendDungeonRequest("vote_sync_req", "");
                if (!string.IsNullOrEmpty(LastVotePayload))
                    ApplyVoteState(LastVotePayload);
                else
                    DungeonExitUI.UpdateVote("Выберите вариант для общего голосования", true, "");
            }
        }

        public void SubmitVote(string choice)
        {
            if (string.IsNullOrEmpty(choice)) return;
            choice = choice.Trim().ToUpperInvariant();
            if (choice != "A" && choice != "B") return;
            if (!FinalUnlocked) return;

            if (!OnlineSession.IsOnline)
            {
                if (_transitionStarted) return;
                _transitionStarted = true;
                DungeonExitUI.ShowResult(false, choice, 0.9f, delegate { ExecuteTransition(choice); });
                return;
            }

            if (LocalVote == choice) return;
            LocalVote = choice;

            if (OnlineSession.IsHost)
                HostHandleVote(OnlineSession.LocalActor, choice);
            else
                OnlineWorldSync.SendDungeonRequest("vote", choice);
        }

        private List<Photon.Realtime.Player> GetEligibleVoters()
        {
            var result = new List<Photon.Realtime.Player>();
            if (!OnlineSession.IsOnline || !PhotonNetwork.InRoom) return result;

            Photon.Realtime.Player[] players = PhotonNetwork.PlayerList;
            for (int i = 0; i < players.Length; i++)
            {
                Photon.Realtime.Player p = players[i];
                if (p == null) continue;
                if (OnlineSession.GetPlayerScene(p) == "Dungeon")
                    result.Add(p);
            }
            return result;
        }

        private void HostHandleVote(int actor, string choice)
        {
            if (!OnlineSession.IsHost) return;
            choice = (choice ?? "").Trim().ToUpperInvariant();
            if (choice != "A" && choice != "B") return;
            if (_resolvedRunId == RunId) return;

            if (!_voteOpen || _voteRunId != RunId)
            {
                _voteOpen = true;
                _voteRunId = RunId;
                _votes.Clear();
            }

            if (_votes.ContainsKey(actor)) return;
            _votes[actor] = choice;

            BroadcastAndApplyVoteState();
            CheckVotesComplete();
        }

        private string BuildVoteStatePayload()
        {
            var eligible = GetEligibleVoters();
            var a = new List<string>();
            var b = new List<string>();
            var elig = new List<string>();

            for (int i = 0; i < eligible.Count; i++)
            {
                Photon.Realtime.Player p = eligible[i];
                if (p == null) continue;
                elig.Add(p.ActorNumber.ToString());

                string v;
                if (_votes.TryGetValue(p.ActorNumber, out v))
                {
                    if (v == "A") a.Add(p.ActorNumber.ToString());
                    else if (v == "B") b.Add(p.ActorNumber.ToString());
                }
            }

            return RunId + "|A:" + string.Join(",", a.ToArray()) +
                   "|B:" + string.Join(",", b.ToArray()) +
                   "|eligible:" + string.Join(",", elig.ToArray());
        }

        private void BroadcastAndApplyVoteState()
        {
            LastVotePayload = BuildVoteStatePayload();
            OnlineWorldSync.BroadcastDungeonEvent("vote_state", LastVotePayload);
            ApplyVoteState(LastVotePayload);
        }

        private void ApplyVoteState(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            string[] p = payload.Split('|');
            if (p.Length < 4) return;

            int rid;
            if (!int.TryParse(p[0], out rid) || rid != RunId) return;

            LastVotePayload = payload;

            if (SceneManager.GetActiveScene().name != "Dungeon")
                return;

            List<string> a = ParseActorList(p[1], "A:");
            List<string> b = ParseActorList(p[2], "B:");
            List<string> elig = ParseActorList(p[3], "eligible:");

            int localActor = OnlineSession.LocalActor;
            string localActorStr = localActor.ToString();
            bool eligible = elig.Contains(localActorStr);
            string voted = "";
            if (a.Contains(localActorStr)) voted = "A";
            else if (b.Contains(localActorStr)) voted = "B";

            int votedCount = 0;
            for (int i = 0; i < a.Count; i++) if (elig.Contains(a[i])) votedCount++;
            for (int i = 0; i < b.Count; i++) if (elig.Contains(b[i])) votedCount++;

            DungeonExitUI.EnsureOpenForVote();
            string status = "Голосование: A — " + a.Count + ", B — " + b.Count +
                            " (проголосовало " + votedCount + " из " + elig.Count + ")";
            bool canVote = eligible && string.IsNullOrEmpty(voted);
            DungeonExitUI.UpdateVote(status, canVote, voted);
        }

        private static List<string> ParseActorList(string part, string prefix)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(part)) return list;
            if (!string.IsNullOrEmpty(prefix) && part.StartsWith(prefix, StringComparison.Ordinal))
                part = part.Substring(prefix.Length);
            if (string.IsNullOrEmpty(part)) return list;
            string[] pieces = part.Split(',');
            for (int i = 0; i < pieces.Length; i++)
            {
                if (!string.IsNullOrEmpty(pieces[i])) list.Add(pieces[i]);
            }
            return list;
        }

        private void ReconcileVotes()
        {
            if (!OnlineSession.IsHost || !OnlineSession.IsOnline) return;
            var eligible = GetEligibleVoters();
            var eligibleIds = new HashSet<int>();
            for (int i = 0; i < eligible.Count; i++)
                if (eligible[i] != null) eligibleIds.Add(eligible[i].ActorNumber);

            bool changed = false;
            var keys = new List<int>(_votes.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                if (!eligibleIds.Contains(keys[i]))
                {
                    _votes.Remove(keys[i]);
                    changed = true;
                }
            }

            if (changed && _voteOpen) BroadcastAndApplyVoteState();
        }

        private void CheckVotesComplete()
        {
            if (!OnlineSession.IsHost || !OnlineSession.IsOnline || !_voteOpen) return;

            var eligible = GetEligibleVoters();
            if (eligible.Count == 0) return;

            for (int i = 0; i < eligible.Count; i++)
            {
                Photon.Realtime.Player p = eligible[i];
                if (p == null) continue;
                if (!_votes.ContainsKey(p.ActorNumber)) return;
            }

            ResolveVote();
        }

        private void ResolveVote()
        {
            if (!OnlineSession.IsHost || !OnlineSession.IsOnline || _resolvedRunId == RunId) return;

            var eligible = GetEligibleVoters();
            int countA = 0, countB = 0;
            for (int i = 0; i < eligible.Count; i++)
            {
                Photon.Realtime.Player p = eligible[i];
                if (p == null) continue;
                string v;
                if (!_votes.TryGetValue(p.ActorNumber, out v)) continue;
                if (v == "A") countA++;
                else if (v == "B") countB++;
            }

            bool tie = countA == countB;
            string choice;
            if (tie)
                choice = UnityEngine.Random.Range(0, 2) == 0 ? "A" : "B";
            else
                choice = countA > countB ? "A" : "B";

            _voteOpen = false;
            _voteRunId = RunId;

            if (choice == "A")
            {
                HostPrepareNewRunForVote();
            }
            else
            {
                _resolvedRunId = RunId;
                RunCompleted = true;
                PublishRunStateHost();
            }

            string result = RunId + "|" + choice + "|" + (tie ? "1" : "0") + "|" + Seed;
            OnlineWorldSync.BroadcastDungeonEvent("vote_result", result);
            ApplyVoteResultLocal(result);
        }

        private void ApplyVoteResultLocal(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            if (SceneManager.GetActiveScene().name != "Dungeon") return;

            string[] p = payload.Split('|');
            if (p.Length < 4) return;

            int rid, seed;
            if (!int.TryParse(p[0], out rid) || !int.TryParse(p[3], out seed)) return;
            string choice = p[1];
            bool tie = p[2] == "1";
            if (choice != "A" && choice != "B") return;

            if (choice == "A")
            {
                if (RunId != rid)
                {
                    // На клиенте новое состояние уже могло прийти через dungeonrun;
                    // на всякий случай применяем сид из результата.
                }
                RunId = rid;
                Seed = seed;
                SolvedMask = 0;
                LeverProgress = 0;
                ClearLeverAttempt();
                LeverError = false;
                RunCompleted = false;
                _leverResetTimer = 0f;
                IsRunStateReady = true;
            }
            else
            {
                RunCompleted = true;
            }
            LocalVote = choice;

            if (_transitionStarted) return;
            _transitionStarted = true;

            if (!OnlineSession.IsOnline)
                DungeonExitUI.ShowResult(tie, choice, 0.9f, delegate { ExecuteTransition(choice); });
            else
                DungeonExitUI.ShowResult(tie, choice, 1.8f, delegate { ExecuteTransition(choice); });
        }

        private void ExecuteTransition(string choice)
        {
            if (choice == "A")
            {
                if (!OnlineSession.IsOnline)
                {
                    _offlineNewRunPending = true;
                    LocalVote = "";
                    _transitionStarted = false;
                    SceneManager.LoadScene("Dungeon");
                }
                else
                {
                    OnlineWorldSync.RequestSceneChange("Dungeon", "");
                }
            }
            else if (choice == "B")
            {
                // Забег завершён выбором «Вернуться в обычный мир»:
                // следующий вход в данж (любым игроком первым) создаст новый забег.
                RunCompleted = true;
                ReturnToWorldLocal();
            }
        }

        // ------------------------------------------------------------------ утилиты

        /// <summary>Сбросить забег при старте новой сессии или выходе в главное меню.</summary>
        public void ResetForNewSession()
        {
            RunId = 0;
            Seed = 0;
            SolvedMask = 0;
            LeverProgress = 0;
            ClearLeverAttempt();
            LeverError = false;
            _leverResetTimer = 0f;
            RunCompleted = false;
            IsRunStateReady = false;
            LocalVote = "";
            LastVotePayload = "";
            _votes.Clear();
            _voteOpen = false;
            _voteRunId = 0;
            _resolvedRunId = 0;
            _transitionStarted = false;
            _hostFreshRunPrepared = false;
            _offlineNewRunPending = false;
            _pendingGenerator = null;
            _builtCurrentScene = false;
            _pendingBuildTimer = 0f;
            _pendingOfflineReturnApply = false;
        }

        public string GetProgressText()
        {
            return "Головоломки: " + SolvedCount + "/" + ObjectivesTotal;
        }
    }
}
