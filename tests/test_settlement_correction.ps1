param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression,
    [ValidateSet('none', 'victory-blocks-native', 'gameover-blocks-native',
        'victory-freezes-input', 'gameover-skips-input', 'gameover-resumes-input',
        'direct-victory-loses-page',
        'past-victory-skips-native-open',
        'gameover-hides-custom', 'gameover-opens-native', 'gameover-double-registers',
        'final-death-skips-handoff', 'final-victory-starts-death')]
    [string]$NegativeControl = 'none'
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
$sourceNames = @('EtgMultiplayerScoreboard.cs', 'EtgMultiplayerCombat.cs', 'EtgMultiplayerIdentity.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerTeamSettlement.cs',
    'EtgMultiplayerLifecycle.cs', 'EtgMultiplayerProjectileWire.cs')
$hasTerminalCoordination = Test-Path -LiteralPath (Join-Path $project 'src/EtgMultiplayerTerminalCoordination.cs')
if ($BaselineRevision) {
    & git -C $project cat-file -e ($BaselineRevision + ':src/EtgMultiplayerTerminalCoordination.cs') 2>$null
    $hasTerminalCoordination = $LASTEXITCODE -eq 0
}
if ($hasTerminalCoordination) { $sourceNames += 'EtgMultiplayerTerminalCoordination.cs' }
foreach ($file in $sourceNames) {
    $sources[$file] = if ($BaselineRevision) {
        $text = & git -C $project show ($BaselineRevision + ':src/' + $file)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
        $text -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $project ('src\' + $file))) }
}
$score = $sources['EtgMultiplayerScoreboard.cs']
$originalScore = $score
$combat = $sources['EtgMultiplayerCombat.cs']
$lifecycle = $sources['EtgMultiplayerLifecycle.cs']
$originalLifecycle = $lifecycle
if ($NegativeControl -eq 'victory-blocks-native') {
    $lifecycle = $lifecycle.Replace("            plugin.RequestVictorySettlement(nativeVictoryPage: true);`n            return true;",
        "            plugin.RequestVictorySettlement(nativeVictoryPage: true);`n            return false;")
}
elseif ($NegativeControl -eq 'gameover-blocks-native') {
    $needle = "            if (gm != null && gm.PrimaryPlayer != null && gm.PrimaryPlayer.healthHaver.IsDead)"
    if (-not $lifecycle.Contains($needle)) { throw 'gameover block mutation target missing' }
    $lifecycle = $lifecycle.Replace($needle,
        "            return true;`n" + $needle)
}
elseif ($NegativeControl -eq 'victory-freezes-input') {
    $lifecycle = $lifecycle.Replace("                if (customPage)`n                {",
        "                FreezeLocalRunControls();`n                if (customPage)`n                {")
}
elseif ($NegativeControl -eq 'gameover-skips-input') {
    $lifecycle = $lifecycle.Replace("                FreezeLocalRunControls();`n                gm.PauseRaw(true);",
        "                gm.PauseRaw(true);")
}
elseif ($NegativeControl -eq 'gameover-resumes-input') {
    $lifecycle = $lifecycle.Replace("            if (plugin.gameOverRequested) return false;", "")
}
elseif ($NegativeControl -eq 'direct-victory-loses-page') {
    $lifecycle = $lifecycle.Replace("            bool customPage = reason == 3 || !nativeVictoryPage;",
        "            bool customPage = reason == 3;")
}
elseif ($NegativeControl -eq 'past-victory-skips-native-open') {
    $lifecycle = $lifecycle.Replace("                AmmonomiconController controller = AmmonomiconController.ForceInstance;`n                if (controller != null) controller.OpenAmmonomicon(true, true);",
        "                AmmonomiconController controller = AmmonomiconController.ForceInstance;")
}
elseif ($NegativeControl -eq 'gameover-hides-custom') {
    $lifecycle = $lifecycle.Replace("            nativeDeathPageOwnsSettlement = false;", "            nativeDeathPageOwnsSettlement = true;")
}
elseif ($NegativeControl -eq 'gameover-opens-native') {
    $lifecycle = $lifecycle.Replace("            if (plugin.gameOverRequested) return false;", "            if (plugin.gameOverRequested) return true;")
    $lifecycle = $lifecycle.Replace("                gm.PauseRaw(true);`n                UnityEngine.Object.DontDestroyOnLoad(gm.gameObject);",
        "                gm.DoGameOver();")
}
elseif ($NegativeControl -eq 'gameover-double-registers') {
    $lifecycle = $lifecycle.Replace("            if (gameOverRequested) return;", "")
}
elseif ($NegativeControl -eq 'final-death-skips-handoff') {
    $score = $score.Replace('            if (settlementReason == 1) RequestCoopGameOver();',
        '            if (settlementReason == 1) { }')
}
elseif ($NegativeControl -eq 'final-victory-starts-death') {
    $score = $score.Replace('            if (settlementReason == 1) RequestCoopGameOver();',
        '            if (settlementReason == 1 || settlementReason == 2) RequestCoopGameOver();')
}
if ($NegativeControl -ne 'none') {
    if ($lifecycle -eq $originalLifecycle -and $score -eq $originalScore) {
        throw "Negative control target missing: $NegativeControl"
    }
    $sources['EtgMultiplayerLifecycle.cs'] = $lifecycle
    $sources['EtgMultiplayerScoreboard.cs'] = $score
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using System.Text; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$methodGroups = @{
    'EtgMultiplayerScoreboard.cs' = @('FreezeSettlement', 'BuildSettlementPacket', 'SettlementChecksum',
        'HandleSettlement', 'SendSettlementAck', 'HandleSettlementAck', 'MaybePublishSettlementCorrection',
        'RepublishSettlement', 'TickSettlement', 'SettlementIntegrityNow', 'SettlementPendingBacklog',
        'SettlementIntegrityText', 'SettlementSlotMaskText', 'SettlementViewInputs', 'SettlementNamesVersion',
        'SettlementWidthBucket', 'SettlementEnsureView', 'SettlementShortName', 'SettlementParticipationText',
        'SettlementBuildView', 'BuildRoomView', 'TryRemoteRoomLedger', 'RebuildRemoteRoomLedger',
        'CountBossRooms', 'RunDurationSeconds', 'SettlementNumber', 'BeginSettlement',
        'FinalReportsReady', 'HandleFinalStatsReady')
    'EtgMultiplayerLifecycle.cs' = @('CoopVictoryPagePrefix', 'CoopGameOverPrefix',
        'RequestVictorySettlement', 'OpenClientPastVictoryPage', 'HandleCoopLife', 'LifeIsDown', 'TickTeamWipeRelease')
    'EtgMultiplayerCombat.cs' = @('FreezeRoomLedger', 'WriteRunStatsRecord', 'ReadRunStatsRecord',
        'WriteRunStatsShares', 'WriteRunStatsCard', 'WriteCardText', 'ReadCardText', 'StatsShareCompare',
        'RoomShareHash', 'CloneRunStats', 'IsFinite')
    'EtgMultiplayerIdentity.cs' = @('ReadParticipantId')
    'EtgMultiplayerMod.cs' = @('BuildPacket', 'WritePacketHeader')
}
$hasEquipmentPages = $score.Contains('SendSettlementWithEquipment(BroadcastRunPacket)')
if ($hasEquipmentPages) { $methodGroups['EtgMultiplayerScoreboard.cs'] += 'ApplyCardItemsText' }
if ($hasTerminalCoordination) { $methodGroups['EtgMultiplayerScoreboard.cs'] += 'ApplyReceivedSettlement' }
if ($lifecycle.Contains('private void RequestCoopGameOver()')) {
    $methodGroups['EtgMultiplayerLifecycle.cs'] += 'RequestCoopGameOver'
} else {
    $methodGroups['EtgMultiplayerLifecycle.cs'] += @('RequestNativeGameOver', 'OpenRegisteredNativeGameOver', 'StartNativeGameOverSettlement')
    $pieces.Add('private void RequestCoopGameOver() { RequestNativeGameOver(GameManager.Instance.PrimaryPlayer); }')
}
foreach ($file in $methodGroups.Keys) {
    foreach ($name in $methodGroups[$file]) {
        $matches = [regex]::Matches($sources[$file], '(?ms)^        (?:private|public|internal|protected)(?: static)? [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $file $name" }
        $pieces.Add($matches[0].Value)
    }
}
foreach ($match in [regex]::Matches($combat, '(?ms)^        (?:private|public) const [^\r\n]*\b(?:Stats\w+|MsgRunStats) = [^;]+;')) {
    $pieces.Add($match.Value)
}
foreach ($match in [regex]::Matches($score, '(?ms)^        private const [^\r\n]*\b(?:Settlement\w+|MsgSettlement\w*|MsgFinalStatsReady) = [^;]+;')) {
    $pieces.Add($match.Value)
}
foreach ($match in [regex]::Matches($score, '(?m)^        private (?:long settlementBossesKilled|float settlementDurationSeconds = -1f);')) {
    $pieces.Add($match.Value)
}
foreach ($match in [regex]::Matches($sources['EtgMultiplayerLifecycle.cs'], '(?m)^        private const (?:byte Life\w+|int CoopLifeRecordSize|float RescueDuration|float WipeHoldSeconds|string CoopResultsInput) = [^;]+;')) {
    $pieces.Add($match.Value)
}
$packetSize = [regex]::Matches($sources['EtgMultiplayerMod.cs'], '(?m)^        private const int PacketSize = [^;]+;')
if ($packetSize.Count -ne 1) { throw 'Packet size extraction mismatch' }
$pieces.Add($packetSize[0].Value)
foreach ($entry in @(
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewModel'),
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewRow'),
    @('EtgMultiplayerScoreboard.cs', 'SettlementViewRoom'),
    @('EtgMultiplayerCombat.cs', 'PlayerRunStats'),
    @('EtgMultiplayerCombat.cs', 'RoomLedgerEntry'),
    @('EtgMultiplayerCombat.cs', 'RoomLedgerShare'),
    @('EtgMultiplayerLifecycle.cs', 'CoopLife')
)) {
    $matches = [regex]::Matches($sources[$entry[0]], '(?ms)^        private sealed class ' + $entry[1] + '\b.*?^        \}')
    if ($matches.Count -ne 1) { throw "Class extraction mismatch: $($entry[1])" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('} }')
if ($hasEquipmentPages) { $pieces.AddRange([string[]](& "$PSScriptRoot/settlement_test_equipment_sources.ps1" $project $BaselineRevision)) }
if ($hasTerminalCoordination) { $pieces.Add($sources['EtgMultiplayerTerminalCoordination.cs']) }
$pieces.Add('namespace EtgMultiplayer {' + (& "$PSScriptRoot/extract_envelope_guid.ps1" $sources['EtgMultiplayerProtocol.cs']) + '}')
$protocolClass = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?ms)^    public static class WireProtocol\b.*?^    \}')
if ($protocolClass.Count -ne 1) { throw 'Protocol class extraction mismatch' }
$extracted = Join-Path $output 'SettlementCorrectionProductMethods.cs'
$protocol = Join-Path $output 'ReviewProtocol.cs'
$executable = Join-Path $output 'SettlementCorrectionTests.exe'
[IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($protocol, ('using System; using System.Text; namespace EtgMultiplayer {' +
    $protocolClass[0].Value + '}'), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixture = Join-Path $PSScriptRoot 'SettlementCorrectionTests.cs'
$compileExit = -1
$testExit = -1
$testOutput = @()
try {
    $defines = @()
    if ($hasEquipmentPages) { $defines += '-define:SETTLEMENT_EQUIPMENT_PAGES' }
    if ($hasTerminalCoordination) { $defines += '-define:TERMINAL_COORDINATION' }
    $wire = Join-Path $output 'ProjectileWire.cs'
    [IO.File]::WriteAllText($wire, $sources['EtgMultiplayerProjectileWire.cs'])
    $compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 @defines "-out:$executable" $extracted $protocol $fixture (Join-Path $PSScriptRoot 'SettlementTestDelivery.cs') $wire 2>&1)
    $compileExit = $LASTEXITCODE
    $compilerOutput | Out-File -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Out-File -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
} finally {
    foreach ($path in @($executable, $protocol, $extracted, $wire)) {
        $resolved = [IO.Path]::GetFullPath($path)
        if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
    }
    $summary = [regex]::Match(($testOutput -join "`n"), 'SETTLEMENT_CORRECTION_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issues = @(438, 1006, 1341)
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'EXTRACTED_PRODUCT_ENTRY_BEGIN_DEADLINE_READY_CORRECTION_CODEC_ACK_AND_VIEW_WITH_STUBBED_GAME_NETWORK_UI'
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
Write-Output ('SETTLEMENT_CORRECTION_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Settlement correction static CLR regression failed' }
