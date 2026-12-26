using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Apocrife.Inventory;
using Apocrife.Interaction;
using Apocrife.Crafting;
using Apocrife.CarAssembly;

/// <summary>
/// Сетевой мир онлайн-сессии:
///  - спавн локального игрока в игровых сценах (PhotonNetwork.Instantiate),
///  - индивидуальные переходы между сценами (у каждого игрока своя локация),
///  - общие сиды генерации сцен и состояние объектов мира (хост-авторитетно),
///  - сохранение/загрузка мира хостом (сцена, позиции и инвентари всех игроков, состояние мира),
///  - синхронизация подбора предметов, дверей, сундуков и факелов.
/// </summary>
public class OnlineWorldSync : MonoBehaviour
{
    public const string PlayerPrefabName = "UniversalCharacter";
    public const string DefaultStartScene = "Game";

    private static OnlineWorldSync _instance;
    public static OnlineWorldSync Instance
    {
        get { return _instance; }
    }

    private readonly Dictionary<int, InventorySaveFile> _remoteInventories = new Dictionary<int, InventorySaveFile>();
    private OnlinePlayerRecord _pendingLocalRecord;
    private OnlineWorldData _loadedWorld;
    private bool _spawnPending;
    private float _snapshotTimer;

    // Состояние мира (хост-авторитетно): сцена -> "kind:path" -> значение.
    private readonly Dictionary<string, Dictionary<string, string>> _sceneState =
        new Dictionary<string, Dictionary<string, string>>();

    // Сиды генерации сцен (общие для всех игроков).
    private readonly Dictionary<string, int> _knownSeeds = new Dictionary<string, int>();
    private readonly HashSet<string> _seedRequested = new HashSet<string>();

    // Точка спавна для следующей индивидуальной загрузки сцены.
    private string _pendingLocalSpawn = string.Empty;
    private Vector3 _pendingLocalPosition;
    private Vector3 _pendingLocalRotation;
    private bool _hasPendingLocalPosition;

    // Живой инвентарь: подпись последнего отправленного снимка.
    private string _lastInventorySignature = string.Empty;

    // Автомобиль, которым управляет локальный игрок (для сетевой передачи положения).
    private Transform _localDrivenVehicle;
    private float _vehicleSendTimer;

    // Динамически созданные объекты мира (выпавшие предметы, размещённые верстаки).
    private readonly Dictionary<string, GameObject> _spawnedObjects = new Dictionary<string, GameObject>();
    private int _dynamicSpawnCounter;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (_instance != null) return;

