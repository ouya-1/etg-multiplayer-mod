using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Single-threaded, bounded assembly. Only complete frames become visible.
    // Expiry releases geometry but keeps ordering; only a world reset forgets it.
    public sealed class MineFlayerTrailReplay
    {
        public const int MaxTracked = 4096, MaxPending = 256, MaxBytes = 4 * 1024 * 1024;
        public const float PendingSeconds = 0.25f, StaleSeconds = 0.35f;

        private sealed class Pending
        {
            public MineFlayerTrailWire.Header Header;
            public MineFlayerTrailSampler.Snapshot Mesh;
            public bool[] Seen;
            public int Received, Bytes;
            public float Started;
        }

        private sealed class Entry
        {
            public ushort Owner, Template;
            public uint Latest;
            public bool Closed;
            public Pending Pending;
            public MineFlayerTrailWire.Frame Frame;
            public int Bytes;
            public float Received;
        }

        private readonly Dictionary<uint, Entry> entries = new Dictionary<uint, Entry>();
        private int bytes, pendingCount;
        private float clock;
        private float nextExpiry = float.PositiveInfinity;
        public int Count { get { return entries.Count; } }
        public bool Contains(uint id) { return entries.ContainsKey(id); }
        public int PendingCount { get { return pendingCount; } }
        // Includes both pending and published arrays, plus conservative per-frame overhead.
        public int RetainedBytes { get { return bytes; } }

        private bool Advance(float now)
        {
            if (!MineFlayerTrailWire.Finite(now) || now < clock) return false;
            clock = now;
            return true;
        }

        public void Expire(float now)
        {
            if (!Advance(now) || now < nextExpiry) return;
            nextExpiry = float.PositiveInfinity;
            foreach (Entry entry in entries.Values)
            {
                if (entry.Pending != null && now - entry.Pending.Started >= PendingSeconds) DropPending(entry);
                if (entry.Frame != null && now - entry.Received >= StaleSeconds) DropFrame(entry);
                if (entry.Pending != null) ScheduleExpiry(entry.Pending.Started + PendingSeconds);
                if (entry.Frame != null) ScheduleExpiry(entry.Received + StaleSeconds);
            }
        }

        private void ScheduleExpiry(float at)
        {
            if (at < nextExpiry) nextExpiry = at;
        }

        public bool TryGet(uint id, out MineFlayerTrailWire.Frame frame, out float received)
        {
            Entry entry;
            bool found = entries.TryGetValue(id, out entry);
            frame = found ? entry.Frame : null;
            received = found ? entry.Received : 0f;
            return frame != null;
        }

        public bool Receive(byte[] data, byte revision, float now, out MineFlayerTrailWire.Frame complete)
        {
            complete = null;
            MineFlayerTrailWire.Header header;
            if (!MineFlayerTrailWire.TryHeader(data, revision, out header) || !Advance(now)) return false;
            Expire(now);
            Entry entry;
            if (!entries.TryGetValue(header.ProjectileId, out entry))
            {
                if (entries.Count >= MaxTracked) return false;
                entry = new Entry { Owner = header.Owner, Template = header.Template };
                entries.Add(header.ProjectileId, entry);
            }
            if (entry.Closed || entry.Owner != header.Owner || entry.Template != header.Template) return false;
            if (header.Sequence != entry.Latest)
            {
                if (entry.Latest != 0 && unchecked((int)(header.Sequence - entry.Latest)) <= 0) return false;
                DropPending(entry);
                entry.Latest = header.Sequence;
                if (header.Ended)
                {
                    DropFrame(entry);
                    entry.Closed = true;
                    complete = new MineFlayerTrailWire.Frame {
                        ProjectileId = header.ProjectileId, Sequence = header.Sequence,
                        Owner = header.Owner, Template = header.Template, Ended = true
                    };
                    return true;
                }
                int charge = header.Count * MineFlayerTrailWire.VertexSize + header.Chunks + 256;
                if (pendingCount >= MaxPending || charge > MaxBytes - bytes) return false;
                // Budget is checked before decoded arrays are allocated.
                entry.Pending = new Pending {
                    Header = header, Mesh = MineFlayerTrailWire.Allocate(header),
                    Seen = new bool[header.Chunks], Bytes = charge, Started = now
                };
                bytes += charge;
                pendingCount++;
                ScheduleExpiry(now + PendingSeconds);
            }
            Pending pending = entry.Pending;
            if (pending == null) return false;
            if (!MineFlayerTrailWire.Same(pending.Header, header))
            {
                // Keep Latest consumed: a contradictory sequence cannot restart its deadline.
                DropPending(entry);
                return false;
            }
            if (pending.Seen[header.Chunk])
            {
                if (!MineFlayerTrailWire.MatchesSlice(data, header, pending.Mesh)) DropPending(entry);
                return false;
            }
            MineFlayerTrailWire.DecodeSlice(data, header, pending.Mesh);
            pending.Seen[header.Chunk] = true;
            pending.Received++;
            if (pending.Received != header.Chunks) return false;
            DropFrame(entry);
            complete = new MineFlayerTrailWire.Frame {
                ProjectileId = header.ProjectileId, Sequence = header.Sequence, Owner = header.Owner,
                Template = header.Template, Mesh = pending.Mesh
            };
            entry.Frame = complete;
            entry.Bytes = pending.Bytes;
            entry.Received = now;
            ScheduleExpiry(now + StaleSeconds);
            entry.Pending = null;
            pendingCount--;
            return true;
        }

        // Called for an authoritative projectile retirement, even before any visual packet.
        public bool Retire(uint id)
        {
            if (id == 0) return false;
            Entry entry;
            if (!entries.TryGetValue(id, out entry))
            {
                if (entries.Count >= MaxTracked) return false;
                entry = new Entry();
                entries.Add(id, entry);
            }
            DropPending(entry);
            DropFrame(entry);
            entry.Closed = true;
            return true;
        }

        private void DropPending(Entry entry)
        {
            if (entry.Pending == null) return;
            bytes -= entry.Pending.Bytes;
            pendingCount--;
            entry.Pending = null;
        }

        private void DropFrame(Entry entry)
        {
            bytes -= entry.Bytes;
            entry.Bytes = 0;
            entry.Frame = null;
        }

        public void Clear()
        {
            entries.Clear();
            bytes = 0;
            pendingCount = 0;
            clock = 0f;
            nextExpiry = float.PositiveInfinity;
        }
    }
}
