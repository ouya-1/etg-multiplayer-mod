using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    // P5-6：20 项终值 + stat23 去除本端 Turbo 的有效贡献，定长消息及离线规则层。
    //
    // 为什么发终值：发的是 `PlayerStats.RecalculateStats` 之后 `StatValues[]` 里的值
    // （`GetStatValue`，`decompiled/PlayerStats.cs:63,145-148`），不传修饰符分解。反向语义
    // （Accuracy / ReloadSpeed 越高越差）与取整（AdditionalShotPiercing 向下、AmmoCapacityMultiplier
    // 四舍五入）**只在消费者侧解释**；传终值也就不会出现两端各自重算导致的漂移。
    // `GetStatModifier`（`:151-160`，StatValues/BaseStatValues）**不用于传输**：除零与语义都不稳。
    //
    // 索引表按 `decompiled/PlayerStats.cs:7-40` 的 `StatType` 实测（**31** 项，索引 0..30）写死
    // 21 个：`Curse`（14）不在其中 —— 它的权威仍在 vitals 核心记录偏移 2 的既有字节上（P5-1），
    // 不重复承载。顺序固定，`Validate` 把"索引漂移"当非法包拒掉（防的是枚举被改而线上悄悄变形）。
    //
    // 这个文件 **UnityEngine-free**：同一份源码既编进插件，也被离线自检直接编译来跑断言
    // （与 `src/EtgMultiplayerGoopWire.cs` 同例）⇒ 产品与断言共用同一份字节布局。
    //
    //   MsgPlayerStats 0x94（client → host，floor 作用域，113 字节）
    //     [0..3] magic u32 | [4] 0x94 | [5] slot | [6] count(=21) | [7] ProtocolRevision
    //     [8+5i .. 12+5i] = { statIndex u8, value f32 小端 }，i = 0..20
    //
    //   MsgPlayerStatsSnapshot 0x95（host → all，floor 作用域，12 + 109×count 字节）
    //     [0..3] magic | [4] 0x95 | [5] 0 | [6] count(≤4) | [7] ProtocolRevision | [8..11] revision u32
    //     每条记录 109 字节 = { slot u8, count u8(=21), reserved u16(=0), 21 × {idx u8, f32} }
    //
    // ChargeAmountMultiplier、stat23贡献依次追加在原19项之后；长度与count变化需要兼容代隔离。
    public static class PlayerStatsWire
    {
        public const byte MsgPlayerStats = 0x94;
        public const byte MsgPlayerStatsSnapshot = 0x95;

        public const int StatIndexCount = 21;
        public const int ChargeAmountPosition = 19;
        public const int EnemyProjectileSpeedPosition = 20;
        public const int RecordSize = StatIndexCount * 5;
        public const int HeaderSize = 8;
        public const int PacketSize = HeaderSize + RecordSize;
        public const byte CountValue = (byte)StatIndexCount;

        public const int SnapshotHeaderSize = 12;
        public const int SnapshotRecordSize = 4 + RecordSize;
        // 4 人拓扑（`MaxPeers = 3`）⇒ 槽位 0..3，最多 4 条记录。
        public const int MaxSnapshotRecords = 4;

        // 终值的合法域。原生属性都在 1e3 量级以内（命中盒尺寸那条纪律取 10，生命取 1000），
        // 这里留足四个数量级：越界只可能是线路损坏，不是"某个效果太强"。
        public const float MaxAbsValue = 1e6f;

        // 21 个索引，顺序即线上顺序。Curse(14) 不在其中（见文件头）。
        private static readonly byte[] indices = new byte[]
        {
            0,  // MovementSpeed
            1,  // RateOfFire
            2,  // Accuracy（越高越差，消费者侧解释）
            3,  // Health
            4,  // Coolness
            5,  // Damage
            6,  // ProjectileSpeed
            8,  // AdditionalItemCapacity
            9,  // AmmoCapacityMultiplier（四舍五入，消费者侧解释）
            10, // ReloadSpeed（越高越差，消费者侧解释）
            11, // AdditionalShotPiercing（向下取整，消费者侧解释）
            12, // KnockbackMultiplier
            15, // PlayerBulletScale
            16, // AdditionalClipCapacityMultiplier
            17, // AdditionalShotBounces
            18, // AdditionalBlanksPerFloor
            21, // DodgeRollDamage
            22, // DamageToBosses
            28, // DodgeRollSpeedMultiplier
            25,
            23,
        };

        private static readonly string[] names = new string[]
        {
            "movementSpeed", "rateOfFire", "accuracy", "health", "coolness", "damage",
            "projectileSpeed", "itemCapacity", "ammoCapacity", "reloadSpeed", "piercing",
            "knockback", "bulletScale", "clipCapacity", "bounces", "blanksPerFloor",
            "dodgeRollDamage", "damageToBosses", "dodgeRollSpeed", "chargeAmount", "enemyProjectileSpeedContribution",
        };

        public static int StatIndexAt(int position)
        {
            if (position < 0 || position >= StatIndexCount) return -1;
            return indices[position];
        }

        public static string StatNameAt(int position)
        {
            if (position < 0 || position >= StatIndexCount) return "?";
            return names[position];
        }

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // 写侧纪律：非有限值与越界值都**不得**进入载荷（同 `ReadVitalsCore` 的有限性纪律）。
        // 这里钳成 0 并计数（调用方报告被钳掉多少个），读侧则整包拒绝 —— 合规写者不可能造出
        // 非法值，所以线上出现非法值只可能是损坏。
        public static float Sanitize(float value)
        {
            if (!IsFinite(value)) return 0f;
            if (value > MaxAbsValue) return MaxAbsValue;
            if (value < -MaxAbsValue) return -MaxAbsValue;
            return value;
        }

        public static bool IsWithinDomain(float value)
        {
            return IsFinite(value) && value >= -MaxAbsValue && value <= MaxAbsValue;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct StatsWireBits
        {
            [FieldOffset(0)] public uint UINT;
            [FieldOffset(0)] public float FLOAT;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }
        private static void WriteStats(byte[] data, int at, uint value)
        {
            var bits = new StatsWireBits { UINT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
            data[at + 2] = bits.B2; data[at + 3] = bits.B3;
        }
        private static void WriteStats(byte[] data, int at, float value)
        {
            var bits = new StatsWireBits { FLOAT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
            data[at + 2] = bits.B2; data[at + 3] = bits.B3;
        }

        // 单个槽位的上报包。`values` 按 `StatIndexAt(0..20)` 的顺序给出；短表按 0 补齐。
        public static byte[] Build(uint magic, int slot, float[] values, byte revision)
        {
            byte[] packet = new byte[PacketSize];
            WriteStats(packet, 0, magic);
            packet[4] = MsgPlayerStats;
            packet[5] = (byte)slot;
            packet[6] = CountValue;
            packet[7] = revision;
            for (int i = 0; i < StatIndexCount; i++)
            {
                int off = HeaderSize + i * 5;
                packet[off] = indices[i];
                float value = values != null && i < values.Length ? Sanitize(values[i]) : 0f;
                WriteStats(packet, off + 1, value);
            }
            return packet;
        }

        public static bool Validate(byte[] data, byte revision)
        {
            int slot;
            float[] values;
            return Decode(data, 0, data == null ? 0 : data.Length, revision, false, out slot, out values);
        }

        public static bool Read(byte[] data, byte revision, out int slot, out float[] values)
        {
            if (!Decode(data, 0, data == null ? 0 : data.Length, revision, true, out slot, out values))
            {
                slot = -1;
                values = null;
                return false;
            }
            return true;
        }

        internal static bool ValidateRange(byte[] data, int offset, int length, byte opcode, byte revision)
        {
            if (opcode == MsgPlayerStatsSnapshot)
            {
                uint snapshotRevision;
                return DecodeSnapshot(data, offset, length, revision, out snapshotRevision, null);
            }
            int slot;
            float[] values;
            return Decode(data, offset, length, revision, false, out slot, out values);
        }

        private static bool Decode(byte[] data, int offset, int length, byte revision, bool materialize,
            out int slot, out float[] values)
        {
            slot = -1;
            values = null;
            if (length != PacketSize) return false;
            if (data[offset + 4] != MsgPlayerStats || data[offset + 6] != CountValue || data[offset + 7] != revision) return false;
            if (data[offset + 5] > MaxSnapshotRecords - 1) return false;
            float[] decoded = materialize ? new float[StatIndexCount] : null;
            for (int i = 0; i < StatIndexCount; i++)
            {
                int off = offset + HeaderSize + i * 5;
                if (data[off] != indices[i]) return false;      // 索引漂移 ⇒ 整包非法
                float value = BitConverter.ToSingle(data, off + 1);
                if (!IsWithinDomain(value)) return false;       // 非有限 / 越界 ⇒ 整包非法
                if (materialize) decoded[i] = value;
            }
            slot = data[offset + 5];
            values = decoded;
            return true;
        }

        // 主机 → 全体的逐槽位镜像（落地/对账用）。`slots[i]` 与 `values[i]` 成对；
        // `count` 是有效对数（≤ MaxSnapshotRecords），槽位必须严格递增（读侧按同一判据）。
        public static byte[] BuildSnapshot(uint magic, uint revision, byte protocolRevision,
            int[] slots, float[][] values, int count)
        {
            if (count < 0) count = 0;
            if (count > MaxSnapshotRecords) count = MaxSnapshotRecords;
            byte[] packet = new byte[SnapshotHeaderSize + count * SnapshotRecordSize];
            WriteStats(packet, 0, magic);
            packet[4] = MsgPlayerStatsSnapshot;
            packet[5] = 0;
            packet[6] = (byte)count;
            packet[7] = protocolRevision;
            WriteStats(packet, 8, revision);
            for (int r = 0; r < count; r++)
            {
                int off = SnapshotHeaderSize + r * SnapshotRecordSize;
                int slot = slots != null && r < slots.Length ? slots[r] : 0;
                packet[off] = (byte)slot;
                packet[off + 1] = CountValue;
                packet[off + 2] = 0;
                packet[off + 3] = 0;
                float[] row = values != null && r < values.Length ? values[r] : null;
                for (int i = 0; i < StatIndexCount; i++)
                {
                    int at = off + 4 + i * 5;
                    packet[at] = indices[i];
                    float value = row != null && i < row.Length ? Sanitize(row[i]) : 0f;
                    WriteStats(packet, at + 1, value);
                }
            }
            return packet;
        }

        public static bool ValidateSnapshot(byte[] data, byte revision)
        {
            uint snapshotRevision;
            return DecodeSnapshot(data, 0, data == null ? 0 : data.Length, revision, out snapshotRevision, null);
        }

        public static bool ReadSnapshot(byte[] data, byte revision, out uint snapshotRevision,
            Dictionary<int, float[]> into)
        {
            if (into == null) into = new Dictionary<int, float[]>();
            into.Clear();
            return DecodeSnapshot(data, 0, data == null ? 0 : data.Length, revision, out snapshotRevision, into);
        }

        private static bool DecodeSnapshot(byte[] data, int offset, int length, byte revision, out uint snapshotRevision,
            Dictionary<int, float[]> into)
        {
            snapshotRevision = 0u;
            if (length < SnapshotHeaderSize) return false;
            if (data[offset + 4] != MsgPlayerStatsSnapshot || data[offset + 7] != revision) return false;
            if (data[offset + 5] != 0) return false;
            int count = data[offset + 6];
            if (count < 0 || count > MaxSnapshotRecords) return false;
            if (length != SnapshotHeaderSize + count * SnapshotRecordSize) return false;
            snapshotRevision = BitConverter.ToUInt32(data, offset + 8);
            int previousSlot = -1;
            for (int r = 0; r < count; r++)
            {
                int off = offset + SnapshotHeaderSize + r * SnapshotRecordSize;
                int slot = data[off];
                if (slot < 0 || slot > MaxSnapshotRecords - 1) return false;
                if (slot <= previousSlot) return false;         // 严格递增、不得重复
                previousSlot = slot;
                if (data[off + 1] != CountValue) return false;
                if (data[off + 2] != 0 || data[off + 3] != 0) return false;   // 保留位必须为 0
                float[] row = into == null ? null : new float[StatIndexCount];
                for (int i = 0; i < StatIndexCount; i++)
                {
                    int at = off + 4 + i * 5;
                    if (data[at] != indices[i]) return false;
                    float value = BitConverter.ToSingle(data, at + 1);
                    if (!IsWithinDomain(value)) return false;
                    if (row != null) row[i] = value;
                }
                if (into != null) into[slot] = row;
            }
            return true;
        }

        // 逐槽位哈希：把 21 个值的**位型**折成一个 u64（FNV-1a），只用于诊断与夹具对账
        // （"这一槽变了、那一槽没变"）。float→double 是有损注入的双射（每个 float 对应一个
        // 唯一 double），所以两条不同的在线值不会哈希到一起，而且这个转换不分配。
        public static ulong HashOf(float[] values)
        {
            if (values == null) return 0UL;
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < values.Length; i++)
            {
                long bits = BitConverter.DoubleToInt64Bits((double)values[i]);
                for (int b = 0; b < 8; b++)
                {
                    hash ^= (byte)(bits >> (b * 8));
                    hash *= 1099511628211UL;
                }
            }
            return hash;
        }

        public static string HashText(float[] values)
        {
            return HashOf(values).ToString("x16");
        }
    }

    // 主机侧的**每槽位终值表**（P5-6）。纯数据、Unity-free，所以离线自检直接跑这一份：
    // 产品里"收下一条上报 → 更新自己那一槽"的语义与断言驱动的是同一个类。
    //
    // 上行布局没有给 u32 序号留位置，所以这里按"最后写者胜"收敛，并用"值未变则不动 revision"做去重。
    // 代价与纠正路径：UDP 乱序时陈旧上报可能把槽位写回旧值；主机每 0.2 秒重发全快照，
    // 属性所属端见 self drift 后强制补发（上行仍至少间隔 0.25 秒）。普通上行仍按重算事件去重，
    // 不是每 0.25 秒无条件上报；客户端拒旧快照版本，同版本仍可触发 self drift 对账。
    public sealed class PlayerStatsTable
    {
        private readonly int maxSlot;
        private readonly int statCount;
        private readonly Dictionary<int, float[]> bySlot = new Dictionary<int, float[]>();
        private readonly List<int> slotScratch = new List<int>();

        public PlayerStatsTable(int maxSlot, int statCount)
        {
            this.maxSlot = maxSlot < 0 ? 0 : maxSlot;
            this.statCount = statCount < 1 ? 1 : statCount;
        }

        public int Revision { get; private set; }
        public long Updates { get; private set; }
        public long Rejections { get; private set; }

        public int Count { get { return bySlot.Count; } }

        public bool Has(int slot)
        {
            return bySlot.ContainsKey(slot);
        }

        public void Remove(int slot)
        {
            if (bySlot.Remove(slot)) Revision++;
        }

        public byte[] Slots()
        {
            slotScratch.Clear();
            foreach (KeyValuePair<int, float[]> pair in bySlot) slotScratch.Add(pair.Key);
            slotScratch.Sort();
            byte[] result = new byte[slotScratch.Count];
            for (int i = 0; i < slotScratch.Count; i++) result[i] = (byte)slotScratch[i];
            return result;
        }

        // 一条上报的落地：槽位越界、行长度不符一律拒绝并计数（拒绝要可见，不能静默）。
        public bool Apply(int slot, float[] values)
        {
            if (slot < 0 || slot > maxSlot || values == null || values.Length != statCount)
            {
                Rejections++;
                return false;
            }
            float[] current;
            if (bySlot.TryGetValue(slot, out current) && current != null && SameValues(current, values))
                return false;                     // 值没变 ⇒ 不动 revision（去重）
            float[] row = new float[statCount];
            for (int i = 0; i < statCount; i++) row[i] = PlayerStatsWire.Sanitize(values[i]);
            bySlot[slot] = row;
            Updates++;
            Revision++;
            return true;
        }

        private static bool SameValues(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        public bool TryGet(int slot, float[] into)
        {
            float[] row;
            if (into == null || !bySlot.TryGetValue(slot, out row) || row == null) return false;
            int n = row.Length < into.Length ? row.Length : into.Length;
            for (int i = 0; i < n; i++) into[i] = row[i];
            return true;
        }

        public float[] ValuesFor(int slot)
        {
            float[] row;
            if (!bySlot.TryGetValue(slot, out row) || row == null) return null;
            float[] copy = new float[row.Length];
            Array.Copy(row, copy, row.Length);
            return copy;
        }

        public float ValueFor(int slot, int position, float defaultValue)
        {
            float[] row;
            return bySlot.TryGetValue(slot, out row) ? row[position] : defaultValue;
        }

        public ulong HashFor(int slot)
        {
            float[] row;
            return bySlot.TryGetValue(slot, out row) ? PlayerStatsWire.HashOf(row) : 0UL;
        }

        public void Clear()
        {
            bySlot.Clear();
            Revision = 0;
            Updates = 0;
            Rejections = 0;
        }

        // 夹具与诊断共用的一行：`st=[0:<hash>,1:-,...]:strevN:stnN:strejN`。哈希只覆盖 21 个值的
        // 位型，所以"只更新自己那一槽"这种断言不需要比浮点文本。
        // 键名带 `st` 前缀是**故意的**：诊断行里同时出现属性表与 meter 表，同名键（rev/n/rej）
        // 会让夹具分不清读的是哪一张表。
        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("st=[");
            for (int slot = 0; slot <= maxSlot; slot++)
            {
                if (slot > 0) sb.Append(',');
                float[] row;
                if (!bySlot.TryGetValue(slot, out row) || row == null) { sb.Append('-'); continue; }
                sb.Append(PlayerStatsWire.HashText(row));
            }
            sb.Append("]:strev").Append(Revision).Append(":stn").Append(bySlot.Count)
                .Append(":strej").Append(Rejections);
            return sb.ToString();
        }
    }
}
