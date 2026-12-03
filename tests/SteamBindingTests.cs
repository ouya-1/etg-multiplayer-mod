using System;
using System.Collections.Generic;
using System.Globalization;

namespace EtgMultiplayer
{
    // 方案 §14.1 T01/T02 的产品入口离线用例（沿用 `test_steam_admission.ps1` 的"产品方法抽取"手法）。
    //
    // 缺口：计划 6.4/6.5 要求把客户端连接拆成「开始」与「完成」，且完成只认一次；这条产品控制流在
    // `src/EtgMultiplayerSteamBridge.cs` 里，而该文件依赖 Unity/BepInEx，离线编不了。于是由
    // `test_steam_binding.ps1` 从**当前**源码按行抽取真实的
    //   StartSteamClientConnect / FailSteamConnectAttempt / TickSteamSocketsFlow /
    //   TickSteamConnectTimeout / HandleSteamSocketsEvent / AdmitSteamIncoming / RefuseSteamIncoming /
    //   NoteSteamInboundConnected / CompleteSteamClientBinding / NoteSteamBoundPeerDisconnected /
    //   SteamIdText
    // 并校验每个方法的抽取条数；本文件只补它们引用的成员：**输入桩**（后端选择、角色、自己的
    // SteamID、名单、日志、大厅、恢复入口）与**记录桩**（谁被调用了几次）。
    //
    // 诚实边界：这里没有 Steam、没有网络。`SteamSocketsTransport`、`SteamConnectFlow`、事件代次与
    // 尝试记录都是真实产品代码，native 层是 DTO 级假件。所以 exit 0 只等于"这条产品控制流按方案的
    // 期望工作"，不等于真实双账号握手已验证。恢复换绑的**内部**
    // （`RebindSteamClientForReconnect` 定义在 src/EtgMultiplayerReconnect.cs）在这里是记录桩：
    // 只证明"恢复分支调用了它一次、且不走全新会话分支"。
    internal enum SteamLobbyPhase
    {
        Unavailable = 0,
        Idle = 1,
        Joining = 2,
        Joined = 3,
        Leaving = 4,
        Suspended = 5,
    }

    // 大厅状态机的**记录桩**（真实 `SteamLobbySession` 在 src/EtgMultiplayerSteamLobby.cs，依赖
    // Steamworks）：只回答桥问的那几个问题，并把每次调用记下来供断言。
    internal sealed class SteamLobbySession
    {
        internal SteamLobbyPhase Phase = SteamLobbyPhase.Idle;
        internal string HostSteamId = "";
        internal bool ReconnectAccepted = true;

        internal readonly List<bool> TransportOpened = new List<bool>();
        internal readonly List<string> TransportOpenedReasons = new List<string>();
        internal readonly List<string> SessionFailures = new List<string>();
        internal int ReconnectCalls;
        internal int ReconnectEstablishedCalls;
        internal double LastReconnectAt = -1d;

        internal int TransportOpenedCalls { get { return TransportOpened.Count; } }

        internal bool BeginReconnect(double now, out double delay)
        {
            ReconnectCalls++;
            LastReconnectAt = now;
            delay = ReconnectAccepted ? 0.5 : 0.0;
            return ReconnectAccepted;
        }

        internal void NoteTransportOpened(bool opened, string reason)
        {
            TransportOpened.Add(opened);
            TransportOpenedReasons.Add(reason == null ? "" : reason);
        }

        internal void NoteSessionFailure(string reason) { SessionFailures.Add(reason); }

        internal void NoteReconnectEstablished() { ReconnectEstablishedCalls++; }
    }

    // UnityEngine.Time 的输入桩：被测方法用它取"当前时刻"，夹具直接控制这个值。
    internal static class Time
    {
        internal static double realtimeSinceStartup;
    }

    public partial class EtgMultiplayerPlugin
    {
        // ---------------------------------------------------------------- 被抽取方法引用到的成员

        // `src/EtgMultiplayerMod.cs:165` 的同形镜像（本编译里没有被抽取的方法会用到它）。
        private enum LinkState { Idle, Listening, Connecting, Connected }

        private const int SteamSocketsVirtualPort = 17;
        private const double SteamSocketsConnectTimeoutSeconds = 20.0;
        private const double SteamCallbackStallSeconds = 0.5;
        private const int SteamSocketsPendingInboundLimit = 3;
        // `src/EtgMultiplayerSession.cs:26` 的同形镜像。
        private const float PeerTimeout = 8f;

