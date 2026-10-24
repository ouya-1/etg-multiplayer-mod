# #88 Treadnaught（三层 Black Powder Mine）原生表现同步 PREREG

- 票：Gitea #88 [Boss表现] 坦克 Treadnaught：炮塔、驾驶员、舱盖与排气
- lane：hephaestus-88-a1；worktree `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-88-a1`；分支 `wt/88-a1`
- base（main）：`edfaf711c405715e22d1515587e99c7fa78ae5ff`（epoch 24 期间；资产表 `bd075dc` 起在 main）
- 本轮边界：**零原生结论**、不开游戏、不部署产品、不改已验收产品路径；只交付合规夹具 + 只读观察器 + 离线门 + 本 PREREG
- 硬规则遵守：观察器开窗前必须离线自证（Lead 新规）⇒ §10 给出 `OBSERVATION-GATE-CHECKS checked=33 failed=[]` 与负控清单；正式夹具等 #86 模板修正（`tests/fixtures/boss-presentation-template/run.ps1:96` 的 `pinUsed -ne $false`）进 main 后**一次**生成并报六项

## 1. 范围

1. 产品码核对：main 上 Treadnaught 已有何种通道、缺什么（§6）；本 lane **零 src 改动**（sisyphus 2026-10-25 批准）。
2. 合规夹具 `tests/fixtures/boss-presentation-treadnaught-room/`：用 main 的 `tests/fixtures/boss-presentation-template/new_fixture.ps1` 生成，mode=`native-elevator-direct-boss-room`，双端真实 Boss 门集结（elevator-direct + gatherRequired），禁用 `AIActor.Spawn`/瞬移/清普通房/`RunFloorProgression`。
3. 只读观察器 `RealPlayBossPresentationTreadnaught.cs`：默认 `INCOMPLETE`、**无 PASS 分支**、只读采样 N1–N5；不含 spawn/瞬移/清房/伤害/楼层推进。
4. 离线门：真 csc 编译门（0 error）+ 静态合规门（含 driverFiles/route/禁用 token）+ 共享 route 校验器 19/19 + main runner `-CompileOnly` 真读数 + G1' `build_and_run.ps1 -BuildOnly` 读数。
5. UNCOVERED 清单与失败码表（§11/§12）。

## 2. 判据出处（原生行号；只读 decompiled，不运行游戏）

票面判据矩阵：`docs/current/boss-presentation-discovery-20261016.md:771-798`（Treadnaught 六格 × N1–N5；`:53` 与 `:773` 标明「普通三层」）。

| 判据 | 原生来源 | 行号 |
| --- | --- | --- |
| 炮塔 4 座 + 炮塔转向（aimMode/OverrideAngle/backTurretOffset=30°） | `decompiled/TankTreaderController.cs`；`decompiled/TankTreaderMiniTurretController.cs` | Controller:7（mainGun）、:31-34（Start 收集 m_miniTurrets/m_exhaustParticleSystems）、:42-84（Update 逐帧写 aimMode/OverrideAngle）；Turret:46/:48（aimMode/OverrideAngle 属性）、:62-116（Update 状态机）、:128-141（TryGetAimAngle 优先 OverrideAngle） |
| 驾驶员 guy（"intro"/"guy_in_gun"/"guy_fire*"；Start 加入 healthHaver.bodySprites） | `decompiled/TankTreaderController.cs`；`decompiled/TankTreaderIntroDoer.cs` | Controller:11（guy）、:31-40；Intro:18（IsIntroFinished）、:79-95（DoIntro：hatch_intro 0.2s → guy "intro" 2.4s → m_finished） |
| PopHatch 舱盖（hatch_open + hatchPopVfx + 抛飞 root 克隆 1s 缩放线性衰减） | `decompiled/TankTreaderController.cs` | :13（hatch）、:98-105（OnGuyAnimation 首次命中 guy_in_gun/guy_fire* ⇒ PopHatchCR + m_hasPoppedHatch 一次性闩）、:107-122（PopHatchCR） |
| 排气 VFX_TankFart 独立粒子（不在炮塔子精灵里） | `decompiled/TankTreaderController.cs` | :25（m_exhaustParticleSystems）、:34（GetComponentsInChildren<ParticleSystem>）、:66-89（BehaviorVelocity 与 FacingDirection 夹角 >170° 关排、开排前 5 帧闩、BraveUtility.EnableEmission） |
| 入场相位 0..5（GenericIntroDoer 锁输入/镜头/时间标） | `decompiled/GenericIntroDoer.cs`；`decompiled/TankTreaderIntroDoer.cs` | GenericIntro:83（m_currentPhase）、:532-638（TriggerSequence/FrameDelayedTriggerSequence 相位推进）；Intro:25-77（PlayerWalkedIn/StartIntro/OnCleanup） |
| 死亡演出（explosionVfx × explosionCount → bigExplosionVfx × bigExplosionCount → debrisObjects × debrisCount → debrisLauncher.Launch → Destroy） | `decompiled/TankTreaderDeathController.cs` | :7-33（预制列表/计数/launcher）、:35-38（Start：ManualDeathHandling + OnPreDeath）、:47-58（OnBossDeath）、:60-131（OnDeathExplosionsCR；:126-128 debricLauncher.Launch） |
| 死亡/退休终态 | `decompiled/HealthHaver.cs` | :290（IsDead）、:292（ManualDeathHandling）、:885（ManualDeathHandling 分支） |

