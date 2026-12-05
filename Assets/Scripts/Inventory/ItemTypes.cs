namespace Apocrife.Inventory
{
    /// <summary>
    /// Категория предмета.
    /// </summary>
    public enum ItemCategory
    {
        /// <summary>Сырьё и полуфабрикаты (металл, дерево, стекло, резина, пластик).</summary>
        Material = 0,

        /// <summary>Деталь автомобиля (префаб из Assets/Car/Subaru2014/parts).</summary>
        Part = 1,

        /// <summary>Экипировка персонажа (занимает слот брони).</summary>
        Armor = 2,

        /// <summary>Инструмент (верстак и т.п.).</summary>
        Tool = 3
    }

    /// <summary>
    /// Тип слота экипировки. Всего 5 слотов + None (обычный предмет).
    /// </summary>
    public enum ArmorSlotType
    {
        None = 0,
        Head = 1,
        Chest = 2,
        Legs = 3,
        Hands = 4,
        Feet = 5
    }
}
