# #116 Boss 黑化变体 预注册（PREREG v1，冻结）— 2026-10-25

- 票：#116「Boss 黑化变体（Jammed）」。执行者：hephaestus-116-a1；attempt=a1。
- 基线：main `32ed5e5e475b65048b11aa8ab0a0760ea52652d7`（epoch 23，pin 已合入；2026-10-25T04:53 实测；lane 已从 `69bcc85` ff 到该 base）；lane worktree `...\.claude\worktrees\116-a1`，branch `wt/116-a1`，开窗时 HEAD 冻结。
- 状态层（判定/发布/0x90+0x91/客户端镜像）已在 main；本票只做**增量**：客户端「子精灵/独立部件」黑化材质通道 + env 门控诊断。productAcceptance=false，issueClosureEligible=false。
- 本轮执行边界（冻结令 + Lead 裁定）：**只离线** = 产品码 + 接线 + 离线门 + 合规夹具骨架 + `-CompileOnly` 真读数；零原生结论，不开游戏。原生窗由 prometheus 单槽。

## 0. 结论先行（本票要判的唯一问题）

客机复制体的**子精灵/独立部件**（`BossChildren` 镜像出来的 part）在宿主 Boss 被 Jam 时是否与宿主一样继承黑化材质；若不继承，落点只在 `src/EtgMultiplayerBossChildren.cs`（按 part 施加/还原）+ `src/EtgMultiplayerJammed.cs`（诊断与生命周期接线），不改判定、发布、宿主语义，不新增消息类型/Revision（当前 139）。

静态依据（只作设计依据，**不作原生结论**）：
- 宿主黑化材质来自 `AIActor.UpdateBlackPhantomShaders()`（`decompiled/AIActor.cs:1304-1373`）：遍历 `healthHaver.bodySprites`（主精灵 + `AIAnimator.ChildAnimator.IsBodySprite` 登记的子动画器，`decompiled/AIAnimator.cs:368-370`；`AIShooter` 挂手 `:607-611`；`TankTreaderController.Start` 登记 hatch/guy，`:38-39`；`BeholsterController` eye/pupil `:82/:87`；`BeholsterTentacleController` `:181`；`BodyPartController` `:57/:61/:84`），非主 body sprite 额外 `_ApplyFade=0`（`:1331-1334`），枪精灵 `_ApplyFade=0.3`（`:1343-1372`）。
- 客机复制体：`Instantiate` 后在 `spawningDummy` 内激活（`HealthHaver.Awake` 只登记 `base.sprite`，`decompiled/HealthHaver.cs:194/:400`），随后所有 MonoBehaviour 被关（`src/EtgMultiplayerMod.cs:2474-2499`）⇒ `AIAnimator.Start`/控制器 `Start` 永不跑 ⇒ 复制体 `bodySprites` 缺子精灵。产品当前只对 `actor.sprite` 做镜像（`src/EtgMultiplayerJammed.cs:918-996`），子精灵 part（`src/EtgMultiplayerBossChildren.cs:535-586`）没有材质通道。

## 1. 六项格式门

### ① 允许路径（只这些写入）
- `docs/current/issue116-jammed-native-prereg.md`（本文件）
- `src/EtgMultiplayerJammed.cs`
- `src/EtgMultiplayerBossChildren.cs`
- `tests/JammedVisualTests.cs`（仅 stub 声明，sisyphus 裁定 B）
- `tests/BossChildrenCoverageTests.cs`（仅 stub 声明，sisyphus 裁定 B）
- 构建产物目录（不入 Git）：`build/lane-116-a1/`

只读引用：`tests/fixtures/boss-presentation-gorgun-room/**`（#84 票级夹具，**不改**）、`tests/run_real_play_probe.ps1`、`build_and_run.ps1`、`tests/test_jammed_visual.ps1`、`tests/test_boss_child_coverage.ps1`。

禁止：`src/EtgMultiplayerBosses.cs`（healthbar/jammed 相关在 `EtgMultiplayerEnemyStatus.cs` 与 `Bosses`，不可写 ⇒ 记 `UNCOVERED(product-gap:boss-healthbar-jammed)`）、其它 src、tests 改写、main 树写入、新消息类型/protocol id/Revision 变更、Gitea 凭据、正式插件部署、原生开窗。

