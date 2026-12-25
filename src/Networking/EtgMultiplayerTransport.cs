using System;
using System.Collections.Generic;
using System.Net;

namespace EtgMultiplayer
{
    // R12（计划 15.1）：传输边界。**只为 Steam 入口抽一层，不改 gameplay、不改 IP 用法。**
    // R14（计划 5.1/5.2）：公共接口补三件事——
    //   * `TransportState` 追加 `Connecting`（客户端存在进行中的连接尝试）；
    //   * 接收结果从 `bool` 拆成 `ReceiveResult`（`Empty`/`Packet`/`Rejected`/`Fatal`）；
    //   * 发送策略从裸 `ChannelId` 换成 `TransportSendPolicy`（channel + delivery）。
    //   `PendingBytes` 同时**退出控制流契约**：不能用"managed staging 为空"推断 SDK 没有包，
    //   它只留作实现类自己的诊断读数（见 UDP adapter 上的注释），循环条件改用 `Receive` 的结果。
    //
    // 契约是"谁拥有什么"，不是"再包一层类"：
    //   * 物理接收**只有一个拥有者**——adapter 成功从 socket 读到的才算一次物理收包；
    //     deferred drain（把上一帧存下来的数据报再处理一遍）不再算物理收包。
    //   * `PeerHandle` 对本进程不透明：IP 实现里它就是 endpoint，Steam 实现里会是 peer id。
    //     业务代码不许把它拆开当成 IP 用。
    //   * 地址改变必须走重新绑定/新 incarnation：UDP 地址不是永久参与者身份。
    //   * `TrySend` 返回即**不再持有调用方 buffer**（复制走了就算）：返回 `Sent` 表示 adapter
    //     已经收下这包，调用方可以立刻复用；返回失败值表示没发，重试责任在调用方。
    public enum TransportState
    {
        Closed = 0,        // adapter 未打开，或已经关掉
        // 主机 listener 有效、可以接受连接（**不代表**已有客户端连上）。
        // 主机失去一个客户端后仍应停在 Listening：不得因为一个客户端掉了就把整个 adapter
        // 标 Failed、也不得连带重置其他客户端（计划 5.1 的硬要求）。
        Listening = 1,
        Connected = 2,     // 当前 transport peer 已连通（**不代表**业务握手/基线已完成）
        Failed = 3,        // adapter 或当前客户端连接不可继续，等上层明确恢复
        Connecting = 4,    // 客户端存在一次进行中的连接尝试：**此状态不可发游戏流量**
    }

    public enum ChannelId
    {
        // 控制/状态/事件/批量共用 R2/R6 的既有规则，adapter 只映射 capacity 与优先级；
        // **不在这里另造一套 ACK 或 ledger**（计划 15.2 第 6 条）。
        Control = 0,
        State = 1,
        Event = 2,
        Bulk = 3,
    }

    // 发送结果。既有值保留（减小测试迁移噪声），追加三种**必须**与 `Failed` 分开的结果：
    // "暂时发不出去"和"这包本身不合法"都不是失败，混成一个值会让调用方无从选择重试策略
    // （计划 5.2：`WouldBlock`/`NotConnected` 的重试责任在调用方）。
    public enum SendResult
    {
        Sent = 0,           // 含义 = "SDK 收下了这包"，**不是**已到网卡/远端
        Dropped = 1,        // 本端主动丢弃（过时/来不及发的不可靠包），不是通用失败
        Failed = 2,         // adapter 层错误，已计数
        BufferConsumed = 3,
        WouldBlock = 4,     // 队列暂时满：调用方稍后重试，不是失败
        NotConnected = 5,   // 该对端当前没有可用的连接状态（客户端 Connecting/Closed，或对端已断）
        InvalidPacket = 6,  // 调用方给的包本身不合法（越界/超限/没有对应的投递策略）
        NotAttempted = 7,   // SDK skipped this entry after a preceding batch failure; no message number
    }

