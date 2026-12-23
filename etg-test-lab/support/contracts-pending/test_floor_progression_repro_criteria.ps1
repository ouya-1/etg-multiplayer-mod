#requires -Version 7.0
# #245 lane-245-b1 offline harness (G1-G3): five-floor repro criteria, replay and static invariants.
#
# Runs without the game: fixtures are copied under -Out, the read-only helper
# etg-test-lab/support/FiveFloorReproEvidence.ps1 is executed against them and against runtime mutations of those
# copies, and the wrapper/helper sources are asserted to keep the frozen plan invariants. Mutants of
# the helper must be rejected (checker non-zero). Nothing outside -Out is written; no process is
# started except this same pwsh for the mutant checker.
#
# -Section criteria : G1 (positives, failure signature, negative controls, helper mutants)
# -Section replay   : G2 (238/253 log replay, detailed R2 fields, three replay negatives)
# -Section static   : G3 (source invariants, PS parse of the three scripts, fixture sanitisation)
# -Section All      : all three
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('All','criteria','replay','static')][string]$Section = 'All'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$evidenceRoot = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lane-245-b1\'
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith($evidenceRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Out must be an explicit fresh child of the main-tree evidence root build/lane-245-b1/.'
}
if (Test-Path -LiteralPath $Out) { throw 'Out must be a fresh directory.' }
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Out has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$testsRoot = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../offline/World')))
$project = Split-Path -Parent $testsRoot
$helperPath = Join-Path $testsRoot '../../support/FiveFloorReproEvidence.ps1'
$wrapperPath = Join-Path $testsRoot '../../probes/test_floor_progression_native.ps1'
$fixtures = Join-Path $testsRoot 'fixtures/five-floor-repro'
$inputs = Join-Path $Out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs

# ---------------------------------------------------------------- shared utilities
$checks = [Collections.Generic.List[object]]::new()
$failures = [Collections.Generic.List[string]]::new()
function Add-Check([string]$section, [string]$name, [bool]$ok, [string]$detail = '') {
    $checks.Add([pscustomobject]@{ section = $section; name = $name; ok = $ok; detail = $detail })
    if (-not $ok) {
        $failures.Add($section + ':' + $name)
        Write-Host ('ASSERT-FAIL ' + $section + ':' + $name)
    }
}
function Assert-Check([string]$section, [bool]$condition, [string]$name, [string]$detail = '') {
    Add-Check -section $section -name $name -ok $condition -detail $detail
}
function Write-LinesFile([string]$path, [string[]]$lines) {
    $parent = [IO.Path]::GetDirectoryName($path)
    if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
    [IO.File]::WriteAllLines($path, $lines, [Text.UTF8Encoding]::new($false))
}
function Write-JsonFile([string]$path, $value) {
    Write-LinesFile $path @(($value | ConvertTo-Json -Depth 12))
}
function Get-Text([string]$path) { return [IO.File]::ReadAllText($path) }
function Set-Text([string]$path, [string]$text) { [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false)) }
function Copy-Fixture([string]$name, [string]$target) {
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    Copy-Item -LiteralPath (Join-Path $fixtures $name) -Destination $target -Recurse -Force
    return $target
}
function New-FixtureCopy([string]$name) {
    $target = Join-Path $inputs $name
    return (Copy-Fixture -name $name -target $target)
}
function New-FixtureVariant([string]$fixtureName, [string]$copyName) {
    $target = Join-Path $inputs $copyName
    return (Copy-Fixture -name $fixtureName -target $target)
}
function Replace-InFile([string]$path, [string]$old, [string]$new) {
    $text = Get-Text $path
    if (-not $text.Contains($old)) { throw ('Pattern missing in ' + $path + ': ' + $old) }
    Set-Text $path $text.Replace($old, $new)
}
function Remove-MatchingLines([string]$path, [string]$pattern) {
    $lines = @([IO.File]::ReadAllLines($path))
    $kept = @($lines | Where-Object { $_ -notmatch $pattern })
    if ($kept.Count -eq $lines.Count) { throw ('No line matched in ' + $path + ': ' + $pattern) }
    Write-LinesFile $path $kept
}
function Insert-LineAfter([string]$path, [string]$pattern, [string]$line) {
    $lines = @([IO.File]::ReadAllLines($path))
    $out = [Collections.Generic.List[string]]::new()
    $inserted = $false
    foreach ($entry in $lines) {
        $out.Add($entry)
        if (-not $inserted -and $entry -match $pattern) { $out.Add($line); $inserted = $true }
    }
    if (-not $inserted) { throw ('Insert pattern missing in ' + $path + ': ' + $pattern) }
    Write-LinesFile $path $out.ToArray()
}
function Get-Evidence([string]$native) {
    return (Get-FiveFloorReproEvidence -NativeRun $native -Out $native)
}
. $helperPath

