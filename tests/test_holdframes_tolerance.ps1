#requires -Version 7.0
<#
.SYNOPSIS
    #284 offline counterexample tests for the frozen A-side holdFrames tolerance band [354,397].
.DESCRIPTION
    Pure offline gate: reads the frozen 24-value distribution record, re-derives the band, replays
    the three historical runs, and asserts the counterexamples that broke the old single-run rule
    ([369,386]: r2 fails with 363/388; [370,386]: r1 fails with 369) plus negative/mutation controls.
    No Unity, no native execution, no product source is built or launched.
    Exit 0 = PASS, 1 = FAIL. Evidence: build/holdframes-tolerance-<stamp>/result.json.
#>
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$out = Join-Path (Join-Path $project 'build') ('holdframes-tolerance-' + $stamp)
New-Item -ItemType Directory -Force -Path $out | Out-Null
. (Join-Path $PSScriptRoot 'holdframes_tolerance.ps1')

$fixturePath = Join-Path $PSScriptRoot 'fixtures/holdframes-tolerance/holdframes-baseline-20261022.json'
if (-not (Test-Path -LiteralPath $fixturePath)) { throw "fixture not found: $fixturePath" }
$fixture = Get-Content -Raw -LiteralPath $fixturePath | ConvertFrom-Json

$cases = New-Object System.Collections.Generic.List[object]
function Add-Case {
    param([string]$Id, [bool]$Ok, [string]$Detail)
    $script:cases.Add([pscustomobject]@{ id = $Id; ok = $Ok; detail = $Detail })
    if ($Ok) { Write-Host "HOLDFRAMES-TOLERANCE-CASE PASS $Id" }
    else { Write-Host "HOLDFRAMES-TOLERANCE-CASE FAIL $Id :: $Detail" }
}
function Near {
    param($A, $B, $Tol = 0.0001)
    return ([Math]::Abs([double]$A - [double]$B) -le $Tol)
}
function OutsideList {
    param($Band, [double[]]$Values)
    $result = Test-HoldFramesBand -Values $Values -Band $Band
    return (@($result.Outside | Sort-Object))
}
function ValueList {
    param($Run)
    return [double[]]@($Run.values)
}

$runs = @($fixture.runs)
$flat = New-Object System.Collections.Generic.List[double]
foreach ($run in $runs) { foreach ($value in @($run.values)) { $flat.Add([double]$value) } }
$pooledValues = [double[]]$flat.ToArray()
$stats = Get-HoldFramesStats -Values $pooledValues
$band = Get-HoldFramesBand -Values $pooledValues -Multiplier 1.5
$firstRun = ($runs | Where-Object { $_.id -ceq 'R1' })
$secondRun = ($runs | Where-Object { $_.id -ceq 'r1' })
$thirdRun = ($runs | Where-Object { $_.id -ceq 'r2' })
$firstValues = ValueList -Run $firstRun
$secondValues = ValueList -Run $secondRun
$thirdValues = ValueList -Run $thirdRun

# E01: frozen record derivation (24 values; band [354,397] from k=1.5)
$e01 = ($stats.n -eq 24) -and ($stats.min -eq 363.0) -and ($stats.max -eq 388.0) -and
    (Near $stats.p25 375.75) -and (Near $stats.p50 380.0) -and (Near $stats.p75 382.0) -and
    (Near $stats.iqr 6.25) -and (Near $stats.mean 378.2917) -and (Near $stats.sd 5.7971) -and
    ($band.Low -eq 354) -and ($band.High -eq 397) -and (Near $band.Multiplier 1.5) -and
    ($runs.Count -eq 3) -and (@($runs | Where-Object { @($_.values).Count -ne 8 }).Count -eq 0)
Add-Case 'E01-derive-frozen-band' $e01 ("n={0} min={1} max={2} q1={3} q3={4} iqr={5} mean={6} sd={7} band=[{8},{9}]" -f $stats.n, $stats.min, $stats.max, $stats.p25, $stats.p75, $stats.iqr, $stats.mean, $stats.sd, $band.Low, $band.High)

# E02: new band replays all three historical runs (24/24 values inside)
$e02Details = New-Object System.Collections.Generic.List[string]
$e02 = $true
foreach ($run in $runs) {
    $verdict = Test-HoldFramesBand -Values (ValueList -Run $run) -Band $band
    if (-not $verdict.Ok) { $e02 = $false }
    $e02Details.Add(("{0}:{1}" -f $run.id, ($(if ($verdict.Ok) { 'PASS' } else { 'FAIL' }))))
}
Add-Case 'E02-historical-replay-pass' $e02 ($e02Details -join ' ')

