# R5 第二增量：Mesh 两个在途帧重排（计划 8.4）——定向反例先行 + 四端修复验证

候选：**`r5-5e48fbf34e75`**（协议 20 / recovery 3；build == deployed；
profile 90 项 `build/candidates/r5-5e48fbf34e75.json`；门禁 `R4_CONTRACT_FAILURES 0 cases=14`）。
修复前反例产生在上一候选 **`r4-8365be229951`** 上，符合“先在旧候选形成真实反例、再改产品”的批次规则。

---

## 1. 修复前的真实失败反例（候选 `r4-8365be229951`）

夹具：`tests/FourPlayerMeshesScenario.cs` 新增两个**定向注入**阶段，四个角色各自向一个**非本槽**的
目标槽注入与 `BuildPlayerMeshPacket` 同字节布局的合法分片（gun 38 模板、pattern 924、total=80 → 每帧 2 分片），
因此调度完全确定、不依赖网络时序：

- **R5-M01**：N片1 → N+1片1 → N片2 → N+1片2（同 shotKey、seq 10 / 11）；
- **R5-M02**：第三帧、同索引冲突重复、250ms 固定窗口、End 先到。

反例 run：`build/four-player/20260914-045216-959`（`-Scenario meshes`，普通网）。
**A/B/C/D 四端各 10 条 FAIL**，其余 117/127 等既有场景检查全部 PASS（旧场景无回归，失败可精确归因）。

M01 五条失败（每端一致）：

1. `N片2` 在 `pending` 命中 N+1 后以 `newer < 0` 被直接丢弃 → **N 永远无法完成**
   （`M01 the displaced frame completes and renders at its own native origin while the newer frame is partial`）；
2. 被顶掉的帧所占字节在其（缺席的）发布时无法释放；
3. 两槽恢复无计数（`supersededMeshCompletions` 字段缺失，读值为 -1）；
4. N+1 提交后 superseded 槽残留 1920B（`both slots release exactly their own bytes` 失败）；
5. 迟到 N片2 走 `pending == null` 的 promotion 分支，把**已显示的 seq 11 回退成 seq 10**——
   这是用户可见的“beam 残影/回跳”。

M02 五条失败（每端一致）：

6. 第三帧淘汰最老未完成槽无计数与释放记录；
7. 同索引不同内容的分片被**静默接受**（应拒绝该帧）；
8. 冲突内容被组装成可见 beam（`no partial visual survives a rejected frame` 失败）；
9. End 只释放 `pending` 槽，`superseded` 槽与字节残留（超时才回收）；
10. End 之后，superseded 槽里的剩余分片仍能**复活**该 beam。

### 1b. 同批发现：R1 时代 runtime smoke 套件已不可用（未定性，不作为本批证据）

尝试把单进程 M01/M02 用例挂到 676 项 `run_runtime_smoke.ps1` 时（该 runner 已于 2026-09-21 正式废弃，见
`multiplayer_mod/tests/runtime-smoke-status.md`；本节 2026-09-14 的观察正是那条证据链的独立佐证），该套件在当前协议 20 产品上
**先失败后挂起**：`build/smoke-history/20260914-044506-961`（report + player log + build manifest 已归档）。
首个异常是夹具侧 `TestClientPlayerSlots` 的 NullReferenceException，随后 `TestIndependentMovement`
级联 NRE，套件不退出（240s 超时）。
原因**未在本批定性**（历史套件与新协议/fixture 漂移，或真实回归，二者未判定）；
它既不构成本批的产品证据，也不改写 R1 的历史 676/676。
当前活跃验收载体是可运行的四端场景与 R1 地牢用例（同候选全绿，见 §3）。

---

## 2. 修复内容（严格按计划 8.4 的七条）

`src/EtgMultiplayerPlayerMeshes.cs`（`HandlePlayerMesh` / `HandlePlayerMeshEnds` / `TickPlayerMeshes` 保持 TTL 语义）：

1. **先按 `(shotKey, frameSeq)` 匹配两个在途槽**（`pending` = 最新在途、`superseded` = 次新），
   命中即校验同帧 metadata 并写入该槽，不再因“低于最新 pending”拒绝；只有全新 seq 才做新鲜性判断；
2. 仅当**两个槽都空**时才与“已显示完整帧”比较新鲜性；陌生且旧于最新在途 seq 的帧不建第三槽；
3. 第三个更新帧到来 → 淘汰最老未完成槽，`supersededMeshEvictions++` 并精确释放其字节；两槽始终有界；
4. 每槽固定 `pendingSince`（自**首次分片**起 250ms，重传不滑动）；
5. 同分片只计一次（逐字段内容比对）；**同索引不同内容 → 释放该帧**、`meshConflictRejects++`，
   并记录 `rejectedMeshSequences`，其剩余分片不得重开同一 seq（旧分片不复活）；
