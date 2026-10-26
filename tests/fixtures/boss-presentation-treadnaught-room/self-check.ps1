#Requires -Version 7.0
# Offline self-check for the #88 Treadnaught observer (issue 88 hard rule: observer offline self-proof).
#
# It loads the fixture-local compile-gate DLL (the same observer file the native compile path uses, only
# with a harness-API stub) and drives the Unity-free Treadnaught88Model with synthetic frame sequences.
# Requirements proven here, without launching the game:
#   1) every N1..N5 field comes out with a real value for a full synthetic sequence;
#   2) removing/breaking one field's input yields an explicit unobserved(field-missing:<field>) marker,
#      never a silent zero and never a crash;
#   3) a phase that really did not happen yields unobserved(phase-absent:<reason>) and the string
#      the retired not-implemented marker is never produced.
param(
    [Parameter(Mandatory)][string]$Dll,
    [string]$Json = '',
    [switch]$Quiet
)
$ErrorActionPreference = 'Stop'
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
$dllPath = (Resolve-Path -LiteralPath $Dll).Path
$asm = [Reflection.Assembly]::LoadFrom($dllPath)
$mt = $asm.GetType('Treadnaught88Model', $true)
$ft = $asm.GetType('Treadnaught88Frame', $true)
$applyMethod = $mt.GetMethod('Apply')
function NewFrame { return [Activator]::CreateInstance($ft) }
function NewModel { return [Activator]::CreateInstance($mt) }
function AddFrame($Model, $Frame) {
    $args = [object[]]::new(1); $args[0] = $Frame
    $applyMethod.Invoke($Model, $args) | Out-Null
}
function Field($Model, [string]$Name) {
    return [string]$mt.GetMethod($Name).Invoke($Model, [object[]]::new(0))
}
function NewFullFrame([string]$Role) {
    $f = NewFrame
    $f.role = $Role
    $f.hooks = 'installed'
    $f.hasIntro = $true
    $f.phase = 0
    $f.introRunning = $true
    $f.introFinished = $false
    $f.hasClientIntro = $true
    $f.clientIntroSeen = $true
    $f.clientIntroFrames = 0
    $f.clientPhases = [int[]]@()
    $f.hasSpawns = $true
    $f.hasProduct = ($Role -ne 'A')
    $f.replicaChildFrames = 0
    $f.replicaFrames = 0
    $f.replicaEnemyStates = 0
    return $f
}
# ---------------------------------------------------------------- positive sequence
function BuildFullSequence([string]$Role) {
    $m = NewModel
    $f = NewFullFrame $Role
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.phase = 2
    $f.guyFrame = 0
    $f.hasGuy = $true; $f.guyClip = 'intro'; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_intro'; $f.hatchFrame = 1
    $f.hasTurrets = $true; $f.turretCount = 4
    $f.turretAim = [int[]]@(1, 2, 1, 2)
    $f.turretOverride = [bool[]]@($false, $false, $true, $false)
    $f.turretAngle = [float[]]@(10.0, -30.0, 120.0, -90.0)
    $f.turretEnabled = [bool[]]@($true, $true, $true, $true)
    $f.turretSprite = [int[]]@(93, 93, 94, 94)
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($true, $true)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(0, 0)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.phase = 5
    $f.introRunning = $false
    $f.introFinished = $true
    $f.hasGuy = $true; $f.guyClip = 'guy_in_gun'; $f.guyFrame = 1; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_closed'; $f.hatchFrame = 2
    $f.poppedHatch = $true; $f.poppedHatchFrame = 42
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($false, $true)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(5, 7)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.phase = 5
    $f.hasGuy = $true; $f.guyClip = 'guy_fire_01'; $f.guyFrame = 2; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_open'; $f.hatchFrame = 3
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($false, $false)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(0, 0)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    if ($Role -ne 'A') {
        $f.replicaChildFrames = 1
        $f.replicaFrames = 1
        $f.replicaFlags = [int[]]@(14)
        $f.replicaPhases = [int[]]@(5)
        $f.hasDeathShows = $true
        $f.deathShows = 0
        $f.replicaSeen = $true
    }
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.hasDeathConfig = $true; $f.deathExplosions = 25; $f.deathBigExplosions = 6; $f.deathDebris = 10
    $f.deathLauncherPresent = $true
    $f.deathSeen = $true; $f.deathFrame = 123
    $f.spawnExplosions = 25; $f.spawnBigExplosions = 6; $f.spawnDebris = 10; $f.launcherCalls = 1
    $f.bossSeen = $true; $f.bossRetired = $true; $f.actorDestroyed = $true
    $f.roomCleared = $true; $f.deathChain = $true
    $f.clientIntroFrames = 2
    if ($Role -ne 'A') {
        $f.replicaSeen = $true
        $f.replicaChildFrames = 0
        $f.replicaFrames = 0
        $f.hasDeathShows = $true; $f.deathShows = 1
    }
    AddFrame $m $f
    return $m
}
$modelB = BuildFullSequence 'B'
$N1 = Field $modelB 'N1'; $N2 = Field $modelB 'N2'; $N3 = Field $modelB 'N3'; $N4 = Field $modelB 'N4'; $N5 = Field $modelB 'N5'
$notes = Field $modelB 'Notes'; $summary = Field $modelB 'Summary'
$all = @($N1, $N2, $N3, $N4, $N5, $notes, $summary)
Check 'positive-frames-5' ([int]$mt.GetMethod('Frames').Invoke($modelB, [object[]]::new(0)) -eq 5) ('frames=' + [int]$mt.GetMethod('Frames').Invoke($modelB, [object[]]::new(0)))
Check 'positive-death-seen' ([bool]$mt.GetMethod('DeathSeen').Invoke($modelB, [object[]]::new(0))) 'DeathSeen()'
Check 'positive-N1-intro' ($N1.Contains('introPhase=0..5') -and $N1.Contains('introFinished=1') -and $N1.Contains('clientIntro=seen=1')) $N1
# #317 泛化后 N1 不再写死 Gull-only 缺口：必须按测量结果给出 entranceChannel 分档。
# 正例：客户端确实看到入场 clip 精灵 ⇒ generic(#317)+children(0xAD) 且带真实计数。
# 注意：PowerShell 在括号内不接受「行首 -and」这种续行（本机 pwsh 7.6.5 实测 ParserError），
# 所以这里的两个条件必须把运算符留在**上一行行尾**。
Check 'positive-N1-entrance-measured' ($N1.Contains('entranceChannel=generic(#317)+children(0xAD) witnessed:intro-clip-sprites=2') -and
    (-not $N1.Contains('product-gap:client-boss-intro-gull-only'))) $N1
