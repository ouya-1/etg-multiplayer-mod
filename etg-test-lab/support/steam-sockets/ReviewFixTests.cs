using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;

namespace EtgMultiplayer.SteamSocketsTests
{
    /// <summary>
    /// 审查建议（`docs/SteamNetworkingSockets迁移审查建议_2026-09-28.md`）R01–R09 的回归用例。
    /// 用例号沿用 Adapter 段（A25 起），因为 runner 的 `-Case` 过滤只接受 `^[FCNA]\d{2}$`；
    /// 细则文档里的 C1–C6 分组编号记在每条用例的 `Requirement` 字段（如 `review-R01`）。
    ///
    /// 诚实边界与 `AdapterTests` 相同：DTO 级假 bridge，无 Steam、无 relay、无真句柄复用。
    /// 这些用例证明的是"缺陷的症状在 adapter 层已被消除"，不是"真机双账号已验证"。
    /// </summary>
    internal static class ReviewFixTests
    {
        // ---------------------------------------------------------------- 用例清单

        internal static List<TestCase> All()
        {
            List<TestCase> cases = new List<TestCase>();
            cases.Add(new TestCase("A25", "review-R01",
                "an uninitialised event slot is refused before a single event is written", CaseA25));
            cases.Add(new TestCase("A26", "review-R01",
                "the product pump declares its slot size and still delivers events", CaseA26));
            cases.Add(new TestCase("A27", "review-R01",
                "a failed pump is latched, reported and blocks further work", CaseA27));
            cases.Add(new TestCase("A28", "review-R02",
                "the request under admission is excluded from the duplicate lookup", CaseA28));
            cases.Add(new TestCase("A29", "review-R03",
                "connection tokens come from native and stale callbacks cannot drive a live record", CaseA29));
            cases.Add(new TestCase("A30", "review-R04",
                "a vanished native object ends its record once and drops the peer's staged packets", CaseA30));
            cases.Add(new TestCase("A31", "review-R04",
                "a close against a handle that changed owner is refused and never touches the raw handle", CaseA31));
            cases.Add(new TestCase("A32", "review-R04",
                "a listener that native refuses to close is not reported as a clean close", CaseA32));
            cases.Add(new TestCase("A33", "review-R04",
                "the aggregate state keeps the fixed priority: listener, then fatality, then disposal", CaseA33));
            cases.Add(new TestCase("A34", "review-R06",
                "every documented SDK send result maps to the documented managed result", CaseA34));
            cases.Add(new TestCase("A35", "review-R06",
                "TrySend splits queue-full, designed drops and true failures without collapsing them", CaseA35));
            cases.Add(new TestCase("A36", "review-R08",
                "an unusable slot in the batch is refused while the usable one is attributed and delivered", CaseA36));
            cases.Add(new TestCase("A37", "review-R08",
                "a whole batch of unusable slots is counted as consumed and never delivered", CaseA37));
            cases.Add(new TestCase("A38", "review-R08",
                "a packet staged before the local close is never handed to the game afterwards", CaseA38));
            cases.Add(new TestCase("A44", "plan-9.3",
                "the opcode policy table is complete, legal, and the only source of send policy", CaseA44));
            cases.Add(new TestCase("A45", "plan-8.4",
                "peer congestion is a state with a hold window, cleared by one successful send", CaseA45));
            cases.Add(new TestCase("A46", "plan-8.4",
                "loss tolerance follows the policy table: only unreliable no-delay rows may be dropped", CaseA46));
            cases.Add(new TestCase("A47", "plan-10.2",
                "per-connection realtime stats are sampled at 1Hz and pause a slow peer with hysteresis", CaseA47));
            cases.Add(new TestCase("A48", "plan-10.2",
                "a degraded or vanished realtime reading is legal, visible, and never releases a pause", CaseA48));
            cases.Add(new TestCase("A49", "plan-10.2",
                "the per-peer local pending-submit ledger refuses new bytes at the hard cap and has hysteresis", CaseA49));
            cases.Add(new TestCase("A50", "plan-10.3",
                "a per-peer baseline transfer advances only on acceptance and keeps a slow peer to its own stream", CaseA50));
            cases.Add(new TestCase("A51", "plan-10.3",
                "every way a baseline transfer can be refused is accounted by reason and leaves no half-open state", CaseA51));
            cases.Add(new TestCase("A52", "plan-10.5",
                "duplicate checkpoint passes are suppressed on a healthy Sockets connection and kept elsewhere", CaseA52));
            cases.Add(new TestCase("A57", "plan-14.1-T08",
                "a listener creation failure is reported without leaving a half-open listener or poll group", CaseA57));
            cases.Add(new TestCase("A58", "plan-14.1-T11",
                "a queued 80 byte and a full-budget 1200 byte message both arrive whole and attributed", CaseA58));
            cases.Add(new TestCase("A59", "plan-14.1-T13",
                "a sustained stream of illegal slots is refused inside the receive budget and never becomes a fault", CaseA59));
            cases.Add(new TestCase("A60", "plan-14.1-T05",
                "a callback without user data is settled by the live object query instead of the snapshot", CaseA60));
            cases.Add(new TestCase("A61", "plan-14.1-T15",
                "negative send results are mapped and their message ownership is accounted, never as accepted", CaseA61));
            cases.Add(new TestCase("A62", "plan-14.1-T18",
                "one back-pressured peer does not stop Control or State from reaching another peer", CaseA62));
            cases.Add(new TestCase("A63", "plan-14.1-T28",
                "a saturated callback queue drops the oldest events and still lets the pending connection be accepted", CaseA63));
            cases.Add(new TestCase("A64", "plan-14.1-T10",
                "the product envelope decoder refuses every malformed datagram by name and keeps the length budget", CaseA64));
            cases.Add(new TestCase("A65", "review-S3-02",
                "teardown and stale-registration retirement both classify by the owner token, never by the raw handle", CaseA65));
            cases.Add(new TestCase("A66", "plan-7.9.4-L01",
                "the realtime stats request asks for the connected lane count, never for the DTO's array capacity", CaseA66));
            return cases;
        }

        // ---------------------------------------------------------------- 夹具

        private static SteamSocketsTransport New(FakeBridge fake, ManualClock clock)
        {
            return new SteamSocketsTransport(fake.Exports, FakeBridge.Token, delegate { return clock.Seconds; });
        }

        private static TransportSendPolicy Policy(ChannelId channel, DeliveryKind delivery)
        {
            TransportSendPolicy policy = new TransportSendPolicy();
            policy.Channel = channel;
            policy.Delivery = delivery;
            return policy;
        }

        // ---------------------------------------------------------------- R01

        // 缺陷的最小见证（审查 W01）：旧产品代码把**零初始化**的 EgmNetEvent 交给 EgmNet_DrainEvents，
        // 还声称 maxEvents=32。真 bridge 在写入任何一条事件之前就会因为"槽位声明的 structSize 小于
        // sizeof(EgmNetEvent)"返回 -10；adapter 旧实现只把它记进 BridgeErrors 后静默 break。
        // 这条用例把"闸门"本身钉住：假件与真件同一道闸，产品修好与否都能复现这个 -10。
        private static void CaseA25()
        {
            FakeBridge fake = new FakeBridge();
            EgmNetEvent slot = new EgmNetEvent();
            int count = -1;

            int result = fake.Exports.EgmNet_DrainEvents(FakeBridge.Token, ref slot, 1, ref count);

            Assert.Equal((int)EgmNetResult.EGMT_ERR_BUFFER_TOO_SMALL, result,
                "a zero-initialised slot must be refused the same way the native bridge refuses it");
            Assert.Equal(1, fake.DrainSizeRejections, "the refusal must come from the slot-size gate");
            Assert.Equal(0, count, "a refused drain must not report a single event");
            Assert.Equal(0u, fake.LastDrainOfferedStructSize, "the witness must come from an uninitialised slot");
        }

        // 修复的直接观察点：产品泵每次调用前必须把自己槽位的 structSize 写成 DTO 的实际尺寸，
        // 否则真 bridge 只会回 -10（A25）。这里用假件的读数证明"声明了尺寸"，并证明正常交付没被弄丢。
        private static void CaseA26()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen: " + error);

            uint listener = fake.LastListener();
            FakeBridge.Conn conn = fake.OfferIncoming(listener, FixtureEnvironment.Host);

            transport.PumpEvents();
            Assert.True(fake.DrainCalls >= 2, "a pump call drains until the native queue reports empty");
            Assert.Equal(0, fake.DrainSizeRejections, "the product must never be refused by the slot gate");
            Assert.Equal(fake.EventSizeBytes, (int)fake.LastDrainOfferedStructSize,
                "the slot must declare the DTO's real size, not zero");
            Assert.True(!transport.HasFatalError, "a successful drain must not fault the transport");
            Assert.Equal(0L, transport.BridgeErrors, "a successful drain must not count a bridge error");
            Assert.Equal(0L, transport.EventsContradicted, "a plain inbound event is not a contradiction");

            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the inbound event must still be delivered");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "the delivered event kind");
            Assert.Equal(1L, transport.EventsPumped, "the delivered event must be counted once");

            // R03（细则 §4.3 步骤 6）：入站连接在业务层接受之前，native 报 Connected 只能被记为
            // 矛盾、不推进状态 —— 所以这条用例先 accept，再看状态变化能不能送达。
            Assert.True(transport.TryAcceptIncoming(ev.Peer, out error), "accept the claimed request: " + error);