### ② write_files
`docs/current/issue116-jammed-native-prereg.md`、`src/EtgMultiplayerJammed.cs`、`src/EtgMultiplayerBossChildren.cs`、`tests/JammedVisualTests.cs`（+3/−0，stub 声明）、`tests/BossChildrenCoverageTests.cs`（+2/−0，stub 声明）。**只 additive**：新增字段/函数/分支，不改既有 jammed 判定（`JammedDecide`）、发布（`NoteJammedBecame` 的包内容）、宿主镜像语义；`BossChildren` 中 #93 的 AdvancedDragun 改动不得回退。

### ③ watch_files（只读核对）
`src/EtgMultiplayerBosses.cs`（Gorgun 客机入场/0x70）、`src/EtgMultiplayerMeduziVisuals.cs`、`src/EtgMultiplayerMeduziCrawl.cs`（crawl 材质）、`src/EtgMultiplayerEnemyStatus.cs:470-479`（bodySprites 已知限制）、`src/EtgMultiplayerMod.cs:2440-2530`（复制体建/关组件）、`tests/fixtures/boss-presentation-gorgun-room/{fixture.json,route.json,run.ps1,RealPlayBossPresentationGorgun.cs}`、`tests/test_jammed_visual.ps1`（mutation 锚点）、`tests/JammedVisualTests.cs`（离线 stub）、`tests/test_boss_child_coverage.ps1` + `tests/BossChildrenCoverageTests.cs`（#93/白名单锚点）、`tests/run_real_play_probe.ps1`（CompileOnly）。

### ④ 验收映射 N1–N5（合规范例：`boss-presentation-gorgun-room`，2 层 `MeduziRoom01`）
| 格 | 原生触发 | 必测双端证据 | 判据（来源） |
|---|---|---|---|
| N1 入场 | 电梯直达 2 层 → 真实 Boss 门 | 双端 `roomEntry` 收据：`test_id/issue/floorAfter=2/roomName=MeduziRoom01/bossGuid=c367f00240a64d5d9f3c26484dc35833/normalRoomsCleared=0/pinUsed=false/forbidden=none/fourLines.room=true` | 夹具 `run.ps1` 收据校验；Gorgun 客机入场走**专属**实现（见 §3），不依赖 gull 通用路径 |
| N2 战斗 | 宿主 `CheckForBlackPhantomness` 判定 → `BecomeBlackPhantom` | 宿主 `JAMMED: key slot curseMean roll jammed=1`；客机 `JAMMED-REPLAY: key ... jammed=1 boss=1 forced=...`；主精灵 shader=phantom；**子精灵**：客户端 `BossChildren` part 在 `actor.IsBlackPhantom` 时 shader=phantom 且 `_PhantomGradientScale/_PhantomContrastPower` 与 `BlackPhantomProperties` 相等、`_ApplyFade=0` | `AIActor.cs:1322-1335`；同一 actor 两端 key 一致（0x90/0x91）；宿主 `bodySprites.Count` 与其子精灵身份由 `JAMMED-PROBE` 行给出 |
| N3 转阶段 | 原生 Gorgun 无 phase → 记 not-applicable；若原生有 phase/血量分段则要求 jam 位不回落 | 客机 mirror tick 0.5s 自检（`JammedVisualCurrent`） | `EtgMultiplayerJammed.cs:863`（0.5s 修复）；phase 缺失时 N3=not-applicable，不作 PASS |
| N4 死亡 | 宿主原生 `AIActor.PreDeath`（jammed boss 只解锁成就，`AIActor.cs:2864-2867`；非 boss jammed 才 `BurnBlackPhantomCorpse` `:2869-2872`） | 宿主 `healthZero/deathChain` 收据；客机 `BossChildrenRetirement` 结束 → `boss children death released`，part 的 `phantomMaterial` 与 sprite 被 `Destroy`；`jammedMirror` 在 TTL 10s + 0.5s tick 内移除 | `BossChildren.cs:620-643`；`EtgMultiplayerJammed.cs:1057`（TTL）、`:238` |
| N5 退场 | 大厅/结算/层切换 | `jammed mirrors cleared (floor change)`、`ClearBossChildren` 后无残留 phantom 材质；客机不重启原生 AI | `EtgMultiplayerJammed.cs:1046-1050/:998-1010`；`BossChildren.cs:645-649` |

