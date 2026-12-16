using System;

namespace EtgMultiplayer
{
    internal static class PlayerCheeseWire
    {
        internal const byte Message = 0x65;
        internal const int ItemId = 662;
        internal const int HeaderSize = 20, StateSize = 85;
        internal const ushort NoClip = ushort.MaxValue;
        internal const byte Visible = 1, FlipX = 2, FlipY = 4, Perpendicular = 8;

        internal struct Frame
        {
            internal byte Slot, Flags, Layer;
            internal uint Sequence, Instance, SourceTick, Color;
            internal ushort Clip, AnimationFrame, Sprite, Material;
            internal int SortingLayer, SortingOrder;
            internal float X, Y, Z, Rotation, ScaleX, ScaleY, ScaleZ, Height;
            internal float SpriteScaleX, SpriteScaleY, SpriteScaleZ;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] data = new byte[frame.Instance == 0 ? HeaderSize : StateSize];
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = frame.Slot;
            data[6] = frame.Flags;
            data[7] = revision;
            ProjectileWire.WriteUInt32(data, 8, frame.Sequence);
            ProjectileWire.WriteUInt32(data, 12, frame.Instance);
            ProjectileWire.WriteUInt32(data, 16, frame.SourceTick);
            if (frame.Instance == 0) return data;
            ProjectileWire.WriteUInt16(data, 20, frame.Clip);
            ProjectileWire.WriteUInt16(data, 22, frame.AnimationFrame);
            ProjectileWire.WriteUInt16(data, 24, frame.Sprite);
            data[26] = frame.Layer;
            ProjectileWire.WriteUInt32(data, 27, frame.Color);
            ProjectileWire.WriteUInt32(data, 31, unchecked((uint)frame.SortingLayer));
            ProjectileWire.WriteUInt32(data, 35, unchecked((uint)frame.SortingOrder));
            ProjectileWire.WriteSingle(data, 39, frame.X);
            ProjectileWire.WriteSingle(data, 43, frame.Y);
            ProjectileWire.WriteSingle(data, 47, frame.Z);
            ProjectileWire.WriteSingle(data, 51, frame.Rotation);
            ProjectileWire.WriteSingle(data, 55, frame.ScaleX);
            ProjectileWire.WriteSingle(data, 59, frame.ScaleY);
            ProjectileWire.WriteSingle(data, 63, frame.ScaleZ);
            ProjectileWire.WriteSingle(data, 67, frame.Height);
            ProjectileWire.WriteSingle(data, 71, frame.SpriteScaleX);
            ProjectileWire.WriteSingle(data, 75, frame.SpriteScaleY);
            ProjectileWire.WriteSingle(data, 79, frame.SpriteScaleZ);
            ProjectileWire.WriteUInt16(data, 83, frame.Material);
            return data;
        }

        internal static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int start, int packetLength, byte revision)
        {
            if (data == null || (packetLength != HeaderSize && packetLength != StateSize)
                || BitConverter.ToUInt32(data, start) != WireProtocol.Magic || data[start + 4] != Message
                || data[start + 5] > 3 || data[start + 7] != revision || BitConverter.ToUInt32(data, start + 8) == 0) return false;
            if (BitConverter.ToUInt32(data, start + 12) == 0) return packetLength == HeaderSize && data[start + 6] == 0;
            if (packetLength != StateSize || (data[start + 6] & ~15) != 0 || data[start + 26] > 31) return false;
            for (int offset = 39; offset < 83; offset += 4)
            {
                float value = BitConverter.ToSingle(data, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] data)
        {
            Frame frame = new Frame {
                Slot = data[5], Flags = data[6], Sequence = BitConverter.ToUInt32(data, 8),
                Instance = BitConverter.ToUInt32(data, 12), SourceTick = BitConverter.ToUInt32(data, 16)
            };
            if (frame.Instance == 0) return frame;
            frame.Clip = BitConverter.ToUInt16(data, 20);
            frame.AnimationFrame = BitConverter.ToUInt16(data, 22);
            frame.Sprite = BitConverter.ToUInt16(data, 24);
            frame.Layer = data[26];
            frame.Color = BitConverter.ToUInt32(data, 27);
            frame.SortingLayer = BitConverter.ToInt32(data, 31);
            frame.SortingOrder = BitConverter.ToInt32(data, 35);
            frame.X = BitConverter.ToSingle(data, 39);
            frame.Y = BitConverter.ToSingle(data, 43);
            frame.Z = BitConverter.ToSingle(data, 47);
            frame.Rotation = BitConverter.ToSingle(data, 51);
            frame.ScaleX = BitConverter.ToSingle(data, 55);
            frame.ScaleY = BitConverter.ToSingle(data, 59);
            frame.ScaleZ = BitConverter.ToSingle(data, 63);
            frame.Height = BitConverter.ToSingle(data, 67);
            frame.SpriteScaleX = BitConverter.ToSingle(data, 71);
            frame.SpriteScaleY = BitConverter.ToSingle(data, 75);
            frame.SpriteScaleZ = BitConverter.ToSingle(data, 79);
            frame.Material = BitConverter.ToUInt16(data, 83);
            return frame;
        }
    }
}
