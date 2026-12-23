using System;

namespace EtgMultiplayer
{
    public static class BossPartsWire
    {
        public const byte MsgBossParts = 0xAC;
        public const int HeaderSize = 16;
        public const int RecordSize = 32;
        public const int MaxParts = 32;

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize || data[packetOffset + 4] != MsgBossParts
                || data[packetOffset + 5] != 0 || data[packetOffset + 6] > MaxParts || data[packetOffset + 7] != revision
                || packetLength != HeaderSize + data[packetOffset + 6] * RecordSize
                || BitConverter.ToUInt32(data, packetOffset + 8) == 0
                || data[packetOffset + 14] != 0 || data[packetOffset + 15] != 0)
                return false;
            for (int i = 0; i < data[packetOffset + 6]; i++)
            {
                int at = HeaderSize + i * RecordSize;
                if ((data[packetOffset + at + 1] & ~15) != 0) return false;
                for (int n = 4; n <= 24; n += 4)
                {
                    float value = BitConverter.ToSingle(data, packetOffset + at + n);
                    if (float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 10000f)
                        return false;
                }
            }
            return true;
        }
    }
}
