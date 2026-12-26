using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using Muryotaisu;
using Apocrife.CarAssembly;

/// <summary>
/// Сетевой слой персонажа (вешается на префаб UniversalCharacter рядом с PhotonView).
///
/// - Синхронизирует позицию, поворот и параметры анимации через OnPhotonSerializeView.
/// - Локальному игроку оставляет управление, камеру и звук; у чужих игроков их отключает.
/// - Внешность применяет из PlayerCustomProperties (ключ "appearance").
/// - В онлайне отключает PersistentObject (им управляет PhotonNetwork.Instantiate).
/// </summary>
[DisallowMultipleComponent]
public class NetworkedPlayer : MonoBehaviour, IPunObservable
{
    private PhotonView _photonView;
    private PlayerController _playerController;
    private PlayerAnimationController _playerAnimation;
    private PlayerHeadLook _headLook;
    private CameraController _cameraController;
    private AdvancedHeadBobController _headBob;
    private WRXCarCamera _wrxCarCamera;
    private CarAssemblyInteractor _carAssemblyInteractor;
    private UniversalCharacterMeshCustomizer _customizer;
    private CharacterController _characterController;
    private Animator _animator;

    private Vector3 _networkPosition;
    private Vector3 _networkEuler;
    private float _networkVelocityX;
    private float _networkVelocityY;
    private bool _networkGrounded = true;
    private bool _networkJump;
    private bool _hasNetworkState;

    private bool _isMine;
    private bool _online;

    private Renderer[] _renderers;
    private Collider[] _colliders;
    private bool[] _rendererWasEnabled;
    private bool[] _colliderWasEnabled;
    private bool _hiddenByScene;

    public bool IsMine
    {
        get { return _isMine; }
    }

    public string Nickname { get; private set; }

    private void Awake()
    {
        _photonView = GetComponent<PhotonView>();
        _playerController = GetComponent<PlayerController>();
        _playerAnimation = GetComponent<PlayerAnimationController>();
        _headLook = GetComponent<PlayerHeadLook>();
        // Камера, покачивание головы, камера машины и сборка авто живут на дочернем объекте Camera.
        _cameraController = GetComponentInChildren<CameraController>(true);
        _headBob = GetComponentInChildren<AdvancedHeadBobController>(true);
        _wrxCarCamera = GetComponentInChildren<WRXCarCamera>(true);
        _carAssemblyInteractor = GetComponentInChildren<CarAssemblyInteractor>(true);
        _customizer = GetComponent<UniversalCharacterMeshCustomizer>();
        _characterController = GetComponent<CharacterController>();
        _animator = GetComponent<Animator>();

        _online = PhotonNetwork.InRoom && _photonView != null;

        if (_online)
        {
            // В онлайне персонаж создаётся через PhotonNetwork.Instantiate:
            // PersistentObject (локальные переходы сцен) здесь не нужен.
            PersistentObject persistent = GetComponent<PersistentObject>();
            if (persistent != null) persistent.enabled = false;

            // У каждого игрока своя сцена: персонаж переживает индивидуальную загрузку сцены
            // и остаётся в DontDestroyOnLoad; чужие игроки из других сцен скрываются.
            DontDestroyOnLoad(gameObject);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
        }
    }

    private void Start()
    {
        if (!_online)
        {
            enabled = false;
            return;
        }

        _isMine = _photonView.IsMine;
        if (_isMine) OnlineSession.LocalPlayer = this;

        Nickname = OnlineSession.GetNick(_photonView.Owner);
        if (!string.IsNullOrEmpty(Nickname)) gameObject.name = "Player_" + Nickname;

        ApplyOwnership();
        ApplyAppearanceFromProperties();
        RefreshSceneVisibility();
    }

    private void OnDestroy()
    {
        if (OnlineSession.LocalPlayer == this) OnlineSession.LocalPlayer = null;
    }

    private void ApplyOwnership()
    {
        // Камера и звук — только у локального игрока.
        Camera[] cameras = GetComponentsInChildren<Camera>(true);
        for (int i = 0; i < cameras.Length; i++)
            if (cameras[i] != null) cameras[i].enabled = _isMine;

        AudioListener[] listeners = GetComponentsInChildren<AudioListener>(true);
        for (int i = 0; i < listeners.Length; i++)
            if (listeners[i] != null) listeners[i].enabled = _isMine;

        // Управление локального игрока.
        SetEnabled(_playerController, _isMine);
        SetEnabled(_playerAnimation, _isMine);
        SetEnabled(_headLook, _isMine);
        SetEnabled(_cameraController, _isMine);
        SetEnabled(_headBob, _isMine);
        SetEnabled(_wrxCarCamera, _isMine);
        SetEnabled(_carAssemblyInteractor, _isMine);

        if (_characterController != null) _characterController.enabled = _isMine;

        if (_isMine)
        {
            // Камера и контроллер должны ссылаться на камеру своего персонажа.
            if (_playerController != null) _playerController.RefreshCamera();
            if (_headLook != null) _headLook.RefreshCamera();
        }
    }

    private static void SetEnabled(Behaviour behaviour, bool value)
    {
        if (behaviour != null) behaviour.enabled = value;
    }

