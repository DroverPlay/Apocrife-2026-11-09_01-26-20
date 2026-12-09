using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Apocrife.Inventory;

namespace Apocrife.Crafting
{
    /// <summary>
    /// Окно крафта на верстаке: вкладки категорий, поиск и фильтр, список рецептов,
    /// очередь крафта (размер очереди = уровень верстака),
    /// для каждого рецепта — что нужно и сколько есть, кнопка «Скрафтить» и полоса прогресса.
    /// </summary>
    public class CraftingUI : MonoBehaviour
    {
        /// <summary>Открыто ли окно крафта (ESC-меню не должно перехватывать Escape).</summary>
        public static bool AnyOpen { get; private set; }

        /// <summary>
        /// Кадр, в котором окно закрылось. Нужен, чтобы в том же кадре
        /// не сработали другие обработчики (ESC-меню, повторное открытие по ПКМ).
        /// </summary>
        public static int LastCloseFrame { get; private set; } = -1;

        /// <summary>Псевдовкладка "Все" - показывает рецепты всех категорий.</summary>
        public const string AllCategory = "Все";

        /// <summary>
        /// Вкладки верстака. Категории рецептов объединены по смыслу в 6 групп,
        /// чтобы в списке не было 12 мелких вкладок.
        /// </summary>
        private static readonly string[] CategoryOrder =
        {
            "Заготовки",
            "Кузов",
            "Ходовая",
            "Выхлоп",
            "Инструменты",
            "Экипировка",
        };

        /// <summary>Категория рецепта -> вкладка, в которой он показывается.</summary>
        private static readonly Dictionary<string, string> CategoryGroups = new Dictionary<string, string>
        {
            { "Полуфабрикаты", "Заготовки" },
            { "Кузов", "Кузов" },
            { "Салон", "Кузов" },
            { "Стекло", "Кузов" },
            { "Оптика", "Кузов" },
            { "Ходовая", "Ходовая" },
            { "Подвеска", "Ходовая" },
            { "Тормоза", "Ходовая" },
            { "Колёса", "Ходовая" },
            { "Выхлоп", "Выхлоп" },
            { "Инструменты", "Инструменты" },
            { "Экипировка", "Экипировка" },
        };

        /// <summary>Вкладка для категории рецепта. Неизвестные категории - в «Прочее».</summary>
        private static string GroupOf(string category)
        {
            if (string.IsNullOrEmpty(category)) return "Прочее";

            string group;
            if (CategoryGroups.TryGetValue(category, out group)) return group;

            return category;
        }

        [Header("Иерархия")]
        public GameObject window;
        public GameObject dim;
        public RectTransform rowsRoot;
        public GameObject rowTemplate;
        public RectTransform tabsRoot;
        public GameObject tabTemplate;
        public TextMeshProUGUI titleLabel;
        public TextMeshProUGUI hintLabel;

        [Header("Поиск и фильтр")]
        public TMP_InputField searchField;
        public Button availableOnlyButton;
        public TextMeshProUGUI availableOnlyLabel;

        [Header("Очередь крафта")]
        public RectTransform queueRoot;
        public GameObject queueSlotTemplate;

        [Header("Поведение")]
        public string title = "ВЕРСТАК";

        private readonly List<CraftingRecipeRow> _rows = new List<CraftingRecipeRow>();
        private readonly List<GameObject> _tabs = new List<GameObject>();
        private readonly List<Image> _tabImages = new List<Image>();
        private readonly List<TextMeshProUGUI> _tabLabels = new List<TextMeshProUGUI>();
        private readonly List<CraftingQueueSlot> _queueSlots = new List<CraftingQueueSlot>();

        private CraftingStation _station;
        private bool _isOpen;
        private int _openFrame = -1;
        private string _activeCategory;
        private int _rowCount = -1;
        private string _search = "";
        private bool _onlyAvailable;

        public bool IsOpen => _isOpen;
        public string ActiveCategory => _activeCategory;
        public string Search => _search;
        public bool OnlyAvailable => _onlyAvailable;

