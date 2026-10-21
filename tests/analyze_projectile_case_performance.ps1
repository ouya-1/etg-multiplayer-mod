#requires -Version 7.0
# #23b Tier1 analyzer: projectile-case performance windows (report-only; never a product PASS/FAIL).
# Windows: pre / load / activeLoad / idleLoad / tail. GC frames are listed separately from non-GC.
# Boundary: frameMs is a LateUpdate-to-LateUpdate sample interval, not the labelled Update duration;
# a GC-crossing interval is not a pure GC pause; the synthetic script-overlap case load is a
# controlled diagnostic load, not a default-performance acceptance.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Run,
    [Parameter(Mandatory = $true)][string]$Out,
    [string[]]$Role = @('A','B'),
    [switch]$AllowSingleRole
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if (-not (Test-Path -LiteralPath $Run -PathType Container)) { throw "Run directory missing: $Run" }
$Run = [IO.Path]::GetFullPath($Run)
$Out = [IO.Path]::GetFullPath($Out)
$null = New-Item -ItemType Directory -Path $Out -Force
$invariant = [Globalization.CultureInfo]::InvariantCulture
$requiredCount = 512
$requiredTotal = 2560
$role = @($Role)
$globalReasons = [System.Collections.Generic.List[string]]::new()
$boundary = @(
    'Windows are read from projectile-case-frames.tsv and projectile-case.json; no window is recomputed or widened.',
    'pre = phase==1 rows; load = phase==2 rows with loadFirstFrame<=frame<=loadLastFrame; activeLoad = load rows with worldProjectiles>0; idleLoad = load rows with worldProjectiles==0; tail = phase==3 rows; phase==0 rows are counted but excluded.',
    'GC criterion = (gc0 - startGc0) > 0 inside one interval (interval-open baseline, fixing the old #73/#74 boundary).',
    'Percentiles are nearest-rank (index = ceil(n*p)-1, 4 decimals); no interpolation and no averaging of percentiles.',
    'frameMs is the probe LateUpdate-to-LateUpdate sample interval, not the labelled Update duration; a GC-crossing interval is not a pure GC pause.',
    'B loadSeconds is the observer empty value and is not used; A/B windows are reported separately and are not the same wall-clock window.',
    'The case load is a controlled diagnostic load (script-overlap), not default-performance acceptance (tests/test_projectile_case.ps1:96).',
    'The collisionAndDamageUnmodified field is a fixture constant declaration, not evidence that bullets/effects were not reduced.',
    'run2 Motion profile is INVALID by design (capture-profile-not-performance) and is not a performance input; only run1 Performance feeds the performance table.',
    'activeLoad in the 512x5 native run is about 60 s (not the planned 9 s); report the span the evidence shows and do not substitute the plan expectation for it.'
)

function Read-Json([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    try { return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json) } catch { return $null }
}
function Read-JsonStable([string]$Path) {
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            try {
                $first = Get-Content -LiteralPath $Path -Raw
                Start-Sleep -Milliseconds 20
                $second = Get-Content -LiteralPath $Path -Raw
                if ($first -eq $second -and $first.Trim().Length -gt 0) { return ($first | ConvertFrom-Json) }
            } catch { }
        }
        if ($attempt -lt 3) { Start-Sleep -Milliseconds 200 }
    }
    return $null
}
function Read-Tsv([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    $lines = @(Get-Content -LiteralPath $Path)
    if ($lines.Count -eq 0) { return $null }
    $header = @($lines[0] -split "`t")
    $rows = [System.Collections.Generic.List[object]]::new()
    for ($i = 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Trim().Length -eq 0) { continue }
        $parts = @($lines[$i] -split "`t")
        $item = [ordered]@{}
        for ($c = 0; $c -lt $header.Count; $c++) {
            $item[$header[$c]] = if ($c -lt $parts.Count) { $parts[$c] } else { '' }
        }
        $rows.Add([pscustomobject]$item)
    }
    return [pscustomobject]@{ Header = $header; Rows = $rows }
}
function Get-Sha256([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}
function Get-NearestRank([double[]]$values, [double]$p) {
    if ($null -eq $values -or $values.Count -eq 0) { return $null }
    $sorted = @($values | Sort-Object)
    $index = [math]::Ceiling($sorted.Count * $p) - 1
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $sorted.Count) { $index = $sorted.Count - 1 }
    return [math]::Round($sorted[$index], 4)
}
function Get-Stats($Rows) {
    $list = @($Rows)
    if ($list.Count -eq 0) {
        return [ordered]@{ n = 0; p50 = $null; p95 = $null; p99 = $null; max = $null; over50 = 0; over100 = 0; over150 = 0 }
    }
    $ms = @($list | ForEach-Object { [double]$_.frameMs })
    return [ordered]@{
        n = $list.Count
        p50 = (Get-NearestRank $ms 0.50); p95 = (Get-NearestRank $ms 0.95)
        p99 = (Get-NearestRank $ms 0.99); max = [math]::Round(($ms | Measure-Object -Maximum).Maximum, 4)
        over50 = @($ms | Where-Object { $_ -gt 50 }).Count
        over100 = @($ms | Where-Object { $_ -gt 100 }).Count
        over150 = @($ms | Where-Object { $_ -gt 150 }).Count
    }
}

