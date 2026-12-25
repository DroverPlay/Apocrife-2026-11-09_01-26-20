using System;
using System.Collections.Generic;
using UnityEngine;
using Apocrife.Inventory;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Таблица случайного наполнения сундуков данжа.
    /// Ассет лежит в Resources/Dungeon/ChestLootTable и подхватывается DungeonChest автоматически.
    /// Шансы, веса и количества можно менять в Inspector без правки кода.
    /// </summary>
    [CreateAssetMenu(fileName = "ChestLootTable", menuName = "Apocrife/Dungeon/Chest Loot Table", order = 20)]
    public class ChestLootTable : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("ID предмета из Resources/Items (например, mat_plastic)")]
            public string itemId;

            [Tooltip("Вес при выборе внутри категории: шанс = weight / сумма весов")]
            [Min(0f)] public float weight = 1f;

            [Min(1)] public int minCount = 1;
            [Min(1)] public int maxCount = 1;
            public bool enabled = true;
        }

        [Serializable]
        public class Category
        {
            public string name;

            [Tooltip("Шанс появления категории в сундуке, %")]
            [Range(0f, 100f)] public float chancePercent = 50f;

            [Tooltip("Минимум стеков из этой категории за один сундук")]
            [Min(1)] public int minStacks = 1;

            [Tooltip("Максимум стеков из этой категории за один сундук (всего слотов в сундуке 5)")]
            [Min(1)] public int maxStacks = 1;

            public List<Entry> items = new List<Entry>();
        }

        [Header("Категории дропа")]
        public List<Category> categories = new List<Category>();

        [Header("Отладка")]
        [Tooltip("0 = обычный случайный разброс; ненулевое значение — воспроизводимый тест")]
        public int fixedSeed = 0;

        [Tooltip("Писать в консоль, что выпало в сундуке")]
        public bool logLoot = false;

        /// <summary>
        /// Заполняет таблицу согласованными значениями по умолчанию:
        /// сырьё 50% (5 видов, 2–8 шт.), полуфабрикаты 20% (18 видов, 1–2 шт., болты 3–6),
        /// готовые детали 2% (25 видов, 1 шт.).
        /// </summary>
        [ContextMenu("Заполнить значениями по умолчанию")]
        public void ResetToDefaults()
        {
            categories = new List<Category>
            {
                new Category
                {
                    name = "Сырьё",
                    chancePercent = 50f,
                    minStacks = 1,
                    maxStacks = 1,
                    items = new List<Entry>
                    {
                        EntryOf("mat_plastic", 2, 8),
                        EntryOf("mat_wood", 2, 8),
                        EntryOf("mat_glass", 2, 8),
                        EntryOf("mat_rubber", 2, 8),
                        EntryOf("mat_metal", 2, 8)
                    }
                },
                new Category
                {
                    name = "Полуфабрикаты",
                    chancePercent = 20f,
                    minStacks = 1,
                    maxStacks = 1,
                    items = new List<Entry>
                    {
                        EntryOf("semi_brake_caliper", 1, 2),
                        EntryOf("semi_brake_disc", 1, 2),
                        EntryOf("semi_cabin_shell", 1, 2),
                        EntryOf("semi_control_arm", 1, 2),
                        EntryOf("semi_exhaust_pipe", 1, 2),
                        EntryOf("semi_glass_pane", 1, 2),
                        EntryOf("semi_lens", 1, 2),
                        EntryOf("semi_metal_frame", 1, 2),
                        EntryOf("semi_metal_plate", 1, 2),
                        EntryOf("semi_metal_rod", 1, 2),
                        EntryOf("semi_molded_plastic", 1, 2),
                        EntryOf("semi_rubber_hose", 1, 2),
                        EntryOf("semi_soft_goods", 1, 2),
                        EntryOf("semi_spring", 1, 2),
                        EntryOf("semi_subframe", 1, 2),
                        EntryOf("semi_swaybar", 1, 2),
                        EntryOf("semi_wiring", 1, 2),
                        EntryOf("mat_bolt", 3, 6)
                    }
                },
                new Category
                {
                    name = "Готовые детали",
                    chancePercent = 2f,
                    minStacks = 1,
                    maxStacks = 1,
                    items = new List<Entry>
                    {
                        EntryOf("part_Brakes", 1, 1),
                        EntryOf("part_Bumper_Front", 1, 1),
                        EntryOf("part_Bumper_Rear", 1, 1),
                        EntryOf("part_Door_FL", 1, 1),
                        EntryOf("part_Door_RL", 1, 1),
                        EntryOf("part_Exhaust", 1, 1),
                        EntryOf("part_Fender_FL", 1, 1),
                        EntryOf("part_FogLights_L", 1, 1),
                        EntryOf("part_Front_Gear", 1, 1),
                        EntryOf("part_Front_Suspension", 1, 1),
                        EntryOf("part_Glass_Rear", 1, 1),
                        EntryOf("part_Glass_Windshield_Inner", 1, 1),
                        EntryOf("part_Hatch", 1, 1),
                        EntryOf("part_Headlight_FL", 1, 1),
                        EntryOf("part_Hood", 1, 1),
                        EntryOf("part_Mirror_FL", 1, 1),
                        EntryOf("part_Rear_Gear", 1, 1),
                        EntryOf("part_Rear_Suspension", 1, 1),
                        EntryOf("part_Roof", 1, 1),
                        EntryOf("part_Salon", 1, 1),
                        EntryOf("part_Skirt_L", 1, 1),
                        EntryOf("part_Taillight_Center_L", 1, 1),
                        EntryOf("part_Taillight_L", 1, 1),
                        EntryOf("part_Underbody", 1, 1),
                        EntryOf("part_Wheel", 1, 1)
                    }
                }
            };
        }

        private static Entry EntryOf(string itemId, int minCount, int maxCount)
        {
            return new Entry
            {
                itemId = itemId,
                weight = 1f,
                minCount = minCount,
                maxCount = maxCount,
                enabled = true
            };
        }
    }
}
