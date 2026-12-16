#requires -Version 7.0
# #2450 / #2451. Run in a fresh pwsh. In-memory C# 5 slices; no game, transport or disk output.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
$authority = Get-SessionAuthorityProjection (Join-Path $root 'src')
$files = 'Lifecycle BossRevival HeroSacrifice Session Mod ModNetworkHeartbeat ModSendCoalesce ModProtocolIngress Transport Identity Combat Pickups FoyerLobby HostContinuation DifficultyRewards'
$index = New-TestInputIndex -SourceFiles @(foreach ($file in $files.Split(' ')) {
    Join-Path $root "src/EtgMultiplayer$file.cs"
})
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$fields = @(
    'LifePhaseAlive LifePhaseDowned LifePhaseReviving LifePhaseCancelled LifePhaseReviveCommitted LifePhaseRecovering'
    'LifeReasonNone LifeReasonFloorLoad LifeReasonRescuerLost LifeProfileNone LifeProfileDowned LifeProfileReviving LifeProfileRecovering'
    'coopLives rescueChannels rescueSequences coopLifeRevision receivedCoopLifeRevision hasCoopLifeRevision localRescueSequence'
    'localRescueTarget rescueSendTimer coopLifeSendTimer localDowned localDownAnchor localLifePhase localRecoveryStart'
    'coopProtectedPlayer coopProtectedPlayerId wipeHoldSeconds gameOverRequested victorySettlementRequested suppressWipeDeathAnimation'
    'bossRevival bossNativeRevival bossRevivingPlayer bossRevivalAborted'
    'bossMetaRewardDedup MaxPeers PeerTimeout FloorLoadPeerTimeout peers participants remotePlayers pendingTransportRecovery'
    'peerAnnounceTimer peerSeatsReleased peerLeaveRequests lastSentIdentity'
    'hitHistories deferredHostHitQueues deferredHostHitCount deferredHostHitCursor rosterRevision hasRosterRevision'
    'DropReceiptWindowSize dropReceiptWindows pickupOutcomes pickupOutcomeCapacityBlocked LobbyReconnectHoldSeconds'
    'lobbyHolds lobbyHoldMask lobbyHoldSeconds lobbyMembers lobbyEpoch lobbyNames lobbyReturning lobbyRemovedIdentities lobbyRemovedSteamIds'
) -split ' '
$methods = @(
    'PrepareCoopFloorLoad ResetCoopSession ClearBossRevival ResetBossMetaRewardDedup SetLifePhase LifeIsDown GetCoopLife'
    'SetLocalDowned SetLocalLifePhase SetLocalRecoveryStart SetLocalAliveAndClearRecoveryStart CancelRescueChannel PublishRescueCancellation'
    'TickPeerMaintenance EffectivePeerTimeout RemovePeerAndRetire DiscardConnectionWork DiscardHostHitQueue RemoveRemotePlayer'
    'DropConnection CloseHostPeer HandlePeerLeaveRequest ReleaseDepartedSeat ParticipantSlotReserved ParticipantForSlot'
    'TryHoldLobbySeat UpdateLobbyHolds ReleaseLobbyHold RemoveLobbyMember FindAbsentHostSeat ReleaseAbsentHostSeat'
) -split ' '
$product = New-TestProjection -Index $index -MemberIds @(
    'T:EtgMultiplayer.CoopRevivalKind', 'T:EtgMultiplayer.PeerHandle', 'T:EtgMultiplayer.DisconnectReason'
    foreach ($nested in 'CoopLife','RescueChannel','HitHistory','DeferredHostHitQueue','PickupOutcome','DropReceiptWindow') {
        "T:$owner.$nested"
    }
    foreach ($field in $fields) { "F:$owner.$field" }
    foreach ($method in $methods) { (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $method).Id }
)
$peerFields = @(
    'handle participantId incarnationId admissionAttempt assignedSlot contentVerified hasIdentity charIdentity lastRx originBinding'
    'lastSentStamp lastPeerStamp rttMs lastRttSampleAt nextPingAt rttEchoMisses loadedFloor floorReplayedFloor hostResumeRequired'
    'drillRoomReplayCursor drillRoomAcknowledgedCursor drillRoomRetryAt drillRoomReplayCut drillRoomReplayStarted'
    'layoutFloor layoutHash layoutJudgedFloor genAuthoritySend transportRecoveryPending blankLedger environmentLedger environmentInFlight lastDropOperation'
) -split ' '
$peer = New-TestProjection -Index $index -MemberIds @(foreach ($field in $peerFields) { "F:$owner.Peer.$field" })

