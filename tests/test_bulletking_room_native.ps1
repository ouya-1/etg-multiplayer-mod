#Requires -Version 7.0
# #77 子弹王原生夹具的静态合规门（不启动游戏、不编译产品）。
# 只核对夹具文档与包装脚本的形状；真机结论一律由 tests/analyze_bulletking_receipts.py 判。
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$id = 'boss-presentation-bulletking-room'
$fixtureDir = Join-Path $PSScriptRoot "fixtures/$id"
$bossGuid = 'ffca09398635467da3b1f4a54bcfda80'
$roomName = 'BulletKingRoom01'
$checks = 0
function Assert([bool]$condition, [string]$name) {
    $script:checks++
    if (-not $condition) { throw "ASSERT FAILED: $name" }
}
function Assert-Eq($actual, $expected, [string]$name) {
    Assert ($actual -ceq $expected) "$name (actual=$actual expected=$expected)"
}

Assert (Test-Path -LiteralPath $fixtureDir -PathType Container) 'fixture directory exists'
$runPath = Join-Path $fixtureDir 'run.ps1'
$observerPath = Join-Path $fixtureDir 'RealPlayBossPresentationBulletKing.cs'
$configPath = Join-Path $fixtureDir 'fixture.json'
Assert (Test-Path -LiteralPath $runPath) 'run.ps1 exists'
Assert (Test-Path -LiteralPath $observerPath) 'fixture-local observer exists'
Assert (Test-Path -LiteralPath $configPath) 'fixture.json exists'
Assert (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'analyze_bulletking_receipts.py')) 'receipt analyzer exists'
$analyzerText = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'analyze_bulletking_receipts.py') -Raw
Assert ($analyzerText.Contains('UNCOVERED(product-gap:client-intro-no-material)')) 'analyzer marks only a measured zero-material client intro as UNCOVERED'

$config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json

# --- 规则 a：命名目录 + schema/身份 ---
Assert-Eq ([string]$config.testId) $id 'fixture.json testId'
Assert-Eq ([string](Split-Path -Leaf $fixtureDir)) $id 'directory equals testId'
Assert-Eq ([int]$config.schema) 1 'schema'
Assert-Eq ([int]$config.issue) 77 'issue'
Assert-Eq ([string]$config.bossType) 'BulletKing' 'bossType'
Assert-Eq ([string]$config.bossGuid) $bossGuid 'bossGuid'
Assert-Eq ([int]$config.targetFloor) 1 'targetFloor'
Assert-Eq ([string]$config.expectedRoom.name) $roomName 'expectedRoom.name'
Assert ($null -eq $config.expectedRoom.guid) 'expectedRoom.guid is null (unpinned)'
Assert ([int]$config.observationSeconds -ge 120) 'observationSeconds >= 120'
Assert-Eq ([int]$config.fixtureHealthMaximum) 100 'fixtureHealthMaximum'
Assert ($config.damageEnabled -eq $true) 'damageEnabled true'
Assert ($config.collisionEnabled -eq $true) 'collisionEnabled true'

# --- 规则 b：mode 在夹具与 run.ps1 双处强制 ---
Assert-Eq ([string]$config.mode) 'native-elevator-direct-boss-room' 'fixture.json mode'
$runText = Get-Content -LiteralPath $runPath -Raw
Assert ($runText.Contains('native-elevator-direct-boss-room')) 'run.ps1 enforces mode literal'
Assert ($runText.Contains("if (`$config.mode -ne 'native-elevator-direct-boss-room') { throw")) 'run.ps1 throws on non-native mode'
Assert ($runText.Contains('$config.bossType')) 'run.ps1 derives driver from bossType'
# 规则 b 追加（F1，sisyphus 2026-10-25 裁决 A）：boss-room-entry 的 floorCount 契约是「恰好两层」。
# runner:222 对 $BossRoomEntry 要求 $FloorCount -ne 2 就 throw；本夹具在第 1 层，曾经传 targetFloor=1 而在编译前被拒。
Assert ($runText.Contains('FloorCount = 2')) 'run.ps1 pins floorCount to the two-floor boss-room-entry contract'
Assert (-not $runText.Contains('FloorCount = [int]$config.targetFloor')) 'run.ps1 must not derive floorCount from targetFloor; floor-1 bosses would be rejected before compiling'
Assert ($runText.Contains('BossPresentationFixtureSource = $driver')) 'run.ps1 passes fixture-local driver'

