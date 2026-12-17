using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dungeonator;
using EtgMultiplayerMod;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-26 的**纯逻辑**（不引用任何 UnityEngine 类型）：判定频率表、数值规则常量与两个包的
    // 线上布局 + 形状校验。放在这里而不是散进插件类，是为了让"同一份源码"既能编进插件、
    // 又能被离线夹具反射/合同套件直接断言（与 `EtgMultiplayerProtocol.cs` 里
    // `WireProtocol`/`GoopWire` 的既有做法同一个理由：**被测试的字节就是发布的字节**）。
    public static class JammedRules
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct WireBits
        {
            [FieldOffset(0)] public uint UInt32;
            [FieldOffset(0)] public ushort UInt16;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }
        private static void Write32(byte[] data, int offset, WireBits bits)
        {
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }
        private static void Write16(byte[] data, int offset, ushort value)
        {
            WireBits bits = new WireBits { UInt16 = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        public const byte MsgAssign = 0x90;      // host -> all（楼层作用域）
        public const byte MsgState = 0x91;       // host -> all（楼层作用域）

        // 0x90 布局（定长 32）：
        //   0..3 magic | 4 type | 5 epoch | 6 flags | 7 protocolRevision
        //   8..9 enemyId(u16) | 10..13 assignmentRevision(u32) | 14..15 floor(u16)
        //   16..19 curseMean(f32) | 20..23 roll(f32)
        //   24..27 healthMaxAfter(f32) | 28..31 healthMaxBefore(f32)
        public const int AssignSize = 32;
        // 0x91 布局（14 + 4×count）：
        //   0..3 magic | 4 type | 5 epoch | 6 count | 7 protocolRevision
        //   8..11 snapshotRevision(u32) | 12 chunk | 13 chunkCount
        //   14.. 记录：id(u16) | flags(u8) | 0(u8)
        public const int StateHeader = 14;
        public const int StateRecordSize = 4;
        public const int StatePerChunk = 48;
        public const int StateMaxChunks = 8;     // 最多 384 具同时 Jam（超出记 fallback，不再涨包长）

        public const byte FlagJammed = 0x01;
        public const byte FlagBoss = 0x02;
        public const byte FlagForced = 0x04;

        // 清单 P5-26 的数值规则（钉在原生 `BlackPhantomProperties` 上；见文件头的公式推导）。
        public const float NormalPercentIncrease = 2.5f;    // 1 + 2.5 = 3.5 ⇒ base × 3.5 + 10
        public const float NormalFlatIncrease = 10f;
        public const float BossPercentIncrease = 0.2f;      // 1 + 0.2 = 1.2 ⇒ base × 1.2 + 100
        public const float BossFlatIncrease = 100f;
        public const float NormalHealthCap = 175f;          // 原生再乘 `BaseLevelHealthModifier`（层倍率）
        public const float MovementSpeedMultiplier = 1.5f;  // 移速 +50%
        public const float CooldownMultiplier = 1f / 1.5f;  // 冷却 ×0.667 ⇒ 射速 +50%

        // 清单 P5-26 的频率表（两列：普通敌人 / Boss）。
        //   Curse  0 → 0%   / 0%
        //          1-2 → 1%  / 0%
        //          3-4 → 2%  / 0%
        //          5-6 → 5%  / 0%
        //          7-8 → 10% / 20%
        //          9   → 25% / 30%
        //          10+ → 50% / 50%
        // `curse` 是四人 Curse 的整数均值（`D34`/Mimic 同一口径，见 `JammedMeanCurse`）。
        public static float ChanceForCurse(int curse, bool boss)
        {
            if (curse <= 0) return 0f;
            if (!boss)
            {
                if (curse <= 2) return 0.01f;
                if (curse <= 4) return 0.02f;
                if (curse <= 6) return 0.05f;
                if (curse <= 8) return 0.10f;
                if (curse == 9) return 0.25f;
                return 0.50f;                     // 10+
            }
            // Boss：7 点以下**永不** Jam（这正是"Trigger Twins 在 7+ 才各自独立判定"的来源）。
            if (curse < 7) return 0f;
            if (curse < 9) return 0.20f;
            if (curse == 9) return 0.30f;
            return 0.50f;                         // 10+
        }

        // Jam 后血量的期望值（普通 `base × 3.5 + 10` 上限 `175 × 层倍率`；Boss `base × 1.2 + 100`）。
        // 只给夹具核对用；真正的施加仍在原生 `AIActor.BecomeBlackPhantom` 里。
        public static float ExpectedHealthAfter(bool boss, float baseHealth, float levelMultiplier)
        {
            if (boss) return baseHealth * (1f + BossPercentIncrease) + BossFlatIncrease;
            float normal = baseHealth * (1f + NormalPercentIncrease) + NormalFlatIncrease;
            float cap = NormalHealthCap * levelMultiplier;
            return normal < cap ? normal : cap;
        }

        public static byte[] BuildAssignPacket(byte epoch, uint revision, ushort floor, int id,
            bool jammed, bool boss, bool forced, float curseMean, float roll,
            float healthBefore, float healthAfter)
        {
            byte[] packet = new byte[AssignSize];
            Write32(packet, 0, new WireBits { UInt32 = WireProtocol.Magic });
            packet[4] = MsgAssign;
            packet[5] = epoch;
            byte flags = 0;
            if (jammed) flags |= FlagJammed;
            if (boss) flags |= FlagBoss;
            if (forced) flags |= FlagForced;
            packet[6] = flags;
            packet[7] = WireProtocol.Revision;
            Write16(packet, 8, (ushort)id);
            Write32(packet, 10, new WireBits { UInt32 = revision });
            Write16(packet, 14, floor);
            Write32(packet, 16, new WireBits { Single = curseMean });
            Write32(packet, 20, new WireBits { Single = roll });
            Write32(packet, 24, new WireBits { Single = healthAfter });
            Write32(packet, 28, new WireBits { Single = healthBefore });
            return packet;
        }

        public static byte[] BuildStatePacket(byte epoch, uint revision, System.Collections.Generic.IList<int> ids,
            System.Collections.Generic.IList<byte> flagsList, int chunk, int chunkCount, int start, int count)
        {
            byte[] packet = new byte[StateHeader + count * StateRecordSize];
            Write32(packet, 0, new WireBits { UInt32 = WireProtocol.Magic });
            packet[4] = MsgState;
            packet[5] = epoch;
            packet[6] = (byte)count;
            packet[7] = WireProtocol.Revision;
            Write32(packet, 8, new WireBits { UInt32 = revision });
            packet[12] = (byte)chunk;
            packet[13] = (byte)chunkCount;
            for (int i = 0; i < count; i++)
            {
                byte flags = FlagJammed;
                if (flagsList != null && start + i < flagsList.Count) flags = flagsList[start + i];
                int offset = StateHeader + i * StateRecordSize;
                Write16(packet, offset, (ushort)ids[start + i]);
                packet[offset + 2] = flags;
                packet[offset + 3] = 0;
            }
            return packet;
        }

        // 完整性：定长 32、版本一致、epoch 非 0（0 = "还不知道本局"，永远不是合法发布值）。
        public static bool IsAssignShape(byte[] data, byte protocolRevision)
        {
            return IsAssignShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsAssignShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length != AssignSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgAssign || data[7] != protocolRevision) return false;
            if (data[5] == 0) return false;
            if ((data[6] & ~(FlagJammed | FlagBoss | FlagForced)) != 0) return false;
            return true;
        }

        // 完整性：长度必须**恰好**是 `14 + 4×count`（截断的包不许被半解码），分块号与块数都在界内。
        public static bool IsStateShape(byte[] data, byte protocolRevision)
        {
            return IsStateShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsStateShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length < StateHeader) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgState || data[7] != protocolRevision) return false;
            if (data[5] == 0) return false;
            int count = data[6];
            if (count > StatePerChunk) return false;
            if (data.Length != StateHeader + count * StateRecordSize) return false;
            if (data[13] < 1 || data[13] > StateMaxChunks) return false;
            if (data[12] >= data[13]) return false;
            return true;
        }
    }

    // P5-26 Jammed 系统（host 权威判定 + 客户端视觉重放）。
    //
    // 原生机制（反编译逐条核对，这是本模块的全部依据）：
    //   · 判定点唯一：`AIActor.CheckForBlackPhantomness()`（`decompiled/AIActor.cs:1885-1905`），
    //     只被 `AIActor.Start()` 调用一次（`:1024`）。它读的是**静态的** `PlayerStats.GetTotalCurse()`
    //     —— 在本 mod 的"一进程一玩家"拓扑下，那就是**这一端自己**的 Curse ⇒ 四端各自掷点、
    //     各自 Jam，是 Jam 位分歧的根源（`D19` 取消聚合后更明显）。清单 P5-26 因此裁定：
    //     判定改由 host 用**四人 Curse 均值**掷一次，结果广播。
    //   · 原生门禁（仅命中正式 Boss 的难度强黑可越过 Prevent，不改原字段）：`CompanionOwner == null && IsNormalEnemy && !PreventBlackPhantom`。
    //   · 强制 Jam 的通道：`ForceBlackPhantom`（`Double Lich` 第二只、召唤类行为）与
    //     **直接调用** `BecomeBlackPhantom()`（Bullet Hell 的 Boo 房 `BooRoomChallengeModifier`、
    //     `BuffEnemiesBehavior.JamEnemies`、`SpawningProjectile`/`SpawnEnemyOnDeath`/
    //     `SummonEnemyBehavior.cs:227`）。这些都不经过 `CheckForBlackPhantomness`，
    //     所以本模块的发布点是 `BecomeBlackPhantom` 的 postfix，而不是判定 prefix —— 任何
    //     "真的 Jam 了"的路径都会被广播，包括布局强制的那些。
    //   · 数值（`AIActor.BecomeBlackPhantom` `:1909-1937`）：
    //       `max = GetMaxHealth() × (1 + BonusPercent + GlobalPercent) + BonusFlat + GlobalFlat`，
    //       普通还要 `min(..., MaxTotalHealth × BaseLevelHealthModifier)`；速度 `× MovementSpeedMultiplier`；
    //       行为冷却 `CooldownScale /= CooldownMultiplier`（即射速 × 1/CooldownMultiplier）。
    //     本模块把这几项**钉成清单的公式**（见 `ApplyJammedGlobalRules`/`ApplyJammedRulesToActor`）：
    //       普通 `base × 3.5 + 10`（上限 `175 × 层倍率`） ⇒ 1 + 2.5 = 3.5；
    //       Boss `base × 1.2 + 100`                     ⇒ 1 + 0.2 = 1.2（原生默认值本来就是这对）。
    //   · 伤害（原生，本模块不重实现）：接触伤害在 `AIActor.OnCollision`（`decompiled/AIActor.cs:1738-1749`）
    //     —— Jammed 时 `damage = 1f`（**整颗心**）、`DamageCategory.BlackBullet`（护甲**每次只碎一片**）；
    //     爆炸/火焰等非接触来源走它们自己的 `ApplyDamage`，因此**不适用** Jam 的整颗心规则；
    //     `ConsumeTargetBehavior.cs:466` 同样是 "0.5 半心 → Jam 后 1 整心"。
    //     子弹侧的加害来自 `AIBulletBank`/`AIShooter` 读 `IsBlackPhantom` 生成黑弹（`ForceBlackBullet`）。
    //
    // 五个特殊性（都由上面的原生机制派生；本模块的职责是"不要打断它们"）：
    //   ① `Beholster` 在 Jam 后会更换攻击模式：`BeholsterRocketBehavior.cs:99`
    //      `num = IsBlackPhantom ? 2 : 1` ⇒ 2 个发射角 × 2 = **4 火箭**。本模块只要让这名 Boss
    //      正确地 Jam（Boss 表 + `jammedBossSpawns` 计数）即可，不额外写火箭逻辑。
    //   ② `Trigger Twins` 在 7+ curse **各自独立判定**：两个 twin 是两具独立的 `AIActor`，
    //      各走一次 `CheckForBlackPhantomness`；Boss 表在 <7 时是 0%、7+ 起才有概率（见
    //      `JamChanceForCurse`），所以"独立"是天然的逐敌人判定（`jammedTwinPairedRolls` 记录
    //      同房第二具 Boss 也掷了点，供夹具核对两具的 Jam 位确实可以不同）。
    //   ③ `Double Lich`：仅枪手过去的第一只 Lich 设置 PreventBlackPhantom（LichIntroDoer.cs:25-28）⇒
    //      永不 Jam；第二只 `ForceBlackPhantom = true`（`LichIntroDoer.cs:33`）⇒ 永远 Jam。
    //      两者分别落在这两个门禁上（`jammedPrevented` / `jammedForced`）。
    //   ④ `Advanced Dragun` 与 `High Dragun` 可独立 Jam：两次独立的 `AIActor` 生成 ⇒ 两次独立判定，
    //      与 ② 同一条代码路径（逐敌人掷点，没有任何"同房共享一次"的合并）。
    //   ⑤ Bullet Hell / Abbey 的若干房间**无视 curse 强制 Jam**：布局把手伸进 `ForceBlackPhantom`
    //      （召唤/弹体路径）或直接调 `BecomeBlackPhantom`（Boo 房逐帧翻转）。本模块读原生的决定，
    //      不自己猜布局：`ForceBlackPhantom` 走强制分支；直接调用走 `BecomeBlackPhantom` postfix。
    //      房间对象取不到时按计划要求"跳过并记 fallback"（`JAMMED-FORCED-FALLBACK`）。
    //
    // 协议（两个**加法型** opcode，不动 `WireProtocol.Revision`，与 0x8C/0x8D、0x8E/0x8F 同例）：
    //   · `MsgJammedAssign` (0x90) 主机 → 全体：**一具敌人**的 Jam 判定（幂等：就是当前状态）。
    //     带 `curseMean`/`roll`/`healthBefore`/`healthAfter`，夹具因此能从线上直接核对
    //     "血量 = base×3.5+10" 与"这一把真的掷了多少"。
    //   · `MsgJammedState` (0x91) 主机 → 全体：**整层的 Jam 集合**（分块、幂等、每 0.5s 心跳）。
    //     它有两条职责：晚加入/丢包的对端靠它自愈；以及"不在集合里 ⇒ 不 Jam"这条**清除**语义
    //     （单靠 0x90 的增减事件，一次丢包就会让某具复制体永远停在 Jam 外观上）。
    //   旧端不认识这两个类型，会在 `IsCompletePacket` / `IsWorldPayload` 两处静默丢掉，
    //   因此新旧混跑时本机制只在新端之间成立，不会把旧端拖进半懂的状态。
    public partial class EtgMultiplayerPlugin
    {
        // 线上布局、频率表与数值规则都在 `JammedRules`（同文件的 Unity-free 类）里：
        // 插件侧只留短别名，**真源只有一份**（离线夹具断言的也是它）。
        private const byte MsgJammedAssign = JammedRules.MsgAssign;
        private const byte MsgJammedState = JammedRules.MsgState;
        private const int JammedAssignSize = JammedRules.AssignSize;
        private const int JammedStateHeader = JammedRules.StateHeader;
        private const int JammedStateRecordSize = JammedRules.StateRecordSize;
        private const int JammedStatePerChunk = JammedRules.StatePerChunk;
        private const int JammedStateMaxChunks = JammedRules.StateMaxChunks;

        private const byte JammedFlagJammed = JammedRules.FlagJammed;
        private const byte JammedFlagBoss = JammedRules.FlagBoss;
        private const byte JammedFlagForced = JammedRules.FlagForced;

        // 心跳间隔：整层集合每 0.5s 重播一次（空包也只有 14 字节），这是丢包/晚加入的补发路径。
        private const float JammedBroadcastInterval = 0.5f;
        private const int JammedResendCount = 3;
        private const float JammedResendInterval = 0.5f;
        private const int JammedResendCapacity = 32;
        private const float JammedMirrorTtl = 10f;
        private const float JammedDecisionTtl = 5f;

        // #116：证据专用诊断（默认关；`ETGM_JAMMED_PROBE=1` 打开）。只读采样，不改变判定、
        // 发布包与宿主镜像语义；日志格式供后续合规原生窗逐端比对。
        private static readonly bool JammedProbeEnabled =
            Environment.GetEnvironmentVariable("ETGM_JAMMED_PROBE") == "1";

        // 判定上下文（`jammedDecisions`）里"这个 actor 没有可用实例 id"的哨兵。
        // 选 `int.MinValue` 而不是 `-1`：Unity 对**运行时对象**发的实例 id 是负数、幅值随分配次数
        // 增长（实机读到 `-104118`，见 `JAMMED-NOTE-PROBE`），也就是说小的负数（含 `-1`）都可能
        // 是真 id，拿 `-1` 当哨兵会把那具敌人的上下文吞掉；`int.MinValue` 要走到约 2^31 次分配才
        // 轮到（那之前 Unity 自己的"id 唯一"就已经不成立了），本进程内不可达。`0` 同样不是判据。
        // 同文件的 `jammedMirrorFloor` 早已用 `int.MinValue` 表示"未设置"，这里沿用同一约定。
        private const int JammedNoInstanceKey = int.MinValue;

        // ------------------------------------------------------------------
        // 判定表（host 权威，一次判定广播结果）
        // ------------------------------------------------------------------
        // 频率表与数值规则见 `JammedRules.ChanceForCurse` / `JammedRules.ExpectedHealthAfter`：
        //   Curse  0 → 0%   / 0%
        //          1-2 → 1%  / 0%
        //          3-4 → 2%  / 0%
        //          5-6 → 5%  / 0%
        //          7-8 → 10% / 20%
        //          9   → 25% / 30%
        //          10+ → 50% / 50%
        // `curse` 是四人 Curse 的整数均值（`D34`/Mimic 同一口径，见 `JammedMeanCurse`）。
        private static float JamChanceForCurse(int curse, bool boss)
        {
            return JammedRules.ChanceForCurse(curse, boss);
        }

        // 真正是静态的那几项（`Global*`）：只在进程内设置一次。
        // 原生默认 `GlobalPercentIncrease = 0.3`（⇒ base × 1.3 + 10），清单要 3.5 ⇒ 改成 2.5。
        private void ApplyJammedGlobalRules()
        {
            BlackPhantomProperties.GlobalPercentIncrease = JammedRules.NormalPercentIncrease;
            BlackPhantomProperties.GlobalFlatIncrease = JammedRules.NormalFlatIncrease;
            BlackPhantomProperties.GlobalBossPercentIncrease = JammedRules.BossPercentIncrease;
            BlackPhantomProperties.GlobalBossFlatIncrease = JammedRules.BossFlatIncrease;
            jammedState.RulesApplied = true;
        }

        // 逐具敌人那几项（`MaxTotalHealth`/`CooldownMultiplier`/`MovementSpeedMultiplier` 是
        // `BlackPhantomProperties` 的**实例**字段，`AIActor.BlackPhantomProperties` 是它的口袋）。
        private void ApplyJammedRulesToActor(AIActor actor)
        {
            if (actor == null) return;
            actor.BlackPhantomProperties.MaxTotalHealth = JammedRules.NormalHealthCap;
            actor.BlackPhantomProperties.CooldownMultiplier = JammedRules.CooldownMultiplier;
            actor.BlackPhantomProperties.MovementSpeedMultiplier = JammedRules.MovementSpeedMultiplier;
        }

        // ------------------------------------------------------------------
        // 状态
        // ------------------------------------------------------------------
        private sealed class JammedState
        {
            public float ProbeTimer;
            public int ProbeLogs;
            public int ProbeMirrors = -1;
            // ---- 权威判定（主机）/ 采纳（客户端） ----
            public byte RunEpoch = 1;         // 主机权威的"本层/本局"标识；复位 +1（0 = 未知，客户端专用）
            public byte AdoptedEpoch;         // 客户端已采纳的主机 epoch
            public byte StaleEpoch;           // 本端刚复位前的 epoch（它之后到达的包一律丢弃：id 空间已重开）
            public bool StaleEpochValid;
            public uint AssignRevision;       // 判定序号（单调；诊断/idempotency 用）
            public uint SnapshotRevision;     // 整层集合的版本号（分块归组用）
            public bool RulesApplied;
            public bool RunActive;
            public uint SeenSessionEpoch;     // 上一次看到的 `sessionEpoch`（换会话 = 换局）
            public bool LastRoleValid;
            public bool LastRoleClient;
            public Guid SeenWireSessionId;
            public int MirrorFloor = int.MinValue;   // 客户端：当前镜像表属于哪一层
            public float BroadcastTimer;
            public string ResetReason = "";
            public int Logged;
            public long MeanCurseRevision = -1;
            public readonly List<PendingJammedResend> Resends = new List<PendingJammedResend>();
            public readonly List<int> HostScratchIds = new List<int>();
            public readonly List<byte> HostScratchFlags = new List<byte>();
            public readonly List<int> ClientScratchIds = new List<int>();
            public readonly HashSet<int> SnapshotSet = new HashSet<int>();
            public readonly List<int> SnapshotIds = new List<int>();
            public int SnapshotChunks;
            public int SnapshotSeen;
            public long ForcedFallbacks;      // 强制 Jam 但取不到房间对象（按计划记 fallback）
            public long ClientSuppressed;     // 客户端被压掉的本地掷点
            public long Unregistered;         // 判定发生但还没拿到 wire id（无法命名广播）
            public long StatFailures;
            public long AssignSends;
            public long AssignSkips;
            public long AssignResends;
            public long AssignReceived;
            public long StateSends;
            public long StateSkips;
            public long StateReceived;
            public long StateApplies;
            public long StateOverflows;
            public long EpochDrops;           // 迟到的旧世代包被丢弃的次数（回绕感知，见 `HandleJammedState`）
            public long ReplayFailures;
            public long MeanCacheHits;
            public long RunsReset;
            public readonly Dictionary<string, int> BossRollsByRoom = new Dictionary<string, int>();
        }

        private readonly JammedState jammedState = new JammedState();
        // 均值缓存：同一个 `curseRevision` 内只算一次（`D34` 的均值只此一份实现，见 `JammedMeanCurse`）。
        private int jammedMeanCurse;

        // 客户端镜像（id → 该 id 的 Jam 状态）
        private sealed class JammedMirror
        {
            public bool jammed;
            public bool applied;              // `appliedJammed` 已经作用到复制体上
            public bool appliedJammed;        // 作用上去的那个值（与 `jammed` 不同就要重放）
            public int appliedInstance;       // 作用时复制体的实例 id（换了对象要重放）
            public int loggedInstance;        // 上次打印 JAMMED-REPLAY 时的实例 id（防止受击闪白重复刷屏）
            public bool loggedJammed;         // 上次打印 JAMMED-REPLAY 时的 jammed 状态
            public uint revision;
            public bool boss;
            public bool forced;
            public float curseMean = -1f;
            public float roll = -1f;
            public float healthBefore;
            public float healthAfter;
            public float storedAt;
            public bool shaderCaptured;       // 是否已抓取并改写过镜像的着色器
            public Shader originalShader;
            public int shaderInstance;
            public tk2dBaseSprite shaderSprite;
            public Material appliedMaterial;
            public Shader appliedShader;
            public float nextVisualCheck;
        }

        // 本模块刚判定过的一具敌人：postfix 发布时要带上"这一把掷了多少"。
        private sealed class JammedDecisionContext
        {
            public float curseMean;
            public float roll;
            public bool forced;
            public float healthBefore;
            public float at;
        }

        private struct PendingJammedResend
        {
            public byte[] packet;
            public float at;
            public int remaining;
        }

        private readonly Dictionary<int, JammedMirror> jammedMirrors = new Dictionary<int, JammedMirror>();
        private readonly Dictionary<int, JammedDecisionContext> jammedDecisions =
            new Dictionary<int, JammedDecisionContext>();

        // ---- 计数（夹具读取） ----
        private long jammedRolls;                // 主机掷点次数（一次生成一具）
        private long jammedSpawns;               // 判定为 Jam 的次数
        private long jammedStatApplications;     // 真的施加了 Jam 数值（血量/速度/冷却）的次数
        private long jammedBossSpawns;           // 其中是 Boss 的次数
        private long jammedBossRolls;
        private long jammedForced;               // 走 `ForceBlackPhantom` 强制分支的次数（布局/召唤）
        private long jammedPrevented;            // 被 `PreventBlackPhantom` 挡下的次数（Double Lich 第一只）
        private long jammedReplays;
        private long jammedHealthFormulaChecks;
        private long jammedHealthFormulaMismatches;
        private long jammedTwinPairedRolls;      // 同一房间里第二具（及以后）Boss 的掷点：证明"各自独立判定"

        // ------------------------------------------------------------------
        // Harmony 钩子
        // ------------------------------------------------------------------
        private void InstallJammedHooks(Harmony harmony)
        {
            InstallTrace("---- jammed install begin pid="
                + System.Diagnostics.Process.GetCurrentProcess().Id);
            // ① 判定归属：`AIActor.CheckForBlackPhantomness`（原生在这里读**本端自己**的 Curse）。
            //    prefix 返回 false = 本模块接管，那一次本地掷点不再发生（客户端因此永不重掷）。
            InstallPatch(harmony, "AIActor.CheckForBlackPhantomness", typeof(AIActor),
                "CheckForBlackPhantomness", "JammedDecisionPrefix", null);
            // ② 发布点：所有"真的 Jam 了"的路径最终都走 `BecomeBlackPhantom`（含布局强制/召唤）。
            InstallPatch(harmony, "AIActor.BecomeBlackPhantom", typeof(AIActor), "BecomeBlackPhantom",
                "JammedBecomePrefix", "JammedBecomePostfix");
            InstallPatch(harmony, "AIActor.UnbecomeBlackPhantom", typeof(AIActor), "UnbecomeBlackPhantom",
                null, "JammedUnbecomePostfix");
            ApplyJammedGlobalRules();
        }

        public static bool JammedDecisionPrefix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            try { return !plugin.JammedDecide(__instance); }
            catch (Exception e)
            {
                // 联机时不能因异常再掷一次，也不能让客机回退到本地判定。
                plugin.LogBoth("jammed decision failed: " + e.Message);
                return !plugin.sessionStarted;
            }
        }

        // Remove the elite factor before M3 records the pre-jam maximum for unjamming.
        [HarmonyPriority(Priority.First)]
        public static void JammedBecomePrefix(AIActor __instance)
        {
            if (Instance != null) Instance.RevokeEliteForJam(__instance);
        }

        public static void JammedBecomePostfix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try { plugin.NoteJammedBecame(__instance, true); }
            catch (Exception e) { plugin.LogBoth("jammed become note failed: " + e.Message); }
        }

        private static void RestoreOverwrittenJamCooldown(AIActor actor, float beforeJam)
        {
            BehaviorSpeculator behavior = actor.behaviorSpeculator;
            if (behavior == null) return;
            // Native unjam multiplies by the inverse jam rate. If freeze or thaw replaced
            // the jammed scale outright, undo just that extra multiply, not the slow.
            float multiplier = actor.BlackPhantomProperties.CooldownMultiplier;
            float observed = behavior.CooldownScale / multiplier;
            float freezeScale = actor.IsFrozen ? 0f : Mathf.Clamp01((100f - actor.FreezeAmount) / 100f);
            if (Mathf.Approximately(observed, freezeScale))
                behavior.CooldownScale = freezeScale;
            else if (!Mathf.Approximately(behavior.CooldownScale, beforeJam))
                behavior.CooldownScale = observed;
        }

        public static void JammedUnbecomePostfix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            // Restore before capturing healthAfter for the authoritative assignment.
            plugin.RestoreDifficultyAfterJam(__instance);
            try { plugin.NoteJammedBecame(__instance, false); }
            catch (Exception e) { plugin.LogBoth("jammed unbecome note failed: " + e.Message); }
        }

        // 返回 true = 本模块接管（跳过原版那一次掷点）。
        private bool JammedDecide(AIActor actor)
        {
            // 只在联机会话里改写语义：单机（没有会话）保持原版行为。
            if (!sessionStarted || (!hosting && !IsClient)) return false;

            // 客户端**不重掷**：本地生成/实例化的敌人一律不参与判定，Jam 位只来自主机广播
            // （`HandleJammedAssign`/`HandleJammedState`）。否则四端会用各自的 Curse 掷出不同结果。
            if (IsClient)
            {
                jammedState.ClientSuppressed++;
                return true;
            }

            // Keep companions and non-enemies outside the difficulty path.
            HealthHaver haver = actor.healthHaver;
            int id = EnemyIdForActor(actor);
            if (actor.CompanionOwner != null || !actor.IsNormalEnemy) return true;
            bool boss = IsDifficultyBossActor(actor);
            RunDifficultyRules rules = GetActiveFloorDifficultyRules();
            bool eligibleForBossJam = boss && !haver.IsSubboss && EligibleForDifficultyBossJam(actor, rules);
            bool forceByDifficulty = DifficultyScalingPolicy.ShouldForceJamBoss(eligibleForBossJam, rules);
            // AIActor checks Prevent only in CheckForBlackPhantomness, not BecomeBlackPhantom.
            // Never clear it. Native forces (including Double Lich) and ordinary rolls still respect it.
            if (actor.PreventBlackPhantom && !forceByDifficulty)
            {
                jammedPrevented++;
                JammedDiag(id, 0, -1f, false);
                return true;
            }

            bool forced = actor.ForceBlackPhantom || forceByDifficulty;
            int curseMean = JammedMeanCurse();
            float chance = DifficultyScalingPolicy.ComputeEffectiveJamChance(
                JamChanceForCurse(curseMean, boss), boss, eligibleForBossJam, rules);
            float roll = -1f;      // -1 = 没有掷（强制分支）：`||` 短路保持原生同一条随机数序列
            bool jam;
            if (forced)
            {
                jammedForced++;
                if (actor.ParentRoom == null)
                {
                    jammedState.ForcedFallbacks++;
                    if (jammedState.Logged < 24)
                    {
                        jammedState.Logged++;
                        LogBoth("JAMMED-FORCED-FALLBACK: no room layout for key=" + id
                            + " --> treated as forced");
                    }
                }
                jam = true;
            }
            else
            {
                roll = UnityEngine.Random.value;
                jam = chance >= 1f || roll < chance;
            }

            jammedRolls++;
            if (boss)
            {
                jammedBossRolls++;
                NoteJammedBossRoomRoll(actor);
            }
            if (jam)
            {
                float healthBefore = haver != null ? haver.GetMaxHealth() : 0f;
                JammedDecisionContext context = new JammedDecisionContext();
                context.curseMean = curseMean;
                context.roll = roll;
                context.forced = forced;
                context.healthBefore = healthBefore;
                context.at = Time.unscaledTime;
                int key = actor.gameObject != null ? actor.gameObject.GetInstanceID() : JammedNoInstanceKey;
                // 有效性判据是"不等于哨兵"，**不是** `key >= 0`：Unity 的实例 id 对运行时对象通常是
                // 负数（实机 `-104118`），`>= 0` 会让每次判定都存不进来 ⇒ 0x90 包里的 `curseMean`/
                // `roll`/`healthBefore` 全变成哨兵默认值。
                if (key != JammedNoInstanceKey) jammedDecisions[key] = context;
                ApplyJammedRulesToActor(actor);
                try { actor.BecomeBlackPhantom(); }
                catch (Exception e)
                {
                    jammedState.StatFailures++;
                    if (key != JammedNoInstanceKey) jammedDecisions.Remove(key);
                    LogBoth("jammed become failed for key=" + id + ": " + e.Message);
                }
            }
            if (boss && jam) jammedBossSpawns++;
            if (jam) jammedSpawns++;
            JammedDiag(id, curseMean, roll, jam);
            return true;
        }

        // 同房第二具（及以后）Boss 的掷点：Trigger Twins / Advanced-与-High Dragun 的"各自独立判定"
        // 就落在这条逐敌人掷点上（没有任何"同房共享一次"的合并）。
        private void NoteJammedBossRoomRoll(AIActor actor)
        {
            RoomHandler room = actor.ParentRoom;
            string name = null;
            try { if (room != null) name = room.GetRoomName(); }
            catch (Exception) { }
            if (string.IsNullOrEmpty(name)) return;
            int count;
            if (!jammedState.BossRollsByRoom.TryGetValue(name, out count)) count = 0;
            jammedState.BossRollsByRoom[name] = count + 1;
            if (count > 0) jammedTwinPairedRolls++;
        }

        // 每次 Jam 判定一行（夹具读取的 token，格式固定）：
        //   JAMMED: key=<id> slot=<n> curseMean=<v> roll=<r> jammed=<0/1>
        // `roll=-1` 表示强制分支没有掷（与原生 `ForceBlackPhantom || Random.value < num` 的短路一致）。
        private void JammedDiag(int id, int curseMean, float roll, bool jammed)
        {
            LogBoth("JAMMED: key=" + id + " slot=" + mySlot
                + " curseMean=" + curseMean.ToString(CultureInfo.InvariantCulture)
                + " roll=" + roll.ToString("0.####", CultureInfo.InvariantCulture)
                + " jammed=" + (jammed ? 1 : 0));
        }

        // 四人 Curse 均值：复用 `D34`/Mimic 的**同一个**实现（`EtgMultiplayerVitals.AverageCurse`），
        // 并按 `curseRevision` 缓存 ⇒ 一次 Curse 变化只算一次，绝不另起一套聚合。
        private int JammedMeanCurse()
        {
            if (jammedState.MeanCurseRevision != curseRevision)
            {
                jammedState.MeanCurseRevision = curseRevision;
                jammedMeanCurse = AverageCurse();
            }
            else
            {
                jammedState.MeanCacheHits++;
            }
            return jammedMeanCurse;
        }

        // ------------------------------------------------------------------
        // 发布（主机）
        // ------------------------------------------------------------------
        private void NoteJammedBecame(AIActor actor, bool jammed)
        {
            if (IsClient) return;              // 客户端只重放主机广播，绝不自己发布
            if (!sessionStarted) return;
            int id = EnemyIdForActor(actor);
            if (id < 0)
            {
                jammedState.Unregistered++;
                return;
            }
            ApplyJammedRulesToActor(actor);
            JammedProbe("become", actor);
            HealthHaver haver = actor.healthHaver;
            JammedDecisionContext context = null;
            int key = actor.gameObject != null ? actor.gameObject.GetInstanceID() : JammedNoInstanceKey;
            // 与存上下文处同一判据（见 `JammedDecide`）：负数实例 id 必须能取到，否则 0x90 包回落哨兵。
            if (key != JammedNoInstanceKey && jammedDecisions.TryGetValue(key, out context)) jammedDecisions.Remove(key);
            bool boss = IsDifficultyBossActor(actor);
            float curseMean = context != null ? context.curseMean : -1f;
            float roll = context != null ? context.roll : -1f;
            bool forced = context != null ? context.forced : actor.ForceBlackPhantom;
            float healthBefore = context != null ? context.healthBefore : 0f;
            float healthAfter = haver != null ? haver.GetMaxHealth() : 0f;
            // 没有判定上下文（原生强制/直接调用路径）时反解 Jam 前的血量：只作诊断。
            if (context == null && healthAfter > 0f && !boss)
                healthBefore = Mathf.Max(0f, (healthAfter - JammedRules.NormalFlatIncrease)
                    / (1f + JammedRules.NormalPercentIncrease));
            if (jammed && context != null) CheckJammedHealthFormula(actor, boss, healthBefore, healthAfter);
            if (jammed) jammedStatApplications++;
            PublishJammedAssign(id, jammed, boss, forced, curseMean, roll, healthBefore, healthAfter);
        }

        // 验收③：普通被 Jam 的敌人血量应为 `base × 3.5 + 10`（上限 `175 × 层倍率`）、Boss 为 `base × 1.2 + 100`。
        // 只对"没有额外 Bonus"的敌人核对（个别 prefab 自带 `BonusHealthPercentIncrease`/`BonusHealthFlatIncrease`，
        // 那些是原版意图，不当作失配）。
        private void CheckJammedHealthFormula(AIActor actor, bool boss, float before, float after)
        {
            if (before <= 0f || after <= 0f) return;
            BlackPhantomProperties rules = actor != null ? actor.BlackPhantomProperties : null;
            if (rules != null && (!Mathf.Approximately(rules.BonusHealthPercentIncrease, 0f)
                || !Mathf.Approximately(rules.BonusHealthFlatIncrease, 0f))) return;
            float expected = JammedRules.ExpectedHealthAfter(boss, before, DifficultyLevelHealthModifier(actor));
            jammedHealthFormulaChecks++;
            if (Mathf.Abs(expected - after) > 0.05f) jammedHealthFormulaMismatches++;
        }

        private void PublishJammedAssign(int id, bool jammed, bool boss, bool forced, float curseMean,
            float roll, float healthBefore, float healthAfter)
        {
            jammedState.AssignRevision++;
            byte[] packet = BuildJammedAssignPacket(jammedState.RunEpoch, jammedState.AssignRevision,
                (ushort)Mathf.Max(0, hostFloorCounter), id, jammed, boss, forced, curseMean, roll,
                healthBefore, healthAfter);
            if (BroadcastWorldPacket(packet)) jammedState.AssignSends++;
            else jammedState.AssignSkips++;
            // 有界重发（照 E7/P3-2 描述符环的做法）：只有**真的发出**才消耗预算。
            while (jammedState.Resends.Count >= JammedResendCapacity) jammedState.Resends.RemoveAt(0);
            PendingJammedResend resend = new PendingJammedResend();
            resend.packet = packet;
            resend.at = Time.unscaledTime + JammedResendInterval;
            resend.remaining = JammedResendCount;
            jammedState.Resends.Add(resend);
        }

        // 两个组包函数都是**纯函数**（真源在 `JammedRules`）：本模块的线上布局因此能被离线夹具
        // 直接构造与断言（与 `EtgMultiplayerProtocol.cs` 的"同一份源码也编进离线合同套件"同一个理由）。
        private static byte[] BuildJammedAssignPacket(byte epoch, uint revision, ushort floor, int id,
            bool jammed, bool boss, bool forced, float curseMean, float roll,
            float healthBefore, float healthAfter)
        {
            return JammedRules.BuildAssignPacket(epoch, revision, floor, id, jammed, boss, forced,
                curseMean, roll, healthBefore, healthAfter);
        }

        // 整层 Jam 集合：分块、幂等、每 0.5s 重播。它同时承担"不在集合 ⇒ 不 Jam"的清除语义，
        // 也顺带把逐具敌人的数值规则钉上（同一次遍历，零额外成本）。
        private void BroadcastJammedSnapshot()
        {
            if (IsClient) return;
            jammedState.HostScratchIds.Clear();
            jammedState.HostScratchFlags.Clear();
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState state = kv.Value;
                AIActor actor = state != null ? state.actor : null;
                if (actor == null) continue;
                ApplyJammedRulesToActor(actor);
                if (!actor.IsBlackPhantom) continue;
                byte flags = JammedFlagJammed;
                if (IsDifficultyBossActor(actor)) flags |= JammedFlagBoss;
                if (actor.ForceBlackPhantom) flags |= JammedFlagForced;
                jammedState.HostScratchIds.Add(kv.Key);
                jammedState.HostScratchFlags.Add(flags);
            }
            int total = jammedState.HostScratchIds.Count;
            int chunks = total <= 0 ? 1 : (total + JammedStatePerChunk - 1) / JammedStatePerChunk;
            if (chunks > JammedStateMaxChunks)
            {
                // 超过 384 具同时 Jam 才会走到这里：记一笔并只发前 8 块（有界，绝不无界涨包长）。
                jammedState.StateOverflows++;
                chunks = JammedStateMaxChunks;
                if (jammedState.Logged < 32)
                {
                    jammedState.Logged++;
                    LogBoth("jammed snapshot overflow: " + total + " jammed, sending first "
                        + (chunks * JammedStatePerChunk));
                }
            }
            jammedState.SnapshotRevision++;
            for (int chunk = 0; chunk < chunks; chunk++)
            {
                int start = chunk * JammedStatePerChunk;
                int count = Mathf.Min(JammedStatePerChunk, Mathf.Max(0, total - start));
                byte[] packet = BuildJammedStatePacket(chunk, chunks, start, count);
                if (BroadcastWorldPacket(packet)) jammedState.StateSends++;
                else jammedState.StateSkips++;
            }
        }

        private byte[] BuildJammedStatePacket(int chunk, int chunkCount, int start, int count)
        {
            return BuildJammedStatePacket(jammedState.RunEpoch, jammedState.SnapshotRevision, jammedState.HostScratchIds,
                jammedState.HostScratchFlags, chunk, chunkCount, start, count);
        }

        private static byte[] BuildJammedStatePacket(byte epoch, uint revision, List<int> ids,
            List<byte> flagsList, int chunk, int chunkCount, int start, int count)
        {
            return JammedRules.BuildStatePacket(epoch, revision, ids, flagsList, chunk, chunkCount, start, count);
        }

        private void DrainJammedResends()
        {
            if (jammedState.Resends.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = jammedState.Resends.Count - 1; i >= 0; i--)
            {
                PendingJammedResend resend = jammedState.Resends[i];
                if (now < resend.at) continue;
                if (resend.remaining <= 0 || resend.packet == null)
                {
                    jammedState.Resends.RemoveAt(i);
                    continue;
                }
                resend.at = now + JammedResendInterval;
                if (!BroadcastWorldPacket(resend.packet))
                {
                    jammedState.Resends[i] = resend;      // 会话闸门挡掉：不消耗预算，稍后再试
                    continue;
                }
                jammedState.AssignResends++;
                resend.remaining--;
                jammedState.Resends[i] = resend;
            }
        }

        // ------------------------------------------------------------------
        // 客户端：重放主机的判定
        // ------------------------------------------------------------------
        private void HandleJammedAssign(byte[] data)
        {
            if (!IsClient) return;
            if (data == null || data.Length != JammedAssignSize || data[7] != ProtocolRevision) return;
            byte epoch = data[5];
            if (epoch == 0) return;
            // 本端刚复位（换层/重开）时，复位前及更早的 epoch 一律丢弃：id 空间已经重开。
            if (jammedState.StaleEpochValid && unchecked((sbyte)(epoch - jammedState.StaleEpoch)) <= 0)
            {
                jammedState.EpochDrops++;
                return;
            }
            // 迟到的上一层/上一局包：换层只可能让 epoch 前进（`NextJammedRunId` 的 255→1 回绕
            // 也成立——`(sbyte)(1 - 255)` 是 +2，仍是"更新"），所以"落后于已采纳 epoch"的包一律
            // 丢弃、镜像表原样不动。判据与 P5-5 LotJ 的 `AcceptLordOfTheJammedState` 同口径。
            if (jammedState.AdoptedEpoch != 0 && epoch != jammedState.AdoptedEpoch
                && unchecked((sbyte)(epoch - jammedState.AdoptedEpoch)) < 0)
            {
                jammedState.EpochDrops++;
                return;
            }
            if (jammedState.AdoptedEpoch != 0 && epoch != jammedState.AdoptedEpoch)
            {
                jammedState.AdoptedEpoch = 0;
                ClearJammedMirrors("host epoch changed");
            }
            jammedState.StaleEpochValid = false;
            jammedState.AdoptedEpoch = epoch;
            jammedState.AssignReceived++;
            int id = BitConverter.ToUInt16(data, 8);
            byte flags = data[6];
            uint revision = BitConverter.ToUInt32(data, 10);
            JammedMirror mirror = EnsureJammedMirror(id);
            // 0x90 每条要重发 3 次（`JammedResendCount`），重发的是**原始包**。一次解除（`jammed=0`，
            // 新 revision）发出后，先前那条 `jammed=1` 的旧包还会在 0.5s 间隔上再投递几次；客机原本
            // 无条件采用，于是刚还原的复制体又闪回幻影约两帧。窗口 `j116-unjam2-20261106` 实测：
            // 客机 20:04:03.353 还原、.819 被旧包盖回 `jammed=1`、.846 才回到还原。
            // 判定序号本来就是单调的，这里只是让客机真的去比——比它旧的 assign 一律丢弃。
            if (mirror.revision != 0 && revision != 0 && revision < mirror.revision) return;
            mirror.jammed = (flags & JammedFlagJammed) != 0;
            mirror.boss = (flags & JammedFlagBoss) != 0;
            mirror.forced = (flags & JammedFlagForced) != 0;
            mirror.revision = revision;
            mirror.curseMean = BitConverter.ToSingle(data, 16);
            mirror.roll = BitConverter.ToSingle(data, 20);
            mirror.healthAfter = BitConverter.ToSingle(data, 24);
            mirror.healthBefore = BitConverter.ToSingle(data, 28);
            mirror.storedAt = Time.unscaledTime;
            ApplyJammedMirror(id, mirror);
        }

        private void HandleJammedState(byte[] data)
        {
            if (!IsClient) return;
            if (data == null || data.Length < JammedStateHeader || data[7] != ProtocolRevision) return;
            byte epoch = data[5];
            if (epoch == 0) return;
            if (jammedState.StaleEpochValid && unchecked((sbyte)(epoch - jammedState.StaleEpoch)) <= 0)
            {
                jammedState.EpochDrops++;
                return;
            }
            int count = data[6];
            int chunk = data[12];
            int chunkCount = data[13];
            if (count > JammedStatePerChunk) return;
            if (chunkCount < 1 || chunkCount > JammedStateMaxChunks || chunk >= chunkCount) return;
            if (data.Length != JammedStateHeader + count * JammedStateRecordSize) return;
            // 迟到的上一层/上一局包：换层只可能让 epoch 前进（`NextJammedRunId` 的 255→1 回绕
            // 也成立——`(sbyte)(1 - 255)` 是 +2，仍是"更新"），所以"落后于已采纳 epoch"的包一律
            // 丢弃、镜像表原样不动。判据与 P5-5 LotJ 的 `AcceptLordOfTheJammedState` 同口径。
            if (jammedState.AdoptedEpoch != 0 && epoch != jammedState.AdoptedEpoch
                && unchecked((sbyte)(epoch - jammedState.AdoptedEpoch)) < 0)
            {
                jammedState.EpochDrops++;
                return;
            }
            if (jammedState.AdoptedEpoch != 0 && epoch != jammedState.AdoptedEpoch)
            {
                jammedState.AdoptedEpoch = 0;
                ClearJammedMirrors("host epoch changed");
            }
            jammedState.StaleEpochValid = false;
            jammedState.AdoptedEpoch = epoch;
            jammedState.StateReceived++;
            uint revision = BitConverter.ToUInt32(data, 8);
            if (jammedState.SnapshotRevision != 0 && unchecked((int)(revision - jammedState.SnapshotRevision)) < 0) return;
            if (revision != jammedState.SnapshotRevision)
            {
                jammedState.SnapshotRevision = revision;
                jammedState.SnapshotChunks = chunkCount;
                jammedState.SnapshotSeen = 0;
                jammedState.SnapshotIds.Clear();
                jammedState.SnapshotSet.Clear();
            }
            if (chunkCount != jammedState.SnapshotChunks) return;
            int bit = 1 << chunk;
            if ((jammedState.SnapshotSeen & bit) != 0) return;   // 重复块
            jammedState.SnapshotSeen |= bit;
            for (int i = 0; i < count; i++)
            {
                int offset = JammedStateHeader + i * JammedStateRecordSize;
                int id = BitConverter.ToUInt16(data, offset);
                if (jammedState.SnapshotSet.Add(id)) jammedState.SnapshotIds.Add(id);
            }
            int expected = jammedState.SnapshotChunks >= 8 ? 0xFF : (1 << jammedState.SnapshotChunks) - 1;
            if ((jammedState.SnapshotSeen & expected) != expected) return;
            ApplyJammedSnapshotSet();
        }

        // 一份完整集合到达：集合内的 = Jam；集合外**已经知道过**的 id = 不 Jam（清除语义）。
        private void ApplyJammedSnapshotSet()
        {
            jammedState.StateApplies++;
            for (int i = 0; i < jammedState.SnapshotIds.Count; i++)
            {
                int id = jammedState.SnapshotIds[i];
                JammedMirror mirror = EnsureJammedMirror(id);
                mirror.jammed = true;
                mirror.storedAt = Time.unscaledTime;
                ApplyJammedMirror(id, mirror);      // 内部按"值是否真的变了"决定重放与否
            }
            jammedState.ClientScratchIds.Clear();
            foreach (KeyValuePair<int, JammedMirror> kv in jammedMirrors)
                if (kv.Value.jammed && !jammedState.SnapshotSet.Contains(kv.Key)) jammedState.ClientScratchIds.Add(kv.Key);
            for (int i = 0; i < jammedState.ClientScratchIds.Count; i++)
            {
                int id = jammedState.ClientScratchIds[i];
                JammedMirror mirror = jammedMirrors[id];
                mirror.jammed = false;
                mirror.storedAt = Time.unscaledTime;
                ApplyJammedMirror(id, mirror);
            }
        }

        private JammedMirror EnsureJammedMirror(int id)
        {
            JammedMirror mirror;
            if (jammedMirrors.TryGetValue(id, out mirror)) return mirror;
            mirror = new JammedMirror();
            jammedMirrors[id] = mirror;
            return mirror;
        }

        // 把一条 Jam 状态作用到本端的复制体上（纯视觉重放：数值/伤害仍以主机为准）。
        private void ApplyJammedMirror(int id, JammedMirror mirror)
        {
            mirror.nextVisualCheck = Time.unscaledTime + 0.5f;
            EnemyState state;
            AIActor actor = null;
            if (enemyStates.TryGetValue(id, out state) && state != null) actor = state.actor;
            if (actor == null || actor.gameObject == null)
            {
                mirror.applied = false;
                return;                                  // 复制体还没建出来：下一拍再试
            }
            int instance = actor.gameObject.GetInstanceID();
            bool jammed = mirror.jammed;
            try
            {
                if (mirror.applied && mirror.appliedInstance == instance && mirror.appliedJammed == jammed
                    && JammedVisualCurrent(actor, mirror)) return;
                mirror.applied = false;
                // Capture before native BecomeBlackPhantom changes the same material.
                if (!PrepareJammedShader(actor, mirror)) return;
                // 先把原生冠军态摆正（`IsBlackPhantom` 是所有读取点的事实来源）。
                if (jammed && !actor.IsBlackPhantom)
                {
                    actor.BecomeBlackPhantom();
                    // #240：`BecomeBlackPhantom` 会按百分比抬上限（`decompiled/AIActor.cs:1926-1931`）。
                    // 如果主机的血量读数已经先落地，这一步会把复制体的上限再乘一次 ⇒ 立刻按主机读数
                    // 写回去，客机看到的上限始终等于主机，而不是"主机读数 × 本地 Jam 倍率"。
                    ReapplyEnemyHealthMirror(id, actor);
                }
                else if (!jammed && actor.IsBlackPhantom)
                {
                    actor.UnbecomeBlackPhantom();
                    ReapplyEnemyHealthMirror(id, actor);
                }
                if (actor.IsBlackPhantom != jammed || !MirrorJammedShader(actor, jammed, mirror)) return;
            }
            catch (Exception e)
            {
                mirror.applied = false;
                jammedState.ReplayFailures++;
                if (jammedState.Logged < 40)
                {
                    jammedState.Logged++;
                    LogBoth("jammed replay state/material failed key=" + id + ": " + e.Message);
                }
                return;
            }
            mirror.applied = true;
            mirror.appliedJammed = jammed;
            mirror.appliedInstance = instance;
            jammedReplays++;
            // 每条重放一行（与主机那一条 `JAMMED:` 配对）：夹具因此能逐端比对"同一次生成的 Jam 位一致"
            // （验收②），以及"客户端拿到的正是主机算出来的数值"。同一实例同状态只打一次，防止受击闪白刷屏。
            if (mirror.loggedInstance != instance || mirror.loggedJammed != jammed)
            {
                mirror.loggedInstance = instance;
                mirror.loggedJammed = jammed;
                LogBoth("JAMMED-REPLAY: key=" + id + " slot=" + mySlot + " jammed=" + (jammed ? 1 : 0)
                    + " boss=" + (mirror.boss ? 1 : 0) + " forced=" + (mirror.forced ? 1 : 0)
                    + " curseMean=" + mirror.curseMean.ToString("0.##", CultureInfo.InvariantCulture)
                    + " roll=" + mirror.roll.ToString("0.####", CultureInfo.InvariantCulture)
                    + " hp=" + mirror.healthBefore.ToString("0.##", CultureInfo.InvariantCulture)
                    + "->" + mirror.healthAfter.ToString("0.##", CultureInfo.InvariantCulture));
            }
        }

        // 镜像敌人的 `healthHaver.bodySprites` 在客户端可能为空（同 `EtgMultiplayerEnemyStatus.cs:412`
        // 的已知限制），原生 `UpdateBlackPhantomShaders` 因此碰不到真正被渲染的那具 sprite：
        // 这里直接对镜像自己的 sprite 施加/还原同一组幻影材质参数。
        private bool PrepareJammedShader(AIActor actor, JammedMirror mirror)
        {
            tk2dBaseSprite sprite = actor.sprite;
            if (sprite == null || sprite.renderer == null) return false;
            int instance = actor.gameObject.GetInstanceID();
            if (mirror.shaderInstance != instance || mirror.shaderSprite != sprite)
            {
                mirror.shaderCaptured = false; // New native sprite owns its own baseline.
                mirror.originalShader = null;
                mirror.appliedMaterial = null;
                mirror.appliedShader = null;
                mirror.shaderInstance = instance;
                mirror.shaderSprite = sprite;
            }
            Material material = sprite.renderer.material;
            if (material == null || material.shader == null) return false;
            if (!mirror.shaderCaptured)
            {
                mirror.originalShader = material.shader;
                mirror.shaderCaptured = true;
            }
            return true;
        }

        private bool JammedVisualCurrent(AIActor actor, JammedMirror mirror)
        {
            if (actor.IsBlackPhantom != mirror.jammed || actor.sprite == null
                || actor.sprite != mirror.shaderSprite || actor.sprite.renderer == null
                || !actor.sprite.usesOverrideMaterial) return false;
            // Reading sharedMaterial verifies the bound material without creating another instance.
            Material material = actor.sprite.renderer.sharedMaterial;
            if (material == null || material != mirror.appliedMaterial || material.shader == null
                || material.shader != mirror.appliedShader) return false;
            if (!mirror.jammed) return material.shader == mirror.originalShader;
            Shader desired = actor.OverrideBlackPhantomShader != null ? actor.OverrideBlackPhantomShader
                : ShaderCache.Acquire("Brave/LitCutoutUberPhantom");
            if (desired == null || material.shader != desired) return false;
            if (actor.OverrideBlackPhantomShader != null) return true;
            return actor.BlackPhantomProperties != null
                && (!material.HasProperty("_PhantomGradientScale")
                    || material.GetFloat("_PhantomGradientScale") == actor.BlackPhantomProperties.GradientScale)
                && (!material.HasProperty("_PhantomContrastPower")
                    || material.GetFloat("_PhantomContrastPower") == actor.BlackPhantomProperties.ContrastPower)
                && (!material.HasProperty("_ApplyFade") || material.GetFloat("_ApplyFade") == 0f);
        }

        private bool MirrorJammedShader(AIActor actor, bool jammed, JammedMirror mirror)
        {
            tk2dBaseSprite sprite = actor.sprite;
            if (sprite == null || sprite.renderer == null) return false;
            Material material = sprite.renderer.material;
            if (material == null) return false;
            Shader desired = jammed
                ? (actor.OverrideBlackPhantomShader != null ? actor.OverrideBlackPhantomShader
                    : ShaderCache.Acquire("Brave/LitCutoutUberPhantom"))
                : mirror.originalShader;
            if (desired == null) return false;
            sprite.usesOverrideMaterial = true;
            if (jammed)
            {
                material.shader = desired;
                if (actor.OverrideBlackPhantomShader == null)
                {
                    if (actor.BlackPhantomProperties == null) return false;
                    if (material.HasProperty("_PhantomGradientScale"))
                        material.SetFloat("_PhantomGradientScale", actor.BlackPhantomProperties.GradientScale);
                    if (material.HasProperty("_PhantomContrastPower"))
                        material.SetFloat("_PhantomContrastPower", actor.BlackPhantomProperties.ContrastPower);
                    if (material.HasProperty("_ApplyFade")) material.SetFloat("_ApplyFade", 0f);
                }
            }
            else material.shader = mirror.originalShader;
            mirror.appliedMaterial = material;
            mirror.appliedShader = desired;
            return JammedVisualCurrent(actor, mirror);
        }

        private void ClearJammedMirrors(string reason)
        {
            jammedMirrors.Clear();
            jammedState.SnapshotIds.Clear();
            jammedState.SnapshotSet.Clear();
            jammedState.SnapshotSeen = 0;
            jammedState.SnapshotChunks = 0;
            jammedState.SnapshotRevision = 0;
            if (jammedState.Logged < 40)
            {
                jammedState.Logged++;
                LogBoth("jammed mirrors cleared (" + reason + ")");
            }
        }

        // ------------------------------------------------------------------
        // 每帧
        // ------------------------------------------------------------------
        // #116 evidence only. One bounded line per jammed actor plus up to 8 native body-sprite
        // lines, so a later compliant window can compare host `bodySprites` with the client's
        // mirrored part views. Never active unless `ETGM_JAMMED_PROBE=1`.
        private void JammedProbe(string tag, AIActor actor)
        {
            if (!JammedProbeEnabled || actor == null) return;
            int id = EnemyIdForActor(actor);
            if (id < 0) return;
            HealthHaver haver = actor.healthHaver;
            string main = "-";
            if (actor.sprite != null && actor.sprite.renderer != null
                && actor.sprite.renderer.sharedMaterial != null
                && actor.sprite.renderer.sharedMaterial.shader != null)
                main = actor.sprite.renderer.sharedMaterial.shader.name;
            int bodies = haver != null && haver.bodySprites != null ? haver.bodySprites.Count : -1;
            if (jammedState.ProbeLogs < 240)
            {
                jammedState.ProbeLogs++;
                LogBoth("JAMMED-PROBE: tag=" + tag + " role=" + (IsClient ? "B" : "A") + " slot=" + mySlot
                    + " id=" + id + " phantom=" + (actor.IsBlackPhantom ? 1 : 0) + " main=" + main
                    + " bodies=" + bodies + " " + BossChildrenJammedProbe(id));
            }
            if (haver == null || haver.bodySprites == null) return;
            for (int i = 0; i < haver.bodySprites.Count && i < 8 && jammedState.ProbeLogs < 240; i++)
            {
                tk2dBaseSprite body = haver.bodySprites[i];
                if (body == null) continue;
                string name = body.transform != null ? body.transform.name : "-";
                string shader = body.renderer != null && body.renderer.sharedMaterial != null
                    && body.renderer.sharedMaterial.shader != null
                    ? body.renderer.sharedMaterial.shader.name : "-";
                jammedState.ProbeLogs++;
                LogBoth("JAMMED-BODY: tag=" + tag + " id=" + id + " i=" + i + " sprite=" + name
                    + " shader=" + shader + " override=" + (body.usesOverrideMaterial ? 1 : 0));
            }
        }

        // Client-side periodic probe: mirror-table count changes (death prune / floor clear) and a
        // bounded per-second sample of the mirrored actors' actual materials.
        private void TickJammedProbe(float dt)
        {
            if (!JammedProbeEnabled) return;
            if (jammedMirrors.Count != jammedState.ProbeMirrors)
            {
                jammedState.ProbeMirrors = jammedMirrors.Count;
                if (jammedState.ProbeLogs < 240)
                {
                    jammedState.ProbeLogs++;
                    LogBoth("JAMMED-PROBE: tag=mirrors role=" + (IsClient ? "B" : "A")
                        + " count=" + jammedMirrors.Count);
                }
            }
            jammedState.ProbeTimer -= dt;
            if (jammedState.ProbeTimer > 0f) return;
            jammedState.ProbeTimer = 1f;
            int budget = 4;
            foreach (KeyValuePair<int, JammedMirror> entry in jammedMirrors)
            {
                if (budget <= 0 || jammedState.ProbeLogs >= 240) break;
                budget--;
                AIActor actor = null;
                EnemyState state;
                if (enemyStates.TryGetValue(entry.Key, out state) && state != null) actor = state.actor;
                if (actor == null) continue;
                JammedProbe("tick", actor);
            }
        }

        private void TickJammed(float dt)
        {
            if (!sessionStarted)
            {
                if (jammedState.RunActive || jammedState.AdoptedEpoch != 0 || jammedState.StaleEpochValid || jammedMirrors.Count > 0)
                    ClearJammedSessionEpochs("session ended");
                jammedState.LastRoleValid = false;
                jammedState.SeenWireSessionId = Guid.Empty;
                jammedState.SeenSessionEpoch = 0;
                return;
            }
            bool roleChanged = jammedState.LastRoleValid && jammedState.LastRoleClient != IsClient;
            bool wireChanged = jammedState.SeenWireSessionId != Guid.Empty
                && wireSessionId != Guid.Empty && jammedState.SeenWireSessionId != wireSessionId;
            jammedState.LastRoleValid = true;
            jammedState.LastRoleClient = IsClient;
            if (wireSessionId != Guid.Empty) jammedState.SeenWireSessionId = wireSessionId;
            if (roleChanged || wireChanged)
            {
                jammedState.SeenSessionEpoch = sessionEpoch;
                ClearJammedSessionEpochs(roleChanged ? "role changed" : "wire session changed");
            }
            else if (sessionEpoch != jammedState.SeenSessionEpoch)
            {
                uint prevSeen = jammedState.SeenSessionEpoch;
                jammedState.SeenSessionEpoch = sessionEpoch;
                if (prevSeen != 0) ResetJammedState("session epoch changed");
            }
            if (!jammedState.RulesApplied) ApplyJammedGlobalRules();
            jammedState.RunActive = true;
            DrainJammedResends();
            PruneJammedDecisions();
            if (IsClient) TickJammedClient(dt);
            else TickJammedHost(dt);
            TickJammedProbe(dt);
        }

        private void TickJammedHost(float dt)
        {
            jammedState.BroadcastTimer += dt;
            if (jammedState.BroadcastTimer < JammedBroadcastInterval) return;
            jammedState.BroadcastTimer = 0f;
            BroadcastJammedSnapshot();
        }

        private void TickJammedClient(float dt)
        {
            // 换层：本端的镜像表按层清空（id 空间在换层时重开，见 `nextEnemyId = 0`）。
            if (myFloor != jammedState.MirrorFloor)
            {
                jammedState.MirrorFloor = myFloor;
                ClearJammedMirrors("floor change");
                if (jammedState.AdoptedEpoch != 0)
                {
                    jammedState.StaleEpoch = jammedState.AdoptedEpoch;
                    jammedState.StaleEpochValid = true;
                    jammedState.AdoptedEpoch = 0;
                }
            }
            float now = Time.unscaledTime;
            // Check already-applied visuals too: animation or replica replacement can invalidate them.
            jammedState.ClientScratchIds.Clear();
            foreach (KeyValuePair<int, JammedMirror> kv in jammedMirrors)
            {
                JammedMirror mirror = kv.Value;
                if (!enemyStates.ContainsKey(kv.Key) && now - mirror.storedAt > JammedMirrorTtl)
                {
                    jammedState.ClientScratchIds.Add(kv.Key);
                    continue;
                }
                if (now >= mirror.nextVisualCheck) ApplyJammedMirror(kv.Key, mirror);
            }
            for (int i = 0; i < jammedState.ClientScratchIds.Count; i++)
                jammedMirrors.Remove(jammedState.ClientScratchIds[i]);
        }

        private void PruneJammedDecisions()
        {
            if (jammedDecisions.Count == 0) return;
            float now = Time.unscaledTime;
            jammedState.HostScratchIds.Clear();
            foreach (KeyValuePair<int, JammedDecisionContext> kv in jammedDecisions)
                if (now - kv.Value.at > JammedDecisionTtl) jammedState.HostScratchIds.Add(kv.Key);
            for (int i = 0; i < jammedState.HostScratchIds.Count; i++)
                jammedDecisions.Remove(jammedState.HostScratchIds[i]);
        }

        private void ClearJammedSessionEpochs(string reason)
        {
            ResetDifficultyEliteState();
            jammedState.ResetReason = reason;
            ClearJammedMirrors(reason);
            jammedDecisions.Clear();
            jammedState.Resends.Clear();
            jammedState.SnapshotRevision = 0;
            jammedState.BossRollsByRoom.Clear();
            jammedState.RunActive = false;
            jammedState.AdoptedEpoch = 0;
            jammedState.StaleEpoch = 0;
            jammedState.StaleEpochValid = false;
            jammedState.MirrorFloor = myFloor;
            jammedState.RunEpoch = NextJammedRunId(jammedState.RunEpoch);
            jammedState.RunsReset++;
        }

        // 楼层/会话复位（由 `ClearEnemies` 调用）：镜像表、判定上下文与重发环一起作废。
        private void ResetJammedState(string reason)
        {
            difficultyActors.Clear();
            if (!sessionStarted)
            {
                ClearJammedSessionEpochs(reason);
                return;
            }
            ResetDifficultyEliteState();
            jammedState.ResetReason = reason;
            ClearJammedMirrors(reason);
            jammedDecisions.Clear();
            jammedState.Resends.Clear();
            jammedState.SnapshotRevision = 0;
            jammedState.BossRollsByRoom.Clear();
            jammedState.RunActive = false;
            if (IsClient)
            {
                // 复位前那一份 epoch 立刻作废：它之后到达的包属于已经重开的 id 空间。
                // 注意仅在已采纳有效 epoch 时更新 stale 标记，避免同帧二次重入清空已有 stale。
                if (jammedState.AdoptedEpoch != 0)
                {
                    jammedState.StaleEpoch = jammedState.AdoptedEpoch;
                    jammedState.StaleEpochValid = true;
                    jammedState.AdoptedEpoch = 0;
                }
                jammedState.MirrorFloor = myFloor;
            }
            else
            {
                jammedState.RunEpoch = NextJammedRunId(jammedState.RunEpoch);
            }
            jammedState.RunsReset++;
        }

        private static byte NextJammedRunId(byte current)
        {
            return current >= 255 ? (byte)1 : (byte)(current + 1);
        }

        // ------------------------------------------------------------------
        // 诊断
        // ------------------------------------------------------------------
        private string DescribeJammed()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("rolls=").Append(jammedRolls)
                .Append(":jams=").Append(jammedSpawns)
                .Append(":stats=").Append(jammedStatApplications)
                .Append(":boss=").Append(jammedBossSpawns).Append('/').Append(jammedBossRolls)
                .Append(":twins=").Append(jammedTwinPairedRolls)
                .Append(":forced=").Append(jammedForced)
                .Append(":prev=").Append(jammedPrevented);
            if (jammedState.ForcedFallbacks > 0) sb.Append(":fallback=").Append(jammedState.ForcedFallbacks);
            if (jammedState.ClientSuppressed > 0) sb.Append(":csup=").Append(jammedState.ClientSuppressed);
            if (jammedState.Unregistered > 0) sb.Append(":unreg=").Append(jammedState.Unregistered);
            if (jammedState.StatFailures > 0) sb.Append(":fail=").Append(jammedState.StatFailures);
            sb.Append(":tx=").Append(jammedState.AssignSends).Append('/').Append(jammedState.StateSends);
            if (jammedState.AssignResends > 0) sb.Append(":re").Append(jammedState.AssignResends);
            if (jammedState.AssignSkips > 0 || jammedState.StateSkips > 0)
                sb.Append(":ns").Append(jammedState.AssignSkips).Append('/').Append(jammedState.StateSkips);
            if (IsClient)
                sb.Append(":rx=").Append(jammedState.AssignReceived).Append('/').Append(jammedState.StateReceived)
                    .Append(":app=").Append(jammedReplays).Append('/').Append(jammedState.StateApplies)
                    .Append(":known=").Append(jammedMirrors.Count)
                    .Append(":fl=").Append(jammedState.MirrorFloor);
            if (jammedState.StateOverflows > 0) sb.Append(":ovf=").Append(jammedState.StateOverflows);
            if (jammedState.EpochDrops > 0) sb.Append(":edrop=").Append(jammedState.EpochDrops);
            if (jammedState.ReplayFailures > 0) sb.Append(":rpf=").Append(jammedState.ReplayFailures);
            sb.Append(":avg").Append(jammedMeanCurse).Append("/hit").Append(jammedState.MeanCacheHits)
                .Append(":hp=").Append(jammedHealthFormulaChecks);
            if (jammedHealthFormulaMismatches > 0) sb.Append("/bad").Append(jammedHealthFormulaMismatches);
            sb.Append(":e=").Append(jammedState.RunEpoch).Append(":rst=").Append(jammedState.RunsReset);
            if (!string.IsNullOrEmpty(jammedState.ResetReason)) sb.Append(":why=").Append(jammedState.ResetReason);
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // 夹具入口（P5-26）：不需要真机生成敌人也能驱动同一条状态机。
        // ------------------------------------------------------------------
        public float JammedChanceForTest(int curseMean, bool boss) { return JamChanceForCurse(curseMean, boss); }

        // 纯判定：与 `JammedDecide` 用的是同一张表与同一条比较（`roll < chance`）。
        public bool JammedDecideForTest(int curseMean, bool boss, float roll)
        {
            return roll < JamChanceForCurse(curseMean, boss);
        }

        public void JammedHealthRulesForTest(out float normalPercent, out float normalFlat,
            out float bossPercent, out float bossFlat, out float cap)
        {
            normalPercent = JammedRules.NormalPercentIncrease;
            normalFlat = JammedRules.NormalFlatIncrease;
            bossPercent = JammedRules.BossPercentIncrease;
            bossFlat = JammedRules.BossFlatIncrease;
            cap = JammedRules.NormalHealthCap;
        }

        public byte[] JammedAssignPacketForTest(int id, bool jammed, bool boss, bool forced,
            float curseMean, float roll, float healthBefore, float healthAfter)
        {
            return BuildJammedAssignPacket(jammedState.RunEpoch, jammedState.AssignRevision + 1,
                (ushort)Mathf.Max(0, hostFloorCounter), id, jammed, boss, forced, curseMean, roll,
                healthBefore, healthAfter);
        }

        public void JammedApplyAssignForTest(byte[] packet) { HandleJammedAssign(packet); }

        public byte[] JammedStatePacketForTest(List<int> ids, List<byte> flags, int chunk, int chunkCount)
        {
            int start = chunk * JammedStatePerChunk;
            int count = Mathf.Min(JammedStatePerChunk, Mathf.Max(0, ids.Count - start));
            return BuildJammedStatePacket(jammedState.RunEpoch, jammedState.SnapshotRevision + 1, ids, flags,
                chunk, chunkCount, start, count);
        }

        public void JammedApplyStateForTest(byte[] packet) { HandleJammedState(packet); }

        public void JammedTickForTest(float dt) { TickJammed(dt); }

        public void JammedResetStateForTest(string reason) { ResetJammedState(reason); }
    }
}
