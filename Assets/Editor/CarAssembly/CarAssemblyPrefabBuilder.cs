using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Apocrife.CarAssembly;

namespace Apocrife.CarAssembly.EditorTools
{
    /// <summary>
    /// Сборка префаба автомобиля WRX для поэтапной сборки.
    ///
    /// Что делает:
    ///  - кладёт внутрь CarBody_Assembly.prefab ПОЛНЫЙ экземпляр WRX_Car2014
    ///    (модель распаковывается, чтобы меши можно было собрать в узлы);
    ///  - раскладывает меши модели по крафтовым узлам (модулям);
    ///  - для каждого узла создаёт ОДИН сокет CarPartSocket:
    ///      * installedVisual = общий родительский объект узла (Part_*);
    ///      * ghostObject      = один объект с копиями мешей узла (призрак);
    ///      * socketCollider   = бокс на слое CarGhost по суммарным габаритам узла;
    ///      * requiredItemId   = реальный id предмета из Resources/Items;
    ///      * displayName      = нейтральное название узла (без стороны);
    ///      * socketId         = устойчивый id (не зависит от имён объектов);
    ///  - сокеты одного узла (левая/правая часть) имеют ОДИНАКОВЫЕ
    ///    requiredItemId и displayName - чтобы UI собирал их в одну строку.
    ///
    /// Запуск: меню "Apocrife / CarAssembly / Пересобрать префаб WRX"
    /// или Apocrife.CarAssembly.EditorTools.CarAssemblyPrefabBuilder.Build()
    /// </summary>
    public static class CarAssemblyPrefabBuilder
    {
        public const string TargetPrefabPath = "Assets/Prefabs/CarBody/CarBody_Assembly.prefab";
        private const string CarPrefabPath = "Assets/Car/Subaru2014/prefab/WRX_Car2014.prefab";
        private const string GhostMaterialPath = "Assets/Prefabs/CarBody/CarAssembly_Ghost.mat";
        private const string SocketsRootName = "Sockets";
        private const string CarRootName = "WRX_Car2014";

        // ------------------------------------------------------------------ описание сокетов

        private class SocketDef
        {
            public string Id;
            public int Stage;
            public string ItemId;
            public string DisplayName;
            public string ParentName;
            public string[] Meshes;

            /// <summary>
            /// Меши, которые едут вместе с модулем, но НЕ входят в призрак
            /// и в габариты коллайдера сокета.
            ///
            /// Зачем: некоторые детали визуально связаны с другим модулем
            /// (например, мотор и подкапотное пространство - с крышей).
            /// Они должны появляться и исчезать вместе со своим модулем
            /// (лежать в общем узле Part_*), но не должны попадать в
            /// призрак и не должны раздувать коллайдер сокета на весь кузов.
            /// </summary>
            public string[] AttachedMeshes;

            public SocketDef(string id, int stage, string itemId, string displayName, string parentName, params string[] meshes)
            {
                Id = id;
                Stage = stage;
                ItemId = itemId;
                DisplayName = displayName;
                ParentName = parentName;
                Meshes = meshes;
                AttachedMeshes = new string[0];
            }
        }

