using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class PlayerRageFaceWire
    {
        internal const byte StateMessage = 0x28, EventMessage = 0x29;
        internal const int ItemId = 353, HeaderSize = 20, StateSize = 96;
        internal const byte Alive = 1, Visible = 2, FlipX = 4, FlipY = 8, Perpendicular = 16, Attached = 32, Playing = 64;

        internal struct Frame
        {
            internal byte Slot, Flags, Layer;
            internal ushort Sprite, Clip, AnimationFrame;
            internal uint Instance, Sequence, SourceTick;
            internal int SortingLayer, SortingOrder;
            internal Vector3 Position, Euler, Scale, SpriteScale;
            internal float Height, Depth;
            internal Color32 Color;
        }

        internal static byte[] Encode(Frame frame, byte revision, bool lifecycle)
        {
            byte[] packet = new byte[(frame.Flags & Alive) != 0 ? StateSize : HeaderSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = lifecycle ? EventMessage : StateMessage;
            packet[5] = frame.Slot; packet[6] = revision; packet[7] = frame.Flags;
            ProjectileWire.WriteUInt32(packet, 8, frame.Sequence);
            ProjectileWire.WriteUInt32(packet, 12, frame.SourceTick);
            ProjectileWire.WriteUInt32(packet, 16, frame.Instance);
            if (packet.Length == HeaderSize) return packet;
            ProjectileWire.WriteUInt16(packet, 20, frame.Sprite); packet[22] = frame.Layer;
            ProjectileWire.WriteUInt32(packet, 24, unchecked((uint)frame.SortingLayer));
            ProjectileWire.WriteUInt32(packet, 28, unchecked((uint)frame.SortingOrder));
            PutVector(packet, 32, frame.Position); PutVector(packet, 44, frame.Euler);
            PutVector(packet, 56, frame.Scale); PutVector(packet, 68, frame.SpriteScale);
            ProjectileWire.WriteSingle(packet, 80, frame.Height);
            packet[84] = frame.Color.r; packet[85] = frame.Color.g; packet[86] = frame.Color.b; packet[87] = frame.Color.a;
            ProjectileWire.WriteSingle(packet, 88, frame.Depth);
            ProjectileWire.WriteUInt16(packet, 92, frame.Clip);
            ProjectileWire.WriteUInt16(packet, 94, frame.AnimationFrame);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            if (packet == null || packet.Length < HeaderSize || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || (packet[4] != StateMessage && packet[4] != EventMessage) || packet[5] > 3 || packet[6] != revision
                || (packet[7] & ~127) != 0 || BitConverter.ToUInt32(packet, 16) == 0) return false;
            if ((packet[7] & Alive) == 0) return packet.Length == HeaderSize && packet[7] == 0;
            if (packet.Length != StateSize || packet[22] > 31 || packet[23] != 0) return false;
            ushort sprite = BitConverter.ToUInt16(packet, 20), clip = BitConverter.ToUInt16(packet, 92);
            ushort animationFrame = BitConverter.ToUInt16(packet, 94);
            if (sprite < 190 || sprite > 205 || (clip != ushort.MaxValue && clip != 25 && clip != 26)
                || (clip == 25 && animationFrame >= 11) || (clip == 26 && animationFrame >= 5)
                || (clip == ushort.MaxValue && animationFrame != 0)) return false;
            for (int offset = 32; offset <= 80; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            float depth = BitConverter.ToSingle(packet, 88);
            return !float.IsNaN(depth) && !float.IsInfinity(depth);
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Flags = packet[7], Sequence = BitConverter.ToUInt32(packet, 8),
                SourceTick = BitConverter.ToUInt32(packet, 12), Instance = BitConverter.ToUInt32(packet, 16) };
            if ((frame.Flags & Alive) == 0) return frame;
            frame.Sprite = BitConverter.ToUInt16(packet, 20); frame.Layer = packet[22];
            frame.SortingLayer = BitConverter.ToInt32(packet, 24); frame.SortingOrder = BitConverter.ToInt32(packet, 28);
            frame.Position = ReadVector(packet, 32); frame.Euler = ReadVector(packet, 44);
            frame.Scale = ReadVector(packet, 56); frame.SpriteScale = ReadVector(packet, 68);
            frame.Height = BitConverter.ToSingle(packet, 80); frame.Depth = BitConverter.ToSingle(packet, 88);
            frame.Color = new Color32(packet[84], packet[85], packet[86], packet[87]);
            frame.Clip = BitConverter.ToUInt16(packet, 92); frame.AnimationFrame = BitConverter.ToUInt16(packet, 94);
            return frame;
        }

        private static void PutVector(byte[] packet, int offset, Vector3 value)
        {
            ProjectileWire.WriteSingle(packet, offset, value.x);
            ProjectileWire.WriteSingle(packet, offset + 4, value.y);
            ProjectileWire.WriteSingle(packet, offset + 8, value.z);
        }

        private static Vector3 ReadVector(byte[] packet, int offset)
        { return new Vector3(BitConverter.ToSingle(packet, offset), BitConverter.ToSingle(packet, offset + 4), BitConverter.ToSingle(packet, offset + 8)); }
    }
}
