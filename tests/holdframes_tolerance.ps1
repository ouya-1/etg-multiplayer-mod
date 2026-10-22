#requires -Version 7.0
<#
.SYNOPSIS
    #284 A-side holdFrames baseline tolerance helpers (pure, offline, no Unity, no native).
.DESCRIPTION
    Frozen distribution record: tests/fixtures/holdframes-tolerance/holdframes-baseline-20261022.json
    Frozen band [354,397] = ceil(pooled_min - 1.5*IQR) .. floor(pooled_max + 1.5*IQR), derived from
    3 runs x 8 kept invocations of the metalgearrat-laser-hold scenario (Performance/8/90).
    Adjudication: in-band => PASS; out-of-band with A-side src/tests diff == 0 => UNCOVERED
    (baseline jitter; never amend the band post-hoc); out-of-band with diff != 0 => FAIL;
    fewer than 3 runs or not exactly 8 values per run => UNCOVERED (record unusable).
    The band is a coarse envelope, not a regression detector (see REPORT-284-A1.md).
.NOTES
    tests-only; dot-source this file. No product source is read or executed.
#>
Set-StrictMode -Version Latest

function Get-HoldFramesPercentile {
    param([double[]]$SortedValues, [double]$Fraction)
    if ($null -eq $SortedValues -or $SortedValues.Count -eq 0) { throw "holdFrames: no values for percentile" }
    if ($Fraction -lt 0.0 -or $Fraction -gt 1.0) { throw "holdFrames: fraction out of range: $Fraction" }
    $count = $SortedValues.Count
    if ($count -eq 1) { return [double]$SortedValues[0] }
    $position = ($count - 1) * $Fraction
    $low = [int][Math]::Floor($position)
    $high = [int][Math]::Ceiling($position)
    if ($low -eq $high) { return [double]$SortedValues[$low] }
    return [double]$SortedValues[$low] + ([double]$SortedValues[$high] - [double]$SortedValues[$low]) * ($position - $low)
}

function Get-HoldFramesStats {
    param([double[]]$Values)
    if ($null -eq $Values -or $Values.Count -eq 0) { throw "holdFrames: no values" }
    $sorted = @($Values | Sort-Object)
    $n = $sorted.Count
    $mean = 0.0
    foreach ($value in $sorted) { $mean += $value }
    $mean = $mean / $n
    $sd = 0.0
    if ($n -gt 1) {
        $sum = 0.0
        foreach ($value in $sorted) { $sum += ($value - $mean) * ($value - $mean) }
        $sd = [Math]::Sqrt($sum / ($n - 1))
    }
    $p25 = Get-HoldFramesPercentile -SortedValues $sorted -Fraction 0.25
    $p75 = Get-HoldFramesPercentile -SortedValues $sorted -Fraction 0.75
    return [pscustomobject]@{
        n = $n
        min = [double]$sorted[0]
        max = [double]$sorted[$n - 1]
        range = [double]($sorted[$n - 1] - $sorted[0])
        mean = [double]$mean
        sd = [double]$sd
        p05 = (Get-HoldFramesPercentile -SortedValues $sorted -Fraction 0.05)
        p25 = [double]$p25
        p50 = (Get-HoldFramesPercentile -SortedValues $sorted -Fraction 0.50)
        p75 = [double]$p75
        p95 = (Get-HoldFramesPercentile -SortedValues $sorted -Fraction 0.95)
        iqr = [double]($p75 - $p25)
        sorted = $sorted
    }
}

function Get-HoldFramesSampleGate {
    param([int]$RunCount, [int]$ValuesPerRun, [int]$MinRuns = 3, [int]$RequiredPerRun = 8)
    $reasons = New-Object System.Collections.Generic.List[string]
    if ($RunCount -lt $MinRuns) { $reasons.Add("runs=$RunCount < min=$MinRuns") }
    if ($ValuesPerRun -ne $RequiredPerRun) { $reasons.Add("valuesPerRun=$ValuesPerRun != $RequiredPerRun") }
    return [pscustomobject]@{
        Ok = ($reasons.Count -eq 0)
        Reason = ($reasons -join "; ")
        MinRuns = $MinRuns
        RequiredPerRun = $RequiredPerRun
    }
}

function Get-HoldFramesBand {
    param([double[]]$Values, [double]$Multiplier = 1.5)
    $stats = Get-HoldFramesStats -Values $Values
    $low = [int][Math]::Ceiling($stats.min - $Multiplier * $stats.iqr)
    $high = [int][Math]::Floor($stats.max + $Multiplier * $stats.iqr)
    return [pscustomobject]@{
        Multiplier = [double]$Multiplier
        Low = [int]$low
        High = [int]$high
        Min = $stats.min
        Max = $stats.max
        IQR = $stats.iqr
        N = $stats.n
    }
}

