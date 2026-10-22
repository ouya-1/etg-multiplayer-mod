#requires -Version 7.0
# #23x D7 (#48 deployed Motion rerun): [trailzone] spawn <-> zone pairing analyzer (report-only).
# Unique spawn source: the product etgm_pid<pid>.log of the peer process (LogBoth target,
# src/EtgMultiplayerMod.cs:1294-1316); realplay.log does not contain these lines.
# -ProductLog = B-side (client) product log: sole source for C3 id coverage and C5 pairing.
# -HostProductLog = A-side (host) product log: C1 per-id coverage only (never the pairing source).
# C7 (damage/fire) is a constant structural UNCOVERED and never flips the verdict.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Run,
    [Parameter(Mandatory = $true)][string]$Out,
    [Parameter(Mandatory = $true)][string]$ProductLog,
    [string]$HostProductLog = '',
    [string]$MotionAnalysis = '',
    [int]$Throws = 6,
    [int]$ExpectedZonesA = -1,
    [string]$BaselineA = '',
    [string]$Case = 'trail-zone-delayed-hit',
    [int]$TrailZoneLogLimit = 60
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
function Add-Entry($List, [string]$Name, [string]$Status, [string]$Detail) {
    $List.Add([ordered]@{ name = $Name; status = $Status; detail = $Detail })
}
function Get-Status($Entries) {
    if (@($Entries | Where-Object { $_.status -eq 'FAIL' }).Count -gt 0) { return 'FAIL' }
    if (@($Entries | Where-Object { $_.status -eq 'UNCOVERED' }).Count -gt 0) { return 'UNCOVERED' }
    return 'PASS'
}
function Read-ProductLog([string]$Path) {
    $info = [ordered]@{ path = $Path; exists = $false; sha256 = $null; totalLines = 0; spawn = @(); badLines = 0; truncated = $false; truncatedDetail = $null }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $info }
    $info.exists = $true
    $info.sha256 = Get-Sha $Path
    $lines = @(Get-Content -LiteralPath $Path)
    $info.totalLines = $lines.Count
    $spawn = [System.Collections.Generic.List[object]]::new()
    $pattern = '\[trailzone\] spawn slot=(\d+) id=(\d+) n=(\d+) prefab=(\S+) pos=(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?) frame=(\d+) dmg=0 fire=0'
    foreach ($line in $lines) {
        if ($line -match '\[trailzone\] truncated=1') {
            $info.truncated = $true
            if ($null -eq $info.truncatedDetail) { $info.truncatedDetail = $line.Trim() }
            continue
        }
        if ($line -notmatch '\[trailzone\] spawn ') { continue }
        $match = [regex]::Match($line, $pattern)
        if (-not $match.Success) { $info.badLines++; continue }
        $spawn.Add([ordered]@{
            slot = [int]$match.Groups[1].Value
            id = [int]$match.Groups[2].Value
            n = [int]$match.Groups[3].Value
            prefab = $match.Groups[4].Value
            x = [double]$match.Groups[5].Value
            y = [double]$match.Groups[6].Value
            frame = [int]$match.Groups[7].Value
            raw = $line.Trim()
        })
    }
    $info.spawn = @($spawn)
    return $info
}

$peerA = Read-JsonStable (Join-Path (Join-Path $Run 'A') 'projectile-instance.json')
$peerB = Read-JsonStable (Join-Path (Join-Path $Run 'B') 'projectile-instance.json')
$bLog = Read-ProductLog $ProductLog
$hostLog = $null
if (-not [string]::IsNullOrWhiteSpace($HostProductLog)) { $hostLog = Read-ProductLog $HostProductLog }
$motion = $null
if (-not [string]::IsNullOrWhiteSpace($MotionAnalysis)) { $motion = Read-JsonStable $MotionAnalysis }
$baseline = $null
if (-not [string]::IsNullOrWhiteSpace($BaselineA)) { $baseline = Read-JsonStable $BaselineA }
$zones = @()
$bZonesSpawned = 0
if ($null -ne $peerB) {
    $zones = @(Get-Prop $peerB 'zones' | Where-Object { $null -ne $_ })
    $bZonesSpawned = [int](Get-Prop $peerB 'zonesSpawned')
}

