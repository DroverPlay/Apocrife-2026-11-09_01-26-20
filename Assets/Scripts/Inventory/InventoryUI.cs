using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Muryotaisu;
using Apocrife.Crafting;

namespace Apocrife.Inventory
{
    /// <summary>
    /// UI инвентаря: открытие по I, drag&drop мышью, ПКМ — разделить/выбросить/снять,
    /// хотбар на клавишах 1..6, отключение управления персонажем и камерой на время открытия.
    /// </summary>
    public class InventoryUI : MonoBehaviour
    {
        /// <summary>Открыт ли какой-либо инвентарь (ESC-меню не должно перехватывать Escape).</summary>
        public static bool AnyOpen { get; private set; }

        /// <summary>
        /// Кадр, в котором окно закрылось. Нужен, чтобы в том же кадре
        /// не открылось ESC-меню и не сработал повторный клик.
        /// </summary>
        public static int LastCloseFrame { get; private set; } = -1;

        /// <summary>Текущий открытый инвентарь.</summary>
        public static InventoryUI Current { get; private set; }

        /// <summary>
        /// Выбранный слот быстрого доступа (0-5), -1 - ничего не выбрано.
        /// Общий источник правды для цифр, колеса мыши и панели внизу экрана.
        /// </summary>
        public static int SelectedHotbarSlot { get; private set; } = -1;

        [Header("Иерархия")]
        public GameObject window;
        public GameObject dim;
        public RectTransform gridRoot;
        public RectTransform hotbarRoot;
        public RectTransform armorRoot;
        public InventoryTooltip tooltip;
        public Image dragGhost;
        public RectTransform dragGhostRect;
        public TextMeshProUGUI dragGhostCount;
        public InventoryContextMenu contextMenu;

        [Header("Вкладки окна")]
        public RectTransform inventoryContent;
        public RectTransform craftContent;
        public RectTransform craftRowsRoot;
        public GameObject craftRowTemplate;
        public Button inventoryTabButton;
        public Button craftTabButton;
        public Image inventoryTabImage;
        public Image craftTabImage;
        public TextMeshProUGUI inventoryTabLabel;
        public TextMeshProUGUI craftTabLabel;

        [Header("Клавиши")]
        public KeyCode toggleKey = KeyCode.I;

        [Header("Выброс предмета в мир")]
        public float dropDistance = 1.6f;
        public float dropHeightOffset = -0.3f;

        private static readonly KeyCode[] HotbarKeys =
        {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3,
            KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6
        };

        private readonly List<InventorySlotView> _views = new List<InventorySlotView>();
        private readonly List<CraftingRecipeRow> _craftRows = new List<CraftingRecipeRow>();
        private InventorySlotView _dragging;
        private bool _isOpen;
        private bool _showCraft;
        private int _craftRowCount = -1;

        public bool IsOpen => _isOpen;

        private void Awake()
        {
            // скрываем сразу при создании: Awake вызывается синхронно в Instantiate,
            // а Start — только на следующем кадре, и он бы погасил уже открытое окно
            if (window != null) window.SetActive(false);
            if (dim != null) dim.SetActive(false);
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);

            // затемнение закрывает весь экран, но кликать сквозь него нельзя:
            // иначе предметы в мире нельзя схватить мышью при открытом инвентаре
            if (dim != null)
            {
                Image dimImage = dim.GetComponent<Image>();
                if (dimImage != null) dimImage.raycastTarget = false;
            }
        }

        private void Start()
        {
            BindViews();

            if (window != null) window.SetActive(false);

            // затемнение живёт рядом с окном, но обязано выключаться вместе с ним,
            // иначе оно висит поверх других сцен и перехватывает клики
            if (dim != null) dim.SetActive(false);

            if (tooltip != null) tooltip.Hide();
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv != null) inv.OnChanged += RefreshAll;

            // вкладки окна
            if (inventoryTabButton != null) inventoryTabButton.onClick.AddListener(delegate { SetTab(false); });
            if (craftTabButton != null) craftTabButton.onClick.AddListener(delegate { SetTab(true); });

