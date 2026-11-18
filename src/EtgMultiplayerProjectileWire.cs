using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal static class ProjectileWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] internal float number;
            [FieldOffset(0)] internal uint bits;
        }

        internal static void WriteUInt16(byte[] packet, int offset, ushort value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
        }

        internal static void WriteUInt32(byte[] packet, int offset, uint value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
            packet[offset + 2] = (byte)(value >> 16);
            packet[offset + 3] = (byte)(value >> 24);
        }

        internal static void WriteSingle(byte[] packet, int offset, float value)
        {
            FloatBits scalar = new FloatBits { number = value };
            WriteUInt32(packet, offset, scalar.bits);
        }

        internal static float ReadSingle(byte[] packet, int offset)
        {
            FloatBits scalar = new FloatBits { bits = (uint)packet[offset] | ((uint)packet[offset + 1] << 8)
                | ((uint)packet[offset + 2] << 16) | ((uint)packet[offset + 3] << 24) };
            return scalar.number;
        }
    }
}
