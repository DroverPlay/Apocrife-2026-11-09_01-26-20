using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Дверное полотно данжа: открытие/закрытие по клавише E через общую систему
    /// взаимодействия (InteractionTarget + PlayerInteraction, по умолчанию KeyCode.E).
    /// Pivot полотна находится в правом нижнем углу двери, поэтому открытие —
    /// это плавный поворот вокруг локальной оси Y.
    /// </summary>
    public class DungeonDoor : InteractionTarget
    {
        [Header("Дверь")]
        [Tooltip("Угол открытия вокруг локальной оси Y, градусы")]
        public float openAngle = 95f;

        [Tooltip("Длительность открытия/закрытия, секунды")]
        [Min(0.01f)] public float openDuration = 0.45f;

        [Tooltip("Начальное состояние: дверь открыта")]
        public bool isOpen;

        [Tooltip("Не переключать дверь во время анимации")]
        public bool blockDuringAnimation = true;

        private Quaternion _closedRotation;
        private Quaternion _openRotation;
        private float _t;
        private bool _initialized;

        // Центр полотна относительно pivot (pivot в правом нижнем углу, полотно уходит в локальный -X).
        public override Vector3 FocusPoint
        {
            get { return transform.TransformPoint(new Vector3(-0.5f, 1.0f, 0f)); }
        }

        public bool IsAnimating
        {
            get
            {
                EnsureInitialized();
                return !Mathf.Approximately(_t, isOpen ? 1f : 0f);
            }
        }

        public override bool IsAvailable
        {
            get { return base.IsAvailable && (!blockDuringAnimation || !IsAnimating); }
        }

        public override string Prompt
        {
            get
            {
                string action = isOpen ? "закрыть дверь" : "открыть дверь";
                if (interactKey == KeyCode.None) return action;
                return "Нажмите " + interactKey.ToString() + " чтобы " + action;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            // Локальный поворот задаётся генератором/сценой уже после Instantiate,
            // поэтому закрытую позу фиксируем лениво при первом обращении.
            _initialized = false;
        }

        private void Update()
        {
            EnsureInitialized();

            float target = isOpen ? 1f : 0f;
            if (Mathf.Approximately(_t, target)) return;

            float step = openDuration > 0.001f ? Time.deltaTime / openDuration : 1f;
            _t = Mathf.MoveTowards(_t, target, step);
            ApplyRotation();
        }

        public override bool Interact()
        {
            EnsureInitialized();

            if (blockDuringAnimation && IsAnimating) return false;

            if (OnlineSession.IsOnline)
            {
                OnlineWorldSync.RequestDoorToggle(this);
                return true;
            }

            isOpen = !isOpen;
            return true;
        }

        /// <summary>Мгновенно перевести дверь в нужное состояние (без анимации).</summary>
        public void SetOpenImmediate(bool open)
        {
            EnsureInitialized();
            isOpen = open;
            _t = open ? 1f : 0f;
            ApplyRotation();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;

            _closedRotation = transform.localRotation;
            _openRotation = _closedRotation * Quaternion.Euler(0f, openAngle, 0f);
            _t = isOpen ? 1f : 0f;
            _initialized = true;
        }

        private void ApplyRotation()
        {
            float eased = Mathf.SmoothStep(0f, 1f, _t);
            transform.localRotation = Quaternion.Slerp(_closedRotation, _openRotation, eased);
        }
    }
}
