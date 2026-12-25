using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Панель выбора слота сохранения (4 слота). Строится кодом в рантайме.
/// Используется в главном меню («Продолжить игру») и в ESC-меню («Сохранить» / «Загрузить»).
/// </summary>
[DisallowMultipleComponent]
public class SaveSlotPanel : MonoBehaviour
{
    private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.9f);
    private static readonly Color ButtonColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    private static readonly Color ButtonTextColor = new Color(0.08f, 0.08f, 0.08f, 1f);
    private static readonly Color TextColor = Color.white;
    private static readonly Color TitleColor = new Color(1f, 0.86f, 0.4f, 1f);

    /// <summary>Выбран слот (номер 1..4).</summary>
    public event Action<int> SlotClicked;

    /// <summary>Нажата кнопка «Назад».</summary>
    public event Action BackClicked;

    private readonly Button[] _slotButtons = new Button[GameSaveSystem.SlotCount];
    private readonly TMP_Text[] _slotLabels = new TMP_Text[GameSaveSystem.SlotCount];

    private TMP_FontAsset _font;
    private TMP_Text _titleText;
    private TMP_Text _statusText;
    private bool _forSaving;

    public bool IsOpen
    {
        get { return gameObject != null && gameObject.activeSelf; }
    }

    public bool IsSaving
    {
        get { return _forSaving; }
    }

    public static SaveSlotPanel Create(Transform parent, TMP_FontAsset font, string title)
    {
        RectTransform root = CreateRect("SaveSlotPanel", parent);
        Stretch(root);

        Image background = root.gameObject.AddComponent<Image>();
        background.color = PanelColor;
        background.raycastTarget = true;

        SaveSlotPanel panel = root.gameObject.AddComponent<SaveSlotPanel>();
        panel.Build(font, title);
        root.gameObject.SetActive(false);
        return panel;
    }

    /// <summary>Показать панель. forSaving=true — выбор слота для записи, false — для загрузки.</summary>
    public void Show(bool forSaving, string title)
    {
        _forSaving = forSaving;

        if (_titleText != null && !string.IsNullOrEmpty(title))
            _titleText.text = title;

        SetStatus(string.Empty);
        gameObject.SetActive(true);
        Refresh();
    }

    public void Hide()
    {
        if (gameObject != null) gameObject.SetActive(false);
    }

    public void SetStatus(string message)
    {
        if (_statusText != null) _statusText.text = message ?? string.Empty;
    }

    /// <summary>Обновить подписи слотов и доступность кнопок.</summary>
    public void Refresh()
    {
        for (int i = 0; i < GameSaveSystem.SlotCount; i++)
        {
            int slot = i + 1;
            bool hasSave = GameSaveSystem.HasSlot(slot);

            if (_slotLabels[i] != null)
                _slotLabels[i].text = GameSaveSystem.GetSlotSummary(slot);

            if (_slotButtons[i] != null)
                _slotButtons[i].interactable = _forSaving || hasSave;
        }
    }

    private void OnSlotPressed(int slot)
    {
        Action<int> handler = SlotClicked;
        if (handler != null) handler(slot);
    }

    private void OnBackPressed()
    {
        Action handler = BackClicked;
        if (handler != null) handler();
    }

    // ---------------------------------------------------------------
    // Построение UI кодом
    // ---------------------------------------------------------------

    private void Build(TMP_FontAsset font, string title)
    {
        _font = font != null ? font : TMP_Settings.defaultFontAsset;

        _titleText = CreateText(transform, "Title", title, 44f, TextAlignmentOptions.Center, TitleColor);
        PlaceCentered(_titleText.rectTransform, new Vector2(0f, 300f), new Vector2(1400f, 70f));

        for (int i = 0; i < GameSaveSystem.SlotCount; i++)
        {
            int slot = i + 1;
            float y = 170f - i * 100f;

            Button button = CreateTextButton(transform, "Slot" + slot + "Button",
                "Слот " + slot + " — пусто", new Vector2(820f, 78f), new Vector2(0f, y),
                delegate { OnSlotPressed(slot); });

            _slotButtons[i] = button;
            _slotLabels[i] = button.GetComponentInChildren<TMP_Text>();
        }

        _statusText = CreateText(transform, "Status", string.Empty, 24f, TextAlignmentOptions.Center, TextColor);
        PlaceCentered(_statusText.rectTransform, new Vector2(0f, -210f), new Vector2(1200f, 44f));

        CreateTextButton(transform, "BackButton", "Назад", new Vector2(240f, 56f), new Vector2(0f, -300f),
            OnBackPressed);
    }

    private TextMeshProUGUI CreateText(Transform parent, string name, string text, float fontSize,
        TextAlignmentOptions alignment, Color color)
    {
        RectTransform rt = CreateRect(name, parent);

        TextMeshProUGUI label = rt.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = _font;
        label.text = text;
        label.fontSize = fontSize;
        label.alignment = alignment;
        label.color = color;
        label.raycastTarget = false;
        return label;
    }

    private Button CreateTextButton(Transform parent, string name, string labelText, Vector2 size,
        Vector2 position, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rt = CreateRect(name, parent);
        PlaceCentered(rt, position, size);

        Image image = rt.gameObject.AddComponent<Image>();
        image.color = ButtonColor;

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;

        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.93f, 0.93f, 0.93f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.55f);
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        TextMeshProUGUI label = CreateText(rt, "Text", labelText, 26f, TextAlignmentOptions.Center, ButtonTextColor);
        label.enableAutoSizing = true;
        label.fontSizeMin = 14f;
        label.fontSizeMax = 26f;
        Stretch(label.rectTransform, 12f, 4f, 12f, 4f);

        if (onClick != null) button.onClick.AddListener(onClick);
        return button;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;

        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    private static void PlaceCentered(RectTransform rt, Vector2 position, Vector2 size)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
    }

    private static void Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }
}
