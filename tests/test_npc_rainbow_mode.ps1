[CmdletBinding(DefaultParameterSetName = 'Directory')]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [Parameter(ParameterSetName = 'Directory')][string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory, ParameterSetName = 'Revision')][string]$SourceRevision,
    [ValidateSet('All', 'CheckpointContext')][string]$Case = 'All',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED: invoke pwsh -NoProfile.' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$revision = ''
if ($PSCmdlet.ParameterSetName -eq 'Revision') {
    $revisionLines = @(& git -C $project rev-parse --verify --end-of-options ($SourceRevision + '^{commit}') 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_NOT_FOUND: $SourceRevision" }
    $revision = ($revisionLines -join '').Trim()
    $sourceRoot = $project
} else {
    $sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
}
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-npc-rainbow-mode-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-npc-rainbow-mode-', [StringComparison]::Ordinal)) {
    throw 'OUTPUT_MUST_BE_EXCLUSIVE_TEMP_CHILD'
}
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($cursor = [IO.Path]::GetFullPath($Path); $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_ANCESTOR: $cursor"
        }
    }
}
Assert-NoReparse $output
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$core = Join-Path $game 'BepInEx/core'
$parserRoot = Join-Path $game 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$sourceText = @{}
$trees = @{}
$members = [Collections.Generic.List[object]]::new()
$report = [ordered]@{
    issue = 1026
    status = 'NOT_RUN'
    sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    sourceDirectory = $sourceRoot
    fixtureDirectory = $PSScriptRoot
    gameDirectory = $game
    decompiledRoot = $decompiled
    outputDirectory = $output
    selectedCase = $Case
    sourceVersions = $null
    rainbowSourcePresent = $false
    arkRouteSourcePresent = $false
    arkFlagCoexistenceExecuted = $false
    compileExit = $null
    testExit = $null
    runnerExit = 1
    compilerErrors = $null
    compilerWarnings = $null
    cases = $null
    checks = $null
    failures = $null
    errors = $null
    sourceChecks = @()
    checkpointDecodeExecuted = $false
    checkpointNativeContextExecuted = $false
    checkpointCallerExecuted = $false
    nativeGetterExecuted = $false
    nativeEntranceBranchExecuted = $false
    nativeDungeonRegenerateExecuted = $false
    realHarmony = $true
    nativeUnityExecution = $false
    cleanup = 'NOT_RUN'
    error = $null
    members = $members
    childProcesses = [Collections.Generic.List[object]]::new()
    boundaries = @(
        'Full selected product InstallFloorHooks, BuildFloorDescriptor, AcceptFloorDescriptor, SendEarlyFloorDescriptor and BeginHostFloor execute; no mirrored implementations of these methods.'
        'The optional whole RainbowMode product file and the actual IsClient property execute. Old source without the hook compiles with the same fixture and must fail behaviorally.'
        'When selected Floors contains ValidPastRoute, its full method, ArkResetPlayersPrefix and pending/client reset fields are extracted. No replacement Ark route validator or reset-prefix implementation is supplied.'
        'The complete decompiled ArkController.ResetPlayers body executes only in the Ark flag case, with real Harmony prefix; player factory reset, health and input state are fixture boundaries. Ark interaction/aiming, native floor loader and client reset consumption are not executed.'
        'The full selected ApplyCheckpointNativeContext and CheckpointNativeContext type execute for host/client with opposite raw preferences. Native state objects and shop restoration are fixture sinks.'
        'The complete decompiled GameStatsManager.IsRainbowRun getter is patched with real Harmony; only its getter receives NoInlining for the CLR fixture.'
        'Exactly the IsRainbowRun if statement inside native Dungeon.Regenerate is extracted and executed. The whole dungeon coroutine is not executed.'
        'Chest.Spawn, BecomeRainbowChest, Unity objects, placement geometry, transports, load scheduling, unrelated hooks and floor-reset dependencies are fixture sinks.'
        'Session departure is simulated by changing connection/session state. Real disconnect, full generation, rendering, persistence and remote timing are not executed.'
        'Checkpoint decoder/encoder obligations below are named source assertions only. Full continuation callers, disk-layout round trips, inventory restoration and native saves do not execute. The fixture admits the descriptor before applying native context; production caller ordering requires independent evidence.'
        'Existing RainbowLoot eight-way personal rewards are outside scope. No compatibility number is assumed and no WINDOW pairing is used.'
    )
}
function Read-Source([string]$RelativePath, [switch]$Optional) {
    if ($sourceText.ContainsKey($RelativePath)) { return $sourceText[$RelativePath] }
    if ($revision) {
        if ($Optional) {
            $listed = @(& git -C $project ls-tree --name-only $revision -- $RelativePath)
            if ($LASTEXITCODE -ne 0) { throw "SOURCE_LIST_FAILED: $RelativePath" }
            if ($listed.Count -eq 0) { $sourceText[$RelativePath] = ''; return '' }
        }
        $lines = @(& git -C $project show "${revision}:$RelativePath")
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_READ_FAILED: $RelativePath" }
        $text = $lines -join "`n"
    } else {
        $path = Join-Path $sourceRoot $RelativePath
        if ($Optional -and -not (Test-Path -LiteralPath $path)) { $sourceText[$RelativePath] = ''; return '' }
        $text = [IO.File]::ReadAllText($path)
    }
    $sourceText[$RelativePath] = $text
    return $text
}
function Parse-Root([string]$Label, [string]$Text) {
    if (-not $trees.ContainsKey($Label)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
        $parseErrors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
        if ($parseErrors.Count) { throw "SOURCE_PARSE_FAILED: $Label $($parseErrors[0])" }
        $trees[$Label] = $tree.GetRoot()
    }
    return $trees[$Label]
}
function Select-Member($Root, [string]$Owner, [string]$Name, [string]$Label) {
    $nodes = @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq $Owner -and
        (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $Name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $Name))
    })
    if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $Label $Owner.$Name count=$($nodes.Count)" }
    $members.Add([ordered]@{ source = $Label; owner = $Owner; member = $Name;
        line = $nodes[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    return $nodes[0]
}
function Product-Member([string]$RelativePath, [string]$Name) {
    $root = Parse-Root $RelativePath (Read-Source $RelativePath)
    return (Select-Member $root 'EtgMultiplayerPlugin' $Name $RelativePath).ToFullString()
}
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    $scratch.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$Name) {
    $launch = @{
        FilePath = $Executable; WorkingDirectory = $output; WindowStyle = 'Hidden'; PassThru = $true
        RedirectStandardOutput = Join-Path $output "$Name.log"
        RedirectStandardError = Join-Path $output "$Name.err.log"
    }
    if ($Arguments.Count) { $launch.ArgumentList = $Arguments }
    $process = Start-Process @launch
    $processes.Add($process)
    $exited = $process.WaitForExit(60000)
    if (-not $exited) {
        $process.Kill()
        $process.WaitForExit()
    }
    $report.childProcesses.Add([ordered]@{ name = $Name; pid = $process.Id; exitCode = $process.ExitCode;
        exited = $process.HasExited; timeout = -not $exited })
    if (-not $exited) { throw "CHILD_TIMEOUT: $Name" }
    return $process.ExitCode
}

Write-Output "NPC_RAINBOW_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    foreach ($path in @($compiler, (Join-Path $PSScriptRoot 'NpcRainbowModeTests.cs')) +
        @($dependencies | ForEach-Object { Join-Path $core $_ }) +
        @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll' | ForEach-Object { Join-Path $parserRoot $_ })) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
    }
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $parserRoot $assembly)
    }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($name in @('FloorDescriptor', 'MsgFloorDescriptor', 'PastSceneNames', 'IsPastScene', 'ValidShortcutRoute',
        'InstallFloorHooks', 'BuildFloorDescriptor', 'AcceptFloorDescriptor', 'SendEarlyFloorDescriptor', 'BeginHostFloor')) {
        $declarations.Add((Product-Member 'src/EtgMultiplayerFloors.cs' $name))
    }
    $floorRoot = Parse-Root 'src/EtgMultiplayerFloors.cs' (Read-Source 'src/EtgMultiplayerFloors.cs')
    $arkValidators = @($floorRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -ceq 'ValidPastRoute'
    })
    $report.arkRouteSourcePresent = $arkValidators.Count -gt 0
    if ($report.arkRouteSourcePresent) {
        foreach ($name in @('ValidPastRoute', 'ArkResetPlayersPrefix', 'pendingArkReset', 'clientArkReset')) {
            $declarations.Add((Product-Member 'src/EtgMultiplayerFloors.cs' $name))
        }
    }
    foreach ($name in @('IsClient', 'Magic', 'MaxPeers')) {
        $declarations.Add((Product-Member 'src/EtgMultiplayerMod.cs' $name))
    }
    $declarations.Add((Product-Member 'src/EtgMultiplayerSession.cs' 'PeerTimeout'))
    $declarations.Add((Product-Member 'src/EtgMultiplayerBossRushFloors.cs' 'FloorDestinationAvailable'))
    $declarations.Add((Product-Member 'src/EtgMultiplayerHostCheckpointState.cs' 'CheckpointNativeContext'))
    $declarations.Add((Product-Member 'src/EtgMultiplayerHostContinuation.cs' 'ApplyCheckpointNativeContext'))
    $lobbyRoot = Parse-Root 'src/EtgMultiplayerLobbyRules.cs' (Read-Source 'src/EtgMultiplayerLobbyRules.cs')
    $countMethod = Select-Member $lobbyRoot 'FoyerLobbyRules' 'Count' 'src/EtgMultiplayerLobbyRules.cs'
    $product = 'using System; using System.Collections.Generic; using System.Reflection; using System.Text; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        ($declarations -join "`n") + '} public static class FoyerLobbyRules {' + $countMethod.ToFullString() + '} }'
    $rainbow = Read-Source 'src/EtgMultiplayerRainbowMode.cs' -Optional
    $report.rainbowSourcePresent = -not [string]::IsNullOrWhiteSpace($rainbow)
    $protocol = Read-Source 'src/EtgMultiplayerProtocol.cs'
    $mod = Read-Source 'src/EtgMultiplayerMod.cs'
    $report.sourceVersions = [ordered]@{
        wire = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
        compatibility = [regex]::Match($protocol, 'public const int CompatibilityRevision = (\d+);').Groups[1].Value
        plugin = [regex]::Match($mod, 'public const string PluginVersion = "([^"]+)";').Groups[1].Value
    }
    if (-not $report.sourceVersions.wire -or -not $report.sourceVersions.compatibility -or -not $report.sourceVersions.plugin) {
        throw 'SOURCE_VERSION_DECLARATION_MISSING'
    }
    $statsPath = Join-Path $decompiled 'GameStatsManager.cs'
    $statsRoot = Parse-Root $statsPath ([IO.File]::ReadAllText($statsPath))
    $getterNode = Select-Member $statsRoot 'GameStatsManager' 'IsRainbowRun' $statsPath
    $getter = $getterNode.ToFullString()
    if ([regex]::Matches($getter, '\bget(?=\s*\{)').Count -ne 1) { throw 'NATIVE_GETTER_NOT_UNIQUE' }
    $getter = [regex]::Replace($getter, '\bget(?=\s*\{)', '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] get')
    $dungeonPath = Join-Path $decompiled 'Dungeonator/Dungeon.cs'
    $dungeonRoot = Parse-Root $dungeonPath ([IO.File]::ReadAllText($dungeonPath))
    $regenerate = Select-Member $dungeonRoot 'Dungeon' 'Regenerate' $dungeonPath
    $entryBranches = @($regenerate.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq 'GameStatsManager.Instance.IsRainbowRun'
    })
    if ($entryBranches.Count -ne 1) { throw 'NATIVE_RAINBOW_ENTRY_BRANCH_NOT_UNIQUE' }
    $report.nativeEntranceSource = [ordered]@{ path = $dungeonPath; method = 'Dungeon.Regenerate';
        line = $entryBranches[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        extraction = 'Complete IsRainbowRun if statement only; generated wrapper is not the whole coroutine.' }
    $native = 'using System.Collections.Generic; using UnityEngine; public partial class GameStatsManager {' + $getter +
        '} namespace Dungeonator { public partial class Dungeon { public void RunNativeRainbowEntryBranch() {' +
        $entryBranches[0].ToFullString() + '} } }'
    $arkPath = Join-Path $decompiled 'ArkController.cs'
    $arkRoot = Parse-Root $arkPath ([IO.File]::ReadAllText($arkPath))
    $arkReset = Select-Member $arkRoot 'ArkController' 'ResetPlayers' $arkPath
    $native += 'public sealed partial class ArkController { [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] ' +
        $arkReset.ToFullString() + '}'
    $report.arkNativeSource = [ordered]@{ path = $arkPath; member = 'ArkController.ResetPlayers';
        line = $arkReset.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        routeBasis = 'CoopCultist: IsCoopPast=true, ResetPlayers(), fs_coop; Gunslinger: IsGunslingerPast=true, ResetPlayers(true), tt_bullethell. Source binding only; aiming/selection coroutine not executed.' }
    $checkpointPath = 'src/EtgMultiplayerHostCheckpointState.cs'
    $checkpointRoot = Parse-Root $checkpointPath (Read-Source $checkpointPath)
    $decodeNode = Select-Member $checkpointRoot 'EtgMultiplayerPlugin' 'DecodeHostCheckpoint' $checkpointPath
    $encodeNode = Select-Member $checkpointRoot 'EtgMultiplayerPlugin' 'EncodeHostCheckpoint' $checkpointPath
    $nativeReadNode = Select-Member $checkpointRoot 'EtgMultiplayerPlugin' 'ReadCheckpointNativeContext' $checkpointPath
    $nativeWriteNode = Select-Member $checkpointRoot 'EtgMultiplayerPlugin' 'WriteCheckpointNativeContext' $checkpointPath
    $assignments = @($decodeNode.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]
    })
    $nativeAssignment = @($assignments | Where-Object { $_.Left.ToString() -ceq 'checkpoint.native' -and
        $_.Right.ToString() -ceq 'ReadCheckpointNativeContext(reader)' })
    $rainbowAssignment = @($assignments | Where-Object { $_.Left.ToString() -ceq 'checkpoint.floor.rainbow' -and
        $_.Right.ToString() -ceq 'checkpoint.native.rainbow' })
    $orderedDecode = $nativeAssignment.Count -eq 1 -and $rainbowAssignment.Count -eq 1 -and
        $nativeAssignment[0].SpanStart -lt $rainbowAssignment[0].SpanStart
    $floorRainbowWrites = @($encodeNode.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'writer.Write' -and
        @($_.ArgumentList.Arguments | Where-Object { $_.Expression.ToString() -ceq 'checkpoint.floor.rainbow' }).Count -gt 0
    })
    $report.sourceChecks = @(
        [ordered]@{ name = 'DecodeHostCheckpoint assigns existing native.rainbow after native context decode'; passed = $orderedDecode; evidence = 'SOURCE_ONLY' }
        [ordered]@{ name = 'EncodeHostCheckpoint adds no separate floor.rainbow write'; passed = $floorRainbowWrites.Count -eq 0; evidence = 'SOURCE_ONLY' }
        [ordered]@{ name = 'Native context retains its existing rainbow boolean read/write';
            passed = $nativeReadNode.ToString().Contains('context.rainbow = ReadCheckpointBool(reader);') -and
                $nativeWriteNode.ToString().Contains('writer.Write(context.rainbow);'); evidence = 'SOURCE_ONLY' }
    )
    $sources = @(
        (Write-Scratch 'ProductMethods.cs' $product)
        (Write-Scratch 'RainbowMode.cs' $rainbow)
        (Write-Scratch 'BossRushRoutes.cs' (Read-Source 'src/BossRushRoutes.cs'))
        (Write-Scratch 'NativeMethods.cs' $native)
    )
    $fixturePath = Join-Path $output 'NpcRainbowModeTests.cs'
    $scratch.Add($fixturePath)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcRainbowModeTests.cs') -Destination $fixturePath
    $sources += $fixturePath
    foreach ($dependency in $dependencies) {
        $copy = Join-Path $output $dependency
        $scratch.Add($copy)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $copy
    }
    $exe = Join-Path $output 'NpcRainbowModeTests.exe'
    $scratch.Add($exe)
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')), ('/out:"{0}"' -f $exe)) +
        @($sources | ForEach-Object { '"{0}"' -f $_ })
    if ($report.arkRouteSourcePresent) { $arguments += '/define:NPC_RAINBOW_ARK' }
    $report.compileExit = Invoke-Child $compiler $arguments 'compile'
    $compileLog = [IO.File]::ReadAllText((Join-Path $output 'compile.log')) +
        [IO.File]::ReadAllText((Join-Path $output 'compile.err.log'))
    $report.compilerErrors = [regex]::Matches($compileLog, 'error CS\d+:').Count
    $report.compilerWarnings = [regex]::Matches($compileLog, 'warning CS\d+:').Count
    if ($report.compileExit -ne 0) { throw "NPC_RAINBOW_COMPILE_FAILED: $output" }
    $report.testExit = Invoke-Child -Executable $exe -Arguments @($Case) -Name 'run'
    $runLog = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $runLog.TrimEnd()
    $summary = [regex]::Match($runLog, '(?m)^NPC-RAINBOW cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnityExecution=false\r?$')
    if (-not $summary.Success) { throw 'NPC_RAINBOW_SUMMARY_MISSING' }
    $report.cases = [int]$summary.Groups[1].Value
    $report.checks = [int]$summary.Groups[2].Value
    $report.failures = [int]$summary.Groups[3].Value
    $report.errors = [int]$summary.Groups[4].Value
    if ($report.errors -ne 0 -or $report.testExit -notin @(0, 1)) { throw 'NPC_RAINBOW_FIXTURE_ERROR_NOT_BEHAVIORAL_RED' }
    if (($report.testExit -eq 0) -ne ($report.failures -eq 0) -or $report.checks -eq 0) { throw 'NPC_RAINBOW_INCONSISTENT_RESULT' }
    $report.nativeGetterExecuted = $true
    $report.nativeEntranceBranchExecuted = $Case -eq 'All'
    $report.checkpointNativeContextExecuted = $runLog.Contains('CASE checkpoint-native-context-local-preferences ')
    $report.arkFlagCoexistenceExecuted = $runLog.Contains('CASE ark-rainbow-flag-coexistence ')
    $sourceFailures = @($report.sourceChecks | Where-Object { -not $_.passed }).Count
    $report.status = if ($report.failures -eq 0 -and $sourceFailures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $report.status = 'ERROR'
    $report.error = $_.Exception.Message
    Write-Output ('NPC_RAINBOW_ERROR=' + $report.error)
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "OWNED_PROCESS_RUNNING: $($process.Id)" }
        }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'OUTPUT_OUTSIDE_TEMP' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'SCRATCH_IS_DIRECTORY' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
    }
    $report.runnerExit = if ($report.status -eq 'PASS' -and $report.cleanup -eq 'SCRATCH_REMOVED_LOGS_RETAINED') { 0 } else { 1 }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_RAINBOW_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup) exit=$($report.runnerExit)"
}
exit $report.runnerExit
