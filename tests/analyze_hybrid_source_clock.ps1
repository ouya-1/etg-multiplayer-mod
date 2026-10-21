#requires -Version 7.0
# 退出码契约（#259 C4，正式）：PASS=0、FAIL=1、INVALID_INPUT=2、PENDING=3。
# -AllowPending 只把 PENDING 降为 0（pendingReason 保留）；缺列等输入损坏不因 -AllowPending 变绿。
# -Csv 契约（#259 C3，正式）：每个 peer 一份 CSV，复算必须合并输入；单文件向后兼容。
# F2：pwsh -File 下逗号不会拆成多个参数，本脚本对每个元素再按逗号自拆。
param(
    [Parameter(Mandatory)][string[]]$Csv,
    [string]$Out,
    [ValidateSet("player-relay","enemy-ring")][string]$Variant = "player-relay",
    [ValidateSet("A","B")][string]$SourceRole = "",
    [ValidateSet("A","B")][string]$ObserverRole = "",
    [switch]$AllowPending
)
$ErrorActionPreference = "Stop"

$csvPaths = @()
foreach ($one in @($Csv)) {
    foreach ($piece in ([string]$one).Split([char]44)) {
        $trimmed = $piece.Trim()
        if ($trimmed -eq "") { continue }
        $csvPaths += $trimmed
    }
}
$resolved = @()
foreach ($p in $csvPaths) {
    $full = [IO.Path]::GetFullPath($p)
    if (-not (Test-Path -LiteralPath $full)) { throw "CSV not found: $full" }
    $resolved += $full
}
if ($resolved.Count -eq 0) { throw "CSV not found: no input paths" }
if (-not $Out) { $Out = Join-Path (Split-Path -Parent $resolved[0]) "analysis.json" }
$Out = [IO.Path]::GetFullPath($Out)

# 证据报告口径（plan §A，reportOnly=true，非关闭条件）：只在本分析器内标注，不写回产品。
$ExtrapolationLimit = 0.120
$DirectionP95LimitDeg = 3.0
$PositionBudgetMaxFactor = 2.0
$ArrayBudgetFactor = 2.0
# 时基不匹配判定门限（仅用于选 pendingReason，不改判据）：|中位(target-source)| 超过该值即视为不同基。
$TimeBaseMedianOffsetLimitMs = 1000.0

if (-not $SourceRole) { $SourceRole = if ($Variant -eq "player-relay") { "B" } else { "A" } }
if (-not $ObserverRole) { $ObserverRole = if ($Variant -eq "player-relay") { "A" } else { "B" } }
$expectedRoles = @($SourceRole, $ObserverRole)

# C3 多文件契约：逐文件校验表头一致后按顺序拼接；inputs[] 记每份 path/bytes/sha256。
$inputs = @()
$csvBytes = [long]0
$allRows = [Collections.Generic.List[object]]::new()
$headerColumns = $null
foreach ($csvPath in $resolved) {
    $fileRows = @(Import-Csv -LiteralPath $csvPath)
    $fileInfo = [IO.FileInfo]::new($csvPath)
    $inputs += [ordered]@{ path = $csvPath; bytes = $fileInfo.Length; sha256 = (Get-FileHash -LiteralPath $csvPath -Algorithm SHA256).Hash }
    $csvBytes += $fileInfo.Length
    if ($fileRows.Count -eq 0) { continue }
    $cols = @($fileRows[0].PSObject.Properties.Name)
    if ($null -eq $headerColumns) { $headerColumns = $cols }
    elseif (($cols -join ",") -ne ($headerColumns -join ",")) { throw "CSV header mismatch: $csvPath" }
    foreach ($r in $fileRows) { $allRows.Add($r) }
}
$rows = $allRows.ToArray()

