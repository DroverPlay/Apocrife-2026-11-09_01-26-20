using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Прицел в центре экрана и подсказка под ним.
    /// Собирается кодом в рантайме - префаб и правка сцен не нужны.
    ///
    /// Прицел белый, когда под ним ничего нет, и оранжевый, когда найдена цель.
    /// </summary>
    public class InteractionUI : MonoBehaviour
    {
        [Header("Прицел")]
        [Tooltip("Размер центральной точки, пиксели")]
        public float dotSize = 4f;

        [Tooltip("Длина штрихов прицела, пиксели")]
        public float lineLength = 9f;

        [Tooltip("Расстояние от центра до штрихов, пиксели")]
        public float lineGap = 7f;

        [Tooltip("Толщина штрихов, пиксели")]
        public float lineThickness = 2f;

        [Header("Цвета")]
        public Color idleColor = new Color(1f, 1f, 1f, 0.75f);
        public Color targetColor = new Color(1f, 0.72f, 0.25f, 1f);

        [Header("Подсказка")]
        public float promptOffsetY = -70f;
        public Color promptColor = new Color(0.95f, 0.95f, 0.95f, 1f);

        private Canvas _canvas;
        private RectTransform _crosshairRoot;
        private RectTransform _promptRoot;
        private TextMeshProUGUI _promptLabel;
        private Image[] _crosshairImages;

        private static InteractionUI _instance;
        private InteractionTarget _currentTarget;
        private string _hintText = "";
        private float _hintUntil;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }

            _instance = this;
            Build();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        public static InteractionUI Ensure()
        {
            if (_instance != null) return _instance;

            GameObject go = new GameObject("InteractionUI");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            return go.AddComponent<InteractionUI>();
        }

        /// <summary>Показать временную надпись под прицелом (например, ошибка рычагов).</summary>
        public static void ShowHint(string message, float duration)
        {
            if (string.IsNullOrEmpty(message)) return;

            InteractionUI ui = Ensure();
            ui._hintText = message;
            ui._hintUntil = Time.unscaledTime + Mathf.Max(0.01f, duration);
            ui.RefreshPrompt();
        }

        private void Update()
        {
            if (!string.IsNullOrEmpty(_hintText) && Time.unscaledTime >= _hintUntil)
            {
                _hintText = "";
                RefreshPrompt();
            }
        }

        public void SetVisible(bool visible)
        {
            if (_canvas != null) _canvas.gameObject.SetActive(visible);
        }

        /// <summary>Обновить подсказку и цвет прицела под текущую цель.</summary>
        public void SetTarget(InteractionTarget target)
        {
            if (_crosshairImages == null) Build();

            _currentTarget = target;

            Color color = target != null ? targetColor : idleColor;

            for (int i = 0; i < _crosshairImages.Length; i++)
            {
                if (_crosshairImages[i] != null) _crosshairImages[i].color = color;
            }

            RefreshPrompt();
        }

        private void RefreshPrompt()
        {
            bool hasTarget = _currentTarget != null;
            bool hintActive = !string.IsNullOrEmpty(_hintText) && Time.unscaledTime < _hintUntil;

            string text = "";
            if (hintActive) text = _hintText;
            else if (hasTarget) text = _currentTarget.Prompt;

            if (_promptRoot != null) _promptRoot.gameObject.SetActive(!string.IsNullOrEmpty(text));

            if (_promptLabel != null)
            {
                _promptLabel.text = text;
            }
        }

        // ------------------------------------------------------------------ сборка

        private void Build()
        {
            if (_canvas != null) return;

            GameObject canvasGo = new GameObject("InteractionCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            canvasGo.layer = LayerMask.NameToLayer("UI");

            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 200;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            UnityEngine.Object.DontDestroyOnLoad(canvasGo);

            // --- прицел ---
            GameObject crosshairGo = NewUiObject("Crosshair", canvasGo.transform);
            _crosshairRoot = crosshairGo.GetComponent<RectTransform>();
            Stretch(_crosshairRoot);

            _crosshairImages = new Image[5];

            // центральная точка
            _crosshairImages[0] = NewDot(_crosshairRoot, dotSize, dotSize);

            // четыре штриха
            _crosshairImages[1] = NewLine(_crosshairRoot, lineLength, lineThickness,
                new Vector2(0f, lineGap + lineLength * 0.5f));
            _crosshairImages[2] = NewLine(_crosshairRoot, lineLength, lineThickness,
                new Vector2(0f, -(lineGap + lineLength * 0.5f)));
            _crosshairImages[3] = NewLine(_crosshairRoot, lineThickness, lineLength,
                new Vector2(lineGap + lineLength * 0.5f, 0f));
            _crosshairImages[4] = NewLine(_crosshairRoot, lineThickness, lineLength,
                new Vector2(-(lineGap + lineLength * 0.5f), 0f));

            // --- подсказка ---
            GameObject promptGo = NewUiObject("Prompt", canvasGo.transform);
            _promptRoot = promptGo.GetComponent<RectTransform>();
            _promptRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _promptRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _promptRoot.pivot = new Vector2(0.5f, 0.5f);
            _promptRoot.anchoredPosition = new Vector2(0f, promptOffsetY);
            _promptRoot.sizeDelta = new Vector2(900f, 46f);

            GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(promptGo.transform, false);
            _promptLabel = labelGo.GetComponent<TextMeshProUGUI>();
            _promptLabel.text = "";
            _promptLabel.fontSize = 22f;
            _promptLabel.alignment = TextAlignmentOptions.Center;
            _promptLabel.color = promptColor;
            _promptLabel.enableWordWrapping = false;
            _promptLabel.raycastTarget = false;

            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font != null) _promptLabel.font = font;

            Stretch(_promptLabel.GetComponent<RectTransform>());

            promptGo.SetActive(false);
        }

        private static GameObject NewUiObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private Image NewDot(RectTransform parent, float width, float height)
        {
            Image img = NewLine(parent, width, height, Vector2.zero);
            return img;
        }

        private Image NewLine(RectTransform parent, float width, float height, Vector2 position)
        {
            GameObject go = NewUiObject("Part", parent);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(width, height);

            Image img = go.AddComponent<Image>();
            img.color = idleColor;
            img.raycastTarget = false;

            return img;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