# ---------------------------------------------------------------- G1 criteria
function Invoke-CriteriaSection {
    $S = 'criteria'
    # positive: 238 and 253 replay PASS_ACCEPTANCE, out-of-leg warp does not block PASS
    $c238 = New-FixtureCopy 'success-238'
    $e238 = Get-Evidence $c238
    Assert-Check $S ($e238.verdict -eq 'PASS_ACCEPTANCE') 'positive-238-verdict' ([string]$e238.verdict)
    Assert-Check $S ([bool]$e238.reproPrecondition.passed) 'positive-238-precondition'
    Assert-Check $S ([bool]$e238.routeAdjacent.A -and [bool]$e238.routeAdjacent.B) 'positive-238-route-adjacent'
    Assert-Check $S (@($e238.floor4RouteNames.A) -contains 'Connector_SpookyCatacomb_002') 'positive-238-route-connector'
    Assert-Check $S ($e238.egress -eq 'Exit_Room_Basic') 'positive-238-egress'
    Assert-Check $S ([int]$e238.warpCount -eq 0 -and @($e238.warpEventsAll).Count -ge 1) 'positive-238-out-of-leg-warp-recorded'
    Assert-Check $S ([int]$e238.floor4FingerprintVariants.Count -ge 1) 'positive-238-residual-variant-recorded'
    $c253 = New-FixtureCopy 'success-253'
    $e253 = Get-Evidence $c253
    Assert-Check $S ($e253.verdict -eq 'PASS_ACCEPTANCE') 'positive-253-verdict' ([string]$e253.verdict)
    Assert-Check $S ([bool]$e253.reproPrecondition.passed) 'positive-253-precondition'
    Assert-Check $S ($e253.egress -eq 'Exit_Room_Basic') 'positive-253-egress'
    Assert-Check $S (@($e253.floor4FingerprintVariants).Count -ge 1) 'positive-253-residual-variant-recorded'
    # sha is recorded but is not an equivalence key: different shas, same precondition PASS
    Assert-Check $S ($e238.floor4Sha.A -ne '' -and $e253.floor4Sha.A -ne '' -and $e238.floor4Sha.A -ne $e253.floor4Sha.A) 'positive-sha-differs'
    Assert-Check $S ([bool]$e238.reproPrecondition.passed -and [bool]$e253.reproPrecondition.passed) 'positive-sha-not-equivalence-key'

    # positive: K-doc failure signature (synthetic fixture; window uses line delta, not receipt elapsedMs)
    $k = New-FixtureCopy 'failure-kdoc'
    $ek = Get-Evidence $k
    Assert-Check $S ($ek.verdict -eq 'FAIL_SIGNATURE') 'failure-verdict' ([string]$ek.verdict)
    Assert-Check $S ([bool]$ek.failureSignature.complete) 'failure-complete'
    Assert-Check $S ($ek.failureSignature.kind -eq 'walk-room-deadline') 'failure-kind'
    Assert-Check $S ($ek.failureSignature.phase -eq 'boss-approach') 'failure-phase'
    Assert-Check $S ($ek.failureSignature.floor -eq 4) 'failure-floor'
    Assert-Check $S ($ek.failureSignature.sourceRoom -eq 'Hollow_Wizards_First_Rule_001') 'failure-source-room'
    Assert-Check $S ($ek.failureSignature.targetRoom -eq 'Connector_SpookyCatacomb_002') 'failure-target-room'
    Assert-Check $S ([int]$ek.failureSignature.deadlineSeconds -eq 75) 'failure-deadline-75'
    Assert-Check $S ($null -ne $ek.failureSignature.windowSeconds -and [math]::Abs([double]$ek.failureSignature.windowSeconds - 75.0) -lt 0.001) 'failure-window-75s' ([string]$ek.failureSignature.windowSeconds)
    Assert-Check $S ([int]$ek.failureSignature.elapsedMsLeg -eq 91234) 'failure-leg-elapsed-recorded-only'
    Assert-Check $S ($ek.failureSignature.exceptionText.Contains('Combat native room walk Connector_SpookyCatacomb_002')) 'failure-exception-text'
    Assert-Check $S ($ek.failureSignature.stop -eq '(168.5, 112.1)' -and -not [bool]$ek.failureSignature.stopMismatch) 'failure-stop'
    Assert-Check $S ($ek.failureSignature.nextPoint -eq '(168.5, 111.5)') 'failure-next-point'
    Assert-Check $S (-not [bool]$ek.reproPrecondition.passed) 'failure-precondition-missing-core'

    # negative: seed mismatch
    $n = New-FixtureVariant 'success-238' 'n01-seed'
    Replace-InFile (Join-Path $n 'result.json') '892748981' '892748982'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'UNCOVERED') 'neg-seed-verdict' ([string]$e.verdict)
    Assert-Check $S (@($e.reproPrecondition.mismatchKeys) -contains 'run-seed-mismatch') 'neg-seed-reason'
    # negative: rooms mismatch
    $n = New-FixtureVariant 'success-238' 'n02-rooms'
    Replace-InFile (Join-Path $n 'A/player.log.txt') 'seed=892780657 rooms=25 bytes=' 'seed=892780657 rooms=27 bytes='
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'UNCOVERED') 'neg-rooms-verdict'
    Assert-Check $S (@($e.reproPrecondition.mismatchKeys) -contains 'floor4-rooms-mismatch') 'neg-rooms-reason'
    # negative: fingerprint mismatch
    $n = New-FixtureVariant 'success-238' 'n03-fingerprint'
    Replace-InFile (Join-Path $n 'A/player.log.txt') 'layout=95FF9A49' 'layout=95FF9A48'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'UNCOVERED') 'neg-fingerprint-verdict'
    Assert-Check $S (@($e.reproPrecondition.mismatchKeys) -contains 'fingerprint-mismatch') 'neg-fingerprint-reason'
    # negative: residual fingerprint only (settled line removed on B)
    $n = New-FixtureVariant 'success-238' 'n04-residual-only'
    Remove-MatchingLines (Join-Path $n 'B/player.log.txt') 'loading=1'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -ne 'PASS_ACCEPTANCE') 'neg-residual-not-pass' ([string]$e.verdict)
    Assert-Check $S (@($e.reproPrecondition.missingKeys) -contains 'fingerprint-B-settled-missing') 'neg-residual-missing-settled'
    # negative: route lacks the Connector step (both roles)
    $n = New-FixtureVariant 'success-238' 'n05-route-missing'
    Remove-MatchingLines (Join-Path $n 'A/realplay.log.txt') 'name=Connector_SpookyCatacomb_002'
    Remove-MatchingLines (Join-Path $n 'B/realplay.log.txt') 'name=Connector_SpookyCatacomb_002'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'BYPASSED') 'neg-route-missing-bypassed' ([string]$e.verdict)
    Assert-Check $S ((@($e.verdictDetail) -join '|').Contains('route-target-room-missing')) 'neg-route-missing-detail'
    # negative: route order reversed (Wizards/Connector step numbers swapped on both roles)
    $n = New-FixtureVariant 'success-238' 'n06-route-order'
    foreach ($role in @('A','B')) {
        $rolePath = Join-Path $n ($role + '/realplay.log.txt')
        Replace-InFile $rolePath 'COMBAT-ROOM floor=4 step=3 name=Hollow_Wizards_First_Rule_001' 'COMBAT-ROOM floor=4 step=4 name=Hollow_Wizards_First_Rule_001'
        Replace-InFile $rolePath 'COMBAT-ROOM floor=4 step=4 name=Connector_SpookyCatacomb_002' 'COMBAT-ROOM floor=4 step=3 name=Connector_SpookyCatacomb_002'
    }
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'UNCOVERED') 'neg-route-order-verdict' ([string]$e.verdict)
    Assert-Check $S (@($e.reproPrecondition.mismatchKeys) -contains 'route-order-wrong') 'neg-route-order-reason'
    # negative: warp inside the target leg
    $n = New-FixtureVariant 'success-238' 'n07-warp-in-leg'
    Insert-LineAfter (Join-Path $n 'A/realplay.log.txt') 'step=3 name=Hollow_Wizards_First_Rule_001' '749.00 COMBAT-WALK-WARP room=Hollow_Wizards_First_Rule_001 from=(168.5, 112.1) to=(168.5, 111.5) goal=(168.5, 111.5) reason=stuck seconds=8.0 warps=1'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'BYPASSED') 'neg-warp-bypassed' ([string]$e.verdict)
    Assert-Check $S ([int]$e.warpCount -ge 1) 'neg-warp-counted'
    # negative: route-noskip marker
    $n = New-FixtureVariant 'success-238' 'n08-noskip'
    Insert-LineAfter (Join-Path $n 'A/realplay.log.txt') 'step=4 name=Connector_SpookyCatacomb_002' '750.00 COMBAT-ROUTE-NOSKIP room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001 reason=must-visit'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'BYPASSED') 'neg-noskip-bypassed' ([string]$e.verdict)
    # negatives: 75 s window 60 s and 120 s must not be accepted as the signature
    $n = New-FixtureVariant 'failure-kdoc' 'n09-window-60'
    Replace-InFile (Join-Path $n 'A/realplay.log.txt') '805.00 COMBAT-WALK-FAILED' '790.00 COMBAT-WALK-FAILED'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'INVALID') 'neg-window-60-invalid' ([string]$e.verdict)
    Assert-Check $S ([bool]$e.failureClaimed -and -not [bool]$e.failureSignature.complete) 'neg-window-60-incomplete'
    $n = New-FixtureVariant 'failure-kdoc' 'n10-window-120'
    Replace-InFile (Join-Path $n 'A/realplay.log.txt') '805.00 COMBAT-WALK-FAILED' '850.00 COMBAT-WALK-FAILED'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'INVALID') 'neg-window-120-invalid' ([string]$e.verdict)
    # negative: failure claimed but the walk line removed
    $n = New-FixtureVariant 'failure-kdoc' 'n11-no-walk-line'
    Remove-MatchingLines (Join-Path $n 'A/realplay.log.txt') 'COMBAT-WALK-FAILED'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'INVALID') 'neg-no-walk-line-invalid' ([string]$e.verdict)
    # negative: room/target swapped (the a1 fixture direction) must not be a valid signature
    $n = New-FixtureVariant 'failure-kdoc' 'n12-swapped'
    Replace-InFile (Join-Path $n 'A/realplay.log.txt') 'COMBAT-WALK-FAILED reason=room-deadline room=Hollow_Wizards_First_Rule_001 target=Connector_SpookyCatacomb_002' 'COMBAT-WALK-FAILED reason=room-deadline room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'INVALID') 'neg-swapped-invalid' ([string]$e.verdict)
    Assert-Check $S (@($e.missingSources) -contains 'failure-signature:reversed-walk-room-target') 'neg-swapped-reversed-flag'
    # negative: no logs / no result at all -> INVALID (never a PASS, never a crash)
    $empty = Join-Path $inputs 'n13-empty'
    $null = New-Item -ItemType Directory -Path $empty
    $e = Get-Evidence $empty
    Assert-Check $S ($e.verdict -eq 'INVALID') 'neg-empty-invalid' ([string]$e.verdict)
    # negative: runner timeout marker -> ENV
    $n = New-FixtureVariant 'failure-kdoc' 'n14-env'
    Replace-InFile (Join-Path $n 'runner.log.txt') 'REJECTED PROBE_FAILED A: FAIL System.TimeoutException: Combat native room walk Connector_SpookyCatacomb_002' 'REJECTED PROBE_FAILED A: TIMEDOUT A'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'ENV') 'neg-runner-timeout-env' ([string]$e.verdict)
    # never-end-the-caller: missing path / empty arguments still return an object
    $e = Get-FiveFloorReproEvidence -NativeRun 'Z:\missing-245-b1' -Out ''
    Assert-Check $S ($null -ne $e -and $e.verdict -eq 'INVALID') 'never-throw-missing-path' ([string]$e.verdict)
    $e = Get-FiveFloorReproEvidence -NativeRun '' -Out ''
    Assert-Check $S ($null -ne $e -and $e.verdict -eq 'INVALID') 'never-throw-empty-path'

    # mutants: baseline checker must pass; every mutant must be rejected
    $checkerPath = Join-Path $Out 'mutant-check.ps1'
    Set-Text $checkerPath $mutantCheckerText
    $pwsh = (Get-Process -Id $PID).Path
    if ([string]::IsNullOrWhiteSpace($pwsh) -or -not (Test-Path -LiteralPath $pwsh)) { $pwsh = (Get-Command pwsh -ErrorAction Stop).Source }
    $baselineRoot = Join-Path $Out 'mutants/baseline-root'
    $null = New-Item -ItemType Directory -Path $baselineRoot -Force
    & $pwsh -NoProfile -File $checkerPath -Helper $helperPath -Fixtures $fixtures -Root $baselineRoot | Out-Host
    Assert-Check $S ($LASTEXITCODE -eq 0) 'mutant-baseline-passes' ([string]$LASTEXITCODE)
    $helperText = Get-Text $helperPath
    $mutantResults = [Collections.Generic.List[object]]::new()
    foreach ($mutation in $mutantDefinitions) {
        if (-not $helperText.Contains($mutation.old)) {
            $checks.Add([pscustomobject]@{ section = $S; name = ('mutant-pattern-missing:' + $mutation.name); ok = $false; detail = 'pattern' })
            $failures.Add($S + ':mutant-pattern-missing:' + $mutation.name)
            continue
        }
        $text = $helperText.Replace($mutation.old, $mutation.new)
        if ($text -eq $helperText) { $failures.Add($S + ':mutant-no-change:' + $mutation.name); continue }
        $mutantPath = Join-Path $Out ('mutants/' + $mutation.name + '.ps1')
        Set-Text $mutantPath $text
        $root = Join-Path $Out ('mutants/' + $mutation.name + '-root')
        $null = New-Item -ItemType Directory -Path $root -Force
        & $pwsh -NoProfile -File $checkerPath -Helper $mutantPath -Fixtures $fixtures -Root $root | Out-Host
        $exit = $LASTEXITCODE
        Assert-Check $S ($exit -ne 0) ('mutant-rejected:' + $mutation.name) ([string]$exit)
        $mutantResults.Add([pscustomobject]@{ name = $mutation.name; exitCode = $exit; rejected = ($exit -ne 0) })
    }
    return $mutantResults
}

