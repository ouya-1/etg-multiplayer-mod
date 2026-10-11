# R6-P09：mesh 发送通道的计量与预算标定（2026-09-14）

候选 **`r6-69f816936a0c`**（协议 23 / recovery 3，**无 wire 变更**；发送侧计量 + 测试行）。
前置记录：[R6-P08 mesh 通道合并/背压](r6-p08-mesh-window-2026-09-14.md)。本批收尾 §9.3「Dirty mesh」的
**标定**缺口与 P08 记录的「新计数器进 PERF 行」，并把上一批遗留的**不可提交帧**问题定位到真正原因。

## 1. 产品改动

1. **废弃误导指标**：删掉 `meshQueueOldestMsMax`。它测的是「距该 mesh 上次成功入队的时间」
   （P08 记录里高达 49–50 s），既不是排队时长也不是新鲜度，容易被读成「mesh 卡了 50 秒」。
   替换为 `meshDirtyLatencyMsMax`：从**状态首次与上次提交不同**到该帧**提交完成**的最坏毫秒数
   （`dirtySince`/`dirty` 随每个 mesh 维护），这是唯一不能被混淆的新鲜度数字。
2. **标定输入计数器**：`meshFrameBytesMax`（单个帧最坏字节）、`meshTickBytesMax` / `meshTickFramesMax`
   （单个 tick 实际入队的最坏字节 / 帧数）。预算常量必须 ≥ 单帧字节（否则该帧永远装不进去），
   并用 tick 峰值给出对真实负载的余量。
3. **计数进 PERF 行**：产品自己的 `PERF` 行新增一段
   `| mesh local= bytes= skipped= superseded= chunks= deferrals= windowRejects= queuedFrames= queuedBytes=
   sendMsMax= overWindow= dirtyMsMax= frameBytesMax= tickBytesMax= tickFramesMax= budgetBytes= budgetFrames=`
   ——任一带 `-etgm-perf` 的运行（含 `meshes` 场景）都能自描述地读出 mesh 通道账本，
   不再只能靠 three-way 合成阶段的观测行。
4. **顺手修掉的潜伏缺陷**：`ClearPlayerMeshState` 先 `localPlayerMeshes.Clear()` 再遍历
   `localPlayerMeshes.Values` 清空队列 —— 循环体从未执行过一次。改为先清队列再清表。
5. **常量**（保留 P09 迭代中已定的取值）：`MeshSendBytesPerTick = 48 KiB`、
   `MeshSendFramesPerTick = 24`、`MaxQueuedMeshSendBytes = 4 MiB`，以及**原子帧**不变量：
   一旦某帧开始入队，它的所有分块在**同一 tick 内**发完（绝不跨 tick 续传）。

## 2. 关键发现：P08 的「5 MB / 601 ms」不是字节预算太小，而是帧被拆到多个 tick

| three-way 阶段（128 mesh 合成扫描，18 s，单客户端） | meshBytes | 跨 250 ms 组装窗的帧 | 单帧发送最坏耗时 |
| --- | --- | --- | --- |
| 无窗口（P08 之前） | 25.2–32.0 MB | （无计数） | （无计数） |
| **16 KiB 非原子续传**（P08 采用值） | 5.0–5.5 MB | **64 帧** | **601 ms** |
| **48 KiB 原子帧 + 24 帧/tick**（本轮采用） | 10.4–15.9 MB | **0** | **0 ms** |

接收端的组装窗口是 250 ms：一个帧的分块若跨过该窗口，接收端永远等不到完整序列 → **整帧不可能提交**。
16 KiB 配置把帧切成多个 tick 发送，于是 64 个帧在窗口外过期，`meshBytes` 之所以「好看」正是因为
这些字节**发出去也没用**。所以本轮把「原子帧」作为硬不变量，字节预算只负责**吞吐**，不再负责切帧。

## 3. 标定（真实四原生 beam 负载）

`-Scenario meshes`（四端各持原生 beam，正确性门槛 `FOUR-PLAYER-PASS`）现在带 `-etgm-perf`，
读产品 `PERF` 行（整场会话累计，`build/four-player/20260914-175720-705`）：

| 端 | mesh 本地 | 字节 | 分块 | 帧 | 预算延迟 (deferrals) | 跨窗帧 | 最坏单帧 | **最坏单 tick 字节** | 最坏单 tick 帧 | 最坏 dirty 延迟 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| B | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| C | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| D | 0（会话末） | 127,456 | 190 | 122 | **0** | **0** | **2,240 B** | **4,704 B** | **4** | **0 ms** |

同阶段 `three-way` 合成压力（T03-02，`r6-p09-t0302h`）用于给出**最坏**边界：

