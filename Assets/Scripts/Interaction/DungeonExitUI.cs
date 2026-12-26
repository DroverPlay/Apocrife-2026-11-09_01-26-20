using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Apocrife.Interaction
{
    /// <summary>Панель финального выбора в данже (голосование или локальный выбор).</summary>
    public class DungeonExitUI : MonoBehaviour
    {
        private static DungeonExitUI _instance;

        public static bool AnyOpen
        {
            get { return _instance != null && _instance._isOpen; }
        }

        public static bool IsOpen
        {
            get { return AnyOpen; }
        }

        private Canvas _canvas;
        private GameObject _panel;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _status;
        private Button _buttonA;
        private Button _buttonB;
        private Button _closeButton;
        private Image _imageA;
        private Image _imageB;
        private TextMeshProUGUI _labelA;
        private TextMeshProUGUI _labelB;

        private bool _isOpen;
        private Coroutine _resultRoutine;

        private static readonly Color NormalColor = new Color(0.16f, 0.18f, 0.22f, 1f);
        private static readonly Color HighlightColor = new Color(0.85f, 0.55f, 0.15f, 1f);
        private static readonly Color DisabledColor = new Color(0.11f, 0.12f, 0.14f, 1f);

        public static DungeonExitUI Ensure()
        {
            if (_instance != null) return _instance;

            GameObject go = new GameObject("DungeonExitUI");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            _instance = go.AddComponent<DungeonExitUI>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            if (Application.isPlaying) DontDestroyOnLoad(gameObject);
            BuildUI();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void BuildUI()
        {
            GameObject canvasGo = new GameObject("DungeonExitCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.layer = LayerMask.NameToLayer("UI");
            DontDestroyOnLoad(canvasGo);
            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 610;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _panel = new GameObject("Panel", typeof(RectTransform));
            _panel.transform.SetParent(canvasGo.transform, false);
            RectTransform rect = _panel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(620f, 380f);
            rect.anchoredPosition = Vector2.zero;

            Image bg = _panel.AddComponent<Image>();
            bg.color = new Color(0.07f, 0.08f, 0.1f, 0.96f);

            _title = CreateText("Title", _panel.transform, "ФИНАЛ ПОДЗЕМЕЛЬЯ", 28, TextAlignmentOptions.Center);
            RectTransform titleRect = _title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -24f);
            titleRect.sizeDelta = new Vector2(-40f, 42f);

            _status = CreateText("Status", _panel.transform, "", 20, TextAlignmentOptions.Center);
            RectTransform statusRect = _status.rectTransform;
            statusRect.anchorMin = new Vector2(0f, 1f);
            statusRect.anchorMax = new Vector2(1f, 1f);
            statusRect.pivot = new Vector2(0.5f, 1f);
            statusRect.anchoredPosition = new Vector2(0f, -78f);
            statusRect.sizeDelta = new Vector2(-60f, 70f);
            _status.color = new Color(0.82f, 0.86f, 0.9f, 1f);

            _buttonA = CreateButton("ButtonA", _panel.transform, "А. Продолжить исследовать данж",
                new Vector2(0f, -170f), out _imageA, out _labelA, delegate { OnClickChoice("A"); });
            _buttonB = CreateButton("ButtonB", _panel.transform, "Б. Вернуться в обычный мир",
                new Vector2(0f, -238f), out _imageB, out _labelB, delegate { OnClickChoice("B"); });
            _closeButton = CreateButton("ButtonClose", _panel.transform, "Остаться",
                new Vector2(0f, -306f), out Image closeImage, out TextMeshProUGUI closeText,
                delegate { CloseInternal(); });
            closeImage.color = NormalColor;

            _panel.SetActive(false);
        }

        private static TextMeshProUGUI CreateText(string name, Transform parent, string text, int size,
            TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = new Color(1f, 0.95f, 0.85f, 1f);
            tmp.enableWordWrapping = true;
            tmp.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null) tmp.font = TMP_Settings.defaultFontAsset;
            return tmp;
        }

        private static Button CreateButton(string name, Transform parent, string label, Vector2 anchoredPosition,
            out Image image, out TextMeshProUGUI text, UnityEngine.Events.UnityAction action)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = new Vector2(540f, 52f);

            image = go.AddComponent<Image>();
            image.color = NormalColor;
            Button button = go.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);

            text = CreateText("Label", go.transform, label, 20, TextAlignmentOptions.Left);
            RectTransform tr = text.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(18f, 0f);
            tr.offsetMax = new Vector2(-12f, 0f);
            text.color = new Color(0.95f, 0.96f, 0.98f, 1f);
            return button;
        }

        private void OnClickChoice(string choice)
        {
            if (DungeonRunState.Instance == null) return;
            DungeonRunState.Instance.SubmitVote(choice);
        }

        public static void OpenAltar()
        {
            DungeonExitUI ui = Ensure();
            ui.OpenInternal();
            ui.SetButtons(true, "", false);
            ui._status.text = "Выберите, что делать дальше";
            ui._title.text = "ФИНАЛ ПОДЗЕМЕЛЬЯ";
        }

        public static void EnsureOpenForVote()
        {
            DungeonExitUI ui = Ensure();
            if (!ui._isOpen) ui.OpenInternal();
            ui._title.text = "ГОЛОСОВАНИЕ ЗАВЕРШЕНИЯ ЗАБЕГА";
        }

        public static void UpdateVote(string status, bool canVote, string voted)
        {
            DungeonExitUI ui = Ensure();
            if (!ui._isOpen) ui.OpenInternal();
            ui._status.text = status ?? "";
            ui.SetButtons(canVote, voted, false);
        }

        public static void ShowMessage(string message)
        {
            DungeonExitUI ui = Ensure();
            ui.OpenInternal();
            ui._title.text = "ФИНАЛ ПОДЗЕМЕЛЬЯ";
            ui._status.text = message ?? "";
            ui.SetButtons(false, "", false);
        }

        public static void ShowResult(bool tie, string choice, float duration, Action onFinished)
        {
            DungeonExitUI ui = Ensure();
            ui.OpenInternal();
            ui._title.text = tie ? "НИЧЬЯ — СЛУЧАЙНЫЙ ВЫБОР" : "РЕШЕНИЕ ПРИНЯТО";
            if (ui._resultRoutine != null)
                ui.StopCoroutine(ui._resultRoutine);
            ui._resultRoutine = ui.StartCoroutine(ui.ShowResultRoutine(tie, choice, duration, onFinished));
        }

        private IEnumerator ShowResultRoutine(bool tie, string choice, float duration, Action onFinished)
        {
            SetButtons(false, "", false);

            if (tie)
            {
                float elapsed = 0f;
                bool side = false;
                while (elapsed < Mathf.Max(0.4f, duration))
                {
                    side = UnityEngine.Random.value < 0.5f;
                    HighlightOnly(side ? "A" : "B");
                    _status.text = "Голоса разделились — случайный выбор...";
                    yield return new WaitForSecondsRealtime(0.12f);
                    elapsed += 0.12f;
                }
            }

            HighlightOnly(choice);
            _status.text = choice == "A"
                ? "Выбрано: продолжить исследовать данж"
                : "Выбрано: вернуться в обычный мир";
            yield return new WaitForSecondsRealtime(tie ? 0.8f : 0.6f);

            CloseInternal();
            _resultRoutine = null;
            if (onFinished != null) onFinished();
        }

        private void HighlightOnly(string choice)
        {
            _imageA.color = choice == "A" ? HighlightColor : (choice == "B" ? DisabledColor : NormalColor);
            _imageB.color = choice == "B" ? HighlightColor : (choice == "A" ? DisabledColor : NormalColor);
        }

        private void SetButtons(bool interactable, string voted, bool resultPhase)
        {
            _buttonA.interactable = interactable && voted != "A";
            _buttonB.interactable = interactable && voted != "B";
            _closeButton.interactable = !resultPhase;

            _imageA.color = voted == "A" ? HighlightColor : (interactable ? NormalColor : DisabledColor);
            _imageB.color = voted == "B" ? HighlightColor : (interactable ? NormalColor : DisabledColor);
        }

        private void OpenInternal()
        {
            if (_isOpen)
            {
                if (_panel != null) _panel.SetActive(true);
                return;
            }

            _isOpen = true;
            if (_panel != null) _panel.SetActive(true);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseInternal()
        {
            if (_resultRoutine != null)
            {
                StopCoroutine(_resultRoutine);
                _resultRoutine = null;
            }

            if (!_isOpen) return;
            _isOpen = false;
            if (_panel != null) _panel.SetActive(false);

            Scene scene = SceneManager.GetActiveScene();
            Apocrife.UI.SceneCursorState.Apply(scene);
        }

        public static void CloseIfOpen()
        {
            if (_instance != null)
                _instance.CloseInternal();
        }

        private void Update()
        {
            if (!_isOpen) return;

            if (Input.GetKeyDown(KeyCode.Escape))
                CloseInternal();
        }
    }
}
