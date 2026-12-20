namespace EtgMultiplayer
{
    internal static class RocketPacketWire
    {
        internal const byte State = 0x71;
        internal const byte End = 0x72;
        internal const byte Ack = 0x73;
        internal const int HeaderSize = 80;

        internal static bool IsComplete(PacketSlice packet, byte revision)
        {
            if (packet.Length < HeaderSize || packet[7] != revision) return false;
            int nameLength = packet.ReadUInt16(68), guidLength = packet.ReadUInt16(70);
            return nameLength > 0 && nameLength <= 96 && (guidLength == 0 || guidLength == 32)
                && packet.Length == HeaderSize + nameLength + guidLength;
        }
    }
}
