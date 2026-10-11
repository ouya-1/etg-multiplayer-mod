# R6-P11：Bulk baseline 的 4MiB 全局窗口与单 transfer 上限（2026-09-14）

候选 **`r6-f1966fb96f6a`**（协议 23 / recovery 3，**无 wire 变更**）。
落地计划 §9.3「Bulk baseline：全局 4MiB 窗口起点，单 transfer 明确总上限」以及 §9.4 步骤 5 的
「执行一个 step 后扣实际时间与创建/**字节**配额」。批次末尾记录了一个**现场发现的门禁缺陷**（见 §4），
它是下一步批次（R6-P12）的入口。

## 1. 机制

| 项 | 取值/规则 |
| --- | --- |
| 全局窗口 | `FrameWorkGovernor.BulkWindowBytes = 4 MiB`（计划起点值），在**入队之前**判定 |
| 单 transfer 上限 | `MaxBulkTransferBytes = 4 MiB`；超过即拒绝，**不入队一个数据报** |
| 声明式入队 | `TryBeginBulkTransfer(bytes)` 先声明整个 transfer 的字节数，成功才入队；`EndBulkTransfer(bytes)` 在数据报真正离开队列时释放 |
| 拒绝语义 | 拒绝 = **有界重试**，不是丢失：请求方（客户端 want/请求）会继续要；`goopBaselineWindowRefused` 计数 |
| 不变量 | `bulkWindowViolations`（入队后超窗的次数）必须为 0 —— 因为窗口在入队前强制 |
| 计量 | `BulkPendingBytes` / `BulkPendingPeak` / `BulkTransferRejects` / `BulkTransfersStarted|Done` |

**接线（两个真实生产者）**：
1. **Goop baseline 新建路径**：整条基线的字节数（Begin + 所有 chunk 数据报 + End）先声明；被拒即返回、不排队。
2. **Goop baseline reserve 路径**（缓存重发）：同样先声明缓存数据报的总字节。
   两条路径都进了 `goopBaselineOutboxBytes/Peak/Drains` 账本；`TickGoopBaselineOutbox` 每出队一个数据报就
   `EndBulkTransfer(该数据报长度)`，所以窗口随真实出队而回收。
3. 目录广播（P10 已改为可续传 bulk 传输）继续走类份额；其字节不在本窗口内（它按 part 现建现发，不排队），
   这一点如实记录，不声称覆盖。

顺带把重复构建的 Begin/End 数据报合成为各建一次（原来 outbox 与 reserve 各建一份），减少一次无谓封包。

## 2. 离线判定（`cases=31`，门禁 `R4_CONTRACT_FAILURES 0`）

`R6-P11a`（旧语义参考：无声明、无窗口的队列 → 字节无限增长）：

| 断言 | 实测 |
| --- | --- |
| 窗口容量语义 | 4 × (窗口/4) 全部接受（正好填满），**第 5 个被拒** |
| 单 transfer 上限 | `4,194,305 B`（上限+1）被拒 |
| 峰值不越窗 | `peak=4,194,304 = cap` |
| 回收后可再接受 | 排空 2 个后再次接受，`pendingAfterDrain=0` |
| 违规计数 | `over=0`（窗口在入队前强制）、`refused=2`、`started=5/done=5` |
| 旧语义反例 | `legacyPending=8,388,609 > window`，**全部被接受**（没有任何拒绝） |

## 3. 现场（候选 `r6-f1966fb96f6a`）

| 运行 | 结果 |
| --- | --- |
| T03-02（`build/four-player/r6-p11-t0302`） | 四端 `infra=PASS product=PASS`（A 32/0、B 37/0、C 47/0、D 47/0） |
| T06-01（`build/four-player/r6-p11-t0601b`） | 四端 `infra=PASS product=PASS`（A 5/0、B 4/0、C 3/0、D 3/0） |
| 离线 fixture 套件 | `test_r1_contracts.ps1` **203/203 PASS** |

three-way / baseline-check 行已带窗口字段（`bulkWinPending/Peak/Refused/Over/Done`、
`goopOutboxBytes/Peak/Drains`、`goopWindowRefused`）。**实测全部为 0** —— 本轮两次现场里
**没有任何基线形成**，因此窗口的现场峰值是 0：机制的现场覆盖为零，本批证据是离线判定 + 计数器接线，
不声称现场覆盖。带宽侧的另一半（目录 part）在 P10 已入类份额。

## 4. 现场发现的门禁缺陷（真实、可复现）—— 留给 R6-P12

T06-01 的接收端检查 `"client baseline install matches the host's native cells"` 在
**基线根本没到**的情况下判定为 **PASS**：

```
baseline-check B  expected=387 got=0 introNormalized=0 mismatch=none
                  installs=0 cells=0 chunks=0 parts=0 reports=0   ← 接收端一个 cell 都没有
product-pass  B   client baseline install matches the host's native cells
```

原因在 `tests/TestDungeonEffectsCases.cs` 的 `CompareCellDetails`：要求「期望里缺失的 cell 必须在
elapsed 内自然过期」的那段循环**在 `matched == 0` 时直接 break**，于是“接收端空空如也”被当成匹配。
这正是本项目一直防的“检查失去判别力后仍然静默通过”。

**P12 的入口（两件事必须一起做）**：
1. 把 T06-01 的等待谓词改为**合取**：`goopBaselineInstalls > 0 && goopBaselinePartsReceived > 0`
   再比较 cell；`matched == 0` 的逃逸要么删除，要么只在期望为空时允许。
2. 先在新谓词下**形成真实反例**：当前候选必须 FAIL（因为 `installs=0`），再追查为什么基线没被发送/安装 ——
   这与计划里既有的未决项「T03 房 goop baseline 的 want 位未形成」是同一族（现在有了硬证据与可判定的门禁）。

**本批末尾已落下这个更严的谓词**（`tests/TestDungeonEffectsCases.cs`：删掉 `matched == 0` 逃逸；
等待谓词先要求 `goopBaselineInstalls>0 && goopBaselinePartsReceived>0`），并在候选 **`r6-f1966fb96f6a`** 上
**形成了真实反例**（`build/four-player/r6-p12-t0601`，四端记录保留）：

```
B  PRODUCT-FAIL client baseline install matches the host's native cells [deadline expired]   （checks=4 failures=1）
B  baseline-check  expected=387 got=0 mismatch=none installs=0 cells=0 chunks=0 parts=43 reports=0
B  player.log      Goop baseline 1 announced: 9 chunks   ×N
                   Goop baseline 1 aggregate mismatch: have F70E01E8 want D7672F71   ×N
```

**定位链（候选 `14297e24fd87`→`d0e90a60daa4`）**：折叠顺序/完整性契约 → baseline 保留份额类 + 流阶梯 →
估算钳制（`od` 3975→463、parts 4→576）→ baseline 三型投递关键 → guard 分因计数 `dup124`：
128 条到达处理器里 124 条是重复 part、唯一接受 4 个、`st/sh/pcm/pir` 全零。根因两条：同 id Begin
early-return 不清表导致重发 part 静默丢弃（死锁）、512 条 4E 仅 128 条进入处理器（其余留在内核缓冲被丢）。
每个中间候选门禁 `cases=31` 全绿，T06-01 仍 FAIL，全部 attempt 与上述计数保留在
`build/four-player/r6-p12-t0601*` 与 `build/next-round/r6-p12-baseline-assembly-20260914/r6-p12-evidence.txt`。

**修复尝试 1（候选 `r6-14297e24fd87`）**：`HandleGoopBaselineEnd` 按发送端确定顺序折叠 chunk，并新增
「折叠前 chunk 数 ≥ Begin 宣告块数」的完整性契约（`goopBaselineMissingChunks`）。结果：**仍然 FAIL，但症状收敛** ——
`build/four-player/r6-p12-t0601b` 行内 `parts=5 installs=0 cells=0 chunks=0`、diag 尾 `:rc0:ah0:mc14`，
即接收端拿到 Begin/End 却从未组装成功任何一块；同时 host 侧快照耗时 99.04ms（同一用例前一次 10.57ms），
作为 §9.4 步骤 7 的单次原生消耗单独记录。下一步：打印 chunk 被拒原因、核对 `BuildChunk`/`ValidateChunk`
字段偏移。两次 FAIL attempt 全部保留。

**首次诊断（证据）**：接收端**收到 43 个 part 却 0 个 chunk 完成**、`installs=0`；同一 baseline 被反复
`announced` 且每次 aggregate 都不等 —— 该运行**没有配置任何 fault**（flags-0-0-0-0），所以不是链路丢包。
最符合证据的假设是**跨 baseline 的 part 混用**（接收端按 chunk 位置而非 baselineId 组装，重建 baseline 的
part 落进同一槽位）或 chunk 部件数/序号校验缺口。这是**产品缺陷**，属于 R6-P12（goop baseline 组装与安装），
**FAIL 按规则保留、不改成 SKIP**，修复由 P12 完成。

## 5. 未做（记录）

- Goop baseline 的 per-peer 化（现在仍是广播单一流）。
- §9.3 的 Goop/spatial dirty 唯一化、§9.4 步骤 6（spatial index 脏更新/反向索引/pooling）。
- 目录广播的字节未纳入本窗口（按 part 现建现发，不排队）。

## 6. 证据索引

`build/next-round/r6-p11-bulk-window-20260914/r6-p11-evidence.txt`
（P12 强制的 FAIL 证据：`build/four-player/r6-p12-t0601/`）