function Read-CaseFrames([string]$Path, [string]$RoleName, [System.Collections.Generic.List[string]]$Reasons) {
    $tsv = Read-Tsv $Path
    if ($null -eq $tsv) { $Reasons.Add('case-frames-missing:' + $RoleName); return $null }
    $required = @('seconds','phase','frameMs','worldProjectiles','gc0','frame','startTick','endTick','startPhase','endPhase','startGc0')
    $missing = @()
    foreach ($col in $required) { if ($tsv.Header -notcontains $col) { $missing += $col } }
    if ($missing.Count -gt 0) {
        foreach ($col in $missing) { $Reasons.Add('case-frames-missing-column:' + $RoleName + ':' + $col) }
        return $null
    }
    if ($tsv.Rows.Count -eq 0) { $Reasons.Add('case-frames-header-only:' + $RoleName); return $null }
    $rows = [System.Collections.Generic.List[object]]::new()
    $seen = @{}
    $rowNo = 0
    foreach ($r in $tsv.Rows) {
        $rowNo++
        try {
            $seconds = [double]::Parse($r.seconds, $invariant)
            $phase = [int]::Parse($r.phase, $invariant)
            $frameMs = [double]::Parse($r.frameMs, $invariant)
            $count = [int]::Parse($r.worldProjectiles, $invariant)
            $gc0 = [int]::Parse($r.gc0, $invariant)
            $frame = [int]::Parse($r.frame, $invariant)
            $startGc0 = [int]::Parse($r.startGc0, $invariant)
        } catch {
            $Reasons.Add('case-frames-invalid-number:' + $RoleName + ':row' + $rowNo)
            continue
        }
        if ($gc0 -lt $startGc0) { $Reasons.Add('case-frames-gc-counter-regressed:' + $RoleName + ':row' + $rowNo) }
        if ($seen.ContainsKey($frame)) { $Reasons.Add('case-frames-duplicate-frame:' + $RoleName) } else { $seen[$frame] = 1 }
        $rows.Add([pscustomobject]@{
            seconds = $seconds; phase = $phase; frameMs = $frameMs; worldProjectiles = $count
            gc0 = $gc0; frame = $frame; startGc0 = $startGc0
        })
    }
    return $rows
}