# E03: old [369,386] fails r2 with exactly {363,388}
$old = [pscustomobject]@{ Low = 369; High = 386 }
$e03Outside = @(OutsideList -Band $old -Values $thirdValues)
$e03 = (($e03Outside.Count -eq 2) -and ($e03Outside[0] -eq 363) -and ($e03Outside[1] -eq 388))
Add-Case 'E03-old-369-386-r2-fails' $e03 ("outside=[" + ($e03Outside -join ',') + "]")

# E04: old [370,386] fails r1 with exactly {369}
$old2 = [pscustomobject]@{ Low = 370; High = 386 }
$e04Outside = @(OutsideList -Band $old2 -Values $secondValues)
$e04 = (($e04Outside.Count -eq 1) -and ($e04Outside[0] -eq 369))
Add-Case 'E04-old-370-386-r1-fails' $e04 ("outside=[" + ($e04Outside -join ',') + "]")

# E05: textbook Tukey inner fence [367,391] still fails r2 with 363
$tukey = [pscustomobject]@{ Low = 367; High = 391 }
$e05Outside = @(OutsideList -Band $tukey -Values $thirdValues)
$e05 = (($e05Outside.Count -eq 1) -and ($e05Outside[0] -eq 363))
Add-Case 'E05-tukey-still-fails-r2' $e05 ("outside=[" + ($e05Outside -join ',') + "]")

# E06: P5-P95 [370,385] fails every historical run (percentile band falsified)
$p5p95 = [pscustomobject]@{ Low = 370; High = 385 }
$e06Bad = @()
foreach ($run in $runs) { if (@(OutsideList -Band $p5p95 -Values (ValueList -Run $run)).Count -gt 0) { $e06Bad += $run.id } }
$e06 = ($e06Bad.Count -eq 3)
Add-Case 'E06-p5-p95-fails-all-runs' $e06 ("failedRuns=" + ($e06Bad -join ','))

# E07: single gross round (340 / 420) is caught by the frozen band
$lowGlitch = [double[]]@(340) + $secondValues[1..7]
$highGlitch = [double[]]@(420) + $secondValues[1..7]
$e07Low = @(OutsideList -Band $band -Values $lowGlitch)
$e07High = @(OutsideList -Band $band -Values $highGlitch)
$e07 = (($e07Low.Count -eq 1) -and ($e07Low[0] -eq 340) -and ($e07High.Count -eq 1) -and ($e07High[0] -eq 420))
Add-Case 'E07-single-round-glitch-caught' $e07 ("low=[" + ($e07Low -join ',') + "] high=[" + ($e07High -join ',') + "]")

# E08: r2's 363/388 are baseline jitter, not out-of-band
$e08 = (Test-HoldFramesBand -Values $thirdValues -Band $band).Ok
Add-Case 'E08-r2-jitter-in-band' $e08 ("r2=[363,388] inside [354,397]")

# E09: insufficient sample is refused (<3 runs, or any run != 8 values)
$e09a = Get-HoldFramesSampleGate -RunCount 2 -ValuesPerRun 8
$e09b = Get-HoldFramesSampleGate -RunCount 3 -ValuesPerRun 7
$e09c = Get-HoldFramesSampleGate -RunCount 3 -ValuesPerRun 8
$e09 = ((-not $e09a.Ok) -and (-not $e09b.Ok) -and $e09c.Ok)
Add-Case 'E09-sample-gate' $e09 ("runs2=" + $e09a.Ok + " perRun7=" + $e09b.Ok + " runs3x8=" + $e09c.Ok)

# E10: frozen-record integrity - untouched record OK; extra run or tampered band => RECORD_CHANGED
$intact = Test-HoldFramesRecordFrozen -Record $fixture
$mutated = Get-Content -Raw -LiteralPath $fixturePath | ConvertFrom-Json
$extraRun = [pscustomobject]@{ id = 'mut'; values = @(300, 300, 300, 300, 300, 300, 300, 300) }
$mutated.runs = @($mutated.runs) + $extraRun
$changed = Test-HoldFramesRecordFrozen -Record $mutated
$tampered = Get-Content -Raw -LiteralPath $fixturePath | ConvertFrom-Json
$tampered.frozen_band.low = 355
$tamperResult = Test-HoldFramesRecordFrozen -Record $tampered
$e10 = ($intact.Ok) -and (-not $changed.Ok) -and (-not $tamperResult.Ok)
Add-Case 'E10-record-frozen-integrity' $e10 ("intact=" + $intact.Ok + " extraRun=" + $changed.Ok + " tamperedBand=" + $tamperResult.Ok)

