using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Тултип предмета: имя, категория, вес, описание.
    /// </summary>
    public class InventoryTooltip : MonoBehaviour
    {
        public RectTransform panel;
        public TextMeshProUGUI titleLabel;
        public TextMeshProUGUI infoLabel;
        public TextMeshProUGUI descriptionLabel;

        private RectTransform _canvasRect;

        public void Init(RectTransform canvasRect)
        {
            _canvasRect = canvasRect;
            Hide();
        }

        public void Show(ItemDefinition def, int count, float totalWeight)
        {
            if (def == null)
            {
                Hide();
                return;
            }

            if (titleLabel != null)
            {
                titleLabel.text = count > 1
                    ? string.Format("{0}  x{1}", def.DisplayName, count)
                    : def.DisplayName;
            }

            if (infoLabel != null)
            {
                string cat;
                switch (def.category)
                {
                    case ItemCategory.Material: cat = "Материал"; break;
                    case ItemCategory.Part: cat = "Деталь авто"; break;
                    case ItemCategory.Armor: cat = "Экипировка"; break;
                    case ItemCategory.Tool: cat = "Инструмент"; break;
                    default: cat = "-"; break;
                }

                string slot = "";
                if (def.IsEquippable)
                {
                    switch (def.armorSlot)
                    {
                        case ArmorSlotType.Head: slot = "  |  Шлем"; break;
                        case ArmorSlotType.Chest: slot = "  |  Нагрудник"; break;
                        case ArmorSlotType.Legs: slot = "  |  Поножи"; break;
                        case ArmorSlotType.Hands: slot = "  |  Перчатки"; break;
                        case ArmorSlotType.Feet: slot = "  |  Ботинки"; break;
                    }
                }

                infoLabel.text = string.Format("{0}  |  {1} кг{2}", cat, def.weight, slot);
            }

            if (descriptionLabel != null)
            {
                descriptionLabel.text = def.description ?? "";
                descriptionLabel.enabled = !string.IsNullOrEmpty(def.description);
            }

            if (panel != null) panel.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (panel != null) panel.gameObject.SetActive(false);
        }
    }
}
