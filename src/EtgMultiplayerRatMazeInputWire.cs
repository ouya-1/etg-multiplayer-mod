using System;

namespace EtgMultiplayer
{
    internal struct RatMazeInputFrame
    {
        internal byte Slot;
        internal uint Sequence;
        internal int Room;
        internal bool InExit;
        internal float X, Y, FootOffsetX, FootOffsetY;
    }

    internal static class RatMazeInputWire
    {
        internal static byte[] Write(RatMazeInputFrame frame, uint magic, byte revision)
        {
            byte[] packet = new byte[RatMazeWire.Size];
            BitConverter.GetBytes(magic).CopyTo(packet, 0);
            packet[4] = 0x7D; packet[5] = frame.Slot; packet[7] = revision;
            BitConverter.GetBytes(frame.Room).CopyTo(packet, 8);
            BitConverter.GetBytes(frame.Sequence).CopyTo(packet, 12);
            BitConverter.GetBytes(frame.X).CopyTo(packet, 16);
            BitConverter.GetBytes(frame.Y).CopyTo(packet, 20);
            packet[24] = 6; packet[25] = RatMazeWire.EnvironmentKind;
            packet[26] = frame.InExit ? (byte)1 : (byte)0;
            BitConverter.GetBytes(frame.FootOffsetX).CopyTo(packet, 28);
            BitConverter.GetBytes(frame.FootOffsetY).CopyTo(packet, 32);
            return packet;
        }

        internal static bool TryRead(byte[] packet, uint magic, byte revision, out RatMazeInputFrame frame)
        {
            frame = new RatMazeInputFrame();
            if (packet == null || packet.Length != RatMazeWire.Size || BitConverter.ToUInt32(packet, 0) != magic
                || packet[4] != 0x7D || packet[5] < 1 || packet[5] > 3 || packet[6] != 0
                || packet[7] != revision || packet[24] != 6 || packet[25] != RatMazeWire.EnvironmentKind
                || packet[26] > 1 || packet[27] != 0 || BitConverter.ToUInt32(packet, 36) != 0
                || BitConverter.ToUInt32(packet, 12) == 0) return false;
            frame = new RatMazeInputFrame { Slot = packet[5], Room = BitConverter.ToInt32(packet, 8),
                Sequence = BitConverter.ToUInt32(packet, 12), InExit = packet[26] == 1,
                X = BitConverter.ToSingle(packet, 16), Y = BitConverter.ToSingle(packet, 20),
                FootOffsetX = BitConverter.ToSingle(packet, 28), FootOffsetY = BitConverter.ToSingle(packet, 32) };
            return !float.IsNaN(frame.X) && !float.IsInfinity(frame.X)
                && !float.IsNaN(frame.Y) && !float.IsInfinity(frame.Y)
                && !float.IsNaN(frame.FootOffsetX) && !float.IsInfinity(frame.FootOffsetX)
                && !float.IsNaN(frame.FootOffsetY) && !float.IsInfinity(frame.FootOffsetY);
        }
    }
}
