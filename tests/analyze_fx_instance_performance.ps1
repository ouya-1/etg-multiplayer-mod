#requires -Version 7.0
# #23c instance-FX window analyzer (report-only; never a product PASS/FAIL).
# Per case it writes performance-analysis-<case>.json|.md (frame windows, nearest-rank percentiles,
# GC/non-GC split, three activity layers) and trajectory-analysis-<case>.json|.md (load/lifecycle and
# cross-vs-primary consistency; no percentile is ever mixed into the trajectory table).
# Boundary: frameMs is a LateUpdate-to-LateUpdate sample interval, not the labelled Update duration;
# a GC-crossing interval is not a pure GC pause. FX cross tables carry no startGc0/startPhase/endPhase,
# so phase attribution is the closed phase column and GC is an adjacent frame-times counter increase on
# the analysis sequence (only its first row is baseline-unknown).
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidateSet('black-hole-base-field','helicopter-lightning-chain','raiden-multitarget-beam','trail-zone-delayed-hit','tachyon-endpoint-reverse')][string]$Case,
    [Parameter(Mandatory = $true)][string]$Run,
    [Parameter(Mandatory = $true)][string]$Out,
    [string[]]$Role = @('A','B'),
    [switch]$AllowSingleRole,
    [ValidateSet('smoke','evidence')][string]$Mode = 'smoke',
    [string]$ExpectedInstalledHash = '9C2A8FB00460ABE3DB907D5406B7573B613D64F01F4857324001D8EFAFA0EC39',
    [string]$ExpectedProductSha256 = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$inv = [Globalization.CultureInfo]::InvariantCulture
$tab = [string][char]9
$Run = [IO.Path]::GetFullPath($Run)
$Out = [IO.Path]::GetFullPath($Out)
if (-not (Test-Path -LiteralPath $Run -PathType Container)) { throw "Run directory missing: $Run" }
$null = New-Item -ItemType Directory -Path $Out -Force
$minRoleTableRows = 600

$caseRegistry = @{
    'black-hole-base-field'      = @{ cross='blackhole-frames.tsv'; activityKind='loadTable'; activityTable='blackhole-load.tsv'; activityColumns=@('fields','incoming','debris'); noFieldColumns=@('fields','incoming'); debrisColumn='debris'; replicaColumn='worldProjectiles'; trajectory=@('fields[].samplePoints'); loadTier=$true; activityLabel='fieldsPlusIncomingPlusDebris' }
    'helicopter-lightning-chain' = @{ cross='helicopter-lightning-frames.tsv'; activityKind='crossColumn'; activityColumn='worldProjectiles'; trajectory=@('chains[].nodes[].motionRows'); loadTier=$false; activityLabel='liveNodes' }
    'raiden-multitarget-beam'    = @{ cross='raiden-beam-frames.tsv'; activityKind=$null; trajectory=@('raiden-geometry.tsv'); loadTier=$false }
    'trail-zone-delayed-hit'     = @{ cross='trail-zone-frames.tsv'; activityKind=$null; trajectory=@('zones'); loadTier=$false }
    'tachyon-endpoint-reverse'   = @{ cross='tachyon-frames.tsv'; activityKind=$null; trajectory=@(); loadTier=$false }
}
$spec = $caseRegistry[$Case]
if ($null -eq $spec) { throw "unknown case: $Case" }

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
    $header = @($lines[0] -split $tab)
    $rows = [System.Collections.Generic.List[object]]::new()
    for ($i = 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Trim().Length -eq 0) { continue }
        $parts = @($lines[$i] -split $tab)
        $item = [ordered]@{}
        for ($c = 0; $c -lt $header.Count; $c++) { $item[$header[$c]] = if ($c -lt $parts.Count) { $parts[$c] } else { '' } }
        $rows.Add([pscustomobject]$item)
    }
    return [pscustomobject]@{ Header = $header; Rows = $rows }
}
function Get-Sha256([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}
function Get-NearestRank([double[]]$Values, [double]$P) {
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    $index = [math]::Ceiling($sorted.Count * $P) - 1
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $sorted.Count) { $index = $sorted.Count - 1 }
    return [math]::Round($sorted[$index], 4)
}
function Get-Stats($Rows) {
    $list = @($Rows)
    if ($list.Count -eq 0) { return [ordered]@{ n=0; p50=$null; p95=$null; p99=$null; max=$null; over50=0; over100=0; over150=0 } }
    $ms = @($list | ForEach-Object { [double]$_.ms })
    return [ordered]@{
        n=$list.Count
        p50=(Get-NearestRank $ms 0.50); p95=(Get-NearestRank $ms 0.95); p99=(Get-NearestRank $ms 0.99)
        max=[math]::Round((($ms | Measure-Object -Maximum).Maximum), 4)
        over50=@($ms | Where-Object { $_ -gt 50 }).Count
        over100=@($ms | Where-Object { $_ -gt 100 }).Count
        over150=@($ms | Where-Object { $_ -gt 150 }).Count
    }
}
function Add-Reason($List, [string]$Code, [string]$Detail) { $List.Add([ordered]@{ code=$Code; detail=$Detail }) }
function Test-ExpectedHash([string]$Value, [string]$Expected) {
    if ([string]::IsNullOrEmpty($Value) -or [string]::IsNullOrEmpty($Expected)) { return $false }
    if ($Expected.Length -ge 40) { return ($Value -ieq $Expected) }
    return ($Value.Length -ge $Expected.Length -and $Value.Substring(0, $Expected.Length) -ieq $Expected)
}

# ---------------- result.json / identity ----------------
$globalReasons = [System.Collections.Generic.List[object]]::new()
$resultJson = Read-JsonStable (Join-Path $Run 'result.json')
if ($null -eq $resultJson) { Add-Reason $globalReasons 'run-not-pass' 'result.json-missing' }
else {
    if ([string]$resultJson.status -ne 'PASS') { Add-Reason $globalReasons 'run-not-pass' ('status=' + [string]$resultJson.status) }
    if ([int]$resultJson.launched -ne 2) { Add-Reason $globalReasons 'run-not-pass' ('launched=' + [string]$resultJson.launched) }
    if (-not [string]::IsNullOrEmpty([string]$resultJson.failure)) { Add-Reason $globalReasons 'run-not-pass' 'failure-not-empty' }
}
$installedHash = if ($null -ne $resultJson) { [string]$resultJson.installedHash } else { '' }
$productHash = if ($null -ne $resultJson) { [string]$resultJson.productHash } else { '' }
$identityBlocked = $false
if ($Mode -eq 'evidence') {
    if ($ExpectedProductSha256 -notmatch '^[0-9A-Fa-f]{64}$') {
        Add-Reason $globalReasons 'identity-expected-missing' ('expectedProductSha256=' + $ExpectedProductSha256)
        $identityBlocked = $true
    } elseif ([string]::IsNullOrEmpty($installedHash) -or [string]::IsNullOrEmpty($productHash)) {
        Add-Reason $globalReasons 'identity-missing' ('installed=' + $installedHash + ' product=' + $productHash)
        $identityBlocked = $true
    } else {
        if ($installedHash -ine $productHash) { Add-Reason $globalReasons 'identity-mismatch' 'installedHash!=productHash' }
        if ($installedHash -ine $ExpectedProductSha256) { Add-Reason $globalReasons 'identity-mismatch' ('installedHash=' + $installedHash) }
        if ($ExpectedInstalledHash.Length -ge 40 -and $installedHash -ine $ExpectedInstalledHash) { Add-Reason $globalReasons 'identity-mismatch' ('expectedInstalledHash=' + $ExpectedInstalledHash) }
    }
}
if ($Role.Count -eq 1 -and -not $AllowSingleRole) { Add-Reason $globalReasons 'single-role-not-allowed' '' }

