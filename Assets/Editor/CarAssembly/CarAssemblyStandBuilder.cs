using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Apocrife.CarAssembly.EditorTools
{
    /// <summary>
    /// Сборка префаба СТЕНДА - самостоятельной станции сборки автомобиля.
    ///
    /// ЧТО ТЕПЕРЬ В СТЕНДЕ (раньше было только 76 мешей днища, и сцена
    /// с ним ничего не могла):
    ///  - полный набор модулей автомобиля (как в CarBody_Assembly);
    ///  - сокеты этапов с призраками и коллайдерами наведения;
    ///  - CarAssemblyManager - ищет сокеты, ведёт этапы, пишет сохранение;
    ///  - интерфейс: канвас над машиной + экранная панель в углу экрана;
    ///  - привязка инвентаря (адаптер берёт PlayerInventory.Instance).
    ///
    /// ЧТО ТОЧНО НУЖНО ПОСТАВИТЬ В СЦЕНУ:
    /// сам префаб и (для игры) персонажа с камерой - интерактор сборки
    /// живёт на камере игрока и сам находит станцию.
    ///
    /// СУДЬБА МОДУЛЯ "ДНИЩЕ КУЗОВА":
    /// в стенде днище УЖЕ СТОИТ (это и есть "стенд" - поставленное днище),
    /// поэтому для него не создаётся сокет: деталь нельзя ни поставить,
    /// ни снять, и она не занимает место в списке деталей этапа. Сборка
    /// начинается с нулевого этапа, где остаются остальные модули
    /// нулевого этапа (передний и задний подрамники, выхлоп, крыша).
    /// Сокеты остальных модулей - ровно те же, что в основном префабе
    /// (один источник правды - CarAssemblyPrefabBuilder).
    ///
    /// Запуск: меню "Apocrife / CarAssembly / Создать префаб дна (стенд)"
    /// или Apocrife.CarAssembly.EditorTools.CarAssemblyStandBuilder.Build()
    /// </summary>
    public static class CarAssemblyStandBuilder
    {
        public const string TargetPrefabPath = "Assets/Prefabs/CarBody/CarUnderbody_Stand.prefab";

        /// <summary>Идентификатор станции - входит в имя файла сохранения.</summary>
        public const string StationId = "stand";

        /// <summary>Имя корня префаба.</summary>
        private const string RootName = "CarUnderbody_Stand";

        [MenuItem("Apocrife/CarAssembly/Создать префаб дна (стенд)")]
        public static void BuildMenu()
        {
            string report = Build();
            Debug.Log(report);
        }

        /// <summary>
        /// Пересобрать CarUnderbody_Stand.prefab. Возвращает текстовый отчёт.
        /// </summary>
        public static string Build()
        {
            var report = new StringBuilder();
            report.AppendLine("=== Префаб станции сборки (стенд) ===");
            report.AppendLine("Путь: " + TargetPrefabPath);

            GameObject root = new GameObject(RootName);
            try
            {
                var options = new CarAssemblyPrefabBuilder.StationBuildOptions();

                // днище кузова в стенде уже стоит - сокет для него не нужен
                options.PreInstalledModules = new string[] { CarAssemblyPrefabBuilder.GetUnderbodyModuleId() };

                // менеджер и интерфейс - ВНУТРИ префаба: стенд должен
                // работать в пустой сцене, без ручной доводки ссылок
                options.CreateManager = true;
                options.CreateUi = true;

                options.StationId = StationId;

                // новая станция начинает сборку с нуля: старый общий файл
                // сохранения (car_assembly.json) ей не наследуется
                options.UseLegacySaveFallback = false;

                report.Append(CarAssemblyPrefabBuilder.BuildStation(root, options));

                // контроль состава: в префабе не должно быть пустых объектов,
                // висящих компонентов и лишней физики
                int sockets = root.GetComponentsInChildren<CarPartSocket>(true).Length;

                // призраки и коллайдеры считаем СТРУКТУРНО (по детям сокетов),
                // а не через GetComponentInParent: у только что собранного
                // объекта иерархия ещё не "прошита" ссылками на родителей
                int ghosts = 0;
                int hitboxes = 0;
                for (int i = 0; i < sockets; i++)
                {
                    CarPartSocket socket = root.GetComponentsInChildren<CarPartSocket>(true)[i];
                    for (int c = 0; c < socket.transform.childCount; c++)
                    {
                        string childName = socket.transform.GetChild(c).name;
                        if (childName.StartsWith("Ghost_")) ghosts++;
                        if (childName.StartsWith("Hitbox_")) hitboxes++;
                    }
                }

                int colliders = root.GetComponentsInChildren<Collider>(true).Length;
                int scripts = root.GetComponentsInChildren<MonoBehaviour>(true).Length;
                int emptyObjects = CountEmptyObjects(root.transform);

                report.AppendLine("--- КОНТРОЛЬ СТЕНДА ---");
                report.AppendLine("Сокетов CarPartSocket: " + sockets);
                report.AppendLine("Призраков сокетов: " + ghosts);
                report.AppendLine("Коллайдеров наведения (Hitbox): " + hitboxes);
                report.AppendLine("Всего коллайдеров в префабе: " + colliders);
                report.AppendLine("Скриптов в префабе: " + scripts);
                report.AppendLine("Пустых объектов (без меша и компонентов): " + emptyObjects);
                report.AppendLine("Менеджер сборки: " +
                                  (root.GetComponent<CarAssemblyManager>() != null ? "есть" : "НЕТ"));

                // сохраняем префаб
                PrefabUtility.SaveAsPrefabAsset(root, TargetPrefabPath);
                AssetDatabase.SaveAssets();

                report.AppendLine("Префаб сохранён: " + TargetPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }

            return report.ToString();
        }

        // ------------------------------------------------------------------ вспомогательные

        /// <summary>
        /// Считаем объекты, в которых нет ни меша, ни компонентов, ни детей -
        /// это "пустые" заглушки, которые не должны попасть в префаб.
        ///
        /// Служебные узлы самой модели (сиденье DriverSeat, точки крепления
        /// колёс Wheel_*) пропускаем: они часть исходной модели WRX, и на них
        /// ссылается её собственный скрипт WRXCarSeat.
        /// </summary>
        private static int CountEmptyObjects(Transform root)
        {
            int count = 0;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < all.Length; i++)
            {
                Transform tr = all[i];
                if (tr == root) continue;
                if (tr.childCount > 0) continue;
                if (tr.GetComponent<MeshFilter>() != null) continue;
                if (tr.GetComponent<Renderer>() != null) continue;
                if (tr.GetComponent<Collider>() != null) continue;
                if (tr.GetComponent<MonoBehaviour>() != null) continue;

                if (tr.name == "DriverSeat" || tr.name.StartsWith("Wheel_")) continue;

                count++;
            }

            return count;
        }
    }
}
