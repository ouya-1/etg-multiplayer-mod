using System;
using System.Collections.Generic;
using EtgMultiplayer;
using Steamworks;

// Fake external boundaries only; the runner extracts and executes current product methods.
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

public class SteamManager
{
    private static SteamManager s_instance;
    private bool m_bInitialized;
    public static int LazyPropertyReads;
    public static bool Initialized
    {
        get { LazyPropertyReads++; throw new Exception("Must not invoke lazy Steam initialization."); }
    }
    public static void Set(bool exists, bool initialized)
    {
        s_instance = exists ? new SteamManager { m_bInitialized = initialized } : null;
    }
    public static bool FixtureInitialized
    {
        get { return s_instance != null && s_instance.m_bInitialized; }
    }
}

public static class StringTableManager { public enum GungeonSupportedLanguages { ENGLISH, CHINESE } }
public class GameManager
{
    public static GameManager Options = new GameManager();
    public StringTableManager.GungeonSupportedLanguages CurrentLanguage;
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
}

namespace Steamworks
{
    public struct LobbyCreated_t { }
    public struct LobbyEnter_t
    {
        public ulong m_ulSteamIDLobby;
        public uint m_EChatRoomEnterResponse;
        public bool m_bLocked;
    }
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
    }
    public enum EChatRoomEnterResponse { k_EChatRoomEnterResponseSuccess = 1 }
    public enum EFriendRelationship { k_EFriendRelationshipFriend = 3 }
    public static class SteamFriends
    {
        public static bool SetRichPresence(string key, string value) { throw new Exception("unexpected idle presence write"); }
        public static void ClearRichPresence() { throw new Exception("unexpected idle presence clear"); }
        public static EFriendRelationship GetFriendRelationship(CSteamID peer)
        {
            return EFriendRelationship.k_EFriendRelationshipFriend;
        }
    }
    public struct SteamAPICall_t
    {
        public uint Id;
        public static readonly SteamAPICall_t Invalid;
        public static bool operator ==(SteamAPICall_t left, SteamAPICall_t right) { return left.Id == right.Id; }
        public static bool operator !=(SteamAPICall_t left, SteamAPICall_t right) { return !(left == right); }
        public override bool Equals(object other) { return other is SteamAPICall_t && this == (SteamAPICall_t)other; }
        public override int GetHashCode() { return (int)Id; }
    }
    public static class SteamMatchmaking
    {
        public static string Metadata, Visibility = "friends";
        public static int Joins, Leaves;
        public static SteamAPICall_t JoinLobby(CSteamID lobby) { Joins++; return new SteamAPICall_t { Id = (uint)Joins }; }
        public static void LeaveLobby(CSteamID lobby) { Leaves++; }
        public static int GetLobbyMemberLimit(CSteamID lobby) { return 4; }
        public static int GetNumLobbyMembers(CSteamID lobby) { return 2; }
        public static CSteamID GetLobbyOwner(CSteamID lobby) { return new CSteamID(76561198000000002UL); }
        public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int index)
        {
            return new CSteamID(76561198000000001UL + (ulong)index);
        }
        public static string GetLobbyData(CSteamID lobby, string key)
        {
            switch (key)
            {
                case SteamLobbyMetadata.Key: return Metadata;
                case "etgm_visibility": return Visibility;
                case "etgm_mod": return "etg-multiplayer";
                case "etgm_discovery": return "1";
                case "etgm_phase": return "lobby";
                case SteamRejoinRules.MetadataKey: return "";
                default: return "room";
            }
        }
    }
    public struct GameRichPresenceJoinRequested_t { public string m_rgchConnect; }
    public struct GameLobbyJoinRequested_t { }
    public struct LobbyChatUpdate_t { }
    public struct P2PSessionRequest_t { }
    public struct P2PSessionConnectFail_t { }
    public struct AppId_t { public uint m_AppId; }
    public static class SteamAPI
    {
        public static bool Running;
        public static bool ThrowOnProbe;
        public static int Probes;
        public static bool IsSteamRunning()
        {
            Probes++;
            if (ThrowOnProbe) throw new DllNotFoundException("fixture");
            return Running;
        }
    }
    public static class Handles
    {
        public static int Live, Presence;
        public static bool FailChatRegistration;
    }
    public sealed class CallResult<T>
    {
        private Action<T, bool> callback;
#if STEAM_LOBBY_CALL_POOL
        private bool live;
        public static CallResult<T> Registered;

        public static CallResult<T> Create(Action<T, bool> callback) { return new CallResult<T> { callback = callback }; }
        public void Set(SteamAPICall_t call) { Cancel(); Registered = this; Handles.Live++; live = true; }
        public void Fire(T value) { if (live) { Cancel(); callback(value, false); } }
        public void Cancel()
        {
            if (!live) return;
            if (Registered == this) Registered = null;
            Handles.Live--;
            live = false;
        }
#else
        private bool live = true;
        public static CallResult<T> Create(Action<T, bool> callback)
        {
            Handles.Live++;
            return new CallResult<T> { callback = callback };
        }
        public void Set(SteamAPICall_t call) { }
        public void Fire(T value) { Cancel(); callback(value, false); }
        public void Cancel() { if (live) { Handles.Live--; live = false; } }
#endif
    }
    public sealed class Callback<T>
    {
        public static Callback<T> Create(Action<T> callback)
        {
            if (Handles.FailChatRegistration && typeof(T) == typeof(LobbyChatUpdate_t))
                throw new InvalidOperationException("injected registration failure");
            Handles.Live++;
            if (typeof(T) == typeof(GameRichPresenceJoinRequested_t)) Handles.Presence++;
            return new Callback<T>();
        }
        public void Unregister()
        {
            Handles.Live--;
            if (typeof(T) == typeof(GameRichPresenceJoinRequested_t)) Handles.Presence--;
        }
    }
    public static class SteamNetworking { public static bool AllowP2PPacketRelay(bool allowed) { return true; } }
    public static class SteamUtils
    {
        public static AppId_t GetAppID() { return new AppId_t { m_AppId = 311690 }; }
    }
}

