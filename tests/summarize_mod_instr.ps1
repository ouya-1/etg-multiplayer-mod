param(
    [Parameter(Mandatory)][string]$Run,
    [string]$Role = 'B'
)
# tests/summarize_mod_instr.ps1
# #302 Phase 0 分析器（只报相关，不判产品）。口径：PLAN-MOD-INSTR-PHASE0.md §3.3/§7.2/§7.3。
# 读 <Run>/<Role>/{mod-instr-frames.tsv,mod-instr-status.json,frame-times.tsv,player.log}，
# 写 <Run>/mod-instr-summary.json；缺输入记 UNCOVERED(capture-missing)，schema 损坏记 INVALID。
# 不产生 PASS/FAIL 产品判词；productAcceptance 恒 false。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$invariant = [Globalization.CultureInfo]::InvariantCulture
$tab = [string][char]9
$expectedFrameHeader = @('frame','seconds','gameplaySeconds','role','segment','instrOn','sampled',
    'sendCalls','sendSelfUs','trySendCalls','trySendSelfUs','recvCalls','recvSelfUs',
    'nestedSendInRecvUs','offThreadCalls','skippedCalls','boundary')

function Get-Sha256([string]$Path) {
    if ($Path -and (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    }
    return $null
}
function ConvertTo-Double([string]$Text) {
    if ([string]::IsNullOrEmpty($Text)) { return $null }
    $parsed = 0.0
    if ([double]::TryParse($Text, [Globalization.NumberStyles]::Float, $invariant, [ref]$parsed)) { return $parsed }
    return $null
}
function ConvertTo-Int([string]$Text) {
    if ([string]::IsNullOrEmpty($Text)) { return $null }
    $parsed = 0
    if ([int]::TryParse($Text, [Globalization.NumberStyles]::Integer, $invariant, [ref]$parsed)) { return $parsed }
    return $null
}
function Round3([object]$Value) {
    if ($null -eq $Value) { return $null }
    return [Math]::Round([double]$Value, 3)
}
function Get-SortedDoubles([object]$Values) {
    $list = [Collections.Generic.List[double]]::new()
    foreach ($value in @($Values)) {
        if ($null -ne $value) { $list.Add([double]$value) }
    }
    $array = $list.ToArray()
    [Array]::Sort($array)
    return $array
}
function Get-Percentile([double[]]$Sorted, [double]$Percent) {
    if ($null -eq $Sorted -or $Sorted.Count -eq 0) { return $null }
    $rank = [int][Math]::Ceiling($Percent / 100.0 * $Sorted.Count)
    if ($rank -lt 1) { $rank = 1 }
    if ($rank -gt $Sorted.Count) { $rank = $Sorted.Count }
    return [double]$Sorted[$rank - 1]
}
function Get-Median([double[]]$Sorted) {
    if ($null -eq $Sorted -or $Sorted.Count -eq 0) { return $null }
    $middle = [int][Math]::Floor($Sorted.Count / 2)
    if (($Sorted.Count % 2) -eq 1) { return [double]$Sorted[$middle] }
    return ([double]$Sorted[$middle - 1] + [double]$Sorted[$middle]) / 2.0
}
function Get-Stats([object]$Values) {
    $sorted = Get-SortedDoubles $Values
    if ($sorted.Count -eq 0) {
        return [ordered]@{ p50 = $null; p95 = $null; p99 = $null; max = $null; frames = 0 }
    }
    return [ordered]@{
        p50 = Round3 (Get-Percentile $sorted 50)
        p95 = Round3 (Get-Percentile $sorted 95)
        p99 = Round3 (Get-Percentile $sorted 99)
        max = Round3 $sorted[$sorted.Count - 1]
        frames = $sorted.Count
    }
}

$runPath = [IO.Path]::GetFullPath($Run)
if (-not (Test-Path -LiteralPath $runPath -PathType Container)) { throw "Run directory missing: $runPath" }
$roleDir = Join-Path $runPath $Role
if (-not (Test-Path -LiteralPath $roleDir -PathType Container)) {
    if (Test-Path -LiteralPath (Join-Path $runPath 'mod-instr-frames.tsv') -PathType Leaf) { $roleDir = $runPath }
}
$statusPath = Join-Path $roleDir 'mod-instr-status.json'
$framesInstrPath = Join-Path $roleDir 'mod-instr-frames.tsv'
$frameTimesPath = Join-Path $roleDir 'frame-times.tsv'
$playerLogPath = Join-Path $roleDir 'player.log'
if (-not (Test-Path -LiteralPath $playerLogPath -PathType Leaf)) {
    $playerLogPath = Join-Path $roleDir 'realplay.log'
}

$invalidReasons = [Collections.Generic.List[string]]::new()
$status = $null
$statusInvalid = $false
if (Test-Path -LiteralPath $statusPath -PathType Leaf) {
    try { $status = Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json }
    catch { $statusInvalid = $true; $invalidReasons.Add('status-json-invalid') }
}
$frameTimesMissing = -not (Test-Path -LiteralPath $frameTimesPath -PathType Leaf)
$framesInstrMissing = -not (Test-Path -LiteralPath $framesInstrPath -PathType Leaf)

# ---- frame-times.tsv ----
$ftRows = [Collections.Generic.List[object]]::new()
$ftInvalid = $false
if (-not $frameTimesMissing) {
    $lines = [IO.File]::ReadAllLines($frameTimesPath)
    if ($lines.Count -lt 1) { $ftInvalid = $true; $invalidReasons.Add('frame-times-empty') }
    else {
        $header = $lines[0] -split $tab
        $map = @{}
        for ($i = 0; $i -lt $header.Count; $i++) { $map[$header[$i]] = $i }
        foreach ($required in @('seconds','deltaMs','frame','loading','heapBytes')) {
            if (-not $map.ContainsKey($required)) { $ftInvalid = $true; $invalidReasons.Add("frame-times-header-missing:$required") }
        }
        if (-not $ftInvalid) {
            $maxIndex = [Math]::Max([Math]::Max($map['seconds'], $map['deltaMs']), [Math]::Max($map['frame'], $map['heapBytes']))
            for ($i = 1; $i -lt $lines.Count; $i++) {
                if ([string]::IsNullOrWhiteSpace($lines[$i])) { continue }
                $columns = $lines[$i] -split $tab
                if ($columns.Count -le $maxIndex) {
                    $ftInvalid = $true; $invalidReasons.Add("frame-times-row-columns:$i"); continue
                }
                $loadingText = $columns[$map['loading']]
                $row = [pscustomobject]@{
                    frame = ConvertTo-Int $columns[$map['frame']]
                    seconds = ConvertTo-Double $columns[$map['seconds']]
                    deltaMs = ConvertTo-Double $columns[$map['deltaMs']]
                    loading = ($loadingText -eq 'True' -or $loadingText -eq 'true' -or $loadingText -eq '1')
                    heapBytes = ConvertTo-Double $columns[$map['heapBytes']]
                }
                if ($null -eq $row.frame -or $null -eq $row.seconds -or $null -eq $row.deltaMs) {
                    $ftInvalid = $true; $invalidReasons.Add("frame-times-row-values:$i"); continue
                }
                $ftRows.Add($row)
            }
        }
    }
}
$ftByFrame = @{}
foreach ($row in $ftRows) { if (-not $ftByFrame.ContainsKey($row.frame)) { $ftByFrame[$row.frame] = $row } }

# ---- mod-instr-frames.tsv ----
$miRows = [Collections.Generic.List[object]]::new()
$miMissing = $framesInstrMissing
$miHeaderValid = $false
if (-not $framesInstrMissing) {
    $lines = [IO.File]::ReadAllLines($framesInstrPath)
    if ($lines.Count -lt 1) { $miMissing = $true; $invalidReasons.Add('mod-instr-frames-empty') }
    else {
        $header = $lines[0] -split $tab
        $headerOk = $header.Count -eq 17
        if ($headerOk) {
            for ($i = 0; $i -lt 17; $i++) {
                if ($header[$i] -cne $expectedFrameHeader[$i]) { $headerOk = $false; break }
            }
        }
        if (-not $headerOk) {
            $invalidReasons.Add('mod-instr-frames-header-mismatch')
            $miMissing = $true
        } else {
            $miHeaderValid = $true
            for ($i = 1; $i -lt $lines.Count; $i++) {
                if ([string]::IsNullOrWhiteSpace($lines[$i])) { continue }
                $columns = $lines[$i] -split $tab
                if ($columns.Count -ne 17) { $invalidReasons.Add("mod-instr-frames-row-columns:$i"); continue }
                $row = [pscustomobject]@{
                    frame = ConvertTo-Int $columns[0]
                    seconds = ConvertTo-Double $columns[1]
                    gameplaySeconds = ConvertTo-Double $columns[2]
                    segment = ConvertTo-Int $columns[4]
                    instrOn = (ConvertTo-Int $columns[5]) -eq 1
                    sampled = (ConvertTo-Int $columns[6]) -eq 1
                    sendCalls = ConvertTo-Int $columns[7]
                    sendSelfUs = ConvertTo-Double $columns[8]
                    trySendCalls = ConvertTo-Int $columns[9]
                    trySendSelfUs = ConvertTo-Double $columns[10]
                    recvCalls = ConvertTo-Int $columns[11]
                    recvSelfUs = ConvertTo-Double $columns[12]
                    nestedSendInRecvUs = ConvertTo-Double $columns[13]
                    offThreadCalls = ConvertTo-Int $columns[14]
                    skippedCalls = ConvertTo-Int $columns[15]
                    boundary = (ConvertTo-Int $columns[16]) -eq 1
                }
                if ($null -eq $row.frame -or $null -eq $row.seconds -or $null -eq $row.sendSelfUs) {
                    $invalidReasons.Add("mod-instr-frames-row-values:$i"); continue
                }
                $miRows.Add($row)
            }
        }
    }
}
if ($miRows.Count -eq 0 -and -not $framesInstrMissing -and -not $miMissing) { $miMissing = $true }

$join = [Collections.Generic.List[object]]::new()
$unjoined = 0
foreach ($mi in $miRows) {
    $ft = $null
    if ($ftByFrame.ContainsKey($mi.frame)) { $ft = $ftByFrame[$mi.frame] }
    if ($null -eq $ft) { $unjoined++; continue }
    $join.Add([pscustomobject]@{ mi = $mi; ft = $ft; boundary = $mi.boundary; instrOn = $mi.instrOn })
}
# 段边界 ±1 帧：boundary=1 或与前后帧 instrOn 不同（按 frame 排序）。
$ordered = @($join | Sort-Object { $_.mi.frame })
# 第一遍：boundary=1 或 instrOn 相邻变化。
for ($i = 0; $i -lt $ordered.Count; $i++) {
    $here = $ordered[$i]
    $near = $here.boundary
    if ($i -gt 0 -and $ordered[$i - 1].instrOn -ne $here.instrOn) { $near = $true }
    if ($i -lt $ordered.Count - 1 -and $ordered[$i + 1].instrOn -ne $here.instrOn) { $near = $true }
    $here.boundary = $near
}
# 第二遍：边界 ±1 帧（基于第一遍快照，避免逐帧级联）。
$rawBoundary = @($ordered | ForEach-Object { $_.boundary })
for ($i = 0; $i -lt $ordered.Count; $i++) {
    $near = $rawBoundary[$i]
    if ($i -gt 0 -and $rawBoundary[$i - 1]) { $near = $true }
    if ($i -lt $ordered.Count - 1 -and $rawBoundary[$i + 1]) { $near = $true }
    $ordered[$i].boundary = $near
}

$excludedLoading = 0
$excludedBoundary = 0
$excludedNonPositive = 0
$allDeltas = [Collections.Generic.List[double]]::new()
$eligible = [Collections.Generic.List[object]]::new()
foreach ($row in $ftRows) {
    if ($row.deltaMs -le 0) { $excludedNonPositive++; continue }
    $allDeltas.Add([double]$row.deltaMs)
}
foreach ($row in $ordered) {
    if ($row.ft.deltaMs -le 0) { continue }
    if ($row.ft.loading) { $excludedLoading++; continue }
    if ($row.boundary) { $excludedBoundary++; continue }
    $eligible.Add($row)
}
$offDeltas = @($eligible | Where-Object { -not $_.instrOn } | ForEach-Object { [double]$_.ft.deltaMs })
$onDeltas = @($eligible | Where-Object { $_.instrOn } | ForEach-Object { [double]$_.ft.deltaMs })
$allStats = Get-Stats $allDeltas
$offStats = Get-Stats $offDeltas
$onStats = Get-Stats $onDeltas

# ---- A/B ----
$segments = @()
$onSegments = 0
$offSegments = 0
$samplingRate = 1.0
if ($null -ne $status) {
    if ($null -ne $status.segments) { $segments = @($status.segments) }
    $onSegments = @($segments | Where-Object { $_.state -eq 'on' }).Count
    $offSegments = @($segments | Where-Object { $_.state -eq 'off' }).Count
    if ($null -ne $status.env -and $null -ne $status.env.samplingRate) { $samplingRate = [double]$status.env.samplingRate }
}
$abVerdict = 'UNCOVERED'
$abReason = $null
$deltaP95 = $null
$deltaP99 = $null
if ($miMissing -or $frameTimesMissing) {
    $abVerdict = 'UNCOVERED(capture-missing)'; $abReason = 'capture-missing'
} elseif ($null -eq $status) {
    $abVerdict = 'UNCOVERED(capture-missing)'; $abReason = 'status-missing'
} elseif ($onSegments -lt 2 -or $offSegments -lt 2) {
    $abVerdict = 'UNCOVERED(insufficient-segments)'; $abReason = 'insufficient-segments'
} elseif ($onStats.frames -eq 0) {
    $abVerdict = 'UNCOVERED(no-on-frames)'; $abReason = 'no-on-frames'
} elseif ($offStats.frames -eq 0) {
    $abVerdict = 'UNCOVERED(insufficient-segments)'; $abReason = 'no-off-frames'
} elseif ($offStats.p95 -gt 0) {
    $deltaP95 = [Math]::Round((($onStats.p95 - $offStats.p95) / $offStats.p95) * 100.0, 3)
    $deltaP99 = [Math]::Round((($onStats.p99 - $offStats.p99) / $offStats.p99) * 100.0, 3)
    if ([Math]::Abs($deltaP95) -le 2.0 -and [Math]::Abs($deltaP99) -le 2.0) { $abVerdict = 'ACCEPTABLE' }
    else { $abVerdict = 'OVER_BUDGET' }
}
$ab = [ordered]@{
    deltaP95Pct = $deltaP95
    deltaP99Pct = $deltaP99
    thresholdPct = 2.0
    verdict = $abVerdict
    reason = $abReason
    samplingRate = $samplingRate
    downsampled = ($samplingRate -lt 0.999)
    onSegments = $onSegments
    offSegments = $offSegments
}

# ---- netMs ----
$onSampled = @($eligible | Where-Object { $_.instrOn -and $_.mi.sampled })
$netRows = @($onSampled | ForEach-Object {
    $send = if ($null -ne $_.mi.sendSelfUs) { [double]$_.mi.sendSelfUs } else { 0.0 }
    $trySend = if ($null -ne $_.mi.trySendSelfUs) { [double]$_.mi.trySendSelfUs } else { 0.0 }
    $recv = if ($null -ne $_.mi.recvSelfUs) { [double]$_.mi.recvSelfUs } else { 0.0 }
    [pscustomobject]@{
        row = $_
        send = $send
        trySend = $trySend
        recv = $recv
        total = $send + $trySend + $recv
        calls = [int]$_.mi.sendCalls + [int]$_.mi.trySendCalls + [int]$_.mi.recvCalls
        deltaMs = [double]$_.ft.deltaMs
    }
})
function Get-UsBucket([object[]]$Rows, [string]$Field, [string]$CallsField) {
    $sumUs = 0.0
    $calls = 0
    foreach ($row in $Rows) {
        $sumUs += [double]$row.$Field
        $calls += [int]$row.row.mi.$CallsField
    }
    $stats = Get-Stats @($Rows | ForEach-Object { [double]$_.$Field })
    return [ordered]@{
        calls = $calls; p50Us = $stats.p50; p95Us = $stats.p95; p99Us = $stats.p99
        maxUs = $stats.max; sumUs = Round3 $sumUs
    }
}
$sendBucket = Get-UsBucket $netRows 'send' 'sendCalls'
$tryBucket = Get-UsBucket $netRows 'trySend' 'trySendCalls'
$recvBucket = Get-UsBucket $netRows 'recv' 'recvCalls'
$totalSelfUs = 0.0
foreach ($row in $netRows) { $totalSelfUs += $row.total }
$callsPerFrame = 0.0
if ($netRows.Count -gt 0) {
    $callSum = 0
    foreach ($row in $netRows) { $callSum += $row.calls }
    $callsPerFrame = [Math]::Round($callSum / [double]$netRows.Count, 3)
}
$longRows50 = @($eligible | Where-Object { $_.instrOn -and $_.ft.deltaMs -gt 50.0 })
$longRows100 = @($eligible | Where-Object { $_.instrOn -and $_.ft.deltaMs -gt 100.0 })
function Get-NetGroup([object[]]$Rows, [object[]]$AllNetRows) {
    $frames = $Rows.Count
    $byFrame = @{}
    foreach ($row in $Rows) { $byFrame[[int]$row.mi.frame] = $true }
    $net = @($AllNetRows | Where-Object { $byFrame.ContainsKey([int]$_.row.mi.frame) })
    $netValues = @($net | ForEach-Object { [double]$_.total })
    $share = @($net | ForEach-Object { if ($_.deltaMs -gt 0) { ([double]$_.total / $_.deltaMs) * 100.0 } })
    $netStats = Get-Stats $netValues
    $shareStats = Get-Stats $share
    return [ordered]@{
        frames = $frames
        netP95Us = $netStats.p95
        sharePctP50 = $shareStats.p50
        sharePctP95 = $shareStats.p95
    }
}
$longFrames50 = Get-NetGroup $longRows50 $netRows
$nonLongRows50 = @($eligible | Where-Object { $_.instrOn -and $_.ft.deltaMs -le 50.0 })
$nonLongFrames50 = Get-NetGroup $nonLongRows50 $netRows
$longFrames100 = Get-NetGroup $longRows100 $netRows
$nonLongRows100 = @($eligible | Where-Object { $_.instrOn -and $_.ft.deltaMs -le 100.0 })
$nonLongFrames100 = Get-NetGroup $nonLongRows100 $netRows
$netVerdict = 'UNCOVERED'
$netReason = $null
if ($miMissing -or $frameTimesMissing) { $netVerdict = 'UNCOVERED(capture-missing)'; $netReason = 'capture-missing' }
elseif ($netRows.Count -eq 0) { $netVerdict = 'UNCOVERED(no-on-frames)'; $netReason = 'no-on-frames' }
elseif ($longRows50.Count -eq 0) { $netVerdict = 'UNCOVERED(no-long-frames)'; $netReason = 'no-long-frames' }
else { $netVerdict = 'OBSERVED-ONLY' }
$longFrameList = @($longRows50 | ForEach-Object {
    [ordered]@{ frame = [int]$_.mi.frame; seconds = $_.ft.seconds; deltaMs = $_.ft.deltaMs }
})
$netMs = [ordered]@{
    send = $sendBucket
    trySend = $tryBucket
    recv = $recvBucket
    totalSelfUs = Round3 $totalSelfUs
    callsPerFrame = $callsPerFrame
    longFrames50 = $longFrames50
    nonLong = $nonLongFrames50
    longFrames100 = $longFrames100
    nonLong100 = $nonLongFrames100
    longFrameSeconds = $longFrameList
    verdict = $netVerdict
    reason = $netReason
}

# ---- allocBytes ----
$heapSorted = @($ftRows | Sort-Object { $_.frame })
$heapDeltas = [Collections.Generic.List[double]]::new()
$negativeDeltas = 0
$heapDiffByFrame = @{}
for ($i = 1; $i -lt $heapSorted.Count; $i++) {
    $previous = $heapSorted[$i - 1]
    $current = $heapSorted[$i]
    if ($null -eq $previous.heapBytes -or $null -eq $current.heapBytes) { continue }
    if ($previous.heapBytes -le 0 -or $current.heapBytes -le 0) { continue }
    $diff = [double]$current.heapBytes - [double]$previous.heapBytes
    $heapDeltas.Add($diff)
    if ($diff -lt 0) { $negativeDeltas++ }
    $heapDiffByFrame[[int]$current.frame] = $diff
}
$positiveDeltas = @($heapDeltas | Where-Object { $_ -gt 0 } | Sort-Object)
$positiveDeltaMedianKB = $null
if ($positiveDeltas.Count -gt 0) {
    $positiveDeltaMedianKB = Round3 ((Get-Median ([double[]]$positiveDeltas)) / 1024.0)
}
$longHeap = @($eligible | Where-Object { $_.instrOn -and $_.ft.deltaMs -gt 50.0 -and $heapDiffByFrame.ContainsKey([int]$_.mi.frame) } |
    ForEach-Object { $heapDiffByFrame[[int]$_.mi.frame] })
$nonLongHeap = @($eligible | Where-Object { $_.instrOn -and $_.ft.deltaMs -le 50.0 -and $heapDiffByFrame.ContainsKey([int]$_.mi.frame) } |
    ForEach-Object { $heapDiffByFrame[[int]$_.mi.frame] })
function Get-MedianKB([object[]]$Values) {
    $sorted = Get-SortedDoubles $Values
    if ($sorted.Count -eq 0) { return $null }
    return Round3 ((Get-Median $sorted) / 1024.0)
}
$longHeapKB = Get-MedianKB $longHeap
$nonLongHeapKB = Get-MedianKB $nonLongHeap

# ALLOC-ATTR 窗口 join（近似：窗 [t-win,t]）。
$windows = [Collections.Generic.List[object]]::new()
$windowJoinApproximate = $true
if (Test-Path -LiteralPath $playerLogPath -PathType Leaf) {
    $logLines = [IO.File]::ReadAllLines($playerLogPath)
    foreach ($line in $logLines) {
        if ($line.IndexOf('ALLOC-ATTR', [StringComparison]::Ordinal) -lt 0) { continue }
        $tMatch = [regex]::Match($line, 't=([0-9]+(?:\.[0-9]+)?)')
        if (-not $tMatch.Success) { continue }
        $winMatch = [regex]::Match($line, 'win=([0-9]+(?:\.[0-9]+)?)s')
        $modMatch = [regex]::Match($line, 'modKB/f=([0-9]+(?:\.[0-9]+)?)')
        $hookMatch = [regex]::Match($line, 'hookProjKB/f=([0-9]+(?:\.[0-9]+)?)')
        $windows.Add([pscustomobject]@{
            t = ConvertTo-Double $tMatch.Groups[1].Value
            win = if ($winMatch.Success) { ConvertTo-Double $winMatch.Groups[1].Value } else { 2.0 }
            modKBperF = if ($modMatch.Success) { ConvertTo-Double $modMatch.Groups[1].Value } else { $null }
            hookProjKBperF = if ($hookMatch.Success) { ConvertTo-Double $hookMatch.Groups[1].Value } else { $null }
        })
    }
}
$longSeconds = @($longRows50 | ForEach-Object { [double]$_.ft.seconds })
$withLong = 0
$modWith = [Collections.Generic.List[double]]::new()
$modWithout = [Collections.Generic.List[double]]::new()
$hookWith = [Collections.Generic.List[double]]::new()
$hookWithout = [Collections.Generic.List[double]]::new()
foreach ($window in $windows) {
    $contains = $false
    foreach ($second in $longSeconds) {
        if ($second -ge ($window.t - $window.win) -and $second -le $window.t) { $contains = $true; break }
    }
    if ($contains) { $withLong++ }
    if ($null -ne $window.modKBperF) { if ($contains) { $modWith.Add($window.modKBperF) } else { $modWithout.Add($window.modKBperF) } }
    if ($null -ne $window.hookProjKBperF) { if ($contains) { $hookWith.Add($window.hookProjKBperF) } else { $hookWithout.Add($window.hookProjKBperF) } }
}
function Get-Mean([Collections.Generic.List[double]]$Values) {
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $sum = 0.0; foreach ($value in $Values) { $sum += $value }
    return Round3 ($sum / $Values.Count)
}
$windowJoin = [ordered]@{
    approximate = $windowJoinApproximate
    windows = $windows.Count
    withLongFrame = $withLong
    modKBperF = [ordered]@{ with = (Get-Mean $modWith); without = (Get-Mean $modWithout) }
    hookProjKBperF = [ordered]@{ with = (Get-Mean $hookWith); without = (Get-Mean $hookWithout) }
}
$allocVerdict = 'UNCOVERED'
$allocReason = $null
if ($frameTimesMissing) { $allocVerdict = 'UNCOVERED(capture-missing)'; $allocReason = 'capture-missing' }
elseif ($heapDeltas.Count -eq 0) { $allocVerdict = 'UNCOVERED(capture-missing)'; $allocReason = 'no-heap-samples' }
else { $allocVerdict = 'OBSERVED-ONLY' }
$allocBytes = [ordered]@{
    proxyKind = 'mono-used-size-delta'
    frames = $heapDeltas.Count
    positiveDeltaMedianKB = $positiveDeltaMedianKB
    negativeDeltaFrames = $negativeDeltas
    longFrames50 = [ordered]@{ frames = $longHeap.Count; medianKB = $longHeapKB }
    nonLongFrames50 = [ordered]@{ frames = $nonLongHeap.Count; medianKB = $nonLongHeapKB }
    windowJoin = $windowJoin
    verdict = $allocVerdict
    reason = $allocReason
}

$coverage = @(
    [ordered]@{ metric = 'netMs'; status = 'COVERED' },
    [ordered]@{ metric = 'allocBytes'; status = 'REUSED-EXISTING'; limitation = 'heap proxy; no our-key-path breakdown' },
    [ordered]@{ metric = 'serialization'; status = 'UNCOVERED'; reason = 'out-of-scope-phase0' },
    [ordered]@{ metric = 'lockWaitMs'; status = 'UNCOVERED'; reason = 'deferred-by-lead' }
)
$instrumented = $false
if ($null -ne $status -and $null -ne $status.instrumented) { $instrumented = [bool]$status.instrumented }
$summary = [ordered]@{
    schema = 1
    run = $runPath
    role = $Role
    instrumented = $instrumented
    productAcceptance = $false
    schemaValid = (-not $ftInvalid -and -not $statusInvalid -and ($miMissing -or $miHeaderValid))
    invalidReasons = @($invalidReasons)
    inputs = [ordered]@{
        modInstrFramesSha256 = Get-Sha256 $framesInstrPath
        statusSha256 = Get-Sha256 $statusPath
        frameTimesSha256 = Get-Sha256 $frameTimesPath
        playerLogSha256 = Get-Sha256 $playerLogPath
        analyzerSha256 = Get-Sha256 $PSCommandPath
    }
    frameTimes = [ordered]@{
        all = $allStats
        off = $offStats
        on = $onStats
        excluded = [ordered]@{
            loading = $excludedLoading
            boundary = $excludedBoundary
            nonPositiveDelta = $excludedNonPositive
            unjoinedFrames = $unjoined
        }
    }
    ab = $ab
    netMs = $netMs
    allocBytes = $allocBytes
    coverage = $coverage
    notes = @(
        'instrumentation measurement, not product acceptance',
        'no GC causality claim',
        'netMs totalSelfUs sums the send/trySend/recv self columns; a nested TrySendTo body inside SendTo is not part of the direct-call trySend bucket (plan section 2.1/6.1)',
        'allocBytes proxyKind=mono-used-size-delta (GC.GetTotalMemory(false)); not allocated bytes',
        'ALLOC-ATTR window join is approximate (window [t-win,t])'
    )
}
$summaryPath = Join-Path $runPath 'mod-instr-summary.json'
$summary | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $summaryPath -Encoding utf8NoBOM
$coverageText = ($coverage | ForEach-Object { "$($_.metric):$($_.status)" }) -join ','
Write-Output ("MOD-INSTR-SUMMARY verdict={0} ab={1} net={2} alloc={3} coverage={4}" -f
    $abVerdict, $abVerdict, $netVerdict, $allocVerdict, $coverageText)
Write-Output ("MOD-INSTR-SUMMARY-FILE {0}" -f $summaryPath)
