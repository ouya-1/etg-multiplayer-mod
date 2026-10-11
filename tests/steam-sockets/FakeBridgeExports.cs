using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer.SteamSocketsTests
{
    /// <summary>
    /// DTO 级的假 bridge：22 个导出全部装上委托，内部是脚本化状态。
    ///
    /// 为什么要有它：`SteamSocketsTransport` 是真实的 marshal 代码路径（真 DTO、真
    /// `AddrOfPinnedObject`、真 `Marshal.StructureToPtr`）。只用高层假件测不到「lane/flags 怎么
    /// 进 native 结构」「谁释放消息」「截断怎么回」这些正是 P2 要证明的事。这个假件坐在
    /// `EgmNetExports` 这一层，于是那些字段全部是真的。
    ///
    /// 它不做什么：不模拟 Steam、不模拟网络、不模拟 relay。它也不假装自己是真 bridge——
    /// 真 bridge 的语义由 `-Mode Native`（探针 + 真 DLL）覆盖。
    ///
    /// 一处刻意简化（写进用例清单与进度文档的诚实边界）：`EgmNet_DrainEvents` 每次只交付
    /// **一条**事件。原因：adapter 用 `ref eventBuffer[0]` 传事件数组，而 managed 侧对
    /// 非 blittable 结构体的 `ref` 参数是靠 marshaller 拷入/拷出的；在不知道 marshaller 到底
    /// 给了临时缓冲还是数组本体之前，往 `base + i*size` 写第 2..n 条有可能越界写坏堆。
    /// 交付一条不需要这个假设，adapter 的外层循环照样被反复走。`count > 1` 的批量路径留给
    /// 用真 bridge 的集成步骤覆盖（那里 native 侧真的会写多条）。
    /// </summary>
    internal sealed class FakeBridge
    {
        internal const ulong Token = 0x5A5A0001uL;

        // ---------------------------------------------------------------- 内部状态

        internal sealed class Conn
        {
            public uint Handle;
            public int State;
            public int EndReason;
            public string EndDebug = "";
            public ulong SteamId;
            public uint ListenSocket;
            public long UserData;
            public bool Accepted;
            public int CloseCalls;
            public int LastLinger = -1;
            // P4 §10.2/§13.1：`EgmNet_GetConnectionStats` 的脚本化读数。默认"连接健康、零排队"，
            // 用例按需改这些值来构造慢端；`StatsExists=false` / `StatsRealtimeOk=false` 用来复现
            // "native 读不到"（拆除中的连接），那是**合法读数**而不是调用失败。
            public bool StatsExists = true;
            public bool StatsRealtimeOk = true;
            // L01（清单 §7.9.4）：连接创建时配置的 lane 数。真 SDK 的 `GetConnectionRealTimeStatus`
            // 要求 `nLanes` 与它**相等**（或 0），否则回 `k_EResultInvalidParam` —— 假件必须同样拒绝，
            // 否则"请求 8 条而连接只有 4 条"这个缺陷在假件上永远不会露头。
            public int Lanes = 4;
            public int QueueTimeUsec;                    // 连接级（多 lane 时不可信，adapter 不该依赖它）
            public int[] LaneQueueTimeUsec = new int[8]; // 逐 lane 排队时长
            public int PendingUnreliableBytes;
            public int PendingReliableBytes;
            public int SentUnackedReliableBytes;
        }

        internal sealed class Message
        {
            public byte[] Data;
            public uint Connection;
            public int Lane;
            public int Flags;
            public long Number;
            // 计划 §8.5：SDK 侧的接收时间（本机单调微秒）。默认给一个固定值，用例可以按需改写。
            public long TimeReceivedUsec = 1000;
        }

        internal sealed class Sent
        {
            public uint Connection;
            public int Lane;
            public int Flags;
            public byte[] Data;
            public long Tag;
        }

        /// <summary>native 侧的一条连接登记：句柄 + 当初登记时它携带的 token。</summary>
        /// <remarks>S3-02：真 bridge 的登记表从"只存句柄"改成"句柄 + 归属 token"，拆除时按 token
        /// 分类。假件照抄这份登记，否则 `EgmNet_CloseContext` 的归属分支根本没法被测到。</remarks>
        internal sealed class Registration
        {
            public uint Handle;
            public ulong Token;
        }

        /// <summary>`EgmNet_SendMessages` 单条发送的脚本化结果。</summary>
        /// <remarks>负值一律是 SDK 的 -EResult；枚举名照抄 SDK 头（steamclientpublic.h 的 EResult）里的常量名，
        /// 数值与头文件一致，避免"假件自定义错误值自证"（细则 §7.1）。</remarks>
        internal enum SendOutcome
        {
            /// 运行时取走消息：messageNumber > 0、queued = 1。
            Queued = 0,
            /// 同连接上前一条失败：messageNumber = 0、attempted = 0。
            NotAttempted = 1,
            /// 未列入映射表的负 EResult（-k_EResultFail = -2），bridge（deleteFailedMessages = 0）自己释放。
            FailedReleased = 2,
            /// 同上但 bridge 没有释放：这是所有权异常，adapter 必须记账。
            FailedLeaked = 3,
            /// 发送队列已满：-k_EResultLimitExceeded = -25，bridge 自己释放。
            LimitExceeded = 4,
            /// NoDelay 的不可靠消息被丢弃：-k_EResultIgnored = -41，bridge 自己释放。
            Ignored = 5,
            /// 连接已结束：-k_EResultNoConnection = -3。
            NoConnection = 6,
            /// 连接状态不合法：-k_EResultInvalidState = -11。
            InvalidState = 7,
            /// 参数不合法（句柄不合法/单条过大）：-k_EResultInvalidParam = -8。
            InvalidParam = 8,
            /// 单条返回 0 且 attempted = 0：entryCount = 1 时这是契约异常。
            ZeroResult = 9,
        }

        internal readonly EgmNetExports Exports = new EgmNetExports();

        private readonly List<Conn> connections = new List<Conn>();
        private readonly Dictionary<uint, Conn> byHandle = new Dictionary<uint, Conn>();
        // S3-02：native 侧的连接登记（句柄 + 归属 token），与"运行时对象表"是两回事 ——
        // 对象还在不代表登记还在，反之亦然。拆除/关闭要按登记里的 token 分类。
        private readonly List<Registration> registry = new List<Registration>();
        private readonly Dictionary<uint, Queue<Message>> inbox = new Dictionary<uint, Queue<Message>>();
        private readonly Dictionary<uint, long> listenerTags = new Dictionary<uint, long>();
        private readonly List<uint> pollGroups = new List<uint>();
        private readonly List<EgmNetEvent> events = new List<EgmNetEvent>();
        private readonly List<Sent> sent = new List<Sent>();

        private uint nextListener = 900;
        private uint nextConnection = 1000;
        private uint nextPollGroup = 700;
        private ulong eventSequence;

        // R03：native 的连接 token 分配器（模块级、跨 context 重开不复用；只前进、失败也消耗）。
        internal ulong NextConnectionToken = 1;
        // R09 要用的"SDK 当前时钟"（本机微秒）——R03 先把导出补上，时钟换算留给 R09。
        internal long LocalTimestampUsec = 1000;
        private long lastMessageNumber;
        private int eventHead;

        // ---------------------------------------------------------------- 观察点

        internal ulong ExpectedToken = Token;
        // 事件自带 token（用于「陈旧 token 的事件必须被丢弃」用例）；默认与 ExpectedToken 同值。
        internal ulong EventToken = Token;
        internal int ListenCalls, ConnectCalls, AcceptCalls, SendCalls, ReceiveCalls, DrainCalls;
        internal int CloseConnectionCalls, CloseListenCalls, CreatePollGroupCalls, DestroyPollGroupCalls, MessageCountersCalls;
        internal int GetConnectionInfoCalls;
        // P4 §10.2/§13.1：实时读数的调用读数（用例据此证明"每连接 1Hz、不是每帧"）。
        internal int GetConnectionStatsCalls, StatsSizeRejections, StatsLanesRejections;
        internal uint LastStatsConnection;
        internal int LastStatsLanesRequested = -1;
        internal int UnsupportedCalls, TokenMismatchCalls;
        internal int InitRelayCalls;
        // relay / authentication 预热读数（与真 bridge 同口径：只上报，不当失败）。
        internal int RelayAvailability = 2;
        internal int AuthenticationAvailability = 3;
        internal int MaxEventsSeen, LastEntryCount, LastEntriesCapacity, LastDeleteFailedMessages = -1, LastAllocateMode = -1;
        // R01 见证用读数：默认（未初始化）槽位必须被拒，初始化后必须通过。
        internal int LastDrainMaxEvents = -1;
        internal uint LastDrainOfferedStructSize;
        internal int DrainSizeRejections;
        internal bool LastEntriesPointerNull = true;
        internal int LastLaneCount = -1, LastPollGroupInLanes = -1, LastVirtualPort = -1, LastSlotCount = -1;
        internal ulong LastRemoteSteamId, LastConnectionTag, LastListenerTag;
        internal int[] LastPriorities;
        internal ushort[] LastWeights;
        internal uint LastAcceptConnection, LastCloseListenHandle, LastDestroyPollGroup;

        // R03/R04 读数：token 分配、入站认领、checked close、SDK 当前时钟。
        internal int AllocateTokenCalls, ClaimCalls, CloseCheckedCalls, GetLocalTimestampCalls;
        // V05 第 1 条：把"关闭走到哪个导出"分开计数。`CloseConnectionCalls` 的口径是
        // "到达 native 的关闭次数"（checked 也会 ++），单看它无法证明 adapter **没有**回退到
        // 裸 `EgmNet_CloseConnection`；这个计数只在裸导出的入口自增。
        internal int UncheckedCloseCalls;
        internal ulong LastAllocatedToken;
        internal uint LastClaimConnection, LastClaimListener;
        internal long LastClaimExpectedListenerTag = long.MinValue;
        internal ulong LastClaimExpectedSteamId;
        internal ulong LastCheckedExpectedToken;
        internal int LastClaimFailure;

        // S3-02 读数：`EgmNet_CloseContext` 的四种结局分开计数（与真 bridge 的
        // connections{Gone,Mismatched,Closed,CloseFailed}ByContext 同口径）。
        internal int CloseContextCalls;
        internal int CloseContextGone;          // 对象已经不在运行时里：只摘登记
        internal int CloseContextMismatched;    // 句柄已复用：摘登记，绝不关
        internal int CloseContextClosed;        // 归属验证通过并真的关掉
        internal int CloseContextCloseFailed;   // 关闭被运行时拒绝：登记保留，可重试
        /// <summary>让下一次 `EgmNet_CloseContext` 里的每条 close 都失败（用来钉住"登记保留"分支）。</summary>
        internal bool Script_CloseContextCloseFails;

        // 消息账（与真 bridge 的 EgmNet_GetMessageCounters 同口径）
        internal long MessagesAllocated, MessagesHandedToRuntime, MessagesKeptBack, MessagesReleasedByBridge;
        internal long LiveBuffers, DoubleFreeDetected;

        // V03：managed 是否读过 native 的上下文状态（`EgmNet_GetContextStatus` 携带 native 的
        // `droppedEvents`）。读数为 0 表示这条路径在产品里不可达，V03 的范围声明据此成立。
        internal int ContextStatusCalls;

        // 脚本钩子
        internal string FailExport = "";
        internal int FailExportCode = (int)EgmNetResult.EGMT_ERR_INTERNAL;
        internal SendOutcome Script_Send = SendOutcome.Queued;
        internal bool Script_ReceiveOwnershipMismatch;
        internal bool Script_TruncateNext;

        internal FakeBridge()
        {
            Exports.EgmNet_GetAbiLayout = delegate(ref EgmNetAbiLayout layout) { return Unsupported("EgmNet_GetAbiLayout"); };
            Exports.EgmNet_ProbeCapabilities = delegate(ref EgmNetProbeInput input, ref EgmNetProbeResult result) { return Unsupported("EgmNet_ProbeCapabilities"); };
            Exports.EgmNet_GetDtoLayout = delegate(ref EgmNetDtoLayout layout) { return Unsupported("EgmNet_GetDtoLayout"); };
            Exports.EgmNet_OpenContext = delegate(ref EgmNetContextConfig config, ref EgmNetContextInfo info) { return Unsupported("EgmNet_OpenContext"); };
            Exports.EgmNet_CloseContext = new EgmNet_CloseContextDelegate(CloseContext);
            Exports.EgmNet_DrainEvents = new EgmNet_DrainEventsDelegate(DrainEvents);
            Exports.EgmNet_GetContextStatus = delegate(ref EgmNetContextStatus status) { ++ContextStatusCalls; return Unsupported("EgmNet_GetContextStatus"); };
            Exports.EgmNet_InitRelay = new EgmNet_InitRelayDelegate(InitRelay);
            Exports.EgmNet_CreateSocketPair = delegate(ref EgmNetSocketPairRequest request, ref EgmNetSocketPairResult result) { return Unsupported("EgmNet_CreateSocketPair"); };
            Exports.EgmNet_GetConnectionState = delegate(ulong token, uint connection, ref EgmNetConnectionState state) { return Unsupported("EgmNet_GetConnectionState"); };
            Exports.EgmNet_CloseConnection = new EgmNet_CloseConnectionDelegate(CloseConnection);
            Exports.EgmNet_SendMessages = new EgmNet_SendMessagesDelegate(SendMessages);
            Exports.EgmNet_ReceiveMessages = new EgmNet_ReceiveMessagesDelegate(ReceiveMessages);
            Exports.EgmNet_CreatePollGroup = new EgmNet_CreatePollGroupDelegate(CreatePollGroup);
            Exports.EgmNet_DestroyPollGroup = new EgmNet_DestroyPollGroupDelegate(DestroyPollGroup);
            Exports.EgmNet_SetConnectionPollGroup = delegate(ulong token, uint connection, uint pollGroup) { return Unsupported("EgmNet_SetConnectionPollGroup"); };
            Exports.EgmNet_GetConnectionStats = new EgmNet_GetConnectionStatsDelegate(GetConnectionStats);
            Exports.EgmNet_GetMessageCounters = new EgmNet_GetMessageCountersDelegate(GetMessageCounters);
            Exports.EgmNet_CreateListenSocketP2P = new EgmNet_CreateListenSocketP2PDelegate(CreateListenSocketP2P);
            Exports.EgmNet_CloseListenSocket = new EgmNet_CloseListenSocketDelegate(CloseListenSocket);
            Exports.EgmNet_ConnectP2P = new EgmNet_ConnectP2PDelegate(ConnectP2P);
            Exports.EgmNet_AcceptConnection = new EgmNet_AcceptConnectionDelegate(AcceptConnection);
            Exports.EgmNet_GetConnectionInfo = new EgmNet_GetConnectionInfoDelegate(GetConnectionInfo);
            // R03/R04：连接 token、入站认领、checked close、SDK 当前时钟。
            Exports.EgmNet_AllocateConnectionToken = new EgmNet_AllocateConnectionTokenDelegate(AllocateConnectionToken);
            Exports.EgmNet_ClaimIncomingConnection = new EgmNet_ClaimIncomingConnectionDelegate(ClaimIncomingConnection);
            Exports.EgmNet_CloseConnectionChecked = new EgmNet_CloseConnectionCheckedDelegate(CloseConnectionChecked);
            Exports.EgmNet_GetLocalTimestamp = new EgmNet_GetLocalTimestampDelegate(GetLocalTimestamp);
        }

        private int Unsupported(string name)
        {
            UnsupportedCalls++;
            throw new NotSupportedException("the adapter called " + name + ", which this fake does not implement");
        }

        private bool WrongToken(ulong token)
        {
            if (token == ExpectedToken) return false;
            TokenMismatchCalls++;
            return true;
        }

        // S3-02：native 侧登记。按句柄去重（与真 bridge 一样，认领 + 入站的重复登记是幂等的），
        // 已存在项只在旧 token 为空、新 token 非空时**升级** —— 绝不把后来出现的另一个 token 覆盖上去。
        private void Track(uint handle, ulong token)
        {
            for (int i = 0; i < registry.Count; ++i)
            {
                if (registry[i].Handle != handle) continue;
                if (registry[i].Token == 0UL && token != 0UL) registry[i].Token = token;
                return;
            }
            Registration entry = new Registration();
            entry.Handle = handle;
            entry.Token = token;
            registry.Add(entry);
        }

        private void Untrack(uint handle)
        {
            for (int i = 0; i < registry.Count; ++i)
            {
                if (registry[i].Handle != handle) continue;
                registry.RemoveAt(i);
                return;
            }
        }

        // S3-02：checked close 的失配分支只摘"确实是自己登记的那条"，别人的登记原样保留。
        private bool UntrackIfOwned(uint handle, ulong token)
        {
            for (int i = 0; i < registry.Count; ++i)
            {
                if (registry[i].Handle != handle) continue;
                if (registry[i].Token != 0UL && registry[i].Token != token) return false;
                registry.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>用例用：直接造一条"native 侧已登记"的连接（不经过连接流程）。</summary>
        /// <remarks>让用例能独立构造"登记还在 / 对象已变 / 对象已消失"三种拆除场面，而不必先把
        /// 整条连接流程跑一遍。</remarks>
        internal Conn SeedTrackedConnection(ulong token)
        {
            Conn conn = new Conn();
            conn.Handle = ++nextConnection;
            conn.State = Net.Connected;
            conn.UserData = (long)token;
            connections.Add(conn);
            byHandle[conn.Handle] = conn;
            Track(conn.Handle, token);
            return conn;
        }

        /// <summary>登记表当前条数（用例断言"登记被摘掉/保留"）。</summary>
        internal int RegistryCount { get { return registry.Count; } }

        /// <summary>某句柄是否还在 native 侧登记里。</summary>
        internal bool IsTracked(uint handle)
        {
            for (int i = 0; i < registry.Count; ++i) if (registry[i].Handle == handle) return true;
            return false;
        }

        private int MaybeFail(string export)
        {
            if (FailExport.Length == 0 || FailExport != export) return (int)EgmNetResult.EGMT_OK;
            FailExport = "";
            return FailExportCode;
        }

        // relay / authentication 预热（计划 6.1 第 3 步）：副作用只在进程内发起一次，
        // 两个读数只上报、不当失败；陈旧 token 必须显式拒绝。
        private int InitRelay(ulong token, ref int relay, ref int authentication)
        {
            InitRelayCalls++;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_InitRelay");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;
            relay = RelayAvailability;
            authentication = AuthenticationAvailability;
            return (int)EgmNetResult.EGMT_OK;
        }

        // ---------------------------------------------------------------- 脚本化输入

        /// <summary>造一条入站连接：Connecting + 归属某个 listen socket，并排队通知。</summary>
        internal Conn OfferIncoming(uint listenSocket, ulong steamId)
        {
            Conn conn = new Conn();
            conn.Handle = ++nextConnection;
            conn.State = Net.Connecting;
            conn.SteamId = steamId;
            conn.ListenSocket = listenSocket;
            conn.UserData = ListenerTag(listenSocket);
            connections.Add(conn);
            byHandle[conn.Handle] = conn;
            QueueState(conn.Handle, Net.None, Net.Connecting, 0, steamId, listenSocket, conn.UserData, "");
            return conn;
        }

        /// <summary>把连接推进到 Connected 并排队通知（accept 本身不会合成 Connected）。</summary>
        internal void MakeConnected(Conn conn)
        {
            int old = conn.State;
            conn.State = Net.Connected;
            QueueState(conn.Handle, old, Net.Connected, 0, conn.SteamId, conn.ListenSocket, conn.UserData, "");
        }

        internal void MakeClosedByPeer(Conn conn, int endReason, string endDebug)
        {
            int old = conn.State;
            conn.State = Net.ClosedByPeer;
            conn.EndReason = endReason;
            conn.EndDebug = endDebug;
            QueueState(conn.Handle, old, Net.ClosedByPeer, endReason, conn.SteamId, conn.ListenSocket, conn.UserData, endDebug);
        }

        internal void MakeProblem(Conn conn, int endReason, string endDebug)
        {
            int old = conn.State;
            conn.State = Net.ProblemDetectedLocally;
            conn.EndReason = endReason;
            conn.EndDebug = endDebug;
            QueueState(conn.Handle, old, Net.ProblemDetectedLocally, endReason, conn.SteamId, conn.ListenSocket, conn.UserData, endDebug);
        }

        internal void QueueState(uint connection, int oldState, int newState, int endReason, ulong steamId, uint listenSocket, long userData, string endDebug)
        {
            EgmNetEvent item = new EgmNetEvent();
            item.structSize = (uint)Marshal.SizeOf(typeof(EgmNetEvent));
            item.eventType = (int)EgmNetEventType.EGMT_EVENT_CONNECTION_STATUS_CHANGED;
            item.contextToken = EventToken;
            item.sequence = ++eventSequence;
            item.connectionHandle = connection;
            item.oldState = oldState;
            item.newState = newState;
            item.endReason = endReason;
            item.remoteIdentityType = steamId == 0 ? 0 : 16;   // k_ESteamNetworkingIdentityType_SteamID
            item.reserved0 = 0;
            item.listenSocket = listenSocket;
            item.remoteSteamId = steamId;
            item.userData = userData;
            item.queuedAtMs = 0;
            item.endDebugTruncated = 0;
            item.endDebug = EndDebugBytes(endDebug);
            events.Add(item);
        }

        // 排一条 eventType 不是 CONNECTION_STATUS_CHANGED 的事件：adapter 必须静默忽略它，
        // 既不计数也不建连接记录（A07 用例）。
        internal void QueueRawEvent(int eventType, uint connection, int oldState, int newState)
        {
            EgmNetEvent item = new EgmNetEvent();
            item.structSize = (uint)Marshal.SizeOf(typeof(EgmNetEvent));
            item.eventType = eventType;
            item.contextToken = EventToken;
            item.sequence = ++eventSequence;
            item.connectionHandle = connection;
            item.oldState = oldState;
            item.newState = newState;
            item.endDebug = EndDebugBytes("");
            events.Add(item);
        }

        // 用例要在 ConnectP2P 之后拿到刚创建的连接（adapter 只回 PeerHandle，不给原生句柄）。
        internal Conn LastConnection()
        {
            return connections.Count == 0 ? null : connections[connections.Count - 1];
        }

        // adapter 不暴露它自己开的 listener / poll group 句柄，用例要用它们做脚本化输入。
        internal uint LastListener() { return nextListener; }
        internal uint LastPollGroup() { return nextPollGroup; }

        internal Conn Find(uint handle)
        {
            Conn conn;
            return byHandle.TryGetValue(handle, out conn) ? conn : null;
        }

        // listener 标记是 int64 的 ConnectionUserData：adapter 用负数空间（计划 §6.2），夹具必须
        // 原样搬运，不能在 32 位里截断（截断会把 -2 变成 4294967294）。
        internal long ListenerTag(uint listener)
        {
            long tag;
            return listenerTags.TryGetValue(listener, out tag) ? tag : 0;
        }

        internal int EventCount { get { return events.Count - eventHead; } }
        internal int PendingEvents { get { return events.Count - eventHead; } }
        internal int SentCount { get { return sent.Count; } }
        internal Sent SentAt(int index) { return sent[index]; }
        internal int OpenConnections { get { return connections.Count; } }
        internal Conn ConnectionAt(int index) { return connections[index]; }
        internal int PollGroupCount { get { return pollGroups.Count; } }
        internal bool HasPollGroup(uint handle) { return pollGroups.Contains(handle); }
        internal int ListenerCount { get { return listenerTags.Count; } }
        internal bool HasListener(uint handle) { return listenerTags.ContainsKey(handle); }

        /// <summary>往某个 poll group 的待收队列里放一条消息。</summary>
        internal void PushMessage(uint pollGroup, uint connection, byte[] data, int lane, int flags)
        {
            PushMessage(pollGroup, connection, data, lane, flags, 1000L);
        }

        /// <summary>同上，但显式指定 SDK 接收时间（微秒），用于核对 §8.5 的时间戳换算。</summary>
        internal void PushMessage(uint pollGroup, uint connection, byte[] data, int lane, int flags, long usec)
        {
            Queue<Message> queue;
            if (!inbox.TryGetValue(pollGroup, out queue))
            {
                queue = new Queue<Message>();
                inbox[pollGroup] = queue;
            }
            Message message = new Message();
            message.Data = data;
            message.Connection = connection;
            message.Lane = lane;
            message.Flags = flags;
            message.Number = ++lastMessageNumber;
            message.TimeReceivedUsec = usec;
            queue.Enqueue(message);
        }

        internal static byte[] EndDebugBytes(string text)
        {
            byte[] buffer = new byte[128];
            if (text == null) return buffer;
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int count = bytes.Length < buffer.Length - 1 ? bytes.Length : buffer.Length - 1;
            Array.Copy(bytes, buffer, count);
            return buffer;
        }

        internal static byte[] Payload(int size, byte seed)
        {
            byte[] bytes = new byte[size];
            for (int i = 0; i < size; i++) bytes[i] = (byte)((i + seed) % 251 + 1);
            return bytes;
        }

        // ---------------------------------------------------------------- 导出实现

        private int CreatePollGroup(ulong token, ref uint outPollGroup)
        {
            CreatePollGroupCalls++;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_CreatePollGroup");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;
            outPollGroup = ++nextPollGroup;
            pollGroups.Add(outPollGroup);
            return (int)EgmNetResult.EGMT_OK;
        }

        private int DestroyPollGroup(ulong token, uint pollGroup)
        {
            DestroyPollGroupCalls++;
            LastDestroyPollGroup = pollGroup;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            pollGroups.Remove(pollGroup);
            inbox.Remove(pollGroup);
            return (int)EgmNetResult.EGMT_OK;
        }

        private int CreateListenSocketP2P(ref EgmNetListenRequest request, ref EgmNetListenResult result)
        {
            ListenCalls++;
            LastVirtualPort = request.virtualPort;
            LastListenerTag = (ulong)request.listenerTag;
            if (WrongToken(request.contextToken)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_CreateListenSocketP2P");
            if (failure != (int)EgmNetResult.EGMT_OK)
            {
                result.nativeResult = failure;
                result.failureStage = (int)EgmNetFailureStage.EGMT_STAGE_LISTEN_SOCKET;
                result.detail = DetailBytes("create listen socket failed");
                return failure;
            }
            uint listener = ++nextListener;
            listenerTags[listener] = request.listenerTag;
            result.structSize = (uint)Marshal.SizeOf(typeof(EgmNetListenResult));
            result.nativeResult = (int)EgmNetResult.EGMT_OK;
            result.contextToken = request.contextToken;
            result.listener = listener;
            result.virtualPort = request.virtualPort;
            result.userDataApplied = 1;
            result.failureStage = (int)EgmNetFailureStage.EGMT_STAGE_NONE;
            result.detail = DetailBytes("");
            return (int)EgmNetResult.EGMT_OK;
        }

        private int CloseListenSocket(ulong token, uint listener)
        {
            CloseListenCalls++;
            LastCloseListenHandle = listener;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_CloseListenSocket");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;
            listenerTags.Remove(listener);
            return (int)EgmNetResult.EGMT_OK;
        }

        private int ConnectP2P(ref EgmNetConnectRequest request, ref EgmNetConnectResult result)
        {
            ConnectCalls++;
            LastRemoteSteamId = request.remoteSteamId;
            LastVirtualPort = request.virtualPort;
            LastConnectionTag = (ulong)request.connectionTag;
            LastLaneCount = request.lanes.laneCount;
            LastPollGroupInLanes = request.lanes.pollGroup;
            LastPriorities = Copy(request.lanes.lanePriorities);
            LastWeights = Copy(request.lanes.laneWeights);
            if (WrongToken(request.contextToken)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_ConnectP2P");
            if (failure != (int)EgmNetResult.EGMT_OK)
            {
                result.nativeResult = failure;
                result.failureStage = (int)EgmNetFailureStage.EGMT_STAGE_CONNECT;
                result.detail = DetailBytes("connect failed");
                return failure;
            }
            Conn conn = new Conn();
            conn.Handle = ++nextConnection;
            conn.State = Net.Connecting;
            conn.SteamId = request.remoteSteamId;
            conn.ListenSocket = 0;
            conn.UserData = request.connectionTag;
            // L01：连接按请求里声明的 lane 数配置，之后 `GetConnectionRealTimeStatus` 只认这个数。
            conn.Lanes = request.lanes.laneCount;
            connections.Add(conn);
            byHandle[conn.Handle] = conn;
            Track(conn.Handle, (ulong)request.connectionTag);
            result.structSize = (uint)Marshal.SizeOf(typeof(EgmNetConnectResult));
            result.nativeResult = (int)EgmNetResult.EGMT_OK;
            result.contextToken = request.contextToken;
            result.connection = conn.Handle;
            result.lanesRequested = request.lanes.laneCount;
            result.lanesConfigured = 1;
            result.lanesResult = 1;
            result.assignedToPollGroup = request.lanes.pollGroup != 0 ? 1 : 0;
            result.userDataApplied = 1;
            result.failureStage = (int)EgmNetFailureStage.EGMT_STAGE_NONE;
            result.detail = DetailBytes("");
            return (int)EgmNetResult.EGMT_OK;
        }

        private int AcceptConnection(ref EgmNetAcceptRequest request, ref EgmNetAcceptResult result)
        {
            AcceptCalls++;
            LastAcceptConnection = request.connection;
            LastLaneCount = request.lanes.laneCount;
            LastPollGroupInLanes = request.lanes.pollGroup;
            LastPriorities = Copy(request.lanes.lanePriorities);
            LastWeights = Copy(request.lanes.laneWeights);
            if (WrongToken(request.contextToken)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_AcceptConnection");
            Conn conn = Find(request.connection);
            if (failure == (int)EgmNetResult.EGMT_OK && conn == null)
            {
                result.nativeResult = (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
                result.accepted = 0;
                result.failureStage = (int)EgmNetFailureStage.EGMT_STAGE_ACCEPT;
                result.detail = DetailBytes("no such connection");
                return (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
            }
            if (failure == (int)EgmNetResult.EGMT_OK && conn.State != Net.Connecting)
            {
                result.nativeResult = (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
                result.accepted = 0;
                result.failureStage = (int)EgmNetFailureStage.EGMT_STAGE_ACCEPT;
                result.detail = DetailBytes("connection is not in the Connecting state");
                return (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
            }
            if (failure == (int)EgmNetResult.EGMT_OK)
            {
                // 刻意不动状态：accept 成功不等于 Connected（与真 bridge 一致）。
                conn.Accepted = true;
                // L01：接受时的请求同样声明配置的 lane 数（后续实时统计只认这个数）。
                conn.Lanes = request.lanes.laneCount;
                // 真 bridge 的接受登记用"这条请求里实际写入的 token 来源"（对象上已有的 user data）。
                Track(conn.Handle, (ulong)conn.UserData);
            }
            result.structSize = (uint)Marshal.SizeOf(typeof(EgmNetAcceptResult));
            result.nativeResult = failure == (int)EgmNetResult.EGMT_OK ? (int)EgmNetResult.EGMT_OK : failure;
            result.contextToken = request.contextToken;
            result.connection = request.connection;
            result.accepted = failure == (int)EgmNetResult.EGMT_OK ? 1 : 0;
            result.acceptResult = failure == (int)EgmNetResult.EGMT_OK ? 1 : 0;
            result.lanesConfigured = failure == (int)EgmNetResult.EGMT_OK ? 1 : 0;
            result.lanesResult = 1;
            result.assignedToPollGroup = request.lanes.pollGroup != 0 ? 1 : 0;
            result.failureStage = failure == (int)EgmNetResult.EGMT_OK ? (int)EgmNetFailureStage.EGMT_STAGE_NONE : (int)EgmNetFailureStage.EGMT_STAGE_ACCEPT;
            result.detail = DetailBytes(failure == (int)EgmNetResult.EGMT_OK ? "" : "accept failed");
            return failure;
        }

        // 脚本钩子：让连接在 native 侧**无声消失**（没有任何回调）。用来构造"记录还在、对象没了"的场面：
        // adapter 必须靠有界对账发现它、摘掉记录、仍然走一次 checked close，并清掉该 peer 的暂存包
        // （细则 §4.3 "Gone" 分支 / §5.2）。
        internal void VanishConnection(uint handle)
        {
            Conn conn;
            if (!byHandle.TryGetValue(handle, out conn)) return;
            byHandle.Remove(handle);
            connections.Remove(conn);

            foreach (KeyValuePair<uint, Queue<Message>> pair in inbox)
            {
                if (pair.Value.Count == 0) continue;
                int count = pair.Value.Count;
                for (int i = 0; i < count; ++i)
                {
                    Message message = pair.Value.Dequeue();
                    if (message.Connection != handle) pair.Value.Enqueue(message);
                }
            }
        }

        // 脚本钩子：把一条连接的**当前**状态改掉但不排队任何事件 —— 用来构造"回调带着过期快照、
        // 对象其实已经变了"的场面（计划 §7.2 要求 adapter 按当前对象判断，而不是按回调）。
        internal void SetStateSilently(uint handle, int state, int endReason, string endDebug)
        {
            Conn conn;
            if (!byHandle.TryGetValue(handle, out conn)) return;
            conn.State = state;
            conn.EndReason = endReason;
            conn.EndDebug = endDebug;
        }

        // 脚本钩子：造一条入站连接，但把它的 user data 写成任意值（构造"句柄属于别的 listener 的连接"）。
        internal Conn OfferIncomingWithUserData(uint listenSocket, ulong steamId, long userData)
        {
            Conn conn = OfferIncoming(listenSocket, steamId);
            conn.UserData = userData;
            return conn;
        }

        // 脚本钩子：造一条入站连接，但让**已排队的那条回调**带上另一个 SteamID —— 运行时的对象仍是
        // liveSteamId，回调快照是过期的（构造"快照与当前对象不一致"，计划 §7.2 第 5 条）。
        internal Conn OfferIncomingStale(uint listenSocket, ulong liveSteamId, ulong snapshotSteamId)
        {
            Conn conn = OfferIncoming(listenSocket, liveSteamId);
            for (int i = events.Count - 1; i >= 0; --i)
            {
                if (events[i].connectionHandle != conn.Handle) continue;
                EgmNetEvent stale = events[i];
                stale.remoteSteamId = snapshotSteamId;
                stale.remoteIdentityType = snapshotSteamId == 0 ? 0 : 16;
                events[i] = stale;
                break;
            }
            return conn;
        }

        // 脚本钩子：造一条入站连接，但让**已排队的那条回调**不带 user data（对象上仍是 listenerTag）——
        // 构造"user data 还没设置时回调就已经排队"的场面（方案 §7.2 第 5 条 / T05）。认领必须看当前对象，
        // 而不是让这条快照把连接判死。
        internal Conn OfferIncomingWithoutUserData(uint listenSocket, ulong steamId)
        {
            Conn conn = OfferIncoming(listenSocket, steamId);
            for (int i = events.Count - 1; i >= 0; --i)
            {
                if (events[i].connectionHandle != conn.Handle) continue;
                EgmNetEvent stale = events[i];
                stale.userData = 0;
                events[i] = stale;
                break;
            }
            return conn;
        }

        // 当前对象查询（计划 §7.2）：回调快照可能过期/重排，adapter 要按这里返回的**现在**作判断。
        // R03：模块级 token 分配（与真 bridge 同契约：正数、只前进、失败也消耗、跨 context 不复用）。
        private int AllocateConnectionToken(ulong token, ref ulong outToken)
        {
            AllocateTokenCalls++;
            outToken = 0;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_AllocateConnectionToken");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;
            if (NextConnectionToken >= 0x7ffffffffffffffeUL) return (int)EgmNetResult.EGMT_ERR_TOKEN_EXHAUSTED;
            outToken = ++NextConnectionToken;
            LastAllocatedToken = outToken;
            return (int)EgmNetResult.EGMT_OK;
        }

        // R03：认领入站连接 —— 真 bridge 在这里把 ConnectionUserData 从 listener tag 换成连接 token。
        // 假件必须照抄两件 SDK 语义：①归属证明（listener / tag / Steam 身份 / 还在连接中）四件事全对才认领；
        // ②认领只影响**之后**的回调，已经排队的那条回调保留入队时的 listener tag。
        private int ClaimIncomingConnection(ulong token, uint connection, uint listener, long expectedListenerTag,
            ulong expectedSteamId, ref ulong outToken)
        {
            ClaimCalls++;
            outToken = 0;
            LastClaimConnection = connection;
            LastClaimListener = listener;
            LastClaimExpectedListenerTag = expectedListenerTag;
            LastClaimExpectedSteamId = expectedSteamId;
            LastClaimFailure = (int)EgmNetResult.EGMT_OK;

            if (WrongToken(token)) return RecordClaimFailure((int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN);
            int failure = MaybeFail("EgmNet_ClaimIncomingConnection");
            if (failure != (int)EgmNetResult.EGMT_OK) return RecordClaimFailure(failure);
            if (connection == 0 || listener == 0 || expectedListenerTag >= -1 || expectedSteamId == 0)
                return RecordClaimFailure((int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT);

            Conn conn = Find(connection);
            if (conn == null) return RecordClaimFailure((int)EgmNetResult.EGMT_ERR_CONNECTION_MISMATCH);
            if (conn.ListenSocket != listener || conn.UserData != expectedListenerTag ||
                conn.SteamId != expectedSteamId ||
                (conn.State != Net.Connecting && conn.State != Net.FindingRoute))
                return RecordClaimFailure((int)EgmNetResult.EGMT_ERR_CONNECTION_MISMATCH);

            if (NextConnectionToken >= 0x7ffffffffffffffeUL)
                return RecordClaimFailure((int)EgmNetResult.EGMT_ERR_TOKEN_EXHAUSTED);
            outToken = ++NextConnectionToken;
            LastAllocatedToken = outToken;
            conn.UserData = (long)outToken;
            Track(conn.Handle, outToken);
            return (int)EgmNetResult.EGMT_OK;
        }

        private int RecordClaimFailure(int result)
        {
            LastClaimFailure = result;
            return result;
        }

        // R04：checked close —— 先按 token 核对归属再关；对不上返回 -14，绝不误关别人的句柄。
        private int CloseConnectionChecked(ulong token, uint connection, ulong expectedToken, int endReason, int enableLinger)
        {
            CloseCheckedCalls++;
            LastCheckedExpectedToken = expectedToken;
            if (connection == 0 || expectedToken == 0 || expectedToken > 0x7ffffffffffffffeUL)
                return (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_CloseConnectionChecked");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;

            Conn conn = Find(connection);
            // 对象已经不在运行时里：与真 bridge 同口径（cpp:3887-3890）——视为已经关掉（返回 OK，
            // 不报 -14），但**摘掉自己那条登记**，"陈旧句柄不许一直留在登记表里"。
            if (conn == null)
            {
                Untrack(connection);
                return (int)EgmNetResult.EGMT_OK;
            }
            if (conn.UserData != (long)expectedToken)
            {
                // S3-02：真 bridge 在这个分支先按 token 摘掉**自己的**登记再报失配（只摘、不关）。
                UntrackIfOwned(connection, expectedToken);
                return (int)EgmNetResult.EGMT_ERR_CONNECTION_MISMATCH;
            }
            ApplyClose(conn, endReason, enableLinger);
            return (int)EgmNetResult.EGMT_OK;
        }

        // S3-02：`EgmNet_CloseContext` 的忠实假实现。真 bridge 的拆除循环按**登记里的归属 token**
        // 对每条登记分类，而不是无脑关掉句柄当前指向的对象 —— 句柄会被 SDK 复用，无脑关会误杀别人的连接。
        // 四种结局分开计数，供用例对账：gone（对象已不在）/ mismatch（句柄已复用）/ closed / closeFailed。
        private int CloseContext(ulong token)
        {
            CloseContextCalls++;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_CloseContext");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;

            Registration[] snapshot = registry.ToArray();
            for (int i = 0; i < snapshot.Length; ++i)
            {
                Registration entry = snapshot[i];
                Conn conn = Find(entry.Handle);
                if (conn == null)
                {
                    // 对象已经不在运行时里：只摘登记，不发关闭。
                    CloseContextGone++;
                    Untrack(entry.Handle);
                    continue;
                }
                if (entry.Token != 0UL && conn.UserData != (long)entry.Token)
                {
                    // 句柄现在属于别人：摘掉旧登记，绝不关。
                    CloseContextMismatched++;
                    Untrack(entry.Handle);
                    continue;
                }
                if (Script_CloseContextCloseFails)
                {
                    // 运行时拒绝关闭：登记必须保留，之后的拆除还能重试（不永久泄漏自己登记过的对象）。
                    CloseContextCloseFailed++;
                    continue;
                }
                ApplyClose(conn, 1000 /* k_ESteamNetConnectionEnd_App_Generic */, 0);
                CloseContextClosed++;
            }
            return (int)EgmNetResult.EGMT_OK;
        }

        // R09 的一半前置：SDK 当前时钟（本机微秒）。假件读可注入字段，用例可以钉住锚点换算。
        private int GetLocalTimestamp(ulong token, ref long outUsec)
        {
            GetLocalTimestampCalls++;
            outUsec = 0;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_GetLocalTimestamp");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;
            outUsec = LocalTimestampUsec;
            return (int)EgmNetResult.EGMT_OK;
        }

        // P4 §10.2/§13.1：`EgmNet_GetConnectionStats` 的假件实现（真件是 SDK `GetConnectionRealTimeStatus`
        // 的直通）。脚本化字段默认"健康、零排队"，用例改 `Conn` 上的读数来构造慢端。
        // 与真 bridge 同口径：连接不在（exists = 0）与 realtime 失败（realtimeOk = 0）都是**合法读数**，
        // 不是调用失败；只有尺寸不足 / token 不符 / 脚本故障才回错误码。
        private int GetConnectionStats(ulong token, uint connection, ref EgmNetConnectionStats stats)
        {
            GetConnectionStatsCalls++;
            LastStatsConnection = connection;
            LastStatsLanesRequested = stats.lanesRequested;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_GetConnectionStats");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;
            if (stats.structSize < (uint)Marshal.SizeOf(typeof(EgmNetConnectionStats)))
            {
                StatsSizeRejections++;
                return (int)EgmNetResult.EGMT_ERR_BUFFER_TOO_SMALL;
            }

            if (stats.lanes == null || stats.lanes.Length < 8) stats.lanes = new EgmNetLaneStats[8];
            int capacity = stats.lanesRequested;
            if (capacity < 0) capacity = 0;
            if (capacity > stats.lanes.Length) capacity = stats.lanes.Length;
            stats.lanesRequested = capacity;   // 真 bridge 也把夹过的请求条数写回 DTO

            Conn conn = Find(connection);
            bool exists = conn != null && conn.StatsExists;
            stats.exists = exists ? 1 : 0;
            stats.realtimeOk = 0;
            stats.lanesReported = 0;
            // -k_EResultNoConnection = -3：拆除中的连接会以这个 EResult 回来（真件同样回填）。
            stats.nativeResult = -3;
            if (!exists) return (int)EgmNetResult.EGMT_OK;
            if (!conn.StatsRealtimeOk) return (int)EgmNetResult.EGMT_OK;
            if (capacity != conn.Lanes)
            {
                // k_EResultInvalidParam = 8：`nLanes` 与连接实际配置的 lane 数不等时 SDK 拒绝，
                // 而这一层失败**不是**调用失败 —— 真 bridge 同样只回填 realtimeOk/nativeResult。
                StatsLanesRejections++;
                stats.nativeResult = 8;
                return (int)EgmNetResult.EGMT_OK;
            }

            stats.realtimeOk = 1;
            stats.nativeResult = 0;
            int reported = capacity;
            for (int i = 0; i < reported; ++i)
            {
                stats.lanes[i].pendingUnreliable = 0;
                stats.lanes[i].pendingReliable = 0;
                stats.lanes[i].sentUnackedReliable = 0;
                stats.lanes[i].reserved0 = 0;
                stats.lanes[i].queueTimeUsec = conn.LaneQueueTimeUsec != null && i < conn.LaneQueueTimeUsec.Length
                    ? conn.LaneQueueTimeUsec[i]
                    : 0;
            }
            stats.lanesReported = reported;
            stats.pendingUnreliable = conn.PendingUnreliableBytes;
            stats.pendingReliable = conn.PendingReliableBytes;
            stats.sentUnackedReliable = conn.SentUnackedReliableBytes;
            stats.queueTimeUsec = conn.QueueTimeUsec;
            return (int)EgmNetResult.EGMT_OK;
        }

        private int GetConnectionInfo(ulong token, uint connection, ref EgmNetConnectionInfo info)
        {
            GetConnectionInfoCalls++;
            info.structSize = (uint)Marshal.SizeOf(typeof(EgmNetConnectionInfo));
            info.nativeResult = (int)EgmNetResult.EGMT_OK;
            info.contextToken = token;
            info.connection = connection;
            // V05 第 1 条：归属查询本身失败（阶段 3：native 错误）必须与"对端断开"区分开，
            // 所以这里也要能被脚本注入一次失败；字段先填好，让调用方即使看到错误码也有确定读数。
            int queryFailure = MaybeFail("EgmNet_GetConnectionInfo");
            if (queryFailure != (int)EgmNetResult.EGMT_OK) return queryFailure;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;

            Conn conn;
            if (!byHandle.TryGetValue(connection, out conn))
            {
                // 句柄已经不在运行时里：exists = 0 而不是失败（与真 bridge 同口径）。
                info.exists = 0;
                return (int)EgmNetResult.EGMT_OK;
            }

            info.exists = 1;
            info.state = conn.State;
            info.remoteIdentityType = conn.SteamId == 0 ? 0 : 16;   // k_ESteamNetworkingIdentityType_SteamID
            info.remoteIdentitySize = conn.SteamId == 0 ? 0 : 8;
            info.listenSocket = conn.ListenSocket;
            info.endReason = conn.EndReason;
            info.connectionUserData = conn.UserData;
            info.remoteSteamId = conn.SteamId;
            info.endDebug = EndDebugBytes(conn.EndDebug);
            info.description = DetailBytes("fake-connection");
            return (int)EgmNetResult.EGMT_OK;
        }

        private int CloseConnection(ulong token, uint connection, int endReason, int enableLinger)
        {
            UncheckedCloseCalls++;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            Conn conn = Find(connection);
            if (conn == null) return (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
            ApplyClose(conn, endReason, enableLinger);
            return (int)EgmNetResult.EGMT_OK;
        }

        // 一次"真的关掉"的公共落地：`EgmNet_CloseConnection` 与 `EgmNet_CloseConnectionChecked` 共用。
        // `CloseConnectionCalls` 的口径保持"到达 native 的关闭次数"——既有用例读的就是这个数。
        private void ApplyClose(Conn conn, int endReason, int enableLinger)
        {
            CloseConnectionCalls++;
            conn.CloseCalls++;
            conn.LastLinger = enableLinger;
            conn.EndReason = endReason;
            conn.State = Net.Dead;
            byHandle.Remove(conn.Handle);
            connections.Remove(conn);
            // 关掉对象的同时登记也消失（真 bridge 的两条关闭路径都在成功后摘登记）。
            Untrack(conn.Handle);
        }

        private int DrainEvents(ulong token, ref EgmNetEvent outEvents, int maxEvents, ref int outCount)
        {
            DrainCalls++;
            outCount = 0;
            if (WrongToken(token)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_DrainEvents");
            if (failure != (int)EgmNetResult.EGMT_OK) return failure;
            if (maxEvents > MaxEventsSeen) MaxEventsSeen = maxEvents;
            LastDrainMaxEvents = maxEvents;
            LastDrainOfferedStructSize = outEvents.structSize;
            // 与真 bridge 同一道闸（`etgm_steamnet_bridge.cpp` 的槽位校验）：调用方必须先把
            // 自己槽位的 structSize 写成该 DTO 的实际尺寸，否则在写入任何一条事件**之前**就被拒。
            // R01 的默认槽位见证（structSize=0 → -10）就是靠这道闸才有信号；真 bridge 会逐个
            // 检查 maxEvents 个槽位，假件只能看到一个 DTO，所以这里检查当前槽位。
            if (outEvents.structSize < (uint)EventSize)
            {
                DrainSizeRejections++;
                return (int)EgmNetResult.EGMT_ERR_BUFFER_TOO_SMALL;
            }
            if (maxEvents <= 0 || eventHead >= events.Count) return (int)EgmNetResult.EGMT_OK;
            // 每次一条：见文件头「一处刻意简化」。
            EgmNetEvent source = events[eventHead++];
            outEvents.structSize = source.structSize;
            outEvents.eventType = source.eventType;
            outEvents.contextToken = source.contextToken;
            outEvents.sequence = source.sequence;
            outEvents.connectionHandle = source.connectionHandle;
            outEvents.oldState = source.oldState;
            outEvents.newState = source.newState;
            outEvents.endReason = source.endReason;
            outEvents.remoteIdentityType = source.remoteIdentityType;
            outEvents.reserved0 = source.reserved0;
            outEvents.listenSocket = source.listenSocket;
            outEvents.remoteSteamId = source.remoteSteamId;
            outEvents.userData = source.userData;
            outEvents.queuedAtMs = source.queuedAtMs;
            outEvents.endDebugTruncated = source.endDebugTruncated;
            outEvents.reserved1 = source.reserved1;
            outEvents.endDebug = source.endDebug;
            outCount = 1;
            return (int)EgmNetResult.EGMT_OK;
        }

        private int GetMessageCounters(ref EgmNetMessageCounters counters)
        {
            MessageCountersCalls++;
            int failure = MaybeFail("EgmNet_GetMessageCounters");
            if (failure != (int)EgmNetResult.EGMT_OK)
            {
                counters.nativeResult = failure;
                return failure;
            }
            counters.structSize = (uint)Marshal.SizeOf(typeof(EgmNetMessageCounters));
            counters.nativeResult = (int)EgmNetResult.EGMT_OK;
            counters.contextOpen = 1;
            counters.messagesAllocated = (ulong)MessagesAllocated;
            counters.messagesHandedToRuntime = (ulong)MessagesHandedToRuntime;
            counters.messagesKeptBack = (ulong)MessagesKeptBack;
            counters.messagesReleasedByBridge = (ulong)MessagesReleasedByBridge;
            counters.doubleFreeDetected = (ulong)DoubleFreeDetected;
            counters.liveBuffers = (ulong)LiveBuffers;
            counters.detail = DetailBytes("fake");
            return (int)EgmNetResult.EGMT_OK;
        }

        private int SendMessages(ref EgmNetSendRequest request, ref EgmNetSendResult result)
        {
            SendCalls++;
            LastEntryCount = request.entryCount;
            LastEntriesCapacity = result.entriesCapacity;
            LastEntriesPointerNull = result.entries == IntPtr.Zero;
            LastDeleteFailedMessages = request.deleteFailedMessages;
            LastAllocateMode = request.allocateMode;
            result.structSize = (uint)Marshal.SizeOf(typeof(EgmNetSendResult));
            result.contextToken = request.contextToken;
            result.entriesOffered = request.entryCount;
            if (WrongToken(request.contextToken)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_SendMessages");
            if (failure != (int)EgmNetResult.EGMT_OK)
            {
                result.nativeResult = failure;
                result.detail = DetailBytes("send failed");
                return failure;
            }
            if (request.entryCount <= 0 || result.entries == IntPtr.Zero || result.entriesCapacity < request.entryCount)
            {
                result.nativeResult = (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
                result.detail = DetailBytes("entries pointer or capacity is wrong");
                return (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
            }
            EgmNetSendEntry entry = ReadEntry(request.entries, 1);
            Sent record = new Sent();
            record.Connection = entry.connection;
            record.Lane = entry.lane;
            record.Flags = entry.flags;
            record.Tag = entry.tag;
            record.Data = new byte[entry.size];
            if (entry.size > 0) Marshal.Copy(entry.data, record.Data, 0, entry.size);
            sent.Add(record);

            EgmNetSendResultEntry slot = new EgmNetSendResultEntry();
            slot.structSize = (uint)Marshal.SizeOf(typeof(EgmNetSendResultEntry));
            slot.tag = entry.tag;
            slot.allocated = 1;
            MessagesAllocated++;
            switch (Script_Send)
            {
                case SendOutcome.NotAttempted:
                    slot.messageNumberOrResult = 0;
                    slot.attempted = 0;
                    result.entriesNotAttempted = 1;
                    break;
                case SendOutcome.FailedReleased:
                    slot.messageNumberOrResult = -2;   // -k_EResultFail：未列入映射表的 EResult
                    slot.attempted = 1;
                    slot.keptBack = 1;
                    slot.releasedByBridge = 1;
                    MessagesKeptBack++;
                    MessagesReleasedByBridge++;
                    result.entriesFailed = 1;
                    result.keptBack = 1;
                    result.releasedByBridge = 1;
                    break;
                case SendOutcome.LimitExceeded:
                    slot.messageNumberOrResult = -25;  // -k_EResultLimitExceeded：队列已满
                    slot.attempted = 1;
                    slot.keptBack = 1;
                    slot.releasedByBridge = 1;
                    MessagesKeptBack++;
                    MessagesReleasedByBridge++;
                    result.entriesFailed = 1;
                    result.keptBack = 1;
                    result.releasedByBridge = 1;
                    break;
                case SendOutcome.Ignored:
                    slot.messageNumberOrResult = -41;  // -k_EResultIgnored：用了 NoDelay 且消息被丢弃
                    slot.attempted = 1;
                    slot.keptBack = 1;
                    slot.releasedByBridge = 1;
                    MessagesKeptBack++;
                    MessagesReleasedByBridge++;
                    result.entriesFailed = 1;
                    result.keptBack = 1;
                    result.releasedByBridge = 1;
                    break;
                case SendOutcome.NoConnection:
                    slot.messageNumberOrResult = -3;   // -k_EResultNoConnection
                    slot.attempted = 1;
                    slot.keptBack = 1;
                    slot.releasedByBridge = 1;
                    MessagesKeptBack++;
                    MessagesReleasedByBridge++;
                    result.entriesFailed = 1;
                    result.keptBack = 1;
                    result.releasedByBridge = 1;
                    break;
                case SendOutcome.InvalidState:
                    slot.messageNumberOrResult = -11;  // -k_EResultInvalidState
                    slot.attempted = 1;
                    slot.keptBack = 1;
                    slot.releasedByBridge = 1;
                    MessagesKeptBack++;
                    MessagesReleasedByBridge++;
                    result.entriesFailed = 1;
                    result.keptBack = 1;
                    result.releasedByBridge = 1;
                    break;
                case SendOutcome.InvalidParam:
                    slot.messageNumberOrResult = -8;   // -k_EResultInvalidParam
                    slot.attempted = 1;
                    slot.keptBack = 1;
                    slot.releasedByBridge = 1;
                    MessagesKeptBack++;
                    MessagesReleasedByBridge++;
                    result.entriesFailed = 1;
                    result.keptBack = 1;
                    result.releasedByBridge = 1;
                    break;
                case SendOutcome.ZeroResult:
                    slot.messageNumberOrResult = 0;    // entryCount = 1 时的契约异常
                    slot.attempted = 0;
                    result.entriesNotAttempted = 1;
                    break;
                case SendOutcome.FailedLeaked:
                    slot.messageNumberOrResult = -2;   // -k_EResultFail
                    slot.attempted = 1;
                    slot.keptBack = 1;                 // 没释放：所有权异常
                    MessagesKeptBack++;
                    result.entriesFailed = 1;
                    result.keptBack = 1;
                    break;
                default:
                    slot.messageNumberOrResult = ++lastMessageNumber;
                    slot.attempted = 1;
                    slot.queued = 1;
                    MessagesHandedToRuntime++;
                    result.entriesQueued = 1;
                    result.ownedByRuntime = 1;
                    break;
            }
            result.nativeResult = (int)EgmNetResult.EGMT_OK;
            result.entriesAllocated = request.entryCount;
            WriteEntry(result.entries, 0, slot);
            result.detail = DetailBytes("fake batch");
            return (int)EgmNetResult.EGMT_OK;
        }

        private int ReceiveMessages(ref EgmNetReceiveRequest request, ref EgmNetReceiveResult result)
        {
            ReceiveCalls++;
            LastSlotCount = request.slotCount;
            result.structSize = (uint)Marshal.SizeOf(typeof(EgmNetReceiveResult));
            result.contextToken = request.contextToken;
            result.slotsOffered = request.slotCount;
            if (WrongToken(request.contextToken)) return (int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN;
            int failure = MaybeFail("EgmNet_ReceiveMessages");
            if (failure != (int)EgmNetResult.EGMT_OK)
            {
                result.nativeResult = failure;
                result.detail = DetailBytes("receive failed");
                return failure;
            }
            if (request.pollGroup == 0) return (int)EgmNetResult.EGMT_ERR_INVALID_ARGUMENT;
            Queue<Message> queue;
            int reported = 0;
            int truncated = 0;
            long bytes = 0;
            if (inbox.TryGetValue(request.pollGroup, out queue))
            {
                int index = 0;
                while (index < request.slotCount && queue.Count > 0)
                {
                    Message message = queue.Dequeue();
                    EgmNetReceivedMessage slot = ReadSlot(request.messages, index);
                    slot.connection = message.Connection;
                    slot.lane = message.Lane;
                    slot.flags = message.Flags;
                    slot.messageNumber = message.Number;
                    // R08（细则 §9.2/§11）：真 bridge 在槽位里写**连接 token**（`ConnectionUserData`），
                    // adapter 逐槽校验它是不是这条连接现在该有的 token。夹具以前恒写 0，
                    // 于是"把别人的包算到你头上"这条通道根本没被覆盖。
                    Conn owner;
                    slot.connectionUserData = byHandle.TryGetValue(message.Connection, out owner)
                        ? owner.UserData : 0L;
                    slot.timeReceivedUsec = message.TimeReceivedUsec;
                    slot.size = message.Data.Length;
                    bool truncate = Script_TruncateNext && reported == 0;
                    if (truncate) Script_TruncateNext = false;
                    if (message.Data.Length > slot.capacity || truncate)
                    {
                        slot.copied = 0;
                        slot.truncated = 1;
                        truncated++;
                    }
                    else
                    {
                        if (message.Data.Length > 0) Marshal.Copy(message.Data, 0, slot.data, message.Data.Length);
                        slot.copied = message.Data.Length;
                        slot.truncated = 0;
                        bytes += message.Data.Length;
                    }
                    WriteSlot(request.messages, index, slot);
                    reported++;
                    index++;
                }
            }
            result.nativeResult = (int)EgmNetResult.EGMT_OK;
            result.messagesReceived = reported;
            result.messagesReleased = Script_ReceiveOwnershipMismatch && reported > 0 ? reported - 1 : reported;
            result.bytesCopied = (int)bytes;
            result.truncatedCount = truncated;
            result.bytesTruncated = 0;
            result.detail = DetailBytes("fake receive");
            return (int)EgmNetResult.EGMT_OK;
        }

        // ---------------------------------------------------------------- DTO 读写助手

        private static readonly int EventSize = Marshal.SizeOf(typeof(EgmNetEvent));
        private static readonly int SendEntrySize = Marshal.SizeOf(typeof(EgmNetSendEntry));
        private static readonly int SendResultSize = Marshal.SizeOf(typeof(EgmNetSendResultEntry));
        private static readonly int SlotSize = Marshal.SizeOf(typeof(EgmNetReceivedMessage));

        private static IntPtr At(IntPtr baseAddress, int index, int stride)
        {
            if (index == 0) return baseAddress;
            return new IntPtr(baseAddress.ToInt64() + (long)index * stride);
        }

        private static EgmNetSendEntry ReadEntry(IntPtr entries, int count)
        {
            return (EgmNetSendEntry)Marshal.PtrToStructure(At(entries, 0, SendEntrySize), typeof(EgmNetSendEntry));
        }

        private static void WriteEntry(IntPtr entries, int index, EgmNetSendResultEntry value)
        {
            Marshal.StructureToPtr(value, At(entries, index, SendResultSize), false);
        }

        private static EgmNetReceivedMessage ReadSlot(IntPtr slots, int index)
        {
            return (EgmNetReceivedMessage)Marshal.PtrToStructure(At(slots, index, SlotSize), typeof(EgmNetReceivedMessage));
        }

        private static void WriteSlot(IntPtr slots, int index, EgmNetReceivedMessage value)
        {
            Marshal.StructureToPtr(value, At(slots, index, SlotSize), false);
        }

        internal static byte[] DetailBytes(string text)
        {
            byte[] buffer = new byte[512];
            if (text == null) return buffer;
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int count = bytes.Length < buffer.Length - 1 ? bytes.Length : buffer.Length - 1;
            Array.Copy(bytes, buffer, count);
            return buffer;
        }

        private static int[] Copy(int[] source)
        {
            if (source == null) return null;
            int[] copy = new int[source.Length];
            Array.Copy(source, copy, source.Length);
            return copy;
        }

        private static ushort[] Copy(ushort[] source)
        {
            if (source == null) return null;
            ushort[] copy = new ushort[source.Length];
            Array.Copy(source, copy, source.Length);
            return copy;
        }

        internal int EventSizeBytes { get { return EventSize; } }
    }

    /// <summary>与 `steamnetworkingtypes.h` 逐字对应的连接状态常量（只给夹具用）。</summary>
    internal static class Net
    {
        internal const int None = 0;
        internal const int Connecting = 1;
        internal const int FindingRoute = 2;
        internal const int Connected = 3;
        internal const int ClosedByPeer = 4;
        internal const int ProblemDetectedLocally = 5;
        internal const int FinWait = -1;
        internal const int Linger = -2;
        internal const int Dead = -3;
    }
}
