using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public static class BeholsterChargeWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct BeholsterChargeWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U;
            [System.Runtime.InteropServices.FieldOffset(0)] public float F;
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort S;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;

            public void Write4(byte[] data, int at)
            {
                data[at] = b0;
                data[at + 1] = b1;
                data[at + 2] = b2;
                data[at + 3] = b3;
            }

            public void Write2(byte[] data, int at)
            {
                data[at] = b0;
                data[at + 1] = b1;
            }
        }

        public const byte Message = 0xB2;
        public const byte Up = 1, Down = 2, MeduziMuzzle = 3, CannonEyeFlash = 4, CannonEyeLoop = 5, MimicIntro = 6;
        public const int HeaderSize = 16, RecordSize = 44, MaxSprites = 16, MaxOwners = 32;
        public const float SampleInterval = 0.05f, StaleAfter = 0.35f, EndReplayFor = 0.75f;
        public sealed class Sprite
        {
            public uint Id, Collection;
            public ushort Frame;
            public byte Kind, Flags;
            public float X, Y, Z, Angle, ScaleX = 1f, ScaleY = 1f, Height;
            public byte R = 255, G = 255, B = 255, A = 255;
        }
        public sealed class Frame
        {
            public ushort Enemy;
            public uint Sequence;
            private static readonly Sprite[] Empty = new Sprite[0];
            public Sprite[] Sprites = Empty;
        }
        private static bool Finite(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit;
        }
        private static bool ValidSprite(uint collection, byte kind, byte flags, float x, float y, float z,
            float angle, float scaleX, float scaleY, float height)
        {
            return collection != 0 && (flags & ~7) == 0
                && (kind == Up || kind == Down || kind == MeduziMuzzle || kind == CannonEyeFlash
                    || kind == CannonEyeLoop || kind == MimicIntro)
                && Finite(x, 10000f) && Finite(y, 10000f) && Finite(z, 10000f)
                && Finite(angle, 360f) && Finite(scaleX, 16f) && Finite(scaleY, 16f) && Finite(height, 128f);
        }
        public static bool ValidFrame(Frame frame)
        {
            if (frame == null || frame.Sequence == 0 || frame.Sprites == null || frame.Sprites.Length > MaxSprites) return false;
            for (int i = 0; i < frame.Sprites.Length; i++)
            {
                Sprite sprite = frame.Sprites[i];
                if (sprite == null || sprite.Id == 0
                    || !ValidSprite(sprite.Collection, sprite.Kind, sprite.Flags, sprite.X, sprite.Y, sprite.Z,
                        sprite.Angle, sprite.ScaleX, sprite.ScaleY, sprite.Height)) return false;
                for (int j = 0; j < i; j++)
                    if (frame.Sprites[j].Id == sprite.Id) return false;
            }
            return true;
        }
        public static byte[] Encode(Frame frame, byte revision)
        {
            return Encode(frame, revision, null);
        }
        // Public callers own their bytes. A synchronous sender can instead
        // supply its exact-size buffers for the current send depth.
        internal static byte[] Encode(Frame frame, byte revision, byte[][] buffers)
        {
            if (!ValidFrame(frame)) return null;
            int count = frame.Sprites.Length;
            byte[] data = buffers == null ? null : buffers[count];
            if (data == null)
            {
                data = new byte[HeaderSize + count * RecordSize];
                if (buffers != null) buffers[count] = data;
            }
            data[5] = data[14] = data[15] = 0;
            new BeholsterChargeWireBits { U = WireProtocol.Magic }.Write4(data, 0);
            data[4] = Message; data[6] = (byte)frame.Sprites.Length; data[7] = revision;
            new BeholsterChargeWireBits { U = frame.Sequence }.Write4(data, 8);
            new BeholsterChargeWireBits { S = frame.Enemy }.Write2(data, 12);
            for (int i = 0; i < frame.Sprites.Length; i++)
            {
                Sprite sprite = frame.Sprites[i];
                int at = HeaderSize + i * RecordSize;
                new BeholsterChargeWireBits { U = sprite.Id }.Write4(data, at);
                new BeholsterChargeWireBits { U = sprite.Collection }.Write4(data, at + 4);
                new BeholsterChargeWireBits { S = sprite.Frame }.Write2(data, at + 8);
                data[at + 10] = sprite.Kind; data[at + 11] = sprite.Flags;
                new BeholsterChargeWireBits { F = sprite.X }.Write4(data, at + 12);
                new BeholsterChargeWireBits { F = sprite.Y }.Write4(data, at + 16);
                new BeholsterChargeWireBits { F = sprite.Z }.Write4(data, at + 20);
                new BeholsterChargeWireBits { F = sprite.Angle }.Write4(data, at + 24);
                new BeholsterChargeWireBits { F = sprite.ScaleX }.Write4(data, at + 28);
                new BeholsterChargeWireBits { F = sprite.ScaleY }.Write4(data, at + 32);
                new BeholsterChargeWireBits { F = sprite.Height }.Write4(data, at + 36);
                data[at + 40] = sprite.R; data[at + 41] = sprite.G; data[at + 42] = sprite.B; data[at + 43] = sprite.A;
            }
            return data;
        }
        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            frame = null;
            if (!Valid(data, revision)) return false;
            frame = ReadValidated(data, null);
            return true;
        }
        private static Frame ReadValidated(byte[] data, Frame value)
        {
            if (value == null)
            {
                value = new Frame();
                if (data[6] != 0) value.Sprites = new Sprite[data[6]];
                for (int i = 0; i < value.Sprites.Length; i++) value.Sprites[i] = new Sprite();
            }
            value.Enemy = BitConverter.ToUInt16(data, 12);
            value.Sequence = BitConverter.ToUInt32(data, 8);
            for (int i = 0; i < value.Sprites.Length; i++)
            {
                int at = HeaderSize + i * RecordSize;
                Sprite sprite = value.Sprites[i];
                sprite.Id = BitConverter.ToUInt32(data, at);
                sprite.Collection = BitConverter.ToUInt32(data, at + 4);
                sprite.Frame = BitConverter.ToUInt16(data, at + 8);
                sprite.Kind = data[at + 10]; sprite.Flags = data[at + 11];
                sprite.X = BitConverter.ToSingle(data, at + 12); sprite.Y = BitConverter.ToSingle(data, at + 16);
                sprite.Z = BitConverter.ToSingle(data, at + 20); sprite.Angle = BitConverter.ToSingle(data, at + 24);
                sprite.ScaleX = BitConverter.ToSingle(data, at + 28); sprite.ScaleY = BitConverter.ToSingle(data, at + 32);
                sprite.Height = BitConverter.ToSingle(data, at + 36);
                sprite.R = data[at + 40]; sprite.G = data[at + 41]; sprite.B = data[at + 42]; sprite.A = data[at + 43];
            }
            return value;
        }
        private static bool ValidHeader(byte[] data, int offset, int length, byte revision, byte message)
        {
            if (length < HeaderSize || BitConverter.ToUInt32(data, offset) != WireProtocol.Magic
                || data[offset + 4] != message || data[offset + 5] != 0 || data[offset + 7] != revision
                || data[offset + 14] != 0 || data[offset + 15] != 0)
                return false;
            return data[offset + 6] <= MaxSprites && length == HeaderSize + data[offset + 6] * RecordSize;
        }
        public static bool Valid(byte[] data, byte revision)
        {
            return data != null && ValidRange(data, 0, data.Length, revision, Message);
        }
        internal static bool ValidRange(byte[] data, int offset, int length, byte revision, byte message, bool eyesOnly = false)
        {
            if (!ValidHeader(data, offset, length, revision, message) || BitConverter.ToUInt32(data, offset + 8) == 0
                || (eyesOnly && data[offset + 6] > 8)) return false;
            int start = offset + HeaderSize;
            for (int at = start; at < offset + length; at += RecordSize)
            {
                uint id = BitConverter.ToUInt32(data, at);
                if (id == 0 || (eyesOnly && data[at + 10] != Up)
                    || !ValidSprite(BitConverter.ToUInt32(data, at + 4), data[at + 10], data[at + 11],
                    BitConverter.ToSingle(data, at + 12), BitConverter.ToSingle(data, at + 16), BitConverter.ToSingle(data, at + 20),
                    BitConverter.ToSingle(data, at + 24), BitConverter.ToSingle(data, at + 28), BitConverter.ToSingle(data, at + 32),
                    BitConverter.ToSingle(data, at + 36))) return false;
                for (int earlier = start; earlier < at; earlier += RecordSize)
                    if (BitConverter.ToUInt32(data, earlier) == id) return false;
            }
            return true;
        }
        public sealed class Replay
        {
            public sealed class Entry
            {
                public Frame Frame;
                public float At;
                internal Frame[] decoded;
            }
            private readonly Dictionary<ushort, Entry> frames = new Dictionary<ushort, Entry>();
            public IEnumerable<KeyValuePair<ushort, Entry>> Entries { get { return frames; } }
            internal Dictionary<ushort, Entry>.ValueCollection Values { get { return frames.Values; } }

            private Entry Admit(ushort enemy, uint sequence, float now)
            {
                if (!Finite(now, float.MaxValue)) return null;
                Entry prior;
                if (frames.TryGetValue(enemy, out prior))
                    return unchecked((int)(sequence - prior.Frame.Sequence)) > 0 ? prior : null;
                if (frames.Count >= MaxOwners) return null;
                frames.Add(enemy, prior = new Entry());
                return prior;
            }
            public bool Accept(Frame frame, float now, bool tombstoned)
            {
                if (tombstoned || !ValidFrame(frame)) return false;
                Entry entry = Admit(frame.Enemy, frame.Sequence, now);
                if (entry == null) return false;
                entry.Frame = frame;
                entry.At = now;
                return true;
            }

            // The receiver has checked Valid and the tombstone. Do not write into
            // a live frame until its sequence wins. Never reuse public caller storage.
            internal void AcceptValidated(byte[] data, float now)
            {
                Entry entry = Admit(BitConverter.ToUInt16(data, 12), BitConverter.ToUInt32(data, 8), now);
                if (entry == null) return;
                if (entry.decoded == null) entry.decoded = new Frame[MaxSprites + 1];
                int count = data[6];
                entry.Frame = entry.decoded[count] = ReadValidated(data, entry.decoded[count]);
                entry.At = now;
            }
            public void Remove(ushort enemy) { frames.Remove(enemy); }
            public void Clear() { frames.Clear(); }
        }
        public static bool Fresh(float at, float now)
        {
            return Finite(at, float.MaxValue) && Finite(now, float.MaxValue)
                && now >= at && now - at <= StaleAfter;
        }
    }
}
