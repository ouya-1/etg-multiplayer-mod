# R6-B：每帧创建配额与有界 deferral（Materialization）

日期：2026-09-14
候选：`r6-66cf28f67565`（产品 SHA256 `66CF28F67565…`，协议 22 / recovery 3，build == deployed）
门禁：`R4_CONTRACT_FAILURES 0 cases=25`（`build/next-round/r4-contracts-20260914-114649-309`）

## 1. 目标（计划 §9.3 “Materialization” 行 + §9.4 步骤 5）

R6-A 只让预算与度量正确，并只有一处消费者。本增量把**每帧创建配额**变成真实约束：
`WorkItem` 意义上的“创建”被记为每帧**每类**上限（初始值按计划：2 个敌人副本、8 个弹丸副本），
装不下时必须留在产品自己的 pending 通路里、**保留原始到达时间**，并在后续帧继续，而不是
在一帧里把整批做完或被截断。

## 2. 产品

- `FrameWorkGovernor` 新增：`CreateClassEnemy/CreateClassProjectile`、每类每帧配额
  (`CreateQuotaFor`)、`TryConsumeCreate`（无帧在内一律拒绝——帧外创建即旧语义的漏记）、
  `NoteCreateDeferred`、`CreateGranted/CreateDeferredItems/CreatePeakPerFrame`；
  峰值在 `EndFrame` 结算，帧内用量清零，下一帧恢复。
- 敌人副本：`HandleEnemySpawn` 在 `CanCreateEnemyDummies()` 之后检查配额；配额用尽则把该
  spawn 留在 `pendingEnemySpawns` 并**不重写** `pendingEnemySpawnAt`（旧的 drain 每帧重写到达
  时间，会把 R5 定义的 spawn→ready 指标洗掉——本次一并修正）；客户端 drain 循环改为不再
  预删队列项，由 `HandleEnemySpawn` 自己拥有出队（配额拒绝时不丢包、不重打时间戳）。
- 弹丸副本：客户端 pending 创建循环在配额用尽时 `break` 并记 deferral，state 保留原
  `receivedAt`，因此危险弹的 `spawnReceived→ready` 延迟包含真实的推迟时间。

## 3. 离线 R6-P01b（含旧语义反例）

`tests/R4GoopContractTests.cs` 新增 `R6-P01b`：

- 帧外创建一律被拒（旧语义允许未记账创建）；
- 一帧内敌人配额恰好 2、弹丸配额恰好 8，多余 20 次全部被记 deferral；
- `CreatePeakPerFrame == 配额`（帧内峰值不超过配额），下一帧恢复（不跨帧泄漏）；
- 旧语义反例 `R6LegacyBudgetReference.LegacyCreateLimit`（`int.MaxValue`，永不推迟、
  永远把整批在一帧内造完）。

门禁行：`R6-P01b … legacyCounterexample=True newImplementation=True PASS
enemyQuota=2 granted=2 deferred=20 peak=2 projectileQuota=8 projectilesGranted=8
outsideFrameRefused=True nextFrameFresh=True legacyLimit=2147483647`。

## 4. 实机证据

### 4.1 定向 burst（T03-02 新 `create-burst` 阶段，四端）

host 在**同一帧**用真实原生路径生成 10 个敌人；各客户端在窗口内以产品自己的 live 索引
（`enemyStates`）判定“可用”，并读取 governor 的真实计数。`build/four-player/r6-quota-t0302f`
四端 `infra=PASS product=PASS`：

| 端 | 证据 | 含义 |
| --- | --- | --- |
| A | `ids=10 live=10 granted=0 peak=0/2 burstLiveMs=0.8` | 权威端原生持有全部 10 个；权威不创建副本（granted=0 正确） |
| B | `ids=10 live=0 granted=0 peak=2/2 withheld=True` | 本 case 指定的“从未观测到 owner 定义”客户端：正确地一个副本都没有（作用域断言，与退役视觉阶段同一套规则） |
| C | `ids=10 live=10 burstLiveMs=43.0 peak=2/2` | 配额把 10 个副本摊到多帧，43ms 内全部可用 |
| D | `ids=10 live=10 **deferred=6** peak=2/2 burstLiveMs=0.2` | **配额实机拒绝并推迟了 6 次创建**，全部仍按时可用，帧内峰值恰为配额 |

### 4.2 自然战斗 soak（120s，`20260914-113606-914`）

`FOUR-PLAYER-PASS`（A 27/27、B 24/24、C 25/25、D 25/25，既有发布门槛保持）。governor 行：

| 端 | create 计数 |
| --- | --- |
| B/C/D | `createEnemy=81/defer=43/peak=2/quota=2 createProj=0/defer=0/peak=0` |
| A | `createEnemy=0/defer=0/peak=0` |

