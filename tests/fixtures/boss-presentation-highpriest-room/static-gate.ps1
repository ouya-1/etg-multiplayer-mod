#Requires -Version 7.0
# Offline compliance + read-only gate for the #89 High Priest named boss fixture.
# Reads fixture/route/wrapper/observer only; never launches the game, never writes build output.
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path,
    [string]$FixtureDir = $PSScriptRoot,
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $Root 'tests/ProbeBossRoutePlan.ps1')
$root = (Resolve-Path -LiteralPath $Root).Path
$fixtureDir = (Resolve-Path -LiteralPath $FixtureDir).Path
$id = Split-Path -Leaf $fixtureDir
$fixturePath = Join-Path $fixtureDir 'fixture.json'
$routePath = Join-Path $fixtureDir 'route.json'
$wrapperPath = Join-Path $fixtureDir 'run.ps1'
$config = Get-Content -LiteralPath $fixturePath -Raw | ConvertFrom-Json
$route = Get-Content -LiteralPath $routePath -Raw | ConvertFrom-Json
$wrapper = [IO.File]::ReadAllText($wrapperPath)
$observerName = 'RealPlayBossPresentation' + $config.bossType + '.cs'
$observer = [IO.File]::ReadAllText((Join-Path $fixtureDir $observerName))
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Has([string]$Text, [string]$Needle) { return $Text.Contains($Needle) }
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
# 1) ticket identity this fixture was generated for
Check 'test-id-matches-directory' ($config.testId -eq $id) ('fixture=' + $config.testId + ' dir=' + $id)
Check 'issue-is-89' ([int]$config.issue -eq 89) ([string]$config.issue)
Check 'boss-guid-32hex' ($config.bossGuid -match '^[a-f0-9]{32}$') ([string]$config.bossGuid)
Check 'boss-type-is-highpriest' ($config.bossType -eq 'HighPriest') ([string]$config.bossType)
Check 'target-floor-in-range' ([int]$config.targetFloor -ge 1 -and [int]$config.targetFloor -le 8) ([string]$config.targetFloor)
Check 'expected-room-nonempty' (-not [string]::IsNullOrWhiteSpace([string]$config.expectedRoom.name)) ([string]$config.expectedRoom.name)
Check 'mode-native-elevator' ($config.mode -eq 'native-elevator-direct-boss-room') ([string]$config.mode)
Check 'driver-files-observer-only' (
    @($config.driverFiles).Count -eq 1 -and
    [string]$config.driverFiles[0] -eq ('tests/fixtures/' + $id + '/' + $observerName)
) ([string]@($config.driverFiles) -join ',')
# 2) route v2 shape through the shared validator (shape + route.json equality + direct-spawn scan)
$planResult = $null
try {
    $planResult = Get-BossRoutePlan -FixturePath $fixturePath -RoutePlanPath $routePath -RepoRoot $root
    Check 'shared-validator-accepts' $true ('routePlanSha256=' + $planResult.RoutePlanSha256)
} catch {
    Check 'shared-validator-accepts' $false ([string]$_.Exception.Message)
}
Check 'route-kind-elevator-direct' ($route.kind -eq 'elevator-direct') ([string]$route.kind)
Check 'route-two-steps' (@($route.steps).Count -eq 2) ('count=' + @($route.steps).Count)
if (@($route.steps).Count -eq 2) {
    Check 'route-step-0-elevator' ($route.steps[0].kind -eq 'elevator' -and [int]$route.steps[0].expect.floor -eq [int]$config.targetFloor) ([string]$route.steps[0].kind)
    Check 'route-step-1-boss-door' ($route.steps[1].kind -eq 'boss-door' -and [string]$route.steps[1].expect.bossGuid -eq [string]$config.bossGuid) ([string]$route.steps[1].kind)
}
Check 'route-no-room-clears' (@($route.steps | Where-Object { $_.allowRoomClears -ne $false }).Count -eq 0) 'allowRoomClears=false on every step'
Check 'route-boss-door-step-1' ([int]$route.bossDoorStep -eq 1) ([string]$route.bossDoorStep)
Check 'route-gather-required' ($route.gatherRequired -eq $true) ([string]$route.gatherRequired)
Check 'route-save-advance-false' ($route.saveAdvance -eq $false) ([string]$route.saveAdvance)
Check 'route-multi-actor-false' ($route.multiActor -eq $false) ([string]$route.multiActor)
Check 'route-budget-bounded' ([int]$route.budgetSeconds -ge 60 -and [int]$route.budgetSeconds -le 3600) ([string]$route.budgetSeconds)
# 3) pinBossRoom / seed state (#86). Absent before #86 merges; consistent once present.
$pinProperty = $config.PSObject.Properties['pinBossRoom']
$seedProperty = $config.PSObject.Properties['seed']
if ($null -eq $pinProperty) {
    Check 'pin-state-consistent' $true 'pinBossRoom absent (#86 not merged; dependency in PREREG 6.3)'
} else {
    $pinOn = ($pinProperty.Value -eq $true)
    $seedOk = ($null -ne $seedProperty) -and ([int]$seedProperty.Value -ge 0)
    $seedText = 'absent'
    if ($null -ne $seedProperty) { $seedText = [string]$seedProperty.Value }
    Check 'pin-state-consistent' ((-not $pinOn) -or $seedOk) ('pinBossRoom=' + $pinProperty.Value + ' seed=' + $seedText)
}
# 4) wrapper expresses the same route and never advances the save / clears normal rooms
Check 'wrapper-forces-native-mode' ($wrapper.Contains("if (`$config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }")) 'run.ps1 mode guard'
Check 'wrapper-binds-target-floor' ($wrapper.Contains('BossRoomTargetFloor = [int]$config.targetFloor')) 'run.ps1 target floor'
Check 'wrapper-binds-route-plan' (($wrapper -match '(?m)^\s*RoutePlan\s*=\s*\$\(if\s*\(') -and $wrapper.Contains('$RoutePlan') -and $wrapper.Contains("Test-Path -LiteralPath (Join-Path `$PSScriptRoot 'route.json')")) 'run.ps1 route plan (shape; full validation in shared conformance)'
Check 'wrapper-binds-room-name' ($wrapper.Contains('BossPresentationFixtureRoomName = $config.expectedRoom.name')) 'run.ps1 room name'
Check 'wrapper-floorcount-contract' ($wrapper -match '(?m)^\s*FloorCount\s*=\s*2\s*(?:#.*)?$') 'FloorCount = 2 (runner ValidateRange)'
Check 'wrapper-preview-boundary' ($wrapper.Contains('transport=descend:warp-elevator') -and $wrapper.Contains('floorProgressionSwitches=(none)') -and $wrapper.Contains('normal-room-combat=false') -and $wrapper.Contains('characterAttack=unchanged')) 'preview'
Check 'wrapper-compile-preflight' ($wrapper.Contains('CompileOnly = $true') -and $wrapper.Contains('COMPILE_PREFLIGHT_FAILED')) 'run.ps1 compile preflight'
Check 'wrapper-no-floor-progression-json' (-not (Test-Path -LiteralPath (Join-Path $fixtureDir 'floor-progression.json'))) 'no floor-progression.json'
# 5) observer must stay observation-only: default INCOMPLETE, no PASS branch, no transport/writes
Check 'observer-defaults-incomplete' ($observer.Contains('INCOMPLETE(read-only-sample-only)')) 'no auto PASS'
Check 'observer-no-pass-branch' ((-not ($observer -match '=\s*"PASS"')) -and (-not ($observer -match 'status\s*=\s*"PASS"'))) 'no PASS assignment'
Check 'observer-no-transport-tokens' ((-not ($observer -match 'AIActor\s*\.\s*Spawn\s*\(')) -and (-not ($observer -match '\.\s*WarpToPoint\s*\(')) -and (-not ($observer -match 'Teleport\s*\('))) 'no direct transport'
Check 'observer-no-floor-progression' (-not ($observer -match 'RunFloorProgression')) 'no progression call'
Check 'observer-no-product-writes' ((-not ($observer -match 'EndTerrifyingDarkRoom\s*\(')) -and (-not ($observer -match 'BecomeTerrifyingDarkRoom\s*\(')) -and (-not ($observer -match 'SetHealthMaximum\s*\(')) -and (-not ($observer -match 'ToggleRenderers\s*\('))) 'no product state writes'
Check 'observer-reads-native-highpriest' ($observer.Contains('HighPriestIntroDoer') -and $observer.Contains('HighPriestMergoBehavior') -and $observer.Contains('Boss_High_Priest_Collection')) 'read-only native objects'
Check 'observer-registers-fixture-identity' ($observer.Contains([string]$config.testId) -and $observer.Contains([string]$config.bossGuid) -and $observer.Contains([string]$config.expectedRoom.name)) 'identity bound'
# 3) #89 本轮契约（此前该票观察器只写 notes、不发布 N1..N5，窗口永远判不通过）
Check 'observer-publishes-n1-n5' ((($observer -split "`n" | Where-Object { $_ -match 'HighPriestObservation\.N[1-5]\s*=' }).Count -eq 5)) 'all five PREREG fields are published'
Check 'observer-publish-negative-control' (-not ($observer -match 'HighPriestObservation\.N1\s*=\s*"unobserved";\s*$')) 'the placeholder assignment is gone'
Check 'observer-fields-pure-csharp' (($observer.Contains('public static class HighPriestFields')) -and
    (-not ($observer -match '(?m)^public static class HighPriestFields[\s\S]{0,4000}?UnityEngine\.'))) 'field derivation has no Unity dependency, so it can be driven offline'
