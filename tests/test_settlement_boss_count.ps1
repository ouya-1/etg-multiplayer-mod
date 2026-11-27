param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression,
    [switch]$ViewKeyOnly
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
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse ancestor: $ancestor"
        }
    }
    $parent = [IO.Path]::GetDirectoryName($ancestor)
    if ($parent -eq $ancestor) { break }
    $ancestor = $parent
}
$null = New-Item -ItemType Directory -Path $output
$sources = @{}
foreach ($file in @('EtgMultiplayerScoreboard.cs', 'EtgMultiplayerCombat.cs', 'EtgMultiplayerIdentity.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerTeamSettlement.cs', 'EtgMultiplayerNames.cs')) {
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
        'SettlementViewInputs', 'SettlementWidthBucket', 'SettlementEnsureView', 'SettlementShortName',
        'SettlementParticipationText', 'SettlementBuildView', 'BuildRoomView', 'TryRemoteRoomLedger',
        'RebuildRemoteRoomLedger', 'CountBossRooms', 'RunDurationSeconds', 'SettlementNumber')
    'EtgMultiplayerCombat.cs' = @('FreezeRoomLedger', 'WriteRunStatsRecord', 'ReadRunStatsRecord',
        'WriteRunStatsShares', 'WriteRunStatsCard', 'WriteCardText', 'ReadCardText', 'StatsShareCompare',
        'RoomShareHash', 'RoomShareFor', 'CloneRunStats', 'IsFinite')
    'EtgMultiplayerIdentity.cs' = @('ReadParticipantId')
    'EtgMultiplayerNames.cs' = @('DisplayName')
}
$nameLabels = [regex]::Match($sources['EtgMultiplayerNames.cs'], '(?ms)^        private static readonly string\[\] slotLabels\s*=.*?;')
if ($nameLabels.Success) { $pieces.Add($nameLabels.Value) }
$hasEquipmentPages = $score.Contains('SendSettlementWithEquipment(BroadcastRunPacket)')
if ($hasEquipmentPages) { $methodGroups['EtgMultiplayerScoreboard.cs'] += 'ApplyCardItemsText' }
foreach ($name in @('RecordLocalSettlementDeath', 'ApplyReceivedSettlement')) {
    if ($score.Contains("private void $name()")) { $methodGroups['EtgMultiplayerScoreboard.cs'] += $name }
}
foreach ($file in $methodGroups.Keys) {
    foreach ($name in $methodGroups[$file]) {
        $matches = [regex]::Matches($sources[$file], '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $file $name" }
        $pieces.Add($matches[0].Value)
    }
}
foreach ($match in [regex]::Matches($combat, '(?ms)^        (?:private|public) const [^\r\n]*\b(?:Stats\w+|MsgRunStats|SettlementPacketFits) = [^;]+;')) {
    $pieces.Add($match.Value)
}
foreach ($match in [regex]::Matches($score, '(?ms)^        private const [^\r\n]*\bSettlement\w+ = [^;]+;')) {
    $pieces.Add($match.Value)
}
foreach ($match in [regex]::Matches($score, '(?m)^        private (?:bool settlementDeathRecorded|long settlementBossesKilled|float settlementDurationSeconds = -1f|Vector2 settlementScroll);')) {
    $pieces.Add($match.Value)
}
foreach ($entry in @(
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewModel'),
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewRow'),
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewRoom'),
    @('EtgMultiplayerCombat.cs', 'PlayerRunStats'),
    @('EtgMultiplayerCombat.cs', 'RoomLedgerEntry'),
    @('EtgMultiplayerCombat.cs', 'RoomLedgerShare')
)) {
    $matches = [regex]::Matches($sources[$entry[0]], '(?ms)^        private sealed class ' + $entry[1] + '\b.*?^        \}')
    if ($matches.Count -ne 1) { throw "Class extraction mismatch: $($entry[1])" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('} }')
$pieces.AddRange([string[]](& "$PSScriptRoot/settlement_test_view_sources.ps1" $project $BaselineRevision $score $hasEquipmentPages))
$gateway = [regex]::Match($sources['EtgMultiplayerMod.cs'], '(?ms)case MsgSettlement:\s*.*?(?=\s*case MsgCoopLife:)').Value
if ($gateway -notmatch 'data\.Length == SettlementHeaderSize \+ 4 \* SettlementRecordSize' -or
    $gateway -notmatch 'data\[SettlementProtocolOffset\] == ProtocolRevision') {
    throw 'Current settlement shape gate does not consume the layout constants'
}
if ($sources['EtgMultiplayerTeamSettlement.cs'] -notmatch '"击败首领", view\.summaryBosses') {
    throw 'Summary consumer is not connected to visible team settlement label'
}
$extracted = Join-Path $output 'SettlementBossProductMethods.cs'
$protocol = Join-Path $output 'ReviewProtocol.cs'
$executable = Join-Path $output 'SettlementBossCountTests.exe'
$pieces.Add('namespace EtgMultiplayer {' + (& "$PSScriptRoot/extract_envelope_guid.ps1" $sources['EtgMultiplayerProtocol.cs']) + '}')
[IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
$protocolClass = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?ms)^    public static class WireProtocol\b.*?^    \}')
if ($protocolClass.Count -ne 1) { throw 'Protocol class extraction mismatch' }
[IO.File]::WriteAllText($protocol, ('using System; using System.Text; namespace EtgMultiplayer {' +
    $protocolClass[0].Value + '}'), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixture = Join-Path $PSScriptRoot 'SettlementBossCountTests.cs'
$defines = @()
if ($hasEquipmentPages) { $defines += '-define:SETTLEMENT_EQUIPMENT_PAGES' }
if ($BaselineRevision -and $score.Contains('private string SettlementNamesVersion()')) { $defines += '-define:LEGACY_VIEW_KEY_CONTROL' }
if ($nameLabels.Success) { $defines += '-define:CACHED_SLOT_LABELS' }
$keySuite = @()
if ($ViewKeyOnly) { $keySuite = @('-main:EtgMultiplayer.SettlementViewKeyTests', (Join-Path $PSScriptRoot 'SettlementViewKeyTests.cs')) }
$compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 @defines "-out:$executable" $extracted $protocol $fixture $(Join-Path $PSScriptRoot 'SettlementTestDelivery.cs') @keySuite 2>&1)
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $output 'compile.log'), ($compilerOutput -join "`n"), [Text.UTF8Encoding]::new($false))
if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
$testOutput = @(& $executable 2>&1)
$testExit = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $output 'test.log'), ($testOutput -join "`n"), [Text.UTF8Encoding]::new($false))
$testOutput | Write-Output
$suiteName = if ($ViewKeyOnly) { 'SETTLEMENT_VIEW_KEY' } else { 'SETTLEMENT_BOSSES' }
$summary = [regex]::Match(($testOutput -join "`n"), ($suiteName + '_STATIC_CLR checks=(\d+) failures=(\d+) native=false'))
if (-not $summary.Success) { throw 'Missing static CLR result' }
$result = [ordered]@{
    issue = $(if ($ViewKeyOnly) { 1903 } else { 436 })
    sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
    sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
    scope = $(if ($ViewKeyOnly) { 'PRODUCT_ENSURE_BUILD_DISPLAY_NAME_AND_STABLE_THREAD_ALLOCATION_WITH_STUBBED_GAME_UI' }
        else { 'EXTRACTED_PRODUCT_FREEZE_CODEC_AND_VIEW_WITH_STUBBED_GAME_NETWORK_UI_BOUNDARIES' })
    native = $false
    window = 'NOT_USED'
    compileExit = $compileExit
    testExit = $testExit
    checks = [int]$summary.Groups[1].Value
    failures = [int]$summary.Groups[2].Value
    failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
    expectedRegression = [bool]$ExpectRegression
    knownLimit = @($testOutput | Where-Object { $_ -like 'KNOWN_LIMIT *' })
    staticConnections = @('existing shape gate consumes layout constants', 'visible summary label consumes view')
    cleanup = 'PENDING'
}
foreach ($path in @($executable, $protocol, $extracted)) {
    $resolved = [IO.Path]::GetFullPath($path)
    if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
    Remove-Item -LiteralPath $resolved -Force
}
$result.cleanup = 'REMOVED_TEST_EXECUTABLE_AND_EXTRACTED_SOURCES'
$result | ConvertTo-Json -Depth 5 | Out-File -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
Write-Output ($suiteName + '_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or $result.failures -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or $result.failures -ne 0) { throw 'Settlement boss count static CLR regression failed' }
