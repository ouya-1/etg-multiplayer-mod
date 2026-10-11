# R6-A：统一工作预算与正确度量（首个 R6 增量）

日期：2026-09-14
候选：`r6-73c4c6dcf7c2`（产品 SHA256 `73C4C6DCF7C260CE3CC9E988375595241041A5B24421FBF55094A830457B64DE`，
协议 22 / recovery 3，build == deployed）
门禁：`R4_CONTRACT_FAILURES 0 cases=24`（`build/next-round/r4-contracts-20260914-084625-753`）

## 1. 目标（计划 §9.1/§9.2/§9.4 步骤 1-2）

R6 的目标不是「再加一个 while-timeout」，而是先让**度量正确**、再让预算是**一个**。本增量交付：

- 新增 `src/EtgMultiplayerWorkScheduler.cs`（`FrameWorkGovernor`，Unity-free，可离线驱动）：
  - 每帧一个 `frameId`；`Enter/Exit` 成对记录区间，**嵌套区间只计入一次 union**，
    并单独累计**独占**时间（`x=`），二者可离线断言「独占之和 == union」；
  - **单一预算**：`RemainingMsAt(now)` 由本帧已测量的 union 扣减（目标 4ms 短突发档），
    帧内任何东西都不能重置它，只有 `BeginFrame` 恢复；
  - `unknown = 真实帧间隔 − union` 被显式发布（不把未测量时间说成「mod 空闲」）；
  - 超出预算分两类：单一相位占 ≥75% 记为**可解释的单次原生超支**（`explained`），
    否则记**累积**（`over`）并记录最重相位；
  - `NoteDeferred`/`NoteUnschedulable`：装不进预算而推迟的可重试工作、以及不可拆分原生调用；
  - 九个相位份额常量（receive/admission/control/business/create/state/mesh/index/retirement/other）
    与每相位 union/独占/帧内峰值/超份额帧数。
- `Mod.Update` 只开一次帧（`BeginFrame`）并在真实阶段边界 `Enter/Exit`：receive、control、
  state、business、mesh、index、retirement、other；`EndFrame(now, realFrameMs)` 在
  `ProfileFrame` 之前，`ReportLine()` 与帧分布同一行打印。
- **真实消费者**：`HandleTemplateCatalogRequest` 的整表发送改为在共享预算下进行——每帧至少发
  1 片（不可分割的一步），其余由**每 peer 续传游标**在下次请求时继续；推迟记
  `catalogSendDeferred` 与 `NoteDeferred`；表送完清除游标（`ClearCatalogSendCursors` 随
  `ClearProjectileState` 一起清）。客户端在表不完整时会重请求（0.25s 节流），因此不会饥饿，
  也不会有一帧被整表发送打爆。
- **度量更名/修正**（§9.2）：`udp.Available` 一律标为 **`kernelPendingBytes`**（内核接收缓冲字节，
  不再是笼统的 queueDepth）；CPU 标签改为 **`processCpuMs`**；**真实加载区间**由原生
  `GameManager.IsLoadingLevel` 的翻转标记（`loadBeginFrame`/`loadEndFrame`/`loadPhases`/`loadSpanMs`），
  不用长帧阈值反推；帧内 phase 并集/独占取代简单相加。

## 2. 离线用例 R6-P01a（含旧语义反例）

`tests/R4GoopContractTests.cs` 新增 `R6-P01a`，用**显式毫秒时间戳**驱动 governor，断言：

- 帧 1（receive 1.0ms + 嵌套 business 1.5ms/mesh 1.0ms）：`union=2.5`、**独占之和=2.5**、
  区间和 3.5 > union（说明确有嵌套被去重）、`unknown=14.2`、静默帧不超预算、
  `mesh` 相位帧内峰值 1.0ms 且超份额帧数 1、帧内中途余额 1.5ms（预算被扣一次）；
- 帧 2（单个 5ms 原生步骤）：`burst=1 explained=1 over=0`（可解释的单次超支）；
- 帧 3（两个 2.5ms 相位）：`over=1` 且记录最重相位（累积），`deferred=1`；
- 帧 4/5：帧内余额单调递减到 0，只有 `BeginFrame` 恢复为 4.0（**旧语义的每 Tick 重置被否证**）。

旧语义反例 `tests/R6LegacyBudgetReference.cs`：同一 trace 上简单相加得 3.5ms（双计嵌套），
且「永远不可能判定累积」（`ReportsAccumulation()==false`）、预算每 Tick 重置。用例双跑要求
`legacyCounterexample=true && newImplementation=true`，门禁输出：
`R6-P01a ... legacyCounterexample=True newImplementation=True PASS union=2.5 exclusiveSum=2.5 nestedSum=3.5 unknown=10.8 budgetMidway=1.5 burst=3 explained=1 over=2 rearmable=4 legacySum=3.5`。

## 3. 实机证据

### 3.1 目录发送预算（T03-02，四端）

