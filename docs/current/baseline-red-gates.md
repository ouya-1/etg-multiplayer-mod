# 基线红门台账（baseline-red gates）

用途：记录“在干净 main 上曾经/仍然必红”的门，防止把红门当绿用。

**硬规则**：任何报告写「门 PASS」必须附 `gate-base=<commit>[; lane-local|main]`；写不出 gate-base 的 PASS 一律不可引用。新红门必须当场登记，不得攒批。

| 门名 | status | checks | gate-base=<commit>[; lane-local\|main] | 引入提交（谁把门弄红的） | 绿为 commit（谁修的） | 红期间是否被当过依据（票号+判据） | 现状 | 该门是否在真实路径上被跑过 | redKind |
|---|---|---|---|---|---|---|---|---|---|
| `tests/test_jammed_visual.ps1` | PASS | 29 | `2538fe0; main` | `1f8d6c4`（导入基线缺 `ReapplyEnemyHealthMirror` stub，CS0103） | `2538fe0`（#116） | #116 离线门；判据 `ReapplyEnemyHealthMirror` | 已修，干净 main e999d69 绿 | 否（离线门；干净 main 实跑） | pre-existing-red |
| `tests/test_boss_child_coverage.ps1` | PASS | 14 | `2538fe0; main` | `1f8d6c4`（导入基线缺 `AdvancedDraGunIntroDoer` stub，CS0246） | `2538fe0`（#116） | #116 离线门；判据 `AdvancedDraGunIntroDoer` | 已修，干净 main e999d69 绿 | 否（离线门；干净 main 实跑） | pre-existing-red |
| `tests/fixtures/boss-presentation-ammoconda-room/static-gate.ps1` | PASS | 46（红时 44） | `291b383; main` | `55281f5`（hephaestus-86-a3 批1：共享 fixture 新增 `BossFixtureProvideFixtureHealth`/`InstanceFixtureHealth*`，ammoconda 离线 stub 未跟；红基线 `00b9b31`，唯一红项 `driver-compiles-offline`，4×CS0103） | `291b383`（#85，修复者不是引入者） | #85 M3b/M3c 前置；判据 `driver-compiles-offline` | 单例，已闭环 | 否（静态编译门；真实 go_precheck 从未在带 route 夹具上跑过） | introduced-then-fixed |
| `tests/test_pedestal.ps1 -Mutation None` | FAIL | 当前 FAIL（`environment-unavailable`：`CS1061 Vector3.IntXY`） | `c1da9138; main` | —（不是 `e48cd1c`；`PedestalTests.cs` scratch 字段已在 main `8614b8a9`） | — | 原因=环境不可用：本树无 `tests/Runtime.cs`，`src/` 只有 `transform.position.IntXY()` 调用点（`src/EtgMultiplayerPedestal.cs:353/375`），`decompiled/Runtime.cs` 也不存在；复现需 `decompiled/Runtime.cs` 带 `IntXY` 扩展 | 当前 FAIL，非产品缺陷；不开产品修复票 | 否（离线编译） | environment-unavailable |
| `tests/test_boss_presentation_fixture.ps1` | FAIL | 27（failures=2：`unchanged-attack:BossFixtureKillBoss`、`unchanged-attack:BossFixtureObserveClientFight`） | —（无锚点/无绿基线） | `c535c15`（#84 模板门） | — | #84/#85 夹具模板门；判据 `unchanged-attack` | `pre-existing-red`（干净 main e999d69 实测） | 否（离线门） | pre-existing-red |
| `tests/test_boss_intro_minimap.ps1` | FAIL（compile） | — | — | `1f8d6c4`（导入基线） | — | 未被已提交收据引用 | `pre-existing-red`（干净 main，CS0103 `clientMeduziIntroStarted`/`LogBoth`/`Time`/`enemyStates`） | 否（离线编译） | pre-existing-red |
| `tests/test_boss_children_retirement.ps1` | FAIL（compile） | — | — | `1f8d6c4`（导入基线） | — | 未被已提交收据引用 | `pre-existing-red`（干净 main，CS0246 `AdvancedDraGunDeathController` + `phantomMaterial`） | 否（离线编译） | pre-existing-red |
| `tests/test_boss_statue_identity.ps1` | FAIL（extraction） | baseline 35 / failures=0，随后 extraction mismatch | — | `1f8d6c4`（导入基线） | — | 未被已提交收据引用 | `pre-existing-red`（干净 main，`FindMeduziCrawl` 提取失配） | 否（离线提取） | pre-existing-red |
| `tests/test_boss_route_plan.ps1` | PASS | 19 | `e999d69; main` | — | — | — | 绿，扫描时刻 2026-10-25T05:24+08:00 | 否（离线门） | green |
| `tests/test_probe_window_layout.ps1` | PASS | 58 | `e999d69; main` | — | — | — | 绿，扫描时刻 2026-10-25T05:24+08:00 | 否（离线门） | green |
| `tests/test_analysis_missing_fields.ps1` | PASS | 4 | `e999d69; main` | — | — | — | 绿，扫描时刻 2026-10-25T05:24+08:00 | 否（离线门） | green |
| `tests/test_boss_children_wire.ps1` | PASS | 668 | `e999d69; main` | — | — | — | 绿，扫描时刻 2026-10-25T05:24+08:00 | 否（离线门） | green |
| `tests/test_boss_parts_wire.ps1` | PASS | 68 | `e999d69; main` | — | — | — | 绿，扫描时刻 2026-10-25T05:24+08:00 | 否（离线门） | green |
| `tests/test_boss_death_diagnostics.ps1` | PASS | 9 | `e999d69; main` | — | — | — | 绿，扫描时刻 2026-10-25T05:24+08:00 | 否（离线门） | green |
| `tests/fixtures/boss-presentation-gull-room/static-gate.ps1` | FAIL → PASS | — | `6edfdf59; main` | `628f0520`（epoch44；#80 本轮引入） | `6edfdf59`（epoch45；#80 修复） | `STALE-GATE(static-gate@628f0520)` | fixed | 是（#80 真实路径 static-gate） | introduced-then-fixed |
| `tests/check-fixture-launcher-binding.ps1` | PASS | 60 | `7208ddb; lane-local` | `0a486bb`（#320 preflight/argv 缺 `RoutePlan`） | `7208ddb`（#320） | #320 自查；`ARGV_FLAG_SET_EQ_EXPECTED`（param 集合，`HostSaveDirectory` 为显式不转发例外）+ `ARGV_FLAGS_DECLARED_IN_PARAM` + `PREFLIGHT_HAS_ROUTE_PLAN` | lane-local fixed | 是（9 个 fixture 静态+compile-preflight；`launchRequested=false`） | gate-new |
| `tests/check-fixture-conformance.ps1` | PASS | 45（9×5；assertions 63） | `7208ddb; lane-local` | `300d080`（#320 夹具形状/route/save 分散） | `7208ddb`（#320） | #320 九行表；判据 compile/precheck/launch/keyset/argv；`freshHost` 列（gull=true，其余=false）；`-ExpectedSources 133` | lane-local fixed | 是（9 行全 PASS，compile-preflight；`launchRequested=false`） | gate-new |
| `go_precheck`（带 route wrapper） | PASS | — | `epoch45+; main` | — | — | #320 起真跑 | green | 是（epoch 45+ 起） | green |
| `Assert-ProbeLaunchMode`（三 true） | PASS | — | `epoch45+; main` | — | — | #320 起真跑 | green | 是（epoch 45+ 起） | green |
| `BossFixtureObserveClientIntro`（P0 客机入场量具） | UNCOVERED | — | — | — | — | — | 判据=客机入场复刻五字段（`x70FlagsRaw`/`clientIntroSprites`/`clientPhases`/`clientBossIntroFrames`/…）；原因=旧调用点未接线；预期=#317 修通后由 GO-80h 复验 | 是（离线 wiring 门正控+负控） | pre-existing-red |


