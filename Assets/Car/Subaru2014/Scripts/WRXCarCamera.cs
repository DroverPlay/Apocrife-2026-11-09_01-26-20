using UnityEngine;

/// <summary>
/// Камера машины - орбитальная камера-преследователь за автомобилем.
///
/// Ставится на тот же объект камеры, что и скрипт камеры персонажа
/// (Assets/Scripts/CameraController.cs). Оба скрипта живут на одной камере,
/// но активен только один: пока персонаж ходит пешком - работает камера
/// персонажа, как только он сел в машину - камера машины, а скрипт камеры
/// персонажа отключается (см. SetDriving).
///
/// Переключение: WRXCarSeat вызывает SetDriving(true/false), либо вручную
/// клавишей toggleDrivingKey (для стенда, где персонажа нет).
/// </summary>
public class WRXCarCamera : MonoBehaviour
{
    [Header("Цель")]
    [Tooltip("Корень машины. Если пусто - берётся тот, за которым сидит игрок.")]
    public Transform car;
    [Tooltip("Высота точки внимания над землёй")]
    public float focusHeight = 0.95f;

    [Header("Положение")]
    public float distance = 5.8f;
    public float minDistance = 3.5f;
    public float maxDistance = 12f;
    public float zoomStep = 1.6f;

    [Header("Мышь")]
    public float mouseSensitivity = 3f;
    [Tooltip("Вверх камеры (градусы)")]
    public float minPitch = -5f;
    public float maxPitch = 42f;
    [Tooltip("Если мышь не двигают - камера сама возвращается за машину")]
    public bool followCarHeading = true;
    public float headingFollowSpeed = 3.5f;

    [Header("Плавность")]
    public float followSmoothness = 8f;
    public float rotationSmoothness = 12f;

    [Header("Отладка")]
    [Tooltip("Ручное включение камеры машины (для стенда без персонажа)")]
    public KeyCode toggleDrivingKey = KeyCode.F8;

    [Header("Вид из салона (от первого лица)")]
    [Tooltip("Точка водителя. Если пусто - берётся seatPoint у WRXCarSeat.")]
    public Transform cockpitAnchor;
    [Tooltip("Смещение камеры относительно точки водителя (в локальных осях машины)")]
    public Vector3 cockpitOffset = new Vector3(0f, 0.55f, 0.15f);
    [Tooltip("Клавиша переключения вида: за машиной / из салона")]
    public KeyCode viewKey = KeyCode.V;
    public float cockpitMouseSensitivity = 2.4f;
    [Tooltip("Насколько можно отвернуть голову в салоне (градусы)")]
    public float cockpitMaxYaw = 150f;
    public float cockpitMaxPitch = 75f;
    [Tooltip("Ближний отсек камеры в салоне - иначе клиппит торпедо")]
    public float cockpitNearClip = 0.05f;

    /// <summary>Текущий активный режим камеры.</summary>
    public bool IsDriving { get; private set; }

    /// <summary>Сейчас вид из салона (от первого лица).</summary>
    public bool CockpitMode { get; private set; }

    private float yawOffset;      // поворот камеры относительно курса машины
    private float pitch;
    private float mouseIdle;
    private float cockpitYaw;     // поворот головы в салоне
    private float cockpitPitch;
    private float defaultNearClip = -1f;
    private Vector3 smoothVelocity;
    private Camera cam;
    private Muryotaisu.CameraController characterCamera;
    private bool lastDebugState;

    void Awake()
    {
        cam = GetComponent<Camera>();
        characterCamera = GetComponent<Muryotaisu.CameraController>();
    }

    void Start()
    {
        // компонент остаётся включённым всегда: так работает отладочная
        // клавиша F8 (стенд без персонажа). Сама камера двигается только
        // когда IsDriving = true, иначе LateUpdate выходит сразу.
    }

    void Update()
    {
        if (toggleDrivingKey != KeyCode.None && Input.GetKeyDown(toggleDrivingKey))
            SetDriving(!IsDriving);

        // переключение вида за машиной / из салона
        if (IsDriving && viewKey != KeyCode.None && Input.GetKeyDown(viewKey))
            ToggleView();
    }

    void LateUpdate()
    {
        if (!IsDriving) return;
        Transform target = ResolveCar();
        if (target == null) return;

        // из салона камера идёт от первого лица, из машины - сзади
        if (CockpitMode)
        {
            UpdateCockpit(target);
            return;
        }

        // --- ручной обзор мышью ---
        float mx = Input.GetAxis("Mouse X") * mouseSensitivity;
        float my = Input.GetAxis("Mouse Y") * mouseSensitivity;
        if (Mathf.Abs(mx) > 0.001f || Mathf.Abs(my) > 0.001f) mouseIdle = 0f;
        else mouseIdle += Time.deltaTime;

        yawOffset += mx;
        // мышь вверх - камера смотрит выше (и опускается), мышь вниз - камера поднимается
        pitch = Mathf.Clamp(pitch - my, minPitch, maxPitch);

        // мышь не трогают - камера плавно возвращается за машину
        if (followCarHeading && mouseIdle > 0.4f)
            yawOffset = Mathf.LerpAngle(yawOffset, 0f, headingFollowSpeed * Time.deltaTime);

        // --- зум колесом мыши ---
        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.01f)
            distance = Mathf.Clamp(distance - scroll * zoomStep, minDistance, maxDistance);

