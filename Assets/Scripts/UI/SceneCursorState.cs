using UnityEngine;
using UnityEngine.SceneManagement;

namespace Apocrife.UI
{
    /// <summary>
    /// Состояние курсора по сценам.
    ///
    /// В игровых сценах (Game, TestScene, Dungeon) курсор должен быть заблокирован,
    /// в меню (главное меню, создание персонажа, загрузка) - свободным.
    /// Раньше блокировку обеспечивал только Photon-менеджер, который есть не везде,
    /// поэтому после перехода из игрового мира курсор оставался свободным.
    /// </summary>
    public class SceneCursorState : MonoBehaviour
    {
        /// <summary>Сцены, в которых курсор свободен (нужен для кнопок интерфейса).</summary>
        private static readonly string[] FreeCursorScenes =
        {
            "MainMenu",
            "CreateCharacter",
            "MainLoading"
        };

        /// <summary>Сцены, в которых идёт игра: доступен прицел и взаимодействие.</summary>
        private static readonly string[] GameplayScenes =
        {
            "Game",
            "Game2",
            "TestScene",
            "Dungeon"
        };

        /// <summary>Это игровая сцена (в ней работает прицел и подбор по клавише).</summary>
        public static bool IsGameplayScene(Scene scene)
        {
            return System.Array.IndexOf(GameplayScenes, scene.name) >= 0;
        }

        public static SceneCursorState Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("SceneCursorState");
            DontDestroyOnLoad(go);
            go.AddComponent<SceneCursorState>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply(SceneManager.GetActiveScene());
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;

            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Apply(scene);
        }

        /// <summary>Ставит курсор в состояние, соответствующее сцене.</summary>
        public static void Apply(Scene scene)
        {
            bool free = System.Array.IndexOf(FreeCursorScenes, scene.name) >= 0;

            if (free)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }
}