public static class Foyer { public static bool DoMainMenu = true; }
public class MainMenuFoyerController { }
public class FakeControl
{
    private string text = "";
    public int TextWrites;
    public bool IsVisible;
    public string Text { get { return text; } set { text = value; TextWrites++; } }
}
public static class dfGUIManager
{
    public static bool ModalStackContainsControl(FakeControl control) { return false; }
    public static void PushModal(FakeControl control) { }
}

namespace EtgMultiplayer
{
    internal enum SteamSocketsNativeFailure { ModuleMissing }
    internal enum EgmNetResult { EGMT_OK }
    internal sealed class SteamSocketsNative : IDisposable
    {
        public static int Loads, Calls, Disposals, Result;
        public static bool Missing, Throw;
        internal static bool TryLoad(string path, string root, out SteamSocketsNative value,
            out SteamSocketsNativeFailure failure, out string error)
        {
            Loads++;
            if (path != "trusted/bridge" || root != "trusted") throw new ArgumentException("wrong root");
            value = Missing ? null : new SteamSocketsNative();
            error = Missing ? "missing" : null;
            failure = SteamSocketsNativeFailure.ModuleMissing;
            return !Missing;
        }
        public int WarmRelayAccess() { Calls++; if (Throw) throw new InvalidOperationException("fixture"); return Result; }
        internal static string DescribeResult(int result) { return result.ToString(); }
        public void Dispose() { Disposals++; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private SteamLobbySession steamLobby;
        private bool steamBridgeInstalled;
        private static ulong cachedOwnSteamId;
        private static string cachedOwnSteamIdText;
        private static bool UiLanguageIsChinese() { return false; }
        private string steamAvailabilityReason = "", steamError = "", steamLastEvent = "", steamContentHash = "";
        private float steamAvailabilityRetryAt;
#if !STEAM_LOBBY_CALL_POOL
        private CallResult<LobbyCreated_t> steamCreateResult;
        private CallResult<LobbyEnter_t> steamJoinResult;
#endif
        private Callback<GameLobbyJoinRequested_t> steamJoinRequested;
#if RICH_PRESENCE
        private readonly SteamRoomPresence steamRoomPresence = new SteamRoomPresence();
        private const int PresenceHandles = 1;
#else
        private const int PresenceHandles = 0;
#endif
        private static void ReceiveSteamLobbyInvite(string id) { }
        private static bool ReadyHandles(bool legacy)
        {
            int configured = legacy ? 6 : 4;
#if STEAM_LOBBY_CALL_POOL
            configured -= 2;
#endif
            return Handles.Live == configured + PresenceHandles && Handles.Presence == PresenceHandles;
        }
        private Callback<LobbyChatUpdate_t> steamChatUpdate;
        private Callback<P2PSessionRequest_t> steamSessionRequest;
        private Callback<P2PSessionConnectFail_t> steamSessionFail;
        private static EtgMultiplayerPlugin Instance;
        private static SteamBackendKind backend = SteamBackendKind.LegacyP2P;
#if !PRE_RELAY_WARMUP
        private readonly SteamRelayWarmup steamRelayWarmup = new SteamRelayWarmup();
#endif
        private bool steamStartupChecked;
        private float steamNextStatusAt;
        private int socketsInstalls;
        private static string SteamSocketsBridgeRoot() { return "trusted"; }
        private static string SteamSocketsBridgePath() { return "trusted/bridge"; }
        private bool SteamProbeRequested() { return false; }
        private void TickSteamDirectory() { }
        private void TickSteamRoomPublication() { }
        private void TickSteamMembershipRecovery() { }
        private void SteamQueueColdStartInvite() { }
        private void ConsumeSteamDecisions() { }
#if GAME_BRIDGE_PIN && !HISTORICAL_ENTRY_CONTROL
        private bool BeginSteamHostSession() { throw new Exception("unexpected host"); }
        private void ShowTeamRoom() { throw new Exception("unexpected host room"); }
#else
        private void ConsumeSteamMenuAction() { }
#endif
        private void TickSteamReconnect(float dt) { }
        private void TickSteamClientEntry() { }
        private void TickSteamRoster() { }
        private void TickSteamNotice() { }
        private void TickSteamProbe(float dt) { }
        private bool MenuOpenForSteam() { return false; }
        private bool steamSocketsFaulted;
        private SteamConnectFlow steamSocketsFlow;
        private ulong steamSocketsAttemptHost, steamSocketsBoundHost;
        private PeerHandle steamSocketsBoundPeer;
        private enum TransportKind { None = 0, Udp = 1, Steam = 2 }
        private static SteamBackendKind SelectedSteamBackendKind() { return backend; }
        private static string ActiveSteamTransportCapability
        {
            get { return SteamTransportCapabilities.For(SelectedSteamBackendKind()); }
        }
        private static string TransportName(TransportKind kind)
        {
            // 与产品 src/EtgMultiplayerMod.cs 的同名方法一致：迁移期两种后端同时在世。
            if (kind == TransportKind.Steam)
            {
                return SelectedSteamBackendKind() == SteamBackendKind.Sockets ? "steam-sockets" : "steam-p2p";
            }
            return kind == TransportKind.Udp ? "udp" : "none";
        }
        private void InstallSteamSocketsBackend() { socketsInstalls++; }
        private void UninstallSteamSocketsBackend() { }
#if !STEAM_LOBBY_CALL_POOL
        private readonly List<CallResult<LobbyCreated_t>> steamPendingCreates =
            new List<CallResult<LobbyCreated_t>>();
        private readonly List<CallResult<LobbyEnter_t>> steamPendingJoins =
            new List<CallResult<LobbyEnter_t>>();
#endif
        private IDisposable steamTransport;
        private object activeTransport;
        private TransportKind activeTransportKind;
        private bool panelOpen;
        private enum NetworkMenuView { Closed, Choose, Steam, SteamBrowser, Join, Connecting }
        private NetworkMenuView networkMenuView;
        private FakeControl networkMenu, networkSteamButton, networkSteamStatus, networkSteamHostButton;
        private bool observedAvailableAtChoose;
        private int failures, checks;
        private void ConfigureNetworkMenuEntry(MainMenuFoyerController menu) { }
        private void CancelSteamDirectory() { }
        private readonly FixtureDirectoryHandle directoryLocations = new FixtureDirectoryHandle();
        private sealed class FixtureDirectoryHandle { internal void Dispose() { } }
        private void CancelSteamMembershipRecovery() { }
        private void CreateNativeNetworkMenu(MainMenuFoyerController menu)
        {
            networkMenu = new FakeControl();
            networkSteamButton = new FakeControl();
            networkSteamStatus = new FakeControl();
            networkSteamHostButton = new FakeControl();
        }
        private void SetNativeMenuButtonsVisible(bool value) { }
        private void SetNetworkMenuView(NetworkMenuView view)
        {
            networkMenuView = view;
            observedAvailableAtChoose = steamLobby != null && steamLobby.SteamEntryAvailable;
            RefreshSteamEntryButton();
        }
        private string MenuText(string english, string chinese) { return english; }
        private string SteamRoomSummary() { return ""; }
        private void ReadSteamCommandLine() { }
        private uint fixtureContent = 123u;
        private uint LocalContentFingerprint() { return fixtureContent; }
        private string OwnSteamId() { return "76561198000000001"; }
        private void LogBoth(string value) { }
        private void SetSteamEvent(string value) { steamLastEvent = value; }
        private void OnSteamLobbyCreated(LobbyCreated_t value, bool io) { }
        private void OnSteamLobbyEnter(LobbyEnter_t value, bool io) { }
        private void OnSteamGameLobbyJoinRequested(GameLobbyJoinRequested_t value) { }
        private void OnSteamLobbyChatUpdate(LobbyChatUpdate_t value) { }
        private void OnSteamP2PSessionRequest(P2PSessionRequest_t value) { }
        private void OnSteamP2PSessionConnectFail(P2PSessionConnectFail_t value) { }
        private void Check(bool condition, string message)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + message);
        }
        private void RunRelayWarmup()
        {
            foreach (SteamBackendKind kind in new[] { SteamBackendKind.LegacyP2P, SteamBackendKind.Sockets })
            {
                backend = kind;
                Instance = new EtgMultiplayerPlugin();
                SteamSocketsNative.Loads = SteamSocketsNative.Calls = SteamSocketsNative.Disposals = 0;
                UnityEngine.Time.unscaledTime = 0;
                SteamManager.Set(false, false);
                Instance.TickSteamBridge(0f);
                if (kind == SteamBackendKind.Sockets) Instance.OpenNativeNetworkMenu(new MainMenuFoyerController());
                int before = SteamAPI.Probes;
                UnityEngine.Time.unscaledTime = 1;
                GameSteamAwake(false);
                for (int i = 0; i < 30; i++) Instance.TickSteamBridge(0f);
                Check(SteamAPI.Probes == before && Handles.Live == 0 && SteamSocketsNative.Loads == 0,
                    "relay-offline-no-frame-polls-" + kind);
                SteamManager.Set(true, true);
                GameSteamAwake(true);
                Check(SteamAPI.Probes == before && Handles.Live == 0, "relay-awake-only-signals-" + kind);
                Instance.TickSteamBridge(0f);
                bool legacy = kind == SteamBackendKind.LegacyP2P;
                Check(ReadyHandles(legacy) && Instance.socketsInstalls == (legacy ? 0 : 1),
                    "relay-ready-before-retry-deadline-" + kind);
                // Keep subsequent assertions independent on the unmodified baseline.
                UnityEngine.Time.unscaledTime = 6;
                Instance.TickSteamBridge(0f);
                GameSteamAwake(true);
                Instance.TickSteamBridge(0f);
                Check(SteamSocketsNative.Calls == (legacy ? 1 : 0) && SteamSocketsNative.Disposals == SteamSocketsNative.Calls,
                    "relay-one-optional-utils-request-" + kind);
                Instance.UninstallSteamBridge();
                Instance.InstallSteamBridge();
                Check(SteamSocketsNative.Loads == (legacy ? 1 : 0), "relay-no-extra-load-on-reinstall-" + kind);
                Instance.UninstallSteamBridge();
            }
            backend = SteamBackendKind.LegacyP2P;
            foreach (int outcome in new[] { -5, -6, 1, 2 }) // old export, missing Utils, missing DLL, loading exception
            {
                Instance = new EtgMultiplayerPlugin();
                SteamSocketsNative.Missing = outcome == 1;
                SteamSocketsNative.Throw = outcome == 2;
                SteamSocketsNative.Result = outcome;
                Instance.TickSteamBridge(0f); // game was ready before the mod; no Awake notification
                Check(Instance.steamLobby.SteamEntryAvailable && Instance.steamLobby.IpEntryAvailable && ReadyHandles(true)
                    && Instance.socketsInstalls == 0 && !Instance.steamSocketsFaulted && Instance.steamError == "",
                    "relay-optional-failure-keeps-legacy-and-ip-" + outcome);
                Instance.UninstallSteamBridge();
            }
            SteamSocketsNative.Missing = SteamSocketsNative.Throw = false;
            SteamSocketsNative.Result = 0;
            Handles.FailChatRegistration = true;
            Instance.InstallSteamBridge();
            float deadline = Instance.steamAvailabilityRetryAt;
            Handles.FailChatRegistration = false;
            GameSteamAwake(true);
            Instance.TickSteamBridge(0f);
            Check(Instance.steamAvailabilityRetryAt == deadline && Handles.Live == 0,
                "relay-awake-preserves-install-failure-backoff");
            Instance.UninstallSteamBridge();
            Instance.steamSocketsFaulted = true;
            GameSteamAwake(true);
            Instance.TickSteamBridge(0f);
            Check(Instance.steamAvailabilityRetryAt == deadline && !Instance.steamBridgeInstalled && Handles.Live == 0,
                "relay-awake-preserves-explicit-fault-latch");
            Instance = null;
        }
        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            SteamAPI.Running = true;
            SteamManager.Set(true, true);
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(p.observedAvailableAtChoose && p.networkSteamButton.Text == "STEAM LOBBY",
                "first browser render probes Steam before deciding availability");
            p.Check(!p.panelOpen && p.networkMenu.IsVisible, "existing menu visibility is preserved");
            p.Check(ReadyHandles(true), "all base callbacks and the applicable presence handler registered once");
            int writes = p.networkSteamButton.TextWrites;
            p.RefreshSteamMenuStatus();
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(ReadyHandles(true) && p.networkSteamButton.TextWrites == writes,
                "reopen and stable refresh do not duplicate callbacks or rewrite text");
            p.UninstallSteamBridge();

