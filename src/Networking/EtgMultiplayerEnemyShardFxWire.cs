using System;

namespace EtgMultiplayer
{
    internal static class EnemyShardFxWire
    {
        internal const byte Message = 0x1B;
        internal const int HeaderSize = 8;
        internal const int RecordSize = 28;
        internal const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;

        internal static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int offset, int length, byte revision)
        {
            if (data == null || length < HeaderSize || offset < 0 || offset > data.Length - length) return false;
            if (BitConverter.ToUInt32(data, offset) != WireProtocol.Magic) return false;
            if (data[offset + 4] != Message) return false;
            if (data[offset + 5] != 0) return false;
            int count = data[offset + 6];
            if (count <= 0 || count > MaxRecords) return false;
            if (data[offset + 7] != revision) return false;
            if (length != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                // 新尾部是有效数据；仅最后两字节继续保留为零。
                if (BitConverter.ToUInt16(data, offset + off + 26) != 0u) return false;
            }
            return true;
        }
    }
}
