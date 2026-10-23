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

## 11. HEAD / 部署时点快照（2026-10-23 校正；本节优先于 §9.2 的历史值）

- **`main = origin/main = 4f69e37`**（`f55f718` 是其父提交）；`4f69e37` = **#291 观测器工装合并**（`tests/alloc291/` **7 文件、+1,145 / −372**，ff 合并）。
- **部署件**：`BepInEx/plugins/EtgMultiplayerMod.dll` = **4,356,608 B / `54EB31AA07A9F13DE8548F760EB3030B7102EDA30B3FD6792D80451566930341`**（= `build/epoch3-official/EtgMultiplayerMod.dll`，逐字节一致；**未变更**）。
- **易混值澄清**：**4,356,096 B / `E013B76D…`** 是**epoch2 official / 备份件**，**不是**当前部署件；引用部署件时以 **4,356,608 B / `54EB31AA…`** 为准。
- 票面状态同前：`lane-active` = 0；`#251`/`#255`/`#289` 卡住（`[10,6]`）；`#244`/`#248` open + `lane-blocked`；`#263`/`#291`/`#23` open（`#23` 定稿 = 评论 **6896 + 6899**；`#263` = **6900**；`#291` = **6880**）。
- 说明：`#291` 冻结身份记录里写「`bdf5ad0` 未 push」，属**当时**事实；其**工装合并**已由 `4f69e37` 落地（`refs #291`）。

## 13. 本批事实（2026-10-23 09:3x；atlas failed → atlas-b 接替）

### 13.1 接替与身份

- **atlas failed → atlas-b 接替**（职责：Gitea 票面与台账；**只读代码**，不写 `src/`、`tests/`、`build/` 证据文件；不开构建、不跑 native、不碰游戏）。
- **main 已前进（本节优先于 §11 的 `4f69e37` 快照）**：**`main = origin/main = 6059792`（SYNCED）** —— `f0530be`（R4 tests `#23`，minos `031d6c0b` 签）→ `dca7c77`（#291 B）→ `5d8f5ec`（#263 tests）→ `0d288c0`（#248 analyzer-only，ff）→ **`6059792`（docs-only：本节 §13 入库，+62 行）**；sisyphus 09:54 推送 `dca7c77`/`5d8f5ec`/`0d288c0`（`3 outgoing commits checked`），随后提交 `6059792`。
- 部署件 **`54EB31AA… / 4,356,608 B`（epoch3）** 不变；**`E013B76D… / 4,356,096 B` = epoch2 备份件**，勿混。

### 13.2 #248 改判：`lane-no-response` → **已交付待签**（评论 6905）

- 分支 `wt/248-b1` tip **`6c6224b`**（该 commit 仅 `tests/analyze_birth_group_geometry.ps1`，**+141/−22**，base `be0046b`）；**未合 main**（`be0046b..origin/main -- src` 为空）。
- **身份一致（以 commit blob 为准）**：`6c6224b:tests/analyze_birth_group_geometry.ps1` = **206,464 B / `bd7c4c65…`**；主树同名文件 **162,385 B / `36f58837…`** 是**旧副本**（ff 合并时被 commit 覆盖），**不构成身份不符**。
- `patchHash(be0046b..6c6224b)` = **`4554f174…`**（全值 `4554f174551bbff1f1790e63cd1869e99e1f2defbf8b7dcc6e54e3f316378c4c`；atlas-b 复算一致）。
- 门（lane 报，**0 fail**）：parser 0；SelfTest 24/24；policy 38/0；fault 64/0；248g replay **PARTIAL 38/0**；native 离线重分析 **PARTIAL 38/0**。三处 FAIL→PASS：**G2** `violations=0/centerSource=group/fitFallback=0`；**G4** native `240=240` / replay `239=239`、`boundary=1`；**G7** `violations=[]/source=counters-minus-m1-trace-boundary/counters=241`。UNCOVERED 维持三项（G2 coverage-missing、G4 vanish-window、G5 templateDeferred）。
- P5：权威 B 端 `10.2568 / 10.2003`、pooled alternate `11.7978 / 11.666`，两口径均 within ⇒ **只写 `limit not pass`**。
- 票面：新评论 **6905**（2,450 字符，回读 `exactMatch=true`）；**未改标签**（仍 `[10,6]`：`lane-blocked` + `证据与范围`）；**6903 判读由 6905 更新，6877/6903 原文不改**；票 **open + `lane-blocked`**；补窗排**客机卡顿无限轮循环之后**；**src 件不 push、不合并**（analyzer 件按拆分行先合；签名值后由 `f6abcec4…` 替代）。

