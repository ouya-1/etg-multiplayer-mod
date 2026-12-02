using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #371：通用「敌人形态状态」镜像通道（加法型，主机 → 全体，State/UnreliableNoDelay）。
    //
    // 这一族（10 张子票、11 个 GUID）不是一个原生机制：Bloodbulon 的 Small/Medium/Large、
    // T-Bulon 的 Normal/Transforming/Enraged、Shelleton 的 SkullRegeneration、GripMaster 的
    // 「是否已成为敌人」、Miner/Met 的 TransformBehavior 四态、Chance/Key 子弹的 Flee 四态……
    // 统一的是**表达方式**：每一种控制器一个小适配器，读它的可观测状态，写成一个 (adapter, state) 对；
    // 客机按同一张数据表把它翻回本端可见的形态。
    //
    // 不是「再发一遍 clip」：根动画器已经由 0x10 按 clip 索引镜像（`ApplyEnemyBodyFrame`），
    // 形态切换的动画名会自己跟着走。本通道补的是**状态值本身**——同一 clip 下 Small/Medium 与
    // Large 的可见差别（影子、goop 半径、材质、碰撞盒）在 clip 上读不出来。
    //
    // 布局（真源就是本文件，tests/EnemyFormWireTests.cs 离线复算）：
    //   头 8B：[0..3] magic | [4] 0xD4 | [5] count（1..MaxRecords）| [6] revision | [7] 保留 0
    //   记录 8B：id u16@0 | adapter u8@2 | state u8@3 | flags u8@4 | seq u8@5（逐实体单调，非 0）
    //           | Displacer shadowAlpha u8@6（其他适配器为 0）| reserved u8@7（必须为 0）
    // flags：bit0 正在过渡（形态动画还没播完）/ bit1 该形态不可见 / bit2 该形态无碰撞。
    // Shelleton：bit3 表示附带 hitbox 采样，bit4/5 分别是整身/头骨 Enabled；旧记录不改盒子。
    // #1406 的 Displacer 按实体传实际视觉值：state 为量化 shader fade，flags 为轮廓与材质覆盖。
    // 未知 adapter/state 的接收端一律忽略并计数——绝不猜一种形态来贴。
    public static class EnemyFormWire
    {
        public const byte Message = 0xD4;
        public const int HeaderSize = 8;
        public const int RecordSize = 8;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;

        public const byte FlagTransitioning = 1;
        public const byte FlagHidden = 2;
        public const byte FlagNoCollision = 4;
        public const byte FlagMask = FlagTransitioning | FlagHidden | FlagNoCollision;
        // Shelleton only. Without the sample bit a legacy record carries no hitbox information.
        public const byte FlagShelletonHitboxes = 8;
        public const byte FlagShelletonBody = 16;
        public const byte FlagShelletonSkull = 32;
        public const byte FlagWizardCharmed = 8;
        public const byte FlagDisplacerOutline = 8;
        public const byte FlagDisplacerOverrideMaterial = 16;
        public const byte FlagDisplacerImage = 32;
        private const byte DisplacerFlagMask = FlagDisplacerOutline | FlagDisplacerOverrideMaterial | FlagDisplacerImage;

        // 适配器编号就是线上契约的一部分：改编号 = 改协议。数值一旦发布不得复用。
        public const byte AdapterNone = 0;        // 保留：接收端按未知处理
        public const byte AdapterBloodbulon = 1;  // state 0/1/2 = Small/Medium/Large
        public const byte AdapterTBulon = 2;      // state 0/1/2 = Normal/Transforming/Enraged
        public const byte AdapterShelleton = 3;   // state 0/1 = Normal/SkullRegeneration
        public const byte AdapterGripMaster = 4;  // state 0/1 = NotEnemy/Enemy
        public const byte AdapterTransform = 5;   // state 0..3 = None/InTrans/Transformed/OutTrans
        public const byte AdapterKeybullet = 6;   // state 0..3 = Idle/Fleeing/WaitingToDisappear/Disappearing
        public const byte AdapterDisplacer = 7;
        public const byte AdapterWizardSpin = 8;
        public const byte AdapterMask = AdapterBloodbulon | AdapterTBulon | AdapterShelleton
            | AdapterGripMaster | AdapterTransform | AdapterKeybullet | AdapterDisplacer | AdapterWizardSpin;

        public struct Record
        {
            public ushort id;
            public byte adapter;
            public byte state;
            public byte flags;
            public byte seq;
            public byte shadowAlpha;
        }

        public static bool AdapterKnown(byte adapter)
        {
            return adapter == AdapterBloodbulon || adapter == AdapterTBulon
                || adapter == AdapterShelleton || adapter == AdapterGripMaster
                || adapter == AdapterTransform || adapter == AdapterKeybullet || adapter == AdapterDisplacer
                || adapter == AdapterWizardSpin;
        }

        public static byte[] Build(byte revision, Record[] records, int start, int count)
        {
            return BuildBatch(revision, records, start, count);
        }

        internal static byte[] BuildBatch(byte revision, IList<Record> records, int start, int count)
        {
            if (records == null) return null;
            if (count <= 0 || count > MaxRecords) return null;
            if (start < 0 || start > records.Count - count) return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = (byte)count;
            packet[6] = revision;
            packet[7] = 0;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record.adapter, record.flags, record.seq, record.shadowAlpha)) return null;
                int off = HeaderSize + i * RecordSize;
                ProjectileWire.WriteUInt16(packet, off, record.id);
                packet[off + 2] = record.adapter;
                packet[off + 3] = record.state;
                packet[off + 4] = record.flags;
                packet[off + 5] = record.seq;
                packet[off + 6] = record.shadowAlpha;
            }
            return packet;
        }

        public static bool TryRead(byte[] data, int index, out Record record)
        {
            record = default(Record);
            if (data == null || index < 0) return false;
            if (data.Length < HeaderSize + RecordSize) return false;
            if (index >= data.Length || index >= data[5]) return false;
            int off = HeaderSize + index * RecordSize;
            if (off + RecordSize > data.Length) return false;
            record.id = BitConverter.ToUInt16(data, off + 0);
            record.adapter = data[off + 2];
            record.state = data[off + 3];
            record.flags = data[off + 4];
            record.seq = data[off + 5];
            record.shadowAlpha = data[off + 6];
            return data[off + 7] == 0 && ValidRecord(record.adapter, record.flags, record.seq, record.shadowAlpha);
        }

        // 严格长度 + revision + 保留字节 + adapter/flags/seq 白名单：截断的包绝不半解码成「某几种形态」。
        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize) return false;
            if (BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic) return false;
            if (data[packetOffset + 4] != Message) return false;
            if (data[packetOffset + 7] != 0) return false;
            int count = data[packetOffset + 5];
            if (count <= 0 || count > MaxRecords) return false;
            if (data[packetOffset + 6] != revision) return false;
            if (packetLength != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                if (data[packetOffset + off + 7] != 0 || !ValidRecord(data[packetOffset + off + 2], data[packetOffset + off + 4], data[packetOffset + off + 5], data[packetOffset + off + 6]))
                    return false;
            }
            return true;
        }

        // 状态名（日志与回执用；也用于把「两端读到同一个值」写成可核对的字符串）。
        public static string StateName(byte adapter, byte state)
        {
            switch (adapter)
            {
                case AdapterBloodbulon:
                    return state == 0 ? "Small" : state == 1 ? "Medium" : state == 2 ? "Large" : "?" + state;
                case AdapterTBulon:
                    return state == 0 ? "Normal" : state == 1 ? "Transforming" : state == 2 ? "Enraged" : "?" + state;
                case AdapterShelleton:
                    return state == 0 ? "Normal" : state == 1 ? "SkullRegeneration" : "?" + state;
                case AdapterGripMaster:
                    return state == 0 ? "NotEnemy" : state == 1 ? "Enemy" : "?" + state;
                case AdapterTransform:
                    return state == 0 ? "None" : state == 1 ? "InTrans"
                        : state == 2 ? "Transformed" : state == 3 ? "OutTrans" : "?" + state;
                case AdapterKeybullet:
                    return state == 0 ? "Idle" : state == 1 ? "Fleeing"
                        : state == 2 ? "WaitingToDisappear" : state == 3 ? "Disappearing" : "?" + state;
                case AdapterDisplacer: return "Fade(" + state + "/255)";
                case AdapterWizardSpin:
                    return state == 0 ? "None" : state == 1 ? "Spawn"
                        : state == 2 ? "Prefire" : state == 3 ? "Fire" : "?" + state;
                default:
                    return "none";
            }
        }

        public static string AdapterName(byte adapter)
        {
            switch (adapter)
            {
                case AdapterBloodbulon: return "bloodbulon";
                case AdapterTBulon: return "tbulon";
                case AdapterShelleton: return "shelleton";
                case AdapterGripMaster: return "gripmaster";
                case AdapterTransform: return "transform";
                case AdapterKeybullet: return "keybullet";
                case AdapterDisplacer: return "displacer";
                case AdapterWizardSpin: return "wizard-spin";
                default: return "none";
            }
        }

        // 接收端只接受这个适配器自己声明的状态范围：越界一律当未知，不贴。
        public static bool StateKnown(byte adapter, byte state)
        {
            switch (adapter)
            {
                case AdapterBloodbulon: return state <= 2;
                case AdapterTBulon: return state <= 2;
                case AdapterShelleton: return state <= 1;
                case AdapterGripMaster: return state <= 1;
                case AdapterTransform: return state <= 3;
                case AdapterKeybullet: return state <= 3;
                case AdapterDisplacer: return true;
                case AdapterWizardSpin: return state <= 3;
                default: return false;
            }
        }

        private static bool ValidRecord(byte adapter, byte flags, byte seq, byte shadowAlpha)
        {
            if (!AdapterKnown(adapter) || seq == 0) return false;
            if (adapter == AdapterDisplacer) return (flags & ~DisplacerFlagMask) == 0;
            int mask = FlagMask;
            if (adapter == AdapterWizardSpin) mask |= FlagWizardCharmed;
            if (adapter == AdapterShelleton && (flags & FlagShelletonHitboxes) != 0)
                mask |= FlagShelletonHitboxes | FlagShelletonBody | FlagShelletonSkull;
            return shadowAlpha == 0 && (flags & ~mask) == 0;
        }
    }
}
