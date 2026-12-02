param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$SourceRevision,
    [switch]$CompileOnly,
    [switch]$ExpectRegression,
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('etgm-chest-carry-recovery-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 with -NoProfile required.' }
if ($CompileOnly -and $ExpectRegression) { throw 'CompileOnly cannot observe regression.' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-chest-carry-recovery-', [StringComparison]::Ordinal)) {
    throw 'Fresh named direct child of TEMP required.'
}
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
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
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Source-Text([string]$Path) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $project $Path)) }
    $text = & git -C $project show "${SourceRevision}:$Path"
    if ($LASTEXITCODE -ne 0) { throw "Source missing: $Path" }
    return $text -join "`n"
}
function Members([string]$Text, [string]$ClassName, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($types.Count -ne 1) { throw "Class not unique: $ClassName" }
    foreach ($name in $Names) {
        $found = @($types[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($found.Count -ne 1) { throw "Member not unique: $ClassName.$name" }
        $text = $found[0].ToString()
        if ($found[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
            $text = '[MethodImpl(MethodImplOptions.NoInlining)]' + $text
        }
        $text
    }
}
$carry = Source-Text 'src/EtgMultiplayerChestCarry.cs'
$carryNames = @('ChestCarryRecordLimit', 'ChestCarrySpawnsPerFrame', 'ChestCarryHistoryLimit',
    'ChestCarryResolvedTokenLimit', 'ChestCarryFloorPlanDelay', 'ChestCarryReannounceDelay',
    'ChestCarryAnnounceRetryInterval', 'chestCarryChestosField', 'chestCarryIsSpawningField', 'chestCarryAuthorityEnabled',
    'PendingChestCarry', 'HostChestCarry', 'pendingChestCarries', 'pendingChestCarryOrder',
    'hostChestCarries', 'hostChestCarryOrder', 'hostCarryResolvePackets', 'hostCarryResolvePacketOrder',
    'chestCarryScratch', 'chestCarryRecordScratch', 'hostChestCarryToken', 'chestCarryFloor',
    'chestCarryPlanAt', 'chestCarryReannounceAt', 'chestCarryReannouncePending',
    'chestCarryAnnounces', 'chestCarryDuplicates', 'chestCarryFailed', 'chestCarryLogLast', 'chestCarryLogSuppressed',
    'ChestCarryChestos', 'ChestCarrySetSpawning', 'ChestCarryMidGamePrefix', 'ChestCarryMidGamePostfix',
    'LocalHasDoubleTeleporters', 'HasLiveCarry', 'AnnounceChestCarry', 'RegisterHostLocalCarry',
    'ProcessHostCarry', 'SendChestCarryAck', 'SpawnCarriedChest', 'ChestCarryFindCell', 'RemoveCachedChest',
    'MarkChestCarryOccupied', 'RememberHostCarryResolve', 'ChestCarryKey', 'ChestCarrryQualityName', 'ChestCarryLog')
if ($carry.Contains('private void TakeOverChestCarry(')) { $carryNames += 'TakeOverChestCarry' }
$product = 'using System; using System.IO; using System.Reflection; using System.Collections.Generic; using System.Runtime.CompilerServices; using UnityEngine; using Dungeonator; using HarmonyLib; using Pathfinding; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$product += (Members $carry 'EtgMultiplayerPlugin' $carryNames) -join "`n"
$product += (Members (Source-Text 'src/EtgMultiplayerPickupState.cs') 'EtgMultiplayerPlugin' @(
    'PickupState', 'PassivePickedThisRun', 'ActivePickedThisRun', 'applyingPickupState',
    'EquipmentKind', 'ReconstructMergedVolley', 'ApplyPickupState')) -join "`n"
$product += (Members (Source-Text 'src/EtgMultiplayerRecoveryState.cs') 'EtgMultiplayerPlugin' @(
    'RecoveryEquipment', 'CreateRecoveryItem', 'RecoveryItemMounted', 'MountRecoveryItem', 'DeserializeRecoveryItem')) -join "`n"
$product += '}}'
$product += 'namespace EtgMultiplayer { public static class WireProtocol {'
$product += (Members (Source-Text 'src/EtgMultiplayerProtocol.cs') 'WireProtocol' @('Magic', 'Revision')) -join "`n"
$product += '}}'
$native = 'using System; using System.Collections; using System.Collections.Generic; using System.Runtime.CompilerServices; '
$native += 'public partial class ChestTeleporterItem {'
$native += (Members ([IO.File]::ReadAllText((Join-Path $nativeRoot 'ChestTeleporterItem.cs'))) 'ChestTeleporterItem' @('MidGameDeserialize')) -join "`n"
$native += '} public partial class CachedChestData {'
$native += (Members ([IO.File]::ReadAllText((Join-Path $nativeRoot 'CachedChestData.cs'))) 'CachedChestData' @('m_glitch', 'm_rainbow', 'm_synergy', 'chestQuality', 'm_isLocked', 'Serialize', 'Deserialize')) -join "`n"
$native += 'public CachedChestData(string data) { Deserialize(data); }}'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$scratch = @('ProductMethods.cs', 'NativeMethods.cs', 'ChestCarryWire.cs', 'EtgMultiplayerPacketSlice.cs', 'ChestCarryRecoveryTests.exe') + $dependencies
$report = [ordered]@{
    issue = 1190; status = 'NOT_RUN'; sourceDirectory = $project
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'WORKTREE' })
    compileOnly = [bool]$CompileOnly; expectRegression = [bool]$ExpectRegression
    compileExit = $null; testExit = $null; checks = $null; failures = $null; errors = $null
    outputDirectory = $output; cleanup = 'NOT_RUN'; nativeUnity = $false; window = 'NOT_USED'
    boundaries = @(
        'Real Harmony patches extracted native ChestTeleporterItem.MidGameDeserialize unchanged; native CachedChestData fields/Serialize/Deserialize are extracted unchanged.'
        'Product CreateRecoveryItem/ApplyPickupState/MountRecoveryItem/DeserializeRecoveryItem, carry takeover, host registration, client announce, spawn decision and ProcessHostCarry run unchanged.'
        'Orchestration models ApplyRecoveryInventory holding applyingPickupState throughout its create/mount/final-deserialize phases. Full inventory restoration is outside this runner.'
        'Unity clone, inventory insertion, launch coroutine, terrain and CachedChestData.SpawnChest are models; spawn counters are CLR port calls, not native chest creation.'
        'Ground-transfer cases start from serialized cache delivery through ApplyPickupState; native PlayerItem.Drop does not copy ordinary cached data and is not claimed as covered.'
        'Network transport is an in-memory sink. No game launch, Unity/Wwise, Steam, saves, deployment or WINDOW pairing.'
    )
}
$failure = $null
Write-Output "CHEST_CARRY_RECOVERY_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    [IO.File]::WriteAllText((Join-Path $output 'ProductMethods.cs'), $product, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $output 'NativeMethods.cs'), $native, [Text.UTF8Encoding]::new($false))
    $wire = Source-Text 'src/EtgMultiplayerChestCarryWire.cs'
    [IO.File]::WriteAllText((Join-Path $output 'ChestCarryWire.cs'), $wire, [Text.UTF8Encoding]::new($false))
    foreach ($dependency in $dependencies) {
        Copy-Item -LiteralPath (Join-Path $game "BepInEx/core/$dependency") -Destination $output
    }
    $executable = Join-Path $output 'ChestCarryRecoveryTests.exe'
    $compileArguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-', '/r:System.dll', '/r:System.Core.dll',
        "/r:$(Join-Path $output '0Harmony.dll')", "/out:$executable",
        (Join-Path $output 'ProductMethods.cs'), (Join-Path $output 'NativeMethods.cs'),
        (Join-Path $output 'ChestCarryWire.cs'), (Join-Path $PSScriptRoot 'ChestCarryRecoveryTests.cs'))
    if ($wire.Contains('PacketSlice')) {
        $slice = Join-Path $output 'EtgMultiplayerPacketSlice.cs'
        [IO.File]::WriteAllText($slice, (Source-Text 'src/EtgMultiplayerPacketSlice.cs'), [Text.UTF8Encoding]::new($false))
        $compileArguments += $slice
    }
    $compilerOutput = @(& $compiler @compileArguments 2>&1)
    $report.compileExit = $LASTEXITCODE
    $compilerOutput | Set-Content -LiteralPath (Join-Path $output 'compile.txt') -Encoding utf8NoBOM
    if ($report.compileExit -ne 0) { $compilerOutput | Write-Output; throw 'Chest carry recovery compile failed.' }
    if ($CompileOnly) { $report.status = 'COMPILED_NOT_EXECUTED' }
    else {
        $testOutput = @(& $executable 2>&1)
        $report.testExit = $LASTEXITCODE
        $testOutput | Set-Content -LiteralPath (Join-Path $output 'run.txt') -Encoding utf8NoBOM
        $testOutput | Write-Output
        $summary = [regex]::Match(($testOutput -join "`n"), 'CHEST_CARRY_RECOVERY checks=(\d+) failures=(\d+) errors=(\d+)')
        if (-not $summary.Success) { throw 'Missing test summary.' }
        $report.checks = [int]$summary.Groups[1].Value
        $report.failures = [int]$summary.Groups[2].Value
        $report.errors = [int]$summary.Groups[3].Value
        if ($report.errors -ne 0 -or $report.checks -eq 0) { throw 'Test error or no checks.' }
        $report.status = if ($report.testExit -eq 0 -and $report.failures -eq 0) { 'PASS_SCOPED' } else { 'FAIL' }
        if ($ExpectRegression) {
            if ($report.testExit -ne 1 -or $report.failures -eq 0) { throw 'Expected regression not observed.' }
            $report.status = 'EXPECTED_REGRESSION'
        } elseif ($report.status -ne 'PASS_SCOPED') { throw 'Chest carry recovery regression failed.' }
    }
} catch {
    $failure = $_
    if ($report.status -eq 'NOT_RUN') { $report.status = 'ERROR' }
    $report.error = $_.Exception.Message
} finally {
    try {
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.ExecutablePath -and
            $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($consumers.Count -ne 0) { throw 'Output has active consumer.' }
        foreach ($leaf in $scratch) {
            $path = [IO.Path]::GetFullPath((Join-Path $output $leaf))
            if ([IO.Path]::GetDirectoryName($path) -ne $output) { throw 'Cleanup path outside output.' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $report.cleanup = 'OWNED_SOURCES_BINARIES_REMOVED_REPORTS_RETAINED'
    } catch { $report.cleanup = 'BLOCKED: ' + $_.Exception.Message; if (-not $failure) { $failure = $_ } }
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
if ($failure) { throw $failure }
Write-Output "CHEST_CARRY_RECOVERY_STATUS=$($report.status)"
