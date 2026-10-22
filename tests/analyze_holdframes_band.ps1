#requires -Version 7.0
<#
.SYNOPSIS
    #284 A-side holdFrames C6 band analyzer for one native Performance run (offline, no Unity).
.DESCRIPTION
    Reads the frozen holdFrames distribution record (fixture), re-derives the band through the
    frozen helper (tests/holdframes_tolerance.ps1, dot-sourced), reads one run's
    native/A/projectile-instance.json, validates the 8-value sample with independent assertions
    (the record-level sample gate is never reused for a single instance), and resolves the C6
    verdict:
        PASS      -> all 8 values inside the frozen band AND the A-side scenario source diff is empty
        UNCOVERED -> out of band with an empty source diff (baseline jitter; never amend the band)
        UNCOVERED -> unusable record or unusable instance sample (exit 3)
        FAIL      -> out of band with a non-empty A-side scenario source diff
    The band is never passed by hand: it is derived from the fixture record only. The A-side diff
    command (AM-2) and its raw stdout are embedded in result.json, and the verdict uses that
    embedded computation when -SourceDiff is not bound explicitly.
    No Unity, no native execution, no product build, no src/tests writes.
    Exit codes: 0 PASS, 1 FAIL, 3 UNCOVERED (param/instance/record/sample/band-outside-no-diff),
    2 unexpected internal error (never reported as PASS).
.PARAMETER InstanceJson
    Path to <run>/native/A/projectile-instance.json.
.PARAMETER Fixture
    Frozen record path; default tests/fixtures/holdframes-tolerance/holdframes-baseline-20261023.json.
.PARAMETER SourceDiff
    Explicit caller value for the A-side source diff. When omitted, the analyzer computes the
    embedded git diff and records sourceDiffSource='embedded-diff'.
.PARAMETER Out
    Output directory; default <project>/build/holdframes-band-<stamp>/.
.PARAMETER Tree
    Tree used for the embedded diff; default this worktree/project root.
.PARAMETER BaseCommit
    Base commit for the embedded diff; default c2b77c2 (a1 lane base).
#>
param(
    [Parameter(Mandatory = $true)][string]$InstanceJson,
    [string]$Fixture = '',
    [switch]$SourceDiff,
    [string]$Out = '',
    [string]$Tree = '',
    [string]$BaseCommit = 'c2b77c2ffcc72b09929e77aa071df2e7708436bc'
)

$ErrorActionPreference = 'Stop'
# Capture the explicit -SourceDiff binding before dot-sourcing (the helper has its own scope).
$explicitSourceDiff = $PSBoundParameters.ContainsKey('SourceDiff')
$explicitSourceDiffValue = [bool]$SourceDiff

$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
if ([string]::IsNullOrWhiteSpace($Fixture)) { $Fixture = Join-Path $PSScriptRoot 'fixtures/holdframes-tolerance/holdframes-baseline-20261023.json' }
if ([string]::IsNullOrWhiteSpace($Tree)) { $Tree = $project }
if ([string]::IsNullOrWhiteSpace($Out)) { $Out = Join-Path (Join-Path $project 'build') ('holdframes-band-' + $stamp) }
$InstanceJson = [IO.Path]::GetFullPath($InstanceJson)
$Fixture = [IO.Path]::GetFullPath($Fixture)
$Out = [IO.Path]::GetFullPath($Out)

. (Join-Path $PSScriptRoot 'holdframes_tolerance.ps1')

# AM-2 diff pathspec: the A-side holdFrames path plus the scenario identity files; this lane's
# own T1-T5 tests changes are intentionally outside the verdict pathspec and are listed separately.
$diffPaths = @(
    'src',
    'tests/MetalGearRatLaserInstance.cs',
    'tests/test_metalgearrat_laser_native.ps1',
    'tests/projectile-instances/metalgearrat-laser-hold.json',
    'tests/run_real_play_probe.ps1',
    'tests/RealPlayProbe.cs'
)

function Get-Sha256([string]$Path) {
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant()
}

function New-State {
    return [ordered]@{
        schema = 'etgm-holdframes-band-analyzer/v1'
        status = 'ERROR'
        verdict = 'ERROR'
        exitCode = 2
        reason = 'internal-error'
        detail = ''
        ticket = 284
        nativeUnityExecution = $false
        instanceJson = [ordered]@{ path = $InstanceJson; sha256 = $null }
        fixture = [ordered]@{ path = $Fixture; sha256 = $null }
        band = $null
        values = @()
        outside = @()
        sampleGate = [ordered]@{ Ok = $false; Reason = 'not-evaluated' }
        instanceChecks = @()
        sourceDiff = $false
        sourceDiffSource = 'embedded-diff'
        diffCommand = ''
        diffOutput = ''
        diffExit = $null
        diffError = $null
        diagnostics = [ordered]@{ runMedian = $null; runMean = $null; range = $null }
        generatedAt = (Get-Date).ToString('o')
    }
}

