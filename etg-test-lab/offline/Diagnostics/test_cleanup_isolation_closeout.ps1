# Run with pwsh. Project actual cleanup methods in memory; no Unity/Steam runtime.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../support/t3/Life/Sources.ps1')
. (Join-Path $PSScriptRoot '../../support/t3/Life/Disconnect.ps1')
function Order($body, [string[]]$steps) {
    $pos = 0
    foreach ($step in $steps) {
        $i = $body.IndexOf($step, $pos, [StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out of order: $step" }
        $pos = $i + $step.Length
    }
}
foreach ($body in @($drop,$reset)) {
    Order $body @('ClearTransientRevivals(cleanupPhase);','ClearClientLinkEffects(cleanupPhase);',
        'ResetMidRunJoinState(', $(if ($body -ceq $drop) { 'domainRoutes.Cleanup(EtgCleanupReason.Disconnect);' } else { 'ClearClientLinkPresentation(cleanupPhase);' }),'sessionAuthority.ReleaseSlot();',
        '"ClearPendingEnemyHits"', 'rosterAnnouncements.InvalidateReceivedRoster();', 'connectionState.SetLinkWithError(LinkState.Connecting,')
    if ($body -match 'ClearPeerState\(|PrepareClientRecovery\(|ClearBossRevival\(|ResetMapTeleportPending\(') { throw 'Broad reset or duplicate cleanup' }
}
Order $drop @('cleanupPhase = "disconnect"', 'sessionAdmission.BeginAdmissionAttempt();', 'ClearHeroSacrifice();','CancelLocalClone();',
    'RemoveDoctorParticipant(slot);','ClearGhosts();','ClearRemotePlayers();','preserveLocalGhostWait: true',
    'connectionState.SetLinkWithError(LinkState.Connecting, "Host timed out; reconnecting.");','HandleSteamClientPeerTimeout();')
Order $reset @('cleanupPhase = "reconnect"','ClearHeroSacrifice();','CancelLocalClone();','sessionAdmission.BeginAdmissionAttempt();',
    'ClearClientInventoryPreparation();','peers.Clear();','RemoveRemotePlayer(slot);','ClearGhosts();',
    'localDowned && localMidRunGhostWaiting','connectionState.SetSinceLastRx(PeerTimeout);','runIdentityHello.RequestImmediateHello();',
    'connectionState.SetLinkWithError(LinkState.Connecting, "");','ProtectForRecovery();')
Order $floor @('ClearTransientRevivals(phase);','"rescueChannels"','if (!nextFloor.HasValue) return;',
    'if (IsClient || life.phase == LifePhaseAlive) continue;', 'life.revivedDeaths = life.deaths;',
    'SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad);','"RestoreFloorPlayer"','if (localMidRunGhostWaiting)',
    'RestoreCoopPlayer(false);','RestoreCoopPlayer(true);','RestoreCoopPlayerNative(','SetLocalRecoveryStart(0f);')
Order $discard @('DiscardHostHitQueue(connection);', 'DiscardHostEnvironmentQueue(connection);', 'DiscardHostBlankQueue(connection);',
    'connection.blankLedger.Clear();','connection.environmentLedger.Clear();','blankStreams.DropWhere(', 'ForgetDeathAckForSlot(',
    'ReleasePeerOrigin(connection);', 'ReleasePeerPoseNamespace(connection);')
Order $drop @('DiscardConnectionWork(old);','hitHistories.Remove(old);')
$labels = [regex]::Matches($floor,'RunCleanupStepIsolated\(phase, "(\w+)"') | ForEach-Object { $_.Groups[1].Value }
if (($labels -join ' ') -cne $floorDomains) { throw 'Unprotected or reordered floor domain' }
$effects = $effects.Replace('ClearGhostCorpses ClearAuthoredAudioPlayback','ClearGhostCorpses ClearAuthoredAudioInbox ClearAuthoredAudioPlayback')
$extras = 'DisconnectInventory cheese DisconnectMinigame punchout DisconnectCamera mech'
$expected = "$rev $effects $tail".Replace('ClearBossDeathView', "$extras ClearBossDeathView")
$floorSteps = $floorDomains.Split(' ') -cmatch '^(Clear|Release)'
$floorTrace = "$rev $($floorSteps -join ' ')"
$stubs = foreach ($step in (("$rev $effects $tail".Split(' ') + $floorSteps) | Select-Object -Unique)) {
    $arg = if ($step -eq 'SetCoopChestMode') { 'bool enabled' } else { '' }
    'void ' + $step + '(' + $arg + ') { Step("' + $step + '"); }'
}
# Keep each exercised transition on its actual core. Omit only unrelated native operations.
function Read-Core([string]$part,[string]$name,[string[]]$members) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadUnit $part)).GetRoot()
    $types = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($types.Count -ne 1) { throw "Missing unique core: $name" }
    if (!$members) { return $types[0].ToString() }
    $nodes = foreach ($member in $members) {
        $hits = @($types[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $member -or $_.Declaration.Variables.Identifier.ValueText -ccontains $member })
        if ($hits.Count -ne 1) { throw "Missing unique member: $name.$member" }
        $hits[0].ToString()
    }
    'private sealed class ' + $name + ' {' + ($nodes -join [Environment]::NewLine) + '}'
}
$cores = @(
    Read-Core SessionAdmissionTransitionsCore SessionAdmissionTransitionsCore
    Read-Core RosterAnnouncementLedgerCore RosterAnnouncementLedgerCore
    Read-Core RunIdentityHelloStateCore RunIdentityHelloStateCore @('remainingHelloSeconds','RequestImmediateHello','TryBeginHello')
    Read-Core LobbyReadinessCore LobbyReadinessCore @('lobbyFoyerMask','FoyerMask','Ready','Acks','Stage','Seconds','AcceptHostSnapshot','AcknowledgePreparation','LeaveFoyer')
    Read-Core CoinAttract CoinAttractSnapshotFrameCore
    Read-Core CoopLifeReplicationCore CoopLifeReplicationCore
    Read-Core Vitals LocalRecoveryVitalsCore @('localGhostSpeed','GhostSpeed','ClearGhostSpeed')
    Read-Core CoopRecoveryInteractionCore CoopRecoveryInteractionCore
    Read-Core MidRunJoin MidRunJoinFlow @('localMidRunGhostWaiting','Waiting','BeginHostDirectedWait','EndWait')
    (Read-Core GhostEquipment MidRunGhostWaitFlagCore @('Flow','Waiting','BeginHostDirectedWait','EndWait')).Replace('EtgMultiplayer.MidRunJoinFlow','MidRunJoinFlow')
)
$code = @"
using System;
using System.Collections.Generic;
using EtgMultiplayerPlugin = CleanupCloseoutProbe;
public sealed class CleanupCloseoutProbe {
    List<string> trace = new List<string>();
    sealed class CleanupInbox { public Action Clear; }
    readonly CleanupInbox authoredAudioInbox;
    public CleanupCloseoutProbe() { authoredAudioInbox=new CleanupInbox {Clear=ClearAuthoredAudioInbox}; }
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
    $(Expand-SessionCleanup ($methods -join [Environment]::NewLine) $session)
    $($stubs -join [Environment]::NewLine)
    class PlayerController { public bool IsGhost; public Action<string> ClearInputOverride; }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class ClientRecoveryHandshake {} class ClientRecoveryJournal {} $([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadUnit ClientRecoveryGateCore)).GetRoot().Members[0].Members[0].ToString())
    $([regex]::Match((ReadUnit RecoveryCompletion),'(?ms)^        private readonly ClientRecoveryGateCore\.State<.*?^        private ClientRecoveryHandshake clientRecoveryHandshake[^\r\n]+').Value) object clientInventoryPreparation = new object();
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
    $($cores -join [Environment]::NewLine)
    readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
    readonly RosterAnnouncementLedgerCore rosterAnnouncements = new RosterAnnouncementLedgerCore();
    readonly RunIdentityHelloStateCore runIdentityHello = new RunIdentityHelloStateCore();
    readonly LobbyReadinessCore lobbyReadiness = new LobbyReadinessCore();
    readonly CoinAttractSnapshotFrameCore coinAttractSnapshot = new CoinAttractSnapshotFrameCore();
    uint rosterRevision { get { return rosterAnnouncements.Revision; } }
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
    void RetireCatalogTransfer(PeerHandle handle, int slot) { Step("catalog" + slot); }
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
        return order + (client ? "localCart" : "catalog" + slot + " cart" + slot) + " origin" + slot + " pose" + slot;
    }
    void PeerCases() {
        lobbyReadiness.AcceptHostSnapshot(0,0,0,255);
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
            uint revision = rosterRevision;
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
        public int phase = 0, deaths = 0, revivedDeaths, reviveFloor, anchorFloor, rescuer;
        public Vector2 anchor;
        public float ghostSpeed, progress, episodeTicks, recoveryStart;
        public bool committedPublished;
    }
    const int LifePhaseAlive = 1, LifeReasonFloorLoad = 2;
    internal struct Vector2 { public static Vector2 zero { get { return new Vector2(); } } }
    static class Color { public const int white = 1; }
    Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
    List<int> coopSignals = new List<int>(), ghostExploredRooms = new List<int>(), rescueChannels = new List<int>();
    bool IsClient = false, localDowned;
    readonly MidRunGhostWaitFlagCore midRunGhostWait = new MidRunGhostWaitFlagCore();
    bool localMidRunGhostWaiting {
        get { return midRunGhostWait.Waiting; }
        set { if (value) midRunGhostWait.BeginHostDirectedWait(); else midRunGhostWait.EndWait(); }
    }
    readonly CoopLifeReplicationCore coopLifeReplication = new CoopLifeReplicationCore();
    readonly LocalRecoveryVitalsCore localRecoveryVitals = new LocalRecoveryVitalsCore();
    readonly CoopRecoveryInteractionCore coopRecoveryInteraction = new CoopRecoveryInteractionCore();
    public float wipeHoldSeconds;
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
