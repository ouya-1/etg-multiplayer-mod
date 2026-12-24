using System;

namespace EtgMultiplayer
{
    internal static class EnemyHitBatchAckWire
    {
        internal const int MaxRecords = 64;
        internal const int RecordSize = 18;
        internal const int SingleSize = 8 + RecordSize;
        internal const int ObserverSize = 34;

        internal static bool ValidSingle(byte[] data, int offset, int length)
        {
            if (data == null || offset < 0 || length < SingleSize || offset > data.Length - length
                || data[offset + 5] != 0) return false;
            if (length == SingleSize) return data[offset + 6] == 0 && data[offset + 7] == 0 && ValidRecord(data, offset + 8);
            int count = data[offset + 6];
            if (length == ObserverSize)
            {
                float applied = BitConverter.ToSingle(data, offset + 12);
                return count <= 1 && data[offset + 7] == WireProtocol.Revision && BitConverter.ToUInt32(data, offset + 8) == 0
                    && applied > 0f && IsFinite(applied) && BitConverter.ToUInt32(data, offset + 16) != 0
                    && (BitConverter.ToUInt32(data, offset + 22) == 0) == (BitConverter.ToUInt32(data, offset + 30) == 0);
            }
            if (count == 0 || count > 32 || length != 28 + 4 * count || data[offset + 7] != WireProtocol.Revision
                || BitConverter.ToUInt32(data, offset + 8) != 0 || BitConverter.ToUInt32(data, offset + 12) != 0
                || BitConverter.ToUInt32(data, offset + 16) != 0) return false;
            for (int index = offset + 28; index < offset + length; index += 4)
                if (BitConverter.ToUInt32(data, index) == 0) return false;
            return true;
        }

        internal static bool ValidRange(byte[] data, int offset, int length)
        {
            if (data == null || offset < 0 || length < 8 || length > WireProtocol.MaxInnerPayload
                || offset > data.Length - length || BitConverter.ToUInt32(data, offset) != WireProtocol.Magic
                || data[offset + 4] != WireProtocol.MsgEnemyHitBatchAck || data[offset + 5] != 0
                || data[offset + 7] != WireProtocol.Revision) return false;
            int count = data[offset + 6];
            if (count == 0 || count > MaxRecords || length != 8 + RecordSize * count) return false;
            for (int p = offset + 8; p < offset + length; p += RecordSize)
                if (!ValidRecord(data, p)) return false;
            return true;
        }

        private static bool ValidRecord(byte[] data, int offset)
        {
            float personal = BitConverter.ToSingle(data, offset + 14);
            return BitConverter.ToUInt32(data, offset) != 0 && IsFinite(BitConverter.ToSingle(data, offset + 4))
                && IsFinite(BitConverter.ToSingle(data, offset + 8)) && IsFinite(personal) && personal >= 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
