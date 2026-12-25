using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Apocrife.Inventory;
using Apocrife.Crafting;
using Apocrife.UI;
using Apocrife.Core;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Взаимодействие по прицелу.
    ///
    /// Каждый кадр ищет цель: сначала цели, доступные всегда (выход из машины),
    /// затем луч из центра экрана, затем конус перед игроком
    /// (в камере от третьего лица центр экрана упирается в спину персонажа).
    /// Показывает подсказку и выполняет действие по клавише цели.
    /// </summary>
    public class PlayerInteraction : MonoBehaviour
    {
        public static PlayerInteraction Instance { get; private set; }

        [Header("Наведение")]
        [Tooltip("Длина луча из центра экрана, метры")]
        public float rayDistance = 6f;

        [Tooltip("Полуугол конуса перед игроком, градусы")]
        public float coneAngle = 38f;

        [Tooltip("Максимальная дистанция до цели в конусе, метры")]
        public float coneDistance = 6f;

        /// <summary>Текущая цель под прицелом.</summary>
        public InteractionTarget Current { get; private set; }

        private InteractionUI _ui;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("PlayerInteraction");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PlayerInteraction>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!CanInteract())
            {
                // в меню или при открытом окне прицел не нужен
                SetTarget(null);
                if (_ui != null) _ui.SetVisible(false);
                return;
            }

            InteractionTarget target = FindTarget();
            SetTarget(target);

            if (target == null) return;
            if (target.interactKey == KeyCode.None) return;
            if (!Input.GetKeyDown(target.interactKey)) return;

            target.Interact();

            // после действия цель могла исчезнуть - пересчитываем
            SetTarget(FindTarget());
        }

        /// <summary>Доступно ли взаимодействие сейчас (сцена и открытые окна).</summary>
        public static bool CanInteract()
        {
            if (InventoryUI.AnyOpen) return false;
            if (ChestUI.AnyOpen) return false;
            if (CraftingUI.AnyOpen) return false;
            if (Apocrife.Dev.DevMenu.AnyOpen) return false;
            if (ESCMenu.AnyOpen) return false;

            Scene scene = SceneManager.GetActiveScene();
            if (!SceneCursorState.IsGameplayScene(scene)) return false;

            return true;
        }

        // ------------------------------------------------------------------ поиск цели

        private InteractionTarget FindTarget()
        {
            // выход из машины доступен всегда - он важнее всего остального
            InteractionTarget always = FindAlwaysAvailable();
            if (always != null) return always;

            Camera cam = GameCamera.Find();
            if (cam == null) return null;

            InteractionTarget hit = FindByRay(cam);
            if (hit != null) return hit;

            return FindInCone(cam);
        }

        /// <summary>Луч из центра экрана. Коллайдеры персонажа игнорируются.</summary>
        private InteractionTarget FindByRay(Camera cam)
        {
            Vector3 screenCenter = new Vector3(cam.pixelWidth * 0.5f, cam.pixelHeight * 0.5f, 0f);
            Ray ray = cam.ScreenPointToRay(screenCenter);

            RaycastHit[] hits = Physics.RaycastAll(ray, rayDistance, GetInteractionMask(), QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            Transform player = GetPlayerTransform();
            Vector3 sightOrigin = GetSightOrigin(cam, player);

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;

                // персонаж сам себя перекрывает - пропускаем его коллайдеры
                if (IsPlayerCollider(col, player)) continue;

                InteractionTarget target = col.GetComponentInParent<InteractionTarget>();
                if (target != null)
                {
                    if (target.IsAvailable && IsReachable(target, player) &&
                        !IsObstructed(target, sightOrigin, player))
                    {
                        return target;
                    }

                    if (col.isTrigger) continue;
                    return null;
                }

                // триггеры (подбор предметов, зоны и т.п.) обзор не перекрывают
                if (col.isTrigger) continue;

                // первое твёрдое препятствие (стена, дверь, пропс) перекрывает цель
                return null;
            }

            return null;
        }

        /// <summary>
        /// Маска слоёв для луча взаимодействия.
        ///
        /// Слой CarGhost (призраки деталей и коллайдеры сокетов системы сборки
        /// автомобиля) из неё исключён. Призраки - это визуальная подсказка
        /// сборки, а коллайдеры сокетов обслуживает CarAssemblyInteractor;
        /// в общую маску взаимодействия они попадать не должны.
        /// </summary>
        private static int GetInteractionMask()
        {
            int mask = ~0;

            int ghostLayer = LayerMask.NameToLayer("CarGhost");
            if (ghostLayer >= 0) mask &= ~(1 << ghostLayer);

            return mask;
        }

        /// <summary>Цель в конусе перед камерой - запасной вариант, если луч ничего не нашёл.</summary>
        private InteractionTarget FindInCone(Camera cam)
        {
            Vector3 origin = cam.transform.position;

            Vector3 forward = cam.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            Transform player = GetPlayerTransform();
            Vector3 sightOrigin = GetSightOrigin(cam, player);

            InteractionTarget best = null;
            float bestDistance = float.MaxValue;

            IList<InteractionTarget> targets = InteractionTarget.All;

            for (int i = 0; i < targets.Count; i++)
            {
                InteractionTarget t = targets[i];
                if (t == null || !t.IsAvailable) continue;
                if (t.AlwaysAvailable) continue;

                Vector3 to = t.FocusPoint - origin;

                // цель должна быть перед камерой
                float along = Vector3.Dot(to, forward);
                if (along <= 0.05f) continue;
                if (along > coneDistance) continue;

                float angle = Vector3.Angle(forward, to);
                if (angle > coneAngle) continue;

                // и по расстоянию до персонажа
                if (!IsReachable(t, player)) continue;

                // между персонажем и целью не должно быть стены/препятствия
                if (IsObstructed(t, sightOrigin, player)) continue;

                if (along < bestDistance)
                {
                    bestDistance = along;
                    best = t;
                }
            }

            return best;
        }

        /// <summary>Цели, доступные всегда (например, выход из машины).</summary>
        private InteractionTarget FindAlwaysAvailable()
        {
            IList<InteractionTarget> targets = InteractionTarget.All;
            InteractionTarget best = null;

            for (int i = 0; i < targets.Count; i++)
            {
                InteractionTarget t = targets[i];
                if (t == null || !t.IsAvailable) continue;
                if (!t.AlwaysAvailable) continue;

                if (best == null) best = t;
            }

            return best;
        }

        // ------------------------------------------------------------------ проверки

        /// <summary>Цель не дальше её maxDistance от персонажа.</summary>
        private static bool IsReachable(InteractionTarget target, Transform player)
        {
            if (player == null) return true;

            float limit = target.maxDistance > 0f ? target.maxDistance : 4f;
            return Vector3.Distance(player.position, target.FocusPoint) <= limit;
        }

        /// <summary>Точка обзора: уровень глаз/груди персонажа, иначе позиция камеры.</summary>
        private static Vector3 GetSightOrigin(Camera cam, Transform player)
        {
            if (player != null)
            {
                CharacterController cc = player.GetComponentInChildren<CharacterController>();
                if (cc != null)
                {
                    return cc.transform.TransformPoint(cc.center + Vector3.up * (cc.height * 0.25f));
                }
                return player.position + Vector3.up * 1.4f;
            }

            return cam != null ? cam.transform.position : Vector3.up * 1.4f;
        }

        /// <summary>
        /// Перекрыт ли прямой обзор от точки обзора до FocusPoint цели.
        /// Игнорируются коллайдеры персонажа, самой цели и триггеры; стены, двери, пропсы и прочие
        /// твёрдые коллайдеры считаются препятствием.
        /// </summary>
        private static bool IsObstructed(InteractionTarget target, Vector3 origin, Transform player)
        {
            if (target == null) return true;

            Vector3 end = target.FocusPoint;
            Vector3 delta = end - origin;
            float distance = delta.magnitude;
            if (distance <= 0.001f) return false;

            RaycastHit[] hits = Physics.RaycastAll(origin, delta / distance, distance,
                GetInteractionMask(), QueryTriggerInteraction.Collide);

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (IsPlayerCollider(col, player)) continue;
                if (col.isTrigger) continue;

                InteractionTarget owner = col.GetComponentInParent<InteractionTarget>();
                if (owner == target) continue;

                return true;
            }

            return false;
        }

        /// <summary>Коллайдер принадлежит персонажу.</summary>
        private static bool IsPlayerCollider(Collider col, Transform player)
        {
            if (player != null && col.transform.IsChildOf(player)) return true;

            if (col.GetComponentInParent<CharacterController>() != null) return true;
            if (col.GetComponentInParent<Muryotaisu.MuryotaisuController>() != null) return true;
            if (col.GetComponentInParent<PlayerController>() != null) return true;

            return false;
        }

        // ------------------------------------------------------------------ интерфейс

        private void SetTarget(InteractionTarget target)
        {
            if (Current != null && Current != target) Current.SetHighlighted(false);

            Current = target;

            if (target != null) target.SetHighlighted(true);

            if (_ui == null)
            {
                GameObject go = new GameObject("InteractionUI");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _ui = go.AddComponent<InteractionUI>();
            }

            _ui.SetVisible(true);
            _ui.SetTarget(target);
        }

        /// <summary>Позиция персонажа (контроллер, а не служебный объект инвентаря).</summary>
        private static Transform GetPlayerTransform()
        {
            return PlayerLookup.Find();
        }
    }
}