**第 9 列口径**：`是` = 门在真实 wrapper/runner 入口实际执行过（compile-preflight 或 native launch）；`否` = 只做离线/静态检查。`go_precheck` 带 route 的夹具此前没有真跑，故本列把 static-gate 等标 `否`。

**第 10 列 `redKind`**：`introduced-then-fixed` = 红由本轮/近期提交引入且已修复（gull static-gate 628f0520→6edfdf59；ammoconda static-gate 55281f5→291b383；pedestal 旧行不再使用）；`pre-existing-red` = 导入即红；`green` = 无红窗；`gate-new` = 本轮新增门；**`stale-baseline` = 门断言/基线过时，产品行为未变（新类别必须在此定义；本轮 highpriest static-gate）**；**`environment-unavailable` = 本树缺 decompiled 垫片/外部依赖，结果不可复现，不是产品红（test_pedestal 的 `IntXY`）**。`STALE-GATE(static-gate@628f0520)` 表示在红 commit 上产出的读数不可当 green。

- **conformance 列口径**：`launch` 是 `Assert-ProbeLaunchMode` 的 predicate self-test（字面 three-true）× 夹具 `SaveProtectionWaived=$true`，不是原生 launch 证据；`compile` 已从硬编码 133 改为 `COMPILE_ONLY_SOURCES=\d+` + `-ExpectedSources 133` 参数比对。
- **#320 负控原始行**：`beholster PASS PASS FAIL PASS PASS`，`EXIT=1`（临时改回旧 `SaveProtectionWaived = ($config.route.saveAdvance -eq $true)`）；证据文本也写入 PREREG §23。
- **FreshHost 期望**：`gull=true`；template/gorgun/ammoconda/beholster/bulletking/dragun/highpriest/treadnaught=`false`；conformance 表直接打印 `freshHost`，`FRESH_HOST_DECLARED` + `FRESH_HOST_EXPECTED` 双断言。
- **compile 源数**：九行均期望 `133`；`-ExpectedSources 133` 显式传入，门内用 `COMPILE_ONLY_SOURCES=(\d+)` 解析后比对。