### ⑤ 原生免除与否
**不免除**：材质/子精灵/死亡回收只能在实机双端判。但**本轮冻结不排窗** ⇒ 所有原生格记 `PENDING-NATIVE(compliant-window-frozen)`，不得写成 PASS/FAIL。
- Treadnaught 第二用例：`blocked-by #88`（其 `boss-presentation-treadnaught-room` 由 #88 落地）+ `UNCOVERED(route:treadnaught-fixture-pending-88)`。
- Lich 双体 prevent/force：Bullet Hell 6 层 ⇒ `UNCOVERED(route:bullet-hell-only)`，不硬造路线。
- boss 血条 jammed 变体：`UNCOVERED(product-gap:boss-healthbar-jammed)`（`EtgMultiplayerBosses.cs` 不可写）。
- 枪精灵 `_ApplyFade=0.3`：本票不改；由 probe 采集，原生未判前记 `PENDING-NATIVE(jammed-gun-sprite)`。

### ⑥ 依赖自检
需要：main 的 `tests/fixtures/boss-presentation-gorgun-room`（已落盘，只读）、`tests/run_real_play_probe.ps1 -CompileOnly`、`build_and_run.ps1 -BuildOnly`（G1'）、离线门 `tests/test_jammed_visual.ps1` 与 `tests/test_boss_child_coverage.ps1`。**无新增依赖**；原生槽由 prometheus 单槽排队，本票不自行开窗。

## 2. 合规夹具（不新建、只复用 #84）

| 条件 | 本票落实 |
|---|---|
| a 独立具名目录 | `tests/fixtures/boss-presentation-gorgun-room/`（#84 生成；testId=目录名；BossGuid `c367f00240a64d5d9f3c26484dc35833`、ExpectedRoomName `MeduziRoom01`、targetFloor=2）|
| b mode/run/preview | `fixture.json.mode=native-elevator-direct-boss-room`；wrapper 强制 mode；preview 行 `transport=descend:warp-elevator`、`floorProgressionSwitches=(none)`、`normal-room-combat=false`、`characterAttack=unchanged`；`route.json`=elevator+boss-door，无 floor-progression |
| c 路径 | 原生电梯直达 2 层 → A/B 电梯口集合 → 走真实 Boss 门；不清普通房、不打小怪、不跑 RunFloorProgression、不传送、不 Spawn Boss |
| d 共享驱动 | `RealPlayBossRoomEntry` 与 `RealPlayBossPresentationFixture` 保留原角色持枪/瞄准/移动/原生扳机/弹道伤害；观察器只加表现证据（#84 的 `RealPlayBossPresentationGorgun.cs` 现为只读 INCOMPLETE stub） |
| e 观察器 | 默认 `INCOMPLETE(native-presentation-not-implemented)`；到达/击杀/exit 0 都不判通过 |
| f 双端收据 | 两端 `roomEntry` 各一份，roomName/bossGuid 与 fixture.json 完全一致，`normalRoomsCleared=0`、`pinUsed=false`、`forbidden=none` |
| g 收据同目录 | 两端收据落同一 run 目录（direct-first + layout preflight 由 wrapper/runner 负责） |

- GO 必须带 `-BossRoomTargetFloor 2`（=fixture targetFloor），否则 `INVALID(fixture-noncompliant:target-floor)`。
- 本票**不改** #84 目录、不新增 tests 观察器；`-CompileOnly` 的 fixture source 用 #84 的 `RealPlayBossPresentationGorgun.cs` ⇒ 期望 `COMPILE_ONLY_FIXTURE_INCLUDED=True`，driver 即 #84 观察器（与任何新观察器不同名）。

## 3. 客机入场回放入口自证（Lead 裁定，二选一 → 本票选 B）

