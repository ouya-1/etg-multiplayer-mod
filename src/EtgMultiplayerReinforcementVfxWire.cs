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
            return Encode(snapshot, snapshot.Records.Length, start, revision);
        }

        public static byte[] Encode(Snapshot snapshot, int recordCount, int start, byte revision)
        {
            if (recordCount < 0 || recordCount > snapshot.Records.Length)
                throw new ArgumentOutOfRangeException("recordCount");
            if (start < 0 || start > recordCount) throw new ArgumentOutOfRangeException("start");
            int count = Math.Min(MaxRecords, recordCount - start);
            byte[] data = new byte[HeaderSize + count * RecordSize];
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message; data[5] = (byte)count; data[7] = revision;
            ProjectileWire.WriteUInt32(data, 8, snapshot.Sequence);
            ProjectileWire.WriteUInt16(data, 12, (ushort)recordCount);
            ProjectileWire.WriteUInt16(data, 14, (ushort)start);
            ProjectileWire.WriteUInt32(data, 16, snapshot.HostMs);
            ProjectileWire.WriteSingle(data, 20, snapshot.ScaledTime);
            ProjectileWire.WriteSingle(data, 24, snapshot.TimeScale);
            for (int index = 0; index < count; index++)
            {
                Record record = snapshot.Records[start + index];
                int at = HeaderSize + index * RecordSize;
                ProjectileWire.WriteUInt32(data, at, (uint)record.AudioSequence);
                ProjectileWire.WriteUInt32(data, at + 4, (uint)(record.AudioSequence >> 32));
                ProjectileWire.WriteUInt16(data, at + 8, record.Enemy);
                data[at + 10] = record.Kind;
                data[at + 11] = record.Paused ? (byte)1 : (byte)0;
                ProjectileWire.WriteUInt32(data, at + 12, unchecked((uint)record.RoomX));
                ProjectileWire.WriteUInt32(data, at + 16, unchecked((uint)record.RoomY));
                ProjectileWire.WriteUInt32(data, at + 20, unchecked((uint)record.Frames));
                ProjectileWire.WriteSingle(data, at + 24, record.Phase);
                ProjectileWire.WriteSingle(data, at + 28, record.Fps);
                ProjectileWire.WriteSingle(data, at + 32, record.X);
                ProjectileWire.WriteSingle(data, at + 36, record.Y);
                ProjectileWire.WriteSingle(data, at + 40, record.Z);
                ProjectileWire.WriteSingle(data, at + 44, record.Height);
                ProjectileWire.WriteSingle(data, at + 48, record.ScaleX);
                ProjectileWire.WriteSingle(data, at + 52, record.ScaleY);
                ProjectileWire.WriteSingle(data, at + 56, record.ScaleZ);
            }
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Snapshot snapshot, out int start)
        {
            return TryReadSlice(new PacketSlice(data), revision, true, out snapshot, out start);
        }

        private static bool TryReadSlice(PacketSlice data, byte revision, bool materialize, out Snapshot snapshot, out int start)
        {
            snapshot = null; start = 0;
            if (data.Length < HeaderSize || data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[6] != 0 || data[7] != revision) return false;
            int count = data[5], total = data.ReadUInt16(12);
            start = data.ReadUInt16(14);
            uint sequence = data.ReadUInt32(8);
            float scaled = data.ReadSingle(20), rate = data.ReadSingle(24);
            if (sequence == 0 || count > MaxRecords || data.Length != HeaderSize + count * RecordSize
                || start + count > total || (total == 0 ? start != 0 || count != 0 : count == 0)
                || !Finite(scaled) || scaled < 0 || !Finite(rate) || rate < 0 || rate > 1.5f) return false;
            Record[] records = materialize ? new Record[count] : null;
            for (int index = 0; index < count; index++)
            {
                int at = HeaderSize + index * RecordSize;
                Record record = new Record {
                    AudioSequence = data.ReadUInt64(at), Enemy = data.ReadUInt16(at + 8),
                    Kind = data[at + 10], Paused = data[at + 11] != 0, RoomX = data.ReadInt32(at + 12),
                    RoomY = data.ReadInt32(at + 16), Frames = data.ReadInt32(at + 20),
                    Phase = data.ReadSingle(at + 24), Fps = data.ReadSingle(at + 28),
                    X = data.ReadSingle(at + 32), Y = data.ReadSingle(at + 36),
                    Z = data.ReadSingle(at + 40), Height = data.ReadSingle(at + 44),
                    ScaleX = data.ReadSingle(at + 48), ScaleY = data.ReadSingle(at + 52),
                    ScaleZ = data.ReadSingle(at + 56) };
                if (record.AudioSequence == 0 || record.Kind > 1 || data[at + 11] > 1
                    || data.ReadUInt32(at + 60) != 0 || record.Frames <= 0
                    || !Finite(record.Phase) || record.Phase < 0 || !Finite(record.Fps) || record.Fps <= 0
                    || !Finite(record.X) || !Finite(record.Y) || !Finite(record.Z) || !Finite(record.Height)
                    || !Finite(record.ScaleX) || !Finite(record.ScaleY) || !Finite(record.ScaleZ)) return false;
                if (materialize) records[index] = record;
            }
            if (materialize)
                snapshot = new Snapshot { Sequence = sequence, HostMs = data.ReadUInt32(16),
                    ScaledTime = scaled, TimeScale = rate, Records = records };
            return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidSlice(new PacketSlice(data), revision);
        }

        internal static bool ValidSlice(PacketSlice data, byte revision)
        {
            Snapshot snapshot; int start;
            return TryReadSlice(data, revision, false, out snapshot, out start);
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
    }
}
