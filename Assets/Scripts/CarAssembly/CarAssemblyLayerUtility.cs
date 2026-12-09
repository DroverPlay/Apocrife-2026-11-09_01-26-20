using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Управление слоем "CarGhost" для призраков (голограмм) деталей.
    ///
    /// Зачем отдельный слой:
    ///  - призраки не должны быть целью лучей других систем
    ///    (PlayerInteraction, интеракторы, физика);
    ///  - призраки не должны попадать в трассировку света в URP;
    ///  - слой можно исключить из масок, не трогая сами объекты.
    ///
    /// Слой создаётся АВТОМАТИЧЕСКИ:
    ///  - в редакторе - при загрузке проекта (InitializeOnLoadMethod);
    ///  - если слоя нет и систему запустили в редакторе - при первом обращении.
    ///
    /// Если слой уже создан вручную (Project Settings > Tags and Layers),
    /// код его НЕ пересоздаёт и не трогает - он просто использует найденный индекс.
    ///
    /// В собранном билде слои создать нельзя (они запекаются в билд),
    /// поэтому там слой должен существовать в проекте. Если его нет -
    /// система работает без переноса на слой и пишет предупреждение в консоль.
    /// </summary>
    public static class CarAssemblyLayerUtility
    {
        /// <summary>Имя слоя для призраков.</summary>
        public const string GhostLayerName = "CarGhost";

        /// <summary>Первый пользовательский индекс слоя (0..7 заняты Unity).</summary>
        public const int FirstUserLayerIndex = 8;

        /// <summary>Последний доступный пользовательский индекс слоя.</summary>
        public const int LastUserLayerIndex = 31;

        private static bool _resolved;
        private static int _index = -1;

        /// <summary>
        /// Индекс слоя CarGhost (-1, если слоя нет).
        /// Только читает существующий слой, ничего не создаёт.
        /// </summary>
        public static int GhostLayerIndex
        {
            get
            {
                Resolve();
                return _index;
            }
        }

        /// <summary>Существует ли слой CarGhost в проекте.</summary>
        public static bool LayerExists
        {
            get
            {
                Resolve();
                return _index >= 0;
            }
        }

        /// <summary>
        /// Найти индекс слоя CarGhost (без создания).
        /// Если слой не найден - поиск повторяется при следующем обращении:
        /// слой мог быть создан вручную или другим экземпляром системы.
        /// </summary>
        public static void Resolve()
        {
            if (_resolved && _index >= 0) return;

            _resolved = true;
            _index = LayerMask.NameToLayer(GhostLayerName);
        }

        /// <summary>
        /// Гарантировать, что слой CarGhost существует.
        /// В редакторе - создаёт свободный слой в диапазоне 8..31,
        /// если такого слоя ещё нет. Возвращает индекс слоя (-1 - не получилось).
        /// </summary>
        public static int EnsureLayer()
        {
            Resolve();
            if (_index >= 0) return _index;

#if UNITY_EDITOR
            // Во время Play Mode менять TagManager нельзя - это вызывает
            // перезагрузку настроек проекта. Слой к этому моменту уже создан
            // обработчиком EnsureLayerOnEditorLoad.
            if (!Application.isPlaying)
            {
                _index = CreateLayerInEditor();
                if (_index >= 0)
                {
                    _resolved = true;
                    return _index;
                }
            }
#endif
            return -1;
        }

        /// <summary>
        /// Индекс слоя CarGhost для масок лучей.
        /// Если слоя нет - возвращается -1 (маску нужно строить вручную).
        /// </summary>
        public static int GhostLayerBit
        {
            get
            {
                int layer = GhostLayerIndex;
                return layer >= 0 ? 1 << layer : 0;
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// Создаём слой при загрузке редактора - чтобы к моменту запуска игры
        /// слой уже был в проекте и его не пришлось бы трогать в Play Mode.
        ///
        /// InitializeOnLoadMethod срабатывает при каждой загрузке домена
        /// (перезапуск редактора, перекомпиляция скриптов). Если в этот момент
        /// TagManager ещё не готов - повторяем попытку на следующих тиках.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void EnsureLayerOnEditorLoad()
        {
            // Через delayCall: в момент загрузки редактора ассеты ещё
            // могут импортироваться, и запись в TagManager вызвала бы
            // повторную перезагрузку. Откладываем на следующий тик.
            EditorApplication.delayCall += EnsureLayerWithRetry;

            // Страховка перед входом в Play Mode: слой должен существовать
            // ДО запуска игры, потому что в Play Mode TagManager менять нельзя
            // (это вызывает перезагрузку домена и обрывает игру).
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;

            // перед стартом игры убеждаемся, что слой есть
            if (LayerMask.NameToLayer(GhostLayerName) < 0) EnsureLayer();
        }

        private static int _retryCount;

        private static void EnsureLayerWithRetry()
        {
            if (LayerMask.NameToLayer(GhostLayerName) >= 0)
            {
                _retryCount = 0;
                return;
            }

            if (EnsureLayer() >= 0)
            {
                _retryCount = 0;
                return;
            }

            // не получилось - пробуем ещё раз на следующих тиках (до 10 попыток)
            _retryCount++;
            if (_retryCount < 10)
                EditorApplication.delayCall += EnsureLayerWithRetry;
            else
                _retryCount = 0;
        }

        /// <summary>
        /// Создать слой в TagManager.asset: берём первый свободный
        /// пользовательский индекс в диапазоне 8..31.
        /// </summary>
        private static int CreateLayerInEditor()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return -1;

            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            if (layers == null) return -1;

            for (int i = FirstUserLayerIndex; i <= LastUserLayerIndex; i++)
            {
                SerializedProperty element = layers.GetArrayElementAtIndex(i);
                if (element == null) continue;
                if (!string.IsNullOrEmpty(element.stringValue)) continue;

                element.stringValue = GhostLayerName;
                tagManager.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();

                Debug.Log("[CarAssembly] Создан слой \"" + GhostLayerName + "\" (индекс " + i + ").");

                return i;
            }

            Debug.LogWarning("[CarAssembly] Не удалось создать слой \"" + GhostLayerName +
                             "\": в диапазоне " + FirstUserLayerIndex + ".." + LastUserLayerIndex +
                             " нет свободных слотов. Создайте его вручную " +
                             "(Project Settings > Tags and Layers).");
            return -1;
        }
#endif

        /// <summary>
        /// Перевести объект и всех его потомков на слой CarGhost.
        /// </summary>
        public static void SetLayerRecursive(GameObject target, int layer)
        {
            if (target == null || layer < 0) return;

            target.layer = layer;
            for (int i = 0; i < target.transform.childCount; i++)
                SetLayerRecursive(target.transform.GetChild(i).gameObject, layer);
        }
    }
}
