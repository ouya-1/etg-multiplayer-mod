using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Called only after world/source authorization. Enemy death is not visual end:
    // the native wall corpse survives AIActor removal and keeps receiving snapshots.
    public sealed class DemonWallDeathReplay
    {
        public const int MaxOwners = 32;
        public const float StaleSeconds = 0.35f;
        private sealed class Entry
        {
            public uint Sequence;
            public bool Closed;
            public float Received;
            public DemonWallDeathWire.Frame Frame;
        }
        private readonly Dictionary<ushort, Entry> entries = new Dictionary<ushort, Entry>();
        private float clock;
        public int Count { get { return entries.Count; } }

        public bool Receive(byte[] data, byte revision, float now, out DemonWallDeathWire.Frame frame)
        {
            frame = null;
            if (!DemonWallDeathWire.Validate(data, revision) || !Advance(now)) return false;
            Expire(now);
            ushort enemy = DemonWallDeathWire.EnemyOf(data);
            uint sequence = DemonWallDeathWire.SequenceOf(data);
            Entry entry;
            if (entries.TryGetValue(enemy, out entry))
            {
                if (entry.Closed || (entry.Sequence != 0 && unchecked((int)(sequence - entry.Sequence)) <= 0))
                    return false;
            }
            else
            {
                if (entries.Count >= MaxOwners) return false;
                entry = new Entry();
                entries.Add(enemy, entry);
            }
            // Duplicates and capacity rejection allocate no decoded frames.
            frame = DemonWallDeathWire.ReadValidated(data);
            entry.Sequence = sequence;
            entry.Received = now;
            entry.Closed = frame.Ended;
            entry.Frame = frame.Ended ? null : frame;
            return true;
        }

        public bool TryGet(ushort enemy, out DemonWallDeathWire.Frame frame, out float received)
        {
            Entry entry;
            bool found = entries.TryGetValue(enemy, out entry);
            frame = found ? entry.Frame : null;
            received = found ? entry.Received : 0;
            return frame != null;
        }

        public void Expire(float now)
        {
            if (!Advance(now)) return;
            foreach (Entry entry in entries.Values)
                if (entry.Frame != null && now - entry.Received >= StaleSeconds) entry.Frame = null;
        }

        // Owner replacement / room or world retirement, not the actor's native death.
        public bool Retire(ushort enemy)
        {
            Entry entry;
            if (!entries.TryGetValue(enemy, out entry))
            {
                if (entries.Count >= MaxOwners) return false;
                entry = new Entry();
                entries.Add(enemy, entry);
            }
            entry.Closed = true;
            entry.Frame = null;
            return true;
        }

        public void Clear() { entries.Clear(); clock = 0; }
        private bool Advance(float now)
        {
            if (!DemonWallDeathWire.Finite(now) || now < clock) return false;
            clock = now;
            return true;
        }
    }
}
