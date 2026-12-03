#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$Mutations,
    [string]$BeforeFloors = ''
)
$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath($SourceDirectory)
$game = [IO.Path]::GetFullPath($GameDirectory)
$decompiled = [IO.Path]::GetFullPath($DecompiledDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
$assembly = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
foreach ($path in @($compiler, $cecil, $assembly)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing dependency: $path" }
}
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}

function Read-Class([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($classes.Count -ne 1) { throw "Class missing or ambiguous: $Path $Name" }
    return $classes[0]
}

function Read-Member($Class, [string]$Name) {
    $members = @($Class.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $members[0].ToString()
}

function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target missing or ambiguous: $Before" }
    return $Text.Replace($Before, $After)
}

function No-Reparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse path: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$floorsClass = Read-Class (Join-Path $source 'EtgMultiplayerFloors.cs') 'EtgMultiplayerPlugin'
$bossClass = Read-Class (Join-Path $source 'EtgMultiplayerBossRushFloors.cs') 'EtgMultiplayerPlugin'
$checkpointClass = Read-Class (Join-Path $source 'EtgMultiplayerHostCheckpointState.cs') 'EtgMultiplayerPlugin'
$continuationClass = Read-Class (Join-Path $source 'EtgMultiplayerHostContinuation.cs') 'EtgMultiplayerPlugin'
$transferClass = Read-Class (Join-Path $source 'EtgMultiplayerCheckpointTransfer.cs') 'EtgMultiplayerPlugin'
$cloneClass = Read-Class (Join-Path $source 'EtgMultiplayerClone.cs') 'EtgMultiplayerPlugin'
$recoveryClass = Read-Class (Join-Path $source 'EtgMultiplayerRecoveryState.cs') 'EtgMultiplayerPlugin'
$npcHostClass = Read-Class (Join-Path $source 'EtgMultiplayerNpcHostJournal.cs') 'EtgMultiplayerPlugin'
$nativeClass = Read-Class (Join-Path $decompiled 'GameManager.cs') 'GameManager'
$routes = [IO.File]::ReadAllText((Join-Path $source 'BossRushRoutes.cs'))
$members = [ordered]@{}
foreach ($name in @('FloorDescriptor', 'PastSceneNames', 'IsPastScene', 'ValidPastRoute', 'ValidShortcutRoute',
    'DescribeNativeDestination', 'BuildFloorDescriptor', 'AcceptFloorDescriptor', 'NativeFloorDestinationMatches',
    'FloorAlreadyStandsHere', 'NativeFloorReady', 'BeginClientFloorWait', 'LoadCustomLevelPostfix')) {
    $members[$name] = Read-Member $floorsClass $name
}
$floorFinalizer = $floorsClass.Members.Identifier.ValueText -ccontains 'NativeFloorLoadFinalizer'
if ($floorFinalizer) { $members['NativeFloorLoadFinalizer'] = Read-Member $floorsClass 'NativeFloorLoadFinalizer' }
$defines = @()
if ($floorFinalizer) { $defines += '/define:NATIVE_FLOOR_FINALIZER' }
if ($floorsClass.Members.Identifier.ValueText -ccontains 'TickRecoveryFloor') {
    $defines += '/define:DEFERRED_FIXTURE_FLOOR_ADMISSION'
    foreach ($name in @('QueueRecoveryFloor','TickRecoveryFloor','ApplyRecoveryFloor')) { $members[$name] = Read-Member $floorsClass $name }
}
foreach ($name in @('InstallBossRushFloorHooks', 'BossRushFlowPrefix', 'FloorDestinationAvailable',
    'NativeBossRushFloorMatches', 'InvokeNativeFloorDestination')) { $members[$name] = Read-Member $bossClass $name }
foreach ($name in @('HostCheckpoint', 'CheckpointNativeContext', 'WriteCheckpointString', 'ReadCheckpointString',
    'ReadCheckpointBool', 'ReadCheckpointBytes', 'WriteCheckpointStats', 'ReadCheckpointStats',
    'CaptureCheckpointNativeContext', 'WriteCheckpointNativeContext', 'ReadCheckpointNativeContext',
    'EncodeHostCheckpoint', 'DecodeHostCheckpoint')) { $members[$name] = Read-Member $checkpointClass $name }
foreach ($name in @('AssembleHostCheckpoint', 'HandleHostRestoreChunk', 'ApplyCheckpointNativeContext',
    'TickHostContinuation', 'PrepareHostContinuationForFloorLoad')) {
    $members[$name] = Read-Member $continuationClass $name
}
$members['CompleteCheckpointBarrier'] = Read-Member $transferClass 'CompleteCheckpointBarrier'
foreach ($name in @('CloneSetNextLevelIndex', 'CloneDelayedNextLevel', 'CloneDelayedBossrushFloor')) {
    $members[$name] = Read-Member $cloneClass $name
}
foreach ($name in @('PackRecoveryFile', 'UnpackRecoveryFile', 'RecoveryMagic', 'RecoveryFormat',
    'HostCheckpointFormat', 'ClientJournalFormat')) { $members[$name] = Read-Member $recoveryClass $name }
if ($recoveryClass.Members.Identifier.ValueText -ccontains 'RecoveryBodyFormat') {
    $members['RecoveryBodyFormat'] = Read-Member $recoveryClass 'RecoveryBodyFormat'
}
foreach ($name in @('RecoveryKindNpcHost', 'NpcHostJournalFormat')) { $members[$name] = Read-Member $npcHostClass $name }
$native = ''
foreach ($name in @('InstantLoadBossRushFloor', 'LoadCustomLevel', 'LoadNextLevel',
    'DelayedLoadBossrushFloor', 'DelayedLoadBossrushFloor_CR')) {
    $native += (Read-Member $nativeClass $name) + "`n"
}
$wiring = @(
    @((Read-Member $floorsClass 'InstallFloorHooks'), 'InstallBossRushFloorHooks(harmony);'),
    @((Read-Member $floorsClass 'TickExplicitFloor'), 'else InvokeNativeFloorDestination(currentFloorDescriptor);'),
    @((Read-Member $continuationClass 'TickHostContinuation'), 'InvokeNativeFloorDestination(checkpoint.floor);'),
    @((Read-Member $continuationClass 'ValidateHostCheckpointAssets'), 'FloorDestinationAvailable(checkpoint.floor, GameManager.Instance)'),
    @($members['HandleHostRestoreChunk'], 'checkpoint.floor.bossRushMode != currentFloorDescriptor.bossRushMode')
)
foreach ($pair in $wiring) { if (-not $pair[0].Contains($pair[1])) { throw "Missing wiring: $($pair[1])" } }
$cases = @(
    @('Baseline', '', '', '', '', ''),
    @('WireMode', 'BuildFloorDescriptor', 'packet[27] = floor.bossRushMode;', 'packet[27] = 0;', 'wire preserves mode', ''),
    @('ReadMode', 'AcceptFloorDescriptor', 'floor.bossRushMode = packet[27];', 'floor.bossRushMode = 0;', 'receiver preserves native destination', ''),
    @('SceneIndex', 'routes', '!string.Equals(scene, Scenes[index], StringComparison.Ordinal)', 'false', 'wrong scene index rejected before state change', ''),
    @('SameScene', 'NativeFloorDestinationMatches', '|| !NativeBossRushFloorMatches(floor, gm, definition)', '', 'ordinary same scene is not Boss Rush ready', ''),
    @('ForceFlow', 'NativeBossRushFloorMatches', 'entry.forceUseIfAvailable && ', '', 'unforced flow is not ready', ''),
    @('FlowName', 'NativeBossRushFloorMatches', 'entry.flowPath == flow', 'true', 'wrong flow is not ready', ''),
    @('GameMode', 'NativeBossRushFloorMatches', '(byte)gm.CurrentGameMode != floor.bossRushMode || ', '', 'wrong native mode is not ready', ''),
    @('Loader', 'InvokeNativeFloorDestination', 'gm.LoadCustomFlowForDebug(flow, prefab, floor.scene);', 'gm.LoadCustomLevel(floor.scene);', 'follow uses native flow not ordinary scene', ''),
    @('NextIndex', 'InvokeNativeFloorDestination', 'gm.SetNextLevelIndex(floor.nextIndex);', 'gm.SetNextLevelIndex(floor.nextIndex - 1);', 'follow uses native flow not ordinary scene', 'special-index'),
    @('SuperBound', 'routes', 'mode == Super ? Scenes.Length : 0', 'mode == Super ? Mainline.Length : 0', 'native route mapping 3/6', ''),
    @('HostMode', 'BossRushFlowPrefix', 'bossRushMode = mode,', 'bossRushMode = 0,', 'host authorizes native Boss Rush before generation', ''),
    @('ClientGuard', 'BossRushFlowPrefix', 'if (plugin.IsClient) return plugin.followingHostLoad;', '', 'client cannot start independent native flow', ''),
    @('LoadGuard', 'BossRushFlowPrefix', 'if (plugin.hostFloorLoading) return false;', '', 'duplicate host load refused', ''),
    @('OfflineValidation', 'AcceptFloorDescriptor', '!BossRushRoutes.ValidDestination(floor.bossRushMode, floor.nextIndex, floor.scene)', 'false', 'unknown mode rejected before state change', ''),
    @('CheckpointFlow', 'CompleteCheckpointBarrier', 'if (!BossRushRoutes.UsesOrdinaryLoader(barrier.floor.bossRushMode)) InvokeNativeFloorDestination(barrier.floor);', 'if (false) InvokeNativeFloorDestination(barrier.floor);', 'checkpoint completion preserves Boss Rush on every outcome', ''),
    @('CheckpointBypass', 'CompleteCheckpointBarrier', 'finally { checkpointLoadBypass = false; }', 'finally { }', 'checkpoint bypass unwinds on every outcome', ''),
    @('InjectedNext', 'CompleteCheckpointBarrier', '!BossRushRoutes.UsesOrdinaryLoader(barrier.floor.bossRushMode)', 'barrier.floor.bossRushMode != 0', 'ordinary checkpoint continues original injected Next semantics', ''),
    @('OrdinaryDescribe', 'DescribeNativeDestination', 'floor.bossRushMode = gm.CurrentGameMode == GameManager.GameMode.BOSSRUSH', 'floor.bossRushMode = false', 'ordinary Rush descriptor preserves mode and mainline cursor', ''),
    @('OrdinaryMode', 'InvokeNativeFloorDestination', 'floor.bossRushMode == BossRushRoutes.OrdinaryNormal ? GameManager.GameMode.BOSSRUSH', 'floor.bossRushMode == BossRushRoutes.OrdinaryNormal ? GameManager.GameMode.NORMAL', 'ordinary Rush follow installs mode loader and cursor', ''),
    @('OrdinaryCursor', 'InvokeNativeFloorDestination', 'if (floor.bossRushMode != 0) gm.SetNextLevelIndex(floor.nextIndex);', '', 'ordinary Rush custom and Past cursor restored', ''),
    @('OrdinaryReady', 'NativeBossRushFloorMatches', 'return gm.CurrentGameMode == (floor.bossRushMode == BossRushRoutes.OrdinaryNormal', 'return true || gm.CurrentGameMode == (floor.bossRushMode == BossRushRoutes.OrdinaryNormal', 'ordinary Rush exact native mode required', ''),
    @('CheckpointModeWrite', 'EncodeHostCheckpoint', 'writer.Write(checkpoint.floor.bossRushMode);', 'writer.Write((byte)0);', 'ordinary Rush real checkpoint codec preserves mode and cursor', ''),
    @('CheckpointModeRead', 'DecodeHostCheckpoint', 'bossRushMode = reader.ReadByte(),', 'bossRushMode = (byte)(reader.ReadByte() * 0),', 'ordinary Rush real checkpoint codec preserves mode and cursor', ''),
    @('RestoreMode', 'HandleHostRestoreChunk', '|| checkpoint.floor.bossRushMode != currentFloorDescriptor.bossRushMode', '', 'ordinary Rush same scene different loader mode rejected', ''),
    @('PastLoader', 'ValidPastRoute', 'BossRushRoutes.UsesOrdinaryLoader(floor.bossRushMode) && (floor.arkReset', 'floor.bossRushMode == 0 && (floor.arkReset', 'ordinary Rush custom and Past route accepted', ''),
    @('PastCursor', 'NativeFloorDestinationMatches', 'BossRushRoutes.UsesOrdinaryLoader(floor.bossRushMode) && IsPastScene(floor.scene)', 'floor.bossRushMode == 0 && IsPastScene(floor.scene)', 'ordinary Rush Past retains existing cursor exception', ''),
    @('CheckpointCursor', 'EncodeHostCheckpoint', 'writer.Write(checkpoint.floor.nextIndex);', 'writer.Write(0);', 'ordinary Rush real checkpoint codec preserves mode and cursor', ''),
    @('HostResumeLoader', 'TickHostContinuation', 'InvokeNativeFloorDestination(checkpoint.floor);', 'GameManager.Instance.LoadCustomLevel(checkpoint.floor.scene);', 'ordinary Rush real host continuation restores loader and cursor', ''),
    @('CloneOrdinary', 'CloneDelayedNextLevel', 'plugin.DescribeNativeDestination(null, true)', 'new FloorDescriptor()', 'Clone preserves existing ordinary versus Super specialized branch', '')
)
if ($BeforeFloors) {
    $beforeClass = Read-Class ([IO.Path]::GetFullPath($BeforeFloors)) 'EtgMultiplayerPlugin'
    $cases += ,@('PriorReadiness', 'before', '', '', 'ordinary same scene is not Boss Rush ready', '')
}
No-Reparse $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$result = [ordered]@{ issue=1363; status='INCOMPLETE'; sourceDirectory=$source; gameDirectory=$game;
    decompiledDirectory=$decompiled; nativeUnityExecution=$false; cases=@(); cleanup='NOT_ATTEMPTED' }
try {
    $cecilCopy = Join-Path $output 'Mono.Cecil.dll'
    $scratch.Add($cecilCopy); Copy-Item -LiteralPath $cecil -Destination $cecilCopy
    foreach ($case in $cases) {
        if ($case[0] -ne 'Baseline' -and $case[0] -ne 'PriorReadiness' -and -not $Mutations) { continue }
        $candidateMembers = [ordered]@{}
        foreach ($key in $members.Keys) { $candidateMembers[$key] = $members[$key] }
        $candidateRoutes = $routes
        if ($case[1] -eq 'before') {
            foreach ($name in @('FloorAlreadyStandsHere', 'NativeFloorReady')) { $candidateMembers[$name] = Read-Member $beforeClass $name }
        } elseif ($case[1] -eq 'routes') { $candidateRoutes = Replace-Once $routes $case[2] $case[3] }
        elseif ($case[1]) {
            $text = $candidateMembers[$case[1]]
            if ($case[5] -eq 'special-index') {
                $before = 'if (floor.bossRushMode != 0) gm.SetNextLevelIndex(floor.nextIndex);'
                $text = Replace-Once $text $before '__KEEP_ORDINARY_INDEX__'
                $text = Replace-Once $text $case[2] $case[3]
                $text = Replace-Once $text '__KEEP_ORDINARY_INDEX__' $before
            } else { $text = Replace-Once $text $case[2] $case[3] }
            $candidateMembers[$case[1]] = $text
        }
        $extracted = "using System; using System.IO; using System.Text; using System.Collections; using System.Collections.Generic; using System.Security.Cryptography; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($candidateMembers.Values -join "`n") + "`n} } public partial class GameManager {`n" + $native + '}'
        $sources = @()
        foreach ($entry in @(@('methods', $extracted), @('routes', $candidateRoutes))) {
            $path = Join-Path $output ($case[0] + '-' + $entry[0] + '.cs')
            $scratch.Add($path); [IO.File]::WriteAllText($path, $entry[1], [Text.UTF8Encoding]::new($false)); $sources += $path
        }
        $exe = Join-Path $output ($case[0] + '.exe'); $scratch.Add($exe)
        $compileArgs = @('/nologo', '/utf8output', '/langversion:5', "/r:$cecilCopy", "/out:$exe",
            (Join-Path $PSScriptRoot 'BossRushFloorTests.cs'), (Join-Path $PSScriptRoot 'BossRushOrdinaryFlowTests.cs'),
            (Join-Path $PSScriptRoot 'FloorLoadFixtureHooks.cs'), (Join-Path $source 'EtgMultiplayerCompatCustomFloor.cs')) + $sources + $defines
        $compileLog = @(& $compiler @compileArgs 2>&1)
        $compileExit = $LASTEXITCODE
        $compileLog | Set-Content -LiteralPath (Join-Path $output ($case[0] + '-compile.log')) -Encoding utf8NoBOM
        if ($compileExit -ne 0) { throw "Compilation failed: $($case[0]); not behavioral evidence." }
        $log = @(& $exe $assembly 2>&1); $testExit = $LASTEXITCODE
        $log | Set-Content -LiteralPath (Join-Path $output ($case[0] + '-run.log')) -Encoding utf8NoBOM
        $log | Write-Output
        $summary = [regex]::Match(($log -join "`n"), '(?m)^BOSSRUSH-FLOORS checks=(\d+) failures=0 nativeUnityExecution=false\s*$')
        $passed = if ($case[0] -eq 'Baseline') { $testExit -eq 0 -and $summary.Success -and [int]$summary.Groups[1].Value -gt 0 }
            else { $testExit -eq 1 -and $log -contains ('FAIL: ' + $case[4]) }
        $result.cases += [ordered]@{ case=$case[0]; compileExit=$compileExit; testExit=$testExit; passed=$passed; expectedFailure=$case[4] }
        if (-not $passed) { throw "Unexpected business result: $($case[0])" }
    }
    $result.status = 'PASS_OFFLINE_ONLY'
} catch { $result.status='FAIL'; $result.failure=$_.Exception.Message; throw }
finally {
    try {
        No-Reparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            No-Reparse $path
            if ((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).PSIsContainer -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner)) { throw 'Scratch type or owner changed.' }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup='SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup='BLOCKED: ' + $_.Exception.Message; $result.status='CLEANUP_BLOCKED'; throw }
    finally { $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM }
}
