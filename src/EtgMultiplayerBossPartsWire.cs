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
            if (data == null || data.Length < HeaderSize || data[4] != MsgBossParts
                || data[5] != 0 || data[6] > MaxParts || data[7] != revision
                || data.Length != HeaderSize + data[6] * RecordSize
                || BitConverter.ToUInt32(data, 8) == 0
                || data[14] != 0 || data[15] != 0)
                return false;
            for (int i = 0; i < data[6]; i++)
            {
                int at = HeaderSize + i * RecordSize;
                if ((data[at + 1] & ~15) != 0) return false;
                for (int n = 4; n <= 24; n += 4)
                {
                    float value = BitConverter.ToSingle(data, at + n);
                    if (float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 10000f)
                        return false;
                }
            }
            return true;
        }
    }
}
