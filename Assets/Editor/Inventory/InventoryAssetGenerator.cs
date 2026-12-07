using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Apocrife.Inventory;

namespace Apocrife.EditorTools
{
    /// <summary>
    /// Генератор ассетов инвентаря:
    ///  - ItemDefinition для сырья, экипировки и всех деталей машины (из parts_manifest.json),
    ///  - префаб UI инвентаря (Canvas + сетка + хотбар + слоты брони + тултип).
    ///
    /// Запуск: меню Apocrife > Inventory > ...
    /// </summary>
    public static class InventoryAssetGenerator
    {
        private const string ItemsFolder = "Assets/Resources/Items";
        private const string UiFolder = "Assets/Resources/Inventory";
        private const string UiPrefabPath = "Assets/Resources/Inventory/InventoryUI.prefab";
        private const string IconFolder = "Assets/Art/Icons/Inventory";
        private const string ManifestPath = "Assets/Car/Subaru2014/parts/parts_manifest.json";
        private const string PartsRoot = "Assets/Car/Subaru2014/parts/";

        // ------------------------------------------------------------------ меню

        [MenuItem("Apocrife/Inventory/1. Сгенерировать предметы и UI")]
        public static void GenerateAll()
        {
            EnsureFolder(ItemsFolder);
            EnsureFolder(UiFolder);
            EnsureFolder(IconFolder);

            int items = GenerateItems();
            GenerateUiPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ItemRegistry.Reload();

            Debug.Log("[Inventory] Готово. Описаний предметов: " + items);
        }

        [MenuItem("Apocrife/Inventory/2. Только пересобрать префаб UI")]
        public static void GenerateUiOnly()
        {
            EnsureFolder(UiFolder);
            GenerateUiPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Inventory] Префаб UI пересобран: " + UiPrefabPath);
        }

        [MenuItem("Apocrife/Inventory/3. Только пересобрать предметы")]
        public static void GenerateItemsOnly()
        {
            EnsureFolder(ItemsFolder);
            EnsureFolder(IconFolder);
            int items = GenerateItems();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ItemRegistry.Reload();
            Debug.Log("[Inventory] Описаний предметов: " + items);
        }

        [MenuItem("Apocrife/Inventory/4. Удалить снятые с крафта предметы")]
        public static void RemoveRetiredItems()
        {
            int removed = DeleteRetiredItems();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ItemRegistry.Reload();
            Debug.Log("[Inventory] Удалено снятых с крафта предметов: " + removed);
        }

