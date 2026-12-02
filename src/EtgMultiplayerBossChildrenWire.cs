using System;

namespace EtgMultiplayer
{
    public static class BossChildrenWire
    {
        public const byte MsgBossChildren = 0xAD;
        public const int HeaderSize = 16;
        public const int RecordSize = 72;
        public const int PartsPerPacket = 15;
        public const int MaxParts = 64;
        public const int OverrideColorSize = 16;
        public const byte CrackMaterial = 1;

        public static uint Key(string value)
        {
            uint hash = 2166136261;
            foreach (char c in value)
            {
                hash = unchecked((hash ^ (byte)c) * 16777619);
                hash = unchecked((hash ^ (byte)(c >> 8)) * 16777619);
            }
            return hash;
        }

        public static bool IsNewer(uint incoming, uint previous)
        {
            return incoming != 0 && (previous == 0 || unchecked((int)(incoming - previous)) > 0);
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            return data != null && packetLength <= WireProtocol.MaxInnerPayload
                && ValidPayloadRange(data, packetOffset, packetLength, revision, false);
        }

        public static bool ValidPayload(byte[] data, byte revision)
        {
            return ValidPayload(data, revision, true);
        }

        private static bool ValidPayload(byte[] data, byte revision, bool complete)
        {
            return ValidPayloadRange(data, 0, data == null ? 0 : data.Length, revision, complete);
        }

