using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Steamworks;
using EtgMultiplayer.SteamSocketsTests;

// No game assemblies, files, sockets or Steam calls. SDK data is keyed by the queried
// room/identity; a friendship with the inviter is deliberately distinct from the host's.
namespace BepInEx.Configuration
{
    internal sealed class ConfigEntry<T> { internal T Value; }
    internal sealed class ConfigFile
    {
        internal readonly Dictionary<string, object> Entries = new Dictionary<string, object>();
        internal ConfigEntry<T> Bind<T>(string section, string key, T value, string description)
        {
            var entry = new ConfigEntry<T> { Value = value };
            Entries.Add(section + "/" + key, entry);
            return entry;
        }
        internal void Set(string key, int value) { ((ConfigEntry<int>)Entries["SteamSockets/" + key]).Value = value; }
    }
}
namespace Steamworks
{
    internal struct CSteamID { internal ulong m_SteamID; internal CSteamID(ulong id) { m_SteamID = id; } }
    internal enum EFriendRelationship { k_EFriendRelationshipNone, k_EFriendRelationshipRequestRecipient, k_EFriendRelationshipFriend }
    internal enum ELobbyType { k_ELobbyTypeFriendsOnly, k_ELobbyTypePublic }
    internal enum EResult { k_EResultOK = 1 }
    internal struct LobbyCreated_t { internal ulong m_ulSteamIDLobby; internal EResult m_eResult; }
    internal struct SteamAPICall_t
    {
        internal static readonly SteamAPICall_t Invalid;
        internal ulong Id;
        public static bool operator ==(SteamAPICall_t left, SteamAPICall_t right) { return left.Id == right.Id; }
        public static bool operator !=(SteamAPICall_t left, SteamAPICall_t right) { return !(left == right); }
        public override bool Equals(object value) { return value is SteamAPICall_t && this == (SteamAPICall_t)value; }
        public override int GetHashCode() { return Id.GetHashCode(); }
    }
    internal sealed class CallResult<T>
    {
        internal static Action<T, bool> Pending;
        private Action<T, bool> callback;
        internal static CallResult<T> Create(Action<T, bool> action) { return new CallResult<T> { callback = action }; }
        internal void Set(SteamAPICall_t call) { Pending = callback; }
        internal void Cancel() { if (Pending == callback) Pending = null; }
    }
    internal static class SteamUser
    {
        internal static ulong Local;
        internal static CSteamID GetSteamID() { return new CSteamID(Local); }
    }
    internal static class SteamFriends
    {
        internal static string GetFriendPersonaName(CSteamID id) { return "Host"; }
        internal static readonly Dictionary<ulong, EFriendRelationship> Relations = new Dictionary<ulong, EFriendRelationship>();
        internal static EFriendRelationship GetFriendRelationship(CSteamID id)
        { EFriendRelationship r; return Relations.TryGetValue(id.m_SteamID, out r) ? r : EFriendRelationship.k_EFriendRelationshipNone; }
    }
    internal static class SteamMatchmaking
    {
        internal const ulong Room = 109775240000000001UL;
        internal static ulong Owner, ActiveRoom;
        internal static SteamAPICall_t CreateLobby(ELobbyType type, int capacity)
        {
            ActiveRoom++; Type = type; Data.Clear(); Members.Clear(); Members.Add(Owner = SteamUser.Local);
            return new SteamAPICall_t { Id = ActiveRoom };
        }
        internal static readonly List<ulong> Members = new List<ulong>();
        internal static readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        internal static int JoinableWrites, TypeWrites, PublicLabelWrites;
        internal static bool Joinable;
        internal static ELobbyType Type;
        internal static string GetLobbyData(CSteamID lobby, string key)
        { string value; return lobby.m_SteamID == ActiveRoom && Data.TryGetValue(key, out value) ? value : ""; }
        internal static CSteamID GetLobbyOwner(CSteamID lobby) { return new CSteamID(lobby.m_SteamID == ActiveRoom ? Owner : 0UL); }
        internal static int GetNumLobbyMembers(CSteamID lobby) { return lobby.m_SteamID == ActiveRoom ? Members.Count : 0; }
        internal static int GetLobbyMemberLimit(CSteamID lobby) { return lobby.m_SteamID == ActiveRoom ? 4 : 0; }
        internal static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int i) { return new CSteamID(Members[i]); }
        internal static bool SetLobbyData(CSteamID lobby, string key, string value)
        { if (key == "etgm_visibility" && value == "public") PublicLabelWrites++; Data[key] = value; return true; }
        internal static bool SetLobbyJoinable(CSteamID lobby, bool value) { JoinableWrites++; Joinable = value; return true; }
        internal static bool SetLobbyType(CSteamID lobby, ELobbyType type) { TypeWrites++; Type = type; return true; }
    }
}
namespace EtgMultiplayer
{
    internal static class Time { internal const double realtimeSinceStartup = 5; internal static float unscaledTime = 5; internal static int frameCount; }
    internal static class Foyer { internal const bool DoMainMenu = true; }
    internal static class DrawSmoothing { internal static void Tick() { } }
    // Stand-ins unrelated to network policy: UI labels, text sanitization, local content, Unity ticks.
    public enum SteamRoomVisibility { Unselected, Public, Friends }
    internal static class SteamRoomText { internal static string Clean(string text, int size) { return text; } }
    public partial class EtgMultiplayerPlugin : IDisposable
    {
        internal sealed class SteamP2PTransport
        {
            internal bool Listen() { throw new Exception("unexpected legacy listen"); }
            public void Dispose() { throw new Exception("unexpected legacy dispose"); }
        }
        private const ulong Host = 76561198000000001UL, Guest = Host + 1, Inviter = Host + 2;
        private const EFriendRelationship Friend = EFriendRelationship.k_EFriendRelationshipFriend;
        private static string GuestId { get { return SteamIdText(Guest); } }
        private readonly ConfigFile config = new ConfigFile();
        private readonly FakeBridge bridge = new FakeBridge();
        private readonly List<EgmNetListenRequest> listens = new List<EgmNetListenRequest>();
        private readonly List<EgmNetConnectRequest> connects = new List<EgmNetConnectRequest>();
        private readonly List<EgmNetAcceptRequest> accepts = new List<EgmNetAcceptRequest>();
        private readonly List<string> sends = new List<string>();
        private LinkState link;
        private string linkError;
        private string steamLastEnterDetail;
        private readonly bool profileEnabled;
        private readonly System.Diagnostics.Stopwatch profileClock = new System.Diagnostics.Stopwatch();
        private bool sessionStarted, lobbyReturning, teamEntryCommitted, hosting, HasManualPeer;
        private bool allowMidRunJoin;
        private bool useGUILayout, panelOpen;
        private static bool MidRunJoinAllowedInCurrentScene() { return false; }
        private int occupiedSeats;
        private int OccupiedRunSeats() { return occupiedSeats != 0 ? occupiedSeats : SteamMatchmaking.GetNumLobbyMembers(steamLobbyId); }
        private readonly Guid participantId = Guid.NewGuid();
        private static string SteamAvailabilityDetail() { return "offline"; }
        private static void InstallSteamBridge() { }
        private readonly UnusedDirectoryLocations directoryLocations = new UnusedDirectoryLocations();
        private readonly DirectoryTiming steamDirectoryTailState = new DirectoryTiming();
        private sealed class DirectoryTiming { internal float directoryMarkerAt; }
        private sealed class UnusedDirectoryLocations
        {
            internal void Publish(CSteamID room, bool isPublic, string root) { }
            internal int Estimate(CSteamID room, string visibility) { return -1; }
        }
        private static string SteamSocketsBridgeRoot() { return "test"; }
        private static void NoteSteamCallback(string name, bool stale) { }
        private static void ReleaseStaleSteamLobby(ulong id) { throw new Exception("unexpected stale lobby"); }
        private void LeaveSteamLobby(string reason) { steamLobby.Leave(reason); }
        private static bool SteamProbeRequested() { return false; }
        private bool BeginSteamHostSession() { string error; return BeginSteamHostListener(out error); }
        private static void RefreshSteamRoster() { }
        private int lobbyStage;
        private PeerHandle birthPeer;
        private static void LogBoth(string text) { }
        private static string MenuText(string en, string zh) { return en; }
        private static void SetSteamEvent(string text) { }
        private static void SetSteamNotice(string text, float seconds) { }
        private static uint LocalContentFingerprint() { return 0x12345678; }
        private bool UseSteamTransport() { return steamSocketsTransport != null; }
        private void TickBlackHoleAuthority() { } private void TickNpcGunslingTasks(bool late) { }
        private void TickNpcWinchesterGames() { } private void TickDoctorPresentation() { }
        private void PrepareRemoteBabyDragun() { } private void TickPastScene() { }
        private void TickClientPilotPastPlay() { } private void AllocLateProbe() { }
        private void FlushStateCoalescer() { }
        private void ProfileLateUpdate(long started) { }
        private bool FlushBirthGroupBatch(bool fallback)
        {
            if (!birthPeer.IsValid) return false;
            var delivery = new TransportSendPolicy { Channel = ChannelId.Event, Delivery = DeliveryKind.Reliable };
            Require(!fallback && steamSocketsTransport.TrySend(birthPeer, delivery, new byte[] { 42 }, 0, 1) == SendResult.Sent, "birth producer send");
            sends.Add("birth"); birthPeer = default(PeerHandle); return true;
        }
        private static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
        private static string Metadata(string backend, bool joinable = true, int protocol = WireProtocol.CompatibilityRevision)
        {
            return new SteamLobbyMetadata { Protocol = protocol, Recovery = RecoveryFormat, ContentHash = "12345678",
                TransportCapability = backend, HostSteamId = SteamIdText(Host), SessionLabel = "room-policy", Joinable = joinable }.Serialize();
        }

