// #640/#647 玩家被动/主动道具的一次性 poof：`BlinkPassiveItem` 的翻滚起止两次、
// `ConsumableStealthItem` 的潜入与 `BreakStealth` 两次。
//
// 原生这四处是**同一个调用形状**（`decompiled/GameActor.cs:920-952`）：
//   player.PlayEffectOnActor(<item>.<poofField>, Vector3.zero, attached: false, alreadyMiddleCenter: true)
// `attached: false` ⇒ 不挂身体；`alreadyMiddleCenter: true` ⇒ 落点就是 `sprite.WorldCenter`，
// 跳过锚点重摆。所以接收端只需要在同一世界坐标 SpawnVFX 同一份 prefab 一次。
//
// 身份 = **物品 id + 字段名**，不传 prefab 引用（跨进程没有身份）：
//   主机侧在 `PlayEffectOnActor` 的 prefix 里按引用相等扫玩家身上的道具，
//   找到"哪件物品的哪个 GameObject 字段就是这个 effect"；
//   客机按同一个 itemId 取 `PickupObjectDatabase.GetById`，再反射同名字段拿 prefab。
// 这样不需要为每张票硬编码字段表，也不靠"看起来像 poof"猜。
//
// 布局（真源就是本文件，tests/PlayerItemPoofWireTests.cs 离线复算）：
//   头 8B：[0..3] magic | [4] 0xD8 | [5] count（1..MaxRecords）| [6] ownerSlot | [7] revision
//   记录 44B：itemId u32@0（非 0）| eventSeq u32@4（发送端单调，接收端去重）
//             | nameLen u8@8（1..NameMax）| reserved[3]@9 必须全 0
//             | x f32@12 | y f32@16 | z f32@20
//             | field[24]@24（ASCII 标识符，尾部 NUL 填充）
using System;

namespace EtgMultiplayer
{
    public static class PlayerItemPoofWire
    {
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
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);
            data[4] = Message;
            data[5] = (byte)count;
            data[6] = ownerSlot;
            data[7] = revision;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return null;
                int at = HeaderSize + i * RecordSize;
                Array.Copy(BitConverter.GetBytes(record.itemId), 0, data, at, 4);
                Array.Copy(BitConverter.GetBytes(record.eventSeq), 0, data, at + 4, 4);
                data[at + 8] = (byte)record.field.Length;
                data[at + 9] = 0;
                data[at + 10] = 0;
                data[at + 11] = 0;
                Array.Copy(BitConverter.GetBytes(record.x), 0, data, at + 12, 4);
                Array.Copy(BitConverter.GetBytes(record.y), 0, data, at + 16, 4);
                Array.Copy(BitConverter.GetBytes(record.z), 0, data, at + 20, 4);
                for (int n = 0; n < record.field.Length; n++)
                    data[at + NameOffset + n] = (byte)record.field[n];
            }
            return data;
        }

        public static bool Validate(byte[] data, byte revision)
        {
            byte ownerSlot;
            Record[] records;
            return TryRead(data, revision, out ownerSlot, out records);
        }

        public static bool TryRead(byte[] data, byte revision, out byte ownerSlot, out Record[] records)
        {
            ownerSlot = 0;
            records = null;
            if (data == null || data.Length < HeaderSize + RecordSize
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic || data[4] != Message
                || data[7] != revision || data[6] > MaxOwnerSlot) return false;
            int count = data[5];
            if (count < 1 || count > MaxRecords || data.Length != HeaderSize + RecordSize * count) return false;
            Record[] list = new Record[count];
            for (int i = 0; i < count; i++)
            {
                int at = HeaderSize + i * RecordSize;
                // 保留字节必须逐字节为 0，名字尾部必须 NUL 填充。
                if (data[at + 9] != 0 || data[at + 10] != 0 || data[at + 11] != 0) return false;
                int nameLen = data[at + 8];
                if (nameLen <= 0 || nameLen > NameMax) return false;
                char[] chars = new char[nameLen];
                for (int n = 0; n < nameLen; n++)
                {
                    byte value = data[at + NameOffset + n];
                    if (!IsNameByte(value, n == 0)) return false;
                    chars[n] = (char)value;
                }
                for (int n = nameLen; n < NameMax; n++)
                    if (data[at + NameOffset + n] != 0) return false;
                Record record;
                record.itemId = BitConverter.ToUInt32(data, at);
                record.eventSeq = BitConverter.ToUInt32(data, at + 4);
                record.x = BitConverter.ToSingle(data, at + 12);
                record.y = BitConverter.ToSingle(data, at + 16);
                record.z = BitConverter.ToSingle(data, at + 20);
                record.field = new string(chars);
                if (!ValidRecord(record)) return false;
                list[i] = record;
            }
            ownerSlot = data[6];
            records = list;
            return true;
        }
    }
}
