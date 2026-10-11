# R6-P10：per-(class,peer) 流信用与等待升级（2026-09-14）

候选 **`r6-04b7f34d475b` → `r6-b32cc3c51969`**（协议 23 / recovery 3，**无 wire 变更**）。
落地计划 §9.4 **步骤 4**（每 `(class,peer)` 有限 deficit credit；等待 50ms 提升优先级、150ms urgent；不得跨过本流
缺失事务）与**步骤 8**（保留最早 receivedAt，压缩/重排不得把 backlog 指标变年轻），并把 §9.4 步骤 5 的一个
真实预算外缺口（目录广播）一并关掉。

## 1. 机制（`FrameWorkGovernor`，仍为 Unity-free，可离线判定）

| 项 | 取值/规则 |
| --- | --- |
| 流标识 | `(workClass, peer)`，`WorkStreamPeers = 8`（4 人 + 余量）；peer 用 `assignedSlot` |
| 队头唯一 | 只有依赖已满足的队头可被调度；**流内顺序绝不跨越**（目录传输的 cursor 就是流头） |
| 等待年龄 | `NoteStreamWaiting(class, peer, arrivedMs)` **保留最早**的到达时刻；重复登记同一个头不会让年龄变年轻（步骤 8） |
| 服务后重置 | 一次授权后该流的年龄从本次服务重新计时（否则“每帧被服务”的流会凭第一次请求永久 urgent） |
| 升级阈值 | `StreamElevateWaitMs = 50`：达到即**优先于**未达阈值的流；`StreamUrgentWaitMs = 150`：达到即**可超发**该类的软份额 |
| 硬边界 | urgent 只豁免软份额，**永不豁免帧 headroom**（`RemainingMsAt`）；`unionMax` 仍然受 4ms burst 约束 |
| 信用 | 每次被拒 `credit++`，每次被服务 `credit--`，上限 `MaxStreamCredit = 8`（有限信用，长期静默的流不能囤积无界主张） |
| 失活 | `StreamStaleMs = 2000`：不再被刷新的流（对端不再请求/传输已死）不再压过活跃流，也不再计入最坏等待 |
| 账本 | `streamGrants/Deferred/ElevatedGrants/UrgentGrants/Refusals/MaxWaitMs` 与 `streamStarvedWaits`（后者=已 urgent 却仍被拒的次数，正常负载必须为 0） |

**消费者（产品真实接线）**：`HandleTemplateCatalogRequest` 的**每对端目录传输**现在是一条 `(bulk, slot)` 流 ——
请求到达即登记流头年龄，第二块起用 `TryReserveWorkFor` 竞争（不再只看类份额），完成后 `ClearStreamWaiting`。

**同时关掉的真实缺口（步骤 5）**：`PublishDescriptorCatalog()` 原来把整张表**一次性广播**（每 part 一个数据报，
无预约、无计时、无记账）。现在它是可续传的 bulk 传输：游标跨帧保留、每个 part 走 `TryReserveWork` 预约、被拒即
`NoteWorkDeferred` 并在下一个 host tick 继续。计数器 `catalogBroadcastChunks/catalogBroadcastDeferred`。

`NoteStreamDeferred` 同时计入类级 `workDeferred`，所以类总计始终包含逐流工作 —— 两个账本描述同一批帧。

## 2. 离线反例与判定（`cases=30`，门禁 `R4_CONTRACT_FAILURES 0`）

`R6-P10a`：同样两条流、同样“队头唯一”的队列形状，用**旧规则**（只有类份额、先到先服务、无年龄/信用）与**新规则**
分别驱动：

| 断言 | 实测 |
| --- | --- |
| 旧规则反例 | `legacyCounterexample=True`：单帧内第一条流花光类份额、第二条被拒；连续 60 帧第二条流 **0 次授权、60 次被拒**（无任何东西记得它在等） |
| 50ms 升级决定顺序 | `agedGranted=True waitAtGrant=50.1 elevGrants=1` |
| 未达阈值的流让位 | `quietRefusedWhileAgedElevated=True` |
| 达到 150ms 且装不进软份额仍被服务 | `bigGranted=True bigWaitAtGrant=150.3 urgentGrants=1` |
| 年龄不被重置 | `ageKept=16.7`（一帧量）且 `resetAfterGrant=True`（服务后重新计时，`quietGrantedWhileAgedElevated=False`） |
| 不越帧预算 | `unionMax=1.00`，`OverBudgetFrames=0` |
| 无饿死 | `starvedWaits=0/0`，`creditCap=8` |

## 3. 四端实机（T03-02，`r6-p10-t0302b`）

| 端 | bulkGranted/deferred | streamRefused | streamWaitMaxMs | elev/urgent | starvedWaits | catalogStreamsDone | 结果 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A（host） | 50 / 81 | 21 | **1.0 ms** | 0 / 0 | **0** | **34** | `infra=PASS product=PASS` 32/0 |
| B | 0 / 0 | 0 | 0.0 | 0 / 0 | 0 | 0 | `PASS` 37/0 |
| C | 0 / 0 | 0 | 0.0 | 0 / 0 | 0 | 0 | `PASS` 47/0 |
| D | 0 / 0 | 0 | 0.0 | 0 / 0 | 0 | 0 | `PASS` 47/0 |

`catalogReqIn=55`、`outboxOrCatalogDeferred=0/21`、`starved=0`、`createGranted` 配额内（`peak=2/2`）。
**诚实结论**：真实三方负载下最坏流头等待只有 **1.0 ms**，远离 50/150ms 阈值 —— 阶梯从未触发（`elev=urgent=0`），
即“机制已就位并有界”，而不是“负载真的需要升级”。升级路径的证据来自 §2 的离线判定。

中间候选 `r6-04b7f34d475b` 的同场景记录同样保留（`r6-p10-t0302`：四端 PASS，`catalogStreamsDone=41`、
`streamRefused=14`、`streamWaitMaxMs=0.0`），它被最终候选取代的原因是本次追加的两处记账修正。

## 4. 门禁与证据

- 门禁：`R4_CONTRACT_FAILURES 0 cases=30`（`build/next-round/r6-p10-gate-07`，最终候选；
  `r6-p10-gate-06` 为中间候选）。离线 fixture 套件 `test_r1_contracts.ps1`：**203/203 PASS**。
- 目录广播的记账修正没有独立的现场断言（它改变的是“谁在预算内发送”），由 `bulkGranted/bulkDeferred` 与
  `catalogChunksSent` 的持续增长共同体现；未声称有 A/B 对比。

## 5. 未做（记录）

- `StreamStaleMs` 之外的失活语义：对端彻底离线时的流清理依赖既有连接回收，未新增。
- Goop baseline 仍是**广播**单一流（所有对端同一份 parts），因此没有 per-peer 语义；其 per-peer 化需要先改变
  传输形状（协议层），留给后续批次。
- §9.3 的 Goop/spatial dirty 唯一化、§9.4 步骤 3/6/7/8 其余部分。
- 合成的“两个对端同时抢 bulk”场景未单独构造现场（离线判定覆盖该形状）。

## 6. 证据索引

`build/next-round/r6-p10-stream-credit-20260914/r6-p10-evidence.txt`
