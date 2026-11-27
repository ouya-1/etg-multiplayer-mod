param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if (Test-Path -LiteralPath $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse ancestor: $ancestor" }
    }
    $parent = [IO.Path]::GetDirectoryName($ancestor)
    if ($parent -eq $ancestor) { break }
    $ancestor = $parent
}
$null = New-Item -ItemType Directory -Path $output
$sources = @{}
foreach ($file in @('EtgMultiplayerScoreboard.cs', 'EtgMultiplayerCombat.cs', 'EtgMultiplayerIdentity.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerDeathSummary.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerTeamSettlement.cs')) {
    $sources[$file] = if ($BaselineRevision) {
        $text = & git -C $project show ($BaselineRevision + ':src/' + $file)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
        $text -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $project ('src\' + $file))) }
}
$score = $sources['EtgMultiplayerScoreboard.cs']
$combat = $sources['EtgMultiplayerCombat.cs']
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using System.Text; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$methodGroups = @{
    'EtgMultiplayerScoreboard.cs' = @('FreezeSettlement', 'BuildSettlementPacket', 'SettlementChecksum',
        'HandleSettlement', 'RepublishSettlement', 'ResetSettlement',
        'SettlementViewInputs', 'SettlementNamesVersion',
        'SettlementWidthBucket', 'SettlementEnsureView', 'SettlementShortName', 'SettlementParticipationText',
        'SettlementBuildView', 'BuildRoomView', 'TryRemoteRoomLedger', 'RebuildRemoteRoomLedger', 'CountBossRooms',
        'RunDurationSeconds', 'SettlementNumber')
    'EtgMultiplayerCombat.cs' = @('FreezeRoomLedger', 'WriteRunStatsRecord', 'ReadRunStatsRecord', 'WriteRunStatsShares',
        'WriteRunStatsCard', 'WriteCardText', 'ReadCardText', 'StatsShareCompare', 'RoomShareHash', 'CloneRunStats', 'IsFinite')
    'EtgMultiplayerIdentity.cs' = @('ReadParticipantId')
    'EtgMultiplayerDeathSummary.cs' = @('FormatDuration')
}
$hasEquipmentPages = $score.Contains('SendSettlementWithEquipment(BroadcastRunPacket)')
if ($hasEquipmentPages) { $methodGroups['EtgMultiplayerScoreboard.cs'] += 'ApplyCardItemsText' }
if ($score.Contains('private void RecordLocalSettlementDeath()')) { $methodGroups['EtgMultiplayerScoreboard.cs'] += 'RecordLocalSettlementDeath' }
$hasTerminalCoordination = $score.Contains('private void ApplyReceivedSettlement()')
if ($hasTerminalCoordination) { $methodGroups['EtgMultiplayerScoreboard.cs'] += 'ApplyReceivedSettlement' }
foreach ($file in $methodGroups.Keys) {
    foreach ($name in $methodGroups[$file]) {
        $matches = [regex]::Matches($sources[$file], '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $file $name" }
        $pieces.Add($matches[0].Value)
    }
}
foreach ($match in [regex]::Matches($combat, '(?ms)^        (?:private|public) const [^\r\n]*\b(?:Stats\w+|MsgRunStats|SettlementPacketFits) = [^;]+;')) { $pieces.Add($match.Value) }
foreach ($match in [regex]::Matches($score, '(?ms)^        private const [^\r\n]*\bSettlement\w+ = [^;]+;')) { $pieces.Add($match.Value) }
foreach ($match in [regex]::Matches($score, '(?m)^        private (?:bool settlementDeathRecorded|float settlementDurationSeconds = -1f|long settlementBossesKilled|Vector2 settlementScroll);')) { $pieces.Add($match.Value) }
foreach ($entry in @(
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewModel'), @('EtgMultiplayerScoreboard.cs', 'SettlementViewRow'),
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewRoom'), @('EtgMultiplayerCombat.cs', 'PlayerRunStats'),
    @('EtgMultiplayerCombat.cs', 'RoomLedgerEntry'), @('EtgMultiplayerCombat.cs', 'RoomLedgerShare')
)) {
    $matches = [regex]::Matches($sources[$entry[0]], '(?ms)^        private sealed class ' + $entry[1] + '\b.*?^        \}')
    if ($matches.Count -ne 1) { throw "Class extraction mismatch: $($entry[1])" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('} }')
if ($hasEquipmentPages) { $pieces.AddRange([string[]](& "$PSScriptRoot/settlement_test_equipment_sources.ps1" $project $BaselineRevision)) }
$gateway = [regex]::Match($sources['EtgMultiplayerMod.cs'], '(?ms)case MsgSettlement:\s*.*?(?=\s*case MsgCoopLife:)').Value
if ($gateway -notmatch 'data\.Length == SettlementHeaderSize \+ 4 \* SettlementRecordSize' -or
    $gateway -notmatch 'data\[SettlementProtocolOffset\] == ProtocolRevision') { throw 'Settlement shape does not consume layout constants' }
if ($sources['EtgMultiplayerTeamSettlement.cs'] -notmatch '"用时", view\.summaryDuration') { throw 'Visible duration label is not connected' }
$pieces.Add('namespace EtgMultiplayer {' + (& "$PSScriptRoot/extract_envelope_guid.ps1" $sources['EtgMultiplayerProtocol.cs']) + '}')
$protocolClass = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?ms)^    public static class WireProtocol\b.*?^    \}')
if ($protocolClass.Count -ne 1) { throw 'Protocol class extraction mismatch' }
$extracted = Join-Path $output 'SettlementDurationProductMethods.cs'
$protocol = Join-Path $output 'ReviewProtocol.cs'
$executable = Join-Path $output 'SettlementDurationTests.exe'
[IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($protocol, ('using System; using System.Text; namespace EtgMultiplayer {' + $protocolClass[0].Value + '}'), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixture = Join-Path $PSScriptRoot 'SettlementDurationTests.cs'
$compileExit = -1
$testExit = -1
$testOutput = @()
try {
    $defines = @()
    if ($hasTerminalCoordination) { $defines += '-define:TERMINAL_COORDINATION' }
    if ($hasEquipmentPages) { $defines += '-define:SETTLEMENT_EQUIPMENT_PAGES' }
    $compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 @defines "-out:$executable" $extracted $protocol $fixture $(Join-Path $PSScriptRoot 'SettlementTestDelivery.cs') 2>&1)
    $compileExit = $LASTEXITCODE
    $compilerOutput | Out-File -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Out-File -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
} finally {
    foreach ($path in @($executable, $protocol, $extracted)) {
        $resolved = [IO.Path]::GetFullPath($path)
        if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
    }
    $summary = [regex]::Match(($testOutput -join "`n"), 'SETTLEMENT_DURATION_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 440
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'EXTRACTED_PRODUCT_DURATION_FREEZE_CODEC_AND_VIEW_WITH_STUBBED_GAME_NETWORK_UI'
        native = $false
        window = 'NOT_USED'
        compileExit = $compileExit
        testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        expectedRegression = [bool]$ExpectRegression
        cleanup = 'REMOVED_TEST_EXECUTABLE_AND_EXTRACTED_SOURCES'
    } | ConvertTo-Json -Depth 5 | Out-File -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
if (-not $summary.Success) { throw 'Missing static CLR result' }
Write-Output ('SETTLEMENT_DURATION_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Settlement duration static CLR regression failed' }