# --- 规则 c：路线形状（#86 route schema 1：elevator-direct + 双端 gather） ---
Assert ($null -ne $config.route) 'route section present'
Assert-Eq ([int]$config.route.schema) 1 'route.schema'
Assert-Eq ([string]$config.route.id) $id 'route.id equals testId'
Assert-Eq ([string]$config.route.kind) 'elevator-direct' 'route.kind'
Assert ($null -ne $config.route.steps) 'route.steps present'
Assert-Eq (@($config.route.steps).Count) 2 'route.steps count'
$step0 = @($config.route.steps)[0]
$step1 = @($config.route.steps)[1]
Assert-Eq ([int]$step0.index) 0 'steps[0].index'
Assert-Eq ([string]$step0.kind) 'elevator' 'steps[0].kind'
Assert-Eq ([int]$step0.expect.floor) 1 'steps[0].expect.floor (progression start; a floor-1 boss needs no descend segment)'
Assert ($step0.allowRoomClears -eq $false) 'steps[0].allowRoomClears false'
Assert-Eq ([int]$step1.index) 1 'steps[1].index'
Assert-Eq ([string]$step1.kind) 'boss-door' 'steps[1].kind'
Assert-Eq ([int]$step1.expect.floor) 1 'steps[1].expect.floor'
Assert-Eq ([string]$step1.expect.bossGuid) $bossGuid 'steps[1].expect.bossGuid'
Assert ($step1.allowRoomClears -eq $false) 'steps[1].allowRoomClears false'
Assert-Eq ([int]$config.route.bossDoorStep) 1 'route.bossDoorStep'
Assert ($config.route.gatherRequired -eq $true) 'route.gatherRequired true (both ends gather at the elevator)'
Assert-Eq ([int]$config.route.budgetSeconds) 900 'route.budgetSeconds'
Assert ($config.route.saveAdvance -eq $false) 'route.saveAdvance false (save protection is not waived)'
Assert ($config.route.multiActor -eq $false) 'route.multiActor false'

# --- 规则 c2：route.json 与 fixture.json 的 route 段逐字段相等（生成器两处写盘，手改必然漂移） ---
$routePath = Join-Path $fixtureDir 'route.json'
Assert (Test-Path -LiteralPath $routePath) 'route.json exists (route schema 1)'
$routeJson = Get-Content -LiteralPath $routePath -Raw | ConvertFrom-Json
$routeFromFixture = ConvertTo-Json -InputObject $config.route -Depth 12 -Compress
$routeFromFile = ConvertTo-Json -InputObject $routeJson -Depth 12 -Compress
Assert ($routeFromFixture -ceq $routeFromFile) 'route.json equals the fixture.json route section'

# --- 规则 d：run.ps1 的收据判据（双端 roomEntry + 禁项 + 四行） ---
foreach ($needle in @('roomEntry', 'normalRoomsCleared', 'pinUsed', 'forbidden', 'fourLines.room',
        'fourLines.gather', 'fourLines.introCardBar', 'transportPassed', 'presentationPassed')) {
    Assert ($runText.Contains($needle)) "run.ps1 checks $needle"
}
Assert ($runText.Contains('$receipts.Count -eq 2')) 'run.ps1 requires both ends receipts'
Assert ($runText.Contains('argv-preview.txt')) 'run.ps1 records argv preview'
foreach ($banned in @('RunFloorProgression', 'Teleport', 'DirectSpawn', 'ForceSpawn', 'SpawnBoss',
        'PinRoom', 'RealPlayProjectileInstanceArena', 'RealPlayBossPresentationBulletKing.cs')) {
    Assert (-not $runText.Contains($banned)) "run.ps1 must not contain $banned"
}

