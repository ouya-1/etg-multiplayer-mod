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

        public bool IsEmpty
        {
            get { return flags == 0 && rotation == 0 && heightTier == 0 && left == 0 && right == 0; }
        }

        public void Write(byte[] data, int offset)
        {
            WriteCompact(data, offset + 18);
        }

        public void WriteCompact(byte[] data, int offset)
        {
            if (flags == Pair)
            {
                data[offset] = (byte)left;
                data[offset + 1] = (byte)(left >> 8);
                data[offset + 2] = (byte)right;
                data[offset + 3] = (byte)(Pair | (right >> 8));
                return;
            }
            data[offset] = unchecked((byte)rotation);
            data[offset + 1] = unchecked((byte)(rotation >> 8));
            data[offset + 2] = flags;
            data[offset + 3] = heightTier;
        }

        public static bool Read(byte[] data, int offset, out EnemyGunPose pose, out bool undefined)
        {
            pose = new EnemyGunPose();
            undefined = (data[offset + 22] & 0xfe) != 0 || data[offset + 23] != 0;
            if (undefined) return false;
            return ReadCompact(data, offset + 18, out pose, out undefined);
        }

        public static bool ReadCompact(byte[] data, int offset, out EnemyGunPose pose, out bool undefined)
        {
            pose = new EnemyGunPose();
            if ((data[offset + 3] & Pair) != 0)
            {
                pose.flags = Pair;
                pose.left = BitConverter.ToUInt16(data, offset);
                pose.right = (ushort)(BitConverter.ToUInt16(data, offset + 2) & 0x7fff);
                undefined = (pose.left & 0x8000) != 0;
                return !undefined && ValidSlot(pose.left) && ValidSlot(pose.right);
            }
            pose.rotation = BitConverter.ToInt16(data, offset);
            pose.flags = data[offset + 2];
            pose.heightTier = data[offset + 3];
            undefined = (pose.flags & ~(Present | FlipInput | Alternate | FlipY | HandsHigh)) != 0;
            return !undefined && pose.heightTier <= GunFlat && pose.rotation >= -2880 && pose.rotation <= 2880;
        }

        private static bool ValidSlot(ushort slot)
        {
            return (slot & AngleMask) < 180 && (slot & (InFront | Behind)) != (InFront | Behind);
        }
    }
}
