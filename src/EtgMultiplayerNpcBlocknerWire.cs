using System;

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

        internal static byte[] Write(NpcBlocknerFrame value, byte revision)
        {
            byte[] packet = new byte[40];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(packet, 0);
            packet[4] = 0x7D; packet[5] = value.Slot; packet[6] = value.Phase; packet[7] = revision;
            BitConverter.GetBytes(value.Id).CopyTo(packet, 8);
            BitConverter.GetBytes(value.Sequence).CopyTo(packet, 12);
            BitConverter.GetBytes(value.X).CopyTo(packet, 16);
            BitConverter.GetBytes(value.Y).CopyTo(packet, 20);
            packet[24] = value.Request ? (byte)6 : (byte)5; packet[25] = EnvironmentKind;
            packet[26] = value.Rewarded ? (byte)1 : (byte)0;
            BitConverter.GetBytes(value.Attempt).CopyTo(packet, 28);
            BitConverter.GetBytes(value.Facing).CopyTo(packet, 32);
            BitConverter.GetBytes(value.Enemy).CopyTo(packet, 36);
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
            if (packet == null || packet.Length != 40 || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != 0x7D || packet[7] != revision || packet[25] != EnvironmentKind
                || (packet[24] != 5 && packet[24] != 6) || packet[26] > 1 || packet[27] != 0) return false;
            NpcBlocknerFrame value = Read(packet);
            return value.Id > 0 && value.Sequence != 0 && value.Attempt != 0
                && !float.IsNaN(value.X) && !float.IsInfinity(value.X)
                && !float.IsNaN(value.Y) && !float.IsInfinity(value.Y)
                && !float.IsNaN(value.Facing) && !float.IsInfinity(value.Facing)
                && value.Enemy >= -1 && value.Enemy <= ushort.MaxValue
                && (value.Request ? value.Slot >= 1 && value.Slot <= 3
                    && (value.Phase == Approach || value.Phase == Intro)
                    && value.X == 0f && value.Y == 0f && value.Facing == 0f && value.Enemy == -1 && !value.Rewarded
                    : value.Slot == 0 && value.Phase <= Retry);
        }
    }
}