function Read-CaptureProfile([string]$Dir, $Reasons, $Uncovered) {
    $json = Read-Json (Join-Path $Dir 'capture-profile.json')
    if ($null -eq $json) { $Uncovered.Add('capture-profile-missing'); return $null }
    if ([string]$json.profile -ne 'Performance') { Add-Reason $Reasons 'capture-profile-not-performance' ([string]$json.profile) }
    if (@($json.violations).Count -gt 0) { Add-Reason $Reasons 'capture-profile-not-performance' 'violations' }
    foreach ($collector in @($json.collectors)) {
        if ($null -eq $collector) { continue }
        if ([string]$collector.kind -ne 'heavy') { continue }
        $executed = 0
        if ($null -ne $collector.executed) { foreach ($property in $collector.executed.PSObject.Properties) { $executed += [long]$property.Value } }
        if ($collector.installed -eq $true -or $executed -ne 0 -or [long]$collector.patches -ne 0) { Add-Reason $Reasons 'capture-profile-not-performance' ('heavy:' + [string]$collector.name) }
    }
    if ($null -ne $json.mode -and -not [string]::IsNullOrEmpty([string]$json.mode.projectileInstance) -and [string]$json.mode.projectileInstance -ne $Case) {
        Add-Reason $Reasons 'capture-profile-not-performance' ('instance=' + [string]$json.mode.projectileInstance)
    }
    return $json
}

function Read-FrameTable([string]$Dir, [string]$RoleName, $Reasons, $Uncovered, $Notes) {
    $tsv = Read-Tsv (Join-Path $Dir 'frame-times.tsv')
    if ($null -eq $tsv) { $Uncovered.Add('role-table-missing:frame-times.tsv'); return $null }
    foreach ($column in @('seconds','deltaMs','frame','gc0')) {
        if ($tsv.Header -notcontains $column) { Add-Reason $Reasons 'case-frames-missing-column' ('frame-times:' + $column); return $null }
    }
    $hasGc1 = $tsv.Header -contains 'gc1'
    $hasGc2 = $tsv.Header -contains 'gc2'
    $hasHeap = $tsv.Header -contains 'heapBytes'
    $byFrame = @{}
    foreach ($row in $tsv.Rows) {
        try {
            $frame = [int]::Parse($row.frame, $inv)
            $byFrame[$frame] = [pscustomobject]@{
                frame = $frame
                seconds = [double]::Parse($row.seconds, $inv)
                deltaMs = [double]::Parse($row.deltaMs, $inv)
                gc0 = [int]::Parse($row.gc0, $inv)
                gc1 = if ($hasGc1) { [int]::Parse($row.gc1, $inv) } else { $null }
                gc2 = if ($hasGc2) { [int]::Parse($row.gc2, $inv) } else { $null }
                heapBytes = if ($hasHeap) { [double]::Parse($row.heapBytes, $inv) } else { $null }
            }
        } catch { Add-Reason $Reasons 'case-frames-invalid-number' ('frame-times:' + $RoleName); return $null }
    }
    if ($byFrame.Count -eq 0) { $Uncovered.Add('role-table-missing:frame-times.tsv:header-only'); return $null }
    if ($byFrame.Count -lt $minRoleTableRows) { $Notes.Add('role-table-too-short:frame-times:n=' + $byFrame.Count) }
    if (-not $hasGc1 -or -not $hasGc2) { $Notes.Add('frame-table-gc-columns-partial:gc1=' + $hasGc1 + ':gc2=' + $hasGc2) }
    if (-not $hasHeap) { $Notes.Add('frame-table-heap-missing') }
    return [pscustomobject]@{ ByFrame=$byFrame; HasGc1=$hasGc1; HasGc2=$hasGc2; HasHeap=$hasHeap }
}

function Read-CrossTable([string]$Dir, [string]$RoleName, $Reasons, $Uncovered, $Notes) {
    $tsv = Read-Tsv (Join-Path $Dir $spec.cross)
    if ($null -eq $tsv) { $Uncovered.Add('role-table-missing:' + $spec.cross); return $null }
    foreach ($column in @('seconds','phase','frameMs','worldProjectiles','gc0','frame')) {
        if ($tsv.Header -notcontains $column) { Add-Reason $Reasons 'case-frames-missing-column' ($spec.cross + ':' + $column); return $null }
    }
    if ($tsv.Rows.Count -eq 0) { $Uncovered.Add('role-table-missing:' + $spec.cross + ':header-only'); return $null }
    $rows = [System.Collections.Generic.List[object]]::new()
    $seen = @{}
    $duplicates = 0
    $previousFrame = $null
    $frameGaps = 0
    foreach ($row in $tsv.Rows) {
        try {
            $frame = [int]::Parse($row.frame, $inv)
            $item = [pscustomobject]@{
                frame = $frame
                phase = [int]::Parse($row.phase, $inv)
                seconds = [double]::Parse($row.seconds, $inv)
                frameMs = [double]::Parse($row.frameMs, $inv)
                worldProjectiles = [int]::Parse($row.worldProjectiles, $inv)
                gc0 = [int]::Parse($row.gc0, $inv)
            }
        } catch { Add-Reason $Reasons 'case-frames-invalid-number' ($spec.cross + ':' + $RoleName); return $null }
        if ($seen.ContainsKey($frame)) { $duplicates++ } else { $seen[$frame] = $true }
        if ($null -ne $previousFrame -and ($frame - $previousFrame) -gt 1) { $frameGaps++ }
        $previousFrame = $frame
        $rows.Add($item)
    }
    if ($duplicates -gt 0) { Add-Reason $Reasons 'case-frames-duplicate-frame' ($RoleName + ':' + $duplicates) }
    if ($frameGaps -gt 0) { Add-Reason $Reasons 'frame-gaps' ($RoleName + ':' + $frameGaps) }
    if ($rows.Count -lt $minRoleTableRows) { $Notes.Add('role-table-too-short:' + $spec.cross + ':n=' + $rows.Count) }
    return $rows
}

