#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$BaselineRevision = '50f973a8',
    [string]$ProductRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 120)][int]$TimeoutSeconds = 90
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = (Resolve-Path -LiteralPath $ProductRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct child of TEMP.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$owned = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @(
    'native-create-part33-root-same-collection',
    'native-create-reuses-one-link',
    'native-create-default-material',
    'native-create-tesla-material',
    'native-create-damages-players-material',
    'native-create-tesla-only-on-first-link',
    'link-29-missing-black-bullet',
    'link-330-zero-black-bullet',
    'native-clear-unregisters-before-despawn',
    'native-clear-then-fresh-link-new-id',
    'native-owner-foreign-rejected',
    'native-owner-not-ready-rejected',
    'part0-same-collection-not-displaced',
    'part2-first-child-regression',
    'part32-child-boundary',
    'invalid-part34-rejected',
    'invalid-part33-nan-black-bullet',
    'invalid-part33-infinite-color-power',
    'invalid-part33-out-of-range-material',
    'same-sequence-material-conflict',
    'same-sequence-vertex-conflict',
    'part33-fragment-assembly',
    'part33-expiry-and-end',
    'part33-floor-mismatch',
    'part33-refresh-refused'
)
# The pre-fix 50f973a8 product has no UpdateLinkToProjectile postfix, no ClearLink
# prefix, a 56-byte header without the part33 material fields, and a part bound of
# 32.  Exactly these 16 of the 25 cases must therefore fail on the baseline.  The
# remaining 9 are genuine shared behaviour (part indexing up to part32, invalid-input
# rejection) or an observation that legitimately holds when no hook fires; they must
# keep passing, otherwise the run is not a controlled comparison.
$baselineExpectedFailures = @(
    'native-create-part33-root-same-collection',
    'native-create-reuses-one-link',
    'native-create-default-material',
    'native-create-tesla-material',
    'native-create-damages-players-material',
    'link-29-missing-black-bullet',
    'link-330-zero-black-bullet',
    'native-clear-unregisters-before-despawn',
    'native-clear-then-fresh-link-new-id',
    'part0-same-collection-not-displaced',
    'same-sequence-material-conflict',
    'same-sequence-vertex-conflict',
    'part33-fragment-assembly',
    'part33-expiry-and-end',
    'part33-floor-mismatch',
    'part33-refresh-refused'
)
$result = [ordered]@{
    issue = 1131; status = 'INCOMPLETE'; control = $Control; sourceHead = $null; baselineRevision = $BaselineRevision
    outputDirectory = $Out
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    nativeUnity = $false; window = 'NOT_USED'; compileSuccess = $false; testExit = $null
    boundary = 'Actual ChainLightningModifier members (UpdateLinkToProjectile/ClearLink/ApplyLinearDamage/HandleDamageCooldown/DoDispersalParticles) extracted verbatim from decompiled source at runtime; the real product EtgMultiplayerPlayerMeshes.cs class body, World.HandleWorldEnvelope, PlayerShots resolver and the real 36-byte EnvelopeCodec are compiled unmodified; Harmony hooks are installed by the real InstallPlayerMeshHooks. Unity, tk2d, tk2dTiledSprite geometry, SpawnManager pooling and the Renderer/MeshFilter instancing rules are a CLR model, so this is offline source-level evidence only: no Unity, resource bundle, pixel, Steam or real-time claim.'
    baselineAdaptation = 'Baseline uses the fixed pre-fix 50f973a8 sources verbatim (no link hooks, 56B header, part bound 32). LINK_PART33 only chooses whether the fixture may name the new part33 fields; on the baseline those accessors report absence (NaN) instead of inventing a value. The run must fail exactly $baselineExpectedFailures and nothing else, so it is a missing-feature comparison, not a compile-error artifact.'
    commands = @(); cases = $cases; failures = @(); errors = @(); cleanup = 'NOT_ATTEMPTED'
}
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $owned.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $text = & git -C $project show "${BaselineRevision}:src/$Name" 2>$null
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline product: $Name" }
    return $text -join "`n"
}
function Root([string]$Text, [string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax errors: $Path" }
    return $tree.GetRoot()
}
function Span([string]$Text, [string]$Path, $Node, [string]$Name) {
    $spans.Add([ordered]@{file=$Path;member=$Name;start=$Node.Span.Start;length=$Node.Span.Length;
        line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    return $Text.Substring($Node.Span.Start, $Node.Span.Length)
}
function Members([string]$Text, [string]$Path, [string]$Class, [string[]]$Names) {
    $root = Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
    })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$Class" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0) { throw "Expected one member: $Path/$Class/$name" }
        foreach ($node in $nodes) { if ($seen.Add($node.Span.Start)) { Span $Text $Path $node $name } }
    }
}
function OptionalMembers([string]$Text, [string]$Path, [string]$Class, [string[]]$Names) {
    $root = Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
    })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$Class" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0) {
            Write-Output "BASELINE MEMBER SKIP $Path/$Class/$name"
            continue
        }
        foreach ($node in $nodes) { if ($seen.Add($node.Span.Start)) { Span $Text $Path $node $name } }
    }
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    $null = & git -C $project cat-file -e "${BaselineRevision}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline commit: $BaselineRevision" }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $selections = [ordered]@{
        'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
        'EtgMultiplayerPlayerShotLease.cs' = @('PlayerShotOwnerLease', 'playerShotOwners', 'playerShotLifetime',
            'PlayerShotPeer', 'PlayerShotOwnerContextCurrent', 'PlayerShotOwnerCurrent', 'TryPlayerShotOwner',
            'RetirePlayerShotOwner', 'DestroyPlayerShotVisual')
        # Whole-file inclusion: the mesh channel is compiled exactly as shipped, so
        # every member (capture, packet builder, receiver, tick/lease) is the real
        # product code and no member list can silently drop one.
        'EtgMultiplayerPlayerMeshes.cs' = '*'
        'EtgMultiplayerMod.cs' = @('Magic')
        # The receiver resolves a part33 frame through the product's own
        # template/module/variant lookup (ResolveProjectilePrefab -> ResolvePlayerShotPrefab),
        # never through a fixture-only map.  These are the real functions, extracted
        # verbatim; the fixture only supplies the PickupObjectDatabase/Gun boundary.
        'EtgMultiplayerPlayerShots.cs' = @('TryGunShotModule', 'GunShotProjectileAt',
            'ResolvePlayerShotPrefab', 'DescribeGunShot', 'DescribePlayerShot',
            'PlayerShotFrameMatches', 'PlayerShotSprite', 'PlayerShotKey')
        'EtgMultiplayerProjectiles.cs' = @('ProjectileMatches')
        # Receiver gate entry point: real envelopes through the real handler keep the
        # session/epoch/wire/floor/source decisions in product code.
        'EtgMultiplayerWorld.cs' = @('HandleWorldEnvelope')
    }
    $pieces = [Collections.Generic.List[string]]::new()
    if ($Control -eq 'Current') {
        $selections['EtgMultiplayerWorld.cs'] += @('TryReadWorldPayload','TryPrepareWorldEnvelope','DispatchWorldEnvelope')
        $selections['EtgMultiplayerWeapons.cs'] = @('NoRemoteGun','ToWireGunId','FromWireGunId','ResolveWireGun')
        $selections['EtgMultiplayerPacketValidation.cs'] = @('CopyPacket')
    }
    foreach ($file in $selections.Keys) {
        $text = Product $file
        if ($selections[$file] -eq '*') {
            # Whole class body, every member, verbatim, isolated with Roslyn so the
            # file's own using directives and namespace braces cannot be misread.
            $root = Root $text "src/$file"
            $classes = @($root.DescendantNodes() | Where-Object {
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and
                    ($_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin')
            })
            if ($classes.Count -ne 1) { throw "Expected one plugin class: $file" }
            $class = $classes[0]
            if ($class.OpenBraceToken.IsMissing -or $class.CloseBraceToken.IsMissing) {
                throw "Unterminated plugin class: $file"
            }
            $start = $class.OpenBraceToken.Span.End
            $length = $class.CloseBraceToken.SpanStart - $start
            if ($length -le 0) { throw "Empty plugin class body: $file" }
            $spans.Add([ordered]@{file="src/$file";member='<whole class body>';start=$start;length=$length;
                line=$class.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            $pieces.Add($text.Substring($start, $length))
            continue
        }
        $memberText = if ($Control -eq 'Baseline') {
            OptionalMembers $text "src/$file" 'EtgMultiplayerPlugin' $selections[$file]
        } else {
            Members $text "src/$file" 'EtgMultiplayerPlugin' $selections[$file]
        }
        foreach ($piece in $memberText) { $pieces.Add($piece) }
    }
    $sources = @()
    $sources += Generated 'PerfSupport.cs' @'
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void InstallPerfP2(HarmonyLib.Harmony harmony) { }
    }
}
'@
    $sources += Generated 'FixtureSupport.cs' @'
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public class Header : Attribute { public Header(string value) { } }
public class ShowInInspectorIf : Attribute { public ShowInInspectorIf(string name, bool value) { } }
public enum CoreDamageTypes { None = 0, Fire = 4, Ice = 8, Poison = 0x10 }
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Automatic, Charged }
    public ShootStyle shootStyle;
    public List<Projectile> projectiles = new List<Projectile>();
    public Projectile finalProjectile;
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public ProjectileVolleyData finalVolley;
}
public class ChargeProjectile { public Projectile Projectile; }
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class Gun : PickupObject
{
    public int PickupObjectId;
    public ProjectileVolleyData RawSourceVolley;
    public ProjectileVolleyData alternateVolley;
    public ProjectileModule singleModule;
}
public class PickupObject { }
public class PickupObjectTable
{
    public readonly List<Gun> Objects = new List<Gun>();
}
public class Coroutine { }
public partial class GameManager : UnityEngine.Object
{
    public PlayerController[] AllPlayers = new PlayerController[0];
    public static GameOptions Options = new GameOptions();
    public Coroutine StartCoroutine(System.Collections.IEnumerator routine) { return null; }
}
public class GameOptions { public enum GenericHighMedLowOption { VERY_LOW } public GenericHighMedLowOption ShaderQuality; }
public class GlobalDispersalParticleManager
{
    public static ParticleSystem GetSystemForPrefab(GameObject prefab) { return new ParticleSystem(); }
}
public static class BraveUtility
{
    public static bool LineIntersectsAABB(Vector2 p1, Vector2 p2, Vector2 bottomLeft, Vector2 dimensions,
        out Vector2 intersection)
    {
        intersection = Vector2.zero;
        return false;
    }
}
public class AIActor
{
    public bool IsNormalEnemy = true;
    public bool HasBeenEngaged = true;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public HealthHaver healthHaver = new HealthHaver();
    public static implicit operator bool(AIActor value) { return value != null; }
}
public class HealthHaver
{
    public bool IsAlive = true, IsVulnerable = true;
    public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types) { }
    public static implicit operator bool(HealthHaver value) { return value != null; }
}
public class tk2dSpriteAnimator
{
    public string CurrentClip;
}
public class WaitForSeconds { public WaitForSeconds(float seconds) { } }
public class ParticleSystem : UnityEngine.Object
{
    public float startSpeed, startSize, startLifetime;
    public Color startColor;
    public void Emit(EmitParams value, int count) { }
    public struct EmitParams
    {
        public Vector3 position, velocity;
        public float startSize, startLifetime;
        public Color startColor;
    }
}
public static class PickupObjectDatabase
{
    public static readonly PickupObjectTable Instance = new PickupObjectTable();
    public static readonly Dictionary<int, Gun> Guns = new Dictionary<int, Gun>();
    public static Gun GetById(int id)
    { Gun gun; return Guns.TryGetValue(id, out gun) ? gun : null; }
}
public class AiActorStub { }
namespace Dungeonator
{
    public static class FixtureVectors
    {
        public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static Vector3 WithZ(this Vector3 value, float depth) { return new Vector3(value.x, value.y, depth); }
    }
}
'@
    $sources += Generated 'ProductMembers.cs' ('using System; using System.Collections.Generic; using System.Globalization; using UnityEngine;' +
        'using System.Net; using HarmonyLib; using Dungeonator;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }')
    $boundaryText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerChainLinkMeshBoundary.cs'))
    $sources += Generated 'ChainLinkMeshBoundary.cs' $boundaryText
    $sources += Join-Path $PSScriptRoot 'NonBatchMeshTransport.cs'
    if ($Control -eq 'Current') {
        $sources += (Join-Path $PSScriptRoot 'MeshStockCatalogBoundary.cs'), (Join-Path $project 'src/EtgMultiplayerCompatBeamRelay.cs')
        $sources += (Join-Path $PSScriptRoot 'MeshEnvelopeBoundary.cs')
    }
    # Real protocol + reliable-stream sources: the envelope the receiver accepts is
    # the product's own 36-byte encoding, not a fixture re-implementation.
    $sources += Generated 'Protocol.cs' (Product 'EtgMultiplayerProtocol.cs')
    $sources += Generated 'ReliableStream.cs' (Product 'EtgMultiplayerReliableStream.cs')
    if ($pieces -match '\bPacketSlice\b') {
        $sources += Generated 'PacketSlice.cs' (Product 'EtgMultiplayerPacketSlice.cs')
    }
    $libraries = @()
    foreach ($file in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $file; $owned.Add($path)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $path
        $libraries += $path
    }
    $nativePath = Join-Path $NativeRoot 'ChainLightningModifier.cs'
    $nativeText = [IO.File]::ReadAllText($nativePath)
    $nativeMembers = Members $nativeText $nativePath 'ChainLightningModifier' @(
        'LinkVFXPrefab', 'UseForcedLinkProjectile', 'ForcedLinkProjectile', 'DamagesPlayers',
        'damageTypes', 'damagePerHit', 'damageCooldown',
        'UsesDispersalParticles', 'DispersalDensity', 'DispersalMinCoherency',
        'DispersalMaxCoherency', 'DispersalParticleSystemPrefab', 'DamagesEnemies',
        'm_frameLinkProjectile', 'm_extantLink', 'm_hasSetBlackBullet',
        'm_dispersalParticles', 'm_damagedEnemies')
    $nativeUpdate = Members $nativeText $nativePath 'ChainLightningModifier' @('UpdateLinkToProjectile')
    $nativeMembers += $nativeUpdate
    # UpdateLinkToProjectile calls ApplyLinearDamage/DoDispersalParticles; both are
    # extracted verbatim (with their cooldown coroutine) so the postfix is exercised
    # by the real body, not a code path with the damage/dispersal call cut out.
    $nativeMembers += Members $nativeText $nativePath 'ChainLightningModifier' @(
        'ApplyLinearDamage', 'HandleDamageCooldown', 'DoDispersalParticles')
    $nativeMembers += Members $nativeText $nativePath 'ChainLightningModifier' @('ClearLink')
    [IO.File]::WriteAllText((Join-Path $Out 'native.extracted.cs'),
        ('public class ChainLightningModifier : BraveBehaviour {' + ($nativeMembers -join "`n") + '}'),
        [Text.UTF8Encoding]::new($false))
    $sources += Generated 'NativeChainLightning.cs' ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine;' +
        'using Dungeonator;' + 'public class ChainLightningModifier : BraveBehaviour {' + ($nativeMembers -join "`n") + '}')
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    # Both controls compile against the same fixture source.  LINK_PART33 only
    # selects whether the fixture may *name* the new part33 fields; the baseline
    # build excludes those assertions so its failure is behavioural (no part33
    # registration / no 64B header), never a missing-member compile error.
    $symbols = if ($Control -eq 'Current') { @('LINK_PART33') } else { @() }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2).WithPreprocessorSymbols($symbols)
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ChainLinkMeshFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'ChainLinkMeshFixture.exe'; $owned.Add($exe)
    $result.commands += [ordered]@{program='Roslyn.Emit';sources=$sources;references=$referencePaths}
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral negative control.' }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8; $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $result.commands += [ordered]@{program=$exe;timeoutSeconds=$TimeoutSeconds}
    $stdout = $stderr = $null
    try {
        if (-not $process.Start()) { throw 'Fixture process did not start.' }
        $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out; not a negative control.'
        }
        $result.testExit = $process.ExitCode
    } finally {
        if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
        $process.Dispose()
    }
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    $summary = @($lines | Where-Object { $_ -match '^CHAIN_LINK_MESH ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch '^CHAIN_LINK_MESH cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
        throw 'Missing complete fixture summary.'
    }
    $counts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
    $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    if ($counts[0] -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object) -CaseSensitive).Count -ne 0 -or
        @($actualCases | Sort-Object -Unique).Count -ne $cases.Count -or
        $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count -or $counts[2] -ne 0) {
        throw 'Incomplete cases or unexpected runtime error; not a negative control.'
    }
    if ($Control -eq 'Baseline') {
        if ($result.testExit -eq 0) { throw 'Baseline unexpectedly passed.' }
        # A failure set that differs from the documented gap would mean the "baseline"
        # is not the pre-fix behaviour (or the fixture broke), so it cannot be used as
        # negative evidence.
        $failedNames = @($outcomes | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ', 3)[1] })
        $actualSet = @($failedNames | Sort-Object -CaseSensitive)
        $expectedSet = @($baselineExpectedFailures | Sort-Object -CaseSensitive)
        if (@(Compare-Object $expectedSet $actualSet -CaseSensitive).Count -ne 0 -or
            $actualSet.Count -ne $expectedSet.Count) {
            throw "Baseline failure set differs from the documented pre-fix gap: $($failedNames -join ', ')"
        }
        $result.baselineExpectedFailures = $baselineExpectedFailures
        $result.baselineActualFailures = $failedNames
        $result.status = 'EXPECTED_PRODUCT_GAP'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Current fixture failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    $canWrite = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escaped TEMP child.' }
        Assert-PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Output owner changed.' }
        $canWrite = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $item = $_
            $uses = $item.ExecutablePath -and $item.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $uses -and $item.CommandLine) {
                foreach ($path in $owned) { if ($item.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses = $true; break } }
            }
            $item.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live process consumes generated inputs.' }
        $remove = [Collections.Generic.List[string]]::new()
        foreach ($path in $owned) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup path escaped output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated input changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Generated input owner changed.' }
            $remove.Add($absolute)
        }
        foreach ($path in $remove) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_EXE_DLL_COPIES; RETAINED_LOGS_SPANS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'Chain-link mesh fixture execution or cleanup failed; inspect retained result/logs.' }
