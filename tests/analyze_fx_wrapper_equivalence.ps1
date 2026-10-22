#requires -Version 7.0
# #23x D6 (M1) trail Performance: wrapper-equivalent offline assertions (report-only; never a product PASS/FAIL).
# The wrapper tests/test_trail_zone_delayed_hit_native.ps1 cannot run a Performance profile (it does not
# forward -ProbeProfile/-FrameTiming), so a Performance run is executed runner-direct and this tool replays
# the wrapper assertions (wrapper:69-99 + TESTS-DESIGN-23x.md 7.3 items 1-4) over the run directory.
# D6-C1 (analyzer three-state) and D6-C2 (published readings) are delegated to
# tests/analyze_fx_instance_performance.ps1 and evaluated from its output JSON when supplied (-AnalysisJson).
# D6-C3 is a fixed structural-UNCOVERED list and never flips the verdict.
# Boundary: issue=48 is the fixture identifier (RealPlayTrailZoneInstance.cs:1678), not a check count; the
# peer checks array is only asserted non-empty and all-passed (:1697). windowBulletFrames has no source in
# RealPlayTrailZoneInstance.cs, so the A empty-window proxy is frames>0 (:1708) and sampleSeconds>0 (:1707).
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Run,
    [Parameter(Mandatory = $true)][string]$Out,
    [string[]]$Role = @('A','B'),
    [string]$AnalysisJson = '',
    [string]$ExpectedInstalledHash = '',
    [string]$ExpectedProductSha256 = '',
    [int]$MinRoleRows = 600,
    [string]$Case = 'trail-zone-delayed-hit'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$Run = [IO.Path]::GetFullPath($Run)
$Out = [IO.Path]::GetFullPath($Out)
if (-not (Test-Path -LiteralPath $Run -PathType Container)) { throw "Run directory missing: $Run" }
$null = New-Item -ItemType Directory -Path $Out -Force

function Read-JsonStable([string]$Path) {
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            try {
                $first = Get-Content -LiteralPath $Path -Raw
                Start-Sleep -Milliseconds 15
                $second = Get-Content -LiteralPath $Path -Raw
                if ($first -eq $second -and $first.Trim().Length -gt 0) { return ($first | ConvertFrom-Json) }
            } catch { }
        }
        if ($attempt -lt 3) { Start-Sleep -Milliseconds 150 }
    }
    return $null
}
function Get-Prop($Object, [string]$Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}
function Get-Sha([string]$Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant() }
    return $null
}
function Is-Hex64([string]$Value) { return ($Value -match '^[0-9A-Fa-f]{64}$') }
function Add-Entry($List, [string]$Name, [string]$Status, [string]$Detail) {
    $List.Add([ordered]@{ name = $Name; status = $Status; detail = $Detail })
}
function Get-Status($Entries) {
    if (@($Entries | Where-Object { $_.status -eq 'FAIL' }).Count -gt 0) { return 'FAIL' }
    if (@($Entries | Where-Object { $_.status -eq 'UNCOVERED' }).Count -gt 0) { return 'UNCOVERED' }
    return 'PASS'
}

$result = Read-JsonStable (Join-Path $Run 'result.json')
$peers = @{}
$captures = @{}
foreach ($roleName in $Role) {
    $peers[$roleName] = Read-JsonStable (Join-Path (Join-Path $Run $roleName) 'projectile-instance.json')
    $captures[$roleName] = Read-JsonStable (Join-Path (Join-Path $Run $roleName) 'capture-profile.json')
}
$analysis = $null
if (-not [string]::IsNullOrWhiteSpace($AnalysisJson)) { $analysis = Read-JsonStable $AnalysisJson }

# Record-only reading (sisyphus camera-view requirement): cameraView comes from result.json
# (tests/run_real_play_probe.ps1:1257). It never participates in the verdict; a native view is a
# warning that the run is not directly comparable with the new room-wide baseline.
$cameraView = $null
$cameraViewStatus = 'UNCOVERED'
$cameraViewNote = 'result.json has no cameraView field (run_real_play_probe.ps1:1257); observation view unknown'
if ($null -ne $result) {
    $rawCameraView = Get-Prop $result 'cameraView'
    if ($null -ne $rawCameraView -and -not [string]::IsNullOrWhiteSpace([string]$rawCameraView)) {
        $cameraView = [string]$rawCameraView
        if ($cameraView -ieq 'room') {
            $cameraViewStatus = 'RECORDED'
            $cameraViewNote = 'cameraView=room (room-wide observation view)'
        } elseif ($cameraView -ieq 'native') {
            $cameraViewStatus = 'RECORDED_WARNING'
            $cameraViewNote = 'different camera view: not directly comparable (cameraView=native vs room-wide baseline); record-only, no verdict change'
        } else {
            $cameraViewStatus = 'RECORDED'
            $cameraViewNote = 'cameraView=' + $cameraView
        }
    }
}

