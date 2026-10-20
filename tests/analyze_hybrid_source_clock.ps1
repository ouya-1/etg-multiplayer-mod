#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Csv,
    [string]$Out,
    [ValidateSet("player-relay","enemy-ring")][string]$Variant = "player-relay",
    [ValidateSet("A","B")][string]$SourceRole = "",
    [ValidateSet("A","B")][string]$ObserverRole = "",
    [switch]$AllowPending
)
$ErrorActionPreference = "Stop"
$csvPath = [IO.Path]::GetFullPath($Csv)
if (-not (Test-Path -LiteralPath $csvPath)) { throw "CSV not found: $csvPath" }
if (-not $Out) { $Out = Join-Path (Split-Path -Parent $csvPath) "analysis.json" }
$Out = [IO.Path]::GetFullPath($Out)

# 证据报告口径（plan §A，reportOnly=true，非关闭条件）：只在本分析器内标注，不写回产品。
$ExtrapolationLimit = 0.120
$DirectionP95LimitDeg = 3.0
$PositionBudgetMaxFactor = 2.0
$ArrayBudgetFactor = 2.0

if (-not $SourceRole) { $SourceRole = if ($Variant -eq "player-relay") { "B" } else { "A" } }
if (-not $ObserverRole) { $ObserverRole = if ($Variant -eq "player-relay") { "A" } else { "B" } }

$rows = Import-Csv -LiteralPath $csvPath
if (-not $rows) {
    $empty = [ordered]@{ schema = 1; variant = $Variant; csv = $csvPath; verdict = "PENDING";
        pendingReason = "empty-csv"; samples = 0; invalidSamples = 0; metrics = @{}; thresholds = @{} }
    $empty | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
    Write-Host "HYBRID-ANALYSIS PENDING empty-csv $Out"
    exit 0
}

$required = @("role","channel","id","sourceMillis","sourceTick","receivedAt","queueDelayMs",
    "targetDisplaySourceMs","mode","errCorrectionPx","errExtrapPx","budgetPx","px","py","pz",
    "vx","vy","angle","scaleX","scaleY","flags","netGap","sourceStall","sourceReverse",
    "coalesced","clockAnomaly")
$columns = @($rows[0].PSObject.Properties.Name)
$missingColumns = @($required | Where-Object { $_ -notin $columns })

function To-Float([object]$value) {
    if ($null -eq $value) { return [double]::NaN }
    $text = [string]$value
    if ($text -eq "" -or $text -eq "NaN") { return [double]::NaN }
    $parsed = 0.0
    if (-not [double]::TryParse($text, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) { return [double]::NaN }
    return $parsed
}
function To-IntOrNull([object]$value) {
    $parsed = To-Float $value
    if ([double]::IsNaN($parsed) -or [double]::IsInfinity($parsed)) { return $null }
    if ($parsed -lt [int]::MinValue -or $parsed -gt [int]::MaxValue) { return $null }
    return [int][Math]::Round($parsed)
}
function Percentile([double[]]$values, [double]$q) {
    if ($null -eq $values -or $values.Length -eq 0) { return [double]::NaN }
    $sorted = [double[]]($values | Where-Object { -not [double]::IsNaN($_) } | Sort-Object)
    if ($sorted.Length -eq 0) { return [double]::NaN }
    $index = [int][Math]::Ceiling($q * $sorted.Length) - 1
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $sorted.Length) { $index = $sorted.Length - 1 }
    return $sorted[$index]
}
function AngleErrorDeg([double]$observed, [double]$reference) {
    $delta = $observed - $reference
    while ($delta -gt 180.0) { $delta -= 360.0 }
    while ($delta -lt -180.0) { $delta += 360.0 }
    return [Math]::Abs($delta)
}

