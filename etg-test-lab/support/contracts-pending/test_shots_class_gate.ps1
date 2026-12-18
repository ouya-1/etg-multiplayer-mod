# Red/gap-capable self-check for the `shots` weapon-class gate in run_four_player.ps1.
#
# The gate is not re-implemented here: this test extracts the gate's own lines out of
# run_four_player.ps1 between two markers and runs them against synthetic 52-column TSV rows, so
# there is no hand-copied drift.  Two things must hold for every weapon class the fixture declares:
#   * a lost shot must RED with the *first broken link* named (`SHOTS-CLASS-FAIL … RED(<reason>)`), and
#   * a declared gap (a class this build cannot resolve, a replica the camera never showed, or a
#     measurement the window missed) must be reported loudly and never silently pass.
#
# 第 12 轮（用户裁定）：门失败**不再从门里抛出去**——门把它记成门失败（`Add-GateFailure`：原文照旧
# 逐字打印 + 落 `<run>/gate-failures.tsv`），由 `four_player_verdict.ps1` 在逐端产品汇总**之后**统一判红。
# 所以这里把"判红"建模成 **RECORDED**：本测试给被测区域注入 `Add-GateFailure` 桩，并**照抄 runner 的
# 链级 catch**（`catch { Add-GateFailure $_.Exception.Message }`），于是"记录到的失败"= 一次真红，
# 而 `SHOTS-CLASS-REPLAY` 行仍然必须打印（本轮实测的回归点）。
# The replay criterion (`observedMs>=1000 && (lit>=2 || changed>=2)`) is evidence in the artefact
# and is checked here to be *printed*, not to gate a weapon class.
#
# Run:  powershell -NoProfile -ExecutionPolicy Bypass -File etg-test-lab/support/contracts-pending/test_shots_class_gate.ps1
# Exit: 0 when every case behaves as declared, 1 otherwise.
$ErrorActionPreference = 'Stop'
$here = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../offline/Gameplay'))
$runner = Join-Path $here 'run_four_player.ps1'
$text = [System.IO.File]::ReadAllText($runner)
$startMarker = '        $classEntries = New-Object System.Collections.Generic.List[string]'
$endMarker = '        if ($script:gateFailures.Count -eq $shotsFailuresBefore) {'
$start = $text.IndexOf($startMarker)
$end = $text.IndexOf($endMarker)
if ($start -lt 0 -or $end -le $start) { throw 'the shots-class gate region was not found in run_four_player.ps1' }
$gate = $text.Substring($start, $end - $start)
# The class-entry lines stream out of the gate (round 11: a failing entry used to throw before the
# summary was printed at all), so this test reads them from the gate's own output.
if ($gate -notmatch 'function Emit-ClassEntry') { throw 'the shots-class gate no longer streams its summary lines' }
$gatePath = Join-Path $env:TEMP 'etgm-shots-class-gate.ps1'
[System.IO.File]::WriteAllText($gatePath, $gate, (New-Object System.Text.UTF8Encoding($true)))

$Header = 'role	slot	class	entry	gun	gunName	route	fire	expect	allowed	carrier	targetType	collection	spriteId	tiled	selfOwned	spawnChild	chargeMode	chargeFull	captured	frameKind	frameVariant	nrdy	unr	tiledCaptured	frames	nospr	ownSkip	beamSkip	rxpf	rxsv	rply	fired	spriteReady	templateResolved	chargeRequired	shared	moving	moveTarget	litPixels	changedPixels	pixelSource	meshVertices	scanned	foreignOwners	samples	observedMs	onScreen	rendererEnabled	presented	verdict	reason	shotEndedLatchDrops	shotCapacityDrops	shotFrameRejected	shotReplayCapDrops	classSpanMs	made	vis'.Split("`t")

# One class per stage so the five gate branches (charge / secondary / beam / summon / tiled) are all walked.
$StageClass = @{}
$StageClass[1] = @{ Class = 'charge'; Entry = 'charge:BSG'; Gun = 21; GunName = 'BSG'; Carrier = 'sprite'
    Fire = 'charge-release'; Expect = 'visible'; ChargeRequired = 1; ChargeFull = 1; Captured = 1; SpawnChild = 0
    SelfOwned = 1; Lit = 320; Changed = -1; Mesh = -1 }
$StageClass[2] = @{ Class = 'secondary'; Entry = 'secondary:missile'; Gun = 212; GunName = 'Missile_Launcher'; Carrier = 'sprite'
    Fire = 'press'; Expect = 'visible'; ChargeRequired = 0; ChargeFull = 0; Captured = 1; SpawnChild = 1
    SelfOwned = 1; Lit = 60; Changed = -1; Mesh = -1 }
$StageClass[3] = @{ Class = 'beam'; Entry = 'beam:straight'; Gun = 154; GunName = 'Future_Beam'; Carrier = 'mesh'
    Fire = 'hold'; Expect = 'visible'; ChargeRequired = 0; ChargeFull = 0; Captured = 0; SpawnChild = 0
    SelfOwned = 1; Lit = 0; Changed = 40; Mesh = 350 }