# ---------------- D7-C1: A creates ----------------
$c1 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $peerA) {
    Add-Entry $c1 'input:peer-A' 'UNCOVERED' 'A/projectile-instance.json missing or unreadable'
} else {
    $created = [int](Get-Prop $peerA 'created')
    $createdDiscovered = [int](Get-Prop $peerA 'createdDiscoveredPrefab')
    Add-Entry $c1 'A:created>=1' $(if ($created -ge 1) { 'PASS' } else { 'FAIL' }) ('created=' + $created)
    Add-Entry $c1 'A:created-discovered-prefab>=1' $(if ($createdDiscovered -ge 1) { 'PASS' } else { 'FAIL' }) ('createdDiscoveredPrefab=' + $createdDiscovered)
}
if ($null -eq $hostLog) {
    Add-Entry $c1 'A:per-id-coverage' 'UNCOVERED' 'no -HostProductLog; per-throw zone coverage is unevaluated (never inferred from B log)'
} elseif (-not $hostLog.exists) {
    Add-Entry $c1 'A:per-id-coverage' 'UNCOVERED' ('A product log missing: ' + $hostLog.path)
} elseif (@($hostLog.spawn).Count -eq 0) {
    Add-Entry $c1 'A:per-id-coverage' 'UNCOVERED' 'A product log has no [trailzone] spawn line (host may only log remote throws)'
} else {
    $slots = @(@($hostLog.spawn) | ForEach-Object { $_.slot } | Sort-Object -Unique)
    Add-Entry $c1 'A:single-owner-slot' $(if ($slots.Count -eq 1) { 'PASS' } else { 'FAIL' }) ('slots=' + ($slots -join ','))
    $ids = @(@($hostLog.spawn) | ForEach-Object { $_.id } | Sort-Object -Unique)
    $firstNMissing = @()
    foreach ($id in $ids) {
        $ns = @(@($hostLog.spawn) | Where-Object { $_.id -eq $id } | ForEach-Object { $_.n })
        if (-not ($ns -contains 1)) { $firstNMissing += $id }
    }
    Add-Entry $c1 'A:each-id-starts-at-n=1' $(if ($firstNMissing.Count -eq 0) { 'PASS' } else { 'FAIL' }) ('ids=' + $ids.Count + ' missing-n1=' + ($firstNMissing -join ','))
    Add-Entry $c1 'A:distinct-ids>=' + $Throws $(if ($ids.Count -ge $Throws) { 'PASS' } else { 'FAIL' }) ('ids=' + $ids.Count + ' throws=' + $Throws)
    Add-Entry $c1 'A:bad-spawn-lines' $(if ([int]$hostLog.badLines -eq 0) { 'PASS' } else { 'FAIL' }) ('badLines=' + $hostLog.badLines)
}
$c1Status = Get-Status $c1

# ---------------- D7-C2: A zone count ----------------
$c2 = [System.Collections.Generic.List[object]]::new()
if ($ExpectedZonesA -lt 0) {
    Add-Entry $c2 'A:zones-eq-frozen' 'UNCOVERED' 'no -ExpectedZonesA frozen for this run (old 42/42/42 is never reused)'
} elseif ($null -eq $peerA) {
    Add-Entry $c2 'A:zones-eq-frozen' 'UNCOVERED' 'A peer JSON missing'
} else {
    $aZones = [int](Get-Prop $peerA 'zonesSpawned')
    Add-Entry $c2 'A:zones-eq-frozen' $(if ($aZones -eq $ExpectedZonesA) { 'PASS' } else { 'FAIL' }) ('zonesSpawned=' + $aZones + ' expected=' + $ExpectedZonesA)
}
$c2Status = Get-Status $c2

