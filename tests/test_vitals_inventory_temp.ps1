#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = $SourceRoot
$baseline = '1da1e3e7'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct TEMP child.'
}
function Product([string]$File) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project $File)) }
    $lines = & git -C $project show ($baseline + ':' + $File)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $File" }
    return $lines -join "`n"
}
function Method([string]$File, [string]$Name) {
    $matches = [regex]::Matches((Product $File), '(?ms)^        private (?:static )?[^\r\n]+\b' + $Name + '\([^)]*\)\s*\{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Expected one method: $File $Name" }
    return $matches[0].Value
}
function Field([string]$File, [string]$Name) {
    $matches = [regex]::Matches((Product $File), '(?ms)^        private (?:const|readonly) [^\r\n=]+\b' + $Name + '\s*=.*?;')
    if ($matches.Count -ne 1) { throw "Expected one field: $File $Name" }
    return $matches[0].Value
}
$vitals = 'src/EtgMultiplayerVitals.cs'
$combat = 'src/EtgMultiplayerCombat.cs'
$parts = [Collections.Generic.List[string]]::new()
foreach ($name in @('VitalsEquipBytes','VitalsRecordSize','VitalsCoreSize','MsgVitalsReport','MsgVitalsSnapshot')) {
    $parts.Add((Field $vitals $name))
}
foreach ($name in @('BuildVitalsReportPacket','WriteVitalsRecord','ReadVitalsRecord','WriteVitalsCore','ReadVitalsCore')) {
    $parts.Add((Method $vitals $name))
}
$send = [regex]::Match((Method $vitals 'TickPlayerVitals'), '(?ms)^                    byte\[\] packet = BuildVitalsReportPacket\(mySlot\);.*?(?=^                \})')
if (-not $send.Success) { throw 'Missing production report-send block.' }
$parts.Add('private void EmitReportTick() {' + "`n" + $send.Value + "`n}")
if ($Control -eq 'Current') {
    $parts.Add((Field $vitals 'VitalsPagesPerTick'))
    $parts.Add((Field $vitals 'vitalsSendEquipment'))
    if ((Product $vitals).Contains('private readonly Dictionary<int, PlayerVitals> vitalsSnapshotIncoming')) {
        $parts.Add((Field $vitals 'vitalsSnapshotIncoming'))
    }
    $parts.Add((Field $combat 'StatsMaxHistoryRecords'))
    $parts.Add((Method 'src/EtgMultiplayerSession.cs' 'ReleaseDepartedSeat'))
    $parts.Add((Method 'src/EtgMultiplayerSession.cs' 'RemoveRemotePlayer'))
    $parts.Add((Method 'src/EtgMultiplayerIdentity.cs' 'BindPeerOrigin'))
    $parts.Add((Method 'src/EtgMultiplayerPersonalLootDedup.cs' 'RecordPersonalSlotEquipmentText'))
    foreach ($name in @('WriteVitalsNetworkRecord','ReadVitalsNetworkRecord','AssembleVitalsEquipment',
        'AcceptVitalsReport','AcceptPlayerVitals','BroadcastPlayerVitals','HandleVitalsSnapshot',
        'WriteVitalsCoreRecord','ReadVitalsCoreRecord')) { $parts.Add((Method $vitals $name)) }
    foreach ($name in @('StatsRecordSize','StatsSharesSize','StatsCardSize','StatsMaxCardItems','StatsMaxShares',
        'StatsShareSize','StatsCardItemsSize','StatsCardItemsTextBytes','StatsCardResourceBytes','StatsIdentityOffset',
        'StatsParticipationOffset','StatsFlagDeparted','StatsFlagRetired','StatsFlagFull','StatsCardOffset','StatsSharesOffset','MsgRunStats')) {
        $parts.Add((Field $combat $name))
    }
    foreach ($name in @('WriteRunStatsRecord','WriteRunStatsShares','StatsShareCompare','RoomShareHash',
        'WriteRunStatsCard','ReadRunStatsRecord','WriteCardText','ReadCardText','CloneRunStats',
        'RetireParticipantStats','HandleRunStats','ApplyRunStatsRecord')) {
        $parts.Add((Method $combat $name))
    }
    $parts.Add((Method 'src/EtgMultiplayerScoreboard.cs' 'ApplyCardItemsText'))
    $parts.Add((Method 'src/EtgMultiplayerScoreboard.cs' 'CardItemsText'))
    $parts.Add((Method $vitals 'ReadRecoveryEquipmentText'))
    foreach ($name in @('RecoveryMagic','MaxRecoveryBytes','RecoveryFormat','HostCheckpointFormat','ClientJournalFormat')) {
        $parts.Add((Field 'src/EtgMultiplayerRecoveryState.cs' $name))
    }
    foreach ($name in @('PackRecoveryFile','UnpackRecoveryFile')) {
        $parts.Add((Method 'src/EtgMultiplayerRecoveryState.cs' $name))
    }
}
$generated = 'using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Security.Cryptography; using System.Text; using UnityEngine;' +
    "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($parts -join "`n") + "`n} }"