        float yaw = target.eulerAngles.y + yawOffset;
        // pitch > 0 - камера выше машины и смотрит вниз на неё
        Quaternion orbit = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 focus = target.position + Vector3.up * focusHeight;
        Vector3 desired = focus - orbit * Vector3.forward * distance;

        // не даём камере уйти в кузов и в землю
        Vector3 dir = desired - focus;
        float len = dir.magnitude;
        if (len > 0.01f)
        {
            dir /= len;
            RaycastHit[] hits = Physics.RaycastAll(focus, dir, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform h = hits[i].transform;
                if (h == null) continue;
                if (target.IsChildOf(h) || h.IsChildOf(target)) continue;   // сам автомобиль
                desired = hits[i].point - dir * 0.25f;
                break;
            }
        }

        transform.position = Vector3.SmoothDamp(transform.position, desired, ref smoothVelocity, 1f / followSmoothness);

        Vector3 lookDir = focus - transform.position;
        if (lookDir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), rotationSmoothness * Time.deltaTime);
    }

    Transform ResolveCar()
    {
        if (car != null) return car;
        var seat = FindObjectOfType<WRXCarSeat>();
        if (seat != null && seat.CurrentCar != null) return seat.CurrentCar;
        return null;
    }

    /// <summary>Точка водителя: заданная вручную или seatPoint у WRXCarSeat.</summary>
    Transform ResolveCockpitAnchor()
    {
        if (cockpitAnchor != null) return cockpitAnchor;

        var seat = FindObjectOfType<WRXCarSeat>();
        if (seat != null && seat.seatPoint != null)
        {
            cockpitAnchor = seat.seatPoint;
            return cockpitAnchor;
        }

        return null;
    }

    /// <summary>Камера в салоне: от первого лица, с обзором мышью в пределах угла.</summary>
    void UpdateCockpit(Transform target)
    {
        Transform anchor = ResolveCockpitAnchor();
        if (anchor == null)
        {
            // якорь не найден - остаёмся на виде сзади
            CockpitMode = false;
            RestoreNearClip();
            return;
        }

        float mx = Input.GetAxis("Mouse X") * cockpitMouseSensitivity;
        float my = Input.GetAxis("Mouse Y") * cockpitMouseSensitivity;

        cockpitYaw = Mathf.Clamp(cockpitYaw + mx, -cockpitMaxYaw, cockpitMaxYaw);
        cockpitPitch = Mathf.Clamp(cockpitPitch - my, -cockpitMaxPitch, cockpitMaxPitch);

        transform.position = anchor.TransformPoint(cockpitOffset);
        transform.rotation = Quaternion.Euler(cockpitPitch, target.eulerAngles.y + cockpitYaw, 0f);
    }

    /// <summary>Переключить вид: сзади за машиной или из салона.</summary>
    public void ToggleView()
    {
        CockpitMode = !CockpitMode;
        cockpitYaw = 0f;
        cockpitPitch = 0f;

        if (cam == null) cam = GetComponent<Camera>();

        Transform target = ResolveCar();

        if (CockpitMode)
        {
            if (cam != null)
            {
                if (defaultNearClip < 0f) defaultNearClip = cam.nearClipPlane;
                cam.nearClipPlane = cockpitNearClip;
            }

            Transform anchor = ResolveCockpitAnchor();
            if (anchor != null && target != null)
            {
                transform.position = anchor.TransformPoint(cockpitOffset);
                transform.rotation = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
            }
        }
        else
        {
            RestoreNearClip();

            // сразу возвращаемся за машину, без интерполяции
            if (target != null)
            {
                Quaternion orbit = Quaternion.Euler(pitch, target.eulerAngles.y, 0f);
                Vector3 focus = target.position + Vector3.up * focusHeight;
                transform.position = focus - orbit * Vector3.forward * distance;
                transform.rotation = Quaternion.LookRotation(focus - transform.position);
                smoothVelocity = Vector3.zero;
            }
        }
    }

    void RestoreNearClip()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam != null && defaultNearClip > 0f) cam.nearClipPlane = defaultNearClip;
    }

    /// <summary>
    /// Включить камеру машины (и выключить камеру персонажа) или наоборот.
    /// </summary>
    public void SetDriving(bool value)
    {
        if (IsDriving == value && characterCamera != null) return;
        IsDriving = value;

        if (value)
        {
            Transform target = ResolveCar();
            if (target != null)
            {
                yawOffset = 0f;
                pitch = 11f;
                mouseIdle = 0f;
                // сразу встаём за машину, без интерполяции
                Quaternion orbit = Quaternion.Euler(pitch, target.eulerAngles.y, 0f);
                Vector3 focus = target.position + Vector3.up * focusHeight;
                transform.position = focus - orbit * Vector3.forward * distance;
                transform.rotation = Quaternion.LookRotation(focus - transform.position);
                smoothVelocity = Vector3.zero;
            }
        }

        enabled = true;
        // камера персонажа отключается на время поездки и включается обратно
        if (characterCamera != null) characterCamera.enabled = !value;

        if (!value)
        {
            // вышли из машины - возвращаем вид сзади и обычный отсек камеры
            CockpitMode = false;
            cockpitYaw = 0f;
            cockpitPitch = 0f;
            RestoreNearClip();
        }
    }
}
