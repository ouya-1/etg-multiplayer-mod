using System;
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

        // Only the known 52-byte producers call this. The high count bit is an envelope-only
        // encoding tag. First record is absolute, followed by a 13-bit mask and packed columns.
        internal const int MinPackRecords = 4;
        internal static byte[] PackRecords(byte[] full, int header)
        {
            int count = full[6];
            if (count < MinPackRecords) return full;
            int mask = 0, stride = 0;
            for (int column = 0; column < 13; column++)
            {
                int start = header + 4 * column;
                int value = BitConverter.ToInt32(full, start);
                for (int at = start + 52; at < full.Length; at += 52)
                    if (BitConverter.ToInt32(full, at) != value)
                    { mask |= 1 << column; stride += 4; break; }
            }
            if (stride == 52) return full;
            int prefix = header + 52;
            byte[] packed = new byte[prefix + 2 + (count - 1) * stride];
            Buffer.BlockCopy(full, 0, packed, 0, prefix);
            packed[6] |= 0x80;
            WriteUInt16(packed, prefix, (ushort)mask);
            // Copy contiguous runs of variable columns, not one BlockCopy per field.
            int target = prefix + 2;
            for (int column = 0; column < 13; )
            {
                if ((mask & (1 << column)) == 0) { column++; continue; }
                int start = column++;
                while ((mask & (1 << column)) != 0) column++;
                int bytes = (column - start) * 4;
                for (int row = 0; row < count - 1; row++)
                    Buffer.BlockCopy(full, prefix + row * 52 + start * 4, packed, target + row * stride, bytes);
                target += bytes;
            }
            return packed;
        }

        internal static float ReadSingle(byte[] packet, int offset)
        {
            FloatBits scalar = new FloatBits { bits = (uint)packet[offset] | ((uint)packet[offset + 1] << 8)
                | ((uint)packet[offset + 2] << 16) | ((uint)packet[offset + 3] << 24) };
            return scalar.number;
        }
    }
}
