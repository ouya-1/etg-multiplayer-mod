#requires -Version 7.0
[CmdletBinding()]
param([string]$Run, [string]$OutputPath, [switch]$SelfTest)
$ErrorActionPreference = 'Stop'

function Fit-Circle([object[]]$Points) {
    if ($Points.Count -lt 3) { return $null }
    $mx = ($Points | Measure-Object ax -Average).Average
    $my = ($Points | Measure-Object ay -Average).Average
    $xx = $yy = $xy = $xz = $yz = 0.0
    foreach ($p in $Points) {
        $x = [double]$p.ax - $mx
        $y = [double]$p.ay - $my
        $z = $x*$x + $y*$y
        $xx += $x*$x; $yy += $y*$y; $xy += $x*$y; $xz += $x*$z; $yz += $y*$z
    }
    $det = $xx*$yy - $xy*$xy
    if ([math]::Abs($det) -lt 1e-8) { return $null }
    $cx = $mx + ($xz*$yy - $yz*$xy)/(2*$det)
    $cy = $my + ($yz*$xx - $xz*$xy)/(2*$det)
    $radii = @(foreach ($p in $Points) {
        [math]::Sqrt([math]::Pow([double]$p.ax-$cx,2) + [math]::Pow([double]$p.ay-$cy,2))
    })
    $radius = ($radii | Measure-Object -Average).Average
    $squared = 0.0
    foreach ($r in $radii) { $squared += ($r-$radius)*($r-$radius) }
    [pscustomobject]@{x=$cx;y=$cy;radius=$radius;rms=[math]::Sqrt($squared/$radii.Count)}
}

