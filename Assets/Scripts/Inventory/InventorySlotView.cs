using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Один визуальный слот инвентаря (сетка, хотбар или слот брони).
    /// Умеет: показывать предмет, подсвечиваться, принимать drop, отдавать drag,
    /// обрабатывать правый клик (split / снять экипировку / выбросить).
    /// </summary>
    public class InventorySlotView : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
    {
        [Header("Визуал")]
        public Image background;
        public Image icon;
        public TextMeshProUGUI countLabel;
        public GameObject highlight;

        [Header("Привязка (заполняется из InventoryUI)")]
        public InventoryUI owner;
        /// <summary>Индекс в PlayerInventory.Slots (сетка + хотбар), -1 для слотов брони.</summary>
        public int slotIndex = -1;
        /// <summary>Индекс в PlayerInventory.Armor, -1 для обычных слотов.</summary>
        public int armorIndex = -1;

        public bool IsArmorSlot => armorIndex >= 0;

        public ItemStack Stack
        {
            get
            {
                if (owner == null) return null;
                return owner.GetStack(slotIndex, armorIndex);
            }
        }

        private void Awake()
        {
            if (highlight != null) highlight.SetActive(false);
        }

        /// <summary>Обновить содержимое слота из модели.</summary>
        public void Refresh()
        {
            ItemStack s = Stack;

            bool hasItem = s != null && !s.IsEmpty;

            if (icon != null)
            {
                if (hasItem && s.definition.icon != null)
                {
                    icon.sprite = s.definition.icon;
                    icon.enabled = true;
                    icon.color = Color.white;
                }
                else
                {
                    icon.sprite = null;
                    icon.enabled = false;
                }
            }

            if (countLabel != null)
            {
                if (hasItem && s.count > 1)
                {
                    countLabel.text = s.count.ToString();
                    countLabel.enabled = true;
                }
                else
                {
                    countLabel.text = "";
                    countLabel.enabled = false;
                }
            }

            if (background != null)
            {
                background.color = hasItem
                    ? new Color(0.22f, 0.23f, 0.26f, 0.95f)
                    : new Color(0.13f, 0.14f, 0.16f, 0.75f);
            }
        }

        public void SetHighlight(bool value)
        {
            if (highlight != null) highlight.SetActive(value);
        }

        /// <summary>
        /// Затемнить слот, из которого забрали предмет при перетаскивании.
        /// Так видно, откуда предмет вытащили.
        /// </summary>
        public void SetDragSource(bool active)
        {
            if (icon != null)
                icon.color = active ? new Color(1f, 1f, 1f, 0.3f) : Color.white;

            if (countLabel != null)
                countLabel.color = active ? new Color(1f, 1f, 1f, 0.3f) : Color.white;
        }

        // -------------------------------------------------------------- pointer

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null) owner.ShowTooltip(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (owner != null) owner.HideTooltip();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner == null) return;

            if (eventData.button == PointerEventData.InputButton.Right)
                owner.HandleRightClick(this);
            else if (eventData.button == PointerEventData.InputButton.Left)
                owner.HandleLeftClick(this);
        }

        // -------------------------------------------------------------- drag & drop

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null) return;
            owner.BeginDrag(this);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (owner == null) return;
            owner.UpdateDrag();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (owner == null) return;
            owner.EndDrag();
        }

        public void OnDrop(PointerEventData eventData)
        {
            if (owner == null) return;
            owner.DropOn(this);
        }
    }
}
