namespace EtgMultiplayer
{
    public static class TeamEntryWire
    {
        public const int CompatibilityOffset = 48;
        public const int AssignmentSize = 52;

        public static bool Valid(byte[] packet, byte revision)
        {
            return packet != null && packet.Length == AssignmentSize + 16 && packet[4] == 0x03
                && packet[5] >= 1 && packet[5] <= 3 && packet[6] <= 2 && packet[7] == revision
                && (System.BitConverter.ToUInt64(packet, 8) | System.BitConverter.ToUInt64(packet, 16)) != 0
                && (System.BitConverter.ToUInt64(packet, 24) | System.BitConverter.ToUInt64(packet, 32)) != 0
                && System.BitConverter.ToUInt32(packet, 40) != 0
                && packet[44] <= 1 && packet[45] <= 1 && packet[46] == 0 && packet[47] == 0
                && System.BitConverter.ToInt32(packet, CompatibilityOffset) == WireProtocol.CompatibilityRevision;
        }
    }
}
