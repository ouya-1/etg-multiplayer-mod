#requires -Version 7.0
# Standalone M6 offline tests. No Unity process, network, build directory or temporary binaries.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols([string[]]@('M6'))
$trees = @{}
$src = Join-Path $root 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
function Resolve-Source([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $src, found $($found.Count)" }
    $found[0].FullName
}
$files = @{
    env = 'EtgMultiplayerEnvironment.cs'; views = 'EtgMultiplayerEnvironmentReplayViews.cs'
    identity = 'EtgMultiplayerEnvironmentIdentityIndex.cs'; scene = 'EtgMultiplayerEnvironmentSceneObjects.cs'
    estate = 'EtgMultiplayerEnvironmentState.cs'; fuse = 'EtgMultiplayerTrapAndFuseRules.cs'; requests = 'EtgMultiplayerEnvironmentRequests.cs'
    carry = 'EtgMultiplayerChestCarrySource.cs'; reconnect = 'EtgMultiplayerCompatChestReconnect.cs'
    custom = 'EtgMultiplayerCompatCustomChest.cs'; guns = 'EtgMultiplayerCompatShadowGuns.cs'
    weapons = 'EtgMultiplayerWeapons.cs'; wstate = 'EtgMultiplayerWeaponsState.cs'
    shadow = 'EtgMultiplayerShadowPlayer.cs'
    shots = 'EtgMultiplayerPlayerShots.cs'
    pulse = 'EtgMultiplayerWeaponDescriptorWire.cs'; lease = 'EtgMultiplayerPlayerShotLease.cs'
    wire = 'EtgMultiplayerProjectileWire.cs'; reconnectTest = 'tests/CompatChestReconnectTests.cs'
    envTest = 'tests/EnvironmentTerminalReplayTests.cs'; volleyTest = 'tests/PlayerShotRelayTests.cs'
}
function Parse-M6([string] $source, [string] $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $opts, $name)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity -eq 'Error' })
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    return $tree
}
foreach ($key in $files.Keys) {
    $path = $files[$key]
    $fullPath = if ($path -like 'tests/*') { Join-Path $root $path } else { Resolve-Source $path }
    $trees[$key] = Parse-M6 ([IO.File]::ReadAllText($fullPath)) $fullPath
}
# Slice named declarations, not line ranges. Keep the bodies exactly as in the worktree.
function Members-M6([string] $key, [string] $names) {
    $types = $trees[$key].GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    }
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $selected = @($types.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else { $_.Identifier.ValueText -ceq $name }
        })
        if ($selected.Count -ne 1) { throw "$key.$name matched $($selected.Count) members" }
        $selected[0].ToString()
    }
}
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
        if ([IO.Path]::GetFileName($path) -match '^(System(\..+)?|netstandard|mscorlib)\.dll$') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
        }
    }
)
function Run-M6([string] $name, [string[]] $sources, [string[]] $members, [string] $imports) {
    $code = "using System; using System.Collections.Generic; using UnityEngine; $imports
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
$($members -join [Environment]::NewLine)
} }"
    $units = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        Parse-M6 $code "$name.cs"
        foreach ($source in $sources) { $trees[$source] }
    )
    $settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        ($name + [guid]::NewGuid().ToString('N')), $units, $references, $settings)
    $image = [IO.MemoryStream]::new()
    try {
        $emitted = $compilation.Emit($image)
        if (!$emitted.Success) {
            throw (($emitted.Diagnostics | Where-Object { $_.Severity -eq 'Error' }) -join [Environment]::NewLine)
        }
        $entry = [Reflection.Assembly]::Load($image.ToArray()).EntryPoint
        if ($entry.Invoke($null, $null) -ne 0) { throw "$name failed" }
    } finally { $image.Dispose() }
}
# Project the queue state actually used by the terminal replay paths. Other queues are not part of this fixture.
$queue = @($trees.estate.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EnvironmentReplayQueueCore' })
if ($queue.Count -ne 1) { throw 'Expected one environment replay queue' }
$chest = @(
    'private sealed class EnvironmentReplayQueueCore {'
    foreach ($id in 'replayingEnvironment','replayingChestFuse','environmentColumnRegressions','BeginEnvironmentReplay','EndEnvironmentReplay','BeginChestFuseReplay','EndChestFuseReplay','RecordColumnRegression','ReplayingEnvironment','ReplayingChestFuse','ColumnRegressions') {
        $part = @($queue[0].Members | Where-Object { $_.Identifier.ValueText -ceq $id -or $_.Declaration.Variables.Identifier.ValueText -ccontains $id })
        if ($part.Count -ne 1) { throw "Missing/ambiguous replay queue member: $id" }
        $part[0].ToString()
    }
    '} readonly EnvironmentReplayQueueCore replayQueue = new EnvironmentReplayQueueCore();'
    Members-M6 env 'ChestEnd ChestEndFor ChestTerminalView MsgEnvironmentState EnvironmentPacketSize ChestFuseDuration EnvironmentMinor EnvironmentMajor EnvironmentObject EnvironmentTableSpawn EnvironmentTrap EnvironmentAlive EnvironmentBroken EnvironmentSpawned EnvironmentOpened EnvironmentTriggered EnvironmentFlipDirectionOffset EnvironmentColumn EnvironmentColumnCracked EnvironmentPedestal'
    Members-M6 carry 'EnvironmentChestCarried'
    Members-M6 requests 'EnvironmentChestFuseLit EnvironmentChestFuseKilled EnvironmentChestFuseExploded EnvironmentChestMimicTransformed IsChestFuseStatus'
    Members-M6 identity 'CurrentChestEnd ChestLedgerEnd'
    Members-M6 views 'BuildEnvironmentStatePacket HandleEnvironmentState TryReplayMajorHitPoints TryReplayBrokenMajor ClampMajorBreakDirection'
    Members-M6 scene 'ChestTerminalSpawnPostfix GuardChestSpawn ChestBreakAnimation ChestClip ChestView StopChestIdle TrackChestEnd RepairChestView RepairTerminalChests ReplayRetiredChestCarry TryReplayBrokenChest TryReplayChestOpen TryReplayChestFuse'
)
$envFixture = $trees.envTest.ToString().Replace('replayingCoopChestBreak, replayingChestFuse, replayingEnvironment, verboseLogs','replayingCoopChestBreak, verboseLogs').Replace('private int environmentColumnRegressions;', 'private long environmentColumnRegressions { get { return replayQueue.ColumnRegressions; } } private bool replayingChestFuse { get { return replayQueue.ReplayingChestFuse; } } private bool replayingEnvironment { get { return replayQueue.ReplayingEnvironment; } }')
$trees.envTest = Parse-M6 $envFixture $files.envTest
Run-M6 'Chest' @('fuse','wire','reconnect','custom','reconnectTest','envTest') $chest 'using Dungeonator;'
$volley = @(
    Members-M6 guns 'firedShotSources EncodeForcedRelaySource DecodeShotSourceId IsShadowEligibleSource CanShadowDirectShot RememberFiredShot ConfirmDirectShadowShot ForgetFiredShot PlayerShotSourceId ShadowDrawsPlayerShot'
    Members-M6 weapons 'ShadowShotHand PhaseIdle PhaseFire PhaseSlash ShadowShotBit'
    Members-M6 pulse 'ShadowShotPulse'
    Members-M6 shadow 'ShadowPlayerGunsEnabled TakeShadowShot'
    Members-M6 shots 'BuildPlayerShotPacket MsgPlayerShots MsgPlayerShotEnds PlayerShotRecordSize PlayerShotDerivedVisual CloneShotSource820'
    Members-M6 lease 'PlayerShotHeaderSize'
)
Run-M6 'Volley' @('wire','volleyTest') $volley ''
$drive = Members-M6 shadow 'DriveShadowGun'
$created = Members-M6 shots 'PlayerShotCreated'
$receive = Members-M6 views 'TryReplayEnvironmentState'
if ($drive -notmatch 'TakeShadowShot\(state, operationId, ref lastShot\)' -or $drive -notmatch 'held = isBeamGun' -or
    $trees.shadow.ToString() -match 'DynamicRelayLatchSeconds|DynamicRelayUntil' -or
    $created -notmatch '(?s)ConfirmDirectShadowShot\(p\).*CaptureLocalPlayerShot\(p\)' -or
    $receive -notmatch 'TryReplayBrokenMajor' -or $receive -notmatch 'TryReplayBrokenChest' -or
    $trees.env.ToString() -notmatch 'RepairTerminalChests\(\)' -or
    $trees.env.ToString() -notmatch 'chestTerminalViews.Clear\(\)') { throw 'M6 runtime wiring mismatch' }
Write-Output "M6 PASS CSharp5 Roslyn in-memory; parsed=$($trees.Count); nativeUnity=false; transport=false"