# ---------------- D6-C0: wrapper-equivalent assertions ----------------
$c0 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $result) {
    Add-Entry $c0 'input:result.json' 'UNCOVERED' 'result.json missing or unreadable'
} else {
    Add-Entry $c0 'result:status-pass' $(if ([string](Get-Prop $result 'status') -ceq 'PASS') { 'PASS' } else { 'FAIL' }) ('status=' + [string](Get-Prop $result 'status'))
    Add-Entry $c0 'result:launched-2' $(if ([int](Get-Prop $result 'launched') -eq 2) { 'PASS' } else { 'FAIL' }) ('launched=' + [string](Get-Prop $result 'launched'))
    Add-Entry $c0 'result:failure-empty' $(if ([string]::IsNullOrEmpty([string](Get-Prop $result 'failure'))) { 'PASS' } else { 'FAIL' }) ('failure=' + [string](Get-Prop $result 'failure'))
    $probeProfile = [string](Get-Prop $result 'probeProfile')
    $captureProfileArgv = [string](Get-Prop $result 'captureProfile')
    Add-Entry $c0 'argv:probe-profile-performance' $(if ($probeProfile -ceq 'Performance') { 'PASS' } else { 'FAIL' }) ('result.probeProfile=' + $probeProfile)
    Add-Entry $c0 'argv:capture-profile-performance' $(if ($captureProfileArgv -ceq 'Performance') { 'PASS' } else { 'FAIL' }) ('result.captureProfile=' + $captureProfileArgv)
    $installed = [string](Get-Prop $result 'installedHash')
    $product = [string](Get-Prop $result 'productHash')
    Add-Entry $c0 'identity:64hex' $(if ((Is-Hex64 $installed) -and (Is-Hex64 $product)) { 'PASS' } else { 'FAIL' }) ('installed=' + $installed + ' product=' + $product)
    Add-Entry $c0 'identity:installed-eq-product' $(if ($installed -ieq $product) { 'PASS' } else { 'FAIL' }) 'installedHash must equal productHash for the same-SHA retained candidate'
    if (-not [string]::IsNullOrWhiteSpace($ExpectedInstalledHash)) {
        Add-Entry $c0 'identity:installed-match' $(if ($installed -ieq $ExpectedInstalledHash) { 'PASS' } else { 'FAIL' }) ('expected=' + $ExpectedInstalledHash)
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedProductSha256)) {
        Add-Entry $c0 'identity:product-match' $(if ($product -ieq $ExpectedProductSha256) { 'PASS' } else { 'FAIL' }) ('expected=' + $ExpectedProductSha256)
    }
}
$peerRows = @{}
foreach ($roleName in $Role) {
    $peer = $peers[$roleName]
    $rows = [System.Collections.Generic.List[object]]::new()
    $peerRows[$roleName] = $rows
    if ($null -eq $peer) {
        Add-Entry $rows ('input:' + $roleName) 'UNCOVERED' ($roleName + '/projectile-instance.json missing or unreadable')
        continue
    }
    Add-Entry $rows 'issue-fixture-48' $(if ([int](Get-Prop $peer 'issue') -eq 48) { 'PASS' } else { 'FAIL' }) ('issue=' + [string](Get-Prop $peer 'issue') + ' (fixture identifier, not a check count)')
    Add-Entry $rows 'instance-id' $(if ([string](Get-Prop $peer 'instanceId') -ceq $Case) { 'PASS' } else { 'FAIL' }) ([string](Get-Prop $peer 'instanceId'))
    Add-Entry $rows 'measurement-performance' $(if ([string](Get-Prop $peer 'measurement') -ceq 'Performance') { 'PASS' } else { 'FAIL' }) ([string](Get-Prop $peer 'measurement'))
    Add-Entry $rows 'validated' $(if ((Get-Prop $peer 'validated') -eq $true) { 'PASS' } else { 'FAIL' }) ''
    Add-Entry $rows 'passed' $(if ((Get-Prop $peer 'passed') -eq $true) { 'PASS' } else { 'FAIL' }) ''
    $checks = @(Get-Prop $peer 'checks')
    $checksAllPassed = ($checks.Count -gt 0) -and (@($checks | Where-Object { $null -ne $_ -and $_.passed -ne $true }).Count -eq 0)
    Add-Entry $rows 'checks-nonempty-all-passed' $(if ($checksAllPassed) { 'PASS' } else { 'FAIL' }) ('checks=' + $checks.Count + ' failed=' + @($checks | Where-Object { $null -ne $_ -and $_.passed -ne $true }).Count)
    Add-Entry $rows 'arena-established' $(if (((Get-Prop $peer 'arenaRequested') -eq $true) -and ((Get-Prop $peer 'arenaIdentityOk') -eq $true) -and ((Get-Prop $peer 'arenaEntrance') -eq $true)) { 'PASS' } else { 'FAIL' }) ''
    $zoneColliders = Get-Prop (Get-Prop $peer 'config') 'zoneColliderCount'
    Add-Entry $rows 'zone-collider>=1' $(if ($null -ne $zoneColliders -and [int]$zoneColliders -ge 1) { 'PASS' } else { 'FAIL' }) ('config.zoneColliderCount=' + [string]$zoneColliders)
    $zonesSpawned = [int](Get-Prop $peer 'zonesSpawned')
    Add-Entry $rows 'zones-spawned>=1' $(if ($zonesSpawned -ge 1) { 'PASS' } else { 'FAIL' }) ('zonesSpawned=' + $zonesSpawned)
    Add-Entry $rows 'query-observed-eq-spawned' $(if ([int](Get-Prop $peer 'queryObserved') -eq $zonesSpawned) { 'PASS' } else { 'FAIL' }) ('queryObserved=' + [string](Get-Prop $peer 'queryObserved'))
    Add-Entry $rows 'collision-damage-unmodified' $(if ((Get-Prop $peer 'collisionAndDamageUnmodified') -eq $true) { 'PASS' } else { 'FAIL' }) ''
    Add-Entry $rows 'native-effects-unmodified' $(if ((Get-Prop $peer 'nativeEffectsUnmodified') -eq $true) { 'PASS' } else { 'FAIL' }) ''
    Add-Entry $rows 'targets-moved-zero' $(if ([int](Get-Prop $peer 'targetsMoved') -eq 0) { 'PASS' } else { 'FAIL' }) ('targetsMoved=' + [string](Get-Prop $peer 'targetsMoved'))
    Add-Entry $rows 'performance-rows-zero' $(if ([int](Get-Prop $peer 'rows') -eq 0) { 'PASS' } else { 'FAIL' }) ('rows=' + [string](Get-Prop $peer 'rows'))
    Add-Entry $rows 'peer:row-drops-zero' $(if ([int](Get-Prop $peer 'rowDrops') -eq 0) { 'PASS' } else { 'FAIL' }) ('rowDrops=' + [string](Get-Prop $peer 'rowDrops'))
    Add-Entry $rows 'peer:frame-drops-zero' $(if ([int](Get-Prop $peer 'frameDrops') -eq 0) { 'PASS' } else { 'FAIL' }) ('frameDrops=' + [string](Get-Prop $peer 'frameDrops'))
    $capture = $captures[$roleName]
    if ($null -eq $capture) {
        Add-Entry $rows 'capture-profile-present' 'UNCOVERED' ('capture-profile.json missing for ' + $roleName)
    } else {
        Add-Entry $rows 'capture-profile-performance' $(if ([string](Get-Prop $capture 'profile') -ceq 'Performance') { 'PASS' } else { 'FAIL' }) ('profile=' + [string](Get-Prop $capture 'profile'))
        $violations = @(Get-Prop $capture 'violations')
        Add-Entry $rows 'capture-violations-empty' $(if ($violations.Count -eq 0) { 'PASS' } else { 'FAIL' }) ('violations=' + $violations.Count)
        # P1 (momus code review): real capture-profile.json publishes collectors[] with kind=heavy
        # (tests/RealPlayProbe.cs:3255/3386); synthetic fixtures use heavyCollectors[]. Both shapes are
        # recognised, either one is INVALID, and heavyCollectors>0 stays for the synthetic negative.
        $heavy = @(Get-Prop $capture 'heavyCollectors')
        $collectors = @(Get-Prop $capture 'collectors')
        $heavyCollectors = @($collectors | Where-Object { $null -ne $_ -and ([string](Get-Prop $_ 'kind')).ToLowerInvariant() -eq 'heavy' })
        Add-Entry $rows 'capture-no-heavy-collector' $(if (($heavy.Count -eq 0) -and ($heavyCollectors.Count -eq 0)) { 'PASS' } else { 'FAIL' }) ('heavyCollectors=' + $heavy.Count + ' collectorsKindHeavy=' + $heavyCollectors.Count)
    }
    $worldIds = @(Get-Prop $peer 'worldIds' | Where-Object { $null -ne $_ } | ForEach-Object { [uint32]$_ } | Where-Object { $_ -ne 0 })
    Add-Entry $rows 'world-ids-nonempty' $(if ($worldIds.Count -gt 0) { 'PASS' } else { 'FAIL' }) ('worldIds=' + $worldIds.Count)
    if ($roleName -eq 'A') {
        Add-Entry $rows 'a-created>=1' $(if ([int](Get-Prop $peer 'created') -ge 1) { 'PASS' } else { 'FAIL' }) ('created=' + [string](Get-Prop $peer 'created'))
        Add-Entry $rows 'a-created-discovered-prefab>=1' $(if ([int](Get-Prop $peer 'createdDiscoveredPrefab') -ge 1) { 'PASS' } else { 'FAIL' }) ''
        Add-Entry $rows 'a-load-complete' $(if ((Get-Prop $peer 'loadCompleteObserved') -eq $true) { 'PASS' } else { 'FAIL' }) ''
        Add-Entry $rows 'a-despawn-eq-spawn' $(if ([int](Get-Prop $peer 'zonesDespawned') -eq $zonesSpawned) { 'PASS' } else { 'FAIL' }) ('despawned=' + [string](Get-Prop $peer 'zonesDespawned'))
        $frames = Get-Prop $peer 'frames'
        $sampleSeconds = Get-Prop $peer 'sampleSeconds'
        if ($null -eq $frames -or $null -eq $sampleSeconds) {
            Add-Entry $rows 'a-window-proxy' 'UNCOVERED' 'frames/sampleSeconds missing; windowBulletFrames has no source'
        } else {
            Add-Entry $rows 'a-window-proxy' $(if ([double]$frames -gt 0 -and [double]$sampleSeconds -gt 0) { 'PASS' } else { 'FAIL' }) ('frames=' + $frames + ' sampleSeconds=' + $sampleSeconds)
        }
    }
}
foreach ($roleName in $Role) { foreach ($entry in @($peerRows[$roleName])) { $c0.Add($entry) } }
# Cross-peer identity/world-id/wrapper parity (:81-99)
if ($null -ne $peers['A'] -and $null -ne $peers['B']) {
    $a = $peers['A']; $b = $peers['B']
    Add-Entry $c0 'peers:roles' $(if (([string](Get-Prop $a 'role') -ceq 'A') -and ([string](Get-Prop $b 'role') -ceq 'B')) { 'PASS' } else { 'FAIL' }) ''
    Add-Entry $c0 'peers:arena-layout-hash' $(if ([string](Get-Prop $a 'arenaLayoutHash') -ceq [string](Get-Prop $b 'arenaLayoutHash')) { 'PASS' } else { 'FAIL' }) ''
    Add-Entry $c0 'peers:arena-identity' $(if ([string](Get-Prop $a 'arenaIdentity') -ceq [string](Get-Prop $b 'arenaIdentity')) { 'PASS' } else { 'FAIL' }) ''
    Add-Entry $c0 'peers:arena-room-index' $(if ([int](Get-Prop $a 'arenaRoomIndex') -eq [int](Get-Prop $b 'arenaRoomIndex')) { 'PASS' } else { 'FAIL' }) ''
    $hostIds = @(Get-Prop $a 'worldIds' | Where-Object { $null -ne $_ } | ForEach-Object { [uint32]$_ } | Where-Object { $_ -ne 0 } | Sort-Object -Unique)
    $clientIds = @(Get-Prop $b 'worldIds' | Where-Object { $null -ne $_ } | ForEach-Object { [uint32]$_ } | Where-Object { $_ -ne 0 } | Sort-Object -Unique)
    $matched = @($hostIds | Where-Object { $_ -in $clientIds })
    Add-Entry $c0 'worldids:shared-set-agrees' $(if ($hostIds.Count -gt 0 -and $clientIds.Count -gt 0 -and $matched.Count -ge [Math]::Min($hostIds.Count, $clientIds.Count)) { 'PASS' } else { 'FAIL' }) ('host=' + $hostIds.Count + ' client=' + $clientIds.Count + ' matched=' + $matched.Count)
    $sightings = @(Get-Prop $b 'sightings')
    if ($sightings.Count -eq 0) {
        Add-Entry $c0 'worldids:visible-resource' 'UNCOVERED' 'B sightings[] missing; no id-observation evidence'
    } else {
        $visible = $true
        $unbound = 0
        foreach ($id in $hostIds) {
            $sighting = @($sightings | Where-Object { [uint32](Get-Prop $_ 'worldId') -eq $id })
            if ($sighting.Count -eq 0) { $unbound++; continue }
            if ((Get-Prop $sighting[0] 'visible') -ne $true) { $visible = $false }
        }
        if (-not $visible) {
            Add-Entry $c0 'worldids:visible-resource' 'FAIL' ('a replicated source id was observed without a visible resource; unbound=' + $unbound)
        } elseif ($unbound -gt 0) {
            Add-Entry $c0 'worldids:visible-resource' 'UNCOVERED' ('source ids without a B sighting (zone identity not bound): unbound=' + $unbound)
        } else {
            Add-Entry $c0 'worldids:visible-resource' 'PASS' 'every A source id has a visible B sighting'
        }
    }
}
$c0Status = Get-Status $c0
Add-Entry $c0 'checks-count-evidence' $(if (@($c0 | Where-Object { $_.status -eq 'FAIL' }).Count -eq 0) { 'PASS' } else { 'FAIL' }) 'checks=not-asserted-by-count (issue=48 is the fixture id)'