# ---------------------------------------------------------------- G2 replay
function Invoke-ReplaySection {
    $S = 'replay'
    $c238 = New-FixtureVariant 'success-238' 'replay-238'
    $e238 = Get-Evidence $c238
    Assert-Check $S ([long]$e238.runSeed -eq 892748981) '238-run-seed'
    Assert-Check $S ([long]$e238.floor4Seed -eq 892780657) '238-floor4-seed'
    Assert-Check $S ([int]$e238.floor4Rooms -eq 25) '238-floor4-rooms'
    Assert-Check $S ($e238.reproPrecondition.observed.fingerprintA -eq '95FF9A49') '238-fingerprint-a'
    Assert-Check $S ($e238.reproPrecondition.observed.fingerprintB -eq '95FF9A49') '238-fingerprint-b'
    Assert-Check $S ([bool]$e238.reproPrecondition.observed.fingerprintsAgree) '238-fingerprints-agree'
    Assert-Check $S ([bool]$e238.reproPrecondition.passed) '238-precondition'
    Assert-Check $S ($e238.floor4Sha.A -eq 'EDA614B84D8ADA9CBDC470D12470C7F08003967A04BF9939915DD1D179A99B0D') '238-sha-recorded'
    Assert-Check $S ($e238.floor4RouteNames.A[2] -eq 'Hollow_Wizards_First_Rule_001' -and $e238.floor4RouteNames.A[3] -eq 'Connector_SpookyCatacomb_002') '238-route-step3-4'
    Assert-Check $S ($e238.egress -eq 'Exit_Room_Basic' -and $e238.egressSource -eq 'FULLRUN boss-egress PASS floor=4') '238-egress-source'
    Assert-Check $S ($e238.progressionPassLine.Contains('PROGRESSION PASS floors=5 departures=4')) '238-pass-line'
    Assert-Check $S ([bool]$e238.floor4Depart.A -and [bool]$e238.floor4Depart.B) '238-departures'
    Assert-Check $S ($e238.verdict -eq 'PASS_ACCEPTANCE') '238-verdict'
    Assert-Check $S (@($e238.warpEventsAll).Count -ge 1 -and [int]$e238.warpCount -eq 0) '238-warp-outside-target-leg'

    $c253 = New-FixtureVariant 'success-253' 'replay-253'
    $e253 = Get-Evidence $c253
    Assert-Check $S ([long]$e253.runSeed -eq 892748981) '253-run-seed'
    Assert-Check $S ([long]$e253.floor4Seed -eq 892780657) '253-floor4-seed'
    Assert-Check $S ([int]$e253.floor4Rooms -eq 25) '253-floor4-rooms'
    Assert-Check $S ([bool]$e253.reproPrecondition.observed.fingerprintsAgree) '253-fingerprints-agree'
    Assert-Check $S ([bool]$e253.reproPrecondition.passed) '253-precondition'
    Assert-Check $S ($e253.floor4Sha.A -eq 'E01859DC9AEFA699A818AC45E2EAA814CC9CF0F588FC62B065D09850D48116F9') '253-sha-recorded'
    Assert-Check $S ($e253.floor4Sha.A -ne $e238.floor4Sha.A) 'sha-differs-across-runs'
    Assert-Check $S ($e253.egress -eq 'Exit_Room_Basic') '253-egress'
    Assert-Check $S ($e253.verdict -eq 'PASS_ACCEPTANCE') '253-verdict'
    $variant253 = @($e253.floor4FingerprintVariants)
    Assert-Check $S ($variant253.Count -ge 1 -and @($variant253 | Where-Object { [int]$_.rooms -eq 27 -and [string]$_.layout -eq '5EC59177' }).Count -ge 1) '253-residual-variant'
    Assert-Check $S ($e253.floor4Fingerprint -eq '95FF9A49') '253-settled-fingerprint'

    # replay negatives: missing Connector -> BYPASSED; swapped order -> UNCOVERED; residual-only -> not PASS
    $n = New-FixtureVariant 'success-238' 'replay-missing-connector'
    Remove-MatchingLines (Join-Path $n 'A/realplay.log.txt') 'name=Connector_SpookyCatacomb_002'
    Remove-MatchingLines (Join-Path $n 'B/realplay.log.txt') 'name=Connector_SpookyCatacomb_002'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'BYPASSED') 'replay-missing-connector-bypassed'
    $n = New-FixtureVariant 'success-238' 'replay-order-swapped'
    foreach ($role in @('A','B')) {
        $rolePath = Join-Path $n ($role + '/realplay.log.txt')
        Replace-InFile $rolePath 'COMBAT-ROOM floor=4 step=3 name=Hollow_Wizards_First_Rule_001' 'COMBAT-ROOM floor=4 step=4 name=Hollow_Wizards_First_Rule_001'
        Replace-InFile $rolePath 'COMBAT-ROOM floor=4 step=4 name=Connector_SpookyCatacomb_002' 'COMBAT-ROOM floor=4 step=3 name=Connector_SpookyCatacomb_002'
    }
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -eq 'UNCOVERED') 'replay-order-swapped-uncovered'
    $n = New-FixtureVariant 'success-238' 'replay-residual-only'
    Remove-MatchingLines (Join-Path $n 'B/player.log.txt') 'loading=1'
    $e = Get-Evidence $n
    Assert-Check $S ($e.verdict -ne 'PASS_ACCEPTANCE') 'replay-residual-only-not-pass'
}

