#Requires -Version 7.0
# Offline compliance + read-only gate for the #92 High Dragun named boss fixture.
# Reads fixture/route/wrapper/observer only; never launches the game, never writes into the repo
# except the requested build/ output directory.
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
$driverPath = Join-Path $root 'tests/RealPlayBossPresentationDragun.cs'
$driver = if (Test-Path -LiteralPath $driverPath) { [IO.File]::ReadAllText($driverPath) } else { '' }
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Has([string]$Text, [string]$Needle) { return $Text.Contains($Needle) }
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
# 1) ticket identity this fixture was generated for
Check 'test-id-matches-directory' ($config.testId -eq $id) ('fixture=' + $config.testId + ' dir=' + $id)
Check 'issue-is-92' ([int]$config.issue -eq 92) ([string]$config.issue)
Check 'boss-guid-32hex' ($config.bossGuid -match '^[a-f0-9]{32}$') ([string]$config.bossGuid)
Check 'boss-type-is-dragun' ($config.bossType -eq 'Dragun') ([string]$config.bossType)
Check 'target-floor-in-range' ([int]$config.targetFloor -ge 1 -and [int]$config.targetFloor -le 8) ([string]$config.targetFloor)
Check 'target-floor-is-forge' ([int]$config.targetFloor -eq 5) 'High Dragun is the Forge boss'
Check 'expected-room-nonempty' (-not [string]::IsNullOrWhiteSpace([string]$config.expectedRoom.name)) ([string]$config.expectedRoom.name)
Check 'mode-native-elevator' ($config.mode -eq 'native-elevator-direct-boss-room') ([string]$config.mode)
Check 'driver-files-observer-only' (
    @($config.driverFiles).Count -eq 1 -and
    [string]$config.driverFiles[0] -eq ('tests/fixtures/' + $id + '/' + $observerName)
) ([string]@($config.driverFiles) -join ',')
# 2) route v2 shape through the shared validator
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
# 3) pinBossRoom / seed consistency (#86)
$pinProperty = $config.PSObject.Properties['pinBossRoom']
$seedProperty = $config.PSObject.Properties['seed']
$pinOn = ($null -ne $pinProperty) -and ($pinProperty.Value -eq $true)
$seedOk = ($null -ne $seedProperty) -and ([int]$seedProperty.Value -ge 0)
$seedText = if ($null -ne $seedProperty) { [string]$seedProperty.Value } else { 'absent' }
Check 'pin-state-consistent' ((-not $pinOn) -or $seedOk) ('pinBossRoom=' + ($null -ne $pinProperty) + ' seed=' + $seedText)
# 4) wrapper expresses the same route and never advances the save / clears normal rooms
Check 'wrapper-forces-native-mode' ($wrapper.Contains("if (`$config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }")) 'run.ps1 mode guard'
Check 'wrapper-binds-target-floor' ($wrapper.Contains('BossRoomTargetFloor = [int]$config.targetFloor')) 'run.ps1 target floor'
Check 'wrapper-binds-route-plan' (($wrapper -match '(?m)^\s*RoutePlan\s*=\s*\$\(if\s*\(') -and $wrapper.Contains('$RoutePlan') -and $wrapper.Contains("Test-Path -LiteralPath (Join-Path `$PSScriptRoot 'route.json')")) 'run.ps1 route plan (shape; full validation in shared conformance)'
Check 'wrapper-binds-room-name' ($wrapper.Contains('BossPresentationFixtureRoomName = $config.expectedRoom.name')) 'run.ps1 room name'
Check 'wrapper-floorcount-contract' ($wrapper -match '(?m)^\s*FloorCount\s*=\s*2\s*(?:#.*)?$') 'FloorCount = 2 (runner ValidateRange)'
Check 'wrapper-preview-boundary' ($wrapper.Contains('transport=descend:warp-elevator') -and $wrapper.Contains('floorProgressionSwitches=(none)') -and $wrapper.Contains('normal-room-combat=false') -and $wrapper.Contains('characterAttack=unchanged')) 'preview'
Check 'wrapper-compile-preflight' ($wrapper.Contains('CompileOnly = $true') -and $wrapper.Contains('COMPILE_PREFLIGHT_FAILED')) 'run.ps1 compile preflight'
Check 'wrapper-no-floor-progression-json' (-not (Test-Path -LiteralPath (Join-Path $fixtureDir 'floor-progression.json'))) 'no floor-progression.json'
# 5) observer must stay observation-only
Check 'observer-no-pass-branch' ((-not ($observer -match '=\s*"PASS"')) -and (-not ($observer -match 'status\s*=\s*"PASS"'))) 'no PASS assignment in the observer'
Check 'observer-no-transport-tokens' ((-not ($observer -match 'AIActor\s*\.\s*Spawn\s*\(')) -and (-not ($observer -match '\.\s*WarpToPoint\s*\(')) -and (-not ($observer -match 'Teleport\s*\('))) 'no direct transport'
Check 'observer-no-floor-progression' (-not ($observer -match 'RunFloorProgression')) 'no progression call'
Check 'observer-registers-fixture-identity' ($observer.Contains([string]$config.testId) -and $observer.Contains([string]$config.bossGuid) -and $observer.Contains([string]$config.expectedRoom.name)) 'identity bound'
Check 'observer-publishes-n1-n5' ((($observer -split "`n" | Where-Object { $_ -match 'DragunObservation\.N[1-5]\s*=' }).Count -eq 5)) 'all five fields are published'
$absentToken = $driver.Contains('unobserved(phase-absent)')
$forbiddenToken = $driver.Contains('unobserved(not-implemented')
Check 'observer-uses-absent-token' ($absentToken -and (-not $forbiddenToken)) 'absent phase is phase-absent, never not-implemented'
# 6) #92 本轮的核心契约：字段清单按端裁剪，判据只由观察器发布一次
Check 'driver-carries-role-inventory' (
    $driver.Contains('ClientFieldNamesN1') -and $driver.Contains('public static string[] InventoryFor(string role, int phase)') -and
    $driver.Contains('public const int ClientFieldCount')
) 'the summarizer has a separate closed inventory per role'
Check 'driver-role-inventories-disjoint' (
    -not ($driver -match 'ClientFieldNamesN1 = \{ "introSeen"') -and
    ($driver -match 'ClientFieldNamesN1 = \{ "clientPhases"')
) 'a peer line cannot carry an authority cell'
Check 'driver-unknown-role-named' (
    $driver.Contains('INCOMPLETE(role-unknown)') -and $driver.Contains('unobserved(role-unknown)')
) 'an unknown role never borrows an inventory'
Check 'driver-publishes-verdict' ($observer.Contains('DragunObservation.notes2 = DragunObservationSummary.WindowVerdict(result);')) 'the observer publishes the role-scoped verdict once'
Check 'driver-client-death-channel' (
    $driver.Contains('public bool DeathSeen;') -and
    $observer.Contains('DrClientDeathSeen') -and
    $observer.Contains('client.DeathSeen = DrClientDeathSeen;')
) 'the peer death cell has its own reading (replica removal), not inferred from retirement'
Check 'wrapper-presentation-from-fields' ((Has $wrapper 'function Test-DragunFieldObserved') -and
    (-not ($wrapper.Contains("observation.status -eq 'PASS'")))) 'presentation is derived from the published verdict, not from status == PASS'
