# 组 3（快照上提共享夹具）验收计划 · plan

关联：`#78`（组 3 载体）、`#80`（Gull 首窗暴露的缺口）、`#77`（BK 快照纪律来源）、`#328`（默认分母/必传参坑，atlas）。

## 允许路径（超出即不签）
仅允许：`tests/**`、`tests/fixtures/**`、`docs/current/**`。**`-- src` 必须为 0 个文件**（产品零改动；`#77-a2` 的 `src` 改动与本批互不阻塞）。

## 改动清单（3 文件）
1. `tests/RealPlayBossPresentationFixture.cs` —— 共享夹具新增单一发布者 `BossFixturePublishSnapshot`、相位尾锚点、final 幂等闸、`try/finally` 收尾、`done`/`evidence` 四字段、纯逻辑切片 `BossFixtureSnapshotGate`。
2. `tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs` —— 仅把 2 行自发日志（`BK-SNAPSHOT`、`BK-OBSERVER finalized`）改为调用共享发布者并同步计数器；**5 条 attach 行原样保留**。
3. `tests/test_boss_snapshot_publication.ps1` —— 新离线门（正控 + 3 变异体负控）。

## 验收条件（可判）
- 新门：**`SNAPSHOT-GATE-PASS checks=21 failed=[] neg=4 (positive=17 + mutation-driven=4)`** —— 门输出自带构成：positive 17（顶层 13 个 `Check` 调用点的实际执行次数，含 `Test-SnapshotShape` 的 7 个布尔与 `if ($gateStart -ge 0)` 内 5 条）+ mutation-driven 4（每个变异 1 条）；负控 = `phase-publish-removed`/`final-publish-removed`/`third-publish-site`/`order-broken`。
- **三条顺序判据**：`done` 前有 `final=true` 的 `SNAPSHOT`；`done` 含 `observerFinalized=1`；`teardown=ran`（`skipped:*` 必带原因）。
- 缺口汇总：**4×`UNCOVERED` + 1×`UNMEASURED`**。
- **等式替代检查 ①**：`BK-SNAPSHOT` 与 `SNAPSHOT` 由同一 `line` 变量加前缀生成 ⇒ 逐字段相等是结构性成立。
- **等式替代检查 ②**：`BossFixturePublishSnapshot(` 调用点集合 **恰为 {相位尾, teardown}**，且 `BossFixtureLastSnapshotPhase` **真实写入点恰好 1 处**（`= phase;`）——「唯一写者」替代「字面量计数」。
- `check-fixture-conformance.ps1 -ExpectedSources 134` 9 行 PASS；`check-fixture-launcher-binding.ps1` PASS；3 代表夹具 `-CompileOnly` 全绿。
- `-- src` = 0；驱动 0 改动（BK 的 2 行委派除外）。

## 覆盖缺口（随包声明，不得静默）
- `UNCOVERED(compileonly:6-of-9-fixtures)`：未跑 advanced-dragun/ammoconda/beholster/dragun/gorgun/highpriest（3 个代表覆盖最小/最复杂/`target>1`）。
- `UNCOVERED(native:9-fixture-not-run)`：无原生窗；native 判据 = 同窗 ≥2 个不同 `reason=` 的 `SNAPSHOT` 行 + R32 三条顺序判据。
- `UNCOVERED(teardown:yield-boundary-exception)`：`yield` 之间抛异常 ⇒ finally 仍发 final，但 `teardown` 记 `ran`；需产品侧 `Application.logMessageReceived`。
- `UNCOVERED(window-lifetime-below-budget)`：本批只解决「收尾能发出来」，不解决「观察时长够长」；`windowFull` 类判据仍可能 MISSING。
- `UNMEASURED(bk-baseline)`：`tests/test_boss_presentation_fixture.ps1` 输出 stub JSON（`status/checks/failures` 全 null），留证 `build/bk-gate.json`；下批修脚本，不用字面 27 替代。

## 调用前提（写进收据，不只写报文）
- `check-fixture-conformance.ps1` **必须传 `-ExpectedSources 134`**（默认 133 是 epoch48 陈旧分母；否则 9 行 `compile FAIL` 而 log 实为 `COMPILE_OK`）。见 `#328`。
- 逐夹具 `-CompileOnly` **必须传 `-RoutePlan <fixture>/route.json`**（否则 `tests/ProbeBossRoutePlan.ps1:269` 抛 `INVALID(route-plan-missing)`）。
- 本批以 `COMPILE_ONLY_FIXTURE_STATE` + `COMPILE_ONLY_FIXTURE_INCLUDED` 显式替代 `fixturesInSet=` 字面（语义：该夹具在源集内且已编译）。

## 台账更正（R32 未被废）
**被撤回的是「窗存活 ≥ 240 s」这个具体数值**（窗口长短由夹具流程决定）；**R32 的「存活 > 被观测对象的 budget」仍然适用于 `windowFull` 一类判据**。两件事分开记：**「收尾是否跑了」由三条顺序判据承担；「观察够不够长」仍由 R32 判据承担**，不得写成「R32 已撤回」。

