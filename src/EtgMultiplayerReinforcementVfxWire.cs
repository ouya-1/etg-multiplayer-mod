using System;

namespace EtgMultiplayer
{
    public static class ReinforcementVfxWire
    {
        public const byte Message = 0xFD;
        public const int HeaderSize = 28, RecordSize = 64;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;

        public struct Record
        {
            public ulong AudioSequence;
            public ushort Enemy;
            public byte Kind;
            public bool Paused;
            public int RoomX, RoomY, Frames;
            public float Phase, Fps, X, Y, Z, Height, ScaleX, ScaleY, ScaleZ;
        }

        public sealed class Snapshot
        {
            public uint Sequence, HostMs;
            public float ScaledTime, TimeScale;
            public Record[] Records;
        }

        public static byte[] Encode(Snapshot snapshot, int start, byte revision)
        {
            int count = Math.Min(MaxRecords, snapshot.Records.Length - start);
            byte[] data = new byte[HeaderSize + count * RecordSize];
            Put(data, 0, BitConverter.GetBytes(WireProtocol.Magic));
            data[4] = Message; data[5] = (byte)count; data[7] = revision;
            Put(data, 8, BitConverter.GetBytes(snapshot.Sequence));
            Put(data, 12, BitConverter.GetBytes((ushort)snapshot.Records.Length));
            Put(data, 14, BitConverter.GetBytes((ushort)start));
            Put(data, 16, BitConverter.GetBytes(snapshot.HostMs));
            Put(data, 20, BitConverter.GetBytes(snapshot.ScaledTime));
            Put(data, 24, BitConverter.GetBytes(snapshot.TimeScale));
            for (int index = 0; index < count; index++)
            {
                Record record = snapshot.Records[start + index];
                int at = HeaderSize + index * RecordSize;
                Put(data, at, BitConverter.GetBytes(record.AudioSequence));
                Put(data, at + 8, BitConverter.GetBytes(record.Enemy));
                data[at + 10] = record.Kind;
                data[at + 11] = record.Paused ? (byte)1 : (byte)0;
                Put(data, at + 12, BitConverter.GetBytes(record.RoomX));
                Put(data, at + 16, BitConverter.GetBytes(record.RoomY));
                Put(data, at + 20, BitConverter.GetBytes(record.Frames));
                float[] values = { record.Phase, record.Fps, record.X, record.Y, record.Z,
                    record.Height, record.ScaleX, record.ScaleY, record.ScaleZ };
                for (int value = 0; value < values.Length; value++)
                    Put(data, at + 24 + value * 4, BitConverter.GetBytes(values[value]));
            }
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Snapshot snapshot, out int start)
        {
            snapshot = null; start = 0;
            if (data == null || data.Length < HeaderSize || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[4] != Message || data[6] != 0 || data[7] != revision) return false;
            int count = data[5], total = BitConverter.ToUInt16(data, 12);
            start = BitConverter.ToUInt16(data, 14);
            uint sequence = BitConverter.ToUInt32(data, 8);
            float scaled = BitConverter.ToSingle(data, 20), rate = BitConverter.ToSingle(data, 24);
            if (sequence == 0 || count > MaxRecords || data.Length != HeaderSize + count * RecordSize
                || start + count > total || (total == 0 ? start != 0 || count != 0 : count == 0)
                || !Finite(scaled) || scaled < 0 || !Finite(rate) || rate < 0 || rate > 1.5f) return false;
            Record[] records = new Record[count];
            for (int index = 0; index < count; index++)
            {
                int at = HeaderSize + index * RecordSize;
                Record record = new Record {
                    AudioSequence = BitConverter.ToUInt64(data, at), Enemy = BitConverter.ToUInt16(data, at + 8),
                    Kind = data[at + 10], Paused = data[at + 11] != 0, RoomX = BitConverter.ToInt32(data, at + 12),
                    RoomY = BitConverter.ToInt32(data, at + 16), Frames = BitConverter.ToInt32(data, at + 20),
                    Phase = BitConverter.ToSingle(data, at + 24), Fps = BitConverter.ToSingle(data, at + 28),
                    X = BitConverter.ToSingle(data, at + 32), Y = BitConverter.ToSingle(data, at + 36),
                    Z = BitConverter.ToSingle(data, at + 40), Height = BitConverter.ToSingle(data, at + 44),
                    ScaleX = BitConverter.ToSingle(data, at + 48), ScaleY = BitConverter.ToSingle(data, at + 52),
                    ScaleZ = BitConverter.ToSingle(data, at + 56) };
                if (record.AudioSequence == 0 || record.Kind > 1 || data[at + 11] > 1
                    || BitConverter.ToUInt32(data, at + 60) != 0 || record.Frames <= 0
                    || !Finite(record.Phase) || record.Phase < 0 || !Finite(record.Fps) || record.Fps <= 0
                    || !Finite(record.X) || !Finite(record.Y) || !Finite(record.Z) || !Finite(record.Height)
                    || !Finite(record.ScaleX) || !Finite(record.ScaleY) || !Finite(record.ScaleZ)) return false;
                records[index] = record;
            }
            snapshot = new Snapshot { Sequence = sequence, HostMs = BitConverter.ToUInt32(data, 16),
                ScaledTime = scaled, TimeScale = rate, Records = records };
            return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            Snapshot snapshot; int start;
            return TryRead(data, revision, out snapshot, out start);
        }

        public static float PhaseSeconds(Record record, float ageSeconds, float timeScale)
        {
            return record.Phase / record.Fps + (record.Paused ? 0 : ageSeconds * timeScale);
        }

        public sealed class Receiver
        {
            private uint pendingSequence, appliedSequence;
            private Record[] pending;
            private bool[] present;
            private int received;
            private Snapshot header;
            public Snapshot Current { get; private set; }

            public bool Accept(Snapshot chunk, int start, int total)
            {
                if (appliedSequence != 0 && unchecked((int)(chunk.Sequence - appliedSequence)) <= 0) return false;
                if (pending == null || unchecked((int)(chunk.Sequence - pendingSequence)) > 0)
                {
                    pendingSequence = chunk.Sequence; header = chunk;
                    pending = new Record[total]; present = new bool[total]; received = 0;
                }
                if (chunk.Sequence != pendingSequence || total != pending.Length || chunk.HostMs != header.HostMs
                    || chunk.ScaledTime != header.ScaledTime || chunk.TimeScale != header.TimeScale) return false;
                for (int index = 0; index < chunk.Records.Length; index++)
                {
                    int destination = start + index;
                    if (present[destination]) continue;
                    pending[destination] = chunk.Records[index]; present[destination] = true; received++;
                }
                if (received != pending.Length) return false;
                Current = new Snapshot { Sequence = chunk.Sequence, HostMs = chunk.HostMs,
                    ScaledTime = chunk.ScaledTime, TimeScale = chunk.TimeScale, Records = pending };
                appliedSequence = chunk.Sequence; pending = null; present = null;
                return true;
            }
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void Put(byte[] data, int at, byte[] value) { Buffer.BlockCopy(value, 0, data, at, value.Length); }
    }
}
