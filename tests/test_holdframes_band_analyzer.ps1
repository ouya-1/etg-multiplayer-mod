#requires -Version 7.0
<#
.SYNOPSIS
    #284 offline tests for tests/analyze_holdframes_band.ps1 (five cases, no Unity, no native).
.DESCRIPTION
    Exercises the C6 band analyzer end to end with synthetic instance JSON plus the frozen a0
    record (tests/fixtures/holdframes-tolerance/holdframes-baseline-20261022.json, read-only):
        C1 in-band sample                      -> exit 0 PASS
        C2 out-of-band, source diff empty      -> exit 3 UNCOVERED (band-outside-no-diff)
        C3 out-of-band, -SourceDiff            -> exit 1 FAIL (band-outside-with-diff)
        C4 seven-value instance                -> exit 3 UNCOVERED (sample-gate)
        C5 tampered frozen record              -> exit 3 UNCOVERED (record-unusable)
    The 20261023 record (T4) does not exist until after the native runs, so this test never
    depends on it (AM-5). Each case also asserts the analyzer result.json fields and exit code.
    Outputs go to build/holdframes-band-analyzer-tests-<stamp>/; exit 0 PASS, 1 FAIL.
#>
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$pwshPath = (Get-Process -Id $PID).Path
$analyzer = Join-Path $PSScriptRoot 'analyze_holdframes_band.ps1'
$helper = Join-Path $PSScriptRoot 'holdframes_tolerance.ps1'
$fixtureA0 = Join-Path $PSScriptRoot 'fixtures/holdframes-tolerance/holdframes-baseline-20261022.json'
$fixtureA0Sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $fixtureA0).Hash.ToLowerInvariant()
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$outRoot = Join-Path (Join-Path $project 'build') ('holdframes-band-analyzer-tests-' + $stamp)
New-Item -ItemType Directory -Force -Path $outRoot | Out-Null

$cases = New-Object System.Collections.Generic.List[object]
function Add-Assert {
    param($List, [string]$Name, [bool]$Ok, [string]$Detail)
    $List.Add([pscustomobject]@{ name = $Name; ok = $Ok; detail = $Detail })
}
function Near {
    param($A, $B, $Tol = 0.0001)
    return ([Math]::Abs([double]$A - [double]$B) -le $Tol)
}
function New-InstanceFile {
    param(
        [string]$Path,
        [object[]]$Values,
        [int]$Kept = 8,
        [int]$Validated = 8,
        [string]$Role = 'A',
        [string]$Measurement = 'Performance',
        [string]$InstanceId = 'metalgearrat-laser-hold',
        [int]$WindowFrames = 5404
    )
    $invocations = @()
    $sum = 0.0
    for ($i = 0; $i -lt $Values.Count; $i++) {
        $invocations += [ordered]@{ round = $i; seed = (1000003 + $i); usable = $true; holdFrames = [double]$Values[$i] }
        $sum += [double]$Values[$i]
    }
    $doc = [ordered]@{
        schema = 1
        issue = 284
        instanceId = $InstanceId
        role = $Role
        measurement = $Measurement
        status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
        invocations = $invocations
        keptInvocations = $Kept
        validatedInvocations = $Validated
        windowFrames = $WindowFrames
        holdFrames = $sum
    }
    $directory = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $directory)) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
    $doc | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Path -Encoding utf8
    return $Path
}
function Invoke-AnalyzerCase {
    param([string]$InstancePath, [string]$FixturePath, [string]$OutDir, [switch]$WithSourceDiff)
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $arguments = @('-NoProfile', '-File', $analyzer, '-InstanceJson', $InstancePath, '-Fixture', $FixturePath, '-Out', $OutDir)
    if ($WithSourceDiff) { $arguments += '-SourceDiff' }
    $oldErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $output = & $pwshPath @arguments 2>&1; $code = $LASTEXITCODE } finally { $ErrorActionPreference = $oldErrorActionPreference }
    $resultPath = Join-Path $OutDir 'result.json'
    $result = $null
    if (Test-Path -LiteralPath $resultPath) { $result = Get-Content -Raw -LiteralPath $resultPath | ConvertFrom-Json }
    return [pscustomobject]@{
        Exit = $code
        Output = (($output | ForEach-Object { [string]$_ }) -join [char]10)
        Result = $result
        ResultPath = $resultPath
    }
}