        /// <summary>
        /// Все узлы автомобиля.
        ///
        /// stage 0 - ходовая и силовой каркас
        /// stage 1 - подвеска, тормоза, колёса
        /// stage 2 - салон и остекление
        /// stage 3 - крупные кузовные панели и двери
        /// stage 4 - бамперы, оптика, зеркала
        /// </summary>
        private static SocketDef[] BuildDefinitions()
        {
            return new SocketDef[]
            {
                // ---------------- stage 0: ходовая и силовой каркас ----------------
                new SocketDef("underbody", 0, "part_Underbody", "Днище кузова", "WRX_Chassis",
                    "Underbody", "SK_FloorPan_R",
                    "Floor_Rib_Cross_3L", "Floor_Rib_Cross_3R",
                    "Floor_Rib_L_Front", "Floor_Rib_L_Mid_1", "Floor_Rib_L_Mid_3", "Floor_Rib_L_Rear",
                    "Floor_Rib_R_Front", "Floor_Rib_R_Mid_1", "Floor_Rib_R_Mid_3", "Floor_Rib_R_Rear",
                    "Spare_Rib_Cross_1", "Spare_Rib_Cross_2", "Spare_Rib_Cross_3",
                    "Spare_Rib_Long_L", "Spare_Rib_Long_R", "Spare_Wheel_Well",
                    "Fuel_Tank_L", "Fuel_Tank_R",
                    "Fuel_Tank_Strap_R_2.001", "Fuel_Tank_Strap_R_2.002",
                    "Fuel_Tank_Strap_R_2.003", "Fuel_Tank_Strap_R_2.004",
                    "Skid_Plate_L", "Skid_Plate_R"),

                new SocketDef("front_subframe", 0, "part_Front_Gear", "Передний подрамник", "WRX_Chassis",
                    "Front_Subframe", "Front_SteeringRack", "Front_SwayBar",
                    "Front_SwayLink_L", "Front_SwayLink_R",
                    "Front_Knuckle_L", "Front_Knuckle_R",
                    "Front_Hub_L", "Front_Hub_R"),

                new SocketDef("rear_subframe", 0, "part_Rear_Gear", "Задний подрамник", "WRX_Chassis",
                    "Rear_Subframe", "Rear_Diff", "Rear_SwayBar",
                    "Axle_L", "Axle_R",
                    "Rear_Knuckle_L", "Rear_Knuckle_R"),

                new SocketDef("exhaust", 0, "part_Exhaust", "Выхлоп", "WRX_Chassis",
                    "Exhaust_Main_F", "Exhaust_Main_R", "Exhaust_Resonator",
                    "Exhaust_Split_L", "Exhaust_Split_R",
                    "Exhaust_Muffler_L", "Exhaust_Muffler_R",
                    "Exhaust_Muffler_Hanger_L", "Exhaust_Muffler_Hanger_R",
                    "Exhaust_Tip_L1", "Exhaust_Tip_L2", "Exhaust_Tip_R1", "Exhaust_Tip_R2",
                    "Exhaust_Clamp_L_1", "Exhaust_Clamp_L_2", "Exhaust_Clamp_R_1", "Exhaust_Clamp_R_2",
                    "Exhaust_Flange_Split_L", "Exhaust_Flange_Split_R",
                    "Exhaust_Hanger_L_1", "Exhaust_Hanger_L_2", "Exhaust_Hanger_R_1", "Exhaust_Hanger_R_2",
                    "Heat_Shield_Split_L", "Heat_Shield_Split_R", "Heat_Shield_Tunnel_Rear"),

                new SocketDef("roof", 0, "part_Roof", "Крыша", "WRX_Exterior",
                    "Roof")
                {
                    // Мотор и подкапотное пространство едут вместе с крышей:
                    // до установки крыши их не видно, после - появляются.
                    // В призрак и в габариты коллайдера сокета они НЕ входят
                    // (иначе коллайдер крыши растянулся бы на весь кузов).
                    AttachedMeshes = new string[] { "SK_Engine", "SK_EngineBayPaint.008" }
                },

                // ---------------- stage 1: подвеска, тормоза, колёса ----------------
                new SocketDef("front_suspension", 1, "part_Front_Suspension", "Передняя подвеска", "WRX_Chassis",
                    "Front_Spring_L", "Front_Spring_R",
                    "Front_StrutBody_L", "Front_StrutBody_R",
                    "Front_StrutPiston_L", "Front_StrutPiston_R",
                    "Front_LowerArm_L", "Front_LowerArm_R",
                    "Front_UpperArm_L", "Front_UpperArm_R",
                    "Front_TieRod_L", "Front_TieRod_R",
                    "Front_RackBoot_L", "Front_RackBoot_R"),

                new SocketDef("rear_suspension", 1, "part_Rear_Suspension", "Задняя подвеска", "WRX_Chassis",
                    "Rear_Spring_L", "Rear_Spring_R",
                    "Rear_Strut_Body_L", "Rear_Strut_Body_R",
                    "Rear_Strut_Piston_L", "Rear_Strut_Piston_R",
                    "Trailing_Arm_L", "Trailing_Arm_R",
                    "Endlink_L", "Endlink_R",
                    "Lower_Control_Arm_L", "Lower_Control_Arm_R",
                    "Upper_Control_Arm_L", "Upper_Control_Arm_R"),

                new SocketDef("brake_fl", 1, "part_Brakes", "Тормоза", "WRX_Chassis",
                    "Front_BrakeDisc_L", "Front_BrakeCaliper_L"),
                new SocketDef("brake_fr", 1, "part_Brakes", "Тормоза", "WRX_Chassis",
                    "Front_BrakeDisc_R", "Front_BrakeCaliper_R"),
                new SocketDef("brake_rl", 1, "part_Brakes", "Тормоза", "WRX_Chassis",
                    "Front_BrakeDisc_L.001", "Front_BrakeCaliper_L.001"),
                new SocketDef("brake_rr", 1, "part_Brakes", "Тормоза", "WRX_Chassis",
                    "Front_BrakeDisc_R.001", "Front_BrakeCaliper_R.001"),

                new SocketDef("wheel_fl", 1, "part_Wheel", "Колесо", "WRX_Wheels",
                    "Wheel_FL_Rim", "Wheel_FL_Bolts", "Wheel_FL_Tire"),
                new SocketDef("wheel_fr", 1, "part_Wheel", "Колесо", "WRX_Wheels",
                    "Wheel_FR_Rim", "Wheel_FR_Bolts", "Wheel_FR_Tire"),
                new SocketDef("wheel_rl", 1, "part_Wheel", "Колесо", "WRX_Wheels",
                    "Wheel_RL_Rim", "Wheel_RL_Bolts", "Wheel_RL_Tire"),
                new SocketDef("wheel_rr", 1, "part_Wheel", "Колесо", "WRX_Wheels",
                    "Wheel_RR_Rim", "Wheel_RR_Bolts", "Wheel_RR_Tire"),

                // ---------------- stage 2: салон и остекление ----------------
                new SocketDef("cabin", 2, "part_Salon", "Салон", "WRX_Interior",
                    "SK_Cabin_Shell2", "SK_Cabin_mirror", "SK_Console",
                    "SK_RoofTrim", "SK_SteeringWheel_Mesh"),

                new SocketDef("windshield", 2, "part_Glass_Windshield_Inner", "Лобовое стекло", "WRX_Exterior",
                    "Glass_Windshield", "Glass_Windshield_Inner"),

                new SocketDef("rear_window", 2, "part_Glass_Rear", "Заднее стекло", "WRX_Exterior",
                    "Glass_Rear", "Glass_Rear_Inner"),

                // ---------------- stage 3: кузовные панели и двери ----------------
                new SocketDef("fender_fl", 3, "part_Fender_FL", "Переднее крыло", "WRX_Exterior",
                    "Fender_FL"),
                new SocketDef("fender_fr", 3, "part_Fender_FL", "Переднее крыло", "WRX_Exterior",
                    "Fender_FR"),

                new SocketDef("rocker_l", 3, "part_Skirt_L", "Порог", "WRX_Exterior",
                    "Skirt_L"),
                new SocketDef("rocker_r", 3, "part_Skirt_L", "Порог", "WRX_Exterior",
                    "Skirt_R"),

                new SocketDef("door_fl", 3, "part_Door_FL", "Дверь передняя", "WRX_Exterior",
                    "Door_FL", "Glass_Side_FL", "SK_DoorPanel_FL"),
                new SocketDef("door_fr", 3, "part_Door_FL", "Дверь передняя", "WRX_Exterior",
                    "Door_FR", "Glass_Side_FR", "SK_DoorPanel_FR"),

                new SocketDef("door_rl", 3, "part_Door_RL", "Дверь задняя", "WRX_Exterior",
                    "Door_RL", "Glass_Side_RL", "SK_RearLiner_RL"),
                new SocketDef("door_rr", 3, "part_Door_RL", "Дверь задняя", "WRX_Exterior",
                    "Door_RR", "Glass_Side_RR", "SK_RearLiner_RR"),

                new SocketDef("hood", 3, "part_Hood", "Капот", "WRX_Exterior",
                    "Hood"),

                new SocketDef("trunk_lid", 3, "part_Hatch", "Крышка багажника", "WRX_Exterior",
                    "Hatch", "Glass_Hatch", "Glass_Hatch_Outer"),

                // ---------------- stage 4: бамперы, оптика, зеркала ----------------
                new SocketDef("front_bumper", 4, "part_Bumper_Front", "Передний бампер", "WRX_Exterior",
                    "Bumper_Front", "Grille_Lower", "Grille_Upper",
                    "Vent_Front_L", "Vent_Front_R"),

                new SocketDef("rear_bumper", 4, "part_Bumper_Rear", "Задний бампер", "WRX_Exterior",
                    "Bumper_Rear"),

                new SocketDef("headlight_fl", 4, "part_Headlight_FL", "Передняя фара", "WRX_Exterior",
                    "Headlight_FL_Lens", "Headlight_FL", "Headlight_FL_Bulb_A",
                    "Headlight_FL_Bulb_B", "Headlight_FL_Detail", "Headlight_FL_Trim"),
                new SocketDef("headlight_fr", 4, "part_Headlight_FL", "Передняя фара", "WRX_Exterior",
                    "Headlight_FR_Lens", "Headlight_FR", "Headlight_FR_Bulb_A",
                    "Headlight_FR_Bulb_B", "Headlight_FR_Detail", "Headlight_FR_Trim"),

                new SocketDef("foglight_fl", 4, "part_FogLights_L", "Противотуманка", "WRX_Exterior",
                    "FogLights_L"),
                new SocketDef("foglight_fr", 4, "part_FogLights_L", "Противотуманка", "WRX_Exterior",
                    "FogLights_R"),

                new SocketDef("taillight_rl", 4, "part_Taillight_L", "Задний фонарь", "WRX_Exterior",
                    "Taillight_L", "Taillight_L_Lens"),
                new SocketDef("taillight_rr", 4, "part_Taillight_L", "Задний фонарь", "WRX_Exterior",
                    "Taillight_R", "Taillight_R_Lens"),

                new SocketDef("center_taillight_rl", 4, "part_Taillight_Center_L", "Задний центральный фонарь", "WRX_Exterior",
                    "Taillight_Center_L", "Taillight_Center_Lens_L"),
                new SocketDef("center_taillight_rr", 4, "part_Taillight_Center_L", "Задний центральный фонарь", "WRX_Exterior",
                    "Taillight_Center_R", "Taillight_Center_Lens_R"),

                new SocketDef("mirror_fl", 4, "part_Mirror_FL", "Боковое зеркало", "WRX_Exterior",
                    "Mirror_FL", "Mirror_FL_Mount"),
                new SocketDef("mirror_r", 4, "part_Mirror_FL", "Боковое зеркало", "WRX_Exterior",
                    "Mirror_FR", "Mirror_FR_Mount"),
            };
        }

