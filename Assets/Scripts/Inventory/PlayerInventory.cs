using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Apocrife.Inventory
{
    /// <summary>Требование к предмету (используется в рецептах крафта).</summary>
    [Serializable]
    public struct ItemRequirement
    {
        public ItemDefinition definition;
        public int count;

        public ItemRequirement(ItemDefinition def, int amount)
        {
            definition = def;
            count = amount;
        }
    }

    /// <summary>Запись одного стека в JSON-сохранении.</summary>
    [Serializable]
    public class InventoryStackEntry
    {
        public string id;
        public int count;
    }

    /// <summary>Формат файла сохранения инвентаря.</summary>
    [Serializable]
    public class InventorySaveFile
    {
        public int version = 1;
        public List<InventoryStackEntry> slots = new List<InventoryStackEntry>();
        public List<InventoryStackEntry> armor = new List<InventoryStackEntry>();
    }

    /// <summary>
    /// Модель инвентаря игрока: сетка предметов, быстрые слоты (хотбар) и слоты брони.
    /// Умеет складывать/разделять предметы, экипировать и сохраняться в JSON.
    ///
    /// Раскладка индексов в _slots:
    ///   0 .. GridSize-1     — основная сетка (в UI рисуется сеткой)
    ///   GridSize .. Total-1  — хотбар (нижние быстрые слоты, клавиши 1..6)
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerInventory : MonoBehaviour
    {
        public const int GridSize = 30;
        public const int HotbarSize = 6;
        public const int ArmorSize = 5;
        public const int TotalSlots = GridSize + HotbarSize;
        public const int SaveVersion = 1;

        /// <summary>Единственный инвентарь в сцене.</summary>
        public static PlayerInventory Instance { get; private set; }

        [SerializeField] private ItemStack[] _slots = new ItemStack[TotalSlots];
        [SerializeField] private ItemStack[] _armor = new ItemStack[ArmorSize];

        /// <summary>Слот 0..TotalSlots-1 (сетка + хотбар).</summary>
        public ItemStack[] Slots => _slots;

        /// <summary>Слоты брони: 0=Head, 1=Chest, 2=Legs, 3=Hands, 4=Feet.</summary>
        public ItemStack[] Armor => _armor;

        /// <summary>Событие при любом изменении содержимого.</summary>
        public event Action OnChanged;

        /// <summary>Событие при попытке использовать предмет (клик по предмету).</summary>
        public event Action<ItemStack> OnUseItem;

        public static string SavePath => Path.Combine(Application.persistentDataPath, "inventory.json");

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsureSize();
            LoadFromDisk();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void EnsureSize()
        {
            if (_slots == null || _slots.Length != TotalSlots)
            {
                ItemStack[] resized = new ItemStack[TotalSlots];
                if (_slots != null)
                {
                    for (int i = 0; i < Mathf.Min(_slots.Length, TotalSlots); i++)
                        resized[i] = _slots[i];
                }
                _slots = resized;
            }

            if (_armor == null || _armor.Length != ArmorSize)
            {
                ItemStack[] resized = new ItemStack[ArmorSize];
                if (_armor != null)
                {
                    for (int i = 0; i < Mathf.Min(_armor.Length, ArmorSize); i++)
                        resized[i] = _armor[i];
                }
                _armor = resized;
            }
        }

        private void Changed()
        {
            if (OnChanged != null) OnChanged();
        }

        // ------------------------------------------------------------------ доступ

        public ItemStack GetStack(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slots.Length) return null;
            return _slots[slotIndex];
        }

        public ItemStack GetArmorStack(int armorIndex)
        {
            if (armorIndex < 0 || armorIndex >= _armor.Length) return null;
            return _armor[armorIndex];
        }

        /// <summary>Индекс слота брони для типа, -1 если такого слота нет.</summary>
        public static int ArmorIndexFor(ArmorSlotType type)
        {
            switch (type)
            {
                case ArmorSlotType.Head: return 0;
                case ArmorSlotType.Chest: return 1;
                case ArmorSlotType.Legs: return 2;
                case ArmorSlotType.Hands: return 3;
                case ArmorSlotType.Feet: return 4;
                default: return -1;
            }
        }

        public float TotalWeight
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i] != null && !_slots[i].IsEmpty)
                        sum += _slots[i].definition.weight * _slots[i].count;
                }
                return sum;
            }
        }

        // ------------------------------------------------------------------ добавление/удаление

        /// <summary>Добавить предметы. Возвращает количество, которое не влезло.</summary>
        public int TryAdd(ItemDefinition def, int count)
        {
            if (def == null || count <= 0) return count;

            int maxStack = Mathf.Max(1, def.maxStack);
            int remaining = count;

            // 1) доливаем в существующие стаки
            for (int i = 0; i < _slots.Length && remaining > 0; i++)
            {
                ItemStack s = _slots[i];
                if (s == null || s.IsEmpty) continue;
                if (!s.CanStack(def)) continue;

                int space = s.Space;
                if (space <= 0) continue;

                int take = Mathf.Min(space, remaining);
                s.count += take;
                remaining -= take;
            }

            // 2) занимаем пустые слоты
            for (int i = 0; i < _slots.Length && remaining > 0; i++)
            {
                if (_slots[i] != null && !_slots[i].IsEmpty) continue;

                int take = Mathf.Min(maxStack, remaining);
                _slots[i] = new ItemStack(def, take);
                remaining -= take;
            }

            if (remaining != count) Changed();
            return remaining;
        }

        /// <summary>
        /// Положить предметы в конкретный слот (перетаскивание из мира).
        /// false - слот занят другим предметом или некуда класть.
        /// </summary>
        public bool TryAddAt(int index, ItemDefinition def, int count)
        {
            if (def == null || count <= 0) return false;
            if (index < 0 || index >= _slots.Length) return false;

            int maxStack = Mathf.Max(1, def.maxStack);
            int remaining = count;

            ItemStack existing = _slots[index];
            if (existing != null && !existing.IsEmpty)
            {
                if (!existing.CanStack(def)) return false;

                int space = existing.Space;
                if (space <= 0) return false;

                int take = Mathf.Min(space, remaining);
                existing.count += take;
                remaining -= take;

                // остаток уходит в первый свободный слот
                if (remaining > 0)
                {
                    int left = TryAdd(def, remaining);
                    if (left > 0) return false;
                    remaining = 0;
                }
            }
            else
            {
                int take = Mathf.Min(maxStack, remaining);
                _slots[index] = new ItemStack(def, take);
                remaining -= take;

                if (remaining > 0)
                {
                    int left = TryAdd(def, remaining);
                    if (left > 0) return false;
                }
            }

            Changed();
            return true;
        }

        /// <summary>Сколько таких предметов есть в инвентаре (в слотах брони не считаются).</summary>
        public int CountOf(ItemDefinition def)
        {
            if (def == null) return 0;
            int total = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                ItemStack s = _slots[i];
                if (s == null || s.IsEmpty) continue;
                if (s.definition.id == def.id) total += s.count;
            }
            return total;
        }

        /// <summary>Есть ли все нужные предметы.</summary>
        public bool HasAll(IEnumerable<ItemRequirement> requirements)
        {
            if (requirements == null) return true;
            foreach (ItemRequirement req in requirements)
            {
                if (req.definition == null) continue;
                if (CountOf(req.definition) < req.count) return false;
            }
            return true;
        }

        /// <summary>Убрать предметы. Если не хватает — ничего не трогает и возвращает false.</summary>
        public bool Remove(ItemDefinition def, int count)
        {
            if (def == null || count <= 0) return true;
            if (CountOf(def) < count) return false;

            int left = count;
            for (int i = 0; i < _slots.Length && left > 0; i++)
            {
                ItemStack s = _slots[i];
                if (s == null || s.IsEmpty) continue;
                if (s.definition.id != def.id) continue;

                int take = Mathf.Min(s.count, left);
                s.count -= take;
                left -= take;

                if (s.count <= 0) _slots[i] = null;
            }

            Changed();
            return true;
        }

        // ------------------------------------------------------------------ перемещения

        /// <summary>Переместить/объединить/поменять местами два слота.</summary>
        public void MoveOrMerge(int from, int to)
        {
            if (from < 0 || from >= _slots.Length) return;
            if (to < 0 || to >= _slots.Length) return;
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

            Changed();
        }

        /// <summary>Разделить стек пополам: половина уходит в первый свободный слот.</summary>
        public bool SplitStack(int index)
        {
            if (index < 0 || index >= _slots.Length) return false;

            ItemStack s = _slots[index];
            if (s == null || s.IsEmpty || s.count < 2) return false;

            return SplitStack(index, s.count / 2);
        }

        /// <summary>
        /// Отделить <paramref name="amount"/> штук из слота в свободный слот.
        /// Используется пунктом контекстного меню "Разделить стек".
        /// </summary>
        public bool SplitStack(int index, int amount)
        {
            if (index < 0 || index >= _slots.Length) return false;

            ItemStack s = _slots[index];
            if (s == null || s.IsEmpty) return false;

            if (amount <= 0) amount = 1;
            if (amount >= s.count) return false;

            int free = FindEmptySlot();
            if (free < 0) return false;

            s.count -= amount;
            _slots[free] = new ItemStack(s.definition, amount);

            Changed();
            return true;
        }

        /// <summary>Выбросить одну штуку из слота (возвращает снятый стек).</summary>
        public ItemStack TakeOne(int index)
        {
            if (index < 0 || index >= _slots.Length) return null;

            ItemStack s = _slots[index];
            if (s == null || s.IsEmpty) return null;

            ItemStack taken = new ItemStack(s.definition, 1);
            s.count -= 1;
            if (s.count <= 0) _slots[index] = null;

            Changed();
            return taken;
        }

        /// <summary>Забрать весь стек из слота (возвращает снятый стек).</summary>
        public ItemStack TakeAll(int index)
        {
            if (index < 0 || index >= _slots.Length) return null;

            ItemStack s = _slots[index];
            if (s == null || s.IsEmpty) return null;

            ItemStack taken = new ItemStack(s.definition, s.count);
            _slots[index] = null;

            Changed();
            return taken;
        }

        public int FindEmptySlot()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] == null || _slots[i].IsEmpty) return i;
            }
            return -1;
        }

        // ------------------------------------------------------------------ экипировка

        /// <summary>Надеть предмет из слота. Возвращает true, если экипировка удалась.</summary>
        public bool Equip(int index)
        {
            if (index < 0 || index >= _slots.Length) return false;

            ItemStack s = _slots[index];
            if (s == null || s.IsEmpty) return false;

            ItemDefinition def = s.definition;
            if (!def.IsEquippable) return false;

            int armorIndex = ArmorIndexFor(def.armorSlot);
            if (armorIndex < 0) return false;

            ItemStack current = _armor[armorIndex];
            _armor[armorIndex] = new ItemStack(def, 1);
            _slots[index] = (current != null && !current.IsEmpty) ? current : null;

            Changed();
            return true;
        }

        /// <summary>Снять экипировку из слота брони в свободный слот инвентаря.</summary>
        public bool Unequip(int armorIndex)
        {
            if (armorIndex < 0 || armorIndex >= _armor.Length) return false;

            ItemStack s = _armor[armorIndex];
            if (s == null || s.IsEmpty) return false;

            int free = FindEmptySlot();
            if (free < 0) return false;

            _slots[free] = new ItemStack(s.definition, s.count);
            _armor[armorIndex] = null;

            Changed();
            return true;
        }

        /// <summary>Использовать предмет (клик/ПКМ). Базовое поведение — экипировка.</summary>
        public void Use(int index)
        {
            if (index < 0 || index >= _slots.Length) return;

            ItemStack s = _slots[index];
            if (s == null || s.IsEmpty) return;

            if (s.definition.IsEquippable)
            {
                Equip(index);
                return;
            }

            if (OnUseItem != null) OnUseItem(s);
        }

        // ------------------------------------------------------------------ сохранение

        public void SaveToDisk()
        {
            try
            {
                InventorySaveFile file = new InventorySaveFile();
                file.version = SaveVersion;

                // Слоты пишем строго по позициям, включая пустые.
                // Загрузчик читает файл тоже по позициям, а если писать только
                // непустые слоты подряд - предмет из хотбара "уезжает" в сетку.
                for (int i = 0; i < _slots.Length; i++)
                {
                    ItemStack s = _slots[i];
                    if (s == null || s.IsEmpty)
                    {
                        file.slots.Add(new InventoryStackEntry { id = "", count = 0 });
                        continue;
                    }
                    file.slots.Add(new InventoryStackEntry { id = s.definition.SafeId, count = s.count });
                }

                for (int i = 0; i < _armor.Length; i++)
                {
                    ItemStack s = _armor[i];
                    if (s == null || s.IsEmpty)
                    {
                        file.armor.Add(new InventoryStackEntry { id = "", count = 0 });
                        continue;
                    }
                    file.armor.Add(new InventoryStackEntry { id = s.definition.SafeId, count = s.count });
                }

                string json = JsonUtility.ToJson(file, true);
                File.WriteAllText(SavePath, json);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Inventory] Не удалось сохранить инвентарь: " + e.Message);
            }
        }

        public void LoadFromDisk()
        {
            try
            {
                if (!File.Exists(SavePath)) return;

                string json = File.ReadAllText(SavePath);
                if (string.IsNullOrEmpty(json)) return;

                InventorySaveFile file = JsonUtility.FromJson<InventorySaveFile>(json);
                if (file == null) return;

                for (int i = 0; i < _slots.Length; i++) _slots[i] = null;
                for (int i = 0; i < _armor.Length; i++) _armor[i] = null;

                if (file.slots != null)
                {
                    for (int i = 0; i < file.slots.Count && i < _slots.Length; i++)
                    {
                        InventoryStackEntry e = file.slots[i];
                        if (e == null) continue;
                        ItemDefinition def = ItemRegistry.Get(e.id);
                        if (def == null) continue;
                        _slots[i] = new ItemStack(def, e.count);
                    }
                }

                if (file.armor != null)
                {
                    for (int i = 0; i < file.armor.Count && i < _armor.Length; i++)
                    {
                        InventoryStackEntry e = file.armor[i];
                        if (e == null) continue;
                        ItemDefinition def = ItemRegistry.Get(e.id);
                        if (def == null) continue;
                        _armor[i] = new ItemStack(def, e.count);
                    }
                }

                Changed();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Inventory] Не удалось загрузить инвентарь: " + e.Message);
            }
        }

        /// <summary>Очистить инвентарь (используется в дев-режиме и при сбросе).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _slots.Length; i++) _slots[i] = null;
            for (int i = 0; i < _armor.Length; i++) _armor[i] = null;
            Changed();
        }
    }
}
