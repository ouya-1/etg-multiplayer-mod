$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\beholster-children-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$sourcePath = Join-Path $project 'src\EtgMultiplayerBeholsterChildren.cs'
$text = [IO.File]::ReadAllText($sourcePath)
$gate = [regex]::Matches($text, '(?ms)^        private static bool IsBeholsterChildActor\(AIActor actor\).*?^        \}')
$path = [regex]::Matches($text, '(?ms)^        private static string BeholsterChildPath\(int kind, int index\).*?^        \}')
if ($gate.Count -ne 1 -or $path.Count -ne 1) { throw 'Beholster method extraction mismatch' }
$code = 'public partial class EtgMultiplayerPlugin {' + $gate[0].Value + $path[0].Value + '}'
$extracted = Join-Path $run 'BeholsterChildrenExtracted.cs'
[IO.File]::WriteAllText($extracted, $code)
$fixture = Join-Path $PSScriptRoot 'BeholsterChildrenPathTests.cs'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'BeholsterChildrenPathTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw 'Beholster children test compilation failed' }
$output = & $exe 2>&1 | Out-String
[IO.File]::WriteAllText((Join-Path $run 'result.log'), $output)
if ($LASTEXITCODE -ne 0 -or -not $output.Contains('BEHOLSTER_CHILDREN PATH PASS')) { throw 'Beholster children path test failed' }
Write-Output $output.Trim()

$required = @(
    'RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)',
    'BEHOLSTER-CHILDREN installed=0',
    'UnpatchSelf()',
    '4b992de5b4274168a8878ef9bf7ea36b',
    'valid = false',
    'beholsterChildSets',
    'beholsterClientGuns',
    'installed=1'
)
foreach ($needle in $required) {
    if (-not $text.Contains($needle)) { throw "Missing contract marker: $needle" }
}
foreach ($hook in @('HasMirroredBossChildren','BossChildSources','BossChildSourcePath','GetBossChildren','DropBossChildren','ClearBossChildren')) {
    if (-not $text.Contains($hook)) { throw "Missing hook target: $hook" }
}
$patchCount = ([regex]::Matches($text, '\.Patch\(')).Count
if ($patchCount -lt 6) { throw "Expected at least six Harmony patches, got $patchCount" }
$prefixCount = ([regex]::Matches($text, 'ref (bool|List<tk2dBaseSprite>|string|BossChildren) __result')).Count
if ($prefixCount -lt 4) { throw "Expected four __result prefixes, got $prefixCount" }
if ($text -match 'static EtgMultiplayerPlugin\s*\(') { throw 'static constructor is forbidden by the self-install rule' }

$sharedPath = Join-Path $project 'src\EtgMultiplayerBossChildren.cs'
$shared = [IO.File]::ReadAllText($sharedPath)
# The dedicated hooks own enumeration, map keys and lifetime; the shared renderer also
# handles Beholster presentation (e.g. #318). Check the hooked methods, not the entire file.
foreach ($hook in @('HasMirroredBossChildren','BossChildSources','BossChildSourcePath','GetBossChildren','DropBossChildren','ClearBossChildren')) {
    $method = [regex]::Matches($shared, '(?ms)^        private [^\r\n]+\b' + $hook + '\([^)]*\)\s*\{.*?^        \}')
    if ($method.Count -ne 1 -or $method[0].Value -match 'Beholster|4b992de5') {
        throw "Beholster map/lifetime must be supplied by the dedicated hook: $hook"
    }
}
# Native82f showed that a compiled source file is not an installed feature: the standalone
# Unity bootstrap never logged and no 0xAD Beholster map was built. The real Awake lifecycle
# must explicitly invoke the idempotent installer; this wiring check cannot be replaced by a
# source-only path unit test.
$mainText = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerMod.cs'))
if (-not $mainText.Contains('Instance = this;') -or -not $mainText.Contains('InstallBeholsterChildHooks();')) {
    throw 'Beholster child installer is not wired into the real plugin lifecycle.'
}
Write-Output 'BEHOLSTER-CHILDREN STATIC CONTRACT PASS'


