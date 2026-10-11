using System;
using System.Collections.Generic;
using System.Globalization;

namespace EtgMultiplayer
{
    // 审查 R02 的产品入口离线用例。
    //
    // 缺口：R02 的缺陷点在**产品准入方法** `AdmitSteamIncoming`（`src/EtgMultiplayerSteamBridge.cs`），
    // 它此前只有 adapter 级的 A28（`HasLivePeerForSteamId` 三参重载）覆盖，产品调用点本身没有
    // 运行证据（该文件依赖 Unity/BepInEx，离线编不了）。这里用与 `test_steam_availability.ps1`
    // 同一套"产品方法抽取"手法：`test_steam_admission.ps1` 从**当前**源码按行抽取真实的
    // `AdmitSteamIncoming` / `RefuseSteamIncoming` / `SteamIdText` 并校验抽取条数，夹具只提供
    // 角色/身份/名单这些**输入桩**（它们由成员/目录套件另行覆盖）。跑的是产品控制流本身。
    //
    // 诚实边界：这里没有 Steam、没有网络；`SteamSocketsTransport` 是真的，native 层是 DTO 级假件。
    // 因此 exit 0 只等于"产品准入控制流按审查 R02 的期望工作"，不等于真实双账号准入已验证。
    public partial class EtgMultiplayerPlugin
    {
        // 被抽取的真实方法只依赖这些成员；真实实现散落在未参与编译的 partial 文件里，
        // 所以这里给出同形桩。桩的行为是**输入**（角色、自己的 SteamID、允许名单、日志）。
        private SteamSocketsTransport steamSocketsTransport;
        private long steamSocketsIncomingRefused;
        private const int SteamSocketsPendingInboundLimit = 3;

        private static bool admissionHostSide = true;
        private static string admissionOwnSteamId = AdmissionIds.HostText;
        private static readonly List<string> admissionAllowed = new List<string>();
        private static readonly List<string> admissionLog = new List<string>();

        private bool SteamIsHostSide() { return admissionHostSide; }
        private static string OwnSteamId() { return admissionOwnSteamId; }
        private bool IsSteamControlPeer(string steamId) { return admissionAllowed.Contains(steamId); }
        private static void LogBoth(string message) { admissionLog.Add(message); }

        // 夹具对被测真实方法的窄接口（真实方法是 private，所以只能由同一个类里转一次）。
        internal void AdmissionBind(SteamSocketsTransport transport) { steamSocketsTransport = transport; }
        internal void AdmissionRun(SteamPeerEvent ev) { AdmitSteamIncoming(ev); }
        internal long AdmissionRefusals { get { return steamSocketsIncomingRefused; } }

        internal static void AdmissionReset(bool hostSide, string[] allowed)
        {
            admissionHostSide = hostSide;
            admissionOwnSteamId = AdmissionIds.HostText;
            admissionAllowed.Clear();
            for (int i = 0; i < allowed.Length; i++) admissionAllowed.Add(allowed[i]);
            admissionLog.Clear();
        }

        internal static bool AdmissionLogged(string fragment)
        {
            for (int i = 0; i < admissionLog.Count; i++)
                if (admissionLog[i].IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }

    // 被抽取方法与夹具共用的身份常量（harness 在子命名空间里按简单名引用）。
    internal static class AdmissionIds
    {
        internal const ulong Host = 76561198000000001UL;
        internal const ulong ClientA = 76561198000000002UL;
        internal const ulong ClientB = 76561198000000003UL;
        internal const string HostText = "76561198000000001";

        internal static string Text(ulong steamId) { return steamId.ToString(CultureInfo.InvariantCulture); }
    }
}

namespace EtgMultiplayer.SteamSocketsTests
{
    // 夹具（假 bridge、场景、harness）留在测试命名空间：产品 partial 类只放"被抽取方法需要的成员"。
    internal static class AdmissionHarness
    {
        private sealed class Scene
        {
            public FakeBridge Bridge;
            public double ClockSeconds;
            public SteamSocketsTransport Transport;
            public uint Listener;
        }

        private static int passed;
        private static int failed;

        internal static int Main(string[] args)
        {
            string filter = args.Length > 0 ? args[0] : "";
            Run(filter, "A53", "review-R02",
                "the product admission accepts the first inbound request exactly once", CaseA53);
            Run(filter, "A54", "review-R02",
                "a genuine duplicate is refused and the admitted connection is untouched", CaseA54);
            Run(filter, "A55", "review-R02",
                "the duplicate verdict does not depend on the lookup order", CaseA55);
            Run(filter, "A56", "plan-6.3",
                "the remaining admission guards refuse and close explicitly", CaseA56);
            Console.WriteLine("ADMISSION_RESULT pass=" + passed.ToString(CultureInfo.InvariantCulture)
                + " fail=" + failed.ToString(CultureInfo.InvariantCulture));
            return failed == 0 ? 0 : 1;
        }

        // ---------------------------------------------------------------- 基座

