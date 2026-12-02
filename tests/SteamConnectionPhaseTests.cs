using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;
using EtgMultiplayer.SteamSocketsTests;

// 只桩 SDK 查询；成员判定、大厅相位、连接记录和绑定控制流均编译产品源码。
namespace Steamworks
{
    internal struct CSteamID
    {
        internal ulong m_SteamID;
        internal CSteamID(ulong value) { m_SteamID = value; }
    }
    internal static class SteamMatchmaking
    {
        internal const ulong LobbyId = 109775240000000001UL;
        internal static readonly List<ulong> Members = new List<ulong>();
        internal static int Queries;
        internal static int GetNumLobbyMembers(CSteamID lobby)
        {
            Queries++;
            return lobby.m_SteamID == LobbyId ? Members.Count : 0;
        }
        internal static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int index)
        {
            return new CSteamID(Members[index]);
        }
    }
    internal enum EFriendRelationship { k_EFriendRelationshipFriend }
    internal static class SteamFriends
    {
        internal static EFriendRelationship GetFriendRelationship(CSteamID id)
        {
            throw new InvalidOperationException("client binding must not query friendship");
        }
    }
}

namespace EtgMultiplayer
{
    internal static class Time
    {
        internal static double realtimeSinceStartup = 100d;
        internal static int frameCount;
        internal static float unscaledTime { get { return (float)realtimeSinceStartup; } }
    }
    internal enum SteamRoomVisibility { Unselected, Public, Friends }

    public partial class EtgMultiplayerPlugin
    {
        private enum LinkState { Idle, Listening, Connecting, Connected }
        private const int SteamSocketsVirtualPort = 17;
        private const double SteamSocketsConnectTimeoutSeconds = 20d;
        internal SteamLobbySession steamLobby;
        internal SteamSocketsTransport steamSocketsTransport;
        internal SteamConnectFlow steamSocketsFlow;
        private CSteamID steamLobbyId = new CSteamID(SteamMatchmaking.LobbyId);
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
        private readonly SteamParticipantBindings steamParticipantBindings = new SteamParticipantBindings();
        private SteamRoomVisibility steamRoomVisibility;
        private bool lobbyReturning;
        private int lobbyStage;
        internal long steamSocketsOperation, steamSocketsAttempt, steamSocketsStaleEvents;
        private long steamSocketsAttemptsStarted, steamSocketsEventsSeen;
        private ulong steamSocketsAttemptHost;
        internal ulong steamSocketsBoundHost;
        internal PeerHandle steamSocketsBoundPeer;
        private string steamError = "", linkError = "", steamJoinLobbyTarget = "";
        private LinkState link;
        private float sinceLastRx, helloTimer;
        private bool steamJoining, hosting, sessionStarted;
        private SteamBackendKind activeTransportKind = SteamBackendKind.Sockets;
        internal int ManualBinds, Rebinds, RecoveryResets, PeerClears, EnemyClears, OpenEvents;
        internal PeerHandle LastRebind;

        private SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
        private bool UseSteamTransport() { return true; }
        private bool SteamIsHostSide() { return hosting; }
        private static string OwnSteamId() { return "76561198000000002"; }
        private bool MidRunJoinAllowedInCurrentScene() { return false; }
        private int OccupiedRunSeats() { return SteamMatchmaking.Members.Count; }
        private bool IsClient { get { return !hosting; } }
        private static void LogBoth(string message) { }
        private void SetSteamEvent(string value) { if (value == "transport-open") OpenEvents++; }
        private string TransportName(SteamBackendKind value) { return value.ToString(); }
        private string SteamTransportLimitText() { return "1200B"; }
        private void LeaveSteamLobby(string reason) { steamLobby.Leave(reason); }
        private void NoteSteamInboundConnected(SteamPeerEvent ev) { }
        private void AdmitSteamIncoming(SteamPeerEvent ev) { throw new InvalidOperationException("unexpected inbound"); }
        private void HandleSteamHostPeerDisconnected(PeerHandle peer) { throw new InvalidOperationException("unexpected host disconnect"); }
        private void NoteSteamBoundPeerDisconnected(SteamPeerEvent ev) { throw new InvalidOperationException("unexpected disconnect"); }

