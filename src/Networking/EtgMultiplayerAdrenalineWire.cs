using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal struct AdrenalineAttempt
    {
        public int RoomKey;
        public uint Generation;
        public uint Sequence;
    }

    internal struct AdrenalineSnapshot
    {
        public uint Sequence;
        public int RoomCount;
        public float Multiplier;
    }

    internal static class AdrenalineWire
    {
        public const byte Message = 0xED;
        public const byte AttemptKind = 0;
        public const byte SnapshotKind = 1;
        public const int Size = 20;

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] internal uint Unsigned;
            [FieldOffset(0)] internal int Signed;
            [FieldOffset(0)] internal float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void CopyTo(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        public static byte[] BuildAttempt(byte revision, byte slot, AdrenalineAttempt attempt)
        {
            byte[] packet = new byte[Size];
            new NativeWord { Unsigned = WireProtocol.Magic }.CopyTo(packet, 0);
            packet[4] = Message;
            packet[5] = slot;
            packet[6] = AttemptKind;
            packet[7] = revision;
            new NativeWord { Signed = attempt.RoomKey }.CopyTo(packet, 8);
            new NativeWord { Unsigned = attempt.Generation }.CopyTo(packet, 12);
            new NativeWord { Unsigned = attempt.Sequence }.CopyTo(packet, 16);
            return packet;
        }

        public static byte[] BuildSnapshot(byte revision, AdrenalineSnapshot snapshot)
        {
            byte[] packet = new byte[Size];
            new NativeWord { Unsigned = WireProtocol.Magic }.CopyTo(packet, 0);
            packet[4] = Message;
            packet[6] = SnapshotKind;
            packet[7] = revision;
            new NativeWord { Unsigned = snapshot.Sequence }.CopyTo(packet, 8);
            new NativeWord { Signed = snapshot.RoomCount }.CopyTo(packet, 12);
            new NativeWord { Single = snapshot.Multiplier }.CopyTo(packet, 16);
            return packet;
        }

        public static bool Valid(byte[] packet, byte revision)
        {
            return ValidSlice(new PacketSlice(packet), revision);
        }

        internal static bool ValidSlice(PacketSlice packet, byte revision)
        {
            if (packet.Length != Size || packet.ReadUInt32(0) != WireProtocol.Magic
                || packet[4] != Message || packet[7] != revision) return false;
            if (packet[6] == AttemptKind)
                return packet[5] >= 1 && packet[5] <= 3
                    && packet.ReadUInt32(12) != 0
                    && packet.ReadUInt32(16) != 0;
            if (packet[6] != SnapshotKind || packet[5] != 0
                || packet.ReadUInt32(8) == 0) return false;
            int rooms = packet.ReadInt32(12);
            float multiplier = packet.ReadSingle(16);
            return rooms >= 0 && !float.IsNaN(multiplier) && !float.IsInfinity(multiplier)
                && multiplier >= 1f && (rooms != 0 || multiplier == 1f);
        }

        public static AdrenalineAttempt ReadAttempt(byte[] packet)
        {
            return new AdrenalineAttempt {
                RoomKey = BitConverter.ToInt32(packet, 8),
                Generation = BitConverter.ToUInt32(packet, 12),
                Sequence = BitConverter.ToUInt32(packet, 16)
            };
        }

        public static AdrenalineSnapshot ReadSnapshot(byte[] packet)
        {
            return new AdrenalineSnapshot {
                Sequence = BitConverter.ToUInt32(packet, 8),
                RoomCount = BitConverter.ToInt32(packet, 12),
                Multiplier = BitConverter.ToSingle(packet, 16)
            };
        }
    }
}