# --- 规则 d2：#85 的编译前硬闸 —— 包装脚本必须先跑 -CompileOnly，route.json 要经 -RoutePlan 传下去 ---
Assert ($runText.Contains('COMPILE_PREFLIGHT_FIXTURE=')) 'run.ps1 writes the compile-preflight marker'
Assert ($runText.Contains('COMPILE_PREFLIGHT_FAILED')) 'run.ps1 refuses to continue when the preflight fails'
Assert ($runText.Contains('CompileOnly = $true')) 'run.ps1 invokes the runner with -CompileOnly'
Assert ($runText.Contains('tests/fixtures/$id/route.json')) 'run.ps1 lists route.json among the hashed inputs'
Assert ($runText.Contains('RoutePlan = ')) 'run.ps1 passes route.json down as -RoutePlan'
Assert ($runText.Contains('tests/RealPlayBossRoutePlan.cs')) 'run.ps1 lists the route-plan validator source'
Assert ($runText.Contains('tests/ProbeBossRoutePlan.ps1')) 'run.ps1 lists the route-plan probe script'
# --- 规则 e：观察器默认 INCOMPLETE，不得自证 PASS ---
$observerText = Get-Content -LiteralPath $observerPath -Raw
$verdictsPath = Join-Path $project 'tests/BulletKingObservationVerdicts.cs'
Assert (Test-Path -LiteralPath $verdictsPath) 'observer verdict logic exists (tests/BulletKingObservationVerdicts.cs)'
$verdictsText = Get-Content -LiteralPath $verdictsPath -Raw
Assert (($observerText + $verdictsText).Contains('INCOMPLETE')) 'observer defaults INCOMPLETE'
Assert (-not ($observerText -match 'status\s*=\s*"PASS"')) 'observer must not hardcode PASS status'
Assert (-not $verdictsText.Contains('"PASS"')) 'verdict logic must never emit PASS'
Assert ($observerText.Contains('bossGuid = "' + $bossGuid + '"')) 'observer baked bossGuid'
Assert ($observerText.Contains('expectedRoom = "' + $roomName + '"')) 'observer baked roomName'
Assert ($observerText.Contains('issue = 77')) 'observer baked issue'

