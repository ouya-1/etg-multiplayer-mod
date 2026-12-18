using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Text;
using EtgMultiplayer;

// R12 合同测试（计划 15.3）。分两半：
//   * "旧逻辑"侧是**真实的**替换前形态——传输细节直接长在业务代码里：没有句柄这一层，
//     地址即身份，物理收包与延迟处理共用一个计数，发送没有 channel 概念。
//   * "新实现"侧是产品里的 `ITransport` / `UdpTransport` 契约。
// 每条先证明旧形态**真的会错**（反例），再证明新实现给出正确结果。不求"新旧数值一样"，
// 求"新实现满足计划写下的那几条性质"。
public static class R12ContractTests
{
    private static int failures;
    private static readonly List<string> lines = new List<string>();

    private static void Check(bool ok, string what)
    {
        lines.Add((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    // R14（计划 5.2）：合同测试里用的发送策略。可靠档按通道取，与产品
    // `TransportPolicyFor` 一致；测试不复制 SDK 常量（那属 native 映射的职责）。
    private static TransportSendPolicy TestPolicy(ChannelId channel)
    {
        TransportSendPolicy policy = default(TransportSendPolicy);
        policy.Channel = channel;
        policy.Delivery = DeliveryKind.UnreliableNoDelay;
        return policy;
    }

    // ---- 旧逻辑侧：把替换前的形态写成可执行的最小复刻 ----------------

    // 替换前：一个 socket 字段 + `IPEndPoint` 当身份。判断"还是不是同一个对端"就是比地址。
    private sealed class LegacyEndpointIdentity
    {
        private readonly List<IPEndPoint> seen = new List<IPEndPoint>();

        public int Register(IPEndPoint ep)
        {
            int index = seen.IndexOf(ep);
            if (index >= 0) return index;
            seen.Add(ep);
            return seen.Count - 1;
        }

        public int Count { get { return seen.Count; } }
    }

    // 替换前：物理收包与"把上一帧存下来的再处理一遍"共用一个计数。
    private sealed class LegacyReceiveAccounting
    {
        public long Received;
        public void FromSocket() { Received++; }
        public void DeferredDrain() { Received++; }   // 这就是缺陷：它不该算物理收包
    }

    // 替换前：发送没有 channel，adapter 也无法按 channel 映射预算。
    private sealed class LegacySender
    {
        public readonly List<string> Sent = new List<string>();
        public void Send(byte[] payload, IPEndPoint to) { Sent.Add("raw:" + payload.Length); }
    }

    // R07（细则 §8）反例：替换前的发送形态只有"整包"入口。offset 从未被使用，
    // 发出去的是 `buffer[0..count)`——长度正常、校验正常，只有内容错。
    private static byte[] LegacyOffsetSend(byte[] buffer, int offset, int count)
    {
        byte[] sent = new byte[count];
        Array.Copy(buffer, 0, sent, 0, count);   // 缺陷就在这一行：源起始位置写死 0
        return sent;
    }

    private static bool SameBytes(byte[] left, byte[] right)
    {
        if (left == null || right == null || left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++)
            if (left[i] != right[i]) return false;
        return true;
    }

    // 环回 UDP 是异步的：给内核一点时间把数据报送上来，最多等 `milliseconds` 毫秒。
    private static ReceivedPacket WaitForPacket(UdpTransport transport, int milliseconds)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (true)
        {
            ReceivedPacket packet;
            if (transport.Receive(out packet) == ReceiveResult.Packet) return packet;
            if (DateTime.UtcNow >= deadline) return null;
            System.Threading.Thread.Sleep(5);
        }
    }

    private static string Describe(ReceivedPacket packet)
    {
        if (packet == null) return "<no packet>";
        StringBuilder text = new StringBuilder();
        text.Append("count=").Append(packet.count).Append(" bytes=");
        for (int i = 0; i < packet.count && i < 8; i++) text.Append(packet.buffer[i]).Append(' ');
        return text.ToString();
    }

    public static int Run(string outDir)
    {
        failures = 0;
        lines.Clear();
        lines.Add("R12 transport boundary contract");

        // ---- U-01：地址不再等于身份（新实现给稳定句柄）----------------
        // 反例：旧形态把"同一个地址"当成"同一个对端"，于是端口重用/地址变更会被当成老熟人。
        LegacyEndpointIdentity legacy = new LegacyEndpointIdentity();
        IPEndPoint epA = new IPEndPoint(IPAddress.Parse("127.0.0.1"), 18177);
        IPEndPoint epB = new IPEndPoint(IPAddress.Parse("127.0.0.1"), 18178);
        int firstA = legacy.Register(epA);
        int secondA = legacy.Register(epA);
        int firstB = legacy.Register(epB);
        Check(firstA == secondA,
            "legacy: same endpoint resolves to the same id (so an address change is invisible)");
        Check(firstB != firstA && legacy.Count == 2,
            "legacy: a different endpoint is a different entry (address IS the identity)");

        // 新实现：句柄是对进程不透明的编号；同一个地址稳定、不同地址必不同。
        UdpTransport transport = new UdpTransport();
        PeerHandle hA1 = transport.HandleFor(epA);
        PeerHandle hA2 = transport.HandleFor(epA);
        PeerHandle hB = transport.HandleFor(epB);
        Check(hA1.IsValid && hA1.Equals(hA2),
            "adapter: the same endpoint keeps one stable handle across calls");
        Check(!hA1.Equals(hB) && !hA2.Equals(hB),
            "adapter: a different endpoint gets a different handle (a new incarnation, never reused)");
        Check(hA1.id != 0,
            "adapter: handles are instance-scoped and never the zero value");
        Check(hA1.ToString().Contains("127.0.0.1") || hA1.ToString().Contains("peer#"),
            "adapter: a handle is printable but opaque to gameplay code");

        // ---- U-02：物理收包只有一个拥有者 ------------------------------
        // 反例：旧形态把 deferred drain 也算成物理收包，读数会虚高，掩盖真实丢包。
        LegacyReceiveAccounting legacyAccounting = new LegacyReceiveAccounting();
        legacyAccounting.FromSocket();
        legacyAccounting.FromSocket();
        legacyAccounting.DeferredDrain();
        Check(legacyAccounting.Received == 3,
            "legacy: deferred draining inflates the physical receive count (measured 3 for 2 real reads)");

        // 新实现：两者分开计，只有真的从 socket 读到才动 PhysicalReceives。
        UdpTransport t2 = new UdpTransport();
        Check(t2.PhysicalReceives == 0 && t2.DeferredDrains == 0,
            "adapter: a fresh transport starts at zero physical receives and zero deferred drains");

        // ---- U-03：未绑定时不返回"成功的空包" --------------------------
        // 反例：旧代码只判 `udp == null`，未绑定/已关闭的传输仍会走到 Receive，得到空数据。
        // R14（计划 5.2）：四态语义下，"adapter 不能继续"是 `Fatal`——既不是"这一帧没包"，
        // 更不能伪装成"收到了一个空包"。
        UdpTransport unbound = new UdpTransport();
        ReceivedPacket packet;
        ReceiveResult got = unbound.Receive(out packet);
        Check(got == ReceiveResult.Fatal && packet == null,
            "adapter: an unbound transport reports Fatal with no packet instead of an empty success (result="
                + got + ")");
        Check(unbound.ReceivesRefusedClosed > 0,
            "adapter: that refusal is counted (refused=" + unbound.ReceivesRefusedClosed + ")");
        Check(unbound.State == TransportState.Closed,
            "adapter: an unbound transport reports Closed, not Listening");

        // 发送方向同理：没有对端就明确报出"这个对端没有可用连接"，不能假装发出去。
        SendResult sendNoPeer = unbound.TrySend(default(PeerHandle), TestPolicy(ChannelId.Event),
            new byte[] { 1, 2, 3 }, 0, 3);
        Check(sendNoPeer == SendResult.NotConnected,
            "adapter: sending with no peer reports NotConnected (result=" + sendNoPeer + ")");
        Check(unbound.SendsNotConnected == 1 && unbound.SendsFailed == 0 && unbound.SendsSent == 0,
            "adapter: that send is counted as NotConnected, never as Failed or Sent (notConnected="
                + unbound.SendsNotConnected + " failed=" + unbound.SendsFailed + ")");

        // ---- U-04：channel 只是映射，adapter 不另造 ledger --------------
        // 反例：旧发送路径没有 channel，只有"一堆字节 + 一个地址"，预算/优先级无处映射。
        LegacySender legacySender = new LegacySender();
        legacySender.Send(new byte[] { 0x10 }, epA);
        Check(legacySender.Sent.Count == 1 && legacySender.Sent[0].StartsWith("raw:"),
            "legacy: the send path carries no channel, so priority and capacity cannot be mapped");

        // 新实现：channel 是显式入参，且四个 channel 都存在、互相可区分。
        ChannelId[] channels = new ChannelId[] {
            ChannelId.Control, ChannelId.State, ChannelId.Event, ChannelId.Bulk };
        HashSet<int> distinct = new HashSet<int>();
        foreach (ChannelId c in channels) distinct.Add((int)c);
        Check(distinct.Count == 4,
            "adapter: four channels are declared and distinct (control/state/event/bulk)");

        // ---- U-05：重复 Dispose 与关闭后使用都安全 ----------------------
        UdpTransport t5 = new UdpTransport();
        t5.Dispose();
        t5.Dispose();   // 第二次不许抛
        Check(t5.State == TransportState.Closed, "adapter: repeated Dispose stays Closed and does not throw");
        ReceivedPacket afterClose;
        ReceiveResult afterCloseResult = t5.Receive(out afterClose);
        Check(afterCloseResult == ReceiveResult.Fatal && afterClose == null,
            "adapter: receiving after Dispose reports Fatal, not silently successful (result="
                + afterCloseResult + ")");
        SendResult afterCloseSend = t5.TrySend(t5.HandleFor(epA), TestPolicy(ChannelId.State),
            new byte[] { 9 }, 0, 1);
        Check(afterCloseSend == SendResult.NotConnected,
            "adapter: sending after Dispose reports NotConnected (result=" + afterCloseSend + ")");

        // ---- U-06：offset 非零时发出的是子段（R07 / 细则 §8）-----------
        // 反例见 `LegacyOffsetSend`：旧形态把 offset 静默丢掉，对端收到的是数组开头。
        // 这里用**真环回 UDP**验证（不是 mock）：先把子段发出去，再从内核读回来比对字节。
        Check(!SameBytes(LegacyOffsetSend(new byte[] { 10, 11, 20, 21 }, 2, 2), new byte[] { 20, 21 }),
            "legacy: the whole-array send entry point ignores the offset and ships [10,11] instead of [20,21]");

        UdpTransport channel = new UdpTransport();
        UdpTransport peerSide = new UdpTransport();
        int peerPort;
        int channelPort;
        System.Net.Sockets.SocketError bindError;
        string bindLog;
        Check(peerSide.TryBind(18390, 16, out peerPort, out bindError, out bindLog)
            && channel.TryBind(18370, 16, out channelPort, out bindError, out bindLog),
            "adapter: both loopback transports bound for the offset case (" + bindLog + ")");
        // 离线夹具只跟本机回环通话，所以它不该绑 0.0.0.0：产品在游戏里必须绑全网卡（要收 LAN 包），
        // 但夹具那样绑会让 Windows 防火墙在**每次**运行时弹出"是否允许 R12Contracts.exe 访问专用/
        // 公共网络"——规则按程序路径记，而本套件每次都编译进新的时间戳目录。这条守卫把"夹具绑了
        // 全网卡"直接判失败，免得又要靠人去点弹窗。
        IPEndPoint channelLocal = (IPEndPoint)channel.Client.Client.LocalEndPoint;
        IPEndPoint peerLocal = (IPEndPoint)peerSide.Client.Client.LocalEndPoint;
        Check(IPAddress.IsLoopback(channelLocal.Address) && IPAddress.IsLoopback(peerLocal.Address),
            "adapter: the offline fixture binds loopback only, so Windows Firewall is never asked for network access (channel="
                + channelLocal + " peer=" + peerLocal + ")");
        IPEndPoint destination = new IPEndPoint(IPAddress.Loopback, peerPort);
        PeerHandle destinationPeer = channel.HandleFor(destination);

        byte[] framed = new byte[] { 10, 11, 20, 21 };
        Check(channel.TrySend(destinationPeer, TestPolicy(ChannelId.Bulk), framed, 2, 2) == SendResult.Sent,
            "adapter: sending a middle subrange reports Sent");
        ReceivedPacket subrange = WaitForPacket(peerSide, 1000);
        Check(subrange != null && subrange.count == 2 && subrange.buffer[0] == 20 && subrange.buffer[1] == 21,
            "adapter: the peer receives buffer[offset..offset+count) == [20,21] (got " + Describe(subrange) + ")");

        Check(channel.TrySend(destinationPeer, TestPolicy(ChannelId.Bulk), framed, 0, 4) == SendResult.Sent,
            "adapter: sending the whole array reports Sent");
        ReceivedPacket whole = WaitForPacket(peerSide, 1000);
        Check(whole != null && whole.count == 4 && whole.buffer[0] == 10 && whole.buffer[3] == 21,
            "adapter: offset = 0 still ships the whole array in order (got " + Describe(whole) + ")");

        // 结尾贴边：offset 指向最后一个字节、count = 1。
        Check(channel.TrySend(destinationPeer, TestPolicy(ChannelId.Bulk), framed, 3, 1) == SendResult.Sent,
            "adapter: a one-byte tail send reports Sent");
        ReceivedPacket tail = WaitForPacket(peerSide, 1000);
        Check(tail != null && tail.count == 1 && tail.buffer[0] == 21,
            "adapter: the tail byte arrives alone (got " + Describe(tail) + ")");

        // 发送之后调用方立刻复用/改数组：到达的必须是发送那一刻的子段。
        byte[] mutate = new byte[] { 7, 8, 9, 10 };
        Check(channel.TrySend(destinationPeer, TestPolicy(ChannelId.Bulk), mutate, 1, 2) == SendResult.Sent,
            "adapter: sending a subrange reports Sent before the caller mutates the array");
        mutate[1] = 99;
        mutate[2] = 99;
        ReceivedPacket snapshot = WaitForPacket(peerSide, 1000);
        Check(snapshot != null && snapshot.count == 2 && snapshot.buffer[0] == 8 && snapshot.buffer[1] == 9,
            "adapter: mutating the caller's array afterwards does not change what arrived (got "
                + Describe(snapshot) + ")");

        // 边界拒绝：负 offset、越过结尾、负 count。
        long refusedBefore = channel.SendsInvalidPackets;
        Check(channel.TrySend(destinationPeer, TestPolicy(ChannelId.Bulk), framed, -1, 2) == SendResult.InvalidPacket,
            "adapter: a negative offset is refused as InvalidPacket");
        Check(channel.TrySend(destinationPeer, TestPolicy(ChannelId.Bulk), framed, 3, 2) == SendResult.InvalidPacket,
            "adapter: a subrange that overruns the buffer is refused as InvalidPacket");
        Check(channel.TrySend(destinationPeer, TestPolicy(ChannelId.Bulk), framed, 0, -1) == SendResult.InvalidPacket,
            "adapter: a negative count is refused as InvalidPacket");
        Check(channel.SendsInvalidPackets == refusedBefore + 3 && channel.SendsSent == 4,
            "adapter: refusals are counted and never reach the socket (invalid=" + channel.SendsInvalidPackets
                + " sent=" + channel.SendsSent + ")");
        Check(WaitForPacket(peerSide, 150) == null,
            "adapter: nothing arrives for the refused calls");
        channel.Dispose();
        peerSide.Dispose();

        // ---- 契约表本身：接口形状必须与计划 15.1/15.2 一致 -------------
        Type iface = typeof(ITransport);
        Check(iface.IsInterface, "contract: ITransport is an interface");
        Check(iface.GetProperty("State") != null && iface.GetProperty("MaxDatagramBytes") != null,
            "contract: ITransport exposes State and MaxDatagramBytes");
        Check(iface.GetMethod("Receive") != null && iface.GetMethod("TrySend") != null
            && iface.GetMethod("Close") != null,
            "contract: ITransport exposes Receive/TrySend/Close");
        // R14（计划 5.2）：`PendingBytes` 退出控制流契约——它不再是接口成员。
        Check(iface.GetProperty("PendingBytes") == null,
            "contract: PendingBytes is out of the ITransport control-flow contract (plan 5.2)");
        Check(iface.GetMethod("Receive").ReturnType == typeof(ReceiveResult),
            "contract: Receive returns the four-state ReceiveResult");
        Check(iface.GetMethod("TrySend").GetParameters()[1].ParameterType == typeof(TransportSendPolicy),
            "contract: TrySend takes a TransportSendPolicy instead of a bare ChannelId");
        // R14（计划 5.1/5.2）：新值只能追加，既有数值不许被重排（wire/ABI 都是按数取值的）。
        Check((int)TransportState.Closed == 0 && (int)TransportState.Listening == 1
            && (int)TransportState.Connected == 2 && (int)TransportState.Failed == 3
            && (int)TransportState.Connecting == 4,
            "contract: Connecting is appended at 4 without renumbering the existing states (plan 5.1)");
        Check((int)SendResult.Sent == 0 && (int)SendResult.Dropped == 1 && (int)SendResult.Failed == 2
            && (int)SendResult.BufferConsumed == 3 && (int)SendResult.WouldBlock == 4
            && (int)SendResult.NotConnected == 5 && (int)SendResult.InvalidPacket == 6,
            "contract: the three new SendResult values are appended after the existing four (plan 5.2)");
        Check((int)ReceiveResult.Empty == 0 && (int)ReceiveResult.Packet == 1
            && (int)ReceiveResult.Rejected == 2 && (int)ReceiveResult.Fatal == 3,
            "contract: ReceiveResult declares empty/packet/rejected/fatal in that order");
        Check(Enum.GetValues(typeof(DeliveryKind)).Length == 4
            && (int)DeliveryKind.Unreliable == 0 && (int)DeliveryKind.UnreliableNoDelay == 1
            && (int)DeliveryKind.Reliable == 2 && (int)DeliveryKind.ReliableNoNagle == 3,
            "contract: DeliveryKind declares the four plan delivery kinds in order");
        FieldInfo policyChannel = typeof(TransportSendPolicy).GetField("Channel");
        FieldInfo policyDelivery = typeof(TransportSendPolicy).GetField("Delivery");
        Check(policyChannel != null && policyChannel.FieldType == typeof(ChannelId)
            && policyDelivery != null && policyDelivery.FieldType == typeof(DeliveryKind),
            "contract: TransportSendPolicy carries a ChannelId and a DeliveryKind");
        Check(typeof(IDisposable).IsAssignableFrom(iface),
            "contract: ITransport is IDisposable (plan 15.1)");
        Type adapter = typeof(UdpTransport);
        Check(adapter.FullName == "EtgMultiplayer.UdpTransport" && adapter.IsNotPublic && adapter.IsSealed
            && typeof(IPacketRecycler).IsAssignableFrom(adapter) && typeof(IReceiveBacklogProbe).IsAssignableFrom(adapter),
            "contract: namespace-internal sealed UDP adapter retains recycling and backlog interfaces");
        Check(typeof(UdpTransport).GetInterface("ITransport") != null,
            "contract: the UDP adapter implements ITransport");

        // 计划 15.1 要求 `ReceivedPacket` 带"真实 sender、receivedAt、完整长度"。
        Type rp = typeof(ReceivedPacket);
        Check(rp.GetField("sender") != null && rp.GetField("receivedAt") != null
            && rp.GetField("count") != null && rp.GetField("synthetic") != null,
            "contract: ReceivedPacket carries sender, receivedAt, full length and a synthetic flag");

        System.IO.File.WriteAllLines(System.IO.Path.Combine(outDir, "r12-contract.log"),
            lines.ToArray(), new UTF8Encoding(false));
        return failures;
    }

    public static string Report()
    {
        StringBuilder sb = new StringBuilder();
        foreach (string line in lines) sb.AppendLine(line);
        return sb.ToString();
    }
}
