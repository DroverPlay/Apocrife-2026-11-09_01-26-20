using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Apocrife.Inventory;

namespace Apocrife.Crafting
{
    /// <summary>
    /// Менеджер крафта: ловит ПКМ по верстаку, открывает окно крафта,
    /// ведёт задание крафта с прогрессом, списывает сырьё и выдаёт результат в инвентарь.
    /// </summary>
    [DisallowMultipleComponent]
    public class CraftingManager : MonoBehaviour
    {
        public static CraftingManager Instance { get; private set; }

        private const string UiPrefabPath = "Crafting/CraftingUI";

        [Header("Взаимодействие")]
        [Tooltip("Длина луча, по которому ищется верстак")]
        public float interactDistance = 3.5f;

        [Tooltip("Допуск луча (сфера) — чтобы попадать в верстак, не целясь точно")]
        public float raySphereRadius = 0.3f;

        [Tooltip("Если курсором не попали в верстак, станция ищется рядом с игроком")]
        public float nearbyStationRadius = 2.2f;

        [Header("Отладка")]
        public bool logCrafts = true;

        private CraftingUI _ui;

        /// <summary>Очередь заданий крафта. Первое в списке - текущее.</summary>
        private readonly List<CraftJob> _jobs = new List<CraftJob>();

        /// <summary>
        /// Результаты (и возвращённое сырьё), которые не влезли в инвентарь.
        /// Докладываются при первой возможности - ничего не теряется.
        /// </summary>
        private readonly List<ItemRequirement> _pendingResults = new List<ItemRequirement>();

        private int _nextJobId = 1;
        private float _queueNetTimer;
        private static Dictionary<string, CraftRecipe> _recipeLookup;

        /// <summary>Все задания очереди (для UI).</summary>
        public IList<CraftJob> Jobs => _jobs;

        /// <summary>Задание, которое крафтится прямо сейчас.</summary>
        public CraftJob CurrentJob => _jobs.Count > 0 ? _jobs[0] : null;

        /// <summary>Текущий рецепт (для совместимости со старым UI).</summary>
        public CraftRecipe CurrentRecipe => CurrentJob != null ? CurrentJob.recipe : null;

        /// <summary>Прогресс текущего рецепта 0..1.</summary>
        public float CurrentProgress => CurrentJob != null ? CurrentJob.progress : 0f;

        /// <summary>Станция, у которой открыто окно крафта.</summary>
        public CraftingStation CurrentStation { get; private set; }

        /// <summary>Сколько рецептов можно поставить в очередь на текущей станции.</summary>
        public int MaxQueueSize => CurrentStation != null ? CurrentStation.MaxQueueSize : 1;

        /// <summary>Изменилось состояние задания крафта (старт/прогресс/финиш).</summary>
        public event Action JobChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            OnlineDataChannel.MessageReceived += OnNetMessage;
            SceneManager.sceneLoaded += OnSceneLoadedNet;
        }

        private void OnDestroy()
        {
            OnlineDataChannel.MessageReceived -= OnNetMessage;
            SceneManager.sceneLoaded -= OnSceneLoadedNet;

            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            // пока открыт инвентарь, ПКМ занят им (разделение стеков)
            bool inventoryOpen = Apocrife.Inventory.InventoryUI.AnyOpen;

            if (Input.GetMouseButtonDown(1) && !IsUiOpen() && !inventoryOpen)
            {
                // окно только что закрыли этим же кликом - не открываем его заново
                if (CraftingUI.LastCloseFrame == Time.frameCount) return;

                TryInteract();
            }

            TickJobs();
        }