        private static void True(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        private static void Equal(long expected, long actual, string message)
        {
            if (expected != actual)
                throw new Exception(message + " (expected " + expected.ToString(CultureInfo.InvariantCulture)
                    + ", got " + actual.ToString(CultureInfo.InvariantCulture) + ")");
        }

        private static void Run(string filter, string id, string requirement, string name, Action body)
        {
            if (filter.Length != 0 && filter != id) return;
            try
            {
                body();
                passed++;
                Console.WriteLine("PASS " + id + " [" + requirement + "] " + name);
            }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine("FAIL " + id + " [" + requirement + "] " + name + " "
                    + error.GetType().Name + ": " + error.Message);
            }
        }

        private static Scene Listen()
        {
            Scene scene = new Scene();
            scene.Bridge = new FakeBridge();
            scene.Transport = new SteamSocketsTransport(scene.Bridge.Exports, FakeBridge.Token,
                delegate { return scene.ClockSeconds; });
            string error = "";
            if (!scene.Transport.BeginListen(17, 1, out error))
                throw new Exception("begin listen failed: " + error);
            scene.Listener = scene.Bridge.LastListener();
            return scene;
        }

        private static EtgMultiplayerPlugin NewPlugin(Scene scene, bool hostSide)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin.AdmissionReset(hostSide,
                new string[] { AdmissionIds.HostText, AdmissionIds.Text(AdmissionIds.ClientA) });
            plugin.AdmissionBind(scene.Transport);
            return plugin;
        }

        // 真实入站路径：native 事件 -> adapter 泵 -> 产品准入方法拿到的那条事件。
        private static FakeBridge.Conn Offer(Scene scene, ulong steamId, out SteamPeerEvent ev)
        {
            FakeBridge.Conn conn = scene.Bridge.OfferIncoming(scene.Listener, steamId);
            scene.Transport.PumpEvents();
            if (!scene.Transport.TryDequeueEvent(out ev) || ev.Kind != SteamPeerEventKind.IncomingConnection)
                throw new Exception("the inbound notification was not reported as an incoming request");
            return conn;
        }

        private static SteamPeerEvent WithIdentity(SteamPeerEvent ev, ulong steamId)
        {
            SteamPeerEvent copy = ev;
            copy.RemoteSteamId = steamId;
            return copy;
        }

        // ---------------------------------------------------------------- 用例

        private static void CaseA53()
        {
            Scene scene = Listen();
            EtgMultiplayerPlugin plugin = NewPlugin(scene, true);
            SteamPeerEvent ev;
            FakeBridge.Conn conn = Offer(scene, AdmissionIds.ClientA, out ev);
            plugin.AdmissionRun(ev);
            Equal(0L, plugin.AdmissionRefusals,
                "the first inbound request must not be judged a duplicate of itself (review R02)");
            True(conn.Accepted, "the admission must reach TryAcceptIncoming for the first request");
            Equal(1L, scene.Transport.AcceptCalls, "accept is issued exactly once");
            Equal(0L, conn.CloseCalls, "an accepted request must not be closed");
            True(!scene.Transport.IsPeerConnected(ev.Peer),
                "accept alone must not report the peer as connected");
            True(EtgMultiplayerPlugin.AdmissionLogged("inbound accepted"),
                "the accepted path must be the one that ran");
        }

        private static void CaseA54()
        {
            Scene scene = Listen();
            EtgMultiplayerPlugin plugin = NewPlugin(scene, true);
            SteamPeerEvent first;
            FakeBridge.Conn connFirst = Offer(scene, AdmissionIds.ClientA, out first);
            plugin.AdmissionRun(first);
            Equal(0L, plugin.AdmissionRefusals, "the first request must be admitted before the duplicate is tried");

            SteamPeerEvent second;
            FakeBridge.Conn connSecond = Offer(scene, AdmissionIds.ClientA, out second);
            plugin.AdmissionRun(second);
            Equal(1L, plugin.AdmissionRefusals,
                "a second live connection from the same steam id must be refused");
            True(!connSecond.Accepted && connSecond.CloseCalls == 1,
                "the duplicate request must be refused and closed exactly once");
            True(connFirst.Accepted && connFirst.CloseCalls == 0,
                "refusing the duplicate must not touch the admitted connection");
            Equal(1L, scene.Transport.AcceptCalls, "the duplicate must not reach the native accept");
            True(EtgMultiplayerPlugin.AdmissionLogged("duplicate-connection"),
                "the refusal reason must name the duplicate rule");
        }

