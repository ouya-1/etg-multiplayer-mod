#requires -Version 7.0
# Product control-flow C#5 slices with deterministic native callback seams, no game or transport.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $root 'src'))
function Resolve-EtgmSrc([string]$fileName) {
    $hits = $sourceFiles.Where({ $_.Name -ceq $fileName })
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
# Project only exercised owner members; retain their real field state and method bodies.
function CoreSlice($part, $type, $spec) {
    $path = Resolve-EtgmSrc "EtgMultiplayer$part.cs"
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $decl = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
    if ($decl.Count -ne 1) { throw "Expected exactly one $part.$type" }
    if (!$spec) { return $decl[0].ToString() }
    $wanted = $spec.Split(' ')
    $seen = @()
    $parts = foreach ($member in $decl[0].Members) {
        $ids = @($member.Identifier.ValueText) + @($member.Declaration.Variables.Identifier.ValueText)
        $matched = @($wanted | Where-Object { $_ -cin $ids })
        if ($matched.Count) { $seen += $matched; $member.ToString() }
    }
    foreach ($id in $wanted) { if ($id -cnotin $seen) { throw "Missing $type.$id" } }
    "private sealed class $type {" + [Environment]::NewLine + ($parts -join [Environment]::NewLine) + [Environment]::NewLine + '}'
}
$cores = @(
    CoreSlice SessionAdmissionTransitionsCore SessionAdmissionTransitionsCore
    CoreSlice RosterAnnouncementLedgerCore RosterAnnouncementLedgerCore
    CoreSlice SteamBridge SteamBoundPeerHandleCore
    CoreSlice RunIdentityHelloStateCore RunIdentityHelloStateCore 'remainingHelloSeconds RequestImmediateHello'
    CoreSlice LobbyReadinessCore LobbyReadinessCore 'lobbyFoyerMask LeaveFoyer'
    CoreSlice ClientRecoveryProgressCore ClientRecoveryProgressCore 'clientRecoveryApplied clientRecoveryCompletedEpoch Applied ArkFactoryReset ClearInventoryPreparation RecordArkFactoryReset Retire'
) -join [Environment]::NewLine
$authority = Get-SessionAuthorityProjection (Split-Path -Parent (Resolve-EtgmSrc 'EtgMultiplayerSessionAuthorityCore.cs'))
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$index = New-TestInputIndex -VirtualSource @(
    @{ Path = 'Signatures.cs'; Text = 'public class PlayerController {} namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private class Peer {} } }' }
    foreach ($part in 'Lifecycle','Session','Reconnect','Floors','RecoveryState','Transport','RecoveryCommit','RecoveryCompletion','ModSessionFloorBridge') {
        $path = Resolve-EtgmSrc "EtgMultiplayer$part.cs"
        @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
    }
)
$methods = 'RunCleanupStepIsolated ClearTransientRevivals ClearClientLinkEffects ClearClientLinkPresentation DropConnection ClearClientDisconnectExtras ClearClientInventoryPreparation RetireClientInventoryPreparation CheckRecoveryInventoryQuarantine ClientInventoryPreparationOwnerMatches ClientInventoryPreparationMatches RequireClientInventoryPreparation PrepareRecoveryForFloorLoad ResetCurrentClientForReconnect RebindSteamClientForReconnect ResetUnstartedClientForRebind RequireRecovery' -split ' '
$projection = New-TestProjection -Index $index -MemberIds @(
    "F:$owner.clientRecoveryGate"
    "P:$owner.clientRecoveryRequired"
    "P:$owner.pendingClientJournal"
    "P:$owner.clientRecoveryHandshake"
    "F:$owner.recoveryInventoryQuarantine"
    "T:$owner.ClientInventoryPreparationPhase"
    "T:$owner.ClientInventoryPreparation"
    foreach ($name in $methods) { (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Id }
)
# Check both real caller gates as well; native floor load and the full commit are not executed.
$floor = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerFloors.cs'))
if ($floor -notmatch 'if \(!PrepareRecoveryForFloorLoad\(\) \|\| !ReferenceEquals\(currentFloorDescriptor, recoveryDestination\)\)\s*\{\s*TraceFloorTransition\("recovery-prepare"\);\s*return;\s*\}\s*InitializeSeed') {
    throw 'Native floor loading no longer waits for the preparation credential.'
}
$commit = (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name RestoreClientJournalTransaction -ParameterTypes "$owner.ClientRecoveryJournal").Source
$inventoryPort = CoreSlice 'ModSessionFloorBridge' 'RecoveryCommitPort' 'CheckInventoryPreparation InventoryPrepared ApplyInventory'
$restore = CoreSlice 'RecoveryCommit' 'RecoveryCommitCoordinator' 'Restore'
if (!$commit.Contains('clientJournalRestores.Restore(new RecoveryCommitPort(this), journal);') -or
    $inventoryPort -notmatch 'if \(plugin.clientRecoveryInventoryPrepared \|\| plugin.clientInventoryPreparation != null\)\s*plugin.RequireClientInventoryPreparation\(journal, player\);' -or
    !$inventoryPort.Contains('return plugin.clientRecoveryInventoryPrepared;') -or !$inventoryPort.Contains('plugin.ApplyRecoveryInventory(player,') -or
    $restore -notmatch '(?s)host\.CheckInventoryPreparation\(journal, player\);.*?bool appliedInventory = !host\.InventoryPrepared;\s*if \(appliedInventory\)\s*\{\s*host\.ApplyInventory\(player, restore\);') {
    throw 'Final restore no longer checks the exact credential before deciding whether to restore inventory.'
}
$fixture = @'
using System;
using System.IO;
using System.Collections.Generic;
using EtgMultiplayer;
/* RECOVERY GATE */
public sealed class Stage578 {
/* PRODUCT */
    /* NOOPS */
    class PlayerController {
        public object inventory = new object(), carriedConsumables = new object();
        public Health healthHaver = new Health();
        public byte characterIdentity;
        public int punchout = 1;
        public void ClearInputOverride(string name) { if(name == "punchout") punchout = 0; }
    }
    class Health { public bool IsAlive = true; }
    class GameManager {
        public static GameManager Instance;
        public static bool HasInstance { get { return Instance != null; } }
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class ClientRecoveryJournal {
        public Guid identity, host;
        public uint epoch;
        public byte slot, version;
        public int floor;
        public RecoveryInventory inventory = new RecoveryInventory(); public object gunSoul, crest;
        public Shop shop = new Shop();
        public Vitals vitals = new Vitals();
    }
    class Shop { public object personal; }
    class Vitals { public int flags; }
    class FloorDescriptor { public byte arkReset; }
    class RecoveryInventory { public byte character; }
    enum PlayableCharacters : byte {}
    struct PeerHandle {
        public int id;
        public bool IsValid { get { return id > 0; } }
        public override string ToString() { return id.ToString(); }
    }
    class Peer { public Guid participantId; public int assignedSlot; public uint originBinding; }
    class Ledger { public void ReleaseReservationsForSlot(int slot, uint binding) {} }
    class Sockets {
        public ulong actual = 7UL;
        public bool connected = true;
        public bool IsPeerConnected(PeerHandle target) { return connected; }
        public bool TryGetSteamId(PeerHandle target, out ulong host) { host = actual; return true; }
    }
    enum TransportKind { Steam }
    enum SteamBackendKind { Sockets }
    enum LinkState { Connecting, Connected }
    static Stage578 Instance;
    readonly Guid hostId = Guid.NewGuid(), participantId = Guid.NewGuid(), wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid();
    uint clientGunSoulRecoverySequence;
    readonly LobbyReadinessCore lobbyReadiness = new LobbyReadinessCore();
    readonly RosterAnnouncementLedgerCore rosterAnnouncements = new RosterAnnouncementLedgerCore();
    readonly RunIdentityHelloStateCore runIdentityHello = new RunIdentityHelloStateCore();
    int heroSacrificeSlot;
    const float PeerTimeout = 10f;
    float sinceLastRx, recoveryFlagSearchAt;
    object recoveryFlagSearchFoyer, recoveryFlagSearchJournal, gunSoulReset;
    bool localDowned = true, localMidRunGhostWaiting = true, personalPauseActive;
    bool IsClient = true, recoveryRuntimeEnabled = true;
    readonly ClientRecoveryProgressCore clientRecoveryProgress = new ClientRecoveryProgressCore();
    bool clientRecoveryApplied { get { return clientRecoveryProgress.Applied; } }
    bool clientRecoveryArkFactoryReset { get { return clientRecoveryProgress.ArkFactoryReset; } }
    bool clientHostResumeRequired, clientRecoveryInventoryPrepared;
    bool HasManualPeer = true, ghostKept, recoveryProtected, bossLease = true, mechLease = true;
    ClientInventoryPreparation clientInventoryPreparation, clientInventoryPreparationInFlight;
    class ClientRecoveryHandshake {}
    FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
    Ledger shrineLedger = new Ledger();
    Sockets steamSocketsTransport = new Sockets();
    TransportKind activeTransportKind = TransportKind.Steam;
    ulong steamSocketsBoundHost = 7UL;
    readonly SteamBoundPeerHandleCore steamBoundPeerHandle = new SteamBoundPeerHandleCore();
    PeerHandle manualPeer = new PeerHandle { id = 1 };
    Stage578 connectionState { get { return this; } }
    void SetLinkWithError(LinkState state,string errorText){link=state;linkError=errorText;}
    void SetLink(LinkState state){link=state;}
    void ClearLinkError(){linkError="";}
    void SetSinceLastRx(float value){sinceLastRx=value;}
    LinkState link = LinkState.Connected;
    string linkError = "", error;
    readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
    Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
    Dictionary<int,string> lobbyNames = new Dictionary<int,string>();
    Dictionary<Guid,object> participants = new Dictionary<Guid,object>();
    HashSet<Peer> hitHistories = new HashSet<Peer>();
    List<int> coopSignals = new List<int>(), pendingDrillRoomEvents = new List<int>();
    // Only the cleanup endpoint is in this disconnect fixture, not the audio delivery protocol.
    readonly Queue<byte[]> authoredAudioInbox = new Queue<byte[]>();
    readonly List<string> events = new List<string>();
    int restores, crest, shop, ark;
    Action native;
    Stage578(int floor) {
        rosterAnnouncements.AcceptRoster();
        SeedSessionAuthority(started:true, slot:1, floor:8, epoch:3);
        Instance = this;
        GameManager.Instance = new GameManager();
        clientRecoveryGate.RequireJournalRecovery(); clientRecoveryGate.BindValidatedHandshake(new ClientRecoveryHandshake()); clientRecoveryGate.StageJournal(new ClientRecoveryJournal {
            identity = participantId, host = hostId, epoch = sessionEpoch, slot = mySlot, floor = floor
        });
    }
    void DiscardConnectionWork(Peer p) { events.Add("discard"); }
    void SetCoopChestMode(bool b) {}
    void RemoveDoctorParticipant(int slot) {}
    void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
    void ResetMidRunJoinState(bool preserveLocalGhostWait) { ghostKept = preserveLocalGhostWait; }
    void HandleSteamClientPeerTimeout() { events.Add("timeout"); }
    void ReleaseSteamParticipant(Guid participant) {}
    void CloseHostPeer(PeerHandle handle, string reason) {}
    void DumpLinkLedger(Peer p, string reason) { events.Add("ledger"); }
    void LogBoth(string message) { events.Add(message); }
    void ClearBossCameraLeaseOnDisconnect() { bossLease = false; }
    void ReleaseClientMechCamera() { mechLease = false; }
    void ForceCleanupCheeseWheel(object a, object b) {}
    void ClearMinigameAuthority(bool b) {}
    void FlushRecoveryWrites() { events.Add("flush"); }
    SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
    void SetManualPeer(PeerHandle peer) { manualPeer = peer; events.Add("bind"); }
    void DropDeferredPacketsFrom(PeerHandle peer) { events.Add("old:" + peer.id); }
    void ProtectForRecovery() { recoveryProtected = true; }
    void TryMatchCrossTransportClientJournal() {}
    Guid ParticipantForSlot(int slot) { return hostId; }
    byte[] EncodeClientJournal(ClientRecoveryJournal j) { return new byte[] {j.version}; }
    bool NativePlayerInputReady(PlayerController player) { return true; }
    void PrepareNpcOxRecovery(ClientRecoveryJournal j) {}
    void ValidateClientRecoveryAssets(ClientRecoveryJournal j) {}
    void ApplyRecoveryInventory(PlayerController p, object inventory, object soul) {
        restores++; if(native != null) native();
    }
    void RestoreCrestRecovery(object value, PlayerController p) { crest++; }
    void RestoreNpcShopPersonal(PlayerController p, object value) { shop++; }
    void ResetArkPlayer(PlayerController p, byte mode) { ark++; }
    void RetainMountedCrestBindings(PlayerController p) {}
    void SetRecoveryError(string s) { error = s; }
    static int checks;
    static void Check(string name, bool ok) {
        if (!ok) throw new Exception("FAIL " + name);
        checks++; Console.WriteLine("PASS " + name);
    }
    public static void Run() {
        var p = new Stage578(8);
        Check("same-floor delegates inventory to final commit", p.PrepareRecoveryForFloorLoad() &&
            p.PrepareRecoveryForFloorLoad() && p.restores == 0 && p.clientInventoryPreparation == null);
        p = new Stage578(7); p.currentFloorDescriptor.arkReset = 1;
        Check("cross-floor restores inventory/crest/shop/Ark once", p.PrepareRecoveryForFloorLoad() &&
            p.PrepareRecoveryForFloorLoad() && p.restores == 1 && p.crest == 1 && p.shop == 1 && p.ark == 1 &&
            p.clientRecoveryArkFactoryReset && p.clientRecoveryInventoryPrepared);
        p.pendingClientJournal.version++;
        Check("changed snapshot cannot reuse or replay credential", !p.PrepareRecoveryForFloorLoad() && p.restores == 1);
        var journal = p.pendingClientJournal; var credential = p.clientInventoryPreparation;
        p.authoredAudioInbox.Enqueue(new byte[1]);
        p.DropConnection(p.manualPeer, new Peer { participantId = p.hostId, assignedSlot = 1 }, "expired");
        Check("detach clears link, input, cameras and handshake; retains journal and ghost wait",
            p.authoredAudioInbox.Count == 0 &&
            p.events.Contains("discard") && p.events.Contains("timeout") && p.events.Contains("ledger") &&
            p.events[p.events.Count-1].StartsWith("Connection expired:") &&
            p.link == LinkState.Connecting && p.linkError == "Host timed out; reconnecting." &&
            p.ghostKept && GameManager.Instance.PrimaryPlayer.punchout == 0 && !p.bossLease && !p.mechLease &&
            p.clientRecoveryHandshake == null && !p.clientRecoveryInventoryPrepared &&
            Object.ReferenceEquals(credential, p.clientInventoryPreparation) &&
            credential.phase == ClientInventoryPreparationPhase.Retired &&
            p.sessionStarted && Object.ReferenceEquals(journal, p.pendingClientJournal));
        Check("detach releases only the local seat", p.mySlot == 0 && p.myFloor == 8 && p.sessionEpoch == 3);
        var target = new PeerHandle { id = 2 };
        p.steamSocketsTransport.actual = 8;
        Check("rebind rejects changed transport host", !p.RebindSteamClientForReconnect(target, 7) && p.manualPeer.id == 1);
        p.steamSocketsTransport.actual = 7;
        Check("authenticated rebind preserves journal and restarts recovery",
            p.RebindSteamClientForReconnect(target, 7) && p.manualPeer.id == 2 && p.steamBoundPeerHandle.Matches(target) &&
            p.events.IndexOf("flush") < p.events.IndexOf("bind") && p.events.Contains("old:1") &&
            p.recoveryProtected && p.ghostKept && p.clientInventoryPreparation == null &&
            Object.ReferenceEquals(journal, p.pendingClientJournal));
        p = new Stage578(7);
        Check("running rebind releases seat, not run", p.RebindSteamClientForReconnect(target, 7) &&
            p.mySlot == 0 && p.sessionStarted && p.myFloor == 8 && p.sessionEpoch == 3 && !p.hosting);
        p = new Stage578(7);
        p.SeedSessionAuthority(started:false);
        Check("unstarted rebind keeps floor and epoch without recovery protection",
            p.RebindSteamClientForReconnect(target, 7) && p.mySlot == 0 && !p.sessionStarted &&
            p.myFloor == 8 && p.sessionEpoch == 3 && !p.recoveryProtected);
        p = new Stage578(7);
        bool nested = true;
        p.native = delegate { nested = p.PrepareRecoveryForFloorLoad(); };
        Check("synchronous native reentry cannot restore twice", p.PrepareRecoveryForFloorLoad() && !nested && p.restores == 1);
        p = new Stage578(7);
        p.native = delegate { GameManager.Instance.PrimaryPlayer = new PlayerController(); };
        Check("player replacement cannot publish or rerun stale credential",
            !p.PrepareRecoveryForFloorLoad() && !p.PrepareRecoveryForFloorLoad() && p.restores == 1 &&
            p.crest == 0 && !p.clientRecoveryInventoryPrepared);
        p = new Stage578(7);
        p.native = delegate { GameManager.Instance.PrimaryPlayer.inventory = new object(); };
        Check("inventory replacement rejected before crest callbacks",
            !p.PrepareRecoveryForFloorLoad() && p.restores == 1 && p.crest == 0);
        p = new Stage578(7);
        p.native = delegate { p.ClearClientInventoryPreparation(); nested = p.PrepareRecoveryForFloorLoad(); };
        Check("native callback reset does not resurrect old credential",
            !p.PrepareRecoveryForFloorLoad() && !nested && p.restores == 1 && p.crest == 0 &&
            p.clientInventoryPreparation == null && !p.clientRecoveryInventoryPrepared);
        p = new Stage578(7);
        p.native = delegate { p.currentFloorDescriptor = new FloorDescriptor(); };
        Check("replacement descriptor cannot claim pre-restored inventory",
            !p.PrepareRecoveryForFloorLoad() && p.restores == 1 && p.crest == 0);
        p = new Stage578(7);
        PlayerController blocked = GameManager.Instance.PrimaryPlayer;
        p.recoveryInventoryQuarantine.Add(blocked);
        Check("quarantine fails before consuming the attempt", !p.PrepareRecoveryForFloorLoad() &&
            p.error.Contains("fresh player instance") && p.clientInventoryPreparation == null &&
            p.clientInventoryPreparationInFlight == null && p.restores == 0 && p.crest == 0 && p.shop == 0);
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        Check("fresh player can restore the same journal once", p.PrepareRecoveryForFloorLoad() &&
            p.PrepareRecoveryForFloorLoad() && p.restores == 1 && p.crest == 1 && p.shop == 1 &&
            p.recoveryInventoryQuarantine.Contains(blocked));
        p = new Stage578(7);
        p.native = delegate { throw new InvalidOperationException("uncertain native restore"); };
        bool failed = !p.PrepareRecoveryForFloorLoad();
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        Check("uncertain native failure stays retired after player replacement", failed &&
            p.clientInventoryPreparation.phase == ClientInventoryPreparationPhase.Retired &&
            !p.PrepareRecoveryForFloorLoad() && p.restores == 1 && p.crest == 0);
        p = new Stage578(7);
        GameManager.Instance.PrimaryPlayer.characterIdentity = 1;
        bool waitsForCharacter = !p.PrepareRecoveryForFloorLoad() && p.clientInventoryPreparation == null;
        GameManager.Instance.PrimaryPlayer.characterIdentity = 0;
        Check("character preflight can retry before native consumption", waitsForCharacter &&
            p.PrepareRecoveryForFloorLoad() && p.restores == 1);
        Console.WriteLine("Stage 5.7/5.8: " + checks + " checks, 0 failures (offline C#5).");
    }
}
'@
$noops = 'ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery ClearBossRevival ClearChestRevival ClearCookieRevival ReleaseDrillRoomsOnDisconnect ClearBossAssemblies ClearHeroSacrifice ClearPastScene CancelLocalClone ClearPingSnapshot ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ClearRoomChallengePlaceables ClearGhostCorpses ClearAuthoredAudioPlayback EndPersonalBook HandoffPersonalPause ClearGhosts ClearRemotePlayers ResetMapTeleportPending EndClientBossIntro ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation ClearPendingEnemyHits ResetLobbyReadiness' -split ' '
$noopCode = ($noops | ForEach-Object {"void $_() {}"}) -join [char]10
$projected = $cores + [Environment]::NewLine + $projection.Code + [Environment]::NewLine + $authority.Members
$projected = Expand-SessionCleanup $projected ([IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerSession.cs')))
$gate = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerClientRecoveryGateCore.cs'))
$code = $fixture.Replace('/* RECOVERY GATE */', $gate).Replace('/* PRODUCT */', $projected).Replace('/* NOOPS */', $noopCode) +
    [Environment]::NewLine + $authority.Core
Add-Type -TypeDefinition $code -CompilerOptions ($projection.CompilerOptions + '/nowarn:0169,0414,0649')
[Stage578]::Run()