**B：Gorgun 客机入场由专属实现，不走通用路径。**
- 入口：`src/EtgMultiplayerBosses.cs:598 DrawBossIntroActors` → `:880-902 TryStartClientMeduziIntro`（在 `DrawBossIntroActors` 内先于 `(frame.flags & 9) != 9` 的通用分支调用），`BeginClientBossIntro` /`EndClientBossIntro`（`:904-938/:940-...`）管镜头/输入/动画器。
- 素材来源：`actor.GetComponent<MeduziIntroDoer>()` 专属分支（`:886`）+ 专属表现通道 `src/EtgMultiplayerMeduziVisuals.cs`（0xCA-0xCD，`src/EtgMultiplayerMeduziPresentationWire.cs:10-15`）与 `src/EtgMultiplayerMeduziBodyAnimation.cs`。
- grep 反证通用路径是 Gull 专属：`src/EtgMultiplayerBosses.cs:193-200` 的 flags bit3(`8`) 只在 `GatlingGullIntroDoer gull != null` 置位；`:223-237` 只有 gull 填 `introSprite/introPosition/introHeight`；`:599` 通用 replay 要求 `(flags & 9)==9`。Gorgun 不读这些字段 ⇒ **不记** `UNCOVERED(product-gap:client-boss-intro-gull-only)`。
- 请 minos 核此自证（文件+行号）。

## 4. 合法强制/禁止清单（原生来源，静态）

| 类别 | 原生位置 | 可达性（合规 1–5 层） |
|---|---|---|
| Force | `DungeonPlaceable.cs:144/:178/:443`、`SummonEnemyBehavior.cs:227`、`Projectile.cs:1482`、`SpawnEnemyOnDeath.cs:136`、`SpawningProjectile.cs:44`、`LichIntroDoer.cs:33`（第二只 Lich） | 布局/召唤类在 1–5 层可出现；Lich=6 层 ⇒ bullet-hell-only |
| Prevent | `LichIntroDoer.cs:28`（第一只 Lich）、`BashelliskBodyPickupController.cs:11`、`MirrorImageBehavior.cs:123`（prevent）/ `:205`（取消 prevent） | MirrorImage/召唤类可在 1–5 层；Lich=6 层 |
| 门禁 | `AIActor.cs:1887`（`CompanionOwner==null && IsNormalEnemy && !PreventBlackPhantom`）、`:1896`（`ForceBlackPhantom || Random.value < num`） | — |

产品行为不新增强制源；本票只验证「已被合法强制/禁止的 Boss 在客机材质与回收上是否一致」。

## 5. 判据与阈值（冻结；原生窗解冻后按此判）

1. `T-state`：同 id 两端 jam 位一致 = 100%；`JAMMED`/`JAMMED-REPLAY` 行的 `curseMean/roll/forced` 与 0x90 载荷一致（已有状态层验收，回归用）。
2. `T-body`：客机主精灵 `shader == (OverrideBlackPhantomShader ?? Brave/LitCutoutUberPhantom)`，且参数与 `BlackPhantomProperties` 相等、`_ApplyFade=0`（来源 `AIActor.cs:1322-1335`）。
3. `T-child`：对宿主 `bodySprites` 中**非主精灵**的每一项，客机同名 part 必须满足 (a) shader 相同、(b) 两个参数相同、(c) `_ApplyFade=0`；覆盖数 `covered >= 1` 才判 N2 子精灵格 PASS；`covered == 0`（宿主没有登记子精灵）⇒ `UNCOVERED(product-gap:jammed-child-body-sprite-unregistered)`，不判 PASS/FAIL。
4. `T-death`：宿主 `healthZero/deathChain` 收据存在；客机 part 退休日志出现；part 的 `phantomMaterial`/sprite 均被 Destroy（计数 = 创建数）；`jammedMirror` 消失 ≤ 10s+0.5s（来源 `JammedMirrorTtl=10`、tick 0.5s）。
5. `T-unjam`：unjam 后 1 个 tick（≤0.5s）内 shader 回到捕获的 originalShader（来源 `MirrorJammedShader` 既有语义 + 0.5s 修复）。
6. `T-purity`：源 diff 只有新增（`git diff --numstat` 删除行只允许注释/空行调整 0 行或经逐项说明）；0x90/0x91 包长与 Revision 139 不变；`HasMirroredBossChildren` 与 #93 段落逐字节不变。