| 端 | 字节 | 分块 | 预算延迟 | 跨窗帧 | 最坏单帧 | 最坏单 tick 字节 | 最坏单 tick 帧 | 最坏 dirty 延迟 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| B | 14,934,472 | 17,495 | 1,085 | 0 | 5,320 B | 54,376 B | 24（=上限） | 364 ms |
| C | 10,364,368 | 14,573 | 5,995 | 0 | 4,424 B | 52,864 B | 24（=上限） | 4,169 ms |
| D | 12,325,096 | 18,129 | 6,155 | 0 | 3,472 B | 49,280 B | 24（=上限） | 5,756 ms |

**结论（这就是「按真实 B/2B 负载标定」的结果）**：

- **真实负载从不触及预算**：单 tick 峰值 4,704 B / 4 帧，`deferrals=0`、`dirtyMsMax=0`。
  48 KiB 预算是真实峰值的 **≈10.4×**，24 帧上限是真实峰值的 **6×**。
- **单帧必须装得进预算**：实测最坏单帧 **5,320 B**，48 KiB 装得下 ~9 个这种帧；
  这也是原子帧不变量的下限条件（帧 > 预算 ⇒ 该 mesh 永久不可服务）。
- **合成压力下起作用的正是这两个上限**：单 tick 字节 49–54 KB（≈ 预算）、单 tick 帧 24（= 上限），
  于是 `deferrals` 上千、`dirtyMsMax` 升到 0.36–5.8 s —— 代价被**计量**并保留，而不是靠不设限掩盖。
- **正确性不变量在两种负载下都成立**：跨 250 ms 组装窗的帧 **0**、单帧发送最坏耗时 **0 ms**。
- 带宽上限：合成 128 beam 最坏 ≈ 0.8 MB/s/客户端（≈ 6.4 Mbit/s），真实 ≈ 0.3 Mbit/s。
  **记录的备选**：若 R7.1 的 B/2B 校准发现带宽成为约束，把预算降到 24 KiB 可把合成字节压回 ~5 MB 量级，
  代价是 `dirtyMsMax` 变差 —— 两个方向的数字都在上表里，不需要重新试探。

## 4. 四端实机回归（候选 `r6-69f816936a0c`）

| 项目 | 结果 |
| --- | --- |
| 门禁 `test_r4_contracts.ps1` | `cases=29`，`R4_CONTRACT_FAILURES 0`（`build/next-round/r6-p09-gate-06`） |
| T03-02（无 fault） | 四端 `infra=PASS product=PASS`（A 32/0、B 37/0、C 47/0、D 47/0） |
| `meshes` 场景（原生 beam 正确性） | `FOUR-PLAYER-PASS`（A 137/137、B 138/138、C 136/136、D 140/140） |
| 80 ms soak（120 s，20 ms jitter、3 % 丢、2 % 重复） | `FOUR-PLAYER-PASS`；四端 `netStalls=0`、`frameMax` 209.0/207.6/195.1/197.6 ms、`stalls50` 41/40/51/50；mesh 通道 0 流量（soak 不发 beam 武器，故预算未参与） |

## 5. 保留的失败/边界 attempt（append-only）

- `20260914-175832-765`（soak 第一次）：B `FAIL no client frame in the soak exceeded the load-frame
  threshold (max=537ms)`。同端 `ours=0`、`gc+sched+other == stalls` 全部归类为**非本 mod 工作**的停顿
  （`stalls50=55 stalls100=7`）→ 机器级停顿。**没有改阈值**，重跑 `20260914-180134-325` 通过。
- `build/four-player/r6-p09-t0302g`（中间候选 `1a4f96ce3f63`：仅「计数进 PERF 行」）：四端 PASS，
  three-way `dirtyMsMax` 229/2,970/3,705 ms；该候选被本轮最终候选取代（后者追加了标定极大值计数器），
  src/DLL/门禁/实机记录全部保留在 `build/next-round/r6-p09-calibration-20260914/`。

## 6. 未做（记录，留给后续批次）

- 合成饱和下 `dirtyMsMax` 无**硬**上界（0.36–5.8 s，最坏在 D）：mesh 是纯视觉通道且 latest-wins
  自愈，但「按最久 dirty 优先调度」属于 §9.4 步骤 4 的 per-stream deficit credit，尚未机制化。
- §9.3 的 Goop/spatial dirty 唯一化、§9.4 步骤 3/4/7/8、mesh 姿态/形状分离（需协议号推进）。
- 本轮真实负载样本里只有 1 个进程真的在发 mesh（其余 3 个该场景内没有本地 beam mesh），
  「四端真实负载」的上界因此按单发送端给出；不把它当作四端同时开火的证据。

## 7. 证据索引

`build/next-round/r6-p09-calibration-20260914/r6-p09-evidence.txt`
