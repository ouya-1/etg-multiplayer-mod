using System;

namespace EtgMultiplayer
{
    internal enum NpcDoctorPhase : byte { Active, Complete, Interrupted }

    internal struct NpcDoctorVisual
    {
        internal int Sprite;
        internal byte Flags;
        internal float X, Y, Z, Height, ScaleX, ScaleY;
    }

    internal sealed class NpcDoctorFrame
    {
        internal byte Slot;
        internal uint Sequence;
        internal NpcDoctorPhase Phase;
        internal bool Replay;
        internal float X, Y;
        internal ushort GreetIdle, SmashIdle;
        internal NpcDoctorVisual[] Visuals = new NpcDoctorVisual[5];
    }

    internal static class NpcDoctorWire
    {
        internal const byte Message = 0x6B;
        internal const int Header = 24, VisualSize = 29, Size = Header + 5 * VisualSize;

        internal static byte[] Write(NpcDoctorFrame frame, byte revision, bool replay = false)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message; packet[5] = frame.Slot;
            packet[6] = (byte)((byte)frame.Phase | (replay ? 4 : 0)); packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(frame.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(frame.X), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(frame.Y), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(frame.GreetIdle), 0, packet, 20, 2);
            Array.Copy(BitConverter.GetBytes(frame.SmashIdle), 0, packet, 22, 2);
            for (int index = 0; index < frame.Visuals.Length; index++)
            {
                NpcDoctorVisual visual = frame.Visuals[index];
                int offset = Header + index * VisualSize;
                Array.Copy(BitConverter.GetBytes(visual.Sprite), 0, packet, offset, 4);
                packet[offset + 4] = visual.Flags;
                Array.Copy(BitConverter.GetBytes(visual.X), 0, packet, offset + 5, 4);
                Array.Copy(BitConverter.GetBytes(visual.Y), 0, packet, offset + 9, 4);
                Array.Copy(BitConverter.GetBytes(visual.Z), 0, packet, offset + 13, 4);
                Array.Copy(BitConverter.GetBytes(visual.Height), 0, packet, offset + 17, 4);
                Array.Copy(BitConverter.GetBytes(visual.ScaleX), 0, packet, offset + 21, 4);
                Array.Copy(BitConverter.GetBytes(visual.ScaleY), 0, packet, offset + 25, 4);
            }
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength != Size || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] > 3 || packet[start + 6] > 6 || (packet[start + 6] & 3) == 3 || packet[start + 7] != revision
                || BitConverter.ToUInt32(packet, start + 8) == 0) return false;
            for (int offset = 12; offset < 20; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            for (int index = 0; index < 5; index++)
            {
                int offset = Header + index * VisualSize;
                if (BitConverter.ToInt32(packet, start + offset) < 0 || packet[start + offset + 4] > 7) return false;
                for (int field = 0; field < 6; field++)
                {
                    float value = BitConverter.ToSingle(packet, start + offset + 5 + field * 4);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
            }
            return true;
        }

        internal static NpcDoctorFrame Read(byte[] packet)
        {
            NpcDoctorFrame frame = new NpcDoctorFrame { Slot = packet[5], Phase = (NpcDoctorPhase)(packet[6] & 3), Replay = (packet[6] & 4) != 0,
                Sequence = BitConverter.ToUInt32(packet, 8), X = BitConverter.ToSingle(packet, 12),
                Y = BitConverter.ToSingle(packet, 16), GreetIdle = BitConverter.ToUInt16(packet, 20), SmashIdle = BitConverter.ToUInt16(packet, 22) };
            for (int index = 0; index < frame.Visuals.Length; index++)
            {
                int offset = Header + index * VisualSize;
                frame.Visuals[index] = new NpcDoctorVisual { Sprite = BitConverter.ToInt32(packet, offset),
                    Flags = packet[offset + 4], X = BitConverter.ToSingle(packet, offset + 5),
                    Y = BitConverter.ToSingle(packet, offset + 9), Z = BitConverter.ToSingle(packet, offset + 13),
                    Height = BitConverter.ToSingle(packet, offset + 17), ScaleX = BitConverter.ToSingle(packet, offset + 21),
                    ScaleY = BitConverter.ToSingle(packet, offset + 25) };
            }
            return frame;
        }
    }
}