        private SteamSocketsTransport steamSocketsTransport;
        private sealed class CompositeHostTransport { public void ForgetPeer(PeerHandle peer) { } }
        private CompositeHostTransport hybridHostTransport;
        private SteamConnectFlow steamSocketsFlow;
        private SteamLobbySession steamLobby;
        private string steamError = "";
        private long steamSocketsOperation;
        private long steamSocketsAttempt;
        private ulong steamSocketsAttemptHost;
        private ulong steamSocketsBoundHost;
        private PeerHandle steamSocketsBoundPeer;
        private long steamSocketsAttemptsStarted;
        private long steamSocketsEventsSeen;
        private long steamSocketsStaleEvents;
        private long steamSocketsIncomingRefused;
        private bool steamSocketsFaulted;
        private double steamLastFlowAt = -1d;
        private double steamTimeoutGraceUntil;
        private readonly Dictionary<PeerHandle, double> pendingInboundHandshakeAt = new Dictionary<PeerHandle, double>();
        private readonly List<PeerHandle> expiredInboundHandshakes = new List<PeerHandle>();
        private void DropDeferredPacketsFrom(PeerHandle handle) { }
        private long steamCallbackGaps;
        private double steamWorstCallbackGapSeconds;
        private LinkState link;
        private string linkError = "";
        private float sinceLastRx;
        private float helloTimer;
        private bool steamJoining;
        private string steamJoinLobbyTarget = "";
        private bool hosting;
        private bool sessionStarted;
        private SteamBackendKind activeTransportKind;

        // ---------------------------------------------------------------- 输入桩

        private static SteamBackendKind bindingBackend = SteamBackendKind.Sockets;
        private static bool bindingHostSide;
        private static bool bindingClientSide;
        private static bool bindingUseTransport = true;
        private static string bindingOwnSteamId = BindingIds.HostText;
        private static readonly List<string> bindingControlPeers = new List<string>();
        private static readonly List<string> bindingExpectedMembers = new List<string>();
        private static readonly List<string> bindingLog = new List<string>();
        private static readonly List<string> bindingEvents = new List<string>();
        private static readonly List<string> bindingLeaves = new List<string>();
        private static bool bindingRebindResult = true;
        private static bool bindingReconnectCurrentResult;
        private static int bindingManualPeerCalls;
        private static int bindingPrepareRecoveryCalls;
        private static int bindingClearPeerStateCalls;
        private static int bindingClearEnemiesCalls;
        private static int bindingRebindCalls;
        private static int bindingReconnectCurrentCalls;
        private static int bindingUninstallCalls;
        private static PeerHandle bindingLastManualPeer;
        private static PeerHandle bindingLastRebindPeer;

        private SteamBackendKind SelectedSteamBackendKind() { return bindingBackend; }
        private bool UseSteamTransport() { return bindingUseTransport; }
        private static void SetSteamEvent(string what) { bindingEvents.Add(what); }
        private static void LogBoth(string message) { bindingLog.Add(message); }
        private void LeaveSteamLobby(string reason) { bindingLeaves.Add(reason); }
        private void UninstallSteamBridge() { bindingUninstallCalls++; }
        private bool SteamIsHostSide() { return bindingHostSide; }
        private bool IsClient { get { return bindingClientSide; } }
        private static string OwnSteamId() { return bindingOwnSteamId; }
        private bool IsSteamControlPeer(string steamId) { return bindingControlPeers.Contains(steamId); }
        private bool IsExpectedSteamMember(string steamId) { return bindingExpectedMembers.Contains(steamId); }
        private string TransportName(SteamBackendKind kind) { return kind.ToString(); }
        private string SteamTransportLimitText() { return "1200B"; }

        // 这些是**别的**控制流（R05 的换绑内部、业务层的手握/清状态）；这里只记录调用，
        // 证明"哪条分支被走到了、走了几次"，不重复验证它们的内部。
        private bool RebindSteamClientForReconnect(PeerHandle peer, ulong host)
        {
            bindingRebindCalls++;
            bindingLastRebindPeer = peer;
            return bindingRebindResult;
        }
        private bool ReconnectCurrentClient(PeerHandle peer)
        {
            bindingReconnectCurrentCalls++;
            return bindingReconnectCurrentResult;
        }
        private void PrepareClientRecovery(PeerHandle peer) { bindingPrepareRecoveryCalls++; }
        private void ClearPeerState() { bindingClearPeerStateCalls++; }
        private void ClearEnemies() { bindingClearEnemiesCalls++; }
        private void SetManualPeer(PeerHandle peer)
        {
            bindingManualPeerCalls++;
            bindingLastManualPeer = peer;
        }
        private void HandleSteamHostPeerDisconnected(PeerHandle handle) { }

