namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerRatMazeBaselineCore
    {
        private RatMazeFrame? ratMazeFrame;
        private uint ratMazeAppliedSequence;
        private float ratMazeInputTimer;

        internal RatMazeFrame? StoredFrame { get { return ratMazeFrame; } }
        internal uint AppliedSequence { get { return ratMazeAppliedSequence; } }

        internal void StoreFrame(RatMazeFrame frame)
        {
            ratMazeFrame = frame;
        }

        internal void MarkApplied(uint sequence)
        {
            ratMazeAppliedSequence = sequence;
        }

        internal bool TickInput(float dt)
        {
            ratMazeInputTimer -= dt;
            if (ratMazeInputTimer > 0f) return false;
            ratMazeInputTimer = 0.1f;
            return true;
        }

        internal void ResetRecovery()
        {
            ratMazeAppliedSequence = 0;
            ratMazeFrame = null;
        }

        internal void Clear()
        {
            ResetRecovery();
            ratMazeInputTimer = 0f;
        }
    }
}