## 短窗预期（`#80` 重开前写死）
**`SNAPSHOT` 行在短窗下仍会随 `done` 发出**：`#80` 的 Gull 窗约 101 s < budget 240 s，`final=true` 的 `SNAPSHOT` 与 `OBSERVER-FINAL` 由迭代器 `finally` 在收尾时同步发出，**不依赖窗口跑满**；因此重开 `#80` 时，**验收要看的不是 `windowFull`，而是「`done` 之前有 `final=true` 的 `SNAPSHOT`、`done` 含 `observerFinalized=1`、`teardown=ran`」这三条**（R32 的「存活 > budget」仍只管 `windowFull`，两者分开）。

## 读数口径注记（`TOUCHED_IN_SOURCE_SET` 与两个 budget）
- **`COMPILE_ONLY_TOUCHED_IN_SOURCE_SET` 三态**（`tests/run_real_play_probe.ps1:573` 赋值、`:122` 可接受集）：`no-touched-cs` = 无未提交改动（**空真，clean 树上应记 `n/a`，不得记 `True`**）；`True` = 有改动且全在源集内（**仅在 `dirty>0` 时构成证据**）；`False` = 有改动但不在源集（**范围证明失败**）。
- **逐夹具 observation budget（`fixture.json` 为权威；驱动里的 `observationSeconds = Nf` 是同值字面量，路径均从仓库根可解析）**：

| 夹具 | budget (s) | `fixture.json` 出处 | 驱动字面量出处 |
| --- | --- | --- | --- |
| advanced-dragun | 180 | `tests/fixtures/boss-presentation-advanced-dragun-room/fixture.json:14` | `tests/fixtures/boss-presentation-advanced-dragun-room/RealPlayBossPresentationAdvancedDragun.cs:59` |
| ammoconda | 240 | `tests/fixtures/boss-presentation-ammoconda-room/fixture.json:15` | `tests/fixtures/boss-presentation-ammoconda-room/RealPlayBossPresentationBashellisk.cs:24` |
| beholster | 120 | `tests/fixtures/boss-presentation-beholster-room/fixture.json:25` | `tests/fixtures/boss-presentation-beholster-room/RealPlayBossPresentationBeholster.cs:22` |
| bulletking | 120 | `tests/fixtures/boss-presentation-bulletking-room/fixture.json:15` | `tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs:212` |
| dragun | 180 | `tests/fixtures/boss-presentation-dragun-room/fixture.json:15` | `tests/fixtures/boss-presentation-dragun-room/RealPlayBossPresentationDragun.cs:23` |
| gorgun | 120 | `tests/fixtures/boss-presentation-gorgun-room/fixture.json:12` | `tests/fixtures/boss-presentation-gorgun-room/RealPlayBossPresentationGorgun.cs:16` |
| gull | 240 | `tests/fixtures/boss-presentation-gull-room/fixture.json:21` | `tests/fixtures/boss-presentation-gull-room/RealPlayBossPresentationGatlingGull.cs:535` |
| highpriest | 120 | `tests/fixtures/boss-presentation-highpriest-room/fixture.json:15` | `tests/fixtures/boss-presentation-highpriest-room/RealPlayBossPresentationHighPriest.cs:40` |
| treadnaught | 240 | `tests/fixtures/boss-presentation-treadnaught-room/fixture.json:14` | `tests/fixtures/boss-presentation-treadnaught-room/RealPlayBossPresentationTreadnaught.cs:92` |

- **本表由脚本生成，不手抄**（`for d in advanced-dragun ammoconda beholster bulletking dragun gorgun gull highpriest treadnaught; do` → `fixture.json` 取 `"observationSeconds"` 值 + 行号、驱动里取 `observationSeconds = Nf` 值 + 行号 → 逐行打印；生成输出已贴在送签报文里）。**上一版我手抄时 gorgun 写错（150 / `:19`），实测为 120 / `:16`** —— 这正是「手抄即风险」的实例。
- **一致性核对结论（脚本复算）**：9/9 夹具的驱动字面量与 `fixture.json` 同值（`advanced-dragun 180 · ammoconda 240 · beholster 120 · bulletking 120 · dragun 180 · gorgun 120 · gull 240 · highpriest 120 · treadnaught 240`）。
- **禁止互引**：实际分布为 **`240×3 / 180×2 / 120×4`（120 最多，不是 240）**；**`windowFull` 一律按本夹具自己的 budget 判**。**`#80` 的 101 s 窗 < gull 的 240 s**；**这个 240 与 Lead 撤回的「窗存活 ≥ 240 s」是两个不同的 240，不得混引**。
- **两条工具纪律（本批台账）**：①**以「找某值」的命中推断分布是循环测量**（`grep '= 240f'` 命中 3 个 ≠ 240 是多数值）；②**截断类错误只有两种手段能抓**——**白名单/词表**（如 `Test_CompileOnlyTouchedAcceptable` 的 `True`/`no-touched-cs`）或**引整行原文**；**没有白名单且只引值时，截断永远静默**（`no-touched-cs → no` 能被抓住纯属该 token 恰有白名单）。

## 边界
不动 `Apply`/阈值/状态串；`observation.status` 仍 `INCOMPLETE(read-only-sample-only)`；无原生窗；不合入、不重开 `#80`。
