using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Интерактор сборки автомобиля. Вешается на камеру игрока.
    ///
    /// Логика по кадрам:
    ///  1. Пускаем луч из центра камеры (длина настраивается, по умолчанию 3.5 м).
    ///  2. Если луч попал в кузов или в сокет - показываем World-Space UI над машиной
    ///     и включаем призраки сокетов текущего этапа.
    ///  3. Если в руках игрока подходящая деталь - подсвечиваем подходящие сокеты
    ///     ярко-зелёным (GhostState.Highlighted), остальные оставляем Neutral.
    ///  4. По KeyCode.E - устанавливаем деталь: луч должен попасть в коллайдер сокета,
    ///     сокет должен быть свободен, а предмет в руках - совпадать с requiredItemId.
    ///     После установки предмет списывается из инвентаря.
    ///
    /// Источник предмета в руках - компонент, реализующий IPlayerInventoryProvider.
    /// Это может быть PlayerInventoryProviderAdapter (мост к существующему
    /// инвентарю Apocrife) или любой ваш скрипт.
    /// </summary>
    [DisallowMultipleComponent]
    public class CarAssemblyInteractor : MonoBehaviour
    {
        [Header("Ссылки")]
        [Tooltip("Менеджер сборки (объект CarAssemblyManager)")]
        public CarAssemblyManager manager;

        [Tooltip("Источник предмета в руках. Должен реализовывать IPlayerInventoryProvider")]
        public MonoBehaviour inventoryProvider;

        [Header("Камера и наведение")]
        [Tooltip("Камера, из которой пускается луч. Пусто - берётся Camera.main или камера этого объекта")]
        public Camera targetCamera;

        [Tooltip("Длина луча наведения, метры")]
        public float interactionDistance = 3.5f;

        [Tooltip("Слои, по которым ищется кузов и обычные цели взаимодействия. " +
                 "Слой CarGhost (призраки) исключается из этой маски автоматически, " +
                 "чтобы призрак не был целью луча")]
        public LayerMask interactionLayers = ~0;

        [Tooltip("Слои, по которым ищется ИМЕННО сокет детали. " +
                 "Пусто = авто (слой CarGhost, куда система переносит призрак " +
                 "и коллайдер сокета). Заполняйте вручную, только если сокеты " +
                 "лежат на другом слое")]
        public LayerMask socketSearchLayers = 0;

        [Tooltip("Исключать ли слой CarGhost из маски взаимодействия. " +
                 "Выключите, если хотите наводиться прямо на призрак")]
        public bool excludeGhostLayerFromInteraction = true;

        [Tooltip("Считать ли триггеры при наведении")]
        public QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Collide;

        [Header("Клавиша установки")]
        [Tooltip("Клавиша установки детали")]
        public KeyCode installKey = KeyCode.E;

        [Header("Поведение")]
        [Tooltip("Если луч отведён от машины - оставить призраки тусклыми (Neutral), " +
                 "а не выключать их совсем")]
        public bool keepGhostsDimmed = true;

        [Tooltip("Прятать ли World-Space UI над машиной, когда луч ушёл")]
        public bool hideUIWhenLookingAway = true;

        // ------------------------------------------------------------------ состояние

        /// <summary>Текущий сокет под прицелом (или null).</summary>
        public CarPartSocket TargetedSocket { get; private set; }

        /// <summary>Попадал ли луч в кузов/машину на последнем кадре.</summary>
        public bool IsLookingAtCar { get; private set; }

        /// <summary>Предмет, который сейчас в руках (id из инвентаря).</summary>
        public string HeldItemId { get; private set; }

        private IPlayerInventoryProvider _provider;
        private bool _providerResolved;

        // сокеты, в которые попал луч на текущем кадре, и расстояния до них
        private readonly List<CarPartSocket> _socketCandidates = new List<CarPartSocket>();
        private readonly List<float> _socketDistances = new List<float>();

        // последняя установленная деталь (для сообщения "Установлено: ...")
        private string _lastInstalledName = string.Empty;
        private float _lastInstalledTime = -999f;

        [Header("Обратная связь")]
        [Tooltip("Сколько секунд показывать сообщение 'Установлено: ...' после установки")]
        public float installedMessageTime = 2.5f;

        // ------------------------------------------------------------------ Update

        private void Awake()
        {
            ResolveCamera();
            ResolveProvider();
            ResolveManager();
        }

        private void Update()
        {
            if (!ResolveManager()) return;

            // пока открыто окно инвентаря/крафта - взаимодействие не работает
            if (!CanInteract())
            {
                SetLookingAtCar(false);
                TargetedSocket = null;
                return;
            }

            ResolveCamera();
            ResolveProvider();

            Camera cam = ResolveCamera();
            if (cam == null)
            {
                SetLookingAtCar(false);
                return;
            }

            UpdateTargeting(cam);

            // установка по клавише
            if (IsLookingAtCar && Input.GetKeyDown(installKey))
                TryInstall();
        }

        /// <summary>
        /// Обновить цель наведения: луч -> сокет-цель -> призраки и подсказки.
        ///
        /// Вынесено из Update() отдельным методом, чтобы наведение можно было
        /// проверить и вызвать вручную (автотесты, отладка), не дожидаясь кадра.
        /// </summary>
        public bool UpdateTargeting(Camera cam)
        {
            if (manager == null || cam == null) return false;

            Ray ray = cam.ScreenPointToRay(new Vector3(cam.pixelWidth * 0.5f, cam.pixelHeight * 0.5f, 0f));

            int interactionMask = GetInteractionMask();
            int socketMask = GetSocketSearchMask();

            // Собираем все попадания: коллайдер кузова обычно перекрывает
            // коллайдеры сокетов, поэтому сокет ищем среди всех хитов,
            // а не только среди самых ближних.
            int combinedMask = interactionMask | socketMask;

            RaycastHit[] hits = combinedMask != 0
                ? Physics.RaycastAll(ray, interactionDistance, combinedMask, triggerInteraction)
                : new RaycastHit[0];

            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            CarPartSocket hitSocket = null;
            bool lookingAtCar = false;

            // Все сокеты, в которые попал луч (в пределах одного сокета
            // оставляем самое близкое пересечение).
            _socketCandidates.Clear();
            _socketDistances.Clear();

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;

                int colLayerBit = 1 << col.gameObject.layer;

                // сокет под прицелом - кандидат в цель установки.
                // Сокеты лежат на слое CarGhost, поэтому ищем их
                // отдельной маской socketSearchLayers.
                if ((socketMask & colLayerBit) != 0)
                {
                    CarPartSocket s = CarPartSocket.FromCollider(col);
                    if (s != null)
                    {
                        int index = _socketCandidates.IndexOf(s);
                        if (index < 0)
                        {
                            _socketCandidates.Add(s);
                            _socketDistances.Add(hits[i].distance);
                        }
                        else if (hits[i].distance < _socketDistances[index])
                        {
                            _socketDistances[index] = hits[i].distance;
                        }
                    }
                }

                // попали в кузов (любой другой коллайдер на машине) - тоже машина.
                // Призраки (слой CarGhost) кузовом не считаются - по маске
                // interactionLayers они сюда не попадают.
                if (!lookingAtCar && (interactionMask & colLayerBit) != 0 && IsPartOfCar(col))
                    lookingAtCar = true;
            }

            // ПРЕДМЕТ В РУКАХ ЧИТАЕМ ДО ВЫБОРА ЦЕЛИ.
            // От него зависит, какой сокет считать целью: коллайдер колеса
            // накрывает коллайдер тормозов, поэтому без предмета в руках
            // цель выбиралась бы вслепую (и всегда уезжала на колесо).
            HeldItemId = _provider != null ? _provider.GetHeldItemId() : string.Empty;

            hitSocket = ChooseTarget(_socketCandidates, _socketDistances);

            // Мягкий авто-подбор слота хотбара под найденную цель.
            // Строгий режим при этом сохраняется: если игрок выбрал слот
            // сам, AutoSelectSlotForItem ничего не меняет.
            IPlayerInventorySlotSelector slotSelector = _provider as IPlayerInventorySlotSelector;
            if (slotSelector != null && hitSocket != null && !hitSocket.isInstalled)
            {
                string heldBefore = HeldItemId;
                slotSelector.AutoSelectSlotForItem(hitSocket.requiredItemId);
                HeldItemId = _provider != null ? _provider.GetHeldItemId() : string.Empty;

                // предмет в руках мог смениться - пересчитываем цель
                if (HeldItemId != heldBefore)
                    hitSocket = ChooseTarget(_socketCandidates, _socketDistances);
            }

            TargetedSocket = hitSocket;

            // если под прицелом сокет - это точно машина
            if (hitSocket != null) lookingAtCar = true;

            IsLookingAtCar = lookingAtCar;

            if (lookingAtCar)
            {
                // смотрим на машину: показываем UI, призраки сокетов текущего
                // этапа и подсвечиваем тот сокет, который под прицелом
                manager.SetUIVisible(true);
                manager.SetGhostsVisible(true);
                manager.SetHeldItemId(HeldItemId);
                manager.SetTargetedSocket(hitSocket);
            }
            else
            {
                // взгляд уведён: прячем UI, призраки оставляем тусклыми
                // (keepGhostsDimmed) или полностью выключаем
                if (hideUIWhenLookingAway) manager.SetUIVisible(false);

                manager.SetTargetedSocket(null);
                manager.SetHeldItemId(null);

                if (keepGhostsDimmed) manager.SetGhostsVisible(true);
                else manager.SetGhostsVisible(false);
            }

            UpdateHeldItemLabel(hitSocket);

            return IsLookingAtCar;
        }

        /// <summary>
        /// Определить предмет в руках с учётом сокета под прицелом.
        ///
        /// Порядок такой:
        ///  1) если под прицелом сокет - инвентарю сообщается, какой предмет
        ///     нужен (мягкий авто-выбор слота, если игрок слот не выбрал);
        ///  2) только после этого читается предмет в руках - иначе подсветка
        ///     и установка всегда смотрели бы на "первый непустой слот".
        ///
        /// Метод оставлен для внешнего вызова (отладка/тесты): внутри
        /// UpdateTargeting тот же порядок соблюдается явно.
        /// </summary>
        public void ResolveHeldItem(CarPartSocket target)
        {
            IPlayerInventorySlotSelector selector = _provider as IPlayerInventorySlotSelector;
            if (selector != null && target != null && !target.isInstalled)
                selector.AutoSelectSlotForItem(target.requiredItemId);

            HeldItemId = _provider != null ? _provider.GetHeldItemId() : string.Empty;
        }

        /// <summary>
        /// Выбрать сокет-цель из всех, в которые попал луч.
        ///
        /// ПРИЧИНА, ПОЧЕМУ РАНЬШЕ ТОРМОЗА НЕЛЬЗЯ БЫЛО ПОСТАВИТЬ ДО КОЛЁС:
        /// коллайдер сокета колеса (0.26 x 0.66 x 0.66 м) полностью НАКРЫВАЕТ
        /// коллайдер сокета тормозов (0.07 x 0.32 x 0.34 м) - они находятся
        /// в одной точке машины (центры совпадают с точностью до сантиметра).
        /// Раньше целью брался ПЕРВЫЙ попавший сокет (ближний к камере), а это
        /// всегда было колесо. Поэтому прицел цеплял колесо, и поставить
        /// тормоза можно было только ПОСЛЕ установки колеса (коллайдер
        /// установленного сокета выключается, и тогда луч доходил до тормозов).
        ///
        /// ПРАВИЛО ВЫБОРА (даёт свободный порядок внутри одной стадии):
        ///  1) если предмет в руках подходит к одному из сокетов под прицелом -
        ///     выбираем этот сокет: он и есть цель установки;
        ///  2) иначе - ближайший свободный сокет;
        ///  3) иначе - ближайший сокет (уже установленная деталь).
        ///
        /// Строгость "этап за этапом" при этом сохраняется: активны только
        /// коллайдеры сокетов ТЕКУЩЕГО этапа, а TryInstall дополнительно
        /// проверяет stageIndex сокета.
        /// </summary>
        private CarPartSocket ChooseTarget(List<CarPartSocket> candidates, List<float> distances)
        {
            if (candidates == null || candidates.Count == 0) return null;

            // 1) цель установки - сокет, подходящий под предмет в руках
            if (!string.IsNullOrEmpty(HeldItemId))
            {
                int best = -1;
                float bestDistance = float.MaxValue;

                for (int i = 0; i < candidates.Count; i++)
                {
                    CarPartSocket s = candidates[i];
                    if (s == null || !s.IsFree) continue;
                    if (!s.MatchesItem(HeldItemId)) continue;
                    if (distances[i] >= bestDistance) continue;

                    bestDistance = distances[i];
                    best = i;
                }

                if (best >= 0) return candidates[best];
            }

            // 2) ближайший свободный сокет
            int bestFree = -1;
            float bestFreeDistance = float.MaxValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                CarPartSocket s = candidates[i];
                if (s == null || !s.IsFree) continue;
                if (distances[i] >= bestFreeDistance) continue;

                bestFreeDistance = distances[i];
                bestFree = i;
            }

            if (bestFree >= 0) return candidates[bestFree];

            // 3) ближайший сокет вообще (уже установленная деталь)
            int nearest = 0;
            for (int i = 1; i < candidates.Count; i++)
                if (distances[i] < distances[nearest]) nearest = i;

            return candidates[nearest];
        }

        /// <summary>
        /// Обновить подсказку: что игрок держит в руках и что он сейчас ставит.
        /// Игрок должен видеть, какой предмет в руках и из какого слота -
        /// иначе непонятно, почему деталь не ставится.
        /// </summary>
        private void UpdateHeldItemLabel(CarPartSocket target)
        {
            if (manager == null) return;

            IPlayerInventorySlotSelector selector = _provider as IPlayerInventorySlotSelector;
            int slot = selector != null ? selector.HeldSlotIndex : -1;

            string slotText = slot >= 0 ? " (слот " + (slot + 1) + ")" : string.Empty;

            string heldName = ResolveHeldName(target);
            string heldText = string.IsNullOrEmpty(HeldItemId)
                ? "ничего - выберите слот 1-6"
                : heldName + slotText;

            string text;

            if (!string.IsNullOrEmpty(_lastInstalledName) &&
                Time.unscaledTime - _lastInstalledTime < installedMessageTime)
            {
                // только что поставили - показываем, что именно
                text = "Установлено: " + _lastInstalledName;
            }
            else if (target != null && target.isInstalled)
            {
                text = "Установлено: " + target.displayName;
            }
            else if (target != null && target.MatchesItem(HeldItemId))
            {
                text = "Установить: " + target.displayName + slotText;
            }
            else if (target != null)
            {
                // под прицелом одна деталь, а в руках другая - говорим обоим
                text = "Установить: " + target.displayName + "\nВ руках: " + heldText;
            }
            else
            {
                text = "В руках: " + heldText;
            }

            manager.SetHeldItemInfo(text);
            manager.SetHint(text);
        }

        /// <summary>
        /// Название предмета в руках: название целевого сокета, если предмет
        /// ему соответствует, иначе название предмета из реестра.
        /// </summary>
        private string ResolveHeldName(CarPartSocket target)
        {
            if (string.IsNullOrEmpty(HeldItemId)) return string.Empty;
            if (target != null && target.MatchesItem(HeldItemId)) return target.displayName;
            return CarAssemblyItemNames.GetDisplayName(HeldItemId);
        }

        // ------------------------------------------------------------------ установка

        /// <summary>
        /// Попытка установить деталь в сокет под прицелом.
        /// Возвращает true, если деталь установлена.
        ///
        /// ПРАВИЛО ЭТАПОВ (осознанное, оставлено как есть):
        /// ставить деталь можно только в сокет ТЕКУЩЕГО этапа - сборка идёт
        /// строго по порядку. Внутри одного этапа порядок свободный:
        /// тормоза можно поставить раньше колёс (см. ChooseTarget).
        ///
        /// Проверка stageIndex ниже - единственное место, где ограничен
        /// этап. Больше нигде правило этапов не проверяется.
        /// </summary>
        public bool TryInstall()
        {
            return TryInstallInto(TargetedSocket);
        }

        /// <summary>
        /// Установить деталь в указанный сокет - ровно так же, как по клавише E.
        /// Отдельный метод нужен для проверок (сценарии "поставить деталь по E")
        /// и для отладки: целевой сокет можно задать напрямую.
        /// </summary>
        public bool TryInstallInto(CarPartSocket socket)
        {
            if (manager == null) return false;

            // отключённая станция (конфликт в сцене) не принимает детали:
            // работать должна только одна станция сборки
            if (!manager.IsActiveStation) return false;

            if (socket == null) return false;

            // сокет должен относиться к текущему этапу.
            // >>> Ослабление правила этапов: уберите эту строку, чтобы
            // >>> разрешить установку в любой сокет (свободная сборка).
            if (socket.stageIndex != manager.CurrentStage) return false;

            // сокет должен быть свободен
            if (!socket.IsFree) return false;

            // предмет в руках должен совпадать
            string held = _provider != null ? _provider.GetHeldItemId() : string.Empty;
            if (!socket.MatchesItem(held))
            {
                Debug.LogWarning("[CarAssembly] В руках '" + held + "', а сокет '" + socket.displayName +
                                 "' ждёт '" + socket.requiredItemId + "'. Выберите нужный слот хотбара.",
                                 this);
                return false;
            }

            // сначала устанавливаем, потом списываем
            if (!socket.Install()) return false;

            // запоминаем, что только что поставили - покажем "Установлено: ..."
            _lastInstalledName = socket.displayName;
            _lastInstalledTime = Time.unscaledTime;

            bool consumed = _provider != null && _provider.ConsumeHeldItem();
            if (!consumed)
            {
                Debug.LogWarning("[CarAssembly] Деталь установлена, но предмет не удалось списать " +
                                 "из инвентаря: " + socket.requiredItemId, this);
            }

            manager.RefreshUI();
            if (OnlineSession.IsOnline)
                OnlineWorldSync.PublishCarParts(manager);
            return true;
        }

        // ------------------------------------------------------------------ вспомогательное

        /// <summary>
        /// Прицел смотрит на кузов: коллайдер принадлежит объекту менеджера
        /// (или его детям) и не является коллайдером игрока.
        /// </summary>
        private void SetLookingAtCar(bool looking)
        {
            if (manager == null) return;

            if (looking)
            {
                manager.SetUIVisible(true);
            }
            else
            {
                if (hideUIWhenLookingAway) manager.SetUIVisible(false);

                if (keepGhostsDimmed)
                    manager.HighlightSocketsForItem(null);
                else
                    manager.HideAllGhosts();
            }
        }

        /// <summary>
        /// Прицел смотрит на кузов: коллайдер принадлежит объекту менеджера
        /// (или его детям) и не является коллайдером игрока.
        /// </summary>
        private bool IsPartOfCar(Collider collider)
        {
            if (collider == null) return false;
            if (manager == null) return false;

            Transform carRoot = manager.transform;
            if (!collider.transform.IsChildOf(carRoot)) return false;

            // коллайдеры персонажа игрока машиной не считаем
            if (collider.GetComponentInParent<CharacterController>() != null) return false;

            return true;
        }

        /// <summary>
        /// Маска слоёв для поиска кузова и обычных целей.
        /// Слой CarGhost исключается по умолчанию, чтобы призраки
        /// не были целью луча и не цепляли чужие системы.
        /// </summary>
        private int GetInteractionMask()
        {
            int mask = interactionLayers.value;

            if (excludeGhostLayerFromInteraction)
            {
                int ghostLayer = CarAssemblyLayerUtility.GhostLayerIndex;
                if (ghostLayer >= 0) mask &= ~(1 << ghostLayer);
            }

            return mask;
        }

        /// <summary>
        /// Маска слоёв для поиска сокета детали.
        /// Пусто - значит авто: слой CarGhost (куда система переносит
        /// призрак и коллайдер сокета) плюс общая маска взаимодействия
        /// (на случай, если слой создать не удалось и сокет остался
        /// на обычном слое).
        /// </summary>
        private int GetSocketSearchMask()
        {
            if (socketSearchLayers.value != 0) return socketSearchLayers.value;

            int mask = interactionLayers.value;

            int ghostLayer = CarAssemblyLayerUtility.GhostLayerIndex;
            if (ghostLayer >= 0) mask |= 1 << ghostLayer;

            return mask;
        }

        private Camera ResolveCamera()
        {
            if (targetCamera != null) return targetCamera;

            Camera own = GetComponent<Camera>();
            if (own != null) return own;

            targetCamera = Camera.main;
            return targetCamera;
        }

        /// <summary>
        /// Найти менеджера сборки, если он не назначен в инспекторе.
        ///
        /// ЗАЧЕМ: в префабе персонажа (Assets/Prefab/UniversalCharacter.prefab)
        /// ссылку на CarAssemblyManager назначить нельзя - менеджер живёт
        /// в сцене. В экземпляре сцены ссылка проставлена, но персонаж,
        /// которого спавнит CharacterSpawner, берётся из префаба - и там
        /// manager пустой, из-за чего интерактор молча не работал бы.
        /// Поэтому ищем менеджер автоматически.
        ///
        /// КОГДА В СЦЕНЕ НЕСКОЛЬКО СТАНЦИЙ (например, основной префаб и стенд):
        /// работать должна только одна - главная (см.
        /// CarAssemblyManager.FindPrimaryStation). Остальные отключены, и
        /// интерактор не должен цепляться за них, иначе игрок ставил бы
        /// детали в сокеты неактивной станции.
        /// </summary>
        private bool ResolveManager()
        {
            if (manager != null && manager.IsActiveStation) return true;

            CarAssemblyManager primary = CarAssemblyManager.FindPrimaryStation(gameObject.scene);
            if (primary != null)
            {
                manager = primary;
                return true;
            }

            // единственная станция в сцене - берём её, даже если она ещё
            // не успела проинициализироваться
            if (manager != null) return true;

            manager = FindObjectOfType<CarAssemblyManager>();
            return manager != null;
        }

        private void ResolveProvider()
        {
            if (_providerResolved && _provider != null) return;

            if (inventoryProvider != null)
            {
                _provider = inventoryProvider as IPlayerInventoryProvider;
                if (_provider == null)
                {
                    Debug.LogWarning("[CarAssembly] Объект " + inventoryProvider.name +
                                     " не реализует IPlayerInventoryProvider.", this);
                }
                _providerResolved = true;
                return;
            }

            // автопоиск: берём первый компонент в сцене с нужным интерфейсом
            MonoBehaviour[] behaviours = FindObjectsOfType<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                IPlayerInventoryProvider found = behaviours[i] as IPlayerInventoryProvider;
                if (found == null) continue;
                _provider = found;
                _providerResolved = true;
                return;
            }

            _providerResolved = true;
        }

        /// <summary>
        /// Можно ли сейчас взаимодействовать (нет открытых окон).
        /// </summary>
        private static bool CanInteract()
        {
            if (Apocrife.Inventory.InventoryUI.AnyOpen) return false;
            if (Apocrife.Crafting.CraftingUI.AnyOpen) return false;
            if (Apocrife.Dev.DevMenu.AnyOpen) return false;

            // если курсор свободен - игрок в меню, а не в игре
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;

            return true;
        }
    }
}
