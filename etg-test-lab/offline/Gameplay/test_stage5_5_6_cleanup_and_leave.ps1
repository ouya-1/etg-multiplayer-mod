#requires -Version 7.0
# #2450 / #2451. Run in a fresh pwsh. In-memory C# 5 slices; no game, transport or disk output.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../support/t3/Life/Sources.ps1')
$authority = Get-LifeAuthority
$files = 'Lifecycle BossRevival HeroSacrifice Session Mod ModNetworkHeartbeat ModSendCoalesce ModProtocolIngress Transport Identity Combat Pickups FoyerLobby HostContinuation DifficultyRewards SessionAuthorityAccess NativeEnemyObstacles ChallengeRoomTransport CoopLifeReplicationCore CoopProtectionManager CoopRecoveryInteractionCore RosterAnnouncementLedgerCore FoyerLobbyMembershipCore LobbyReadinessCore PickupOutcomeCapacityGateCore SessionAdmissionTransitionsCore GhostEquipment GhostForm GhostDamage GhostShots Clone Vitals CoinAttract MidRunJoin RecoveryCompletion'
$files += ' IngressAdapter World Profiler WorkScheduler LordOfTheJammed'
$index = New-TestInputIndex -SourceFiles @(foreach ($file in $files.Split(' ')) {
    Get-LifePath $file
})
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$fields = @(
    'LifePhaseAlive LifePhaseDowned LifePhaseReviving LifePhaseCancelled LifePhaseReviveCommitted LifePhaseRecovering'
    'LifeReasonNone LifeReasonFloorLoad LifeReasonRescuerLost LifeProfileNone LifeProfileDowned LifeProfileReviving LifeProfileRecovering'
    'coopLives rescueChannels rescueSequences coopLifeReplication receivedCoopLifeRevision hasCoopLifeRevision'
    'coopRecoveryInteraction rescueSendTimer localLifeState connectionState localRecoveryVitals ghostShotReceiveSequence midRunGhostWait'
    'coopProtection wipeHoldSeconds gameOverRequested victorySettlementGate cloneFloorPreparation teamCloneWaitSlot'
    'bossRevivalInvocation bossNativeRevival bossRevivalAborted'
    'bossMetaRewardDedup MaxPeers PeerTimeout FloorLoadPeerTimeout peers participants remotePlayers sendFlow'
    'peerSeatsReleased peerLeaveRequests heartbeatIdentity coinAttractSnapshot sessionAdmission'
    'curseBySlot curseRevision curseSlotsScratch lotjState'
    'catalogSendCursor workGovernor'
    'hitHistories deferredHostHitQueues deferredHostHitCount deferredHostHitCursor rosterAnnouncements'
    'DropReceiptWindowSize dropReceiptWindows pickupOutcomes pickupOutcomeCapacityGate LobbyReconnectHoldSeconds'
    'lobbyHolds lobbyHoldMask lobbyHoldSeconds lobbyMembership lobbyReadiness lobbyNames lobbyReturning lobbyRemovedIdentities lobbyRemovedSteamIds'
    'foyerLobbyEvents lobbyBroadcastAt lobbyCountdownAt lobbyAcknowledgedRequests MsgLobbyState lobbyStartId lobbyConfigRevision lobbySteamOriginMask'
) -split ' '
$methods = @(
    'RunCleanupStepIsolated RunSlotCleanupIsolated ClearTransientRevivals ClearClientLinkEffects ClearClientLinkPresentation ClearRetiredSlotVisuals PrepareCoopFloorLoad ResetCoopSession ClearBossRevival ResetBossMetaRewardDedup SetLifePhase LifeIsDown GetCoopLife'
    'SetLocalDowned SetLocalLifePhase SetLocalRecoveryStart SetLocalAliveAndClearRecoveryStart CancelRescueChannel PublishRescueCancellation'
    'TickPeerMaintenance EffectivePeerTimeout RemovePeerAndRetire DiscardConnectionWork DiscardHostHitQueue RetireCatalogTransfer RemoveRemotePlayer'
    'DropConnection CloseHostPeer HandlePeerLeaveRequest ReleaseDepartedSeat ParticipantSlotReserved ParticipantForSlot'
    'CoopSlotConnected NotePlayerCurse AverageCurse LordOfTheJammedMeanCurse'
    'TryHoldLobbySeat UpdateLobbyHolds ReleaseLobbyHold ClearLobbyHoldAndResend PublishLobbyHoldChange FindKickTarget RemoveLobbyMember FindAbsentHostSeat ReleaseAbsentHostSeat'
    'NoteLobbyEvent ResetLobbyReadiness SendLobbyState SendLobbyStateTo CopyFoyerLobbyWire'
) -split ' '
$product = New-TestProjection -Index $index -MemberIds @(
    foreach ($p in 'localRescueSequence','localDownAnchor','coopProtectedPlayer','coopProtectedPlayerId','victorySettlementRequested','bossRevival','pendingTransportRecovery','lobbyMembers','lobbyEpoch','lobbyRevision','lobbyReady','lobbyFoyerMask','lobbyStage','localMidRunGhostWaiting','localCloneWaiting','clonePreparationPending','teamCloneSlot','localGhostSpeed') { "P:$owner.$p" }
    "M:$owner.WriteFoyerLobbyWire(System.Byte[],System.Int32,System.UInt32)"
    "T:$owner.LordOfTheJammedState", "T:$owner.PendingLotJPulse", "T:$owner.KickTarget"
    foreach ($nested in 'FoyerLobbyWireBits','CoopLife','RescueChannel','HitHistory','DeferredHostHitQueue','PickupOutcome','DropReceiptWindow','SharedKeyChimeClaim','BossRevivalInvocationCore','VictorySettlementRequestGateCore','CloneFloorPreparationCore','TeamCloneWaitSlotCore','CoinAttractSnapshotFrameCore') {
        "T:$owner.$nested"
    }
    "P:$owner.localDowned", "P:$owner.localLifePhase", "P:$owner.localRecoveryStart"
    foreach ($field in $fields) { "F:$owner.$field" }
    foreach ($method in $methods) { (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $method).Id }
)
$peerFields = @(
    'handle participantId incarnationId admissionAttempt assignedSlot contentVerified hasIdentity charIdentity lastRx originBinding recoveryRequired'
    'lastSentStamp lastPeerStamp rttMs lastRttSampleAt nextPingAt rttEchoMisses loadedFloor floorReplayedFloor hostResumeRequired'
    'drillRoomReplayCursor drillRoomAcknowledgedCursor drillRoomRetryAt drillRoomReplayCut drillRoomReplayStarted'
    'layoutFloor layoutHash layoutJudgedFloor genAuthoritySend transportRecoveryPending blankLedger environmentLedger environmentInFlight lastDropOperation'
) -split ' '
$peer = New-TestProjection -Index $index -MemberIds @(foreach ($field in $peerFields) { "F:$owner.Peer.$field" })

