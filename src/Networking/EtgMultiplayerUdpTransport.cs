using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // R12（计划 15.2 第 2 条）：把 UDP 的 bind/Receive/Send/close 与 `IPEndPoint` 映射搬到这里。
        // **保留端口、IP 输入、CLI、广播排除源和 host 转发拓扑**——行为不变，只换拥有者。
        // R14（计划 5.2）：接收换成四态、发送换成策略化签名。映射写在 `Receive`/`TrySend` 上：
        // "这一轮没包"、"这包不能给你"、"adapter 不能继续"三件事必须能被调用方分辨。
        //
        // 物理接收统计的唯一拥有者是本类（计划 15.2 第 4 条）：
        //   * `PhysicalReceives` 只在 `Receive` 真的从 socket 读到时自增；
        //   * deferred drain（把上一帧存下的数据报再处理一遍）走 `DeferredDrains`，不计入物理收包。
        // 错误/截断/oversize 各有独立结果，**不返回"成功的空包"**。
        internal sealed class UdpTransport : ITransport, IPacketRecycler, IReceiveBacklogProbe
        {
            private UdpClient client;
            private TransportState state = TransportState.Closed;
            private int maxDatagramBytes = 65507;   // UDP 理论上限；实际发送仍受 DatagramBudget 约束
            private readonly byte[] receiveBuffer = new byte[65536];
            private readonly ReceivedPacketPool packetPool = new ReceivedPacketPool();

            // 接收时刻的来源。默认是 Unity 的实时钟（产品路径）；离线合同测试注入自己的时钟，
            // 于是同一个 adapter 在有/无引擎两种环境下都是可测的，而不是把时钟硬写死。
            public Func<double> Clock = delegate { return Time.realtimeSinceStartup; };

            // 物理接收账（唯一拥有者）。诊断读的就是这几个。
            public long PhysicalReceives;
            public long DeferredDrains;
            public long ReceivesRefusedClosed;
            // 第 16 轮诊断：`Receive` 抛 `WSAECONNRESET` 的次数（Windows 把 ICMP port-unreachable
            // 报告成下一次 recv 的 ConnectionReset，并且**会顺手丢掉那一刻队列里的数据报**）。
            // 这条分支以前是**静默**的：既不计 `ReceivesRefusedClosed`、也不计 `PhysicalReceives`，
            // 于是"对端突然收不到任何东西"在读数上与"对端根本没发"完全同形——第 15 轮 altboss
            // B 端 phys 冻结在 8040 就是这样一段无法归因的空白。只加计数，不改变任何行为。
            public long ReceivesConnectionReset;
            public long SendsAttempted;
            public long SendsSent;
            public long SendsFailed;
            // R14（计划 5.2）：`NotConnected`/`InvalidPacket` 各自留账。它们**不是**失败——
            // 混进 `SendsFailed` 之后就再也分不出"对端没连上"和"socket 出错了"。
            public long SendsNotConnected;
            public long SendsInvalidPackets;

            // ── 测试专用的出站网络劣化层（ETGM_NET_*，U6-net 换层夹具用）──────────────────
            // 只在插件启动时按环境变量点亮：**未设置 / 全 0 / 非法时 networkEmulationEnabled 恒为 false**，
            // 那时 TrySend 只多一次 bool 读取，出站字节、拷贝次数、分配次数与今天**逐字节相同**。
            // 作用方向：**出站**（拦在 TrySend 里、client.Send 之前）。入站不劣化——两端都设环境变量
            // 就得到双向效果，因为每一端都在丢/延迟自己的出站包。
            // 延迟不走 Thread.Sleep、不另起线程：包进"到期时间队列"，由主循环每帧调用
            // TickNetworkEmulation 按到期时间放出（挂点在 EtgMultiplayerMod.Update）。
            private const int NetworkEmulationMaxPending = 2048;          // 有界队列：条数上限（超出即丢）
            private const int NetworkEmulationMaxPendingBytes = 4 << 20;  // 有界队列：字节上限 4 MiB
            private const int NetworkEmulationMaxDelayMs = 60000;         // 延迟/抖动的合法上限（60s）
            private const double NetworkEmulationStatsSeconds = 5.0;      // 统计行周期：每进程每 5 秒一条

            // 一条待发数据报。payload 是**本层自己复制**的缓冲：TrySend 返回后调用方仍可立刻复用
            // 它的 buffer（与 UdpClient.Send "复制进内核即返回"的既有语义一致）。
            private struct EmulatedDatagram
            {
                public byte[] payload;
                public IPEndPoint endpoint;
                public double dueAt;
            }

            private bool networkEmulationEnabled;
            private string networkEmulationStartupLine;
            private int networkEmulationLatencyMs;
            private int networkEmulationJitterMs;
            private int networkEmulationLossPct;
            private int networkEmulationSeed;
            // 只有启用时才分配：未设环境变量时启动期也**不多一个分配**。
            private System.Random networkEmulationRandom;
            private System.Diagnostics.Stopwatch networkEmulationClock;
            private Queue<EmulatedDatagram> networkEmulationQueue;
            private int networkEmulationPendingBytes;
            private double networkEmulationLastDueAt;
            private double networkEmulationLastStatsAt;
            private long networkEmulationSubmitted;
            private long networkEmulationDroppedLost;
            private long networkEmulationDroppedFull;
            private long networkEmulationDelayed;
            private long networkEmulationReleased;
            private long networkEmulationReleaseFailed;
            private int networkEmulationPeakPending;

            // 插件启动时（StartListen 里构造本 adapter）一次性决定这层是否生效。
            public UdpTransport()
            {
                try
                {
                    ConfigureNetworkEmulation();
                }
                catch (Exception)
                {
                    // fail-closed：读环境变量本身出任何问题都按"非法"处理，绝不猜值。
                    networkEmulationEnabled = false;
                    networkEmulationQueue = null;
                    networkEmulationStartupLine = "NET-EMULATION disabled reason=bad-env";
                }
            }

            private readonly Dictionary<IPEndPoint, int> handleIds = new Dictionary<IPEndPoint, int>();

            public TransportState State { get { return state; } }
            public int MaxDatagramBytes { get { return maxDatagramBytes; } }
            public UdpClient Client { get { return client; } }

            // OS 里还等着被读的字节数。**不是**接收计数——它只是"还剩多少"。
            // R14（计划 5.2）之后它**不再参与控制流**（循环条件由 `Receive` 的结果决定），
            // 只留作 UDP 专有的诊断读数：Sockets 侧没有"内核可读字节"这个概念，
            // 用 managed staging 去顶替只会造出第二种真相。
            public int PendingBytes
            {
                get
                {
                    if (client == null) return 0;
                    try { return client.Available; }
                    catch (Exception) { return 0; }
                }
            }

            public bool HasPendingReceive { get { return PendingBytes > 0; } }

            // 绑定端口。与原来的循环完全一致：从 basePort 起尝试，遇到占用就往后挪。
            // 返回 true 表示绑上了，`boundPort` 给实际端口。
            public bool TryBind(int basePort, int attempts, out int boundPort,
                out SocketError lastError, out string log)
            {
                boundPort = 0;
                lastError = SocketError.Success;
                log = "";
                for (int attempt = 0; attempt < attempts && basePort + attempt <= 65535; attempt++)
                {
                    int port = basePort + attempt;
                    try
                    {
                        client = new UdpClient(port);
                        // 默认 8KB 的 OS 缓冲在 10Hz 敌人快照叠加突发广播时会静默丢包；
                        // R6-P12 实测 256KiB 对有序楼层传输仍然太小（T06：主机投递 480 个基线分片，
                        // 接收端只处理 155 个，其余在某一帧卡顿时被内核缓冲溢出吃掉）。
                        // 4MiB 是有界的 OS 资源（计划里的队列预算是 16MiB 总量），能消掉实测那个突发形状。
                        client.Client.ReceiveBufferSize = 4 * 1024 * 1024;
                        client.Client.SendBufferSize = 1024 * 1024;
                        state = TransportState.Listening;
                        boundPort = port;
                        log = "UDP_READY requested=" + basePort + " bound=" + port + " pid="
                            + System.Diagnostics.Process.GetCurrentProcess().Id + (attempt > 0
                                ? " (auto-avoided " + attempt + " occupied port(s))" : "");
                        return true;
                    }
                    catch (SocketException e)
                    {
                        lastError = e.SocketErrorCode;
                        log = "UDP bind failed port=" + port + " error=" + e.SocketErrorCode;
                        try { if (client != null) { client.Close(); client = null; } } catch { }
                    }
                }
                state = TransportState.Failed;
                return false;
            }

            public int ReceiveBufferBytes
            {
                get { return client == null ? 0 : client.Client.ReceiveBufferSize; }
            }

            public int SendBufferBytes
            {
                get { return client == null ? 0 : client.Client.SendBufferSize; }
            }

            // R14（计划 5.2）：四态接收。映射由**既有读数**决定，不重新发明一套语义：
            //   * 未绑定/已关闭/已失败 ⇒ `Fatal`：adapter 层不可继续（`ReceivesRefusedClosed` 照旧计数）；
            //   * 内核队列空 ⇒ `Empty`：这一轮没有可消费的条目，调用方停止排空本帧；
            //   * ICMP 类错误 ⇒ `Rejected`：Windows 会把这些错误报成下一次 recv 的失败，**并且顺手丢掉
            //     那一刻队列里的数据报**——条目确实被消费掉了，所以它必须与 `Empty` 分开
            //     （第 16 轮"读到一半之后再也收不到东西"的黑洞就是它）；
            //   * 读到数据报 ⇒ `Packet`。
            public ReceiveResult Receive(out ReceivedPacket packet)
            {
                packet = null;
                if (client == null || state == TransportState.Closed || state == TransportState.Failed)
                {
                    ReceivesRefusedClosed++;
                    return ReceiveResult.Fatal;
                }
                int available;
                try { available = client.Available; }
                catch (SocketException) { ReceivesRefusedClosed++; return ReceiveResult.Fatal; }
                catch (ObjectDisposedException) { ReceivesRefusedClosed++; return ReceiveResult.Fatal; }
                if (available <= 0) return ReceiveResult.Empty;
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int count;
                // Game Mono's UdpClient.Receive allocates 64 KiB before copying each datagram.
                try { count = client.Client.ReceiveFrom(receiveBuffer, ref from); }
                catch (SocketException e)
                {
                    // ICMP port-unreachable 之类会让 Windows 上的 Receive 抛错：这是**拒收**，
                    // 不是"收到一个空包"。不计物理收包。
                    if (e.SocketErrorCode == SocketError.ConnectionReset)
                    {
                        // 第 16 轮诊断：这一条以前连计数都没有，读数上是完全的黑洞。
                        ReceivesConnectionReset++;
                        return ReceiveResult.Rejected;
                    }
                    ReceivesRefusedClosed++;
                    return ReceiveResult.Rejected;
                }
                catch (ObjectDisposedException) { ReceivesRefusedClosed++; return ReceiveResult.Fatal; }
                // Deferred consumers retain packets, so only the socket scratch buffer is reused.
                packet = packetPool.Rent(count);
                byte[] data = packet.buffer;
                Buffer.BlockCopy(receiveBuffer, 0, data, 0, count);
                IPEndPoint sender = (IPEndPoint)from;
                PhysicalReceives++;
                packet.sender = sender;
                packet.peer = HandleFor(sender);
                packet.synthetic = false;
                packet.receivedAt = Clock == null ? 0d : Clock();
                packet.offset = 0;
                packet.count = count;
                return ReceiveResult.Packet;
            }

            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
            {
                SendsAttempted++;
                // R14（计划 5.2）：先把"这包本身不合法"和"现在没连接"从"失败"里分出来。
                // 以前这两种情况都会掉进 `client.Send` 的参数异常或 `Failed`，调用方分不清
                // "重试有用"还是"重试没用"。
                if (buffer == null || offset < 0 || count < 0 || offset > buffer.Length - count)
                {
                    SendsInvalidPackets++;
                    return SendResult.InvalidPacket;
                }
                if (client == null || peer.endpoint == null)
                {
                    SendsNotConnected++;
                    return SendResult.NotConnected;
                }
                // 测试专用的出站劣化层：未启用时这一行只是一次 bool 读取，下面的发送块与改动前
                // **逐字节相同**（不多一次拷贝、不多一个分配）。
                if (networkEmulationEnabled)
                    return TrySendEmulated(peer.endpoint, buffer, offset, count);
                try
                {
                    // `UdpClient.Send` 把字节复制进内核即返回：调用方在返回后可以立刻复用 buffer
                    // （计划 15.2 第 5 条要求"写清楚"——这里就是"消费掉"的语义）。
                    // `policy.Channel` 在 IP 侧本来就没有内核对应物（旧签名里这个参数同样没被使用）；
                    // `policy.Delivery` 也只能按不可靠发出——UDP 没有可靠性，adapter 不假装有，
                    // 需要可靠性的业务包仍走上层既有机制（R2/R6 的序号与重传）。
                    // R07（细则 §8）：`UdpClient.Send` 只有"整包"一个入口，offset 非零时必须先把子段
                    // 拷出来再发——否则从数组开头取 `count` 字节，发出去的是错的数据，而长度与校验
                    // 全都"看起来正常"。offset = 0（现在所有调用点）保持零拷贝路径。
                    byte[] payload = buffer;
                    if (offset != 0)
                    {
                        payload = new byte[count];
                        Buffer.BlockCopy(buffer, offset, payload, 0, count);
                    }
                    client.Send(payload, count, peer.endpoint);
                    SendsSent++;
                    return SendResult.Sent;
                }
                catch (SocketException)
                {
                    SendsFailed++;
                    return SendResult.Failed;
                }
                catch (ObjectDisposedException)
                {
                    SendsFailed++;
                    return SendResult.Failed;
                }
            }

            // 启动时一次性解析四个环境变量。任何一项非法 ⇒ 整层关闭（fail-closed），绝不"猜一个值"；
            // 那条 NET-EMULATION disabled reason=bad-env 由第一次 TickNetworkEmulation 交给调用方打出
            // （transport 自己没有 logger，日志出口与 TryBind 返回 log 字符串是同一种做法）。
            private void ConfigureNetworkEmulation()
            {
                string latencyText = Environment.GetEnvironmentVariable("ETGM_NET_LATENCY_MS");
                string jitterText = Environment.GetEnvironmentVariable("ETGM_NET_JITTER_MS");
                string lossText = Environment.GetEnvironmentVariable("ETGM_NET_LOSS_PCT");
                string seedText = Environment.GetEnvironmentVariable("ETGM_NET_SEED");
                // 全未设置/全空：与没有这一层完全同形——不解析、不分配、不打日志、不读时钟。
                if (string.IsNullOrEmpty(latencyText) && string.IsNullOrEmpty(jitterText)
                    && string.IsNullOrEmpty(lossText) && string.IsNullOrEmpty(seedText))
                {
                    return;
                }
                int latency;
                int jitter;
                int loss;
                int seedValue;
                if (!TryParseNetworkEmulationInt(latencyText, 0, NetworkEmulationMaxDelayMs, out latency)
                    || !TryParseNetworkEmulationInt(jitterText, 0, NetworkEmulationMaxDelayMs, out jitter)
                    || !TryParseNetworkEmulationInt(lossText, 0, 100, out loss)
                    || !TryParseNetworkEmulationInt(seedText, int.MinValue, int.MaxValue, out seedValue))
                {
                    networkEmulationStartupLine = "NET-EMULATION disabled reason=bad-env";
                    return;
                }
                // 显式写 0 与未设置等价：契约要求"为 0 时完全不影响任何行为"，所以连日志都不打。
                if (latency == 0 && jitter == 0 && loss == 0) return;
                networkEmulationEnabled = true;
                networkEmulationLatencyMs = latency;
                networkEmulationJitterMs = jitter;
                networkEmulationLossPct = loss;
                networkEmulationSeed = seedValue;
                networkEmulationRandom = new System.Random(seedValue);
                networkEmulationClock = System.Diagnostics.Stopwatch.StartNew();
                networkEmulationQueue = new Queue<EmulatedDatagram>();
                networkEmulationStartupLine = "NET-EMULATION enabled side=out latencyMs=" + latency
                    + " jitterMs=" + jitter + " lossPct=" + loss + " seed=" + seedValue
                    + " queuePackets=" + NetworkEmulationMaxPending
                    + " queueBytes=" + NetworkEmulationMaxPendingBytes;
            }

            // 未设置（null/空）按默认 0 处理，**不是**非法；其余必须解析成整数并落在 [minimum, maximum]。
            private static bool TryParseNetworkEmulationInt(string text, int minimum, int maximum, out int value)
            {
                value = 0;
                if (string.IsNullOrEmpty(text)) return true;
                int parsed;
                if (!int.TryParse(text, System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out parsed)) return false;
                if (parsed < minimum || parsed > maximum) return false;
                value = parsed;
                return true;
            }

            // 主循环每帧调用一次：把到期的包放出去；必要时返回一行**有界**诊断文本（调用方写日志）。
            // 返回 null = 这一拍没有话要说。未启用时只读一个 bool（加上启动期那一行的一次取出）。
            public string TickNetworkEmulation()
            {
                if (!networkEmulationEnabled)
                {
                    string disabledLine = networkEmulationStartupLine;
                    networkEmulationStartupLine = null;
                    return disabledLine;
                }
                // 时钟只在启用时存在；Stopwatch 单调、与引擎帧率/暂停无关。
                double now = networkEmulationClock.Elapsed.TotalSeconds;
                while (networkEmulationQueue.Count > 0)
                {
                    EmulatedDatagram head = networkEmulationQueue.Peek();
                    if (head.dueAt > now) break;
                    networkEmulationQueue.Dequeue();
                    networkEmulationPendingBytes -= head.payload.Length;
                    if (networkEmulationPendingBytes < 0) networkEmulationPendingBytes = 0;
                    ReleaseEmulatedDatagram(head);
                }
                if (networkEmulationStartupLine != null)
                {
                    string startupLine = networkEmulationStartupLine;
                    networkEmulationStartupLine = null;
                    return startupLine;
                }
                if (now - networkEmulationLastStatsAt < NetworkEmulationStatsSeconds) return null;
                networkEmulationLastStatsAt = now;
                return NetworkEmulationStatsLine();
            }

            private void ReleaseEmulatedDatagram(EmulatedDatagram datagram)
            {
                if (client == null)
                {
                    // socket 已关：延迟到期的包不可能再发出，计一次放出失败（发送端当时已经拿到 Sent，
                    // 与真实链路上"发出去后对端收不到"不可区分）。
                    networkEmulationReleaseFailed++;
                    return;
                }
                try
                {
                    client.Send(datagram.payload, datagram.payload.Length, datagram.endpoint);
                    SendsSent++;
                    networkEmulationReleased++;
                }
                catch (SocketException) { SendsFailed++; networkEmulationReleaseFailed++; }
                catch (ObjectDisposedException) { SendsFailed++; networkEmulationReleaseFailed++; }
            }

            // 出站劣化：丢包 → 立刻返回（发送端看不见，与真实链路一致）；需要延迟 → 复制进有界队列；
            // 否则按今天的零拷贝路径立刻发出。返回 Sent 的语义不变：调用方可以立刻复用 buffer。
            // 随机序列：固定 seed 后，同一调用顺序得到同一序列（先 loss 抽签、再用同一流抽抖动）。
            private SendResult TrySendEmulated(IPEndPoint endpoint, byte[] buffer, int offset, int count)
            {
                networkEmulationSubmitted++;
                if (networkEmulationLossPct > 0
                    && networkEmulationRandom.Next(100) < networkEmulationLossPct)
                {
                    networkEmulationDroppedLost++;
                    return SendResult.Sent;
                }
                int extraMs = networkEmulationLatencyMs;
                if (networkEmulationJitterMs > 0)
                    extraMs += networkEmulationRandom.Next(networkEmulationJitterMs + 1);
                if (extraMs <= 0) return SendEmulatedNow(buffer, offset, count, endpoint);
                // 有界队列：条数或字节任一超限就丢**这一个新包**（tail-drop），并计数。
                if (networkEmulationQueue.Count >= NetworkEmulationMaxPending
                    || networkEmulationPendingBytes > NetworkEmulationMaxPendingBytes - count)
                {
                    networkEmulationDroppedFull++;
                    return SendResult.Sent;
                }
                byte[] payload = new byte[count];
                Buffer.BlockCopy(buffer, offset, payload, 0, count);
                double dueAt = networkEmulationClock.Elapsed.TotalSeconds + extraMs / 1000.0;
                // FIFO + 单调到期时间：抖动只会把包推得更晚，不会在这个队列里制造重排。
                if (dueAt < networkEmulationLastDueAt) dueAt = networkEmulationLastDueAt;
                networkEmulationLastDueAt = dueAt;
                EmulatedDatagram datagram = default(EmulatedDatagram);
                datagram.payload = payload;
                datagram.endpoint = endpoint;
                datagram.dueAt = dueAt;
                networkEmulationQueue.Enqueue(datagram);
                networkEmulationPendingBytes += count;
                networkEmulationDelayed++;
                if (networkEmulationQueue.Count > networkEmulationPeakPending)
                    networkEmulationPeakPending = networkEmulationQueue.Count;
                return SendResult.Sent;
            }

            private SendResult SendEmulatedNow(byte[] buffer, int offset, int count, IPEndPoint endpoint)
            {
                try
                {
                    // 与生产路径同一形状：offset = 0 时零拷贝，非 0 才子段拷贝。
                    byte[] payload = buffer;
                    if (offset != 0)
                    {
                        payload = new byte[count];
                        Buffer.BlockCopy(buffer, offset, payload, 0, count);
                    }
                    client.Send(payload, count, endpoint);
                    SendsSent++;
                    return SendResult.Sent;
                }
                catch (SocketException)
                {
                    SendsFailed++;
                    return SendResult.Failed;
                }
                catch (ObjectDisposedException)
                {
                    SendsFailed++;
                    return SendResult.Failed;
                }
            }

            // 每个进程总量恒定的一条有界统计行；字段顺序是夹具契约。
            private string NetworkEmulationStatsLine()
            {
                return "NET-EMULATION side=out latencyMs=" + networkEmulationLatencyMs
                    + " jitterMs=" + networkEmulationJitterMs
                    + " lossPct=" + networkEmulationLossPct
                    + " seed=" + networkEmulationSeed
                    + " sent=" + networkEmulationSubmitted
                    // dropped = 本层吞掉的包总数：按概率丢 + 队满丢 + 到期放出时 socket 已关。
                    + " dropped=" + (networkEmulationDroppedLost + networkEmulationDroppedFull
                        + networkEmulationReleaseFailed)
                    + " delayed=" + networkEmulationDelayed
                    + " released=" + networkEmulationReleased
                    + " pending=" + networkEmulationQueue.Count
                    + " peakPending=" + networkEmulationPeakPending;
            }

            public void Close(PeerHandle peer, DisconnectReason reason)
            {
                // UDP 无连接：单个 peer 的"关闭"在 IP 实现里没有内核动作，
                // 只是把句柄从映射里摘掉，免得后续还能往它发。
                // 注意同 endpoint 重连时 HandleFor 已分配新 id，淘汰旧句柄不得误删新映射。
                int currentId;
                if (peer.endpoint != null && handleIds.TryGetValue(peer.endpoint, out currentId) && currentId == peer.id)
                    handleIds.Remove(peer.endpoint);
            }

            // 对端句柄：IP 实现里就是 endpoint 的稳定编号。同一个 endpoint 永远同一个 id，
            // 于是"地址换了"必然是**新**句柄（计划 15.2 第 7 条：不能把地址当永久身份）。
            public PeerHandle HandleFor(IPEndPoint endpoint)
            {
                if (endpoint == null) return default(PeerHandle);
                int id;
                if (!handleIds.TryGetValue(endpoint, out id))
                {
                    // 计划 §5.4：编号来自**进程级**分配器，UDP 与 Steam 两条传输共用同一个空间。
                    id = PeerHandleAllocator.Next();
                    handleIds[endpoint] = id;
                }
                PeerHandle handle = default(PeerHandle);
                handle.id = id;
                handle.endpoint = endpoint;
                return handle;
            }

            public ITransport AsInterface() { return this; }

            public void Dispose()
            {
                state = TransportState.Closed;
                try { if (client != null) { client.Close(); client = null; } } catch { }
                handleIds.Clear();
                packetPool.Close();
                // 劣化层未启用时这里什么也不做（队列为 null）；启用时清掉待发包，别让它们留在内存里。
                if (networkEmulationQueue != null)
                {
                    networkEmulationQueue.Clear();
                    networkEmulationPendingBytes = 0;
                }
            }

            public void RecycleReceivedPacket(ReceivedPacket packet)
            {
                packetPool.RecycleReceivedPacket(packet);
            }
        }
    }
}