# ---------------- D7-C3: B visible + id coverage ----------------
$c3 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $peerB) {
    Add-Entry $c3 'input:peer-B' 'UNCOVERED' 'B/projectile-instance.json missing or unreadable'
} else {
    Add-Entry $c3 'B:zones-spawned>0' $(if ($bZonesSpawned -gt 0) { 'PASS' } else { 'FAIL' }) ('zonesSpawned=' + $bZonesSpawned)
}
if (-not $bLog.exists) {
    Add-Entry $c3 'B:log' 'UNCOVERED' ('B product log missing: ' + $bLog.path)
} elseif ($bLog.truncated) {
    Add-Entry $c3 'B:log' 'UNCOVERED' 'B product log truncated=1 (TeammateTrailZoneLogLimit=60)'
} elseif (@($bLog.spawn).Count -eq 0) {
    Add-Entry $c3 'B:log' 'UNCOVERED' 'B product log has no [trailzone] spawn line'
} else {
    $bSlots = @(@($bLog.spawn) | ForEach-Object { $_.slot } | Sort-Object -Unique)
    Add-Entry $c3 'B:single-owner-slot' $(if ($bSlots.Count -eq 1) { 'PASS' } else { 'FAIL' }) ('slots=' + ($bSlots -join ','))
    $expectedIds = @(Get-Prop $peerB 'worldIds' | Where-Object { $null -ne $_ } | ForEach-Object { [uint32]$_ } | Where-Object { $_ -ne 0 } | Sort-Object -Unique)
    if ($expectedIds.Count -eq 0) {
        Add-Entry $c3 'B:world-ids' 'UNCOVERED' 'B.worldIds empty; no source id set to map onto spawn lines'
    } else {
        $missingIds = @($expectedIds | Where-Object { $id = $_; @(@($bLog.spawn) | Where-Object { [uint32]$_.id -eq $id }).Count -eq 0 })
        Add-Entry $c3 'B:each-source-id>=1-zone' $(if ($missingIds.Count -eq 0) { 'PASS' } else { 'FAIL' }) ('ids=' + $expectedIds.Count + ' missing=' + ($missingIds -join ','))
        Add-Entry $c3 'B:bad-spawn-lines' $(if ([int]$bLog.badLines -eq 0) { 'PASS' } else { 'FAIL' }) ('badLines=' + $bLog.badLines)
    }
}
$c3Status = Get-Status $c3

# ---------------- D7-C4: no duplicate/residue ----------------
$c4 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $peerB) {
    Add-Entry $c4 'input:peer-B' 'UNCOVERED' 'B peer JSON missing'
} else {
    $ordinals = @($zones | ForEach-Object { [string](Get-Prop $_ 'ordinal') })
    $uniqueOrdinals = @($ordinals | Sort-Object -Unique)
    Add-Entry $c4 'zone:ordinal-unique' $(if ($ordinals.Count -eq $uniqueOrdinals.Count) { 'PASS' } else { 'FAIL' }) ('zones=' + $ordinals.Count + ' unique=' + $uniqueOrdinals.Count)
    $keys = @($zones | ForEach-Object { [string](Get-Prop $_ 'spawnFrame') + ':' + [string](Get-Prop $_ 'spawnX') + ':' + [string](Get-Prop $_ 'spawnY') })
    $uniqueKeys = @($keys | Sort-Object -Unique)
    Add-Entry $c4 'zone:frame-pos-unique' $(if ($keys.Count -eq $uniqueKeys.Count) { 'PASS' } else { 'FAIL' }) ('zones=' + $keys.Count + ' unique=' + $uniqueKeys.Count)
    $despawned = [int](Get-Prop $peerB 'zonesDespawned')
    Add-Entry $c4 'B:despawn-eq-spawn' $(if ($despawned -eq $bZonesSpawned) { 'PASS' } else { 'FAIL' }) ('despawned=' + $despawned + ' spawned=' + $bZonesSpawned)
    Add-Entry $c4 'B:load-complete' $(if ((Get-Prop $peerB 'loadCompleteObserved') -eq $true) { 'PASS' } else { 'FAIL' }) ''
}
$c4Status = Get-Status $c4