function Read-FrameTable([string]$Path, [string]$StatusPath, [string]$RoleName, [System.Collections.Generic.List[string]]$Reasons) {
    $tsv = Read-Tsv $Path
    $status = Read-Json $StatusPath
    if ($null -eq $tsv) { $Reasons.Add('frame-table-missing:' + $RoleName); return $null }
    $expectedHeader = @('seconds','deltaMs','frame','loading','wallClock','clockText','gc0','gc1','gc2','heapBytes','heapSizeBytes')
    if (($tsv.Header -join ',') -ne ($expectedHeader -join ',')) { $Reasons.Add('frame-table-header-only:' + $RoleName) }
    if ($tsv.Rows.Count -eq 0) { $Reasons.Add('frame-table-header-only:' + $RoleName) }
    if ($null -eq $status) { $Reasons.Add('frame-table-status-invalid:' + $RoleName) }
    else {
        if ($status.enabled -ne $true) { $Reasons.Add('frame-table-not-requested:' + $RoleName) }
        if ([int]$status.rows -le 0) { $Reasons.Add('frame-table-header-only:' + $RoleName) }
        if ([string]$status.closeReason -ne 'probe-close') { $Reasons.Add('frame-table-status-invalid:' + $RoleName) }
        if ($tsv.Rows.Count -ne [int]$status.rows) { $Reasons.Add('frame-table-status-invalid:' + $RoleName) }
    }
    $gaps = 0
    $prev = $null
    foreach ($r in $tsv.Rows) {
        try { $f = [int]::Parse($r.frame, $invariant) } catch { continue }
        if ($null -ne $prev -and ($f - $prev) -gt 1) { $gaps++ }
        $prev = $f
    }
    if ($gaps -gt 0) { $Reasons.Add('frame-gaps:' + $RoleName) }
    $heap = @{}
    foreach ($r in $tsv.Rows) {
        try { $heap[[int]::Parse($r.frame, $invariant)] = [double]::Parse($r.heapBytes, $invariant) } catch { }
    }
    return [pscustomobject]@{ Rows = $tsv.Rows; HeapByFrame = $heap; Gaps = $gaps }
}

function Test-CaptureProfile([string]$Path, [string]$RoleName, [System.Collections.Generic.List[string]]$Reasons) {
    $json = Read-Json $Path
    if ($null -eq $json) { $Reasons.Add('capture-profile-missing:' + $RoleName); return $null }
    if ([string]$json.profile -ne 'Performance') { $Reasons.Add('capture-profile-not-performance:' + $RoleName) }
    if (@($json.violations).Count -gt 0) { $Reasons.Add('capture-profile-motion-installed:' + $RoleName + ':violations') }
    foreach ($collector in @($json.collectors)) {
        if ([string]$collector.kind -ne 'heavy') { continue }
        $executed = 0
        if ($null -ne $collector.executed) { foreach ($p in $collector.executed.PSObject.Properties) { $executed += [long]$p.Value } }
        if ($collector.installed -eq $true -or $executed -ne 0 -or [long]$collector.patches -ne 0) {
            $Reasons.Add('capture-profile-motion-installed:' + $RoleName + ':' + [string]$collector.name)
        }
    }
    return $json
}

