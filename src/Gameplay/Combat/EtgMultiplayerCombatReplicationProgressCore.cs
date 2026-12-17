using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CombatReplicationProgressCore
        {
            private uint nextHitSequence;
            private uint statsRevision;
            private float statsTimer;

            public uint HitSequence { get { return nextHitSequence; } }
            public uint StatsRevision { get { return statsRevision; } }

            public uint AllocateHit(Dictionary<uint, PendingEnemyHit> pending)
            {
                uint sequence;
                do { sequence = unchecked(++nextHitSequence); }
                while (sequence == 0 || pending.ContainsKey(sequence));
                return sequence;
            }

            public void RestorePublishedHitSequence(uint published) { nextHitSequence = published; }
            public void RecordStatsChange() { statsRevision++; }
            public void BeginHostContinuation() { statsRevision = 1; }

            public void MarkStatsBroadcastDirty()
            {
                if (statsTimer > 0.25f) statsTimer = 0.25f;
            }

            public bool TakeSnapshotIfDue(float dt, float interval)
            {
                statsTimer -= dt;
                if (statsTimer <= 0f)
                {
                    statsTimer = interval;
                    return true;
                }
                return false;
            }

            public void RecordRevival()
            {
                RecordStatsChange();
                ScheduleImmediateSnapshot();
            }

            public void ResetSessionCounters()
            {
                nextHitSequence = 0;
                statsRevision = 0;
            }

            public void ScheduleImmediateSnapshot() { statsTimer = 0f; }
        }
    }
}
