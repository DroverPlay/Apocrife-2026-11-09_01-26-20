using System;
using System.Collections.Generic;
using UnityEngine;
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
        }

        private void OnDestroy()
        {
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

            // очередь заполнена
            int max = station != null ? station.MaxQueueSize : 1;
            if (!ignoreQueue && _jobs.Count >= max)
            {
                reason = "Очередь заполнена (" + max + ")";
                return false;
            }

            for (int i = 0; i < recipe.ingredients.Count; i++)
            {
                CraftIngredient ing = recipe.ingredients[i];
                if (ing == null || ing.item == null) continue;

                int have = inv.CountOf(ing.item);
                if (have < ing.count)
                {
                    reason = string.Format("Не хватает: {0} ({1}/{2})", ing.item.DisplayName, have, ing.count);
                    return false;
                }
            }

            // результат должен куда-то поместиться
            if (!recipe.upgradesStation)
            {
                int free = CountFreeSpace(inv, recipe.result);
                if (free < recipe.resultAmount)
                {
                    reason = "Нет свободных слотов";
                    return false;
                }
            }

            return true;
        }

        private static int CountFreeSpace(PlayerInventory inv, ItemDefinition def)
        {
            if (def == null) return 0;

            int space = 0;
            for (int i = 0; i < inv.Slots.Length; i++)
            {
                ItemStack s = inv.Slots[i];
                if (s == null || s.IsEmpty)
                {
                    space += Mathf.Max(1, def.maxStack);
                    continue;
                }

                if (s.definition != null && s.definition.id == def.id)
                    space += s.Space;
            }
            return space;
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
            CraftJob job = new CraftJob(recipe, station);

            for (int i = 0; i < recipe.ingredients.Count; i++)
            {
                CraftIngredient ing = recipe.ingredients[i];
                if (ing == null || ing.item == null) continue;

                inv.Remove(ing.item, ing.count);
                job.reserved.Add(new ItemRequirement(ing.item, ing.count));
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

            CraftJob job = _jobs[index];
            _jobs.RemoveAt(index);

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv != null)
            {
                for (int i = 0; i < job.reserved.Count; i++)
                {
                    if (job.reserved[i].definition == null) continue;
                    inv.TryAdd(job.reserved[i].definition, job.reserved[i].count);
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
            running = false;
            queued = false;
            progress = 0f;
            position = -1;

            if (recipe == null) return;

            for (int i = 0; i < _jobs.Count; i++)
            {
                if (_jobs[i] == null || _jobs[i].recipe != recipe) continue;

                queued = true;
                position = i;
                progress = _jobs[i].progress;
                running = i == 0;
                return;
            }
        }

        private void TickJobs()
        {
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
                        Debug.LogWarning("[Crafting] Не хватило места в инвентаре для " +
                                         job.recipe.result.DisplayName + " (" + left + " шт осталось лишними)");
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