# 按 id 收集源样本/观察样本；分析器只用 CSV 原始位置/时间，不用产品自算 err 列做判据。
$sourceById = @{}
$observeById = @{}
$invalidSamples = 0
foreach ($row in $rows) {
    $role = [string]$row.role
    $idText = [string]$row.id
    if ($role -ne $SourceRole -and $role -ne $ObserverRole) { continue }
    if ($idText -eq "" -or $idText -eq "0") { $invalidSamples++; continue }
    # NaN/Inf 行（含整型列的 "NaN"/越界值）按 invalidSamples 计，不做 [int] 强转，避免整份复算中断。
    $mode = To-IntOrNull $row.mode; $flags = To-IntOrNull $row.flags
    $netGap = To-IntOrNull $row.netGap; $sourceStall = To-IntOrNull $row.sourceStall
    $sourceReverse = To-IntOrNull $row.sourceReverse; $coalesced = To-IntOrNull $row.coalesced
    $clockAnomaly = To-IntOrNull $row.clockAnomaly
    if ($null -eq $mode -or $null -eq $flags -or $null -eq $netGap -or $null -eq $sourceStall -or
        $null -eq $sourceReverse -or $null -eq $coalesced -or $null -eq $clockAnomaly) {
        $invalidSamples++
        continue
    }
    $item = [ordered]@{
        id = $idText; role = $role; sourceMillis = (To-Float $row.sourceMillis); sourceTick = (To-Float $row.sourceTick);
        receivedAt = (To-Float $row.receivedAt); targetDisplaySourceMs = (To-Float $row.targetDisplaySourceMs);
        px = (To-Float $row.px); py = (To-Float $row.py); pz = (To-Float $row.pz);
        vx = (To-Float $row.vx); vy = (To-Float $row.vy); angle = (To-Float $row.angle);
        mode = $mode; flags = $flags;
        netGap = $netGap; sourceStall = $sourceStall;
        sourceReverse = $sourceReverse; coalesced = $coalesced;
        clockAnomaly = $clockAnomaly; frame = (To-Float $row.frame);
    }
    if ($role -eq $SourceRole) {
        if ([double]::IsNaN($item.sourceMillis) -or [double]::IsNaN($item.px)) { $invalidSamples++; continue }
        if (-not $sourceById.ContainsKey($idText)) { $sourceById[$idText] = [Collections.Generic.List[object]]::new() }
        $sourceById[$idText].Add($item)
    } else {
        if ([double]::IsNaN($item.targetDisplaySourceMs) -or [double]::IsNaN($item.px)) { $invalidSamples++; continue }
        if (-not $observeById.ContainsKey($idText)) { $observeById[$idText] = [Collections.Generic.List[object]]::new() }
        $observeById[$idText].Add($item)
    }
}

# 源端样本按 sourceMillis 升序；插值/末速度以源端为准。
foreach ($key in @($sourceById.Keys)) {
    $sorted = [Collections.Generic.List[object]]::new()
    foreach ($s in ($sourceById[$key] | Sort-Object { $_.sourceMillis })) { $sorted.Add($s) }
    $sourceById[$key] = $sorted
}

$positionErrors = [Collections.Generic.List[double]]::new()
$directionErrors = [Collections.Generic.List[double]]::new()
$budgets = [Collections.Generic.List[double]]::new()
$extrapErrors = [Collections.Generic.List[double]]::new()
$pullbackFrames = 0; $extrapOutOfBounds = 0; $clampViolations = 0
$modeCounts = @{ "0" = 0; "1" = 0; "2" = 0; "3" = 0; "4" = 0 }
$netGaps = 0; $sourceStalls = 0; $sourceReverses = 0; $coalesced = 0; $clockAnomalies = 0
$validIds = 0; $observerRows = 0; $sourceRows = 0

