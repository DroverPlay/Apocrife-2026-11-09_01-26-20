using UnityEngine;

/// <summary>
/// Запасная камера тестовой сцены.
/// Камера персонажа приезжает вместе с персонажем (DontDestroyOnLoad) и
/// помечена MainCamera - как только она появилась, запасная камера гаснет,
/// чтобы не было двух картинок и двух MainCamera.
/// Если персонажа в сцене нет - работает запасная камера.
/// </summary>
public class WRXFallbackCamera : MonoBehaviour
{
    private Camera cam;
    private bool done;

    void Start()
    {
        cam = GetComponent<Camera>();
    }

    void Update()
    {
        if (done || cam == null) return;

        // любая другая включённая камера - значит камера персонажа уже здесь
        foreach (var c in Camera.allCameras)
        {
            if (c == cam) continue;
            cam.enabled = false;
            enabled = false;
            done = true;
            return;
        }
    }
}
