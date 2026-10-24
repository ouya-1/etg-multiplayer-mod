# #95 鼠王巢穴二阶段 MetalGearRat：身份绑定与 BLOCKED PREREG

票：#95 [Boss表现] 鼠王巢穴二阶段金属齿轮鼠；Boss 表现矩阵条目 `metal-gear-rat`（`docs/current/boss-presentation-discovery-20261016.md:60`、`:1256`）。
状态：**BLOCKED(entry-capability)**；**NEEDS_NATIVE(route:rat-lair-entry-not-instrumented)**；票保持 open。
Lane：hephaestus-95-a1，tests-only，**不写 src**；本轮**不产可启动夹具**；零原生结论。

- 基线：base=**bd075dce482968dfefa02cd562b94d02f0a11010**（刷新时实测 main HEAD=origin/main，epoch 24；原 lane base 为 69bcc85…，刷新记录见 PREREG §7）。
- Lane worktree：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-95-a1`（分支 `wt/95-a1`）。
- 本轮交付只有三件：`identity-binding.json`、`tests/analyze_metal_gear_rat_presentation.py`、本文件。
- patchHash 口径：`git diff --binary <base>..HEAD -- src tests` 的 SHA256；docs 不计入。

## 0. 结论（先写结论）

1. Boss 身份与原生房已绑定，但**入口能力不存在**：MetalGearRat 只能出现在鼠王巢穴二阶段房 `MetalGearRatRoom01`（route `Base_ResourcefulRat`），无法由现行具名夹具通道（楼层电梯 → BOSS 门）进入，也不在本轮任何可声明 route 的可执行子集内。
2. 共享层只负责记录，不负责门/层传送：`tests/RealPlayBossRoutePlan.cs:3` 明写 route plan 是记录器（no level load / no teleport / no spawn），而 driver 侧静态扫描禁止 `AIActor.Spawn`、`WarpToPoint`、`Teleport`（`tests/ProbeBossRoutePlan.ps1:80-113`）。
3. 因此**不写 `route`、不写 `fixture.json`、不写 `run.ps1`、不写 driver**：一个"看着能跑"的夹具比没有更危险（与 #83 同一判断）。route 一栏固定为 `route: not-declarable (entry capability missing)`，依据行号见 §⑥ 与 PREREG。
4. 已交付的离线读数：G1' 构建门与不带夹具的 `-CompileOnly` 基线（见 PREREG §5）。**没有任何原生观察**。

## ① 允许路径

- `tests/fixtures/boss-presentation-metal-gear-rat-room/`（仅放 `identity-binding.json`；禁止出现 `fixture.json`、`run.ps1`、driver `.cs`）
- `tests/analyze_metal_gear_rat_presentation.py`
- `docs/current/issue95-metal-gear-rat-plan.md`（本文件）
- 临时：gate worktree 的 `build/`（G1' 与 compile-only 产物，收单后清理）；`local/` 不新增、不删除
- 不写：`src/`、共享 `tests/*.cs`/`*.ps1`、其他 fixture、其他 docs

## ② write_files

| 路径 | 作用 |
| --- | --- |
| `tests/fixtures/boss-presentation-metal-gear-rat-room/identity-binding.json` | 身份绑定（Boss/预制体/组件/原生房/入口链/行号证据/哈希）；fail-closed 声明 |
| `tests/analyze_metal_gear_rat_presentation.py` | 只读离线分析器：校验绑定、复算资源表、校验行号证据与 PREREG 标记；默认 `NEEDS_NATIVE`，无 PASS 分支 |
| `docs/current/issue95-metal-gear-rat-plan.md` | 本计划与 PREREG |

## ③ watch_files（只读）

- `docs/current/boss-presentation-discovery-20261016.md`（:60、:1256-1283，N1–N5 矩阵与原生行号）
- `docs/current/boss-presentation-discovery-20261016-identity.json`（decompiled hashes）
- `docs/current/issue94-resourceful-rat-locate-20261024.md`（:40、:49，机甲房衔接的前置 product-gap）
- `docs/current/enemy-presentation-discovery-20261016-resources.json` / `...-matrix.json` / `...-source-signals.json`（本地未入 git，哈希已 pin）
- `src/EtgMultiplayerEnemyBeamHold.cs`（:23 是 myGuid 的唯一已入 git 交叉核对点；#281 光束保持）
- `decompiled/MetalGearRatIntroDoer.cs`、`MetalGearRatDeathController.cs`、`MetalGearRatRoomController.cs`、`MetalGearRatController.cs`、`ResourcefulRatBossRoomController.cs`、`GameManager.cs`、`PlayerController.cs`
- `tests/run_real_play_probe.ps1`（:356 `EtG.exe` 解析、:448/:452 compile-only 打印、:851 具名夹具约束）
- `tests/RealPlayBossPresentationFixture.cs`（:67 楼层 1..8、:77 注册、:1933/:1970 共享层只标 elevator/boss-door）
- `tests/RealPlayBossRoutePlan.cs`（:3 记录器边界）、`tests/ProbeBossRoutePlan.ps1`（:116 route kind、:143 RATGEON）

## ④ 验收映射（票面四项 → 应有原生观察 → 本轮状态）

货架来源：`docs/current/enemy-presentation-discovery-20261016.md:1270-1283`；下述行号均为本机 `decompiled/`（哈希见 identity-binding.json）。

| 票面项 | 阶段 | 原生来源（行） | 应有的原生观察（未来只读采样） | 本轮状态 |
| --- | --- | --- | --- | --- |
| 环境灯 | N1 入场 / N5 退场 | `MetalGearRatIntroDoer.cs:49,50,51,52,70,93,107,115,141,142`；`GenericIntroDoer` 的 `BossMusicEvent=Play_MUS_Rat_Theme_02` | `Dungeon.OverrideAmbientLight`/`OverrideAmbientColor=room.customAmbient*0.1`、`BecomeTerrifyingDarkRoom(0,0.1,1,"Play_Empty_Event_01")`、`Play_BOSS_RatMech_Ambience_01`、3×`Stop_MUS_All`、`intro_light`(19f@8) 与 `_ValueMinimum` 0→0.5；退场复位到 `false` + `EndTerrifyingDarkRoom(1,0.1,1,...)` | UNCOVERED(entry-capability) |
| 机甲部件 | N2 战斗 | `MetalGearRatController.cs:25,27,43,52,64,81,100,103,117` | `Tailgun`/`Radome` 的 `PixelColliderDamage/GetMaxHealth` 比例（0.18 阈值）、destroy clip、`DeathPixelCollider.Enabled=true`、`AutoAimer.enabled=false`、对应 `AttackName` 概率归零、二者皆毁后 `Icon Stomp` 概率 4、`BodyDamageOnDeath=0.075` | UNCOVERED(entry-capability) |
| 死亡→Punchout 接管 | N3 转阶段 / N4 死亡 | `MetalGearRatDeathController.cs:19,36,37,42,60,105,106,107,113,114` | `ManualDeathHandling=true`、`OnPreDeath`、`OverrideKillCamTime=3.5`、`death` clip+`death` VFX、30 次爆炸@0.1s、`PreventShooting`、输入覆盖、`FadeToColor`、`TransformToDestroyedRoom()`、`WarpToPoint(room+(17.25,14.5)/(27.5,14.5))`、`Instantiate(PunchoutMinigamePrefab)`+`PunchoutController.Init()` | UNCOVERED(entry-capability) |
| 退场归零 | N5 退场 | `MetalGearRatIntroDoer.cs:132,141,151,158`；`MetalGearRatRoomController.cs:68,83,90` | `EndIntro()` 的 `OverrideAmbientLight=false`+`EndTerrifyingDarkRoom`、`ModifyCamera(false)` 的 `SetZoomScaleImmediate(1)/LockToRoom=false/RemoveFocusPoint`、`Projectile.ResetGlobalProjectileDepth()/BasicBeamController.ResetGlobalBeamHeight()`、`EnablePitfalls(true)`（`floorCover.SetActive(false)`、8×5 格 `fallingPrevented=false`）、`brokenMetalGear.SetActive(true)`、`DarkSoulsRoomResetDependencies.Clear()` | UNCOVERED(entry-capability) |

N/A 说明：**无 N/A 格**。四项全部是 `UNCOVERED(entry-capability)`（能力缺失），既不是产品失败，也不是夹具失败；本轮不得用其他 Boss 的已接受结论代证。

## ⑤ 原生免除

**是：本轮不排原生窗口，也不申请原生槽位。** 理由：

1. `route: not-declarable (entry capability missing)`——入口链五段没有一段有可执行的 route 能力（PREREG §3）。
2. 现行具名夹具通道（`-BossPresentationFixtureSource`）只到楼层电梯 + BOSS 门：`tests/run_real_play_probe.ps1:851`（test_id / Issue / target floor 0..8）与 `tests/RealPlayBossPresentationFixture.cs:67`（identity targetFloor 1..8）。
3. 共享层只标 elevator / boss-door（`:1933`、`:1970`）；其余 door / gate / level-load 步骤必须由 lane driver 做，而 driver 静态扫描禁止直接生成/瞬移（`tests/ProbeBossRoutePlan.ps1:80-113`）。
4. 结论交回 sisyphus/prometheus：等 route 能力落地后另立 lane 或新票，本票保持 open。

## ⑥ 依赖自检

**共享注册点（不可改，只能读）**

- `tests/RealPlayBossPresentationFixture.cs:67` identity targetFloor 必须在 1..8；`:77-88` 注册与 test_id/Issue/target floor/bossGuid/expectedRoom 全等校验。
- `tests/run_real_play_probe.ps1:851` 具名夹具约束；`:849-863`（带 named source 时的目录/登记/route 校验）；`:448/:452` compile-only 打印；`:356` `$game\EtG.exe` 解析。
- route v2：`tests/ProbeBossRoutePlan.ps1:116` 允许 `crest-door-secret-floor` 等 kind 的**形状**，`:143` 允许 `RATGEON` tileset；但 `tests/RealPlayBossRoutePlan.cs:3` 明写只记录、不加载/不传送/不生成，故形状 ≠ 能力。
- `tests/RealPlayBossPresentationFixture.cs:1933/:1970` 只标 elevator / boss-door；driver 侧扫描禁止 `AIActor.Spawn`/`WarpToPoint`/`Teleport`。

**不确定点 / 未绑定项（不得猜）**

- `PunchoutMinigamePrefab` 只有 `m_PathID=-5148421683303063611`，名称未在已扫表中绑定。
- `MetalGearRatRoomController` 不在 Boss 预制体上，绑定到鼠王巢穴的房间实例；实例名未绑定。
- 机甲房所属场景只能由 route `Base_ResourcefulRat` + `RATGEON`/ `ss_resourcefulrat` 推断（`GameManager.cs:1617`），**未观测**；`tt_nakatomi`（`GameManager.cs:1620`、`PlayerController.cs:5653`）属于 OFFICEGEON / 墓穴商店坑道，**不是**鼠王巢穴。
- `MetalGearRatController.DestroyPartCR` 用的 `destroy_radome` 在动画库中不存在（库内是 `destroy_right`/`destroy_left`/`destroy_right_tailgun`/`destroy_left_radome`）；登记为观察前提，不改 src。
- 三份 discovery JSON（resources/matrix/source-signals）是本地证据、未入 git；identity-binding.json 已 pin 字节数+SHA256，分析器缺失时 skip 而不假绿。

**与既有工作的关系**：`docs/current/issue94-resourceful-rat-locate-20261024.md:49` 已登记 `UNCOVERED(product-gap:rat-mech-room-transition)`；本票把它作为前置证据引用，不重复实现、不替代。

## PREREG（BLOCKED 版）

### 1. 判定

- 状态：**BLOCKED(entry-capability)** + **NEEDS_NATIVE(route:rat-lair-entry-not-instrumented)**。
- `route: not-declarable (entry capability missing)`。
- `productAcceptance=false`；`issueClosureEligible=false`；`nativeExecution=false`；`nativeObserved=false`；`gameLaunched=false`。
- 判定规则：分析器全部离线检查通过 ⇒ `status=NEEDS_NATIVE`；任一失败 ⇒ `INVALID`；**没有 PASS 分支，也不允许任何原生结论**。

### 2. 入口链（逐段标记）

| 段 | 内容 | 状态 | 依据 |
| --- | --- | --- | --- |
| E1 | 鼠王巢穴入口（二层秘密门/钥匙；**位置来自调度指令，未在仓库绑定**） | UNCOVERED(segment:secret-door-location-not-bound-in-repo) | `run_real_play_probe.ps1:851`；`ProbeBossRoutePlan.ps1:116`；`RealPlayBossRoutePlan.cs:3`；仓库内无该入口位置的行号证据（#101 纪律：字符串相邻不算绑定） |
| E2 | 鼠王迷宫 | UNCOVERED(segment:rat-maze-navigation-not-instrumented) | 具名夹具通道无房间导航能力；`RealPlayBossPresentationFixture.cs:1933/:1970` |
| E3 | 一阶段 ResourcefulRat | UNCOVERED(segment:phase-one-boss-not-instrumented) | `issue94-resourceful-rat-locate-20261024.md:40/:49` |
| E4 | 坑道 `DoMetalGearPitfall` | UNCOVERED(segment:pitfall-transition-driver-required) | `ResourcefulRatBossRoomController.cs:110,126,130,144,149` |
| E5 | 机甲房 `MetalGearRatRoom01` | BOUND_UNOBSERVED(native) | 本文件 §0 + identity-binding.json（asset `CAB-fd8a04dc3f857eaf443ecef04a043a93` pathId `-6970797982886637866`、route `Base_ResourcefulRat`、category BOSS/floor-boss） |

- **入口位置口径（更正）**：E1 的"二层秘密门"位置**来自调度指令，未在仓库绑定**，故状态降级为 `UNCOVERED(segment:secret-door-location-not-bound-in-repo)`；不补伪证据，也不拿字符串相邻当绑定（与 #101 同纪律）。
- **禁止误用**：`tt_nakatomi` 属 OFFICEGEON（`decompiled/GameManager.cs:1620`），`PlayerController.cs:5653` 的 pitfall 目标是**墓穴商店**坑道；二者都**不是**鼠王巢穴。鼠王巢穴 tileset 记 `RATGEON` / `ss_resourcefulrat`（`GameManager.cs:1617`），但入口楼层/房间仍未观测。

### 3. 需要 route 能力清单（交给 #86 后续能力建设）

- R1 **secret-floor 入口执行器**：原生走到鼠王巢穴入口（门/钥匙位置待本能力票在仓库绑定），取/用钥匙，并记录 `door` step；driver 不出现 `Spawn`/`WarpToPoint`/`Teleport`。
- R2 **鼠王迷宫导航**：有界的原生房间间移动，每房间一行收据；非 Boss 房 `roomsCleared` 保持 0。
- R3 **一阶段门控**：原生打完/观察 ResourcefulRat 一阶段，再标 transition step。
- R4 **坑道执行器**：由原生房间事件驱动 `ResourcefulRatBossRoomController.DoMetalGearPitfall`，并标 transition step。
- R5 **机甲房 boss-door 行**：`roomName=MetalGearRatRoom01`、tileset=`RATGEON`、`bossGuid=4d164ba3f62648809a4a82c90fc22cae`、`gatherRequired=true`。
- R6 **存档合同**：鼠王巢穴入口会改存档；要么禁止 save advance，要么在 `saveAdvanceFiles[]` 逐项解释。
- R7 **driver step 标记 API**：允许 `MarkFirst(role, door|level-load|gate)` 且只由原生触发，保留 direct-spawn 静态扫描。

### 4. 可执行前置：compile-only 必须在游戏根 gate 跑

`tests/run_real_play_probe.ps1:356` 用 `$game\EtG.exe` 解析游戏根（`$game` = tests 目录向上两级），所以 **repo 内的 `.claude/worktrees` 或 `multiplayer_mod` 自身都不能跑 compile-only**。正确形状：

```powershell
$gate = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-95-a1'
New-Item -ItemType Directory -Force -Path (Join-Path $gate 'build') | Out-Null   # build_and_run.ps1 写 rsp 前不会建目录
& (Join-Path $gate 'build_and_run.ps1') -BuildOnly
& (Join-Path $gate 'tests/run_real_play_probe.ps1') -CompileOnly `
  -ProductPath (Join-Path $gate 'build/EtgMultiplayerMod.dll') `
  -OutputDirectory (Join-Path $gate 'build/compile-only-baseline')
```

### 5. 离线门读数（base 69bcc85 实测，rebase 前；rebase 后读数见 §7）

**G1'（`build_and_run.ps1 -BuildOnly`）**

- BUILD_EXIT=0；BUILD_MS=1507
- ERROR_CS=0；WARNING_CS=72
- DLL_SHA256=`1f76f5d6044b5548eb594292035a083d550d06ecfe6232d3fd7e6d8f227d82a4`；DLL_BYTES=4468736
- RSP_SHA256=`2d9e166217dc39ff5afc2ab809a9fb0dccae2aa99ea1d346c9005b9b5275ee74`；RSP_BYTES=48550
- SRC_CS_COUNT=354；BUILT_AT=2026-10-25T04:37:36.9103070+08:00；HEAD=`69bcc85abcaf588f54cb05083f6b56a875ce2f55`

**不带夹具的 `-CompileOnly` 基线**

- CO_EXIT=0；STATUS=COMPILE_OK；CSC_EXIT=0
- COMPILE_ONLY_SOURCES=132；COMPILE_ONLY_FIXTURE_INCLUDED=false
- RealPlayProbe.dll：OUT_BYTES=5301760；OUT_SHA=`8001be73598768dc4c6d2c5e29b20e9083bd524665a6470d6aa9b69cfac6589e`（产品 sha 同 G1'）
- 说明：本轮**不提交** driver，故 compile-only 只能给基线；带夹具的 133/true 读数要等 route 能力后由新 lane 产生。

### 6. 判定与边界

- 本轮状态：`NEEDS_NATIVE`；票保持 open；`productAcceptance=false`；`issueClosureEligible=false`。
- 零原生结论：没有开游戏、没有原生窗口、没有任何"原生表现一致"的断言。
- 清理：gate 的 `build/g1-build.log`、`build/co-baseline.stdout.log`、`build/compile-only-baseline/`、`build/EtgMultiplayerMod.dll`、`build/product-compile.rsp` 在收单后按 AGENTS 清理；`local/` 无新增。

### 7. 刷新记录（2026-10-25，base 69bcc85 → bd075dc）

- 原因：合入前 base 前进（main=`bd075dce482968dfefa02cd562b94d02f0a11010`，epoch 24，较 69bcc85 多 18 个提交）；`tests/run_real_play_probe.ps1`、`tests/RealPlayBossPresentationFixture.cs`、`tests/ProbeBossRoutePlan.ps1` 三个共享测试文件在 69bcc85..bd075dc 变更，导致 identity-binding.json 的 6 条行号证据漂移（354→356、832→851、435→448、439→452、1743→1933、1780→1970）。**刷新原因：base 前进导致的 source 行号漂移；语义与判定未变。**
- 刷新范围（只做这些）：上述 6 条 `lineChecks` 行号 + 本文件对应行号引用；identity-binding.json 的 claims、结构、`sources` 清单、判定字段均未改（三个测试文件此前不在 `sources` 清单里，故不存在 source 哈希需要更新——本轮也未新增条目）。
- 语义复核（逐条，均未变）：compile-only 仍在（`:89` 参数 / `:384` 分支）；named fixture 仍 0..8（`:851`）；identity 仍 1..8（`tests/RealPlayBossPresentationFixture.cs:67`）；共享层仍只标 elevator/boss-door（`:1933/:1970`）；route kind 与 RATGEON 仍在（`tests/ProbeBossRoutePlan.ps1:116/:143`）；`tests/RealPlayBossRoutePlan.cs:3` 的记录器边界未变。判定仍为 `BLOCKED(entry-capability)` / `NEEDS_NATIVE(route:rat-lair-entry-not-instrumented)`。
- rebase 后复测（gate=`etgm-95-a1`，base=bd075dc）：
  - G1'：BUILD_EXIT=0；BUILD_MS=1461；ERROR_CS=0；WARNING_CS=72；DLL_SHA256=`058af7b96dc5800436501ae8dd99bdff1062da1b9abfac079c3558a18384b72b`；DLL_BYTES=4468736；RSP_SHA256=`2d9e166217dc39ff5afc2ab809a9fb0dccae2aa99ea1d346c9005b9b5275ee74`；RSP_BYTES=48550；SRC_CS_COUNT=354；BUILT_AT=2026-10-25T04:59:19.6275345+08:00。
  - 无夹具 `-CompileOnly`：CO_EXIT=0；STATUS=COMPILE_OK；CSC_EXIT=0；COMPILE_ONLY_SOURCES=132；COMPILE_ONLY_FIXTURE_INCLUDED=false；RealPlayProbe.dll 5307392B / sha256 `0b88323a1bddb548cb7ae6e5243ed47c266ec0516da08164e52a0add47863939`。
- rebase 后观察到的新增约束（仅记录，不改变本 lane 判定）：带 `-BossPresentationFixtureSource` 时 runner 现在要求同目录 `fixture.json` 并通过 `Get-BossRoutePlan`（`tests/run_real_play_probe.ps1:861-863`）；本 lane 仍不产夹具，故不触发。
- §5 的读数是 rebase 前（base 69bcc85）的历史值；最终以本节为准。
- 最终 HEAD：本刷新提交（base=bd075dc），patch 三字段在交付报文重报。

### 8. 收单形态自评（按 Lead 2026-10-25 收单政策）

**结论：本票收单形态 = `卡住了`（`BLOCKED(entry-capability)`），保持 open；不属于"通过关闭"，也不属于"退回修正"（没有任何原生窗口失败读数）。**

| 充分条件 | 本票自评 |
| --- | --- |
| ① 票面 P0/主判据全部有真实原生读数且 PASS | **不满足**：本票 0 条原生读数（未开游戏、无原生窗口）；入口能力缺失使 P0 无法采样；且依赖客机入场的项在 `#317` 落地前也不可能满足。不允许用推算、也不允许用主机侧读数替代客机侧。 |
| ② 每条 `UNCOVERED(...)` 有明确归属 | 满足（归属见下） |
| ③ 每条 `INCOMPLETE(...)` 写明类别 | 本票没有 `INCOMPLETE(...)` 读数（无原生窗口）；不把 `UNOBSERVED` 写成 `INCOMPLETE`，不把"没实现"写成"没发生"。 |

**UNCOVERED 归属清单**：

- E1 `UNCOVERED(segment:secret-door-location-not-bound-in-repo)` → route v3 能力需求（承接 `#86`；需求见 §3；与 `docs/current/issue78-route-v3-requirements.md` 互补）
- E2 `UNCOVERED(segment:rat-maze-navigation-not-instrumented)` → route v3 能力需求（`#86`）
- E3 `UNCOVERED(segment:phase-one-boss-not-instrumented)` → route v3 能力需求（`#86`）
- E4 `UNCOVERED(segment:pitfall-transition-driver-required)` → route v3 能力需求（`#86`）
- E5 与表现四项（环境灯、机甲部件、死亡→Punchout、退场归零）的 `UNOBSERVED(entry-capability)` → route v3 能力需求（`#86`）；其中**客机入场泛化**挂 `#317`，**客机侧表现通道**（专属音频/骨屑碎屑/房间 ambient/黑化血条/复制体部件等，若后续审计出 `product-gap`）挂 `#318`
- **归属口径（2026-10-25 伞票更新）**：本票 PREREG **没有登记任何 `UNCOVERED(product-gap:*)`**（tests-only lane 未做产品通道审计），因此不存在「改挂 `#318`」的条目；文中出现的 `UNCOVERED(product-gap:rat-mech-room-transition)` 是 **#94 的登记引用**，承接票以 #94 为准。后续若本票补审产品表现通道，`product-gap:*` 一律按 `#318` 登记（`product-gap:client-boss-intro-gull-only` 仍归 `#317`）。
- 本票**未使用**「超出本票范围」作为任何 `UNCOVERED` 的归属替代（入口能力属本票判据本身）。

**依赖声明**：本票 P0 中凡需要客机侧读数的项，在 `#317`（客机入场泛化）未落地前**不可能满足条件①**；即使 route v3 能力先落地，也只能给 A 端读数，B 端仍需 `#317`；若后续审计出客机表现通道缺口，其修复归 `#318`，同样会阻塞「通过关闭」的条件②归属。

**收单动作**：打 `BLOCKED(entry-capability)` 标签、保持 open、把本票作为 route v3 能力需求（`#86` / `issue78-route-v3-requirements.md`）、`#317`（客机入场）与 `#318`（客机表现通道，若后续补审出 `product-gap`）的下游验收输入。


