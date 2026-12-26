using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Apocrife.Core;

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Менеджер поэтапной сборки автомобиля.
    ///
    /// Что делает:
    ///  - находит все CarPartSocket на кузове (включая вложенные объекты);
    ///  - группирует их по stageIndex и ведёт currentStage;
    ///  - переключает этап, когда все сокеты текущего этапа установлены;
    ///  - управляет World-Space Canvas над машиной: название этапа и список
    ///    недостающих деталей с прогрессом вида "Колесо: 1/4";
    ///  - по завершении сборки прячет UI и призраков и вызывает OnCarCompleted.
    ///
    /// ИЕРАРХИЯ ПРИМЕРА:
    ///
    ///   CarAssemblyRoot
    ///     ├── CarBody (кузов)          <- сокеты лежат здесь
    ///     │     ├── Socket_Underbody
    ///     │     └── Socket_Wheel_FL ...
    ///     └── AssemblyCanvas           <- World-Space Canvas + TMP
    ///           ├── StageTitle         <- TextMeshProUGUI
    ///           └── PartsList          <- TextMeshProUGUI
    ///
    /// Менеджер вешается на CarAssemblyRoot (или на кузов).
    /// </summary>
    [DisallowMultipleComponent]
    public class CarAssemblyManager : MonoBehaviour
    {
        // ------------------------------------------------------------------ события

        /// <summary>
        /// Событие завершения сборки. C# event (не UnityEvent) -
        /// подписчика можно получить в коде: manager.OnCarCompleted += MyHandler;
        /// </summary>
        public event Action<CarAssemblyManager> OnCarCompleted;

        /// <summary>
        /// Событие смены этапа: (менеджер, номер нового этапа).
        /// </summary>
        public event Action<CarAssemblyManager, int> OnStageChanged;

        /// <summary>
        /// Необязательный вариант того же события в виде UnityEvent -
        /// чтобы повесить обработчик прямо в инспекторе.
        /// </summary>
        [Serializable]
        public class CarCompletedEvent : UnityEvent
        {
        }

        /// <summary>UnityEvent-версия события завершения (для инспектора).</summary>
        public CarCompletedEvent onCarCompletedUnityEvent = new CarCompletedEvent();

        // ------------------------------------------------------------------ поля

        [Header("Сокеты")]
        [Tooltip("Сокеты, которые нужно найти. Пусто - ищутся все CarPartSocket в дочерних объектах")]
        public CarPartSocket[] sockets = new CarPartSocket[0];

        [Header("Интерфейс над машиной")]
        [Tooltip("World-Space Canvas над машиной. При завершении сборки скрывается. " +
                 "В нём показывается только короткая строка этапа - " +
                 "подробный список деталей живёт в экранной панели")]
        public GameObject worldCanvas;

        [Tooltip("TMP-текст с названием текущего этапа")]
        public TextMeshProUGUI stageTitleLabel;

        [Tooltip("TMP-текст со списком деталей и прогрессом (Колесо: 1/4). " +
                 "Если задан экранный список (screenPartsListLabel) - этот текст " +
                 "используется только как запасной вариант")]
        public TextMeshProUGUI partsListLabel;

        [Tooltip("Необязательный TMP-текст: что сейчас в руках у игрока " +
                 "и из какого слота хотбара. Показывает, почему деталь не ставится")]
        public TextMeshProUGUI heldItemLabel;

        [Header("Экранная панель (screen-space)")]
        [Tooltip("Компактная панель в углу экрана. В ней - подробный список деталей " +
                 "и подсказка, что ставить. Создаётся скриптом " +
                 "Apocrife/CarAssembly/Создать экранную панель")]
        public GameObject screenCanvas;

        [Tooltip("TMP-текст: номер этапа в экранной панели")]
        public TextMeshProUGUI screenStageLabel;

        [Tooltip("TMP-текст: подробный список деталей текущего этапа " +
                 "(Колесо: 1/4). Мелкий шрифт, не перекрывает машину")]
        public TextMeshProUGUI screenPartsListLabel;

        [Tooltip("TMP-текст: подсказка под прицелом " +
                 "(Установить: Колесо (слот 6) / В руках: ... / Установлено: ...)")]
        public TextMeshProUGUI screenHintLabel;

        [Header("Поведение")]
        [Tooltip("Показывать прогресс по этапам в тексте заголовка")]
        public bool showStageCounter = true;

        [Tooltip("Включать призраки сокетов текущего этапа при старте")]
        public bool showGhostsOnStart = false;

        [Header("Видимость панели по расстоянию")]
        [Tooltip("Радиус, в котором экранная панель сборки видна игроку, метры. " +
                 "Панель горит, пока игрок рядом с машиной, и гаснет, когда " +
                 "игрок отошёл дальше этого расстояния. " +
                 "0 или меньше - ограничения по расстоянию нет " +
                 "(панель видна всегда, как раньше)")]
        public float panelVisibleRadius = 10f;

        [Tooltip("Персонаж игрока, от которого считается расстояние до машины. " +
                 "Пусто - ищется автоматически через Apocrife.Core.PlayerLookup " +
                 "(тот же способ, которым проект ищет игрока в других системах)")]
        public Transform playerTransform;

        [Tooltip("Гасить экранную панель сборки, пока открыто другое окно " +
                 "(инвентарь, крафт, дев-меню) - чтобы панель не лезла " +
                 "поверх модального окна")]
        public bool hidePanelWhenOtherUiOpen = true;

        [Tooltip("Запас на гистерезис видимости панели, метры. " +
                 "Панель гаснет только когда игрок отошёл дальше " +
                 "panelVisibleRadius + этот запас, и снова загорается, " +
                 "когда игрок вернулся ближе panelVisibleRadius. " +
                 "Нужен, чтобы панель не мигала на самой границе радиуса")]
        public float panelVisibleHysteresis = 0.75f;

        [Tooltip("Полностью выключать объекты сокетов других этапов (не только " +
                 "коллайдеры). Дешевле по физике и надёжнее для наведения: " +
                 "луч вообще не может попасть в деталь будущего этапа. " +
                 "Выключено - отключаются только коллайдеры")]
        public bool deactivateSocketsOfOtherStages = true;

        // ------------------------------------------------------------------ состояние

        /// <summary>Текущий активный этап (номер, начиная с 0).</summary>
        public int CurrentStage { get; private set; }

        /// <summary>Все этапы, отсортированные по номеру.</summary>
        public List<int> Stages { get; private set; } = new List<int>();

        /// <summary>Сокеты текущего этапа.</summary>
        public List<CarPartSocket> CurrentStageSockets { get; private set; } = new List<CarPartSocket>();

        /// <summary>Сборка завершена.</summary>
        public bool IsCompleted { get; private set; }

        /// <summary>Список сокетов, отсортированный по этапу (для UI).</summary>
        private readonly List<CarPartSocket> _allSockets = new List<CarPartSocket>();

        /// <summary>
        /// Подавляет уведомления от сокетов на время загрузки и сброса.
        /// Без этого снятие детали во время чтения файла тут же записало бы
        /// обратно пустое состояние и затёрло бы сохранение.
        /// </summary>
        private bool _suppressSocketNotifications;

        /// <summary>Сокет под прицелом (цель наведения). null - под прицелом нет сокета.</summary>
        private CarPartSocket _targetedSocket;

        /// <summary>Идентификатор предмета, который сейчас в руках у игрока.</summary>
        private string _heldItemId = string.Empty;

        /// <summary>Показывать ли сейчас призраки сокетов текущего этапа.</summary>
        private bool _ghostsVisible = false;

        /// <summary>
        /// Игрок сейчас рядом с машиной (в пределах радиуса видимости панели).
        /// Нужен для гистерезиса: панель гаснет с запасом, чтобы не мигать
        /// на самой границе радиуса.
        /// </summary>
        private bool _playerNearCar = false;

        /// <summary>Сокет под прицелом (цель наведения).</summary>
        public CarPartSocket TargetedSocket { get { return _targetedSocket; } }

        /// <summary>Есть ли экранная панель (canvas в углу экрана).</summary>
        public bool HasScreenPanel { get { return screenCanvas != null && screenPartsListLabel != null; } }

        /// <summary>
        /// Видна ли сейчас экранная панель сборки.
        /// True - панель горит (игрок рядом с машиной, сборка не завершена).
        /// </summary>
        public bool IsScreenPanelVisible
        {
            get { return screenCanvas != null && screenCanvas.activeSelf; }
        }

        /// <summary>
        /// Расстояние от игрока до машины в метрах.
        /// Если игрока нет в сцене - бесконечность (панель гаснет).
        /// </summary>
        public float DistanceToPlayer
        {
            get
            {
                Transform player = ResolvePlayerTransform();
                if (player == null) return float.PositiveInfinity;
                return Vector3.Distance(player.position, transform.position);
            }
        }

        /// <summary>
        /// Идентификатор станции сборки. Пусто - берётся имя объекта менеджера.
        /// </summary>
        public string StationId
        {
            get
            {
                if (!string.IsNullOrEmpty(stationId)) return stationId.Trim();
                return gameObject != null ? gameObject.name : "station";
            }
        }

        /// <summary>
        /// Ключ станции: имя сцены + идентификатор станции.
        /// Именно по нему выбирается файл сохранения, поэтому у разных
        /// сцен и разных станций состояние не смешивается.
        /// </summary>
        public string StationKey
        {
            get
            {
                string sceneName = gameObject != null ? gameObject.scene.name : string.Empty;
                return CarAssemblySaveSystem.BuildStationKey(sceneName, StationId);
            }
        }

        /// <summary>Путь к файлу сохранения этой станции.</summary>
        public string StationSavePath
        {
            get { return CarAssemblySaveSystem.SavePathFor(StationKey); }
        }

        /// <summary>
        /// Работает ли эта станция в сцене.
        ///
        /// В сцене разрешена только одна станция сборки: если в сцене есть
        /// и основной префаб, и стенд, то работает одна из них (первая по
        /// пути в иерархии), а вторая отключается. Иначе были бы две
        /// системы этапов и двойная запись в сохранение по socketId.
        /// </summary>
        public bool IsActiveStation { get { return !_stationDisabled; } }

        /// <summary>
        /// Отключена ли станция из-за конфликта в сцене.
        /// </summary>
        private bool _stationDisabled;

        /// <summary>
        /// Главная станция сборки в сцене - та, которой принадлежит
        /// управление (сортировка по пути в иерархии: правило одинаковое
        /// в Edit Mode и в Play Mode, поэтому результат не зависит от
        /// порядка вызовов Awake).
        /// </summary>
        public static CarAssemblyManager FindPrimaryStation(Scene scene)
        {
            CarAssemblyManager[] all = FindObjectsOfType<CarAssemblyManager>(true);
            CarAssemblyManager best = null;
            string bestPath = null;
            bool bestActive = false;

            for (int i = 0; i < all.Length; i++)
            {
                CarAssemblyManager candidate = all[i];
                if (candidate == null) continue;
                if (candidate.gameObject.scene != scene) continue;

                string path = GetHierarchyPath(candidate.transform);
                bool active = candidate.gameObject.activeInHierarchy;

                bool better;
                if (best == null) better = true;
                // сначала побеждает активная станция: выключенный в сцене
                // основной префаб не должен "перехватывать" стенд
                else if (active != bestActive) better = active;
                else better = string.Compare(path, bestPath, StringComparison.Ordinal) < 0;

                if (!better) continue;

                best = candidate;
                bestPath = path;
                bestActive = active;
            }

            return best;
        }

        /// <summary>
        /// Путь объекта в иерархии сцены - для стабильной сортировки станций.
        /// </summary>
        private static string GetHierarchyPath(Transform tr)
        {
            if (tr == null) return string.Empty;

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            Transform current = tr;

            while (current != null)
            {
                if (sb.Length > 0) sb.Insert(0, '/');
                sb.Insert(0, current.name);
                current = current.parent;
            }

            return sb.ToString();
        }

        /// <summary>
        /// Проверить, нет ли в сцене другой станции сборки.
        /// Если есть - эта станция отключается: прячет интерфейс, гасит
        /// призраки и выключает коллайдеры сокетов, и не пишет сохранение.
        /// </summary>
        private void ResolveStationConflict()
        {
            CarAssemblyManager primary = FindPrimaryStation(gameObject.scene);
            if (primary == null || primary == this)
            {
                _stationDisabled = false;

                // мы - главная станция сцены: отключаем остальные.
                // Это нужно и для порядка "включили станцию позже":
                // та станция, что уже успела запуститься, сама себя
                // отключить не сможет - её Awake уже прошёл.
                DisableOtherStations();
                HideOtherStationsUi();
                return;
            }

            DisableAsSecondaryStation(primary);
        }

        /// <summary>
        /// Отключить остальные станции сцены (кроме текущей).
        /// </summary>
        private void DisableOtherStations()
        {
            CarAssemblyManager[] all = FindObjectsOfType<CarAssemblyManager>(true);

            for (int i = 0; i < all.Length; i++)
            {
                CarAssemblyManager other = all[i];
                if (other == null || other == this) continue;
                if (other.gameObject.scene != gameObject.scene) continue;

                other.DisableAsSecondaryStation(this);
            }
        }

        /// <summary>
        /// Отключить станцию из-за конфликта в сцене: прячем интерфейс,
        /// гасим призраки и выключаем коллайдеры сокетов. Станция перестаёт
        /// работать и перестаёт писать сохранение.
        /// </summary>
        internal void DisableAsSecondaryStation(CarAssemblyManager primary)
        {
            if (_stationDisabled) return;

            _stationDisabled = true;

            Debug.LogWarning("[CarAssembly] В сцене '" + gameObject.scene.name +
                             "' уже есть станция сборки '" + primary.name + "'. Станция '" + name +
                             "' отключена: две системы этапов в одной сцене дали бы двойную " +
                             "запись в сохранение по socketId. Удалите лишнюю станцию из сцены.",
                             this);

            if (worldCanvas != null) worldCanvas.SetActive(false);
            if (screenCanvas != null) screenCanvas.SetActive(false);

            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null) continue;

                s.SetGhostState(GhostState.Hidden);
                s.SetSocketColliderEnabled(false);
                s.SetSocketActive(false);
            }
        }

        /// <summary>
        /// Погасить интерфейс ДРУГИХ станций этой сцены.
        ///
        /// Зачем: у выключенной станции её Awake не вызывается, поэтому
        /// погасить своё меню она не может. Без этого в сцене висели бы
        /// две экранные панели сборки - от работающей и от отключённой.
        /// </summary>
        private void HideOtherStationsUi()
        {
            CarAssemblyManager[] all = FindObjectsOfType<CarAssemblyManager>(true);

            for (int i = 0; i < all.Length; i++)
            {
                CarAssemblyManager other = all[i];
                if (other == null || other == this) continue;
                if (other.gameObject.scene != gameObject.scene) continue;

                if (other.worldCanvas != null && other.worldCanvas.activeSelf)
                    other.worldCanvas.SetActive(false);

                if (other.screenCanvas != null && other.screenCanvas.activeSelf)
                    other.screenCanvas.SetActive(false);
            }
        }

        [Header("Сохранение")]
        [Tooltip("Сохранять состояние сборки в JSON рядом с inventory.json. " +
                 "При выключенном сброс сцены удаляет сохранение")]
        public bool saveStateToDisk = true;

        [Header("Идентификация станции")]
        [Tooltip("Устойчивый идентификатор станции сборки. Пусто - берётся имя " +
                 "объекта менеджера. Входит в имя файла сохранения вместе с " +
                 "именем сцены, поэтому у каждой станции своё состояние")]
        public string stationId = "";

        [Tooltip("Разрешить брать состояние из старого общего файла car_assembly.json " +
                 "(версия 1, один на проект). Нужно только старой сцене с уже " +
                 "собранной машиной: при первом запуске состояние переносится в " +
                 "собственный файл этой станции. У новых станций галочка снята - " +
                 "они начинают сборку с нуля")]
        public bool useLegacySaveAsFallback = false;

        // ------------------------------------------------------------------ жизненный цикл

        private void Awake()
        {
            CollectSockets();

            // станция в сцене может быть только одна: иначе получились бы
            // две системы этапов и двойная запись в сохранение по socketId
            ResolveStationConflict();
        }

        /// <summary>
        /// Каждый кадр обновляем видимость экранной панели.
        ///
        /// Панель привязана к расстоянию до машины, а не к наведению:
        /// игрок может стоять рядом и смотреть в сторону - список деталей
        /// всё равно должен читаться. Поэтому пересчёт идёт здесь, а не
        /// только в SetUIVisible (который зовёт интерактор).
        ///
        /// Мировой канвас над машиной сюда НЕ трогаем: он следует за
        /// наведением (SetUIVisible), иначе появился бы "шторка" над
        /// машиной, когда игрок смотрит в сторону.
        /// </summary>
        private void Update()
        {
            RefreshScreenPanelVisibility();
        }

        private void Start()
        {
            RebuildStages();

            // восстанавливаем состояние из файла ДО применения визуала,
            // чтобы установленные детали сразу получили правильный вид
            LoadFromDisk();

            ApplyStageVisuals();
            if (showGhostsOnStart) SetGhostsVisible(true);
            RefreshUI();

            if (!IsCompleted)
            {
                // world-строка этапа над машиной - только при наведении,
                // экранная панель в углу - весь ход сборки
                SetUIVisible(false);
            }
        }

        // ------------------------------------------------------------------ сбор сокетов

        /// <summary>
        /// Найти все сокеты: из массива в инспекторе + все CarPartSocket в дочерних объектах.
        /// </summary>
        public void CollectSockets()
        {
            _allSockets.Clear();

            if (sockets != null)
            {
                for (int i = 0; i < sockets.Length; i++)
                {
                    CarPartSocket s = sockets[i];
                    if (s == null) continue;
                    if (!_allSockets.Contains(s)) _allSockets.Add(s);
                }
            }

            CarPartSocket[] found = GetComponentsInChildren<CarPartSocket>(true);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] == null) continue;
                if (!_allSockets.Contains(found[i])) _allSockets.Add(found[i]);
            }

            // сортируем по этапу, потом по имени - чтобы порядок UI был стабильным
            _allSockets.Sort((a, b) =>
            {
                if (a.stageIndex != b.stageIndex) return a.stageIndex.CompareTo(b.stageIndex);
                return string.Compare(a.displayName, b.displayName, StringComparison.OrdinalIgnoreCase);
            });
        }

        /// <summary>
        /// Пересобрать список этапов и сокетов текущего этапа.
        /// </summary>
        public void RebuildStages()
        {
            Stages.Clear();
            for (int i = 0; i < _allSockets.Count; i++)
            {
                int stage = _allSockets[i].stageIndex;
                if (!Stages.Contains(stage)) Stages.Add(stage);
            }
            Stages.Sort();

            if (Stages.Count == 0)
            {
                CurrentStage = 0;
                CurrentStageSockets.Clear();
                return;
            }

            if (CurrentStage < Stages[0] || CurrentStage > Stages[Stages.Count - 1])
                CurrentStage = Stages[0];

            RebuildCurrentStageSockets();
        }

        private void RebuildCurrentStageSockets()
        {
            CurrentStageSockets.Clear();
            for (int i = 0; i < _allSockets.Count; i++)
            {
                if (_allSockets[i].stageIndex == CurrentStage) CurrentStageSockets.Add(_allSockets[i]);
            }
        }

        /// <summary>
        /// Сокеты заданного этапа.
        /// </summary>
        public List<CarPartSocket> GetStageSockets(int stageIndex)
        {
            List<CarPartSocket> result = new List<CarPartSocket>();
            for (int i = 0; i < _allSockets.Count; i++)
                if (_allSockets[i].stageIndex == stageIndex) result.Add(_allSockets[i]);
            return result;
        }

        // ------------------------------------------------------------------ этапы

        /// <summary>
        /// Перейти на следующий этап. Возвращает true, если переход состоялся.
        /// </summary>
        public bool AdvanceToNextStage()
        {
            if (IsCompleted) return false;
            if (Stages.Count == 0) return false;

            int index = Stages.IndexOf(CurrentStage);
            if (index < 0 || index >= Stages.Count - 1) return false;

            SetStage(Stages[index + 1]);
            return true;
        }

        /// <summary>
        /// Явно переключить этап (для отладки и переигрывания).
        /// </summary>
        public void SetStage(int stageIndex)
        {
            if (!Stages.Contains(stageIndex))
            {
                Debug.LogWarning("[CarAssembly] Этап " + stageIndex + " не найден среди сокетов.", this);
                return;
            }

            CurrentStage = stageIndex;
            RebuildCurrentStageSockets();
            ApplyStageVisuals();
            RefreshUI();

            if (OnStageChanged != null) OnStageChanged(this, CurrentStage);
        }

        /// <summary>
        /// Все сокеты текущего этапа установлены?
        /// </summary>
        public bool IsCurrentStageComplete()
        {
            if (CurrentStageSockets.Count == 0) return false;
            for (int i = 0; i < CurrentStageSockets.Count; i++)
                if (!CurrentStageSockets[i].isInstalled) return false;
            return true;
        }

        /// <summary>
        /// Установленная деталь сообщает менеджеру: обновляем UI,
        /// проверяем завершение этапа и всей сборки.
        /// </summary>
        public void NotifySocketInstalled(CarPartSocket socket)
        {
            if (socket == null) return;
            if (_suppressSocketNotifications) return;

            RefreshUI();

            if (IsCurrentStageComplete())
            {
                // этап закрыт - пробуем перейти на следующий
                if (!AdvanceToNextStage())
                {
                    CompleteAssembly();
                }
            }

            // сохраняем состояние после всех изменений (установка детали
            // и возможный переход на следующий этап), чтобы прогресс
            // не потерялся при выходе из сцены
            SaveToDisk();
        }

        /// <summary>
        /// Изменение сокета без установки (сняли деталь) - обновляем UI
        /// и пересчитываем признак завершения сборки: после снятия детали
        /// сборка больше не завершена.
        /// </summary>
        public void NotifySocketChanged(CarPartSocket socket)
        {
            if (socket == null) return;
            if (_suppressSocketNotifications) return;

            if (IsCompleted)
            {
                IsCompleted = false;

                // сняли деталь - машина снова становится статичной
                ReturnToAssemblyStand();

                // если сняли деталь - возвращаемся на её этап,
                // иначе игрок увидит пустой UI закрытой сборки
                if (socket.stageIndex < CurrentStage || !Stages.Contains(CurrentStage))
                {
                    CurrentStage = socket.stageIndex;
                    RebuildCurrentStageSockets();
                }
            }

            ApplyStageVisuals();
            RefreshUI();
            SaveToDisk();
        }

        /// <summary>
        /// Завершение сборки: гасим интерфейс и призраков, снимаем всё,
        /// что мешает машине ездить, и вызываем событие.
        /// </summary>
        public void CompleteAssembly()
        {
            bool firstCompletion = !IsCompleted;
            IsCompleted = true;

            HideAllGhosts();

            // снимаем всё, что мешало машине двигаться
            ReleaseForDriving();

            if (!firstCompletion) return;

            if (OnCarCompleted != null) OnCarCompleted(this);
            if (onCarCompletedUnityEvent != null) onCarCompletedUnityEvent.Invoke();

            Debug.Log("[CarAssembly] Сборка автомобиля завершена.", this);
        }

        /// <summary>
        /// После полной сборки снимаем всё, что мешает машине двигаться.
        ///
        /// Что делается:
        ///  1. гасится интерфейс сборки (и world-space канвас над машиной,
        ///     и экранная панель в углу экрана);
        ///  2. выключаются все сокеты вместе с призраками и
        ///     коллайдерами-триггерами (слой CarGhost);
        ///  3. Rigidbody машины перестаёт быть кинематическим, включается
        ///     гравитация, снимаются ограничения;
        ///  4. включаются WheelCollider'ы;
        ///  5. визуальные узлы колёс возвращаются в WRXCarController.
        ///
        /// Пункт 5 важен: пока коллайдеры колёс выключены, GetWorldPose
        /// возвращает (0,0,0), и контроллер увёл бы обод из арки. Ссылки на
        /// визуальные узлы хранит CarWheelVisuals - он создаётся при сборке
        /// префаба. Сам класс WRXCarController не меняется: используются его
        /// публичные поля frontMeshes/rearMeshes.
        /// </summary>
        public void ReleaseForDriving()
        {
            // 1. интерфейс сборки
            if (worldCanvas != null) worldCanvas.SetActive(false);
            if (screenCanvas != null) screenCanvas.SetActive(false);

            // 2. сокеты, призраки и коллайдеры-триггеры
            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null) continue;

                s.SetGhostState(GhostState.Hidden);
                s.SetSocketColliderEnabled(false);
                s.SetSocketActive(false);
            }

            Rigidbody rb = GetComponentInChildren<Rigidbody>(true);
            Transform carRoot = rb != null ? rb.transform : null;

            if (carRoot != null)
            {
                Transform socketsRoot = carRoot.Find("Sockets");
                if (socketsRoot != null) socketsRoot.gameObject.SetActive(false);
            }

            // 3. ходовые свойства
            if (rb != null)
            {
                SnapToGround(rb);

                rb.isKinematic = false;
                rb.useGravity = true;
                rb.constraints = RigidbodyConstraints.None;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
            }

            // 4. коллайдеры колёс
            CarWheelVisuals visuals = GetComponentInChildren<CarWheelVisuals>(true);
            if (visuals != null)
            {
                visuals.SetWheelCollidersEnabled(true);

                // 5. возвращаем визуальные узлы колёс контроллеру машины
                WRXCarController controller = GetComponentInChildren<WRXCarController>(true);
                if (controller != null)
                {
                    visuals.BindToController(controller);
                    Debug.Log("[CarAssembly] Ходовые свойства включены: Rigidbody динамический, " +
                              "гравитация вкл., коллайдеры колёс активны, обод снова под контроллером.",
                              this);
                }
            }
            else
            {
                WheelCollider[] wheels = GetComponentsInChildren<WheelCollider>(true);
                for (int i = 0; i < wheels.Length; i++)
                    if (wheels[i] != null) wheels[i].enabled = true;
            }
        }

        /// <summary>
        /// Включить узел "Sockets" в корне кузова.
        ///
        /// ПОЧЕМУ ЭТО НУЖНО:
        /// при завершении сборки узел "Sockets" выключается - чтобы сокеты
        /// и их коллайдеры не мешали езде на готовой машине. Но после сброса
        /// сборки (Reset Assembly) или после загрузки незавершённого
        /// состояния узел должен снова включиться: иначе сокеты остаются
        /// выключенными в ИЕРАРХИИ (их activeSelf = true, но родитель
        /// выключен), их коллайдеры не участвуют в физике, и навестись
        /// на деталь и установить её невозможно.
        /// </summary>
        private void EnsureSocketsRootActive()
        {
            Rigidbody rb = GetComponentInChildren<Rigidbody>(true);
            Transform carRoot = rb != null ? rb.transform : null;
            if (carRoot == null) return;

            Transform socketsRoot = carRoot.Find("Sockets");
            if (socketsRoot != null && !socketsRoot.gameObject.activeSelf)
                socketsRoot.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------------ призраки

        /// <summary>
        /// Применить визуальные состояния призраков для текущего этапа.
        /// Установленные сокеты прячутся, остальные показываются (Neutral).
        ///
        /// ГЛАВНОЕ ПРАВИЛО ЭТОЙ МЕТОДА:
        /// активны (в смысле физики и наведения) ТОЛЬКО сокеты текущего этапа.
        ///  - сокеты других этапов выключаются целиком (или хотя бы их
        ///    коллайдеры) - иначе вокруг машины висят десятки боксов, которые
        ///    толкают игрока, мешают камере и подсвечивают чужие детали;
        ///  - луч наведения попадает только в деталь текущего этапа, поэтому
        ///    E всегда ставит ту деталь, которую можно поставить сейчас.
        /// </summary>
        public void ApplyStageVisuals()
        {
            // узел "Sockets" должен быть включён, пока сборка не закончена:
            // при завершении сборки он выключается (ReleaseForDriving),
            // но после сброса сборки или загрузки незавершённого состояния
            // его нужно включить обратно - иначе сокеты останутся
            // выключенными в иерархии, их коллайдеры не будут работать
            // и навестись на деталь будет невозможно.
            EnsureSocketsRootActive();

            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null) continue;

                bool inCurrentStage = s.stageIndex == CurrentStage;

                if (s.isInstalled)
                {
                    s.SetGhostState(GhostState.Installed);
                    s.SetSocketColliderEnabled(false);
                    continue;
                }

                // коллайдеры остаются только у сокетов текущего этапа
                s.SetSocketColliderEnabled(inCurrentStage);

                // весь объект сокета выключаем у остальных этапов:
                // призрак, коллайдеры и сам объект перестают участвовать в игре
                if (deactivateSocketsOfOtherStages)
                    s.SetSocketActive(inCurrentStage);
            }

            // состояние призраков считается одним правилом - RefreshGhosts
            RefreshGhosts();
        }

        /// <summary>
        /// Включить призраки всех неустановленных сокетов текущего этапа.
        /// </summary>
        public void ShowCurrentStageGhosts()
        {
            for (int i = 0; i < CurrentStageSockets.Count; i++)
            {
                CarPartSocket s = CurrentStageSockets[i];
                if (s == null || s.isInstalled) continue;
                s.SetGhostState(GhostState.Neutral);
            }
        }

        /// <summary>
        /// Скрыть призраки всех сокетов.
        /// </summary>
        public void HideAllGhosts()
        {
            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null) continue;
                if (s.isInstalled) continue;
                s.SetGhostState(GhostState.Hidden);
            }
        }

        /// <summary>
        /// Подсветить сокеты, подходящие под предмет в руках.
        /// itemId - идентификатор предмета в руках (пустая строка - ничего не подсвечивать).
        /// </summary>
        public void HighlightSocketsForItem(string itemId)
        {
            SetHeldItemId(itemId);
        }

        /// <summary>
        /// Запомнить предмет, который сейчас в руках, и пересчитать подсветку.
        /// </summary>
        public void SetHeldItemId(string itemId)
        {
            string id = itemId ?? string.Empty;
            if (_heldItemId == id) return;

            _heldItemId = id;
            RefreshGhosts();
        }

        /// <summary>
        /// Сокет под прицелом - цель наведения.
        /// Именно он подсвечивается ярко-жёлтым призраком.
        /// </summary>
        public void SetTargetedSocket(CarPartSocket socket)
        {
            if (_targetedSocket == socket) return;

            _targetedSocket = socket;
            RefreshGhosts();
        }

        /// <summary>
        /// Показывать ли призраки сокетов текущего этапа.
        /// </summary>
        public void SetGhostsVisible(bool visible)
        {
            if (_ghostsVisible == visible) return;

            _ghostsVisible = visible;
            RefreshGhosts();
        }

        /// <summary>
        /// Пересчитать визуальное состояние призраков всех сокетов.
        ///
        /// Правила (одно правило на все сокеты - раньше состояние призрака
        /// считалось в трёх разных местах и путалось):
        ///  - установленная деталь -> Installed (призрак выключен);
        ///  - сокет под прицелом -> Targeted (ярко-жёлтый) - это цель наведения;
        ///  - сокет, которому соответствует предмет в руках -> Highlighted (зелёный);
        ///  - остальные сокеты текущего этапа -> Neutral (синий, полупрозрачный);
        ///  - сокеты других этапов и выключенные призраки -> Hidden.
        /// </summary>
        public void RefreshGhosts()
        {
            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null) continue;

                if (s.isInstalled)
                {
                    s.SetGhostState(GhostState.Installed);
                    continue;
                }

                if (s == _targetedSocket)
                {
                    s.SetGhostState(GhostState.Targeted);
                    continue;
                }

                if (s.stageIndex != CurrentStage || !_ghostsVisible)
                {
                    s.SetGhostState(GhostState.Hidden);
                    continue;
                }

                s.SetGhostState(s.MatchesItem(_heldItemId) ? GhostState.Highlighted : GhostState.Neutral);
            }
        }

        // ------------------------------------------------------------------ интерфейс

        /// <summary>
        /// Показать или скрыть интерфейс сборки.
        ///
        /// РАЗДЕЛЬНОЕ ПОВЕДЕНИЕ (правка по итогам проверки в Play Mode):
        ///  - world-space канвас над машиной следует за наведением: пока
        ///    взгляд на машине - видно строку этапа, уведи взгляд - гаснет;
        ///  - экранная панель в углу экрана НЕ гаснет при уводе взгляда.
        ///    Она маленькая, стоит в углу и машину не перекрывает, поэтому
        ///    список деталей должен читаться весь ход сборки (иначе на 5-м
        ///    этапе с 14 позициями игрок вообще не видел прогресс, если
        ///    смотрел в сторону).
        ///
        /// НО: панель видна ТОЛЬКО рядом с машиной (panelVisibleRadius).
        /// Игрок отошёл - панель гаснет (RefreshScreenPanelVisibility).
        ///
        /// После полной сборки погашаются оба канваса (IsCompleted).
        /// </summary>
        public void SetUIVisible(bool visible)
        {
            if (IsCompleted) visible = false;

            // отключённая станция не показывает интерфейс
            if (!IsActiveStation) visible = false;

            if (worldCanvas != null && worldCanvas.activeSelf != visible)
                worldCanvas.SetActive(visible);

            RefreshScreenPanelVisibility();
        }

        /// <summary>
        /// Обновить видимость экранной панели сборки по расстоянию до машины.
        ///
        /// Панель горит, когда:
        ///  - сборка не завершена;
        ///  - игрок в пределах panelVisibleRadius от машины;
        ///  - не открыто другое модальное окно (инвентарь/крафт/дев-меню).
        ///
        /// Общий метод для всех мест, которые включают/выключают панель:
        /// и SetUIVisible, и сброс сборки, и пофреймовый осмотр.
        /// </summary>
        public void RefreshScreenPanelVisibility()
        {
            if (screenCanvas == null) return;

            // отключённая станция (конфликт в сцене) не показывает панель:
            // иначе в сцене висели бы две панели сборки
            bool visible = IsActiveStation && !IsCompleted && HasScreenPanel && IsPlayerNearCar() &&
                           (!hidePanelWhenOtherUiOpen || !IsOtherUiOpen());

            if (screenCanvas.activeSelf != visible)
                screenCanvas.SetActive(visible);
        }

        /// <summary>
        /// Рядом ли игрок с машиной (в пределах panelVisibleRadius).
        ///
        /// Расстояние считается от ПЕРСОНАЖА (PlayerLookup), а не от
        /// объекта инвентаря: объект инвентаря живёт рядом с машиной и
        /// всегда давал бы нулевое расстояние.
        ///
        /// Гистерезис: если игрок сейчас рядом - панель держится, пока
        /// расстояние не станет больше радиуса + запас. Это исключает
        /// мигание панели на самой границе радиуса.
        /// </summary>
        public bool IsPlayerNearCar()
        {
            // радиус <= 0 - ограничение по расстоянию выключено
            if (panelVisibleRadius <= 0f)
            {
                _playerNearCar = true;
                return true;
            }

            Transform player = ResolvePlayerTransform();
            if (player == null)
            {
                // игрока нет в сцене - панель гаснет
                _playerNearCar = false;
                return false;
            }

            float distance = Vector3.Distance(player.position, transform.position);
            float limit = _playerNearCar ? panelVisibleRadius + panelVisibleHysteresis : panelVisibleRadius;

            _playerNearCar = distance <= limit;
            return _playerNearCar;
        }

        /// <summary>
        /// Персонаж игрока, от которого считается расстояние до машины.
        /// Если поле playerTransform не назначено - берётся персонаж,
        /// которого находит PlayerLookup (тот же поиск, что и в инвентаре
        /// и в системе крафта).
        /// </summary>
        private Transform ResolvePlayerTransform()
        {
            if (playerTransform != null) return playerTransform;
            return PlayerLookup.Find();
        }

        /// <summary>
        /// Открыто ли другое модальное окно (инвентарь/крафт/дев-меню).
        /// Пока оно открыто, панель сборки не нужна - и не должна лезть
        /// поверх него.
        /// </summary>
        private static bool IsOtherUiOpen()
        {
            if (Apocrife.Inventory.InventoryUI.AnyOpen) return true;
            if (Apocrife.Crafting.CraftingUI.AnyOpen) return true;
            if (Apocrife.Dev.DevMenu.AnyOpen) return true;
            return false;
        }

        /// <summary>
        /// Обновить строку "что в руках" (необязательный TMP-текст).
        /// Нужна, чтобы игрок видел, какой предмет в руках и из какого слота
        /// хотбара он взят - иначе непонятно, почему деталь не ставится.
        /// </summary>
        public void SetHeldItemInfo(string text)
        {
            if (heldItemLabel != null) heldItemLabel.text = text ?? string.Empty;
        }

        /// <summary>
        /// Подсказка под прицелом: что именно игрок сейчас ставит.
        /// ("Установить: Колесо (слот 6)" / "Установлено: Колесо")
        /// </summary>
        public void SetHint(string text)
        {
            if (screenHintLabel != null) screenHintLabel.text = text ?? string.Empty;
        }

        /// <summary>
        /// Пересобрать текст интерфейса.
        ///
        /// РАСПОЛОЖЕНИЕ ТЕКСТА:
        ///  - подробный список деталей живёт в экранной панели в углу экрана
        ///    (мелкий шрифт, не перекрывает машину);
        ///  - world-space канвас над машиной показывает ТОЛЬКО короткую
        ///    строку этапа ("Этап 5 / 5") - раньше там был весь список, и на
        ///    5-м этапе (14 позиций) текст закрывал машину целиком.
        ///
        /// Если экранной панели нет - список остаётся в world-space канвасе
        /// (запасной вариант для сцен без панели).
        /// </summary>
        public void RefreshUI()
        {
            string title = BuildStageTitle();
            string list = BuildPartsList();

            if (stageTitleLabel != null)
                stageTitleLabel.text = title;

            if (partsListLabel != null)
                partsListLabel.text = HasScreenPanel ? string.Empty : list;

            if (screenStageLabel != null)
                screenStageLabel.text = title;

            if (screenPartsListLabel != null)
                screenPartsListLabel.text = HasScreenPanel ? BuildPartsListDetailed() : list;
        }

        private string BuildStageTitle()
        {
            if (Stages.Count == 0) return "Сборка";

            int index = Stages.IndexOf(CurrentStage);
            int stageNumber = index + 1;

            if (showStageCounter)
                return "Этап " + stageNumber + " / " + Stages.Count;

            return "Этап " + stageNumber;
        }

        /// <summary>
        /// Список деталей текущего этапа с прогрессом вида "Колесо: 1/4".
        /// Детали с одинаковым displayName группируются (4 колеса - одна строка).
        /// </summary>
        private string BuildPartsList()
        {
            if (CurrentStageSockets.Count == 0) return string.Empty;

            // группируем по названию
            List<string> names = new List<string>();
            List<int> installed = new List<int>();
            List<int> total = new List<int>();

            for (int i = 0; i < CurrentStageSockets.Count; i++)
            {
                CarPartSocket s = CurrentStageSockets[i];
                if (s == null) continue;

                string name = string.IsNullOrEmpty(s.displayName) ? s.requiredItemId : s.displayName;

                int index = names.IndexOf(name);
                if (index < 0)
                {
                    names.Add(name);
                    installed.Add(0);
                    total.Add(0);
                    index = names.Count - 1;
                }

                total[index]++;
                if (s.isInstalled) installed[index]++;
            }

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < names.Count; i++)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(names[i]);
                sb.Append(": ");
                sb.Append(installed[i]);
                sb.Append('/');
                sb.Append(total[i]);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Подробный список деталей текущего этапа - ОДНА СТРОКА НА КАЖДЫЙ
        /// СОКЕТ ("[x] Тормоза (переднее левое)").
        ///
        /// Зачем он нужен рядом с grouped-списком: на 5-м этапе 14 сокетов,
        /// и игрок должен видеть каждую позицию (в том числе парные детали:
        /// 4 колеса, 4 тормоза, 2 фары и т.д.), а не семь сводных строк.
        /// Шрифт в экранной панели мелкий, список стоит в углу экрана и
        /// машину не перекрывает - поэтому 14 строк читаются нормально.
        /// </summary>
        private string BuildPartsListDetailed()
        {
            if (CurrentStageSockets.Count == 0) return string.Empty;

            List<CarPartSocket> ordered = new List<CarPartSocket>();
            for (int i = 0; i < CurrentStageSockets.Count; i++)
                if (CurrentStageSockets[i] != null) ordered.Add(CurrentStageSockets[i]);

            // сортировка: по названию, затем по положению (левое раньше правого)
            ordered.Sort((a, b) =>
            {
                string na = string.IsNullOrEmpty(a.displayName) ? a.requiredItemId : a.displayName;
                string nb = string.IsNullOrEmpty(b.displayName) ? b.requiredItemId : b.displayName;

                int cmp = string.Compare(na, nb, StringComparison.OrdinalIgnoreCase);
                if (cmp != 0) return cmp;

                int ra = PositionRank(a.SocketId);
                int rb = PositionRank(b.SocketId);
                if (ra != rb) return ra.CompareTo(rb);

                return string.Compare(a.SocketId, b.SocketId, StringComparison.OrdinalIgnoreCase);
            });

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < ordered.Count; i++)
            {
                CarPartSocket s = ordered[i];

                if (sb.Length > 0) sb.Append('\n');

                sb.Append(s.isInstalled ? "[x] " : "[ ] ");

                string name = string.IsNullOrEmpty(s.displayName) ? s.requiredItemId : s.displayName;
                sb.Append(name);

                string position = PositionText(s.SocketId);
                if (!string.IsNullOrEmpty(position))
                {
                    sb.Append(" (");
                    sb.Append(position);
                    sb.Append(")");
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Человекочитаемое положение детали по id сокета
        /// ("wheel_fl" -> "переднее левое").
        /// </summary>
        private static string PositionText(string socketId)
        {
            if (string.IsNullOrEmpty(socketId)) return string.Empty;

            int index = socketId.LastIndexOf('_');
            if (index < 0 || index + 1 >= socketId.Length) return string.Empty;

            switch (socketId.Substring(index + 1).ToLowerInvariant())
            {
                case "fl": return "переднее левое";
                case "fr": return "переднее правое";
                case "rl": return "заднее левое";
                case "rr": return "заднее правое";
                case "l": return "левое";
                case "r": return "правое";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Порядок вывода парных деталей: левое раньше правого.
        /// </summary>
        private static int PositionRank(string socketId)
        {
            if (string.IsNullOrEmpty(socketId)) return 9;

            int index = socketId.LastIndexOf('_');
            if (index < 0 || index + 1 >= socketId.Length) return 9;

            switch (socketId.Substring(index + 1).ToLowerInvariant())
            {
                case "fl": return 0;
                case "fr": return 1;
                case "rl": return 2;
                case "rr": return 3;
                case "l": return 4;
                case "r": return 5;
                default: return 9;
            }
        }

        // ------------------------------------------------------------------ сохранение

        /// <summary>
        /// Записать состояние сборки в JSON (рядом с inventory.json).
        ///
        /// Сохраняется:
        ///  - факт установки детали по каждому сокету (по устойчивому id,
        ///    а не по индексу в массиве - порядок сокетов может измениться);
        ///  - номер текущего этапа.
        /// </summary>
        /// <summary>Список установленных деталей (socketId) для сетевой синхронизации.</summary>
        public string SerializeInstalledParts()
        {
            CollectSockets();
            List<string> ids = new List<string>(_allSockets.Count);
            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null || !s.isInstalled) continue;
                if (string.IsNullOrEmpty(s.SocketId)) continue;
                ids.Add(s.SocketId);
            }
            return string.Join(";", ids.ToArray());
        }

        /// <summary>Применить состояние сборки, полученное с другого клиента.</summary>
        public void ApplyRemoteInstalledParts(string ids)
        {
            if (!IsActiveStation) return;
            CollectSockets();

            HashSet<string> wanted = new HashSet<string>();
            if (!string.IsNullOrEmpty(ids))
            {
                string[] parts = ids.Split(';');
                for (int i = 0; i < parts.Length; i++)
                    if (!string.IsNullOrEmpty(parts[i])) wanted.Add(parts[i]);
            }

            bool wasCompleted = IsCompleted;

            _suppressSocketNotifications = true;
            try
            {
                for (int i = 0; i < _allSockets.Count; i++)
                {
                    CarPartSocket s = _allSockets[i];
                    if (s == null) continue;

                    bool shouldBeInstalled = wanted.Contains(s.SocketId);
                    if (shouldBeInstalled && !s.isInstalled) s.RestoreInstalledState();
                    else if (!shouldBeInstalled && s.isInstalled) s.Uninstall();
                }

                bool allInstalled = _allSockets.Count > 0;
                for (int i = 0; i < _allSockets.Count; i++)
                {
                    if (_allSockets[i] == null) continue;
                    if (!_allSockets[i].isInstalled) { allInstalled = false; break; }
                }
                IsCompleted = allInstalled;

                if (Stages.Count > 0)
                {
                    int stage = Stages[Stages.Count - 1];
                    for (int i = 0; i < Stages.Count; i++)
                    {
                        int si = Stages[i];
                        bool complete = true;
                        for (int k = 0; k < _allSockets.Count; k++)
                        {
                            CarPartSocket s = _allSockets[k];
                            if (s == null || s.stageIndex != si) continue;
                            if (!s.isInstalled) { complete = false; break; }
                        }
                        if (!complete) { stage = si; break; }
                    }
                    CurrentStage = stage;
                }
                RebuildCurrentStageSockets();
            }
            finally
            {
                _suppressSocketNotifications = false;
            }

            if (IsCompleted)
            {
                CompleteAssembly();
            }
            else
            {
                if (wasCompleted) ReturnToAssemblyStand();
                ApplyStageVisuals();
                RefreshUI();
            }
        }

        public void SaveToDisk()
        {
            if (!saveStateToDisk) return;

            // отключённая станция (конфликт в сцене) не пишет сохранение:
            // иначе две станции дрались бы за один и тот же файл
            if (!IsActiveStation) return;

            CarAssemblySaveFile file = new CarAssemblySaveFile();
            file.version = CarAssemblySaveSystem.SaveVersion;
            file.stationId = StationId;
            file.sceneName = gameObject.scene.name;
            file.currentStage = CurrentStage;
            file.sockets = new List<CarAssemblySocketSaveEntry>();

            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null) continue;

                CarAssemblySocketSaveEntry entry = new CarAssemblySocketSaveEntry();
                entry.id = s.SocketId;
                entry.installed = s.isInstalled;
                file.sockets.Add(entry);
            }

            CarAssemblySaveSystem.Save(file, StationKey);
        }

        /// <summary>
        /// Загрузить состояние сборки из JSON.
        /// Восстанавливает установленные детали, текущий этап и состояние UI.
        /// Возвращает true, если сохранение было найдено и применено.
        /// </summary>
        public bool LoadFromDisk()
        {
            if (!saveStateToDisk) return false;
            if (!IsActiveStation) return false;

            bool loadedFromLegacy;
            CarAssemblySaveFile file = CarAssemblySaveSystem.Load(StationKey, useLegacySaveAsFallback,
                out loadedFromLegacy);
            if (file == null) return false;

            // на время чтения отключаем уведомления от сокетов:
            // снятие детали иначе сразу записало бы обратно пустое состояние
            _suppressSocketNotifications = true;

            try
            {
                // сначала снимаем всё, что было установлено в сцене,
                // чтобы состояние точно соответствовало файлу
                for (int i = 0; i < _allSockets.Count; i++)
                {
                    CarPartSocket s = _allSockets[i];
                    if (s == null) continue;
                    if (s.isInstalled) s.Uninstall();
                }

                IsCompleted = false;

                // восстанавливаем установленные сокеты по устойчивому id
                for (int i = 0; i < file.sockets.Count; i++)
                {
                    CarAssemblySocketSaveEntry entry = file.sockets[i];
                    if (entry == null || string.IsNullOrEmpty(entry.id)) continue;
                    if (!entry.installed) continue;

                    CarPartSocket socket = FindSocketById(entry.id);
                    if (socket == null)
                    {
                        Debug.LogWarning("[CarAssembly] Сокет из сохранения не найден: " + entry.id, this);
                        continue;
                    }

                    socket.RestoreInstalledState();
                }

                // восстанавливаем текущий этап
                if (Stages.Count > 0 && Stages.Contains(file.currentStage))
                {
                    CurrentStage = file.currentStage;
                }
                else if (Stages.Count > 0)
                {
                    CurrentStage = Stages[0];
                }

                RebuildCurrentStageSockets();

                // если все детали установлены - сборка уже завершена
                bool allInstalled = true;
                for (int i = 0; i < _allSockets.Count; i++)
                {
                    if (_allSockets[i] == null) continue;
                    if (!_allSockets[i].isInstalled) { allInstalled = false; break; }
                }
                IsCompleted = allInstalled && _allSockets.Count > 0;
            }
            finally
            {
                _suppressSocketNotifications = false;
            }

            ApplyStageVisuals();
            RefreshUI();

            if (loadedFromLegacy)
            {
                // Миграция: состояние из старого общего файла переносим
                // в собственный файл станции. С этого момента станция
                // полностью самостоятельна: старый файл её больше не касается.
                SaveToDisk();

                Debug.Log("[CarAssembly] Старое общее сохранение (" + CarAssemblySaveSystem.LegacyFileName +
                          ") перенесено в файл станции: " + StationSavePath, this);
            }

            if (IsCompleted)
            {
                // сборка уже собрана (загрузили её из файла) - машина
                // должна ездить: гасим UI, снимаем блокировки
                CompleteAssembly();
            }

            return true;
        }

        /// <summary>
        /// Найти сокет по устойчивому идентификатору.
        /// </summary>
        public CarPartSocket FindSocketById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;

            for (int i = 0; i < _allSockets.Count; i++)
            {
                CarPartSocket s = _allSockets[i];
                if (s == null) continue;
                if (string.Equals(s.SocketId, id, StringComparison.Ordinal)) return s;
            }

            return null;
        }

        /// <summary>
        /// Путь к СТАРОМУ общему файлу сохранения (для справки и отладки).
        /// Файл конкретной станции - см. StationSavePath.
        /// </summary>
        public static string SaveFilePath => CarAssemblySaveSystem.SavePath;

        // ------------------------------------------------------------------ сброс

        /// <summary>
        /// Полный сброс сборки: снять все детали, вернуть первый этап,
        /// скрыть UI и удалить сохранение (иначе после сброса сборка
        /// восстановилась бы из файла). Нужно, чтобы сцену можно было переиграть.
        /// </summary>
        [ContextMenu("Reset Assembly")]
        public void ResetAssembly()
        {
            // на время сброса отключаем уведомления - они бы записали
            // промежуточное состояние в файл
            _suppressSocketNotifications = true;

            try
            {
                for (int i = 0; i < _allSockets.Count; i++)
                {
                    CarPartSocket s = _allSockets[i];
                    if (s == null) continue;
                    if (s.isInstalled) s.Uninstall();
                    else s.SetGhostState(GhostState.Hidden);
                }

                IsCompleted = false;

                if (Stages.Count > 0) CurrentStage = Stages[0];
                RebuildCurrentStageSockets();
            }
            finally
            {
                _suppressSocketNotifications = false;
            }

            ApplyStageVisuals();
            RefreshUI();

            if (worldCanvas != null) worldCanvas.SetActive(false);

            // панель - по тем же правилам, что и во время сборки:
            // только если игрок рядом с машиной
            RefreshScreenPanelVisibility();

            // машина снова становится статичной (обратно на сборочный стенд)
            ReturnToAssemblyStand();

            // Сохранение ЭТОЙ станции тоже сбрасываем - иначе следующий
            // запуск восстановил бы состояние, которое игрок только что
            // сбросил. Удаляется только файл этой станции: сохранения
            // других сцен и станций не трогаем.
            CarAssemblySaveSystem.Delete(StationKey);

            // Сразу записываем пустое состояние. Пока файл существует,
            // станция не читает старый общий файл (fallback) - иначе
            // сброшенная сцена снова открылась бы "уже собранной".
            SaveToDisk();
        }

        /// <summary>
        /// Опустить машину на землю перед включением физики.
        ///
        /// Во время сборки машина стоит на сборочном стенде - её колёса
        /// висят на 0.46 м выше земли (смещение контейнера CarBody в префабе).
        /// Если включить гравитацию без опускания, машина просто падает
        /// на полпути. Здесь считается нижняя точка колёс и под неё
        /// ищется земля, после чего Rigidbody сдвигается по вертикали.
        /// </summary>
        private void SnapToGround(Rigidbody rb)
        {
            if (rb == null) return;

            WheelCollider[] wheels = GetComponentsInChildren<WheelCollider>(true);
            if (wheels == null || wheels.Length == 0) return;

            float lowest = float.MaxValue;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] == null) continue;
                float bottom = wheels[i].transform.position.y - wheels[i].radius;
                if (bottom < lowest) lowest = bottom;
            }

            if (lowest == float.MaxValue) return;

            // земля под машиной (коллайдеры самой машины игнорируем)
            Vector3 origin = rb.position + Vector3.up * 3f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);

            float groundY = float.MaxValue;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(rb.transform)) continue;
                if (hits[i].distance >= bestDistance) continue;

                bestDistance = hits[i].distance;
                groundY = hits[i].point.y;
            }

            if (groundY == float.MaxValue) return;

            float delta = groundY - lowest;
            if (Mathf.Abs(delta) < 0.001f) return;

            rb.position = new Vector3(rb.position.x, rb.position.y + delta, rb.position.z);
        }

        /// <summary>
        /// Обратное действие ReleaseForDriving: машина снова статична.
        /// Нужно для ResetAssembly и для отмены сборки.
        /// </summary>
        public void ReturnToAssemblyStand()
        {
            Rigidbody rb = GetComponentInChildren<Rigidbody>(true);
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }

            CarWheelVisuals visuals = GetComponentInChildren<CarWheelVisuals>(true);
            if (visuals != null)
            {
                visuals.SetWheelCollidersEnabled(false);

                WRXCarController controller = GetComponentInChildren<WRXCarController>(true);
                if (controller != null)
                {
                    // пока коллайдеры выключены, контроллер не должен двигать меши:
                    // GetWorldPose у выключенного WheelCollider возвращает (0,0,0)
                    controller.frontMeshes = new Transform[0];
                    controller.rearMeshes = new Transform[0];
                }
            }
            else
            {
                WheelCollider[] wheels = GetComponentsInChildren<WheelCollider>(true);
                for (int i = 0; i < wheels.Length; i++)
                    if (wheels[i] != null) wheels[i].enabled = false;
            }
        }

        /// <summary>
        /// Сброс и пересбор списка сокетов (после добавления сокетов в инспекторе).
        /// </summary>
        [ContextMenu("Rebind Sockets")]
        public void RebindSockets()
        {
            CollectSockets();
            RebuildStages();

            // сокеты могли получить призрак/коллайдер уже после Awake -
            // убеждаемся, что слой CarGhost назначен всем
            for (int i = 0; i < _allSockets.Count; i++)
            {
                if (_allSockets[i] == null) continue;
                _allSockets[i].ApplyGhostLayerNow();
            }

            ApplyStageVisuals();
            RefreshUI();
        }
    }
}
