using System.Collections.Generic;

namespace EtgMultiplayer
{
    // A form record can arrive before the enemy definition creates its replica.
    // Keep the latest record for that identity until the normal bind path replays it.
    internal sealed class EnemyFormPendingCore
    {
        private const float Lifetime = 2f;
        private const int Capacity = 512;

        private struct PendingRecord
        {
            internal EnemyFormWire.Record record;
            internal float receivedAt;
        }

        private readonly Dictionary<int, PendingRecord> pending = new Dictionary<int, PendingRecord>();
        private readonly List<int> expired = new List<int>();

        internal bool Put(EnemyFormWire.Record record, float now)
        {
            PendingRecord current;
            if (pending.TryGetValue(record.id, out current))
            {
                // The host refreshes unchanged forms with the same sequence number.
                if (!EnemyFormReplication.AcceptSequence(record.seq, current.record.seq)) return false;
            }
            else if (pending.Count >= Capacity)
            {
                Expire(now);
                if (pending.Count >= Capacity) return false;
            }

            pending[record.id] = new PendingRecord { record = record, receivedAt = now };
            return true;
        }

        internal bool TryTake(int id, float now, out EnemyFormWire.Record record)
        {
            record = default(EnemyFormWire.Record);
            PendingRecord current;
            if (!pending.TryGetValue(id, out current)) return false;
            pending.Remove(id);
            // A transmogrify packet can create the replica before this frame's expiry sweep.
            if (now - current.receivedAt >= Lifetime) return false;
            record = current.record;
            return true;
        }

        internal void Remove(int id)
        {
            pending.Remove(id);
        }

        internal void Expire(float now)
        {
            expired.Clear();
            foreach (KeyValuePair<int, PendingRecord> entry in pending)
                if (now - entry.Value.receivedAt >= Lifetime) expired.Add(entry.Key);
            for (int i = 0; i < expired.Count; i++) pending.Remove(expired[i]);
        }

        internal void Clear()
        {
            pending.Clear();
            expired.Clear();
        }
    }
}