$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using EtgMultiplayer;

public sealed class Stage556
{
    /* PRODUCT */
    sealed class Peer { /* PEER */ }

    // Native, rendering and network dependencies are seams. Observe the cleanup calls, not Unity outcomes.
    struct Vector2 { public float x; public static Vector2 zero; }
    struct Color { public static Color white; }
    class Health { public bool IsDead; }
    class PlayerController { public bool IsGhost; public Health healthHaver = new Health(); }
    class GameManager {
        public static GameManager Instance;
        public static bool HasInstance { get { return Instance != null; } }
        public bool IsLoadingLevel;
        public PlayerController PrimaryPlayer;
    }
    static class Time { public static float unscaledTime; }
    static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
    bool IsClient, localMidRunGhostWaiting, localCloneWaiting, clonePreparationPending, settlement;
    int preparedCloneFloor, floorWork, restored, healed, pastQueue, ghostIcons;
    byte teamCloneSlot, localCloneSlot;
    float localGhostSpeed;
    uint receivedGhostShotSequence;
    HashSet<int> coopSignals = new HashSet<int>(), ghostExploredRooms = new HashSet<int>();
    const int AllFloorWork = (1 << 12) - 1;
    sealed class Routine : IEnumerator, IDisposable {
        public Exception stopError, disposeError;
        public object Current { get { return null; } }
        public bool MoveNext() { return false; }
        public void Reset() {}
        public void Dispose() { if (disposeError != null) throw disposeError; }
    }
    void StopCoroutine(IEnumerator routine) {
        var error = ((Routine)routine).stopError;
        if (error != null) throw error;
        floorWork &= ~1;
    }
    void ClearChestRevival() { floorWork &= ~2; }
    void ClearCookieRevival() { floorWork &= ~4; }
    void SetCoopChestMode(bool on) { if (!on) floorWork &= ~8; }
    void ClearHeroSacrifice() { floorWork &= ~16; }
    void ClearGunSoulReset() { floorWork &= ~32; }
    void ClearGunSoulRecoveryWorld() { floorWork &= ~64; }
    void ClearGhostShots(int slot = -1) { if (slot == -1) floorWork &= ~128; }
    void ClearGhostCorpses() { floorWork &= ~256; }
    void ReleaseMinimapMarkers() { floorWork &= ~512; }
    void ClearGhostExploration() { floorWork &= ~1024; }
    void ClearRevivalTraversalTrace() { floorWork &= ~2048; }
    void ResetSequentialPastQueue() { pastQueue = 0; }
    void ClearGhostMinimapIcons() { ghostIcons = 0; }
    int cloneCancels;
    void CancelLocalClone() { cloneCancels++; }
    void ResetSettlement() { settlement = false; }
    void RestoreCoopPlayer(bool heal) {
        restored++; if (heal) healed++;
        coopProtectedPlayer = null; SetLocalDowned(false);
    }
    void RestoreCoopPlayerNative(PlayerController p, bool heal, bool own, bool prevent, bool collisions, Color c, Action validate) {
        p.IsGhost = false; restored++; if (heal) healed++;
    }

