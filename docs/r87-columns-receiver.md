# R87 — TankTreader BreakableColumn：接收端/延迟重放真实集成（receiver 记录）

状态：**已实现（真实接收端/延迟排水集成）并附真实源码级回归 + 负变异**；**未经实机验收**（无游戏启动 / 无部署 / 无共享 DLL 构建；`nativeUnityExecution=false`）。
本轮是 `docs/r87-columns-worker.md` 的**后续**：worker 文档声称“full-receiver coverage”，但此前测试仅拼接 守卫/列分支/列助手 并 **HANDCOPY** `PublishEnvironmentState`，**从未**执行真实 `HandleEnvironmentState` / `DeferEnvironmentReplay` / `DrainEnvironmentReplays` / `ClearEnvironmentState`。本记录补齐该缺口，并解决两处具体风险。

拥有文件（均在 worker glob 内）：

- `src/EtgMultiplayerEnvironment.cs`（列专属改动：回归计数字段、接收端回归闸门、排水终态门控）
- `src/EtgMultiplayerEnvironmentColumns.cs`（新增 `IsColumnTerminalStatus` + 重置计数）
- `tests/ColumnTests.cs`（夹具改为**拼接真实区域**）
- `tests/test_breakable_column.ps1`（新增真实区域抽取 + 21 条新变异）
- `tests/run_column_mutants.ps1`（变异清单扩充）
- `docs/r87-columns-receiver.md`（本文件）

**保留的协调者修复**（未改动语义）：反射 `NativeColumnSpawnFlakes`（精确原生纯视觉排期）、fail-closed 未知状态（`NativeColumnUnknown`）、嵌套重放标志（try/finally 保存/还原）、重复/终态双门控。

---

## 1. 缺口与两处具体风险

此前“接收端覆盖”是**声明而非证据**：夹具自带一份手抄的 `PublishEnvironmentState` 与一个**抛异常**的 `DeferEnvironmentReplay` 桩，因此 `HandleEnvironmentState` 的守卫、去重、延迟入队、排水预算、世界重置**从未被真实执行**。两处具体风险：

1. **较新 cracked 覆盖 broken（账本回退）**：`HandleEnvironmentState` 的早期守卫允许任意 `kind==EnvironmentColumn && status==EnvironmentColumnCracked` 通过；若主机乱序/重发，一条**更新 revision 的 cracked** 会在客户端已 destroyed 之后再次被接受，`environmentStates[id]` 被回退到非终止态，破坏“销毁不可逆终态”账本，并可能触发多余视觉。
2. **排水终态慢重试只覆盖 kinds 1..3**：`DrainEnvironmentReplays` 的“终态慢重试”分支条件为 `status == EnvironmentBroken && kind >= EnvironmentMinor && kind <= EnvironmentObject`。列的两个权威 status（`ColumnCracked=6` 中间态、`EnvironmentBroken=1` 终态）中，**cracked 不走该分支**；而列 broken 虽 `kind` 不落在 1..3 也会被漏掉。于是未解析的列状态在 8 次尝试后会被**热循环上限**丢弃（`environmentReplaysGaveUp++`），而主机快照**重复同一 revision** 又被去重挡住 → 该列对客户端**永久不可见**，无法恢复。

---

## 2. 改动（精确、最小）

### 2.1 `src/EtgMultiplayerEnvironment.cs`

- **L55** 新增列专属诊断计数：`private long environmentColumnRegressions;`
- **L2524–2536**（`HandleEnvironmentState` 内、`if (old.kind != kind) return;` 之后、去重块之前）新增**回归闸门**：

  ```csharp
  if (kind == EnvironmentColumn && old.destroyed && status == EnvironmentColumnCracked)
  {
      environmentColumnRegressions++;
      return;
  }
  ```

  即便 cracked 携带**更大 revision**，只要该列账本已是 destroyed，就拒绝回退——销毁由 `EnvironmentBroken` 拥有碰撞/通行/碎块，客户端不得回到 cracked 视觉。