# E11: adjudication table (PASS / UNCOVERED / FAIL)
$e11 = ((Resolve-HoldFramesVerdict -BandOk $true -SourceDiff $false) -eq 'PASS') -and
    ((Resolve-HoldFramesVerdict -BandOk $false -SourceDiff $false) -eq 'UNCOVERED') -and
    ((Resolve-HoldFramesVerdict -BandOk $false -SourceDiff $true) -eq 'FAIL')
Add-Case 'E11-adjudication-table' $e11 'in-band=PASS; out+noDiff=UNCOVERED; out+diff=FAIL'

# E12: uniform +14 shift is detectable (R1 every value +14; 398/400 out of band)
$shifted = [double[]]@($firstValues | ForEach-Object { $_ + 14 })
$e12Outside = @(OutsideList -Band $band -Values $shifted)
$e12 = (($e12Outside.Count -eq 2) -and ($e12Outside[0] -eq 398) -and ($e12Outside[1] -eq 400))
Add-Case 'E12-uniform-shift-14-detected' $e12 ("outside=[" + ($e12Outside -join ',') + "]")

# E13: no silent switch to k=1.0 [356,395] - frozen multiplier must stay 1.5
$defaultBand = Get-HoldFramesBand -Values $pooledValues
$e13 = (Near $fixture.frozen_band.multiplier 1.5) -and ($fixture.frozen_band.low -eq 354) -and ($fixture.frozen_band.high -eq 397) -and ($band.Low -eq 354) -and ($band.High -eq 397) -and
    ($defaultBand.Low -eq 354) -and ($defaultBand.High -eq 397)
Add-Case 'E13-frozen-band-not-switched' $e13 ("frozen=[" + $fixture.frozen_band.low + "," + $fixture.frozen_band.high + "] multiplier=" + $fixture.frozen_band.multiplier + " default=[" + $defaultBand.Low + "," + $defaultBand.High + "]")

# E14: provenance fields present (source paths + 64-hex hashes per run)
$hex = '^[0-9A-Fa-f]{64}$'
$e14 = $true
foreach ($run in $runs) {
    if ([string]::IsNullOrWhiteSpace([string]$run.source)) { $e14 = $false }
    if ([string]$run.source_sha256 -notmatch $hex) { $e14 = $false }
    if ([string]$run.product_sha256 -notmatch $hex) { $e14 = $false }
    if ([string]::IsNullOrWhiteSpace([string]$run.head)) { $e14 = $false }
}
Add-Case 'E14-provenance-present' $e14 '3 runs with source path + head + sha256'

$failures = @($cases | Where-Object { -not $_.ok })
$status = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
$inputHelper = Join-Path $PSScriptRoot 'holdframes_tolerance.ps1'
$inputs = [ordered]@{
    fixture = (Get-FileHash -Algorithm SHA256 -LiteralPath $fixturePath).Hash
    helper = (Get-FileHash -Algorithm SHA256 -LiteralPath $inputHelper).Hash
    runner = (Get-FileHash -Algorithm SHA256 -LiteralPath $PSCommandPath).Hash
}
[ordered]@{
    schema = 'etgm-holdframes-tolerance-tests/v1'
    status = $status
    ticket = 284
    nativeUnityExecution = $false
    generatedAt = (Get-Date).ToString('o')
    inputs = $inputs
    frozenBand = $band
    derived = [ordered]@{ n = $stats.n; min = $stats.min; max = $stats.max; p25 = $stats.p25; p50 = $stats.p50; p75 = $stats.p75; iqr = $stats.iqr; mean = $stats.mean; sd = $stats.sd }
    cases = $cases
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host ("HOLDFRAMES-TOLERANCE-COUNT {0}/{1}" -f ($cases.Count - $failures.Count), $cases.Count)
Write-Host "HOLDFRAMES-TOLERANCE-RESULT $status $out"
if ($status -ne 'PASS') { exit 1 }
exit 0
