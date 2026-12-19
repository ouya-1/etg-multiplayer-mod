using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal static class GenerationAuthorityWire
    {
        internal const byte MsgGenAuthority = 0xAE;
        internal const int HeaderSize = 56, ChunkBytes = 1100, DigestOffset = 24, DigestSize = 32;

        internal struct Header
        {
            internal readonly int Floor, Total, Offset;
            internal readonly uint Epoch;

            internal Header(int floor, uint epoch, int total, int offset)
            {
                Floor = floor;
                Epoch = epoch;
                Total = total;
                Offset = offset;
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct Word
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal int I;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static void WriteHeader(byte[] packet, int floor, uint epoch, int total, int offset, byte[] digest)
        {
            new Word { U = WireProtocol.Magic }.Write(packet, 0);
            packet[4] = MsgGenAuthority;
            packet[5] = 0;
            packet[6] = 0;
            packet[7] = WireProtocol.Revision;
            new Word { I = floor }.Write(packet, 8);
            new Word { U = epoch }.Write(packet, 12);
            new Word { I = total }.Write(packet, 16);
            new Word { I = offset }.Write(packet, 20);
            Array.Copy(digest, 0, packet, DigestOffset, DigestSize);
        }

        internal static bool TryReadHeaderRange(byte[] packet, int packetOffset, int packetLength, out Header header)
        {
            header = default(Header);
            if (packet == null || packetLength < HeaderSize || packetOffset < 0 || packetOffset > packet.Length - packetLength
                || BitConverter.ToUInt32(packet, packetOffset) != WireProtocol.Magic || packet[packetOffset + 4] != MsgGenAuthority
                || packet[packetOffset + 5] != 0 || packet[packetOffset + 6] != 0 || packet[packetOffset + 7] != WireProtocol.Revision)
                return false;

            int floor = BitConverter.ToInt32(packet, packetOffset + 8);
            uint epoch = BitConverter.ToUInt32(packet, packetOffset + 12);
            int total = BitConverter.ToInt32(packet, packetOffset + 16);
            int offset = BitConverter.ToInt32(packet, packetOffset + 20);
            if (floor <= 0 || floor > ushort.MaxValue || epoch == 0u || total <= 0 || total > (1 << 20)
                || offset < 0 || offset >= total || offset % ChunkBytes != 0
                || packetLength != HeaderSize + Math.Min(ChunkBytes, total - offset)) return false;

            header = new Header(floor, epoch, total, offset);
            return true;
        }
    }
}
