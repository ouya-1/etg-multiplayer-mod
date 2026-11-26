#requires -Version 7.0
param([string]$BaselineRevision)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$analyzer = Join-Path $PSScriptRoot 'analyze_player_shot_model.ps1'
$header = 'frame,tick,role,channel,id,sourceMillis,sourceTick,receivedAt,displayTime,model,decision,mode,anchorT,px,py,pz,ax,ay,errPx,budgetPx,intervalMs'
$fixture = New-OfflineFixture '' 'etgm-shot-model-analysis-'

function Check-Case($name, [string[]]$rows, $status, $eligible, $samples, $compared, $over, $median, $maximum) {
    $dir = (New-Item -ItemType Directory -Path (Join-Path $fixture.Scratch $name)).FullName
    @($header) + $rows | Set-Content -LiteralPath (Join-Path $dir 'player-shot-model.csv') -Encoding utf8NoBOM
    $old = ''
    $legacyReport = Join-Path $dir 'player-shot-model-analysis.json'
    if ($BaselineRevision) {
        $null = & $baseline -Run $dir
        $v1 = Get-Content -Raw -LiteralPath $legacyReport | ConvertFrom-Json
        $old = "v1=$($v1.status) over=$($v1.violations.errorOverBudget) extrap=$($v1.violations.extrapolationOverCap); "
    }
    $null = & $analyzer -Run $dir
    if ($BaselineRevision -and (Get-Content -Raw -LiteralPath $legacyReport | ConvertFrom-Json).schema -ne 1) {
        throw 'The existing schema-1 report was replaced.'
    }
    $r = Get-Content -Raw -LiteralPath (Join-Path $dir 'player-shot-model-analysis-v2.json') | ConvertFrom-Json
    $m = $r.receiverModel
    $e = $m.recordedResidual
    $b = $m.rowBudget
    $line = "$name ${old}v2=$($r.status) eligible=$($m.eligibleRows) residuals=$($e.samples) compared=$($b.comparedRows) over=$($b.overBudgetRows ?? 'n/a') p50=$($e.p50 ?? 'n/a') max=$($e.max ?? 'n/a')"
    if ($r.schema -ne 2 -or $r.rows -ne $rows.Count -or $r.status -ne $status -or $m.eligibleRows -ne $eligible -or
        $e.samples -ne $samples -or $b.comparedRows -ne $compared -or $b.overBudgetRows -ne $over -or
        $e.p50 -ne $median -or $e.max -ne $maximum -or $null -ne $r.violations -or
        !$r.unverifiable.backwardAndAngle -or !$r.unverifiable.extrapolationLimit -or !$r.unverifiable.sourceIntervalLimit -or
        !$r.unverifiable.crossEndpointError) { throw "Unexpected analysis: $line" }
    if ($name -eq 'mixed' -and ([Math]::Abs($e.p95 - 4.7) -gt 1e-8 -or [Math]::Abs($e.p99 - 4.94) -gt 1e-8)) {
        throw 'Wrong interpolated quantiles for the three recorded residuals 0, 2 and 5.'
    }
    if ($name -eq 'mode-change' -and ($m.reportedModeCounts.'0' -ne 1 -or $m.reportedModeCounts.'1' -ne 1 -or
        $m.reportedModeCounts.'2' -ne 1)) { throw 'Expected one receiver model row in each recorded mode.' }
    $line
}

try {
    if ($BaselineRevision) {
        $source = git -C $PSScriptRoot show "${BaselineRevision}:tests/analyze_player_shot_model.ps1"
        if ($LASTEXITCODE) { throw "Cannot read baseline analyzer at $BaselineRevision" }
        $baseline = Join-Path $fixture.Scratch 'baseline.ps1'
        [IO.File]::WriteAllLines($baseline, $source)
    }
    $local = '1,1,A,0,7,1000,0,1,0,1,-1,0,1,7,0,0,0,0,7,1,0'
    $nonModel = '2,2,B,1,7,1000,0,1,1,0,0,0,0,9,0,0,0,0,,1,0'
    $zero = '10,10,B,1,7,1000,0,1,1,1,0,0,1,0,0,0,0,0,0,1,0'
    $gap = '11,11,B,1,7,1450,0,1.45,1.46,1,0,1,1,0,0,0,0,0,0,1,450'
    $hold = '12,12,B,1,7,1450,0,1.45,1.82,1,0,2,1,0,0,0,0,0,0,1,0'
    $over = '13,13,B,1,8,1000,0,1,1,1,0,0,1,3,4,0,0,0,5,1,0'
    $noVisual = '14,14,B,1,8,1000,0,1,1,1,0,0,1,NaN,NaN,NaN,0,0,,1,0'
    $noBudget = '15,15,B,1,8,1000,0,1,1,1,0,0,1,2,0,0,0,0,2,,0'
    & {
        # name, CSV rows, coverage status, eligible, residual samples, budget comparisons, over, p50, max
        Check-Case empty @() NO_RECEIVER_MODEL_ROWS 0 0 0 $null $null $null
        Check-Case ineligible @($local,$nonModel) NO_RECEIVER_MODEL_ROWS 0 0 0 $null $null $null
        Check-Case zero @($zero) OBSERVED_ROW_COMPARISONS 1 1 1 0 0 0
        Check-Case over-budget @($over) OBSERVED_ROW_COMPARISONS 1 1 1 1 5 5
        Check-Case mode-change @($zero,$gap,$hold) OBSERVED_ROW_COMPARISONS 3 3 3 0 0 0
        Check-Case missing-visual @($noVisual) NO_RECORDED_RESIDUAL 1 0 0 $null $null $null
        Check-Case missing-budget @($noBudget) PARTIAL_ROW_COMPARISONS 1 1 0 $null 2 2
        Check-Case mixed @($zero,$over,$noVisual,$noBudget) PARTIAL_ROW_COMPARISONS 4 3 2 1 2 5
    } | Tee-Object -FilePath (Join-Path $fixture.Output 'observations.txt')
} finally { Remove-OfflineFixtureScratch $fixture }
