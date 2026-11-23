using System;
using System.Text;

namespace EtgMultiplayer
{
    public static class HelicopterDeathWire
    {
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
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), data, 4);
            data[4] = Message;
            data[5] = revision;
            data[6] = (byte)frame.Records.Length;
            data[7] = frame.Flags;
            Array.Copy(BitConverter.GetBytes(frame.Enemy), 0, data, 8, 2);
            data[10] = (byte)(frame.Visible ? 1 : 0);
            data[11] = frame.Flags;
            Array.Copy(BitConverter.GetBytes(frame.Sequence), 0, data, 12, 4);
            Array.Copy(BitConverter.GetBytes(frame.StartedMs), 0, data, 16, 4);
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
                Array.Copy(BitConverter.GetBytes(record.source), 0, data, at + 4, 2);
                Array.Copy(BitConverter.GetBytes(record.sequence), 0, data, at + 8, 4);
                WriteFloat(data, at + 12, record.x);
                WriteFloat(data, at + 16, record.y);
                WriteFloat(data, at + 20, record.z);
                WriteFloat(data, at + 24, record.angle);
                WriteFloat(data, at + 28, record.scaleX);
                WriteFloat(data, at + 32, record.scaleY);
                WriteFloat(data, at + 36, record.height);
                WriteFloat(data, at + 40, record.age);
                Array.Copy(BitConverter.GetBytes(record.frame), 0, data, at + 44, 4);
                WriteFloat(data, at + 48, record.directionX);
                WriteFloat(data, at + 52, record.directionY);
                Array.Copy(clips[index], 0, data, at + RecordSize, clips[index].Length);
                at += RecordSize + clips[index].Length;
            }
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            frame = null;
            if (data == null || data.Length < HeaderSize
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[4] != Message || data[5] != revision
                || data[6] > MaxRecords || data[11] != data[7]
                || BitConverter.ToUInt32(data, 12) == 0) return false;
            int count = data[6];
            Frame result = new Frame {
                Enemy = BitConverter.ToUInt16(data, 8),
                Sequence = BitConverter.ToUInt32(data, 12),
                Flags = data[7],
                StartedMs = BitConverter.ToUInt32(data, 16),
                X = ReadFloat(data, 20), Y = ReadFloat(data, 24), Z = ReadFloat(data, 28),
                Angle = ReadFloat(data, 32), ScaleX = ReadFloat(data, 36),
                ScaleY = ReadFloat(data, 40), Height = ReadFloat(data, 44),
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
                    source = BitConverter.ToUInt16(data, at + 4),
                    sequence = BitConverter.ToUInt32(data, at + 8),
                    x = ReadFloat(data, at + 12), y = ReadFloat(data, at + 16), z = ReadFloat(data, at + 20),
                    angle = ReadFloat(data, at + 24), scaleX = ReadFloat(data, at + 28),
                    scaleY = ReadFloat(data, at + 32), height = ReadFloat(data, at + 36),
                    age = ReadFloat(data, at + 40), frame = BitConverter.ToInt32(data, at + 44),
                    directionX = ReadFloat(data, at + 48), directionY = ReadFloat(data, at + 52),
                    clip = clipLength == 0 ? "" : Encoding.UTF8.GetString(data, at + RecordSize, clipLength)
                };
                result.Records[index] = record;
                at += RecordSize + clipLength;
            }
            if (at != data.Length || !ValidFrame(result)) return false;
            frame = result;
            return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            Frame frame;
            return TryRead(data, revision, out frame);
        }

        private static bool ValidFrame(Frame frame)
        {
            if (frame == null || frame.Sequence == 0 || frame.Records == null
                || frame.Records.Length > MaxRecords || (frame.Flags & ~EndFrame) != 0
                || (frame.Flags & EndFrame) != 0 && frame.Records.Length != 0
                || !Finite(frame.X) || !Finite(frame.Y) || !Finite(frame.Z)
                || !Finite(frame.Angle) || !Finite(frame.ScaleX) || !Finite(frame.ScaleY)
                || !Finite(frame.Height)) return false;
            for (int index = 0; index < frame.Records.Length; index++)
                if (!ValidRecord(frame.Records[index])) return false;
            return true;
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
            Array.Copy(BitConverter.GetBytes(value), 0, data, at, 4);
        }

        private static float ReadFloat(byte[] data, int at)
        {
            return BitConverter.ToSingle(data, at);
        }
    }
}