        // ------------------------------------------------------------------ сборка

        [MenuItem("Apocrife/CarAssembly/Пересобрать префаб WRX (5 этапов)")]
        public static void BuildMenu()
        {
            string report = Build();
            Debug.Log(report);
        }

        /// <summary>
        /// Параметры сборки станции.
        ///
        /// Станция - это самодостаточное рабочее место сборки автомобиля:
        /// машина, сокеты этапов, призраки, коллайдеры и интерфейс.
        /// Основной префаб (CarBody_Assembly) и стенд (CarUnderbody_Stand)
        /// собираются ОДНИМ и тем же кодом - иначе они рано или поздно
        /// разойдутся по составу модулей и по этапам.
        /// </summary>
        public class StationBuildOptions
        {
            /// <summary>
            /// Модули, которые в этой станции уже стоят. Для них не создаётся
            /// сокет: деталь нельзя ни поставить, ни снять, и она не влияет
            /// на счётчик этапа. Пример - "Днище кузова" в стенде.
            /// </summary>
            public string[] PreInstalledModules = new string[0];

            /// <summary>Создать CarAssemblyManager в корне станции.</summary>
            public bool CreateManager = false;

            /// <summary>Создать интерфейс станции (канвас над машиной + экранная панель).</summary>
            public bool CreateUi = false;

            /// <summary>Идентификатор станции - участвует в имени файла сохранения.</summary>
            public string StationId = "";

            /// <summary>
            /// Разрешить миграцию старого общего сохранения (car_assembly.json)
            /// в собственный файл станции. Только для старой сцены с уже
            /// собранной машиной; новые станции начинают с нуля.
            /// </summary>
            public bool UseLegacySaveFallback = false;
        }