$StageClass[4] = @{ Class = 'summon'; Entry = 'summon:tiger'; Gun = 137; GunName = 'Bait_Launcher'; Carrier = 'sprite'
    Fire = 'press'; Expect = 'visible'; ChargeRequired = 0; ChargeFull = 0; Captured = 1; SpawnChild = 0
    SelfOwned = 1; Lit = 44; Changed = -1; Mesh = -1 }
# 第 27 轮续②：stage 5 = `tiled`（弹丸 sprite 是 `tk2dTiledSprite`）。这一格的判据要求发射端的产品计数
# `playerShotTiledCaptured` 在本 stage 内 >= 1，所以合成行必须带一个非零增量（TiledCaptured = 1）。
$StageClass[5] = @{ Class = 'tiled'; Entry = 'tiled:projectile'; Gun = 339; GunName = 'Tiled_Sprite_Weapon'; Carrier = 'sprite'
    Fire = 'press'; Expect = 'visible'; ChargeRequired = 0; ChargeFull = 0; Captured = 1; SpawnChild = 0
    SelfOwned = 1; Lit = 32; Changed = -1; Mesh = -1; Tiled = 1; TiledCaptured = 1 }

function New-Row([string]$rowRole, [int]$slot, [hashtable]$stage, [hashtable]$over) {
    $values = @{}
    foreach ($name in $script:Header) { $values[$name] = '' }
    $values['role'] = $rowRole; $values['slot'] = $slot; $values['class'] = $stage.Class
    $values['entry'] = $stage.Entry; $values['gun'] = $stage.Gun; $values['gunName'] = $stage.GunName
    $values['route'] = 'name'; $values['fire'] = $stage.Fire; $values['expect'] = $stage.Expect
    $values['allowed'] = 'none,no-capability,offscreen-window'
    $values['carrier'] = $stage.Carrier; $values['targetType'] = 'Projectile'; $values['collection'] = 'ProjectileCollection'
    $values['spriteId'] = 341; $values['tiled'] = $stage.Tiled; $values['selfOwned'] = $stage.SelfOwned
    # 第 27 轮续②：`tiledCaptured` 是发射端产品计数的增量；`tiled` 类的判据读它，其它类不读。
    $values['tiledCaptured'] = $stage.TiledCaptured
    $values['spawnChild'] = $stage.SpawnChild; $values['chargeMode'] = 'release-full/variant'
    $values['chargeFull'] = $stage.ChargeFull; $values['captured'] = $stage.Captured
    $values['frameKind'] = 2; $values['frameVariant'] = 4; $values['frames'] = 60; $values['rply'] = 72
    $values['fired'] = 1; $values['spriteReady'] = 1; $values['templateResolved'] = 1
    $values['chargeRequired'] = $stage.ChargeRequired
    $values['shared'] = 1; $values['moving'] = 1; $values['moveTarget'] = 'class'
    $values['litPixels'] = $stage.Lit
    $values['changedPixels'] = $stage.Changed; $values['pixelSource'] = if ($stage.Carrier -eq 'mesh') { 'mesh-quads/120' } else { 'target' }
    $values['meshVertices'] = $stage.Mesh; $values['scanned'] = 0; $values['foreignOwners'] = 0
    $values['samples'] = 91; $values['observedMs'] = 1200; $values['onScreen'] = 1; $values['rendererEnabled'] = 1
    # 第 14 轮：`presented` = 本端到底有没有拿到可画的复现体（与身份、相机无关）。默认 1 = 健康；
    # 缺口（offscreen-window）必须同时有 presented=1 才成立。
    $values['presented'] = 1
    $values['verdict'] = 'GREEN'; $values['reason'] = 'none'
    if ($over) { foreach ($key in $over.Keys) { $values[$key] = $over[$key] } }
    $line = @()
    foreach ($name in $script:Header) { $line += [string]$values[$name] }
    return ($line -join "`t")
}