function Percentile([object[]]$Values, [double]$Fraction) {
    if ($Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    return $sorted[[math]::Max(0,[math]::Ceiling($Values.Count*$Fraction)-1)]
}

function Angle-Step([double]$X0, [double]$Y0, [double]$X1, [double]$Y1) {
    return [math]::Atan2($X0*$Y1-$Y0*$X1, $X0*$X1+$Y0*$Y1)
}

function Get-SourceTargets([object[]]$EventRows) {
    $targets = @{}
    foreach ($row in $EventRows) {
        if ($row.stage -cne 'source_created') { continue }
        $targets[[string]$row.id] = [pscustomobject]@{wave=[int]$row.wave;ordinal=[int]$row.ordinal}
    }
    return $targets
}

function Select-TargetRows([object[]]$Rows, [hashtable]$Targets) {
    return @($Rows | Where-Object { $Targets.ContainsKey([string]$_.id) })
}

# Trace rows can arrive in any order (A descends, B ascends), so collect the
# frame first and pair each target with the ordinal-1 companion of its
# source_created wave instead of trusting the order rows were enumerated in.
function Get-FrameSpacing([object[]]$FrameRows, [hashtable]$Keys, [double]$Chord) {
    $framePoints = @{}
    $byOrdinal = @{}
    foreach ($p in $FrameRows) {
        $key = "$($p.floor):$($p.owner):$($p.id)"
        if (-not $Keys.ContainsKey($key)) { continue }
        $framePoints[$key] = $p
        $target = $Keys[$key]
        $byOrdinal["$($target.wave):$($target.ordinal)"] = $key
    }
    $spacing = [Collections.Generic.List[double]]::new()
    foreach ($key in @($framePoints.Keys)) {
        $target = $Keys[$key]
        if ($target.ordinal -lt 1) { continue }
        $companion = "$($target.wave):$($target.ordinal-1)"
        if (-not $byOrdinal.ContainsKey($companion)) { continue }
        $p = $framePoints[$key]
        $q = $framePoints[$byOrdinal[$companion]]
        $distance = [math]::Sqrt([math]::Pow([double]$p.ax-[double]$q.ax,2)+[math]::Pow([double]$p.ay-[double]$q.ay,2))
        $spacing.Add([math]::Abs($distance-$Chord))
    }
    return $spacing
}

if ($SelfTest) {
    $points = @(for ($i=0; $i -lt 24; $i++) {
        [pscustomobject]@{ax=100+2.8*[math]::Cos($i*[math]::PI/24);ay=80+2.8*[math]::Sin($i*[math]::PI/24)}
    })
    $fit = Fit-Circle $points
    if ([math]::Abs($fit.x-100) -gt 1e-8 -or [math]::Abs($fit.y-80) -gt 1e-8 -or
        [math]::Abs($fit.radius-2.8) -gt 1e-8 -or $fit.rms -gt 1e-8) { throw 'Half-ring fit failed.' }
    if ($null -ne (Fit-Circle @([pscustomobject]@{ax=1;ay=1},[pscustomobject]@{ax=2;ay=2},[pscustomobject]@{ax=3;ay=3}))) {
        throw 'Degenerate circle was accepted.'
    }
    if ((Angle-Step 1 0 ([math]::Cos(-.02)) ([math]::Sin(-.02))) -ge 0 -or
        [math]::Abs((Angle-Step -1 .01 -1 -.01)) -gt .021) { throw 'Direction or angle wrap failed.' }
    if ((Percentile @(4,1,2,3) .95) -ne 4 -or (Percentile @() .95) -ne $null) { throw 'Percentile failed.' }
    $syntheticEvents = @(
        [pscustomobject]@{id='19';stage='snapshot_sent';frame='1410';seconds='1.9';wave='-1';ordinal='-1'}
        [pscustomobject]@{id='20';stage='source_created';frame='1410';seconds='2.03';wave='0';ordinal='0'}
        [pscustomobject]@{id='21';stage='source_created';frame='1410';seconds='2.03';wave='0';ordinal='1'}
        [pscustomobject]@{id='22';stage='source_created';frame='1410';seconds='2.03';wave='0';ordinal='2'}
        [pscustomobject]@{id='23';stage='source_created';frame='1410';seconds='2.03';wave='0';ordinal='3'}
        [pscustomobject]@{id='24';stage='source_created';frame='1410';seconds='2.03';wave='0';ordinal='4'}
        [pscustomobject]@{id='25';stage='source_created';frame='1410';seconds='2.03';wave='0';ordinal='5'}
    )
    $syntheticTargets = Get-SourceTargets $syntheticEvents
    if ($syntheticTargets.Count -ne 6 -or $syntheticTargets.ContainsKey('19') -or
        $syntheticTargets['23'].wave -ne 0 -or $syntheticTargets['23'].ordinal -ne 3) {
        throw 'Source-created target identification failed.'
    }
    $ring = @(for ($i=0; $i -lt 6; $i++) {
        [pscustomobject]@{floor='1';owner='60';id=[string](20+$i)
            ax=100+2.8*[math]::Cos($i*2*[math]::PI/16);ay=80+2.8*[math]::Sin($i*2*[math]::PI/16)}
    })
    $syntheticKeys = @{}
    foreach ($p in $ring) { $syntheticKeys["$($p.floor):$($p.owner):$($p.id)"] = $syntheticTargets[[string]$p.id] }
    $polluted = @($ring) + [pscustomobject]@{floor='1';owner='60';id='19';ax=112;ay=80}
    $filtered = Select-TargetRows $polluted $syntheticTargets
    $cleanFit = Fit-Circle $filtered
    if ($filtered.Count -ne 6 -or [math]::Abs($cleanFit.x-100) -gt 1e-8 -or [math]::Abs($cleanFit.y-80) -gt 1e-8 -or
        [math]::Abs($cleanFit.radius-2.8) -gt 1e-8) { throw 'Target-only fit is polluted or drops targets.' }
    $dirtyFit = Fit-Circle $polluted
    if ($null -ne $dirtyFit -and [math]::Abs($dirtyFit.radius-2.8) -lt .05 -and $dirtyFit.rms -lt .05) {
        throw 'The unfiltered fit did not show the pollution the target filter removes.'
    }
    $chord = 5.6*[math]::Sin([math]::PI/16)
    $forward = @(Get-FrameSpacing $ring $syntheticKeys $chord)
    $reverse = @(Get-FrameSpacing @($ring[($ring.Count-1)..0]) $syntheticKeys $chord)
    if ($forward.Count -ne 5 -or $reverse.Count -ne 5) { throw 'Order-dependent ordinal adjacency failed.' }
    $forwardSorted = @($forward | Sort-Object); $reverseSorted = @($reverse | Sort-Object)
    for ($i=0; $i -lt $forwardSorted.Count; $i++) {
        if ($forwardSorted[$i] -gt 1e-9 -or [math]::Abs($forwardSorted[$i]-$reverseSorted[$i]) -gt 1e-12) {
            throw 'Forward/reverse adjacent-spacing values differ.'
        }
    }
    $gapped = @($ring[0],$ring[1],$ring[3],$ring[4],$ring[5])
    if (@(Get-FrameSpacing $gapped $syntheticKeys $chord).Count -ne 3) { throw 'Ordinal gap was bridged by adjacency.' }
    Write-Output 'RING-ANALYZER self-test=10/0'
    return
}
if (-not $Run -or -not $OutputPath) { throw 'Run and fresh OutputPath are required.' }
$runRoot = (Resolve-Path -LiteralPath $Run).Path
$out = [IO.Path]::GetFullPath($OutputPath)
if (-not $out.StartsWith($runRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $out)) { throw 'Analysis must be a fresh file in this run.' }
$identity = Get-Content -LiteralPath (Join-Path $runRoot 'result.json') -Raw | ConvertFrom-Json
if ($identity.projectileCase -cne 'enemy-ring') { throw 'Only the deterministic ring fixture is supported.' }
# The A lifecycle table is the authority for which ids this round created; a
# trace id with no source_created entry (a stray non-ring bullet) is not a target.
$eventPath = Join-Path $runRoot 'A/projectile-case-events.tsv'
if (-not (Test-Path -LiteralPath $eventPath)) { throw 'A projectile-case-events.tsv lifecycle table is required.' }
$eventRows = @(Import-Csv -LiteralPath $eventPath -Delimiter "`t")
$targets = Get-SourceTargets $eventRows
if ($targets.Count -lt 16) { throw "Too few source_created targets in the A lifecycle table: $($targets.Count)." }
$rows = @{}
$inputs = @([ordered]@{role='A';file='projectile-case-events.tsv';sha256=(Get-FileHash -LiteralPath $eventPath).Hash
    rows=$eventRows.Count;sourceCreated=$targets.Count})
foreach ($role in @('A','B')) {
    $trace = Join-Path $runRoot "$role/projectile-motion.tsv"
    $status = Get-Content -LiteralPath (Join-Path $runRoot "$role/projectile-motion-status.json") -Raw | ConvertFrom-Json
    $all = @(Import-Csv -LiteralPath $trace -Delimiter "`t")
    if ($status.failed -or $all.Count -ne $status.rows -or $all.Count -gt 100000) { throw "Invalid trace $role" }
    $inputs += [ordered]@{role=$role;sha256=(Get-FileHash -LiteralPath $trace).Hash;rows=$all.Count;status=$status}
    $late = @($all | Where-Object { $_.phase -ceq 'late' -and $_.channel -ceq 'world' -and $_.objectId -ne '0' })
    $rows[$role] = @(Select-TargetRows $late $targets)
}
# The observer keeps only 24 states. Fit a circle to the source-created targets'
# arc instead of treating an incomplete arc's centroid as the arena center.
$fits = @(foreach ($frame in $rows.A | Group-Object frame) {
    if ($frame.Count -lt 16) { continue }
    $fit = Fit-Circle $frame.Group
    if ($null -ne $fit -and [math]::Abs($fit.radius-2.8) -lt .08 -and $fit.rms -lt .04) { $fit }
})
if ($fits.Count -lt 10) { throw 'Not enough circular source frames to identify the fixture center.' }
$cx = [double](Percentile @($fits.x) .5)
$cy = [double](Percentile @($fits.y) .5)
$keys = @{}
foreach ($group in $rows.A | Group-Object floor,owner,id) {
    $onRing = 0
    foreach ($p in $group.Group) {
        $radius = [math]::Sqrt([math]::Pow([double]$p.ax-$cx,2) + [math]::Pow([double]$p.ay-$cy,2))
        if ([math]::Abs($radius-2.8) -lt .15) { $onRing++ }
    }
    if ($group.Count -ge 20 -and $onRing/$group.Count -ge .9) {
        $p = $group.Group[0]
        $keys["$($p.floor):$($p.owner):$($p.id)"] = $targets[[string]$p.id]
    }
}
if ($keys.Count -lt 16) { throw 'Too few source-confirmed ring identities.' }
$results = @()
foreach ($role in @('A','B')) {
    $radial = [Collections.Generic.List[double]]::new()
    $spacing = [Collections.Generic.List[double]]::new()
    $backwards = [Collections.Generic.List[object]]::new()
    $excess = [Collections.Generic.List[object]]::new()
    $previous = @{}
    $usedKeys = @{}
    $steps = 0
    $maximumStep = 0.0
    $chord = 5.6*[math]::Sin([math]::PI/[int]$identity.projectileCount)
    foreach ($frame in $rows[$role] | Group-Object frame) {
        foreach ($p in $frame.Group) {
            $key = "$($p.floor):$($p.owner):$($p.id)"
            if (-not $keys.ContainsKey($key)) { continue }
            $usedKeys[$key] = $true
            $x = [double]$p.ax-$cx; $y = [double]$p.ay-$cy
            $radial.Add([math]::Abs([math]::Sqrt($x*$x+$y*$y)-2.8))
            if ($previous.ContainsKey($key)) {
                $last = $previous[$key]
                $dt = ([double]$p.tick-[double]$last.tick)/[double]$p.frequency
                if ($p.objectId -ceq $last.objectId -and $dt -gt 0 -and $dt -le .25) {
                    $steps++
                    $x0 = [double]$last.ax-$cx; $y0 = [double]$last.ay-$cy
                    $distance = [math]::Sqrt(($x-$x0)*($x-$x0)+($y-$y0)*($y-$y0))
                    $maximumStep = [math]::Max($maximumStep,$distance)
                    $angle = Angle-Step $x0 $y0 $x $y
                    if ($angle*2.8 -lt -.01) {
                        $backwards.Add([pscustomobject][ordered]@{key=$key;frame=$p.frame;distance=-$angle*2.8;seconds=$dt})
                    }
                    if ($distance-1.4*$dt -gt .15) {
                        $excess.Add([pscustomobject][ordered]@{key=$key;frame=$p.frame;distance=$distance;seconds=$dt})
                    }
                }
            }
            $previous[$key] = $p
        }
        foreach ($spacingError in @(Get-FrameSpacing $frame.Group $keys $chord)) { $spacing.Add($spacingError) }
    }
    $results += [pscustomobject][ordered]@{role=$role;observedIds=$usedKeys.Count;positions=$radial.Count;steps=$steps
        radialErrorP95=Percentile $radial.ToArray() .95;radialErrorMax=Percentile $radial.ToArray() 1
        adjacentPairs=$spacing.Count;spacingErrorP95=Percentile $spacing.ToArray() .95
        backwardsSteps=$backwards.Count;excessSteps=$excess.Count;maximumStep=$maximumStep
        worstBackwards=@($backwards | Sort-Object distance -Descending | Select-Object -First 5)
        worstExcess=@($excess | Sort-Object distance -Descending | Select-Object -First 5)}
}
$result = [ordered]@{schema=1;status='DIAGNOSTIC_ONLY';run=$runRoot;productHash=$identity.productHash
    fixtureHash=$identity.fixtureHash;analyzerSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    inputs=$inputs;sourceCreatedTargets=$targets.Count;sourceCircleFrames=$fits.Count
    sourceMedianRadius=[double](Percentile @($fits.radius) .5);center=@($cx,$cy);expectedRadius=2.8
    sourceConfirmedIds=$keys.Count;roles=$results
    boundary='Partial first-24-state traces; targets and adjacent pairs come from the A lifecycle table (source_created wave/ordinal), not from trace row order; source-confirmed ring identities only. No full-ring, FPS, cross-machine-clock or issue-closure claim. Overlapping waves and row-limit truncation remain explicit.'}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $out -Encoding utf8NoBOM
$results | Select-Object role,observedIds,positions,radialErrorP95,radialErrorMax,adjacentPairs,spacingErrorP95,backwardsSteps,excessSteps,maximumStep |
    ConvertTo-Json -Depth 4
