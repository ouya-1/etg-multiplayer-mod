# LANE 台账（2026-10-23 一轮：对账 + 补位 + 卡住收口）

> 本文件只记台账事实与口径，不含产品结论。标签操作一律传**标签名**（`-ReplaceLabels 'lane-blocked','证据与范围'`），执行后回读校验。

## 1. 槽位与 lane 登记（occupied 目标 10）

| # | 票号 | 标题 | lane 名 | 成员后缀 | write_scopes 草案 | native-eligible | 状态 |
|---:|---|---|---|---|---|---|---|
| 1 | — | stutter-a2（内部诊断线，非票 lane） | `stutter-a2` | — | `build/lane-stutter/**`、`docs/current/DIAG-STUTTER-20261023.md` | 是 | 在跑 |
| 2 | 233 | [枪械待核] Mask Gun：持枪对白挂点、友情阶段与切枪清理 | `lane-233-b1` | `-b1` | `tests/`、`docs/current/`（src 仅在必要时 `src/EtgMultiplayerPlayerShots.cs`） | 否 | 新准入 |
| 3 | 244 | 客机复制弹丸改批量/实例化绘制（保留可见性的分配优化） | `lane-244-b1` | `-b1` | `src/EtgMultiplayerProjectiles.cs`、`src/EtgMultiplayerEnemyProjectileVisuals*.cs`（若存在）、`tests/` | 是 | 新准入 |
| 4 | 245 | 五层推进夹具第 4 层出层路线反复超时（Connector_SpookyCatacomb_002） | `lane-245-b1` | `-b1` | `tests/RealPlayFullRun.cs`、`tests/run_five_floor*.ps1`、`tests/fixtures/` | 是 | 新准入 |
| 5 | 248 | [P0][局部混血] 0x30 同源帧出生组跨分包调度与同帧呈现 | `lane-248-b1` | `-b1` | `src/EtgMultiplayerProjectiles.cs`、`src/EtgMultiplayerTickSections.cs`、`tests/` | 是 | 新准入 |
| 6 | 262 | [后续][harness] active-item fixture 挂载失败（N4 ON_ACTIVE_ITEM） | `lane-262-b1` | `-b1` | `tests/RealPlay*Fixture*.cs`、`tests/fixtures/` | 否 | 新准入 |
| 7 | 263 | [后续][证据] loss-of-synergy retirement 样本（N3 BEHOLD phase） | `lane-263-b1` | `-b1` | `tests/fixtures/`、`tests/RealPlay*.cs` | 是 | 新准入 |
| 8 | 284 | A holdFrames 基线抖动容差（run-to-run 分布重设） | `lane-284-b1` | `-b1` | `tests/analyze_holdframes_band.ps1`、`tests/test_holdframes_*.ps1`、`tests/fixtures/holdframes-tolerance/`、`docs/current/HOLDFRAMES-TOLERANCE-284.md` | 否 | 新准入（旧 lane 目录保留，用 b1） |
| 9 | 287 | #68 wrapper:168 `tileCollisionIgnored` 断言与驱动语义不符 | `lane-287-a1` | `-a1` | `tests/`（wrapper/断言相关）、`tests/fixtures/` | 否 | 新准入 |
| 10 | 293 | [P1][测量污染] RealPlayProbe.Arg 反复重建命令行参数 | `lane-293-b1` | `-b1` | `tests/RealPlayProbe.cs`、`tests/RealPlay*.cs` | 否 | 新准入 |

- 登记后 **occupied = 10/10**（含 stutter-a2 内部线）。

## 2. 卡住收口（保持 open + `lane-blocked`，不关票）

| 票号 | 判定 | 收口评论 | labels（回读） |
|---:|---|---|---|
| 255 | `BLOCKED(upstream:#254 Rev139 已合但前置未闭合)` | **6833** | `[10,6]` |
| 289 | `BLOCKED(privilege:WPR 提权)` | **6835** | `[10,6]` |
| 251 | `BLOCKED(baseline-regression: epoch2 official four-player foyer-floor1)` | **6836**（前序 6755 / 6730） | `[10,6]` |
| 299 | 基线回归本体（不需重复打标签，作为 #251 阻塞源） | 6756 + 本台账 | `[6]` |