function Read-Activity([string]$Dir, $CrossRows, $Reasons, $Uncovered, $Declared, $Notes) {
    if ($null -eq $spec.activityKind) { $Declared.Add('activity-source-unavailable:no-source'); return $null }
    $phase2Rows = @($CrossRows | Where-Object { $_.phase -eq 2 })
    $phase2Frames = @($phase2Rows | ForEach-Object { $_.frame })
    $activity = @{}
    $noFieldOrIncoming = @{}
    $debris = @{}
    $replicaPresent = 0
    if ($spec.activityKind -eq 'crossColumn') {
        $noFieldOrIncoming = $null
        foreach ($row in $phase2Rows) {
            $activity[$row.frame] = [double]$row.worldProjectiles
            if ($row.worldProjectiles -gt 0) { $replicaPresent++ }
        }
    } else {
        $tsv = Read-Tsv (Join-Path $Dir $spec.activityTable)
        if ($null -eq $tsv) { $Uncovered.Add('activity-source-missing:' + $spec.activityTable); return $null }
        foreach ($column in @('seconds') + $spec.activityColumns) {
            if ($tsv.Header -notcontains $column) { $Uncovered.Add('activity-source-missing:' + $spec.activityTable + ':' + $column); return $null }
        }
        $joined = $null
        if ($tsv.Header -contains 'frame') {
            $joined = @{}
            foreach ($row in $tsv.Rows) { $joined[[int]::Parse($row.frame, $inv)] = $row }
            $byFrame = @{}
            foreach ($row in $phase2Rows) { if ($joined.ContainsKey($row.frame)) { $byFrame[$row.frame] = $joined[$row.frame] } }
            $joined = $byFrame
        } else {
            $loadSeconds = @($tsv.Rows | ForEach-Object { [double]::Parse($_.seconds, $inv) })
            $crossSeconds = @($phase2Rows | ForEach-Object { [double]$_.seconds })
            $trusted = ($tsv.Rows.Count -eq $phase2Rows.Count)
            $monotonic = $true
            for ($i = 1; $i -lt $loadSeconds.Count; $i++) { if ($loadSeconds[$i] -le $loadSeconds[$i-1]) { $monotonic = $false } }
            for ($i = 1; $i -lt $crossSeconds.Count; $i++) { if ($crossSeconds[$i] -le $crossSeconds[$i-1]) { $monotonic = $false } }
            if ($trusted -and $monotonic -and $loadSeconds.Count -gt 0) {
                $offset = $crossSeconds[0] - $loadSeconds[0]
                $mid = [int][math]::Floor(($loadSeconds.Count - 1) / 2)
                $last = $loadSeconds.Count - 1
                foreach ($index in @(0, $mid, $last)) {
                    $drift = [math]::Abs(($crossSeconds[$index] - $loadSeconds[$index]) - $offset)
                    if ($drift -gt 0.05) { $trusted = $false }
                }
                if ($trusted) { $Notes.Add(('activity-join:row-order offset=' + [math]::Round($offset, 4) + 's')) }
            }
            if (-not $trusted) { $Uncovered.Add('activity-join-untrusted:' + $spec.activityTable); return $null }
            $joined = @{}
            for ($i = 0; $i -lt $phase2Rows.Count; $i++) { $joined[$phase2Rows[$i].frame] = $tsv.Rows[$i] }
        }
        foreach ($frame in $joined.Keys) {
            $row = $joined[$frame]
            $sum = 0.0
            foreach ($column in $spec.activityColumns) { $sum += [double]::Parse($row.PSObject.Properties[$column].Value, $inv) }
            $activity[$frame] = $sum
            if ($null -ne $spec.noFieldColumns) {
                $noField = 0.0
                foreach ($column in $spec.noFieldColumns) { $noField += [double]::Parse($row.PSObject.Properties[$column].Value, $inv) }
                $debrisValue = if ($null -ne $spec.debrisColumn -and $tsv.Header -contains $spec.debrisColumn) { [double]::Parse($row.PSObject.Properties[$spec.debrisColumn].Value, $inv) } else { 0.0 }
                if ($noField -eq 0 -and $debrisValue -gt 0) { $noFieldOrIncoming[$frame] = $true }
                $debris[$frame] = $debrisValue
            }
        }
        if ($null -ne $spec.replicaColumn -and $tsv.Header -contains $spec.replicaColumn) {
            foreach ($row in $tsv.Rows) { if ([double]::Parse($row.PSObject.Properties[$spec.replicaColumn].Value, $inv) -gt 0) { $replicaPresent++ } }
        }
    }
    $activeFrames = @($activity.Values | Where-Object { $_ -gt 0 }).Count
    if ($activeFrames -eq 0) {
        if ($replicaPresent -gt 0) { $Notes.Add('activity-source-empty:replica-presence=' + $replicaPresent) }
        $Declared.Add('activity-source-missing:all-zero')
        return [pscustomobject]@{ Activity=$null; NoFieldOrIncoming=$noFieldOrIncoming; Debris=$debris; ReplicaPresent=$replicaPresent }
    }
    return [pscustomobject]@{ Activity=$activity; NoFieldOrIncoming=$noFieldOrIncoming; Debris=$debris; ReplicaPresent=$replicaPresent }
}

function Build-AnalysisSequence($CrossRows, $FrameTable, [string]$RoleName, $Reasons, $Aux) {
    $sequence = [System.Collections.Generic.List[object]]::new()
    $missing = 0
    $previousCounter = $null
    foreach ($crossRow in $CrossRows) {
        if (-not $FrameTable.ByFrame.ContainsKey($crossRow.frame)) { $missing++; continue }
        $property = $FrameTable.ByFrame[$crossRow.frame]
        $gcDelta = $false
        $hasPrevious = ($null -ne $previousCounter)
        if ($hasPrevious) {
            if ($property.gc0 -lt $previousCounter.gc0 -or ($null -ne $property.gc1 -and $null -ne $previousCounter.gc1 -and $property.gc1 -lt $previousCounter.gc1) -or ($null -ne $property.gc2 -and $null -ne $previousCounter.gc2 -and $property.gc2 -lt $previousCounter.gc2)) {
                Add-Reason $Reasons 'gc-counter-regressed' ($RoleName + ':frame' + $crossRow.frame)
            }
            $gcDelta = ($property.gc0 -gt $previousCounter.gc0) -or ($null -ne $property.gc1 -and $null -ne $previousCounter.gc1 -and $property.gc1 -gt $previousCounter.gc1) -or ($null -ne $property.gc2 -and $null -ne $previousCounter.gc2 -and $property.gc2 -gt $previousCounter.gc2)
        }
        $sequence.Add([pscustomobject]@{ frame=$crossRow.frame; seconds=$crossRow.seconds; ms=$crossRow.frameMs; ftDeltaMs=$property.deltaMs; phase=$crossRow.phase; gcDelta=$gcDelta; hasPrevious=$hasPrevious; heapBytes=$property.heapBytes })
        $previousCounter = [pscustomobject]@{ gc0=$property.gc0; gc1=$property.gc1; gc2=$property.gc2 }
    }
    if ($missing -gt 0) { Add-Reason $Reasons 'case-frames-missing-column' ($RoleName + ':frame-not-in-frame-table:' + $missing) }
    $firstFrame = ($CrossRows | ForEach-Object { $_.frame } | Measure-Object -Minimum).Minimum
    $lastFrame = ($CrossRows | ForEach-Object { $_.frame } | Measure-Object -Maximum).Maximum
    $Aux.beforeCaseFrames = @($FrameTable.ByFrame.Keys | Where-Object { $_ -lt $firstFrame }).Count
    $Aux.afterCaseFrames = @($FrameTable.ByFrame.Keys | Where-Object { $_ -gt $lastFrame }).Count
    return $sequence
}