        private EtgMultiplayerPlugin(bool host = false)
        {
            requestedSteamBackend = SteamBackendKind.Sockets;
            ResetFixtureSteamIdentity();
            SteamUser.Local = host ? Host : Guest; SteamMatchmaking.Owner = Host; SteamMatchmaking.ActiveRoom = SteamMatchmaking.Room;
            SteamFriends.Relations.Clear(); SteamFriends.Relations[Inviter] = Friend;
            SteamMatchmaking.Members.Clear(); SteamMatchmaking.Members.AddRange(new[] { Host, Guest });
            SteamMatchmaking.Data.Clear(); SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns2");
            SteamMatchmaking.Data["etgm_mod"] = "etg-multiplayer"; SteamMatchmaking.Data["etgm_discovery"] = "1";
            SteamMatchmaking.Data["etgm_phase"] = "lobby"; SteamMatchmaking.Data["etgm_visibility"] = "friends";
            SteamMatchmaking.Type = ELobbyType.k_ELobbyTypeFriendsOnly; SteamMatchmaking.TypeWrites = SteamMatchmaking.JoinableWrites = SteamMatchmaking.PublicLabelWrites = 0;
            steamLobbyId = new CSteamID(SteamMatchmaking.Room); steamRoomVisibility = SteamRoomVisibility.Friends;
            steamLobby = new SteamLobbySession(true);
            if (host) {
                int gen = steamLobby.BeginCreateLobby(SteamIdText(Host));
                Require(steamLobby.HandleLobbyCreated(gen, true, SteamIdText(SteamMatchmaking.Room)) && steamLobby.NoteHostSessionStarted(), "host lobby setup");
            }
            steamSocketsRoomPolicy = new SteamSocketsRoomPolicy(config);
            var listen = bridge.Exports.EgmNet_CreateListenSocketP2P;
            bridge.Exports.EgmNet_CreateListenSocketP2P = delegate(ref EgmNetListenRequest r, ref EgmNetListenResult s) { listens.Add(r); return listen(ref r, ref s); };
            var connect = bridge.Exports.EgmNet_ConnectP2P;
            bridge.Exports.EgmNet_ConnectP2P = delegate(ref EgmNetConnectRequest r, ref EgmNetConnectResult s) { connects.Add(r); return connect(ref r, ref s); };
            var accept = bridge.Exports.EgmNet_AcceptConnection;
            bridge.Exports.EgmNet_AcceptConnection = delegate(ref EgmNetAcceptRequest r, ref EgmNetAcceptResult s) { accepts.Add(r); return accept(ref r, ref s); };
            bridge.Exports.EgmNet_FlushMessagesOnConnection = delegate(ulong ctx, uint handle, ulong token, ref int sdk) { sends.Add("flush:" + handle); sdk = 1; return 0; };
            steamSocketsTransport = new SteamSocketsTransport(bridge.Exports, FakeBridge.Token, () => Time.realtimeSinceStartup);
        }
        public void Dispose() { steamSocketsTransport.Dispose(); }
        private void Listen() { string error; Require(BeginSteamHostListener(out error), "begin listener: " + error); }
        private void Attempt(bool ice, string label, bool recovering = false, int min = 0, int max = 0)
        {
            int before = connects.Count;
            Require(StartSteamClientConnect(Host, recovering), "start: " + steamError);
            var req = connects[before];
            Require(connects.Count == before + 1 && req.remoteSteamId == Host && req.allowIce == (ice ? 1 : 0)
                && req.minBytesPerSecond == min && req.maxBytesPerSecond == max, label);
            PeerHandle peer;
            Require(steamSocketsFlow.TryGetPeer(steamSocketsAttempt, out peer) && steamSocketsFlow.Fail(steamSocketsAttempt, "end test attempt"), "release attempt");
            steamSocketsTransport.Close(peer, DisconnectReason.LocalClose);
        }
        private SteamPeerEvent Incoming(ulong who, int expectedIce, string label)
        {
            int before = accepts.Count;
            var conn = bridge.OfferIncoming(bridge.LastListener(), who);
            steamSocketsTransport.PumpEvents();
            SteamPeerEvent ev;
            Require(steamSocketsTransport.TryDequeueEvent(out ev) && ev.Kind == SteamPeerEventKind.IncomingConnection && ev.RemoteSteamId == who, "SDK incoming event");
            AdmitSteamIncoming(ev);
            if (expectedIce < 0) Require(accepts.Count == before && conn.CloseCalls == 1 && !conn.Accepted, label);
            else Require(accepts.Count == before + 1 && conn.Accepted && accepts[before].connection == conn.Handle
                && accepts[before].expectedToken == (ulong)conn.UserData && accepts[before].allowIce == expectedIce, label);
            return ev;
        }