        // 业务换绑/清状态仅记录调用；不声称验证其内部或真实 Steam。
        private bool ReconnectCurrentClient(PeerHandle peer) { return false; }
        private void PrepareClientRecovery(PeerHandle peer) { RecoveryResets++; }
        private void ClearPeerState() { PeerClears++; }
        private void ClearEnemies() { EnemyClears++; }
        private void SetManualPeer(PeerHandle peer)
        {
            SteamConnectionPhaseTests.Require(steamLobby.Phase == SteamLobbyPhase.OpeningTransport,
                "transport must not be marked open before binding");
            ManualBinds++;
        }
        private bool RebindSteamClientForReconnect(PeerHandle peer, ulong host)
        {
            SteamConnectionPhaseTests.Require(steamLobby.Phase == SteamLobbyPhase.Reconnecting,
                "reconnect must not be marked established before rebinding");
            SteamConnectionPhaseTests.Require(host.ToString(CultureInfo.InvariantCulture) == steamLobby.HostSteamId,
                "rebind must retain the selected host");
            Rebinds++;
            LastRebind = peer;
            return true;
        }
        internal bool Start(ulong host, bool recovering) { return StartSteamClientConnect(host, recovering); }
        internal void Connected(SteamPeerEvent ev) { HandleSteamSocketsEvent(ev); }
        internal void CompleteAgain(SteamPeerEvent ev) { CompleteSteamClientBinding(ev); }
        internal bool Expected(string id) { return IsExpectedSteamMember(id); }
        internal void RemoveMember(string id) { lobbyRemovedSteamIds.Add(id); }
    }

    internal static class SteamConnectionPhaseTests
    {
        private const ulong Host = 76561198000000001UL;
        private const ulong Other = 76561198000000002UL;
        private const string HostText = "76561198000000001";
        private const string OtherText = "76561198000000002";
        private static int passed, failed;
        private sealed class Scene
        {
            internal FakeBridge Bridge;
            internal FakeBridge.Conn Connection;
            internal EtgMultiplayerPlugin Plugin;
            internal SteamLobbySession Lobby { get { return Plugin.steamLobby; } }
        }

