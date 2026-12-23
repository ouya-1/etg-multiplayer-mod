#requires -Version 7
# #2641: run real admission, native capture, cleanup and namespace transitions in memory.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$production = Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerPlayerShotProduction.cs'
$shots = Join-Path $src 'Gameplay/Combat/EtgMultiplayerPlayerShots.cs'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)

function Parse-Source([string]$text, [string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($text, $options, $path)
    foreach ($d in $tree.GetDiagnostics()) {
        if ($d.Severity -eq [DiagnosticSeverity]::Error) { throw "$d" }
    }
    $tree.GetRoot()
}
$units = @{}
$members = foreach ($path in $production,$shots) {
    $units[$path] = Parse-Source ([IO.File]::ReadAllText($path)) $path
    foreach ($type in $units[$path].Members.Members) {
        if ($type.Identifier.ValueText -cin 'EtgMultiplayerPlugin','PlayerShotProductionFlow') { $type.Members }
    }
}
$weapons = [IO.Path]::GetFullPath((Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeapons.cs'))
$units[$weapons] = Parse-Source ([IO.File]::ReadAllText($weapons)) $weapons
$members = @($members) + @($units[$weapons].Members.Members.Members | Where-Object {
    $_ -is [FieldDeclarationSyntax] -and 'playerShotProduction' -cin $_.Declaration.Variables.Identifier.ValueText
})
function Member([string]$name) {
    $hits = @(foreach ($m in $members) {
        if ($m -is [FieldDeclarationSyntax]) {
            foreach ($v in $m.Declaration.Variables) { if ($v.Identifier.ValueText -ceq $name) { $m } }
        } elseif ($m.Identifier.ValueText -ceq $name) { $m }
    })
    if ($hits.Count -ne 1) { throw "Missing or duplicate $name" }
    $hits[0]
}
$targets = 'playerShotCaptureActive','playerShotIdExhausted','playerShotProductionCapacityDrops','playerShotProductionInvalidFrames'
$core = Member ShotCaptureCore
$holder = Member shotCapture
if ($core.Modifiers.ToString() -cne 'private sealed' -or
    $holder.ToString() -cne 'private readonly ShotCaptureCore shotCapture = new ShotCaptureCore();') { throw 'Capture owner' }
$fields = @(foreach ($m in $core.Members) {
    if ($m.Modifiers.Text -ccontains 'static') { throw 'Static capture member' }
    if ($m -is [FieldDeclarationSyntax]) {
        if ($m.Modifiers.ToString() -cne 'private') { throw 'Exposed capture storage' }
        foreach ($v in $m.Declaration.Variables) {
            $expected = if ($v.Identifier.ValueText -ceq $targets[0]) { 'bool' } else { 'long' }
            if ($m.Declaration.Type.ToString() -cne $expected) { throw 'Capture field type' }
            $v.Identifier.ValueText
        }
    } elseif ($m -is [PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cnotin 'bool','long' -or $m.AccessorList.Accessors.Keyword.Text -cne 'get') { throw 'Mutable view' }
    } elseif ($m -isnot [MethodDeclarationSyntax] -or $m.ReturnType.ToString() -cnotin 'bool','void') { throw 'Unexpected capture API' }
})
if ($fields.Count -ne 4 -or (Compare-Object $fields $targets -CaseSensitive)) { throw "Storage: $fields" }
foreach ($name in $targets) {
    $view = Member $name
    if ($view -isnot [PropertyDeclarationSyntax] -or $view.AccessorList.Accessors.Count -ne 1 -or
        $view.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "Writable view: $name" }
}

# Inspect identifier ValueText, not source spelling. Permit reads but no alias of the owner,
# hidden replacement field, assignment, update or by-reference access to a target.
function Audit-Unit($unit, [bool]$ownerFile, [bool]$weaponFacadeFile = $false) {
    foreach ($token in $unit.DescendantTokens()) {
        if ($token.RawKind -ne [int][SyntaxKind]::IdentifierToken) { continue }
        $name = $token.ValueText
        if ($name -cnotin $targets -and $name -cnotin 'shotCapture','ShotCaptureCore') { continue }
        $node = $token.Parent
        if ($ownerFile -and $holder.Span.Contains($token.Span)) { continue }
        if ($ownerFile -and $core.Span.Contains($token.Span)) {
            if ($node.Parent -is [ArgumentSyntax] -and $node.Parent.RefKindKeyword.RawKind) { "byref $name" }
            continue
        }
        if ($ownerFile -and $node -is [PropertyDeclarationSyntax] -and $node.Span.Equals((Member $name).Span)) { continue }
        # Exact read-only facades forward to the real owner; a field/setter/write/escape is still rejected.
        if ($weaponFacadeFile -and $name -cin $targets -and $node -is [PropertyDeclarationSyntax]) {
            $type = if ($name -ceq 'playerShotCaptureActive') { 'bool' } else { 'long' }
            $expectedFacade = ('private{0}{1}{{get{{returnShotProduction.{1};}}}}' -f $type, $name)
            if (($node.DescendantTokens().Text -join '') -ceq $expectedFacade) { continue }
        }
        if ($weaponFacadeFile -and $name -ceq 'shotCapture') {
            if ($node -is [VariableDeclaratorSyntax] -and
                ($node.Parent.Parent.DescendantTokens().Text -join '') -ceq 'privatereadonlyEtgMultiplayer.PlayerShotProductionFlowshotCapture=newEtgMultiplayer.PlayerShotProductionFlow();') { continue }
            if ($node -is [IdentifierNameSyntax]) {
                $parentProp = $node.Ancestors() | Where-Object { $_ -is [PropertyDeclarationSyntax] } | Select-Object -First 1
                if ($parentProp -and ($parentProp.DescendantTokens().Text -join '') -ceq 'privateEtgMultiplayer.PlayerShotProductionFlowShotProduction{get{returnshotCapture;}}') { continue }
            }
        }
        if ($name -ceq 'ShotCaptureCore' -or $node -isnot [IdentifierNameSyntax]) { "duplicate $name"; continue }
        if ($name -ceq 'shotCapture' -and ($node.Parent -isnot [MemberAccessExpressionSyntax] -or
            $node.Parent.Expression -ne $node)) { "owner escape"; continue }
        if ($node.Parent -is [MemberAccessExpressionSyntax]) { $node = $node.Parent }
        while ($node.Parent -is [ParenthesizedExpressionSyntax]) { $node = $node.Parent }
        $parent = $node.Parent
        if (($parent -is [AssignmentExpressionSyntax] -and $parent.Left -eq $node) -or
            $parent -is [PostfixUnaryExpressionSyntax] -or
            ($parent -is [PrefixUnaryExpressionSyntax] -and $parent.OperatorToken.Text -cin '++','--','&') -or
            ($parent -is [ArgumentSyntax] -and $parent.RefKindKeyword.RawKind)) { "write/ref/out $name" }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
foreach ($file in $files) {
    $path = $file.FullName
    $unit = $units[$path]
    if (!$unit) { $unit = Parse-Source ([IO.File]::ReadAllText($path)) $path }
    # Parse every source. Skip the token walk only when no relevant spelling or escape occurs.
    if ($unit.ToFullString() -cnotmatch '[Ss]hotCapture|playerShot(IdExhausted|ProductionCapacityDrops|ProductionInvalidFrames)|\\[uU]') { continue }
    $errors = @(Audit-Unit $unit ($path -eq [IO.Path]::GetFullPath($production)) ($path -eq [IO.Path]::GetFullPath((Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeapons.cs'))))
    if ($errors.Count) { throw "$path : $errors" }
}
$negative = @('this.playerShotCaptureActive = true;', 'p.playerShotIdExhausted++;',
    '++playerShotProductionCapacityDrops;', 'playerShotProductionInvalidFrames += 1;',
    'Call(ref playerShot\u0049dExhausted);', 'Call(out p.playerShotCaptureActive);', 'var alias = shotCapture;')
foreach ($probe in $negative) {
    $unit = Parse-Source "class Probe { void Run() { $probe } }" 'control'
    if (!(Audit-Unit $unit $false)) { throw "Missed control: $probe" }
}

# Keep the category at each producer, including relay, end queue and resampling paths.
$sites = @{
    BeginPlayerShotCapture = 'CheckNextId RecordCapacityDrop TryEnter RecordCapacityDrop'
    CapturePlayerShotTargets = 'RecordCapacityDrop RecordCapacityDrop'
    EnqueuePlayerShotRelay = 'RecordCapacityDrop RecordCapacityDrop RecordCapacityDrop'
    UpdatePlayerShotProductionEntry = 'RecordInvalidFrame RecordCapacityDrop'
    QueuePlayerShotEnd = 'RecordCapacityDrop'
    CaptureLocalPlayerShot = 'Exit'
    CapturePlayerShotNative = 'CheckNextId RecordCapacityDrop RecordInvalidFrame'
}
$commands = 0
foreach ($key in $sites.Keys) {
    $calls = @(foreach ($n in (Member $key).DescendantNodes()) {
        if ($n -is [InvocationExpressionSyntax] -and $n.Expression -is [MemberAccessExpressionSyntax] -and
            $n.Expression.Expression.ToString() -ceq 'shotCapture') { $n.Expression.Name.Identifier.ValueText }
    })
    if (($calls -join ' ') -cne $sites[$key]) { throw "Capture commands: $key $calls" }
    $commands += $calls.Count
}
if ((Member CaptureLocalPlayerShot).ToString() -cnotmatch 'finally\s*\{\s*shotCapture\.Exit\(\);\s*\}' -or
    (Member TickPlayerShotProduction).Body.Statements[0].ToString() -cne 'if (playerShotProductionActive || playerShotCaptureActive) return;') {
    throw 'Missing capture finally or production tick gate'
}

$lifecyclePath = Join-Path $src 'Gameplay/Combat/EtgMultiplayerPlayerShotLifecycleCountersCore.cs'
$lifecycle = [IO.File]::ReadAllText($lifecyclePath)
$lifecycleCore = @((Parse-Source $lifecycle $lifecyclePath).Members.Members | Where-Object {
    $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PlayerShotLifecycleCountersCore'
})
if ($lifecycleCore.Count -ne 1) { throw 'Expected one lifecycle ID owner' }
# The ID cursor belongs to the same leased state the production port sees;
# the fixture may seed it through the real recovery API, never a shadow field.
function Capture-Tokens($node) { $node.DescendantTokens().Text -join '' }
$ports = @($units[$weapons].DescendantNodes() | Where-Object {
    $_ -is [StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PlayerShotProductionPort' -and
    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($ports.Count -ne 1 -or
    !(Capture-Tokens $ports[0]).Contains('privatereadonlyEtgMultiplayerPluginhost;internalPlayerShotProductionPort(EtgMultiplayerPluginhost){this.host=host;}') -or
    !(Capture-Tokens $ports[0]).Contains('internalEtgMultiplayer.PlayerShotLifecycleCountersCoreLifecycle{get{returnhost.playerShotLifecycleCounters;}}') -or
    (Capture-Tokens (Member playerShotLifecycleCounters)) -cne 'privatereadonlyPlayerShotLifecycleCountersCoreplayerShotLifecycleCounters=newPlayerShotLifecycleCountersCore();') {
    throw 'ID port no longer binds the actual per-plugin lifecycle owner'
}
$prepTokens = Capture-Tokens (Member PreparePlayerShotProduction)
$nativeTokens = Capture-Tokens (Member CapturePlayerShotNative)
if (!$prepTokens.Contains('if(playerShotIdNamespace.valid&&!SamePlayerShotIdNamespace(playerShotIdNamespace,context))p.Lifecycle.BeginNewIdNamespace();') -or
    (Capture-Tokens (Member ClearPlayerShotProduction)).Contains('BeginNewIdNamespace(') -or
    !$nativeTokens.Contains('uintreservedAudioWire=ProjectileAudioReservedWire(projectile);') -or
    !$nativeTokens.Contains('shot.frame.id=reservedAudioWire!=0?reservedAudioWire:playerShotLifecycleCounters.AllocateShotId();') -or
    !$nativeTokens.Contains('if(reservedAudioWire==0&&!shotCapture.CheckNextId(playerShotLifecycleCounters.CurrentId))return;')) {
    throw 'ID exhaustion, namespace reset or native allocation ownership changed'
}
'W1-12 source gates: real ID owner and port; seven capture escape negatives rejected'
function Owned($type,[string]$name) {
    $hits = @($type.Members | Where-Object {
        if ($_ -is [FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
        else { $_.Identifier.ValueText -ceq $name }
    })
    if ($hits.Count -ne 1) { throw "Missing or ambiguous $($type.Identifier.ValueText).$name" }
    $hits[0].ToString()
}
$flow = @($units[$production].Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerShotProductionFlow' })
if ($flow.Count -ne 1) { throw 'Expected standalone PlayerShotProductionFlow' }
$weapon = $ports[0].Parent
$hostNames = @('shotCapture','ShotProduction','playerShotProductionContext','playerShotProduction','productionPool','PlayerShotProductionCapacity',
    'PlayerShotProductionContext','PlayerShotProductionTarget','PlayerShotRoute','PlayerShotProductionEntry',
    'ClearPlayerShotProduction','BeginPlayerShotCapture','PlayerShotTrackedByWorld','PlayerShotProductionContextCurrent',
    'RegisterPlayerShotProduction','PlayerShotProductionEntryCurrent','RemovePlayerShotProduction') + $targets
$hostMembers = @(foreach($name in $hostNames) { Owned $weapon $name })
$hostMembers += @(foreach($name in 'CaptureLocalPlayerShot','CapturePlayerShotNative','PlayerShotCaptureCurrent','playerShotLifecycleCounters','PlayerShotRecordSize','PlayerShotModel','PlayerShotKey') {
    (Member $name).ToString()
})
$portMembers = foreach($name in ('host PlayerShotProductionPort CreateEntry LocalShot ModelAnchor MaxPeers PlayerShotRecordSize ProjectileSnapshotInterval Started GameOver Settled Session Participant Epoch Lifetime IsClient Hosting Blocked TransportReady MySlot MyFloor HostFloor ManualPeer Verbose LocalOwner Lifecycle PendingEnds ReplayCount Pool EntryCount ContainsEntry AddEntry RemoveEntry TryEntry ContainsLocal ClearLocal AddLocal RemoveLocal TryLocal ClearReplays RemoveReplay SetReplay FindPeer FindRemote LocalOriginBinding RemoteIdentityAdmitted PeerBySlot PrepareOwner OwnerCurrent VitalsReady Log WorldTracks Finite SourceMillisNow ModelLegacy' -split ' ')) {
    Owned $ports[0] $name
}
$hostMembers += 'internal struct PlayerShotProductionPort {' + ($portMembers -join [char]10) + '}'
$flowNames = 'ShotCaptureCore shotCapture CheckNextId Exit RecordCapacityDrop RecordInvalidFrame Context Route Target PlayerShotCaptureBudget PlayerShotLocalCapacity PlayerShotProductionCapacity PlayerShotCaptureCandidate playerShotCaptureCandidates queuedPlayerShotCaptures playerShotCaptureRemaining playerShotCaptureBudgetAt playerShotProductionDeferred PlayerShotIdNamespace playerShotIdNamespace playerShotProductionContext playerShotLocalReserved playerShotProductionHead playerShotProductionTail playerShotRelayCounts fallbackTargets playerShotAcceptedRecipients playerShotEndQueues playerShotEndFirstSlot PendingPlayerShotEnd PlayerShotEndQueue SamePlayerShotIdNamespace ClearPlayerShotProduction PreparePlayerShotProduction RefreshPlayerShotCaptureBudget BeginPlayerShotCapture CapturePlayerShotProductionContext PlayerShotProductionContextCurrent PlayerShotTrackedByWorld beginCaptureDiagReasons LogBeginCaptureReject PruneStalePlayerShotRecipients CapturePlayerShotTarget PlayerShotPeerUnchanged PlayerShotTargetIdentityCurrent PlayerShotRecipient CapturePlayerShotTargets AcceptedPlayerShotTarget AddPlayerShotProduction RegisterPlayerShotProduction PlayerShotProductionEntryCurrent RemovePlayerShotProduction SamePlayerShotTarget' -split ' '
$flowMembers = foreach($name in (@($flowNames) + $targets)) { Owned $flow[0] $name }
$entry = Owned $flow[0] Entry
# Instrument the real pool (only counters and a one-shot observation). Actual
# storage, ticket identity, reserve/abort/recycle and linked-list code are unchanged.
foreach($probe in @(
    @('public class Pool','public int reserves, aborted, unpinned, publishes; public Action onWarm;'),
    @('public void Warm()','var observer = onWarm; onWarm = null; if (observer != null) observer();'),
    @('public Entry Reserve(ulong key, bool local)','reserves++;'),
    @('public void AbortReserved(EntryTicket t)','aborted++;'),
    @('public void Unpin(EntryTicket t)','unpinned++;'),
    @('public void Publish(Entry e)','publishes++;')
)) {
    $rx = [regex]::new([regex]::Escape($probe[0]) + '\s*\{')
    if ($rx.Matches($entry).Count -ne 1) { throw "Missing or ambiguous pool observation: $($probe[0])" }
    $at = $rx.Match($entry).Index + $rx.Match($entry).Length
    $entry = $entry.Insert($at, [Environment]::NewLine + $probe[1])
}
$flowProbe = @"
internal object FixtureGate { get { return shotCapture; } }
internal int FixtureRemaining { get { return playerShotCaptureRemaining; } set { playerShotCaptureRemaining = value; } }
internal int FixtureReserved { get { return playerShotLocalReserved; } set { playerShotLocalReserved = value; } }
internal float FixtureBudgetAt { get { return playerShotCaptureBudgetAt; } }
internal int FixtureQueueCount { get { return queuedPlayerShotCaptures.Count; } }
internal int FixtureCandidateCount { get { return playerShotCaptureCandidates.Count; } }
internal Projectile FixtureNextCandidate { get { return playerShotCaptureCandidates.Peek().projectile; } }
internal int FixtureNamespaceFloor { get { return playerShotIdNamespace.floor; } }
internal bool FixtureLinksCleared { get { return playerShotProductionHead == null && playerShotProductionTail == null && playerShotProductionCursor == null; } }
internal void FixtureSeedScanCursor() { playerShotProductionCursor = playerShotProductionHead; playerShotRescanCursor = 3; }
internal bool FixtureCursorCleared { get { return playerShotRescanCursor == 0; } }
"@
$fixture = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
using Port = EtgMultiplayerPlugin.PlayerShotProductionPort;
using Peer = EtgMultiplayerPlugin.Peer;
using PlayerController = EtgMultiplayerPlugin.PlayerController;
using GameManager = EtgMultiplayerPlugin.GameManager;
using Projectile = EtgMultiplayerPlugin.Projectile;
using PeerHandle = System.Int32;
using PlayerShotOwnerLease = EtgMultiplayerPlugin.PlayerShotOwnerLease;
using PlayerShotProductionContext = EtgMultiplayerPlugin.PlayerShotProductionContext;
using PlayerShotProductionTarget = EtgMultiplayerPlugin.PlayerShotProductionTarget;
using PlayerShotRoute = EtgMultiplayerPlugin.PlayerShotRoute;
using CompatShotShell = EtgMultiplayerPlugin.CompatShotShell;
using Time = EtgMultiplayerPlugin.Time;
public sealed class EtgMultiplayerPlugin
{
    // Native rendering and local test session endpoints only; capture state and tickets are production.
    internal static class Time { public static float unscaledTime; }
    private const float ProjectileSnapshotInterval = 0.05f;
    private const int MaxPeers = 3;
    internal sealed class PlayerController { }
    internal sealed class GameManager {
        public static readonly GameManager Instance = new GameManager();
        public static bool HasInstance { get { return true; } }
        public readonly PlayerController PrimaryPlayer = new PlayerController();
        public bool IsLoadingLevel;
    }
    internal class Projectile {
        public object Owner = GameManager.Instance.PrimaryPlayer;
        public Projectile gameObject { get { return this; } }
        public bool activeInHierarchy = true;
        public T GetComponent<T>() where T:class { return null; }
    }
    uint ProjectileAudioReservedWire(Projectile p) { return 0; }
    void ProjectileAudioBirth(Projectile p,uint shot) {}
    internal class Peer {
        public int handle, assignedSlot;
        public uint originBinding, connectionGeneration;
        public Guid participantId;
        public bool playerShotShell, recoveryRequired, transportRecoveryPending;
    }
    class BeamController { }
    class tk2dBaseSprite { public object Collection; }
    class tk2dTiledSprite : tk2dBaseSprite { }
    internal struct Color32 {}
    internal class NetworkProjectile { public int kind, template, module, variant; public uint id; public Projectile projectile; }
    internal class PlayerShot {
        public PlayerShotOwnerLease ownerLease;
        public NetworkProjectile frame = new NetworkProjectile();
        public bool derivedVisual, shell, fallbackFormat, fallbackEligible;
        public float replayUntil, height;
        public ulong productionLease;
        public Color32 color;
    }
    internal class PlayerShotOwnerLease { public object lifetime; }
    readonly PlayerShotOwnerLease localPlayerShotOwner = new PlayerShotOwnerLease();
    readonly object playerShotLifetime = new object();
    EtgMultiplayerPlugin() { localPlayerShotOwner.lifetime = playerShotLifetime; }
    struct LinearShotModel {
        internal void Seed(float at,float x,float y,float z,float vx,float vy) { throw new NotSupportedException("native model"); }
        internal float Deviation(float x,float y,float at) { throw new NotSupportedException("native model"); }
    }
    static void ResetTeammateShot(PlayerShot shot, object target, int slot, bool local) { shot.frame.projectile = null; shot.ownerLease = null; }
    readonly Dictionary<Projectile,PlayerShot> localPlayerShots = new Dictionary<Projectile,PlayerShot>();
    readonly Dictionary<Projectile,int> firedShotSources = new Dictionary<Projectile,int>();
    readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>();
    readonly Dictionary<uint,float> pendingPlayerShotEnds = new Dictionary<uint,float>();
    readonly Dictionary<int,Peer> peers = new Dictionary<int,Peer>(), remotePlayers = new Dictionary<int,Peer>();
    sealed class ProjectileWorld {
        public readonly Dictionary<Projectile,int> hostProjectileIds = new Dictionary<Projectile,int>(), remoteProjectileIds = new Dictionary<Projectile,int>();
    }
    readonly ProjectileWorld projectilesState = new ProjectileWorld();
    readonly Guid wireSessionId = Guid.NewGuid(), participantId = Guid.NewGuid();
    uint sessionEpoch = 1;
    int floor = 1, mySlot = 1, manualPeer;
    int myFloor { get { return floor; } }
    int hostFloorCounter { get { return floor; } }
    bool IsClient, ClientRecoveryBlocked, gameOverRequested, settlementFinalized, verboseLogs;
    bool hosting = true, TransportReady = true;
    static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
    static uint SourceMillisNow() { return (uint)(Time.unscaledTime * 1000f); }
    uint LocalOriginBinding() { return 1; }
    bool RemoteIdentityAdmitted(int slot,uint binding,Peer peer) { throw new NotSupportedException("remote route"); }
    Peer FindPeerBySlot(int slot) { return null; }
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease owner) { return ReferenceEquals(localPlayerShotOwner,owner); }
    void LogBoth(string msg) { }
    int playerShotForeignOwner, playerShotBeamSkipped;
    int playerShotNotReady, playerShotUnresolved, playerShotTiledCaptured, logged;
    bool sessionStarted = true, valid = true;
    Action native;
    bool PrepareLocalPlayerShotOwner() { return true; }
    bool LocalVitalsReady() { return true; }
    bool TakeShotDropLog() { return true; }
    void WriteShotDropLog(string phase, string message) {
        Check(phase == "production-capture" && message == "fixture" && playerShotCaptureActive, "gate held through catch: " + message);
        logged++;
    }
    void ApplyPlayerShotRange(Projectile p) { if (native != null) native(); }
    bool ShadowDrawsPlayerShot(object player, Projectile p) { return false; }
    void TrackCoopPastDuelShadowProjectile(Projectile p) { }
    tk2dBaseSprite PlayerShotSprite(Projectile p) { return null; }
    NetworkProjectile DescribePlayerShot(Projectile p) { return null; }
    void NoteUnknownPlayerShotBody(Projectile p) { }

    const int CloneShotSource820 = 820, NoRemoteGun = -1;
    internal static class CompatShotShell { /* REAL_SHELL_KIND */ }
    class Map { public object ShadowGun(int fired) { return null; } }
    Map pickupWireMap;
    int PlayerShotSourceId(Projectile p) { return -1; }
    static void ReadLocalPlayerShot(PlayerShot shot) { }
    bool PlayerShotLocalFrameValid(PlayerShot shot) { return valid; }
    void WatchProjectile(Projectile p) { }
    void RetireLocalPlayerShotWithoutReplay(PlayerShotProductionFlow.Entry.EntryTicket t, float now) { throw new NotSupportedException("native replay"); }
    void ShotMakeLog(bool local, NetworkProjectile shot) { }

    static int checks;
    static void Check(bool condition, string reason) {
        if (!condition) throw new InvalidOperationException(reason);
        checks++;
    }
    void Counts(long ids, long drops, long invalid) {
        Check(playerShotIdExhausted == ids && playerShotProductionCapacityDrops == drops &&
            playerShotProductionInvalidFrames == invalid, "wrong classification " + ids + "/" + drops + "/" + invalid);
    }
    void Capture() { CaptureLocalPlayerShot(new Projectile()); }

    public static int Run() {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        Check(!ReferenceEquals(a.ShotProduction.FixtureGate, b.ShotProduction.FixtureGate) && !a.playerShotCaptureActive && !b.playerShotCaptureActive, "independent gates");
        Check(a.ShotProduction.FixtureRemaining == 128 && float.IsNaN(a.ShotProduction.FixtureBudgetAt), "capture defaults");
        a.Counts(0,0,0);
        b.Counts(0,0,0);
        var nested = new Projectile();
        a.native = delegate {
            a.native = null;
            Check(a.playerShotCaptureActive && !b.playerShotCaptureActive && a.ShotProduction.FixtureRemaining == 127, "native entry");
            b.Capture();
            a.CaptureLocalPlayerShot(nested);
            a.CaptureLocalPlayerShot(nested);
            Check(a.playerShotCaptureActive && a.ShotProduction.FixtureRemaining == 127 && a.productionPool.reserves == 0, "nested acquisition refused");
            Check(a.ShotProduction.playerShotProductionDeferred == 1 && a.ShotProduction.FixtureQueueCount == 1 &&
                a.ShotProduction.FixtureNextCandidate == nested, "single deferred candidate");
            Check(b.productionPool.publishes == 1 && !b.playerShotCaptureActive, "second instance runs");
            a.ClearPlayerShotProduction();
            Check(a.playerShotCaptureActive && a.playerShotProductionContext == null &&
                a.ShotProduction.FixtureCandidateCount == 0 && a.ShotProduction.FixtureQueueCount == 0, "clear cannot release outer capture");
            throw new InvalidOperationException("fixture");
        };
        a.Capture();
        Check(a.logged == 1 && !a.playerShotCaptureActive && a.productionPool.reserves == 0, "exception finally");
        a.Counts(0,0,0);

        a.playerShotLifecycleCounters.ResumeRecoveredId(uint.MaxValue - 1);
        a.Capture();
        Check(a.playerShotLifecycleCounters.CurrentId == uint.MaxValue && a.productionPool.publishes == 1 && !a.playerShotCaptureActive, "last legal ID and normal finally");
        a.ShotProduction.FixtureReserved = PlayerShotProductionFlow.PlayerShotLocalCapacity;
        a.Capture();
        a.Counts(1,0,0);
        Check(a.productionPool.reserves == 1 && a.ShotProduction.FixtureRemaining == 126, "ID precedes capacity and budget");
        a.ShotProduction.FixtureReserved = a.playerShotProduction.Count;
        a.ShotProduction.FixtureSeedScanCursor(); a.ClearPlayerShotProduction();
        Check(a.ShotProduction.FixtureLinksCleared && a.ShotProduction.FixtureCursorCleared && a.playerShotProduction.Count == 0, "clear retires actual links and cursor");
        a.Capture();
        a.Counts(2,0,0);
        Check(a.playerShotLifecycleCounters.CurrentId == uint.MaxValue && a.productionPool.reserves == 1, "same namespace stays exhausted");
        a.floor++;
        bool observedReset = false;
        a.productionPool.onWarm = delegate {
            observedReset = a.playerShotLifecycleCounters.CurrentId == 0 && a.ShotProduction.FixtureNamespaceFloor == a.floor && a.playerShotProductionContext == null;
        };
        a.Capture();
        Check(observedReset && a.playerShotLifecycleCounters.CurrentId == 1 && a.productionPool.publishes == 2, "namespace reset before warm and publication");
        a.native = delegate { a.playerShotLifecycleCounters.ResumeRecoveredId(uint.MaxValue); };
        a.Capture();
        a.native = null;
        a.Counts(3,0,0);
        Check(!a.playerShotCaptureActive && a.playerShotLifecycleCounters.CurrentId == uint.MaxValue && a.productionPool.reserves == 2, "native recheck before reserve");

        a.floor++;
        a.ShotProduction.FixtureReserved = PlayerShotProductionFlow.PlayerShotLocalCapacity + a.playerShotProduction.Count;
        a.Capture();
        a.Counts(3,1,0);
        a.ShotProduction.FixtureReserved = a.playerShotProduction.Count;
        for (uint i=0; i<PlayerShotProductionFlow.PlayerShotProductionCapacity; i++) a.playerShotProduction.Add(i,null);
        a.Capture();
        a.playerShotProduction.Clear();
        a.Counts(3,2,0);
        a.ShotProduction.FixtureRemaining = 0;
        a.Capture();
        Check(!a.playerShotCaptureActive && a.ShotProduction.playerShotProductionDeferred == 2 && a.ShotProduction.FixtureRemaining == 0, "empty budget defers");
        a.ShotProduction.FixtureReserved = PlayerShotProductionFlow.PlayerShotLocalCapacity - 1;
        a.Capture();
        a.Counts(3,3,0);
        Check(a.ShotProduction.FixtureQueueCount == 1 && a.productionPool.reserves == 2, "queue capacity drops without reserve");
        a.ShotProduction.FixtureReserved = a.playerShotProduction.Count;
        Time.unscaledTime = ProjectileSnapshotInterval;
        var reserveLocals = a.productionPool.freeLocalShots.ToArray(); a.productionPool.freeLocalShots.Clear();
        a.Capture();
        a.Counts(3,4,0);
        Check(!a.playerShotCaptureActive && a.playerShotLifecycleCounters.CurrentId == 0 && a.ShotProduction.FixtureRemaining == 127, "refresh then denied reservation");
        for (int i=reserveLocals.Length-1;i>=0;--i) a.productionPool.freeLocalShots.Push(reserveLocals[i]);
        a.valid = false;
        a.Capture();
        a.Counts(3,4,1);
        Check(!a.playerShotCaptureActive && a.playerShotLifecycleCounters.CurrentId == 1 && a.productionPool.publishes == 2 &&
            a.productionPool.aborted == 3 && a.productionPool.unpinned == 3, "invalid frame consumes ID, cleans up, no publish");
        a.ClearPlayerShotProduction();
        a.Counts(3,4,1);
        b.Counts(0,0,0);
        Check(!b.playerShotCaptureActive && b.playerShotLifecycleCounters.CurrentId == 1 && b.ShotProduction.FixtureRemaining == 127, "isolated after clear");
        return checks;
    }
'@
$shellPath = Join-Path $src 'Networking/EtgMultiplayerCompatShotShellWire.cs'
$shellType = @((Parse-Source ([IO.File]::ReadAllText($shellPath)) $shellPath).Members.Members | Where-Object {
    $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CompatShotShell'
})
if ($shellType.Count -ne 1) { throw 'Expected production shell wire constants' }
$fixture = $fixture.Replace('/* REAL_SHELL_KIND */', (Owned $shellType[0] Kind))
$source = @($fixture, ($hostMembers -join [char]10), '}', 'internal sealed class PlayerShotProductionFlow {', ($flowMembers -join [char]10), $entry, $flowProbe, '}', $lifecycleCore[0].ToString(), '}') -join [char]10
$tree = [CSharpSyntaxTree]::ParseText($source, $options, 'capture.cs')
$refs = [MetadataReference[]]@(foreach ($p in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
    [MetadataReference]::CreateFromFile($p)
})
$settings = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary)
$assembly = [CSharpCompilation]::Create('Capture_' + [guid]::NewGuid().ToString('N'), [SyntaxTree[]]@($tree), $refs, $settings)
$memory = [IO.MemoryStream]::new()
try {
    $result = $assembly.Emit($memory)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $type = [Reflection.Assembly]::Load($memory.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $count = $type.GetMethod('Run').Invoke($null,$null)
} finally { $memory.Dispose() }
"PASS T3-P2-W1-12 CSharp5 in-memory checks=$count failures=0 src=$($files.Count) fields=4 commands=$commands externalWrites=0 refOut=0 mutableEscapes=0 negatives=$($negative.Count)"
