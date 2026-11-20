using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Host-authored gun sights, not projectiles. The enclosing world envelope owns
    // session/floor/source validation; every record also has an entity-local watermark.
    public static class EnemyLaserWire
    {
        public const byte MsgEnemyLaser = 0xB0;
        public const int PacketSize = 60;
        public const byte Visible = 1;
        public const byte Green = 2;
        public const byte FlipX = 4;
        public const byte FlipY = 8;
        public const byte Perpendicular = 16;
        public const float SampleInterval = 0.05f;
        public const float StaleAfter = 0.35f;
        public const float EndReplayFor = 0.75f;
        public const int MaxTracked = 512;

        public sealed class Frame
        {
            public ushort EnemyId;
            public uint Sequence;
            public byte Flags;
            public ushort SpriteId;
            public uint Collection;
            // Relative to the actor's authoritative pose, in world axes. The client
            // adds its interpolated actor position; it never aims at its own player.
            public float X, Y, Z, Angle, Length, Width = 1f, Height;
            public float ScaleX = 1f, ScaleY = 1f;
            public byte R = 255, G = 255, B = 255, A = 255;
        }

        private static bool Finite(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit;
        }

        public static bool ValidFrame(Frame frame)
        {
            // Enemy id zero is valid (EntityIdAllocator starts at zero).
            return frame != null && frame.Sequence != 0 && (frame.Flags & ~31) == 0
                && ((frame.Flags & Visible) == 0 || frame.Collection != 0)
                && Finite(frame.X, 128f) && Finite(frame.Y, 128f) && Finite(frame.Z, 128f)
                && Finite(frame.Angle, 360f)
                && Finite(frame.Length, 2048f) && frame.Length >= 0f
                && Finite(frame.Width, 4f) && frame.Width > 0f && frame.Length * frame.Width <= 4096f
                && Finite(frame.Height, 128f)
                && Finite(frame.ScaleX, 16f) && Finite(frame.ScaleY, 16f);
        }

        public static byte[] Encode(Frame frame, byte revision)
        {
            if (!ValidFrame(frame)) return null;
            byte[] data = new byte[PacketSize];
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = MsgEnemyLaser; data[5] = frame.Flags; data[7] = revision;
            ProjectileWire.WriteUInt32(data, 8, frame.Sequence);
            ProjectileWire.WriteUInt16(data, 12, frame.EnemyId);
            ProjectileWire.WriteUInt16(data, 14, frame.SpriteId);
            ProjectileWire.WriteUInt32(data, 16, frame.Collection);
            ProjectileWire.WriteSingle(data, 20, frame.X);
            ProjectileWire.WriteSingle(data, 24, frame.Y);
            ProjectileWire.WriteSingle(data, 28, frame.Z);
            ProjectileWire.WriteSingle(data, 32, frame.Angle);
            ProjectileWire.WriteSingle(data, 36, frame.Length);
            ProjectileWire.WriteSingle(data, 40, frame.Width);
            ProjectileWire.WriteSingle(data, 44, frame.Height);
            ProjectileWire.WriteSingle(data, 48, frame.ScaleX);
            ProjectileWire.WriteSingle(data, 52, frame.ScaleY);
            data[56] = frame.R; data[57] = frame.G; data[58] = frame.B; data[59] = frame.A;
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            frame = null;
            if (data == null || data.Length != PacketSize
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[4] != MsgEnemyLaser || data[6] != 0 || data[7] != revision) return false;
            Frame value = new Frame {
                Flags = data[5], Sequence = BitConverter.ToUInt32(data, 8),
                EnemyId = BitConverter.ToUInt16(data, 12), SpriteId = BitConverter.ToUInt16(data, 14),
                Collection = BitConverter.ToUInt32(data, 16),
                X = BitConverter.ToSingle(data, 20), Y = BitConverter.ToSingle(data, 24),
                Z = BitConverter.ToSingle(data, 28), Angle = BitConverter.ToSingle(data, 32),
                Length = BitConverter.ToSingle(data, 36), Width = BitConverter.ToSingle(data, 40),
                Height = BitConverter.ToSingle(data, 44), ScaleX = BitConverter.ToSingle(data, 48),
                ScaleY = BitConverter.ToSingle(data, 52), R = data[56], G = data[57], B = data[58], A = data[59]
            };
            if (!ValidFrame(value)) return false;
            frame = value;
            return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            Frame ignored;
            return TryRead(data, revision, out ignored);
        }

        public static bool CanDraw(Frame frame, float receivedAt, float now,
            bool actorPresent, bool tombstoned, bool actorVisible)
        {
            return frame != null && actorPresent && !tombstoned && actorVisible
                && (frame.Flags & Visible) != 0
                && !float.IsNaN(now) && !float.IsInfinity(now)
                && now >= receivedAt && now - receivedAt <= StaleAfter;
        }

        public sealed class Replay
        {
            public sealed class Entry
            {
                public Frame Frame;
                public uint Sequence;
                public float ReceivedAt;
            }

            private readonly Dictionary<ushort, Entry> frames = new Dictionary<ushort, Entry>();
            public IEnumerable<KeyValuePair<ushort, Entry>> Entries { get { return frames; } }
            public int Count { get { return frames.Count; } }

            public bool Accept(Frame frame, float now, bool tombstoned)
            {
                if (!ValidFrame(frame) || tombstoned || float.IsNaN(now) || float.IsInfinity(now)) return false;
                Entry previous;
                if (frames.TryGetValue(frame.EnemyId, out previous))
                {
                    // Duplicate/reordered packets must not refresh the lease or revive
                    // a ended sight. The watermark survives a purely visual timeout.
                    if (unchecked((int)(frame.Sequence - previous.Sequence)) <= 0) return false;
                }
                else if (frames.Count >= MaxTracked) return false;
                frames[frame.EnemyId] = new Entry { Frame = frame, Sequence = frame.Sequence, ReceivedAt = now };
                return true;
            }

            public void Remove(ushort id) { frames.Remove(id); }
            public void Clear() { frames.Clear(); }
        }
    }
}
