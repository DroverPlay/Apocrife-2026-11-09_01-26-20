using UnityEngine;
using Apocrife.Inventory;

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Адаптер, который подключает существующий в проекте инвентарь
    /// (Apocrife.Inventory.PlayerInventory) к интерфейсу IPlayerInventoryProvider.
    ///
    /// КАК ПОДКЛЮЧИТЬ (для текущего проекта Apocrife):
    ///  1. Взять объект "InventorySystem" (тот, где живёт PlayerInventory)
    ///     или создать отдельный пустой объой с этим скриптом.
    ///  2. Повесить на него компонент PlayerInventoryProviderAdapter.
    ///  3. В CarAssemblyInteractor назначить этот объект в поле Inventory Provider.
    ///
    /// КАК ПОДКЛЮЧИТЬ СВОЙ ИНВЕНТАРЬ:
    ///  - вариант А (рекомендуемый): сделать свой MonoBehaviour, реализующий
    ///    IPlayerInventoryProvider напрямую, и назначить его в CarAssemblyInteractor;
    ///  - вариант Б: скопировать этот адаптер и заменить тело методов
    ///    GetHeldItemId/ConsumeHeldItem на вызовы своего инвентаря.
    ///
    /// Что считается "предметом в руках" в этом адаптере:
    ///  выбранный слот быстрого доступа (InventoryUI.SelectedHotbarSlot, клавиши 1..6).
    ///  Если слот не выбран - берётся первый непустой слот хотбара (fallback).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerInventoryProviderAdapter : MonoBehaviour, IPlayerInventoryProvider, IPlayerInventorySlotSelector
    {
        [Header("Источник инвентаря")]
        [Tooltip("Если пусто - берётся PlayerInventory.Instance (синглтон из сцены)")]
        public PlayerInventory inventory;

        [Header("Правила")]
        [Tooltip("Брать предмет только из выбранного слота хотбара. " +
                 "Выключено - если слот не выбран, берётся первый непустой слот хотбара")]
        public bool strictlySelectedHotbarSlot = false;

        [Tooltip("Если игрок ещё не выбрал слот хотбара - система сборки может " +
                 "мягко подобрать слот с тем предметом, который нужен под прицелом. " +
                 "Строгий режим при этом сохраняется: если игрок выбрал слот сам, " +
                 "выбор не меняется, а авто-подбор отображается в интерфейсе сборки")]
        public bool autoSelectMatchingSlot = true;

        [Tooltip("Трактовать предмет как 'в руках', только если у него есть 3D-префаб " +
                 "(так же, как это делает HandViewModel)")]
        public bool onlyItemsWithWorldPrefab = false;

        /// <summary>Индекс слота хотбара, из которого берётся предмет (-1 - не выбран).</summary>
        public int HeldHotbarIndex { get; private set; }

        /// <summary>Индекс слота хотбара, который сейчас реально в руках (-1 - пусто).</summary>
        public int HeldSlotIndex { get { return HeldHotbarIndex; } }

        /// <summary>
        /// Слот, подобранный автоматически системой сборки.
        /// Живёт только пока игрок сам не выбрал слот хотбара.
        /// </summary>
        private int _autoSlot = -1;

        private void Awake()
        {
            if (inventory == null) inventory = PlayerInventory.Instance;
        }

        private PlayerInventory ResolveInventory()
        {
            if (inventory != null) return inventory;
            inventory = PlayerInventory.Instance;
            return inventory;
        }

        /// <summary>
        /// Идентификатор предмета в руках (ItemDefinition.id) или пустая строка.
        /// </summary>
        public string GetHeldItemId()
        {
            PlayerInventory inv = ResolveInventory();
            if (inv == null) return string.Empty;

            int hotbarIndex = ResolveHotbarIndex(inv);
            HeldHotbarIndex = hotbarIndex;
            if (hotbarIndex < 0) return string.Empty;

            ItemStack stack = inv.GetStack(PlayerInventory.GridSize + hotbarIndex);
            if (stack == null || stack.IsEmpty || stack.definition == null) return string.Empty;

            if (onlyItemsWithWorldPrefab && stack.definition.worldPrefab == null) return string.Empty;

            return stack.definition.SafeId;
        }

        /// <summary>
        /// Списать одну штуку предмета, который сейчас в руках.
        /// </summary>
        public bool ConsumeHeldItem()
        {
            PlayerInventory inv = ResolveInventory();
            if (inv == null) return false;

            int hotbarIndex = ResolveHotbarIndex(inv);
            HeldHotbarIndex = hotbarIndex;
            if (hotbarIndex < 0) return false;

            int slotIndex = PlayerInventory.GridSize + hotbarIndex;
            ItemStack stack = inv.GetStack(slotIndex);
            if (stack == null || stack.IsEmpty) return false;

            // TakeOne уменьшает count и убирает слот, если он стал пустым.
            ItemStack taken = inv.TakeOne(slotIndex);
            return taken != null && !taken.IsEmpty;
        }

        /// <summary>
        /// Какой слот хотбара считаем "руками".
        ///
        /// Порядок:
        ///  1) если игрок САМ выбрал слот (InventoryUI.SelectedHotbarSlot) -
        ///     берём его (при строгом режиме - иначе в руках пусто);
        ///  2) если слот не выбран - берём слот, подобранный системой сборки
        ///     под деталь под прицелом (autoSelectMatchingSlot);
        ///  3) если и его нет - первый непустой слот хотбара (старый fallback).
        /// </summary>
        private int ResolveHotbarIndex(PlayerInventory inv)
        {
            int selected = InventoryUI.SelectedHotbarSlot;
            if (selected >= 0 && selected < PlayerInventory.HotbarSize)
            {
                ItemStack stack = inv.GetStack(PlayerInventory.GridSize + selected);
                if (stack != null && !stack.IsEmpty)
                {
                    _autoSlot = -1; // игрок выбрал слот сам - авто-подбор сбрасываем
                    return selected;
                }

                if (strictlySelectedHotbarSlot)
                {
                    _autoSlot = -1;
                    return -1;
                }
            }
            else
            {
                // слот не выбран - авто-подбор (если он был) ещё актуален
                if (_autoSlot >= 0 && _autoSlot < PlayerInventory.HotbarSize)
                {
                    ItemStack auto = inv.GetStack(PlayerInventory.GridSize + _autoSlot);
                    if (auto != null && !auto.IsEmpty) return _autoSlot;
                    _autoSlot = -1;
                }
            }

            // запасной вариант - первый непустой слот хотбара
            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
            {
                ItemStack stack = inv.GetStack(PlayerInventory.GridSize + i);
                if (stack != null && !stack.IsEmpty) return i;
            }

            return -1;
        }

        // ------------------------------------------------------------------ IPlayerInventorySlotSelector

        /// <summary>
        /// Идентификатор предмета в слоте хотбара (пустая строка - слот пуст).
        /// </summary>
        public string GetHotbarItemId(int slotIndex)
        {
            PlayerInventory inv = ResolveInventory();
            if (inv == null) return string.Empty;
            if (slotIndex < 0 || slotIndex >= PlayerInventory.HotbarSize) return string.Empty;

            ItemStack stack = inv.GetStack(PlayerInventory.GridSize + slotIndex);
            if (stack == null || stack.IsEmpty || stack.definition == null) return string.Empty;

            return stack.definition.SafeId;
        }

        /// <summary>
        /// Мягко выбрать слот хотбара с нужным предметом.
        ///
        /// Если игрок уже выбрал слот сам - НЕ трогаем выбор (строгий режим
        /// пользователя не нарушается). Если слот не выбран - подбираем тот,
        /// в котором лежит нужный предмет, и запоминаем его.
        /// </summary>
        public int AutoSelectSlotForItem(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return -1;
            if (!autoSelectMatchingSlot) return -1;

            PlayerInventory inv = ResolveInventory();
            if (inv == null) return -1;

            // игрок выбрал слот сам - строгий режим, выбор не меняем
            if (InventoryUI.SelectedHotbarSlot >= 0)
            {
                _autoSlot = -1;
                return -1;
            }

            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
            {
                ItemStack stack = inv.GetStack(PlayerInventory.GridSize + i);
                if (stack == null || stack.IsEmpty || stack.definition == null) continue;
                if (!string.Equals(stack.definition.SafeId, itemId, System.StringComparison.OrdinalIgnoreCase)) continue;

                _autoSlot = i;
                return i;
            }

            return -1;
        }
    }
}
