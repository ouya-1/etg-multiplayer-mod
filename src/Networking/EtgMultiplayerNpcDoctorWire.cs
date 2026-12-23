using System;
using System.Runtime.InteropServices;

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
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal uint Sequence;
            [FieldOffset(0)] internal int Sprite;
            [FieldOffset(0)] internal float Value;
            [FieldOffset(0)] internal ushort Idle;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write2(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            internal void Write4(byte[] packet, int offset)
            {
                Write2(packet, offset);
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal const byte Message = 0x6B;
        internal const int Header = 24, VisualSize = 29, Size = Header + 5 * VisualSize;

        internal static byte[] Write(NpcDoctorFrame frame, byte revision, bool replay = false)
        {
            byte[] packet = new byte[Size];
            NativeBytes bytes = new NativeBytes();
            bytes.Sequence = unchecked((uint)WireProtocol.Magic); bytes.Write4(packet, 0);
            packet[4] = Message; packet[5] = frame.Slot;
            packet[6] = (byte)((byte)frame.Phase | (replay ? 4 : 0)); packet[7] = revision;
            bytes.Sequence = frame.Sequence; bytes.Write4(packet, 8);
            bytes.Value = frame.X; bytes.Write4(packet, 12);
            bytes.Value = frame.Y; bytes.Write4(packet, 16);
            bytes.Idle = frame.GreetIdle; bytes.Write2(packet, 20);
            bytes.Idle = frame.SmashIdle; bytes.Write2(packet, 22);
            for (int index = 0; index < frame.Visuals.Length; index++)
            {
                NpcDoctorVisual visual = frame.Visuals[index];
                int offset = Header + index * VisualSize;
                // Match Array.Copy's destination check for excess visuals.
                if (offset > packet.Length - 4) throw new ArgumentException("Destination array was not long enough.", "destinationArray");
                bytes.Sprite = visual.Sprite; bytes.Write4(packet, offset);
                packet[offset + 4] = visual.Flags;
                bytes.Value = visual.X; bytes.Write4(packet, offset + 5);
                bytes.Value = visual.Y; bytes.Write4(packet, offset + 9);
                bytes.Value = visual.Z; bytes.Write4(packet, offset + 13);
                bytes.Value = visual.Height; bytes.Write4(packet, offset + 17);
                bytes.Value = visual.ScaleX; bytes.Write4(packet, offset + 21);
                bytes.Value = visual.ScaleY; bytes.Write4(packet, offset + 25);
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
