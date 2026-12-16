using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Host-to-client periodic room-scoped phase sync (0x7F) for PathingTrapController,
    // MovingPlatform (PathMover-driven), and SpinningTrapController. Pure C#, no UnityEngine.
    public static class MovingHazardWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct WireBits
        {
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        public const byte Message = 0x7F;
        public const byte KindPathingTrap = 1;
        public const byte KindMovingPlatform = 2;
        public const byte KindSpinningTrap = 3;
        public const byte FlagPaused = 1;
        public const byte FlagDeltaNegative = 2;
        public const byte FlagPathActive = 4;
        public const byte FlagNodeDelay = 8;
        public const int HeaderSize = 12;
        public const int RecordSize = 28;
        public const int MaxRecords = 32;
        public const float SampleInterval = 0.20f;

        public struct Record
        {
            public int Id;
            public byte Kind;
            public byte Flags;
            public ushort CurrentIndex;
            public float X;
            public float Y;
            public float Value;
            public float WaitSeconds;
            public uint WaitSequence;
        }

        private static bool Finite(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit;
        }

        public static bool ValidRecord(Record record)
        {
            return record.Id > 0
                && record.Kind >= KindPathingTrap && record.Kind <= KindSpinningTrap
                && (record.Flags & ~15) == 0
                && Finite(record.X, 8192f) && Finite(record.Y, 8192f)
                && Finite(record.Value, 360000f)
                && Finite(record.WaitSeconds, 360000f) && record.WaitSeconds >= 0f
                && ((record.Flags & FlagNodeDelay) != 0 || (record.WaitSeconds == 0f && record.WaitSequence == 0u));
        }

        public static byte[] Encode(uint sequence, byte revision, IList<Record> records)
        {
            if (sequence == 0 || records == null || records.Count == 0 || records.Count > MaxRecords) return null;
            for (int i = 0; i < records.Count; i++)
                if (!ValidRecord(records[i])) return null;

            byte[] data = new byte[HeaderSize + records.Count * RecordSize];
            WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = 0;
            data[6] = (byte)records.Count;
            data[7] = revision;
            WriteUInt32(data, 8, sequence);

            for (int i = 0; i < records.Count; i++)
            {
                Record rec = records[i];
                int at = HeaderSize + i * RecordSize;
                WriteInt32(data, at, rec.Id);
                data[at + 4] = rec.Kind;
                data[at + 5] = rec.Flags;
                WriteUInt16(data, at + 6, rec.CurrentIndex);
                WriteSingle(data, at + 8, rec.X);
                WriteSingle(data, at + 12, rec.Y);
                WriteSingle(data, at + 16, rec.Value);
                WriteSingle(data, at + 20, rec.WaitSeconds);
                WriteUInt32(data, at + 24, rec.WaitSequence);
            }
            return data;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidSlice(new PacketSlice(data), revision);
        }

        internal static bool ValidSlice(PacketSlice data, byte revision)
        {
            uint seq;
            Record[] records;
            return TryReadSlice(data, revision, false, out seq, out records);
        }

        public static bool TryRead(byte[] data, byte revision, out uint sequence, out Record[] records)
        {
            return TryReadSlice(new PacketSlice(data), revision, true, out sequence, out records);
        }

        private static bool TryReadSlice(PacketSlice data, byte revision, bool decode, out uint sequence, out Record[] records)
        {
            sequence = 0;
            records = null;
            if (data.Length < HeaderSize + RecordSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != Message || data[5] != 0 || data[7] != revision) return false;
            int count = data[6];
            if (count <= 0 || count > MaxRecords) return false;
            if (data.Length != HeaderSize + count * RecordSize) return false;
            sequence = data.ReadUInt32(8);
            if (sequence == 0) return false;

            Record[] parsed = decode ? new Record[count] : null;
            for (int i = 0; i < count; i++)
            {
                int at = HeaderSize + i * RecordSize;
                Record rec = new Record {
                    Id = data.ReadInt32(at),
                    Kind = data[at + 4],
                    Flags = data[at + 5],
                    CurrentIndex = data.ReadUInt16(at + 6),
                    X = data.ReadSingle(at + 8),
                    Y = data.ReadSingle(at + 12),
                    Value = data.ReadSingle(at + 16),
                    WaitSeconds = data.ReadSingle(at + 20),
                    WaitSequence = data.ReadUInt32(at + 24),
                };
                if (!ValidRecord(rec)) return false;
                if (decode) parsed[i] = rec;
            }
            records = parsed;
            return true;
        }

        private static void WriteUInt16(byte[] data, int offset, ushort value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
        }

        private static void WriteInt32(byte[] data, int offset, int value)
        {
            WriteUInt32(data, offset, unchecked((uint)value));
        }

        private static void WriteUInt32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
            data[offset + 2] = (byte)(value >> 16);
            data[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteSingle(byte[] data, int offset, float value)
        {
            WireBits bits = new WireBits { Single = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }
    }
}
