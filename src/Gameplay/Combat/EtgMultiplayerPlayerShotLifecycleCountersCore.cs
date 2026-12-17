namespace EtgMultiplayer
{
    internal sealed class PlayerShotLifecycleCountersCore
    {
        private uint nextPlayerShotId;
        private float playerShotTimer;
        private long teammateShotsEnded;

        // A visual clear keeps the wire cursor; only a namespace change restarts it.
        internal uint CurrentId { get { return nextPlayerShotId; } }
        internal uint AllocateShotId() { return ++nextPlayerShotId; }
        internal void BeginNewIdNamespace() { nextPlayerShotId = 0; }
        internal void ResumeRecoveredId(uint recoveredId) { nextPlayerShotId = recoveredId; }

        internal float SnapshotDelay { get { return playerShotTimer; } }
        internal void WakeSnapshots() { playerShotTimer = 0f; }
        internal void ArmSnapshots(float interval) { playerShotTimer = interval; }

        // This is a lifetime total, including the visuals retired during a clear.
        internal long EndedCount { get { return teammateShotsEnded; } }
        internal void RecordRetiredShot() { teammateShotsEnded++; }
        internal void RecordRetiredBatch(int count) { teammateShotsEnded += count; }
    }
}
