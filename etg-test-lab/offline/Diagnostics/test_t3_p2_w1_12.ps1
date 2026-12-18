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

$projection = $targets + @(
    'ShotCaptureCore','shotCapture','PlayerShotCaptureBudget','PlayerShotLocalCapacity','PlayerShotProductionCapacity',
    'PlayerShotCaptureCandidate','playerShotCaptureCandidates','queuedPlayerShotCaptures','playerShotCaptureRemaining',
    'playerShotCaptureBudgetAt','playerShotProductionDeferred','PlayerShotIdNamespace','playerShotIdNamespace',
    'playerShotProductionContext','playerShotLocalReserved','playerShotProduction','playerShotProductionHead',
    'SamePlayerShotIdNamespace','ClearPlayerShotProduction','PreparePlayerShotProduction','RefreshPlayerShotCaptureBudget',
    'BeginPlayerShotCapture','nextPlayerShotId','CaptureLocalPlayerShot','CapturePlayerShotNative','PlayerShotCaptureCurrent'
)
$real = foreach ($name in $projection) { (Member $name).ToString() }
$fixture = @'
using System;
using System.Collections.Generic;

public sealed class CaptureFixture
{
    // Only the adjacent Unity, pool and session collaborators are stand-ins.
    static class Time { public static float unscaledTime; }
    const float ProjectileSnapshotInterval = 0.05f;
    sealed class GameManager {
        public static readonly GameManager Instance = new GameManager();
        public readonly object PrimaryPlayer = new object();
    }
    class Projectile {
        public object Owner = GameManager.Instance.PrimaryPlayer;
        public Projectile gameObject { get { return this; } }
        public bool activeInHierarchy = true;
        public T GetComponent<T>() where T:class { return null; }
    }
    class BeamController { }
    class tk2dBaseSprite { public object Collection; }
    class tk2dTiledSprite : tk2dBaseSprite { }
    class NetworkProjectile { public int kind, template, module, variant; public uint id; public Projectile projectile; }
    class PlayerShot {
        public PlayerShotOwnerLease ownerLease;
        public NetworkProjectile frame = new NetworkProjectile();
        public bool derivedVisual, shell;
    }
    class PlayerShotOwnerLease { public object lifetime; }
    readonly PlayerShotOwnerLease localPlayerShotOwner = new PlayerShotOwnerLease();
    object playerShotLifetime;
    class PlayerShotProductionContext {
        public int slot, floor; public uint epoch, binding; public Guid session;
        public object player = GameManager.Instance.PrimaryPlayer;
        public void ClearReplayEntries() { }
    }
    class Ticket { public bool Matches(CaptureFixture owner) { return true; } }
    class PlayerShotProductionEntry {
        public PlayerShotProductionEntry orderNext;
        public readonly Ticket Ticket = new Ticket();
        public readonly PlayerShot local = new PlayerShot();
        public bool ended;
    }
    class Pool {
        public bool full;
        public int reserves, aborted, unpinned;
        public Action onWarm;
        public void Warm() { if (onWarm != null) onWarm(); }
        public PlayerShotProductionEntry Reserve(uint key, bool local) {
            reserves++;
            return full ? null : new PlayerShotProductionEntry();
        }
        public void AbortReserved(Ticket ticket) { aborted++; }
        public void Unpin(Ticket ticket) { unpinned++; }
    }
    readonly Pool productionPool = new Pool();
    readonly Dictionary<Projectile,PlayerShot> localPlayerShots = new Dictionary<Projectile,PlayerShot>();
    readonly Dictionary<Projectile,int> firedShotSources = new Dictionary<Projectile,int>();
    readonly List<int> pendingPlayerShotReplays = new List<int>(), pendingPlayerShotEnds = new List<int>();
    readonly List<int>[] playerShotEndQueues = new List<int>[0];
    readonly object[] fallbackTargets = new object[0];
    int floor = 1, playerShotEndFirstSlot, playerShotEndRetrySlot, playerShotForeignOwner, playerShotBeamSkipped;
    int playerShotNotReady, playerShotUnresolved, playerShotTiledCaptured, logged, published;
    float playerShotTimer;
    bool sessionStarted = true, valid = true;
    Action native;
    PlayerShotProductionContext CapturePlayerShotProductionContext() { return new PlayerShotProductionContext { floor = floor }; }
    bool PlayerShotProductionContextCurrent(PlayerShotProductionContext c) { return c != null && c.floor == floor; }
    bool PrepareLocalPlayerShotOwner() { return true; }
    bool LocalVitalsReady() { return true; }
    bool PlayerShotTrackedByWorld(Projectile p) { return false; }
    void PruneStalePlayerShotRecipients() { }
    void LogBeginCaptureReject(string why, Projectile p) { }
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
    uint PlayerShotKey(int slot, uint id) { return id; }
    const int CloneShotSource820 = 820, NoRemoteGun = -1;
    static class CompatShotShell { public const int Kind = 1; }
    class Map { public object ShadowGun(int fired) { return null; } }
    Map pickupWireMap;
    int PlayerShotSourceId(Projectile p) { return -1; }
    void ReadLocalPlayerShot(PlayerShot shot) { }
    bool PlayerShotLocalFrameValid(PlayerShot shot) { return valid; }
    bool RegisterPlayerShotProduction(PlayerShotProductionEntry entry, PlayerShotProductionContext c) { published++; return true; }
    void WatchProjectile(Projectile p) { }
    bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry e) { return true; }
    void RetireLocalPlayerShotWithoutReplay(Ticket t, float now) { }
    void ShotMakeLog(bool local, NetworkProjectile shot) { }
    void RemovePlayerShotProduction(Ticket t) { }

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
        var a = new CaptureFixture();
        var b = new CaptureFixture();
        Check(!ReferenceEquals(a.shotCapture, b.shotCapture) && !a.playerShotCaptureActive && !b.playerShotCaptureActive, "independent gates");
        Check(a.playerShotCaptureRemaining == 128 && float.IsNaN(a.playerShotCaptureBudgetAt), "capture defaults");
        a.Counts(0,0,0);
        b.Counts(0,0,0);
        var nested = new Projectile();
        a.native = delegate {
            a.native = null;
            Check(a.playerShotCaptureActive && !b.playerShotCaptureActive && a.playerShotCaptureRemaining == 127, "native entry");
            b.Capture();
            a.CaptureLocalPlayerShot(nested);
            a.CaptureLocalPlayerShot(nested);
            Check(a.playerShotCaptureActive && a.playerShotCaptureRemaining == 127 && a.productionPool.reserves == 0, "nested acquisition refused");
            Check(a.playerShotProductionDeferred == 1 && a.queuedPlayerShotCaptures.Count == 1 &&
                a.playerShotCaptureCandidates.Peek().projectile == nested, "single deferred candidate");
            Check(b.published == 1 && !b.playerShotCaptureActive, "second instance runs");
            a.ClearPlayerShotProduction();
            Check(a.playerShotCaptureActive && a.playerShotProductionContext == null &&
                a.playerShotCaptureCandidates.Count == 0 && a.queuedPlayerShotCaptures.Count == 0, "clear cannot release outer capture");
            throw new InvalidOperationException("fixture");
        };
        a.Capture();
        Check(a.logged == 1 && !a.playerShotCaptureActive && a.productionPool.reserves == 0, "exception finally");
        a.Counts(0,0,0);

        a.nextPlayerShotId = uint.MaxValue - 1;
        a.Capture();
        Check(a.nextPlayerShotId == uint.MaxValue && a.published == 1 && !a.playerShotCaptureActive, "last legal ID and normal finally");
        a.playerShotLocalReserved = PlayerShotLocalCapacity;
        a.Capture();
        a.Counts(1,0,0);
        Check(a.productionPool.reserves == 1 && a.playerShotCaptureRemaining == 126, "ID precedes capacity and budget");
        a.playerShotLocalReserved = 0;
        a.ClearPlayerShotProduction();
        a.Capture();
        a.Counts(2,0,0);
        Check(a.nextPlayerShotId == uint.MaxValue && a.productionPool.reserves == 1, "same namespace stays exhausted");
        a.floor++;
        bool observedReset = false;
        a.productionPool.onWarm = delegate {
            observedReset = a.nextPlayerShotId == 0 && a.playerShotIdNamespace.floor == a.floor && a.playerShotProductionContext == null;
        };
        a.Capture();
        Check(observedReset && a.nextPlayerShotId == 1 && a.published == 2, "namespace reset before warm and publication");
        a.native = delegate { a.nextPlayerShotId = uint.MaxValue; };
        a.Capture();
        a.native = null;
        a.Counts(3,0,0);
        Check(!a.playerShotCaptureActive && a.nextPlayerShotId == uint.MaxValue && a.productionPool.reserves == 2, "native recheck before reserve");

        a.floor++;
        a.playerShotLocalReserved = PlayerShotLocalCapacity;
        a.Capture();
        a.Counts(3,1,0);
        a.playerShotLocalReserved = 0;
        for (uint i=0; i<PlayerShotProductionCapacity; i++) a.playerShotProduction.Add(i,null);
        a.Capture();
        a.playerShotProduction.Clear();
        a.Counts(3,2,0);
        a.playerShotCaptureRemaining = 0;
        a.Capture();
        Check(!a.playerShotCaptureActive && a.playerShotProductionDeferred == 2 && a.playerShotCaptureRemaining == 0, "empty budget defers");
        a.playerShotLocalReserved = PlayerShotLocalCapacity - 1;
        a.Capture();
        a.Counts(3,3,0);
        Check(a.queuedPlayerShotCaptures.Count == 1 && a.productionPool.reserves == 2, "queue capacity drops without reserve");
        a.playerShotLocalReserved = 0;
        Time.unscaledTime = ProjectileSnapshotInterval;
        a.productionPool.full = true;
        a.Capture();
        a.Counts(3,4,0);
        Check(!a.playerShotCaptureActive && a.nextPlayerShotId == 0 && a.playerShotCaptureRemaining == 127, "refresh then denied reservation");
        a.productionPool.full = false;
        a.valid = false;
        a.Capture();
        a.Counts(3,4,1);
        Check(!a.playerShotCaptureActive && a.nextPlayerShotId == 1 && a.published == 2 &&
            a.productionPool.aborted == 3 && a.productionPool.unpinned == 3, "invalid frame consumes ID, cleans up, no publish");
        a.ClearPlayerShotProduction();
        a.Counts(3,4,1);
        b.Counts(0,0,0);
        Check(!b.playerShotCaptureActive && b.nextPlayerShotId == 1 && b.playerShotCaptureRemaining == 127, "isolated after clear");
        return checks;
    }
'@
$source = $fixture + [Environment]::NewLine + ($real -join [Environment]::NewLine) + '}'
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
    $type = [Reflection.Assembly]::Load($memory.ToArray()).GetType('CaptureFixture', $true)
    $count = $type.GetMethod('Run').Invoke($null,$null)
} finally { $memory.Dispose() }
"PASS T3-P2-W1-12 CSharp5 in-memory checks=$count failures=0 src=$($files.Count) fields=4 commands=$commands externalWrites=0 refOut=0 mutableEscapes=0 negatives=$($negative.Count)"
