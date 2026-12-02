using System;
using System.Collections.Generic;
using System.Linq;
using Steamworks;

namespace Steamworks
{
    internal struct CSteamID { internal ulong m_SteamID; internal CSteamID(ulong id) { m_SteamID = id; } }
    internal enum ELobbyComparison { k_ELobbyComparisonEqual }
    internal enum ELobbyDistanceFilter { k_ELobbyDistanceFilterClose, k_ELobbyDistanceFilterWorldwide }
    internal enum ELobbyType { k_ELobbyTypePublic, k_ELobbyTypeFriendsOnly }
    internal enum EFriendFlags { k_EFriendFlagImmediate }
    internal enum EFriendRelationship { None, k_EFriendRelationshipFriend }
    internal struct LobbyMatchList_t { internal uint m_nLobbiesMatching; }
    internal struct LobbyDataUpdate_t { internal ulong m_ulSteamIDLobby; internal byte m_bSuccess; }
    internal struct GameId { internal int AppID() { return 1; } }
    internal struct FriendGameInfo_t { internal CSteamID m_steamIDLobby; internal GameId m_gameID; }
    internal static class SteamUtils { internal static int GetAppID() { return 1; } }
    internal static class SteamFriends
    {
        internal static int GetFriendCount(EFriendFlags flag) { return 1; }
        internal static CSteamID GetFriendByIndex(int i, EFriendFlags flag) { return new CSteamID(8); }
        internal static bool GetFriendGamePlayed(CSteamID id, out FriendGameInfo_t game)
        { game = new FriendGameInfo_t { m_steamIDLobby = new CSteamID(1) }; return true; }
        internal static string GetFriendPersonaName(CSteamID id) { return "Host"; }
        internal static EFriendRelationship GetFriendRelationship(CSteamID id) { return EFriendRelationship.None; }
    }
    internal class CallResult<T>
    {
        private Action<T, bool> callback;
        internal static int Created, Cancelled;
        internal static bool Defer;
        private T pending;
        private bool active;
        internal static CallResult<T> Create(Action<T, bool> f = null) { Created++; return new CallResult<T> { callback = f }; }
        internal void Set(T data, Action<T, bool> f = null)
        {
            if (f != null) callback = f;
            pending = data;
            active = true;
            if (!Defer) Deliver();
        }
        internal void Deliver() { if (active) { active = false; callback(pending, false); } }
        internal void Cancel() { if (active) { active = false; Cancelled++; } }
    }
    internal class Callback<T>
    {
        internal static Action<T> CallbackAction;
        internal static Callback<T> Create(Action<T> f) { CallbackAction = f; return new Callback<T>(); }
        internal void Unregister() { CallbackAction = null; }
    }
    internal static class SteamMatchmaking
    {
        internal const ulong Host = 76561198000000001UL;
        internal const string Key = "etgm_ping_location";
        internal static Dictionary<ulong, Dictionary<string,string>> Rooms = new Dictionary<ulong, Dictionary<string,string>>();
        internal static Dictionary<string,string> Filters = new Dictionary<string,string>();
        internal static List<ulong> Found = new List<ulong>();
        internal static bool FailMarker, Reverse;
        internal static int JoinableWrites, MarkerWrites, DataRequests, MarkerReads;
        internal static ELobbyType Type;
        internal static string GetLobbyData(CSteamID lobby, string key)
        {
            if (key == Key) MarkerReads++;
            string value; return Rooms[lobby.m_SteamID].TryGetValue(key, out value) ? value : "";
        }
        internal static bool SetLobbyData(CSteamID lobby, string key, string value)
        {
            if (key == Key) { MarkerWrites++; if (FailMarker) return false; }
            Rooms[lobby.m_SteamID][key] = value; return true;
        }
        internal static readonly List<string> ExitEvents = new List<string>();
        internal static bool ReturnFalseOnDelete;
        internal static bool DeleteLobbyData(CSteamID lobby, string key)
        {
            ExitEvents.Add("delete:" + key);
            if (FailMarker) throw new InvalidOperationException("optional key unavailable");
            return !ReturnFalseOnDelete && Rooms[lobby.m_SteamID].Remove(key);
        }
        internal static void LeaveLobby(CSteamID lobby) { ExitEvents.Add("leave"); }
        internal static bool SetLobbyJoinable(CSteamID lobby, bool value) { ExitEvents.Add(value ? "open" : "close"); JoinableWrites++; return true; }
        internal static bool SetLobbyType(CSteamID lobby, ELobbyType type) { Type = type; return true; }
        internal static CSteamID GetLobbyOwner(CSteamID lobby) { return new CSteamID(Host); }
        internal static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int i) { return new CSteamID(Host); }
        internal static ulong RoomWithTwoMembers;
        internal static int GetNumLobbyMembers(CSteamID lobby) { return lobby.m_SteamID == RoomWithTwoMembers ? 2 : 1; }
        internal static int GetLobbyMemberLimit(CSteamID lobby) { return 4; }
        internal static CSteamID GetLobbyByIndex(int i) { return new CSteamID(Found[i]); }
        internal static bool RequestLobbyData(CSteamID lobby) { DataRequests++; return true; }
        internal static void AddRequestLobbyListStringFilter(string key, string value, ELobbyComparison op) { Filters[key] = value; }
        internal static void AddRequestLobbyListFilterSlotsAvailable(int n) { }
        internal static void AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter filter) { }
        internal static void AddRequestLobbyListResultCountFilter(int n) { }
        internal static LobbyMatchList_t RequestLobbyList()
        {
            Found = Rooms.Keys.Where(id => Filters.All(kv => GetLobbyData(new CSteamID(id), kv.Key) == kv.Value)).ToList();
            if (Reverse) Found.Reverse();
            return new LobbyMatchList_t { m_nLobbiesMatching = (uint)Found.Count };
        }
    }
}