- **干净 main b89bcddd 复扫（2026-10-25T06:25）**：`test_boss_presentation_fixture` FAIL/27、`test_boss_intro_minimap` compile FAIL、`test_boss_children_retirement` compile FAIL、`test_boss_statue_identity` extraction FAIL、`test_pedestal` main FAIL；**更正：当前 pedestal FAIL 是 environment-unavailable（decompiled 垫片缺 `Vector3.IntXY`），不是 scratch 字段，不归因 lane `e48cd1c`**。无新增红门。

**根因是类，不是个例**：门断言里嵌了实现文本的长字面片段 ⇒ 改实现必然弄红门。修法三条：(a) 同批改断言（#80 本轮做到）(b) 断言窄且失败消息指向文件（本轮做到）(c) 能结构化的别用长字面量——`wrapper-argv-matches-param` 应解析两侧再比集合/顺序，而不是断 130 字符整串；重排/换引号不应误伤。

## 扫描范围与不可引用项

- 干净 worktree 固定在 `e999d69`（main）；游戏程序集/`decompiled/` 只作本地只读依赖，不改源码。
- `tests/test_*.ps1` 共 476 个；本轮对 28 个 `test_boss_*.ps1` 做无参数离线实跑，13 个 native/参数门标记为 `skipped-native-or-args`，不当作绿或红。
- minos 的 `compile-gate-harness-api.cs.txt` 全仓静态扫描：仅 ammoconda（调用 1/声明 1，已修）、highpriest（0/0）、treadnaught（0/0）三处夹具；没有第二处 stub 漂移。
- 直接因缺少本地 `decompiled/` 或 `build/EtG_Data` 布局而失败的门（如 `test_boss_bars.ps1`、`test_boss_walls.ps1`、若干 `*_native_il.ps1`、`test_boss_pin_offline.ps1` 在该 worktree 深度下）标记为 `environment-unavailable`，不写入红门结论；不能在缺环境时声称绿。
- **未全量执行全部 476 个门**。本表只登记本轮实跑/静态确认的红门和绿锚点；未扫描的门不得引用为 PASS。

## 发现即登记

1. 任何门变红，当场在本表加一行；先写 `pre-existing-red` 或 `gate-base:<commit>`，再继续其他工作。
2. 任何 PASS 报告必须附 `gate-base=<commit>[; lane-local|main]`；lane-local 绿不等于 main 绿。
3. 红期间读数不得作为验收依据；修复后必须写红 commit、修复 commit 和修复者。

## 门脚本规范（Lead 全 lane 强制）

