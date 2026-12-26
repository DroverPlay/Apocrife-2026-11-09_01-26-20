using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>Рычаг комнаты-головоломки. Номер рычага 1..3 задаёт генератор.</summary>
    public class DungeonPuzzleLever : InteractionTarget
    {
        public int leverIndex = 1;
        public Transform handle;
        public float restAngle = -25f;
        public float pressedAngle = 25f;

        public override string Prompt
        {
            get
            {
                DungeonRunState state = DungeonRunState.Instance;
                if (state == null) return "";
                if ((state.SolvedMask & 4) != 0) return "Рычаги уже активированы";
                if (state.LeverError) return "Подождите, рычаги сбрасываются...";
                if (state.IsLeverPressed(leverIndex)) return "Рычаг уже нажат";
                return "Нажмите " + interactKey.ToString() + " чтобы нажать рычаг " + leverIndex;
            }
        }

        public override bool Interact()
        {
            DungeonRunState state = DungeonRunState.Instance;
            if (state == null) return false;
            if ((state.SolvedMask & 4) != 0) return false;
            if (state.LeverError) return false;
            if (state.IsLeverPressed(leverIndex)) return false;
            return state.PressLever(leverIndex);
        }

        public void SetPressed(bool pressed)
        {
            if (handle != null)
                handle.localRotation = Quaternion.Euler(pressed ? pressedAngle : restAngle, 0f, 0f);
        }
    }
}
