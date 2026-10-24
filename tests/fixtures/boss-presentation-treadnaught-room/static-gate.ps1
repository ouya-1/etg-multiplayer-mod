#Requires -Version 7.0
# Offline static-compliance gate for the #88 named Treadnaught fixture.
# Reads the fixture, route, wrapper, observer and self-check only; never launches the game, never
# compiles product code and never writes into build/.
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path,
    [string]$Out = '',
    # Rehearsal keeps the gate runnable before docs/current/boss-asset-table-20261025.md reaches main;
    # the final run of this gate must omit -Rehearsal so the asset table is mandatory.
    [switch]$Rehearsal,
    [switch]$RequirePrereg
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
. (Join-Path $root 'tests/ProbeBossRoutePlan.ps1')
$fixtureDir = $PSScriptRoot
$id = Split-Path -Leaf $fixtureDir
$fixturePath = Join-Path $fixtureDir 'fixture.json'
$routePath = Join-Path $fixtureDir 'route.json'
$wrapperPath = Join-Path $fixtureDir 'run.ps1'
$observerPath = Join-Path $fixtureDir 'RealPlayBossPresentationTreadnaught.cs'
$stubPath = Join-Path $fixtureDir 'compile-gate-harness-api.cs.txt'
$selfCheckPath = Join-Path $fixtureDir 'self-check.ps1'
$config = Get-Content -LiteralPath $fixturePath -Raw | ConvertFrom-Json
$route = Get-Content -LiteralPath $routePath -Raw | ConvertFrom-Json
$wrapper = [IO.File]::ReadAllText($wrapperPath)
$observer = [IO.File]::ReadAllText($observerPath)
$stub = [IO.File]::ReadAllText($stubPath)
$selfCheck = [IO.File]::ReadAllText($selfCheckPath)
$sharedFixture = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayBossPresentationFixture.cs'))
$sharedProbe = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayProbe.cs'))
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
function Has([string]$Text, [string]$Needle) { return $Text.Contains($Needle) }
$expectedGuid = 'fa76c8cfdf1c4a88b55173666b4bc7fb'
$expectedRoom = 'TankTreaderRoom'
$expectedFloor = 3
$expectedSeed = 892748981
# 1) fixture identity
Check 'test-id-matches-directory' ($config.testId -eq $id) ('fixture=' + $config.testId + ' dir=' + $id)
Check 'issue-is-88' ([int]$config.issue -eq 88) ([string]$config.issue)
Check 'boss-type-treadnaught' ($config.bossType -eq 'Treadnaught') ([string]$config.bossType)
Check 'boss-guid-format' ($config.bossGuid -match '^[a-f0-9]{32}$') ([string]$config.bossGuid)
Check 'target-floor-3' ([int]$config.targetFloor -eq $expectedFloor) ([string]$config.targetFloor)
Check 'expected-room' ($config.expectedRoom.name -eq $expectedRoom) ([string]$config.expectedRoom.name)
Check 'mode-native-elevator' ($config.mode -eq 'native-elevator-direct-boss-room') ([string]$config.mode)
Check 'schema-1' ([int]$config.schema -eq 1) ([string]$config.schema)
Check 'driver-files-exact' (@($config.driverFiles).Count -eq 1 -and @($config.driverFiles)[0] -eq ('tests/fixtures/' + $id + '/RealPlayBossPresentationTreadnaught.cs')) ((@($config.driverFiles) -join ','))
Check 'seed-bound' ($null -ne $config.PSObject.Properties['seed'] -and [int]$config.seed -eq $expectedSeed) ([string]$config.seed)
Check 'pin-boss-room-true' ($config.pinBossRoom -eq $true) ([string]$config.pinBossRoom)
# 2) asset values must come from the #80 asset table, not from a guess
$assetTablePath = Join-Path $root 'docs/current/boss-asset-table-20261025.md'
if (Test-Path -LiteralPath $assetTablePath) {
    $table = [IO.File]::ReadAllText($assetTablePath)
    $row = @($table -split "`r?`n" | Where-Object { $_ -match [regex]::Escape($expectedGuid) })
    $rowText = if ($row.Count) { $row[0] } else { '' }
    $match = $row.Count -ge 1 -and $rowText.Contains($expectedRoom) -and $rowText.Contains('MINEGEON')
    Check 'asset-table-row' $match ('rows=' + $row.Count + ' row=' + $rowText)
    Check 'asset-table-values-match-fixture' ($rowText.Contains($expectedGuid) -and $rowText.Contains($expectedRoom)) 'guid+room in table row'
} else {
    Check 'asset-table-row' ([bool]$Rehearsal) ('asset table absent: ' + $assetTablePath + $(if ($Rehearsal) { ' (rehearsal only)' } else { '' }))
}
# 3) shared route validator (shape + route.json equality + driver scan + seed/pin cross-check)
$plan = $null
try {
    $plan = Get-BossRoutePlan -FixturePath $fixturePath -RoutePlanPath $routePath -RepoRoot $root
    Check 'shared-validator-accepts' $true ('routePlanSha256=' + $plan.RoutePlanSha256 + ' seed=' + $plan.Seed + ' pin=' + $plan.PinBossRoom + ' baseline=' + $plan.SeedBaseline)
} catch {
    Check 'shared-validator-accepts' $false ([string]$_.Exception.Message)
}
Check 'route-kind-elevator-direct' ($route.kind -eq 'elevator-direct') ([string]$route.kind)
Check 'route-two-steps' (@($route.steps).Count -eq 2) ('count=' + @($route.steps).Count)
if (@($route.steps).Count -eq 2) {
    Check 'route-step-0-elevator' ($route.steps[0].kind -eq 'elevator' -and [int]$route.steps[0].expect.floor -eq $expectedFloor) ([string]$route.steps[0].kind)
    Check 'route-step-1-boss-door' ($route.steps[1].kind -eq 'boss-door' -and [string]$route.steps[1].expect.bossGuid -ceq $config.bossGuid -and [int]$route.steps[1].expect.floor -eq $expectedFloor) ([string]$route.steps[1].kind)
}
Check 'route-no-room-clears' (@($route.steps | Where-Object { $_.allowRoomClears -ne $false }).Count -eq 0) 'allowRoomClears=false on every step'
Check 'route-boss-door-step-1' ([int]$route.bossDoorStep -eq 1) ([string]$route.bossDoorStep)
Check 'route-gather-required' ($route.gatherRequired -eq $true) ([string]$route.gatherRequired)
Check 'route-save-advance-false' ($route.saveAdvance -eq $false) ([string]$route.saveAdvance)
Check 'route-multi-actor-false' ($route.multiActor -eq $false) ([string]$route.multiActor)
Check 'route-budget-bounded' ([int]$route.budgetSeconds -ge 60 -and [int]$route.budgetSeconds -le 3600) ([string]$route.budgetSeconds)
$routeProps = @($route.PSObject.Properties.Name)
Check 'route-tileset-optional' ($routeProps -notcontains 'targetTileset' -or [string]$route.targetTileset -eq 'MINEGEON') $(if ($routeProps -contains 'targetTileset') { [string]$route.targetTileset } else { 'absent' })
# 4) wrapper must express the same route and never advance the save / clear normal rooms
Check 'wrapper-mode-guard' (Has $wrapper "if (`$config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }") 'native mode guard'
Check 'wrapper-floorcount-2' ($wrapper -match '(?m)^\s*FloorCount\s*=\s*2\s*(?:#.*)?$') 'FloorCount = 2'
Check 'wrapper-route-plan-binding' (Has $wrapper 'RoutePlan = ') 'RoutePlan binding'
Check 'wrapper-pin-binding' (Has $wrapper 'BossPresentationFixturePinBossRoom = [bool]$config.pinBossRoom') 'pin binding'
Check 'wrapper-seed-binding' (Has $wrapper '$arguments.Seed = [int]$config.seed') 'seed binding'
Check 'wrapper-no-floor-progression' (-not ($wrapper -match '-FloorProgression') -and -not ($wrapper -match 'FloorProgression\s*=')) 'no -FloorProgression switch or binding'
Check 'wrapper-no-save-advance' (-not ($wrapper -match 'AllowSaveAdvance')) 'no -AllowSaveAdvance'
# 5) observer identity and read-only contract
Check 'observer-identity-testid' (Has $observer ('testId = "' + $config.testId + '"')) 'testId'
Check 'observer-identity-issue' (Has $observer ('issue = ' + [string]$config.issue)) 'issue'
Check 'observer-identity-guid' (Has $observer ('bossGuid = "' + $config.bossGuid + '"')) 'bossGuid'
Check 'observer-identity-floor' (Has $observer ('targetFloor = ' + [string]$config.targetFloor)) 'targetFloor'
Check 'observer-identity-room' (Has $observer ('expectedRoom = "' + $config.expectedRoom.name + '"')) 'expectedRoom'
Check 'observer-incomplete-default' (Has $observer 'INCOMPLETE(read-only-sample-only)') 'INCOMPLETE(read-only-sample-only)'
Check 'observer-no-acceptance-status' (-not ($observer -match 'status\s*=\s*"PASS"')) 'no status=PASS assignment'
$forbidden = @('AIActor.Spawn', 'Instantiate(', 'WarpToPoint', 'Teleport', 'RunFloorProgression', 'LoadCustomFlowForDebug', 'ApplyDamage', 'ClearAllRooms', 'ClearRoom', 'ForceClearCurrentClip')
$hits = @()
foreach ($token in $forbidden) {
    if ($observer.Contains($token)) { $hits += ($token + '@observer') }
    if ($stub.Contains($token)) { $hits += ($token + '@stub') }
    if ($selfCheck.Contains($token)) { $hits += ($token + '@self-check') }
}
Check 'no-forbidden-transport-tokens' ($hits.Count -eq 0) $(if ($hits.Count) { $hits -join ',' } else { 'none' })
$readOnlyApis = @('TankTreaderController', 'TankTreaderMiniTurretController', 'TankTreaderIntroDoer', 'TankTreaderDeathController',
    'ParticleSystem', 'm_exhaustParticleSystems', 'm_miniTurrets', 'm_hasPoppedHatch', 'm_currentPhase', 'm_isRunning',
    'bossChildrenFrames', 'bossFrames', 'bossDeathShows', 'enemyStates', 'SpawnVFX', 'SpawnDebris', 'ExplosionDebrisLauncher')
