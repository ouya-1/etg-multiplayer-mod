param(
    [string]$OutputDirectory = (Join-Path $env:TEMP ('past-scene-outcome-' + [guid]::NewGuid().ToString('N'))),
    [string]$SourceDirectory = (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'),
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression,
    [ValidateSet('none', 'warp-loading-reset', 'settled-world-controls', 'view-timeout')][string]$NegativeControl = 'none'
)
function Resolve-EtgmSrc([string]$root, [string]$fileName, [switch]$Optional) {
    $dir = $root
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($Optional -and !$files.Count) { return }
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}
function Resolve-EtgmRevisionPath([string]$repo, [string]$rev, [string]$fileName, [switch]$Optional) {
    $files = @(& git -C $repo ls-tree -r --name-only --end-of-options $rev -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $fileName })
    if ($LASTEXITCODE -ne 0) { throw "Cannot list revision: $rev" }
    if ($Optional -and !$files.Count) { return }
    if ($files.Count -ne 1) { throw "Expected one $fileName at $rev, found $($files.Count)" }
    return $files[0]
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$sourceProject = Split-Path -Parent $source
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse path: $ancestor" }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$null = New-Item -ItemType Directory -Path $output
$generated = [Collections.Generic.List[string]]::new()
$compileExit = -1
$testExit = -1
$testOutput = @()
$hasPastEndingStartDeadline = $false
$sourceIsSnapshot = [bool](& git -C $sourceProject rev-parse --show-prefix)
try {
    $sources = @{}
    $sourceNames = @('EtgMultiplayerPastScene.cs', 'EtgMultiplayerLifecycle.cs', 'EtgMultiplayerPastSceneWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')
    if ($BaselineRevision) {
        $hasTerminalCoordination = [bool](Resolve-EtgmRevisionPath $sourceProject $BaselineRevision 'EtgMultiplayerTerminalCoordination.cs' -Optional)
    } else {
        $hasTerminalCoordination = [bool](Resolve-EtgmSrc $source 'EtgMultiplayerTerminalCoordination.cs' -Optional)
    }
    if ($hasTerminalCoordination) { $sourceNames += 'EtgMultiplayerTerminalCoordination.cs' }
    foreach ($name in $sourceNames) {
        $sources[$name] = if ($BaselineRevision) {
            $baselinePath = Resolve-EtgmRevisionPath $sourceProject $BaselineRevision $name
            $text = & git -C $sourceProject show ($BaselineRevision + ':' + $baselinePath)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $name" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Resolve-EtgmSrc $source $name)) }
    }
    if ($NegativeControl -eq 'warp-loading-reset') {
        $needle = 'finally { pastSceneApplyingControl = previousControl; }'
        if ($sources['EtgMultiplayerPastScene.cs'].Contains($needle)) {
            $sources['EtgMultiplayerPastScene.cs'] = $sources['EtgMultiplayerPastScene.cs'].Replace($needle, 'finally { }')
        } else {
            $needle = "pastSceneApplyingControl = false;`n                    return;`n                }"
            if ([regex]::Matches($sources['EtgMultiplayerPastScene.cs'], [regex]::Escape($needle)).Count -ne 1) {
                throw 'Warp loading reset mutation target missing'
            }
            $sources['EtgMultiplayerPastScene.cs'] = $sources['EtgMultiplayerPastScene.cs'].Replace($needle,
                "return;`n                    return;`n                }")
        }
    }
    if ($NegativeControl -eq 'settled-world-controls') {
        $needle = 'if ((settlementPending || settlementFinalized) && frame.Kind != PastSceneWire.Outcome) return;'
        if ([regex]::Matches($sources['EtgMultiplayerPastScene.cs'], [regex]::Escape($needle)).Count -ne 1) {
            throw 'Settled control mutation target missing'
        }
        $sources['EtgMultiplayerPastScene.cs'] = $sources['EtgMultiplayerPastScene.cs'].Replace($needle, ';')
    }
    if ($NegativeControl -eq 'view-timeout') {
        $needle = 'Time.unscaledTime - pastSceneLastViewAt > 5f'
        if ([regex]::Matches($sources['EtgMultiplayerPastScene.cs'], [regex]::Escape($needle)).Count -ne 1) { throw 'View timeout mutation target missing' }
        $sources['EtgMultiplayerPastScene.cs'] = $sources['EtgMultiplayerPastScene.cs'].Replace($needle, 'false')
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { partial void OnClientSequentialPastTransitionFrame(PastSceneWire.Frame frame); partial void OnClientSeqPastOverlayFilter(byte kind, ushort pktFloor, ref bool block);')
    $victoryEntry = if ($hasTerminalCoordination) { @('CoopVictoryPagePrefix', 'EtgMultiplayerLifecycle.cs') } else { @('PastSceneOutcomePrefix', 'EtgMultiplayerPastScene.cs') }
    $entries = @($victoryEntry, @('ApplyPastSceneFrame', 'EtgMultiplayerPastScene.cs'),
            @('OpenClientPastVictoryPage', 'EtgMultiplayerLifecycle.cs'), @('HandlePastScene', 'EtgMultiplayerPastScene.cs'))
    $pastSource = $sources['EtgMultiplayerPastScene.cs']
    if ($pastSource.Contains('private void ApplyPastSceneControl(')) { $entries += ,@('ApplyPastSceneControl', 'EtgMultiplayerPastScene.cs') }
    if ($pastSource.Contains('private static FieldInfo PastSceneField(')) { $entries += ,@('PastSceneField', 'EtgMultiplayerPastScene.cs') }
    foreach ($entry in $entries) {
        $name = $entry[0]
        $matches = [regex]::Matches($sources[$entry[1]], '(?ms)^        (?:public|private) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Expected one method: $name" }
        $pieces.Add($matches[0].Value.Replace('PastSceneOutcomePrefix', 'CoopVictoryPagePrefix'))
    }
    foreach ($field in 'pastSceneLastViewAt','PastSceneFields','EmptyPastComponents','pastSceneClientFogAt','pastSceneCachedFog','pastSceneDiscoverStage') {
        $pieces.Add([regex]::Match($pastSource,"(?m)^        private [^;\r\n]+\b$field\b[^;]*;").Value)
    }
    if ($pastSource.Contains('private float pastSceneLastViewAt;')) {
        $tick = [regex]::Match($pastSource, '(?ms)^        private void TickPastScene\(\)\s*\{(.*?)^            if \(IsClient && pastSceneArk').Groups[1].Value
        $reset = [regex]::Match($pastSource, '(?m)^            pastSceneViewFrame = null; pastSceneLastViewAt = 0f;').Value
        $release = 'pastScenePlayer.ClearInputOverride(PastSceneInput);'
        if (!$tick -or !$reset -or !$pastSource.Contains($release)) { throw 'Missing view lifetime or cleanup anchors' }
        $pieces.Add('private void TickPastSceneViewLifetime() {' + $tick + '}')
        $pieces.Add('private void ClearPastSceneViewForFixture() { if (pastScenePlayer != null) ' + $release + $reset + '}')
    }
    $usesCoordinator = $hasTerminalCoordination -and $sources['EtgMultiplayerTerminalCoordination.cs'].Contains('class TerminalVictoryCoordinator')
    if ($usesCoordinator) {
        $restart = if ($BaselineRevision) {
            $relative = Resolve-EtgmRevisionPath $sourceProject $BaselineRevision 'EtgMultiplayerResultRestart.cs'
            $content = & git -C $sourceProject show ($BaselineRevision + ':' + $relative)
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read terminal coordination host' }
            $content -join "`n"
        } else { [IO.File]::ReadAllText((Resolve-EtgmSrc $source 'EtgMultiplayerResultRestart.cs')) }
        . (Join-Path $PSScriptRoot '../World/test_v8_c1_environment_attribution.ps1')
        $hostMembers = Get-C1Members $restart @('terminalReplaySettlement','clientEndingReplayAborted','clientVictoryPageOpening',
            'TerminalVictoryRequested','HasTerminalEndingReplay','ClientEndingReplayRequired','ClientEndingReplayReady',
            'PublishHostVictoryOutcome','PublishTerminalVictoryFrame','ReceiveHostVictoryOutcome','TryCompleteClientVictory',
            'TickTerminalCoordination','ClearTimedOutTerminalReplay','TryOpenTerminalVictoryPage','ReleaseSettledEndingReplays',
            'ApplyPendingTerminalSettlement')
        $pieces.Add($hostMembers -join "`n")
    }
    $pieces.Add('} }')
    if ($hasTerminalCoordination) { $pieces.Add($sources['EtgMultiplayerTerminalCoordination.cs']) }
    $methods = Join-Path $output 'PastSceneOutcomeProduct.cs'
    [IO.File]::WriteAllText($methods, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    $generated.Add($methods)
    foreach ($name in @('EtgMultiplayerPastSceneWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
        $path = Join-Path $output $name
        [IO.File]::WriteAllText($path, $sources[$name], [Text.UTF8Encoding]::new($false))
        $generated.Add($path)
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $output 'PastSceneOutcomeTests.exe'
    $defines = @()
    if ($hasTerminalCoordination) { $defines += '-define:TERMINAL_COORDINATION' }
    if ($usesCoordinator) { $defines += '-define:VICTORY_COORDINATOR' }
    $hasPastEndingStartDeadline = $hasTerminalCoordination -and $sources['EtgMultiplayerTerminalCoordination.cs'].Contains('private float clientEndingStartDeadline;')
    if ($hasPastEndingStartDeadline) { $defines += '-define:PAST_ENDING_START_DEADLINE' }
    if ($sources['EtgMultiplayerPastSceneWire.cs'].Contains('enum ViewFlags')) { $defines += '-define:PAST_SCENE_VIEW_FLAGS' }
    if ($pastSource.Contains('private void ApplyPastSceneControl(')) { $defines += '-define:PAST_SCENE_SCOPED_CONTROL' }
    $compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$executable" @defines @generated (Join-Path $PSScriptRoot 'PastSceneOutcomeTests.cs') 2>&1)
    $compileExit = $LASTEXITCODE
    $generated.Add($executable)
    Set-Content -LiteralPath (Join-Path $output 'compile.log') -Value ($compile -join [Environment]::NewLine) -Encoding utf8
    if ($compileExit -ne 0) { $compile | Write-Output; throw 'Compilation failed' }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
} finally {
    foreach ($path in $generated) {
        if (-not [IO.Path]::GetFullPath($path).StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes output' }
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    $summary = [regex]::Match(($testOutput -join "`n"), 'PAST_OUTCOME checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 1011
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } elseif (!$sourceIsSnapshot) { & git -C $sourceProject rev-parse HEAD })
        sourceDirectory = $source
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } elseif ($sourceIsSnapshot) { 'SRC_SNAPSHOT' } else { 'CURRENT_WORKTREE' })
        negativeControl = $NegativeControl
        pastEndingStartDeadline = $hasPastEndingStartDeadline
        scope = 'Actual prefix, complete frame consumer, client native-page opener, terminal coordination when present, and wire codecs; camera, input, visual work, settlement request and network are stand-ins'
        native = $false; window = 'NOT_USED'; compileExit = $compileExit; testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        cleanup = 'REMOVED_EXECUTABLE_AND_GENERATED_SOURCES'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
if (-not $summary.Success) { throw 'Missing result' }
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Baseline regression not observed' }
} elseif ($NegativeControl -ne 'none') {
    if ($testExit -ne 1 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Negative control did not fail' }
    $expectedFailures = if ($NegativeControl -eq 'settled-world-controls') {
        @('FAIL settled receiver still rejects world controls finalized=False',
            'FAIL settled receiver still rejects world controls finalized=True')
    } elseif ($NegativeControl -eq 'view-timeout') {
        @('FAIL non-View traffic does not retain input after timeout')
    } else {
        if ($pastSource.Contains('private void ApplyPastSceneControl(')) {
            @('FAIL discarded Warp during loading releases the control allowance', 'FAIL exception restores prior control allowance False')
        } else {
            @('FAIL discarded Warp during loading releases the control allowance', 'FAIL discarded Warp cannot admit a later local victory')
        }
    }
    foreach ($expected in $expectedFailures) {
        if (-not (($testOutput -join "`n").Contains($expected))) { throw "Negative control missed: $expected" }
    }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Past scene outcome tests failed' }