- **拆分（09:5x，Lead 裁定）**：**analyzer 件 tests-only 先合** —— 分支 `wt/248-b1-analyzer` head **`0d288c0`**（rebase 到 `5d8f5ec`，逻辑 base `f0530be`），单文件 +619/−90、blob `bd7c4c65…`/206,464 B；`patchHash(5d8f5ec..0d288c0)` = **`f6abcec4…`** = minos `merge_ok`（审计 `E3E58B7C…`/2,502 B）；**`4554f174…`、`2327a376…` 作废**；**src 件留 `wt/248-b1@6c6224b`** 等两轴 native + 放行。票面另发 **6906**（1,448 字符，回读 `exactMatch=true`，**未改标签**）。

- **analyzer 已 ff 合并（09:54）**：`origin/main`（当时 `0d288c0`，现 `6059792`）含 `0d288c0`（parent `5d8f5ec`；单文件 +619/−90，blob `bd7c4c65…`/206,464 B，`patchHash(5d8f5ec..0d288c0)=f6abcec4…`）；票面补记 **6913**（523 字符，`exactMatch=true`，**未改标签**）。**src 件仍 `wt/248-b1@6c6224b`**。

### 13.3 #263 关闭条件跟踪（已完成关闭）

- **未提交状态已解除**：三件 tests 于 **`5d8f5ec`** 提交（parent `dca7c77`；恰 3 文件 **+276/−159**）；commit blob 实测 `GunSyncFixture.cs` **25,035 B / `68B2954B…`**、`ProbeRunRules.ps1` **31,487 B / `9B60DBF5…`**、`run_gun_sync_fixture.ps1` **27,201 B / `D7342DFA…`** —— 与票面 6900 所列一致。
- **minos 已签**：`merge_ok 32ddc18e…`（`MINOS-AUDIT-263-tests.md` = **1,856 B / `7A97CCF3…`**；绑定 `5d8f5ec`、patch `32ddc18e…`/27,740 B；`patchHash(4f69e37..5d8f5ec -- 三路径)` atlas-b 复算一致）。
- **证据精度更正（评论 6915 / 684 字符 / `exactMatch=true`，10:09）**：EXEC-SHEET 最终身份 = `48DA868A…`/4,974 B/47 L（`6D96DBFD…` 为成功前早期版本，6900 原文不改）；**清理** `build/lane-263-b1/` **66,420,508 B → 7,049,842 B（10.6%，释放 59,370,666 B**；`du -sb` 现值 7,050,541 B），记录 `CLEANUP-263-b1.md` = `A49D789F…`/4,117 B/36 L；首窗 `formal-save-backup` 实体（16,579,282 B）已删，**清单 / `SAVE-INTEGRITY` / 正式存档 0 变更记录保留**；未清理：补跑 `derived/` 356,037 B、首窗/补跑 A/B 保留子集。**关闭结论不变**，`productAcceptance=false`。
- **已 push 并关闭（Lead 决定①，09:54-09:56）**：`origin/main`（`0d288c0`，现 `6059792`）含 `5d8f5ec`；`origin/main` 三文件 blob SHA 实测 = `68B2954B…`/25,035 B、`9B60DBF5…`/31,487 B、`D7342DFA…`/27,201 B（与票面一致）；关闭评论 **6910**（1,666 字符，`exactMatch=true`）+ **PATCH state=closed**（回读 `closed_at=2026-10-23T01:55:58Z`）；**标签仍 `[6]`（未改）**。run 证据与 gate 表目录 `build/lane-263-b1/offline/20261023-0923/` 已在 **6900**。

