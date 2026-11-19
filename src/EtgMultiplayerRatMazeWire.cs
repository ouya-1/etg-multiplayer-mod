using System;

namespace EtgMultiplayer
{
    internal struct RatMazeFrame
    {
        internal uint Sequence;
        internal int Room;
        internal byte Step, LivingRoom, Errors;
        internal bool Entered, Active, Move, Occlusion;
        internal float X, Y, FootOffsetX, FootOffsetY;

        internal bool SameProgress(RatMazeFrame other)
        {
            return Step == other.Step && LivingRoom == other.LivingRoom && Errors == other.Errors
                && Entered == other.Entered && Active == other.Active;
        }
    }

    internal static class RatMazeWire
    {
        internal const byte EnvironmentKind = 20;
        internal const int Size = 40;

        internal static byte[] Write(RatMazeFrame frame, uint magic, byte revision)
        {
            byte[] packet = new byte[Size];
            BitConverter.GetBytes(magic).CopyTo(packet, 0);
            packet[4] = 0x7D;
            packet[7] = revision;
            BitConverter.GetBytes(frame.Room).CopyTo(packet, 8);
            BitConverter.GetBytes(frame.Sequence).CopyTo(packet, 12);
            BitConverter.GetBytes(frame.X).CopyTo(packet, 16);
            BitConverter.GetBytes(frame.Y).CopyTo(packet, 20);
            packet[24] = 5;
            packet[25] = EnvironmentKind;
            packet[26] = frame.Step;
            packet[27] = frame.LivingRoom;
            packet[28] = frame.Errors;
            packet[29] = (byte)((frame.Entered ? 1 : 0) | (frame.Active ? 2 : 0)
                | (frame.Move ? 4 : 0) | (frame.Occlusion ? 8 : 0));
            BitConverter.GetBytes(frame.FootOffsetX).CopyTo(packet, 32);
            BitConverter.GetBytes(frame.FootOffsetY).CopyTo(packet, 36);
            return packet;
        }

        internal static bool TryRead(byte[] packet, uint magic, byte revision, out RatMazeFrame frame)
        {
            frame = new RatMazeFrame();
            if (packet == null || packet.Length != Size || BitConverter.ToUInt32(packet, 0) != magic
                || packet[4] != 0x7D || packet[5] != 0 || packet[6] != 0 || packet[7] != revision
                || packet[24] != 5 || packet[25] != EnvironmentKind || packet[26] > 5
                || packet[27] > 7 || packet[28] > 2 || packet[29] > 15 || packet[30] != 0
                || packet[31] != 0 || BitConverter.ToUInt32(packet, 12) == 0) return false;
            frame = new RatMazeFrame {
                Room = BitConverter.ToInt32(packet, 8), Sequence = BitConverter.ToUInt32(packet, 12),
                X = BitConverter.ToSingle(packet, 16), Y = BitConverter.ToSingle(packet, 20),
                Step = packet[26], LivingRoom = packet[27], Errors = packet[28],
                Entered = (packet[29] & 1) != 0, Active = (packet[29] & 2) != 0, Move = (packet[29] & 4) != 0,
                Occlusion = (packet[29] & 8) != 0,
                FootOffsetX = BitConverter.ToSingle(packet, 32), FootOffsetY = BitConverter.ToSingle(packet, 36)
            };
            return !float.IsNaN(frame.X) && !float.IsInfinity(frame.X)
                && !float.IsNaN(frame.Y) && !float.IsInfinity(frame.Y)
                && !float.IsNaN(frame.FootOffsetX) && !float.IsInfinity(frame.FootOffsetX)
                && !float.IsNaN(frame.FootOffsetY) && !float.IsInfinity(frame.FootOffsetY);
        }
    }
}