# ---------------------------------------------------------------- G3 static
function Invoke-StaticSection {
    $S = 'static'
    $wrapper = Get-Text $wrapperPath
    $helperText = Get-Text $helperPath
    $harnessText = Get-Text $PSCommandPath
    Assert-Check $S ($wrapper.Contains('[Math]::Min(1800, [Math]::Max(360, ($Floors * $Seconds) + 180 + (2 * $FoyerDwell)))')) 'timeout-formula-unchanged'
    Assert-Check $S ($wrapper.Contains("'-CameraView','room'")) 'argv-camera-room'
    Assert-Check $S ($wrapper.Contains("'-ClockSource','product'")) 'argv-clock-source'
    Assert-Check $S ($wrapper.Contains("'-GraphicsBackend','native'")) 'argv-graphics-native'
    Assert-Check $S ($wrapper.Contains("'-FloorProgression'")) 'argv-floor-progression'
    Assert-Check $S ($wrapper.Contains('failureEvidence = $null')) 'pass-path-evidence-null'
    Assert-Check $S (([regex]::Matches($wrapper, 'Get-FloorProgressionFailureEvidence').Count) -ge 4) 'four-failure-branches-kept'
    Assert-Check $S ($wrapper.Contains('. (Join-Path $PSScriptRoot ''../support/FiveFloorReproEvidence.ps1'')')) 'helper-dot-sourced'
    Assert-Check $S (([regex]::Matches($wrapper, 'Update-FiveFloorReproReceipt').Count) -ge 6) 'helper-called-on-pass-and-failure'
    foreach ($field in @('runSeed','floor4Seed','floor4Rooms','floor4Fingerprint','floor4Route','warpEvents','reproPrecondition','failureSignature')) {
        Assert-Check $S ($wrapper.Contains($field)) ('r5-field-' + $field)
    }
    Assert-Check $S ($wrapper.Contains("cameraView = 'room'")) 'camera-view-room-kept'
    Assert-Check $S (-not $helperText.Contains(('Start' + '-Process'))) 'helper-no-start-process'
    Assert-Check $S (-not $helperText.Contains(('Launch' + 'Game'))) 'helper-no-game-launch'
    Assert-Check $S (-not $helperText.Contains('Set-Content')) 'helper-no-set-content'
    Assert-Check $S (-not $helperText.Contains('throw')) 'helper-never-throws'
    Assert-Check $S (-not $helperText.Contains('Remove-Item')) 'helper-read-only'
    Assert-Check $S ($helperText.Contains('windowMinSeconds = 70.0') -and $helperText.Contains('windowMaxSeconds = 80.0')) 'window-bounds-frozen'
    Assert-Check $S ($helperText.Contains('deadlineSeconds = 75')) 'deadline-frozen'
    Assert-Check $S ($helperText.Contains('elapsedMsLeg') -and $helperText.Contains('windowSeconds')) 'window-not-from-receipt-elapsed'
    $combat = Get-Text (Join-Path $testsRoot 'RealPlayCombat.cs')
    Assert-Check $S ($combat.Contains('+ 75f')) 'walk-room-deadline-75s-code'
    Assert-Check $S ($combat.Contains('+ 180f')) 'fight-timeout-180s-code'
    Assert-Check $S (-not $harnessText.Contains(('Start' + '-Process'))) 'harness-no-start-process'
    Assert-Check $S (-not $harnessText.Contains(('Launch' + 'Game'))) 'harness-no-game-launch'
    Assert-Check $S (-not $harnessText.Contains(('run_real' + '_play_probe'))) 'harness-no-native-runner'
    # fixture sanitisation: no local paths / accounts / pids
    $bad = [Collections.Generic.List[string]]::new()
    foreach ($file in @(Get-ChildItem -LiteralPath $fixtures -Recurse -File)) {
        $text = Get-Text $file.FullName
        if ($text -match 'G:\|C:\|Users\|AppData|pidd+') { $bad.Add($file.Name) }
    }
    Assert-Check $S ($bad.Count -eq 0) 'fixtures-sanitized' (($bad -join ','))
    # PS parse of the three scripts
    $parseResults = [Collections.Generic.List[object]]::new()
    foreach ($file in @($helperPath, $wrapperPath, $PSCommandPath)) {
        $parseErrors = $null
        $tokens = $null
        $null = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$tokens, [ref]$parseErrors)
        $messages = @($parseErrors | ForEach-Object { $_.Message })
        $parseResults.Add([pscustomobject]@{ file = $file; errors = $messages.Count; messages = $messages })
    }
    Write-JsonFile (Join-Path $Out 'parse.json') ([pscustomobject]@{ parsedAtUtc = (Get-Date).ToUniversalTime().ToString('o'); files = @($parseResults) })
    Assert-Check $S (@($parseResults | Where-Object { $_.errors -ne 0 }).Count -eq 0) 'ps-parse-clean'
}