Check 'wrapper-verdict-role-scoped' ((Has $wrapper '$wantRole = if ($role -eq ''B'')') -and
    (Has $wrapper '$fields = if ($role -eq ''B'') { ''fields=17'' } else { ''fields=29'' }')) 'each end is judged against its own inventory'
Check 'wrapper-requires-both-ends' ((Has $wrapper "(Test-DragunFieldObserved `$receipts.A 'A')") -and
    (Has $wrapper "(Test-DragunFieldObserved `$receipts.B 'B')")) 'host and peer are judged separately'
# 主机侧硬判据；客机只禁止自称 host
Check 'wrapper-pin-authority-by-role' ((Has $wrapper "(`$role -eq 'A' -and `$entry.transport.pinUsed -ne [bool]`$config.pinBossRoom)") -and
    (Has $wrapper "(`$role -ne 'A' -and ([string]`$entry.transport.pinAuthority) -eq 'host')")) 'host must use pin; the peer must never claim host authority'
Check 'wrapper-pin-authority-negative-control' (-not ($wrapper.Contains('$entry.transport.pinUsed -ne $false -or'))) 'the both-ends pinUsed equality is gone'
Check 'wrapper-fourlines-ref-fallback' ((Has $wrapper "`$four.PSObject.Properties['room']") -and
    (Has $wrapper '$four = $receipt.fourLines')) 'the {"$ref":"1"} occurrence falls back to the receipt copy'
Check 'wrapper-gate-present' (Test-Path -LiteralPath (Join-Path $fixtureDir 'wrapper-gate.ps1')) 'the wrapper predicate is driven offline by wrapper-gate.ps1'
Check 'fixture-post-kill-hold-declared' ($null -ne $config.PSObject.Properties['postKillHoldSeconds']) 'the authority hold is declared in fixture.json'
Check 'wrapper-passes-post-kill-hold' (Has $wrapper '$arguments.BossPresentationFixturePostKillHoldSeconds = $postKillHold') 'wrapper forwards the hold'

# 观察器的收尾权：夹具在计时器上与量具竞争同一个死亡边沿，谁先到期谁决定 N1–N5 出不出版本。
# t2/t4/t5/t6 四窗都是「窗口已采满、收据里 N 值仍为空」，因此这不是偶发，而是结构性的。
$fixtureShared = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayBossPresentationFixture.cs'))
Check 'fixture-exposes-finalize-hook' ($fixtureShared.Contains('Action<RealPlayProbe> BossFixtureObserverFinalize')) 'the shared fixture accepts a teardown hook for the meter it registered'
Check 'fixture-runs-finalize-in-teardown' ((Has $fixtureShared 'BossFixtureFinalizeObserver();') -and
    ($fixtureShared.IndexOf('BossFixtureFinalizeObserver();') -lt $fixtureShared.IndexOf('BossFixturePublishSnapshot("teardown", true)'))) 'teardown closes the meter before publishing the final snapshot'