function Set-Uncovered {
    param($State, [string]$Reason, [string]$Detail)
    $State.status = 'UNCOVERED'
    $State.verdict = 'UNCOVERED'
    $State.exitCode = 3
    $State.reason = $Reason
    $State.detail = $Detail
}

function New-EmbeddedDiff {
    param([string]$TreePath, [string]$Base, [string[]]$Paths)
    $command = 'git -C "' + $TreePath + '" diff --name-only ' + $Base + ' -- ' + ($Paths -join ' ')
    $result = [ordered]@{ command = $command; output = ''; exit = $null; ok = $false; error = $null }
    try {
        $lines = @(& git -C $TreePath diff --name-only $Base -- @Paths 2>&1)
        $result.exit = $LASTEXITCODE
        $result.output = (($lines | ForEach-Object { [string]$_ }) -join [char]10)
        $result.ok = ($result.exit -eq 0)
        if (-not $result.ok) { $result.error = 'git diff exit=' + $result.exit }
    } catch {
        $result.error = $_.Exception.Message
    }
    return $result
}

function Resolve-SourceDiff {
    param($State, [string]$TreePath, [string]$Base, [string[]]$Paths, [bool]$Explicit, [bool]$ExplicitValue)
    $embedded = New-EmbeddedDiff -TreePath $TreePath -Base $Base -Paths $Paths
    $State.diffCommand = $embedded.command
    $State.diffOutput = $embedded.output
    $State.diffExit = $embedded.exit
    $State.diffError = $embedded.error
    $State.embeddedDiff = $null
    if ($embedded.ok) { $State.embeddedDiff = (-not [string]::IsNullOrWhiteSpace($embedded.output)) }
    if ($Explicit) {
        # An explicit binding is never a silent omission: it is recorded as a CLI assertion.
        $State.sourceDiff = $ExplicitValue
        $State.sourceDiffSource = 'cli'
        return
    }
    if ($null -eq $State.embeddedDiff) {
        throw ('EMBEDDED_DIFF_FAILED: ' + $State.diffError)
    }
    $State.sourceDiff = [bool]$State.embeddedDiff
    $State.sourceDiffSource = 'embedded-diff'
}

function Test-InstanceSample {
    param($Instance)
    $invocations = @($Instance.invocations)
    $rawValues = @()
    foreach ($invocation in $invocations) { $rawValues += $invocation.holdFrames }
    $numeric = (@($rawValues | Where-Object { $null -eq $_ }).Count -eq 0)
    $sum = 0.0
    if ($numeric) { foreach ($value in $rawValues) { $sum += [double]$value } }
    $nonPositive = 'n/a'
    if ($numeric) { $nonPositive = @($rawValues | Where-Object { [double]$_ -le 0 }).Count }
    $checks = @(
        [ordered]@{ name = 'measurement'; ok = ([string]$Instance.measurement -eq 'Performance'); detail = [string]$Instance.measurement },
        [ordered]@{ name = 'instanceId'; ok = ([string]$Instance.instanceId -eq 'metalgearrat-laser-hold'); detail = [string]$Instance.instanceId },
        [ordered]@{ name = 'role'; ok = ([string]$Instance.role -eq 'A'); detail = [string]$Instance.role },
        [ordered]@{ name = 'invocationCount'; ok = ($invocations.Count -eq 8); detail = ('count=' + $invocations.Count + ' expected=8') },
        [ordered]@{ name = 'holdFramesPresent'; ok = (($rawValues.Count -eq 8) -and $numeric); detail = ('values=' + $rawValues.Count + ' numeric=' + $numeric) },
        [ordered]@{ name = 'usable'; ok = (@($invocations | Where-Object { $_.usable -ne $true }).Count -eq 0); detail = ('unusable=' + @($invocations | Where-Object { $_.usable -ne $true }).Count) },
        [ordered]@{ name = 'positive'; ok = ($numeric -and @($rawValues | Where-Object { [double]$_ -le 0 }).Count -eq 0); detail = ('nonPositive=' + $nonPositive) },
        [ordered]@{ name = 'sumMatchesTopLevel'; ok = ($numeric -and [Math]::Abs($sum - [double]$Instance.holdFrames) -lt 0.0001); detail = ('sum=' + $sum + ' top=' + [string]$Instance.holdFrames) },
        [ordered]@{ name = 'keptValidated'; ok = (([int]$Instance.keptInvocations -eq 8) -and ([int]$Instance.validatedInvocations -eq 8)); detail = ('kept=' + [string]$Instance.keptInvocations + ' validated=' + [string]$Instance.validatedInvocations) },
        [ordered]@{ name = 'windowFrames'; ok = ([int]$Instance.windowFrames -gt 0); detail = ('windowFrames=' + [string]$Instance.windowFrames) }
    )
    $failed = @($checks | Where-Object { -not $_.ok })
    $reason = (@($failed | ForEach-Object { $_.name }) -join '; ')
    return [pscustomobject]@{
        Ok = ($failed.Count -eq 0)
        Reason = $reason
        Checks = $checks
        Values = $rawValues
    }
}