foreach ($id in @($sourceById.Keys)) {
    $source = $sourceById[$id]
    $sourceRows += $source.Count
    if ($source.Count -lt 2 -or -not $observeById.ContainsKey($id)) { continue }
    $observed = $observeById[$id]
    $observerRows += $observed.Count
    $validIds++
    $index = 0
    $previousObserved = $null
    foreach ($obs in ($observed | Sort-Object { $_.targetDisplaySourceMs })) {
        $target = [double]$obs.targetDisplaySourceMs
        $newest = [double]$source[$source.Count - 1].sourceMillis
        $oldest = [double]$source[0].sourceMillis
        if ($target -lt $oldest -or $target -gt $newest + ($ExtrapolationLimit * 1000.0)) { continue }
        $mode = $obs.mode
        $modeCounts[[string]$mode] = 1 + ([int]$modeCounts[[string]$mode])
        $netGaps += $obs.netGap; $sourceStalls += $obs.sourceStall; $sourceReverses += $obs.sourceReverse
        $coalesced += $obs.coalesced; $clockAnomalies += $obs.clockAnomaly
        $speed = [Math]::Sqrt(($obs.vx * $obs.vx) + ($obs.vy * $obs.vy))
        $budget = 0.001 * $speed + 0.0167 * $speed * 0.5 + 1.0
        $budgets.Add($budget)
        if ($target -gt $newest) {
            $forwardMs = $target - $newest
            if ($forwardMs -gt ($ExtrapolationLimit * 1000.0) + 0.5) { $extrapOutOfBounds++ }
            $last = $source[$source.Count - 1]
            $previousSource = $source[$source.Count - 2]
            $span = [double]$last.sourceMillis - [double]$previousSource.sourceMillis
            $refX = [double]$last.px; $refY = [double]$last.py;
            if ($span -gt 0.0001) {
                $fx = ([double]$last.px - [double]$previousSource.px) / $span
                $fy = ([double]$last.py - [double]$previousSource.py) / $span
                $refX = $last.px + $fx * $forwardMs; $refY = $last.py + $fy * $forwardMs
            }
            $error = [Math]::Sqrt((($obs.px - $refX) * ($obs.px - $refX)) + (($obs.py - $refY) * ($obs.py - $refY)))
            $extrapErrors.Add($error)
            $positionErrors.Add($error)
            if ($mode -ne 1) { $positionsHold = $true }
        } else {
            $before = $source[0]; $after = $source[$source.Count - 1]
            for ($i = 0; $i -lt $source.Count - 1; $i++) {
                if ([double]$source[$i].sourceMillis -le $target -and [double]$source[$i + 1].sourceMillis -ge $target) {
                    $before = $source[$i]; $after = $source[$i + 1]; break
                }
            }
            $span = [double]$after.sourceMillis - [double]$before.sourceMillis
            $t = if ($span -gt 0.0001) { ($target - [double]$before.sourceMillis) / $span } else { 0.0 }
            $refX = [double]$before.px + ([double]$after.px - [double]$before.px) * $t
            $refY = [double]$before.py + ([double]$after.py - [double]$before.py) * $t
            $error = [Math]::Sqrt((($obs.px - $refX) * ($obs.px - $refX)) + (($obs.py - $refY) * ($obs.py - $refY)))
            $positionErrors.Add($error)
            $refAngle = [double]$before.angle + ([double]$after.angle - [double]$before.angle) * $t
            $directionErrors.Add((AngleErrorDeg ([double]$obs.angle) $refAngle))
        }
        if ($previousObserved -ne $null -and $mode -ne 3) {
            $dt = ([double]$obs.receivedAt - [double]$previousObserved.receivedAt)
            if ($dt -gt 0.000001) {
                $dx = [double]$obs.px - [double]$previousObserved.px
                $dy = [double]$obs.py - [double]$previousObserved.py
                $distance = [Math]::Sqrt(($dx * $dx) + ($dy * $dy))
                $limit = [Math]::Max($speed * $dt * 2.0, 0.02)
                if ($distance -gt $limit + 0.05) { $clampViolations++ }
                if (($dx * $obs.vx + $dy * $obs.vy) -lt -0.001 -and $distance -gt 0.01) { $pullbackFrames++ }
            }
        }
        $previousObserved = $obs
    }
}

