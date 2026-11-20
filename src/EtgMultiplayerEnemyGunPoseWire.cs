using System;

namespace EtgMultiplayer
{
    public struct EnemyGunPose
    {
        public const byte Present = 1, FlipInput = 2, Alternate = 4, FlipY = 8, HandsHigh = 16;
        public const byte GunLow = 1, GunHigh = 2, GunFlat = 3;
        public const byte Pair = 128;
        public const int AngleMask = 255, Positioned = 256, InFront = 512, Behind = 1024, NodeActive = 2048,
            GunDrawn = 4096, HandDrawn = 8192, Flipped = 16384;
        public ushort left, right;
        public short rotation;
        public byte flags;
        public byte heightTier;

        public void Write(byte[] data, int offset)
        {
            if (flags == Pair)
            {
                data[offset + 18] = (byte)left;
                data[offset + 19] = (byte)(left >> 8);
                data[offset + 20] = (byte)right;
                data[offset + 21] = (byte)(Pair | (right >> 8));
                return;
            }
            data[offset + 18] = unchecked((byte)rotation);
            data[offset + 19] = unchecked((byte)(rotation >> 8));
            data[offset + 20] = flags;
            data[offset + 21] = heightTier;
        }

        public static bool Read(byte[] data, int offset, out EnemyGunPose pose, out bool undefined)
        {
            pose = new EnemyGunPose();
            undefined = (data[offset + 22] & 0xfe) != 0 || data[offset + 23] != 0;
            if (undefined) return false;
            if ((data[offset + 21] & Pair) != 0)
            {
                pose.flags = Pair;
                pose.left = BitConverter.ToUInt16(data, offset + 18);
                pose.right = (ushort)(BitConverter.ToUInt16(data, offset + 20) & 0x7fff);
                undefined = (pose.left & 0x8000) != 0;
                return !undefined && ValidSlot(pose.left) && ValidSlot(pose.right);
            }
            pose.rotation = BitConverter.ToInt16(data, offset + 18);
            pose.flags = data[offset + 20];
            pose.heightTier = data[offset + 21];
            undefined = (pose.flags & ~(Present | FlipInput | Alternate | FlipY | HandsHigh)) != 0;
            return !undefined && pose.heightTier <= GunFlat && pose.rotation >= -2880 && pose.rotation <= 2880;
        }

        private static bool ValidSlot(ushort slot)
        {
            return (slot & AngleMask) < 180 && (slot & (InFront | Behind)) != (InFront | Behind);
        }
    }
}
