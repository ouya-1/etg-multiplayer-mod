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
            return packet != null && packet.Length == Size
                && BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic
                && packet[4] == Message && packet[7] == revision
                && packet[5] == 0 && packet[6] == 0 && packet[10] == 0 && packet[11] == 0;
        }
    }
}