function Get-Window($Rows) {
    $list = @($Rows)
    $gc = [System.Collections.Generic.List[object]]::new()
    $nonGc = [System.Collections.Generic.List[object]]::new()
    $unknown = 0
    foreach ($row in $list) {
        if (-not $row.hasPrevious) { $unknown++; continue }
        if ($row.gcDelta) { $gc.Add($row) } else { $nonGc.Add($row) }
    }
    $seconds = $null
    if ($list.Count -gt 1) { $seconds = [math]::Round($list[$list.Count-1].seconds - $list[0].seconds, 4) }
    $emptyWindow = ($list.Count -eq 0)
    $notes = @()
    if ($emptyWindow) { $notes += 'empty-window' }
    if ($list.Count -gt 0 -and $list.Count -lt 60) { $notes += 'window-too-short' }
    if ($null -ne $seconds -and $seconds -gt 90) { $notes += 'window-too-long' }
    return [ordered]@{
        n = $list.Count
        emptyWindow = $emptyWindow
        seconds = $seconds
        all = (Get-Stats $list)
        gc = (Get-Stats $gc)
        nonGc = (Get-Stats $nonGc)
        gcFrames = $gc.Count
        gcBaselineUnknown = $unknown
        notes = $notes
        basis = [ordered]@{
            msSource = 'driver cross-table frameMs (4 decimals, the same series the driver self-reported)'
            phaseSource = 'cross-table closed phase column (phase1=pre, phase2=load, phase3=tail, phase0 excluded)'
            gcSource = 'adjacent frame-times gc0/gc1/gc2 increase on the analysis sequence; only the first analysis row is baseline-unknown'
            frameTimesRole = 'heap slope, gc1/gc2 supplement, beforeCase/afterCase counts and runner-level consistency only'
        }
    }
}
function Set-WindowExtras($Window, $Rows, $HeapByFrame, $DebrisByFrame) {
    if ($null -eq $Window) { return }
    $list = @($Rows)
    $heapSlope = $null
    if ($null -ne $HeapByFrame -and $list.Count -gt 1 -and $null -ne $Window.seconds -and $Window.seconds -gt 0) {
        $firstFrame = $list[0].frame
        $lastFrame = $list[$list.Count-1].frame
        if ($HeapByFrame.ContainsKey($firstFrame) -and $HeapByFrame.ContainsKey($lastFrame)) {
            $heapSlope = [math]::Round((($HeapByFrame[$lastFrame] - $HeapByFrame[$firstFrame]) / 1048576.0) / $Window.seconds, 4)
        }
    }
    $Window['heapMBps'] = $heapSlope
    if ($null -ne $DebrisByFrame -and $DebrisByFrame.Count -gt 0) {
        $values = @($list | Where-Object { $DebrisByFrame.ContainsKey($_.frame) } | ForEach-Object { $DebrisByFrame[$_.frame] })
        $positive = @($values | Where-Object { $_ -gt 0 })
        $Window['debrisFrames'] = $values.Count
        $Window['debrisPeak'] = if ($values.Count -gt 0) { ($values | Measure-Object -Maximum).Maximum } else { $null }
        $Window['debrisMean'] = if ($values.Count -gt 0) { [math]::Round((($values | Measure-Object -Average).Average), 4) } else { $null }
        $Window['debrisFramesPositive'] = $positive.Count
        $Window['debrisPeakWherePositive'] = if ($positive.Count -gt 0) { ($positive | Measure-Object -Maximum).Maximum } else { $null }
        $Window['debrisMeanWherePositive'] = if ($positive.Count -gt 0) { [math]::Round((($positive | Measure-Object -Average).Average), 4) } else { $null }
    }
}

# ---------------- per role ----------------
$roleResults = [ordered]@{}
$allReasons = [System.Collections.Generic.List[object]]::new()
$allUncovered = [System.Collections.Generic.List[string]]::new()
$allDeclared = [System.Collections.Generic.List[string]]::new()
$allNotes = [System.Collections.Generic.List[string]]::new()
foreach ($reason in $globalReasons) { $allReasons.Add($reason) }

