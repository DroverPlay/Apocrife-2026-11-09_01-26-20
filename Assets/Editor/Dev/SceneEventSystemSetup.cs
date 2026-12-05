#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Apocrife.EditorTools
{
    /// <summary>
    /// Добавляет EventSystem в сцены, где его нет (TestScene, Dungeon).
    /// Без EventSystem UGUI-кнопки не работают: инвентарь, крафт и дев-меню
    /// не принимают клики.
    ///
    /// Маркер: Assets/Editor/Dev/.eventsystem.request
    /// Содержимое - пути к сценам через точку с запятой (пусто = TestScene и Dungeon).
    /// </summary>
    [InitializeOnLoad]
    public static class SceneEventSystemSetup
    {
        private const string Marker = "Assets/Editor/Dev/.eventsystem.request";
        private const string LogPath = "Logs/InventoryBuild.log";

        static SceneEventSystemSetup()
        {
            EditorApplication.delayCall += TryRun;
        }

        private static void TryRun()
        {
            if (!File.Exists(Marker)) return;

            string content = null;

            try
            {
                content = File.ReadAllText(Marker).Trim();
                File.Delete(Marker);
            }
            catch (System.Exception)
            {
                return;
            }

            string[] scenes;

            if (string.IsNullOrEmpty(content))
            {
                scenes = new[] { "Assets/Scenes/TestScene.unity", "Assets/Scenes/Dungeon.unity" };
            }
            else
            {
                scenes = content.Split(';');
            }

            for (int i = 0; i < scenes.Length; i++)
            {
                string path = scenes[i].Trim();
                if (string.IsNullOrEmpty(path)) continue;

                try
                {
                    AddEventSystem(path);
                    WriteLog("EventSystem setup: " + path + " - OK");
                }
                catch (System.Exception e)
                {
                    WriteLog("EventSystem setup FAILED: " + path + " - " + e.Message);
                    Debug.LogError("[EventSystemSetup] " + path + ": " + e);
                }
            }
        }

        private static void AddEventSystem(string scenePath)
        {
            if (!File.Exists(scenePath))
            {
                WriteLog("EventSystem setup: scene not found " + scenePath);
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            EventSystem existing = Object.FindObjectOfType<EventSystem>();
            if (existing != null)
            {
                WriteLog("EventSystem already present in " + scenePath);
                return;
            }

            GameObject go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void WriteLog(string message)
        {
            try
            {
                Directory.CreateDirectory("Logs");
                File.AppendAllText(LogPath, "[" + System.DateTime.Now.ToString("HH:mm:ss") + "] " + message + "\n");
            }
            catch (System.Exception)
            {
                // лог не критичен
            }
        }
    }
}
#endif
