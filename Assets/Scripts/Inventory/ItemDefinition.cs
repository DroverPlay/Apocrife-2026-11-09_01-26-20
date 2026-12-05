using UnityEngine;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Описание типа предмета. Создаётся как ассет (Create > Apocrife > Inventory > Item Definition)
    /// и лежит в Assets/Resources/Items, чтобы загружаться в рантайме без ссылок в сцене.
    ///
    /// Один и тот же ItemDefinition используется:
    ///  - в инвентаре (как стек),
    ///  - в рецептах крафта (как ингредиент и как результат),
    ///  - в пикапах в мире (как выпадающий предмет).
    /// </summary>
    [CreateAssetMenu(fileName = "NewItem", menuName = "Apocrife/Inventory/Item Definition", order = 10)]
    public class ItemDefinition : ScriptableObject
    {
        [Header("Идентификация")]
        [Tooltip("Уникальный ключ, по нему предмет ищется в реестре и в сохранении. Только латиница и _")]
        public string id = "item_new";

        [Tooltip("Имя, которое видит игрок")]
        public string displayName = "Новый предмет";

        [TextArea(2, 5)]
        [Tooltip("Описание в тултипе")]
        public string description = "";

        [Header("Категория")]
        public ItemCategory category = ItemCategory.Material;

        [Tooltip("Заполняется только для категории Armor")]
        public ArmorSlotType armorSlot = ArmorSlotType.None;

        [Header("Свойства")]
        [Tooltip("Максимум в одном стеке. 1 = не стакается")]
        public int maxStack = 1;

        [Tooltip("Вес одной штуки, кг")]
        public float weight = 0.1f;

        [Header("Визуал")]
        [Tooltip("Иконка 256x256 с прозрачностью (создаётся в Assets/Art/Icons/Inventory)")]
        public Sprite icon;

        [Header("3D")]
        [Tooltip("3D-объект в мире: префаб детали машины или выпадающего предмета")]
        public GameObject worldPrefab;

        [Tooltip("Префаб, который ставится в мир кликом по предмету в инвентаре (верстак)")]
        public GameObject placeablePrefab;

        [Tooltip("Имя узла на автомобиле, куда эта деталь устанавливается (например Bumper_Front)")]
        public string installAnchorName = "";

        /// <summary>Можно ли складывать в стек.</summary>
        public bool IsStackable => maxStack > 1;

        /// <summary>Можно ли надеть на персонажа.</summary>
        public bool IsEquippable => category == ItemCategory.Armor && armorSlot != ArmorSlotType.None;

        /// <summary>Имя для UI (fallback на имя ассета).</summary>
        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        /// <summary>Нормализованный id для поиска.</summary>
        public string SafeId => string.IsNullOrEmpty(id) ? name : id;
    }
}
