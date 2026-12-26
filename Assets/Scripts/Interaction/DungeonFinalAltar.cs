using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>Финальный алтарь: открывает выбор завершения забега, когда решены все головоломки.</summary>
    public class DungeonFinalAltar : InteractionTarget
    {
        public Light altarLight;

        public override string Prompt
        {
            get
            {
                DungeonRunState state = DungeonRunState.Instance;
                if (state == null) return actionLabel;
                if (!state.FinalUnlocked)
                    return "Головоломки: " + state.SolvedCount + " из " + DungeonRunState.ObjectivesTotal;
                return "Нажмите " + interactKey.ToString() + " чтобы завершить забег";
            }
        }

        public override bool Interact()
        {
            if (DungeonRunState.Instance == null) return false;
            DungeonRunState.Instance.OpenAltar();
            return true;
        }

        private void Update()
        {
            if (altarLight != null && DungeonRunState.Instance != null)
            {
                bool unlocked = DungeonRunState.Instance.FinalUnlocked;
                if (altarLight.enabled != unlocked) altarLight.enabled = unlocked;
            }
        }
    }
}
