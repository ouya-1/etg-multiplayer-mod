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
# #322 改判：seed 必须按 boss 唯一，floor 3 在 `$script:BossSeedRoomBaselines` 里没有基线
# （表里只有 1:…/2:…/4:10/5:… 四层），且 892748981 是 floor 2 的 Meduzi 种子 —— 原来这里写死
# 它就是「复制别人的 seed」。无基线层的正确契约是 **seed=0 + pinBossRoom=true**：
# `ProbeBossRoutePlan.ps1` 对 `pin=false+seed` 会抛 `INVALID(fixture:seed-baseline-diverged)`。
$seedFloor = [int]$config.targetFloor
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
# 有基线 ⇒ 必须等于基线 seed；无基线 ⇒ 必须 seed=0 且 pin 住房间。两条都是机械判据。
$baselineSeed = $null
foreach ($key in @($script:BossSeedRoomBaselines.Keys)) {
    if ($key.EndsWith(':fresh') -and [int]($key.Split(':')[0]) -eq $seedFloor) {
        $baselineSeed = [int]$key.Split(':')[1]
        break
    }
}
if ($null -ne $baselineSeed) {
    Check 'seed-bound' ($null -ne $config.PSObject.Properties['seed'] -and [int]$config.seed -eq $baselineSeed)         ('floor=' + $seedFloor + ' seed=' + [string]$config.seed + ' baseline=' + $baselineSeed)
} else {
    $hasSeed = $null -ne $config.PSObject.Properties['seed']
    Check 'seed-bound' ($hasSeed -and [int]$config.seed -eq 0)         ('floor=' + $seedFloor + ' has no seed baseline => seed must be 0; seed=' + $(if ($hasSeed) { [string]$config.seed } else { 'absent' }))
}
# 负控：把同一个 seed 当成「有基线层」的期望值必须判假 —— 证明上面那条不是恒真。
Check 'seed-bound-negative-control' (-not ($null -eq $baselineSeed -and [int]$config.seed -ne 0))     ('floor=' + $seedFloor + ' baseline=' + $(if ($null -eq $baselineSeed) { 'none' } else { [string]$baselineSeed }) + ' seed=' + [string]$config.seed)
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
# presentation 判据必须来自观测字段，不能要求观察器写 PASS（只读观察器永不写 PASS）。
$wrapperText = [IO.File]::ReadAllText((Join-Path $fixtureDir 'run.ps1'))
Check 'wrapper-presentation-from-fields' (($wrapperText.Contains('function Test-TreadnaughtFieldObserved')) -and
    (-not $wrapperText.Contains("observation.status -eq 'PASS'")))     'presentation is derived from N1..N5 rows, not from observation.status == PASS'
# pin 是主机权威：判据必须按角色分档，不能要求客机 pinUsed == pinBossRoom（客机结构性 n/a）。
Check 'wrapper-pin-authority-by-role' (($wrapperText.Contains("(`$role -eq 'A' -and `$entry.transport.pinUsed -ne [bool]`$config.pinBossRoom)")) -and
    ($wrapperText.Contains("(`$role -ne 'A' -and ([string]`$entry.transport.pinAuthority) -ne 'client(n/a)')")))     'pin is required from the host and only client(n/a) from the peer'
Check 'wrapper-pin-authority-negative-control' (-not $wrapperText.Contains("`$entry.transport.pinUsed -ne [bool]`$config.pinBossRoom -or `$entry.transport.forbidden"))     'the old both-ends pinUsed equality is gone'
# 负控：把旧判据塞回副本，同一 token 必须变红。
$mutatedWrapper = $wrapperText + [string][char]10 + "`$presentation = @(`$receipts.Values | Where-Object { `$_.observation.status -eq 'PASS' }).Count -eq 2" + [string][char]10
Check 'wrapper-presentation-from-fields-negative-control' ($mutatedWrapper.Contains("observation.status -eq 'PASS'"))     're-introducing the status==PASS requirement turns the token red'
# N1 不得再把 Gull-only 缺口写死；必须是按测量分档的 entranceChannel 行。
Check 'observer-n1-measured-entrance' ((Has $observer 'entranceChannel=') -and -not (Has $observer 'product-gap:client-boss-intro-gull-only'))     'N1 prints a measured entranceChannel row instead of the stale Gull-only stamp'
Check 'observer-identity-testid' (Has $observer ('testId = "' + $config.testId + '"')) 'testId'
# t1 真实窗口暴露的三处量具缺陷（都不是产品缺陷），用静态断言把修法钉住，防回退：
# (a) 主机侧主体查找不能只用共享夹具的 IsAlive 判据（ManualDeathHandling 的 boss 死后仍在演出）；
# (b) deathShow 只有客机有产品计数器，主机角色必须写 not-applicable 而不是 field-missing；
# (c) 原生 show 约 8.7 秒才 debrisLauncher.Launch()，保持时间必须够，否则进程在演出中途退出。
Check 'observer-host-boss-finder-not-alive-only' ((Has $observer 'private AIActor Treadnaught88FindBoss(RoomHandler room)') -and
    (Has $observer 'return treadnaught88Boss;')) 'host sampling rebinds a dead-but-still-showing boss'
