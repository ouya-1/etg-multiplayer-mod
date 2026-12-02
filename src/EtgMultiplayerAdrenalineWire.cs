using System;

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

        public static byte[] BuildAttempt(byte revision, byte slot, AdrenalineAttempt attempt)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = slot;
            packet[6] = AttemptKind;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(attempt.RoomKey), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(attempt.Generation), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(attempt.Sequence), 0, packet, 16, 4);
            return packet;
        }

        public static byte[] BuildSnapshot(byte revision, AdrenalineSnapshot snapshot)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[6] = SnapshotKind;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(snapshot.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(snapshot.RoomCount), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(snapshot.Multiplier), 0, packet, 16, 4);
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
