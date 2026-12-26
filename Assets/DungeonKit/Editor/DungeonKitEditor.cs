#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using DungeonKit;

namespace DungeonKit.EditorTools
{
    /// <summary>
    /// Настройка проекта Dungeon Kit в Unity 2022.3 (Built-in):
    /// создание материалов, префабов с коллайдерами, каталога и валидация.
    /// </summary>
    public static class DungeonKitEditor
    {
        private const string Root = "Assets/DungeonKit";
        private const string ModelsDir = Root + "/Models";
        private const string TexturesDir = Root + "/Textures";
        private const string MaterialsDir = Root + "/Materials";
        private const string PrefabsDir = Root + "/Prefabs";
        private const string DataDir = Root + "/Data";
        private const string ScenesDir = Root + "/Scenes";
        private const string CatalogPath = DataDir + "/DungeonKitCatalog.asset";
        private const string LootDir = "Assets/Resources/Dungeon";
        private const string ChestLootTablePath = LootDir + "/ChestLootTable.asset";

        /// <summary>Отключает модальные диалоги (для автоматического запуска из скриптов/MCP).</summary>
        public static bool SuppressDialogs = false;

        private static readonly Regex NameRegex = new Regex(
            @"^DUN_(Floor|Column|Wall_Straight|Wall_Door|Wall_Window|Wall_Half|Ceiling|Stairs|Door_Leaf|Wall_Bars|Chest_Base|Chest_Lid|Chest|Torch_Flame|Torch|Prop_Barrel|Prop_Crate|Prop_Table|Prop_Chair|Prop_Bone|Prop_Skull)_V(\d+)$",
            RegexOptions.Compiled);

        // ------------------------------------------------------------------
        // Меню
        // ------------------------------------------------------------------
        [MenuItem("DungeonKit/1. Setup Project (Models, Prefabs, Catalog)")]
        public static void SetupProject()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder(DataDir);
            EnsureChestLootTable();
            AssetDatabase.Refresh();

            Dictionary<string, Material> materials = CreateMaterials();

            string[] fbxFiles = Directory.Exists(ModelsDir)
                ? Directory.GetFiles(ModelsDir, "*.fbx")
                : new string[0];
            Array.Sort(fbxFiles, StringComparer.OrdinalIgnoreCase);

            int prefabsCreated = 0;
            for (int i = 0; i < fbxFiles.Length; i++)
            {
                string fileName = Path.GetFileName(fbxFiles[i]);
                string assetPath = ModelsDir + "/" + fileName;
                string baseName = Path.GetFileNameWithoutExtension(fileName);
                Match nameMatch = NameRegex.Match(baseName);
                if (!nameMatch.Success)
                {
                    Debug.LogWarning("[DungeonKit] Пропущен файл с неверным именем: " + fileName);
                    continue;
                }
                string key = nameMatch.Groups[1].Value;

                var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (importer != null)
                {
                    importer.globalScale = 1f;
                    importer.useFileScale = true;
                    importer.importAnimation = false;
                    importer.animationType = ModelImporterAnimationType.None;
                    importer.SaveAndReimport();
                }

                // Части составных префабов (сундук, пламя факела) не делаем отдельными prefab-ассетами.
                if (key == "Chest_Base" || key == "Chest_Lid" || key == "Torch_Flame")
                    continue;

                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (model == null)
                {
                    Debug.LogWarning("[DungeonKit] Не удалось загрузить модель: " + assetPath);
                    continue;
                }

                var instance = PrefabUtility.InstantiatePrefab(model) as GameObject;
                if (instance == null)
                {
                    Debug.LogWarning("[DungeonKit] Не удалось создать экземпляр: " + baseName);
                    continue;
                }

                instance.name = baseName;
                instance.transform.position = Vector3.zero;
                instance.transform.rotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;

                Collider[] oldColliders = instance.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < oldColliders.Length; c++)
                    UnityEngine.Object.DestroyImmediate(oldColliders[c]);

                AssignMaterials(instance, materials);
                AddColliders(instance, baseName);

                if (baseName.StartsWith("DUN_Door_Leaf_"))
                {
                    var door = instance.AddComponent<Apocrife.Interaction.DungeonDoor>();
                    door.interactKey = KeyCode.E;
                    door.actionLabel = "открыть дверь";
                    door.maxDistance = 3.5f;
                    door.openAngle = 95f;
                    door.openDuration = 0.45f;
                    door.isOpen = false;
                    door.blockDuringAnimation = true;
                }

                string prefabPath = PrefabsDir + "/" + baseName + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                UnityEngine.Object.DestroyImmediate(instance);
                prefabsCreated++;
            }

