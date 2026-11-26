using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Посадка и высадка персонажа в машину.
///
/// Клавиша F рядом с автомобилем: персонаж садится в салон, скрывается
/// (в моделиWRX кресел нет, поэтому персонаж просто невидим), управление
/// перехватывает WRXCarController, а камера переключается с камеры персонажа
/// (Assets/Scripts/CameraController.cs) на камеру машины (WRXCarCamera).
///
/// То же самое можно вызвать из кода: EnterVehicle() / ExitVehicle().
/// </summary>
public class WRXCarSeat : MonoBehaviour
{
    [Header("Взаимодействие")]
    public KeyCode enterExitKey = KeyCode.F;
    [Tooltip("На каком расстоянии от машины можно сесть")]
    public float interactDistance = 3.5f;
    [Tooltip("Требовать, чтобы персонаж стоял рядом с машиной")]
    public bool requireNearCar = true;

    [Header("Персонаж")]
    [Tooltip("Если пусто - ищем персонажа по камере персонажа или по CharacterController")]
    public GameObject playerOverride;
    [Tooltip("Скрывать персонажа в салоне (в модели кресел нет)")]
    public bool hidePlayer = true;

    [Header("Точка посадки")]
    [Tooltip("Где сидит водитель (для будущих анимаций)")]
    public Transform seatPoint;
    [Tooltip("Куда поставить персонажа при высадке (относительно машины, левая дверь)")]
    public Vector3 exitOffset = new Vector3(-1.9f, 0f, 0.2f);

    /// <summary>Персонаж сейчас в машине.</summary>
    public bool IsPlayerInside { get; private set; }
    /// <summary>Корень автомобиля.</summary>
    public Transform CurrentCar { get { return transform; } }

    private GameObject player;
    private CharacterController characterController;
    private Muryotaisu.MuryotaisuController muryotaisuController;
    private PlayerController playerController;
    private WRXCarController carController;
    private WRXCarCamera carCamera;
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    private Transform playerParent;

    void Awake()
    {
        carController = GetComponent<WRXCarController>();
    }

    void Start()
    {
        ResolvePlayer();

        // камера машины живёт на камере персонажа - обе на одном объекте
        var mainCam = Camera.main;
        if (mainCam != null)
        {
            carCamera = mainCam.GetComponent<WRXCarCamera>();
            if (carCamera == null) carCamera = mainCam.gameObject.AddComponent<WRXCarCamera>();
            carCamera.car = transform;
        }

        // пока никто не сел - машина не реагирует на клавиши
        if (carController != null) carController.SetInputEnabled(false);
    }

    void Update()
    {
        if (enterExitKey == KeyCode.None) return;
        if (!Input.GetKeyDown(enterExitKey)) return;

        if (IsPlayerInside) ExitVehicle();
        else TryEnterVehicle();
    }

    /// <summary>Сесть в машину, если персонаж рядом.</summary>
    public void TryEnterVehicle()
    {
        if (IsPlayerInside) return;
        if (player == null)
        {
            ResolvePlayer();
            if (player == null)
            {
                Debug.LogWarning("[WRXSeat] персонаж не найден в сцене");
                return;
            }
        }
        if (requireNearCar && Vector3.Distance(player.transform.position, transform.position) > interactDistance)
        {
            Debug.Log("[WRXSeat] подойдите ближе к машине");
            return;
        }
        EnterVehicle();
    }

    /// <summary>Сесть в машину без проверки расстояния.</summary>
    public void EnterVehicle()
    {
        if (IsPlayerInside || player == null) return;
        IsPlayerInside = true;

        characterController = player.GetComponent<CharacterController>();
        if (characterController != null) characterController.enabled = false;

        muryotaisuController = player.GetComponent<Muryotaisu.MuryotaisuController>();
        if (muryotaisuController != null) muryotaisuController.enabled = false;

        playerController = player.GetComponent<PlayerController>();
        if (playerController != null) playerController.enabled = false;

        if (hidePlayer)
        {
            hiddenRenderers.Clear();
            foreach (var r in player.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                hiddenRenderers.Add(r);
                r.enabled = false;
            }
        }

        // персонаж едет вместе с машиной
        playerParent = player.transform.parent;
        player.transform.SetParent(transform, true);

        if (carController != null) carController.SetInputEnabled(true);
        if (carCamera != null) carCamera.SetDriving(true);

        Debug.Log("[WRXSeat] персонаж сел в машину, камера переключена на машину");
    }

    /// <summary>Выйти из машины и поставить персонажа рядом с ней.</summary>
    public void ExitVehicle()
    {
        if (!IsPlayerInside || player == null) return;
        IsPlayerInside = false;

        player.transform.SetParent(playerParent, true);

        Vector3 exitPos = transform.TransformPoint(exitOffset);
        RaycastHit hit;
        if (Physics.Raycast(exitPos + Vector3.up * 2f, Vector3.down, out hit, 8f))
            exitPos = hit.point;
        player.transform.position = exitPos;

        foreach (var r in hiddenRenderers) r.enabled = true;
        hiddenRenderers.Clear();

        if (characterController != null) characterController.enabled = true;
        if (muryotaisuController != null) muryotaisuController.enabled = true;
        if (playerController != null) playerController.enabled = true;

        if (carController != null) carController.SetInputEnabled(false);
        if (carCamera != null) carCamera.SetDriving(false);

        Debug.Log("[WRXSeat] персонаж вышел из машины, камера вернулась к персонажу");
    }

    /// <summary>Найти персонажа: сначала камера персонажа, потом любой CharacterController.</summary>
    void ResolvePlayer()
    {
        if (playerOverride != null)
        {
            player = playerOverride;
            return;
        }

        var mainCam = Camera.main;
        if (mainCam != null)
        {
            var camCtrl = mainCam.GetComponent<Muryotaisu.CameraController>();
            if (camCtrl != null && camCtrl.player != null)
            {
                player = camCtrl.player.gameObject;
                return;
            }
        }

        var ctrl = FindObjectOfType<CharacterController>();
        if (ctrl != null) player = ctrl.gameObject;
    }
}