        // ---------------------------------------------------------------- 夹具对被测真实方法的窄接口

        internal static void BindingReset(SteamBackendKind backend, bool hostSide, bool clientSide, string[] members)
        {
            bindingBackend = backend;
            bindingHostSide = hostSide;
            bindingClientSide = clientSide;
            bindingUseTransport = true;
            bindingOwnSteamId = BindingIds.HostText;
            bindingRebindResult = true;
            bindingReconnectCurrentResult = false;
            bindingManualPeerCalls = 0;
            bindingPrepareRecoveryCalls = 0;
            bindingClearPeerStateCalls = 0;
            bindingClearEnemiesCalls = 0;
            bindingRebindCalls = 0;
            bindingReconnectCurrentCalls = 0;
            bindingUninstallCalls = 0;
            bindingLastManualPeer = default(PeerHandle);
            bindingLastRebindPeer = default(PeerHandle);
            bindingControlPeers.Clear();
            bindingExpectedMembers.Clear();
            bindingLog.Clear();
            bindingEvents.Clear();
            bindingLeaves.Clear();
            for (int i = 0; i < members.Length; i++)
            {
                bindingControlPeers.Add(members[i]);
                bindingExpectedMembers.Add(members[i]);
            }
        }

        internal void BindingAttach(SteamSocketsTransport transport, SteamLobbySession lobby)
        {
            steamSocketsTransport = transport;
            steamLobby = lobby;
        }

        // Unity 里"主机/客户端"由别的 partial 文件判定；这里由夹具指定。
        internal void BindingSetSessionStarted(bool value) { sessionStarted = value; }
        internal void BindingSetReconnectCurrentResult(bool value) { bindingReconnectCurrentResult = value; }
        internal static void BindingSetRebindResult(bool value) { bindingRebindResult = value; }

        internal bool BindingStart(ulong host, bool recovering) { return StartSteamClientConnect(host, recovering); }
        internal void BindingTick() { TickSteamSocketsFlow(); }
        internal void BindingHandle(SteamPeerEvent ev) { HandleSteamSocketsEvent(ev); }

        internal bool BindingTryPeer(out PeerHandle peer)
        {
            peer = default(PeerHandle);
            return steamSocketsFlow != null && steamSocketsFlow.TryGetPeer(steamSocketsAttempt, out peer);
        }

        internal bool BindingHasAttempt { get { return steamSocketsFlow != null && steamSocketsFlow.HasActiveAttempt; } }
        internal SteamConnectFlow BindingFlow { get { return steamSocketsFlow; } }
        internal long BindingAttempts { get { return steamSocketsAttemptsStarted; } }
        internal long BindingStale { get { return steamSocketsStaleEvents; } }
        internal long BindingEventsSeen { get { return steamSocketsEventsSeen; } }
        internal bool BindingFaulted { get { return steamSocketsFaulted; } }
        internal string BindingError { get { return steamError; } }
        internal long BindingAttempt { get { return steamSocketsAttempt; } }
        internal long BindingOperation { get { return steamSocketsOperation; } }
        internal ulong BindingAttemptHost { get { return steamSocketsAttemptHost; } }
        internal ulong BindingBoundHost { get { return steamSocketsBoundHost; } }
        internal PeerHandle BindingBoundPeer { get { return steamSocketsBoundPeer; } }
        // `LinkState` 是私有嵌套枚举，跨类只暴露数值（镜像定义：Idle=0/Listening=1/Connecting=2/Connected=3）。
        internal int BindingLinkValue { get { return (int)link; } }
        internal float BindingHelloTimer { get { return helloTimer; } }
        internal float BindingSinceLastRx { get { return sinceLastRx; } }
        internal bool BindingSessionStarted { get { return sessionStarted; } }
        internal bool BindingClientWantsInbound { get { return IsClient; } }