foreach ($roleName in $Role) {
    $dir = Join-Path $Run $roleName
    $reasons = [System.Collections.Generic.List[object]]::new()
    $uncovered = [System.Collections.Generic.List[string]]::new()
    $declared = [System.Collections.Generic.List[string]]::new()
    $notes = [System.Collections.Generic.List[string]]::new()
    $aux = [ordered]@{ beforeCaseFrames = 0; afterCaseFrames = 0 }
    $instance = $null
    $capture = $null
    $frameTable = $null
    $crossRows = $null
    $activityInfo = $null
    $windows = [ordered]@{ pre=$null; load=$null; activeLoad=$null; noFieldOrIncoming=$null; idleLoad=$null; tail=$null }
    $phaseComposition = [ordered]@{ phase0=0; phase1=0; phase2=0; phase3=0 }
    if ($identityBlocked) {
        Add-Reason $reasons 'identity-expected-missing' 'windows-not-computed'
    } else {
        $instance = Read-Json (Join-Path $dir 'projectile-instance.json')
        if ($null -eq $instance) {
            Add-Reason $reasons 'case-json-missing' $roleName
        } else {
            if ([string]$instance.role -ne $roleName) { Add-Reason $reasons 'case-json-invalid' 'role' }
            if ([string]$instance.instanceId -ne $Case) { Add-Reason $reasons 'case-json-invalid' ('instanceId=' + [string]$instance.instanceId) }
            if ([string]$instance.measurement -ne 'Performance') { Add-Reason $reasons 'case-json-invalid' ('measurement=' + [string]$instance.measurement) }
            if ([string]$instance.status -ne 'NATIVE_OBSERVED_REVIEW_REQUIRED') { Add-Reason $reasons 'case-json-invalid' ('status=' + [string]$instance.status) }
            if ($instance.validated -ne $true -or $instance.passed -ne $true) { Add-Reason $reasons 'case-json-invalid' 'validated/passed' }
            $failedChecks = @($instance.checks | Where-Object { $null -ne $_ -and $_.passed -ne $true }).Count
            if ($failedChecks -gt 0) { Add-Reason $reasons 'case-json-invalid' ('checks-failed=' + $failedChecks) }
            if ([int]$instance.rowDrops -ne 0 -or [int]$instance.frameDrops -ne 0) { Add-Reason $reasons 'frame-observations-dropped' ($roleName + ':rows=' + $instance.rowDrops + ':frames=' + $instance.frameDrops) }
        }
        $capture = Read-CaptureProfile $dir $reasons $uncovered
        $frameTable = Read-FrameTable $dir $roleName $reasons $uncovered $notes
        $crossRows = Read-CrossTable $dir $roleName $reasons $uncovered $notes
        if ($null -ne $frameTable -and $null -ne $crossRows) {
            $sequence = Build-AnalysisSequence $crossRows $frameTable $roleName $reasons $aux
            foreach ($row in $sequence) { if ($row.phase -ge 0 -and $row.phase -le 3) { $phaseComposition[('phase' + $row.phase)]++ } }
            if ($phaseComposition.phase2 -eq 0) { Add-Reason $reasons 'phase-composition-empty' ($roleName + ':phase2=0') }
            $heapByFrame = @{}
            foreach ($frame in $frameTable.ByFrame.Keys) { $property = $frameTable.ByFrame[$frame]; if ($null -ne $property.heapBytes) { $heapByFrame[$frame] = $property.heapBytes } }
            $activityInfo = Read-Activity $dir $crossRows $reasons $uncovered $declared $notes
            $activity = if ($null -ne $activityInfo) { $activityInfo.Activity } else { $null }
            $debris = if ($null -ne $activityInfo) { $activityInfo.Debris } else { $null }
            $preRows = @($sequence | Where-Object { $_.phase -eq 1 })
            $loadRows = @($sequence | Where-Object { $_.phase -eq 2 })
            $tailRows = @($sequence | Where-Object { $_.phase -eq 3 })
            $windows.pre = Get-Window $preRows
            $windows.load = Get-Window $loadRows
            $windows.tail = Get-Window $tailRows
            Set-WindowExtras $windows.pre $preRows $heapByFrame $null
            Set-WindowExtras $windows.load $loadRows $heapByFrame $debris
            $windows.load['debrisPeakLoadWindow'] = $windows.load['debrisPeak']
            $windows.load['debrisMeanLoadWindow'] = $windows.load['debrisMean']
            Set-WindowExtras $windows.tail $tailRows $heapByFrame $null
            if ($null -ne $activity) {
                $activeRows = @($loadRows | Where-Object { $activity.ContainsKey($_.frame) -and $activity[$_.frame] -gt 0 })
                $idleRows = @($loadRows | Where-Object { $activity.ContainsKey($_.frame) -and $activity[$_.frame] -eq 0 })
                $windows.activeLoad = Get-Window $activeRows
                Set-WindowExtras $windows.activeLoad $activeRows $heapByFrame $null
                $windows.activeLoad['activityLabel'] = $spec.activityLabel
                if ($null -ne $activityInfo.NoFieldOrIncoming) {
                    $noFieldRows = @($loadRows | Where-Object { $activityInfo.NoFieldOrIncoming.ContainsKey($_.frame) })
                    $windows.noFieldOrIncoming = Get-Window $noFieldRows
                    Set-WindowExtras $windows.noFieldOrIncoming $noFieldRows $heapByFrame $debris
                    $windows.noFieldOrIncoming['activityLabel'] = 'noFieldOrIncomingDebrisOnly'
                }
                $windows.idleLoad = Get-Window $idleRows
                Set-WindowExtras $windows.idleLoad $idleRows $heapByFrame $debris
                $windows.idleLoad['activityLabel'] = 'noActivity'
            }
            foreach ($windowName in @('pre','load','activeLoad','noFieldOrIncoming','idleLoad','tail')) {
                $window = $windows[$windowName]
                if ($null -eq $window) { continue }
                foreach ($note in $window.notes) { $notes.Add($windowName + ':' + $note) }
                if ($window.notes -contains 'window-too-long') { Add-Reason $reasons 'window-too-long' ($roleName + ':' + $windowName) }
            }
            if ($null -ne $instance) {
                $crossLoad = @($crossRows | Where-Object { $_.phase -eq 2 })
                $crossMs = @($crossLoad | ForEach-Object { [double]$_.frameMs })
                $crossGc = @($crossLoad | ForEach-Object { [int]$_.gc0 })
                $sortedMs = @($crossMs | Sort-Object)
                $mineGc = if ($crossGc.Count -gt 1) { $crossGc[$crossGc.Count-1] - $crossGc[0] } else { $null }
                $pairs = @(
                    @{ name='frames'; mine=[double]$crossMs.Count; drv=$instance.frames },
                    @{ name='p50Ms'; mine=(Get-NearestRank $crossMs 0.50); drv=$instance.p50Ms },
                    @{ name='p95Ms'; mine=(Get-NearestRank $crossMs 0.95); drv=$instance.p95Ms },
                    @{ name='p99Ms'; mine=(Get-NearestRank $crossMs 0.99); drv=$instance.p99Ms },
                    @{ name='maximumMs'; mine=$(if ($sortedMs.Count -gt 0) { [math]::Round($sortedMs[$sortedMs.Count-1], 4) } else { $null }); drv=$instance.maximumMs },
                    @{ name='framesOver50'; mine=[double]@($crossMs | Where-Object { $_ -gt 50 }).Count; drv=$instance.framesOver50 },
                    @{ name='gc0'; mine=$mineGc; drv=$instance.gc0 }
                )
                $positive = [ordered]@{}
                $allOk = $true
                foreach ($pair in $pairs) {
                    if ($null -eq $pair.mine -or $null -eq $pair.drv) { $positive[$pair.name] = [ordered]@{ status='unavailable' }; continue }
                    $mine = [math]::Round([double]$pair.mine, 4)
                    $driver = [math]::Round([double]$pair.drv, 4)
                    $ok = ([math]::Abs($mine - $driver) -le 0.000001)
                    $positive[$pair.name] = [ordered]@{ recomputed=$mine; driver=$driver; ok=$ok }
                    if (-not $ok) { $allOk = $false }
                }
                if (-not $allOk) { Add-Reason $reasons 'positive-control-mismatch' $roleName }
                $windows.load['positiveControl'] = $positive
            }
        }
    }
    $verdict = 'VALID'
    if ($reasons.Count -gt 0) { $verdict = 'INVALID' } elseif ($uncovered.Count -gt 0) { $verdict = 'UNCOVERED' }
    foreach ($reason in $reasons) { $allReasons.Add($reason) }
    foreach ($item in $uncovered) { $allUncovered.Add($item) }
    foreach ($item in $declared) { $allDeclared.Add($item) }
    foreach ($item in $notes) { $allNotes.Add($item) }
    $roleResults[$roleName] = [ordered]@{
        role = $roleName
        verdict = $verdict
        reasons = @($reasons)
        uncovered = @($uncovered)
        declaredUncovered = @($declared)
        notes = @($notes)
        phaseComposition = $phaseComposition
        auxiliaryFrames = $aux
        instanceStatus = $(if ($null -ne $instance) { [string]$instance.status } else { $null })
        created = $(if ($null -ne $instance) { $instance.created } else { $null })
        peakAlive = $(if ($null -ne $instance) { $instance.peakAlive } else { $null })
        captureProfile = $(if ($null -ne $capture) { [string]$capture.profile } else { $null })
        replicaPresence = $(if ($null -ne $activityInfo) { $activityInfo.ReplicaPresent } else { $null })
        frameRows = $(if ($null -ne $frameTable) { $frameTable.ByFrame.Count } else { 0 })
        crossRows = $(if ($null -ne $crossRows) { $crossRows.Count } else { 0 })
        windows = $windows
    }
}

