using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Контроллер главного меню (сцена MainMenu).
///
/// Подписывает кнопки меню в коде (инспекторные OnClick не используются):
///  - «Начать новую игру» — запускает штатный путь ConnectToLobby.StartGame (экран загрузки + CreateCharacter);
///  - «Продолжить игру» — открывает панель выбора одного из 4 слотов сохранения (GameSaveSystem);
///  - «Настройки» — открывает панель громкости и графики.
///
/// Панели строятся кодом в рантайме (как DevMenu), чтобы не усложнять сцену.
/// </summary>
[DisallowMultipleComponent]
public class MainMenuController : MonoBehaviour
{
    private const string CreateCharacterScene = "CreateCharacter";
    private const float HandleSize = 28f;

    private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.88f);
    private static readonly Color ButtonColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    private static readonly Color ButtonTextColor = new Color(0.08f, 0.08f, 0.08f, 1f);
    private static readonly Color TextColor = Color.white;
    private static readonly Color TitleColor = new Color(1f, 0.86f, 0.4f, 1f);

    [Header("Кнопки главного меню")]
    [SerializeField] private Button newGameButton;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button onlineButton;

    [Header("Ссылки")]
    [SerializeField] private ConnectToLobby connectToLobby;

    [Tooltip("Шрифт с кириллицей для панелей (MainFont SDF). Если пусто — берётся шрифт кнопки меню.")]
    [SerializeField] private TMP_FontAsset font;

    [Tooltip("Префаб персонажа (UniversalCharacter), создаётся при загрузке сохранения из главного меню.")]
    [SerializeField] private GameObject characterPrefab;

    private readonly List<GameObject> _menuElements = new List<GameObject>();

    private SaveSlotPanel _saveSlotPanel;
    private GameObject _settingsPanel;
    private OnlineMenuPanel _onlinePanel;

    private Slider _volumeSlider;
    private TMP_Text _volumeValueText;
    private Button _qualityButton;
    private Button _fullscreenButton;
    private Button _vsyncButton;

    private bool _starting;
    private bool _syncingSettings;

    private void Awake()
    {
        ResolveReferences();
        GameSettings.ApplyAll();
        BuildPanels();
    }

    private void Start()
    {
        // После создания нового персонажа через CreateCharacter возвращаемся в онлайн-меню.
        if (OnlineSession.OpenOnlineMenuOnSceneLoad)
        {
            OnlineSession.OpenOnlineMenuOnSceneLoad = false;

            if (_onlinePanel == null)
            {
                OnOnlineClicked();
                return;
            }

            ShowPanel(_onlinePanel.gameObject);

            if (OnlineSession.PendingCharacterCreate)
            {
                // Все слоты заняты — игрок выбирает слот, который заменит новый персонаж.
                _onlinePanel.ShowCharacterSelectForReplace();
            }
            else if (OnlineSession.SelectedSlot > 0)
            {
                _onlinePanel.ShowCharacterSelect();
                _onlinePanel.ShowOnlineMenu();
            }
            else
            {
                _onlinePanel.ShowCharacterSelect();
            }
        }
    }

    // ---------------------------------------------------------------
    // Ссылки и подписка
    // ---------------------------------------------------------------

    private void ResolveReferences()
    {
        if (newGameButton == null) newGameButton = FindButton("NewGameButton");
        if (continueButton == null) continueButton = FindButton("ContinueButton");
        if (settingsButton == null) settingsButton = FindButton("SettingsButton");
        if (onlineButton == null) onlineButton = FindButton("OnlineButton");
        if (connectToLobby == null) connectToLobby = FindObjectOfType<ConnectToLobby>();

        RegisterMenuElement(newGameButton);
        RegisterMenuElement(continueButton);
        RegisterMenuElement(settingsButton);
        RegisterMenuElement(onlineButton);
        RegisterMenuElement(FindButton("ExitGame"));

        Transform status = transform.Find("ConnectionStatus");
        if (status != null) _menuElements.Add(status.gameObject);

        if (font == null)
        {
            TMP_Text existingLabel = newGameButton != null ? newGameButton.GetComponentInChildren<TMP_Text>() : null;
            if (existingLabel != null) font = existingLabel.font;
        }
        if (font == null) font = TMP_Settings.defaultFontAsset;

        if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
        if (continueButton != null) continueButton.onClick.AddListener(OnContinueClicked);
        if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
        if (onlineButton != null) onlineButton.onClick.AddListener(OnOnlineClicked);

        if (newGameButton == null || continueButton == null || settingsButton == null || onlineButton == null)
            Debug.LogError("[MainMenuController] Не все кнопки главного меню найдены на Canvas.");
    }

    private Button FindButton(string objectName)
    {
        Transform child = transform.Find(objectName);
        if (child == null) return null;

        Button button = child.GetComponent<Button>();
        if (button == null)
            Debug.LogWarning("[MainMenuController] На объекте '" + objectName + "' нет компонента Button.");
        return button;
    }

    private void RegisterMenuElement(Button button)
    {
        if (button != null) _menuElements.Add(button.gameObject);
    }

    // ---------------------------------------------------------------
    // Действия кнопок меню
    // ---------------------------------------------------------------

    public void OnNewGameClicked()
    {
        if (_starting) return;
        _starting = true;
        ClosePanels();

        if (connectToLobby == null)
        {
            Debug.LogError("[MainMenuController] ConnectToLobby не найден — загружаю CreateCharacter напрямую.");
            SceneManager.LoadScene(CreateCharacterScene);
            return;
        }

        // Штатный путь старой кнопки «Играть»: экран загрузки, задержка, загрузка CreateCharacter.
        connectToLobby.StartGame();
    }

    public void OnContinueClicked()
    {
        if (_starting) return;
        ShowPanel(_saveSlotPanel != null ? _saveSlotPanel.gameObject : null);
    }

    public void OnSettingsClicked()
    {
        if (_starting) return;
        ShowPanel(_settingsPanel);
    }

    // ---------------------------------------------------------------
    // Онлайн-игра (Photon PUN2)
    // ---------------------------------------------------------------

    public void OnOnlineClicked()
    {
        if (_starting) return;

        if (OnlineSession.IsOnline)
        {
            ShowPanel(_onlinePanel != null ? _onlinePanel.gameObject : null);
            if (_onlinePanel != null) _onlinePanel.ShowLobby();
            return;
        }

        if (_onlinePanel == null)
        {
            ShowPanel(null);
            return;
        }

        ShowPanel(_onlinePanel.gameObject);
        _onlinePanel.ShowCharacterSelect();
    }

    private void OnOnlineCharacterChosen(int slot)
    {
        // Режим замены: игрок выбрал, в какой слот записать только что созданного персонажа.
        if (OnlineSession.PendingCharacterCreate)
        {
            if (!GameSaveSystem.ReplaceCharacterSlot(slot, OnlineSession.PendingCharacterAppearance))
            {
                if (_onlinePanel != null) _onlinePanel.SetStatus("Не удалось сохранить персонажа в слот " + slot);
                return;
            }

            OnlineSession.ClearPendingCharacterCreation();
            OnlineSession.SelectCharacter(slot);
            if (_onlinePanel != null) _onlinePanel.ShowOnlineMenu();
            return;
        }

        if (!GameSaveSystem.HasSlot(slot))
        {
            if (_onlinePanel != null) _onlinePanel.SetStatus("Слот пуст.");
            return;
        }

        OnlineSession.SelectCharacter(slot);
        if (_onlinePanel != null) _onlinePanel.ShowOnlineMenu();
    }

    private void OnOnlineCreateNew()
    {
        OnlineSession.ClearPendingCharacterCreation();
        OnlineSession.CreatingNewCharacter = true;
        SceneManager.LoadScene(CreateCharacterScene);
    }

    private void OnOnlineBackRequested()
    {
        if (_onlinePanel != null && _onlinePanel.ReplaceMode)
        {
            OnlineSession.ClearPendingCharacterCreation();
            _onlinePanel.ShowCharacterSelect();
            return;
        }

        if (_onlinePanel != null && _onlinePanel.Mode == OnlineMenuPanel.PanelMode.OnlineMenu)
        {
            _onlinePanel.ShowCharacterSelect();
            return;
        }

        ClosePanels();
    }

    private void OnOnlineCreateRoom(string nick, string code, bool continueWorld)
    {
        GameNetworkManager.Instance.CreateRoom(nick, code, continueWorld);
    }

    private void OnOnlineJoinRoom(string nick, string code)
    {
        GameNetworkManager.Instance.JoinRoom(nick, code);
    }

    private void OnOnlineReady()
    {
        GameNetworkManager.Instance.ToggleReady();
    }

    private void OnOnlineStart()
    {
        GameNetworkManager.Instance.StartGame();
    }

    private void OnOnlineLeaveRoom()
    {
        GameNetworkManager.Instance.LeaveRoomToMenu(string.Empty);
    }

    private void OnPanelBackClicked()
    {
        GameSettings.Save();
        ClosePanels();
    }

    private void OnDisable()
    {
        // Громкость пишется в PlayerPrefs без немедленного Save на каждое движение ползунка.
        GameSettings.Save();
    }

    /// <summary>Загрузка выбранного слота из панели «Продолжить игру».</summary>
    private void OnSaveSlotChosen(int slot)
    {
        if (_starting) return;

        GameSaveSystem.SaveData data = GameSaveSystem.ReadSlot(slot);
        if (data == null)
        {
            if (_saveSlotPanel != null) _saveSlotPanel.SetStatus("Сохранение не найдено");
            return;
        }

        if (!GameSaveSystem.CanLoad(data))
        {
            if (_saveSlotPanel != null) _saveSlotPanel.SetStatus("Сохранение повреждено: сцена недоступна");
            return;
        }

        _starting = true;
        GameSaveSystem.CurrentSlot = slot;
        ClosePanels();

        if (!GameSaveSystem.LoadFromData(data, characterPrefab))
        {
            _starting = false;
            Debug.LogError("[MainMenuController] Не удалось загрузить сохранение из слота " + slot);
        }
    }

    private void ShowPanel(GameObject panel)
    {
        if (panel == null)
        {
            ClosePanels();
            return;
        }

        SetMenuVisible(false);

        if (_saveSlotPanel != null)
        {
            if (panel == _saveSlotPanel.gameObject)
                _saveSlotPanel.Show(false, "Продолжить игру — выберите сохранение");
            else
                _saveSlotPanel.Hide();
        }

        if (_settingsPanel != null)
            _settingsPanel.SetActive(panel == _settingsPanel);

        if (_onlinePanel != null)
        {
            if (panel == _onlinePanel.gameObject)
                _onlinePanel.gameObject.SetActive(true);
            else
                _onlinePanel.Hide();
        }

        if (panel == _settingsPanel)
            RefreshSettingsPanel();
    }

    private void ClosePanels()
    {
        if (_saveSlotPanel != null) _saveSlotPanel.Hide();
        if (_settingsPanel != null) _settingsPanel.SetActive(false);
        if (_onlinePanel != null) _onlinePanel.Hide();
        SetMenuVisible(true);
    }

    private void SetMenuVisible(bool visible)
    {
        for (int i = 0; i < _menuElements.Count; i++)
        {
            if (_menuElements[i] != null) _menuElements[i].SetActive(visible);
        }
    }

    // ---------------------------------------------------------------
    // Панель настроек: громкость и графика
    // ---------------------------------------------------------------

    private GameObject BuildSettingsPanel()
    {
        GameObject panel = CreatePanel("SettingsPanel");
        Transform root = panel.transform;

        CreateTitle(root, "Настройки", 300f);

        // Громкость: ползунок
        CreateRowLabel(root, "Громкость", 180f);
        _volumeSlider = CreateSlider(root, new Vector2(360f, 28f), new Vector2(30f, 180f));
        _volumeValueText = CreateLabel(root, "VolumeValue", "80%", 24f,
            new Vector2(280f, 180f), new Vector2(90f, 40f));
        _volumeSlider.onValueChanged.AddListener(OnVolumeChanged);

        // Качество: кнопка-цикл по QualitySettings.names (Dropdown кодом требует готовый шаблон)
        CreateRowLabel(root, "Качество", 100f);
        _qualityButton = CreateButton(root, "QualityButton", "Среднее",
            new Vector2(240f, 48f), new Vector2(30f, 100f), OnQualityClicked);

        // Полноэкранный режим
        CreateRowLabel(root, "Полноэкранный режим", 20f);
        _fullscreenButton = CreateButton(root, "FullscreenButton", "Выкл",
            new Vector2(240f, 48f), new Vector2(30f, 20f), OnFullscreenClicked);

        // Вертикальная синхронизация
        CreateRowLabel(root, "Вертикальная синхронизация", -60f);
        _vsyncButton = CreateButton(root, "VSyncButton", "Вкл",
            new Vector2(240f, 48f), new Vector2(30f, -60f), OnVSyncClicked);

        CreateButton(root, "SettingsBackButton", "Назад",
            new Vector2(240f, 56f), new Vector2(0f, -220f), OnPanelBackClicked);

        return panel;
    }

    private void RefreshSettingsPanel()
    {
        _syncingSettings = true;

        float volume = GameSettings.Volume;
        if (_volumeSlider != null) _volumeSlider.value = volume;
        SetVolumeLabel(volume);

        UpdateQualityLabel();
        UpdateFullscreenLabel();
        UpdateVSyncLabel();

        _syncingSettings = false;
    }

    private void OnVolumeChanged(float value)
    {
        SetVolumeLabel(value);
        if (_syncingSettings) return;
        GameSettings.SetVolume(value);
    }

    private void OnQualityClicked()
    {
        int levels = QualitySettings.names.Length;
        if (levels == 0) return;

        int next = (GameSettings.QualityIndex + 1) % levels;
        GameSettings.SetQuality(next);
        UpdateQualityLabel();
    }

    private void OnFullscreenClicked()
    {
        GameSettings.SetFullscreen(!GameSettings.Fullscreen);
        UpdateFullscreenLabel();
    }

    private void OnVSyncClicked()
    {
        GameSettings.SetVSync(!GameSettings.VSync);
        UpdateVSyncLabel();
    }

    private void SetVolumeLabel(float value)
    {
        if (_volumeValueText != null)
            _volumeValueText.text = Mathf.RoundToInt(Mathf.Clamp01(value) * 100f) + "%";
    }

    private void UpdateQualityLabel()
    {
        string[] names = QualitySettings.names;
        if (_qualityButton == null || names.Length == 0) return;

        int index = Mathf.Clamp(GameSettings.QualityIndex, 0, names.Length - 1);
        SetButtonLabel(_qualityButton, names[index]);
    }

    private void UpdateFullscreenLabel()
    {
        SetButtonLabel(_fullscreenButton, GameSettings.Fullscreen ? "Вкл" : "Выкл");
    }

    private void UpdateVSyncLabel()
    {
        SetButtonLabel(_vsyncButton, GameSettings.VSync ? "Вкл" : "Выкл");
    }

    private static void SetButtonLabel(Button button, string text)
    {
        if (button == null) return;

        TMP_Text label = button.GetComponentInChildren<TMP_Text>();
        if (label != null) label.text = text;
    }

    // ---------------------------------------------------------------
    // Построение UI кодом
    // ---------------------------------------------------------------

    private void BuildPanels()
    {
        if (font == null)
        {
            Debug.LogError("[MainMenuController] Не найден шрифт TMP — панели меню не будут построены.");
            return;
        }

        _saveSlotPanel = SaveSlotPanel.Create(transform, font, "Продолжить игру");
        _saveSlotPanel.SlotClicked += OnSaveSlotChosen;
        _saveSlotPanel.BackClicked += OnPanelBackClicked;
        _saveSlotPanel.Hide();

        _onlinePanel = OnlineMenuPanel.Create(transform, font);
        _onlinePanel.CharacterChosen += OnOnlineCharacterChosen;
        _onlinePanel.CreateNewRequested += OnOnlineCreateNew;
        _onlinePanel.BackRequested += OnOnlineBackRequested;
        _onlinePanel.CreateRoomRequested += OnOnlineCreateRoom;
        _onlinePanel.JoinRoomRequested += OnOnlineJoinRoom;
        _onlinePanel.ReadyToggled += OnOnlineReady;
        _onlinePanel.StartRequested += OnOnlineStart;
        _onlinePanel.LeaveRoomRequested += OnOnlineLeaveRoom;
        _onlinePanel.Hide();

        _settingsPanel = BuildSettingsPanel();
        if (_settingsPanel != null) _settingsPanel.SetActive(false);

        // Панели созданы последними детьми Canvas; экран загрузки должен рисоваться поверх них.
        Transform loadScene = transform.Find("LoadScene");
        if (loadScene != null) loadScene.SetAsLastSibling();
    }

    private GameObject CreatePanel(string name)
    {
        RectTransform root = CreateRect(name, transform);
        Stretch(root);

        Image background = root.gameObject.AddComponent<Image>();
        background.color = PanelColor;
        background.raycastTarget = true;

        return root.gameObject;
    }

    private TextMeshProUGUI CreateTitle(Transform parent, string text, float y)
    {
        TextMeshProUGUI title = CreateText(parent, "Title", text, 46f, TextAlignmentOptions.Center, TitleColor);
        RectTransform rt = title.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(900f, 70f);
        rt.anchoredPosition = new Vector2(0f, y);
        return title;
    }

    private TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float fontSize, Vector2 position, Vector2 size)
    {
        TextMeshProUGUI label = CreateText(parent, name, text, fontSize, TextAlignmentOptions.Center, TextColor);
        RectTransform rt = label.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
        return label;
    }

    private TextMeshProUGUI CreateRowLabel(Transform parent, string text, float y)
    {
        TextMeshProUGUI label = CreateLabel(parent, "Label_" + text, text, 26f,
            new Vector2(-430f, y), new Vector2(420f, 40f));
        label.alignment = TextAlignmentOptions.Left;
        return label;
    }

    private TextMeshProUGUI CreateText(Transform parent, string name, string text, float fontSize, TextAlignmentOptions alignment, Color color)
    {
        RectTransform rt = CreateRect(name, parent);

        TextMeshProUGUI label = rt.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.text = text;
        label.fontSize = fontSize;
        label.alignment = alignment;
        label.color = color;
        label.raycastTarget = false;
        return label;
    }

    private Button CreateButton(Transform parent, string name, string labelText, Vector2 size, Vector2 position, UnityAction onClick)
    {
        RectTransform rt = CreateRect(name, parent);
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;

        Image image = rt.gameObject.AddComponent<Image>();
        image.color = ButtonColor;

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;

        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.93f, 0.93f, 0.93f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        TextMeshProUGUI label = CreateText(rt, "Text", labelText, 24f, TextAlignmentOptions.Center, ButtonTextColor);
        label.enableAutoSizing = true;
        label.fontSizeMin = 14f;
        label.fontSizeMax = 24f;
        Stretch(label.rectTransform, 8f, 4f, 8f, 4f);

        if (onClick != null) button.onClick.AddListener(onClick);
        return button;
    }

    private Slider CreateSlider(Transform parent, Vector2 size, Vector2 position)
    {
        RectTransform root = CreateRect("VolumeSlider", parent);
        root.anchorMin = new Vector2(0.5f, 0.5f);
        root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = size;
        root.anchoredPosition = position;

        // Фон полосы
        RectTransform background = CreateRect("Background", root);
        Stretch(background);
        Image backgroundImage = background.gameObject.AddComponent<Image>();
        backgroundImage.color = new Color(0.2f, 0.2f, 0.2f, 1f);

        // Заполнение
        RectTransform fillArea = CreateRect("Fill Area", root);
        fillArea.anchorMin = new Vector2(0f, 0.25f);
        fillArea.anchorMax = new Vector2(1f, 0.75f);
        fillArea.offsetMin = Vector2.zero;
        fillArea.offsetMax = new Vector2(-HandleSize, 0f);

        RectTransform fill = CreateRect("Fill", fillArea);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
        Image fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = new Color(0.95f, 0.78f, 0.3f, 1f);

        // Ручка
        RectTransform handleArea = CreateRect("Handle Slide Area", root);
        handleArea.anchorMin = Vector2.zero;
        handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = new Vector2(HandleSize * 0.5f, 0f);
        handleArea.offsetMax = new Vector2(-HandleSize * 0.5f, 0f);

        RectTransform handle = CreateRect("Handle", handleArea);
        handle.anchorMin = new Vector2(0f, 0f);
        handle.anchorMax = new Vector2(0f, 1f);
        handle.sizeDelta = new Vector2(HandleSize, 0f);
        Image handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = Color.white;

        Slider slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;

        return slider;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;

        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    private static void Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }
}
