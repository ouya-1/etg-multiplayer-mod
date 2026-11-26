#requires -Version 7.0
# Summarize the values recorded in the 21-column RF-1 CSV. Do not pair endpoints.
param(
    [Parameter(Mandatory)][string]$Run,
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$run = (Resolve-Path -LiteralPath $Run).Path
$csvPath = Join-Path $run 'player-shot-model.csv'
if (-not (Test-Path -LiteralPath $csvPath)) { throw "No player-shot-model.csv under $run (RF-1 trace off or not a model run)" }
if (-not $Out) { $Out = $run }
$Out = [IO.Path]::GetFullPath($Out)
if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Path $Out }
# Keep schema-1 reports intact even when re-analyzing the same run directory.
$analysisPath = Join-Path $Out 'player-shot-model-analysis-v2.json'

function FiniteNumber([string]$text) {
    $value = 0.0
    if ([double]::TryParse($text, [Globalization.NumberStyles]::Float, [cultureinfo]::InvariantCulture, [ref]$value) -and
        [double]::IsFinite($value)) { return $value }
}

function Percentile([double[]]$sorted, [double]$fraction) {
    if ($sorted.Count -eq 0) { return $null }
    if ($sorted.Count -eq 1) { return [double]$sorted[0] }
    $position = ($sorted.Count - 1) * $fraction
    $lower = [int][Math]::Floor($position)
    $upper = [int][Math]::Ceiling($position)
    if ($lower -eq $upper) { return [double]$sorted[$lower] }
    return [double]$sorted[$lower] + ([double]$sorted[$upper] - [double]$sorted[$lower]) * ($position - $lower)
}

$rows = @(Import-Csv -LiteralPath $csvPath)
$result = [ordered]@{
    schema = 2
    caseId = 'hybrid-player-linear'
    csv = $csvPath
    rows = $rows.Count
    roleCounts = [ordered]@{}
    perRole = @()
    boundaries = 'Receiver model rows only (channel=1, model=1). errPx is the recorded local XY residual in world coordinates, not screen pixels. ' +
        'Before #1826 the same columns could contain a received position or a default zero; a finite value is not proof of a displayed sample.'
    unverifiable = [ordered]@{
        backwardAndAngle = 'No signed velocity/reference direction is recorded.'
        extrapolationLimit = 'mode is a label; intervalMs is a source timestamp delta, not elapsed display extrapolation. The newest motion time is not recorded.'
        sourceIntervalLimit = 'The CSV does not specify an applicable source interval limit.'
        crossEndpointError = 'No owner-qualified, time-aligned reference position from the other endpoint.'
    }
    nativeUnityExecution = $false
}
$eligible = $compared = $overBudget = 0
$modeCounts = [ordered]@{ '0' = 0; '1' = 0; '2' = 0 }
$errorValues = [Collections.Generic.List[double]]::new()
foreach ($roleGroup in ($rows | Group-Object role)) {
    $roleRows = $roleGroup.Group
    $ids = @($roleRows | ForEach-Object id | Sort-Object -Unique)
    $result.roleCounts[$roleGroup.Name] = $ids.Count
    $result.perRole += [ordered]@{
        role = $roleGroup.Name; rows = $roleRows.Count; distinctIds = $ids.Count
        localRows = @($roleRows | Where-Object channel -eq '0').Count
        teammateRows = @($roleRows | Where-Object channel -eq '1').Count
        modelRows = @($roleRows | Where-Object model -eq '1').Count
    }
    foreach ($row in $roleRows) {
        if ($row.channel -ne '1' -or $row.model -ne '1') { continue }
        $eligible++
        if ($modeCounts.Contains([string]$row.mode)) { $modeCounts[[string]$row.mode]++ }
        $residual = FiniteNumber $row.errPx
        if ($null -eq $residual -or $residual -lt 0 -or
            $null -eq (FiniteNumber $row.px) -or $null -eq (FiniteNumber $row.py)) { continue }
        $errorValues.Add($residual)
        $budget = FiniteNumber $row.budgetPx
        if ($null -eq $budget -or $budget -lt 0) { continue }
        $compared++
        if ($residual -gt $budget) { $overBudget++ }
    }
}
$errors = $errorValues.ToArray()
[Array]::Sort($errors)
$result.receiverModel = [ordered]@{
    eligibleRows = $eligible
    reportedModeCounts = $modeCounts
    recordedResidual = [ordered]@{
        samples = $errors.Count
        p50 = (Percentile $errors 0.5); p95 = (Percentile $errors 0.95); p99 = (Percentile $errors 0.99)
        max = if ($errors.Count) { $errors[-1] } else { $null }
    }
    rowBudget = [ordered]@{ comparedRows = $compared; overBudgetRows = if ($compared) { $overBudget } else { $null } }
}
$result.status = if (-not $eligible) { 'NO_RECEIVER_MODEL_ROWS' }
    elseif (-not $errors.Count) { 'NO_RECORDED_RESIDUAL' }
    elseif ($compared -lt $eligible) { 'PARTIAL_ROW_COMPARISONS' }
    else { 'OBSERVED_ROW_COMPARISONS' }
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $analysisPath -Encoding utf8NoBOM
Write-Output ('PLAYER-SHOT-MODEL-ANALYSIS status={0} eligible={1} recordedResiduals={2} compared={3} overRowBudget={4} out={5}' -f
    $result.status, $eligible, $errors.Count, $compared, ($result.receiverModel.rowBudget.overBudgetRows ?? 'n/a'), $analysisPath)
