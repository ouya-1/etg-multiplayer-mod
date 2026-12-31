namespace EtgMultiplayer
{
    internal static class EnemyStatusWire
    {
        internal const byte Message = 0x8B;
        internal const int HeaderSize = 8;
        internal const int RecordSize = 17;
        internal const int MaxReceiveRecords = 60;
        internal const int FlashColliderOffset = 12;
        internal const int EliteKindOffset = 16;
        internal const byte EliteKindMask = 0x03;
        internal const byte FearVfxFlag = 0x80;

        internal static bool Validate(PacketSlice data)
        {
            bool valid = data.Length >= HeaderSize && data.ReadUInt32(0) == WireProtocol.Magic
                && data[4] == Message && data[6] <= MaxReceiveRecords && data[7] == WireProtocol.Revision
                && data.Length == HeaderSize + data[6] * RecordSize;
            if (!valid) return false;
            for (int index = 0; index < data[6]; index++)
            {
                int off = HeaderSize + index * RecordSize;
                if (data.ReadInt32(off + FlashColliderOffset) < -1
                    || (data[off + EliteKindOffset] & ~FearVfxFlag) > 2)
                    return false;
            }
            return true;
        }
    }
}
