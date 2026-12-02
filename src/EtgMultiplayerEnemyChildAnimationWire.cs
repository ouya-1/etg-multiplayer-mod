using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    // #196「CoalGuy：入场 / 战斗 / 离场：独立子动画与挂点」的线上契约（**加法型**通道，
    // 主机 → 全体，floor 作用域）。
    //
    // 为什么必须是一条新通道，而不是往既有的 0x10 里塞字段：
    //   * `MsgEnemySnap`（0x10）的 16 字节记录已经排满（pos/flags/clip/frame/shadow/sampleSeq），
    //     它记录的是 **根** `tk2dSpriteAnimator` 的 clip 下标 + 帧，既没有"子物体路径/挂点"，
    //     也没有子动画自己的 clip 名与局部变换；票面退回原文明确要求"补一条独立子物体相位通道：
    //     子物体路径/挂点 + clip 名 + frame（含局部变换）…不得用根 0x10 顶替" ⇒ 根通道不能顶替
    //     子通道。
    //   * CoalGuy（GUID `9d50684ce2c044e880878e86dbada919`）的 `eyes` 子物体上有一个
    //     `tk2dSpriteAnimator`（票面绑定 CoalGuy/eyes:tk2dSprite、CoalGuy/eyes:tk2dSpriteAnimator），
    //     它是独立于根身体的相位；本类只描述这一条子相位通道（slot 0）。
    //
    // 新 opcode 是**加法型**：既有报文一个字节都不变；旧端在 `IsCompletePacket` 的
    // `default: return false` 与 `IsWorldPayload` 白名单两处静默丢掉它（行为退回到今天），
    // 不会错读。opcode 取值按 2026-10-20 的协议统一裁定：#203=0xC3、#207=0xC4、
    // #205=0x1B、#208=0x1C、#196=**0x1D**；**0xC5 作废、任何票不得使用**。本类只使用 0x1D。
    // 本批的 ProtocolRevision 已由最先落地的 #207 一次性升到 133，本票只按运行时值适配，
    // 不再二次升版。
    //
    // 布局（长度/偏移的真源就是本类，`tests/*` 与 `IsCompletePacket` 都引用这里的常量）：
    //   [0..3] magic | [4] 0x1D | [5] 保留(=0) | [6] count（≤ MaxRecords）| [7] ProtocolRevision
    //   记录 55 字节（按字段表逐项相加；metis-196 计划写 53B 时漏算了 frame u16，
    //   本类补回该字段并在交付说明里单列，否则票面"frame 差≤2"无法在 B 端成立）：
    //     id u16 @0..1 | slot u8 @2 | flags u8 @3 | nameLen u8 @4
    //     | clipName[24] ASCII NUL 补齐 @5..28
    //     | localX f32 @29..32 | localY f32 @33..36 | rotZ f32 @37..40
    //     | scaleX f32 @41..44 | scaleY f32 @45..48 | frame u16 @49..50 | seq u32 @51..54
    //
    // 键是**实例级的线上 id**（客户端那具复制体的 `EtgmEnemy_<id>` 名字里的数字），不是 guid：
    // guid 是 prefab/类型级共享值，一具敌人一条记录。slot 固定 0=eyes（票面唯一具名子物体；
    // 不接受其它 slot，不猜测挂点、不退化成根动画器）。
    //
    // clip 名按 ASCII 原样上线（≤24 字节，NUL 补齐；接收端按 NUL 截断后逐 clip 反查本端
    // `tk2dSpriteAnimation.GetClipByName` 同名 clip）。局部位置/角度/缩放直接以 f32 上线、
    // 不做整数量化：55 字节记录在 1164 字节预算内可容纳 21 条，足以按 10 Hz 覆盖本票的
    // 单子物体相位；接收端原样写回 localPosition/localRotation/localScale。
    //
    // `seq` 是**逐实体**的逻辑时钟：权威端每发出一条记录加一，接收端只接受更新的一条
    // （与 `MsgEnemySnap` 的 `sampleSeq` 同一个判据），所以乱序/重复的数据报不会把子相位往回滚。
    public static class EnemyChildAnimationWire
    {
        public const byte Message = 0x1D;
        public const int HeaderSize = 8;
        public const int RecordSize = 55;
        public const int MaxNameLength = 24;
        // 单包上限由线上预算推出（1164 字节内层）：8 + 55×21 = 1163 ≤ 1164。
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;

        public const byte FlagVisible = 1;
        public const byte FlagClipPresent = 2;
        public const byte FlagPoseValid = 4;
        public const byte KnownFlags = FlagVisible | FlagClipPresent | FlagPoseValid;

        public const byte SlotEyes = 0;

        public const int ReservedOffset = 5;
        public const int CountOffset = 6;
        public const int RevisionOffset = 7;
        public const int IdOffset = 0;
        public const int SlotOffset = 2;
        public const int FlagsOffset = 3;
        public const int NameLengthOffset = 4;
        public const int NameOffset = 5;
        public const int PosXOffset = 29;
        public const int PosYOffset = 33;
        public const int RotZOffset = 37;
        public const int ScaleXOffset = 41;
        public const int ScaleYOffset = 45;
        public const int FrameOffset = 49;
        public const int SeqOffset = 51;

        public const string CoalGuid = "9d50684ce2c044e880878e86dbada919";
        public const string EyesPath = "eyes";

        // 组包/收包用的可变记录（调用方复用同一批对象，稳态不产生垃圾）。
        public sealed class Record
        {
            public ushort id;
            public byte slot;
            public byte flags;
            public byte nameLength;
            public readonly byte[] name = new byte[MaxNameLength];
            public float x;
            public float y;
            public float rotZ;
            public float scaleX;
            public float scaleY;
            public ushort frame;
            public uint seq;
        }

        public static bool IsRegisteredGuid(string guid)
        {
            return !String.IsNullOrEmpty(guid)
                && String.Equals(guid, CoalGuid, StringComparison.OrdinalIgnoreCase);
        }

        // 返回 false 表示"这一具不在本票通道里"：调用方必须直接跳过（不采样、不发送、不施加），
        // 不得退化成根 0x10 或其它敌人通道。
        public static bool TryGetSlotPath(byte slot, out string path)
        {
            path = null;
            if (slot != SlotEyes) return false;
            path = EyesPath;
            return true;
        }

        // clip 名按 ASCII 写入定长字段；超长直接拒绝（不做静默截断）。
        public static bool WriteName(Record record, string name)
        {
            if (record == null) return false;
            Array.Clear(record.name, 0, record.name.Length);
            record.nameLength = 0;
            if (name == null) return true;
            if (name.Length > MaxNameLength) return false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c < 32 || c > 126) return false;
                record.name[i] = (byte)c;
            }
            record.nameLength = (byte)name.Length;
            return true;
        }

        public static string ReadName(Record record)
        {
            if (record == null || record.nameLength > MaxNameLength) return null;
            return Encoding.ASCII.GetString(record.name, 0, record.nameLength);
        }

        private static bool IsFinite(float value)
        {
            return !Single.IsNaN(value) && !Single.IsInfinity(value);
        }

        public static byte[] Build(byte revision, IList<Record> records, int start, int count)
        {
            if (records == null) return null;
            if (count <= 0 || count > MaxRecords) return null;
            if (start < 0 || start + count > records.Count) return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[ReservedOffset] = 0;
            packet[CountOffset] = (byte)count;
            packet[RevisionOffset] = revision;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                Record record = records[start + i];
                if (record == null) return null;
                if (record.nameLength > MaxNameLength) return null;
                ProjectileWire.WriteUInt16(packet, off + IdOffset, record.id);
                packet[off + SlotOffset] = record.slot;
                packet[off + FlagsOffset] = (byte)(record.flags & KnownFlags);
                packet[off + NameLengthOffset] = record.nameLength;
                Array.Copy(record.name, 0, packet, off + NameOffset, MaxNameLength);
                ProjectileWire.WriteSingle(packet, off + PosXOffset, record.x);
                ProjectileWire.WriteSingle(packet, off + PosYOffset, record.y);
                ProjectileWire.WriteSingle(packet, off + RotZOffset, record.rotZ);
                ProjectileWire.WriteSingle(packet, off + ScaleXOffset, record.scaleX);
                ProjectileWire.WriteSingle(packet, off + ScaleYOffset, record.scaleY);
                ProjectileWire.WriteUInt16(packet, off + FrameOffset, record.frame);
                ProjectileWire.WriteUInt32(packet, off + SeqOffset, record.seq);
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
            target.slot = data[off + SlotOffset];
            target.flags = data[off + FlagsOffset];
            target.nameLength = data[off + NameLengthOffset];
            Array.Copy(data, off + NameOffset, target.name, 0, MaxNameLength);
            target.x = BitConverter.ToSingle(data, off + PosXOffset);
            target.y = BitConverter.ToSingle(data, off + PosYOffset);
            target.rotZ = BitConverter.ToSingle(data, off + RotZOffset);
            target.scaleX = BitConverter.ToSingle(data, off + ScaleXOffset);
            target.scaleY = BitConverter.ToSingle(data, off + ScaleYOffset);
            target.frame = BitConverter.ToUInt16(data, off + FrameOffset);
            target.seq = BitConverter.ToUInt32(data, off + SeqOffset);
            return ValidateRecord(target);
        }

        public static bool ValidateRecord(Record record)
        {
            if (record == null) return false;
            if (record.slot != SlotEyes) return false;
            if ((record.flags & ~KnownFlags) != 0) return false;
            if (record.nameLength > MaxNameLength) return false;
            if (record.seq == 0u) return false;
            bool clipPresent = (record.flags & FlagClipPresent) != 0;
            if (clipPresent != (record.nameLength > 0)) return false;
            if ((record.flags & FlagPoseValid) != 0)
            {
                if (!IsFinite(record.x) || !IsFinite(record.y) || !IsFinite(record.rotZ)
                    || !IsFinite(record.scaleX) || !IsFinite(record.scaleY)) return false;
            }
            return true;
        }

        // `IsCompletePacket` 的真源：magic/type/保留位/count/revision 与**严格长度**同时成立。
        // 严格长度是刻意的——截断的数据报绝不能被半解码成"某几个子相位"。
        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int start, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize) return false;
            if (BitConverter.ToUInt32(data, start) != WireProtocol.Magic) return false;
            if (data[start + 4] != Message) return false;
            if (data[start + ReservedOffset] != 0) return false;
            int count = data[start + CountOffset];
            if (count <= 0 || count > MaxRecords) return false;
            if (data[start + RevisionOffset] != revision) return false;
            if (packetLength != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                if (data[start + off + SlotOffset] != SlotEyes) return false;
                if ((data[start + off + FlagsOffset] & ~KnownFlags) != 0) return false;
                if (data[start + off + NameLengthOffset] > MaxNameLength) return false;
                if (BitConverter.ToUInt32(data, start + off + SeqOffset) == 0u) return false;
            }
            return true;
        }
    }
}