        private static void Rates()
        {
            // A missing row reads the actual defaults bound by the product constructor.
            foreach (int[] row in new int[][] { null, new[]{0,0}, new[]{0,456791}, new[]{123457,0}, new[]{123457,456791},
                new[]{123457,123457}, new[]{-1,0}, new[]{0,-1}, new[]{123458,123457} }) {
                using (var p = new EtgMultiplayerPlugin()) {
                    int lo = 0, hi = 0;
                    if (row != null) { p.config.Set("SendRateMin", lo = row[0]); p.config.Set("SendRateMax", hi = row[1]); }
                    bool valid = lo >= 0 && hi >= 0 && (hi == 0 || lo <= hi);
                    string error;
                    Require(p.BeginSteamHostListener(out error) == valid, "listener rate validation: " + lo + "/" + hi);
                    if (valid) {
                        Require(p.listens.Count == 1 && p.listens[0].minBytesPerSecond == lo && p.listens[0].maxBytesPerSecond == hi, "listener bytes/second at creation");
                        p.Attempt(false, "connect bytes/second at creation", false, lo, hi);
                    } else {
                        Require(!p.StartSteamClientConnect(Host, false) && error.Length > 0 && p.steamError.Length > 0
                            && p.listens.Count == 0 && p.connects.Count == 0, "invalid rates must not create a socket");
                    }
                }
            }
        }
        private static void Outbound()
        {
            using (var p = new EtgMultiplayerPlugin()) {
                SteamFriends.Relations[Host] = Friend; p.Attempt(true, "current friend and room owner");
                SteamMatchmaking.Owner = Inviter; p.Attempt(false, "owner changed before reconnect", true);
                SteamMatchmaking.Owner = Host; SteamFriends.Relations[Host] = EFriendRelationship.k_EFriendRelationshipRequestRecipient;
                p.Attempt(false, "pending relationship is not friendship on reconnect", true);
                SteamFriends.Relations[Host] = Friend;
                foreach (string visibility in new[]{ "public", "", "unknown" }) {
                    SteamMatchmaking.Data["etgm_visibility"] = visibility; p.Attempt(false, "not a friends room: '" + visibility + "'");
                }
                SteamMatchmaking.Data["etgm_visibility"] = "friends"; p.Attempt(true, "fresh friend room lookup");
            }
        }
        private static void RetainedDirectorySeat()
        {
            using (var client = new EtgMultiplayerPlugin()) {
                client.DirectoryFriends = true;
                SteamMatchmaking.Owner = 0;
                SteamMatchmaking.Members.Remove(Guest);
                SteamMatchmaking.Members.AddRange(new[] { Inviter, Host + 3 });
                SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns2", false);
                SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] = GuestId;
                SteamMatchmaking.Data["etgm_members"] = "4";
                foreach (string phase in new[] { "in_run", "returning" }) {
                    SteamMatchmaking.Data["etgm_phase"] = phase;
                    SteamRoomListing listing = client.ReadDirectoryRoom(SteamMatchmaking.Room);
                    Require(listing.Joinable && listing.Members == 4 && listing.Capacity == 4,
                        "reserved seat hidden from its owner: " + phase);
                }
                SteamMatchmaking.Data["etgm_phase"] = "in_run";
                int current = WireProtocol.CompatibilityRevision;
                foreach (int other in new[] { current - 1, current + 1 }) {
                    SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns2", false, other);
                    SteamRoomListing foreign = client.ReadDirectoryRoom(SteamMatchmaking.Room);
                    Require(foreign.Proto == other && !foreign.Compatible && !foreign.Joinable,
                        "reserved guest must not join a different protocol: " + other);
                }
                SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns2", false);
                SteamRoomListing same = client.ReadDirectoryRoom(SteamMatchmaking.Room);
                Require(same.Proto == current && same.Compatible && same.Joinable, "current room should reopen");
                SteamMatchmaking.Members.Add(Host + 4);
                Require(!client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "actual SDK lobby is full");
                SteamMatchmaking.Members.Remove(Host + 4);
                SteamMatchmaking.Members.Add(Guest);
                SteamMatchmaking.Owner = Host;
                bool recovering;
                Require(client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable
                    && client.ValidateSteamRoomAuthority(client.steamLobbyId, Metadata("sns2", false), out recovering)
                    && recovering, "existing full-room member cannot recover");
                SteamMatchmaking.Members.Remove(Guest);
                SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns1", false);
                Require(!client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "retention bypassed compatibility");
                SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns2", false);
                SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] = SteamIdText(Inviter);
                SteamMatchmaking.Data[SteamRejoinRules.MidRunJoinMetadataKey] = "1";
                Require(!client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "newcomer took a reserved seat");
                SteamMatchmaking.Data["etgm_members"] = "3";
                Require(client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "open mid-run seat blocked");
                SteamMatchmaking.Data["etgm_phase"] = "lobby";
                SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns2");
                SteamMatchmaking.Data["etgm_members"] = "4";
                Require(!client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "LAN seat ignored in lobby");
                SteamFriends.Relations[Host] = Friend;
                SteamMatchmaking.Members.Add(Guest);
                Require(!client.ValidateSteamRoomAuthority(client.steamLobbyId, Metadata("sns2"), out recovering),
                    "direct invite cannot take the last LAN seat");
                SteamMatchmaking.Members.Remove(Guest);
                SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] = GuestId;
                Require(client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "held lobby seat blocked");
                SteamMatchmaking.Members.Add(Guest);
                Require(client.ValidateSteamRoomAuthority(client.steamLobbyId, Metadata("sns2"), out recovering)
                    && !recovering, "lobby seat return is not a mid-run handoff");
                SteamFriends.Relations.Remove(Host);
                Require(!client.ValidateSteamRoomAuthority(client.steamLobbyId, Metadata("sns2"), out recovering),
                    "lobby reservation cannot bypass a change to friends only");
                SteamMatchmaking.Members.Remove(Guest);
                Require(!client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "nonfriend cannot use a friends-only lobby seat");
                SteamMatchmaking.Data["etgm_visibility"] = "public";
                Require(client.ReadDirectoryRoom(SteamMatchmaking.Room).Joinable, "public lobby seat for a nonfriend");
            }
            using (var host = new EtgMultiplayerPlugin(true)) {
                host.occupiedSeats = 3;
                host.PublishSteamRecoveryMembers();
                host.occupiedSeats = 4;
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.Data["etgm_members"] == "4" && !SteamMatchmaking.Joinable,
                    "publication used the mixed room seat count before assignment");
                Require(host.SetSteamRoomJoinable(true, "lobby") && !SteamMatchmaking.Joinable,
                    "full LAN seats cannot open the lobby");
                host.steamLobby.SetLobbyMembers(new[]{ SteamIdText(Host), GuestId });
                Require(host.steamParticipantBindings.TryBind(host.steamLobby, GuestId, Guid.NewGuid(), 1), "bind original Steam guest");
                Require(host.SetSteamRoomJoinable(true, "lobby") && !SteamMatchmaking.Joinable,
                    "present Steam member cannot open a LAN seat");
                int writes = SteamMatchmaking.JoinableWrites;
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.JoinableWrites == writes, "unchanged held seat republished the lobby");
                host.occupiedSeats = 3;
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.Joinable && SteamMatchmaking.Data["etgm_members"] == "3"
                    && SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] == GuestId,
                    "released LAN seat did not reopen the mixed lobby");
                host.occupiedSeats = 4;
                host.TickSteamRoomPublication();
                Require(!SteamMatchmaking.Joinable && SteamMatchmaking.Data["etgm_members"] == "4",
                    "replacement LAN seat left the mixed lobby open");
                SteamMatchmaking.Members.Remove(Guest);
                host.steamDirectoryVisibility.InvalidateMembership();
                Require(host.SetSteamRoomJoinable(true, "lobby") && SteamMatchmaking.Joinable
                    && SteamMatchmaking.Data["etgm_members"] == "4", "absent Steam guest must be able to reach held seat");
                SteamMatchmaking.Members.Add(Guest);
                host.steamDirectoryVisibility.InvalidateMembership();
                Require(host.SetSteamRoomJoinable(true, "lobby") && !SteamMatchmaking.Joinable
                    && SteamMatchmaking.Data["etgm_members"] == "4", "returning Steam guest must close the full mixed lobby");
                SteamMatchmaking.Members.Remove(Guest);
                host.steamDirectoryVisibility.InvalidateMembership();
                Require(host.SetSteamRoomJoinable(false, "starting") && !SteamMatchmaking.Joinable,
                    "held seat cannot reopen departure countdown");
                writes = SteamMatchmaking.JoinableWrites;
                host.lobbyStage = 1;
                host.occupiedSeats = 3;
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.JoinableWrites == writes, "LAN seat change interrupted departure");
                host.lobbyStage = 0;
                host.lobbyReturning = true;
                host.TickSteamRoomPublication();
                host.lobbyReturning = false;
                host.sessionStarted = true;
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.JoinableWrites == writes, "lobby seat refresh ran outside the lobby");
                host.sessionStarted = false;
                SteamMatchmaking.Data.Remove(SteamLobbyMetadata.Key);
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.JoinableWrites == writes + 1 && !SteamMatchmaking.Joinable,
                    "missing metadata must leave the lobby closed");
                SteamMatchmaking.Data[SteamLobbyMetadata.Key] = Metadata("sns2");
                Time.unscaledTime += 0.5f;
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.JoinableWrites == writes + 1, "seat mismatch bypassed publication backoff");
                Time.unscaledTime += 0.5f;
                host.TickSteamRoomPublication();
                Require(SteamMatchmaking.Joinable && SteamMatchmaking.Data["etgm_members"] == "3",
                    "seat update failed to retry at one second");
            }
        }
        private static void AuthorityAndInvite()
        {
            using (var p = new EtgMultiplayerPlugin()) {
                string id = SteamIdText(SteamMatchmaking.Room), target;
                Require(p.steamLobby.HandleJoinRequested(id, false) == SteamJoinDecision.QueuedPendingInvite
                    && p.steamLobby.TryConsumePendingInvite(true, out target) && target == id, "consume invite");
                bool recovering;
                Require(!p.ValidateSteamRoomAuthority(p.steamLobbyId, Metadata("sns2"), out recovering), "inviter friendship is not host friendship");
                SteamMatchmaking.Data["etgm_phase"] = "in_run"; SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] = GuestId;
                Require(p.ValidateSteamRoomAuthority(p.steamLobbyId, Metadata("sns2", false), out recovering) && recovering, "retained nonfriend can recover");
                p.Attempt(false, "retained nonfriend may not disclose address", recovering);
                SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] = SteamIdText(Inviter);
                Require(!p.ValidateSteamRoomAuthority(p.steamLobbyId, Metadata("sns2", false), out recovering), "invite without retained membership cannot recover");
                SteamMatchmaking.Data["etgm_phase"] = "lobby"; SteamFriends.Relations[Host] = Friend;
                Require(p.ValidateSteamRoomAuthority(p.steamLobbyId, Metadata("sns2"), out recovering) && !recovering, "sns2 friend authority");
                SteamMatchmaking.Owner = Inviter;
                Require(!p.ValidateSteamRoomAuthority(p.steamLobbyId, Metadata("sns2"), out recovering), "metadata host not SDK owner");
                SteamMatchmaking.Owner = Host;
                Require(!p.ValidateSteamRoomAuthority(p.steamLobbyId, Metadata("sns1"), out recovering), "sns1 cannot enter sns2 room contract");
                foreach (string capability in new[]{ "sns1", "sns2" }) {
                    var decision = p.steamLobby.HandleLobbyEnter(p.steamLobby.BeginJoinLobby(id), true, id, Metadata(capability), 2,
                        WireProtocol.CompatibilityRevision, RecoveryFormat, "12345678", ActiveSteamTransportCapability);
                    Require(capability == "sns2" ? decision.OpenTransport : !decision.OpenTransport && decision.ReleaseHalfBuilt && decision.Reason == "metadata-transport", "lobby enter " + capability);
                }
                Require(SteamTransportCapabilities.For(SteamBackendKind.LegacyP2P) == "p2p1", "legacy capability unchanged");
            }
        }
        private static void Inbound()
        {
            using (var p = new EtgMultiplayerPlugin(true)) {
                p.Listen(); p.Incoming(Guest, -1, "unadmitted stranger cannot connect");
                p.Incoming(Inviter, -1, "real friend outside room cannot connect");
                SteamFriends.Relations[Guest] = Friend; p.lobbyRemovedSteamIds.Add(GuestId);
                p.Incoming(Guest, 0, "removed friend is control-only");
            }
            using (var p = new EtgMultiplayerPlugin(true)) {
                p.Listen();
                p.steamLobby.SetLobbyMembers(new[]{ SteamIdText(Host), GuestId });
                Require(p.steamParticipantBindings.TryBind(p.steamLobby, GuestId, Guid.NewGuid(), 1), "retain guest");
                p.sessionStarted = true; p.Incoming(Guest, 0, "retained nonfriend accepted without ICE");
            }
            foreach (string visibility in new[]{ "public", "friends", "", "unexpected" }) {
                using (var p = new EtgMultiplayerPlugin(true)) {
                    SteamFriends.Relations[Guest] = Friend; SteamMatchmaking.Data["etgm_visibility"] = visibility;
                    p.Listen(); p.Incoming(Guest, visibility == "friends" ? 1 : 0, "incoming SDK visibility: '" + visibility + "'");
                }
            }
            using (var p = new EtgMultiplayerPlugin(true)) {
                SteamFriends.Relations[Guest] = Friend; p.steamRoomVisibility = SteamRoomVisibility.Public;
                p.Listen(); p.Incoming(Guest, 0, "confirmed public despite stale friends metadata");
            }
        }
        private static void Visibility()
        {
            using (var host = new EtgMultiplayerPlugin(true))
            using (var client = new EtgMultiplayerPlugin()) {
                // Independent adapters: no fabricated callback from the in-flight client to the host.
                SteamUser.Local = Host; host.Listen();
                SteamUser.Local = Guest; SteamFriends.Relations[Host] = Friend;
                bool recovering;
                Require(client.ValidateSteamRoomAuthority(client.steamLobbyId, Metadata("sns2"), out recovering)
                    && client.StartSteamClientConnect(Host, false) && client.connects.Count == 1 && client.connects[0].allowIce == 1,
                    "friend has already created an ICE-permitted request");
                SteamUser.Local = Host;
                var stats = host.steamSocketsTransport.GetStats();
                Require(stats.Connections == 0 && stats.IncomingPending == 0 && host.accepts.Count == 0, "host has no callback yet");
                bool changed = host.ChangeSteamVisibility(SteamRoomVisibility.Public);
                Console.WriteLine("OBS in-flight ICE=1 host connected/pending=0/0 typeWrites=" + SteamMatchmaking.TypeWrites
                    + " joinableWrites=" + SteamMatchmaking.JoinableWrites + " publicLabelWrites=" + SteamMatchmaking.PublicLabelWrites
                    + " published=" + SteamMatchmaking.Data["etgm_visibility"]);
                Require(!changed && SteamMatchmaking.TypeWrites == 0 && SteamMatchmaking.JoinableWrites == 0 && SteamMatchmaking.PublicLabelWrites == 0
                    && SteamMatchmaking.Data["etgm_visibility"] == "friends" && host.steamRoomVisibility == SteamRoomVisibility.Friends,
                    "in-flight client with no host peer must block public conversion");
            }
            using (var p = new EtgMultiplayerPlugin(true)) {
                SteamFriends.Relations[Guest] = Friend; p.Listen(); p.Incoming(Guest, 1, "friend accepted before Connected");
                Require(!p.ChangeSteamVisibility(SteamRoomVisibility.Public) && SteamMatchmaking.TypeWrites == 0, "accepted friend blocks conversion");
            }
            using (var p = new EtgMultiplayerPlugin(true)) {
                // Leave the old lobby state, then use the product creation entry and its real publication callback.
                p.steamLobby.Leave("create public instead");
                Require(!p.BeginSteamHostLobby("room", SteamRoomVisibility.Unselected)
                    && !p.BeginSteamHostLobby("", SteamRoomVisibility.Public)
                    && p.steamLobby.Phase == SteamLobbyPhase.Idle && SteamMatchmaking.ActiveRoom == SteamMatchmaking.Room,
                    "visibility and name must be selected before creation");
                Require(p.BeginSteamHostLobby("public test", SteamRoomVisibility.Public), "can request a new public lobby");
                Require(!p.BeginSteamHostLobby("second", SteamRoomVisibility.Friends)
                    && p.steamLobby.Phase == SteamLobbyPhase.CreatingLobby && SteamMatchmaking.Type == ELobbyType.k_ELobbyTypePublic,
                    "a pending creation cannot be replaced by another submit");
                CallResult<LobbyCreated_t>.Pending(new LobbyCreated_t { m_eResult = EResult.k_EResultOK, m_ulSteamIDLobby = SteamMatchmaking.ActiveRoom }, false);
                Require(p.steamLobbyId.m_SteamID != SteamMatchmaking.Room && p.steamLobbyId.m_SteamID == SteamMatchmaking.ActiveRoom
                    && SteamMatchmaking.Type == ELobbyType.k_ELobbyTypePublic && SteamMatchmaking.Data["etgm_visibility"] == "public"
                    && p.steamMetadataPublished == 1 && p.listens.Count == 1, "new public lobby created and published");
                SteamFriends.Relations[Guest] = Friend; SteamMatchmaking.Members.Add(Guest);
                Require(p.steamLobby.NoteHostSessionStarted(), "new public room can take peers");
                p.Incoming(Guest, 0, "new public room uses relay even for a friend");
                Require(p.ChangeSteamVisibility(SteamRoomVisibility.Friends) && SteamMatchmaking.Data["etgm_visibility"] == "friends", "public can still narrow to friends");
            }
            using (var p = new EtgMultiplayerPlugin(true)) {
                requestedSteamBackend = SteamBackendKind.LegacyP2P;
                Require(!p.ChangeSteamVisibility(SteamRoomVisibility.Public) && SteamMatchmaking.TypeWrites == 0
                    && SteamMatchmaking.JoinableWrites == 0 && SteamMatchmaking.Data["etgm_visibility"] == "friends", "legacy cannot switch to public");
                p.steamLobby.Leave("test new room");
                Require(!p.BeginSteamHostLobby("legacy", SteamRoomVisibility.Public) && SteamMatchmaking.ActiveRoom == SteamMatchmaking.Room,
                    "legacy cannot create public even with no current lobby");
                Require(p.BeginSteamHostLobby("legacy", SteamRoomVisibility.Friends) && SteamMatchmaking.Type == ELobbyType.k_ELobbyTypeFriendsOnly,
                    "legacy can create a friends room");
            }
        }
        private static void FrameEnd()
        {
            using (var p = new EtgMultiplayerPlugin(true)) {
                p.Listen(); SteamFriends.Relations[Guest] = Friend;
                var accepted = p.Incoming(Guest, 1, "frame setup");
                var conn = p.bridge.LastConnection(); p.bridge.MakeConnected(conn); p.steamSocketsTransport.PumpEvents();
                p.birthPeer = accepted.Peer; p.LateUpdate();
                Require(p.bridge.SentCount == 1 && string.Join(",", p.sends) == "birth,flush:" + conn.Handle,
                    "this frame must submit birth before flushing its connection");
                p.LateUpdate(); Require(p.sends.Count == 2, "empty frame must not repeat the flush");
            }
        }
        public static void RunRoomPolicyTests(string suite)
        {
            // For mutations run the same scenario and require its specific failed observation.
            if (suite == "TrustAnyOwner") { Outbound(); return; }
            if (suite == "TrustRemoved") { Inbound(); return; }
            if (suite == "FlushTooEarly") { FrameEnd(); return; }
            foreach (Action group in new Action[]{ Rates, Outbound, AuthorityAndInvite, RetainedDirectorySeat, Inbound, Visibility, FrameEnd }) {
                group(); Console.WriteLine("PASS " + group.Method.Name);
            }
        }
    }
}
