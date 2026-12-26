using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>Печать-головоломка: зажигается по E и засчитывается в DungeonRunState.</summary>
    public class DungeonPuzzleSeal : InteractionTarget
    {
        public int sealIndex;
        public GameObject flame;
        public Light sealLight;

        public override string Prompt
        {
            get
            {
                bool solved = DungeonRunState.Instance != null && DungeonRunState.Instance.IsSealSolved(sealIndex);
                if (solved) return "Печать уже горит";
                return "Нажмите " + interactKey.ToString() + " чтобы зажечь печать";
            }
        }

        public override bool Interact()
        {
            if (DungeonRunState.Instance == null) return false;
            if (DungeonRunState.Instance.IsSealSolved(sealIndex)) return false;

            DungeonRunState.Instance.TryActivateSeal(sealIndex);
            RefreshVisual();
            return true;
        }

        private void OnEnable()
        {
            base.OnEnable();
            RefreshVisual();
        }

        private void Update()
        {
            RefreshVisual();
        }

        public void RefreshVisual()
        {
            if (!Application.isPlaying) return;
            bool lit = DungeonRunState.Instance != null && DungeonRunState.Instance.IsSealSolved(sealIndex);
            if (flame != null && flame.activeSelf != lit) flame.SetActive(lit);
            if (sealLight != null && sealLight.enabled != lit) sealLight.enabled = lit;
            if (lit && flame != null)
                flame.transform.Rotate(0f, 45f * Time.deltaTime, 0f, Space.Self);
        }
    }
}
