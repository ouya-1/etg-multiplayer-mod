using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // 0 = corpse, 1 = native shadow, 2..101 = the native sequence's 100 crows.
    public static class GullOutroWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort UshortValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint UintValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public float FloatValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteNative(byte[] data, int offset, ushort value)
        {
            NativeBytes bits = new NativeBytes { UshortValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        private static void WriteNative(byte[] data, int offset, uint value)
        {
            NativeBytes bits = new NativeBytes { UintValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteNative(byte[] data, int offset, float value)
        {
            NativeBytes bits = new NativeBytes { FloatValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        public const byte Message = 0xB7;
        public const int HeaderSize = 16, RecordSize = 48, PerPacket = 23, MaxParts = 102;
        public const float SampleInterval = 0.05f;

        public sealed class Part
        {
            public byte Id, Flags, R, G, B, A;
            public ushort Sprite;
            public uint Collection;
            public float X, Y, Z, Angle, ScaleX, ScaleY, SpriteScaleX, SpriteScaleY, Height;
        }
        public sealed class Frame
        {
            public ushort Enemy;
            public uint Sequence;
            public Part[] Parts;
        }
        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 10000f; }

        public static byte[][] Encode(Frame frame, byte revision)
        {
            if (frame == null || frame.Sequence == 0
                || frame.Parts == null || frame.Parts.Length > MaxParts) return null;
            int chunks = Math.Max(1, (frame.Parts.Length + PerPacket - 1) / PerPacket);
            byte[][] result = new byte[chunks][];
            HashSet<byte> ids = new HashSet<byte>();
            for (int c = 0; c < chunks; c++)
            {
                int count = Math.Min(PerPacket, frame.Parts.Length - c * PerPacket);
                byte[] packet = new byte[HeaderSize + count * RecordSize];
                WriteNative(packet, 0, WireProtocol.Magic);
                packet[4] = Message; packet[5] = (byte)frame.Parts.Length;
                packet[6] = (byte)count; packet[7] = revision;
                WriteNative(packet, 8, frame.Sequence);
                WriteNative(packet, 12, frame.Enemy);
                packet[14] = (byte)c; packet[15] = (byte)chunks;
                for (int i = 0; i < count; i++)
                {
                    Part p = frame.Parts[c * PerPacket + i];
                    if (p == null || !ids.Add(p.Id)) return null;
                    int at = HeaderSize + i * RecordSize;
                    packet[at] = p.Id; packet[at + 1] = p.Flags;
                    WriteNative(packet, at + 2, p.Sprite);
                    WriteNative(packet, at + 4, p.Collection);
                    float[] values = { p.X, p.Y, p.Z, p.Angle, p.ScaleX, p.ScaleY,
                        p.SpriteScaleX, p.SpriteScaleY, p.Height };
                    for (int n = 0; n < values.Length; n++)
                        WriteNative(packet, at + 8 + n * 4, values[n]);
                    packet[at + 44] = p.R; packet[at + 45] = p.G;
                    packet[at + 46] = p.B; packet[at + 47] = p.A;
                }
                if (!Valid(packet, revision)) return null;
                result[c] = packet;
            }
            return result;
        }
        public static bool Valid(byte[] packet, byte revision)
        {
            return packet != null && ValidRange(packet, 0, packet.Length, revision);
        }
        internal static bool ValidRange(byte[] packet, int offset, int length, byte revision)
        {
            if (length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic || packet[offset + 4] != Message
                || packet[offset + 5] > MaxParts || packet[offset + 6] > PerPacket || packet[offset + 7] != revision
                || length != HeaderSize + packet[offset + 6] * RecordSize
                || BitConverter.ToUInt32(packet, offset + 8) == 0
                || packet[offset + 15] != Math.Max(1, (packet[offset + 5] + PerPacket - 1) / PerPacket)
                || packet[offset + 14] >= packet[offset + 15]
                || packet[offset + 6] != Math.Min(PerPacket, packet[offset + 5] - packet[offset + 14] * PerPacket)) return false;
            int start = offset + HeaderSize;
            for (int at = start; at < offset + length; at += RecordSize)
            {
                byte id = packet[at];
                for (int prior = start; prior < at; prior += RecordSize)
                    if (packet[prior] == id) return false;
                if (id >= MaxParts || (packet[at + 1] & ~31) != 0
                    || BitConverter.ToUInt32(packet, at + 4) == 0) return false;
                for (int n = 8; n <= 40; n += 4)
                    if (!Finite(BitConverter.ToSingle(packet, at + n))) return false;
            }
            return true;
        }
        public sealed class Assembler
        {
            private uint sequence, applied;
            private ushort enemy;
            private int total;
            private byte[][] chunks;
            public Frame Accept(byte[] packet, byte revision)
            {
                if (!Valid(packet, revision)) return null;
                uint incoming = BitConverter.ToUInt32(packet, 8);
                ushort owner = BitConverter.ToUInt16(packet, 12);
                if (chunks != null && enemy != owner) return null;
                if (!BossChildrenWire.IsNewer(incoming, applied)) return null;
                if (incoming != sequence)
                {
                    if (!BossChildrenWire.IsNewer(incoming, sequence)) return null;
                    enemy = owner; sequence = incoming; total = packet[5];
                    chunks = new byte[packet[15]][];
                }
                if (total != packet[5] || chunks.Length != packet[15] || chunks[packet[14]] != null) return null;
                chunks[packet[14]] = (byte[])packet.Clone();
                foreach (byte[] chunk in chunks) if (chunk == null) return null;
                Part[] parts = new Part[total];
                HashSet<byte> ids = new HashSet<byte>();
                int index = 0;
                foreach (byte[] chunk in chunks)
                    for (int i = 0; i < chunk[6]; i++)
                    {
                        int at = HeaderSize + i * RecordSize;
                        if (!ids.Add(chunk[at])) return null;
                        parts[index++] = new Part { Id = chunk[at], Flags = chunk[at + 1],
                            Sprite = BitConverter.ToUInt16(chunk, at + 2), Collection = BitConverter.ToUInt32(chunk, at + 4),
                            X = BitConverter.ToSingle(chunk, at + 8), Y = BitConverter.ToSingle(chunk, at + 12),
                            Z = BitConverter.ToSingle(chunk, at + 16), Angle = BitConverter.ToSingle(chunk, at + 20),
                            ScaleX = BitConverter.ToSingle(chunk, at + 24), ScaleY = BitConverter.ToSingle(chunk, at + 28),
                            SpriteScaleX = BitConverter.ToSingle(chunk, at + 32), SpriteScaleY = BitConverter.ToSingle(chunk, at + 36),
                            Height = BitConverter.ToSingle(chunk, at + 40), R = chunk[at + 44], G = chunk[at + 45],
                            B = chunk[at + 46], A = chunk[at + 47] };
                    }
                applied = incoming;
                return new Frame { Enemy = enemy, Sequence = incoming, Parts = parts };
            }
        }
    }
}
