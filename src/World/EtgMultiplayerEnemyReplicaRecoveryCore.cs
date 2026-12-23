namespace EtgMultiplayer
{
    internal sealed class EnemyReplicaRecoveryCore
    {
        private long enemyMissingClears;
        private float enemyRecoveryTimer;
        private int evictedEnemyTombstoneCount;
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
    }
}