`build/four-player/r6-t0302e`：`infra=PASS product=PASS`（A 15/0、B 22/0、C 23/0、D 23/0）。
夹具用产品自己的 `BuildCatalogRequest` 构造请求并经产品 `SendWorldPacket`（WrapWorldPacket +
SendTo）定向发给 host，host 真实走预算发送循环：`catalog-transfer A chunksSent=1 deferred=0
cursors=0`，三个客户端 `cursors=0`（无悬挂续传游标）；同 run 内 R5-P02 容量压力
（`resources=512 evicted=2 liveKey=resident=True`）、E03 id 耗尽（`refusals=1 counter=65536`）、
E01/E02 退役视觉全部继续通过。**夹具修正（诚实记录）**：① 请求最初用裸 `SendTo` 发（被接收端
信封检查丢弃）→ 改用产品 `SendWorldPacket`；② `ProtocolRevision` 是 const，用实例标志查找会
返回 null 并以异常打死整个 case → 改静态标志 + try/catch 断言化（attempts `r6-t0302`/`b`/`c`/`d` 保留）；
③ `ClearProjectileState` 的「引用归零」断言原先在 `yield return null` 之后读，被 host 正常的
再投递（R5 pending/模板恢复）打脸 → 改为**在 clear 当帧读**，下一帧的再投递只作
`capacity-reengage` 观测不作断言。

### 3.2 四端 soak（120s，`20260914-085314-948`）

`FOUR-PLAYER-PASS`；A 27/27、B 24/24、C 25/25、D 25/25；既有发布门槛（每端 mod 引起长帧为零、
5220 发队友弹壳本地抛壳）保持通过。每端 PERF 行携带 FRAMEBUDGET：

| 端 | FRAMEBUDGET（节选） |
| --- | --- |
| A | `frames=6761 over=0 burst=0 explained=0 deferred=0 unschedulable=0 unionMax=0.08 unknownMax=1348.30 receiveUnion=2.93/x=2.93/max=0.08 control=0.27 business=0.68 state=0.62 mesh=0.03 index=0.33 other=0.36` |
| B | `frames=6327 over=0 … unionMax=0.32 unknownMax=1672.59 receiveUnion=3.07/x=2.94 controlUnion=2.22` |
| C | `frames=12500 over=0 … unionMax=0.32 unknownMax=1687.77 receiveUnion=3.41/x=3.29 controlUnion=2.30` |
| D | `frames=11048 over=0 … unionMax=0.46 unknownMax=1933.04 receiveUnion=3.38/x=3.25 controlUnion=2.45` |

真实加载区间：`PROFILE load end frame=1173 phases=1 spanMs=3298`（原生 flag 翻转标记，非阈值反推）。
`kernelPendingBytes`、`processCpuMs` 标签已在实机日志中生效。

## 4. 诚实边界

- 本增量只落地 §9.4 步骤 1-2 与 §9.2 的度量修正：**保留份额**（admission/control/create/state/
  retirement 的具体额度）只以常量与超份额计数呈现，尚未作为「申请-借用」机制强制；
  §9.3 的 WorkItem/容量表、§9.4 步骤 3-8（handler 轻量化、deficit credit、可拆步骤、
  spatial dirty、pooling）未做。
- 只有**一处**真实消费者受预算约束（目录整表发送）。其它路径仍是「先测量、不改行为」。
- `unknownMax` 在四端都在 1.3-1.9s 量级：这是真实地板加载帧（`loadFrames>0`），
  不是隐藏的 mod 工作；非加载长帧仍由既有门槛（每端 mod 长帧为零）把守。
- 目录续传游标路径的**推迟分支**在实机未被触发（表只有 1 片 → `deferred=0`）；该分支由
  代码路径 + 离线记账覆盖，未声称实机验证。
- 未覆盖：真实四机/公网、Steam、发行版、1200s soak、公共 G；R6-P02..P07（flood/基线/mesh
  并发、原生超支矩阵、旧新轨迹对比、池化、80/150ms 原失败场景）均待做。

## 5. 证据清单

- 门禁：`build/next-round/r4-contracts-20260914-084625-753`（`cases=24`，含 R6-P01a 行）
- 实机：`build/four-player/r6-t0302e`（目录预算 + 容量 + 扫描 ID + 退役视觉）、
  `build/four-player/20260914-085314-948`（120s soak，FRAMEBUDGET 四端）
- 失败尝试保留：`build/four-player/r6-t0302`、`r6-t0302b`、`r6-t0302c`、`r6-t0302d`
  （夹具缺陷序列：断言锚错、const 查找、裸 SendTo、当帧读取）
- 产品：`src/EtgMultiplayerWorkScheduler.cs`、`src/EtgMultiplayerMod.cs`（帧与相位）、
  `src/EtgMultiplayerWorld.cs`（预算内目录发送 + 游标）、`src/EtgMultiplayerProfiler.cs`
  （不变量与命名）、`src/EtgMultiplayerProjectiles.cs`（创建相位、游标清理）
- 夹具/引用：`tests/R6LegacyBudgetReference.cs`、`tests/R4GoopContractTests.cs`、
  `tests/TestDungeonMechanicCases.cs`、`tests/test_r4_contracts.ps1`