        /// <summary>
        /// Пересобрать CarBody_Assembly.prefab. Возвращает текстовый отчёт.
        /// </summary>
        public static string Build()
        {
            var report = new StringBuilder();
            report.AppendLine("=== Префаб сборки автомобиля (CarBody_Assembly) ===");
            report.AppendLine("Путь: " + TargetPrefabPath);

            GameObject root = PrefabUtility.LoadPrefabContents(TargetPrefabPath);
            try
            {
                report.Append(BuildStation(root, new StationBuildOptions()));

                PrefabUtility.SaveAsPrefabAsset(root, TargetPrefabPath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return report.ToString();
        }

        /// <summary>
        /// Общая сборка станции: машина, модули, сокеты, призраки, коллайдеры,
        /// и (по опции) менеджер с интерфейсом.
        ///
        /// ПРЕФАБ НЕ СОХРАНЯЕТСЯ - вызывающий сам решает, куда сохранять
        /// (основной префаб и стенд сохраняются по-своему).
        /// Возвращает текстовый отчёт.
        /// </summary>
        public static string BuildStation(GameObject root, StationBuildOptions options)
        {
            var report = new StringBuilder();
            if (options == null) options = new StationBuildOptions();

            SocketDef[] definitions = BuildDefinitions();

            // первый этап - тот, на котором префаб стартует в игре:
            // только его сокеты активны, остальные выключены
            int firstStage = int.MaxValue;
            for (int i = 0; i < definitions.Length; i++)
                if (definitions[i].Stage < firstStage) firstStage = definitions[i].Stage;
            if (firstStage == int.MaxValue) firstStage = 0;
            report.AppendLine("Первый этап (активные сокеты в префабе): " + firstStage);

            int ghostLayer = CarAssemblyLayerUtility.EnsureLayer();
            report.AppendLine("Слой CarGhost: индекс " + ghostLayer);

            Material ghostMaterial = GetOrCreateGhostMaterial();

            try
            {
                // 1. чистим старое содержимое (старые сокеты и старый кузов)
                for (int i = root.transform.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

                // 2. кладём полный экземпляр WRX
                GameObject carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefabPath);
                if (carPrefab == null)
                {
                    report.AppendLine("ОШИБКА: не найден " + CarPrefabPath);
                    return report.ToString();
                }

                GameObject car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab, root.transform);
                car.name = CarRootName;
                car.transform.localPosition = Vector3.zero;
                car.transform.localRotation = Quaternion.identity;
                car.transform.localScale = Vector3.one;

                // распаковываем: узлы должны быть обычными объектами префаба,
                // чтобы меши можно было собрать в общие группы
                PrefabUtility.UnpackPrefabInstance(car, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                // контейнер кузова: сдвигает машину над землёй.
                // Смещение живёт здесь, а не на корне машины, чтобы
                // координаты внутри префаба оставались согласованными.
                GameObject body = new GameObject("CarBody");
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = new Vector3(0f, 0.46f, 0f);
                body.transform.localRotation = Quaternion.identity;
                body.transform.localScale = Vector3.one;
                car.transform.SetParent(body.transform, false);

                // 3. машина статична (сборка, а не езда)
                Rigidbody rb = car.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                    rb.useGravity = false;
                }
                WheelCollider[] wheels = car.GetComponentsInChildren<WheelCollider>(true);
                for (int i = 0; i < wheels.Length; i++) wheels[i].enabled = false;

                // 4. карта мешей модели
                Dictionary<string, Transform> meshObjects = CollectMeshes(car);
                Dictionary<Transform, List<Transform>> lodPairs = MatchLodLevels(car);

                // 4.1 отвязываем меши разных модулей друг от друга.
                //     В модели WRX зеркало (Mirror_FL) - ребёнок двери (Door_FL),
                //     задний центральный фонарь - ребёнок крышки багажника,
                //     а противотуманки - дети переднего бампера. Если эти связи
                //     не разорвать, перенос модуля двери увёл бы за собой
                //     зеркало, и модуль "Боковое зеркало" остался бы пустым.
                //     Связи ВНУТРИ одного модуля сохраняются (обод колеса
                //     остаётся родителем шины и болтов).
                Dictionary<Transform, string> meshModule = BuildMeshModuleMap(definitions, meshObjects);
                int detached = DetachForeignMeshes(car.transform, meshModule);
                report.AppendLine("Мешей отвязано от чужих модулей: " + detached);

                // 5. контейнер сокетов
                GameObject socketsRoot = new GameObject(SocketsRootName);
                socketsRoot.transform.SetParent(car.transform, false);

                // 6. узлы и сокеты
                var usedIds = new HashSet<string>();
                int socketCount = 0;
                int lodMoved = 0;
                int attachedCount = 0;
                var missingMeshes = new List<string>();

                for (int d = 0; d < definitions.Length; d++)
                {
                    SocketDef def = definitions[d];

                    if (!usedIds.Add(def.Id))
                    {
                        report.AppendLine("ОШИБКА: дубликат socketId " + def.Id);
                        continue;
                    }

                    // 6.1 собираем меши узла
                    var nodeMeshes = new List<Transform>();
                    for (int m = 0; m < def.Meshes.Length; m++)
                    {
                        Transform mesh;
                        if (!meshObjects.TryGetValue(def.Meshes[m], out mesh))
                        {
                            missingMeshes.Add(def.Id + " -> " + def.Meshes[m]);
                            continue;
                        }
                        nodeMeshes.Add(mesh);
                    }

                    if (nodeMeshes.Count == 0)
                    {
                        report.AppendLine("ПРОПУЩЕН сокет " + def.Id + ": не найдено ни одного меша");
                        continue;
                    }

                    // 6.2 общий родитель узла
                    Transform parent = FindChild(car.transform, def.ParentName);
                    if (parent == null) parent = car.transform;

                    GameObject node = new GameObject("Part_" + def.Id);
                    node.transform.SetParent(parent, false);

                    // 6.3 переносим в узел ТОЛЬКО КОРНИ модуля (со всем поддеревом).
                    //     Внутри модуля иерархия сохраняется: обод остаётся
                    //     родителем шины и болтов. Если разорвать её (как было
                    //     раньше), то WRXCarController - который двигает только
                    //     обод - увёл бы обод в сторону, а шину с болтами
                    //     оставил бы стоять на месте.
                    List<Transform> moduleRoots = CollectModuleRoots(nodeMeshes, car.transform);
                    for (int m = 0; m < moduleRoots.Count; m++)
                        moduleRoots[m].SetParent(node.transform, true);

                    // 6.3.1 МЕШИ, ПРИВЯЗАННЫЕ К МОДУЛЮ (AttachedMeshes).
                    //      Они переезжают в тот же узел Part_* - значит
                    //      включаются и выключаются вместе с модулем
                    //      (installedVisual = node): до установки крыши
                    //      мотор и подкапотное пространство выключены,
                    //      после установки - появляются вместе с ней.
                    //
                    //      Пример: мотор (SK_Engine) и подкапотное
                    //      пространство (SK_EngineBayPaint.008) едут
                    //      вместе с крышей.
                    //
                    //      Перенос делается ДО сбора состава модуля (6.3.2),
                    //      поэтому призмак сокета включает и мотор.
                    //      А коллайдер сокета (6.7) считается ТОЛЬКО по
                    //      "своим" мешам модуля - иначе коллайдер крыши
                    //      растянулся бы на 2.7 м (мотор стоит на ~2 м
                    //      впереди крыши) и перехватывал наведение на
                    //      детали других сокетов.
                    var attachedRoots = new List<Transform>();
                    if (def.AttachedMeshes != null && def.AttachedMeshes.Length > 0)
                    {
                        var attachedTransforms = new List<Transform>();
                        for (int m = 0; m < def.AttachedMeshes.Length; m++)
                        {
                            Transform mesh;
                            if (!meshObjects.TryGetValue(def.AttachedMeshes[m], out mesh))
                            {
                                missingMeshes.Add(def.Id + " (attached) -> " + def.AttachedMeshes[m]);
                                continue;
                            }
                            attachedTransforms.Add(mesh);
                        }

                        List<Transform> roots = CollectModuleRoots(attachedTransforms, car.transform);
                        for (int m = 0; m < roots.Count; m++)
                        {
                            // мировое положение сохраняется - меш остаётся
                            // ровно там же, где был в модели
                            roots[m].SetParent(node.transform, true);
                            attachedRoots.Add(roots[m]);
                            attachedCount++;
                        }
                    }

                    // 6.3.2 ФАКТИЧЕСКИЙ состав модуля: все меши, что оказались
                    //     в узле после переноса. Призрак строится именно по
                    //     нему, поэтому меш не может "выпасть" из модуля.
                    List<Transform> moduleMeshes = CollectNodeMeshes(node.transform);
                    if (moduleMeshes.Count == 0) moduleMeshes = nodeMeshes;

                    // 6.3.3 "СВОИ" меши модуля - без привязанных.
                    //     По ним считается коллайдер сокета (область наведения).
                    List<Transform> aimMeshes = new List<Transform>();
                    for (int m = 0; m < moduleMeshes.Count; m++)
                    {
                        bool isAttached = false;
                        for (int a = 0; a < attachedRoots.Count; a++)
                        {
                            if (moduleMeshes[m] == attachedRoots[a] ||
                                moduleMeshes[m].transform.IsChildOf(attachedRoots[a]))
                            {
                                isAttached = true;
                                break;
                            }
                        }

                        if (!isAttached) aimMeshes.Add(moduleMeshes[m]);
                    }

                    // 6.4 добавляем LOD-версии тех же мешей (чтобы деталь
                    //     скрывалась/появлялась одинаково на всех уровнях LOD)
                    for (int m = 0; m < moduleMeshes.Count; m++)
                    {
                        List<Transform> lods;
                        if (!lodPairs.TryGetValue(moduleMeshes[m], out lods)) continue;

                        for (int l = 0; l < lods.Count; l++)
                        {
                            Transform lod = lods[l];
                            if (lod == null) continue;
                            if (lod.parent == node.transform) continue;
                            lod.SetParent(node.transform, true);
                            lodMoved++;
                        }
                    }

                    node.SetActive(false); // деталь ещё не установлена

                    // Модуль, который в этой станции УЖЕ стоит (пример -
                    // "Днище кузова" в стенде): для него сокет не создаётся.
                    // Деталь нельзя ни поставить, ни снять, и она не попадает
                    // в список сокетов этапа - поэтому на неё не тратится
                    // ни предмет из инвентаря, ни место в UI.
                    if (IsPreInstalledModule(options, def.Id))
                    {
                        node.SetActive(true);
                        report.AppendLine("Модуль '" + def.Id + "' предустановлен в станции " +
                                          "(сокет не создаётся, деталь всегда на месте)");
                        continue;
                    }

                    // 6.5 сокет
                    GameObject socket = new GameObject("Socket_" + def.Id);
                    socket.transform.SetParent(socketsRoot.transform, false);

                    CarPartSocket part = socket.AddComponent<CarPartSocket>();
                    part.stageIndex = def.Stage;
                    part.requiredItemId = def.ItemId;
                    part.displayName = def.DisplayName;
                    part.socketId = def.Id;
                    part.installedVisual = node;
                    part.ghostMaterial = ghostMaterial;
                    part.isInstalled = false;

                    // 6.6 призрак: копии мешей узла в одном ghostObject
                    GameObject ghost = new GameObject("Ghost_" + def.Id);
                    ghost.transform.SetParent(socket.transform, false);
                    ghost.SetActive(false);

                    Bounds nodeBounds = new Bounds();
                    bool boundsInit = false;

                    // Призрак: копии "своих" мешей модуля.
                    //
                    // ПРИВЯЗАННЫЕ меши (мотор у крыши) в призрак НЕ входят:
                    // до установки крыши мотор и подкапотное пространство
                    // не должны быть видны ВООБЩЕ - ни голограммой, ни чем-либо.
                    // Поэтому призрак остаётся размером с саму крышу.
                    for (int m = 0; m < aimMeshes.Count; m++)
                    {
                        Transform src = aimMeshes[m];
                        MeshFilter srcFilter = src.GetComponent<MeshFilter>();
                        if (srcFilter == null || srcFilter.sharedMesh == null) continue;

                        GameObject ghostChild = new GameObject("G_" + src.name);
                        ghostChild.transform.SetParent(ghost.transform, false);
                        CopyWorldTransform(src, ghostChild.transform);

                        MeshFilter gf = ghostChild.AddComponent<MeshFilter>();
                        gf.sharedMesh = srcFilter.sharedMesh;
                        MeshRenderer gr = ghostChild.AddComponent<MeshRenderer>();
                        gr.sharedMaterial = ghostMaterial;
                        gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }

                    // Габариты коллайдера - ТОЛЬКО по "своим" мешам модуля.
                    // Привязанные меши (мотор у крыши) лежат на другом конце
                    // кузова, и если включить их в габариты, коллайдер сокета
                    // крыши растянулся бы на ~2.7 м и перехватывал наведение
                    // на детали других сокетов текущего этапа.
                    for (int m = 0; m < aimMeshes.Count; m++)
                    {
                        Transform src = aimMeshes[m];
                        MeshFilter srcFilter = src.GetComponent<MeshFilter>();
                        if (srcFilter == null || srcFilter.sharedMesh == null) continue;

                        Bounds b = WorldBounds(src);
                        if (!boundsInit) { nodeBounds = b; boundsInit = true; }
                        else nodeBounds.Encapsulate(b);
                    }

                    part.ghostObject = ghost;

                    // призрак целиком на слое CarGhost (и в редакторе, и в рантайме)
                    if (ghostLayer >= 0) CarAssemblyLayerUtility.SetLayerRecursive(ghost, ghostLayer);

                    // 6.7 коллайдер на CarGhost по габаритам узла.
                    //      РОВНО ОДИН коллайдер на сокет: вокруг автомобиля
                    //      больше не десятки боксов, а столько целей
                    //      наведения, сколько сокетов на текущем этапе.
                    //      Коллайдер - ТРИГГЕР: луч наведения его находит
                    //      (QueryTriggerInteraction.Collide), но он не давит
                    //      на игрока и не мешает камере отъехать назад.
                    GameObject hitbox = new GameObject("Hitbox_" + def.Id);
                    hitbox.transform.SetParent(socket.transform, false);
                    hitbox.layer = ghostLayer >= 0 ? ghostLayer : 0;

                    BoxCollider box = hitbox.AddComponent<BoxCollider>();
                    Vector3 hitScale = hitbox.transform.lossyScale;

                    box.isTrigger = true;

                    if (boundsInit)
                    {
                        // габариты всего узла: ровно один коллайдер на сокет
                        box.center = hitbox.transform.InverseTransformPoint(nodeBounds.center);
                        box.size = new Vector3(
                            nodeBounds.size.x * Mathf.Abs(hitScale.x),
                            nodeBounds.size.y * Mathf.Abs(hitScale.y),
                            nodeBounds.size.z * Mathf.Abs(hitScale.z));
                    }
                    else
                    {
                        box.size = Vector3.one * 0.1f;
                    }

                    part.socketCollider = box;

                    // 6.8 стартовое состояние сокета: в игре активны только
                    //      сокеты ПЕРВОГО этапа. Остальные выключены целиком -
                    //      ни призрака, ни коллайдеров в сцене не видно,
                    //      и они включаются менеджером по мере перехода
                    //      к своему этапу.
                    if (def.Stage != firstStage)
                    {
                        socket.SetActive(false);
                        Collider[] hitColliders = hitbox.GetComponents<Collider>();
                        for (int c = 0; c < hitColliders.Length; c++)
                            if (hitColliders[c] != null) hitColliders[c].enabled = false;
                    }

                    socketCount++;
                }

                // 6.9 колеса: отвязываем визуальные узлы от контроллера машины
                //     на время сборки (см. PrepareWheelController)
                PrepareWheelController(car);

                // 7. чистим пустые служебные объекты модели
                RemoveEmptyLeftovers(car);

                // 8. менеджер и интерфейс станции.
                //    В основном префабе их нет: там менеджер и панели живут
                //    в сцене (см. CarAssemblyScreenPanelBuilder). В стенде
                //    они внутри префаба - чтобы стенд работал в пустой сцене.
                if (options.CreateManager || options.CreateUi)
                {
                    CarAssemblyStationUiBuilder.CreateStationUI(root, options, report);
                }

                report.AppendLine("Сокетов создано: " + socketCount);
                report.AppendLine("Привязанных мешей перенесено в узлы модулей: " + attachedCount);
                if (missingMeshes.Count > 0)
                {
                    report.AppendLine("НЕ НАЙДЕНЫ меши (" + missingMeshes.Count + "):");
                    for (int i = 0; i < missingMeshes.Count; i++) report.AppendLine("  " + missingMeshes[i]);
                }

                // 9. отчёт по узлам
                report.AppendLine("--- УЗЛЫ ---");
                for (int d = 0; d < definitions.Length; d++)
                {
                    SocketDef def = definitions[d];

                    // состав узла - по ФАКТУ, после сборки всех модулей
                    Transform parent = FindChild(car.transform, def.ParentName);
                    if (parent == null) parent = car.transform;

                    Transform node = parent.Find("Part_" + def.Id);
                    var contents = new List<string>();
                    if (node != null)
                    {
                        MeshFilter[] filters = node.GetComponentsInChildren<MeshFilter>(true);
                        for (int f = 0; f < filters.Length; f++)
                            if (filters[f].sharedMesh != null) contents.Add(filters[f].sharedMesh.name);
                    }

                    string found = contents.Count > 0 ? string.Join(", ", contents.ToArray()) : "(нет)";
                    report.AppendLine("stage " + def.Stage + " | " + def.Id + " | " + def.ItemId +
                                      " | " + def.DisplayName + " | мешей: " + contents.Count + " | " + found);
                }

                // 10. меши, которые не вошли ни в один узел
                report.AppendLine("--- НЕ ПРИВЯЗАНЫ ---");
                var partRoots = new HashSet<Transform>();
                foreach (Transform t in car.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Part_")) partRoots.Add(t);

                var unbound = new List<string>();
                foreach (MeshFilter mf in car.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;

                    bool inNode = false;
                    bool inGhost = false;
                    Transform p = mf.transform;
                    while (p != null && p != car.transform)
                    {
                        if (partRoots.Contains(p)) inNode = true;
                        if (p.name.StartsWith("Ghost_")) inGhost = true;
                        p = p.parent;
                    }

                    if (inGhost) continue;
                    if (inNode) continue;
                    if (IsUnderLod(mf.transform, car.transform)) continue;

                    unbound.Add(mf.transform.parent.name + "/" + mf.transform.name +
                                " [mesh " + mf.sharedMesh.name + "]");
                }
                unbound.Sort(StringComparer.Ordinal);
                for (int i = 0; i < unbound.Count; i++) report.AppendLine("  " + unbound[i]);

                report.AppendLine("LOD-пар найдено: " + lodPairs.Count + ", перенесено в узлы: " + lodMoved);
            }
            finally
            {
                // корень префаба освобождает вызывающий:
                // для основного префаба это UnloadPrefabContents,
                // для стенда - DestroyImmediate
            }

            return report.ToString();
        }

        // ------------------------------------------------------------------ общий доступ

        /// <summary>
        /// Список мешей модуля "Днище кузова" (socketId = underbody).
        ///
        /// Единый источник правды: билдер стенда берёт меши ОТСЮДА, поэтому
        /// префаб дна всегда собирается из тех же исходных мешей WRX,
        /// что и модуль дна в основном префабе CarBody_Assembly.
        /// </summary>
        public static string[] GetUnderbodyMeshes()
        {
            SocketDef[] definitions = BuildDefinitions();
            for (int i = 0; i < definitions.Length; i++)
                if (definitions[i].Id == "underbody") return definitions[i].Meshes;

            return new string[0];
        }

        /// <summary>
        /// Идентификатор модуля "Днище кузова".
        ///
        /// Единый источник правды для билдера стенда: он предустанавливает
        /// именно этот модуль (меши берутся из GetUnderbodyMeshes, а id
        /// берётся здесь - чтобы переименование модуля в определениях
        /// не оставило стенд без днища).
        /// </summary>
        public static string GetUnderbodyModuleId()
        {
            SocketDef[] definitions = BuildDefinitions();
            for (int i = 0; i < definitions.Length; i++)
                if (definitions[i].Id == "underbody") return definitions[i].Id;

            return "underbody";
        }

        /// <summary>
        /// Предустановлен ли модуль в этой станции (его сокет не создаётся).
        /// </summary>
        private static bool IsPreInstalledModule(StationBuildOptions options, string moduleId)
        {
            if (options == null || options.PreInstalledModules == null) return false;

            for (int i = 0; i < options.PreInstalledModules.Length; i++)
            {
                if (string.Equals(options.PreInstalledModules[i], moduleId, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Карта "меш -> id модуля" по ВСЕМ определениям сокетов.
        ///
        /// Нужна билдеру стенда: он должен отвязать от дна меши ЧУЖИХ модулей
        /// ровно так же, как это делает основной билдер, иначе при переносе
        /// дна в стенд уедут лишние детали.
        /// </summary>
        public static Dictionary<Transform, string> BuildAllModuleMap(GameObject car)
        {
            return BuildMeshModuleMap(BuildDefinitions(), CollectMeshes(car));
        }

        // ------------------------------------------------------------------ вспомогательные

        /// <summary>
        /// Корни модуля: меши, у которых НИ ОДИН предок не входит в тот же модуль.
        ///
        /// Нужно, чтобы перенести модуль в узел целиком, НЕ разрывая внутреннюю
        /// иерархию. Пример: в модели WRX колесо устроено как
        ///   Wheel_FL_Rim
        ///     ├── Wheel_FL_Bolts
        ///     └── Wheel_FL_Tire
        /// Если перенести все три меша в узел по отдельности, обод перестанет
        /// быть родителем шины и болтов. А именно обод двигает WRXCarController
        /// (WheelCollider.GetWorldPose) - и без родителя колесо рассыпалось бы:
        /// обод уезжал, а шина с болтами оставались на месте.
        ///
        /// С переносом только корня всё поддерево (и внутренние связи) едет
        /// вместе с ним, и модуль остаётся целым.
        /// </summary>
        public static List<Transform> CollectModuleRoots(List<Transform> moduleMeshes, Transform carRoot)
        {
            var roots = new List<Transform>();

            for (int i = 0; i < moduleMeshes.Count; i++)
            {
                Transform t = moduleMeshes[i];
                if (t == null) continue;

                bool parentInModule = false;
                Transform p = t.parent;
                while (p != null && p != carRoot)
                {
                    if (moduleMeshes.Contains(p)) { parentInModule = true; break; }
                    p = p.parent;
                }

                if (!parentInModule) roots.Add(t);
            }

            return roots;
        }

        /// <summary>
        /// Карта "меш -> id модуля". Если меш объявлен в двух модулях -
        /// побеждает первый (и это попадёт в отчёт).
        /// </summary>
        private static Dictionary<Transform, string> BuildMeshModuleMap(SocketDef[] definitions,
            Dictionary<string, Transform> meshObjects)
        {
            var map = new Dictionary<Transform, string>();

            for (int d = 0; d < definitions.Length; d++)
            {
                SocketDef def = definitions[d];

                for (int m = 0; m < def.Meshes.Length; m++)
                {
                    Transform t;
                    if (!meshObjects.TryGetValue(def.Meshes[m], out t)) continue;
                    if (map.ContainsKey(t)) continue;
                    map.Add(t, def.Id);
                }
            }

            return map;
        }

        /// <summary>
        /// Разрывает связи между мешами РАЗНЫХ модулей.
        ///
        /// В модели WRX есть меши, которые лежат внутри другого узла модели,
        /// но относятся к своему крафтовому модулю:
        ///   Door_FL -> Mirror_FL (модуль "Боковое зеркало")
        ///   Hatch -> Taillight_Center_L (модуль "Задний центральный фонарь")
        ///   Bumper_Front -> FogLights_L (модуль "Противотуманка")
        ///
        /// Такие меши поднимаются на уровень своего "дедового" узла (мировое
        /// положение сохраняется), чтобы при переносе модуля они не уехали
        /// вместе с чужим узлом. Связи внутри одного модуля не трогаются.
        ///
        /// Возвращает количество отвязанных мешей.
        /// </summary>
        public static int DetachForeignMeshes(Transform carRoot, Dictionary<Transform, string> meshModule)
        {
            int detached = 0;

            foreach (var kv in meshModule)
            {
                Transform t = kv.Key;
                if (t == null) continue;

                // ближайший объявленный предок
                Transform p = t.parent;
                Transform declaredAncestor = null;
                while (p != null && p != carRoot)
                {
                    if (meshModule.ContainsKey(p)) { declaredAncestor = p; break; }
                    p = p.parent;
                }

                if (declaredAncestor == null) continue;

                // тот же модуль - связь сохраняем (обод колеса + шина)
                string ancestorModule;
                if (meshModule.TryGetValue(declaredAncestor, out ancestorModule) && ancestorModule == kv.Value)
                    continue;

                // чужой модуль - отвязываем, сохраняя мировое положение
                t.SetParent(declaredAncestor.parent, true);
                detached++;
            }

            return detached;
        }

        /// <summary>
        /// Все меши узла (включая вложенные) - фактический состав модуля.
        /// По этому списку строятся призрак и габариты коллайдера сокета,
        /// поэтому "выпасть" из модуля мешу невозможно.
        /// </summary>
        private static List<Transform> CollectNodeMeshes(Transform node)
        {
            var list = new List<Transform>();

            MeshFilter[] filters = node.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i].sharedMesh == null) continue;
                list.Add(filters[i].transform);
            }

            return list;
        }

        /// <summary>
        /// Готовим машину к езде.
        ///
        /// ПРОБЛЕМА (найдена в Play Mode): WRXCarController каждый кадр двигает
        /// визуальный узел колеса (обод) в позу, которую вернул
        /// WheelCollider.GetWorldPose. У ВЫКЛЮЧЕННОГО WheelCollider эта поза
        /// равна (0,0,0) - начало координат. То есть обод уезжал из арки
        /// (в начало мира), и игрок видел только шину с болтами.
        ///
        /// РЕШЕНИЕ: на время сборки коллайдеры колёс выключены (машина
        /// статична), и контроллеру нельзя двигать меши. Ссылки на визуальные
        /// узлы сохраняем в CarWheelVisuals и возвращаем контроллеру в момент
        /// завершения сборки - это делает CarAssemblyManager.
        ///
        /// Сам класс WRXCarController не меняется.
        /// </summary>
        private static void PrepareWheelController(GameObject car)
        {
            WRXCarController controller = car.GetComponent<WRXCarController>();
            if (controller == null) return;

            CarWheelVisuals visuals = car.GetComponent<CarWheelVisuals>();
            if (visuals == null) visuals = car.AddComponent<CarWheelVisuals>();

            visuals.frontWheels = controller.frontWheels;
            visuals.rearWheels = controller.rearWheels;
            visuals.frontMeshes = controller.frontMeshes;
            visuals.rearMeshes = controller.rearMeshes;

            // пока коллайдеры колёс выключены - контроллер не должен двигать меши
            controller.frontMeshes = new Transform[0];
            controller.rearMeshes = new Transform[0];
        }

        /// <summary>
        /// Все меши модели: имя меша -> объект.
        /// Из LOD-корней (WRX_LOD1/WRX_LOD2) берутся только те, у которых
        /// нет пары в основной модели.
        /// </summary>
        public static Dictionary<string, Transform> CollectMeshes(GameObject car)
        {
            var result = new Dictionary<string, Transform>();
            var lod = new HashSet<Transform>();

            MeshFilter[] filters = car.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf.sharedMesh == null) continue;

                string name = mf.sharedMesh.name;
                Transform tr = mf.transform;

                bool inLod = IsUnderLod(tr, car.transform);
                if (inLod)
                {
                    lod.Add(tr);
                    continue;
                }

                if (!result.ContainsKey(name)) result.Add(name, tr);
            }

            // LOD-меши, у которых нет одноимённого меша в основной модели
            foreach (Transform tr in lod)
            {
                MeshFilter mf = tr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                string name = mf.sharedMesh.name;
                if (!result.ContainsKey(name)) result.Add(name, tr);
            }

            return result;
        }

        private static bool IsUnderLod(Transform tr, Transform carRoot)
        {
            Transform cur = tr;
            while (cur != null && cur != carRoot)
            {
                if (cur.name == "WRX_LOD1" || cur.name == "WRX_LOD2") return true;
                cur = cur.parent;
            }
            return false;
        }

        /// <summary>
        /// Сопоставляет LOD-меши с их оригиналами: по базовому имени
        /// (без .001/.002) и по ближайшему центру габаритов.
        ///
        /// Возвращает: оригинал (LOD0) -> список его LOD-копий.
        /// </summary>
        public static Dictionary<Transform, List<Transform>> MatchLodLevels(GameObject car)
        {
            var result = new Dictionary<Transform, List<Transform>>();

            // оригиналы - все меши вне корней LOD
            var originals = new List<MeshFilter>();
            MeshFilter[] all = car.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].sharedMesh == null) continue;
                if (IsUnderLod(all[i].transform, car.transform)) continue;
                originals.Add(all[i]);
            }