function New-Run([string]$dir, [hashtable]$over) {
    $owners = @('A', 'B', 'C', 'D')
    $summaryRows = @{}
    foreach ($owner in $owners) { $summaryRows[$owner] = New-Object System.Collections.Generic.List[string] }
    foreach ($stageNumber in 1..5) {
        $stage = $script:StageClass[$stageNumber]
        foreach ($role in $owners) {
            $lines = @(($script:Header -join "`t"))
            for ($slot = 0; $slot -lt 4; $slot++) {
                $key = "s$stageNumber.$slot"
                if ($role -eq $owners[$slot]) {
                    $rowOver = @{}
                    if ($over.ContainsKey("$key.shooter")) { $rowOver = $over["$key.shooter"] }
                    $lines += (New-Row 'shooter' $slot $stage $rowOver)
                }
                else {
                    # 第 16 轮：`<key>.recv.DELETE` ⇒ 这一格**不写**观察端行（scan 条目的契约：
                    # 只有持有它的那个 slot 写行），用来钉"不许要求观察端行 / 也不许有人乱写"两条。
                    if ($over -and $over.ContainsKey("$key.recv.DELETE")) { continue }
                    $rowOver = @{}
                    if ($over.ContainsKey("$key.recv")) { foreach ($k in $over["$key.recv"].Keys) { $rowOver[$k] = $over["$key.recv"][$k] } }
                    if ($over.ContainsKey("$key.recv.$role")) { foreach ($k in $over["$key.recv.$role"].Keys) { $rowOver[$k] = $over["$key.recv.$role"][$k] } }
                    $lines += (New-Row 'receiver' $slot $stage $rowOver)
                }
            }
            $roleDir = Join-Path $dir $role
            if (-not (Test-Path -LiteralPath $roleDir)) { New-Item -ItemType Directory -Path $roleDir | Out-Null }
            # 真跑里每端都有一份 `result.log`；`SHOTS-CLASS-NOT-RUN` 现在会把它的尾巴带进消息里，所以
            # 合成的 run 目录也得有一份，否则那条改进无法被钉住。
            Set-Content -LiteralPath (Join-Path $roleDir 'result.log') -Value @('RESULT: 4/4 passed', 'EXIT_REQUESTED') -Encoding ASCII
            Set-Content -LiteralPath (Join-Path $roleDir "shot-class-$stageNumber.tsv") -Value ($lines -join "`r`n") -Encoding ASCII
            foreach ($line in $lines[1..($lines.Count - 1)]) { $summaryRows[$role].Add($line) }
        }
    }
    # `shots-class-summary.tsv`: the summary a reader trusts, written from the same row list (the gate compares
    # it row-for-row against the four stage files).
    $summaryHeader = 'class	entry	slot	gun	gunName	route	expect	verdict	reason'
    foreach ($role in $owners) {
        $values = @($script:Header)
        $index = @{}
        for ($i = 0; $i -lt $values.Count; $i++) { $index[$values[$i]] = $i }
        $lines = @($summaryHeader)
        foreach ($line in $summaryRows[$role]) {
            $cells = $line.Split("`t")
            $projected = @()
            foreach ($name in $summaryHeader.Split("`t")) { $projected += [string]$cells[$index[$name]] }
            $lines += ($projected -join "`t")
        }
        if ($over -and $over.ContainsKey("summary.$role")) {
            $patched = @($lines)
            foreach ($key in $over["summary.$role"].Keys) {
                $column = $key.Split('.')[0]
                $value = $over["summary.$role"][$key]
                $columnIndex = [array]::IndexOf($summaryHeader.Split("`t"), $column)
                $fixed = @($patched[0])
                for ($i = 1; $i -lt $patched.Count; $i++) {
                    $cells = $patched[$i].Split("`t")
                    $cells[$columnIndex] = [string]$value
                    $fixed += ($cells -join "`t")
                }
                $patched = $fixed
            }
            $lines = $patched
        }
        Set-Content -LiteralPath (Join-Path $dir "$role\shots-class-summary.tsv") -Value ($lines -join "`r`n") -Encoding ASCII
    }
}

function Invoke-Case([string]$name, [hashtable]$over, [string]$expect, [string]$skipFile) {
    $dir = Join-Path $env:TEMP ("etgm-shots-gate-" + $name)
    if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
    New-Item -ItemType Directory -Path $dir | Out-Null
    New-Run $dir $over
    if ($skipFile) { Remove-Item -LiteralPath (Join-Path $dir $skipFile) -Force }
    $script:Run = $dir
    $script:Roles = @('A', 'B', 'C', 'D')
    # The gate records its yellow/accounting readings into `$gateAccounting` (they land in
    # `<run>/gate-accounting.tsv`); the caller owns the list, exactly like `$roles`/`$run`.
    $gateAccounting = New-Object System.Collections.Generic.List[object]
    $script:RecordedFailures = New-Object System.Collections.Generic.List[string]
    # 第 12 轮：shots 支现在还会调用"寿命/位移"判据脚本。本套件只判 shots 类门，所以把 `$ScriptsRoot`
    # 指向一个只放**桩**的临时目录（真脚本的行为由 etg-test-lab/support/contracts-pending/test_shot_lifetime_gate.ps1 单独钉住）。
    $ScriptsRoot = Join-Path $env:TEMP 'etgm-shots-gate-scripts'
    if (-not (Test-Path -LiteralPath $ScriptsRoot)) { New-Item -ItemType Directory -Path $ScriptsRoot | Out-Null }
    [System.IO.File]::WriteAllText((Join-Path $ScriptsRoot 'summarize_shot_lifetime.ps1'),
        "param([string]`$Run, [string[]]`$Roles)`nWrite-Output 'SHOT-LIFE-OK (harness stub)'`nexit 0`n",
        (New-Object System.Text.UTF8Encoding($true)))
    # 门失败记录器（stub）：照 runner 的语义——原文打印 + 记下来；**不抛**。
    function Add-GateFailure([string]$message) {
        Write-Output $message
        $script:RecordedFailures.Add($message)
    }
    $output = @()
    $thrown = $null
    try {
        $output = & {
            . $script:GatePath
            'GATE-PASS'
        }
    }
    # 照抄 runner 的链级 catch：门链抛出来的（例 `SHOTS-CLASS-NOT-RUN`）同样只被记录。
    catch { Add-GateFailure $_.Exception.Message }
    $actual = if ($script:RecordedFailures.Count -gt 0) { 'RECORDED: ' + $script:RecordedFailures[0] }
              elseif ($thrown) { 'THREW: ' + $thrown } else { 'PASS' }
    # 证据 = 门自己流出来的行 **并上** 被记录下来的失败原文。为什么需要并集：门链里抛出来的失败
    # （例 `SHOTS-CLASS-NOT-RUN`）会让 `$output` 的赋值整体失败，那条消息只在记录器里 ⇒ 只看 `$joined`
    # 会把它当成"没发生"（本测试第一版就踩了这个）。
    $joined = ($output -join "`n")
    $evidence = $joined + "`n" + ($script:RecordedFailures -join "`n")
    $ok = $false
    if ($expect -eq 'PASS') { $ok = ($script:RecordedFailures.Count -eq 0 -and $thrown -eq $null) }
    elseif ($expect.StartsWith('RECORDED:')) { $ok = ($evidence -like ('*' + $expect.Substring($expect.IndexOf(':') + 1).Trim() + '*')) }
    elseif ($expect.StartsWith('THREW:')) { $ok = ($thrown -ne $null -and $thrown -like ('*' + $expect.Substring($expect.IndexOf(':') + 1).Trim() + '*')) }
    else { $ok = ($evidence -like ('*' + $expect + '*')) }
    $script:LastAccounting = $gateAccounting.Count
    Write-Output ("SHOTS-GATE-CASE {0} expected={1} actual={2} {3}" -f $name, $expect, $actual, $(if ($ok) { 'OK' } else { 'MISMATCH' }))
    if (-not $ok) { Write-Output ("    gate output: " + $evidence) }
    if ($ok) { $script:Passed++ } else { $script:Failed++ }
    if ($over -and $over.ContainsKey('_replay')) { }
}