Check 'fixture-finalize-is-bounded' ($fixtureShared.Contains('catch (Exception error)')) 'a throwing meter cannot abort the teardown receipt'
Check 'observer-registers-finalize' ((Has $observer 'delegate(RealPlayProbe probe) { probe.FinalizeDragunObservation(); }')) 'the Dragun meter supplies its own close'
Check 'observer-summary-idempotent' ((Has $observer 'if (DrSummarized) return;') -and (Has $observer 'if (DrSummarized) yield break;')) 'early close and loop exit cannot publish two verdicts'
Check 'observer-finalize-requires-start' ((Has $observer 'if (!DrStarted) return;')) 'teardown on a path that never started the meter stays silent'
Check 'observer-loop-honours-stop' ((Has $observer 'while (!DrStopRequested && Time.realtimeSinceStartup < limit)')) 'the loop leaves when teardown closes the meter'
Check 'observer-finalize-negative-control' (-not ($observer.Contains('DrSummarized = false'))) 'the summary flag is one-way'

# Boss 卡与 Boss 血条是同一个 controller 上的东西，而原生入场按 HealthHaver.bossHealthBar 选
# controller（decompiled/GenericIntroDoer.cs:577-588）：VerticalBar -> bossControllerSide。
# DraGun 的 prefab 是 bossHealthBar=5( VerticalBar )，只读 bossController 必然报 card=0。
Check 'fixture-card-probe-covers-vertical-bar' ($fixtureShared.Contains('root.bossControllerSide')) 'the intro-card probe checks the vertical-bar controller native uses for this Boss'
Check 'fixture-card-probe-covers-secondary-bar' ($fixtureShared.Contains('root.bossController2')) 'the intro-card probe checks the secondary-bar controller too'
Check 'fixture-card-probe-single-controller-gone' (-not ($fixtureShared.Contains('.GetValue(root.bossController)'))) 'the bossController-only read is gone'
# 客机体读数的 key 必须与产品自己采样的 key 相同（frame.id -> enemyStates[id].actor）。
Check 'driver-binds-replica-by-frame-id' ((Has $driver 'BpDrBossFrames()') -and (Has $driver 'bpDrReplicaKey')) 'the peer meter binds to the same (frame id, enemyStates) pair the product samples'
Check 'driver-reports-wire-id' ($observer.Contains('replicaBinding=')) 'the replica reading prints its wire id so it can be matched to a BOSS-ANIM line'
Check 'driver-replica-key-negative-control' (-not ($driver.Contains('bpDrReplicaKey = -2'))) 'the binding key is never rewritten to a sentinel'
Check 'driver-replica-prefers-drawn' ((Has $driver 'if (candidate == null || candidate.IsGone || !BpDrBodyOn(candidate)) continue;') -and (Has $driver 'bpDrReplicaKey = candidates[i];')) 'among the ids the product samples, the drawn one is bound'
Check 'driver-replica-candidates-from-frames' ((Has $driver 'BpDrReplicaCandidates') -and (Has $driver 'foreach (DictionaryEntry frameEntry in frames)')) 'the candidate set comes from the product frame keys, not from a guid scan'
Check 'driver-guid-sentinel-is-not-a-guid' ((Has $driver 'private bool BpDrGuidKnown') -and (Has $driver 'bpDrGuid != "-"')) 'the peer never treats the "-" placeholder as a real guid, which rejected every candidate and left the meter unbound'
$guidFilters = @([regex]::Matches($driver, 'BpDrGuidKnown && \w+\.EnemyGuid != bpDrGuid'))
$guidAll = @([regex]::Matches($driver, '\.EnemyGuid != bpDrGuid'))
Check 'driver-guid-guard-used-everywhere' ($guidFilters.Count -eq $guidAll.Count -and $guidAll.Count -ge 2) ('every candidate filter asks BpDrGuidKnown first; guarded=' + $guidFilters.Count + ' total=' + $guidAll.Count)
Check 'observer-cross-checks-product-actor' ($observer.Contains('productActor=') -and $driver.Contains('BpDrProductActorDetail')) 'the peer reading prints the body state of the very actor the product samples, so body=0 is attributable'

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
    New-Item -ItemType Directory -Force -Path $Out | Out-Null
    [IO.File]::WriteAllText((Join-Path $Out 'static-gate.json'), ($result | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    "STATIC-GATE-OUT=$Out"
}
$result | ConvertTo-Json -Depth 8
"DRAGUN-STATIC-GATE status=$($result.status) checks=$($checks.Count) failures=$($failed -join ',') nativeExecution=False"
if ($failed.Count) { exit 1 }
exit 0
