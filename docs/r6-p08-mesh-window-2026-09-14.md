# R6-P08 交付记录：mesh 通道合并/背压（dirty 唯一化 + 每 tick 字节窗口，2026-09-14）

计划条目：§9.3「Dirty mesh/Goop/spatial」的 **mesh 4MiB 起点 / 按对象唯一 dirty / 可拆步骤、
一次完整可见提交**，与 §9.4 步骤 6「mesh 复用 buffer，只提交改变部分」——即 R6-P05/P06 中记录为
**真实缺口**的那一项（three-way 阶段 18s 内单客户端 0x79 ≈30 万条、`meshBytes` 31–37MB）。

候选：**`r6-229a4f27d1b8` → `r6-19a2b72ed7ea`**（协议 23 / recovery 3，**无 wire 变更**）

---

## 1. 缺陷与修复

**缺陷（发送侧无界）**：`TickPlayerMeshes` 每 50ms 把**每个**本地 mesh 的**全部顶点**重新分块发送，
不比较状态、不限字节。fixture 的 three-way 阶段（128 个本地 mesh，含大面积 beam 网格）实测
单客户端 18s 内 0x79 达 303,359（旧候选）/305,635（新候选）条、`meshBytes` 31–37MB；
在任何链路（含 fault proxy）下都会把队列灌满，使案例自身的 Quiesce 阶段无法完成。

**修复（`src/EtgMultiplayerPlayerMeshes.cs`）**：

1. **按状态唯一化**：新增 `MeshWireSignature(frame)`，对 `BuildPlayerMeshPacket` 真正写上线的内容
   （id/template/module/variant/kind/part/flags/shader/spriteId/顶点数/pattern/order/layer/位置/
   emission/tint，以及每个顶点的量化坐标与 uv，量化方式与封包一致 1/64、1/65535）做 FNV-1a 折叠。
   与上次**完整提交**的签名相同即整帧跳过（`meshSkippedUnchanged`）。
2. **每 tick 字节窗口 + 续传**：`MeshSendBytesPerTick = 16 KiB`；帧先整帧封包入队
   （`sendQueue`，保证“一次完整可见提交”：同一 sequence 的所有分片），在 tick 内按预算发送；
   预算用尽则**下个 tick 续传**（`meshBudgetDeferrals`），游标 `meshServiceCursor` 轮转，避免尾部 mesh 被饿死。
3. **latest wins（合并）**：某 mesh 的旧帧尚未发完而本地状态已变化时，丢弃旧队列、以新状态重排
   （`meshSupersededFrames`）——接收端按 (id, sequence) 组装，被放弃的半帧在 250ms 组装窗口内自然过期，
   不会提交半个序列。
4. **入队字节上限**：`MaxQueuedMeshSendBytes = 4 MiB`（§9.3 的起点值），超过即拒收该帧并计数
   （`meshWindowRejects`）。新增计数器：`meshChunksSent / meshQueuedFrames / meshQueuedSendBytes`，
   并在 `ClearPlayerMeshState` 里复位。

## 2. 实测（同一 fixture，同一阶段）——结论：**~83% 字节削减，且正确性不变**

| 指标 | 修复前 `r6-d865108e345f` | 修复后 `r6-19a2b72ed7ea` |
| --- | --- | --- |
| three-way 阶段 `meshBytes`（B/C/D） | 25,232,536 / 31,883,880 / 31,982,160 | 5,389,832 / 5,009,088 / 5,514,096 |
| 同一阶段 0x79 报文数 | ~303,000（18s 内，fault 记录） | `PROFILE type=0x79 n=8143/8403`（整场会话） |
| `localMeshes` | 128 | 128（不变，语义未变） |
| T03-02（无 fault） | PASS/PASS 四端 | **PASS/PASS 四端**（A 32/0、B 37/0、C 47/0、D 47/0） |
| `meshes` 场景（四端实机网格正确性） | `FOUR-PLAYER-PASS`（D 140/140） | **`FOUR-PLAYER-PASS`**（A 137/137、C 136/136、D 140/140，四类原生 beam 全部渲染） |
| T03-02 @80ms / @150ms | PASS/PASS（见 P07 记录） | **PASS/PASS**（A 32/0、B 37/0、C 47/0、D 47/0） |
| 80ms soak（120s，四端） | `FOUR-PLAYER-PASS` | **`FOUR-PLAYER-PASS`**（`netStalls=0`、A `ours=0`、逐端 failures=0） |
| 门禁 | `cases=29` | `cases=29`（`R4_CONTRACT_FAILURES 0`） |