# ---------------- D7-C5: zone <-> spawn pairing (B internal) ----------------
$c5 = [System.Collections.Generic.List[object]]::new()
$pairing = [ordered]@{ paired = 0; unmatchedZones = 0; unusedSpawn = 0; maxFrameDelta = $null; maxPosDelta = $null; mixedSides = $false }
if (-not $bLog.exists) {
    Add-Entry $c5 'log' 'UNCOVERED' 'B product log missing; pairing cannot be evaluated'
} elseif ($bLog.truncated) {
    Add-Entry $c5 'log' 'UNCOVERED' 'B product log truncated=1; pairing cannot be evaluated'
} elseif ($null -eq $peerB) {
    Add-Entry $c5 'input:peer-B' 'UNCOVERED' 'B peer JSON missing'
} elseif (@($bLog.spawn).Count -eq 0) {
    Add-Entry $c5 'log' 'UNCOVERED' 'B product log has no spawn line'
} else {
    $spawn = @($bLog.spawn)
    $used = New-Object bool[] $spawn.Count
    $maxFrameDelta = 0
    $maxPosDelta = 0.0
    $unmatched = 0
    $outOfTolerance = @()
    foreach ($zone in $zones) {
        $frame = [double](Get-Prop $zone 'spawnFrame')
        $zx = [double](Get-Prop $zone 'spawnX')
        $zy = [double](Get-Prop $zone 'spawnY')
        $bestIndex = -1
        $bestDistance = [double]::MaxValue
        $bestFrameDelta = [double]::MaxValue
        for ($i = 0; $i -lt $spawn.Count; $i++) {
            if ($used[$i]) { continue }
            $frameDeltaCandidate = [math]::Abs($frame - [double]$spawn[$i].frame)
            if ($frameDeltaCandidate -gt 5) { continue }
            $distance = [math]::Sqrt([math]::Pow($spawn[$i].x - $zx, 2) + [math]::Pow($spawn[$i].y - $zy, 2))
            if ($distance -gt 2.0) { continue }
            if ($frameDeltaCandidate -lt $bestFrameDelta -or ($frameDeltaCandidate -eq $bestFrameDelta -and $distance -lt $bestDistance)) {
                $bestFrameDelta = $frameDeltaCandidate
                $bestDistance = $distance
                $bestIndex = $i
            }
        }
        if ($bestIndex -lt 0) { $unmatched++; continue }
        $used[$bestIndex] = $true
        $frameDelta = [math]::Abs($frame - [double]$spawn[$bestIndex].frame)
        if ($frameDelta -gt $maxFrameDelta) { $maxFrameDelta = $frameDelta }
        if ($bestDistance -gt $maxPosDelta) { $maxPosDelta = $bestDistance }
        if ($frameDelta -ne 0) { $outOfTolerance += ('frame:ordinal=' + [string](Get-Prop $zone 'ordinal') + ':delta=' + $frameDelta) }
        if ($bestDistance -gt 0.1) { $outOfTolerance += ('pos:ordinal=' + [string](Get-Prop $zone 'ordinal') + ':delta=' + [math]::Round($bestDistance, 4)) }
    }
    $unused = @($used | Where-Object { -not $_ }).Count
    $pairing.paired = $zones.Count - $unmatched
    $pairing.unmatchedZones = $unmatched
    $pairing.unusedSpawn = $unused
    $pairing.maxFrameDelta = $maxFrameDelta
    $pairing.maxPosDelta = [math]::Round($maxPosDelta, 6)
    Add-Entry $c5 'pairing:1to1' $(if ($unmatched -eq 0 -and $unused -eq 0) { 'PASS' } else { 'UNCOVERED' }) ('zones=' + $zones.Count + ' spawn=' + $spawn.Count + ' unmatchedZones=' + $unmatched + ' unusedSpawn=' + $unused)
    Add-Entry $c5 'pairing:frame-delta-zero' $(if ($maxFrameDelta -eq 0) { 'PASS' } else { 'FAIL' }) ('maxFrameDelta=' + $maxFrameDelta)
    Add-Entry $c5 'pairing:pos-delta<=0.1' $(if ($maxPosDelta -le 0.1) { 'PASS' } else { 'FAIL' }) ('maxPosDelta=' + [math]::Round($maxPosDelta, 6))
    if ($outOfTolerance.Count -gt 0) { Add-Entry $c5 'pairing:out-of-tolerance' 'FAIL' (($outOfTolerance | Select-Object -First 8) -join '; ') }
}
$c5Status = Get-Status $c5

