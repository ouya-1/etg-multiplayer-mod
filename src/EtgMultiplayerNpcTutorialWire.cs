using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal struct NpcTutorialKill
    {
        internal uint Sequence;
        internal int RoomX, RoomY;
    }

    internal static class NpcTutorialWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct NpcTutorialWireNative
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal int I;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Copy4(byte[] target, int at)
            {
                target[at + 0] = b0;
                target[at + 1] = b1;
                target[at + 2] = b2;
                target[at + 3] = b3;
            }
        }

        internal const byte Message = 0x6D;
        internal const int Size = 20;

        internal static byte[] Write(NpcTutorialKill value, byte revision)
        {
            byte[] packet = new byte[Size];
            new NpcTutorialWireNative { U = WireProtocol.Magic }.Copy4(packet, 0);
            packet[4] = Message;
            packet[5] = 0;
            packet[6] = 0;
            packet[7] = revision;
            new NpcTutorialWireNative { U = value.Sequence }.Copy4(packet, 8);
            new NpcTutorialWireNative { I = value.RoomX }.Copy4(packet, 12);
            new NpcTutorialWireNative { I = value.RoomY }.Copy4(packet, 16);
            return packet;
        }

        internal static bool TryRead(byte[] packet, byte revision, out NpcTutorialKill value)
        {
            return TryReadRange(packet, 0, packet == null ? 0 : packet.Length, revision, out value);
        }

        internal static bool TryReadRange(byte[] packet, int start, int packetLength, byte revision, out NpcTutorialKill value)
        {
            value = default(NpcTutorialKill);
            if (packet == null || packetLength != Size
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] != 0 || packet[start + 6] != 0
                || packet[start + 7] != revision || BitConverter.ToUInt32(packet, start + 8) == 0) return false;
            value.Sequence = BitConverter.ToUInt32(packet, start + 8);
            value.RoomX = BitConverter.ToInt32(packet, start + 12);
            value.RoomY = BitConverter.ToInt32(packet, start + 16);
            return true;
        }
    }
}