            for (int i = 0; i < all.Length; i++)
            {
                MeshFilter mf = all[i];
                if (mf.sharedMesh == null) continue;
                if (!IsUnderLod(mf.transform, car.transform)) continue;

                string baseName = StripNumericSuffix(mf.sharedMesh.name);
                Vector3 center = WorldBounds(mf.transform).center;

                Transform best = null;
                float bestDist = float.MaxValue;
                for (int o = 0; o < originals.Count; o++)
                {
                    if (StripNumericSuffix(originals[o].sharedMesh.name) != baseName) continue;

                    float d = (WorldBounds(originals[o].transform).center - center).magnitude;
                    if (d < bestDist) { bestDist = d; best = originals[o].transform; }
                }

                if (best == null || bestDist >= 0.6f) continue;

                List<Transform> list;
                if (!result.TryGetValue(best, out list))
                {
                    list = new List<Transform>();
                    result.Add(best, list);
                }
                list.Add(mf.transform);
            }

            return result;
        }

        private static string StripNumericSuffix(string name)
        {
            int dot = name.LastIndexOf('.');
            while (dot > 0 && dot + 1 < name.Length && char.IsDigit(name[dot + 1]))
            {
                name = name.Substring(0, dot);
                dot = name.LastIndexOf('.');
            }
            return name;
        }

        private static Transform FindChild(Transform root, string name)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                if (root.GetChild(i).name == name) return root.GetChild(i);
            }
            return null;
        }

        private static Bounds WorldBounds(Transform tr)
        {
            MeshFilter mf = tr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return new Bounds(tr.position, Vector3.zero);

            Bounds b = mf.sharedMesh.bounds;
            Vector3 scale = tr.lossyScale;
            Vector3 size = new Vector3(
                b.size.x * Mathf.Abs(scale.x),
                b.size.y * Mathf.Abs(scale.y),
                b.size.z * Mathf.Abs(scale.z));
            return new Bounds(tr.TransformPoint(b.center), size);
        }

        /// <summary>
        /// Копирует мировое положение источника в объект-призрак.
        /// Считается через матрицы, поэтому работает и в сцене,
        /// и в содержимом префаба (там "position" и матрицы считаются
        /// в разных системах отсчёта).
        ///
        /// ВАЖНО: масштаб берётся как ДЛИНА СТОЛБЦОВ матрицы, а не как
        /// сами элементы m00/m11/m22. Меши модели повёрнуты (колёса, стойки
        /// и т.д.), и при повороте элементы диагонали равны нулю - призрак
        /// получался "сплющенным" (нулевая высота) и был почти не виден.
        /// </summary>
        private static void CopyWorldTransform(Transform src, Transform dst)
        {
            Matrix4x4 local = dst.parent.worldToLocalMatrix * src.localToWorldMatrix;

            dst.localPosition = local.GetColumn(3);
            dst.localRotation = local.rotation;
            dst.localScale = new Vector3(
                new Vector3(local.m00, local.m01, local.m02).magnitude,
                new Vector3(local.m10, local.m11, local.m12).magnitude,
                new Vector3(local.m20, local.m21, local.m22).magnitude);
        }

        /// <summary>
        /// Удаляет пустые объекты модели (родители, из которых забрали все меши).
        /// </summary>
        private static void RemoveEmptyLeftovers(GameObject car)
        {
            bool changed = true;
            int guard = 0;
            while (changed && guard < 20)
            {
                changed = false;
                guard++;

                Transform[] all = car.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform tr = all[i];
                    if (tr == car.transform) continue;
                    if (tr.parent == null) continue;
                    if (tr.childCount > 0) continue;
                    if (tr.GetComponent<MeshFilter>() != null) continue;
                    if (tr.GetComponent<Renderer>() != null) continue;

                    // служебные объекты: точки крепления колёс, сиденье,
                    // коллайдер кузова и объекты системы сборки - не трогаем
                    if (tr.name.StartsWith("Wheel_") || tr.name == "DriverSeat" || tr.name == "BodyCollider") continue;
                    if (tr.name.StartsWith("Socket_") || tr.name.StartsWith("Ghost_") ||
                        tr.name.StartsWith("Hitbox_") || tr.name.StartsWith("Part_") ||
                        tr.name == "Sockets" || tr.name.StartsWith("G_")) continue;
                    if (tr.GetComponent<Collider>() != null) continue;

                    UnityEngine.Object.DestroyImmediate(tr.gameObject);
                    changed = true;
                }
            }
        }

        /// <summary>
        /// Материал призрака: полупрозрачный, общий для всех сокетов.
        /// </summary>
        private static Material GetOrCreateGhostMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(GhostMaterialPath);
            if (mat != null) return mat;

            bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;

            Shader shader = null;
            if (urp)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) return null;

            mat = new Material(shader);
            mat.name = "CarAssembly_Ghost";

            Color c = new Color(0.25f, 0.60f, 0.95f, 0.35f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);

            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 3f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            AssetDatabase.CreateAsset(mat, GhostMaterialPath);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
