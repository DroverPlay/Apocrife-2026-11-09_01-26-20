using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Apocrife.CarAssembly;

namespace Apocrife.CarAssembly.EditorTools
{
    /// <summary>
    /// Создаёт компактную экранную панель сборки автомобиля.
    ///
    /// ЗАЧЕМ
    /// -----
    /// Раньше подробный список деталей жил в world-space канвасе над машиной.
    /// На 5-м этапе там 14 позиций, и текст занимал весь экран и закрывал
    /// машину (см. скриншот пользователя).
    ///
    /// Теперь:
    ///  - world-space канвас над машиной - ТОЛЬКО короткая строка этапа
    ///    ("Этап 5 / 5"), сам канвас уменьшен в 4 раза;
    ///  - подробный список деталей - в компактной панели в углу экрана
    ///    (screen-space canvas, мелкий шрифт);
    ///  - там же подсказка "Установить: Колесо (слот 6)".
    ///
    /// Запуск: меню "Apocrife / CarAssembly / Создать экранную панель"
    /// или Apocrife.CarAssembly.EditorTools.CarAssemblyScreenPanelBuilder.Build()
    /// </summary>
    public static class CarAssemblyScreenPanelBuilder
    {
        private const string PanelName = "CarAssemblyScreenPanel";
        private const string CanvasName = "CarAssemblyScreenCanvas";
        private const string WorldCanvasScale = "0.0025";

        [MenuItem("Apocrife/CarAssembly/Создать экранную панель")]
        public static void BuildMenu()
        {
            string report = Build();
            Debug.Log(report);
        }

        /// <summary>
        /// Создать (или обновить) экранную панель и подключить её к менеджеру.
        /// Возвращает текстовый отчёт.
        /// </summary>
        public static string Build()
        {
            var report = new StringBuilder();

            CarAssemblyManager manager = FindManager();
            if (manager == null)
            {
                report.AppendLine("ОШИБКА: в открытой сцене не найден CarAssemblyManager.");
                return report.ToString();
            }

            TMP_FontAsset font = FindFont(manager);

            // 1. канвас
            GameObject canvasGo = GameObject.Find(CanvasName);
            if (canvasGo == null)
            {
                canvasGo = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas),
                                           typeof(CanvasScaler), typeof(GraphicRaycaster));
            }

            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 150 - выше панели инвентаря (100), ниже хотбара (400)
            canvas.sortingOrder = 150;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            RectTransform canvasRect = (RectTransform)canvasGo.transform;

