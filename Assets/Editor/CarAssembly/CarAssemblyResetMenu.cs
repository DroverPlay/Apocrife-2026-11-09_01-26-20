using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Apocrife.CarAssembly;

namespace Apocrife.CarAssembly.EditorTools
{
    /// <summary>
    /// Пункт меню "Сбросить сборку" - сбрасывает станцию сборки в открытой
    /// сцене.
    ///
    /// ЧТО ДЕЛАЕТ:
    ///  - снимает все установленные детали (сокеты становятся пустыми);
    ///  - возвращает первый этап сборки;
    ///  - возвращает призраки и коллайдеры сокетов в исходное состояние
    ///    (активны только коллайдеры текущего этапа);
    ///  - удаляет сохранение ЭТОЙ станции, чтобы после сброса машина
    ///    не считалась собранной.
    ///
    /// РАБОТАЕТ И В EDIT MODE, И В PLAY MODE:
    /// в Edit Mode сцена помечается как изменённая (её нужно сохранить,
    /// если сброс должен пережить перезапуск редактора), в Play Mode
    /// состояние меняется сразу в запущенной игре.
    ///
    /// ЧТО НЕ ТРОГАЕТ:
    ///  - сохранения других сцен и других станций (у каждой станции свой файл);
    ///  - сцены, в которых станции сборки нет: выводится понятное сообщение
    ///    и ничего не меняется.
    ///
    /// Запуск: меню "Apocrife / CarAssembly / Сбросить сборку (Reset Assembly)".
    /// </summary>
    public static class CarAssemblyResetMenu
    {
        private const string MenuPath = "Apocrife/CarAssembly/Сбросить сборку (Reset Assembly)";

        [MenuItem(MenuPath, false, 20)]
        public static void ResetAssembly()
        {
            var report = new StringBuilder();

            Scene scene = SceneManager.GetActiveScene();

            CarAssemblyManager primary = CarAssemblyManager.FindPrimaryStation(scene);
            if (primary == null)
            {
                string message = "[CarAssembly] В открытой сцене '" + scene.name +
                                 "' нет станции сборки - сбрасывать нечего. Сцена не изменена.";

                Debug.LogWarning(message);
                report.AppendLine(message);
                return;
            }

            // другие станции этой сцены не трогаем: работает только одна
            // (остальные отключены менеджером при конфликте)
            CarAssemblyManager[] all = Object.FindObjectsOfType<CarAssemblyManager>(true);
            int others = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (all[i].gameObject.scene != scene) continue;
                if (all[i] == primary) continue;
                others++;
            }

            string savePath = primary.StationSavePath;

            primary.ResetAssembly();

            report.AppendLine("[CarAssembly] Сборка сброшена в сцене '" + scene.name + "'.");
            report.AppendLine("  Станция: " + primary.name + " (id '" + primary.StationId + "')");
            report.AppendLine("  Этап: " + (primary.CurrentStage + 1) + " / " + primary.Stages.Count);
            report.AppendLine("  Файл сохранения станции очищен: " + savePath);
            if (others > 0)
                report.AppendLine("  Других станций в сцене не тронуто: " + others);

            // в Edit Mode изменения в сцене нужно сохранить
            if (!Application.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                report.AppendLine("  Сцена помечена как изменённая - сохраните её (Ctrl+S), " +
                                   "если сброс должен пережить перезапуск редактора.");
            }

            Debug.Log(report.ToString());
        }
    }
}
