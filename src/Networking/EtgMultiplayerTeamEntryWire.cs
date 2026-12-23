namespace EtgMultiplayer
{
    public static class TeamEntryWire
    {
        public const int CompatibilityOffset = 48;
        public const int AssignmentSize = 52;

        public const byte AssociationBit = 0x20;
        // A received 0x77 has one visibility bit for two possible source states:
        // original body vs negotiated fallback. A mixed relay cannot recover the
        // original bit, even for the first frame. A 69-byte assignment covers only
        // this peer, not a roster revision; 0x07 carries seats but no opt-in state.
        // Sticky assignment revocation does not fence an already-sent 0x77
        // whose sender keeps its origin binding after a legacy seat joins. Keep off.
        internal static readonly bool AssociationTransportReady = false;

        public static int CatalogOffset(byte[] packet)
        {
            if (packet == null) return -1;
            if (packet.Length == AssignmentSize + 16) return AssignmentSize;
            if (packet.Length == AssignmentSize + 17 && packet[AssignmentSize] == AssociationBit)
                return AssignmentSize + 1;
            return -1;
        }

        public static bool Valid(byte[] packet, byte revision)
        {
            return CatalogOffset(packet) >= 0 && packet[4] == 0x03
                && packet[5] >= 1 && packet[5] <= 3 && packet[6] <= 2 && packet[7] == revision
                && System.BitConverter.ToInt32(packet, CompatibilityOffset) == WireProtocol.CompatibilityRevision
                && (System.BitConverter.ToUInt64(packet, 8) | System.BitConverter.ToUInt64(packet, 16)) != 0
                && (System.BitConverter.ToUInt64(packet, 24) | System.BitConverter.ToUInt64(packet, 32)) != 0
                && System.BitConverter.ToUInt32(packet, 40) != 0
                && packet[44] <= 1 && packet[45] <= 1 && packet[46] <= 1 && packet[47] <= 1;
        }
    }
}