即自然敌人 churn 下每个客户端有 **43 次创建被配额推迟**、帧内峰值恒为 2，而 soak 的
“mod 引起长帧为零”与弹壳断言继续通过——推迟没有变成卡顿或丢副本。

## 5. 诚实边界与夹具修正记录

- **夹具缺陷（诚实记录，attempts `r6-quota-t0302`…`e` 全部保留）**：① 最初把“deferral ≥1”
  写成断言，但 host 自己的定义广播天然是分摊的，C 上 `deferred=0` 是合法结果 → 改为
  「峰值 ≤ 配额 + 全部按时可用 + 无 pending 残留」为断言、deferral 为观测（离线 R6-P01b
  才是确定性的约束证明）；② 忘了本 case 的 slot 1 是“定义被扣留”客户端，B 上 `live=0`
  是正确行为 → 按角色作用域断言；③ 想用产品 `enemySpawnToReadyMs` 的“值变化”当完成事件，
  但该字段是帧粒度（同帧完成的多个副本数值相同）→ 放弃该做法，改为夹具独立测量 drain 窗口
  （`burstLiveMs`）并保留“burst 不得恶化 case 级 ready 最坏值”这条产品口径断言。
- 配额数值（2/8）仍是计划给的**起点**：本增量只证明“生效且有界”，尚未按真实 B/2B 负载
  标定（计划 §9.4 步骤 2 明确要求测量后再定）。
- 未做：§9.3 其余类别（reliable business 的 deficit credit、bulk baseline credit、
  dirty mesh/goop 唯一化）、§9.4 步骤 3/4/6/7/8、R6-P02..P07；危险弹 `createProj` 配额在
  自然 soak 中未触发（`defer=0`），其实机约束只由离线 R6-P01b 覆盖。
- 未覆盖：真实四机/公网、Steam、发行版、1200s soak、公共 G。

## 6. 证据清单

- 门禁：`build/next-round/r4-contracts-20260914-114649-309`（`cases=25`，含 R6-P01a/P01b）
- 实机：`build/four-player/r6-quota-t0302f`（burst 四端）、`build/four-player/20260914-113606-914`
  （120s soak，`createEnemy=81/defer=43/peak=2`）
- 失败尝试：`build/four-player/r6-quota-t0302{,b,c,d,e}`、`r6-quota-compile{,2}`
- 产品：`src/EtgMultiplayerWorkScheduler.cs`、`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerProjectiles.cs`
- 夹具/引用：`tests/R4GoopContractTests.cs`、`tests/R6LegacyBudgetReference.cs`、
  `tests/TestDungeonMechanicCases.cs`

## 7. R6-D 补增量：弹丸配额实机取证 + 一处真实产品缺陷（候选 `r6-3f0f99400359`）

R6-B 的诚实边界写着「`createProj` 配额在自然 soak 中未触发（`defer=0`）」。为它补实机用例时
发现了**真实产品缺陷**：配额原先只接在 `TickProjectileSync` 的 pending 循环里，而**快照直通路径**
（`HandleProjectileSnapshot` → `CreateRemoteProjectile`）不经过该循环——夹具同帧发射 12 发真实子弹，
12 个副本全部当帧建成、`granted=0/deferred=0/peak=0`，配额完全没生效。

- **修复**：配额消费移到**唯一物化点** `CreateRemoteProjectile`（两条调用路径都会经过），拒绝时
  返回 false、由调用方保持 pending 与原 `receivedAt`；pending 循环里原先的重复消费点删除。
- **离线**：门禁 `cases=25`（R6-P01a/P01b）在新候选上全绿（`r4-contracts-20260914-121325-366`）。
- **实机 T03-02**（`build/four-player/r6-proj-t0302b`）：夹具单帧从真实 `bulletBank` 发射 12 发，
  四端 A 16/0、B 23/0、C 33/0、D 33/0 全绿；C `live=12 granted=12 deferred=6 peak=8/8 pending=0
  templateDrops=0`、D `deferred=4 peak=8/8`——**配额实机拒绝并推迟了 4~6 次创建**，12 个副本全部落地、
  无模板丢弃。
- **实机 soak**（`20260914-121333-532`，120s）：四端 `FOUR-PLAYER-PASS`，B/C/D
  `createEnemy=82/defer=43/peak=2/quota=2` 且 `createProj=366/defer=8~12/peak=8`——两个类别的配额
  在自然战斗里都真实生效（修复前 `createProj` 恒为 0，正是因为创建绕过了计数）。
- **诚实说明**：这是「测试驱动发现的真实缺陷」，也解释了 R6-B 当时 `createProj=0` 的真正原因；
  修复后 R6-B 的结论（敌人类别）不变，弹丸类别的实机约束从「仅离线」升级为「实机 + 离线」。