$overallVerdict = 'VALID'
if ($allReasons.Count -gt 0) { $overallVerdict = 'INVALID' } elseif ($allUncovered.Count -gt 0) { $overallVerdict = 'UNCOVERED' }

$comparison = [ordered]@{
    status='UNAVAILABLE'; basis=$null
    clientOnlyNonGcOver100=$null; clientOnlyNonGcOver100_rawDelta=$null
    nonGcP95Delta=$null; nonGcP99Delta=$null; nonGcOver50Delta=$null; nonGcOver100Delta=$null
    createdA=$null; createdB=$null; activeLoadAux=$null
}
if ($Role.Count -ge 2 -and $overallVerdict -ne 'INVALID') {
    $roleA = $roleResults[$Role[0]]
    $roleB = $roleResults[$Role[1]]
    if ($null -ne $roleA -and $null -ne $roleB -and $null -ne $roleA['windows']['load'] -and $null -ne $roleB['windows']['load']) {
        $comparison.status = 'COMPARABLE'
        $comparison.basis = 'load:both roles phase2 load window'
        $comparison.nonGcP95Delta = [math]::Round([double]$roleB['windows']['load']['nonGc']['p95'] - [double]$roleA['windows']['load']['nonGc']['p95'], 4)
        $comparison.nonGcP99Delta = [math]::Round([double]$roleB['windows']['load']['nonGc']['p99'] - [double]$roleA['windows']['load']['nonGc']['p99'], 4)
        $comparison.nonGcOver50Delta = [int]$roleB['windows']['load']['nonGc']['over50'] - [int]$roleA['windows']['load']['nonGc']['over50']
        $comparison.nonGcOver100Delta = [int]$roleB['windows']['load']['nonGc']['over100'] - [int]$roleA['windows']['load']['nonGc']['over100']
        $comparison.clientOnlyNonGcOver100_rawDelta = $comparison.nonGcOver100Delta
        $comparison.clientOnlyNonGcOver100 = [math]::Max(0, [int]$comparison.nonGcOver100Delta)
        $comparison.createdA = $roleA['created']
        $comparison.createdB = $roleB['created']
        if ($null -ne $roleA['windows']['activeLoad'] -and $null -ne $roleB['windows']['activeLoad']) {
            $comparison.activeLoadAux = [ordered]@{
                basis = 'activeLoad:both roles activity>0 (auxiliary row; the primary frozen basis stays the load window)'
                nonGcP99Delta = [math]::Round([double]$roleB['windows']['activeLoad']['nonGc']['p99'] - [double]$roleA['windows']['activeLoad']['nonGc']['p99'], 4)
                clientOnlyNonGcOver100 = [math]::Max(0, [int]$roleB['windows']['activeLoad']['nonGc']['over100'] - [int]$roleA['windows']['activeLoad']['nonGc']['over100'])
            }
        }
    } elseif ($null -ne $roleA -and $null -ne $roleB) {
        $comparison.status = 'LOAD-ACTIVITY-UNAVAILABLE'
        $comparison.basis = 'load-activity-unavailable: at least one role has no authored activity'
        $comparison.createdA = $roleA['created']
        $comparison.createdB = $roleB['created']
    }
}

$trajectory = [ordered]@{ schema=1; kind='trajectory-load-table'; case=$Case; run=$Run; roles=@($Role); boundary=@(
    'This table carries no frame-time percentile; performance numbers live only in performance-analysis-<case>.json.',
    'Instance evidence counts are the driver self-report (created/peakAlive/rowDrops/frameDrops); the analyzer does not re-verify trajectory geometry.',
    'crossVsPrimary is the same-interval consistency fact between the driver cross table and the probe frame table; per-frame differences up to 0.0005 ms are serialization rounding.'
); rolesMetrics=[ordered]@{} }
foreach ($roleName in $Role) {
    $dir = Join-Path $Run $roleName
    $instance = Read-Json (Join-Path $dir 'projectile-instance.json')
    $cross = Read-Tsv (Join-Path $dir $spec.cross)
    $frameTable = Read-Tsv (Join-Path $dir 'frame-times.tsv')
    $geometryPath = Join-Path $dir 'raiden-geometry.tsv'
    $maxAbs = $null; $overTolerance = 0; $overRounded = 0; $matched = 0
    if ($null -ne $cross -and $null -ne $frameTable) {
        $map = @{}
        foreach ($row in $frameTable.Rows) { try { $map[[int]::Parse($row.frame, $inv)] = [double]::Parse($row.deltaMs, $inv) } catch { } }
        $diffs = [System.Collections.Generic.List[double]]::new()
        foreach ($row in $cross.Rows) {
            try { $frame = [int]::Parse($row.frame, $inv); $crossMs = [double]::Parse($row.frameMs, $inv) } catch { continue }
            if (-not $map.ContainsKey($frame)) { continue }
            $matched++
            $diff = [math]::Abs($map[$frame] - $crossMs)
            $diffs.Add($diff)
            if ($diff -gt 0.0001) { $overRounded++ }
            if ($diff -gt 0.25) { $overTolerance++ }
        }
        if ($diffs.Count -gt 0) { $maxAbs = [math]::Round((($diffs | Measure-Object -Maximum).Maximum), 4) }
    }
    $trajectory.rolesMetrics[$roleName] = [ordered]@{
        role = $roleName
        instanceId = $(if ($null -ne $instance) { [string]$instance.instanceId } else { $null })
        measurement = $(if ($null -ne $instance) { [string]$instance.measurement } else { $null })
        status = $(if ($null -ne $instance) { [string]$instance.status } else { $null })
        validated = $(if ($null -ne $instance) { $instance.validated } else { $null })
        passed = $(if ($null -ne $instance) { $instance.passed } else { $null })
        checks = $(if ($null -ne $instance) { @($instance.checks).Count } else { 0 })
        created = $(if ($null -ne $instance) { $instance.created } else { $null })
        peakAlive = $(if ($null -ne $instance) { $instance.peakAlive } else { $null })
        rowDrops = $(if ($null -ne $instance) { $instance.rowDrops } else { $null })
        frameDrops = $(if ($null -ne $instance) { $instance.frameDrops } else { $null })
        loadTier = $(if ($null -ne $instance -and $spec.loadTier) { [ordered]@{
            requestedCount = $instance.requestedCount; requestedIncoming = $instance.requestedIncoming
            requestedDebris = $instance.requestedDebris; requestedSeconds = $instance.requestedSeconds
            created = $instance.created; incomingSpawned = $instance.incomingSpawned; debrisSpawned = $instance.debrisSpawned
            fieldCount = @($instance.fields).Count } } else { $null })
        crossRows = $(if ($null -ne $cross) { $cross.Rows.Count } else { 0 })
        crossVsPrimary = [ordered]@{ matchedFrames=$matched; maxAbsMsDiff=$maxAbs; framesOverRounding1e4=$overRounded; framesOverTolerance025=$overTolerance; toleranceMs=0.25 }
        activityKind = $(if ($null -ne $spec.activityKind) { [string]$spec.activityKind } else { 'none' })
        replicaPresence = $roleResults[$roleName]['replicaPresence']
        geometryTable = $(if (Test-Path -LiteralPath $geometryPath -PathType Leaf) { 'raiden-geometry.tsv' } else { $null })
        trajectoryPointers = @($spec.trajectory)
        uncovered = @($roleResults[$roleName]['uncovered'])
    }
}

