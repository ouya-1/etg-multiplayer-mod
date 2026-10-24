# #91 墙魔 Wallmonger 定位与夹具计划（2026-10-24）

票：#91 [Boss表现] 墙魔 Wallmonger：移动房墙、死亡眼睛/油与镜头
lane：hephaestus-91-a1；worktree：G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-91-a1（分支 wt/91-a1）
base：main = origin/main = 3edd1e3（窗口内 rebase 到该点；原起点 8d44586）；src epoch=1；产品/部署件未动；本文件为 PLAN-READY 稿的入库副本（worktree build/issue91/PLAN.md 为同一内容）。

## 交付状态（2026-10-24 补记）

- 定位结论已过 PLAN-READY 格式门（sisyphus），实现为 tests-only：src 未改、未部署正式插件。
- 已在本 lane worktree 落盘：驱动 tests/RealPlayBossPresentationWallmonger.cs、入口记录
  tests/projectile-instances/boss-presentation-wallmonger.json、夹具
  tests/fixtures/boss-presentation/wallmonger/{wallmonger-normal.case.json,receipt.schema.json,README.md}、
  分析器 tests/analyze_wallmonger.py、wrapper tests/test_wallmonger_native.ps1。
- tests/analyze_wallmonger.py --self-test：PASS，13 个正负控（pass / formula / oil-missing / oil-order /
  camera-fixture / client-replay-oil / client-wall-static / missing-receipt / client-intro-prefix /
  client-group-free / authority-missing-group / no-write-read / empty-list-claimed-pass）。8 个收据判据控之外，
  另 3 个控的是“两端窗口本来就不同”：客机 replica 在入场期就存在（静止前缀要裁剪，不能判失步）、客机可以
  没有 restriction/deathBody/wallAdvance 组（丢掉仍 PASS），而主机丢掉同组必须 INVALID；A/B 比较用相对位移，
  抵消 sprite pivot 常数偏移。最后 2 个控列表静默变空：没有 writeRead 证据的收据 INVALID，声称 PASS 却
  writeFrames=0 的收据 INVALID(fixture:empty-list)。
- **序列化口径（全线 JsonUtility 警告）**：本票收据**不使用 Unity JsonUtility**——驱动里零 `JsonUtility`
  引用（grep=0），写收据只用托管 FullSerializer（tests/RealPlayBossPresentationWallmonger.cs 的
  `fsSerializer.TrySerialize` + `fsJsonPrinter.PrettyJson`），分析器用 Python `json`。写入后**立刻从磁盘读回**
  统计 `"frame": ` / `"group": ` 出现次数，与内存行数比对，结果落进收据 `writeRead` 段
  （writeFrames/readFrames/writeChecks/readChecks/writeGroups/readGroups/ok）；不相等或“声称 PASS 但列表为 0”
  时把状态改成 `INVALID(fixture:empty-list)` 并写回收据，不静默通过。
- 共享登记已在 W-SHARED-13 窗口内完成（append-only 11 处：probe 3、arena 2、runner 6），并以第二提交
  `test(#91): shared registration for wallmonger instance refs #91` 入库；行号随当时 main 为
  runner :240/:253/:958（三数组尾插）+:1010（argv 块）、probe :303/:304/:532/:1885、arena :149/:607。
  Lead 硬门「allowlist×2 + `-cin` 转发 + argv 块，grep -c=4」已满足；argv 块注释写明本入口不消费 repeats。
- wrapper `-ValidateOnly`：**VALID**（exit 0、registrationFailed=[]、八个登记点全 ok），并输出
  `authorizationDelegated=true` + `authorizationFlags{LaunchGame,UserAuthorizedLive,SaveProtectionWaived}=true`。
- wrapper 原生三旗（gull 范本 tests/test_bossintro_gull_native.ps1:242-244）：真跑周期里
  `LaunchGame/UserAuthorizedLive/SaveProtectionWaived` 三个字面量同时置 `$true`（compile-only 不带），
  供 runner 的 Assert-ProbeLaunchMode/Assert-ProbeNativeStorageLaunch 通过；`Split-Path` 一律
  `-Path` 显式（无 `-LiteralPath … -Parent` 组合，避开 PS7 参数集陷阱）。
- compile-only（不带 -LaunchGame，全新 out `build/issue91/compile-w13b`）：exit 0、error CS 0、只有 CS0649/CS0414
  警告；RealPlayProbe.dll sha256 `eff5938f…` / 5,041,664 B。
- 依赖自检与窗口脚本：`build/issue91/{anchor_check_main.py, apply_shared_registration.py, window_run.py, dependency_check.py}`。

## W1 原生窗（go3e8）后的修正（2026-10-24）

窗口实测：A 侧 writeRead 精确通过（3366==3366 / 46==46 / groups 10==10），B 侧 write 2612 / read 2100
（差 512）；wrapper/analyzer 找 `<out>/cycle-N/native/<role>`，runner 实际写 `<out>/cycle-N/<role>`，
一半 repeat 因此白丢。

