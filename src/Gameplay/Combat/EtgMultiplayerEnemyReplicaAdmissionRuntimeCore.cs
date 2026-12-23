namespace EtgMultiplayer
{
    internal sealed class EnemyReplicaAdmissionRuntimeCore
    {
        // R81：出生这一拍被创建作用域/同伴判据拒绝登记的次数。
        private long companionAdmissionSuppressed;
        private float lastStateBackpressureAt = -100f;
        private bool spawningDummy;
        private int enemyDummiesFrame = -1;

        internal void RecordSuppressedCompanion() { companionAdmissionSuppressed++; }

        internal float StateBackpressureAt { get { return lastStateBackpressureAt; } }
        internal void RecordStateBackpressure(float unscaledTime) { lastStateBackpressureAt = unscaledTime; }

        internal bool IsSpawningDummy { get { return spawningDummy; } }
        internal void BeginDummySpawn() { spawningDummy = true; }

        // Nested companion/activation scopes restore the saved flag; fresh enemy spawns clear it.
        internal void EndDummySpawn(bool wasSpawning = false) { spawningDummy = wasSpawning; }

        internal bool NeedsDummyRoomCheck(int frame) { return enemyDummiesFrame != frame; }
        internal void CacheDummyRoomFrame(int frame) { enemyDummiesFrame = frame; }
        internal void InvalidateDummyRoomFrame() { enemyDummiesFrame = -1; }
    }
}