## 6. 失败分类

- `INVALID(identity)`：base/HEAD/diffHash/DLL sha 与报告不符。
- `INVALID(fixture-noncompliant:*)`：窗口不走电梯直达/无 roomEntry/收据不符（含 target-floor 不一致）。
- `INVALID(compile)`：`-CompileOnly cscExit != 0` 或缺 `COMPILE_ONLY_*` 行。
- `FAIL(product:child-phantom-missing)`：宿主有登记子精灵而客机 part shader 非 phantom（T-child 覆盖 ≥1 且不满足）。
- `FAIL(product:material-leak)`：死亡/退场后仍有 phantomMaterial/sprite 未释放。
- `INCOMPLETE(no-compliant-window)`：冻结期无窗；不得写成通过。
- `UNCOVERED(...)`：见 §1⑤/§7。

## 7. UNCOVERED / blocked 记账

- `UNCOVERED(route:bullet-hell-only)`：Lich 双体 prevent/force。
- `blocked-by #88` + `UNCOVERED(route:treadnaught-fixture-pending-88)`：Treadnaught 子精灵第二用例。
- `UNCOVERED(product-gap:boss-healthbar-jammed)`：血条 jammed 变体（`EtgMultiplayerBosses.cs` 不在写域）。
- `UNCOVERED(product-gap:jammed-replica-body-parts)`：Ammoconda 等 `ReplicaParts` 独立部件不在 `BossChildren` 通道内（本票不改 `ReplicaParts`）。
- `PENDING-NATIVE(jammed-gun-sprite)`：枪精灵 `_ApplyFade=0.3` 只采集不判。

## 8. 身份四元组（报六项时按此填）

1. 源码：`baseCommit=69bcc85abcaf588f54cb05083f6b56a875ce2f55`；`diffHash = sha256(git -C <worktree> diff --no-color 69bcc85 -- <3 files>)` + bytes + 文件数。
2. 候选：`build/EtgMultiplayerMod.dll` 的 `sha256` + bytes（G1' `build_and_run.ps1 -BuildOnly` 产出）。
3. 夹具：`boss-presentation-gorgun-room` 的 `fixture.json/route.json/run.ps1/RealPlayBossPresentationGorgun.cs` 四份 sha256 + testId + issue + guid + targetFloor。
4. 环境：`ETGM_JAMMED_PROBE`（默认关/采集时 1）、`-CameraView room`、RoleCount=2、`-BossRoomTargetFloor 2`、输出目录 `build/lane-116-a1/<run>`、机器/进程隔离说明。

## 9. 两轴与 A/B

- Motion 轴（主）：材质/子精灵/死亡回收判据（§5 T-state/T-body/T-child/T-death/T-unjam）。
- Performance 轴（独立窗）：同夹具同 jam 状态下的帧序列/对象数（插件帧 ms、part 数、材质实例数），不与 Motion 混判。
- A/B 交替两批：Batch-1 A 端先启动、B 后；Batch-2 B 先、A 后；两批同一候选、同一夹具身份；任一批 INVALID 则整次 INVALID。
- 冻结期两轴均 `PENDING-NATIVE(compliant-window-frozen)`，不预填读数。

## 10. 输出与清理

- 输出根：`build/lane-116-a1/`（离线门、G1'、CompileOnly、PREREG 回执）。每个门单独子目录，禁止复用已有目录（wrapper 要求 fresh）。
- 结束：记录清理前后占用；删除无用途的临时副本/日志/中间 exe；`local/` 只通过 `tools/prune_local.ps1`；不删 `.codegraph`、正式插件、游戏资源/存档。

## 11. additive 自证（#93 不回退）

报六项时附：`git diff` 逐项说明「新增/未改」；`tests/test_boss_child_coverage.ps1` 的 `HasMirroredBossChildren` 提取与 4 个 mutation 锚点、3 个 GUID 锚点、5 个 pose 集成串全部原样通过（#93 的 AdvancedDraGun 分支未动）；`tests/test_jammed_visual.ps1` 的 8 个 mutation（None + 8 回归）全部通过；`HasMirroredBossChildren` 提取仍唯一。
## 12. baseline-red fix（pre-existing，2 stub；sisyphus 2026-10-25 裁定 B）

