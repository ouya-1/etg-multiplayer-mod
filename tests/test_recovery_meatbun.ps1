param(
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceRevision = '',
    [string]$SourceRoot = '',
    [switch]$RecoveryContainers,
    [switch]$ExpectMeatBun,
    [switch]$HistoricalContainerInputs, # Replay the original unregistered sample IDs on PR09 (expected FAIL).
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-recovery-meatbun-run-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$sourceDirectory = if ($SourceRoot) { (Resolve-Path -LiteralPath $SourceRoot).Path } else { Join-Path $project 'src' }
if (Test-Path -LiteralPath (Join-Path $sourceDirectory 'src')) { $sourceDirectory = Join-Path $sourceDirectory 'src' }
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot) { throw 'Output must be a fresh direct child of TEMP.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists; preserve previous results.' }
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
function Read-Source([string]$Name, [string]$Revision) {
    if ($Revision) {
        $text = & git -C $project show ($Revision + ':src/' + $Name)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $Name at selected revision." }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $sourceDirectory $Name))
}
function Read-Unique([string]$Text, [string]$Pattern, [string]$Label) {
    $found = [regex]::Matches($Text, $Pattern)
    if ($found.Count -ne 1) { throw "Source member not unique: $Label" }
    return $found[0].Value
}
function Read-Method([string]$Text, [string]$Name) {
    return Read-Unique $Text ('(?ms)^        private [^\r\n]*\b' + $Name + '\([^)]*\).*?^        \}') $Name
}
Assert-NoReparse $output
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'RecoveryMeatBunTests.cs'
foreach ($path in @($compiler, $fixture)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
$members = [ordered]@{
    'EtgMultiplayerRecoveryState.cs' = @('CaptureRecoveryInventory', 'CaptureRecoveryChallengeMode',
        'RequireRecovery', 'ValidateRecoveryInventory', 'WriteRecoveryEquipment', 'ReadRecoveryEquipment',
        'EncodeRecoveryInventory', 'DecodeRecoveryInventory', 'ValidateRecoveryAssets', 'ApplyRecoveryInventory')
    'EtgMultiplayerRecoveryJournal.cs' = @('EncodeClientJournal', 'DecodeClientJournal')
    'EtgMultiplayerHostCheckpointState.cs' = @('ReadCheckpointBytes', 'EncodeCheckpointPlayer', 'DecodeCheckpointPlayer')
}
$classes = @{
    'EtgMultiplayerRecoveryState.cs' = @('RecoveryEquipment', 'RecoveryInventory')
    'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop', 'ClientRecoveryJournal')
    'EtgMultiplayerHostCheckpointState.cs' = @('CheckpointPlayer')
}
$fields = @{
    'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes', 'RecoverySelectedItem', 'applyingRecovery',
        'recoveryInventoryQuarantine', 'recoveryChallengeNoneKnown', 'recoveryChallengeChangeDepth')
    'EtgMultiplayerHostCheckpointState.cs' = @('MaxCheckpointPlayerBytes')
}
$equipmentTextDependency = (Read-Source 'EtgMultiplayerRecoveryJournal.cs' $SourceRevision).Contains('ReadRecoveryEquipmentText(') `
    -or (Read-Source 'EtgMultiplayerHostCheckpointState.cs' $SourceRevision).Contains('ReadRecoveryEquipmentText(')
if ($equipmentTextDependency -or $RecoveryContainers) {
    $members['EtgMultiplayerVitals.cs'] = @('ReadRecoveryEquipmentText')
    $members['EtgMultiplayerScoreboard.cs'] = @('CardItemsText', 'RecoveryInventoryItems', 'AddRecoveryItem')
}
$recoveryRefs = $RecoveryContainers -and (Read-Source 'EtgMultiplayerHostCheckpointState.cs' $SourceRevision).Contains('RecoveryPickupRefs')
$wholeSources = @()
if ($RecoveryContainers) {
    $wholeSources += @('EtgMultiplayerCrestOfferingWire.cs', 'EtgMultiplayerProjectileWire.cs')
    $members['EtgMultiplayerHostCheckpointState.cs'] += @('WriteCheckpointString', 'ReadCheckpointString',
        'ReadCheckpointBool', 'EncodeHostCheckpoint', 'DecodeHostCheckpoint')
    $classes['EtgMultiplayerHostCheckpointState.cs'] += 'HostCheckpoint'
    $members['EtgMultiplayerPickupState.cs'] = @('EncodePickupState', 'DecodePickupState')
    if ((Read-Source 'EtgMultiplayerPickupState.cs' $SourceRevision).Contains('EncodePickupStateCore(')) {
        $members['EtgMultiplayerPickupState.cs'] += @('PickupStateEncodedSize', 'EncodePickupStateCore', 'DecodePickupStateCore')
    }
    $classes['EtgMultiplayerPickupState.cs'] = @('PickupState')
    $fields['EtgMultiplayerPickupState.cs'] = @('PickupStateMinimum', 'MaxPickupStateBytes')
    $members['EtgMultiplayerCrestRecovery.cs'] = @('WriteCrestRecovery', 'ReadCrestRecovery', 'ValidateCrestRecovery')
    $classes['EtgMultiplayerCrestRecovery.cs'] = @('CrestRecoverySnapshot')
    $fields['EtgMultiplayerVitals.cs'] = @('VitalsEquipBytes', 'VitalsRecordSize', 'VitalsCoreSize')
    $members['EtgMultiplayerScoreboard.cs'] += 'ApplyCardItemsText'
    $members['EtgMultiplayerCombat.cs'] = @()
    $fields['EtgMultiplayerCombat.cs'] = @('StatsRecordSize', 'StatsShareSize', 'StatsMaxShares', 'StatsSharesSize',
        'StatsMaxCardItems', 'StatsCardItemsSize', 'StatsCardItemsTextBytes', 'StatsCardResourceBytes', 'StatsCardSize')
    $members['EtgMultiplayerNpcJailKey.cs'] = @()
    $fields['EtgMultiplayerNpcJailKey.cs'] = @('NpcJailKeyId')
    if ($recoveryRefs) {
        $wholeSources += @('EtgMultiplayerRecoveryPickupRefs.cs', 'EtgMultiplayerRecoveryPickupState.cs',
            'EtgMultiplayerRecoveryRecordRefs.cs', 'EtgMultiplayerCompatEquipmentRefs.cs',
            'EtgMultiplayerCompatPickups.cs', 'EtgMultiplayerCompatWireMap.cs', 'EtgMultiplayerCompatCatalogHello.cs')
        $members['EtgMultiplayerPickupState.cs'] += 'EquipmentKind'
        $pickup = Read-Source 'EtgMultiplayerPickupState.cs' $SourceRevision
        foreach ($member in @('TryMetronomeGun', 'TryMetronomeLayout')) {
            if ($pickup.Contains("$member(")) { $members['EtgMultiplayerPickupState.cs'] += $member }
        }
        $members['EtgMultiplayerVitals.cs'] += @('WriteVitalsRecord', 'ReadVitalsRecord')
        $members['EtgMultiplayerCombat.cs'] += @('WriteRunStatsCard', 'WriteCardText', 'ReadCardText')
        $fields['EtgMultiplayerCombat.cs'] += @('StatsCardOffset', 'StatsSharesOffset')
        $members['EtgMultiplayerIdentity.cs'] = @()
        $fields['EtgMultiplayerIdentity.cs'] = @('pickupWireMap')
    }
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Reflection; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($name in $members.Keys) {
    $source = Read-Source $name $SourceRevision
    foreach ($member in $members[$name]) { $pieces.Add((Read-Method $source $member)) }
    foreach ($member in $classes[$name]) {
        $pieces.Add((Read-Unique $source ('(?ms)^        private sealed class ' + $member + '\b.*?^        \}') $member))
    }
    foreach ($member in $fields[$name]) {
        $declaration = '(?m)^        private (?:(?:const|static|readonly)\s+)*[^\s;=]+\s+' + [regex]::Escape($member) + '\s*(?:=[^;]*;|;)'
        $pieces.Add((Read-Unique $source $declaration $member))
    }
    $legacyName = switch ($name) {
        'EtgMultiplayerRecoveryState.cs' { 'EncodeRecoveryInventory' }
        'EtgMultiplayerRecoveryJournal.cs' { 'EncodeClientJournal' }
        'EtgMultiplayerHostCheckpointState.cs' { 'EncodeCheckpointPlayer' }
    }
    if ($legacyName) {
        $legacy = Read-Method (Read-Source $name 'd8dde9b8') $legacyName
        $legacy = $legacy.Replace(($legacyName + '('), ($legacyName.Replace('Encode', 'EncodeLegacy') + '('))
        $legacy = $legacy.Replace('EncodeRecoveryInventory(', 'EncodeLegacyRecoveryInventory(')
        $pieces.Add($legacy)
    }
    if ($name -eq 'EtgMultiplayerRecoveryState.cs') {
        $legacyDecoder = Read-Method (Read-Source $name 'd8dde9b8') 'DecodeRecoveryInventory'
        $pieces.Add($legacyDecoder.Replace('DecodeRecoveryInventory(', 'DecodeLegacyRecoveryInventory('))
    }
}
if ($RecoveryContainers) {
    $legacyHost = Read-Method (Read-Source 'EtgMultiplayerHostCheckpointState.cs' 'd8dde9b8') 'EncodeHostCheckpoint'
    $pieces.Add($legacyHost.Replace('EncodeHostCheckpoint(', 'EncodeLegacyHostCheckpoint(').Replace(
        'EncodeCheckpointPlayer(', 'EncodeLegacyCheckpointPlayer('))
}
$pieces.Add('} }')
if (-not $recoveryRefs -and 'EncodePickupStateCore' -in $members['EtgMultiplayerPickupState.cs']) {
    $map = Read-Source 'EtgMultiplayerCompatWireMap.cs' $SourceRevision
    $pieces.Add('namespace EtgMultiplayer { internal static class CompatPickupWireMap {')
    foreach ($field in @('FirstExternal', 'GroundExternalIdFlag')) {
        $pieces.Add((Read-Unique $map "(?m)^        internal const \w+ $field = [^;]+;" $field))
    }
    $pieces.Add('} }')
}

$player = [IO.File]::ReadAllText((Join-Path $decompiled 'PlayerController.cs'))
$item = [IO.File]::ReadAllText((Join-Path $decompiled 'HealPlayerItem.cs'))
$modifier = [IO.File]::ReadAllText((Join-Path $decompiled 'StatModifier.cs'))
$stats = [IO.File]::ReadAllText((Join-Path $decompiled 'PlayerStats.cs'))
$native = [Collections.Generic.List[string]]::new()
$native.Add('using System; using System.Collections.Generic; using UnityEngine; public partial class PlayerStats {')
$native.Add((Read-Unique $stats '(?ms)^\tpublic enum StatType\s*\{.*?^\t\}' 'StatType'))
$native.Add('} public class StatModifier {')
$native.Add((Read-Unique $modifier '(?ms)^\tpublic enum ModifyMethod\s*\{.*?^\t\}' 'ModifyMethod'))
foreach ($name in @('statToBoost', 'modifyType', 'amount', 'ignoredForSaveData', 'isMeatBunBuff')) {
    $native.Add((Read-Unique $modifier ('(?m)^\tpublic [^;\r\n]*\b' + $name + ';') $name))
}
$native.Add((Read-Unique $modifier '(?ms)^\tpublic static StatModifier Create\([^)]*\).*?^\t\}' 'StatModifier.Create'))
$native.Add('} public class HealPlayerItem : PlayerItem { public void UseForFixture(PlayerController player) { DoEffect(player); }')
foreach ($name in @('healingAmount', 'healVFX', 'HealsBothPlayers', 'DoesRevive', 'ProvidesTemporaryDamageBuff',
    'TemporaryDamageMultiplier', 'IsOrange', 'HasHealingSynergy', 'HealingSynergyRequired', 'synergyHealingAmount',
    'm_buffedTarget', 'm_temporaryModifier')) {
    $native.Add((Read-Unique $item ('(?m)^\t(?:public|protected) [^;\r\n]*\b' + $name + '\b[^;\r\n]*;') $name))
}
foreach ($name in @('DoEffect', 'GetHealingAmount', 'RemoveTemporaryBuff')) {
    $native.Add((Read-Unique $item ('(?ms)^\t(?:private|protected) [^\r\n]*\b' + $name + '\([^)]*\).*?^\t\}') $name))
}
$damaged = Read-Unique $player '(?ms)^\tprivate void Damaged\([^)]*\).*?^\t\}' 'PlayerController.Damaged'
$cleanup = Read-Unique $damaged '(?ms)^\t\tif \(ownerlessStatModifiers == null\).*?(?=^\t\})' 'Damaged modifier cleanup tail'
$native.Add('} public partial class PlayerController { public void NativeDamageCleanup() {')
$native.Add($cleanup)
$native.Add('} }')

$productPath = Join-Path $output 'ProductMembers.cs'
$nativePath = Join-Path $output 'NativeMembers.cs'
$fixturePath = Join-Path $output 'RecoveryMeatBunTests.cs'
$executable = Join-Path $output 'RecoveryMeatBunTests.exe'
$scratch = @($productPath, $nativePath, $fixturePath, $executable)
$additionalInputs = @()
if ($RecoveryContainers) {
    foreach ($name in @('VitalsRecoveryContainerTests.cs')) {
        $target = Join-Path $output $name
        $additionalInputs += $target
        $scratch += $target
    }
    $selectedSources = @($wholeSources | ForEach-Object { Join-Path $output $_ })
    $additionalInputs += $selectedSources
    $scratch += $selectedSources
    if ($recoveryRefs) {
        $stockPath = Join-Path $output 'stock-classes.txt'
        $scratch += $stockPath
    }
}
$suite = if ($RecoveryContainers) { 'VITALS-RECOVERY-CONTAINERS' } else { 'RECOVERY-MEATBUN' }
$boundaries = if ($RecoveryContainers) {
    @(
        'Actual client-journal, checkpoint-player and whole host-checkpoint encode/decode methods execute from the selected product sources.'
        'Actual inventory/pickup/Crest codecs and equipment text/fallback helpers execute; native mounting and recovery scheduling do not.'
        'Inventory cases contain 0/80/416 items. Crest cases include null/present token and transaction data.'
        'Vitals and cooperative stats use actual product record widths with fixture content sentinels. NPC transaction bytes and native context content are boundary codecs; NPC contributions are empty.'
        'Routes and NPC validation are fixture boundaries. Actual header, roster, length framing, following rows, life records and final equipment tails execute.'
        'Legacy raw payload writers are extracted from d8dde9b8. File Pack/Unpack, native stats content and Vitals network paging are outside this fixture.'
        'The shared meat-bun boundary file is reused. Its 398-case Main is compiled but not selected or executed.'
        'ExpectMeatBun explicitly checks the integrated modifier flag; without it the native flag field is only a boundary and flag preservation is not claimed.'
    )
} else {
    @(
        'Actual capture, inventory codec, validation and complete ApplyRecoveryInventory execute on fixture player objects.'
        'Actual client-journal and checkpoint-player codecs execute, including their inventory length framing and following sections.'
        'Legacy writers are extracted from d8dde9b8, renamed and bound to that revision inventory writer; they are not hand-reimplemented.'
        'Native HealPlayerItem DoEffect/GetHealingAmount/RemoveTemporaryBuff execute with zero healing and temporary damage enabled.'
        'Only the unchanged ownerless-modifier cleanup tail of native PlayerController.Damaged executes; no damage application, death, Unity frame or health transport is simulated.'
        'Equipment lists are empty and equipment callbacks throw if reached. Stats model only multiplicative damage.'
        'Vitals, session-stat and NPC codecs are fixture boundaries with following-section sentinels; their native semantics and file wrapping are outside this fixture.'
        'Client journal validation is a fixture boundary. Inventory validation and checkpoint participant validation are product methods.'
        'SourceRevision permits the same behavioral tests against pre-fix product code. Expected reproduction remains FAIL, not PASS.'
    )
}
if (-not $RecoveryContainers -and $equipmentTextDependency) {
    $boundaries += 'The selected container codecs reference equipment text; the actual ReadRecoveryEquipmentText/CardItemsText/RecoveryInventoryItems/AddRecoveryItem closure is extracted from that same source selection. Equipment remains empty; Crest supports only EOF or explicit null presence.'
}
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'; sourceDirectory = $sourceDirectory; fixtureRoot = $project; suite = $suite
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'WORKTREE' })
    legacyRevision = 'd8dde9b8'; decompiledRoot = $decompiled; outputDirectory = $output
    compileExit = $null; testExit = $null; checks = $null; failures = $null; failedCases = @()
    cleanup = 'NOT_RUN'; nativeUnity = $false; window = 'NOT_USED'
    productMembers = $members; equipmentTextDependency = [bool]$equipmentTextDependency
    boundaries = $boundaries
}
if ($RecoveryContainers) {
    $report.expectMeatBun = [bool]$ExpectMeatBun
    $report.containerInputs = if ($recoveryRefs -and -not $HistoricalContainerInputs) { 'AUDITED_STOCK' } else { 'HISTORICAL' }
    $report.wholeProductSources = $wholeSources
    if ($recoveryRefs) {
        $report.boundaries += 'The real stable directory is built from audited stock slots/classes. Normal samples use installed guns/passives/actives (inventory may repeat); text rows retain 80/416 distinct IDs. HistoricalContainerInputs instead replays the unregistered old integers; no mapping is fabricated.'
        $report.boundaries += 'Product Vitals fixed equipment field, stats card writer/text codec, full container tails and recovery projection run. Stat numeric fields, the Vitals core, empty NPC sections and opaque NPC ledger sentinel content remain boundaries.'
    }
}
$failure = $null
Write-Output "RECOVERY_MEATBUN_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    [IO.File]::WriteAllText($productPath, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($nativePath, ($native -join "`n"), [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $fixture -Destination $fixturePath
    if ($RecoveryContainers) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'VitalsRecoveryContainerTests.cs') -Destination $additionalInputs[0]
        foreach ($name in $wholeSources) {
            [IO.File]::WriteAllText((Join-Path $output $name), (Read-Source $name $SourceRevision))
        }
        if ($recoveryRefs) {
            # The audited list is indexed by the native PickupObjectDatabase slot, including its holes.
            $audit = Get-Content -Raw -LiteralPath (Join-Path $project 'docs/current/gun-sync-discovery-20261017/resource-verification.json') | ConvertFrom-Json
            [IO.File]::WriteAllLines($stockPath, [string[]]$audit.database.entries.class)
        }
    }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/out:"{0}"' -f $executable)) +
        @(@($productPath, $nativePath, $fixturePath) + $additionalInputs | ForEach-Object { '"{0}"' -f $_ })
    if ($RecoveryContainers) {
        $symbols = if ($ExpectMeatBun) { 'VITALS_RECOVERY_CONTAINERS;EXPECT_MEATBUN' } else { 'VITALS_RECOVERY_CONTAINERS' }
        if ($recoveryRefs) { $symbols += ';RECOVERY_PICKUP_REFS' }
        if ($HistoricalContainerInputs) { $symbols += ';HISTORICAL_CONTAINER_INPUTS' }
        $arguments += '/define:' + $symbols
        $arguments += '/main:EtgMultiplayer.VitalsRecoveryContainerTests'
    }
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $compile.WaitForExit()
    $report.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) {
        $report.status = 'COMPILE_FAILED'
        throw "Fixture compilation failed: $output/compile.log"
    }
    $test = Start-Process -FilePath $executable -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test)
    $test.WaitForExit()
    $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, ('(?m)^' + [regex]::Escape($suite) + ' checks=(\d+) failures=(\d+) nativeUnity=false\r?$'))
    if (-not $summary.Success) { throw 'Missing behavioral summary; see run logs.' }
    $report.checks = [int]$summary.Groups[1].Value
    $report.failures = [int]$summary.Groups[2].Value
    $report.failedCases = @($log -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
    $report.status = if ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $failure = $_
    if ($report.status -eq 'NOT_RUN') { $report.status = 'ERROR' }
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" }
        }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has a live consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Scratch outside owned output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'Scratch is a directory.' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "RECOVERY_MEATBUN_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
