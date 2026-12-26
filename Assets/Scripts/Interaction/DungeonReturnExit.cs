using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>Выход из данжа через решётку в стартовой комнате: возврат в точку входа игрока.</summary>
    public class DungeonReturnExit : InteractionTarget
    {
        public override string Prompt
        {
            get
            {
                if (interactKey == KeyCode.None) return "вернуться в обычный мир";
                return "Нажмите " + interactKey.ToString() + " чтобы вернуться в обычный мир";
            }
        }

        public override bool Interact()
        {
            if (DungeonRunState.Instance == null) return false;
            return DungeonRunState.Instance.ReturnToWorldLocal();
        }
    }
}
