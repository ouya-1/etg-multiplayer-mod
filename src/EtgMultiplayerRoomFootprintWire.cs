using System;

namespace EtgMultiplayer
{
    // Inclusive native pixel corners, sampled alongside the pose, not the hitbox.
    public struct RoomFootprint
    {
        public bool Present;
        public int MinX, MinY, MaxX, MaxY;
    }

    public static class RoomFootprintWire
    {
        // The weapon footer ends with a four-byte charge muzzle address at 70..73; the secondary
        // block stays at 56..69. The footprint occupies 74..90; the outer pose validates its total length.
        public const int Offset = 74;
        public const int Size = 17;
        private const int MaxPixel = 1048576;
        private const int MaxSpan = 1024;

        public static bool Valid(RoomFootprint value)
        {
            return value.Present && value.MinX >= -MaxPixel && value.MinY >= -MaxPixel
                && value.MaxX <= MaxPixel && value.MaxY <= MaxPixel
                && value.MaxX >= value.MinX && value.MaxY >= value.MinY
                && (long)value.MaxX - value.MinX < MaxSpan && (long)value.MaxY - value.MinY < MaxSpan;
        }

        public static void Write(byte[] packet, RoomFootprint value)
        {
            Array.Clear(packet, Offset, Size);
            if (!Valid(value)) return;
            packet[Offset] = 1;
            ProjectileWire.WriteUInt32(packet, Offset + 1, unchecked((uint)value.MinX));
            ProjectileWire.WriteUInt32(packet, Offset + 5, unchecked((uint)value.MinY));
            ProjectileWire.WriteUInt32(packet, Offset + 9, unchecked((uint)value.MaxX));
            ProjectileWire.WriteUInt32(packet, Offset + 13, unchecked((uint)value.MaxY));
        }

        public static bool TryRead(byte[] packet, out RoomFootprint value)
        {
            return TryReadAt(packet, 0, packet == null ? 0 : packet.Length, out value);
        }

        internal static bool TryReadAt(byte[] packet, int offset, int length, out RoomFootprint value)
        {
            value = new RoomFootprint();
            if (length < Offset + Size) return false;
            int start = offset + Offset;
            if (packet[start] > 1) return false;
            if (packet[start] == 0)
            {
                for (int i = start + 1; i < start + Size; i++) if (packet[i] != 0) return false;
                return true;
            }
            RoomFootprint candidate = new RoomFootprint {
                Present = true,
                MinX = BitConverter.ToInt32(packet, start + 1),
                MinY = BitConverter.ToInt32(packet, start + 5),
                MaxX = BitConverter.ToInt32(packet, start + 9),
                MaxY = BitConverter.ToInt32(packet, start + 13)
            };
            if (!Valid(candidate)) return false;
            value = candidate;
            return true;
        }

        public static bool ValidPacket(byte[] packet)
        {
            RoomFootprint ignored;
            return TryRead(packet, out ignored);
        }
    }
}