function Test-HoldFramesBand {
    param([double[]]$Values, $Band)
    if ($null -eq $Band -or $null -eq $Band.Low -or $null -eq $Band.High) { throw "holdFrames: band required" }
    $outside = @($Values | Where-Object { $_ -lt $Band.Low -or $_ -gt $Band.High })
    return [pscustomobject]@{
        Ok = ($outside.Count -eq 0)
        Outside = $outside
        Low = [int]$Band.Low
        High = [int]$Band.High
        N = $Values.Count
    }
}

function Resolve-HoldFramesVerdict {
    param([bool]$BandOk, [bool]$SourceDiff)
    if ($BandOk) { return 'PASS' }
    if ($SourceDiff) { return 'FAIL' }
    return 'UNCOVERED'
}

function Test-HoldFramesRecordFrozen {
    param($Record)
    $flat = New-Object System.Collections.Generic.List[double]
    $runMedians = New-Object System.Collections.Generic.List[double]
    $runMeans = New-Object System.Collections.Generic.List[double]
    $runs = @($Record.runs)
    foreach ($run in $runs) {
        $values = @($run.values)
        if ($values.Count -ne 8) { return [pscustomobject]@{ Ok = $false; Reason = "run $($run.id) has $($values.Count) values"; Band = $null } }
        $stats = Get-HoldFramesStats -Values ([double[]]$values)
        $runMedians.Add([double]$stats.p50)
        $runMeans.Add([double]$stats.mean)
        foreach ($value in $values) { $flat.Add([double]$value) }
    }
    $gate = Get-HoldFramesSampleGate -RunCount $runs.Count -ValuesPerRun 8
    if (-not $gate.Ok) { return [pscustomobject]@{ Ok = $false; Reason = $gate.Reason; Band = $null } }
    $stats = Get-HoldFramesStats -Values ([double[]]$flat.ToArray())
    $band = Get-HoldFramesBand -Values ([double[]]$flat.ToArray()) -Multiplier 1.5
    $expected = $Record.frozen_band
    $derived = $Record.derived
    $mismatches = New-Object System.Collections.Generic.List[string]
    if ($band.Low -ne [int]$expected.low) { $mismatches.Add("band.Low=$($band.Low) != frozen $($expected.low)") }
    if ($band.High -ne [int]$expected.high) { $mismatches.Add("band.High=$($band.High) != frozen $($expected.high)") }
    if ([double]$expected.multiplier -ne 1.5) { $mismatches.Add("frozen multiplier=$($expected.multiplier) != 1.5") }
    if ($stats.n -ne [int]$derived.n_values) { $mismatches.Add("n=$($stats.n) != stored $($derived.n_values)") }
    if ($stats.min -ne [double]$derived.min) { $mismatches.Add("min=$($stats.min) != stored $($derived.min)") }
    if ($stats.max -ne [double]$derived.max) { $mismatches.Add("max=$($stats.max) != stored $($derived.max)") }
    if ([Math]::Abs($stats.iqr - [double]$derived.iqr) -gt 0.0001) { $mismatches.Add("iqr=$($stats.iqr) != stored $($derived.iqr)") }
    if ([Math]::Abs($stats.mean - [double]$derived.mean) -gt 0.0001) { $mismatches.Add("mean=$($stats.mean) != stored $($derived.mean)") }
    if ([Math]::Abs($stats.sd - [double]$derived.sd) -gt 0.0001) { $mismatches.Add("sd=$($stats.sd) != stored $($derived.sd)") }
    $storedMedianCount = @($derived.run_medians).Count
    if ($runMedians.Count -ne $storedMedianCount) { $mismatches.Add("run count=$($runMedians.Count) != stored $storedMedianCount") }
    $limit = [Math]::Min($runMedians.Count, $storedMedianCount)
    for ($i = 0; $i -lt $limit; $i++) {
        if ([Math]::Abs($runMedians[$i] - [double]$derived.run_medians[$i]) -gt 0.0001) { $mismatches.Add("run_medians[$i]=$($runMedians[$i]) != stored $($derived.run_medians[$i])") }
        if ([Math]::Abs($runMeans[$i] - [double]$derived.run_means[$i]) -gt 0.0001) { $mismatches.Add("run_means[$i]=$($runMeans[$i]) != stored $($derived.run_means[$i])") }
    }
    return [pscustomobject]@{
        Ok = ($mismatches.Count -eq 0)
        Reason = ($mismatches -join "; ")
        Band = $band
        Stats = $stats
        RunMedians = $runMedians
        RunMeans = $runMeans
    }
}