Check 'observer-uses-absent-token' (($observer.Contains('unobserved(phase-absent:')) -and
    (-not ($observer.Contains('unobserved(not-implemented')))) 'missing phase is phase-absent, never not-implemented'
Check 'field-check-present' (Test-Path -LiteralPath (Join-Path $fixtureDir 'field-check.ps1')) 'observer fields are driven offline by field-check.ps1'
Check 'compile-gate-requires-field-check' ((Has $wrapper 'Test-HighPriestFieldObserved') -and
    ([IO.File]::ReadAllText((Join-Path $fixtureDir 'compile-gate.ps1')).Contains('field-check.ps1'))) 'compile gate fails when the field derivation regresses'
# 4) #89 包装判据（与 #80/#88 同族的既有缺陷，本票一并修）
Check 'wrapper-presentation-from-fields' ((Has $wrapper 'function Test-HighPriestFieldObserved') -and
    (-not ($wrapper.Contains("observation.status -eq 'PASS'")))) 'presentation is derived from N1..N5, not from status == PASS'
# 主机侧硬判据；客机只禁止自称 host（pinBossRoom=false 时共享夹具对客机写 '-'，那不是擅权）。
Check 'wrapper-pin-authority-by-role' ((Has $wrapper "(`$role -eq 'A' -and `$entry.transport.pinUsed -ne [bool]`$config.pinBossRoom)") -and
    (Has $wrapper "(`$role -ne 'A' -and ([string]`$entry.transport.pinAuthority) -eq 'host')")) 'host must use pin; the peer must never claim host authority'