function Get-CaseValidity($Json, [string]$RoleName, [System.Collections.Generic.List[string]]$Reasons) {
    if ($null -eq $Json) { $Reasons.Add('case-json-missing:' + $RoleName); return }
    if ([string]$Json.role -ne $RoleName) { $Reasons.Add('case-json-invalid:' + $RoleName) }
    if (@('OBSERVED_PENDING_CHECKS','OBSERVED_REVIEW_REQUIRED') -notcontains [string]$Json.status) {
        $Reasons.Add('case-status-failed:' + $RoleName + ':' + [string]$Json.status)
    }
    if ([int]$Json.requestedCount -ne $requiredCount -or [int]$Json.requestedTotal -ne $requiredTotal) { $Reasons.Add('load-request-mismatch') }
    if ([string]$Json.waveMode -ne 'script-overlap') { $Reasons.Add('load-window-unavailable-legacy:' + $RoleName) }
    if ($RoleName -eq 'A') {
        $wavesExpected = if ([int]$Json.requestedCount -gt 0) { [int]([math]::Floor([int]$Json.requestedTotal / [int]$Json.requestedCount)) } else { -1 }
        if ($null -ne $Json.waveCount -and ([int]$Json.waveCount -ne $wavesExpected)) { $Reasons.Add('load-waves-incomplete:A') }
        if ($null -ne $Json.overlapTransitions -and ([int]$Json.overlapTransitions -ne ($wavesExpected - 1))) { $Reasons.Add('load-overlap-incomplete:A') }
        if ($null -ne $Json.sourceCreated -and ([int]$Json.sourceCreated -ne $requiredTotal)) { $Reasons.Add('load-created-mismatch:A') }
        if ($null -ne $Json.peakConcurrentBullets -and ([int]$Json.peakConcurrentBullets -lt $requiredCount)) { $Reasons.Add('load-peak-below-wave:A') }
        if ($Json.scheduleInterrupted -eq $true) { $Reasons.Add('load-schedule-interrupted:A') }
    }
    if ($null -eq $Json.loadPeakCount -or ([int]$Json.loadPeakCount -lt $requiredCount)) { $Reasons.Add('load-peak-below-wave:' + $RoleName) }
    if ($Json.loadDrained -ne $true -or ($null -ne $Json.drained -and [int]$Json.drained -ne 0)) { $Reasons.Add('load-not-drained:' + $RoleName) }
    if ($Json.loadCompleteObserved -ne $true -or -not [string]::IsNullOrEmpty([string]$Json.loadCompletePending)) { $Reasons.Add('load-complete-not-observed:' + $RoleName) }
    if ($null -eq $Json.loadFirstFrame -or $null -eq $Json.loadLastFrame -or [int]$Json.loadFirstFrame -gt [int]$Json.loadLastFrame) { $Reasons.Add('load-window-empty:' + $RoleName) }
    if ($null -eq $Json.loadFrames -or [int]$Json.loadFrames -le 0) { $Reasons.Add('load-window-empty:' + $RoleName) }
    elseif ([int]$Json.loadFrames -lt 60) { $Reasons.Add('load-window-too-short:' + $RoleName) }
    if ([int]$Json.frameObservationDrops -ne 0) { $Reasons.Add('frame-observations-dropped:' + $RoleName) }
    if ($Json.collisionAndDamageUnmodified -ne $true) { $Reasons.Add('case-collision-damage-modified:' + $RoleName) }
}

function Get-WindowMetrics($Rows, [hashtable]$HeapByFrame) {
    $list = @($Rows)
    $phaseComposition = [ordered]@{ phase0 = 0; phase1 = 0; phase2 = 0; phase3 = 0 }
    foreach ($r in $list) {
        if ($r.phase -ge 0 -and $r.phase -le 3) { $phaseComposition[('phase' + $r.phase)]++ }
    }
    $gc = @($list | Where-Object { ([double]$_.gc0 - [double]$_.startGc0) -gt 0 })
    $nonGc = @($list | Where-Object { ([double]$_.gc0 - [double]$_.startGc0) -le 0 })
    $seconds = $null
    if ($list.Count -gt 1) { $seconds = [math]::Round(($list[$list.Count - 1].seconds - $list[0].seconds), 4) }
    $gcCollections = 0
    foreach ($r in $gc) { $gcCollections += ([int]$r.gc0 - [int]$r.startGc0) }
    $heapSlope = $null
    if ($list.Count -gt 1 -and $null -ne $seconds -and $seconds -gt 0) {
        $firstFrame = [int]$list[0].frame
        $lastFrame = [int]$list[$list.Count - 1].frame
        if ($HeapByFrame.ContainsKey($firstFrame) -and $HeapByFrame.ContainsKey($lastFrame)) {
            $heapSlope = [math]::Round((($HeapByFrame[$lastFrame] - $HeapByFrame[$firstFrame]) / 1048576.0) / $seconds, 4)
        }
    }
    $counts = @($list | ForEach-Object { [int]$_.worldProjectiles })
    $notes = @()
    if ($list.Count -lt 60) { $notes += 'window-too-short' }
    return [ordered]@{
        n = $list.Count
        seconds = $seconds
        firstFrame = if ($list.Count -gt 0) { [int]$list[0].frame } else { $null }
        lastFrame = if ($list.Count -gt 0) { [int]$list[$list.Count - 1].frame } else { $null }
        phaseComposition = $phaseComposition
        all = (Get-Stats $list)
        nonGc = (Get-Stats $nonGc)
        gc = (Get-Stats $gc)
        gcFrames = $gc.Count
        gcCollections = $gcCollections
        worldProjectilesPeak = if ($counts.Count -gt 0) { ($counts | Measure-Object -Maximum).Maximum } else { $null }
        worldProjectilesMean = if ($counts.Count -gt 0) { [math]::Round(($counts | Measure-Object -Average).Average, 4) } else { $null }
        heapMBps = $heapSlope
        notes = $notes
    }
}