    // 一次接收尝试的结果。计划 5.2 的硬规则：
    //   * `Receive` 每次调用都必须**有界**：最多消费一个 native/staging 条目（或一个有上限的小批次）；
    //   * `Rejected` 表示**确实消费掉了一个条目**却没交给业务层（越界包被读掉、授权拒绝、内核丢弃）——
    //     不许原地返回 `Rejected` 而不前进，那会让调用方的排空循环空转；
    //   * `Empty` 才是"这一轮没有可消费的条目"（调用方停止排空本帧）；
    //   * `Fatal` 表示 adapter 层不可继续，调用方不得再从这里收包。
    public enum ReceiveResult
    {
        Empty = 0,
        Packet = 1,
        Rejected = 2,
        Fatal = 3,
    }

    // 投递语义。**这是请求，不是承诺**：adapter 负责把它翻译成自己的能力
    // （Sockets 用 send flags；UDP 没有可靠性，只能按不可靠发出，可靠性仍由上层既有机制负责）。
    // 具体 opcode → delivery 的映射表属 P3 的工作，这里只提供载体。
    public enum DeliveryKind
    {
        Unreliable = 0,
        UnreliableNoDelay = 1,
        Reliable = 2,
        ReliableNoNagle = 3,
    }

    // 发送策略：既有 channel 语义（R2/R6 的容量与优先级映射）+ 投递语义。
    public struct TransportSendPolicy
    {
        public ChannelId Channel;
        public DeliveryKind Delivery;
    }

    // Independent datagrams which the caller can submit now, without waiting for another result.
    // Only Sockets implements this optional, synchronous operation; Result is filled at the same index.
    internal struct SteamSocketSend
    {
        internal PeerHandle Peer;
        internal TransportSendPolicy Policy;
        internal byte[] Buffer;
        internal int Offset, Count;
        internal SendResult Result;
    }

    internal interface IPeerConnectionProbe
    {
        bool IsPeerConnected(PeerHandle peer);
    }

    internal interface IPeerCongestionProbe
    {
        bool IsPeerCongested(PeerHandle peer);
    }

    internal interface IPacketRecycler
    {
        void RecycleReceivedPacket(ReceivedPacket packet);
    }

    internal sealed class ReceivedPacketPool : IPacketRecycler
    {
        private const int MaxPooledPackets = 64;
        private const int MaxPooledBuffersPerBucket = 32;
        private static readonly int[] Capacities = { 64, 128, 256, 512, 1024, WireProtocol.DatagramBudget };
        private readonly Stack<ReceivedPacket> packets = new Stack<ReceivedPacket>();
        private readonly Stack<byte[]>[] buffers = new Stack<byte[]>[Capacities.Length];
        private struct Pressure
        {
            internal int leasedAndFree, peak;
            internal long misses;
        }
        private readonly Pressure[] pressure = new Pressure[Capacities.Length];
        private bool closed;
        internal bool IsClosed { get { return closed; } }

        internal ReceivedPacket Rent(int size)
        {
            ReceivedPacket packet = packets.Count > 0 ? packets.Pop() : new ReceivedPacket();
            packet.Owner = this;
            int index = BucketIndex(size);
            packet.poolBucket = (sbyte)index;
            Stack<byte[]> bucket = index < 0 ? null : buffers[index];
            if (bucket != null && bucket.Count > 0) packet.buffer = bucket.Pop();
            else if (index < 0) packet.buffer = new byte[size];
            else
            {
                packet.buffer = new byte[Capacities[index]];
                pressure[index].misses++;
                int leased = ++pressure[index].leasedAndFree;
                if (leased > pressure[index].peak) pressure[index].peak = leased;
            }
            packet.count = size;
            return packet;
        }

        internal void AppendPressure(System.Text.StringBuilder output)
        {
            for (int index = 0; index < pressure.Length; index++)
                if (pressure[index].misses > 0)
                    output.Append(' ').Append(Capacities[index]).Append(':').Append(pressure[index].peak)
                        .Append('/').Append(pressure[index].misses);
        }

        private static int BucketIndex(int size)
        {
            for (int index = 0; index < Capacities.Length; index++)
                if (size <= Capacities[index]) return index;
            return -1;
        }

