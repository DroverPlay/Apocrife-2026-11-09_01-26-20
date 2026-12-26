using TMPro;
using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>Текстовая подсказка порядка рычагов в комнате-головоломке.</summary>
    public class DungeonPuzzleClue : MonoBehaviour
    {
        public TextMeshPro text;

        public void SetOrder(int[] order)
        {
            if (text == null || order == null || order.Length < 3) return;
            text.text = "ПОРЯДОК: " + order[0] + " · " + order[1] + " · " + order[2];
        }
    }
}
