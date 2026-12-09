using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Apocrife.CarAssembly;

namespace Apocrife.CarAssembly.EditorTools
{
    /// <summary>
    /// Создаёт интерфейс станции сборки и сам менеджер сборки - ПРЯМО В
    /// префабе станции.
    ///
    /// ЗАЧЕМ ЭТО НУЖНО:
    /// раньше менеджер, канвас над машиной и экранная панель жили в сцене,
    /// а префаб стенда был чисто визуальной заготовкой (76 мешей днища).
    /// Из-за этого стенд, поставленный в пустую сцену, не умел ничего:
    /// ни этапов, ни призраков, ни установки деталей.
    ///
    /// Теперь станция самодостаточна: ставишь префаб в пустую сцену - и
    /// сразу есть менеджер, сокеты этапов, призраки, коллайдеры и интерфейс.
    ///
    /// НАСТРОЙКИ Взяты из рабочей сцены TestScene, чтобы стенд выглядел
    /// и вёл себя точно так же, как уже настроенная сборка:
    ///  - world-space канвас над машиной: поворот 90 градусов, масштаб
    ///    0.0025, высота 2.2 м, в нём только короткая строка этапа;
    ///  - экранная панель: screen-space overlay, sortingOrder 150,
    ///    список деталей и подсказка "Установить: ...".
    /// </summary>
    public static class CarAssemblyStationUiBuilder
    {
        public const string WorldCanvasName = "CarAssemblyCanvas";
        public const string ScreenCanvasName = "CarAssemblyScreenCanvas";
        public const string InventoryName = "CarAssemblyInventory";

        /// <summary>
        /// Создать (или обновить) менеджера и интерфейс станции внутри корня
        /// префаба. Возвращает текстовый отчёт.
        /// </summary>
        public static string CreateStationUI(GameObject root,
            CarAssemblyPrefabBuilder.StationBuildOptions options, StringBuilder report)
        {
            if (root == null) return "ОШИБКА: не передан корень станции.";

            TMP_FontAsset font = ResolveFont();

            // ---------------------------------------------------------------
            // 1. Менеджер сборки
            // ---------------------------------------------------------------
            CarAssemblyManager manager = root.GetComponent<CarAssemblyManager>();
            if (manager == null) manager = root.AddComponent<CarAssemblyManager>();

            manager.stationId = options.StationId ?? string.Empty;

            // Миграция старого общего сохранения разрешена только явно:
            // новая станция (стенд) обязана начинать сборку с нуля.
            manager.useLegacySaveAsFallback = options.UseLegacySaveFallback;

            manager.showStageCounter = true;
            manager.showGhostsOnStart = false;
            manager.deactivateSocketsOfOtherStages = true;
            manager.saveStateToDisk = true;
            manager.panelVisibleRadius = 10f;
            manager.panelVisibleHysteresis = 0.75f;

            // ---------------------------------------------------------------
            // 2. World-space канвас над машиной
            // ---------------------------------------------------------------
            GameObject worldCanvas = FindOrCreate(root, WorldCanvasName);
            RectTransform worldRect = (RectTransform)worldCanvas.transform;
            worldRect.SetParent(root.transform, false);
            worldRect.anchorMin = new Vector2(0.5f, 0.5f);
            worldRect.anchorMax = new Vector2(0.5f, 0.5f);
            worldRect.pivot = new Vector2(0.5f, 0.5f);
            worldRect.sizeDelta = new Vector2(420f, 250f);
            worldRect.anchoredPosition = new Vector2(0f, 2.2f);
            worldRect.localRotation = Quaternion.Euler(0f, 90f, 0f);
            worldRect.localScale = new Vector3(0.0025f, 0.0025f, 0.01f);

            Canvas worldCanvasComponent = worldCanvas.GetComponent<Canvas>();
            if (worldCanvasComponent == null) worldCanvasComponent = worldCanvas.AddComponent<Canvas>();
            worldCanvasComponent.renderMode = RenderMode.WorldSpace;
            worldCanvasComponent.sortingOrder = 10;

            TextMeshProUGUI stageTitle = CreateLabel(worldRect, "StageTitle", font, 40f,
                TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 95f), new Vector2(400f, 50f), new Color(1f, 0.85f, 0.35f), true);
            stageTitle.text = "Этап 1 / 5";

            // список деталей в мировом канвасе: от 96 до 212 пикселей ниже
            // верхней кромки канваса, по 12 пикселей от краёв
            TextMeshProUGUI partsList = CreateLabel(worldRect, "PartsList", font, 22f,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -154f), new Vector2(-24f, 116f), new Color(0.85f, 0.9f, 1f), false);
            partsList.text = string.Empty;