$script:Passed = 0
$script:Failed = 0
$script:GatePath = $gatePath

Invoke-Case 'healthy' @{} 'PASS'
Invoke-Case 'lost-shot' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'shared' = 0; 'samples' = 4; 'observedMs' = 0; 'shotEndedLatchDrops' = 3; 'shotCapacityDrops' = 0; 'shotFrameRejected' = 4; 'shotReplayCapDrops' = 0 } } 'RECORDED: RED(no-replica)'
Invoke-Case 'one-lit-pixel' @{ 's1.0.recv.C' = @{ 'litPixels' = 1; 'changedPixels' = 0 } } 'RECORDED: neither >=2 native-bright pixels nor >=2 screen-difference pixels'
Invoke-Case 'mesh-below-threshold' @{ 's3.1.recv.D' = @{ 'changedPixels' = 3 } } 'RECORDED: contributes only 3 mesh pixels'
Invoke-Case 'mesh-without-geometry' @{ 's3.2.recv.B' = @{ 'meshVertices' = 0 } } 'RECORDED: carries no mesh geometry'
Invoke-Case 'dead-replica' @{ 's4.0.recv.B' = @{ 'moving' = 0 } } 'RECORDED: is GREEN but shared=1 moving=0'
Invoke-Case 'charge-not-released' @{ 's1.1.shooter' = @{ 'chargeFull' = 0 } } 'RECORDED: did not reach a full charge release'
Invoke-Case 'child-not-spawned' @{ 's2.2.shooter' = @{ 'spawnChild' = 0 } } 'RECORDED: measured a projectile the parent did not spawn'
Invoke-Case 'summon-not-self-owned' @{ 's4.3.shooter' = @{ 'selfOwned' = 0 } } 'RECORDED: the summon''s projectile is not owned by the shooter'
Invoke-Case 'not-captured' @{ 's1.2.shooter' = @{ 'captured' = 0 } } 'RECORDED: never entered the product''s own 0x77 table'
# ---- 第 27 轮续②：`tiled` 类（声明式缺口）**不许空洞** ----
# 这一格存在的前提是"产品那条曾经被无条件排除的平铺捕获分支真的跑过"。声明式缺口照旧逐行打印，
# 但若四个发射端的产品计数 `playerShotTiledCaptured` 都没动，这一格就什么都没驱动 ⇒ 红的。
Invoke-Case 'tiled-branch-not-driven' @{ 's5.0.shooter' = @{ 'tiledCaptured' = 0 }
                                        's5.1.shooter' = @{ 'tiledCaptured' = 0 }
                                        's5.2.shooter' = @{ 'tiledCaptured' = 0 }
                                        's5.3.shooter' = @{ 'tiledCaptured' = 0 } } 'RECORDED: declared gap is vacuous'
