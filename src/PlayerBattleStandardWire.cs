using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class PlayerBattleStandardWire
    {
        internal const int ItemId = 529, HeaderSize = 20, StateSize = 92;
        internal const byte Message = 0x26;
        internal const byte Present = 1, Visible = 2, FlipX = 4, FlipY = 8, Perpendicular = 16, Attached = 32;
        internal const ushort FrontSprite = 34, BackSprite = 60;

        internal struct Frame
        {
            internal byte Slot, Flags, Layer;
            internal ushort Sprite;
            internal uint Sequence, SourceTick, Instance;
            internal int SortingLayer, SortingOrder;
            internal Vector3 Position, Euler, Scale, SpriteScale;
            internal float Height, Depth;
            internal Color32 Color;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] packet = new byte[(frame.Flags & Present) != 0 ? StateSize : HeaderSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message; packet[5] = frame.Slot; packet[6] = revision; packet[7] = frame.Flags;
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
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            if (packet == null || packet.Length < HeaderSize || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] > 3 || packet[6] != revision || (packet[7] & ~63) != 0) return false;
            if ((packet[7] & Present) == 0)
                return packet.Length == HeaderSize && packet[7] == 0 && BitConverter.ToUInt32(packet, 16) == 0;
            if (packet.Length != StateSize || BitConverter.ToUInt32(packet, 16) == 0 || packet[22] > 31 || packet[23] != 0) return false;
            ushort sprite = BitConverter.ToUInt16(packet, 20);
            if (sprite != FrontSprite && sprite != BackSprite) return false;
            for (int offset = 32; offset <= 80; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            float depth = BitConverter.ToSingle(packet, 88);
            if (float.IsNaN(depth) || float.IsInfinity(depth)) return false;
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Flags = packet[7], Sequence = BitConverter.ToUInt32(packet, 8),
                SourceTick = BitConverter.ToUInt32(packet, 12), Instance = BitConverter.ToUInt32(packet, 16) };
            if ((frame.Flags & Present) == 0) return frame;
            frame.Sprite = BitConverter.ToUInt16(packet, 20); frame.Layer = packet[22];
            frame.SortingLayer = BitConverter.ToInt32(packet, 24); frame.SortingOrder = BitConverter.ToInt32(packet, 28);
            frame.Position = ReadVector(packet, 32); frame.Euler = ReadVector(packet, 44);
            frame.Scale = ReadVector(packet, 56); frame.SpriteScale = ReadVector(packet, 68);
            frame.Height = BitConverter.ToSingle(packet, 80);
            frame.Color = new Color32(packet[84], packet[85], packet[86], packet[87]);
            frame.Depth = BitConverter.ToSingle(packet, 88);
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
