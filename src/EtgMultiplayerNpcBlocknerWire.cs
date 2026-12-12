using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal sealed class NpcBlocknerFrame
    {
        internal int Id;
        internal uint Sequence, Attempt;
        internal int Enemy = -1;
        internal byte Phase, Slot;
        internal bool Request, Rewarded;
        internal float X, Y, Facing;
    }

    internal static class NpcBlocknerWire
    {
        internal const byte EnvironmentKind = 17;
        internal const byte Idle = 0, Approach = 1, Intro = 2, Combat = 3, Won = 4, Retry = 5;

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] internal uint Unsigned;
            [FieldOffset(0)] internal int Signed;
            [FieldOffset(0)] internal float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void CopyTo(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Write(NpcBlocknerFrame value, byte revision)
        {
            byte[] packet = new byte[40];
            new NativeWord { Unsigned = WireProtocol.Magic }.CopyTo(packet, 0);
            packet[4] = 0x7D; packet[5] = value.Slot; packet[6] = value.Phase; packet[7] = revision;
            new NativeWord { Signed = value.Id }.CopyTo(packet, 8);
            new NativeWord { Unsigned = value.Sequence }.CopyTo(packet, 12);
            new NativeWord { Single = value.X }.CopyTo(packet, 16);
            new NativeWord { Single = value.Y }.CopyTo(packet, 20);
            packet[24] = value.Request ? (byte)6 : (byte)5; packet[25] = EnvironmentKind;
            packet[26] = value.Rewarded ? (byte)1 : (byte)0;
            new NativeWord { Unsigned = value.Attempt }.CopyTo(packet, 28);
            new NativeWord { Single = value.Facing }.CopyTo(packet, 32);
            new NativeWord { Signed = value.Enemy }.CopyTo(packet, 36);
            return packet;
        }

        internal static NpcBlocknerFrame Read(byte[] packet)
        {
            return new NpcBlocknerFrame { Id = BitConverter.ToInt32(packet, 8),
                Sequence = BitConverter.ToUInt32(packet, 12), Attempt = BitConverter.ToUInt32(packet, 28),
                Enemy = BitConverter.ToInt32(packet, 36), Phase = packet[6], Slot = packet[5],
                Request = packet[24] == 6, Rewarded = packet[26] != 0, X = BitConverter.ToSingle(packet, 16),
                Y = BitConverter.ToSingle(packet, 20), Facing = BitConverter.ToSingle(packet, 32) };
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidSlice(new PacketSlice(packet), revision);
        }

        internal static bool ValidSlice(PacketSlice packet, byte revision)
        {
            if (packet.Length != 40 || packet.ReadUInt32(0) != WireProtocol.Magic
                || packet[4] != 0x7D || packet[7] != revision || packet[25] != EnvironmentKind
                || (packet[24] != 5 && packet[24] != 6) || packet[26] > 1 || packet[27] != 0) return false;
            float horizontal = packet.ReadSingle(16), vertical = packet.ReadSingle(20), facing = packet.ReadSingle(32);
            int enemy = packet.ReadInt32(36);
            byte phase = packet[6], slot = packet[5];
            return packet.ReadInt32(8) > 0 && packet.ReadUInt32(12) != 0 && packet.ReadUInt32(28) != 0
                && !float.IsNaN(horizontal) && !float.IsInfinity(horizontal)
                && !float.IsNaN(vertical) && !float.IsInfinity(vertical)
                && !float.IsNaN(facing) && !float.IsInfinity(facing)
                && enemy >= -1 && enemy <= ushort.MaxValue
                && (packet[24] == 6 ? slot >= 1 && slot <= 3 && (phase == Approach || phase == Intro)
                    && horizontal == 0f && vertical == 0f && facing == 0f && enemy == -1 && packet[26] == 0
                    : slot == 0 && phase <= Retry);
        }
    }
}
