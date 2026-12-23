// V05 契约夹具（离线）：把清单 §5「V05 第 1 条」的两种场面**分开**钉住 ——
//
//   A. 兜底/普通关闭路径：adapter 一律走 token 校验过的 `EgmNet_CloseConnectionChecked`，
//      句柄已被 SDK 复用时只摘自己那条登记、绝不关当前对象（S3-02 的 native 侧不变量）。
//   B. 「查询之后、动作之前」的竞态：send / accept 之前必须重新核验归属；失配 ⇒ 退休记录 +
//      恰好一条失败事件；查询失败（native error）**不得**当成断开证据（记录必须留着）；
//      对象消失才走 Gone 分支（一条业务终止 + checked close 摘登记）。
//
// 只驱动真实实现 `src/EtgMultiplayerSteamSocketsTransport.cs` + 假 bridge
// `tests/steam-sockets/FakeBridgeExports.cs`；不涉及 Unity、不涉及真 SDK、不涉及双账号。
// 真 SDK 侧的对应验收在 `native/steamnet_bridge/tests/registry_fixture.cpp` 的 Case01/02/05/08
// （native 登记归属与 `EgmNet_CloseContext` 兜底），两边都必须过才算这条契约满足。

using System;
using System.Collections.Generic;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer
{
    internal static class V05Assert
    {
        internal static int Checks;
        internal static int Failures;

        internal static void True(bool condition, string what)
        {
            Checks++;
            if (condition) return;
            Failures++;
            Console.WriteLine("FAIL " + what);
        }

        internal static void False(bool condition, string what)
        {
            True(!condition, what);
        }

        internal static void Same(long expected, long actual, string what)
        {
            Checks++;
            if (expected == actual) return;
            Failures++;
            Console.WriteLine("FAIL " + what + " (expected " + expected + ", actual " + actual + ")");
        }

        internal static void Contains(string text, string needle, string what)
        {
            Checks++;
            if (text != null && text.IndexOf(needle, StringComparison.Ordinal) >= 0) return;
            Failures++;
            Console.WriteLine("FAIL " + what + " (text \"" + (text == null ? "<null>" : text) + "\" does not contain \"" + needle + "\")");
        }
    }

    internal sealed class V05Scene
    {
        internal readonly FakeBridge Fake = new FakeBridge();
        internal double Seconds;
        internal readonly SteamSocketsTransport Transport;

        internal V05Scene()
        {
            Transport = new SteamSocketsTransport(Fake.Exports, FakeBridge.Token, delegate { return Seconds; });
        }

        internal TransportSendPolicy Policy(ChannelId channel, DeliveryKind delivery)
        {
            TransportSendPolicy policy = new TransportSendPolicy();
            policy.Channel = channel;
            policy.Delivery = delivery;
            return policy;
        }

        internal static byte[] Payload(int length)
        {
            byte[] buffer = new byte[length];
            for (int i = 0; i < length; i++) buffer[i] = (byte)(i % 251);
            return buffer;
        }

        /// <summary>出站连接走完整流程（BeginConnect → Connected 事件），返回业务句柄。</summary>
        internal PeerHandle ConnectOutbound(ulong steamId, out uint handle)
        {
            string error;
            PeerHandle peer;
            if (!Transport.BeginConnect(steamId, 17, 1L, 1L, out peer, out error))
                throw new InvalidOperationException("begin connect failed: " + error);
            FakeBridge.Conn conn = Fake.LastConnection();
            handle = conn.Handle;
            Fake.MakeConnected(conn);
            Transport.PumpEvents();
            SteamPeerEvent connected;
            if (!Transport.TryDequeueEvent(out connected))
                throw new InvalidOperationException("the connected event did not arrive");
            return peer;
        }

        /// <summary>入站连接：listener + 无回调的入站请求 → adapter 认领 → 等待 accept 决策。</summary>
        internal PeerHandle AdmitInbound(ulong steamId, out FakeBridge.Conn conn)
        {
            string error;
            if (!Transport.BeginListen(27841, 1L, out error))
                throw new InvalidOperationException("begin listen failed: " + error);
            conn = Fake.OfferIncoming(Fake.LastListener(), steamId);
            Transport.PumpEvents();
            SteamPeerEvent incoming;
            if (!Transport.TryDequeueEvent(out incoming) || incoming.Kind != SteamPeerEventKind.IncomingConnection)
                throw new InvalidOperationException("the inbound request did not reach the upper layer");
            return incoming.Peer;
        }

        internal List<SteamPeerEvent> DrainEvents()
        {
            List<SteamPeerEvent> drained = new List<SteamPeerEvent>();
            SteamPeerEvent value;
            while (Transport.TryDequeueEvent(out value)) drained.Add(value);
            return drained;
        }

        /// <summary>句柄被 SDK 复用：对象还在，但已经带着别人的 user data。</summary>
        internal void RecycleHandle(uint handle, ulong foreignToken)
        {
            FakeBridge.Conn conn = Fake.Find(handle);
            if (conn == null) throw new InvalidOperationException("no connection for handle " + handle);
            conn.UserData = (long)foreignToken;
        }
    }

    internal static class V05ContractMain
    {
        // ---- A. 关闭路径：一律 checked，句柄复用时不关对象 ----

        private static void CaseA01()
        {
            Console.WriteLine("CASE close-uses-the-checked-export-and-survives-a-recycled-handle");
            V05Scene scene = new V05Scene();
            uint handle;
            PeerHandle peer = scene.ConnectOutbound(76561198000000001UL, out handle);
            long bridgeErrors = scene.Transport.BridgeErrors;
            ulong ownToken = (ulong)scene.Fake.Find(handle).UserData;

            // 句柄现在指向别人的连接：对象在，token 不是我们的。
            scene.RecycleHandle(handle, 0x1111222233334444UL);

            scene.Transport.Close(peer, DisconnectReason.LocalClose);

            V05Assert.Same(0, scene.Fake.Find(handle).CloseCalls, "a recycled handle is never closed by the adapter");
            V05Assert.Same(0, scene.Fake.UncheckedCloseCalls, "the adapter never issues an unchecked close");
            V05Assert.True(ownToken != 0UL && ownToken != 0x1111222233334444UL, "the fixture knows which token is ours");
            V05Assert.Same(1, scene.Fake.CloseCheckedCalls, "the close went through the token-checked export once");
            V05Assert.Same(1, scene.Transport.EventsContradicted, "native reporting a token mismatch is counted as a contradiction");
            V05Assert.Same(bridgeErrors, scene.Transport.BridgeErrors, "a mismatch is not a bridge error");
            V05Assert.True(scene.Fake.LastCheckedExpectedToken == ownToken,
                "the close carried our own token to the checked export (mismatch came from the object, not from us)");
            V05Assert.False(scene.Fake.IsTracked(handle), "only our own registration is retired");
            V05Assert.False(scene.Transport.IsPeerConnected(peer), "the retired peer no longer reports a live connection");
            V05Assert.Same(0, scene.DrainEvents().Count, "retiring a mismatched record does not fabricate a terminal event");
        }

        // ---- B. 查询之后的竞态 ----

        private static void CaseB01()
        {
            Console.WriteLine("CASE send-rechecks-ownership-and-never-reaches-the-wire");
            V05Scene scene = new V05Scene();
            uint handle;
            PeerHandle peer = scene.ConnectOutbound(76561198000000001UL, out handle);
            scene.RecycleHandle(handle, 0x2222333344445555UL);
            byte[] payload = V05Scene.Payload(64);

            SendResult result = scene.Transport.TrySend(peer, scene.Policy(ChannelId.Control, DeliveryKind.ReliableNoNagle),
                payload, 0, payload.Length);

            V05Assert.True(result == SendResult.NotConnected, "a send on a stale record is refused as NotConnected");
            V05Assert.Same(0, scene.Fake.SentCount, "nothing reached the SDK");
            V05Assert.Same(1, scene.Transport.SendsNotConnected, "the refusal is accounted once");
            V05Assert.Same(1, scene.Transport.EventsContradicted, "the race is counted as a contradiction");
            V05Assert.Same(0, scene.Fake.Find(handle).CloseCalls, "the new owner's object is not closed");
            V05Assert.Same(0, scene.Fake.CloseConnectionCalls, "no unchecked close is issued on this path");
            V05Assert.Same(1, scene.Fake.CloseCheckedCalls, "retiring the stale registration used the checked export");
            V05Assert.False(scene.Fake.IsTracked(handle), "our registration is gone");

            List<SteamPeerEvent> events = scene.DrainEvents();
            V05Assert.Same(1, events.Count, "the business layer is told exactly once");
            V05Assert.True(events[0].Kind == SteamPeerEventKind.Failed, "a contradiction is reported as Failed");
            V05Assert.Same(0, scene.Transport.GetStats().Connections, "the record is retired");
        }

        private static void CaseB02()
        {
            Console.WriteLine("CASE accept-rechecks-ownership-and-refuses-without-closing");
            V05Scene scene = new V05Scene();
            FakeBridge.Conn conn;
            PeerHandle peer = scene.AdmitInbound(76561198000000002UL, out conn);
            long acceptCalls = scene.Fake.AcceptCalls;
            scene.RecycleHandle(conn.Handle, 0x3333444455556666UL);

            string error;
            bool accepted = scene.Transport.TryAcceptIncoming(peer, out error);

            V05Assert.False(accepted, "the accept is refused");
            V05Assert.Contains(error, "ownership", "the refusal explains the ownership problem");
            V05Assert.Same(acceptCalls, scene.Fake.AcceptCalls, "no accept reached the SDK");
            V05Assert.Same(0, conn.CloseCalls, "the recycled handle is not closed");
            V05Assert.Same(0, scene.Fake.UncheckedCloseCalls, "no unchecked close is issued");
            V05Assert.Same(1, scene.Transport.EventsContradicted, "the race is counted once");
            V05Assert.False(scene.Fake.IsTracked(conn.Handle), "our registration is retired");
            List<SteamPeerEvent> events = scene.DrainEvents();
            V05Assert.Same(1, events.Count, "exactly one terminal event is queued");
            V05Assert.True(events[0].Kind == SteamPeerEventKind.Failed, "an inbound ownership failure is Failed");
        }

        private static void CaseB03()
        {
            Console.WriteLine("CASE a-failed-ownership-query-is-not-a-disconnect");
            V05Scene scene = new V05Scene();
            uint handle;
            PeerHandle peer = scene.ConnectOutbound(76561198000000001UL, out handle);
            byte[] payload = V05Scene.Payload(64);

            // 查询本身失败（native 返回错误）：这不是"对端断开"的证据。
            scene.Fake.FailExport = "EgmNet_GetConnectionInfo";
            SendResult result = scene.Transport.TrySend(peer, scene.Policy(ChannelId.Control, DeliveryKind.ReliableNoNagle),
                payload, 0, payload.Length);

            V05Assert.True(result == SendResult.NotConnected, "the send is refused while ownership cannot be proven");
            V05Assert.Same(1, scene.Transport.BridgeErrors, "the failed query is counted as a bridge error");
            V05Assert.Contains(scene.Transport.LastError, "GetConnectionInfo", "the diagnostics name the failed query");
            V05Assert.Same(1, scene.Transport.GetStats().Connections, "the record survives an unproven query");
            V05Assert.Same(0, scene.Fake.CloseCheckedCalls, "no close is attempted while the query failed");
            V05Assert.Same(0, scene.DrainEvents().Count, "a failed query must not be reported as a disconnect");
            V05Assert.True(scene.Transport.IsPeerConnected(peer), "the peer is still considered connected");

            // 查询恢复后同一条记录还能正常发送：证明确实没有被误摘。
            SendResult recovered = scene.Transport.TrySend(peer, scene.Policy(ChannelId.Control, DeliveryKind.ReliableNoNagle),
                payload, 0, payload.Length);
            V05Assert.True(recovered == SendResult.Sent, "the same record sends once ownership can be proven again");
            V05Assert.Same(1, scene.Fake.SentCount, "the recovered send reached the SDK");
            V05Assert.Same(0, scene.Fake.Find(handle).CloseCalls, "no close was issued for the healthy record");
        }

        private static void CaseB04()
        {
            Console.WriteLine("CASE a-vanished-handle-is-retired-with-a-checked-close");
            V05Scene scene = new V05Scene();
            uint handle;
            PeerHandle peer = scene.ConnectOutbound(76561198000000001UL, out handle);
            byte[] payload = V05Scene.Payload(64);

            // 对象在 native 侧无声消失（没有任何回调）：只能靠当前对象查询发现。
            scene.Fake.VanishConnection(handle);
            SendResult result = scene.Transport.TrySend(peer, scene.Policy(ChannelId.Control, DeliveryKind.ReliableNoNagle),
                payload, 0, payload.Length);

            V05Assert.True(result == SendResult.NotConnected, "a vanished object makes the send NotConnected");
            V05Assert.Same(0, scene.Transport.BridgeErrors, "a vanished object is not a bridge error");
            V05Assert.Same(0, scene.Transport.EventsContradicted, "a vanished object is not a contradiction");
            V05Assert.Same(1, scene.Fake.CloseCheckedCalls, "the gone record is retired through the checked export");
            V05Assert.False(scene.Fake.IsTracked(handle), "the stale registration is dropped (真实 bridge cpp:3887-3890 同口径)");
            List<SteamPeerEvent> events = scene.DrainEvents();
            V05Assert.Same(1, events.Count, "the business layer is told exactly once");
            V05Assert.True(events[0].Kind == SteamPeerEventKind.Disconnected, "an outbound record that vanished is Disconnected, not Failed");
            V05Assert.Same(0, scene.Transport.GetStats().Connections, "the record is retired");
        }

        // ---- C. 拆除出口一律 checked ----

        private static void CaseC01()
        {
            Console.WriteLine("CASE every-teardown-exit-uses-the-checked-export");
            V05Scene scene = new V05Scene();
            uint handle;
            scene.ConnectOutbound(76561198000000001UL, out handle);
            string error;
            V05Assert.True(scene.Transport.BeginListen(27841, 2L, out error), "the listener opens: " + error);

            scene.Transport.CloseAll(DisconnectReason.LocalClose);
            scene.Transport.Dispose();

            V05Assert.Same(0, scene.Fake.UncheckedCloseCalls, "CloseAll/Dispose never fall back to an unchecked close");
            V05Assert.Same(1, scene.Fake.CloseConnectionCalls, "exactly one object was closed by the teardown");
            V05Assert.True(scene.Fake.CloseCheckedCalls >= 1, "the connection was closed through the checked export");
            V05Assert.Same(1, scene.Fake.CloseListenCalls, "the listener is closed once");
            V05Assert.Same(1, scene.Fake.DestroyPollGroupCalls, "the poll group is destroyed once");
            V05Assert.Same(0, scene.Fake.OpenConnections, "no record is left behind");
        }

        internal static int Run(bool smoke)
        {
            CaseA01();
            CaseB01();
            CaseB02();
            CaseB03();
            CaseB04();
            CaseC01();
            Console.WriteLine("V05 checks=" + V05Assert.Checks + " failures=" + V05Assert.Failures);
            return V05Assert.Failures == 0 ? 0 : 1;
        }

        internal static int Main(string[] args)
        {
            bool smoke = false;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--smoke") smoke = true;
            return Run(smoke);
        }
    }
}
