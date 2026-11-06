using System;

namespace EtgMultiplayer
{
    public enum DrillRoomOperation : byte
    {
        Duplicate = 1,
        Fallback = 2,
        Expand = 3,
        Shrink = 4
    }

    public struct DrillRoomEvent
    {
        public DrillRoomOperation Operation;
        public uint Sequence;
        public int SourceX, SourceY, TargetX, TargetY, Width, Height;
    }

    public static class DrillRoomWire
    {
        public const byte Message = 0xF8;
        public const int Size = 36;

        public static byte[] Build(DrillRoomEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = (byte)value.Operation;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.SourceX), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.SourceY), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.TargetX), 0, packet, 20, 4);
            Array.Copy(BitConverter.GetBytes(value.TargetY), 0, packet, 24, 4);
            Array.Copy(BitConverter.GetBytes(value.Width), 0, packet, 28, 4);
            Array.Copy(BitConverter.GetBytes(value.Height), 0, packet, 32, 4);
            return packet;
        }

        public static bool Valid(byte[] packet, byte revision)
        {
            if (packet == null || packet.Length != Size || packet[4] != Message
                || packet[6] != 0 || packet[7] != revision
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic) return false;
            DrillRoomEvent value = Read(packet);
            return value.Operation >= DrillRoomOperation.Duplicate && value.Operation <= DrillRoomOperation.Shrink
                && value.Sequence != 0 && value.SourceX >= 0 && value.SourceY >= 0
                && value.TargetX >= 0 && value.TargetY >= 0
                && value.SourceX <= short.MaxValue && value.SourceY <= short.MaxValue
                && value.TargetX <= short.MaxValue && value.TargetY <= short.MaxValue
                && value.Width > 0 && value.Width <= 1024 && value.Height > 0 && value.Height <= 1024;
        }

        public static DrillRoomEvent Read(byte[] packet)
        {
            return new DrillRoomEvent {
                Operation = (DrillRoomOperation)packet[5], Sequence = BitConverter.ToUInt32(packet, 8),
                SourceX = BitConverter.ToInt32(packet, 12), SourceY = BitConverter.ToInt32(packet, 16),
                TargetX = BitConverter.ToInt32(packet, 20), TargetY = BitConverter.ToInt32(packet, 24),
                Width = BitConverter.ToInt32(packet, 28), Height = BitConverter.ToInt32(packet, 32)
            };
        }
    }
}