### 13.4 #291 (B) 已签、已合入、票面已写（票保持 open，native 未跑）

- **B `--external-json-late`**：commit **`dca7c77`**（`refs #291`；`tests/alloc291/README.md` +1/−1、`tests/alloc291/tools/frida-alloc-291.py` +143/−7，合计 **+144/−8**；parent `f0530be`）。
- 身份：driver **62,879 B / `0CB60786…`**、README **2,518 B / `F5631012…`**（atlas-b 从 commit blob 实测一致）。
- 门实物（atlas-b 实测）：`offline-gate-20261023-093333/offline-gate-result.json` = **`0CF819D2…` / 5,079 B**、`receipt-skeleton.json` = **`C9C13FE5…` / 1,658 B**，**PASS 15/15、failed 0、blocked 0**；本树复跑 `offline-gate-20261023-093650` 同判（`ec54ec88…`）；mock **47/47**（`892247DE…`）、attach-smoke **19/19**（`CF6D3CA9…`，含 `wiringNegativeControl`、`extJson*Rejected`）；G14 late-json happy = `COVERED/100/100`、负控 = `UNCOVERED(no-coverage)/0/0`；`externalMonitoring` 仍 **16 字段**，收据新增 `externalMonitoringLate(-Source)`。
- 审计实物：`MINOS-AUDIT-291-b1-B.md` = **1,362 B / `832165B3…`**；addendum-R2 = **1,771 B / `77302BA4…`**（均 atlas-b 实测）。
- **`patchHash(f0530be..dca7c77)` = `ad03e6e6…`** = **minos `merge_ok` 签章值**；gate `093333` **15/15**、审计 `832165B3…`、addendum-R2 `77302BA4…`（Lead 报）。
- **票面已写（09:56）**：评论 **6912**（1,937 字符，`exactMatch=true`）—— B 语义（**stop 后**从 Stats 解析 `coverageVerdict/coveredFrames(=Stats.Samples)/samples`；`externalMonitoringSource=late-json+stats`）、gate 15/15、mock 47/47、attach-smoke 19/19、G14 正负控、`externalMonitoring` 16 字段、`productAcceptance=false`；票**保持 open**（native 未跑），标签仍 `[6]`。

### 13.5 结算（09:54-09:56）

- **push 完成（09:54）**：`SYNCED: 0d288c0 (3 outgoing commits checked)`，local=origin=`0d288c0`；**随后 docs 提交 `6059792`（§13 入库）**；顺序 `dca7c77` → `5d8f5ec` → ff `0d288c0`，与 minos 签一致；native 窗运行期按纪律**推迟到进程清零**后才做 git 网络操作（09:48 曾暂缓）。
- **票面结算**：#263 **closed**（评论 **6910** / `closed_at 2026-10-23T01:55:58Z`）；#291 评论 **6912**（票 open，native 未跑）；#248 评论 **6913**（票 open + `lane-blocked`）。
- 三条评论均 `exactMatch=true`；**无标签变更**；三票均明写 `productAcceptance=false`、不写产品通过。

### 13.6 票面待写清单（sisyphus 放行后；不提前写）

