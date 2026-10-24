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

# --- 规则 c：路线形状（原生电梯直达 Boss 房 + 双端 gather） ---
Assert ($null -ne $config.route) 'route section present'
Assert-Eq ([string]$config.route.mode) 'native-elevator-direct-boss-room' 'route.mode'
Assert ($null -ne $config.route.steps) 'route.steps present'
Assert-Eq (@($config.route.steps).Count) 2 'route.steps count'
$step0 = @($config.route.steps)[0]
$step1 = @($config.route.steps)[1]
Assert-Eq ([string]$step0.kind) 'start-floor' 'steps[0].kind'
Assert-Eq ([int]$step0.floor) 1 'steps[0].floor (progression start, no elevator descend needed on floor 1)'
Assert-Eq ([string]$step1.kind) 'boss-door' 'steps[1].kind'
Assert-Eq ([int]$step1.targetFloor) 1 'steps[1].targetFloor'
Assert-Eq ([string]$step1.roomName) $roomName 'steps[1].roomName'
Assert-Eq ([string]$step1.bossGuid) $bossGuid 'steps[1].bossGuid'
Assert ($step1.gather -eq $true) 'steps[1].gather true (both ends gather at the elevator)'
Assert-Eq ([int]$config.route.normalRoomsCleared) 0 'route.normalRoomsCleared'
Assert ($config.route.pinUsed -eq $false) 'route.pinUsed false'
Assert-Eq ([string]$config.route.forbidden) 'none' 'route.forbidden'
Assert-Eq ([string]$config.route.characterAttack) 'unchanged' 'route.characterAttack unchanged'

# --- 规则 d：run.ps1 的收据判据（双端 roomEntry + 禁项 + 四行） ---
foreach ($needle in @('roomEntry', 'normalRoomsCleared', 'pinUsed', 'forbidden', 'fourLines.room',
        'fourLines.gather', 'fourLines.introCardBar', 'transportPassed', 'observation.status')) {
    Assert ($runText.Contains($needle)) "run.ps1 checks $needle"
}
Assert ($runText.Contains('$receipts.Count -eq 2')) 'run.ps1 requires both ends receipts'
Assert ($runText.Contains('argv-preview.txt')) 'run.ps1 records argv preview'
foreach ($banned in @('RunFloorProgression', 'Teleport', 'DirectSpawn', 'ForceSpawn', 'SpawnBoss',
        'PinRoom', 'RealPlayProjectileInstanceArena', 'RealPlayBossPresentationBulletKing.cs')) {
    Assert (-not $runText.Contains($banned)) "run.ps1 must not contain $banned"
}

# --- 规则 e：观察器默认 INCOMPLETE，不得自证 PASS ---
$observerText = Get-Content -LiteralPath $observerPath -Raw
Assert ($observerText.Contains('INCOMPLETE')) 'observer defaults INCOMPLETE'
Assert (-not ($observerText -match 'status\s*=\s*"PASS"')) 'observer must not hardcode PASS status'
Assert ($observerText.Contains('bossGuid = "' + $bossGuid + '"')) 'observer baked bossGuid'
Assert ($observerText.Contains('expectedRoom = "' + $roomName + '"')) 'observer baked roomName'
Assert ($observerText.Contains('issue = 77')) 'observer baked issue'

# --- 规则 f：driverFiles 显式列出，旧 arena 驱动不得入列 ---
Assert ($null -ne $config.driverFiles) 'fixture.json driverFiles present'
$drivers = @($config.driverFiles)
Assert ($drivers.Count -ge 4) 'driverFiles lists fixture driver + shared harness'
foreach ($required in @("tests/fixtures/$id/RealPlayBossPresentationBulletKing.cs",
        'tests/RealPlayBossPresentationFixture.cs', 'tests/RealPlayProbe.cs', 'tests/run_real_play_probe.ps1')) {
    Assert ($drivers -contains $required) "driverFiles contains $required"
    Assert (Test-Path -LiteralPath (Join-Path $project $required)) "driverFiles path exists: $required"
}
Assert (-not ($drivers -contains 'tests/RealPlayBossPresentationBulletKing.cs')) 'old arena driver excluded from driverFiles'
Assert (@($config.excludedDriverFiles) -contains 'tests/RealPlayBossPresentationBulletKing.cs') 'old arena driver explicitly excluded'
foreach ($driver in $drivers) {
    Assert (-not $driver.Contains('RealPlayProjectileInstanceArena')) "driver $driver is not the arena driver"
}

# --- 规则 g：双端收据进同一目录（包装脚本的既有形状） ---
Assert ($runText.Contains("foreach (`$role in @('A','B'))")) 'run.ps1 collects A and B receipts'
Assert ($runText.Contains('projectile-instance.json')) 'run.ps1 reads per-role receipts'
Assert ($runText.Contains('Join-Path $outFull $role')) 'both receipts live under the same run directory'

Write-Host "PASS bulletking fixture compliance: $checks checks ($id)"
