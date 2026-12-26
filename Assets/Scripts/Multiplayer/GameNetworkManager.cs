using System;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Менеджер онлайн-подключения и комнат PUN2 (живёт DontDestroyOnLoad).
/// Создание/вход в комнату по коду, готовность игроков, старт игры хостом,
/// закрытие сессии при выходе хоста.
/// </summary>
public class GameNetworkManager : MonoBehaviourPunCallbacks
{
    public string menuSceneName = "MainMenu";
    public bool showDebugMessages = true;

    private enum PendingAction { None, CreateRoom, JoinRoom }

    private static GameNetworkManager instance;
    private static string _status = string.Empty;
    private static event Action _stateChanged;

    private PendingAction _pending = PendingAction.None;
    private string _pendingCode = string.Empty;
    private bool _pendingContinueWorld;

    private bool _leaving;
    private bool _quitAfterLeave;
    private string _leaveMessage = string.Empty;
    private bool _ignoreNextDisconnect;

    public static GameNetworkManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<GameNetworkManager>();
                if (instance == null)
                {
                    GameObject obj = new GameObject("GameNetworkManager");
                    instance = obj.AddComponent<GameNetworkManager>();
                }
            }
            return instance;
        }
    }

    public static string Status
    {
        get { return _status; }
    }

    public static void Subscribe(Action handler)
    {
        _stateChanged += handler;
    }

    public static void Unsubscribe(Action handler)
    {
        _stateChanged -= handler;
    }

    public static void SetStatus(string text)
    {
        _status = text ?? string.Empty;
        Action h = _stateChanged;
        if (h != null) h();
    }

    public static string GenerateRoomCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        System.Random rnd = new System.Random();
        char[] code = new char[5];
        for (int i = 0; i < code.Length; i++) code[i] = chars[rnd.Next(chars.Length)];
        return new string(code);
    }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else if (instance != this)
        {
            Destroy(gameObject);
            return;
        }

        // У каждого игрока своя локация: сцены загружаются индивидуально,
        // глобальная синхронизация сцен комнаты не используется.
        PhotonNetwork.AutomaticallySyncScene = false;
        UnlockCursor();
    }

    // ---------------------------------------------------------------
    // Подключение и комнаты
    // ---------------------------------------------------------------

    public void CreateRoom(string nick, string code, bool continueWorld)
    {
        if (PhotonNetwork.InRoom) return;
        if (string.IsNullOrWhiteSpace(nick)) { SetStatus("Введите ник."); return; }
        if (string.IsNullOrWhiteSpace(code)) { SetStatus("Введите код комнаты."); return; }

        nick = nick.Trim();
        code = code.Trim().ToUpperInvariant();

        OnlineSession.Nickname = nick;
        OnlineSession.HostWantsSavedWorld = continueWorld;
        PhotonNetwork.NickName = nick;

        _pendingCode = code;
        _pendingContinueWorld = continueWorld;
        _pending = PendingAction.CreateRoom;

        if (PhotonNetwork.IsConnectedAndReady && !PhotonNetwork.InRoom)
        {
            DoCreateRoom();
            return;
        }

        SetStatus("Подключение к серверу...");
        if (!PhotonNetwork.IsConnected) PhotonNetwork.ConnectUsingSettings();
    }

    public void JoinRoom(string nick, string code)
    {
        if (PhotonNetwork.InRoom) return;
        if (string.IsNullOrWhiteSpace(nick)) { SetStatus("Введите ник."); return; }
        if (string.IsNullOrWhiteSpace(code)) { SetStatus("Введите код комнаты."); return; }

        nick = nick.Trim();
        code = code.Trim().ToUpperInvariant();

        OnlineSession.Nickname = nick;
        PhotonNetwork.NickName = nick;

        _pendingCode = code;
        _pendingContinueWorld = false;
        _pending = PendingAction.JoinRoom;

        if (PhotonNetwork.IsConnectedAndReady && !PhotonNetwork.InRoom)
        {
            DoJoinRoom();
            return;
        }

        SetStatus("Подключение к серверу...");
        if (!PhotonNetwork.IsConnected) PhotonNetwork.ConnectUsingSettings();
    }

    private void DoCreateRoom()
    {
        SetStatus("Создание комнаты...");

        RoomOptions options = new RoomOptions
        {
            MaxPlayers = (byte)OnlineSession.MaxPlayers,
            IsVisible = false,
            IsOpen = true
        };

        PhotonNetwork.CreateRoom(_pendingCode, options, TypedLobby.Default);
    }

    private void DoJoinRoom()
    {
        SetStatus("Вход в комнату " + _pendingCode + "...");
        PhotonNetwork.JoinRoom(_pendingCode);
    }

    public override void OnConnectedToMaster()
    {
        if (showDebugMessages) Debug.Log("[Online] Подключение к серверу Photon установлено.");

        if (_pending == PendingAction.CreateRoom) { DoCreateRoom(); return; }
        if (_pending == PendingAction.JoinRoom) { DoJoinRoom(); return; }
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        _pending = PendingAction.None;
        SetStatus("Не удалось создать комнату: " + message);
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        _pending = PendingAction.None;
        SetStatus(returnCode == ErrorCode.GameDoesNotExist
            ? "Комната не найдена."
            : "Не удалось войти: " + message);
    }

    public override void OnJoinedRoom()
    {
        _pending = PendingAction.None;

        ExitGames.Client.Photon.Hashtable props = new ExitGames.Client.Photon.Hashtable();
        props[OnlineSession.PropNick] = OnlineSession.Nickname;
        props[OnlineSession.PropReady] = false;
        props[OnlineSession.PropSlot] = OnlineSession.SelectedSlot;
        props[OnlineSession.PropAppearance] =
            OnlineSession.SerializeAppearance(OnlineSession.SelectedCharacterAppearance);
        props[OnlineSession.PropScene] = SceneManager.GetActiveScene().name;
        PhotonNetwork.LocalPlayer.SetCustomProperties(props);

        SetStatus("Комната " + PhotonNetwork.CurrentRoom.Name + ". Ожидание игроков...");
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        if (OnlineWorldSync.Instance != null)
            OnlineWorldSync.Instance.HandlePlayerJoined(newPlayer);

        if (showDebugMessages) Debug.Log("[Online] Игрок вошёл: " + OnlineSession.GetNick(newPlayer));
    }

    public override void OnPlayerPropertiesUpdate(Player targetPlayer, ExitGames.Client.Photon.Hashtable changedProps)
    {
        if (changedProps == null) return;

        if (changedProps.ContainsKey(OnlineSession.PropScene) && OnlineWorldSync.Instance != null)
            OnlineWorldSync.Instance.RefreshRemoteSceneVisibility();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        if (OnlineWorldSync.Instance != null)
            OnlineWorldSync.Instance.HandlePlayerLeft(otherPlayer);

        if (showDebugMessages) Debug.Log("[Online] Игрок вышел: " + OnlineSession.GetNick(otherPlayer));
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (_leaving || !PhotonNetwork.InRoom) return;

        // Хост покинул игру — сессия закрывается для всех.
        LeaveRoomToMenu("Хост покинул игру.");
    }

    public override void OnLeftRoom()
    {
        if (!_leaving) return;

        _leaving = false;

        bool quit = _quitAfterLeave;
        _quitAfterLeave = false;
        string message = _leaveMessage;
        _leaveMessage = string.Empty;

        _ignoreNextDisconnect = true;
        if (PhotonNetwork.IsConnected) PhotonNetwork.Disconnect();

        OnlineDataChannel.ResetPending();
        OnlineWorldSync.CleanupOnlineObjects();
        OnlineSession.LocalPlayer = null;

        if (quit)
        {
            QuitNow();
            return;
        }

        OnlineSession.PendingHostMessage = message;
        OnlineSession.OpenOnlineMenuOnSceneLoad = !string.IsNullOrEmpty(message);
        SetStatus(string.Empty);
        SceneManager.LoadScene(menuSceneName);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        if (showDebugMessages) Debug.Log("[Online] OnDisconnected: " + cause);

        if (_ignoreNextDisconnect)
        {
            _ignoreNextDisconnect = false;
            return;
        }

        if (_leaving) return;

        if (SceneManager.GetActiveScene().name != menuSceneName)
        {
            OnlineSession.LocalPlayer = null;
            OnlineWorldSync.CleanupOnlineObjects();
            OnlineSession.PendingHostMessage = "Соединение потеряно: " + cause;
            OnlineSession.OpenOnlineMenuOnSceneLoad = true;
            SceneManager.LoadScene(menuSceneName);
        }
        else
        {
            SetStatus("Нет соединения с сервером: " + cause);
        }
    }

    // ---------------------------------------------------------------
    // Лобби: готовность и старт
    // ---------------------------------------------------------------

    public void ToggleReady()
    {
        if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null) return;

        bool current = false;
        object v;
        if (PhotonNetwork.LocalPlayer.CustomProperties != null &&
            PhotonNetwork.LocalPlayer.CustomProperties.TryGetValue(OnlineSession.PropReady, out v) &&
            v is bool)
        {
            current = (bool)v;
        }

        ExitGames.Client.Photon.Hashtable props = new ExitGames.Client.Photon.Hashtable();
        props[OnlineSession.PropReady] = !current;
        PhotonNetwork.LocalPlayer.SetCustomProperties(props);
    }

    public bool AllPlayersReady()
    {
        if (!PhotonNetwork.InRoom) return false;

        Player[] players = PhotonNetwork.PlayerList;
        for (int i = 0; i < players.Length; i++)
        {
            Player p = players[i];
            if (p == null) continue;
            if (p.IsMasterClient) continue; // хост может запускать игру всегда

            object v;
            bool ready = p.CustomProperties != null &&
                         p.CustomProperties.TryGetValue(OnlineSession.PropReady, out v) &&
                         v is bool && (bool)v;
            if (!ready) return false;
        }

        return true;
    }

    public void StartGame()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;

        if (!AllPlayersReady())
        {
            SetStatus("Не все игроки готовы.");
            return;
        }

        bool loadSavedWorld = OnlineSession.HostWantsSavedWorld &&
                              OnlineWorldSave.HasWorld(OnlineSession.SelectedSlot);

        OnlineWorldSync.HostStartGame(loadSavedWorld);
    }

    // ---------------------------------------------------------------
    // Выход из комнаты / закрытие сессии
    // ---------------------------------------------------------------

    public void LeaveRoomToMenu(string message)
    {
        if (!PhotonNetwork.InRoom)
        {
            SceneManager.LoadScene(menuSceneName);
            return;
        }

        _leaving = true;
        _quitAfterLeave = false;
        _leaveMessage = message ?? string.Empty;
        PhotonNetwork.LeaveRoom(false);
    }

    public void HostCloseSessionToMenu(string message)
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
            OnlineDataChannel.BroadcastOthers("session_close", message ?? "Хост покинул игру.");

        LeaveRoomToMenu(message ?? "Хост покинул игру.");
    }

    public void HostCloseSessionAndQuit()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
            OnlineDataChannel.BroadcastOthers("session_close", "Хост покинул игру.");

        if (!PhotonNetwork.InRoom)
        {
            QuitNow();
            return;
        }

        _leaving = true;
        _quitAfterLeave = true;
        _leaveMessage = string.Empty;
        PhotonNetwork.LeaveRoom(false);
    }

    public void LeaveAndQuit()
    {
        if (!PhotonNetwork.InRoom)
        {
            QuitNow();
            return;
        }

        _leaving = true;
        _quitAfterLeave = true;
        _leaveMessage = string.Empty;
        PhotonNetwork.LeaveRoom(false);
    }

    public void OnRemoteSessionClose(string message)
    {
        if (_leaving) return;
        LeaveRoomToMenu(string.IsNullOrEmpty(message) ? "Хост покинул игру." : message);
    }

    public void ReturnToMenu(string reason = "")
    {
        LeaveRoomToMenu(reason);
    }

    public void DisconnectToMenu()
    {
        LeaveRoomToMenu("Выход в меню");
    }

    private static void QuitNow()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------------------------------------------------------------
    // Курсор
    // ---------------------------------------------------------------

    public void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