## 3. 补票队列余量（未 drained）

- 剩余 **3 张**：**#257**（听感，需人工判定）｜**#274**（native 已封顶 `BLOCKED(fixture-native-not-reproducible)`，只走离线/静态）｜**#290**（Simple Mono Profiler 工具 BLOCKED）。

## 4. 排除清单（不进 eligible）

- `#17`（停用）；`#236/#297/#298`（#236 组，已合并闭环）；`#251`（本轮已 blocked）；`#299`（基线回归）；`#300`（W1 已合并、W2–W5 封顶）；`#4/#8/#23/#25`（umbrella）；`#23` 主线本身；`#255/#289`（活跃/卡住 lane）；`#14/#19`（范围清单/需求类目标票）；`#62/#219/#238/#242`（label 8「卡住了」）；`#5`（未合入候选，非本批）。

## 5. 标签操作回执与教训

- **一次失误**：首次对 #236/#254/#297/#298/#251 使用 `-ReplaceLabels @(6)`（把**标签 id** 当**名字**传入）⇒ 五票标签被清空。
- **修复**：改用标签名重设并逐票回读 —— `#236 [6]`、`#254 [6]`、`#297 [6]`、`#298 [6]`、`#251 [10,6]`；**票内容与评论未改动**。
- **规则**：`-ReplaceLabels` / `-RemoveLabel` 只传**标签名**；执行后必须 **GET 回读** 校验 id/name 并留一行回执。

## 8. 票状态裁定口径（2026-10-23 固定，适用后续同类）

### 8.1 规则

- **tests-only 子任务交付完成 ⇒ 可关票**，前提三条**同时**满足：①**UNCOVERED 全列**（不省略、不合并）②**`productAcceptance=false`** 明写 ③**不写产品通过**。
- **含 native 验收目标且未达 ⇒ 保持 open**（哪怕某轮 native 已跑、已封顶或已转离线交付）。
- 关闭理由必须落在票面评论里（交付物 + 外部证据 SHA + 未覆盖项），**不改写历史、不改 `closed_at`**。

### 8.2 本轮适用

| 票 | 状态 | 依据 |
|---:|---|---|
| **#262** | **保持 closed** | tests-only 交付完成（`main=27d0f0f`、单文件 +364、mins `1fc8b24b…`、审计 `0DF5D68C…`、红绿门 `d7bac39c…`）；**8 项 UNCOVERED 已留档**、`productAcceptance=false`；评论 **6846**（关闭）+ **6851**（补记 pre-rebase commit `7b7cc43`）。**不 reopen**。 |
| **#233** | **保持 open** | tests-only 已合并（`f803c94`、+285、patchHash `90b09126…`、审计 `46377D3B…`、G0–G3 `B0290E06…`、G4 `D1DA4575…`），但 **9 项 UNCOVERED** 仍含 **native 三档对白 / 客机可见性 / 四整数真实恢复 / 音效听感 / 自然清房 / 跨网络** 等 ⇒ **未达整票验收**；评论 **6850**。 |

- 备注：Lead 曾对 #262 使用「票 open」措辞（仅指 #233），已澄清；以本节 8.2 为准。

## 9. src 票合并硬约束（2026-10-23 Lead 定；#248 流程偏差已回滚）

### 9.1 规则

- **src 票（`src/` 有 diff 的票，如 #244、#248）必须 Motion + Performance 两轴 native PASS 才可合 `main`**。
- **tests-only 工装可提前合**（不受此约束）。
- **不合规已合入的必须回滚**，并在票面/台账**如实记流程偏差**；票面上**不得写「已合并」**除非回滚后的最终状态确实合入。