# GO-82b: observer must expose the verified lifecycle shape before any native window.
$observerPath = Join-Path $project 'tests\fixtures\boss-presentation-beholster-room\RealPlayBossPresentationBeholster.cs'
$observerText = [IO.File]::ReadAllText($observerPath)
foreach ($marker in @('BEHOLSTER-OBSERVER "', 'BeholsterRoomLog.Attach', 'BeholsterRoomLog.Phase', 'BeholsterRoomLog.Heartbeat', 'BEHOLSTER-SUMMARY', 'BeholsterRoomLog.Exit', 'windowFull=', 'exitReason=', 'observedSeconds=', '0.25f', 'try', 'finally')) {
    if (-not $observerText.Contains($marker)) { throw "Missing observer lifecycle marker: $marker" }
}
if (-not $observerText.Contains('BhObservedSeconds') -or -not $observerText.Contains('BhExitReason')) { throw 'Observer observedSeconds/exitReason fields are missing.' }
$runText = [IO.File]::ReadAllText((Join-Path $project 'tests\fixtures\boss-presentation-beholster-room\run.ps1'))
if (-not $runText.Contains('ETGM_BOSS_OBSERVATION_SECONDS')) { throw 'Fixture wrapper does not pass observationSeconds to the observer.' }
if ($runText -notmatch 'if \(\$LaunchGame -and \$null -ne \$config\.PSObject\.Properties\[''seedBaseline''\]\)') { throw 'Fixture seed baseline gate is not launch-scoped.' }
if (-not $runText.Contains('INVALID(fixture:seed-baseline-diverged)')) { throw 'Fixture seed baseline gate does not throw the divergence token.' }
if (-not $runText.Contains("`$receipts.A.roomEntry.room.seedBaseline")) { throw 'Wrapper receipt does not read the shared seedBaseline field.' }
if (-not $runText.Contains('saveIsolation =')) { throw 'Wrapper receipt does not print saveIsolation.' }
if (-not $runText.Contains('pinUsed =')) { throw 'Wrapper receipt does not print pinUsed.' }
if (-not $runText.Contains('baselineOk') -or -not $runText.Contains("`$entry.room.seedBaseline -eq 'matches'")) { throw 'Wrapper does not bind seed baseline to the declared nonzero seed.' }
if (-not $runText.Contains('$entry.room.bossGuidSeen') -or -not $runText.Contains('$entry.room.bossPlacedCount')) { throw 'Wrapper transport gate does not require bossGuidSeen/bossPlacedCount.' }
if (-not $runText.Contains('$entry.room.bossGuid -ne $config.bossGuid')) { throw 'Wrapper transport gate does not require bossGuid identity.' }
if (-not ([IO.File]::ReadAllText((Join-Path $project 'tests\RealPlayBossPresentationFixture.cs')).Contains('INVALID(fixture:boss-guid-mismatch)'))) { throw 'Shared fixture lacks boss-guid-mismatch negative control.' }
$fixtureConfig = Get-Content -LiteralPath (Join-Path $project 'tests\fixtures\boss-presentation-beholster-room\fixture.json') -Raw | ConvertFrom-Json
if ([int]$fixtureConfig.seed -ne 0 -or [string]$fixtureConfig.saveMode -ne 'fresh' -or $fixtureConfig.pinBossRoom -ne $true) { throw 'Beholster fixture must use guid-pinned seed=0/fresh after the measured seed drift.' }
if ([string]$fixtureConfig.expectedRoom.namePattern -ne 'BeholsterRoom' -or @($fixtureConfig.expectedRoom.allowed).Count -ne 1 -or [string]$fixtureConfig.expectedRoom.allowed[0] -ne 'BeholsterRoom01') { throw 'Beholster expectedRoom pattern/admitted native room drifted.' }
if ([string]$fixtureConfig.expectedBossGuidSeen -ne '4b992de5b4274168a8878ef9bf7ea36b' -or [int]$fixtureConfig.expectedBossPlacedCount -ne 1) { throw 'Beholster boss identity criteria drifted.' }
if ($observerText -notmatch 'expectedRoom = "BeholsterRoom"') { throw 'Observer registration does not use the BeholsterRoom prefix.' }
if (-not $observerText.Contains('ETGM_BOSS_OBSERVATION_SECONDS')) { throw 'Observer does not read the fixture observationSeconds env.' }
# Shared fixture identity keeps the fixture's numeric observationSeconds; the driver's actual
# WindowFull budget still comes from BeholsterObservationBudgetSeconds()/env and must not be a literal.
if ($observerText -notmatch 'private static float BeholsterObservationBudgetSeconds\(') { throw 'Observer lacks the fixture-budget accessor.' }
if ($observerText -match 'WindowFull\([^)]*120') { throw 'WindowFull hard-codes 120 instead of fixture budget.' }
# The canonical observation is nested in roomEntry, not at the receipt root. Missing
# fields and unobserved placeholders must not turn a run into presentation acceptance.
$presentationMatch = [regex]::Match($runText, '(?s)\$presentation = \$transport -and @\(\$receipts\.Values.*?\)\.Count -eq 2')
if (-not $presentationMatch.Success) { throw 'Beholster presentation gate extraction mismatch.' }
$gateFunction = 'function Test-BeholsterPresentationGate([object]$receipt, [bool]$transport) {' +
    '$receipts = [ordered]@{ A = $receipt; B = $receipt }; ' + $presentationMatch.Value + '; $presentation }'
. ([scriptblock]::Create($gateFunction))
$positive = [pscustomobject]@{ roomEntry = [pscustomobject]@{ observation = [pscustomobject]@{
    N1 = 'observed'; N2 = 'observed'; N3 = 'observed'; N4 = 'observed'; N5 = 'observed' } } }
if (-not (Test-BeholsterPresentationGate $positive $true)) { throw 'Nested observed readings were rejected.' }
if (Test-BeholsterPresentationGate $positive $false) { throw 'Presentation bypassed the transport gate.' }
$rootOnly = [pscustomobject]@{ roomEntry = [pscustomobject]@{}; observation = $positive.roomEntry.observation }
if (Test-BeholsterPresentationGate $rootOnly $true) { throw 'Root observation incorrectly accepted.' }
foreach ($field in @('N1','N2','N3','N4','N5')) {
    $missing = [pscustomobject]@{ roomEntry = [pscustomobject]@{ observation = [pscustomobject]@{} } }
    if (Test-BeholsterPresentationGate $missing $true) { throw "Missing $field accepted." }
    $unobserved = $positive | ConvertTo-Json -Depth 5 | ConvertFrom-Json
    $unobserved.roomEntry.observation.$field = 'unobserved(test)'
    if (Test-BeholsterPresentationGate $unobserved $true) { throw "Unobserved $field accepted." }
}
Write-Output 'BEHOLSTER-OBSERVER LIFECYCLE STATIC PASS'
Write-Output 'BEHOLSTER-WRAPPER PRESENTATION GATE PASS (14 checks)'


# Lead 2026-10-25 hard rule: the observer must self-prove every field offline before any window.
$observerSelfCheck = Join-Path $PSScriptRoot 'test_beholster_observer_offline.ps1'
& $observerSelfCheck
if ($LASTEXITCODE -ne 0) { throw 'Beholster observer offline self-check failed.' }

@($sourcePath, $sharedPath, $fixture, $PSCommandPath, $extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output "BEHOLSTER-CHILDREN-EVIDENCE $run"