# ---------------- D6-C1 / C2: delegated analyzer output ----------------
$c1 = [System.Collections.Generic.List[object]]::new()
$c2 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $analysis) {
    Add-Entry $c1 'delegated:analyzer-json' 'UNCOVERED' 'no -AnalysisJson; D6-C1 is evaluated only from the D3 analyzer output'
    Add-Entry $c2 'delegated:analyzer-json' 'UNCOVERED' 'no -AnalysisJson; D6-C2 readings are read from the D3 analyzer output'
} else {
    Add-Entry $c1 'analysis:verdict-valid' $(if ([string](Get-Prop $analysis 'verdict') -ceq 'VALID') { 'PASS' } else { 'FAIL' }) ('verdict=' + [string](Get-Prop $analysis 'verdict'))
    Add-Entry $c1 'analysis:report-only' $(if ((Get-Prop $analysis 'reportOnly') -eq $true) { 'PASS' } else { 'FAIL' }) ''
    $reasons = @(Get-Prop $analysis 'reasons')
    Add-Entry $c1 'analysis:no-invalid-reasons' $(if ($reasons.Count -eq 0) { 'PASS' } else { 'FAIL' }) ('reasons=' + $reasons.Count)
    $identity = Get-Prop $analysis 'identity'
    $aInstalled = [string](Get-Prop $identity 'installedHash')
    $aProduct = [string](Get-Prop $identity 'productHash')
    $identityOk = (Is-Hex64 $aInstalled) -and (Is-Hex64 $aProduct)
    if (-not [string]::IsNullOrWhiteSpace($ExpectedInstalledHash)) { $identityOk = $identityOk -and ($aInstalled -ieq $ExpectedInstalledHash) }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedProductSha256)) { $identityOk = $identityOk -and ($aProduct -ieq $ExpectedProductSha256) }
    Add-Entry $c1 'analysis:identity-64hex-expected' $(if ($identityOk) { 'PASS' } else { 'FAIL' }) ('installed=' + $aInstalled + ' product=' + $aProduct)
    foreach ($roleName in $Role) {
        $roleMetrics = Get-Prop (Get-Prop $analysis 'rolesMetrics') $roleName
        if ($null -eq $roleMetrics) {
            Add-Entry $c1 ('analysis:' + $roleName + ':role-metrics') 'UNCOVERED' 'role missing from analyzer output'
            Add-Entry $c2 ('analysis:' + $roleName + ':windows') 'UNCOVERED' 'role missing from analyzer output'
            continue
        }
        $frameRows = [int](Get-Prop $roleMetrics 'frameRows')
        $crossRows = [int](Get-Prop $roleMetrics 'crossRows')
        Add-Entry $c1 ('analysis:' + $roleName + ':rows>=' + $MinRoleRows) $(if ($frameRows -ge $MinRoleRows -and $crossRows -ge $MinRoleRows) { 'PASS' } else { 'FAIL' }) ('frameRows=' + $frameRows + ' crossRows=' + $crossRows)
        Add-Entry $c1 ('analysis:' + $roleName + ':profile-performance') $(if ([string](Get-Prop $roleMetrics 'captureProfile') -ceq 'Performance') { 'PASS' } else { 'FAIL' }) ('profile=' + [string](Get-Prop $roleMetrics 'captureProfile'))
        $load = Get-Prop (Get-Prop $roleMetrics 'windows') 'load'
        $positive = Get-Prop $load 'positiveControl'
        $positiveOk = ($null -ne $positive) -and (@($positive.PSObject.Properties | Where-Object { $_.Value.ok -ne $true }).Count -eq 0)
        Add-Entry $c1 ('analysis:' + $roleName + ':positive-control') $(if ($positiveOk) { 'PASS' } else { 'FAIL' }) ''
        if ($null -eq $load) {
            Add-Entry $c2 ('analysis:' + $roleName + ':load-window') 'UNCOVERED' 'load window missing (Motion or empty run)'
            continue
        }
        $all = Get-Prop $load 'all'
        $nonGc = Get-Prop $load 'nonGc'
        $requiredAll = @('p50','p95','p99','max','over50','over100','over150')
        $missingAll = @($requiredAll | Where-Object { $null -eq (Get-Prop $all $_) })
        $missingNonGc = @(@('p50','p95','p99','max','over50','over100','over150') | Where-Object { $null -eq (Get-Prop $nonGc $_) })
        $gcFrames = Get-Prop $load 'gcFrames'
        $heap = Get-Prop $load 'heapMBps'
        $missing = ($missingAll.Count + $missingNonGc.Count)
        Add-Entry $c2 ('analysis:' + $roleName + ':percentile-and-split') $(if ($missing -eq 0) { 'PASS' } else { 'FAIL' }) ('missingAll=' + ($missingAll -join ',') + ' missingNonGc=' + ($missingNonGc -join ','))
        Add-Entry $c2 ('analysis:' + $roleName + ':gc-heap') $(if ($null -ne $gcFrames -and $null -ne $heap) { 'PASS' } else { 'FAIL' }) ('gcFrames=' + [string]$gcFrames + ' heapMBps=' + [string]$heap)
    }
    $bPeer = $peers['B']
    $bZones = if ($null -ne $bPeer) { [int](Get-Prop $bPeer 'zonesSpawned') } else { -1 }
    Add-Entry $c2 'B-zones>0' $(if ($bZones -gt 0) { 'PASS' } else { 'FAIL' }) ('B.zonesSpawned=' + $bZones)
}
$c1Status = Get-Status $c1
$c2Status = Get-Status $c2

