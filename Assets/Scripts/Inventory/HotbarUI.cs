using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Apocrife.UI;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Хотбар внизу экрана: 6 слотов быстрого доступа с подсветкой выбранного.
    ///
    /// Слот выбирается цифрами 1-6, колесом мыши или кликом по слоту.
    /// Панель собирается кодом, как дев-меню: префаб и правка сцены не нужны.
    ///
    /// В окне инвентаря рядом с сеткой остаётся свой ряд хотбара -
    /// туда удобно перетаскивать предметы мышью.
    /// </summary>
    public class HotbarUI : MonoBehaviour
    {
        public static HotbarUI Instance { get; private set; }

        [Header("Вид")]
        [Tooltip("Размер слота, пиксели")]
        public float slotSize = 76f;
        [Tooltip("Расстояние между слотами, пиксели")]
        public float spacing = 10f;
        [Tooltip("Отступ от нижнего края экрана, пиксели")]
        public float bottomMargin = 26f;

        private class Cell
        {
            public int index;
            public Image frame;
            public Image background;
            public Image icon;
            public TextMeshProUGUI count;
        }

        private readonly List<Cell> _cells = new List<Cell>();
        private Canvas _canvas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("HotbarUI");
            DontDestroyOnLoad(go);
            go.AddComponent<HotbarUI>();
        }

        private void Awake()
        {
            Instance = this;
            BuildUI();
        }

        private void Start()
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv != null) inv.OnChanged += Refresh;

            Refresh();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv != null) inv.OnChanged -= Refresh;
        }

        private void Update()
        {
            // панель нужна только в игровых сценах
            bool gameplay = SceneCursorState.IsGameplayScene(SceneManager.GetActiveScene());
            if (_canvas != null && _canvas.gameObject.activeSelf != gameplay)
                _canvas.gameObject.SetActive(gameplay);

            int selected = InventoryUI.SelectedHotbarSlot;
            for (int i = 0; i < _cells.Count; i++)
            {
                Cell cell = _cells[i];
                bool isSelected = cell.index == selected;
                if (cell.frame != null && cell.frame.enabled != isSelected)
                    cell.frame.enabled = isSelected;
            }
        }

        // ------------------------------------------------------------------ сборка

        private void BuildUI()
        {
            GameObject canvasGo = new GameObject("HotbarCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            // Канвас должен переживать загрузку сцен вместе с HotbarUI (DontDestroyOnLoad).
            // Иначе после перехода из MainMenu в игровую сцену он уничтожается и хотбар пропадает.
            DontDestroyOnLoad(canvasGo);
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0) canvasGo.layer = uiLayer;

            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvas = canvas;

            GameObject barGo = CreateUIObject("Hotbar", canvasGo.transform);
            RectTransform bar = barGo.GetComponent<RectTransform>();
            bar.anchorMin = new Vector2(0.5f, 0f);
            bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, bottomMargin);
            bar.sizeDelta = new Vector2(
                PlayerInventory.HotbarSize * (slotSize + spacing) - spacing, slotSize);

            HorizontalLayoutGroup layout = barGo.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
                _cells.Add(CreateCell(barGo.transform, i));
        }

        private Cell CreateCell(Transform parent, int index)
        {
            Cell cell = new Cell();
            cell.index = index;

            // рамка выбранного слота
            GameObject frameGo = CreateUIObject("Frame", parent);
            cell.frame = frameGo.AddComponent<Image>();
            cell.frame.color = new Color(0.95f, 0.78f, 0.35f, 0.95f);
            cell.frame.raycastTarget = false;
            cell.frame.enabled = false;

            LayoutElement frameElement = frameGo.AddComponent<LayoutElement>();
            frameElement.preferredWidth = slotSize;
            frameElement.preferredHeight = slotSize;
            frameElement.minWidth = slotSize;
            frameElement.minHeight = slotSize;

            // сам слот
            GameObject slotGo = CreateUIObject("Slot", frameGo.transform);
            RectTransform slotRect = slotGo.GetComponent<RectTransform>();
            slotRect.anchorMin = Vector2.zero;
            slotRect.anchorMax = Vector2.one;
            slotRect.offsetMin = new Vector2(3f, 3f);
            slotRect.offsetMax = new Vector2(-3f, -3f);

            cell.background = slotGo.AddComponent<Image>();
            cell.background.color = new Color(0.13f, 0.14f, 0.16f, 0.78f);

            Button button = slotGo.AddComponent<Button>();
            button.targetGraphic = cell.background;
            int captured = index;
            button.onClick.AddListener(delegate { InventoryUI.SelectHotbarSlot(captured); });

            // иконка
            GameObject iconGo = CreateUIObject("Icon", slotGo.transform);
            RectTransform iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(6f, 6f);
            iconRect.offsetMax = new Vector2(-6f, -6f);

            cell.icon = iconGo.AddComponent<Image>();
            cell.icon.preserveAspect = true;
            cell.icon.raycastTarget = false;
            cell.icon.enabled = false;

            // количество
            GameObject countGo = CreateText("Count", slotGo.transform, "", 16, TextAlignmentOptions.BottomRight);
            RectTransform countRect = countGo.GetComponent<RectTransform>();
            countRect.anchorMin = Vector2.zero;
            countRect.anchorMax = Vector2.one;
            countRect.offsetMin = new Vector2(6f, 2f);
            countRect.offsetMax = new Vector2(-6f, -2f);

            cell.count = countGo.GetComponent<TextMeshProUGUI>();
            cell.count.color = new Color(0.95f, 0.96f, 0.98f, 1f);
            cell.count.enableWordWrapping = false;

            return cell;
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject CreateText(string name, Transform parent, string text, int size, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;

            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font != null) tmp.font = font;

            return go;
        }

        // ------------------------------------------------------------------ содержимое

        private void Refresh()
        {
            PlayerInventory inv = PlayerInventory.Instance;

            for (int i = 0; i < _cells.Count; i++)
            {
                Cell cell = _cells[i];

                ItemStack stack = inv != null
                    ? inv.GetStack(PlayerInventory.GridSize + i)
                    : null;

                bool hasItem = stack != null && !stack.IsEmpty && stack.definition != null;

                if (cell.icon != null)
                {
                    bool hasIcon = hasItem && stack.definition.icon != null;
                    cell.icon.sprite = hasIcon ? stack.definition.icon : null;
                    cell.icon.enabled = hasIcon;
                }

                if (cell.count != null)
                    cell.count.text = hasItem && stack.count > 1 ? stack.count.ToString() : "";

                if (cell.background != null)
                {
                    cell.background.color = hasItem
                        ? new Color(0.22f, 0.23f, 0.26f, 0.95f)
                        : new Color(0.13f, 0.14f, 0.16f, 0.78f);
                }
            }
        }
    }
}
