param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$SourceRevision = '',
    [ValidateSet('All', 'host-only', 'client-only', 'duplicate-old', 'late-binding',
        'wrong-identity', 'non-wait-state', 'replica-and-nontutorial', 'normal-room-clear',
        'pending-until-wait', 'pending-ordering', 'same-room-unrelated', 'wire')][string]$Case = 'All',
    [switch]$IncludeMutations,
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_NO_PROFILE_REQUIRED' }
if ($IncludeMutations -and $Case -ne 'All') { throw 'MUTATIONS_REQUIRE_ALL_CASES' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/') } else {
    Join-Path $tempRoot ('etgm-npc-tutorial-kill-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    [IO.Path]::GetFileName($output) -notlike 'etgm-npc-tutorial-kill-*') { throw 'OUTPUT_MUST_BE_DEDICATED_TEMP_CHILD' }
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
$sourceHead = @(& git -C $project rev-parse --verify HEAD)
if ($LASTEXITCODE -ne 0) { throw 'SOURCE_HEAD_MISSING' }
$revision = ''
if ($SourceRevision) {
    $resolved = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_MISSING: $SourceRevision" }
    $revision = ($resolved -join '').Trim()
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$fixtures = @('NpcTutorialKillFixture.cs', 'NpcTutorialKillTests.cs')
foreach ($inputPath in (@($compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($fixtures | ForEach-Object { Join-Path $PSScriptRoot $_ }))) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "INPUT_MISSING: $inputPath" }
}
$report = [ordered]@{
    status = 'NOT_RUN'; sourceDirectory = $project; sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    sourceHead = ($sourceHead -join '').Trim()
    fixtureDirectory = $PSScriptRoot; gameDirectory = $game; decompiledRoot = $nativeRoot; outputDirectory = $output
    selectedCase = $Case; compileExit = $null; testExit = $null; checks = $null; failures = $null; errors = $null
    includeMutations = $IncludeMutations.IsPresent; mutations = [Collections.Generic.List[object]]::new()
    cleanup = 'NOT_RUN'; nativeUnity = $false; nativePlayMaker = $false; realTransport = $false
    worldPayloadHasTutorial = $false
    window = 'NOT_USED'
    boundaries = @(
        'The real product NpcTutorial.cs members and NpcTutorialWire.cs compile and execute.'
        'HealthHaver.FinalizeDeath executes its exact tutorial broadcast statement; Unity death animation, corpse destruction and native damage entry are models.'
        'PlayMaker is a named state/transition model of Tutorial Knight 003 pits. It does not execute the Unity PlayMaker runtime.'
        'StaticReferenceManager.AllNpcs, BestActivePlayer.CurrentRoom traversal, room lifetime and activation ordering are in-memory models.'
        'No real transport, Steam, UDP, dialogue, animation, door chain or end-to-end tutorial run is exercised.'
    )
}
function Read-Product([string]$Relative) {
    if ($revision) {
        $lines = @(& git -C $project show "${revision}:${Relative}")
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_FILE_MISSING: $Relative" }
        return ($lines -join "`n").Replace("`r`n", "`n")
    }
    return [IO.File]::ReadAllText((Join-Path $project $Relative)).Replace("`r`n", "`n")
}
foreach ($parser in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $parser) }
function Parse-Text([string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq 'Error').Count) { throw 'INPUT_SYNTAX_ERROR' }
    return $tree
}
function Members([string]$Relative, [string[]]$Names, [string]$Class = 'EtgMultiplayerPlugin') {
    $tree = Parse-Text (Read-Product $Relative)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
    })
    if ($classes.Count -ne 1) { throw "CLASS_NOT_UNIQUE: $Relative $Class" }
    $pieces = [Collections.Generic.List[string]]::new()
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $Relative $name" }
        if ($seen.Add($nodes[0].SpanStart)) { $pieces.Add($nodes[0].ToString()) }
    }
    return $pieces -join "`n"
}
function Types([string]$Relative, [string[]]$Names) {
    $tree = Parse-Text (Read-Product $Relative)
    $pieces = [Collections.Generic.List[string]]::new()
    foreach ($name in $Names) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -in @('EnumDeclarationSyntax', 'StructDeclarationSyntax', 'ClassDeclarationSyntax', 'InterfaceDeclarationSyntax') -and
            $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "TYPE_NOT_UNIQUE: $Relative $name" }
        $pieces.Add($nodes[0].ToString())
    }
    return $pieces -join "`n"
}
function Member-Text([string]$Relative, [string]$Name, [string]$Class = 'EtgMultiplayerPlugin') {
    $tree = Parse-Text (Read-Product $Relative)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
    })
    if ($classes.Count -ne 1) { throw "CLASS_NOT_UNIQUE: $Relative $Class" }
    $nodes = @($classes[0].Members | Where-Object {
        $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $Relative $Name" }
    return $nodes[0].ToString()
}
$npcNames = @('NpcTutorialBinding', 'npcTutorialBindings', 'npcTutorialPending', 'npcTutorialFinalized',
    'npcTutorialSequence', 'npcTutorialScanAt', 'IsNpcTutorialKnight', 'BindNpcTutorial',
    'CaptureNpcTutorialKill', 'HandleNpcTutorialKill', 'ApplyNpcTutorialKill', 'TickNpcTutorial', 'ClearNpcTutorial')
$product = 'using System; using System.Collections.Generic; using Dungeonator; using HutongGames.PlayMaker; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$product += (Members 'src/EtgMultiplayerNpcTutorial.cs' $npcNames)
$product += '}}'
$product += 'namespace EtgMultiplayer {'
$product += (Types 'src/EtgMultiplayerNpcTutorialWire.cs' @('NpcTutorialKill', 'NpcTutorialWire'))
$product += '} namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$product += (Members 'src/EtgMultiplayerIdentity.cs' @('ProtocolRevision'))
$product += (Members 'src/EtgMultiplayerRooms.cs' @('NetworkRoomKey'))
$product += 'private static EtgMultiplayerPlugin Instance;'
$product += 'private void CaptureFinalizedDeath(HealthHaver health) {}'
$product += (Members 'src/EtgMultiplayerMod.cs' @('HealthHaverFinalizeDeathPostfix'))
$product += '}}'
$product += 'public static class WireProtocol {'
$product += (Members 'src/EtgMultiplayerProtocol.cs' @('MsgWorldEnvelope', 'ScopeControl', 'ScopeRun', 'ScopeFloor',
    'ScopeUnknown', 'RunScopedTypes', 'ControlScopedTypes', 'Revision', 'Magic', 'ScopeOf') 'WireProtocol')
$product += '}'
$product += 'namespace EtgMultiplayer {'
$transport = Read-Product 'src/EtgMultiplayerTransportPolicy.cs'
$transport = $transport.Replace('Row(NpcOxSourceWire.Message,', 'Row(0x8B,')
$transportTypes = @('TransportLane', 'TransportPolicySource', 'TransportOpcodePolicy', 'EtgMultiplayerTransportPolicy')
$transportTree = Parse-Text $transport
$transportPieces = [Collections.Generic.List[string]]::new()
foreach ($name in $transportTypes) {
    $nodes = @($transportTree.GetRoot().DescendantNodes() | Where-Object {
        $_.GetType().Name -in @('EnumDeclarationSyntax', 'StructDeclarationSyntax', 'ClassDeclarationSyntax', 'InterfaceDeclarationSyntax') -and
        $_.Identifier.ValueText -ceq $name
    })
    if ($nodes.Count -ne 1) { throw "TYPE_NOT_UNIQUE: transport $name" }
    $transportPieces.Add($nodes[0].ToString())
}
$product += ($transportPieces -join "`n")
$product += (Types 'src/EtgMultiplayerTransport.cs' @('ChannelId', 'DeliveryKind'))
$product += '}'
$worldPayload = Member-Text 'src/EtgMultiplayerWorld.cs' 'IsWorldPayload'
if (-not $worldPayload.Contains('type == NpcTutorialWire.Message')) { throw 'TUTORIAL_WORLD_PAYLOAD_ROW_MISSING' }
$report.worldPayloadHasTutorial = $true
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$ownedProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    if (-not $scratch.Contains($path)) { $scratch.Add($path) }
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Wait-Owned([Diagnostics.Process]$Process) {
    while (-not $Process.WaitForExit(1000)) { }
    $Process.WaitForExit()
    return $Process.ExitCode
}
function Run-Variant([string]$Name, [string]$ProductText, [string]$SelectedCase) {
    $null = Write-Scratch ($Name + '.cs') $ProductText
    $executable = Join-Path $output ($Name + '.exe'); $scratch.Add($executable)
    $files = @(($Name + '.cs'), 'NpcTutorialKillFixture.cs', 'NpcTutorialKillTests.cs')
    $entry = [ordered]@{name=$Name; selectedCase=$SelectedCase; compileExit=$null; testExit=$null;
        checks=$null; failures=$null; errors=$null}
    $report.mutations.Add($entry)
    $compileArgs = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:EtgMultiplayer.EtgMultiplayerPlugin', '/r:System.dll', '/r:System.Core.dll',
        ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')), ('/out:"{0}"' -f $executable)) +
        @($files | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
    $compile = Start-Process -FilePath $compiler -ArgumentList $compileArgs -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output ($Name + '-compile.log')) -RedirectStandardError (Join-Path $output ($Name + '-compile.err.log'))
    $ownedProcesses.Add($compile); $entry.compileExit = Wait-Owned $compile
    $compileText = [IO.File]::ReadAllText((Join-Path $output ($Name + '-compile.log'))) +
        [IO.File]::ReadAllText((Join-Path $output ($Name + '-compile.err.log')))
    if ($entry.compileExit -ne 0) { Write-Host $compileText; throw "MUTATION_COMPILE_BLOCKED: $Name" }
    $process = Start-Process -FilePath $executable -ArgumentList @($SelectedCase) -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output ($Name + '.log')) -RedirectStandardError (Join-Path $output ($Name + '.err.log'))
    $ownedProcesses.Add($process); $entry.testExit = Wait-Owned $process
    $log = [IO.File]::ReadAllText((Join-Path $output ($Name + '.log'))); Write-Host $log
    $summary = [regex]::Match($log, '(?m)^NPC-TUTORIAL cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw "MUTATION_SUMMARY_MISSING: $Name" }
    $entry.checks = [int]$summary.Groups[2].Value; $entry.failures = [int]$summary.Groups[3].Value
    $entry.errors = [int]$summary.Groups[4].Value
    if ($entry.errors -ne 0 -or $entry.testExit -notin @(0, 1)) { throw "MUTATION_RUNTIME_BLOCKED: $Name" }
    return [pscustomobject]@{result=$entry; log=$log}
}
$failure = $null
Write-Output "NPC_TUTORIAL_KILL_OUTPUT=$output"
try {
    foreach ($dependency in $dependencies) {
        $path = Join-Path $output $dependency; $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $path
    }
    foreach ($fixture in $fixtures) { $null = Write-Scratch $fixture ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $fixture))) }
    $null = Write-Scratch 'NpcTutorialProduct.cs' $product
    $executable = Join-Path $output 'NpcTutorialKill.exe'; $scratch.Add($executable)
    $files = @('NpcTutorialProduct.cs', 'NpcTutorialKillFixture.cs', 'NpcTutorialKillTests.cs')
    $compileArgs = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:EtgMultiplayer.EtgMultiplayerPlugin', '/r:System.dll', '/r:System.Core.dll',
        ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')), ('/out:"{0}"' -f $executable)) +
        @($files | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
    $compile = Start-Process -FilePath $compiler -ArgumentList $compileArgs -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $ownedProcesses.Add($compile); $report.compileExit = Wait-Owned $compile
    $compileText = [IO.File]::ReadAllText((Join-Path $output 'compile.log')) + [IO.File]::ReadAllText((Join-Path $output 'compile.err.log'))
    if ($report.compileExit -ne 0) { Write-Host $compileText; throw "COMPILE_BLOCKED: $output" }
    $process = Start-Process -FilePath $executable -ArgumentList @($Case) -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $ownedProcesses.Add($process); $report.testExit = Wait-Owned $process
    $log = [IO.File]::ReadAllText((Join-Path $output 'run.log')); Write-Host $log
    $summary = [regex]::Match($log, '(?m)^NPC-TUTORIAL cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw 'SUMMARY_MISSING' }
    $report.checks = [int]$summary.Groups[2].Value; $report.failures = [int]$summary.Groups[3].Value
    $report.errors = [int]$summary.Groups[4].Value
    if ($report.errors -ne 0 -or $report.testExit -notin @(0, 1)) { throw 'RUNTIME_BLOCKED' }
    if ($report.testExit -ne 0) { throw 'BEHAVIORAL_FAILURE' }
    if ($IncludeMutations) {
        $mutations = @(
            @{name='same-room-unrelated'; case='same-room-unrelated';
                before='&& ReferenceEquals(npc.HostileObject, actor)) { tutorialKnight = true; break; }';
                after=') { tutorialKnight = true; break; }'; expected='same-room unrelated death does not emit tutorial packet'},
            @{name='any-state'; case='non-wait-state';
                before='|| binding.Machine.Fsm.ActiveState.Name != "Wait For Fight End") return;';
                after=') return;';
                expected='non-wait packet leaves the applied sequence unset'},
            @{name='replay-duplicate'; case='duplicate-old';
                before='binding.AppliedSequence = value.Sequence;' ;
                after='binding.AppliedSequence = value.Sequence; binding.Machine.Fsm.Event("enemyKilled");';
                expected='duplicate sequence never calls the FSM event'},
            @{name='wrong-room-key'; case='wrong-identity';
                before='int id = NetworkRoomKey(npc.ParentRoom.area.basePosition);';
                after='int id = NetworkRoomKey(new IntVector2(300, 200));';
                expected='different room origin does not apply'},
            @{name='drop-held-pending'; case='late-binding';
                before='if (binding.AppliedSequence == pending.Sequence) npcTutorialPending.Remove(id);' ;
                after='GC.KeepAlive(id);';
                expected='held packet is consumed from pending on binding'},
            @{name='drop-early-pending'; case='pending-until-wait';
                before="`n            npcTutorialPending[id] = value;";
                after='            GC.KeepAlive(value);';
                expected='pending packet applies once after FSM reaches Wait For Fight End'},
            @{name='non-session-sequence'; case='host-only';
                before='|| !sessionStarted || IsClient) return;';
                after='|| IsClient) return;';
                expected='non-session finalization does not consume a sequence'},
            @{name='stale-clears-newer'; case='pending-ordering';
                before='if (handled)';
                after='if (false)';
                expected='stale duplicate must not discard newer pending'}
        )
        foreach ($mutation in $mutations) {
            $count = [regex]::Matches($product, [regex]::Escape($mutation.before)).Count
            if ($count -ne 1) { throw "MUTATION_NOT_UNIQUE: $($mutation.name) count=$count" }
            $changed = $product.Replace($mutation.before, $mutation.after)
            $result = Run-Variant $mutation.name $changed $mutation.case
            $rejected = $result.result.testExit -eq 1 -and $result.result.failures -gt 0 -and
                $result.log.Contains('FAIL: ' + $mutation.expected)
            $report.mutations[-1].rejected = $rejected
            $report.mutations[-1].expected = $mutation.expected
            if (-not $rejected) { throw "MUTATION_NOT_BEHAVIORALLY_REJECTED: $($mutation.name)" }
        }
    }
    $report.status = 'PASS'
}
catch {
    $failure = $_; $report.status = 'ERROR'; $report.error = $_.Exception.Message
}
finally {
    try {
        foreach ($process in $ownedProcesses) { if (-not $process.HasExited) { throw "OWNED_PROCESS_RUNNING: $($process.Id)" } }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'OUTPUT_OUTSIDE_TEMP' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) {
                    throw 'SCRATCH_OWNERSHIP_CHANGED'
                }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    }
    catch {
        $report.cleanup = 'BLOCKED'; $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_TUTORIAL_KILL_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
