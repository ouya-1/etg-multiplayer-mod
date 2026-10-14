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
    Write-Output 'RING-ANALYZER self-test=4/0'
    return
}
if (-not $Run -or -not $OutputPath) { throw 'Run and fresh OutputPath are required.' }
$runRoot = (Resolve-Path -LiteralPath $Run).Path
$out = [IO.Path]::GetFullPath($OutputPath)
if (-not $out.StartsWith($runRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $out)) { throw 'Analysis must be a fresh file in this run.' }
$identity = Get-Content -LiteralPath (Join-Path $runRoot 'result.json') -Raw | ConvertFrom-Json
if ($identity.projectileCase -cne 'enemy-ring') { throw 'Only the deterministic ring fixture is supported.' }
$rows = @{}
$inputs = @()
foreach ($role in @('A','B')) {
    $trace = Join-Path $runRoot "$role/projectile-motion.tsv"
    $status = Get-Content -LiteralPath (Join-Path $runRoot "$role/projectile-motion-status.json") -Raw | ConvertFrom-Json
    $all = @(Import-Csv -LiteralPath $trace -Delimiter "`t")
    if ($status.failed -or $all.Count -ne $status.rows -or $all.Count -gt 100000) { throw "Invalid trace $role" }
    $inputs += [ordered]@{role=$role;sha256=(Get-FileHash -LiteralPath $trace).Hash;rows=$all.Count;status=$status}
    $rows[$role] = @($all | Where-Object { $_.phase -ceq 'late' -and $_.channel -ceq 'world' -and $_.objectId -ne '0' })
}
# The observer keeps only 24 states. Fit a circle to the source arc instead of
# treating an incomplete arc's centroid as the arena center.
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
        $keys["$($p.floor):$($p.owner):$($p.id)"] = [double]$p.tick / [double]$p.frequency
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
        $framePoints = @{}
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
            $neighbor = "$($p.floor):$($p.owner):$([long]$p.id-1)"
            if ($framePoints.ContainsKey($neighbor) -and [math]::Abs($keys[$key]-$keys[$neighbor]) -lt .1) {
                $q = $framePoints[$neighbor]
                $distance = [math]::Sqrt([math]::Pow([double]$p.ax-[double]$q.ax,2)+[math]::Pow([double]$p.ay-[double]$q.ay,2))
                $spacing.Add([math]::Abs($distance-$chord))
            }
            $framePoints[$key] = $p
        }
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
    inputs=$inputs;sourceCircleFrames=$fits.Count;center=@($cx,$cy);expectedRadius=2.8
    sourceConfirmedIds=$keys.Count;roles=$results
    boundary='Partial first-24-state traces; source-confirmed ring identities only. No full-ring, FPS, cross-machine-clock or issue-closure claim. Overlapping waves and row-limit truncation remain explicit.'}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $out -Encoding utf8NoBOM
$results | Select-Object role,observedIds,positions,radialErrorP95,radialErrorMax,adjacentPairs,spacingErrorP95,backwardsSteps,excessSteps,maximumStep |
    ConvertTo-Json -Depth 4
