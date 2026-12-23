using System.Runtime.InteropServices;
using System;

namespace EtgMultiplayer
{
    public static class MeduziCorpseWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct MeduziCorpseWireNative
        {
            [FieldOffset(0)] public uint Value;
            [FieldOffset(0)] public ushort ShortValue;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write32(byte[] packet, int offset)
            {
                if (packet == null) throw new ArgumentNullException("destinationArray");
                if (packet.Length - offset < 4) throw new ArgumentException("Destination array was not long enough.");
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }

            public void Write16(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }
        }

        public const byte Message = 0xC7;
        public const int Size = 12;

        public static byte[] Build(byte revision, ushort id)
        {
            byte[] packet = new byte[Size];
            new MeduziCorpseWireNative { Value = WireProtocol.Magic }.Write32(packet, 0);
            packet[4] = Message;
            packet[7] = revision;
            new MeduziCorpseWireNative { ShortValue = id }.Write16(packet, 8);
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