- **L556–563**（`DrainEnvironmentReplays` 终态慢重试分支）将线性 kind 判定替换为列感知判定：

  ```csharp
  if (IsColumnTerminalStatus(kind, status)
      && pendingEnvironmentReplayAttempts.TryGetValue(id, out attempts)
      && attempts >= EnvironmentReplayMaxAttempts)
  {
      DeferEnvironmentReplay(id, packet);
      pendingEnvironmentReplayAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds; // 5s
  }
  ```

  → 未解析的**列 cracked 与列 broken**都会在有界重入队中**持续保留**（慢节奏 5s，非热循环），直到解析或世界/会话失效。

### 2.2 `src/EtgMultiplayerEnvironmentColumns.cs`

- 新增（L91–96）：

  ```csharp
  private static bool IsColumnTerminalStatus(byte kind, byte status)
  {
      if (kind == EnvironmentColumn)
          return status == EnvironmentColumnCracked || status == EnvironmentColumnBroken;
      return status == EnvironmentBroken && kind >= EnvironmentMinor && kind <= EnvironmentObject;
  }
  ```

  非列种类**逐字保留**原行为（`status==EnvironmentBroken && kind in [1..3]`），确保普通物体/陷阱的热循环上限语义不变。
- `ClearColumnState()`（L44）新增 `environmentColumnRegressions = 0;`。

**有界性证明**：慢重试分支每次 `DeferEnvironmentReplay` 复用现有 `EnvironmentIndexCapacity=4096` 容量守卫（`if (!pendingEnvironmentReplays.ContainsKey(id) && pendingEnvironmentReplays.Count >= EnvironmentIndexCapacity) return;`），排水每帧受 `EnvironmentReplayDrainPerFrame` 预算约束，`EnvironmentReplayEpisodeExhausted` 仍对**非终态**状态生效。故列终态**有界**保留（至多每 id 一条 deferred 条目，最多 4096 id），**无热循环**（5s 节奏）、**无无界准入**。

**未触碰**：`ProtocolRevision`（仍为 111，未改 `EtgMultiplayerProtocol.cs`）、未知渲染器/其他模块守卫、`BuildOnly`/共享 DLL/原生游戏/正式部署/GOAL/审计文档。

---

## 3. 测试：由“拼接 + 手抄”升级为“拼接真实区域”

`tests/test_breakable_column.ps1` 现在从真实源码**正则抽取并逐字拼接**进夹具 `tests/ColumnTests.cs`（夹具仅保留 Unity/Dungeonator/Harmony 最小桩）：

| 夹具 token | 真实来源（`src/EtgMultiplayerEnvironment.cs`） | 覆盖 |
|---|---|---|
| `// HANDLE_GUARD_SOURCE` | `HandleEnvironmentState` 守卫单 `if` | ingress 守卫 |
| `// COLUMN_BRANCH_SOURCE` | `TryReplayEnvironmentState` 内列分支 | 列重放派发 |
| `// COLUMN_SOURCE` | `EtgMultiplayerEnvironmentColumns.cs` 全部列成员 | 发布/查找/重放/`IsColumnTerminalStatus` |
| `// DEFER_DRAIN_SOURCE` | `DeferEnvironmentReplay` + episode 助手 + `ClearPendingEnvironmentReplay` + `DrainEnvironmentReplays` | **真实延迟/排水/预算/epoch/floor** |
| `// PUBLISHER_RECEIVER_SOURCE` | `PublishEnvironmentState` + `HandleEnvironmentState` | **真实发布与接收** |
| `// CLEAR_SOURCE` | `ClearEnvironmentState` | **真实世界重置** |

不再存在手抄 `PublishEnvironmentState`，也不再存在抛异常的 `DeferEnvironmentReplay` 桩。契约校验还会断言真实源码含 `IsColumnTerminalStatus(byte kind, byte status)` 且排水区域包含 `IsColumnTerminalStatus(kind, status)`（防测到 stub）。