# ---------------------------------------------------------------- helper mutants + checker script
$mutantDefinitions = @(
    @{ name = 'm01-window-min-60'; old = '    windowMinSeconds = 70.0'; new = '    windowMinSeconds = 60.0' },
    @{ name = 'm02-window-max-120'; old = '    windowMaxSeconds = 80.0'; new = '    windowMaxSeconds = 120.0' },
    @{ name = 'm03-first-fingerprint-wins'; old = '        $settledB = @($fpB | Where-Object { $_.rooms -eq $D.floor4Rooms -and $_.loading -eq 1 }) | Select-Object -Last 1'; new = '        $settledB = @($fpB | Select-Object -First 1)' },
    @{ name = 'm04-ignore-target-leg-warp'; old = '                    if ($warpIndex -ge $start -and $warpIndex -lt $end) {'; new = '                    if ($false) {' },
    @{ name = 'm05-ignore-bypass'; old = '        $bypass = ($targetLegWarps.Count -gt 0) -or'; new = '        $bypass = ($false) -or' },
    @{ name = 'm06-ignore-route-noskip'; old = '                if ($text -match ''COMBAT-ROUTE-NOSKIP '') { $noskip.Add('; new = '                if ($false) { $noskip.Add(' },
    @{ name = 'm07-ignore-failure-target'; old = '            $targetOk = ($signature.targetRoom -ceq $D.routeTo)'; new = '            $targetOk = $true' },
    @{ name = 'm08-ignore-exception-text'; old = '            $exceptionOk = ($exceptionText.Contains($D.routeTo))'; new = '            $exceptionOk = $true' },
    @{ name = 'm09-ignore-run-seed-mismatch'; old = '        elseif ([long]$evidence.runSeed -ne [long]$D.runSeed) {'; new = '        elseif ($false) {' },
    @{ name = 'm10-ignore-missing-connector'; old = '            ($routeExists -and $routeTargetMissing)'; new = '            ($false)' }
)