1. **token 名精确描述断言范围**：只覆盖某方法/某分支的 token 必须带范围，例如 `STATIC_RETIRE_NO_CATCH`，不能写成 `STATIC_NO_CATCH`；数量型写 `STATIC_STAGES=0,1,2,3,4,5,6`，不能写 `1..6`。
2. **每个布尔 token 必须有负控**：把被断言对象改坏后 token 必须为假；做不到变假的 token 不得进入 PASS 条件；只报告不判定的 `acceptIntact` 式 token 不算断言。
3. **数量型 token 两边都有读数**：如文件级 `catch=2` 必须列具体行号（`:180`/`:267`）；`methods=4`/`files=4` 必须能对上清单。
4. **token 必须绑定 `throw`/非零退出**，并与断言一一映射；结果 JSON 必须给 `assertions=[{token,kind,expect,source}]`，不能只有日志文本。
5. **改名样板**（#85 已在其夹具执行）：`observer-default-incomplete → OBSERVER_FILE_NO_AUTO_PASS`、`wrapper-binds-fixture-floor → WRAPPER_RUN_PS1_BINDS_FIXTURE_FLOOR`、`driver-compiles-offline → DRIVER_SOURCES_COMPILE_CSC`、`observer-selfcheck → SELFCHECK_SCRIPT_EXIT0_STATUS_PASS`、`harness-api:<name> → HARNESS_API:<name>`。
6. **legacy token 名仍存在于 `gull`/`highpriest` 的 `static-gate.ps1`（如 `wrapper-binds-room-name`），待模板统一；本 lane 不跨写域修改。**
7. **compile-only 预检必须与真实启动同带路线的 `RoutePlan`**：`ProbeBossRoutePlan.ps1:236-238` 在 `route.steps.Count > 1` 且无 `-RoutePlan` 时，会在建 `-Out` 前抛 `INVALID(route-plan-missing)`；模板及 beholster/bulletking/dragun/gorgun 五个 wrapper 已修。负控：省略 `-RoutePlan` ⇒ exit 1 且 `OUT_EXISTS=0`；正控：四个夹具及模板生成夹具均 `COMPILE_OK_NOT_LAUNCHED`。

## 判据变更登记（非红门，但改变历史读数的判据口径）

- **判据**：`tests/fixtures/boss-presentation-gull-room/run.ps1` 的 `$presentation`（原为 `@(receipts | ? { $_.observation.status -eq 'PASS' }).Count -eq 2`）。
  - `gate-base=a5db317b; lane-local`（#80 收尾批 6 文件之一，PREREG §11.11-A1）
  - **旧判据不可达**：观察器按设计恒写 `INCOMPLETE(read-only-sample-only)`（驱动 `RealPlayBossPresentationGatlingGull.cs:442`），故 `$presentation` 在任何窗口都不可能为真 ⇒ 历史 gull `$presentation=false` / `wrapperResult=INCOMPLETE(native-transport-or-runner)` 属**判据伪红**，不是产品失败。
  - **新判据**：两端 `observation.observedSeconds > 0` 且 `N1..N5` 非空、且不以 `unobserved(phase-absent:` / `unobserved(gauge-missing:` 开头（`Test-GullFieldObserved`）；`observation.status` 降级为记录字段。
  - 历史 FAIL 记录（GO-80d/e/f/g/h/j）引用时必须带此说明，禁止当产品缺陷引用。
  - **谁受影响**：①所有引用过 `$presentation` 的历史收据（GO-80d/e/f/g/h/j）；②任何把 `wrapperResult=INCOMPLETE(native-transport-or-runner)` 当产品失败的下游判断；③把 `presentation=false` 读成「客机没入场」的下游结论（应改看 `N1` 各字段与 `unobserved(gauge-missing:…)`）。
  - **离线正控（`static-gate.ps1`，`gate-base=a5db317b; lane-local`）**：`presentation-predicate-extractable`、`presentation-accepts-measured`、`presentation-rejects-phase-absent`、`presentation-rejects-gauge-missing` —— 谓词从 `run.ps1` 现场抽取后喂合成收据，两条「不得以…开头」各有一条会被拒的样例。

