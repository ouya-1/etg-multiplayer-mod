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
        private sealed class UdpTransport : ITransport
        {
            private UdpClient client;
            private TransportState state = TransportState.Closed;
            private int maxDatagramBytes = 65507;   // UDP 理论上限；实际发送仍受 DatagramBudget 约束
            private readonly byte[] receiveBuffer = new byte[65536];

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
                if (client.Available <= 0) return ReceiveResult.Empty;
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
                byte[] data = new byte[count];
                Buffer.BlockCopy(receiveBuffer, 0, data, 0, count);
                IPEndPoint sender = (IPEndPoint)from;
                PhysicalReceives++;
                packet = new ReceivedPacket();
                packet.sender = sender;
                packet.peer = HandleFor(sender);
                packet.synthetic = false;
                packet.receivedAt = Clock == null ? 0d : Clock();
                packet.buffer = data;
                packet.offset = 0;
                packet.count = data.Length;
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

            public void Close(PeerHandle peer, DisconnectReason reason)
            {
                // UDP 无连接：单个 peer 的"关闭"在 IP 实现里没有内核动作，
                // 只是把句柄从映射里摘掉，免得后续还能往它发。
                if (peer.endpoint != null) handleIds.Remove(peer.endpoint);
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
            }
        }
    }
}
