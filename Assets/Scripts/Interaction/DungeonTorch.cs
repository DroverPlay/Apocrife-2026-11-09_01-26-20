using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Настенный факел данжа: зажигается/тушится по клавише E через общую систему
    /// взаимодействия. Управляет дочерним пламенем и Point Light, добавляет лёгкое мерцание.
    /// </summary>
    public class DungeonTorch : InteractionTarget
    {
        [Header("Факел")]
        [Tooltip("Дочерний объект пламени (включается/выключается)")]
        public GameObject flame;

        [Tooltip("Источник света факела")]
        public Light torchLight;

        [Tooltip("Текущее состояние: факел горит")]
        public bool isLit = true;

        [Tooltip("Базовая яркость источника света")]
        public float litIntensity = 2f;

        [Range(0f, 0.5f)] public float flickerAmplitude = 0.12f;
        public float flickerSpeed = 7f;

        private float _seed;

        public override Vector3 FocusPoint
        {
            get { return transform.TransformPoint(new Vector3(0f, 0.25f, 0.2f)); }
        }

        public override string Prompt
        {
            get
            {
                string action = isLit ? "потушить факел" : "зажечь факел";
                if (interactKey == KeyCode.None) return action;
                return "Нажмите " + interactKey.ToString() + " чтобы " + action;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _seed = Mathf.Abs(transform.position.x * 13.17f + transform.position.z * 7.31f + transform.position.y * 3.1f) % 100f;
            ApplyState();
        }

        private void Start()
        {
            ApplyState();
        }

        private void Update()
        {
            if (flame != null && flame.activeSelf != isLit)
                flame.SetActive(isLit);

            if (torchLight == null) return;

            if (!isLit)
            {
                if (torchLight.enabled) torchLight.enabled = false;
                return;
            }

            if (!torchLight.enabled) torchLight.enabled = true;

            if (flickerAmplitude > 0f)
            {
                float n = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed) * 2f - 1f;
                torchLight.intensity = litIntensity * (1f + n * flickerAmplitude);
            }
        }

        public override bool Interact()
        {
            if (OnlineSession.IsOnline)
            {
                OnlineWorldSync.RequestTorchToggle(this);
                return true;
            }

            isLit = !isLit;
            ApplyState();
            return true;
        }

        public void ApplyState()
        {
            if (flame != null) flame.SetActive(isLit);
            if (torchLight != null)
            {
                torchLight.enabled = isLit;
                if (isLit) torchLight.intensity = litIntensity;
            }
        }
    }
}