            // 2. панель - левый верхний угол экрана
            Transform panelTransform = canvasGo.transform.Find("Panel");
            GameObject panelGo = panelTransform != null ? panelTransform.gameObject : null;
            if (panelGo == null) panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));

            RectTransform panelRect = (RectTransform)panelGo.transform;
            panelRect.SetParent(canvasRect, false);
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(16f, -16f);
            panelRect.sizeDelta = new Vector2(330f, 400f);

            Image panelImage = panelGo.GetComponent<Image>();
            panelImage.color = new Color(0.05f, 0.06f, 0.09f, 0.72f);

            // 3. тексты
            // Раскладка: якоря по верхней/нижней кромке панели,
            // смещения - в пикселях от кромки.
            TextMeshProUGUI title = CreateLabel(panelRect, "Title", font, 20f,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(12f, -30f), new Vector2(-12f, -6f));
            title.text = "Сборка автомобиля";
            title.fontStyle = FontStyles.Bold;
            title.color = new Color(1f, 0.85f, 0.35f);

            TextMeshProUGUI stage = CreateLabel(panelRect, "Stage", font, 16f,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(12f, -54f), new Vector2(-12f, -32f));
            stage.text = "Этап 1 / 5";

            // Список деталей: одна строка на каждый сокет этапа.
            // На 5-м этапе это 14 позиций - место зарезервировано с запасом
            // (308 px при шрифте 13), чтобы текст не вылезал за панель.
            TextMeshProUGUI list = CreateLabel(panelRect, "PartsList", font, 13f,
                TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(12f, -366f), new Vector2(-12f, -58f));
            list.text = string.Empty;
            list.color = new Color(0.85f, 0.9f, 1f);

            TextMeshProUGUI hint = CreateLabel(panelRect, "Hint", font, 16f,
                TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(12f, 10f), new Vector2(-12f, 44f));
            hint.text = string.Empty;
            hint.fontStyle = FontStyles.Bold;
            hint.color = new Color(0.45f, 1f, 0.55f);
            hint.enableWordWrapping = false;

            // 4. подключаем к менеджеру
            manager.screenCanvas = canvasGo;
            manager.screenStageLabel = stage;
            manager.screenPartsListLabel = list;
            manager.screenHintLabel = hint;

            EditorUtility.SetDirty(manager);

            // 5. уменьшаем world-space канвас над машиной:
            //    в нём остаётся только короткая строка этапа
            ShrinkWorldCanvas(manager);

            // 6. сохраняем сцену
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            EditorSceneManager.SaveScene(manager.gameObject.scene);

            report.AppendLine("Экранная панель создана: " + canvasGo.name);
            report.AppendLine("  список деталей: " + list.name + " (шрифт " + list.fontSize + ")");
            report.AppendLine("  подсказка: " + hint.name + " (шрифт " + hint.fontSize + ")");
            report.AppendLine("  world-space канвас уменьшен: " + WorldCanvasScale);
            report.AppendLine("Сцена сохранена: " + manager.gameObject.scene.path);

            return report.ToString();
        }

        // ------------------------------------------------------------------ вспомогательные

        private static CarAssemblyManager FindManager()
        {
            CarAssemblyManager[] all = Object.FindObjectsOfType<CarAssemblyManager>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].gameObject.scene.IsValid()) return all[i];
            return null;
        }

        /// <summary>
        /// Шрифт берём у уже существующего TMP-текста в сцене,
        /// чтобы новая панель выглядела так же, как остальной интерфейс.
        /// </summary>
        private static TMP_FontAsset FindFont(CarAssemblyManager manager)
        {
            TextMeshProUGUI[] texts = Object.FindObjectsOfType<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] == null) continue;
                if (texts[i].font == null) continue;
                return texts[i].font;
            }

            if (manager != null && manager.stageTitleLabel != null && manager.stageTitleLabel.font != null)
                return manager.stageTitleLabel.font;

            return TMP_Settings.defaultFontAsset;
        }

        private static TextMeshProUGUI CreateLabel(RectTransform parent, string name, TMP_FontAsset font,
            float fontSize, TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            Transform existing = parent.Find(name);
            GameObject go;
            if (existing != null) go = existing.gameObject;
            else go = new GameObject(name, typeof(RectTransform));

            go.layer = parent.gameObject.layer;

            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            TextMeshProUGUI label = go.GetComponent<TextMeshProUGUI>();
            if (label == null) label = go.AddComponent<TextMeshProUGUI>();

            if (font != null) label.font = font;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;

            return label;
        }

        /// <summary>
        /// World-space канвас над машиной: оставляем только короткую строку
        /// этапа и уменьшаем сам канвас, чтобы текст не закрывал машину.
        /// </summary>
        private static void ShrinkWorldCanvas(CarAssemblyManager manager)
        {
            if (manager.worldCanvas == null) return;

            Vector3 scale = manager.worldCanvas.transform.localScale;
            scale.x = 0.0025f;
            scale.y = 0.0025f;
            manager.worldCanvas.transform.localScale = scale;

            if (manager.stageTitleLabel != null)
            {
                manager.stageTitleLabel.fontSize = 40f;
                manager.stageTitleLabel.alignment = TextAlignmentOptions.Center;
                manager.stageTitleLabel.enableWordWrapping = false;
                manager.stageTitleLabel.overflowMode = TextOverflowModes.Overflow;
            }

            if (manager.partsListLabel != null)
            {
                manager.partsListLabel.fontSize = 22f;
                manager.partsListLabel.enableWordWrapping = false;
            }

            if (manager.heldItemLabel != null)
            {
                manager.heldItemLabel.fontSize = 24f;
                manager.heldItemLabel.enableWordWrapping = false;
            }
        }
    }
}