1. **#23 追 r3/r4 循环结果**：`OBSERVED(window-hotspots + combat-long-frames)`、两轮 6 数、模块归属、`UNCOVERED(timestamp-resolution/per-instant-callstack/symbol-names/managed-jit-attribution)`、`productAcceptance=false`，并**明确「不是 GC 结论」**（r3 产物已在 `build/lane-stutter/native-20261023-0958-loop-r3/`，r4 未齐）。
2. **#291 等 P1 修复签章后**写：新 agent SHA + 门 **16/16** + 负控 + 下一窗门槛。
3. **#248 补窗排期**仍待定（票面只记待定，不排期）。
- 票现状：#23 open（定稿 6896+6899）、#291 open（6912）、#248 open + `lane-blocked`（6913）、#263 closed（6910）。
- 入库纪律：**游戏运行期不 commit/push**；台账由 sisyphus 在进程归零的暂停点统一 docs-only 入库（`refs #23`）。

### 13.7 纪律与回执

- 本批票面动作**未改标签**；改写旧评论一律 PATCH + 回读 `exactMatch`（#248 本批为**新发**，不触 6877）。
- 台账 §13 已由 sisyphus 提交为 **`6059792`**（docs-only、仅本文件、+62 行）并入 main；**本条 main 指针更新为工作树改动，未提交**（等 Lead 指令）。
- 后续票面新增（r3/r4 循环结果、#291 P1 根因等）**等对应证据齐后再写**，不提前写。

## 12. #291 口径变更：改走 (B) `--external-json-late`（票面暂不写，等 B 落地）

- **问题**：`external-json` 契约要求**attach 前**已知覆盖值，而真实 Stats **只有 stop 后**才有 ⇒ 直接填 `COVERED` **等于伪造**。
- **决定（Lead）**：先落地 **(B)** —— driver 新增 `--external-json-late`（**stop 后**解析真实 Stats 再写入），**mock 正负控自证 + offline gate**，**tests-only 独立提交**（`refs #291`）；**之后 #291 native 才开窗**。
- **本轮不开 #291 窗**；**#291 票面暂不写**（等 B 落地后再记）。
- 部署件口径已统一：**`54EB31AA… / 4,356,608 B`（epoch3）**。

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

## 14. sisyphus-b 接任段（2026-10-23 10:06–，P1/P1b、循环 r5d/r6、#291 验证窗、entries 轨）

### 14.1 身份与 P1/P1b 入库

- 接手时 main=origin/main=**6059792**；**P1 commit 87d81e6**（上任 sisyphus 10:06:57 已提交，author minilead-291-b1；仅 tests/alloc291 4 文件；逐文件 SHA=agent 83F5961F…/29,924B、driver 04364D76…/63,354B、mock 4745E927…/21,162B、README 8C1D785D…/2,538B；**patchHash(6059792..87d81e6 -- src tests)=86c522d1…** = minos merge_ok；离线 gate **16/16**（result 19ECA056…/5,259B、skeleton 9A7BD99D…，failed=0/blocked=0））。10:15:23 push `6059792..87d81e6 main->main`；部署件 **54EB31AA…/4,356,608B 不变**。
- **P1b commit 59ce78e**（minilead-291-b1；parent 87d81e6；tests/alloc291 4 文件 +37/−8；agent B4058D39…/30,970B、mock E0E0350F…/21,836B、driver **31C14C4F…/63,822B**、README D7A258BC…/2,587B；**patchHash(87d81e6..59ce78e -- src tests)=35aa9b1e…** = minos merge_ok（审计 9DABC876…）；mock **54/54**（S13 非法类型+负控）、gate **16/16**（result A1862317…/5,290B、skeleton 824D709B…）、attach-smoke `probeArrayBindings=true`）。ff 合+push `87d81e6..59ce78e` ⇒ **现 main=origin/main=59ce78e**。
- follow-up 假设页 `build/lane-291-b1/FOLLOWUP-P1b-HYPOTHESIS.md`=081D8C19…/3,390B：H1 旧 agent 用非法 `'uintptr'` 作 NativeFunction 参数类型 ⇒ array 绑定 null ⇒ allocPath=none/array-abi-unavailable ⇒ created=0/errors=4/callbacks=0；修复 `size_t`+number 实参。

