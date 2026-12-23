using System;
using System.Collections.Generic;
using Steamworks;

namespace Steamworks
{
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
    }
    public static class SteamMatchmaking
    {
        public static int leaves, closed;
        public static bool DeleteLobbyData(CSteamID lobby, string key) { return false; }
        public static void LeaveLobby(CSteamID lobby) { leaves++; }
        public static bool SetLobbyJoinable(CSteamID lobby, bool joinable)
        { if (!joinable) closed++; return true; }
    }
    public enum EFriendRelationship { k_EFriendRelationshipFriend }
}

public static class SaveManager
{
    public static void DeleteCurrentSlotMidGameSave() { }
}

namespace Steamworks
{
    public static class SteamFriends
    {
        public static EFriendRelationship GetFriendRelationship(CSteamID identity)
        { throw new InvalidOperationException("Unexpected host friendship query"); }
    }
}
namespace EtgMultiplayer
{
    public enum ChannelId { Control }
    internal interface ITransport { }
    internal enum SteamBackendKind { Sockets }
    internal enum SteamRoomVisibility { Unselected, Public, Friends }
    internal enum DisconnectReason { LocalClose, ProtocolError, Timeout }
    internal enum SteamPeerEventKind { Connected, IncomingConnection, Failed, Closed }
    internal struct SteamPeerEvent
    {
        internal long OperationGeneration, AttemptGeneration;
        internal PeerHandle Peer;
        internal ulong RemoteSteamId;
        internal SteamPeerEventKind Kind;
        internal int EndReason;
        internal string EndDebug;
    }
    internal static class SteamPendingObservation
    {
        internal static Action<SteamLobbySession> Validating;
        internal static void ObserveValidating(SteamLobbySession lobby)
        { if (Validating != null) Validating(lobby); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class SteamAdapter : ITransport
        {
            internal bool connected, closed;
            internal int starts, closes;
            internal SteamPeerEvent completion;
            internal bool BeginConnect(ulong host, int port, long operation, long attempt,
                out PeerHandle peer, out string error)
            {
                starts++; closed = false;
                peer = new PeerHandle { value = 900 + starts };
                completion = new SteamPeerEvent { Peer = peer, RemoteSteamId = host,
                    OperationGeneration = operation, AttemptGeneration = attempt, Kind = SteamPeerEventKind.Connected };
                error = "";
                return true;
            }
            internal bool IsPeerConnected(PeerHandle peer)
            { return connected && !closed && completion.Peer.Equals(peer); }
            internal void Close(PeerHandle peer, DisconnectReason reason) { closed = true; connected = false; closes++; }
            internal void CloseAll(DisconnectReason reason) { closed = true; connected = false; closes++; }
        }
        private const int SteamSocketsVirtualPort = 17;
        private const double SteamSocketsConnectTimeoutSeconds = 20d;
        private SteamAdapter steamSocketsTransport = new SteamAdapter(), steamTransport = new SteamAdapter();
        private SteamConnectFlow steamSocketsFlow;
        private long steamSocketsOperation, steamSocketsAttempt, steamSocketsAttemptsStarted;
        private long steamSocketsEventsSeen, steamSocketsStaleEvents;
        private ulong steamSocketsAttemptHost, steamSocketsBoundHost;
        private PeerHandle steamSocketsBoundPeer;
        private double steamTimeoutGraceUntil;
        private readonly Dictionary<PeerHandle, double> pendingInboundHandshakeAt = new Dictionary<PeerHandle, double>();
        private int steamOperation = -1;
        private float steamOperationDeadline;
        private CSteamID steamLobbyId;
        private string steamError = "", steamLastEvent = "";
        private string steamMembershipOwnId = OwnSteamId();
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
        private readonly List<string> steamMembershipSnapshot = new List<string>();
        private readonly SteamParticipantBindings steamParticipantBindings = new SteamParticipantBindings();
        private SteamRoomVisibility steamRoomVisibility = SteamRoomVisibility.Public;
        private readonly HashSet<string> actualSteamMembers = new HashSet<string>();
        private static string OwnSteamId() { return "76561198000000002"; }
        private static SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
        private ITransport SelectedSteamTransportInstance() { return steamSocketsTransport; }
        private void InstallSteamTransport() { events.Add("install-steam"); }
        private bool IsActualSteamMember(string identity)
        { return steamLobbyId.m_SteamID != 0 && actualSteamMembers.Contains(identity); }
        private void CancelSteamMembershipRecovery() { events.Add("cancel-membership"); }
        private void ClearSteamParticipantBindings() { steamParticipantBindings.Clear(); }
        private void SetSteamEvent(string value) { steamLastEvent = value; }
        private string SteamDiagnosticsLine() { return "fixture-sdk-endpoints"; }
        private string SteamTransportLimitText() { return "1200B"; }
        private void NoteSteamInboundConnected(SteamPeerEvent value)
        { throw new InvalidOperationException("Unexpected inbound completion"); }
        private void AdmitSteamIncoming(SteamPeerEvent value)
        { throw new InvalidOperationException("Unexpected inbound admission"); }
        private void HandleSteamHostPeerDisconnected(PeerHandle value)
        { throw new InvalidOperationException("Unexpected host disconnect"); }
        private void NoteSteamBoundPeerDisconnected(SteamPeerEvent value)
        { throw new InvalidOperationException("Unexpected bound disconnect"); }
        private bool RebindSteamClientForReconnect(PeerHandle peer, ulong host)
        { throw new InvalidOperationException("Reconnect binding is outside this first-connect fixture"); }
    }
}
