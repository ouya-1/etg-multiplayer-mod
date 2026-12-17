# Run with pwsh. Project actual cleanup methods in memory; no Unity/Steam runtime.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src/Session'
function ReadUnit($name) {
    Get-Content -Raw -LiteralPath (Join-Path $src "EtgMultiplayer$name.cs")
}
function Method($unit, $name) {
    $m = [regex]::Match($unit, "(?ms)^        private void $name\([^\r\n]*\)\r?\n        \{.*?^        \}")
    if (!$m.Success) { throw "Missing $name" }
    $m.Value
}
function Order($body, [string[]]$steps) {
    $pos = 0
    foreach ($step in $steps) {
        $i = $body.IndexOf($step, $pos, [StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out of order: $step" }
        $pos = $i + $step.Length
    }
}
$life = ReadUnit Lifecycle
$session = ReadUnit Session
$reconnect = ReadUnit Reconnect
$drop = Method $session DropConnection
$reset = Method $reconnect ResetCurrentClientForReconnect
$floor = Method $life PrepareCoopFloorLoad
$shared = 'ClearTransientRevivals','ClearClientLinkEffects','ClearClientLinkPresentation'
foreach ($body in @($drop,$reset)) {
    Order $body @('ClearTransientRevivals(cleanupPhase);','ClearClientLinkEffects(cleanupPhase);',
        'ResetMidRunJoinState(', 'ClearClientLinkPresentation(cleanupPhase);','sessionAuthority.ReleaseSlot();',
        '"ClearPendingEnemyHits"', 'hasRosterRevision = false;', 'connectionState.SetLinkWithError(LinkState.Connecting,')
    if ($body -match 'ClearPeerState\(|PrepareClientRecovery\(|ClearBossRevival\(|ResetMapTeleportPending\(') { throw 'Broad reset or duplicate cleanup' }
}
Order $drop @('cleanupPhase = "disconnect"', 'admissionAttemptId = Guid.NewGuid()', 'ClearHeroSacrifice();','CancelLocalClone();',
    'RemoveDoctorParticipant(slot);','ClearGhosts();','ClearRemotePlayers();','preserveLocalGhostWait: true',
    'connectionState.SetLinkWithError(LinkState.Connecting, "Host timed out; reconnecting.");','HandleSteamClientPeerTimeout();')
Order $reset @('cleanupPhase = "reconnect"','ClearHeroSacrifice();','CancelLocalClone();','admissionAttemptId = Guid.NewGuid()',
    'ClearClientInventoryPreparation();','peers.Clear();','RemoveRemotePlayer(slot);','ClearGhosts();',
    'localDowned && localMidRunGhostWaiting','connectionState.SetSinceLastRx(PeerTimeout);','helloTimer = 0f;',
    'connectionState.SetLinkWithError(LinkState.Connecting, "");','ProtectForRecovery();')
Order $floor @('ClearTransientRevivals(phase);','"rescueChannels"','if (!nextFloor.HasValue) return;',
    'if (IsClient || life.phase == LifePhaseAlive) continue;', 'life.revivedDeaths = life.deaths;',
    'SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad);','"RestoreFloorPlayer"','if (localMidRunGhostWaiting)',
    'RestoreCoopPlayer(false);','RestoreCoopPlayer(true);','RestoreCoopPlayerNative(','SetLocalRecoveryStart(0f);')
$methods = @('RunCleanupStepIsolated') + $shared | ForEach-Object { Method $life $_ }
$methods += Method $session ClearClientDisconnectExtras
$discard = Method $session DiscardConnectionWork
Order $discard @('DiscardHostHitQueue(connection);', 'DiscardHostEnvironmentQueue(connection);', 'DiscardHostBlankQueue(connection);',
    'connection.blankLedger.Clear();','connection.environmentLedger.Clear();','blankStreams.DropWhere(', 'ForgetDeathAckForSlot(',
    'ReleasePeerOrigin(connection);', 'ReleasePeerPoseNamespace(connection);')
Order $drop @('DiscardConnectionWork(old);','hitHistories.Remove(old);')
$methods += Method $session ClearRetiredSlotVisuals
$methods += @($floor, $discard, $reset, $drop)
$slots = 'ClearCompanionPetSlot ClearPlayerBurnBurstSlot ClearPlayerCosmicSlot ClearCompatPersistentVisualSlot ClearPlayerBattleStandardSlot ClearPlayerRageFaceSlot ClearPlayerJetpackSlot ClearGunLightSlot ClearTalkingGunSlot ClearBlackHolePresentationSlot ClearInstantSingleVisualSlot ClearCompatProjectileImpactVfxSlot ClearCompatAttachedVfxSlot ClearCompatWorldPointVfxSlot'
$slotStubs = foreach ($name in $slots.Split(' ')) {
    'void ' + $name + '(int slot) { Step("' + $name + '" + slot); }'
}
$linkStubs = foreach ($name in 'ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery CancelLocalClone ReleaseDrillRoomsOnDisconnect ClearBossAssemblies ClearPastScene ClearPingSnapshot ClearClientInventoryPreparation EndPersonalBook HandoffPersonalPause ClearGhosts ClearRemotePlayers ClearPendingEnemyHits HandleSteamClientPeerTimeout ResetLobbyReadiness ProtectForRecovery'.Split(' ')) {
    'void ' + $name + '() { Step("' + $name + '"); }'
}
$rev = 'ClearBossRevival ClearChestRevival ClearCookieRevival SetCoopChestMode'
$effects = 'ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ClearRoomChallengePlaceables ClearGhostCorpses ClearAuthoredAudioPlayback'
$tail = 'ResetMapTeleportPending EndClientBossIntro ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation'
$floorDomains = 'coopSignals ClearHeroSacrifice ClearGunSoulReset ClearGunSoulRecoveryWorld ClearGhostShots ClearGhostCorpses ReleaseMinimapMarkers ClearGhostExploration ghostExploredRooms ClearRevivalTraversalTrace rescueChannels RestoreFloorPlayer'
$labels = [regex]::Matches($floor,'RunCleanupStepIsolated\(phase, "(\w+)"') | ForEach-Object { $_.Groups[1].Value }
if (($labels -join ' ') -cne $floorDomains) { throw 'Unprotected or reordered floor domain' }
$extras = 'DisconnectInventory cheese DisconnectMinigame punchout DisconnectCamera mech'
$expected = "$rev $effects $tail".Replace('ClearBossDeathView', "$extras ClearBossDeathView")
$floorSteps = $floorDomains.Split(' ') -cmatch '^(Clear|Release)'
$floorTrace = "$rev $($floorSteps -join ' ')"
$stubs = foreach ($step in (("$rev $effects $tail".Split(' ') + $floorSteps) | Select-Object -Unique)) {
    $arg = if ($step -eq 'SetCoopChestMode') { 'bool enabled' } else { '' }
    'void ' + $step + '(' + $arg + ') { Step("' + $step + '"); }'
}
$code = @"
using System;
using System.Collections.Generic;
public sealed class CleanupCloseoutProbe {
    List<string> trace = new List<string>();
    string fault, diagnostic;
    void Step(string domain) {
        trace.Add(domain);
        if (domain == fault) throw new InvalidOperationException("sentinel");
    }
    void LogBoth(string message) {
        if (message.StartsWith("Connection ")) {
            if (fault == "ConnectionLog") throw new InvalidOperationException("sentinel");
            return;
        }
        diagnostic = message;
        throw new Exception("logger also failed");
    }
    $($methods -join [Environment]::NewLine)
    $($stubs -join [Environment]::NewLine)
    class PlayerController { public bool IsGhost; public Action<string> ClearInputOverride; }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class ClientRecoveryHandshake {} class ClientRecoveryJournal {} $(& (Join-Path $PSScriptRoot 'test_v8_r3_client_recovery_gate.ps1') -ProjectionOnly) object clientInventoryPreparation = new object();
    void RetireClientInventoryPreparation(object item) {
        Step(clientRecoveryHandshake == null && item == clientInventoryPreparation ? "DisconnectInventory" : "bad inventory");
    }
    void ForceCleanupCheeseWheel(object user, object item) { Step("cheese"); }
    void ClearMinigameAuthority(bool native) { Step(native ? "DisconnectMinigame" : "bad minigame"); }
    void ClearBossCameraLeaseOnDisconnect() { Step("DisconnectCamera"); }
    void ReleaseClientMechCamera() { Step("mech"); }

    // Project complete discard/drop/reconnect control flow, not native or transport internals.
    $($slotStubs -join [Environment]::NewLine)
    $($linkStubs -join [Environment]::NewLine)
    class PeerHandle { public bool IsValid = true; }
    class Peer {
        public PeerHandle handle = new PeerHandle();
        public Guid participantId = Guid.NewGuid();
        public int assignedSlot, rttEchoMisses, loadedFloor, floorReplayedFloor, drillRoomReplayCursor,
            drillRoomAcknowledgedCursor, drillRoomReplayCut, layoutFloor, layoutHash, layoutJudgedFloor, environmentInFlight;
        public uint lastSentStamp, lastPeerStamp, originBinding;
        public float rttMs, lastRttSampleAt, nextPingAt, drillRoomRetryAt;
        public bool drillRoomReplayStarted, transportRecoveryPending;
        public object genAuthoritySend;
        public List<int> blankLedger = new List<int>{1}, environmentLedger = new List<int>{1};
    }
    enum LinkState { Connecting }
    class Hooks {
        public Action<string> Mark;
        public void RemovePeer(PeerHandle h) {}
        public void AbandonPeer(PeerHandle h) {}
        public void DropWhere(int w, uint origin, int floor, int domain) { Mark("stream" + origin); }
        public void ReleaseSlot() { Mark("seat"); }
        public void SetSinceLastRx(float n) {}
        public void SetLinkWithError(LinkState s, string error) { Mark("connecting"); }
        public void ReleaseReservationsForSlot(int slot, uint binding) { Mark("shrine" + slot); }
    }
    static class WireProtocol { public static uint OriginKey(uint id) { return id; } }
    static class TransactionDomains { public const int Blank = 1; }
    const int wireSessionId = 1, PeerTimeout = 8, heroSacrificeSlot = 1;
    public int coinAttractSnapshotFrame, rosterRevision;
    public float helloTimer;
    public bool hasRosterRevision;
    public Guid admissionAttemptId;
    byte lobbyFoyerMask = 255;
    bool hosting = false, sessionStarted = false, personalPauseActive = false;
    object gunSoulReset = new object();
    Hooks stateCoalescer, baselineTransfers, blankStreams, sessionAuthority, connectionState, shrineLedger;
    List<PeerHandle> pendingTransportRecovery = new List<PeerHandle>();
    List<int> pendingDrillRoomEvents = new List<int>(), lobbyNames = new List<int>(),
        cartDrivers = new List<int>(), cartRiders = new List<int>(), goopPeerSentDefFingerprints = new List<int>();
    List<Guid> participants = new List<Guid>();
    List<Peer> hitHistories = new List<Peer>();
    Dictionary<int,Peer> peers = new Dictionary<int,Peer>(), remotePlayers = new Dictionary<int,Peer>();
    void DropDeferredPacketsFrom(PeerHandle h) {}
    void CaptureDrillParticipantPosition(Peer p) { Step("drill" + p.assignedSlot); }
    void DiscardHostHitQueue(Peer p) { Step(hitHistories.Contains(p) ? "hits" + p.assignedSlot : "missing history"); }
    void DiscardHostEnvironmentQueue(Peer p) { Step("env" + p.assignedSlot); }
    void DiscardHostBlankQueue(Peer p) { Step("blank" + p.assignedSlot); }
    void ForgetDeathAckForSlot(int slot) { Step("death" + slot); }
    void CleanupSlotFromAllMineCarts(int slot) { Step("cart" + slot); }
    void ReleaseLocalCartRole(PlayerController player) { Step("localCart"); }
    void ReleasePeerOrigin(Peer p) { Step("origin" + p.assignedSlot); p.originBinding = 0; }
    void ReleasePeerPoseNamespace(Peer p) { Step("pose" + p.assignedSlot); }
    void RemoveRemotePlayer(int slot) { Step("remove" + slot); }
    void RemoveDoctorParticipant(int slot) {}
    void ResetMidRunJoinState(bool preserveLocalGhostWait) { Step(preserveLocalGhostWait ? "keep" : "resetWait"); }
    void CloseHostPeer(PeerHandle handle, string reason) { Step("close"); }
    void ReleaseSteamParticipant(Guid id) { Step("steam"); }
    void DumpLinkLedger(Peer p, string reason) {}
    Peer Seed(int slot) {
        Peer p = new Peer { assignedSlot = slot, originBinding = (uint)slot };
        hitHistories.Add(p);
        return p;
    }
    string Retire(int slot, bool client) {
        string order = client ? "" : "drill" + slot + " ";
        foreach (string step in ("hits env blank stream death $slots").Split(' ')) order += step + slot + " ";
        return order + (client ? "localCart" : "cart" + slot) + " origin" + slot + " pose" + slot;
    }
    void PeerCases() {
        stateCoalescer = baselineTransfers = blankStreams = sessionAuthority = connectionState = shrineLedger = new Hooks { Mark = Step };
        IsClient = true;
        const string intro = "ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery $rev ClearHeroSacrifice CancelLocalClone ReleaseDrillRoomsOnDisconnect ClearBossAssemblies ClearPastScene ClearPingSnapshot $effects ClearClientInventoryPreparation ";
        string tail = "$tail".Replace("ClearBossDeathView", "$extras ClearBossDeathView");
        string[] slots = "$slots".Split(' ');
        for (int i = 0; i <= slots.Length; i++) {
            trace.Clear(); diagnostic = null;
            fault = i == slots.Length ? "localCart" : slots[i] + "1";
            peers[1] = Seed(1); peers[2] = Seed(2);
            cartRiders.Add(1); cartDrivers.Add(1);
            localDowned = (i & 1) != 0; localMidRunGhostWaiting = (i & 2) != 0;
            ResetCurrentClientForReconnect();
            Verify("connection-retire", i == slots.Length ? "ReleaseLocalCartRole" : slots[i],
                intro + Retire(1, true) + " " + Retire(2, true) + " ClearGhosts " +
                ((i & 3) == 3 ? "keep " : "resetWait ") + tail + " seat ClearPendingEnemyHits connecting ProtectForRecovery");
            if (peers.Count + cartRiders.Count + cartDrivers.Count != 0) throw new Exception("stale peers/carts");
        }
        foreach (string critical in new string[] { "hits1", "origin1" }) {
            trace.Clear(); diagnostic = null; fault = critical;
            peers[1] = Seed(1); peers[2] = Seed(2);
            bool surfaced = false;
            try { ResetCurrentClientForReconnect(); }
            catch (InvalidOperationException ex) { surfaced = ex.InnerException != null && ex.InnerException.Message == "sentinel"; }
            if (!surfaced || peers.Count != 0 || !String.Join(" ", trace.ToArray()).EndsWith("origin1 pose1 " + Retire(2, true)))
                throw new Exception("lost critical error or skipped next peer: " + critical);
        }
        // A real timeout preserves the waiter in all four down/wait combinations.
        for (int i = 0; i < 4; i++) {
            trace.Clear(); diagnostic = null; fault = i == 3 ? "ConnectionLog" : null;
            localDowned = (i & 1) != 0; localMidRunGhostWaiting = (i & 2) != 0;
            Peer old = Seed(1);
            DropConnection(old.handle, old, "expired");
            Verify("disconnect", "ConnectionLog", Retire(1, true) +
                " ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery $rev ReleaseDrillRoomsOnDisconnect ClearBossAssemblies" +
                " ClearHeroSacrifice ClearPastScene CancelLocalClone ClearPingSnapshot $effects ClearGhosts ClearRemotePlayers keep " +
                tail + " seat ClearPendingEnemyHits connecting HandleSteamClientPeerTimeout");
            if (hitHistories.Contains(old)) throw new Exception("timeout left history after queue retirement");
        }
        IsClient = false; hosting = true;
        foreach (string fail in new string[] { null, "drill1", "cart1", "ClearHeroSacrifice", "shrine1", "remove1" }) {
            trace.Clear(); diagnostic = null; fault = fail;
            Peer p = Seed(1); goopPeerSentDefFingerprints.Add(1);
            int revision = rosterRevision;
            bool surfaced = false;
            try { DropConnection(p.handle, p, "timeout"); }
            catch (InvalidOperationException ex) { if (fail != "shrine1" || ex.Message != "sentinel") throw; surfaced = true; }
            if (surfaced != (fail == "shrine1") || hitHistories.Contains(p) || rosterRevision != revision + 1 ||
                goopPeerSentDefFingerprints.Count != 0 || p.originBinding != 0 || p.blankLedger.Count + p.environmentLedger.Count != 0)
                throw new Exception("host cleanup failed: " + fail);
            if (surfaced) fault = null;
            Verify(fail == "drill1" || fail == "cart1" ? "connection-retire" : "disconnect",
                fail == "drill1" ? "CaptureDrillParticipantPosition" : fail == "cart1" ? "CleanupSlotFromAllMineCarts" :
                fail == "remove1" ? "RemoveRemotePlayer" : fail,
                Retire(1, false) + " ResetLobbyReadiness close ClearHeroSacrifice shrine1 remove1 steam");
        }
        hosting = false;
    }

    // Exercise the complete floor method, with empty remote lives and a local player.
    enum CoopRevivalKind { Ordinary }
    class CoopLife {
        public CoopRevivalKind revival;
        public int phase = 0, deaths = 0, revivedDeaths, reviveFloor, anchor, anchorFloor, rescuer;
        public float ghostSpeed, progress, episodeTicks, recoveryStart;
        public bool committedPublished;
    }
    const int LifePhaseAlive = 1, LifeReasonFloorLoad = 2;
    static class Vector2 { public const int zero = 0; }
    static class Color { public const int white = 1; }
    Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
    List<int> coopSignals = new List<int>(), ghostExploredRooms = new List<int>(), rescueChannels = new List<int>();
    bool IsClient = false, localDowned, localMidRunGhostWaiting;
    public int localDownAnchor, localRescueTarget;
    public float localGhostSpeed, wipeHoldSeconds, coopLifeSendTimer;
    void SetLifePhase(CoopLife life, int phase, int reason) {}
    void RestoreCoopPlayer(bool heal) { Step(heal ? "heal" : "carry"); localDowned = false; }
    void RestoreCoopPlayerNative(PlayerController player, bool heal, bool owns, bool prevent, bool collisions, int color, Action validate) {
        Step(!heal && !owns && !prevent && collisions && color == Color.white && validate == null ? "native" : "bad native");
    }
    void SetLocalLifePhase(int phase) { Step(phase == LifePhaseAlive ? "alive" : "bad phase"); }
    void SetLocalRecoveryStart(float value) { Step(value == 0f ? "reset" : "bad time"); }
    void Verify(string phase, string domain, string expected) {
        bool logOk = fault == null ? diagnostic == null : diagnostic != null &&
            diagnostic.Contains("phase=" + phase + " domain=" + domain + ":") && diagnostic.Contains("sentinel");
        string actual = String.Join(" ", trace.ToArray());
        if (!logOk || actual != expected) throw new Exception("Bad isolation at " + phase + "/" + fault + ": " + actual + " " + diagnostic);
    }
    void Floor(bool waiting, bool down, bool ghost, string fail, string expected) {
        trace.Clear(); fault = fail; diagnostic = null;
        localMidRunGhostWaiting = waiting; localDowned = down;
        GameManager.Instance.PrimaryPlayer.IsGhost = ghost;
        PrepareCoopFloorLoad(2);
        if (localMidRunGhostWaiting) throw new Exception("Waiter not retired");
        Verify("floor-load", "RestoreFloorPlayer", "$floorTrace " + expected);
    }
    public int Run() {
        const string expected = "$expected";
        string[] steps = expected.Split(' ');
        GameManager.Instance.PrimaryPlayer.ClearInputOverride = Step;
        PeerCases();
        foreach (string phase in new string[] { "disconnect", "reconnect" })
        foreach (string fail in steps) {
            trace.Clear(); fault = fail; diagnostic = null;
            clientRecoveryGate.BindValidatedHandshake(new ClientRecoveryHandshake());
            ClearTransientRevivals(phase);
            ClearClientLinkEffects(phase);
            ClearClientLinkPresentation(phase);
            string domain = fail == "cheese" ? "DisconnectCheeseWheel" :
                fail == "punchout" ? "DisconnectPunchout" : fail == "mech" ? "DisconnectMechCamera" : fail;
            Verify(phase, domain, expected);
        }
        Floor(true, true, false, null, "carry alive reset");
        Floor(false, true, false, null, "heal alive reset");
        Floor(false, false, true, null, "native alive reset");
        Floor(true, true, false, "carry", "carry reset");
        Floor(false, true, false, "heal", "heal reset");
        Floor(false, false, true, "native", "native alive reset");
        trace.Clear(); fault = diagnostic = null;
        localDowned = localMidRunGhostWaiting = true;
        PrepareCoopFloorLoad(null);
        Verify("session-reset", "", "$floorTrace");
        if (!localMidRunGhostWaiting || !localDowned) throw new Exception("Reset must not carry a player");
        return 2 * steps.Length;
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$count = [CleanupCloseoutProbe]::new().Run()
"PASS: 15 dual-peer presentation/cart faults, 2 critical peer faults, 6 host + 4 client drops; $count disconnect/reconnect fault injections + 3 floor faults (logger also throws); $($labels.Count) floor-local isolation sites; 3 normal carries and session reset."