function Invoke-Analyzer {
    param($State, [string]$FixturePath, [string]$InstancePath, [bool]$Explicit, [bool]$ExplicitValue, [string]$TreePath, [string]$Base)
    if (-not (Test-Path -LiteralPath $FixturePath -PathType Leaf)) { Set-Uncovered $State 'param-error' ('fixture not found: ' + $FixturePath); return }
    $State.fixture.sha256 = Get-Sha256 $FixturePath
    try { $record = Get-Content -Raw -LiteralPath $FixturePath | ConvertFrom-Json } catch { Set-Uncovered $State 'record-unusable' ('fixture unreadable: ' + $_.Exception.Message); return }
    $recordCheck = Test-HoldFramesRecordFrozen -Record $record
    if (-not $recordCheck.Ok) { Set-Uncovered $State 'record-unusable' $recordCheck.Reason; return }
    $State.band = [ordered]@{
        Low = $recordCheck.Band.Low
        High = $recordCheck.Band.High
        Multiplier = $recordCheck.Band.Multiplier
        Min = $recordCheck.Band.Min
        Max = $recordCheck.Band.Max
        IQR = $recordCheck.Band.IQR
        N = $recordCheck.Band.N
    }

    if (-not (Test-Path -LiteralPath $InstancePath -PathType Leaf)) { Set-Uncovered $State 'instance-unreadable' ('instance json not found: ' + $InstancePath); return }
    $State.instanceJson.sha256 = Get-Sha256 $InstancePath
    try { $instance = Get-Content -Raw -LiteralPath $InstancePath | ConvertFrom-Json } catch { Set-Uncovered $State 'instance-unreadable' ('json parse failed: ' + $_.Exception.Message); return }

    $gate = Test-InstanceSample -Instance $instance
    $State.sampleGate = [ordered]@{ Ok = $gate.Ok; Reason = $gate.Reason }
    $State.instanceChecks = @($gate.Checks)
    $State.values = @($gate.Values)
    if (-not $gate.Ok) { Set-Uncovered $State 'sample-gate' $gate.Reason; return }

    Resolve-SourceDiff -State $State -TreePath $TreePath -Base $Base -Paths $diffPaths -Explicit $Explicit -ExplicitValue $ExplicitValue

    $values = [double[]]$gate.Values
    $bandCheck = Test-HoldFramesBand -Values $values -Band $recordCheck.Band
    $State.outside = @($bandCheck.Outside)
    $stats = Get-HoldFramesStats -Values $values
    $State.diagnostics = [ordered]@{ runMedian = $stats.p50; runMean = $stats.mean; range = $stats.range }
    $verdict = Resolve-HoldFramesVerdict -BandOk $bandCheck.Ok -SourceDiff ([bool]$State.sourceDiff)
    if ($verdict -eq 'PASS') {
        $State.status = 'PASS'; $State.verdict = 'PASS'; $State.exitCode = 0; $State.reason = ''
        return
    }
    if ($verdict -eq 'FAIL') {
        $State.status = 'FAIL'; $State.verdict = 'FAIL'; $State.exitCode = 1; $State.reason = 'band-outside-with-diff'
        return
    }
    Set-Uncovered $State 'band-outside-no-diff' ('outside=[' + (@($bandCheck.Outside) -join ',') + '] sourceDiff=False band=[' + $recordCheck.Band.Low + ',' + $recordCheck.Band.High + ']')
}

$state = New-State
try {
    Invoke-Analyzer -State $state -FixturePath $Fixture -InstancePath $InstanceJson -Explicit $explicitSourceDiff -ExplicitValue $explicitSourceDiffValue -TreePath $Tree -Base $BaseCommit
} catch {
    $state.status = 'ERROR'
    $state.verdict = 'ERROR'
    $state.exitCode = 2
    $state.reason = 'internal-error'
    $state.detail = $_.Exception.Message
}

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$resultPath = Join-Path $Out 'result.json'
$state | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $resultPath -Encoding utf8
Write-Host ('HOLDFRAMES-BAND-STATUS ' + $state.status)
Write-Host ('HOLDFRAMES-BAND-REASON ' + $state.reason)
Write-Host ('HOLDFRAMES-BAND-RESULT ' + $state.status + ' ' + $Out)
Write-Host ('HOLDFRAMES-BAND-RESULT-JSON ' + $resultPath)
exit $state.exitCode