# Keep unobserved native presentation and transport endpoints explicit and inert.
$seams = @(
    'void ClearClientDisconnectExtras(string phase) {}'
    'void CloseCoopChat() {}'
    foreach ($name in ('ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery ReleaseDrillRoomsOnDisconnect ClearBossAssemblies ' +
        'ClearPastScene ClearPingSnapshot ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ' +
        'ClearRoomChallengePlaceables ClearAuthoredAudioPlayback EndPersonalBook HandoffPersonalPause ClearGhosts ResetMapTeleportPending ' +
        'EndClientBossIntro ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation ' +
        'ClearPendingEnemyHits').Split(' ')) { "void $name() {}" }
    foreach ($name in ('ClearCompanionPetSlot ClearPlayerBurnBurstSlot ClearPlayerCosmicSlot ClearCompatPersistentVisualSlot ' +
        'ClearPlayerBattleStandardSlot ClearPlayerRageFaceSlot ClearPlayerJetpackSlot ClearGunLightSlot ClearTalkingGunSlot ' +
        'ClearBlackHolePresentationSlot ClearInstantSingleVisualSlot ClearCompatProjectileImpactVfxSlot ClearCompatAttachedVfxSlot ' +
        'ClearCompatWorldPointVfxSlot CleanupSlotFromAllMineCarts ClearPlayerCigaretteSlot ClearPlayerDownwellAfterImageSlot'
    ).Split(' ')) { "void $name(int slot) { if (slotStep != null) slotStep(`"$name`", slot); }" }
    foreach ($name in ('ClearSlotVitalsEquipment ReleasePersonalLootSlot RemoveBelloParticipant RemoveDoctorParticipant ReleaseGhostCorpse ReleaseMinimapMarker InvalidatePingSlot ' +
        'RemoveRemoteTarget ReleasePresentation DestroyShadowPeer RetirePlayerCheeseGhost RetirePlayerCardboardGhost ReleaseGhostMinimapForSlot'
    ).Split(' ')) { "void $name(int slot) {}" }
) -join [Environment]::NewLine
# Bind the actual owners and host forwarders; native endpoints remain explicit seams.
function Slice-CoopMembers($type, [string]$members) {
    $ids = foreach ($spec in $members.Split(' ')) {
        $kind,$name = $spec.Split(':',2)
        "$($kind):$type.$name"
    }
    (New-TestProjection -Index $index -MemberIds $ids).Code
}
$hostCores = @(
    'internal struct ParticipantIdentityPort {'
    Slice-CoopMembers "$owner.ParticipantIdentityPort" 'F:owner M:#ctor(EtgMultiplayer.EtgMultiplayerPlugin) P:sessionStarted P:IsClient P:mySlot P:participantId P:participants P:remotePlayers M:ClearLobbyHoldAndResend(System.Int32)'
    '}'
    foreach ($core in 'CoopLifeReplicationCore','CoopRecoveryInteractionCore','RosterAnnouncementLedgerCore','FoyerLobbyMembershipCore','SessionAdmissionTransitionsCore','PickupOutcomeCapacityGateCore') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$core").Source
    }
    'private sealed class CoopProtectionManager {'
    Slice-CoopMembers 'EtgMultiplayer.CoopProtectionManager' 'F:coopProtectedPlayer F:coopProtectedPlayerId P:Player P:PlayerId M:ClearIdentity'
    '} private sealed class LocalRecoveryVitalsCore {'
    Slice-CoopMembers "$owner.LocalRecoveryVitalsCore" 'F:localGhostSpeed P:GhostSpeed M:ClearGhostSpeed'
    '} private sealed class MidRunGhostWaitFlagCore {'
    Slice-CoopMembers "$owner.MidRunGhostWaitFlagCore" 'F:Flow P:Waiting M:BeginHostDirectedWait M:EndWait'
    '} private sealed class HeartbeatIdentityAnnouncementCore {'
    Slice-CoopMembers "$owner.HeartbeatIdentityAnnouncementCore" 'F:lastSentIdentity M:TryGetForReplay(System.Byte@)'
    '} private sealed class LobbyReadinessCore {'
    Slice-CoopMembers 'EtgMultiplayer.LobbyReadinessCore' 'F:lobbyStage F:lobbyReadyPending P:Stage P:Ready P:FoyerMask M:LeaveFoyer(System.Int32) M:RetainMembers(System.Byte) M:InvalidateReadiness M:ApplyReadyVote(System.Byte,System.Boolean) M:EnterFoyer(System.Byte)'
    '} private static class SendCoalesceFlow { internal sealed class State {'
    Slice-CoopMembers 'EtgMultiplayer.SendCoalesceFlow.State' 'F:pendingTransportRecovery F:broadcastSends M:#ctor(System.Int32)'
    '} }'
) -join [Environment]::NewLine
$outer = @(
    (New-TestProjection -Index $index -MemberIds 'T:EtgMultiplayer.CoopRevivalKind','T:EtgMultiplayer.PeerHandle','T:EtgMultiplayer.DisconnectReason','T:EtgMultiplayer.FrameWorkGovernor').Code
    'internal static class GhostShotReplication { internal sealed class GhostShotReceiveSequenceCore {'
    Slice-CoopMembers 'EtgMultiplayer.GhostShotReplication.GhostShotReceiveSequenceCore' 'F:receivedGhostShotSequence P:Current M:ResetForNewRun'
    '} }'
    'internal static class ParticipantIdentityFlow {'
    Slice-CoopMembers 'EtgMultiplayer.ParticipantIdentityFlow' 'M:ParticipantSlotReserved(EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort,System.Int32) M:ParticipantForSlot(EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort,System.Int32)'
    '} internal sealed class MidRunJoinFlow {'
    Slice-CoopMembers 'EtgMultiplayer.MidRunJoinFlow' 'F:localMidRunGhostWaiting P:Waiting M:BeginHostDirectedWait M:EndWait'
    '}'
) -join [Environment]::NewLine

$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Text;
using EtgMultiplayer;

using Stage556 = EtgMultiplayer.EtgMultiplayerPlugin;
using GhostShotReceiveSequenceCore = EtgMultiplayer.GhostShotReplication.GhostShotReceiveSequenceCore;
namespace EtgMultiplayer {
/* OWNERS */
public sealed class EtgMultiplayerPlugin
{
    /* PRODUCT */
    internal sealed class Peer { /* PEER */ }

    // Native, rendering and network dependencies are seams. Observe the cleanup calls, not Unity outcomes.
    internal struct Vector2 { public float x; public static Vector2 zero; }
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
    // Local stand-in for the Site7 storage-ACKed inbox at the disconnect boundary.
    readonly Queue<byte[]> authoredAudioInbox = new Queue<byte[]>();
    bool IsClient, settlement;
    int floorWork, restored, healed, pastQueue, ghostIcons;
    class SteamSocketSend {}
    IEnumerator RunBossRevival(PlayerController player) { return new Routine(); }
    uint receivedGhostShotSequence { get { return ghostShotReceiveSequence.Current; } }
    class Signals : HashSet<int> { public void ClearFloor() { Clear(); } }
    Signals coopSignals = new Signals();
    HashSet<int> ghostExploredRooms = new HashSet<int>();
    const int AllFloorWork = (1 << 12) - 1;
    sealed class Routine : IEnumerator, IDisposable {
        public Exception stopError, disposeError;
        public object Current { get { return null; } }
        public bool MoveNext() { return false; }
        public void Reset() {}
        public void Dispose() { if (disposeError != null) throw disposeError; }
    }
    bool metaClearedBeforeClone, prefixInOrderAtStop;
    void StopCoroutine(IEnumerator routine) {
        prefixInOrderAtStop = metaClearedBeforeClone && cloneCancels == 1 && pastQueue == 0;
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
    void CancelLocalClone() {
        metaClearedBeforeClone = bossMetaRewardDedup.Count == 0 && pastQueue == 1;
        cloneCancels++;
    }
    void ResetSettlement() { settlement = false; }
    void RestoreCoopPlayer(bool heal) {
        restored++; if (heal) healed++;
        coopProtection.ClearIdentity(); SetLocalDowned(false);
    }
    void RestoreCoopPlayerNative(PlayerController p, bool heal, bool own, bool prevent, bool collisions, Color c, Action validate) {
        p.IsGhost = false; restored++; if (heal) healed++;
    }

    // Hit history, pending hit queues and pickup receipt windows are actual product types.
    struct DeferredHostHit {}
    class PickupState {}
    class PickupObject {}
    internal class GenAuthoritySendState {}
    internal class TransactionLedger : HashSet<int> {}
    internal class EnvironmentTransactionLedger : HashSet<int> {}
    static class WireProtocol { public static uint OriginKey(uint b) { return b; } /*WIRE_MAX_PEERS*/ }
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
    Action<string, int> slotStep;
    string cleanupFailure;
    void LogBoth(string text) {
        if (text.StartsWith("Cleanup failed phase=", StringComparison.Ordinal)) {
            cleanupFailure = text;
            if (slotStep != null) throw new InvalidOperationException("slot logger failed");
            Console.WriteLine(text);
        }
    }
    void TickLobbyRemovals() {}
    void FlushRelayedPlayerPoseBatches() {}
    bool TickRemoteLeave() { return false; }
    bool leavingSession, hostFloorLoading, pendingStartSeen, personalPauseActive;
    float followLoadTimer = -1;
    object clientLoadingFloor, gunSoulReset;
    Guid admissionAttemptId, wireSessionId, participantId = Guid.NewGuid();
    int heroSacrificeSlot = -1;
    byte[] BuildSlotAssignment(Peer p) { return null; }
    byte[] BuildIdentityPacket(int slot, byte character, Guid id) { return null; }
    byte[] targetedLobbyState;
    void SendTo(byte[] packet, PeerHandle h) { if (packet != null && packet[4] == MsgLobbyState) targetedLobbyState = packet; }
    void BroadcastRoster() {}
    readonly List<byte[]> lobbyBroadcasts = new List<byte[]>();
    void BroadcastPacket(byte[] packet) {
        if (packet != null && packet[4] == MsgLobbyState) lobbyBroadcasts.Add(packet);
    }
    void BroadcastSessionState() {}
    bool LocalFoyerReady() { return true; }
    bool IsSteamPeerHandle(PeerHandle h) { return false; }
    string DisplayName(int slot) { return "P" + (slot + 1); }
    string SteamIdOfPeer(PeerHandle h) { return ""; }
    string MenuText(string en, string zh) { return en; }
    void QueueLobbyRemoval(Guid id, Guid attempt, PeerHandle h, int slot, bool done) { removalQueued++; }
    // Capture the actual lobby packet at the transport seam; unrelated engine/format fields stay inert.
    const byte ProtocolRevision = 255, lobbyRules = 0;
    const string localPlayerName = "";
    bool SteamHasLobby;
    object lobbyDifficulty;
    static class DifficultyRulesWire { public static void Write(byte[] p, int offset, object rules) {} }
    struct Vector3 { public static Vector3 zero; }
    static class Mathf {
        public static float Round(float x) { return (float)Math.Round(x); }
        public static int CeilToInt(float x) { return (int)Math.Ceiling(x); }
        public static int Clamp(int x, int min, int max) { return Math.Min(max, Math.Max(min, x)); }
    }
    static class SteamRoomText { public static string Clean(string name, int limit) { return name; } }
    void WritePacketHeader(byte[] p, byte type, int slot, Vector3 pos, int a, int b, int c) { p[4] = type; }
    byte ConnectedLobbySteamOriginMask() { return 0; }
    void ResetFoyerRushEntry() {}
    void SetSteamRoomJoinable(bool open, string reason) {}
    byte ConnectedLobbyMembers() { return 1; }
    class Wait { public int Slot; public void Clear(Stage556 host) { Slot = 0; } }
    Wait reconnectWait = new Wait();

    HashSet<int> playerVitals = new HashSet<int>(), statsSlotOwners = new HashSet<int>(), statsTable = new HashSet<int>();
    HashSet<int> finalReadyVitals = new HashSet<int>(), runStats = new HashSet<int>();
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
    void ClearRemotePlayers() { remotePlayers.Clear(); }
    void HandleSteamClientPeerTimeout() { steamTimeouts++; }
    void ResetMidRunJoinState(bool preserveLocalGhostWait) { if (!preserveLocalGhostWait) midRunGhostWait.EndWait(); }
    void RetireRemoteIdentity(int slot, Peer p) {}
    void RetirePlayerShotPeer(Peer p) {}
    void ReleaseLocalCartRole(PlayerController p) {}
    void RetireActiveItemAnswersForRebind(int slot, Guid id) {}
    void ResetHeartStorageSlot(byte slot) {}
    /* SEAMS */

    static System.Reflection.FieldInfo StateField(object owner, string name) { return owner.GetType().GetField(name,System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); }
    static T Read<T>(object owner, string name) { return (T)StateField(owner,name).GetValue(owner); }
    static void Seed(object owner, string name, object value) { StateField(owner,name).SetValue(owner,value); }
    static int checks, failures;
    static void Check(bool ok, string name) {
        checks++;
        if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
    }
    static void Group(string name, Action run) {
        int before = checks, failedBefore = failures;
        try { run(); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error); }
        Console.WriteLine((failures == failedBefore ? "PASS " : "FAIL ") + name + " checks=" + (checks-before) + " failures=" + (failures-failedBefore));
    }
    EtgMultiplayerPlugin() {
        SeedSessionAuthority(started:true, host:true, hostFloor:3); Seed(rosterAnnouncements, "peerAnnounceTimer", 20f);
        pickupOutcomes[1] = new PickupOutcome(); pickupOutcomeCapacityGate.RememberFailedReclaim();
    }
    CoopLife DirtyFloor() {
        bossRevivalInvocation.BindAndCreateRoutine(this, new PlayerController());
        floorWork = AllFloorWork; coopSignals.Add(1); ghostExploredRooms.Add(1);
        coopLifeReplication.AnchorDownedPlayerAt(new Vector2 { x=1 }); coopLifeReplication.RestartBroadcastInterval();
        Seed(localRecoveryVitals, "localGhostSpeed", 1f); wipeHoldSeconds = 1f;
        SetLocalRecoveryStart(1);
        coopRecoveryInteraction.TryBeginRescuePulse(1); rescueChannels[0] = new RescueChannel { target=1 };
        rescueSequences[0] = 23; coopLifeReplication.ResumeRescueSequence(33); rescueSendTimer = .05f;
        for (int i=0; i<40; i++) coopLifeReplication.NextPacketRevision(); receivedCoopLifeRevision = 37; hasCoopLifeRevision = true;
        Seed(ghostShotReceiveSequence, "receivedGhostShotSequence", 51u); cloneFloorPreparation.RecordSelection(3,2); teamCloneWaitSlot.SelectWaitingSlot(1);
        gameOverRequested = settlement = true; victorySettlementGate.TryRequest(); coopLifeReplication.BeginSettlementKneel();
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
        Check(localDownAnchor.x == 0 && localGhostSpeed == 0 && wipeHoldSeconds == 0 && Read<float>(coopLifeReplication, "coopLifeSendTimer") == 0, "timers");
        Check(rescueChannels.Count == 0 && Read<int>(coopRecoveryInteraction, "localRescueTarget") == -1 && localRecoveryStart == 0, "rescue");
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
        Check(Read<uint>(h.coopLifeReplication, "coopLifeRevision") == 40 && h.receivedCoopLifeRevision == 37 && h.hasCoopLifeRevision
            && h.rescueSequences[0] == 23 && h.localRescueSequence == 33 && h.receivedGhostShotSequence == 51, "retain watermarks");
        Check(h.bossMetaRewardDedup.Contains("boss") && h.settlement && h.gameOverRequested && h.victorySettlementRequested
            && h.coopLifeReplication.WipeDeathAnimationSuppressed && h.pastQueue == 1 && h.ghostIcons == 1 && h.cloneFloorPreparation.HasPreparedFloor(3)
            && h.cloneCancels == 0 && h.cloneFloorPreparation.OwnsCloneSlot(2) && h.teamCloneSlot == 2, "no session-only cleanup");
        h.PrepareCoopFloorLoad(4);
        Check(l.lifeRevision == 11 && h.restored == 0, "second load is not a new revival");
        var c = new Stage556 { IsClient=true }; c.midRunGhostWait.BeginHostDirectedWait();
        c.SetLocalDowned(true);
        c.SeedSessionAuthority(host:false);
        l = c.DirtyFloor();
        c.PrepareCoopFloorLoad(4);
        Check(l.lifeRevision == 10 && l.downed && l.revivedDeaths == 1 && l.revival == CoopRevivalKind.Ordinary, "no client authority");
        Check(!c.localMidRunGhostWaiting && !c.localDowned && c.restored == 1 && c.healed == 0, "wait ends without healing");
    }
    static void Session() {
        var h = new Stage556(); h.midRunGhostWait.BeginHostDirectedWait();
        h.teamCloneWaitSlot.RequestLocalClone(); h.cloneFloorPreparation.BeginPending();
        Seed(h.coopProtection, "coopProtectedPlayer", new PlayerController()); Seed(h.coopProtection, "coopProtectedPlayerId", 2);
        h.SetLocalDowned(true); h.SetLocalLifePhase(LifePhaseDowned);
        var old = h.DirtyFloor();
        for (int i=0; i<2; ++i) {
            h.ResetCoopSession();
            h.CheckTransient();
            Check(h.coopLives.Count == 0 && h.rescueSequences.Count == 0 && Read<uint>(h.coopLifeReplication, "coopLifeRevision") == 0
                && h.receivedCoopLifeRevision == 0 && !h.hasCoopLifeRevision && h.localRescueSequence == 0
                && h.receivedGhostShotSequence == 0 && h.rescueSendTimer == 0, "run records");
            Check(!h.localMidRunGhostWaiting && h.coopProtectedPlayer == null && h.coopProtectedPlayerId == 0
                && !h.localDowned && h.localLifePhase == LifePhaseAlive, "body and wait state");
            Check(!h.localCloneWaiting && !h.clonePreparationPending && h.cloneFloorPreparation.HasPreparedFloor(-1)
                && h.teamCloneSlot == 0 && h.cloneFloorPreparation.OwnsCloneSlot(0), "clone reset");
            Check(!h.settlement && !h.gameOverRequested && !h.victorySettlementRequested && !h.coopLifeReplication.WipeDeathAnimationSuppressed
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
            bool logged = fault.StackTrace != null && h.cleanupFailure == "Cleanup failed phase=session-reset domain=ClearBossRevival: " + fault;
            Console.WriteLine("FAULT {0}: logged={1} propagated={2} detached={3} prefixInOrder={4} floorMask={5} lives={6} watermark={7} settlement={8}",
                fault.Message, logged, caught != null, h.bossRevival == null, h.prefixInOrderAtStop, h.floorWork, h.coopLives.Count, h.receivedGhostShotSequence, h.settlement);
            Check(caught == null && logged && h.bossRevival == null && !h.bossRevivalAborted && h.prefixInOrderAtStop,
                "contain and detach " + fault.Message + " after ordered session cleanup");
            Check(h.bossMetaRewardDedup.Count == 0 && h.cloneCancels == 1 && h.pastQueue == 0, "pre-floor session cleanup");
            Check(h.coopSignals.Count == 0 && h.floorWork == (stop ? 1 : 0)
                && h.coopLives.Count == 0 && old.lifeRevision == 10 && h.receivedGhostShotSequence == 0 && !h.settlement,
                "continue session cleanup after " + fault.Message);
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
        NotePlayerCurse(slot, 10); playerVitals.Add(slot); finalReadyVitals.Add(slot); rescueSequences[slot] = 22;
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
        Check(coopLives[s].lifeRevision == 32 && rescueSequences[s] == 22 && curseBySlot.ContainsKey(s)
            && finalReadyVitals.Contains(s) && runStats.Contains(s), "retained slot");
    }
    void Released(Peer p) {
        Guid id = p.participantId; int s = p.assignedSlot;
        Check(peerSeatsReleased == 1 && steamReleases == 1 && !participants.ContainsKey(id) && !ParticipantSlotReserved(s)
            && !remotePlayers.ContainsKey(s) && !hitHistories.ContainsKey(p), "release once");
        Check(!dropReceiptWindows.ContainsKey(id) && p.lastDropOperation == 0 && !pickupOutcomeCapacityGate.IsBlocked
            && !pickupOutcomes[1].beneficiaries.Contains(id) && !pickupOutcomes[1].acknowledged.Contains(id), "forget receipts");
        Check(!playerVitals.Contains(s) && !statsSlotOwners.Contains(s) && !statsTable.Contains(s)
            && !statsLastSentRevision.Contains(id) && !curseBySlot.ContainsKey(s) && !finalReadyVitals.Contains(s)
            && !rescueSequences.ContainsKey(s) && runStats.Contains(s), "forget slot, not history");
        Check(coopLives[s].lifeRevision == 33 && coopLives[s].identity == Guid.Empty, "revision fence");
    }
    static void RetainedCurse() {
        GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
        // Exercise each transition with a warm cache even if the other transition fails.
        foreach (bool primeBeforeTimeout in new[] { true, false }) {
            var h = new Stage556();
            var peer = h.Seat(1);
            h.Seat(2);
            h.NotePlayerCurse(0, 10);
            h.NotePlayerCurse(1, 4);
            if (primeBeforeTimeout)
                Check(h.LordOfTheJammedMeanCurse() == 8, "three active seats before timeout");
            peer.lastRx = 7.75f;
            h.TickPeerMaintenance(.25f);
            h.Retained(peer);
            h.NotePlayerCurse(0, 10);
            Check(h.AverageCurse() == 10 && h.LordOfTheJammedMeanCurse() == 10,
                "timed-out retained seat still lowers cached curse");

            // Same-process reattachment at the host slot cleanup boundary, after hello binds the peer.
            peer.lastRx = 0f;
            h.peers[peer.handle] = peer;
            h.RemoveRemotePlayer(peer.assignedSlot);
            h.NotePlayerCurse(1, 4);
            Check(h.AverageCurse() == 8 && h.LordOfTheJammedMeanCurse() == 8,
                "reattached retained seat missing from cached curse");
        }
        GameManager.Instance = null;
    }
    static void Timeout() {
        var h = new Stage556();
        var a = h.Seat(1); var b = h.Seat(2);
        const int bulk = FrameWorkGovernor.WorkClassBulk;
        h.catalogSendCursor[a.handle] = 16;
        h.catalogSendCursor[b.handle] = 32;
        h.workGovernor.NoteStreamWaiting(bulk, a.assignedSlot, 100);
        h.workGovernor.NoteStreamWaiting(bulk, b.assignedSlot, 125);
        a.lastRx = 7.75f; a.hostResumeRequired = true; h.TickPeerMaintenance(.25f);
        h.Retired(a, a.handle); h.Retained(a); h.Retained(b);
        Check(!h.catalogSendCursor.ContainsKey(a.handle) && h.workGovernor.StreamWaitMs(bulk, 1, 200) == 0,
            "retained seat cannot carry a retired catalog cursor or wait");
        int cursor;
        Check(h.catalogSendCursor.TryGetValue(b.handle, out cursor) && cursor == 32 && h.workGovernor.StreamWaitMs(bulk, 2, 200) == 75,
            "other connection retains its own catalog progress and priority");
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
        GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
        h.NotePlayerCurse(0, 10);
        h.NotePlayerCurse(1, 4);
        Check(h.LordOfTheJammedMeanCurse() == 8, "cached curse before leave");
        h.catalogSendCursor[a.handle] = 16;
        h.workGovernor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, a.assignedSlot, 100);
        h.HandlePeerLeaveRequest(a.handle); h.HandlePeerLeaveRequest(a.handle);
        h.Retired(a, a.handle); h.Released(a); h.Retained(b);
        h.NotePlayerCurse(0, 10);
        Check(h.AverageCurse() == 10 && h.LordOfTheJammedMeanCurse() == 10,
            "departed player still lowers cached curse below summon threshold");
        GameManager.Instance = null;
        Check(h.activeTransport.closed == 1 && h.activeTransport.reason == DisconnectReason.LocalClose
            && h.deferredHostHitCount == 1 && h.deferredHostHitQueues[0].connection == b, "explicit leave");
        var next = h.Seat(1);
        Check(next.handle.Equals(a.handle) && !h.catalogSendCursor.ContainsKey(next.handle)
            && h.workGovernor.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, next.assignedSlot, 200) == 0,
            "same handle and seat start without the previous occupant's catalog transfer");
        Check(h.ParticipantForSlot(1) == next.participantId && next.participantId != a.participantId, "seat reusable");
    }
    static void Lobby() {
        Time.unscaledTime = 100;
        var h = new Stage556(); h.lobbyMembership.BeginHostEpoch(1,0); h.SeedSessionAuthority(started:false);
        var a = h.Seat(1); var handle = a.handle;
        h.lobbyMembership.ReconcileMembers(3); h.lobbyReadiness.EnterFoyer(3);
        h.lobbyNames[1] = "guest"; h.DirtyLobbyReadiness();
        a.lastRx = 7.75f; h.TickPeerMaintenance(.25f);
        h.Retired(a, handle); h.Retained(a);
        Check(!a.handle.IsValid && h.lobbyHolds[1] == 130f && h.lobbyHoldMask == 2 && h.steamReleases == 0, "30s lobby hold");
        h.ExpectHoldSnapshot(1, 3, 3, 2, 30, 0, "P2 lost connection; seat held 30s");
        Time.unscaledTime = 129.9f; h.UpdateLobbyHolds();
        h.SendLobbyStateTo(handle);
        Check(h.lobbyBroadcasts.Count == 1 && h.targetedLobbyState[140] == 2 && h.targetedLobbyState[141] == 1
            && h.ParticipantForSlot(1) == a.participantId, "last fraction rounds up without an expiry event");
        h.DirtyLobbyReadiness();
        Check(h.participants.ContainsKey(a.participantId) && h.steamReleases == 0, "hold before deadline");
        Time.unscaledTime = 130f; h.UpdateLobbyHolds();
        Check(h.lobbyHolds.Count == 0 && h.steamReleases == 1 && h.participants.Count == 0, "hold expires");
        h.ExpectHoldSnapshot(2, 5, 1, 0, 0, 0, "P2 reconnect window expired");
        Check(h.lobbyFoyerMask == 1 && !h.lobbyNames.ContainsKey(1), "expiry releases foyer slot and name");
        h.UpdateLobbyHolds();
        Check(h.steamReleases == 1 && h.lobbyBroadcasts.Count == 2 && h.lobbyRevision == 5, "expiry fires only once");
        h = new Stage556(); h.lobbyMembership.BeginHostEpoch(1,0); h.SeedSessionAuthority(started:false); a = h.Seat(1);
        a.contentVerified = true; a.admissionAttempt = Guid.NewGuid();
        h.lobbyMembership.ReconcileMembers(3); h.lobbyReadiness.EnterFoyer(3); h.DirtyLobbyReadiness();
        var stale = h.FindKickTarget(1);
        stale.Identity = Guid.NewGuid();
        h.RemoveLobbyMember(stale);
        Check(h.peers.Count == 1 && h.removalQueued == 0, "identity mismatch");
        h.RemoveLobbyMember(h.FindKickTarget(1));
        h.Retired(a, a.handle); h.Released(a);
        Check(h.removalQueued == 1 && h.activeTransport.closed == 0 && h.lobbyHolds.Count == 0, "kick retains only acknowledgement route");
        Check(h.lobbyMembers == 1 && h.lobbyFoyerMask == 1 && (h.lobbyReady & 2) == 0, "removed guest no longer ready or present");
        h = new Stage556(); a = h.Seat(1); var other = h.Seat(2);
        a.contentVerified = true; a.admissionAttempt = Guid.NewGuid();
        h.reconnectWait.Slot = 1;
        var target = h.FindKickTarget(1);
        h.RemoveLobbyMember(target);
        h.Retired(a, a.handle); h.Released(a); h.Retained(other);
        Check(h.reconnectWait.Slot == 0 && h.lobbyRemovedIdentities.Contains(a.participantId), "kick releases wait and denies rejoin");
        var next = h.Seat(1);
        h.RemoveLobbyMember(target);
        Check(h.ParticipantForSlot(1) == next.participantId && h.peers[other.handle] == other && h.removalQueued == 1,
            "old confirmation cannot remove the new occupant or remaining guest");
        h = new Stage556(); h.SeedSessionAuthority(started:false); a = h.Seat(1);
        var history = h.hitHistories[a]; a.lastRx = 7.75f; h.TickPeerMaintenance(.25f);
        Check(h.participants.Count == 0 && h.steamReleases == 1 && history.queued.Count == 0
            && !h.hitHistories.ContainsKey(a) && h.peerSeatsReleased == 0, "unheld pre-lobby route");
    }
    void DirtyLobbyReadiness() {
        lobbyReadiness.ApplyReadyVote(2, true); lobbyAcknowledgedRequests[1] = 42;
    }
    void ExpectHoldSnapshot(int count, uint rev, byte members, byte mask, byte first, byte second, string message) {
        Check(lobbyBroadcasts.Count == count, "one immediate broadcast: " + message);
        byte[] p = lobbyBroadcasts[count - 1];
        Check(p.Length == 184 && p[6] == members && BitConverter.ToUInt32(p,12) == rev && lobbyRevision == rev
            && p[16] == 0 && p[17] == 0 && BitConverter.ToUInt32(p,128) == 0
            && p[140] == mask && p[141] == first && p[142] == second, "published post-reset wire state: " + message);
        Check(foyerLobbyEvents[foyerLobbyEvents.Count - 1] == message, "seat event: " + message);
    }
    static void LobbyReclaim() {
        Time.unscaledTime = 200;
        var h = new Stage556(); h.lobbyMembership.BeginHostEpoch(8,0); h.SeedSessionAuthority(started:false);
        h.lobbyMembership.ReconcileMembers(3); h.lobbyReadiness.EnterFoyer(3);
        var peer = h.Seat(1); Guid identity = peer.participantId;
        peer.lastRx = 7.75f; h.TickPeerMaintenance(.25f);
        Time.unscaledTime = 229.9f; h.UpdateLobbyHolds(); h.DirtyLobbyReadiness();
        Check(!h.ClearLobbyHoldAndResend(2) && !h.TryHoldLobbySeat(peer.handle, peer) && h.lobbyBroadcasts.Count == 1
            && h.lobbyRevision == 3 && h.lobbyReady == 2, "missing or duplicate hold leaves readiness and send count untouched");
        var returning = h.participants[identity];
        new ParticipantIdentityPort(h).ClearLobbyHoldAndResend(returning.assignedSlot);
        h.ExpectHoldSnapshot(2, 5, 3, 0, 0, 0, "P2 reconnected");
        Check(returning == peer && h.ParticipantForSlot(1) == identity && h.lobbyFoyerMask == 3
            && h.lobbyHolds.Count == 0 && h.steamReleases == 0, "same identity keeps original seat");
        Time.unscaledTime = 230; h.UpdateLobbyHolds();
        Check(!h.ClearLobbyHoldAndResend(1) && h.lobbyBroadcasts.Count == 2 && h.lobbyRevision == 5
            && h.participants.ContainsKey(identity), "reclaim cannot be published or expired twice");
    }
    static void LobbyMultipleExpiry() {
        Time.unscaledTime = 10;
        var h = new Stage556(); h.lobbyMembership.BeginHostEpoch(1,0); h.SeedSessionAuthority(started:false);
        h.lobbyMembership.ReconcileMembers(7);
        var a = h.Seat(1); var b = h.Seat(2);
        a.lastRx = b.lastRx = 7.75f; h.TickPeerMaintenance(.25f);
        Check(h.lobbyBroadcasts.Count == 2 && h.lobbyHoldMask == 6, "two independent reserves");
        Time.unscaledTime = 40; h.UpdateLobbyHolds();
        Check(h.lobbyBroadcasts.Count == 4 && h.steamReleases == 2 && h.participants.Count == 0, "two releases, two sends");
        byte[] first = h.lobbyBroadcasts[2], last = h.lobbyBroadcasts[3];
        Check((first[140] == 2 || first[140] == 4) && first[6] == (1 | first[140]) && last[140] == 0 && last[6] == 1
            && BitConverter.ToUInt32(first,12) == 7 && BitConverter.ToUInt32(last,12) == 9, "each expiry sends its own seat transition");
    }
    static void Client() {
        var c = new Stage556 { IsClient=true }; c.midRunGhostWait.BeginHostDirectedWait(); c.rosterAnnouncements.AcceptRoster();
        c.SeedSessionAuthority(host:false, slot:1);
        var host = c.Seat(0); c.coopSignals.Add(2); host.lastRx = 7.75f;
        c.TickPeerMaintenance(.25f);
        c.Retired(host, host.handle);
        Check(c.mySlot == 0 && c.steamTimeouts == 1 && !c.rosterAnnouncements.HasReceivedRoster && c.localMidRunGhostWaiting
            && c.coopSignals.Count == 0 && c.remotePlayers.Count == 0 && c.peerSeatsReleased == 0, "client reconnect");
    }
    static void EmptySlotFailure() {
        var expected = ("ClearPlayerCigaretteSlot ClearPlayerDownwellAfterImageSlot ClearPlayerBurnBurstSlot ClearPlayerCosmicSlot " +
            "ClearCompatPersistentVisualSlot ClearPlayerBattleStandardSlot ClearPlayerRageFaceSlot ClearPlayerJetpackSlot " +
            "ClearGunLightSlot ClearTalkingGunSlot ClearBlackHolePresentationSlot ClearInstantSingleVisualSlot " +
            "ClearCompatProjectileImpactVfxSlot ClearCompatAttachedVfxSlot ClearCompatWorldPointVfxSlot").Split(' ');
        foreach (bool client in new[] { false, true }) {
            var instance = new Stage556 { IsClient = client };
            int target = client ? 3 : 2;
            var order = new List<string>(expected);
            if (!client) order.Add("CleanupSlotFromAllMineCarts");
            order.Add("ClearCompanionPetSlot");
            foreach (string failure in order) {
                var trace = new List<string>();
                var fault = new InvalidOperationException(failure);
                instance.slotStep = (domain, seat) => {
                    trace.Add(seat == target ? domain : "wrong slot");
                    if (domain == failure) throw fault;
                };
                instance.RemoveRemotePlayer(target);
                Check(string.Join(" ", trace) == string.Join(" ", order), "empty-slot order after " + failure);
                Check(fault.StackTrace != null && instance.cleanupFailure == "Cleanup failed phase=remote-player domain=" + failure + ": " + fault,
                    "isolated empty-slot failure " + failure);
            }
        }
    }
    static void HotPaths() {
        var h = new Stage556(); var a = h.Seat(1);
        h.rescueChannels[0] = new RescueChannel { target=2 }; h.rescueChannels[1] = new RescueChannel { target=3 };
        h.rescueChannels[2] = new RescueChannel { target=1 }; h.rescueChannels[3] = new RescueChannel { target=2 };
        h.coopRecoveryInteraction.TryBeginRescuePulse(2); h.RemoveRemotePlayer(2);
        Check(Read<int>(h.coopRecoveryInteraction, "localRescueTarget") == -1 && h.rescueChannels.Count == 1 && h.rescueChannels[1].target == 3, "cancel only matching channels");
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
        Group("retained curse", RetainedCurse);
        Group("session StopCoroutine/Dispose", SessionFailure);
        Group("empty-slot isolation", EmptySlotFailure);
        Group("lobby", Lobby); Group("lobby reclaim", LobbyReclaim); Group("lobby multiple expiry", LobbyMultipleExpiry);
        Group("client", Client); Group("hot", HotPaths);
        Console.WriteLine("STAGE5_5_6 checks=" + checks + " failures=" + failures + "; C#5 in-memory; native=false");
        if (failures != 0) throw new Exception("Cleanup and leave contract failures: " + failures);
    }
}
}
'@
$projected = $product.Code + [Environment]::NewLine + $authority.Members + [Environment]::NewLine + $hostCores
$projected = Expand-SessionCleanup $projected ([IO.File]::ReadAllText((Get-LifePath Session)))
$code = $fixture.Replace('/* OWNERS */',$outer).Replace('/* PRODUCT */',$projected).Replace('/* PEER */',$peer.Code).Replace('/* SEAMS */',$seams) +
    [Environment]::NewLine + $authority.Core
$code += [Environment]::NewLine + [IO.File]::ReadAllText((Get-LifePath LocalLifeState))
$code += [Environment]::NewLine + [IO.File]::ReadAllText((Get-LifePath ConnectionStateCore))
$wireIndex = New-TestInputIndex -SourceFiles (Get-LifePath Protocol)
$code = $code.Replace('/*WIRE_MAX_PEERS*/',(Get-TestMember -Index $wireIndex -Id 'F:EtgMultiplayer.WireProtocol.MaxPeers').Source)
Add-Type -TypeDefinition $code -CompilerOptions ($product.CompilerOptions + '/nowarn:0649,0414,0169')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