        GameObject go = new GameObject("OnlineWorldSync");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<OnlineWorldSync>();
    }

    private static void Ensure()
    {
        if (_instance == null) Bootstrap();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        SceneManager.sceneLoaded += OnSceneLoaded;
        OnlineDataChannel.MessageReceived += OnMessage;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        OnlineDataChannel.MessageReceived -= OnMessage;

        if (_instance == this) _instance = null;
    }

    private void Update()
    {
        if (!OnlineSession.IsOnline) return;

        // Клиент отправляет хосту снимок своего инвентаря: при изменении и раз в 1.5 сек (для сохранения мира).
        if (!OnlineSession.IsHost && OnlineSession.LocalPlayer != null)
        {
            _snapshotTimer -= Time.unscaledDeltaTime;
            string signature = ComputeLocalInventorySignature();
            bool changed = signature != _lastInventorySignature;
            bool timerElapsed = _snapshotTimer <= 0f;

            if (timerElapsed || (changed && _snapshotTimer <= 1.3f))
            {
                _snapshotTimer = 1.5f;
                _lastInventorySignature = signature;
                SendInventorySnapshot();
            }
        }

        // Синхронизация движения автомобиля, которым управляет локальный игрок.
        if (_localDrivenVehicle != null)
        {
            _vehicleSendTimer -= Time.unscaledDeltaTime;
            if (_vehicleSendTimer <= 0f)
            {
                _vehicleSendTimer = 0.066f;
                SendDrivenVehicleState();
            }
        }
        else
        {
            _vehicleSendTimer = 0f;
        }
    }

    private static string ComputeLocalInventorySignature()
    {
        PlayerInventory inv = PlayerInventory.Instance;
        if (inv == null) return string.Empty;

        ItemStack[] slots = inv.Slots;
        if (slots == null) return string.Empty;

        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < slots.Length; i++)
        {
            ItemStack s = slots[i];
            if (s == null || s.IsEmpty || s.definition == null)
            {
                sb.Append('|');
                continue;
            }
            sb.Append(s.definition.SafeId).Append(':').Append(s.count).Append('|');
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------
    // Автомобиль: сборка, посадка и движение
    // ---------------------------------------------------------------

    /// <summary>Запомнить автомобиль, которым управляет локальный игрок.</summary>
    public static void RegisterDrivenVehicle(Transform vehicle)
    {
        Ensure();
        if (_instance == null || vehicle == null) return;
        _instance._localDrivenVehicle = vehicle;
        _instance._vehicleSendTimer = 0f;
    }

    public static void UnregisterDrivenVehicle(Transform vehicle)
    {
        if (_instance == null) return;
        if (_instance._localDrivenVehicle == vehicle) _instance._localDrivenVehicle = null;
    }

    /// <summary>Опубликовать состояние сборки автомобиля (установленные детали).</summary>
    public static void PublishCarParts(CarAssemblyManager manager)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline || manager == null) return;

        string scene = SceneManager.GetActiveScene().name;
        string path = BuildObjectPath(manager.transform);
        string value = manager.SerializeInstalledParts();

        if (OnlineSession.IsHost)
            _instance.HostApplyState(scene, path, "carparts", value, true, false);
        else
            OnlineDataChannel.SendToHost("state_req", scene + "|" + path + "|carparts|" + value);
    }

    private void SendDrivenVehicleState()
    {
        if (!OnlineSession.IsOnline || _localDrivenVehicle == null) return;

        Transform t = _localDrivenVehicle;
        string scene = SceneManager.GetActiveScene().name;
        string path = BuildObjectPath(t);
        Vector3 p = t.position;
        Vector3 r = t.eulerAngles;

        string payload = scene + "|" + path + "|" +
            p.x.ToString("R", CultureInfo.InvariantCulture) + "|" +
            p.y.ToString("R", CultureInfo.InvariantCulture) + "|" +
            p.z.ToString("R", CultureInfo.InvariantCulture) + "|" +
            r.x.ToString("R", CultureInfo.InvariantCulture) + "|" +
            r.y.ToString("R", CultureInfo.InvariantCulture) + "|" +
            r.z.ToString("R", CultureInfo.InvariantCulture);

        if (OnlineSession.IsHost)
            OnlineDataChannel.BroadcastOthers("vehicle_move", payload);
        else
            OnlineDataChannel.SendToHost("vehicle_move", payload);
    }

    private void HostRelayVehicleMove(string payload)
    {
        if (!OnlineSession.IsHost || string.IsNullOrEmpty(payload)) return;
        OnlineDataChannel.BroadcastOthers("vehicle_move", payload);
    }

    private void ApplyRemoteVehicleMove(string payload)
    {
        if (string.IsNullOrEmpty(payload)) return;

        string[] p = payload.Split('|');
        if (p.Length < 8) return;

        string scene = p[0];
        if (SceneManager.GetActiveScene().name != scene) return;

        Transform t = ResolvePath(p[1]);
        if (t == null) return;
        if (_localDrivenVehicle == t) return;

        float x, y, z, rx, ry, rz;
        if (!float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return;
        if (!float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return;
        if (!float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return;
        if (!float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out rx)) return;
        if (!float.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out ry)) return;
        if (!float.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out rz)) return;

        t.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(rx, ry, rz));
    }

    // ---------------------------------------------------------------
    // Запуск игры хостом, сохранение и загрузка мира
    // ---------------------------------------------------------------

    public static void HostStartGame(bool loadSavedWorld)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsHost) return;

        _instance._remoteInventories.Clear();
        _instance._pendingLocalRecord = null;
        _instance._sceneState.Clear();
        _instance._knownSeeds.Clear();
        _instance._seedRequested.Clear();
        _instance._pendingLocalSpawn = string.Empty;
        _instance._lastInventorySignature = string.Empty;
        _instance._localDrivenVehicle = null;

        if (CraftingManager.Instance != null) CraftingManager.Instance.ClearAllJobs();

        if (loadSavedWorld)
        {
            OnlineWorldData world = OnlineWorldSave.Load(OnlineSession.SelectedSlot);
            if (world != null && IsSceneInBuild(world.sceneName))
            {
                _instance.BeginWorldRestore(world);
                return;
            }
        }

        _instance._loadedWorld = null;
        _instance.LoadSceneForEveryone(DefaultStartScene);
    }

    /// <summary>Хост загружает сохранённый мир в уже существующем онлайн-мире.</summary>
    public static bool HostLoadWorld()
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsHost) return false;

        OnlineWorldData world = OnlineWorldSave.Load(OnlineSession.SelectedSlot);
        if (world == null || !IsSceneInBuild(world.sceneName)) return false;

        _instance._remoteInventories.Clear();
        _instance.BeginWorldRestore(world);
        return true;
    }

    public static bool SaveHostWorld()
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsHost) return false;
        return _instance.SaveHostWorldInternal();
    }

    private void BeginWorldRestore(OnlineWorldData world)
    {
        _loadedWorld = world;
        _pendingLocalRecord = null;
        _pendingLocalSpawn = string.Empty;

        _sceneState.Clear();
        _knownSeeds.Clear();
        _seedRequested.Clear();

        if (world.sceneSeeds != null)
        {
            for (int i = 0; i < world.sceneSeeds.Count; i++)
            {
                OnlineSceneSeed s = world.sceneSeeds[i];
                if (s == null || string.IsNullOrEmpty(s.scene) || s.seed == 0) continue;
                _knownSeeds[s.scene] = s.seed;
            }
        }

        if (world.worldState != null)
        {
            for (int i = 0; i < world.worldState.Count; i++)
            {
                OnlineSceneValue v = world.worldState[i];
                if (v == null || string.IsNullOrEmpty(v.scene) || string.IsNullOrEmpty(v.key)) continue;
                GetSceneStateDict(v.scene)[v.key] = v.value ?? string.Empty;
            }
        }

        LoadSceneForEveryone(world.sceneName);
    }

    private bool SaveHostWorldInternal()
    {
        try
        {
            OnlineWorldData data = new OnlineWorldData();
            data.sceneName = SceneManager.GetActiveScene().name;

            NetworkedPlayer[] players = FindObjectsOfType<NetworkedPlayer>();
            for (int i = 0; i < players.Length; i++)
            {
                NetworkedPlayer np = players[i];
                if (np == null) continue;

                PhotonView pv = np.GetComponent<PhotonView>();
                if (pv == null || pv.Owner == null) continue;

                OnlinePlayerRecord record = new OnlinePlayerRecord();
                record.nick = OnlineSession.GetNick(pv.Owner);
                string ownerScene = OnlineSession.GetPlayerScene(pv.Owner);
                record.sceneName = string.IsNullOrEmpty(ownerScene) ? data.sceneName : ownerScene;
                record.position = np.transform.position;
                record.rotation = np.transform.eulerAngles;

                if (pv.IsMine)
                {
                    record.inventory = OnlineSession.CaptureLocalInventory();
                }
                else
                {
                    InventorySaveFile inv;
                    if (_remoteInventories.TryGetValue(pv.Owner.ActorNumber, out inv) && inv != null)
                        record.inventory = inv;
                }

                data.players.Add(record);
            }

            foreach (KeyValuePair<string, Dictionary<string, string>> sceneKv in _sceneState)
            {
                if (sceneKv.Value == null) continue;
                foreach (KeyValuePair<string, string> kv in sceneKv.Value)
                {
                    data.worldState.Add(new OnlineSceneValue
                    {
                        scene = sceneKv.Key,
                        key = kv.Key,
                        value = kv.Value ?? string.Empty
                    });
                }
            }

            foreach (KeyValuePair<string, int> seedKv in _knownSeeds)
            {
                data.sceneSeeds.Add(new OnlineSceneSeed { scene = seedKv.Key, seed = seedKv.Value });
            }

            return OnlineWorldSave.Save(OnlineSession.SelectedSlot, data);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Online] Ошибка сохранения мира: " + e.Message);
            return false;
        }
    }

    private void ApplyLoadedWorldRecords()
    {
        if (_loadedWorld == null) return;

        // Запись хоста применяется к самому хосту.
        _pendingLocalRecord = FindRecordByNick(_loadedWorld, OnlineSession.Nickname);

        // Записи остальных игроков отправляются каждому по нику.
        Player[] players = PhotonNetwork.PlayerList;
        for (int i = 0; i < players.Length; i++)
        {
            Player p = players[i];
            if (p == null || p.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber) continue;

            OnlinePlayerRecord rec = FindRecordByNick(_loadedWorld, OnlineSession.GetNick(p));
            if (rec == null) continue;

            OnlineDataChannel.SendToActor(p.ActorNumber, "world_record", JsonUtility.ToJson(rec));
        }

        if (OnlineSession.LocalPlayer != null) ApplyPendingLocalRecord();
    }

    private IEnumerator DistributeWorldRecordsDelayed()
    {
        // Даём клиентам время загрузить сцену и создать своих персонажей.
        yield return new WaitForSecondsRealtime(0.6f);

        if (!OnlineSession.IsOnline || !OnlineSession.IsHost || _loadedWorld == null) yield break;
        if (_loadedWorld.sceneName != SceneManager.GetActiveScene().name) yield break;

        ApplyLoadedWorldRecords();
    }

    public void HandlePlayerJoined(Player newPlayer)
    {
        if (!OnlineSession.IsHost || newPlayer == null || _loadedWorld == null) return;

        OnlinePlayerRecord rec = FindRecordByNick(_loadedWorld, OnlineSession.GetNick(newPlayer));
        if (rec != null)
            OnlineDataChannel.SendToActor(newPlayer.ActorNumber, "world_record", JsonUtility.ToJson(rec));
    }

    public void HandlePlayerLeft(Player otherPlayer)
    {
        if (otherPlayer == null) return;
        _remoteInventories.Remove(otherPlayer.ActorNumber);

        if (CraftingManager.Instance != null)
            CraftingManager.Instance.RemoveJobsOfOwner(otherPlayer.ActorNumber);
    }

    private static OnlinePlayerRecord FindRecordByNick(OnlineWorldData world, string nick)
    {
        if (world == null || world.players == null || string.IsNullOrEmpty(nick)) return null;

        string key = nick.Trim();
        for (int i = 0; i < world.players.Count; i++)
        {
            OnlinePlayerRecord rec = world.players[i];
            if (rec == null || string.IsNullOrEmpty(rec.nick)) continue;
            if (string.Equals(rec.nick.Trim(), key, StringComparison.OrdinalIgnoreCase)) return rec;
        }
        return null;
    }

    // ---------------------------------------------------------------
    // Спавн игрока и индивидуальные переходы сцен
    // ---------------------------------------------------------------

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!OnlineSession.IsOnline) return;
        if (mode != LoadSceneMode.Single) return;

        // Объекты предыдущей сцены уничтожены загрузкой — чистим реестр динамики.
        _spawnedObjects.Clear();

        OnlineSession.SetLocalScene(scene.name);

        if (Apocrife.UI.SceneCursorState.IsGameplayScene(scene))
        {
            if (OnlineSession.LocalPlayer == null)
            {
                StartCoroutine(SpawnLocalPlayerNextFrame());
            }
            else
            {
                TeleportLocalPlayerToSceneSpawn();
            }

            GetSceneSeedInternal(scene.name);

            if (OnlineSession.IsHost)
            {
                StartCoroutine(ApplySceneStateDelayed(scene.name));
            }
            else
            {
                StartCoroutine(RequestStateSnapshotNextFrame(scene.name));
            }
        }

        if (OnlineSession.IsHost && _loadedWorld != null && _loadedWorld.sceneName == scene.name)
        {
            StartCoroutine(DistributeWorldRecordsDelayed());
        }

        RefreshRemoteSceneVisibility();
    }

    private IEnumerator SpawnLocalPlayerNextFrame()
    {
        if (_spawnPending) yield break;
        if (OnlineSession.LocalPlayer != null) yield break;

        _spawnPending = true;
        yield return null;
        _spawnPending = false;

        if (!OnlineSession.IsOnline) yield break;
        if (OnlineSession.LocalPlayer != null) yield break;

        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;

        if (_hasPendingLocalPosition)
        {
            pos = _pendingLocalPosition;
            rot = Quaternion.Euler(_pendingLocalRotation);
            _hasPendingLocalPosition = false;
        }
        else
        {
            string spawnId = _pendingLocalSpawn;
            _pendingLocalSpawn = string.Empty;

            SpawnPoint spawn = FindSpawnPoint(spawnId);
            if (spawn == null)
            {
                SpawnPoint[] all = FindObjectsOfType<SpawnPoint>(true);
                if (all != null && all.Length > 0) spawn = all[0];
            }

            if (spawn != null)
            {
                pos = spawn.transform.position;
                rot = spawn.transform.rotation;
            }
        }

        GameObject go = PhotonNetwork.Instantiate(PlayerPrefabName, pos, rot, 0);
        if (go == null) yield break;

        yield return null;

        if (OnlineSession.LocalPlayer != null && _pendingLocalRecord != null)
            ApplyPendingLocalRecord();
    }

    private void TeleportLocalPlayerToSceneSpawn()
    {
        NetworkedPlayer lp = OnlineSession.LocalPlayer;
        if (lp == null) return;

        if (_hasPendingLocalPosition)
        {
            Vector3 p = _pendingLocalPosition;
            Vector3 r = _pendingLocalRotation;
            _hasPendingLocalPosition = false;
            lp.Teleport(p, r);
            return;
        }

        string spawnId = _pendingLocalSpawn;
        _pendingLocalSpawn = string.Empty;

        SpawnPoint spawn = FindSpawnPoint(spawnId);
        if (spawn == null)
        {
            SpawnPoint[] all = FindObjectsOfType<SpawnPoint>(true);
            if (all != null && all.Length > 0) spawn = all[0];
        }

        if (spawn != null)
            lp.Teleport(spawn.transform.position, spawn.transform.rotation.eulerAngles);
    }

    private IEnumerator RequestStateSnapshotNextFrame(string sceneName)
    {
        if (OnlineSession.IsHost) yield break;

        yield return null;
        if (!OnlineSession.IsOnline || OnlineSession.IsHost) yield break;
        if (SceneManager.GetActiveScene().name != sceneName) yield break;

        OnlineDataChannel.SendToHost("state_sync_req", sceneName);
    }

    private IEnumerator ApplySceneStateDelayed(string sceneName)
    {
        yield return null;
        yield return null;
        if (!OnlineSession.IsOnline || !OnlineSession.IsHost) yield break;
        if (SceneManager.GetActiveScene().name != sceneName) yield break;

        ApplySceneStateToScene(sceneName);
    }

    /// <summary>
    /// Индивидуальный переход игрока в другую сцену: остальные игроки остаются на своих местах.
    /// Каждый игрок входит в локацию сам (через триггер) и попадает в то же состояние мира.
    /// </summary>
    public static void RequestSceneChange(string targetScene, string spawnId)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline) return;

        if (!IsSceneInBuild(targetScene))
        {
            Debug.LogWarning("[Online] Сцена не найдена в Build Settings: " + targetScene);
            return;
        }

        _instance._pendingLocalSpawn = spawnId ?? string.Empty;
        _instance._hasPendingLocalPosition = false;
        PhotonNetwork.LoadLevel(targetScene);
    }

    /// <summary>Индивидуальный переход сцены с точной позицией/поворотом локального игрока.</summary>
    public static void RequestSceneChangeAt(string targetScene, Vector3 position, Vector3 rotationEuler)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline) return;

        if (!IsSceneInBuild(targetScene))
        {
            Debug.LogWarning("[Online] Сцена не найдена в Build Settings: " + targetScene);
            return;
        }

        _instance._pendingLocalSpawn = string.Empty;
        _instance._pendingLocalPosition = position;
        _instance._pendingLocalRotation = rotationEuler;
        _instance._hasPendingLocalPosition = true;
        PhotonNetwork.LoadLevel(targetScene);
    }

    /// <summary>Хост публикует авторитетное состояние забега данжа (kind dungeonrun).</summary>
    public static void PublishDungeonState(string snapshot)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline || !OnlineSession.IsHost) return;
        _instance.HostApplyState("Dungeon", "__dungeon__", "dungeonrun", snapshot ?? string.Empty, true, true);
    }

    /// <summary>Хост очищает сохранённые состояния сцены Dungeon (при новом забеге).</summary>
    public static void ClearDungeonSceneState()
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline || !OnlineSession.IsHost) return;
        _instance._sceneState.Remove("Dungeon");
        OnlineDataChannel.BroadcastOthers("state_clear", "Dungeon");
    }

    public static void SendDungeonRequest(string type, string payload)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline || string.IsNullOrEmpty(type)) return;

        if (OnlineSession.IsHost)
        {
            DungeonRunState.HostHandleRequest(OnlineSession.LocalActor, type, payload ?? string.Empty);
            return;
        }

        OnlineDataChannel.SendToHost("dungeon_req", type + "|" + (payload ?? string.Empty));
    }

    public static void BroadcastDungeonEvent(string type, string payload)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline || !OnlineSession.IsHost || string.IsNullOrEmpty(type)) return;
        OnlineDataChannel.BroadcastOthers("dungeon_event", type + "|" + (payload ?? string.Empty));
    }

    public static void SendDungeonEventToActor(int actorNumber, string type, string payload)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline || actorNumber <= 0 || string.IsNullOrEmpty(type)) return;
        OnlineDataChannel.SendToActor(actorNumber, "dungeon_event", type + "|" + (payload ?? string.Empty));
    }

    /// <summary>Загрузить сцену всем игрокам (старт игры/загрузка мира хостом).</summary>
    private void LoadSceneForEveryone(string sceneName)
    {
        if (!OnlineSession.IsHost) return;
        if (!IsSceneInBuild(sceneName)) return;

        OnlineDataChannel.BroadcastOthers("go_scene", sceneName);
        _pendingLocalSpawn = string.Empty;
        PhotonNetwork.LoadLevel(sceneName);
    }

    // ---------------------------------------------------------------
    // Общие сиды генерации сцен
    // ---------------------------------------------------------------

    /// <summary>Сид генерации сцены (0 — ещё не готов; клиент запросит его у хоста).</summary>
    public static int GetSceneSeed(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName) || _instance == null) return 0;
        return _instance.GetSceneSeedInternal(sceneName);
    }

    private int GetSceneSeedInternal(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return 0;

        int s;
        if (_knownSeeds.TryGetValue(sceneName, out s) && s != 0) return s;
        if (!OnlineSession.IsOnline) return 0;

        if (OnlineSession.IsHost) return HostEnsureSceneSeed(sceneName);

        if (_seedRequested.Add(sceneName))
            OnlineDataChannel.SendToHost("scene_seed_req", sceneName);
        return 0;
    }

    private int HostEnsureSceneSeed(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName) || !OnlineSession.IsHost) return 0;

        int s;
        if (_knownSeeds.TryGetValue(sceneName, out s) && s != 0) return s;

        s = UnityEngine.Random.Range(1, int.MaxValue);
        _knownSeeds[sceneName] = s;
        OnlineDataChannel.BroadcastOthers("scene_seed", sceneName + "|" + s);
        return s;
    }

    /// <summary>Стабильный детерминированный сид из базового сида и строки.</summary>
    public static int MakeStableSeed(int baseSeed, string text)
    {
        unchecked
        {
            int h = 17;
            if (!string.IsNullOrEmpty(text))
            {
                for (int i = 0; i < text.Length; i++) h = h * 31 + text[i];
            }

            int result = (baseSeed * 397) ^ h;
            return result == 0 ? 1 : result;
        }
    }

    public static string BuildObjectPath(Transform t)
    {
        return BuildPath(t);
    }

    private static SpawnPoint FindSpawnPoint(string spawnId)
    {
        SpawnPoint[] all = FindObjectsOfType<SpawnPoint>(true);
        if (all == null || all.Length == 0) return null;

        if (!string.IsNullOrEmpty(spawnId))
        {
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].spawnID == spawnId) return all[i];
        }

        return null;
    }

    // ---------------------------------------------------------------
    // Восстановление записи игрока (позиция + инвентарь)
    // ---------------------------------------------------------------

    private void ApplyPendingLocalRecord()
    {
        if (_pendingLocalRecord == null) return;

        OnlinePlayerRecord record = _pendingLocalRecord;
        string activeScene = SceneManager.GetActiveScene().name;

        if (!string.IsNullOrEmpty(record.sceneName) && record.sceneName != activeScene)
        {
            // Сохранение из другой сцены не применяем: игрок спавнится у хоста.
            _pendingLocalRecord = null;
            return;
        }

        _pendingLocalRecord = null;

        if (record.inventory != null)
            OnlineSession.ApplyLocalInventory(record.inventory);

        NetworkedPlayer lp = OnlineSession.LocalPlayer;
        if (lp != null) lp.Teleport(record.position, record.rotation);
    }

    // ---------------------------------------------------------------
    // Инвентарь игроков для сохранения мира
    // ---------------------------------------------------------------

    private void SendInventorySnapshot()
    {
        if (!OnlineSession.IsOnline || OnlineSession.IsHost) return;
        if (PlayerInventory.Instance == null) return;

        string json = JsonUtility.ToJson(OnlineSession.CaptureLocalInventory());
        OnlineDataChannel.SendToHost("inv_snapshot", json);
    }

    // ---------------------------------------------------------------
    // Подбор предметов (авторитет хоста)
    // ---------------------------------------------------------------

    public static bool RequestPickup(ItemPickup pickup)
    {
        if (!OnlineSession.IsOnline || pickup == null || pickup.definition == null || _instance == null)
            return false;

        string scene = SceneManager.GetActiveScene().name;
        // Динамически выброшенный предмет адресуем по уникальному id, а не по пути в
        // иерархии: иначе после подбора одного предмета новый на том же месте «не подбирается».
        string objKey = !string.IsNullOrEmpty(pickup.networkId)
            ? "dyn:" + pickup.networkId
            : BuildPath(pickup.transform);
        string payload = scene + "|" + objKey + "|" +
                         pickup.definition.SafeId + "|" + pickup.amount;

        if (OnlineSession.IsHost)
            _instance.HostHandlePickupRequest(OnlineSession.LocalActor, payload);
        else
            OnlineDataChannel.SendToHost("pickup_req", payload);

        return true;
    }

    // ---------------------------------------------------------------
    // Динамические объекты мира: выброшенные предметы и размещённые предметы
    // ---------------------------------------------------------------

    /// <summary>Опубликовать выброшенный предмет, чтобы его видел и второй игрок.</summary>
    public static void PublishPickupSpawn(ItemPickup pickup, ItemDefinition def, int amount, Vector3 pos, Quaternion rot)
    {
        Ensure();
        if (_instance == null || pickup == null || def == null) return;
        if (!OnlineSession.IsOnline) return;

        string id = _instance.NextDynamicId("p");
        pickup.networkId = id;
        _instance._spawnedObjects[id] = pickup.gameObject;

        string value = def.SafeId + "|" + amount + "|" +
                       pos.x.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       pos.y.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       pos.z.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.x.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.y.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.z.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.w.ToString("R", CultureInfo.InvariantCulture);

        _instance.PublishDynamicSpawn("dynpickup", id, value);
    }

    /// <summary>Опубликовать размещённый из инвентаря объект (верстак).</summary>
    public static void PublishPlaceableSpawn(GameObject placed, string itemId, Vector3 pos, Quaternion rot)
    {
        Ensure();
        if (_instance == null || placed == null || string.IsNullOrEmpty(itemId)) return;
        if (!OnlineSession.IsOnline) return;

        string id = _instance.NextDynamicId("w");
        _instance._spawnedObjects[id] = placed;

        string value = itemId + "|" +
                       pos.x.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       pos.y.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       pos.z.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.x.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.y.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.z.ToString("R", CultureInfo.InvariantCulture) + "|" +
                       rot.w.ToString("R", CultureInfo.InvariantCulture);

        _instance.PublishDynamicSpawn("dynplaceable", id, value);
    }

    private string NextDynamicId(string prefix)
    {
        _dynamicSpawnCounter++;
        return prefix + "dyn_" + OnlineSession.LocalActor + "_" + _dynamicSpawnCounter;
    }

    private void PublishDynamicSpawn(string kind, string id, string value)
    {
        string scene = SceneManager.GetActiveScene().name;

        if (OnlineSession.IsHost)
        {
            // Объект уже создан локально у хоста — только сохраняем и рассылаем.
            HostApplyState(scene, id, kind, value, true, false);
        }
        else
        {
            OnlineDataChannel.SendToHost("state_req", scene + "|" + id + "|" + kind + "|" + value);
        }
    }

    private void ApplyDynamicState(string scene, string id, string kind, string value)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (SceneManager.GetActiveScene().name != scene) return;

        if (string.IsNullOrEmpty(value))
        {
            DestroyDynamicObject(id);
            return;
        }

        GameObject existing;
        if (_spawnedObjects.TryGetValue(id, out existing) && existing != null) return;

        string[] p = value.Split('|');
        if (kind == "dynpickup")
        {
            if (p.Length < 9) return;
            ItemDefinition def = ItemRegistry.Get(p[0]);
            int amount;
            if (def == null || !int.TryParse(p[1], out amount) || amount <= 0) return;

            Vector3 pos;
            Quaternion rot;
            if (!TryParseVector(p, 2, out pos) || !TryParseQuaternion(p, 5, out rot)) return;

            ItemPickup pickup = ItemPickup.Spawn(def, amount, pos, rot);
            if (pickup == null) return;
            pickup.networkId = id;
            _spawnedObjects[id] = pickup.gameObject;
        }
        else if (kind == "dynplaceable")
        {
            if (p.Length < 8) return;
            ItemDefinition def = ItemRegistry.Get(p[0]);
            if (def == null || def.placeablePrefab == null) return;

            Vector3 pos;
            Quaternion rot;
            if (!TryParseVector(p, 1, out pos) || !TryParseQuaternion(p, 4, out rot)) return;

            GameObject placed = Instantiate(def.placeablePrefab, pos, rot);
            if (placed == null) return;
            placed.name = def.placeablePrefab.name;
            _spawnedObjects[id] = placed;
        }
    }

    private static bool TryParseVector(string[] p, int start, out Vector3 v)
    {
        v = Vector3.zero;
        float x, y, z;
        if (p.Length < start + 3) return false;
        if (!float.TryParse(p[start], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return false;
        if (!float.TryParse(p[start + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return false;
        if (!float.TryParse(p[start + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return false;
        v = new Vector3(x, y, z);
        return true;
    }

    private static bool TryParseQuaternion(string[] p, int start, out Quaternion q)
    {
        q = Quaternion.identity;
        float x, y, z, w;
        if (p.Length < start + 4) return false;
        if (!float.TryParse(p[start], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return false;
        if (!float.TryParse(p[start + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return false;
        if (!float.TryParse(p[start + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return false;
        if (!float.TryParse(p[start + 3], NumberStyles.Float, CultureInfo.InvariantCulture, out w)) return false;
        q = new Quaternion(x, y, z, w);
        return true;
    }

    private void DestroyDynamicObject(string id)
    {
        if (string.IsNullOrEmpty(id)) return;

        GameObject go;
        if (_spawnedObjects.TryGetValue(id, out go))
        {
            if (go != null) Destroy(go);
            _spawnedObjects.Remove(id);
            return;
        }

        Transform t = ResolvePath(id);
        if (t != null) Destroy(t.gameObject);
    }

    private void HostHandlePickupRequest(int sender, string payload)
    {
        if (!OnlineSession.IsHost || string.IsNullOrEmpty(payload)) return;

        string[] p = payload.Split('|');
        if (p.Length < 4) return;

        string scene = p[0];
        string path = p[1];
        string itemId = p[2];
        int amount;
        if (!int.TryParse(p[3], out amount) || amount <= 0) return;

        Dictionary<string, string> dict = GetSceneStateDict(scene);
        string key = StateKey("pickup", path);
        if (dict.ContainsKey(key)) return;

        dict[key] = "1";
        string done = scene + "|" + path + "|" + itemId + "|" + amount + "|" + sender;
        OnlineDataChannel.BroadcastOthers("pickup_done", done);

        // Динамически выброшенный предмет больше не должен воскресать при синхронизации сцены.
        if (path.StartsWith("dyn:", StringComparison.Ordinal))
            HostApplyState(scene, path.Substring(4), "dynpickup", "", true, false);

        ApplyPickupLocal(scene, path, itemId, amount, sender);
    }

    private void ApplyPickupDone(string payload)
    {
        if (string.IsNullOrEmpty(payload)) return;

        string[] p = payload.Split('|');
        if (p.Length < 5) return;

        int amount;
        int actor;
        if (!int.TryParse(p[3], out amount) || !int.TryParse(p[4], out actor)) return;

        ApplyPickupLocal(p[0], p[1], p[2], amount, actor);
    }

    private void ApplyPickupLocal(string scene, string path, string itemId, int amount, int actor)
    {
        if (!string.IsNullOrEmpty(scene) && SceneManager.GetActiveScene().name == scene)
        {
            if (path.StartsWith("dyn:", StringComparison.Ordinal))
            {
                DestroyDynamicObject(path.Substring(4));
            }
            else
            {
                Transform t = ResolvePath(path);
                if (t != null) Destroy(t.gameObject);
            }
        }

        if (actor != OnlineSession.LocalActor) return;

        ItemDefinition def = ItemRegistry.Get(itemId);
        if (def == null || amount <= 0) return;

        if (PlayerInventory.Instance != null)
            PlayerInventory.Instance.TryAdd(def, amount);
    }

    // ---------------------------------------------------------------
    // Состояние объектов мира (двери, факелы, сундуки) — авторитет хоста
    // ---------------------------------------------------------------

    public static void RequestDoorToggle(DungeonDoor door)
    {
        if (!OnlineSession.IsOnline || door == null || _instance == null) return;

        string scene = SceneManager.GetActiveScene().name;
        string path = BuildPath(door.transform);
        SendStateChange(scene, path, "door", door.isOpen ? "0" : "1");
    }

    public static void RequestTorchToggle(DungeonTorch torch)
    {
        if (!OnlineSession.IsOnline || torch == null || _instance == null) return;

        string scene = SceneManager.GetActiveScene().name;
        string path = BuildPath(torch.transform);
        SendStateChange(scene, path, "torch", torch.isLit ? "0" : "1");
    }

    public static void RequestChestOpen(DungeonChest chest, bool open)
    {
        if (!OnlineSession.IsOnline || chest == null || _instance == null) return;

        string scene = SceneManager.GetActiveScene().name;
        string path = BuildPath(chest.transform);
        SendStateChange(scene, path, "chestopen", open ? "1" : "0");
    }

    public static void RequestChestSlots(DungeonChest chest)
    {
        if (!OnlineSession.IsOnline || chest == null || _instance == null) return;

        string scene = SceneManager.GetActiveScene().name;
        string path = BuildPath(chest.transform);
        SendStateChange(scene, path, "chestslots", chest.SerializeSlots());
    }

    private static void SendStateChange(string scene, string path, string kind, string value)
    {
        if (_instance == null) return;

        if (OnlineSession.IsHost)
        {
            // Слоты сундука хост уже изменил локально — повторно применять не нужно.
            bool applyLocally = kind != "chestslots";
            _instance.HostApplyState(scene, path, kind, value, true, applyLocally);
        }
        else
        {
            OnlineDataChannel.SendToHost("state_req",
                scene + "|" + path + "|" + kind + "|" + (value ?? string.Empty));
        }
    }

    private void HostHandleStateRequest(int sender, string payload)
    {
        if (!OnlineSession.IsHost || string.IsNullOrEmpty(payload)) return;

        string[] p = payload.Split('|');
        if (p.Length < 4) return;

        string value = p.Length > 4 ? string.Join("|", p, 3, p.Length - 3) : p[3];
        HostApplyState(p[0], p[1], p[2], value, true, true);
    }

    private void HostApplyState(string scene, string path, string kind, string value, bool broadcast, bool applyLocally)
    {
        if (!OnlineSession.IsHost) return;
        if (string.IsNullOrEmpty(scene) || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(kind)) return;

        GetSceneStateDict(scene)[StateKey(kind, path)] = value ?? string.Empty;

        if (broadcast)
            OnlineDataChannel.BroadcastOthers("state_set",
                scene + "|" + path + "|" + kind + "|" + (value ?? string.Empty));

        if (applyLocally)
            ApplyStateEntry(scene, path, kind, value ?? string.Empty);
    }

    private static string StateKey(string kind, string path)
    {
        return kind + ":" + path;
    }

    private Dictionary<string, string> GetSceneStateDict(string scene)
    {
        Dictionary<string, string> dict;
        if (!_sceneState.TryGetValue(scene, out dict))
        {
            dict = new Dictionary<string, string>();
            _sceneState[scene] = dict;
        }
        return dict;
    }

    private void CacheState(string scene, string path, string kind, string value)
    {
        if (string.IsNullOrEmpty(scene) || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(kind)) return;
        GetSceneStateDict(scene)[StateKey(kind, path)] = value ?? string.Empty;
    }

    private void ApplyStateEntry(string scene, string path, string kind, string value)
    {
        if (string.IsNullOrEmpty(scene) || string.IsNullOrEmpty(path)) return;

        if (kind == "dungeonrun")
        {
            DungeonRunState.Ensure();
            DungeonRunState.OnNetworkRunState(value);
            return;
        }

        if (SceneManager.GetActiveScene().name != scene) return;

        if (kind == "dynpickup" || kind == "dynplaceable")
        {
            ApplyDynamicState(scene, path, kind, value);
            return;
        }

        Transform t = ResolvePath(path);
        if (t == null) return;

        if (kind == "door")
        {
            DungeonDoor door = t.GetComponent<DungeonDoor>();
            if (door != null) door.SetOpenImmediate(value == "1");
        }
        else if (kind == "torch")
        {
            DungeonTorch torch = t.GetComponent<DungeonTorch>();
            if (torch != null)
            {
                torch.isLit = value == "1";
                torch.ApplyState();
            }
        }
        else if (kind == "chestopen")
        {
            DungeonChest chest = t.GetComponent<DungeonChest>();
            if (chest != null) chest.ApplyRemoteOpen(value == "1");
        }
        else if (kind == "chestslots")
        {
            DungeonChest chest = t.GetComponent<DungeonChest>();
            if (chest != null) chest.ApplyRemoteSlots(value);
        }
        else if (kind == "pickup")
        {
            ItemPickup pickup = t.GetComponent<ItemPickup>();
            if (pickup != null) Destroy(t.gameObject);
        }
        else if (kind == "stationlevel")
        {
            CraftingStation station = t.GetComponent<CraftingStation>();
            if (station != null)
            {
                int lv;
                if (int.TryParse(value, out lv)) station.SetLevelRemote(lv);
            }
        }
        else if (kind == "carparts")
        {
            CarAssemblyManager manager = t.GetComponent<CarAssemblyManager>();
            if (manager != null) manager.ApplyRemoteInstalledParts(value);
        }
    }

    /// <summary>Опубликовать изменение общего состояния объекта (хост сохраняет и рассылает).</summary>
    public static void PublishState(string scene, string path, string kind, string value)
    {
        Ensure();
        if (_instance == null || !OnlineSession.IsOnline) return;
        if (string.IsNullOrEmpty(scene) || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(kind)) return;

        if (OnlineSession.IsHost)
            _instance.HostApplyState(scene, path, kind, value, true, true);
        else
            OnlineDataChannel.SendToHost("state_req",
                scene + "|" + path + "|" + kind + "|" + (value ?? string.Empty));
    }

    /// <summary>Прочитать сохранённое общее состояние объекта (для хост-логики).</summary>
    public static string GetWorldStateValue(string scene, string path, string kind)
    {
        if (_instance == null || string.IsNullOrEmpty(scene) || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(kind))
            return null;

        Dictionary<string, string> dict;
        if (!_instance._sceneState.TryGetValue(scene, out dict) || dict == null) return null;

        string value;
        return dict.TryGetValue(StateKey(kind, path), out value) ? value : null;
    }

    /// <summary>Найти объект сцены по пути (только если эта сцена активна локально).</summary>
    public static Transform FindSceneObject(string scene, string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (!string.IsNullOrEmpty(scene) && SceneManager.GetActiveScene().name != scene) return null;
        return ResolvePath(path);
    }

    /// <summary>Применить сохранённое состояние сцены к её объектам (вызывается после генерации данжа).</summary>
    public static void NotifySceneBuilt(string sceneName)
    {
        if (_instance == null || !OnlineSession.IsOnline) return;
        if (string.IsNullOrEmpty(sceneName)) sceneName = SceneManager.GetActiveScene().name;
        _instance.ApplySceneStateToScene(sceneName);
    }

    private void ApplySceneStateToScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;
        if (SceneManager.GetActiveScene().name != sceneName) return;

        Dictionary<string, string> dict;
        if (!_sceneState.TryGetValue(sceneName, out dict) || dict == null) return;

        List<KeyValuePair<string, string>> entries = new List<KeyValuePair<string, string>>(dict);
        for (int i = 0; i < entries.Count; i++)
        {
            string key = entries[i].Key;
            int sep = key.IndexOf(':');
            if (sep <= 0) continue;

            string kind = key.Substring(0, sep);
            string path = key.Substring(sep + 1);
            ApplyStateEntry(sceneName, path, kind, entries[i].Value);
        }
    }

    private void HostSendStateSnapshot(int targetActor, string scene)
    {
        if (!OnlineSession.IsHost || string.IsNullOrEmpty(scene)) return;

        StringBuilder sb = new StringBuilder();
        sb.Append(scene).Append('\n');

        Dictionary<string, string> dict;
        if (_sceneState.TryGetValue(scene, out dict) && dict != null)
        {
            foreach (KeyValuePair<string, string> kv in dict)
            {
                int sep = kv.Key.IndexOf(':');
                if (sep <= 0) continue;

                string kind = kv.Key.Substring(0, sep);
                string path = kv.Key.Substring(sep + 1);
                sb.Append(path).Append('|').Append(kind).Append('|').Append(kv.Value ?? string.Empty).Append('\n');
            }
        }

        OnlineDataChannel.SendToActor(targetActor, "state_sync", sb.ToString());
    }

    private void ApplyStateSnapshot(string payload)
    {
        string[] lines = payload.Split('\n');
        if (lines.Length == 0) return;

        string scene = lines[0].Trim();
        if (string.IsNullOrEmpty(scene)) return;

        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrEmpty(line)) continue;

            string[] p = line.Split('|');
            if (p.Length < 3) continue;

            string value = p.Length > 3 ? string.Join("|", p, 2, p.Length - 2) : p[2];
            CacheState(scene, p[0], p[1], value);
            ApplyStateEntry(scene, p[0], p[1], value);
        }
    }

    // ---------------------------------------------------------------
    // Видимость чужих игроков и очистка при выходе
    // ---------------------------------------------------------------

    public void RefreshRemoteSceneVisibility()
    {
        NetworkedPlayer[] players = FindObjectsOfType<NetworkedPlayer>();
        for (int i = 0; i < players.Length; i++)
            if (players[i] != null) players[i].RefreshSceneVisibility();
    }

    public static void CleanupOnlineObjects()
    {
        NetworkedPlayer.DestroyAllLocal();

        if (_instance != null)
        {
            _instance._remoteInventories.Clear();
            _instance._pendingLocalRecord = null;
            _instance._loadedWorld = null;
            _instance._sceneState.Clear();
            _instance._knownSeeds.Clear();
            _instance._seedRequested.Clear();
            _instance._pendingLocalSpawn = string.Empty;
            _instance._lastInventorySignature = string.Empty;
            _instance._localDrivenVehicle = null;
            _instance._vehicleSendTimer = 0f;
            _instance._spawnedObjects.Clear();
            _instance._dynamicSpawnCounter = 0;
        }

        if (CraftingManager.Instance != null) CraftingManager.Instance.ClearAllJobs();

        // Новая онлайн-сессия должна начинать данж с чистого состояния.
        DungeonRunState.Ensure().ResetForNewSession();
    }

    // ---------------------------------------------------------------
    // Входящие сообщения
    // ---------------------------------------------------------------

    private void OnMessage(int sender, string type, string payload)
    {
        if (!OnlineSession.IsOnline) return;

        switch (type)
        {
            case "inv_snapshot":
                if (OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                {
                    try
                    {
                        InventorySaveFile inv = JsonUtility.FromJson<InventorySaveFile>(payload);
                        if (inv != null) _remoteInventories[sender] = inv;
                    }
                    catch (Exception)
                    {
                        // повреждённый снимок инвентаря — игнорируем
                    }
                }
                break;

            case "world_record":
                if (!OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                {
                    try
                    {
                        OnlinePlayerRecord rec = JsonUtility.FromJson<OnlinePlayerRecord>(payload);
                        if (rec != null)
                        {
                            _pendingLocalRecord = rec;
                            if (OnlineSession.LocalPlayer != null) ApplyPendingLocalRecord();
                        }
                    }
                    catch (Exception)
                    {
                        // повреждённая запись мира — игнорируем
                    }
                }
                break;

            case "go_scene":
                if (!OnlineSession.IsHost && !string.IsNullOrEmpty(payload) && IsSceneInBuild(payload))
                {
                    _pendingLocalSpawn = string.Empty;
                    PhotonNetwork.LoadLevel(payload);
                }
                break;

            case "state_req":
                if (OnlineSession.IsHost) HostHandleStateRequest(sender, payload);
                break;

            case "state_set":
                if (!OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                {
                    string[] p = payload.Split('|');
                    if (p.Length >= 4)
                    {
                        string value = p.Length > 4 ? string.Join("|", p, 3, p.Length - 3) : p[3];
                        CacheState(p[0], p[1], p[2], value);
                        ApplyStateEntry(p[0], p[1], p[2], value);
                    }
                }
                break;

            case "state_sync_req":
                if (OnlineSession.IsHost) HostSendStateSnapshot(sender, payload);
                break;

            case "state_sync":
                if (!OnlineSession.IsHost && !string.IsNullOrEmpty(payload)) ApplyStateSnapshot(payload);
                break;

            case "scene_seed_req":
                if (OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                {
                    int s = HostEnsureSceneSeed(payload);
                    if (s != 0)
                        OnlineDataChannel.SendToActor(sender, "scene_seed", payload + "|" + s);
                }
                break;

            case "scene_seed":
                if (!OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                {
                    int sep = payload.IndexOf('|');
                    if (sep > 0)
                    {
                        int s;
                        if (int.TryParse(payload.Substring(sep + 1), out s) && s != 0)
                        {
                            string sc = payload.Substring(0, sep);
                            _knownSeeds[sc] = s;
                            _seedRequested.Remove(sc);
                        }
                    }
                }
                break;

            case "state_clear":
                if (!OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                    _sceneState.Remove(payload.Trim());
                break;

            case "dungeon_req":
                if (OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                {
                    int sep = payload.IndexOf('|');
                    string reqType = sep >= 0 ? payload.Substring(0, sep) : payload;
                    string reqData = sep >= 0 ? payload.Substring(sep + 1) : string.Empty;
                    DungeonRunState.Ensure();
                    DungeonRunState.HostHandleRequest(sender, reqType, reqData);
                }
                break;

            case "dungeon_event":
                if (!OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                {
                    int sep = payload.IndexOf('|');
                    string evType = sep >= 0 ? payload.Substring(0, sep) : payload;
                    string evData = sep >= 0 ? payload.Substring(sep + 1) : string.Empty;
                    DungeonRunState.Ensure();
                    DungeonRunState.OnNetworkEvent(sender, evType, evData);
                }
                break;

            case "pickup_req":
                if (OnlineSession.IsHost) HostHandlePickupRequest(sender, payload);
                break;

            case "pickup_done":
                if (!OnlineSession.IsHost) ApplyPickupDone(payload);
                break;

            case "vehicle_move":
                if (OnlineSession.IsHost) HostRelayVehicleMove(payload);
                else ApplyRemoteVehicleMove(payload);
                break;

            case "session_close":
                if (GameNetworkManager.Instance != null)
                    GameNetworkManager.Instance.OnRemoteSessionClose(payload);
                break;
        }
    }

    // ---------------------------------------------------------------
    // Поиск объектов по пути в иерархии сцены (для сетевых событий)
    // ---------------------------------------------------------------

    private static string BuildPath(Transform t)
    {
        StringBuilder sb = new StringBuilder();
        while (t != null)
        {
            if (sb.Length > 0) sb.Insert(0, "/");
            sb.Insert(0, t.name + "[" + t.GetSiblingIndex() + "]");
            t = t.parent;
        }
        return sb.ToString();
    }

    private static Transform ResolvePath(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        string[] parts = path.Split('/');
        Transform current = null;
        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            int b = part.LastIndexOf('[');
            if (b < 0 || !part.EndsWith("]")) return null;

            string name = part.Substring(0, b);
            int idx;
            if (!int.TryParse(part.Substring(b + 1, part.Length - b - 2), out idx)) return null;

            Transform next = null;
            if (current == null)
            {
                for (int r = 0; r < roots.Length; r++)
                    if (roots[r] != null && roots[r].name == name) { next = roots[r].transform; break; }
            }
            else
            {
                if (idx >= 0 && idx < current.childCount)
                {
                    Transform c = current.GetChild(idx);
                    if (c != null && c.name == name) next = c;
                }
                if (next == null)
                {
                    for (int c = 0; c < current.childCount; c++)
                        if (current.GetChild(c).name == name) { next = current.GetChild(c); break; }
                }
            }

            if (next == null) return null;
            current = next;
        }

        return current;
    }

    private static bool IsSceneInBuild(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return false;

        int count = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < count; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == sceneName) return true;
        }
        return false;
    }
}
