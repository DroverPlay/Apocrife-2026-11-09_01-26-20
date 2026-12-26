using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Apocrife.Inventory;
using Apocrife.Crafting;

namespace Apocrife.Dev
{
    /// <summary>
    /// Простое дев-меню на F11. UI собирается кодом в рантайме — префаб и правка сцены не нужны.
    ///
    /// Инструменты под конкретную работу с инвентарём/крафтом:
    ///  - выдать сырьё, полуфабрикаты, детали машины;
    ///  - очистить инвентарь;
    ///  - телепорт к машине;
    ///  - показать позицию игрока и FPS.
    /// </summary>
    [DisallowMultipleComponent]
    public class DevMenu : MonoBehaviour
    {
        public static DevMenu Instance { get; private set; }

        /// <summary>Открыто ли дев-меню прямо сейчас (блокирует взаимодействие по прицелу).</summary>
        public static bool AnyOpen
        {
            get { return Instance != null && Instance._isOpen; }
        }

        [Header("Клавиша")]
        public KeyCode toggleKey = KeyCode.F11;

        [Header("Настройки выдачи")]
        public int materialAmount = 50;
        public int semiProductAmount = 10;

        [Header("Что выдавать")]
        public string[] materials =
        {
            "mat_metal", "mat_wood", "mat_glass", "mat_rubber", "mat_plastic",
            "mat_bolt", "mat_copper"
        };

        public string[] semiProducts =
        {
            "semi_brake_caliper",
            "semi_brake_disc",
            "semi_cabin_shell",
            "semi_control_arm",
            "semi_exhaust_pipe",
            "semi_glass_pane",
            "semi_lens",
            "semi_metal_frame",
            "semi_metal_plate",
            "semi_metal_rod",
            "semi_molded_plastic",
            "semi_rubber_hose",
            "semi_soft_goods",
            "semi_spring",
            "semi_subframe",
            "semi_swaybar",
            "semi_wiring",
        };

        private Canvas _canvas;
        private GameObject _panel;
        private TextMeshProUGUI _statusLabel;
        private readonly List<Button> _buttons = new List<Button>();

        private bool _isOpen;
        private float _fpsTimer;
        private CursorLockMode _prevLockMode = CursorLockMode.None;
        private bool _prevCursorVisible = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("DevMenu");
            DontDestroyOnLoad(go);
            go.AddComponent<DevMenu>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            BuildUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Input.GetKeyDown(toggleKey))
                Toggle();

            if (!_isOpen) return;