        public void RecycleReceivedPacket(ReceivedPacket packet)
        {
            if (packet == null || packet.Owner != this) return;
            byte[] data = packet.buffer;
            packet.Owner = null;
            packet.buffer = null;
            packet.sender = null;
            packet.peer = default(PeerHandle);
            packet.synthetic = false;
            packet.receivedAt = 0d;
            packet.offset = 0;
            packet.count = 0;
            packet.connectionToken = 0UL;
            packet.receivePumpSerial = 0L;
            packet.lane = 0;
            if (closed) return;
            int index = packet.poolBucket;
            if (index >= 0 && data != null && data.Length == Capacities[index])
            {
                Stack<byte[]> bucket = buffers[index];
                if (bucket == null)
                {
                    bucket = new Stack<byte[]>(MaxPooledBuffersPerBucket);
                    buffers[index] = bucket;
                }
                if (bucket.Count < MaxPooledBuffersPerBucket) bucket.Push(data);
                else pressure[index].leasedAndFree--;
            }
            if (packets.Count < MaxPooledPackets) packets.Push(packet);
        }

        internal void Close()
        {
            closed = true;
            packets.Clear();
            Array.Clear(buffers, 0, buffers.Length);
        }
    }

    internal interface IReadySendBatch
    {
        void TrySendBatch(SteamSocketSend[] entries, int count);
    }

    public enum DisconnectReason
    {
        LocalClose = 0,
        RemoteClose = 1,
        Timeout = 2,
        ProtocolError = 3,
    }

    // 一次物理接收。`buffer` 由调用方在**用完之前**持有租约；adapter 不得在返回后复用同一块。
    public sealed class ReceivedPacket
    {
        internal ReceivedPacketPool Owner;
        internal sbyte poolBucket;
        // `sender` 仅是 UDP adapter 的兼容诊断字段；业务身份必须使用 `peer`。
        public IPEndPoint sender;
        public PeerHandle peer;
        public bool synthetic;         // true = 由 loopback/注入产生，不是真的从 socket 读到
        public double receivedAt;      // 真实接收时刻（profileClock 的秒）
        public byte[] buffer;
        public int offset;
        public int count;
        public int Length { get { return count; } }

        internal void Release()
        {
            if (Owner != null) Owner.RecycleReceivedPacket(this);
        }

        // R08（细则 §9.1）：纯 managed 元数据，不进入游戏 wire payload。
        // `connectionToken`：UDP 恒为 0；Sockets 为交付这条包时那条记录的 token。它让上层能够回答
        // "这条包属于哪一次连接尝试"，而不必再用会被 native 复用的 raw handle 去猜。
        public ulong connectionToken;
        internal long receivePumpSerial;
        // `lane`：UDP 不使用（恒 0）；Sockets 为 SDK 报回的 `m_idxLane`。
        public int lane;
    }

    public interface ITransport : IDisposable
    {
        TransportState State { get; }
        int MaxDatagramBytes { get; }

        // 物理接收。每次调用必须有界且有进展（见 `ReceiveResult` 上写死的四条规则）。
        ReceiveResult Receive(out ReceivedPacket packet);

        // 策略化发送。返回时不再持有调用方 buffer；重试责任在调用方。
        SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count);