### 3.1 新增真实接收端/排水测试（`tests/ColumnTests.cs`）

- `ReceiverGuardTests`：宿主角色被忽略；外来 protocol revision 拒绝；长度错拒；kind 越界(0/9)拒；列错误 status（Damaged）拒；**非正 id(0/-5)** 拒；revision=0 拒；非有限位置(NaN/+Inf)拒。
- `ReceiverAcceptTests`：列 cracked 存状态 + 换图；等 revision 不快进；**较旧 revision 不覆盖较新状态**（含非终态）；较新 broken 存为 destroyed 终态。
- `ReceiverNewerRevisionTests`：无场景时 park 的旧 revision，在 column 出现 + 较新 revision 到达后被清除（`ClearPendingEnvironmentReplay`），新 revision 入库。
- `ReceiverRegressionTests`：broken(rev1) 后 cracked(rev2)：账本保持 destroyed、碎块不复触发、贴图保持 destroyed、回归计数 +1、revision 停在 1。
- `DeferBoundedTests`：填满 `EnvironmentIndexCapacity`(4096) 后第 4097 个 id 被拒（不入队）。
- `DeferSceneLateTests`：无场景时 cracked park；场景对象晚到 + due → 排水解析 cracked 视觉并清空 pending。
- `DeferEpochFloorTests`：会话 epoch / 楼层变化后，陈旧 replay 被丢弃并计数 `environmentReplaysStale`。
- `DeferBudgetTests`：3 条未解析 replay，`Drain(1)` 仅推进一次尝试、其余保持 pending（预算）。
- `ColumnTerminalLatchTests`：未解析的列 cracked 与列 broken 经 10 次“到期+排水”后**仍 pending**，且下次到期时间在 5s 慢节奏上；相邻 ordinary object broken 亦保留。
- `HotLoopCapTests`：未解析的**非终态**陷阱 replay 仍在热循环上限后被丢弃 + `environmentReplaysGaveUp>=1`（确保列改动未破坏原有上限）。
- `ReceiverResetTests`：park + 已存状态；触发一次回归使计数非零；`ClearEnvironmentState` 后 pending 清空、状态清空、**回归计数归零**。

### 3.2 结果（本机，PW7 `-NoProfile -File`）

- `tests/test_breakable_column.ps1 -Mutation None` → **`PASS column checks=131`**，退出 0（此前 78）。
- `tests/run_column_mutants.ps1` → **`mutants ok=43 of 43`**。新增 21 条变异（在原 23 条基础上）：`ColumnTerminalLatch`、`ColumnRegressionGate`、`ColumnRegressionCounter`、`ColumnRegressionClear`、`DeferBounded`、`ReceiverRole`、`ReceiverProtocol`、`ReceiverKind`、`ReceiverStatus`、`ReceiverId`、`ReceiverFinite`、`ReceiverStaleTerminal`、`ReceiverNewerTerminal`、`ReceiverRegression`、`ReceiverBacklog`、`ReceiverEpochStale`、`ReceiverFloorStale`、`ReceiverReset`、`AdjacentKind`（外加沿用的 `IngressColumnStatus`/`ReplayStatus` 等）。
- 每条变异均在**预期断言**处失败（`$expected` 精确匹配产出文本），`run_column_mutants.ps1` 保持“任一变异失败即 `throw`”。
- 变异锚点是**对真实抽取文本**的 `Replace`（否则 `throw "Missing mutation anchor"`），故“杀变异”证据证明的是**产品代码**而非夹具副本。