- **判据**：`N1 gaugeTarget=` / `replicaTable=` / `replicaTableHit=` / `replicaTableFields=`（#80 收尾批 §11.11-A6 的替身表量具，#316 接线后换口径）。
  - `gate-base=996fe34c; lane-local`（#316 PREREG §11.12）
  - **受影响读数**：GO-80g / GO-80h / GO-80i / GO-80j 的 `N1 gaugeTarget=` 与 `replicaTable=`。这些历史值 `replicaTable=-1` 一律是 **`MISSING(replicaTable)`（表不可达）**，**不得**读成「表空(0)」；`gaugeTarget=doer` 是**缺省值而非读数**。
  - **根因**：旧驱动 `GullReplicaIntroCount()` 反射的类型名 `EtgMultiplayerBosses` 在产品中不存在（229 个 partial 文件全是 `EtgMultiplayerPlugin`），且按 property 取 `Instance`，而它是 `src/EtgMultiplayerMod.cs:916` 的 public static field ⇒ 恒返回 `-1`。
  - **新三分档**：`MISSING`（不可达）/ `doer`（只有条目数）/ `replicaTable`（取到某 id 的 sprite 且 rendererEnabled 可读）；`replicaTable=0`（空表）与 `replicaTableHit=0`（有表无该 id）都**不得**升级。缺失三态（`-1`/`0`/`unobserved(...)`）互不替代。
  - **离线正控（`static-gate.ps1` + `observation-harness.cs.txt`，`gate-base=996fe34c; lane-local`）**：`gauge-target-missing` / `gauge-target-doer` / `gauge-target-replica-table` / `replica-table-fields-closed-enum` / `summary-window-full` / `driver-no-stale-type-name`（含负控）/ `product-block-*` / `presentation-accepts-replica-table` / `presentation-rejects-replica-fields-invalid` / `presentation-accepts-gauge-target-doer` / `presentation-rejects-gauge-target-missing`。

## 干净 main `c1da9138` 扫描（2026-10-25T07:48+08:00）

范围：ledger 既有门、`check-*`、全部 fixture `static/observation/transport/room-variant/compile gate`，以及新增 `test_boss_presentation_intro_wiring`。未逐个执行 471 个历史 `test_*.ps1`；含 `_native` 的门未启动游戏。本表已覆盖/替代 996fe34c 旧表。

| 门名 | 结果 | gate-base | 真实路径跑过 | 红因 |
|---|---|---|---|---|
| `tests/test_boss_presentation_fixture.ps1` | FAIL（27；unchanged-attack ×2） | `c1da9138; main` | 否（离线门） | pre-existing |
| `tests/test_boss_intro_minimap.ps1` | FAIL（compile） | `c1da9138; main` | 否（离线） | pre-existing |
| `tests/test_boss_children_retirement.ps1` | FAIL（compile） | `c1da9138; main` | 否（离线） | pre-existing |
| `tests/test_boss_statue_identity.ps1` | FAIL（extraction） | `c1da9138; main` | 否（离线） | pre-existing |
| `tests/test_pedestal.ps1 -Mutation None` | FAIL（environment-unavailable：decompiled 垫片缺 Vector3.IntXY） | `c1da9138; main` | 否（离线编译） | environment-unavailable |
| `tests/test_boss_route_plan.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/test_probe_window_layout.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/test_analysis_missing_fields.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/test_boss_children_wire.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/test_boss_parts_wire.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/test_boss_death_diagnostics.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/test_boss_pin_offline.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/test_boss_presentation_intro_wiring.ps1` | PASS（14） | `c1da9138; main` | 否（离线/编译） | green |
| `tests/check-fixture-launcher-binding.ps1` | PASS（60） | `c1da9138; main` | 否（静态） | green |
| `tests/check-fixture-conformance.ps1` | PASS（9×5；assertions 73，含 10 条 ROUTE_PLAN_SHAPE） | `c1da9138; main` | 是（9 个 fixture compile-preflight；launchRequested=false） | green |
| `tests/fixtures/boss-presentation-advanced-dragun-room/observation-gate.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/fixtures/boss-presentation-ammoconda-room/compile-gate.ps1` | PASS | `c1da9138; main` | 否（离线 compile） | green |
| `tests/fixtures/boss-presentation-ammoconda-room/static-gate.ps1` | PASS（47） | `c1da9138; main` | 否（静态） | green |
| `tests/fixtures/boss-presentation-gull-room/observation-gate.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/fixtures/boss-presentation-gull-room/room-variant-gate.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/fixtures/boss-presentation-gull-room/static-gate.ps1` | PASS（70） | `c1da9138; main` | 否（静态） | green |
| `tests/fixtures/boss-presentation-gull-room/transport-gate.ps1` | PASS | `c1da9138; main` | 否（离线） | green |
| `tests/fixtures/boss-presentation-highpriest-room/compile-gate.ps1` | PASS | `c1da9138; main` | 否（离线 compile） | green |
| `tests/fixtures/boss-presentation-highpriest-room/static-gate.ps1` | FAIL（clean main；35）→ **lane PASS/35** | `c1da9138; main`（lane fix 待合入） | 否（静态） | stale-baseline；引入提交 61587eab（#320），断言来自 39c964d0（#89）旧形态；lane 改为结构断言，full shape 由 conformance 73 条覆盖 |
| `tests/fixtures/boss-presentation-treadnaught-room/compile-gate.ps1` | PASS | `c1da9138; main` | 否（离线 compile） | green |
| `tests/fixtures/boss-presentation-treadnaught-room/static-gate.ps1` | PASS | `c1da9138; main` | 否（静态） | green |

