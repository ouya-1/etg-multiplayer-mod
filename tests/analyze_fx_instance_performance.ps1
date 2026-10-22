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
    [Parameter(Mandatory = $true)][ValidateSet('black-hole-base-field','helicopter-lightning-chain','raiden-multitarget-beam','trail-zone-delayed-hit','tachyon-endpoint-reverse','metalgearrat-laser-hold','circleburst-challenge-links','dragun-negative-space-pattern','dragun-negative-wiggle')][string]$Case,
    [Parameter(Mandatory = $true)][string]$Run,
    [Parameter(Mandatory = $true)][string]$Out,
    [string[]]$Role = @('A','B'),
    [switch]$AllowSingleRole,
    [ValidateSet('smoke','evidence')][string]$Mode = 'smoke',
    # #23x D3: observation analysis mode. 'auto' resolves from instance.measurement and defaults to
    # performance for runs that publish no Motion measurement; it never guesses a Motion window.
    [ValidateSet('auto','performance','motion')][string]$AnalysisMode = 'auto',
    # #23x D3-C5: explicit minimum rows per role table. 0 means the mode default: 600 in evidence
    # mode (hard INVALID), no minimum in smoke mode (the historical note only).
    [int]$RequireMinRoleRows = 0,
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
$effectiveMinRoleRows = $RequireMinRoleRows
if ($RequireMinRoleRows -lt 0) { throw 'RequireMinRoleRows must be >= 0' }
if ($effectiveMinRoleRows -eq 0 -and $Mode -eq 'evidence') { $effectiveMinRoleRows = $minRoleTableRows }

