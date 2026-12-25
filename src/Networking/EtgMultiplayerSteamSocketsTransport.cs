// EtgMultiplayerSteamSocketsTransport.cs
//
// 计划 §5.3/§5.4：`ISteamNetworkingSockets`（SteamNetworkingSockets013）后端的 adapter。
//
// **这个文件不引用 UnityEngine。** 理由不是"干净"，而是计划 §4.3 的候选模式要求：离线夹具
// （`tests/test_steam_sockets.ps1 -Mode Adapter`）用 `csc -langversion:5` 把本文件与夹具源码一起编译，
// 那条编译命令行没有 Unity 引用，也没有 `-unsafe`。于是：
//   * 时间来源必须由调用方注入（`clock`），不能在这里偷偷取 Unity 的钟；
//   * 固定托管缓冲一律走 `GCHandle`，不用 `fixed`。
// 约束的具体表现：`MaxDatagramBytes` 取 `WireProtocol.DatagramBudget`（那份文件同样刻意不依赖 Unity），
// 于是"游戏包上限"只有一处定义。
//
// 责任边界（计划 §5.3，逐条照做）：
//   * `BeginListen`/`BeginConnect` 返回 true **只表示尝试被接受**（listener 建好 / 尝试已发起），
//     不表示 Connected：入站要等上层校验后调 `TryAcceptIncoming`，出站要等 `PumpEvents` 收到 Connected。
//   * `PumpEvents` 有界地从 bridge 取事件、建立 `native handle -> record -> PeerHandle` 映射；
//     `TryDequeueEvent` 只出队，**不做隐式建连**。
//   * 只有 `Connected` 之后才允许发游戏流量（`TrySend` 对其它状态一律 `NotConnected`）。
//   * native 的 32 位连接句柄**只在 record 内部存在**；业务侧只看到 `PeerHandle`（进程级分配器，
//     计划 §5.4）与 `ConnectionToken`（连接代次）。句柄会复用，token 不会，所以事件/队列一律用 token 关联。
//
// 消息所有权（bridge 头文件写死的语义，见 `include/etgm_steamnet_bridge.h`）：
//   * 发送：`allocateMode = 0`（运行时 `AllocateMessage` 分配，数据在调用返回前被拷走）+
//     `deleteFailedMessages = 0`（入队的归运行时，失败/未尝试的**由 bridge 自己释放**并置
//     `releasedByBridge`）。**adapter 绝不释放任何消息**，也绝不保存调用方的 buffer。
//   * 接收：bridge 在返回前释放运行时消息（`messagesReleased == messagesReceived`），adapter 只读
//     已被拷进我们自己 buffer 的字节；超限消息报 `truncated` 且**一个字节都不拷**但仍然被释放。
//
// 线程：与 UDP adapter 同一纪律——所有方法都在游戏主线程调用；bridge 的事件队列自带同步，
// 这里不需要锁（native 回调把事件入队，主线程在 `PumpEvents` 里取走）。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    internal sealed class SteamSocketsTransport : ISteamPeerTransport, IReadySendBatch, IPeerCongestionProbe, IPacketRecycler, IReceiveBacklogProbe
    {
        // ---- SDK 连接状态（`steamnetworkingtypes.h` 的 `ESteamNetworkingConnectionState` 数值）----
        private const int StateNone = 0;
        private const int StateConnecting = 1;
        private const int StateFindingRoute = 2;
        private const int StateConnected = 3;
        private const int StateClosedByPeer = 4;
        private const int StateProblemDetectedLocally = 5;
        private const int StateFinWait = -1;
        private const int StateLinger = -2;
        private const int StateDead = -3;

        // 本地关闭原因。App 区间（1000..1999）归应用自用，对端会在自己的 endReason 里看到它。
        private const int EndAppGeneric = 1000;        // k_ESteamNetConnectionEnd_App_Generic
        private const int EndAppProtocolError = 1001;  // 本 adapter 自定义：对端的包不合法
        // R04（细则 §5.1）：主动超时也必须用**应用区间**的码。旧实现传 SDK 的系统原因
        // 5003（k_ESteamNetConnectionEnd_Misc_Timeout）—— 那是 SDK 自己关连接时写进事件的诊断值，
        // 把它当应用关闭码回传，对端就分不清"SDK 判定超时"还是"应用要求关闭"。
        private const int EndAppTimeout = 1002;

        // 每次 native 调用的批量上限。两条线都是有界工作：收包一次最多 32 条消息，
        // 取事件一次最多 32 条、单次 `PumpEvents` 最多 256 条（= bridge 的队列容量）。
        private const int ReceiveBatchSlots = 32;
        private const int PumpBatchEvents = 32;
        private const int MaxEventsPerPump = 256;
        private const double ConnectedReconcileIntervalSeconds = 1.0;
        // P3 §8.4：最后一次背压之后多久仍算"这条连接在拥堵"。用它做**滞后恢复**：一次次要的
        // WouldBlock 不会立刻解除暂停，避免在阈值边界上来回抖。上层据此暂停往该 peer 加新的
        // Bulk 流量，Control/State/Event 不受影响（§8.4：慢端不能拖住别的 peer，也不能吞掉不可丢语义）。
        private const double PeerCongestionHoldSeconds = 0.25;

        // P4 §10.2/§13.1：每连接的实时读数（`EgmNet_GetConnectionStats` = SDK 的
        // `GetConnectionRealTimeStatus` 直通）。稳态每连接每 1 秒取一次；SDK 明确要求不要把实时统计
        // 放进逐包路径，所以读数只当"这条连接是不是慢端"的判据，绝不参与逐条发送的控制流。
        private const double PeerStatsIntervalSeconds = 1.0;
        // 排队时长取**逐 lane** 的最大值：本端配了 4 lane，SDK 头明确说多 lane 时连接级
        // `m_usecQueueTime` 没有意义（`steamnetworkingtypes.h` 的字段注释）。阈值是 §10.2 给的
        // 起点值，不是测量值 —— P5 用真机读数校准。
        private const int PeerQueueTimePauseUsec = 100000;          // > 100ms ⇒ 暂停新 Bulk
        private const int PeerQueueTimeResumeUsec = 50000;          // < 50ms 才恢复
        private const long PeerPendingReliablePauseBytes = 131072;  // > 128KiB ⇒ 暂停
        private const long PeerPendingReliableResumeBytes = 65536;  // < 64KiB 才恢复
        // `EgmNetConnectionStats.lanes` 是 ByValArray，容量必须与 native 的 EGMT_MAX_LANES 一致。
        private const int StatsLaneCapacity = 8;

        // managed 事件队列上限。溢出时丢**最旧**的一条并计数：新的终态/Connected 决定上层还能不能
        // 继续用这条链路，旧事件只是诊断（计划 §4.3 要求"泵太慢"必须可见，而不是被静默吞掉）。
        private const int EventQueueCapacity = 256;

        // 两个标记空间的硬上限（计划 §6.2）：连接 token 为正数、listener 标记为负数，耗尽都是
        // "明确失败"而不是回绕 —— 回绕会让一个旧标记撞上一条新连接，正是 §7.2 要防的失控面。
        private const long MaxTag = long.MaxValue - 1;

        // R09（细则 §10.2）：一次对钟采样允许的最大区间。采样本身就是两次本地读数夹一次 native 查询，
        // 正常在微秒级；超出这个值说明这一帧被卡住（加载/GC/调试器），把那段区间当精确锚点会把时间
        // 误差带进每一包的排队时长 —— 这样的采样丢弃、下一帧重采。
        private const double MaxReceiveClockSampleSeconds = 0.25;

        private static readonly int EventSize = Marshal.SizeOf(typeof(EgmNetEvent));
        private static readonly int SendEntrySize = Marshal.SizeOf(typeof(EgmNetSendEntry));
        private static readonly int SendRequestSize = Marshal.SizeOf(typeof(EgmNetSendRequest));
        private static readonly int SendResultEntrySize = Marshal.SizeOf(typeof(EgmNetSendResultEntry));
        private static readonly int SendResultSize = Marshal.SizeOf(typeof(EgmNetSendResult));
        private static readonly int ReceivedMessageSize = Marshal.SizeOf(typeof(EgmNetReceivedMessage));
        private static readonly int ReceiveRequestSize = Marshal.SizeOf(typeof(EgmNetReceiveRequest));
        private static readonly int ReceiveResultSize = Marshal.SizeOf(typeof(EgmNetReceiveResult));
        private static readonly int ListenRequestSize = Marshal.SizeOf(typeof(EgmNetListenRequest));
        private static readonly int ListenResultSize = Marshal.SizeOf(typeof(EgmNetListenResult));
        private static readonly int ConnectRequestSize = Marshal.SizeOf(typeof(EgmNetConnectRequest));
        private static readonly int ConnectResultSize = Marshal.SizeOf(typeof(EgmNetConnectResult));
        private static readonly int AcceptRequestSize = Marshal.SizeOf(typeof(EgmNetAcceptRequest));
        private static readonly int AcceptResultSize = Marshal.SizeOf(typeof(EgmNetAcceptResult));
        private static readonly int MessageCountersSize = Marshal.SizeOf(typeof(EgmNetMessageCounters));
        private static readonly int ConnectionInfoSize = Marshal.SizeOf(typeof(EgmNetConnectionInfo));
        private static readonly int ConnectionStatsSize = Marshal.SizeOf(typeof(EgmNetConnectionStats));

        // 一条连接的全部状态。`Native`/`Token` 的区别是这张表的要点：
        // native 句柄会**复用**（关闭后 SDK 可能把它发给另一条连接），token 不会。
        private sealed class PeerRecord
        {
            public PeerHandle Peer;
            public uint Native;
            public ulong Token;
            public long Operation;
            public long Attempt;
            public ulong SteamId;
            public int State;
            // R03（细则 §4.1）：入站连接必须记住它属于哪个 listener —— 归属核验要同时比对
            // token（user data）与 listener，只有 token 相等不足以证明句柄还是我们的连接。
            public uint Listener;
            public bool Outbound;              // true = 本端发起的尝试
            public bool Accepted;              // 入站请求已 accept（不等于 Connected）
            public bool SentThisFrame;         // SDK 受理了至少一次发送；不代表对端已收
            public bool IncomingReported;      // IncomingConnection 事件已上报
            public bool ConnectedReported;     // Connected 事件已上报
            public bool TerminalReported;      // 终态事件已上报
            public bool CloseIssued;           // 已经调用 bridge 关闭（句柄可能已被释放）
            public bool Released;              // 已从映射摘除：后续同句柄事件一律忽略
            // R03（细则 §4.3）：本条记录最近一次"用当前查询刷新"的泵序号。同一个泵里已经被事件路径
            // 或认领路径查过的记录，末尾的对账不再重复查一次、也不再重复计数。
            public long PumpSerial;
            public bool PumpOwnershipConfirmed;
            public double NextOwnershipReconcileAt;
            // P3 §8.4/§10.2：这个 peer 的**发送背压**读数。判据只用 SDK 自己的反馈
            // （`TrySend` 收到 WouldBlock = 该连接队列满 / `-k_EResultLimitExceeded`），不用本地估算：
            // 我们这边还排着多少字节，并不能说明对端跟不上。
            public long WouldBlockStreak;         // 自上一条成功发送以来累计的背压次数
            public double LastWouldBlockSeconds;  // 最后一次背压的时刻（adapter 注入的钟）
            // P4 §10.2/§13.1：最近一次 1Hz 实时读数。它与上面两个字段是**互补**的两条证据：
            // WouldBlock 是"刚刚被压住"，这里读到的是"SDK 队列里还积着多少"——只看前者会在
            // 队列刚排空但还没成功发送过的空档里误判，只看后者会漏掉突发的一发即满。
            public double LastStatsSeconds;        // 上一次查询时刻（注入钟；新记录为 -∞ ⇒ 立刻采一次）
            public double LastSuccessfulStatsSeconds;
            public bool StatsValid;                // 上次查询拿到了可用的 realtime 读数
            public int QueueTimeUsec;              // 逐 lane 的最大排队时长（连接级读数不可信）
            public long PendingReliableBytes;      // 还在 SDK 发送队列里的可靠字节
            public long SentUnackedReliableBytes;  // 已交给 SDK、还没被确认的可靠字节
            public bool QueueCongested;            // 读数判定的拥堵（带滞后，见 PollQueueStats）
            // Track 3: per-peer per-frame unreliable State packet cap & drop stats (anti-backlog).
            public int UnreliableStateSentThisFrame;
            public int UnreliableStateDroppedThisFrame;
            public int UnreliableStateDroppedLastFrame;
            public long UnreliableStateDroppedTotal;
            public bool UnreliableStateFrameCapped;
        }

        private readonly EgmNetExports exports;
        private readonly ulong contextToken;
        private readonly Func<double> clock;

        private readonly Dictionary<uint, PeerRecord> byNative = new Dictionary<uint, PeerRecord>();
        private readonly Dictionary<int, PeerRecord> byPeerId = new Dictionary<int, PeerRecord>();
        private readonly Queue<SteamPeerEvent> events = new Queue<SteamPeerEvent>();
        private readonly Queue<ReceivedPacket> pendingPackets = new Queue<ReceivedPacket>();

        // Transport-lifetime, application-datagram bytes, not SDK/UDP wire bytes or gameplay admission.
        internal const int MalformedTrafficBucket = 256;
        internal struct MessageTraffic
        {
            public long BytesSent, BytesReceived, MessagesSent, MessagesReceived;
            public long EnvelopeBytesSent, EnvelopeBytesReceived;
        }
        private readonly MessageTraffic[] messageTraffic = new MessageTraffic[257];
        private readonly int[] trafficTop = new int[6];
        private string trafficDiagnostic;
        private double trafficDiagnosticAt;

        internal MessageTraffic GetMessageTraffic(int bucket)
        {
            if (bucket < 0 || bucket >= messageTraffic.Length) throw new ArgumentOutOfRangeException("bucket");
            return messageTraffic[bucket];
        }

        private static bool HasTrafficHeader(byte[] data, int offset, int count)
        {
            return count >= 8 && BitConverter.ToUInt32(data, offset) == WireProtocol.Magic;
        }

        private void CountMessageTraffic(byte[] data, int offset, int count, bool sent)
        {
            int bucket = MalformedTrafficBucket;
            int envelopeBytes = 0;
            // Shape inspection only: never treat these counters as authentication or payload validation.
            if (HasTrafficHeader(data, offset, count))
            {
                bucket = data[offset + WireProtocol.OffsetEnvelopeType];
                if (bucket == WireProtocol.MsgWorldEnvelope)
                {
                    int innerCount = count - WireProtocol.EnvelopeSize;
                    int innerOffset = offset + WireProtocol.EnvelopeSize;
                    if (innerCount >= 8
                        && BitConverter.ToUInt16(data, offset + WireProtocol.OffsetInnerLength) == innerCount
                        && BitConverter.ToUInt16(data, offset + WireProtocol.OffsetReserved) == WireProtocol.ReservedMustBeZero
                        && WireProtocol.IsKnownScope(data[offset + WireProtocol.OffsetScope])
                        && HasTrafficHeader(data, innerOffset, innerCount)
                        && data[innerOffset + WireProtocol.OffsetEnvelopeType] != WireProtocol.MsgWorldEnvelope)
                    {
                        bucket = data[innerOffset + WireProtocol.OffsetEnvelopeType];
                        envelopeBytes = WireProtocol.EnvelopeSize;
                    }
                    else bucket = MalformedTrafficBucket;
                }
            }
            if (sent)
            {
                messageTraffic[bucket].BytesSent += count;
                messageTraffic[bucket].MessagesSent++;
                messageTraffic[bucket].EnvelopeBytesSent += envelopeBytes;
            }
            else
            {
                messageTraffic[bucket].BytesReceived += count;
                messageTraffic[bucket].MessagesReceived++;
                messageTraffic[bucket].EnvelopeBytesReceived += envelopeBytes;
            }
        }

        private double TrafficWeight(int bucket)
        {
            return (double)messageTraffic[bucket].BytesSent + messageTraffic[bucket].BytesReceived;
        }

        private void AppendTraffic(StringBuilder text, string name, long received, long sent)
        {
            text.Append(name).Append('=').Append(received.ToString(CultureInfo.InvariantCulture))
                .Append('/').Append(sent.ToString(CultureInfo.InvariantCulture)).Append(',');
        }

        internal string MessageTrafficDiagnostics()
        {
            double now = clock();
            if (double.IsNaN(now) || double.IsInfinity(now)) return trafficDiagnostic ?? "unavailable";
            if (trafficDiagnostic != null && now >= trafficDiagnosticAt && now - trafficDiagnosticAt < 1.0)
                return trafficDiagnostic;
            for (int i = 0; i < trafficTop.Length; i++) trafficTop[i] = -1;
            for (int bucket = 0; bucket < MalformedTrafficBucket; bucket++)
            {
                double weight = TrafficWeight(bucket);
                if (weight <= 0) continue;
                for (int i = 0; i < trafficTop.Length; i++)
                {
                    if (trafficTop[i] >= 0 && weight <= TrafficWeight(trafficTop[i])) continue;
                    for (int j = trafficTop.Length - 1; j > i; j--) trafficTop[j] = trafficTop[j - 1];
                    trafficTop[i] = bucket;
                    break;
                }
            }
            StringBuilder text = new StringBuilder(768);
            long shownReceived = 0, shownSent = 0;
            for (int i = 0; i < trafficTop.Length; i++)
            {
                int bucket = trafficTop[i];
                if (bucket < 0) break;
                MessageTraffic value = messageTraffic[bucket];
                TransportOpcodePolicy row;
                string name = EtgMultiplayerTransportPolicy.TryGet((byte)bucket, out row)
                    ? row.Name : "MsgUnknown";
                AppendTraffic(text, name + "@" + bucket.ToString("X2", CultureInfo.InvariantCulture),
                    value.BytesReceived, value.BytesSent);
                shownReceived += value.BytesReceived;
                shownSent += value.BytesSent;
            }
            MessageTraffic malformed = messageTraffic[MalformedTrafficBucket];
            AppendTraffic(text, "malformed", malformed.BytesReceived, malformed.BytesSent);
            AppendTraffic(text, "other", BytesReceived - shownReceived - malformed.BytesReceived,
                BytesSent - shownSent - malformed.BytesSent);
            trafficDiagnostic = text.ToString();
            trafficDiagnosticAt = now;
            return trafficDiagnostic;
        }

        private readonly EgmNetEvent[] eventBuffer = new EgmNetEvent[PumpBatchEvents];
        private readonly SendBatch sendBatch;
        private readonly SteamSocketSend[] singleSend = new SteamSocketSend[1];
        private readonly EgmNetReceivedMessage[] receiveSlots = new EgmNetReceivedMessage[ReceiveBatchSlots];
        private readonly byte[][] receiveBuffers = new byte[ReceiveBatchSlots][];
        private readonly GCHandle[] receiveBufferPins = new GCHandle[ReceiveBatchSlots];
        private readonly int[] lanePriorities = new int[EgmtConstants.EGMT_MAX_LANES];
        private readonly ushort[] laneWeights = new ushort[EgmtConstants.EGMT_MAX_LANES];

        // 常驻固定：这些缓冲在 adapter 的生命周期里被 native 写入/读取，逐次 pin/unpin 是白花钱，
        // 常驻上限为 32 × DatagramBudget 字节与对应的 DTO 槽位数组。
        private readonly GCHandle slotsPin;

        private int laneCount;
        private uint listener;
        private uint pollGroup;
        private long listenerTag;
        private long listenerTagCounter;   // listener 标记的计数空间（负数递减，计划 §6.2）
        private long operation;
        private ulong eventSequence;
        private long sendTag;
        private bool disposed;
        // R04（细则 §5.3）：CloseAll 期间的闩锁。它挡住**新的准入**（BeginListen/BeginConnect/
        // 入站认领/接受），让"逐个关闭"的循环不会跟新连接赛跑；用 try/finally 恢复，
        // 关闭过程中抛异常也不会把 adapter 永久锁死。
        private bool closingAll;
        // R03（细则 §4.3）：无记录/历史回调过滤后留下的"幽灵记录"要靠有界对账清理。
        // 每轮 PumpEvents 检查至多 MaxEventsPerPump 条，游标轮转，保证每条迟早被看一次。
        private int reconciliationCursor;
        private uint[] reconciliationHandles = new uint[8];
        // R03（细则 §4.3）：每轮 PumpEvents 递增一次的泵序号，用来标记"本轮已经用当前查询刷新过"的记录。
        private long pumpSerial;
        // R01（计划 §14.3 第 1 关）：泵失败是**不可在同一实例上重试**的故障。事件读取失败说明
        // native context 已处于未知状态，继续在它上面发连接/收包只会扩大损坏面；闩锁一旦置位，
        // 只有重建整个 adapter（上层重装 bridge）才能恢复。
        private bool transportFatal;
        private TransportState state = TransportState.Closed;
        private string lastError = "";
        // 计划 §8.3：一次批量读的上限由调用方按"本帧剩余额度 + staging 空位"给出，默认整批。
        private int receiveBatchLimit = ReceiveBatchSlots;
        // 计划 §8.5：SDK 时间戳（`m_usecTimeReceived`）与本机时钟只对一次偏移，之后所有 `receivedAt`
        // 都由它换算——每包现取本地时钟会让排队时长恒等于 0，等于没有时间信息。
        private bool receiveClockAnchored;
        private double receiveClockOffsetSeconds;

        // ---- 诊断读数（只读，不参与控制流；与 UDP adapter 的计数同一用途）----
        public long EventsPumped;
        public long EventsStale;
        public long EventsReconciled;       // 回调快照不可用，按"当前查询"对齐后才动作（计划 §7.2）
        public long EventsContradicted;     // 回调说的与当前对象矛盾：整条忽略，绝不按历史状态动作
        public long EventsWithoutUserData;  // 认领入站连接时没有 user data 可核对（只计数，不算失败）
        public long EventsSnapshotDiverged; // 回调快照与当前对象不一致：按当前对象处理，但留痕
        public long EventsDropped;
        public long IncomingObserved;
        public long AcceptCalls;
        public long AcceptFailures;
        public long SendsAttempted, SendsSent, SendsFailed, SendsNotConnected, SendsInvalidPackets, SendsWouldBlock;
        // R06（细则 §7.1）：SDK 的 `-k_EResultIgnored`（不可靠 NoDelay 消息被丢弃）不是故障，单独记账；
        // 同时保留原始 `messageNumberOrResult` 最近一次读数，便于把"哪条 EResult 被映射成了什么"从读数里复原。
        public long SendsDropped, SendsNotAttempted;
        public long StateRateCapDrops;
        internal const int DefaultMaxUnreliableStatePacketsPerFrame = 32;
        private int maxUnreliableStatePacketsPerFrame = DefaultMaxUnreliableStatePacketsPerFrame;
        public long LastSdkSendResult;
        public long ReceiveCalls, ReceiveMessagesReceived, ReceiveTruncated, ReceiveRefused;
        public long OwnershipMismatches;   // bridge 的释放对账不符 / 队列标志与消息号矛盾
        public long BridgeErrors;          // nativeResult != 0 的次数
        public long LastCallbackPumpMs;
        public long MessagesSent, MessagesReceived, BytesSent, BytesReceived;
        // §8.3：`MessagesReceived/BytesReceived` = 已经拷进 staging 的量（批量读一次就可能不止一条），
        // `MessagesDelivered` = 真正交给收包泵的条数。两者只在 staging 未排空的那段时间不同。
        public long MessagesDelivered;
        // §8.5 的换算健康度：锚点只取一次；缺时间戳/明显超前都要看得见，不能静默当成"零延迟"。
        // R09（细则 §10.2）：`TimestampWideSamples` = 采样区间过宽被丢弃、留到下一帧重采的次数。
        public long TimestampAnchors, TimestampMissing, TimestampFuture, TimestampWideSamples;
        // P4 §13.1：实时读数的健康度。`PeerStatsPolls` 应当 ≈ 连接数 × 会话秒数（每连接 1Hz）；
        // `PeerStatsFailures` = 查询失败或读不到（连接已拆 = 合法读数，不是桥错误，所以分开记）；
        // `PeerStatsCongestedSamples` = 采到"该 peer 处在拥堵"的次数（真机 P5 据此校准阈值）。
        public long PeerStatsPolls, PeerStatsFailures, PeerStatsCongestedSamples;

        // P4 §13.1：实时读数的复用缓冲（含 ByValArray 的 lane 数组与 detail）：一次分配、反复用；
        // 每次查询只重写 structSize / contextToken / connection。旧 Mono 的 GC 不值得被 1Hz 查询喂。
        // 不能是 readonly：`EgmNetConnectionStats` 是**结构**，只读字段既不能整体 ref、也不能改成员。
        private EgmNetConnectionStats statsScratch = new EgmNetConnectionStats();
        private readonly ReceivedPacketPool packetPool = new ReceivedPacketPool();

        internal SteamSocketsTransport(EgmNetExports exports, ulong contextToken, Func<double> clock)
        {
            if (exports == null) throw new ArgumentNullException("exports");
            if (clock == null) throw new ArgumentNullException("clock");
            if (contextToken == 0)
                throw new ArgumentException("contextToken must be the bridge's context token", "contextToken");

            this.exports = exports;
            this.contextToken = contextToken;
            this.clock = clock;

            // lane 数与权重只有一个来源（计划 §9.2 的 policy），listen/connect/accept 三条路径共用。
            laneCount = EtgMultiplayerTransportPolicy.FillLanes(lanePriorities, laneWeights);

            // P4 §13.1：实时读数的槽位只分配一次。`lanes`/`detail` 是 ByValArray，调用方必须自己给够
            // 容量；native 用 `lanesReported` 回报实际填了几条。
            //
            // L01（清单 §7.9.4）：数组**容量**与**请求条数**是两件事，别拿容量当请求数。
            // `EgmNet_GetConnectionStats` 把 `lanesRequested` 原样交给 SDK 的
            // `GetConnectionRealTimeStatus(..., nLanes, pLanes)`，SDK 要求 nLanes 与连接实际配置的
            // lane 数**相等**（0 = 只要连接级读数）：请求 8 而连接只配了 4 会回 `k_EResultInvalidParam`，
            // 而 native 外层仍是 `EGMT_OK` —— 只有 DTO 的 `realtimeOk=0/nativeResult=8` 看得出来，
            // 结果是主机 `StatsValid=false`、拥塞统计整段失效。这里请求的必须是本端配置的 laneCount。
            statsScratch.lanes = new EgmNetLaneStats[StatsLaneCapacity];
            statsScratch.detail = new byte[512];
            statsScratch.lanesRequested = laneCount;

            for (int i = 0; i < ReceiveBatchSlots; ++i)
            {
                receiveBuffers[i] = new byte[WireProtocol.DatagramBudget];
                receiveBufferPins[i] = GCHandle.Alloc(receiveBuffers[i], GCHandleType.Pinned);
            }
            slotsPin = GCHandle.Alloc(receiveSlots, GCHandleType.Pinned);
            sendBatch = new SendBatch();
        }

        // ------------------------------------------------------------------ 接口实现

        public SteamBackendKind Backend { get { return SteamBackendKind.Sockets; } }

        public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }

        public TransportState State { get { return state; } }

        public string LastError { get { return lastError; } }

        internal bool HasFatalError { get { return transportFatal; } }

        private int minSendRate, maxSendRate;
        private bool allowOutboundIce;

        internal void SetConnectionPolicy(int minBytesPerSecond, int maxBytesPerSecond, bool allowIce)
        {
            minSendRate = minBytesPerSecond;
            maxSendRate = maxBytesPerSecond;
            allowOutboundIce = allowIce;
        }

        public bool BeginListen(int virtualPort, long operation, out string error)
        {
            error = "";
            if (disposed) { error = "transport is disposed"; return false; }
            // R01：泵故障后 native context 已不可信，绝不在这条实例上开始新工作。
            if (transportFatal) { error = "the transport is faulted: " + lastError; return false; }
            if (closingAll) { error = "the transport is closing; no new listener is accepted"; return false; }
            if (listener != 0) { error = "a listener is already open on this transport"; return false; }
            // R03（细则 §4.1）：`listenerTagCounter` 是**负数递减**的计数空间（1 → -2，2 → -3，…），
            // 计数本身朝正方向增长，耗尽判据在正方向一侧。旧写法 `<= -MaxTag` 永远不成立
            // （计数器恒为正），等于把"换绕保护"整条删掉。
            if (listenerTagCounter >= MaxTag)
            {
                error = "listener tags are exhausted; the transport must not wrap around (plan 6.2)";
                lastError = error;
                return false;
            }
            if (!EnsurePollGroup(out error)) return false;

            this.operation = operation;
            // listener 标记永不进入连接 token 的空间（计划 §6.2）：连接是正数递增，listener 是
            // -2、-3、… 递减（-1 是 SDK 自己表示"没有 listener"的默认值，绝不使用），也不回绕。
            listenerTag = NextListenerTag();

            EgmNetListenRequest request = new EgmNetListenRequest();
            request.structSize = (uint)ListenRequestSize;
            request.abiVersion = EgmtConstants.EGMT_ABI_VERSION;
            request.contextToken = contextToken;
            request.virtualPort = virtualPort;
            // listenerTag 会成为从该 listener accept 出来的连接的 user data：接受侧因此能认出
            // "这条连接是我的 listener 生出来的"，而不是靠句柄值猜（计划 §5.4 的代次纪律）。
            request.listenerTag = listenerTag;
            request.minBytesPerSecond = minSendRate;
            request.maxBytesPerSecond = maxSendRate;

            EgmNetListenResult result = new EgmNetListenResult();
            result.structSize = (uint)ListenResultSize;

            int native = exports.EgmNet_CreateListenSocketP2P(ref request, ref result);
            if (native != (int)EgmNetResult.EGMT_OK)
            {
                BridgeErrors++;
                error = Describe("CreateListenSocketP2P", native, result.detail);
                lastError = error;
                return false;
            }
            if (result.listener == 0)
            {
                error = "the bridge reported OK without a listener handle";
                lastError = error;
                return false;
            }

            listener = result.listener;
            RecomputeState();
            return true;
        }

        public bool BeginConnect(ulong steamId, int virtualPort, long operation, long attempt,
            out PeerHandle peer, out string error)
        {
            peer = default(PeerHandle);
            error = "";
            if (disposed) { error = "transport is disposed"; return false; }
            // R01：泵故障后 native context 已不可信，绝不在这条实例上开始新工作。
            if (transportFatal) { error = "the transport is faulted: " + lastError; return false; }
            if (steamId == 0) { error = "a connect attempt needs a SteamID"; return false; }
            if (closingAll) { error = "the transport is closing; no new attempt is accepted"; return false; }
            if (!EnsurePollGroup(out error)) return false;

            // R03（细则 §4.1）：连接 token 由 native 分配（模块级单调计数器，永不回绕；失败的尝试
            // 也消耗一个）。managed 侧不再自己发号：这个 token 会写进 SDK 的连接 user data，
            // 归属核验必须只有一个来源，否则"重置一次就重号"的旧缺陷会从另一条路径回来。
            ulong connectionToken = 0;
            int tokenResult = exports.EgmNet_AllocateConnectionToken(contextToken, ref connectionToken);
            if (tokenResult != (int)EgmNetResult.EGMT_OK || connectionToken == 0)
            {
                BridgeErrors++;
                error = Describe("AllocateConnectionToken", tokenResult, null);
                return false;
            }

            this.operation = operation;
            EgmNetConnectRequest request = new EgmNetConnectRequest();
            request.structSize = (uint)ConnectRequestSize;
            request.abiVersion = EgmtConstants.EGMT_ABI_VERSION;
            request.contextToken = contextToken;
            request.remoteSteamId = steamId;
            request.virtualPort = virtualPort;
            request.connectionTag = checked((long)connectionToken);
            request.minBytesPerSecond = minSendRate;
            request.maxBytesPerSecond = maxSendRate;
            request.allowIce = allowOutboundIce ? 1 : 0;
            request.lanes.laneCount = laneCount;
            request.lanes.lanePriorities = lanePriorities;
            request.lanes.laneWeights = laneWeights;
            request.lanes.pollGroup = (int)pollGroup;

            EgmNetConnectResult result = new EgmNetConnectResult();
            result.structSize = (uint)ConnectResultSize;

            int native = exports.EgmNet_ConnectP2P(ref request, ref result);
            if (native != (int)EgmNetResult.EGMT_OK || result.connection == 0)
            {
                BridgeErrors++;
                error = Describe("ConnectP2P", native, result.detail);
                lastError = error;
                return false;
            }

            PeerRecord record = NewRecord(result.connection, connectionToken, operation, attempt, steamId, true);
            record.Listener = 0;   // 出站连接不属于任何 listener
            record.State = StateConnecting;
            peer = record.Peer;
            RecomputeState();
            return true;
        }

        public void PumpEvents()
        {
            if (disposed || transportFatal) return;
            // R03：本轮序号。事件路径与认领路径刷新过的记录会打上它，末尾对账据此跳过（不重复查、
            // 不重复计数）。
            pumpSerial++;

            // R01：bridge 的 DrainEvents 逐个检查**调用方给的槽位**的 structSize（native 侧
            // `EGMT_ERR_BUFFER_TOO_SMALL`，见 etgm_steamnet_bridge.cpp 的槽位校验）；而
            // `EgmNetEvent` 含 `byte[] endDebug`，是带托管引用的 DTO，**不能**当成 32 槽连续内存
            // pin 后整批传入。当前实现只传一个槽位，且每次调用前都把它初始化完整。
            int pumped = 0;
            while (pumped < MaxEventsPerPump)
            {
                eventBuffer[0].structSize = (uint)EventSize;
                if (eventBuffer[0].endDebug == null || eventBuffer[0].endDebug.Length != 128)
                    eventBuffer[0].endDebug = new byte[128];

                int count = 0;
                int native = exports.EgmNet_DrainEvents(contextToken, ref eventBuffer[0], 1, ref count);
                // 成败都算"真正尝试过泵"：上层据此判断泵是否还在推进。
                LastCallbackPumpMs = (long)(clock() * 1000.0);

                if (native != (int)EgmNetResult.EGMT_OK)
                {
                    BridgeErrors++;
                    // 读取失败必须上报为故障：旧实现只记 lastError 就退出，上层完全看不到
                    // （审查 W01 的观察点就是这条被吞掉的 -10）。
                    SetTransportFatal(Describe("DrainEvents", native, null));
                    return;
                }
                if (count < 0 || count > 1)
                {
                    BridgeErrors++;
                    SetTransportFatal("DrainEvents returned an invalid count: " + count);
                    return;
                }
                if (count == 0) break;

                HandleEvent(ref eventBuffer[0]);
                pumped++;
                EventsPumped++;
                if (transportFatal) return;
            }
            // P4 §10.2/§13.1：每连接 ~1Hz 的实时读数（排队时长 / 待发可靠字节）。放在这里是因为
            // PumpEvents 已经是"每帧一次"的汇合点；频率由注入钟卡住，不随帧率上升。
            RefreshPeerQueueStats();
            // R03（细则 §4.3）：认领前产生的回调带着旧的 user data（负数 tag / 0 / 上一个 token），
            // 会被上一行的 token 检查挡掉——这是刻意的，但会留下"记录还在、native 对象已经没了"的
            // 幽灵记录。这里对有界的一批记录做对账，只用**当前查询**推进状态。
            ReconcileOwnedRecords();
            RecomputeState();
        }

        public bool TryDequeueEvent(out SteamPeerEvent value)
        {
            if (events.Count == 0)
            {
                value = default(SteamPeerEvent);
                return false;
            }
            value = events.Dequeue();
            return true;
        }

        public bool TryAcceptIncoming(PeerHandle peer, out string error)
        {
            return TryAcceptIncoming(peer, false, out error);
        }

        internal bool TryAcceptIncoming(PeerHandle peer, bool allowIce, out string error)
        {
            error = "";
            if (disposed || transportFatal) { error = "transport is unavailable"; return false; }
            // R04（细则 §5.3）：CloseAll 期间不再准入任何新状态，接受请求一律拒绝。
            if (closingAll) { error = "the transport is closing; no new inbound request is accepted"; return false; }
            PeerRecord record;
            if (!TryGetRecord(peer, out record)) { error = "no such peer"; return false; }
            if (record.Outbound) { error = "this peer is an outbound attempt, not an inbound request"; return false; }
            if (record.Accepted) { error = "this inbound request was already accepted"; return false; }
            if (record.CloseIssued || record.Released) { error = "this inbound request is already closed"; return false; }
            if (!RefreshOwnershipForOperation(record))
            { error = "incoming connection ownership is no longer valid"; return false; }
            if (!IsConnectingState(record.State))
            {
                // 入站连接只在 Connecting/FindingRoute 期间可以被接受；SDK 对未接受的入站请求
                // 只给一两秒，之后会自己放弃（计划 §5.3 的时序说明）。
                error = "the inbound request is not waiting for a decision (state=" + record.State + ")";
                return false;
            }

            AcceptCalls++;
            EgmNetAcceptRequest request = new EgmNetAcceptRequest();
            request.structSize = (uint)AcceptRequestSize;
            request.abiVersion = EgmtConstants.EGMT_ABI_VERSION;
            request.contextToken = contextToken;
            request.connection = record.Native;
            request.allowIce = allowIce ? 1 : 0;
            request.expectedToken = record.Token;
            request.lanes.laneCount = laneCount;
            request.lanes.lanePriorities = lanePriorities;
            request.lanes.laneWeights = laneWeights;
            request.lanes.pollGroup = (int)pollGroup;

            EgmNetAcceptResult result = new EgmNetAcceptResult();
            result.structSize = (uint)AcceptResultSize;

            int native = exports.EgmNet_AcceptConnection(ref request, ref result);
            if (native != (int)EgmNetResult.EGMT_OK || result.accepted == 0)
            {
                AcceptFailures++;
                BridgeErrors++;
                error = Describe("AcceptConnection", native, result.detail);
                lastError = error;
                return false;
            }

            record.Accepted = true;
            // 返回 true 仍然**不等于** Connected：真正的可用性由后面的 Connected 事件决定（计划 §5.3）。
            return true;
        }

        public bool TryGetSteamId(PeerHandle peer, out ulong steamId)
        {
            steamId = 0;
            PeerRecord record;
            if (!TryGetRecord(peer, out record)) return false;
            // SDK 没给出身份（不是 SteamID 的连接）时返回 false：绝不用本端身份或 0 冒充对端。
            if (record.SteamId == 0) return false;
            steamId = record.SteamId;
            return true;
        }

        public bool IsPeerConnected(PeerHandle peer)
        {
            PeerRecord record;
            if (!TryGetRecord(peer, out record)) return false;
            return record.State == StateConnected;
        }

        // P4 §10.2/§13.1：这个 peer 现在是否"慢到不该再给它加 Bulk"（P3 §8.4 起）。只读、无副作用。
        //   * 实时读数判定（逐 lane 排队时长 / 待发可靠字节，带滞后锁存）—— 主动、每秒更新一次；
        //   * `TrySend` 的 WouldBlock 保持窗口 —— 被动、跟随真实发送结果。
        // 只看前者会在"队列刚满但还没发过"的空档里漏判，只看后者会在"队列还积着"时过早解禁。
        public bool IsPeerCongested(PeerHandle peer)
        {
            PeerRecord record;
            if (!TryGetRecord(peer, out record)) return false;
            if (record.QueueCongested) return true;
            if (record.WouldBlockStreak <= 0) return false;
            return clock() - record.LastWouldBlockSeconds < PeerCongestionHoldSeconds;
        }

        internal int MaxUnreliableStatePacketsPerFrame
        {
            get { return maxUnreliableStatePacketsPerFrame; }
            set { maxUnreliableStatePacketsPerFrame = value < 0 ? 0 : value; }
        }

        // Track 3: read-only per-peer unreliable State drop stats for upper-layer adaptive throttling.
        internal bool TryGetPeerStateDropStats(PeerHandle peer, out int lastFrameDrops, out long totalDrops)
        {
            PeerRecord record;
            if (!TryGetRecord(peer, out record))
            {
                lastFrameDrops = 0;
                totalDrops = 0;
                return false;
            }
            lastFrameDrops = record.UnreliableStateDroppedLastFrame;
            totalDrops = record.UnreliableStateDroppedTotal;
            return true;
        }

        // 上层（诊断/dump，以及 mod 的 Bulk 闸）要能看到"为什么慢"：排队多长、还压着多少可靠字节。
        // 没有可用读数（还没采过 / 上次读不到 / 记录已摘除）⇒ false，调用方按"未知"处理。
        internal bool TryGetPeerQueueStats(PeerHandle peer, out int queueTimeUsec, out long pendingReliableBytes,
            out long sentUnackedReliableBytes, double notBeforeSeconds = double.NegativeInfinity)
        {
            queueTimeUsec = 0;
            pendingReliableBytes = 0;
            sentUnackedReliableBytes = 0;
            PeerRecord record;
            if (!TryGetRecord(peer, out record)) return false;
            if (!record.StatsValid || record.LastSuccessfulStatsSeconds < notBeforeSeconds) return false;
            queueTimeUsec = record.QueueTimeUsec;
            pendingReliableBytes = record.PendingReliableBytes;
            sentUnackedReliableBytes = record.SentUnackedReliableBytes;
            return true;
        }

        // 逐条记录按 1Hz 刷新（遍历记录表，条数 = 会话里的连接数）。查询失败一律**保留上一次读数**，
        // 不在这里改连接状态：读不到实时统计不是链路故障（native 的 NoConnection 也是合法读数）。
        private void RefreshPeerQueueStats()
        {
            double now = clock();
            foreach (KeyValuePair<uint, PeerRecord> pair in byNative)
            {
                PeerRecord record = pair.Value;
                if (now - record.LastStatsSeconds < PeerStatsIntervalSeconds) continue;
                PollQueueStats(record, now);
            }
        }

        // 一次实时查询 + 滞后锁存。没有任何分配：槽位与数组都在构造时备好。
        private void PollQueueStats(PeerRecord record, double now)
        {
            record.LastStatsSeconds = now;
            statsScratch.structSize = (uint)ConnectionStatsSize;
            statsScratch.contextToken = contextToken;
            statsScratch.connection = record.Native;
            int native = exports.EgmNet_GetConnectionStats(contextToken, record.Native, ref statsScratch);
            PeerStatsPolls++;
            // 读不到就保持原状（含保持已有的"暂停"）：不能因为"查不到"就把慢端当成已恢复。
            if (native != (int)EgmNetResult.EGMT_OK) { PeerStatsFailures++; return; }
            if (statsScratch.exists == 0 || statsScratch.realtimeOk == 0) { PeerStatsFailures++; return; }

            int lanes = statsScratch.lanesReported;
            if (lanes < 0) lanes = 0;
            if (lanes > StatsLaneCapacity) lanes = StatsLaneCapacity;
            long worstQueue = 0;
            for (int i = 0; i < lanes; ++i)
                if (statsScratch.lanes[i].queueTimeUsec > worstQueue)
                    worstQueue = statsScratch.lanes[i].queueTimeUsec;
            if (lanes == 0)
            {
                // 没有 lane 明细时退回连接级读数。多 lane 下它不可信（SDK 头注释），但总比没有强：
                // 它只影响"要不要暂停新 Bulk"，不影响任何权限或正确性路径。
                worstQueue = statsScratch.queueTimeUsec;
            }

            record.StatsValid = true;
            record.LastSuccessfulStatsSeconds = now;
            record.QueueTimeUsec = worstQueue > int.MaxValue ? int.MaxValue : (int)worstQueue;
            record.PendingReliableBytes = statsScratch.pendingReliable;
            record.SentUnackedReliableBytes = statsScratch.sentUnackedReliable;

            // 滞后（§10.2 的 100ms / 128KiB 暂停线，50ms / 64KiB 恢复线）：任一超过才置位，
            // 两个都回落才解除，中间保持原状 —— 否则会在阈值上来回抖，把 Bulk 变成"发一条停一条"。
            if (record.QueueTimeUsec > PeerQueueTimePauseUsec ||
                record.PendingReliableBytes > PeerPendingReliablePauseBytes)
                record.QueueCongested = true;
            else if (record.QueueTimeUsec < PeerQueueTimeResumeUsec &&
                record.PendingReliableBytes < PeerPendingReliableResumeBytes)
                record.QueueCongested = false;
            if (record.QueueCongested) PeerStatsCongestedSamples++;
        }

        // 计划 6.3 第 5 条：同一 SteamID 已经有活跃（连接中或已连接）连接时，重复的连接请求
        // 必须被拒。判定归拥有记录表的 adapter——上层没有 native 句柄，也不该猜。
        // 审查 R02：保留老重载给"纯查询"的调用点，但它**不能**用于准入判定——入站请求自己也会
        // 在记录表里（状态 Connecting），不排除自己的话第一个请求就会被自己判成重复。
        internal bool HasLivePeerForSteamId(ulong steamId, out PeerHandle existing)
        {
            return HasLivePeerForSteamId(steamId, default(PeerHandle), out existing);
        }

        // 计划 6.3 第 5 条的准入版本：excludedPeer 是"正在被判定/准入的那一条"，必须排除。
        // 注意不能写成 `HasLivePeerForSteamId(...) && existing != excludedPeer`：字典若先命中
        // 被排除者，那种写法会把后面真正的重复连接漏掉。
        internal bool HasLivePeerForSteamId(ulong steamId, PeerHandle excludedPeer, out PeerHandle existing)
        {
            existing = default(PeerHandle);
            if (steamId == 0UL) return false;
            foreach (KeyValuePair<uint, PeerRecord> pair in byNative)
            {
                PeerRecord record = pair.Value;
                if (record.Released || record.CloseIssued) continue;
                if (record.Peer.Equals(excludedPeer)) continue;
                if (record.SteamId != steamId) continue;
                if (record.State != StateConnected && !IsConnectingState(record.State)) continue;
                existing = record.Peer;
                return true;
            }
            return false;
        }

        public void CloseAll(DisconnectReason reason)
        {
            if (disposed) return;

            // 顺序有讲究（细则 §5.3）：①先立闩锁 —— 之后不再准入任何新连接/新 listener，并清掉还没被
            // 上层消费的管理事件；②对记录表快照逐条走 checked close；③再关 listener；④最后销毁
            // poll group；⑤清 staging。每一步都幂等：卸载、重连、上层兜底重复调用时不得报错，
            // 也不得漏掉任何一次释放。
            closingAll = true;
            try
            {
                events.Clear();

                List<PeerRecord> all = new List<PeerRecord>(byNative.Values);
                for (int i = 0; i < all.Count; ++i) CloseRecord(all[i], reason);

                if (listener != 0)
                {
                    int closed = exports.EgmNet_CloseListenSocket(contextToken, listener);
                    // 只有 native 报成功才清句柄：失败时绝不谎报"已归零"，最终由卸载流程的
                    // CloseContext 兜底清理，残留情况由调用方记进报告。
                    if (closed == (int)EgmNetResult.EGMT_OK) listener = 0;
                    else BridgeErrors++;
                }

                if (pollGroup != 0)
                {
                    int destroyed = exports.EgmNet_DestroyPollGroup(contextToken, pollGroup);
                    if (destroyed == (int)EgmNetResult.EGMT_OK) pollGroup = 0;
                    else BridgeErrors++;
                }

                while (pendingPackets.Count != 0) pendingPackets.Dequeue().Release();
            }
            finally
            {
                closingAll = false;
            }
            RecomputeState();
        }

        public SteamTransportStats GetStats()
        {
            SteamTransportStats stats = new SteamTransportStats();
            stats.Backend = SteamBackendKind.Sockets;
            stats.State = state;
            stats.Listening = listener != 0 ? 1 : 0;
            stats.Connections = CountRecords(StateConnected);
            stats.IncomingPending = CountIncomingPending();
            stats.EventsQueued = events.Count;
            stats.EventsDropped = (int)EventsDropped;
            stats.LastCallbackPumpMs = LastCallbackPumpMs;
            stats.MessagesSent = MessagesSent;
            stats.MessagesReceived = MessagesReceived;
            stats.BytesSent = BytesSent;
            stats.BytesReceived = BytesReceived;

            // bridge 的全模块消息账：这是"所有权恰好转移一次"的现场证据，无 context 也能读
            // （free 回调可能在 context 关闭后才跑）。读失败不影响返回的其它字段。
            EgmNetMessageCounters counters = new EgmNetMessageCounters();
            counters.structSize = (uint)MessageCountersSize;
            int native = exports.EgmNet_GetMessageCounters(ref counters);
            if (native == (int)EgmNetResult.EGMT_OK)
            {
                stats.DoubleFreeCallbacks = (int)counters.doubleFreeDetected;
                stats.LiveBuffers = (int)counters.liveBuffers;
            }
            else
            {
                BridgeErrors++;
            }
            return stats;
        }

        public void Close(PeerHandle peer, DisconnectReason reason)
        {
            PeerRecord record;
            if (!TryGetRecord(peer, out record)) return;
            CloseRecord(record, reason);
            RecomputeState();
        }

        // 计划 §8.3：物理读的额度由调用方（收包泵）每一轮给出，adapter 只负责不超过它。
        internal int StagingCapacity { get { return ReceiveBatchSlots; } }
        internal int StagedCount { get { return pendingPackets.Count; } }
        internal void AppendReceivePressure(StringBuilder output)
        {
            output.Append(", staged=").Append(pendingPackets.Count);
            if (pendingPackets.Count != 0)
                output.Append(" headMs=").Append(Math.Max(0, (long)((clock() - pendingPackets.Peek().receivedAt) * 1000)));
            packetPool.AppendPressure(output.Append(", socketsPeakMiss="));
        }
        public bool HasPendingReceive { get { return StagedCount != 0; } }
        internal int ReceiveBatchLimit { get { return receiveBatchLimit; } }

        internal void SetReceiveBatchLimit(int limit)
        {
            // R08（细则 §9.4）：额度是调用方给的**物理读取**上限，允许真正的 0 ——
            // 这一帧没有预算（或 staging 已满、本帧工作量已用光）时，`Receive` 必须原样返回 Empty，
            // 不能偷偷读一条。旧实现把下限钳到 1（"总得有点进展"）会让调用方的预算失效：
            // 它说"这帧不读"，adapter 还是读了，多出来的包要等下一帧而且物理读计数已经记在本帧。
            if (limit < 0) limit = 0;
            if (limit > ReceiveBatchSlots) limit = ReceiveBatchSlots;
            receiveBatchLimit = limit;
        }

        public ReceiveResult Receive(out ReceivedPacket packet)
        {
            packet = null;
            if (disposed) { ReceiveRefused++; return ReceiveResult.Fatal; }
            // R01：泵故障后不得再调用已损坏的 native context（staging 里的包也不再交付：
            // 这条链路的状态已经不可信，上层应当整体重建）。
            if (transportFatal) { ReceiveRefused++; return ReceiveResult.Fatal; }
            if (pendingPackets.Count > 0)
            {
                ReceivedPacket staged = pendingPackets.Dequeue();
                if (IsCurrentReceivedPacket(staged))
                {
                    packet = staged;
                    MessagesDelivered++;
                    return ReceiveResult.Packet;
                }
                // R08（细则 §9.3）：这一包只能交给"仍然属于当前连接、且仍然就绪"的 peer。
                // 包是在读 native 那一刻验证过归属的，但要等到现在才交付，中间连接可能已经
                // 关闭/换主；此时它不再代表任何活着的会话，必须就地作废，而不是原样交付给
                // 上层按旧身份处理。它仍然消耗本帧的一次交付尝试 ⇒ 记 Rejected。
                staged.Release();
                ReceiveRefused++;
                return transportFatal ? ReceiveResult.Fatal : ReceiveResult.Rejected;
            }
            if (receiveBatchLimit <= 0)
            {
                // R08（细则 §9.4）：调用方这一帧明确不给物理读取预算（staging 已满、或本帧
                // 工作量已用光）。这是合法状态，必须原样报 Empty，不能偷偷读一条。
                return ReceiveResult.Empty;
            }
            if (pollGroup == 0)
            {
                // 还没 BeginListen/BeginConnect：这不是"这一帧没包"，而是 adapter 不能继续（四态契约）。
                ReceiveRefused++;
                return ReceiveResult.Fatal;
            }

            // R09（细则 §10.2）：先把 SDK 时钟对上再读 native —— 采样区间必须只夹住 native 查询，
            // 不能把本帧已经花掉的收包处理时间算进去（否则偏移会被既往工作量污染）。
            TryAnchorReceiveClock();

            ReceiveCalls++;
            EgmNetReceiveRequest request = new EgmNetReceiveRequest();
            request.structSize = (uint)ReceiveRequestSize;
            request.abiVersion = EgmtConstants.EGMT_ABI_VERSION;
            request.contextToken = contextToken;
            request.connection = 0;                       // poll group 模式下 connection 被忽略
            request.pollGroup = pollGroup;
            request.messages = slotsPin.AddrOfPinnedObject();
            int batch = receiveBatchLimit;
            request.slotCount = batch;

            for (int i = 0; i < batch; ++i)
            {
                receiveSlots[i].structSize = (uint)ReceivedMessageSize;
                receiveSlots[i].capacity = receiveBuffers[i].Length;
                receiveSlots[i].data = receiveBufferPins[i].AddrOfPinnedObject();
                receiveSlots[i].size = 0;
                receiveSlots[i].copied = 0;
                receiveSlots[i].truncated = 0;
                receiveSlots[i].connection = 0;
                receiveSlots[i].lane = 0;
                receiveSlots[i].flags = 0;
            }

            EgmNetReceiveResult result = new EgmNetReceiveResult();
            result.structSize = (uint)ReceiveResultSize;

            int native = exports.EgmNet_ReceiveMessages(ref request, ref result);
            if (native != (int)EgmNetResult.EGMT_OK)
            {
                BridgeErrors++;
                SetTransportFatal(Describe("ReceiveMessages", native, result.detail));
                return ReceiveResult.Fatal;
            }

            // R08（细则 §9.2）：bridge 报回的 `messagesReceived` 是**物理消费**的条数 —— 它已经把这些
            // 消息从 SDK 队列里取走（并释放）了，所以读到合法读数就立刻记账；之后无论这一槽交付
            // 与否（拒绝、截断、零长）都不再变化。把它记在"成功交付"的循环里会掩盖真实读取量。
            long consumed = result.messagesReceived;
            if (consumed > 0) ReceiveMessagesReceived += consumed;

            // 释放对账不符不是"这一轮少交付一条包"，而是所有权已经被破坏：bridge 与 SDK 对
            // "谁还持有消息"的认知不一致，继续在错误假设上收包只会越走越远 ⇒ 明确的传输故障
            // （细则 §9.2：这里要进入传输故障，不能只留一个计数继续收）。
            if (result.messagesReleased != result.messagesReceived)
            {
                OwnershipMismatches++;
                SetTransportFatal("ReceiveMessages released " + result.messagesReleased
                    + " of " + result.messagesReceived + " messages");
                return ReceiveResult.Fatal;
            }

            int slots = (int)consumed;
            if (slots > batch) slots = batch;   // 防御：bridge 不会超发，也不会超过调用方给的额度
            if (slots < 0) slots = 0;

            for (int i = 0; i < slots; ++i)
            {
                // §9.2 的逐槽校验：槽位来自 native、`copied` 的字节也已经进了我们的缓冲，
                // 所以每一个不合法槽位都是"消费掉了但不能交付" —— 记 ReceiveRefused 并继续处理
                // 本批次剩下的槽位；一条坏消息不允许把整个批次或整条链路拖下水。
                int copied = receiveSlots[i].copied;
                // C# 5 的定值分析不穿过 bool 变量：先初始化，凭据在 `usable` 成立时才成立。
                PeerRecord record = null;
                bool laneOk = receiveSlots[i].lane >= 0 && receiveSlots[i].lane < laneCount;
                bool usable = receiveSlots[i].truncated == 0
                    && copied > 0
                    && copied <= MaxDatagramBytes
                    && copied == receiveSlots[i].size
                    && laneOk
                    && byNative.TryGetValue(receiveSlots[i].connection, out record)
                    && !record.Released
                    && !record.CloseIssued
                    && record.State == StateConnected
                    && (record.Outbound || record.Accepted)
                    // 连接上的 user data 就是这条连接的 token：出站由 ConnectP2P 写入（native 侧
                    // `SetConnectionUserData` 记 connectionTag = 我们申请到的 token），入站由
                    // `EgmNet_ClaimIncomingConnection` 写入。它必须与记录一致，否则桥回来的句柄
                    // 已经换了主人，这一槽的字节不属于我们认识的这条会话。
                    && receiveSlots[i].connectionUserData > 0
                    && (ulong)receiveSlots[i].connectionUserData == record.Token;
                if (!usable)
                {
                    if (receiveSlots[i].truncated != 0) ReceiveTruncated++;
                    ReceiveRefused++;
                    continue;
                }

                ReceivedPacket item = packetPool.Rent(copied);
                byte[] data = item.buffer;
                Array.Copy(receiveBuffers[i], 0, data, 0, copied);
                item.sender = null;          // Steam 连接没有 IP 形状；sender 只是 UDP 兼容字段
                // 归属只用这条记录：`PeerOf(rawHandle)` 只看句柄，句柄复用时会指向另一条连接。
                item.peer = record.Peer;
                item.connectionToken = record.Token;
                item.receivePumpSerial = pumpSerial;
                item.lane = receiveSlots[i].lane;
                item.synthetic = false;
                item.receivedAt = ReceiveTimestamp(receiveSlots[i].timeReceivedUsec);
                item.offset = 0;
                item.count = copied;
                pendingPackets.Enqueue(item);
                // 统计口径：拷进 staging 就算收到（`MessagesReceived`），交付另有 `MessagesDelivered`。
                MessagesReceived++;
                BytesReceived += copied;
                CountMessageTraffic(data, 0, copied, false);
            }

            if (pendingPackets.Count > 0)
            {
                packet = pendingPackets.Dequeue();
                MessagesDelivered++;
                return ReceiveResult.Packet;
            }
            if (slots > 0) return ReceiveResult.Rejected;
            return ReceiveResult.Empty;
        }

        // R08（细则 §9.3）：staging 出队后的复检。包在读 native 那一刻验证过归属，但要等到真正
        // 交付时连接可能已经关闭/换主；此时它不再是"当前连接上的包"，只能作废。
        internal bool IsCurrentReceivedPacket(ReceivedPacket packet)
        {
            if (packet == null || disposed || transportFatal) return false;
            PeerRecord record;
            if (!TryGetRecord(packet.peer, out record)) return false;
            if (record.CloseIssued) return false;
            if (record.State != StateConnected) return false;
            if (!record.Outbound && !record.Accepted) return false;
            // token 必须逐字相等：句柄会被 native 复用，只有 token 能证明"还是那一次连接尝试"。
            if (record.Token != packet.connectionToken) return false;
            if (packet.receivePumpSerial == pumpSerial) return true;
            if (record.PumpSerial != pumpSerial)
            {
                ReconcileOwnedRecord(record, clock());
                if (record.Released || record.State != StateConnected) RecomputeState();
            }
            return !transportFatal && record.PumpOwnershipConfirmed && !record.Released && record.State == StateConnected;
        }

        // R09（细则 §10.2）：把 SDK 的单调微秒时钟对到本地 `clock()` 上，只对一次。
        //
        // 取样是两次本地读数夹一次 native 查询：native 只回"当前 SDK 时钟"，所以 (before+after)/2
        // 就是这个读数的本地对应值。区间过宽说明这一帧被卡住（加载/GC/调试器），拿它当锚点会把
        // 整段时间误差带进每一包的排队时长 —— 丢弃、下一帧重采。
        //
        // 只对一次的前提是"`clock()` 与 SDK 时钟同源同速"（都是本机单调时钟）：换 context/换时钟
        // 世代要重建 adapter，而不是沿用旧偏移。
        private bool TryAnchorReceiveClock()
        {
            if (receiveClockAnchored) return true;

            long sdkNow = 0;
            double before = clock();
            int native = exports.EgmNet_GetLocalTimestamp(contextToken, ref sdkNow);
            double after = clock();
            if (native != (int)EgmNetResult.EGMT_OK || sdkNow <= 0 || after < before)
            {
                // 时钟还没就绪（或 native 拒绝）：这不是收包失败，只是暂不加锚点（下次再试）。
                return false;
            }
            if (after - before > MaxReceiveClockSampleSeconds)
            {
                TimestampWideSamples++;
                return false;
            }

            receiveClockOffsetSeconds = (before + after) * 0.5 - sdkNow / 1000000.0;
            receiveClockAnchored = true;
            TimestampAnchors++;
            return true;
        }

        // 计划 §8.5 / R09：`receivedAt` 必须来自 SDK 的接收时间（`m_usecTimeReceived`，本机单调微秒），
        // 与本地时钟只对一次偏移（`TryAnchorReceiveClock`）。每包现取本地时钟会让"排队时长"恒为 0，
        // 等于没有时间信息；反过来，旧实现在**首包**时刻逆推偏移（`offset = clock() - 首包时间戳`）
        // 会把"首包之前已经在队列里排了多久"整段算进偏移 —— 那正是细则 §10.2 验收要暴露的：
        // SDK 当前 10s、本地 100s、首包接收于 5s 时，正确结果是 95s 而不是 100s。
        private double ReceiveTimestamp(long usec)
        {
            if (usec <= 0 || !TryAnchorReceiveClock())
            {
                // 上游没给时间戳、或 SDK 时钟还没对上：退回本地时钟，并把这次缺失记出来
                // （不假装有排队时长）。
                TimestampMissing++;
                return clock();
            }

            double seconds = usec / 1000000.0 + receiveClockOffsetSeconds;
            double now = clock();
            // 换算后明显超前于本地时钟 ⇒ 偏移或上游时钟有问题（小的负值属正常抖动）。
            // 这时钳到本地时钟：排队的**过去**时间才有意义，把"未来"交付给上层会让延迟变负。
            if (seconds > now + 0.5)
            {
                TimestampFuture++;
                return now;
            }
            return seconds;
        }

        // R06（细则 §7.1）：SDK 原始结果 → managed 判定。数值本身是 SDK 契约、不是本仓库自定，
        // 对照来源是仓库内绑定的 Steamworks SDK 头（行号已逐一复核）：
        //   native/steamnet_bridge/include/steam/steamclientpublic.h:19  k_EResultNoConnection    = 3
        //   native/steamnet_bridge/include/steam/steamclientpublic.h:24  k_EResultInvalidParam    = 8
        //   native/steamnet_bridge/include/steam/steamclientpublic.h:27  k_EResultInvalidState    = 11
        //   native/steamnet_bridge/include/steam/steamclientpublic.h:41  k_EResultLimitExceeded   = 25
        //   native/steamnet_bridge/include/steam/steamclientpublic.h:57  k_EResultIgnored         = 41
        // 语义对照：native/steamnet_bridge/include/steam/isteamnetworkingsockets.h:260-266（SendMessageToConnection
        // 的失败原因表：InvalidParam=句柄不合法/单条过大，InvalidState，NoConnection，Ignored=用了 NoDelay 且
        // 消息被丢弃，LimitExceeded=队列已满）与同文件 :296-298（SendMessages 每条返回消息号或负 EResult）。
        // 单条提交的 0 是契约异常；实际多条提交中的 0 表示 SDK 没尝试该条，由批送另行记账。
        internal static SendResult MapSdkSendResult(long value, DeliveryKind delivery)
        {
            if (value > 0) return SendResult.Sent;
            if (value == 0) return SendResult.Failed;
            if (value == -25) return SendResult.WouldBlock;                          // -k_EResultLimitExceeded
            if (value == -3 || value == -11) return SendResult.NotConnected;         // -k_EResultNoConnection / -k_EResultInvalidState
            if (value == -8) return SendResult.InvalidPacket;                        // -k_EResultInvalidParam
            if (value == -41 && delivery == DeliveryKind.UnreliableNoDelay)
                return SendResult.Dropped;                                          // -k_EResultIgnored：NoDelay 消息被丢弃
            return SendResult.Failed;
        }

        public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
        {
            singleSend[0] = new SteamSocketSend { Peer = peer, Policy = policy, Buffer = buffer, Offset = offset, Count = count };
            try
            {
                TrySendBatch(singleSend, 1);
                return singleSend[0].Result;
            }
            finally { singleSend[0] = default(SteamSocketSend); }
        }

        // Flush only accepted sends still mapped to the same live peer. Dropping the
        // per-peer mark before calling the bridge makes each frame independent, even on error.
        internal void FlushFrame()
        {
            if (disposed || transportFatal) return;
            foreach (PeerRecord peer in byNative.Values)
            {
                peer.UnreliableStateDroppedLastFrame = peer.UnreliableStateDroppedThisFrame;
                peer.UnreliableStateSentThisFrame = 0;
                peer.UnreliableStateDroppedThisFrame = 0;
                peer.UnreliableStateFrameCapped = false;
                if (!peer.SentThisFrame) continue;
                peer.SentThisFrame = false;
                if (peer.CloseIssued || peer.State != StateConnected) continue;
                int sdk = 0;
                int native = exports.EgmNet_FlushMessagesOnConnection(contextToken, peer.Native, peer.Token, ref sdk);
                if (native != (int)EgmNetResult.EGMT_OK || (sdk != 0 && sdk != 1)) // not live / k_EResultOK
                {
                    BridgeErrors++;
                    lastError = "FlushMessagesOnConnection: bridge=" + native + ", sdk=" + sdk;
                }
            }
        }

        public void TrySendBatch(SteamSocketSend[] entries, int count)
        {
            if (entries == null) throw new ArgumentNullException("entries");
            if (count < 0 || count > entries.Length) throw new ArgumentOutOfRangeException("count");
            for (int start = 0; start < count; )
            {
                int n = Math.Min(count - start, EgmtConstants.EGMT_MAX_SEND_ENTRIES);
                sendBatch.Send(this, entries, start, n);
                start += n;
            }
        }

        private SendResult? RejectSend(ref SteamSocketSend item, out PeerRecord record, out int flags)
        {
            record = null;
            flags = 0;
            if (item.Buffer == null || item.Offset < 0 || item.Offset > item.Buffer.Length || item.Count < 0
                || item.Count > item.Buffer.Length - item.Offset || item.Count > MaxDatagramBytes)
            {
                SendsInvalidPackets++;
                return SendResult.InvalidPacket;
            }
            if (disposed) { SendsNotConnected++; return SendResult.NotConnected; }
            // R01：泵故障后不再向这条 native context 发任何东西；lastError 保留诊断。
            if (transportFatal) { SendsNotConnected++; return SendResult.NotConnected; }

            if (!TryGetRecord(item.Peer, out record) || record.State != StateConnected)
            {
                // Connecting/FindingRoute/终态都算"这个对端现在没有可用连接"：计划 §5.2/§5.3 明确
                // Connecting 期间不得发游戏流量，而重试是否有意义由上层按 NotConnected 判断。
                SendsNotConnected++;
                return SendResult.NotConnected;
            }
            if (!RefreshOwnershipForOperation(record) || record.State != StateConnected)
            {
                SendsNotConnected++;
                return SendResult.NotConnected;
            }

            try { flags = SteamSocketsSendFlags.For(item.Policy.Delivery); }
            catch (ArgumentOutOfRangeException) { SendsInvalidPackets++; return SendResult.InvalidPacket; }

            // Track 3: per-frame unreliable State rate-cap protection (never blocks reliable Control/Event/Bulk).
            if (item.Policy.Channel == ChannelId.State && item.Policy.Delivery == DeliveryKind.UnreliableNoDelay
                && !EtgMultiplayerTransportPolicy.ContainsRealtimeState(item.Buffer, item.Offset, item.Count))
            {
                if (record.UnreliableStateFrameCapped
                    || (maxUnreliableStatePacketsPerFrame > 0
                        && record.UnreliableStateSentThisFrame >= maxUnreliableStatePacketsPerFrame))
                {
                    record.UnreliableStateDroppedThisFrame++;
                    record.UnreliableStateDroppedTotal++;
                    StateRateCapDrops++;
                    SendsDropped++;
                    return SendResult.Dropped;
                }
            }
            return null;
        }

        private SendResult RecordSdkSend(ref SteamSocketSend item, PeerRecord record, EgmNetSendResultEntry slot, int submitted)
        {
            long number = slot.messageNumberOrResult;
            LastSdkSendResult = number;
            if ((number > 0) != (slot.queued != 0) || (slot.keptBack != 0 && slot.releasedByBridge == 0))
                OwnershipMismatches++;
            if (number == 0 && submitted > 1 && slot.attempted == 0 && slot.queued == 0)
            { SendsNotAttempted++; return SendResult.NotAttempted; }
            SendResult result = MapSdkSendResult(number, item.Policy.Delivery);
            bool isUnreliableState = item.Policy.Channel == ChannelId.State
                && item.Policy.Delivery == DeliveryKind.UnreliableNoDelay
                && !EtgMultiplayerTransportPolicy.ContainsRealtimeState(item.Buffer, item.Offset, item.Count);
            switch (result)
            {
                case SendResult.Sent:
                    SendsSent++;
                    MessagesSent++;
                    BytesSent += item.Count;
                    CountMessageTraffic(item.Buffer, item.Offset, item.Count, true);
                    record.SentThisFrame = true;
                    record.WouldBlockStreak = 0;
                    if (isUnreliableState) record.UnreliableStateSentThisFrame++;
                    break;
                case SendResult.WouldBlock:
                    SendsWouldBlock++;
                    record.WouldBlockStreak++;
                    record.LastWouldBlockSeconds = clock();
                    break;
                case SendResult.NotConnected: SendsNotConnected++; break;
                case SendResult.InvalidPacket: SendsInvalidPackets++; break;
                case SendResult.Dropped:
                    SendsDropped++;
                    if (isUnreliableState)
                    {
                        record.UnreliableStateDroppedThisFrame++;
                        record.UnreliableStateDroppedTotal++;
                        record.UnreliableStateFrameCapped = true;
                    }
                    break;
                default: SendsFailed++; break;
            }
            return result;
        }

        // The bridge consumes the data synchronously (allocateMode=0) and releases any
        // unsuccessful SDK messages (deleteFailedMessages=0). Keep no native message pointers.
        private sealed class SendBatch : IDisposable
        {
            private const int Capacity = EgmtConstants.EGMT_MAX_SEND_ENTRIES;
            private readonly EgmNetSendEntry[] entries = new EgmNetSendEntry[Capacity];
            private readonly EgmNetSendResultEntry[] results = new EgmNetSendResultEntry[Capacity];
            private readonly int[] source = new int[Capacity];
            private readonly PeerRecord[] records = new PeerRecord[Capacity];
            private readonly GCHandle[] dataPins = new GCHandle[Capacity];
            private readonly GCHandle entriesPin, resultsPin;

            internal SendBatch()
            {
                entriesPin = GCHandle.Alloc(entries, GCHandleType.Pinned);
                resultsPin = GCHandle.Alloc(results, GCHandleType.Pinned);
            }

            internal void Send(SteamSocketsTransport owner, SteamSocketSend[] items, int start, int count)
            {
                int ready = 0;
                try
                {
                    for (int i = start; i < start + count; i++)
                    {
                        owner.SendsAttempted++;
                        PeerRecord peer;
                        int flags;
                        SendResult? rejected = owner.RejectSend(ref items[i], out peer, out flags);
                        if (rejected.HasValue) { items[i].Result = rejected.Value; continue; }
                        int slot = ready++;
                        source[slot] = i;
                        records[slot] = peer;
                        dataPins[slot] = GCHandle.Alloc(items[i].Buffer, GCHandleType.Pinned);
                        entries[slot] = new EgmNetSendEntry { connection = peer.Native,
                            lane = (int)EtgMultiplayerTransportPolicy.LaneOf(items[i].Policy.Channel), flags = flags,
                            data = new IntPtr(dataPins[slot].AddrOfPinnedObject().ToInt64() + items[i].Offset),
                            size = items[i].Count, tag = ++owner.sendTag };
                    }
                    if (ready == 0) return;
                    int native = Submit(owner, 0, ready);
                    // The bridge's dedicated ownership refusal guarantees it released *every*
                    // message before calling the SDK. Isolate each peer in this case only;
                    // an ambiguous bridge failure must never cause a replay of accepted data.
                    bool isolate = ready > 1 && native == (int)EgmNetResult.EGMT_ERR_CONNECTION_MISMATCH;
                    for (int j = 0; j < ready; j++)
                    {
                        int i = source[j];
                        PeerRecord peer = records[j];
                        if (isolate)
                        {
                            if (peer.State != StateConnected || !owner.RefreshOwnershipForOperation(peer) || peer.State != StateConnected)
                            { owner.SendsNotConnected++; items[i].Result = SendResult.NotConnected; continue; }
                            native = Submit(owner, j, 1);
                        }
                        if (native == (int)EgmNetResult.EGMT_OK)
                            items[i].Result = owner.RecordSdkSend(ref items[i], peer, results[j], isolate ? 1 : ready);
                        else { owner.SendsFailed++; items[i].Result = SendResult.Failed; }
                    }
                }
                finally
                {
                    for (int j = 0; j < ready; j++)
                    {
                        entries[j].data = IntPtr.Zero;
                        if (dataPins[j].IsAllocated) dataPins[j].Free();
                        records[j] = null;
                    }
                }
            }

            private int Submit(SteamSocketsTransport owner, int start, int count)
            {
                Array.Clear(results, start, count);
                EgmNetSendRequest request = new EgmNetSendRequest { structSize = (uint)SendRequestSize,
                    abiVersion = EgmtConstants.EGMT_ABI_VERSION, contextToken = owner.contextToken,
                    entries = new IntPtr(entriesPin.AddrOfPinnedObject().ToInt64() + start * SendEntrySize), entryCount = count,
                    deleteFailedMessages = 0, allocateMode = 0 };
                EgmNetSendResult result = new EgmNetSendResult { structSize = (uint)SendResultSize,
                    entries = new IntPtr(resultsPin.AddrOfPinnedObject().ToInt64() + start * SendResultEntrySize), entriesCapacity = count };
                int native = owner.exports.EgmNet_SendMessages(ref request, ref result);
                if (native != (int)EgmNetResult.EGMT_OK)
                {
                    owner.BridgeErrors++;
                    owner.lastError = owner.Describe("SendMessages", native, result.detail);
                }
                return native;
            }

            public void Dispose()
            {
                entriesPin.Free();
                resultsPin.Free();
            }
        }

        public void Dispose()
        {
            if (disposed) return;

            // R04（细则 §5.3）：即使 CloseAll 过程中抛出（native 异常/诊断路径），固定与 native 缓冲
            // 也必须释放 —— 用 finally 保证"清理"不依赖关闭成功；native 侧清理失败由上层 CloseContext
            // 兜底，并把残留带进报告。
            try
            {
                CloseAll(DisconnectReason.LocalClose);
            }
            finally
            {
                disposed = true;

                byNative.Clear();
                byPeerId.Clear();
                events.Clear();
                packetPool.Close();
                while (pendingPackets.Count != 0) pendingPackets.Dequeue().Release();

                for (int i = 0; i < receiveBufferPins.Length; ++i)
                {
                    if (receiveBufferPins[i].IsAllocated) receiveBufferPins[i].Free();
                }
                if (slotsPin.IsAllocated) slotsPin.Free();
                sendBatch.Dispose();

                state = TransportState.Closed;
            }
        }

        public void RecycleReceivedPacket(ReceivedPacket packet)
        {
            packetPool.RecycleReceivedPacket(packet);
        }

        // ------------------------------------------------------------------ 事件处理
        //
        // R03（细则 §4.3）：回调里的 old/new/identity/endReason 都是它**入队那一刻**的快照，队列可能
        // 重排、回调可能延迟，而句柄在关闭后会被 SDK 复用。所以处理顺序固定为：
        //   ① 已绑定记录：回调 user data 必须等于记录 token（SDK 保留入队时的 user data，认领前的旧
        //      回调带的是 listenerTag/0/旧 token），再查**当前对象**核验一次 token 与归属；
        //   ② 未绑定句柄：只信当前查询（本 listener、负数 listenerTag、Steam 身份、Connecting），
        //      由 native 认领（EgmNet_ClaimIncomingConnection）分配 token，再建记录；
        //   ③ 状态推进只用当前查询的结果，绝不用历史事件的 newState/endReason。

        private void HandleEvent(ref EgmNetEvent ev)
        {
            if (ev.eventType != (int)EgmNetEventType.EGMT_EVENT_CONNECTION_STATUS_CHANGED) return;
            if (ev.contextToken != contextToken)
            {
                // 旧 context（或别的 context）的事件绝不进当前映射：这是"重装 bridge 后旧回调
                // 还在打"这一类的隔离点（计划 §14.3 第 3 关的失控面）。
                EventsStale++;
                return;
            }
            eventSequence = ev.sequence;

            PeerRecord record;
            if (!byNative.TryGetValue(ev.connectionHandle, out record))
            {
                // 未知句柄只有一种合法来源：入站连接的第一次通知（我们还没为它建过记录）。
                // 回调里的身份/状态只作为"有过这条回调"的痕迹交给认领路径记账，不参与决策。
                ClaimIncoming(ev.connectionHandle, ev.remoteSteamId, ev.userData);
                return;
            }

            if (record.Released) { EventsStale++; return; }

            // 快照的 user data 必须正是这条记录的 token：认领之后到达的旧回调带的是 listenerTag（负数）、
            // 0 或上一个 token —— 一律不驱动状态（细则 §4.3 步骤 2）。
            if (ev.userData <= 0 || (ulong)ev.userData != record.Token)
            {
                EventsStale++;
                return;
            }

            EgmNetConnectionInfo current;
            OwnershipVerdict verdict = QueryPumpOwnership(record, out current);
            if (verdict == OwnershipVerdict.NativeError) return;
            if (verdict == OwnershipVerdict.Mismatch) { FinishMismatchedRecord(record, NativeRegistrationIsStale(record, current)); return; }
            if (verdict == OwnershipVerdict.Gone) { FinishGoneRecord(record); return; }

            // 归属核验通过：用**当前查询**的结论推进（细则 §4.3 步骤 5–8），历史快照到此为止。
            // 快照与当前对象对不上（队列重排/延迟）只留痕，不参与判断也不改记录身份。
            if (ev.remoteSteamId != 0 && current.remoteSteamId != 0 &&
                ev.remoteSteamId != current.remoteSteamId) EventsSnapshotDiverged++;
            EventsReconciled++;
            record.State = current.state;
            if (current.remoteSteamId != 0) record.SteamId = current.remoteSteamId;
            if (current.state == StateConnected)
                record.NextOwnershipReconcileAt = clock() + ConnectedReconcileIntervalSeconds;
            CompleteTransition(record, current.state, current.endReason, current.endDebug);
        }

        // 未绑定句柄 = 入站连接的第一次通知。认领不信任回调的历史快照：只有**当前查询**说这条连接
        // 仍属于本 listener、仍带着负数 listenerTag、身份是 Steam 且还在 Connecting/FindingRoute 时
        // 才认领；认领失败绝不对未确认归属的 raw handle 发关闭（细则 §3.4 / §4.3 步骤 4）。
        // 回调快照（snapshotSteamId / snapshotUserData）只用来留痕：队列重排会让它过时，甚至与
        // 当前对象矛盾，那正好是我们要看得见的信号，但**绝不用它做判断**。
        private void ClaimIncoming(uint handle, ulong snapshotSteamId, long snapshotUserData)
        {
            EgmNetConnectionInfo info;
            if (listener == 0 || !QueryConnectionInfo(handle, out info))
            {
                EventsContradicted++;
                return;
            }
            if (info.listenSocket != listener || info.connectionUserData >= -1 ||
                info.remoteIdentityType != IdentityTypeSteamId || info.remoteSteamId == 0 ||
                !IsConnectingState(info.state))
            {
                EventsContradicted++;
                return;
            }

            ulong token = 0;
            int native = exports.EgmNet_ClaimIncomingConnection(contextToken, handle, listener,
                info.connectionUserData, info.remoteSteamId, ref token);
            if (native != (int)EgmNetResult.EGMT_OK || token == 0)
            {
                // 认领失败（归属不符 / token 用尽 / 登记表满）：只记账。raw handle 的归属没有被确认，
                // 不能在这里关它 —— 真属于我们的连接会由后续回调或每轮对账继续推进。
                BridgeErrors++;
                lastError = Describe("ClaimIncomingConnection", native, null);
                EventsContradicted++;
                return;
            }

            // 认领闸门用的是当前对象，不是回调快照：快照与当前对象不一致只记账（审查观察点）。
            if (snapshotUserData == 0) EventsWithoutUserData++;
            if (snapshotSteamId != 0 && snapshotSteamId != info.remoteSteamId) EventsSnapshotDiverged++;

            PeerRecord record = NewRecord(handle, token, operation, 0, info.remoteSteamId, false);
            record.Listener = listener;
            record.State = info.state;
            // 刚刚用当前查询刷新过：本轮的末尾对账不再重复查这一条（A06 钉住"对象只被查一次"）。
            record.PumpSerial = pumpSerial;
            IncomingObserved++;
            EventsReconciled++;

            // 认领之后 native 对象上的 user data 就是 token，本记录从这一刻起走正常回调路径。
            // 首次通知的语义只有"有人在连"：用**认领事实**发一次 IncomingConnection，绝不把历史回调
            // 伪造成带新 token 的 Connected/终态（那两种状态此时也过不了认领闸门）。
            if (!record.IncomingReported)
            {
                record.IncomingReported = true;
                Enqueue(SteamPeerEventKind.IncomingConnection, record, 0, null);
            }
        }

        // 当前对象已经不存在（exists = 0）：这只是"句柄没了"，不是远端断开的证据，历史事件的
        // endReason 更不可信。给一次业务终止把上层放掉，再走 checked close 摘掉记录。
        private void FinishGoneRecord(PeerRecord record)
        {
            if (!record.TerminalReported)
            {
                record.TerminalReported = true;
                bool failed = !record.CloseIssued && !record.Outbound;
                Enqueue(failed ? SteamPeerEventKind.Failed : SteamPeerEventKind.Disconnected, record,
                    EndAppGeneric, null);
            }
            CloseRecord(record, DisconnectReason.RemoteClose);
        }

        // 状态推进只发生在归属核验之后，且只按**当前查询**的结果（细则 §4.3 步骤 6–8）。
        private void CompleteTransition(PeerRecord record, int newState, int endReason, byte[] endDebug)
        {
            if (record == null || record.Released) return;

            if (newState == StateConnected)
            {
                if (!record.Outbound && !record.Accepted)
                {
                    // 入站连接在业务层接受之前不该报 Connected：native 与 SDK 口径不一致的信号，
                    // 只记账，不推进（接受之后的对账会把它推进）。
                    EventsContradicted++;
                    return;
                }
                if (!record.ConnectedReported)
                {
                    record.ConnectedReported = true;
                    record.State = newState;
                    Enqueue(SteamPeerEventKind.Connected, record, 0, null);
                }
                return;
            }

            if (IsTerminalState(newState))
            {
                if (!record.TerminalReported)
                {
                    record.TerminalReported = true;
                    bool failed = !record.CloseIssued
                        && (newState == StateProblemDetectedLocally || newState == StateDead);
                    Enqueue(failed ? SteamPeerEventKind.Failed : SteamPeerEventKind.Disconnected,
                        record, endReason, endDebug);
                }
                // 终止事件一入队就走 checked close 摘记录：之后同一 native 句柄的任何事件
                // （句柄会被 SDK 复用！）都按"记录不存在"处理，不会串到新连接上。
                CloseRecord(record, DisconnectReason.RemoteClose);
                return;
            }

            if (IsConnectingState(newState) && !record.Outbound && !record.Accepted && !record.IncomingReported)
            {
                record.IncomingReported = true;
                Enqueue(SteamPeerEventKind.IncomingConnection, record, 0, null);
            }
            // FinWait/Linger 是关闭过程，不单独上报：对上层有意义的只有"连上了"和"结束了"。
        }

        // 有界对账（细则 §4.3 末尾）：认领之前产生的终态回调会被 user data 闸门挡掉，只靠回调的话
        // 记录可能永远留着。待连接记录每轮检查；已通知 Connected 的记录每秒兜底检查一次。
        // 事件路径仍即时查询，轮转每轮至多 MaxEventsPerPump 条，不使用历史事件的 endReason。
        private void ReconcileOwnedRecords()
        {
            if (disposed || transportFatal) return;
            int count = byNative.Count;
            if (count == 0) return;

            if (reconciliationHandles.Length < count)
                Array.Resize(ref reconciliationHandles, Math.Max(count, reconciliationHandles.Length * 2));
            byNative.Keys.CopyTo(reconciliationHandles, 0);

            double now = clock();
            int budget = count < MaxEventsPerPump ? count : MaxEventsPerPump;
            if (reconciliationCursor < 0 || reconciliationCursor >= count) reconciliationCursor = 0;
            int index = reconciliationCursor;
            for (int i = 0; i < budget; i++)
            {
                uint handle = reconciliationHandles[index];
                index = (index + 1) % count;

                PeerRecord record;
                if (!byNative.TryGetValue(handle, out record) || record == null || record.Released) continue;
                // 本轮已经被事件路径或认领路径用当前查询刷新过：不再重复查一次，也不重复计入对账
                // （否则同一个回调会被算成两次"纠正"，A19/A21 钉住这一点）。
                if (record.PumpSerial == pumpSerial) continue;
                if (record.State == StateConnected && record.ConnectedReported && now < record.NextOwnershipReconcileAt) continue;
                ReconcileOwnedRecord(record, now);
                if (transportFatal) return;
            }

            reconciliationCursor = index;
        }

        private void ReconcileOwnedRecord(PeerRecord record, double now)
        {
            record.NextOwnershipReconcileAt = now + ConnectedReconcileIntervalSeconds;
            EgmNetConnectionInfo current;
            OwnershipVerdict verdict = QueryPumpOwnership(record, out current);
            if (verdict == OwnershipVerdict.NativeError) return;
            if (verdict == OwnershipVerdict.Mismatch) { FinishMismatchedRecord(record, NativeRegistrationIsStale(record, current)); return; }
            if (verdict == OwnershipVerdict.Gone) { FinishGoneRecord(record); return; }

            EventsReconciled++;
            record.State = current.state;
            if (current.remoteSteamId != 0) record.SteamId = current.remoteSteamId;
            CompleteTransition(record, current.state, current.endReason, current.endDebug);
        }

        private OwnershipVerdict QueryPumpOwnership(PeerRecord record, out EgmNetConnectionInfo info)
        {
            OwnershipVerdict verdict = TryGetOwnedInfo(record, out info);
            record.PumpSerial = pumpSerial;
            record.PumpOwnershipConfirmed = verdict == OwnershipVerdict.Owned;
            return verdict;
        }

        // ---- 标记分配：两个空间，都不回绕（计划 §6.2）----

        private long NextListenerTag()
        {
            return -(++listenerTagCounter) - 1;   // -2、-3、-4、…（-1 是 SDK 的默认值）
        }

        // ---- 当前对象查询：回调的历史快照不是结论（计划 §7.2 第 3–5 条）----

        private bool QueryConnectionInfo(uint connection, out EgmNetConnectionInfo info)
        {
            info = new EgmNetConnectionInfo();
            info.structSize = (uint)ConnectionInfoSize;
            int native = exports.EgmNet_GetConnectionInfo(contextToken, connection, ref info);
            if (native != (int)EgmNetResult.EGMT_OK)
            {
                BridgeErrors++;
                return false;
            }
            // 句柄已经不在运行时里不算失败：bridge 明确报 exists = 0。
            return info.exists != 0;
        }

        // 归属核验的分类结果（细则 §4.2）：查询失败与"对象已不存在"绝不能合并成一个 bool ——
        // 前者是 native 错误（不上报假的远端断开），后者才可以摘记录。
        private enum OwnershipVerdict
        {
            Owned = 0,
            Gone = 1,
            Mismatch = 2,
            NativeError = 3,
        }

        // 固定 SDK 枚举 k_ESteamNetworkingIdentityType_SteamID = 16（native 原样透传 GetConnectionInfo
        // 的 identityRemote.m_eType）。本值由 Adapter/Native 用例钉住，改了必须同步改测试。
        private const int IdentityTypeSteamId = 16;

        // 统一归属核验：token 必须已经落在 native 对象上（ConnectP2P 的 connectionTag / Claim 写入），
        // 且身份与 listener 归属都对得上，才允许按它推进状态。返回 NativeError 时调用方不得伪造
        // 任何状态转换（细则 §4.2 的 Owned/Gone/Mismatch/NativeError 分类）。
        private OwnershipVerdict TryGetOwnedInfo(PeerRecord record, out EgmNetConnectionInfo info)
        {
            info = new EgmNetConnectionInfo();
            info.structSize = (uint)ConnectionInfoSize;
            int native = exports.EgmNet_GetConnectionInfo(contextToken, record.Native, ref info);
            if (native != (int)EgmNetResult.EGMT_OK)
            {
                BridgeErrors++;
                lastError = Describe("GetConnectionInfo", native, null);
                return OwnershipVerdict.NativeError;
            }
            if (info.exists == 0) return OwnershipVerdict.Gone;

            if (record.Token == 0UL || record.Token > (ulong)long.MaxValue) return OwnershipVerdict.Mismatch;
            if (info.connectionUserData != (long)record.Token) return OwnershipVerdict.Mismatch;
            if (info.remoteIdentityType != IdentityTypeSteamId || info.remoteSteamId != record.SteamId)
                return OwnershipVerdict.Mismatch;
            if (!record.Outbound && info.listenSocket != record.Listener) return OwnershipVerdict.Mismatch;
            return OwnershipVerdict.Owned;
        }

        // 归属核验判定 Mismatch 时，只有"raw 句柄上的 user data 已不再是我们登记的 token"（句柄被
        // SDK 复用）才算 native 侧登记过期：此时 checked 导出会以失配收尾，摘掉登记且**不关**连接。
        // 反过来，句柄仍带着我们的 token 时那份登记确实属于我们，就原样留着 —— 矛盾事件绝不允许去关
        // 一条"我们没能证明它属于别人"的 raw 句柄（A21/A31 钉住这条不变量）。
        private static bool NativeRegistrationIsStale(PeerRecord record, EgmNetConnectionInfo info)
        {
            if (record.Token == 0UL || record.Token > (ulong)long.MaxValue) return false;
            return info.connectionUserData != (long)record.Token;
        }

        private void FinishMismatchedRecord(PeerRecord record, bool nativeRegistrationIsStale)
        {
            EventsContradicted++;
            if (!record.TerminalReported)
            {
                record.TerminalReported = true;
                Enqueue(SteamPeerEventKind.Failed, record, EndAppProtocolError, null);
            }
            // The raw handle now describes someone else. Retire our mapping…
            Release(record);
            // …and, when the handle really was recycled, retire the native side's stale registration
            // through the checked export we already have.  On a fixed bridge the token mismatch only
            // drops the registration; on an older bridge the call returns the same mismatch and
            // likewise never closes.  Either way this can not kill a connection we do not own.
            if (nativeRegistrationIsStale)
            {
                int retire = exports.EgmNet_CloseConnectionChecked(contextToken, record.Native, record.Token,
                    EndReasonFor(DisconnectReason.ProtocolError), 0);
                if (retire != (int)EgmNetResult.EGMT_OK)
                    lastError = Describe("CloseConnectionChecked", retire, null);
            }
            RecomputeState();
        }

        private bool RefreshOwnershipForOperation(PeerRecord record)
        {
            EgmNetConnectionInfo current;
            OwnershipVerdict verdict = TryGetOwnedInfo(record, out current);
            if (verdict == OwnershipVerdict.Mismatch) { FinishMismatchedRecord(record, NativeRegistrationIsStale(record, current)); return false; }
            if (verdict == OwnershipVerdict.Gone) { FinishGoneRecord(record); return false; }
            if (verdict != OwnershipVerdict.Owned) return false;
            record.State = current.state;
            if (IsTerminalState(current.state))
            {
                CompleteTransition(record, current.state, current.endReason, current.endDebug);
                RecomputeState();
                return false;
            }
            return true;
        }

        private void Enqueue(SteamPeerEventKind kind, PeerRecord record, int endReason, byte[] endDebug)
        {
            if (events.Count >= EventQueueCapacity)
            {
                events.Dequeue();
                EventsDropped++;
            }

            SteamPeerEvent value = new SteamPeerEvent();
            value.Kind = kind;
            value.Peer = record.Peer;
            value.ConnectionToken = record.Token;
            value.OperationGeneration = record.Operation;
            value.AttemptGeneration = record.Attempt;
            value.RemoteSteamId = record.SteamId;
            value.EndReason = endReason;
            value.EndDebug = SteamSocketsNativeText.Read(endDebug);
            events.Enqueue(value);
        }

        private PeerRecord NewRecord(uint native, ulong token, long operation, long attempt, ulong steamId, bool outbound)
        {
            PeerRecord record = new PeerRecord();
            record.Native = native;
            record.Token = token;
            record.Operation = operation;
            record.Attempt = attempt;
            record.SteamId = steamId;
            record.Outbound = outbound;
            record.State = StateNone;
            record.Peer = default(PeerHandle);
            // P4 §13.1：新记录立刻采一次实时读数（`-∞` ⇒ 下一次泵就过 1Hz 闸），并把"无记录/
            // 已摘除 ⇒ false"的语义留给 TryGetRecord，而不是让默认 0 被当成"刚采过"。
            record.LastStatsSeconds = double.NegativeInfinity;
            // 业务侧看到的编号来自**进程级**分配器（计划 §5.4）：native 句柄会复用，绝不能当身份。
            record.Peer.id = PeerHandleAllocator.Next();
            record.Peer.endpoint = null;   // Steam 连接没有 IP 形状（计划 §15.2）

            byNative[native] = record;
            byPeerId[record.Peer.id] = record;
            return record;
        }

        private void Release(PeerRecord record)
        {
            if (record == null || record.Released) return;
            record.Released = true;
            record.State = StateDead;

            // 条件删除（细则 §5.2）：native 句柄会被 SDK 复用，映射里的那个句柄可能已经指向**另一条**
            // 记录 —— 只有当前映射确实还是本记录时才摘，绝不顺手删掉新连接的对象。
            PeerRecord mapped;
            if (byNative.TryGetValue(record.Native, out mapped) && ReferenceEquals(mapped, record))
                byNative.Remove(record.Native);
            if (byPeerId.TryGetValue(record.Peer.id, out mapped) && ReferenceEquals(mapped, record))
                byPeerId.Remove(record.Peer.id);

            // 该 peer 的暂存包（已从 native 收下、上层还没取走）随记录一起作废；别的 peer 的包原位保留。
            int count = pendingPackets.Count;
            for (int i = 0; i < count; i++)
            {
                ReceivedPacket packet = pendingPackets.Dequeue();
                if (!packet.peer.Equals(record.Peer)) pendingPackets.Enqueue(packet);
                else packet.Release();
            }
        }

        private void CloseRecord(PeerRecord record, DisconnectReason reason)
        {
            if (record == null || record.Released) return;
            if (!record.CloseIssued)
            {
                if (reason == DisconnectReason.LocalClose && exports.EgmNet_FlushMessagesOnConnection != null)
                {
                    int flushSdk = 0;
                    exports.EgmNet_FlushMessagesOnConnection(contextToken, record.Native, record.Token, ref flushSdk);
                }
                int enableLinger = reason == DisconnectReason.LocalClose ? 1 : 0;
                // R04（细则 §5.1）：关闭必须走 checked 版本 —— native 先用 token 核对归属，只关**确实是
                // 我们那条**连接。句柄被 SDK 复用之后，未检查的关闭会误杀别人的连接。
                int native = exports.EgmNet_CloseConnectionChecked(contextToken, record.Native, record.Token,
                    EndReasonFor(reason), enableLinger);
                if (native == (int)EgmNetResult.EGMT_ERR_CONNECTION_MISMATCH)
                {
                    // native 说这条 token 对不上：记录对应的对象早已不是它，摘掉即可（不是我们的了）。
                    EventsContradicted++;
                    Release(record);
                    return;
                }
                if (native != (int)EgmNetResult.EGMT_OK)
                {
                    BridgeErrors++;
                    SetTransportFatal(Describe("CloseConnectionChecked", native, null));
                    return;
                }
                record.CloseIssued = true;
            }
            Release(record);
        }

        private static int EndReasonFor(DisconnectReason reason)
        {
            switch (reason)
            {
                case DisconnectReason.Timeout: return EndAppTimeout;
                case DisconnectReason.ProtocolError: return EndAppProtocolError;
                default: return EndAppGeneric;   // LocalClose / RemoteClose
            }
        }

        // ------------------------------------------------------------------ 内部工具

        private bool EnsurePollGroup(out string error)
        {
            error = "";
            if (pollGroup != 0) return true;

            uint created = 0;
            int native = exports.EgmNet_CreatePollGroup(contextToken, ref created);
            if (native != (int)EgmNetResult.EGMT_OK || created == 0)
            {
                BridgeErrors++;
                error = "CreatePollGroup failed: " + SteamSocketsNative.DescribeResult(native);
                lastError = error;
                return false;
            }
            pollGroup = created;
            return true;
        }

        private bool TryGetRecord(PeerHandle peer, out PeerRecord record)
        {
            record = null;
            if (!peer.IsValid) return false;
            if (!byPeerId.TryGetValue(peer.id, out record)) return false;
            return record != null && !record.Released;
        }

        private int CountRecords(int wantedState)
        {
            int count = 0;
            foreach (KeyValuePair<uint, PeerRecord> pair in byNative)
            {
                if (pair.Value.State == wantedState) count++;
            }
            return count;
        }

        private int CountIncomingPending()
        {
            int count = 0;
            foreach (KeyValuePair<uint, PeerRecord> pair in byNative)
            {
                PeerRecord record = pair.Value;
                if (!record.Outbound && !record.Accepted && IsConnectingState(record.State)) count++;
            }
            return count;
        }

        // 聚合状态：host 角色以 listener 为准（还在听就是 Listening，与 UDP adapter 的语义一致），
        // 客户端角色看有没有活跃连接；两者都没有时才是 Closed —— 这也包括 CloseAll 之后。
        // R01：泵故障是终态，绝不能被后续的聚合重算改回 Connected/Listening。
        private void SetTransportFatal(string message)
        {
            transportFatal = true;
            lastError = message;
            state = TransportState.Failed;
        }

        private void RecomputeState()
        {
            if (disposed) { state = TransportState.Closed; return; }
            if (transportFatal) { state = TransportState.Failed; return; }

            bool connected = false;
            bool connecting = false;
            foreach (KeyValuePair<uint, PeerRecord> pair in byNative)
            {
                int recordState = pair.Value.State;
                if (recordState == StateConnected) connected = true;
                else if (IsConnectingState(recordState)) connecting = true;
            }

            // 优先级固定（细则 §5.3）：listener 先于连接 —— 主机的聚合状态以"还在听"为准，
            // 失去一个客户端不该让它从 Listening 变成别的（listener 是否存在也由 GetStats().Listening
            // 单独表达）。没有任何 listener / 连接时才回到 Closed（CloseAll 之后就是这样）。
            if (listener != 0) { state = TransportState.Listening; return; }
            if (connected) { state = TransportState.Connected; return; }
            if (connecting) { state = TransportState.Connecting; return; }
            state = TransportState.Closed;
        }

        private static bool IsConnectingState(int value)
        {
            return value == StateConnecting || value == StateFindingRoute;
        }

        private static bool IsTerminalState(int value)
        {
            return value == StateClosedByPeer || value == StateProblemDetectedLocally || value == StateDead;
        }

        private string Describe(string call, int native, byte[] detail)
        {
            string text = detail == null ? "" : SteamSocketsNativeText.Read(detail);
            string message = call + " failed: " + SteamSocketsNative.DescribeResult(native);
            if (!string.IsNullOrEmpty(text)) message += ": " + text;
            lastError = message;
            return message;
        }
    }
}
