/*
 * tests/V03EventTests.cs -- V03（关键事件溢出）的离线回归。
 *
 * 清单 §5 V03 要求：native 128 连接上限、一次性 reported 标志、有界重报或可解释失败，
 * 不可达就写清证明范围。本夹具负责 managed 侧能离线证明的部分：
 *
 *   E01 事件队列 256 上限：溢出丢**最旧**、计数、最新的 256 条留下；
 *   E02 上限边界：257 条只丢一条，而且正好是最旧的那条（255/256/257 的边界）；
 *   E03 被丢的 Connected 事件**不会**重报（一次性标志在入队之前就置位），但丢失有界且可解释：
 *       计数经 GetStats().EventsDropped 暴露（mod 的 :sockEv=<queued>/<dropped> 读数），
 *       权威连接状态仍然可查询（IsPeerConnected 不依赖通知）；
 *   E04 终态通知在溢出下只保住队列容量那么多条：最旧 44 个 peer 的 Failed/Disconnected
 *       通知被丢且不重报，但它们的连接状态照样立刻变成"未连接"；
 *   E05 排空槽位纪律（每次 EgmNet_DrainEvents 只问 1 个槽，R01：EgmNetEvent 含托管引用不能整批 pin）
 *       + 范围声明：native 256 事件队列的 droppedEvents 离线不可达（managed 从不调用
 *       EgmNet_GetContextStatus；本夹具的 fake 也不模拟 native 队列容量），native 128 连接上限
 *       由 native 夹具 Case08（native/steamnet_bridge/tests/registry_fixture.cpp）覆盖。
 *
 * 诚实边界：本夹具只驱动**真产品** `SteamSocketsTransport`（整文件编译）+ DTO 级假桥
 * （tests/steam-sockets/FakeBridgeExports.cs）。没有真实 SDK、没有真实网络、没有 Unity；
 * "通知丢了会怎样"只证明到 adapter 的读数与查询面上，mod 会话层如何收尾（超时摘 peer）
 * 由 peer-timeout 路径负责，不在本夹具的证明范围内。
 */

