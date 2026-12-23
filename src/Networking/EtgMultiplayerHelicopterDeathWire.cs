using System;
using System.Text;

namespace EtgMultiplayer
{
    public static class HelicopterDeathWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort UshortValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint UintValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public float FloatValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public int IntValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteNative(byte[] data, int offset, ushort value)
        {
            NativeBytes bits = new NativeBytes { UshortValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        private static void WriteNative(byte[] data, int offset, uint value)
        {
            NativeBytes bits = new NativeBytes { UintValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteNative(byte[] data, int offset, float value)
        {
            NativeBytes bits = new NativeBytes { FloatValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteNative(byte[] data, int offset, int value)
        {
            NativeBytes bits = new NativeBytes { IntValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        public const byte Message = 0xF7;
        public const int HeaderSize = 56;
        public const int RecordSize = 64;
        public const int MaxRecords = 16;
        public const byte FrameKind = 0, Shadow = 1, Effect = 2;
        public const byte ClipDeath = 1, ClipSink = 2;
        public const byte ShadowLocal = 1;
        public const byte EffectSmall = 1, EffectBig = 2;
        public const byte EndFrame = 1;

        public struct Record
        {
            public byte kind;
            public byte channel;
            public ushort source;
            public uint sequence;
            public float x, y, z, angle, scaleX, scaleY, height, age;
            public bool visible;
            public string clip;
            public int frame;
            public float directionX, directionY;
        }

        public sealed class Frame
        {
            public ushort Enemy;
            public uint Sequence;
            public byte Flags;
            public float X, Y, Z, Angle, ScaleX, ScaleY, Height;
            public bool Visible;
            public uint StartedMs;
            public Record[] Records;
        }

        public static byte[] Encode(Frame frame, byte revision)
        {
            if (!ValidFrame(frame)) return null;
            int size = HeaderSize;
            byte[][] clips = new byte[frame.Records.Length][];
            for (int index = 0; index < frame.Records.Length; index++)
            {
                string clip = frame.Records[index].clip ?? "";
                clips[index] = Encoding.UTF8.GetBytes(clip);
                if (clips[index].Length > 255) return null;
                size += RecordSize + clips[index].Length;
            }
            if (size > WireProtocol.MaxInnerPayload) return null;
            byte[] data = new byte[size];
            WriteNative(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = revision;
            data[6] = (byte)frame.Records.Length;
            data[7] = frame.Flags;
            WriteNative(data, 8, frame.Enemy);
            data[10] = (byte)(frame.Visible ? 1 : 0);
            data[11] = frame.Flags;
            WriteNative(data, 12, frame.Sequence);
            WriteNative(data, 16, frame.StartedMs);
            WriteFloat(data, 20, frame.X);
            WriteFloat(data, 24, frame.Y);
            WriteFloat(data, 28, frame.Z);
            WriteFloat(data, 32, frame.Angle);
            WriteFloat(data, 36, frame.ScaleX);
            WriteFloat(data, 40, frame.ScaleY);
            WriteFloat(data, 44, frame.Height);
            int at = HeaderSize;
            for (int index = 0; index < frame.Records.Length; index++)
            {
                Record record = frame.Records[index];
                data[at] = record.kind;
                data[at + 1] = record.channel;
                data[at + 2] = (byte)(record.visible ? 1 : 0);
                data[at + 3] = (byte)clips[index].Length;
                WriteNative(data, at + 4, record.source);
                WriteNative(data, at + 8, record.sequence);
                WriteFloat(data, at + 12, record.x);
                WriteFloat(data, at + 16, record.y);
                WriteFloat(data, at + 20, record.z);
                WriteFloat(data, at + 24, record.angle);
                WriteFloat(data, at + 28, record.scaleX);
                WriteFloat(data, at + 32, record.scaleY);
                WriteFloat(data, at + 36, record.height);
                WriteFloat(data, at + 40, record.age);
                WriteNative(data, at + 44, record.frame);
                WriteFloat(data, at + 48, record.directionX);
                WriteFloat(data, at + 52, record.directionY);
                Array.Copy(clips[index], 0, data, at + RecordSize, clips[index].Length);
                at += RecordSize + clips[index].Length;
            }
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            return TryReadSlice(new PacketSlice(data), revision, data, out frame);
        }

        private static bool TryReadSlice(PacketSlice data, byte revision, byte[] materialize, out Frame frame)
        {
            frame = null;
            if (data.Length < HeaderSize || data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[5] != revision
                || data[6] > MaxRecords || data[11] != data[7]
                || data.ReadUInt32(12) == 0) return false;
            int count = data[6];
            float x = data.ReadSingle(20), y = data.ReadSingle(24), z = data.ReadSingle(28);
            float angle = data.ReadSingle(32), scaleX = data.ReadSingle(36), scaleY = data.ReadSingle(40);
            float height = data.ReadSingle(44);
            if (!ValidFrameShape(data[7], count, x, y, z, angle, scaleX, scaleY, height)) return false;
            Frame result = materialize == null ? null : new Frame {
                Enemy = data.ReadUInt16(8),
                Sequence = data.ReadUInt32(12),
                Flags = data[7],
                StartedMs = data.ReadUInt32(16),
                X = x, Y = y, Z = z, Angle = angle, ScaleX = scaleX, ScaleY = scaleY, Height = height,
                Visible = data[10] != 0,
                Records = new Record[count]
            };
            int at = HeaderSize;
            for (int index = 0; index < count; index++)
            {
                if (at + RecordSize > data.Length) return false;
                int clipLength = data[at + 3];
                if (at + RecordSize + clipLength > data.Length) return false;
                Record record = new Record {
                    kind = data[at], channel = data[at + 1], visible = data[at + 2] != 0,
                    source = data.ReadUInt16(at + 4), sequence = data.ReadUInt32(at + 8),
                    x = data.ReadSingle(at + 12), y = data.ReadSingle(at + 16), z = data.ReadSingle(at + 20),
                    angle = data.ReadSingle(at + 24), scaleX = data.ReadSingle(at + 28),
                    scaleY = data.ReadSingle(at + 32), height = data.ReadSingle(at + 36),
                    age = data.ReadSingle(at + 40), frame = data.ReadInt32(at + 44),
                    directionX = data.ReadSingle(at + 48), directionY = data.ReadSingle(at + 52)
                };
                if (!ValidRecord(record)) return false;
                if (result != null)
                {
                    record.clip = clipLength == 0 ? "" : Encoding.UTF8.GetString(materialize, at + RecordSize, clipLength);
                    result.Records[index] = record;
                }
                at += RecordSize + clipLength;
            }
            if (at != data.Length) return false;
            frame = result;
            return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidSlice(new PacketSlice(data), revision);
        }

        internal static bool ValidSlice(PacketSlice data, byte revision)
        {
            Frame frame;
            return TryReadSlice(data, revision, null, out frame);
        }

        private static bool ValidFrame(Frame frame)
        {
            if (frame == null || frame.Sequence == 0 || frame.Records == null
                || !ValidFrameShape(frame.Flags, frame.Records.Length, frame.X, frame.Y, frame.Z,
                    frame.Angle, frame.ScaleX, frame.ScaleY, frame.Height)) return false;
            for (int index = 0; index < frame.Records.Length; index++)
                if (!ValidRecord(frame.Records[index])) return false;
            return true;
        }

        private static bool ValidFrameShape(byte flags, int count, float x, float y, float z,
            float angle, float scaleX, float scaleY, float height)
        {
            return count <= MaxRecords && (flags & ~EndFrame) == 0 && ((flags & EndFrame) == 0 || count == 0)
                && Finite(x) && Finite(y) && Finite(z) && Finite(angle) && Finite(scaleX) && Finite(scaleY) && Finite(height);
        }

        private static bool ValidRecord(Record record)
        {
            if (record.kind > Effect || record.sequence == 0 || record.frame < 0 || !Finite(record.x)
                || !Finite(record.y) || !Finite(record.z) || !Finite(record.angle)
                || !Finite(record.scaleX) || !Finite(record.scaleY) || !Finite(record.height)
                || !Finite(record.age) || !Finite(record.directionX) || !Finite(record.directionY)
                || record.clip != null && record.clip.Length > 255) return false;
            if (record.kind == FrameKind) return record.channel == ClipDeath || record.channel == ClipSink;
            if (record.kind == Shadow) return record.channel == ShadowLocal;
            return record.channel == EffectSmall || record.channel == EffectBig;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 100000f;
        }

        private static void WriteFloat(byte[] data, int at, float value)
        {
            WriteNative(data, at, value);
        }

    }
}