# ---------------- D6-C3: fixed structural UNCOVERED ----------------
$structuralUncovered = @(
    'activeLoad:trail has no authored activity source',
    'clientOnly:no slow/fast conclusion (A creates / B receives replicas is unequal load)',
    'damage:not measured in D6',
    'appearance:not measured in D6',
    'audio:not measured in D6',
    'A/B-equal-load:not measured in D6',
    'repeatability:single run only',
    'windowBulletFrames:no source in RealPlayTrailZoneInstance.cs; A empty-window proxy is frames>0 and sampleSeconds>0'
)
$c3 = [System.Collections.Generic.List[object]]::new()
foreach ($item in $structuralUncovered) { Add-Entry $c3 $item 'UNCOVERED' 'structural (does not flip the verdict)' }

$criteria = @(
    [ordered]@{ id='D6-C0'; name='wrapper-equivalent assertions'; status=$c0Status; structural=$false; entries=@($c0) },
    [ordered]@{ id='D6-C1'; name='analyzer VALID (delegated)'; status=$c1Status; structural=$false; entries=@($c1) },
    [ordered]@{ id='D6-C2'; name='readings published (delegated)'; status=$c2Status; structural=$false; entries=@($c2) },
    [ordered]@{ id='D6-C3'; name='structural UNCOVERED list'; status='UNCOVERED'; structural=$true; entries=@($c3) }
)
$failCount = @($criteria | Where-Object { $_.status -eq 'FAIL' }).Count
$uncoveredCount = @($criteria | Where-Object { $_.status -eq 'UNCOVERED' -and $_.structural -ne $true }).Count
if ($failCount -gt 0) { $verdict = 'INVALID'; $exitCode = 2 }
elseif ($uncoveredCount -gt 0) { $verdict = 'UNCOVERED'; $exitCode = 3 }
else { $verdict = 'VALID'; $exitCode = 0 }