$mutantCheckerText = @'
param(
    [Parameter(Mandatory)][string]$Helper,
    [Parameter(Mandatory)][string]$Fixtures,
    [Parameter(Mandatory)][string]$Root
)
$ErrorActionPreference = 'Stop'
. $Helper
$script:failed = 0
function Check([bool]$condition, [string]$name) {
    if (-not $condition) { Write-Output ('FAIL ' + $name); $script:failed++ }
}
function Copy-Fixture([string]$name, [string]$target) {
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    Copy-Item -LiteralPath (Join-Path $Fixtures $name) -Destination $target -Recurse -Force
    return $target
}
function Get-Evidence([string]$native) { return (Get-FiveFloorReproEvidence -NativeRun $native -Out $native) }
function Replace-InFile([string]$path, [string]$old, [string]$new) {
    $text = [IO.File]::ReadAllText($path)
    if (-not $text.Contains($old)) { throw ('Pattern missing in ' + $path) }
    [IO.File]::WriteAllText($path, $text.Replace($old, $new), [Text.UTF8Encoding]::new($false))
}
function Remove-MatchingLines([string]$path, [string]$pattern) {
    $lines = @([IO.File]::ReadAllLines($path))
    $kept = @($lines | Where-Object { $_ -notmatch $pattern })
    if ($kept.Count -eq $lines.Count) { throw ('No line matched in ' + $path) }
    [IO.File]::WriteAllLines($path, $kept, [Text.UTF8Encoding]::new($false))
}
function Insert-LineAfter([string]$path, [string]$pattern, [string]$line) {
    $lines = @([IO.File]::ReadAllLines($path))
    $out = New-Object System.Collections.Generic.List[string]
    $inserted = $false
    foreach ($entry in $lines) {
        $out.Add($entry)
        if (-not $inserted -and $entry -match $pattern) { $out.Add($line); $inserted = $true }
    }
    if (-not $inserted) { throw ('Insert pattern missing in ' + $path) }
    [IO.File]::WriteAllLines($path, $out, [Text.UTF8Encoding]::new($false))
}

