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

public class GameManager
{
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
        public static EFriendRelationship GetFriendRelationship(CSteamID peer)
        {
            return EFriendRelationship.k_EFriendRelationshipFriend;
        }
    }
    public struct SteamAPICall_t { }
    public static class SteamMatchmaking
    {
        public static string Metadata;
        public static int Joins, Leaves;
        public static SteamAPICall_t JoinLobby(CSteamID lobby) { Joins++; return new SteamAPICall_t(); }
        public static void LeaveLobby(CSteamID lobby) { Leaves++; }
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
                case "etgm_visibility": return "public";
                case "etgm_mod": return "etg-multiplayer";
                case "etgm_discovery": return "1";
                case "etgm_phase": return "lobby";
                case SteamRejoinRules.MetadataKey: return "";
                default: return "room";
            }
        }
    }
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
        public static int Live;
        public static bool FailChatRegistration;
    }
    public sealed class CallResult<T>
    {
        private Action<T, bool> callback;
        private bool live = true;
        public static CallResult<T> Create(Action<T, bool> callback)
        {
            Handles.Live++;
            return new CallResult<T> { callback = callback };
        }
        public void Set(SteamAPICall_t call) { }
        public void Fire(T value) { Cancel(); callback(value, false); }
        public void Cancel() { if (live) { Handles.Live--; live = false; } }
    }
    public sealed class Callback<T>
    {
        public static Callback<T> Create(Action<T> callback)
        {
            if (Handles.FailChatRegistration && typeof(T) == typeof(LobbyChatUpdate_t))
                throw new InvalidOperationException("injected registration failure");
            Handles.Live++;
            return new Callback<T>();
        }
        public void Unregister() { Handles.Live--; }
    }
    public static class SteamNetworking { public static bool AllowP2PPacketRelay(bool allowed) { return true; } }
    public static class SteamUtils
    {
        public static AppId_t GetAppID() { return new AppId_t { m_AppId = 311690 }; }
    }
}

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
    public partial class EtgMultiplayerPlugin
    {
        private SteamLobbySession steamLobby;
        private bool steamBridgeInstalled;
        private string steamAvailabilityReason = "", steamError = "", steamLastEvent = "", steamContentHash = "";
        private float steamAvailabilityRetryAt;
        private CallResult<LobbyCreated_t> steamCreateResult;
        private CallResult<LobbyEnter_t> steamJoinResult;
        private Callback<GameLobbyJoinRequested_t> steamJoinRequested;
        private Callback<LobbyChatUpdate_t> steamChatUpdate;
        private Callback<P2PSessionRequest_t> steamSessionRequest;
        private Callback<P2PSessionConnectFail_t> steamSessionFail;
        // 迁移期新增的 Sockets 成员：本套件验证的是 Steam 可用性（探测/注册/重试/菜单文案），
        // 不验证 Sockets 后端接线（那是 adapter/Native 套件的职责）。这里给出与产品同形的桩，
        // 并让 SelectedSteamBackendKind() 固定为 LegacyP2P，使抽出执行的 InstallSteamBridge
        // 仍走本套件断言覆盖的那条注册路径（六个回调 = lobby-created/lobby-enter/join-requested/
        // chat-update/p2p-request/p2p-fail）；Sockets 分支在该路径上不注册 P2P 回调，断言会立刻变红。
        private bool steamSocketsFaulted;
        private SteamConnectFlow steamSocketsFlow;
        private ulong steamSocketsAttemptHost, steamSocketsBoundHost;
        private PeerHandle steamSocketsBoundPeer;
        private enum TransportKind { None = 0, Udp = 1, Steam = 2 }
        private static SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.LegacyP2P; }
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
        private void InstallSteamSocketsBackend() { }
        private void UninstallSteamSocketsBackend() { }
        private readonly List<CallResult<LobbyCreated_t>> steamPendingCreates =
            new List<CallResult<LobbyCreated_t>>();
        private readonly List<CallResult<LobbyEnter_t>> steamPendingJoins =
            new List<CallResult<LobbyEnter_t>>();
        private IDisposable steamTransport;
        private bool panelOpen;
        private enum NetworkMenuView { Closed, Choose, Steam, SteamBrowser, Join, Connecting }
        private NetworkMenuView networkMenuView;
        private FakeControl networkMenu, networkSteamButton, networkSteamStatus, networkSteamHostButton;
        private bool observedAvailableAtChoose;
        private int failures, checks;
        private void ConfigureNetworkMenuEntry(MainMenuFoyerController menu) { }
        private void CancelSteamDirectory() { }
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
        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            SteamAPI.Running = true;
            SteamManager.Set(true, true);
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(p.observedAvailableAtChoose && p.networkSteamButton.Text == "STEAM LOBBY",
                "first browser render probes Steam before deciding availability");
            p.Check(!p.panelOpen && p.networkMenu.IsVisible, "existing menu visibility is preserved");
            p.Check(Handles.Live == 6, "all six callbacks registered once");
            int writes = p.networkSteamButton.TextWrites;
            p.RefreshSteamMenuStatus();
            p.OpenNativeNetworkMenu(new MainMenuFoyerController());
            p.Check(Handles.Live == 6 && p.networkSteamButton.TextWrites == writes,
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
            p.Check(Handles.Live == 6 && p.steamAvailabilityReason.Length == 0,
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
            p.Check(Handles.Live == 6 && p.steamError == "" && p.networkSteamButton.Text == "STEAM LOBBY",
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
            Console.WriteLine("STEAM_AVAILABILITY_CHECKS " + p.checks + " FAILURES " + p.failures);
            return p.failures;
        }
    }
}