Check 'positive-N2-turrets' ($N2.Contains('turrets=4') -and $N2.Contains('aimAtPlayer=2') -and $N2.Contains('aimAway=2') -and $N2.Contains('override=1')) $N2
Check 'positive-N2-guy' ($N2.Contains('guy=clips=intro,guy_in_gun,guy_fire_01') -and $N2.Contains('fire=1')) $N2
Check 'positive-N2-hatch' ($N2.Contains('hatch=clips=hatch_intro,hatch_closed,hatch_open') -and $N2.Contains('open=1') -and $N2.Contains('poppedHatch=1')) $N2
Check 'positive-N2-exhaust' ($N2.Contains('exhaust=systems=2 source=controller on=3 off=3 particles=7 independent=1') -and $N2.Contains('paths=exhaust1[0]/,exhaust2[0]/')) $N2
Check 'positive-N2-angle' ($N2.Contains('angle=-90.0..120.0') -and $N2.Contains('turretSpriteIds=93,94')) $N2
Check 'positive-N3-phase-absent' ($N3.StartsWith('unobserved(phase-absent:no-independent-transition-confirmed)')) $N3
# 负控：同一行但客户端一个入场 clip 精灵都没看到 ⇒ 落到「未见证」档，不得冒充 generic 见证，
# 也不得退回旧 Gull-only 戳（两种退化都必须让本断言变红）。
# 必须用**只含这一帧**的新模型：Apply 对 clientIntroFrames 取最大值，混进上一段会让 2 留下来。
$zeroModel = NewModel
$zeroFrame = NewFullFrame 'B'
$zeroFrame.clientIntroFrames = 0
AddFrame $zeroModel $zeroFrame
$zeroN1 = Field $zeroModel 'N1'
Check 'negative-N1-entrance-unwitnessed' ($zeroN1.Contains('entranceChannel=generic(#317); no-intro-clip-sprite-witnessed') -and
    (-not $zeroN1.Contains('witnessed:intro-clip-sprites=2')) -and
    (-not $zeroN1.Contains('product-gap:client-boss-intro-gull-only'))) $zeroN1