$output = [ordered]@{
    schema = 1
    reportOnly = $true
    tool = 'analyze_fx_wrapper_equivalence.ps1'
    case = $Case
    run = $Run
    generatedUtc = (Get-Date).ToUniversalTime().ToString('o')
    expected = [ordered]@{ installedHash=$ExpectedInstalledHash; productSha256=$ExpectedProductSha256; minRoleRows=$MinRoleRows }
    inputs = [ordered]@{
        resultJson = (Get-Sha (Join-Path $Run 'result.json'))
        analysisJson = $(if (-not [string]::IsNullOrWhiteSpace($AnalysisJson)) { Get-Sha $AnalysisJson } else { $null })
        peers = @($Role | ForEach-Object { [ordered]@{ role=$_; sha256=(Get-Sha (Join-Path (Join-Path $Run $_) 'projectile-instance.json')) } })
        captureProfiles = @($Role | ForEach-Object { [ordered]@{ role=$_; sha256=(Get-Sha (Join-Path (Join-Path $Run $_) 'capture-profile.json')) } })
    }
    readings = @(
        [ordered]@{ name='capture-camera-view'; value=$cameraView; status=$cameraViewStatus; note=$cameraViewNote; verdictAffecting=$false }
    )
    criteria = @($criteria)
    structuralUncovered = @($structuralUncovered)
    verdict = $verdict
    exitCode = $exitCode
    boundary = @(
        'Report-only: this tool never emits a product PASS/FAIL field; VALID/INVALID/UNCOVERED only describe the analysis inputs.',
        'D6-C0 replays the wrapper assertions (tests/test_trail_zone_delayed_hit_native.ps1:69-99) and TESTS-DESIGN-23x.md 7.3 items 1-4 over a runner-direct Performance run.',
        'issue=48 is the fixture identifier (RealPlayTrailZoneInstance.cs:1678); the peer checks array is asserted non-empty and all-passed (:1697), never a fixed 48-count.',
        'windowBulletFrames has no source in RealPlayTrailZoneInstance.cs; the A empty-window proxy is frames>0 (:1708) and sampleSeconds>0 (:1707). The missing field is listed as structural UNCOVERED.',
        'D6-C1/D6-C2 are delegated: supply -AnalysisJson from tests/analyze_fx_instance_performance.ps1; without it both are UNCOVERED, never silently valid.',
        'D6-C3 is a fixed structural UNCOVERED list and never flips the verdict; claiming any of those axes as passed would be a scope violation.',
        'capture-camera-view is a record-only reading from result.json (tests/run_real_play_probe.ps1:1257): room is recorded, native is a RECORDED_WARNING (different camera view: not directly comparable), and a missing field is UNCOVERED; it never flips the verdict.'
    )
}
$output | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $Out ('wrapper-equivalence-' + $Case + '.json')) -Encoding utf8NoBOM
Write-Output ('FX-WRAPPER-EQ ' + $verdict + ' case=' + $Case + ' criteria=' + $criteria.Count + ' fail=' + $failCount + ' uncovered=' + $uncoveredCount + ' exit=' + $exitCode)
exit $exitCode