# C1: in-band sample (the frozen a0 R1 eight values) => PASS, exit 0, embedded diff empty.
$c1Path = New-InstanceFile -Path (Join-Path $outRoot 'case1/in-band.json') -Values @(370, 384, 382, 382, 380, 386, 373, 376)
$c1 = Invoke-AnalyzerCase -InstancePath $c1Path -FixturePath $fixtureA0 -OutDir (Join-Path $outRoot 'case1/out')
$list1 = New-Object System.Collections.Generic.List[object]
Add-Assert $list1 'exit0' ($c1.Exit -eq 0) ('exit=' + $c1.Exit)
Add-Assert $list1 'result-present' ($null -ne $c1.Result) ('result=' + $c1.ResultPath)
if ($null -ne $c1.Result) {
    Add-Assert $list1 'schema' ($c1.Result.schema -eq 'etgm-holdframes-band-analyzer/v1') ([string]$c1.Result.schema)
    Add-Assert $list1 'status-pass' ($c1.Result.status -eq 'PASS' -and $c1.Result.verdict -eq 'PASS' -and $c1.Result.exitCode -eq 0) ([string]$c1.Result.status + '/' + [string]$c1.Result.verdict + '/' + [string]$c1.Result.exitCode)
    Add-Assert $list1 'ticket-284' ($c1.Result.ticket -eq 284 -and $c1.Result.nativeUnityExecution -eq $false) ([string]$c1.Result.ticket + ' native=' + [string]$c1.Result.nativeUnityExecution)
    Add-Assert $list1 'band-354-397' ($c1.Result.band.Low -eq 354 -and $c1.Result.band.High -eq 397 -and (Near $c1.Result.band.Multiplier 1.5) -and $c1.Result.band.N -eq 24) ('band=[' + $c1.Result.band.Low + ',' + $c1.Result.band.High + '] k=' + $c1.Result.band.Multiplier + ' n=' + $c1.Result.band.N)
    Add-Assert $list1 'values-8' (@($c1.Result.values).Count -eq 8 -and @($c1.Result.outside).Count -eq 0) ('values=' + @($c1.Result.values).Count + ' outside=' + @($c1.Result.outside).Count)
    Add-Assert $list1 'sampleGate-ok' ($c1.Result.sampleGate.Ok -eq $true) ([string]$c1.Result.sampleGate.Reason)
    Add-Assert $list1 'sourceDiff-embedded' ($c1.Result.sourceDiff -eq $false -and $c1.Result.sourceDiffSource -eq 'embedded-diff') ([string]$c1.Result.sourceDiff + '/' + [string]$c1.Result.sourceDiffSource)
    Add-Assert $list1 'diff-evidence' ($c1.Result.diffCommand -like 'git -C * diff --name-only c2b77c2*' -and $c1.Result.diffOutput -is [string]) ([string]$c1.Result.diffCommand)
    Add-Assert $list1 'instance-sha' ($c1.Result.instanceJson.sha256 -eq (Get-FileHash -Algorithm SHA256 -LiteralPath $c1Path).Hash.ToLowerInvariant()) ([string]$c1.Result.instanceJson.sha256)
    Add-Assert $list1 'fixture-sha' ($c1.Result.fixture.sha256 -eq $fixtureA0Sha256) ([string]$c1.Result.fixture.sha256)
    Add-Assert $list1 'diagnostics' ((Near $c1.Result.diagnostics.runMedian 381) -and (Near $c1.Result.diagnostics.runMean 379.125) -and (Near $c1.Result.diagnostics.range 16)) ('median=' + $c1.Result.diagnostics.runMedian + ' mean=' + $c1.Result.diagnostics.runMean + ' range=' + $c1.Result.diagnostics.range)
    Add-Assert $list1 'instanceChecks-ok' (@($c1.Result.instanceChecks | Where-Object { -not $_.ok }).Count -eq 0) ('checks=' + @($c1.Result.instanceChecks).Count)
}
Add-Assert $list1 'console-PASS' ($c1.Output -match 'HOLDFRAMES-BAND-RESULT PASS') 'console result line'
$c1Ok = (@($list1 | Where-Object { -not $_.ok }).Count -eq 0)
$cases.Add([pscustomobject]@{ id = 'C1-in-band-pass'; ok = $c1Ok; exit = $c1.Exit; resultPath = $c1.ResultPath; assertions = $list1 })

