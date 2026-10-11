# R6-P04：每类单项原生调用超预算——真实耗时留在帧数据里

日期：2026-09-14
候选：`r6-d865108e345f`（协议 23 / recovery 3，build == deployed）
门禁：`R4_CONTRACT_FAILURES 0 cases=27`（`build/next-round/r4-contracts-20260914-151001-822`）

## 1. 目标（计划 §9.4 步骤 5/7 + §9.6 R6-P04 行）

> `每类单项原生调用超预算` → `frame 数据包含真实超时，不转移到未统计协程`

R6-A 已经能把“整帧只有一项主导”的帧判成 `explained`（§9.2.2 的 single-item overrun），但
`FrameWorkGovernor.NoteUnschedulable()` **在产品里从未被调用**，也**没有任何按类**的单项耗时：
一个 27.61ms 的 blank 原生回放只出现在全局 `deferredMax/deferredWorst` 上，无法证明“每一类”
的超支调用都被记了真实耗时，更无法证明它没有被挪出计时区间。本增量补齐这条链路。

## 2. 产品改动

- `src/EtgMultiplayerProfiler.cs`
  - 新增**按类单项矩阵**（`PerfItemClass`：`samples/totalMs/maxMs/overBudget/unschedulable`，上限 32 类，
    溢出计入 `perfItemClassOverflow`），在 `PerfDeferredWork(ms, phase)` 里按该类的名字累计真实毫秒；
  - 单项耗时 **> `FrameWorkGovernor.BurstBudgetMs`(4ms)** 时：类内 `overBudget/unschedulable` 各 +1，
    并调用 `workGovernor.NoteUnschedulable()`——即“不可拆分的单项超支”现在真的会被标记，而不是消失；
  - `PerfReset` 清空矩阵；`PerfLine` 增加 `itemClasses=`/`items=`/`itemOver=`/`itemWorst=<class>@<ms>` 与
    `item.<class>=<samples>/<maxMs>/<over>` 逐类字段；
  - 只读访问器：`PerfItemClassCount`、`PerfItemClassSamples/MaxMs/OverBudget(name)`、
    `PerfItemWorstClassName`、`PerfItemClassOverBudgetTotal/SamplesTotal`、`PerfItemClassOverflow`。
- 计时归属不变：这些原生调用本来就在 `TickDeferredBlanks` / 环境回放等**被 Enter/Exit 包住**的相位里执行，
  所以它们的真实耗时同时进入该帧的 union 与上面按类的最坏值；本增量是让这条事实**可断言**，
  而不是把任何工作挪出计时区间。

## 3. 离线 R6-P04a（双跑，含旧语义反例）

`tests/R4GoopContractTests.cs` 新增 `R6-P04a`，对 6 个类别（business/create/state/mesh/retirement/other）
各跑一帧“整帧只有一项 6ms 原生调用”的轨迹，断言：该类 `PhaseMaxFrameMs == 6.0`（真实耗时被发布）、
该帧 `burst+1 / explained+1 / over+0`（是单项超支而非累积）、`LastUnionMs == 6.0`（没有被裁掉或挪走）、
`UnschedulableCount == 6`。旧语义反例 `R6LegacyBudgetReference.LegacyTimedRegion`：同一个 30ms 调用
`RunOutsideTimer(30.0)` 之后 `ReportedMs` 仍只有 1.0、`LegacyMarksUnschedulable()==false`——即
“帧看起来没超支、也没有任何东西被标记”。

```
R6-P04a … legacyCounterexample=True newImplementation=True PASS
classes=6 itemMs=6.0 phaseMaxPublished=True explainedFrames=True insideUnion=True
unschedulable=6 burst=6 explained=6 over=0 legacyReported=1.0
```

## 4. 实机四端（150s soak，`build/four-player/20260914-151415-039`，`FOUR-PLAYER-PASS`）

```
A  STUTTER-ITEMS classes=2 samples=259/259  over=60  unschedulable=60  worst=blank-host@22.53  frameWorkMax=85.28
B  STUTTER-ITEMS classes=2 samples=7137/7137 over=147 unschedulable=147 worst=env-replay@8.14   frameWorkMax=88.70
C  STUTTER-ITEMS classes=2 samples=7552/7552 over=146 unschedulable=146 worst=blank-replay@14.60 frameWorkMax=88.73
D  STUTTER-ITEMS classes=2 samples=4578/4578 over=147 unschedulable=147 worst=env-replay@5.96   frameWorkMax=61.07
```

四端逐条 `PRODUCT-PASS` 的断言：
- `every deferred native item is attributed to a class` 且 `the per-class matrix accounts for every
  deferred item`（矩阵样本数 **恰好等于** `perfDeferredSamples`，没有一项逃出按类统计）；
- `the over-budget items are exactly the ones marked unschedulable`（**矩阵 over == governor
  unschedulable**，两侧是同一批调用）；
- `the worst native item stays inside the frame's measured work`（最坏单项 ≤ 该端 `frameWorkMax`，
  即它确实在被计时的帧工作里，而不是被挪出去）；
- host 另有 `the host measured at least one over-budget native item`（60 项 `blank-host`，最坏 22.53ms）。

整体门槛同时是绿的：`FOUR-PLAYER-PASS`，四端 `RESULT` 全 `failures=0`，`netStalls=0`、
`every long frame is accounted for by one classification`、`every process held mod-caused long frames at
zero inside the release budget`。

## 5. 反面对照（同一候选的第一次尝试，保留）

`build/four-player/20260914-151034-565`：C 端 R6-P04 断言全绿（`classes=2 samples=7079/7079 over=145
unschedulable=145 worst=blank-replay@14.23`），但 A 触发 runner 的 `>50ms frames 58 > allowance 43`、
B/D 触发夹具 `frameMax<=500ms`（537/589ms）——都是**机器停顿**类基建门槛：同期这些端的
`FrameWorkGovernor` 帧工作最大只有零点几毫秒、`stallsAttributed=0`、无 `STALL-OURS`。
第二次运行（同一候选、同一参数）全绿，说明是环境噪声；两次 attempt 都保留，**未放宽任何阈值**。

## 6. 诚实边界

- 按类矩阵目前只有 soak 里真实出现的两类（`blank-host`/`blank-replay` 与 `env-replay`）；其余类别
  （create/state/mesh/index/retirement）在离线用例里逐类验证，实机没有各自的超支单项证据。
- `NoteUnschedulable` 的语义仍是“被测到且不可拆分的单项超支”，尚未驱动调度器对它们做任何降级/隔离
  （计划 §9.4 步骤 5 后半“优化/隔离”未做）。
- R6-P05（同 fault schedule 旧/新轨迹对比）、R6-P06（池化无增长）未做；真实四机/公网/Steam 条件仍缺。