### 14.2 客机卡顿循环 r5d / r6

- **r5d**（native-20261023-1026-loop-r5d，/mbt、no-profiler）：combat>100ms=**129**、max=**695.490ms**、samples 164,808 / coveredFrames 20,756（330.031s COVERED）、截图 **795**、判词 `OBSERVED(window-hotspots + combat-long-frames)`；产物 ROUND-EVAL-R5.json（400A369F…/1,813B）、THREAD-MODE-COMPARE.md（476C176A…/1,002B）。
- r5 系列臂失败不计轮次：1012 INVALID(arm-failed:param)、1016 INVALID(runner-abort:STARTUP_SELECTION_TIMEOUT B)、1022 INVALID(driver-sha)。
- **/mt vs /mbt**：前 4 热点同批（ntdll!ZwReleaseSemaphore 42.303s、mono!mono_domain_finalize 8.771s、ntdll!NtWaitForSingleObject 7.822s、UnityPlayer+0x4c0d54 4.953s；第 5 名 amdenc64 基址不可靠 `UNCOVERED(module-base-inferred)`）⇒ `OBSERVED(thread-scope-consistent)`，无 divergence。
- **r6**（native-20261023-1025-r6，10×30s 分片、/mt、r6-shards）：combat>100ms=**124**、max=**1,145.472ms**、10 片 samples 合计 **149,422**（每片 ~15k、30.02s、全 COVERED）、片窗并集 coveredFrames=18,738（sisyphus-b 复算）、截图 **727**；全部 >100ms=153；片窗外长帧 **24**（combat 20）⇒ `UNCOVERED(outside-chunk-window)`；判词 `OBSERVED(slice-level-hotspots + combat-long-frames)`；片级 top 同批（ntdll!0x161e94/0x151e94、mono!0x39ec0、UnityPlayer 两偏移；无我方 DLL）。产物 R6-SHARDED-ATTRIBUTION.json/.md。
- 边界：`UNCOVERED(managed-jit-attribution / symbol-names / timestamp-resolution / per-instant-callstack / outside-chunk-window / gc-event-timeline)`；我方 DLL 不在 sleepy 模块表≠排除托管代码；不写 GC 结论；`productAcceptance=false`。

### 14.3 #291 P1 验证窗 #1–#4

- 窗#1 `native-20261023-1032-p1-window`：**INVALID(arm-failed:no-profiler-attach)** —— r4-arms 等 enemyShots>0，而 -Floors 1 的 run 50s 完成、combat.tsv 0 行 ⇒ profiler 未 attach；不计轮次。
- 窗#2 `native-20261023-1018-p1verify2`：**INVALID(arm-failed)** —— run_capture_r1.ps1 两缺陷：(a) 启动前即查 capture-profile ⇒ GATE_FAIL(no-capture-profile)；(b) `py -3.13` 经 Start-Process+Quote-Args 传给 python.exe（capture.err/profiler.err=`Unknown option: -3`）⇒ 截图与 driver 均未起；不计轮次。
- 窗#3 `native-20261023-1042-p1verify3`（P1 agent，r4-arms attach-without-combat）：GATE_PASS、attach B pid/EtG.exe、receipt **22,965B/D40984A5…**、PROFILER_EXIT=4、PREREG 360AFB1D 稳定；五值 eventsFlag=128、structPtr=0x218bdb90000、created=0、errors=4、callbacksDelta=0、eventsDelta=0；threadAttached=false；posctl allocPath=none/array-abi-unavailable、err* null ⇒ `BLOCKED(array-abi/install)`。
- 窗#4 `native-20261023-1035-p1verify4`（P1b agent）：receipt **23,675B/94758F8A…**、PROFILER_EXIT=4；五值 eventsFlag=128、structPtr=0x1ff17bd0000、threadAttached=true（attachRet/domainAfter 非空、bindings 均 true）、created=**4**、errors=**0**、allocPath=**mono_array_new(domain,eclass,n)**（sizeFromGetSize=[552]、headerBytes=488）、callbacksBefore=After=**0**、callbacksDelta=**0**、eventsDelta=**0** ⇒ **BLOCKED(profiler-callback-silent)**；按 Lead 决定不再试 ulong/H2、不再开 P1 窗，回调分发留给 #291 后续，转 entries 轨。P1 进度：安装 ABI 6 项达标（eventsFlag/structPtr/installCalled/threadAttached/bindings/created+errors+allocPath），仅回调分发未达。
- 偏差记录：`deviation(window-20-due-floors1-early-exit)`（Lead 批准）；`deviation(push-during-run)`——10:15:23 push 时窗#1 的 EtG 已于 10:15:17 起（push 不改工作树、未影响 run，如实记）。
- 工具：`r4-arms-waitsleepy.ps1` 新增 `[switch]$SkipCombatWait`（GATE_PASS 后立即 attach），**$driverSha 已钉 31C14C4F…**（85D779ED…/7,958B，ParseFile 0）；run_capture_r1.ps1 两缺陷记录，不再用于需 driver 的窗。