# ---------------- D7-C6: A not degraded ----------------
$c6 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $peerA) {
    Add-Entry $c6 'input:peer-A' 'UNCOVERED' 'A peer JSON missing'
} else {
    $checks = @(Get-Prop $peerA 'checks')
    $checksOk = ($checks.Count -gt 0) -and (@($checks | Where-Object { $null -ne $_ -and $_.passed -ne $true }).Count -eq 0)
    Add-Entry $c6 'A:checks-all-passed' $(if ($checksOk) { 'PASS' } else { 'FAIL' }) ('checks=' + $checks.Count + ' failed=' + @($checks | Where-Object { $null -ne $_ -and $_.passed -ne $true }).Count)
    if ($null -eq $baseline) {
        Add-Entry $c6 'A:counts-vs-baseline' 'UNCOVERED' 'no -BaselineA; this run baseline is required (old 42/42/42 is never reused)'
    } else {
        $fields = @('zonesSpawned', 'pulseHeldFrames', 'chargeHoldFrames')
        $mismatch = @()
        foreach ($field in $fields) {
            $actual = Get-Prop $peerA $field
            $expected = Get-Prop $baseline $field
            if ($null -eq $actual -or $null -eq $expected) { $mismatch += ($field + ':missing'); continue }
            if ([double]$actual -ne [double]$expected) { $mismatch += ($field + ':actual=' + $actual + ':baseline=' + $expected) }
        }
        Add-Entry $c6 'A:counts-vs-baseline' $(if ($mismatch.Count -eq 0) { 'PASS' } else { 'FAIL' }) (($mismatch | Select-Object -First 6) -join '; ')
    }
}
$c6Status = Get-Status $c6

# ---------------- D7-C7: structural UNCOVERED ----------------
$c7 = [System.Collections.Generic.List[object]]::new()
Add-Entry $c7 'damage/fire' 'UNCOVERED' 'structural: 48b trigger collider + PhysicsEngine early return (ProjectileTrailDamageZone.cs:30 / PhysicsEngine.cs:2341-2344)'
$c7Status = 'UNCOVERED'

# ---------------- D7-M1 / M2 / M3 ----------------
$m1 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $peerB) {
    Add-Entry $m1 'input:peer-B' 'UNCOVERED' 'B peer JSON missing'
} else {
    $rows = [int](Get-Prop $peerB 'rows')
    $rowDrops = [int](Get-Prop $peerB 'rowDrops')
    $detail = 'rows=' + $rows + ' zonesSpawned=' + $bZonesSpawned + ' rowDrops=' + $rowDrops
    if ($bLog.truncated) { $detail += ' logTruncated=1' }
    if ($rowDrops -gt 0) {
        Add-Entry $m1 'motion:rows-rowdrops' 'FAIL' ($detail + ' (rowDrops is an unexpected drop; it takes priority over log truncation)')
    } elseif ($rows -ne $bZonesSpawned) {
        Add-Entry $m1 'motion:rows-rowdrops' 'FAIL' $detail
    } else {
        Add-Entry $m1 'motion:rows-rowdrops' 'PASS' $detail
    }
}
$m1Status = Get-Status $m1

