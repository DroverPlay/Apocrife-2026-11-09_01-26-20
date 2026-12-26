using System;
using System.Collections.Generic;
using UnityEngine;
using Apocrife.Interaction;

namespace Apocrife.Crafting
{
    /// <summary>
    /// Точка крафта в мире (верстак). Вешается на объект верстака.
    /// Регистрируется в статическом списке, чтобы менеджер крафта мог найти станцию по лучу.
    ///
    /// Сам способ открытия не меняется - верстак по-прежнему открывается по ПКМ.
    /// Как цель взаимодействия станция только показывает подсказку.
    /// </summary>
    public class CraftingStation : InteractionTarget
    {
        [Tooltip("Тип станции. Сейчас используется один — workbench.")]
        public string stationType = "workbench";

        [Tooltip("Радиус, с которого станция считается доступной")]
        public float interactRadius = 2.5f;

        [Tooltip("Смещение точки взаимодействия относительно объекта")]
        public Vector3 interactionOffset = Vector3.zero;

        [Tooltip("Высота точки прицеливания над основанием станции (чтобы луч не упирался в пол)")]
        public float focusHeight = 0.6f;

        [Header("Уровень верстака")]
        [Tooltip("Уровень станции: 1 - очередь крафта 1, 2 - очередь 2, 3 - очередь 3")]
        public int level = 1;

        /// <summary>Событие смены уровня станции.</summary>
        public static event Action<CraftingStation> LevelChanged;

        /// <summary>Сколько рецептов можно поставить в очередь одновременно.</summary>
        public int MaxQueueSize => Mathf.Clamp(level, 1, 3);

        private static readonly List<CraftingStation> Stations = new List<CraftingStation>();

        public static new IList<CraftingStation> All => Stations;
        private void Awake()
        {
            // верстак открывается по ПКМ - отдельной клавиши нет,
            // поэтому подсказка только информационная
            interactKey = KeyCode.None;

            if (actionLabel == InteractionTarget.DefaultActionLabel)
                actionLabel = "ПКМ — открыть верстак";

            level = LoadLevel();
        }

        /// <summary>Повысить уровень станции (максимум 3) и сохранить его.</summary>
        public void Upgrade()
        {
            if (level >= 3) return;

            SetLevel(level + 1);
        }

        /// <summary>Задать уровень станции напрямую (для отладки и сброса).</summary>
        public void SetLevel(int value)
        {
            level = Mathf.Clamp(value, 1, 3);
            SaveLevel();

            if (LevelChanged != null) LevelChanged(this);

            if (OnlineSession.IsOnline)
                OnlineWorldSync.PublishState(gameObject.scene.name,
                    OnlineWorldSync.BuildObjectPath(transform), "stationlevel", level.ToString());
        }

        /// <summary>Применить уровень станции, полученный с другого клиента (без сохранения и рассылки).</summary>
        public void SetLevelRemote(int value)
        {
            value = Mathf.Clamp(value, 1, 3);
            if (level == value) return;

            level = value;
            if (LevelChanged != null) LevelChanged(this);
        }

        /// <summary>Ключ сохранения уровня - своя на каждую сцену.</summary>
        private string SaveKey => "WorkbenchLevel_" + gameObject.scene.name;

        private void SaveLevel()
        {
            try
            {
                PlayerPrefs.SetInt(SaveKey, level);
                PlayerPrefs.Save();
            }
            catch (System.Exception)
            {
                // сохранение не критично
            }
        }

        private int LoadLevel()
        {
            try
            {
                return Mathf.Clamp(PlayerPrefs.GetInt(SaveKey, 1), 1, 3);
            }
            catch (System.Exception)
            {
                return 1;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();

            if (!Stations.Contains(this)) Stations.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();

            Stations.Remove(this);
        }

        public Vector3 InteractionPoint => transform.position + interactionOffset;

        public override Vector3 FocusPoint => InteractionPoint + Vector3.up * focusHeight;

        /// <summary>Ближайшая станция к точке, если она в пределах дистанции.</summary>
        public static CraftingStation FindNearest(Vector3 position, float maxDistance)
        {
            CraftingStation best = null;
            float bestDist = maxDistance * maxDistance;

            for (int i = 0; i < Stations.Count; i++)
            {
                CraftingStation s = Stations[i];
                if (s == null) continue;

                float d = (s.InteractionPoint - position).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = s;
                }
            }

            return best;
        }

        /// <summary>Станция, в которую попал луч из камеры (с небольшим допуском на толщину).</summary>
        public static CraftingStation FindUnderRay(Ray ray, float maxDistance, float sphereRadius)
        {
            RaycastHit hit;
            if (!Physics.SphereCast(ray, sphereRadius, out hit, maxDistance, ~0, QueryTriggerInteraction.Collide))
                return null;

            CraftingStation station = hit.collider.GetComponentInParent<CraftingStation>();
            return station;
        }
    }
}
