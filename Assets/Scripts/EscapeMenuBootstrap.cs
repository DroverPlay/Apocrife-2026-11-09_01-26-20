using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>
/// Автоматически создаёт ESC-меню в каждой игровой сцене (Game, Game2, TestScene, Dungeon),
/// если в сцене ещё нет своего ESCMenu. В сцене Game меню уже стоит в сцене — там создание пропускается.
/// Живёт только на время сцены: при переходе старая сцена уничтожается, в новой создаётся новое меню.
/// </summary>
public static class EscapeMenuBootstrap
{
    private static bool _installed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (_installed) return;
        _installed = true;

        SceneManager.sceneLoaded += OnSceneLoaded;

        // Стартовая сцена: событие sceneLoaded для неё уже прошло до подписки.
        EnsureMenu(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Только обычная загрузка сцены — аддитивные сцены меню не получают.
        if (mode != LoadSceneMode.Single) return;

        EnsureMenu(scene);
    }

    private static void EnsureMenu(Scene scene)
    {
        if (!Apocrife.UI.SceneCursorState.IsGameplayScene(scene)) return;
        if (Object.FindObjectOfType<ESCMenu>() != null) return;

        // Страховка: без EventSystem клики по кнопкам меню не работают.
        if (Object.FindObjectOfType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        GameObject go = new GameObject("EscapeMenu");
        go.AddComponent<ESCMenu>();
    }
}