# C2: out-of-band sample without -SourceDiff => UNCOVERED (band-outside-no-diff), exit 3.
$c2Path = New-InstanceFile -Path (Join-Path $outRoot 'case2/out-of-band.json') -Values @(300, 300, 300, 300, 300, 300, 300, 300)
$c2 = Invoke-AnalyzerCase -InstancePath $c2Path -FixturePath $fixtureA0 -OutDir (Join-Path $outRoot 'case2/out')
$list2 = New-Object System.Collections.Generic.List[object]
Add-Assert $list2 'exit3' ($c2.Exit -eq 3) ('exit=' + $c2.Exit)
if ($null -ne $c2.Result) {
    Add-Assert $list2 'status-uncovered' ($c2.Result.status -eq 'UNCOVERED' -and $c2.Result.verdict -eq 'UNCOVERED' -and $c2.Result.exitCode -eq 3) ([string]$c2.Result.status + '/' + [string]$c2.Result.verdict)
    Add-Assert $list2 'reason-no-diff' ($c2.Result.reason -eq 'band-outside-no-diff') ([string]$c2.Result.reason)
    Add-Assert $list2 'outside-8' (@($c2.Result.outside).Count -eq 8) ('outside=' + @($c2.Result.outside).Count)
    Add-Assert $list2 'sourceDiff-false-embedded' ($c2.Result.sourceDiff -eq $false -and $c2.Result.sourceDiffSource -eq 'embedded-diff') ([string]$c2.Result.sourceDiff + '/' + [string]$c2.Result.sourceDiffSource)
    Add-Assert $list2 'sampleGate-ok' ($c2.Result.sampleGate.Ok -eq $true) ([string]$c2.Result.sampleGate.Reason)
}
Add-Assert $list2 'console-UNCOVERED' ($c2.Output -match 'HOLDFRAMES-BAND-RESULT UNCOVERED') 'console result line'
$c2Ok = (@($list2 | Where-Object { -not $_.ok }).Count -eq 0)
$cases.Add([pscustomobject]@{ id = 'C2-out-of-band-uncovered'; ok = $c2Ok; exit = $c2.Exit; resultPath = $c2.ResultPath; assertions = $list2 })

# C3: out-of-band sample with explicit -SourceDiff => FAIL (band-outside-with-diff), exit 1.
$c3Path = New-InstanceFile -Path (Join-Path $outRoot 'case3/out-of-band.json') -Values @(300, 300, 300, 300, 300, 300, 300, 300)
$c3 = Invoke-AnalyzerCase -InstancePath $c3Path -FixturePath $fixtureA0 -OutDir (Join-Path $outRoot 'case3/out') -WithSourceDiff
$list3 = New-Object System.Collections.Generic.List[object]
Add-Assert $list3 'exit1' ($c3.Exit -eq 1) ('exit=' + $c3.Exit)
if ($null -ne $c3.Result) {
    Add-Assert $list3 'status-fail' ($c3.Result.status -eq 'FAIL' -and $c3.Result.verdict -eq 'FAIL' -and $c3.Result.exitCode -eq 1) ([string]$c3.Result.status + '/' + [string]$c3.Result.verdict)
    Add-Assert $list3 'reason-with-diff' ($c3.Result.reason -eq 'band-outside-with-diff') ([string]$c3.Result.reason)
    Add-Assert $list3 'outside-8' (@($c3.Result.outside).Count -eq 8) ('outside=' + @($c3.Result.outside).Count)
    Add-Assert $list3 'sourceDiff-cli' ($c3.Result.sourceDiff -eq $true -and $c3.Result.sourceDiffSource -eq 'cli') ([string]$c3.Result.sourceDiff + '/' + [string]$c3.Result.sourceDiffSource)
}
Add-Assert $list3 'console-FAIL' ($c3.Output -match 'HOLDFRAMES-BAND-RESULT FAIL') 'console result line'
$c3Ok = (@($list3 | Where-Object { -not $_.ok }).Count -eq 0)
$cases.Add([pscustomobject]@{ id = 'C3-out-of-band-fail'; ok = $c3Ok; exit = $c3.Exit; resultPath = $c3.ResultPath; assertions = $list3 })

