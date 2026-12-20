using System;

namespace EtgMultiplayer
{
    internal static class EnemyHitBatchAckWire
    {
        internal const int MaxRecords = 64;

        internal static bool ValidRange(byte[] data, int offset, int length)
        {
            if (data == null || offset < 0 || length < 8 || length > WireProtocol.MaxInnerPayload
                || offset > data.Length - length || BitConverter.ToUInt32(data, offset) != WireProtocol.Magic
                || data[offset + 4] != WireProtocol.MsgEnemyHitBatchAck || data[offset + 5] != 0
                || data[offset + 7] != WireProtocol.Revision) return false;
            int count = data[offset + 6];
            if (count == 0 || count > MaxRecords || length != 8 + 14 * count) return false;
            for (int p = offset + 8; p < offset + length; p += 14)
                if (BitConverter.ToUInt32(data, p) == 0 || !IsFinite(BitConverter.ToSingle(data, p + 4))
                    || !IsFinite(BitConverter.ToSingle(data, p + 8))) return false;
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