using System;
using System.Collections.Generic;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer
{
    internal static class V03Assert
    {
        internal static int Checks;
        internal static int Failures;

        internal static void True(bool ok, string what)
        {
            ++Checks;
            if (!ok)
            {
                ++Failures;
                Console.WriteLine("FAIL " + what);
                return;
            }
            Console.WriteLine("PASS " + what);
        }

        internal static void Same(long expected, long actual, string what)
        {
            ++Checks;
            if (expected != actual)
            {
                ++Failures;
                Console.WriteLine("FAIL " + what + " (expected " + expected + ", got " + actual + ")");
                return;
            }
            Console.WriteLine("PASS " + what);
        }
    }

    internal sealed class V03Scene
    {
        internal readonly FakeBridge Fake = new FakeBridge();
        internal readonly SteamSocketsTransport Transport;
        internal readonly List<PeerHandle> Peers = new List<PeerHandle>();
        internal readonly List<FakeBridge.Conn> Conns = new List<FakeBridge.Conn>();
        internal double ClockSeconds;

        internal V03Scene()
        {
            Transport = new SteamSocketsTransport(Fake.Exports, FakeBridge.Token,
                delegate { return ClockSeconds; });
        }

        /* 造 count 条出站连接尝试：每条都有自己的 SteamID / 连接代次 token。 */
        internal void Add(int count)
        {
            for (int i = 0; i < count; ++i)
            {
                PeerHandle peer;
                string error;
                if (!Transport.BeginConnect(76561198000000000UL + (ulong)i, 17, 1, 1, out peer, out error))
                    throw new InvalidOperationException("BeginConnect failed: " + error);
                Peers.Add(peer);
                Conns.Add(Fake.LastConnection());
            }
        }

        /* 让 fake 侧每条连接都走到 Connected（各产生一条 native 状态回调）。 */
        internal void ConnectAll()
        {
            for (int i = 0; i < Conns.Count; ++i) Fake.MakeConnected(Conns[i]);
        }

        internal void ProblemAll()
        {
            for (int i = 0; i < Conns.Count; ++i) Fake.MakeProblem(Conns[i], 0, "local problem");
        }

        internal void Pump(int times)
        {
            for (int i = 0; i < times; ++i) Transport.PumpEvents();
        }

        internal List<SteamPeerEvent> DrainAll()
        {
            List<SteamPeerEvent> got = new List<SteamPeerEvent>();
            SteamPeerEvent value;
            while (Transport.TryDequeueEvent(out value)) got.Add(value);
            return got;
        }
    }

    internal static class V03EventMain
    {
        private static int CountKind(List<SteamPeerEvent> events, SteamPeerEventKind kind)
        {
            int n = 0;
            for (int i = 0; i < events.Count; ++i) if (events[i].Kind == kind) ++n;
            return n;
        }

        private static int CountTerminals(List<SteamPeerEvent> events)
        {
            return CountKind(events, SteamPeerEventKind.Failed)
                 + CountKind(events, SteamPeerEventKind.Disconnected);
        }

        private static bool ContainsPeer(List<SteamPeerEvent> events, PeerHandle peer)
        {
            for (int i = 0; i < events.Count; ++i) if (events[i].Peer.Equals(peer)) return true;
            return false;
        }

        /* E01：溢出丢最旧、计数、最新的留下。300 条 Connected，队列容量 256。 */
        private static void CaseE01()
        {
            Console.WriteLine("case E01 managed queue overflow drops the oldest and counts it");
            V03Scene s = new V03Scene();
            s.Add(300);
            s.ConnectAll();
            s.Pump(3);

            V03Assert.Same(300, s.Transport.EventsPumped, "every native event was pumped");
            V03Assert.Same(44, s.Transport.EventsDropped, "exactly the 44 oldest were dropped");
            V03Assert.Same(0, s.Transport.BridgeErrors, "the overflow is not reported as a bridge error");

            List<SteamPeerEvent> got = s.DrainAll();
            V03Assert.Same(256, got.Count, "the queue kept exactly its capacity");
            V03Assert.Same(256, CountKind(got, SteamPeerEventKind.Connected), "all survivors are Connected events");
            V03Assert.Same(0, CountTerminals(got), "no terminal notification was invented");
            V03Assert.True(got[0].Peer.Equals(s.Peers[44]), "the oldest survivor is peer 44 (44 dropped)");
            V03Assert.True(got[255].Peer.Equals(s.Peers[299]), "the newest survivor is the last peer");

            int live = 0;
            for (int i = 0; i < s.Peers.Count; ++i) if (s.Transport.IsPeerConnected(s.Peers[i])) ++live;
            V03Assert.Same(300, live, "every connection state survived the notification loss");
        }

        /* E02：边界。257 条 -> 只丢 1 条，而且是最旧的那条。 */
        private static void CaseE02()
        {
            Console.WriteLine("case E02 queue capacity boundary drops exactly one");
            V03Scene s = new V03Scene();
            s.Add(257);
            s.ConnectAll();
            s.Pump(3);

            V03Assert.Same(257, s.Transport.EventsPumped, "257 native events were pumped");
            V03Assert.Same(1, s.Transport.EventsDropped, "one event over capacity dropped exactly one");
            List<SteamPeerEvent> got = s.DrainAll();
            V03Assert.Same(256, got.Count, "256 survived");
            V03Assert.True(got[0].Peer.Equals(s.Peers[1]), "peer 0 is the single casualty");
            V03Assert.True(got[255].Peer.Equals(s.Peers[256]), "the newest event survived");
        }

        /* E03：被丢的事件不重报（一次性标志在入队前就置位），但计数可见、状态可查。 */
        private static void CaseE03()
        {
            Console.WriteLine("case E03 a dropped notification is never re-reported but the loss is counted");
            V03Scene s = new V03Scene();
            s.Add(300);
            s.ConnectAll();
            s.Pump(2);
            V03Assert.Same(44, s.Transport.EventsDropped, "the overflow dropped 44 notifications");

            long pumped = s.Transport.EventsPumped;
            long dropped = s.Transport.EventsDropped;
            s.Pump(5);
            V03Assert.Same(pumped, s.Transport.EventsPumped, "later pumps invent no native events");
            V03Assert.Same(dropped, s.Transport.EventsDropped, "later pumps do not drop more");

            SteamTransportStats stats = s.Transport.GetStats();
            V03Assert.Same(256, stats.EventsQueued, "the queue depth is exposed to the mod");
            V03Assert.Same(44, stats.EventsDropped, "the drop count is exposed to the mod (:sockEv=)");

            List<SteamPeerEvent> got = s.DrainAll();
            V03Assert.Same(256, got.Count, "no re-report appeared after the queue was drained");
            s.Pump(3);
            V03Assert.Same(0, s.DrainAll().Count, "a drained queue stays empty: the one-shot flag holds");
            SteamTransportStats after = s.Transport.GetStats();
            V03Assert.Same(300, after.Connections, "the authoritative state still knows 300 live connections");
        }

        /* E04：终态通知在溢出下只保住 256 条；被丢的最旧 44 个 peer 不重报，但状态照样改变。 */
        private static void CaseE04()
        {
            Console.WriteLine("case E04 terminal notifications survive overflow only up to capacity");
            V03Scene s = new V03Scene();
            s.Add(300);
            s.ConnectAll();
            s.Pump(2);
            V03Assert.Same(300, s.Transport.EventsPumped, "the 300 Connected events were pumped");
            V03Assert.Same(44, s.Transport.EventsDropped, "44 Connected notifications were dropped");

            s.ProblemAll();
            s.Pump(3);
            V03Assert.Same(600, s.Transport.EventsPumped, "all 600 native events (300 connected + 300 terminal) were pumped");
            V03Assert.Same(344, s.Transport.EventsDropped, "the overflow dropped 344 notifications in total");

            List<SteamPeerEvent> got = s.DrainAll();
            V03Assert.Same(256, got.Count, "only the queue capacity survived");
            V03Assert.Same(256, CountTerminals(got), "every survivor is a terminal notification");
            V03Assert.Same(0, CountKind(got, SteamPeerEventKind.Connected), "no Connected notification was left behind");

            int missing = 0;
            for (int i = 0; i < 44; ++i)
            {
                if (ContainsPeer(got, s.Peers[i])) continue;
                if (!s.Transport.IsPeerConnected(s.Peers[i])) ++missing;
            }
            V03Assert.Same(44, missing, "the 44 peers whose notification was dropped still report a closed connection");

            int stillLive = 0;
            for (int i = 44; i < s.Peers.Count; ++i) if (s.Transport.IsPeerConnected(s.Peers[i])) ++stillLive;
            V03Assert.Same(0, stillLive, "no delivered terminal notification left a record behind");
        }

        /* E05：排空槽位纪律 + 范围声明。 */
        private static void CaseE05()
        {
            Console.WriteLine("case E05 drain slot discipline and the native scope statement");
            V03Scene s = new V03Scene();
            s.Add(8);
            s.ConnectAll();
            s.Pump(2);

            V03Assert.Same(1, s.Fake.LastDrainMaxEvents, "the managed drain asks for exactly one slot");
            V03Assert.Same(1, s.Fake.MaxEventsSeen, "it never asked for a batch");
            V03Assert.Same(0, s.Fake.ContextStatusCalls, "the adapter never reads the native context status");
            V03Assert.Same(8, s.Transport.EventsPumped, "the 8 events still arrived");

            Console.WriteLine("V03_SCOPE native-event-queue=unreachable-offline "
                + "reason=\"managed never calls EgmNet_GetContextStatus, so native droppedEvents is unread; "
                + "this fixture's fake does not model EGMT_EVENT_QUEUE_CAPACITY drops\" "
                + "native-registry-cap=native/steamnet_bridge/tests/registry_fixture.cpp:Case08");
        }

        internal static int Run(bool smoke)
        {
            CaseE01();
            CaseE02();
            CaseE03();
            CaseE05();
            if (!smoke) CaseE04();
            Console.WriteLine("V03 checks=" + V03Assert.Checks + " failures=" + V03Assert.Failures);
            return V03Assert.Failures == 0 ? 0 : 1;
        }

        internal static int Main(string[] args)
        {
            bool smoke = false;
            for (int i = 0; i < args.Length; ++i) if (args[i] == "--smoke") smoke = true;
            return Run(smoke);
        }
    }
}