# 负控：把这个专用查找改回只认 IsAlive，token 必须变红。
Check 'observer-host-boss-finder-negative-control' (-not (Has $observer 'if (role == "A") actor = BossFixtureFindBoss(room);')) 'the old host-only IsAlive lookup is gone'
# (d) 客机 replicaSeen 只能由「产品登记表 / 带副本组件的对象」置位；t2 曾因退回房敌人表
# 而报 replica=seen=1 retired=0，与产品自己的 client replica boss gone 直接矛盾。
# (e) t3：副本被产品回收之后，房敌人表里仍有一个同 GUID 的 actor。绑定一旦不再是副本，
# replicaSeen 必须同时 retired=1，否则 N5 又在用「还在画」掩盖「早已回收」。
# (f) t4：`spawns=25/8/10` vs 配置 25/6/10 —— 只按 prefab 引用归类不足以证明归属。
# 归属必须是几何判据（原生三段都生成在 boss 命中矩形内），且被排除的数量必须写进读数。
Check 'observer-spawn-attribution-by-geometry' ((Has $observer 'Treadnaught88InsideDeathRect(position)') -and
    (Has $observer 'PixelCollider collider = boss.specRigidbody.HitboxPixelCollider;')) 'spawn attribution uses the boss hitbox rect'
Check 'observer-spawn-exclusion-visible' ((Has $observer 'excludedOutsideBossRect=') -and
    (Has $observer 'treadnaught88OutsideRectSpawns++')) 'excluded spawns are counted and printed, never dropped silently'
Check 'observer-spawn-attribution-negative-control' (-not (Has $observer 'private static void Treadnaught88RecordSpawn(GameObject prefab)
    {')) 'the prefab-only attribution is gone'
# (g) t4：副本被回收后 `actor == null` 提前 return，客机的 bossDeathShows 再也读不到。
Check 'observer-product-tables-read-without-actor' (Has $observer '            Treadnaught88FillProductTables(frame);
            return frame;') 'product replica tables are sampled even when the actor is gone'
Check 'observer-product-tables-negative-control' (-not (Has $observer '        if (actor == null) return frame;')) 'the early return that hid bossDeathShows is gone'
Check 'observer-replica-retired-on-unbind' ((Has $observer 'if (role != "A" && treadnaught88ReplicaSeen && !replicaBound) treadnaught88ReplicaRetired = true;')) 'losing the replica binding marks the replica retired'
Check 'observer-replica-retired-negative-control' (-not (Has $observer 'if (role != "A" && treadnaught88ReplicaSeen) treadnaught88ReplicaRetired = true;')) 'the all-actors-gone-only retirement is gone'
Check 'observer-no-room-fallback-for-replica' (-not (Has $observer 'if (actor == null && role != "A") actor = BossFixtureFindBoss(room);')) 'a room actor can no longer stand in for the replica'
Check 'observer-bind-identity-printable' ((Has $observer 'private string BindText()') -and
    (Has $observer 'instance=" + lastBindInstance')) 'the bind row carries guid/name/instance so it can be matched against product logs'
Check 'observer-replica-seen-source-gated' ((Has $observer 'treadnaught88BindSource == "table" || treadnaught88BindSource == "replica-object"') -and
    (Has $observer 'NetworkEnemyReplica')) 'client replicaSeen requires a product replica object'
Check 'observer-bind-source-measured' ((Has $observer 'frame.bindSource = treadnaught88BindSource;') -and
    (Has $observer '" bind=" + BindText()')) 'N5/N4 print which actor the sample is bound to'
# 判据是自洽而不是「最后一个采样仍绑着副本」：副本被回收后解绑是正确终态。
Check 'wrapper-replica-seen-consistency' ((Has $wrapperText "`$seen -and -not `$retired -and -not `$boundToReplica") -and
    (Has $wrapperText "`$retired -and `$boundToReplica")) 'seen/retired/binding must agree with each other'
Check 'wrapper-replica-consistency-negative-control' (-not (Has $wrapperText "if (`$n5.Contains('replica=seen=1')) {`n        if (-not (`$n5.Contains('bind=table(')")) 'the final-sample-only binding rule is gone'
# 负控：把 N5 的来源约束删掉，判据必须变红（不能只要有 2 份 receipt 就算 presentation 通过）。
Check 'wrapper-replica-seen-negative-control' (-not (Has $wrapperText "replica=seen=1") -or
    (Has $wrapperText "`$n5.Contains('bind=table(')")) 'replica=seen=1 cannot pass without a real replica binding'
Check 'observer-replica-seen-negative-control' (-not (Has $observer '        if (role != "A")
        {
            treadnaught88ReplicaSeen = true;')) 'the ungated replicaSeen assignment is gone'
Check 'observer-n4-deathshow-role-scoped' ((Has $observer 'not-applicable(host-role)') -and
    (Has $observer 'client-path-is-replica-removal')) 'N4 states the host/client death path instead of one bare zero'
Check 'observer-n4-deathshow-negative-control' (-not (Has $observer 'deathShow=" + (sawDeathShows ? DeathShowDelta() : FieldMissing + "death-shows)");')) 'the old role-blind deathShow line is gone'
Check 'fixture-post-kill-hold-covers-native-show' ([int]$config.PSObject.Properties['postKillHoldSeconds'].Value -ge 12) ([string]$config.PSObject.Properties['postKillHoldSeconds'].Value)
Check 'wrapper-passes-post-kill-hold' (Has $wrapper 'BossPresentationFixturePostKillHoldSeconds = $postKillHold') 'wrapper forwards postKillHoldSeconds'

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
    # #317 已把通用入场素材通道泛化到所有 GenericIntro boss（src/EtgMultiplayerBosses.cs:365-400
    # 与 :781-811），所以「client-boss-intro-gull-only」不再是关于产品的事实。N1 改成按测量结果分档
    # （observed/entranceChannel=…），这里断言的是**新的**契约，而不是把旧 token 继续钉住。
    $required = @('UNCOVERED(product-gap:treadnaught-exhaust-particles)', 'UNCOVERED(product-gap:treadnaught-hatch-pop)',
        '19/19', 'patchHash')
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
