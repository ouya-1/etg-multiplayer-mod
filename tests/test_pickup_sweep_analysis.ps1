param([switch]$KeepFixtures)
# #239 G2 offline gate: the native-sweep judge must (a) accept a synthetic green sweep, (b) reject each
# synthetic red sweep (rejects / leftover / parity / no-direction), and (c) change its verdict when one of
# its four judge rules is mutated.  Runs without the game; every fixture is bytes on disk.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$tab = [string][char]9
$project = Split-Path -Parent $PSScriptRoot
$analyzer = Join-Path $PSScriptRoot 'analyze_pickup_sweep.ps1'
$run = Join-Path $project ('build\pickup-sweep-analysis-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$fixtures = Join-Path $run 'fixtures'
$null = New-Item -ItemType Directory -Path $fixtures
$failures = [Collections.Generic.List[string]]::new()
function Fail([string]$text) { $failures.Add($text); Write-Output ('FAIL ' + $text) }
function Pass([string]$text) { Write-Output ('PASS ' + $text) }

$sampleHead = @('phase','t','role','coinId','sharedX','sharedY','replicaX','replicaY','playerX','playerY','dRep','dShared','mover','pm','preventPickup','claimState')
$resultHead = @('role','slot','walletBefore','walletAfter','walletDelta','rejectsBefore','rejectsAfter','rejectDelta',
    'starvedBefore','starvedAfter','starvedDelta','survivors','preventResidual','claims','incomeCommitted','pieces','pieceSum')
function Write-Fixture {
    param([string]$Name, [string]$Variant = 'green')
    $dir = Join-Path $fixtures $Name
    $null = New-Item -ItemType Directory -Path (Join-Path $dir 'A'), (Join-Path $dir 'B')
    $head = $sampleHead
    $rows = [Collections.Generic.List[string]]::new()
    if ($Variant -eq 'green' -or $Variant -eq 'rejects' -or $Variant -eq 'leftover' -or $Variant -eq 'parity' -or
        $Variant -eq 'accept-lines' -or $Variant -eq 'accept-distance' -or $Variant -eq 'collector') {
        # coin 7 walks from 4.0 units to 1.2 units toward the standing client; coin 9 is already in reach.
        $rows.Add((@('window','0.00','B','7','108.0','100.0','108.0','100.0','104.0','100.0','4.00','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.25','B','7','108.0','100.0','107.3','100.0','104.0','100.0','3.30','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.50','B','7','108.0','100.0','106.6','100.0','104.0','100.0','2.60','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.75','B','7','108.0','100.0','105.9','100.0','104.0','100.0','1.90','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','1.00','B','7','108.0','100.0','105.2','100.0','104.0','100.0','1.20','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.00','B','9','103.1','100.0','103.1','100.0','104.0','100.0','0.90','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.25','B','9','103.1','100.0','103.1','100.0','104.0','100.0','0.90','0.00','1','1','0','0') -join $tab))
    } elseif ($Variant -eq 'direction') {
        # coin 7 is fine; coin 8 starts in reach but is dragged AWAY from the client (the regression the
        # native run observed: the copy follows the host's own magnet instead of the claiming player).
        $rows.Add((@('window','0.00','B','7','108.0','100.0','108.0','100.0','104.0','100.0','4.00','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.25','B','7','108.0','100.0','107.3','100.0','104.0','100.0','3.30','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.50','B','7','108.0','100.0','106.6','100.0','104.0','100.0','2.60','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.75','B','7','108.0','100.0','105.9','100.0','104.0','100.0','1.90','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','1.00','B','7','108.0','100.0','105.2','100.0','104.0','100.0','1.20','0.00','1','1','0','0') -join $tab))
        # A 75-degree drag: it does get slightly closer on the first pair (projection 0.18 of a 0.70
        # displacement), which is below the required half, and then leaves reach entirely.
        $rows.Add((@('window','0.00','B','8','103.0','100.0','105.2','100.0','104.0','100.0','1.20','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.25','B','8','103.0','100.0','105.02','100.68','104.0','100.0','1.23','0.00','1','1','0','0') -join $tab))
        $rows.Add((@('window','0.50','B','8','103.0','100.0','104.84','101.36','104.0','100.0','1.60','0.00','1','1','0','0') -join $tab))
    } elseif ($Variant -eq 'schema') {
        # Same green rows, but the required claimState column is absent: the judge must refuse the file.
        $head = @($sampleHead | Where-Object { $_ -ne 'claimState' })
        $rows.Add((@('window','0.00','B','7','108.0','100.0','108.0','100.0','104.0','100.0','4.00','0.00','1','1','0') -join $tab))
        $rows.Add((@('window','0.25','B','7','108.0','100.0','107.3','100.0','104.0','100.0','3.30','0.00','1','1','0') -join $tab))
        $rows.Add((@('window','0.50','B','7','108.0','100.0','106.6','100.0','104.0','100.0','2.60','0.00','1','1','0') -join $tab))
        $rows.Add((@('window','0.75','B','7','108.0','100.0','105.9','100.0','104.0','100.0','1.90','0.00','1','1','0') -join $tab))
        $rows.Add((@('window','1.00','B','7','108.0','100.0','105.2','100.0','104.0','100.0','1.20','0.00','1','1','0') -join $tab))
    }
    $sampleHeaderLine = $head -join $tab
    [IO.File]::WriteAllLines((Join-Path $dir 'A\pickup-sweep-samples-A.tsv'), @($sampleHeaderLine))
    [IO.File]::WriteAllLines((Join-Path $dir 'B\pickup-sweep-samples-B.tsv'), (@($sampleHeaderLine) + $rows))
    $rejects = if ($Variant -eq 'rejects') { 3 } else { 0 }
    $survivors = if ($Variant -eq 'leftover') { 2 } else { 0 }
    # A-G2 fixtures: 'accept-lines' and 'accept-distance' keep every other dimension green so only the
    # accepted-claim rule under test can flip the verdict.
    $pieces = if ($Variant -eq 'accept-lines') { 10 } elseif ($Variant -eq 'accept-distance') { 4 } else { 3 }
    # F5-3: the row carries before/after AND delta readings; A is slot 0, B (the client) is slot 1.
    foreach ($role in @('A','B')) {
        $slot = if ($role -eq 'A') { 0 } else { 1 }
        $walletDelta = 10
        $rejectDelta = $rejects
        $starvedDelta = 0
        # one row per role file: the analyzer reads Rows[0] of each role's own file
        $resultText = ($resultHead -join $tab) + [Environment]::NewLine +
            (@($role,$slot,'100','110',$walletDelta,'0',$rejects,$rejectDelta,'0','0',$starvedDelta,
                $survivors,'0','0','10',$pieces,'10') -join $tab) + [Environment]::NewLine
        [IO.File]::WriteAllText((Join-Path $dir ($role + '\alive-' + $role + '.txt')), '')
        [IO.File]::WriteAllText((Join-Path $dir ($role + '\pickup-sweep-result-' + $role + '.tsv')), $resultText)
    }
    if ($Variant -eq 'parity') {
        [IO.File]::WriteAllText((Join-Path $dir 'A\alive-A.txt'), '7')
        [IO.File]::WriteAllText((Join-Path $dir 'B\alive-B.txt'), '')
    }
    $acceptedLines = [Collections.Generic.List[string]]::new()
    $acceptedLines.Add('Coin claim accepted: coin=7 claim=1 distance=1.2 live=(105.2, 100.0) poseAge=0.05 attempts=0')
    if ($Variant -ne 'accept-lines') {
        $acceptedLines.Add('Coin claim accepted: coin=9 claim=2 distance=0.9 live=(103.1, 100.0) poseAge=0.03 attempts=0')
        $acceptedLines.Add('Coin claim accepted: coin=7 claim=3 distance=2.4 live=(106.4, 100.0) poseAge=0.04 attempts=0')
    }
    if ($Variant -eq 'accept-distance') {
        $acceptedLines.Add('Coin claim accepted: coin=7 claim=4 distance=6.2 live=(110.2, 100.0) poseAge=9.99 attempts=0')
    }
    # F5-4: income commits name the collector slot.  Every fixture except 'collector' pays the client (slot 1);
    # 'collector' pays slot 0, i.e. the host's own magnet collected the coins (the real RED shape).
    $collector = if ($Variant -eq 'collector') { 0 } else { 1 }
    $commitSeq = 1
    foreach ($amount in @(4, 3, 3)) {
        $acceptedLines.Add('Income commit ' + $commitSeq + ': +' + $amount + ' (collector=slot' + $collector + ' claim=' + (100 + $commitSeq) + ' cumulative=' + (10 * ($commitSeq - 1) + $amount) + ' origin=Kill)')
        $commitSeq++
    }
    $acceptedLines.Add('COIN-ATTRACT coin=7 slot=1 mode=redirect dRemote=1.2 poseAge=0.05 live=(105.2, 100.0)')
    [IO.File]::WriteAllText((Join-Path $dir 'A\player.log'), ($acceptedLines -join [Environment]::NewLine) + [Environment]::NewLine)
    [IO.File]::WriteAllText((Join-Path $dir 'B\player.log'), 'Loot sweep client log' + [Environment]::NewLine)
    return $dir
}
function Invoke-Judge {
    param([string]$AnalyzerPath, [string]$FixtureDir)
    $out = Join-Path $FixtureDir 'analysis.json'
    $text = & pwsh -NoProfile -File $AnalyzerPath -Run $FixtureDir -Out $out 2>&1
    $code = $LASTEXITCODE
    return [pscustomobject]@{ ExitCode = $code; Text = ($text -join [Environment]::NewLine); Json = $out }
}

$dirs = [ordered]@{}
$dirs['green'] = Write-Fixture 'green'
$dirs['red-rejects'] = Write-Fixture 'red-rejects' 'rejects'
$dirs['red-leftover'] = Write-Fixture 'red-leftover' 'leftover'
$dirs['red-parity'] = Write-Fixture 'red-parity' 'parity'
$dirs['red-direction'] = Write-Fixture 'red-direction' 'direction'
$dirs['red-schema'] = Write-Fixture 'red-schema' 'schema'
$dirs['red-accept-lines'] = Write-Fixture 'red-accept-lines' 'accept-lines'
$dirs['red-accept-distance'] = Write-Fixture 'red-accept-distance' 'accept-distance'
$dirs['red-collector'] = Write-Fixture 'red-collector' 'collector'
$expectations = [ordered]@{ 'green' = 'PASS'; 'red-rejects' = 'FAIL'; 'red-leftover' = 'FAIL'
    'red-parity' = 'FAIL'; 'red-direction' = 'FAIL'; 'red-schema' = 'FAIL'
    'red-accept-lines' = 'FAIL'; 'red-accept-distance' = 'FAIL'; 'red-collector' = 'FAIL' }
$observed = [ordered]@{}
foreach ($name in $dirs.Keys) {
    $judged = Invoke-Judge $analyzer $dirs[$name]
    $verdict = if ($judged.ExitCode -eq 0) { 'PASS' } else { 'FAIL' }
    $observed[$name] = $verdict
    if ($verdict -eq $expectations[$name]) { Pass ('judge ' + $name + ' => ' + $verdict) }
    else { Fail ('judge ' + $name + ' => ' + $verdict + ' expected ' + $expectations[$name] + ' raw=' + $judged.Text) }
}

# ---- judge mutants: each must change the verdict of at least one fixture ----
$text = [IO.File]::ReadAllText($analyzer)
$mutants = @(
    @('ac1-threshold-zero', '$Ac1MinProjection = 0.5', '$Ac1MinProjection = 0.0'),
    @('ac1-ignore-projection', 'if ($projection -ge $Ac1MinProjection * $displacement) { $projected = $true; break }', '$projected = $true; break'),
    @('ac1-any-coin-covers', 'Add-Check ''ac1-direction'' ($eligible -gt 0 -and $covered -eq $eligible)', 'Add-Check ''ac1-direction'' ($covered -gt 0)'),
    @('schema-missing-column-passes', 'if ($missingSample.Count -gt 0) {', 'if ($false) {'),
    # A-G2 mutants: the accepted-count rule and the accepted-distance rule must each be load-bearing.
    @('ag2-accepted-count-ignored', 'Add-Check ''ag2-accepted-lines'' ($accepted.Count -ge $acceptedExpected)', 'Add-Check ''ag2-accepted-lines'' ($true)'),
    @('ag2-accepted-distance-ignored', 'Add-Check ''ag2-accepted-distance'' ($badAcceptedLines.Count -eq 0)', 'Add-Check ''ag2-accepted-distance'' ($true)'),
    @('ag2-collector-ignored', 'Add-Check ''ag2-collector-slot'' ($commits.Count -gt 0 -and $wrongCollectors.Count -eq 0)', 'Add-Check ''ag2-collector-slot'' ($true)')
)
$mutantReport = [Collections.Generic.List[object]]::new()
foreach ($mutant in $mutants) {
    if (-not $text.Contains($mutant[1])) { Fail ('mutation target absent: ' + $mutant[0]); continue }
    $mutantPath = Join-Path $run ($mutant[0] + '.ps1')
    [IO.File]::WriteAllText($mutantPath, $text.Replace($mutant[1], $mutant[2]))
    $differences = [Collections.Generic.List[string]]::new()
    foreach ($name in $dirs.Keys) {
        $judged = Invoke-Judge $mutantPath $dirs[$name]
        $verdict = if ($judged.ExitCode -eq 0) { 'PASS' } else { 'FAIL' }
        if ($verdict -ne $expectations[$name]) { $differences.Add($name + ':' + $verdict) }
    }
    $mutantReport.Add([ordered]@{ mutant = $mutant[0]; changedVerdict = @($differences) })
    if ($differences.Count -eq 0) { Fail ('surviving judge mutation: ' + $mutant[0]) }
    else { Pass ('judge mutation rejected: ' + $mutant[0] + ' changed ' + ($differences -join ',')) }
}
$verdictText = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
[IO.File]::WriteAllText((Join-Path $run 'result.json'), ([ordered]@{
    verdict = $verdictText
    passed = ($failures.Count -eq 0)
    failures = @($failures)
    fixtures = $expectations
    observed = $observed
    mutants = $mutantReport
    inputs = @(@($analyzer, $PSCommandPath) | ForEach-Object { [ordered]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_).Hash } })
} | ConvertTo-Json -Depth 6))
Write-Output ('PICKUP-SWEEP-ANALYSIS-GATE ' + $verdictText + ' failures=' + $failures.Count + ' evidence=' + $run)
if (-not $KeepFixtures) { Remove-Item -LiteralPath $fixtures -Recurse -Force }
if ($failures.Count -gt 0) { exit 1 }
exit 0
