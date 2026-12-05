using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Apocrife.Inventory;
using Apocrife.Crafting;

namespace Apocrife.EditorTools
{
    /// <summary>
    /// Генератор крафта:
    ///  - рецепты (Resources/Crafting/Recipes),
    ///  - префаб окна крафта (Resources/Crafting/CraftingUI.prefab),
    ///  - импорт FBX верстака, префаб верстака со станцией и постановка в открытую сцену.
    ///
    /// Запуск: Apocrife > Crafting > ...
    /// </summary>
    public static class CraftingAssetGenerator
    {
        private const string RecipesFolder = "Assets/Resources/Crafting/Recipes";
        private const string CraftingUiFolder = "Assets/Resources/Crafting";
        private const string CraftingUiPath = "Assets/Resources/Crafting/CraftingUI.prefab";
        private const string WorkbenchFolder = "Assets/Models/Workbench";
        private const string WorkbenchFbxPath = "Assets/Models/Workbench/WRX_Workbench.fbx";
        private const string WorkbenchPrefabPath = "Assets/Models/Workbench/WRX_Workbench.prefab";
        private const string WorkbenchSource = @"D:\modeling\Subaru Impreza WRX 2014 5 door\Workbench\WRX_Workbench.fbx";

        // ------------------------------------------------------------------ меню

        [MenuItem("Apocrife/Crafting/1. Сгенерировать рецепты, UI и поставить верстак")]
        public static void GenerateAll()
        {
            EnsureFolder(RecipesFolder);
            EnsureFolder(CraftingUiFolder);
            EnsureFolder(WorkbenchFolder);

            int recipes = GenerateRecipes();
            GenerateUiPrefab();
            bool placed = SetupWorkbench();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ItemRegistry.Reload();

            Debug.Log("[Crafting] Готово. Рецептов: " + recipes + ". Верстак поставлен: " + placed);
        }

        [MenuItem("Apocrife/Crafting/2. Только рецепты")]
        public static void GenerateRecipesOnly()
        {
            EnsureFolder(RecipesFolder);
            int recipes = GenerateRecipes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Crafting] Рецептов: " + recipes);
        }