            TextMeshProUGUI heldItem = CreateLabel(worldRect, "HeldItem", font, 24f,
                TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 27f), new Vector2(-24f, 34f), new Color(0.6f, 0.95f, 1f), false);
            heldItem.text = "В руках: -";

            manager.worldCanvas = worldCanvas;
            manager.stageTitleLabel = stageTitle;
            manager.partsListLabel = partsList;
            manager.heldItemLabel = heldItem;

            // ---------------------------------------------------------------
            // 3. Экранная панель (screen-space overlay)
            // ---------------------------------------------------------------
            GameObject screenCanvas = FindOrCreate(root, ScreenCanvasName);
            RectTransform screenRect = (RectTransform)screenCanvas.transform;
            screenRect.SetParent(root.transform, false);
            screenRect.anchorMin = new Vector2(0f, 0f);
            screenRect.anchorMax = new Vector2(0f, 0f);
            screenRect.pivot = new Vector2(0f, 0f);
            screenRect.sizeDelta = Vector2.zero;
            screenRect.anchoredPosition = Vector2.zero;

            Canvas screenCanvasComponent = screenCanvas.GetComponent<Canvas>();
            if (screenCanvasComponent == null) screenCanvasComponent = screenCanvas.AddComponent<Canvas>();
            screenCanvasComponent.renderMode = RenderMode.ScreenSpaceOverlay;

            // 150 - выше панели инвентаря (100), ниже хотбара (400)
            screenCanvasComponent.sortingOrder = 150;

            CanvasScaler scaler = screenCanvas.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = screenCanvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (screenCanvas.GetComponent<GraphicRaycaster>() == null)
                screenCanvas.AddComponent<GraphicRaycaster>();

            // панель - левый верхний угол экрана
            GameObject panel = FindOrCreate(screenCanvas, "Panel");
            RectTransform panelRect = (RectTransform)panel.transform;
            panelRect.SetParent(screenRect, false);
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(16f, -16f);
            panelRect.sizeDelta = new Vector2(330f, 400f);

            Image panelImage = panel.GetComponent<Image>();
            if (panelImage == null) panelImage = panel.AddComponent<Image>();
            panelImage.color = new Color(0.05f, 0.06f, 0.09f, 0.72f);

            TextMeshProUGUI screenTitle = CreateLabel(panelRect, "Title", font, 20f,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -18f), new Vector2(-24f, 24f), new Color(1f, 0.85f, 0.35f), true);
            screenTitle.text = "Сборка автомобиля";

            TextMeshProUGUI screenStage = CreateLabel(panelRect, "Stage", font, 16f,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -43f), new Vector2(-24f, 22f), Color.white, false);
            screenStage.text = "Этап 1 / 5";

            // список деталей: от 58 до 366 пикселей ниже верхней кромки панели
            TextMeshProUGUI screenList = CreateLabel(panelRect, "PartsList", font, 13f,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -212f), new Vector2(-24f, 308f), new Color(0.85f, 0.9f, 1f), false);
            screenList.text = string.Empty;

            // подсказка: 10..44 пикселя над нижней кромкой панели
            TextMeshProUGUI screenHint = CreateLabel(panelRect, "Hint", font, 16f,
                TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 27f), new Vector2(-24f, 34f), new Color(0.45f, 1f, 0.55f), true);
            screenHint.text = string.Empty;

            manager.screenCanvas = screenCanvas;
            manager.screenStageLabel = screenStage;
            manager.screenPartsListLabel = screenList;
            manager.screenHintLabel = screenHint;

            // ---------------------------------------------------------------
            // 4. Привязка инвентаря
            // ---------------------------------------------------------------
            // Адаптер сам берёт PlayerInventory.Instance (инвентарь в проекте
            // поднимается автоматически при старте сцены), поэтому станция
            // работает в пустой сцене без ручной доводки ссылок.
            GameObject inventory = FindOrCreate(root, InventoryName);
            inventory.transform.SetParent(root.transform, false);
            if (inventory.GetComponent<PlayerInventoryProviderAdapter>() == null)
                inventory.AddComponent<PlayerInventoryProviderAdapter>();

            var adapter = inventory.GetComponent<PlayerInventoryProviderAdapter>();
            adapter.inventory = null;
            adapter.strictlySelectedHotbarSlot = true;
            adapter.autoSelectMatchingSlot = true;
            adapter.onlyItemsWithWorldPrefab = false;

            EditorUtility.SetDirty(manager);

            if (report != null)
            {
                report.AppendLine("Менеджер сборки создан: " + manager.name +
                                   " (stationId = '" + manager.StationId + "')");
                report.AppendLine("Интерфейс станции: " + WorldCanvasName + ", " + ScreenCanvasName);
                report.AppendLine("Привязка инвентаря: " + InventoryName);
            }

            return "OK";
        }

        // ------------------------------------------------------------------ вспомогательные

        private static GameObject FindOrCreate(GameObject parent, string name)
        {
            Transform existing = parent.transform.Find(name);
            if (existing != null) return existing.gameObject;

            return new GameObject(name, typeof(RectTransform));
        }

        /// <summary>
        /// Создать TMP-текст с заданными якорями, смещением и размером.
        /// </summary>
        private static TextMeshProUGUI CreateLabel(RectTransform parent, string name,
            TMP_FontAsset font, float fontSize, TextAlignmentOptions alignment,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 size,
            Color color, bool bold)
        {
            Transform existing = parent.Find(name);
            GameObject go = existing != null ? existing.gameObject
                                             : new GameObject(name, typeof(RectTransform));

            go.layer = parent.gameObject.layer;

            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;

            TextMeshProUGUI label = go.GetComponent<TextMeshProUGUI>();
            if (label == null) label = go.AddComponent<TextMeshProUGUI>();

            if (font != null) label.font = font;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.color = color;
            label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;

            return label;
        }

        /// <summary>
        /// Шрифт интерфейса: берём шрифт по умолчанию TMP (тот же, что у
        /// остального интерфейса проекта).
        /// </summary>
        private static TMP_FontAsset ResolveFont()
        {
            if (TMP_Settings.defaultFontAsset != null) return TMP_Settings.defaultFontAsset;

            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        }
    }
}