`meshBytes` 数值恰在 `16 KiB × 20 tick/s × ~18s ≈ 5.8 MB` 量级 → **是窗口在限流**，不是恰好没数据。
剩余部分是真正在变化的内容（beam 网格随开火变化），符合“只提交改变部分”。

## 3. 本轮自己引入并修掉的真实缺陷（保留两次 attempt）

- **第一次候选 `229a4f27d1b8`**：服务循环里遇到失效 mesh 时用了 `break` 而不是 `continue` →
  一个 mesh 消失就**停止该 tick 其余所有 mesh 的投递**。`meshes` 场景立即抓到：
  A 36/38（"native held-fire input sustains the actual beam weapon"、
  "one native input press creates exactly the weapon's beam modules"）、
  B/C/D 各 1 项 `scenario exception: NullReferenceException @ WriteMeshState`
  （客户端 teammateMesh 尚未渲染完 → `sharedMaterial.mainTexture` 空）。
  旧二进制 `D865108E345F` 同场景 `FOUR-PLAYER-PASS`（D 140/140）→ 确认是本轮引入的回归，
  改为 `continue` 后修复。**两次 attempt 均保留**（`20260914-171153-012`、`20260914-171506-064`）。
- 修复后同场景 `FOUR-PLAYER-PASS`（`20260914-171635-232`）。

## 4. 保留的其它边界尝试与安全记录

- `20260914-171506-064`：修 `break` 后首次重跑，在 foyer 阶段
  `timeout: foyer-three-position four players connections=1 remotes=2 ghosts=2`（启动/连接抖动），
  进程已全部退出，重跑通过。
- `r6-p08-weak150-t0302`：`R1_INVALID SAFETY_CURSOR_CONFINEMENT role=B; released` —— 安全护栏
  按设计释放指针并中止；未放宽，重跑（`-t0302b`）四端 PASS。
- 未做（本轮记录、留给后续）：把新的发送侧计数器（`meshSkippedUnchanged`/`meshSupersededFrames`/
  `meshChunksSent`/`meshBudgetDeferrals`/`meshWindowRejects`/`meshQueuedSendBytes`）写进 `PERF` 行
  （目前是可供夹具反射读取的字段）；`MeshSendBytesPerTick` 的标定（16 KiB 是起点，需要按真实
  B/2B 负载与可见性延迟再测）；mesh 的**姿态与形状分离**（同一形状仅位置变化时可以只发头部而不是
  整帧），这是 wire 变更，需要协议号推进。

## 5. 证据索引

- 门禁：`build/next-round/r6-p08-gate-03/`（`R4_CONTRACT_FAILURES 0 cases=29`，`19a2b72ed7ea`）
- 修复前门禁：`build/next-round/r6-p08-gate-02/`（`229a4f27d1b8`，同样 0 失败）
- T03-02：`build/four-player/r6-p08-t0302`（修复前）、`r6-p08-t0302b`（修复后）
- meshes 场景：`build/four-player/20260914-171153-012`（回归暴露）、`20260914-171635-232`（修复后 PASS）
- 弱网：`r6-p08-weak80-t0302`、`r6-p08-weak150-t0302b`；soak `build/four-player/20260914-172428-883`
- 归档：`build/next-round/r6-p08-mesh-window-20260914/`
  （`src-current-229a4f27d1b8/`、`src-current-19a2b72ed7ea/`、两个 DLL 副本、候选 profile、证据索引）

## 6. 边界

- 产品仅有发送侧改动，**wire 格式未变**（协议仍 23 / recovery 3），旧/新二进制可以互相解析网格报文。
- 本轮只做 mesh；§9.3 的 Goop/spatial dirty、§9.4 其余步骤、超支单项降级/隔离、per-peer deficit
  轮转、配额按真实 B/2B 标定仍未做。R7–R14 未开始（部分需外部条件）。