关键负变异含义：
- `ColumnTerminalLatch`（把 `IsColumnTerminalStatus` 体改为 `return false;`）→ 列 cracked/broken 会在 8 次后被遗忘 → 命中“unresolved cracked state is latched until resolution”。
- `ColumnRegressionGate`（闸门改 `if (false)`）→ 较新 cracked 回退 destroyed → 命中“newer cracked after broken does not regress ledger”。
- `ReceiverStaleTerminal`（去重条件改 `if (false)`）→ 陈旧 revision 覆盖较新 → 命中“stale non-terminal revision does not override newer state”。
- `ReceiverNewerTerminal`（去掉 `ClearPendingEnvironmentReplay(id)`）→ 陈旧 deferred replay 未被取消 → 命中“newer revision clears the stale deferred replay”。
- `ReceiverRole`/`ReceiverProtocol`/`ReceiverKind`/`ReceiverStatus`/`ReceiverId`/`ReceiverFinite` → 各守卫被击穿后在对应拒绝断言处失败。
- `ReceiverEpochStale`/`ReceiverFloorStale` → 陈旧 epoch/floor 未丢弃 → 命中对应断言。
- `ReceiverReset`（去掉 `pendingEnvironmentReplays.Clear()`）→ 重置后仍 pending → 命中“world reset clears deferred replays”。
- `AdjacentKind`（`IsColumnTerminalStatus` 误吞 `EnvironmentObject`）→ 普通物体 break 被错误慢重试而不再受热循环上限 → 命中“ordinary object break still yields to the hot-loop cap”。

---

## 4. 验收对应

- **真实源码测试**：接收端/发布/延迟/排水/清除**全部为真实区域拼接**（无手抄、无桩替代），`-Mutation None` 131 检查通过。
- **负变异证据**：43/43 变异在预期断言处被杀死，锚点针对真实产品文本。
- **相邻证据**：`AdjacentKind` + `HotLoopCapTests` 证明列终态慢重试**未**改写普通物体/陷阱的热循环上限语义；`Receiver*` 组证明通用守卫与去重/清零对普通 kind 亦成立。
- **如实局限**：见下。

---

## 5. 局限与边界（如实，native-only）

- **无实机验收**：未启动游戏、未部署、未构建共享 DLL；全部为**真实源码级**回归（`nativeUnityExecution=false`），不能替代实机验收。
- **桩为行为等价近似**：夹具的 `BreakableColumn` stub 复刻原生状态机（守卫、Default/Damaged 转移、`Exploder`/`VFXPool`/`BreakableChunk` 计数）并调用**被补丁的** prefix/postfix；但**未执行**原生二进制、协程与真实帧循环。时序/晚到测试建模在共享 `HandleEnvironmentState`/`DeferEnvironmentReplay`/`DrainEnvironmentReplays`/`ReplayColumnState` 契约上，非引擎驱动。
- **排水时机由夹具驱动**：`ForceDue`/`DrainForTest`/`ResetReplayFrame` 显式推进，真机由 `Update` 每帧 `DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame)` 驱动；测试验证的是**逻辑**而非帧预算调度本身。
- **cracked 视觉随机性**：cracked 重放以 `NativeColumnSpawnFlakes` 反射调用原生 `SpawnFlakes`（精确原生排期），粒子位置由本端 RNG 决定（原生本就随机），端间不保证逐点一致；逐粒 `Instantiate` 未重放（仅原生纯视觉路径，无额外分配）。
- **协议 Revision 未提升**：新 `kind=8` / `status=6` 在既有 40 字节包内为附加语义，**未改** `EtgMultiplayerProtocol.cs`（Revision 仍 111）。若需与旧客户端互斥，需协议层版本门控——**留给协调者决策**，非本 worker 范围。
- **未知渲染器/其他模块守卫未改**：本轮仅动列专属路径与列感知终态判定；其余环境种类语义保持原样。

---

## 6. 集成与待决策

- **无需 worker glob 之外改动**：所有改动位于 `src/EtgMultiplayerEnvironment.cs`、`src/EtgMultiplayerEnvironmentColumns.cs`、`tests/*` 与本文件；`build_and_run.ps1` 以 `src/*.cs` 通配自动纳入。
- **待决策（协调者）**：协议 Revision 是否提升（新 kind/status 为附加，未提升）。