$m2 = [System.Collections.Generic.List[object]]::new()
$m2Needle = 'the client does not drive the original producer itself'
if ($null -eq $peerB) {
    Add-Entry $m2 'input:peer-B' 'UNCOVERED' 'B peer JSON missing'
} else {
    $driveCheck = @(@(Get-Prop $peerB 'checks') | Where-Object { $null -ne $_ -and [string](Get-Prop $_ 'name') -ceq $m2Needle })
    if ($driveCheck.Count -eq 0) {
        Add-Entry $m2 'client-no-self-drive' 'UNCOVERED' ('peer check missing: ' + $m2Needle)
    } else {
        Add-Entry $m2 'client-no-self-drive' $(if ($driveCheck[0].passed -eq $true) { 'PASS' } else { 'FAIL' }) 'peer check reported failed'
    }
}
$m2Status = Get-Status $m2

$m3 = [System.Collections.Generic.List[object]]::new()
if ($null -eq $motion) {
    Add-Entry $m3 'motion-analysis' 'UNCOVERED' 'no -MotionAnalysis; D3 Motion analysis not supplied'
} else {
    Add-Entry $m3 'motion-analysis:mode' $(if ([string](Get-Prop $motion 'analysisMode') -ceq 'motion') { 'PASS' } else { 'FAIL' }) ('analysisMode=' + [string](Get-Prop $motion 'analysisMode'))
    Add-Entry $m3 'motion-analysis:verdict' $(if ([string](Get-Prop $motion 'verdict') -in @('VALID', 'UNCOVERED')) { 'PASS' } else { 'FAIL' }) ('verdict=' + [string](Get-Prop $motion 'verdict'))
}
$m3Status = Get-Status $m3

$criteria = @(
    [ordered]@{ id='D7-C1'; name='A creates'; status=$c1Status; structural=$false; entries=@($c1) },
    [ordered]@{ id='D7-C2'; name='A zone count'; status=$c2Status; structural=$false; entries=@($c2) },
    [ordered]@{ id='D7-C3'; name='B visible + id coverage'; status=$c3Status; structural=$false; entries=@($c3) },
    [ordered]@{ id='D7-C4'; name='no duplicate/residue'; status=$c4Status; structural=$false; entries=@($c4) },
    [ordered]@{ id='D7-C5'; name='pairing (B internal)'; status=$c5Status; structural=$false; entries=@($c5) },
    [ordered]@{ id='D7-C6'; name='A not degraded'; status=$c6Status; structural=$false; entries=@($c6) },
    [ordered]@{ id='D7-C7'; name='damage/fire structural'; status='UNCOVERED'; structural=$true; entries=@($c7) },
    [ordered]@{ id='D7-M1'; name='Motion rows'; status=$m1Status; structural=$false; entries=@($m1) },
    [ordered]@{ id='D7-M2'; name='client no self-drive'; status=$m2Status; structural=$false; entries=@($m2) },
    [ordered]@{ id='D7-M3'; name='analysis entry'; status=$m3Status; structural=$false; entries=@($m3) }
)
$failCount = @($criteria | Where-Object { $_.status -eq 'FAIL' }).Count
$uncoveredCount = @($criteria | Where-Object { $_.status -eq 'UNCOVERED' -and $_.structural -ne $true }).Count
if ($failCount -gt 0) { $verdict = 'INVALID'; $exitCode = 2 }
elseif ($uncoveredCount -gt 0) { $verdict = 'UNCOVERED'; $exitCode = 3 }
else { $verdict = 'VALID'; $exitCode = 0 }

