using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #193「Dynamite：入场 / 战斗 / 离场：独立子动画与挂点」的线上契约（**加法型**通道，
    // 主机 → 全体，floor 作用域）。
    //
    // 为什么必须是一条新通道，而不是往 0x10 里塞字段：`MsgEnemySnap`（0x10）的 16 字节记录
    // 已排满（pos/flags/clip/frame/shadow/sampleSeq），记录的是**根** tk2dSpriteAnimator 的
    // clip 下标+帧，没有子物体路径/挂点、没有子动画自己的 clip 名与局部变换。票面 5323
    // 的退回原文要求"补一条独立子物体相位通道：子物体路径/挂点 + clip 名 + frame（含局部
    // 变换）…不得用根 0x10 顶替"，失败条也把"用根身体 0x10 记录代替子物体相位"列为失败
    // ⇒ 根通道不能顶替子通道。
    //
    // 本票主体 = DynamiteGuy（GUID c0260c286c8d4538a697c5bf24976ccf）。子物体两个：
    //   * `vfx`：tk2dSpriteAnimator（clip 名形如 spawn/blank/explode_vfx）+ AIAnimator；
    //   * `spark`：SimpleSparksDoer（无 clip/frame，只有 enabled 相位）。
    // DefaultShadowSprite 只按 0x10 的 shadow 字段记证据，不新增 sprite 字段（D7）。
    //
    // 新 opcode 是**加法型**：既有报文一个字节都不变；旧端在 `IsCompletePacket` 的
    // `default: return false`、`IsWorldPayload` 白名单与 TransportPolicy 的 `Row` 三处
    // 静默丢掉它（行为退回到今天），不会错读。opcode 按 2026-10-20 统一裁定：#193=**0xC6**、
    // #207=0xC4、#203=0xC3；**0xC5 作废、任何票不得使用**。本类只使用 0xC6。
    // 本批 ProtocolRevision 已由最先落地的 #207 一次性升到 133；本票只按运行时值适配，
    // 不再二次升版。
    //
    // 布局（长度/偏移的真源就是本类，`tests/*` 与 `IsCompletePacket` 都引用这里的常量）：
    //   [0..3] magic | [4] 0xC6 | [5] 保留(=0) | [6] count（≤ MaxRecords）| [7] ProtocolRevision
    //   记录 24 字节（按字段表逐项相加）：
    //     id u16 @0..1 | childHash u32 @2..5 | clipHash u32 @6..9
    //     | frame u16 @10..11 | localX i16 @12..13 | localY i16 @14..15
    //     | seq u32 @16..19 | flags u8 @20（bit0 visible、bit1 enabled）| pad u8 @21 | reserved u16 @22..23
    //
    // 键是**实例级的线上 id**（客机复制体 `EtgmEnemy_<id>` 名字里的数字），不是 guid：
    // guid 是 prefab/类型级共享值，一具敌人一条记录。childHash 是子名 "vfx"/"spark" 的
    // FNV-1a 32 位哈希（本类 HashText，两端同一函数）；clipHash 是 clip 名的同一哈希，
    // 0 表示"当前无 clip"。接收端用本端动画库逐 clip 反查同名 clip。
    //
    // 量化：局部位置 ×16（同 0x10 的 1/16 单位），相对副本根。seq 是**逐实体逐轨道**的
    // 逻辑时钟：权威端每发出一条记录加一，接收端只接受更新的一条（与 MsgEnemySnap 的
    // sampleSeq 同一个判据），乱序/重复的数据报不会把子相位往回滚；10 Hz 连续快照让丢一次
    // 由下一拍补回。
    public static class EnemyChildPoseWire
    {
        public const byte Message = 0xC6;
        public const int HeaderSize = 8;
        public const int RecordSize = 24;
        // 单包上限由线上预算推出（1164 字节内层）：8 + 24×48 = 1160 ≤ 1164。
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const byte FlagVisible = 1;
        public const byte FlagEnabled = 2;
        public const byte KnownFlags = FlagVisible | FlagEnabled;
        public const int ReservedOffset = 5;
        public const int CountOffset = 6;
        public const int RevisionOffset = 7;
        public const int IdOffset = 0;
        public const int ChildHashOffset = 2;
        public const int ClipHashOffset = 6;
        public const int FrameOffset = 10;
        public const int PosXOffset = 12;
        public const int PosYOffset = 14;
        public const int SeqOffset = 16;
        public const int FlagsOffset = 20;
        public const int PadOffset = 21;
        public const int RecordReservedOffset = 22;
        public const float PositionUnits = 16f;
        // 本票注册项：炸药族两具皮肤共用同一套子物体（`vfx` 动画 + `spark` 火星发射器），
        // prefab 层级逐节点相同。DynaM80_Guy 此前只有 0xD2 通用通道驱动它的 `vfx`，
        // 而 `spark` 的 `SimpleSparksDoer` 在复制体上是**禁用**的 MonoBehaviour ⇒ 客机整段时间
        // 一颗火星都不喷。两具一起走本通道，并把它们从 0xD2 的通用枚举里排除（否则同一动画器被两条
        // 通道按各自的 seq 同时驱动）。
        public const string DynamiteGuid = "c0260c286c8d4538a697c5bf24976ccf";
        public const string DynaM80Guid = "5f15093e6f684f4fb09d3e7e697216b4";
        public const string VfxPath = "vfx";
        public const string SparkPath = "spark";

        // 组包/收包用的可变记录（调用方复用同一批对象，稳态不产生垃圾）。
        public sealed class Record
        {
            public ushort id;
            public uint childHash;
            public uint clipHash;
            public ushort frame;
            public short x;
            public short y;
            public uint seq;
            public byte flags;
        }

        // 文本（子名/clip 名）的 FNV-1a 32 位哈希：两端同一个函数。空文本 = 0。
        public static uint HashText(string value)
        {
            if (String.IsNullOrEmpty(value)) return 0u;
            uint hash = 2166136261u;
            for (int i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash *= 16777619u;
            }
            return hash;
        }

        public static bool IsRegisteredGuid(string guid)
        {
            return !String.IsNullOrEmpty(guid)
                && (String.Equals(guid, DynamiteGuid, StringComparison.OrdinalIgnoreCase)
                    || String.Equals(guid, DynaM80Guid, StringComparison.OrdinalIgnoreCase));
        }

        // 子名候选只有 "vfx"/"spark"：未知 hash 一律丢弃（不猜测挂点、不退化成根动画器）。
        public static bool TryGetChildName(uint childHash, out string name)
        {
            if (childHash == HashText(VfxPath)) { name = VfxPath; return true; }
            if (childHash == HashText(SparkPath)) { name = SparkPath; return true; }
            name = null;
            return false;
        }

        public static short QuantizePosition(float value)
        {
            return (short)Math.Max(-32000f, Math.Min(32000f, (float)Math.Round(value * PositionUnits)));
        }

        public static float DequantizePosition(short value)
        {
            return value / PositionUnits;
        }

        // 组包：只用调用方给的定长记录列表，不分配记录对象。
        public static byte[] Build(byte revision, IList<Record> records, int start, int count)
        {
            if (records == null) return null;
            if (count <= 0 || count > MaxRecords) return null;
            if (start < 0 || start + count > records.Count) return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[ReservedOffset] = 0;
            packet[CountOffset] = (byte)count;
            packet[RevisionOffset] = revision;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                Record record = records[start + i];
                if (record == null) return null;
                Array.Copy(BitConverter.GetBytes(record.id), 0, packet, off + IdOffset, 2);
                Array.Copy(BitConverter.GetBytes(record.childHash), 0, packet, off + ChildHashOffset, 4);
                Array.Copy(BitConverter.GetBytes(record.clipHash), 0, packet, off + ClipHashOffset, 4);
                Array.Copy(BitConverter.GetBytes(record.frame), 0, packet, off + FrameOffset, 2);
                Array.Copy(BitConverter.GetBytes(record.x), 0, packet, off + PosXOffset, 2);
                Array.Copy(BitConverter.GetBytes(record.y), 0, packet, off + PosYOffset, 2);
                Array.Copy(BitConverter.GetBytes(record.seq), 0, packet, off + SeqOffset, 4);
                packet[off + FlagsOffset] = (byte)(record.flags & KnownFlags);
                packet[off + PadOffset] = 0;
                packet[off + RecordReservedOffset] = 0;
                packet[off + RecordReservedOffset + 1] = 0;
            }
            return packet;
        }

        // 收包：把第 index 条记录写进调用方给的复用对象；截断记录绝不半解码。
        public static bool ReadRecord(byte[] data, int index, Record target)
        {
            if (data == null || target == null || index < 0) return false;
            int off = HeaderSize + index * RecordSize;
            if (off + RecordSize > data.Length) return false;
            target.id = BitConverter.ToUInt16(data, off + IdOffset);
            target.childHash = BitConverter.ToUInt32(data, off + ChildHashOffset);
            target.clipHash = BitConverter.ToUInt32(data, off + ClipHashOffset);
            target.frame = BitConverter.ToUInt16(data, off + FrameOffset);
            target.x = BitConverter.ToInt16(data, off + PosXOffset);
            target.y = BitConverter.ToInt16(data, off + PosYOffset);
            target.seq = BitConverter.ToUInt32(data, off + SeqOffset);
            target.flags = data[off + FlagsOffset];
            return (target.flags & ~KnownFlags) == 0
                && (target.flags != 0)
                && TryGetChildNameExists(target.childHash)
                && target.seq != 0;
        }

        private static bool TryGetChildNameExists(uint childHash)
        {
            string ignored;
            return TryGetChildName(childHash, out ignored);
        }

        // `IsCompletePacket` 的真源：magic/type/保留位/count/revision/严格长度/记录字段同时成立。
        // 严格长度是刻意的——截断的数据报绝不能被半解码成"某几个子相位"。
        public static bool Validate(byte[] data, byte revision)
        {
            if (data == null || data.Length < HeaderSize) return false;
            if (BitConverter.ToUInt32(data, 0) != WireProtocol.Magic) return false;
            if (data[4] != Message) return false;
            if (data[ReservedOffset] != 0) return false;
            int count = data[CountOffset];
            if (count <= 0 || count > MaxRecords) return false;
            if (data[RevisionOffset] != revision) return false;
            if (data.Length != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                if ((data[off + FlagsOffset] & ~KnownFlags) != 0) return false;
                if (data[off + FlagsOffset] == 0) return false;
                if (data[off + PadOffset] != 0) return false;
                if (BitConverter.ToUInt16(data, off + RecordReservedOffset) != 0) return false;
                if (BitConverter.ToUInt32(data, off + ChildHashOffset) == 0) return false;
                if (BitConverter.ToUInt32(data, off + SeqOffset) == 0) return false;
                string ignored;
                if (!TryGetChildName(BitConverter.ToUInt32(data, off + ChildHashOffset), out ignored)) return false;
            }
            return true;
        }
    }
}
