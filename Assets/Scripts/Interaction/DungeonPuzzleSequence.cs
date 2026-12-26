using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>Обновляет визуальное состояние рычагов по прогрессу DungeonRunState.</summary>
    public class DungeonPuzzleSequence : MonoBehaviour
    {
        public DungeonPuzzleLever[] levers;
        public int[] order;

        private int _lastRunId = -1;
        private int _lastProgress = -1;
        private int _lastSolvedMask = -1;
        private int _lastPressedMask = -1;
        private bool _lastError = false;

        public void Configure(DungeonPuzzleLever[] newLevers, int[] newOrder)
        {
            levers = newLevers;
            order = newOrder;
            Refresh(true);
        }

        private void Start()
        {
            Refresh(true);
        }

        private void Update()
        {
            Refresh(false);
        }

        private void Refresh(bool force)
        {
            if (!Application.isPlaying) return;
            DungeonRunState state = DungeonRunState.Instance;
            if (state == null || levers == null || levers.Length == 0) return;

            int runId = state.RunId;
            int progress = state.LeverProgress;
            int mask = state.SolvedMask;
            int pressedMask = state.LeverPressedMask;
            bool error = state.LeverError;
            if (!force && runId == _lastRunId && progress == _lastProgress && mask == _lastSolvedMask &&
                pressedMask == _lastPressedMask && error == _lastError)
                return;

            _lastRunId = runId;
            _lastProgress = progress;
            _lastSolvedMask = mask;
            _lastPressedMask = pressedMask;
            _lastError = error;

            bool solved = (mask & 4) != 0;

            for (int i = 0; i < levers.Length; i++)
            {
                DungeonPuzzleLever lever = levers[i];
                if (lever == null) continue;

                // Нажатые рычаги остаются нажатыми до сброса (в том числе при ошибке порядка).
                bool pressed = solved || ((pressedMask & (1 << (lever.leverIndex - 1))) != 0);
                lever.SetPressed(pressed);
            }
        }
    }
}