$output = [ordered]@{
    schema = 1
    analyzer = 'analyze_fx_instance_performance.ps1'
    generatedUtc = (Get-Date).ToUniversalTime().ToString('o')
    case = $Case
    run = $Run
    roles = @($Role)
    mode = $Mode
    identity = [ordered]@{ installedHash=$installedHash; productHash=$productHash; expectedInstalledHash=$ExpectedInstalledHash; expectedProductSha256=$ExpectedProductSha256; checked=($Mode -eq 'evidence') }
    verdict = $overallVerdict
    reasons = @($allReasons)
    uncovered = @($allUncovered)
    declaredUncovered = @($allDeclared)
    notes = @($allNotes)
    boundary = @(
        'Windows are read from the driver cross table (closed phase column); performance percentiles use the driver cross-table frameMs (4 decimals, the same series the driver self-reported).',
        'frame-times.tsv supplies heap slope, gc1/gc2 supplement, beforeCase/afterCase counts and runner-level consistency. Per-frame |cross.frameMs - frame-times.deltaMs| <= 0.0005 ms is serialization rounding and is not an inconsistency.',
        'GC is an adjacent frame-times gc0/gc1/gc2 counter increase on the analysis sequence; only the first analysis row is baseline-unknown. This is not the #23b startGc0 field (FX cross tables do not carry it).',
        'Percentiles are nearest-rank (index = ceil(n*p)-1, 4 decimals), no interpolation.',
        'The positive control recomputes the driver-published phase2 fields from the same cross-table series the driver used (drivers call times.Sort() before their percentile helper).',
        'Activity windows are frozen: activeLoad = fields+incoming+debris > 0; noFieldOrIncoming = fields+incoming == 0 with debris > 0 (own bucket, debris peak/mean published); idleLoad = fields+incoming+debris == 0 and is marked empty-window when it has no rows. chain: activeLoad = worldProjectiles > 0, idleLoad = worldProjectiles == 0, noFieldOrIncoming not applicable. raiden/trail/tachyon: all three are UNCOVERED.',
        'The black hole load table has no frame column and a different clock origin; it is joined by row order only after equal row count, strictly monotonic seconds on both sides and <= 0.05 s offset drift at first/mid/last. Any failure marks the role activity UNCOVERED (activity-join-untrusted) and never guesses.',
        'clientOnlyNonGcOver100 is reported on the declared basis (default: each role phase2 load window); an auxiliary activeLoad row is published only when both roles have activity. It is never an equal-load A/B claim and never a product PASS.',
        'beforeCaseFrames/afterCaseFrames are auxiliary buckets outside the closed phases; they are never merged into pre.',
        'Identity: Mode=evidence requires an explicit 64-hex ExpectedProductSha256 and compares installedHash, productHash and the default 64-hex ExpectedInstalledHash exactly (case-insensitive). A short ExpectedInstalledHash passed by the caller is an explicit caller-chosen prefix; the default never uses a prefix.',
        'Mode=smoke does not issue an identity verdict; it records the measured identity for historical runs.'
    )
    rolesMetrics = $roleResults
    comparison = $comparison
    inputs = [ordered]@{
        analyzerSha256 = (Get-Sha256 $PSCommandPath)
        resultJson = (Get-Sha256 (Join-Path $Run 'result.json'))
        frameTimes = @($Role | ForEach-Object { [ordered]@{ role=$_; sha256=(Get-Sha256 (Join-Path (Join-Path $Run $_) 'frame-times.tsv')) } })
        crossTable = @($Role | ForEach-Object { [ordered]@{ role=$_; sha256=(Get-Sha256 (Join-Path (Join-Path $Run $_) $spec.cross)) } })
        instanceJson = @($Role | ForEach-Object { [ordered]@{ role=$_; sha256=(Get-Sha256 (Join-Path (Join-Path $Run $_) 'projectile-instance.json')) } })
        captureProfile = @($Role | ForEach-Object { [ordered]@{ role=$_; sha256=(Get-Sha256 (Join-Path (Join-Path $Run $_) 'capture-profile.json')) } })
    }
}
$output | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $Out ('performance-analysis-' + $Case + '.json')) -Encoding utf8NoBOM
$trajectory | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out ('trajectory-analysis-' + $Case + '.json')) -Encoding utf8NoBOM

