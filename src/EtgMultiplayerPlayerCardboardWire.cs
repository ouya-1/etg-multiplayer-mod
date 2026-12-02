using System;

namespace EtgMultiplayer
{
    internal static class PlayerCardboardWire
    {
        internal const byte Message = 0x66;
        internal const int ItemId = 216, HeaderSize = 16, RecordSize = 70, MaxRecords = 16;
        internal const ushort NoClip = ushort.MaxValue;
        internal const byte Visible = 1, FlipX = 2, FlipY = 4, Perpendicular = 8, Attached = 16;

        internal struct State
        {
            internal uint Instance, Color;
            internal byte Flags, Layer;
            internal ushort Clip, AnimationFrame, Sprite, Material;
            internal int SortingLayer, SortingOrder;
            internal float X, Y, Z, Rotation, ScaleX, ScaleY, ScaleZ, Height;
            internal float SpriteScaleX, SpriteScaleY, SpriteScaleZ;
        }

        internal struct Frame
        {
            internal byte Slot;
            internal uint Sequence, SourceTick;
            internal State[] Boxes;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] data = new byte[HeaderSize + frame.Boxes.Length * RecordSize];
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = frame.Slot;
            data[6] = (byte)frame.Boxes.Length;
            data[7] = revision;
            ProjectileWire.WriteUInt32(data, 8, frame.Sequence);
            ProjectileWire.WriteUInt32(data, 12, frame.SourceTick);
            for (int index = 0; index < frame.Boxes.Length; index++)
            {
                State box = frame.Boxes[index];
                int offset = HeaderSize + index * RecordSize;
                ProjectileWire.WriteUInt32(data, offset, box.Instance);
                data[offset + 4] = box.Flags;
                ProjectileWire.WriteUInt16(data, offset + 5, box.Clip);
                ProjectileWire.WriteUInt16(data, offset + 7, box.AnimationFrame);
                ProjectileWire.WriteUInt16(data, offset + 9, box.Sprite);
                data[offset + 11] = box.Layer;
                ProjectileWire.WriteUInt32(data, offset + 12, box.Color);
                ProjectileWire.WriteUInt32(data, offset + 16, unchecked((uint)box.SortingLayer));
                ProjectileWire.WriteUInt32(data, offset + 20, unchecked((uint)box.SortingOrder));
                ProjectileWire.WriteSingle(data, offset + 24, box.X);
                ProjectileWire.WriteSingle(data, offset + 28, box.Y);
                ProjectileWire.WriteSingle(data, offset + 32, box.Z);
                ProjectileWire.WriteSingle(data, offset + 36, box.Rotation);
                ProjectileWire.WriteSingle(data, offset + 40, box.ScaleX);
                ProjectileWire.WriteSingle(data, offset + 44, box.ScaleY);
                ProjectileWire.WriteSingle(data, offset + 48, box.ScaleZ);
                ProjectileWire.WriteSingle(data, offset + 52, box.Height);
                ProjectileWire.WriteSingle(data, offset + 56, box.SpriteScaleX);
                ProjectileWire.WriteSingle(data, offset + 60, box.SpriteScaleY);
                ProjectileWire.WriteSingle(data, offset + 64, box.SpriteScaleZ);
                ProjectileWire.WriteUInt16(data, offset + 68, box.Material);
            }
            return data;
        }

        internal static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int start, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize || BitConverter.ToUInt32(data, start) != WireProtocol.Magic
                || data[start + 4] != Message || data[start + 5] > 3 || data[start + 7] != revision
                || BitConverter.ToUInt32(data, start + 8) == 0 || data[start + 6] > MaxRecords
                || packetLength != HeaderSize + data[start + 6] * RecordSize) return false;
            for (int index = 0; index < data[start + 6]; index++)
            {
                int offset = HeaderSize + index * RecordSize;
                uint instance = BitConverter.ToUInt32(data, start + offset);
                if (instance == 0 || (data[start + offset + 4] & ~31) != 0 || data[start + offset + 11] > 31) return false;
                for (int previous = 0; previous < index; previous++)
                    if (BitConverter.ToUInt32(data, start + HeaderSize + previous * RecordSize) == instance) return false;
                for (int field = 24; field < 68; field += 4)
                {
                    float value = BitConverter.ToSingle(data, start + offset + field);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] data)
        {
            Frame frame = new Frame { Slot = data[5], Sequence = BitConverter.ToUInt32(data, 8),
                SourceTick = BitConverter.ToUInt32(data, 12), Boxes = new State[data[6]] };
            for (int index = 0; index < frame.Boxes.Length; index++)
            {
                int offset = HeaderSize + index * RecordSize;
                frame.Boxes[index] = new State {
                    Instance = BitConverter.ToUInt32(data, offset), Flags = data[offset + 4],
                    Clip = BitConverter.ToUInt16(data, offset + 5), AnimationFrame = BitConverter.ToUInt16(data, offset + 7),
                    Sprite = BitConverter.ToUInt16(data, offset + 9), Layer = data[offset + 11],
                    Color = BitConverter.ToUInt32(data, offset + 12), SortingLayer = BitConverter.ToInt32(data, offset + 16),
                    SortingOrder = BitConverter.ToInt32(data, offset + 20), X = BitConverter.ToSingle(data, offset + 24),
                    Y = BitConverter.ToSingle(data, offset + 28), Z = BitConverter.ToSingle(data, offset + 32),
                    Rotation = BitConverter.ToSingle(data, offset + 36), ScaleX = BitConverter.ToSingle(data, offset + 40),
                    ScaleY = BitConverter.ToSingle(data, offset + 44), ScaleZ = BitConverter.ToSingle(data, offset + 48),
                    Height = BitConverter.ToSingle(data, offset + 52), SpriteScaleX = BitConverter.ToSingle(data, offset + 56),
                    SpriteScaleY = BitConverter.ToSingle(data, offset + 60), SpriteScaleZ = BitConverter.ToSingle(data, offset + 64),
                    Material = BitConverter.ToUInt16(data, offset + 68)
                };
            }
            return frame;
        }
    }
}
