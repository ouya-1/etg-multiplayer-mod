// #640/#647/#660 玩家道具的一次性世界特效：Blink 翻滚起止、潜入/解除和 Macho 首发尘爆。
//
// 原生均经 `GameActor.PlayEffectOnActor` 非 attached/非 hitbox 路径；
// 接收端在已完成摆位的世界坐标 SpawnVFX 同一份 prefab，不重算锚点、偏移或量化。
//
// 身份 = **物品 id + 字段名**，不传 prefab 引用（跨进程没有身份）：
//   所属端在 `PlayEffectOnActor` 的 postfix 里按引用相等扫玩家身上的道具，
//   找到"哪件物品的哪个 GameObject 字段就是这个 effect"；
//   客机按同一个 itemId 取 `PickupObjectDatabase.GetById`，再反射同名字段拿 prefab。
// 来源类型/字段沿具名表；位置来自原返回实例，不靠"看起来像 poof"或角色状态猜。
//
// 布局（真源就是本文件，tests/PlayerItemPoofWireTests.cs 离线复算）：
//   头 8B：[0..3] magic | [4] 0xD8 | [5] count（1..MaxRecords）| [6] ownerSlot | [7] revision
//   记录 48B：itemId u32@0（非 0）| eventSeq u32@4（发送端单调，接收端去重）
//             | nameLen u8@8（1..NameMax）| reserved[3]@9 必须全 0
//             | x f32@12 | y f32@16 | z f32@20
//             | field[24]@24（ASCII 标识符，尾部 NUL 填充）
using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public static class PlayerItemPoofWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal uint U32;
            [FieldOffset(0)] internal float F32;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write4(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
                data[offset + 2] = b2;
                data[offset + 3] = b3;
            }
        }

        public const byte Message = 0xD8;
        public const int HeaderSize = 8;
        public const int RecordSize = 48;
        public const int NameMax = 24;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const int MaxOwnerSlot = 3;
        private const int NameOffset = 24;

        public struct Record
        {
            public uint itemId;
            public uint eventSeq;
            public float x, y, z;
            public string field;   // 物品上的 GameObject 字段名
        }

        public static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // 字段名是 C# 标识符：[A-Za-z_][A-Za-z0-9_]*，长度 1..NameMax。
        private static bool IsNameChar(char value, bool first)
        {
            if (first)
                return (value >= 'a' && value <= 'z') || (value >= 'A' && value <= 'Z') || value == '_';
            return (value >= 'a' && value <= 'z') || (value >= 'A' && value <= 'Z')
                || (value >= '0' && value <= '9') || value == '_';
        }

        private static bool IsNameByte(byte value, bool first)
        {
            return IsNameChar((char)value, first);
        }

        public static bool ValidRecord(Record record)
        {
            if (record.itemId == 0 || record.eventSeq == 0) return false;
            if (!Finite(record.x) || !Finite(record.y) || !Finite(record.z)) return false;
            string field = record.field;
            if (string.IsNullOrEmpty(field) || field.Length > NameMax) return false;
            for (int i = 0; i < field.Length; i++)
                if (!IsNameChar(field[i], i == 0)) return false;
            return true;
        }

        public static byte[] Build(byte ownerSlot, Record[] records, int start, int count, byte revision)
        {
            if (records == null || count <= 0 || count > MaxRecords || start < 0
                || start > records.Length - count || ownerSlot > MaxOwnerSlot) return null;
            byte[] data = new byte[HeaderSize + RecordSize * count];
            new NativeBytes { U32 = WireProtocol.Magic }.Write4(data, 0);
            data[4] = Message;
            data[5] = (byte)count;
            data[6] = ownerSlot;
            data[7] = revision;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return null;
                int at = HeaderSize + i * RecordSize;
                new NativeBytes { U32 = record.itemId }.Write4(data, at);
                new NativeBytes { U32 = record.eventSeq }.Write4(data, at + 4);
                data[at + 8] = (byte)record.field.Length;
                data[at + 9] = 0;
                data[at + 10] = 0;
                data[at + 11] = 0;
                new NativeBytes { F32 = record.x }.Write4(data, at + 12);
                new NativeBytes { F32 = record.y }.Write4(data, at + 16);
                new NativeBytes { F32 = record.z }.Write4(data, at + 20);
                for (int n = 0; n < record.field.Length; n++)
                    data[at + NameOffset + n] = (byte)record.field[n];
            }
            return data;
        }

        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            byte ownerSlot;
            Record[] records;
            return TryReadRange(data, packetOffset, packetLength, revision, out ownerSlot, out records);
        }

        public static bool TryRead(byte[] data, byte revision, out byte ownerSlot, out Record[] records)
        {
            return TryReadRange(data, 0, data == null ? 0 : data.Length, revision, out ownerSlot, out records);
        }

        private static bool TryReadRange(byte[] data, int packetOffset, int packetLength, byte revision, out byte ownerSlot, out Record[] records)
        {
            ownerSlot = 0;
            records = null;
            if (data == null || packetLength < HeaderSize + RecordSize
                || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic || data[packetOffset + 4] != Message
                || data[packetOffset + 7] != revision || data[packetOffset + 6] > MaxOwnerSlot) return false;
            int count = data[packetOffset + 5];
            if (count < 1 || count > MaxRecords || packetLength != HeaderSize + RecordSize * count) return false;
            Record[] list = new Record[count];
            for (int i = 0; i < count; i++)
            {
                int at = HeaderSize + i * RecordSize;
                // 保留字节必须逐字节为 0，名字尾部必须 NUL 填充。
                if (data[packetOffset + at + 9] != 0 || data[packetOffset + at + 10] != 0 || data[packetOffset + at + 11] != 0) return false;
                int nameLen = data[packetOffset + at + 8];
                if (nameLen <= 0 || nameLen > NameMax) return false;
                char[] chars = new char[nameLen];
                for (int n = 0; n < nameLen; n++)
                {
                    byte value = data[packetOffset + at + NameOffset + n];
                    if (!IsNameByte(value, n == 0)) return false;
                    chars[n] = (char)value;
                }
                for (int n = nameLen; n < NameMax; n++)
                    if (data[packetOffset + at + NameOffset + n] != 0) return false;
                Record record;
                record.itemId = BitConverter.ToUInt32(data, packetOffset + at);
                record.eventSeq = BitConverter.ToUInt32(data, packetOffset + at + 4);
                record.x = BitConverter.ToSingle(data, packetOffset + at + 12);
                record.y = BitConverter.ToSingle(data, packetOffset + at + 16);
                record.z = BitConverter.ToSingle(data, packetOffset + at + 20);
                record.field = new string(chars);
                if (!ValidRecord(record)) return false;
                list[i] = record;
            }
            ownerSlot = data[packetOffset + 6];
            records = list;
            return true;
        }
    }
}