1. **布局统一为 direct**（Lead 裁决）：runner 写 `<run>/<role>/projectile-instance.json`，wrapper 与
   analyzer 都按此解析（analyzer 另留 `native/<role>` 兜底）；wrapper 增加 `layout` 段并在
   `-ValidateOnly`/dry-run 时**预演路径解析**：只算路径 + 若 `-Out` 已存在则实测；出现
   “只有 native 层收据”的情况当场报
   `INVALID(wrapper:layout-mismatch:expected=…,candidatePaths=…)`（已用正/负夹具各自验过）。
2. **B writeRead 512 差**：`BossPresentationWallmongerEvidenceFrames()` 把 512 行 bossFrames 计入
   writeFrames，但收据里只存了 `bossFrameRows` 计数、没存行 ⇒ 读回少 512。现在 camera 段发布
   `bossFrameRowsData` 原始行，写入行数与读回 token 数同源，`writeRead.ok` 才可能为真。
3. **restriction cleared**：`RestrictMotion(false)` 只摘本控制器的 delegate，别的系统可能让
   `MovementRestrictor` 非空，旧判据永远等不到 null。改为读控制器自身 `m_isMotionRestricted`
   （decompiled/DemonWallController.cs:187-222），在 OnPreDeath 之后或 actor 已销毁时记 cleared。
4. **death clip / colliders**：`death` 片段播在 `AIActor.aiAnimator` 而不是 sprite 的 tk2d animator
   （decompiled/DemonWallDeathController.cs:66-70），改为同时读 aiAnimator；`PixelColliders` 为空时
   原生翻转循环本身是空操作（:82-86），记 `UNCOVERED(death-collider-flip-no-pixel-colliders)`。
5. **判据在 native 视角下的适用性（Lead 问）**：`wall-formula` 与 `camera-follows-wall` 的绝对残差
   都以“墙按 m_timer×speed 一直推进、相机跟到同等深度”为前提；竞技场 40x30 房间把墙提前夹住
   （W1: travelUnits=4.73 远小于 expected），此时残差必然超差，**不是产品形状**。现改为发布
   `expectedTravel/actualTravel/clamped` 并只在未夹住时按硬判据；夹住时记
   `UNCOVERED(arena-clamp-wall-travel)`、`UNCOVERED(arena-clamp-wall-formula)`，不登记产品缺口。
   `-CameraView native` 下 `fixtureFrames=0`、`nativeFrames=2441` 已证明原生相机主导。
6. **entry.preIntro**：竞技场无原生触发区，显式 `TriggerSequence` 路径未播 preIntro 片段；intro 其他
   阶段完成时记 `UNCOVERED(intro-preIntro-clip-not-observed)`，不伪称通过。
7. analyzer 自测扩到 **15 控**（新增 `formula-arena-clamp` 应 PASS、`clamp-claimed-without-shortfall`
   应 FAIL_NATIVE）。

## W2 原生窗（gob3ec）收口判定：退回修正（2026-10-24 晚）

**机器层**：`FAIL_NATIVE exit 1 / 17 条 / incomplete=0`（analyzer json）。执行回执
`build/lane-91-a1/receipt-native-91-motion-w2.json` sha256 `086D8188…`；`layout.mismatch=false`，2 个 repeat
全跑完（`cycles=2, receipts=4, runnerExit=0`，每角色每 cycle 9 个阶段标记齐）。
**产品层**：**退回修正** —— 三类，见下（① 先判夹具/产品 ② 需 B 侧正控 ③ 预算待议）。
**性能轴**：`UNCOVERED(performance-axis:not-run-this-batch)`。
**未部署**：候选 DLL 只做测试加载，未部署正式插件；`productAcceptance=false`。

### 1) 机器层实测（两 cycle 基本同值）
- `writeRead`：A `wf=3366 rf=3366 wc=36 rc=46 wg=10 rg=10 ok=true`；B `wf=2612 rf=2612 wc=14 rc=22 wg=8 rg=8 ok=true`
  （w1 的 B 是 2612 写 / 2100 读，差 512；本窗 `bossFrameRowsData` 同源后已修）。
- clamp 降级按规则生效：cycle-1 `clamped=false`（travel 0.019）⇒ 硬判 `wall-formula bad=422/423 residual=0.2654`、
  `camera-follows-wall rows=708 bad=703 residual=4.3996`；cycle-2 `clamped=true clampFrame=6013`
  （expectedTravel 26.84 / travel 6.16）⇒ `UNCOVERED(arena-clamp-wall-formula)`。
- 新读者都有值：restriction `installed=true cleared=true`（5958/6502、5885/6429）、`entry.preIntro=pre_intro`、
  `death.eyes clip=die_eye spriteIds=[18,20,19,24,33] finished=true`。