            CraftingManager manager = CraftingManager.Instance;
            if (manager != null) manager.JobChanged += RefreshCraftRows;

            SetTab(false);
        }

        private void OnDestroy()
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv != null) inv.OnChanged -= RefreshAll;

            CraftingManager manager = CraftingManager.Instance;
            if (manager != null) manager.JobChanged -= RefreshCraftRows;

            if (Current == this) Current = null;
            if (AnyOpen && Current == null) AnyOpen = false;
        }

        // ------------------------------------------------------------------ вкладки окна

        /// <summary>Переключить вкладку окна: инвентарь или простой крафт.</summary>
        public void SetTab(bool craft)
        {
            _showCraft = craft;

            if (inventoryContent != null) inventoryContent.gameObject.SetActive(!craft);
            if (craftContent != null) craftContent.gameObject.SetActive(craft);

            if (inventoryTabImage != null)
                inventoryTabImage.color = craft ? new Color(0.15f, 0.16f, 0.19f, 1f) : new Color(0.24f, 0.38f, 0.55f, 1f);

            if (craftTabImage != null)
                craftTabImage.color = craft ? new Color(0.24f, 0.38f, 0.55f, 1f) : new Color(0.15f, 0.16f, 0.19f, 1f);

            if (inventoryTabLabel != null)
                inventoryTabLabel.color = craft ? new Color(0.72f, 0.74f, 0.78f, 1f) : new Color(0.95f, 0.96f, 1f, 1f);

            if (craftTabLabel != null)
                craftTabLabel.color = craft ? new Color(0.95f, 0.96f, 1f, 1f) : new Color(0.72f, 0.74f, 0.78f, 1f);

            if (craft)
            {
                BuildCraftRows();
                RefreshCraftRows();
            }
            else
            {
                HideTooltip();
            }
        }

        /// <summary>Рецепты, которые можно скрафтить без верстака.</summary>
        private void BuildCraftRows()
        {
            CraftRecipe[] recipes = Resources.LoadAll<CraftRecipe>("Crafting/Recipes");

            List<CraftRecipe> list = new List<CraftRecipe>();
            for (int i = 0; i < recipes.Length; i++)
            {
                CraftRecipe recipe = recipes[i];
                if (recipe == null || recipe.requiresWorkbench) continue;
                list.Add(recipe);
            }

            list.Sort(delegate(CraftRecipe a, CraftRecipe b)
            {
                return string.Compare(a.DisplayName, b.DisplayName, System.StringComparison.Ordinal);
            });

            if (_craftRowCount != list.Count)
            {
                for (int i = 0; i < _craftRows.Count; i++)
                {
                    if (_craftRows[i] != null) Destroy(_craftRows[i].gameObject);
                }
                _craftRows.Clear();
                _craftRowCount = list.Count;

                if (craftRowTemplate != null && craftRowsRoot != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        GameObject go = Instantiate(craftRowTemplate, craftRowsRoot);
                        go.SetActive(true);

                        CraftingRecipeRow row = go.GetComponent<CraftingRecipeRow>();
                        if (row == null) continue;

                        row.Bind(list[i], OnSimpleCraftClicked);
                        _craftRows.Add(row);
                    }
                }
            }
            else
            {
                for (int i = 0; i < _craftRows.Count && i < list.Count; i++)
                {
                    _craftRows[i].Bind(list[i], OnSimpleCraftClicked);
                }
            }
        }

        private void OnSimpleCraftClicked(CraftingRecipeRow row)
        {
            if (row == null || row.Recipe == null) return;

            CraftingManager manager = CraftingManager.Instance;
            if (manager == null) return;

            // простой крафт - без верстака
            manager.StartCraft(row.Recipe, null);

            RefreshCraftRows();
        }

        private void RefreshCraftRows()
        {
            if (_craftRows.Count == 0) return;

            CraftingManager manager = CraftingManager.Instance;
            PlayerInventory inv = PlayerInventory.Instance;

            for (int i = 0; i < _craftRows.Count; i++)
            {
                CraftingRecipeRow row = _craftRows[i];
                if (row == null) continue;

                bool canCraft = false;
                string reason = null;

                if (manager != null)
                {
                    manager.CanCraft(row.Recipe, null, out reason);
                    canCraft = reason == null;
                }

                row.Refresh(canCraft, reason, inv);
            }
        }

        // ------------------------------------------------------------------ привязка слотов

        private void BindViews()
        {
            _views.Clear();

            if (gridRoot != null)
            {
                InventorySlotView[] views = gridRoot.GetComponentsInChildren<InventorySlotView>(true);
                for (int i = 0; i < views.Length; i++)
                {
                    views[i].owner = this;
                    views[i].slotIndex = i;
                    views[i].armorIndex = -1;
                    _views.Add(views[i]);
                }
            }

            if (hotbarRoot != null)
            {
                InventorySlotView[] views = hotbarRoot.GetComponentsInChildren<InventorySlotView>(true);
                for (int i = 0; i < views.Length; i++)
                {
                    views[i].owner = this;
                    views[i].slotIndex = PlayerInventory.GridSize + i;
                    views[i].armorIndex = -1;
                    _views.Add(views[i]);
                }
            }

            if (armorRoot != null)
            {
                InventorySlotView[] views = armorRoot.GetComponentsInChildren<InventorySlotView>(true);
                for (int i = 0; i < views.Length; i++)
                {
                    views[i].owner = this;
                    views[i].slotIndex = -1;
                    views[i].armorIndex = i;
                    _views.Add(views[i]);
                }
            }

            RefreshAll();
        }

        public void RefreshAll()
        {
            for (int i = 0; i < _views.Count; i++)
            {
                if (_views[i] != null) _views[i].Refresh();
            }

            RefreshCraftRows();
        }

        public ItemStack GetStack(int slotIndex, int armorIndex)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return null;

            if (armorIndex >= 0) return inv.GetArmorStack(armorIndex);
            return inv.GetStack(slotIndex);
        }

        // ------------------------------------------------------------------ открытие/закрытие

        private void Update()
        {
            if (Input.GetKeyDown(toggleKey))
            {
                if (_isOpen) Close();
                else Open();
            }

            // слоты быстрого доступа работают и при закрытом окне инвентаря:
            // выбранный предмет показывается в руках
            for (int i = 0; i < HotbarKeys.Length; i++)
            {
                if (Input.GetKeyDown(HotbarKeys[i]))
                    UseHotbarSlot(i);
            }

            // колесо мыши тоже переключает слот быстрого доступа
            // (в окне крафта колесо оставлено под список рецептов)
            if (!CraftingUI.AnyOpen)
            {
                float wheel = Input.mouseScrollDelta.y;
                if (wheel > 0.01f) CycleHotbarSlot(1);
                else if (wheel < -0.01f) CycleHotbarSlot(-1);
            }

            if (!_isOpen) return;

            // пока окно открыто, курсор свободен - иначе клики по слотам
            // и пунктам контекстного меню уходят в центр экрана
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
        }

        public void Toggle()
        {
            if (_isOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (_isOpen) return;

            _isOpen = true;
            AnyOpen = true;
            Current = this;

            if (window != null) window.SetActive(true);
            if (dim != null) dim.SetActive(true);
            if (tooltip != null) tooltip.Hide();
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);
            if (contextMenu != null) contextMenu.Hide();

            UnlockCursor();
            SetPlayerControl(false);
            RefreshAll();
        }

        public void Close()
        {
            if (!_isOpen) return;

            _isOpen = false;

            if (Current == this) Current = null;
            AnyOpen = false;
            LastCloseFrame = Time.frameCount;

            EndDrag();

            if (contextMenu != null) contextMenu.Hide();
            if (window != null) window.SetActive(false);
            if (dim != null) dim.SetActive(false);
            if (tooltip != null) tooltip.Hide();

            LockCursor();
            SetPlayerControl(true);

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv != null) inv.SaveToDisk();
        }

        private static void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private static void SetPlayerControl(bool enabled)
        {
            MuryotaisuController player = FindObjectOfType<MuryotaisuController>();
            if (player != null) player.enabled = enabled;

            CameraController cam = FindObjectOfType<CameraController>();
            if (cam != null) cam.enabled = enabled;
        }

        // ------------------------------------------------------------------ drag & drop

        public void BeginDrag(InventorySlotView view)
        {
            if (view == null) return;

            ItemStack s = view.Stack;
            if (s == null || s.IsEmpty) return;

            _dragging = view;

            if (dragGhost != null && dragGhostRect != null)
            {
                dragGhost.sprite = s.definition.icon;
                dragGhost.enabled = s.definition.icon != null;
                dragGhost.gameObject.SetActive(true);

                if (dragGhostCount != null)
                    dragGhostCount.text = s.count > 1 ? s.count.ToString() : "";

                UpdateDrag();
            }

            // видно, из какого слота предмет вытащили
            view.SetDragSource(true);
        }

        public void UpdateDrag()
        {
            if (_dragging == null || dragGhostRect == null) return;

            RectTransform canvasRect = dragGhostRect.parent as RectTransform;
            if (canvasRect == null) return;

            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, Input.mousePosition, null, out local))
                dragGhostRect.anchoredPosition = local;
        }

        public void EndDrag()
        {
            // если предмет отпустили за пределами окна инвентаря - выбрасываем в мир
            if (_dragging != null && !IsPointerOverWindow())
                DropDraggedToWorld();

            ClearDrag();
        }

        private void ClearDrag()
        {
            if (_dragging != null) _dragging.SetDragSource(false);

            _dragging = null;

            if (dragGhost != null)
            {
                dragGhost.gameObject.SetActive(false);
                dragGhost.enabled = true;
                dragGhost.sprite = null;
            }

            if (dragGhostCount != null) dragGhostCount.text = "";
        }

        /// <summary>Курсор сейчас над окном инвентаря?</summary>
        private bool IsPointerOverWindow()
        {
            if (window == null) return true;

            RectTransform rect = window.GetComponent<RectTransform>();
            if (rect == null) return true;

            return RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition, null);
        }

        /// <summary>Выбросить перетаскиваемый стек в мир.</summary>
        private void DropDraggedToWorld()
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null || _dragging == null) return;

            int index = _dragging.slotIndex;
            if (index < 0) return;

            // забираем именно стек из этого слота: Remove(def, count) забирал бы
            // предмет из всех слотов сразу и ломал остальные стопки
            ItemStack taken = inv.TakeAll(index);
            if (taken == null || taken.IsEmpty) return;

            SpawnWorldPickup(taken.definition, taken.count);
        }

        public void DropOn(InventorySlotView target)
        {
            if (_dragging == null || target == null)
            {
                ClearDrag();
                return;
            }

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null)
            {
                ClearDrag();
                return;
            }

            if (_dragging.IsArmorSlot)
            {
                // снимаем экипировку в слот сетки
                if (!target.IsArmorSlot)
                    inv.Unequip(_dragging.armorIndex);
            }
            else if (target.IsArmorSlot)
            {
                int src = _dragging.slotIndex;
                if (src >= 0) inv.Equip(src);
            }
            else if (_dragging.slotIndex >= 0 && target.slotIndex >= 0)
            {
                inv.MoveOrMerge(_dragging.slotIndex, target.slotIndex);
            }

            ClearDrag();
            RefreshAll();
        }

        // ------------------------------------------------------------------ клики

        public void HandleLeftClick(InventorySlotView view)
        {
            if (view == null) return;

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            if (view.IsArmorSlot)
            {
                inv.Unequip(view.armorIndex);
                return;
            }

            if (view.slotIndex < 0) return;

            // клик по слоту быстрого доступа - ещё и показать предмет в руках
            if (view.slotIndex >= PlayerInventory.GridSize)
            {
                int hotbarIndex = view.slotIndex - PlayerInventory.GridSize;
                if (Apocrife.Player.HandViewModel.Instance != null)
                    Apocrife.Player.HandViewModel.Instance.SetSelectedSlot(hotbarIndex);
            }

            // предметы, которые ставятся в мир (верстак)
            ItemStack stack = inv.GetStack(view.slotIndex);
            if (stack != null && !stack.IsEmpty && stack.definition != null &&
                stack.definition.placeablePrefab != null)
            {
                PlaceInWorld(view.slotIndex);
                return;
            }

            inv.Use(view.slotIndex);
        }

        /// <summary>Поставить предмет из слота в мир перед игроком.</summary>
        private void PlaceInWorld(int slotIndex)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            ItemStack stack = inv.GetStack(slotIndex);
            if (stack == null || stack.IsEmpty || stack.definition == null) return;

            GameObject prefab = stack.definition.placeablePrefab;
            if (prefab == null) return;

            Vector3 pos;
            Quaternion rot = Quaternion.identity;

            Transform player = Apocrife.Core.PlayerLookup.Find();
            if (player != null)
            {
                pos = player.position + player.forward * 1.8f;
                rot = Quaternion.Euler(0f, player.eulerAngles.y, 0f);
            }
            else
            {
                Camera cam = Apocrife.Core.GameCamera.Find();
                if (cam != null)
                {
                    pos = cam.transform.position + cam.transform.forward * 2.5f;
                    rot = cam.transform.rotation;
                }
                else
                {
                    pos = Vector3.zero;
                }
            }

            // ищем землю под точкой, чтобы верстак не повис в воздухе
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * 4f, Vector3.down, out hit, 20f))
                pos = hit.point;

            GameObject placed = Instantiate(prefab, pos, rot);
            if (placed != null) placed.name = prefab.name;

            // предмет из инвентаря убираем
            inv.TakeOne(slotIndex);

            // Онлайн: размещённый верстак должен увидеть и второй игрок.
            if (placed != null && OnlineSession.IsOnline)
                OnlineWorldSync.PublishPlaceableSpawn(placed, stack.definition.SafeId, pos, rot);
        }

        public void HandleRightClick(InventorySlotView view)
        {
            if (view == null) return;

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            ItemStack s = view.Stack;
            if (s == null || s.IsEmpty) return;

            if (contextMenu == null)
            {
                // запасной вариант, если меню почему-то не собрано в префабе
                if (s.count > 1) inv.SplitStack(view.slotIndex);
                else
                {
                    ItemStack taken = inv.TakeOne(view.slotIndex);
                    if (taken != null && !taken.IsEmpty)
                        SpawnWorldPickup(taken.definition, 1);
                }
                return;
            }

            OpenContextMenu(view, s);
        }

        /// <summary>Собрать и показать контекстное меню для слота.</summary>
        private void OpenContextMenu(InventorySlotView view, ItemStack s)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            List<InventoryContextRow> rows = new List<InventoryContextRow>();

            // заголовок - название предмета
            string title = s.definition != null ? s.definition.DisplayName : "Предмет";
            rows.Add(new InventoryContextRow(
                s.count > 1 ? title + " (" + s.count + ")" : title,
                null, false, true));

            if (view.IsArmorSlot)
            {
                // слот экипировки - только снять
                rows.Add(new InventoryContextRow("Снять", () => inv.Unequip(view.armorIndex)));
            }
            else
            {
                int slot = view.slotIndex;
                if (slot < 0) return;

                if (s.count > 1)
                {
                    // отделить одну штуку в свободный слот, чтобы её можно было перетащить
                    bool hasFreeSlot = inv.FindEmptySlot() >= 0;
                    rows.Add(new InventoryContextRow(
                        "Разделить стек",
                        () => inv.SplitStack(slot, 1),
                        hasFreeSlot));
                }

                rows.Add(new InventoryContextRow("Выбросить 1 шт", () => DropOneFromSlot(slot)));

                if (s.count > 1)
                {
                    rows.Add(new InventoryContextRow(
                        "Выбросить всё (" + s.count + ")",
                        () => DropAllFromSlot(slot)));
                }

                if (s.definition != null && s.definition.IsEquippable)
                {
                    rows.Add(new InventoryContextRow("Экипировать", () => inv.Equip(slot)));
                }
            }

            HideTooltip();
            contextMenu.Show(rows);
        }

        /// <summary>Выбросить одну штуку из слота в мир.</summary>
        private void DropOneFromSlot(int slotIndex)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            ItemStack taken = inv.TakeOne(slotIndex);
            if (taken != null && !taken.IsEmpty)
                SpawnWorldPickup(taken.definition, 1);
        }

        /// <summary>Выбросить весь стек из слота в мир.</summary>
        private void DropAllFromSlot(int slotIndex)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            ItemStack taken = inv.TakeAll(slotIndex);
            if (taken != null && !taken.IsEmpty)
                SpawnWorldPickup(taken.definition, taken.count);
        }

        public void UseHotbarSlot(int hotbarIndex)
        {
            if (hotbarIndex < 0 || hotbarIndex >= PlayerInventory.HotbarSize) return;

            SelectHotbarSlot(hotbarIndex);

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return;

            inv.Use(PlayerInventory.GridSize + hotbarIndex);
        }

        /// <summary>
        /// Выбрать слот быстрого доступа: предмет показывается в руках.
        /// Сам предмет не используется - в отличие от UseHotbarSlot.
        /// </summary>
        public static void SelectHotbarSlot(int hotbarIndex)
        {
            if (hotbarIndex < 0 || hotbarIndex >= PlayerInventory.HotbarSize) return;

            SelectedHotbarSlot = hotbarIndex;

            // выбранный слот показывается в руках (предпросмотр)
            if (Apocrife.Player.HandViewModel.Instance != null)
                Apocrife.Player.HandViewModel.Instance.SetSelectedSlot(hotbarIndex);
        }

        /// <summary>
        /// Переключить слот быстрого доступа на соседний (колесо мыши).
        /// Пустые слоты пропускаются, если не пуст ни один.
        /// </summary>
        public static void CycleHotbarSlot(int step)
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null || step == 0) return;

            if (SelectedHotbarSlot < 0)
            {
                // пока ничего не выбрано - берём первый непустой слот
                for (int i = 0; i < PlayerInventory.HotbarSize; i++)
                {
                    if (!IsSlotEmpty(inv, i))
                    {
                        SelectHotbarSlot(i);
                        return;
                    }
                }
                return;
            }

            for (int i = 1; i <= PlayerInventory.HotbarSize; i++)
            {
                int index = (SelectedHotbarSlot + step * i) % PlayerInventory.HotbarSize;
                if (index < 0) index += PlayerInventory.HotbarSize;

                if (IsSlotEmpty(inv, index)) continue;

                SelectHotbarSlot(index);
                return;
            }
        }

        private static bool IsSlotEmpty(PlayerInventory inv, int hotbarIndex)
        {
            ItemStack stack = inv.GetStack(PlayerInventory.GridSize + hotbarIndex);
            return stack == null || stack.IsEmpty;
        }

        // ------------------------------------------------------------------ тултип

        public void ShowTooltip(InventorySlotView view)
        {
            if (tooltip == null || view == null) return;

            ItemStack s = view.Stack;
            if (s == null || s.IsEmpty)
            {
                tooltip.Hide();
                return;
            }

            tooltip.Show(s.definition, s.count, PlayerInventory.Instance != null ? PlayerInventory.Instance.TotalWeight : 0f);
        }

        public void HideTooltip()
        {
            if (tooltip != null) tooltip.Hide();
        }

        // ------------------------------------------------------------------ мир

        private void SpawnWorldPickup(ItemDefinition def, int amount)
        {
            if (def == null || amount <= 0) return;

            Camera cam = Apocrife.Core.GameCamera.Find();
            Vector3 pos;
            if (cam != null)
                pos = cam.transform.position + cam.transform.forward * dropDistance + Vector3.up * dropHeightOffset;
            else
                pos = transform.position + transform.forward * dropDistance;

            ItemPickup pickup = ItemPickup.Spawn(def, amount, pos, Quaternion.identity);

            // Онлайн: выброшенный предмет должен быть виден и второму игроку,
            // а подбор — не конфликтовать с прежним предметом по тому же пути в сцене.
            if (pickup != null)
                OnlineWorldSync.PublishPickupSpawn(pickup, def, amount, pos, Quaternion.identity);
        }
    }
}