$required = @("role","channel","id","sourceMillis","sourceTick","receivedAt","queueDelayMs",
    "targetDisplaySourceMs","mode","errCorrectionPx","errExtrapPx","budgetPx","px","py","pz",
    "vx","vy","angle","scaleX","scaleY","flags","netGap","sourceStall","sourceReverse",
    "coalesced","clockAnomaly")
$columns = if ($null -eq $headerColumns) { @() } else { @($headerColumns) }
$missingColumns = @($required | Where-Object { $_ -notin $columns })

function Write-Analysis([object]$Analysis, [string]$Verdict, [string]$Detail) {
    $Analysis | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
    Write-Host ("HYBRID-ANALYSIS " + $Verdict + " " + $Detail + " out=" + $Out)
}

if ($rows.Count -eq 0) {
    $empty = [ordered]@{ schema = 1; variant = $Variant; csv = @($resolved); inputs = @($inputs); csvBytes = $csvBytes;
        evidenceKind = "NATIVE_OBSERVED"; reportOnly = $true; verdict = "PENDING"; pendingReason = "empty-csv";
        expectedRoles = @($expectedRoles); sourceRole = $SourceRole; observerRole = $ObserverRole;
        samples = [ordered]@{ sourceRows = 0; observerRows = 0; validIds = 0; invalidSamples = 0; alignedFrames = 0 };
        metrics = @{}; thresholds = @{}; failures = @(); analyzedAtUtc = [DateTime]::UtcNow.ToString("o") }
    Write-Analysis $empty "PENDING" ("empty-csv bytes=" + $csvBytes + " expectedRoles=" + ($expectedRoles -join "+"))
    if ($AllowPending) { exit 0 }
    exit 3
}
if ($missingColumns.Count -gt 0) {
    $invalid = [ordered]@{ schema = 1; variant = $Variant; csv = @($resolved); inputs = @($inputs); csvBytes = $csvBytes;
        evidenceKind = "NATIVE_OBSERVED"; reportOnly = $true; verdict = "INVALID_INPUT"; invalidReason = "missing-columns";
        missingColumns = @($missingColumns); requiredColumns = @($required); expectedRoles = @($expectedRoles);
        samples = [ordered]@{ sourceRows = 0; observerRows = 0; validIds = 0; invalidSamples = $rows.Count; alignedFrames = 0 };
        failures = @(); analyzedAtUtc = [DateTime]::UtcNow.ToString("o") }
    Write-Analysis $invalid "INVALID_INPUT" ("missing-columns=" + ($missingColumns -join ","))
    exit 2
}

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
$expectedRoleRows = 0
$roleCounts = [ordered]@{}
foreach ($r in @($expectedRoles)) { $roleCounts[$r] = 0 }
$invalidSampleReasons = [ordered]@{}
$nanColumns = [ordered]@{}
foreach ($c in @("errCorrectionPx","errExtrapPx")) { $nanColumns[$c] = 0 }
function Add-InvalidReason([string]$name) {
    if (-not $invalidSampleReasons.Contains($name)) { $invalidSampleReasons[$name] = 0 }
    $invalidSampleReasons[$name] = [int]$invalidSampleReasons[$name] + 1
}
foreach ($row in $rows) {
    $role = [string]$row.role
    $idText = [string]$row.id
    if ($role -ne $SourceRole -and $role -ne $ObserverRole) { continue }
    $expectedRoleRows++
    foreach ($c in @("errCorrectionPx","errExtrapPx")) {
        if ([double]::IsNaN((To-Float $row.$c))) { $nanColumns[$c] = [int]$nanColumns[$c] + 1 }
    }
    if ($idText -eq "" -or $idText -eq "0") { $invalidSamples++; Add-InvalidReason "id"; continue }
    # NaN/Inf 行（含整型列的 "NaN"/越界值/截断尾行的空字段）按 invalidSamples 计，不做 [int] 强转。
    $mode = To-IntOrNull $row.mode; $flags = To-IntOrNull $row.flags
    $netGap = To-IntOrNull $row.netGap; $sourceStall = To-IntOrNull $row.sourceStall
    $sourceReverse = To-IntOrNull $row.sourceReverse; $coalesced = To-IntOrNull $row.coalesced
    $clockAnomaly = To-IntOrNull $row.clockAnomaly
    $badInt = $false
    foreach ($pair in @(@("mode",$mode),@("flags",$flags),@("netGap",$netGap),@("sourceStall",$sourceStall),
            @("sourceReverse",$sourceReverse),@("coalesced",$coalesced),@("clockAnomaly",$clockAnomaly))) {
        if ($null -eq $pair[1]) { Add-InvalidReason ([string]$pair[0]); $badInt = $true }
    }
    if ($badInt) { $invalidSamples++; continue }
    if ($roleCounts.Contains($role)) { $roleCounts[$role] = [int]$roleCounts[$role] + 1 }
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
        if ([double]::IsNaN($item.sourceMillis) -or [double]::IsNaN($item.px)) {
            $invalidSamples++
            if ([double]::IsNaN($item.sourceMillis)) { Add-InvalidReason "sourceMillis" }
            if ([double]::IsNaN($item.px)) { Add-InvalidReason "px" }
            continue
        }
        if (-not $sourceById.ContainsKey($idText)) { $sourceById[$idText] = [Collections.Generic.List[object]]::new() }
        $sourceById[$idText].Add($item)
    } else {
        if ([double]::IsNaN($item.targetDisplaySourceMs) -or [double]::IsNaN($item.px)) {
            $invalidSamples++
            if ([double]::IsNaN($item.targetDisplaySourceMs)) { Add-InvalidReason "targetDisplaySourceMs" }
            if ([double]::IsNaN($item.px)) { Add-InvalidReason "px" }
            continue
        }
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
$domainOffsetSamples = [Collections.Generic.List[double]]::new()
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
    # 时基探针：只用于选 pendingReason（targetDisplaySourceMs 与 sourceMillis 是否同基），不参与判据。
    $probeCount = 0
    foreach ($probe in $observed) {
        if ($probeCount -ge 64) { break }
        $domainOffsetSamples.Add([double]$probe.targetDisplaySourceMs - [double]$source[0].sourceMillis)
        $probeCount++
    }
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
            $positionError = [Math]::Sqrt((($obs.px - $refX) * ($obs.px - $refX)) + (($obs.py - $refY) * ($obs.py - $refY)))
            $extrapErrors.Add($positionError)
            $positionErrors.Add($positionError)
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
            $positionError = [Math]::Sqrt((($obs.px - $refX) * ($obs.px - $refX)) + (($obs.py - $refY) * ($obs.py - $refY)))
            $positionErrors.Add($positionError)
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

$medianDomainOffsetMs = [double]::NaN
if ($domainOffsetSamples.Count -gt 0) {
    $sortedOffsets = [double[]]($domainOffsetSamples | Sort-Object)
    $middle = [int][Math]::Floor($sortedOffsets.Length / 2)
    if ($sortedOffsets.Length % 2 -eq 1) { $medianDomainOffsetMs = $sortedOffsets[$middle] }
    else { $medianDomainOffsetMs = ($sortedOffsets[$middle - 1] + $sortedOffsets[$middle]) / 2.0 }
}

$p95Position = Percentile $positionErrors.ToArray() 0.95
$maxPosition = if ($positionErrors.Count -gt 0) { ($positionErrors | Measure-Object -Maximum).Maximum } else { [double]::NaN }
$p95Budget = Percentile $budgets.ToArray() 0.95
$maxBudget = if ($budgets.Count -gt 0) { ($budgets | Measure-Object -Maximum).Maximum } else { [double]::NaN }
$p95Direction = Percentile $directionErrors.ToArray() 0.95
$p95Extrap = Percentile $extrapErrors.ToArray() 0.95

$failures = [Collections.Generic.List[string]]::new()
$pendingReason = ""
if ([int]$roleCounts[$SourceRole] -eq 0) { $pendingReason = "source-role-rows-missing" }
elseif ([int]$roleCounts[$ObserverRole] -eq 0) { $pendingReason = "observer-role-rows-missing" }
elseif ($validIds -eq 0) { $pendingReason = "no-matching-ids" }

if ($pendingReason -eq "" -and $positionErrors.Count -eq 0) {
    if (-not [double]::IsNaN($medianDomainOffsetMs) -and [Math]::Abs($medianDomainOffsetMs) -gt $TimeBaseMedianOffsetLimitMs) {
        $pendingReason = "target-domain-not-source-millis"
    } else {
        $failures.Add("no-aligned-samples")
    }
}
if ($pendingReason -eq "" -and $positionErrors.Count -gt 0) {
    if (-not [double]::IsNaN($p95Position) -and -not [double]::IsNaN($p95Budget) -and $p95Position -gt $p95Budget) { $failures.Add("position-p95-over-budget") }
    if (-not [double]::IsNaN($maxPosition) -and -not [double]::IsNaN($maxBudget) -and $maxPosition -gt ($maxBudget * $PositionBudgetMaxFactor)) { $failures.Add("position-max-over-2x-budget") }
    if (-not [double]::IsNaN($p95Direction) -and $p95Direction -gt $DirectionP95LimitDeg) { $failures.Add("direction-p95") }
    if ($pullbackFrames -gt 0) { $failures.Add("pullback-frames") }
    if ($extrapOutOfBounds -gt 0) { $failures.Add("extrapolation-out-of-bounds") }
    if ($clampViolations -gt 0) { $failures.Add("clamp-violations") }
}

$verdict = "PASS"
if ($pendingReason -ne "") { $verdict = "PENDING" }
elseif ($failures.Count -gt 0) { $verdict = "FAIL" }

$roleRowTotal = $expectedRoleRows
$unavailableColumns = @()
foreach ($c in @("errCorrectionPx","errExtrapPx")) {
    if ($roleRowTotal -gt 0 -and [int]$nanColumns[$c] -eq $roleRowTotal) { $unavailableColumns += $c }
}
$roleCountsOut = [ordered]@{}
foreach ($r in @($roleCounts.Keys)) { $roleCountsOut[$r] = [int]$roleCounts[$r] }

$analysis = [ordered]@{
    schema = 1
    variant = $Variant
    csv = if ($resolved.Count -eq 1) { $resolved[0] } else { @($resolved) }
    inputs = @($inputs)
    csvBytes = $csvBytes
    evidenceKind = "NATIVE_OBSERVED"
    reportOnly = $true
    verdict = $verdict
    pendingReason = $pendingReason
    expectedRoles = @($expectedRoles)
    sourceRole = $SourceRole
    observerRole = $ObserverRole
    roleCounts = $roleCountsOut
    samples = [ordered]@{ sourceRows = $sourceRows; observerRows = $observerRows; validIds = $validIds; invalidSamples = $invalidSamples; alignedFrames = $positionErrors.Count; roleRowsSeen = $expectedRoleRows }
    invalidSampleReasons = $invalidSampleReasons
    nanColumns = $nanColumns
    unavailableColumns = @($unavailableColumns)
    medianDomainOffsetMs = $medianDomainOffsetMs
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
}
if ($resolved.Count -eq 1) { $analysis["inputSha256"] = $inputs[0].sha256 }

Write-Analysis $analysis $verdict ("roleCounts=" + ($expectedRoles | ForEach-Object { $_ + ":" + [int]$roleCountsOut[$_] }) -join ",")
switch ($verdict) {
    "PASS" { exit 0 }
    "FAIL" { exit 1 }
    "PENDING" { if ($AllowPending) { exit 0 } else { exit 3 } }
    default { exit 2 }
}