### 2) 产品层三类（先判性质再升级）
① **主机死亡 body 的 collider 翻转**：清理前实读 A 侧 `death.body`：`body.rows=512`、`clipSeen=true`、
  `sinkSeen/stealthDeath/persistsOnDeath/actorDestroyed=true`、`viaHealthHaver=true`、`deathFrame=6502/6429`；
  唯一失败项 `death-body-collidersFlipped`：`PixelColliders` 总数 6、`flippedCount=0`。原生翻转在
  `decompiled/DemonWallDeathController.cs:82-86`，随后同帧 `:89-92` 销毁 actor，而夹具每 2 帧采样 ⇒
  **先判「夹具采样未命中翻转帧」，不是产品 body 缺失**；下批把该窗口改每帧采样或读末态再定性。
  ⚠ **字段口径冲突（必须复核）**：执行回执 `newReaders.deathBodyColliders.a` 记为
  `viaHealthHaver=false deathFrame=-1 preDeathSeen=false`，与清理前实读 A 收据不一致（疑似把 B 的 body 抄成 A）；
  收据实体已被执行端清理删除，本批无法二次核对，下一窗必须在**保留收据**前提下复核字段归属。
② **客机重放从未开始**：B 两 cycle `replay.seen=false`、`parts` 全 false、`ended=false`，仅 `terminalSeen=true`；
  A 侧该组不适用。属 P1 同族候选。相关产品面：`src/EtgMultiplayerDemonWallDeathHost.cs:20-26`（发送 tick）、
  `src/EtgMultiplayerDemonWallDeathTransport.cs:59-66,:158,:224`（流建立/推进/关闭）、
  `src/EtgMultiplayerDemonWallDeathVisual.cs:45`（客机对象 `EtgmDemonWallDeath_<enemy>_<part>`）、
  `src/EtgMultiplayerDemonWallDeathReplay.cs:7`（重放类）。**先做 B 侧正控**证明仪器会动：analyzer 已加
  `client-replay-positive`（合成 B 收据 replay 全真 ⇒ `PASS_OFFLINE`）；运行时正控需下一原生窗。
③ **cycle-2 跨端墙位置超预算**：`max=4.6442` 超 2.0（`median=1.2074` 合格）。预算出处：本票自定
  `tests/analyze_wallmonger.py:47 WALL_DELTA_MAX = 2.0`，**无外部或产品依据** ⇒ 先登记 FI 待议，不写成产品缺口；
  断点未定位（候选：客机静止前缀裁剪、采样窗对齐）。

### 3) writeRead 口径固定（不再放宽）
- 式样（收据 `writeRead.okBasis` 原样落盘）：
  `okBasis = (writeFrames==readFrames) && (writeGroups==readGroups) && (writeChecks+writeGroups==readChecks)`。
- 三方独立计数：`"frame": `（行）、`"group": `（checks+conclusions）、新增 `"conclusion": `（conclusions 行）。
  实测 A 36+10=46、B 14+8=22 符合式样；analyzer 硬断言式样 + 重算 `expected_ok`，负控
  `write-read-ok-recomputed`（ok=true 但 token 不等 ⇒ INVALID）。`--self-test` 现 **17 控**。

### 4) UNCOVERED 清单（本窗）
`performance-axis:not-run-this-batch`、`arena-clamp-wall-formula(cycle2 expectedTravel=26.84/travel=6.16)`、
`camera-follows-wall(cycle2 降级，bad=706/708 residualMax=6.4616，比 cycle-1 更大)`、`b-side-restriction(客机 source=none)`、
`b-side-entry(客机 preIntro/clip/introCompleted 全未设)`、`arena-clamp-wall-travel`、`arena-geometry-vs-native-hollow-room`、
`arena-trigger-route`、`intro-preIntro-clip-not-observed`、`restriction-blocked-movement-not-driven`。

### 5) 收据身份（实体已随执行端清理删除，哈希/字节保留在回执）
- 4 份 cycle 收据：`CCD98F10…(cycle-1/A 1,643,716 B)`、`E99B0925…(cycle-1/B 1,287,922 B)`、
  `E9C2FA75…(cycle-2/A 1,643,264 B)`、`1EA4906B…(cycle-2/B 1,291,266 B)`。
- `wrapper-result.json 3B6D3263…(6,317 B)`、`wallmonger-analysis.json 2BD68FB8…(2,083 B)`、
  `wallmonger-analysis.csv 9813A69C…(10,372 B)`。

### 6) 清理（本窗）
- 执行端清理：w2 out `100,556,582 B / 679 files` → 仅留 `wallmonger-analysis.json/.csv` **12,455 B**（角色树、inputs、PNG、
  `wrapper-result.json` 均被删；**与“保留 4 份收据”的要求不符，记为清理偏差**，哈希与字节仅存于回执）。
- 本 lane 追加清理：`build/issue91/compile-w13b`（60,715,025 B）、`compile-w13c`（61,048,304 B）已删（被 compile-w13e 取代）；
  w1 out（`native-91-motion-w1-gob3e8`，49,799,996 B）在执行端清理中一并删除。