            // пока дев-меню открыто, курсор всегда свободен
            // (в главном меню он нужен, а в игре может быть сброшен другим UI)
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer >= 0.5f)
            {
                _fpsTimer = 0f;
                UpdateStatus();
            }
        }

        // ------------------------------------------------------------------ интерфейс

        private void BuildUI()
        {
            _canvas = CreateCanvas();

            _panel = CreateUIObject("Panel", _canvas.transform);
            RectTransform panelRect = _panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(460f, 840f);
            panelRect.anchoredPosition = Vector2.zero;

            Image panelImage = _panel.AddComponent<Image>();
            panelImage.color = new Color(0.07f, 0.08f, 0.1f, 0.95f);

            GameObject title = CreateText("Title", _panel.transform, "DEV MENU  (F11)", 24, TextAlignmentOptions.Left);
            RectTransform titleRect = title.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(0f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.anchoredPosition = new Vector2(24f, -20f);
            titleRect.sizeDelta = new Vector2(360f, 34f);

            GameObject status = CreateText("Status", _panel.transform, "", 17, TextAlignmentOptions.TopLeft);
            RectTransform statusRect = status.GetComponent<RectTransform>();
            statusRect.anchorMin = new Vector2(0f, 1f);
            statusRect.anchorMax = new Vector2(0f, 1f);
            statusRect.pivot = new Vector2(0f, 1f);
            statusRect.anchoredPosition = new Vector2(24f, -58f);
            statusRect.sizeDelta = new Vector2(372f, 70f);
            _statusLabel = status.GetComponent<TextMeshProUGUI>();
            _statusLabel.color = new Color(0.65f, 0.8f, 0.7f, 1f);

            // список кнопок
            GameObject list = CreateUIObject("Buttons", _panel.transform);
            RectTransform listRect = list.GetComponent<RectTransform>();
            listRect.anchorMin = new Vector2(0f, 1f);
            listRect.anchorMax = new Vector2(0f, 1f);
            listRect.pivot = new Vector2(0f, 1f);
            listRect.anchoredPosition = new Vector2(20f, -134f);
            listRect.sizeDelta = new Vector2(420f, 690f);

            VerticalLayoutGroup layout = list.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(4, 4, 4, 4);

            AddButton(list.transform, "Выдать сырьё x" + materialAmount, GiveMaterials);
            AddButton(list.transform, "Выдать полуфабрикаты x" + semiProductAmount, GiveSemiProducts);
            AddButton(list.transform, "Выдать модули машины", GiveAllParts);
            AddButton(list.transform, "Выдать верстак", GiveWorkbench);
            AddButton(list.transform, "Заполнить инвентарь", FillInventory);
            AddButton(list.transform, "Очистить инвентарь", ClearInventory);
            AddButton(list.transform, "Телепорт к машине", TeleportToCar);
            AddButton(list.transform, "Телепорт к верстаку", TeleportToWorkbench);
            AddButton(list.transform, "Телепорт в данж", TeleportToDungeon);
            AddButton(list.transform, "Телепорт в Game2", TeleportToGame2);
            AddButton(list.transform, "Открыть верстак", OpenCraftingWindow);
            AddButton(list.transform, "Сбросить уровень верстака", ResetWorkbenchLevel);
            AddButton(list.transform, "Руки: камера / в руке", ToggleHandViewMode);
            AddButton(list.transform, "Положить деталь в мир", SpawnWorldItem);
            AddButton(list.transform, "Позиция игрока", LogPlayerPosition);
            AddButton(list.transform, "Закрыть", Close);

            _panel.SetActive(false);
        }

        private static Canvas CreateCanvas()
        {
            GameObject canvasGo = new GameObject("DevMenuCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.layer = LayerMask.NameToLayer("UI");

            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            DontDestroyOnLoad(canvasGo);
            return canvas;
        }

        private void AddButton(Transform parent, string label, UnityEngine.Events.UnityAction action)
        {
            GameObject buttonGo = CreateUIObject("Button_" + label, parent);
            RectTransform rect = buttonGo.GetComponent<RectTransform>();

            Image image = buttonGo.AddComponent<Image>();
            image.color = new Color(0.16f, 0.18f, 0.22f, 1f);

            Button button = buttonGo.AddComponent<Button>();
            button.targetGraphic = image;

            LayoutElement element = buttonGo.AddComponent<LayoutElement>();
            element.preferredHeight = 34f;
            element.minHeight = 34f;

            GameObject text = CreateText("Label", buttonGo.transform, label, 18, TextAlignmentOptions.Left);
            RectTransform textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14f, 0f);
            textRect.offsetMax = new Vector2(-10f, 0f);

            button.onClick.AddListener(action);
            _buttons.Add(button);
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject CreateText(string name, Transform parent, string text, int size, TextAlignmentOptions align)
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

            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font != null) tmp.font = font;

            return go;
        }

        // ------------------------------------------------------------------ открытие

        public void Toggle()
        {
            if (_isOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (_isOpen) return;

            // не открываемся поверх инвентаря или окна крафта
            if (Apocrife.Inventory.InventoryUI.AnyOpen) return;
            if (Apocrife.Crafting.CraftingUI.AnyOpen) return;

            _isOpen = true;
            if (_panel != null) _panel.SetActive(true);

            // запоминаем состояние курсора: в главном меню он должен остаться видимым,
            // а в игровой сцене — заблокированным. При закрытии возвращаем как было.
            _prevLockMode = Cursor.lockState;
            _prevCursorVisible = Cursor.visible;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            SetPlayerControl(false);
            UpdateStatus();
        }

        public void Close()
        {
            if (!_isOpen) return;

            _isOpen = false;
            if (_panel != null) _panel.SetActive(false);

            // если открыто другое окно (инвентарь или верстак), курсор должен остаться
            // свободным - иначе клики по его кнопкам уходят в центр экрана
            bool otherUiOpen = Apocrife.Inventory.InventoryUI.AnyOpen || Apocrife.Crafting.CraftingUI.AnyOpen;

            if (!otherUiOpen)
            {
                Cursor.lockState = _prevLockMode;
                Cursor.visible = _prevCursorVisible;
            }

            SetPlayerControl(true);
        }

        private static void SetPlayerControl(bool enabled)
        {
            Muryotaisu.MuryotaisuController player = FindObjectOfType<Muryotaisu.MuryotaisuController>();
            if (player != null) player.enabled = enabled;

            Muryotaisu.CameraController cam = FindObjectOfType<Muryotaisu.CameraController>();
            if (cam != null) cam.enabled = enabled;
        }

        // ------------------------------------------------------------------ команды

        private void GiveMaterials()
        {
            int given = 0;
            for (int i = 0; i < materials.Length; i++)
                given += Give(materials[i], materialAmount);

            Log("Выдано сырьё: " + given + " шт");
        }

        private void GiveSemiProducts()
        {
            int given = 0;
            for (int i = 0; i < semiProducts.Length; i++)
                given += Give(semiProducts[i], semiProductAmount);

            Log("Выдано полуфабрикатов: " + given + " шт");
        }

        private void GiveAllParts()
        {
            int given = 0;
            ItemDefinition[] all = ItemRegistry.All;

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || all[i].category != ItemCategory.Part) continue;
                given += Give(all[i].SafeId, 1);
            }

            Log("Выдано деталей: " + given + " шт");
        }

        private void GiveWorkbench()
        {
            Log("Верстак: " + Give("tool_workbench", 1) + " шт");
        }

        private void FillInventory()
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null)
            {
                Log("Инвентарь не найден");
                return;
            }

            ItemDefinition[] all = ItemRegistry.All;
            int given = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (all[i].category == ItemCategory.Part) continue;
                given += Give(all[i].SafeId, all[i].maxStack > 1 ? 10 : 1);
            }

            Log("Заполнено: " + given + " шт");
        }

        private void ClearInventory()
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null)
            {
                Log("Инвентарь не найден");
                return;
            }

            inv.ClearAll();
            inv.SaveToDisk();
            Log("Инвентарь очищен");
        }

        private void TeleportToCar()
        {
            Transform car = FindCar();
            if (car == null)
            {
                Log("Машина в сцене не найдена");
                return;
            }

            Transform player = FindPlayerTransform();
            if (player == null)
            {
                Log("Игрок не найден");
                return;
            }

            Vector3 target = car.position + car.forward * 4f + car.right * 2f;
            player.position = target;
            player.rotation = Quaternion.LookRotation(car.position - target);

            Log("Телепорт к машине: " + car.name);
        }

        private void TeleportToDungeon()
        {
            const string sceneName = "Dungeon";
            if (!IsSceneInBuild(sceneName))
            {
                Log("Сцена Dungeon не добавлена в Build Settings");
                return;
            }

            if (SceneManager.GetActiveScene().name != "Dungeon")
                Apocrife.Interaction.DungeonRunState.Instance.CaptureEntryPoint();

            Close();
            if (OnlineSession.IsOnline)
            {
                OnlineWorldSync.RequestSceneChange(sceneName, string.Empty);
                return;
            }
            SceneManager.LoadScene(sceneName);
        }

        private void TeleportToGame2()
        {
            const string sceneName = "Game2";
            if (!IsSceneInBuild(sceneName))
            {
                Log("Сцена Game2 не добавлена в Build Settings");
                return;
            }

            Close();
            if (OnlineSession.IsOnline)
            {
                OnlineWorldSync.RequestSceneChange(sceneName, string.Empty);
                return;
            }
            SceneManager.LoadScene(sceneName);
        }

        private static bool IsSceneInBuild(string sceneName)
        {
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == sceneName)
                    return true;
            }
            return false;
        }

        private void LogPlayerPosition()
        {
            Transform player = FindPlayerTransform();
            if (player == null)
            {
                Log("Игрок не найден");
                return;
            }

            Log(string.Format("Позиция: {0}", player.position));
        }

        private void TeleportToWorkbench()
        {
            CraftingStation station = FindStation();
            if (station == null)
            {
                Log("Верстак в сцене не найден");
                return;
            }

            Transform player = FindPlayerTransform();
            if (player == null)
            {
                Log("Игрок не найден");
                return;
            }

            // встаём перед верстаком (передняя сторона — минус forward)
            Vector3 target = station.InteractionPoint - station.transform.forward * 1.7f;
            player.position = target;
            player.rotation = Quaternion.LookRotation(station.transform.position - target);

            Log("Телепорт к верстаку: " + station.name);
        }

        private static CraftingStation FindStation()
        {
            IList<CraftingStation> stations = CraftingStation.All;
            for (int i = 0; i < stations.Count; i++)
            {
                if (stations[i] != null) return stations[i];
            }
            return null;
        }

        /// <summary>Открыть окно крафта напрямую (без подхода к верстаку).</summary>
        private void OpenCraftingWindow()
        {
            CraftingStation station = FindStation();
            if (station == null)
            {
                Log("Верстак в сцене не найден");
                return;
            }

            CraftingManager manager = CraftingManager.Instance;
            if (manager == null)
            {
                Log("Менеджер крафта не найден");
                return;
            }

            manager.OpenUI(station);
            Log("Окно крафта открыто: " + station.name);
        }

        /// <summary>Сбросить уровень верстака до 1-го (для проверки цепочки улучшений).</summary>
        private void ResetWorkbenchLevel()
        {
            CraftingStation station = FindStation();
            if (station == null)
            {
                Log("Верстак в сцене не найден");
                return;
            }

            station.SetLevel(1);
            Log("Уровень верстака сброшен: " + station.level);
        }

        /// <summary>Переключить, как показывается предмет в руках.</summary>
        private void ToggleHandViewMode()
        {
            Apocrife.Player.HandViewModel model = Apocrife.Player.HandViewModel.Instance;
            if (model == null)
            {
                Log("Показ предмета в руках не найден");
                return;
            }

            model.ToggleMode();
            Log("Предмет в руках: " +
                (model.mode == Apocrife.Player.HandViewModel.ViewMode.Camera ? "перед камерой" : "в руке персонажа"));
        }

        /// <summary>Найти кость по имени (рекурсивно).</summary>
        private static Transform FindBone(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindBone(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>
        /// Положить деталь в мир перед камерой - чтобы проверить перетаскивание
        /// предметов, лежащих на земле.
        /// </summary>
        private void SpawnWorldItem()        {
            ItemDefinition def = ItemRegistry.Get("part_Door_FL");
            if (def == null)
            {
                Log("Деталь для теста не найдена");
                return;
            }

            Camera cam = Apocrife.Player.HandViewModel.FindRenderCamera();
            if (cam == null)
            {
                Log("Камера не найдена");
                return;
            }

            Vector3 pos = cam.transform.position + cam.transform.forward * 2.2f;
            Quaternion rot = Quaternion.LookRotation(cam.transform.forward, Vector3.up);

            ItemPickup pickup = ItemPickup.Spawn(def, 1, pos, rot);
            if (pickup == null)
            {
                Log("Не удалось создать предмет в мире");
                return;
            }

            // кладём на землю, если она есть под точкой
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out hit, 20f))
                pickup.transform.position = hit.point + Vector3.up * 0.05f;

            Log("Деталь в мире: " + def.DisplayName + " (" + pickup.transform.position.ToString("F1") + ")");
        }

        // ------------------------------------------------------------------ утилиты

        private static int Give(string itemId, int amount)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return 0;

            ItemDefinition def = ItemRegistry.Get(itemId);
            if (def == null) return 0;

            return amount - inv.TryAdd(def, amount);
        }

        private static Transform FindPlayerTransform()
        {
            // сначала реальный контроллер персонажа: PlayerInventory живёт на отдельном
            // служебном объекте и не совпадает с позицией игрока
            return Apocrife.Core.PlayerLookup.Find();
        }

        private static Transform FindCar()
        {
            GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform found = FindByName(roots[i].transform, "WRX_Car");
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindByName(Transform t, string token)
        {
            if (t.name.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0) return t;

            for (int i = 0; i < t.childCount; i++)
            {
                Transform found = FindByName(t.GetChild(i), token);
                if (found != null) return found;
            }

            return null;
        }

        private void Log(string message)
        {
            Debug.Log("[DevMenu] " + message);
            UpdateStatus(message);
        }

        private void UpdateStatus(string message = null)
        {
            if (_statusLabel == null) return;

            Transform player = FindPlayerTransform();
            Vector3 pos = player != null ? player.position : Vector3.zero;

            string base_text = string.Format("FPS {0:0}\nИгрок: {1}\nИнвентарь: {2} предметов",
                1f / Mathf.Max(0.0001f, Time.smoothDeltaTime),
                pos,
                PlayerInventory.Instance != null ? PlayerInventory.Instance.Slots.Length : 0);

            _statusLabel.text = string.IsNullOrEmpty(message)
                ? base_text
                : message + "\n" + base_text;
        }
    }
}
