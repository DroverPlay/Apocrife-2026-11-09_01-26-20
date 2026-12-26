using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Muryotaisu;

public class ESCMenu : MonoBehaviour
{
    [SerializeField] private GameObject _menu;
    [SerializeField] private string _menuSceneName = "MainMenu";
    [SerializeField] private Button _saveButton;
    [SerializeField] private Button _loadButton;

    private bool _isOpen = false;
    private CameraController _cameraController;
    private MuryotaisuController _playerController;
    private SaveSlotPanel _slotPanel;
    private TMP_Text _onlineStatus;
    private Coroutine _statusRoutine;

    // Статический флаг: окно ESC может быть открыто, и пока оно открыто,
    // взаимодействие по прицелу (прицел, подбор по E) должно быть отключено.
    private static bool _anyOpen;

    /// <summary>Открыто ли меню паузы прямо сейчас.</summary>
    public static bool AnyOpen
    {
        get { return _anyOpen; }
    }

    void Start()
    {
        // ищем камеру и контроллер персонажа
        _cameraController = FindObjectOfType<CameraController>();
        _playerController = FindObjectOfType<MuryotaisuController>();

        // В сценах, где меню не лежит в сцене (Game2, TestScene, Dungeon), строим его кодом.
        if (_menu == null)
            _menu = BuildRuntimeMenu();

        // сразу прячем меню паузы
        if (_menu != null)
            _menu.SetActive(false);

        SetupSaveSlots();

        // при старте сцены курсор должен быть заблокирован
        LockCursor();
    }

    void OnDisable()
    {
        // сцена перезагрузилась вместе с открытым меню - сбрасываем флаг
        _anyOpen = false;
    }