        void Close(PeerHandle peer, DisconnectReason reason);
    }

    internal interface IReceiveBacklogProbe
    {
        bool HasPendingReceive { get; }
    }

    internal interface ILanDrainReceive
    {
        ReceiveResult Receive(out ReceivedPacket packet, ref bool lanDrained);
    }

    // 计划 5.3：Steam 专用传输接口。Steam 后端**不是**"又一个 ITransport"——它多了三件
    // UDP 没有的东西：先建 listener 再被连、入站请求必须显式 accept、连接事件要靠泵。
    // 这些语义不塞进 ITransport（否则 UDP 也得假装实现一套自己没有的能力），上层按后端选接口：
    // Steam 路径用 ISteamPeerTransport，通用路径用 ITransport。
    internal enum SteamBackendKind
    {
        None = 0,
        // 迁移前的 ISteamNetworking P2P 数据 API。过渡期保留，但**必须显式选择**：
        // 新后端不可用时禁止自动回退到它（计划 4.2/5.3），否则"迁移完成"就没有可验证的含义。
        LegacyP2P = 1,
        // SteamNetworkingSockets（本次迁移目标）。
        Sockets = 2,
    }

    // 计划 11.1：Lobby metadata 的传输能力串（`t=`）。它是 Mod 自己定义的**传输契约**版本
    // （含 Sockets、固定 virtualPort、lane/排队约定），不是 Steam SDK 的 interface version——
    // 两套 SDK 头文件就算版本号不同，只要契约相同就能同房。
    // 发布（PublishSteamMetadata）、目录（ReadDirectoryRoom）、加入后再次校验
    // （ValidateSteamRoomAuthority / SteamLobbySession.HandleLobbyEnter）三处必须取同一处取值，
    // 否则会出现"房间标签与实际后端不一致"这种最坏情况：一端发 P2P、另一端只收 Sockets。
    internal static class SteamTransportCapabilities
    {
        // sns2 requires creation-time ICE policy on both ends; an sns1 peer may still share addresses.
        internal const string Sockets = "sns2";
        // 过渡期的旧 ISteamNetworking P2P 后端。取一个与 Sockets 不同的值，房间标签才分得开；
        // 正式发行删除 Legacy 后端后，这个值不再被任何房间发布（计划 11.4）。
        internal const string LegacyP2P = "p2p1";

        internal static bool SupportsVisibility(string capability, string visibility)
        {
            return visibility == "friends" || (visibility == "public" && capability == Sockets);
        }

        internal static string For(SteamBackendKind kind)
        {
            if (kind == SteamBackendKind.Sockets) return Sockets;
            if (kind == SteamBackendKind.LegacyP2P) return LegacyP2P;
            return "";
        }
    }

    // 连接事件种类。**不是** SDK 回调结构体的替身：bridge 已经把它翻译成 mod 自己的语义，
    // 且事件只有在 managed 泵到之后才存在（计划 4.3 的有界队列）。
    internal enum SteamPeerEventKind
    {
        None = 0,
        // 对端发起、尚未 accept。上层先用 roster/身份校验，通过后再调 TryAcceptIncoming；
        // 不 accept 的连接在 SDK 侧约一两秒就被视作不可达（计划 6.2）。
        IncomingConnection = 1,
        // 连接进入 Connected。**只有这个事件之后**才允许发游戏流量。
        Connected = 2,
        // 连接结束：对端关闭、本地关闭、超时、SDR 不可用等。EndReason/EndDebug 只作诊断。
        Disconnected = 3,
        // 建连尝试失败（本地拒绝/超时/对端不可达），连接不会进入 Connected。
        Failed = 4,
    }

    // 一次连接事件的快照。字段只带诊断与关联所需的最小集合，**不带** SDK 结构体本身。
    internal struct SteamPeerEvent
    {
        public SteamPeerEventKind Kind;
        // 事件对应的对端句柄。Failed 可能发生在任何 peer 存在之前，此时 IsValid 为 false。
        public PeerHandle Peer;
        // bridge 分配的连接代次 token（计划 5.4）。native 的 32 位连接 handle 会复用，
        // 绝不能当业务身份；一个 token 只属于一次连接尝试。
        public ulong ConnectionToken;
        // 发起这次尝试的调用代次（BeginListen/BeginConnect 的 operation）与该次尝试的序号，
        // 用来丢弃"上一个会话遗留的回调"（计划 5.4 的代次纪律）。
        public long OperationGeneration;
        public long AttemptGeneration;
        // 对端 SteamID：`IncomingConnection` 用来做 roster 校验；SDK 未提供时为 0。
        public ulong RemoteSteamId;
        // 结束原因（SDK 的 k_ESteamNetConnectionEnd_xxx 或本地关闭原因），仅供诊断与日志。
        public int EndReason;
        public string EndDebug;
    }

    // 传输状态读数。**只读诊断**：这些值不参与控制流判断（计划 4.3 记录队列长度/溢出/
    // 回调到 accept 的延迟，就是为了让"泵太慢"能被看见，而不是靠猜）。
    internal struct SteamTransportStats
    {
        public SteamBackendKind Backend;
        public TransportState State;
        public int Listening;            // 1 = 本端 P2P listener 有效
        public int Connections;          // 当前处于 Connected 的连接数
        public int IncomingPending;      // 已到达但还没 accept/拒绝的入站请求
        public int EventsQueued;         // bridge 事件队列当前深度
        public int EventsDropped;        // 队列溢出丢弃数；> 0 说明上层泵得不够快
        public long LastCallbackPumpMs;  // 最近一次真正泵到事件的时间
        public long MessagesSent;
        public long MessagesReceived;
        public long BytesSent;
        public long BytesReceived;
        public int DoubleFreeCallbacks;  // 非 0 = 释放纪律被破坏，按缺陷处理
        public int LiveBuffers;          // bridge 还持有的消息缓冲；关闭后应为 0
    }

    // 计划 5.3 的 Steam 专用接口。契约要点（都不是"以后再说"的细节）：
    //   * `BeginListen`/`BeginConnect` 成功**只表示尝试被接受**（listener 建好 / 尝试已发起），
    //     不表示 Connected；`BeginConnect` 可以返回一个尚未连上的 PeerHandle 供诊断与关联，
    //     是否把它绑定为业务 `manualPeer` 由状态机决定。
    //   * `PumpEvents` 有界地取回事件并建立 peer 映射；`TryDequeueEvent` 只出队，**不做隐式建连**。
    //   * 上层校验入站请求后调 `TryAcceptIncoming`，adapter 负责配置/poll group/Accept，
    //     返回成功**仍不等于** Connected。
    internal interface ISteamPeerTransport : ITransport, IPeerConnectionProbe
    {
        SteamBackendKind Backend { get; }

        bool BeginListen(int virtualPort, long operation, out string error);

        bool BeginConnect(ulong steamId, int virtualPort, long operation, long attempt,
            out PeerHandle peer, out string error);

        void PumpEvents();

        bool TryDequeueEvent(out SteamPeerEvent value);

        bool TryAcceptIncoming(PeerHandle peer, out string error);

        bool TryGetSteamId(PeerHandle peer, out ulong steamId);

        void CloseAll(DisconnectReason reason);

        SteamTransportStats GetStats();
    }

    // 对本进程不透明的对端句柄。业务侧只准拿它做键与比较，不准拆开当 IP 用。
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public IPEndPoint endpoint;    // 只有 UDP adapter 与 UI 解析边界可以读

        public bool IsValid { get { return id != 0; } }

        public bool Equals(PeerHandle other)
        {
            return id == other.id;
        }

        public override bool Equals(object obj)
        {
            return obj is PeerHandle && Equals((PeerHandle)obj);
        }

        public override int GetHashCode()
        {
            return id;
        }

        public override string ToString()
        {
            return endpoint == null ? ("peer#" + id) : endpoint.ToString();
        }
    }

    // 计划 §5.4：**进程级**的 PeerHandle 编号分配器。UDP 与 Steam 两个 adapter 共用同一个计数器，
    // 理由是切换到另一条传输之后，旧队列里残留的句柄不能突然对上另一个对端：
    //   * 每个 adapter 各自计数时，UDP 的 peer#3 与 Sockets 的 peer#3 是不同对象却相等，
    //     跨 adapter 的 deferred/outbox 条目就会静默命中错误的对端；
    //   * adapter 重建（重连、换 backend）不得重置计数，否则"新对端"会继承"旧对端"的编号。
    // 因此这个计数器不放在任何 adapter 里，也不随 adapter 的 Dispose 清零。
    //
    // 纪律：
    //   * 从 1 开始，**永不返回 0**（0 是 `PeerHandle.IsValid == false` 的空值）。
    //   * 到上限时**明确失败**，绝不绕回（§5.4：绕回会把旧句柄变成新对端的别名）。
    internal static class PeerHandleAllocator
    {
        private static int next;

        internal static int Next()
        {
            int value = System.Threading.Interlocked.Increment(ref next);
            if (value <= 0)
            {
                // 只有从 int.MaxValue 绕回才会到这里（正常调用不可能拿到 0 或负数：初值 0 ⇒ 首次返回 1）。
                // 退回一位，把这个计数器**锁死**在耗尽状态：后续调用同样抛，而不是发出绕回后的编号。
                System.Threading.Interlocked.Decrement(ref next);
                throw new System.InvalidOperationException(
                    "peer handle ids are exhausted; the process must not wrap around (plan 5.4)");
            }
            return value;
        }

        // 夹具/诊断用：已发出的编号个数（原子读，不改变状态）。
        internal static int Peek { get { return System.Threading.Interlocked.CompareExchange(ref next, 0, 0); } }
    }
}