            if (BuildChestPrefab(materials)) prefabsCreated++;
            if (BuildTorchPrefab(materials)) prefabsCreated++;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            BuildCatalog();
            bool valid = ValidateKitInternal(false);
            Debug.Log(string.Format("[DungeonKit] Setup завершён: материалов {0}, префабов {1}, каталог {2}, валидация: {3}",
                materials.Count, prefabsCreated, CatalogPath, valid ? "OK" : "есть замечания"));
            if (!SuppressDialogs) EditorUtility.DisplayDialog("DungeonKit",
                string.Format("Setup завершён.\nПрефабов: {0}\nВалидация: {1}", prefabsCreated, valid ? "OK" : "см. Console"),
                "OK");
        }

        [MenuItem("DungeonKit/4. Ensure Chest Loot Table")]
        public static void EnsureChestLootTable()
        {
            EnsureFolder(LootDir);
            var table = AssetDatabase.LoadAssetAtPath<Apocrife.Interaction.ChestLootTable>(ChestLootTablePath);
            if (table != null) return;

            table = ScriptableObject.CreateInstance<Apocrife.Interaction.ChestLootTable>();
            table.ResetToDefaults();
            AssetDatabase.CreateAsset(table, ChestLootTablePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[DungeonKit] Создана таблица дропа сундуков: " + ChestLootTablePath);
        }

        [MenuItem("DungeonKit/6. Build Puzzle Prefabs")]
        public static void BuildPuzzlePrefabs()
        {
            EnsureFolder("Assets/Resources");
            EnsureFolder("Assets/Resources/Dungeon");

            Material stone = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_Stone.mat");
            Material metal = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_Metal.mat");
            Material flameMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_Flame.mat");
            Material wood = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_WoodDark.mat");
            if (stone == null || metal == null || flameMat == null)
            {
                Debug.LogError("[DungeonKit] Не найдены материалы M_Stone/M_Metal/M_Flame. Выполните Setup Project.");
                return;
            }

            BuildFinalAltarPrefab(stone, metal, flameMat);
            BuildPuzzleSealPrefab(stone, metal, flameMat);
            BuildPuzzleLeverPrefab(stone, metal);
            BuildPuzzleCluePrefab(wood != null ? wood : stone);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[DungeonKit] Префабы головоломок и алтаря сохранены в Assets/Resources/Dungeon");
        }

        private static GameObject CreatePuzzlePrimitive(string name, Transform parent, PrimitiveType type,
            Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && mat != null) rend.sharedMaterial = mat;
            return go;
        }

        private static TMPro.TextMeshPro CreatePuzzleWorldText(string name, Transform parent, string text,
            Vector3 localPos, float size, Vector2 sizeDelta)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TMPro.TextMeshPro));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            TMPro.TextMeshPro tmp = go.GetComponent<TMPro.TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.enableWordWrapping = true;
            if (TMPro.TMP_Settings.defaultFontAsset != null) tmp.font = TMPro.TMP_Settings.defaultFontAsset;
            tmp.rectTransform.sizeDelta = sizeDelta;
            return tmp;
        }

        private static Light CreatePuzzleLight(Transform parent, Vector3 localPos, float range, float intensity)
        {
            GameObject go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.intensity = intensity;
            l.color = new Color(1f, 0.62f, 0.25f, 1f);
            l.shadows = LightShadows.None;
            return l;
        }

        private static void BuildFinalAltarPrefab(Material stone, Material metal, Material flameMat)
        {
            GameObject root = new GameObject("FinalAltar");
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.75f, 0f);
            col.size = new Vector3(1.3f, 1.5f, 1.3f);
            var altar = root.AddComponent<Apocrife.Interaction.DungeonFinalAltar>();
            altar.actionLabel = "завершить забег";
            altar.interactKey = KeyCode.E;
            altar.maxDistance = 4f;
            altar.focusOffset = new Vector3(0f, 1.1f, 0f);

            CreatePuzzlePrimitive("Base", root.transform, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(1.0f, 0.9f, 1.0f), stone);
            CreatePuzzlePrimitive("Top", root.transform, PrimitiveType.Cube, new Vector3(0f, 0.96f, 0f), new Vector3(1.2f, 0.12f, 1.2f), metal);
            CreatePuzzlePrimitive("Orb", root.transform, PrimitiveType.Sphere, new Vector3(0f, 1.25f, 0f), new Vector3(0.35f, 0.35f, 0.35f), flameMat);
            Light light = CreatePuzzleLight(root.transform, new Vector3(0f, 1.3f, 0f), 5f, 1.5f);
            altar.altarLight = light;

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/Dungeon/FinalAltar.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void BuildPuzzleSealPrefab(Material stone, Material metal, Material flameMat)
        {
            GameObject root = new GameObject("PuzzleSeal");
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.6f, 0f);
            col.size = new Vector3(0.7f, 1.2f, 0.7f);
            var seal = root.AddComponent<Apocrife.Interaction.DungeonPuzzleSeal>();
            seal.actionLabel = "зажечь печать";
            seal.interactKey = KeyCode.E;
            seal.maxDistance = 3.5f;
            seal.focusOffset = new Vector3(0f, 1.0f, 0f);

            CreatePuzzlePrimitive("Base", root.transform, PrimitiveType.Cube, new Vector3(0f, 0.4f, 0f), new Vector3(0.5f, 0.8f, 0.5f), stone);
            CreatePuzzlePrimitive("Bowl", root.transform, PrimitiveType.Cube, new Vector3(0f, 0.86f, 0f), new Vector3(0.4f, 0.12f, 0.4f), metal);
            GameObject flame = CreatePuzzlePrimitive("Flame", root.transform, PrimitiveType.Sphere, new Vector3(0f, 1.05f, 0f), new Vector3(0.22f, 0.22f, 0.22f), flameMat);
            Light light = CreatePuzzleLight(root.transform, new Vector3(0f, 1.1f, 0f), 4f, 1.8f);
            flame.SetActive(false);
            light.enabled = false;
            seal.flame = flame;
            seal.sealLight = light;

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/Dungeon/PuzzleSeal.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void BuildPuzzleLeverPrefab(Material stone, Material metal)
        {
            GameObject root = new GameObject("PuzzleLever");
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.55f, 0f);
            col.size = new Vector3(0.55f, 1.1f, 0.55f);
            var lever = root.AddComponent<Apocrife.Interaction.DungeonPuzzleLever>();
            lever.actionLabel = "нажать рычаг";
            lever.interactKey = KeyCode.E;
            lever.maxDistance = 3.2f;
            lever.focusOffset = new Vector3(0f, 1.0f, 0f);

            CreatePuzzlePrimitive("Base", root.transform, PrimitiveType.Cube, new Vector3(0f, 0.375f, 0f), new Vector3(0.45f, 0.75f, 0.45f), stone);
            GameObject pivot = new GameObject("HandlePivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            CreatePuzzlePrimitive("Handle", pivot.transform, PrimitiveType.Cube, new Vector3(0f, 0.25f, 0f), new Vector3(0.12f, 0.5f, 0.12f), metal);
            lever.handle = pivot.transform;
            lever.restAngle = -25f;
            lever.pressedAngle = 25f;
            CreatePuzzleWorldText("Label", root.transform, "1", new Vector3(0f, 1.4f, 0f), 4f, new Vector2(1.2f, 0.6f));

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/Dungeon/PuzzleLever.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void BuildPuzzleCluePrefab(Material boardMat)
        {
            GameObject root = new GameObject("PuzzleClue");
            var clue = root.AddComponent<Apocrife.Interaction.DungeonPuzzleClue>();
            CreatePuzzlePrimitive("Board", root.transform, PrimitiveType.Cube, new Vector3(0f, 1.2f, 0f), new Vector3(1.5f, 0.85f, 0.1f), boardMat);
            TMPro.TextMeshPro text = CreatePuzzleWorldText("Text", root.transform, "ПОРЯДОК: 1 · 2 · 3",
                new Vector3(0f, 1.2f, -0.06f), 3.2f, new Vector2(1.45f, 0.75f));
            clue.text = text;

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/Dungeon/PuzzleClue.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        [MenuItem("DungeonKit/2. Validate Kit")]
        public static void ValidateKitMenu()
        {
            ValidateKitInternal(true);
        }

        [MenuItem("DungeonKit/3. Create Test Scene")]
        public static void CreateTestScene()
        {
            EnsureFolder(ScenesDir);

            var catalog = AssetDatabase.LoadAssetAtPath<DungeonKitCatalog>(CatalogPath);
            if (catalog == null)
            {
                Debug.LogError("[DungeonKit] Каталог не найден. Сначала выполните DungeonKit -> 1. Setup Project.");
                if (!SuppressDialogs) EditorUtility.DisplayDialog("DungeonKit", "Сначала выполните Setup Project.", "OK");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.06f, 0.08f);
            camGo.transform.position = new Vector3(16f, 20f, -8f);
            camGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

            var genGo = new GameObject("DungeonGenerator");
            var gen = genGo.AddComponent<DungeonGenerator>();
            gen.catalog = catalog;
            gen.Build();

            EditorSceneManager.MarkSceneDirty(scene);
            string scenePath = ScenesDir + "/DungeonTest.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log("[DungeonKit] Тестовая сцена сохранена: " + scenePath);
            if (!SuppressDialogs) EditorUtility.DisplayDialog("DungeonKit", "Тестовая сцена создана:\n" + scenePath, "OK");
        }

        [MenuItem("DungeonKit/5. Build Dungeon Start Room")]
        public static void BuildDungeonStartRoom()
        {
            const string scenePath = "Assets/Scenes/Dungeon.unity";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != scenePath)
            {
                if (!File.Exists(scenePath))
                {
                    Debug.LogError("[DungeonKit] Сцена не найдена: " + scenePath);
                    return;
                }
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            }

            var catalog = AssetDatabase.LoadAssetAtPath<DungeonKitCatalog>(CatalogPath);
            GameObject floorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/DUN_Floor_V01.prefab");
            GameObject wallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/DUN_Wall_Straight_V01.prefab");
            GameObject wallDoorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/DUN_Wall_Door_V01.prefab");
            GameObject doorLeafPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/DUN_Door_Leaf_V01.prefab");
            GameObject ceilingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/DUN_Ceiling_V01.prefab");
            GameObject torchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/DUN_Torch_V01.prefab");
            GameObject barsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/DUN_Wall_Bars_V02.prefab");

            if (catalog == null || floorPrefab == null || wallPrefab == null || wallDoorPrefab == null ||
                doorLeafPrefab == null || ceilingPrefab == null || torchPrefab == null || barsPrefab == null)
            {
                Debug.LogError("[DungeonKit] Не найдены каталог или префабы для стартовой комнаты. Выполните Setup Project.");
                return;
            }

            GameObject[] oldRoots = scene.GetRootGameObjects();
            for (int i = oldRoots.Length - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(oldRoots[i]);

            var eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
            eventSystemGo.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();

            const float cellSize = 2f;
            const float wallHeight = 3f;
            const int cells = 3;
            float half = cells * cellSize * 0.5f;

            var startRoom = new GameObject("StartRoom");
            var floorRoot = CreateChild(startRoom.transform, "Floor");
            var wallsRoot = CreateChild(startRoom.transform, "Walls");
            var ceilingRoot = CreateChild(startRoom.transform, "Ceiling");
            var torchesRoot = CreateChild(startRoom.transform, "Torches");

            for (int ix = -1; ix <= 1; ix++)
            {
                for (int iz = -1; iz <= 1; iz++)
                {
                    Vector3 p = new Vector3(ix * cellSize, 0f, iz * cellSize);
                    PlaceDungeonPrefab(floorPrefab, floorRoot, "Floor_" + ix + "_" + iz, p, Quaternion.identity);
                    PlaceDungeonPrefab(ceilingPrefab, ceilingRoot, "Ceiling_" + ix + "_" + iz,
                        p + new Vector3(0f, wallHeight, 0f), Quaternion.identity);
                }
            }

            for (int ix = -1; ix <= 1; ix++)
            {
                Vector3 pn = new Vector3(ix * cellSize, 0f, half);
                if (ix == 0)
                    PlaceDungeonPrefab(wallDoorPrefab, wallsRoot, "WallDoor_North", pn, Quaternion.identity);
                else
                    PlaceDungeonPrefab(wallPrefab, wallsRoot, "Wall_North_" + ix, pn, Quaternion.identity);

                if (ix == 0)
                {
                    GameObject exitBars = PlaceDungeonPrefab(barsPrefab, wallsRoot, "ExitBars",
                        new Vector3(0f, 0f, -half), Quaternion.identity);
                    if (exitBars != null)
                    {
                        var exit = exitBars.GetComponent<Apocrife.Interaction.DungeonReturnExit>();
                        if (exit == null) exit = exitBars.AddComponent<Apocrife.Interaction.DungeonReturnExit>();
                        exit.focusOffset = new Vector3(0f, 1.2f, 0f);
                        exit.maxDistance = 3.2f;
                        exit.interactKey = KeyCode.E;
                        exit.actionLabel = "вернуться в обычный мир";
                    }
                }
                else
                {
                    PlaceDungeonPrefab(wallPrefab, wallsRoot, "Wall_South_" + ix,
                        new Vector3(ix * cellSize, 0f, -half), Quaternion.identity);
                }
            }

            for (int iz = -1; iz <= 1; iz++)
            {
                PlaceDungeonPrefab(wallPrefab, wallsRoot, "Wall_West_" + iz,
                    new Vector3(-half, 0f, iz * cellSize), Quaternion.Euler(0f, 90f, 0f));
                PlaceDungeonPrefab(wallPrefab, wallsRoot, "Wall_East_" + iz,
                    new Vector3(half, 0f, iz * cellSize), Quaternion.Euler(0f, 90f, 0f));
            }

            GameObject doorLeaf = PlaceDungeonPrefab(doorLeafPrefab, wallsRoot, "DoorLeaf",
                new Vector3(0.5f, 0f, half), Quaternion.identity);
            if (doorLeaf != null)
            {
                var door = doorLeaf.GetComponent<Apocrife.Interaction.DungeonDoor>();
                if (door != null)
                {
                    door.interactKey = KeyCode.E;
                    door.actionLabel = "открыть дверь";
                    door.maxDistance = 3.5f;
                    door.openAngle = 95f;
                    door.openDuration = 0.45f;
                    door.isOpen = false;
                    door.blockDuringAnimation = true;
                }
            }

            float torchY = wallHeight - 0.95f;
            float torchZ = half - 0.16f;
            PlaceDungeonPrefab(torchPrefab, torchesRoot, "Torch_Left",
                new Vector3(-cellSize, torchY, torchZ), Quaternion.Euler(0f, 180f, 0f));
            PlaceDungeonPrefab(torchPrefab, torchesRoot, "Torch_Right",
                new Vector3(cellSize, torchY, torchZ), Quaternion.Euler(0f, 180f, 0f));

            var spawnerGo = new GameObject("CharacterSpawner");
            spawnerGo.transform.position = Vector3.zero;
            spawnerGo.transform.rotation = Quaternion.identity;
            spawnerGo.AddComponent<CharacterSpawner>();

            var genGo = new GameObject("DungeonGenerator");
            var gen = genGo.AddComponent<DungeonGenerator>();
            gen.catalog = catalog;
            gen.useRandomSeed = true;
            gen.width = 16;
            gen.height = 16;
            gen.cellSize = cellSize;
            gen.wallHeight = wallHeight;
            gen.buildOnStart = true;
            gen.connectStartRoom = true;
            gen.entranceX = gen.width / 2;
            gen.generatePuzzlesAndFinalRoom = true;
            float rootX = -(gen.entranceX + 0.5f) * gen.cellSize;
            genGo.transform.position = new Vector3(rootX, 0f, half);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log("[DungeonKit] Стартовая комната 6x6 м и генератор данжа собраны в " + scenePath);
        }

        private static Transform CreateChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject PlaceDungeonPrefab(GameObject prefab, Transform parent, string name,
            Vector3 localPosition, Quaternion localRotation)
        {
            GameObject go = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (go == null) return null;
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = Vector3.one;
            return go;
        }

        // ------------------------------------------------------------------
        // Папки и материалы
        // ------------------------------------------------------------------
        private static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string name = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static Dictionary<string, Material> CreateMaterials()
        {
            var result = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            result["M_Stone"] = MakeStandard("M_Stone", new Color(0.42f, 0.40f, 0.37f, 1f), "T_StoneBrick.png", 0f, 0.12f, false);
            result["M_StoneDark"] = MakeStandard("M_StoneDark", new Color(0.15f, 0.14f, 0.14f, 1f), null, 0f, 0.08f, false);
            result["M_Floor"] = MakeStandard("M_Floor", new Color(0.38f, 0.37f, 0.35f, 1f), "T_FloorFlagstone.png", 0f, 0.10f, false);
            result["M_Trim"] = MakeStandard("M_Trim", new Color(0.52f, 0.50f, 0.45f, 1f), null, 0f, 0.20f, false);
            result["M_Moss"] = MakeStandard("M_Moss", new Color(0.20f, 0.31f, 0.14f, 1f), null, 0f, 0.05f, false);
            result["M_Wood"] = MakeStandard("M_Wood", new Color(0.34f, 0.21f, 0.11f, 1f), "T_WoodPlanks.png", 0f, 0.25f, false);
            result["M_Metal"] = MakeStandard("M_Metal", new Color(0.12f, 0.12f, 0.13f, 1f), null, 0.85f, 0.55f, false);
            result["M_Glass"] = MakeStandard("M_Glass", new Color(0.55f, 0.75f, 0.85f, 0.35f), null, 0f, 0.90f, true);
            result["M_WoodDark"] = MakeStandard("M_WoodDark", new Color(0.20f, 0.12f, 0.06f, 1f), null, 0f, 0.82f, false);
            result["M_Bone"] = MakeStandard("M_Bone", new Color(0.82f, 0.78f, 0.66f, 1f), null, 0f, 0.70f, false);
            Material flameMat = MakeStandard("M_Flame", new Color(1.0f, 0.55f, 0.12f, 1f), null, 0f, 0.40f, false);
            flameMat.EnableKeyword("_EMISSION");
            flameMat.SetColor("_EmissionColor", new Color(1.0f, 0.5f, 0.1f, 1f) * 2.5f);
            flameMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(flameMat);
            result["M_Flame"] = flameMat;
            return result;
        }

        private static Material MakeStandard(string name, Color color, string texName,
            float metallic, float smoothness, bool transparent)
        {
            string path = MaterialsDir + "/" + name + ".mat";
            Shader shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Diffuse");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.name = name;
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_Color", color);
            mat.SetFloat("_Glossiness", smoothness);
            mat.SetFloat("_Metallic", metallic);

            if (!string.IsNullOrEmpty(texName))
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/" + texName);
                if (tex != null)
                {
                    mat.SetTexture("_MainTex", tex);
                    mat.mainTextureScale = Vector2.one;
                }
                else
                {
                    Debug.LogWarning("[DungeonKit] Не найдена текстура: " + TexturesDir + "/" + texName);
                }
            }

            if (transparent)
            {
                mat.SetFloat("_Mode", 3f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else
            {
                mat.SetFloat("_Mode", 0f);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetInt("_ZWrite", 1);
                mat.DisableKeyword("_ALPHABLEND_ON");
                mat.renderQueue = -1;
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void AssignMaterials(GameObject root, Dictionary<string, Material> lookup)
        {
            Material fallback = lookup["M_Stone"];
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                Material[] src = rend.sharedMaterials;
                if (src == null || src.Length == 0) continue;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string key = CleanMaterialName(src[i] != null ? src[i].name : "");
                    Material m;
                    if (!lookup.TryGetValue(key, out m)) m = fallback;
                    dst[i] = m;
                }
                rend.sharedMaterials = dst;
            }
        }

        private static string CleanMaterialName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            int slash = n.LastIndexOf('/');
            if (slash >= 0) n = n.Substring(slash + 1);
            int paren = n.IndexOf(" (");
            if (paren >= 0) n = n.Substring(0, paren);
            n = Regex.Replace(n, @"\.\d+$", "");
            return n.Trim();
        }

        // ------------------------------------------------------------------
        // Коллайдеры
        // ------------------------------------------------------------------
        private static void AddBox(GameObject go, Vector3 center, Vector3 size)
        {
            var bc = go.AddComponent<BoxCollider>();
            bc.center = center;
            bc.size = size;
        }

        private static void AddMeshBoundsBox(GameObject go)
        {
            var mf = go.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                AddBox(go, b.center, b.size);
            }
        }

        private static void AddColliders(GameObject go, string baseName)
        {
            Match m = NameRegex.Match(baseName);
            if (!m.Success) return;
            string cat = m.Groups[1].Value;

            switch (cat)
            {
                case "Wall_Bars":
                    // V03: прутья на правой половине (Unity X 0..1), левая половина — свободный проход 1.0 м.
                    if (baseName.EndsWith("_V03"))
                        AddBox(go, new Vector3(0.5f, 1.5f, 0f), new Vector3(1.0f, 3.0f, 0.30f));
                    else
                        AddMeshBoundsBox(go);
                    break;

                case "Wall_Door":
                    // Обвод проёма 1.0 x 2.1: левая часть, правая часть, перемычка.
                    AddBox(go, new Vector3(-0.75f, 1.5f, 0f), new Vector3(0.5f, 3.0f, 0.38f));
                    AddBox(go, new Vector3(0.75f, 1.5f, 0f), new Vector3(0.5f, 3.0f, 0.38f));
                    AddBox(go, new Vector3(0f, 2.55f, 0f), new Vector3(1.0f, 0.9f, 0.38f));
                    break;

                case "Wall_Window":
                    // Проём 1.0 x 1.0 (z 1.0..2.0): низ, верх, боковины.
                    AddBox(go, new Vector3(0f, 0.5f, 0f), new Vector3(2.0f, 1.0f, 0.46f));
                    AddBox(go, new Vector3(0f, 2.5f, 0f), new Vector3(2.0f, 1.0f, 0.38f));
                    AddBox(go, new Vector3(-0.75f, 1.5f, 0f), new Vector3(0.5f, 1.0f, 0.38f));
                    AddBox(go, new Vector3(0.75f, 1.5f, 0f), new Vector3(0.5f, 1.0f, 0.38f));
                    break;

                case "Stairs":
                {
                    var mf = go.GetComponentInChildren<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        var mc = go.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        mc.convex = false;
                    }
                    break;
                }

                default:
                    AddMeshBoundsBox(go);
                    break;
            }
        }

        // ------------------------------------------------------------------
        // Составные префабы: сундук (корпус + крышка) и факел (корпус + пламя + свет)
        // ------------------------------------------------------------------
        private static GameObject InstantiateModelClone(string modelPath, string childName, Transform parent, Vector3 localPos)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) return null;
            GameObject clone = UnityEngine.Object.Instantiate(model);
            clone.name = childName;
            clone.transform.SetParent(parent, false);
            clone.transform.localPosition = localPos;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;
            Collider[] cols = clone.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) UnityEngine.Object.DestroyImmediate(cols[i]);
            return clone;
        }

        private static bool BuildChestPrefab(Dictionary<string, Material> materials)
        {
            if (!File.Exists(ModelsDir + "/DUN_Chest_Base_V01.fbx") ||
                !File.Exists(ModelsDir + "/DUN_Chest_Lid_V01.fbx"))
                return false;

            GameObject root = new GameObject("DUN_Chest_V01");
            if (InstantiateModelClone(ModelsDir + "/DUN_Chest_Base_V01.fbx", "Base", root.transform, Vector3.zero) == null ||
                InstantiateModelClone(ModelsDir + "/DUN_Chest_Lid_V01.fbx", "Lid", root.transform, new Vector3(0f, 0.50f, -0.29f)) == null)
            {
                UnityEngine.Object.DestroyImmediate(root);
                return false;
            }

            Transform lid = root.transform.Find("Lid");
            AssignMaterials(root, materials);
            AddBox(root, new Vector3(0f, 0.26f, 0f), new Vector3(1.04f, 0.52f, 0.66f));

            var chest = root.AddComponent<Apocrife.Interaction.DungeonChest>();
            chest.lid = lid;
            chest.openAngle = -80f;
            chest.openDuration = 0.4f;
            chest.isOpen = false;
            chest.blockDuringAnimation = true;
            chest.interactKey = KeyCode.E;
            chest.actionLabel = "открыть сундук";
            chest.maxDistance = 3.5f;
            chest.lootTableOverride = AssetDatabase.LoadAssetAtPath<Apocrife.Interaction.ChestLootTable>(ChestLootTablePath);
            chest.generateLootOnStart = true;
            chest.logLootRoll = false;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabsDir + "/DUN_Chest_V01.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return true;
        }

        private static bool BuildTorchPrefab(Dictionary<string, Material> materials)
        {
            if (!File.Exists(ModelsDir + "/DUN_Torch_V01.fbx") ||
                !File.Exists(ModelsDir + "/DUN_Torch_Flame_V01.fbx"))
                return false;

            GameObject root = new GameObject("DUN_Torch_V01");
            if (InstantiateModelClone(ModelsDir + "/DUN_Torch_V01.fbx", "Body", root.transform, Vector3.zero) == null ||
                InstantiateModelClone(ModelsDir + "/DUN_Torch_Flame_V01.fbx", "Flame", root.transform, Vector3.zero) == null)
            {
                UnityEngine.Object.DestroyImmediate(root);
                return false;
            }

            Transform flame = root.transform.Find("Flame");
            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.62f, 0.28f);
            Light torchLight = lightGo.AddComponent<Light>();
            torchLight.type = LightType.Point;
            torchLight.color = new Color(1f, 0.62f, 0.3f, 1f);
            torchLight.intensity = 2f;
            torchLight.range = 6f;
            torchLight.shadows = LightShadows.None;

            AssignMaterials(root, materials);
            var bc = root.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.18f, 0.18f);
            bc.size = new Vector3(0.35f, 0.9f, 0.5f);
            bc.isTrigger = true;

            var torch = root.AddComponent<Apocrife.Interaction.DungeonTorch>();
            torch.flame = flame != null ? flame.gameObject : null;
            torch.torchLight = torchLight;
            torch.isLit = true;
            torch.litIntensity = 2f;
            torch.flickerAmplitude = 0.12f;
            torch.flickerSpeed = 7f;
            torch.interactKey = KeyCode.E;
            torch.actionLabel = "зажечь факел";
            torch.maxDistance = 3.5f;
            torch.ApplyState();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabsDir + "/DUN_Torch_V01.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return true;
        }

        // ------------------------------------------------------------------
        // Каталог
        // ------------------------------------------------------------------
        private static DungeonCategory? ParseCategory(string key)
        {
            switch (key)
            {
                case "Floor": return DungeonCategory.Floor;
                case "Column": return DungeonCategory.Column;
                case "Wall_Straight": return DungeonCategory.WallStraight;
                case "Wall_Door": return DungeonCategory.WallDoor;
                case "Wall_Window": return DungeonCategory.WallWindow;
                case "Wall_Half": return DungeonCategory.WallHalf;
                case "Ceiling": return DungeonCategory.Ceiling;
                case "Stairs": return DungeonCategory.Stairs;
                case "Door_Leaf": return DungeonCategory.DoorLeaf;
                case "Wall_Bars": return DungeonCategory.WallBars;
                case "Chest": return DungeonCategory.Chest;
                case "Torch": return DungeonCategory.Torch;
                case "Prop_Barrel":
                case "Prop_Crate":
                case "Prop_Table":
                case "Prop_Chair":
                case "Prop_Bone":
                case "Prop_Skull":
                    return DungeonCategory.Prop;
                default: return null;
            }
        }

        private static void BuildCatalog()
        {
            EnsureFolder(DataDir);
            var catalog = AssetDatabase.LoadAssetAtPath<DungeonKitCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<DungeonKitCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            catalog.cellSize = 2.0f;
            catalog.wallHeight = 3.0f;
            catalog.entries = new List<DungeonKitEntry>();

            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabsDir });
            var paths = new List<string>();
            for (int i = 0; i < guids.Length; i++)
                paths.Add(AssetDatabase.GUIDToAssetPath(guids[i]));
            paths.Sort(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < paths.Count; i++)
            {
                string baseName = Path.GetFileNameWithoutExtension(paths[i]);
                Match m = NameRegex.Match(baseName);
                if (!m.Success) continue;
                DungeonCategory? cat = ParseCategory(m.Groups[1].Value);
                if (cat == null) continue;
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
                if (prefab == null) continue;

                catalog.entries.Add(new DungeonKitEntry
                {
                    id = baseName,
                    category = cat.Value,
                    prefab = prefab,
                    weight = 1f,
                    variantGroup = m.Groups[1].Value
                });
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        // ------------------------------------------------------------------
        // Валидация
        // ------------------------------------------------------------------
        private static bool ValidateKitInternal(bool showDialog)
        {
            int errors = 0;
            int warnings = 0;

            var catalog = AssetDatabase.LoadAssetAtPath<DungeonKitCatalog>(CatalogPath);
            if (catalog == null)
            {
                Debug.LogError("[DungeonKit] Каталог не найден: " + CatalogPath);
                if (showDialog) if (!SuppressDialogs) EditorUtility.DisplayDialog("DungeonKit — Validation", "Каталог не найден.", "OK");
                return false;
            }

            if (catalog.entries == null || catalog.entries.Count == 0)
            {
                Debug.LogError("[DungeonKit] Каталог пуст.");
                errors++;
            }
            else
            {
                for (int i = 0; i < catalog.entries.Count; i++)
                {
                    DungeonKitEntry e = catalog.entries[i];
                    if (e.prefab == null)
                    {
                        Debug.LogError("[DungeonKit] " + e.id + ": пустая ссылка на префаб.");
                        errors++;
                        continue;
                    }
                    if (!NameRegex.IsMatch(e.prefab.name))
                    {
                        Debug.LogError("[DungeonKit] " + e.prefab.name + ": имя не соответствует шаблону DUN_<Категория>_V<NN>.");
                        errors++;
                    }

                    var renderer = e.prefab.GetComponentInChildren<Renderer>(true);
                    if (renderer == null)
                    {
                        Debug.LogError("[DungeonKit] " + e.id + ": нет Renderer.");
                        errors++;
                    }
                    else
                    {
                        var mf = renderer.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            Bounds b = mf.sharedMesh.bounds;
                            Vector3 s = b.size;
                            bool sizeOk = true;
                            switch (e.category)
                            {
                                case DungeonCategory.Stairs:
                                    sizeOk = s.x <= 4.05f && s.y <= 3.05f && s.z <= 2.05f;
                                    break;
                                case DungeonCategory.Ceiling:
                                    sizeOk = s.x <= 2.05f && s.y <= 0.30f && s.z <= 2.05f;
                                    break;
                                case DungeonCategory.Floor:
                                    sizeOk = s.x <= 2.05f && s.y <= 0.25f && s.z <= 2.05f;
                                    break;
                                case DungeonCategory.Column:
                                    sizeOk = s.x <= 2.05f && s.y <= 3.05f && s.z <= 2.05f;
                                    break;
                                case DungeonCategory.DoorLeaf:
                                    sizeOk = s.x <= 1.05f && s.y <= 2.10f && s.z <= 0.20f;
                                    break;
                                case DungeonCategory.Chest:
                                    sizeOk = s.x <= 1.2f && s.y <= 0.8f && s.z <= 0.8f;
                                    break;
                                case DungeonCategory.Prop:
                                    sizeOk = s.x <= 1.8f && s.y <= 1.1f && s.z <= 0.95f;
                                    break;
                                default:
                                    sizeOk = s.x <= 2.05f && s.y <= 3.05f && s.z <= 0.60f;
                                    break;
                            }
                            if (!sizeOk)
                            {
                                Debug.LogError(string.Format("[DungeonKit] {0}: габариты вне допуска ({1:F2} x {2:F2} x {3:F2}).",
                                    e.id, s.x, s.y, s.z));
                                errors++;
                            }
                        }

                        Material[] mats = renderer.sharedMaterials;
                        for (int k = 0; k < mats.Length; k++)
                        {
                            if (mats[k] == null)
                            {
                                Debug.LogError("[DungeonKit] " + e.id + ": пустой материал.");
                                errors++;
                                continue;
                            }
                            string mp = AssetDatabase.GetAssetPath(mats[k]);
                            if (string.IsNullOrEmpty(mp) || !mp.StartsWith(MaterialsDir))
                            {
                                Debug.LogError("[DungeonKit] " + e.id + ": материал " + mats[k].name + " не из " + MaterialsDir + ".");
                                errors++;
                            }
                        }
                    }

                    Collider[] cols = e.prefab.GetComponentsInChildren<Collider>(true);
                    if (cols == null || cols.Length == 0)
                    {
                        Debug.LogError("[DungeonKit] " + e.id + ": нет коллайдера.");
                        errors++;
                    }
                    else if (e.category == DungeonCategory.WallDoor && cols.Length < 3)
                    {
                        Debug.LogError("[DungeonKit] " + e.id + ": у стены с дверью должно быть 3 коллайдера (обвод проёма).");
                        errors++;
                    }
                }
            }

            Array cats = Enum.GetValues(typeof(DungeonCategory));
            for (int i = 0; i < cats.Length; i++)
            {
                var cat = (DungeonCategory)cats.GetValue(i);
                if (!catalog.HasAny(cat))
                {
                    Debug.LogWarning("[DungeonKit] Нет префабов категории " + cat);
                    warnings++;
                }
                else if (cat != DungeonCategory.Stairs && cat != DungeonCategory.DoorLeaf &&
                         catalog.GetEntries(cat).Count == 0)
                {
                    warnings++;
                }
            }

            bool ok = errors == 0;
            if (ok)
                Debug.Log(string.Format("[DungeonKit] Валидация пройдена. Записей в каталоге: {0}, предупреждений: {1}.",
                    catalog.entries != null ? catalog.entries.Count : 0, warnings));
            else
                Debug.LogError(string.Format("[DungeonKit] Валидация не пройдена: ошибок {0}, предупреждений {1}.", errors, warnings));

            if (showDialog)
            {
                if (!SuppressDialogs) EditorUtility.DisplayDialog("DungeonKit — Validation",
                    ok ? string.Format("OK.\nЗаписей в каталоге: {0}\nПредупреждений: {1}", catalog.entries.Count, warnings)
                       : string.Format("Ошибок: {0}\nПредупреждений: {1}\nПодробности в Console.", errors, warnings),
                    "OK");
            }
            return ok;
        }
    }
}
#endif
