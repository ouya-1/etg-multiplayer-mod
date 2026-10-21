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
    # #246 matching-variant 口径：-1=按 variant 自动（player-relay 1/2；enemy-ring 0/0），
    # 0/1/2 仅用于合成对/负控；非法值直接拒绝。
    [int]$SourceChannel = -1,
    [int]$ObserverChannel = -1,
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

# #246 matching-variant：默认按 variant 选通道（enemy-ring=world/world；player-relay=local/teammate）。
# -1=auto；0/1/2 显式覆盖仅用于合成对/负控，不改变默认 canonical 判据。
if ($SourceChannel -lt -1 -or $SourceChannel -gt 2) { throw "SourceChannel must be -1..2: $SourceChannel" }
if ($ObserverChannel -lt -1 -or $ObserverChannel -gt 2) { throw "ObserverChannel must be -1..2: $ObserverChannel" }
function Channel-Name([int]$value) {
    switch ($value) { 0 { return "world" } 1 { return "local" } 2 { return "teammate" } default { return [string]$value } }
}
$defaultSourceChannel = if ($Variant -eq "player-relay") { 1 } else { 0 }
$defaultObserverChannel = if ($Variant -eq "player-relay") { 2 } else { 0 }
$sourceChannelValue = if ($SourceChannel -ge 0) { $SourceChannel } else { $defaultSourceChannel }
$observerChannelValue = if ($ObserverChannel -ge 0) { $ObserverChannel } else { $defaultObserverChannel }
$sourceChannelName = Channel-Name $sourceChannelValue
$observerChannelName = Channel-Name $observerChannelValue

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
$normalizedTargetRows = 0
$targetSamplesInRange = 0
$sourceCandidateRows = 0
$observerCandidateRows = 0
$observerValidRows = 0
$sourceMissingMillisRows = 0
$observerMissingTimeRows = 0
$roleCounts = [ordered]@{}
$rawRoleRows = [ordered]@{}
$channelRows = [ordered]@{}
$channelCounts = [ordered]@{}
foreach ($r in @($expectedRoles)) { $roleCounts[$r] = 0; $rawRoleRows[$r] = 0; $channelRows[$r] = 0 }
$invalidSampleReasons = [ordered]@{}
$nanColumns = [ordered]@{}
$observedSourceOffsetSamples = [Collections.Generic.List[double]]::new()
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
    if ($rawRoleRows.Contains($role)) { $rawRoleRows[$role] = [int]$rawRoleRows[$role] + 1 }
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
    $channelValue = To-IntOrNull $row.channel
    $channelKey = $role + "/" + [string]$row.channel
    if (-not $channelCounts.Contains($channelKey)) { $channelCounts[$channelKey] = 0 }
    $channelCounts[$channelKey] = [int]$channelCounts[$channelKey] + 1
    $expectedChannel = if ($role -eq $SourceRole) { $sourceChannelValue } else { $observerChannelValue }
    if ($null -eq $channelValue -or $channelValue -ne $expectedChannel) { continue }
    if ($channelRows.Contains($role)) { $channelRows[$role] = [int]$channelRows[$role] + 1 }
    if ($role -eq $SourceRole) { $sourceCandidateRows++ } else { $observerCandidateRows++ }
    $item = [ordered]@{
        id = $idText; role = $role; sourceMillis = (To-Float $row.sourceMillis); sourceTick = (To-Float $row.sourceTick);
        receivedAt = (To-Float $row.receivedAt); targetDisplaySourceMs = (To-Float $row.targetDisplaySourceMs);
        px = (To-Float $row.px); py = (To-Float $row.py); pz = (To-Float $row.pz);
        vx = (To-Float $row.vx); vy = (To-Float $row.vy); angle = (To-Float $row.angle);
        mode = $mode; flags = $flags;
        netGap = $netGap; sourceStall = $sourceStall;
        sourceReverse = $sourceReverse; coalesced = $coalesced;
        clockAnomaly = $clockAnomaly; frame = (To-Float $row.frame); channel = $channelValue;
    }
    if ($role -eq $ObserverRole) {
        # #246 P1：目标展示时刻是 observer 本地显示轴，sourceMillis 是发包源轴；
        # 用同一行的到达时间还原该目标对应的源时刻：
        #   observedSourceMs = targetDisplaySourceMs - (receivedAt*1000 - sourceMillis)
        # 0/NaN 的旧行保留旧行为（target 原样），供 #259 既有合成对兼容。
        $item.observedSourceMs = [double]$item.targetDisplaySourceMs
        $item.normalizedTarget = $false
        $item.rowOffsetMs = [double]::NaN
        if ((-not [double]::IsNaN($item.receivedAt)) -and (-not [double]::IsNaN($item.sourceMillis)) -and ($item.receivedAt -gt 0.0) -and ($item.sourceMillis -gt 0.0)) {
            $item.rowOffsetMs = $item.receivedAt * 1000.0 - $item.sourceMillis
            $item.normalizedTarget = $true
            $normalizedTargetRows++
            $observedSourceOffsetSamples.Add($item.rowOffsetMs)
        }
    }
    if ($role -eq $SourceRole) {
        if ([double]::IsNaN($item.sourceMillis) -or $item.sourceMillis -le 0.0 -or [double]::IsNaN($item.px)) {
            $invalidSamples++
            if ([double]::IsNaN($item.sourceMillis) -or $item.sourceMillis -le 0.0) {
                $sourceMissingMillisRows++
                Add-InvalidReason "sourceMillis"
            }
            if ([double]::IsNaN($item.px)) { Add-InvalidReason "px" }
            continue
        }
        if (-not $sourceById.ContainsKey($idText)) { $sourceById[$idText] = [Collections.Generic.List[object]]::new() }
        $sourceById[$idText].Add($item)
    } else {
        if ([double]::IsNaN($item.targetDisplaySourceMs) -or $item.targetDisplaySourceMs -le 0.0 -or [double]::IsNaN($item.px)) {
            $invalidSamples++
            if ([double]::IsNaN($item.targetDisplaySourceMs) -or $item.targetDisplaySourceMs -le 0.0) {
                $observerMissingTimeRows++
                Add-InvalidReason "targetDisplaySourceMs"
            }
            if ([double]::IsNaN($item.px)) { Add-InvalidReason "px" }
            continue
        }
        if (-not $observeById.ContainsKey($idText)) { $observeById[$idText] = [Collections.Generic.List[object]]::new() }
        $observeById[$idText].Add($item)
        $observerValidRows++
    }
}

