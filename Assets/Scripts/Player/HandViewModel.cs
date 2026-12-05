using System.Collections.Generic;
using UnityEngine;
using Apocrife.Inventory;

namespace Apocrife.Player
{
    /// <summary>
    /// Показ выбранного предмета в руках.
    ///
    /// Игрок выбирает слот быстрого доступа (клавиши 1-6 или клик по слоту
    /// в окне инвентаря) - предмет показывается перед камерой (вариант A)
    /// или в руке персонажа (вариант B).
    ///
    /// Это только предпросмотр: предмет остаётся в инвентаре и не списывается.
    /// Показываются только готовые детали машины (ItemCategory.Part),
    /// у которых есть 3D-префаб - полуфабрикаты и сырьё в руках не появляются.
    ///
    /// Модель всегда приводится к общему размеру, иначе бампер и болт
    /// выглядели бы в кадре совершенно по-разному.
    /// </summary>
    public class HandViewModel : MonoBehaviour
    {
        /// <summary>Куда показывать модель.</summary>
        public enum ViewMode
        {
            /// <summary>Вариант A: перед камерой (вид от первого лица).</summary>
            Camera,

            /// <summary>Вариант B: в руке персонажа.</summary>
            HandBone
        }

        public static HandViewModel Instance { get; private set; }

        [Header("Режим показа")]
        public ViewMode mode = ViewMode.Camera;

        [Header("Вариант A: перед камерой")]
        [Tooltip("Смещение модели относительно камеры")]
        public Vector3 cameraOffset = new Vector3(0.26f, -0.16f, 0.62f);
        [Tooltip("Поворот модели относительно камеры")]
        public Vector3 cameraEuler = new Vector3(8f, 150f, 0f);
        [Tooltip("Размер модели в кадре, метры")]
        public float cameraSize = 0.30f;

        [Header("Вариант B: в руке персонажа")]
        [Tooltip("Кандидаты имени кости руки - берётся первая найденная")]
        public string[] handBoneCandidates = { "Hand_R", "Hand.R", "RightHand" };
        public Vector3 handOffset = new Vector3(0.06f, -0.02f, 0.10f);
        public Vector3 handEuler = new Vector3(0f, 0f, 0f);
        [Tooltip("Размер модели в руке, метры")]
        public float handSize = 0.28f;

        [Header("Правила")]
        [Tooltip("Показывать только готовые детали машины")]
        public bool onlyCarParts = true;

        [Tooltip("Слой, который не цепляет лучи камеры и взаимодействия")]
        public string viewModelLayer = "Ignore Raycast";

        [Tooltip("Максимальное расстояние до кости руки, метры")]
        public float handMaxDistance = 8f;

        private int _selectedSlot = -1;
        private GameObject _model;
        private Transform _modelRoot;
        private Vector3 _baseScale = Vector3.one;
        private Camera _camera;
        private Transform _handBone;
        private float _resolveTimer;

        /// <summary>Индекс выбранного слота быстрого доступа (0-5), -1 - ничего не выбрано.</summary>
        public int SelectedSlot => _selectedSlot;

        /// <summary>Показывается ли сейчас модель в руках.</summary>
        public bool IsVisible => _model != null && _model.activeSelf;

        /// <summary>Текущий режим показа.</summary>
        public ViewMode Mode => mode;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("HandViewModel");
            DontDestroyOnLoad(go);
            go.AddComponent<HandViewModel>();
        }

        private void Awake()
        {
            Instance = this;
            HookRenderCamera();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Camera.onPreRender -= OnCameraPreRender;
        }

        private void Update()
        {
            if (_model == null) return;

            // раз в пол-секунды переискиваем камеру и руку: мог смениться вид,
            // персонаж мог появиться или сесть в машину
            _resolveTimer += Time.unscaledDeltaTime;
            if (_resolveTimer >= 0.5f)
            {
                _resolveTimer = 0f;
                _camera = null;
                _handBone = null;
            }

            bool ready = PlaceModel();
            bool show = ready && ShouldShow();
            if (_model.activeSelf != show) _model.SetActive(show);
        }

        // ------------------------------------------------------------------ выбор предмета

        /// <summary>Выбрать слот быстрого доступа для показа в руках.</summary>
        public void SetSelectedSlot(int hotbarIndex)
        {
            if (hotbarIndex < 0 || hotbarIndex >= PlayerInventory.HotbarSize) return;

            _selectedSlot = hotbarIndex;
            Refresh();
        }

