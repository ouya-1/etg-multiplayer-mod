using System;

namespace EtgMultiplayer
{
    internal static class FreezeHitWire
    {
        internal const byte DirectGunStatus = 9;
        internal const byte BeamTransmog = 10;

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static bool IsValid(byte[] packet, int start = 0, int packetLength = -1)
        {
            if (packetLength < 0) packetLength = packet == null ? 0 : packet.Length;
            if (packetLength < 52 || packetLength > WireProtocol.MaxInnerPayload || (packetLength - 32) % 20 != 0)
                return false;
            for (int offset = 32; offset < packetLength; offset += 20)
            {
                if (packet[start + offset] == BeamTransmog)
                {
                    int source = BitConverter.ToUInt16(packet, start + offset + 1);
                    if (source == 0 || source == ushort.MaxValue || packet[start + offset + 3] != 0
                        || (BitConverter.ToUInt64(packet, start + offset + 4) | BitConverter.ToUInt64(packet, start + offset + 12)) == 0) return false;
                }
                else if (packet[start + offset] > 7 && packet[start + offset] != DirectGunStatus) return false;
                else if (packet[start + offset] == 0)
                {
                    if (packet[start + offset + 1] != 0 || packet[start + offset + 2] != 0 || packet[start + offset + 3] != 0) return false;
                }
                else if (packet[start + offset] == 3)
                {
                    if ((packet[start + offset + 1] & ~3) != 0 || BitConverter.ToUInt16(packet, start + offset + 2) != 0
                        || BitConverter.ToUInt32(packet, start + offset + 4) != 0
                        || !IsFinite(BitConverter.ToSingle(packet, start + offset + 8))
                        || BitConverter.ToUInt32(packet, start + offset + 12) != 0
                        || BitConverter.ToUInt32(packet, start + offset + 16) != 0) return false;
                }
                else if (packet[start + offset + 3] > 6 || !IsFinite(BitConverter.ToSingle(packet, start + offset + 8))
                    || !IsFinite(BitConverter.ToSingle(packet, start + offset + 12))
                    || (packet[start + offset] >= 4 && BitConverter.ToSingle(packet, start + offset + 8) != 0f)
                    || BitConverter.ToUInt32(packet, start + offset + 16) != 0) return false;
            }
            return true;
        }
    }
}