        private static bool ValidPayloadRange(byte[] data, int packetOffset, int packetLength, byte revision, bool complete)
        {
            if (data == null || packetLength < HeaderSize
                || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic || data[packetOffset + 4] != MsgBossChildren
                || data[packetOffset + 5] > MaxParts || data[packetOffset + 6] > (complete ? MaxParts : PartsPerPacket)
                || data[packetOffset + 7] != revision || BitConverter.ToUInt32(data, packetOffset + 8) == 0) return false;
            if (complete)
            {
                if (data[packetOffset + 5] != data[packetOffset + 6]) return false;
            }
            else if (data[packetOffset + 15] != Math.Max(1, (data[packetOffset + 5] + PartsPerPacket - 1) / PartsPerPacket)
                || data[packetOffset + 14] >= data[packetOffset + 15]
                || data[packetOffset + 6] != Math.Min(PartsPerPacket, data[packetOffset + 5] - data[packetOffset + 14] * PartsPerPacket)) return false;
            int expected = HeaderSize + data[packetOffset + 6] * RecordSize;
            if (packetLength == expected + OverrideColorSize)
            {
                if (!complete && data[packetOffset + 14] != data[packetOffset + 15] - 1) return false;
                for (int n = expected; n < packetLength; n += 4)
                {
                    float value = BitConverter.ToSingle(data, packetOffset + n);
                    if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > 1f)
                        return false;
                }
            }
            else if (packetLength != expected) return false;
            for (int i = 0; i < data[packetOffset + 6]; i++)
            {
                int at = HeaderSize + i * RecordSize;
                uint key = BitConverter.ToUInt32(data, packetOffset + at);
                for (int prior = HeaderSize; prior < at; prior += RecordSize)
                    if (BitConverter.ToUInt32(data, packetOffset + prior) == key) return false;
                if ((data[packetOffset + at + 10] & ~15) != 0
                    || (data[packetOffset + at + 11] & ~CrackMaterial) != 0) return false;
                for (int n = 12; n <= 36; n += 4)
                {
                    float value = BitConverter.ToSingle(data, packetOffset + at + n);
                    if (float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 10000f)
                        return false;
                }
                if ((data[packetOffset + at + 11] & CrackMaterial) == 0)
                {
                    for (int n = 44; n < RecordSize; n++)
                        if (data[packetOffset + at + n] != 0) return false;
                }
                else
                {
                    for (int n = 48; n <= 68; n += 4)
                    {
                        float value = BitConverter.ToSingle(data, packetOffset + at + n);
                        float limit = n == 48 ? 1f : 50000f;
                        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > limit)
                            return false;
                    }
                }
            }
            return true;
        }

        public static byte[][] Split(byte[] frame)
        {
            return Split(frame, frame.Length);
        }

        internal static byte[][] Split(byte[] frame, int length)
        {
            int count = frame[6];
            if (count > MaxParts) throw new ArgumentException("too many children");
            if (count == 0 && length != HeaderSize) throw new ArgumentException("empty child frame");
            int chunks = Math.Max(1, (count + PartsPerPacket - 1) / PartsPerPacket);
            bool overrideColor = count > 0
                && length == HeaderSize + count * RecordSize + OverrideColorSize;
            byte[][] result = new byte[chunks][];
            for (int i = 0; i < chunks; i++)
            {
                int records = Math.Min(PartsPerPacket, count - i * PartsPerPacket);
                byte[] packet = new byte[HeaderSize + records * RecordSize
                    + (overrideColor && i == chunks - 1 ? OverrideColorSize : 0)];
                Array.Copy(frame, packet, HeaderSize);
                packet[5] = (byte)count; packet[6] = (byte)records;
                packet[14] = (byte)i; packet[15] = (byte)chunks;
                Array.Copy(frame, HeaderSize + i * PartsPerPacket * RecordSize, packet, HeaderSize, records * RecordSize);
                if (overrideColor && i == chunks - 1)
                    Array.Copy(frame, HeaderSize + count * RecordSize, packet,
                        HeaderSize + records * RecordSize, OverrideColorSize);
                result[i] = packet;
            }
            return result;
        }

        public sealed class Assembler
        {
            private sealed class PendingFrame
            {
                public uint Sequence;
                public int Total, ChunkCount, Remaining;
                public readonly byte[][] Chunks = new byte[(MaxParts + PartsPerPacket - 1) / PartsPerPacket][];

                public void Begin(uint sequence, byte[] packet)
                {
                    Release();
                    Sequence = sequence;
                    Total = packet[5];
                    ChunkCount = Remaining = packet[15];
                }

                public void Release() { Array.Clear(Chunks, 0, Chunks.Length); }
            }

            private uint applied;
            private PendingFrame newest, older, firstSlot, secondSlot;
            private uint[] keyScratch;

            private PendingFrame AvailableSlot()
            {
                if (firstSlot == null) firstSlot = new PendingFrame();
                if (firstSlot != newest && firstSlot != older) return firstSlot;
                if (secondSlot == null) secondSlot = new PendingFrame();
                return secondSlot;
            }

            public byte[] Accept(byte[] packet, byte revision)
            {
                return Valid(packet, revision) ? AcceptValidated(packet) : null;
            }

            internal byte[] AcceptValidated(byte[] packet)
            {
                uint incoming = BitConverter.ToUInt32(packet, 8);
                if (!IsNewer(incoming, applied)) return null;
                PendingFrame pending;
                if (newest != null && incoming == newest.Sequence) pending = newest;
                else if (older != null && incoming == older.Sequence) pending = older;
                else if (newest == null || IsNewer(incoming, newest.Sequence))
                {
                    pending = older ?? AvailableSlot();
                    older = newest;
                    newest = pending;
                    pending.Begin(incoming, packet);
                }
                else if (older == null || IsNewer(incoming, older.Sequence))
                {
                    older = pending = older ?? AvailableSlot();
                    pending.Begin(incoming, packet);
                }
                else return null;
                int total = pending.Total;
                int chunkCount = pending.ChunkCount;
                byte[][] chunks = pending.Chunks;
                if (total != packet[5] || chunkCount != packet[15]) return null;
                int index = packet[14];
                if (chunks[index] != null) return null;
                chunks[index] = packet;
                if (--pending.Remaining != 0) return null;
                if (chunkCount > 1)
                {
                    if (keyScratch == null) keyScratch = new uint[MaxParts];
                    int keys = 0;
                    for (int part = 0; part < chunkCount; part++)
                    {
                        byte[] chunk = chunks[part];
                        for (int record = 0; record < chunk[6]; record++)
                            keyScratch[keys++] = BitConverter.ToUInt32(chunk, HeaderSize + record * RecordSize);
                    }
                    Array.Sort(keyScratch, 0, keys);
                    for (int keyIndex = 1; keyIndex < keys; keyIndex++)
                        if (keyScratch[keyIndex - 1] == keyScratch[keyIndex]) return null;
                }
                byte[] last = chunks[chunkCount - 1];
                int tailAt = HeaderSize + last[6] * RecordSize;
                bool overrideColor = total > 0 && last.Length == tailAt + OverrideColorSize;
                byte[] frame = new byte[HeaderSize + total * RecordSize + (overrideColor ? OverrideColorSize : 0)];
                Array.Copy(packet, frame, HeaderSize);
                frame[6] = (byte)total;
                for (int part = 0; part < chunkCount; part++)
                {
                    byte[] chunk = chunks[part];
                    Array.Copy(chunk, HeaderSize, frame,
                        HeaderSize + part * PartsPerPacket * RecordSize, chunk[6] * RecordSize);
                }
                if (overrideColor)
                    Array.Copy(last, tailAt, frame, HeaderSize + total * RecordSize, OverrideColorSize);
                applied = incoming;
                if (older != null && !IsNewer(older.Sequence, applied)) { older.Release(); older = null; }
                if (newest != null && !IsNewer(newest.Sequence, applied)) { newest.Release(); newest = null; }
                return frame;
            }
        }
    }
}