# --- 规则 e2（Lead 2026-10-25 硬规则）：观察器必须真回填 N1..N5，不允许停在桩 ---
foreach ($field in @('N1', 'N2', 'N3', 'N4', 'N5')) {
    Assert ($observerText.Contains('BulletKingObservation.' + $field + ' = ')) "observer assigns observation.$field"
}
Assert ($observerText.Contains('BulletKingObservationVerdicts.Apply(')) 'observer delegates the judgement to the pure verdict logic'
Assert ($observerText.Contains('BulletKingObservation.status = status')) 'observer writes the judged status'
Assert ($observerText.Contains('ObserveBulletKingPresentation')) 'observer coroutine is the registered entry point'
Assert (-not $observerText.Contains('native-presentation-not-implemented')) 'observer must not keep the template stub text'
# 桩串只允许作为「禁止值」的常量声明出现在判据文件里；driver 与任何输出路径都不得出现它，
# 运行期由离线自证的 AssertNoStub（BulletKingObservationVerdictsTests）逐字段证明。
# driver 里内联的判据块会**声明**这个禁止值（= 文档用途）；排除该块后，driver 自身不得出现它。
$bkBlock = '(?s)BK-VERDICT-BEGIN[^\n]*\n(.*?)// <<< BK-VERDICT-END'
$observerBody = [regex]::Replace($observerText, $bkBlock, '')
Assert (-not $observerBody.Contains('unobserved(not-implemented)')) 'driver never emits unobserved(not-implemented) (Lead ruling)'
Assert ($observerText.Contains('BK-VERDICT-BEGIN')) 'driver carries the mirrored verdict block'
Assert ($verdictsText.Contains('NotImplemented = "unobserved(not-implemented)"')) 'verdict logic names the forbidden stub value once'
Assert ($verdictsText.Contains('unobserved(phase-absent:')) 'phase-absent is a named, allowed empty state'
# Lead 2026-10-25：观察器没启动 ⇒ never-entered-boss-room；进房没采到 ⇒ no-samples。两者语义不同，各断言一条。
Assert ($verdictsText.Contains('NeverEntered = "unobserved(phase-absent:never-entered-boss-room)"')) 'verdict logic defines the never-entered marker'
Assert ($verdictsText.Contains('NoSamples = "unobserved(phase-absent:no-samples)"')) 'verdict logic defines the entered-but-no-samples marker'
Assert ($observerText.Contains('BkReadings.enteredRoom = true')) 'observer marks enteredRoom when the boss is seen'
# 断言必须打在**真正发射日志的代码行**上（注释里也出现同样的词，只 Contains 会被注释骗过）。
Assert ($observerText.Contains('BulletKingLog("BK-OBSERVER attach role=')) 'observer emits the attach line (gull-verified shape)'
Assert ($observerText.Contains('BulletKingLog("BK-ALIVE role=')) 'observer emits the heartbeat line'
Assert ($observerText.Contains('BulletKingLog("BK-SUMMARY role=')) 'observer emits the summary line'
Assert ($observerText.Contains('BulletKingLog("BK-OBSERVER exit role=')) 'observer emits the exit line'
Assert ($observerText.Contains('windowFull=')) 'summary publishes windowFull'
Assert ($observerText.Contains('BossFixtureRegistrationIdentity.observationSeconds')) 'budget comes from fixture.json, never hardcoded'
Assert (-not ($observerBody -match '>=\s*120')) 'no hardcoded 120 s window threshold in the driver body'
Assert ($observerText.Contains('float limit = started + BossFixtureRegistrationIdentity.observationSeconds;')) 'window limit is computed from the fixture budget'
$hardBudgetLines = @($observerText -split "`n" | Where-Object { $_ -match '120f' })
Assert-Eq ($hardBudgetLines.Count) 1 'only one 120f literal in the driver (the fixture identity declaration)'
Assert ($hardBudgetLines[0] -match 'observationSeconds\s*=\s*120f') 'the single 120f literal is the identity declaration, not a window limit'
# 批2（minos 2026-10-25）：只证明「文件里有一行 finally」不够 —— 理论上可以把 summary 移出去、另留空 finally 骗过。
# 因此改成**跨行 + 位置**断言：finally 关键字之后 600 字符内必须出现唯一的 summary 调用，且该调用必须在 finally 之后。
$finallyMatch = [regex]::Match($observerText, '(?m)^\s*finally\s*$')
Assert ($finallyMatch.Success) 'finally keyword line present'
$summaryCallPattern = 'SummarizeBulletKingObservation\(exitReason, true\)'
$summaryCalls = @([regex]::Matches($observerText, $summaryCallPattern))
Assert-Eq ($summaryCalls.Count) 1 'exactly one summary call site (no copy outside the finally block)'
Assert ($summaryCalls[0].Index -gt $finallyMatch.Index) 'summary call sits after the finally keyword'
Assert ($observerText -match ('(?s)finally\s*\{[\s\S]{0,600}' + $summaryCallPattern)) 'cross-line: the summary call is inside the finally block (within 600 chars)'
Assert ($verdictsText.Contains('MISSING(input-dropped)')) 'dropped input is explicitly marked, never silent zero'
Assert ($verdictsText.Contains('UNCOVERED(product-gap:client-intro-no-material)')) 'verdict logic carries the A-class intro stamp'

# --- 规则 f：白名单 —— driverFiles 只列夹具自己的 driver；共享 harness 由 run.ps1 的 $files 显式入列 ---
Assert ($null -ne $config.driverFiles) 'fixture.json driverFiles present'
$drivers = @($config.driverFiles)
Assert-Eq ($drivers.Count) 1 'driverFiles lists exactly the fixture driver (#86 v2 whitelist shape)'
Assert-Eq ([string]$drivers[0]) "tests/fixtures/$id/RealPlayBossPresentationBulletKing.cs" 'driverFiles[0] is the fixture-local driver'
Assert (Test-Path -LiteralPath (Join-Path $project ([string]$drivers[0]))) 'fixture-local driver path exists'
foreach ($required in @('tests/RealPlayBossPresentationFixture.cs', 'tests/RealPlayProbe.cs', 'tests/run_real_play_probe.ps1')) {
    Assert ($runText.Contains($required)) "run.ps1 lists shared harness $required"
}
Assert (-not ($drivers -contains 'tests/RealPlayBossPresentationBulletKing.cs')) 'old arena driver must not be in driverFiles'
if ($null -ne $config.excludedDriverFiles) {
    Assert (@($config.excludedDriverFiles) -contains 'tests/RealPlayBossPresentationBulletKing.cs') 'legacy excludedDriverFiles keeps naming the old arena driver'
}
Assert (-not $runText.Contains('RealPlayProjectileInstanceArena')) 'run.ps1 must not reference the arena driver'