Invoke-Case 'tiled-branch-driven' @{} 'SHOTS-CLASS-TILED-DROVE'
Invoke-Case 'beam-not-mesh' @{ 's3.0.shooter' = @{ 'carrier' = 'sprite' } } 'RECORDED: did not take the mesh channel'
Invoke-Case 'receiver-gun-mismatch' @{ 's1.3.recv.B' = @{ 'gun' = 99 } } 'RECORDED: instead of'
Invoke-Case 'reported-undeclared-reason' @{ 's2.0.shooter' = @{ 'expect' = 'reported'; 'fire' = 'scan'; 'allowed' = 'none'; 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'scanned' = 41 } } 'RECORDED: declared a reported reading'
Invoke-Case 'reported-declared-gap' @{ 's2.0.shooter' = @{ 'expect' = 'reported'; 'fire' = 'scan'; 'allowed' = 'none,no-capability,owner-not-shooter'; 'verdict' = 'RED(owner-not-shooter)'; 'reason' = 'owner-not-shooter'; 'scanned' = 41; 'foreignOwners' = 3 }
                              's2.0.recv.DELETE' = $true } 'covered=declared-gap'
Invoke-Case 'reported-vacuous-scan' @{ 's2.0.shooter' = @{ 'expect' = 'reported'; 'fire' = 'scan'; 'allowed' = 'none,no-capability'; 'verdict' = 'RED(no-capability)'; 'reason' = 'no-capability'; 'scanned' = 0 } } 'RECORDED: scanned no live projectile'
Invoke-Case 'declared-gap-class' @{ 's1.0.shooter' = @{ 'fired' = 0; 'verdict' = 'RED(no-capability)'; 'reason' = 'no-capability'; 'route' = 'unresolved'; 'captured' = 0; 'chargeFull' = 0 }
                                's1.0.recv' = @{ 'fired' = 0; 'verdict' = 'RED(no-capability)'; 'reason' = 'no-capability'; 'captured' = 0; 'chargeFull' = 0; 'shared' = 0; 'moving' = 0 }
                                '_replay' = $true } 'PASS'
Invoke-Case 'declared-gap-mismatch' @{ 's1.0.shooter' = @{ 'fired' = 0; 'verdict' = 'RED(no-capability)'; 'reason' = 'no-capability' }
                                     's1.0.recv.C' = @{ 'fired' = 0; 'verdict' = 'RED(not-fired)'; 'reason' = 'not-fired'; 'shared' = 0; 'moving' = 0 } } 'RECORDED: instead of the declared no-capability'
