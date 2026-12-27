#requires -Version 7.0
# Standalone M6 offline tests. No Unity process, network, build directory or temporary binaries.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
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
    environmentWire = 'EnvironmentWire.cs'
    reconnectHost = 'EtgMultiplayerShrineChestResults.cs'; customHost = 'EtgMultiplayerTruthChest.cs'
    protocol = 'EtgMultiplayerProtocol.cs'
    env = 'EtgMultiplayerEnvironment.cs'; views = 'EtgMultiplayerEnvironmentReplayViews.cs'
    identity = 'EtgMultiplayerEnvironmentIdentityIndex.cs'; scene = 'EtgMultiplayerEnvironmentSceneObjects.cs'
    estate = 'EtgMultiplayerEnvironmentState.cs'; fuse = 'EtgMultiplayerTrapAndFuseRules.cs'; requests = 'EtgMultiplayerEnvironmentRequests.cs'
    carry = 'EtgMultiplayerChestCarrySource.cs'; reconnect = 'EtgMultiplayerCompatChestReconnect.cs'
    custom = 'EtgMultiplayerCompatCustomChest.cs'; guns = 'EtgMultiplayerCompatShadowGuns.cs'
    weapons = 'EtgMultiplayerWeapons.cs'; wstate = 'EtgMultiplayerWeaponsState.cs'
    shadow = 'EtgMultiplayerShadowPlayer.cs'
    shots = 'EtgMultiplayerPlayerShots.cs'
    pulse = 'EtgMultiplayerPlayerMeshes.cs'; lease = 'EtgMultiplayerPlayerShotLease.cs'
    leaseHost = 'EtgMultiplayerBigShotgun.cs'; shotShape = 'PlayerShotShapeWire.cs'
    wire = 'EtgMultiplayerProjectileWire.cs'; reconnectTest = 'etg-test-lab/offline/Session/CompatChestReconnectTests.cs'
    envTest = 'etg-test-lab/offline/World/EnvironmentTerminalReplayTests.cs'; volleyTest = 'etg-test-lab/offline/Networking/PlayerShotRelayTests.cs'
}
function Parse-M6([string] $source, [string] $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $opts, $name)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity -eq 'Error' })
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    return $tree
}
foreach ($key in $files.Keys) {
    $path = $files[$key]
    $fullPath = if ($path -like 'etg-test-lab/*') { Join-Path $root $path } else { Resolve-Source $path }
    $trees[$key] = Parse-M6 ([IO.File]::ReadAllText($fullPath)) $fullPath
}
# Slice named declarations, not line ranges. Keep the bodies exactly as in the worktree.
function Members-M6([string] $key, [string] $names, [string] $owner = 'EtgMultiplayerPlugin') {
    $types = $trees[$key].GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $owner -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
        $_.Parent.Name.ToString() -ceq 'EtgMultiplayer'
    }
    if (@($types).Count -ne 1) { throw "$key does not have one top-level $owner" }
    if ($owner -ceq 'PlayerShotLeasePolicy' -and ($types.Modifiers.Text -join ' ') -cne 'internal static') { throw 'Unexpected lease policy shape' }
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
    $ports = if ($name -ceq 'Chest') { ': ChestReconnectSnapshotFlow.IPort, CustomChestVisualFlow.IPort' } else { '' }
    $code = "using System; using System.Collections.Generic; using UnityEngine; $imports
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin $ports {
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
# Compile the real two ports, holders and forwarding methods alongside the real standalone flows.
function Select-PortMembers($key,$flow) {
    $owner = @($trees[$key].GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($owner.Count -ne 1 -or $owner[0].BaseList.ToString() -notlike "*$flow.IPort*") { throw "Missing host for $flow" }
    $owner[0].Members | Where-Object { $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString().EndsWith("$flow.IPort") } | ForEach-Object ToString
}
$revision = @($trees.protocol.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'WireProtocol' } | ForEach-Object Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'Revision' })
if ($revision.Count -ne 1) { throw 'Missing or ambiguous wire revision' }
$fixture = $trees.reconnectTest.ToString().Replace('internal const uint Magic =', $revision[0].ToString() + ' internal const uint Magic =')
$trees.reconnectTest = Parse-M6 $fixture $files.reconnectTest
$chest = @(
    Select-PortMembers reconnectHost ChestReconnectSnapshotFlow
    Members-M6 reconnectHost 'CompatChestReconnectTailState compatChestReconnectTailState TrackHostCompatChestForReconnect NotifyCompatChestReconnectOpenChanged ReplayCompatChestReconnectSnapshotsTo TickCompatChestReconnect HandleCompatChestReconnectSnapshot ClearCompatChestReconnectState'
    Select-PortMembers customHost CustomChestVisualFlow
    Members-M6 customHost 'CustomChestState customChestState BindHostCustomChestVisual SetHostCustomChestOpenState NotifyCustomChestOpenChanged TryGetBoundCustomChestVisualKey RepublishCustomChestVisuals HandleCustomChestVisualState TryApplyCustomChestOpenVisual ClearCustomChestVisuals'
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
    Members-M6 estate 'pendingEnvironmentReplayAttempts pendingEnvironmentReplayFirstAt confirmedChestOpenPositions' EtgMultiplayerEnvironmentState
    Members-M6 requests 'EnvironmentReplayEpisodeClear'
    Members-M6 identity 'CurrentChestEnd ChestLedgerEnd'
    Members-M6 views 'BuildEnvironmentStatePacket HandleEnvironmentState TryReplayMajorHitPoints TryReplayBrokenMajor ClampMajorBreakDirection'
    Members-M6 scene 'ChestTerminalSpawnPostfix GuardChestSpawn ChestBreakAnimation ChestClip ChestView StopChestIdle TrackChestEnd RepairChestView RepairTerminalChests ReplayRetiredChestCarry TryReplayBrokenChest TryReplayChestOpen TryReplayChestFuse'
)
$envFixture = $trees.envTest.ToString().Replace('replayingCoopChestBreak, replayingChestFuse, replayingEnvironment, verboseLogs','replayingCoopChestBreak, verboseLogs').Replace('private int environmentColumnRegressions;', 'private long environmentColumnRegressions { get { return replayQueue.ColumnRegressions; } } private bool replayingChestFuse { get { return replayQueue.ReplayingChestFuse; } } private bool replayingEnvironment { get { return replayQueue.ReplayingEnvironment; } }')
$anchor = 'public uint revision, chestCarryToken;'
if ([regex]::Matches($envFixture,[regex]::Escape($anchor)).Count -ne 1) { throw 'Ambiguous chest fixture state' }
$envFixture = $envFixture.Replace($anchor, $anchor + ' public uint moduleShotHash;')
$trees.envTest = Parse-M6 $envFixture $files.envTest
Run-M6 'Chest' @('fuse','wire','reconnect','custom','reconnectTest','envTest','environmentWire') $chest 'using Dungeonator;'
# Compile the actual header declaration on its standalone policy, and the constant bridge on the plugin.
$header = Members-M6 lease 'PlayerShotHeaderSize' 'PlayerShotLeasePolicy'
$shapeHeader = Members-M6 shotShape 'HeaderSize' 'PlayerShotShapeWire'
$trees.leaseHeader = Parse-M6 "namespace EtgMultiplayer { internal static class PlayerShotShapeWire { $shapeHeader } internal static class PlayerShotLeasePolicy { $header } }" 'LeaseHeader.cs'
$headerBridge = Members-M6 leaseHost 'PlayerShotHeaderSize'
if (($headerBridge -replace '\s','') -cne 'privateconstintPlayerShotHeaderSize=PlayerShotLeasePolicy.PlayerShotHeaderSize;') { throw 'Unexpected player-shot header bridge' }
$volley = @(
    Members-M6 guns 'firedShotSources EncodeForcedRelaySource DecodeShotSourceId IsShadowEligibleSource CanShadowDirectShot SingleShadowTemplate RememberFiredShot ConfirmDirectShadowShot ForgetFiredShot PlayerShotSourceId ShadowDrawsPlayerShot'
    Members-M6 weapons 'ShadowShotHand PhaseIdle PhaseFire PhaseSlash ShadowShotBit'
    Members-M6 pulse 'ShadowShotPulse'
    Members-M6 shadow 'ShadowPlayerGunsEnabled TakeShadowShot IsLocalTrickGunAlternate localTrickGunAlternate'
    Members-M6 shots 'BuildPlayerShotPacket MsgPlayerShots MsgPlayerShotEnds PlayerShotRecordSize PlayerShotDerivedVisual CloneShotSource820'
    $headerBridge
)
Run-M6 'Volley' @('wire','leaseHeader','volleyTest') $volley ''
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