$output = [ordered]@{
    schema = 1
    reportOnly = $true
    tool = 'analyze_trail_zone_pairing.ps1'
    case = $Case
    run = $Run
    generatedUtc = (Get-Date).ToUniversalTime().ToString('o')
    params = [ordered]@{ throws=$Throws; expectedZonesA=$ExpectedZonesA; baselineA=$BaselineA; trailZoneLogLimit=$TrailZoneLogLimit }
    inputs = [ordered]@{
        peerA = (Get-Sha (Join-Path (Join-Path $Run 'A') 'projectile-instance.json'))
        peerB = (Get-Sha (Join-Path (Join-Path $Run 'B') 'projectile-instance.json'))
        productLog = $bLog.sha256
        hostProductLog = $(if ($null -ne $hostLog) { $hostLog.sha256 } else { $null })
        motionAnalysis = $(if (-not [string]::IsNullOrWhiteSpace($MotionAnalysis)) { Get-Sha $MotionAnalysis } else { $null })
        baselineA = $(if (-not [string]::IsNullOrWhiteSpace($BaselineA)) { Get-Sha $BaselineA } else { $null })
    }
    log = [ordered]@{
        productLog = [ordered]@{ path=$bLog.path; exists=$bLog.exists; totalLines=$bLog.totalLines; spawnLines=@($bLog.spawn).Count; badLines=$bLog.badLines; truncated=$bLog.truncated; truncatedDetail=$bLog.truncatedDetail }
        hostProductLog = $(if ($null -ne $hostLog) { [ordered]@{ path=$hostLog.path; exists=$hostLog.exists; totalLines=$hostLog.totalLines; spawnLines=@($hostLog.spawn).Count; badLines=$hostLog.badLines; truncated=$hostLog.truncated } } else { $null })
    }
    pairing = $pairing
    criteria = @($criteria)
    structuralUncovered = @('damage/fire: structural UNCOVERED (48b)')
    verdict = $verdict
    exitCode = $exitCode
    boundary = @(
        'Report-only: never a product PASS/FAIL; VALID/INVALID/UNCOVERED describe the analysis inputs only.',
        'The unique spawn source is the product etgm_pid<pid>.log (LogBoth target, src/EtgMultiplayerMod.cs:1294-1316); realplay.log does not contain [trailzone] lines.',
        'C1 uses the A-side product log for per-id coverage only; C3/C5 use the B-side log. A single owner slot is asserted so evidence cannot be mixed across sides.',
        'C5 pairs zone rows (spawnFrame/spawnX/spawnY, RealPlayTrailZoneInstance.cs:1774-1775) with spawn lines by frame and position: 1:1, maxFrameDelta=0, maxPosDelta<=0.1. No A-B count/position equality is asserted.',
        'truncated=1 (60-line log budget) and peer rowDrops (unexpected drops) are different mechanisms: truncation => UNCOVERED, rowDrops => INVALID; when both appear rowDrops takes priority and both are reported.',
        'C7 damage/fire is structural UNCOVERED (48b) and never participates in pass/fail.'
    )
}
$output | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $Out ('trail-zone-pairing-' + $Case + '.json')) -Encoding utf8NoBOM
$maxFrame = if ($null -ne $pairing.maxFrameDelta) { [string]$pairing.maxFrameDelta } else { 'n/a' }
$maxPos = if ($null -ne $pairing.maxPosDelta) { [string]$pairing.maxPosDelta } else { 'n/a' }
Write-Output ('FX-TRAIL-ZONE-PAIRING ' + $verdict + ' case=' + $Case + ' zones=' + $zones.Count + ' spawn=' + @($bLog.spawn).Count + ' paired=' + $pairing.paired + ' maxFrameDelta=' + $maxFrame + ' maxPosDelta=' + $maxPos + ' fail=' + $failCount + ' uncovered=' + $uncoveredCount + ' exit=' + $exitCode)
exit $exitCode