        internal static int BindingManualPeerCalls { get { return bindingManualPeerCalls; } }
        internal static PeerHandle BindingLastManualPeer { get { return bindingLastManualPeer; } }
        internal static int BindingPrepareRecoveryCalls { get { return bindingPrepareRecoveryCalls; } }
        internal static int BindingClearPeerStateCalls { get { return bindingClearPeerStateCalls; } }
        internal static int BindingClearEnemiesCalls { get { return bindingClearEnemiesCalls; } }
        internal static int BindingRebindCalls { get { return bindingRebindCalls; } }
        internal static int BindingReconnectCurrentCalls { get { return bindingReconnectCurrentCalls; } }
        internal static int BindingUninstallCalls { get { return bindingUninstallCalls; } }
        internal static bool BindingLeaveSeen(string reason) { return bindingLeaves.Contains(reason); }
        internal static bool BindingEventSeen(string what) { return bindingEvents.Contains(what); }
        internal static int BindingEventCount(string what)
        {
            int count = 0;
            for (int i = 0; i < bindingEvents.Count; i++) if (bindingEvents[i] == what) count++;
            return count;
        }
        internal static bool BindingLogged(string fragment)
        {
            for (int i = 0; i < bindingLog.Count; i++)
                if (bindingLog[i].IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }

    // 被抽取方法与夹具共用的身份常量（harness 在子命名空间里按简单名引用）。
    internal static class BindingIds
    {
        internal const ulong Host = 76561198000000001UL;
        internal const ulong ClientA = 76561198000000002UL;
        internal const string HostText = "76561198000000001";

        internal static string Text(ulong steamId) { return steamId.ToString(CultureInfo.InvariantCulture); }
    }
}

namespace EtgMultiplayer.SteamSocketsTests
{
    // 夹具（假 bridge、场景、harness）留在测试命名空间：产品 partial 类只放"被抽取方法需要的成员"。
    internal static class BindingHarness
    {
        private sealed class Scene
        {
            internal FakeBridge Bridge;
            internal SteamSocketsTransport Transport;
            internal SteamLobbySession Lobby;
            internal EtgMultiplayerPlugin Plugin;
            internal double ClockSeconds;
        }

        private static int passed;
        private static int failed;