$md = [System.Collections.Generic.List[string]]::new()
$md.Add('# #23c FX instance performance analysis - ' + $Case)
$md.Add('')
$md.Add('- Run: ' + $Run)
$md.Add('- Mode: ' + $Mode + ' (identity ' + $(if ($Mode -eq 'evidence') { 'checked' } else { 'recorded only' }) + ')')
$md.Add('- Verdict: **' + $overallVerdict + '** (exit 0=VALID / 2=INVALID / 3=UNCOVERED)')
$md.Add('')
$md.Add('## Boundary')
foreach ($item in $output.boundary) { $md.Add('- ' + $item) }
$md.Add('')
$md.Add('| role | window | n | seconds | p50 | p95 | p99 | max | >50 | >100 | >150 | GC frames | GC baseline unknown | heap MB/s | notes |')
$md.Add('|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|')
foreach ($roleName in $Role) {
    $roleResult = $roleResults[$roleName]
    foreach ($windowName in @('pre','load','activeLoad','noFieldOrIncoming','idleLoad','tail')) {
        $window = $roleResult['windows'][$windowName]
        if ($null -eq $window) { $md.Add(('| ' + $roleName + ' | ' + $windowName + ' | UNCOVERED | | | | | | | | | | | | | |')); continue }
        $md.Add(('| ' + $roleName + ' | ' + $windowName + ' | ' + $window.n + ' | ' + $window.seconds + ' | ' + $window.all.p50 + ' | ' + $window.all.p95 + ' | ' + $window.all.p99 + ' | ' + $window.all.max + ' | ' + $window.all.over50 + ' | ' + $window.all.over100 + ' | ' + $window.all.over150 + ' | ' + $window.gcFrames + ' | ' + $window.gcBaselineUnknown + ' | ' + $window.heapMBps + ' | ' + (($window.notes) -join ',') + ' |'))
    }
}
$md.Add('')
$md.Add('## Non-GC subset (same windows)')
$md.Add('| role | window | n | p50 | p95 | p99 | max | >50 | >100 | >150 |')
$md.Add('|---|---|---|---|---|---|---|---|---|---|')
foreach ($roleName in $Role) {
    $roleResult = $roleResults[$roleName]
    foreach ($windowName in @('pre','load','activeLoad','noFieldOrIncoming','idleLoad','tail')) {
        $window = $roleResult['windows'][$windowName]
        if ($null -eq $window) { continue }
        $md.Add(('| ' + $roleName + ' | ' + $windowName + ' | ' + $window.nonGc.n + ' | ' + $window.nonGc.p50 + ' | ' + $window.nonGc.p95 + ' | ' + $window.nonGc.p99 + ' | ' + $window.nonGc.max + ' | ' + $window.nonGc.over50 + ' | ' + $window.nonGc.over100 + ' | ' + $window.nonGc.over150 + ' |'))
    }
}
$md.Add('')
$md.Add('## Debris (denominator is part of every field name; never mix the layers)')
$md.Add('| role | window | debrisFrames | debrisPeak | debrisMeanLoadWindow | debrisFramesPositive | debrisPeakWherePositive | debrisMeanWherePositive |')
$md.Add('|---|---|---|---|---|---|---|---|')
foreach ($roleName in $Role) {
    $roleResult = $roleResults[$roleName]
    foreach ($windowName in @('load','activeLoad','noFieldOrIncoming','idleLoad')) {
        $window = $roleResult['windows'][$windowName]
        if ($null -eq $window) { continue }
        $md.Add(('| ' + $roleName + ' | ' + $windowName + ' | ' + $window['debrisFrames'] + ' | ' + $window['debrisPeak'] + ' | ' + $window['debrisMean'] + ' | ' + $window['debrisFramesPositive'] + ' | ' + $window['debrisPeakWherePositive'] + ' | ' + $window['debrisMeanWherePositive'] + ' |'))
    }
}
$md.Add('')
$md.Add('## Positive control (driver self-report vs recomputation on the driver series)')
foreach ($roleName in $Role) {
    $window = $roleResults[$roleName]['windows']['load']
    if ($null -eq $window -or $null -eq $window['positiveControl']) { $md.Add('- ' + $roleName + ': unavailable'); continue }
    $parts = @()
    foreach ($property in $window['positiveControl'].GetEnumerator()) { $parts += ($property.Key + '=' + $(if ($property.Value.ok -eq $true) { 'ok' } else { 'MISMATCH' })) }
    $md.Add('- ' + $roleName + ': ' + ($parts -join '; '))
}
$md.Add('')
$md.Add('## A/B comparison')
$md.Add('- status: ' + $comparison.status)
$md.Add('- basis: ' + $comparison.basis)
$md.Add('- nonGcP95Delta: ' + $comparison.nonGcP95Delta + '; nonGcP99Delta: ' + $comparison.nonGcP99Delta + '; nonGcOver50Delta: ' + $comparison.nonGcOver50Delta + '; nonGcOver100Delta: ' + $comparison.nonGcOver100Delta)
$md.Add('- clientOnlyNonGcOver100: ' + $comparison.clientOnlyNonGcOver100 + ' (raw delta ' + $comparison.clientOnlyNonGcOver100_rawDelta + '; created A/B ' + $comparison.createdA + '/' + $comparison.createdB + ')')
if ($null -ne $comparison.activeLoadAux) { $md.Add('- auxiliary activeLoad row: nonGcP99Delta ' + $comparison.activeLoadAux.nonGcP99Delta + '; clientOnlyNonGcOver100 ' + $comparison.activeLoadAux.clientOnlyNonGcOver100) }
$md.Add('')
$md.Add('## Validity reasons')
if (@($allReasons).Count -eq 0) { $md.Add('- none') } else { foreach ($reason in $allReasons) { $md.Add('- ' + $reason.code + ' (' + $reason.detail + ')') } }
$md.Add('')
$md.Add('## Uncovered')
if (@($allUncovered).Count -eq 0) { $md.Add('- none') } else { foreach ($item in $allUncovered) { $md.Add('- ' + $item) } }
$md.Add('')
$md.Add('## Declared uncovered (expected capability gaps; they do not flip the verdict)')
if (@($allDeclared).Count -eq 0) { $md.Add('- none') } else { foreach ($item in $allDeclared) { $md.Add('- ' + $item) } }
$md.Add('')
$md.Add('## Notes')
if (@($allNotes).Count -eq 0) { $md.Add('- none') } else { foreach ($item in $allNotes) { $md.Add('- ' + $item) } }
$md | Set-Content -LiteralPath (Join-Path $Out ('performance-analysis-' + $Case + '.md')) -Encoding utf8NoBOM

$tmd = [System.Collections.Generic.List[string]]::new()
$tmd.Add('# #23c FX instance trajectory/load table - ' + $Case)
$tmd.Add('')
$tmd.Add('- Run: ' + $Run)
$tmd.Add('- No percentile appears in this file (performance table is separate).')
$tmd.Add('')
$tmd.Add('| role | instance | status | created | peakAlive | rowDrops | frameDrops | cross rows | cross-vs-primary matched | max abs ms diff | >0.0001ms (rounding) | >0.25ms |')
$tmd.Add('|---|---|---|---|---|---|---|---|---|---|---|---|')
foreach ($roleName in $Role) {
    $row = $trajectory.rolesMetrics[$roleName]
    $tmd.Add(('| ' + $roleName + ' | ' + $row.instanceId + ' | ' + $row.status + ' | ' + $row.created + ' | ' + $row.peakAlive + ' | ' + $row.rowDrops + ' | ' + $row.frameDrops + ' | ' + $row.crossRows + ' | ' + $row.crossVsPrimary.matchedFrames + ' | ' + $row.crossVsPrimary.maxAbsMsDiff + ' | ' + $row.crossVsPrimary.framesOverRounding1e4 + ' | ' + $row.crossVsPrimary.framesOverTolerance025 + ' |'))
}
$tmd.Add('')
$tmd.Add('## Trajectory pointers (not re-verified here)')
foreach ($roleName in $Role) {
    $row = $trajectory.rolesMetrics[$roleName]
    $tmd.Add('- ' + $roleName + ': geometry=' + $row.geometryTable + '; pointers=' + (($row.trajectoryPointers) -join ',') + '; activity=' + $row.activityKind + '; replicaPresence=' + $row.replicaPresence + '; uncovered=' + (($row.uncovered) -join ','))
}
$tmd | Set-Content -LiteralPath (Join-Path $Out ('trajectory-analysis-' + $Case + '.md')) -Encoding utf8NoBOM

Write-Output ('FX-INSTANCE ' + $overallVerdict + ' case=' + $Case + ' roles=' + ($Role -join ',') + ' reasons=' + @($allReasons).Count + ' uncovered=' + @($allUncovered).Count)
if ($overallVerdict -eq 'VALID') { exit 0 } elseif ($overallVerdict -eq 'UNCOVERED') { exit 3 } else { exit 2 }
