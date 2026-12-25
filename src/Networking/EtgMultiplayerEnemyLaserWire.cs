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

        public struct Frame
        {
            public ushort EnemyId;
            public uint Sequence;
            public byte Flags;
            public ushort SpriteId;
            public uint Collection;
            // Relative to the actor's authoritative pose, in world axes. The client
            // adds its interpolated actor position; it never aims at its own player.
            public float X, Y, Z, Angle, Length, Height;
            private float? width, scaleX, scaleY;
            private byte? red, green, blue, alpha;
            public float Width { get { return width ?? 1f; } set { width = value; } }
            public float ScaleX { get { return scaleX ?? 1f; } set { scaleX = value; } }
            public float ScaleY { get { return scaleY ?? 1f; } set { scaleY = value; } }
            public byte R { get { return red ?? 255; } set { red = value; } }
            public byte G { get { return green ?? 255; } set { green = value; } }
            public byte B { get { return blue ?? 255; } set { blue = value; } }
            public byte A { get { return alpha ?? 255; } set { alpha = value; } }
        }

        private static bool Finite(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit;
        }

        public static bool ValidFrame(Frame frame)
        {
            // Enemy id zero is valid (EntityIdAllocator starts at zero).
            return ValidFields(frame.Sequence, frame.Flags, frame.Collection, frame.X,
                frame.Y, frame.Z, frame.Angle, frame.Length, frame.Width, frame.Height, frame.ScaleX, frame.ScaleY);
        }

        private static bool ValidFields(uint sequence, byte flags, uint collection, float x, float y, float z,
            float angle, float length, float width, float height, float scaleX, float scaleY)
        {
            return sequence != 0 && (flags & ~31) == 0 && ((flags & Visible) == 0 || collection != 0)
                && Finite(x, 128f) && Finite(y, 128f) && Finite(z, 128f) && Finite(angle, 360f)
                && Finite(length, 2048f) && length >= 0f && Finite(width, 4f) && width > 0f && length * width <= 4096f
                && Finite(height, 128f) && Finite(scaleX, 16f) && Finite(scaleY, 16f);
        }

        private static bool ValidHeader(byte[] data, int offset, int length, byte revision)
        {
            return length == PacketSize && BitConverter.ToUInt32(data, offset) == WireProtocol.Magic
                && data[offset + 4] == MsgEnemyLaser && data[offset + 6] == 0 && data[offset + 7] == revision;
        }
        public static byte[] Encode(Frame frame, byte revision)
        {
            return EncodeInto(frame, revision, null);
        }

        internal static byte[] EncodeInto(Frame frame, byte revision, byte[] data)
        {
            if (!ValidFrame(frame)) return null;
            if (data == null) data = new byte[PacketSize];
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = MsgEnemyLaser; data[5] = frame.Flags; data[6] = 0; data[7] = revision;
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
            frame = default(Frame);
            if (data == null || !ValidHeader(data, 0, data.Length, revision)) return false;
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
            return data != null && ValidRange(data, 0, data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int offset, int length, byte revision)
        {
            return ValidHeader(data, offset, length, revision)
                && ValidFields(BitConverter.ToUInt32(data, offset + 8), data[offset + 5], BitConverter.ToUInt32(data, offset + 16),
                    BitConverter.ToSingle(data, offset + 20), BitConverter.ToSingle(data, offset + 24), BitConverter.ToSingle(data, offset + 28),
                    BitConverter.ToSingle(data, offset + 32), BitConverter.ToSingle(data, offset + 36), BitConverter.ToSingle(data, offset + 40),
                    BitConverter.ToSingle(data, offset + 44), BitConverter.ToSingle(data, offset + 48), BitConverter.ToSingle(data, offset + 52));
        }

        public static bool CanDraw(Frame frame, float receivedAt, float now,
            bool actorPresent, bool tombstoned, bool actorVisible)
        {
            return actorPresent && !tombstoned && actorVisible
                && (frame.Flags & Visible) != 0
                && !float.IsNaN(now) && !float.IsInfinity(now)
                && now >= receivedAt && now - receivedAt <= StaleAfter;
        }

        public sealed class Replay
        {
            public struct Entry
            {
                public Frame Frame;
                public uint Sequence { get { return Frame.Sequence; } }
                public float ReceivedAt;
            }

            private readonly Dictionary<ushort, Entry> frames = new Dictionary<ushort, Entry>();
            public Dictionary<ushort, Entry>.ValueCollection.Enumerator GetEnumerator() { return frames.Values.GetEnumerator(); }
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
                frames[frame.EnemyId] = new Entry { Frame = frame, ReceivedAt = now };
                return true;
            }

            public void Remove(ushort id) { frames.Remove(id); }
            public void Clear() { frames.Clear(); }
        }
    }
}
