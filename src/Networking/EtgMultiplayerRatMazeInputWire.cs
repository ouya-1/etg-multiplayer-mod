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
            RatMazeWire.WriteUInt32(packet, 0, magic);
            packet[4] = 0x7D; packet[5] = frame.Slot; packet[7] = revision;
            RatMazeWire.WriteInt32(packet, 8, frame.Room);
            RatMazeWire.WriteUInt32(packet, 12, frame.Sequence);
            RatMazeWire.WriteSingle(packet, 16, frame.X);
            RatMazeWire.WriteSingle(packet, 20, frame.Y);
            packet[24] = 6; packet[25] = RatMazeWire.EnvironmentKind;
            packet[26] = frame.InExit ? (byte)1 : (byte)0;
            RatMazeWire.WriteSingle(packet, 28, frame.FootOffsetX);
            RatMazeWire.WriteSingle(packet, 32, frame.FootOffsetY);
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