        internal static int Main(string[] args)
        {
            string filter = args.Length > 0 ? args[0] : "";
            Run(filter, "B01", "plan-6.4",
                "starting a connect opens nothing; the Connected does the one-time open and bind", CaseB01);
            Run(filter, "B02", "plan-6.4",
                "creation failure, connect timeout and pre-handshake closure all report a closed transport", CaseB02);
            Run(filter, "B03", "plan-6.5",
                "a repeated or stale Connected never completes the attempt a second time", CaseB03);
            Run(filter, "B04", "plan-6.4",
                "a Connected from the wrong peer is closed and never bound", CaseB04);
            Run(filter, "B05", "plan-6.4",
                "a recovery attempt is answered by its own record; losing the bound peer keeps the stable host", CaseB05);
            Run(filter, "B06", "review-R01",
                "a pump failure latches the bridge off and it stops touching native", CaseB06);
            Console.WriteLine("BINDING_RESULT pass=" + passed.ToString(CultureInfo.InvariantCulture)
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

        private static Scene NewScene(bool hostSide, bool clientSide)
        {
            Scene scene = new Scene();
            scene.Bridge = new FakeBridge();
            scene.ClockSeconds = 100.0;
            Time.realtimeSinceStartup = scene.ClockSeconds;
            scene.Transport = new SteamSocketsTransport(scene.Bridge.Exports, FakeBridge.Token,
                delegate { return scene.ClockSeconds; });
            scene.Lobby = new SteamLobbySession();
            scene.Lobby.Phase = SteamLobbyPhase.Joined;
            scene.Lobby.HostSteamId = BindingIds.HostText;
            scene.Plugin = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin.BindingReset(SteamBackendKind.Sockets, hostSide, clientSide,
                new string[] { BindingIds.HostText, BindingIds.Text(BindingIds.ClientA) });
            scene.Plugin.BindingAttach(scene.Transport, scene.Lobby);
            return scene;
        }

        private static void Advance(Scene scene, double seconds)
        {
            scene.ClockSeconds += seconds;
            Time.realtimeSinceStartup = scene.ClockSeconds;
        }

        // 让 adapter 把 native 状态学进去，但**丢掉**它产生的业务事件：用例只喂合成事件。
        private static void Drain(Scene scene)
        {
            scene.Transport.PumpEvents();
            SteamPeerEvent ignored;
            while (scene.Transport.TryDequeueEvent(out ignored)) { }
        }

        private static SteamPeerEvent Connected(Scene scene, PeerHandle peer, ulong steamId)
        {
            SteamPeerEvent ev = new SteamPeerEvent();
            ev.Kind = SteamPeerEventKind.Connected;
            ev.Peer = peer;
            ev.RemoteSteamId = steamId;
            ev.OperationGeneration = scene.Plugin.BindingOperation;
            ev.AttemptGeneration = scene.Plugin.BindingAttempt;
            ev.ConnectionToken = scene.Bridge.LastAllocatedToken;
            return ev;
        }

        private static SteamPeerEvent Lost(Scene scene, PeerHandle peer, ulong steamId)
        {
            SteamPeerEvent ev = new SteamPeerEvent();
            ev.Kind = SteamPeerEventKind.Failed;
            ev.Peer = peer;
            ev.RemoteSteamId = steamId;
            ev.OperationGeneration = scene.Plugin.BindingOperation;
            ev.AttemptGeneration = scene.Plugin.BindingAttempt;
            ev.ConnectionToken = scene.Bridge.LastAllocatedToken;
            return ev;
        }

        // ---------------------------------------------------------------- 用例

        private static void CaseB01()
        {
            Scene scene = NewScene(false, true);
            True(scene.Plugin.BindingStart(BindingIds.Host, false),
                "the sockets backend must create the attempt");
            PeerHandle peer;
            True(scene.Plugin.BindingTryPeer(out peer), "the attempt must record the handle BeginConnect returned");

            // 开始 ≠ 打开：这一半绝不能碰大厅/业务层（计划 6.4）。
            Equal(0L, scene.Lobby.TransportOpenedCalls, "starting a connect must not open the transport");
            Equal(0L, EtgMultiplayerPlugin.BindingManualPeerCalls,
                "starting a connect must not bind a manual peer");
            True(!scene.Plugin.BindingBoundPeer.IsValid, "no peer may be bound before Connected");
            True(!scene.Lobby.TransportOpenedReasons.Contains("sockets-connected"),
                "the connected reason belongs to the completion half only");
            Equal(1L, scene.Plugin.BindingAttempts, "the started attempt is counted once");
            Equal(1L, scene.Bridge.ConnectCalls, "exactly one native connect is issued");
            True(!scene.Transport.IsPeerConnected(peer), "a created attempt is not a connected peer");
            Equal((long)BindingIds.Host, (long)scene.Plugin.BindingAttemptHost,
                "the expected host is recorded at start (R05 §6.1)");
            Equal(2L, scene.Plugin.BindingLinkValue, "the link goes Connecting, not Connected");
            True(!EtgMultiplayerPlugin.BindingEventSeen("transport-open"),
                "starting a connect must not emit the open event");

            // 完成：唯一一次打开 + 绑定。
            scene.Bridge.MakeConnected(scene.Bridge.LastConnection());
            scene.Plugin.BindingTick();
            Equal(1L, scene.Lobby.TransportOpenedCalls, "Connected is what opens the transport, exactly once");
            True(scene.Lobby.TransportOpened[0], "the completion must report the transport as open");
            True(scene.Lobby.TransportOpenedReasons[0] == "sockets-connected",
                "the open reason must name the sockets connect");
            Equal(1L, EtgMultiplayerPlugin.BindingManualPeerCalls, "the manual peer is set once");
            True(EtgMultiplayerPlugin.BindingLastManualPeer.Equals(peer),
                "the bound manual peer must be the handle the attempt recorded");
            True(scene.Plugin.BindingBoundPeer.Equals(peer), "the bound peer is recorded");
            Equal((long)BindingIds.Host, (long)scene.Plugin.BindingBoundHost,
                "the bound host is recorded for later reconnects (R05 §6.1)");
            Equal(1L, EtgMultiplayerPlugin.BindingPrepareRecoveryCalls,
                "the fresh-session branch resets recovery context exactly once");
            Equal(1L, EtgMultiplayerPlugin.BindingClearPeerStateCalls,
                "the fresh-session branch clears peer state exactly once");
            Equal(1L, EtgMultiplayerPlugin.BindingClearEnemiesCalls,
                "the fresh-session branch clears enemies exactly once");
            True(scene.Plugin.BindingHelloTimer == 0f,
                "the HELLO timer is re-armed at bind time (the business tick sends it)");
            True(!scene.Plugin.BindingSessionStarted,
                "session start still belongs to the business handshake");
            Equal(1L, EtgMultiplayerPlugin.BindingEventCount("transport-open"),
                "the open event happens exactly once");
            True(EtgMultiplayerPlugin.BindingLogged("Steam sockets client session"),
                "the completion path is the one that ran");
        }

        private static void CaseB02()
        {
            // (a) 创建失败：尝试当场作废，且绝不"打开"。
            Scene refused = NewScene(false, true);
            refused.Bridge.FailExport = "EgmNet_AllocateConnectionToken";
            refused.Bridge.FailExportCode = (int)EgmNetResult.EGMT_ERR_TOKEN_EXHAUSTED;
            True(!refused.Plugin.BindingStart(BindingIds.Host, false),
                "a refused connection token must fail the start");
            Equal(1L, refused.Bridge.AllocateTokenCalls, "the token is requested exactly once");
            True(!refused.Plugin.BindingHasAttempt,
                "a refused start must not leave an attempt in flight (plan 6.4)");
            Equal(0L, refused.Plugin.BindingAttempts, "a refused start is not counted as started");
            Equal(0L, refused.Lobby.TransportOpenedCalls, "a creation failure must not report an open transport");
            Equal(0L, EtgMultiplayerPlugin.BindingManualPeerCalls, "…nor bind a peer");

            // (b) 超时：显式关闭句柄 + 向大厅报 false，不是静默等待。
            Scene timedOut = NewScene(false, true);
            True(timedOut.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            FakeBridge.Conn expired = timedOut.Bridge.LastConnection();
            Advance(timedOut, 20.5);
            timedOut.Plugin.BindingTick();
            Equal(1L, timedOut.Lobby.TransportOpenedCalls, "the timeout must be reported to the lobby");
            True(!timedOut.Lobby.TransportOpened[0], "…as a closed transport");
            True(timedOut.Lobby.TransportOpenedReasons[0] == "connect-timeout",
                "…naming the timeout (plan 7.1)");
            Equal(1L, expired.CloseCalls, "the expired attempt's connection is closed exactly once");
            Equal(1L, (long)timedOut.Plugin.BindingFlow.ExpiredCount, "the attempt is retired as expired");
            True(!timedOut.Plugin.BindingHasAttempt, "no attempt is left in flight after a timeout");
            Equal(0L, EtgMultiplayerPlugin.BindingManualPeerCalls, "a timeout never binds a peer");

            // (c) 握手前被远端/本端关闭：同样只报 false。
            Scene closed = NewScene(false, true);
            True(closed.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            closed.Bridge.MakeProblem(closed.Bridge.LastConnection(), 1000, "closed-by-peer");
            closed.Plugin.BindingTick();
            Equal(1L, closed.Lobby.TransportOpenedCalls, "a pre-handshake closure is reported once");
            True(!closed.Lobby.TransportOpened[0], "…as closed");
            True(EtgMultiplayerPlugin.BindingEventSeen("transport-failed:connect-failed"),
                "…with the failure event naming the closed attempt");
            Equal(0L, EtgMultiplayerPlugin.BindingManualPeerCalls, "a failed attempt never binds a peer");

            // (d) 恢复尝试失败：安排退避，不是"打开过又失败"；退避用尽才离场。
            Scene recovering = NewScene(false, true);
            True(recovering.Plugin.BindingStart(BindingIds.Host, true), "the recovery attempt starts");
            recovering.Bridge.MakeProblem(recovering.Bridge.LastConnection(), 1000, "closed-by-peer");
            recovering.Plugin.BindingTick();
            Equal(1L, (long)recovering.Lobby.ReconnectCalls,
                "a failed recovery must schedule the next backoff (plan 7.1)");
            Equal(0L, recovering.Lobby.TransportOpenedCalls,
                "the recovery path must not report a fresh transport open");
            recovering.Lobby.ReconnectAccepted = false;
            Scene exhausted = NewScene(false, true);
            True(exhausted.Plugin.BindingStart(BindingIds.Host, true), "the recovery attempt starts");
            exhausted.Lobby.ReconnectAccepted = false;
            exhausted.Bridge.MakeProblem(exhausted.Bridge.LastConnection(), 1000, "closed-by-peer");
            exhausted.Plugin.BindingTick();
            True(EtgMultiplayerPlugin.BindingLeaveSeen("reconnect-exhausted"),
                "when the backoff is out of attempts the session is left explicitly");
        }

        private static void CaseB03()
        {
            Scene scene = NewScene(false, true);
            True(scene.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            scene.Bridge.MakeConnected(scene.Bridge.LastConnection());
            scene.Plugin.BindingTick();
            PeerHandle peer = scene.Plugin.BindingBoundPeer;
            True(peer.IsValid, "the first Connected must bind the peer");
            Equal(1L, (long)scene.Plugin.BindingFlow.CompletedCount, "the attempt completes once");

            // 重复的 Connected（同一代次、同一句柄）。
            scene.Plugin.BindingHandle(Connected(scene, peer, BindingIds.Host));
            Equal(1L, (long)scene.Plugin.BindingFlow.CompletedCount,
                "a repeated Connected must not complete anything again (still exactly one completion)");
            Equal(1L, scene.Lobby.TransportOpenedCalls, "…and must not open the transport twice");
            Equal(1L, EtgMultiplayerPlugin.BindingManualPeerCalls, "…and must not rebind the manual peer");
            Equal(1L, EtgMultiplayerPlugin.BindingEventCount("transport-open"), "…and must not re-emit the open event");
            True(scene.Plugin.BindingBoundPeer.Equals(peer), "…and must not change the bound peer");
            Equal(2L, scene.Plugin.BindingEventsSeen,
                "both the real Connected and the repetition are counted as events seen");

            // 迟到代次：绝不当成"我的"。
            SteamPeerEvent stale = Connected(scene, peer, BindingIds.Host);
            stale.AttemptGeneration = scene.Plugin.BindingAttempt + 7;
            scene.Plugin.BindingHandle(stale);
            Equal(1L, scene.Plugin.BindingStale, "an event from another attempt generation is dropped");
            SteamPeerEvent staleOperation = Connected(scene, peer, BindingIds.Host);
            staleOperation.OperationGeneration = scene.Plugin.BindingOperation + 1;
            scene.Plugin.BindingHandle(staleOperation);
            Equal(2L, scene.Plugin.BindingStale, "an event from another operation generation is dropped too");
            Equal(1L, scene.Lobby.TransportOpenedCalls, "neither stale event touches the lobby");
            Equal(1L, EtgMultiplayerPlugin.BindingManualPeerCalls, "neither stale event rebinds a peer");
        }

        private static void CaseB04()
        {
            // (a) 连到了别的成员（合法成员，但不是这次尝试预期的 host）。
            Scene scene = NewScene(false, true);
            True(scene.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            FakeBridge.Conn conn = scene.Bridge.LastConnection();
            PeerHandle peer;
            True(scene.Plugin.BindingTryPeer(out peer), "the attempt records the handle");
            scene.Bridge.MakeConnected(conn);
            Drain(scene);
            scene.Plugin.BindingHandle(Connected(scene, peer, BindingIds.ClientA));
            Equal(1L, conn.CloseCalls, "a Connected from a non-host peer must be closed");
            Equal(1L, scene.Lobby.TransportOpenedCalls, "…and reported to the lobby as closed");
            True(!scene.Lobby.TransportOpened[0], "…(closed, not open)");
            True(scene.Lobby.TransportOpenedReasons[0] == "unexpected-peer:" + BindingIds.Text(BindingIds.ClientA),
                "…naming the peer that was not the chosen host");
            True(!scene.Plugin.BindingBoundPeer.IsValid, "nothing may be bound from a wrong-peer Connected");

            // (b) 房主换人了。
            Scene changedScene = NewScene(false, true);
            True(changedScene.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            FakeBridge.Conn changedConn = changedScene.Bridge.LastConnection();
            PeerHandle changedPeer;
            True(changedScene.Plugin.BindingTryPeer(out changedPeer), "the attempt records the handle");
            changedScene.Lobby.HostSteamId = BindingIds.Text(BindingIds.ClientA);
            changedScene.Bridge.MakeConnected(changedConn);
            Drain(changedScene);
            changedScene.Plugin.BindingHandle(Connected(changedScene, changedPeer, BindingIds.Host));
            Equal(1L, changedConn.CloseCalls, "a Connected to a host that changed must be closed");
            True(changedScene.Lobby.TransportOpenedReasons[0] == "host-changed:" + BindingIds.Text(BindingIds.Host),
                "…naming the host-changed rule (bind never follows a new host)");
            Equal(0L, EtgMultiplayerPlugin.BindingManualPeerCalls, "…and binds nothing");

            // (c) 连接起来了但没有身份：按协议错误显式关闭。
            Scene anonymous = NewScene(false, true);
            True(anonymous.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            FakeBridge.Conn anonConn = anonymous.Bridge.LastConnection();
            PeerHandle anonPeer;
            True(anonymous.Plugin.BindingTryPeer(out anonPeer), "the attempt records the handle");
            anonymous.Bridge.MakeConnected(anonConn);
            Drain(anonymous);
            anonymous.Plugin.BindingHandle(Connected(anonymous, anonPeer, 0UL));
            Equal(1L, anonConn.CloseCalls, "a Connected without identity must be closed");
            True(anonymous.Lobby.TransportOpenedReasons[0] == "connected-without-identity",
                "…naming the missing identity");
            Equal(0L, EtgMultiplayerPlugin.BindingManualPeerCalls, "…and binds nothing");
        }

        private static void CaseB05()
        {
            // (a) 恢复尝试：由记录回答"这是恢复"，走换绑而不是全新会话。
            Scene scene = NewScene(false, true);
            True(scene.Plugin.BindingStart(BindingIds.Host, true), "the recovery attempt starts");
            scene.Bridge.MakeConnected(scene.Bridge.LastConnection());
            scene.Plugin.BindingTick();
            Equal(1L, (long)EtgMultiplayerPlugin.BindingRebindCalls,
                "the recovery path rebinds the fresh handle exactly once (R05 §6.2)");
            Equal(0L, EtgMultiplayerPlugin.BindingManualPeerCalls,
                "the recovery path must not re-bind a manual peer");
            Equal(0L, EtgMultiplayerPlugin.BindingPrepareRecoveryCalls,
                "the recovery path must not redo the fresh-session recovery reset");
            Equal(0L, EtgMultiplayerPlugin.BindingClearPeerStateCalls,
                "the recovery path must not clear peer state again");
            Equal(1L, (long)scene.Lobby.ReconnectEstablishedCalls,
                "the lobby learns the reconnect was established");
            Equal(0L, scene.Lobby.TransportOpenedCalls,
                "the recovery path does not report a fresh transport open");
            True(!scene.Plugin.BindingHasAttempt, "the completed attempt is no longer in flight");

            // (b) 已绑定连接断开：保留稳定 host，不递归连接，相位交还给恢复 tick。
            Scene bound = NewScene(false, true);
            True(bound.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            bound.Bridge.MakeConnected(bound.Bridge.LastConnection());
            bound.Plugin.BindingTick();
            PeerHandle peer = bound.Plugin.BindingBoundPeer;
            True(peer.IsValid, "the fresh bind records the peer");
            int connects = bound.Bridge.ConnectCalls;
            int recoveries = EtgMultiplayerPlugin.BindingReconnectCurrentCalls;
            bound.Plugin.BindingSetSessionStarted(true);
            bound.Plugin.BindingHandle(Lost(bound, peer, BindingIds.Host));
            Equal(1L, (long)bound.Lobby.SessionFailures.Count,
                "losing the bound peer is reported to the lobby once");
            True(bound.Lobby.SessionFailures[0] == "sockets-bound-peer-closed",
                "…with the bound-peer reason (R05 §6.3)");
            True(!bound.Plugin.BindingBoundPeer.IsValid, "the bound peer is cleared");
            Equal((long)BindingIds.Host, (long)bound.Plugin.BindingBoundHost,
                "the stable host is KEPT for the reconnect");
            Equal((long)connects, (long)bound.Bridge.ConnectCalls,
                "the disconnect callback must not start a new connect on its own");
            Equal(2L, bound.Plugin.BindingLinkValue, "the link is pushed back to Connecting");
            True(bound.Plugin.BindingSinceLastRx == 8f,
                "the receive clock is forced stale so the recovery tick acts");
            Equal((long)recoveries, (long)EtgMultiplayerPlugin.BindingReconnectCurrentCalls,
                "the disconnect must not re-enter the recovery entry point");
        }

        private static void CaseB06()
        {
            Scene scene = NewScene(false, true);
            True(scene.Plugin.BindingStart(BindingIds.Host, false), "the attempt starts");
            // 审查 W01 的原始见证：泵读取失败（-10）被上层吞掉，会话只能等满 20 秒超时。
            scene.Bridge.FailExport = "EgmNet_DrainEvents";
            scene.Bridge.FailExportCode = (int)EgmNetResult.EGMT_ERR_BUFFER_TOO_SMALL;
            scene.Plugin.BindingTick();
            True(scene.Plugin.BindingFaulted, "a pump failure must latch the sockets backend off");
            True(EtgMultiplayerPlugin.BindingLeaveSeen("sockets-pump-failed"),
                "…and leave the Steam lobby with the pump reason");
            Equal(1L, (long)EtgMultiplayerPlugin.BindingUninstallCalls,
                "…and uninstall the bridge exactly once");
            True(EtgMultiplayerPlugin.BindingEventSeen("sockets-pump-failed"),
                "…and surface the failure as an event");
            True(scene.Plugin.BindingError.Length > 0, "…carrying the adapter's error text");
            True(scene.Plugin.BindingError == scene.Transport.LastError,
                "…verbatim, so the operator sees the real native message");
            True(scene.Transport.BridgeErrors >= 1L, "the adapter counted the bridge error");
            int drains = scene.Bridge.DrainCalls;
            scene.Plugin.BindingTick();
            Equal((long)drains, (long)scene.Bridge.DrainCalls,
                "the latched transport must not touch native again (review R01)");
            True(EtgMultiplayerPlugin.BindingLogged("latched off"),
                "the latch reason must be logged for the operator");
        }
    }
}
