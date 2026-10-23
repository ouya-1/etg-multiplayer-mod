# #308 低噪声测量台：预注册（v1，测量前冻结）

> 日期：2026-10-23 20:30（Asia/Shanghai）
> 状态：**preregistered** —— 本文件在任何本轮 native 运行之前写完；运行开始后判据不再改。
> 关联票：#308（主）、#306（候选 A/B 收益）、#307（<32px 命中机制）、#23（观测主线）。
> `productAcceptance=false`：本文件定义的是**测量方法**，不是产品收益验收。

## 1. 设计：同一二进制、同一场景、只切 arm

- **产品内运行时 arm 轮换**（`src/EtgMultiplayerPerfArms.cs`，默认关闭）：
  - `ETGM_PERF_ARMS=2`：两条 arm（0=基线，1=候选门控臂）；
  - `ETGM_PERF_ARM_SECONDS=14`：arm 段长 14 s，`armId = floor(Time.realtimeSinceStartup / 14) mod 2`；
  - `ETGM_PERF_ARM_ITEM=none|A|B`：none = 空对照（两臂代码完全一致）；A/B = 只在 armId=1 启用候选路径；
  - 帧表新增 `armId` 列，记录该帧产品实际使用的 arm（产品在插件 Update 帧首 tick 一次，一帧内所有消费者读同一值；探针读取同一字段）。
- **场景加压**（`tests/RealPlayProjectileApproach.cs`，复用既有逼近夹具，默认值不变）：
  - `ETGM_PROJECTILE_APPROACH_BULLETS=72`（原 24，3×）；
  - `ETGM_PROJECTILE_APPROACH_RADIUS_PX=200`（原 200）；
  - `ETGM_PROJECTILE_APPROACH_SPAWN_SECONDS=2`（原 2）；
  - `ETGM_PROJECTILE_APPROACH_ALT_SECONDS=7`：7 s on / 7 s off（周期 14 s = arm 段长；任一 14 s arm 段恰好含一个 7 s on + 一个 7 s off，两臂负载配平）；
  - `ETGM_PROJECTILE_APPROACH_SECONDS=0`：不设场景总时长，直到探针关闭；
  - `ETGM_PROJECTILE_APPROACH=1` 开启。
- **运行入口**（与 §19.50 proxscen 同口径，只换 env）：
  `tests/test_floor_progression_native.ps1 -ProductPath build/EtgMultiplayerMod.dll -Out build/lane-308/native-<id> -Floors 3 -Seconds 300 -CombatCapture -ProbeProfile Full`
- **窗口口径**：`ETGM_PHASE_TRACE=1`、`ETGM_PHASE_STRIDE=1`、`ETGM_PHASE_ROW_LIMIT=200000`；每窗两实例 A/B，只有 B（客机）写 phase-trace。
- **分析窗口**：从**首个同时满足 `scenarioActive=1` 与 `enemyProjectiles>0` 的帧**起（首个真正生成的波次），到窗口结束；排除 `loading=1`、`totalMs<0`、`armId<0` 的帧。启动/菜单/无弹段（尚未生成任何弹丸）不进入统计；此后 off 段的 0 弹帧仍是有效 B0 样本。

## 2. 分桶（按帧实际 `enemyProjectiles`，不按场景相位）

| 桶 | 定义 | 用途 |
|---|---|---|
| **B0** | `enemyProjectiles == 0` | 空载桶；候选路径在这些帧不应受影响 |
| **B61** | `enemyProjectiles >= 61` | 高载桶；本轮唯一可能改善 61+ 的 mod 侧路径 |
| 其余 | 1–60 弹 | 不进入主判据（探索性报告） |

## 3. 统计量

- **主指标**：帧 `modHookMs`（插件 Update 自身耗时，既有列）。
- **次指标**：`totalMs`、`longFrame` 率（仅报告）。
- **复制单元**：arm 段 = TSV 中 `armId` 连续相同的极大区间；段长（按 realSeconds）≥12 s 才计入。
- **段内**：该段在该桶内的帧 `modHookMs` 中位数。
- **臂级**：该臂所有合格段的段中位数的**中位数**（每臂每桶 ≥5 段）。
- **效应**：`Δ% = (median_arm1 − median_arm0) / median_arm0 × 100`。
- **附报**：对段做 10000 次 bootstrap 的 95% 百分位区间（只报告，不改变判据）。

## 4. 判据（运行后不改）