        /// <summary>Поднимает менеджер крафта при старте сцены.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("CraftingManager");
            DontDestroyOnLoad(go);
            go.AddComponent<CraftingManager>();
        }

        // ------------------------------------------------------------------ взаимодействие

        private bool IsUiOpen()
        {
            return _ui != null && _ui.IsOpen;
        }

        private void TryInteract()
        {
            Camera cam = Apocrife.Core.GameCamera.Find();
            if (cam == null) return;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            CraftingStation station = CraftingStation.FindUnderRay(ray, interactDistance, raySphereRadius);

            if (station == null)
            {
                // запасной путь: стоим рядом со станцией и курсором ни на что не попали
                Transform player = GetPlayerTransform();
                if (player != null)
                    station = CraftingStation.FindNearest(player.position, nearbyStationRadius);
            }

            if (station == null) return;

            OpenUI(station);
        }

        /// <summary>Позиция персонажа (контроллер, а не служебный объект инвентаря).</summary>
        private static Transform GetPlayerTransform()
        {
            return Apocrife.Core.PlayerLookup.Find();
        }

        public void OpenUI(CraftingStation station)
        {
            EnsureUI();
            if (_ui == null) return;

            // станция определяет размер очереди крафта
            CurrentStation = station;

            _ui.Open(station);
        }

        public void CloseUI()
        {
            if (_ui != null) _ui.Close();
        }

        private void EnsureUI()
        {
            if (_ui != null) return;

            GameObject prefab = Resources.Load<GameObject>(UiPrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("[Crafting] Не найден префаб UI: Resources/" + UiPrefabPath +
                                 " (Apocrife > Crafting > Сгенерировать рецепты и UI)");
                return;
            }

            GameObject go = Instantiate(prefab);
            go.name = "CraftingUI";
            DontDestroyOnLoad(go);
            _ui = go.GetComponent<CraftingUI>();
        }

        // ------------------------------------------------------------------ логика крафта

        /// <summary>Можно ли сейчас скрафтить рецепт. Возвращает причину, если нельзя.</summary>
        public bool CanCraft(CraftRecipe recipe, out string reason)
        {
            return CanCraft(recipe, CurrentStation, out reason);
        }

        /// <summary>Можно ли скрафтить рецепт на указанной станции.</summary>
        public bool CanCraft(CraftRecipe recipe, CraftingStation station, out string reason)
        {
            return CanCraft(recipe, station, out reason, false);
        }

        /// <summary>
        /// Можно ли скрафтить рецепт на указанной станции.
        /// ignoreQueue - не учитывать занятость очереди (для фильтра "доступно сейчас").
        /// </summary>
        public bool CanCraft(CraftRecipe recipe, CraftingStation station, out string reason, bool ignoreQueue)
        {
            reason = null;

            if (recipe == null)
            {
                reason = "Рецепт не найден";
                return false;
            }

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null)
            {
                reason = "Нет инвентаря";
                return false;
            }

            if (recipe.requiresWorkbench)
            {
                if (station == null)
                {
                    reason = "Нужен верстак";
                    return false;
                }

                int need = Mathf.Max(1, recipe.requiredStationLevel);

                if (recipe.upgradesStation)
                {
                    // рецепт улучшения делается только на станции предыдущего уровня:
                    // "Верстак 2 ур." - на станции ур. 1, "Верстак 3 ур." - на станции ур. 2
                    if (station.level != need)
                    {
                        reason = station.level > need
                            ? "Верстак уже ур. " + station.level
                            : "Нужен верстак ур. " + need;
                        return false;
                    }
                }
                else if (station.level < need)
                {
                    // обычный рецепт - нужен верстак не ниже нужного уровня
                    reason = "Нужен верстак ур. " + need;
                    return false;
                }
            }

            // улучшение верстака нельзя поставить в очередь дважды:
            // второе такое же задание подняло бы уровень ещё раз и сломало бы
            // логику уровней ("Верстак 2 ур." делается только на станции 1 ур.)
            if (recipe.upgradesStation && HasPendingStationUpgrade(station))
            {
                reason = "Улучшение верстака уже в очереди";
                return false;
            }

            // очередь заполнена
            int max = station != null ? station.MaxQueueSize : 1;
            if (!ignoreQueue && _jobs.Count >= max)
            {
                reason = "Очередь заполнена (" + max + ")";
                return false;
            }

            // сырьё: одинаковые предметы суммируем, иначе можно заказать больше, чем есть
            List<ItemRequirement> required = AggregateIngredients(recipe);
            for (int i = 0; i < required.Count; i++)
            {
                ItemRequirement req = required[i];
                if (req.definition == null) continue;

                int have = inv.CountOf(req.definition);
                if (have < req.count)
                {
                    reason = string.Format("Не хватает: {0} ({1}/{2})", req.definition.DisplayName, have, req.count);
                    return false;
                }
            }

            // результат должен куда-то поместиться:
            // учитываем результаты, уже стоящие в очереди (при двух одинаковых
            // крафтах место нужно под оба результата)
            if (!recipe.upgradesStation && !CanFitResults(inv, recipe))
            {
                reason = "Нет свободных слотов";
                return false;
            }

            return true;
        }

        /// <summary>Есть ли в очереди задание на улучшение этой станции.</summary>
        private bool HasPendingStationUpgrade(CraftingStation station)
        {
            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob job = _jobs[i];
                if (job == null || job.recipe == null || !job.recipe.upgradesStation) continue;
                if (job.station == station) return true;
            }
            return false;
        }

        /// <summary>Требования рецепта, объединённые по предмету (чтобы не взять лишнего).</summary>
        private static List<ItemRequirement> AggregateIngredients(CraftRecipe recipe)
        {
            List<ItemRequirement> list = new List<ItemRequirement>();
            if (recipe == null) return list;

            for (int i = 0; i < recipe.ingredients.Count; i++)
            {
                CraftIngredient ing = recipe.ingredients[i];
                if (ing == null || ing.item == null || ing.count <= 0) continue;

                bool merged = false;
                for (int k = 0; k < list.Count; k++)
                {
                    if (list[k].definition == null || list[k].definition.id != ing.item.id) continue;
                    list[k] = new ItemRequirement(list[k].definition, list[k].count + ing.count);
                    merged = true;
                    break;
                }

                if (!merged) list.Add(new ItemRequirement(ing.item, ing.count));
            }

            return list;
        }

        /// <summary>
        /// Влезет ли результат нового крафта, если учесть результаты,
        /// уже стоящие в очереди (каждый крафт резервирует место под свой результат).
        /// </summary>
        private bool CanFitResults(PlayerInventory inv, CraftRecipe recipe)
        {
            List<ItemRequirement> pending = new List<ItemRequirement>();
            List<ItemRequirement> consumed = new List<ItemRequirement>();

            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob job = _jobs[i];
                if (job == null || job.recipe == null || job.recipe.result == null) continue;
                if (job.recipe.upgradesStation) continue; // улучшение верстака предмет не выдаёт
                pending.Add(new ItemRequirement(job.recipe.result, job.recipe.resultAmount));
            }

            if (recipe != null && recipe.result != null)
                pending.Add(new ItemRequirement(recipe.result, recipe.resultAmount));

            // результаты, которые уже не влезли и ждут места - тоже занимают место
            for (int i = 0; i < _pendingResults.Count; i++)
                pending.Add(_pendingResults[i]);

            // сырьё нового крафта списается сразу и освободит слоты -
            // учитываем это, чтобы не запрещать крафт из-за тесноты
            if (recipe != null) consumed.AddRange(AggregateIngredients(recipe));

            return SimulateFits(inv, consumed, pending);
        }

        /// <summary>
        /// Виртуальная проверка места: сначала снимаем сырьё нового крафта,
        /// потом добавляем все отложенные результаты и смотрим, всё ли помещается.
        /// </summary>
        private static bool SimulateFits(PlayerInventory inv, List<ItemRequirement> consumed, List<ItemRequirement> additions)
        {
            if (inv == null) return false;
            if ((consumed == null || consumed.Count == 0) && (additions == null || additions.Count == 0))
                return true;

            int n = inv.Slots.Length;
            string[] ids = new string[n];
            int[] counts = new int[n];
            int[] maxes = new int[n];

            for (int i = 0; i < n; i++)
            {
                ItemStack s = inv.Slots[i];
                if (s == null || s.IsEmpty || s.definition == null) continue;
                ids[i] = s.definition.id;
                counts[i] = s.count;
                maxes[i] = Mathf.Max(1, s.definition.maxStack);
            }

            // 1) снимаем сырьё нового крафта - эти слоты освободятся
            if (consumed != null)
            {
                for (int c = 0; c < consumed.Count; c++)
                {
                    ItemRequirement req = consumed[c];
                    if (req.definition == null || req.count <= 0) continue;

                    int left = req.count;
                    for (int i = 0; i < n && left > 0; i++)
                    {
                        if (ids[i] == null || ids[i] != req.definition.id) continue;

                        int take = Mathf.Min(counts[i], left);
                        counts[i] -= take;
                        left -= take;

                        if (counts[i] <= 0)
                        {
                            ids[i] = null;
                            counts[i] = 0;
                            maxes[i] = 0;
                        }
                    }
                }
            }

            // 2) добавляем результаты (текущий + отложенные) и смотрим, влезают ли
            if (additions == null) return true;

            for (int a = 0; a < additions.Count; a++)
            {
                ItemRequirement req = additions[a];
                if (req.definition == null || req.count <= 0) continue;

                int maxStack = Mathf.Max(1, req.definition.maxStack);
                int remaining = req.count;

                // доливаем в существующие стаки того же предмета
                for (int i = 0; i < n && remaining > 0; i++)
                {
                    if (ids[i] == null || maxes[i] <= 1) continue;
                    if (ids[i] != req.definition.id) continue;

                    int space = maxes[i] - counts[i];
                    if (space <= 0) continue;

                    int take = Mathf.Min(space, remaining);
                    counts[i] += take;
                    remaining -= take;
                }

                // занимаем пустые слоты
                for (int i = 0; i < n && remaining > 0; i++)
                {
                    if (ids[i] != null) continue;

                    int take = Mathf.Min(maxStack, remaining);
                    ids[i] = req.definition.id;
                    counts[i] = take;
                    maxes[i] = maxStack;
                    remaining -= take;
                }

                if (remaining > 0) return false;
            }

            return true;
        }

        /// <summary>
        /// Поставить рецепт в очередь. Сырьё списывается сразу,
        /// результат выдаётся по завершении крафта.
        /// </summary>
        public bool StartCraft(CraftRecipe recipe, CraftingStation station)
        {
            if (recipe == null) return false;

            int max = station != null ? station.MaxQueueSize : 1;
            if (_jobs.Count >= max) return false;

            string reason;
            if (!CanCraft(recipe, station, out reason))
            {
                if (logCrafts && !string.IsNullOrEmpty(reason))
                    Debug.Log("[Crafting] Нельзя крафтить: " + reason);
                return false;
            }

            PlayerInventory inv = PlayerInventory.Instance;

            if (OnlineSession.IsOnline)
                return StartCraftOnline(recipe, station, inv);

            CraftJob job = new CraftJob(recipe, station);

            // сырьё списывается сразу и по отдельному набору на каждый крафт:
            // второй такой же крафт упирается в остаток и не ставится "в долг"
            List<ItemRequirement> required = AggregateIngredients(recipe);
            for (int i = 0; i < required.Count; i++)
            {
                ItemRequirement req = required[i];
                if (req.definition == null) continue;

                if (!inv.Remove(req.definition, req.count))
                {
                    // не смогли списать - откатываем уже списанное, задание не создаём
                    for (int k = 0; k < job.reserved.Count; k++)
                        inv.TryAdd(job.reserved[k].definition, job.reserved[k].count);
                    job.reserved.Clear();

                    if (logCrafts)
                        Debug.Log("[Crafting] Не хватило сырья для " + recipe.DisplayName + " - задание не создано");
                    return false;
                }

                job.reserved.Add(req);
            }

            _jobs.Add(job);

            if (logCrafts)
                Debug.Log("[Crafting] В очередь: " + recipe.DisplayName + " (" + _jobs.Count + "/" + max + ")");

            if (JobChanged != null) JobChanged();
            return true;
        }

        /// <summary>Отменить задание по номеру в очереди и вернуть сырьё.</summary>
        public void CancelJobAt(int index)
        {
            if (index < 0 || index >= _jobs.Count) return;

            if (OnlineSession.IsOnline)
            {
                CancelOnlineJob(index);
                return;
            }

            CraftJob job = _jobs[index];
            _jobs.RemoveAt(index);

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv != null)
            {
                for (int i = 0; i < job.reserved.Count; i++)
                {
                    if (job.reserved[i].definition == null) continue;

                    int left = inv.TryAdd(job.reserved[i].definition, job.reserved[i].count);
                    if (left > 0)
                    {
                        // сырьё не влезло - держим и докладываем позже, чтобы не потерять
                        _pendingResults.Add(new ItemRequirement(job.reserved[i].definition, left));
                    }
                }
            }

            job.reserved.Clear();

            if (logCrafts && job.recipe != null)
                Debug.Log("[Crafting] Отменено: " + job.recipe.DisplayName);

            if (JobChanged != null) JobChanged();
        }

        /// <summary>Отменить все задания и вернуть сырьё.</summary>
        public void CancelJob()
        {
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                CancelJobAt(i);
            }
        }

        /// <summary>Состояние рецепта в очереди: крафтится / ждёт / не в очереди.</summary>
        public void GetRecipeState(CraftRecipe recipe, out bool running, out bool queued, out float progress, out int position)
        {
            int queuedCount;
            GetRecipeState(recipe, out running, out queued, out progress, out position, out queuedCount);
        }

        /// <summary>
        /// Состояние рецепта в очереди. Один и тот же рецепт может стоять в очереди
        /// несколькими копиями - queuedCount показывает, сколько их всего.
        /// </summary>
        public void GetRecipeState(CraftRecipe recipe, out bool running, out bool queued, out float progress, out int position, out int queuedCount)
        {
            running = false;
            queued = false;
            progress = 0f;
            position = -1;
            queuedCount = 0;

            if (recipe == null) return;

            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob job = _jobs[i];
                if (job == null || !IsSameRecipe(job.recipe, recipe)) continue;

                queuedCount++;
                if (position < 0) position = i;
            }

            queued = queuedCount > 0;
            if (!queued) return;

            // крафтится только первое задание очереди
            running = position == 0;
            progress = running && _jobs.Count > 0 ? _jobs[0].progress : 0f;
        }

        /// <summary>Сколько копий этого рецепта стоит в очереди.</summary>
        public int CountQueuedCopies(CraftRecipe recipe)
        {
            if (recipe == null) return 0;

            int count = 0;
            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob job = _jobs[i];
                if (job == null || !IsSameRecipe(job.recipe, recipe)) continue;
                count++;
            }

            return count;
        }

        /// <summary>
        /// Один и тот же рецепт сравниваем по id, а не по ссылке на ассет:
        /// иначе две загруженные копии одного рецепта считались бы разными.
        /// </summary>
        public static bool IsSameRecipe(CraftRecipe a, CraftRecipe b)
        {
            if (a == null || b == null) return false;
            if (ReferenceEquals(a, b)) return true;

            if (!string.IsNullOrEmpty(a.id) && !string.IsNullOrEmpty(b.id))
                return string.Equals(a.id, b.id, StringComparison.Ordinal);

            return false;
        }

        private void TickJobs()
        {
            if (OnlineSession.IsOnline)
            {
                TickOnlineCraft();
                return;
            }

            FlushPendingResults();

            if (_jobs.Count == 0) return;

            // игрок отошёл от верстака — очередь сбрасывается, сырьё возвращается
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                CraftJob job = _jobs[i];
                if (job == null || job.station == null) continue;

                Transform playerTransform = GetPlayerTransform();
                Vector3 playerPos = playerTransform != null ? playerTransform.position : job.station.InteractionPoint;

                float limit = job.station.interactRadius + 1.5f;
                if (Vector3.Distance(playerPos, job.station.transform.position) > limit)
                {
                    CancelJobAt(i);
                }
            }

            if (_jobs.Count == 0) return;

            // крафт последовательный: работает только первое задание
            CraftJob current = _jobs[0];
            if (current == null || current.recipe == null) return;

            current.progress += Time.deltaTime / Mathf.Max(0.1f, current.recipe.craftTime);

            if (JobChanged != null) JobChanged();

            if (current.progress >= 1f)
                CompleteJob(current);
        }

        /// <summary>
        /// Докладывает в инвентарь то, что не влезло раньше
        /// (результаты крафтов и возвращённое при отмене сырьё).
        /// </summary>
        private void FlushPendingResults()
        {
            if (_pendingResults.Count == 0) return;

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            for (int i = _pendingResults.Count - 1; i >= 0; i--)
            {
                ItemRequirement req = _pendingResults[i];
                if (req.definition == null || req.count <= 0)
                {
                    _pendingResults.RemoveAt(i);
                    continue;
                }

                int left = inv.TryAdd(req.definition, req.count);
                if (left <= 0)
                {
                    _pendingResults.RemoveAt(i);
                }
                else if (left < req.count)
                {
                    _pendingResults[i] = new ItemRequirement(req.definition, left);
                }
            }
        }

        // ------------------------------------------------------------------ онлайн-синхронизация крафта

        private void OnSceneLoadedNet(Scene scene, LoadSceneMode mode)
        {
            if (!OnlineSession.IsOnline) return;
            if (mode != LoadSceneMode.Single) return;

            string sceneName = scene.name;

            if (OnlineSession.IsHost)
            {
                // Хост хранит очередь всех сцен: обновляем только ссылки на станции активной сцены.
                for (int i = 0; i < _jobs.Count; i++)
                {
                    CraftJob j = _jobs[i];
                    if (j == null) continue;
                    j.station = j.stationScene == sceneName ? ResolveStation(j.stationScene, j.stationPath) : null;
                }
                return;
            }

            // Клиент показывает очередь только текущей сцены.
            _jobs.RemoveAll(j => j == null || j.stationScene != sceneName);
            OnlineDataChannel.SendToHost("craft_queue_req", sceneName);
        }

        private void OnNetMessage(int sender, string type, string payload)
        {
            if (!OnlineSession.IsOnline) return;

            switch (type)
            {
                case "craft_start_req":
                    if (OnlineSession.IsHost) HandleCraftStartReq(sender, payload);
                    break;

                case "craft_cancel_req":
                    if (OnlineSession.IsHost) HandleCraftCancelReq(sender, payload);
                    break;

                case "craft_queue":
                    if (!OnlineSession.IsHost) ApplyCraftQueue(payload);
                    break;

                case "craft_queue_req":
                    if (OnlineSession.IsHost && !string.IsNullOrEmpty(payload))
                        OnlineDataChannel.SendToActor(sender, "craft_queue_all", EncodeAllCraftQueues(payload));
                    break;

                case "craft_queue_all":
                    if (!OnlineSession.IsHost) ApplyAllCraftQueues(payload);
                    break;

                case "craft_result":
                    if (!OnlineSession.IsHost)
                    {
                        CraftRecipe rec = FindRecipeById(payload);
                        if (rec != null) GiveRecipeResult(rec);
                    }
                    break;

                case "craft_reject":
                    if (!OnlineSession.IsHost)
                    {
                        CraftRecipe rec = FindRecipeById(payload);
                        if (rec != null) ReturnRecipeIngredients(rec);
                    }
                    break;
            }
        }

        private bool StartCraftOnline(CraftRecipe recipe, CraftingStation station, PlayerInventory inv)
        {
            if (inv == null || station == null) return false;

            List<ItemRequirement> required = AggregateIngredients(recipe);
            List<ItemRequirement> reserved = new List<ItemRequirement>();

            for (int i = 0; i < required.Count; i++)
            {
                ItemRequirement req = required[i];
                if (req.definition == null) continue;

                if (!inv.Remove(req.definition, req.count))
                {
                    for (int k = 0; k < reserved.Count; k++)
                        inv.TryAdd(reserved[k].definition, reserved[k].count);

                    if (logCrafts)
                        Debug.Log("[Crafting] Не хватило сырья для " + recipe.DisplayName + " - задание не создано");
                    return false;
                }

                reserved.Add(req);
            }

            string scene = SceneManager.GetActiveScene().name;
            string stationPath = OnlineWorldSync.BuildObjectPath(station.transform);

            if (OnlineSession.IsHost)
                HostAddCraftJob(scene, stationPath, recipe, OnlineSession.LocalActor, station.level);
            else
                OnlineDataChannel.SendToHost("craft_start_req",
                    scene + "|" + stationPath + "|" + recipe.id + "|" + station.level);

            if (logCrafts)
                Debug.Log("[Crafting] Запрос крафта: " + recipe.DisplayName);

            if (JobChanged != null) JobChanged();
            return true;
        }

        private void CancelOnlineJob(int index)
        {
            CraftJob job = _jobs[index];
            if (job == null || job.recipe == null) return;

            if (job.ownerActor != OnlineSession.LocalActor) return; // чужие задания не отменяем

            ReturnRecipeIngredients(job.recipe);
            _jobs.RemoveAt(index);

            if (OnlineSession.IsHost)
                BroadcastCraftQueue(job.stationScene, job.stationPath);
            else
                OnlineDataChannel.SendToHost("craft_cancel_req",
                    job.stationScene + "|" + job.stationPath + "|" + job.jobId);

            if (logCrafts) Debug.Log("[Crafting] Отменено: " + job.recipe.DisplayName);
            if (JobChanged != null) JobChanged();
        }

        private void TickOnlineCraft()
        {
            if (!OnlineSession.IsOnline) return;

            FlushPendingResults();

            if (OnlineSession.IsHost)
                TickHostJobs();
            else
                CancelOwnJobsIfFar();
        }

        private void CancelOwnJobsIfFar()
        {
            if (_jobs.Count == 0) return;

            int localActor = OnlineSession.LocalActor;
            Transform playerTransform = GetPlayerTransform();

            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                CraftJob job = _jobs[i];
                if (job == null || job.recipe == null) continue;
                if (job.ownerActor != localActor) continue;
                if (job.station == null) continue;

                Vector3 playerPos = playerTransform != null ? playerTransform.position : job.station.InteractionPoint;
                float limit = job.station.interactRadius + 1.5f;
                if (Vector3.Distance(playerPos, job.station.transform.position) > limit)
                    CancelOnlineJob(i);
            }
        }

        private void TickHostJobs()
        {
            if (_jobs.Count == 0)
            {
                _queueNetTimer = 0f;
                return;
            }

            // Хост сам отошёл от станции — отменяются только его собственные задания.
            Transform playerTransform = GetPlayerTransform();
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                CraftJob job = _jobs[i];
                if (job == null || job.recipe == null) continue;
                if (job.ownerActor != OnlineSession.LocalActor) continue;
                if (job.station == null) continue;

                Vector3 playerPos = playerTransform != null ? playerTransform.position : job.station.InteractionPoint;
                float limit = job.station.interactRadius + 1.5f;
                if (Vector3.Distance(playerPos, job.station.transform.position) > limit)
                {
                    ReturnRecipeIngredients(job.recipe);
                    _jobs.RemoveAt(i);
                    BroadcastCraftQueue(job.stationScene, job.stationPath);
                    if (JobChanged != null) JobChanged();
                }
            }

            if (_jobs.Count == 0) return;

            bool anyCompleted = false;
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                CraftJob job = _jobs[i];
                if (job == null || job.recipe == null)
                {
                    _jobs.RemoveAt(i);
                    continue;
                }

                // Крафт последовательный: в каждой станции работает только первое задание.
                if (!IsFirstJobOfStation(job)) continue;

                job.progress += Time.deltaTime / Mathf.Max(0.1f, job.recipe.craftTime);
                if (job.progress >= 1f)
                {
                    CompleteHostJob(job);
                    anyCompleted = true;
                }
            }

            _queueNetTimer += Time.deltaTime;
            if (anyCompleted || _queueNetTimer >= 0.25f)
            {
                _queueNetTimer = 0f;
                BroadcastAllCraftQueues();
            }

            if (JobChanged != null) JobChanged();
        }

        private bool IsFirstJobOfStation(CraftJob job)
        {
            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob other = _jobs[i];
                if (other == null) continue;
                if (other.stationScene != job.stationScene || other.stationPath != job.stationPath) continue;
                return ReferenceEquals(other, job);
            }
            return false;
        }

        private void CompleteHostJob(CraftJob job)
        {
            if (job == null) return;
            _jobs.Remove(job);

            CraftRecipe recipe = job.recipe;
            if (recipe != null)
            {
                if (recipe.upgradesStation)
                {
                    int cur = 1;
                    string stored = OnlineWorldSync.GetWorldStateValue(job.stationScene, job.stationPath, "stationlevel");
                    if (!string.IsNullOrEmpty(stored))
                    {
                        int v;
                        if (int.TryParse(stored, out v)) cur = v;
                    }
                    else if (job.station != null)
                    {
                        cur = job.station.level;
                    }

                    int next = Mathf.Clamp(cur + 1, 1, 3);
                    OnlineWorldSync.PublishState(job.stationScene, job.stationPath, "stationlevel", next.ToString());
                }
                else if (recipe.result != null)
                {
                    if (job.ownerActor == OnlineSession.LocalActor)
                        GiveRecipeResult(recipe);
                    else
                        OnlineDataChannel.SendToActor(job.ownerActor, "craft_result", recipe.id);
                }

                if (logCrafts) Debug.Log("[Crafting] Готово: " + recipe.DisplayName);
            }

            BroadcastCraftQueue(job.stationScene, job.stationPath);
            if (JobChanged != null) JobChanged();
        }

        private void GiveRecipeResult(CraftRecipe recipe)
        {
            if (recipe == null || recipe.result == null) return;
            _pendingResults.Add(new ItemRequirement(recipe.result, recipe.resultAmount));
            FlushPendingResults();
        }

        private void ReturnRecipeIngredients(CraftRecipe recipe)
        {
            if (recipe == null) return;

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            List<ItemRequirement> required = AggregateIngredients(recipe);
            for (int i = 0; i < required.Count; i++)
            {
                ItemRequirement req = required[i];
                if (req.definition == null || req.count <= 0) continue;

                int left = inv.TryAdd(req.definition, req.count);
                if (left > 0)
                    _pendingResults.Add(new ItemRequirement(req.definition, left));
            }

            FlushPendingResults();
        }

        private void HandleCraftStartReq(int sender, string payload)
        {
            if (!OnlineSession.IsHost || string.IsNullOrEmpty(payload)) return;

            string[] p = payload.Split('|');
            if (p.Length < 3) return;

            string scene = p[0];
            string stationPath = p[1];
            CraftRecipe recipe = FindRecipeById(p[2]);
            if (recipe == null) return;

            int levelHint = 1;
            if (p.Length > 3)
            {
                int parsed;
                if (int.TryParse(p[3], out parsed)) levelHint = parsed;
            }

            HostAddCraftJob(scene, stationPath, recipe, sender, levelHint);
        }

        private void HandleCraftCancelReq(int sender, string payload)
        {
            if (!OnlineSession.IsHost || string.IsNullOrEmpty(payload)) return;

            string[] p = payload.Split('|');
            if (p.Length < 3) return;

            string scene = p[0];
            string stationPath = p[1];
            int jobId;
            if (!int.TryParse(p[2], out jobId)) return;

            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob j = _jobs[i];
                if (j == null || j.jobId != jobId || j.ownerActor != sender) continue;

                _jobs.RemoveAt(i);
                BroadcastCraftQueue(scene, stationPath);
                if (JobChanged != null) JobChanged();
                return;
            }
        }

        private void HostAddCraftJob(string scene, string stationPath, CraftRecipe recipe, int ownerActor, int levelHint)
        {
            if (!OnlineSession.IsHost || recipe == null) return;

            int level = Mathf.Clamp(levelHint, 1, 3);
            string stored = OnlineWorldSync.GetWorldStateValue(scene, stationPath, "stationlevel");
            if (!string.IsNullOrEmpty(stored))
            {
                int v;
                if (int.TryParse(stored, out v)) level = Mathf.Clamp(v, 1, 3);
            }

            int count = 0;
            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob j = _jobs[i];
                if (j != null && j.stationScene == scene && j.stationPath == stationPath) count++;
            }

            if (count >= level)
            {
                if (ownerActor == OnlineSession.LocalActor)
                    ReturnRecipeIngredients(recipe);
                else
                    OnlineDataChannel.SendToActor(ownerActor, "craft_reject", recipe.id);
                return;
            }

            CraftJob job = new CraftJob(recipe, ResolveStation(scene, stationPath));
            job.ownerActor = ownerActor;
            job.jobId = _nextJobId++;
            job.stationScene = scene ?? string.Empty;
            job.stationPath = stationPath ?? string.Empty;
            _jobs.Add(job);

            if (logCrafts)
                Debug.Log("[Crafting] В очередь: " + recipe.DisplayName + " (" + (count + 1) + "/" + level + ")");

            BroadcastCraftQueue(scene, stationPath);
            if (JobChanged != null) JobChanged();
        }

        private static CraftingStation ResolveStation(string scene, string stationPath)
        {
            Transform t = OnlineWorldSync.FindSceneObject(scene, stationPath);
            return t != null ? t.GetComponent<CraftingStation>() : null;
        }

        public static CraftRecipe FindRecipeById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;

            if (_recipeLookup == null)
            {
                _recipeLookup = new Dictionary<string, CraftRecipe>();
                CraftRecipe[] recipes = Resources.LoadAll<CraftRecipe>("Crafting/Recipes");
                if (recipes != null)
                {
                    for (int i = 0; i < recipes.Length; i++)
                    {
                        CraftRecipe r = recipes[i];
                        if (r == null || string.IsNullOrEmpty(r.id)) continue;
                        _recipeLookup[r.id] = r;
                    }
                }
            }

            CraftRecipe found;
            return _recipeLookup.TryGetValue(id, out found) ? found : null;
        }

        private void BroadcastCraftQueue(string scene, string stationPath)
        {
            if (!OnlineSession.IsHost) return;
            if (string.IsNullOrEmpty(scene) || string.IsNullOrEmpty(stationPath)) return;

            string payload = scene + "|" + stationPath + "|" + EncodeEntries(scene, stationPath);
            OnlineDataChannel.BroadcastOthers("craft_queue", payload);
        }

        private void BroadcastAllCraftQueues()
        {
            if (!OnlineSession.IsHost) return;

            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob j = _jobs[i];
                if (j == null || j.recipe == null) continue;
                string key = j.stationScene + "|" + j.stationPath;
                if (!seen.Add(key)) continue;
                BroadcastCraftQueue(j.stationScene, j.stationPath);
            }
        }

        private string EncodeEntries(string scene, string stationPath)
        {
            StringBuilder sb = new StringBuilder();
            bool first = true;

            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob j = _jobs[i];
                if (j == null || j.recipe == null) continue;
                if (j.stationScene != scene || j.stationPath != stationPath) continue;

                if (!first) sb.Append(';');
                first = false;
                sb.Append(j.jobId).Append('~')
                  .Append(j.ownerActor).Append('~')
                  .Append(j.recipe.id).Append('~')
                  .Append(j.progress.ToString("R", CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        private string EncodeAllCraftQueues(string scene)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(scene ?? string.Empty).Append('\n');

            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < _jobs.Count; i++)
            {
                CraftJob j = _jobs[i];
                if (j == null || j.recipe == null) continue;
                if (j.stationScene != scene) continue;

                string stationPath = j.stationPath ?? string.Empty;
                if (!seen.Add(stationPath)) continue;

                sb.Append(stationPath).Append('|').Append(EncodeEntries(scene, stationPath)).Append('\n');
            }

            return sb.ToString();
        }

        private void ApplyCraftQueue(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;

            string[] p = payload.Split('|');
            if (p.Length < 3) return;

            string scene = p[0];
            string stationPath = p[1];
            string entries = p.Length > 3 ? string.Join("|", p, 2, p.Length - 2) : p[2];

            if (SceneManager.GetActiveScene().name != scene) return;

            _jobs.RemoveAll(j => j != null && j.stationScene == scene && j.stationPath == stationPath);
            ParseEntries(scene, stationPath, entries, _jobs);

            if (JobChanged != null) JobChanged();
        }

        private void ApplyAllCraftQueues(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;

            string[] lines = payload.Split('\n');
            if (lines.Length == 0) return;

            string scene = lines[0].Trim();
            if (string.IsNullOrEmpty(scene)) return;
            if (SceneManager.GetActiveScene().name != scene) return;

            _jobs.RemoveAll(j => j != null && j.stationScene == scene);

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) continue;

                string[] p = line.Split('|');
                if (p.Length < 2) continue;

                string stationPath = p[0];
                string entries = p.Length > 2 ? string.Join("|", p, 1, p.Length - 1) : string.Empty;
                ParseEntries(scene, stationPath, entries, _jobs);
            }

            if (JobChanged != null) JobChanged();
        }

        private void ParseEntries(string scene, string stationPath, string entries, List<CraftJob> target)
        {
            if (string.IsNullOrEmpty(entries) || target == null) return;

            CraftingStation station = ResolveStation(scene, stationPath);
            string[] items = entries.Split(';');

            for (int i = 0; i < items.Length; i++)
            {
                string item = items[i];
                if (string.IsNullOrEmpty(item)) continue;

                string[] f = item.Split('~');
                if (f.Length < 4) continue;

                int jobId, ownerActor;
                float progress;

                if (!int.TryParse(f[0], out jobId)) continue;
                if (!int.TryParse(f[1], out ownerActor)) continue;
                if (!float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out progress)) continue;

                CraftRecipe recipe = FindRecipeById(f[2]);
                if (recipe == null) continue;

                CraftJob job = new CraftJob(recipe, station);
                job.jobId = jobId;
                job.ownerActor = ownerActor;
                job.progress = Mathf.Clamp01(progress);
                job.stationScene = scene ?? string.Empty;
                job.stationPath = stationPath ?? string.Empty;
                target.Add(job);
            }
        }

        public void RemoveJobsOfOwner(int actor)
        {
            if (_jobs.Count == 0) return;

            bool changed = false;
            HashSet<string> stations = new HashSet<string>();

            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                CraftJob j = _jobs[i];
                if (j == null || j.ownerActor != actor) continue;

                stations.Add(j.stationScene + "|" + j.stationPath);
                _jobs.RemoveAt(i);
                changed = true;
            }

            if (!changed) return;

            if (OnlineSession.IsHost)
            {
                foreach (string key in stations)
                {
                    int sep = key.IndexOf('|');
                    if (sep < 0) continue;
                    BroadcastCraftQueue(key.Substring(0, sep), key.Substring(sep + 1));
                }
            }

            if (JobChanged != null) JobChanged();
        }

        /// <summary>Полностью очистить очередь (старт новой сессии/выход из комнаты).</summary>
        public void ClearAllJobs()
        {
            _jobs.Clear();
            _pendingResults.Clear();
            _nextJobId = 1;
            _queueNetTimer = 0f;
            if (JobChanged != null) JobChanged();
        }

        private void CompleteJob(CraftJob job)
        {
            _jobs.Remove(job);

            if (job.recipe != null && job.recipe.upgradesStation && job.station != null)
            {
                job.station.Upgrade();

                if (logCrafts)
                    Debug.Log("[Crafting] Верстак улучшен: уровень " + job.station.level +
                              ", очередь крафта " + job.station.MaxQueueSize);
            }
            else if (job.recipe != null && job.recipe.result != null)
            {
                PlayerInventory inv = PlayerInventory.Instance;
                if (inv != null)
                {
                    int left = inv.TryAdd(job.recipe.result, job.recipe.resultAmount);
                    if (left > 0)
                    {
                        // место в инвентаре могло занять что-то другое - результат не теряем,
                        // а ждём свободного места и докладываем при первой возможности
                        _pendingResults.Add(new ItemRequirement(job.recipe.result, left));

                        if (logCrafts)
                            Debug.LogWarning("[Crafting] Не хватило места в инвентаре для " +
                                             job.recipe.result.DisplayName + " (" + left +
                                             " шт ждут места в инвентаре)");
                    }
                }

                if (logCrafts)
                    Debug.Log("[Crafting] Готово: " + job.recipe.DisplayName);
            }

            job.reserved.Clear();

            if (JobChanged != null) JobChanged();
        }
    }
}
