using System;

namespace EtgMultiplayer
{
    // Ordinary 0x77/0x78 only. Packed 0x77 belongs to the world envelope.
    internal static class PlayerShotShapeWire
    {
        internal const int HeaderSize = 24, SourceOffset = 20;

        internal static bool IsComplete(byte[] data, bool ending, int offset, int length, int maxPeers)
        {
            if (data == null) return false;
            if (length < 0) length = data.Length - offset;
            return length >= HeaderSize
                && BitConverter.ToUInt32(data, offset) == WireProtocol.Magic
                && data[offset + 4] == (ending ? 0x78 : 0x77)
                && data[offset + 5] <= maxPeers && data[offset + 6] > 0 && data[offset + 6] <= (ending ? 240 : 20)
                && data[offset + 7] == WireProtocol.Revision
                && length == HeaderSize + data[offset + 6] * (ending ? 4 : 52)
                && BitConverter.ToUInt32(data, offset + 8) != 0
                && BitConverter.ToInt32(data, offset + 12) >= 0
                && BitConverter.ToUInt32(data, offset + 16) != 0;
        }
    }
}