# 源端样本按 sourceMillis 升序；同一毫秒的 before/postfix 重复行保留最后一条，
# 避免同时间戳的不同位置污染方向差分/插值。
foreach ($key in @($sourceById.Keys)) {
    $sorted = [Collections.Generic.List[object]]::new()
    $seenSourceMillis = @{}
    foreach ($s in ($sourceById[$key] | Sort-Object { $_.sourceMillis })) {
        $msKey = [string]$s.sourceMillis
        if ($seenSourceMillis.ContainsKey($msKey)) {
            $sorted[[int]$seenSourceMillis[$msKey]] = $s
        } else {
            $seenSourceMillis[$msKey] = $sorted.Count
            $sorted.Add($s)
        }
    }
    $sourceById[$key] = $sorted
}

$positionErrors = [Collections.Generic.List[double]]::new()
$directionErrors = [Collections.Generic.List[double]]::new()
$budgets = [Collections.Generic.List[double]]::new()
$extrapErrors = [Collections.Generic.List[double]]::new()
$domainOffsetSamples = [Collections.Generic.List[double]]::new()
$pullbackFrames = 0; $extrapOutOfBounds = 0; $clampViolations = 0; $holdRows = 0; $prehistoryRows = 0

# #246 RF-2：产品用 seed-8 常数 offset（前 8 个不同 sourceMillis 的最小 age，取到后冻结）。
# CSV 侧按 receivedAt 升序取前 8 个不同 sourceMillis 的 observer 行，复刻该语义；
# 全部 observer 行的 rowOffsetMs 只做诊断分位，不参与评分。
$offsetRecords = [Collections.Generic.List[object]]::new()
foreach ($list in $observeById.Values) {
    foreach ($o in $list) {
        if (-not [double]::IsNaN($o.rowOffsetMs)) {
            $offsetRecords.Add([pscustomobject]@{ receivedAt = $o.receivedAt; sourceMillis = $o.sourceMillis; rowOffsetMs = $o.rowOffsetMs })
        }
    }
}
$offsetRecords = @($offsetRecords | Sort-Object receivedAt)
$seedRecords = [Collections.Generic.List[object]]::new()
$seenSource = @{}
foreach ($record in $offsetRecords) {
    $key = [string]$record.sourceMillis
    if ($seenSource.ContainsKey($key)) { continue }
    $seenSource[$key] = $true
    $seedRecords.Add($record)
    if ($seedRecords.Count -ge 8) { break }
}
$seedRows = $seedRecords.Count
$observerOffsetMs = [double]::NaN
if ($seedRows -gt 0) {
    $observerOffsetMs = ($seedRecords | ForEach-Object { $_.rowOffsetMs } | Measure-Object -Minimum).Minimum
}
$timeBase = if ($seedRows -gt 0) { "row-offset" } else { "legacy-target-direct" }
$offsetP1 = Percentile $observedSourceOffsetSamples.ToArray() 0.01
$offsetP50 = Percentile $observedSourceOffsetSamples.ToArray() 0.50
$offsetP99 = Percentile $observedSourceOffsetSamples.ToArray() 0.99
$offsetP95 = Percentile $observedSourceOffsetSamples.ToArray() 0.95
$offsetMax = if ($observedSourceOffsetSamples.Count -gt 0) { ($observedSourceOffsetSamples | Measure-Object -Maximum).Maximum } else { [double]::NaN }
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
    # 时基探针：只在无行级归一（旧 CSV）时用于区分 domain mismatch；有归一后 observedSourceMs 已同基。
    $probeCount = 0
    foreach ($probe in $observed) {
        if ($probeCount -ge 64) { break }
        $probeTarget = if ($timeBase -eq "row-offset") { [double]$probe.targetDisplaySourceMs - $observerOffsetMs } else { [double]$probe.targetDisplaySourceMs }
        $domainOffsetSamples.Add($probeTarget - [double]$source[0].sourceMillis)
        $probeCount++
    }
    $sourceIndex = 0
    $previousObserved = $null
    foreach ($obs in ($observed | Sort-Object { $_.observedSourceMs })) {
        $mode = $obs.mode
        $target = if ($timeBase -eq "row-offset") {
            [double]$obs.targetDisplaySourceMs - $observerOffsetMs
        } else {
            [double]$obs.targetDisplaySourceMs
        }
        $oldest = [double]$source[0].sourceMillis
        if ($target -lt $oldest) { $prehistoryRows++; continue }
        # momus N1：newest 用该 observer 行 observedSource 的因果 max（sourceMillis<=target），
        # 不用整段 CSV 全局 max；否则后续源样本会把 HOLD 行填成插值。
        while (($sourceIndex + 1) -lt $source.Count -and [double]$source[$sourceIndex + 1].sourceMillis -le $target) {
            $sourceIndex++
        }
        $newest = [double]$source[$sourceIndex].sourceMillis
        $globalNewest = [double]$source[$source.Count - 1].sourceMillis
        # RF-1：mode 是累计计数（driver:276-278），不能作为逐帧判据。按 forward 距离真实判定：
        # forward>120ms 用 SampleTarget 同公式算 newest+120ms 的夹紧参考位置；位置超出 budget 才计越界。
        $forwardMs = $target - $newest
        $hold = $forwardMs -gt ($ExtrapolationLimit * 1000.0)
        if ($hold) { $holdRows++; $forwardMs = $ExtrapolationLimit * 1000.0 }
        $targetSamplesInRange++
        $modeCounts[[string]$mode] = 1 + ([int]$modeCounts[[string]$mode])
        $netGaps += $obs.netGap; $sourceStalls += $obs.sourceStall; $sourceReverses += $obs.sourceReverse
        $coalesced += $obs.coalesced; $clockAnomalies += $obs.clockAnomaly
        $speed = [Math]::Sqrt(($obs.vx * $obs.vx) + ($obs.vy * $obs.vy))
        $budget = 0.001 * $speed + 0.0167 * $speed * 0.5 + 1.0
        $budgets.Add($budget)
        if ($hold -or $target -ge $globalNewest) {
            # HOLD/末段外推：用因果 last 两样本斜率（产品 Extrapolate），不用 CSV vx/vy。
            $last = $source[$sourceIndex]
            $previousSource = if ($sourceIndex -ge 1) { $source[$sourceIndex - 1] } else { $last }
            $span = [double]$last.sourceMillis - [double]$previousSource.sourceMillis
            $refX = [double]$last.px; $refY = [double]$last.py
            $refAngleDeg = [double]::NaN
            if ($span -gt 0.0001) {
                $fx = ([double]$last.px - [double]$previousSource.px) / $span
                $fy = ([double]$last.py - [double]$previousSource.py) / $span
                $refX = $last.px + $fx * $forwardMs; $refY = $last.py + $fy * $forwardMs
                if ((($fx * $fx) + ($fy * $fy)) -gt 0.0000000001) {
                    $refAngleDeg = [Math]::Atan2($fy, $fx) * 57.29577951308232
                }
            }
            $positionError = [Math]::Sqrt((($obs.px - $refX) * ($obs.px - $refX)) + (($obs.py - $refY) * ($obs.py - $refY)))
            $positionErrors.Add($positionError)
            if ($hold) {
                if ($positionError -gt $budget) { $extrapOutOfBounds++ }
            } else {
                $extrapErrors.Add($positionError)
            }
        } else {
            $before = $source[$sourceIndex]
            $after = $source[$sourceIndex + 1]
            $span = [double]$after.sourceMillis - [double]$before.sourceMillis
            $t = if ($span -gt 0.0001) { ($target - [double]$before.sourceMillis) / $span } else { 0.0 }
            $refX = [double]$before.px + ([double]$after.px - [double]$before.px) * $t
            $refY = [double]$before.py + ([double]$after.py - [double]$before.py) * $t
            $positionError = [Math]::Sqrt((($obs.px - $refX) * ($obs.px - $refX)) + (($obs.py - $refY) * ($obs.py - $refY)))
            $positionErrors.Add($positionError)
            $srcDx = [double]$after.px - [double]$before.px
            $srcDy = [double]$after.py - [double]$before.py
            $refAngleDeg = if ((($srcDx * $srcDx) + ($srcDy * $srcDy)) -gt 0.0000000001) {
                [Math]::Atan2($srcDy, $srcDx) * 57.29577951308232
            } else { [double]::NaN }
        }
        # #246 R2 test-only：方向改用位置差分（velocity 在 enemy-ring 大量为 0，旧 angle 不可用）。
        if ($null -ne $previousObserved) {
            $odx = [double]$obs.px - [double]$previousObserved.px
            $ody = [double]$obs.py - [double]$previousObserved.py
            if ([Math]::Sqrt(($odx * $odx) + ($ody * $ody)) -gt 0.0001) {
                $observerAngleDeg = [Math]::Atan2($ody, $odx) * 57.29577951308232
                if (-not [double]::IsNaN($refAngleDeg)) {
                    $directionErrors.Add((AngleErrorDeg $observerAngleDeg $refAngleDeg))
                }
            }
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
# #246 pending 优先级：role 缺失 → channel 不匹配 → 源毫秒缺失 → 观测 target 缺失 →
# id 不交 → legacy 域不匹配/无对齐。结构问题一律 PENDING，不写 FAIL。
if ([int]$roleCounts[$SourceRole] -eq 0) { $pendingReason = "source-role-rows-missing" }
elseif ([int]$roleCounts[$ObserverRole] -eq 0) { $pendingReason = "observer-role-rows-missing" }
elseif ([int]$channelRows[$SourceRole] -eq 0 -or [int]$channelRows[$ObserverRole] -eq 0) { $pendingReason = "matching-variant-channel-missing" }
elseif ($sourceRows -eq 0 -and $sourceCandidateRows -gt 0) { $pendingReason = "source-millis-missing" }
elseif ($observerValidRows -eq 0 -and $observerCandidateRows -gt 0) { $pendingReason = "target-display-missing" }
elseif ($validIds -eq 0) { $pendingReason = "no-matching-ids" }
elseif ($timeBase -eq "legacy-target-direct" -and -not [double]::IsNaN($medianDomainOffsetMs) -and [Math]::Abs($medianDomainOffsetMs) -gt $TimeBaseMedianOffsetLimitMs) {
    # 旧 CSV 没有 observer sourceMillis：target 是另一时钟域，不能按目标行做 HOLD 评分。
    $pendingReason = "target-domain-not-source-millis"
}

if ($pendingReason -eq "" -and $positionErrors.Count -eq 0) {
    if ($extrapOutOfBounds -eq 0) {
        $failures.Add("no-aligned-samples")
    }
}
if ($pendingReason -eq "" -and $extrapOutOfBounds -gt 0) {
    $failures.Add("extrapolation-out-of-bounds")
}
if ($pendingReason -eq "" -and $positionErrors.Count -gt 0) {
    if (-not [double]::IsNaN($p95Position) -and -not [double]::IsNaN($p95Budget) -and $p95Position -gt $p95Budget) { $failures.Add("position-p95-over-budget") }
    if (-not [double]::IsNaN($maxPosition) -and -not [double]::IsNaN($maxBudget) -and $maxPosition -gt ($maxBudget * $PositionBudgetMaxFactor)) { $failures.Add("position-max-over-2x-budget") }
    if (-not [double]::IsNaN($p95Direction) -and $p95Direction -gt $DirectionP95LimitDeg) { $failures.Add("direction-p95") }
    if ($pullbackFrames -gt 0) { $failures.Add("pullback-frames") }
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
$rawRoleRowsOut = [ordered]@{}
foreach ($r in @($rawRoleRows.Keys)) { $rawRoleRowsOut[$r] = [int]$rawRoleRows[$r] }
$channelRowsOut = [ordered]@{}
foreach ($r in @($channelRows.Keys)) { $channelRowsOut[$r] = [int]$channelRows[$r] }
$channelCountsOut = [ordered]@{}
foreach ($k in @($channelCounts.Keys)) { $channelCountsOut[$k] = [int]$channelCounts[$k] }
# channels.A/B × world/local/teammate（metis A6 的 receipt 形状；与 flat channelCounts 并存）。
$channelsOut = [ordered]@{}
foreach ($r in @("A","B")) {
    $channelsOut[$r] = [ordered]@{ world = 0; local = 0; teammate = 0 }
}
foreach ($k in @($channelCounts.Keys)) {
    $parts = ([string]$k).Split([char]47)
    if ($parts.Count -eq 2 -and $channelsOut.Contains($parts[0])) {
        $ch = To-IntOrNull $parts[1]
        if ($ch -eq 0) { $channelsOut[$parts[0]].world = [int]$channelCounts[$k] }
        elseif ($ch -eq 1) { $channelsOut[$parts[0]].local = [int]$channelCounts[$k] }
        elseif ($ch -eq 2) { $channelsOut[$parts[0]].teammate = [int]$channelCounts[$k] }
    }
}
$attribution = switch ($pendingReason) {
    "matching-variant-channel-missing" { "UNATTRIBUTED" }
    "source-millis-missing" { "UNATTRIBUTED" }
    "target-display-missing" { "UNATTRIBUTED" }
    default { if ($timeBase -eq "legacy-target-direct") { "LEGAL_PAIR_LEGACY" } else { "MATCHED_VARIANT" } }
}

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
    sourceChannel = $sourceChannelName
    observerChannel = $observerChannelName
    sourceChannelValue = $sourceChannelValue
    observerChannelValue = $observerChannelValue
    timeBase = $timeBase
    attribution = $attribution
    holdRows = $holdRows
    prehistoryRows = $prehistoryRows
    observerOffsetMs = $observerOffsetMs
    offsetSeedRows = $seedRows
    observedSourceOffsetMs = [ordered]@{ p1 = $offsetP1; p50 = $offsetP50; p95 = $offsetP95; p99 = $offsetP99; max = $offsetMax }
    roleCounts = $roleCountsOut
    rawRoleRows = $rawRoleRowsOut
    channelRows = $channelRowsOut
    channelCounts = $channelCountsOut
    channels = $channelsOut
    samples = [ordered]@{ sourceRows = $sourceRows; observerRows = $observerRows; validIds = $validIds; invalidSamples = $invalidSamples; alignedFrames = $positionErrors.Count; roleRowsSeen = $expectedRoleRows; normalizedTargetRows = $normalizedTargetRows; targetSamplesInRange = $targetSamplesInRange }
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