    private void Update()
    {
        // Пока открыт инвентарь или окно крафта, Escape закрывает именно их,
        // поэтому ESC-меню не перехватывает клавишу.
        if (Apocrife.Inventory.InventoryUI.AnyOpen)
            return;

        if (Apocrife.Crafting.CraftingUI.AnyOpen)
            return;

        // окно крафта или инвентаря только что закрылось на ESC -
        // в этом же кадре меню открываться не должно, иначе кажется,
        // что ESC не закрыл окно
        if (Apocrife.Crafting.CraftingUI.LastCloseFrame == Time.frameCount)
            return;

        if (Apocrife.Inventory.InventoryUI.LastCloseFrame == Time.frameCount)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            // Панель выбора слота закрывается первой.
            if (_isOpen && _slotPanel != null && _slotPanel.IsOpen)
            {
                _slotPanel.Hide();
                return;
            }

            ToggleMenu();
        }
    }

    private void ToggleMenu()
    {
        _isOpen = !_isOpen;
        _anyOpen = _isOpen;

        if (_slotPanel != null)
            _slotPanel.Hide();

        if (_menu != null)
            _menu.SetActive(_isOpen);

        if (_isOpen)
        {
            if (OnlineSession.IsOnline)
            {
                // Онлайн: время не останавливаем — освобождаем курсор и блокируем ввод своего игрока.
                UnlockCursor();
                OnlineSession.SetLocalInputEnabled(false);
            }
            else
            {
                // меню открыто - останавливаем время и освобождаем курсор
                Time.timeScale = 0f;
                UnlockCursor();

                // отключаем управление камерой и персонажем
                DisableControls();
            }
        }
        else
        {
            if (OnlineSession.IsOnline)
            {
                LockCursor();
                OnlineSession.SetLocalInputEnabled(true);
            }
            else
            {
                // меню закрыто - возвращаем время и блокируем курсор
                Time.timeScale = 1f;
                LockCursor();

                // включаем управление камерой и персонажем
                EnableControls();
            }
        }
    }

    private void DisableControls()
    {
        // отключаем управление камерой
        if (_cameraController != null)
        {
            _cameraController.enabled = false;
        }
        else
        {
            // если камера ещё не найдена - ищем её прямо сейчас
            _cameraController = FindObjectOfType<CameraController>();
            if (_cameraController != null)
                _cameraController.enabled = false;
        }

        // отключаем управление персонажем
        if (_playerController != null)
        {
            _playerController.enabled = false;
        }
        else
        {
            _playerController = FindObjectOfType<MuryotaisuController>();
            if (_playerController != null)
                _playerController.enabled = false;
        }
    }

    private void EnableControls()
    {
        // включаем управление камерой
        if (_cameraController != null)
        {
            _cameraController.enabled = true;
        }

        // включаем управление персонажем
        if (_playerController != null)
        {
            _playerController.enabled = true;
        }
    }

    // ---------------------------------------------------------------
    // Меню, построенное кодом (для сцен без сценового UI меню)
    // ---------------------------------------------------------------

    private TMP_FontAsset ResolveFont()
    {
        if (_menu != null)
        {
            TMP_Text label = _menu.GetComponentInChildren<TMP_Text>(true);
            if (label != null && label.font != null) return label.font;
        }

        EscMenuAssets assets = Resources.Load<EscMenuAssets>("EscMenuAssets");
        if (assets != null && assets.font != null) return assets.font;

        if (assets == null)
            Debug.LogError("[ESCMenu] Не найден ресурс EscMenuAssets (Assets/Resources/EscMenuAssets.asset).");

        return TMP_Settings.defaultFontAsset;
    }

    private GameObject BuildRuntimeMenu()
    {
        GameObject canvasGo = new GameObject("ESCMenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        TMP_FontAsset font = ResolveFont();

        RectTransform panel = CreateRect("BGMenu", canvasGo.transform);
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(700f, 1000f);
        panel.anchoredPosition = Vector2.zero;

        Image background = panel.gameObject.AddComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.55f);
        background.raycastTarget = true;

        // Раскладка как в сцене Game (шаг 130, x = 350).
        CreateRuntimeButton(panel, "ContinueButton", "Продолжить", -230f, font, ResumeGame);
        _saveButton = CreateRuntimeButton(panel, "SaveButton", "Сохранить", -360f, font, null);
        _loadButton = CreateRuntimeButton(panel, "LoadButton", "Загрузить", -490f, font, null);
        CreateRuntimeButton(panel, "GoToMenuButton", "В меню", -620f, font, ReturnToMenu);
        CreateRuntimeButton(panel, "ExitButton", "Выйти из игры", -750f, font, QuitGame);

        return panel.gameObject;
    }

    private static Button CreateRuntimeButton(Transform parent, string name, string label, float y,
        TMP_FontAsset font, UnityAction onClick)
    {
        RectTransform rt = CreateRect(name, parent);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(650f, 100f);
        rt.anchoredPosition = new Vector2(350f, y);

        Image image = rt.gameObject.AddComponent<Image>();
        image.color = new Color(0.85f, 0.85f, 0.85f, 1f);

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

        RectTransform textRt = CreateRect("Text", rt);
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(10f, 4f);
        textRt.offsetMax = new Vector2(-10f, -4f);

        TextMeshProUGUI tmp = textRt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = label;
        tmp.fontSize = 34f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.08f, 0.08f, 0.08f, 1f);
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 16f;
        tmp.fontSizeMax = 34f;
        tmp.raycastTarget = false;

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

    // ---------------------------------------------------------------
    // Сохранение / загрузка
    // ---------------------------------------------------------------

    private void SetupSaveSlots()
    {
        if (_saveButton == null && _menu != null)
        {
            Transform t = _menu.transform.Find("SaveButton");
            if (t != null) _saveButton = t.GetComponent<Button>();
        }
        if (_loadButton == null && _menu != null)
        {
            Transform t = _menu.transform.Find("LoadButton");
            if (t != null) _loadButton = t.GetComponent<Button>();
        }

        if (_saveButton != null) _saveButton.onClick.AddListener(OnSaveClicked);
        if (_loadButton != null) _loadButton.onClick.AddListener(OnLoadClicked);

        TMP_FontAsset font = ResolveFont();

        // Панель крепим к родителю меню (Canvas), чтобы затемнение закрывало весь экран.
        Transform parent = _menu != null && _menu.transform.parent != null ? _menu.transform.parent : transform;
        _slotPanel = SaveSlotPanel.Create(parent, font, "Сохранение");
        _slotPanel.SlotClicked += OnSlotChosen;
        _slotPanel.BackClicked += OnSlotPanelBack;
        _slotPanel.Hide();
    }

    private void OnSaveClicked()
    {
        // Онлайн: мир сохраняет только хост.
        if (OnlineSession.IsOnline)
        {
            if (!OnlineSession.IsHost)
            {
                ShowOnlineStatus("Сохранить мир может только хост.");
                return;
            }

            bool saved = OnlineWorldSync.SaveHostWorld();
            ShowOnlineStatus(saved ? "Мир сохранён." : "Не удалось сохранить мир.");
            return;
        }

        if (_slotPanel == null) return;
        _slotPanel.Show(true, "Сохранить игру — выберите слот");
    }

    private void OnLoadClicked()
    {
        // Онлайн: хост может загрузить сохранённый мир в уже идущую сессию.
        if (OnlineSession.IsOnline)
        {
            if (!OnlineSession.IsHost)
            {
                ShowOnlineStatus("Загрузить мир может только хост.");
                return;
            }

            if (!OnlineWorldSync.HostLoadWorld())
            {
                ShowOnlineStatus("Сохранение мира не найдено.");
                return;
            }

            CloseMenuForOnlineResume();
            return;
        }

        if (_slotPanel == null) return;
        _slotPanel.Show(false, "Загрузить игру — выберите слот");
    }

    private void OnSlotChosen(int slot)
    {
        if (OnlineSession.IsOnline) return; // в онлайне работает только хост-сохранение мира
        if (_slotPanel == null) return;

        // Режим сохранения: пишем текущее состояние в выбранный слот.
        if (_slotPanel.IsSaving)
        {
            bool saved = GameSaveSystem.SaveGame(slot);
            _slotPanel.Refresh();
            _slotPanel.SetStatus(saved ? "Сохранено в слот " + slot : "Не удалось сохранить игру");
            return;
        }

        // Режим загрузки: читаем слот и перезагружаем сцену с восстановлением позиции.
        GameSaveSystem.SaveData data = GameSaveSystem.ReadSlot(slot);
        if (data == null)
        {
            _slotPanel.SetStatus("Сохранение не найдено");
            return;
        }

        if (!GameSaveSystem.CanLoad(data))
        {
            _slotPanel.SetStatus("Сохранение повреждено: сцена недоступна");
            return;
        }

        GameSaveSystem.CurrentSlot = slot;
        CloseMenuForLoad();

        if (!GameSaveSystem.LoadFromData(data, null))
            Debug.LogError("[ESCMenu] Не удалось загрузить сохранение из слота " + slot);
    }

    private void OnSlotPanelBack()
    {
        if (_slotPanel != null) _slotPanel.Hide();
    }

    /// <summary>Закрыть меню перед загрузкой сохранённой сцены (время и управление возвращаем).</summary>
    private void CloseMenuForLoad()
    {
        if (_slotPanel != null) _slotPanel.Hide();
        if (_menu != null) _menu.SetActive(false);

        _isOpen = false;
        _anyOpen = false;

        Time.timeScale = 1f;
        EnableControls();
    }

    /// <summary>Закрыть меню после загрузки мира хостом в онлайн-сессии.</summary>
    private void CloseMenuForOnlineResume()
    {
        if (_slotPanel != null) _slotPanel.Hide();
        if (_menu != null) _menu.SetActive(false);

        _isOpen = false;
        _anyOpen = false;

        LockCursor();
        OnlineSession.SetLocalInputEnabled(true);
    }

    private void ShowOnlineStatus(string message)
    {
        if (_onlineStatus == null)
        {
            Transform parent = _menu != null && _menu.transform.parent != null ? _menu.transform.parent : transform;

            RectTransform rt = CreateRect("OnlineStatus", parent);
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(1200f, 50f);
            rt.anchoredPosition = new Vector2(0f, 40f);

            _onlineStatus = rt.gameObject.AddComponent<TextMeshProUGUI>();
            _onlineStatus.font = ResolveFont();
            _onlineStatus.fontSize = 28f;
            _onlineStatus.alignment = TextAlignmentOptions.Center;
            _onlineStatus.color = Color.white;
            _onlineStatus.raycastTarget = false;
        }

        _onlineStatus.text = message ?? string.Empty;

        if (_statusRoutine != null) StopCoroutine(_statusRoutine);
        if (!string.IsNullOrEmpty(message))
            _statusRoutine = StartCoroutine(HideOnlineStatusLater());
    }

    private IEnumerator HideOnlineStatusLater()
    {
        yield return new WaitForSecondsRealtime(2.5f);
        if (_onlineStatus != null) _onlineStatus.text = string.Empty;
        _statusRoutine = null;
    }

    private void AutoSave()
    {
        int slot = GameSaveSystem.CurrentSlot;
        if (!GameSaveSystem.SaveGame(slot))
            Debug.LogWarning("[ESCMenu] Автосохранение в слот " + slot + " не удалось.");
    }

    // ---------------------------------------------------------------
    // Кнопки меню паузы
    // ---------------------------------------------------------------

    public void BackToMenu()
    {
        ReturnToMenu();
    }

    public void ReturnToMenu()
    {
        Debug.Log("Возвращаемся в главное меню...");

        if (OnlineSession.IsOnline)
        {
            if (OnlineSession.IsHost)
            {
                // Хост сохраняет мир и закрывает сессию для всех.
                OnlineWorldSync.SaveHostWorld();
                GameNetworkManager.Instance.HostCloseSessionToMenu("Хост покинул игру.");
            }
            else
            {
                GameNetworkManager.Instance.LeaveRoomToMenu(string.Empty);
            }
            return;
        }

        // Сохраняем прогресс перед уходом в главное меню.
        AutoSave();

        // восстанавливаем время и управление
        Time.timeScale = 1f;
        EnableControls();

        // загружаем главное меню
        SceneManager.LoadScene(_menuSceneName);
    }

    public void ResumeGame()
    {
        ToggleMenu();
    }

    public void QuitGame()
    {
        Debug.Log("Выход из игры");

        if (OnlineSession.IsOnline)
        {
            if (OnlineSession.IsHost)
            {
                OnlineWorldSync.SaveHostWorld();
                GameNetworkManager.Instance.HostCloseSessionAndQuit();
            }
            else
            {
                GameNetworkManager.Instance.LeaveAndQuit();
            }
            return;
        }

        // Сохраняем прогресс перед выходом из игры.
        AutoSave();

        // восстанавливаем время
        Time.timeScale = 1f;

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // блокируем курсор в игровых сценах
    private void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // освобождаем курсор для меню
    private void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // при выходе из игры курсор нужно вернуть в нормальное состояние
    void OnApplicationQuit()
    {
        UnlockCursor();
    }
}