$null = New-Item -ItemType Directory -Path $Out
$productFile = Join-Path $Out 'VitalsInventoryProduct.cs'
[IO.File]::WriteAllText($productFile, $generated)
$inputs = @($productFile, (Join-Path $PSScriptRoot 'VitalsInventoryTests.cs'), (Join-Path $project 'src/EtgMultiplayerMeterWire.cs'), (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs'))
if ($Control -eq 'Current') {
    $inputs += Join-Path $project 'src/EtgMultiplayerVitalsEquipmentWire.cs'
    $inputs += Join-Path $project 'src/EtgMultiplayerStatsEquipment.cs'
    $inputs += Join-Path $project 'src/EtgMultiplayerPersonalLootDedupRules.cs'
    foreach ($name in 'CompatWireMap','CompatPickups','CompatCatalogHello','CompatEquipmentRefs') {
        $inputs += Join-Path $project "src/EtgMultiplayer$name.cs"
    }
    $inputs += Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
    # Known equipment families in the stock asset survey; omit holes and non-equipment pickups.
    $survey = [IO.File]::ReadAllText((Join-Path $project 'docs/current/gun-sync-discovery-20261017/resource-verification.json')) | ConvertFrom-Json
    $slots = ($survey.database.entries | Sort-Object index | ForEach-Object {
        switch ($_.class) {
            'Gun' { 'G' }
            { $_ -in 'SpawnObjectPlayerItem','HealPlayerItem' } { 'A' }
            { $_ -in 'BasicStatPickup','CompanionItem','ComplexProjectileModifier','TableFlipItem','PlayerOrbitalItem','BulletStatusEffectItem','BlankModificationItem','IounStoneOrbitalItem','NotePassiveItem','GunVolleyModificationItem','BulletArmorItem' } { 'P' }
            default { '-' }
        }
    }) -join ''
}
$exe = Join-Path $Out 'VitalsInventoryTests.exe'
[string[]]$defines = @(if ($Control -eq 'Baseline') { '-define:BASELINE' } else { '-define:VITALS_STOCK;INSTALLED_PICKUP_FIXTURE' })
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" @defines @inputs 2>&1 |
    Set-Content -LiteralPath (Join-Path $Out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Vitals inventory fixture compilation failed: $Out" }
$output = @(& $exe $slots)
$testExit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $Out 'test.log')
$output
if ($Control -eq 'Baseline') {
    if ($testExit -ne 1 -or $output[-1] -cne 'FAIL: long inventory survives report and snapshot unchanged') {
        throw 'Baseline did not expose the long-inventory defect.'
    }
    'EXPECTED_BASELINE_REGRESSION'
} elseif ($testExit -ne 0 -or $output[-1] -notmatch '^PASS VITALS_INVENTORY checks=\d+$') {
    throw "Vitals inventory regression failed: $Out"
}
