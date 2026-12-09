using UnityEngine;

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Состояние "призрака" (голограммы) детали - визуального подсказки
    /// в сокете автомобиля.
    /// </summary>
    public enum GhostState
    {
        /// <summary>Призрак выключен (сокет не показывается).</summary>
        Hidden = 0,

        /// <summary>Призрак виден полупрозрачным, спокойным цветом (синий/серый).</summary>
        Neutral = 1,

        /// <summary>Призрак подсвечен ярко-зелёным: в руках игрока подходящая деталь.</summary>
        Highlighted = 2,

        /// <summary>Деталь установлена: призрак выключен, реальная деталь включена.</summary>
        Installed = 3,

        /// <summary>
        /// Сокет под прицелом: призрак горит ярко-жёлтым.
        /// Это цель наведения - именно сюда игрок сейчас ставит деталь.
        /// </summary>
        Targeted = 4
    }

    /// <summary>
    /// Сокет детали на кузове автомобиля.
    ///
    /// Один сокет = одно посадочное место под конкретную деталь
    /// (колесо, бампер, крыша и т.д.) на определённом этапе сборки.
    ///
    /// ИЕРАРХИЯ ПРИМЕРА (для одного сокета):
    ///
    ///   CarBody
    ///     └── Socket_Wheel_FL            <- CarPartSocket (этот компонент)
    ///           ├── Ghost                <- ghostObject (полупрозрачная копия детали)
    ///           │     └── (MeshRenderer c материалом-голограммой)
    ///           ├── Installed_Wheel_FL   <- installedVisual (настоящая деталь, выключена)
    ///           └── (BoxCollider)        <- socketCollider (триггер для точного Raycast)
    ///
    /// ЦВЕТ ПРИЗРАКА МЕНЯЕТСЯ ЧЕРЕЗ MaterialPropertyBlock, поэтому материалы
    /// не клонируются: один и тот же материал-шаблон используется на всех
    /// призраках, а цвет задаётся per-renderer.
    /// </summary>
    [DisallowMultipleComponent]
    public class CarPartSocket : MonoBehaviour
    {
        [Header("Этап сборки")]
        [Tooltip("Номер этапа, начиная с 0. На одном этапе могут быть несколько сокетов")]
        public int stageIndex = 0;

        [Header("Что нужно поставить")]
        [Tooltip("Идентификатор предмета (ItemDefinition.id), например part_Wheel. " +
                 "Должен совпадать с id предмета в инвентаре")]
        public string requiredItemId = "";

        [Tooltip("Название детали для интерфейса, например Колесо")]
        public string displayName = "Деталь";

        [Header("Визуал в сцене")]
        [Tooltip("Полупрозрачная копия детали (голограмма). Можно быть дочерним объектом сокета")]
        public GameObject ghostObject;

        [Tooltip("Настоящая деталь. Включается при установке (или спавнится из префаба)")]
        public GameObject installedVisual;

        [Tooltip("Префаб настоящей детали. Если задан - спавнится в точке spawnPoint при установке")]
        public GameObject partPrefab;

        [Tooltip("Точка, куда ставится инстанс partPrefab")]
        public Transform spawnPoint;

        [Header("Коллайдер")]
        [Tooltip("Коллайдер/триггер, по которому игрок наводит прицел на этот сокет")]
        public Collider socketCollider;

        [Tooltip("Считать коллайдер сокета триггером. Триггер не толкает игрока " +
                 "физически (а именно это и нужно: коллайдеры сокетов наезжали " +
                 "на персонажа и выталкивали его), но по нему так же работает " +
                 "луч наведения - QueryTriggerInteraction.Collide находит и триггеры")]
        public bool socketColliderIsTrigger = true;

        [Header("Материал призрака")]
        [Tooltip("Свой материал-шаблон для голограммы (прозрачный, с настроенным Surface Type). " +
                 "Если пусто - в рантайме создаётся общий прозрачный материал " +
                 "(URP Lit/Unlit или Built-in Standard)")]
        public Material ghostMaterial;

        [Header("Состояние")]
        [Tooltip("Установлена ли деталь. Ставится программно, вручную менять не нужно")]
        public bool isInstalled = false;

        [Header("Идентификатор для сохранения")]
        [Tooltip("Устойчивый идентификатор сокета. Используется в файле сохранения " +
                 "состояния сборки. Если пусто - берётся путь по иерархии " +
                 "(например CarBody/Socket_Wheel_FL). " +
                 "Зафиксировать вручную: правый клик по компоненту > " +
                 "'Сгенерировать Socket ID'")]
        public string socketId = "";

        /// <summary>
        /// Устойчивый идентификатор сокета для сохранения состояния сборки.
        ///
        /// Если поле socketId заполнено - используется оно (идентификатор
        /// зафиксирован в префабе и не меняется при переименовании объектов).
        /// Иначе берётся путь по иерархии относительно корня менеджера -
        /// он тоже стабилен между запусками, пока не переименованы объекты.
        /// </summary>
        public string SocketId
        {
            get
            {
                if (!string.IsNullOrEmpty(socketId)) return socketId;
                return ComputePathId();
            }
        }

        /// <summary>
        /// Зафиксировать текущий путь по иерархии как постоянный идентификатор.
        /// После этого переименование объекта не сломает сохранение.
        /// </summary>
        [ContextMenu("Сгенерировать Socket ID")]
        public void GenerateSocketId()
        {
            socketId = ComputePathId();
            Debug.Log("[CarAssembly] Socket ID для " + name + ": " + socketId, this);
        }

        /// <summary>Текущее визуальное состояние призрака.</summary>
        public GhostState GhostMode { get; private set; }

        private CarAssemblyManager _manager;

        /// <summary>
        /// Менеджер, которому сокет сообщает об установке.
        /// Ищется в родителях лениво, поэтому сокет работает и в редакторе,
        /// и когда менеджер добавлен позже.
        /// </summary>
        public CarAssemblyManager Manager
        {
            get
            {
                if (_manager == null) _manager = GetComponentInParent<CarAssemblyManager>();
                return _manager;
            }
        }

        // цвета призраков (настраиваются в инспекторе менеджера/сокета)
        private static readonly Color NeutralColor = new Color(0.25f, 0.60f, 0.95f, 0.50f);
        private static readonly Color HighlightedColor = new Color(0.15f, 1.00f, 0.30f, 0.70f);
        private static readonly Color TargetedColor = new Color(1.00f, 0.78f, 0.10f, 0.85f);

        // один общий материал-шаблон для всех призраков (создаётся один раз)
        private static Material _sharedGhostMaterial;
        private static Shader _sharedGhostShader;

        private MaterialPropertyBlock _propertyBlock;
        private GameObject _spawnedInstance;
        private bool _prepared;

        // объекты, которым уже назначен слой CarGhost (для защиты от повторов)
        private GameObject _layeredGhost;
        private Collider _layeredCollider;

        private void Awake()
        {
            EnsurePrepared();
        }

        /// <summary>
        /// Подготовка сокета (материал призрака, слой, property block).
        /// Вызывается лениво, чтобы сокет корректно работал и в редакторе,
        /// где Awake не вызывается.
        /// </summary>
        private void EnsurePrepared()
        {
            if (_propertyBlock == null) _propertyBlock = new MaterialPropertyBlock();

            PrepareGhostMaterial();
            ApplyGhostLayer();
            ApplyTriggerMode();
        }

        /// <summary>
        /// Коллайдер сокета работает только как цель луча наведения.
        ///
        /// Если он остаётся обычным (не триггером), то десятки таких боксов
        /// вокруг автомобиля становятся физическими препятствиями: персонаж
        /// в них упирается и выталкивается, камера не может отъехать назад.
        /// Поэтому коллайдеры сокетов переводятся в режим триггера:
        /// луч их по-прежнему находит (QueryTriggerInteraction.Collide),
        /// но физически они ни на кого не давят.
        /// </summary>
        private void ApplyTriggerMode()
        {
            if (!socketColliderIsTrigger || socketCollider == null) return;

            Collider[] all = socketCollider.GetComponents<Collider>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                all[i].isTrigger = true;
            }
        }

        /// <summary>
        /// Переносим призрак и коллайдер сокета на слой CarGhost.
        ///
        /// Зачем:
        ///  - призрак не должен быть целью лучей других систем
        ///    (PlayerInteraction, прочие интеракторы);
        ///  - на слое CarGhost можно отключить тени и отражения.
        ///
        /// Слой создаётся автоматически (CarAssemblyLayerUtility.EnsureLayer),
        /// если его ещё нет в проекте.
        ///
        /// Коллайдер сокета может лежать в трёх местах, и все три обработаны:
        ///  1) прямо на объекте сокета - меняем слой только самого объекта
        ///     (без потомков), иначе вместе с ним уехала бы настоящая деталь;
        ///  2) на отдельном дочернем объекте ("Hitbox") - переносим его
        ///     вместе с потомками: это чисто служебный объект;
        ///  3) внутри ghostObject - уже перенесён вместе с призраком.
        /// </summary>
        private void ApplyGhostLayer()
        {
            int layer = CarAssemblyLayerUtility.EnsureLayer();
            if (layer < 0) return;

            // призрак целиком (вместе с потомками) - на слой CarGhost
            if (ghostObject != null && ghostObject != _layeredGhost)
            {
                CarAssemblyLayerUtility.SetLayerRecursive(ghostObject, layer);
                _layeredGhost = ghostObject;
            }

            if (socketCollider == null) return;

            // коллайдер мог смениться - тогда переносим заново
            if (socketCollider == _layeredCollider) return;

            GameObject colObject = socketCollider.gameObject;

            // случай 3: коллайдер внутри призрака - он уже на нужном слое
            if (ghostObject != null && colObject.transform.IsChildOf(ghostObject.transform))
            {
                _layeredCollider = socketCollider;
                return;
            }

            // случай 2: отдельный дочерний объект - переносим целиком
            if (colObject != gameObject)
            {
                CarAssemblyLayerUtility.SetLayerRecursive(colObject, layer);
                _layeredCollider = socketCollider;
                return;
            }

            // случай 1: коллайдер на самом сокете - меняем только слой объекта,
            // не трогая потомков (настоящая деталь должна остаться на слое кузова)
            colObject.layer = layer;
            _layeredCollider = socketCollider;
        }

        private void OnEnable()
        {
            if (!isInstalled && GhostMode == GhostState.Hidden && ghostObject != null &&
                ghostObject.activeSelf && Application.isPlaying)
            {
                // призрак по умолчанию скрыт - его включает менеджер
                ghostObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ публичный API

        /// <summary>
        /// Свободен ли сокет (деталь ещё не установлена).
        /// </summary>
        public bool IsFree => !isInstalled;

        /// <summary>
        /// Подходит ли предмет из рук к этому сокету.
        /// Пустой itemId не подходит ни к одному сокету.
        /// </summary>
        public bool MatchesItem(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return false;
            if (string.IsNullOrEmpty(requiredItemId)) return false;
            return string.Equals(itemId, requiredItemId, System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Можно ли поставить в сокет предмет itemId:
        /// сокет свободен и предмет совпадает.
        /// </summary>
        public bool CanAccept(string itemId)
        {
            return IsFree && MatchesItem(itemId);
        }

        /// <summary>
        /// Установить деталь в сокет:
        /// выключает призрак, включает (или спавнит) настоящую деталь,
        /// выключает коллайдер призрака, ставит isInstalled = true
        /// и сообщает менеджеру.
        /// </summary>
        public bool Install()
        {
            if (isInstalled) return false;

            isInstalled = true;

            ApplyInstalledState();

            if (Manager != null) Manager.NotifySocketInstalled(this);
            return true;
        }

        /// <summary>
        /// Восстановить состояние "деталь установлена" из файла сохранения.
        ///
        /// В отличие от Install() не сообщает менеджеру и не двигает этапы -
        /// при загрузке сохранения состояние и так известно целиком.
        /// </summary>
        public void RestoreInstalledState()
        {
            if (isInstalled) return;

            isInstalled = true;
            EnsurePrepared();
            ApplyInstalledState();
        }

        /// <summary>
        /// Снять деталь (для переигрывания сцены и отладки).
        /// Возвращает true, если деталь действительно была снята.
        /// </summary>
        public bool Uninstall()
        {
            if (!isInstalled) return false;

            isInstalled = false;

            if (_spawnedInstance != null)
            {
                if (Application.isPlaying) Destroy(_spawnedInstance);
                else DestroyImmediate(_spawnedInstance);
                _spawnedInstance = null;
            }

            if (installedVisual != null) installedVisual.SetActive(false);

            // Коллайдеры сокета включает менеджер (по текущему этапу).
            // Если менеджера нет - сокет остаётся наводимым.
            if (Manager == null) SetSocketCollidersEnabled(true);

            ApplyGhostState(GhostState.Hidden);

            if (Manager != null) Manager.NotifySocketChanged(this);
            return true;
        }

        /// <summary>
        /// Задать визуальное состояние призрака.
        /// Hidden - призрак выключен, Neutral - полупрозрачный,
        /// Highlighted - ярко-зелёный, Installed - призрак выключен,
        /// настоящая деталь включена.
        /// </summary>
        public void SetGhostState(GhostState state)
        {
            if (isInstalled && state != GhostState.Installed && state != GhostState.Hidden)
            {
                // установленная деталь не показывается призраком
                state = GhostState.Installed;
            }

            GhostMode = state;
            ApplyGhostState(state);
        }

        /// <summary>
        /// Включить ли призрак вообще (с учётом того, что деталь не установлена).
        /// </summary>
        public void SetGhostVisible(bool visible)
        {
            if (visible) SetGhostState(GhostState.Neutral);
            else if (!isInstalled) SetGhostState(GhostState.Hidden);
        }

        /// <summary>
        /// Найти сокет по коллайдеру - хелпер для Raycast.
        /// Ищет компонент CarPartSocket в самом объекте и в родителях.
        /// </summary>
        public static CarPartSocket FromCollider(Collider collider)
        {
            if (collider == null) return null;
            return collider.GetComponentInParent<CarPartSocket>();
        }

        /// <summary>
        /// Перенести призрак и коллайдер сокета на слой CarGhost.
        /// Вызывается автоматически при подготовке сокета, но доступно
        /// и вручную - например, из контекстного меню в инспекторе.
        /// </summary>
        [ContextMenu("Применить слой CarGhost")]
        public void ApplyGhostLayerNow()
        {
            _layeredGhost = null;
            _layeredCollider = null;
            ApplyGhostLayer();
        }

        /// <summary>
        /// Найти сокет по лучу. Возвращает первый подходящий сокет
        /// (или null, если под прицелом ничего подходящего нет).
        /// </summary>
        public static CarPartSocket FromRay(Ray ray, float distance, int layerMask,
            QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Collide)
        {
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, distance, layerMask, triggerInteraction))
                return null;
            return FromCollider(hit.collider);
        }

        /// <summary>
        /// Путь по иерархии относительно корня менеджера (или корня сцены).
        /// Используется как идентификатор сокета, если поле socketId пустое.
        /// </summary>
        private string ComputePathId()
        {
            Transform root = null;
            CarAssemblyManager mgr = Manager;
            if (mgr != null) root = mgr.transform;

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            Transform current = transform;

            while (current != null)
            {
                if (root != null && current == root) break;

                if (sb.Length > 0) sb.Insert(0, '/');
                sb.Insert(0, current.name);

                current = current.parent;
            }

            string path = sb.ToString();
            return string.IsNullOrEmpty(path) ? name : path;
        }

        // ------------------------------------------------------------------ визуал

        private void ApplyGhostState(GhostState state)
        {
            EnsurePrepared();

            bool showGhost = state == GhostState.Neutral || state == GhostState.Highlighted ||
                             state == GhostState.Targeted;

            if (ghostObject != null)
            {
                ghostObject.SetActive(showGhost);

                if (showGhost)
                {
                    Color color;
                    float emission;
                    if (state == GhostState.Targeted) { color = TargetedColor; emission = 1.0f; }
                    else if (state == GhostState.Highlighted) { color = HighlightedColor; emission = 0.7f; }
                    else { color = NeutralColor; emission = 0.45f; }

                    ApplyGhostColor(color, emission);
                }
            }

            // Коллайдер сокета НЕ переключается здесь.
            // Его состоянием управляет менеджер сборки: коллайдер включён
            // только у сокетов ТЕКУЩЕГО этапа (иначе игрок целился бы в
            // деталь будущего этапа и получал десятки лишних физических
            // препятствий вокруг машины).
            // Здесь только гасим коллайдер у уже установленной детали.

            if (state == GhostState.Installed) ApplyInstalledState();
        }

        /// <summary>
        /// Включить или выключить коллайдеры сокета (наведение).
        ///
        /// Менеджер включает коллайдеры только у сокетов текущего этапа:
        /// иначе игрок целился бы в деталь будущего этапа и не мог бы её
        /// поставить (сборка строго по этапам).
        /// </summary>
        public void SetSocketColliderEnabled(bool value)
        {
            SetSocketCollidersEnabled(value);
        }

        /// <summary>
        /// Включить/выключить объект сокета целиком.
        ///
        /// Выключение объекта сокета - самый дешёвый способ убрать сокет
        /// других этапов из игры: пропадают и призрак, и коллайдеры, и сам
        /// объект не участвует в Raycast вообще.
        ///
        /// Важно: установленная деталь (installedVisual) лежит ВНЕ объекта
        /// сокета (в префабе это отдельный узел Part_*), поэтому выключение
        /// сокета не прячет уже установленную деталь. Но если вдруг деталь
        /// окажется внутри сокета - объект останется включённым.
        /// </summary>
        public void SetSocketActive(bool value)
        {
            if (!value && installedVisual != null && installedVisual.transform.IsChildOf(transform))
            {
                // установленная деталь внутри сокета - не отключаем
                return;
            }

            if (gameObject.activeSelf != value) gameObject.SetActive(value);
        }

        /// <summary>Включён ли сейчас объект сокета.</summary>
        public bool IsSocketActive => gameObject.activeSelf;

        /// <summary>
        /// Включить или выключить все коллайдеры сокета.
        ///
        /// У сокета на CarGhost может быть несколько коллайдеров -
        /// по одному на каждый меш узла (так наводиться можно на любую
        /// часть узла, и наведение не перехватывается соседними узлами).
        /// Поэтому включает/выключает их все, а не только основной.
        /// </summary>
        private void SetSocketCollidersEnabled(bool value)
        {
            if (socketCollider == null) return;

            socketCollider.enabled = value;

            Collider[] all = socketCollider.GetComponents<Collider>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || all[i] == socketCollider) continue;
                all[i].enabled = value;
            }
        }

        private void ApplyInstalledState()
        {
            EnsurePrepared();

            if (ghostObject != null) ghostObject.SetActive(false);

            SetSocketCollidersEnabled(false);

            if (_spawnedInstance == null && partPrefab != null)
            {
                Transform parent = spawnPoint != null ? spawnPoint : transform;
                _spawnedInstance = Instantiate(partPrefab, parent.position, parent.rotation);
                _spawnedInstance.name = partPrefab.name;
                if (spawnPoint != null) _spawnedInstance.transform.SetParent(spawnPoint, true);
            }

            if (installedVisual != null) installedVisual.SetActive(true);
        }

        /// <summary>
        /// Задать цвет призрака через MaterialPropertyBlock.
        /// Никакие материалы при этом не создаются и не клонируются.
        /// </summary>
        private void ApplyGhostColor(Color color, float emissionScale = 0.5f)
        {
            if (ghostObject == null) return;

            Renderer[] renderers = ghostObject.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;

                if (_propertyBlock == null) _propertyBlock = new MaterialPropertyBlock();
                r.GetPropertyBlock(_propertyBlock);
                _propertyBlock.Clear();

                // URP (Lit/Unlit) - "_BaseColor"
                _propertyBlock.SetColor(ShaderIds.BaseColor, color);
                // Built-in (Standard) - "_Color"
                _propertyBlock.SetColor(ShaderIds.Color, color);
                // эмиссия - чтобы призрак "светился" в URP и в Built-in
                _propertyBlock.SetColor(ShaderIds.EmissionColor, color * emissionScale);

                r.SetPropertyBlock(_propertyBlock);
            }
        }

        /// <summary>
        /// Подготовить материал призрака: один раз создать прозрачный материал-шаблон
        /// (URP Lit/Unlit или Built-in Standard) и повесить его на все рендереры призрака.
        /// Цвет потом меняется через MaterialPropertyBlock - материал не клонируется.
        /// </summary>
        private void PrepareGhostMaterial()
        {
            if (ghostObject == null) return;

            // Если пользователь назначил свой материал-шаблон - используем его.
            // Иначе берём общий прозрачный материал (создаётся один раз).
            Material material = ghostMaterial != null ? ghostMaterial : GetSharedGhostMaterial();
            if (material == null) return;

            Renderer[] renderers = ghostObject.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;

                // sharedMaterial - материал не клонируется на каждом рендерере
                r.sharedMaterial = material;
            }
        }

        /// <summary>
        /// Общий для всех призраков прозрачный материал.
        /// Создаётся один раз за сессию и переиспользуется.
        /// </summary>
        public static Material GetSharedGhostMaterial()
        {
            if (_sharedGhostMaterial != null) return _sharedGhostMaterial;

            Shader shader = ResolveGhostShader();
            if (shader == null) return null;

            _sharedGhostMaterial = new Material(shader);
            _sharedGhostMaterial.name = "CarAssembly_GhostMaterial(Runtime)";

            // Прозрачность: в URP нужен Surface Type = Transparent,
            // в Built-in у Standard - режим Transparent (_Mode = 3).
            if (_sharedGhostMaterial.HasProperty("_Surface"))
            {
                // URP: 0 = Opaque, 1 = Transparent
                _sharedGhostMaterial.SetFloat("_Surface", 1f);
                _sharedGhostMaterial.SetFloat("_Blend", 0f); // Alpha blend
                _sharedGhostMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _sharedGhostMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _sharedGhostMaterial.SetFloat("_ZWrite", 0f);
                _sharedGhostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _sharedGhostMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            if (_sharedGhostMaterial.HasProperty("_Mode"))
            {
                // Built-in Standard: 3 = Transparent
                _sharedGhostMaterial.SetFloat("_Mode", 3f);
                _sharedGhostMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _sharedGhostMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _sharedGhostMaterial.SetFloat("_ZWrite", 0f);
                _sharedGhostMaterial.EnableKeyword("_ALPHABLEND_ON");
                _sharedGhostMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                _sharedGhostMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            return _sharedGhostMaterial;
        }

        /// <summary>
        /// Выбрать шейдер призрака: URP Lit/Unlit, если проект на URP,
        /// иначе Built-in Standard.
        /// </summary>
        private static Shader ResolveGhostShader()
        {
            if (_sharedGhostShader != null) return _sharedGhostShader;

            // URP
            _sharedGhostShader = Shader.Find("Universal Render Pipeline/Lit");
            if (_sharedGhostShader == null)
                _sharedGhostShader = Shader.Find("Universal Render Pipeline/Unlit");

            // Built-in
            if (_sharedGhostShader == null)
                _sharedGhostShader = Shader.Find("Standard");

            // самый последний вариант - стандартный шейдер прозрачности
            if (_sharedGhostShader == null)
                _sharedGhostShader = Shader.Find("Sprites/Default");

            return _sharedGhostShader;
        }

        /// <summary>
        /// ID свойств шейдера. URP и Built-in используют разные имена,
        /// поэтому задаём оба.
        /// </summary>
        private static class ShaderIds
        {
            public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
            public static readonly int Color = Shader.PropertyToID("_Color");
            public static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        }
    }
}