# C4: seven-value instance => sample gate refuses the run, exit 3.
$c4Path = New-InstanceFile -Path (Join-Path $outRoot 'case4/seven-values.json') -Values @(370, 384, 382, 382, 380, 386, 373) -Kept 7 -Validated 7
$c4 = Invoke-AnalyzerCase -InstancePath $c4Path -FixturePath $fixtureA0 -OutDir (Join-Path $outRoot 'case4/out')
$list4 = New-Object System.Collections.Generic.List[object]
Add-Assert $list4 'exit3' ($c4.Exit -eq 3) ('exit=' + $c4.Exit)
if ($null -ne $c4.Result) {
    Add-Assert $list4 'reason-sample-gate' ($c4.Result.reason -eq 'sample-gate') ([string]$c4.Result.reason + ' :: ' + [string]$c4.Result.detail)
    Add-Assert $list4 'sampleGate-false' ($c4.Result.sampleGate.Ok -eq $false) ([string]$c4.Result.sampleGate.Reason)
    Add-Assert $list4 'values-7' (@($c4.Result.values).Count -eq 7) ('values=' + @($c4.Result.values).Count)
    Add-Assert $list4 'band-before-gate' ($c4.Result.band.Low -eq 354 -and $c4.Result.band.High -eq 397) ('band=[' + $c4.Result.band.Low + ',' + $c4.Result.band.High + ']')
}
$c4Ok = (@($list4 | Where-Object { -not $_.ok }).Count -eq 0)
$cases.Add([pscustomobject]@{ id = 'C4-seven-values-uncovered'; ok = $c4Ok; exit = $c4.Exit; resultPath = $c4.ResultPath; assertions = $list4 })

# C5: tampered frozen record (frozen_band.low=355) => record-unusable, exit 3.
$c5RecordPath = Join-Path $outRoot 'case5/tampered-record.json'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $c5RecordPath) | Out-Null
$tampered = Get-Content -Raw -LiteralPath $fixtureA0 | ConvertFrom-Json
$tampered.frozen_band.low = 355
$tampered | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $c5RecordPath -Encoding utf8
$c5Path = New-InstanceFile -Path (Join-Path $outRoot 'case5/in-band.json') -Values @(370, 384, 382, 382, 380, 386, 373, 376)
$c5 = Invoke-AnalyzerCase -InstancePath $c5Path -FixturePath $c5RecordPath -OutDir (Join-Path $outRoot 'case5/out')
$list5 = New-Object System.Collections.Generic.List[object]
Add-Assert $list5 'exit3' ($c5.Exit -eq 3) ('exit=' + $c5.Exit)
if ($null -ne $c5.Result) {
    Add-Assert $list5 'reason-record-unusable' ($c5.Result.reason -eq 'record-unusable') ([string]$c5.Result.reason + ' :: ' + [string]$c5.Result.detail)
    Add-Assert $list5 'band-not-derived' ($null -eq $c5.Result.band) ('band=' + (ConvertTo-Json $c5.Result.band -Compress))
    Add-Assert $list5 'sample-not-evaluated' ($c5.Result.sampleGate.Ok -eq $false) ([string]$c5.Result.sampleGate.Reason)
}
$c5Ok = (@($list5 | Where-Object { -not $_.ok }).Count -eq 0)
$cases.Add([pscustomobject]@{ id = 'C5-tampered-record-uncovered'; ok = $c5Ok; exit = $c5.Exit; resultPath = $c5.ResultPath; assertions = $list5 })

$failed = @($cases | Where-Object { -not $_.ok })
$status = if ($failed.Count -eq 0) { 'PASS' } else { 'FAIL' }
foreach ($case in $cases) {
    if ($case.ok) { Write-Host ('HOLDFRAMES-BAND-ANALYZER-TESTS-CASE PASS ' + $case.id + ' exit=' + $case.exit) }
    else {
        $reds = @($case.assertions | Where-Object { -not $_.ok } | ForEach-Object { $_.name + '=' + $_.detail }) -join '; '
        Write-Host ('HOLDFRAMES-BAND-ANALYZER-TESTS-CASE FAIL ' + $case.id + ' exit=' + $case.exit + ' :: ' + $reds)
    }
}
$result = [ordered]@{
    schema = 'etgm-holdframes-band-analyzer-tests/v1'
    status = $status
    ticket = 284
    nativeUnityExecution = $false
    generatedAt = (Get-Date).ToString('o')
    inputs = [ordered]@{
        analyzer = (Get-FileHash -Algorithm SHA256 -LiteralPath $analyzer).Hash.ToLowerInvariant()
        helper = (Get-FileHash -Algorithm SHA256 -LiteralPath $helper).Hash.ToLowerInvariant()
        fixture = $fixtureA0Sha256
        runner = (Get-FileHash -Algorithm SHA256 -LiteralPath $PSCommandPath).Hash.ToLowerInvariant()
    }
    cases = @($cases.ToArray())
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outRoot 'result.json') -Encoding utf8
Write-Host ('HOLDFRAMES-BAND-ANALYZER-TESTS-COUNT ' + ($cases.Count - $failed.Count) + '/' + $cases.Count)
Write-Host ('HOLDFRAMES-BAND-ANALYZER-TESTS-RESULT ' + $status + ' ' + $outRoot)
if ($status -ne 'PASS') { exit 1 }
exit 0