    // Hit history, pending hit queues and pickup receipt windows are actual product types.
    struct DeferredHostHit {}
    class PickupState {}
    class PickupObject {}
    class GenAuthoritySendState {}
    class TransactionLedger : HashSet<int> {}
    class EnvironmentTransactionLedger : HashSet<int> {}
    static class WireProtocol { public static uint OriginKey(uint b) { return b; } }
    static class TransactionDomains { public const int Blank = 1; }
    class Routes {
        public HashSet<PeerHandle> staged = new HashSet<PeerHandle>(), baselines = new HashSet<PeerHandle>();
        public HashSet<uint> blanks = new HashSet<uint>();
        public void RemovePeer(PeerHandle h) { staged.Remove(h); }
        public void AbandonPeer(PeerHandle h) { baselines.Remove(h); }
        public void DropWhere(Guid wire, uint origin, int floor, int domain) { blanks.Remove(origin); }
        public void ReleaseReservationsForSlot(int slot, uint binding) {}
        public int closed;
        public DisconnectReason reason;
        public void Close(PeerHandle h, DisconnectReason why) { closed++; reason = why; }
    }
    Routes activeTransport = new Routes(), stateCoalescer = new Routes(), baselineTransfers = new Routes();
    Routes blankStreams = new Routes(), shrineLedger = new Routes();
    HashSet<PeerHandle> deferred = new HashSet<PeerHandle>();
    HashSet<Peer> environment = new HashSet<Peer>(), blankWork = new HashSet<Peer>();
    int retiredOrigins, retiredPoses, steamReleases, removalQueued, steamTimeouts;
    void DropDeferredPacketsFrom(PeerHandle h) { deferred.Remove(h); }
    void DiscardHostEnvironmentQueue(Peer p) { environment.Remove(p); }
    void DiscardHostBlankQueue(Peer p) { blankWork.Remove(p); }
    void ReleasePeerOrigin(Peer p) {
        if (peers.ContainsKey(p.handle) || !participants.ContainsKey(p.participantId)
            || hitHistories[p].queued.Count != 0 || environment.Contains(p) || blankWork.Contains(p))
            throw new Exception("Route retirement must precede queue drain; drain must precede identity release");
        retiredOrigins++; p.originBinding = 0;
    }
    void ReleasePeerPoseNamespace(Peer p) { retiredPoses++; }
    void ReleaseSteamParticipant(Guid id) {
        if (retiredPoses == 0) throw new Exception("Seat released before connection work");
        steamReleases++;
    }
    void RetireCoinAnnounceWindow(Guid id, Guid incarnation) {}
    void CaptureDrillParticipantPosition(Peer p) {}
    void ForgetDeathAckForSlot(int slot) {}
    void DumpLinkLedger(Peer p, string reason) {}
    void LogBoth(string text) {}
    void TickLobbyRemovals() {}
    void FlushRelayedPlayerPoseBatches() {}
    bool TickRemoteLeave() { return false; }
    bool leavingSession, hostFloorLoading, pendingStartSeen, personalPauseActive;
    float followLoadTimer = -1;
    object clientLoadingFloor, gunSoulReset;
    Guid admissionAttemptId, wireSessionId, participantId = Guid.NewGuid();
    int heroSacrificeSlot = -1, coinAttractSnapshotFrame;
    byte[] BuildSlotAssignment(Peer p) { return null; }
    byte[] BuildIdentityPacket(int slot, byte character, Guid id) { return null; }
    void SendTo(byte[] packet, PeerHandle h) {}
    void BroadcastRoster() {}
    void BroadcastPacket(byte[] packet) {}
    void BroadcastSessionState() {}
    bool LocalFoyerReady() { return true; }
    bool IsSteamPeerHandle(PeerHandle h) { return false; }
    string SteamIdOfPeer(PeerHandle h) { return ""; }
    string MenuText(string en, string zh) { return en; }
    void QueueLobbyRemoval(Guid id, Guid attempt, PeerHandle h, int slot, bool done) { removalQueued++; }
    void NoteLobbyEvent(string text) {}
    void ResetLobbyReadiness() {}
    void SendLobbyState() {}
    byte ConnectedLobbyMembers() { return 1; }
    class Wait { public int Slot; public void Clear(Stage556 host) { Slot = 0; } }
    Wait reconnectWait = new Wait();

    HashSet<int> playerVitals = new HashSet<int>(), statsSlotOwners = new HashSet<int>(), statsTable = new HashSet<int>();
    HashSet<int> curseBySlot = new HashSet<int>(), finalReadyVitals = new HashSet<int>(), runStats = new HashSet<int>();
    HashSet<Guid> statsLastSentRevision = new HashSet<Guid>();
    HashSet<int> cartRiders = new HashSet<int>(), cartDrivers = new HashSet<int>(), pendingDrillRoomEvents = new HashSet<int>();
    HashSet<int> goopPeerSentDefFingerprints = new HashSet<int>(), challengeOwnerProfiles = new HashSet<int>();
    HashSet<int> playerItemPoofSeen = new HashSet<int>(), kickableKickAudioSeen = new HashSet<int>();
    HashSet<int> ghostIdentity = new HashSet<int>(), ghostBodies = new HashSet<int>(), ghostCostumes = new HashSet<int>(), ghostShips = new HashSet<int>();
    object[] primaryInbox = new object[MaxPeers + 1];
    class ChallengeRoomGroup { public HashSet<int> OwnerEvents = new HashSet<int>(); }
    Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
    class GameObject {}
    static class UnityEngine { public static class Object { public static void Destroy(GameObject o) {} } }
    Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
    enum LinkState { Connecting }
    LinkState link;
    string linkError;
    void ClearRemotePlayers() { remotePlayers.Clear(); }
    void HandleSteamClientPeerTimeout() { steamTimeouts++; }
    void ResetMidRunJoinState(bool preserveLocalGhostWait) { if (!preserveLocalGhostWait) localMidRunGhostWaiting = false; }
    void RetireRemoteIdentity(int slot, Peer p) {}
    void RetirePlayerShotPeer(Peer p) {}
    void ReleaseLocalCartRole(PlayerController p) {}
    void RetireActiveItemAnswersForRebind(int slot, Guid id) {}
    void ResetHeartStorageSlot(byte slot) {}
    /* SEAMS */

