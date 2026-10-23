param(
    [Parameter(Mandatory)][string]$Run,
    [string]$Out = ''
)
# tests/analyze_phase_trace.ps1
# #302 phase-trace 离线分析器：读 <probeOut>/phase-trace.tsv + phase-trace-status.json，
# 输出 build/lane-302/phase-trace/<runId>/summary.{json,md}（p50/p95/max、长帧阶段 TOP3、
# wait/compute 计数、UNCOVERED(no-long-frame)、sleepy /mt 热点对齐表）。
# 只观察，不评性能收益；productAcceptance=false；不启动游戏。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$invariant = [Globalization.CultureInfo]::InvariantCulture
$runPath = [IO.Path]::GetFullPath($Run)
$tsv = Join-Path $runPath 'phase-trace.tsv'
$statusPath = Join-Path $runPath 'phase-trace-status.json'
if (-not (Test-Path -LiteralPath $tsv)) {
    $alt = @('B','A') | ForEach-Object { Join-Path $runPath (Join-Path $_ 'phase-trace.tsv') } |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($alt) { $tsv = $alt; $statusPath = Join-Path (Split-Path $alt -Parent) 'phase-trace-status.json' }
}
if ($Out) { $outDir = [IO.Path]::GetFullPath($Out) } else {
    $runId = Split-Path $runPath -Leaf
    $outDir = Join-Path (Join-Path (Join-Path (Split-Path $PSScriptRoot -Parent) 'build') 'lane-302') (Join-Path 'phase-trace' $runId)
}
$null = New-Item -ItemType Directory -Path $outDir -Force
$phases = @('updateMs','modHookMs','modOverlapMs','otherUpdateMs','probeLateMs','preRenderMs','renderCpuMs','frameGapWaitMs','postRenderGapMs','unaccountedMs','phasesSumMs')
$header = @('frame','realSeconds','totalMs','updateMs','modHookMs','modOverlapMs','otherUpdateMs','probeLateMs','preRenderMs','renderCpuMs','frameGapWaitMs','postRenderGapMs','unaccountedMs','phasesSumMs','gc0Delta','gcInPhase','gc1Delta','heapBytes','deltaTimeMs','loading','longFrame','maxPhase','classify','renderPresentMs','frameEndGapMs','cpuUserMs','cpuKernelMs','wallMinusCpuMs','pageFaults','mainCpuUserMs','mainCpuKernelMs','enemyProjectiles','playerProjectiles','otherProjectiles','modAllocKb','ioReadKb','ioWriteKb','workingSetMb','nearestEnemyProjDistPx','enemyProjWithin64px','scenarioActive','scenarioTick','armId','hitDamageCalls','hitEnemyDieInAir','hitEnemyDieInAirNear64','hitPostEvents')
$summary = [ordered]@{
    schema = 1; ticket = '#302'; mode = 'phase-trace'; productAcceptance = $false; nativeExecution = $false
    sourceRun = $runPath; tsv = if (Test-Path -LiteralPath $tsv) { $tsv } else { $null }
    generatedAt = (Get-Date).ToString('o')
    rows = 0; gameplayRows = 0; loadingRows = 0; status = 'UNCOVERED(no-rows)'
    phases = [ordered]@{}; longFrames = [ordered]@{}; checks = [ordered]@{}; gc = [ordered]@{}; cpu = [ordered]@{}; noUpdateBoundary = $false
    uncovered = @(); statusFile = $null; sleepyAlignment = @()
}
function Get-Percentile([double[]]$Values, [double]$P) {
    if (-not $Values -or $Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    $index = [Math]::Ceiling($P * $sorted.Count) - 1
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $sorted.Count) { $index = $sorted.Count - 1 }
    return [double]$sorted[$index]
}
function Get-PhaseStats([double[]]$Values) {
    $valid = @($Values | Where-Object { $_ -ge 0.0 })
    return [ordered]@{
        count = $valid.Count
        p50 = Get-Percentile $valid 0.50
        p95 = Get-Percentile $valid 0.95
        max = if ($valid.Count -gt 0) { [double](($valid | Measure-Object -Maximum).Maximum) } else { $null }
        missing = $Values.Count - $valid.Count
    }
}
$unaccountedRaw = [Collections.Generic.List[double]]::new()
if (Test-Path -LiteralPath $tsv) {
    $lines = @(Get-Content -LiteralPath $tsv | Where-Object { $_.Length -gt 0 })
    if ($lines.Count -ge 1) {
        $actualHeader = $lines[0].Split([char]9)
        $summary.checks.headerColumns = $actualHeader.Count
        $summary.checks.headerMatches = (($actualHeader -join '|') -eq ($header -join '|'))
        $rows = @($lines | Select-Object -Skip 1 | ForEach-Object { , $_.Split([char]9) })
        $summary.rows = $rows.Count
        $gameplay = @($rows | Where-Object { $_[19] -eq '0' })
        $summary.gameplayRows = $gameplay.Count
        $summary.loadingRows = $rows.Count - $gameplay.Count
        $values = @{}
        foreach ($name in $phases) { $values[$name] = [Collections.Generic.List[double]]::new() }
        $renderPresent = [Collections.Generic.List[double]]::new()
        $frameEndGap = [Collections.Generic.List[double]]::new()
        $cpuUser = [Collections.Generic.List[double]]::new()
        $cpuKernel = [Collections.Generic.List[double]]::new()
        $wallMinusCpu = [Collections.Generic.List[double]]::new()
        $pageFaults = [Collections.Generic.List[double]]::new()
        $mainCpuUser = [Collections.Generic.List[double]]::new()
        $mainCpuKernel = [Collections.Generic.List[double]]::new()
        $enemyProjectiles = [Collections.Generic.List[double]]::new()
        $playerProjectiles = [Collections.Generic.List[double]]::new()
        $otherProjectiles = [Collections.Generic.List[double]]::new()
        $modAlloc = [Collections.Generic.List[double]]::new()
        $ioRead = [Collections.Generic.List[double]]::new()
        $ioWrite = [Collections.Generic.List[double]]::new()
        $workingSet = [Collections.Generic.List[double]]::new()
        $nearestProx = [Collections.Generic.List[double]]::new()
        $within64 = [Collections.Generic.List[double]]::new()
        $scenarioActive = [Collections.Generic.List[double]]::new()
        $scenarioTick = [Collections.Generic.List[double]]::new()
        # #308/#307：armId 与三类命中计数（47 列尾部）；缺失/旧表则留空，不加假的 0。
        $armId = [Collections.Generic.List[double]]::new()
        $hitDamageCalls = [Collections.Generic.List[double]]::new()
        $hitDieInAir = [Collections.Generic.List[double]]::new()
        $hitDieInAirNear64 = [Collections.Generic.List[double]]::new()
        $hitPostEvents = [Collections.Generic.List[double]]::new()
        $totals = [Collections.Generic.List[double]]::new()
        foreach ($row in $gameplay) {
            $unaccountedRaw.Add([double]::Parse($row[12], [Globalization.NumberStyles]::Float, $invariant))
            if ($row.Count -ge 28) {
                $renderPresent.Add([double]::Parse($row[23], [Globalization.NumberStyles]::Float, $invariant))
                $frameEndGap.Add([double]::Parse($row[24], [Globalization.NumberStyles]::Float, $invariant))
                $cpuUser.Add([double]::Parse($row[25], [Globalization.NumberStyles]::Float, $invariant))
                $cpuKernel.Add([double]::Parse($row[26], [Globalization.NumberStyles]::Float, $invariant))
                $wallMinusCpu.Add([double]::Parse($row[27], [Globalization.NumberStyles]::Float, $invariant))
                $pageFaults.Add([double]::Parse($row[28], [Globalization.NumberStyles]::Float, $invariant))
                $mainCpuUser.Add([double]::Parse($row[29], [Globalization.NumberStyles]::Float, $invariant))
                $mainCpuKernel.Add([double]::Parse($row[30], [Globalization.NumberStyles]::Float, $invariant))
                $enemyProjectiles.Add([double]::Parse($row[31], [Globalization.NumberStyles]::Float, $invariant))
                $playerProjectiles.Add([double]::Parse($row[32], [Globalization.NumberStyles]::Float, $invariant))
                $otherProjectiles.Add([double]::Parse($row[33], [Globalization.NumberStyles]::Float, $invariant))
                $modAlloc.Add([double]::Parse($row[34], [Globalization.NumberStyles]::Float, $invariant))
                $ioRead.Add([double]::Parse($row[35], [Globalization.NumberStyles]::Float, $invariant))
                $ioWrite.Add([double]::Parse($row[36], [Globalization.NumberStyles]::Float, $invariant))
                $workingSet.Add([double]::Parse($row[37], [Globalization.NumberStyles]::Float, $invariant))
                $nearestProx.Add([double]::Parse($row[38], [Globalization.NumberStyles]::Float, $invariant))
                $within64.Add([double]::Parse($row[39], [Globalization.NumberStyles]::Float, $invariant))
                $scenarioActive.Add([double]::Parse($row[40], [Globalization.NumberStyles]::Float, $invariant))
                $scenarioTick.Add([double]::Parse($row[41], [Globalization.NumberStyles]::Float, $invariant))
            }
            if ($row.Count -ge 47) {
                $armId.Add([double]::Parse($row[42], [Globalization.NumberStyles]::Float, $invariant))
                $hitDamageCalls.Add([double]::Parse($row[43], [Globalization.NumberStyles]::Float, $invariant))
                $hitDieInAir.Add([double]::Parse($row[44], [Globalization.NumberStyles]::Float, $invariant))
                $hitDieInAirNear64.Add([double]::Parse($row[45], [Globalization.NumberStyles]::Float, $invariant))
                $hitPostEvents.Add([double]::Parse($row[46], [Globalization.NumberStyles]::Float, $invariant))
            }
            $totals.Add([double]::Parse($row[2], [Globalization.NumberStyles]::Float, $invariant))
            for ($i = 0; $i -lt $phases.Count; $i++) {
                $values[$phases[$i]].Add([double]::Parse($row[$i + 3], [Globalization.NumberStyles]::Float, $invariant))
            }
        }
        # 列数口径改为"与表头一致"，不再硬编码 42：47 列表头下旧名 expected=42 会误报。
        $summary.checks.headerColumns = $actualHeader.Count
        $summary.checks.rowsHaveHeaderColumns = (@($gameplay | Where-Object { $_.Count -eq $actualHeader.Count }).Count -eq $gameplay.Count)
        $summary.checks.frameGapAlwaysMinusOne = (@($gameplay | Where-Object { $_.Count -gt 10 -and $_[10] -ne '-1' }).Count -eq 0)
        $deltaMax = 0.0
        foreach ($row in $gameplay) {
            $total = [double]::Parse($row[2], [Globalization.NumberStyles]::Float, $invariant)
            $sum = [double]::Parse($row[13], [Globalization.NumberStyles]::Float, $invariant)
            $unacc = [double]::Parse($row[12], [Globalization.NumberStyles]::Float, $invariant)
            if ($sum -ge 0.0 -and $unacc -ge 0.0) {
                $delta = [Math]::Abs(($sum + $unacc) - $total)
                if ($delta -gt $deltaMax) { $deltaMax = $delta }
            }
        }
        $summary.checks.maxPhaseSumDeltaMs = [Math]::Round($deltaMax, 3)
        $summary.checks.phasesSumWithin1ms = ($deltaMax -le 1.0)
        foreach ($name in $phases) { $summary.phases[$name] = Get-PhaseStats ($values[$name].ToArray()) }
        if ($renderPresent.Count -gt 0) { $summary.phases['renderPresentMs'] = Get-PhaseStats ($renderPresent.ToArray()) }
        if ($frameEndGap.Count -gt 0) { $summary.phases['frameEndGapMs'] = Get-PhaseStats ($frameEndGap.ToArray()) }
        if ($cpuUser.Count -gt 0) { $summary.phases['cpuUserMs'] = Get-PhaseStats ($cpuUser.ToArray()) }
        if ($cpuKernel.Count -gt 0) { $summary.phases['cpuKernelMs'] = Get-PhaseStats ($cpuKernel.ToArray()) }
        if ($wallMinusCpu.Count -gt 0) { $summary.phases['wallMinusCpuMs'] = Get-PhaseStats ($wallMinusCpu.ToArray()) }
        if ($pageFaults.Count -gt 0) { $summary.phases['pageFaults'] = Get-PhaseStats ($pageFaults.ToArray()) }
        if ($mainCpuUser.Count -gt 0) { $summary.phases['mainCpuUserMs'] = Get-PhaseStats ($mainCpuUser.ToArray()) }
        if ($mainCpuKernel.Count -gt 0) { $summary.phases['mainCpuKernelMs'] = Get-PhaseStats ($mainCpuKernel.ToArray()) }
        if ($enemyProjectiles.Count -gt 0) { $summary.phases['enemyProjectiles'] = Get-PhaseStats ($enemyProjectiles.ToArray()) }
        if ($playerProjectiles.Count -gt 0) { $summary.phases['playerProjectiles'] = Get-PhaseStats ($playerProjectiles.ToArray()) }
        if ($otherProjectiles.Count -gt 0) { $summary.phases['otherProjectiles'] = Get-PhaseStats ($otherProjectiles.ToArray()) }
        if ($modAlloc.Count -gt 0) { $summary.phases['modAllocKb'] = Get-PhaseStats ($modAlloc.ToArray()) }
        if ($ioRead.Count -gt 0) { $summary.phases['ioReadKb'] = Get-PhaseStats ($ioRead.ToArray()) }
        if ($ioWrite.Count -gt 0) { $summary.phases['ioWriteKb'] = Get-PhaseStats ($ioWrite.ToArray()) }
        if ($workingSet.Count -gt 0) { $summary.phases['workingSetMb'] = Get-PhaseStats ($workingSet.ToArray()) }
        if ($nearestProx.Count -gt 0) { $summary.phases['nearestEnemyProjDistPx'] = Get-PhaseStats ($nearestProx.ToArray()) }
        if ($within64.Count -gt 0) { $summary.phases['enemyProjWithin64px'] = Get-PhaseStats ($within64.ToArray()) }
        if ($scenarioActive.Count -gt 0) { $summary.phases['scenarioActive'] = Get-PhaseStats ($scenarioActive.ToArray()) }
        if ($scenarioTick.Count -gt 0) { $summary.phases['scenarioTick'] = Get-PhaseStats ($scenarioTick.ToArray()) }
        if ($armId.Count -gt 0) { $summary.phases['armId'] = Get-PhaseStats ($armId.ToArray()) }
        if ($hitDamageCalls.Count -gt 0) { $summary.phases['hitDamageCalls'] = Get-PhaseStats ($hitDamageCalls.ToArray()) }
        if ($hitDieInAir.Count -gt 0) { $summary.phases['hitEnemyDieInAir'] = Get-PhaseStats ($hitDieInAir.ToArray()) }
        if ($hitDieInAirNear64.Count -gt 0) { $summary.phases['hitEnemyDieInAirNear64'] = Get-PhaseStats ($hitDieInAirNear64.ToArray()) }
        if ($hitPostEvents.Count -gt 0) { $summary.phases['hitPostEvents'] = Get-PhaseStats ($hitPostEvents.ToArray()) }
        $totalsStats = Get-PhaseStats ($totals.ToArray())
        $summary.phases['totalMs'] = $totalsStats
        $longRows = @($gameplay | Where-Object { $_[20] -eq '1' })
        $summary.longFrames.count = $longRows.Count
        $summary.longFrames.thresholdMs = 100.0
        $classifyCounts = [ordered]@{}
        $phaseCounts = [ordered]@{}
        foreach ($row in $longRows) {
            $class = $row[22]
            $phase = $row[21]
            if (-not $classifyCounts.Contains($class)) { $classifyCounts[$class] = 0 }
            $classifyCounts[$class]++
            if ($class -eq 'waiting-suspected') { }
            if (-not $phaseCounts.Contains($phase)) { $phaseCounts[$phase] = 0 }
            $phaseCounts[$phase]++
        }
        $summary.longFrames.classifyCounts = $classifyCounts
        $top3 = @($phaseCounts.GetEnumerator() | Sort-Object -Property Value -Descending | Select-Object -First 3 |
            ForEach-Object { [ordered]@{ phase = $_.Key; count = $_.Value } })
        $summary.longFrames.topPhases = $top3
        $cpuLong = @($longRows | Where-Object { $_.Count -ge 28 -and $_[27] -ne '-1' })
        $stall = 0
        $cpuSum = 0.0
        $wallSum = 0.0
        foreach ($row in $cpuLong) {
            $wall = [double]::Parse($row[2], [Globalization.NumberStyles]::Float, $invariant)
            $cpu = [double]::Parse($row[25], [Globalization.NumberStyles]::Float, $invariant) + [double]::Parse($row[26], [Globalization.NumberStyles]::Float, $invariant)
            $gap = [double]::Parse($row[27], [Globalization.NumberStyles]::Float, $invariant)
            $cpuSum += $cpu
            $wallSum += $wall
            if ($wall -gt 0 -and $gap -gt 0.5 * $wall) { $stall++ }
        }
        $summary.cpu = [ordered]@{
            longFramesWithCpu = $cpuLong.Count
            externalStallSuspected = $stall
            longFrameCpuMeanMs = if ($cpuLong.Count -gt 0) { [Math]::Round($cpuSum / $cpuLong.Count, 2) } else { $null }
            longFrameWallMeanMs = if ($cpuLong.Count -gt 0) { [Math]::Round($wallSum / $cpuLong.Count, 2) } else { $null }
        }
        $summary.longFrames.externalStallHint = @($longRows | Where-Object {
            $total = [double]::Parse($_[2], [Globalization.NumberStyles]::Float, $invariant)
            $dt = [double]::Parse($_[18], [Globalization.NumberStyles]::Float, $invariant)
            $dt -gt 0 -and $total -ge 1.5 * $dt
        }).Count
        $gcFrames = @($gameplay | Where-Object { $_[14] -ne '-1' -and [double]::Parse($_[14], [Globalization.NumberStyles]::Float, $invariant) -gt 0 })
        $summary.gc.framesWithGc0 = $gcFrames.Count
        $summary.gc.longFramesWithGc0 = @($longRows | Where-Object { $_[14] -ne '-1' -and [double]::Parse($_[14], [Globalization.NumberStyles]::Float, $invariant) -gt 0 }).Count
        $gcPhases = @($gcFrames | ForEach-Object { $_[15] } | Where-Object { $_ -ne '' } | Group-Object |
            ForEach-Object { [ordered]@{ phase = $_.Name; count = $_.Count } })
        $summary.gc.phases = $gcPhases
        if ($longRows.Count -eq 0) { $summary.status = 'UNCOVERED(no-long-frame)' }
        elseif (-not $summary.checks.phasesSumWithin1ms) { $summary.status = 'FAIL(phases-sum)' }
        else { $summary.status = 'COLLECTED' }
    }
}
if (Test-Path -LiteralPath $statusPath) {
    $summary.statusFile = $statusPath
    try {
        $st = Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json
        $summary.statusFileState = $st.state
        $summary.statusFileUncovered = @($st.uncovered)
        $summary.statusFileEnv = $st.env
        $summary.statusFileTargets = $st.targets
    } catch { $summary.statusFileState = 'unparsable' }
} else {
    $summary.uncovered = @('UNCOVERED(status-file-missing)')
}
# If the frame-update boundary never resolved (status targets missing:InvariantUpdate/Update/...),
# unaccountedMs is not separable wait: report it separately and never count it as waiting-suspected.
$noBoundary = $false
if ($summary.statusFileTargets -and $summary.statusFileTargets.gameManagerUpdate -like 'missing:*') { $noBoundary = $true }
if (-not $noBoundary -and $summary.statusFileUncovered -and (@($summary.statusFileUncovered) -contains 'UNCOVERED(invariant-update-boundary)')) { $noBoundary = $true }
$summary.noUpdateBoundary = $noBoundary
if ($noBoundary) {
    if ($unaccountedRaw.Count -gt 0) { $summary.phases['unaccountedNoUpdateBoundary'] = Get-PhaseStats ($unaccountedRaw.ToArray()) }
    if ($summary.longFrames.classifyCounts) {
        $wait = 0
        if ($summary.longFrames.classifyCounts.Contains('waiting-suspected')) { $wait = [int]$summary.longFrames.classifyCounts['waiting-suspected'] }
        $summary.longFrames.classifyCounts['unaccounted-no-boundary'] = $wait
        $summary.longFrames.classifyCounts['waiting-suspected'] = 0
    } else {
        $summary.longFrames.classifyCounts = [ordered]@{ 'unaccounted-no-boundary' = 0; 'waiting-suspected' = 0 }
    }
    $summary.longFrames.waitingSuppressed = $true
    $summary.uncovered = @($summary.uncovered) + 'UNCOVERED(invariant-update-boundary)'
} else {
    $summary.longFrames.waitingSuppressed = $false
}
$summary.sleepyAlignment = @(
    [ordered]@{ sleepyHotspot = 'ntdll ZwDelayExecution / SleepEx（主线程帧间/呈现等待）'; mappedBucket = 'postRenderGapMs + unaccountedMs(wait proxy)'; note = '长帧中该桶占比 >=50% 记 waiting-suspected' },
    [ordered]@{ sleepyHotspot = 'stage 同步 RtlQueryPerformanceCounter / ZwReleaseSemaphore（present 链）'; mappedBucket = 'postRenderGapMs'; note = 'present/GPU 等待候选，非 CPU 计算' },
    [ordered]@{ sleepyHotspot = 'mono 元数据/反射（class_get/get_custom_attrs/signature）'; mappedBucket = 'updateMs/otherUpdateMs/modHookMs'; note = '若长帧 compute-suspected 且 update 份额高' },
    [ordered]@{ sleepyHotspot = 'SteamAPI_IsSteamRunning 轮询'; mappedBucket = 'otherUpdateMs/frameGapWaitMs(= -1 不可分)'; note = 'otherUpdate 含 Update 末到 LateUpdate 前' },
    [ordered]@{ sleepyHotspot = 'sleepy 3.016s 样本无 GC 入口（UNCOVERED(gc-pause-not-sampled)）'; mappedBucket = 'gc0Delta/gcInPhase 列'; note = '直接回答长帧是否含 GC、落在哪个阶段' }
)
$summaryPath = Join-Path $outDir 'summary.json'
$summary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $summaryPath -Encoding utf8NoBOM
$md = [Collections.Generic.List[string]]::new()
$md.Add('# #302 phase-trace summary — ' + (Split-Path $runPath -Leaf))
$md.Add('')
$md.Add(('- 状态：`' + $summary.status + '`；rows=' + $summary.rows + '（gameplay=' + $summary.gameplayRows + ', loading=' + $summary.loadingRows + '）；productAcceptance=false（只观察）'))
$md.Add('- 帧闭合：`[lateStart(N-1), lateStart(N))`；`frameGapWaitMs` 恒 -1（UNCOVERED(frame-gap-not-separable)）；`unaccounted=total-compute` 为等待 proxy。')
if ($summary.noUpdateBoundary) { $md.Add('- **UNCOVERED(invariant-update-boundary)**：frame-update 边界未解析，`unaccountedMs` 单列为 `unaccountedNoUpdateBoundary`，不计入 waiting-suspected。') }
$md.Add('')
$md.Add('## 阶段耗时（gameplay 行，ms；nearest-rank）')
$md.Add('')
$md.Add('| phase | count | p50 | p95 | max | missing |')
$md.Add('|---|---:|---:|---:|---:|---:|')
$mdPhases = @('totalMs') + $phases
if ($summary.phases.Contains('renderPresentMs')) { $mdPhases += 'renderPresentMs' }
if ($summary.phases.Contains('frameEndGapMs')) { $mdPhases += 'frameEndGapMs' }
if ($summary.phases.Contains('cpuUserMs')) { $mdPhases += 'cpuUserMs' }
if ($summary.phases.Contains('cpuKernelMs')) { $mdPhases += 'cpuKernelMs' }
if ($summary.phases.Contains('wallMinusCpuMs')) { $mdPhases += 'wallMinusCpuMs' }
if ($summary.phases.Contains('pageFaults')) { $mdPhases += 'pageFaults' }
if ($summary.phases.Contains('mainCpuUserMs')) { $mdPhases += 'mainCpuUserMs' }
if ($summary.phases.Contains('mainCpuKernelMs')) { $mdPhases += 'mainCpuKernelMs' }
if ($summary.phases.Contains('enemyProjectiles')) { $mdPhases += 'enemyProjectiles' }
if ($summary.phases.Contains('playerProjectiles')) { $mdPhases += 'playerProjectiles' }
if ($summary.phases.Contains('otherProjectiles')) { $mdPhases += 'otherProjectiles' }
if ($summary.phases.Contains('modAllocKb')) { $mdPhases += 'modAllocKb' }
if ($summary.phases.Contains('ioReadKb')) { $mdPhases += 'ioReadKb' }
if ($summary.phases.Contains('ioWriteKb')) { $mdPhases += 'ioWriteKb' }
if ($summary.phases.Contains('workingSetMb')) { $mdPhases += 'workingSetMb' }
if ($summary.phases.Contains('nearestEnemyProjDistPx')) { $mdPhases += 'nearestEnemyProjDistPx' }
if ($summary.phases.Contains('enemyProjWithin64px')) { $mdPhases += 'enemyProjWithin64px' }
if ($summary.phases.Contains('scenarioActive')) { $mdPhases += 'scenarioActive' }
if ($summary.phases.Contains('scenarioTick')) { $mdPhases += 'scenarioTick' }
if ($summary.phases.Contains('armId')) { $mdPhases += 'armId' }
if ($summary.phases.Contains('hitDamageCalls')) { $mdPhases += 'hitDamageCalls' }
if ($summary.phases.Contains('hitEnemyDieInAir')) { $mdPhases += 'hitEnemyDieInAir' }
if ($summary.phases.Contains('hitEnemyDieInAirNear64')) { $mdPhases += 'hitEnemyDieInAirNear64' }
if ($summary.phases.Contains('hitPostEvents')) { $mdPhases += 'hitPostEvents' }
if ($summary.phases.Contains('unaccountedNoUpdateBoundary')) { $mdPhases += 'unaccountedNoUpdateBoundary' }
foreach ($name in $mdPhases) {
    $s = $summary.phases[$name]
    $fmt = { param($v) if ($null -eq $v) { 'n/a' } else { ([double]$v).ToString('F2', $invariant) } }
    $md.Add('| ' + $name + ' | ' + $s.count + ' | ' + (& $fmt $s.p50) + ' | ' + (& $fmt $s.p95) + ' | ' + (& $fmt $s.max) + ' | ' + $s.missing + ' |')
}
$md.Add('')
$md.Add('## 长帧（>100ms）阶段 TOP3')
$md.Add('')
if ($summary.longFrames.count -eq 0) {
    $md.Add('- `UNCOVERED(no-long-frame)`：本窗没有 >100ms 长帧，不缩阈值、不用短帧充数。')
} else {
    $md.Add(('- count=' + $summary.longFrames.count + '；external-stall-hint=' + $summary.longFrames.externalStallHint))
    $md.Add('')
    $md.Add('| rank | maxPhase | count |')
    $md.Add('|---|---|---:|')
    $rank = 1
    foreach ($t in $summary.longFrames.topPhases) { $md.Add('| ' + $rank + ' | ' + $t.phase + ' | ' + $t.count + ' |'); $rank++ }
    $md.Add('')
    $md.Add('分类：' + (($summary.longFrames.classifyCounts.GetEnumerator() | ForEach-Object { $_.Key + '=' + $_.Value }) -join ', '))
    $md.Add('CPU 对照：长帧 wallMinusCpu>50% 墙钟 = ' + $summary.cpu.externalStallSuspected + '/' + $summary.longFrames.count + '（外部 Stall 候选）；cpuUser+cpuKernel 均值 ' + $summary.cpu.longFrameCpuMeanMs.ToString('F1', $invariant) + 'ms / 墙钟 ' + $summary.cpu.longFrameWallMeanMs.ToString('F1', $invariant) + 'ms')
}
$md.Add('')
$md.Add('## GC')
$md.Add('')
$md.Add(('- gc0 增长帧：' + $summary.gc.framesWithGc0 + '；其中长帧：' + $summary.gc.longFramesWithGc0))
if ($summary.gc.phases.Count -gt 0) { $md.Add('- gcInPhase：' + (($summary.gc.phases | ForEach-Object { $_.phase + '=' + $_.count }) -join ', ')) }
$md.Add('')
$md.Add('## 与 sleepy `/mt` 热点对齐（只读映射）')
$md.Add('')
$md.Add('| sleepy hotspot | phase-trace 桶 | 读法 |')
$md.Add('|---|---|---|')
foreach ($a in $summary.sleepyAlignment) { $md.Add('| ' + $a.sleepyHotspot + ' | ' + $a.mappedBucket + ' | ' + $a.note + ' |') }
$md.Add('')
$md.Add('## 自检')
$md.Add('')
$md.Add(('- headerMatches=' + $summary.checks.headerMatches + '；headerColumns=' + $summary.checks.headerColumns + '；rowsHaveHeaderColumns=' + $summary.checks.rowsHaveHeaderColumns))
$md.Add(('- frameGapAlwaysMinusOne=' + $summary.checks.frameGapAlwaysMinusOne + '；maxPhaseSumDeltaMs=' + $summary.checks.maxPhaseSumDeltaMs))
if ($summary.statusFileUncovered) { $md.Add('- status.uncovered：' + (@($summary.statusFileUncovered) -join ', ')) }
$mdPath = Join-Path $outDir 'summary.md'
[IO.File]::WriteAllLines($mdPath, $md, [Text.UTF8Encoding]::new($false))
$topText = (($summary.longFrames.topPhases | ForEach-Object { $_.phase + ':' + $_.count }) -join ',')
$summaryText = 'PHASE-TRACE-SUMMARY status=' + $summary.status + ' rows=' + $summary.rows + ' gameplay=' + $summary.gameplayRows + ' longFrames=' + $summary.longFrames.count + ' top=' + $topText + ' out=' + $outDir
Write-Output $summaryText
Write-Output ('SUMMARY-JSON ' + $summaryPath)
Write-Output ('SUMMARY-MD ' + $mdPath)

exit 0