        private void Awake()
        {
            // Awake синхронный, Start — на следующем кадре: скрываем здесь,
            // иначе Start погасил бы окно, открытое сразу после Instantiate
            if (window != null) window.SetActive(false);
            if (dim != null) dim.SetActive(false);
            if (rowTemplate != null) rowTemplate.SetActive(false);
            if (tabTemplate != null) tabTemplate.SetActive(false);
            if (queueSlotTemplate != null) queueSlotTemplate.SetActive(false);
        }

        private void Start()
        {
            if (CraftingManager.Instance != null)
                CraftingManager.Instance.JobChanged += RefreshRows;

            CraftingStation.LevelChanged += OnStationLevelChanged;
        }

        private void OnDestroy()
        {
            if (CraftingManager.Instance != null)
                CraftingManager.Instance.JobChanged -= RefreshRows;

            CraftingStation.LevelChanged -= OnStationLevelChanged;
        }

        public void Open(CraftingStation station)
        {
            _station = station;

            if (window != null) window.SetActive(true);
            if (dim != null) dim.SetActive(true);

            UpdateTitle();

            BuildRows();
            RefreshRows();
            BuildQueue();

            UnlockCursor();
            SetPlayerControl(false);

            _isOpen = true;
            AnyOpen = true;

            // запоминаем кадр открытия: тот же клик ПКМ, которым открыли окно,
            // не должен тут же его закрыть
            _openFrame = Time.frameCount;
        }

        public void Close()
        {
            if (!_isOpen) return;

            _isOpen = false;
            AnyOpen = false;
            _station = null;
            LastCloseFrame = Time.frameCount;

            // очередь НЕ отменяется: крафт продолжается в фоне,
            // пока игрок рядом с верстаком

            if (window != null) window.SetActive(false);
            if (dim != null) dim.SetActive(false);

            LockCursor();
            SetPlayerControl(true);
        }

        public void OnCloseButton()
        {
            Close();
        }

        // ------------------------------------------------------------------ поиск и фильтр

        /// <summary>Колбэк поля поиска (постоянный слушатель в префабе).</summary>
        public void OnSearchChanged(string value)
        {
            SetSearch(value);
        }

        public void SetSearch(string value)
        {
            string text = value ?? "";
            if (_search == text) return;

            _search = text;
            BuildRows();
            RefreshRows();
        }

        /// <summary>Колбэк кнопки фильтра (постоянный слушатель в префабе).</summary>
        public void OnToggleAvailableOnly()
        {
            SetOnlyAvailable(!_onlyAvailable);
        }

        public void SetOnlyAvailable(bool value)
        {
            if (_onlyAvailable == value) return;

            _onlyAvailable = value;
            UpdateFilterButton();
            BuildRows();
            RefreshRows();
        }

        private void UpdateFilterButton()
        {
            if (availableOnlyLabel != null)
            {
                availableOnlyLabel.text = _onlyAvailable ? "Только доступные (вкл)" : "Только доступные";
                availableOnlyLabel.color = _onlyAvailable
                    ? new Color(0.95f, 0.96f, 1f, 1f)
                    : new Color(0.72f, 0.74f, 0.78f, 1f);
            }

            if (availableOnlyButton != null && availableOnlyButton.targetGraphic != null)
            {
                availableOnlyButton.targetGraphic.color = _onlyAvailable
                    ? new Color(0.24f, 0.38f, 0.55f, 1f)
                    : new Color(0.15f, 0.16f, 0.19f, 1f);
            }
        }

        // ------------------------------------------------------------------ вкладки

        /// <summary>Переключить категорию рецептов.</summary>
        public void SetCategory(string category)
        {
            if (_activeCategory == category) return;

            _activeCategory = category;
            BuildRows();
            RefreshRows();
        }