    private void ApplyAppearanceFromProperties()
    {
        if (_customizer == null) return;

        string json = null;
        Player owner = _photonView.Owner;
        if (owner != null && owner.CustomProperties != null &&
            owner.CustomProperties.ContainsKey(OnlineSession.PropAppearance))
        {
            json = owner.CustomProperties[OnlineSession.PropAppearance] as string;
        }

        if (!string.IsNullOrEmpty(json))
        {
            _customizer.ApplyAppearanceEntries(OnlineSession.DeserializeAppearance(json));
        }
        else if (_isMine)
        {
            _customizer.LoadCharacter();
        }
    }

    /// <summary>Включить/выключить управление локальным игроком (например, пока открыто ESC-меню).</summary>
    public void SetInputEnabled(bool inputEnabled)
    {
        if (!_online || !_isMine) return;

        // Выключаем и персонажа, и камеру: иначе при открытом ESC-меню мышь продолжает вращать обзор.
        if (_playerController != null) _playerController.enabled = inputEnabled;
        if (_cameraController != null) _cameraController.enabled = inputEnabled;

        if (inputEnabled)
        {
            if (_playerController != null) _playerController.RefreshCamera();
            if (_headLook != null) _headLook.RefreshCamera();
        }
    }

    /// <summary>Телепортировать локального игрока (загрузка мира, восстановление позиции).</summary>
    /// <summary>
    /// Показать/скрыть чужого игрока: если он находится в другой сцене, его персонаж
    /// не должен быть виден и сталкиваться с объектами локальной сцены.
    /// </summary>
    public void RefreshSceneVisibility()
    {
        if (!_online || _isMine) return;

        bool visible = IsOwnerInLocalScene();
        if (visible == !_hiddenByScene) return;

        if (_renderers == null) _renderers = GetComponentsInChildren<Renderer>(true);
        if (_colliders == null) _colliders = GetComponentsInChildren<Collider>(true);

        if (!visible)
        {
            _rendererWasEnabled = new bool[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;
                _rendererWasEnabled[i] = r.enabled;
                r.enabled = false;
            }

            _colliderWasEnabled = new bool[_colliders.Length];
            for (int i = 0; i < _colliders.Length; i++)
            {
                Collider c = _colliders[i];
                if (c == null) continue;
                _colliderWasEnabled[i] = c.enabled;
                c.enabled = false;
            }

            _hiddenByScene = true;
        }
        else
        {
            if (_rendererWasEnabled != null)
            {
                for (int i = 0; i < _renderers.Length && i < _rendererWasEnabled.Length; i++)
                    if (_renderers[i] != null) _renderers[i].enabled = _rendererWasEnabled[i];
            }

            if (_colliderWasEnabled != null)
            {
                for (int i = 0; i < _colliders.Length && i < _colliderWasEnabled.Length; i++)
                    if (_colliders[i] != null) _colliders[i].enabled = _colliderWasEnabled[i];
            }

            _hiddenByScene = false;
        }
    }

    private bool IsOwnerInLocalScene()
    {
        if (_photonView == null || _photonView.Owner == null) return true;

        string ownerScene = OnlineSession.GetPlayerScene(_photonView.Owner);
        if (string.IsNullOrEmpty(ownerScene)) return true;

        return ownerScene == UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
    }

    /// <summary>Локально уничтожить всех сетевых персонажей (вызывается при выходе из комнаты).</summary>
    public static void DestroyAllLocal()
    {
        NetworkedPlayer[] all = FindObjectsOfType<NetworkedPlayer>();
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null) UnityEngine.Object.Destroy(all[i].gameObject);
    }

    public void Teleport(Vector3 position, Vector3 eulerAngles)
    {
        bool controllerWasEnabled = _characterController != null && _characterController.enabled;
        if (_characterController != null) _characterController.enabled = false;

        transform.SetPositionAndRotation(position, Quaternion.Euler(eulerAngles));

        if (_characterController != null) _characterController.enabled = controllerWasEnabled;

        _networkPosition = position;
        _networkEuler = eulerAngles;
        _hasNetworkState = true;
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (!_online) return;

        if (stream.IsWriting)
        {
            stream.SendNext(transform.position);
            stream.SendNext(transform.eulerAngles);

            if (_playerController != null)
            {
                stream.SendNext(_playerController.InputX);
                stream.SendNext(_playerController.InputY);
                stream.SendNext(_playerController.IsGrounded);
                stream.SendNext(_playerController.JumpTriggered);
            }
            else
            {
                stream.SendNext(0f);
                stream.SendNext(0f);
                stream.SendNext(true);
                stream.SendNext(false);
            }
        }
        else
        {
            _networkPosition = (Vector3)stream.ReceiveNext();
            _networkEuler = (Vector3)stream.ReceiveNext();
            _networkVelocityX = (float)stream.ReceiveNext();
            _networkVelocityY = (float)stream.ReceiveNext();
            _networkGrounded = (bool)stream.ReceiveNext();
            bool jump = (bool)stream.ReceiveNext();

            if (jump) _networkJump = true;
            _hasNetworkState = true;
        }
    }

    private void Update()
    {
        if (!_online || _isMine || !_hasNetworkState) return;

        float t = Mathf.Clamp01(Time.deltaTime * 15f);
        transform.position = Vector3.Lerp(transform.position, _networkPosition, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(_networkEuler), t);

        if (_animator != null && _animator.runtimeAnimatorController != null)
        {
            _animator.SetFloat("VelocityX", _networkVelocityX);
            _animator.SetFloat("VelocityY", _networkVelocityY);
            _animator.SetBool("IsGrounded", _networkGrounded);

            if (_networkJump)
            {
                _animator.SetTrigger("Jump");
                _networkJump = false;
            }
        }
    }
}