6. 提交时释放同 key 的另一槽（它已不可能再显示），并以 `meshStaleCompletions` 防御性拒绝
   “不新于已显示帧”的提交——**显示单调，禁止回退**；End / epoch / 断连释放两槽且计数不为负；
7. `pendingPlayerMeshBytes + supersededPlayerMeshBytes` 与真实分配精确一致，4MiB 级上限保留。

新增事实字段：`supersededMeshEvictions`、`meshConflictRejects`、`meshStaleCompletions`
（meshes 场景 `MESH TRAFFIC` 行输出，用于记录淘汰/拒绝的原因与字节释放）。

实现自测中发现并修正的一个细节：内容比对若用 `(ushort)` 截断 UV，真实重复分片会被误判为冲突
（首轮修复后自测 5 FAIL 暴露）；改为 `Mathf.RoundToInt` 后，弱网 2% 真实重复下
`conflict-rejects=0`，无误判。

---

## 3. 修复后实测（四端）

| # | run / 归档 | 网型 | 结果 | 关键计数 |
| --- | --- | --- | --- | --- |
| 1 | `build/four-player/20260914-045626-996` | 普通网 | A 129/129、B 130/130、C/D 128/128，**0 FAIL** | 19 条 M01/M02 全绿；末态两槽 bytes=0 |
| 2 | `build/four-player/20260914-050154-750` | 80ms±20 / 3% 丢 / 2% 重复 | 四端 **0 FAIL** | B `displaced=5`、C `displaced=3 evictions=1`、四端 `conflict=0 stale=0`、末态 bytes=0 |
| 3 | `build/next-round/r4-contracts-20260914-045840-273` | 离线门禁 | `R4_CONTRACT_FAILURES 0 cases=14` | profile `r5-5e48fbf34e75`（90 项）逐项哈希校验通过 |
| 4 | `build/four-player/r5-mesh-t0601` | 普通网 | T06-01 四端 `infra=PASS product=PASS` | R4 goop 回归 |
| 5 | `build/four-player/r5-mesh-deadowner` | 普通网 | T03-02 四端 `infra=PASS product=PASS` | R5 死 owner 回归 |

对修复前后做检查清单逐条对比：除新增的 2 个 barrier（`mesh-two-slot-matrix`、`player-meshes-complete`）
外**完全一致**（其余差异只是像素采样数值），即既有 mesh/轨迹/伤害归属场景无行为回归。

弱网 run 2 的意义：`displaced-completions`（B=5、C=3）证明修复在**真实流量**上也确实把
“被更新 seq 顶掉的未完成帧”重建成功，而修复前这些分片会被丢弃；`evictions=1` 证明第三帧到来的
有界淘汰在真实弱网下发生且字节精确释放。

---

## 4. 与既有记录的关系

- R1 历史记录（676/676、18/21、原 FAIL 清单）**未改写**；T03-02 的 R1 FAIL 仍按 R5 首增量修复记录。
- `tests/PlayerMeshRuntimeTests.cs` 同步补了单进程 M01/M02 用例（直接调用真实 `HandlePlayerMesh`，
  不依赖网络），但该套件当前不可运行（§1b），因此**本批实测证据以四端 meshes 场景为准**；
  单进程用例保留，待该套件修复或归档决策后启用，不冒充已运行证据。
- 反例 run、修复 run、弱网 run、门禁目录、失败 attempt 全部原样保留（append-only）。

## 5. R5 未完成（继续推进，未关闭）

- descriptor 的**定向请求**显式用例（计划 8.2.3-4）与“定义从未到达”时的 pending 请求路径；
- R5-P02 模板容量的**真实压力实测**（513 模板、pinned 不被淘汰、清场后引用归零）；
- M02 的**真实 UDP 定向变体**（本批 M02 用接收边界定向注入；真实弱网已覆盖乱序/重复，但
  “第三帧/冲突重复/End 先到”尚未在真实 UDP 下定向构造）；
- R5-E01/E02/E03（terminal 先 Spawn、Boss 无 clip/异常/换层/退出、ID 穷举与 600s 重放）；
- 遗留 R4 项（G04/G05/G07、按 chunk 定向补块/ChunkDelta、1/60s 量化误差）与 mesh 上传预算（R6 governor）。