$readOnlyMissing = @($readOnlyApis | Where-Object { -not $observer.Contains($_) })
Check 'observer-samples-ticket-objects' ($readOnlyMissing.Count -eq 0) $(if ($readOnlyMissing.Count) { $readOnlyMissing -join ',' } else { 'all present' })
$harmonyLines = @($observer -split "`r?`n" | Where-Object { $_ -match 'harmony\.Patch\(' })
Check 'observer-harmony-observation-only' ($harmonyLines.Count -eq 4 -and @($harmonyLines | Where-Object { $_ -notmatch 'postfix:|prefix:' }).Count -eq 0 -and -not ($observer -match '__result\s*=')) ('patchLines=' + $harmonyLines.Count)
Check 'observer-phase-absent-token' (Has $observer 'unobserved(phase-absent:') 'phase-absent token'
Check 'observer-field-missing-token' (Has $observer 'unobserved(field-missing:') 'field-missing token'
Check 'observer-no-not-implemented' (-not $observer.Contains('unobserved(not-implemented')) 'observer model never emits it; self-check asserts the absence at runtime'
# 6) self-check and stub cannot drift from the shared harness
Check 'self-check-present' (Has $selfCheck 'OBSERVATION-GATE-CHECKS checked=') 'checked= line'
Check 'self-check-negative-controls' (Has $selfCheck 'negative-empty-N1' -and Has $selfCheck 'corrupt-turret-values' -and Has $selfCheck 'missing-death-config') 'negative controls'
$stubNames = @('Field<T>', 'BossFixtureMemberValue', 'BossFixtureLogBoth', 'BossFixtureFindBoss', 'BossFixtureFindReplicaBoss',
    'BossFixtureIntroSeen', 'BossFixtureHealthZero', 'BossFixtureDeathChain', 'BossFixtureRoomClearedState',
    'BossFixtureClientIntroSprites', 'BossFixtureClientPhases', 'RegisterBossPresentationFixture',
    'BossPresentationFixtureIdentity', 'BossPresentationFixtureObservation')
