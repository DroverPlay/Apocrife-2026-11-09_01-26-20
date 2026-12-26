using UnityEngine;

public class PlayerHeadLook : MonoBehaviour
{
    private Animator animator;
    private Transform cameraTransform;

    [Header("Настройки взгляда")]
    [Range(0, 1)] public float lookWeight = 0.8f;      // Общий вес (0 - выкл, 1 - жестко смотрит)
    [Range(0, 1)] public float bodyWeight = 0.1f;      // Насколько сильно при этом гнется тело
    [Range(0, 1)] public float headWeight = 0.9f;      // Насколько сильно поворачивается именно голова
    [Range(0, 1)] public float clampWeight = 0.5f;     // Ограничение поворота (чтобы не скрутить шею на 180 градусов)

    private void Awake()
    {
        animator = GetComponent<Animator>();
    }

    private void Start()
    {
        RefreshCamera();
    }

    // Перечитать камеру своего персонажа (не Camera.main: в сцене может быть чужая камера).
    public void RefreshCamera()
    {
        Muryotaisu.CameraController camCtrl = GetComponentInChildren<Muryotaisu.CameraController>(true);
        if (camCtrl != null)
        {
            cameraTransform = camCtrl.transform;
            return;
        }

        Camera ownCamera = GetComponentInChildren<Camera>(true);
        if (ownCamera != null)
        {
            cameraTransform = ownCamera.transform;
            return;
        }

        cameraTransform = Camera.main != null ? Camera.main.transform : null;
    }

    // Специальный метод Unity для работы с IK аниматора
    private void OnAnimatorIK(int layerIndex)
    {
        if (animator == null || cameraTransform == null) return;

        // Включаем вес взгляда
        animator.SetLookAtWeight(lookWeight, bodyWeight, headWeight, 0f, clampWeight);

        // Задаем точку, КУДА смотреть. 
        // Мы берем точку прямо перед камерой на расстоянии 10 метров
        Vector3 targetLookPos = cameraTransform.position + cameraTransform.forward * 10f;

        // Заставляем голову повернуться туда
        animator.SetLookAtPosition(targetLookPos);
    }
}