        private static void CaseA55()
        {
            Scene scene = Listen();
            EtgMultiplayerPlugin plugin = NewPlugin(scene, true);
            // 两条同 SteamID 的入站都还没裁决：排除者是先建的那条，表里另一条活记录是**后建**的
            // （更高句柄）。查询必须跳过被排除者而不是停在"第一个命中"，因此无论遍历顺序如何，
            // 先裁决的这条都必须被判重复。
            SteamPeerEvent first;
            FakeBridge.Conn connFirst = Offer(scene, AdmissionIds.ClientA, out first);
            SteamPeerEvent second;
            FakeBridge.Conn connSecond = Offer(scene, AdmissionIds.ClientA, out second);
            plugin.AdmissionRun(first);
            Equal(1L, plugin.AdmissionRefusals,
                "a live peer with the same steam id must block the request being admitted");
            True(!connFirst.Accepted && connFirst.CloseCalls == 1,
                "the refused request must be closed exactly once");
            True(!connSecond.Accepted && connSecond.CloseCalls == 0,
                "the other live request must not be closed by this refusal");

            // 被拒者的记录必须真的离开表，否则会退化成"同 SteamID 永久双拒"。
            plugin.AdmissionRun(second);
            Equal(1L, plugin.AdmissionRefusals,
                "once the refused request is released the surviving one must be admitted");
            True(connSecond.Accepted, "the surviving request must be accepted");
            Equal(1L, scene.Transport.AcceptCalls,
                "只有幸存的那条会走到 native accept（被拒的那条从不 accept）");

            // 反向：排除者是后建的那条，表里的活记录在它前面。两个方向都必须判重复，
            // 结论不能取决于"谁先被遍历到"。
            Scene reverse = Listen();
            EtgMultiplayerPlugin other = NewPlugin(reverse, true);
            SteamPeerEvent older;
            FakeBridge.Conn connOlder = Offer(reverse, AdmissionIds.ClientA, out older);
            SteamPeerEvent newer;
            FakeBridge.Conn connNewer = Offer(reverse, AdmissionIds.ClientA, out newer);
            other.AdmissionRun(newer);
            Equal(1L, other.AdmissionRefusals,
                "the higher handle must be judged a duplicate of the live lower handle");
            True(!connNewer.Accepted && connNewer.CloseCalls == 1,
                "the refused request must be closed exactly once");
            True(!connOlder.Accepted && connOlder.CloseCalls == 0,
                "the older live request must not be closed by this refusal");
            Equal(0L, reverse.Transport.AcceptCalls,
                "neither request may reach the native accept while the other is live");
        }

        private static void CaseA56()
        {
            // (a) 无远端身份：SDK 没给出对端 SteamID，必须按协议错误显式关闭。
            Scene noIdentity = Listen();
            EtgMultiplayerPlugin plugin = NewPlugin(noIdentity, true);
            SteamPeerEvent bare;
            FakeBridge.Conn connBare = Offer(noIdentity, AdmissionIds.ClientA, out bare);
            plugin.AdmissionRun(WithIdentity(bare, 0UL));
            Equal(1L, plugin.AdmissionRefusals, "an inbound request without a remote identity must be refused");
            True(!connBare.Accepted && connBare.CloseCalls == 1, "it must be closed exactly once");
            True(EtgMultiplayerPlugin.AdmissionLogged("no-remote-identity"),
                "the refusal reason must name the missing identity");

            // (b) 自己连自己。
            Scene selfScene = Listen();
            plugin = NewPlugin(selfScene, true);
            SteamPeerEvent selfEvent;
            FakeBridge.Conn connSelf = Offer(selfScene, AdmissionIds.ClientA, out selfEvent);
            plugin.AdmissionRun(WithIdentity(selfEvent, AdmissionIds.Host));
            Equal(1L, plugin.AdmissionRefusals, "a self-connection must be refused");
            True(!connSelf.Accepted && connSelf.CloseCalls == 1, "it must be closed exactly once");
            True(EtgMultiplayerPlugin.AdmissionLogged("self-connection"),
                "the refusal reason must name the self-connection rule");

            // (c) 不在名单里的对端。
            Scene stranger = Listen();
            plugin = NewPlugin(stranger, true);
            SteamPeerEvent strangerEvent;
            FakeBridge.Conn connStranger = Offer(stranger, AdmissionIds.ClientB, out strangerEvent);
            plugin.AdmissionRun(strangerEvent);
            Equal(1L, plugin.AdmissionRefusals, "an unexpected peer must be refused");
            True(!connStranger.Accepted && connStranger.CloseCalls == 1, "it must be closed exactly once");
            True(EtgMultiplayerPlugin.AdmissionLogged("not-an-expected-peer"),
                "the refusal reason must name the roster rule");

            // (d) 客户端不接受其他客户端发起的连接。
            Scene client = Listen();
            plugin = NewPlugin(client, false);
            SteamPeerEvent clientEvent;
            FakeBridge.Conn connClient = Offer(client, AdmissionIds.ClientA, out clientEvent);
            plugin.AdmissionRun(clientEvent);
            Equal(1L, plugin.AdmissionRefusals, "a client must refuse client-initiated inbound connections");
            True(!connClient.Accepted && connClient.CloseCalls == 1, "it must be closed exactly once");
            True(EtgMultiplayerPlugin.AdmissionLogged("client-side-inbound"),
                "the refusal reason must name the client-side rule");
        }
    }
}
