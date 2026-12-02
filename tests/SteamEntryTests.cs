using System;
using System.Globalization;
using Steamworks;
using UnityEngine;

namespace EtgMultiplayer
{
    public enum SteamRoomVisibility { Unselected, Public, Friends }
    public static class SteamRoomText
    {
        public static string Clean(string text, int maxBytes) { return text; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int RecoveryFormat = 10;
        private const string DiscoveryMod = "etg-multiplayer";
        private bool hosting, HasManualPeer, sessionStarted;
        private int steamOperation;
        private float steamOperationDeadline;
        private CSteamID steamLobbyId;
        private long steamEnterResults;
        private string steamLastEnterDetail, steamRoomName, pendingSteamMenuAction = "";
        private SteamRoomVisibility steamRoomVisibility;
        private string openedHost = "";

        private void NoteSteamCallback(string name, bool stale) { }
        private void ReleaseStaleSteamLobby(ulong lobby) { }
        private void RefreshSteamRoster() { }
        private void OpenSteamTransport(string host) { openedHost = host; }
        private void LeaveSteamLobby(string reason) { steamLobby.Leave(reason); }
        private void CompleteFixtureJoin()
        {
#if STEAM_LOBBY_CALL_POOL
            CallResult<LobbyEnter_t>.Registered.Fire(new LobbyEnter_t {
#else
            steamPendingJoins[0].Fire(new LobbyEnter_t {
#endif
                m_ulSteamIDLobby = 109775240000000001UL, m_EChatRoomEnterResponse = 1
            });
        }

        private void RunEntryReview()
        {
            int beforeChecks = checks, beforeFailures = failures;
            fixtureContent = 0;
            InstallSteamBridge();
            Check(steamContentHash == "00000000", "entry-fixture-installs-before-content-ready");
            int joinsBefore = SteamMatchmaking.Joins;
            int operationBefore = steamLobby.OperationGeneration;
            Check(!BeginSteamJoinLobby("109775240000000001") && SteamMatchmaking.Joins == joinsBefore
                && steamPendingJoins.Count == 0 && steamLobby.OperationGeneration == operationBefore
                && steamError == "Game content is still loading.", "entry-zero-content-defers-before-sdk-join");
            steamLobby.Leave("fixture-reset");
#if STEAM_LOBBY_CALL_POOL
            steamPendingJoins.CancelAll();
#else
            foreach (CallResult<LobbyEnter_t> call in steamPendingJoins) call.Cancel();
            steamPendingJoins.Clear();
#endif
            fixtureContent = 0x12345678u;
            SteamLobbyMetadata metadata = new SteamLobbyMetadata {
                TransportCapability = ActiveSteamTransportCapability, Protocol = WireProtocol.CompatibilityRevision,
                Recovery = RecoveryFormat, ContentHash = "12345678", HostSteamId = "76561198000000002",
                SessionLabel = "fixture", Joinable = true
            };
            SteamMatchmaking.Metadata = metadata.Serialize();
            Check(BeginSteamJoinLobby("109775240000000001"), "entry-valid-content-starts-join");
            Check(steamContentHash == "12345678", "entry-refreshes-install-time-content");
            CompleteFixtureJoin();
            Check(openedHost == metadata.HostSteamId && steamPendingJoins.Count == 0,
                "entry-current-content-survives-both-validations");
            steamLobby.Leave("fixture-next");
            openedHost = "";
            Check(BeginSteamJoinLobby("109775240000000001"), "entry-next-join-starts");
            metadata.ContentHash = "87654321";
            SteamMatchmaking.Metadata = metadata.Serialize();
            CompleteFixtureJoin();
            Check(openedHost == "" && steamLobby.Phase == SteamLobbyPhase.Idle
                && SteamMatchmaking.Leaves == 1, "entry-incompatible-content-still-refused");
            joinsBefore = SteamMatchmaking.Joins;
            Check(!BeginSteamJoinLobby("bad-id") && SteamMatchmaking.Joins == joinsBefore,
                "entry-invalid-target-does-not-join");
            hosting = true;
            Check(!BeginSteamJoinLobby("109775240000000001") && SteamMatchmaking.Joins == joinsBefore,
                "entry-host-session-still-protected");
            hosting = false;
            int probesBefore = SteamAPI.Probes;
            for (int index = 0; index < 200; index++) ConsumePendingSteamInvite();
            Check(SteamAPI.Probes == probesBefore, "invite-empty-queue-zero-runtime-probes");
            Console.WriteLine("INVITE_EMPTY_BUDGET calls=200 runtimeProbes=" + (SteamAPI.Probes - probesBefore));
            probesBefore = SteamAPI.Probes;
            steamLobby.HandleJoinRequested("109775240000000001", false);
            SteamAPI.Running = false;
            ConsumePendingSteamInvite();
            Check(steamLobby.PendingInviteCount == 1 && pendingSteamMenuAction == ""
                && SteamAPI.Probes == probesBefore + 1, "invite-nonempty-checks-runtime-and-waits");
            SteamAPI.Running = true;
            GameManager.HasInstance = false;
            ConsumePendingSteamInvite();
            Check(steamLobby.PendingInviteCount == 1, "invite-waits-for-game-manager");
            GameManager.HasInstance = true;
            GameManager.Instance.IsLoadingLevel = true;
            ConsumePendingSteamInvite();
            Check(steamLobby.PendingInviteCount == 1, "invite-waits-for-loading");
            GameManager.Instance.IsLoadingLevel = false;
            ConsumePendingSteamInvite();
            Check(steamLobby.PendingInviteCount == 0 && pendingSteamMenuAction == "join:109775240000000001",
                "invite-ready-queued-once");
            probesBefore = SteamAPI.Probes;
            ConsumePendingSteamInvite();
            Check(SteamAPI.Probes == probesBefore, "invite-consumed-queue-stops-runtime-probes");
            steamLobby.HandleJoinRequested("109775240000000002", true);
            steamLobby.BeginCreateLobby("76561198000000001");
            probesBefore = SteamAPI.Probes;
            ConsumePendingSteamInvite();
            Check(steamLobby.PendingInviteCount == 1 && SteamAPI.Probes == probesBefore,
                "invite-busy-phase-does-not-consume");
            steamLobby.Leave("fixture-end");
            UninstallSteamBridge();
            Check(Handles.Live == 0, "entry-invite-callbacks-clean");
#if GAME_BRIDGE_PIN && !HISTORICAL_ENTRY_CONTROL
            SteamMatchmaking.Visibility = "public";
            int leavesBefore = SteamMatchmaking.Leaves;
            InstallSteamBridge();
            SteamMatchmaking.Metadata = metadata.Serialize().Replace("87654321", "12345678");
            Check(BeginSteamJoinLobby("109775240000000001"), "legacy-private-policy-direct-ID-requests-SDK-membership");
            CompleteFixtureJoin();
            Check(openedHost == "" && steamLobby.Phase == SteamLobbyPhase.Idle && SteamMatchmaking.Leaves == leavesBefore + 1,
                "legacy-private-policy-direct-ID-releases-public-without-opening-transport");
            steamLobby.HandleJoinRequested("109775240000000001", false); ConsumePendingSteamInvite();
            ConsumeSteamMenuAction(); CompleteFixtureJoin();
            Check(openedHost == "" && steamLobby.Phase == SteamLobbyPhase.Idle && SteamMatchmaking.Leaves == leavesBefore + 2,
                "legacy-private-policy-invite-releases-public-without-opening-transport");
            SteamMatchmaking.Visibility = "friends"; UninstallSteamBridge();
#endif
            Console.WriteLine("STEAM_ENTRY_RESULT pass=" + (checks - beforeChecks - failures + beforeFailures)
                + " fail=" + (failures - beforeFailures));
        }
    }
}