        private void BuildTabs(List<CraftRecipe> recipes)
        {
            // уникальные группы категорий в заданном порядке
            List<string> categories = new List<string>();
            categories.Add(AllCategory);

            for (int i = 0; i < CategoryOrder.Length; i++)
            {
                bool used = false;
                for (int k = 0; k < recipes.Count; k++)
                {
                    if (GroupOf(recipes[k].category) == CategoryOrder[i]) { used = true; break; }
                }
                if (used) categories.Add(CategoryOrder[i]);
            }

            List<string> extra = new List<string>();
            for (int i = 0; i < recipes.Count; i++)
            {
                string cat = GroupOf(recipes[i].category);
                if (string.IsNullOrEmpty(cat)) continue;
                if (categories.Contains(cat) || extra.Contains(cat)) continue;
                extra.Add(cat);
            }
            extra.Sort(System.StringComparer.Ordinal);
            categories.AddRange(extra);

            // если набор вкладок не изменился - только обновляем подписи
            bool same = _tabs.Count == categories.Count;
            if (same)
            {
                for (int i = 0; i < categories.Count; i++)
                {
                    string label = BuildTabLabel(categories[i], recipes);
                    if (_tabLabels[i] != null) _tabLabels[i].text = label;
                }
            }
            else
            {
                for (int i = 0; i < _tabs.Count; i++)
                {
                    if (_tabs[i] != null) Destroy(_tabs[i]);
                }
                _tabs.Clear();
                _tabImages.Clear();
                _tabLabels.Clear();

                if (tabsRoot != null && tabTemplate != null)
                {
                    for (int i = 0; i < categories.Count; i++)
                    {
                        GameObject go = Instantiate(tabTemplate, tabsRoot);
                        go.SetActive(true);

                        Button button = go.GetComponent<Button>();
                        Image image = go.GetComponent<Image>();
                        TextMeshProUGUI label = go.GetComponentInChildren<TextMeshProUGUI>(true);

                        string category = categories[i];

                        if (button != null)
                        {
                            // лямбда тут допустима: кнопки создаются в рантайме
                            button.onClick.AddListener(delegate { SetCategory(category); });
                        }

                        if (label != null) label.text = BuildTabLabel(category, recipes);

                        _tabs.Add(go);
                        _tabImages.Add(image);
                        _tabLabels.Add(label);
                    }
                }
            }

            // первая категория становится активной по умолчанию
            if (string.IsNullOrEmpty(_activeCategory) && categories.Count > 0)
                _activeCategory = categories[0];

            UpdateTabStyles(categories);
        }

        private static string BuildTabLabel(string category, List<CraftRecipe> recipes)
        {
            if (category == AllCategory)
                return category + " (" + recipes.Count + ")";

            int count = 0;
            for (int i = 0; i < recipes.Count; i++)
            {
                if (GroupOf(recipes[i].category) == category) count++;
            }

            return count > 0 ? category + " (" + count + ")" : category;
        }

        private void UpdateTabStyles(List<string> categories)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                bool active = i < categories.Count && categories[i] == _activeCategory;

                if (_tabImages[i] != null)
                {
                    _tabImages[i].color = active
                        ? new Color(0.24f, 0.38f, 0.55f, 1f)
                        : new Color(0.15f, 0.16f, 0.19f, 1f);
                }