$caseRegistry = @{
    'black-hole-base-field'      = @{ cross='blackhole-frames.tsv'; activityKind='loadTable'; activityTable='blackhole-load.tsv'; activityColumns=@('fields','incoming','debris'); noFieldColumns=@('fields','incoming'); debrisColumn='debris'; replicaColumn='worldProjectiles'; trajectory=@('fields[].samplePoints'); loadTier=$true; activityLabel='fieldsPlusIncomingPlusDebris'; motionKind='bh' }
    'helicopter-lightning-chain' = @{ cross='helicopter-lightning-frames.tsv'; activityKind='crossColumn'; activityColumn='worldProjectiles'; trajectory=@('chains[].nodes[].motionRows'); loadTier=$false; activityLabel='liveNodes'; motionKind='chain' }
    'raiden-multitarget-beam'    = @{ cross='raiden-beam-frames.tsv'; activityKind=$null; trajectory=@('raiden-geometry.tsv'); loadTier=$false; motionKind='raiden' }
    'trail-zone-delayed-hit'     = @{ cross='trail-zone-frames.tsv'; activityKind=$null; trajectory=@('zones'); loadTier=$false; motionKind='trail' }
    'tachyon-endpoint-reverse'   = @{ cross='tachyon-frames.tsv'; activityKind=$null; trajectory=@(); loadTier=$false; motionKind='none' }
    # #23x D3-A: the four registry cases added by the frozen design. The cross tables are the same
    # 8-column series every FX driver writes (seconds/phase/frameMs/worldProjectiles/gc0/frame/
    # startTick/endTick); the motion pointers are the published instance fields, not new evidence.
    'metalgearrat-laser-hold'    = @{ cross='metalgearrat-laser-frames.tsv'; activityKind=$null; trajectory=@('allLaserNodes[].motion'); loadTier=$false; motionKind='mgr' }
    'circleburst-challenge-links' = @{ cross='circleburst-frames.tsv'; activityKind=$null; trajectory=@('allNodes[]','remoteProjectiles[]'); loadTier=$false; motionKind='circleburst' }
    'dragun-negative-space-pattern' = @{ cross='dragun-negative-space-frames.tsv'; activityKind=$null; trajectory=@('runs[].shots[].motionRows'); loadTier=$false; motionKind='dragun' }
    'dragun-negative-wiggle'     = @{ cross='dragun-negative-space-frames.tsv'; activityKind=$null; trajectory=@('runs[].shots[].motionRows'); loadTier=$false; motionKind='dragun' }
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

function Read-CaptureProfile([string]$Dir, $Reasons, $Uncovered, [switch]$AllowNonPerformance) {
    $json = Read-Json (Join-Path $Dir 'capture-profile.json')
    if ($null -eq $json) { $Uncovered.Add('capture-profile-missing'); return $null }
    # #23x D3-C2: a Motion instance run carries profile=Full (the runner's Performance profile is not
    # used and no frame table exists); Motion mode accepts exactly Performance or Full. Performance
    # mode still requires Performance, so the frozen D3-C1 profile gate is unchanged. Any other
    # profile (Smoke/Functional/Timing) is never a Motion run carrier.
    $profile = [string]$json.profile
    if ($AllowNonPerformance) {
        if ($profile -ne 'Performance' -and $profile -ne 'Full') { Add-Reason $Reasons 'capture-profile-not-performance' $profile }
    } elseif ($profile -ne 'Performance') { Add-Reason $Reasons 'capture-profile-not-performance' $profile }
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

function Read-FrameTable([string]$Dir, [string]$RoleName, $Reasons, $Uncovered, $Notes, [int]$MinRows = 0) {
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
    # #23x D3-C5: with an explicit minimum the historical note becomes a hard INVALID reason; the
    # 599-row synthetic case must never stay VALID.
    if ($MinRows -gt 0 -and $byFrame.Count -lt $MinRows) { Add-Reason $Reasons 'role-table-too-short' ('frame-times:n=' + $byFrame.Count) }
    elseif ($byFrame.Count -lt $minRoleTableRows) { $Notes.Add('role-table-too-short:frame-times:n=' + $byFrame.Count) }
    if (-not $hasGc1 -or -not $hasGc2) { $Notes.Add('frame-table-gc-columns-partial:gc1=' + $hasGc1 + ':gc2=' + $hasGc2) }
    if (-not $hasHeap) { $Notes.Add('frame-table-heap-missing') }
    return [pscustomobject]@{ ByFrame=$byFrame; HasGc1=$hasGc1; HasGc2=$hasGc2; HasHeap=$hasHeap }
}

function Read-CrossTable([string]$Dir, [string]$RoleName, $Reasons, $Uncovered, $Notes, [int]$MinRows = 0) {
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
    if ($MinRows -gt 0 -and $rows.Count -lt $MinRows) { Add-Reason $Reasons 'role-table-too-short' ($spec.cross + ':n=' + $rows.Count) }
    elseif ($rows.Count -lt $minRoleTableRows) { $Notes.Add('role-table-too-short:' + $spec.cross + ':n=' + $rows.Count) }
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

# ---------------- #23x D3: motion / density / hooks (all report-only) ----------------
function Get-Prop($Object, [string]$Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}
function Test-Prop($Object, [string]$Name) {
    if ($null -eq $Object) { return $false }
    return ($null -ne $Object.PSObject.Properties[$Name])
}
function ConvertTo-MotionPoint($X, $Y) {
    $px = $null; $py = $null
    try { if ($null -ne $X) { $px = [double]$X } } catch { $px = $null }
    try { if ($null -ne $Y) { $py = [double]$Y } } catch { $py = $null }
    if ($null -eq $px -or $null -eq $py) { return $null }
    if ([double]::IsNaN($px) -or [double]::IsInfinity($px) -or [double]::IsNaN($py) -or [double]::IsInfinity($py)) { return $null }
    return [pscustomobject]@{ x=$px; y=$py }
}
function Get-Median([double[]]$Values) {
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    $mid = [int][math]::Floor(($sorted.Count - 1) / 2)
    if ($sorted.Count % 2 -eq 0) { return [math]::Round(($sorted[$mid] + $sorted[$mid + 1]) / 2.0, 4) }
    return [math]::Round($sorted[$mid], 4)
}
function Get-MotionMetrics($Series, $Residuals, [int]$DeclaredRows, [int]$RowDrops) {
    $points = @($Series)
    $finite = 0
    $nonFinite = 0
    $groups = @{}
    foreach ($point in $points) {
        if ($null -eq $point.x -or $null -eq $point.y) { $nonFinite++; continue }
        if ([double]::IsNaN($point.x) -or [double]::IsInfinity($point.x) -or [double]::IsNaN($point.y) -or [double]::IsInfinity($point.y)) { $nonFinite++; continue }
        $finite++
        if (-not $groups.ContainsKey($point.key)) { $groups[$point.key] = [System.Collections.Generic.List[object]]::new() }
        $groups[$point.key].Add($point)
    }
    $displacements = [System.Collections.Generic.List[double]]::new()
    $strides = [System.Collections.Generic.List[double]]::new()
    foreach ($key in $groups.Keys) {
        $list = @($groups[$key] | Sort-Object -Property @{ Expression = { if ($null -eq $_.frame) { [double]::MaxValue } else { [double]$_.frame } } })
        for ($i = 1; $i -lt $list.Count; $i++) {
            $dx = [double]$list[$i].x - [double]$list[$i - 1].x
            $dy = [double]$list[$i].y - [double]$list[$i - 1].y
            $displacements.Add([math]::Sqrt(($dx * $dx) + ($dy * $dy)))
            if ($null -ne $list[$i].frame -and $null -ne $list[$i - 1].frame) {
                $delta = [double]$list[$i].frame - [double]$list[$i - 1].frame
                if ($delta -gt 0) { $strides.Add($delta) }
            }
        }
    }
    $residualValues = [System.Collections.Generic.List[double]]::new()
    foreach ($value in @($Residuals)) { if ($null -ne $value) { $residualValues.Add([math]::Abs([double]$value)) } }
    return [ordered]@{
        rows = $points.Count
        declaredRows = $DeclaredRows
        rowDrops = $RowDrops
        sampleCount = $finite
        nonFinite = $nonFinite
        seriesCount = $groups.Keys.Count
        frames = @($points | Where-Object { $null -ne $_.frame } | ForEach-Object { $_.frame } | Sort-Object -Unique).Count
        strideMedian = (Get-Median $strides.ToArray())
        displacementMax = $(if ($displacements.Count -gt 0) { [math]::Round((($displacements | Measure-Object -Maximum).Maximum), 4) } else { $null })
        displacementP95 = $(if ($displacements.Count -gt 0) { Get-NearestRank $displacements.ToArray() 0.95 } else { $null })
        displacementSamples = $displacements.Count
        residualCount = $residualValues.Count
        residualWorst = $(if ($residualValues.Count -gt 0) { [math]::Round((($residualValues | Measure-Object -Maximum).Maximum), 6) } else { $null })
    }
}
# #23x D3-C2: the Motion source is read from the same per-case pointers the instance writer publishes.
# A missing pointer/file is UNCOVERED (never a zero reading); rows==0 is an empty Motion window; any
# instance-published dropped/truncated row budget is INVALID, so a cropped series can never pass.
function Read-MotionSource([string]$Dir, [string]$RoleName, $Instance, $Reasons, $Uncovered, $Declared, $Notes) {
    $kind = [string]$spec.motionKind
    $series = [System.Collections.Generic.List[object]]::new()
    $residuals = [System.Collections.Generic.List[object]]::new()
    $declaredRows = 0
    $rowDrops = 0
    $source = $null
    $bonesRows = 0
    $bonesNonEmpty = 0
    $normalsNonEmpty = 0
    if ($kind -eq 'raiden') {
        $tsv = Read-Tsv (Join-Path $Dir 'raiden-geometry.tsv')
        if ($null -eq $tsv) { $Uncovered.Add('position-source-missing:raiden-geometry.tsv'); return $null }
        foreach ($column in @('ordinal','sample','frame','origin','bones','normals')) {
            if ($tsv.Header -notcontains $column) { Add-Reason $Reasons 'position-source-invalid' ('raiden-geometry.tsv:' + $column); return $null }
        }
        $source = 'raiden-geometry.tsv'
        foreach ($row in $tsv.Rows) {
            $point = ConvertTo-MotionPoint (($row.origin -split ',')[0]) (($row.origin -split ',')[1])
            $series.Add([pscustomobject]@{ key=[string]$row.ordinal; frame=$(if ([string]::IsNullOrEmpty($row.frame)) { $null } else { [double]$row.frame }); x=$(if ($null -ne $point) { $point.x } else { [double]::NaN }); y=$(if ($null -ne $point) { $point.y } else { [double]::NaN }) })
            $bonesRows++
            if (-not [string]::IsNullOrWhiteSpace([string]$row.bones)) { $bonesNonEmpty++ }
            if (-not [string]::IsNullOrWhiteSpace([string]$row.normals)) { $normalsNonEmpty++ }
        }
        # raiden publishes 'geometry' 1:1 with raiden-geometry.tsv (RealPlayRaidenBeamInstance.cs:2502)
        # and 'rows' as the sum of 1+targets+bones points, which is NOT the TSV line count (one line
        # carries all targets/bones of a sample). Declare the geometry-array length; keep the point
        # count as a note only, never mixed into a line-count mismatch.
        $instancePointRows = [int](Get-Prop $Instance 'rows')
        $declaredRows = @(Get-Prop $Instance 'geometry').Count
        if ($instancePointRows -gt 0) { $Notes.Add('raiden-instance-point-rows=' + $instancePointRows + ':tsv-sample-rows=' + $tsv.Rows.Count) }
        $rowDrops = [int](Get-Prop $Instance 'rowDrops')
    } elseif ($kind -eq 'chain') {
        if (-not (Test-Prop $Instance 'rounds')) { $Uncovered.Add('position-source-missing:rounds[].chains[].nodes[].motionRows'); return $null }
        $source = 'rounds[].chains[].nodes[].motionRows'
        $chainBounded = $false
        foreach ($round in @(Get-Prop $Instance 'rounds')) {
            foreach ($chain in @(Get-Prop $round 'chains')) {
                foreach ($node in @(Get-Prop $chain 'nodes')) {
                    # A bounded node publishes at most motionRowLimit rows; its declared row count is
                    # therefore capped at that same limit. 'motionRowsBounded' is a truncation fact,
                    # not a declared-vs-published mismatch.
                    $nodeLimit = Get-Prop $node 'motionRowLimit'
                    $nodeTotal = [int](Get-Prop $node 'motionRowsTotal')
                    if ($null -ne $nodeLimit -and $nodeLimit -gt 0 -and $nodeTotal -gt [int]$nodeLimit) { $nodeTotal = [int]$nodeLimit }
                    $declaredRows += $nodeTotal
                    if ((Get-Prop $node 'motionRowsBounded') -eq $true) { $chainBounded = $true }
                    foreach ($row in @(Get-Prop $node 'motionRows')) {
                        $point = ConvertTo-MotionPoint (Get-Prop $row 'x') (Get-Prop $row 'y')
                        $series.Add([pscustomobject]@{ key=[string](Get-Prop $node 'worldId'); frame=$(Get-Prop $row 'tick'); x=$(if ($null -ne $point) { $point.x } else { [double]::NaN }); y=$(if ($null -ne $point) { $point.y } else { [double]::NaN }) })
                        $residuals.Add((Get-Prop $row 'trueResidual'))
                    }
                }
            }
        }
        # minilead ruling 2026-10-22: a published cap/refusal counter is a declared coverage gap, not
        # an unexpected drop; it stays out of the verdict and is published as declaredUncovered.
        $rowDrops = [int](Get-Prop $Instance 'motionRowsDropped')
        if ($chainBounded) { $Declared.Add('motion-coverage-capped:motionRowsBounded') }
        if ($rowDrops -gt 0) { $Declared.Add('motion-coverage-capped:motionRowsDropped=' + $rowDrops) }
    } elseif ($kind -eq 'mgr') {
        if (-not (Test-Prop $Instance 'allLaserNodes')) { $Uncovered.Add('position-source-missing:allLaserNodes[].motion'); return $null }
        $source = 'allLaserNodes[].motion'
        foreach ($node in @(Get-Prop $Instance 'allLaserNodes')) {
            $declaredRows += [int](Get-Prop $node 'motionRowsTotal')
            foreach ($row in @(Get-Prop $node 'motion')) {
                $point = ConvertTo-MotionPoint (Get-Prop $row 'x') (Get-Prop $row 'y')
                $frame = Get-Prop $row 'tick'
                if ($null -eq $frame) { $frame = Get-Prop $row 'localTick' }
                $series.Add([pscustomobject]@{ key=[string](Get-Prop $node 'worldId'); frame=$frame; x=$(if ($null -ne $point) { $point.x } else { [double]::NaN }); y=$(if ($null -ne $point) { $point.y } else { [double]::NaN }) })
                $residuals.Add((Get-Prop $row 'speedResidual'))
            }
        }
        $rowDrops = [int](Get-Prop $Instance 'samplesDropped')
        $nodesDropped = [int](Get-Prop $Instance 'nodesDropped')
        if ($nodesDropped -gt 0) { $Declared.Add('motion-coverage-capped:nodesDropped=' + $nodesDropped) }
        if ($rowDrops -gt 0) { $Declared.Add('motion-coverage-capped:samplesDropped=' + $rowDrops) }
    } elseif ($kind -eq 'bh') {
        if (-not (Test-Prop $Instance 'fields')) { $Uncovered.Add('position-source-missing:fields[].samplePoints'); return $null }
        $source = 'fields[].samplePoints'
        foreach ($field in @(Get-Prop $Instance 'fields')) {
            $declaredRows += [int](Get-Prop $field 'samples')
            foreach ($pointRow in @(Get-Prop $field 'samplePoints')) {
                $point = ConvertTo-MotionPoint (Get-Prop $pointRow 'x') (Get-Prop $pointRow 'y')
                $series.Add([pscustomobject]@{ key=[string](Get-Prop $field 'ordinal'); frame=$null; x=$(if ($null -ne $point) { $point.x } else { [double]::NaN }); y=$(if ($null -ne $point) { $point.y } else { [double]::NaN }) })
            }
        }
        $Declared.Add('motion-timeline-unavailable:bh-sample-points')
        $rowDrops = [int](Get-Prop $Instance 'rowDrops')
    } elseif ($kind -eq 'trail') {
        if (-not (Test-Prop $Instance 'zones')) { $Uncovered.Add('position-source-missing:zones'); return $null }
        $source = 'zones'
        $declaredRows = [int](Get-Prop $Instance 'rows')
        $rowDrops = [int](Get-Prop $Instance 'rowDrops')
        foreach ($zone in @(Get-Prop $Instance 'zones')) {
            $point = ConvertTo-MotionPoint (Get-Prop $zone 'spawnX') (Get-Prop $zone 'spawnY')
            $series.Add([pscustomobject]@{ key=[string](Get-Prop $zone 'ordinal'); frame=(Get-Prop $zone 'spawnFrame'); x=$(if ($null -ne $point) { $point.x } else { [double]::NaN }); y=$(if ($null -ne $point) { $point.y } else { [double]::NaN }) })
            $residuals.Add((Get-Prop $zone 'delayObserved'))
        }
    } elseif ($kind -eq 'circleburst') {
        if (-not (Test-Prop $Instance 'allNodes') -and -not (Test-Prop $Instance 'remoteProjectiles')) { $Uncovered.Add('position-source-missing:allNodes[]/remoteProjectiles[]'); return $null }
        $source = 'allNodes[]/remoteProjectiles[]'
        foreach ($node in @(Get-Prop $Instance 'allNodes')) {
            $series.Add([pscustomobject]@{ key=('node:' + [string](Get-Prop $node 'ordinal')); frame=(Get-Prop $node 'fireFrame'); x=$null; y=$null })
        }
        foreach ($replica in @(Get-Prop $Instance 'remoteProjectiles')) {
            $point = ConvertTo-MotionPoint (Get-Prop $replica 'firstX') (Get-Prop $replica 'firstY')
            $series.Add([pscustomobject]@{ key=('replica:' + [string](Get-Prop $replica 'id')); frame=(Get-Prop $replica 'firstFrame'); x=$(if ($null -ne $point) { $point.x } else { [double]::NaN }); y=$(if ($null -ne $point) { $point.y } else { [double]::NaN }) })
        }
        # circleburst publishes 'endpoints' (allNodes count) and the remoteProjectiles array; both are
        # declared counts, so a cropped series can be detected instead of self-certifying.
        $declaredRows = [int](Get-Prop $Instance 'endpoints') + @(Get-Prop $Instance 'remoteProjectiles').Count
        $seriesDrops = [int](Get-Prop $Instance 'seriesDrops')
        $remoteIdsDropped = [int](Get-Prop $Instance 'remoteIdsDropped')
        $rowDrops = $seriesDrops + $remoteIdsDropped
        if ($seriesDrops -gt 0) { $Declared.Add('motion-coverage-capped:seriesDrops=' + $seriesDrops) }
        if ($remoteIdsDropped -gt 0) { $Declared.Add('motion-coverage-capped:remoteIdsDropped=' + $remoteIdsDropped) }
    } elseif ($kind -eq 'dragun') {
        if (-not (Test-Prop $Instance 'runs')) { $Uncovered.Add('position-source-missing:runs[].shots[].motionRows'); return $null }
        $source = 'runs[].shots[].motionRows'
        foreach ($round in @(Get-Prop $Instance 'runs')) {
            foreach ($shot in @(Get-Prop $round 'shots')) {
                # The shot's own 'samples' count is the declared Motion sample count; the published
                # motionRows array is bounded and can be compared against it.
                $shotSamples = Get-Prop $shot 'samples'
                if ($null -ne $shotSamples) { $declaredRows += [int]$shotSamples }
                foreach ($row in @(Get-Prop $shot 'motionRows')) {
                    $point = ConvertTo-MotionPoint (Get-Prop $row 'x') (Get-Prop $row 'y')
                    $series.Add([pscustomobject]@{ key=[string](Get-Prop $shot 'worldId'); frame=(Get-Prop $row 'tick'); x=$(if ($null -ne $point) { $point.x } else { [double]::NaN }); y=$(if ($null -ne $point) { $point.y } else { [double]::NaN }) })
                    $residuals.Add((Get-Prop $row 'centreError'))
                }
            }
        }
        if ($declaredRows -eq 0) { $declaredRows = $series.Count }
        $budgetSkipped = [int](Get-Prop $Instance 'motionBudgetSkipped')
        if ($budgetSkipped -gt 0) { $Declared.Add('motion-coverage-capped:budget-skipped=' + $budgetSkipped) }
        $rowDrops = 0
    } else {
        $Uncovered.Add('position-source-missing:no-motion-kind'); return $null
    }
    if ($series.Count -eq 0) { $Uncovered.Add('motion-rows-empty:' + $source) }
    if ($declaredRows -gt 0 -and $series.Count -lt $declaredRows) { Add-Reason $Reasons 'position-rows-declared-mismatch' ($RoleName + ':' + $source + ':published=' + $series.Count + ':declared=' + $declaredRows) }
    if ($bonesRows -gt 0 -and $bonesNonEmpty -eq 0) { Add-Reason $Reasons 'position-bones-empty' ($RoleName + ':raiden-geometry.tsv') }
    if ($bonesRows -gt 0 -and $normalsNonEmpty -eq 0) { $Notes.Add('position-normals-empty:' + $RoleName + ':raiden-geometry.tsv') }
    $metrics = Get-MotionMetrics $series $residuals $declaredRows $rowDrops
    $metrics['kind'] = $kind
    $metrics['source'] = $source
    $metrics['bonesRows'] = $bonesRows
    $metrics['bonesNonEmpty'] = $bonesNonEmpty
    $metrics['normalsNonEmpty'] = $normalsNonEmpty
    $metrics['positiveControl'] = [ordered]@{
        basis = 'instance-declared rows vs published Motion rows (Motion has no frame table; this is its count control)'
        rowsMatchDeclared = ($declaredRows -eq 0 -or $series.Count -ge $declaredRows)
        rowDropsZero = ($rowDrops -eq 0)
        ok = (($declaredRows -eq 0 -or $series.Count -ge $declaredRows) -and $rowDrops -eq 0)
    }
    return $metrics
}
function Read-MotionCross([string]$Dir, [string]$RoleName, $Reasons, $Uncovered, $Notes) {
    # Motion runs do write the shared cross series (density source) but the performance-only gates
    # (frame table, duplicate frame, frame gap, minimum rows) do not apply: a Motion window must not
    # be failed for a missing Performance frame table.
    $path = Join-Path $Dir $spec.cross
    # minilead ruling (GO.md 5, 2026-10-22): a Motion run carries no Performance frame table and the
    # cross series is optional. Its absence never flips the verdict; the density section then reports
    # its own declared 'density-source-missing' (a missing source is never published as zero load).
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    $tsv = Read-Tsv $path
    if ($null -eq $tsv) { return $null }
    foreach ($column in @('seconds','phase','frameMs','worldProjectiles','gc0','frame')) {
        if ($tsv.Header -notcontains $column) { Add-Reason $Reasons 'case-frames-missing-column' ($spec.cross + ':' + $column); return $null }
    }
    if ($tsv.Rows.Count -eq 0) { return $null }
    $rows = [System.Collections.Generic.List[object]]::new()
    foreach ($row in $tsv.Rows) {
        try {
            $rows.Add([pscustomobject]@{
                frame = [int]::Parse($row.frame, $inv)
                phase = [int]::Parse($row.phase, $inv)
                seconds = [double]::Parse($row.seconds, $inv)
                frameMs = [double]::Parse($row.frameMs, $inv)
                worldProjectiles = [int]::Parse($row.worldProjectiles, $inv)
                gc0 = [int]::Parse($row.gc0, $inv)
            })
        } catch { Add-Reason $Reasons 'case-frames-invalid-number' ($spec.cross + ':' + $RoleName); return $null }
    }
    return $rows
}
function Read-Density($CrossRows, $Instance, $Declared) {
    # minilead ruling (GO.md 5, 2026-10-22): a Motion run may omit the cross series. A missing cross is
    # reported as a declared 'density-source-missing:cross' (never silently replaced by a zero or by
    # unrelated instance counters); density is a report-only section and never flips the verdict.
    if ($null -eq $CrossRows) { $Declared.Add('density-source-missing:cross'); return $null }
    $phase2 = @()
    if ($null -ne $CrossRows) { $phase2 = @($CrossRows | Where-Object { $_.phase -eq 2 }) }
    if ($phase2.Count -gt 0) {
        $values = @($phase2 | ForEach-Object { [double]$_.worldProjectiles })
        $positive = @($values | Where-Object { $_ -gt 0 })
        $peak = ($values | Measure-Object -Maximum).Maximum
        $density = [ordered]@{
            source = 'cross:worldProjectiles'
            phase2Frames = $phase2.Count
            framesWithLoad = $positive.Count
            loadCoverage = [math]::Round($positive.Count / [double]$phase2.Count, 4)
            peak = [math]::Round([double]$peak, 4)
            mean = [math]::Round((($values | Measure-Object -Average).Average), 4)
            sum = [math]::Round((($values | Measure-Object -Sum).Sum), 4)
        }
        if ($peak -le 0) { $Declared.Add('density-source-missing:cross-all-zero') }
        return $density
    }
    $windowFrames = Get-Prop $Instance 'windowFrames'
    $windowBulletFrames = Get-Prop $Instance 'windowBulletFrames'
    $windowPeakBullets = Get-Prop $Instance 'windowPeakBullets'
    if ($null -ne $windowBulletFrames -or $null -ne $windowPeakBullets) {
        $peak = if ($null -ne $windowPeakBullets) { [double]$windowPeakBullets } else { 0.0 }
        $density = [ordered]@{
            source = 'instance-json:windowBulletFrames/windowPeakBullets'
            phase2Frames = $(if ($null -ne $windowFrames) { [int]$windowFrames } else { $null })
            framesWithLoad = $(if ($null -ne $windowBulletFrames) { [int]$windowBulletFrames } else { $null })
            loadCoverage = $(if ($null -ne $windowFrames -and [int]$windowFrames -gt 0 -and $null -ne $windowBulletFrames) { [math]::Round([int]$windowBulletFrames / [double][int]$windowFrames, 4) } else { $null })
            peak = [math]::Round($peak, 4)
            mean = $null
            sum = $null
        }
        if ($peak -le 0) { $Declared.Add('density-source-missing:instance-all-zero') }
        return $density
    }
    $created = Get-Prop $Instance 'created'
    $peakAlive = Get-Prop $Instance 'peakAlive'
    if ($null -ne $created -or $null -ne $peakAlive) {
        $peak = if ($null -ne $peakAlive) { [double]$peakAlive } else { 0.0 }
        $density = [ordered]@{
            source = 'instance-json:created/peakAlive'
            phase2Frames = $null
            framesWithLoad = $null
            loadCoverage = $null
            peak = [math]::Round($peak, 4)
            mean = $null
            sum = $null
            created = $(if ($null -ne $created) { [int]$created } else { $null })
        }
        if ($peak -le 0) { $Declared.Add('density-source-missing:instance-all-zero') }
        return $density
    }
    $Declared.Add('density-source-missing')
    return $null
}
function Read-Hooks([string]$Dir, $Instance, $Declared) {
    # Density counters (windowBulletFrames/windowPeakBullets) are not appearance/audio hooks and are
    # intentionally excluded here; the hook section only forwards appearance/audio evidence counts.
    $hookNames = @('uvChanges','animatedUvChanges','vertexPeak','impactVisible','everImpactVisible','sceneBeamCount','sceneBeamSamples','zoneRendererCount','zonesSpawned','zonesDespawned','damageEvents','fireEffects','remoteReceived','remoteSampled','remoteRendererDisabledSamples','remoteMissingSpriteSamples','windowCoveredNodes','sightings','overlapsTotal','rowCap')
    $found = [ordered]@{}
    $stack = [System.Collections.Generic.Stack[object]]::new()
    if ($null -ne $Instance) { $stack.Push($Instance) }
    $visited = 0
    while ($stack.Count -gt 0 -and $visited -lt 20000) {
        $node = $stack.Pop()
        $visited++
        if ($null -eq $node) { continue }
        if (($node -is [System.Collections.IEnumerable]) -and -not ($node -is [string]) -and -not ($node -is [System.Management.Automation.PSCustomObject])) {
            foreach ($item in @($node)) { $stack.Push($item) }
            continue
        }
        if (-not ($node -is [System.Management.Automation.PSCustomObject])) { continue }
        foreach ($property in $node.PSObject.Properties) {
            if ($hookNames -contains $property.Name) {
                if (-not $found.Contains($property.Name)) { $found[$property.Name] = [ordered]@{ occurrences=0; sum=0.0; max=$null } }
                $entry = $found[$property.Name]
                $entry.occurrences++
                $value = $property.Value
                if ($value -is [bool]) { continue }
                try {
                    $number = [double]$value
                    $entry.sum += $number
                    if ($null -eq $entry.max -or $number -gt $entry.max) { $entry.max = $number }
                } catch { }
            } elseif ($property.Value -is [System.Management.Automation.PSCustomObject] -or (($property.Value -is [System.Collections.IEnumerable]) -and -not ($property.Value -is [string]))) {
                $stack.Push($property.Value)
            }
        }
    }
    foreach ($name in @('fx-damage-attribution.tsv','teammate-presentation.json')) {
        $path = Join-Path $Dir $name
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $rows = 0
            if ($name -like '*.tsv') { $rows = [math]::Max(0, @(Get-Content -LiteralPath $path).Count - 1) }
            else {
                $json = Read-Json $path
                if ($null -ne $json) {
                    if ($json -is [System.Array]) { $rows = @($json).Count }
                    else { $rows = @($json.PSObject.Properties).Count }
                }
            }
            $found[$name] = [ordered]@{ occurrences=1; rows=$rows; sha256=(Get-Sha256 $path) }
        } else { $Declared.Add('hook-source-missing:' + $name) }
    }
    if ($found.Count -eq 0) { $Declared.Add('hook-source-missing:instance-json') }
    return $found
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
# #23x D3: declared coverage gaps contributed by the new density/hook/Motion-cap sections live in
# their own additive field so the frozen #23c 'declaredUncovered' list keeps its exact contents
# (GO.md 5 R-4: existing fields unchanged, new keys only).
$allDeclaredCoverage = [System.Collections.Generic.List[string]]::new()
$allNotes = [System.Collections.Generic.List[string]]::new()
foreach ($reason in $globalReasons) { $allReasons.Add($reason) }

# #23x D3-B: resolve the observation mode once for the whole run. 'auto' follows
# instance.measurement (all roles must agree; an unknown measurement is INVALID, never silently
# treated as a Performance run). Explicit performance/motion still validate every role instance.
$roleInstances = @{}
$roleMeasurements = @{}
foreach ($roleName in $Role) {
    $roleInstances[$roleName] = Read-Json (Join-Path (Join-Path $Run $roleName) 'projectile-instance.json')
    $roleMeasurements[$roleName] = $(if ($null -ne $roleInstances[$roleName]) { [string]$roleInstances[$roleName].measurement } else { $null })
}
$resolvedAnalysisMode = $AnalysisMode
if ($AnalysisMode -eq 'auto') {
    $resolvedAnalysisMode = 'performance'
    $seenMeasurements = @($roleMeasurements.Values | Where-Object { $null -ne $_ -and [string]$_ -ne '' } | Sort-Object -Unique)
    if ($seenMeasurements.Count -eq 1) {
        if ([string]$seenMeasurements[0] -eq 'Motion') { $resolvedAnalysisMode = 'motion' }
        elseif ([string]$seenMeasurements[0] -ne 'Performance') { $resolvedAnalysisMode = 'invalid' }
    } elseif ($seenMeasurements.Count -gt 1) { $resolvedAnalysisMode = 'invalid' }
}

foreach ($roleName in $Role) {
    $dir = Join-Path $Run $roleName
    $reasons = [System.Collections.Generic.List[object]]::new()
    $uncovered = [System.Collections.Generic.List[string]]::new()
    $declared = [System.Collections.Generic.List[string]]::new()
    $declaredCoverage = [System.Collections.Generic.List[string]]::new()
    $notes = [System.Collections.Generic.List[string]]::new()
    $aux = [ordered]@{ beforeCaseFrames = 0; afterCaseFrames = 0 }
    $instance = $null
    $capture = $null
    $frameTable = $null
    $crossRows = $null
    $activityInfo = $null
    $motionInfo = $null
    $density = $null
    $hooks = $null
    $roleMode = $resolvedAnalysisMode
    $windows = [ordered]@{ pre=$null; load=$null; activeLoad=$null; noFieldOrIncoming=$null; idleLoad=$null; tail=$null }
    $phaseComposition = [ordered]@{ phase0=0; phase1=0; phase2=0; phase3=0 }
    if ($identityBlocked) {
        Add-Reason $reasons 'identity-expected-missing' 'windows-not-computed'
    } else {
        $instance = $roleInstances[$roleName]
        if ($null -eq $instance) {
            Add-Reason $reasons 'case-json-missing' $roleName
        } else {
            if ([string]$instance.role -ne $roleName) { Add-Reason $reasons 'case-json-invalid' 'role' }
            if ([string]$instance.instanceId -ne $Case) { Add-Reason $reasons 'case-json-invalid' ('instanceId=' + [string]$instance.instanceId) }
            # #23x D3-B: the measurement must match the resolved/declared mode. Auto with an unknown
            # measurement is INVALID; a Motion instance can never be analysed as Performance.
            if ($roleMode -eq 'motion') {
                if ([string]$instance.measurement -ne 'Motion') { Add-Reason $reasons 'case-json-invalid' ('measurement=' + [string]$instance.measurement) }
            } elseif ($roleMode -eq 'performance') {
                if ([string]$instance.measurement -ne 'Performance') { Add-Reason $reasons 'case-json-invalid' ('measurement=' + [string]$instance.measurement) }
            } else {
                Add-Reason $reasons 'case-json-invalid' ('measurement=' + [string]$instance.measurement)
            }
            if ([string]$instance.status -ne 'NATIVE_OBSERVED_REVIEW_REQUIRED') { Add-Reason $reasons 'case-json-invalid' ('status=' + [string]$instance.status) }
            if ($instance.validated -ne $true -or $instance.passed -ne $true) { Add-Reason $reasons 'case-json-invalid' 'validated/passed' }
            $failedChecks = @($instance.checks | Where-Object { $null -ne $_ -and $_.passed -ne $true }).Count
            if ($failedChecks -gt 0) { Add-Reason $reasons 'case-json-invalid' ('checks-failed=' + $failedChecks) }
            if ([int]$instance.rowDrops -ne 0 -or [int]$instance.frameDrops -ne 0) { Add-Reason $reasons 'frame-observations-dropped' ($roleName + ':rows=' + $instance.rowDrops + ':frames=' + $instance.frameDrops) }
        }
        if ($roleMode -eq 'motion') {
            # #23x D3-C2: Motion has no frame table and no Performance profile gate. Existing tables
            # are read report-only (never mixed into a percentile table); absence is not INVALID.
            $capture = Read-CaptureProfile $dir $reasons $uncovered -AllowNonPerformance
            if (Test-Path -LiteralPath (Join-Path $dir 'frame-times.tsv') -PathType Leaf) {
                $frameTable = Read-FrameTable $dir $roleName $reasons $uncovered $notes 0
                if ($null -ne $frameTable) { $notes.Add('motion-frame-times-report-only:n=' + $frameTable.ByFrame.Count) }
            } else { $notes.Add('motion-frame-times-absent:allowed') }
            $crossRows = Read-MotionCross $dir $roleName $reasons $uncovered $notes
            if ($null -ne $instance) { $motionInfo = Read-MotionSource $dir $roleName $instance $reasons $uncovered $declaredCoverage $notes }
        } else {
            $capture = Read-CaptureProfile $dir $reasons $uncovered
            $frameTable = Read-FrameTable $dir $roleName $reasons $uncovered $notes $effectiveMinRoleRows
            $crossRows = Read-CrossTable $dir $roleName $reasons $uncovered $notes $effectiveMinRoleRows
        }
        if ($roleMode -ne 'motion' -and $null -ne $frameTable -and $null -ne $crossRows) {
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
        # #23x D3-C3/C4: density and hook counts are report-only. A missing source is declared
        # UNCOVERED (it never flips the verdict and is never published as a zero reading).
        $density = Read-Density $crossRows $instance $declaredCoverage
        $hooks = Read-Hooks $dir $instance $declaredCoverage
    }
    $verdict = 'VALID'
    if ($reasons.Count -gt 0) { $verdict = 'INVALID' } elseif ($uncovered.Count -gt 0) { $verdict = 'UNCOVERED' }
    foreach ($reason in $reasons) { $allReasons.Add($reason) }
    foreach ($item in $uncovered) { $allUncovered.Add($item) }
    foreach ($item in $declared) { $allDeclared.Add($item) }
    foreach ($item in $declaredCoverage) { $allDeclaredCoverage.Add($item) }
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
        # #23x D3-F (minilead R-4): additive keys only; the frozen #23c keys above keep their names
        # and values, so a deep compare of the baseline fields is unchanged.
        analysisMode = $roleMode
        motion = $motionInfo
        density = $density
        hooks = $hooks
        declaredCoverage = @($declaredCoverage)
        windows = $windows
    }
}

# #23x D3-F closure (metis-plan v2 §F-1): the top-level declaredUncovered is the stable-order
# union of the frozen per-role declaredUncovered list and the additive declaredCoverage list.
# Per-role frozen fields (GO R-4) are untouched; duplicates keep their first occurrence.
$allDeclaredTop = [System.Collections.Generic.List[string]]::new()
foreach ($item in $allDeclared) { if (-not $allDeclaredTop.Contains($item)) { $allDeclaredTop.Add($item) } }
foreach ($item in $allDeclaredCoverage) { if (-not $allDeclaredTop.Contains($item)) { $allDeclaredTop.Add($item) } }

$overallVerdict = 'VALID'
if ($allReasons.Count -gt 0) { $overallVerdict = 'INVALID' } elseif ($allUncovered.Count -gt 0) { $overallVerdict = 'UNCOVERED' }

$comparison = [ordered]@{
    status='UNAVAILABLE'; basis=$null
    clientOnlyNonGcOver100=$null; clientOnlyNonGcOver100_rawDelta=$null
    nonGcP95Delta=$null; nonGcP99Delta=$null; nonGcOver50Delta=$null; nonGcOver100Delta=$null
    createdA=$null; createdB=$null; activeLoadAux=$null
}
$motionRun = ($resolvedAnalysisMode -eq 'motion')
if ($motionRun) {
    # #23x D3-C2: a Motion analysis has no percentile table, so the A/B percentile comparison is
    # explicitly not applicable instead of being computed from Motion rows.
    $comparison.status = 'NOT-APPLICABLE:motion'
    $comparison.basis = 'motion-analysis carries no percentile table; no clientOnly/A-B percentile comparison is computed'
}
if (-not $motionRun -and $Role.Count -ge 2 -and $overallVerdict -ne 'INVALID') {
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
    # #23x D3-F: schema 2 adds sections/measurement fields; every pre-existing key keeps its name and
    # meaning (the frozen #23c consumers keep reading the same rows).
    schema = 2
    reportOnly = $true
    analyzer = 'analyze_fx_instance_performance.ps1'
    generatedUtc = (Get-Date).ToUniversalTime().ToString('o')
    case = $Case
    run = $Run
    roles = @($Role)
    mode = $Mode
    analysisMode = $resolvedAnalysisMode
    analysisModeRequested = $AnalysisMode
    minRoleRows = $effectiveMinRoleRows
    sections = [ordered]@{
        performance = $(if ($motionRun) { 'not-applicable:motion' } else { 'present' })
        position = $(if ($motionRun) { 'per-role motion rows (report-only)' } else { 'pointers-only:performance' })
        density = 'per-role report-only (no threshold)'
        hooks = 'per-role report-only (no audio/appearance verdict)'
    }
    identity = [ordered]@{ installedHash=$installedHash; productHash=$productHash; expectedInstalledHash=$ExpectedInstalledHash; expectedProductSha256=$ExpectedProductSha256; checked=($Mode -eq 'evidence') }
    verdict = $overallVerdict
    reasons = @($allReasons)
    uncovered = @($allUncovered)
    declaredUncovered = @($allDeclaredTop)
    declaredCoverage = @($allDeclaredCoverage)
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
        'Mode=smoke does not issue an identity verdict; it records the measured identity for historical runs.',
        'AnalysisMode=motion is report-only: it publishes Motion rows/stride/rowDrops/position deltas and never a Performance conclusion. Motion has no percentile table; a Motion analysis cannot be quoted as a performance reading.',
        'Position deltas are readings, not pass criteria; no displacement threshold is applied here.',
        'Density counters are per-role report-only (A and B are published separately, no threshold, no A/B load-equality claim). Hook counts are report-only and never an audio/appearance verdict.',
        'This analyzer never emits a product PASS/FAIL field; VALID/INVALID/UNCOVERED only describe the analysis inputs.',
        'Declared gaps are closed at the top level: declaredUncovered is the stable-order union of the frozen per-role list and the additive declaredCoverage list (deduplicated, first occurrence wins); per-role frozen fields keep their exact baseline values. The analyzer is report-only (reportOnly=true) and never emits a product PASS/FAIL verdict field.'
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
if ($motionRun) {
    # #23x D3-C2: a Motion analysis writes exactly one file (motion-analysis-<case>.json). It never
    # writes a performance table or a trajectory table, so Motion rows cannot leak into a percentile
    # table and no reader can mistake it for a Performance reading.
    $output | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $Out ('motion-analysis-' + $Case + '.json')) -Encoding utf8NoBOM
} else {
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
}

Write-Output ('FX-INSTANCE ' + $overallVerdict + ' case=' + $Case + ' mode=' + $resolvedAnalysisMode + ' roles=' + ($Role -join ',') + ' reasons=' + @($allReasons).Count + ' uncovered=' + @($allUncovered).Count)
if ($overallVerdict -eq 'VALID') { exit 0 } elseif ($overallVerdict -eq 'UNCOVERED') { exit 3 } else { exit 2 }