        /// <summary>
        /// Удаляет ассеты предметов и их иконки, снятых с крафта.
        /// 3D-модели (префабы) остаются в проекте.
        /// </summary>
        private static int DeleteRetiredItems()
        {
            HashSet<string> retired = RetiredItems.All;
            if (retired.Count == 0) return 0;

            int removed = 0;

            // ассеты предметов
            string[] guids = AssetDatabase.FindAssets("t:ItemDefinition", new[] { ItemsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ItemDefinition def = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
                if (def == null) continue;
                if (!retired.Contains(def.SafeId)) continue;

                if (AssetDatabase.DeleteAsset(path))
                {
                    removed++;
                    Debug.Log("[Inventory] Удалён снятый с крафта предмет: " + def.SafeId);
                }
            }

            // иконки
            foreach (string id in retired)
            {
                string iconPath = IconFolder + "/" + id + ".png";
                if (File.Exists(iconPath))
                {
                    AssetDatabase.DeleteAsset(iconPath);
                    removed++;
                }
            }

            return removed;
        }

        // ------------------------------------------------------------------ предметы

        private struct ItemSpec
        {
            public string id;
            public string name;
            public string description;
            public ItemCategory category;
            public ArmorSlotType armorSlot;
            public int maxStack;
            public float weight;
            /// <summary>Предмет можно поставить в мир (верстак).</summary>
            public bool placeable;
        }

        private static readonly ItemSpec[] BaseItems =
        {
            new ItemSpec { id = "mat_metal", name = "Металл", description = "Куски стального и чугунного лома. Основа почти всех деталей.", maxStack = 50, weight = 1.0f },
            new ItemSpec { id = "mat_wood", name = "Дерево", description = "Стволы и обрезки. Идёт на доски и каркасы.", maxStack = 40, weight = 0.8f },
            new ItemSpec { id = "mat_glass", name = "Стекло", description = "Осколки стекла. Переплавляется в листы.", maxStack = 40, weight = 0.6f },
            new ItemSpec { id = "mat_rubber", name = "Резина", description = "Обрезки резины и старые покрышки.", maxStack = 40, weight = 0.4f },
            new ItemSpec { id = "mat_plastic", name = "Пластик", description = "Абсолютный пластик и стеклопластик. Бамперы, оптика, обшивка.", maxStack = 40, weight = 0.3f },
            new ItemSpec { id = "mat_bolt", name = "Болт", description = "Крепёж. Без него ни одна деталь не держится.", maxStack = 99, weight = 0.02f },
            new ItemSpec { id = "mat_copper", name = "Медь", description = "Медный лом и обрезки проволоки. Идёт на проводку.", maxStack = 50, weight = 0.9f },
            new ItemSpec { id = "semi_molded_plastic", name = "Формованный пластик", description = "Отформованная пластиковая деталь. Бамперы, обшивка, оптика.", maxStack = 30, weight = 0.9f },
            new ItemSpec { id = "semi_wiring", name = "Проводка", description = "Жгут проводки с разъёмами. Свет, приборы, салон.", maxStack = 20, weight = 0.4f },

            new ItemSpec { id = "semi_metal_plate", name = "Металлопрокат", description = "Ровный металлический лист. Резать и гнуть.", maxStack = 30, weight = 1.2f },
            new ItemSpec { id = "semi_glass_pane", name = "Стеклянная плита", description = "Ровное стекло. Годится на остекление.", maxStack = 20, weight = 0.8f },
            new ItemSpec { id = "semi_metal_frame", name = "Рама из профиля", description = "Сварной каркас из профильной трубы.", maxStack = 10, weight = 2.0f },

            // промежуточные узлы: сырьё -> узел -> деталь
            new ItemSpec { id = "semi_metal_rod", name = "Металлический стержень", description = "Пруток круглого сечения. Стойки, тяги, пальцы, валы.", maxStack = 30, weight = 0.9f },
            new ItemSpec { id = "semi_spring", name = "Пружина подвески", description = "Витая пружина из прутка. Работает на подвеске.", maxStack = 20, weight = 0.7f },
            new ItemSpec { id = "semi_brake_disc", name = "Тормозной диск", description = "Отлитый диск с вентиляцией. Основа тормозов.", maxStack = 12, weight = 2.6f },
            new ItemSpec { id = "semi_brake_caliper", name = "Тормозной суппорт", description = "Корпус суппорта с рабочими цилиндрами.", maxStack = 12, weight = 1.5f },
            new ItemSpec { id = "semi_control_arm", name = "Рычаг подвески", description = "Рычаг в сборе с сайлентблоками.", maxStack = 12, weight = 1.3f },
            new ItemSpec { id = "semi_subframe", name = "Подрамник", description = "Сварная рама крепления подвески.", maxStack = 4, weight = 4.5f },
            new ItemSpec { id = "semi_swaybar", name = "Стабилизатор", description = "Поперечная планка с рычагами. Снижает крены.", maxStack = 6, weight = 2.2f },
            new ItemSpec { id = "semi_rubber_hose", name = "Патрубок", description = "Резиновый патрубок или шланг.", maxStack = 20, weight = 0.3f },
            new ItemSpec { id = "semi_exhaust_pipe", name = "Выхлопная труба", description = "Труба из нержавейки с приёмной трубой.", maxStack = 10, weight = 1.1f },
            new ItemSpec { id = "semi_cabin_shell", name = "Основа каркаса салона", description = "Каркас с усилениями под стёкла и двери.", maxStack = 4, weight = 5.0f },
            new ItemSpec { id = "semi_lens", name = "Стекло оптики", description = "Оптическое стекло для фар и фонарей.", maxStack = 20, weight = 0.5f },
            new ItemSpec { id = "semi_soft_goods", name = "Мягкие материалы", description = "Ткань, кожа и наполнитель для брони.", maxStack = 30, weight = 0.25f },

            new ItemSpec { id = "armor_helmet", name = "Шлем", description = "Каска. Защищает голову.", category = ItemCategory.Armor, armorSlot = ArmorSlotType.Head, maxStack = 1, weight = 1.2f },
            new ItemSpec { id = "armor_vest", name = "Бронежилет", description = "Плитник. Защищает грудь.", category = ItemCategory.Armor, armorSlot = ArmorSlotType.Chest, maxStack = 1, weight = 3.5f },
            new ItemSpec { id = "armor_pants", name = "Защитные штаны", description = "Защита ног.", category = ItemCategory.Armor, armorSlot = ArmorSlotType.Legs, maxStack = 1, weight = 2.0f },
            new ItemSpec { id = "armor_gloves", name = "Рабочие перчатки", description = "Перчатки для грязной работы.", category = ItemCategory.Armor, armorSlot = ArmorSlotType.Hands, maxStack = 1, weight = 0.2f },
            new ItemSpec { id = "armor_boots", name = "Ботинки", description = "Крепкие ботинки.", category = ItemCategory.Armor, armorSlot = ArmorSlotType.Feet, maxStack = 1, weight = 1.0f },

            new ItemSpec { id = "tool_workbench", name = "Верстак", description = "Рабочий верстак. Нужен, чтобы крафтить детали. Ставится в мир кликом по предмету.", category = ItemCategory.Tool, maxStack = 1, weight = 25.0f, placeable = true },
            new ItemSpec { id = "tool_workbench_l2", name = "Верстак 2 ур.", description = "Усиленный верстак: два задания в очереди крафта одновременно.", category = ItemCategory.Tool, maxStack = 1, weight = 28.0f },
            new ItemSpec { id = "tool_workbench_l3", name = "Верстак 3 ур.", description = "Промышленный верстак: три задания в очереди крафта одновременно.", category = ItemCategory.Tool, maxStack = 1, weight = 32.0f },
        };

        private static readonly Dictionary<string, string> RussianNames = new Dictionary<string, string>
        {
            { "Bumper_Front", "Передний бампер" },
            { "Bumper_Rear", "Задний бампер" },
            { "Door_FL", "Дверь передняя левая" },
            { "Door_FR", "Дверь передняя правая" },
            { "Door_RL", "Дверь задняя левая" },
            { "Door_RR", "Дверь задняя правая" },
            { "Fender_FL", "Крыло переднее левое" },
            { "Fender_FR", "Крыло переднее правое" },
            { "Hood", "Капот" },
            { "Roof", "Крыша" },
            { "Hatch", "Крышка багажника" },
            { "Skirt_L", "Порог левый" },
            { "Skirt_R", "Порог правый" },
            { "FogLights_L", "Противотуманка левая" },
            { "FogLights_R", "Противотуманная фара правая" },
            { "Vent_Front_R", "Воздуховод передний правый" },
            { "Taillight_L", "Фонарь задний левый" },
            { "Taillight_Center_L", "Фонарь задний центральный левый" },
            { "Underbody", "Днище кузова" },
            { "Glass_Windshield", "Лобовое стекло" },
            { "Glass_Windshield_Inner", "Лобовое стекло" },
            { "Mirror_FL", "Зеркало боковое левое" },
            { "Glass_Rear", "Заднее стекло" },
            { "Glass_Side_FR", "Боковое стекло переднее правое" },
            { "Glass_Side_RR", "Боковое стекло заднее правое" },
            { "Wheel_FR_Rim", "Диск передний правый" },
            { "Wheel_RL_Rim", "Диск задний левый" },
            { "Wheel_RR_Rim", "Диск задний правый" },
            { "Wheel_FR_Tire", "Шина передняя правая" },
            { "Wheel_RL_Tire", "Шина задняя левая" },
            { "Wheel_RR_Tire", "Шина задняя правая" },
            { "Front_Strut_Brace_L", "Усилитель передней стойки левый" },
            { "SK_Console", "Центральная консоль" },
            { "SK_Engine", "Двигатель" },
            { "Salon", "Салон" },
            { "Front_Gear", "Передняя ходовая" },
            { "Rear_Gear", "Задняя ходовая" },
            { "Front_Suspension", "Передняя подвеска" },
            { "Rear_Suspension", "Задняя подвеска" },
            { "Brakes", "Тормоза" },
            { "Wheel", "Колесо" },
            { "Exhaust", "Выхлоп" },
            { "Headlight_FL", "Фара передняя левая" },
        };

        [Serializable]
        private class PartsManifest
        {
            public string source;
            public string[] folders;
            public List<PartEntry> parts;
        }

        [Serializable]
        private class PartEntry
        {
            public string prefab;
            public string name;
            public string folder;
            public string element;
            public string side;
            public int polygons;
            public string material;
            public string mesh;
            public string[] replaced;
        }

        private static int GenerateItems()
        {
            int count = 0;

            for (int i = 0; i < BaseItems.Length; i++)
            {
                ItemSpec spec = BaseItems[i];
                if (RetiredItems.Contains(spec.id)) continue;
                ItemDefinition def = GetOrCreate(spec.id);
                def.displayName = spec.name;
                def.description = spec.description;
                def.category = spec.category;
                def.armorSlot = spec.armorSlot;
                def.maxStack = spec.maxStack;
                def.weight = spec.weight;
                def.icon = LoadIcon(spec.id);

                // предметы, которые можно поставить в мир (верстак)
                def.placeablePrefab = spec.placeable ? LoadWorkbenchPrefab() : null;

                EditorUtility.SetDirty(def);
                count++;
            }

            // детали машины из манифеста
            if (File.Exists(ManifestPath))
            {
                string json = File.ReadAllText(ManifestPath);
                PartsManifest manifest = JsonUtility.FromJson<PartsManifest>(json);

                if (manifest != null && manifest.parts != null)
                {
                    for (int i = 0; i < manifest.parts.Count; i++)
                    {
                        PartEntry p = manifest.parts[i];
                        if (p == null || string.IsNullOrEmpty(p.name)) continue;

                        string id = "part_" + p.name;
                        if (RetiredItems.Contains(id)) continue;
                        ItemDefinition def = GetOrCreate(id);

                        def.displayName = GetDisplayName(p.name);
                        def.category = ItemCategory.Part;
                        def.armorSlot = ArmorSlotType.None;
                        def.maxStack = 1;
                        def.weight = Mathf.Max(0.05f, p.polygons / 1000f);
                        def.description = string.Format("{0}. Материал: {1}. Полигонов: {2}.",
                            string.IsNullOrEmpty(p.folder) ? "Деталь" : p.folder,
                            string.IsNullOrEmpty(p.material) ? "-" : p.material,
                            p.polygons);
                        def.installAnchorName = p.element ?? "";

                        string prefabPath = PartsRoot + p.prefab;
                        def.worldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                        def.icon = LoadIcon(id);

                        EditorUtility.SetDirty(def);
                        count++;
                    }
                }
            }
            else
            {
                Debug.LogWarning("[Inventory] Не найден манифест: " + ManifestPath);
            }

            return count;
        }

        private static string GetDisplayName(string partName)
        {
            string ru;
            if (RussianNames.TryGetValue(partName, out ru)) return ru;
            return partName.Replace('_', ' ');
        }

        private static ItemDefinition GetOrCreate(string id)
        {
            string path = ItemsFolder + "/" + id + ".asset";
            ItemDefinition existing = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (existing != null) return existing;

            ItemDefinition def = ScriptableObject.CreateInstance<ItemDefinition>();
            def.id = id;
            AssetDatabase.CreateAsset(def, path);
            return def;
        }

        /// <summary>Префаб верстака - его можно поставить в мир из инвентаря.</summary>
        private static GameObject LoadWorkbenchPrefab()
        {
            const string path = "Assets/Models/Workbench/WRX_Workbench.prefab";
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static Sprite LoadIcon(string id)
        {            string path = IconFolder + "/" + id + ".png";
            if (!File.Exists(path)) return null;

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // ------------------------------------------------------------------ префаб UI

        private static void GenerateUiPrefab()
        {
            GameObject canvasGo = new GameObject("InventoryCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.layer = LayerMask.NameToLayer("UI");

            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Sprite uiSprite = TryBuiltinSprite("UI/Skin/UISprite.psd");
            Sprite bgSprite = TryBuiltinSprite("UI/Skin/Background.psd");

            // затемнение на весь экран
            GameObject dim = NewRect("Dim", canvasGo.transform);
            Stretch(dim.GetComponent<RectTransform>());
            Image dimImg = dim.AddComponent<Image>();
            dimImg.sprite = uiSprite;
            dimImg.type = Image.Type.Sliced;
            dimImg.color = new Color(0f, 0f, 0f, 0.65f);
            dimImg.raycastTarget = true;

            // окно
            GameObject window = NewRect("Window", canvasGo.transform);
            RectTransform windowRect = window.GetComponent<RectTransform>();
            windowRect.anchorMin = new Vector2(0.5f, 0.5f);
            windowRect.anchorMax = new Vector2(0.5f, 0.5f);
            windowRect.pivot = new Vector2(0.5f, 0.5f);
            windowRect.sizeDelta = new Vector2(1320f, 840f);
            windowRect.anchoredPosition = Vector2.zero;
            Image windowImg = window.AddComponent<Image>();
            windowImg.sprite = bgSprite;
            windowImg.type = Image.Type.Sliced;
            windowImg.color = new Color(0.10f, 0.11f, 0.13f, 0.98f);

            // корень содержимого вкладки "Инвентарь"
            GameObject contentGo = NewRect("Content", window.transform);
            RectTransform contentRect = contentGo.GetComponent<RectTransform>();
            Stretch(contentRect);

            // вкладки окна: Инвентарь / Крафт
            GameObject invTabGo = NewRect("InventoryTab", window.transform);
            RectTransform invTabRect = invTabGo.GetComponent<RectTransform>();
            SetTopLeft(invTabRect, new Vector2(40f, -80f), new Vector2(170f, 34f));
            Image invTabImg = invTabGo.AddComponent<Image>();
            invTabImg.sprite = uiSprite;
            invTabImg.type = Image.Type.Sliced;
            invTabImg.color = new Color(0.24f, 0.38f, 0.55f, 1f);
            Button invTabBtn = invTabGo.AddComponent<Button>();
            invTabBtn.targetGraphic = invTabImg;
            GameObject invTabLabelGo = NewText("Label", invTabGo.transform, "Инвентарь", 18, TextAlignmentOptions.Center);
            Stretch(invTabLabelGo.GetComponent<RectTransform>());
            TextMeshProUGUI invTabLabel = invTabLabelGo.GetComponent<TextMeshProUGUI>();
            invTabLabel.color = new Color(0.95f, 0.96f, 1f, 1f);

            GameObject craftTabGo = NewRect("CraftTab", window.transform);
            RectTransform craftTabRect = craftTabGo.GetComponent<RectTransform>();
            SetTopLeft(craftTabRect, new Vector2(220f, -80f), new Vector2(170f, 34f));
            Image craftTabImg = craftTabGo.AddComponent<Image>();
            craftTabImg.sprite = uiSprite;
            craftTabImg.type = Image.Type.Sliced;
            craftTabImg.color = new Color(0.15f, 0.16f, 0.19f, 1f);
            Button craftTabBtn = craftTabGo.AddComponent<Button>();
            craftTabBtn.targetGraphic = craftTabImg;
            GameObject craftTabLabelGo = NewText("Label", craftTabGo.transform, "Крафт", 18, TextAlignmentOptions.Center);
            Stretch(craftTabLabelGo.GetComponent<RectTransform>());
            TextMeshProUGUI craftTabLabel = craftTabLabelGo.GetComponent<TextMeshProUGUI>();
            craftTabLabel.color = new Color(0.72f, 0.74f, 0.78f, 1f);

            // заголовок
            GameObject title = NewText("Title", window.transform, "ИНВЕНТАРЬ", 34, TextAlignmentOptions.Left);
            RectTransform titleRect = title.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(0f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.anchoredPosition = new Vector2(40f, -28f);
            titleRect.sizeDelta = new Vector2(400f, 44f);

            // левая колонка — экипировка
            GameObject armorLabel = NewText("ArmorLabel", contentGo.transform, "ЭКИПИРОВКА", 20, TextAlignmentOptions.Left);
            RectTransform armorLabelRect = armorLabel.GetComponent<RectTransform>();
            armorLabelRect.anchorMin = new Vector2(0f, 1f);
            armorLabelRect.anchorMax = new Vector2(0f, 1f);
            armorLabelRect.pivot = new Vector2(0f, 1f);
            armorLabelRect.anchoredPosition = new Vector2(40f, -124f);
            armorLabelRect.sizeDelta = new Vector2(220f, 28f);

            GameObject armorRoot = NewRect("ArmorSlots", contentGo.transform);
            RectTransform armorRect = armorRoot.GetComponent<RectTransform>();
            armorRect.anchorMin = new Vector2(0f, 1f);
            armorRect.anchorMax = new Vector2(0f, 1f);
            armorRect.pivot = new Vector2(0f, 1f);
            armorRect.anchoredPosition = new Vector2(40f, -156f);
            armorRect.sizeDelta = new Vector2(100f, 512f);
            GridLayoutGroup armorLayout = armorRoot.AddComponent<GridLayoutGroup>();
            armorLayout.cellSize = new Vector2(96f, 96f);
            armorLayout.spacing = new Vector2(0f, 8f);
            armorLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            armorLayout.constraintCount = 1;
            armorLayout.startAxis = GridLayoutGroup.Axis.Vertical;
            armorLayout.childAlignment = TextAnchor.UpperLeft;

            // основная сетка
            GameObject gridLabel = NewText("GridLabel", contentGo.transform, "ПРЕДМЕТЫ", 20, TextAlignmentOptions.Left);
            RectTransform gridLabelRect = gridLabel.GetComponent<RectTransform>();
            gridLabelRect.anchorMin = new Vector2(0f, 1f);
            gridLabelRect.anchorMax = new Vector2(0f, 1f);
            gridLabelRect.pivot = new Vector2(0f, 1f);
            gridLabelRect.anchoredPosition = new Vector2(200f, -124f);
            gridLabelRect.sizeDelta = new Vector2(300f, 28f);

            GameObject gridRoot = NewRect("Grid", contentGo.transform);
            RectTransform gridRect = gridRoot.GetComponent<RectTransform>();
            gridRect.anchorMin = new Vector2(0f, 1f);
            gridRect.anchorMax = new Vector2(0f, 1f);
            gridRect.pivot = new Vector2(0f, 1f);
            gridRect.anchoredPosition = new Vector2(200f, -156f);
            gridRect.sizeDelta = new Vector2(620f, 512f);
            GridLayoutGroup gridLayout = gridRoot.AddComponent<GridLayoutGroup>();
            gridLayout.cellSize = new Vector2(96f, 96f);
            gridLayout.spacing = new Vector2(8f, 8f);
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.constraintCount = 6;
            gridLayout.startAxis = GridLayoutGroup.Axis.Horizontal;
            gridLayout.childAlignment = TextAnchor.UpperLeft;

            // хотбар
            GameObject hotbarLabel = NewText("HotbarLabel", contentGo.transform, "БЫСТРЫЙ ДОСТУП  (1-6)", 20, TextAlignmentOptions.Left);
            RectTransform hotbarLabelRect = hotbarLabel.GetComponent<RectTransform>();
            hotbarLabelRect.anchorMin = new Vector2(0f, 0f);
            hotbarLabelRect.anchorMax = new Vector2(0f, 0f);
            hotbarLabelRect.pivot = new Vector2(0f, 0f);
            hotbarLabelRect.anchoredPosition = new Vector2(200f, 140f);
            hotbarLabelRect.sizeDelta = new Vector2(400f, 28f);

            GameObject hotbarRoot = NewRect("Hotbar", contentGo.transform);
            RectTransform hotbarRect = hotbarRoot.GetComponent<RectTransform>();
            hotbarRect.anchorMin = new Vector2(0f, 0f);
            hotbarRect.anchorMax = new Vector2(0f, 0f);
            hotbarRect.pivot = new Vector2(0f, 0f);
            hotbarRect.anchoredPosition = new Vector2(200f, 30f);
            hotbarRect.sizeDelta = new Vector2(620f, 100f);
            GridLayoutGroup hotbarLayout = hotbarRoot.AddComponent<GridLayoutGroup>();
            hotbarLayout.cellSize = new Vector2(96f, 96f);
            hotbarLayout.spacing = new Vector2(8f, 8f);
            hotbarLayout.constraint = GridLayoutGroup.Constraint.FixedRowCount;
            hotbarLayout.constraintCount = 1;
            hotbarLayout.startAxis = GridLayoutGroup.Axis.Horizontal;
            hotbarLayout.childAlignment = TextAnchor.MiddleLeft;

            // слоты
            Sprite slotSprite = uiSprite;
            for (int i = 0; i < PlayerInventory.GridSize; i++)
                CreateSlot(gridRoot.transform, slotSprite);

            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
                CreateSlot(hotbarRoot.transform, slotSprite);

            for (int i = 0; i < PlayerInventory.ArmorSize; i++)
                CreateSlot(armorRoot.transform, slotSprite);

            // вкладка "Крафт": простые рецепты, которые не требуют верстака
            GameObject craftGo = NewRect("CraftPanel", window.transform);
            RectTransform craftRect = craftGo.GetComponent<RectTransform>();
            craftRect.anchorMin = new Vector2(0f, 1f);
            craftRect.anchorMax = new Vector2(0f, 1f);
            craftRect.pivot = new Vector2(0f, 1f);
            craftRect.anchoredPosition = new Vector2(200f, -124f);
            craftRect.sizeDelta = new Vector2(1080f, 544f);

            GameObject craftLabel = NewText("Label", craftGo.transform, "ПРОСТОЙ КРАФТ", 20, TextAlignmentOptions.Left);
            SetTopLeft(craftLabel.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(400f, 28f));

            GameObject craftScroll = NewRect("Scroll", craftGo.transform);
            RectTransform craftScrollRect = craftScroll.GetComponent<RectTransform>();
            craftScrollRect.anchorMin = new Vector2(0f, 1f);
            craftScrollRect.anchorMax = new Vector2(0f, 1f);
            craftScrollRect.pivot = new Vector2(0f, 1f);
            craftScrollRect.anchoredPosition = new Vector2(0f, -32f);
            craftScrollRect.sizeDelta = new Vector2(1080f, 512f);

            GameObject craftViewport = NewRect("Viewport", craftScroll.transform);
            RectTransform craftViewportRect = craftViewport.GetComponent<RectTransform>();
            Stretch(craftViewportRect);
            craftViewport.AddComponent<RectMask2D>();

            GameObject craftContent = NewRect("Content", craftViewport.transform);
            RectTransform craftContentRect = craftContent.GetComponent<RectTransform>();
            craftContentRect.anchorMin = new Vector2(0f, 1f);
            craftContentRect.anchorMax = new Vector2(1f, 1f);
            craftContentRect.pivot = new Vector2(0.5f, 1f);
            craftContentRect.offsetMin = new Vector2(0f, 0f);
            craftContentRect.offsetMax = new Vector2(0f, 0f);

            VerticalLayoutGroup craftContentLayout = craftContent.AddComponent<VerticalLayoutGroup>();
            craftContentLayout.spacing = 10f;
            craftContentLayout.padding = new RectOffset(0, 0, 0, 0);
            craftContentLayout.childAlignment = TextAnchor.UpperLeft;
            craftContentLayout.childControlWidth = true;
            craftContentLayout.childControlHeight = true;
            craftContentLayout.childForceExpandWidth = true;
            craftContentLayout.childForceExpandHeight = false;

            ContentSizeFitter craftFitter = craftContent.AddComponent<ContentSizeFitter>();
            craftFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect craftScrollRectComp = craftScroll.AddComponent<ScrollRect>();
            craftScrollRectComp.viewport = craftViewportRect;
            craftScrollRectComp.content = craftContentRect;
            craftScrollRectComp.horizontal = false;
            craftScrollRectComp.vertical = true;
            craftScrollRectComp.movementType = ScrollRect.MovementType.Clamped;
            craftScrollRectComp.scrollSensitivity = 32f;

            // шаблон строки рецепта (тот же, что и в окне верстака)
            GameObject craftRowTemplate = CraftingAssetGenerator.CreateRecipeRow(canvasGo.transform, uiSprite, 1040f);
            craftRowTemplate.name = "CraftRowTemplate";
            craftRowTemplate.SetActive(false);

            // тултип (вне окна, чтобы не клипался)
            GameObject tooltipGo = NewRect("Tooltip", canvasGo.transform);
            RectTransform tooltipRect = tooltipGo.GetComponent<RectTransform>();
            tooltipRect.anchorMin = new Vector2(0f, 1f);
            tooltipRect.anchorMax = new Vector2(0f, 1f);
            tooltipRect.pivot = new Vector2(0f, 1f);
            tooltipRect.anchoredPosition = new Vector2(24f, -24f);
            tooltipRect.sizeDelta = new Vector2(320f, 200f);
            Image tooltipImg = tooltipGo.AddComponent<Image>();
            tooltipImg.sprite = bgSprite;
            tooltipImg.type = Image.Type.Sliced;
            tooltipImg.color = new Color(0.06f, 0.07f, 0.09f, 0.95f);

            GameObject tipTitle = NewText("Title", tooltipGo.transform, "", 22, TextAlignmentOptions.Left);
            RectTransform tipTitleRect = tipTitle.GetComponent<RectTransform>();
            tipTitleRect.anchorMin = new Vector2(0f, 1f);
            tipTitleRect.anchorMax = new Vector2(0f, 1f);
            tipTitleRect.pivot = new Vector2(0f, 1f);
            tipTitleRect.anchoredPosition = new Vector2(12f, -10f);
            tipTitleRect.sizeDelta = new Vector2(296f, 30f);

            GameObject tipInfo = NewText("Info", tooltipGo.transform, "", 18, TextAlignmentOptions.Left);
            RectTransform tipInfoRect = tipInfo.GetComponent<RectTransform>();
            tipInfoRect.anchorMin = new Vector2(0f, 1f);
            tipInfoRect.anchorMax = new Vector2(0f, 1f);
            tipInfoRect.pivot = new Vector2(0f, 1f);
            tipInfoRect.anchoredPosition = new Vector2(12f, -42f);
            tipInfoRect.sizeDelta = new Vector2(296f, 26f);

            GameObject tipDesc = NewText("Description", tooltipGo.transform, "", 16, TextAlignmentOptions.TopLeft);
            RectTransform tipDescRect = tipDesc.GetComponent<RectTransform>();
            tipDescRect.anchorMin = new Vector2(0f, 1f);
            tipDescRect.anchorMax = new Vector2(0f, 1f);
            tipDescRect.pivot = new Vector2(0f, 1f);
            tipDescRect.anchoredPosition = new Vector2(12f, -72f);
            tipDescRect.sizeDelta = new Vector2(296f, 116f);

            InventoryTooltip tooltip = tooltipGo.AddComponent<InventoryTooltip>();
            tooltip.panel = tooltipRect;
            tooltip.titleLabel = tipTitle.GetComponent<TextMeshProUGUI>();
            tooltip.infoLabel = tipInfo.GetComponent<TextMeshProUGUI>();
            tooltip.descriptionLabel = tipDesc.GetComponent<TextMeshProUGUI>();

            // призрак перетаскивания: иконка под курсором со счётчиком
            GameObject ghost = NewRect("DragGhost", canvasGo.transform);
            RectTransform ghostRect = ghost.GetComponent<RectTransform>();
            // якоря по центру канваса - тогда позиция считается прямо от курсора
            ghostRect.anchorMin = new Vector2(0.5f, 0.5f);
            ghostRect.anchorMax = new Vector2(0.5f, 0.5f);
            ghostRect.pivot = new Vector2(0.5f, 0.5f);
            ghostRect.sizeDelta = new Vector2(88f, 88f);
            Image ghostImg = ghost.AddComponent<Image>();
            ghostImg.sprite = null;
            ghostImg.color = new Color(1f, 1f, 1f, 0.85f);
            ghostImg.raycastTarget = false;
            ghostImg.preserveAspect = true;

            GameObject ghostCount = NewText("Count", ghost.transform, "", 20, TextAlignmentOptions.BottomRight);
            RectTransform ghostCountRect = ghostCount.GetComponent<RectTransform>();
            ghostCountRect.anchorMin = new Vector2(1f, 0f);
            ghostCountRect.anchorMax = new Vector2(1f, 0f);
            ghostCountRect.pivot = new Vector2(1f, 0f);
            ghostCountRect.anchoredPosition = new Vector2(4f, 0f);
            ghostCountRect.sizeDelta = new Vector2(48f, 26f);
            TextMeshProUGUI ghostCountLabel = ghostCount.GetComponent<TextMeshProUGUI>();
            ghostCountLabel.color = Color.white;

            ghost.SetActive(false);

            // контекстное меню по правому клику на слот
            GameObject menuRoot = NewRect("ContextMenu", canvasGo.transform);
            RectTransform menuRootRect = menuRoot.GetComponent<RectTransform>();
            Stretch(menuRootRect);
            menuRootRect.pivot = new Vector2(0f, 0f); // локальные координаты: (0,0) - левый нижний угол экрана

            GameObject menuPanel = NewRect("Panel", menuRoot.transform);
            RectTransform menuPanelRect = menuPanel.GetComponent<RectTransform>();
            menuPanelRect.anchorMin = new Vector2(0f, 0f);
            menuPanelRect.anchorMax = new Vector2(0f, 0f);
            menuPanelRect.pivot = new Vector2(0f, 0f);
            menuPanelRect.anchoredPosition = Vector2.zero;
            menuPanelRect.sizeDelta = new Vector2(240f, 120f);
            Image menuPanelImg = menuPanel.AddComponent<Image>();
            menuPanelImg.sprite = bgSprite;
            menuPanelImg.type = Image.Type.Sliced;
            menuPanelImg.color = new Color(0.08f, 0.09f, 0.11f, 0.98f);

            VerticalLayoutGroup menuLayout = menuPanel.AddComponent<VerticalLayoutGroup>();
            menuLayout.padding = new RectOffset(6, 6, 6, 6);
            menuLayout.spacing = 3f;
            menuLayout.childControlWidth = true;
            menuLayout.childControlHeight = true;
            menuLayout.childForceExpandWidth = true;
            menuLayout.childForceExpandHeight = false;
            menuLayout.childAlignment = TextAnchor.UpperLeft;

            ContentSizeFitter menuFitter = menuPanel.AddComponent<ContentSizeFitter>();
            menuFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            menuFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // шаблон пункта меню
            GameObject rowTemplate = NewRect("MenuItem", menuPanel.transform);
            Image rowImg = rowTemplate.AddComponent<Image>();
            rowImg.sprite = uiSprite;
            rowImg.type = Image.Type.Sliced;
            rowImg.color = new Color(0.17f, 0.18f, 0.21f, 1f);

            Button rowBtn = rowTemplate.AddComponent<Button>();
            rowBtn.targetGraphic = rowImg;
            ColorBlock rowColors = rowBtn.colors;
            rowColors.normalColor = Color.white;
            rowColors.highlightedColor = new Color(1.45f, 1.45f, 1.45f, 1f);
            rowColors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            rowColors.selectedColor = Color.white;
            rowColors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.55f);
            rowColors.fadeDuration = 0.05f;
            rowBtn.colors = rowColors;

            LayoutElement rowElement = rowTemplate.AddComponent<LayoutElement>();
            rowElement.preferredWidth = 250f;
            rowElement.preferredHeight = 34f;

            GameObject rowLabel = NewText("Label", rowTemplate.transform, "", 20, TextAlignmentOptions.Left);
            RectTransform rowLabelRect = rowLabel.GetComponent<RectTransform>();
            Stretch(rowLabelRect);
            rowLabelRect.offsetMin = new Vector2(12f, 0f);
            rowLabelRect.offsetMax = new Vector2(-12f, 0f);

            rowTemplate.SetActive(false);

            InventoryContextMenu contextMenu = menuRoot.AddComponent<InventoryContextMenu>();
            contextMenu.panelRect = menuPanelRect;
            contextMenu.rowTemplate = rowTemplate;

            // контроллер UI
            InventoryUI ui = canvasGo.AddComponent<InventoryUI>();
            ui.window = window;
            ui.dim = dim;
            ui.gridRoot = gridRect;
            ui.hotbarRoot = hotbarRect;
            ui.armorRoot = armorRect;
            ui.tooltip = tooltip;
            ui.dragGhost = ghostImg;
            ui.dragGhostRect = ghostRect;
            ui.dragGhostCount = ghostCountLabel;
            ui.contextMenu = contextMenu;

            // вкладки окна инвентаря
            ui.inventoryContent = contentRect;
            ui.craftContent = craftRect;
            ui.craftRowsRoot = craftContentRect;
            ui.craftRowTemplate = craftRowTemplate;
            ui.inventoryTabButton = invTabBtn;
            ui.craftTabButton = craftTabBtn;
            ui.inventoryTabImage = invTabImg;
            ui.craftTabImage = craftTabImg;
            ui.inventoryTabLabel = invTabLabel;
            ui.craftTabLabel = craftTabLabel;

            // сохранение
            PrefabUtility.SaveAsPrefabAsset(canvasGo, UiPrefabPath);
            UnityEngine.Object.DestroyImmediate(canvasGo);

            AssetDatabase.Refresh();
        }

        private static GameObject CreateSlot(Transform parent, Sprite slotSprite)
        {
            GameObject slot = NewRect("Slot", parent);
            RectTransform slotRect = slot.GetComponent<RectTransform>();

            Image bg = slot.AddComponent<Image>();
            bg.sprite = slotSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.13f, 0.14f, 0.16f, 0.75f);
            bg.raycastTarget = true;

            GameObject icon = NewRect("Icon", slot.transform);
            RectTransform iconRect = icon.GetComponent<RectTransform>();
            Stretch(iconRect, 6f, 6f, 6f, 6f);
            Image iconImg = icon.AddComponent<Image>();
            iconImg.sprite = null;
            iconImg.color = Color.white;
            iconImg.raycastTarget = false;
            iconImg.preserveAspect = true;

            GameObject count = NewText("Count", slot.transform, "", 18, TextAlignmentOptions.BottomRight);
            RectTransform countRect = count.GetComponent<RectTransform>();
            countRect.anchorMin = new Vector2(1f, 0f);
            countRect.anchorMax = new Vector2(1f, 0f);
            countRect.pivot = new Vector2(1f, 0f);
            countRect.anchoredPosition = new Vector2(-4f, 2f);
            countRect.sizeDelta = new Vector2(48f, 24f);
            count.GetComponent<TextMeshProUGUI>().raycastTarget = false;

            GameObject highlight = NewRect("Highlight", slot.transform);
            RectTransform hlRect = highlight.GetComponent<RectTransform>();
            Stretch(hlRect);
            Image hlImg = highlight.AddComponent<Image>();
            hlImg.sprite = slotSprite;
            hlImg.type = Image.Type.Sliced;
            hlImg.color = new Color(1f, 0.85f, 0.2f, 0.25f);
            hlImg.raycastTarget = false;
            highlight.SetActive(false);

            InventorySlotView view = slot.AddComponent<InventorySlotView>();
            view.background = bg;
            view.icon = iconImg;
            view.countLabel = count.GetComponent<TextMeshProUGUI>();
            view.highlight = highlight;

            return slot;
        }

        // ------------------------------------------------------------------ утилиты

        private static GameObject NewRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject NewText(string name, Transform parent, string text, int size, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = new Color(0.92f, 0.93f, 0.95f, 1f);
            tmp.enableWordWrapping = true;
            tmp.raycastTarget = false;

            TMP_FontAsset font = LoadFont();
            if (font != null) tmp.font = font;

            return go;
        }

        /// <summary>Динамический шрифт (с кириллицей), иначе — дефолтный TMP.</summary>
        private static TMP_FontAsset LoadFont()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF Dynamic.asset");
            if (font != null) return font;

            font = TMP_Settings.defaultFontAsset;
            if (font != null) return font;

            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        }

        private static void Stretch(RectTransform rect)
        {
            Stretch(rect, 0f, 0f, 0f, 0f);
        }

        private static void Stretch(RectTransform rect, float left, float right, float top, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>Раскладка от левого верхнего угла родителя.</summary>
        private static void SetTopLeft(RectTransform rect, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        private static Sprite TryBuiltinSprite(string path)
        {
            return AssetDatabase.GetBuiltinExtraResource<Sprite>(path);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            string[] parts = folder.Split('/');
            string current = parts[0];

            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