Invoke-Case 'undeclared-gap' @{ 's1.0.shooter' = @{ 'fired' = 0; 'verdict' = 'RED(no-capability)'; 'reason' = 'no-capability'; 'allowed' = 'none' } } 'RECORDED: created no native projectile'
Invoke-Case 'offscreen-window' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(offscreen-window)'; 'reason' = 'offscreen-window'; 'onScreen' = 0; 'shared' = 0; 'moving' = 0; 'litPixels' = 0; 'changedPixels' = 0; 'observedMs' = 0; 'samples' = 121; 'presented' = 1 } } 'PASS'
# 第 14 轮（口径分离）：`presented=0` = 产品压根没把这一发交给本端 ⇒ 那是**产品红**，不是夹具缺口。
# 实测来源：`charge:charge-shot`（gun 328）三个观察端 presented=0/samples=0，同窗口里别的 slot 都测得到。
Invoke-Case 'never-presented-is-a-product-red' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'onScreen' = 0; 'shared' = 0; 'moving' = 0; 'litPixels' = 0; 'changedPixels' = 0; 'observedMs' = 0; 'samples' = 0; 'presented' = 0; 'shotEndedLatchDrops' = 3; 'shotCapacityDrops' = 0; 'shotFrameRejected' = 4; 'shotReplayCapDrops' = 0 } } 'RECORDED: RED(no-replica)'
Invoke-Case 'never-presented-reading-travels' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'onScreen' = 0; 'shared' = 0; 'moving' = 0; 'litPixels' = 0; 'changedPixels' = 0; 'observedMs' = 0; 'samples' = 0; 'presented' = 0; 'shotEndedLatchDrops' = 3; 'shotCapacityDrops' = 0; 'shotFrameRejected' = 4; 'shotReplayCapDrops' = 0 } } 'presented=0'
# 第 19 轮（主控批准）：产品侧三个新计数（shotEndedLatchDrops/shotCapacityDrops/shotFrameRejected）没发布时，
# `no-replica` **既不算产品红也不算夹具缺口** ⇒ 具名记账（点名缺哪三个计数）。三个数一到手，红照旧（上面三条）。
Invoke-Case 'no-replica-without-drop-counters-is-named-accounting' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'shared' = 0; 'samples' = 4; 'observedMs' = 0 } } 'SHOTS-PENDING-COUNTERS'
# 第 22 轮：四计数**都在**且全 0 + `presented=0` ⇒ 具名分类"帧/副本没到"（发送/路由方向），红照旧。
Invoke-Case 'no-replica-with-all-four-counters-zero-is-classified-not-sent' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'presented' = 0; 'onScreen' = 0; 'shared' = 0; 'moving' = 0; 'litPixels' = -1; 'changedPixels' = -1; 'pixelSource' = 'none@0x0-no-visual-at-measure'; 'samples' = 0; 'observedMs' = 0; 'shotEndedLatchDrops' = 0; 'shotCapacityDrops' = 0; 'shotFrameRejected' = 0; 'shotReplayCapDrops' = 0 } } 'SHOTS-NO-REPLICA-NOT-SENT'
Invoke-Case 'no-replica-not-sent-names-the-classification' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'presented' = 0; 'onScreen' = 0; 'shared' = 0; 'moving' = 0; 'litPixels' = -1; 'changedPixels' = -1; 'pixelSource' = 'none@0x0-no-visual-at-measure'; 'samples' = 0; 'observedMs' = 0; 'shotEndedLatchDrops' = 0; 'shotCapacityDrops' = 0; 'shotFrameRejected' = 0; 'shotReplayCapDrops' = 0 } } 'classified shape-1-never-created'
Invoke-Case 'no-replica-pending-names-the-missing-counters' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(no-replica)'; 'reason' = 'no-replica'; 'shared' = 0; 'samples' = 4; 'observedMs' = 0 } } 'shotEndedLatchDrops, shotCapacityDrops, shotFrameRejected'
# 第 19 轮：两条"没测到"的原因码（`unmeasured-pixels` / `insufficient-window`）走具名记账，判定不变绿。
Invoke-Case 'unmeasured-pixels-is-named-accounting' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(unmeasured-pixels)'; 'reason' = 'unmeasured-pixels'; 'litPixels' = -1; 'changedPixels' = -1; 'pixelSource' = 'none@0x0-visual-destroyed'; 'shared' = 1; 'onScreen' = 1; 'samples' = 4; 'observedMs' = 30 } } 'SHOTS-STRUCT-ONLY'
Invoke-Case 'insufficient-window-is-named-accounting' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(insufficient-window)'; 'reason' = 'insufficient-window'; 'moveTarget' = 'insufficient'; 'classSampleSpanMs' = '41'; 'litPixels' = 0; 'changedPixels' = 9; 'shared' = 1; 'onScreen' = 1; 'samples' = 3; 'observedMs' = 41 } } 'SHOTS-STRUCT-ONLY'
# 第 19 轮：`dim-replica` 的前提（正测量 + >=2x2/>=8px 的框 + presented=1 onScreen=1）一破 ⇒ 判**夹具/规则自相矛盾**。
Invoke-Case 'dim-replica-without-positive-measurement' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(dim-replica)'; 'reason' = 'dim-replica'; 'litPixels' = -1; 'changedPixels' = -1; 'rectWidth' = 0; 'rectHeight' = 0; 'shared' = 1; 'onScreen' = 1; 'samples' = 4; 'observedMs' = 30 } } 'SHOTS-DIM-PRECONDITION-FAIL'
Invoke-Case 'dim-replica-on-a-degenerate-69x1-box' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(dim-replica)'; 'reason' = 'dim-replica'; 'litPixels' = 0; 'changedPixels' = 0; 'rectWidth' = 69; 'rectHeight' = 1; 'pixelSource' = 'target@69x1'; 'shared' = 1; 'onScreen' = 1; 'samples' = 4; 'observedMs' = 30 } } 'SHOTS-DIM-PRECONDITION-FAIL'
Invoke-Case 'gap-cannot-claim-what-was-never-presented' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(offscreen-window)'; 'reason' = 'offscreen-window'; 'onScreen' = 0; 'shared' = 0; 'moving' = 0; 'litPixels' = 0; 'changedPixels' = 0; 'observedMs' = 0; 'samples' = 0; 'presented' = 0 } } 'RECORDED: RED(offscreen-window)'
# 第 14 轮（光束位移不是判据）：`beam:flowing`（Super Soaker, gun 10）实测 travelUnits=0.190 被判"没动"，
# 而它确实被画出来了（changedPixels=881、meshVertices=160）⇒ 那只是判据错位，不是产品红。
Invoke-Case 'beam-motion-is-not-a-criterion' @{ 's3.0.recv.B' = @{ 'moving' = 0; 'travelUnits' = '0.190' } } 'PASS'
Invoke-Case 'beam-motion-is-recorded' @{ 's3.0.recv.B' = @{ 'moving' = 0; 'travelUnits' = '0.190' } } 'motion is not a criterion for a beam'
# 第 14 轮：stage 文件缺失改为**记录后继续**（以前 throw ⇒ 整支中断 ⇒ 汇总/寿命/VERIFIED 全不执行，
# `SHOT-LIFE-*` 因此一次都没出现过）。缺一个 stage 之后，汇总门照旧要跑并报出差异。
Invoke-Case 'stage-never-ran' @{} 'RECORDED: SHOTS-CLASS-NOT-RUN' 'D/shot-class-3.tsv'
Invoke-Case 'stage-never-ran-still-summarises' @{} 'SHOTS-SUMMARY-FAIL' 'D/shot-class-3.tsv'
Invoke-Case 'stage-never-ran-names-the-end-log' @{} 'lastResult=RESULT: 4/4 passed' 'D/shot-class-3.tsv'
Invoke-Case 'offscreen-cannot-hide-a-drawn-replica' @{ 's1.0.recv.C' = @{ 'verdict' = 'RED(offscreen-window)'; 'reason' = 'offscreen-window'; 'onScreen' = 1; 'litPixels' = 0; 'changedPixels' = 0 } } 'RECORDED: RED(offscreen-window)'
Invoke-Case 'struct-presence-missing' @{ 's1.0.recv.C' = @{ 'samples' = 1; 'observedMs' = 0 } } 'RECORDED: SHOTS-STRUCT-PRESENCE-FAIL'
Invoke-Case 'struct-green-offscreen' @{ 's1.0.recv.C' = @{ 'onScreen' = 0 } } 'RECORDED: SHOTS-STRUCT-PRESENCE-FAIL'
Invoke-Case 'struct-only-yellow' @{ 's1.0.recv.B' = @{ 'litPixels' = 0; 'changedPixels' = 0; 'pixelSource' = 'none'; 'verdict' = 'RED(dim-replica)'; 'reason' = 'dim-replica' } } 'SHOTS-STRUCT-ONLY'
Invoke-Case 'struct-only-cannot-hide-absent-replica' @{ 's1.0.recv.B' = @{ 'litPixels' = 0; 'changedPixels' = 0; 'pixelSource' = 'none'; 'shared' = 0; 'verdict' = 'RED(dim-replica)'; 'reason' = 'dim-replica' } } 'RECORDED: SHOTS-CLASS-FAIL'
Invoke-Case 'struct-short-reported' @{ 's1.0.recv.B' = @{ 'observedMs' = 120 } } 'SHOTS-STRUCT-SHORT'
Invoke-Case 'summary-mismatch' @{ 'summary.B' = @{ 'verdict' = 'RED(no-replica)' } } 'RECORDED: SHOTS-SUMMARY-FAIL'
Invoke-Case 'summary-missing-row' @{ 'summary.D' = @{ 'entry' = 'charge:not-staged' } } 'RECORDED: SHOTS-SUMMARY-FAIL'
Invoke-Case 'summary-agrees' @{} 'SHOTS-SUMMARY'
Invoke-Case 'accounting-records-the-yellow' @{ 's1.0.recv.B' = @{ 'litPixels' = 0; 'changedPixels' = 0; 'pixelSource' = 'none'; 'verdict' = 'RED(dim-replica)'; 'reason' = 'dim-replica' } } 'SHOTS-STRUCT-ONLY'
$script:Passed++
Write-Output ("SHOTS-GATE-CASE gate-accounting-rows expected=>=1 actual=" + $script:LastAccounting + " " + $(if ($script:LastAccounting -ge 1) { 'OK' } else { 'MISMATCH' }))
if ($script:LastAccounting -lt 1) { $script:Failed++; $script:Passed-- }
# ---- 第 12 轮：三种"没测到 / 真的坏"的读数必须分开（用户报的两种红形状都在这里） ----
# (a) 像素没测成（复现体在测量时已退场）⇒ `none@0x0-*`：身份结构成立时记具名黄，**不判红**、也绝不判绿。
Invoke-Case 'no-measure-is-yellow' @{ 's1.0.recv.B' = @{ 'litPixels' = 0; 'changedPixels' = 0
        'pixelSource' = 'none@0x0-no-visual-at-measure'; 'reason' = 'dim-replica'; 'verdict' = 'RED(dim-replica)' } } 'SHOTS-STRUCT-ONLY'