Check 'wrapper-pin-authority-negative-control' (-not ($wrapper.Contains('$entry.transport.pinUsed -ne $false -or'))) 'the both-ends pinUsed equality is gone'
Check 'wrapper-fourlines-ref-fallback' ((Has $wrapper "`$four.PSObject.Properties['\`$ref']") -and
    (Has $wrapper '$four = $receipt.fourLines')) 'the {"$ref":"1"} occurrence falls back to the receipt copy'
Check 'fixture-post-kill-hold-bound' ([int]$config.postKillHoldSeconds -ge 12) ([string]$config.postKillHoldSeconds)
Check 'wrapper-passes-post-kill-hold' (Has $wrapper 'BossPresentationFixturePostKillHoldSeconds = [int]$config.postKillHoldSeconds') 'wrapper forwards the hold'
Check 'observer-after-death-bound' ((Has $observer 'HighPriestRoomAfterDeathFrames') -and
    (Has $observer 'highPriestAfterDeathExit = true;')) 'the authority observer cannot wait forever for a phase that may never come'

$result = [ordered]@{
    schema = 1
    status = $(if ($failed.Count) { 'FAIL' } else { 'PASS' })
    testId = $id
    routePlanSha256 = $(if ($null -ne $planResult) { $planResult.RoutePlanSha256 } else { '' })
    driverScan = $(if ($null -ne $planResult) { @($planResult.DriverScan.checked) } else { @() })
    checks = $checks.Count
    failures = @($failed)
    nativeExecution = $false
    rows = $checks
}
if ($Out) {
    New-Item -ItemType Directory -Path $Out -Force | Out-Null
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'static-gate.json') -Encoding utf8NoBOM
}
[pscustomobject]$result | ConvertTo-Json -Depth 4
if ($failed.Count) { exit 1 }