- **最小可检测效应（MDE）**：`|Δ modHookMs| = 5.0%`，B0 与 B61 各自适用。
- **噪声带**：`|Δ| < 5.0%`。
- **#308 空对照通过**（本票验收）：同一二进制、同一场景、只切 arm，**B0 与 B61 的 |Δ| 均 < 5.0%**，且每臂每桶 ≥5 段、≥300 帧、窗口内只出现 armId∈{0,1}。
- **#306 候选判定**：
  - B0 与 B61 都 `|Δ| < 5%` ⇒ `NOT_DETECTABLE(below-MDE)`（如实记录，不写“无效/已优化”）；
  - 任一桶 `|Δ| ≥ 5%` 且 bootstrap 95% 区间不含 0 ⇒ `OBSERVED(effect)`（附方向与幅度）；
  - `|Δ| ≥ 5%` 但区间含 0 ⇒ `INCONCLUSIVE`。
- **失败关闭**：列数 ≠ 47、armId 缺失、段数/帧数不足、出现 >2 个 arm 值、场景未生效（无 `scenarioActive=1` 帧）⇒ `UNCOVERED/NOT_EVALUATED`，不写“通过”。
- **禁止**：结果出来后更换桶边界、主指标、MDE、段长或统计量；任何新增分析标注 `exploratory`。

## 5. 运行矩阵（按序，单槽）

| # | 窗口 | item | env 补充 | 目的 |
|---|---|---|---|---|
| N0 | null-1 | none | 加压场景 | #308 空对照第一次 |
| N1 | null-2 | none | 加压场景 | #308 空对照复现 |
| CA | cand-A | A | 加压场景 | 候选 A（PlayerMeshes 每弹 sprite 枚举复用 List） |
| CB | cand-B | B | 加压场景 | 候选 B（快照包按 count 复用精确长度缓冲 + 12B remove scratch） |
| H | hit | none | `ETGM_HIT_TRACE=1`、`RADIUS_PX=20`、`ALT_SECONDS=7`（20px 与 200px 交替？见 §6） | #307 命中机制 |

每窗记录：产品 SHA256、probe SHA256、runner SHA256、窗口起止、childExit、case-result、phase-trace.tsv、status JSON、captureEnv。
**顺序硬性**：N0/N1 通过后才用该台评估 CA/CB；否则 #306 只能记 `UNCOVERED(bench-not-qualified)`。

## 6. #307 命中插桩与判据（H 窗）

三/四类**每帧计数器**（探针侧 Harmony 钩子，默认关闭，`ETGM_HIT_TRACE=1`；不进字符串）：

| 列 | 钩子 | 语义 |
|---|---|---|
| `hitDamageCalls` | `Projectile.HandleDamage` prefix，`player != null` | 客机侧命中结算调用数 |
| `hitEnemyDieInAir` | `Projectile.DieInAir` prefix，Owner 为 AIActor | 敌弹空中消失数 |
| `hitEnemyDieInAirNear64` | 同上，事件时刻距本地玩家 ≤64 px | 近距消失（被碰撞/命中吃掉） |
| `hitPostEvents` | `AkSoundEngine.PostEvent(string,GameObject)` 与 `(uint,GameObject)` prefix | 本帧 Wwise PostEvent 数（命中音效代理） |

H 窗场景：`RADIUS_PX=20`（贴脸正样本波）与 200px（远距对照）按 7 s 交替；`BULLETS=72`，每 2 s 一波。
**唯一要回答的问题**：`<32px` 的 +7–10 ms 是否与命中事件同帧？
分析（只报相关、不写因果）：
- 近距帧集：`within64>0` 且 `nearestEnemyProjDistPx>=0` 且 `<32`；
- 按“本帧 `hitDamageCalls+hitEnemyDieInAir+hitPostEvents > 0`”分“有命中事件 / 无命中事件”两组，比较 `totalMs` 中位数、`modHookMs` 中位数、长帧率；
- 另报 radius=20 正样本 burst 帧（同帧多个命中事件）的 `totalMs` 分布；
- 若机制在引擎侧，记录机制并保持票 open；**不修行为、不写“已修复”**。

## 7. 边界

- `productAcceptance=false`；测量台是方法学产出，不等于产品收益。
- 不重测 §19.41–§19.52 已结论项；不把本轮观测写成因果。
- 所有窗口跑测记录保留（用户指令：冻结保留、停止清理）；仅清理本轮临时脚本/解析中间物，不删原始窗。
