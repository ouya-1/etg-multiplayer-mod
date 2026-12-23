public sealed class GameManager
{
    public static bool HasInstance { get { return false; } }
    public static GameManager Instance { get { return null; } }
    public bool IsLoadingLevel { get { return false; } }
    public bool IsFoyer { get { return false; } }
    public bool InMainMenu { get { return false; } }
    public bool IsPaused { get { return false; } }
    public void ForceUnpause() { }
    public void LoadMainMenu() { }
}

public static class SaveManager
{
    public static void DeleteCurrentSlotMidGameSave() { }
}

namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup, unscaledTime; }
}

namespace Steamworks
{
    using System;
    using System.Collections.Generic;
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
    }
    public enum EChatRoomEnterResponse { k_EChatRoomEnterResponseSuccess = 1 }
    public enum EP2PSend
    {
        k_EP2PSendUnreliable, k_EP2PSendUnreliableNoDelay,
        k_EP2PSendReliable, k_EP2PSendReliableWithBuffering
    }
    public struct LobbyEnter_t
    {
        public ulong m_ulSteamIDLobby;
        public uint m_EChatRoomEnterResponse;
        public bool m_bLocked;
    }
    public struct P2PSessionState_t
    {
        public byte m_bConnectionActive, m_bConnecting, m_bUsingRelay, m_eP2PSessionError;
        public int m_nBytesQueuedForSend, m_nPacketsQueuedForSend;
        public uint m_nRemoteIP;
        public ushort m_nRemotePort;
    }
    public static class SteamNetworking
    {
        public static bool AcceptResult, ThrowAccept;
        public static int AcceptCalls;
        public static readonly List<ulong> Closed = new List<ulong>();
        public static bool AcceptP2PSessionWithUser(CSteamID peer)
        {
            AcceptCalls++;
            if (ThrowAccept) throw new InvalidOperationException("sdk-unavailable");
            return AcceptResult;
        }
        public static bool CloseP2PSessionWithUser(CSteamID peer) { Closed.Add(peer.m_SteamID); return true; }
        public static bool IsP2PPacketAvailable(out uint size, int channel) { size = 0; return false; }
        public static bool ReadP2PPacket(byte[] buffer, uint size, out uint read, out CSteamID peer, int channel)
        { read = 0; peer = default(CSteamID); return false; }
        public static bool GetP2PSessionState(CSteamID peer, out P2PSessionState_t state)
        { state = new P2PSessionState_t(); return false; }
        public static bool SendP2PPacket(CSteamID peer, byte[] buffer, uint size, EP2PSend kind, int channel) { return true; }
    }
    public static class SteamMatchmaking
    {
        public static string Metadata, Visibility = "friends";
        public static readonly HashSet<ulong> Memberships = new HashSet<ulong>();
        public static readonly List<ulong> Left = new List<ulong>();
        public static string GetLobbyData(CSteamID lobby, string key)
        {
            if (key == EtgMultiplayer.SteamLobbyMetadata.Key) return Metadata;
            return key == "etgm_visibility" ? Visibility : "room";
        }
        public static int GetNumLobbyMembers(CSteamID lobby) { return 2; }
        public static int GetLobbyMemberLimit(CSteamID lobby) { return 4; }
        public static bool DeleteLobbyData(CSteamID lobby, string key) { return false; }
        public static bool RequestLobbyData(CSteamID lobby) { return true; }
        public static bool SetLobbyJoinable(CSteamID lobby, bool joinable) { return true; }
        public static void LeaveLobby(CSteamID lobby) { Left.Add(lobby.m_SteamID); Memberships.Remove(lobby.m_SteamID); }
    }
}

namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Steamworks;
    using UnityEngine;

    public static class WireProtocol { __COMPATIBILITY__ }
    public enum SteamRoomVisibility { Unselected, Public, Friends }
    public static class SteamRoomText { public static string Clean(string value, int maxBytes) { return value; } }

    public partial class EtgMultiplayerPlugin
    {
        __PRODUCT_MEMBERS__

        private enum TransportKind { None, Udp, Steam, Hybrid }
        private enum LinkState { Connecting, Connected }
        private const ulong HostId = 76561198000000001UL, LobbyId = 109775240000000001UL;
        private const int RecoveryFormat = 10;
        private SteamLobbySession steamLobby = new SteamLobbySession(true);
        private CSteamID steamLobbyId;
        private int steamOperation;
        private float steamOperationDeadline;
        private long steamEnterResults, steamLeaves, steamSocketsAttemptsStarted;
        private string steamLastEnterDetail, steamRoomName, steamLastEvent, steamError = "", linkError;
        private string steamContentHash = "1234ABCD";
        private SteamRoomVisibility steamRoomVisibility;
        private SteamBackendKind backend;
        private SteamP2PTransport steamTransport;
        private SocketsBoundary steamSocketsTransport;
        private SteamConnectFlow steamSocketsFlow;
        private long steamSocketsOperation, steamSocketsAttempt;
        private ulong steamSocketsAttemptHost, steamSocketsBoundHost;
        private PeerHandle steamSocketsBoundPeer;
        private double steamTimeoutGraceUntil;
        private readonly Dictionary<PeerHandle, double> pendingInboundHandshakeAt = new Dictionary<PeerHandle, double>();
        private LinkState link;
        private float helloTimer;
        private bool hosting, sessionStarted, HasManualPeer;
        private bool IsClient { get { return !hosting && HasManualPeer; } }
        private ITransport activeTransport, hybridHostTransport, udpTransport = new TransportBoundary();
        private TransportKind activeTransportKind = TransportKind.Udp;
        private int bindings, cancelledMembership, clearedBindings;
        private static int checks, failures;
        private string ActiveSteamTransportCapability { get { return SteamTransportCapabilities.For(backend); } }

        private class TransportBoundary : ITransport
        {
            public TransportState State { get { return TransportState.Listening; } }
            public int MaxDatagramBytes { get { return 1200; } }
            public ReceiveResult Receive(out ReceivedPacket packet) { packet = null; return ReceiveResult.Empty; }
            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count) { return SendResult.Sent; }
            public virtual void Close(PeerHandle peer, DisconnectReason reason) { }
            public void Dispose() { }
        }
        private sealed class SocketsBoundary : TransportBoundary
        {
            public bool ConnectAccepted;
            public int Attempts, AllClosed, PeersClosed;
            public readonly HashSet<int> Pending = new HashSet<int>();
            public bool BeginConnect(ulong host, int port, long operation, long attempt, out PeerHandle peer, out string error)
            {
                Attempts++;
                peer = default(PeerHandle);
                error = ConnectAccepted ? "" : "native-connect-refused";
                if (!ConnectAccepted) return false;
                peer = new PeerHandle { id = PeerHandleAllocator.Next() };
                Pending.Add(peer.id);
                return true;
            }
            public override void Close(PeerHandle peer, DisconnectReason reason) { PeersClosed++; Pending.Remove(peer.id); }
            public void CloseAll(DisconnectReason reason) { AllClosed++; Pending.Clear(); }
        }
        private SteamBackendKind SelectedSteamBackendKind() { return backend; }
        private void InstallSteamTransport()
        {
            if (backend == SteamBackendKind.Sockets)
            {
                if (steamSocketsTransport == null) steamSocketsTransport = new SocketsBoundary();
            }
            else if (steamTransport == null) steamTransport = new SteamP2PTransport();
        }
        private bool UseSteamTransport()
        {
            InstallSteamTransport();
            activeTransport = backend == SteamBackendKind.Sockets ? (ITransport)steamSocketsTransport : steamTransport;
            activeTransportKind = TransportKind.Steam;
            return true;
        }
        private void BeginSteamClientSession(CSteamID host) { bindings++; HasManualPeer = true; }
        private bool ValidateSteamRoomAuthority(CSteamID lobby, string text, out bool recovering) { recovering = false; return true; }
        private void NoteSteamCallback(string name, bool stale) { }
        private void ReleaseStaleSteamLobby(ulong lobby) { }
        private sealed class StateCoalescerStub { public void Clear() { } }
        private readonly StateCoalescerStub stateCoalescer = new StateCoalescerStub();
        private float steamMembershipRefreshAt;
        private bool pendingSteamRemovedReturnToMenu;
        private bool reopenNetworkMenuAfterLeave;
        private bool listenFailed;
        private bool leavingSession;
        private void RefreshSteamMembership() { }
        private void ReleaseRecoveryProtection() { }
        private void ResetLocalSessionState() { sessionStarted = false; HasManualPeer = false; hosting = false; }
        private void RefreshSteamRoster() { }
        private void SetSteamEvent(string text) { steamLastEvent = text; }
        private void LogBoth(string text) { }
        private void CancelSteamMembershipRecovery() { cancelledMembership++; }
        private void ClearSteamParticipantBindings() { clearedBindings++; }
        private static string OwnSteamId() { return "76561198000000002"; }
        private static ulong OwnSteamIdValue() { return 76561198000000002UL; }
        private bool IsActualSteamMember(string id) { return SteamMatchmaking.Memberships.Contains(LobbyId); }
        private void LeaveNetworkSession(string reason, bool notifyPeers)
        {
            if (notifyPeers) throw new Exception("Must not send a leave packet over this route");
            HasManualPeer = sessionStarted = hosting = false; LeaveSteamLobby(reason);
        }
        private void SetSteamNotice(string text, float seconds) { }
        private void BeginSteamMembershipRecovery() { throw new Exception("Unexpected membership-recovery endpoint"); }
        private string TransportName(TransportKind kind) { return kind.ToString(); }
        private string SteamDiagnosticsLine() { return "boundary"; }
        private string MenuText(string english, string chinese) { return english; }

        private static EtgMultiplayerPlugin New(SteamBackendKind backend, bool accepted)
        {
            Time.realtimeSinceStartup = Time.unscaledTime = 1f;
            SteamMatchmaking.Left.Clear();
            SteamMatchmaking.Memberships.Clear();
            SteamNetworking.Closed.Clear();
            SteamNetworking.AcceptCalls = 0;
            SteamNetworking.AcceptResult = accepted;
            SteamNetworking.ThrowAccept = false;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { backend = backend };
            if (backend == SteamBackendKind.Sockets) plugin.steamSocketsTransport = new SocketsBoundary { ConnectAccepted = accepted };
            return plugin;
        }
        private void Enter()
        {
            SteamMatchmaking.Metadata = new SteamLobbyMetadata {
                Protocol = WireProtocol.CompatibilityRevision, Recovery = RecoveryFormat,
                ContentHash = steamContentHash, HostSteamId = HostId.ToString(CultureInfo.InvariantCulture),
                SessionLabel = "fixture", Joinable = true, TransportCapability = ActiveSteamTransportCapability
            }.Serialize();
            steamOperation = steamLobby.BeginJoinLobby(LobbyId.ToString(CultureInfo.InvariantCulture));
            SteamMatchmaking.Memberships.Add(LobbyId);
            HandleSteamLobbyEnter(steamOperation, LobbyId.ToString(CultureInfo.InvariantCulture),
                new LobbyEnter_t { m_ulSteamIDLobby = LobbyId, m_EChatRoomEnterResponse = 1 }, false);
        }
        private static void Check(bool condition, string name)
        {
            checks++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            if (!condition) failures++;
        }
        private void CheckLeft(string label)
        {
            Check(SteamMatchmaking.Left.Count == 1 && SteamMatchmaking.Left[0] == LobbyId,
                label + "-sdk-leave-called-once");
            Check(!SteamMatchmaking.Memberships.Contains(LobbyId), label + "-membership-released");
            Check(steamLobbyId.m_SteamID == 0 && steamLobby.CurrentLobbyId == "" && !SteamHasLobby,
                label + "-both-lobby-identities-cleared");
            Check(steamLobby.Phase == SteamLobbyPhase.Idle && steamLobby.HostSteamId == "",
                label + "-state-machine-retired");
            Check(bindings == 0 && !HasManualPeer && !sessionStarted && !hosting,
                label + "-no-gameplay-bind-created");
            Check(cancelledMembership == 1 && clearedBindings == 1 && steamOperation == -1 && steamOperationDeadline == 0f,
                label + "-existing-leave-services-called");
            Check(steamError.Length > 0 && steamLastEvent.StartsWith("transport-failed:", StringComparison.Ordinal),
                label + "-failure-message-survives-callback");
        }
        private void SeedPlayingRecovery()
        {
            if (backend == SteamBackendKind.Sockets)
            {
                SteamConnectFlow.AttemptRecord completed;
                string error;
                if (!steamSocketsFlow.CompleteOnce(steamSocketsAttempt, out completed, out error)) throw new Exception(error);
                steamSocketsTransport.Pending.Clear();
                steamLobby.NoteTransportOpened(true, "fixture-connected-endpoint");
                HasManualPeer = true;
            }
            steamLobby.NoteSessionEstablished();
            steamLobby.NoteBaselineInstalled();
            sessionStarted = true;
            steamSocketsBoundHost = HostId;
            steamSocketsBoundPeer = new PeerHandle { id = 500 };
            steamLobby.NoteSessionFailure("network-loss-input");
            double delay;
            if (!steamLobby.BeginReconnect(Time.realtimeSinceStartup, out delay)) throw new Exception("Recovery setup failed");
        }
        public static void RunSteamFailure()
        {
            EtgMultiplayerPlugin plugin = New(SteamBackendKind.LegacyP2P, false);
            plugin.Enter();
            Check(SteamNetworking.AcceptCalls == 1, "legacy-refusal-executes-real-accept");
            plugin.CheckLeft("legacy-refusal");
            plugin = New(SteamBackendKind.LegacyP2P, false);
            SteamNetworking.ThrowAccept = true;
            plugin.Enter();
            plugin.CheckLeft("legacy-sdk-exception");
            plugin = New(SteamBackendKind.Sockets, false);
            plugin.Enter();
            Check(plugin.steamSocketsTransport.Attempts == 1, "sockets-refusal-attempted-once");
            plugin.CheckLeft("sockets-refusal");
            Check(!plugin.steamSocketsFlow.HasActiveAttempt && plugin.steamSocketsTransport.AllClosed == 1,
                "sockets-refusal-clears-attempt-and-adapter");
            Check(plugin.activeTransport == plugin.udpTransport && plugin.activeTransportKind == TransportKind.Udp,
                "sockets-refusal-releases-inactive-steam-selector");
            plugin = New(SteamBackendKind.Sockets, true);
            plugin.Enter();
            int generation = plugin.steamLobby.OperationGeneration;
            Check(plugin.steamLobby.Phase == SteamLobbyPhase.OpeningTransport && SteamMatchmaking.Left.Count == 0,
                "sockets-pending-attempt-keeps-room");
            Time.realtimeSinceStartup = 20.9f;
            plugin.TickSteamConnectTimeout();
            Check(plugin.steamSocketsFlow.HasActiveAttempt && SteamMatchmaking.Left.Count == 0, "sockets-before-deadline-keeps-attempt");
            Time.realtimeSinceStartup = 21f;
            plugin.TickSteamConnectTimeout();
            plugin.CheckLeft("sockets-timeout");
            Check(plugin.steamSocketsTransport.PeersClosed == 1 && plugin.steamSocketsTransport.AllClosed == 1
                && plugin.steamSocketsTransport.Pending.Count == 0, "sockets-timeout-closes-native-boundary-record");
            Check(plugin.steamLobby.OperationGeneration > generation && !plugin.steamSocketsFlow.HasActiveAttempt,
                "sockets-timeout-invalidates-old-generation");
            long leaves = plugin.steamLeaves;
            plugin.TickSteamConnectTimeout();
            Check(plugin.steamLeaves == leaves && SteamMatchmaking.Left.Count == 1, "sockets-timeout-does-not-repeat-leave");
            foreach (SteamBackendKind backend in new[] { SteamBackendKind.LegacyP2P, SteamBackendKind.Sockets })
            {
                plugin = New(backend, true);
                plugin.Enter();
                if (backend == SteamBackendKind.LegacyP2P)
                    Check(plugin.bindings == 1 && plugin.steamLobby.Phase == SteamLobbyPhase.SessionHandshake,
                        "legacy-success-still-starts-handshake");
                plugin.SeedPlayingRecovery();
                if (backend == SteamBackendKind.Sockets)
                {
                    Check(plugin.StartSteamClientConnect(HostId, true), "sockets-recovery-attempt-starts");
                    Time.realtimeSinceStartup = 21f;
                    plugin.TickSteamConnectTimeout();
                }
                else
                {
                    SteamNetworking.AcceptResult = false;
                    Time.realtimeSinceStartup = 1.5f;
                    plugin.TickSteamReconnect(0.1f);
                }
                string label = backend.ToString();
                Check(SteamMatchmaking.Left.Count == 0 && SteamMatchmaking.Memberships.Contains(LobbyId), label + "-recovery-failure-keeps-membership");
                Check(plugin.steamLobby.Phase == SteamLobbyPhase.Reconnecting && plugin.steamLobby.ReconnectAttempts == 2,
                    label + "-recovery-failure-keeps-bounded-backoff");
                Check(plugin.sessionStarted && plugin.HasManualPeer && plugin.steamSocketsBoundHost == HostId
                    && plugin.steamSocketsBoundPeer.id == 500, label + "-recovery-failure-keeps-bound-identity");
                Check(plugin.cancelledMembership == 0 && plugin.clearedBindings == 0, label + "-recovery-does-not-call-leave-services");
            }
            plugin = New(SteamBackendKind.LegacyP2P, true);
            plugin.Enter(); plugin.SeedPlayingRecovery();
            SteamMatchmaking.Visibility = "public";
            int acceptsBefore = SteamNetworking.AcceptCalls;
            Time.realtimeSinceStartup = 1.5f; plugin.TickSteamReconnect(0.1f);
            Check(SteamMatchmaking.Left.Count == 1 && plugin.steamLobby.CurrentLobbyId == "" && SteamNetworking.AcceptCalls == acceptsBefore
                && SteamNetworking.Closed.Contains(HostId) && plugin.steamTransport.PeerCount == 0,
                "legacy-already-member-refuses-reconnect-after-visibility-change");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            if (failures != 0) throw new Exception("Steam first-connect cleanup failures=" + failures);
        }
    }
}