            // 每次调用都要重新声明（不能只在构造时写一次）：第二条事件走同一条路。
            fake.MakeConnected(conn);
            int callsBefore = fake.DrainCalls;
            transport.PumpEvents();
            Assert.True(fake.DrainCalls > callsBefore, "the second pump must drain again");
            Assert.Equal(fake.EventSizeBytes, (int)fake.LastDrainOfferedStructSize,
                "the slot size is declared on every call, not only the first");
            Assert.True(transport.TryDequeueEvent(out ev), "the state change must be delivered");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "the delivered event kind");
            Assert.True(!transport.HasFatalError, "the transport must stay healthy");
        }

        // 修复的第二半：泵失败必须**上报**并且**闩锁**。旧实现的观察点（审查 W01）是 -10 只进
        // BridgeErrors，会话继续等到 20 秒连接超时；这里要求：状态置 Failed、错误文本点名导出、
        // 泵时间戳照记、闸门之后的每一次泵/新工作都不再碰 native。
        private static void CaseA27()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            clock.Advance(2.0);
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen: " + error);

            fake.FailExport = "EgmNet_DrainEvents";
            fake.FailExportCode = (int)EgmNetResult.EGMT_ERR_BUFFER_TOO_SMALL;
            transport.PumpEvents();

            Assert.True(transport.HasFatalError, "a refused drain must fault the transport");
            Assert.Equal(TransportState.Failed, transport.State, "the aggregate state must be Failed");
            Assert.Equal(1L, transport.BridgeErrors, "the native failure must be counted");
            Assert.Equal(2000L, transport.LastCallbackPumpMs,
                "the pump timestamp is recorded even when the native call fails");
            Assert.True(transport.LastError.IndexOf("DrainEvents") >= 0,
                "the error must name the failing call: " + transport.LastError);
            Assert.True(transport.LastError.IndexOf("EGMT_ERR_BUFFER_TOO_SMALL") >= 0,
                "the error must carry the native result code: " + transport.LastError);

            int calls = fake.DrainCalls;
            transport.PumpEvents();
            Assert.Equal(calls, fake.DrainCalls, "a faulted transport must not call native again");
            Assert.Equal(TransportState.Failed, transport.State, "the fault must survive a later pump");

            Assert.True(!transport.BeginListen(17, 2, out error),
                "a faulted transport must not open another listener");
            Assert.True(error.IndexOf("faulted") >= 0, "the refusal must explain the latch: " + error);
            PeerHandle peer;
            Assert.True(!transport.BeginConnect(FixtureEnvironment.ClientA, 17, 2, 1, out peer, out error),
                "a faulted transport must not start another connection");

            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Fatal, transport.Receive(out packet),
                "receiving on a faulted transport must report Fatal");
            Assert.Equal(SendResult.NotConnected,
                transport.TrySend(default(PeerHandle), Policy(ChannelId.Control, DeliveryKind.Reliable),
                    new byte[8], 0, 8),
                "sending on a faulted transport must be refused");
            Assert.Equal(1L, transport.SendsNotConnected, "the refusal must be counted");
        }

        // 审查 R02（细则 §2）：入站请求在记录表里**自己也算一条**（状态 Connecting），准入判定若不把
        // 它排除掉，第一个入站请求就会被自己判成"重复连接"而拒掉。这条用例把两种语义的差别钉在
        // adapter 的判定函数上，并按 bridge 的调用形式跑完整流程：首个请求被接受、真正的重复被拒、
        // 原连接不受影响。
        private static void CaseA28()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen: " + error);
            uint listener = fake.LastListener();

            FakeBridge.Conn first = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the first inbound request was not reported");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "the first event kind");

            // 缺陷机制：老重载（不排除自己）必然把"刚报出来的这条请求"报成已有活跃连接——
            // bridge 旧代码正是拿它做准入，于是首个入站请求永远被拒。
            PeerHandle existing;
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.Host, out existing),
                "the reported request is itself in the record table (that is the whole defect)");
            Assert.Equal(ev.Peer.id, existing.id, "the old overload must report the request itself");

            // 修好的判定：把自己排除掉之后，不存在别的活跃连接。
            Assert.True(!transport.HasLivePeerForSteamId(FixtureEnvironment.Host, ev.Peer, out existing),
                "excluding the request under admission must report no duplicate");
            Assert.Equal(0, existing.id, "a refused lookup must hand back an empty handle");

            // 首个请求照常 accept + Connected（= bridge 准入路径的后续两步）。
            Assert.True(transport.TryAcceptIncoming(ev.Peer, out error), "accept failed: " + error);
            fake.MakeConnected(first);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the accepted peer never reported Connected");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "connected event kind");
            PeerHandle accepted = ev.Peer;

            // 第二个入站请求：同 SteamID 的**真**重复，排除自己后仍必须查到第一条。
            FakeBridge.Conn second = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the second inbound request was not reported");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "the second event kind");
            PeerHandle duplicate = ev.Peer;
            Assert.True(duplicate.id != accepted.id, "the duplicate must be a distinct connection");
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.Host, duplicate, out existing),
                "a real duplicate must still be detected");
            Assert.Equal(accepted.id, existing.id, "the lookup must report the established connection");

            // 表里有两条同 SteamID 的活跃记录时，排除任意一条都必须找到另一条：写成
            // `HasLivePeerForSteamId(...) && existing != excludedPeer` 会在字典先命中被排除者时漏判。
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.Host, accepted, out existing),
                "excluding the established connection must still find the pending request");
            Assert.Equal(duplicate.id, existing.id, "the lookup must find the other live record");

            // bridge 对重复连接的处理是"显式关闭"：原连接（以及它的聚合口径）都不得受影响。
            transport.Close(duplicate, DisconnectReason.LocalClose);
            Assert.True(transport.IsPeerConnected(accepted), "refusing the duplicate must not touch the original");
            // R04（细则 §5.3）：主机带着 listener 时聚合状态是 Listening，"这条连接还活着"由
            // IsPeerConnected / Connections 表达，不再由聚合状态代替。
            Assert.Equal(TransportState.Listening, transport.State,
                "the host must keep its listener state while the original connection stays up");
            Assert.Equal(1, transport.GetStats().Connections, "exactly one connection must remain");
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.Host, default(PeerHandle), out existing),
                "the original connection must stay live after the duplicate is closed");
            Assert.Equal(accepted.id, existing.id,
                "only the original connection may remain in the record table");
        }

        // ---------------------------------------------------------------- R03/R04

        private static PeerHandle Dial(FakeBridge fake, SteamSocketsTransport transport, ulong steamId,
            long operation, long attempt)
        {
            string error = "";
            PeerHandle peer;
            Assert.True(transport.BeginConnect(steamId, 17, operation, attempt, out peer, out error),
                "begin connect: " + error);
            FakeBridge.Conn conn = fake.LastConnection();
            fake.MakeConnected(conn);
            transport.PumpEvents();
            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the dial never reported Connected");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "the dial event kind");
            return peer;
        }

        // R03（细则 §3.3/§4.1）：连接 token 由 native 发放、互不相同，而且**不能**拿 context token 顶替；
        // 负 listenerTag / 0 / 别的连接的旧 token 这类历史快照都不允许驱动当前记录 —— SDK 会把
        // 入队当时的 user data 留在回调里，所以"旧回调带着旧 token"是**会真的发生**的场面。
        private static void CaseA29()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            PeerHandle first = Dial(fake, transport, FixtureEnvironment.Host, 8, 1);
            ulong tokenA = fake.LastAllocatedToken;
            FakeBridge.Conn connA = fake.LastConnection();
            PeerHandle second = Dial(fake, transport, FixtureEnvironment.Host, 9, 1);
            ulong tokenB = fake.LastAllocatedToken;
            FakeBridge.Conn connB = fake.LastConnection();

            Assert.True(tokenA > 0UL && tokenB > 0UL, "every connection gets a positive token");
            Assert.True(tokenA != tokenB, "two connections must not share a token");
            Assert.True(tokenA != FakeBridge.Token && tokenB != FakeBridge.Token,
                "the context token must not double as a connection token");

            transport.Close(first, DisconnectReason.LocalClose);
            Assert.Equal(1, fake.CloseCheckedCalls, "the close must go through the checked export");
            Assert.Equal(tokenA, fake.LastCheckedExpectedToken, "the checked close must name the record's token");

            long staleBefore = transport.EventsStale;
            long contradictedBefore = transport.EventsContradicted;
            long reconciledBefore = transport.EventsReconciled;

            // a) 已释放句柄上的旧回调（带着自己的旧 token）：句柄现在不可采纳。
            fake.QueueState(connA.Handle, Net.Connected, Net.ClosedByPeer, 1000, FixtureEnvironment.Host, 0,
                (long)tokenA, "old");
            // b) 当前连接上带着**另一条**连接的 token：user-data 闸门必须挡掉。
            fake.QueueState(connB.Handle, Net.Connected, Net.ClosedByPeer, 1000, FixtureEnvironment.Host, 0,
                (long)tokenA, "wrong-token");
            // c) 当前连接上带着裸 listenerTag（非法的 0 之上、负数的旧快照）：同样挡掉。
            fake.QueueState(connB.Handle, Net.Connected, Net.ClosedByPeer, 1000, FixtureEnvironment.Host, 0,
                -2L, "listener-tag");
            clock.Advance(1d);
            transport.PumpEvents();

            SteamPeerEvent ev;
            Assert.True(!transport.TryDequeueEvent(out ev), "no stale callback may drive a state change");
            Assert.True(transport.IsPeerConnected(second), "an old callback must not terminate the live connection");
            Assert.Equal(0, connB.CloseCalls, "a stale callback must not close the live connection");
            Assert.Equal(staleBefore + 2L, transport.EventsStale,
                "a wrong user data on a bound record is a generation problem (two of the three callbacks)");
            Assert.Equal(contradictedBefore + 1L, transport.EventsContradicted,
                "a released handle is not adoptable any more");
            // 被挡掉的三条回调都不算对账；这一轮唯一一次刷新来自已到期的有界对账。
            Assert.Equal(reconciledBefore + 1L, transport.EventsReconciled,
                "only the bounded reconciliation may refresh a live record in this pump");
        }

        // R04（细则 §4.3 "Gone" / §5.2）：对象在 native 侧无声消失（没有回调）时，记录必须被摘掉、
        // 业务终止只发一次、checked close 仍然发一次（那是释放句柄的唯一途径），并且**该 peer 的暂存包
        // 必须一起作废** —— 否则上层会拿到一条已经结束的连接的数据。
        private static void CaseA30()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen: " + error);
            uint listener = fake.LastListener();

            FakeBridge.Conn conn = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the inbound request was not reported");
            Assert.True(transport.TryAcceptIncoming(ev.Peer, out error), "accept failed: " + error);
            fake.MakeConnected(conn);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the accepted peer never reported Connected");

            // 收下两条消息、只取走第一条：另一条留在 adapter 的 staging 里。
            fake.PushMessage(fake.LastPollGroup(), conn.Handle, FakeBridge.Payload(8, 1), 0, 0);
            fake.PushMessage(fake.LastPollGroup(), conn.Handle, FakeBridge.Payload(8, 2), 0, 0);
            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the first staged message");

            // 对象直接消失：既没有终态回调，也不再有可查询的连接信息。
            fake.VanishConnection(conn.Handle);
            Assert.True(fake.Find(conn.Handle) == null, "the live object must be gone for this case");
            long closeCheckedBefore = fake.CloseCheckedCalls;
            clock.Advance(1d);
            transport.PumpEvents();

            Assert.True(transport.TryDequeueEvent(out ev), "a vanished object must still end its business record");
            Assert.Equal(SteamPeerEventKind.Failed, ev.Kind,
                "an inbound record that vanished without being closed is a failure");
            Assert.True(!transport.TryDequeueEvent(out ev), "the terminal event may only be delivered once");
            Assert.Equal(1L, fake.CloseCheckedCalls - closeCheckedBefore, "the checked close is issued exactly once");
            Assert.Equal(0, transport.GetStats().Connections, "the record must be dropped after the object vanished");
            Assert.Equal(ReceiveResult.Empty, transport.Receive(out packet),
                "a packet staged for a released peer must not be delivered");
        }

        // R04（细则 §3.5/§5.1）：句柄被 SDK 复用（同一 raw handle 现在属于别人）时，关闭必须被 native
        // 拒绝 —— adapter 只能摘掉自己的记录，绝不能真的把别人的对象关掉。
        private static void CaseA31()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 8, 1);
            FakeBridge.Conn conn = fake.LastConnection();
            ulong token = fake.LastAllocatedToken;

            // 模拟句柄被复用：同一个句柄的 user data 换成了新主人的 token。
            conn.UserData = (long)(token + 777UL);
            long contradictedBefore = transport.EventsContradicted;

            transport.Close(peer, DisconnectReason.LocalClose);

            Assert.Equal(1, fake.CloseCheckedCalls, "the close must still be attempted through the checked export");
            Assert.Equal(token, fake.LastCheckedExpectedToken, "the attempt must name the record's own token");
            Assert.Equal(0, conn.CloseCalls, "native must refuse to close a connection that changed owner");
            Assert.True(fake.Find(conn.Handle) != null, "the foreign object must survive untouched");
            Assert.Equal(contradictedBefore + 1L, transport.EventsContradicted,
                "a refused close means the record was proven foreign");
            Assert.Equal(0, transport.GetStats().Connections,
                "the record must be dropped once it is proven foreign");
            Assert.True(!transport.IsPeerConnected(peer), "the peer handle must not report a connection any more");
        }

        // R04（细则 §5.3 第 4 条）：native 拒绝关闭 listener 时不能"当作已经归零"：句柄保留、错误计数、
        // 聚合状态不谎报 Closed；重试成功之后才真的 Closed。
        private static void CaseA32()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen: " + error);
            uint listener = fake.LastListener();
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 8, 1);
            FakeBridge.Conn conn = fake.LastConnection();

            fake.FailExport = "EgmNet_CloseListenSocket";
            fake.FailExportCode = (int)EgmNetResult.EGMT_ERR_INTERNAL;
            transport.CloseAll(DisconnectReason.LocalClose);

            Assert.Equal(1, conn.CloseCalls, "the peer must still be closed exactly once");
            Assert.Equal(0, transport.GetStats().Connections, "no record may survive a CloseAll");
            Assert.True(fake.HasListener(listener), "a listener native refused to close must stay open");
            Assert.True(transport.BridgeErrors >= 1L, "the refused close must be counted, not swallowed");
            Assert.Equal(TransportState.Listening, transport.State,
                "the transport must not claim a clean close while its listener is still open");
            Assert.True(!transport.IsPeerConnected(peer), "the connection is gone even when the listener lingers");

            // 重试成功：句柄才真的消失，状态才回到 Closed。
            fake.FailExport = "";
            transport.CloseAll(DisconnectReason.LocalClose);
            Assert.True(!fake.HasListener(listener), "the retry must close the listener once native accepts");
            Assert.Equal(TransportState.Closed, transport.State, "a completed close must report Closed");

            transport.Dispose();
            Assert.Equal(TransportState.Closed, transport.State, "Dispose must stay Closed");
        }

        // R04（细则 §5.3 优先级）：listener 存在 ⇒ Listening（主机掉一个客户端不改变这一点）；
        // 泵故障 ⇒ Failed 压过 listener；Dispose ⇒ Closed 压过故障。
        private static void CaseA33()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen: " + error);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 8, 1);
            Assert.Equal(TransportState.Listening, transport.State, "a listening host reports Listening");

            // 主机失去一个客户端：聚合状态仍然是 Listening，连接数才是"还剩几条"。
            transport.Close(peer, DisconnectReason.LocalClose);
            transport.PumpEvents();
            Assert.Equal(0, transport.GetStats().Connections, "the client is gone");
            Assert.Equal(TransportState.Listening, transport.State,
                "losing one client must not change the host's Listening state");

            // 泵故障压过 listener。
            fake.FailExport = "EgmNet_DrainEvents";
            fake.FailExportCode = (int)EgmNetResult.EGMT_ERR_BUFFER_TOO_SMALL;
            transport.PumpEvents();
            Assert.True(transport.HasFatalError, "the failed pump must be latched");
            Assert.Equal(TransportState.Failed, transport.State, "fatality must outrank the listener");

            // 释放压过故障。
            transport.Dispose();
            Assert.Equal(TransportState.Closed, transport.State, "disposal must outrank the fatal latch");
        }

        // R06（细则 §7.1）：映射表逐值钉住。数值不是本仓库自定，而是 SDK 头里的 EResult
        // （native/steamnet_bridge/include/steam/steamclientpublic.h:19  NoConnection = 3
        //   :24 InvalidParam = 8、:27 InvalidState = 11、:41 LimitExceeded = 25、:57 Ignored = 41），
        // 注释里带行号，后来的人可以一眼核对"为什么是 -41 而不是别的"。
        private static void CaseA34()
        {
            // > 0：消息号 ⇒ 已经交给运行时。
            Assert.Equal(SendResult.Sent,
                SteamSocketsTransport.MapSdkSendResult(1L, DeliveryKind.Reliable), "the first message number");
            Assert.Equal(SendResult.Sent,
                SteamSocketsTransport.MapSdkSendResult(long.MaxValue, DeliveryKind.UnreliableNoDelay),
                "any positive value is a message number, whatever the delivery");

            // 0：entryCount = 1 时"没尝试"只可能来自同批次前一条失败 ⇒ 契约异常，不是队列满。
            Assert.Equal(SendResult.Failed,
                SteamSocketsTransport.MapSdkSendResult(0L, DeliveryKind.Reliable),
                "a zero result on a single-entry send is a contract violation, not back-pressure");

            // -k_EResultLimitExceeded(25)：发送队列已满 ⇒ 背压，调用方稍后重试。
            Assert.Equal(SendResult.WouldBlock,
                SteamSocketsTransport.MapSdkSendResult(-25L, DeliveryKind.Reliable), "-k_EResultLimitExceeded");

            // -k_EResultNoConnection(3) / -k_EResultInvalidState(11)：这条连接现在不能用。
            Assert.Equal(SendResult.NotConnected,
                SteamSocketsTransport.MapSdkSendResult(-3L, DeliveryKind.Reliable), "-k_EResultNoConnection");
            Assert.Equal(SendResult.NotConnected,
                SteamSocketsTransport.MapSdkSendResult(-11L, DeliveryKind.Reliable), "-k_EResultInvalidState");

            // -k_EResultInvalidParam(8)：句柄不合法或单条过大 ⇒ 包/策略本身有问题。
            Assert.Equal(SendResult.InvalidPacket,
                SteamSocketsTransport.MapSdkSendResult(-8L, DeliveryKind.Reliable), "-k_EResultInvalidParam");

            // -k_EResultIgnored(41)：只有"用了 NoDelay 且消息被丢弃"才是按设计丢弃；
            // 同一个 EResult 落到可靠投递就是失败，不能跟着混过去。
            Assert.Equal(SendResult.Dropped,
                SteamSocketsTransport.MapSdkSendResult(-41L, DeliveryKind.UnreliableNoDelay),
                "-k_EResultIgnored on an unreliable no-delay send");
            Assert.Equal(SendResult.Failed,
                SteamSocketsTransport.MapSdkSendResult(-41L, DeliveryKind.Reliable),
                "the same EResult on a reliable send is a failure, not a designed drop");

            // 未列出的 EResult（例如 -k_EResultFail = 2）一律 Failed：不猜。
            Assert.Equal(SendResult.Failed,
                SteamSocketsTransport.MapSdkSendResult(-2L, DeliveryKind.Reliable), "-k_EResultFail");
        }

        // R06（细则 §7.1）：映射落到真实的 TrySend 分账上。旧实现在这里把 0 当成队列满、
        // 把一切负值记成 SendsFailed —— "队列满"和"连接没了"和"包不合法"在读数里分不出来。
        private static void CaseA35()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 12, 1);
            byte[] payload = FakeBridge.Payload(8, 1);

            // -k_EResultLimitExceeded ⇒ WouldBlock：是背压，不是失败。
            fake.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
            Assert.Equal(SendResult.WouldBlock,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), payload, 0, payload.Length),
                "a full send queue must surface as back-pressure");
            Assert.Equal(-25L, transport.LastSdkSendResult, "the raw SDK result must stay readable");
            Assert.Equal(1L, transport.SendsWouldBlock, "blocked sends are counted apart");
            Assert.Equal(0L, transport.SendsFailed, "a full queue is not a send failure");

            // -k_EResultIgnored + NoDelay ⇒ Dropped（按设计丢掉），不算失败。
            fake.Script_Send = FakeBridge.SendOutcome.Ignored;
            Assert.Equal(SendResult.Dropped,
                transport.TrySend(peer, Policy(ChannelId.State, DeliveryKind.UnreliableNoDelay), payload, 0,
                    payload.Length),
                "an unreliable no-delay send may be dropped by design");
            Assert.Equal(-41L, transport.LastSdkSendResult, "the raw SDK result must stay readable");
            Assert.Equal(1L, transport.SendsDropped, "designed drops are counted apart");
            Assert.Equal(0L, transport.SendsFailed, "a designed drop is not a failure");

            // 同一个 EResult 落到可靠投递 ⇒ Failed。
            fake.Script_Send = FakeBridge.SendOutcome.Ignored;
            Assert.Equal(SendResult.Failed,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), payload, 0, payload.Length),
                "the same EResult on a reliable send must not be reported as a designed drop");
            Assert.Equal(1L, transport.SendsDropped, "the drop counter must not move for a reliable send");
            Assert.Equal(1L, transport.SendsFailed, "a reliable send that native ignored is a failure");

            // -k_EResultNoConnection / -k_EResultInvalidState ⇒ NotConnected。
            fake.Script_Send = FakeBridge.SendOutcome.NoConnection;
            Assert.Equal(SendResult.NotConnected,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), payload, 0, payload.Length),
                "-k_EResultNoConnection");
            fake.Script_Send = FakeBridge.SendOutcome.InvalidState;
            Assert.Equal(SendResult.NotConnected,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), payload, 0, payload.Length),
                "-k_EResultInvalidState");
            Assert.Equal(2L, transport.SendsNotConnected, "both shapes are counted as not connected");

            // -k_EResultInvalidParam ⇒ InvalidPacket。
            fake.Script_Send = FakeBridge.SendOutcome.InvalidParam;
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), payload, 0, payload.Length),
                "-k_EResultInvalidParam");
            Assert.Equal(1L, transport.SendsInvalidPackets, "an invalid parameter is a rejected packet");

            // 单条返回 0：契约异常 ⇒ Failed（旧实现把它当成队列满）。
            fake.Script_Send = FakeBridge.SendOutcome.ZeroResult;
            Assert.Equal(SendResult.Failed,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), payload, 0, payload.Length),
                "a zero result on a single-entry send is a contract violation");
            Assert.Equal(2L, transport.SendsFailed, "the contract violation counts as a failure");
            Assert.Equal(1L, transport.SendsWouldBlock, "it must not be counted as back-pressure");
            Assert.Equal(0L, transport.LastSdkSendResult, "the raw zero result must stay readable");

            // 成功路径不受影响：消息号 > 0 ⇒ Sent，原始数值留在诊断里。
            fake.Script_Send = FakeBridge.SendOutcome.Queued;
            Assert.Equal(SendResult.Sent,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), payload, 0, payload.Length),
                "a queued message reports Sent");
            Assert.Equal(1L, transport.SendsSent, "the queued send is counted once");
            Assert.Equal(1L, transport.MessagesSent, "the delivered message count follows the send");
            Assert.True(transport.LastSdkSendResult > 0L, "the message number must stay readable");
        }

        // ---------------------------------------------------------------- R08

        // R08（细则 §9.1/§9.2）：一条收到的包"属于谁"必须由**记录**判断，不由裸句柄判断。
        // 这一批刻意混排四条：未准入的入站连接、非法 lane、token 不符、真包 —— 只有真包能交付，
        // 且交付时必须带上自己的 lane 与连接 token（上层按它们做归属复核）。
        private static void CaseA36()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen: " + error);
            uint listener = fake.LastListener();

            // 一条被准入并连上的入站连接。
            FakeBridge.Conn served = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the inbound request was not reported");
            PeerHandle peer = ev.Peer;
            Assert.True(transport.TryAcceptIncoming(peer, out error), "accept failed: " + error);
            fake.MakeConnected(served);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the accepted peer never reported Connected");
            uint pollGroup = fake.LastPollGroup();
            long realToken = served.UserData;
            Assert.True(realToken > 0L, "the claim must have named a connection token");

            // 第三条入站请求：只被"看见"，没有被准入（记录停在 Connecting）。
            FakeBridge.Conn pending = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the second inbound request was not reported");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "an unadmitted request stays pending");

            // 第四条连接（出站）的 user data 带着**别人的** token —— 句柄复用/归属被顶替的形状。
            PeerHandle dialed = Dial(fake, transport, 7656119800000007UL, 21, 1);
            FakeBridge.Conn dialedConn = fake.LastConnection();
            dialedConn.UserData = realToken;

            // 坏槽位在前、好包在后：坏槽位只许被拒收，不能中断这一批。
            fake.PushMessage(pollGroup, pending.Handle, FakeBridge.Payload(16, 1), 0, 0);    // 未准入
            fake.PushMessage(pollGroup, served.Handle, FakeBridge.Payload(16, 2), 99, 0);    // lane 越界
            fake.PushMessage(pollGroup, dialedConn.Handle, FakeBridge.Payload(16, 3), 0, 0); // token 不符
            byte[] good = FakeBridge.Payload(16, 4);
            fake.PushMessage(pollGroup, served.Handle, good, 1, 0);                          // 真包

            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet),
                "the usable slot must still be delivered even though earlier slots were refused");
            Assert.Equal(4L, transport.ReceiveMessagesReceived, "the whole batch is a physical read");
            Assert.Equal(3L, transport.ReceiveRefused, "every unusable slot is accounted as refused");
            Assert.Equal(0L, transport.ReceiveTruncated, "nothing here was truncated");
            Assert.Equal(1L, transport.MessagesReceived, "exactly one slot was usable");
            Assert.Equal(0L, transport.OwnershipMismatches, "a refused slot is not a ledger mismatch");
            Assert.Equal(good.Length, packet.Length, "the usable payload must survive intact");
            Assert.Equal(1, packet.lane, "the delivered packet must carry its lane");
            Assert.Equal((ulong)realToken, packet.connectionToken,
                "the delivered packet must carry its own connection token");
            Assert.Equal(peer, packet.peer, "the packet must be attributed to the admitted peer");
            Assert.True(transport.IsPeerConnected(dialed), "a refused slot must not disturb its connection");
        }

        // R08（细则 §9.2/§9.4/§9.5）：一整批都是坏槽位时，adapter 仍要如实记账（物理消费几条就记几条）、
        // 一条都不交付，也不许超读调用方给的额度 —— 否则"每帧上限"就被坏包吃穿了。
        private static void CaseA37()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 21, 1);
            FakeBridge.Conn conn = fake.LastConnection();
            uint pollGroup = fake.LastPollGroup();

            for (int i = 0; i < 8; ++i)
                fake.PushMessage(pollGroup, conn.Handle, FakeBridge.Payload(16, (byte)i), 99, 0);

            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Rejected, transport.Receive(out packet),
                "a batch of unusable slots still reports the physical consumption");
            Assert.True(packet == null, "nothing usable may be handed out");
            Assert.Equal(1, fake.ReceiveCalls, "one native batch call");
            Assert.Equal(8L, transport.ReceiveMessagesReceived,
                "the physical consumption is counted even when no slot is usable");
            Assert.Equal(8L, transport.ReceiveRefused, "every unusable slot is accounted");
            Assert.Equal(0L, transport.MessagesReceived, "no payload may be delivered");
            Assert.Equal(0L, transport.MessagesDelivered, "the game-facing counter must not move");

            // 额度只会被更小：调用方给 2 条，就不能读 8 条。
            transport.SetReceiveBatchLimit(2);
            for (int i = 0; i < 8; ++i)
                fake.PushMessage(pollGroup, conn.Handle, FakeBridge.Payload(16, (byte)(16 + i)), 99, 0);
            Assert.Equal(ReceiveResult.Rejected, transport.Receive(out packet), "the budgeted batch is still a consumption");
            Assert.Equal(2, fake.LastSlotCount, "the batch must honour the caller's budget");
            Assert.Equal(10L, transport.ReceiveMessagesReceived, "only the budgeted slots were consumed");
            Assert.Equal(10L, transport.ReceiveRefused, "the budgeted refusals are accounted too");
        }

        // R08（细则 §9.3）：staging 与**记录**同生共死。关掉一条连接时，只有它自己的暂存包作废，
        // 别的 peer 已经收下的包必须原样留下继续交付 —— 一次关闭不许静默吃掉别人的数据，
        // 也不许把"作废"记成"收包被拒"（那不是调用方的拒收，而是连接自己的收尾）。
        private static void CaseA38()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle first = Dial(fake, transport, FixtureEnvironment.Host, 22, 1);
            FakeBridge.Conn firstConn = fake.LastConnection();
            PeerHandle second = Dial(fake, transport, 7656119800000002UL, 22, 2);
            FakeBridge.Conn secondConn = fake.LastConnection();
            uint pollGroup = fake.LastPollGroup();

            // 两条连接各有包：第一次 Receive 读满一批、只交付最先到的那条。
            fake.PushMessage(pollGroup, firstConn.Handle, FakeBridge.Payload(8, 1), 0, 0);
            fake.PushMessage(pollGroup, firstConn.Handle, FakeBridge.Payload(8, 2), 0, 0);
            fake.PushMessage(pollGroup, secondConn.Handle, FakeBridge.Payload(8, 3), 0, 0);

            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the first packet of the batch");
            Assert.Equal(first, packet.peer, "the batch is delivered in arrival order");
            Assert.Equal(3L, transport.ReceiveMessagesReceived, "the whole batch was physically read");
            Assert.Equal(2, transport.StagedCount, "the rest of the batch waits in staging");
            packet.Release();
            var staging = (Queue<ReceivedPacket>)typeof(SteamSocketsTransport).GetField("pendingPackets",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(transport);
            ReceivedPacket retiring = staging.Peek();
            Assert.True(retiring.Owner != null, "the staged packet still owns a live buffer");

            // 业务层关掉第一条连接：checked close 发出，记录连同它的暂存包一起收尾。
            transport.Close(first, DisconnectReason.LocalClose);
            Assert.Equal(1, fake.CloseCheckedCalls, "the close must go through the checked export");
            Assert.True(fake.Find(firstConn.Handle) == null, "the close must have removed the native object");
            Assert.True(!transport.IsPeerConnected(first), "the closed peer must not stay connected");
            Assert.Equal(1, transport.StagedCount, "only the closed peer's staged packet is dropped");
            Assert.True(retiring.Owner == null && retiring.buffer == null, "peer close returns its staged lease");
            Assert.Equal(0L, transport.ReceiveRefused, "a connection's own cleanup is not a consumer refusal");

            // 另一条连接的包必须在原地，并且还能正常交付。
            Assert.True(transport.IsPeerConnected(second), "closing one peer must not touch the other");
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet),
                "the surviving peer's staged packet must still be delivered");
            Assert.Equal(second, packet.peer, "the surviving packet still belongs to its own peer");
            Assert.Equal(0, transport.StagedCount, "staging is empty now");
            Assert.Equal(2L, transport.MessagesDelivered, "both deliveries are counted");
            Assert.Equal(3L, transport.ReceiveMessagesReceived,
                "the physical consumption is a past fact and must not be rewritten");
            transport.Dispose();
            packet.Release();
            Assert.True(packet.Owner == null && packet.buffer == null, "late release after dispose detaches its lease");
        }

        // ---------------------------------------------------------------- A44（P3 §9.3）

        // 策略表是发送策略的**唯一**来源。三件事分开断言：
        //   ① 代表行解析出的通道/投递/lane 与审计结论一致（四种通道各一条 + 审计定版的 0x22/0x9E/0x74/0x50/0xAD 五条）；
        //   ② 未入表的 opcode 必须显式失败 —— 尤其是信封值（它在 `InnerTypeOf` 之前就被剥掉了）；
        //   ③ 全表扫描：无重复、lane 与通道自洽、投递语义合法（非法组合会让 `SendFlags.For` 抛异常，
        //      等于把"这个包可不可靠"变成读不出来的状态）。
        private static void CaseA44()
        {
            TransportOpcodePolicy row;

            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x01, out row), "MsgPlayerState must have a row");
            Assert.Equal(ChannelId.State, row.Channel, "a player snapshot is state traffic");
            Assert.Equal(DeliveryKind.UnreliableNoDelay, row.Delivery, "state snapshots stay unreliable");
            Assert.Equal(TransportLane.State, row.Lane, "state maps to lane 0");

            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x02, out row), "MsgHeartbeat must have a row");
            Assert.Equal(ChannelId.Control, row.Channel, "a heartbeat is control traffic");
            Assert.Equal(DeliveryKind.UnreliableNoDelay, row.Delivery, "a newer heartbeat replaces the older one");
            Assert.Equal(TransportLane.Control, row.Lane, "control maps to lane 1");

            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x0E, out row), "MsgCheckpoint must have a row");
            Assert.Equal(ChannelId.Bulk, row.Channel, "a checkpoint is a bulk transaction");
            Assert.Equal(DeliveryKind.Reliable, row.Delivery, "bulk transactions keep buffered reliable");
            Assert.Equal(TransportLane.Bulk, row.Lane, "bulk maps to lane 3");

            // P3 审计定版的代表行（§9.3 + `docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md`）：
            //   0x48 维持 Event：goop ops 批次是"丢了就得重开基线"的一次性事务；
            //   0x22/0x9E/0x74/0xAD 改到 State：都有周期或变化重发（1s/每 5 拍全量、0.12s 全表心跳、
            //     0.35s 分块全表、0.05s 全量部件表），所以允许 UnreliableNoDelay；
            //   0x50 改到 Control：请求类不可丢、要重试到被答复。
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x48, out row), "MsgGoopOps must have a row");
            Assert.Equal(ChannelId.Event, row.Channel, "goop ops are a one-shot gameplay transaction");
            Assert.Equal(DeliveryKind.ReliableNoNagle, row.Delivery, "events carry application transactions");
            Assert.Equal(TransportLane.Event, row.Lane, "event maps to lane 2");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x9E, out row), "CompanionsWire.MsgState must have a row");
            Assert.Equal(ChannelId.State, row.Channel, "the audit moved the companion table heartbeat to state");
            Assert.Equal(DeliveryKind.UnreliableNoDelay, row.Delivery, "its repair path is the 0.12s full-table heartbeat");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x22, out row), "MsgRunStats must have a row");
            Assert.Equal(ChannelId.State, row.Channel, "run stats refresh on a 1s cadence with a 5-cycle full table");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x74, out row), "MsgRoomState must have a row");
            Assert.Equal(ChannelId.State, row.Channel, "the host re-publishes the whole room table every 0.35s");
            Assert.Equal(DeliveryKind.UnreliableNoDelay, row.Delivery, "the room table is a snapshot, not a transaction");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0x50, out row), "MsgPickupDrop must have a row");
            Assert.Equal(ChannelId.Control, row.Channel, "a drop request retries until it is answered");
            Assert.Equal(DeliveryKind.ReliableNoNagle, row.Delivery, "requests must not wait on Nagle");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0xAD, out row), "the boss child snapshot must have a row");
            Assert.Equal(ChannelId.State, row.Channel, "the boss child table is re-sent every 0.05s");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0xB5, out row), "native explosion visuals must have a row");
            Assert.Equal(ChannelId.Event, row.Channel, "separate explosion identities must not collapse into one state");
            Assert.Equal(DeliveryKind.UnreliableNoDelay, row.Delivery,
                "age-limited visual observations repeat for 0.75s and must not queue as gameplay transactions");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0xB7, out row), "Gull outro frames must have a row");
            Assert.Equal(ChannelId.State, row.Channel, "Gull whole frames refresh every 0.05s");
            Assert.Equal(DeliveryKind.UnreliableNoDelay, row.Delivery, "new Gull frames replace old observations");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0xC0, out row), "authored audio storage acknowledgements need a row");
            Assert.Equal(ChannelId.Control, row.Channel, "audio storage acknowledgements are control traffic");
            Assert.Equal(DeliveryKind.ReliableNoNagle, row.Delivery, "audio acknowledgement windows must not wait on Nagle");
            Assert.Equal(TransportLane.Control, row.Lane, "audio acknowledgements use the control lane");
            Assert.Equal(9, SteamSocketsSendFlags.For(row.Delivery), "audio acknowledgements retain reliable with no Nagle");
            Assert.True(EtgMultiplayerTransportPolicy.TryGet(0xC1, out row), "reflection handoff transport needs a row");
            Assert.Equal(ChannelId.Control, row.Channel, "reflection handoff is control traffic");
            Assert.Equal(DeliveryKind.ReliableNoNagle, row.Delivery, "reflection handoff must not wait on Nagle");
            Assert.Equal(TransportLane.Control, row.Lane, "reflection handoff uses the control lane");
            Assert.Equal(9, SteamSocketsSendFlags.For(row.Delivery), "reflection handoff retains reliable with no Nagle");

            // 未入表 ⇒ 显式失败。信封值必须**没有**行：给它建行等于把"信封"当成业务消息分类。
            Assert.True(!EtgMultiplayerTransportPolicy.TryGet(0x0F, out row), "the world envelope must not be classified");
            Assert.True(!EtgMultiplayerTransportPolicy.TryGet(0xFF, out row), "an undeclared opcode must not resolve");
            Assert.True(!EtgMultiplayerTransportPolicy.TryGet(0x00, out row), "0x00 is not an opcode");

            // 表是私有字段：同一个 exe 里用反射读，不为测试把它公开。
            FieldInfo tableField = typeof(EtgMultiplayerTransportPolicy).GetField("Table",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.True(tableField != null, "the policy table must exist");
            TransportOpcodePolicy[] table = (TransportOpcodePolicy[])tableField.GetValue(null);
            Assert.True(table.Length >= 129, "every declared opcode needs a row, found " + table.Length);

            Dictionary<byte, bool> seen = new Dictionary<byte, bool>();
            for (int i = 0; i < table.Length; i++)
            {
                TransportOpcodePolicy entry = table[i];
                string label = "0x" + entry.Opcode.ToString("X2");
                Assert.True(!seen.ContainsKey(entry.Opcode), "duplicate policy row for " + label);
                seen[entry.Opcode] = true;
                Assert.True(entry.Opcode != 0x0F, "the envelope must never be classified");
                Assert.Equal(EtgMultiplayerTransportPolicy.LaneOf(entry.Channel), entry.Lane, "lane must follow the channel");
                // P3 收尾后不允许再有 `Planned` 行：审计要么定版为 `Audited`，要么就不该在表里。
                Assert.True(entry.Source == TransportPolicySource.Audited,
                    label + " still awaits the P3 opcode audit");
                switch (entry.Channel)
                {
                    case ChannelId.State:
                        Assert.Equal(DeliveryKind.UnreliableNoDelay, entry.Delivery, label + " state must stay unreliable");
                        break;
                    case ChannelId.Control:
                        Assert.True(entry.Delivery != DeliveryKind.Reliable, label + " control must not wait on Nagle");
                        break;
                    case ChannelId.Bulk:
                        Assert.Equal(DeliveryKind.Reliable, entry.Delivery, label + " bulk keeps buffered reliable");
                        break;
                    default:
                        // B5 is visual-only, deduplicated, age-limited and redundantly sent; it carries no transaction.
                        if (entry.Opcode == 0xB5)
                            Assert.Equal(DeliveryKind.UnreliableNoDelay, entry.Delivery, label + " stale visuals must not queue");
                        else
                            Assert.True(entry.Delivery == DeliveryKind.Reliable || entry.Delivery == DeliveryKind.ReliableNoNagle,
                                label + " events carry application transactions, not bare unreliable");
                        break;
                }
                // 每条行都必须能映射出 SDK 标志；未知投递语义会抛异常，等于把可靠性变成读不出来的状态。
                SteamSocketsSendFlags.For(entry.Delivery);
            }

            // 兼容档被钉住（§9.1：迁移前的分类不能在这里被"顺手修正"，它同时决定旧后端的 channel 索引）。
            byte[] preMigrationState = new byte[] { 0x01, 0x10, 0x30, 0x35, 0x79 };
            for (int i = 0; i < preMigrationState.Length; i++)
                Assert.Equal(ChannelId.State, EtgMultiplayerTransportPolicy.LiveChannelFor(preMigrationState[i]),
                    "the pre-migration state set must stay pinned");
            Assert.Equal(ChannelId.Bulk, EtgMultiplayerTransportPolicy.LiveChannelFor(0x0E), "MsgCheckpoint stayed bulk");
            Assert.Equal(ChannelId.Control, EtgMultiplayerTransportPolicy.LiveChannelFor(0x09), "MsgHello stayed control");
            Assert.Equal(ChannelId.Event, EtgMultiplayerTransportPolicy.LiveChannelFor(0x48),
                "MsgGoopOps was on the event fallback before P3, and its row must not pretend otherwise");
            Assert.Equal(ChannelId.Event, EtgMultiplayerTransportPolicy.LiveChannelFor(0xC0),
                "the audio acknowledgement row must not rewrite the legacy event fallback");
            Assert.Equal(ChannelId.Event, EtgMultiplayerTransportPolicy.LiveChannelFor(0xC1),
                "the reflection handoff row must not rewrite the legacy event fallback");
        }

        // ---------------------------------------------------------------- A45（P3 §8.4/§10.2）

        // 「对端现在收不下」必须是可判定的**状态**，而不是只看单次返回值：连续 WouldBlock 之后在保持
        // 窗口内算拥堵（这就是暂停新 Bulk 的依据），一次成功发送立刻清零，窗口过期也清零——否则一条
        // 短暂拥塞的连接会把自己的 Bulk 停到会话结束。
        private static void CaseA45()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 21, 1);
            TransportSendPolicy bulk = Policy(ChannelId.Bulk, DeliveryKind.Reliable);
            byte[] payload = FakeBridge.Payload(8, 2);

            Assert.True(!transport.IsPeerCongested(peer), "a fresh connection is not congested");
            Assert.True(!transport.IsPeerCongested(default(PeerHandle)),
                "an unknown or released handle is never reported congested");

            // 队列满 ⇒ WouldBlock ⇒ 记拥堵（这就是"暂停往它加 Bulk"的信号）。
            fake.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
            Assert.Equal(SendResult.WouldBlock,
                transport.TrySend(peer, bulk, payload, 0, payload.Length),
                "a full send queue must surface as back-pressure");
            Assert.True(transport.IsPeerCongested(peer), "a queue-full result marks the peer congested");

            // 保持窗口内即使没有再发也仍算拥堵（SDK 的队列不会瞬间排空，立刻恢复会重新压满）。
            clock.Advance(0.2);
            Assert.True(transport.IsPeerCongested(peer), "congestion must hold inside the hold window");

            // 保持窗口过后没有任何成功发送 ⇒ 不再算拥堵（不能把一条连接永久钉死）。
            clock.Advance(0.1);
            Assert.True(!transport.IsPeerCongested(peer), "congestion must expire once the hold window passes");

            // 再压一次，然后用一次成功发送把它清掉。
            Assert.Equal(SendResult.WouldBlock,
                transport.TrySend(peer, bulk, payload, 0, payload.Length), "back-pressure again");
            Assert.True(transport.IsPeerCongested(peer), "the peer is congested again");
            fake.Script_Send = FakeBridge.SendOutcome.Queued;
            Assert.Equal(SendResult.Sent,
                transport.TrySend(peer, bulk, payload, 0, payload.Length),
                "the runtime takes the message");
            Assert.True(!transport.IsPeerCongested(peer), "a successful send clears the congestion state");
            clock.Advance(0.01);
            Assert.True(!transport.IsPeerCongested(peer), "no new back-pressure means no congestion");
        }

        // ---------------------------------------------------------------- A46（P3 §8.4/§9.3）

        // 「本地丢掉之后谁来补」必须由策略表回答（表是唯一判据）：`UnreliableNoDelay` 的行有下一份
        // 快照或周期重发兜底 ⇒ 可丢；可靠档（Control/Bulk/Event 的 Reliable*）SDK 不补发 ⇒ 不可丢；
        // 没有行的 opcode 一律按**不可丢**处理（它们在发送边界已经被显式拒绝）。
        private static void CaseA46()
        {
            Assert.True(EtgMultiplayerTransportPolicy.IsLossTolerant(0x01), "MsgPlayerState is a snapshot (0x01)");
            Assert.True(EtgMultiplayerTransportPolicy.IsLossTolerant(0x10), "MsgEnemySnap is a snapshot (0x10)");
            Assert.True(EtgMultiplayerTransportPolicy.IsLossTolerant(0x02),
                "MsgHeartbeat is replaced by the next beat (0x02)");
            Assert.True(EtgMultiplayerTransportPolicy.IsLossTolerant(0x9E),
                "the audit moved the companion table to state (0.12s full-table heartbeat)");
            Assert.True(!EtgMultiplayerTransportPolicy.IsLossTolerant(0x0E),
                "MsgCheckpoint is a bulk transaction (0x0E)");
            Assert.True(!EtgMultiplayerTransportPolicy.IsLossTolerant(0x48),
                "MsgGoopOps is a one-shot gameplay transaction (0x48)");
            Assert.True(!EtgMultiplayerTransportPolicy.IsLossTolerant(0x07), "MsgRoster must arrive (0x07)");
            Assert.True(!EtgMultiplayerTransportPolicy.IsLossTolerant(0x50),
                "a drop request retries until it is answered (0x50)");
            Assert.True(!EtgMultiplayerTransportPolicy.IsLossTolerant(0xFF),
                "an opcode without a row is never loss tolerant");
            Assert.True(!EtgMultiplayerTransportPolicy.IsLossTolerant(0x0F), "the envelope is not a datagram body");

            // 表级一致：可丢 ⇔ 恰好是 `UnreliableNoDelay` 的行。哪一行被改成别的投递语义，这里先响。
            FieldInfo tableField = typeof(EtgMultiplayerTransportPolicy).GetField("Table",
                BindingFlags.NonPublic | BindingFlags.Static);
            TransportOpcodePolicy[] table = (TransportOpcodePolicy[])tableField.GetValue(null);
            int tolerant = 0;
            for (int i = 0; i < table.Length; i++)
            {
                string label = "0x" + table[i].Opcode.ToString("X2");
                if (table[i].Delivery == DeliveryKind.UnreliableNoDelay)
                {
                    tolerant++;
                    Assert.True(EtgMultiplayerTransportPolicy.IsLossTolerant(table[i].Opcode),
                        label + " is unreliable no-delay and must be loss tolerant");
                }
                else
                {
                    Assert.True(!EtgMultiplayerTransportPolicy.IsLossTolerant(table[i].Opcode),
                        label + " is reliable and must never be dropped locally");
                }
            }
            Assert.True(tolerant > 0, "the table must contain loss-tolerant rows, found " + tolerant);
            Assert.True(tolerant < table.Length, "reliable rows must outnumber loss-tolerant rows");

            for (int opcode = 0; opcode < 256; opcode++)
            {
                int first = Array.FindIndex(table, entry => entry.Opcode == opcode);
                TransportOpcodePolicy actual = table[0]; // A miss must overwrite even a non-default out value.
                Assert.Equal(first >= 0, EtgMultiplayerTransportPolicy.TryGet((byte)opcode, out actual),
                    "lookup presence for " + opcode);
                Assert.Equal(first >= 0 ? table[first] : default(TransportOpcodePolicy), actual,
                    "complete first-match policy for " + opcode);
            }
        }

        // ---------------------------------------------------------------- A47/A48（P4 §10.2/§13.1）

        // 慢端判据不能只看 `TrySend` 的 WouldBlock：SDK 队列"还积着多少"必须自己按 ~1Hz 读回来
        // （`EgmNet_GetConnectionStats` = `GetConnectionRealTimeStatus` 直通）。这条用例钉住四件事：
        //   * 采样频率是每连接 1Hz，不是每帧（SDK 明确反对把实时统计放进逐包/逐帧路径）；
        //   * 判据是**逐 lane** 的最大排队时长 —— 本端配了 4 lane，连接级读数不可信；
        //   * 滞后：超过 100ms / 128KiB 才暂停，两个都回落到 50ms / 64KiB 以下才恢复，中间保持；
        //   * 读数与 WouldBlock 两条证据取并。
        private static void CaseA47()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 22, 1);
            FakeBridge.Conn conn = fake.LastConnection();

            // 新记录在下一次泵就采一次，之后才按 1Hz 走。
            Assert.True(fake.GetConnectionStatsCalls >= 1, "a live connection is sampled right away");
            Assert.True(!transport.IsPeerCongested(peer), "a healthy reading is not congestion");
            Assert.True(transport.PeerStatsPolls >= 1L, "the poll must be accounted");
            Assert.Equal(0L, transport.PeerStatsFailures, "a healthy reading is not a failure");

            int callsAfterDial = fake.GetConnectionStatsCalls;
            clock.Advance(0.25);
            transport.PumpEvents();
            Assert.Equal(callsAfterDial, fake.GetConnectionStatsCalls,
                "realtime stats are sampled at ~1Hz, never once per pump");

            // 连接级 queueTimeUsec 必须被忽略：多 lane 下它没有意义，只有逐 lane 最大值算数。
            conn.QueueTimeUsec = 0;
            conn.LaneQueueTimeUsec[2] = 150000;   // 150ms，超过 100ms 暂停线
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(fake.GetConnectionStatsCalls > callsAfterDial, "the 1Hz window has passed");
            Assert.True(transport.IsPeerCongested(peer), "a lane queue over 100ms must pause new Bulk");

            int queueUsec;
            long pendingReliable, sentUnacked;
            Assert.True(transport.TryGetPeerQueueStats(peer, out queueUsec, out pendingReliable, out sentUnacked),
                "the reading must be visible to callers");
            Assert.Equal(150000, queueUsec, "the reading reports the worst lane, not the connection value");
            Assert.Equal(0L, pendingReliable, "this script queues no reliable bytes");

            // 滞后带内（50ms ~ 100ms）：保持原状，既不解除也不重置。
            conn.LaneQueueTimeUsec[2] = 70000;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(transport.IsPeerCongested(peer), "inside the hysteresis band the pause must hold");

            // 两个条件都低于恢复线才解除。
            conn.LaneQueueTimeUsec[2] = 20000;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(!transport.IsPeerCongested(peer), "below both resume thresholds the latch clears");

            // 排队时长没到、但队列里压着 200KiB 可靠字节：同样算慢端。
            conn.LaneQueueTimeUsec[2] = 0;
            conn.PendingReliableBytes = 200 * 1024;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(transport.IsPeerCongested(peer), "128KiB of queued reliable bytes is back-pressure");
            Assert.True(transport.PeerStatsCongestedSamples >= 1L, "congested samples are accounted");

            // 队列排空 ⇒ 恢复（滞后仍要求两个条件都低）。
            conn.PendingReliableBytes = 1024;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(!transport.IsPeerCongested(peer), "once the queue drains the peer is usable again");

            // 两条证据取并：读数健康、但刚被 WouldBlock 压过 ⇒ 仍算拥堵。
            TransportSendPolicy bulk = Policy(ChannelId.Bulk, DeliveryKind.Reliable);
            byte[] payload = FakeBridge.Payload(8, 3);
            fake.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
            Assert.Equal(SendResult.WouldBlock, transport.TrySend(peer, bulk, payload, 0, payload.Length),
                "the queue-full result");
            Assert.True(transport.IsPeerCongested(peer), "WouldBlock alone still marks the peer congested");
            fake.Script_Send = FakeBridge.SendOutcome.Queued;
            Assert.Equal(SendResult.Sent, transport.TrySend(peer, bulk, payload, 0, payload.Length),
                "a successful send clears the WouldBlock evidence");
            Assert.True(!transport.IsPeerCongested(peer), "with both evidences clear the peer is usable again");

            // 未知/已释放句柄永远不拥堵，也没有读数。
            Assert.True(!transport.IsPeerCongested(default(PeerHandle)), "an unknown handle is never congested");
            Assert.True(!transport.TryGetPeerQueueStats(default(PeerHandle), out queueUsec, out pendingReliable,
                out sentUnacked), "an unknown handle has no reading");
        }

        // 读不到实时统计要区分三件事：①尺寸闸门（与真 bridge 同一道）；②连接已被拆除
        // （`exists = 0` / `realtimeOk = 0`、nativeResult = -3 = NoConnection）是**合法读数**，
        // 不是调用失败、不是桥错误、更不是链路故障；③读不到时**保留**上一次的暂停判定 ——
        // 把"查不到"当成"已恢复"会让慢端在每次读数失败的间隙里被重新压满。
        private static void CaseA48()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 23, 1);
            FakeBridge.Conn conn = fake.LastConnection();

            conn.LaneQueueTimeUsec[0] = 150000;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(transport.IsPeerCongested(peer), "the peer is paused before the reading degrades");

            long failuresBefore = transport.PeerStatsFailures;
            conn.StatsRealtimeOk = false;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(transport.PeerStatsFailures > failuresBefore, "a degraded reading must be visible");
            Assert.Equal(0L, transport.BridgeErrors, "a legal NoConnection reading is not a bridge error");
            Assert.True(transport.IsPeerCongested(peer), "a missing reading must never release the pause alone");
            Assert.True(!transport.HasFatalError, "sampling degradation is not a transport fault");

            // 连接彻底不在（exists = 0）同样只是"读不到"。
            conn.StatsExists = false;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(!transport.HasFatalError, "an unknown connection is not fatal either");
            Assert.True(transport.IsPeerCongested(peer), "the pause survives a vanished native object");

            // 暂停是**调用方**的决定：adapter 自己不吞发送。Control/State 仍然照发。
            TransportSendPolicy control = Policy(ChannelId.Control, DeliveryKind.ReliableNoNagle);
            byte[] payload = FakeBridge.Payload(8, 4);
            fake.Script_Send = FakeBridge.SendOutcome.Queued;
            Assert.Equal(SendResult.Sent, transport.TrySend(peer, control, payload, 0, payload.Length),
                "congestion pauses Bulk in the caller, it never silences the adapter");

            // 尺寸闸门与真 bridge 一致：调用方必须声明 DTO 尺寸。
            EgmNetConnectionStats tooSmall = new EgmNetConnectionStats();
            tooSmall.structSize = 4;
            tooSmall.lanes = new EgmNetLaneStats[8];
            tooSmall.detail = new byte[512];
            int native = fake.Exports.EgmNet_GetConnectionStats(FakeBridge.Token, conn.Handle, ref tooSmall);
            Assert.Equal((int)EgmNetResult.EGMT_ERR_BUFFER_TOO_SMALL, native, "the size gate must be enforced");
            Assert.Equal(1, fake.StatsSizeRejections, "the refusal must come from the size gate");
        }

        private static void CaseA49()
        {
            // P4 §10.2（三条约束里的第一条）：**每 peer** 的本地待提交字节账。这份 vendored SDK
            // 查不到发送缓冲大小，所以"这条连接还压着多少字节没交给运行时"只能自己记；到 256KiB
            // 硬上限时要**拒绝收下**新字节（调用方留在自己的游标上稍后重试），而不是先收下再丢。
            // 128KiB 暂停、64KiB 恢复，两条线之间保持原状（滞后），否则判定会在阈值上来回抖。
            Assert.Equal(131072L, FrameWorkGovernor.PeerPendingPauseBytes, "the documented pause line is 128KiB");
            Assert.Equal(65536L, FrameWorkGovernor.PeerPendingResumeBytes, "the documented resume line is 64KiB");
            Assert.Equal(262144L, FrameWorkGovernor.PeerPendingHardCapBytes, "the documented hard cap is 256KiB");

            FrameWorkGovernor governor = new FrameWorkGovernor();

            // 干净的账：没有积压、不暂停、年龄 0（不是从进程启动算起）。
            Assert.Equal(0L, governor.PeerPendingBytes(1), "a fresh ledger holds no bytes");
            Assert.True(!governor.PeerPendingPaused(1), "a fresh ledger never pauses a peer");
            Assert.Equal(0.0, governor.PeerPendingAgeMs(1, 100.0), "a drained ledger has no oldest age");

            // 暂停线以下：收下、不暂停；年龄从**第一笔**起算，不被后续追加刷新。
            Assert.True(governor.TryNotePeerPendingBytes(1, 65536, 100.0), "bytes below the pause line are accepted");
            Assert.True(!governor.PeerPendingPaused(1), "64KiB is below the 128KiB pause line");
            Assert.Equal(65536L, governor.PeerPendingBytes(1), "the ledger reports what it holds");
            Assert.True(governor.TryNotePeerPendingBytes(1, 65536, 100.25), "the pause line itself is still accepted");
            Assert.Equal(250.0, governor.PeerPendingAgeMs(1, 100.25), "the age is measured from the first byte, not the last");
            Assert.True(!governor.PeerPendingPaused(1), "exactly 128KiB is not past the pause line");

            // 严格超过暂停线 ⇒ 暂停。
            Assert.True(governor.TryNotePeerPendingBytes(1, 1, 100.25), "one byte past the line is accepted");
            Assert.Equal(131073L, governor.PeerPendingBytes(1), "the ledger tracks the exact byte count");
            Assert.True(governor.PeerPendingPaused(1), "one byte past the pause line pauses the peer");

            // 滞后：只掉回暂停线本身不算恢复，掉到恢复线本身也还不算。
            governor.ReleasePeerPendingBytes(1, 1);
            Assert.True(governor.PeerPendingPaused(1), "back at the pause line the decision is unchanged");
            governor.ReleasePeerPendingBytes(1, 65536);
            Assert.Equal(65536L, governor.PeerPendingBytes(1), "the release is accounted exactly");
            Assert.True(governor.PeerPendingPaused(1), "the resume line itself is not yet a resume");
            governor.ReleasePeerPendingBytes(1, 1);
            Assert.True(!governor.PeerPendingPaused(1), "below the resume line the pause is lifted");

            // 排空后：年龄归零（下一次积压重新起算），释放次数可查。
            governor.ReleasePeerPendingBytes(1, 65535);
            Assert.Equal(0L, governor.PeerPendingBytes(1), "the ledger drains exactly");
            Assert.Equal(0.0, governor.PeerPendingAgeMs(1, 500.0), "a drained ledger has no age to report");
            Assert.Equal(4L, governor.PeerPendingReleases(1), "every release is counted");

            // 多还 = 账本身错：夹到 0、计数，但绝不把负数留给滞后判定。
            governor.ReleasePeerPendingBytes(1, 10);
            Assert.Equal(0L, governor.PeerPendingBytes(1), "an over-release clamps at zero instead of going negative");
            Assert.Equal(1L, governor.PeerPendingReleaseViolations, "an over-release is visible as an accounting defect");
            Assert.Equal(5L, governor.PeerPendingReleases(1), "the over-release is still a release");

            // 硬上限：到 256KiB 就不收**新**字节（返回 false，字节数不变）。
            Assert.True(governor.TryNotePeerPendingBytes(2, 200000, 200.0), "below the hard cap bytes are accepted");
            Assert.True(!governor.PeerPendingAtHardCap(2), "200KiB is not the 256KiB cap");
            Assert.True(!governor.TryNotePeerPendingBytes(2, 100000, 200.0), "past the cap the producer must be refused");
            Assert.Equal(200000L, governor.PeerPendingBytes(2), "a refused batch never lands in the ledger");
            Assert.Equal(1L, governor.PeerPendingRefusals(2), "the refusal is counted per peer");
            Assert.True(governor.TryNotePeerPendingBytes(2, 62144, 200.0), "the cap itself is reachable");
            Assert.Equal(262144L, governor.PeerPendingBytes(2), "the ledger can sit exactly at the cap");
            Assert.True(governor.PeerPendingAtHardCap(2), "exactly 256KiB is at the cap");
            Assert.True(!governor.TryNotePeerPendingBytes(2, 1, 200.0), "even one more byte is refused at the cap");
            Assert.Equal(2L, governor.PeerPendingRefusals(2), "each refusal is counted");
            Assert.Equal(262144L, governor.PeerPendingPeakBytes(2), "the peak never exceeds the cap");

            // 每个 peer 各记各的：一个 peer 到了上限，别人的账不受影响。
            Assert.Equal(0L, governor.PeerPendingBytes(3), "another peer's ledger is untouched");
            Assert.True(!governor.PeerPendingPaused(3), "another peer is never paused by a slow neighbour");
            Assert.True(governor.TryNotePeerPendingBytes(3, 1024, 300.0), "another peer keeps accepting");
            Assert.Equal(0L, governor.PeerPendingRefusals(3), "no refusal leaks between peers");

            // 越界索引：拒绝并计数，不写入任何人的账；读端只回中性值。
            Assert.True(!governor.TryNotePeerPendingBytes(FrameWorkGovernor.WorkStreamPeers, 16, 400.0),
                "a peer index outside the table is refused");
            governor.ReleasePeerPendingBytes(-1, 16);
            Assert.Equal(2L, governor.PeerPendingIndexViolations, "both sides of an out-of-range index are counted");
            Assert.Equal(0L, governor.PeerPendingBytes(FrameWorkGovernor.WorkStreamPeers), "an out-of-range read is neutral");
            Assert.True(!governor.PeerPendingPaused(-1), "an out-of-range pause query is neutral");
            Assert.Equal(0.0, governor.PeerPendingAgeMs(-1, 400.0), "an out-of-range age query is neutral");
        }

        // P4 §10.3：基线从"一个广播 outbox"改成"每 peer 一份传输 + 共享不可变快照"。这里钉住三条
        // 契约：①游标只在 SDK 收下（Sent/BufferConsumed）时推进，WouldBlock 既不推进也不删除（T17）；
        // ②每 peer 的游标与账**互相独立**，慢端只压自己（T18）；③两层预算分开释放 —— "交给 SDK"
        // （第 1 层：本地待提交字节 + 全局 bulk 窗口）与"对端确认安装"（第 2 层：未安装窗口）不是
        // 同一件事，用一份 ReleaseBudget 会把前者当成后者（§10.3 末段）。
        private static void CaseA50()
        {
            Assert.Equal(30.0, BaselineTransferTracker.UnconfirmedRetireSeconds,
                "an unconfirmed snapshot holds its window for the reserve window");

            FrameWorkGovernor governor = new FrameWorkGovernor();
            BaselineTransferTracker tracker = new BaselineTransferTracker(governor);
            byte[] first, second, third;
            List<byte[]> snapshot = Snapshot(out first, out second, out third);
            long total = (long)(first.Length + second.Length + third.Length);

            // 打开：整份快照一次声明进第 1 层账，游标停在第一条。
            Assert.True(tracker.TryOpen(BarePeer(101), 1, 7u, 3, snapshot, 0.0), "a fresh snapshot opens one transfer");
            Assert.Equal(1, tracker.ActiveCount, "one peer, one transfer");
            Assert.Equal(1L, tracker.Opened, "the open is counted once");
            Assert.True(tracker.HasTransfer(7u), "the transfer is addressable by the baseline id");
            Assert.Equal(total, tracker.TotalRemainingBytes, "the whole snapshot is declared at open time");
            Assert.Equal(total, governor.PeerPendingBytes(1), "layer 1 holds the declared bytes for that peer");
            Assert.Equal(total, governor.BulkPendingBytes, "the global bulk window holds them too");
            BaselineTransferTracker.Transfer transfer;
            Assert.Equal(BaselineTransferTracker.Verdict.Send, tracker.Peek(1, out transfer), "a fresh transfer has work");
            Assert.True(ReferenceEquals(first, transfer.Current),
                "the cursor starts at the first datagram of the shared snapshot");

            // WouldBlock：既不推进游标也不删除，字节与窗口都不动。
            tracker.NoteWouldBlock(1);
            Assert.Equal(1L, tracker.WouldBlocks, "the would-block is counted");
            Assert.Equal(BaselineTransferTracker.Verdict.Send, tracker.Peek(1, out transfer),
                "would-block leaves the work at the cursor");
            Assert.Equal(0, transfer.cursor, "the cursor did not move");
            Assert.Equal(1, transfer.wouldBlocks, "the refusal is visible on the transfer too");
            Assert.Equal(total, tracker.PendingBytes(1), "no byte is released by a refusal");
            Assert.Equal(total, governor.PeerPendingBytes(1), "layer 1 is untouched by a refusal");

            // 第二条连接开自己的传输（同一份快照的同一批引用 = 共享不可变分片）。
            Assert.True(tracker.TryOpen(BarePeer(102), 2, 7u, 3, snapshot, 0.5), "a second peer opens its own transfer");
            Assert.Equal(2, tracker.ActiveCount, "two peers, two transfers");
            Assert.Equal(total * 2L, governor.BulkPendingBytes, "each peer declares its own share of the window");
            Assert.Equal(total, governor.PeerPendingBytes(2), "the second peer's ledger is its own");

            // 只有被接受的那一条推进；别的 peer 一点不动。
            tracker.NoteAccepted(1, 1.0);
            Assert.Equal(1L, tracker.AcceptedDatagrams, "the accepted datagram is counted once");
            Assert.Equal(total - first.Length, tracker.PendingBytes(1), "acceptance releases exactly that datagram");
            Assert.Equal(total, tracker.PendingBytes(2), "the other peer's cursor is untouched");
            Assert.Equal(total - first.Length, governor.PeerPendingBytes(1), "layer 1 released the accepted bytes");
            Assert.Equal(total, governor.PeerPendingBytes(2), "the other peer's layer 1 is untouched");
            Assert.Equal(BaselineTransferTracker.Verdict.Send, tracker.Peek(1, out transfer), "the cursor moved on");
            Assert.True(ReferenceEquals(second, transfer.Current), "and it points at the second datagram");

            // 慢端挂起只影响它自己，另一条继续排空。
            tracker.NoteNotConnected(2);
            Assert.Equal(1L, tracker.Suspensions, "a dead connection suspends that transfer");
            Assert.Equal(BaselineTransferTracker.Verdict.Suspended, tracker.Peek(2, out transfer),
                "the suspended peer reports no work");
            Assert.Equal(BaselineTransferTracker.Verdict.Send, tracker.Peek(1, out transfer), "the healthy peer keeps going");
            Assert.Equal(total, tracker.PendingBytes(2), "a suspension keeps the peer's window: recovery re-cuts");
            Assert.Equal(0L, governor.PeerPendingBytes(2), "suspension releases the submission window immediately");
            tracker.NoteAccepted(1, 2.0);
            tracker.NoteAccepted(1, 3.0);
            Assert.Equal(BaselineTransferTracker.Verdict.Complete, tracker.Peek(1, out transfer),
                "the healthy peer drained its snapshot");
            Assert.True(tracker.IsUnconfirmed(1), "a fully sent transfer stays unconfirmed until the receipt");
            Assert.Equal(0L, tracker.PendingBytes(1), "layer 1 is fully released for that peer");
            Assert.Equal(1L, tracker.Completed, "the completion is counted");

            // 第 2 层只在安装回执到达时释放；别人 id 的回执不能退掉当前的传输。
            Assert.True(!tracker.NoteApplied(1, 6u), "a receipt for another baseline is refused");
            Assert.Equal(1L, tracker.StaleApplied, "the stale receipt is visible");
            Assert.True(tracker.NoteApplied(1, 7u), "the matching receipt retires the transfer");
            Assert.Equal(1L, tracker.AppliedReports, "the receipt is counted");
            Assert.Equal(1, tracker.ActiveCount, "only the confirmed peer's transfer was retired");
            Assert.True(tracker.HasTransfer(7u), "the suspended peer's transfer keeps the id");

            // 接收信用：一个 peer 同时只允许一份"已发未安装"的快照。
            Assert.True(tracker.TryOpen(BarePeer(103), 3, 8u, 3, snapshot, 4.0), "a third peer opens its own transfer");
            Assert.True(!tracker.TryOpen(BarePeer(103), 3, 9u, 3, snapshot, 4.0),
                "one unconfirmed snapshot per peer is the credit");
            Assert.Equal(1L, tracker.RefusedByCredit, "the credit refusal is counted");
            Assert.True(tracker.TryGet(3, out transfer), "the refused cut leaves the transfer in place");
            Assert.Equal(8u, transfer.transferId, "the refused cut did not replace it");
            // 楼层推进 ⇒ 允许替换：旧快照对新楼层没有意义。
            Assert.True(tracker.TryOpen(BarePeer(103), 3, 9u, 4, snapshot, 4.5),
                "a moved floor supersedes the unconfirmed snapshot");
            Assert.Equal(1L, tracker.Superseded, "the supersede is counted");
            Assert.True(tracker.TryGet(3, out transfer), "the new cut is live");
            Assert.Equal(9u, transfer.transferId, "and it is the new id");
            Assert.Equal(0L, tracker.RefusedByCredit - 1L, "a floor move is not a credit refusal");

            // 排空后无人确认 ⇒ 只有过了 30s 窗口才能被新的切分替换（第 2 层超时路径）。
            tracker.NoteAccepted(3, 10.0);
            tracker.NoteAccepted(3, 10.0);
            tracker.NoteAccepted(3, 10.0);
            Assert.Equal(BaselineTransferTracker.Verdict.Complete, tracker.Peek(3, out transfer), "the third peer drained too");
            tracker.Expire(10.0 + BaselineTransferTracker.UnconfirmedRetireSeconds);
            Assert.Equal(1L, tracker.ExpiredRetires, "the older suspended peer expires without a reconnect");
            Assert.True(tracker.HasTransfer(9u), "the completed peer keeps the strict 30s boundary");
            tracker.Expire(10.0 + BaselineTransferTracker.UnconfirmedRetireSeconds + 0.001);
            Assert.Equal(2L, tracker.ExpiredRetires, "the completed snapshot expires after its own window");
            Assert.True(!tracker.HasTransfer(9u), "the retired transfer is gone");

            // Failed 直接放弃并释放两层；Abandoned 只记一次（不是两次）。
            Assert.True(tracker.TryOpen(BarePeer(104), 4, 12u, 3, snapshot, 20.0), "a fourth peer opens");
            tracker.NoteFailed(4);
            Assert.Equal(1L, tracker.Abandoned, "a failed send abandons its transfer exactly once");
            Assert.True(!tracker.HasTransfer(12u), "an abandoned transfer is gone");
            Assert.Equal(0L, governor.PeerPendingBytes(4), "abandoning releases layer 1");

            // 非主机路径一次清空所有 peer（离开会话/卸载）。
            Assert.True(tracker.TryOpen(BarePeer(105), 5, 13u, 3, snapshot, 30.0), "a fifth peer opens");
            Assert.True(tracker.TryOpen(BarePeer(106), 6, 14u, 3, snapshot, 30.0), "a sixth peer opens");
            tracker.AbandonAll();
            Assert.Equal(0, tracker.ActiveCount, "abandon-all empties every peer");
            Assert.Equal(3L, tracker.Abandoned, "expired suspension is not counted again as abandonment");
            Assert.Equal(0L, tracker.TotalRemainingBytes, "and releases every byte it held");
            Assert.True(governor.PeerPendingBytes(2) == 0L && governor.PeerPendingBytes(5) == 0L
                && governor.PeerPendingBytes(6) == 0L, "every abandoned peer's ledger is back to zero");
        }

        // P4 §10.2/§10.3：拒绝的**原因**必须分账，而且每一次拒绝都不能在账上留下痕迹。半开的传输
        // 比直接拒绝更糟 —— 它会永久占着一份窗口，而调用方以为快照已经排出去了。
        private static void CaseA51()
        {
            FrameWorkGovernor governor = new FrameWorkGovernor();
            BaselineTransferTracker tracker = new BaselineTransferTracker(governor);
            byte[] first, second, third;
            List<byte[]> snapshot = Snapshot(out first, out second, out third);
            long total = (long)(first.Length + second.Length + third.Length);

            // 畸形快照：null / 空列表 / 含 null 片 / 含空片，一律不收。
            Assert.True(!tracker.TryOpen(BarePeer(201), 1, 1u, 1, null, 0.0), "a null snapshot is refused");
            Assert.True(!tracker.TryOpen(BarePeer(201), 1, 1u, 1, new List<byte[]>(), 0.0), "an empty snapshot is refused");
            List<byte[]> broken = new List<byte[]>();
            broken.Add(first);
            broken.Add(null);
            Assert.True(!tracker.TryOpen(BarePeer(201), 1, 1u, 1, broken, 0.0), "a missing fragment is refused");
            List<byte[]> hollow = new List<byte[]>();
            hollow.Add(first);
            hollow.Add(new byte[0]);
            Assert.True(!tracker.TryOpen(BarePeer(201), 1, 1u, 1, hollow, 0.0), "an empty fragment is refused");
            Assert.Equal(4L, tracker.MalformedOpens, "every malformed open is counted");
            Assert.Equal(0, tracker.ActiveCount, "a refused snapshot never becomes a transfer");
            Assert.Equal(0L, governor.PeerPendingBytes(1), "and declares nothing in layer 1");
            Assert.Equal(0L, governor.BulkPendingBytes, "nor in the window");

            // 每 peer 硬上限：拒绝打开，账一点不动。
            FrameWorkGovernor cappedGovernor = new FrameWorkGovernor();
            BaselineTransferTracker capped = new BaselineTransferTracker(cappedGovernor);
            Assert.True(cappedGovernor.TryNotePeerPendingBytes(3, (int)FrameWorkGovernor.PeerPendingHardCapBytes, 0.0),
                "the peer's ledger can sit exactly at the cap");
            Assert.True(!capped.TryOpen(BarePeer(203), 3, 2u, 1, snapshot, 0.0),
                "a snapshot that would pass the cap is refused");
            Assert.Equal(1L, capped.RefusedByPeerCap, "the cap refusal is counted");
            Assert.Equal(0, capped.ActiveCount, "no half-open transfer");
            Assert.Equal(FrameWorkGovernor.PeerPendingHardCapBytes, cappedGovernor.PeerPendingBytes(3),
                "the ledger is unchanged");
            Assert.Equal(0L, cappedGovernor.BulkPendingBytes, "the window was never touched");

            // 全局窗口：拒绝，并把刚记下的 per-peer 字节**还回去**（回滚），窗口保持原值。
            FrameWorkGovernor narrowGovernor = new FrameWorkGovernor();
            BaselineTransferTracker windowed = new BaselineTransferTracker(narrowGovernor);
            Assert.True(narrowGovernor.TryBeginBulkTransfer(FrameWorkGovernor.BulkWindowBytes),
                "the bulk window can be filled to its cap");
            Assert.True(!windowed.TryOpen(BarePeer(204), 4, 3u, 1, snapshot, 0.0), "a snapshot beyond the window is refused");
            Assert.Equal(1L, windowed.RefusedByWindow, "the window refusal is counted");
            Assert.Equal(0L, narrowGovernor.PeerPendingBytes(4), "the rejected declaration is rolled back");
            Assert.Equal(0, windowed.ActiveCount, "no half-open transfer");
            Assert.Equal(FrameWorkGovernor.BulkWindowBytes, narrowGovernor.BulkPendingBytes,
                "the window holds only what was there before");
            Assert.Equal(0L, windowed.TotalRemainingBytes, "and nothing is claimed to be in flight");

            // 接收信用：一个 peer 一份未安装快照；挂起之后允许恢复重切。
            FrameWorkGovernor creditGovernor = new FrameWorkGovernor();
            BaselineTransferTracker credited = new BaselineTransferTracker(creditGovernor);
            Assert.True(credited.TryOpen(BarePeer(205), 5, 4u, 1, snapshot, 0.0), "the first snapshot opens");
            Assert.True(!credited.TryOpen(BarePeer(205), 5, 5u, 1, snapshot, 0.1),
                "the second is refused by the unconfirmed credit");
            Assert.Equal(1L, credited.RefusedByCredit, "the credit refusal is counted");
            Assert.Equal(total, creditGovernor.PeerPendingBytes(5), "the live transfer keeps its bytes");
            credited.NoteNotConnected(5);
            Assert.True(credited.TryOpen(BarePeer(205), 5, 6u, 1, snapshot, 0.2),
                "a suspended transfer is superseded by recovery");
            Assert.Equal(1L, credited.Superseded, "the supersede is counted");
            Assert.Equal(0L, credited.RefusedByCredit - 1L, "the credit counter did not move again");
            Assert.True(credited.HasTransfer(6u), "the recovery cut is the live transfer");
            Assert.Equal(total, creditGovernor.PeerPendingBytes(5), "and it declared its own bytes once");
            Assert.Equal(0L, credited.StaleApplied, "no receipt was involved");
        }

        // P4（方案 §10.5）：检查点通道在 Sockets 后端走 Reliable，单连接内的丢包由 SDK 重传；健康
        // 连接上按定时器整趟重发属于"被证明重复的同连接运输重传"，只在非 Sockets 后端、连接不健康，
        // 或距上趟完成超过安全间隔（兜住丢回执）时才放行。
        private static void CaseA52()
        {
            Assert.Equal(3.0, CheckpointRetryPolicy.RepeatPassIntervalSeconds,
                "a healthy Sockets connection repeats a pass only as a lost-receipt safety net");

            // UDP / Legacy：传输本身会丢包，应用必须继续重发，与连接健康与否无关。
            Assert.True(CheckpointRetryPolicy.AllowRepeatPass(false, true, 0.0),
                "a transport that can lose chunks keeps the producer's retry immediately");
            Assert.True(CheckpointRetryPolicy.AllowRepeatPass(false, false, 0.0),
                "an unhealthy connection on that transport does not change it");

            // Sockets + 健康连接：立刻重发被抑制，只有超过安全间隔才放行一趟。
            Assert.True(!CheckpointRetryPolicy.AllowRepeatPass(true, true, 0.0),
                "the first repetition on a healthy Sockets connection is suppressed");
            Assert.True(!CheckpointRetryPolicy.AllowRepeatPass(true, true,
                CheckpointRetryPolicy.RepeatPassIntervalSeconds - 0.001),
                "still suppressed a moment before the safety interval");
            Assert.True(CheckpointRetryPolicy.AllowRepeatPass(true, true,
                CheckpointRetryPolicy.RepeatPassIntervalSeconds),
                "the lost-receipt safety net is allowed at the interval");

            // Sockets + 回压/挂起：连接不能保证送达，重发改由应用负责，不等到安全间隔。
            Assert.True(CheckpointRetryPolicy.AllowRepeatPass(true, false, 0.0),
                "a congested connection keeps repeating immediately");
            Assert.True(CheckpointRetryPolicy.AllowRepeatPass(true, false,
                CheckpointRetryPolicy.RepeatPassIntervalSeconds - 0.001),
                "and it does not wait for the safety interval either");
        }

        // T08（方案 §14.1）：主机侧创建失败必须是**明确的失败**。两段都要覆盖：连 poll group 都建不出来，
        // 以及 poll group 有了但 listen socket 被拒。重点是失败之后不留半个 listener、不留孤儿句柄，
        // 而且重试要复用已经建好的 poll group —— 不能每失败一次就多开一个。
        private static void CaseA57()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            // 第一段：poll group 建不出来 ⇒ 监听失败，一个 listen socket 都不能建，也没有句柄留下。
            fake.FailExport = "EgmNet_CreatePollGroup";
            string error;
            Assert.True(!transport.BeginListen(17, 1, out error),
                "a listener that cannot own a poll group must not report success");
            Assert.True(error != null && error.Contains("CreatePollGroup"),
                "the failure must name the export that failed, got: " + error);
            Assert.Equal(0, fake.ListenCalls, "no listen socket may be created after that failure");
            Assert.Equal(1, fake.CreatePollGroupCalls, "the poll group creation was attempted exactly once");
            Assert.Equal(0, fake.PollGroupCount, "a failed poll group creation must not leave one owned");
            Assert.Equal(TransportState.Closed, transport.State, "a listener that never came up is not listening");
            Assert.Equal(1L, transport.BridgeErrors, "the native failure is counted");

            // 第二段：listen socket 被拒。第一步失败过，所以这里必须重新建 poll group；建好之后不能再丢。
            fake.FailExport = "EgmNet_CreateListenSocketP2P";
            Assert.True(!transport.BeginListen(17, 1, out error), "a refused listen socket must report failure");
            Assert.True(error != null && error.Contains("CreateListenSocketP2P"),
                "the failure must name the listen export, got: " + error);
            Assert.Equal(1, fake.ListenCalls, "the listen call was attempted once");
            Assert.Equal(0, fake.ListenerCount, "a refused listen socket must not be registered");
            Assert.Equal(TransportState.Closed, transport.State, "still not listening");
            Assert.Equal(2, fake.CreatePollGroupCalls, "the retry rebuilt the poll group it was missing");
            Assert.Equal(1, fake.PollGroupCount, "the poll group must stay owned for the retry");
            Assert.Equal(0, fake.DestroyPollGroupCalls, "a refused listen socket must not destroy the poll group");

            // 第三段：重试成功 —— 必须复用已建好的 poll group，而不是再开一个。
            int pollGroupsBeforeRetry = fake.CreatePollGroupCalls;
            Assert.True(transport.BeginListen(17, 1, out error), "the retry must succeed: " + error);
            Assert.Equal(pollGroupsBeforeRetry, fake.CreatePollGroupCalls,
                "a successful retry must reuse the poll group it already owns");
            Assert.Equal(1, fake.ListenerCount, "the listener is registered exactly once");
            Assert.Equal(TransportState.Listening, transport.State, "the transport reports listening");

            // 第四段：关掉之后不留孤儿 —— listener 与 poll group 都要归零。
            transport.Dispose();
            Assert.Equal(1, fake.CloseListenCalls, "the listener is closed exactly once");
            Assert.Equal(1, fake.DestroyPollGroupCalls, "the poll group is destroyed exactly once");
            Assert.Equal(0, fake.ListenerCount, "no listener may survive the close");
            Assert.Equal(0, fake.PollGroupCount, "no poll group may survive the close");
            Assert.Equal(TransportState.Closed, transport.State, "the transport is closed after dispose");
        }

        // T11（方案 §14.1）：小消息与整额 1200 字节消息都要**原样**交付，长度、偏移、归属、lane、
        // 连接 token 一个都不能串。1200 就是 DatagramBudget，正好卡在合法上限上。
        private static void CaseA58()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 5, 1);
            uint pollGroup = fake.LastPollGroup();
            uint connection = fake.LastConnection().Handle;

            byte[] small = FakeBridge.Payload(80, 11);
            byte[] full = FakeBridge.Payload(1200, 12);
            fake.PushMessage(pollGroup, connection, small, 1, 8);
            fake.PushMessage(pollGroup, connection, full, 1, 8);

            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the small message is delivered");
            Assert.Equal(80, packet.count, "the small message keeps its exact length");
            Assert.Equal(80, packet.Length, "the length property matches the slot");
            Assert.Equal(0, packet.offset, "the copy starts at offset zero");
            Assert.Equal(small[0], packet.buffer[packet.offset], "the first byte of the small message");
            Assert.Equal(small[79], packet.buffer[packet.offset + 79], "the last byte of the small message");
            Assert.Equal(peer, packet.peer, "the message is attributed to the connection that sent it");
            Assert.Equal(1, packet.lane, "the lane comes from the native slot");
            Assert.True(packet.connectionToken == fake.LastAllocatedToken,
                "the message carries the connection token the bridge handed out");

            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the full-budget message is delivered");
            Assert.Equal(1200, packet.count, "a full-budget message arrives whole");
            Assert.Equal(1200, packet.Length, "the length property matches");
            Assert.Equal(transport.MaxDatagramBytes, packet.count, "the budget itself is not trimmed");
            Assert.Equal(full[0], packet.buffer[packet.offset], "the first byte of the full message");
            Assert.Equal(full[1199], packet.buffer[packet.offset + 1199], "the last byte of the full message");
            Assert.Equal(peer, packet.peer, "the full message is attributed too");
            Assert.Equal(ReceiveResult.Empty, transport.Receive(out packet), "both messages were handed out");

            Assert.Equal(2L, transport.MessagesReceived, "two messages");
            Assert.Equal(1280L, transport.BytesReceived, "80 + 1200 bytes");
            Assert.Equal(2L, transport.ReceiveMessagesReceived, "two native slots consumed");
            Assert.Equal(0L, transport.ReceiveRefused, "nothing was refused");
            Assert.Equal(0L, transport.ReceiveTruncated, "nothing was truncated");
            Assert.Equal(0L, transport.OwnershipMismatches, "the release ledger balances");
        }

        // T13（方案 §14.1）：持续多帧的非法流。每一批都是"消耗掉了但不交付"，要在预算内被拒，
        // 绝不能升级成故障，也不能因为额度变化而漏读或超读。
        private static void CaseA59()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 6, 1);
            uint pollGroup = fake.LastPollGroup();
            uint connection = fake.LastConnection().Handle;

            const int Batches = 5;
            for (int b = 0; b < Batches; ++b)
            {
                for (int i = 0; i < 8; ++i)
                    fake.PushMessage(pollGroup, connection, FakeBridge.Payload(64, (byte)(b * 8 + i)), 9, 0);
                ReceivedPacket packet;
                Assert.Equal(ReceiveResult.Rejected, transport.Receive(out packet),
                    "an all-illegal batch is a rejection, not a fault (batch " + b + ")");
                Assert.True(packet == null, "nothing may be delivered out of an illegal batch");
            }

            Assert.Equal((long)Batches * 8L, transport.ReceiveMessagesReceived, "every slot was consumed");
            Assert.Equal((long)Batches * 8L, transport.ReceiveRefused, "every slot was refused");
            Assert.Equal(0L, transport.ReceiveTruncated, "an illegal lane is not a truncation");
            Assert.Equal(0L, transport.MessagesReceived, "nothing was delivered");
            Assert.Equal(0L, transport.BytesReceived, "nothing counted as delivered bytes");
            Assert.True(!transport.HasFatalError, "a stream of refused messages is not a fault");
            Assert.Equal(TransportState.Connected, transport.State, "the connection stays up through it");
            Assert.Equal(Batches, fake.ReceiveCalls, "one native read per batch");

            // 额度 0：这是合法的"本轮不读"，不是错误，也绝不允许碰 native。
            transport.SetReceiveBatchLimit(0);
            ReceivedPacket empty;
            Assert.Equal(ReceiveResult.Empty, transport.Receive(out empty), "a zero budget reads nothing");
            Assert.Equal(Batches, fake.ReceiveCalls, "a zero budget must not call native at all");

            // 额度 2：一批只消费两条，剩下的留到下一批 —— 额度是真的额度。
            transport.SetReceiveBatchLimit(2);
            for (int i = 0; i < 3; ++i)
                fake.PushMessage(pollGroup, connection, FakeBridge.Payload(64, (byte)(100 + i)), 9, 0);
            Assert.Equal(ReceiveResult.Rejected, transport.Receive(out empty),
                "the reduced batch is consumed and refused");
            Assert.Equal(2, fake.LastSlotCount, "the adapter offers the reduced batch size");
            Assert.Equal((long)Batches * 8L + 2L, transport.ReceiveMessagesReceived, "only two were consumed");
            Assert.Equal((long)Batches * 8L + 2L, transport.ReceiveRefused, "both were refused");
            Assert.Equal(Batches + 1, fake.ReceiveCalls, "exactly one more native read");
            Assert.True(!transport.HasFatalError, "still not a fault");

            // 恢复到全额：留下的那一条继续被读走，计数不重不漏。
            transport.SetReceiveBatchLimit(8);
            Assert.Equal(ReceiveResult.Rejected, transport.Receive(out empty), "the leftover is consumed later");
            Assert.Equal(8, fake.LastSlotCount, "the full batch size is offered again");
            Assert.Equal((long)Batches * 8L + 3L, transport.ReceiveMessagesReceived, "the third one followed");
            Assert.Equal((long)Batches * 8L + 3L, transport.ReceiveRefused, "and was refused as well");
            Assert.Equal(0L, transport.MessagesReceived, "none of them was ever delivered");
            Assert.Equal(0L, transport.BytesReceived, "still no delivered bytes");
        }

        // T05（方案 §14.1/§7.2）：回调排队时 user data 还没写上。这条快照**不能**把连接判死，
        // 认领必须拿当前对象去核对；旧快照（不带当前 token）之后仍然只能算 stale。
        private static void CaseA60()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error;
            Assert.True(transport.BeginListen(17, 1, out error), "listen: " + error);
            uint listener = fake.LastListener();
            FakeBridge.Conn conn = fake.OfferIncomingWithoutUserData(listener, FixtureEnvironment.Host);

            transport.PumpEvents();
            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the inbound connection must still be reported");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "the event kind");
            PeerHandle peer = ev.Peer;
            Assert.Equal(1L, transport.EventsWithoutUserData, "the callback without user data is counted");
            Assert.Equal(0L, transport.EventsContradicted, "it must not be treated as a contradiction");
            Assert.Equal(1L, transport.EventsReconciled, "the live object query settles it");
            Assert.Equal(1, fake.ClaimCalls, "the adapter claimed the handle on the live object");

            // 认领之后 native 对象上的 user data 是 token，而这条排队中的旧快照还停在 0/no-token 上。
            fake.QueueState(conn.Handle, Net.Connecting, Net.Dead, 1000, FixtureEnvironment.Host, 0, 0,
                "stale-terminate");
            transport.PumpEvents();
            Assert.True(!transport.TryDequeueEvent(out ev), "a snapshot without the current token must not drive it");
            Assert.Equal(1L, transport.EventsStale, "the stale snapshot is counted as stale");
            Assert.Equal(0, fake.CloseConnectionCalls, "the live connection must not be closed by it");
            Assert.True(!transport.IsPeerConnected(peer), "the stale snapshot did not promote the connection");

            // 绑定本身照常走完：接受、Connected、可发。
            Assert.True(transport.TryAcceptIncoming(peer, out error), "accept: " + error);
            fake.MakeConnected(conn);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the accepted connection must report Connected");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "the follow-up event kind");
            Assert.True(transport.IsPeerConnected(peer), "the connection is up");
        }

        // T15（方案 §14.1/§9.5）：负结果既不能算"已接受"，也不能重复释放。桥释放了就平衡，
        // 桥保留了就必须在对账里看得见；0 是契约异常，不是背压。
        private static void CaseA61()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 7, 1);
            TransportSendPolicy policy = Policy(ChannelId.Control, DeliveryKind.ReliableNoNagle);
            byte[] payload = FakeBridge.Payload(64, 21);

            fake.Script_Send = FakeBridge.SendOutcome.FailedReleased;
            Assert.Equal(SendResult.Failed, transport.TrySend(peer, policy, payload, 0, payload.Length),
                "a released failure is a failure");
            Assert.Equal(1L, transport.SendsFailed, "the failure is counted as a send failure");
            Assert.Equal(0L, transport.SendsWouldBlock, "a released failure is not back-pressure");
            Assert.Equal(0L, transport.SendsSent, "nothing was accepted");
            Assert.Equal(0L, transport.MessagesSent, "no message was accepted");
            Assert.Equal(0L, transport.BytesSent, "no bytes were accepted");
            Assert.Equal(0L, transport.OwnershipMismatches, "the bridge released it, so the ledger balances");
            Assert.Equal(1L, fake.MessagesKeptBack, "the bridge kept it out of the runtime queue");
            Assert.Equal(1L, fake.MessagesReleasedByBridge, "and released it exactly once");
            Assert.Equal(0L, fake.MessagesHandedToRuntime, "nothing was handed to the runtime");

            // 桥保留了消息（没有释放）：所有权异常必须能被看见，不是一条普通失败。
            fake.Script_Send = FakeBridge.SendOutcome.FailedLeaked;
            Assert.Equal(SendResult.Failed, transport.TrySend(peer, policy, payload, 0, payload.Length),
                "a leaked failure is still a failure");
            Assert.Equal(1L, transport.OwnershipMismatches, "the unbalanced release is reported");
            Assert.Equal(2L, transport.SendsFailed, "it is counted as a failure too");
            Assert.Equal(2L, fake.MessagesKeptBack, "a second message was kept");
            Assert.Equal(1L, fake.MessagesReleasedByBridge, "the leaked one was never released");

            // 0 消息号：不算成功，也不是"这一帧发不出去"的背压。
            fake.Script_Send = FakeBridge.SendOutcome.ZeroResult;
            Assert.Equal(SendResult.Failed, transport.TrySend(peer, policy, payload, 0, payload.Length),
                "a zero message number is a contract failure, not success");
            Assert.Equal(0L, transport.SendsWouldBlock, "a zero result is not back-pressure");
            Assert.Equal(3L, transport.SendsFailed, "it joins the failure count");
            Assert.Equal(0L, transport.SendsSent, "and never counts as accepted");
            Assert.Equal(0L, transport.BytesSent, "no bytes");
            Assert.Equal(0L, transport.MessagesSent, "no accepted messages");
            Assert.Equal(3L, transport.SendsAttempted, "every attempt is counted");
        }

        // T18（方案 §14.1/§10.2）：一个慢端只能压住它自己的 bulk，不能挡住别的端的 Control/State。
        private static void CaseA62()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle first = Dial(fake, transport, FixtureEnvironment.Host, 11, 1);
            PeerHandle second = Dial(fake, transport, FixtureEnvironment.Host + 1, 12, 1);
            TransportSendPolicy control = Policy(ChannelId.Control, DeliveryKind.ReliableNoNagle);
            byte[] payload = FakeBridge.Payload(32, 31);

            Assert.Equal(SendResult.Sent, transport.TrySend(second, control, payload, 0, payload.Length),
                "the healthy peer accepts a control message");
            Assert.Equal(fake.LastConnection().Handle, fake.SentAt(fake.SentCount - 1).Connection,
                "the accepted control message belongs to the healthy peer");
            Assert.Equal((int)EtgMultiplayerTransportPolicy.LaneOf(ChannelId.Control),
                fake.SentAt(fake.SentCount - 1).Lane, "the control lane reaches the native entry");

            fake.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
            Assert.Equal(SendResult.WouldBlock, transport.TrySend(first, control, payload, 0, payload.Length),
                "the congested peer reports back-pressure");
            Assert.True(transport.IsPeerCongested(first), "the congested peer is held");
            Assert.True(!transport.IsPeerCongested(second), "the healthy peer is not held");

            fake.Script_Send = FakeBridge.SendOutcome.Queued;
            Assert.Equal(SendResult.Sent, transport.TrySend(second, control, payload, 0, payload.Length),
                "the healthy peer still gets through while another one is congested");
            Assert.Equal(1L, transport.SendsWouldBlock, "exactly one send was back-pressured");
            Assert.Equal(0L, transport.SendsFailed, "back-pressure is not a failure");
            Assert.Equal(2L, transport.SendsSent, "two control messages reached the SDK");
            Assert.True(transport.IsPeerCongested(first), "the hold survives the other peer's progress");

            TransportSendPolicy state = Policy(ChannelId.State, DeliveryKind.UnreliableNoDelay);
            Assert.Equal(SendResult.Sent, transport.TrySend(second, state, payload, 0, payload.Length),
                "State keeps flowing to the healthy peer too");
            Assert.Equal(3L, transport.SendsSent, "three messages accepted in total");
            Assert.Equal(0L, transport.OwnershipMismatches, "the release ledger balances");
        }

        // T28（方案 §14.1）：回调队列被灌满时，最旧的被丢、计数可见，而**最后那条待接受连接**必须活下来，
        // 并且在饱和之后还能被接受、还能走到 Connected —— 不能因为溢出就卡死。
        private static void CaseA63()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            string error;
            Assert.True(transport.BeginListen(17, 1, out error), "listen: " + error);
            uint listener = fake.LastListener();

            const int Noise = 300;
            for (int i = 0; i < Noise; ++i)
                fake.OfferIncoming(listener, 100000UL + (ulong)i);
            FakeBridge.Conn pending = fake.OfferIncoming(listener, FixtureEnvironment.Host);

            transport.PumpEvents();
            transport.PumpEvents();
            Assert.Equal((long)Noise + 1L, transport.EventsPumped, "every queued callback was pumped");
            Assert.Equal((long)Noise + 1L - 256L, transport.EventsDropped,
                "the overflow is counted instead of silently hanging");

            PeerHandle accepted = default(PeerHandle);
            SteamPeerEvent ev;
            int seen = 0;
            while (transport.TryDequeueEvent(out ev))
            {
                ++seen;
                // PeerHandle.id 是进程内分配的 id，不是原生句柄；这里按身份找那条真的待接受连接。
                if (ev.RemoteSteamId == FixtureEnvironment.Host) accepted = ev.Peer;
            }
            Assert.Equal(256, seen, "the managed queue holds exactly its bounded capacity");
            Assert.True(accepted.IsValid, "the pending connection survives the saturation");

            Assert.True(transport.TryAcceptIncoming(accepted, out error), "accept: " + error);
            fake.MakeConnected(pending);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the accepted connection reports Connected");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "the follow-up event kind");
            Assert.True(transport.IsPeerConnected(accepted), "the connection is up, not stranded");
        }

        // T10（方案 §14.1，非法包拒绝 + 计数 + 预算）：世界信封的解码闸门必须**逐条**拒绝坏包，
        // 而且拒绝理由是**可分辨**的（不是"一律拒绝"）；合法包原样解回、长度账不越界。这里驱动的是
        // 产品自己的 `WireProtocol` / `EnvelopeCodec`（Unity-free），不是夹具复刻的一份规则副本。
        // 诚实边界：调用方的**计数**（`src/EtgMultiplayerWorld.cs` 的 `envelopeRejects`）依赖
        // UnityEngine，不在本夹具的可执行范围；本用例证的是"闸门与作用域登记表自洽且可分辨"。
        private static void CaseA64()
        {
            WireEnvelope envelope;
            string error;

            byte[] inner = new byte[24];
            inner[0] = 0x11;
            inner[4] = 0x42; // MsgCoinGrant：run 作用域
            inner[23] = 0x7F;
            Guid session = new Guid("11223344-5566-7788-99AA-BBCCDDEEFF00");
            byte[] packet = EnvelopeCodec.Write(inner, WireProtocol.ScopeRun, 7, 0x12345678u, session, 0xABCDEF01u);
            Assert.Equal(WireProtocol.EnvelopeSize + inner.Length, packet.Length,
                "the envelope adds exactly its header");
            Assert.True(EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error),
                "a legal envelope must decode: " + error);
            Assert.Equal((int)WireProtocol.MsgWorldEnvelope, (int)envelope.EnvelopeType, "envelope type round trip");
            Assert.Equal((int)WireProtocol.ScopeRun, (int)envelope.Scope, "scope round trip");
            Assert.Equal(7, (int)envelope.Floor, "floor round trip");
            Assert.Equal(0x12345678u, envelope.SessionEpoch, "session epoch round trip");
            Assert.Equal(session, envelope.WireSessionId, "wire session id round trip");
            Assert.Equal(0xABCDEF01u, envelope.OriginBindingId, "origin binding round trip");
            Assert.Equal(WireProtocol.EnvelopeSize, envelope.InnerOffset, "the inner payload starts after the header");
            Assert.Equal(inner.Length, envelope.InnerLength, "the declared inner length is reported");

            // 预算：最大合法内层刚好占满数据报预算；再大一个字节连写都不允许（发送侧口径）。
            byte[] biggest = new byte[WireProtocol.MaxInnerPayload];
            biggest[4] = 0x42;
            byte[] full = EnvelopeCodec.Write(biggest, WireProtocol.ScopeRun, 0, 1u, session, 1u);
            Assert.Equal(WireProtocol.DatagramBudget, full.Length, "the biggest legal envelope fills the budget exactly");
            Assert.True(EnvelopeCodec.TryRead(full, full.Length, out envelope, out error),
                "the biggest legal envelope must still decode: " + error);
            Assert.Equal(WireProtocol.MaxInnerPayload, envelope.InnerLength, "the biggest legal inner length");

            byte[] tooBig = new byte[WireProtocol.MaxInnerPayload + 1];
            tooBig[4] = 0x42;
            Assert.Throws<ArgumentException>(delegate { EnvelopeCodec.Write(tooBig, WireProtocol.ScopeRun, 0, 1u, session, 1u); },
                "an inner payload past the datagram budget must not be writable");
            Assert.Throws<ArgumentNullException>(delegate { EnvelopeCodec.Write(null, WireProtocol.ScopeRun, 0, 1u, session, 1u); },
                "a null inner payload must not be writable");
            Assert.Throws<ArgumentException>(delegate { EnvelopeCodec.Write(inner, WireProtocol.ScopeUnknown, 0, 1u, session, 1u); },
                "an unknown scope must not be writable");

            // 逐条拒绝：坏包被拒 **且** 理由正好是这一条。
            AssertEnvelopeRejected(null, 0, "null-datagram", "a null datagram is refused");
            AssertEnvelopeRejected(new byte[WireProtocol.EnvelopeSize + 4], WireProtocol.EnvelopeSize + 4,
                "short-datagram", "a datagram below header + opcode is refused");
            AssertEnvelopeRejected(new byte[WireProtocol.DatagramBudget + 1], WireProtocol.DatagramBudget + 1,
                "oversize-datagram", "a datagram past the budget is refused");

            byte[] bad = CopyBytes(packet);
            bad[WireProtocol.OffsetMagic] = 0x00;
            AssertEnvelopeRejected(bad, bad.Length, "bad-magic", "a foreign datagram is refused");

            bad = CopyBytes(packet);
            bad[WireProtocol.OffsetEnvelopeType] = 0x42;
            AssertEnvelopeRejected(bad, bad.Length, "not-envelope", "a non-envelope type is refused");

            bad = CopyBytes(packet);
            bad[WireProtocol.OffsetScope] = 0xFE;
            AssertEnvelopeRejected(bad, bad.Length, "unknown-scope", "an unknown scope is refused");

            bad = CopyBytes(packet);
            bad[WireProtocol.OffsetReserved] = 1;
            AssertEnvelopeRejected(bad, bad.Length, "reserved-nonzero", "a nonzero reserved field is refused");

            bad = CopyBytes(packet);
            bad[WireProtocol.OffsetInnerLength] = (byte)(inner.Length - 1);
            AssertEnvelopeRejected(bad, bad.Length, "inner-length-mismatch", "a short inner length is refused");

            bad = CopyBytes(packet);
            bad[WireProtocol.OffsetInnerLength] = (byte)(inner.Length + 1);
            AssertEnvelopeRejected(bad, bad.Length, "inner-length-mismatch", "an inflated inner length is refused");

            bad = CopyBytes(packet);
            bad[WireProtocol.EnvelopeSize + 4] = 0x02; // MsgHeartbeat：control 作用域
            AssertEnvelopeRejected(bad, bad.Length, "scope-mismatch", "a control payload inside a run envelope is refused");

            byte[] runTypes = ScopeTable("RunScopedTypes");
            byte[] controlTypes = ScopeTable("ControlScopedTypes");
            byte floorType = FindUnregisteredType(runTypes, controlTypes);
            bad = CopyBytes(packet);
            bad[WireProtocol.EnvelopeSize + 4] = floorType;
            AssertEnvelopeRejected(bad, bad.Length, "scope-mismatch", "a floor payload inside a run envelope is refused");

            // 作用域登记表与闸门必须自洽：每个已登记的类型只在它自己的作用域里合法；
            // 嵌套信封永远不合法（否则两层信封可以互相套着绕过会话闸门）。
            Assert.True(WireProtocol.ScopeOf(WireProtocol.MsgWorldEnvelope) == WireProtocol.ScopeUnknown,
                "a nested envelope is never a legal inner payload");
            ValidateScopeTable("RunScopedTypes", WireProtocol.ScopeRun, runTypes);
            ValidateScopeTable("ControlScopedTypes", WireProtocol.ScopeControl, controlTypes);
            Assert.True(runTypes.Length + controlTypes.Length >= 40,
                "the scope registry must actually be populated (declared=" + (runTypes.Length + controlTypes.Length) + ")");
            Assert.True(WireProtocol.ScopeOf(floorType) == WireProtocol.ScopeFloor,
                "an unregistered type defaults to the floor scope");
            Assert.True(WireProtocol.IsPayloadLegalInScope(floorType, WireProtocol.ScopeFloor),
                "an unregistered type is legal in the floor scope");
            Assert.True(!WireProtocol.IsPayloadLegalInScope(floorType, WireProtocol.ScopeRun),
                "an unregistered type is not legal in the run scope");
            Assert.True(!WireProtocol.IsPayloadLegalInScope(floorType, WireProtocol.ScopeUnknown),
                "an unregistered type is not legal in an unknown scope");
        }

        // 反射读 `WireProtocol` 的私有作用域表（与 A44 读策略表同一手法）。
        private static byte[] ScopeTable(string fieldName)
        {
            FieldInfo field = typeof(WireProtocol).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.True(field != null, "the scope registry field exists: " + fieldName);
            byte[] types = (byte[])field.GetValue(null);
            Assert.True(types != null && types.Length > 0, "the scope registry is populated: " + fieldName);
            return types;
        }

        // 每个条目必须在自己的作用域里合法、在另外两个作用域与未知作用域里非法；不允许重复登记。
        private static void ValidateScopeTable(string fieldName, byte scope, byte[] types)
        {
            for (int i = 0; i < types.Length; ++i)
            {
                byte type = types[i];
                for (int j = i + 1; j < types.Length; ++j)
                    Assert.True(types[j] != type, "the scope registry lists 0x" + type.ToString("X2") + " twice");
                Assert.Equal((int)scope, (int)WireProtocol.ScopeOf(type),
                    "declared scope of 0x" + type.ToString("X2") + " in " + fieldName);
                Assert.True(WireProtocol.IsPayloadLegalInScope(type, scope),
                    "0x" + type.ToString("X2") + " is legal in its own scope");
                Assert.True(!WireProtocol.IsPayloadLegalInScope(type, WireProtocol.ScopeControl)
                    || scope == WireProtocol.ScopeControl,
                    "0x" + type.ToString("X2") + " must not be legal in the control scope");
                Assert.True(!WireProtocol.IsPayloadLegalInScope(type, WireProtocol.ScopeRun)
                    || scope == WireProtocol.ScopeRun,
                    "0x" + type.ToString("X2") + " must not be legal in the run scope");
                Assert.True(!WireProtocol.IsPayloadLegalInScope(type, WireProtocol.ScopeFloor)
                    || scope == WireProtocol.ScopeFloor,
                    "0x" + type.ToString("X2") + " must not be legal in the floor scope");
                Assert.True(!WireProtocol.IsPayloadLegalInScope(type, WireProtocol.ScopeUnknown),
                    "0x" + type.ToString("X2") + " must not be legal in an unknown scope");
            }
        }

        private static byte FindUnregisteredType(byte[] runTypes, byte[] controlTypes)
        {
            byte[] candidates = new byte[] { 0x88, 0xFF, 0x00, 0x01 };
            for (int c = 0; c < candidates.Length; ++c)
            {
                if (!ListContains(runTypes, candidates[c]) && !ListContains(controlTypes, candidates[c]))
                    return candidates[c];
            }
            throw new Exception("the scope registries left no unregistered opcode to test with");
        }

        // S3-02（第三轮审查）：native 登记表原来只存句柄，拆除时按句柄无脑关 —— 句柄被 SDK 复用之后
        // 会误杀别人的连接；而 checked close 的失配分支又把过期登记留在表里，留给之后的拆除当"自己人"。
        // 本用例钉住两侧：①产品在"raw 句柄已被别人占用"时仍要用 checked 导出把过期登记退休掉；
        // ②拆除/退休按**归属 token** 分类（自己人 / 已复用 / 已消失 / 关不掉），而不是按句柄。
        private static void CaseA65()
        {
            // ① 产品侧：有界对账查明"这条 raw 句柄现在属于别人"之后，除了摘掉自己的映射，还必须
            // 撤销 native 侧的过期登记 —— 否则那份登记会在 context 拆除时被当成自己人而误关。
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 8, 1);
            FakeBridge.Conn conn = fake.LastConnection();
            ulong token = fake.LastAllocatedToken;
            Assert.True(fake.IsTracked(conn.Handle), "a dialled connection must be registered together with its token");

            // 句柄被复用：同一个 raw 句柄上的 user data 换成了新主人的 token。
            conn.UserData = (long)(token + 777UL);
            long checkedBefore = fake.CloseCheckedCalls;
            long contradictedBefore = transport.EventsContradicted;
            clock.Advance(1d);
            transport.PumpEvents();

            Assert.Equal(checkedBefore + 1L, (long)fake.CloseCheckedCalls,
                "the reconciliation must retire the stale native registration through the checked export");
            Assert.Equal(token, fake.LastCheckedExpectedToken, "the retirement must name the record's own token");
            Assert.Equal(0, conn.CloseCalls, "the foreign object must not be closed");
            Assert.True(fake.Find(conn.Handle) != null, "the foreign object must survive untouched");
            Assert.True(!fake.IsTracked(conn.Handle), "the stale registration must be retired, not left behind");
            Assert.Equal(contradictedBefore + 1L, transport.EventsContradicted,
                "a record proven foreign is a contradiction");
            Assert.Equal(0, transport.GetStats().Connections, "the record must be dropped once it is proven foreign");
            Assert.True(!transport.IsPeerConnected(peer), "the peer handle must not report a connection any more");

            // ② 导出侧：context 拆除按归属逐条分类，三条登记覆盖三种结局。
            FakeBridge teardown = new FakeBridge();
            FakeBridge.Conn owned = teardown.SeedTrackedConnection(7001UL);
            FakeBridge.Conn recycled = teardown.SeedTrackedConnection(7002UL);
            recycled.UserData = (long)(7002UL + 5UL);      // 句柄现在属于别人
            FakeBridge.Conn vanished = teardown.SeedTrackedConnection(7003UL);
            teardown.VanishConnection(vanished.Handle);    // 对象无声消失，登记还在
            Assert.Equal(3, teardown.RegistryCount, "three registrations before the teardown");
            long closesBefore = (long)teardown.CloseConnectionCalls;

            Assert.Equal((int)EgmNetResult.EGMT_OK, teardown.Exports.EgmNet_CloseContext(FakeBridge.Token),
                "tearing down an open context succeeds");
            Assert.Equal(1, teardown.CloseContextClosed, "the owned connection is closed and classified as such");
            Assert.Equal(1, teardown.CloseContextMismatched, "the reused handle is dropped without a close");
            Assert.Equal(1, teardown.CloseContextGone, "a vanished object is dropped without a close");
            Assert.Equal(0, teardown.CloseContextCloseFailed, "no close was refused here");
            Assert.Equal(closesBefore + 1L, (long)teardown.CloseConnectionCalls,
                "exactly one real close reaches the runtime");
            Assert.Equal(0, teardown.RegistryCount, "every registration is retired by the teardown");
            Assert.True(teardown.Find(recycled.Handle) != null, "the foreign object must survive the teardown");
            Assert.Equal(0, recycled.CloseCalls, "the foreign object must not be closed");
            Assert.True(teardown.Find(owned.Handle) == null, "the owned object really was closed");

            // 陈旧的 context token 必须被拒，而且不允许顺手清掉登记。
            Assert.Equal((int)EgmNetResult.EGMT_ERR_CONTEXT_NOT_OPEN,
                teardown.Exports.EgmNet_CloseContext(FakeBridge.Token + 1UL), "a stale context token is refused");
            Assert.Equal(0, teardown.RegistryCount, "a refused teardown must not touch the registry");

            // 运行时拒绝关闭时登记必须保留 —— 否则会永久泄漏**确实属于自己**的对象。
            FakeBridge held = new FakeBridge();
            FakeBridge.Conn stuck = held.SeedTrackedConnection(8001UL);
            held.Script_CloseContextCloseFails = true;
            Assert.Equal((int)EgmNetResult.EGMT_OK, held.Exports.EgmNet_CloseContext(FakeBridge.Token),
                "the teardown still reports OK when a close is refused");
            Assert.Equal(1, held.CloseContextCloseFailed, "a refused close is classified, not silently dropped");
            Assert.True(held.IsTracked(stuck.Handle), "a refused close keeps the registration for a later retry");
            held.Script_CloseContextCloseFails = false;
            Assert.Equal((int)EgmNetResult.EGMT_OK, held.Exports.EgmNet_CloseContext(FakeBridge.Token),
                "the retry succeeds");
            Assert.Equal(1, held.CloseContextClosed, "the retry really closes the object");
            Assert.Equal(0, held.RegistryCount, "the retry clears the registration");
        }

        // L01（清单 §7.9.4）：`EgmNetConnectionStats.lanes` 是 ABI 要求的**容量**（8 槽），而 DTO 的
        // `lanesRequested` 是**要读的 lane 条数** —— 真 bridge 原样把它当 `nLanes` 交给 SDK 的
        // `GetConnectionRealTimeStatus`，SDK 要求它与连接实际配置的 lane 数**相等**（0 = 只要连接级
        // 读数），不等就回 `k_EResultInvalidParam = 8`；这一层失败在外层仍是 `EGMT_OK`，只有
        // `realtimeOk = 0/nativeResult = 8` 看得出来。产品旧实现拿容量（8）当请求数，于是每次采样都被
        // 拒：`StatsValid` 永远为假、拥塞判定整段失效、`finish-drain` 拿不到有效读数。
        // 假件与真 SDK 同口径地拒绝不匹配的请求，这条用例才能钉住"产品请求的就是连接配置的条数"。
        private static void CaseA66()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, transport, FixtureEnvironment.Host, 24, 1);
            FakeBridge.Conn conn = fake.LastConnection();

            // 拨号请求里声明的 lane 数就是连接配置的 lane 数（policy 的 4 条）：采样必须请求同一个数。
            Assert.Equal(4, conn.Lanes, "the product configures the connection with the policy's four lanes");
            Assert.Equal(conn.Lanes, fake.LastStatsLanesRequested,
                "the poll asks for the configured lane count, never for the DTO's array capacity");
            Assert.Equal(0, fake.StatsLanesRejections, "a matching request is never refused");
            Assert.Equal(0L, transport.PeerStatsFailures, "a matching request yields a usable reading");

            // 逐 lane 读数仍然要回来：4 条里第 4 条（下标 3）就是最坏 lane，8 槽的容量没有被缩水。
            conn.LaneQueueTimeUsec[3] = 90000;
            clock.Advance(1.0);
            transport.PumpEvents();
            int queueUsec;
            long pendingReliable, sentUnacked;
            Assert.True(transport.TryGetPeerQueueStats(peer, out queueUsec, out pendingReliable, out sentUnacked),
                "the reading is published to callers");
            Assert.Equal(90000, queueUsec, "the last configured lane is read back, so the whole lane set is covered");
            Assert.Equal(0L, transport.PeerStatsFailures, "a matching request keeps the reading healthy");
            Assert.Equal(0, fake.StatsLanesRejections, "no request has been refused so far");

            // 假件本身必须与 SDK 同口径：请求条数 ≠ 连接配置 ⇒ InvalidParam，而且只是"读不到"。
            EgmNetConnectionStats over = StatsProbe(8);
            int native = fake.Exports.EgmNet_GetConnectionStats(FakeBridge.Token, conn.Handle, ref over);
            Assert.Equal((int)EgmNetResult.EGMT_OK, native, "the lane mismatch is a reading, not a call failure");
            Assert.Equal(1, over.exists, "the connection is still there");
            Assert.Equal(0, over.realtimeOk, "eight lanes against a four-lane connection cannot be read");
            Assert.Equal(8, over.nativeResult, "k_EResultInvalidParam comes back through the DTO");
            Assert.Equal(0, over.lanesReported, "a refused reading reports no lanes");
            Assert.Equal(1, fake.StatsLanesRejections, "the refusal is visible in the fake's counters");

            // 同一道合同对别的配置同样成立：1 条 lane 的连接认 1、拒 4；8 条 lane 的连接认 8
            // （容量本身就是 ABI 的 8 槽，这条缺陷修的是"请求条数"，不是把容量改小）。
            conn.Lanes = 1;
            EgmNetConnectionStats one = StatsProbe(1);
            Assert.Equal((int)EgmNetResult.EGMT_OK,
                fake.Exports.EgmNet_GetConnectionStats(FakeBridge.Token, conn.Handle, ref one),
                "a one-lane connection accepts a one-lane request as a normal reading");
            Assert.Equal(1, one.realtimeOk, "a one-lane connection can be read with one lane");
            Assert.Equal(1, one.lanesReported, "the reading covers the only lane");
            EgmNetConnectionStats four = StatsProbe(4);
            Assert.Equal((int)EgmNetResult.EGMT_OK,
                fake.Exports.EgmNet_GetConnectionStats(FakeBridge.Token, conn.Handle, ref four),
                "a refused lane count is still a successful call");
            Assert.Equal(0, four.realtimeOk, "four lanes against a one-lane connection cannot be read");
            Assert.Equal(8, four.nativeResult, "the same InvalidParam, still not a call failure");
            conn.Lanes = 8;
            EgmNetConnectionStats eight = StatsProbe(8);
            Assert.Equal((int)EgmNetResult.EGMT_OK,
                fake.Exports.EgmNet_GetConnectionStats(FakeBridge.Token, conn.Handle, ref eight),
                "an eight-lane request is legal when the connection has eight lanes");
            Assert.Equal(1, eight.realtimeOk, "an eight-lane connection is readable");
            Assert.Equal(8, eight.lanesReported, "all eight ABI slots are usable when the connection has eight lanes");

            // 连接配置与本端请求不一致时，产品只当"读不到"：记一次失败、保留上一次判定、
            // 既不报桥错误也不致命（真机上这等于本端/对端 lane 配置不同，只能靠计数与日志暴露）。
            long failuresBefore = transport.PeerStatsFailures;
            long pollsBefore = transport.PeerStatsPolls;
            conn.Lanes = 1;
            clock.Advance(1.0);
            transport.PumpEvents();
            Assert.True(transport.PeerStatsPolls > pollsBefore, "the poll still happens");
            Assert.True(transport.PeerStatsFailures > failuresBefore, "a refused reading is a failure to read");
            Assert.Equal(0L, transport.BridgeErrors, "a refused reading is not a bridge error");
            Assert.True(!transport.HasFatalError, "a refused reading is not a transport fault");
            Assert.True(transport.TryGetPeerQueueStats(peer, out queueUsec, out pendingReliable, out sentUnacked),
                "the previous reading is retained while the new one cannot be read");
            Assert.Equal(90000, queueUsec, "the retained reading is the last valid one, not a zeroed guess");
        }

        // 一份"容量 8 槽、请求 N 条"的实时统计 DTO（真 bridge 要求调用方自己声明 structSize 与容量）。
        private static EgmNetConnectionStats StatsProbe(int lanesRequested)
        {
            EgmNetConnectionStats probe = new EgmNetConnectionStats();
            probe.structSize = (uint)Marshal.SizeOf(typeof(EgmNetConnectionStats));
            probe.lanes = new EgmNetLaneStats[8];
            probe.detail = new byte[512];
            probe.lanesRequested = lanesRequested;
            return probe;
        }

        private static bool ListContains(byte[] values, byte value)
        {
            for (int i = 0; i < values.Length; ++i)
                if (values[i] == value) return true;
            return false;
        }

        private static byte[] CopyBytes(byte[] source)
        {
            byte[] copy = new byte[source.Length];
            Array.Copy(source, copy, source.Length);
            return copy;
        }

        private static void AssertEnvelopeRejected(byte[] packet, int length, string expectedError, string message)
        {
            WireEnvelope envelope;
            string error;
            Assert.True(!EnvelopeCodec.TryRead(packet, length, out envelope, out error),
                message + " (it decoded instead)");
            Assert.Equal(expectedError, error, message);
        }

        private static PeerHandle BarePeer(int id)
        {
            PeerHandle handle = default(PeerHandle);
            handle.id = id;
            return handle;
        }

        // Three fragments of distinct sizes, handed back so the tests can prove the cursor points
        // at the shared snapshot's own datagrams and not at a copy of them.
        private static List<byte[]> Snapshot(out byte[] first, out byte[] second, out byte[] third)
        {
            first = FakeBridge.Payload(100, 11);
            second = FakeBridge.Payload(120, 12);
            third = FakeBridge.Payload(80, 13);
            List<byte[]> datagrams = new List<byte[]>();
            datagrams.Add(first);
            datagrams.Add(second);
            datagrams.Add(third);
            return datagrams;
        }
    }
}
