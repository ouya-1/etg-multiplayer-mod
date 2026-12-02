param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$SourceRevision = '',
    [ValidateSet('All', 'entry-profile-snapshot', 'departure-and-target-clear', 'clear-without-any-group',
        'host-start-and-floor-reset', 'other-challenge-types', 'native-fallback', 'admission-and-wire',
        'snapshot-retirement-order', 'owner-event-pose')]
    [string]$Case = 'All',
    [switch]$IncludeMutations,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-npc-gunsling-challenge-run-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
if ($IncludeMutations -and $Case -ne 'All') { throw 'Existing mutation suite requires All; omit IncludeMutations for a targeted case.' }
$selectedCaseName = $Case
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    [IO.Path]::GetFileName($output) -notlike 'etgm-npc-gunsling-challenge-run-*') { throw 'Fresh dedicated TEMP child required.' }
if (Test-Path -LiteralPath $output) { throw 'Output exists; preserve previous results.' }
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-NoReparse $output
$revision = ''
if ($SourceRevision) {
    $revisionLines = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Source revision not found: $SourceRevision" }
    $revision = ($revisionLines -join '').Trim()
}
$sources = @{}
function Read-Product([string]$Relative) {
    if ($sources.ContainsKey($Relative)) { return $sources[$Relative] }
    $value = if ($revision) {
        $lines = @(& git -C $project show "${revision}:${Relative}")
        if ($LASTEXITCODE -ne 0) { throw "Selected revision missing $Relative" }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $project $Relative)) }
    $sources[$Relative] = $value.Replace("`r`n", "`n")
    return $sources[$Relative]
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$fixtureFiles = @('NpcGunslingChallengeFixture.cs', 'NpcGunslingChallengeTests.cs')
$parserFiles = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')
$inputs = @($compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($fixtureFiles | ForEach-Object { Join-Path $PSScriptRoot $_ }) +
    @($parserFiles | ForEach-Object { Join-Path $PSHOME $_ })
foreach ($path in $inputs) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
foreach ($parser in $parserFiles) { Add-Type -Path (Join-Path $PSHOME $parser) }
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'
    sourceDirectory = $project
    sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    fixtureDirectory = $PSScriptRoot
    decompiledRoot = $decompiled
    gameDirectory = $game
    outputDirectory = $output
    members = [Collections.Generic.List[object]]::new()
    cases = [Collections.Generic.List[object]]::new()
    mutations = [Collections.Generic.List[object]]::new()
    includeMutations = [bool]$IncludeMutations
    selectedCase = $selectedCaseName
    cleanup = 'NOT_RUN'
    realHarmony = $true
    nativeUnity = $false
    window = 'NOT_USED'
    boundaries = @(
        'SourceDirectory supplies all product inputs; current test worktree supplies fixtures. New partial is required; a pre-feature revision missing it is an infrastructure error, never a behavioral red.'
        'Whole native checker and CheckTargetRoomComplete classes execute, with namespace wrapping and NoInlining on patched checker OnEnter only.'
        'Native ChallengeManager Instance, ChallengeModeType and OnDestroy plus actual product destruction prefix execute. Unity Instantiate registers the root synchronously; Destroy dispatches OnDestroy at explicit fixture frame end. Unity Start scheduling is not reproduced.'
        'snapshot-retirement-order batches real receiver calls before explicit FlushDestroy and also delivers late Temporary after destruction. Sequences and packets come from the real host driver; in-memory UDP reordering model, not a Unity or socket execution.'
        'Full real TickNetworkChallengeRooms, Create/Stop/SetLocal groups, capture/profile writer, receiver, snapshot sender/receiver and ClearNetworkRooms execute without method-body replacement.'
        'Existing ChallengeRoomDriverTests supplies common type/clock/random/floor-data stubs directly. Expanded player/room models preserve its occupancy and selection-counter conventions.'
        'TriggerNewChallenges selects one fixture modifier and invokes the actual InstantiateRoomChallenge/BindRoomChallenge path. This proves driver selection count and transport, not native random weighting or modifier effects.'
        'Transport is an in-memory packet handoff. Resource FSM, payment, combat effects, achievements, minimap/UI, Unity frames, actual network timing and task persistence are not executed.'
        'Owner uplinks pass the connection, not the separately positioned player. World admission, recovery-mode cache, point-to-room resolution and actual modifier effects are outside this fixture; owner-event-pose records calls at the effect boundary.'
        'Three non-temporary challenge types test real entry/exit and native subscriptions, not new completion/participation rules. Native fallback picks the room; fixture random type choice is deterministic.'
    )
}
function Members([string]$Text, [string]$ClassName, [string[]]$Names, [string]$Label) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "Class not unique: $Label $ClassName" }
    $pieces = [Collections.Generic.List[string]]::new()
    foreach ($name in $Names) {
        $matches = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "Member not unique: $Label $name" }
        $pieces.Add($matches[0].ToString())
        $report.members.Add([pscustomobject]@{ file=$Label; member=$name; line=$tree.GetLineSpan($matches[0].Span).StartLinePosition.Line + 1 })
    }
    return $pieces -join "`n"
}
function Type-Text([string]$Text, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $matches = @($tree.GetRoot().DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $Name
    })
    if ($matches.Count -ne 1) { throw "Type not unique: $Name" }
    return $matches[0].ToString().Replace("`r`n", "`n")
}
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    if (-not $scratch.Contains($path)) { $scratch.Add($path) }
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Run-Case([string]$Name, [string]$Product, [string]$Npc, [string]$Wire) {
    $productPath = Write-Scratch 'ProductMembers.cs' $Product
    $npcPath = Write-Scratch 'NpcGunslingProduct.cs' $Npc
    $wirePath = Write-Scratch 'ChallengeRoomWire.cs' $Wire
    $exe = Join-Path $output ($Name + '.exe')
    $scratch.Add($exe)
    $case = [ordered]@{ name=$Name; compileExit=$null; testExit=$null; cases=$null; checks=$null;
        failures=$null; errors=$null; compilerErrors=$null; compilerWarnings=$null }
    $report.cases.Add($case)
    $compileSources = @($productPath, $npcPath, $wirePath) + @(
        'NativeMembers.cs', 'DriverTypes.cs', 'NpcGunslingChallengeFixture.cs', 'NpcGunslingChallengeTests.cs' |
        ForEach-Object { Join-Path $output $_ })
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')),
        ('/out:"{0}"' -f $exe)) + @($compileSources | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output ($Name + '-compile.log')) -RedirectStandardError (Join-Path $output ($Name + '-compile.err.log'))
    $processes.Add($compile)
    $compile.WaitForExit()
    $case.compileExit = $compile.ExitCode
    $compileLog = [IO.File]::ReadAllText((Join-Path $output ($Name + '-compile.log')))
    $case.compilerErrors = [regex]::Matches($compileLog, '\berror CS\d+').Count
    $case.compilerWarnings = [regex]::Matches($compileLog, '\bwarning CS\d+').Count
    if ($compile.ExitCode -ne 0) { Write-Output $compileLog; throw "Compile failed: $Name $output" }
    $test = Start-Process -FilePath $exe -ArgumentList @($selectedCaseName) -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output ($Name + '.log')) -RedirectStandardError (Join-Path $output ($Name + '.err.log'))
    $processes.Add($test)
    $test.WaitForExit()
    $case.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output ($Name + '.log')))
    Write-Host $log
    $summary = [regex]::Match($log, '(?m)^NPC-GUNSLING-CHALLENGE cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw "Summary missing: $Name" }
    $case.cases = [int]$summary.Groups[1].Value
    $case.checks = [int]$summary.Groups[2].Value
    $case.failures = [int]$summary.Groups[3].Value
    $case.errors = [int]$summary.Groups[4].Value
    if ($case.errors -ne 0 -or $case.testExit -notin @(0, 1)) { throw "Execution error: $Name" }
    return [pscustomobject]@{ result=$case; log=$log }
}
$failure = $null
Write-Output "NPC_GUNSLING_CHALLENGE_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    foreach ($dependency in $dependencies) {
        $path = Join-Path $output $dependency
        $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $path
    }
    foreach ($fixture in $fixtureFiles) {
        $null = Write-Scratch $fixture ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $fixture)))
    }
    $driver = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChallengeRoomDriverTests.cs'))
    $driverTypes = [Collections.Generic.List[string]]::new()
    $driverTypes.Add('using System; using System.Collections.Generic;')
    $driverTypes.Add('namespace UnityEngine {')
    foreach ($name in @('Time', 'Random')) { $driverTypes.Add((Type-Text $driver $name)) }
    $driverTypes.Add('}')
    foreach ($name in @('BraveTime', 'IntVector2', 'SpeculativeRigidbody', 'GlobalDungeonData', 'ChallengeFloorData')) {
        $driverTypes.Add((Type-Text $driver $name))
    }
    $null = Write-Scratch 'DriverTypes.cs' ($driverTypes -join "`n")
    $groups = [ordered]@{
        'src/EtgMultiplayerChallengeRooms.cs' = @('ChallengeRoomGroup', 'challengeRoomGroups',
            'challengeModifierBindings', 'challengeManagerBindings', 'challengeOwnerProfiles', 'challengeBossRooms',
            'challengeGeneration', 'challengeSnapshotSequence', 'receivedChallengeSnapshot', 'challengeOwnerSequence',
            'challengeSnapshotTimer', 'challengeProfileTimer', 'InstantiateRoomChallenge', 'RoomChallengeCatalog',
            'BindRoomChallenge', 'OwnerRoomChallenge', 'CreateRoomChallengeGroup', 'StopRoomChallengeGroup',
            'SetLocalRoomChallenge', 'TickNetworkChallengeRooms', 'ClearNetworkChallengeRooms', 'RoomChallengeManagerDestroyPrefix')
        'src/EtgMultiplayerChallengeRoomTransport.cs' = @('challengeWorldEventSequence', 'challengeWaveSequences',
            'BroadcastRoomChallengeSnapshot', 'HandleRoomChallengePacket', 'HandleClientRoomChallengePacket')
        'src/EtgMultiplayerRooms.cs' = @('ClearNetworkRooms')
        'src/EtgMultiplayerNpcModeServices.cs' = @('InstallNpcModeServiceHooks', 'NpcDaisukePaymentPrefix')
    }
    $productPieces = [Collections.Generic.List[string]]::new()
    if ((Read-Product 'src/EtgMultiplayerChallengeRooms.cs').Contains('TickActiveNetworkChallengeRooms')) {
        $groups['src/EtgMultiplayerChallengeRooms.cs'] += @('challengeOccupied', 'challengeOccupantLists', 'challengeGroupTick',
            'AddChallengeOccupant', 'TickActiveNetworkChallengeRooms')
    }
    $productPieces.Add('using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using Dungeonator; using HarmonyLib; using UnityEngine; using HutongGames.PlayMaker.Actions; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $groups.Keys) { $productPieces.Add((Members (Read-Product $file) 'EtgMultiplayerPlugin' $groups[$file] $file)) }
    $productPieces.Add('}}')
    $product = $productPieces -join "`n"
    $npc = Read-Product 'src/EtgMultiplayerNpcGunslingChallenge.cs'
    $wire = Read-Product 'src/EtgMultiplayerChallengeRoomWire.cs'
    $native = [Collections.Generic.List[string]]::new()
    $native.Add('using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using UnityEngine;')
    $native.Add([IO.File]::ReadAllText((Join-Path $decompiled 'ChallengeModeType.cs')))
    $native.Add([IO.File]::ReadAllText((Join-Path $decompiled 'GunslingChallengeType.cs')))
    $native.Add('namespace HutongGames.PlayMaker.Actions {')
    foreach ($name in @('CheckGunslingChallengeComplete', 'CheckTargetRoomComplete')) {
        $text = [IO.File]::ReadAllText((Join-Path $decompiled ('HutongGames.PlayMaker.Actions/' + $name + '.cs')))
        $class = Type-Text $text $name
        if ($name -eq 'CheckGunslingChallengeComplete') {
            $class = $class.Replace('public override void OnEnter()', '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public override void OnEnter()')
        }
        $native.Add($class)
    }
    $native.Add('} public partial class ChallengeManager {')
    $nativeManager = [IO.File]::ReadAllText((Join-Path $decompiled 'ChallengeManager.cs'))
    $native.Add((Members $nativeManager 'ChallengeManager' @('m_instance', 'm_primaryPlayer',
        'CHALLENGE_MODE_ACTIVE', 'Instance', 'ChallengeModeType', 'OnDestroy') 'native/ChallengeManager.cs'))
    $native.Add('}')
    $null = Write-Scratch 'NativeMembers.cs' ($native -join "`n")
    $baseline = Run-Case 'candidate' $product $npc $wire
    $report.status = 'FAIL'
    if ($baseline.result.testExit -eq 0 -and $baseline.result.failures -eq 0) {
        if ($IncludeMutations) {
            $mutations = @(
                @{ name='no-target-record'; unit='npc'; before='plugin.localNpcGunslingTarget = __instance.ChallengeRoom;';
                    after='plugin.localNpcGunslingTarget = null;'; expected='real postfix records target after native temporary setup' },
                @{ name='profile-zero-tail'; unit='product'; before='localNpcGunslingTarget == null ? 0 : NetworkRoomKey(localNpcGunslingTarget.area.basePosition)';
                    after='0'; expected='real profile writer preserves original fields and appends target' },
                @{ name='receiver-ignores-target'; unit='product'; before='AcceptNpcGunslingTarget(BitConverter.ToInt32(packet, 28));';
                    after='GC.KeepAlive(packet);'; expected='host receiver accepts native King injection target' },
                @{ name='departure-kills-root'; unit='product'; before='UnityEngine.Object.Destroy(group.Manager.gameObject);';
                    after='UnityEngine.Object.Destroy(group.Manager.gameObject); if (!IsClient && ChallengeManager.Instance != null && group.Manager.ChallengeMode == ChallengeModeType.GunslingKingTemporary) UnityEngine.Object.Destroy(ChallengeManager.Instance.gameObject);';
                    expected='last occupant departure stops group but retains temporary root' },
                @{ name='clear-keeps-root'; unit='product'; before='&& !root.GunslingTargetRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)';
                    after='&& false'; expected='cleared unvisited target retires root without requiring a prior group' },
                @{ name='floor-keeps-target'; unit='product'; before='localNpcGunslingTarget = null;';
                    after='GC.KeepAlive(localNpcGunslingTarget);'; expected='full floor ClearNetworkRooms clears local target'; occurrence=2 },
                @{ name='no-native-fallback'; unit='npc'; before='matches = connected == target;';
                    after='matches = false;'; expected='host accepts equivalent fallback without client injection mutation' },
                @{ name='temporary-only-filter-removed'; unit='npc'; before='|| __instance.ChallengeType != GunslingChallengeType.DAISUKE_CHALLENGES';
                    after=''; expected='non-temporary type bypasses target registration NO_DAMAGE' }
            )
            foreach ($mutation in $mutations) {
                $units = @{ product=$product; npc=$npc; wire=$wire }
                $matches = [regex]::Matches($units[$mutation.unit], [regex]::Escape($mutation.before))
                $expectedCount = if ($mutation.ContainsKey('occurrence')) { $mutation.occurrence } else { 1 }
                if ($matches.Count -ne $expectedCount) { throw "Mutation match count differs: $($mutation.name) count=$($matches.Count)" }
                if ($mutation.ContainsKey('occurrence')) {
                    $match = $matches[$mutation.occurrence - 1]
                    $units[$mutation.unit] = $units[$mutation.unit].Remove($match.Index, $match.Length).Insert($match.Index, $mutation.after)
                } else { $units[$mutation.unit] = $units[$mutation.unit].Replace($mutation.before, $mutation.after) }
                $case = Run-Case $mutation.name $units.product $units.npc $units.wire
                $rejected = $case.result.testExit -eq 1 -and $case.result.failures -gt 0 -and
                    $case.result.errors -eq 0 -and $case.log.Contains(': ' + $mutation.expected)
                $targetFailure = @($case.log -split '\r?\n' | Where-Object { $_.StartsWith('FAIL ') -and $_.Contains(': ' + $mutation.expected) })
                $rejected = $rejected -and $targetFailure.Count -gt 0
                $report.mutations.Add([pscustomobject]@{ name=$mutation.name; rejected=$rejected; expected=$mutation.expected })
                if (-not $rejected) { throw "Mutation not behaviorally rejected: $($mutation.name)" }
            }
        }
        $report.status = 'PASS'
    }
} catch {
    $failure = $_
    $report.status = 'ERROR'
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) { if (-not $process.HasExited) { throw "Owned process active: $($process.Id)" } }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has live consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'Scratch is directory.' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_GUNSLING_CHALLENGE_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