本票开工时两个既有离线门在**干净 base**（先 `69bcc85`，后 `32ed5e5`）已红，原因都是产品类型已进 main、测试 stub 未跟；与 #116 产品码无关：

- `tests/test_jammed_visual.ps1 -Mutation None` → `Generated.cs(116,21): error CS0103 ReapplyEnemyHealthMirror`（`ApplyJammedMirror` 调用的产品方法未 stub）。
- `tests/test_boss_child_coverage.ps1` → `Coverage.cs(15,39): error CS0246 AdvancedDraGunIntroDoer`（#93 产品类型未 stub）。

修复（只 stub 声明，0 逻辑/0 判据/0 断言改动）：

| 文件 | 行 | 增量 | 内容 |
|---|---|---|---|
| `tests/JammedVisualTests.cs` | 69 | +3/−0（2 行注释 + 1 行签名） | `private void ReapplyEnemyHealthMirror(int id, AIActor actor) { }` |
| `tests/BossChildrenCoverageTests.cs` | 6 | +2/−0（1 行注释 + 1 行类型） | `public sealed class AdvancedDraGunIntroDoer { }` |

修前/修后对照（同一 detached gate，`32ed5e5` 干净树）：

| 阶段 | jammed 门 | boss-child 门 |
|---|---|---|
| pristine base | 1 条 error CS（上列） | 1 条 error CS（上列） |
| + 本票 2 src 文件 | **逐字相同、仍各 1 条** | **逐字相同、仍各 1 条** |
| + 2 stub（修后） | **0 条 error CS；`PASS 29 actual-source checks`；result passed=true / exitCode=0** | **0 条 error CS；`BOSS_CHILD_COVERAGE PASS checks=14` + 7 个 `MUTATION-REJECTED`** |

- 说明：`test_boss_child_coverage.ps1` 修后内容 PASS，但脚本收尾仍返回上一个预期失败 mutant 的 `$LASTEXITCODE=1`（脚本既有写法，非断言失败；内容判据为 `BOSS_CHILD_COVERAGE PASS` + 7 个 MUTATION-REJECTED）。
- 另两个既有门状态（不在本票修复范围）：`test_boss_presentation_fixture.ps1` 在 base 仍 FAIL 2 项（`unchanged-attack:BossFixtureKillBoss`/`ObserveClientFight`，pre-existing）；`test_boss_route_plan.ps1` = **19/19 PASS**（base 32ed5e5）。

**负控（证明是「真修」而不是掩盖）**：同一个 detached gate（候选 2 src 保留，仅 `git checkout -- tests/JammedVisualTests.cs tests/BossChildrenCoverageTests.cs` 撤回两个 stub，`git status --porcelain -- tests` 为 0）下，两门**必须重新红**：

| 阶段 | jammed 门 | boss-child 门 |
|---|---|---|
| A 带 stub | `PASS 29 actual-source checks`（passed=true / exitCode=0） | `BOSS_CHILD_COVERAGE PASS checks=14` + 7 个 `MUTATION-REJECTED` |
| B 删掉 stub（仅 tests 回 base） | `Jammed visual harness compilation failed.` | `Coverage compilation failed` |

B 的原始 error CS 行（stub 删除后逐字复现）：

- `Generated.cs(116,21): error CS0103: 当前上下文中不存在名称“ReapplyEnemyHealthMirror”`
- `Coverage.cs(15,39): error CS0246: 未能找到类型或命名空间名称“AdvancedDraGunIntroDoer”(是否缺少 using 指令或程序集引用?)`

红/绿唯一变量是这两个 stub 是否声明（src 候选在两阶段完全相同）⇒ baseline-red 修复成立。

## 13. 观察器离线自证（Lead 新硬规则）

本票的「黑化子精灵/独立部件」观察器离线合成自证（每字段最小用例 + 缺失即失败的负控）**本轮未做** ⇒ 显式记 `PENDING-NATIVE(observer-self-check-pending)`；若开窗前补做，需按 tests-only 另报 file list + 判据（当前无观察器文件，证据来自产品 `ETGM_JAMMED_PROBE=1` 诊断行与 #84 夹具收据）。