- 保留：`build/issue91/compile-w13e`（编译身份 `dc1aa008…`/5,139,456 B）、回执、analysis、`PLAN.md`、`window_run.py`。

### 7) 已知缺陷与证据损失（票面原样记录，不许改写）

1. **4 份 cycle 收据已删**（`CCD98F10…`/`E99B0925…`/`E9C2FA75…`/`1EA4906B…`）：仅存 sha256 与对话留痕，
   **文件不可复取、不可复算**；下一窗重收前，本票任何“收据已复核”的表述都不成立。
2. **`build/issue91/` 整个目录被外部清空**：`compile-w13e/RealPlayProbe.dll` 的 `dc1aa008…`/5,139,456 B
   与 `PLAN.md`、窗口脚本、shared-registration patch 同样只剩留痕 ⇒ **编译身份不可复取**。
3. **回执字段与收据实读不符（已知缺陷，复核前不得引用）**：执行回执 `newReaders.deathBodyColliders.a` 记
   `viaHealthHaver=false deathFrame=-1 preDeathSeen=false`，清理前实读 A 收据是
   `viaHealthHaver=true deathFrame=6502/6429 body.rows=512`（疑似把 B 当 A）。下一窗须在保留收据前提下复核，
   在此之前票面与后续结论**不得引用该字段**。

### 8) `5cdad24` 编译身份（COMPILE-GO-91b，compile-only，全新 out `build/issue91/compile-w13f`）
- exit=0、`error CS`=0、`COMPILE-ONLY NOT-LAUNCHED`；`RealPlayProbe.dll` sha256 `708d1904…` / 5,148,160 B。
- `source-hashes.json` 与 `inputs/` 的 `RealPlayBossPresentationWallmonger.cs` 同为 `AF0E97DB…`（= 工作树）。

## 0. 定位结论（第一判）

**票面 `wallmonger` 就是运行时的 `DemonWall`（EnemyDatabase 条目名）；本票要求的三类读数里，死亡眼睛/油已有产品实现，移动房墙与战斗锁镜头没有。**

运行时身份（只读核读）：
- GUID `f3b04a067a65492f8b279130323b41f0`、collection `Boss_Demonwall_Collection`、shadow collection `Shadow_Collection`、影子 prefab `DemonWallShadow`：src/EtgMultiplayerDemonWallDeathSampler.cs:10-12、:87-99。
- 组件族（decompiled/）：
  - `DemonWallController`：三态 Intro/LockCamera/Dead（:7-12）；Start 预算 `CameraPos`（:30-41）；Update 在 `CollideWithOthers` 后 `SetManualControl(true)+OverridePosition=CameraPos`、登记两块 ungoopable circle、`MarkInaccessible(true)`（:43-66）；OnPreDeath 解除移动限制与不可达区（:131-140）；OnDestroy `ModifyCamera(false)`（:68-87）；OnCollision 顶墙 1000 伤害与碰撞伤害/击退（:89-124）；`PlayerEnteredRoom→RestrictMotion(true)`（:126-129）；`PlayerMovementRestrictor` 墙下/房间左右/相机底三条限制（:142-185）；`RestrictMotion`（:187-222）；`ModifyCamera`（:224-237）；`MarkInaccessible`（:239-262）。
  - `DemonWallIntroDoer`：preIntro clip；EndIntro → `ModifyCamera(true)`（:15-28）。
  - `DemonWallMovementBehavior`：`m_timer` 累加后 `num = m_startY - m_timer*speed + sin(m_timer/sinPeriod*pi)*sinMagnitude`（speed=4、sinPeriod=2、sinMagnitude=1）；写 `BehaviorOverridesVelocity/BehaviorVelocity/rigidbody.Velocity`；逐帧 `OverridePosition = CameraPos.WithY(y)`，且 `y = max(y, room.basePosition.y + orthoSize)`（:33-59）。
  - `DemonWallDeathController`：`deathEyes`/`deathOil` 两个独立子对象（:8-10）；OnBossDeath 标记占位、改 Boss 台座、起协程（:27-52）；协程顺序 `deathEyes.SetActive+Play` → 结束后 `death` clip → `oil` 动画事件里 `deathOil.SetActive+Play` → 等 deathOil clip 结束 → `HeightOffGround=-1.5`、`StealthDeath`、`persistsOnDeath`、`DeathAnimationComplete`、碰撞体翻转、销毁 AIActor（:54-103）；`AnimationEventTriggered` 只在 `eventInfo=="oil"` 时开 deathOil（:105-113）。
  - `DemonWallSpewBehavior`：spew/fire 两个动画事件（:134-167）。喷吐弹墙按票面属 #69，本夹具只登记引用、不重复其判据。

