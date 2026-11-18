using System;

namespace EtgMultiplayer
{
    public struct EnemyGunPose
    {
        public const byte Present = 1, FlipInput = 2, Alternate = 4, FlipY = 8, HandsHigh = 16;
        public const byte GunLow = 1, GunHigh = 2, GunFlat = 3;
        public short rotation;
        public byte flags;
        public byte heightTier;

        public void Write(byte[] data, int offset)
        {
            data[offset + 18] = unchecked((byte)rotation);
            data[offset + 19] = unchecked((byte)(rotation >> 8));
            data[offset + 20] = flags;
            data[offset + 21] = heightTier;
        }

        public static bool Read(byte[] data, int offset, out EnemyGunPose pose, out bool undefined)
        {
            pose.rotation = BitConverter.ToInt16(data, offset + 18);
            pose.flags = data[offset + 20];
            pose.heightTier = data[offset + 21];
            undefined = (pose.flags & ~(Present | FlipInput | Alternate | FlipY | HandsHigh)) != 0
                || data[offset + 22] != 0 || data[offset + 23] != 0;
            return !undefined && pose.heightTier <= GunFlat && pose.rotation >= -2880 && pose.rotation <= 2880;
        }
    }
}
