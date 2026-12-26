using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Переход между сценами из ESC-меню.
/// Кнопка "Тестовая сцена" в меню игры грузит сцену с машиной.
/// </summary>
public class WRXSceneTravel : MonoBehaviour
{
    [Tooltip("Имя сцены, в которую ведёт кнопка")]
    public string sceneName = "TestScene";

    /// <summary>Кнопка "Тестовая сцена".</summary>
    public void GoToTestScene()
    {
        Travel(sceneName);
    }

    /// <summary>Перейти в указанную сцену.</summary>
    public void Travel(string scene)
    {
        if (string.IsNullOrEmpty(scene)) return;
        Debug.Log("[WRXTravel] переход в сцену " + scene);

        // ESC-меню останавливает время и гасит управление - возвращаем как было
        Time.timeScale = 1f;

        // Онлайн: переход индивидуальный — остальные игроки остаются в своей сцене.
        if (OnlineSession.IsOnline)
        {
            OnlineSession.SetLocalInputEnabled(true);
            OnlineWorldSync.RequestSceneChange(scene, string.Empty);
            return;
        }

        var cam = FindObjectOfType<Muryotaisu.CameraController>();
        if (cam != null) cam.enabled = true;

        var muryotaisu = FindObjectOfType<Muryotaisu.MuryotaisuController>();
        if (muryotaisu != null) muryotaisu.enabled = true;

        var player = FindObjectOfType<PlayerController>();
        if (player != null) player.enabled = true;

        SceneManager.LoadScene(scene);
    }
}
