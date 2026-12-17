using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-5 的**纯逻辑**（不引用任何 UnityEngine 类型）：两个包的线上布局 + 形状校验 + 触发规则。
    // 与 `EtgMultiplayerProtocol.cs` 的 `WireProtocol`/`GoopWire`、以及 P5-10/P5-26 的
    // `MagnificenceRules` 式做法同一个理由：**被测试的字节就是发布的字节**（离线夹具直接断言的
    // 就是这两个 Build/Validate 函数，不需要真机）。
    public static class LordOfTheJammedRules
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort UshortValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint UintValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public float FloatValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteNative(byte[] data, int offset, ushort value)
        {
            NativeBytes bits = new NativeBytes { UshortValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        private static void WriteNative(byte[] data, int offset, uint value)
        {
            NativeBytes bits = new NativeBytes { UintValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteNative(byte[] data, int offset, float value)
        {
            NativeBytes bits = new NativeBytes { FloatValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        // 0x92/0x93 是**同版追加**（不动 `WireProtocol.Revision`，与 0x8C/0x8D 矿车、0x8E/0x8F
        // Magnificence、0x90/0x91 Jammed 同例）：旧端不认识这两个类型，`IsCompletePacket` 的
        // `default: return false` 与 `IsWorldPayload` 的白名单两处都会静默丢掉它们。
        public const byte MsgPulse = 0x92;      // client -> host（楼层作用域）
        public const byte MsgState = 0x93;      // host -> all（楼层作用域）

        // 0x92 布局（定长 16）：
        //   0..3 magic | 4 type | 5 epoch | 6 localCurse(u8) | 7 protocolRevision
        //   8..11 pulseSeq(u32) | 12..13 floor(u16) | 14..15 reserved(u16)=0
        // `epoch` 是上报方**已采纳的主机 epoch**（0 = 还没收到过状态包，仍合法：第一层第一次
        // 触发不该因为"心跳还没到"被丢掉）；`localCurse` 是上报方本机的原生 `GetTotalCurse()`，
        // 只作证据（裁决用的均值在主机手里，绝不采信包内自称）。
        public const int PulseSize = 16;

        // 0x93 布局（定长 24）：
        //   0..3 magic | 4 type | 5 epoch | 6 flags | 7 protocolRevision
        //   8..11 stateRevision(u32) | 12..13 floor(u16) | 14..15 reserved(u16)=0
        //   16..19 curseMean(f32) | 20..23 decisions(u32)
        public const int StateSize = 24;

        public const byte FlagPresent = 0x01;         // 本层"应当有 LotJ"
        public const byte FlagAuthoritative = 0x02;   // 这一包来自主机（接纳门要求这一位）
        public const byte FlagMask = FlagPresent | FlagAuthoritative;

        // 原生门槛：`decompiled/PlayerStats.cs:521` `if (totalCurse2 >= 10 && ...)`。
        // 清单原文同样是"10 点召唤"，所以这里是**唯一**一处阈值（主机的裁决与夹具的断言共用它）。
        public const int CurseThreshold = 10;

        // 触发规则（原生语义的**替换输入**）：原生读本端 `GetTotalCurse()`，本 mod 的四人拓扑下
        // 那是"这一端自己的 Curse" ⇒ 四端各自到达 10 点时各自召唤。清单 P5-5 要求把它换成四人
        // Curse 均值（`D34`/Mimic/P5-26 同一个口径，见 `AverageCurse()`），因此这里只做一次比较。
        public static bool ShouldSummon(int curseMean) { return curseMean >= CurseThreshold; }

        public static byte[] BuildPulsePacket(byte epoch, uint seq, int localCurse, int floor)
        {
            byte[] packet = new byte[PulseSize];
            WriteNative(packet, 0, WireProtocol.Magic);
            packet[4] = MsgPulse;
            packet[5] = epoch;
            packet[6] = localCurse <= 0 ? (byte)0 : (localCurse >= 255 ? (byte)255 : (byte)localCurse);
            packet[7] = WireProtocol.Revision;
            WriteNative(packet, 8, seq);
            ushort wireFloor = floor <= 0 ? (ushort)0 : (floor >= 65535 ? (ushort)65535 : (ushort)floor);
            WriteNative(packet, 12, wireFloor);
            packet[14] = 0;
            packet[15] = 0;
            return packet;
        }

        public static byte[] BuildStatePacket(byte epoch, uint revision, bool present, float curseMean,
            int floor, uint decisions)
        {
            byte[] packet = new byte[StateSize];
            WriteNative(packet, 0, WireProtocol.Magic);
            packet[4] = MsgState;
            packet[5] = epoch;
            byte flags = FlagAuthoritative;
            if (present) flags |= FlagPresent;
            packet[6] = flags;
            packet[7] = WireProtocol.Revision;
            WriteNative(packet, 8, revision);
            ushort wireFloor = floor <= 0 ? (ushort)0 : (floor >= 65535 ? (ushort)65535 : (ushort)floor);
            WriteNative(packet, 12, wireFloor);
            packet[14] = 0;
            packet[15] = 0;
            WriteNative(packet, 16, curseMean < 0f ? 0f : curseMean);
            WriteNative(packet, 20, decisions);
            return packet;
        }

        // 完整性：定长 16、magic/类型/版本一致、保留位为 0。`epoch` **允许**为 0（见布局注释）。
        public static bool IsPulseShape(byte[] data, byte protocolRevision)
        {
            return IsPulseShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsPulseShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length != PulseSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgPulse || data[7] != protocolRevision) return false;
            if (data[14] != 0 || data[15] != 0) return false;
            return true;
        }

        // 完整性：定长 24、magic/类型/版本一致、`epoch != 0`（0 = "还不知道本层"，永远不是合法
        // 发布值）、flags 无未知位、保留位为 0、均值有限且非负（NaN/负数都只能来自损坏的包）。
        public static bool IsStateShape(byte[] data, byte protocolRevision)
        {
            return IsStateShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsStateShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length != StateSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgState || data[7] != protocolRevision) return false;
            if (data[5] == 0) return false;
            if ((data[6] & ~FlagMask) != 0) return false;
            if (data[14] != 0 || data[15] != 0) return false;
            float mean = data.ReadSingle(16);
            if (float.IsNaN(mean) || float.IsInfinity(mean) || mean < 0f) return false;
            return true;
        }
    }

    // P5-5 Lord of the Jammed（LotJ）——主机裁决"本层有没有他" + 每端本地实体重放。
    //
    // 原生机制（反编译逐条核对，这是本模块的全部依据；先纠正一处清单误判）：
    //   · **清单说"LotJ 的类不在 `decompiled/` 内、触发点只能按 prefab/guid 反查"——不成立。**
    //     Lord of the Jammed 在反编译里的内部名是 **`SuperReaperController`**（清单里那条
    //     `grep "LordOfTheJammed"` 零命中只是因为查错了符号；`Dungeon` 里那个方法就叫
    //     `SpawnCurseReaper`）。触发点、实体、追击、弹幕、商店效应**全部可按符号挂钩**。
    //   · **唯一的生成点**：`PlayerStats.RecalculateStatsInternal`（`decompiled/PlayerStats.cs:323`）
    //     末尾 `decompiled/PlayerStats.cs:515-526`：
    //       `int totalCurse2 = GetTotalCurse();`
    //       `if (totalCurse2 >= 10 && !MidGameSaveData.IsInitializingPlayerData) {`
    //       `    GameManager.Instance.platformInterface.AchievementUnlock(HAVE_MAX_CURSE);`
    //       `    if (!GameManager.Instance.Dungeon.CurseReaperActive) Dungeon.SpawnCurseReaper(); }`
    //     ⇒ 这就是清单那句"**curse ≥ 10 且发生属性重算**（不是到 10 点就立刻生成）"的原文，
    //       也是"进新层不受伤/不拾取/不换枪就能避开"这条原版语义的**唯一**来源。
    //   · `Dungeon.SpawnCurseReaper()`（`decompiled/Dungeonator/Dungeon.cs:2417-2435`）：
    //     `CurseReaperActive = true`（**全工程唯一的写 true 处**，:2421）后
    //     `Object.Instantiate(PrefabDatabase.Instance.SuperReaper, ...)`，位置取
    //     `GameManager.Instance.BestActivePlayer.CurrentRoom.GetRandomVisibleClearSpot(2,2)` 并按
    //     `SpeculativeRigidbody.PrimaryPixelCollider` 做一次偏移修正。两个前置门禁都在原生里：
    //     `BestActivePlayer` 非空且 `CurrentRoom != null`（:2419）。
    //   · **实体不是 `AIActor`**：`SuperReaperController : BraveBehaviour`（`decompiled/SuperReaperController.cs:5`），
    //     全程只用 `specRigidbody`/`aiAnimator`/`bulletBank`/`sprite`，从不碰 `HealthHaver`，也没有
    //     `EnemyGuid`。因此本 mod 的敌人复制链（`AIActor.OnEnable` → `OnEnemyEnabled`）**看不到它**：
    //     客户端不会把它流放（清单 P5-5 那条 A 级阻塞的前提"该端立刻把它自我流放并冻结"对 LotJ 不成立），
    //     主机也不会把它登记进 `enemyStates`。这条结论由实机可证：`LOTJ-PROBE: aiactor=<0/1>` 是现场探针。
    //   · **四条行为语义全部是原生的，本模块一行都不重实现**：
    //     ① 不可杀：无 `HealthHaver` ⇒ 子弹打不动；`HandleTriggerEntered`（:63-71）只对弹体做击退。
    //     ② 跨房间追击：`HandleMotion`（:148-166）每帧朝 `m_currentTargetPlayer`（随机一名活跃玩家，
    //        `Start` :52）按 `Lerp(MinSpeed=3, MaxSpeed=10, 距离)` 速度飞行；目标死亡/幽灵就换人。
    //     ③ 镰刀 + 八向弹幕：`HandleAttacks`（:101-113）每 `ShootTimer=3s` 播 "attack"，动画事件 "fire"
    //        触发 `SpawnProjectiles`（:115-133）→ `BulletScript`（`GrimReaperSwing1`，八向 `Fire`）。
    //        其中"追赶途中不攻击"是**涌现**的：`HandleAttacks`/`SpawnProjectiles` 都要求枪口所在格子
    //        不是墙（`cellData.type != CellType.WALL`），飞越房间之间时它正在墙里 ⇒ 自然不开火。
    //     ④ 无接触伤害可穿过：它没有玩家伤害路径，`SpeculativeRigidbody` 也不与玩家碰撞结算。
    //   · **商店效应**：`BaseShopController.Update`（`decompiled/BaseShopController.cs:301-313`）读
    //     **本进程的静态** `SuperReaperController.Instance`，只要他的中心格落在 `m_room` 里就
    //     `State = ShopState.TeleportAway`（Bello 走人）+ `PreventTeleportingPlayerAway = true`，
    //     物品随之全部 `Locked`（:1198-1211 → `ShopItemController.Locked`）。⇒ 每端各有一只本地实体
    //     时，四端的商店**各自**被锁，天然一致；这正是不做网络复制体的理由。
    //   · **层内持久**：`CurseReaperActive` 是 `Dungeon` 的实例字段（`decompiled/Dungeonator/Dungeon.cs:170`），
    //     而 `Dungeon` 每个新层都是新造的（`decompiled/DungeonAutoLoader.cs:7-10`
    //     `Object.Instantiate(GameManager.Instance.DungeonToAutoLoad)`）⇒ 换层后该标志自动为 false，
    //     实体也随场景销毁。**清单原文"curse 降到 10 以下仍追随到下一层"与原生不符**：原生在层内
    //     确实不因 curse 下降而消失（全工程没有任何销毁/反召唤代码），但**下一层不会再跟来**——
    //     新层要等下一次重算且那时 curse ≥ 10 才会重新生成。本模块按原生实现（见下"状态机"）。
    //
    // 本模块的形状（为什么"每端一只本地实体"而不是"主机生成 + 复制体"）：
    //   1) **实体必须在每端本地**。他的全部语义都是"跟着**我**"：跟随目标取本进程的
    //      `GetRandomActivePlayer()`、位置每帧朝本进程玩家飞、商店判定读本进程的静态 `Instance`。
    //      做成主机权威的复制体，其余三端看到的是一个"跟着主机玩家飞、对我们商店无效"的幽灵，
    //      等于把四条行为语义全弄丢（清单"各端出现/消失时机一致"只需要**时机**一致，不需要同一具实体）。
    //   2) **权威只在"有没有"，不在"在哪"**。主机裁决 `present`，四端在同一时刻按同一个决定
    //      生成本地实体；此后各自原生跟随。于是"出现/消失时机一致"成立，而"个人跟随"的原生味道
    //      也保住了（每个玩家都被自己那一只追）。
    //   3) **触发仍由原生发动**：唯一挂钩点是 `Dungeon.SpawnCurseReaper` 的 prefix/postfix。原生
    //      判定"本端 curse ≥ 10 且刚刚重算"才会走到这里，所以清单那条"进新层不重算就能避开"的
    //      原版语义**原样保留**（本模块不主动调用任何重算）。prefix 只做裁决：主机按**四人均值**
    //      放行/拒绝，客户端一律拒绝并改为**上报**"我这里触发了"。
    //   4) **不做第二套 Curse 聚合**：均值取 `AverageCurse()`（`EtgMultiplayerVitals`，`D34`/Mimic/
    //      P5-26 同一个实现），并按既有的 `curseRevision` 缓存（与 `JammedMeanCurse` 同款写法）。
    //
    // 协议（两个**加法型** opcode，不动 `WireProtocol.Revision`）：
    //   · `MsgLotJState` (0x93) 主机 → 全体：本层的 `present` + 均值 + 裁决计数。变化时发、每 0.5s
    //     心跳、收到上报后立刻回一包（回执 + 丢包自愈 + 晚加入）。
    //   · `MsgLotJPulse` (0x92) 客户端 → 主机："本端原生触发点刚刚被走到"。有界重发 3×0.5s
    //     （与 `PendingJammedResend` 同款），重复包在主机侧是幂等的（裁决只看均值与层内标志）。
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgLotJPulse = LordOfTheJammedRules.MsgPulse;
        private const byte MsgLotJState = LordOfTheJammedRules.MsgState;
        private const int LotJPulseSize = LordOfTheJammedRules.PulseSize;
        private const int LotJStateSize = LordOfTheJammedRules.StateSize;
        private const byte LotJFlagPresent = LordOfTheJammedRules.FlagPresent;
        private const byte LotJFlagAuthoritative = LordOfTheJammedRules.FlagAuthoritative;

        private const float LotJStateInterval = 0.5f;          // 状态心跳（丢失/晚加入的补发路径）
        private const int LotJPulseResendCount = 3;
        private const float LotJPulseResendInterval = 0.5f;
        private const int LotJPulseResendCapacity = 16;

        // ------------------------------------------------------------------
        // 状态
        // ------------------------------------------------------------------
        private sealed class LordOfTheJammedState
        {
            // ---- 权威（主机）/ 采纳（客户端） ----
            public byte RunEpoch = 1;            // 主机：本层/本局标识（复位即 +1；0 = 未知，客户端专用）
            public byte AdoptedEpoch;            // 客户端：已采纳的主机 epoch
            public byte StaleEpoch;              // 客户端：本端刚复位前的 epoch（之后到达的包一律丢弃）
            public bool StaleEpochValid;
            public uint StateRevision;           // 状态包版本号（单调；epoch 变化时客户端归零重算）
            public bool Present;                 // 主机：本层"应当有 LotJ"（裁决结果，不是本地对象是否存在）
            public int PresentFloor = int.MinValue;
            public bool RunActive;
            public uint SeenSessionEpoch;
            public float BroadcastTimer;
            public string ResetReason = "";
            public int Logged;
            public float NextClientTriggerAt;
            public int LastClientTriggerCurse = int.MinValue;
            public bool CommandedSpawn;          // 重入闸：这一次 `SpawnCurseReaper` 是我们自己下的命令
            public long DecisionsTotal;
            public bool MirrorWasPresent;        // 上一份被采纳的存在位（决定 present=0 时要不要拆实体）
            public float MirrorCurseMean = -1f;
            public uint MirrorRevision;
            public uint MirrorDecisions;
            public int MirrorReportedFloor;
            public int MirrorFloor = int.MinValue;
            public uint PulseSeq;

            // ---- 均值缓存（与 `JammedMeanCurse` 同款：同一 `curseRevision` 内只算一次） ----
            public int MeanCurse;
            public long MeanCurseRevision = -1;

            // ---- 只读探针（回答清单里的 A 级争点：原生 prefab 到底带不带 `AIActor`） ----
            public bool ReaperKindKnown;
            public int ReaperKindInstance = int.MinValue;
            public bool ReaperHasAiActor;
            public bool LocalObjectSeen;

            // ---- 计数（夹具读取） ----
            public long NativeTriggers;          // 原生触发点被走到的次数（本端 curse≥10 且发生重算）
            public long VanillaTriggers;         // 会话外/单机放行的原生触发（原版行为一字不改）
            public long NativeSpawns;            // 主机：原生触发点真的把实体建了出来
            public long ClientSuppressed;        // 客户端被压掉的本地原生生成
            public long CommandedSpawns;         // 本模块下命令建出来的本地实体（两端都算）
            public long SpawnDeferrals;          // 命令生成被原生门禁挡住（房间未就绪），下一拍重试
            public long SpawnFailures;           // 命令生成抛异常
            public long Despawns;                // 按主机裁决拆掉的本地实体
            public long ReplayDespawns;
            public long PulseSends;
            public long PulseSkips;
            public long PulseResends;
            public long PulsesReceived;          // 主机收到的上报（含重复）
            public long PulsesRejected;          // 形状/epoch 不符的上报
            public long StateSends;
            public long StateSkips;
            public long StatesReceived;
            public long StateApplies;            // 存在位**变化**而被采纳的次数
            public long StateRejects;
            public long RunsReset;
            public long ActorHookSeen;           // `OnEnemyEnabled` 里认出 LotJ 的次数（应恒为 0；见探针）
            public long ReaperPlainProbes;       // 探针：实体**不是** `AIActor`（源码推断的答案）
            public long ReaperAiActorProbes;     // 探针：实体**是** `AIActor`（清单原判，若出现要重估）

            public readonly List<PendingLotJPulse> PulseOutbox = new List<PendingLotJPulse>();
        }

        private readonly LordOfTheJammedState lotjState = new LordOfTheJammedState();
        private uint lotjDecisions;               // 主机：裁决次数

        // ---- 客户端镜像 ----
        private bool lotjMirrorPresent;
        private long lotjHostSummons;             // 主机裁决为"召唤"
        private long lotjDeniedByMean;            // 主机因均值不足拒绝
        private long lotjReplaySpawns;            // 客户端按主机状态真的生成了实体

        private struct PendingLotJPulse
        {
            public byte[] packet;
            public float at;
            public int remaining;
        }

        // ------------------------------------------------------------------
        // Harmony 钩子
        // ------------------------------------------------------------------
        private void InstallLordOfTheJammedHooks(Harmony harmony)
        {
            InstallTrace("---- lord of the jammed install begin pid="
                + System.Diagnostics.Process.GetCurrentProcess().Id);
            // ① 唯一触发点：`Dungeon.SpawnCurseReaper`（`PlayerStats.cs:525` 是它唯一的调用点）。
            //    prefix = 裁决（主机按四人均值放行/拒绝；客户端一律拒绝并上报）；
            //    postfix = 确认（原生真的把实体建出来了 ⇒ 记 present=1 并广播）。
            InstallPatch(harmony, "Dungeon.SpawnCurseReaper", typeof(Dungeon), "SpawnCurseReaper",
                "LordOfTheJammedSpawnPrefix", "LordOfTheJammedSpawnPostfix");
        }

        public static bool LordOfTheJammedSpawnPrefix(Dungeon __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            try { return plugin.LordOfTheJammedDecideNativeSpawn(__instance); }
            catch (Exception e)
            {
                // 出错退回原版：宁可四端分叉，也不静默吞掉一次召唤。
                plugin.LogBoth("LOTJ decide failed: " + e.Message);
                return true;
            }
        }

        public static void LordOfTheJammedSpawnPostfix(Dungeon __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try { plugin.LordOfTheJammedNoteNativeSpawn(__instance); }
            catch (Exception e) { plugin.LogBoth("LOTJ spawn note failed: " + e.Message); }
        }

        // 返回 true = 放行（原生继续生成），false = 本模块接管（这一次不生成本地实体）。
        private bool LordOfTheJammedDecideNativeSpawn(Dungeon dungeon)
        {
            if (lotjState.CommandedSpawn) return true;              // 本模块自己的命令（见 `LotJSpawnLocalReaper`）
            if (!sessionStarted || (!hosting && !IsClient))
            {
                lotjState.VanillaTriggers++;                        // 单机/会话外：原版行为一字不改
                return true;
            }
            lotjState.NativeTriggers++;
            if (IsClient)
            {
                // 客户端不自己决定：把"我这里触发了"上报主机，等主机裁决（`MsgLotJState`）。
                // 均值只打 -1：客户端本地那张 Curse 表只有自己一槽，算出来的"均值"不是裁决
                // 依据 —— 权威值以主机的 `LOTJ-DECIDE` 与状态包为准（避免诊断里出现两个"mean"）。
                int clientCurse = LordOfTheJammedLocalCurse();
                lotjState.ClientSuppressed++;
                float now = Time.unscaledTime;
                if (lotjMirrorPresent || (now < lotjState.NextClientTriggerAt && clientCurse == lotjState.LastClientTriggerCurse))
                    return false;
                lotjState.NextClientTriggerAt = now + LotJStateInterval;
                lotjState.LastClientTriggerCurse = clientCurse;
                LordOfTheJammedSendPulse(clientCurse);
                LordOfTheJammedDiagDecide("client-trigger", -1, clientCurse, false);
                return false;
            }
            int curseMean = LordOfTheJammedMeanCurse();
            int localCurse = LordOfTheJammedLocalCurse();
            bool allow = LordOfTheJammedRules.ShouldSummon(curseMean);
            lotjDecisions++;
            if (allow) lotjHostSummons++;
            else lotjDeniedByMean++;
            LordOfTheJammedDiagDecide("native", curseMean, localCurse, allow);
            return allow;                                     // 放行时由 postfix 记 present 并广播
        }

        // postfix 只在"原生真的生成了"时被走到（prefix 返回 false 时 Harmony 连 postfix 一起跳过），
        // 所以这里不需要再判一次裁决，只需确认原生的后半段门禁也过了（`CurseReaperActive` 被置 true）。
        private void LordOfTheJammedNoteNativeSpawn(Dungeon dungeon)
        {
            if (!sessionStarted || (!hosting && !IsClient)) return;
            if (dungeon == null || !dungeon.CurseReaperActive) return;
            if (IsClient)
            {
                // 客户端走到这里只可能是我们下的命令（原生触发一律已在 prefix 拦下），
                // 记账在 `LotJSpawnLocalReaper` 里，这里不重复。
                return;
            }
            lotjState.NativeSpawns++;
            if (lotjState.Present) return;
            lotjState.Present = true;
            lotjState.PresentFloor = hostFloorCounter;
            lotjState.StateRevision++;
            LordOfTheJammedDiagState("native");
            BroadcastLordOfTheJammedState();
        }

        // ------------------------------------------------------------------
        // 本地实体（每端一只；位置/朝向/可见点全部由原生 `SpawnCurseReaper` 决定）
        // ------------------------------------------------------------------
        private Dungeon LordOfTheJammedDungeon()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            return gm != null ? gm.Dungeon : null;
        }

        // 本层是否已经有原生实体：读原生自己的层内标志（`SpawnCurseReaper` 是它唯一的写 true 处）。
        // 不用 `SuperReaperController.Instance`：它在 `Start()` 里赋值，而 `Instantiate` 之后的
        // 同一帧（也就是 postfix 里）还是 null。
        private bool LordOfTheJammedLocalReaperActive()
        {
            Dungeon dungeon = LordOfTheJammedDungeon();
            return dungeon != null && dungeon.CurseReaperActive;
        }

        private bool LordOfTheJammedSpawnLocalReaper(string source)
        {
            Dungeon dungeon = LordOfTheJammedDungeon();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController best = gm != null ? gm.BestActivePlayer : null;
            if (dungeon == null || best == null || best.CurrentRoom == null)
            {
                lotjState.SpawnDeferrals++;    // 原生同样的门禁（`Dungeon.cs:2419`）：下一拍重试
                return false;
            }
            lotjState.CommandedSpawn = true;
            try { dungeon.SpawnCurseReaper(); }
            catch (Exception e)
            {
                lotjState.SpawnFailures++;
                LogBoth("LOTJ spawn failed (" + source + "): " + e.Message);
                return false;
            }
            finally { lotjState.CommandedSpawn = false; }
            if (!dungeon.CurseReaperActive)
            {
                lotjState.SpawnFailures++;
                return false;
            }
            lotjState.CommandedSpawns++;
            return true;
        }

        private bool LordOfTheJammedDespawnLocal(string source)
        {
            SuperReaperController reaper = SuperReaperController.Instance;
            Dungeon dungeon = LordOfTheJammedDungeon();
            if (reaper == null && (dungeon == null || !dungeon.CurseReaperActive)) return false;
            if (reaper != null && reaper.gameObject != null) UnityEngine.Object.Destroy(reaper.gameObject);
            // 层内标志必须一起复位，否则原生 `!CurseReaperActive` 门禁会让本层再也招不出来。
            if (dungeon != null) dungeon.CurseReaperActive = false;
            lotjState.Despawns++;
            if (lotjState.Logged < 64)
            {
                lotjState.Logged++;
                LogBoth("LOTJ-DESPAWN: " + source + " slot=" + mySlot);
            }
            return true;
        }

        // ------------------------------------------------------------------
        // 均值（`D34`/Mimic/P5-26 的**同一个**实现：`AverageCurse()`）
        // ------------------------------------------------------------------
        private int LordOfTheJammedMeanCurse()
        {
            if (lotjState.MeanCurseRevision != curseRevision)
            {
                lotjState.MeanCurseRevision = curseRevision;
                lotjState.MeanCurse = AverageCurse();
            }
            return lotjState.MeanCurse;
        }

        private int LordOfTheJammedLocalCurse()
        {
            try { return PlayerStats.GetTotalCurse(); }
            catch (Exception) { return -1; }
        }

        // ------------------------------------------------------------------
        // 客户端 → 主机：触发上报（幂等、有界重发）
        // ------------------------------------------------------------------
        private void LordOfTheJammedSendPulse(int localCurse)
        {
            if (!IsClient || mySlot == 0 || !sessionStarted) { lotjState.PulseSkips++; return; }
            lotjState.PulseSeq++;
            byte[] packet = LordOfTheJammedRules.BuildPulsePacket(lotjState.AdoptedEpoch, lotjState.PulseSeq,
                localCurse, myFloor);
            SendWorldPacket(packet, manualPeer);
            lotjState.PulseSends++;
            // 有界重发（照 P5-26 `PendingJammedResend` 的做法）：重复包在主机侧幂等。
            while (lotjState.PulseOutbox.Count >= LotJPulseResendCapacity) lotjState.PulseOutbox.RemoveAt(0);
            PendingLotJPulse pending = new PendingLotJPulse();
            pending.packet = packet;
            pending.at = Time.unscaledTime + LotJPulseResendInterval;
            pending.remaining = LotJPulseResendCount;
            lotjState.PulseOutbox.Add(pending);
        }

        private void LordOfTheJammedDrainPulses()
        {
            if (lotjState.PulseOutbox.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = lotjState.PulseOutbox.Count - 1; i >= 0; i--)
            {
                PendingLotJPulse pending = lotjState.PulseOutbox[i];
                if (now < pending.at) continue;
                if (pending.remaining <= 0 || pending.packet == null || !sessionStarted)
                {
                    lotjState.PulseOutbox.RemoveAt(i);
                    continue;
                }
                pending.at = now + LotJPulseResendInterval;
                pending.remaining--;
                SendWorldPacket(pending.packet, manualPeer);
                lotjState.PulseOutbox[i] = pending;
                lotjState.PulseResends++;
            }
        }

        // ------------------------------------------------------------------
        // 主机：裁决 + 状态广播
        // ------------------------------------------------------------------
        private void LordOfTheJammedHostJudge(string source)
        {
            int curseMean = LordOfTheJammedMeanCurse();
            bool allow = LordOfTheJammedRules.ShouldSummon(curseMean);
            lotjDecisions++;
            lotjState.DecisionsTotal++;
            if (allow)
            {
                lotjHostSummons++;
                // 主机自己那一只（失败由 tick 重试）：位置仍由原生算，我们不指定。
                if (!LordOfTheJammedLocalReaperActive()) LordOfTheJammedSpawnLocalReaper("host-command");
                if (!lotjState.Present)
                {
                    lotjState.Present = true;
                    lotjState.PresentFloor = hostFloorCounter;
                    lotjState.StateRevision++;
                    LordOfTheJammedDiagState(source);
                }
            }
            else
            {
                lotjDeniedByMean++;
            }
            LordOfTheJammedDiagDecide(source, curseMean, -1, allow);
            BroadcastLordOfTheJammedState();     // 无论裁决如何都回一包（上报方立刻知道自己被采纳/拒绝）
        }

        private void BroadcastLordOfTheJammedState()
        {
            if (IsClient || !sessionStarted) { lotjState.StateSkips++; return; }
            byte[] packet = LordOfTheJammedRules.BuildStatePacket(lotjState.RunEpoch, lotjState.StateRevision,
                lotjState.Present, LordOfTheJammedMeanCurse(), hostFloorCounter, (uint)lotjDecisions);
            if (BroadcastWorldPacket(packet)) lotjState.StateSends++;
            else lotjState.StateSkips++;
        }

        // 主机收到上报（槽位取自**这一条连接**的分配结果，不信包内自称）。
        private void HandleLordOfTheJammedPulsePacket(int slot, byte[] data)
        {
            if (!hosting || slot <= 0) { lotjState.PulsesRejected++; return; }
            if (!LordOfTheJammedRules.IsPulseShape(data, ProtocolRevision)) { lotjState.PulsesRejected++; return; }
            byte epoch = data[5];
            if (epoch != 0 && epoch != lotjState.RunEpoch)
            {
                // 上一层的上报：丢弃，并立刻回播本层状态（上报方会带着新 epoch 重新起算）。
                lotjState.PulsesRejected++;
                BroadcastLordOfTheJammedState();
                return;
            }
            lotjState.PulsesReceived++;
            int localCurse = data[6];
            uint seq = BitConverter.ToUInt32(data, 8);
            int floor = BitConverter.ToUInt16(data, 12);
            LordOfTheJammedHostJudge("pulse slot=" + slot + " curse=" + localCurse
                + " seq=" + seq + " floor=" + floor);
        }

        // ------------------------------------------------------------------
        // 客户端：重放主机的裁决
        // ------------------------------------------------------------------
        private void AcceptLordOfTheJammedState(byte[] data)
        {
            if (!IsClient) return;
            if (!LordOfTheJammedRules.IsStateShape(data, ProtocolRevision)
                || (data[6] & LotJFlagAuthoritative) == 0)
            {
                lotjState.StateRejects++;
                return;
            }
            byte epoch = data[5];
            if (lotjState.StaleEpochValid && epoch == lotjState.StaleEpoch) { lotjState.StateRejects++; return; }
            uint revision = BitConverter.ToUInt32(data, 8);
            if (lotjState.AdoptedEpoch != 0 && epoch != lotjState.AdoptedEpoch
                && unchecked((sbyte)(epoch - lotjState.AdoptedEpoch)) < 0)
            {
                // 迟到的上一层包（换层/换局只可能让 epoch 前进，见 `NextLordOfTheJammedEpoch`
                // 的 255→1 回绕：byte 差的有符号解释对回绕同样成立）⇒ 丢弃，不改镜像。
                lotjState.StateRejects++;
                return;
            }
            if (epoch != lotjState.AdoptedEpoch)
            {
                if (lotjState.AdoptedEpoch != 0 && lotjState.Logged < 64)
                {
                    lotjState.Logged++;
                    LogBoth("LOTJ epoch change " + lotjState.AdoptedEpoch + " -> " + epoch
                        + " hint=" + lotjState.ResetReason);
                }
                lotjState.AdoptedEpoch = epoch;
                lotjState.StaleEpochValid = false;
                lotjState.MirrorRevision = 0;
                lotjMirrorPresent = false;
                lotjState.MirrorWasPresent = false;
                lotjState.MirrorCurseMean = -1f;
                lotjState.MirrorFloor = myFloor;
            }
            else if (unchecked((int)(revision - lotjState.MirrorRevision)) <= 0)
            {
                lotjState.StateRejects++;      // 旧包（乱序到达）
                return;
            }
            lotjState.MirrorRevision = revision;
            lotjState.StatesReceived++;
            bool present = (data[6] & LotJFlagPresent) != 0;
            bool changed = present != lotjMirrorPresent;
            lotjMirrorPresent = present;
            lotjState.MirrorCurseMean = BitConverter.ToSingle(data, 16);
            lotjState.MirrorDecisions = BitConverter.ToUInt32(data, 20);
            lotjState.MirrorReportedFloor = BitConverter.ToUInt16(data, 12);
            if (changed) lotjState.StateApplies++;
            // 幂等：存在位没变时也走一遍（丢包/晚加入/实体建失败时这一拍补建，内部按"是否已有"短路）。
            LordOfTheJammedApplyMirror(changed ? "host" : "host-heartbeat", changed);
        }

        private void LordOfTheJammedApplyMirror(string source, bool announce)
        {
            if (lotjMirrorPresent)
            {
                if (!LordOfTheJammedLocalReaperActive() && LordOfTheJammedSpawnLocalReaper(source))
                    lotjReplaySpawns++;
            }
            else if (lotjState.MirrorWasPresent && LordOfTheJammedLocalReaperActive())
            {
                if (LordOfTheJammedDespawnLocal(source)) lotjState.ReplayDespawns++;
            }
            lotjState.MirrorWasPresent = lotjMirrorPresent;
            if (announce) LordOfTheJammedDiagState(source);
        }

        // ------------------------------------------------------------------
        // 每帧
        // ------------------------------------------------------------------
        private void TickLordOfTheJammed(float dt)
        {
            if (!sessionStarted)
            {
                if (lotjState.RunActive) ResetLordOfTheJammedState("session ended");
                return;
            }
            if (sessionEpoch != lotjState.SeenSessionEpoch)
            {
                lotjState.SeenSessionEpoch = sessionEpoch;
                ResetLordOfTheJammedState("session epoch changed");
            }
            lotjState.RunActive = true;
            if (IsClient)
            {
                LordOfTheJammedDrainPulses();
                TickLordOfTheJammedClient(dt);
            }
            else TickLordOfTheJammedHost(dt);
        }

        private void TickLordOfTheJammedHost(float dt)
        {
            lotjState.BroadcastTimer += dt;
            if (lotjState.BroadcastTimer >= LotJStateInterval)
            {
                lotjState.BroadcastTimer = 0f;
                BroadcastLordOfTheJammedState();
            }
            // 实体缺席就补（生成失败/被别的系统拆掉）：存在的判据仍是原生的层内标志。
            if (lotjState.Present && !LordOfTheJammedLocalReaperActive()) LordOfTheJammedSpawnLocalReaper("host-retry");
            LordOfTheJammedProbeReaper();
        }

        private void TickLordOfTheJammedClient(float dt)
        {
            if (myFloor != lotjState.MirrorFloor)
            {
                // 换层：镜像归零（新的 `Dungeon` 实例的 `CurseReaperActive` 也是 false，实体随场景
                // 销毁——与原生一致）。这里**不销毁任何东西**：旧层的东西已经不存在了。
                lotjState.MirrorFloor = myFloor;
                lotjMirrorPresent = false;
                lotjState.MirrorWasPresent = false;
                lotjState.MirrorCurseMean = -1f;
            }
            if (lotjMirrorPresent && !LordOfTheJammedLocalReaperActive()
                && LordOfTheJammedSpawnLocalReaper("client-retry")) lotjReplaySpawns++;
            LordOfTheJammedProbeReaper();
        }

        // 楼层/会话复位（由 `ClearEnemies` 调用）：镜像、重发环与裁决账一起作废。
        // **不动本地实体**：复位发生在换层/换局途中，旧层的那一只已经随场景销毁，而新层的
        // `Dungeon` 自带 `CurseReaperActive = false`（原生语义），这里再动一手只会误伤。
        private void ResetLordOfTheJammedState(string reason)
        {
            lotjState.ResetReason = reason;
            lotjState.NextClientTriggerAt = 0f;
            lotjState.LastClientTriggerCurse = int.MinValue;
            lotjState.PulseOutbox.Clear();
            lotjState.StateRevision = 0;
            lotjDecisions = 0;
            lotjState.BroadcastTimer = 0f;
            lotjState.RunActive = false;
            if (IsClient)
            {
                lotjState.StaleEpoch = lotjState.AdoptedEpoch;
                lotjState.StaleEpochValid = lotjState.AdoptedEpoch != 0;
                lotjState.AdoptedEpoch = 0;
                lotjState.MirrorRevision = 0;
                lotjMirrorPresent = false;
                lotjState.MirrorWasPresent = false;
                lotjState.MirrorCurseMean = -1f;
                lotjState.MirrorDecisions = 0;
                lotjState.MirrorReportedFloor = 0;
                lotjState.MirrorFloor = myFloor;
            }
            else
            {
                lotjState.Present = false;
                lotjState.PresentFloor = int.MinValue;
                lotjState.RunEpoch = NextLordOfTheJammedEpoch(lotjState.RunEpoch);
            }
            lotjState.RunsReset++;
            if (lotjState.Logged < 64)
            {
                lotjState.Logged++;
                LogBoth("LOTJ-RESET: " + reason + " role=" + (IsClient ? "client" : "host")
                    + " epoch=" + lotjState.RunEpoch);
            }
        }

        private static byte NextLordOfTheJammedEpoch(byte current)
        {
            return current >= 255 ? (byte)1 : (byte)(current + 1);
        }

        // ------------------------------------------------------------------
        // 只读探针 + 诊断
        // ------------------------------------------------------------------
        // 清单 P5-5 的 A 级争点是"原生 LotJ 带不带 `AIActor`"（决定客户端会不会把他流放）。
        // 源码证据说"不带"（`SuperReaperController : BraveBehaviour`，无 `HealthHaver`/`EnemyGuid`），
        // 但这条必须有实机证据：实体在场时探一次组件，把答案写进 diag。
        private void LordOfTheJammedProbeReaper()
        {
            SuperReaperController reaper = SuperReaperController.Instance;
            if (reaper == null)
            {
                lotjState.LocalObjectSeen = false;
                return;
            }
            lotjState.LocalObjectSeen = true;
            int instance = reaper.gameObject != null ? reaper.gameObject.GetInstanceID() : 0;
            if (lotjState.ReaperKindKnown && lotjState.ReaperKindInstance == instance) return;
            lotjState.ReaperKindKnown = true;
            lotjState.ReaperKindInstance = instance;
            bool hasActor = reaper.GetComponent<AIActor>() != null;
            lotjState.ReaperHasAiActor = hasActor;
            if (hasActor) lotjState.ReaperAiActorProbes++;
            else lotjState.ReaperPlainProbes++;
            LogBoth("LOTJ-PROBE: aiActor=" + (hasActor ? 1 : 0) + " slot=" + mySlot
                + " floor=" + (IsClient ? myFloor : hostFloorCounter)
                + " role=" + (IsClient ? "client" : "host"));
        }

        // 每个状态变化一行（夹具读取的 token，格式固定）：
        //   LOTJ: state=<0/1> curseMean=<v> slot=<n> floor=<f> role=<host/client> src=<...>
        private void LordOfTheJammedDiagState(string source)
        {
            bool present = IsClient ? lotjMirrorPresent : lotjState.Present;
            LogBoth("LOTJ: state=" + (present ? 1 : 0)
                + " curseMean=" + LordOfTheJammedDiagMean().ToString(CultureInfo.InvariantCulture)
                + " slot=" + mySlot
                + " floor=" + (IsClient ? myFloor : hostFloorCounter)
                + " role=" + (IsClient ? "client" : "host")
                + " src=" + source);
        }

        // 主机用四人均值（`AverageCurse()`），客户端用主机报来的均值（本地那张表只有自己一槽，
        // 算出来的"均值"没有意义）。`-1` = 还不知道。
        private int LordOfTheJammedDiagMean()
        {
            if (IsClient) return (int)Mathf.Round(lotjState.MirrorCurseMean);
            return LordOfTheJammedMeanCurse();
        }

        private void LordOfTheJammedDiagDecide(string source, int curseMean, int localCurse, bool allow)
        {
            LogBoth("LOTJ-DECIDE: slot=" + mySlot + " mean=" + curseMean
                + " local=" + localCurse
                + " allow=" + (allow ? 1 : 0)
                + " floor=" + (IsClient ? myFloor : hostFloorCounter)
                + " role=" + (IsClient ? "client" : "host")
                + " src=" + source);
        }

        private string DescribeLordOfTheJammed()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(IsClient ? (lotjMirrorPresent ? "on" : "off") : (lotjState.Present ? "on" : "off"))
                .Append(":trig=").Append(lotjState.NativeTriggers)
                .Append(":sum=").Append(lotjHostSummons)
                .Append(":deny=").Append(lotjDeniedByMean)
                .Append(":ns=").Append(lotjState.NativeSpawns)
                .Append(":csup=").Append(lotjState.ClientSuppressed)
                .Append(":cmd=").Append(lotjState.CommandedSpawns)
                .Append(":rsp=").Append(lotjReplaySpawns);
            if (lotjState.ReplayDespawns > 0) sb.Append(":rdsp=").Append(lotjState.ReplayDespawns);
            if (lotjState.Despawns > 0) sb.Append(":dsp=").Append(lotjState.Despawns);
            if (lotjState.SpawnDeferrals > 0) sb.Append(":def=").Append(lotjState.SpawnDeferrals);
            if (lotjState.SpawnFailures > 0) sb.Append(":fail=").Append(lotjState.SpawnFailures);
            if (lotjState.VanillaTriggers > 0) sb.Append(":van=").Append(lotjState.VanillaTriggers);
            sb.Append(":tx=").Append(lotjState.StateSends).Append('/').Append(lotjState.PulseSends);
            if (lotjState.PulseResends > 0) sb.Append(":re").Append(lotjState.PulseResends);
            if (lotjState.StateSkips > 0 || lotjState.PulseSkips > 0)
                sb.Append(":ns2=").Append(lotjState.StateSkips).Append('/').Append(lotjState.PulseSkips);
            if (IsClient)
                sb.Append(":rx=").Append(lotjState.StatesReceived).Append(":app=").Append(lotjState.StateApplies)
                    .Append(":fl=").Append(lotjState.MirrorFloor).Append(":rf=").Append(lotjState.MirrorReportedFloor)
                    .Append(":md=").Append(lotjState.MirrorDecisions);
            else if (lotjState.PulsesReceived > 0 || lotjState.PulsesRejected > 0)
                sb.Append(":rx=").Append(lotjState.PulsesReceived).Append(":rej=").Append(lotjState.PulsesRejected);
            if (lotjState.StateRejects > 0) sb.Append(":srej=").Append(lotjState.StateRejects);
            if (lotjState.ActorHookSeen > 0) sb.Append(":hook=").Append(lotjState.ActorHookSeen);
            sb.Append(":probe=").Append(lotjState.ReaperPlainProbes).Append('/').Append(lotjState.ReaperAiActorProbes);
            if (lotjState.ReaperKindKnown) sb.Append(":aiactor=").Append(lotjState.ReaperHasAiActor ? 1 : 0);
            sb.Append(":obj=").Append(lotjState.LocalObjectSeen ? 1 : 0);
            sb.Append(":avg").Append(IsClient ? LordOfTheJammedDiagMean() : LordOfTheJammedMeanCurse())
                .Append(":d=").Append(lotjState.DecisionsTotal)
                .Append(":e=").Append(lotjState.RunEpoch).Append(":rst=").Append(lotjState.RunsReset);
            if (lotjState.PresentFloor != int.MinValue) sb.Append(":pf=").Append(lotjState.PresentFloor);
            if (!string.IsNullOrEmpty(lotjState.ResetReason)) sb.Append(":why=").Append(lotjState.ResetReason);
            return sb.ToString();
        }

        // P5-5 与 `OnEnemyEnabled` 的边界（`EtgMultiplayerMod.cs` 的客户端流放分支）：
        // LotJ 是"每端本地权威"的**唯一**例外——他按原版跟随本端玩家、锁本端商店，既不能流放，
        // 也不能被主机登记进 `enemyStates`（那会给其余三端各造一只复制体）。这条分支只在原生
        // prefab 带 `AIActor` 时才会被走到（实测值见 `LOTJ-PROBE`），把它写成显式条件是为了让
        // "边界在哪"这件事在代码里可读，而不是依赖"恰好进不来"。
        private void NoteLordOfTheJammedActor(AIActor actor)
        {
            lotjState.ActorHookSeen++;
            LordOfTheJammedProbeReaper();
            if (lotjState.Logged < 64)
            {
                lotjState.Logged++;
                LogBoth("LOTJ-ENEMYHOOK: recognized local reaper actor (slot=" + mySlot + ")");
            }
        }

        // ------------------------------------------------------------------
        // 夹具入口（P5-5）：不需要真机召唤也能驱动同一条状态机。
        // 线上布局与形状校验的真源在 `LordOfTheJammedRules`（同文件、Unity-free）。
        // ------------------------------------------------------------------
        public bool LordOfTheJammedShouldSummonForTest(int curseMean)
        {
            return LordOfTheJammedRules.ShouldSummon(curseMean);
        }

        public int LordOfTheJammedMeanCurseForTest() { return LordOfTheJammedMeanCurse(); }

        public byte[] LordOfTheJammedPulsePacketForTest(int localCurse, int floor)
        {
            return LordOfTheJammedRules.BuildPulsePacket(lotjState.AdoptedEpoch, lotjState.PulseSeq + 1, localCurse, floor);
        }

        public byte[] LordOfTheJammedStatePacketForTest(bool present, float curseMean, int floor)
        {
            return LordOfTheJammedRules.BuildStatePacket(lotjState.RunEpoch, lotjState.StateRevision + 1, present,
                curseMean, floor, lotjDecisions);
        }

        public void LordOfTheJammedApplyPulseForTest(int slot, byte[] packet)
        {
            HandleLordOfTheJammedPulsePacket(slot, packet);
        }

        public void LordOfTheJammedApplyStateForTest(byte[] packet) { AcceptLordOfTheJammedState(packet); }

        // 离线驱动一次主机裁决（等价于"收到一次触发上报"），不依赖原生对象。
        public void LordOfTheJammedJudgeForTest() { LordOfTheJammedHostJudge("test"); }

        public int LordOfTheJammedPresentForTest()
        {
            return (IsClient ? lotjMirrorPresent : lotjState.Present) ? 1 : 0;
        }

        public int LordOfTheJammedFlavorForTest()
        {
            // 1 = 实体带 `AIActor`（会被 `OnEnemyEnabled` 看到），0 = 不带（源码推断），-1 = 还没探过。
            if (!lotjState.ReaperKindKnown) return -1;
            return lotjState.ReaperHasAiActor ? 1 : 0;
        }

        public void LordOfTheJammedTickForTest(float dt) { TickLordOfTheJammed(dt); }

        public void LordOfTheJammedResetForTest(string reason) { ResetLordOfTheJammedState(reason); }

        public string LordOfTheJammedDiagForTest() { return DescribeLordOfTheJammed(); }
    }
}
