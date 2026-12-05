#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Apocrife.EditorTools
{
    /// <summary>
    /// Автозапуск генераторов по запросным файлам.
    ///   Assets/Editor/Inventory/.autobuild.request — предметы + префаб инвентаря
    ///   Assets/Editor/Crafting/.autobuild.request  — рецепты + префаб крафта + верстак в сцене
    /// Файл удаляется после отработки, поэтому повторного цикла не будет.
    /// </summary>
    [InitializeOnLoad]
    public static class InventoryAutoBuild
    {
        private const string InventoryMarker = "Assets/Editor/Inventory/.autobuild.request";
        private const string CraftingMarker = "Assets/Editor/Crafting/.autobuild.request";
        private const string FontMarker = "Assets/Editor/Dev/.fontfix.request";
        private const string SceneMarker = "Assets/Editor/Dev/.openscene.request";
        private const string CleanupMarker = "Assets/Editor/Dev/.cleanup.request";
        private const string LogPath = "Logs/InventoryBuild.log";

        static InventoryAutoBuild()
        {
            EditorApplication.delayCall += TryRun;
        }

        private static void TryRun()
        {
            bool inventory = Consume(InventoryMarker);
            bool crafting = Consume(CraftingMarker);
            bool font = Consume(FontMarker);
            bool cleanup = Consume(CleanupMarker);
            string scenePath = ConsumeText(SceneMarker);

            if (!inventory && !crafting && !font && !cleanup && string.IsNullOrEmpty(scenePath)) return;

            if (cleanup)
            {
                try
                {
                    int removed = SceneCleanup.RemoveWorkbench();
                    WriteLog("cleanup: removed workbenches = " + removed);
                }
                catch (System.Exception e)
                {
                    WriteLog("cleanup FAILED: " + e);
                    Debug.LogException(e);
                }
            }

            if (!string.IsNullOrEmpty(scenePath))
            {
                try
                {
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath);
                    WriteLog("scene opened: " + scenePath);
                }
                catch (System.Exception e)
                {
                    WriteLog("scene open FAILED: " + e);
                    Debug.LogException(e);
                }
            }

            if (font)
            {
                try
                {
                    TmpFontSetup.Ensure();
                    WriteLog("TMP font setup: OK");
                }
                catch (System.Exception e)
                {
                    WriteLog("TMP font setup FAILED: " + e);
                    Debug.LogException(e);
                }
            }

            if (inventory)
            {
                try
                {
                    InventoryAssetGenerator.GenerateAll();
                    WriteLog("Inventory build: OK");
                }
                catch (System.Exception e)
                {
                    WriteLog("Inventory build FAILED: " + e);
                    Debug.LogException(e);
                }
            }

            if (crafting)
            {
                try
                {
                    CraftingAssetGenerator.GenerateAll();
                    WriteLog("Crafting build: OK");
                }
                catch (System.Exception e)
                {
                    WriteLog("Crafting build FAILED: " + e);
                    Debug.LogException(e);
                }
            }
        }

        private static bool Consume(string path)
        {
            if (!File.Exists(path)) return false;

            try
            {
                File.Delete(path);
            }
            catch (System.Exception)
            {
                // файл может быть занят — тогда просто пропускаем
            }

            return true;
        }

        /// <summary>Читает содержимое запросного файла и удаляет его.</summary>
        private static string ConsumeText(string path)
        {
            if (!File.Exists(path)) return null;

            string text = null;

            try
            {
                text = File.ReadAllText(path).Trim();
                File.Delete(path);
            }
            catch (System.Exception)
            {
                // файл может быть занят
            }

            return string.IsNullOrEmpty(text) ? null : text;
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