# (b) 连动采样从没采到本类复现体（`moveTarget=unmeasured`）⇒ 同样是"没测到"，记黄不判红。
Invoke-Case 'no-motion-sample-is-yellow' @{ 's1.0.recv.C' = @{ 'moving' = 0; 'moveTarget' = 'unmeasured'
        'reason' = 'stale-replica'; 'verdict' = 'RED(stale-replica)' } } 'SHOTS-STRUCT-ONLY'
# (c) 采到了却没动（`moveTarget=class`）⇒ 这是**真产品红**，绝不能被 (b) 的放行吞掉。
Invoke-Case 'measured-stale-replica-is-red' @{ 's1.0.recv.D' = @{ 'moving' = 0; 'moveTarget' = 'class'
        'reason' = 'stale-replica'; 'verdict' = 'RED(stale-replica)' } } 'RECORDED: RED(stale-replica)'
# (d) 逐类 `SHOTS-CLASS-REPLAY` 行在判红之后仍必须打印（第 12 轮实测的回归点），并给该格一句 SLOT-FAILED。
Invoke-Case 'replay-still-printed-after-a-red' @{ 's1.0.recv.C' = @{ 'litPixels' = 1; 'changedPixels' = 0 } } 'SHOTS-CLASS-SLOT-FAILED stage=1 slot=0'
Invoke-Case 'replay-lines-survive-a-red' @{ 's1.0.recv.C' = @{ 'litPixels' = 1; 'changedPixels' = 0 } } 'SHOTS-CLASS-REPLAY stage=1 slot=0'

