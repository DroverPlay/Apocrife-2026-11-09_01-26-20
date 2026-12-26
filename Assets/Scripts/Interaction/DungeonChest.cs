using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Apocrife.Inventory;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Сундук данжа: открытие/закрытие крышки по клавише E через общую систему
    /// взаимодействия (InteractionTarget + PlayerInteraction) и инвентарь на 5 слотов.
    /// Содержимое изначально пустое (наполнение будет добавлено позже).
    /// </summary>
    public class DungeonChest : InteractionTarget
    {
        public const int SlotCount = 5;

        [Header("Крышка")]
        [Tooltip("Дочерний объект крышки (pivot на петлях)")]
        public Transform lid;

        [Tooltip("Угол открытия крышки вокруг локальной оси X, градусы (отрицательный — вверх)")]
        public float openAngle = -80f;

        [Tooltip("Длительность открытия/закрытия, секунды")]
        [Min(0.01f)] public float openDuration = 0.4f;

        [Tooltip("Текущее состояние: сундук открыт")]
        public bool isOpen;

        [Tooltip("Не переключать сундук во время анимации")]
        public bool blockDuringAnimation = true;

        [Header("Наполнение")]
        [Tooltip("Переопределение таблицы дропа. Пусто — используется Resources/Dungeon/ChestLootTable")]
        public ChestLootTable lootTableOverride;

        [Tooltip("Заполнять сундук случайным дропом при старте (один раз)")]
        public bool generateLootOnStart = true;

        [Tooltip("Писать в консоль результат генерации дропа этого сундука")]
        public bool logLootRoll = false;

        private readonly ItemStack[] _slots = new ItemStack[SlotCount];
        private Quaternion _closedRotation;
        private Quaternion _openRotation;
        private float _t;
        private bool _initialized;
        private bool _lootGenerated;
        private bool _suppressSync;

        public override Vector3 FocusPoint
        {
            get { return transform.TransformPoint(new Vector3(0f, 0.35f, 0f)); }
        }

        public bool IsAnimating
        {
            get
            {
                EnsureInitialized();
                return !Mathf.Approximately(_t, isOpen ? 1f : 0f);
            }
        }

        public override bool IsAvailable
        {
            get { return base.IsAvailable && (!blockDuringAnimation || !IsAnimating); }
        }

        public override string Prompt
        {
            get
            {
                string action = isOpen ? "закрыть сундук" : "открыть сундук";
                if (interactKey == KeyCode.None) return action;
                return "Нажмите " + interactKey.ToString() + " чтобы " + action;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _initialized = false;
        }

        private void Start()
        {
            EnsureInitialized();

            if (OnlineSession.IsOnline && generateLootOnStart)
            {
                StartCoroutine(GenerateLootWhenSeedReadyOnline());
                return;
            }

            EnsureLootGenerated();
        }

        // В онлайне лут должен совпадать у всех игроков: ждём общий сид сцены.
        private IEnumerator GenerateLootWhenSeedReadyOnline()
        {
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            while (OnlineSession.IsOnline)
            {
                if (OnlineWorldSync.GetSceneSeed(scene) != 0) break;
                yield return null;
            }
            EnsureLootGenerated();
        }

        private void Update()
        {
            EnsureInitialized();

            float target = isOpen ? 1f : 0f;
            if (Mathf.Approximately(_t, target)) return;

            float step = openDuration > 0.001f ? Time.deltaTime / openDuration : 1f;
            _t = Mathf.MoveTowards(_t, target, step);
            ApplyLidRotation();
        }

        public override bool Interact()
        {
            EnsureInitialized();

            if (blockDuringAnimation && IsAnimating) return false;

            bool open = !isOpen;
            isOpen = open;
            if (open)
            {
                ChestUI.Open(this);
            }
            else
            {
                ChestUI.CloseIfCurrent(this);
            }

            if (OnlineSession.IsOnline)
                OnlineWorldSync.RequestChestOpen(this, open);

            return true;
        }

        /// <summary>Закрыть сундук из UI (крышка плавно опустится).</summary>
        public void SetClosedFromUI()
        {
            EnsureInitialized();
            isOpen = false;
        }

        /// <summary>Мгновенно перевести крышку в нужное состояние (без анимации).</summary>
        public void SetOpenImmediate(bool open)
        {
            EnsureInitialized();
            isOpen = open;
            _t = open ? 1f : 0f;
            ApplyLidRotation();
        }

        /// <summary>Применить открытие/закрытие с другого клиента (без локального действия игрока).</summary>
        public void ApplyRemoteOpen(bool open)
        {
            EnsureInitialized();
            isOpen = open;
            if (!open) ChestUI.CloseIfCurrent(this);
        }

        /// <summary>Сериализовать слоты сундука для сетевой синхронизации (индексы слотов сохраняются).</summary>
        public string SerializeSlots()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < SlotCount; i++)
            {
                if (i > 0) sb.Append(';');
                ItemStack s = _slots[i];
                if (s != null && !s.IsEmpty)
                {
                    sb.Append(s.definition.SafeId);
                    sb.Append(':');
                    sb.Append(s.count);
                }
            }
            return sb.ToString();
        }

        /// <summary>Применить состояние слотов, полученное от другого игрока.</summary>
        public void ApplyRemoteSlots(string data)
        {
            bool prevSuppress = _suppressSync;
            _suppressSync = true;
            try
            {
                _lootGenerated = true;
                for (int i = 0; i < SlotCount; i++) _slots[i] = null;

                if (!string.IsNullOrEmpty(data))
                {
                    string[] parts = data.Split(';');
                    for (int i = 0; i < parts.Length && i < SlotCount; i++)
                    {
                        string part = parts[i];
                        if (string.IsNullOrEmpty(part)) continue;

                        int sep = part.LastIndexOf(':');
                        if (sep <= 0) continue;

                        string id = part.Substring(0, sep);
                        int count;
                        if (!int.TryParse(part.Substring(sep + 1), out count) || count <= 0) continue;

                        ItemDefinition def = ItemRegistry.Get(id);
                        if (def == null) continue;

                        _slots[i] = new ItemStack(def, count);
                    }
                }
            }
            finally
            {
                _suppressSync = prevSuppress;
            }
        }

        private void NotifySlotsChanged()
        {
            if (_suppressSync || !OnlineSession.IsOnline) return;
            OnlineWorldSync.RequestChestSlots(this);
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;

            if (lid != null)
            {
                _closedRotation = lid.localRotation;
                _openRotation = _closedRotation * Quaternion.Euler(openAngle, 0f, 0f);
            }
            _t = isOpen ? 1f : 0f;
            _initialized = true;
        }

        private void ApplyLidRotation()
        {
            if (lid == null) return;
            float eased = Mathf.SmoothStep(0f, 1f, _t);
            lid.localRotation = Quaternion.Slerp(_closedRotation, _openRotation, eased);
        }

        // ------------------------------------------------------------------ случайное наполнение

        private void EnsureLootGenerated()
        {
            if (_lootGenerated) return;
            _lootGenerated = true;
            if (!generateLootOnStart) return;
            GenerateLoot();
        }

        /// <summary>
        /// Заполнить сундук по таблице дропа. Пустой сундук получает случайный набор один раз;
        /// уже заполненный (например, вручную в сцене) не перезаписывается.
        /// </summary>
        public void GenerateLoot()
        {
            if (HasAnyItem()) return;

            bool prevSuppress = _suppressSync;
            _suppressSync = true;
            try
            {
                GenerateLootCore();
            }
            finally
            {
                _suppressSync = prevSuppress;
            }
        }

        private void GenerateLootCore()
        {
            ChestLootTable table = lootTableOverride != null
                ? lootTableOverride
                : Resources.Load<ChestLootTable>("Dungeon/ChestLootTable");
            if (table == null)
            {
                Debug.LogWarning("[ChestLoot] Таблица дропа не найдена (Resources/Dungeon/ChestLootTable).");
                return;
            }

            // В онлайне лут детерминирован: сид сцены + путь сундука дают одинаковый набор у всех.
            int lootSeed = table.fixedSeed;
            if (lootSeed == 0 && OnlineSession.IsOnline)
            {
                string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                int sceneSeed = OnlineWorldSync.GetSceneSeed(scene);
                if (sceneSeed != 0)
                    lootSeed = OnlineWorldSync.MakeStableSeed(sceneSeed, OnlineWorldSync.BuildObjectPath(transform));
            }

            System.Random rng = lootSeed != 0
                ? new System.Random(lootSeed)
                : new System.Random();
            bool log = logLootRoll || table.logLoot;

            if (table.categories == null) return;
            for (int c = 0; c < table.categories.Count; c++)
            {
                ChestLootTable.Category category = table.categories[c];
                if (category == null || category.items == null || category.items.Count == 0) continue;
                if (category.chancePercent <= 0f) continue;
                if (rng.NextDouble() * 100.0 >= category.chancePercent) continue;

                int minStacks = Mathf.Max(1, category.minStacks);
                int maxStacks = Mathf.Max(minStacks, category.maxStacks);
                int stacks = Range(rng, minStacks, maxStacks);

                for (int s = 0; s < stacks; s++)
                {
                    ChestLootTable.Entry entry = PickEntry(category.items, rng);
                    if (entry == null) break;

                    if (entry.weight <= 0f) break;
                    ItemDefinition def = ItemRegistry.Get(entry.itemId);
                    if (def == null)
                    {
                        Debug.LogWarning("[ChestLoot] Неизвестный itemId в таблице дропа: " + entry.itemId);
                        continue;
                    }

                    int minCount = Mathf.Max(1, entry.minCount);
                    int maxCount = Mathf.Max(minCount, entry.maxCount);
                    int count = Range(rng, minCount, maxCount);
                    int leftover = TryAddItem(def, count);
                    int added = count - leftover;

                    if (log)
                    {
                        string suffix = leftover > 0 ? " (не влезло: " + leftover + ")" : "";
                        Debug.Log("[ChestLoot] " + name + " / " + category.name + ": " +
                                  def.SafeId + " x" + added + suffix);
                    }

                    if (added <= 0 || leftover > 0) break;
                }
            }
        }

        private static ChestLootTable.Entry PickEntry(List<ChestLootTable.Entry> entries, System.Random rng)
        {
            double total = 0.0;
            for (int i = 0; i < entries.Count; i++)
            {
                ChestLootTable.Entry e = entries[i];
                if (e == null || !e.enabled || e.weight <= 0f) continue;
                total += e.weight;
            }
            if (total <= 0.0) return null;

            double roll = rng.NextDouble() * total;
            ChestLootTable.Entry last = null;
            for (int i = 0; i < entries.Count; i++)
            {
                ChestLootTable.Entry e = entries[i];
                if (e == null || !e.enabled || e.weight <= 0f) continue;
                last = e;
                roll -= e.weight;
                if (roll <= 0.0) return e;
            }
            return last;
        }

        private static int Range(System.Random rng, int minInclusive, int maxInclusive)
        {
            if (maxInclusive <= minInclusive) return minInclusive;
            return rng.Next(minInclusive, maxInclusive + 1);
        }

        private bool HasAnyItem()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] != null && !_slots[i].IsEmpty) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ слоты (5 шт.)

        public ItemStack GetSlot(int index)
        {
            if (index < 0 || index >= SlotCount) return null;
            return _slots[index];
        }

        /// <summary>Положить предметы в сундук. Возвращает количество, которое не влезло.</summary>
        public int TryAddItem(ItemDefinition def, int count)
        {
            if (def == null || count <= 0) return count;

            int maxStack = Mathf.Max(1, def.maxStack);
            int remaining = count;

            for (int i = 0; i < SlotCount && remaining > 0; i++)
            {
                ItemStack s = _slots[i];
                if (s == null || s.IsEmpty) continue;
                if (!s.CanStack(def)) continue;

                int take = Mathf.Min(s.Space, remaining);
                if (take <= 0) continue;
                s.count += take;
                remaining -= take;
            }

            for (int i = 0; i < SlotCount && remaining > 0; i++)
            {
                ItemStack s = _slots[i];
                if (s != null && !s.IsEmpty) continue;

                int take = Mathf.Min(maxStack, remaining);
                _slots[i] = new ItemStack(def, take);
                remaining -= take;
            }

            NotifySlotsChanged();
            return remaining;
        }

        /// <summary>Забрать весь стек из слота сундука.</summary>
        public ItemStack TakeAllFromSlot(int index)
        {
            if (index < 0 || index >= SlotCount) return null;
            ItemStack s = _slots[index];
            if (s == null || s.IsEmpty) return null;

            ItemStack taken = new ItemStack(s.definition, s.count);
            _slots[index] = null;
            NotifySlotsChanged();
            return taken;
        }

        /// <summary>
        /// Положить предметы в конкретный слот (drag-and-drop).
        /// Возвращает количество, которое не удалось положить.
        /// </summary>
        public int AddToSlot(int index, ItemDefinition def, int count)
        {
            if (index < 0 || index >= SlotCount) return count;
            if (def == null || count <= 0) return count;

            int maxStack = Mathf.Max(1, def.maxStack);
            ItemStack s = _slots[index];

            if (s == null || s.IsEmpty)
            {
                int take = Mathf.Min(maxStack, count);
                _slots[index] = new ItemStack(def, take);
                NotifySlotsChanged();
                return count - take;
            }

            if (s.CanStack(def))
            {
                int take = Mathf.Min(s.Space, count);
                s.count += take;
                NotifySlotsChanged();
                return count - take;
            }

            return count;
        }

        /// <summary>Переместить/объединить/поменять местами два слота сундука.</summary>
        public void MoveOrMerge(int from, int to)
        {
            if (from < 0 || from >= SlotCount) return;
            if (to < 0 || to >= SlotCount) return;
            if (from == to) return;

            ItemStack src = _slots[from];
            if (src == null || src.IsEmpty) return;

            ItemStack dst = _slots[to];

            if (dst == null || dst.IsEmpty)
            {
                _slots[to] = src;
                _slots[from] = null;
            }
            else if (src.CanStack(dst.definition))
            {
                int move = Mathf.Min(dst.Space, src.count);
                if (move > 0)
                {
                    dst.count += move;
                    src.count -= move;
                    if (src.count <= 0) _slots[from] = null;
                }
            }
            else
            {
                _slots[to] = src;
                _slots[from] = dst;
            }

            NotifySlotsChanged();
        }
    }
}
