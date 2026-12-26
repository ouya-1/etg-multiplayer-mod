using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // 矿车契约（D27）：一辆车**容量 4**，**驾驶者唯一**，驾驶权属于车上最早上车的那一位。
    //
    // 关键前提：**每个进程只有一个本地玩家**（`GameManager.Instance.PrimaryPlayer`），其余三人是复制体
    // ghost。原生 `MineCartController` 只有 `m_rider`/`m_secondaryRider` 两个槽位，而每个进程里可能去占这
    // 两个槽位的只有该进程自己的那一个本地玩家，所以四端之间**不会互相抢**这两个原生槽位 —— 于是：
    //   * **不需要反射改原生私有字段**：每端的原生 rider 槽只服务本端的那一位驾驶者；
    //   * **只有驾驶者这一端**走原生上车（`MineCartController.BecomeOccupied`），原生转向/加减速照常可用；
    //   * 其余乘员由 mod 钉在车上（锁输入 + 每帧钉座位锚点）。他们不是原生 rider，天生不能转向；
    //   * 车的运动由驾驶者那一端原生模拟，其余端**按驾驶者上报的位姿把本端那辆原生车挪过去**
    //     （与 ghost 钉住同款写法）。这一步不是可选项：空车在原生的 `Update` 里会把 `PathSpeed` 收到 0
    //     并 `Paused = true`，所以非驾驶端的那辆车自己是不会动的，不挪就等于把乘员钉在一辆停着的车上。
    //
    // 分工：
    //   * host 权威：注册表 `cartKey -> 乘员槽位表（上车顺序） + 驾驶位`，校验上下车、广播全表与车位姿；
    //   * 客户端：只发请求（上车/下车/车位姿），收到广播后决定自己是"驾驶者"（原生上车）还是"乘员"（钉住）。
    //
    // 身份：`MineCartKey` 用「房间基准格 + 该车路径的**起点格**」算哈希（与 `EnvironmentId` 同一套
    // FNV-1a 形状）。**必须用路径起点而不是车的当前格**：车会沿路径滚动，用当前位置当身份的话上车之后键就
    // 变了，注册表/乘员表/驾驶位会跟着漂。路径起点来自房间序列化数据（`assignedPathStartNode`），四端一致。
    public partial class EtgMultiplayerPlugin
    {
        // opcode（`MsgMineCartRequest` / `MsgMineCartState`）定义在 `EtgMultiplayerMod.cs` 的常量区，
        // 与其它消息族放在一起；这里只放矿车契约自己的包体布局常量。
        private const int MineCartPacketSize = 40;
        private const int MineCartCapacity = 4;
        // 请求与状态共用一个 40 字节包体，头 8 字节相同（magic/type/slot/op/revision），[8..] 之后两种消息
        // 各用各的字段。乘员表按**上车顺序**排列，所以"车上最早者"就是 `riders[0]`，驾驶权转移不需要时间戳。
        private const byte MineCartOpBoard = 1;       // 请求：我要上这辆车
        private const byte MineCartOpLeave = 2;       // 请求：我下车了 / 我要下车
        private const byte MineCartOpPose = 3;        // 请求（仅驾驶者）：本端这辆车的位姿
        private const byte MineCartKindState = 4;     // 状态
        private const byte MineCartNoDriver = 255;
        private const int MineCartKeyOffset = 8;
        private const int MineCartCartPosOffset = 12;
        // 请求：[20..27] = 请求者自己的位置（host 校验用）。状态：[20] = 人数，[21] = 驾驶位，[22..25] = 槽位表。
        private const int MineCartPlayerPosOffset = 20;
        private const int MineCartRiderCountOffset = 20;
        private const int MineCartDriverOffset = 21;
        private const int MineCartRiderSlotOffset = 22;
        // #1: 0x8D 保留区 [26..31]（包长严格保持 40 字节，CompatRevision=396）：
        // [26]=emptyMode (0=LegacyEmpty, 1=Parked, 2=WarpedToStart), [27]=flags(0), [28..31]=uint32 stateSeq。
        private const int MineCartEmptyModeOffset = 26;
        private const int MineCartFlagsOffset = 27;
        private const int MineCartStateSeqOffset = 28;
        private const byte MineCartEmptyModeLegacy = 0;
        private const byte MineCartEmptyModeParked = 1;
        private const byte MineCartEmptyModeWarped = 2;
        // 本端角色：本进程的本地玩家相对这辆车是什么身份。
        private const int MineCartRoleNone = 0;
        private const int MineCartRoleDriver = 1;     // 原生上车，转向走原生
        private const int MineCartRolePassenger = 2;  // 被 mod 钉在座位上，输入锁死
        // 原生交互半径：`MineCartController.GetDistanceToPoint` 返回 `距离 / 2`（以车的 `UnitCenter` 为准），
        // 而房间侧的 `GetNearestInteractable(center, 1f, player)` 拿 1f 去比，所以矿车真正的交互半径是
        // **2 个世界单位**。按下交互键又落在这个半径内 = 本端把这次交互当作上/下车处理。
        private const float MineCartInteractRange = 2f;
        // 车上的人离车超过这个距离（或不在车的房间里）就出表：掉坑、被击退、被传送都会落到这一条。
        private const float MineCartLeaveRange = 4f;
        // 请求的重发节奏与总期限，与 `ClientEnvironmentRequest` 同一套取舍（0.35s 一次，5s 放弃）。
        private const float MineCartRequestRetryInterval = 0.35f;
        private const float MineCartRequestTotalTimeout = 5f;
        // host 广播乘员表 + 车位姿的间隔（也是驾驶者上报车位姿的间隔）。
        private const float MineCartStateInterval = 0.1f;
        // 客户端多久没收到某个 key 的状态就认为 host 那边不再管这辆车了（掉线/换房），撤角色而不是永远钉着。
        private const float MineCartStateTimeout = 3f;
        // 驾驶者这一端从"被告知我是驾驶者"到"原生上车成功"的宽限：超时就上报下车，让 host 把驾驶权交给车上
        // 下一位，而不是永远占着驾驶位（车被敌人占着、本端还没准备好时就会走到这条）。
        private const float MineCartBoardGrace = 1f;
        private const byte MineCartKeyKind = 0xC7;    // 只用来把矿车键与其它 id 家族分开
        private const int MineCartKeyLimit = 64;      // 有界字典：上限 64 个 key，FIFO 淘汰最旧的
        private const float MineCartIndexSeconds = HiddenFloorSceneCache.RefreshSeconds;

        // host 权威注册表（客户端是最近一次广播的镜像，两端共用同一份字段）：
        //   cartRiders : cartKey -> 乘员槽位表，**顺序 = 上车顺序**（`riders[0]` = 车上最早者）
        //   cartDrivers: cartKey -> 驾驶位槽位（MineCartNoDriver = 无）
        private readonly Dictionary<int, List<int>> cartRiders = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, int> cartDrivers = new Dictionary<int, int>();

        private sealed class MineCartState
        {
            public readonly Dictionary<int, Vector2> cartAuthoritativePose = new Dictionary<int, Vector2>();
            public readonly Dictionary<int, float> cartPoseSampleAt = new Dictionary<int, float>();
            // 外观复述的幂等缓存（按 cart key）：动画名 + 帧率分数一致就不重放。
            public readonly Dictionary<int, string> cartWheelClip = new Dictionary<int, string>();
            public readonly Dictionary<int, float> cartWheelFraction = new Dictionary<int, float>();

            // #1: 0x8D 单调状态序号与权威空车停泊/归位表 + 3 次补发队列
            public uint hostCartStateSeq;
            public readonly Dictionary<int, uint> cartLastStateSeq = new Dictionary<int, uint>(64);
            public uint cartLocalSeatSeq;

            public readonly Dictionary<int, EmptyCartAuthState> cartEmptyAuthoritativeState =
                new Dictionary<int, EmptyCartAuthState>(64);

            // #1: 司机 + 乘客统一防 1-RTT 旧包回吸抑制窗与翻滚/下车保护窗
            public int cartPendingLeaveKey;
            public float cartPendingLeaveUntil;
            public uint cartPendingLeaveMinSeq;
            public SerializedPath cartLastEvacuatedPath;
            public Vector2 cartLastEvacuatedPos;
            public float cartLastEvacuatedUntil;
            public bool cartSavedKnockbackValid;
            public float cartSavedKnockbackMultiplier = 1f;

            // 诊断（只读）：上一次打印该 key 时那具车对象的 `rcalls` 快照 ⇒ `dcalls=` = 两次打印之间前缀被调用的次数。
            // `dcalls=0` 就说明"前缀根本没在这具对象上跑"（对象不活跃 / 不是这具），而不是"跑了但被门禁挡下"。
            public readonly Dictionary<int, int> cartRestateCallsAtLog = new Dictionary<int, int>();

            public readonly Dictionary<int, string> cartRidersSignature = new Dictionary<int, string>();
            public readonly Dictionary<int, float> cartRidersChangedAt = new Dictionary<int, float>();

            public readonly Dictionary<int, float> cartAppearanceLogAt = new Dictionary<int, float>();
            public readonly Dictionary<int, float> cartStateSentAt = new Dictionary<int, float>();
            public readonly Dictionary<int, float> cartStateAt = new Dictionary<int, float>();
            public readonly Dictionary<int, float> cartPoseSentAt = new Dictionary<int, float>();
            public readonly List<int> cartKeyOrder = new List<int>();
            public readonly List<int> cartKeyScratch = new List<int>();
            public readonly List<int> cartRidersScratch = new List<int>();

            public readonly List<int> mineCartUnverifiedScratch = new List<int>();

            // 本端角色的落地状态。
            public int cartLocalRole = MineCartRoleNone;
            public MineCartController cartLocalRoleCart;
            public bool cartLocalDriverNative;   // 驾驶者身份已经落到原生（player.currentMineCart == 车）
            public bool mineCartAuthorizingNativeBoard; // 仅本模组授权原生上车期间放行 BecomeOccupied
            public float cartLocalDriverSince;   // 被告知"你是驾驶者"的时刻（上车宽限计时）

            // 客户端未确认的上/下车请求（事务式：丢了就重发，直到权威表给出结论或超时）。
            public byte[] pendingCartRequest;
            public int pendingCartRequestKey;
            public byte pendingCartRequestOp;
            public float pendingCartRequestFirstSentAt;
            public float pendingCartRequestNextRetryAt;
            public readonly Dictionary<string, float> mineCartLogLast = new Dictionary<string, float>();
            public long mineCartLogSuppressed;

            // 诊断计数（下一轮的夹具按这些读数判断契约是否成立）。
            public long cartBoardRequests, cartBoardRejects, cartBoardsApplied, cartLeaveRequests;
            public long cartDriverTransfers, cartEvictions, cartStatesSent, cartStatesReceived;
            public long cartStateRejects, cartPoseReports, cartPoseRejects, cartRequestRetries, cartRequestExpired;
            public long cartPins, cartPinsReleased, cartDriverBoardTimeouts, cartDriverNativeLeaves, cartDriverEvacuations;
            public long cartStaleTables, cartUnresolved;
            public long cartWheelPlays, cartWheelStops;

            public long cartAppearanceLogSuppressed;
        }

        private readonly MineCartState mineCartState = new MineCartState();

        // Keep the exact direct fields and declared seat-box fields used by native diagnostics and CacheCensus.
        private sealed class MineCartSeatsState : IMineCartSeatState
        {
            // 冻结的"原生车表"（按房间）：key / 起点节点号 / 起点格，三者同序（升序）。
            // "起点格"必须与 key 一起冻结：key 就是（房间基准格 + 起点格）算出来的，
            // 后面排补车位时要避开的正是**格**，用活着的车现算会让"某辆车被炸没了"改掉补车位。
            public readonly Dictionary<int, List<int>> cartSeatNativeKeys = new Dictionary<int, List<int>>();
            public readonly Dictionary<int, List<int>> cartSeatNativeStarts = new Dictionary<int, List<int>>();
            public readonly Dictionary<int, List<IntVector2>> cartSeatNativeCells =
                new Dictionary<int, List<IntVector2>>();
            // 已排定的补车位：起点节点号 + 起点格（同序，索引 = 补车位序号）。
            public readonly Dictionary<int, List<int>> cartSeatSlotStart = new Dictionary<int, List<int>>();
            public readonly Dictionary<int, List<IntVector2>> cartSeatSlotCells =
                new Dictionary<int, List<IntVector2>>();
            // 本房间补出来的车的 key（升序），用于托管集合与四端观察。
            public readonly Dictionary<int, List<int>> cartSeatRoomExtras = new Dictionary<int, List<int>>();
            // "两拍一致才冻结"的临时表：房间装配是跨帧的，一拍可能只看到一半的车。
            public readonly Dictionary<int, List<int>> cartSeatPendingKeys = new Dictionary<int, List<int>>();
            // 本次扫描的观察结果（房间键 -> 该房间的车 key，升序）。
            public readonly Dictionary<int, List<int>> cartSeatObserved = new Dictionary<int, List<int>>();
            // 本层**被骑过**的车：归位规则只碰从没被骑过的（见文件头第 3 条）。
            public readonly HashSet<int> cartSeatRidden = new HashSet<int>();
            public readonly List<IntVector2> cartSeatUsedCells = new List<IntVector2>();
            public readonly List<SpeculativeRigidbody> cartSeatBodies = new List<SpeculativeRigidbody>();
            public int cartSeatPairsSignature;
            public float cartSeatNextPassAt;
            public int cartSeatPlayers;
            public int cartSeatPlanTarget;
            // #2005: once a floor's native prototype-path mine carts have settled (2 empty passes or all
            // observed rooms frozen & spawned), stop running full-heap FindObjectsOfType every 0.5s.
            public Dungeon cartSeatSettledDungeon;
            public bool cartSeatFloorSettled;
            public int cartSeatEmptyPasses;
            public int cartSeatSettledPlayers;
            public long cartSeatSpawned, cartSeatFailures, cartSeatPairRegistrations;
            public string cartSeatLastFailure;

            // 全场景扫一遍"房间原型路径上的车"，按房间归成升序表；顺路把 `mineCartHandles` 索引建起来，
            // 后面的每帧对账（归位 / 例外）就只看缓存，不再做任何扫描。
            public readonly HashSet<RoomHandler> infiniteMinecartRooms = new HashSet<RoomHandler>();
            public bool infiniteMinecartRoomsScanned;

            internal readonly EtgMultiplayer.MineCartSeatCoordinator Coordinator;
            internal MineCartSeatsState() { Coordinator = new EtgMultiplayer.MineCartSeatCoordinator(this); }

            Dictionary<int, List<int>> IMineCartSeatState.NativeKeys { get { return cartSeatNativeKeys; } }
            Dictionary<int, List<int>> IMineCartSeatState.NativeStarts { get { return cartSeatNativeStarts; } }
            Dictionary<int, List<IntVector2>> IMineCartSeatState.NativeCells { get { return cartSeatNativeCells; } }
            Dictionary<int, List<int>> IMineCartSeatState.SlotStarts { get { return cartSeatSlotStart; } }
            Dictionary<int, List<IntVector2>> IMineCartSeatState.SlotCells { get { return cartSeatSlotCells; } }
            Dictionary<int, List<int>> IMineCartSeatState.RoomExtras { get { return cartSeatRoomExtras; } }
            Dictionary<int, List<int>> IMineCartSeatState.PendingKeys { get { return cartSeatPendingKeys; } }
            Dictionary<int, List<int>> IMineCartSeatState.Observed { get { return cartSeatObserved; } }
            HashSet<int> IMineCartSeatState.Ridden { get { return cartSeatRidden; } }
            List<IntVector2> IMineCartSeatState.UsedCells { get { return cartSeatUsedCells; } }
            List<SpeculativeRigidbody> IMineCartSeatState.Bodies { get { return cartSeatBodies; } }
            HashSet<RoomHandler> IMineCartSeatState.InfiniteRooms { get { return infiniteMinecartRooms; } }
            int IMineCartSeatState.PairsSignature { get { return cartSeatPairsSignature; } set { cartSeatPairsSignature = value; } }
            float IMineCartSeatState.NextPassAt { get { return cartSeatNextPassAt; } set { cartSeatNextPassAt = value; } }
            int IMineCartSeatState.Players { get { return cartSeatPlayers; } set { cartSeatPlayers = value; } }
            int IMineCartSeatState.PlanTarget { get { return cartSeatPlanTarget; } set { cartSeatPlanTarget = value; } }
            Dungeon IMineCartSeatState.SettledDungeon { get { return cartSeatSettledDungeon; } set { cartSeatSettledDungeon = value; } }
            bool IMineCartSeatState.FloorSettled { get { return cartSeatFloorSettled; } set { cartSeatFloorSettled = value; } }
            int IMineCartSeatState.EmptyPasses { get { return cartSeatEmptyPasses; } set { cartSeatEmptyPasses = value; } }
            int IMineCartSeatState.SettledPlayers { get { return cartSeatSettledPlayers; } set { cartSeatSettledPlayers = value; } }
            long IMineCartSeatState.Spawned { get { return cartSeatSpawned; } set { cartSeatSpawned = value; } }
            long IMineCartSeatState.Failures { get { return cartSeatFailures; } set { cartSeatFailures = value; } }
            long IMineCartSeatState.PairRegistrations { get { return cartSeatPairRegistrations; } set { cartSeatPairRegistrations = value; } }
            string IMineCartSeatState.LastFailure { get { return cartSeatLastFailure; } set { cartSeatLastFailure = value; } }
            bool IMineCartSeatState.InfiniteRoomsScanned { get { return infiniteMinecartRoomsScanned; } set { infiniteMinecartRoomsScanned = value; } }
        }

        private readonly MineCartSeatsState mineCartSeatsState = new MineCartSeatsState();

        // 本层托管的车（升序）。夹具按它做四端比对，所以顺序必须是确定的。
        private readonly List<int> cartSeatManagedList = new List<int>();

        private MineCartHandle CachedMineCartHandle(int key)
        {
            MineCartHandle handle;
            if (key <= 0 || !mineCartHandles.TryGetValue(key, out handle)) return null;
            return handle != null && handle.cart != null ? handle : null;
        }

        // Only the two native components leave the private handle cache. No per-frame delegate
        // or enumerable adapter is needed to inspect the private player roster.
        internal struct MineCartSeatPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal MineCartSeatPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool IsClient { get { return owner.IsClient; } }
            internal int RemoteCount { get { return owner.remotePlayers.Count; } }
            internal int CountAssigned() { return owner.CountAssigned(); }
            internal bool ScanAllowed() { return owner.EnvironmentScanAllowed(); }
            internal List<int> Managed { get { return owner.cartSeatManagedList; } }
            internal Dictionary<int, float> DriftSince { get { return owner.cartSeatDriftSince; } }
            internal void ExpectNativeStart(int id) { owner.cartSeatPendingStaticStart.Add(id); }
            internal bool HasRiderEntry(int key) { return owner.cartRiders.ContainsKey(key); }
            internal bool Keyed(MineCartController cart) { return IsMineCartKeyed(cart); }
            internal int Key(MineCartController cart) { return MineCartKey(cart); }
            internal void Track(MineCartController cart, int key, SerializedPath path)
            {
                FreezeCartIdentity(cart, key, path);
                owner.RegisterKeyedCart(cart, key);
            }
            internal MineCartController CachedCart(int key, out PathMover mover)
            {
                MineCartHandle handle = owner.CachedMineCartHandle(key);
                mover = handle != null ? handle.mover : null;
                return handle != null ? handle.cart : null;
            }
            internal MineCartController CachedCart(int key)
            {
                MineCartHandle handle = owner.CachedMineCartHandle(key);
                return handle != null ? handle.cart : null;
            }
            internal bool RemoteNear(Vector2 startPos, float radiusSq)
            {
                foreach (KeyValuePair<int, Peer> pair in owner.remotePlayers)
                {
                    Peer peer = pair.Value;
                    if (peer == null || !peer.hasPos) continue;
                    Vector2 peerPos = peer.netPos;
                    if ((peerPos - startPos).sqrMagnitude < radiusSq) return true;
                }
                return false;
            }
            internal void Warp(PathMover mover, MineCartController cart) { owner.StaticWarpCartToStart(mover, cart); }
            internal void PublishWarp(int key, Vector2 start) { owner.RecordAndBroadcastHostEmptyCartState(key, MineCartEmptyModeWarped, start); }
            internal bool CanCartLog(string channel) { return owner.CanMineCartLog(channel); }
            internal void CartLog(string channel, string message) { owner.MineCartLog(channel, message); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal static bool Finite(float value) { return EtgMultiplayerPlugin.IsFinite(value); }
        }

        private const string MineCartCrushSource = EtgMultiplayer.MineCartSeatCoordinator.MineCartCrushSource;
        private int SessionPlayerCount() { return EtgMultiplayer.MineCartSeatCoordinator.SessionPlayerCount(new EtgMultiplayer.EtgMultiplayerPlugin.MineCartSeatPort(this)); }
        private bool LocalCartCrushDamage(HealthHaver health) { return EtgMultiplayer.MineCartSeatCoordinator.LocalCartCrushDamage(health); }
        private void TickMineCartSeats() { mineCartSeatsState.Coordinator.TickMineCartSeats(new EtgMultiplayer.EtgMultiplayerPlugin.MineCartSeatPort(this)); }
        private void ClearMineCartSeats() { mineCartSeatsState.Coordinator.ClearMineCartSeats(new EtgMultiplayer.EtgMultiplayerPlugin.MineCartSeatPort(this)); }

        // 权威位姿的"最近一步"与它那一拍的时刻：镜像端的外观（深度轴向 + 轮速）用它当输入。
        // 四端读到的是**同一串位姿值**（驾驶者上报 → host 原样转播），所以这一步是四端同值的量。
        private readonly Dictionary<int, Vector2> cartPoseStep = new Dictionary<int, Vector2>();

        private readonly Dictionary<int, int> cartRestateFrame = new Dictionary<int, int>();

        // #1: 冻结身份与初始路径缓存（按 instanceId），防道岔改写 Path 与跨房边界导致 key 漂移
        private static readonly Dictionary<int, int> cartInstanceInitialKey = new Dictionary<int, int>(64);
        private static readonly Dictionary<int, SerializedPath> cartInstanceInitialPath = new Dictionary<int, SerializedPath>(64);
        private readonly HashSet<int> cartSeatPendingStaticStart = new HashSet<int>();
        private readonly Dictionary<int, float> cartSeatDriftSince = new Dictionary<int, float>(32);

        private struct EmptyCartAuthState
        {
            public byte emptyMode;
            public Vector2 pose;
            public uint seq;
            public int remainingBursts;
            public float nextBurstAt;
        }

        private static readonly FieldInfo PathMoverCurrentIndexField =
            AccessTools.Field(typeof(PathMover), "m_currentIndex");
        private static readonly FieldInfo PathMoverCurrentDeltaField =
            AccessTools.Field(typeof(PathMover), "m_currentIndexDelta");
        private static readonly FieldInfo PathMoverPrevMotionField =
            AccessTools.Field(typeof(PathMover), "prevMotionVec");
        private static readonly MethodInfo PathMoverPathToNextNodeMethod =
            AccessTools.Method(typeof(PathMover), "PathToNextNode");
        // 诊断（只读）：每个 key 上复述**累计**发生过多少次 —— 一次采样就能回答"这辆车到底被复述过没有"。
        private readonly Dictionary<int, int> cartRestateCount = new Dictionary<int, int>();
        // 诊断（只读）：**每具车对象**被复述前缀调用过多少次（按 `GetInstanceID` 计）。
        // `rcalls>0` 而 `rkey=0` ⇒ 前缀在跑、是门禁挡住的；`rcalls=0` ⇒ 该对象的 `LateUpdate` 根本没跑
        // （房间被停用/对象 inactive），那一行的取值就是**陈旧读数**，不是外观分歧。
        private readonly Dictionary<int, int> cartRestateCalls = new Dictionary<int, int>();
        // 诊断（只读）：**每具车对象**上复述前缀被各条门禁挡下的次数直方图（`reason -> count`）。
        // 一次采样就能回答"这辆车为什么没被复述"，不必再猜。
        private readonly Dictionary<int, Dictionary<string, int>> cartRestateBails =
            new Dictionary<int, Dictionary<string, int>>();

        // 诊断（只读）：该车对象上**最后一次**被前缀调用时的帧号 —— 与打印行的 `frame=` 一比就知道
        // "前缀是不是已经不在这具对象上跑了"（`lf` 远小于 `frame` ⇒ 它早就不跑了，读数冻住了）。
        private readonly Dictionary<int, int> cartRestateLastFrame = new Dictionary<int, int>();
        // 乘员表**稳定**判定：某 key 的乘员集合（有序）自上次变化起已过 `CartRidersSettledSeconds`。
        // 为什么需要它：外观复述跑在 `LateUpdate`，而本行打印在 `Update` —— 乘员**刚到**的那一拍打印出来的是
        // 复述之前的值（`restate=0` + 原生空车外观），那是**过渡拍**不是分歧（2026-09-22 `W-6` 实测）。
        // 判据门据此优先取 `settled=1` 的行做代表行。
        private const float CartRidersSettledSeconds = 0.5f;

        private bool CartRidersSettled(int key, float now)
        {
            List<int> riders;
            if (!cartRiders.TryGetValue(key, out riders) || riders.Count == 0) return false;
            string signature = JoinSlots(riders);
            string previous;
            if (!mineCartState.cartRidersSignature.TryGetValue(key, out previous) || previous != signature)
            {
                mineCartState.cartRidersSignature[key] = signature;
                mineCartState.cartRidersChangedAt[key] = now;
                return false;
            }
            float changedAt;
            if (!mineCartState.cartRidersChangedAt.TryGetValue(key, out changedAt)) return false;
            return now - changedAt >= CartRidersSettledSeconds;
        }

        // 诊断（只读）：两次打印之间该车对象上的前缀调用次数（第一次打印返回 -1）。
        private int CartRestateCallDelta(int key, MineCartController cart)
        {
            int calls;
            cartRestateCalls.TryGetValue(cart.GetInstanceID(), out calls);
            int previous;
            bool had = mineCartState.cartRestateCallsAtLog.TryGetValue(key, out previous);
            mineCartState.cartRestateCallsAtLog[key] = calls;
            return had ? calls - previous : -1;
        }

        private bool HasCartRiders(int key)
        {
            List<int> riders;
            return key > 0 && cartRiders.TryGetValue(key, out riders) && riders.Count > 0;
        }

        // 本端那辆车（按 key 缓存）：`seat` 是原生座位锚点 `attachTransform`，`mover` 用来在非驾驶端把车停住。
        private sealed class MineCartHandle
        {
            public int key;
            public MineCartController cart;
            public PathMover mover;
            public Transform seat;
            public bool verified;   // 按身份哈希认出来的（false = 按位置兜底绑定）
        }
        private readonly Dictionary<int, MineCartHandle> mineCartHandles = new Dictionary<int, MineCartHandle>();
        private readonly Dictionary<int, float> mineCartMissAt = new Dictionary<int, float>();

        // 外观复述（G1/G2）：接管了几拍、写了几次深度、重放了几次动画、停了几次。
        private long cartAppearanceTicks, cartDepthWrites;

        private int LocalCartSlot
        {
            get { return IsClient ? mySlot : 0; }
        }

        private void InstallMineCartHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(MineCartController), "HandlePlayerRiderInput"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("MineCartRiderInputPrefix")));
            MethodInfo interact = AccessTools.Method(typeof(MineCartController), "Interact",
                new Type[] { typeof(PlayerController) });
            if (interact != null)
                harmony.Patch(interact, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartInteractPrefix")));
            MethodInfo becomeOccupied = AccessTools.Method(typeof(MineCartController), "BecomeOccupied",
                new Type[] { typeof(PlayerController) });
            if (becomeOccupied != null)
                harmony.Patch(becomeOccupied, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartBecomeOccupiedPrefix")));
            // 外观复述必须挂在**原生写完深度/轮速之后**：本 mod 把镜像端的 `PathMover.Paused` 钉住，
            // 原生 `LateUpdate` 那段 `if (!Paused) UpdateAnimations()` 因此整段不跑，而它的 EMPTY 分支
            // 又会每帧把深度改回"空车"那一套。用 prefix 直接接管该方法（值由本端按权威量写），
            // 所以既没有"原生写一次、我们改一次"的每帧对打，也没有第二份 `UpdateZDepth`。
            MethodInfo lateUpdate = AccessTools.Method(typeof(MineCartController), "LateUpdate");
            if (lateUpdate != null)
                harmony.Patch(lateUpdate, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartLateUpdatePrefix")));
            MethodInfo cornerReached = AccessTools.Method(typeof(MineCartController), "HandleCornerReached");
            if (cornerReached != null)
                harmony.Patch(cornerReached, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartHandleCornerReachedPrefix")));
            MethodInfo pathMoverStart = AccessTools.Method(typeof(PathMover), "Start");
            if (pathMoverStart != null)
                harmony.Patch(pathMoverStart, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartPathMoverStartPostfix")));
            MethodInfo handlePushCarts = AccessTools.Method(typeof(MineCartController), "HandlePushCarts");
            if (handlePushCarts != null)
                harmony.Patch(handlePushCarts, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartHandlePushCartsPrefix")));
            MethodInfo preCollision = AccessTools.Method(typeof(MineCartController), "HandlePreRigidbodyCollision");
            if (preCollision != null)
                harmony.Patch(preCollision, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartPreCollisionPrefix")));
            MethodInfo evacuate = AccessTools.Method(typeof(MineCartController), "Evacuate",
                new Type[] { typeof(bool), typeof(bool) });
            if (evacuate != null)
                harmony.Patch(evacuate,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("MineCartEvacuatePrefix")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("MineCartEvacuatePostfix")));
            MethodInfo pitRespawn = AccessTools.Method(typeof(MineCartController), "HandlePlayerPitRespawn",
                new Type[] { typeof(PlayerController) });
            if (pitRespawn != null)
                harmony.Patch(pitRespawn, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MineCartPitRespawnPostfix")));
            LogBoth("Mine cart hooks applied" + (interact != null ? "" : " [Interact missing]")
                + (becomeOccupied != null ? "" : " [BecomeOccupied missing]")
                + (lateUpdate != null ? "" : " [LateUpdate missing]")
                + ": a cart carries 4 riders and the earliest rider drives.");
        }

        private static void FreezeCartIdentity(MineCartController cart, int key, SerializedPath path)
        {
            if (cart == null || key <= 0) return;
            int id = cart.GetInstanceID();
            if (!cartInstanceInitialKey.ContainsKey(id))
            {
                if (cartInstanceInitialKey.Count >= 256) cartInstanceInitialKey.Clear();
                cartInstanceInitialKey[id] = key;
            }
            if (path != null && !cartInstanceInitialPath.ContainsKey(id))
            {
                if (cartInstanceInitialPath.Count >= 256) cartInstanceInitialPath.Clear();
                cartInstanceInitialPath[id] = path;
            }
        }

        private static SerializedPath GetInitialCartPath(MineCartController cart)
        {
            if (cart == null) return null;
            SerializedPath cached;
            if (cartInstanceInitialPath.TryGetValue(cart.GetInstanceID(), out cached) && cached != null)
                return cached;
            PathMover mover = cart.GetComponent<PathMover>();
            if (mover != null && mover.Path != null)
            {
                if (cartInstanceInitialPath.Count >= 256) cartInstanceInitialPath.Clear();
                cartInstanceInitialPath[cart.GetInstanceID()] = mover.Path;
                return mover.Path;
            }
            return null;
        }

        private bool IsManagedSeatCart(MineCartController cart)
        {
            if (cart == null || cart.AlwaysMoving || cart.ForceActive || cart.carriedCargo != null) return false;
            if (cart.GetComponent<CartTurretController>() != null) return false;
            int key = MineCartKey(cart);
            if (key <= 0) return false;
            return cartSeatManagedList.Contains(key);
        }

        private void StaticWarpCartToStart(PathMover mover, MineCartController cart)
        {
            if (mover == null || cart == null || mover.Path == null || mover.Path.nodes == null
                || mover.PathStartNode < 0 || mover.PathStartNode >= mover.Path.nodes.Count) return;
            try
            {
                if (PathMoverCurrentIndexField != null) PathMoverCurrentIndexField.SetValue(mover, mover.PathStartNode);
                if (PathMoverCurrentDeltaField != null) PathMoverCurrentDeltaField.SetValue(mover, 1);
                if (PathMoverPrevMotionField != null) PathMoverPrevMotionField.SetValue(mover, Vector2.zero);
                Vector2 start = mover.GetPositionOfNode(mover.PathStartNode);
                if (IsFinite(start.x) && IsFinite(start.y))
                    cart.transform.position = new Vector3(start.x, start.y, cart.transform.position.z);
                if (cart.specRigidbody != null)
                {
                    cart.specRigidbody.Velocity = Vector2.zero;
                    cart.specRigidbody.Reinitialize();
                }
                if (PathMoverPathToNextNodeMethod != null) PathMoverPathToNextNodeMethod.Invoke(mover, null);
                mover.PathSpeed = 0f;
                mover.Paused = true;
                if (cart.specRigidbody != null) cart.specRigidbody.Velocity = Vector2.zero;
                // Register short temporary collision exception for any player overlapping the warp target.
                PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.PrimaryPlayer : null;
                if (local != null && local.specRigidbody != null && cart.specRigidbody != null
                    && ((Vector2)local.CenterPosition - (Vector2)cart.transform.position).sqrMagnitude <= 4.0f)
                {
                    local.specRigidbody.RegisterTemporaryCollisionException(cart.specRigidbody, 0.05f, null);
                    cart.specRigidbody.RegisterTemporaryCollisionException(local.specRigidbody, 0.05f, null);
                }
            }
            catch (Exception) { }
        }

        public static bool MineCartHandleCornerReachedPrefix(MineCartController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (__instance.occupation == MineCartController.CartOccupationState.EMPTY
                && !__instance.ForceActive && !__instance.AlwaysMoving && __instance.carriedCargo == null)
            {
                PathMover mover = __instance.GetComponent<PathMover>();
                if (mover != null && mover.Paused && plugin.IsManagedSeatCart(__instance))
                    return false;
            }
            return true;
        }

        public static void MineCartPathMoverStartPostfix(PathMover __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            if (!plugin.cartSeatPendingStaticStart.Remove(__instance.GetInstanceID())) return;
            MineCartController cart = __instance.GetComponent<MineCartController>();
            if (cart == null || cart.AlwaysMoving || cart.ForceActive || cart.carriedCargo != null) return;
            __instance.CancelInvoke("PathToNextNode");
            __instance.PathSpeed = 0f;
            __instance.Paused = true;
            if (cart.specRigidbody != null) cart.specRigidbody.Velocity = Vector2.zero;
        }

        public static bool MineCartHandlePushCartsPrefix(MineCartController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            // Only suppress HandlePushCarts for seat-managed carts; cargo/turret/factory carts stay native.
            if (plugin.IsManagedSeatCart(__instance)) return false;
            return true;
        }

        public static bool MineCartPreCollisionPrefix(MineCartController __instance,
            SpeculativeRigidbody myRigidbody, PixelCollider myPixelCollider,
            SpeculativeRigidbody otherRigidbody, PixelCollider otherPixelCollider)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || otherRigidbody == null) return true;
            PlayerController player = otherRigidbody.gameActor as PlayerController;
            if (player == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer != player) return true;
            bool rollOrNonRollFly = player.IsDodgeRolling || (player.IsFlying && !player.CanDodgeRollWhileFlying);
            if (!rollOrNonRollFly) return true;
            if (!IsMineCartKeyed(__instance)) return true;

            int key = MineCartKey(__instance);
            float now = Time.unscaledTime;
            bool occupiedByOther = __instance.occupation == MineCartController.CartOccupationState.ENEMY
                || __instance.occupation == MineCartController.CartOccupationState.CARGO
                || __instance.carriedCargo != null;
            List<int> riders;
            bool isFull = plugin.cartRiders.TryGetValue(key, out riders) && riders.Count >= MineCartCapacity;
            bool hasPendingBoard = plugin.mineCartState.pendingCartRequest != null && plugin.mineCartState.pendingCartRequestOp == MineCartOpBoard;
            bool withinTakeoffDebounce = (plugin.mineCartState.cartLastEvacuatedUntil - 0.25f) > 0f
                && now - (plugin.mineCartState.cartLastEvacuatedUntil - 0.25f) < 0.05f;
            if (occupiedByOther || isFull || hasPendingBoard || withinTakeoffDebounce)
            {
                PhysicsEngine.SkipCollision = true;
                return false;
            }
            SerializedPath thisPath = GetInitialCartPath(__instance);
            bool samePath = thisPath != null && plugin.mineCartState.cartLastEvacuatedPath != null
                && ReferenceEquals(thisPath, plugin.mineCartState.cartLastEvacuatedPath);
            if (samePath && (now < plugin.mineCartState.cartLastEvacuatedUntil
                || ((Vector2)player.CenterPosition - plugin.mineCartState.cartLastEvacuatedPos).sqrMagnitude < 3.24f))
            {
                PhysicsEngine.SkipCollision = true;
                return false;
            }
            // Cross-track jump or eligible board: do NOT call ForceStopDodgeRoll() before async confirmation;
            // initiate atomic board request and let player keep roll invulnerability until seated.
            if (player.currentMineCart != __instance && plugin.LocalCartKey() != key)
            {
                plugin.TryLocalCartBecomeOccupied(__instance, player);
                PhysicsEngine.SkipCollision = true;
                return false;
            }
            return true;
        }

        public static void MineCartEvacuatePrefix(MineCartController __instance, ref bool doRoll, bool isPitfalling,
            out PlayerController __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.currentMineCart != __instance) return;
            __state = player;
            // #1: Static disembark (doRoll == false) over pure abyss with no safe land within 2.0u:
            // avoid dropping into pit with FallingProhibited=false; keep safe roll direction.
            if (!doRoll && !isPitfalling && !player.IsInputOverridden && !player.IsFalling
                && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
            {
                IntVector2 centerCell = player.CenterPosition.ToIntVector2(VectorConversions.Floor);
                DungeonData data = GameManager.Instance.Dungeon.data;
                bool hasSafeLand = false;
                for (int dx = -2; dx <= 2 && !hasSafeLand; dx++)
                {
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        IntVector2 c = new IntVector2(centerCell.x + dx, centerCell.y + dy);
                        if (data.CheckInBoundsAndValid(c) && data[c] != null && data[c].type == CellType.FLOOR)
                        {
                            hasSafeLand = true;
                            break;
                        }
                    }
                }
                if (!hasSafeLand) doRoll = true;
            }
        }

        public static void MineCartEvacuatePostfix(MineCartController __instance, bool doRoll, PlayerController __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController player = __state;
            if (plugin == null || !plugin.sessionStarted || __instance == null || player == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer != player) return;
            float now = Time.unscaledTime;
            SerializedPath evacuatedPath = GetInitialCartPath(__instance);
            plugin.mineCartState.cartLastEvacuatedPath = evacuatedPath;
            plugin.mineCartState.cartLastEvacuatedPos = player.CenterPosition;
            plugin.mineCartState.cartLastEvacuatedUntil = now + 0.25f;
            if (player.specRigidbody == null) return;
            Vector2 pPos = player.CenterPosition;
            foreach (KeyValuePair<int, MineCartHandle> pair in plugin.mineCartHandles)
            {
                MineCartHandle handle = pair.Value;
                if (handle == null || handle.cart == null || handle.cart == __instance
                    || handle.cart.specRigidbody == null) continue;
                float distSq = ((Vector2)handle.cart.transform.position - pPos).sqrMagnitude;
                if (doRoll)
                {
                    SerializedPath otherPath = GetInitialCartPath(handle.cart);
                    bool sameTrack = evacuatedPath != null && otherPath != null
                        && ReferenceEquals(evacuatedPath, otherPath);
                    if (sameTrack && distSq <= 16.0f)
                    {
                        player.specRigidbody.RegisterTemporaryCollisionException(handle.cart.specRigidbody, 0.25f, null);
                        handle.cart.specRigidbody.RegisterTemporaryCollisionException(player.specRigidbody, 0.25f, null);
                    }
                    else if (!sameTrack && distSq <= 1.25f)
                    {
                        player.specRigidbody.RegisterTemporaryCollisionException(handle.cart.specRigidbody, 0.05f, null);
                        handle.cart.specRigidbody.RegisterTemporaryCollisionException(player.specRigidbody, 0.05f, null);
                    }
                }
                else if (distSq <= 6.25f)
                {
                    player.specRigidbody.RegisterTemporaryCollisionException(handle.cart.specRigidbody, 0.25f, null);
                    handle.cart.specRigidbody.RegisterTemporaryCollisionException(player.specRigidbody, 0.25f, null);
                }
            }
        }

        public static void MineCartPitRespawnPostfix(MineCartController __instance, PlayerController obj)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController player = obj;
            if (plugin == null || !plugin.sessionStarted || player == null || player.specRigidbody == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer != player) return;
            Vector2 pPos = player.CenterPosition;
            foreach (KeyValuePair<int, MineCartHandle> pair in plugin.mineCartHandles)
            {
                MineCartHandle handle = pair.Value;
                if (handle == null || handle.cart == null || handle.cart.specRigidbody == null) continue;
                if (((Vector2)handle.cart.transform.position - pPos).sqrMagnitude <= 2.25f)
                {
                    player.specRigidbody.RegisterTemporaryCollisionException(handle.cart.specRigidbody, 0.14f, null);
                    handle.cart.specRigidbody.RegisterTemporaryCollisionException(player.specRigidbody, 0.14f, null);
                }
            }
        }

        public static bool MineCartBecomeOccupiedPrefix(MineCartController __instance, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || player == null) return true;
            if (plugin.mineCartState.mineCartAuthorizingNativeBoard) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer != player) return true;
            return plugin.TryLocalCartBecomeOccupied(__instance, player);
        }

        private bool TryLocalCartBecomeOccupied(MineCartController cart, PlayerController player)
        {
            if (IsClient && mySlot <= 0) return true;
            if (cart.occupation == MineCartController.CartOccupationState.ENEMY
                || cart.occupation == MineCartController.CartOccupationState.CARGO) return true;
            if (!IsMineCartKeyed(cart)) return true;
            int key = MineCartKey(cart);
            if (key <= 0) return true;
            RegisterKeyedCart(cart, key);
            if (player.currentMineCart == cart) return true;
            int currentKey = LocalCartKey();
            if (currentKey == key) return false;
            if (currentKey != 0 && player.currentMineCart == null && mineCartState.cartLocalRole == MineCartRoleDriver && mineCartState.cartLocalDriverNative)
            {
                mineCartState.cartLocalDriverNative = false;
                mineCartState.cartDriverNativeLeaves++;
                SendOrApplyCartLeave(currentKey, mineCartState.cartLocalRoleCart);
            }
            SendOrApplyCartBoard(cart, key, player);
            return false;
        }

        // 原生交互入口。这里决定这次按交互是"上车/下车请求"还是"交回原生"：
        //   * 本端已经是这辆车的原生驾驶者 ⇒ 交回原生（转向、按交互下车本来就走原生，别拦）；
        //   * 本端是这辆车的乘员（被钉住的） ⇒ 当作下车，拦掉原生；
        //   * 其余情况 ⇒ 当作上车请求，拦掉原生。
        // 拦掉原生是**必须**的：不拦的话游戏会在同一帧直接把本端玩家装进原生 rider 槽，
        // 非驾驶者就白白拿到了原生转向，容量也不再是 host 说了算。
        public static bool MineCartInteractPrefix(MineCartController __instance, PlayerController interactor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || interactor == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer != interactor) return true;  // 复制体（幽灵）不归这里管
            return plugin.TryLocalCartInteract(__instance, interactor);
        }

        public static bool MineCartRiderInputPrefix(MineCartController __instance, GameActor targetRider,
            float targetElapsed, PathMover ___m_pathMover)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.personalPauseActive || targetRider == null || targetRider != plugin.personalPausePlayer)
                return true;
            plugin.personalPausePlayer.ZeroVelocityThisFrame = true;
            if (targetElapsed > BraveTime.DeltaTime && (__instance.CurrentInhabitant == targetRider || __instance.CurrentInhabitant == null)
                && ___m_pathMover.AbsPathSpeed / __instance.MaxSpeedPlayer < 0.3f)
                ___m_pathMover.PathSpeed = Mathf.MoveTowards(___m_pathMover.PathSpeed, 0f, 4f * BraveTime.DeltaTime);
            return false;
        }

        private bool TryLocalCartInteract(MineCartController cart, PlayerController player)
        {
            if (IsClient && mySlot <= 0) return true;
            if (cart.occupation == MineCartController.CartOccupationState.ENEMY
                || cart.occupation == MineCartController.CartOccupationState.CARGO) return true;
            // 只接管**有路径身份**的车：没有路径的车，键只能按当前位置算，车一动键就变，
            // 注册表/乘员表/驾驶位会跟着漂，所以那种车不参与契约，交回原生。
            if (!IsMineCartKeyed(cart)) return true;
            int key = MineCartKey(cart);
            if (key <= 0) return true;
            RegisterKeyedCart(cart, key);
            if (player.currentMineCart == cart) return true;  // 本端已是原生驾驶者：转向/下车走原生
            if (LocalCartKey() == key)
            {
                // 乘员再按交互 = 下车（钉住的乘员没有原生下车路径）
                SendOrApplyCartLeave(key, cart);
                return false;
            }
            SendOrApplyCartBoard(cart, key, player);
            return false;
        }

        // 车辆身份：房间基准格 + 路径起点格（见文件头注释）。
        private static int MineCartKey(MineCartController cart)
        {
            if (cart == null || cart.transform == null) return 0;
            int instanceId = cart.GetInstanceID();
            int frozenKey;
            if (cartInstanceInitialKey.TryGetValue(instanceId, out frozenKey) && frozenKey > 0)
                return frozenKey;
            RoomHandler room = cart.transform.position.GetAbsoluteRoom();
            IntVector2 origin = room != null ? room.area.basePosition : IntVector2.Zero;
            IntVector2 cell = IntVector2.Zero;
            bool identified = false;
            PathMover mover = cart.GetComponent<PathMover>();
            if (mover != null && mover.Path != null && mover.Path.nodes != null
                && mover.PathStartNode >= 0 && mover.PathStartNode < mover.Path.nodes.Count)
            {
                cell = mover.Path.nodes[mover.PathStartNode].position;
                identified = true;
            }
            if (!identified)
            {
                cell = new IntVector2(Mathf.RoundToInt(cart.transform.position.x * 2f),
                    Mathf.RoundToInt(cart.transform.position.y * 2f));
            }
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ MineCartKeyKind) * 16777619u;
                hash = (hash ^ (uint)origin.x) * 16777619u;
                hash = (hash ^ (uint)origin.y) * 16777619u;
                hash = (hash ^ (uint)cell.x) * 16777619u;
                hash = (hash ^ (uint)cell.y) * 16777619u;
                int computed = (int)(hash & 0x7fffffff);
                if (identified && computed > 0)
                    FreezeCartIdentity(cart, computed, mover != null ? mover.Path : null);
                return computed;
            }
        }

        private static bool IsMineCartKeyed(MineCartController cart)
        {
            if (cart == null) return false;
            PathMover mover = cart.GetComponent<PathMover>();
            return mover != null && mover.Path != null && mover.Path.nodes != null
                && mover.PathStartNode >= 0 && mover.PathStartNode < mover.Path.nodes.Count;
        }

        private void RegisterKeyedCart(MineCartController cart, int key)
        {
            MineCartHandle known;
            if (mineCartHandles.TryGetValue(key, out known) && known.verified && known.cart != null) return;
            if (mineCartHandles.Count >= MineCartKeyLimit) mineCartHandles.Clear();
            mineCartHandles[key] = new MineCartHandle { key = key, cart = cart, mover = cart.GetComponent<PathMover>(),
                seat = cart.attachTransform, verified = true };
            mineCartMissAt.Remove(key);
        }

        // 按 key 找本端这辆车：先查索引；索引里没有（或只有上一轮的"位置兜底绑定"）才重建。
        private MineCartHandle FindMineCartHandle(int key, Vector2 position)
        {
            if (key <= 0) return null;
            MineCartHandle handle;
            if (mineCartHandles.TryGetValue(key, out handle) && handle.cart != null)
            {
                if (handle.verified) return handle;
                float retried;
                if (mineCartMissAt.TryGetValue(key, out retried)
                    && Time.unscaledTime - retried < MineCartIndexSeconds) return handle;
            }
            else
            {
                mineCartHandles.Remove(key);
                float missed;
                if (mineCartMissAt.TryGetValue(key, out missed)
                    && Time.unscaledTime - missed < MineCartIndexSeconds) return null;
            }
            if (!EnvironmentScanAllowed()) return null;
            // 先把上一轮的兜底绑定清掉，免得它把真正按身份匹配到的那一辆挡在门外。
            mineCartState.mineCartUnverifiedScratch.Clear();
            foreach (KeyValuePair<int, MineCartHandle> pair in mineCartHandles)
                if (!pair.Value.verified) mineCartState.mineCartUnverifiedScratch.Add(pair.Key);
            for (int i = 0; i < mineCartState.mineCartUnverifiedScratch.Count; i++) mineCartHandles.Remove(mineCartState.mineCartUnverifiedScratch[i]);
            if (mineCartHandles.Count >= MineCartKeyLimit) mineCartHandles.Clear();
            if (mineCartMissAt.Count >= MineCartKeyLimit) mineCartMissAt.Clear();
            bool finitePosition = IsFinite(position.x) && IsFinite(position.y);
            float best = 1f;
            MineCartController nearest = null;
            foreach (MineCartController cart in HiddenFloorCandidates<MineCartController>())
            {
                if (cart == null || !cart.gameObject.activeInHierarchy) continue;
                if (IsMineCartKeyed(cart))
                {
                    int cartKey = MineCartKey(cart);
                    if (cartKey > 0) RegisterKeyedCart(cart, cartKey);
                    // #1: Never misbind a cart that already holds a different valid MineCartKey via 1u fallback.
                    continue;
                }
                if (finitePosition)
                {
                    float distance = ((Vector2)cart.transform.position - position).sqrMagnitude;
                    if (distance <= best) { best = distance; nearest = cart; }
                }
            }
            if (mineCartHandles.TryGetValue(key, out handle) && handle.cart != null)
            {
                mineCartMissAt.Remove(key);
                return handle;
            }
            // 键哈希认不出来（本端这辆车的 path 缺失/被换过）时按上报位置兜底，规则与
            // `FindEnvironmentObject` 的"id 优先、位置兜底"一致。
            mineCartMissAt[key] = Time.unscaledTime;
            if (!finitePosition) return null;
            if (nearest == null)
            {
                mineCartState.cartUnresolved++;
                MineCartLog("unresolved", "Mine cart: no cart matches key=" + key);
                return null;
            }
            MineCartHandle fallback = new MineCartHandle();
            fallback.key = key;
            fallback.cart = nearest;
            fallback.mover = nearest.GetComponent<PathMover>();
            fallback.seat = nearest.attachTransform;
            mineCartHandles[key] = fallback;
            mineCartState.cartUnresolved++;
            return fallback;
        }

        private bool CanMineCartLog(string channel)
        {
            float last;
            if (mineCartState.mineCartLogLast.TryGetValue(channel, out last) && Time.unscaledTime - last < 1f)
            {
                mineCartState.mineCartLogSuppressed++;
                return false;
            }
            return true;
        }

        private void MineCartLog(string channel, string message)
        {
            if (!CanMineCartLog(channel)) return;
            mineCartState.mineCartLogLast[channel] = Time.unscaledTime;
            LogBoth(message + (mineCartState.mineCartLogSuppressed > 0 ? " (+" + mineCartState.mineCartLogSuppressed + " suppressed)" : ""));
            mineCartState.mineCartLogSuppressed = 0;
        }

        private int LocalCartKey()
        {
            int slot = LocalCartSlot;
            foreach (KeyValuePair<int, List<int>> pair in cartRiders)
                if (pair.Value.Contains(slot)) return pair.Key;
            return 0;
        }

        private bool IsRiderAnywhere(int slot)
        {
            foreach (KeyValuePair<int, List<int>> pair in cartRiders)
                if (pair.Value.Contains(slot)) return true;
            return false;
        }

        private void EnsureCartKeyCapacity()
        {
            while (cartRiders.Count >= MineCartKeyLimit && mineCartState.cartKeyOrder.Count > 0)
                ForgetCart(mineCartState.cartKeyOrder[0]);
        }

        private void ForgetCart(int key)
        {
            cartRiders.Remove(key);
            cartDrivers.Remove(key);
            mineCartState.cartAuthoritativePose.Remove(key);
            cartPoseStep.Remove(key);
            mineCartState.cartPoseSampleAt.Remove(key);
            mineCartState.cartWheelClip.Remove(key);
            mineCartState.cartWheelFraction.Remove(key);
            cartRestateFrame.Remove(key);
            cartRestateCount.Remove(key);
            mineCartState.cartAppearanceLogAt.Remove(key);
            mineCartState.cartStateSentAt.Remove(key);
            mineCartState.cartStateAt.Remove(key);
            mineCartState.cartPoseSentAt.Remove(key);
            mineCartState.cartKeyOrder.Remove(key);
        }

        private void AddCartRider(int key, int slot)
        {
            List<int> riders;
            if (!cartRiders.TryGetValue(key, out riders))
            {
                EnsureCartKeyCapacity();
                riders = new List<int>();
                cartRiders[key] = riders;
                mineCartState.cartKeyOrder.Add(key);
            }
            if (!riders.Contains(slot)) riders.Add(slot);
            int driver;
            if (!cartDrivers.TryGetValue(key, out driver) || driver == MineCartNoDriver)
                cartDrivers[key] = slot;   // 最早上车者 = 驾驶者
        }

        private void RemoveCartRider(int key, int slot)
        {
            List<int> riders;
            if (!cartRiders.TryGetValue(key, out riders) || !riders.Remove(slot)) return;
            if (riders.Count == 0) return;   // 空表的清理交给调用者（它还要决定发不发"清空"状态）
            int driver;
            if (cartDrivers.TryGetValue(key, out driver) && driver == slot)
                cartDrivers[key] = riders[0];  // 驾驶者下车 ⇒ 交给车上最早者（顺序表就是上车顺序）
        }

        // ------------------------------------------------------------------
        // 客户端：请求
        // ------------------------------------------------------------------
        // Overlapping fields expose the native byte order used by BitConverter.
        [StructLayout(LayoutKind.Explicit)]
        private struct MineCartWord
        {
            [FieldOffset(0)] public uint Bits;
            [FieldOffset(0)] public float Position;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        private byte[] BuildMineCartRequest(byte op, int key, Vector2 cartPosition, Vector2 playerPosition)
        {
            byte[] packet = new byte[MineCartPacketSize];
            new MineCartWord { Bits = unchecked((uint)Magic) }.Write(packet, 0);
            packet[4] = MsgMineCartRequest;
            packet[5] = mySlot;
            packet[6] = op;
            packet[7] = ProtocolRevision;
            new MineCartWord { Bits = unchecked((uint)key) }.Write(packet, MineCartKeyOffset);
            new MineCartWord { Position = cartPosition.x }.Write(packet, MineCartCartPosOffset);
            new MineCartWord { Position = cartPosition.y }.Write(packet, MineCartCartPosOffset + 4);
            new MineCartWord { Position = playerPosition.x }.Write(packet, MineCartPlayerPosOffset);
            new MineCartWord { Position = playerPosition.y }.Write(packet, MineCartPlayerPosOffset + 4);
            return packet;
        }

        private void SendCartRequest(byte op, int key, Vector2 cartPosition, Vector2 playerPosition)
        {
            if (!IsClient || !HasManualPeer || key <= 0) return;
            byte[] packet = BuildMineCartRequest(op, key, cartPosition, playerPosition);
            SendWorldPacket(packet, manualPeer);
            if (op == MineCartOpPose) { mineCartState.cartPoseReports++; return; }
            // 上/下车是**事务**：权威表还没给出结论就一直重发（与 `ClientEnvironmentRequest` 同一套节奏）。
            mineCartState.pendingCartRequest = packet;
            mineCartState.pendingCartRequestKey = key;
            mineCartState.pendingCartRequestOp = op;
            mineCartState.pendingCartRequestFirstSentAt = Time.unscaledTime;
            mineCartState.pendingCartRequestNextRetryAt = mineCartState.pendingCartRequestFirstSentAt + MineCartRequestRetryInterval;
        }

        private bool CartRequestAnswered()
        {
            List<int> riders;
            bool riding = cartRiders.TryGetValue(mineCartState.pendingCartRequestKey, out riders)
                && riders.Contains(LocalCartSlot);
            if (mineCartState.pendingCartRequestOp == MineCartOpBoard)
            {
                int driver;
                bool decided = cartDrivers.TryGetValue(mineCartState.pendingCartRequestKey, out driver)
                    && driver != MineCartNoDriver;
                return riding && decided;
            }
            return !riding;
        }

        private void TickMineCartRequestRetry()
        {
            if (mineCartState.pendingCartRequest == null) return;
            if (CartRequestAnswered()) { mineCartState.pendingCartRequest = null; return; }
            float now = Time.unscaledTime;
            if (now - mineCartState.pendingCartRequestFirstSentAt >= MineCartRequestTotalTimeout)
            {
                mineCartState.pendingCartRequest = null;
                mineCartState.cartRequestExpired++;
                LogBoth("Mine cart: " + (mineCartState.pendingCartRequestOp == MineCartOpBoard ? "board" : "leave")
                    + " request gave up after " + MineCartRequestTotalTimeout + "s key=" + mineCartState.pendingCartRequestKey);
                return;
            }
            if (now < mineCartState.pendingCartRequestNextRetryAt) return;
            mineCartState.pendingCartRequestNextRetryAt = now + MineCartRequestRetryInterval;
            mineCartState.cartRequestRetries++;
            SendWorldPacket(mineCartState.pendingCartRequest, manualPeer);
        }

        private void SendOrApplyCartBoard(MineCartController cart, int key, PlayerController player)
        {
            // #1: Active board clears evacuate protection and leave suppression windows immediately.
            mineCartState.cartLastEvacuatedUntil = 0f;
            mineCartState.cartPendingLeaveKey = 0;
            mineCartState.cartPendingLeaveUntil = 0f;
            Vector2 cartPosition = cart.transform.position;
            Vector2 playerPosition = player.CenterPosition;
            mineCartState.cartBoardRequests++;
            if (IsClient)
            {
                SendCartRequest(MineCartOpBoard, key, cartPosition, playerPosition);
                LogBoth("Mine cart: board request sent key=" + key);
                return;
            }
            ApplyCartBoard(LocalCartSlot, key, cartPosition, playerPosition);
        }

        private void SendOrApplyCartLeave(int key, MineCartController cart)
        {
            if (key <= 0) return;
            mineCartState.cartLeaveRequests++;
            if (IsClient)
            {
                uint lastSeq;
                mineCartState.cartLastStateSeq.TryGetValue(key, out lastSeq);
                mineCartState.cartPendingLeaveKey = key;
                mineCartState.cartPendingLeaveUntil = Time.unscaledTime + 1.5f;
                mineCartState.cartPendingLeaveMinSeq = lastSeq;
                Vector2 cartPosition = cart != null ? (Vector2)cart.transform.position : Vector2.zero;
                SendCartRequest(MineCartOpLeave, key, cartPosition, Vector2.zero);
                return;
            }
            ApplyCartLeave(LocalCartSlot, key);
        }

        // 驾驶者这一端上报本端这辆车的位姿（非驾驶端据此把各自那辆车挪到同一处）。
        private void ReportCartPose(int key, MineCartController cart)
        {
            if (!IsClient) return;
            float now = Time.unscaledTime;
            float sent;
            if (mineCartState.cartPoseSentAt.TryGetValue(key, out sent) && now - sent < MineCartStateInterval) return;
            mineCartState.cartPoseSentAt[key] = now;
            SendCartRequest(MineCartOpPose, key, cart.transform.position, Vector2.zero);
        }

        // ------------------------------------------------------------------
        // host：校验与广播
        // ------------------------------------------------------------------
        private void HandleMineCartRequest(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null) return;
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot > MaxPeers) return;
            if (packet.Length != MineCartPacketSize || packet[7] != ProtocolRevision) return;
            byte op = packet[6];
            int key = BitConverter.ToInt32(packet, MineCartKeyOffset);
            if (key <= 0) return;
            Vector2 cartPosition = new Vector2(BitConverter.ToSingle(packet, MineCartCartPosOffset),
                BitConverter.ToSingle(packet, MineCartCartPosOffset + 4));
            Vector2 playerPosition = new Vector2(BitConverter.ToSingle(packet, MineCartPlayerPosOffset),
                BitConverter.ToSingle(packet, MineCartPlayerPosOffset + 4));
            if (op == MineCartOpBoard)
            {
                mineCartState.cartBoardRequests++;
                ApplyCartBoard(slot, key, cartPosition, playerPosition);
                return;
            }
            if (op == MineCartOpLeave)
            {
                mineCartState.cartLeaveRequests++;
                ApplyCartLeave(slot, key);
                return;
            }
            if (op == MineCartOpPose)
            {
                int driver;
                if (!cartDrivers.TryGetValue(key, out driver) || driver != slot) { mineCartState.cartPoseRejects++; return; }
                if (!IsFinite(cartPosition.x) || !IsFinite(cartPosition.y)) { mineCartState.cartPoseRejects++; return; }
                SetCartAuthoritativePose(key, cartPosition, true);
                mineCartState.cartPoseReports++;
            }
        }

        // host 侧上车校验：容量、重复、是否已在别的车上、车是否被敌人/货物占着、请求者是否真的在交互半径内。
        private void ApplyCartBoard(int slot, int key, Vector2 cartPosition, Vector2 playerPosition)
        {
            if (key <= 0 || slot < 0 || slot > MaxPeers
                || !IsFinite(cartPosition.x) || !IsFinite(cartPosition.y)) { mineCartState.cartBoardRejects++; return; }
            List<int> riders;
            if (cartRiders.TryGetValue(key, out riders) && riders.Count >= MineCartCapacity)
            {
                mineCartState.cartBoardRejects++;
                MineCartLog("full", "Mine cart: board refused, cart is full key=" + key);
                return;
            }
            int existingCartKey = FindCartKeyForSlot(slot);
            if (existingCartKey == key) return;
            MineCartHandle handle = FindMineCartHandle(key, cartPosition);
            if (handle == null) { mineCartState.cartBoardRejects++; return; }
            MineCartController cart = handle.cart;
            if (cart.occupation == MineCartController.CartOccupationState.ENEMY
                || cart.occupation == MineCartController.CartOccupationState.CARGO)
            {
                mineCartState.cartBoardRejects++;
                MineCartLog("occupied", "Mine cart: board refused, the cart is occupied by an enemy/cargo key=" + key);
                return;
            }
            // 请求者自己的位置优先用 host 权威的那一份（远端 = 姿态流，slot 0 = 本端玩家），
            // 拿不到才退回请求里带的位置。
            Vector2 requester;
            if (!TryRiderPosition(slot, out requester)) requester = playerPosition;
            if (!IsFinite(requester.x) || !IsFinite(requester.y)) { mineCartState.cartBoardRejects++; return; }
            Vector2 cartCentre = cart.specRigidbody != null ? cart.specRigidbody.UnitCenter : (Vector2)cart.transform.position;
            if ((requester - cartCentre).sqrMagnitude > MineCartInteractRange * MineCartInteractRange)
            {
                mineCartState.cartBoardRejects++;
                MineCartLog("range", "Mine cart: board refused, requester out of interact range key=" + key
                    + " slot=" + slot);
                return;
            }
            // #1: Atomic cart swap when player jumps/boards from oldKey to newKey.
            if (existingCartKey > 0 && existingCartKey != key)
                ApplyCartLeave(slot, existingCartKey);
            mineCartState.cartEmptyAuthoritativeState.Remove(key);
            AddCartRider(key, slot);
            SetCartAuthoritativePose(key, cart.transform.position, false);
            mineCartState.cartBoardsApplied++;
            LogBoth("Mine cart: slot " + slot + " boarded key=" + key + " riders=" + cartRiders[key].Count
                + " driver=" + cartDrivers[key]);
            PublishCartChange(key);
        }

        private void ApplyCartLeave(int slot, int key)
        {
            List<int> riders;
            if (!cartRiders.TryGetValue(key, out riders) || !riders.Remove(slot)) return;
            if (riders.Count == 0)
            {
                // 空表：先记录权威停泊坐标并广播一条"清空"再忘记这个 key。
                Vector2 parkedPose;
                if (mineCartState.cartAuthoritativePose.TryGetValue(key, out parkedPose) && IsFinite(parkedPose.x) && IsFinite(parkedPose.y))
                    RecordAndBroadcastHostEmptyCartState(key, MineCartEmptyModeParked, parkedPose);
                else
                    SendCartEmptyState(key, MineCartEmptyModeLegacy, Vector2.zero, NextHostCartStateSeq());
                ForgetCart(key);
                return;
            }
            int driver;
            if (cartDrivers.TryGetValue(key, out driver) && driver == slot)
            {
                cartDrivers[key] = riders[0];
                mineCartState.cartDriverTransfers++;
                LogBoth("Mine cart: driver left key=" + key + ", the earliest rider still aboard drives (slot "
                    + riders[0] + ")");
            }
            PublishCartChange(key);
        }

        private void PublishCartChange(int key)
        {
            if (IsClient) return;
            List<int> riders;
            if (!cartRiders.TryGetValue(key, out riders) || riders.Count == 0)
                SendCartEmptyState(key, MineCartEmptyModeLegacy, Vector2.zero, NextHostCartStateSeq());
            else SendCartState(key, true);
        }

        private uint NextHostCartStateSeq()
        {
            mineCartState.hostCartStateSeq++;
            if (mineCartState.hostCartStateSeq == 0u) mineCartState.hostCartStateSeq = 1u;
            return mineCartState.hostCartStateSeq;
        }

        private int FindCartKeyForSlot(int slot)
        {
            foreach (KeyValuePair<int, List<int>> pair in cartRiders)
                if (pair.Value != null && pair.Value.Contains(slot)) return pair.Key;
            return 0;
        }

        private void RecordAndBroadcastHostEmptyCartState(int key, byte emptyMode, Vector2 pose)
        {
            if (IsClient || !sessionStarted || key <= 0) return;
            uint seq = NextHostCartStateSeq();
            EmptyCartAuthState state = new EmptyCartAuthState();
            state.emptyMode = emptyMode;
            state.pose = pose;
            state.seq = seq;
            state.remainingBursts = 2; // immediate + 0.15s + 0.35s
            state.nextBurstAt = Time.unscaledTime + 0.15f;
            if (mineCartState.cartEmptyAuthoritativeState.Count >= MineCartKeyLimit && !mineCartState.cartEmptyAuthoritativeState.ContainsKey(key))
                mineCartState.cartEmptyAuthoritativeState.Clear();
            mineCartState.cartEmptyAuthoritativeState[key] = state;
            SendCartEmptyState(key, emptyMode, pose, seq);
        }

        private void TickHostEmptyCartBursts()
        {
            if (IsClient || !sessionStarted || mineCartState.cartEmptyAuthoritativeState.Count == 0) return;
            float now = Time.unscaledTime;
            mineCartState.cartKeyScratch.Clear();
            foreach (KeyValuePair<int, EmptyCartAuthState> pair in mineCartState.cartEmptyAuthoritativeState)
                if (pair.Value.remainingBursts > 0 && now >= pair.Value.nextBurstAt)
                    mineCartState.cartKeyScratch.Add(pair.Key);
            for (int i = 0; i < mineCartState.cartKeyScratch.Count; i++)
            {
                int key = mineCartState.cartKeyScratch[i];
                if (cartRiders.ContainsKey(key)) { mineCartState.cartEmptyAuthoritativeState.Remove(key); continue; }
                EmptyCartAuthState st;
                if (!mineCartState.cartEmptyAuthoritativeState.TryGetValue(key, out st) || st.remainingBursts <= 0) continue;
                SendCartEmptyState(key, st.emptyMode, st.pose, st.seq);
                st.remainingBursts--;
                st.nextBurstAt = now + 0.20f;
                mineCartState.cartEmptyAuthoritativeState[key] = st;
            }
        }

        private void CleanupSlotFromAllMineCarts(int slot)
        {
            if (IsClient || slot <= 0 || cartRiders.Count == 0) return;
            mineCartState.cartKeyScratch.Clear();
            foreach (KeyValuePair<int, List<int>> pair in cartRiders)
                if (pair.Value != null && pair.Value.Contains(slot)) mineCartState.cartKeyScratch.Add(pair.Key);
            for (int i = 0; i < mineCartState.cartKeyScratch.Count; i++)
                ApplyCartLeave(slot, mineCartState.cartKeyScratch[i]);
        }

        private void ReplayMineCartBaselineTo(PeerHandle target)
        {
            if (IsClient || !sessionStarted) return;
            foreach (KeyValuePair<int, List<int>> pair in cartRiders)
            {
                List<int> riders = pair.Value;
                if (riders == null || riders.Count == 0) continue;
                Vector2 pose;
                if (!mineCartState.cartAuthoritativePose.TryGetValue(pair.Key, out pose)) continue;
                int driver;
                if (!cartDrivers.TryGetValue(pair.Key, out driver)) driver = MineCartNoDriver;
                byte[] packet = BuildCartStatePacket(pair.Key, riders, driver, pose, NextHostCartStateSeq());
                SendWorldPacket(packet, target);
            }
            foreach (KeyValuePair<int, EmptyCartAuthState> pair in mineCartState.cartEmptyAuthoritativeState)
            {
                if (cartRiders.ContainsKey(pair.Key)) continue;
                byte[] packet = BuildCartEmptyStatePacket(pair.Key, pair.Value.emptyMode, pair.Value.pose, pair.Value.seq);
                SendWorldPacket(packet, target);
            }
        }

        private void SendCartState(int key, bool force)
        {
            if (IsClient || !sessionStarted) return;
            List<int> riders;
            if (!cartRiders.TryGetValue(key, out riders) || riders.Count == 0) return;
            // 没有位姿就不发这一拍（权威端会在同一个 tick 里用本端那辆车的位置把位姿补上），
            // 否则客户端会把车镜像到 (0,0)。
            Vector2 pose;
            if (!mineCartState.cartAuthoritativePose.TryGetValue(key, out pose)) return;
            float now = Time.unscaledTime;
            float sent;
            if (!force && mineCartState.cartStateSentAt.TryGetValue(key, out sent) && now - sent < MineCartStateInterval) return;
            mineCartState.cartStateSentAt[key] = now;
            int driver;
            if (!cartDrivers.TryGetValue(key, out driver)) driver = MineCartNoDriver;
            byte[] packet = BuildCartStatePacket(key, riders, driver, pose, NextHostCartStateSeq());
            BroadcastWorldPacket(packet);
            mineCartState.cartStatesSent++;
        }

        private byte[] BuildCartStatePacket(int key, List<int> riders, int driver, Vector2 pose, uint stateSeq)
        {
            byte[] packet = new byte[MineCartPacketSize];
            new MineCartWord { Bits = unchecked((uint)Magic) }.Write(packet, 0);
            packet[4] = MsgMineCartState;
            packet[5] = mySlot;
            packet[6] = MineCartKindState;
            packet[7] = ProtocolRevision;
            new MineCartWord { Bits = unchecked((uint)key) }.Write(packet, MineCartKeyOffset);
            new MineCartWord { Position = pose.x }.Write(packet, MineCartCartPosOffset);
            new MineCartWord { Position = pose.y }.Write(packet, MineCartCartPosOffset + 4);
            packet[MineCartRiderCountOffset] = (byte)riders.Count;
            packet[MineCartDriverOffset] = (byte)driver;
            for (int i = 0; i < riders.Count && i < MineCartCapacity; i++)
                packet[MineCartRiderSlotOffset + i] = (byte)riders[i];
            packet[MineCartEmptyModeOffset] = MineCartEmptyModeLegacy;
            packet[MineCartFlagsOffset] = 0;
            new MineCartWord { Bits = stateSeq }.Write(packet, MineCartStateSeqOffset);
            return packet;
        }

        private byte[] BuildCartEmptyStatePacket(int key, byte emptyMode, Vector2 pose, uint stateSeq)
        {
            byte[] packet = new byte[MineCartPacketSize];
            new MineCartWord { Bits = unchecked((uint)Magic) }.Write(packet, 0);
            packet[4] = MsgMineCartState;
            packet[5] = mySlot;
            packet[6] = MineCartKindState;
            packet[7] = ProtocolRevision;
            new MineCartWord { Bits = unchecked((uint)key) }.Write(packet, MineCartKeyOffset);
            if (emptyMode == MineCartEmptyModeParked || emptyMode == MineCartEmptyModeWarped)
            {
                new MineCartWord { Position = pose.x }.Write(packet, MineCartCartPosOffset);
                new MineCartWord { Position = pose.y }.Write(packet, MineCartCartPosOffset + 4);
            }
            packet[MineCartRiderCountOffset] = 0;
            packet[MineCartDriverOffset] = MineCartNoDriver;
            packet[MineCartEmptyModeOffset] = emptyMode;
            packet[MineCartFlagsOffset] = 0;
            new MineCartWord { Bits = stateSeq }.Write(packet, MineCartStateSeqOffset);
            return packet;
        }

        private void SendCartEmptyState(int key, byte emptyMode, Vector2 pose, uint stateSeq)
        {
            if (IsClient || !sessionStarted) return;
            byte[] packet = BuildCartEmptyStatePacket(key, emptyMode, pose, stateSeq);
            BroadcastWorldPacket(packet);
            mineCartState.cartStatesSent++;
        }

        // 权威校验：倒下的、丢了的、离开车所在房间的、被击退/掉坑后离车太远的乘员一律出表。
        // 出表之后驾驶权按"车上最早者"顺延，与主动下车是同一条规则。
        // 日志必须写明**是哪一条判据**触发的、以及它当时量到的那个数：`slot` 的位置来自
        // `TryRiderPosition`（本端 = `PrimaryPlayer.CenterPosition`，远端 = 姿态流里那一份）。
        // 以前这里写死 "(left the cart)"，把"离房"和"没有位置样本"也一并说成"离车"，
        // 于是日志与实际读数对不上（实测里那条 eviction 用它自己那两条判据都解释不通）。
        private void ValidateCartRiders(int key, MineCartController cart)
        {
            List<int> riders;
            if (!cartRiders.TryGetValue(key, out riders) || riders.Count == 0) return;
            RoomHandler cartRoom = cart != null ? cart.transform.position.GetAbsoluteRoom() : null;
            Vector2 cartCentre = cart != null
                ? (cart.specRigidbody != null ? cart.specRigidbody.UnitCenter : (Vector2)cart.transform.position)
                : Vector2.zero;
            for (int i = riders.Count - 1; i >= 0; i--)
            {
                int slot = riders[i];
                string reason = null;
                if (IsCoopDown(slot)) reason = "down";
                else
                {
                    Vector2 position;
                    if (!TryRiderPosition(slot, out position))
                        reason = "no authoritative position for this slot (peer position missing or silent > "
                            + MineCartStateTimeout + "s)";
                    else if (cart != null)
                    {
                        RoomHandler riderRoom = position.GetAbsoluteRoom();
                        float distance = (position - cartCentre).magnitude;
                        if (cartRoom != null && riderRoom != null && riderRoom != cartRoom)
                            reason = "rider room " + riderRoom.area.basePosition.x + ","
                                + riderRoom.area.basePosition.y + " != cart room " + cartRoom.area.basePosition.x
                                + "," + cartRoom.area.basePosition.y;
                        else if (distance > MineCartLeaveRange)
                            reason = "distance " + distance.ToString("0.###",
                                System.Globalization.CultureInfo.InvariantCulture)
                                + " > " + MineCartLeaveRange + " (measured from " + position.x.ToString("0.###",
                                System.Globalization.CultureInfo.InvariantCulture) + ","
                                + position.y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                + " to the cart centre)";
                    }
                }
                if (reason == null) continue;
                RemoveCartRider(key, slot);
                mineCartState.cartEvictions++;
                LogBoth("Mine cart: rider evicted key=" + key + " slot=" + slot + " (" + reason + ")");
                int driver;
                if (cartDrivers.TryGetValue(key, out driver) && driver == slot && riders.Count > 0)
                {
                    cartDrivers[key] = riders[0];
                    mineCartState.cartDriverTransfers++;
                    LogBoth("Mine cart: driver evicted key=" + key + ", the earliest rider still aboard drives (slot "
                        + riders[0] + ")");
                }
            }
            // 全被清空：广播"清空"再忘记这个 key，否则客户端镜像里还留着这辆车，
            // 那边的乘员会一直钉在一辆已经没人的车上（最多钉到镜像过期）。
            if (riders.Count == 0)
            {
                SendCartEmptyState(key, MineCartEmptyModeLegacy, Vector2.zero, NextHostCartStateSeq());
                ForgetCart(key);
            }
        }

        private bool TryRiderPosition(int slot, out Vector2 position)
        {
            position = Vector2.zero;
            if (slot == LocalCartSlot)
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                if (player == null || player.IsGhost || player.specRigidbody == null) return false;
                position = player.CenterPosition;
                return IsFinite(position.x) && IsFinite(position.y);
            }
            Peer peer;
            if (!remotePlayers.TryGetValue(slot, out peer) || !peer.hasPos) return false;
            if (Time.unscaledTime - peer.lastPacketTime > 3f) return false;
            position = peer.netPos;
            return IsFinite(position.x) && IsFinite(position.y);
        }

        private void TickHostMineCartAuthority()
        {
            if (cartRiders.Count == 0) return;
            mineCartState.cartKeyScratch.Clear();
            foreach (KeyValuePair<int, List<int>> pair in cartRiders) mineCartState.cartKeyScratch.Add(pair.Key);
            for (int i = 0; i < mineCartState.cartKeyScratch.Count; i++)
            {
                int key = mineCartState.cartKeyScratch[i];
                List<int> riders;
                if (!cartRiders.TryGetValue(key, out riders) || riders.Count == 0) continue;
                Vector2 pose;
                mineCartState.cartAuthoritativePose.TryGetValue(key, out pose);
                MineCartHandle handle = FindMineCartHandle(key, pose);
                if (handle != null && !mineCartState.cartAuthoritativePose.ContainsKey(key))
                {
                    // 权威位姿的兜底来源：上车时种下的那份丢了（或这一端刚接过权威）时用本端这辆车的位置。
                    // 驾驶者在别的进程时，下一份上报会立刻覆盖它。
                    SetCartAuthoritativePose(key, handle.cart.transform.position, false);
                }
                // #1: ValidateCartRiders runs even when handle == null (sleeping room) so offline/downed
                // slots are evicted instead of permanently locking a cart.
                ValidateCartRiders(key, handle != null ? handle.cart : null);
                if (!cartRiders.ContainsKey(key)) continue;   // 校验把最后一位也清掉了
                SendCartState(key, false);
            }
        }

        // ------------------------------------------------------------------
        // 客户端：应用广播
        // ------------------------------------------------------------------
        private void HandleMineCartState(byte[] packet)
        {
            if (!IsClient || packet.Length != MineCartPacketSize || packet[7] != ProtocolRevision
                || packet[6] != MineCartKindState) return;
            int key = BitConverter.ToInt32(packet, MineCartKeyOffset);
            if (key <= 0) return;
            byte emptyMode = packet[MineCartEmptyModeOffset];
            uint stateSeq = BitConverter.ToUInt32(packet, MineCartStateSeqOffset);
            if (stateSeq != 0u)
            {
                uint lastSeq;
                if (mineCartState.cartLastStateSeq.TryGetValue(key, out lastSeq) && unchecked((int)(stateSeq - lastSeq)) <= 0)
                    return;
                if (mineCartState.cartLastStateSeq.Count >= MineCartKeyLimit && !mineCartState.cartLastStateSeq.ContainsKey(key))
                    mineCartState.cartLastStateSeq.Clear();
                mineCartState.cartLastStateSeq[key] = stateSeq;
            }
            byte count = packet[MineCartRiderCountOffset];
            byte driver = packet[MineCartDriverOffset];
            if (count > MineCartCapacity || (driver != MineCartNoDriver && driver > MaxPeers))
            {
                mineCartState.cartStateRejects++;
                return;
            }
            if (count == 0)
            {
                mineCartState.cartStatesReceived++;
                if (mineCartState.cartPendingLeaveKey == key && (stateSeq == 0u || unchecked((int)(stateSeq - mineCartState.cartPendingLeaveMinSeq)) > 0))
                {
                    mineCartState.cartPendingLeaveKey = 0;
                    mineCartState.cartPendingLeaveUntil = 0f;
                }
                ForgetCart(key);
                if (emptyMode == MineCartEmptyModeParked || emptyMode == MineCartEmptyModeWarped)
                {
                    Vector2 emptyPose = new Vector2(BitConverter.ToSingle(packet, MineCartCartPosOffset),
                        BitConverter.ToSingle(packet, MineCartCartPosOffset + 4));
                    if (IsFinite(emptyPose.x) && IsFinite(emptyPose.y))
                    {
                        MineCartHandle emptyHandle = FindMineCartHandle(key, emptyPose);
                        if (emptyHandle != null && emptyHandle.cart != null && emptyHandle.mover != null)
                        {
                            if (emptyMode == MineCartEmptyModeWarped)
                                StaticWarpCartToStart(emptyHandle.mover, emptyHandle.cart);
                            else
                            {
                                emptyHandle.mover.PathSpeed = 0f;
                                emptyHandle.mover.Paused = true;
                                emptyHandle.cart.transform.position = new Vector3(emptyPose.x, emptyPose.y,
                                    emptyHandle.cart.transform.position.z);
                                if (emptyHandle.cart.specRigidbody != null)
                                {
                                    emptyHandle.cart.specRigidbody.Velocity = Vector2.zero;
                                    emptyHandle.cart.specRigidbody.Reinitialize();
                                }
                            }
                            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                                ? GameManager.Instance.PrimaryPlayer : null;
                            if (local != null && local.specRigidbody != null && emptyHandle.cart.specRigidbody != null
                                && ((Vector2)local.CenterPosition - emptyPose).sqrMagnitude <= 6.25f)
                            {
                                local.specRigidbody.RegisterTemporaryCollisionException(emptyHandle.cart.specRigidbody, 0.25f, null);
                                emptyHandle.cart.specRigidbody.RegisterTemporaryCollisionException(local.specRigidbody, 0.25f, null);
                            }
                        }
                    }
                }
                return;
            }
            mineCartState.cartRidersScratch.Clear();
            for (int i = 0; i < count; i++)
            {
                byte slot = packet[MineCartRiderSlotOffset + i];
                if (slot > MaxPeers || mineCartState.cartRidersScratch.Contains(slot)) { mineCartState.cartStateRejects++; return; }
                mineCartState.cartRidersScratch.Add(slot);
            }
            if (driver != MineCartNoDriver && !mineCartState.cartRidersScratch.Contains(driver)) { mineCartState.cartStateRejects++; return; }
            Vector2 pose = new Vector2(BitConverter.ToSingle(packet, MineCartCartPosOffset),
                BitConverter.ToSingle(packet, MineCartCartPosOffset + 4));
            if (!IsFinite(pose.x) || !IsFinite(pose.y)) { mineCartState.cartStateRejects++; return; }
            mineCartState.cartStatesReceived++;
            bool containsLocal = mineCartState.cartRidersScratch.Contains(LocalCartSlot);
            if (!containsLocal && mineCartState.cartPendingLeaveKey == key && stateSeq != 0u
                && unchecked((int)(stateSeq - mineCartState.cartPendingLeaveMinSeq)) > 0)
            {
                mineCartState.cartPendingLeaveKey = 0;
                mineCartState.cartPendingLeaveUntil = 0f;
            }
            if (containsLocal)
            {
                // The host sequences all carts together. A new seat can arrive before the old cart's transfer.
                bool leaving = mineCartState.cartPendingLeaveKey == key && Time.unscaledTime < mineCartState.cartPendingLeaveUntil;
                bool olderSeat = stateSeq != 0u && mineCartState.cartLocalSeatSeq != 0u
                    && unchecked((int)(stateSeq - mineCartState.cartLocalSeatSeq)) < 0;
                if (leaving || olderSeat)
                {
                    mineCartState.cartRidersScratch.Remove(LocalCartSlot);
                    if (driver == LocalCartSlot)
                        driver = (byte)(mineCartState.cartRidersScratch.Count > 0 ? mineCartState.cartRidersScratch[0] : MineCartNoDriver);
                }
                else if (stateSeq != 0u)
                {
                    mineCartState.cartLocalSeatSeq = stateSeq;
                    int previousKey = LocalCartKey();
                    if (previousKey != 0 && previousKey != key)
                    {
                        RemoveCartRider(previousKey, LocalCartSlot);
                        if (!HasCartRiders(previousKey)) ForgetCart(previousKey);
                    }
                }
            }
            ApplyCartTable(key, mineCartState.cartRidersScratch, driver, pose);
        }

        // 客户端把广播抄成镜像：**只有这一条路径能改客户端的表**，所以"我在不在车上、谁在驾驶"
        // 永远与 host 的结论一致（客户端不会自己改表）。
        private void ApplyCartTable(int key, List<int> riders, int driver, Vector2 pose)
        {
            if (riders.Count == 0) { ForgetCart(key); return; }
            List<int> existing;
            if (cartRiders.TryGetValue(key, out existing))
            {
                existing.Clear();
                existing.AddRange(riders);
            }
            else
            {
                EnsureCartKeyCapacity();
                cartRiders[key] = new List<int>(riders);
                mineCartState.cartKeyOrder.Add(key);
            }
            cartDrivers[key] = driver;
            SetCartAuthoritativePose(key, pose, true);
            mineCartState.cartStateAt[key] = Time.unscaledTime;
        }

        private void PruneStaleCartTables()
        {
            if (!IsClient || mineCartState.cartStateAt.Count == 0) return;
            float now = Time.unscaledTime;
            mineCartState.cartKeyScratch.Clear();
            foreach (KeyValuePair<int, float> pair in mineCartState.cartStateAt)
                if (now - pair.Value > MineCartStateTimeout) mineCartState.cartKeyScratch.Add(pair.Key);
            for (int i = 0; i < mineCartState.cartKeyScratch.Count; i++)
            {
                ForgetCart(mineCartState.cartKeyScratch[i]);
                mineCartState.cartStaleTables++;
                LogBoth("Mine cart: state for key=" + mineCartState.cartKeyScratch[i] + " went stale, dropping the mirror entry");
            }
        }

        // ------------------------------------------------------------------
        // 每帧：镜像端的车外观复述（缺口 G1/G2）
        // ------------------------------------------------------------------
        // 实测出处 `build/four-player/20260920-135552-930`：同一辆车 A 端 `occupation=PLAYER`
        // （A/player.log:1668），B/C/D 三端**同一个 key=998685691** 却是 `occupation=EMPTY`
        // （B:1545、D:1464）—— 驾驶者在别的进程，本端原生 rider 槽是空的。于是原生
        // `LateUpdate`（`decompiled/MineCartController.cs:805-846`）走 EMPTY 分支：
        //   * 车体 `sprite.HeightOffGround = -1`（有人是 `-1.25`/`-0.6`）；
        //   * `childAnimator.sprite.IsPerpendicular = false` + `HeightOffGround = 0.125`
        //     （有人是 `true` + `-2.5`）；
        // 并且因为 `MirrorCartPose` 把 `PathMover.Paused` 钉成 true，该方法第一行
        // `if (!m_pathMover.Paused) UpdateAnimations();` 整段不跑 ⇒ 轮子冻在最后一次的 clip 上。
        //
        // 这里把原生**自己**的"有人"分支复述一遍，只把输入从"本端刚体速度"换成权威量：
        //   * 深度轴向 = 权威位姿的最近一步 `cartPoseStep[key]`（四端读到同一串位姿值 ⇒ 同一次比较）；
        //   * 轮速 = 该步长 / `MineCartStateInterval` 得到速度，再除以原生同一个分母
        //     （原生 `MaxSpeedPlayer`/`MaxSpeedEnemy` 都返回 `MaxSpeed`，`decompiled/MineCartController.cs:74-75`）。
        // 幂等：深度沿用原生自己的 `!=` 判定（值一样一个字节都不写、不 `UpdateZDepth`），
        // 动画按 (clip, 帧率分数) 缓存，值没变就不重放。
        // 生命周期：只对"权威表说有人 + 本端原生判定 EMPTY"的车接管；乘员下光/换层/单人局一律
        // 返回 true 交回原生（原生 EMPTY 分支会把深度自己改回去），缓存条目随 `ForgetCart`/换层清。
        private const float CartStillStepSqr = 0.0001f;   // (0.01 世界单位/拍)^2，与 `MirrorCartPose` 的死区同一量级
        private const float CartPoseSampleMinSeconds = 0.05f;  // 触发式（非周期）位姿不参与步长估计

        public static bool MineCartLateUpdatePrefix(MineCartController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            return plugin.RestateMirroredCartAppearance(__instance);
        }

        // 复述前缀的**全部前置门禁**收在一个函数里：行为与诊断行共用它，两处不可能漂。
        // 返回空串 = 这一帧由本段接管；否则返回"为什么交回原生"的短码（写进 `[env-vis cart]` 的 `bail=`）。
        // 诊断（只读）：把某具车对象的"被挡原因直方图"压成一行文本（`reason:count` 按原因名排序）。
        private string CartRestateBailHistogramText(int objectId)
        {
            Dictionary<string, int> histogram;
            if (!cartRestateBails.TryGetValue(objectId, out histogram) || histogram.Count == 0) return "none";
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, int> pair in histogram)
                parts.Add(pair.Key + ":" + pair.Value);
            parts.Sort(StringComparer.Ordinal);
            return string.Join(",", parts.ToArray());
        }

        private string CartRestateBailReason(MineCartController cart, out int key)
        {
            key = 0;
            if (!sessionStarted) return "no-session";
            if (cartRiders.Count == 0) return "no-table";
            if (cart == null) return "no-cart";
            // 本端原生就是"有人"（本端是驾驶者），或车被敌人/货物占着：原生那一套本来就是对的。
            if (cart.occupation != MineCartController.CartOccupationState.EMPTY) return "occupied";
            // 先问反查表（权威 key），再退回按对象重算 —— 重算在车停到房间矩形外时会算出别的 key。
            key = MineCartKey(cart);
            if (key <= 0) return "no-key";
            if (!HasCartRiders(key)) return "key-not-in-table";
            return string.Empty;
        }

        // 接管 = 这一帧的 `LateUpdate` 由本段代替（原生那两段都已被等值复述），返回 false 表示跳过原生。
        private bool RestateMirroredCartAppearance(MineCartController cart)
        {
            int key;
            string bail = CartRestateBailReason(cart, out key);
            if (cart != null)
            {
                int objectId = cart.GetInstanceID();
                int seenCalls;
                cartRestateCalls.TryGetValue(objectId, out seenCalls);
                cartRestateCalls[objectId] = seenCalls + 1;
                cartRestateLastFrame[objectId] = Time.frameCount;
                Dictionary<string, int> histogram;
                if (!cartRestateBails.TryGetValue(objectId, out histogram))
                {
                    histogram = new Dictionary<string, int>();
                    cartRestateBails[objectId] = histogram;
                }
                string reason = bail == string.Empty ? "restating" : bail;
                int seenReason;
                histogram.TryGetValue(reason, out seenReason);
                histogram[reason] = seenReason + 1;
            }
            if (bail != string.Empty) return true;
            Vector2 step;
            if (!cartPoseStep.TryGetValue(key, out step) || !IsFinite(step.x) || !IsFinite(step.y))
                step = Vector2.zero;
            bool vertical = Mathf.Abs(step.y) > Mathf.Abs(step.x);
            tk2dBaseSprite sprite = cart.sprite;
            if (sprite != null)
            {
                float depth = vertical ? -1.25f : -0.6f;
                if (sprite.HeightOffGround != depth)
                {
                    sprite.HeightOffGround = depth;
                    sprite.UpdateZDepth();
                    cartDepthWrites++;
                }
            }
            tk2dSpriteAnimator child = cart.childAnimator;
            if (child != null && child.sprite != null)
            {
                tk2dBaseSprite childSprite = child.sprite;
                if (childSprite.HeightOffGround != -2.5f || !childSprite.IsPerpendicular)
                {
                    childSprite.IsPerpendicular = true;
                    childSprite.HeightOffGround = -2.5f;
                    childSprite.UpdateZDepth();
                    cartDepthWrites++;
                }
            }
            RestateCartWheelAnimation(cart, key, step, vertical);
            cartAppearanceTicks++;
            cartRestateFrame[key] = Time.frameCount;
            int restateSeen;
            cartRestateCount.TryGetValue(key, out restateSeen);
            cartRestateCount[key] = restateSeen + 1;
            return false;
        }

        private void RestateCartWheelAnimation(MineCartController cart, int key, Vector2 step, bool vertical)
        {
            tk2dSpriteAnimator animator = cart.spriteAnimator;
            tk2dSpriteAnimator child = cart.childAnimator;
            if (animator == null || child == null) return;
            if (step.sqrMagnitude <= CartStillStepSqr)
            {
                // 原生 `UpdateAnimations` 的"速度归零 ⇒ 两个 animator 都 Stop()"分支
                // （`decompiled/MineCartController.cs:781-785`）。
                mineCartState.cartWheelClip.Remove(key);
                mineCartState.cartWheelFraction.Remove(key);
                if (animator.Playing) { animator.Stop(); mineCartState.cartWheelStops++; }
                if (child.Playing) { child.Stop(); mineCartState.cartWheelStops++; }
                return;
            }
            // 原生正在放转弯动画（`HandleTurnAnimation` 那两套 clip）时不要抢：让它放完再复述。
            tk2dSpriteAnimationClip current = animator.CurrentClip;
            if (current != null && animator.Playing && current.name.Contains("turn")) return;
            string clip = vertical ? cart.VerticalAnimationName : cart.HorizontalAnimationName;
            if (string.IsNullOrEmpty(clip)) return;
            // 分数口径与原生一致（`PathSpeed / MaxSpeed`），上界 1 只是把丢包导致的"双倍步长"钉住。
            float fraction = Mathf.Clamp01(step.magnitude / MineCartStateInterval / cart.MaxSpeed);
            string previousClip;
            float previousFraction;
            if (mineCartState.cartWheelClip.TryGetValue(key, out previousClip) && previousClip == clip
                && mineCartState.cartWheelFraction.TryGetValue(key, out previousFraction)
                && Mathf.Abs(previousFraction - fraction) < 0.02f) return;
            mineCartState.cartWheelClip[key] = clip;
            mineCartState.cartWheelFraction[key] = fraction;
            ApplyCartAnimation(animator, child, clip, fraction);
            mineCartState.cartWheelPlays++;
        }

        // 原生 `SetAnimation`（`decompiled/MineCartController.cs:639-676`）的等价复述，只用公开 API：
        // 同一个 `GetClipByName` / `IsPlaying` 门 / `Mathf.Max(4, BraveMathCollege.UnboundedLerp(4, clip.fps, frac))`，
        // 子动画名走原生那个映射（`"_A" → "_B"`，也是 `m_animationMap` 里唯一的取值方式）。
        private static void ApplyCartAnimation(tk2dSpriteAnimator animator, tk2dSpriteAnimator child,
            string name, float fraction)
        {
            const float minFps = 4f;
            tk2dSpriteAnimationClip clip = animator.GetClipByName(name);
            if (clip != null)
            {
                if (!animator.IsPlaying(clip)) animator.Play(clip);
                animator.ClipFps = Mathf.Max(minFps, BraveMathCollege.UnboundedLerp(minFps, clip.fps, fraction));
            }
            tk2dSpriteAnimationClip childClip = child.GetClipByName(name.Replace("_A", "_B"));
            if (childClip != null)
            {
                if (!child.IsPlaying(childClip)) child.Play(childClip);
                child.ClipFps = Mathf.Max(minFps, BraveMathCollege.UnboundedLerp(minFps, childClip.fps, fraction));
            }
        }

        // 权威位姿的写入统一走这里：`sample=true` 表示这是驾驶者的一拍（相邻两拍的差就是权威步长），
        // `sample=false` 表示种子/兜底/本端驾驶者自己的位置（不产生步长，免得把"任意两个值之差"
        // 当成速度）。触发式（强制）状态包与周期性状态包共用这条路径，所以额外要求两拍之间
        // 至少隔 `CartPoseSampleMinSeconds`，不然一次上下车触发的状态包会被当成一次瞬间位移。
        private void SetCartAuthoritativePose(int key, Vector2 pose, bool sample)
        {
            if (key <= 0) return;
            Vector2 previous;
            if (!sample)
            {
                cartPoseStep.Remove(key);
                mineCartState.cartPoseSampleAt.Remove(key);
                mineCartState.cartAuthoritativePose[key] = pose;
                return;
            }
            float now = Time.unscaledTime;
            float previousAt;
            bool had = mineCartState.cartPoseSampleAt.TryGetValue(key, out previousAt);
            if (had && now - previousAt >= CartPoseSampleMinSeconds
                && mineCartState.cartAuthoritativePose.TryGetValue(key, out previous))
            {
                Vector2 step = pose - previous;
                if (IsFinite(step.x) && IsFinite(step.y)) cartPoseStep[key] = step;
                mineCartState.cartPoseSampleAt[key] = now;
            }
            else if (!had)
            {
                mineCartState.cartPoseSampleAt[key] = now;
            }
            mineCartState.cartAuthoritativePose[key] = pose;
        }

        // ------------------------------------------------------------------
        // 外观判据（下一跑按这一行取数；四端采集点相同）
        // ------------------------------------------------------------------
        // `[env-vis cart]`：每辆车每 2s 一行。硬判据列（四端必须逐字相等）：
        //   `vis=`（权威表说有人/没人）、`spriteH=`、`childH=`、`childPerp=`、`clip=`；
        //   `fps=` 只要求 ±25%（它由权威步长推出，丢一个状态包会翻倍，量级一致即可）；
        //   `mirror=` 是本端车与权威位姿的距离（判镜像跟随，`< 0.05`）；`cargo=` 是车上货物
        //   （炮塔/爆炸桶）与本车挂点的距离读数（G3，先取数、不修）。`restate=1` 表示这一拍的外观
        //   由本段复述写下去（去掉修复时它必须是 0，且 `spriteH` 回到 `-1`/`childPerp=0`）。
        private const float CartAppearanceLogInterval = 2f;

        private void LogCartAppearance()
        {
            if (cartRiders.Count == 0) return;
            float now = Time.unscaledTime;
            int slot = LocalCartSlot;
            int role = mineCartState.cartLocalRole;
            bool emitted = false;
            mineCartState.cartKeyScratch.Clear();
            foreach (KeyValuePair<int, List<int>> pair in cartRiders) mineCartState.cartKeyScratch.Add(pair.Key);
            for (int i = 0; i < mineCartState.cartKeyScratch.Count; i++)
            {
                int key = mineCartState.cartKeyScratch[i];
                float logged;
                if (mineCartState.cartAppearanceLogAt.TryGetValue(key, out logged) && now - logged < CartAppearanceLogInterval)
                {
                    mineCartState.cartAppearanceLogSuppressed++;
                    continue;
                }
                List<int> riders;
                if (!cartRiders.TryGetValue(key, out riders) || riders.Count == 0) continue;
                Vector2 pose;
                mineCartState.cartAuthoritativePose.TryGetValue(key, out pose);
                MineCartHandle handle = FindMineCartHandle(key, pose);
                if (handle == null) continue;
                MineCartController cart = handle.cart;
                if (cart == null) continue;
                mineCartState.cartAppearanceLogAt[key] = now;
                int driver;
                cartDrivers.TryGetValue(key, out driver);
                Vector2 step;
                if (!cartPoseStep.TryGetValue(key, out step)) step = Vector2.zero;
                int restateFrame;
                bool restating = cartRestateFrame.TryGetValue(key, out restateFrame)
                    && Time.frameCount - restateFrame <= 2;
                // 诊断（只读，不改行为）：本端为**这具本地车对象**算出的 key，以及复述前缀在这一帧会怎么判。
                // `key`（权威表里的 key）与 `lkey` 不同就是"键映射对不上"，`bail=key-not-in-table` 直接点名它。
                int localKey;
                string restateBail = CartRestateBailReason(cart, out localKey);
                int restateSeenCount;
                tk2dBaseSprite sprite = cart.sprite;
                tk2dSpriteAnimator childAnimator = cart.childAnimator;
                tk2dBaseSprite childSprite = childAnimator != null ? childAnimator.sprite : null;
                tk2dSpriteAnimator animator = cart.spriteAnimator;
                float mirror = ((Vector2)cart.transform.position - pose).magnitude;
                float cargo = -1f;
                if (cart.carriedCargo != null && cart.attachTransform != null)
                    cargo = ((Vector2)cart.carriedCargo.transform.position
                        - (Vector2)cart.attachTransform.position).magnitude;
                LogBoth("[env-vis cart] tag=" + EnvVisTag() + " key=" + key
                    + " riders=" + JoinSlots(riders)
                    + " driver=" + (driver == MineCartNoDriver ? "-" : driver.ToString())
                    + " local=" + slot + " role=" + (role == MineCartRoleDriver ? "driver"
                        : role == MineCartRolePassenger ? "pax" : "none")
                    + " occ=" + cart.occupation
                    + " vis=" + (riders.Count > 0 ? "occupied" : "empty")
                    + " spriteH=" + (sprite != null ? sprite.HeightOffGround.ToString("0.###") : "-")
                    + " childH=" + (childSprite != null ? childSprite.HeightOffGround.ToString("0.###") : "-")
                    + " childPerp=" + (childSprite != null && childSprite.IsPerpendicular ? 1 : 0)
                    + " clip=" + (animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "none")
                    + " fps=" + (animator != null ? animator.ClipFps.ToString("0.0") : "-")
                    + " step=" + step.magnitude.ToString("0.###")
                    + " restate=" + (restating ? 1 : 0)
                    + " mirror=" + mirror.ToString("0.###")
                    + " lkey=" + localKey
                    + " rkey=" + (cartRestateCount.TryGetValue(key, out restateSeenCount) ? restateSeenCount : 0)
                    + " rcalls=" + (cartRestateCalls.TryGetValue(cart.GetInstanceID(), out restateSeenCount) ? restateSeenCount : 0)
                    + " dcalls=" + CartRestateCallDelta(key, cart)
                    + " settled=" + (CartRidersSettled(key, now) ? 1 : 0)
                    + " en=" + (cart.enabled ? 1 : 0)
                    + " act=" + (cart.gameObject != null && cart.gameObject.activeInHierarchy ? 1 : 0)
                    + " frame=" + Time.frameCount
                    + " lf=" + (cartRestateLastFrame.TryGetValue(cart.GetInstanceID(), out restateSeenCount) ? restateSeenCount : -1)
                    + " bhist=" + CartRestateBailHistogramText(cart.GetInstanceID())
                    + " bail=" + (restateBail == string.Empty ? "restating" : restateBail)
                    + " cargo=" + (cargo >= 0f ? cargo.ToString("0.###") : "-"));
                emitted = true;
            }
            if (emitted)
            {
                LogBoth("[env-vis] tag=" + EnvVisTag() + " carts=" + cartRiders.Count
                    + " restates=" + cartAppearanceTicks + " depthWrites=" + cartDepthWrites
                    + " wheelPlays=" + mineCartState.cartWheelPlays + " wheelStops=" + mineCartState.cartWheelStops
                    + (mineCartState.cartAppearanceLogSuppressed > 0 ? " (+" + mineCartState.cartAppearanceLogSuppressed
                        + " cart lines suppressed)" : ""));
                mineCartState.cartAppearanceLogSuppressed = 0;
            }
        }

        private static string JoinSlots(List<int> riders)
        {
            if (riders == null || riders.Count == 0) return "-";
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int i = 0; i < riders.Count; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(riders[i]);
            }
            return text.ToString();
        }

        // `[env-vis*]` 判据行的标签列，口径与 `[room-pres]`/`[room-events]` 的 `tag=A` 一致
        // （同一个 `tag` 字段：空/未设置 ⇒ `-`）。**本文件自己带一个私有名字**：那个名字原本住在
        // `EtgMultiplayerRoomPresentation.cs`（他人文件），改名后这 4 行就悬空了（4×CS0103），
        // 别人文件里的助手不能当本文件组的依赖。
        private string EnvVisTag()
        {
            return tag != null && tag.Length > 0 ? tag : "-";
        }

        // ------------------------------------------------------------------
        // 每帧：非驾驶端把本端那辆车挪到权威位姿
        // ------------------------------------------------------------------
        private void TickMineCartMirrors(float dt)
        {
            if (cartRiders.Count == 0) return;
            int slot = LocalCartSlot;
            foreach (KeyValuePair<int, List<int>> pair in cartRiders)
            {
                int driver;
                if (!cartDrivers.TryGetValue(pair.Key, out driver)) continue;
                if (driver == MineCartNoDriver || driver == slot) continue;  // 驾驶者这一端：车由原生模拟
                Vector2 pose;
                if (!mineCartState.cartAuthoritativePose.TryGetValue(pair.Key, out pose)) continue;
                MineCartHandle handle = FindMineCartHandle(pair.Key, pose);
                if (handle == null) continue;
                MirrorCartPose(handle, pose, dt);
            }
        }

        // 本端这辆车没有原生骑手（驾驶者在别的进程），原生会把它停在原地；这里按权威位姿把它挪过去。
        // 写法与 ghost 一致：近距插值、远距瞬移；同时把 `PathMover` 停住，免得它自己又沿路径走。
        private void MirrorCartPose(MineCartHandle handle, Vector2 target, float dt)
        {
            MineCartController cart = handle.cart;
            if (cart == null || cart.specRigidbody == null) return;
            if (handle.mover != null)
            {
                handle.mover.PathSpeed = 0f;
                handle.mover.Paused = true;
            }
            Vector2 current = cart.transform.position;
            Vector2 next = (current - target).sqrMagnitude > 64f
                ? target
                : Vector2.Lerp(current, target, 1f - Mathf.Exp(-20f * dt));
            if ((current - next).sqrMagnitude <= 0.0001f) return;
            cart.transform.position = new Vector3(next.x, next.y, cart.transform.position.z);
            cart.specRigidbody.Reinitialize();
            OnTeleportedObstacleReinitialized(cart.specRigidbody);
        }

        // ------------------------------------------------------------------
        // 每帧：本端角色（驾驶者 = 原生上车；乘员 = 钉住）
        // ------------------------------------------------------------------
        private void TickLocalMineCartRole(PlayerController player)
        {
            int slot = LocalCartSlot;
            int key = LocalCartKey();
            if (key == 0) { ReleaseLocalCartRole(player); return; }
            int driver;
            if (!cartDrivers.TryGetValue(key, out driver) || driver == MineCartNoDriver)
            {
                ReleaseLocalCartRole(player);
                return;
            }
            Vector2 pose;
            mineCartState.cartAuthoritativePose.TryGetValue(key, out pose);
            MineCartHandle handle = FindMineCartHandle(key, pose);
            if (handle == null)
            {
                // 这一帧认不出这辆车（扫描预算被环境索引吃掉，或车刚被炸掉）：**不撤角色**。
                // 撤了下一帧又要重新钉，会变成每帧一次"松手→钉住"的抖动与日志洪水；
                // 只有手里那辆车真的没了（Unity 假空）才松手。
                mineCartState.cartUnresolved++;
                if (mineCartState.cartLocalRole != MineCartRoleNone && mineCartState.cartLocalRoleCart == null) ReleaseLocalCartRole(player);
                return;
            }
            bool alive = player.healthHaver == null || (player.healthHaver.IsAlive && !localDowned);
            int wanted = driver == slot ? MineCartRoleDriver : MineCartRolePassenger;
            if (!alive && wanted == MineCartRolePassenger)
            {
                // 倒下的乘员不再钉住：host 那边按 down 清表，本端先松手，免得尸体被拖着走。
                ReleaseLocalCartRole(player);
                return;
            }
            if (mineCartState.cartLocalRole != MineCartRoleNone && (mineCartState.cartLocalRole != wanted || mineCartState.cartLocalRoleCart != handle.cart))
                ReleaseLocalCartRole(player);
            if (wanted == MineCartRolePassenger)
            {
                if (mineCartState.cartPendingLeaveKey == key && Time.unscaledTime < mineCartState.cartPendingLeaveUntil) return;
                if (mineCartState.cartLocalRole != MineCartRolePassenger) EnterLocalCartPin(player, handle.cart, slot);
                else
                {
                    BraveInput input;
                    if (!personalPauseActive && !GameManager.Instance.IsPaused && !player.WasPausedThisFrame
                        && player.CurrentInputState == PlayerInputState.NoMovement && !(Minimap.HasInstance && Minimap.Instance.IsFullscreen)
                        && TryGetBraveInput(player, out input) && input.ActiveActions != null && input.ActiveActions.InteractAction.WasPressed)
                    {
                        input.ActiveActions.InteractAction.Suppress();
                        SendOrApplyCartLeave(key, handle.cart);
                        ReleaseLocalCartRole(player);
                        return;
                    }
                }
                PinLocalPlayerToCart(player, handle, slot);
                return;
            }
            if (mineCartState.cartLocalRole != MineCartRoleDriver)
            {
                mineCartState.cartLocalRole = MineCartRoleDriver;
                mineCartState.cartLocalRoleCart = handle.cart;
                mineCartState.cartLocalDriverNative = false;
                mineCartState.cartLocalDriverSince = Time.unscaledTime;   // 上车宽限从"被告知是驾驶者"起算
            }
            TickLocalCartDriver(player, key, handle.cart, alive);
        }

        // 驾驶者这一端：原生上车 → 原生转向/下车 → 原生下车后上报，让 host 顺延驾驶权。
        private void TickLocalCartDriver(PlayerController player, int key, MineCartController cart, bool alive)
        {
            if (player.currentMineCart == cart)
            {
                // 已经在原生 rider 槽上：车由原生模拟，这里只把位姿记成权威值并上报给 host。
                mineCartState.cartLocalDriverNative = true;
                mineCartState.cartLocalDriverSince = Time.unscaledTime;
                // 本端就是驾驶者：原生 `LateUpdate` 自己会维护外观，这里这一份只是给 host 转播用的位姿。
                SetCartAuthoritativePose(key, cart.transform.position, false);
                ReportCartPose(key, cart);
                return;
            }
            if (!mineCartState.cartLocalDriverNative)
            {
                // #1: Suppress driver 1-RTT snapback during pending leave window.
                if (mineCartState.cartPendingLeaveKey == key && Time.unscaledTime < mineCartState.cartPendingLeaveUntil)
                    return;
                // 只有活着的身体才上原生车：倒地的那一位归倒地那条链管，别把尸体装进 rider 槽。
                if (alive && player.currentMineCart == null
                    && cart.occupation != MineCartController.CartOccupationState.ENEMY
                    && cart.occupation != MineCartController.CartOccupationState.CARGO)
                {
                    mineCartState.mineCartAuthorizingNativeBoard = true;
                    try { cart.BecomeOccupied(player); }
                    catch (Exception error) { MineCartLog("board-error", "Mine cart: native board failed: " + error.Message); }
                    finally { mineCartState.mineCartAuthorizingNativeBoard = false; }
                }
                if (player.currentMineCart == cart)
                {
                    mineCartState.cartLocalDriverNative = true;
                    mineCartState.cartLocalDriverSince = Time.unscaledTime;
                    LogBoth("Mine cart: this process's body is the driver (native board) key=" + key);
                    return;
                }
                if (Time.unscaledTime - mineCartState.cartLocalDriverSince >= MineCartBoardGrace)
                {
                    // 上不去（车被敌人占着、本端还没准备好）：交回 host，让驾驶权落到车上下一位。
                    mineCartState.cartLocalDriverSince = Time.unscaledTime;
                    mineCartState.cartDriverBoardTimeouts++;
                    LogBoth("Mine cart: native board timed out key=" + key + ", handing the driver seat back");
                    SendOrApplyCartLeave(key, cart);
                }
                return;
            }
            // 原生上车成功过，现在原生车没了 ⇒ 原生下车（自己按交互 / 掉坑 / 死亡）⇒ 交回驾驶权。
            mineCartState.cartLocalDriverNative = false;
            mineCartState.cartDriverNativeLeaves++;
            LogBoth("Mine cart: native evacuation observed key=" + key + ", handing the driver seat over");
            SendOrApplyCartLeave(key, cart);
        }

        // 座位锚点：驾驶者用原生主骑位（原生 `AttachRider`/`EnsureRiderPosition` 的算法），
        // 其余乘员按**槽位**固定在座位锚点周围的四个偏移上（其中 1 号偏移就是原生副骑位
        // `(0.125, 0.25)`，见 `AttachSecondaryRider`）。按槽位而不是按表内顺序，队员进出时座位不会互相跳。
        private static Vector2 MineCartPassengerOffset(int slot)
        {
            switch (slot)
            {
                case 1: return new Vector2(0.125f, 0.25f);
                case 2: return new Vector2(-0.125f, 0.25f);
                case 3: return new Vector2(0f, 0.5f);
                default: return new Vector2(0.25f, 0f);
            }
        }

        private void EnterLocalCartPin(PlayerController player, MineCartController cart, int slot)
        {
            mineCartState.cartLocalRole = MineCartRolePassenger;
            mineCartState.cartLocalRoleCart = cart;
            mineCartState.cartLocalDriverNative = false;
            if (player.knockbackDoer != null && !mineCartState.cartSavedKnockbackValid)
            {
                mineCartState.cartSavedKnockbackMultiplier = player.knockbackDoer.weight;
                mineCartState.cartSavedKnockbackValid = true;
            }
            if (player.specRigidbody != null && cart.specRigidbody != null)
            {
                try
                {
                    player.specRigidbody.RegisterSpecificCollisionException(cart.specRigidbody);
                    cart.specRigidbody.RegisterSpecificCollisionException(player.specRigidbody);
                }
                catch (Exception) { }
            }
            mineCartState.cartPins++;
            LogBoth("Mine cart: this process's body is pinned to a seat (cart key=" + MineCartKey(cart)
                + " slot=" + slot + ")");
        }

        // 乘员的每帧行为：锁输入（原生 rider 的同款做法）+ 把身体钉到座位锚点。
        // 位置算法与原生 `EnsureRiderPosition` 同一套：`座位锚点 + (自身位置 - 自身着地点)`，
        // 并且沿用原生的 1/16 单位死区，避免每帧抖动。
        private void PinLocalPlayerToCart(PlayerController player, MineCartHandle handle, int slot)
        {
            Transform seat = handle.seat;
            if (seat == null || player.specRigidbody == null) { mineCartState.cartUnresolved++; return; }
            Vector2 anchor = (Vector2)seat.position + MineCartPassengerOffset(slot);
            Vector2 bodyOffset = (Vector2)player.transform.position - player.specRigidbody.UnitBottomCenter;
            Vector2 target = anchor + bodyOffset;
            if (((Vector2)player.transform.position - target).sqrMagnitude > 0.00390625f)  // (1/16)^2
            {
                player.transform.position = target;   // 与原生一样，z 归 0
                player.specRigidbody.Reinitialize();
            }
            player.CurrentInputState = PlayerInputState.NoMovement;
            player.ZeroVelocityThisFrame = true;
            player.specRigidbody.Velocity = Vector2.zero;
            player.FallingProhibited = true;
        }

        private void ReleaseLocalCartRole(PlayerController player)
        {
            int role = mineCartState.cartLocalRole;
            MineCartController cart = mineCartState.cartLocalRoleCart;
            mineCartState.cartLocalRole = MineCartRoleNone;
            mineCartState.cartLocalRoleCart = null;
            if (role == MineCartRoleNone) return;
            bool alive = player != null && player.healthHaver != null && player.healthHaver.IsAlive && !localDowned;
            if (role == MineCartRolePassenger)
            {
                if (player != null && cart != null && player.specRigidbody != null && cart.specRigidbody != null)
                {
                    try
                    {
                        player.specRigidbody.DeregisterSpecificCollisionException(cart.specRigidbody);
                        cart.specRigidbody.DeregisterSpecificCollisionException(player.specRigidbody);
                        player.specRigidbody.RegisterTemporaryCollisionException(cart.specRigidbody, 0.25f, null);
                        cart.specRigidbody.RegisterTemporaryCollisionException(player.specRigidbody, 0.25f, null);
                    }
                    catch (Exception) { }
                }
                if (player != null)
                {
                    if (mineCartState.cartSavedKnockbackValid && player.knockbackDoer != null)
                        player.knockbackDoer.weight = mineCartState.cartSavedKnockbackMultiplier;
                    mineCartState.cartSavedKnockbackValid = false;
                    // 只在人还站着时还输入：倒下的那一位的输入状态归倒地那条链管，
                    // 这里恢复 AllInput 会让人倒着还能走。
                    if (alive) player.CurrentInputState = PlayerInputState.AllInput;
                    player.FallingProhibited = false;
                }
                mineCartState.cartPinsReleased++;
                LogBoth("Mine cart: this process's body left the seat");
            }
            if (role == MineCartRoleDriver && mineCartState.cartLocalDriverNative && alive && player != null && cart != null
                && player.currentMineCart == cart)
            {
                try { cart.EvacuateSpecificPlayer(player, false); }
                catch (Exception) { }
                mineCartState.cartDriverEvacuations++;
            }
            mineCartState.cartLocalDriverNative = false;
            mineCartState.cartLocalDriverSince = 0f;
        }

        // ------------------------------------------------------------------
        // 每帧入口（挂在既有 Update 的 Tick 链上，不新开 Update）
        // ------------------------------------------------------------------
        private void TickMineCart(float dt)
        {
            if (!sessionStarted) return;
            if (IsClient && mySlot <= 0) return;   // 槽位还没发下来：不知道自己是几号，什么都不做
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || settlementPending || settlementFinalized)
            {
                // 结算已经把本端身体冻结了（`FreezeLocalRunControls`）：不再跟它抢输入与位置，
                // 也不再当权威（这一局到此为止，下一个楼层/新一局会 `ClearMineCartState`）。
                ReleaseLocalCartRole(player);
                return;
            }
            if (player.IsGhost)
            {
                ReleaseLocalCartRole(player);
                if (IsClient) return;
            }
            if (IsClient)
            {
                PruneStaleCartTables();
                TickMineCartRequestRetry();
            }
            else
            {
                TickHostMineCartAuthority();
                TickHostEmptyCartBursts();
            }
            // "一人一辆"：席位补车 / 车-车例外 / 无主车归位（`MineCartSeats.cs`）。必须在镜像之前，
            // 否则这一帧才补出来的车要等到下一帧才认得出；单人时整条链在入口返回（原生行为零变化）。
            TickMineCartSeats();
            TickMineCartMirrors(dt);
            if (!player.IsGhost) TickLocalMineCartRole(player);
            LogCartAppearance();
        }

        private void ClearMineCartState()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            ReleaseLocalCartRole(gm != null ? gm.PrimaryPlayer : null);
            mineCartState.mineCartAuthorizingNativeBoard = false;
            cartRiders.Clear();
            cartDrivers.Clear();
            mineCartState.cartAuthoritativePose.Clear();
            cartPoseStep.Clear();
            mineCartState.cartPoseSampleAt.Clear();
            mineCartState.cartWheelClip.Clear();
            mineCartState.cartWheelFraction.Clear();
            cartRestateFrame.Clear();
            cartRestateCount.Clear();
            cartRestateCalls.Clear();
            cartRestateBails.Clear();
            mineCartState.cartRestateCallsAtLog.Clear();
            mineCartState.cartRidersSignature.Clear();
            mineCartState.cartRidersChangedAt.Clear();
            cartRestateLastFrame.Clear();
            mineCartState.cartAppearanceLogAt.Clear();
            mineCartState.cartAppearanceLogSuppressed = 0;
            mineCartState.cartStateSentAt.Clear();
            mineCartState.cartStateAt.Clear();
            mineCartState.cartPoseSentAt.Clear();
            mineCartState.cartKeyOrder.Clear();
            mineCartState.cartKeyScratch.Clear();
            mineCartState.cartRidersScratch.Clear();
            mineCartHandles.Clear();
            mineCartMissAt.Clear();
            mineCartState.mineCartUnverifiedScratch.Clear();
            mineCartState.pendingCartRequest = null;
            mineCartState.pendingCartRequestKey = 0;
            mineCartState.pendingCartRequestOp = 0;
            mineCartState.pendingCartRequestFirstSentAt = 0f;
            mineCartState.pendingCartRequestNextRetryAt = 0f;
            mineCartState.mineCartLogLast.Clear();
            cartInstanceInitialKey.Clear();
            cartInstanceInitialPath.Clear();
            cartSeatPendingStaticStart.Clear();
            cartSeatDriftSince.Clear();
            mineCartState.cartLastStateSeq.Clear();
            mineCartState.cartLocalSeatSeq = 0u;
            mineCartState.cartEmptyAuthoritativeState.Clear();
            mineCartState.cartPendingLeaveKey = 0;
            mineCartState.cartPendingLeaveUntil = 0f;
            mineCartState.cartPendingLeaveMinSeq = 0u;
            mineCartState.cartLastEvacuatedPath = null;
            mineCartState.cartLastEvacuatedUntil = 0f;
            mineCartState.cartSavedKnockbackValid = false;
            // 席位计划（`MineCartSeats.cs`）：冻结的车表、补出来的车、例外指纹都要跟着换层一起清。
            ClearMineCartSeats();
        }
    }

    // A view of the original reflected seat box; the coordinator never copies its ledgers.
    internal interface IMineCartSeatState
    {
        Dictionary<int, List<int>> NativeKeys { get; }
        Dictionary<int, List<int>> NativeStarts { get; }
        Dictionary<int, List<IntVector2>> NativeCells { get; }
        Dictionary<int, List<int>> SlotStarts { get; }
        Dictionary<int, List<IntVector2>> SlotCells { get; }
        Dictionary<int, List<int>> RoomExtras { get; }
        Dictionary<int, List<int>> PendingKeys { get; }
        Dictionary<int, List<int>> Observed { get; }
        HashSet<int> Ridden { get; }
        List<IntVector2> UsedCells { get; }
        List<SpeculativeRigidbody> Bodies { get; }
        HashSet<RoomHandler> InfiniteRooms { get; }
        int PairsSignature { get; set; }
        float NextPassAt { get; set; }
        int Players { get; set; }
        int PlanTarget { get; set; }
        Dungeon SettledDungeon { get; set; }
        bool FloorSettled { get; set; }
        int EmptyPasses { get; set; }
        int SettledPlayers { get; set; }
        long Spawned { get; set; }
        long Failures { get; set; }
        long PairRegistrations { get; set; }
        string LastFailure { get; set; }
        bool InfiniteRoomsScanned { get; set; }
    }
}
