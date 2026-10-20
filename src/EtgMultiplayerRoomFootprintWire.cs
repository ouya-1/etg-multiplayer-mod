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
        // #225 (protocol 134): the pose weapon footer grew from 24 to 38 bytes (a 14-byte secondary
        // dual-wield block at 56..69), so the room footprint moved behind it.  Size is unchanged and
        // TryRead's exact length is derived from Offset + Size, so the inner pose is now 87 bytes.
        public const int Offset = 70;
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
            Array.Copy(BitConverter.GetBytes(value.MinX), 0, packet, Offset + 1, 4);
            Array.Copy(BitConverter.GetBytes(value.MinY), 0, packet, Offset + 5, 4);
            Array.Copy(BitConverter.GetBytes(value.MaxX), 0, packet, Offset + 9, 4);
            Array.Copy(BitConverter.GetBytes(value.MaxY), 0, packet, Offset + 13, 4);
        }

        public static bool TryRead(byte[] packet, out RoomFootprint value)
        {
            value = new RoomFootprint();
            if (packet == null || packet.Length != Offset + Size || packet[Offset] > 1) return false;
            if (packet[Offset] == 0)
            {
                for (int i = Offset + 1; i < packet.Length; i++) if (packet[i] != 0) return false;
                return true;
            }
            RoomFootprint candidate = new RoomFootprint {
                Present = true,
                MinX = BitConverter.ToInt32(packet, Offset + 1),
                MinY = BitConverter.ToInt32(packet, Offset + 5),
                MaxX = BitConverter.ToInt32(packet, Offset + 9),
                MaxY = BitConverter.ToInt32(packet, Offset + 13)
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
