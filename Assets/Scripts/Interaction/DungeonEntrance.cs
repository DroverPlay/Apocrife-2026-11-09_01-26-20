using UnityEngine;
using UnityEngine.SceneManagement;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Вход в подземелье: триггерный коллайдер перед StoneHut.
    /// Игрок наводится/входит в зону, нажимает E — загружается сцена Dungeon.
    /// </summary>
    public class DungeonEntrance : InteractionTarget
    {
        [Header("Переход в подземелье")]
        [Tooltip("Имя сцены в Build Settings")]
        public string sceneName = "Dungeon";

        private bool _loading;

        public override bool IsAvailable => base.IsAvailable && !_loading;

        public override string Prompt
        {
            get
            {
                string action = "войти в подземелье";
                if (interactKey == KeyCode.None) return action;
                return "Нажмите " + interactKey.ToString() + " чтобы " + action;
            }
        }

        public override bool Interact()
        {
            if (_loading) return false;

            if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning("[DungeonEntrance] Сцена не найдена в Build Settings: " + sceneName);
                return false;
            }

            _loading = true;

            DungeonRunState.Instance.CaptureEntryPoint();

            // Онлайн: каждый игрок входит в подземелье сам, остальные остаются в своей сцене.
            if (OnlineSession.IsOnline)
            {
                OnlineWorldSync.RequestSceneChange(sceneName, string.Empty);
                return true;
            }

            SceneManager.LoadScene(sceneName);
            return true;
        }
    }
}
