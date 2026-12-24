namespace EtgMultiplayer
{
    internal static class RocketPacketWire
    {
        internal const byte State = 0x71;
        internal const byte End = 0x72;
        internal const byte Ack = 0x73;
        internal const int HeaderSize = 80;
        internal const string AdvancedDragun = "etgm-dragun-advanced";

        internal static bool IsComplete(PacketSlice packet, byte revision)
        {
            if (packet.Length < HeaderSize || packet[7] != revision) return false;
            int nameLength = packet.ReadUInt16(68), guidLength = packet.ReadUInt16(70);
            if (nameLength == 0 || nameLength > 96 || packet.Length != HeaderSize + nameLength + guidLength) return false;
            if (guidLength == 0 || guidLength == 32) return true;
            if (guidLength != AdvancedDragun.Length) return false;
            for (int index = 0; index < guidLength; index++)
                if (packet[HeaderSize + nameLength + index] != AdvancedDragun[index]) return false;
            return true;
        }
    }
}