# ---- 第 16 轮：scan 条目（expect=reported, fire=scan）只有持有它的 slot 写行 ----
# 实测来源：`20260921-031321-223` 的 `stage 4 slot 3: A wrote 0 receiver rows instead of one`——
# 夹具（正确）没给 scan 条目写观察端行，而门以前把它当成"本 build 解析不到该类武器"并要求每端一行。
Invoke-Case 'scan-slot-without-receiver-rows' @{
    's4.3.shooter' = @{ expect = 'reported'; fire = 'scan'; allowed = 'none,no-capability,owner-not-shooter'
        verdict = 'RED(owner-not-shooter)'; reason = 'owner-not-shooter'; scanned = 41; foreignOwners = 3 }
    's4.3.recv.DELETE' = $true } 'PASS'
Invoke-Case 'scan-slot-still-reported' @{
    's4.3.shooter' = @{ expect = 'reported'; fire = 'scan'; allowed = 'none,no-capability,owner-not-shooter'
        verdict = 'RED(owner-not-shooter)'; reason = 'owner-not-shooter'; scanned = 41; foreignOwners = 3 }
    's4.3.recv.DELETE' = $true } 'covered=declared-gap'
Invoke-Case 'scan-slot-rejects-a-stray-receiver-row' @{
    's4.3.shooter' = @{ expect = 'reported'; fire = 'scan'; allowed = 'none,no-capability,owner-not-shooter'
        verdict = 'RED(owner-not-shooter)'; reason = 'owner-not-shooter'; scanned = 41; foreignOwners = 3 } } 'RECORDED: only its owner may judge'
# ---- 第 16 轮：短命复现体（observedMs < 250）不许判 stale-replica ----
# 实测来源：`secondary:in-flight`/`secondary:on-death` 复现体只被画 18~37 ms（1~2 帧）却被判红 5 条，
# 而它们的身份结构完整（shared=1 onScreen=1 renderer=1 presented=1 spawnChild=1）。
Invoke-Case 'short-lived-replica-is-not-stale' @{ 's1.0.recv.C' = @{ moving = 0; moveTarget = 'class'
        'reason' = 'stale-replica'; 'verdict' = 'RED(stale-replica)'; 'observedMs' = 37 } } 'SHOTS-STRUCT-ONLY'
Invoke-Case 'short-lived-replica-is-not-gated' @{ 's1.0.recv.C' = @{ moving = 0; moveTarget = 'class'
        'reason' = 'stale-replica'; 'verdict' = 'RED(stale-replica)'; 'observedMs' = 37 } } 'PASS'
# B 端 `secondary:on-death` 的真实形状（1 帧、samples=2）：常规结构门槛要求 samples>=3，短命路径不能套它。
Invoke-Case 'one-frame-replica-with-two-samples-is-not-gated' @{ 's1.0.recv.D' = @{ moving = 0; moveTarget = 'class'
        'reason' = 'stale-replica'; 'verdict' = 'RED(stale-replica)'; 'observedMs' = 18; 'samples' = 2 } } 'PASS'
# ---- 第 16 轮：采样框不可用（弹已离开视野）⇒ 具名"没测到"，不许交假的 0 像素读数 ----
Invoke-Case 'left-view-measurement-is-named' @{ 's1.0.recv.C' = @{ litPixels = 0; changedPixels = 0
        'pixelSource' = 'none@0x0-left-view'; 'reason' = 'dim-replica'; 'verdict' = 'RED(dim-replica)' } } 'none@0x0-left-view'

Invoke-Case 'replay-evidence-printed' @{} 'SHOTS-CLASS-REPLAY stage=1 slot=0'
Invoke-Case 'replay-not-sustained-is-evidence-only' @{ 's1.0.recv.C' = @{ 'observedMs' = 200 } } 'sustained=2/3'

# ---- contract（第 12 轮）：顺序契约现在由 four_player_verdict.ps1 拥有，runner 必须**委托**给它 ----
# 这里只做两项结构性断言（顺序本身由 etg-test-lab/offline/Infrastructure/test_four_player_verdict.ps1 的合成 run 用例逐条钉住）：
#   ① runner 的 shots/门链失败走 `Add-GateFailure`，不再在门里 `throw` 出去（`Add-GateFailure` 必须已定义）；
#   ② runner 必须调用 `four_player_verdict.ps1`（汇总 + 判红都在那里，且顺序 = 汇总在前）。
$hasRecorder = $text.Contains('function Add-GateFailure([string]$message)')
$delegates = $text.Contains("four_player_verdict.ps1") -and $text.Contains('FOUR-PLAYER-FAIL run=$run verdict=exit-')
$noImmediateSummary = -not $text.Contains('Write-Output "FOUR-PLAYER-PRODUCT-SUMMARY')
Write-Output ("SHOTS-GATE-CASE runner-delegates-verdict expected=recorder+delegate+no-inline-summary actual=" +
    $(if ($hasRecorder -and $delegates -and $noImmediateSummary) { 'OK' } else { "MISMATCH (recorder=$hasRecorder delegate=$delegates noInlineSummary=$noImmediateSummary)" }))
if ($hasRecorder -and $delegates -and $noImmediateSummary) { $script:Passed++ } else { $script:Failed++ }

Write-Output ("SHOTS-GATE {0} cases OK, {1} mismatched" -f $script:Passed, $script:Failed)
if ($script:Failed -ne 0) { exit 1 }
exit 0