function Compare-WindowValue($a, $b, [string]$Field) {
    $av = $a.$Field; $bv = $b.$Field
    if ($null -eq $av -or $null -eq $bv) { return $null }
    return [math]::Round([double]$bv - [double]$av, 4)
}

# ---- global result.json ----
$resultJson = Read-JsonStable (Join-Path $Run 'result.json')
if ($null -eq $resultJson) { $globalReasons.Add('result-json-missing') }
else {
    if ([string]$resultJson.status -ne 'PASS') { $globalReasons.Add('result-json-invalid:status') }
    if ([int]$resultJson.launched -ne 2) { $globalReasons.Add('result-json-invalid:launched') }
    $failureItems = @($resultJson.failure | Where-Object { $null -ne $_ -and ([string]$_).Trim().Length -gt 0 })
    if ($failureItems.Count -gt 0) { $globalReasons.Add('result-json-invalid:failure') }
    if ([string]$resultJson.installedHash -notlike 'EAD3F985*') { $globalReasons.Add('result-json-invalid:installedHash') }
}
if ($role.Count -eq 1 -and -not $AllowSingleRole) { $globalReasons.Add('single-role-not-allowed') }

$roleResults = [ordered]@{}
$allRoleReasons = [System.Collections.Generic.List[string]]::new()
foreach ($roleName in $role) {
    $roleDir = Join-Path $Run $roleName
    $reasons = [System.Collections.Generic.List[string]]::new()
    $caseJson = Read-Json (Join-Path $roleDir 'projectile-case.json')
    Get-CaseValidity $caseJson $roleName $reasons
    $frames = Read-CaseFrames (Join-Path $roleDir 'projectile-case-frames.tsv') $roleName $reasons
    $frameTable = Read-FrameTable (Join-Path $roleDir 'frame-times.tsv') (Join-Path $roleDir 'frame-times-status.json') $roleName $reasons
    $capture = Test-CaptureProfile (Join-Path $roleDir 'capture-profile.json') $roleName $reasons
    $windows = [ordered]@{ pre = $null; load = $null; activeLoad = $null; idleLoad = $null; tail = $null }
    $excludedPostCase = 0
    if ($null -ne $frames -and $null -ne $caseJson -and $null -ne $frameTable) {
        $loadFirst = [int]$caseJson.loadFirstFrame
        $loadLast = [int]$caseJson.loadLastFrame
        $pre = @($frames | Where-Object { $_.phase -eq 1 })
        $load = @($frames | Where-Object { $_.phase -eq 2 -and $_.frame -ge $loadFirst -and $_.frame -le $loadLast })
        $active = @($load | Where-Object { $_.worldProjectiles -gt 0 })
        $idle = @($load | Where-Object { $_.worldProjectiles -eq 0 })
        $tail = @($frames | Where-Object { $_.phase -eq 3 })
        $excludedPostCase = @($frames | Where-Object { $_.phase -eq 0 }).Count
        if ($active.Count -eq 0) { $reasons.Add('active-load-empty:' + $roleName) }
        $windows.pre = Get-WindowMetrics $pre $frameTable.HeapByFrame
        $windows.load = Get-WindowMetrics $load $frameTable.HeapByFrame
        $windows.activeLoad = Get-WindowMetrics $active $frameTable.HeapByFrame
        $windows.idleLoad = Get-WindowMetrics $idle $frameTable.HeapByFrame
        $windows.tail = Get-WindowMetrics $tail $frameTable.HeapByFrame
        if ($null -ne $caseJson.loadFrames -and $windows.load.n -ne [int]$caseJson.loadFrames) {
            $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadFrames')
        }
        if ($null -ne $caseJson.loadP50Ms -and [math]::Abs([double]$caseJson.loadP50Ms - [double]$windows.load.all.p50) -gt 0.0001) { $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadP50Ms') }
        if ($null -ne $caseJson.loadP95Ms -and [math]::Abs([double]$caseJson.loadP95Ms - [double]$windows.load.all.p95) -gt 0.0001) { $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadP95Ms') }
        if ($null -ne $caseJson.loadP99Ms -and [math]::Abs([double]$caseJson.loadP99Ms - [double]$windows.load.all.p99) -gt 0.0001) { $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadP99Ms') }
        if ($null -ne $caseJson.loadMaximumMs -and [math]::Abs([double]$caseJson.loadMaximumMs - [double]$windows.load.all.max) -gt 0.0001) { $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadMaximumMs') }
        if ($null -ne $caseJson.loadFramesOver50 -and [int]$caseJson.loadFramesOver50 -ne $windows.load.all.over50) { $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadFramesOver50') }
        if ($null -ne $caseJson.loadFramesOver100 -and [int]$caseJson.loadFramesOver100 -ne $windows.load.all.over100) { $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadFramesOver100') }
        if ($null -ne $caseJson.loadPeakCount -and $windows.load.worldProjectilesPeak -ne [int]$caseJson.loadPeakCount) { $reasons.Add('evidence-tsv-mismatch:' + $roleName + ':loadPeakCount') }
    }
    $verdict = if ($reasons.Count -eq 0) { 'VALID' } else { 'INVALID' }
    foreach ($reason in $reasons) { $allRoleReasons.Add($reason) }
    $roleResults[$roleName] = [ordered]@{
        role = $roleName
        roleDir = $roleDir
        validity = [ordered]@{ verdict = $verdict; reasons = @($reasons) }
        windows = $windows
        excludedPostCaseRows = $excludedPostCase
        loadSecondsEvidence = if ($roleName -eq 'A') { $caseJson.loadSeconds } else { $null }
        captureProfileProfile = if ($null -ne $capture) { [string]$capture.profile } else { $null }
        frameGaps = if ($null -ne $frameTable) { $frameTable.Gaps } else { $null }
        frameRows = if ($null -ne $frameTable) { $frameTable.Rows.Count } else { 0 }
    }
}

$overallReasons = @($globalReasons) + @($allRoleReasons)
$overallValid = ($overallReasons.Count -eq 0)
$comparison = [ordered]@{
    status = 'INVALID'; nonGcP95Delta = $null; nonGcP99Delta = $null
    nonGcOver50Delta = $null; nonGcOver100Delta = $null
    clientOnlyNonGcOver100 = $null; clientOnlyNonGcOver50 = $null
    gcCrossingFramesDelta = $null; heapSlopeDelta = $null
    windowDeltas = [ordered]@{}; finding = 'INVALID'; gcDominated = $false
}
if ($overallValid -and $role.Count -ge 2) {
    $a = $roleResults[$role[0]]
    $b = $roleResults[$role[1]]
    $aActive = $a.windows.activeLoad
    $bActive = $b.windows.activeLoad
    $comparison.status = 'COMPARABLE'
    $comparison.nonGcP95Delta = Compare-WindowValue $aActive.nonGc $bActive.nonGc 'p95'
    $comparison.nonGcP99Delta = Compare-WindowValue $aActive.nonGc $bActive.nonGc 'p99'
    $comparison.nonGcOver50Delta = [int]$bActive.nonGc.over50 - [int]$aActive.nonGc.over50
    $comparison.nonGcOver100Delta = [int]$bActive.nonGc.over100 - [int]$aActive.nonGc.over100
    $comparison.clientOnlyNonGcOver100 = [math]::Max(0, [int]$comparison.nonGcOver100Delta)
    $comparison.clientOnlyNonGcOver50 = [math]::Max(0, [int]$comparison.nonGcOver50Delta)
    $comparison.gcCrossingFramesDelta = [int]$bActive.gcFrames - [int]$aActive.gcFrames
    if ($null -ne $aActive.heapMBps -and $null -ne $bActive.heapMBps) {
        $comparison.heapSlopeDelta = [math]::Round([double]$bActive.heapMBps - [double]$aActive.heapMBps, 4)
    }
    foreach ($roleName in $role) {
        $w = $roleResults[$roleName].windows
        $deltas = [ordered]@{}
        if ($null -ne $w.load.all.p99 -and $null -ne $w.tail.all.p99) { $deltas.loadP99MinusTailP99 = [math]::Round($w.load.all.p99 - $w.tail.all.p99, 4) }
        if ($null -ne $w.activeLoad.all.p99 -and $null -ne $w.idleLoad.all.p99) { $deltas.activeLoadP99MinusIdleLoadP99 = [math]::Round($w.activeLoad.all.p99 - $w.idleLoad.all.p99, 4) }
        if ($null -ne $w.activeLoad.all.p99 -and $null -ne $w.tail.all.p99) { $deltas.activeLoadP99MinusTailP99 = [math]::Round($w.activeLoad.all.p99 - $w.tail.all.p99, 4) }
        $deltas.activeLoadNonGcOver100MinusTailNonGcOver100 = [int]$w.activeLoad.nonGc.over100 - [int]$w.tail.nonGc.over100
        $deltas.activeLoadNonGcOver50MinusIdleLoadNonGcOver50 = [int]$w.activeLoad.nonGc.over50 - [int]$w.idleLoad.nonGc.over50
        if ($null -ne $w.load.all.p99 -and $null -ne $w.pre.all.p99) { $deltas.loadP99MinusPreP99 = [math]::Round($w.load.all.p99 - $w.pre.all.p99, 4) }
        $comparison.windowDeltas[$roleName] = $deltas
    }
    if ([int]$aActive.nonGc.n -eq 0 -and [int]$bActive.nonGc.n -eq 0) {
        $comparison.finding = 'NONGC_SAMPLES_EMPTY'
    } elseif ($comparison.clientOnlyNonGcOver100 -gt 0 -or
              ($comparison.clientOnlyNonGcOver50 -ge 3 -and $null -ne $comparison.nonGcP99Delta -and $comparison.nonGcP99Delta -ge 16.7)) {
        $comparison.finding = 'CLIENT_ONLY_NONGC_LONG_FRAMES'
    } else {
        $comparison.finding = 'NO_CLIENT_ONLY_NONGC_LONG_FRAMES_IN_WINDOW'
    }
    $comparison.gcDominated = ($bActive.all.over100 -gt 0 -and $bActive.gc.over100 -eq $bActive.all.over100)
} elseif ($overallValid -and $role.Count -eq 1) {
    $comparison.status = 'SINGLE_ROLE'
    $comparison.finding = 'SINGLE_ROLE'
}

$verdict = if ($overallValid) { 'VALID' } else { 'INVALID' }
$output = [ordered]@{
    schema = 1
    analyzer = 'analyze_projectile_case_performance.ps1'
    generatedUtc = (Get-Date).ToUniversalTime().ToString('o')
    run = $Run
    roles = @($role)
    validity = [ordered]@{ verdict = $verdict; reasons = @($overallReasons) }
    boundary = @($boundary)
    rolesMetrics = $roleResults
    comparison = $comparison
    inputs = [ordered]@{
        analyzerSha256 = (Get-Sha256 $PSCommandPath)
        caseJson = @($role | ForEach-Object { [ordered]@{ role = $_; sha256 = (Get-Sha256 (Join-Path (Join-Path $Run $_) 'projectile-case.json')) } })
        caseFrames = @($role | ForEach-Object { [ordered]@{ role = $_; sha256 = (Get-Sha256 (Join-Path (Join-Path $Run $_) 'projectile-case-frames.tsv')) } })
        frameTimes = @($role | ForEach-Object { [ordered]@{ role = $_; sha256 = (Get-Sha256 (Join-Path (Join-Path $Run $_) 'frame-times.tsv')) } })
        frameStatus = @($role | ForEach-Object { [ordered]@{ role = $_; sha256 = (Get-Sha256 (Join-Path (Join-Path $Run $_) 'frame-times-status.json')) } })
        captureProfile = @($role | ForEach-Object { [ordered]@{ role = $_; sha256 = (Get-Sha256 (Join-Path (Join-Path $Run $_) 'capture-profile.json')) } })
        resultJson = (Get-Sha256 (Join-Path $Run 'result.json'))
    }
}
$output | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'performance-analysis.json') -Encoding utf8NoBOM

$md = [System.Collections.Generic.List[string]]::new()
$md.Add('# #23b projectile-case performance analysis')
$md.Add('')
$md.Add(('- Run: ' + $Run))
$md.Add(('- Verdict: **' + $verdict + '**'))
$md.Add('')
$md.Add('## Boundary')
foreach ($item in $boundary) { $md.Add(('- ' + $item)) }
$md.Add('')
$md.Add('| role | window | n | p50 | p95 | p99 | max | >50 | >100 | >150 | GC frames | GC collections | world peak | heap MB/s | notes |')
$md.Add('|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|')
foreach ($roleName in $role) {
    foreach ($windowName in @('pre','load','activeLoad','idleLoad','tail')) {
        $w = $roleResults[$roleName].windows[$windowName]
        if ($null -eq $w) { continue }
        $md.Add(('| ' + $roleName + ' | ' + $windowName + ' | ' + $w.n + ' | ' + $w.all.p50 + ' | ' + $w.all.p95 + ' | ' + $w.all.p99 + ' | ' + $w.all.max + ' | ' + $w.all.over50 + ' | ' + $w.all.over100 + ' | ' + $w.all.over150 + ' | ' + $w.gcFrames + ' | ' + $w.gcCollections + ' | ' + $w.worldProjectilesPeak + ' | ' + $w.heapMBps + ' | ' + ($w.notes -join ',') + ' |'))
    }
}
$md.Add('')
$md.Add('## Non-GC subset (same windows)')
$md.Add('| role | window | n | p50 | p95 | p99 | max | >50 | >100 | >150 |')
$md.Add('|---|---|---|---|---|---|---|---|---|---|')
foreach ($roleName in $role) {
    foreach ($windowName in @('pre','load','activeLoad','idleLoad','tail')) {
        $w = $roleResults[$roleName].windows[$windowName]
        if ($null -eq $w) { continue }
        $md.Add(('| ' + $roleName + ' | ' + $windowName + ' | ' + $w.nonGc.n + ' | ' + $w.nonGc.p50 + ' | ' + $w.nonGc.p95 + ' | ' + $w.nonGc.p99 + ' | ' + $w.nonGc.max + ' | ' + $w.nonGc.over50 + ' | ' + $w.nonGc.over100 + ' | ' + $w.nonGc.over150 + ' |'))
    }
}
$md.Add('')
$md.Add('## A/B comparison')
$md.Add(('- status: ' + $comparison.status))
$md.Add(('- nonGcP95Delta: ' + $comparison.nonGcP95Delta + '; nonGcP99Delta: ' + $comparison.nonGcP99Delta + '; nonGcOver50Delta: ' + $comparison.nonGcOver50Delta + '; nonGcOver100Delta: ' + $comparison.nonGcOver100Delta))
$md.Add(('- clientOnlyNonGcOver100: ' + $comparison.clientOnlyNonGcOver100 + '; clientOnlyNonGcOver50: ' + $comparison.clientOnlyNonGcOver50 + '; gcCrossingFramesDelta: ' + $comparison.gcCrossingFramesDelta + '; heapSlopeDelta: ' + $comparison.heapSlopeDelta))
$md.Add(('- finding: ' + $comparison.finding + '; gcDominated: ' + $comparison.gcDominated))
foreach ($roleName in @($comparison.windowDeltas.Keys)) {
    $md.Add(('- windowDeltas[' + $roleName + ']: ' + (($comparison.windowDeltas[$roleName].GetEnumerator() | ForEach-Object { $_.Key + '=' + $_.Value }) -join '; ')))
}
$md.Add('')
$md.Add('## Validity reasons')
if ($overallReasons.Count -eq 0) { $md.Add('- none') } else { foreach ($reason in $overallReasons) { $md.Add(('- ' + $reason)) } }
$md | Set-Content -LiteralPath (Join-Path $Out 'performance-analysis.md') -Encoding utf8NoBOM

Write-Output ('PROJECTILE-CASE-PERFORMANCE ' + $verdict + ' run=' + $Run)
if ($overallValid) { exit 0 }
exit 2
