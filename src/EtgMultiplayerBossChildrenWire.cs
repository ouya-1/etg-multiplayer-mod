using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public static class BossChildrenWire
    {
        public const byte MsgBossChildren = 0xAD;
        public const int HeaderSize = 16;
        public const int RecordSize = 72;
        public const int PartsPerPacket = 15;
        public const int MaxParts = 64;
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

        // Header: magic/type/total/count/revision/sequence/enemyId/chunk/chunks.
        // Part: pathKey/collectionKey/spriteId/flags/materialFlags/offsetXYZ/angle/scaleXY/height/RGBA,
        // crackTextureKey/charAmount/crackAmount/crackBaseColor (float RGBA).
        public static bool Valid(byte[] data, byte revision)
        {
            if (data == null || data.Length < HeaderSize || data.Length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic || data[4] != MsgBossChildren
                || data[5] > MaxParts || data[6] > PartsPerPacket || data[7] != revision
                || data.Length != HeaderSize + data[6] * RecordSize
                || BitConverter.ToUInt32(data, 8) == 0
                || data[15] != Math.Max(1, (data[5] + PartsPerPacket - 1) / PartsPerPacket)
                || data[14] >= data[15]
                || data[6] != Math.Min(PartsPerPacket, data[5] - data[14] * PartsPerPacket)) return false;
            HashSet<uint> keys = new HashSet<uint>();
            for (int i = 0; i < data[6]; i++)
            {
                int at = HeaderSize + i * RecordSize;
                if (!keys.Add(BitConverter.ToUInt32(data, at)) || (data[at + 10] & ~15) != 0
                    || (data[at + 11] & ~CrackMaterial) != 0) return false;
                for (int n = 12; n <= 36; n += 4)
                {
                    float value = BitConverter.ToSingle(data, at + n);
                    if (float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 10000f)
                        return false;
                }
                if ((data[at + 11] & CrackMaterial) == 0)
                {
                    for (int n = 44; n < RecordSize; n++)
                        if (data[at + n] != 0) return false;
                }
                else
                {
                    for (int n = 48; n <= 68; n += 4)
                    {
                        float value = BitConverter.ToSingle(data, at + n);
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
            int count = frame[6];
            if (count > MaxParts) throw new ArgumentException("too many children");
            int chunks = Math.Max(1, (count + PartsPerPacket - 1) / PartsPerPacket);
            byte[][] result = new byte[chunks][];
            for (int i = 0; i < chunks; i++)
            {
                int records = Math.Min(PartsPerPacket, count - i * PartsPerPacket);
                byte[] packet = new byte[HeaderSize + records * RecordSize];
                Array.Copy(frame, packet, HeaderSize);
                packet[5] = (byte)count; packet[6] = (byte)records;
                packet[14] = (byte)i; packet[15] = (byte)chunks;
                Array.Copy(frame, HeaderSize + i * PartsPerPacket * RecordSize, packet, HeaderSize, records * RecordSize);
                result[i] = packet;
            }
            return result;
        }

        public sealed class Assembler
        {
            private uint sequence, applied;
            private byte[][] chunks;
            private int total;

            public byte[] Accept(byte[] packet, byte revision)
            {
                if (!Valid(packet, revision)) return null;
                uint incoming = BitConverter.ToUInt32(packet, 8);
                if (!IsNewer(incoming, applied)) return null;
                if (incoming != sequence)
                {
                    if (!IsNewer(incoming, sequence)) return null;
                    sequence = incoming;
                    total = packet[5];
                    chunks = new byte[packet[15]][];
                }
                if (total != packet[5] || chunks.Length != packet[15]) return null;
                int index = packet[14];
                if (chunks[index] != null) return null;
                chunks[index] = packet;
                foreach (byte[] chunk in chunks) if (chunk == null) return null;
                byte[] frame = new byte[HeaderSize + total * RecordSize];
                Array.Copy(packet, frame, HeaderSize);
                frame[6] = (byte)total;
                HashSet<uint> keys = new HashSet<uint>();
                foreach (byte[] chunk in chunks)
                {
                    for (int i = 0; i < chunk[6]; i++)
                        if (!keys.Add(BitConverter.ToUInt32(chunk, HeaderSize + i * RecordSize))) return null;
                    Array.Copy(chunk, HeaderSize, frame,
                        HeaderSize + chunk[14] * PartsPerPacket * RecordSize, chunk.Length - HeaderSize);
                }
                applied = incoming;
                return frame;
            }
        }
    }
}
