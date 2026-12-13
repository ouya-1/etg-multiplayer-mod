using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // A complete set of world-anchored sliced sprites, inside the existing
    // authenticated session/floor envelope. Missing lines end in the same frame.
    public static class DaggerReticleWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct DaggerWireBits
        {
            [FieldOffset(0)] public uint UINT;
            [FieldOffset(0)] public ushort USHORT;
            [FieldOffset(0)] public float FLOAT;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        private static void WriteDaggerBits(byte[] data, int offset, uint value)
        {
            DaggerWireBits bits = new DaggerWireBits { UINT = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteDaggerBits(byte[] data, int offset, ushort value)
        {
            DaggerWireBits bits = new DaggerWireBits { USHORT = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        private static void WriteDaggerBits(byte[] data, int offset, float value)
        {
            DaggerWireBits bits = new DaggerWireBits { FLOAT = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        public const byte Message = 0xB1;
        public const byte Rat = 1, Knife = 2;
        public const int HeaderSize = 16, RecordSize = 52, MaxLines = 20, MaxOwners = 128;
        public const float SampleInterval = 0.05f, StaleAfter = 0.35f, EndReplayFor = 0.75f;
        public sealed class Line
        {
            public uint Id, Collection;
            public ushort Sprite;
            public byte Kind, Flags;
            public float X, Y, Z, Angle, ScaleX = 1f, ScaleY = 1f, Height, Length, Width = 5f;
            public byte R = 255, G = 255, B = 255, A = 255;
        }
        public sealed class Frame
        {
            public ushort Enemy;
            public uint Sequence;
            public Line[] Lines = new Line[0];
        }
        private static bool Finite(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit;
        }
        private static bool ValidLine(uint collection, byte kind, byte flags, float x, float y, float z,
            float angle, float scaleX, float scaleY, float height, float length, float width)
        {
            return collection != 0 && (kind == Rat || kind == Knife) && (flags & ~7) == 0
                && Finite(x, 10000f) && Finite(y, 10000f) && Finite(z, 10000f)
                && Finite(angle, 360f) && Finite(scaleX, 16f) && Finite(scaleY, 16f)
                && Finite(height, 128f) && Finite(length, 2048f) && length >= 0f
                && Finite(width, 16f) && width > 0f;
        }
        public static bool ValidFrame(Frame frame)
        {
            if (frame == null || frame.Sequence == 0 || frame.Lines == null || frame.Lines.Length > MaxLines) return false;
            HashSet<uint> ids = new HashSet<uint>();
            foreach (Line line in frame.Lines)
                if (line == null || line.Id == 0 || !ids.Add(line.Id)
                    || !ValidLine(line.Collection, line.Kind, line.Flags, line.X, line.Y, line.Z,
                        line.Angle, line.ScaleX, line.ScaleY, line.Height, line.Length, line.Width)) return false;
            return true;
        }
        public static byte[] Encode(Frame frame, byte revision)
        {
            if (!ValidFrame(frame)) return null;
            byte[] data = new byte[HeaderSize + frame.Lines.Length * RecordSize];
            WriteDaggerBits(data, 0, WireProtocol.Magic);
            data[4] = Message; data[6] = (byte)frame.Lines.Length; data[7] = revision;
            WriteDaggerBits(data, 8, frame.Sequence);
            WriteDaggerBits(data, 12, frame.Enemy);
            for (int i = 0; i < frame.Lines.Length; i++)
            {
                Line line = frame.Lines[i];
                int at = HeaderSize + i * RecordSize;
                WriteDaggerBits(data, at, line.Id);
                WriteDaggerBits(data, at + 4, line.Collection);
                WriteDaggerBits(data, at + 8, line.Sprite);
                data[at + 10] = line.Kind; data[at + 11] = line.Flags;
                float[] values = { line.X, line.Y, line.Z, line.Angle, line.ScaleX,
                    line.ScaleY, line.Height, line.Length, line.Width };
                for (int n = 0; n < values.Length; n++)
                    WriteDaggerBits(data, at + 12 + n * 4, values[n]);
                data[at + 48] = line.R; data[at + 49] = line.G; data[at + 50] = line.B; data[at + 51] = line.A;
            }
            return data;
        }
        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            frame = null;
            if (data == null || !ValidHeader(data, 0, data.Length, revision)) return false;
            Frame value = new Frame { Enemy = BitConverter.ToUInt16(data, 12),
                Sequence = BitConverter.ToUInt32(data, 8), Lines = new Line[data[6]] };
            for (int i = 0; i < value.Lines.Length; i++)
            {
                int at = HeaderSize + i * RecordSize;
                value.Lines[i] = new Line { Id = BitConverter.ToUInt32(data, at),
                    Collection = BitConverter.ToUInt32(data, at + 4), Sprite = BitConverter.ToUInt16(data, at + 8),
                    Kind = data[at + 10], Flags = data[at + 11],
                    X = BitConverter.ToSingle(data, at + 12), Y = BitConverter.ToSingle(data, at + 16),
                    Z = BitConverter.ToSingle(data, at + 20), Angle = BitConverter.ToSingle(data, at + 24),
                    ScaleX = BitConverter.ToSingle(data, at + 28), ScaleY = BitConverter.ToSingle(data, at + 32),
                    Height = BitConverter.ToSingle(data, at + 36), Length = BitConverter.ToSingle(data, at + 40),
                    Width = BitConverter.ToSingle(data, at + 44),
                    R = data[at + 48], G = data[at + 49], B = data[at + 50], A = data[at + 51] };
            }
            if (!ValidFrame(value)) return false;
            frame = value; return true;
        }
        private static bool ValidHeader(byte[] data, int offset, int length, byte revision)
        {
            if (length < HeaderSize || BitConverter.ToUInt32(data, offset) != WireProtocol.Magic
                || data[offset + 4] != Message || data[offset + 5] != 0 || data[offset + 7] != revision
                || data[offset + 14] != 0 || data[offset + 15] != 0)
                return false;
            return data[offset + 6] <= MaxLines && length == HeaderSize + data[offset + 6] * RecordSize;
        }
        public static bool Valid(byte[] data, byte revision)
        {
            return data != null && ValidRange(data, 0, data.Length, revision);
        }
        internal static bool ValidRange(byte[] data, int offset, int length, byte revision)
        {
            if (!ValidHeader(data, offset, length, revision) || BitConverter.ToUInt32(data, offset + 8) == 0) return false;
            int start = offset + HeaderSize;
            for (int at = start; at < offset + length; at += RecordSize)
            {
                uint id = BitConverter.ToUInt32(data, at);
                if (id == 0 || !ValidLine(BitConverter.ToUInt32(data, at + 4), data[at + 10], data[at + 11],
                    BitConverter.ToSingle(data, at + 12), BitConverter.ToSingle(data, at + 16), BitConverter.ToSingle(data, at + 20),
                    BitConverter.ToSingle(data, at + 24), BitConverter.ToSingle(data, at + 28), BitConverter.ToSingle(data, at + 32),
                    BitConverter.ToSingle(data, at + 36), BitConverter.ToSingle(data, at + 40), BitConverter.ToSingle(data, at + 44)))
                    return false;
                for (int earlier = start; earlier < at; earlier += RecordSize)
                    if (BitConverter.ToUInt32(data, earlier) == id) return false;
            }
            return true;
        }
        public sealed class Replay
        {
            public sealed class Entry { public Frame Frame; public float At; }
            private readonly Dictionary<ushort, Entry> frames = new Dictionary<ushort, Entry>();
            public IEnumerable<KeyValuePair<ushort, Entry>> Entries { get { return frames; } }
            public bool Accept(Frame frame, float now, bool tombstoned)
            {
                if (!ValidFrame(frame) || tombstoned || !Finite(now, float.MaxValue)) return false;
                Entry prior;
                if (frames.TryGetValue(frame.Enemy, out prior))
                {
                    if (unchecked((int)(frame.Sequence - prior.Frame.Sequence)) <= 0) return false;
                }
                else if (frames.Count >= MaxOwners) return false;
                frames[frame.Enemy] = new Entry { Frame = frame, At = now }; return true;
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