        /// <summary>Сбросить выбор (предмет из рук исчезает).</summary>
        public void ClearSelection()
        {
            _selectedSlot = -1;
            DestroyModel();
        }

        /// <summary>Переключить вариант показа: перед камерой или в руке.</summary>
        public void ToggleMode()
        {
            mode = mode == ViewMode.Camera ? ViewMode.HandBone : ViewMode.Camera;
            DestroyModel();
            Refresh();
        }

        // ------------------------------------------------------------------ модель

        private void Refresh()
        {
            ItemDefinition def = CurrentDefinition();

            if (def == null || def.worldPrefab == null)
            {
                DestroyModel();
                return;
            }

            if (_model != null)
            {
                // та же деталь - просто обновляем положение
                if (_modelRoot != null && _modelRoot.name == def.worldPrefab.name + "_viewmodel")
                {
                    PlaceModel();
                    return;
                }
                DestroyModel();
            }

            SpawnModel(def);
        }

        private ItemDefinition CurrentDefinition()
        {
            if (_selectedSlot < 0) return null;

            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null) return null;

            ItemStack stack = inv.GetStack(PlayerInventory.GridSize + _selectedSlot);
            if (stack == null || stack.IsEmpty || stack.definition == null) return null;

            if (onlyCarParts && stack.definition.category != ItemCategory.Part) return null;

