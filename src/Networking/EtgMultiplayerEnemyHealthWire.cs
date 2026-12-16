using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #240「客机完全收不到敌人血量更新」的线上契约（**加法型**通道，主机 → 全体，floor 作用域）。
    //
    // 为什么必须是新通道，而不是往既有报文里塞字段：
    //   * `MsgEnemySnap`（0x10）的记录是 16 字节且已排满（位置/标志/剪贴帧/影子贴片/序号），
    //     `MsgEnemyStatus`（0x8B）的记录是 8 字节（id/flags/rgba/闪光序号），二者都不带血量；
    //   * `MsgEnemySpawn`（0x13）只带 guid 与位置 + dummy/body 位，也不带血量
    //     （`src/EtgMultiplayerWorld.cs:779-790`）；
    //   * 既有的血量通道只有 Boss 血条帧 `MsgBossState`（0x70），而它只覆盖
    //     `HealthHaver.HasHealthBar` 的敌人、且只在客户端"人在同一个房间且血条已激活"时才落写
    //     （`src/EtgMultiplayerBosses.cs:156-157/418/424-427`）⇒ 普通小怪一条都没有。
    // 所以这里是**新增 opcode**，既有报文一个字节都不改：旧端在 `IsCompletePacket` 的
    // `default: return false` 与 `IsWorldPayload` 白名单两处静默丢掉它（行为退回到今天），
    // 不会错读 ⇒ 与 0x8E/0x8F、0x90/0x91 同例，**不动 `WireProtocol.Revision`**。
    //
    // 布局（长度/偏移的真源就是本类，`tests/*` 与 `IsCompletePacket` 都引用这里的常量）：
    //   [0..3] magic | [4] 0xC2 | [5] mode（0=delta、1=snapshot、2=spawn）| [6] count（≤ MaxRecords）
    //   [7] ProtocolRevision
    //   记录 14 字节：id u16 @0..1 | current f32 @2..5 | max f32 @6..9 | seq u32 @10..13
    //
    // 键是**实例级的线上 id**（客户端那具复制体的 `EtgmEnemy_<id>` 名字里的数字），不是 `guid`：
    // guid 是 prefab/类型级共享值（实测 12 个 guid ↔ 12 种敌人类型，33/34 同 guid、56/57 同 guid），
    // 以 guid 为键必然把同类型的多具混成一条。
    //
    // `seq` 是**逐实体**的逻辑时钟：权威端每发出一条记录（无论 mode）加一，接收端只接受更新的一条
    // （与 `MsgEnemySnap` 的 `sampleSeq` 同一个判据），所以乱序/重复的数据报不会把血量往回滚；
    // 全量快照与变化增量共用同一本计数，快照因此不会被当成"旧值"拒绝。
    public static class EnemyHealthWire
    {
        public const byte Message = 0xC2;
        public const byte ModeDelta = 0;
        public const byte ModeSnapshot = 1;
        public const byte ModeSpawn = 2;
        public const int HeaderSize = 8;
        public const int RecordSize = 14;
        // 单包上限由线上预算推出（1164 字节内层）：8 + 14×82 = 1156 ≤ 1164。
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const int IdOffset = 0;
        public const int CurrentOffset = 2;
        public const int MaxOffset = 6;
        public const int SeqOffset = 10;

        public static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static string ModeName(byte mode)
        {
            if (mode == ModeSpawn) return "spawn";
            if (mode == ModeSnapshot) return "snapshot";
            return "delta";
        }

        // 组包：只用调用方给的定长列表，不分配记录对象（10 Hz 采样路径上不产生垃圾）。
        public static byte[] Build(byte mode, byte revision, IList<ushort> ids, IList<float> current,
            IList<float> max, IList<uint> seq, int start, int count)
        {
            if (ids == null || current == null || max == null || seq == null) return null;
            if (mode > ModeSpawn || count <= 0 || count > MaxRecords) return null;
            if (start < 0 || start + count > ids.Count || start + count > current.Count
                || start + count > max.Count || start + count > seq.Count) return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = mode;
            packet[6] = (byte)count;
            packet[7] = revision;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                int index = start + i;
                ProjectileWire.WriteUInt16(packet, off + IdOffset, ids[index]);
                ProjectileWire.WriteSingle(packet, off + CurrentOffset, current[index]);
                ProjectileWire.WriteSingle(packet, off + MaxOffset, max[index]);
                ProjectileWire.WriteUInt32(packet, off + SeqOffset, seq[index]);
            }
            return packet;
        }

        public static bool ReadRecord(byte[] data, int index, out ushort id, out float current,
            out float max, out uint seq)
        {
            id = 0;
            current = 0f;
            max = 0f;
            seq = 0u;
            if (data == null || index < 0) return false;
            int off = HeaderSize + index * RecordSize;
            if (off + RecordSize > data.Length) return false;
            id = BitConverter.ToUInt16(data, off + IdOffset);
            current = BitConverter.ToSingle(data, off + CurrentOffset);
            max = BitConverter.ToSingle(data, off + MaxOffset);
            seq = BitConverter.ToUInt32(data, off + SeqOffset);
            return Finite(current) && Finite(max);
        }

        // `IsCompletePacket` 的真源：magic/type/mode/count/revision 与**严格长度**同时成立。
        // 严格长度是刻意的——截断的数据报绝不能被半解码成"某几个敌人的血量"。
        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        // Whole packets and borrowed slices must pass the same checks before any HP is applied.
        public static bool ValidateRange(byte[] data, int offset, int length, byte revision)
        {
            if (data == null || length < HeaderSize || offset < 0 || offset > data.Length - length) return false;
            if (BitConverter.ToUInt32(data, offset) != WireProtocol.Magic) return false;
            if (data[offset + 4] != Message || data[offset + 7] != revision) return false;
            if (data[offset + 5] > ModeSpawn) return false;
            int count = data[offset + 6];
            if (count <= 0 || count > MaxRecords) return false;
            if (length != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = offset + HeaderSize + i * RecordSize;
                if (!Finite(BitConverter.ToSingle(data, off + CurrentOffset))) return false;
                if (!Finite(BitConverter.ToSingle(data, off + MaxOffset))) return false;
            }
            return true;
        }
    }
}
