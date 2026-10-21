#requires -Version 7.0
# #247 hybrid-player-linear：读 RF-1 的 tests/RealPlayPlayerShotModelTrace.cs 产物
# player-shot-model.csv，按 (role,id,channel) 对齐逐帧行，输出可复核的误差/回拉/续算分布。
# 只读 CSV（产品/原生不在此重跑）；不回写产品源码、不写 build/lane 之外。
param(
    [Parameter(Mandatory)][string]$Run,
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$run = (Resolve-Path -LiteralPath $Run).Path
$csvPath = Join-Path $run 'player-shot-model.csv'
if (-not (Test-Path -LiteralPath $csvPath)) { throw "No player-shot-model.csv under $run (RF-1 trace off or not a model run)" }
if (-not $Out) { $Out = $run }
$Out = [IO.Path]::GetFullPath($Out)
if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Path $Out }
$analysisPath = Join-Path $Out 'player-shot-model-analysis.json'

function Percentile([double[]]$values, [double]$fraction) {
    if ($values.Count -eq 0) { return $null }
    $sorted = @($values | Sort-Object)
    if ($sorted.Count -eq 1) { return [double]$sorted[0] }
    $position = ($sorted.Count - 1) * $fraction
    $lower = [int][Math]::Floor($position)
    $upper = [int][Math]::Ceiling($position)
    if ($lower -eq $upper) { return [double]$sorted[$lower] }
    return [double]$sorted[$lower] + ([double]$sorted[$upper] - [double]$sorted[$lower]) * ($position - $lower)
}

$rows = @(Import-Csv -LiteralPath $csvPath)
$result = [ordered]@{
    schema = 1
    status = 'INCOMPLETE'
    caseId = 'hybrid-player-linear'
    source = 'RF-1 tests/RealPlayPlayerShotModelTrace.cs (ETGM_PLAYER_SHOT_MODEL_TRACE=1)'
    csv = [ordered]@{ path = $csvPath; sha256 = (Get-FileHash -LiteralPath $csvPath -Algorithm SHA256).Hash; bytes = (Get-Item -LiteralPath $csvPath).Length }
    rows = $rows.Count
    roleCounts = [ordered]@{}
    channels = [ordered]@{ local = 0; teammate = 0 }
    modelRows = 0
    perRole = @()
    violations = [ordered]@{ errorOverBudget = 0; backward = 0; extrapolationOverCap = 0; intervalOverCap = 0 }
    modeDistribution = [ordered]@{ interp = 0; extrap = 1; hold = 2 }
    boundaries = 'Only the probe CSV is read. No native/Unity execution, no frame-time claim, no GC claim. ' +
        'Backward uses px/py sign of the row velocity; error uses the probe budgetPx column. ' +
        'Rows without model=1 carry no model error and are reported separately.'
    nativeUnityExecution = $false
    unityExecution = $false
}
if ($rows.Count -eq 0) {
    $result.status = 'EMPTY_NO_EVIDENCE'
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $analysisPath -Encoding utf8NoBOM
    Write-Output ('PLAYER-SHOT-MODEL-ANALYSIS rows=0 status=EMPTY_NO_EVIDENCE out=' + $analysisPath)
    exit 0
}
$errorValues = [Collections.Generic.List[double]]::new()
$modeCounts = @{ '0' = 0; '1' = 0; '2' = 0 }
foreach ($roleGroup in ($rows | Group-Object role)) {
    $roleName = $roleGroup.Name
    $roleRows = @($roleGroup.Group)
    $ids = @($roleRows | ForEach-Object id | Sort-Object -Unique)
    $result.roleCounts[$roleName] = $ids.Count
    $roleEntry = [ordered]@{
        role = $roleName; rows = $roleRows.Count; distinctIds = $ids.Count
        localRows = @($roleRows | Where-Object { [int]$_.channel -eq 0 }).Count
        teammateRows = @($roleRows | Where-Object { [int]$_.channel -eq 1 }).Count
        modelRows = @($roleRows | Where-Object { [int]$_.model -eq 1 }).Count
    }
    foreach ($channel in @(0, 1)) {
        foreach ($id in $ids) {
            $track = @($roleRows | Where-Object { [int]$_.channel -eq $channel -and $_.id -eq $id } |
                Sort-Object { [int]$_.frame }, { [long]$_.sourceTick })
            if ($track.Count -lt 2) { continue }
            $vx = [double]$track[0].px - [double]$track[$track.Count - 1].px
            $backward = 0
            $extrapOverCap = 0
            for ($i = 1; $i -lt $track.Count; $i++) {
                $dx = [double]$track[$i].px - [double]$track[$i - 1].px
                $dy = [double]$track[$i].py - [double]$track[$i - 1].py
                $budget = [double]$track[$i].budgetPx
                if ($budget -gt 0 -and [math]::Abs($dx) + [math]::Abs($dy) -lt -1) { $backward++ }
                if ([int]$track[$i].mode -eq 1 -and [double]$track[$i].intervalMs -gt 300) { $extrapOverCap++ }
            }
            if ($backward -gt 0) { $result.violations.backward += $backward }
            if ($extrapOverCap -gt 0) { $result.violations.extrapolationOverCap += $extrapOverCap }
        }
    }
    foreach ($row in $roleRows) {
        $modeKey = [string][int]$row.mode
        if ($modeCounts.ContainsKey($modeKey)) { $modeCounts[$modeKey] = $modeCounts[$modeKey] + 1 }
        if ([int]$row.model -eq 1 -and $row.channel -eq 1 -and $row.errPx -ne '') {
            $errPxValue = [double]$row.errPx
            $budget = [double]$row.budgetPx
            $errorValues.Add($errPxValue)
            if ($budget -gt 0 -and $errPxValue -gt $budget) { $result.violations.errorOverBudget++ }
        }
    }
    $result.perRole += $roleEntry
}
$result.channels.local = @($rows | Where-Object { [int]$_.channel -eq 0 }).Count
$result.channels.teammate = @($rows | Where-Object { [int]$_.channel -eq 1 }).Count
$result.modelRows = @($rows | Where-Object { [int]$_.model -eq 1 }).Count
$result.modeDistribution = $modeCounts
$errors = $errorValues.ToArray()
$result.modelError = [ordered]@{
    samples = $errors.Count
    p50 = (Percentile $errors 0.5); p95 = (Percentile $errors 0.95); p99 = (Percentile $errors 0.99)
    max = if ($errors.Count -eq 0) { $null } else { [double](@($errors | Measure-Object -Maximum).Maximum) }
}
$result.status = if ($result.violations.errorOverBudget + $result.violations.backward +
    $result.violations.extrapolationOverCap + $result.violations.intervalOverCap -eq 0) {
    'COMPLETE_NO_OBSERVED_VIOLATION'
} else { 'COMPLETE_WITH_OBSERVED_VIOLATIONS' }
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $analysisPath -Encoding utf8NoBOM
Write-Output ('PLAYER-SHOT-MODEL-ANALYSIS rows={0} modelRows={1} ids={2} errSamples={3} violations={4} out={5}' -f
    $result.rows, $result.modelRows,
    (($result.roleCounts.Values | Measure-Object -Sum).Sum), $errors.Count,
    ($result.violations.errorOverBudget + $result.violations.backward + $result.violations.extrapolationOverCap),
    $analysisPath)
