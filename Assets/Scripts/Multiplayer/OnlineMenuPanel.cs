using System;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Photon.Pun;
using Photon.Realtime;

/// <summary>
/// Панель онлайн-игры в главном меню (строится кодом):
///  - выбор персонажа: 4 слота сохранений + «Создать нового»;
///  - меню комнаты: ник, код комнаты, «Создать комнату» / «Продолжить мир» / «Войти по коду»;
///  - лобби: код комнаты, список игроков, «Готов», «Начать» (хост), «Выйти из комнаты».
/// </summary>
public class OnlineMenuPanel : MonoBehaviour
{
    public enum PanelMode { Hidden, CharacterSelect, OnlineMenu, Lobby }

    public event Action<int> CharacterChosen;
    public event Action CreateNewRequested;
    public event Action BackRequested;
    public event Action<string, string, bool> CreateRoomRequested;
    public event Action<string, string> JoinRoomRequested;
    public event Action ReadyToggled;
    public event Action StartRequested;
    public event Action LeaveRoomRequested;

    private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.9f);
    private static readonly Color ButtonColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    private static readonly Color ButtonTextColor = new Color(0.08f, 0.08f, 0.08f, 1f);
    private static readonly Color TextColor = Color.white;
    private static readonly Color TitleColor = new Color(1f, 0.86f, 0.4f, 1f);
    private static readonly Color InputColor = new Color(0.16f, 0.16f, 0.16f, 1f);

    private TMP_FontAsset _font;
    private TMP_Text _title;
    private TMP_Text _status;
    private Button _backButton;

    private GameObject _characterGroup;
    private readonly Button[] _slotButtons = new Button[GameSaveSystem.SlotCount];
    private readonly TMP_Text[] _slotLabels = new TMP_Text[GameSaveSystem.SlotCount];

    private GameObject _onlineGroup;
    private TMP_InputField _nickInput;
    private TMP_InputField _codeInput;
    private Button _continueWorldButton;

    private GameObject _lobbyGroup;
    private TMP_Text _roomCodeText;
    private TMP_Text _playersText;
    private Button _readyButton;
    private TMP_Text _readyLabel;
    private Button _startButton;

    private PanelMode _mode = PanelMode.Hidden;
    private bool _replaceMode;
    private float _refreshTimer;
    private string _localStatus = string.Empty;

    public PanelMode Mode
    {
        get { return _mode; }
    }

    /// <summary>Панель выбора персонажа открыта в режиме замены слота (все слоты заняты).</summary>
    public bool ReplaceMode
    {
        get { return _replaceMode; }
    }

    public static OnlineMenuPanel Create(Transform parent, TMP_FontAsset font)
    {
        RectTransform root = CreateRect("OnlineMenuPanel", parent);
        Stretch(root);

        Image background = root.gameObject.AddComponent<Image>();
        background.color = PanelColor;
        background.raycastTarget = true;

        OnlineMenuPanel panel = root.gameObject.AddComponent<OnlineMenuPanel>();
        panel._font = font != null ? font : TMP_Settings.defaultFontAsset;
        panel.Build();
        root.gameObject.SetActive(false);
        return panel;
    }

    // ---------------------------------------------------------------
    // Показ / скрытие
    // ---------------------------------------------------------------

    public void ShowCharacterSelect()
    {
        _replaceMode = false;
        _mode = PanelMode.CharacterSelect;
        if (gameObject != null) gameObject.SetActive(true);
        ApplyMode();

        _localStatus = OnlineSession.PendingHostMessage;
        OnlineSession.PendingHostMessage = string.Empty;
        GameNetworkManager.SetStatus(string.Empty);

        RefreshCharacterSelect();
        RefreshStatusText();
    }

    /// <summary>
    /// Выбор персонажа в режиме замены: все 4 слота заняты, нужно указать,
    /// в какой слот записать только что созданного персонажа.
    /// </summary>
    public void ShowCharacterSelectForReplace()
    {
        _replaceMode = true;
        _mode = PanelMode.CharacterSelect;
        if (gameObject != null) gameObject.SetActive(true);
        ApplyMode();

        _localStatus = "Все слоты заняты. Выберите слот, который заменит новый персонаж.";
        OnlineSession.PendingHostMessage = string.Empty;
        GameNetworkManager.SetStatus(string.Empty);

        RefreshCharacterSelect();
        RefreshStatusText();
    }

    public void ShowOnlineMenu()
    {
        _replaceMode = false;
        _mode = PanelMode.OnlineMenu;
        if (gameObject != null) gameObject.SetActive(true);
        ApplyMode();

        if (_nickInput != null && string.IsNullOrEmpty(_nickInput.text))
        {
            string saved = PlayerPrefs.GetString("online_nick", string.Empty);
            if (!string.IsNullOrEmpty(saved)) _nickInput.text = saved;
        }

        _localStatus = string.Empty;
        RefreshOnlineMenu();
        RefreshStatusText();
    }

    public void ShowLobby()
    {
        _mode = PanelMode.Lobby;
        if (gameObject != null) gameObject.SetActive(true);
        ApplyMode();
        RefreshLobby();
        RefreshStatusText();
    }

    public void Hide()
    {
        _mode = PanelMode.Hidden;
        if (gameObject != null) gameObject.SetActive(false);
    }

    public void SetStatus(string message)
    {
        _localStatus = message ?? string.Empty;
        RefreshStatusText();
    }

    public void MarkDirty()
    {
        _refreshTimer = 0f;
    }

    private void Update()
    {
        if (_mode == PanelMode.Hidden || gameObject == null || !gameObject.activeSelf) return;

        // Как только вошли в комнату — переключаемся на лобби.
        if ((_mode == PanelMode.OnlineMenu || _mode == PanelMode.CharacterSelect) && PhotonNetwork.InRoom)
        {
            ShowLobby();
            return;
        }

        _refreshTimer -= Time.unscaledDeltaTime;
        if (_refreshTimer > 0f) return;
        _refreshTimer = 0.25f;

        if (_mode == PanelMode.Lobby)
        {
            if (!PhotonNetwork.InRoom)
            {
                ShowCharacterSelect();
                return;
            }
            RefreshLobby();
        }
        else if (_mode == PanelMode.OnlineMenu)
        {
            RefreshOnlineMenu();
        }

        RefreshStatusText();
    }

    // ---------------------------------------------------------------
    // Обновление содержимого
    // ---------------------------------------------------------------

    private void ApplyMode()
    {
        if (_characterGroup != null) _characterGroup.SetActive(_mode == PanelMode.CharacterSelect);
        if (_onlineGroup != null) _onlineGroup.SetActive(_mode == PanelMode.OnlineMenu);
        if (_lobbyGroup != null) _lobbyGroup.SetActive(_mode == PanelMode.Lobby);
        if (_backButton != null) _backButton.gameObject.SetActive(_mode != PanelMode.Lobby);
    }

    private void RefreshStatusText()
    {
        if (_status == null) return;
        string s = !string.IsNullOrEmpty(GameNetworkManager.Status)
            ? GameNetworkManager.Status
            : _localStatus;
        _status.text = s ?? string.Empty;
    }

    private void RefreshCharacterSelect()
    {
        if (_title != null)
            _title.text = _replaceMode
                ? "Онлайн-игра — выберите слот для замены"
                : "Онлайн-игра — выберите персонажа";

        for (int i = 0; i < GameSaveSystem.SlotCount; i++)
        {
            int slot = i + 1;
            bool hasSave = GameSaveSystem.HasSlot(slot);

            if (_slotLabels[i] != null)
                _slotLabels[i].text = _replaceMode && hasSave
                    ? GameSaveSystem.GetSlotSummary(slot) + " (заменить)"
                    : GameSaveSystem.GetSlotSummary(slot);

            if (_slotButtons[i] != null)
                _slotButtons[i].interactable = _replaceMode || hasSave;
        }
    }

    private void RefreshOnlineMenu()
    {
        if (_title != null)
        {
            string slotText = OnlineSession.SelectedSlot > 0
                ? " (персонаж: слот " + OnlineSession.SelectedSlot + ")"
                : string.Empty;
            _title.text = "Онлайн-игра" + slotText;
        }

        bool hasWorld = OnlineSession.SelectedSlot > 0 && OnlineWorldSave.HasWorld(OnlineSession.SelectedSlot);
        if (_continueWorldButton != null) _continueWorldButton.gameObject.SetActive(hasWorld);
    }

    private void RefreshLobby()
    {
        if (_title != null) _title.text = "Лобби";

        Room room = PhotonNetwork.CurrentRoom;
        if (_roomCodeText != null)
            _roomCodeText.text = room != null ? "Код комнаты: " + room.Name : string.Empty;

        Player[] players = PhotonNetwork.PlayerList;
        StringBuilder sb = new StringBuilder();
        bool allReady = true;
        bool localReady = false;

        for (int i = 0; i < players.Length; i++)
        {
            Player p = players[i];
            if (p == null) continue;

            string nick = OnlineSession.GetNick(p);
            object v;
            bool ready = p.CustomProperties != null &&
                         p.CustomProperties.TryGetValue(OnlineSession.PropReady, out v) &&
                         v is bool && (bool)v;

            if (p.IsMasterClient)
            {
                sb.Append("★ ").Append(nick).Append(" (хост)");
            }
            else
            {
                sb.Append(ready ? "● " : "○ ").Append(nick).Append(ready ? " — готов" : " — не готов");
                if (!ready) allReady = false;
            }

            if (PhotonNetwork.LocalPlayer != null && p.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber)
                localReady = ready;

            sb.Append('\n');
        }

        if (_playersText != null) _playersText.text = sb.ToString();
        if (_readyLabel != null) _readyLabel.text = localReady ? "Готов: да" : "Готов: нет";

        bool host = OnlineSession.IsHost && room != null;
        if (_startButton != null)
        {
            _startButton.gameObject.SetActive(host);
            _startButton.interactable = host && allReady && players.Length > 0;
        }
    }

    // ---------------------------------------------------------------
    // Построение UI
    // ---------------------------------------------------------------

    private void Build()
    {
        _title = CreateText(transform, "Title", "Онлайн-игра", 44f, TextAlignmentOptions.Center, TitleColor);
        PlaceCentered(_title.rectTransform, new Vector2(0f, 420f), new Vector2(1400f, 70f));

        BuildCharacterGroup();
        BuildOnlineGroup();
        BuildLobbyGroup();

        _status = CreateText(transform, "Status", string.Empty, 24f, TextAlignmentOptions.Center, TextColor);
        PlaceCentered(_status.rectTransform, new Vector2(0f, -430f), new Vector2(1400f, 44f));

        _backButton = CreateTextButton(transform, "BackButton", "Назад",
            new Vector2(240f, 56f), new Vector2(0f, -480f), delegate { Raise(BackRequested); });
    }

    private void BuildCharacterGroup()
    {
        _characterGroup = CreateRect("CharacterGroup", transform).gameObject;
        Stretch((RectTransform)_characterGroup.transform);

        Transform parent = _characterGroup.transform;

        for (int i = 0; i < GameSaveSystem.SlotCount; i++)
        {
            int slot = i + 1;
            float y = 300f - i * 90f;

            Button button = CreateTextButton(parent, "Slot" + slot + "Button",
                "Слот " + slot + " — пусто", new Vector2(820f, 78f), new Vector2(0f, y),
                delegate { RaiseSlot(slot); });

            _slotButtons[i] = button;
            _slotLabels[i] = button.GetComponentInChildren<TMP_Text>();
        }

        CreateTextButton(parent, "CreateNewButton", "Создать нового персонажа",
            new Vector2(520f, 70f), new Vector2(0f, -90f), delegate { Raise(CreateNewRequested); });
    }

    private void BuildOnlineGroup()
    {
        _onlineGroup = CreateRect("OnlineGroup", transform).gameObject;
        Stretch((RectTransform)_onlineGroup.transform);

        Transform parent = _onlineGroup.transform;

        TMP_Text nickLabel = CreateText(parent, "NickLabel", "Ник:", 26f, TextAlignmentOptions.Left, TextColor);
        PlaceCentered(nickLabel.rectTransform, new Vector2(-470f, 270f), new Vector2(220f, 50f));

        _nickInput = CreateInput(parent, "NickInput", "Ваш ник", new Vector2(80f, 270f), new Vector2(640f, 54f));

        CreateTextButton(parent, "CreateRoomButton", "Создать комнату",
            new Vector2(520f, 70f), new Vector2(0f, 160f),
            delegate { OnCreateRoomClicked(false); });

        _continueWorldButton = CreateTextButton(parent, "ContinueWorldButton", "Продолжить сохранённый мир",
            new Vector2(520f, 70f), new Vector2(0f, 70f),
            delegate { OnCreateRoomClicked(true); });

        TMP_Text codeLabel = CreateText(parent, "CodeLabel", "Код комнаты:", 26f, TextAlignmentOptions.Left, TextColor);
        PlaceCentered(codeLabel.rectTransform, new Vector2(-470f, -40f), new Vector2(220f, 50f));

        _codeInput = CreateInput(parent, "CodeInput", "Например A1B2C", new Vector2(80f, -40f), new Vector2(640f, 54f));

        CreateTextButton(parent, "JoinRoomButton", "Войти по коду",
            new Vector2(520f, 70f), new Vector2(0f, -150f),
            delegate { OnJoinRoomClicked(); });
    }

    private void BuildLobbyGroup()
    {
        _lobbyGroup = CreateRect("LobbyGroup", transform).gameObject;
        Stretch((RectTransform)_lobbyGroup.transform);

        Transform parent = _lobbyGroup.transform;

        _roomCodeText = CreateText(parent, "RoomCode", "Код комнаты:", 34f, TextAlignmentOptions.Center, TextColor);
        PlaceCentered(_roomCodeText.rectTransform, new Vector2(0f, 300f), new Vector2(1000f, 60f));

        _playersText = CreateText(parent, "Players", string.Empty, 28f, TextAlignmentOptions.TopLeft, TextColor);
        PlaceCentered(_playersText.rectTransform, new Vector2(0f, 80f), new Vector2(900f, 320f));
        _playersText.enableWordWrapping = true;

        _readyButton = CreateTextButton(parent, "ReadyButton", "Готов: нет",
            new Vector2(380f, 64f), new Vector2(0f, -170f), delegate { Raise(ReadyToggled); });
        _readyLabel = _readyButton.GetComponentInChildren<TMP_Text>();

        _startButton = CreateTextButton(parent, "StartButton", "Начать игру",
            new Vector2(380f, 64f), new Vector2(0f, -250f), delegate { Raise(StartRequested); });

        CreateTextButton(parent, "LeaveRoomButton", "Выйти из комнаты",
            new Vector2(380f, 64f), new Vector2(0f, -330f), delegate { Raise(LeaveRoomRequested); });
    }

    // ---------------------------------------------------------------
    // Обработчики нажатий
    // ---------------------------------------------------------------

    private void OnCreateRoomClicked(bool continueWorld)
    {
        string nick = _nickInput != null ? _nickInput.text : string.Empty;
        string code = _codeInput != null ? _codeInput.text : string.Empty;

        if (string.IsNullOrWhiteSpace(nick))
        {
            SetStatus("Введите ник.");
            return;
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            code = GameNetworkManager.GenerateRoomCode();
            if (_codeInput != null) _codeInput.text = code;
        }

        PlayerPrefs.SetString("online_nick", nick.Trim());
        Action<string, string, bool> handler = CreateRoomRequested;
        if (handler != null) handler(nick, code, continueWorld);
    }

    private void OnJoinRoomClicked()
    {
        string nick = _nickInput != null ? _nickInput.text : string.Empty;
        string code = _codeInput != null ? _codeInput.text : string.Empty;

        if (string.IsNullOrWhiteSpace(nick)) { SetStatus("Введите ник."); return; }
        if (string.IsNullOrWhiteSpace(code)) { SetStatus("Введите код комнаты."); return; }

        PlayerPrefs.SetString("online_nick", nick.Trim());
        Action<string, string> handler = JoinRoomRequested;
        if (handler != null) handler(nick, code);
    }

    private void RaiseSlot(int slot)
    {
        Action<int> handler = CharacterChosen;
        if (handler != null) handler(slot);
    }

    private static void Raise(Action handler)
    {
        if (handler != null) handler();
    }

    // ---------------------------------------------------------------
    // UI-хелперы
    // ---------------------------------------------------------------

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

    private TMP_InputField CreateInput(Transform parent, string name, string placeholderText, Vector2 position, Vector2 size)
    {
        RectTransform rt = CreateRect(name, parent);
        PlaceCentered(rt, position, size);

        Image image = rt.gameObject.AddComponent<Image>();
        image.color = InputColor;

        TMP_InputField input = rt.gameObject.AddComponent<TMP_InputField>();

        RectTransform textArea = CreateRect("Text Area", rt);
        Stretch(textArea, 10f, 6f, 10f, 6f);
        textArea.gameObject.AddComponent<RectMask2D>();

        RectTransform phRt = CreateRect("Placeholder", textArea);
        Stretch(phRt);
        TextMeshProUGUI placeholder = phRt.gameObject.AddComponent<TextMeshProUGUI>();
        placeholder.font = _font;
        placeholder.text = placeholderText;
        placeholder.fontSize = 24f;
        placeholder.color = new Color(0.6f, 0.6f, 0.6f, 1f);
        placeholder.alignment = TextAlignmentOptions.Left;
        placeholder.raycastTarget = false;

        RectTransform textRt = CreateRect("Text", textArea);
        Stretch(textRt);
        TextMeshProUGUI textComp = textRt.gameObject.AddComponent<TextMeshProUGUI>();
        textComp.font = _font;
        textComp.fontSize = 24f;
        textComp.color = Color.white;
        textComp.alignment = TextAlignmentOptions.Left;
        textComp.raycastTarget = false;

        input.textViewport = textArea;
        input.textComponent = textComp;
        input.placeholder = placeholder;
        input.targetGraphic = image;
        input.characterLimit = 16;
        input.lineType = TMP_InputField.LineType.SingleLine;

        return input;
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
