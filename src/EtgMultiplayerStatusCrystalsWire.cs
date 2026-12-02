using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public enum StatusCrystalKind : byte
    {
        Freeze = 1,
        Cheese = 2
    }

    public enum StatusCrystalPhase : byte
    {
        Attached = 1,
        Debris = 2,
        Gone = 3
    }

    public static class StatusCrystalsWire
    {
        public const byte Message = 0xDE;
        public const int HeaderSize = 8;
        public const int RecordSize = 74;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const byte Visible = 1;
        public const byte FlipX = 2;
        public const byte FlipY = 4;
        public const byte RendererAttached = 8;
        public const byte Perpendicular = 16;
        public const byte Active = 32;
        public const byte FlagMask = Visible | FlipX | FlipY | RendererAttached | Perpendicular | Active;

        public struct Record
        {
            public ushort enemyId;
            public StatusCrystalKind kind;
            public byte resource;
            public uint instance;
            public uint sequence;
            public StatusCrystalPhase phase;
            public byte flags;
            public ushort spriteId;
            public uint hostFrame;
            public float positionX, positionY, positionZ;
            public float rotationX, rotationY, rotationZ, rotationW;
            public float scaleX, scaleY, scaleZ;
            public float height;
            public byte red, green, blue, alpha;
            public int sortingLayerId;
            public short sortingOrder;
        }

        public static byte[] Build(IList<Record> records, int start, int count, byte revision)
        {
            using (MemoryStream stream = new MemoryStream(HeaderSize + RecordSize * count))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(WireProtocol.Magic);
                writer.Write(Message);
                writer.Write((byte)count);
                writer.Write((byte)0);
                writer.Write(revision);
                for (int index = start; index < start + count; index++)
                {
                    Record record = records[index];
                    writer.Write(record.enemyId);
                    writer.Write((byte)record.kind);
                    writer.Write(record.resource);
                    writer.Write(record.instance);
                    writer.Write(record.sequence);
                    writer.Write((byte)record.phase);
                    writer.Write(record.flags);
                    writer.Write(record.spriteId);
                    writer.Write(record.hostFrame);
                    writer.Write(record.positionX);
                    writer.Write(record.positionY);
                    writer.Write(record.positionZ);
                    writer.Write(record.rotationX);
                    writer.Write(record.rotationY);
                    writer.Write(record.rotationZ);
                    writer.Write(record.rotationW);
                    writer.Write(record.scaleX);
                    writer.Write(record.scaleY);
                    writer.Write(record.scaleZ);
                    writer.Write(record.height);
                    writer.Write(record.red);
                    writer.Write(record.green);
                    writer.Write(record.blue);
                    writer.Write(record.alpha);
                    writer.Write(record.sortingLayerId);
                    writer.Write(record.sortingOrder);
                }
                return stream.ToArray();
            }
        }

        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize || packetLength > WireProtocol.MaxInnerPayload)
                return false;
            if (BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic || data[packetOffset + 4] != Message
                || data[packetOffset + 6] != 0 || data[packetOffset + 7] != revision) return false;
            int count = data[packetOffset + 5];
            if (count < 1 || count > MaxRecords || packetLength != HeaderSize + RecordSize * count)
                return false;
            for (int index = 0; index < count; index++)
            {
                int offset = HeaderSize + RecordSize * index;
                if (data[packetOffset + offset + 2] < (byte)StatusCrystalKind.Freeze
                    || data[packetOffset + offset + 2] > (byte)StatusCrystalKind.Cheese || data[packetOffset + offset + 3] >= 3
                    || BitConverter.ToUInt32(data, packetOffset + offset + 4) == 0u
                    || BitConverter.ToUInt32(data, packetOffset + offset + 8) == 0u
                    || data[packetOffset + offset + 12] < (byte)StatusCrystalPhase.Attached
                    || data[packetOffset + offset + 12] > (byte)StatusCrystalPhase.Gone
                    || (data[packetOffset + offset + 13] & ~FlagMask) != 0) return false;
                for (int field = 20; field <= 60; field += 4)
                {
                    float value = BitConverter.ToSingle(data, packetOffset + offset + field);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
                float rotationX = BitConverter.ToSingle(data, packetOffset + offset + 32);
                float rotationY = BitConverter.ToSingle(data, packetOffset + offset + 36);
                float rotationZ = BitConverter.ToSingle(data, packetOffset + offset + 40);
                float rotationW = BitConverter.ToSingle(data, packetOffset + offset + 44);
                float norm = rotationX * rotationX + rotationY * rotationY
                    + rotationZ * rotationZ + rotationW * rotationW;
                if (norm < 0.99f || norm > 1.01f) return false;
            }
            return true;
        }

        public static Record Read(byte[] data, int index)
        {
            using (MemoryStream stream = new MemoryStream(data, HeaderSize + index * RecordSize,
                RecordSize, false))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                Record record = new Record();
                record.enemyId = reader.ReadUInt16();
                record.kind = (StatusCrystalKind)reader.ReadByte();
                record.resource = reader.ReadByte();
                record.instance = reader.ReadUInt32();
                record.sequence = reader.ReadUInt32();
                record.phase = (StatusCrystalPhase)reader.ReadByte();
                record.flags = reader.ReadByte();
                record.spriteId = reader.ReadUInt16();
                record.hostFrame = reader.ReadUInt32();
                record.positionX = reader.ReadSingle();
                record.positionY = reader.ReadSingle();
                record.positionZ = reader.ReadSingle();
                record.rotationX = reader.ReadSingle();
                record.rotationY = reader.ReadSingle();
                record.rotationZ = reader.ReadSingle();
                record.rotationW = reader.ReadSingle();
                record.scaleX = reader.ReadSingle();
                record.scaleY = reader.ReadSingle();
                record.scaleZ = reader.ReadSingle();
                record.height = reader.ReadSingle();
                record.red = reader.ReadByte();
                record.green = reader.ReadByte();
                record.blue = reader.ReadByte();
                record.alpha = reader.ReadByte();
                record.sortingLayerId = reader.ReadInt32();
                record.sortingOrder = reader.ReadInt16();
                return record;
            }
        }
    }
}
