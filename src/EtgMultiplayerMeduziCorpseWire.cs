using System;

namespace EtgMultiplayer
{
    public static class MeduziCorpseWire
    {
        public const byte Message = 0xC7;
        public const int Size = 12;

        public static byte[] Build(byte revision, ushort id)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 2);
            return packet;
        }

        public static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int packetOffset, int packetLength, byte revision)
        {
            return packet != null && packetLength == Size
                && BitConverter.ToUInt32(packet, packetOffset + 0) == WireProtocol.Magic
                && packet[packetOffset + 4] == Message && packet[packetOffset + 7] == revision
                && packet[packetOffset + 5] == 0 && packet[packetOffset + 6] == 0 && packet[packetOffset + 10] == 0 && packet[packetOffset + 11] == 0;
        }
    }
}
