using System;

namespace EtgMultiplayer
{
    internal static class IdentityAnnouncementWire
    {
        internal const int Size = 56;

        internal static bool IsCompletePacket(byte[] packet, byte message, int maxPeers, int maxCharacter)
        {
            return packet != null && packet.Length == Size
                && BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic && packet[4] == message
                && packet[5] <= maxPeers && packet[6] <= maxCharacter
                && packet[7] == WireProtocol.Revision && EnvelopeCodec.ReadGuid(packet, 8) != Guid.Empty
                && BitConverter.ToUInt32(packet, 24) != 0u
                && EnvelopeCodec.ReadGuid(packet, 28) != Guid.Empty
                && BitConverter.ToUInt32(packet, 48) != 0u;
        }
    }
}
