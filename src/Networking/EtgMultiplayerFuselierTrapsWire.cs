using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public static class FuselierTrapWire
    {
        public const byte Message = 0xF3;
        public const int HeaderSize = 8;
        public const int PacketSize = 28;

        public const byte KindSpawn = 1;
        public const byte KindDestroy = 2;
        public const byte KindClear = 3;
        public const byte KindSpawnPoof = 4;
        public const byte KindDestroyPoof = 5;

        public struct Record
        {
            public ushort enemy;
            public ushort ordinal;
            public byte kind;
            public uint sequence;
            public float positionX;
            public float positionY;
            public float positionZ;
        }

        public static bool ValidRecord(Record record)
        {
            if (record.kind < KindSpawn || record.kind > KindDestroyPoof || record.sequence == 0)
                return false;
            if (record.kind == KindClear)
            {
                if (record.ordinal != 0) return false;
            }
            else if (record.ordinal == 0) return false;
            return Finite(record.positionX) && Finite(record.positionY) && Finite(record.positionZ);
        }

        public static byte[] Build(byte revision, Record record)
        {
            if (!ValidRecord(record)) return null;
            byte[] data = new byte[PacketSize];
            Put(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = record.kind;
            data[6] = revision;
            Put(data, 8, record.enemy);
            Put(data, 10, record.ordinal);
            Put(data, 12, record.sequence);
            Put(data, 16, record.positionX);
            Put(data, 20, record.positionY);
            Put(data, 24, record.positionZ);
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Record record)
        {
            return TryReadSlice(new PacketSlice(data), revision, out record);
        }

        private static bool TryReadSlice(PacketSlice data, byte revision, out Record record)
        {
            record = default(Record);
            if (data.Length != PacketSize || data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[6] != revision || data[7] != 0) return false;
            Record candidate = new Record {
                kind = data[5],
                enemy = data.ReadUInt16(8),
                ordinal = data.ReadUInt16(10),
                sequence = data.ReadUInt32(12),
                positionX = data.ReadSingle(16),
                positionY = data.ReadSingle(20),
                positionZ = data.ReadSingle(24)
            };
            if (!ValidRecord(candidate)) return false;
            record = candidate;
            return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidSlice(new PacketSlice(data), revision);
        }

        internal static bool ValidSlice(PacketSlice data, byte revision)
        {
            Record record;
            return TryReadSlice(data, revision, out record);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        private static void Put(byte[] packet, int offset, uint value)
        {
            NativeWord word = new NativeWord { U32 = value };
            packet[offset] = word.B0;
            packet[offset + 1] = word.B1;
            packet[offset + 2] = word.B2;
            packet[offset + 3] = word.B3;
        }

        private static void Put(byte[] packet, int offset, float value)
        {
            NativeWord word = new NativeWord { F32 = value };
            Put(packet, offset, word.U32);
        }

        private static void Put(byte[] packet, int offset, ushort value)
        {
            NativeWord word = new NativeWord { U16 = value };
            packet[offset] = word.B0;
            packet[offset + 1] = word.B1;
        }
    }
}