            SteamManager.Set(false, false);
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(!p.observedAvailableAtChoose && p.steamAvailabilityReason == "waiting-for-game-steam",
                "late game initialization is reported honestly");
            p.Check(p.networkSteamButton.Text == "STEAM UNAVAILABLE" && Handles.Live == 0,
                "not initialized does not register callbacks or claim availability");
            UnityEngine.Time.unscaledTime = 1;
            p.RetrySteamAvailability();
            int probes = SteamAPI.Probes;
            UnityEngine.Time.unscaledTime = 2;
            p.RetrySteamAvailability();
            p.Check(SteamAPI.Probes == probes, "unavailable probes are rate limited");
            SteamManager.Set(true, true);
            UnityEngine.Time.unscaledTime = 6;
            p.RetrySteamAvailability();
            p.RefreshSteamMenuStatus();
            p.Check(p.networkMenuView == NetworkMenuView.SteamBrowser && p.networkSteamButton.Text == "STEAM LOBBY",
                "browser updates after delayed runtime initialization without navigating away");
            p.Check(ReadyHandles(true) && p.steamAvailabilityReason.Length == 0,
                "retry registers one callback set and clears the pending reason");
            p.UninstallSteamBridge();

            SteamAPI.Running = false;
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(p.steamLobby.IpEntryAvailable && !p.steamLobby.SteamEntryAvailable,
                "Steam absent leaves IP available");
            p.Check(p.SteamStatusText().Contains("Start Steam"), "details distinguish Steam not running");
            p.UninstallSteamBridge();
            SteamAPI.Running = true;
            SteamManager.Set(true, false);
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(p.SteamStatusText().Contains("launch from Steam"), "game initialization failure has a specific remedy");
            p.UninstallSteamBridge();
            SteamAPI.ThrowOnProbe = true;
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(p.steamAvailabilityReason == "runtime-check:DllNotFoundException",
                "missing native binding does not crash and retains a diagnostic");
            p.UninstallSteamBridge();