产品现状（src 冻结，只读；不修）：
- 死亡眼睛/油：已实现 0xBE 通道——`src/EtgMultiplayerDemonWallDeathWire.cs:11`、Sampler（7 个 part：Body/DeathEyes/DeathOil/Eyes/Mouth/Spew/Shadow，src/EtgMultiplayerDemonWallDeathSampler.cs:14）、Capture（补 `DemonWallDeathController.OnBossDeath`，src/EtgMultiplayerDemonWallDeathCapture.cs:40-44）、Resources/Visual（客户机以 `EtgmDemonWallDeath_<enemy>_<part>` 建独立 tk2dSprite，src/EtgMultiplayerDemonWallDeathVisual.cs:45-79）、Replay（src/EtgMultiplayerDemonWallDeathReplay.cs:22-57）、Transport（src/EtgMultiplayerDemonWallDeathTransport.cs:19-26/:87/:173）、Host；手动死亡白名单 `src/EtgMultiplayerBossDeath.cs:46`。
- 移动房墙：**src 里没有任何 `DemonWallController/DemonWallMovementBehavior/DemonWallIntroDoer` 引用（grep 0 命中）**；墙本体位置只走通用敌人姿态通道（`enemyStates` src/EtgMultiplayerMod.cs:897），即主机 10Hz 姿态插值，不是原生 `DemonWallMovementBehavior` 的 `BehaviorVelocity` 推进。
- 镜头：客户端镜头位置/缩放只在 `running != null`（0x70 帧 bit0 = Boss 入场中）分支写入（src/EtgMultiplayerBosses.cs:542-560），战斗期 `DemonWallController.LockCamera` 的逐帧 `OverridePosition` 没有对应；入场动画本身只对 Gatling Gull 放开（src/EtgMultiplayerBosses.cs:199-233/:588/:791）。
- `src/EtgMultiplayerBossWall.cs:1-30` 只回放 `BulletKingWallOpenDoer` 开墙，**不是**墙魔本体推进；票面 WA 行把它与死亡眼睛/油并列引用，不构成移动墙证据。

缺口判定：**有实现缺口，tests-only**——票面独立测试 `boss-presentation/wallmonger-normal` 在 main 为 `planned_not_implemented`（docs/current/boss-presentation-discovery-20261016.md:1000），驱动/实例/收据/复算器全部不存在。产品缺口（战斗锁镜头与推进、入场动画）按 src 冻结只登记 file:line，不改 src。无“只差原生读数”情形，故不走 NEEDS-NATIVE。

## 1. 允许路径（以 task-20 write_scopes 为准）

