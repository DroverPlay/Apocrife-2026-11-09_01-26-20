using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Один пункт контекстного меню инвентаря.
    /// </summary>
    public class InventoryContextRow
    {
        /// <summary>Текст пункта.</summary>
        public string label;

        /// <summary>Действие при клике. null - пункт без действия (заголовок).</summary>
        public Action action;

        /// <summary>Можно ли нажать пункт.</summary>
        public bool interactable = true;

        /// <summary>Заголовок (название предмета) - серым, не нажимается.</summary>
        public bool header;

        public InventoryContextRow(string text, Action act = null, bool enabled = true, bool isHeader = false)
        {
            label = text;
            action = act;
            interactable = enabled;
            header = isHeader;
        }
    }

    /// <summary>
    /// Контекстное меню инвентаря: открывается по правому клику на слот.
    ///
    /// Пункты собираются во время выполнения - их набор зависит от содержимого слота
    /// (обычный предмет или слот экипировки, количество в стеке, экипипируемость).
    /// Меню само позиционируется под курсором и закрывается по клику в сторону.
    /// </summary>
    public class InventoryContextMenu : MonoBehaviour
    {
        [Header("Иерархия")]
        /// <summary>Панель меню (с VerticalLayoutGroup + ContentSizeFitter).</summary>
        public RectTransform panelRect;

        /// <summary>Шаблон пункта меню (неактивный объект с Button и подписью).</summary>
        public GameObject rowTemplate;

        private readonly List<GameObject> _rows = new List<GameObject>();
        private int _openedFrame = -1;

        /// <summary>Открыто ли меню сейчас.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Кадр, в котором меню открылось (нужен, чтобы не закрыть его тем же кликом).</summary>
        public int OpenedFrame => _openedFrame;

        private void Awake()
        {
            if (panelRect != null) panelRect.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!IsOpen) return;

            // не закрываем меню в том же кадре, когда его открыли
            if (Time.frameCount <= _openedFrame) return;

            if (!Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1)) return;

            // клик по самому меню - его обработают кнопки пунктов
            if (IsPointerOverPanel()) return;

            Hide();
        }

        /// <summary>Показать меню с набором пунктов.</summary>
        public void Show(List<InventoryContextRow> rows)
        {
            ClearRows();

            if (panelRect == null || rowTemplate == null) return;

            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null) AddRow(rows[i]);
                }
            }

            panelRect.gameObject.SetActive(true);

            // пересчитать размер панели под фактическое число пунктов
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);

            if (panelRect.rect.height < 20f)
            {
                // раскладка не применилась - считаем размер панели вручную
                panelRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 12f + _rows.Count * 37f);
                LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
            }

            PositionAtMouse();

            IsOpen = true;
            _openedFrame = Time.frameCount;
        }

        /// <summary>Скрыть меню.</summary>
        public void Hide()
        {
            IsOpen = false;
            _openedFrame = -1;

            if (panelRect != null) panelRect.gameObject.SetActive(false);

            ClearRows();
        }

        /// <summary>Курсор сейчас над панелью меню?</summary>
        public bool IsPointerOverPanel()
        {
            if (panelRect == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(panelRect, Input.mousePosition, null);
        }

        // ------------------------------------------------------------------ пункты

        private void AddRow(InventoryContextRow row)
        {
            GameObject go = Instantiate(rowTemplate, panelRect);
            go.SetActive(true);
            go.name = string.IsNullOrEmpty(row.label) ? "Row" : row.label;

            TextMeshProUGUI label = go.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null) label.text = row.label ?? "";

            Image image = go.GetComponent<Image>();
            Button button = go.GetComponent<Button>();

            if (row.header)
            {
                // заголовок - название предмета, не нажимается
                if (button != null) button.enabled = false;
                if (image != null)
                {
                    image.raycastTarget = false;
                    image.color = new Color(0.20f, 0.22f, 0.26f, 1f);
                }
                if (label != null) label.color = new Color(1f, 0.84f, 0.35f, 1f);
            }
            else if (button != null)
            {
                button.interactable = row.interactable;

                if (row.action != null)
                {
                    Action act = row.action;
                    button.onClick.AddListener(() =>
                    {
                        Hide();
                        act();
                    });
                }

                if (label != null)
                {
                    label.color = row.interactable
                        ? new Color(0.92f, 0.93f, 0.95f, 1f)
                        : new Color(0.52f, 0.53f, 0.57f, 1f);
                }
            }

            _rows.Add(go);
        }

        private void ClearRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i] == null) continue;

                // сразу гасим, Destroy отложенный - иначе старые пункты
                // ещё учитывались бы раскладкой в этом же кадре
                _rows[i].SetActive(false);
                Destroy(_rows[i]);
            }

            _rows.Clear();
        }

        // ------------------------------------------------------------------ позиция

        private void PositionAtMouse()
        {
            RectTransform root = panelRect.parent as RectTransform;
            if (root == null) return;

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, Input.mousePosition, null, out local))
                return;

            float rootW = root.rect.width;
            float rootH = root.rect.height;
            float w = panelRect.rect.width;
            float h = panelRect.rect.height;

            // по X: если справа не помещается - открываем слева от курсора
            float x = local.x;
            if (x + w > rootW) x = local.x - w;
            if (x < 0f) x = 0f;

            // по Y: нижний край панели
            float yb = local.y - h;
            if (yb < 0f) yb = local.y;          // снизу не помещается - открываем вверх
            if (yb + h > rootH) yb = rootH - h;  // сверху не помещается - прижимаем к верху
            if (yb < 0f) yb = 0f;

            panelRect.anchoredPosition = new Vector2(x, yb);
        }
    }
}
