using System.Collections.Generic;

namespace EtgMultiplayer
{
    // A form record can arrive before the enemy definition creates its replica.
    // Keep the latest record for that identity until the normal bind path replays it.
    internal sealed class EnemyFormPendingCore
    {
        internal const float Lifetime = 2f;
        private const int Capacity = 512;

        private struct PendingRecord
        {
            internal EnemyFormWire.Record record;
            internal float receivedAt;
        }

        private readonly Dictionary<int, PendingRecord> pending = new Dictionary<int, PendingRecord>();
        private readonly List<int> expired = new List<int>();

        internal int Count { get { return pending.Count; } }

        internal bool Put(EnemyFormWire.Record record, float now)
        {
            PendingRecord current;
            if (pending.TryGetValue(record.id, out current))
            {
                if (!IsNewer(record.seq, current.record.seq)) return false;
            }
            else if (pending.Count >= Capacity)
            {
                return false;
            }

            pending[record.id] = new PendingRecord { record = record, receivedAt = now };
            return true;
        }

        internal bool TryTake(int id, out EnemyFormWire.Record record)
        {
            PendingRecord current;
            if (!pending.TryGetValue(id, out current))
            {
                record = default(EnemyFormWire.Record);
                return false;
            }
            pending.Remove(id);
            record = current.record;
            return true;
        }

        internal int Expire(float now)
        {
            expired.Clear();
            foreach (KeyValuePair<int, PendingRecord> entry in pending)
                if (now - entry.Value.receivedAt >= Lifetime) expired.Add(entry.Key);
            for (int i = 0; i < expired.Count; i++) pending.Remove(expired[i]);
            return expired.Count;
        }

        internal void Clear()
        {
            pending.Clear();
            expired.Clear();
        }

        private static bool IsNewer(byte next, byte previous)
        {
            int delta = next - previous;
            if (delta < 0) delta += 255;
            return delta > 0 && delta <= 127;
        }
    }
}
