using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Слот окна сундука (сундук или инвентарь игрока): клик и drag-and-drop.
    /// </summary>
    public class ChestSlotView : MonoBehaviour,
        IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        public ChestUI owner;
        public bool isChestSlot;
        public int slotIndex;
        public Image background;
        public Image icon;
        public TextMeshProUGUI countLabel;

        private bool _dragging;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner == null) return;
            if (eventData.button == PointerEventData.InputButton.Left)
                owner.OnSlotClick(isChestSlot, slotIndex);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            _dragging = owner != null && owner.BeginDrag(isChestSlot, slotIndex, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_dragging && owner != null) owner.UpdateDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_dragging && owner != null) owner.EndDrag(eventData);
            _dragging = false;
        }

        public void OnDrop(PointerEventData eventData)
        {
            if (owner != null) owner.DropOn(isChestSlot, slotIndex);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null) owner.SetSlotHover(isChestSlot, slotIndex, true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (owner != null) owner.SetSlotHover(isChestSlot, slotIndex, false);
        }

        public void SetDragSource(bool active)
        {
            if (icon != null)
                icon.color = active ? new Color(1f, 1f, 1f, 0.3f) : Color.white;
            if (countLabel != null)
                countLabel.color = active ? new Color(1f, 1f, 1f, 0.3f) : Color.white;
        }

        public void SetDropHighlight(bool on)
        {
            if (background != null)
                background.color = on
                    ? new Color(0.35f, 0.33f, 0.25f, 0.95f)
                    : new Color(0.13f, 0.14f, 0.16f, 0.75f);
        }
    }
}