### 9.2 #248 现状（实测复核）

- **未合入 `main`**：`d8a333a` 合入后按硬约束回滚 —— `dd3c7fd` + `7ed18a0`（两条 Revert）。
- 当前 `main = origin/main = 7ed18a0`；`git diff be0046b..HEAD -- src` **为空** ⇒ **src 功能等价合并前**。
- 分支 **`wt/248-b1` 保留**，待 **native 两轴 PASS** 后再合。
- **票面口径**：#248 **不写「已合并」**；只记「已实现、已回滚、分支保留、待两轴 native」。

### 9.3 #245 交付（同轮）

- tests-only 离线交付已合并：`main=be0046b`（`f73e13a`/`507e040` → rebase 后 `3dd3a29`/`be0046b`）、21 files +1,757/−0 全 tests；票 **保持 open**（native 未跑），评论 **6870**。

## 6. momus 使用策略（2026-10-23 起，Lead 批准）

- **强制审只用于含 `src/` 改动的 lane**（本轮：#244、#248）。
- **tests-only lane 不再强制 momus**（#233/#262/#263/#284/#287/#293）：改为 **lane 自审 + 主协调（sisyphus）终审**；若 lane 已提交 momus 请求而 momus 迟到，可用 PARTIAL 结论。
- **PARTIAL 兜底**：momus 超时未落盘时，先要 `MOMUS-PLAN-REVIEW-PARTIAL.md`（≤15 行：PASS/REVISE + 最要紧 ≤3 条 + 0 阻塞判定）。
- **超时记录**：momus 无产出超 15 分钟后，lane 记 `UNCOVERED(no-momus-review)` 并继续实现；不得因审阅迟滞停实现。
- **已知迟滞事实**：#248 ~45min 无落盘、#263/#293 曾 idle 无产出、#287 多次重唤醒；均按上述兜底处理。

## 7. 队列状态：queue_drained（2026-10-23 07:0x）

- eligible 余量仅 3 张，**不再硬凑新 lane**：
  - **#257**（[后续][音频] 听感与残留变体验证）：**待用户人工听感**；在拿到用户判定前不开 lane。
  - **#274**（[性能待核] 换层后资源释放与跨层缓存）：native 已 `BLOCKED(fixture-native-not-reproducible)`，**只走离线/静态**，不排 native 窗。
  - **#290**（[外部取证] Simple Mono Profiler 托管方法与协程热点）：工具链 `BLOCKED`（需提权/工具可用性），**待提权**后再评估。
- 当前 occupied = **8**（#244/#245/#248/#263/#284/#287/#291/#293）+ stutter-a2（#23 诊断内部线，不占票槽）。
- native 单槽顺序：**#244 → #248 → #263/#245 → #291**。

### 9.4 合并许可（补充，sisyphus）

- **`minos merge_ok` = 签章，不等于合并许可**：src 票在签章后仍须 **Lead 放行** 才可 ff 合 main（依据 §9.1 两轴 PASS）。
- **W1（`ce02cc8`）为一次性例外**（用户裁决 + fixture 封顶），**不构成先例**。
- **操作口径**：src 票合并前必须确认 ①两轴 native 收据齐 ②Lead 明确放行 ③rebase 后 `patchHash` 复算一致（变则重签）。
- **#248 偏差记录**：在 Lead 停指令前约 60 秒已 ff 合入（`d8a333a`），随后回滚 `dd3c7fd`+`7ed18a0`；Lead 已认可处置、不追责（详见 handoff §24）。

## 10. native 队列（2026-10-23 07:5x）

- 顺序：**#244（首窗）→ #248（两轴）→ #263 → #245 → #291**。
- 每条 native 前：候选经 `-ProductPath`（部署件保持 `54EB31AA…`）、16 字段 `externalMonitoring`、`productPass=false`、失败即停不重试。
- 前置阻塞：**#299**（epoch2 四玩家 foyer 基线回归）。