        internal static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        private static void Run(string name, Action test)
        {
            try { test(); passed++; Console.WriteLine("PASS " + name); }
            catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + " " + error.Message); }
        }
        internal static int Main(string[] args)
        {
            Run("P01", OpeningTransport);
            Run("P02", Reconnecting);
            if (args.Length == 0)
            {
                Run("P03", WrongHost);
                Run("P04", NonMember);
                Run("P05", StoppedPhases);
                Run("P06", BusinessAdmission);
                Run("P07", DuplicateConnected);
                Run("P08", AttemptHostMismatch);
                Run("P09", StaleAttempt);
                Run("P10", RemovedMember);
            }
            Console.WriteLine("STEAM_CONNECTION_PHASE_RESULT pass=" + passed + " fail=" + failed);
            return failed == 0 ? 0 : 1;
        }

        private static Scene NewScene(bool recovering)
        {
            SteamMatchmaking.Members.Clear();
            SteamMatchmaking.Members.Add(Host);
            SteamMatchmaking.Members.Add(Other);
            SteamMatchmaking.Queries = 0;
            Scene scene = new Scene();
            scene.Bridge = new FakeBridge();
            scene.Plugin = new EtgMultiplayerPlugin();
            scene.Plugin.steamSocketsTransport = new SteamSocketsTransport(scene.Bridge.Exports,
                FakeBridge.Token, delegate { return Time.realtimeSinceStartup; });
            scene.Plugin.steamLobby = new SteamLobbySession(true);
            string lobby = SteamMatchmaking.LobbyId.ToString(CultureInfo.InvariantCulture);
            SteamLobbyMetadata metadata = new SteamLobbyMetadata {
                Protocol = 1, Recovery = 1, ContentHash = "12345678", HostSteamId = HostText,
                SessionLabel = "phase-test", Joinable = true, TransportCapability = SteamTransportCapabilities.Sockets
            };
            int generation = scene.Lobby.BeginJoinLobby(lobby);
            SteamLobbyDecision entered = scene.Lobby.HandleLobbyEnter(generation, true, lobby,
                metadata.Serialize(), 2, 1, 1, "12345678", SteamTransportCapabilities.Sockets);
            Require(entered.OpenTransport && scene.Lobby.Phase == SteamLobbyPhase.OpeningTransport,
                "metadata must produce OpeningTransport");
            if (recovering)
            {
                // 建立历史会话后掉线；新尝试期间不提前推进相位。
                scene.Lobby.NoteTransportOpened(true, "previous-session");
                scene.Lobby.NoteSessionEstablished();
                scene.Lobby.NoteBaselineInstalled();
                scene.Lobby.NoteSessionFailure("connection-lost");
                double delay;
                Require(scene.Lobby.BeginReconnect(Time.realtimeSinceStartup, out delay), "begin reconnect");
            }
            return scene;
        }
        private static void Start(Scene scene, ulong host, bool recovering)
        {
            SteamLobbyPhase before = scene.Lobby.Phase;
            Require(scene.Plugin.Start(host, recovering), "start connect");
            scene.Connection = scene.Bridge.LastConnection();
            Require(scene.Lobby.Phase == before, "starting must not advance the lobby phase");
            Require(scene.Plugin.steamSocketsFlow.HasActiveAttempt, "attempt must remain pending");
            Require(scene.Plugin.ManualBinds + scene.Plugin.Rebinds == 0, "starting must not bind");
            Require(scene.Lobby.AdmittedCount == 0, "starting must not admit a business peer");
        }
        private static SteamPeerEvent ConnectedEvent(Scene scene)
        {
            scene.Bridge.MakeConnected(scene.Connection);
            scene.Plugin.steamSocketsTransport.PumpEvents();
            SteamPeerEvent ev;
            Require(scene.Plugin.steamSocketsTransport.TryDequeueEvent(out ev)
                && ev.Kind == SteamPeerEventKind.Connected, "adapter must emit Connected");
            return ev;
        }
        private static void AssertBound(Scene scene, bool recovering, SteamPeerEvent ev)
        {
            Require(scene.Lobby.Phase == (recovering ? SteamLobbyPhase.BaselineSync : SteamLobbyPhase.SessionHandshake),
                recovering ? "reconnecting-binding" : "opening-transport-binding");
            Require(scene.Plugin.steamSocketsFlow.CompletedCount == 1 && !scene.Plugin.steamSocketsFlow.HasActiveAttempt,
                "complete the real attempt exactly once");
            Require(SteamMatchmaking.Queries > 0, "directory must query SDK membership");
            Require(scene.Lobby.AdmittedCount == 0, "binding must not allocate a business slot");
            Require(scene.Plugin.ManualBinds == (recovering ? 0 : 1)
                && scene.Plugin.Rebinds == (recovering ? 1 : 0), "choose the recorded attempt branch");
            Require(scene.Plugin.RecoveryResets == (recovering ? 0 : 1)
                && scene.Plugin.PeerClears == (recovering ? 0 : 1)
                && scene.Plugin.EnemyClears == (recovering ? 0 : 1), "fresh-session resets only on first bind");
            Require(scene.Plugin.OpenEvents == (recovering ? 0 : 1), "one fresh transport-open event only");
            Require(recovering ? scene.Plugin.LastRebind.Equals(ev.Peer)
                : scene.Plugin.steamSocketsBoundPeer.Equals(ev.Peer) && scene.Plugin.steamSocketsBoundHost == Host,
                "bind the attempt peer and retain its host");
        }
        private static void AssertRejected(Scene scene, string id)
        {
            Require(scene.Plugin.ManualBinds + scene.Plugin.Rebinds + scene.Plugin.OpenEvents == 0,
                "refused connection must not bind or open");
            Require(scene.Plugin.steamSocketsFlow.CompletedCount == 0 && !scene.Plugin.steamSocketsFlow.HasActiveAttempt,
                "refused attempt must fail without completion");
            Require(scene.Plugin.steamSocketsFlow.LastFailure == "unexpected-peer:" + id,
                "reject via expected-member/attempt checks");
            Require(scene.Connection.CloseCalls == 1, "close the refused connection once");
            Require(scene.Lobby.AdmittedCount == 0, "refused peer must not acquire a slot");
        }
        private static void OpeningTransport()
        {
            Scene scene = NewScene(false);
            Start(scene, Host, false);
            SteamPeerEvent ev = ConnectedEvent(scene);
            scene.Plugin.Connected(ev);
            AssertBound(scene, false, ev);
        }
        private static void Reconnecting()
        {
            Scene scene = NewScene(true);
            Start(scene, Host, true);
            SteamPeerEvent ev = ConnectedEvent(scene);
            scene.Plugin.Connected(ev);
            AssertBound(scene, true, ev);
        }
        private static void WrongHost()
        {
            foreach (bool recovering in new bool[] { false, true })
            {
                Scene scene = NewScene(recovering);
                Start(scene, Other, recovering);
                Require(!scene.Plugin.Expected(OtherText), "another lobby member is not the host");
                scene.Plugin.Connected(ConnectedEvent(scene));
                AssertRejected(scene, OtherText);
            }
        }
        private static void NonMember()
        {
            foreach (bool recovering in new bool[] { false, true })
            {
                Scene scene = NewScene(recovering);
                Start(scene, Host, recovering);
                SteamMatchmaking.Members.Remove(Host);
                Require(!scene.Plugin.Expected(HostText), "metadata host must still be a member");
                scene.Plugin.Connected(ConnectedEvent(scene));
                AssertRejected(scene, HostText);
            }
        }
        private static void StoppedPhases()
        {
            foreach (bool leaving in new bool[] { false, true })
            {
                Scene scene = NewScene(leaving);
                Start(scene, Host, leaving);
                if (leaving)
                {
                    double delay;
                    for (int i = 0; i < SteamLobbySession.MaxReconnectAttempts; i++)
                        scene.Lobby.BeginReconnect(Time.realtimeSinceStartup, out delay);
                }
                else scene.Lobby.NoteTransportOpened(false, "cancelled-before-connected");
                Require(scene.Lobby.Phase == (leaving ? SteamLobbyPhase.Leaving : SteamLobbyPhase.Idle),
                    "reach the stopped phase via the real state machine");
                Require(scene.Lobby.HostSteamId == HostText && SteamMatchmaking.Members.Contains(Host),
                    "stopped-phase rejection must not depend on losing the host identity");
                Require(!scene.Plugin.Expected(HostText), "stopped phase must reject the expected host");
                scene.Plugin.Connected(ConnectedEvent(scene));
                AssertRejected(scene, HostText);
            }
        }
        private static void BusinessAdmission()
        {
            foreach (bool recovering in new bool[] { false, true })
            {
                Scene scene = NewScene(recovering);
                Require(scene.Plugin.Expected(HostText), "connection permission must allow the host");
                Require(!scene.Lobby.ExpectedPeer(HostText, false), "client must require host role");
                Require(!scene.Lobby.ExpectedPeer(OtherText, true), "host role must not override host identity");
                Require(scene.Lobby.AdmitPeer(HostText, 0, true) == SteamAdmission.RejectedNotInSession,
                    "connection permission must not grant business admission");
                Require(scene.Lobby.AdmittedCount == 0 && scene.Lobby.SlotOf(HostText) == -1,
                    "connection phase must not allocate slots");
            }
        }
        private static void DuplicateConnected()
        {
            foreach (bool recovering in new bool[] { false, true })
            {
                Scene scene = NewScene(recovering);
                Start(scene, Host, recovering);
                SteamPeerEvent ev = ConnectedEvent(scene);
                scene.Plugin.Connected(ev);
                AssertBound(scene, recovering, ev);
                scene.Plugin.Connected(ev);
                scene.Plugin.CompleteAgain(ev);
                AssertBound(scene, recovering, ev);
                Require(scene.Plugin.steamSocketsFlow.RejectedCompletions == 1,
                    "CompleteOnce must reject a direct repeated completion too");
            }
        }
        private static void AttemptHostMismatch()
        {
            foreach (bool recovering in new bool[] { false, true })
            {
                Scene scene = NewScene(recovering);
                Start(scene, Other, recovering);
                SteamPeerEvent ev = ConnectedEvent(scene);
                ev.RemoteSteamId = Host;
                Require(scene.Plugin.Expected(HostText), "lobby host passes member/role checks");
                scene.Plugin.Connected(ev);
                AssertRejected(scene, HostText);
            }
        }
        private static void StaleAttempt()
        {
            foreach (bool recovering in new bool[] { false, true })
            {
                Scene scene = NewScene(recovering);
                Start(scene, Host, recovering);
                SteamPeerEvent ev = ConnectedEvent(scene);
                SteamPeerEvent stale = ev;
                stale.AttemptGeneration++;
                scene.Plugin.Connected(stale);
                stale = ev;
                stale.OperationGeneration++;
                scene.Plugin.Connected(stale);
                Require(scene.Plugin.steamSocketsStaleEvents == 2 && scene.Plugin.steamSocketsFlow.HasActiveAttempt,
                    "stale events must leave the current attempt pending");
                Require(scene.Plugin.ManualBinds + scene.Plugin.Rebinds == 0, "stale events must not bind");
                scene.Plugin.Connected(ev);
                AssertBound(scene, recovering, ev);
            }
        }
        private static void RemovedMember()
        {
            foreach (bool recovering in new bool[] { false, true })
            {
                Scene scene = NewScene(recovering);
                Start(scene, Host, recovering);
                scene.Plugin.RemoveMember(HostText);
                Require(!scene.Plugin.Expected(HostText), "removed member remains denied even in SDK roster");
                scene.Plugin.Connected(ConnectedEvent(scene));
                AssertRejected(scene, HostText);
            }
        }
    }
}
