#requires -Version 7.0
<#
#248 出生组 0x30 两阶段呈现：原生 CSV 分析器（只读判定，不跑 native）。
输入：
  -HostRun  <dir>  发送端 probe 输出目录（含 birth-group.csv / birth-group-run.json）
  -ClientRun<dir>  接收端 probe 输出目录（同上）
  -OffRun   <dir>  可选 OFF 对照（ETGM_BIRTH_GROUP_OFF=1 的同 case 运行）
  -Out      <dir>  证据目录（必须是 build 下全新的子目录；只写本目录）
判定轴（plan §19.9/F18 与 §19.10）：
  ① 组完整性 committed/total、missing、未封口/未提交组比例（按 host 组键 join client 提交）
  ② 同帧率与 commit 帧预算：同组 commit 行是否同一帧、每帧 commit 行数 ≤ CommitWindowPerFrame(128)
  ③ 几何误差：同一 id prepare→commit 的位移（commit 重取样），px，超阈值即 FAIL
  ④ 可见延迟：client 内部 receive→commit 的 P50/P95（ms）。capture→visible 是跨进程时钟，
     本分析器不伪造：无时钟映射证据时该子项记 UNCOVERED。
  ⑤ OFF 对照：OFF run rows=0 且 ON run rows>0 才构成对照；否则 UNCOVERED。