    static int checks;
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception("FAIL " + name);
        checks++;
    }
    static void Group(string name, Action run) {
        int before = checks; run();
        Console.WriteLine("PASS " + name + " checks=" + (checks-before));
    }
    Stage556() {
        SeedSessionAuthority(started:true, host:true, hostFloor:3); peerAnnounceTimer = 20f;
        pickupOutcomes[1] = new PickupOutcome(); pickupOutcomeCapacityBlocked = true;
    }
    CoopLife DirtyFloor() {
        bossRevival = new Routine();
        floorWork = AllFloorWork; coopSignals.Add(1); ghostExploredRooms.Add(1);
        localDownAnchor.x = localGhostSpeed = wipeHoldSeconds = coopLifeSendTimer = localRecoveryStart = 1;
        localRescueTarget = 1; rescueChannels[0] = new RescueChannel { target=1 };
        rescueSequences[0] = 23; localRescueSequence = 33; rescueSendTimer = .05f;
        coopLifeRevision = 40; receivedCoopLifeRevision = 37; hasCoopLifeRevision = true;
        receivedGhostShotSequence = 51; preparedCloneFloor = 3; teamCloneSlot = localCloneSlot = 2;
        gameOverRequested = victorySettlementRequested = suppressWipeDeathAnimation = settlement = true;
        bossMetaRewardDedup.Add("boss"); pastQueue = ghostIcons = 1;
        CoopLife life = GetCoopLife(1);
        life.identity = Guid.NewGuid(); life.deaths = 3; life.revivedDeaths = 1; life.lifeRevision = 10;
        life.revival = CoopRevivalKind.Boss; life.phase = LifePhaseReviving; life.downed = true;
        life.progress = life.anchor.x = life.ghostSpeed = life.episodeTicks = life.recoveryStart = 1;
        life.rescuer = 0; life.committedPublished = true;
        return life;
    }
    void CheckTransient() {
        Check(floorWork == 0 && coopSignals.Count == 0 && ghostExploredRooms.Count == 0, "floor collaborators");
        Check(localDownAnchor.x == 0 && localGhostSpeed == 0 && wipeHoldSeconds == 0 && coopLifeSendTimer == 0, "timers");
        Check(rescueChannels.Count == 0 && localRescueTarget == -1 && localRecoveryStart == 0, "rescue");
    }
    static void Floor() {
        var h = new Stage556();
        var l = h.DirtyFloor(); Guid owner = l.identity;
        h.PrepareCoopFloorLoad(4);
        h.CheckTransient();
        Check(h.coopLives[1] == l && l.identity == owner && l.deaths == 3 && l.revivedDeaths == 3, "carry identity and deaths");
        Check(l.phase == LifePhaseAlive && !l.downed && l.reason == LifeReasonFloorLoad && l.reviveFloor == 4
            && l.lifeRevision == 11 && l.revival == CoopRevivalKind.Ordinary, "host receipt");
        Check(l.anchorFloor == 4 && l.anchor.x == 0 && l.progress == 0 && l.rescuer == -1 && !l.committedPublished
            && l.episodeTicks == 0 && l.recoveryStart == 0 && l.ghostSpeed == 0, "end old episode");
        Check(h.coopLifeRevision == 40 && h.receivedCoopLifeRevision == 37 && h.hasCoopLifeRevision
            && h.rescueSequences[0] == 23 && h.localRescueSequence == 33 && h.receivedGhostShotSequence == 51, "retain watermarks");
        Check(h.bossMetaRewardDedup.Contains("boss") && h.settlement && h.gameOverRequested && h.victorySettlementRequested
            && h.suppressWipeDeathAnimation && h.pastQueue == 1 && h.ghostIcons == 1 && h.preparedCloneFloor == 3
            && h.cloneCancels == 0 && h.localCloneSlot == 2 && h.teamCloneSlot == 2, "no session-only cleanup");
        h.PrepareCoopFloorLoad(4);
        Check(l.lifeRevision == 11 && h.restored == 0, "second load is not a new revival");
        var c = new Stage556 { IsClient=true, localMidRunGhostWaiting=true, localDowned=true };
        c.SeedSessionAuthority(host:false);
        l = c.DirtyFloor();
        c.PrepareCoopFloorLoad(4);
        Check(l.lifeRevision == 10 && l.downed && l.revivedDeaths == 1 && l.revival == CoopRevivalKind.Ordinary, "no client authority");
        Check(!c.localMidRunGhostWaiting && !c.localDowned && c.restored == 1 && c.healed == 0, "wait ends without healing");
    }
    static void Session() {
        var h = new Stage556 { localMidRunGhostWaiting=true, localDowned=true, localLifePhase=LifePhaseDowned,
            localCloneWaiting=true, clonePreparationPending=true, coopProtectedPlayerId=2, coopProtectedPlayer=new PlayerController() };
        var old = h.DirtyFloor();
        for (int i=0; i<2; ++i) {
            h.ResetCoopSession();
            h.CheckTransient();
            Check(h.coopLives.Count == 0 && h.rescueSequences.Count == 0 && h.coopLifeRevision == 0
                && h.receivedCoopLifeRevision == 0 && !h.hasCoopLifeRevision && h.localRescueSequence == 0
                && h.receivedGhostShotSequence == 0 && h.rescueSendTimer == 0, "run records");
            Check(!h.localMidRunGhostWaiting && h.coopProtectedPlayer == null && h.coopProtectedPlayerId == 0
                && !h.localDowned && h.localLifePhase == LifePhaseAlive, "body and wait state");
            Check(!h.localCloneWaiting && !h.clonePreparationPending && h.preparedCloneFloor == -1
                && h.teamCloneSlot == 0 && h.localCloneSlot == 0, "clone reset");
            Check(!h.settlement && !h.gameOverRequested && !h.victorySettlementRequested && !h.suppressWipeDeathAnimation
                && h.bossMetaRewardDedup.Count == 0 && h.pastQueue == 0 && h.ghostIcons == 0, "run collaborators");
            Check(old.lifeRevision == 10 && old.revivedDeaths == 1 && h.restored == 1 && h.healed == 0, "no floor receipt or double restore");
        }
        var fresh = h.GetCoopLife(1);
        Check(fresh != old && fresh.deaths == 0 && fresh.lifeRevision == 0 && !fresh.downed, "clean next run");
    }

    static void SessionFailure() {
        foreach (bool stop in new[] { true, false }) {
            var h = new Stage556();
            var old = h.DirtyFloor();
            var routine = (Routine)h.bossRevival;
            var fault = new InvalidOperationException(stop ? "StopCoroutine" : "Dispose");
            if (stop) routine.stopError = fault; else routine.disposeError = fault;
            Exception caught = null;
            try { h.ResetCoopSession(); } catch (InvalidOperationException e) { caught = e; }
            Check(caught == fault && h.bossRevival == null && !h.bossRevivalAborted, "propagate " + fault.Message);
            Check(h.bossMetaRewardDedup.Count == 0 && h.cloneCancels == 1 && h.pastQueue == 0, "pre-floor session cleanup");
            Check(h.coopSignals.Count == 0 && h.floorWork == (stop ? AllFloorWork : AllFloorWork - 1)
                && h.coopLives[1] == old && h.receivedGhostShotSequence == 51 && h.settlement, "abort at boss cleanup");
        }
    }

    Peer Seat(int slot) {
        var p = new Peer { assignedSlot=slot, participantId=Guid.NewGuid(), incarnationId=Guid.NewGuid(),
            handle=new PeerHandle { id=slot+10 }, originBinding=(uint)(slot+20), lastDropOperation=7,
            loadedFloor=3, floorReplayedFloor=3, layoutFloor=3, layoutHash=33, layoutJudgedFloor=3,
            drillRoomReplayStarted=true, drillRoomReplayCut=4, drillRoomReplayCursor=3, drillRoomAcknowledgedCursor=2, drillRoomRetryAt=1,
            lastPeerStamp=9, lastSentStamp=10, rttMs=12, lastRttSampleAt=11, nextPingAt=15, rttEchoMisses=2,
            genAuthoritySend=new GenAuthoritySendState(), transportRecoveryPending=true, environmentInFlight=1 };
        Guid id = p.participantId; PeerHandle h = p.handle;
        peers[h] = participants[id] = pendingTransportRecovery[h] = p;
        remotePlayers[slot] = new Peer { assignedSlot=slot, participantId=id, handle=h };
        deferred.Add(h); environment.Add(p); blankWork.Add(p);
        p.environmentLedger.Add(1); p.blankLedger.Add(1); blankStreams.blanks.Add(p.originBinding);
        stateCoalescer.staged.Add(h); baselineTransfers.baselines.Add(h);
        hitHistories[p] = new HitHistory { highest=15 }; hitHistories[p].queued.Add(16);
        var q = new DeferredHostHitQueue { connection=p }; q.hits.Enqueue(new DeferredHostHit());
        deferredHostHitQueues.Add(q); deferredHostHitCount++;
        statsSlotOwners.Add(slot); statsTable.Add(slot); statsLastSentRevision.Add(id); runStats.Add(slot);
        curseBySlot.Add(slot); playerVitals.Add(slot); finalReadyVitals.Add(slot); rescueSequences[slot] = 22;
        dropReceiptWindows[id] = new DropReceiptWindow(); dropReceiptWindows[id].Record(7, 44);
        pickupOutcomes[1].beneficiaries.Add(id); pickupOutcomes[1].acknowledged.Add(id);
        GetCoopLife(slot).lifeRevision = 32;
        return p;
    }
    void Retired(Peer p, PeerHandle h) {
        Check(!peers.ContainsKey(h) && !deferred.Contains(h) && !stateCoalescer.staged.Contains(h)
            && !baselineTransfers.baselines.Contains(h) && !pendingTransportRecovery.ContainsKey(h), "route work");
        Check(p.originBinding == 0 && retiredOrigins == 1 && retiredPoses == 1 && !p.transportRecoveryPending
            && !blankStreams.blanks.Contains((uint)(p.assignedSlot+20)), "namespaces retired once");
        Check(p.environmentLedger.Count == 0 && p.blankLedger.Count == 0 && p.environmentInFlight == 0, "ledgers");
        Check(p.loadedFloor == 0 && p.floorReplayedFloor == 0 && p.layoutFloor == 0 && p.layoutHash == 0
            && p.layoutJudgedFloor == 0 && p.genAuthoritySend == null, "floor readiness");
        Check(!p.drillRoomReplayStarted && p.drillRoomReplayCut == 0 && p.drillRoomReplayCursor == 0
            && p.drillRoomAcknowledgedCursor == 0 && p.drillRoomRetryAt == 0, "replay cursor");
        Check(p.lastPeerStamp == 0 && p.lastSentStamp == 0 && p.rttMs == -1 && p.lastRttSampleAt == 0
            && p.nextPingAt == 0 && p.rttEchoMisses == 0, "rtt");
    }
    void Retained(Peer p) {
        Guid id = p.participantId; int s = p.assignedSlot, value;
        Check(participants[id] == p && hitHistories[p].highest == 15 && playerVitals.Contains(s)
            && statsSlotOwners.Contains(s) && statsTable.Contains(s) && statsLastSentRevision.Contains(id), "retained owner");
        Check(dropReceiptWindows[id].TryGet(7,out value) && value == 44 && p.lastDropOperation == 7
            && pickupOutcomes[1].beneficiaries.Contains(id) && pickupOutcomes[1].acknowledged.Contains(id), "retained receipts");
        Check(coopLives[s].lifeRevision == 32 && rescueSequences[s] == 22 && curseBySlot.Contains(s)
            && finalReadyVitals.Contains(s) && runStats.Contains(s), "retained slot");
    }
    void Released(Peer p) {
        Guid id = p.participantId; int s = p.assignedSlot;
        Check(peerSeatsReleased == 1 && steamReleases == 1 && !participants.ContainsKey(id) && !ParticipantSlotReserved(s)
            && !remotePlayers.ContainsKey(s) && !hitHistories.ContainsKey(p), "release once");
        Check(!dropReceiptWindows.ContainsKey(id) && p.lastDropOperation == 0 && !pickupOutcomeCapacityBlocked
            && !pickupOutcomes[1].beneficiaries.Contains(id) && !pickupOutcomes[1].acknowledged.Contains(id), "forget receipts");
        Check(!playerVitals.Contains(s) && !statsSlotOwners.Contains(s) && !statsTable.Contains(s)
            && !statsLastSentRevision.Contains(id) && !curseBySlot.Contains(s) && !finalReadyVitals.Contains(s)
            && !rescueSequences.ContainsKey(s) && runStats.Contains(s), "forget slot, not history");
        Check(coopLives[s].lifeRevision == 33 && coopLives[s].identity == Guid.Empty, "revision fence");
    }
    static void Timeout() {
        var h = new Stage556();
        var a = h.Seat(1); var b = h.Seat(2);
        a.lastRx = 7.75f; a.hostResumeRequired = true; h.TickPeerMaintenance(.25f);
        h.Retired(a, a.handle); h.Retained(a); h.Retained(b);
        Check(h.ParticipantSlotReserved(1) && !h.remotePlayers.ContainsKey(1) && h.steamReleases == 0
            && h.peerSeatsReleased == 0 && h.activeTransport.reason == DisconnectReason.Timeout, "run timeout reserves");
        Check(h.deferredHostHitCount == 1 && h.deferredHostHitQueues[0].connection == b && h.hitHistories[b].queued.Count == 1
            && h.peers[b.handle] == b && h.remotePlayers.ContainsKey(2) && b.loadedFloor == 3 && b.originBinding != 0
            && h.deferred.Contains(b.handle) && h.blankWork.Contains(b) && h.environment.Contains(b), "other peer intact");
        h.HandlePeerLeaveRequest(a.handle);
        Check(h.peerSeatsReleased == 0 && !h.ReleaseAbsentHostSeat(2), "old route cannot release, live seat cannot be evicted");
        h.reconnectWait.Slot = 1;
        Check(h.ReleaseAbsentHostSeat(1) && h.reconnectWait.Slot == 0 && !h.ReleaseAbsentHostSeat(1), "absent-seat release");
        h.Released(a); h.Retained(b);
    }
    static void Leave() {
        var h = new Stage556();
        var a = h.Seat(1); var b = h.Seat(2);
        h.HandlePeerLeaveRequest(a.handle); h.HandlePeerLeaveRequest(a.handle);
        h.Retired(a, a.handle); h.Released(a); h.Retained(b);
        Check(h.activeTransport.closed == 1 && h.activeTransport.reason == DisconnectReason.LocalClose
            && h.deferredHostHitCount == 1 && h.deferredHostHitQueues[0].connection == b, "explicit leave");
        var next = h.Seat(1);
        Check(h.ParticipantForSlot(1) == next.participantId && next.participantId != a.participantId, "seat reusable");
    }
    static void Lobby() {
        Time.unscaledTime = 100;
        var h = new Stage556 { lobbyEpoch=1 }; h.SeedSessionAuthority(started:false);
        var a = h.Seat(1); var handle = a.handle;
        a.lastRx = 7.75f; h.TickPeerMaintenance(.25f);
        h.Retired(a, handle); h.Retained(a);
        Check(!a.handle.IsValid && h.lobbyHolds[1] == 130f && h.lobbyHoldMask == 2 && h.steamReleases == 0, "30s lobby hold");
        Time.unscaledTime = 129.9f; h.UpdateLobbyHolds();
        Check(h.participants.ContainsKey(a.participantId) && h.steamReleases == 0, "hold before deadline");
        Time.unscaledTime = 130f; h.UpdateLobbyHolds();
        Check(h.lobbyHolds.Count == 0 && h.steamReleases == 1 && h.participants.Count == 0, "hold expires");
        h = new Stage556 { lobbyEpoch=1 }; h.SeedSessionAuthority(started:false); a = h.Seat(1);
        h.RemoveLobbyMember(1, Guid.NewGuid());
        Check(h.peers.Count == 1 && h.removalQueued == 0, "identity mismatch");
        h.RemoveLobbyMember(1, a.participantId);
        h.Retired(a, a.handle); h.Released(a);
        Check(h.removalQueued == 1 && h.activeTransport.closed == 0 && h.lobbyHolds.Count == 0, "kick retains only acknowledgement route");
        h = new Stage556(); h.SeedSessionAuthority(started:false); a = h.Seat(1);
        var history = h.hitHistories[a]; a.lastRx = 7.75f; h.TickPeerMaintenance(.25f);
        Check(h.participants.Count == 0 && h.steamReleases == 1 && history.queued.Count == 0
            && !h.hitHistories.ContainsKey(a) && h.peerSeatsReleased == 0, "unheld pre-lobby route");
    }
    static void Client() {
        var c = new Stage556 { IsClient=true, localMidRunGhostWaiting=true, hasRosterRevision=true };
        c.SeedSessionAuthority(host:false, slot:1);
        var host = c.Seat(0); c.coopSignals.Add(2); host.lastRx = 7.75f;
        c.TickPeerMaintenance(.25f);
        c.Retired(host, host.handle);
        Check(c.mySlot == 0 && c.steamTimeouts == 1 && !c.hasRosterRevision && c.localMidRunGhostWaiting
            && c.coopSignals.Count == 0 && c.remotePlayers.Count == 0 && c.peerSeatsReleased == 0, "client reconnect");
    }
    static void HotPaths() {
        var h = new Stage556(); var a = h.Seat(1);
        h.rescueChannels[0] = new RescueChannel { target=2 }; h.rescueChannels[1] = new RescueChannel { target=3 };
        h.rescueChannels[2] = new RescueChannel { target=1 }; h.rescueChannels[3] = new RescueChannel { target=2 };
        h.localRescueTarget = 2; h.RemoveRemotePlayer(2);
        Check(h.localRescueTarget == -1 && h.rescueChannels.Count == 1 && h.rescueChannels[1].target == 3, "cancel only matching channels");
        for (int i=0; i<256; ++i) { h.TickPeerMaintenance(.0001f); h.RemoveRemotePlayer(2); }
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<8192; ++i) h.TickPeerMaintenance(.0001f);
        long middle = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<8192; ++i) h.RemoveRemotePlayer(2);
        long end = GC.GetAllocatedBytesForCurrentThread();
        Console.WriteLine("ALLOC iterations=8192 healthyMaintenance={0} absentSlot={1} bytes", middle-start, end-middle);
        Check(middle == start && a.lastRx > .8f && a.lastRx < 1f, "healthy maintenance allocation");
        Check(end == middle && h.rescueChannels.Count == 1, "absent-slot allocation");
    }
    public static void Run() {
        Group("floor", Floor); Group("session", Session); Group("timeout", Timeout); Group("leave", Leave);
        Group("session StopCoroutine/Dispose", SessionFailure);
        Group("lobby", Lobby); Group("client", Client); Group("hot", HotPaths);
        Console.WriteLine("STAGE5_5_6 checks=" + checks + " failures=0; C#5 in-memory; native=false");
    }
}
'@
# Keep unobserved native presentation and transport endpoints explicit and inert.
$seams = @(
    foreach ($name in ('ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery ReleaseDrillRoomsOnDisconnect ClearBossAssemblies ' +
        'ClearPastScene ClearPingSnapshot ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ' +
        'ClearRoomChallengePlaceables ClearAuthoredAudioPlayback EndPersonalBook HandoffPersonalPause ClearGhosts ResetMapTeleportPending ' +
        'EndClientBossIntro ClearClientDisconnectExtras ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation ' +
        'ClearPendingEnemyHits').Split(' ')) { "void $name() {}" }
    foreach ($name in ('ClearCompanionPetSlot ClearPlayerBurnBurstSlot ClearPlayerCosmicSlot ClearCompatPersistentVisualSlot ' +
        'ClearPlayerBattleStandardSlot ClearPlayerRageFaceSlot ClearPlayerJetpackSlot ClearGunLightSlot ClearTalkingGunSlot ' +
        'ClearBlackHolePresentationSlot ClearInstantSingleVisualSlot ClearCompatProjectileImpactVfxSlot ClearCompatAttachedVfxSlot ' +
        'ClearCompatWorldPointVfxSlot CleanupSlotFromAllMineCarts ClearPlayerCigaretteSlot ClearPlayerDownwellAfterImageSlot ' +
        'ClearSlotVitalsEquipment RemoveBelloParticipant RemoveDoctorParticipant ReleaseGhostCorpse ReleaseMinimapMarker InvalidatePingSlot ' +
        'RemoveRemoteTarget ReleasePresentation DestroyShadowPeer RetirePlayerCheeseGhost RetirePlayerCardboardGhost ReleaseGhostMinimapForSlot'
    ).Split(' ')) { "void $name(int slot) {}" }
) -join [Environment]::NewLine
$projected = $product.Code + [Environment]::NewLine + $authority.Members
$code = $fixture.Replace('/* PRODUCT */',$projected).Replace('/* PEER */',$peer.Code).Replace('/* SEAMS */',$seams) +
    [Environment]::NewLine + $authority.Core
Add-Type -TypeDefinition $code -CompilerOptions ($product.CompilerOptions + '/nowarn:0649,0414,0169')
[Stage556]::Run()