- **新红（修正后）**：highpriest static-gate 的 `wrapper-binds-route-plan` 由 `61587eab`（#320）引入；断言来自 `39c964d0`（#89）旧形态。分类 `stale-baseline`（门断言过时，产品行为未变）。lane 已改为结构断言并重跑：**修前 FAIL/35**（`wrapper-binds-route-plan`）→ **修后 PASS/35**；10 个 wrapper 的三形态由共享 conformance 的 10 条 `ROUTE_PLAN_SHAPE_*` 统一校验，不是字面量对齐。待合入 main。
- pedestal 的 `CS1061 Vector3.IntXY` 是本地 decompiled 垫片缺扩展（`tests/Runtime.cs` 不在树、`src/` 只有调用点、`decompiled/Runtime.cs` 也不在树），归 `environment-unavailable`，不是产品红。
- **清理 BLOCKED**：`clean-main-c1da` 扫描 worktree（绝对路径 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\clean-main-c1da`）删除失败，`git worktree remove --force` 报 `Filename too long`；已 `git worktree prune`，目录残留约 **1.2 GB / 18 个顶层项**。残留仅在 `.claude/worktrees`，不在产品源码树，不阻塞已签口径；后续需用长路径工具清理。
- **批4 断言加固**：`ROUTE_PLAN_SHAPE` 的 A/B 现在同时要求 `elseif (Test-Path … route.json)` 回退；`$consistent` 对 A/B/C 三种形态统一生效（param 声明 ↔ `-Argv` 含 `-RoutePlan`）；advanced 改为 honor `-RoutePlan`（B 形态，显式优先、route.json 回退），不再声明后静默忽略。conformance 仍 **73 PASS**。
| tests/test_projectile_creation.ps1 | pre-existing-red -> fixed | gate-base=8c0812fc; main | redKind=pre-existing-red（引入 62a41bc7 wip#84 park，夹具末次 b3e5d890）-> 由 2accee80(lane #323) 加纯桩恢复可执行 | 否 | 桩只恢复可执行性，不代表 Meduzi 视觉链已实现 |
| tests/test_boss_fixture_elevator_gate.ps1 | gate-new | gate-base=f920142f; main | redKind=n/a（新增门）-> 由 7143d1c6(lane #92) 引入 ELEVATOR-FAILCLOSED-CHECKS checked=9（C3 逐字复现 INVALID(fixture:elevator-unavailable) 原串，C4 楼层前进不误报）| 是（离线门，真实路径待 GO-92 下一窗）| 该门只证明「电梯不可用必须 fail-closed 且错误码可读」，不证明电梯能到下一层 |
| tests/test_boss_fixture_elevator_diagnostics.ps1 | gate-new | gate-base=84630d56; main | redKind=n/a（新增诊断门）-> 由 3e411490(lane #92) 引入 ELEVATOR-DIAG-CHECKS checked=13（D3 为机械负控：不可读必须 unobserved 且不得出现 arrived=false）| 是（离线门，nativeUnityExecution=False）| 只观测电梯离场相位与回调挂载，不判定窗口失败原因 |