namespace EtgMultiplayer
{
    // This fake deliberately has no networking, connection or per-host ping API.
    internal class FixtureLocationSdk
    {
        internal static int Samples, Estimates;
        internal static string Local, LastLocal;
        internal string LocalMarker(string root) { if (root != "trusted") throw new Exception("root"); Samples++; return Local; }
        internal int Estimate(string local, string remote, string root)
        {
            if (root != "trusted") throw new Exception("root");
            LastLocal = local; Estimates++;
            return remote == "near-loc" ? 0 : remote == "far-loc" ? 123 : remote == "warming-loc" ? -2 : -1;
        }
        internal void Dispose() { }
    }
    internal static class Time { internal static float unscaledTime; }
    internal static class Mathf
    {
        internal static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(v, max)); }
        internal static float Min(float a, float b) { return Math.Min(a,b); }
    }
    internal class Control { internal string Text = ""; internal bool IsVisible, IsEnabled; internal Color Color, NormalBackgroundColor; internal Vector2 Size, RelativePosition; internal float Height; }
    internal class dfButton : Control { } internal class dfLabel : Control { }
    internal class dfTextureSprite : Control { internal Texture2D Texture; } internal class NetworkAddressTextbox : Control { }
    internal class Texture2D { internal static Texture2D whiteTexture = new Texture2D(); }
    internal struct Vector2 { internal Vector2(float x, float y) { } }
    internal enum Color { white, Disabled, Surface, Raised, Ink, Muted, Mint, Coral, Faint }
    internal static class UiTheme { internal const Color Disabled = Color.Disabled, Surface = Color.Surface, SurfaceRaised = Color.Raised, Faint = Color.Faint; }
    internal class StringTableManager { internal enum GungeonSupportedLanguages { CHINESE, ENGLISH } }
    internal class GameManager { internal static GameManager Options = new GameManager(); internal StringTableManager.GungeonSupportedLanguages CurrentLanguage; }
    internal class SteamParticipantBindings { internal string RecoveryMembers = ""; internal int Count; }
    public partial class EtgMultiplayerPlugin
    {
        private static string SteamSocketsBridgeRoot() { return "trusted"; }
        private const int RecoveryFormat = 6;
        private const string ActiveSteamTransportCapability = SteamTransportCapabilities.Sockets;
        private static uint LocalContentFingerprint() { return 0xA8311B8B; }
        private static string OwnSteamId() { return "76561198000000002"; }
        private class Lobby { internal bool SteamEntryAvailable = true; internal void Leave(string reason) { SteamMatchmaking.ExitEvents.Add("retire"); } }
        private Lobby steamLobby = new Lobby();
        private void CancelSteamMembershipRecovery() { SteamMatchmaking.ExitEvents.Add("cancel-recovery"); }
        private static void RefreshSteamRoster() { }
        private void ClearSteamParticipantBindings() { SteamMatchmaking.ExitEvents.Add("clear-bindings"); }
        private void CloseSteamTransportSessions() { SteamMatchmaking.ExitEvents.Add("close-transports"); }
        private enum TransportKind { Udp, Hybrid }
        private TransportKind activeTransportKind;
        private bool hosting, HasManualPeer, allowMidRunJoin;
        private object udpTransport, activeTransport, hybridHostTransport;
        private int steamLeaves, steamOperation;
        private float steamOperationDeadline;
        private static void SetSteamEvent(string message) { }
        private static void LogBoth(string message) { }
        private static string SteamDiagnosticsLine() { return ""; }
        private CSteamID steamLobbyId = new CSteamID(1);
        private bool SteamHasLobby, host, sessionStarted, lobbyReturning, steamJoining, connectionFromBrowser;
        private string steamError, steamJoinLobbyTarget, steamLastEnterDetail; private int lobbyStage, joins;
        private float networkConnectStarted, networkConnectedAt;
        private enum NetworkMenuView { Connecting }
        private void SetNetworkMenuView(NetworkMenuView view) { }
        private bool BeginSteamJoinLobby(string id) { joins++; return true; }
        private static void InstallSteamBridge() { }
        private static bool UiLanguageIsChinese() { return GameManager.Options.CurrentLanguage == StringTableManager.GungeonSupportedLanguages.CHINESE; }
        private bool MidRunJoinAllowedInCurrentScene() { return false; }
        private int OccupiedRunSeats() { return SteamMatchmaking.GetNumLobbyMembers(steamLobbyId); }
        private string steamAvailabilityReason = "";
#if !GAME_BRIDGE_PIN
        private static string SteamAvailabilityDetail() { return "offline"; }
#endif
        private bool SteamIsHostSide() { return host; }
        private bool SteamVisibilityChangeAvailable() { return host; }
        private static SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
        private static string MenuText(string en, string zh) { return UiLanguageIsChinese() ? zh : en; }
        private static void SetSteamNotice(string text, float seconds) { }
        private const Color LobbyMuted = Color.Muted, LobbyInk = Color.Ink, LobbyMint = Color.Mint, LobbyCoral = Color.Coral;
        private Control networkMenu = new Control(), networkSteamPublicButton = new Control(), networkSteamFriendsButton = new Control(), networkSteamStatus = new Control(), networkSteamBrowseButton = new Control(), networkSteamCreateButton = new Control(), menuRoomIdButton = new Control();
        private dfButton[] networkSteamRoomRows = new dfButton[5];
        private static float PanelLayoutScale(Vector2 size) { return 1; }
        private static string FitLobbyLabel(Control c, string s) { return s; }
        private static Texture2D LobbySprite(string key, bool white) { return null; }
        private static void LobbyQuietButton(Control c) { }
        private static void LobbyButtonIcon(Control c, string key, bool a, bool b) { }
        private static void LayoutBrowser() { } // no pixel/geometry claim

        private EtgMultiplayerPlugin()
        {
            browserSearch = new NetworkAddressTextbox(); browserJoin = new dfButton(); browserPrevious = new dfButton(); browserNext = new dfButton();
            browserJoinable = new dfButton(); browserCompatible = new dfButton(); browserDistance = new dfButton(); browserDetails = new dfLabel();
            browserDetailTitle = new dfLabel(); browserPageLabel = new dfLabel(); browserEmptyLabel = new dfLabel(); browserStateIcon = new dfTextureSprite(); browserSelection = new dfTextureSprite();
            browserColumnTitles = new dfLabel[5]; browserIcons = new dfTextureSprite[5]; browserRowLines = new dfTextureSprite[5]; browserCells = new dfLabel[5,6];
            for (int i = 0; i < 5; i++) {
                networkSteamRoomRows[i] = new dfButton(); browserColumnTitles[i] = new dfLabel(); browserIcons[i] = new dfTextureSprite(); browserRowLines[i] = new dfTextureSprite();
                for (int c = 0; c < 6; c++) browserCells[i,c] = new dfLabel();
            }
        }
        private static Dictionary<string,string> Room(ulong id, string remote, int revision = WireProtocol.CompatibilityRevision, string backend = ActiveSteamTransportCapability)
        {
            var data = new Dictionary<string,string> {
                {"etgm_mod", DiscoveryMod}, {"etgm_discovery", "1"}, {"etgm_phase", "lobby"}, {"etgm_visibility", "public"}, {"etgm_proto", revision.ToString()}, {"etgm_name", "Room " + id}, {"etgm_mode", "standard"},
                {SteamLobbyMetadata.Key, new SteamLobbyMetadata { Protocol = revision, Recovery = RecoveryFormat, TransportCapability = backend, ContentHash = "A8311B8B", HostSteamId = SteamMatchmaking.Host.ToString(), SessionLabel = "fixture", Joinable = true }.Serialize()} };
            if (remote != null) data[SteamMatchmaking.Key] = remote;
            return SteamMatchmaking.Rooms[id] = data;
        }
        private void Browse() { SteamMatchmaking.Filters.Clear(); RequestSteamDirectory(true); UpdateBrowser(); }
        private string Ids() { return string.Join(",", browserFiltered.Select(r => r.Id)); }
        private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        private void HostPublication()
        {
            var data = Room(1, null); host = SteamHasLobby = true; steamRoomVisibility = SteamRoomVisibility.Public;
            string admission = data[SteamLobbyMetadata.Key]; FixtureLocationSdk.Local = "";
            TickSteamRoomPublication(); Check(!data.ContainsKey(SteamMatchmaking.Key), "no marker while cold");
            FixtureLocationSdk.Local = "sdk-host-loc"; Time.unscaledTime = 1; TickSteamRoomPublication();
            Check(FixtureLocationSdk.Samples == 1, "sample once on cold host tick, not again a frame later");
            SteamMatchmaking.FailMarker = true; Time.unscaledTime = 15; TickSteamRoomPublication();
            Check(SteamMatchmaking.MarkerWrites == 1 && !data.ContainsKey(SteamMatchmaking.Key), "optional write failed independently");
            SteamMatchmaking.FailMarker = false; Time.unscaledTime = 30; TickSteamRoomPublication();
            Check(data[SteamMatchmaking.Key] == "sdk-host-loc" && data[SteamLobbyMetadata.Key] == admission && SteamMatchmaking.JoinableWrites == 0, "periodic public marker only; no admission write");
            SteamMatchmaking.FailMarker = true; Check(ChangeSteamVisibility(SteamRoomVisibility.Friends), "optional deletion cannot block visibility change");
            Check(SteamMatchmaking.Type == ELobbyType.k_ELobbyTypeFriendsOnly && data["etgm_visibility"] == "friends", "room narrowed despite delete exception");
            int samples = FixtureLocationSdk.Samples; SteamMatchmaking.FailMarker = false; Time.unscaledTime = 45; TickSteamRoomPublication();
            Check(!data.ContainsKey(SteamMatchmaking.Key) && samples == FixtureLocationSdk.Samples, "private retry removes marker without sampling local SDK");
            host = false; steamRoomVisibility = SteamRoomVisibility.Public; Time.unscaledTime = 60; TickSteamRoomPublication();
            Check(samples == FixtureLocationSdk.Samples && !data.ContainsKey(SteamMatchmaking.Key), "non-owner never publishes");
        }
        private void OwnerExit()
        {
            foreach (string scenario in new[] { "owner", "delete-false", "delete-throws", "guest" })
            {
                var data = Room(1, "old-host"); SteamMatchmaking.ExitEvents.Clear();
                host = scenario != "guest"; steamLobbyId = new CSteamID(1);
                SteamMatchmaking.FailMarker = scenario == "delete-throws";
                SteamMatchmaking.ReturnFalseOnDelete = scenario == "delete-false";
                LeaveSteamLobby("local-exit");
                string expected = "cancel-recovery,clear-bindings," + (host ? "close,delete:" + SteamMatchmaking.Key + "," : "") + "leave,close-transports,retire";
                string actual = string.Join(",", SteamMatchmaking.ExitEvents);
                Check(actual == expected && steamLobbyId.m_SteamID == 0 && steamError == "", scenario + " leave order or result changed: " + actual);
                Check(data.ContainsKey(SteamMatchmaking.Key) == (scenario != "owner"), scenario + " unexpected marker after leave");
            }
        }
        private void DirectoryQuery()
        {
            Room(4, "far-loc"); Room(3, null); Room(2, "near-loc"); Room(1, "bad");
            Browse(); Check(Ids() == "2,4,1,3", "estimated order: zero, 123, two unknowns by ID; got " + Ids());
            Check(FixtureLocationSdk.Samples == 1 && FixtureLocationSdk.LastLocal == "local-loc", "one local sample for entire query");
            Check(SteamMatchmaking.DataRequests == 0 && joins == 0, "no per-room request or join to estimate");
            SteamMatchmaking.Reverse = true; FixtureLocationSdk.Local = "second-local-loc"; Browse();
            Check(Ids() == "2,4,1,3" && FixtureLocationSdk.Samples == 2 && FixtureLocationSdk.LastLocal == "second-local-loc", "stable ties on reordered results; fresh sample");
            var r = Room(5, "near-loc"); r[SteamLobbyMetadata.Key] = r[SteamLobbyMetadata.Key].Replace(";j=1", ";j=0");
            Browse(); Check(Ids() == "2,5,4,1,3", "equal known ping preserves joinability priority");
            Room(6, "warming-loc"); Room(7, null); SteamMatchmaking.RoomWithTwoMembers = 7;
            Browse(); Check(Ids() == "2,5,4,7,1,3,6", "unknown -1/-2 sort by descending members then ID, not error code; got " + Ids());
        }
        private void Compatibility()
        {
            const int old = WireProtocol.CompatibilityRevision - 1;
            Room(1, null, old); Room(2, null, WireProtocol.CompatibilityRevision, SteamTransportCapabilities.LegacyP2P);
            var closed = Room(3, null); closed[SteamLobbyMetadata.Key] = closed[SteamLobbyMetadata.Key].Replace(";j=1", ";j=0"); Room(4, null);
            Browse(); Check(!SteamMatchmaking.Filters.ContainsKey("etgm_proto") && Ids() == "4,3,1,2", "default Steam and local filters must expose incompatible rooms");
            SelectBrowserRow(2); UpdateBrowser(); Check(!browserJoin.IsEnabled && networkSteamRoomRows[2].IsEnabled && networkSteamRoomRows[2].NormalBackgroundColor == UiTheme.Disabled && browserDetails.Text.Contains(old.ToString()) && browserDetails.Text.Contains("本机"), "gray and inspectable, revision reason, no join");
            JoinDirectoryRoom("1"); Callback<LobbyDataUpdate_t>.CallbackAction(new LobbyDataUpdate_t { m_ulSteamIDLobby = 1, m_bSuccess = 1 });
            bool recovering; Check(joins == 0 && !ValidateSteamRoomAuthority(new CSteamID(1), SteamMatchmaking.Rooms[1][SteamLobbyMetadata.Key], out recovering), "pre-join and post-entry rechecks preserved");
            GameManager.Options.CurrentLanguage = StringTableManager.GungeonSupportedLanguages.ENGLISH; SelectBrowserRow(3); UpdateBrowser();
            Check(!browserJoin.IsEnabled && browserDetails.Text.Contains("backend") && browserDetails.Text.Contains("Legacy P2P"), "backend mismatch explained in English");
            directoryOnlyCompatible = true; Browse(); Check(SteamMatchmaking.Filters.ContainsKey("etgm_proto") && Ids() == "4,3", "server revision opt-in plus local backend filter");
            directoryOnlyCompatible = false; directoryOnlyJoinable = true; Browse(); Check(!SteamMatchmaking.Filters.ContainsKey("etgm_proto") && Ids() == "4", "joinable-only excludes closed and incompatible rooms");
        }
        private void DisplayAndMissingBridge()
        {
            Room(1,"far-loc"); Room(2,null); Browse(); SelectBrowserRow(0); UpdateBrowser();
            Check(browserColumnTitles[2].Text.Contains("预测") && browserCells[0,3].Text == "123 ms" && browserCells[1,3].Text == "未知" && browserDetails.Text.Contains("预测"), "Chinese prediction, numeric value and unknown");
            GameManager.Options.CurrentLanguage = StringTableManager.GungeonSupportedLanguages.ENGLISH; FixtureLocationSdk.Local = ""; int estimates = FixtureLocationSdk.Estimates;
            Browse(); Check(browserColumnTitles[2].Text.Contains("Predicted") && browserCells[0,3].Text == "Unknown" && browserDetails.Text.Contains("Predicted ping: Unknown"), "English prediction and missing bridge");
            Check(browserJoin.IsEnabled && FixtureLocationSdk.Estimates == estimates && Ids() == "1,2", "missing local SDK suppresses estimates but not rooms or joining");
#if GAME_BRIDGE_PIN
            steamAvailabilityReason = SteamGameBridge.InstallFailure; steamLobby.SteamEntryAvailable = false;
            foreach (var language in new[]{ StringTableManager.GungeonSupportedLanguages.CHINESE, StringTableManager.GungeonSupportedLanguages.ENGLISH }) {
                GameManager.Options.CurrentLanguage = language; Browse();
                Check(browserEmptyLabel.IsVisible && !browserStateIcon.IsVisible && !browserJoin.IsEnabled && !networkSteamRoomRows[0].IsVisible,
                    "bridge repair visible even with stale rows");
                string message = browserEmptyLabel.Text;
                Check(message.Contains("BepInEx/plugins/etgm_native/") && message.Contains("etgm_steamnet_bridge.dll.build.txt")
                    && message.Contains("-etgm-steam-backend p2p") && message.Contains(language == StringTableManager.GungeonSupportedLanguages.ENGLISH
                        ? "friends-only rooms" : "仅好友房"), "language-specific install remedy reaches the browser label");
            }
#endif
        }
        private void FriendsTab()
        {
            var data = Room(1,"far-loc"); data["etgm_visibility"] = "friends"; directoryFriends = true; Browse();
            Callback<LobbyDataUpdate_t>.CallbackAction(new LobbyDataUpdate_t { m_ulSteamIDLobby = 1, m_bSuccess = 1 }); UpdateBrowser();
            Check(Ids() == "1" && FixtureLocationSdk.Samples == 1 && FixtureLocationSdk.Estimates == 0 && SteamMatchmaking.MarkerReads == 0 && browserCells[0,3].Text == "未知", "friends list must ignore leftover public marker");
        }
#if REUSED_DIRECTORY_QUERY
        private void QueryLifetime()
        {
            Room(1, null);
            int created = CallResult<LobbyMatchList_t>.Created, cancelled = CallResult<LobbyMatchList_t>.Cancelled;
            CallResult<LobbyMatchList_t>.Defer = true;
            try
            {
                RequestSteamDirectory(true);
                CallResult<LobbyMatchList_t> query = directoryQuery;
                RequestSteamDirectory(true);
                Check(directoryBusy && directoryQuery == query && CallResult<LobbyMatchList_t>.Created == created + 1,
                    "forced refresh reuses one registered result wrapper");
                Check(CallResult<LobbyMatchList_t>.Cancelled == cancelled + 1, "superseded request unregisters immediately");
                FailDirectory("fixture timeout");
                uint revision = directoryRevision;
                query.Deliver();
                Check(!directoryBusy && directoryRevision == revision && CallResult<LobbyMatchList_t>.Cancelled == cancelled + 2,
                    "timed-out callback is unregistered and cannot publish");
                RequestSteamDirectory(true);
                Check(directoryBusy && directoryQuery == query, "retry continues using the same wrapper");
                CancelSteamDirectory();
                query.Deliver();
                Check(!directoryBusy && directoryQuery == null && directoryRevision == revision &&
                    CallResult<LobbyMatchList_t>.Cancelled == cancelled + 3 && Callback<LobbyDataUpdate_t>.CallbackAction == null,
                    "shutdown retires the query and its metadata callback");
            }
            finally { CallResult<LobbyMatchList_t>.Defer = false; }
        }
#endif
        public static int RunPredictionTests()
        {
            int failed = 0;
            var tests = new List<Action> { new EtgMultiplayerPlugin().HostPublication, new EtgMultiplayerPlugin().DirectoryQuery,
                new EtgMultiplayerPlugin().Compatibility, new EtgMultiplayerPlugin().DisplayAndMissingBridge, new EtgMultiplayerPlugin().FriendsTab, new EtgMultiplayerPlugin().OwnerExit };
#if REUSED_DIRECTORY_QUERY
            tests.Add(new EtgMultiplayerPlugin().QueryLifetime);
#endif
            foreach (var test in tests) {
                SteamMatchmaking.Rooms.Clear(); SteamMatchmaking.Filters.Clear(); SteamMatchmaking.FailMarker = SteamMatchmaking.Reverse = false;
                SteamMatchmaking.MarkerReads = SteamMatchmaking.MarkerWrites = SteamMatchmaking.JoinableWrites = SteamMatchmaking.DataRequests = FixtureLocationSdk.Samples = FixtureLocationSdk.Estimates = 0;
                SteamMatchmaking.ReturnFalseOnDelete = false; SteamMatchmaking.ExitEvents.Clear();
                SteamMatchmaking.RoomWithTwoMembers = 0;
                FixtureLocationSdk.Local = "local-loc"; Time.unscaledTime = 0; GameManager.Options.CurrentLanguage = StringTableManager.GungeonSupportedLanguages.CHINESE;
                try { test(); Console.WriteLine("PASS " + test.Method.Name); }
                catch (Exception e) { failed++; Console.WriteLine("FAIL " + test.Method.Name + " : " + e); }
            }
            Console.WriteLine("DIRECTORY_PREDICTION cases=" + tests.Count + " failures=" + failed + " C#5; SDK/Unity controls only, no real network or pixel test.");
            return failed;
        }
    }
}
