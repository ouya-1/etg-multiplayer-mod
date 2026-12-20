namespace EtgMultiplayer
{
    internal static class NpcPersonalVariantWire
    {
        private const int EnvironmentPacketSize = 40;
        private const byte Kind = 16;
        private const int HeaderSize = 54;
        private const byte Damaged = 4;

        // Ownership starts at the ordinary environment length, even for a truncated variant.
        internal static bool Recognizes(PacketSlice packet)
        {
            return packet.Length >= EnvironmentPacketSize && packet[25] == Kind;
        }

        internal static bool IsValid(PacketSlice packet)
        {
            if (packet.Length < HeaderSize || packet[7] != WireProtocol.Revision
                || packet[24] != Damaged || packet[26] > 1 || packet[27] > 5
                || packet.ReadInt32(8) <= 0 || packet.ReadUInt32(12) == 0
                || packet.Length != HeaderSize + packet.ReadUInt16(52) * 2
                || packet.Length > WireProtocol.MaxInnerPayload) return false;
            for (int at = 16; at <= 20; at += 4)
            {
                float value = packet.ReadSingle(at);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return packet[26] == 0 || packet.ReadUInt16(52) == 0;
        }
    }
}