## 3. 阈值出处

- 本票**没有**数值型产品验收阈值（票面判据是「是否呈现/是否同源」的结构判据）；观察器只使用**有界采样**上限，来源是本 fixture 的 `observationSeconds` 与显式 cap，不是产品阈值：
  - 采样预算 240 s = `fixture.json.observationSeconds`（生成器参数 `-ObservationSeconds 240`）；采样节拍 0.1 s、日志节拍 0.5 s、日志行 cap 96（观察器 `:37-43`）。
  - 行 cap：clip 集合 24、炮塔 8、排气 8、sprite 8、flags/phases 8（同上）。
  - 死亡 spawn 计数按「prefab 引用等于 deathController 自己列表成员」分类（`Treadnaught88RecordSpawn`，观察器 `:571-577`），不使用名字/数量猜测；计数只增不减。
- 「客机入场不可判」的判据不是阈值而是通道存在性：见 §7。

## 4. a–g 合规声明

- **a) mode**：`fixture.json.mode = native-elevator-direct-boss-room`；wrapper `run.ps1:15` 同值强校验（否则 throw）。
- **b) route**：`kind=elevator-direct`；`steps=[elevator(floor=3), boss-door(floor=3,bossGuid=fa76…)]`；`bossDoorStep=1`；`gatherRequired=true`；`saveAdvance=false`；`multiActor=false`；每步 `allowRoomClears=false`；`budgetSeconds=900`。共享校验器 `Get-BossRoutePlan` 接受（routePlanSha256 见 §13）。
- **c) 禁用 token**：观察器/桩/自检三文件对 `AIActor.Spawn`、`Instantiate(`、`WarpToPoint`、`Teleport`、`RunFloorProgression`、`LoadCustomFlowForDebug`、`ApplyDamage`、`ClearRoom`、`ClearAllRooms`、`ForceClearCurrentClip` 均 0 命中（static-gate `no-forbidden-transport-tokens`）。
- **d) 只读**：观察器只读采样；4 个 Harmony patch 全部是 postfix/prefix **观测**（`SpawnVFX` 3/4 参、`SpawnDebris`、`ExplosionDebrisLauncher.Launch`），不改参数、不改返回值、不替换原生路径（static-gate `observer-harmony-observation-only` 断言无 `__result =`）。
- **e) 默认 INCOMPLETE、无 PASS 分支**：观察器注册即写 `INCOMPLETE(read-only-sample-only)`，N1–N5 全部来自模型的有界累加；无任何分支把状态改成 PASS（static-gate `observer-no-acceptance-status`；产物 `verdict=INCOMPLETE(sample-only;no-acceptance-claim)`）。
- **f) pin/seed**：`fixture.json.pinBossRoom=true`、`seed=892748981`；**pin=false+seed 不可用**（floor 3 无 seed 基线），实测见 §8；正式夹具已在 #86 模板修正进 main（`00b9b31`）后一次生成（见 §8/§14）。
- **g) 资产值**：全部取自 `docs/current/boss-asset-table-20261025.md` 第 78 行（verified），见 §5；无占位、无猜测。

