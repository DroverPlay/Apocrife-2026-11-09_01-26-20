using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using Apocrife.Interaction;
using Apocrife.UI;
using UnityEngine.SceneManagement;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Окно сундука: 5 слотов сундука + инвентарь игрока.
    /// Собирается кодом в рантайме (по аналогии с InteractionUI), без префабов и правок сцен.
    /// Поддерживает клик и drag-and-drop:
    ///  - перетаскивание из инвентаря игрока в слот сундука (и обратно);
    ///  - перестановка/объединение внутри игрока или внутри сундука;
    ///  - ЛКМ по слоту — быстрый перенос всего стека;
    ///  - E — закрыть окно и опустить крышку.
    /// </summary>
    public class ChestUI : MonoBehaviour
    {
        public static bool AnyOpen { get; private set; }
        public static DungeonChest CurrentChest { get; private set; }
        public static ChestUI Instance { get; private set; }

        private Canvas _canvas;
        private RectTransform _canvasRect;
        private GameObject _panel;
        private readonly ChestSlotView[] _chestViews = new ChestSlotView[DungeonChest.SlotCount];
        private readonly ChestSlotView[] _playerViews = new ChestSlotView[PlayerInventory.TotalSlots];

        private Image _dragGhost;
        private RectTransform _dragGhostRect;
        private TextMeshProUGUI _dragGhostCount;
        private CanvasGroup _dragGhostGroup;

        private bool _built;
        private int _openedFrame = -1;
        private PlayerInventory _boundInventory;

        private bool _dragging;
        private bool _dragSourceIsChest;
        private int _dragSourceIndex = -1;
        private ChestSlotView _dragSourceView;

        public static bool IsOpenFor(DungeonChest chest)
        {
            return AnyOpen && CurrentChest == chest;
        }

        public static void Open(DungeonChest chest)
        {
            if (chest == null) return;
            EnsureInstance();
            Instance.OpenInternal(chest);
        }

        public static void CloseIfCurrent(DungeonChest chest)
        {
            if (Instance != null && CurrentChest == chest)
                Instance.CloseInternal(false);
        }

        private static void EnsureInstance()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("ChestUI");
            UnityEngine.Object.DontDestroyOnLoad(go);
            Instance = go.AddComponent<ChestUI>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Build();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (AnyOpen)
            {
                AnyOpen = false;
                CurrentChest = null;
                RestoreCursor();
            }
            UnbindInventory();
        }

        private void Update()
        {
            if (!AnyOpen) return;
            if (Time.frameCount <= _openedFrame) return;

            if (Input.GetKeyDown(KeyCode.E))
            {
                CancelDrag();
                CloseInternal(true);
                return;
            }

            if (CurrentChest == null)
            {
                CancelDrag();
                CloseInternal(false);
            }
        }

        private void OpenInternal(DungeonChest chest)
        {
            Build();
            if (CurrentChest != null && CurrentChest != chest)
                CurrentChest.SetClosedFromUI();

            CurrentChest = chest;
            AnyOpen = true;
            _openedFrame = Time.frameCount;

            if (_canvas != null) _canvas.gameObject.SetActive(true);
            BindInventory();
            RefreshAll();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseInternal(bool closeChest)
        {
            CancelDrag();
            if (closeChest && CurrentChest != null) CurrentChest.SetClosedFromUI();

            CurrentChest = null;
            AnyOpen = false;
            if (_canvas != null) _canvas.gameObject.SetActive(false);
            UnbindInventory();
            RestoreCursor();
        }

        private void RestoreCursor()
        {
            try { SceneCursorState.Apply(SceneManager.GetActiveScene()); }
            catch { }
        }

        private void BindInventory()
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (_boundInventory == inv) return;
            UnbindInventory();
            _boundInventory = inv;
            if (_boundInventory != null) _boundInventory.OnChanged += OnInventoryChanged;
        }

        private void UnbindInventory()
        {
            if (_boundInventory != null)
            {
                _boundInventory.OnChanged -= OnInventoryChanged;
                _boundInventory = null;
            }
        }

        private void OnInventoryChanged()
        {
            if (AnyOpen) RefreshAll();
        }

        // ------------------------------------------------------------------ клики и drag-and-drop

        public void OnSlotClick(bool fromChest, int index)
        {
            if (_dragging) return;
            if (CurrentChest == null || PlayerInventory.Instance == null) return;

            if (fromChest)
            {
                ItemStack stack = CurrentChest.GetSlot(index);
                if (stack == null || stack.IsEmpty) return;

                ItemStack taken = CurrentChest.TakeAllFromSlot(index);
                if (taken == null || taken.IsEmpty) return;

                int left = PlayerInventory.Instance.TryAdd(taken.definition, taken.count);
                if (left > 0) CurrentChest.TryAddItem(taken.definition, left);
            }
            else
            {
                ItemStack stack = PlayerInventory.Instance.GetStack(index);
                if (stack == null || stack.IsEmpty) return;

                ItemStack taken = PlayerInventory.Instance.TakeAll(index);
                if (taken == null || taken.IsEmpty) return;

                int left = CurrentChest.TryAddItem(taken.definition, taken.count);
                if (left > 0) PlayerInventory.Instance.TryAdd(taken.definition, left);
            }

            RefreshAll();
        }

        public bool BeginDrag(bool isChest, int index, PointerEventData eventData)
        {
            if (CurrentChest == null) return false;

            ItemStack stack;
            if (isChest)
            {
                stack = CurrentChest.GetSlot(index);
            }
            else
            {
                PlayerInventory inv = PlayerInventory.Instance;
                stack = inv != null ? inv.GetStack(index) : null;
            }

            if (stack == null || stack.IsEmpty) return false;

            _dragging = true;
            _dragSourceIsChest = isChest;
            _dragSourceIndex = index;
            _dragSourceView = isChest ? _chestViews[index] : _playerViews[index];
            if (_dragSourceView != null) _dragSourceView.SetDragSource(true);

            ShowDragGhost(stack);
            UpdateDrag(eventData);
            return true;
        }

        public void UpdateDrag(PointerEventData eventData)
        {
            if (!_dragging || _dragGhostRect == null || _canvasRect == null) return;

            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _canvasRect, eventData.position, eventData.pressEventCamera, out local))
            {
                _dragGhostRect.anchoredPosition = local;
            }
        }

        public void EndDrag(PointerEventData eventData)
        {
            if (!_dragging) return;
            CleanupDragVisual();
            RefreshAll();
        }

        public void DropOn(bool targetIsChest, int targetIndex)
        {
            if (!_dragging || CurrentChest == null) return;

            bool sourceIsChest = _dragSourceIsChest;
            int sourceIndex = _dragSourceIndex;

            CleanupDragVisual();

            if (!sourceIsChest && targetIsChest)
                TransferPlayerToChest(sourceIndex, targetIndex);
            else if (sourceIsChest && !targetIsChest)
                TransferChestToPlayer(sourceIndex, targetIndex);
            else if (!sourceIsChest && !targetIsChest)
            {
                if (sourceIndex != targetIndex && PlayerInventory.Instance != null)
                    PlayerInventory.Instance.MoveOrMerge(sourceIndex, targetIndex);
            }
            else if (sourceIsChest && targetIsChest)
            {
                if (sourceIndex != targetIndex)
                    CurrentChest.MoveOrMerge(sourceIndex, targetIndex);
            }

            RefreshAll();
        }

        public void SetSlotHover(bool isChest, int index, bool hover)
        {
            if (!_dragging) return;
            ChestSlotView view = isChest ? _chestViews[index] : _playerViews[index];
            if (view != null) view.SetDropHighlight(hover);
        }

        private void CancelDrag()
        {
            if (!_dragging) return;
            CleanupDragVisual();
            if (AnyOpen) RefreshAll();
        }

        private void CleanupDragVisual()
        {
            if (_dragSourceView != null) _dragSourceView.SetDragSource(false);
            if (_dragGhost != null) _dragGhost.gameObject.SetActive(false);
            _dragging = false;
            _dragSourceView = null;
            _dragSourceIndex = -1;
            _dragSourceIsChest = false;
        }

        private void TransferPlayerToChest(int playerIndex, int chestIndex)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null || CurrentChest == null) return;

            ItemStack taken = inv.TakeAll(playerIndex);
            if (taken == null || taken.IsEmpty) return;

            int left = CurrentChest.AddToSlot(chestIndex, taken.definition, taken.count);
            if (left > 0) left = CurrentChest.TryAddItem(taken.definition, left);
            if (left > 0) inv.TryAdd(taken.definition, left);
        }

        private void TransferChestToPlayer(int chestIndex, int playerIndex)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null || CurrentChest == null) return;

            ItemStack taken = CurrentChest.TakeAllFromSlot(chestIndex);
            if (taken == null || taken.IsEmpty) return;

            ItemStack target = inv.GetStack(playerIndex);
            int maxStack = Mathf.Max(1, taken.definition.maxStack);
            int move = 0;

            if (target == null || target.IsEmpty)
                move = Mathf.Min(maxStack, taken.count);
            else if (target.CanStack(taken.definition))
                move = Mathf.Min(target.Space, taken.count);

            if (move > 0)
            {
                bool ok = inv.TryAddAt(playerIndex, taken.definition, move);
                if (!ok)
                {
                    CurrentChest.AddToSlot(chestIndex, taken.definition, taken.count);
                    return;
                }

                int rest = taken.count - move;
                if (rest > 0) CurrentChest.AddToSlot(chestIndex, taken.definition, rest);
            }
            else
            {
                // Целевой слот занят другим предметом — кладём в любой свободный слот инвентаря.
                int left = inv.TryAdd(taken.definition, taken.count);
                if (left > 0) CurrentChest.AddToSlot(chestIndex, taken.definition, left);
            }
        }

        private void RefreshAll()
        {
            for (int i = 0; i < DungeonChest.SlotCount; i++)
            {
                ItemStack s = CurrentChest != null ? CurrentChest.GetSlot(i) : null;
                RefreshSlot(_chestViews[i], s);
            }

            PlayerInventory inv = PlayerInventory.Instance;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                ItemStack s = inv != null ? inv.GetStack(i) : null;
                RefreshSlot(_playerViews[i], s);
            }
        }

        private static void RefreshSlot(ChestSlotView view, ItemStack stack)
        {
            if (view == null) return;

            bool hasItem = stack != null && !stack.IsEmpty;

            if (view.background != null)
            {
                view.background.color = hasItem
                    ? new Color(0.22f, 0.23f, 0.26f, 0.95f)
                    : new Color(0.13f, 0.14f, 0.16f, 0.75f);
            }

            if (view.icon != null)
            {
                if (hasItem && stack.definition != null && stack.definition.icon != null)
                {
                    view.icon.sprite = stack.definition.icon;
                    view.icon.enabled = true;
                    view.icon.color = Color.white;
                }
                else
                {
                    view.icon.sprite = null;
                    view.icon.enabled = false;
                }
            }

            if (view.countLabel != null)
            {
                if (hasItem && stack.count > 1)
                {
                    view.countLabel.text = stack.count.ToString();
                    view.countLabel.enabled = true;
                }
                else
                {
                    view.countLabel.text = "";
                    view.countLabel.enabled = false;
                }
            }
        }

        private void ShowDragGhost(ItemStack stack)
        {
            if (_dragGhost == null) return;
            _dragGhost.gameObject.SetActive(true);

            if (stack != null && stack.definition != null && stack.definition.icon != null)
            {
                _dragGhost.sprite = stack.definition.icon;
                _dragGhost.color = new Color(1f, 1f, 1f, 0.9f);
            }
            else
            {
                _dragGhost.sprite = null;
                _dragGhost.color = new Color(1f, 1f, 1f, 0.35f);
            }

            if (_dragGhostCount != null)
                _dragGhostCount.text = stack != null && stack.count > 1 ? stack.count.ToString() : "";
        }

        // ------------------------------------------------------------------ сборка UI

        private void Build()
        {
            if (_built && _canvas != null) return;
            _built = true;

            EnsureEventSystem();

            GameObject canvasGo = new GameObject("ChestCanvas", typeof(RectTransform));
            canvasGo.layer = LayerMask.NameToLayer("UI");
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 210;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            _canvasRect = canvasGo.GetComponent<RectTransform>();
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);

            GameObject dimGo = NewUi("Dim", canvasGo.transform);
            Image dim = dimGo.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.55f);
            dim.raycastTarget = true;
            Stretch(dimGo.GetComponent<RectTransform>());

            _panel = NewUi("Panel", canvasGo.transform);
            Image panelImage = _panel.AddComponent<Image>();
            panelImage.color = new Color(0.10f, 0.105f, 0.12f, 0.97f);
            RectTransform panelRect = _panel.GetComponent<RectTransform>();
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(780f, 640f);
            panelRect.anchoredPosition = Vector2.zero;

            CreateLabel(_panel.transform, "Title", "Сундук (5 слотов)", 28f, -18f, 720f, 40f, TextAlignmentOptions.Center);
            CreateLabel(_panel.transform, "Hint", "ЛКМ — перенести  •  перетащить предмет  •  E — закрыть", 18f, -56f, 720f, 28f, TextAlignmentOptions.Center);
            CreateLabel(_panel.transform, "ChestLabel", "Содержимое сундука", 20f, -94f, 720f, 28f, TextAlignmentOptions.Center);

            for (int i = 0; i < DungeonChest.SlotCount; i++)
            {
                float x = (i - 2) * 86f;
                _chestViews[i] = CreateSlot(_panel.transform, 76f, new Vector2(x, -128f), true, i);
            }

            CreateLabel(_panel.transform, "PlayerLabel", "Инвентарь игрока", 20f, -220f, 720f, 28f, TextAlignmentOptions.Center);

            const int cols = 6;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                int col = i % cols;
                int row = i / cols;
                float x = (col - 2.5f) * 58f;
                float y = -252f - row * 58f;
                _playerViews[i] = CreateSlot(_panel.transform, 52f, new Vector2(x, y), false, i);
            }

            BuildDragGhost(canvasGo.transform);
            _canvas.gameObject.SetActive(false);
        }

        private void BuildDragGhost(Transform canvasTransform)
        {
            GameObject ghostGo = NewUi("DragGhost", canvasTransform);
            _dragGhost = ghostGo.AddComponent<Image>();
            _dragGhost.raycastTarget = false;
            _dragGhostGroup = ghostGo.AddComponent<CanvasGroup>();
            _dragGhostGroup.blocksRaycasts = false;
            _dragGhostGroup.interactable = false;
            _dragGhostRect = ghostGo.GetComponent<RectTransform>();
            _dragGhostRect.anchorMin = _dragGhostRect.anchorMax = new Vector2(0.5f, 0.5f);
            _dragGhostRect.pivot = new Vector2(0.5f, 0.5f);
            _dragGhostRect.sizeDelta = new Vector2(56f, 56f);

            GameObject countGo = NewUi("Count", ghostGo.transform);
            _dragGhostCount = countGo.AddComponent<TextMeshProUGUI>();
            _dragGhostCount.fontSize = 20f;
            _dragGhostCount.alignment = TextAlignmentOptions.BottomRight;
            _dragGhostCount.color = Color.white;
            _dragGhostCount.raycastTarget = false;
            _dragGhostCount.enableWordWrapping = false;
            if (TMP_Settings.defaultFontAsset != null) _dragGhostCount.font = TMP_Settings.defaultFontAsset;
            Stretch(countGo.GetComponent<RectTransform>());

            ghostGo.SetActive(false);
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null) return;

            GameObject go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        private static GameObject NewUi(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text,
            float fontSize, float y, float width, float height, TextAlignmentOptions align)
        {
            GameObject go = NewUi(name, parent);
            TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = fontSize;
            label.alignment = align;
            label.color = new Color(0.92f, 0.9f, 0.85f, 1f);
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            if (TMP_Settings.defaultFontAsset != null) label.font = TMP_Settings.defaultFontAsset;

            RectTransform r = go.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.sizeDelta = new Vector2(width, height);
            r.anchoredPosition = new Vector2(0f, y);
            return label;
        }

        private ChestSlotView CreateSlot(Transform parent, float size, Vector2 anchoredPos, bool isChestSlot, int index)
        {
            GameObject slotGo = NewUi("Slot", parent);
            RectTransform rect = slotGo.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = anchoredPos;

            Image bg = slotGo.AddComponent<Image>();
            bg.color = new Color(0.13f, 0.14f, 0.16f, 0.75f);
            bg.raycastTarget = true;

            GameObject iconGo = NewUi("Icon", slotGo.transform);
            Image icon = iconGo.AddComponent<Image>();
            icon.raycastTarget = false;
            icon.preserveAspect = true;
            icon.enabled = false;
            RectTransform iconRect = iconGo.GetComponent<RectTransform>();
            Stretch(iconRect);
            iconRect.offsetMin = new Vector2(5f, 5f);
            iconRect.offsetMax = new Vector2(-5f, -5f);

            GameObject countGo = NewUi("Count", slotGo.transform);
            TextMeshProUGUI countLabel = countGo.AddComponent<TextMeshProUGUI>();
            countLabel.fontSize = 18f;
            countLabel.alignment = TextAlignmentOptions.BottomRight;
            countLabel.color = Color.white;
            countLabel.raycastTarget = false;
            countLabel.enableWordWrapping = false;
            if (TMP_Settings.defaultFontAsset != null) countLabel.font = TMP_Settings.defaultFontAsset;
            RectTransform countRect = countGo.GetComponent<RectTransform>();
            Stretch(countRect);
            countRect.offsetMin = new Vector2(2f, 2f);
            countRect.offsetMax = new Vector2(-5f, -2f);
            countLabel.enabled = false;

            ChestSlotView view = slotGo.AddComponent<ChestSlotView>();
            view.owner = this;
            view.isChestSlot = isChestSlot;
            view.slotIndex = index;
            view.background = bg;
            view.icon = icon;
            view.countLabel = countLabel;
            return view;
        }
    }
}