缺样本/缺对照一律 UNCOVERED，不冒充 PASS。
#>
param(
    [Parameter(Mandatory)][string]$HostRun,
    [Parameter(Mandatory)][string]$ClientRun,
    [string]$OffRun = '',
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{
    schema = 1; issue = 248; status = 'UNCOVERED'; checks = 0; failures = @(); uncovered = @()
    boundary = 'Offline analysis of the native birth-group CSV only. Row times are each process own Time.realtimeSinceStartup; cross-process capture->visible latency needs a clock mapping this analyzer does not invent. Native geometry/physics/drain are observed, not re-simulated.'
    hostRun = [IO.Path]::GetFullPath($HostRun); clientRun = [IO.Path]::GetFullPath($ClientRun)
    offRun = $(if ($OffRun) { [IO.Path]::GetFullPath($OffRun) } else { $null })
    commitWindowPerFrame = 128
}
function Read-BirthRun([string]$dir, [string]$label) {
    $csv = Join-Path $dir 'birth-group.csv'
    if (-not (Test-Path -LiteralPath $csv)) { throw ("{0}: missing {1}" -f $label, $csv) }
    $rows = @(Import-Csv -LiteralPath $csv)
    return ,$rows
}
function Add-Check([bool]$ok, [string]$name) {
    $result.checks++
    if (-not $ok) { $result.failures += $name }
}
try {
    $hostRows = Read-BirthRun $HostRun 'host'
    $clientRows = Read-BirthRun $ClientRun 'client'
    $result.hostRows = $hostRows.Count
    $result.clientRows = $clientRows.Count
    if ($hostRows.Count -eq 0 -or $clientRows.Count -eq 0) {
        $result.uncovered += 'EMPTY_CSV: a peer produced no birth-group trace rows (trace off, no groups, or interrupted run).'
    }
    # ① host 组：capture/send 行带 groupKey/ordinal/total；client commit 行按 id 认领。
    $hostGroups = @{}
    foreach ($row in $hostRows) {
        if ($row.stage -notin @('capture','send')) { continue }
        $key = $row.groupKey
        $total = [int]$row.total
        $id = $row.id
        if (-not $hostGroups.ContainsKey($key)) {
            $hostGroups[$key] = [pscustomobject]@{ key=$key; total=$total; ids=[Collections.Generic.HashSet[string]]::new() }
        }
        if ($total -gt $hostGroups[$key].total) { $hostGroups[$key].total = $total }
        if ($id) { $null = $hostGroups[$key].ids.Add($id) }
    }
    $committed = [Collections.Generic.HashSet[string]]::new()
    $committedFrames = @{}
    $commitByFrame = @{}
    foreach ($row in $clientRows) {
        if ($row.stage -ne 'commit') { continue }
        $id = $row.id
        if (-not $id) { continue }
        $null = $committed.Add($id)
        $frame = [int]$row.frame
        if (-not $commitByFrame.ContainsKey($frame)) { $commitByFrame[$frame] = [Collections.Generic.HashSet[string]]::new() }
        $null = $commitByFrame[$frame].Add($id)
        if (-not $committedFrames.ContainsKey($id)) { $committedFrames[$id] = $frame }
    }
    $expected = 0
    $missing = 0
    $uncommittedGroups = 0
    $sameFrameGroups = 0
    $measuredGroups = 0
    foreach ($g in $hostGroups.Values) {
        $total = [Math]::Max($g.total, $g.ids.Count)
        if ($total -le 0) { continue }
        $expected += $total
        $hit = 0
        $framesForGroup = [Collections.Generic.HashSet[int]]::new()
        foreach ($id in $g.ids) {
            if ($committed.Contains($id)) {
                $hit++
                if ($committedFrames.ContainsKey($id)) { $null = $framesForGroup.Add([int]$committedFrames[$id]) }
            }
        }
        $missing += ($total - $hit)
        if ($hit -eq 0) { $uncommittedGroups++ }
        if ($hit -gt 0) {
            $measuredGroups++
            if ($framesForGroup.Count -eq 1) { $sameFrameGroups++ }
        }
    }
    $result.expectedMembers = $expected
    $result.committedMembers = $committed.Count
    $result.missingMembers = $missing
    $result.hostGroups = $hostGroups.Count
    $result.uncommittedGroups = $uncommittedGroups
    if ($expected -gt 0) {
        Add-Check ($missing -eq 0) ("missing members: {0}/{1}" -f $missing, $expected)
        Add-Check ($uncommittedGroups -eq 0) ("groups without any commit: {0}/{1}" -f $uncommittedGroups, $hostGroups.Count)
    } else {
        $result.uncovered += 'NO_HOST_GROUPS: no capture/send rows with a group key; completeness axis not measured.'
    }
    # ② 同帧率 + 每帧 commit 预算。
    if ($measuredGroups -gt 0) {
        $result.sameFrameRate = [Math]::Round($sameFrameGroups / $measuredGroups, 4)
        Add-Check ($sameFrameGroups -eq $measuredGroups) ("not all measured groups committed in one frame: {0}/{1}" -f $sameFrameGroups, $measuredGroups)
    } else {
        $result.uncovered += 'NO_MEASURED_GROUPS: no group has any committed member; same-frame axis not measured.'
    }
    $maxPerFrame = 0
    foreach ($frame in $commitByFrame.Keys) {
        $n = $commitByFrame[$frame].Count
        if ($n -gt $maxPerFrame) { $maxPerFrame = $n }
    }
    $result.maxCommitsPerFrame = $maxPerFrame
    if ($commitByFrame.Count -gt 0) {
        Add-Check ($maxPerFrame -le $result.commitWindowPerFrame) ("commit rows per frame {0} > budget {1}" -f $maxPerFrame, $result.commitWindowPerFrame)
    } else {
        $result.uncovered += 'NO_COMMITS: no commit rows; frame-budget axis not measured.'
    }
    # ③ 几何误差：同 id prepare→commit 位移（commit 重取样应在帧内小位移内）。
    $positionById = @{}
    foreach ($row in $clientRows) {
        if ($row.stage -in @('prepare','commit') -and $row.id) { $positionById[$row.id] = $row }
        if ($row.stage -eq 'prepare' -and $row.id) { $positionById[$row.id + ':prepare'] = $row }
    }
    $distances = [Collections.Generic.List[double]]::new()
    foreach ($row in $clientRows) {
        if ($row.stage -ne 'commit' -or -not $row.id) { continue }
        $prep = $positionById[$row.id + ':prepare']
        if ($null -eq $prep -or -not $prep.px -or -not $row.px) { continue }
        $dx = [double]$row.px - [double]$prep.px
        $dy = [double]$row.py - [double]$prep.py
        $distances.Add([Math]::Sqrt($dx * $dx + $dy * $dy))
    }
    if ($distances.Count -gt 0) {
        $sorted = @($distances | Sort-Object)
        $result.prepareToCommitPxP50 = [Math]::Round($sorted[[int][Math]::Floor($sorted.Count * .5)], 4)
        $result.prepareToCommitPxMax = [Math]::Round($sorted[$sorted.Count - 1], 4)
        Add-Check ($result.prepareToCommitPxMax -le 8.0) ("prepare->commit displacement max {0}px > 8px" -f $result.prepareToCommitPxMax)
    } else {
        $result.uncovered += 'NO_PAIRED_POSITIONS: prepare/commit rows with positions not paired by id; geometry axis not measured.'
    }
    # ④ client 内部 receive→commit 延迟（同一进程时钟，可比较）；跨进程 capture→visible 不伪造。
    $receiveTime = @{}
    foreach ($row in $clientRows) {
        if ($row.stage -eq 'receive' -and $row.id -and -not $receiveTime.ContainsKey($row.id)) {
            $receiveTime[$row.id] = [double]$row.time
        }
    }
    $latencies = [Collections.Generic.List[double]]::new()
    foreach ($row in $clientRows) {
        if ($row.stage -ne 'commit' -or -not $row.id) { continue }
        if (-not $receiveTime.ContainsKey($row.id) -or -not $row.time) { continue }
        $ms = ([double]$row.time - $receiveTime[$row.id]) * 1000.0
        if ($ms -ge 0 -and $ms -le 5000) { $latencies.Add($ms) }
    }
    if ($latencies.Count -gt 0) {
        $sortedLat = @($latencies | Sort-Object)
        $result.receiveToCommitMsP50 = [Math]::Round($sortedLat[[int][Math]::Floor($sortedLat.Count * .5)], 2)
        $result.receiveToCommitMsP95 = [Math]::Round($sortedLat[[Math]::Min($sortedLat.Count - 1, [int][Math]::Floor($sortedLat.Count * .95))], 2)
        $result.receiveToCommitSamples = $sortedLat.Count
    } else {
        $result.uncovered += 'NO_LATENCY_SAMPLES: receive/commit rows not pair-able by id; latency axis not measured.'
    }
    $result.uncovered += 'CROSS_PEER_CAPTURE_TO_VISIBLE: capture (host clock) -> visible (client clock) needs a clock mapping this analyzer does not invent.'
    # ⑤ OFF 对照。
    if ($OffRun) {
        $offCsv = Join-Path $OffRun 'birth-group.csv'
        if (Test-Path -LiteralPath $offCsv) {
            $offRows = @(Import-Csv -LiteralPath $offCsv)
            $result.offRows = $offRows.Count
            Add-Check ($offRows.Count -eq 0 -and $clientRows.Count -gt 0) ("OFF control rows {0} != 0 or ON rows 0" -f $offRows.Count)
        } else {
            $result.uncovered += 'OFF_CONTROL_MISSING: the OFF run has no birth-group.csv (expected zero rows, but file absence is not proof).'
        }
    } else {
        $result.uncovered += 'OFF_CONTROL_NOT_REQUESTED: no -OffRun was supplied; group-vs-per-bullet control not measured.'
    }
    # PASS 只表示"已测轴全部通过"，未测轴仍逐条列在 uncovered 里（缺样本/跨进程时钟不冒充通过）。
    $result.status = if ($result.failures.Count -gt 0) { 'FAIL' }
        elseif ($result.checks -eq 0) { 'UNCOVERED' }
        else { 'PASS' }
}
catch {
    $result.status = 'UNCOVERED'
    $result.error = $_.Exception.Message
}
finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'analyzer-result.json') -Encoding utf8NoBOM
}
$result | ConvertTo-Json -Depth 6
if ($result.status -eq 'PASS') { exit 0 }
if ($result.status -eq 'FAIL') { exit 1 }
exit 2
