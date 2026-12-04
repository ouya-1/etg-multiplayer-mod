using System;
using System.Collections.Generic;
using System.IO;

namespace UnityEngine.SceneManagement
{
    public static class SceneManager { public static event Action sceneLoaded; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private struct PeerHandle { public int value; public bool IsValid { get { return value != 0; } } }
        private sealed class FloorDescriptor
        {
            public uint epoch;
            public int generation, seed, nextIndex;
            public byte arkReset, cloneSlot, lobbyMembers, bossRushMode;
            public bool resume, restart, rainbow;
            public string scene = "test";
        }
        private FloorDescriptor pendingRecoveryFloor;
        private Guid pendingRecoveryFloorWire, wireSessionId = Guid.NewGuid(), runId, runBranchId;
        private PeerHandle pendingRecoveryFloorPeer, pendingRecoveryHandshakePeer;
        private byte[] pendingRecoveryHandshakePacket;
        private bool clientRecoveryRequired, clientRecoveryApplied, clientHostResumeRequired, clientHostResumeApplied;
        private bool gunSoulWorldRecovering;
        private ClientRecoveryJournal pendingClientJournal;
        private PlayerController networkRestartLockedPlayer;
        private bool networkRestartInputHeld, lobbyGameplayBegun, lobbyGameplayBeginSeen, pendingStartSeen, hasPendingRoomSeal;
        private byte clientArkReset, lobbyLoadMembers;
        private float lobbyLoadDeadline, lobbyLoadStartedAt, followLoadTimer = -1, floorReadySendTimer;
        private int sessionSeedCache;
        private static class GameStatsManager { public static GameStatsManagerValue Instance = new GameStatsManagerValue(); }
        private sealed class GameStatsManagerValue { public bool rainbowRunToggled; }
        private byte pendingArkReset, teamCloneSlot;
        private bool nextFloorRestartsRun, hostFloorLoading, applicationQuitting;
        private int hostFloorCounter = 1, pastDestinations;
        private bool handshakeCurrent = true;
        private int handshakeCompletions, doctorRepublishes;
        private bool transportDestroyed, teardownSawDurable;
        private bool leavingSession, reopenNetworkMenuAfterLeave, remoteLeavePending;
        private bool HasManualPeer { get { return manualPeer.IsValid; } }
        private Guid remoteLeaveWire;
        private uint remoteLeaveEpoch;
        private PeerHandle remoteLeaveSource;
        private Peer remoteLeavePeer;
        private float remoteLeaveRetryAt;
        private int resetCalls;
        private string linkError = "";
        private object networkMenu;
        private static class Foyer { public static bool DoMainMenu; }
        private const byte MsgLeaveSession = 0x07;
        private const int NativeLeaveSendCount = 3;
        private static byte[] BuildPacket(byte type, byte slot, Vector3 position) { return new byte[] { type }; }
        private string MenuText(string english, string chinese) { return english; }
        private void CloseTeamRoom(string message, bool notify) { SteamSessionTeardown("team-close"); ResetLocalSessionState(); }
        private void ResetLocalSessionState()
        {
            resetCalls++;
            sessionStarted = false;
            sessionEpoch = 0;
            myFloor = 0;
            peers.Clear();
            manualPeer = new PeerHandle();
        }
        private object playerImpactEmitters, kickableKickAudioEmitters, crestConversation;
        private sealed class Transport : IDisposable { public void Dispose() { } }
        private Transport udpTransport = new Transport();
        private sealed class Coalescer { public void Clear() { } }
        private readonly Coalescer stateCoalescer = new Coalescer();
        private void FlushFileLog() { }
        private void CloseFileLog(string message) { }
        private long packetsIn, packetsOut;
        private static class Log { public static void LogInfo(string message) { } }
        private static class Application { public static event Action logMessageReceived; public static event Action onBeforeRender; }
        private static class OwnedAudioEmitter { public static void DestroyPools(object first, object second) { } }
        private static class DrawSmoothing { public static void ClearAll() { } }
        private void RecoveryChallengeSceneLoaded() { }
        private void CaptureNativeFloorError() { }
        private void AllocBeforeRenderProbe() { }
        private void AllocRecorderFlush(string reason) { }
        private void CloseCrestConversation(object conversation) { }
        private void TickNpcResponses(bool ending) { }
        private void TickNpcConversationLocks(bool ending) { }
        private void ClearGoopBaselineSender() { }
        private void SteamSessionTeardown(string reason)
        {
            transportDestroyed = true;
            byte[] client = ReadRecoveryFile(clientRecoveryPath, 2);
            teardownSawDurable = client != null && wallet.DurableAppliedCommit == wallet.InMemoryAppliedCommit;
        }
        private void UninstallSteamBridge() { }
        private void DisposeFoyerLobbyUi() { }
        private void ClearSettlementIconCache() { }
        private void ClearNativeNetworkMenu() { }
        private void ClearGhosts() { }
        private void ClearEnemies() { }
        private void ClearShadowPlayers() { }
        private void DumpFrameSeries() { }
        private bool ClientRecoveryHandshakeMatches(byte[] packet, PeerHandle source) { return handshakeCurrent; }
        private void CompleteClientRecoveryHandshake(byte[] packet, PeerHandle source)
        {
            handshakeCompletions++;
            clientRecoveryRequired = clientHostResumeRequired = false;
            PersistClientRecovery();
        }
        private void RepublishLocalDoctorPresentation() { doctorRepublishes++; }
        private void TraceFloorTransition(string phase, bool complete) { }
        private void BeginBlankFloorNamespace(int before, int after) { }
        private void ResetHeartStorageFloor() { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientRecoveryForEpoch(uint epoch) { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetCombatSession() { }
        private void ResetFloorDescriptors() { currentFloorDescriptor = null; pendingRecoveryFloor = null; }
        private void ResetSequentialPastQueue() { }
        private void ResetHeartStorageSession() { }
        private object PrepareLocalClone(int floor, byte slot) { return null; }
        private void StartCoroutine(object routine) { }
        private void PrepareCoopFloorLoad(int floor)
        {
            if (!IsClient && wallet.DurableAppliedCommit != wallet.InMemoryAppliedCommit)
                throw new Exception("host identity mutated before income durable");
        }
        private void BeginClientFloorTiming(FloorDescriptor floor) { }
        private void ReleaseLobbyLoadInput() { }
        private void HoldLobbyLoadInput() { }
        private void BeginClientFloorWait(FloorDescriptor floor) { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { }
        private void RequireRatSolution(FloorDescriptor floor) { }
        private void ResetLayoutForHostFloor() { }
        private void InitializeSeed(int seed) { }
        private void BeginHostFloorTiming(FloorDescriptor floor) { }
        private void BroadcastSessionState() { }
        private bool IsPastScene(string scene) { return false; }
        private int CountAssigned() { return 0; }

        private static void LifecycleCases()
        {
            var client = Create("floor");
            client.snapshotCurrency = 57;
            Credit(client, 7);
            int before = writes;
            client.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            Check(client.myFloor == 1 && client.currentFloorDescriptor.generation == 1
                && writes == before && client.captures == 0, "descriptor-receive-only-queues-retains-old-floor-no-io");
            client.TickRecoveryFloor();
            byte[] saved = ReadRecoveryFile(client.clientRecoveryPath, 2);
            Check(client.myFloor == 2 && client.currentFloorDescriptor.generation == 2
                && BitConverter.ToInt32(saved, 4) == 1 && BitConverter.ToInt32(saved, 0) == 57
                && client.wallet.DurableAppliedCommit == 7, "tick-flushes-old-floor-and-income-before-applying-destination");

            var failing = Create("floor-failure");
            failing.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            failWrite = true;
            failing.TickRecoveryFloor();
            Check(failing.myFloor == 1 && failing.pendingRecoveryFloor != null && failing.recoveryError.Length > 0,
                "failed-floor-flush-retains-old-identity-and-pending-destination");
            failWrite = false;
            failing.TickRecoveryFloor();
            Check(failing.myFloor == 2 && failing.pendingRecoveryFloor == null, "floor-flush-retries-without-receive-reentry");

            var superseded = Create("floor-newest");
            superseded.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 3 });
            superseded.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            superseded.TickRecoveryFloor();
            Check(superseded.myFloor == 3, "older-retransmitted-descriptor-cannot-replace-pending-newer-floor");
            var retired = Create("floor-retired");
            retired.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            retired.wireSessionId = Guid.NewGuid();
            retired.TickRecoveryFloor();
            Check(retired.myFloor == 1 && retired.pendingRecoveryFloor == null && retired.captures == 0,
                "retired-wire-pending-floor-never-applies-to-new-session");

            var restarting = Create("floor-restart");
            restarting.snapshotCurrency = 80;
            Credit(restarting, 8);
            restarting.QueueRecoveryFloor(new FloorDescriptor { epoch = 2, generation = 1, restart = true });
            restarting.TickRecoveryFloor();
            Check(restarting.sessionEpoch == 2 && restarting.wallet.InMemoryAppliedCommit == 0
                && BitConverter.ToUInt64(ReadRecoveryFile(restarting.incomePath, RecoveryKindIncome), 16) == 8,
                "old-epoch-income-persisted-before-reset-income-state");

            var host = Create("host-floor");
            host.IsClient = false;
            Credit(host, 3);
            host.BeginHostFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            Check(host.hostFloorCounter == 2 && host.wallet.DurableAppliedCommit == 3,
                "host-native-load-flush-precedes-checkpoint-destination-publication");
            Time.unscaledTime = 4;
            Credit(host, 4);
            failWrite = true;
            bool blocked = false;
            try { host.BeginHostFloor(new FloorDescriptor { epoch = 1, generation = 3 }); }
            catch (InvalidOperationException) { blocked = true; }
            failWrite = false;
            Check(blocked && host.hostFloorCounter == 2 && host.wallet.DurableAppliedCommit == 3,
                "failed-host-flush-does-not-advance-floor-or-durable-watermark");

            var quitting = Create("quitting");
            quitting.snapshotCurrency = 45;
            Credit(quitting, 4);
            quitting.OnApplicationQuit();
            Check(quitting.wallet.DurableAppliedCommit == 4 && !quitting.transportDestroyed,
                "application-quit-flushes-before-transport-teardown");
            int capturesBeforeDestroy = quitting.captures;
            quitting.OnDestroy();
            Check(quitting.teardownSawDurable && quitting.captures == capturesBeforeDestroy,
                "destroy-after-quit-does-not-repeat-shutdown");
            var unloading = Create("unloading");
            unloading.snapshotCurrency = 46;
            Credit(unloading, 5);
            unloading.OnDestroy();
            Check(unloading.teardownSawDurable && unloading.wallet.DurableAppliedCommit == 5,
                "destroy-without-quit-flushes-before-disposing-transport");

            var handshake = Create("handshake");
            handshake.pendingRecoveryHandshakePacket = new byte[1];
            handshake.pendingRecoveryHandshakePeer = handshake.manualPeer;
            before = writes;
            Check(handshake.captures == 0 && writes == before, "queued-recovery-handshake-has-no-persistence-side-effect");
            handshake.TickPendingRecoveryHandshake();
            Check(handshake.handshakeCompletions == 1 && handshake.clientRecoveryWrites == 1
                && handshake.doctorRepublishes == 1, "handshake-completion-persists-from-tick");
            handshake.pendingRecoveryHandshakePacket = new byte[1];
            handshake.handshakeCurrent = false;
            handshake.TickPendingRecoveryHandshake();
            Check(handshake.handshakeCompletions == 1, "retired-recovery-handshake-not-replayed");
        }

        private static void SessionExitCases()
        {
            var menu = ReceivePlugin("menu-exit-dirty", true);
            menu.snapshotCurrency = 93;
            menu.MarkClientRecoveryDirty();
            menu.completedPickupGrants.Add(13);
            menu.pendingRecoveryPickupAcks.Add(13);
            Credit(menu, 9);
            menu.LeaveMultiplayerToMainMenu();
            Check(menu.teardownSawDurable && menu.resetCalls == 1 && !menu.sessionStarted
                && BitConverter.ToInt32(ReadRecoveryFile(menu.clientRecoveryPath, 2), 0) == 93
                && menu.wallet.DurableAppliedCommit == 9 && menu.pickupAcks == 1,
                "pause-menu-exit-flushes-three-second-dirty-income-and-pickup-before-teardown");

            var blocked = ReceivePlugin("menu-exit-failure", true);
            blocked.snapshotCurrency = 94;
            blocked.MarkClientRecoveryDirty();
            failWrite = true;
            blocked.LeaveMultiplayerToMainMenu();
            Check(blocked.resetCalls == 0 && !blocked.transportDestroyed && blocked.sessionStarted
                && blocked.clientRecoveryDirty && !blocked.leavingSession && !blocked.reopenNetworkMenuAfterLeave,
                "pause-menu-write-failure-retains-dirty-session-and-ui-state");
            failWrite = false;
            blocked.LeaveMultiplayerToMainMenu();
            Check(blocked.resetCalls == 1 && blocked.teardownSawDurable, "pause-menu-exit-can-retry-after-write-failure");

            var remote = ReceivePlugin("remote-exit-dirty", true);
            remote.snapshotCurrency = 95;
            remote.MarkClientRecoveryDirty();
            Credit(remote, 10);
            int before = writes;
            remote.HandleRemoteLeave();
            remote.HandleRemoteLeave();
            Check(remote.remoteLeavePending && remote.captures == 0 && remote.resetCalls == 0
                && !remote.transportDestroyed && writes == before, "remote-leave-receive-only-queues-no-flush-or-teardown");
            remote.TickRemoteLeave();
            Check(remote.teardownSawDurable && remote.resetCalls == 1 && remote.wallet.DurableAppliedCommit == 10
                && BitConverter.ToInt32(ReadRecoveryFile(remote.clientRecoveryPath, 2), 0) == 95,
                "remote-leave-tick-flushes-old-owner-before-session-reset");
            Check(!remote.TickRemoteLeave() && remote.resetCalls == 1, "duplicate-remote-leave-executes-one-teardown");

            var retry = ReceivePlugin("remote-exit-failure", true);
            retry.snapshotCurrency = 96;
            retry.HandleRemoteLeave();
            failWrite = true;
            retry.TickRemoteLeave();
            Check(retry.remoteLeavePending && retry.resetCalls == 0 && !retry.transportDestroyed
                && retry.clientRecoveryDirty, "remote-leave-io-failure-retains-pending-owner-and-dirty-state");
            retry.sinceLastRx = 3f;
            Time.unscaledTime = 4;
            retry.TickRemoteLeave();
            Check(retry.resetCalls == 0 && retry.remoteLeavePending && retry.failedClientRecoveryWrites.ContainsKey(retry.clientRecoveryPath),
                "remote-leave-disconnected-retry-cannot-forget-previous-disk-failure");
            failWrite = false;
            Time.unscaledTime = 8;
            retry.TickRemoteLeave();
            Check(retry.resetCalls == 1 && retry.sinceLastRx == 3f
                && BitConverter.ToInt32(ReadRecoveryFile(retry.clientRecoveryPath, 2), 0) == 96,
                "remote-leave-retries-real-write-with-heartbeat-still-expired");

            var restoring = ReceivePlugin("exit-during-restore", true);
            restoring.clientRecoveryRequired = true;
            restoring.LeaveMultiplayerToMainMenu();
            Check(restoring.resetCalls == 1 && restoring.captures == 0 && !File.Exists(restoring.clientRecoveryPath),
                "exit-during-recovery-skips-unavailable-snapshot-and-allows-teardown");
            var stale = ReceivePlugin("remote-exit-stale", true);
            stale.HandleRemoteLeave();
            stale.wireSessionId = Guid.NewGuid();
            Check(!stale.TickRemoteLeave() && stale.captures == 0 && stale.resetCalls == 0,
                "queued-remote-leave-cannot-close-replacement-session");
        }
    }
}