        [MenuItem("Apocrife/Crafting/3. Только UI крафта")]
        public static void GenerateUiOnly()
        {
            EnsureFolder(CraftingUiFolder);
            GenerateUiPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Crafting] Префаб UI: " + CraftingUiPath);
        }

        [MenuItem("Apocrife/Crafting/4. Поставить верстак в сцену")]
        public static void PlaceWorkbenchOnly()
        {
            EnsureFolder(WorkbenchFolder);
            bool placed = SetupWorkbench();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Crafting] Верстак поставлен: " + placed);
        }

        // ------------------------------------------------------------------ рецепты

        private struct RecipeSpec
        {
            public string id;
            public string name;
            public string category;
            public string resultId;
            public int resultAmount;
            public string[] ingredientIds;
            public int[] ingredientCounts;
            public float craftTime;
            /// <summary>Рецепт крафтится без верстака (по умолчанию верстак нужен).</summary>
            public bool noWorkbench;
            public int requiredStationLevel;
            public bool upgradesStation;
        }

        private static readonly RecipeSpec[] Specs =
        {
            // ============================================================ Полуфабрикаты
            new RecipeSpec { id = "semi_metal_plate", name = "Металлопрокат", category = "Полуфабрикаты",
                resultId = "semi_metal_plate", resultAmount = 1,
                ingredientIds = new[] { "mat_metal" }, ingredientCounts = new[] { 3 }, craftTime = 2f },

            new RecipeSpec { id = "semi_wood_plank", name = "Доска", category = "Полуфабрикаты",
                resultId = "semi_wood_plank", resultAmount = 1,
                ingredientIds = new[] { "mat_wood" }, ingredientCounts = new[] { 2 }, craftTime = 2f },

            new RecipeSpec { id = "semi_glass_pane", name = "Стеклянная плита", category = "Полуфабрикаты",
                resultId = "semi_glass_pane", resultAmount = 1,
                ingredientIds = new[] { "mat_glass" }, ingredientCounts = new[] { 2 }, craftTime = 2.5f },

            new RecipeSpec { id = "semi_rubber_tire", name = "Покрышка", category = "Полуфабрикаты",
                resultId = "semi_rubber_tire", resultAmount = 1,
                ingredientIds = new[] { "mat_rubber" }, ingredientCounts = new[] { 4 }, craftTime = 3f },

            new RecipeSpec { id = "semi_plastic_bumper", name = "Пластиковый бампер", category = "Полуфабрикаты",
                resultId = "semi_plastic_bumper", resultAmount = 1,
                ingredientIds = new[] { "mat_plastic", "mat_bolt" }, ingredientCounts = new[] { 2, 4 }, craftTime = 3f },

            new RecipeSpec { id = "semi_metal_frame", name = "Рама из профиля", category = "Полуфабрикаты",
                resultId = "semi_metal_frame", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" }, ingredientCounts = new[] { 4, 6 }, craftTime = 4f },

            new RecipeSpec { id = "semi_metal_rod", name = "Металлический стержень", category = "Полуфабрикаты",
                resultId = "semi_metal_rod", resultAmount = 1,
                ingredientIds = new[] { "mat_metal" }, ingredientCounts = new[] { 2 }, craftTime = 2f },

            new RecipeSpec { id = "semi_spring", name = "Пружина", category = "Полуфабрикаты",
                resultId = "semi_spring", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "semi_shock", name = "Амортизатор", category = "Полуфабрикаты",
                resultId = "semi_shock", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "semi_rubber_tire", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 3 }, craftTime = 5f },

            new RecipeSpec { id = "semi_axle", name = "Карданный вал", category = "Полуфабрикаты",
                resultId = "semi_axle", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "semi_brake_disc", name = "Тормозной диск", category = "Полуфабрикаты",
                resultId = "semi_brake_disc", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" }, ingredientCounts = new[] { 2, 4 }, craftTime = 4f },

            new RecipeSpec { id = "semi_brake_caliper", name = "Тормозной суппорт", category = "Полуфабрикаты",
                resultId = "semi_brake_caliper", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" }, ingredientCounts = new[] { 1, 8 }, craftTime = 5f },

            new RecipeSpec { id = "semi_hub", name = "Ступица", category = "Полуфабрикаты",
                resultId = "semi_hub", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "semi_knuckle", name = "Поворотный кулак", category = "Полуфабрикаты",
                resultId = "semi_knuckle", resultAmount = 1,
                ingredientIds = new[] { "semi_hub", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 6 }, craftTime = 6f },

            new RecipeSpec { id = "semi_control_arm", name = "Рычаг подвески", category = "Полуфабрикаты",
                resultId = "semi_control_arm", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "semi_subframe", name = "Подрамник", category = "Полуфабрикаты",
                resultId = "semi_subframe", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "mat_bolt" }, ingredientCounts = new[] { 2, 8 }, craftTime = 8f },

            new RecipeSpec { id = "semi_swaybar", name = "Стабилизатор", category = "Полуфабрикаты",
                resultId = "semi_swaybar", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "semi_swaylink", name = "Тяжка стабилизатора", category = "Полуфабрикаты",
                resultId = "semi_swaylink", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 2.5f },

            new RecipeSpec { id = "semi_rubber_hose", name = "Патрубок", category = "Полуфабрикаты",
                resultId = "semi_rubber_hose", resultAmount = 1,
                ingredientIds = new[] { "mat_rubber", "mat_bolt" }, ingredientCounts = new[] { 3, 1 }, craftTime = 2f },

            new RecipeSpec { id = "semi_exhaust_pipe", name = "Выхлопная труба", category = "Полуфабрикаты",
                resultId = "semi_exhaust_pipe", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "semi_metal_plate" },
                ingredientCounts = new[] { 1, 1 }, craftTime = 3f },

            new RecipeSpec { id = "semi_muffler", name = "Резонатор", category = "Полуфабрикаты",
                resultId = "semi_muffler", resultAmount = 1,
                ingredientIds = new[] { "semi_exhaust_pipe", "semi_metal_plate" },
                ingredientCounts = new[] { 1, 1 }, craftTime = 4f },

            new RecipeSpec { id = "semi_exhaust_clamp", name = "Хомут выхлопа", category = "Полуфабрикаты",
                resultId = "semi_exhaust_clamp", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 1 }, craftTime = 2f },

            new RecipeSpec { id = "semi_cabin_shell", name = "Каркас салона", category = "Полуфабрикаты",
                resultId = "semi_cabin_shell", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "semi_wood_plank", "mat_bolt" },
                ingredientCounts = new[] { 2, 2, 8 }, craftTime = 8f },

            new RecipeSpec { id = "semi_door_panel", name = "Дверная панель", category = "Полуфабрикаты",
                resultId = "semi_door_panel", resultAmount = 1,
                ingredientIds = new[] { "semi_wood_plank", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "semi_lens", name = "Стекло оптики", category = "Полуфабрикаты",
                resultId = "semi_lens", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane" }, ingredientCounts = new[] { 1 }, craftTime = 2f },

            new RecipeSpec { id = "semi_headlight", name = "Фара в сборе", category = "Полуфабрикаты",
                resultId = "semi_headlight", resultAmount = 1,
                ingredientIds = new[] { "semi_lens", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 4 }, craftTime = 5f },

            new RecipeSpec { id = "semi_taillight", name = "Фонарь в сборе", category = "Полуфабрикаты",
                resultId = "semi_taillight", resultAmount = 1,
                ingredientIds = new[] { "semi_lens", "semi_plastic_bumper", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 4 }, craftTime = 5f },

            new RecipeSpec { id = "semi_mirror", name = "Зеркало", category = "Полуфабрикаты",
                resultId = "semi_mirror", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane", "semi_metal_plate" },
                ingredientCounts = new[] { 1, 1 }, craftTime = 3f },

            new RecipeSpec { id = "semi_steering_wheel", name = "Руль", category = "Полуфабрикаты",
                resultId = "semi_steering_wheel", resultAmount = 1,
                ingredientIds = new[] { "semi_rubber_tire", "semi_metal_rod" },
                ingredientCounts = new[] { 1, 1 }, craftTime = 4f },

            new RecipeSpec { id = "semi_soft_goods", name = "Мягкие материалы", category = "Полуфабрикаты",
                resultId = "semi_soft_goods", resultAmount = 1,
                ingredientIds = new[] { "mat_wood", "mat_rubber" }, ingredientCounts = new[] { 2, 2 }, craftTime = 2.5f },

            // ============================================================ Инструменты
            new RecipeSpec { id = "tool_workbench", name = "Верстак", category = "Инструменты",
                resultId = "tool_workbench", resultAmount = 1,
                ingredientIds = new[] { "semi_wood_plank", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 8, 6, 10 }, craftTime = 8f, noWorkbench = true },

            // улучшение верстака: крафтится на станции предыдущего уровня
            // и сразу повышает её уровень (очередь крафта 1 -> 2 -> 3)
            new RecipeSpec { id = "tool_workbench_l2", name = "Верстак 2 ур.", category = "Инструменты",
                resultId = "tool_workbench_l2", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "semi_metal_frame", "mat_bolt" },
                ingredientCounts = new[] { 10, 4, 16 }, craftTime = 18f,
                requiredStationLevel = 1, upgradesStation = true },

            new RecipeSpec { id = "tool_workbench_l3", name = "Верстак 3 ур.", category = "Инструменты",
                resultId = "tool_workbench_l3", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "semi_metal_rod", "mat_bolt" },
                ingredientCounts = new[] { 6, 8, 24 }, craftTime = 35f,
                requiredStationLevel = 2, upgradesStation = true },

            // ============================================================ Кузов
            new RecipeSpec { id = "part_Hood", category = "Кузов",
                resultId = "part_Hood", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 3, 2, 10 }, craftTime = 9f },

            new RecipeSpec { id = "part_Roof", category = "Кузов",
                resultId = "part_Roof", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 4, 6 }, craftTime = 7f },

            new RecipeSpec { id = "part_Hatch", category = "Кузов",
                resultId = "part_Hatch", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 3, 2, 8 }, craftTime = 8f },

            new RecipeSpec { id = "part_Bumper_Front", category = "Кузов",
                resultId = "part_Bumper_Front", resultAmount = 1,
                ingredientIds = new[] { "semi_plastic_bumper", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 2, 4, 8 }, craftTime = 8f },

            new RecipeSpec { id = "part_Bumper_Rear", category = "Кузов",
                resultId = "part_Bumper_Rear", resultAmount = 1,
                ingredientIds = new[] { "semi_plastic_bumper", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 2, 4, 8 }, craftTime = 8f },

            new RecipeSpec { id = "part_Fender_FL", category = "Кузов",
                resultId = "part_Fender_FL", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 3, 8 }, craftTime = 6f },

            new RecipeSpec { id = "part_Door_FL", category = "Кузов",
                resultId = "part_Door_FL", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 4, 1, 12 }, craftTime = 10f },

            new RecipeSpec { id = "part_Door_RL", category = "Кузов",
                resultId = "part_Door_RL", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 4, 1, 12 }, craftTime = 10f },

            new RecipeSpec { id = "part_Skirt_L", category = "Кузов",
                resultId = "part_Skirt_L", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 2, 6 }, craftTime = 5f },

            new RecipeSpec { id = "part_Grille_Upper", category = "Кузов",
                resultId = "part_Grille_Upper", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Grille_Lower", category = "Кузов",
                resultId = "part_Grille_Lower", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 5 }, craftTime = 4f },

            new RecipeSpec { id = "part_Vent_Front_L", category = "Кузов",
                resultId = "part_Vent_Front_L", resultAmount = 1,
                ingredientIds = new[] { "semi_plastic_bumper", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Underbody", category = "Кузов",
                resultId = "part_Underbody", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 2, 4, 10 }, craftTime = 10f },

            new RecipeSpec { id = "part_Mirror_FL", category = "Кузов",
                resultId = "part_Mirror_FL", resultAmount = 1,
                ingredientIds = new[] { "semi_mirror", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 3f },

            new RecipeSpec { id = "part_Mirror_FL_Mount", category = "Кузов",
                resultId = "part_Mirror_FL_Mount", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 2.5f },

            new RecipeSpec { id = "part_Wheel_FL_Bolts", category = "Кузов",
                resultId = "part_Wheel_FL_Bolts", resultAmount = 1,
                ingredientIds = new[] { "mat_bolt" }, ingredientCounts = new[] { 8 }, craftTime = 1.5f },

            // ============================================================ Стекло
            new RecipeSpec { id = "part_Glass_Windshield_Inner", category = "Стекло",
                resultId = "part_Glass_Windshield_Inner", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 2, 4 }, craftTime = 5f },

            new RecipeSpec { id = "part_Glass_Hatch", category = "Стекло",
                resultId = "part_Glass_Hatch", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Glass_Hatch_Outer", category = "Стекло",
                resultId = "part_Glass_Hatch_Outer", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Glass_Rear", category = "Стекло",
                resultId = "part_Glass_Rear", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Glass_Side_FL", category = "Стекло",
                resultId = "part_Glass_Side_FL", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Glass_Side_RL", category = "Стекло",
                resultId = "part_Glass_Side_RL", resultAmount = 1,
                ingredientIds = new[] { "semi_glass_pane", "mat_bolt" },
                ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            // ============================================================ Оптика
            new RecipeSpec { id = "part_Headlight_FL_Lens 1", category = "Оптика",
                resultId = "part_Headlight_FL_Lens 1", resultAmount = 1,
                ingredientIds = new[] { "semi_lens", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Taillight_L", category = "Оптика",
                resultId = "part_Taillight_L", resultAmount = 1,
                ingredientIds = new[] { "semi_taillight", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Taillight_L_Lens", category = "Оптика",
                resultId = "part_Taillight_L_Lens", resultAmount = 1,
                ingredientIds = new[] { "semi_lens", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Taillight_Center_L", category = "Оптика",
                resultId = "part_Taillight_Center_L", resultAmount = 1,
                ingredientIds = new[] { "semi_taillight", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Taillight_Center_Lens_L", category = "Оптика",
                resultId = "part_Taillight_Center_Lens_L", resultAmount = 1,
                ingredientIds = new[] { "semi_lens", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_FogLights_L", category = "Оптика",
                resultId = "part_FogLights_L", resultAmount = 1,
                ingredientIds = new[] { "semi_lens", "semi_plastic_bumper", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 2 }, craftTime = 4f },

            // ============================================================ Салон
            new RecipeSpec { id = "part_SK_Cabin_Shell2", category = "Салон",
                resultId = "part_SK_Cabin_Shell2", resultAmount = 1,
                ingredientIds = new[] { "semi_cabin_shell", "mat_bolt" },
                ingredientCounts = new[] { 1, 6 }, craftTime = 8f },

            new RecipeSpec { id = "part_SK_DoorPanel_FL", category = "Салон",
                resultId = "part_SK_DoorPanel_FL", resultAmount = 1,
                ingredientIds = new[] { "semi_door_panel", "mat_bolt" },
                ingredientCounts = new[] { 1, 4 }, craftTime = 5f },

            new RecipeSpec { id = "part_SK_RearLiner_RL", category = "Салон",
                resultId = "part_SK_RearLiner_RL", resultAmount = 1,
                ingredientIds = new[] { "semi_door_panel", "mat_bolt" },
                ingredientCounts = new[] { 1, 4 }, craftTime = 5f },

            new RecipeSpec { id = "part_SK_RoofTrim", category = "Салон",
                resultId = "part_SK_RoofTrim", resultAmount = 1,
                ingredientIds = new[] { "semi_plastic_bumper", "mat_bolt" },
                ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_SK_Cabin_mirror", category = "Салон",
                resultId = "part_SK_Cabin_mirror", resultAmount = 1,
                ingredientIds = new[] { "semi_mirror", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_SK_SteeringWheel_Mesh", category = "Салон",
                resultId = "part_SK_SteeringWheel_Mesh", resultAmount = 1,
                ingredientIds = new[] { "semi_steering_wheel", "mat_bolt" },
                ingredientCounts = new[] { 1, 4 }, craftTime = 5f },

            // ============================================================ Ходовая
            new RecipeSpec { id = "part_Wheel_FL_Rim", category = "Ходовая",
                resultId = "part_Wheel_FL_Rim", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 2, 6 }, craftTime = 5f },

            new RecipeSpec { id = "part_Wheel_FL_Tire", category = "Ходовая",
                resultId = "part_Wheel_FL_Tire", resultAmount = 1,
                ingredientIds = new[] { "semi_rubber_tire" }, ingredientCounts = new[] { 1 }, craftTime = 4f },

            new RecipeSpec { id = "part_Front_Spring_L", category = "Ходовая",
                resultId = "part_Front_Spring_L", resultAmount = 1,
                ingredientIds = new[] { "semi_spring", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 4f },

            new RecipeSpec { id = "part_Rear_Spring_L", category = "Ходовая",
                resultId = "part_Rear_Spring_L", resultAmount = 1,
                ingredientIds = new[] { "semi_spring", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 4f },

            new RecipeSpec { id = "part_Front_StrutBody_L", category = "Ходовая",
                resultId = "part_Front_StrutBody_L", resultAmount = 1,
                ingredientIds = new[] { "semi_shock", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 6f },

            new RecipeSpec { id = "part_Front_StrutPiston_L", category = "Ходовая",
                resultId = "part_Front_StrutPiston_L", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Rear_Strut_Body_L", category = "Ходовая",
                resultId = "part_Rear_Strut_Body_L", resultAmount = 1,
                ingredientIds = new[] { "semi_shock", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 6f },

            new RecipeSpec { id = "part_Rear_Strut_Piston_L", category = "Ходовая",
                resultId = "part_Rear_Strut_Piston_L", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Front_Knuckle_L", category = "Ходовая",
                resultId = "part_Front_Knuckle_L", resultAmount = 1,
                ingredientIds = new[] { "semi_knuckle", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 7f },

            new RecipeSpec { id = "part_Rear_Knuckle_L", category = "Ходовая",
                resultId = "part_Rear_Knuckle_L", resultAmount = 1,
                ingredientIds = new[] { "semi_knuckle", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 7f },

            new RecipeSpec { id = "part_Front_Hub_L", category = "Ходовая",
                resultId = "part_Front_Hub_L", resultAmount = 1,
                ingredientIds = new[] { "semi_hub", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 5f },

            new RecipeSpec { id = "part_Front_BrakeDisc_L", category = "Ходовая",
                resultId = "part_Front_BrakeDisc_L", resultAmount = 1,
                ingredientIds = new[] { "semi_brake_disc", "mat_bolt" }, ingredientCounts = new[] { 1, 6 }, craftTime = 5f },

            new RecipeSpec { id = "part_Front_BrakeCaliper_L", category = "Ходовая",
                resultId = "part_Front_BrakeCaliper_L", resultAmount = 1,
                ingredientIds = new[] { "semi_brake_caliper", "mat_bolt" }, ingredientCounts = new[] { 1, 6 }, craftTime = 6f },

            new RecipeSpec { id = "part_Front_LowerArm_L", category = "Ходовая",
                resultId = "part_Front_LowerArm_L", resultAmount = 1,
                ingredientIds = new[] { "semi_control_arm", "mat_bolt" }, ingredientCounts = new[] { 1, 6 }, craftTime = 6f },

            new RecipeSpec { id = "part_Front_UpperArm_L", category = "Ходовая",
                resultId = "part_Front_UpperArm_L", resultAmount = 1,
                ingredientIds = new[] { "semi_control_arm", "mat_bolt" }, ingredientCounts = new[] { 1, 6 }, craftTime = 6f },

            new RecipeSpec { id = "part_Lower_Control_Arm_L", category = "Ходовая",
                resultId = "part_Lower_Control_Arm_L", resultAmount = 1,
                ingredientIds = new[] { "semi_control_arm", "mat_bolt" }, ingredientCounts = new[] { 1, 5 }, craftTime = 6f },

            new RecipeSpec { id = "part_Upper_Control_Arm_L", category = "Ходовая",
                resultId = "part_Upper_Control_Arm_L", resultAmount = 1,
                ingredientIds = new[] { "semi_control_arm", "mat_bolt" }, ingredientCounts = new[] { 1, 5 }, craftTime = 6f },

            new RecipeSpec { id = "part_Trailing_Arm_L", category = "Ходовая",
                resultId = "part_Trailing_Arm_L", resultAmount = 1,
                ingredientIds = new[] { "semi_control_arm", "mat_bolt" }, ingredientCounts = new[] { 1, 5 }, craftTime = 6f },

            new RecipeSpec { id = "part_Front_SwayBar", category = "Ходовая",
                resultId = "part_Front_SwayBar", resultAmount = 1,
                ingredientIds = new[] { "semi_swaybar", "mat_bolt" }, ingredientCounts = new[] { 1, 6 }, craftTime = 6f },

            new RecipeSpec { id = "part_Rear_SwayBar", category = "Ходовая",
                resultId = "part_Rear_SwayBar", resultAmount = 1,
                ingredientIds = new[] { "semi_swaybar", "mat_bolt" }, ingredientCounts = new[] { 1, 6 }, craftTime = 6f },

            new RecipeSpec { id = "part_Front_SwayLink_L", category = "Ходовая",
                resultId = "part_Front_SwayLink_L", resultAmount = 1,
                ingredientIds = new[] { "semi_swaylink", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Endlink_L", category = "Ходовая",
                resultId = "part_Endlink_L", resultAmount = 1,
                ingredientIds = new[] { "semi_swaylink", "mat_bolt" }, ingredientCounts = new[] { 1, 1 }, craftTime = 3f },

            new RecipeSpec { id = "part_Front_TieRod_L", category = "Ходовая",
                resultId = "part_Front_TieRod_L", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_rod", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 4f },

            new RecipeSpec { id = "part_Front_SteeringRack", category = "Ходовая",
                resultId = "part_Front_SteeringRack", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "semi_metal_rod", "mat_bolt" },
                ingredientCounts = new[] { 1, 2, 8 }, craftTime = 9f },

            new RecipeSpec { id = "part_Front_RackBoot_L", category = "Ходовая",
                resultId = "part_Front_RackBoot_L", resultAmount = 1,
                ingredientIds = new[] { "semi_rubber_hose", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Front_Subframe", category = "Ходовая",
                resultId = "part_Front_Subframe", resultAmount = 1,
                ingredientIds = new[] { "semi_subframe", "mat_bolt" }, ingredientCounts = new[] { 1, 12 }, craftTime = 10f },

            new RecipeSpec { id = "part_Rear_Subframe", category = "Ходовая",
                resultId = "part_Rear_Subframe", resultAmount = 1,
                ingredientIds = new[] { "semi_subframe", "mat_bolt" }, ingredientCounts = new[] { 1, 10 }, craftTime = 9f },

            new RecipeSpec { id = "part_Rear_Diff", category = "Ходовая",
                resultId = "part_Rear_Diff", resultAmount = 1,
                ingredientIds = new[] { "semi_metal_frame", "semi_metal_rod", "mat_bolt" },
                ingredientCounts = new[] { 1, 2, 10 }, craftTime = 10f },

            new RecipeSpec { id = "part_Axle_L", category = "Ходовая",
                resultId = "part_Axle_L", resultAmount = 1,
                ingredientIds = new[] { "semi_axle", "mat_bolt" }, ingredientCounts = new[] { 1, 8 }, craftTime = 8f },

            // ============================================================ Выхлоп и топливо
            new RecipeSpec { id = "part_Exhaust_Main_F", category = "Выхлоп и топливо",
                resultId = "part_Exhaust_Main_F", resultAmount = 1,
                ingredientIds = new[] { "semi_exhaust_pipe", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 5f },

            new RecipeSpec { id = "part_Exhaust_Split_L", category = "Выхлоп и топливо",
                resultId = "part_Exhaust_Split_L", resultAmount = 1,
                ingredientIds = new[] { "semi_exhaust_pipe", "mat_bolt" }, ingredientCounts = new[] { 1, 4 }, craftTime = 5f },

            new RecipeSpec { id = "part_Exhaust_Tip_L1", category = "Выхлоп и топливо",
                resultId = "part_Exhaust_Tip_L1", resultAmount = 1,
                ingredientIds = new[] { "semi_exhaust_pipe", "semi_metal_plate" },
                ingredientCounts = new[] { 1, 1 }, craftTime = 4f },

            new RecipeSpec { id = "part_Exhaust_Resonator", category = "Выхлоп и топливо",
                resultId = "part_Exhaust_Resonator", resultAmount = 1,
                ingredientIds = new[] { "semi_muffler", "mat_bolt" }, ingredientCounts = new[] { 1, 6 }, craftTime = 7f },

            new RecipeSpec { id = "part_Exhaust_Clamp_L_1", category = "Выхлоп и топливо",
                resultId = "part_Exhaust_Clamp_L_1", resultAmount = 1,
                ingredientIds = new[] { "semi_exhaust_clamp" }, ingredientCounts = new[] { 1 }, craftTime = 2.5f },

            new RecipeSpec { id = "part_Exhaust_Hanger_L_1", category = "Выхлоп и топливо",
                resultId = "part_Exhaust_Hanger_L_1", resultAmount = 1,
                ingredientIds = new[] { "semi_exhaust_clamp", "mat_bolt" }, ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "part_Fuel_Tank_L", category = "Выхлоп и топливо",
                resultId = "part_Fuel_Tank_L", resultAmount = 1,
                ingredientIds = new[] { "semi_plastic_bumper", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 2, 3, 8 }, craftTime = 8f },

            new RecipeSpec { id = "part_Fuel_Tank_Strap_R_2", category = "Выхлоп и топливо",
                resultId = "part_Fuel_Tank_Strap_R_2", resultAmount = 1,
                ingredientIds = new[] { "semi_rubber_hose", "mat_bolt" }, ingredientCounts = new[] { 1, 3 }, craftTime = 3f },

            // ============================================================ Экипировка
            new RecipeSpec { id = "armor_helmet", name = "Защитный шлем", category = "Экипировка",
                resultId = "armor_helmet", resultAmount = 1,
                ingredientIds = new[] { "semi_soft_goods", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 4 }, craftTime = 6f },

            new RecipeSpec { id = "armor_vest", name = "Защитный нагрудник", category = "Экипировка",
                resultId = "armor_vest", resultAmount = 1,
                ingredientIds = new[] { "semi_soft_goods", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 2, 2, 8 }, craftTime = 8f },

            new RecipeSpec { id = "armor_pants", name = "Защитные поножи", category = "Экипировка",
                resultId = "armor_pants", resultAmount = 1,
                ingredientIds = new[] { "semi_soft_goods", "mat_bolt" },
                ingredientCounts = new[] { 2, 6 }, craftTime = 6f },

            new RecipeSpec { id = "armor_gloves", name = "Рабочие перчатки", category = "Экипировка",
                resultId = "armor_gloves", resultAmount = 1,
                ingredientIds = new[] { "semi_soft_goods", "mat_bolt" },
                ingredientCounts = new[] { 1, 2 }, craftTime = 3f },

            new RecipeSpec { id = "armor_boots", name = "Рабочие ботинки", category = "Экипировка",
                resultId = "armor_boots", resultAmount = 1,
                ingredientIds = new[] { "semi_soft_goods", "semi_metal_plate", "mat_bolt" },
                ingredientCounts = new[] { 1, 1, 4 }, craftTime = 5f },
        };

        private static ItemDefinition LoadItem(string id)
        {
            // в редакторе надёжнее грузить по пути, а не через Resources.LoadAll
            ItemDefinition def = AssetDatabase.LoadAssetAtPath<ItemDefinition>(
                "Assets/Resources/Items/" + id + ".asset");
            if (def != null) return def;
            return ItemRegistry.Get(id);
        }

        private static int GenerateRecipes()
        {
            int count = 0;

            for (int i = 0; i < Specs.Length; i++)
            {
                RecipeSpec spec = Specs[i];

                ItemDefinition result = LoadItem(spec.resultId);
                if (result == null)
                {
                    Debug.LogWarning("[Crafting] Нет предмета " + spec.resultId + " для рецепта " + spec.id);
                    continue;
                }

                string path = RecipesFolder + "/" + spec.id + ".asset";
                CraftRecipe recipe = AssetDatabase.LoadAssetAtPath<CraftRecipe>(path);
                bool created = false;

                if (recipe == null)
                {
                    recipe = ScriptableObject.CreateInstance<CraftRecipe>();
                    AssetDatabase.CreateAsset(recipe, path);
                    created = true;
                }

                recipe.id = spec.id;
                // если имя не задано в рецепте - берём имя самого предмета
                recipe.displayName = string.IsNullOrEmpty(spec.name) ? result.DisplayName : spec.name;
                recipe.category = spec.category;
                recipe.result = result;
                recipe.resultAmount = spec.resultAmount;
                recipe.craftTime = spec.craftTime;
                // по умолчанию рецепт требует верстака, без него - только простые
                recipe.requiresWorkbench = !spec.noWorkbench;
                recipe.requiredStationLevel = Mathf.Max(1, spec.requiredStationLevel);
                recipe.upgradesStation = spec.upgradesStation;

                recipe.ingredients.Clear();
                for (int k = 0; k < spec.ingredientIds.Length; k++)
                {
                    ItemDefinition ing = LoadItem(spec.ingredientIds[k]);
                    if (ing == null)
                    {
                        Debug.LogWarning("[Crafting] Нет ингредиента " + spec.ingredientIds[k] + " в рецепте " + spec.id);
                        continue;
                    }
                    recipe.ingredients.Add(new CraftIngredient(ing, spec.ingredientCounts[k]));
                }

                if (string.IsNullOrEmpty(recipe.description))
                    recipe.description = "Изготавливается на верстаке из перечисленных материалов.";

                EditorUtility.SetDirty(recipe);
                count++;
            }

            return count;
        }

        // ------------------------------------------------------------------ UI крафта

        private static void GenerateUiPrefab()
        {
            GameObject canvasGo = new GameObject("CraftingCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.layer = LayerMask.NameToLayer("UI");

            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Sprite uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            Sprite bgSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");

            GameObject dim = NewRect("Dim", canvasGo.transform);
            Stretch(dim.GetComponent<RectTransform>());
            Image dimImg = dim.AddComponent<Image>();
            dimImg.sprite = uiSprite;
            dimImg.type = Image.Type.Sliced;
            dimImg.color = new Color(0f, 0f, 0f, 0.65f);

            GameObject window = NewRect("Window", canvasGo.transform);
            RectTransform windowRect = window.GetComponent<RectTransform>();
            windowRect.anchorMin = new Vector2(0.5f, 0.5f);
            windowRect.anchorMax = new Vector2(0.5f, 0.5f);
            windowRect.pivot = new Vector2(0.5f, 0.5f);
            windowRect.sizeDelta = new Vector2(1180f, 780f);
            windowRect.anchoredPosition = Vector2.zero;
            Image windowImg = window.AddComponent<Image>();
            windowImg.sprite = bgSprite;
            windowImg.type = Image.Type.Sliced;
            windowImg.color = new Color(0.10f, 0.11f, 0.13f, 0.98f);

            GameObject title = NewText("Title", window.transform, "ВЕРСТАК", 32, TextAlignmentOptions.Left);
            SetTopLeft(title.GetComponent<RectTransform>(), new Vector2(36f, -26f), new Vector2(400f, 40f));

            GameObject hint = NewText("Hint", window.transform, "ПКМ или ESC — закрыть", 18, TextAlignmentOptions.Left);
            RectTransform hintRect = hint.GetComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0f, 0f);
            hintRect.anchorMax = new Vector2(0f, 0f);
            hintRect.pivot = new Vector2(0f, 0f);
            hintRect.anchoredPosition = new Vector2(36f, 22f);
            hintRect.sizeDelta = new Vector2(500f, 26f);

            // кнопка закрытия
            GameObject closeBtn = NewRect("CloseButton", window.transform);
            RectTransform closeRect = closeBtn.GetComponent<RectTransform>();
            closeRect.anchorMin = new Vector2(1f, 1f);
            closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-24f, -20f);
            closeRect.sizeDelta = new Vector2(44f, 44f);
            Image closeImg = closeBtn.AddComponent<Image>();
            closeImg.sprite = uiSprite;
            closeImg.type = Image.Type.Sliced;
            closeImg.color = new Color(0.28f, 0.15f, 0.15f, 1f);

            Button closeButton = closeBtn.AddComponent<Button>();
            closeButton.targetGraphic = closeImg;

            GameObject closeLabel = NewText("Label", closeBtn.transform, "X", 24, TextAlignmentOptions.Center);
            RectTransform closeLabelRect = closeLabel.GetComponent<RectTransform>();
            Stretch(closeLabelRect);

            // поле поиска
            GameObject searchGo = NewRect("SearchField", window.transform);
            RectTransform searchRect = searchGo.GetComponent<RectTransform>();
            SetTopLeft(searchRect, new Vector2(30f, -72f), new Vector2(430f, 34f));
            Image searchBg = searchGo.AddComponent<Image>();
            searchBg.sprite = uiSprite;
            searchBg.type = Image.Type.Sliced;
            searchBg.color = new Color(0.13f, 0.14f, 0.17f, 1f);

            TMP_InputField searchField = searchGo.AddComponent<TMP_InputField>();
            searchField.targetGraphic = searchBg;
            searchField.lineType = TMP_InputField.LineType.SingleLine;
            searchField.characterLimit = 40;

            GameObject searchTextGo = NewText("Text", searchGo.transform, "", 18, TextAlignmentOptions.Left);
            RectTransform searchTextRect = searchTextGo.GetComponent<RectTransform>();
            Stretch(searchTextRect, 12f, 12f, 0f, 0f);
            searchTextGo.GetComponent<TextMeshProUGUI>().enableWordWrapping = false;
            searchField.textComponent = searchTextGo.GetComponent<TextMeshProUGUI>();
            searchField.textViewport = searchTextRect;

            GameObject searchPhGo = NewText("Placeholder", searchGo.transform, "Поиск рецепта или материала...", 18, TextAlignmentOptions.Left);
            RectTransform searchPhRect = searchPhGo.GetComponent<RectTransform>();
            Stretch(searchPhRect, 12f, 12f, 0f, 0f);
            searchPhGo.GetComponent<TextMeshProUGUI>().enableWordWrapping = false;
            searchPhGo.GetComponent<TextMeshProUGUI>().color = new Color(0.55f, 0.57f, 0.62f, 1f);
            searchField.placeholder = searchPhGo.GetComponent<TextMeshProUGUI>();

            // кнопка фильтра "только доступные"
            GameObject filterGo = NewRect("AvailableOnlyButton", window.transform);
            RectTransform filterRect = filterGo.GetComponent<RectTransform>();
            SetTopLeft(filterRect, new Vector2(480f, -72f), new Vector2(220f, 34f));
            Image filterImg = filterGo.AddComponent<Image>();
            filterImg.sprite = uiSprite;
            filterImg.type = Image.Type.Sliced;
            filterImg.color = new Color(0.15f, 0.16f, 0.19f, 1f);

            Button filterButton = filterGo.AddComponent<Button>();
            filterButton.targetGraphic = filterImg;

            GameObject filterLabelGo = NewText("Label", filterGo.transform, "Только доступные", 17, TextAlignmentOptions.Center);
            Stretch(filterLabelGo.GetComponent<RectTransform>());
            TextMeshProUGUI filterLabel = filterLabelGo.GetComponent<TextMeshProUGUI>();
            filterLabel.color = new Color(0.72f, 0.74f, 0.78f, 1f);

            // очередь крафта: количество слотов = уровень верстака
            GameObject queueGo = NewRect("Queue", window.transform);
            RectTransform queueRect = queueGo.GetComponent<RectTransform>();
            SetTopLeft(queueRect, new Vector2(30f, -196f), new Vector2(1120f, 56f));

            HorizontalLayoutGroup queueLayout = queueGo.AddComponent<HorizontalLayoutGroup>();
            queueLayout.spacing = 10f;
            queueLayout.padding = new RectOffset(0, 0, 0, 0);
            queueLayout.childAlignment = TextAnchor.MiddleLeft;
            queueLayout.childControlWidth = true;
            queueLayout.childControlHeight = true;
            queueLayout.childForceExpandWidth = false;
            queueLayout.childForceExpandHeight = false;

            // шаблон слота очереди
            GameObject queueTemplate = NewRect("QueueSlotTemplate", canvasGo.transform);
            RectTransform queueTemplateRect = queueTemplate.GetComponent<RectTransform>();
            queueTemplateRect.sizeDelta = new Vector2(360f, 56f);

            LayoutElement queueTemplateElement = queueTemplate.AddComponent<LayoutElement>();
            queueTemplateElement.preferredWidth = 360f;
            queueTemplateElement.preferredHeight = 56f;
            queueTemplateElement.minHeight = 56f;

            Image queueTemplateBg = queueTemplate.AddComponent<Image>();
            queueTemplateBg.sprite = uiSprite;
            queueTemplateBg.type = Image.Type.Sliced;
            queueTemplateBg.color = new Color(0.12f, 0.13f, 0.15f, 0.9f);

            GameObject queueNameGo = NewText("Name", queueTemplate.transform, "Свободно", 18, TextAlignmentOptions.Left);
            SetTopLeft(queueNameGo.GetComponent<RectTransform>(), new Vector2(12f, -8f), new Vector2(250f, 24f));

            GameObject queueStatusGo = NewText("Status", queueTemplate.transform, "", 14, TextAlignmentOptions.Left);
            SetTopLeft(queueStatusGo.GetComponent<RectTransform>(), new Vector2(12f, -32f), new Vector2(280f, 20f));
            queueStatusGo.GetComponent<TextMeshProUGUI>().color = new Color(0.62f, 0.66f, 0.72f, 1f);

            GameObject queueCancelGo = NewRect("CancelButton", queueTemplate.transform);
            RectTransform queueCancelRect = queueCancelGo.GetComponent<RectTransform>();
            queueCancelRect.anchorMin = new Vector2(1f, 0.5f);
            queueCancelRect.anchorMax = new Vector2(1f, 0.5f);
            queueCancelRect.pivot = new Vector2(1f, 0.5f);
            queueCancelRect.anchoredPosition = new Vector2(-8f, 0f);
            queueCancelRect.sizeDelta = new Vector2(32f, 32f);
            Image queueCancelImg = queueCancelGo.AddComponent<Image>();
            queueCancelImg.sprite = uiSprite;
            queueCancelImg.type = Image.Type.Sliced;
            queueCancelImg.color = new Color(0.32f, 0.16f, 0.16f, 1f);

            Button queueCancelBtn = queueCancelGo.AddComponent<Button>();
            queueCancelBtn.targetGraphic = queueCancelImg;

            GameObject queueCancelLabel = NewText("Label", queueCancelGo.transform, "X", 18, TextAlignmentOptions.Center);
            Stretch(queueCancelLabel.GetComponent<RectTransform>());

            GameObject queueProgress = NewRect("Progress", queueTemplate.transform);
            RectTransform queueProgressRect = queueProgress.GetComponent<RectTransform>();
            queueProgressRect.anchorMin = new Vector2(0f, 0f);
            queueProgressRect.anchorMax = new Vector2(1f, 0f);
            queueProgressRect.pivot = new Vector2(0.5f, 0f);
            queueProgressRect.anchoredPosition = new Vector2(0f, 6f);
            queueProgressRect.sizeDelta = new Vector2(-24f, 6f);

            Image queueProgressBg = queueProgress.AddComponent<Image>();
            queueProgressBg.sprite = uiSprite;
            queueProgressBg.type = Image.Type.Sliced;
            queueProgressBg.color = new Color(0.08f, 0.08f, 0.1f, 1f);

            GameObject queueFillGo = NewRect("Fill", queueProgress.transform);
            Stretch(queueFillGo.GetComponent<RectTransform>());
            Image queueFillImg = queueFillGo.AddComponent<Image>();
            queueFillImg.sprite = uiSprite;
            queueFillImg.type = Image.Type.Filled;
            queueFillImg.fillMethod = Image.FillMethod.Horizontal;
            queueFillImg.fillAmount = 0f;
            queueFillImg.color = new Color(0.35f, 0.8f, 0.45f, 1f);
            queueFillImg.raycastTarget = false;

            CraftingQueueSlot queueSlot = queueTemplate.AddComponent<CraftingQueueSlot>();
            queueSlot.background = queueTemplateBg;
            queueSlot.nameLabel = queueNameGo.GetComponent<TextMeshProUGUI>();
            queueSlot.statusLabel = queueStatusGo.GetComponent<TextMeshProUGUI>();
            queueSlot.progressFill = queueFillImg;
            queueSlot.progressRoot = queueProgress;
            queueSlot.cancelButton = queueCancelBtn;

            queueTemplate.SetActive(false);

            // панель вкладок категорий
            GameObject tabsGo = NewRect("Tabs", window.transform);
            RectTransform tabsRect = tabsGo.GetComponent<RectTransform>();
            SetTopLeft(tabsRect, new Vector2(30f, -116f), new Vector2(1120f, 70f));

            GridLayoutGroup tabsLayout = tabsGo.AddComponent<GridLayoutGroup>();
            tabsLayout.cellSize = new Vector2(214f, 32f);
            tabsLayout.spacing = new Vector2(6f, 6f);
            tabsLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            tabsLayout.constraintCount = 5;
            tabsLayout.childAlignment = TextAnchor.UpperLeft;

            // область прокрутки
            GameObject scrollGo = NewRect("Scroll", window.transform);
            RectTransform scrollRect = scrollGo.GetComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0f, 1f);
            scrollRect.anchorMax = new Vector2(0f, 1f);
            scrollRect.pivot = new Vector2(0f, 1f);
            scrollRect.anchoredPosition = new Vector2(30f, -258f);
            scrollRect.sizeDelta = new Vector2(1120f, 454f);

            GameObject viewport = NewRect("Viewport", scrollGo.transform);
            RectTransform viewportRect = viewport.GetComponent<RectTransform>();
            Stretch(viewportRect);
            viewport.AddComponent<RectMask2D>();

            GameObject content = NewRect("Content", viewport.transform);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = new Vector2(0f, 0f);
            contentRect.offsetMax = new Vector2(0f, 0f);

            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.spacing = 10f;
            contentLayout.padding = new RectOffset(0, 0, 0, 0);
            contentLayout.childAlignment = TextAnchor.UpperLeft;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.viewport = viewportRect;
            scroll.content = contentRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            // шаблон строки рецепта
            GameObject rowTemplate = CreateRecipeRow(canvasGo.transform, uiSprite);
            rowTemplate.name = "RecipeRowTemplate";
            rowTemplate.SetActive(false);

            // шаблон вкладки категории
            GameObject tabTemplate = NewRect("CategoryTabTemplate", canvasGo.transform);
            Image tabImage = tabTemplate.AddComponent<Image>();
            tabImage.sprite = uiSprite;
            tabImage.type = Image.Type.Sliced;
            tabImage.color = new Color(0.15f, 0.16f, 0.19f, 1f);

            Button tabButton = tabTemplate.AddComponent<Button>();
            tabButton.targetGraphic = tabImage;

            GameObject tabLabel = NewText("Label", tabTemplate.transform, "", 17, TextAlignmentOptions.Center);
            Stretch(tabLabel.GetComponent<RectTransform>());
            tabTemplate.SetActive(false);

            CraftingUI ui = canvasGo.AddComponent<CraftingUI>();
            ui.window = window;
            ui.dim = dim;
            ui.rowsRoot = contentRect;
            ui.rowTemplate = rowTemplate;
            ui.tabsRoot = tabsRect;
            ui.tabTemplate = tabTemplate;
            ui.titleLabel = title.GetComponent<TextMeshProUGUI>();
            ui.hintLabel = hint.GetComponent<TextMeshProUGUI>();
            ui.searchField = searchField;
            ui.availableOnlyButton = filterButton;
            ui.availableOnlyLabel = filterLabel;
            ui.queueRoot = queueRect;
            ui.queueSlotTemplate = queueTemplate;

            // AddListener не сохраняется в префабе - нужен постоянный (persistent) слушатель,
            // иначе крестик в готовом префабе ничего не делает
            UnityEditor.Events.UnityEventTools.AddPersistentListener(closeButton.onClick, ui.OnCloseButton);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(searchField.onValueChanged, ui.OnSearchChanged);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(filterButton.onClick, ui.OnToggleAvailableOnly);

            PrefabUtility.SaveAsPrefabAsset(canvasGo, CraftingUiPath);
            UnityEngine.Object.DestroyImmediate(canvasGo);
            AssetDatabase.Refresh();
        }

        /// <summary>Шаблон строки рецепта. Используется и в окне крафта, и в инвентаре.</summary>
        public static GameObject CreateRecipeRow(Transform parent, Sprite uiSprite, float width = 1100f)
        {
            GameObject row = NewRect("RecipeRow", parent);
            RectTransform rowRect = row.GetComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(width, 120f);

            LayoutElement layout = row.AddComponent<LayoutElement>();
            layout.preferredWidth = width;
            layout.preferredHeight = 120f;
            layout.minHeight = 120f;

            Image bg = row.AddComponent<Image>();
            bg.sprite = uiSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.15f, 0.16f, 0.19f, 0.95f);

            GameObject icon = NewRect("Icon", row.transform);
            RectTransform iconRect = icon.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(18f, 0f);
            iconRect.sizeDelta = new Vector2(84f, 84f);
            Image iconImg = icon.AddComponent<Image>();
            iconImg.raycastTarget = false;
            iconImg.preserveAspect = true;

            GameObject nameGo = NewText("Name", row.transform, "", 24, TextAlignmentOptions.Left);
            RectTransform nameRect = nameGo.GetComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0f, 1f);
            nameRect.anchorMax = new Vector2(0f, 1f);
            nameRect.pivot = new Vector2(0f, 1f);
            nameRect.anchoredPosition = new Vector2(118f, -12f);
            nameRect.sizeDelta = new Vector2(520f, 32f);

            GameObject catGo = NewText("Category", row.transform, "", 16, TextAlignmentOptions.Left);
            RectTransform catRect = catGo.GetComponent<RectTransform>();
            catRect.anchorMin = new Vector2(0f, 1f);
            catRect.anchorMax = new Vector2(0f, 1f);
            catRect.pivot = new Vector2(0f, 1f);
            catRect.anchoredPosition = new Vector2(118f, -44f);
            catRect.sizeDelta = new Vector2(520f, 22f);
            catGo.GetComponent<TextMeshProUGUI>().color = new Color(0.6f, 0.65f, 0.7f, 1f);

            GameObject ingGo = NewText("Ingredients", row.transform, "", 18, TextAlignmentOptions.TopLeft);
            RectTransform ingRect = ingGo.GetComponent<RectTransform>();
            ingRect.anchorMin = new Vector2(0f, 1f);
            ingRect.anchorMax = new Vector2(0f, 1f);
            ingRect.pivot = new Vector2(0f, 1f);
            ingRect.anchoredPosition = new Vector2(118f, -66f);
            ingRect.sizeDelta = new Vector2(700f, 48f);

            // кнопка крафта
            GameObject btnGo = NewRect("CraftButton", row.transform);
            RectTransform btnRect = btnGo.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(1f, 0.5f);
            btnRect.anchorMax = new Vector2(1f, 0.5f);
            btnRect.pivot = new Vector2(1f, 0.5f);
            btnRect.anchoredPosition = new Vector2(-18f, 0f);
            btnRect.sizeDelta = new Vector2(190f, 52f);
            Image btnImg = btnGo.AddComponent<Image>();
            btnImg.sprite = uiSprite;
            btnImg.type = Image.Type.Sliced;
            btnImg.color = new Color(0.25f, 0.55f, 0.3f, 1f);
            Button btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = btnImg;

            GameObject btnLabel = NewText("Label", btnGo.transform, "Скрафтить", 20, TextAlignmentOptions.Center);
            Stretch(btnLabel.GetComponent<RectTransform>());

            // прогресс
            GameObject progressRoot = NewRect("Progress", row.transform);
            RectTransform progressRootRect = progressRoot.GetComponent<RectTransform>();
            progressRootRect.anchorMin = new Vector2(0f, 0f);
            progressRootRect.anchorMax = new Vector2(1f, 0f);
            progressRootRect.pivot = new Vector2(0.5f, 0f);
            progressRootRect.anchoredPosition = new Vector2(0f, 6f);
            progressRootRect.sizeDelta = new Vector2(-24f, 8f);

            Image progressBg = progressRoot.AddComponent<Image>();
            progressBg.sprite = uiSprite;
            progressBg.type = Image.Type.Sliced;
            progressBg.color = new Color(0.08f, 0.08f, 0.1f, 1f);

            GameObject fillGo = NewRect("Fill", progressRoot.transform);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            Stretch(fillRect);
            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = uiSprite;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillAmount = 0f;
            fillImg.color = new Color(0.35f, 0.8f, 0.45f, 1f);
            fillImg.raycastTarget = false;

            CraftingRecipeRow view = row.AddComponent<CraftingRecipeRow>();
            view.icon = iconImg;
            view.nameLabel = nameGo.GetComponent<TextMeshProUGUI>();
            view.ingredientsLabel = ingGo.GetComponent<TextMeshProUGUI>();
            view.craftButton = btn;
            view.buttonLabel = btnLabel.GetComponent<TextMeshProUGUI>();
            view.progressFill = fillImg;
            view.progressRoot = progressRoot;

            return row;
        }

        // ------------------------------------------------------------------ верстак

        private static bool SetupWorkbench()
        {
            EnsureFolder(WorkbenchFolder);

            // 1) импорт FBX
            if (!File.Exists(WorkbenchFbxPath) && File.Exists(WorkbenchSource))
            {
                File.Copy(WorkbenchSource, WorkbenchFbxPath, true);
                AssetDatabase.ImportAsset(WorkbenchFbxPath);
            }

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(WorkbenchFbxPath);
            if (fbx == null)
            {
                Debug.LogError("[Crafting] Не найден FBX верстака: " + WorkbenchFbxPath +
                               " (исходник " + WorkbenchSource + ")");
                return false;
            }

            // 2) префаб верстака: FBX внутри + коллайдер + станция
            GameObject root = new GameObject("WRX_Workbench");

            GameObject model = PrefabUtility.InstantiatePrefab(fbx, root.transform) as GameObject;
            if (model == null)
            {
                UnityEngine.Object.DestroyImmediate(root);
                Debug.LogError("[Crafting] Не удалось создать инстанс FBX верстака");
                return false;
            }
            model.name = "WRX_Workbench_Model";

            BoxCollider collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(2.0f, 0.8f, 0.9f);
            collider.center = new Vector3(0f, 0.45f, 0f);
            collider.isTrigger = false;

            root.AddComponent<CraftingStation>();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, WorkbenchPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.Refresh();

            if (saved == null) return false;

            // 3) постановка в открытую сцену рядом с машиной
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.name)) return false;

            // уже стоит — не дублируем
            GameObject existing = GameObject.Find("WRX_Workbench");
            if (existing != null) return true;

            Transform car = FindCar(scene);
            if (car == null)
            {
                // ставить верстак имеет смысл только рядом с машиной:
                // в главном меню или иной сцене без машины он лишний
                Debug.LogWarning("[Crafting] В сцене " + scene.name + " нет машины — верстак не ставится");
                return true;
            }

            // сбоку от машины, длинной стороной к ней
            Vector3 pos = car.position + car.right * 5.0f - car.forward * 2.0f;
            float yaw = car.eulerAngles.y + 90f;

            // ставим на пол лучом вниз
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * 6f, Vector3.down, out hit, 30f))
                pos.y = hit.point.y;

            GameObject placed = (GameObject)PrefabUtility.InstantiatePrefab(saved);
            placed.transform.position = pos;
            placed.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Undo.RegisterCreatedObjectUndo(placed, "Place Workbench");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[Crafting] Верстак поставлен в сцену " + scene.name + " на позицию " + pos);
            return true;
        }

        private static Transform FindCar(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform found = FindByName(roots[i].transform, "WRX_Car");
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindByName(Transform t, string token)
        {
            if (t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform found = FindByName(t.GetChild(i), token);
                if (found != null) return found;
            }
            return null;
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

        private static void SetTopLeft(RectTransform rect, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Stretch(RectTransform rect, float left, float right, float top, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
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
