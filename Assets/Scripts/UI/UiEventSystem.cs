using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Apocrife.UI
{
    /// <summary>
    /// Страховка на случай, если в сцене нет EventSystem.
    /// Без него UGUI не обрабатывает клики: не работают кнопки инвентаря,
    /// окна крафта и дев-меню (F11).
    ///
    /// Поведение:
    ///  - на старте и после загрузки каждой сцены проверяем наличие EventSystem;
    ///  - если его нет - создаём в этой сцене (объект сцены, при уходе из сцены исчезает);
    ///  - если в сцене свой EventSystem есть - ничего не делаем, дублей не возникает.
    /// </summary>
    public static class UiEventSystem
    {
        private static bool _installed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Install()
        {
            if (_installed) return;
            _installed = true;

            GameObject go = new GameObject("UiEventSystemGuard");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<UiEventSystemGuard>();
        }
    }

    /// <summary>Следит за сценами и создаёт EventSystem там, где его нет.</summary>
    public class UiEventSystemGuard : MonoBehaviour
    {
        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void Start()
        {
            EnsureEventSystem();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureEventSystem();
        }

        /// <summary>Создаёт EventSystem в текущей сцене, если его там нет.</summary>
        public static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null) return;

            GameObject go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }
    }
}