- tests/RealPlayBossPresentationWallmonger*.cs
- tests/fixtures/boss-presentation/wallmonger/**
- tests/analyze_wallmonger*.py
- tests/projectile-instances/boss-presentation-wallmonger.json
- docs/current/issue91-*
- **申请加一行**：tests/test_wallmonger_native.ps1（wrapper；body 参照 #84 的 tests/test_gorgun_native.ps1，本票没有它就没有 -ValidateOnly/-CompileOnly/-Repeats 与 prometheus 可执行入口）

固定 id：instance `boss-presentation-wallmonger`（= 允许路径里的文件名，runner 以 `projectile-instances\<id>.json` 反查）；case/test id `boss-presentation/wallmonger-normal`（票面独立测试 ID）。

## 2. write_files（新增，全部 tests/docs；不写 src、不写共享文件）

| 文件 | 内容 | 预计 |
| --- | --- | --- |
| tests/RealPlayBossPresentationWallmonger.cs | 驱动（partial RealPlayProbe）：运行时绑定、arena 校验、显式 TriggerSequence、墙推进逐帧时间序列、镜头逐帧序列、真实 HealthHaver 死亡、眼睛/油分别采样、客机 replica+0xBE 回放采样、checks/conclusions/收据写出 | ~1250-1500 行 |
| tests/projectile-instances/boss-presentation-wallmonger.json | 实例记录（admitted、script/wrapper/mode/arena/observation/repeats、runtime_discovery、identity_binding、uncovered_declared、fixture_health、boundary） | ~60 行 |
| tests/fixtures/boss-presentation/wallmonger/wallmonger-normal.case.json | case 表：票面矩阵映射、收据必备字段、组规则 | ~80 行 |
| tests/fixtures/boss-presentation/wallmonger/receipt.schema.json | 收据顶层字段与组名 schema（人工审阅用，不复算逻辑） | ~60 行 |
| tests/fixtures/boss-presentation/wallmonger/README.md | 目录说明 + 边界 + product-gap 列表（含 file:line） | ~30 行 |
| tests/analyze_wallmonger.py | 离线复算：`--self-test` 正负控；逐 cycle 重算 checks、A/B 墙行对齐、眼睛/油窗口、镜头归属；输出 csv/json | ~200 行 |
| tests/test_wallmonger_native.ps1 | wrapper：-ValidateOnly / -CompileOnly / -LaunchGame / -Repeats / -Seconds / -Observation / -CameraView；单 GO 内顺序 Repeats 次独立 runner 运行 | ~150 行 |
| docs/current/issue91-wallmonger-locate-20261024.md | 本定位记录 + 七字段计划（PLAN-READY 通过后由 build/ 迁入并入库） | ~200 行 |

共享登记（append-only；已在 W-SHARED-13 窗口按当时 main 应用并提交为第二提交；快照在 worktree build/issue91/shared-registration.patch）：
1. tests/RealPlayProbe.cs：①:300 后 1 行 `InstallBossPresentationWallmongerDiagnostics(observation);`（+1 行注释）；②:512 后 1 行 `if (BossPresentationWallmongerMode) ObserveBossPresentationWallmongerFrame();`；③:1835 后 1 行 `else if (BossPresentationWallmongerMode) yield return BossPresentationWallmongerChecks();`
2. tests/RealPlayProjectileInstanceArena.cs：④:141 后常量 `BossPresentationWallmongerInstanceId = "boss-presentation-wallmonger";`；⑤:576 后 `new Admission(BossPresentationWallmongerInstanceId, Default),`
3. tests/run_real_play_probe.ps1：⑥:240 observation 白名单加 `'boss-presentation-wallmonger'`；⑦:253 arena 白名单加同 id；⑧:616 源清单加 `'RealPlayBossPresentationWallmonger.cs'`；⑨:788 csc 清单加 `(Join-Path $inputs 'RealPlayBossPresentationWallmonger.cs') `；⑩:941 参数转发 `-cin` 数组加同 id（#84 被拒的坑，必改）

## 3. watch_files（只读，改动只由窗口持有人做）

- 共享：tests/RealPlayProbe.cs、tests/RealPlayProjectileInstanceArena.cs、tests/run_real_play_probe.ps1、tests/RealPlayProjectileInstance.cs、tests/RealPlayRoomCamera.cs
- 产品只读核对：src/EtgMultiplayerBosses.cs（:20/:182-244/:408-415/:542-560/:588）、src/EtgMultiplayerMod.cs:897、src/EtgMultiplayerDemonWallDeath*.cs（9 个）、src/EtgMultiplayerBossDeath.cs:46、src/EtgMultiplayerBossWall.cs
- 反编译只读：decompiled/DemonWallController.cs、DemonWallMovementBehavior.cs、DemonWallIntroDoer.cs、DemonWallDeathController.cs、DemonWallSpewBehavior.cs、GenericIntroDoer.cs、BehaviorSpeculator.cs（泵顺序）
- 线索（不运行、不作为通过依据）：tests/test_demon_wall_death.ps1、tests/DemonWallDeath*Tests.cs、tests/DemonWallSpewInstance.cs（#69 先例，只借结构）

## 4. 验收映射（票面矩阵 → 收据字段 → checks）

票面矩阵：docs/current/boss-presentation-discovery-20261016.md:1002-1008；原生行来源 :1011-1015。收据一节都不引用相似 Boss。

- N1 入场（C/P B、A+R）：`entry.*`（显式 TriggerSequence 帧、phase 0..5 逐帧、preIntro clip、EndIntro 后 `camera.manualTakenByIntro`）；B `replica.intro*`。checks：intro-phases-complete、intro-clip-seen、intro-camera-taken(A)。UNCOVERED(product-gap:client-boss-intro-animation)。
- N2 战斗·移动墙体（A/P WA+C）：`wall.rows[]` 每帧 frame/seconds/stage/bodyX/bodyY/bodyBottomY/behaviorVelocityY/formulaTimer/formulaStartY/expectedY/residualY/lowestGoalY/controllerState/IsCameraLocked；汇总 advanceStartFrame/advanceEndFrame/advanceSeconds/travelUnits/xDrift/formulaResidualMax/formulaRowsBad、hitboxUnitDimensions、roomDimensions。checks：wall-start-after-lock、wall-x-constant、wall-travel-min、wall-formula-residual≤0.05、wall-velocity-applied。**逐点对照 = 用原生自己的 `m_timer/m_startY` 复算同一帧期望 Y 并发布残差，不只写“墙在动”。**
- N2 战斗·镜头（A/U B+WA）：`camera.rows[]` 每帧 seconds/stage/manualControl/overrideX/overrideY/cameraX/cameraY/zoomTarget/zoomCurrent/orthoSize/owner；汇总 A：lockFrame、overrideEqualsWallFormulaRows、releaseFrame、trackingRestored；B：nativeManualFrames、productFrameCameraAvailable（0x70 帧里主机相机可见）、appliedOutsideIntro=0。checks：camera-A-manual-during-advance、camera-A-override-matches-wall-formula；B 侧只发布 + UNCOVERED(product-gap:wallmonger-combat-camera)（不改 src）。
- N2 战斗·限制（WA 的“关联碰撞边界”）：`restriction.*`：restrictorInstalledFrame（因为 arena 玩家先入场，按原生 `PlayerEnteredRoom` 语义显式调 `RestrictMotion(true)`，记 source=explicit-native）、inaccessibleCellCount、OnPreDeath 后 restrictorClearedFrame/inaccessibleCleared。checks：restriction-installed、restriction-cleared-at-predeath。UNCOVERED(restriction-blocked-movement-not-driven)，不伪造“走不过去”。
- N3 转阶段：decompiled/DemonWallController.cs:7-12 只有 Intro/LockCamera/Dead 三态，没有独立换形态；如实记 `unobservedItems` + UNCOVERED(n3-no-independent-form-change)，不按 N/A 排除、不拿相似 Boss 代证。
- N4 死亡·眼睛（A/P WA）：`death.eyes.*`：activateFrame/seconds、clip 名与帧、sprite id 序列、可见帧数、deactivateFrame、position/height。checks：eyes-activate-before-death-clip、eyes-clip-finishes。
- N4 死亡·油（A/P WA）：`death.oil.*`：oilEventFrame（Harmony postfix 只读记 `AnimationEventTriggered` 的 clip/frame/eventInfo）、activateFrame/seconds（相对死亡帧）、clip 帧与 sprite id 序列、deactivateFrame。checks：oil-event-fired、oil-activates-after-event、oil-anim-finishes-before-teardown。**眼睛与油分别成节，不合并成一个总判定。**
- N4 死亡·墙体与镜头（A/U WA+B）：`death.body.*`（death clip、sink -1.5、StealthDeath、persistsOnDeath、DeathAnimationComplete、碰撞体翻转数、actorDestroyedFrame）、`death.camera.*`（停推帧、override 保持值、releaseFrame=OnDestroy 后 manualControl=false、trackingRestored）。checks：body-sink-height、body-stealth-persists、camera-A-released-after-destroy。
- N4/N5 跨端（死亡眼睛/油是产品已实现项，按产品断言）：B `replay.parts[]` 逐 part（DeathEyes/DeathOil/Body/Eyes/Mouth/Spew/Shadow）记录 `EtgmDemonWallDeath_<enemy>_<i>` 的 present/visible/spriteId/position/first-last frame、sequence、ended/disposed 帧；analyzer 对齐 A/B 的激活顺序与 sprite id 序列。checks：replay-eyes-seen、replay-oil-seen、replay-ended；不一致 → FAIL_PRODUCT（这是产品声称能力，不折进 UNCOVERED）。
- N5 退场（A/P WA）：`retire.*`：油/眼睛子对象结束、actor 销毁、B 回放对象销毁、镜头恢复、限制解除、不可达区清空。checks：对应上面各项的终态断言。
- 跨端墙位置：analyzer 按 stage-relative seconds 把 A 的 `wall.rows` 与 B `replica.wall.rows` 对齐，发布 max/median |ΔY|、ΔX、覆盖帧数；不设“通过阈值”（产品通道是 10Hz 插值，只发布差值与覆盖），B 行缺样本记 unobserved。
- 性能：两轴各自 `performance`（frames/p50/p95/p99/max/framesOver50/framesOver100），只发布不设阈值。
- 采信边界：`productAcceptance=false`、`issueClosureEligible=false`；UNCOVERED 与 unobserved 分开计数，不折进 passed。

## 5. 原生免除与否及理由

**不免除。** 票面独立验收要求“独立原生双端观察 + 实际负载性能”（docs/current/boss-presentation-discovery-20261016.md:93）。本 lane 只做真实提交 + compile-only；native 由 prometheus 在窗口内执行。

可选/不做的替代：productAcceptance=false 也不允许用离线替身或相似 Boss 充当通过；故无免除路径。

## 6. 依赖自检

- 共享登记逐处自查（apply 时按内容重新锚定，不按行号硬编码）：3 处 RealPlayProbe.cs、2 处 Arena、6 处 runner（3 数组 + 源清单 + csc + argv 块），**含 `-cin` 转发数组与 argv 块**；runner 另有 2 个白名单(:240/:253) 必须同改，否则 `-etgm-projectile-observation` 不转发（#84 教训）。
- 实例记录满足 runner 硬门：schema=1、issue_id=91、native_entry.admitted=true、id 匹配 `^[a-z0-9\-]{1,64}$`；wrapper 再断言 script/wrapper/instance 三个字段。
- 复算器 `--self-test`：手工 PASS/FAIL 收据各一份，期望 0/1；负控覆盖（残差超限、油未激活、replay 缺 DeathOil、墙 X 漂移、B 行缺失）。
- 驱动只用现有共享 helper：`Field<T>`(RealPlayProbe.cs:370)、`Call`(:793)、`Member<T>`(RealPlayRound2.cs:18)、`Barrier`(:1303)、`InstanceFatal`(RealPlayProjectileInstance.cs:659)、`ChancebulonObject/ChancebulonPlainJson`(RealPlayChancebulonInstance.cs:447/:453)、`ProjectileCasePercentile`(RealPlayProjectileCases.cs:189)。
- 血量口径：只 `RequestFixtureHealth()`（RealPlayProjectileInstance.cs:1470，per-frame 已由 RealPlayProbe.cs:447 负责）；**禁止**本驱动出现“设置血量上限”“强制改当前血量”“用环境变量覆盖血量”这三类写法（提交前 grep 自检，检查串只写在 build/ 的自检脚本里）。
- 不改伤害/碰撞/权限/粒子；不部署正式插件；不写主树;不 push;不碰 Gitea；只参考本机反编译行为面与仓库既有 API 面（GPL：不复制 Dashboard 代码/二进制/资源）。
- compile-only 需要共享登记在场：窗口位次到我时在 worktree 应用 patch → compile → `git checkout -- tests/RealPlayProbe.cs tests/RealPlayProjectileInstanceArena.cs tests/run_real_play_probe.ps1` 还原，patch 与 sha256 留在 build/issue91/。

## 7. nativeWindowPlan（≤30min，prometheus 执行）

- GO-1（Performance 轴）：`tests/test_wallmonger_native.ps1 -ProductPath <候选 EtgMultiplayerMod.dll> -Out build/lane-91/native-<ts>-perf -Seconds 75 -Repeats 2 -Observation Performance -CameraView native -LaunchGame`。
- GO-2（Motion 轴）：同参数 `-Out build/lane-91/native-<ts>-motion -Repeats 1 -Observation Motion`。
- 预算：单周期 ≈ 启动 2 进程 40–70s + arena/入场/推进/死亡/退场 60–90s ≈ 2.5–3.5 min ⇒ 3 周期约 9–12 min，含余量 ≤ 20 min；硬上限 30 min。
- 止损：GO-1 超 10 min 未出 cycle-1 收据 → 停在第 1 周期按 PARTIAL 报，不重跑、不刷样本；GO-2 只在剩余 ≥10 min 时执行。
- 取景叉检（可选）：剩余 ≥8 min 再加 GO-3 `-CameraView room -Repeats 1 -Seconds 45`；不跑则收据记 `unobserved:camera-room-framing`（room 相机夹具会在 `!ManualControl` 时接管并把 B 侧原生镜头遮住，故主臂必须用 native）。
- 窗口纪律：窗口内不编译、不构建、不合并、不写主树；我只在窗口外申请 compile 槽。回执：`cycle-<n>/native/<role>/projectile-instance.json`、`wallmonger-analysis.{csv,json}`、`wrapper-result.json`、runner exit code、两端进程终态。

## 8. 明确未覆盖（UNCOVERED，不折进通过）

- UNCOVERED(product-gap:wallmonger-combat-camera)：战斗期 `DemonWallController` 逐帧 `SetManualControl/OverridePosition` 无客机对应（src/EtgMultiplayerBosses.cs:542-560 只在入场 `running` 分支写镜头；原生 decompiled/DemonWallController.cs:43-66、:224-237；推进 decompiled/DemonWallMovementBehavior.cs:33-59）。
- UNCOVERED(product-gap:client-boss-intro-animation)：客机入场动画只对 Gatling Gull 放开（src/EtgMultiplayerBosses.cs:199-233/:588/:791）。
- UNCOVERED(product-gap:wallmonger-camera-release)：客机未取锁，就没有“解锁/恢复跟踪”原生语义（decompiled/DemonWallController.cs:68-87、:131-140）；只在 A 侧断言释放。
- UNCOVERED(arena-geometry-vs-native-hollow-room)：fixture arena 是 40x30 ENTRANCE 房（tests/RealPlayProjectileInstanceArena.cs:225-243），原生 Hollow Boss 房尺寸/墙宽/推进终点不同；推进只覆盖夹具房内可测段，期望值按原生公式与 `m_startY` 复算，不外推全房。
- UNCOVERED(arena-trigger-route)：arena 无原生触发区，入场是原 `GenericIntroDoer.TriggerSequence` 显式调用（同 #81/#78 先例）。
- UNCOVERED(restriction-blocked-movement-not-driven)：只验证 restrictor 安装/解除与不可达区计数，不驱动真实按键验证“走不过去”。
- UNCOVERED(n3-no-independent-form-change)：三态之外无独立换形态，见 decompiled/DemonWallController.cs:7-12。
- UNCOVERED(challenge-wallmonger-variant)：#118 挑战变体（双狙击手/长瞄准线）不在本票；docs/current/boss-presentation-discovery-20261016.md:2558-2610。
- UNCOVERED(spew-goop-attacks)：喷吐/Goop 弹幕属 #69（tests/projectile-instances/demonwall-spew-wall.json），本票不重复其判据，只登记引用。

## 9. 交付顺序

定位（本文件）→ PLAN-READY（路径+SHA256+字节+行数，等 sisyphus 过格式门）→ 实现（worktree 内两段提交：①本票文件 ②共享登记，共享段只在 W-SHARED 窗口提交）→ 依赖自检 → compile 槽（compile-only，不带 -LaunchGame）→ COMMIT-READY（worktree/branch/baseCommit/patchHash/证据路径）→ 等签章/native → 证据包 → 收尾删 worktree+分支 → LANE_IDLE。