# 238 positive
$d = Copy-Fixture 'success-238' (Join-Path $Root 'c238')
$e = Get-Evidence $d
Check ($e.verdict -eq 'PASS_ACCEPTANCE') 'c238-verdict'
Check ([bool]$e.reproPrecondition.passed) 'c238-precondition'
# 253 positive (residual fingerprint row on B must be ignored)
$d = Copy-Fixture 'success-253' (Join-Path $Root 'c253')
$e = Get-Evidence $d
Check ($e.verdict -eq 'PASS_ACCEPTANCE') 'c253-verdict'
Check ($e.floor4Fingerprint -eq '95FF9A49') 'c253-settled'
# K failure signature
$d = Copy-Fixture 'failure-kdoc' (Join-Path $Root 'k')
$e = Get-Evidence $d
Check ($e.verdict -eq 'FAIL_SIGNATURE') 'k-verdict'
Check ($null -ne $e.failureSignature.windowSeconds -and [math]::Abs([double]$e.failureSignature.windowSeconds - 75.0) -lt 0.001) 'k-window'
# K with receipt deadline zero: the frozen 75 s must come from the declaration
$d = Copy-Fixture 'failure-kdoc' (Join-Path $Root 'k-deadline0')
Replace-InFile (Join-Path $d 'A/floor-progression.json') '"failureDeadlineSeconds": 75' '"failureDeadlineSeconds": 0'
$e = Get-Evidence $d
Check ([int]$e.failureSignature.deadlineSeconds -eq 75) 'k-deadline-literal'
Check ($e.verdict -eq 'FAIL_SIGNATURE') 'k-deadline0-verdict'
# warp in target leg -> BYPASSED
$d = Copy-Fixture 'success-238' (Join-Path $Root 'warp')
Insert-LineAfter (Join-Path $d 'A/realplay.log.txt') 'step=3 name=Hollow_Wizards_First_Rule_001' '749.00 COMBAT-WALK-WARP room=Hollow_Wizards_First_Rule_001 from=(168.5, 112.1) to=(168.5, 111.5) goal=(168.5, 111.5) reason=stuck seconds=8.0 warps=1'
$e = Get-Evidence $d
Check ($e.verdict -eq 'BYPASSED') 'warp-bypassed'
# route-noskip -> BYPASSED
$d = Copy-Fixture 'success-238' (Join-Path $Root 'noskip')
Insert-LineAfter (Join-Path $d 'A/realplay.log.txt') 'step=4 name=Connector_SpookyCatacomb_002' '750.00 COMBAT-ROUTE-NOSKIP room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001 reason=must-visit'
$e = Get-Evidence $d
Check ($e.verdict -eq 'BYPASSED') 'noskip-bypassed'
# 60 s and 120 s windows -> INVALID
$d = Copy-Fixture 'failure-kdoc' (Join-Path $Root 'w60')
Replace-InFile (Join-Path $d 'A/realplay.log.txt') '805.00 COMBAT-WALK-FAILED' '790.00 COMBAT-WALK-FAILED'
$e = Get-Evidence $d
Check ($e.verdict -eq 'INVALID') 'window-60-invalid'
$d = Copy-Fixture 'failure-kdoc' (Join-Path $Root 'w120')
Replace-InFile (Join-Path $d 'A/realplay.log.txt') '805.00 COMBAT-WALK-FAILED' '850.00 COMBAT-WALK-FAILED'
$e = Get-Evidence $d
Check ($e.verdict -eq 'INVALID') 'window-120-invalid'
# seed mismatch -> UNCOVERED
$d = Copy-Fixture 'success-238' (Join-Path $Root 'seed')
Replace-InFile (Join-Path $d 'result.json') '892748981' '892748982'
$e = Get-Evidence $d
Check ($e.verdict -eq 'UNCOVERED') 'seed-mismatch-uncovered'
# missing Connector -> BYPASSED
$d = Copy-Fixture 'success-238' (Join-Path $Root 'noconnector')
Remove-MatchingLines (Join-Path $d 'A/realplay.log.txt') 'name=Connector_SpookyCatacomb_002'
Remove-MatchingLines (Join-Path $d 'B/realplay.log.txt') 'name=Connector_SpookyCatacomb_002'
$e = Get-Evidence $d
Check ($e.verdict -eq 'BYPASSED') 'missing-connector-bypassed'
# failure target other than Connector -> INVALID (target token is part of the signature)
$d = Copy-Fixture 'failure-kdoc' (Join-Path $Root 'wrong-target')
Replace-InFile (Join-Path $d 'A/realplay.log.txt') 'COMBAT-WALK-FAILED reason=room-deadline room=Hollow_Wizards_First_Rule_001 target=Connector_SpookyCatacomb_002' 'COMBAT-WALK-FAILED reason=room-deadline room=Hollow_Wizards_First_Rule_001 target=Hollow_AG&D_Room_011'
$e = Get-Evidence $d
Check ($e.verdict -eq 'INVALID') 'wrong-target-invalid'
# swapped room/target -> INVALID
$d = Copy-Fixture 'failure-kdoc' (Join-Path $Root 'swapped')
Replace-InFile (Join-Path $d 'A/realplay.log.txt') 'COMBAT-WALK-FAILED reason=room-deadline room=Hollow_Wizards_First_Rule_001 target=Connector_SpookyCatacomb_002' 'COMBAT-WALK-FAILED reason=room-deadline room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001'
$e = Get-Evidence $d
Check ($e.verdict -eq 'INVALID') 'swapped-invalid'
# exception text removed -> INVALID
$d = Copy-Fixture 'failure-kdoc' (Join-Path $Root 'noexception')
Remove-Item -LiteralPath (Join-Path $d 'runner.log.txt') -Force
$e = Get-Evidence $d
Check ($e.verdict -eq 'INVALID') 'no-exception-invalid'
if ($script:failed -gt 0) { exit 1 }
exit 0
'@