            SteamAPI.ThrowOnProbe = false;
            SteamManager.Set(true, true);
            Handles.FailChatRegistration = true;
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(Handles.Live == 0 && !p.steamLobby.SteamEntryAvailable
                && p.steamAvailabilityReason == "bridge-install-failed",
                "partial installation cleans callbacks and stays unavailable");
            Handles.FailChatRegistration = false;
            UnityEngine.Time.unscaledTime = 11;
            p.RetrySteamAvailability();
            p.RefreshSteamMenuStatus();
            p.Check(ReadyHandles(true) && p.steamError == "" && p.networkSteamButton.Text == "STEAM LOBBY",
                "registration failure can recover without stale error or leaked handles");
            p.networkMenuView = NetworkMenuView.Steam;
            p.RefreshSteamMenuStatus();
            p.Check(p.networkSteamHostButton.Text == "CREATE STEAM LOBBY"
                && p.networkSteamStatus.Text == "Steam: Idle", "Steam page remains functional");
            p.networkMenuView = NetworkMenuView.Closed;
            p.UninstallSteamBridge();
            p.networkSteamButton = null;
            p.RefreshSteamMenuStatus();
            p.Check(Handles.Live == 0 && SteamManager.LazyPropertyReads == 0 && SteamManager.FixtureInitialized,
                "no lazy game-owned Steam initialization and no leaked callbacks");
            p.RunEntryReview();
#if !HISTORICAL_ENTRY_CONTROL
            p.RunRelayWarmup();
#endif
            Console.WriteLine("STEAM_AVAILABILITY_CHECKS " + p.checks + " FAILURES " + p.failures);
            return p.failures;
        }
    }
}