$drift = @()
foreach ($name in $stubNames) {
    $bare = $name -replace '<T>', ''
    if (-not ($sharedFixture.Contains($bare) -or $sharedProbe.Contains($bare))) { $drift += $name }
}
Check 'stub-mirrors-live-api' ($drift.Count -eq 0) $(if ($drift.Count) { $drift -join ',' } else { 'all present' })
# 7) PREREG (final delivery only)
if ($RequirePrereg) {
    $preregPath = Join-Path $root 'docs/current/issue88-treadnaught-prereg.md'
    $prereg = if (Test-Path -LiteralPath $preregPath) { [IO.File]::ReadAllText($preregPath) } else { '' }
    $required = @('UNCOVERED(product-gap:treadnaught-exhaust-particles)', 'UNCOVERED(product-gap:treadnaught-hatch-pop)',
        'UNCOVERED(product-gap:client-boss-intro-gull-only)', '19/19', 'patchHash')
    $missing = @($required | Where-Object { -not $prereg.Contains($_) })
    Check 'prereg-present' ($prereg.Length -gt 0) ([string]$preregPath)
    Check 'prereg-required-claims' ($missing.Count -eq 0) $(if ($missing.Count) { $missing -join ',' } else { 'all present' })
}
$status = if ($failed.Count) { 'FAIL' } else { 'PASS' }
$result = [ordered]@{
    schema = 1
    gate = 'fixture-static-compliance'
    testId = $id
    status = $status
    checked = $checks.Count
    failed = @($failed)
    rehearsal = [bool]$Rehearsal
    routePlanSha256 = $(if ($plan) { $plan.RoutePlanSha256 } else { $null })
    nativeExecution = $false
    rows = $checks
    ranAt = (Get-Date -Format 'o')
}
$jsonPath = if ($Out) { $Out } else { Join-Path $root ('build/lane-88-a1/offline-gates/static-gate-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.json') }
$null = New-Item -ItemType Directory -Path (Split-Path -Parent $jsonPath) -Force
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $jsonPath -Encoding utf8NoBOM
foreach ($check in $checks) {
    if (-not $check.pass) { Write-Output ('CHECK FAIL ' + $check.name + ' :: ' + $check.detail) }
}
Write-Output ('STATIC-GATE checked=' + $checks.Count + ' failed=[' + ($failed -join ',') + '] status=' + $status + ' json=' + $jsonPath)
if ($failed.Count) { exit 1 }
exit 0
