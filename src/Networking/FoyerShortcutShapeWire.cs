namespace EtgMultiplayer
{
    // Byte 7 is direction or flags. Common header checks belong to the caller.
    internal static class FoyerShortcutShapeWire
    {
        internal const byte KindRequest = 1, KindState = 2;
        internal const int StateHeaderSize = 12, MaxTargetBytes = 64;

        internal static int StateLength(int targetLen)
        {
            int length = StateHeaderSize + targetLen;
            return length < WireProtocol.BasePacketSize ? WireProtocol.BasePacketSize : length;
        }

        internal static bool IsComplete(byte[] data, int offset, int length)
        {
            if (data == null || offset < 0 || length < 8 || offset + length > data.Length) return false;
            byte kind = data[offset + 6];
            if (kind == KindRequest)
                return length == WireProtocol.BasePacketSize && (data[offset + 7] == 1 || data[offset + 7] == 2);
            if (kind == KindState)
            {
                if (length < StateHeaderSize) return false;
                int targetLen = data[offset + 11];
                if (targetLen > MaxTargetBytes) return false;
                return length == StateLength(targetLen);
            }
            return false;
        }
    }
}
