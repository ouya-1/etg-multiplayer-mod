using System;

namespace EtgMultiplayer
{
    internal static class PlayerPacketRules
    {
        internal static bool IsCompleteRunStatsPacket(int length, byte count, byte revision, int recordSize, int maxRecords)
        {
            return revision == WireProtocol.Revision && count <= maxRecords && length == 12 + count * recordSize;
        }

        internal static bool IsCompleteSpectrePhasePacket(int length, byte revision, int packetSize)
        {
            return length == packetSize && revision == WireProtocol.Revision;
        }

        internal static bool IsCompleteVitals0x34Packet(int length, int recordSize)
        {
            return length == 20 + recordSize;
        }

        internal static bool IsCompleteVitals0x35Packet(int length, byte count, int recordSize)
        {
            return count <= 4 && length >= 12 + count * recordSize;
        }

        internal static bool IsCompleteSuperhotPacket(byte[] data, int offset, int length, bool report, int packetSize)
        {
            if (length != packetSize || data[offset + 7] != WireProtocol.Revision || data[offset + 6] > 1)
                return false;
            float multiplier = BitConverter.ToSingle(data, offset + 12);
            return BitConverter.ToUInt32(data, offset + 8) != 0 && multiplier >= 0f && multiplier <= 1f
                && (!report || BitConverter.ToInt32(data, offset + 16) >= 0);
        }
    }
}
