namespace EtgMultiplayer
{
    public static class TeamEntryWire
    {
        public const int AssignmentSize = 48;

        public static bool Valid(byte[] packet, byte revision)
        {
            return packet != null && packet.Length == AssignmentSize && packet[4] == 0x03
                && packet[5] >= 1 && packet[5] <= 3 && packet[6] <= 2 && packet[7] == revision
                && packet[44] <= 1 && packet[45] == 0 && packet[46] == 0 && packet[47] == 0;
        }
    }
}