            return stack.definition;
        }

        private void SpawnModel(ItemDefinition def)
        {
            _model = Instantiate(def.worldPrefab);
            _model.name = def.worldPrefab.name + "_viewmodel";
            _modelRoot = _model.transform;
            _baseScale = _modelRoot.localScale;

            // модель не должна мешать: без коллайдеров и на невидимом для лучей слое
            int layer = LayerMask.NameToLayer(viewModelLayer);
            if (layer >= 0) SetLayerRecursive(_model, layer);

            Collider[] cols = _model.GetComponentsInChildren<Collider>();
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;

            PlaceModel();
        }

        private void DestroyModel()
        {
            if (_model != null) Destroy(_model);
            _model = null;
            _modelRoot = null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
                SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
        }

        // ------------------------------------------------------------------ размещение

        /// <summary>
        /// Поставить модель туда, где она должна быть в текущем режиме.
        /// Возвращает false, если нет ни камеры, ни кости руки.
        /// </summary>
        private bool PlaceModel()
        {
            if (_model == null) return false;

            Transform parent;
            Vector3 offset;
            Vector3 euler;
            float targetSize;

            if (mode == ViewMode.Camera)
            {
                Camera cam = ResolveCamera();
                if (cam == null) return false;

                parent = cam.transform;
                offset = cameraOffset;
                euler = cameraEuler;
                targetSize = cameraSize;
            }
            else
            {
                Transform bone = ResolveHandBone();
                if (bone == null) return false;

                parent = bone;
                offset = handOffset;
                euler = handEuler;
                targetSize = handSize;
            }

            _model.transform.SetParent(parent, false);
            _model.transform.localRotation = Quaternion.Euler(euler);
            _model.transform.localPosition = Vector3.zero;
            _model.transform.localScale = _baseScale;

            FitWorldSize(parent, targetSize);
            CenterGeometry(offset);

            return true;
        }

        /// <summary>
        /// Привести модель к общему размеру в мировых единицах, чтобы детали
        /// выглядели одинаково (кость руки может иметь свой масштаб).
        /// </summary>
        private void FitWorldSize(Transform parent, float targetSize)
        {
            if (_modelRoot == null || targetSize <= 0f) return;

            Bounds bounds;
            if (!TryGetWorldBounds(out bounds)) return;

            // у зеркальной кости границы получаются отрицательными,
            // поэтому размер считаем по модулю
            float maxSize = Mathf.Max(Mathf.Abs(bounds.size.x),
                             Mathf.Max(Mathf.Abs(bounds.size.y), Mathf.Abs(bounds.size.z)));
            if (maxSize < 0.0001f) return;

            float factor = targetSize / maxSize;
            Vector3 scale = _baseScale * factor;

            // если у кости или самого префаба масштаб зеркальный, Unity
            // переворачивает нормали - деталь становится невидимой.
            // Выворачиваем модель обратно по знаку определителя матрицы мира.
            if (_modelRoot.localToWorldMatrix.determinant < 0f)
                scale = new Vector3(-scale.x, scale.y, scale.z);

            _modelRoot.localScale = scale;
        }

        /// <summary>
        /// Сместить модель так, чтобы геометрия, а не точка пивота префаба,
        /// оказалась в нужном месте кадра.
        /// </summary>
        private void CenterGeometry(Vector3 offset)
        {
            Bounds bounds;
            if (!TryGetWorldBounds(out bounds)) return;

            Transform parent = _modelRoot.parent;
            if (parent == null) return;

            Vector3 desired = parent.position + parent.rotation * offset;
            Vector3 shift = bounds.center - _modelRoot.position;
            _modelRoot.position = desired - _modelRoot.rotation * shift;
        }

        /// <summary>
        /// Мировые границы геометрии модели. Считаем вручную по мешам,
        /// потому что Renderer.bounds обновляется не сразу после смены трансформа.
        /// </summary>
        private bool TryGetWorldBounds(out Bounds bounds)
        {
            bounds = new Bounds();
            bool any = false;

            if (_modelRoot == null) return false;

            Renderer[] rends = _modelRoot.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                Mesh mesh = null;

                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh;

                if (mesh == null)
                {
                    SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
                    if (smr != null) mesh = smr.sharedMesh;
                }

                if (mesh == null) continue;

                Bounds mb = mesh.bounds;
                Matrix4x4 m = r.localToWorldMatrix;
                Vector3 c = m.MultiplyPoint3x4(mb.center);
                Vector3 e = m.MultiplyVector(mb.extents);

                Bounds b = new Bounds(c, e * 2f);
                if (!any)
                {
                    bounds = b;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(b);
                }
            }

            return any;
        }

        // ------------------------------------------------------------------ камера

        /// <summary>
        /// Камера, которая сейчас рисует игровой кадр.
        ///
        /// Camera.main в сценах часто без тега MainCamera, а камера персонажа
        /// может быть отключена или не рендерить кадр. Поэтому сначала
        /// смотрим, какие камеры реально отрисовали кадр (Camera.onPreRender),
        /// и только потом берём Camera.main и любую активную камеру.
        /// </summary>
        public static Camera FindRenderCamera()
        {
            HookRenderCamera();

            if (_renderCamera != null && _renderCamera.isActiveAndEnabled &&
                _renderCamera.cameraType == CameraType.Game)
            {
                return _renderCamera;
            }

            Camera main = Camera.main;
            if (main != null && main.cameraType == CameraType.Game) return main;

            Camera best = null;
            Camera[] cams = Camera.allCameras;
            for (int i = 0; i < cams.Length; i++)
            {
                Camera c = cams[i];
                if (c == null || c.cameraType != CameraType.Game) continue;
                if (!c.enabled || c.targetTexture != null) continue;
                if (best == null || c.depth > best.depth) best = c;
            }
            if (best != null) return best;

            return Apocrife.Core.GameCamera.Find();
        }

        private static Camera _renderCamera;
        private static bool _renderHooked;

        private static void HookRenderCamera()
        {
            if (_renderHooked) return;
            _renderHooked = true;
            Camera.onPreRender += OnCameraPreRender;
        }

        private static void OnCameraPreRender(Camera cam)
        {
            if (cam == null) return;
            if (cam.cameraType != CameraType.Game) return;

            _renderCamera = cam;
        }

        private Camera ResolveCamera()
        {
            if (_camera == null || !_camera.isActiveAndEnabled)
                _camera = FindRenderCamera();

            return _camera;
        }

        // ------------------------------------------------------------------ кость руки

        /// <summary>
        /// Кость руки персонажа, ближайшая к камере.
        /// В игре это рука самого игрока, в тестах - тот персонаж, который
        /// поставили перед камерой.
        /// </summary>
        private Transform ResolveHandBone()
        {
            if (_handBone != null) return _handBone;

            Camera cam = ResolveCamera();
            if (cam == null) return null;

            Transform best = null;
            float bestDistance = float.MaxValue;
            int bestPriority = 99;
            Transform fallback = null;
            float fallbackDistance = float.MaxValue;

            List<Transform> roots = CollectPlayerRoots();
            for (int i = 0; i < roots.Count; i++)
            {
                for (int priority = 0; priority < 2; priority++)
                {
                    List<Transform> bones = CollectHandBones(roots[i], priority == 0);
                    for (int b = 0; b < bones.Count; b++)
                    {
                        Transform bone = bones[b];
                        if (bone == null) continue;

                        // кость из скрытой иерархии (например, рука для вида
                        // от первого лица) - предмет в ней не видно
                        bool visible = bone.gameObject.activeInHierarchy;

                        float distance = Vector3.Distance(cam.transform.position, bone.position);
                        if (distance > handMaxDistance) continue;

                        // запасной вариант - если ни одна рука не попадает в кадр
                        if (visible && distance < fallbackDistance)
                        {
                            fallbackDistance = distance;
                            fallback = bone;
                        }

                        // рука за спиной камеры в кадр не попадёт
                        Vector3 toBone = bone.position - cam.transform.position;
                        float ahead = Vector3.Dot(toBone, cam.transform.forward);

                        if (!visible) continue;
                        if (ahead <= 0.05f) continue;

                        if (priority > bestPriority) continue;
                        if (priority == bestPriority && distance >= bestDistance) continue;

                        bestPriority = priority;
                        bestDistance = distance;
                        best = bone;
                    }

                    if (best != null) break;
                }
            }

            _handBone = best != null ? best : fallback;

            return _handBone;
        }

        private static List<Transform> CollectPlayerRoots()
        {
            List<Transform> roots = new List<Transform>();

            AddRoot(roots, Apocrife.Core.PlayerLookup.Find());

            Muryotaisu.MuryotaisuController[] controllers =
                Object.FindObjectsOfType<Muryotaisu.MuryotaisuController>();
            for (int i = 0; i < controllers.Length; i++)
                AddRoot(roots, controllers[i].transform);

            Muryotaisu.CameraController[] cameras =
                Object.FindObjectsOfType<Muryotaisu.CameraController>();
            for (int i = 0; i < cameras.Length; i++)
                AddRoot(roots, cameras[i].player);

            PlayerController[] playerControllers = Object.FindObjectsOfType<PlayerController>();
            for (int i = 0; i < playerControllers.Length; i++)
                AddRoot(roots, playerControllers[i].transform);

            CharacterController[] characterControllers = Object.FindObjectsOfType<CharacterController>();
            for (int i = 0; i < characterControllers.Length; i++)
                AddRoot(roots, characterControllers[i].transform);

            return roots;
        }

        private static void AddRoot(List<Transform> roots, Transform root)
        {
            if (root == null) return;
            if (roots.Contains(root)) return;
            roots.Add(root);
        }

        /// <summary>
        /// Все кости руки персонажа.
        /// exact = true - только кости с именем из списка кандидатов,
        /// exact = false - любая кость, в имени которой есть "Hand".
        /// </summary>
        private List<Transform> CollectHandBones(Transform root, bool exact)
        {
            List<Transform> found = new List<Transform>();
            if (root == null) return found;

            if (exact)
            {
                if (handBoneCandidates != null)
                {
                    for (int i = 0; i < handBoneCandidates.Length; i++)
                        FindAllByName(root, handBoneCandidates[i], found);
                }
            }
            else
            {
                FindAllByNameContains(root, "Hand", found);
            }

            return found;
        }

        private static void FindAllByName(Transform root, string name, List<Transform> found)
        {
            if (root == null || string.IsNullOrEmpty(name)) return;

            if (root.name == name && !found.Contains(root)) found.Add(root);

            for (int i = 0; i < root.childCount; i++)
                FindAllByName(root.GetChild(i), name, found);
        }

        private static void FindAllByNameContains(Transform root, string token, List<Transform> found)
        {
            if (root == null) return;

            if (root.name.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                !found.Contains(root))
            {
                found.Add(root);
            }

            for (int i = 0; i < root.childCount; i++)
                FindAllByNameContains(root.GetChild(i), token, found);
        }

        // ------------------------------------------------------------------ условия показа

        /// <summary>Должна ли модель быть видна прямо сейчас.</summary>
        private bool ShouldShow()
        {
            if (_model == null) return false;

            // в машине руки персонажа на руле - предмет в руках не нужен
            WRXCarSeat seat = FindObjectOfType<WRXCarSeat>();
            if (seat != null && seat.IsPlayerInside) return false;

            Camera cam = ResolveCamera();

            // от третьего лица предмет не показываем: персонаж и так виден
            // целиком, а в руке у него ничего нет
            if (cam != null)
            {
                Muryotaisu.CameraController controller = cam.GetComponent<Muryotaisu.CameraController>();
                if (controller != null && controller.enabled &&
                    controller.player != null && !controller.firstPersonMode)
                {
                    return false;
                }
            }

            if (mode == ViewMode.HandBone)
                return ResolveHandBone() != null;

            return cam != null;
        }
    }
}