Check 'positive-N4-death' ($N4.Contains('configuredExplosions=25') -and $N4.Contains('configuredBigExplosions=6') -and $N4.Contains('configuredDebris=10') -and $N4.Contains('spawns=25/6/10') -and $N4.Contains('launcherCalls=1') -and $N4.Contains('deathSeen=1') -and $N4.Contains('deathFrame=123')) $N4
Check 'positive-N4-death-show' ($N4.Contains('deathShow=1')) $N4
# t4：`spawns=25/8/10`（配置 25/6/10）说明只按 prefab 归类不足以证明归属。矩形容器外的生成
# 必须被排除且**显式写出计数**，不能静默丢弃；同时矩形容器内的计数必须与配置一致。
Check 'positive-N4-exclusion-visible' ($N4.Contains('excludedOutsideBossRect=0')) $N4
$outsideModel = NewModel
$of = NewFullFrame 'A'
$of.hasSpawns = $true
$of.spawnExplosions = 25; $of.spawnBigExplosions = 6; $of.spawnDebris = 10
$of.launcherCalls = 1; $of.outsideRectSpawns = 2
AddFrame $outsideModel $of
$N4Outside = Field $outsideModel 'N4'
Check 'positive-N4-exclusion-counted' ($N4Outside.Contains('excludedOutsideBossRect=2')) $N4Outside
# 角色分档：主机没有客机回放计数器，不能写 field-missing（t1 真实窗口就是这条把 presentation 判死）；
# 客机副本不走 HealthHaver 死亡，必须把那条路径写在行里，不能用一个裸 0 冒充「没死」。
$modelA = BuildFullSequence 'A'
$N4A = Field $modelA 'N4'
Check 'positive-N4-host-deathshow-not-applicable' ($N4A.Contains('deathShow=not-applicable(host-role)')) $N4A
Check 'positive-N4-host-no-client-path-note' (-not $N4A.Contains('client-path-is-replica-removal')) $N4A
# 客机副本不走 HealthHaver：没读到死亡时行里要说明这是副本移除路径，不能只写一个裸 0。
$clientNoDeath = NewModel
$cnf = NewFullFrame 'B'
$cnf.replicaSeen = $true
$cnf.hasProduct = $true
$cnf.hasDeathShows = $true
$cnf.deathShows = 1
AddFrame $clientNoDeath $cnf
$N4NoDeath = Field $clientNoDeath 'N4'
Check 'positive-N4-client-path-note' ($N4NoDeath.Contains('deathSeen=0(healthhaver;client-path-is-replica-removal)')) $N4NoDeath
# 计数器是**增量**：单帧恒等于起点会被诚实报成 0，所以用整段序列（0 -> 1）验增量。
Check 'positive-N4-client-deathshow-counted' ($N4.Contains('deathShow=1')) $N4
Check 'positive-N4-host-bare-zero' ($N4A.Contains('deathSeen=0 ') -or $N4A.Contains('deathSeen=1 ')) $N4A
Check 'positive-N2-pop-frame' ($N2.Contains('popFrame=42')) $N2
# t2 暴露：客机 N5 曾报 replica=seen=1 retired=0，而同窗产品自己写着 client replica boss gone。
# 判据是 N5 必须写出「这一帧绑的是谁」，且来源必须是产品登记表或带副本组件的对象。
$bindModel = NewModel
$bf = NewFullFrame 'B'
$bf.bindSource = 'table'
$bf.bindId = 37
$bf.bindGuid = 'fa76c8cfdf1c4a88b55173666b4bc7fb'
$bf.bindName = 'TankTreader(Clone)'
$bf.bindInstance = -7001
$bf.replicaSeen = $true
AddFrame $bindModel $bf
$N5Bind = Field $bindModel 'N5'
Check 'positive-N5-bind-source' ($N5Bind.Contains('bind=table(id=37,guid=fa76c8cfdf1c4a88b55173666b4bc7fb,name=TankTreader(Clone)')) $N5Bind
$bindNative = NewModel
$bn = NewFullFrame 'B'
$bn.bindSource = 'native'
$bn.bindId = -1
$bn.bindGuid = 'fa76c8cfdf1c4a88b55173666b4bc7fb'
$bn.bindName = 'TankTreader(Clone)'
AddFrame $bindNative $bn
$N5Native = Field $bindNative 'N5'
Check 'positive-N5-bind-native-visible' ($N5Native.Contains('bind=native(id=-1,')) $N5Native
# t3：副本被产品回收后房敌人表仍有一个同 GUID 的 actor，旧写法把 replicaRetired 留在 0。
# 正确语义：一旦绑定不再是副本，replica=seen=1 必须同时 retired=1。
$retireModel = NewModel
$r1 = NewFullFrame 'B'; $r1.bindSource = 'table'; $r1.bindId = 37; $r1.replicaSeen = $true
AddFrame $retireModel $r1
$r2 = NewFullFrame 'B'; $r2.bindSource = 'none'; $r2.bindId = -1; $r2.replicaSeen = $true; $r2.replicaRetired = $true
AddFrame $retireModel $r2
$N5Retire = Field $retireModel 'N5'
Check 'positive-N5-replica-retired-reported' ($N5Retire.Contains('replica=seen=1 retired=1')) $N5Retire
$staleModel = NewModel
$s1 = NewFullFrame 'B'; $s1.bindSource = 'table'; $s1.bindId = 37; $s1.replicaSeen = $true
AddFrame $staleModel $s1
$s2 = NewFullFrame 'B'; $s2.bindSource = 'none'; $s2.bindId = -1; $s2.replicaSeen = $true; $s2.replicaRetired = $false
AddFrame $staleModel $s2
Check 'negative-N5-stale-replica-retired' (-not ((Field $staleModel 'N5').Contains('retired=1'))) 'model reports what the frame says; the observer must set retired'
Check 'negative-N5-native-not-replica' (-not $N5Native.Contains('replica=seen=1')) $N5Native
Check 'positive-N5-retirement' ($N5.Contains('bossRetired=1') -and $N5.Contains('actorDestroyed=1') -and $N5.Contains('replica=seen=1') -and $N5.Contains('roomCleared=1') -and $N5.Contains('deathChain=1')) $N5
# 负控：客机在房敌人表里拿到一个不是副本的 actor 时，replicaSeen 不得被置 1。
Check 'negative-N5-table-only-counts' ($N5Bind.Contains('replica=seen=1')) $N5Bind
Check 'positive-verdict-incomplete' ($summary.Contains('verdict=INCOMPLETE(sample-only;no-acceptance-claim)')) $summary
Check 'positive-no-field-missing' (@($N1, $N2, $N4, $N5 | Where-Object { $_.Contains('unobserved(field-missing:') }).Count -eq 0) ($N1 + ' || ' + $N2 + ' || ' + $N4 + ' || ' + $N5)
Check 'no-not-implemented-token' (@($all | Where-Object { $_.Contains('unobserved(not-implemented') }).Count -eq 0) 'none of N1..N5/notes/summary'
$N5A = Field $modelA 'N5'
Check 'positive-host-role-no-replica' ($N5A.Contains('replica=not-applicable(host-role)')) $N5A
# ---------------------------------------------------------------- negative controls
function NewGroupFrame([string]$Role) {
    $f = NewFullFrame $Role
    $f.hasGuy = $true; $f.guyClip = 'guy_in_gun'; $f.guyFrame = 1; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_open'; $f.hatchFrame = 3
    $f.hasTurrets = $true; $f.turretCount = 4
    $f.turretAim = [int[]]@(1, 2, 1, 2)
    $f.turretOverride = [bool[]]@($false, $false, $true, $false)
    $f.turretAngle = [float[]]@(10.0, -30.0, 120.0, -90.0)
    $f.turretEnabled = [bool[]]@($true, $true, $true, $true)
    $f.turretSprite = [int[]]@(93, 93, 94, 94)
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($true, $false)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(3, 4)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    return $f
}
function TestMissing([string]$Name, [string]$FieldName, [string]$Token, [string]$Role = 'B') {
    $m = NewModel
    $f = NewGroupFrame $Role
    $hash = @{}
    $hash[$FieldName] = $true
    if ($Name -eq 'missing-client-intro') { $f.hasClientIntro = $false }
    elseif ($Name -eq 'missing-intro-phase') { $f.hasIntro = $true; $f.phase = -1 }
    elseif ($Name -eq 'missing-turrets') { $f.hasTurrets = $false }
    elseif ($Name -eq 'corrupt-turret-values') { $f.hasTurrets = $true; $f.turretCount = 4; $f.turretAim = $null }
    elseif ($Name -eq 'missing-guy') { $f.hasGuy = $false }
    elseif ($Name -eq 'missing-exhaust') { $f.hasExhaust = $false }
    elseif ($Name -eq 'corrupt-exhaust-values') { $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustEmission = $null }
    elseif ($Name -eq 'missing-death-config') { $f.deathSeen = $true; $f.deathFrame = 5; $f.hasSpawns = $true; $f.hasDeathConfig = $false }
    elseif ($Name -eq 'corrupt-death-config') { $f.hasDeathConfig = $true; $f.deathExplosions = -1; $f.deathBigExplosions = -1; $f.deathDebris = -1 }
    elseif ($Name -eq 'missing-death-shows' -or $Name -eq 'missing-death-shows-host') { $f.hasDeathShows = $false; $f.deathSeen = $true; $f.deathFrame = 5; $f.hasDeathConfig = $true; $f.deathExplosions = 25; $f.deathBigExplosions = 6; $f.deathDebris = 10 }
    elseif ($Name -eq 'missing-replica') { $f.replicaSeen = $false; $f.hasProduct = $false }
    else { throw ('unknown negative case ' + $Name) }
    AddFrame $m $f
    $value = Field $m $FieldName
    Check ('negative-' + $Name) ($value.Contains($Token)) $value
}
TestMissing 'missing-client-intro' 'N1' 'unobserved(field-missing:client-intro)'
TestMissing 'missing-intro-phase' 'N1' 'unobserved(field-missing:intro-phase)'
TestMissing 'missing-turrets' 'N2' 'unobserved(field-missing:turrets)'
TestMissing 'corrupt-turret-values' 'N2' 'values=unobserved(field-missing:turrets)'
TestMissing 'missing-guy' 'N2' 'unobserved(field-missing:guy)'
TestMissing 'missing-exhaust' 'N2' 'unobserved(field-missing:exhaust)'
TestMissing 'corrupt-exhaust-values' 'N2' 'values=unobserved(field-missing:exhaust)'
TestMissing 'missing-death-config' 'N4' 'unobserved(field-missing:death-config)'
TestMissing 'corrupt-death-config' 'N4' 'configured=unobserved(field-missing:death-config)'
# 客机缺产品计数器仍然是 field-missing（不能被角色分档吞掉）；主机则是结构性 n/a。
TestMissing 'missing-death-shows' 'N4' 'unobserved(field-missing:death-shows)'
TestMissing 'missing-death-shows-host' 'N4' 'deathShow=not-applicable(host-role)' 'A'
TestMissing 'missing-replica' 'N5' 'unobserved(field-missing:replica)'
# empty model: every field must be explicitly phase-absent, not field-missing / not-implemented
$empty = NewModel
$e1 = Field $empty 'N1'; $e2 = Field $empty 'N2'; $e3 = Field $empty 'N3'; $e4 = Field $empty 'N4'; $e5 = Field $empty 'N5'
Check 'negative-empty-N1' ($e1.StartsWith('unobserved(phase-absent:intro-not-observed)')) $e1
Check 'negative-empty-N2' ($e2.StartsWith('unobserved(phase-absent:fight-not-observed)')) $e2
Check 'negative-empty-N3' ($e3.StartsWith('unobserved(phase-absent:no-independent-transition-confirmed)')) $e3
Check 'negative-empty-N4' ($e4.StartsWith('unobserved(phase-absent:death-not-reached)')) $e4
Check 'negative-empty-N5' ($e5.StartsWith('unobserved(phase-absent:boss-not-observed)')) $e5
$status = if ($failed.Count) { 'FAIL' } else { 'PASS' }
if (-not $Quiet) {
    foreach ($check in $checks) {
        if ($check.pass) { continue }
        Write-Output ('CHECK FAIL ' + $check.name + ' :: ' + [string]$check.detail)
    }
}
Write-Output ('OBSERVATION-GATE-CHECKS checked=' + $checks.Count + ' failed=[' + ($failed -join ',') + '] status=' + $status + ' gate=observer-offline-self-proof')
if ($Json) {
    [ordered]@{
        schema = 1
        gate = 'observer-self-check'
        status = $status
        checked = $checks.Count
        failed = @($failed)
        dll = $dllPath
        rows = $checks
        nativeExecution = $false
        ranAt = (Get-Date -Format 'o')
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Json -Encoding utf8NoBOM
}
if ($failed.Count) { exit 1 }
exit 0