                if (_tabLabels[i] != null)
                {
                    _tabLabels[i].color = active
                        ? new Color(0.95f, 0.96f, 1f, 1f)
                        : new Color(0.68f, 0.7f, 0.74f, 1f);
                }
            }
        }

        // ------------------------------------------------------------------ очередь крафта

        /// <summary>Сколько заданий можно поставить в очередь на этой станции.</summary>
        public int QueueCapacity
        {
            get { return _station != null ? _station.MaxQueueSize : 1; }
        }

        private void BuildQueue()
        {
            int count = QueueCapacity;

            while (_queueSlots.Count > count)
            {
                CraftingQueueSlot last = _queueSlots[_queueSlots.Count - 1];
                _queueSlots.RemoveAt(_queueSlots.Count - 1);
                if (last != null) Destroy(last.gameObject);
            }

            while (_queueSlots.Count < count)
            {
                if (queueRoot == null || queueSlotTemplate == null) break;

                GameObject go = Instantiate(queueSlotTemplate, queueRoot);
                go.SetActive(true);

                CraftingQueueSlot slot = go.GetComponent<CraftingQueueSlot>();
                if (slot == null) continue;

                slot.Bind(this, _queueSlots.Count);
                _queueSlots.Add(slot);
            }

            for (int i = 0; i < _queueSlots.Count; i++)
            {
                if (_queueSlots[i] != null) _queueSlots[i].Bind(this, i);
            }

            RefreshQueue();
        }

        private void RefreshQueue()
        {
            CraftingManager manager = CraftingManager.Instance;
            IList<CraftJob> jobs = manager != null ? manager.Jobs : null;

            for (int i = 0; i < _queueSlots.Count; i++)
            {
                CraftingQueueSlot slot = _queueSlots[i];
                if (slot == null) continue;

                CraftJob job = null;
                if (jobs != null && i < jobs.Count) job = jobs[i];

                // считаем, сколько копий такого же рецепта стоит в очереди
                // и какая по счёту это копия - чтобы слоты читались однозначно
                int copyTotal = 1;
                int copyNumber = 1;
                if (job != null && job.recipe != null && jobs != null)
                {
                    copyTotal = 0;
                    for (int k = 0; k < jobs.Count; k++)
                    {
                        CraftJob other = jobs[k];
                        if (other == null || other.recipe == null) continue;
                        if (!CraftingManager.IsSameRecipe(other.recipe, job.recipe)) continue;

                        copyTotal++;
                        if (k == i) copyNumber = copyTotal;
                    }
                }

                slot.Refresh(job, i == 0 && job != null, copyNumber, copyTotal);
            }
        }

        /// <summary>Отменить задание в очереди (сырьё вернётся).</summary>
        public void CancelQueueSlot(int index)
        {
            CraftingManager manager = CraftingManager.Instance;
            if (manager == null) return;

            manager.CancelJobAt(index);
            RefreshQueue();
        }

        private void OnStationLevelChanged(CraftingStation station)
        {
            if (station != _station) return;

            UpdateTitle();
            BuildQueue();
            RefreshRows();
        }

        private void UpdateTitle()
        {
            if (titleLabel == null) return;

            int level = _station != null ? _station.level : 1;
            titleLabel.text = title + " · УР. " + level;
        }

        // ------------------------------------------------------------------ строки

        private void BuildRows()
        {
            CraftRecipe[] recipes = Resources.LoadAll<CraftRecipe>("Crafting/Recipes");
            List<CraftRecipe> sorted = new List<CraftRecipe>(recipes);
            sorted.Sort(CompareRecipes);

            BuildTabs(sorted);

            bool searching = !string.IsNullOrEmpty(_search);

            // показываем только рецепты активной категории (поиск ищет по всем)
            List<CraftRecipe> visible = new List<CraftRecipe>();
            for (int i = 0; i < sorted.Count; i++)
            {
                CraftRecipe recipe = sorted[i];

                if (!searching && _activeCategory != AllCategory && GroupOf(recipe.category) != _activeCategory)
                    continue;

                if (searching && !MatchesSearch(recipe))
                    continue;

                if (_onlyAvailable && !IsAvailableNow(recipe))
                    continue;

                visible.Add(recipe);
            }

            // пересоздаём строки, если состав рецептов изменился
            if (_rowCount != visible.Count)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i] != null) Destroy(_rows[i].gameObject);
                }
                _rows.Clear();
                _rowCount = visible.Count;

                if (rowTemplate != null && rowsRoot != null)
                {
                    for (int i = 0; i < visible.Count; i++)
                    {
                        GameObject go = Instantiate(rowTemplate, rowsRoot);
                        go.SetActive(true);

                        CraftingRecipeRow row = go.GetComponent<CraftingRecipeRow>();
                        if (row == null) continue;

                        row.Bind(visible[i], OnCraftClicked);
                        _rows.Add(row);
                    }
                }
            }
            else
            {
                for (int i = 0; i < _rows.Count && i < visible.Count; i++)
                {
                    _rows[i].Bind(visible[i], OnCraftClicked);
                }
            }
        }

        private void OnCraftClicked(CraftingRecipeRow row)
        {
            if (row == null || row.Recipe == null) return;

            CraftingManager manager = CraftingManager.Instance;
            if (manager == null) return;

            manager.StartCraft(row.Recipe, manager.CurrentStation);

            RefreshRows();
            RefreshQueue();
        }

        /// <summary>Поиск по названию рецепта и по названиям ингредиентов.</summary>
        private bool MatchesSearch(CraftRecipe recipe)
        {
            if (recipe == null) return false;

            if (ContainsSearch(recipe.DisplayName)) return true;

            for (int i = 0; i < recipe.ingredients.Count; i++)
            {
                CraftIngredient ing = recipe.ingredients[i];
                if (ing == null || ing.item == null) continue;
                if (ContainsSearch(ing.item.DisplayName)) return true;
            }

            return false;
        }

        private bool ContainsSearch(string text)
        {
            return !string.IsNullOrEmpty(text) &&
                   text.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool IsAvailableNow(CraftRecipe recipe)
        {
            CraftingManager manager = CraftingManager.Instance;
            if (manager == null) return false;

            string reason;
            // очередь не учитываем: иначе при полной очереди список был бы пуст
            return manager.CanCraft(recipe, _station, out reason, true);
        }

        private static int CompareRecipes(CraftRecipe a, CraftRecipe b)
        {
            int cat = string.Compare(a.category, b.category, System.StringComparison.Ordinal);
            if (cat != 0) return cat;
            return string.Compare(a.DisplayName, b.DisplayName, System.StringComparison.Ordinal);
        }

        public void RefreshRows()
        {
            CraftingManager manager = CraftingManager.Instance;
            PlayerInventory inv = PlayerInventory.Instance;

            for (int i = 0; i < _rows.Count; i++)
            {
                CraftingRecipeRow row = _rows[i];
                if (row == null) continue;

                bool canCraft = false;
                string reason = null;

                if (manager != null)
                {
                    manager.CanCraft(row.Recipe, _station, out reason);
                    canCraft = reason == null;
                }

                row.Refresh(canCraft, reason, inv);
            }

            RefreshQueue();

            if (hintLabel != null)
            {
                string cat = string.IsNullOrEmpty(_activeCategory) ? AllCategory : _activeCategory;

                if (manager != null && manager.CurrentJob != null)
                {
                    hintLabel.text = cat + " · крафт: " + manager.CurrentJob.recipe.DisplayName + "...";
                }
                else if (!string.IsNullOrEmpty(_search))
                {
                    hintLabel.text = "Поиск: " + _search + " · " + cat + " · ПКМ или ESC — закрыть";
                }
                else
                {
                    hintLabel.text = cat + " · ПКМ или ESC — закрыть";
                }
            }
        }

        // ------------------------------------------------------------------ курсор и управление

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
            Muryotaisu.MuryotaisuController player = FindObjectOfType<Muryotaisu.MuryotaisuController>();
            if (player != null) player.enabled = enabled;

            Muryotaisu.CameraController cam = FindObjectOfType<Muryotaisu.CameraController>();
            if (cam != null) cam.enabled = enabled;
        }

        private void Update()
        {
            if (!_isOpen) return;

            // пока окно открыто, курсор должен быть свободным:
            // иначе клики по вкладкам и кнопкам уходят в центр экрана
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }

            // ПКМ в кадре открытия окна - это тот самый клик, которым его открыли,
            // закрывать он не должен. Иначе окно открывается и сразу закрывается.
            bool openedThisFrame = Time.frameCount == _openFrame;

            if (!openedThisFrame && Input.GetMouseButtonDown(1))
            {
                Close();
            }
        }
    }
}
