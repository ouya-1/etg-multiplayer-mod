namespace EtgMultiplayer
{
    internal sealed class EnemyReplicaRecoveryCore
    {
        private long enemyMissingClears;
        private float enemyRecoveryTimer;
        private int evictedEnemyTombstoneCount;
        private object replicaTargetDungeon;
        private int replicaTargetFrame = -1;
        private long worldPacketsDroppedNoSession;

        internal long MissingClears { get { return enemyMissingClears; } }
        internal long NoSessionDrops { get { return worldPacketsDroppedNoSession; } }
        internal int EvictedTombstones { get { return evictedEnemyTombstoneCount; } }

        internal void RecordMissingClear() { enemyMissingClears++; }
        internal void RecordNoSessionDrop() { worldPacketsDroppedNoSession++; }
        internal void RecordTombstoneEviction() { evictedEnemyTombstoneCount++; }
        internal void ResetFloorEvictions() { evictedEnemyTombstoneCount = 0; }

        internal void AdvanceRecovery(float dt) { enemyRecoveryTimer -= dt; }
        internal bool RecoveryPending { get { return enemyRecoveryTimer > 0f; } }
        internal void ReloadRecovery() { enemyRecoveryTimer = 0.25f; }
        internal void ResetRecovery() { enemyRecoveryTimer = 0f; }

        internal bool IsTargetFrame(int frame) { return replicaTargetFrame == frame; }
        internal bool IsTargetDungeon(object dungeon) { return ReferenceEquals(replicaTargetDungeon, dungeon); }
        internal void InvalidateTargetFrame() { replicaTargetFrame = -1; }

        internal void ClearTargetCache()
        {
            InvalidateTargetFrame();
            replicaTargetDungeon = null;
        }

        internal void PublishTargetCache(object dungeon, int frame)
        {
            replicaTargetDungeon = dungeon;
            replicaTargetFrame = frame;
        }
    }
}