### 14.4 entries 轨（P1 回调静默后的替代测量）

- Lead 决定：转 entries 轨——Frida Interceptor 挂 mono_array_new/mono_array_specific（存在则含 mono_gc_alloc），只计数+时间戳、**100ms 分桶**输出 alloc-buckets.tsv；监听器显式保引用防 GC；attach 后调一次自证 count+1；driver `--track entries`（P1 失败不 abort）；一次 native 窗 `-Floors 3 -Seconds 300 -CombatCapture` + 0.5s 截图 + /mt sleepy /t=330 + driver window 300s；收口后把 124–129 个 combat 长帧时刻与 alloc 桶对齐，得 `OBSERVED(alloc-rate-vs-long-frames)` 或 UNCOVERED，不写 GC 因果。
- 状态：minilead-291-b1 离线实现中（tests/alloc291 内，含 gate/mock/attach-smoke 新门）；prometheus 原型三件（tests/alloc291/agent/alloc-buckets.js、tools/frida-alloc-buckets.py、build/lane-stutter/tools/r7-alloc-buckets.ps1）仅参考、不 commit；prometheus 自起 r7 原型窗已中止 `native-20261023-1045-r7-alloc/INVALID-aborted-deferred.json`，**不计轮次**。

### 14.5 票面与材料

- 三份票面材料（build/lane-stutter/）：TICKET-23-SUMMARY-DRAFT.md（r3/r4/r5d/r6 四轮+热点模块+UNCOVERED 边界+productAcceptance=false，不写 GC 结论）、TICKET-291-EVIDENCE-DRAFT.md（P1/P1b+窗#1–#4+BLOCKED(profiler-callback-silent)）、TICKET-248-ADDENDUM-DRAFT.md（analyzer 0d288c0 已合；src 分支 wt/248-b1@6c6224b 相对 be0046b src +32/−2 + 4 tests 未合；两轴 native+Lead 放行门槛；补窗排循环后）。atlas-c 接手写票，回 comment id。
- 票现状：#23 open（6896/6899 定稿）、#291 open（6912 + 本批材料）、#248 open+lane-blocked（6913 + 补记）、#263 closed（6910/6915）。

### 14.6 待办

- entries 轨窗（等 minilead-291-b1 新 driver SHA+gate 后由 sisyphus-b 发 GO）；#248 补窗（排循环后）；#23/#291 评论（atlas-c）；「mod 侧主线程阻塞/分配插桩」新票设计稿（Lead 审后派）。
- 入库纪律不变：游戏运行期不 commit/push；台账 docs-only 在进程归零暂停点统一入库（refs #23）。本次 §14 为 docs-only 提交。



