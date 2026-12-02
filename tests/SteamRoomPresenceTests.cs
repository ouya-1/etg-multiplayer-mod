using System;
using System.Collections.Generic;
using Steamworks;

namespace Steamworks
{
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong id) { m_SteamID = id; }
        public static bool operator ==(CSteamID a, CSteamID b) { return a.m_SteamID == b.m_SteamID; }
        public static bool operator !=(CSteamID a, CSteamID b) { return !(a == b); }
        public override int GetHashCode() { return m_SteamID.GetHashCode(); }
        public override bool Equals(object other) { return other is CSteamID && this == (CSteamID)other; }
    }
    public struct GameLobbyJoinRequested_t { public CSteamID m_steamIDLobby; }
    public struct GameRichPresenceJoinRequested_t { public string m_rgchConnect; }
    public sealed class Callback<T>
    {
        internal static Action<T> Handler;
        public static Callback<T> Create(Action<T> callback) { Handler = callback; return new Callback<T>(); }
        public void Unregister() { Handler = null; }
    }
    public enum EFriendRelationship { k_EFriendRelationshipNone, k_EFriendRelationshipFriend }
    internal static class SteamFriends
    {
        internal static readonly Dictionary<string,string> Keys = new Dictionary<string,string>();
        internal static int Writes, Clears, FailedClears, Retracts;
        internal static bool Online = true, Friend = true, RefuseNextRetract;
        internal static bool SetRichPresence(string key, string value)
        {
            if (!Online) return false;
            if (key == "connect" && value == null)
            {
                Retracts++;
                if (RefuseNextRetract) { RefuseNextRetract = false; return false; }
            }
            Writes++;
            if (value == null) Keys.Remove(key); else Keys[key] = value;
            return true;
        }
        internal static void ClearRichPresence()
        {
            if (!Online) { FailedClears++; throw new InvalidOperationException("Steam not available"); }
            Clears++; Keys.Clear();
        }
        internal static string GetFriendPersonaName(CSteamID id) { return "fixture"; }
        internal static EFriendRelationship GetFriendRelationship(CSteamID id)
        { return Friend ? EFriendRelationship.k_EFriendRelationshipFriend : EFriendRelationship.k_EFriendRelationshipNone; }
    }
    internal static class SteamMatchmaking
    {
        internal static ulong[] Roster; internal static ulong Owner;
        internal static string Phase, Reserved, Visibility, Metadata;
        internal static int Limit;
        internal static CSteamID GetLobbyOwner(CSteamID id) { return new CSteamID(Owner); }
        internal static CSteamID GetLobbyMemberByIndex(CSteamID id, int i) { return new CSteamID(Roster[i]); }
        internal static int GetNumLobbyMembers(CSteamID id) { return Roster.Length; }
        internal static int GetLobbyMemberLimit(CSteamID id) { return Limit; }
        internal static string GetLobbyData(CSteamID id, string key)
        {
            switch (key) {
                case EtgMultiplayer.SteamLobbyMetadata.Key: return Metadata;
                case EtgMultiplayer.SteamRejoinRules.MetadataKey: return Reserved;
                case "etgm_phase": return Phase;
                case "etgm_mod": return "etg-multiplayer";
                case "etgm_discovery": return "1";
                case "etgm_visibility": return Visibility;
                default: return "";
            }
        }
        internal static bool SetLobbyJoinable(CSteamID room, bool value) { return true; }
        internal static bool DeleteLobbyData(CSteamID room, string key) { return true; }
        internal static void LeaveLobby(CSteamID room) { }
    }
}
namespace EtgMultiplayer
{
    internal static class Time { internal static float unscaledTime; }
    internal class GameManager { internal static bool HasInstance = true; internal static GameManager Instance = new GameManager(); internal bool IsLoadingLevel; }
    internal static class Foyer { internal static bool DoMainMenu = true; }
    public partial class EtgMultiplayerPlugin
    {
        private const ulong Host = 76561198000000001UL, Guest = Host+1, Third = Host+2, Fourth = Host+3, Room = 109775240000000001UL;
        private ulong own;
        private bool hosting, sessionStarted, lobbyReturning;
        private SteamBackendKind backend = SteamBackendKind.LegacyP2P;
        private SteamBackendKind SelectedSteamBackendKind() { return backend; }
        private int closeCalls, sends;
        private enum LinkState { Idle, Listening, Connected }
        private LinkState link; private string linkError;
        private Guid admissionAttemptId; private uint sessionEpoch;
        private int hostFloorCounter, myFloor; private float followLoadTimer, startLoadTimer;
        private bool pendingStartSeen, listenFailed, localSessionLeftNatively, nativeSessionExitTeardownPending, steamJoining;
        private string steamJoinLobbyTarget; private object crestConversation;
        private const byte MsgLeaveSession = 11, NativeLeaveSendCount = 3;
        private class Peer { internal int assignedSlot; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private struct Vector3 { internal static Vector3 zero; }
        private static byte[] BuildPacket(byte type, byte slot, Vector3 pos) { return new byte[1]; }
        private void SendTo(byte[] data, PeerHandle peer) { sends++; }
        // External subsystems of the real ResetLocalSessionState; the role reset and ClearManualPeer execute unchanged.
        private void RetireSessionRecovery() { } private void ClearHostChestCarries() { } private void CloseCrestConversation(object state) { }
        private void TickNpcResponses(bool reset) { } private void TickNpcConversationLocks(bool reset) { }
        private void ResetNpcContributions() { } private void ResetNpcGunActions() { } private void ResetNpcShopRecovery() { }
        private void ResetNpcWinchesterGames() { } private void ResetCombatSession() { } private void ClearEnemies() { }
        private void ResetFloorDescriptors() { } private void ClearPeerState() { } private void ResetHeartStorageSession() { }
        private void ResetIncomeState() { }
        private void RefreshHuntProgressRun() { } private void RefreshEnemyKillProgressRun() { } private void RefreshBossFlagProgressRun() { }
        private int lobbyStage, probes; private string joinTarget;
        private const int RecoveryFormat = 10;
        private string ActiveSteamTransportCapability { get { return SteamTransportCapabilities.For(backend); } }
        private enum TransportKind { Udp, Steam, Hybrid }
        private TransportKind activeTransportKind; private object udpTransport, activeTransport, hybridHostTransport;
        private string steamLastEnterDetail;
        private static int checks, failures;
        private string OwnSteamId() { return own.ToString(); }
        private bool IsActualSteamMember(string id) { return IsActualSteamMember(steamLobbyId,id); }
        private static bool IsActualSteamMember(CSteamID room,string id) { return Array.Exists(SteamMatchmaking.Roster, x => x.ToString() == id); }
        private bool SteamRuntimeReady() { probes++; return SteamFriends.Online; }
        private bool SteamIsHostSide() { return !IsClient; }
        private static uint LocalContentFingerprint() { return 0x1234; }
        private static string MenuText(string en, string zh) { return en; }
        private static void LogBoth(string text) { }
        private void SetSteamEvent(string text) { }
        private void SetSteamNotice(string text, float seconds) { }
        private void NoteSteamCallback(string name, bool stale) { }
        private static string SteamDiagnosticsLine() { return ""; }
        private void CancelSteamMembershipRecovery() { }
        private void CloseSteamTransportSessions() { closeCalls++; }
        private bool BeginSteamHostSession() { return false; }
        private void ShowTeamRoom() { }
        private bool BeginSteamJoinLobby(string id) { joinTarget = id; return true; } // hand-off into the normal join path
        private static void Check(string name, bool ok) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
        private static string Key(string key) { string value; return SteamFriends.Keys.TryGetValue(key, out value) ? value : null; }
        private string Metadata(bool joinable, string hash = "00001234")
        {
            return new SteamLobbyMetadata { HostSteamId = Host.ToString(), Protocol = WireProtocol.CompatibilityRevision,
                TransportCapability = ActiveSteamTransportCapability, Recovery = RecoveryFormat, ContentHash = hash,
                SessionLabel = "fixture", Joinable = joinable }.Serialize();
        }
        private EtgMultiplayerPlugin(ulong local, SteamBackendKind kind = SteamBackendKind.LegacyP2P)
        {
            backend = kind; steamBridgeInstalled = true;
            own = local; SteamFriends.Keys.Clear(); SteamFriends.Writes = SteamFriends.Clears = SteamFriends.FailedClears = 0;
            SteamFriends.Online = SteamFriends.Friend = true; Callback<GameRichPresenceJoinRequested_t>.Handler = null;
            SteamMatchmaking.Roster = new[] {Host, Guest}; SteamMatchmaking.Owner = Host;
            SteamMatchmaking.Phase = "lobby"; SteamMatchmaking.Visibility = "friends"; SteamMatchmaking.Limit = 4;
            SteamMatchmaking.Reserved = ""; SteamMatchmaking.Metadata = Metadata(true);
            Time.unscaledTime = 1; steamLobby = new SteamLobbySession(true); InstallSteamBridge();
        }
        private void Enter()
        {
            activeTransportKind = TransportKind.Steam; udpTransport = new object(); activeTransport = new object();
            HasManualPeer = own != Host;
            if (HasManualPeer) manualPeer = new PeerHandle { id = 7 };
            steamLobbyId = new CSteamID(Room);
            if (!IsClient) steamLobby.HandleLobbyCreated(steamLobby.BeginCreateLobby(OwnSteamId()),true,Room.ToString());
            else steamLobby.HandleLobbyEnter(steamLobby.BeginJoinLobby(Room.ToString()),true,Room.ToString(),SteamMatchmaking.Metadata,
                SteamMatchmaking.Roster.Length,WireProtocol.CompatibilityRevision,RecoveryFormat,"00001234",ActiveSteamTransportCapability);
            RefreshSteamRoster();
        }
        private static void PublishSdkRoster(params ulong[] members)
        {
            SteamMatchmaking.Roster = members;
            Time.unscaledTime += 1.01f;
        }
        private void RosterCases()
        {
            TickSteamRoster(); Check("idle-never-publishes", SteamFriends.Writes == 0 && SteamFriends.Clears == 0);
            Enter(); Check(IsClient ? "member-group" : "owner-group", Key("steam_player_group") == Room.ToString() && Key("steam_player_group_size") == "2");
            Check(IsClient ? "member-connect" : "owner-connect", Key("connect") == "+connect_lobby " + Room);
            int writes = SteamFriends.Writes; for (int i=0; i<180; i++) { Time.unscaledTime += 1f/60f; TickSteamRoster(); }
            Check("stable-180-frames-no-rewrite", writes == SteamFriends.Writes);
            PublishSdkRoster(Host, Guest, Third, Fourth); RefreshSteamRoster();
            Check("physical-full-retains-group-without-connect", Key("steam_player_group_size") == "4" && Key("connect") == null);
            PublishSdkRoster(Host, Guest, Third); SteamMatchmaking.Reserved = Guest + "," + Fourth; RefreshSteamRoster();
            Check("three-online-one-offline-seat-full", Key("steam_player_group_size") == "3" && Key("connect") == null);
            SteamMatchmaking.Reserved = Guest.ToString(); RefreshSteamRoster();
            Check("present-bound-member-counted-once", Key("connect") == "+connect_lobby " + Room);
            foreach (string phase in new[]{"in_run","returning","starting","publishing","closing"}) {
                SteamMatchmaking.Phase = phase; RefreshSteamRoster(); Check("phase-" + phase, Key("connect") == null && Key("steam_player_group_size") == "3");
            }
            SteamMatchmaking.Phase = "lobby"; SteamMatchmaking.Metadata = Metadata(false); RefreshSteamRoster();
            Check("metadata-closed", Key("connect") == null); SteamMatchmaking.Metadata = Metadata(true);
            SteamMatchmaking.Limit = 3; RefreshSteamRoster(); Check("wrong-sdk-capacity", Key("connect") == null); SteamMatchmaking.Limit = 4;
            sessionStarted = true; RefreshSteamRoster(); Check("local-run", Key("connect") == null); sessionStarted = false;
            lobbyStage = 1; RefreshSteamRoster(); Check("local-countdown", Key("connect") == null); lobbyStage = 0;
            lobbyReturning = true; RefreshSteamRoster(); Check("local-return", Key("connect") == null); lobbyReturning = false;
            steamRoomPublicationPending = true; RefreshSteamRoster(); Check("publication-failure", Key("connect") == null); steamRoomPublicationPending = false;
            SteamMatchmaking.Owner = Third; RefreshSteamRoster(); Check("owner-transfer", Key("connect") == null); SteamMatchmaking.Owner = Host;
            SteamMatchmaking.Phase = "in_run"; SteamMatchmaking.Reserved = Guest.ToString(); SteamMatchmaking.Metadata = Metadata(false); RefreshSteamRoster();
            bool rec; if (IsClient) {
                Check("retained-original-authorized-no-generic-connect", Key("connect") == null && ValidateSteamRoomAuthority(steamLobbyId,SteamMatchmaking.Metadata,out rec) && rec);
                SteamMatchmaking.Reserved = Third.ToString(); Check("other-identity-rejected", !ValidateSteamRoomAuthority(steamLobbyId,SteamMatchmaking.Metadata,out rec));
                SteamMatchmaking.Phase = "lobby"; SteamFriends.Friend = false; Check("nonfriend-not-authorized", !ValidateSteamRoomAuthority(steamLobbyId,Metadata(true),out rec));
                SteamFriends.Friend = true; Check("incompatible-not-authorized", !ValidateSteamRoomAuthority(steamLobbyId,Metadata(true,"DEADBEEF"),out rec));
            }
            PublishSdkRoster(Fourth); RefreshSteamRoster();
            Check("missing-self-clears-room", SteamFriends.Keys.Count == 0 && SteamFriends.Clears == 1);
            LeaveSteamLobby("test"); Check("leave-after-membership-loss-idempotent", SteamFriends.Clears == 1);
        }
        private static void Hot(string text) { var handler = Callback<GameRichPresenceJoinRequested_t>.Handler; if (handler != null) handler(new GameRichPresenceJoinRequested_t { m_rgchConnect = text }); }
        private void Invites()
        {
            string command = "+connect_lobby " + Room;
            foreach (string bad in new[]{null, "", "127.0.0.1:7777", "+connect_lobby 127.0.0.1", command + " -option", "-switch " + command,
                command + "\n", command + "\0", "+connect_lobby 99999999999999999999", "+connect_lobby 00000000000000001"}) Hot(bad);
            Check("bad-rich-payloads-not-queued", steamLobby.PendingInviteCount == 0);
            hosting = true; Hot(command); hosting = false; Check("busy-cannot-be-replaced", steamLobby.PendingInviteCount == 0);
            Hot(command); GameManager.Instance.IsLoadingLevel = true; ConsumePendingSteamInvite();
            Check("hot-waits-on-existing-queue", steamLobby.PendingInviteCount == 1 && pendingSteamMenuAction == "");
            GameManager.Instance.IsLoadingLevel = false; ConsumePendingSteamInvite(); ConsumeSteamMenuAction(); Check("hot-uses-normal-join", joinTarget == Room.ToString());
            joinTarget = null; steamColdStartLobby = SteamCommandLine.FindConnectLobby(new[]{"EtG.exe","-windowed","+connect_lobby",Room.ToString(),"-etgm-steam-backend","p2p"});
            SteamQueueColdStartInvite(); ConsumePendingSteamInvite(); ConsumeSteamMenuAction(); Check("cold-with-launch-options-uses-normal-join", joinTarget == Room.ToString());
        }
        private void OfflineLeave(bool published)
        {
            if (published) Enter(); else SteamFriends.Keys["fixture-other"] = "unchanged";
            SteamFriends.Online = false; LeaveSteamLobby("offline");
            Check(published ? "offline-leave-owned" : "offline-leave-unowned", steamLobbyId.m_SteamID == 0 && steamLobby.IpEntryAvailable && SteamFriends.FailedClears == (published ? 1 : 0));
            for (int i=0; i<180; i++) { Time.unscaledTime += 1f/60f; TickSteamRoster(); }
            Check("no-clear-calls-while-offline", SteamFriends.FailedClears == (published ? 1 : 0));
            SteamFriends.Online = true; Time.unscaledTime += 2f; TickSteamRoster(); Time.unscaledTime += 2f; TickSteamRoster();
            if (published) Check("recovered-idle-clears-once", SteamFriends.Keys.Count == 0 && SteamFriends.Clears == 1);
            else Check("unowned-idle-no-probe-or-clear", probes == 0 && SteamFriends.Clears == 0 && Key("fixture-other") == "unchanged");
        }
        private void TransitionCases()
        {
            Enter(); string invite = "+connect_lobby " + Room;
            int writes = SteamFriends.Writes, attempts = SteamFriends.Retracts;
            Check("open-before-local-publication-failure", Key("connect") == invite);
            // Only the host publication result changes: all remote SDK fields still describe an open room.
            steamRoomPublicationPending = true; RefreshSteamRoster();
            Check("local-failure-retracts-open-connect-only", Key("connect") == null && SteamFriends.Writes == writes+1 && SteamFriends.Retracts == attempts+1 && Key("steam_player_group_size") == "2");
            steamRoomPublicationPending = false; RefreshSteamRoster();
            Check("recovered-publication-reopens-connect", Key("connect") == invite && SteamFriends.Writes == writes+2);
            SteamFriends.RefuseNextRetract = true; SteamMatchmaking.Metadata = Metadata(false);
            Time.unscaledTime += 2; TickSteamRoster();
            Check("single-retract-refused-old-value-remains", !SteamFriends.RefuseNextRetract && SteamFriends.Retracts == attempts+2 && Key("connect") == invite && SteamFriends.Writes == writes+2);
            Time.unscaledTime += 2; TickSteamRoster();
            Check("next-roster-retries-only-failed-key", Key("connect") == null && SteamFriends.Retracts == attempts+3 && SteamFriends.Writes == writes+3 && Key("steam_player_group") == Room.ToString() && Key("steam_player_group_size") == "2");
            Time.unscaledTime += 2; TickSteamRoster();
            Check("settled-retract-not-repeated", SteamFriends.Retracts == attempts+3 && SteamFriends.Writes == writes+3);
        }
        private void ExistingMember(bool playing)
        {
            Enter(); TickSteamRoster();
            Check("friends-still-bound-" + backend, IsClient && manualPeer.IsValid && Key("connect") != null);
            sessionStarted = playing;
            SteamMatchmaking.Visibility = "public"; // old host changes the same room ID in place, no LobbyEnter/request
            Time.unscaledTime += 0.25f; TickSteamRoster();
            Check("visibility-not-yet-observed", HasManualPeer && closeCalls == 0);
            Time.unscaledTime += 1f; TickSteamRoster();
            bool closed = backend == SteamBackendKind.LegacyP2P;
            Check("observation-" + backend + "-presence-" + playing, closed ? SteamFriends.Keys.Count == 0
                : Key("steam_player_group") == Room.ToString());
            Check("observation-" + backend + "-room-" + playing, closed ? steamLobbyId.m_SteamID == 0 && steamLobby.Phase == SteamLobbyPhase.Idle && closeCalls == 1
                : steamLobbyId.m_SteamID == Room && closeCalls == 0);
            Check("observation-" + backend + "-gameplay-" + playing, closed ? !IsClient && !manualPeer.IsValid && !sessionStarted
                && activeTransport == udpTransport && activeTransportKind == TransportKind.Udp : IsClient && sessionStarted == playing && activeTransportKind == TransportKind.Steam);
            Check("no-leave-packet-over-public-legacy", sends == 0);
        }
        private void UdpStaysBound()
        {
            steamLobbyId = default(CSteamID); activeTransportKind = TransportKind.Udp;
            HasManualPeer = sessionStarted = true; manualPeer = new PeerHandle { id = 4 };
            SteamMatchmaking.Visibility = "public"; TickSteamRoster();
            Check("udp-session-unaffected", HasManualPeer && sessionStarted && manualPeer.IsValid && closeCalls == 0);
        }
        public static int RunPresenceTests()
        {
            checks = failures = 0;
            new EtgMultiplayerPlugin(Host).RosterCases(); new EtgMultiplayerPlugin(Guest).RosterCases(); new EtgMultiplayerPlugin(Guest).Invites();
            new EtgMultiplayerPlugin(Guest).OfflineLeave(true); new EtgMultiplayerPlugin(Guest).OfflineLeave(false);
            new EtgMultiplayerPlugin(Host).TransitionCases();
            foreach (bool playing in new[]{ false, true }) {
                new EtgMultiplayerPlugin(Guest).ExistingMember(playing);
                new EtgMultiplayerPlugin(Guest, SteamBackendKind.Sockets).ExistingMember(playing);
            }
            new EtgMultiplayerPlugin(Guest).UdpStaysBound();
            Console.WriteLine("PRESENCE checks=" + checks + " failures=" + failures); return failures;
        }
    }
}