# ---------------------------------------------------------------- run selected sections
$runCriteria = ($Section -eq 'All' -or $Section -eq 'criteria')
$runReplay = ($Section -eq 'All' -or $Section -eq 'replay')
$runStatic = ($Section -eq 'All' -or $Section -eq 'static')
$mutantResults = @()
if ($runCriteria) { $mutantResults = @(Invoke-CriteriaSection) }
if ($runReplay) { Invoke-ReplaySection }
if ($runStatic) { Invoke-StaticSection }

# ---------------------------------------------------------------- summary
$manifest = [Collections.Generic.List[object]]::new()
foreach ($file in @($helperPath, $wrapperPath, $PSCommandPath)) {
    $relative = [IO.Path]::GetRelativePath($project, $file)
    $manifest.Add([pscustomobject]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $file).Hash })
}
foreach ($file in @(Get-ChildItem -LiteralPath $fixtures -Recurse -File | Sort-Object FullName)) {
    $relative = [IO.Path]::GetRelativePath($project, $file.FullName)
    $manifest.Add([pscustomobject]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash })
}
$manifestText = (@($manifest | ForEach-Object { $_.path + ':' + $_.sha256 }) -join ([string][char]10))
$sha = [Security.Cryptography.SHA256]::Create()
$testsRootSha = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($manifestText)))).Replace('-', '')
$summary = [ordered]@{
    schema = 1
    mode = 'FiveFloorReproCriteriaOffline'
    nativeUnityExecution = $false
    section = $Section
    invokedFrom = $PWD.Path
    testsRoot = $testsRoot
    project = $project
    testsRootSha = $testsRootSha
    helper = $helperPath
    helperSha256 = (Get-FileHash -LiteralPath $helperPath).Hash
    wrapperSha256 = (Get-FileHash -LiteralPath $wrapperPath).Hash
    harnessSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    fixturesRoot = $fixtures
    manifest = @($manifest)
    mutantCount = @($mutantResults).Count
    mutants = @($mutantResults)
    checkCount = $checks.Count
    failedChecks = @($failures)
    checks = @($checks)
    passed = ($failures.Count -eq 0)
    completedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
}
$summary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'summary.json') -Encoding utf8NoBOM
if ($failures.Count -gt 0) {
    Write-Host ('FAILED ' + $failures.Count + ' check(s); summary=' + (Join-Path $Out 'summary.json'))
    exit 1
}
Write-Host ('PASS five-floor repro criteria (' + $Section + '); checks=' + $checks.Count + '; summary=' + (Join-Path $Out 'summary.json'))
exit 0