$p95Position = Percentile $positionErrors.ToArray() 0.95
$maxPosition = if ($positionErrors.Count -gt 0) { ($positionErrors | Measure-Object -Maximum).Maximum } else { [double]::NaN }
$p95Budget = Percentile $budgets.ToArray() 0.95
$maxBudget = if ($budgets.Count -gt 0) { ($budgets | Measure-Object -Maximum).Maximum } else { [double]::NaN }
$p95Direction = Percentile $directionErrors.ToArray() 0.95
$p95Extrap = Percentile $extrapErrors.ToArray() 0.95

$failures = [Collections.Generic.List[string]]::new()
if ($validIds -eq 0 -or $positionErrors.Count -eq 0) { $failures.Add("no-valid-samples") }
else {
    if (-not [double]::IsNaN($p95Position) -and -not [double]::IsNaN($p95Budget) -and $p95Position -gt $p95Budget) { $failures.Add("position-p95-over-budget") }
    if (-not [double]::IsNaN($maxPosition) -and -not [double]::IsNaN($maxBudget) -and $maxPosition -gt ($maxBudget * $PositionBudgetMaxFactor)) { $failures.Add("position-max-over-2x-budget") }
    if (-not [double]::IsNaN($p95Direction) -and $p95Direction -gt $DirectionP95LimitDeg) { $failures.Add("direction-p95") }
    if ($pullbackFrames -gt 0) { $failures.Add("pullback-frames") }
    if ($extrapOutOfBounds -gt 0) { $failures.Add("extrapolation-out-of-bounds") }
    if ($clampViolations -gt 0) { $failures.Add("clamp-violations") }
}

$verdict = "PASS"
$pendingReason = ""
if ($validIds -eq 0 -or $positionErrors.Count -eq 0) { $verdict = "PENDING"; $pendingReason = "no valid (role,sourceMillis,id) pairs: needs real remote samples" }
elseif ($failures.Count -gt 0) { $verdict = "FAIL" }
if ($verdict -eq "PENDING" -and $AllowPending) { $verdict = "PENDING" }

$analysis = [ordered]@{
    schema = 1
    variant = $Variant
    csv = $csvPath
    evidenceKind = "NATIVE_OBSERVED"
    reportOnly = $true
    verdict = $verdict
    pendingReason = $pendingReason
    sourceRole = $SourceRole
    observerRole = $ObserverRole
    samples = [ordered]@{ sourceRows = $sourceRows; observerRows = $observerRows; validIds = $validIds; invalidSamples = $invalidSamples; alignedFrames = $positionErrors.Count }
    metrics = [ordered]@{
        positionP95Px = $p95Position; positionMaxPx = $maxPosition; budgetP95Px = $p95Budget; budgetMaxPx = $maxBudget;
        directionP95Deg = $p95Direction; extrapolationP95Px = $p95Extrap;
        pullbackFrames = $pullbackFrames; extrapolationOutOfBoundsFrames = $extrapOutOfBounds; clampViolations = $clampViolations;
        netGaps = $netGaps; sourceStalls = $sourceStalls; sourceReverses = $sourceReverses; coalesced = $coalesced; clockAnomalies = $clockAnomalies;
        modeCounts = $modeCounts
    }
    thresholds = [ordered]@{ reportOnly = $true; extrapolationLimitMs = ($ExtrapolationLimit * 1000.0); positionBudgetFormula = "0.001*v + 0.0167*v*0.5 + 1.0"; positionP95 = "<= budgetP95"; positionMax = "<= 2*budgetMax"; directionP95Deg = $DirectionP95LimitDeg; pullbackFrames = 0; extrapolationOutOfBoundsFrames = 0; clampViolations = 0 }
    failures = @($failures)
    analyzedAtUtc = [DateTime]::UtcNow.ToString("o")
    inputSha256 = (Get-FileHash -LiteralPath $csvPath -Algorithm SHA256).Hash
}
$analysis | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Host ("HYBRID-ANALYSIS " + $verdict + " validIds=" + $validIds + " aligned=" + $positionErrors.Count + " out=" + $Out)
if ($verdict -eq "FAIL") { exit 1 }
exit 0
