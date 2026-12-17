using System;

namespace EtgMultiplayer
{
    internal sealed class ChallengeSnapshotClockCore
    {
        private uint challengeOwnerSequence;
        private uint challengeSnapshotSequence;
        private uint receivedChallengeSnapshot;
        private float challengeSnapshotTimer;

        internal uint NextOwnerEvent() { return ++challengeOwnerSequence; }
        internal uint NextSnapshot() { return ++challengeSnapshotSequence; }
        internal bool IsStaleSnapshot(uint sequence) { return sequence <= receivedChallengeSnapshot; }
        internal void AcceptSnapshot(uint sequence) { receivedChallengeSnapshot = sequence; }

        internal void RequestSnapshot() { challengeSnapshotTimer = 0f; }

        internal bool TickSnapshot(float dt, bool active)
        {
            if (active) challengeSnapshotTimer = Math.Min(challengeSnapshotTimer, 0.25f);
            challengeSnapshotTimer -= dt;
            if (challengeSnapshotTimer <= 0f)
            {
                challengeSnapshotTimer = active ? 0.25f : 2f;
                return true;
            }
            return false;
        }

        internal void ClearOwnerEvents() { challengeOwnerSequence = 0; }
        internal void ClearNetworkSnapshots() { challengeSnapshotSequence = receivedChallengeSnapshot = 0; }
    }
}