## 5. 资产值（唯一来源：资产表 row 78）

`docs/current/boss-asset-table-20261025.md:78`：

    | #88 | Treadnaught / `TankTreader` | 3 | `MINEGEON` | `fa76c8cfdf1c4a88b55173666b4bc7fb` | `TankTreaderRoom` | ... | verified | ...

- bossGuid = `fa76c8cfdf1c4a88b55173666b4bc7fb`
- 真实房名 = `TankTreaderRoom`
- 目标层 = 3；tileset = `MINEGEON`
- 同房子体 `BulletManTank_Spawned`=`47bdfec22e8e4568a619130a267eab5b`（表行备注；仅记录，不是本票主目标）
- 层判定口径以资产表 §1 层↔tileset 表（`decompiled/GameManager.cs:975-986`）与 §1.2 `BossFloorData` 资产级映射（`docs/current/boss-asset-table-20261025.md:45-60`，`03_Tank` 属 3 层 MINEGEON）为准；本票两者一致。

## 6. 产品码：本 lane 零 src 改动（sisyphus 批准）

main（`edfaf71`）对 Treadnaught 已有实现（只读核对，无 `EtgMultiplayerTreadnaught*` 专属模块）：

- **0xAD Boss 子精灵**：`src/EtgMultiplayerBossChildren.cs:75` 白名单含 `TankTreaderController` ⇒ 炮塔×4、guy、hatch 共 12 个 0xAD 部件随帧/变换/显隐/RGBA 同步；wire 是 `src/EtgMultiplayerBossChildrenWire.cs:8`（72 B 记录、Revision 139 固定）。
- **死亡回放**：`src/EtgMultiplayerBossDeath.cs:42` 白名单含 `TankTreaderDeathController` ⇒ 客机在副本上调用 death controller 自己的协程重放爆炸/烟/碎屑，非产品专用协议。
- **环境**：`src/EtgMultiplayerEnvironment.cs:42/:733-735` + `src/EtgMultiplayerEnvironmentColumns.cs:9-79`（R87 可破坏石柱；不是坦克本体表现）。
- **Boss 状态**：`src/EtgMultiplayerBosses.cs` 0x70 帧含 flags/phase/health/镜头缩放/颜色；客机入场回放见 §7。

**缺口（本轮不写，记 UNCOVERED，承接票 #318）**：
1. 排气 `VFX_TankFart` 独立 ParticleSystem：0xAD 记录无粒子字段；扩字段=改既有报文（会破 Revision 139）。⇒ `UNCOVERED(product-gap:treadnaught-exhaust-particles)`，承接 **#318**（客机 Boss 剩余表现通道伞票）。
2. PopHatch 抛飞舱盖 root 克隆 + `hatchPopVfx`：无通道。⇒ `UNCOVERED(product-gap:treadnaught-hatch-pop)`，承接 **#318**。
3. 客机入场完整回放：本 Boss 无专属通道，通用回放仅 GatlingGull（§7）。⇒ `UNCOVERED(product-gap:client-boss-intro-gull-only)`，承接 **#317**（客机入场泛化）。

结论：本轮**不改 src、不新增 opcode、不改 0xAD 记录**；两条产品缺口由 #318 承接，入场泛化由 #317 承接，两者均不阻塞开窗但阻塞相应票「通过关闭」的条件 2。

## 7. 客机入场回放入口自证（Lead 裁定：A 类）

**A 类**：本 Boss 客机入场依赖通用路径，当前仅 GatlingGull 有素材 ⇒ 入场段不可判 PASS。

