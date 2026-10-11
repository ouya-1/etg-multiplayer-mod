using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace EtgMultiplayer
{
    // Single-threaded. Published frames own their arrays and survive other owners'
    // decodes. Fixed deadlines and ordering survive visibility expiry until Clear.
    public sealed class CannonbalrogSmokeReplay
    {
        public const int MaxTracked = 32, MaxPending = 8, MaxBytes = 8 * 1024 * 1024;
        public const int MaxFrameBytes = 11000 * CannonbalrogSmokeCodec.ParticleSize + 512;
        public const int DecoderBytes = CannonbalrogSmokeCodec.MaxBodySize + 2 * MaxFrameBytes;
        public const float PendingSeconds = 0.25f, StaleSeconds = 0.35f;

        private sealed class Pending
        {
            public CannonbalrogSmokeWire.Header Header;
            public byte[] Bytes, Digest;
            public bool[] Seen;
            public int Received, Charge;
            public float Started;
        }
        private sealed class Entry
        {
            public uint Latest;
            public bool Closed;
            public Pending Pending;
            public CannonbalrogSmokeCodec.Frame Frame;
            public int Charge;
            public float Received;
        }
        private readonly CannonbalrogSmokeCodec codec = new CannonbalrogSmokeCodec();
        private readonly Dictionary<ushort, Entry> entries = new Dictionary<ushort, Entry>();
        private int bytes = DecoderBytes, pendingCount;
        private float clock, nextExpiry = float.PositiveInfinity;
        public int Count { get { return entries.Count; } }
        public int PendingCount { get { return pendingCount; } }
        public int RetainedBytes { get { return bytes; } }

        private bool Advance(float now)
        {
            if (!CannonbalrogSmokeWire.Finite(now) || now < clock) return false;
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
                if (entry.Pending != null) Schedule(entry.Pending.Started + PendingSeconds);
                if (entry.Frame != null) Schedule(entry.Received + StaleSeconds);
            }
        }
        private void Schedule(float at) { if (at < nextExpiry) nextExpiry = at; }

        public bool TryGet(ushort id, out CannonbalrogSmokeCodec.Frame frame, out float received)
        {
            Entry entry;
            bool found = entries.TryGetValue(id, out entry);
            frame = found ? entry.Frame : null;
            received = found ? entry.Received : 0f;
            return frame != null;
        }

        public bool Receive(byte[] data, byte revision, float now, out CannonbalrogSmokeCodec.Frame complete)
        {
            complete = null;
            CannonbalrogSmokeWire.Header header;
            if (!CannonbalrogSmokeWire.TryHeader(data, revision, out header) || !Advance(now)) return false;
            Expire(now);
            Entry entry;
            if (!entries.TryGetValue(header.EnemyId, out entry))
            {
                if (entries.Count >= MaxTracked) return false;
                entry = new Entry();
                entries.Add(header.EnemyId, entry);
            }
            if (entry.Closed) return false;
            if (header.Sequence != entry.Latest)
            {
                if (entry.Latest != 0 && unchecked((int)(header.Sequence - entry.Latest)) <= 0) return false;
                DropPending(entry);
                entry.Latest = header.Sequence;
                if (header.Ended)
                {
                    var body = new byte[header.Length];
                    Buffer.BlockCopy(data, CannonbalrogSmokeWire.HeaderSize, body, 0, body.Length);
                    CannonbalrogSmokeCodec.Frame ended;
                    if (!Decode(body, data, 24, header, out ended)) return false;
                    DropFrame(entry);
                    entry.Closed = true;
                    complete = new CannonbalrogSmokeCodec.Frame {
                        EnemyId = header.EnemyId, Sequence = header.Sequence, Ended = true
                    };
                    return true;
                }
                int charge = header.Length + header.Chunks + 256;
                if (pendingCount >= MaxPending || charge > MaxBytes - bytes) return false;
                entry.Pending = new Pending {
                    Header = header, Bytes = new byte[header.Length], Digest = new byte[32],
                    Seen = new bool[header.Chunks], Charge = charge, Started = now
                };
                Buffer.BlockCopy(data, 24, entry.Pending.Digest, 0, 32);
                bytes += charge;
                pendingCount++;
                Schedule(now + PendingSeconds);
            }
            Pending pending = entry.Pending;
            if (pending == null || !CannonbalrogSmokeWire.Same(pending.Header, header)
                || !CannonbalrogSmokeWire.DigestEquals(pending.Digest, data, 24)
                || pending.Seen[header.Chunk]) return false;
            Buffer.BlockCopy(data, CannonbalrogSmokeWire.HeaderSize, pending.Bytes,
                header.Chunk * CannonbalrogSmokeWire.ChunkBytes, data.Length - CannonbalrogSmokeWire.HeaderSize);
            pending.Seen[header.Chunk] = true;
            if (++pending.Received != header.Chunks) return false;

            // Reserve room for the worst decoded frame before decompressing or
            // allocating published arrays. The old visible frame stays intact on failure.
            if (MaxFrameBytes > MaxBytes - bytes) { DropPending(entry); return false; }
            CannonbalrogSmokeCodec.Frame decoded;
            if (!Decode(pending.Bytes, pending.Digest, 0, header, out decoded))
            { DropPending(entry); return false; }
            int frameCharge;
            complete = Copy(decoded, out frameCharge);
            DropPending(entry);
            DropFrame(entry);
            entry.Frame = complete;
            entry.Charge = frameCharge;
            entry.Received = now;
            bytes += frameCharge;
            Schedule(now + StaleSeconds);
            return true;
        }

        private bool Decode(byte[] body, byte[] expected, int offset, CannonbalrogSmokeWire.Header header,
            out CannonbalrogSmokeCodec.Frame decoded)
        {
            decoded = null;
            byte[] digest;
            using (SHA256 sha = SHA256.Create()) digest = sha.ComputeHash(body);
            return CannonbalrogSmokeWire.DigestEquals(digest, expected, offset)
                && codec.TryDecode(body, out decoded)
                && decoded.EnemyId == header.EnemyId && decoded.Sequence == header.Sequence && decoded.Ended == header.Ended;
        }

        private static CannonbalrogSmokeCodec.Frame Copy(CannonbalrogSmokeCodec.Frame source, out int charge)
        {
            var frame = new CannonbalrogSmokeCodec.Frame {
                EnemyId = source.EnemyId, Sequence = source.Sequence,
                Systems = new CannonbalrogSmokeSampler.SystemSnapshot[3]
            };
            charge = 512;
            for (int kind = 0; kind < 3; kind++)
            {
                var value = source.Systems[kind];
                var copy = new CannonbalrogSmokeSampler.SystemSnapshot(value.Count) {
                    Visible = value.Visible, Count = value.Count, Position = value.Position,
                    Euler = value.Euler, Scale = value.Scale
                };
                Array.Copy(value.Particles, copy.Particles, value.Count);
                frame.Systems[kind] = copy;
                charge += value.Count * CannonbalrogSmokeCodec.ParticleSize;
            }
            return frame;
        }

        public bool Retire(ushort id)
        {
            Entry entry;
            if (!entries.TryGetValue(id, out entry))
            {
                if (entries.Count >= MaxTracked) return false;
                entry = new Entry();
                entries.Add(id, entry);
            }
            DropPending(entry); DropFrame(entry);
            entry.Closed = true;
            return true;
        }
        private void DropPending(Entry entry)
        {
            if (entry.Pending == null) return;
            bytes -= entry.Pending.Charge; pendingCount--; entry.Pending = null;
        }
        private void DropFrame(Entry entry)
        { bytes -= entry.Charge; entry.Charge = 0; entry.Frame = null; }
        public void Clear()
        {
            entries.Clear(); bytes = DecoderBytes; pendingCount = 0;
            clock = 0f; nextExpiry = float.PositiveInfinity;
        }
    }
}