# --- 规则 f2：driver 与旧 arena driver 同为 partial class RealPlayProbe；driver 只登记夹具观测结构 ---
Assert ($observerText.Contains('partial class RealPlayProbe')) 'fixture driver extends the shared RealPlayProbe partial class'
Assert ($observerText.Contains('RegisterBossPresentationFixture(')) 'fixture driver registers itself through RegisterBossPresentationFixture'
$arenaMembers = @('bossPresentationKing', 'BossPresentationCase', 'bossPresentationToadie') | Where-Object { $observerText.Contains($_) }
Assert (@($arenaMembers).Count -eq 0) ('fixture driver must not reference arena members: ' + ($arenaMembers -join ','))

# --- 规则 g：双端收据进同一目录（包装脚本的既有形状） ---
Assert ($runText.Contains("foreach (`$role in @('A','B'))")) 'run.ps1 collects A and B receipts'
Assert ($runText.Contains('projectile-instance.json')) 'run.ps1 reads per-role receipts'
Assert ($runText.Contains('analyze_bulletking_receipts.py')) 'wrapper requires independent cross-check'
Assert ($runText.Contains('analysis.presentationPassed -eq $true')) 'wrapper accepts only analyzer-granted presentation'
Assert ($runText.Contains('Join-Path $outFull $role')) 'both receipts live under the same run directory'

# --- 规则 h：收尾/发布时机（相位快照 + final 标记 + finalized 自报） ---
$sharedHarnessText = Get-Content -LiteralPath (Join-Path $project 'tests/RealPlayBossPresentationFixture.cs') -Raw
Assert (@([regex]::Matches($sharedHarnessText, 'string line = "SNAPSHOT role=')).Count -eq 1) 'exactly one shared snapshot publisher'
Assert ($sharedHarnessText.Contains('if (BossFixtureIssue == 77) BossFixtureLogBoth("BK-" + line)')) 'Bullet King snapshot aliases the single shared publisher'
Assert ($sharedHarnessText -match 'final=" \+ \(final \? "true" : "false"\)') 'snapshot line carries final=true|false'
Assert ($sharedHarnessText -match 'samples=" \+ BossFixturePhaseSamples') 'snapshot line carries samples'
Assert ($sharedHarnessText -match 'reason=" \+ reason') 'snapshot line carries reason'
Assert ($observerText.Contains('BossFixturePublishSnapshot(exitReason, final)')) 'observer delegates final publication to the shared gate'
Assert (@([regex]::Matches($observerText, 'BK-OBSERVER finalized=' + [char]34 + ' \+ BkFinalized')).Count -eq 1) 'exactly one finalized marker driven by BkFinalized (not a literal)'
Assert ($observerText -match 'no-final-snapshot-yet') 'notes name the missing final snapshot'
Assert (@([regex]::Matches($observerText, 'SummarizeBulletKingObservation\(phase, false\)')).Count -eq 1) 'phase-transition snapshot call exists'
Assert ($observerText -match 'String\.Equals\(phase, "retired"') 'snapshot is taken on the retired phase'
Assert ($observerText -match 'String\.Equals\(phase, "death"') 'snapshot is taken on the death phase'
# 变异负控（R26：先自证替换发生，再断言同一条被判红）
$mutantFinal = $observerText -replace 'SummarizeBulletKingObservation\(exitReason, true\)', 'SummarizeBulletKingObservation(exitReason, false)'
Assert ($mutantFinal -ne $observerText) 'mutant: final-flag flip applied'
Assert (-not ($mutantFinal -match 'SummarizeBulletKingObservation\(exitReason, true\)')) 'mutant: final-flag flip is detected'
$mutantReason = $sharedHarnessText -replace 'reason=" \+ reason', ''
Assert ($mutantReason -ne $sharedHarnessText) 'mutant: reason removal applied'
Assert (-not ($mutantReason -match 'reason=" \+ reason')) 'mutant: reason removal is detected'

Write-Host "PASS bulletking fixture compliance: $checks checks ($id)"