- 现有两条客机入场通道（同一 base 只读核对）：
  - GatlingGull：`src/EtgMultiplayerBosses.cs:199`（flags bit3 仅 `gull != null` 置位）、`:223-229`（只有 `gull.gullAnimator` 才填 `introSprite/introPosition/introHeight`）、`:599`（客机 `(frame.flags & 9) != 9` 早退）。
  - Meduzi：`src/EtgMultiplayerBosses.cs:598` 调用 `TryStartClientMeduziIntro`（`:880-886`，门槛 `MeduziIntroDoer`）。
- `grep -c "Gorgun" src/EtgMultiplayerBosses.cs` = **0**（Gorgun 在 Bosses.cs 无专属入口，不得写成「专属只有 Gorgun」）。
- `grep -c "TankTreader\|Treadnaught" src/EtgMultiplayerBosses.cs` = **0** ⇒ Treadnaught 无专属入场实现，也不在 Gull 通用回放里 ⇒ A 类。
- **脚注（口径）**：token 名沿用历史命名 `gull-only`；实际语义 =「该 Boss 无专属客机入场通道、通用回放仅对 GatlingGull 生效」。
- 窗判据里强制记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`；观察器 N1 输出 `entranceGap=UNCOVERED(product-gap:client-boss-intro-gull-only)`。

## 8. pin/seed 依赖与实测（原文）

- #86 的 pin 支持**已在 main**：`32ed5e5 ← 4451644 "tests(#86): add opt-in pinBossRoom and seed cross-checks"`（`new_fixture.ps1` 新增 `-Seed/-PinBossRoom`；`fixture.json` 写 `seed/pinBossRoom`；wrapper 传 `BossPresentationFixturePinBossRoom`；`tests/ProbeBossRoutePlan.ps1:185-215` seed/pin 交叉校验；`tests/RealPlayBossPresentationFixture.cs:170-189/:396-494` pin arm/audit/receipt）。
- **修复已进 main（`00b9b31`，#86 批 1）**：`tests/fixtures/boss-presentation-template/run.ps1:113` 现为 `$entry.transport.pinUsed -ne [bool]$config.pinBossRoom`；go-precheck 的 `-Argv` 在 `:86-89` 按 seed/pin 追加 `-Seed`/`-BossPresentationFixturePinBossRoom`；`:103-113` 增加 `fourLines.$ref` 回退；`new_fixture.ps1` 增加 `TEMPLATE_PIN_ARGV_INVALID` 静态契约（`tests/test_template_pin_generation.ps1` 覆盖）。此前该缺陷由本 lane 独立发现并上报（receipts `transportPassed=True` 但 wrapper 判 `false`），M3b 实测证实。
- **四组实测（本 lane 原始输出，floor 3 / TankTreaderRoom）**：

  ```
  OK   boss-presentation-a-room seed=0 pin=False baseline=unset sha=b25df2b3…
  FAIL boss-presentation-b-room -> INVALID(fixture:seed-baseline-diverged) seed=892748981 floor=3 expected=TankTreaderRoom baseline=unknown
  OK   boss-presentation-c-room seed=892748981 pin=True baseline=unknown sha=3307873e…
  OK   boss-presentation-d-room seed=0 pin=True baseline=unset sha=59944c65…
  ```

  （`ProbeBossRoutePlan.ps1:164-166` 的 seed 基线表只有 `'2:892748981'='MeduziRoom01'` ⇒ floor>2 无基线，`pin=false+seed` 必然 `INVALID(fixture:seed-baseline-diverged) baseline=unknown`；⇒ floor 3 必须 `pin=true`。）
- 共享 route 校验器：`tests/test_boss_route_plan.ps1` **19/19 PASS**（含 #86 三个 seed/pin 用例），不是 16/16：

  ```
  SUMMARY pass=19 fail=0 temp=C:\Users\17559\AppData\Local\Temp\boss-route-17fe88d324944eb4add12f40a9701a29
  ```

## 9. 观察器实现位置与逐字段判据

实现位置（行号以最终文件为准）：`tests/fixtures/boss-presentation-treadnaught-room/RealPlayBossPresentationTreadnaught.cs`

| 字段 | 判据条件 | 采样来源（角色） | 代码位置 |
| --- | --- | --- | --- |
| N1 入场 | `GenericIntroDoer.m_currentPhase` 相位范围 + `m_isRunning` 帧数 + `TankTreaderIntroDoer.IsIntroFinished`；客机 `BossFixtureIntroSeen/ClientIntroSprites/ClientPhases`；固定 `entranceGap=UNCOVERED(...gull-only)` | A+B | 采样 `:223-260`；模型 `N1()` `:974-989` |
| N2 战斗 | 炮塔数/aimMode(AtPlayer|Away)/OverrideAngle/角度范围/enabled/spriteId；guy clip 集合+帧范围+fire 命中；hatch clip 集合+帧范围+hatch_open；`m_hasPoppedHatch` 与 popFrame；排气系统数/来源/emission 计数/粒子数/是否独立于炮塔/路径 | A+B | `:262-430`（FillTurrets/FillExhaust）；`N2()` `:990-1020` |
| N3 转阶段 | 票面矩阵本项为 U（未确认独立转阶段）⇒ 固定 `unobserved(phase-absent:no-independent-transition-confirmed)`（**相位确实不存在**，不是 not-implemented） | A+B | `N3()` `:1021-1025` |
| N4 死亡 | death controller 自身配置（explosion/big/debris/launcher）+ 实际 spawn 计数（prefab 引用 ∈ 自身列表）+ launcher 调用数 + `bossDeathShows` 增量 + deathFrame | A+B | 采样 `:410-430/:571-577`；`N4()` `:1026-1043` |
| N5 退场 | boss/副本退役、actor 销毁、客机副本 seen/retired/排气 on/particles、房间清理、deathChain | A+B | `N5()` `:1044-1060` |
| 缺失/相位语义 | 无输入 ⇒ `unobserved(field-missing:<field>)`；相位确实未发生 ⇒ `unobserved(phase-absent:<reason>)`；**禁止** not-implemented | 模型 | `:805-1060` |

## 10. 观察器离线自证（Lead 新硬规则）

- 设计：观察器的累加/格式化半部是纯 C# `Treadnaught88Model`（`RealPlayBossPresentationTreadnaught.cs:706-1167`，签名不含任何 Unity 类型）。`compile-gate.ps1` 用 harness 桩把**同一文件**编成 DLL；`self-check.ps1` 反射加载该 DLL，用**离线构造的合成帧序列**驱动模型。
- 覆盖：正向序列 5 帧覆盖 N1–N5 全字段（相位 0..5、guy intro→guy_in_gun→guy_fire_01、hatch intro→closed→open、popped latch、4 炮塔 aim/override/角度/sprite、2 排气系统 emission 开关/粒子数/独立性/路径、死亡配置 25/6/10 + 实际 25/6/10 + launcher 1、deathShows 0→1、客机副本表值）；每条字段断言出**真实数值**。
- 负控（11 条 + 空模型 5 条）：删/坏单个输入 ⇒ 必须 `unobserved(field-missing:<field>)`，不许静默 0、不许崩；空模型 ⇒ 五个字段全部 `unobserved(phase-absent:…)`；并断言五个字段/notes/summary 都不出现 not-implemented。
- 原始输出（compile-gate 内置执行，文件 `build/lane-88-a1/offline-gates/`）：

  ```
  OBSERVATION-GATE-CHECKS checked=33 failed=[] status=PASS gate=observer-offline-self-proof
  ```

## 11. UNCOVERED 清单

| 代号 | 含义 | 承接票 | 证据/边界 |
| --- | --- | --- | --- |
| `UNCOVERED(product-gap:treadnaught-exhaust-particles)` | 客机无排气粒子通道；客机副本上的 emission 不被产品驱动 | **#318** | §6 缺口 1；观察器 N2 记录两端的 exhaust on/off/particles 供后续对照 |
| `UNCOVERED(product-gap:treadnaught-hatch-pop)` | 客机无 PopHatch 抛飞舱盖/hatchPopVfx 通道 | **#318** | §6 缺口 2；观察器记录 popped latch/hatch_open/popFrame 两端值 |
| `UNCOVERED(product-gap:client-boss-intro-gull-only)` | 本 Boss 客机入场无专属通道，通用回放仅 GatlingGull | **#317** | §7；N1 固定输出该 code |
| `unobserved(phase-absent:no-independent-transition-confirmed)` | N3 转阶段未确认（票面 U） | 矩阵 `:789` |
| 灯光/屏幕/音频（Boss 专属） | 票面矩阵 U 格 | 不判、不猜 |

## 12. 失败码表

| 码 | 触发 | 归属 |
| --- | --- | --- |
| `INVALID(fixture:seed-baseline-diverged) baseline=unknown` | floor>2 且 pin=false 带 seed | 路线/夹具（已实测） |
| `INVALID(route-plan-missing)` | 有 route 但未给 -RoutePlan（含 -CompileOnly） | runner 前置 |
| `INVALID(fixture-noncompliant:direct-spawn)` | driver 命中 `AIActor.Spawn` 等 | 共享校验器 |
| `COMPILE_PREFLIGHT_FAILED` / `COMPILE_ONLY_FAIL` | 驱动编译失败 | 编译门 |
| `INVALID(fixture:floor1-not-ready|elevator-floor-not-ready|floor2-not-ready)` | 真实电梯降层未就绪 | 夹具 |
| `INVALID(fixture:room-not-identified|boss-not-placed|room-name-mismatch)` | 目标房/房名/Boss 未生成 | 夹具 |
| `INVALID(fixture:gather-missing:A|B)` / `INVALID(route-gather-missing:A|B)` | 双端 Boss 门集结未达成 | 夹具/route |
| `INVALID(route-step:N:missing|floor-mismatch|room-mismatch|bossdoor-missing|player-died)` | route 步判据 | 共享校验器 |
| `INVALID(fixture:pin-audit-failed) armWrites=0` | pin 未写入 PriorFloorSelectedBossRoom | #86 pin 审计 |
| `unobserved(field-missing:<field>)` | 观察器缺某字段输入（负控/真实缺失） | 观察器 |
| `INCOMPLETE(read-only-sample-only)` | 观察器默认终态（本 lane 唯一合法终态） | 观察器 |

## 13. 离线门原始读数

- **G1' 产品构建**（`build_and_run.ps1 -BuildOnly`，worktree 内，未部署；base `00b9b31`）：`BUILD_EXIT=0`、`BUILD-OK NOT-DEPLOYED`、`error CS=0`、`warning CS=72`（全部为既有基线）、DLL `4,472,320 B / 784B55A0…`、`src .cs = 354`、rsp `48,550 B / CBDF3B2A…`、构建时刻 `2026-10-25T05:13:16+08:00`（`build/lane-88-a1/offline-gates/g1-prime-build.json`）。
- **夹具内 csc 编译门**：`status=PASS`、`errorCS=0`、`warningCS=0`、`dllBytes=36352`、`dllSha256=5171ACDD…`（含硬规则自检 `checked=33 failed=[]`；2026-10-25T05:21 最终夹具读数）。
- **main runner `-CompileOnly`**（真读数）：

  ```
  COMPILE_ONLY_SOURCES=133
  COMPILE_ONLY_FIXTURE_INCLUDED=True
  COMPILE_ONLY_FIXTURE_SOURCE=…\tests\fixtures\boss-presentation-treadnaught-room\RealPlayBossPresentationTreadnaught.cs
  cscExit=0 status=COMPILE_OK sources=133 fixtureIncluded=True   （error CS 计数 = 0）
  ```

- **静态合规门**：`STATIC-GATE checked=50 failed=[] status=PASS`（含 `-RequirePrereg`；2026-10-25T05:21 最终夹具读数）。50 条**不是** 50 条判据，分类如下（避免误读）：
  - **判据/契约 38 条**：身份+资产 13（testId/issue/bossType/guid/floor/room/mode/schema/driverFiles/seed/pin + 资产表行与值）；路线 12（共享校验器接受 + kind/步数/两步期望/无清房/bossDoorStep/gather/saveAdvance/multiActor/budget/tileset）；观察器契约 13（身份 5 + 默认 INCOMPLETE + 无 PASS + 禁用 token + 采样对象齐全 + Harmony 只读 + phase-absent/field-missing 语义 + 无 not-implemented）。
  - **结构 7 条**：wrapper 绑定（mode guard、FloorCount=2、RoutePlan、pin、seed、无 -FloorProgression、无 -AllowSaveAdvance）。
  - **防漂移/证据链 5 条**：自检存在且含负控、桩与共享 harness 防漂移、PREREG 存在且含声明 token。
- **共享 route 校验器**：`SUMMARY pass=19 fail=0`（19/19，原始文件 §8；2026-10-25T05:21 最终夹具读数）。

## 14. 清理记录

- 未启动游戏、未部署产品、未写主树；本 lane 只在 worktree 的 `src/tests/docs/build` 写。
- 产品构建产物与门读数保留在 `build/lane-88-a1/offline-gates/`（用途：离线门原始证据；可再生）。
- **正式夹具生成记录**：`00b9b31`（#86 模板修正进 main）后执行 `build/lane-88-a1/generate-final.ps1` **一次**：删除 rehearsal 前先把旧字节记入 `build/lane-88-a1/rehearsal-before-generation.txt`，再由 main 的 `new_fixture.ps1` 生成，回填观察器/5 个门文件；生成清单（10 文件 + 字节 + sha256）在 `build/lane-88-a1/final-fixture-manifest.txt`。生成器为共享模板代码，本 lane 未改模板。
- 生成脚本 `build/lane-88-a1/generate-final.ps1` 三重复核：template `pinUsed` 已修（拒绝 `pinUsed -ne $false`）、资产表 row 含 guid/room/MINEGEON、工具备份 5 文件齐全；并断言生成后 fixture.json 的 testId/guid/floor/room/pin/seed 与期望一致。
- 演练目录 `build/lane-88-a1/template-sim/`（模拟修复的端到端演练，非提交内容）保留作证据；`build/` 全部 gitignored、可再生。
- 临时命名探针脚本在 `%TEMP%`（`seedprobe-88*.ps1`、`g1-88.ps1`），任务结束删除；不留在仓库。

## 15. 六项身份（最终生成后回填，本表由报告行同步）

| 项 | 值 |
| --- | --- |
| base(main) | `00b9b3121c82a7c498c5b0dcbd62c6f22de79e0f` |
| HEAD(40) | 报告的 L88 行给出（提交后计算；本文件不自引 HEAD，避免自指） |
| patchHash（`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` 的 sha256） | 报告的 L88 行给出 |
| bytes / 文件数（patch 覆盖范围，`src tests`） | 报告的 L88 行给出 |
| plan sha256（本 PREREG 行数+字节+sha256） | 报告的 L88 行给出（本文件行数/字节/哈希在报告时计算） |

## 16. 依赖与后续

1. **#86 模板修正已进 main**（`00b9b31`；`run.ps1:113` `pinUsed -ne [bool]$config.pinBossRoom`、`:86-89` argv 加 `-Seed`/`-BossPresentationFixturePinBossRoom`）⇒ 正式夹具已按 §14 一次生成并重跑四门（§13 读数）。生成脚本 `build/lane-88-a1/generate-final.ps1` 保留可复算。**端到端演练已做**：在 `build/lane-88-a1/template-sim/` 复制模板并模拟 `pinUsed` 修复后生成成功（10 文件，fixture.json/route.json/run.ps1/observer/5 工具），演练夹具的 compile gate `checked=33 failed=[] status=PASS errorCS=0`、static gate `checked=50 failed=[] status=PASS`；正式夹具仍只在真修复进 main 后生成一次。演练还发现 `BossSlug` 必须传 `treadnaught`（生成器自动加 `-room`），已在生成脚本修正。
2. 资产表 §1.2 `BossFloorData` 口径已由 sisyphus 下发（`03_Tank`=3 层 MINEGEON，与本票一致）；若表更新进 main，§5 引用行号随表修订，不改值。
3. 产品缺口已由 **#318**（排气、Pop-hatch；伞票 2026-10-25 atlas 建）与 **#317**（客机入场泛化）承接；本 lane 不写 src。#318/#317 不阻塞开窗，但阻塞相应票「通过关闭」的条件 2。
4. 原生窗由 prometheus 在 GO 后执行（本 lane 零原生、不开游戏）；开窗前必须已有 §10 的离线自证。

## 17. 收单形态自评（Lead 2026-10-25 收单政策）

**三条充分条件逐条对照**

| 条件 | 本票现状（证据） | 是否满足 |
| --- | --- | --- |
| 1) 票面 P0/主判据全部有**真实原生读数**且 PASS（不接受推算、不接受主机侧替代客机侧） | N1–N5 五格**零原生读数**：本 lane 零原生（不开游戏），窗由 prometheus 在 GO 后执行；尚无任何 `realplay.log` 读数。客机侧 N1（入场）依赖 #317；N2/N4/N5 客机侧必须用客机端真读数，主机侧读数不能替代 | **不满足（0/5 有读数）** |
| 2) 每条 `UNCOVERED(...)` 有明确归属（#316 帧级采样 / #317 客机入场泛化 / #318 产品伞票 / route 能力票） | `UNCOVERED(product-gap:treadnaught-exhaust-particles)` → **#318**；`UNCOVERED(product-gap:treadnaught-hatch-pop)` → **#318**；`UNCOVERED(product-gap:client-boss-intro-gull-only)` → **#317** | 满足（三条均已挂票，无「超出本票范围」代替归属） |
| 3) 每条 `INCOMPLETE(...)` 写明「载体退役 / 相位未发生 / 量具缺陷」，且不含「没实现却当没发生」 | 见下表逐条分类；产品缺口一律走 UNCOVERED，不塞进 INCOMPLETE | 满足 |

**INCOMPLETE 分类表**

| 值 | 类别 | 说明 |
| --- | --- | --- |
| `INCOMPLETE(read-only-sample-only)` | **量具状态** | 观察器注册即写的默认占位，不是结论；窗后由真读数替换。不是「没实现却当没发生」 |
| `unobserved(phase-absent:no-independent-transition-confirmed)` | **相位未发生** | N3 票面矩阵本项为 U（`boss-presentation-discovery-20261016.md:789`）；相位确实不存在，不是未实现 |
| `INCOMPLETE(...carrier-retired)`（若出现） | **载体退役** | Boss 在采样完成前退役/销毁（观察器 `Treadnaught88Finished` 的退役分支） |
| `unobserved(field-missing:<field>)` | **量具缺陷（显式）** | 输入缺失必须显式标缺失，不许静默 0；自检负控覆盖 |

**收单形态（三选一）**：**`卡住了`**，保持 open，标签 `BLOCKED(#88: native-window-not-run; #317-not-landed)`。

- **不是「通过关闭」**：条件 1 不满足（0 条 P0 原生读数）；禁止把 UNCOVERED 当 PASS、把 INCOMPLETE 当通过。
- **不是「退回修正」**：当前没有窗口失败读数，也没有证据指向产品缺陷；产品缺口已按 UNCOVERED 挂票。
- **卡住原因（结构/基础设施，不是判据）**：
  1. 原生窗未执行（GO 未到，prometheus 未跑）⇒ 条件 1 不可能满足；
  2. **#317 未落地 ⇒ 依赖客机入场的 P0 项（N1）结构上不可判**——本票 P0 含客机入场项，这一点必须写明：**#317 落地前，条件 1 不可能满足**；
  3. ~~#86 模板修正未进 main~~ 已解除：`00b9b31` 已修 `run.ps1:113` + argv（§8），正式夹具已一次生成、四门全绿（§13）。
- **解除条件**：①#86 修正进 main → 本 lane 一次生成正式夹具并重跑四门；②prometheus 在 GO 后跑出原生窗真读数 → 按条件 1 重评；③#317 落地（或 Lead 明确裁定 N1 记「超出本票范围」并由 Lead 批准）→ 才能对 N1 下结论。届时按读数选 `通过关闭` / `退回修正` / `卡住了(BLOCKED(具体码))`。

