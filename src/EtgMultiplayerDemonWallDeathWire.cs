using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace EtgMultiplayer
{
    // Fixed authored part order; one complete frame fits the common world envelope.
    // Material keys must be resolved from authored resources, never GetInstanceID().
    public static class DemonWallDeathWire
    {
        public const byte Message = 0xBE;
        public const int HeaderSize = 16, RecordSize = 92, PartCount = 7;
        public const int FrameSize = HeaderSize + PartCount * RecordSize;

        public struct Part
        {
            public bool Present, Visible, FlipX, FlipY, Perpendicular;
            public uint MaterialKey;
            public int SpriteId, Layer, SortingLayer, SortingOrder;
            public Vector3 Position, TransformScale, SpriteScale;
            public Quaternion Rotation;
            public Color Color;
            public float Height;
        }

        public sealed class Frame
        {
            public ushort Enemy;
            public uint Sequence;
            public bool Ended;
            public Part[] Parts;
        }

        // Copies the borrowed sample. The resource resolver is a separate admission
        // boundary: returning zero rejects an unrepresented material, not a fallback.
        public static bool Capture(ushort enemy, uint sequence, DemonWallDeathSampler.Frame sample,
            Func<int, DemonWallDeathSampler.SpriteState, uint> materialKey, out Frame frame)
        {
            frame = null;
            if (sample == null || sequence == 0 || !Finite(sample.SampledAt) || sample.SampledAt < 0
                || sample.Parts.Length != PartCount) return false;
            var parts = sample.Ended ? null : new Part[PartCount];
            for (int i = 0; i < PartCount; i++)
            {
                var source = sample.Parts[i];
                if (sample.Ended && (source.Present || source.Visible)) return false;
                if (sample.Ended) continue;
                if (!source.Present)
                {
                    if (source.Visible) return false;
                    continue;
                }
                if (materialKey == null || source.Collection == null || source.Material == null
                    || source.Collection.name != (i == (int)DemonWallDeathSampler.Part.Shadow
                        ? DemonWallDeathSampler.ShadowCollectionName : DemonWallDeathSampler.CollectionName)) return false;
                var part = new Part {
                    Present = true, Visible = source.Visible, FlipX = source.FlipX,
                    FlipY = source.FlipY, Perpendicular = source.Perpendicular,
                    MaterialKey = materialKey(i, source), SpriteId = source.SpriteId,
                    Layer = source.Layer, SortingLayer = source.SortingLayer, SortingOrder = source.SortingOrder,
                    Position = source.Position, Rotation = source.Rotation, TransformScale = source.TransformScale,
                    SpriteScale = source.SpriteScale, Color = source.Color, Height = source.Height
                };
                if (!ValidPart(part)) return false;
                parts[i] = part;
            }
            frame = new Frame { Enemy = enemy, Sequence = sequence, Ended = sample.Ended, Parts = parts };
            return true;
        }

        internal static bool ValidFrame(Frame frame)
        {
            if (frame == null || frame.Sequence == 0
                || (frame.Ended ? frame.Parts != null && frame.Parts.Length != 0
                    : frame.Parts == null || frame.Parts.Length != PartCount)) return false;
            if (!frame.Ended)
                foreach (Part part in frame.Parts) if (!ValidPart(part)) return false;
            return true;
        }

        public static byte[] Encode(Frame frame, byte revision)
        {
            if (!ValidFrame(frame)) return null;
            byte[] data = new byte[frame.Ended ? HeaderSize : FrameSize];
            Put(data, 0, WireProtocol.Magic);
            data[4] = Message; data[5] = revision; data[6] = frame.Ended ? (byte)1 : (byte)0;
            data[8] = (byte)frame.Enemy; data[9] = (byte)(frame.Enemy >> 8);
            data[10] = frame.Ended ? (byte)0 : (byte)PartCount;
            Put(data, 12, frame.Sequence);
            if (!frame.Ended)
                for (int i = 0; i < PartCount; i++) WritePart(data, HeaderSize + i * RecordSize, frame.Parts[i]);
            return data;
        }

        // Validation does not allocate decoded objects or arrays.
        public static bool Validate(byte[] data, byte revision)
        {
            return data != null && ValidateRange(data, 0, data.Length, revision);
        }
        internal static bool ValidateRange(byte[] data, int offset, int length, byte revision)
        {
            if (length < HeaderSize || Get(data, offset) != WireProtocol.Magic
                || data[offset + 4] != Message || data[offset + 5] != revision || data[offset + 6] > 1
                || data[offset + 7] != 0 || data[offset + 11] != 0 || Get(data, offset + 12) == 0) return false;
            if (data[offset + 6] == 1) return length == HeaderSize && data[offset + 10] == 0;
            if (length != FrameSize || data[offset + 10] != PartCount) return false;
            for (int i = 0; i < PartCount; i++)
            {
                int at = offset + HeaderSize + i * RecordSize;
                if ((data[at] & 1) == 0)
                {
                    for (int n = 0; n < RecordSize; n++) if (data[at + n] != 0) return false;
                }
                else
                {
                    if (data[at] > 31 || data[at + 1] > 31 || data[at + 2] != 0 || data[at + 3] != 0
                        || unchecked((int)Get(data, at + 4)) < 0 || Get(data, at + 8) == 0) return false;
                    for (int n = 20; n < RecordSize; n += 4)
                        if (!Finite(Float(data, at + n))) return false;
                }
            }
            return true;
        }

        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            frame = null;
            if (!Validate(data, revision)) return false;
            frame = ReadValidated(data);
            return true;
        }

        internal static Frame ReadValidated(byte[] data)
        {
            bool ended = data[6] == 1;
            var parts = ended ? null : new Part[PartCount];
            if (!ended)
                for (int i = 0; i < PartCount; i++) parts[i] = ReadPart(data, HeaderSize + i * RecordSize);
            return new Frame { Enemy = EnemyOf(data), Sequence = SequenceOf(data), Ended = ended, Parts = parts };
        }

        internal static ushort EnemyOf(byte[] data) { return (ushort)(data[8] | data[9] << 8); }
        internal static uint SequenceOf(byte[] data) { return Get(data, 12); }
        internal static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool Finite(Vector3 value) { return Finite(value.x) && Finite(value.y) && Finite(value.z); }
        private static bool ValidPart(Part p)
        {
            if (!p.Present)
                return !p.Visible && !p.FlipX && !p.FlipY && !p.Perpendicular && p.MaterialKey == 0
                    && p.SpriteId == 0 && p.Layer == 0 && p.SortingLayer == 0 && p.SortingOrder == 0
                    && Zero(p.Position) && Zero(p.TransformScale) && Zero(p.SpriteScale)
                    && p.Rotation.x == 0 && p.Rotation.y == 0 && p.Rotation.z == 0 && p.Rotation.w == 0
                    && p.Color.r == 0 && p.Color.g == 0 && p.Color.b == 0 && p.Color.a == 0 && p.Height == 0;
            return p.MaterialKey != 0 && p.SpriteId >= 0 && p.Layer >= 0 && p.Layer <= 31
                && Finite(p.Position) && Finite(p.TransformScale) && Finite(p.SpriteScale)
                && Finite(p.Rotation.x) && Finite(p.Rotation.y) && Finite(p.Rotation.z) && Finite(p.Rotation.w)
                && Finite(p.Color.r) && Finite(p.Color.g) && Finite(p.Color.b) && Finite(p.Color.a) && Finite(p.Height);
        }
        private static bool Zero(Vector3 v) { return v.x == 0 && v.y == 0 && v.z == 0; }
        private static void WritePart(byte[] data, int at, Part p)
        {
            if (!p.Present) return;
            data[at] = (byte)(1 | (p.Visible ? 2 : 0) | (p.FlipX ? 4 : 0) | (p.FlipY ? 8 : 0)
                | (p.Perpendicular ? 16 : 0));
            data[at + 1] = (byte)p.Layer;
            Put(data, at + 4, unchecked((uint)p.SpriteId)); Put(data, at + 8, p.MaterialKey);
            Put(data, at + 12, unchecked((uint)p.SortingLayer)); Put(data, at + 16, unchecked((uint)p.SortingOrder));
            Vector(data, at + 20, p.Position);
            Float(data, at + 32, p.Rotation.x); Float(data, at + 36, p.Rotation.y);
            Float(data, at + 40, p.Rotation.z); Float(data, at + 44, p.Rotation.w);
            Vector(data, at + 48, p.TransformScale); Vector(data, at + 60, p.SpriteScale);
            Float(data, at + 72, p.Color.r); Float(data, at + 76, p.Color.g);
            Float(data, at + 80, p.Color.b); Float(data, at + 84, p.Color.a); Float(data, at + 88, p.Height);
        }
        private static Part ReadPart(byte[] data, int at)
        {
            if (data[at] == 0) return new Part();
            return new Part {
                Present = true, Visible = (data[at] & 2) != 0, FlipX = (data[at] & 4) != 0,
                FlipY = (data[at] & 8) != 0, Perpendicular = (data[at] & 16) != 0,
                Layer = data[at + 1], SpriteId = unchecked((int)Get(data, at + 4)), MaterialKey = Get(data, at + 8),
                SortingLayer = unchecked((int)Get(data, at + 12)), SortingOrder = unchecked((int)Get(data, at + 16)),
                Position = Vector(data, at + 20),
                Rotation = new Quaternion(Float(data, at + 32), Float(data, at + 36), Float(data, at + 40), Float(data, at + 44)),
                TransformScale = Vector(data, at + 48), SpriteScale = Vector(data, at + 60),
                Color = new Color(Float(data, at + 72), Float(data, at + 76), Float(data, at + 80), Float(data, at + 84)),
                Height = Float(data, at + 88)
            };
        }
        [StructLayout(LayoutKind.Explicit)]
        private struct Bits { [FieldOffset(0)] public uint U; [FieldOffset(0)] public float F; }
        private static void Put(byte[] data, int at, uint value)
        {
            data[at] = (byte)value; data[at + 1] = (byte)(value >> 8);
            data[at + 2] = (byte)(value >> 16); data[at + 3] = (byte)(value >> 24);
        }
        private static uint Get(byte[] data, int at)
        { return (uint)data[at] | (uint)data[at + 1] << 8 | (uint)data[at + 2] << 16 | (uint)data[at + 3] << 24; }
        private static float Float(byte[] data, int at) { return new Bits { U = Get(data, at) }.F; }
        private static void Float(byte[] data, int at, float value) { Put(data, at, new Bits { F = value }.U); }
        private static Vector3 Vector(byte[] data, int at)
        { return new Vector3(Float(data, at), Float(data, at + 4), Float(data, at + 8)); }
        private static void Vector(byte[] data, int at, Vector3 value)
        { Float(data, at, value.x); Float(data, at + 4, value.y); Float(data, at + 8, value.z); }
    }
}
