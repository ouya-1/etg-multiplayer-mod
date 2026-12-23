using System;

namespace EtgMultiplayer
{
    internal static class PlayerPacketRules
    {
        internal const int ViewportPacketSize = 44;

        internal static bool IsCompletePlayerViewportSlice(PacketSlice packet, int maxPeers)
        {
            if (packet.Length != ViewportPacketSize || packet[5] == 0 || packet[5] > maxPeers
                || packet[6] != 0 || packet[7] != WireProtocol.Revision
                || (packet.ReadUInt64(8) == 0 && packet.ReadUInt64(16) == 0))
                return false;
            float xMin = packet.ReadSingle(28), yMin = packet.ReadSingle(32);
            float xMax = packet.ReadSingle(36), yMax = packet.ReadSingle(40);
            float width = xMax - xMin, height = yMax - yMin;
            return Math.Abs(xMin) <= 1000000f && Math.Abs(yMin) <= 1000000f
                && Math.Abs(xMax) <= 1000000f && Math.Abs(yMax) <= 1000000f
                && width >= 1f && width <= 256f && height >= 1f && height <= 256f;
        }

        internal static bool HuntProgressPacketValidSlice(PacketSlice data, byte ackOpcode)
        {
            if (data[7] != WireProtocol.Revision || data[5] != 0) return false;
            if (data[4] == ackOpcode)
                return data[6] == 0 && data.Length == 12 && data.ReadUInt32(8) != 0u;
            if (data[6] == 1)
                return data.Length == 16 && data.ReadUInt32(8) != 0u && data.ReadUInt32(12) != 0u;
            if (data[6] != 0) return false;
            if (data.Length != 48 || data.ReadUInt32(8) == 0u || data.ReadUInt32(12) == 0u) return false;
            for (int index = 16; index < 48; index++)
                if (data[index] < '0' || data[index] > '9' && data[index] < 'a' || data[index] > 'f') return false;
            return true;
        }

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
