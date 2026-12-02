using System;

namespace EtgMultiplayer
{
    internal struct NpcTutorialKill
    {
        internal uint Sequence;
        internal int RoomX, RoomY;
    }

    internal static class NpcTutorialWire
    {
        internal const byte Message = 0x6D;
        internal const int Size = 20;

        internal static byte[] Write(NpcTutorialKill value, byte revision)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = 0;
            packet[6] = 0;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.RoomX), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.RoomY), 0, packet, 16, 4);
            return packet;
        }

        internal static bool TryRead(byte[] packet, byte revision, out NpcTutorialKill value)
        {
            return TryReadRange(packet, 0, packet == null ? 0 : packet.Length, revision, out value);
        }

        internal static bool TryReadRange(byte[] packet, int start, int packetLength, byte revision, out NpcTutorialKill value)
        {
            value = default(NpcTutorialKill);
            if (packet == null || packetLength != Size
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] != 0 || packet[start + 6] != 0
                || packet[start + 7] != revision || BitConverter.ToUInt32(packet, start + 8) == 0) return false;
            value.Sequence = BitConverter.ToUInt32(packet, start + 8);
            value.RoomX = BitConverter.ToInt32(packet, start + 12);
            value.RoomY = BitConverter.ToInt32(packet, start + 16);
            return true;
        }
    }
}
