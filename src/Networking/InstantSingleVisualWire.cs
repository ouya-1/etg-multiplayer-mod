using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class InstantSingleVisualWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct VisualBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint bits;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;
        }

        private static void VisualWrite32(byte[] packet, int offset, uint value)
        {
            VisualBytes bytes = default(VisualBytes);
            bytes.bits = value;
            packet[offset] = bytes.b0;
            packet[offset + 1] = bytes.b1;
            packet[offset + 2] = bytes.b2;
            packet[offset + 3] = bytes.b3;
        }

        internal const byte Message = 0x36;
        internal const byte White = 1, Friction = 2, Freeze = 4;
        internal const byte IgnorePools = 1, FlipX = 2, FlipY = 4, Perpendicular = 8;
        internal const int HeaderSize = 20, CallSize = 28, PoseSize = 60;
        internal const int MaxCalls = 4, MaxPoses = 16;

        internal struct Call
        {
            internal byte Kind, Options;
            internal float Duration, Hold;
            internal Color Color;
        }

        internal struct Pose
        {
            internal byte Flags;
            internal Vector3 Position, Scale, SpriteScale;
            internal Quaternion Rotation;
            internal float Height;
        }

        internal sealed class Frame
        {
            internal byte Slot;
            internal uint Sequence;
            internal int GunId;
            internal Call[] Calls;
            internal Pose[] Poses;
        }

        internal static byte[] Build(Frame frame, byte revision)
        {
            byte[] packet = new byte[HeaderSize + frame.Calls.Length * CallSize + frame.Poses.Length * PoseSize];
            VisualWrite32(packet, 0, unchecked((uint)WireProtocol.Magic));
            packet[4] = Message;
            packet[5] = frame.Slot;
            packet[7] = revision;
            VisualWrite32(packet, 8, frame.Sequence);
            VisualWrite32(packet, 12, unchecked((uint)frame.GunId));
            packet[16] = (byte)frame.Calls.Length;
            packet[17] = (byte)frame.Poses.Length;
            int offset = HeaderSize;
            foreach (Call call in frame.Calls)
            {
                packet[6] |= call.Kind;
                packet[offset] = call.Kind;
                packet[offset + 1] = call.Options;
                float[] values = { call.Duration, call.Hold, call.Color.r, call.Color.g, call.Color.b, call.Color.a };
                for (int index = 0; index < values.Length; index++)
                    ProjectileWire.WriteSingle(packet, offset + 4 + index * 4, values[index]);
                offset += CallSize;
            }
            foreach (Pose pose in frame.Poses)
            {
                packet[offset] = pose.Flags;
                float[] values = { pose.Position.x, pose.Position.y, pose.Position.z,
                    pose.Rotation.x, pose.Rotation.y, pose.Rotation.z, pose.Rotation.w,
                    pose.Scale.x, pose.Scale.y, pose.Scale.z,
                    pose.SpriteScale.x, pose.SpriteScale.y, pose.SpriteScale.z, pose.Height };
                for (int index = 0; index < values.Length; index++)
                    ProjectileWire.WriteSingle(packet, offset + 4 + index * 4, values[index]);
                offset += PoseSize;
            }
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] > 3 || (packet[start + 6] & ~7) != 0 || packet[start + 7] != revision
                || BitConverter.ToUInt32(packet, start + 8) == 0 || BitConverter.ToInt32(packet, start + 12) < 0
                || packet[start + 16] > MaxCalls || packet[start + 17] > MaxPoses || packet[start + 18] != 0 || packet[start + 19] != 0
                || packet[start + 16] + packet[start + 17] == 0
                || packetLength != HeaderSize + packet[start + 16] * CallSize + packet[start + 17] * PoseSize) return false;
            byte flags = 0;
            int offset = HeaderSize;
            for (int index = 0; index < packet[start + 16]; index++, offset += CallSize)
            {
                byte kind = packet[start + offset], options = packet[start + offset + 1];
                if ((kind != White && kind != Friction && kind != Freeze)
                    || options > (kind == White ? 1 : kind == Friction ? 3 : 0)
                    || packet[start + offset + 2] != 0 || packet[start + offset + 3] != 0) return false;
                for (int scalar = 4; scalar < CallSize; scalar += 4)
                {
                    float value = BitConverter.ToSingle(packet, start + offset + scalar);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
                if (BitConverter.ToSingle(packet, start + offset + 4) < 0f) return false;
                flags |= kind;
            }
            if (packet[start + 6] != flags) return false;
            for (int index = 0; index < packet[start + 17]; index++, offset += PoseSize)
            {
                if ((packet[start + offset] & ~15) != 0 || packet[start + offset + 1] != 0
                    || packet[start + offset + 2] != 0 || packet[start + offset + 3] != 0) return false;
                for (int scalar = 4; scalar < PoseSize; scalar += 4)
                {
                    float value = BitConverter.ToSingle(packet, start + offset + scalar);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Sequence = BitConverter.ToUInt32(packet, 8),
                GunId = BitConverter.ToInt32(packet, 12), Calls = new Call[packet[16]], Poses = new Pose[packet[17]] };
            int offset = HeaderSize;
            for (int index = 0; index < frame.Calls.Length; index++, offset += CallSize)
                frame.Calls[index] = new Call { Kind = packet[offset], Options = packet[offset + 1],
                    Duration = BitConverter.ToSingle(packet, offset + 4), Hold = BitConverter.ToSingle(packet, offset + 8),
                    Color = new Color(BitConverter.ToSingle(packet, offset + 12), BitConverter.ToSingle(packet, offset + 16),
                        BitConverter.ToSingle(packet, offset + 20), BitConverter.ToSingle(packet, offset + 24)) };
            for (int index = 0; index < frame.Poses.Length; index++, offset += PoseSize)
                frame.Poses[index] = new Pose { Flags = packet[offset], Position = ReadVector(packet, offset + 4),
                    Rotation = new Quaternion(BitConverter.ToSingle(packet, offset + 16), BitConverter.ToSingle(packet, offset + 20),
                        BitConverter.ToSingle(packet, offset + 24), BitConverter.ToSingle(packet, offset + 28)),
                    Scale = ReadVector(packet, offset + 32), SpriteScale = ReadVector(packet, offset + 44),
                    Height = BitConverter.ToSingle(packet, offset + 56) };
            return frame;
        }

        private static Vector3 ReadVector(byte[] packet, int offset)
        {
            return new Vector3(BitConverter.ToSingle(packet, offset), BitConverter.ToSingle(packet, offset + 4),
                BitConverter.ToSingle(packet, offset + 8));
        }
    }
}
