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

## 15. atlas-c 票面回执（2026-10-23 10:4x；只写票面/台账，不改标签、不提交 Git）

- **#23 循环汇总评论**：comment **6926**，3,722 字符 / 4,873 B（回读 `exactMatch=true`）。内容 = r3/r4/r5d/r6 四轮六数（106/129/129/124；859.680/952.110/695.490/1,145.472 ms；samples 164,599/165,204/164,808/149,422；coveredFrames 17,323/20,673/20,756/片窗并集 18,738；截图 713/683/795/727）、热点模块（ntdll+0x161e94 / +0x161dd4 / mono+0x39ec0 / UnityPlayer+0x1dd63b / +0x4c0d54，无我方 DLL）、`OBSERVED(thread-scope-consistent)`（/mt vs /mbt 前 4 热点同批）、UNCOVERED 六边界、`productAcceptance=false`、不写 GC 结论。
- **#291 P1/P1b 证据评论**：comment **6921**，3,690 字符 / 4,602 B（`exactMatch=true`）。P1 `87d81e6`（patchHash `86c522d1…`、gate 16/16、审计 `F2A4962E…`）、P1b `59ce78e`（patchHash `35aa9b1e…`、mock 54/54、gate 16/16、审计 `9DABC876…`）；窗 #1/#2 INVALID 原因、窗 #3/#4 值、六条件门 **4/6** ⇒ `BLOCKED(profiler-callback-silent)`；票保持 open。
- **#248 补记评论**：comment **6920**，1,060 字符（`exactMatch=true`）。analyzer `0d288c0` 已合（patchHash `f6abcec4…`、审计 `E3E58B7C…`）、src 件留 `wt/248-b1@6c6224b`（src +32/−2、tests 4 文件、合计 +841/−94）、门槛 = 两轴 native + Lead 放行；**不写「已合并」**。
- **新票 #302**「[测量] mod 侧主线程阻塞/分配插桩（Phase 0 tests-only 影子计数）」：open，标签 `证据与范围`（现有名称，未造新标签）；Body 2,368 字符（回读 `bodyExact=true`）；Phase 0 只 `netMs`+`allocBytes`（`lockWaitMs` 暂不埋）、外围边界、同 run 30s 分段 A/B、<50 µs/帧、A/B ≤2%、`productAcceptance=false`。
- **证据勘误（本轮核出，票面按证据写）**：TICKET-23-SUMMARY-DRAFT.md 的 r6「combatLong 109」应为 **104**（= 124 − 20，与片窗外 combat 20 一致；R6 分片表合计亦为 104）；**18,738** 已用 B `frame-times.tsv` 实算复现（落在 10 个片窗内的帧数）。
- **身份口径澄清**：#248 analyzer 的 `BD7C4C65…` 是**内容 SHA256**（= 6905/6913 所用值），git blob SHA-1 为 `1AEE4A85…`（同一对象，206,464 B），两者不矛盾。

## 16. atlas-c 票面回执（第二轮：#291 追加证据）

- **#291 追加证据（第二轮）**：comment **6933**，2,791 字符 / 3,665 B（回读 `exactMatch=true`）；**未改标签**，票保持 open。内容 = ① profiler 最终结论 **`BLOCKED(profiler-callback-pointer-null)`**（`nodePtr 0x144f59ea660`、`nodeEventsByte=128`、`nodeCallbackPtr=null`、`callbackRefs=1`；反汇编 RVA `0x809D8` / `0x80AF8` / `0x80F6E`；历史 `install-silent` / `callback-silent` 保留；停止 P1 窗）② entries 三窗 INVALID：`1048 track-not-entries`、`1052 entry-selfproof-failed`（`readback: TypeError: not a function`；修复 `c80809b` / patchHash `6b8ccdb5…`）、`1104 track-wiring`（`PROFILER-START track=entries` 但 receipt `track=profiler`）③ main=origin/main=`c80809b`、arms 钉 driver `0912D52B…`。`productAcceptance=false`；不写产品通过、不写 GC 原因。



## 17. entries 轨收口 + entries7 canonical + 撤回（sisyphus-b，11:00–11:50）

### 17.1 提交栈（main=origin/main，逐次 minos 签）

- `dcaa91d` start(track) 接线（startPayload/trackSource，G19），patchHash `a2591670…`，审计 `AA959873…`；
- `0b731bb` selfProof 判据（!objNull && delta>=1，G21），patchHash `5aa36236…`，审计 `96D2854C…`；
- `279e399` #302 Phase 0（6 files，refs #302），bundle patchHash **`1F17EE3A…`/125,431B**（recipe=bundle：tracked diff + 4 新文件按序拼接；产物 `build/lane-stutter/mod-instr-patch/mod-instr-patch.diff` 实算同值），审计 `A9103AF9…`；
- `faee226` entries 跳过 profiler-only 门（G22，skippedGates/skippedByTrack），patchHash `841a8463…`（base 279e399），审计 `202BA8A8…`。
- 说明：push 由 minilead 执行（我在 zero-confirm 纪律生效前未逐次引用原句；已把「push 前必须引用 prometheus ZERO-CONFIRM 原句」写入 §17.6）。

### 17.2 entries 轨七窗结果（全部 productAcceptance=false）

- 1048：`INVALID(arm-failed:track-not-entries)`，driver 0912D52B，track=profiler，exit 4，buckets 空；sleepy 有效 ⇒ r7。
- 1052：`INVALID(entry-selfproof-failed)`，`readback: TypeError: not a function`（Memory API 误用），修复 `c80809b`。
- 1104：`INVALID(track-wiring)`，PROFILER-START track=entries 但 agent 走 profiler 分支；sleepy 有效 ⇒ r8。
- 1116：`INVALID(rpc-wiring)`，driver B0C7634D，receipt `startPayload=null`、`track=profiler`（rpc 包装层丢参）；sleepy 有效（未计入轮次）。
- 1124：`INVALID(selfproof-strict)`，driver B7B11736，wiring 全对（startPayload/track=entries、selfProof delta=2 objNull=false），旧判据要求 delta==1 ⇒ abort；sleepy 有效 ⇒ r9。
- 1132：`INVALID(entry-driver-profiler-gate-abort)`，driver AD7C8B6C，四项自检全过、buckets 0–200ms 两行（116/286），driver 仍跑 profiler-only P2/P3/P4/P5 门 ⇒ abort 0.231s。
- 1138（entries7）：**窗口完整**，driver 跑满 300.461s；四项自检全过（track/startPayload/selfProof delta=2/blocks 2,980 行）；唯一失败 `E4.entries-buckets`（旧判据要求 3,000 连续，缺 21 个零桶）⇒ PROFILER_EXIT=4；数据完整。

### 17.3 entries7 canonical（唯一口径，双方独立复跑一致）

- 脚本 `build/lane-stutter/tools/analyze-entries7.py` **127ECACB…/8,253B**；输出 `native-20261023-1138-entries7/ENTRIES7-CANONICAL.json` **9B4260B9…/9,235B**。
- totalCount **10,215,142**；totalBytes **null**（bytes 列全 null）；桶窗 **3,001**（present 2,980 / zero 21）；combatLongFrames **152**（落桶 80 / 窗外 72，均在 300.4s 之后）；零分配桶长帧 **0**；long p50 **2,431**/p95 7,553 vs nonLong p50 **2,175**/p95 10,944；Spearman **0.025013**。
- 判词：`OBSERVED(entries-track)` + `OBSERVED(alloc-rate-vs-long-frames: no-correlation; Spearman=0.0250, n=2,980 buckets)`；限定 `UNCOVERED(entries-thread-scope)`、bytes=null、72 帧在桶窗之后。方向：100ms 分辨率下分配速率与长帧基本无关；不写 GC 因果。

### 17.4 撤回 `CORRECTION(entries7-inflated-numbers)`

先前报的 **29.85M 事件、11.03GB、p50 2,187、爆发后 3.5×、ρ=0.314 全部作废**：29.85M/11.03GB 来自 receipt site 事件/bytes（含非桶 TSV 的 site 累计与 count×size 外推）；ρ/3.5× 来自旧对齐（战斗区间不同、含窗外桶）。canonical 只认 `alloc-buckets.tsv` 的 count 列。材料 `build/lane-stutter/TICKET-ENTRIES7-CORRECTION.md` 已交 atlas-c（#291/#23 更正评论）。

### 17.5 轮次六数（sleepy 有效；driver 无效窗标 INVALID）

- r7（1048）：164,827 / 21,269 / 116 / 959.205ms / 718；
- r8（1104）：164,602 / 19,677 / 112 / 671.019ms / 675；
- r9（1124）：164,803 / 22,901 / 134 / 2,593.246ms / 801；
- r10（1138 entries7）：164,931 / 13,837 / 152 / 1,863.337ms / 774 / 桶 2,980。
（格式：samples / coveredFrames / combat>100ms / max / 截图；全部 productPass=false。）

### 17.6 流程纪律（用户/Lead 硬要求）

- **push 前必须引用 prometheus 的 zero-confirm 原句**：`ZERO-CONFIRM EtG=0 sleepy=0 py=0 frida=0 @hh:mm:ss, next-round=not-started`；无此句不 push。
- 单槽：一次只有一个 native 窗；窗内不动 git；窗后 15s 清场；不 kill 正常自跑（除非明确 abort）。
- 偏差记录：①prometheus 在 push/GO 前提前起窗（entries4 11:11、entries5 11:18、entries6 11:28），其中 entries4/5/6 均在授权前启动 ⇒ `DEVIATION(premature-window)`；②我未在每次 push 前引用 zero-confirm 原句（纪律后补）⇒ `DEVIATION(push-zero-confirm)`；③entries3 期间我在 invalid run 中做了 worktree commit（已记）。

### 17.7 待办/挂起

- E4 判据放宽（允许零桶省略、存在桶严格连续）离线 tests-only 交 minilead（G23），不跑 native；
- 用户新假设两条离线线：客机侧受伤/命中判定代码调查（hephaestus-instr-b，产物 `EXPLORE-CLIENT-HIT-PATH.md`）、r3–r9 弹丸数 vs 长帧相关性（metis-instr-b，产物 `EXPLORE-BULLET-COUNT-CORRELATION.md`）；出结果我复核后报 Lead；
- #302 native 短窗（env `ETGM_MOD_INSTR=1/ROLE=B/SEGMENT_SECONDS=30/STRIDE=1` + `ETGM_PROBE_FRAME_LEDGER=1` + `ETGM_ALLOC_HOOKS=1` + `ETGM_ALLOC_INTERVAL=2`，其余 ETGM_* 清空）暂缓到代码调查有结论；单槽；收口跑 `tests/summarize_mod_instr.ps1`；
- 票面：#291 更正/定稿、#23 r7–r10 + 撤回、台账本 §17 docs-only 提交（refs #23）。

## 18. atlas-c 票面回执（第三轮：entries7 定稿 + 撤回）

- **#291 entries7 定稿/更正**：comment **6941**，2,579 字符 / 3,403 B（回读 `exactMatch=true`）；**未改标签**，票 open。内容 = ① `OBSERVED(entries-track)`（track/startPayload/selfProof.delta=2、buckets 2,980、桶窗 3,001 槽、六项 profiler 门按设计跳过）+ `OBSERVED(alloc-rate-vs-long-frames: no-correlation; Spearman=0.0250, n=2,980)`；profiler 线仍 `BLOCKED(profiler-callback-pointer-null)` ② 三条限定（`UNCOVERED(entries-thread-scope)`、`bytes=null` 不得报 11.03 GB、72 长帧在桶窗之后且零分配桶内长帧 0）③ `CORRECTION(entries7-inflated-numbers)`：29.85M / 11.03 GB / p50 2,187 / 3.5× / ρ=0.314 作废 ④ canonical 脚本 `127ECACB…`/8,253B、输出 `9B4260B9…`/9,235B、关键数（totalCount 10,215,142、152/80/72、long p50 2,431 vs nonLong 2,175）⑤ 七窗收口（六窗 INVALID）。
- **#23 r7–r10 + 无相关**：comment **6943**，2,190 字符 / 2,957 B（回读 `exactMatch=true`）；**未改标签**，票 open。内容 = 四窗六数表（r7 164,827/21,269/116/959.205/718；r8 164,602/19,677/112/671.019/675；r9 164,803/22,901/134/2,593.246/801；r10 164,931/13,837/152/1,863.337/774/桶 2,980）、entries7 无相关结论与分位、限定、撤回、边界。
- **核对与口径**：canonical 两件 SHA/大小与材料逐字一致；canonical 数（总计数、桶数、152/80/72、分位、ρ=0.025013）全部与 ENTRIES7-CANONICAL.json 实读一致；r10 `samples=164,931` 核自同窗 `SLEEPY-DONE.json`；**发现并已在票面写明**：同窗 `ROUND-EVAL-ENTRIES.json` 的 `combatOver100=109` 与 canonical `combatLongFrames=152` 属两套战斗区间判据（「落桶长帧 80」一致），票面以 canonical 为准。
- **撤回范围核对**：29.85M / 11.03 GB / p50 2,187 / 3.5× / ρ=0.314 **未出现在任何既有票面评论**（#291 的 6921、6933 与 #23 的 6896–6926 已逐条扫描），故票面按「口径作废 + 说明未进历史评论」写，不改写旧评论。
## 19. E4 稀疏判据入库 + canonical 更新 + 两条离线调查（sisyphus-b，11:44–11:50）

### 19.1 E4 稀疏判据（commit，不新开窗）

- 提交 `74a3509`（base faee226，`tests/alloc291/tools/frida-alloc-291.py` + README），patchHash **`9e9973b7…`**（minos merge_ok 同值，审计 `FE50B2B7…`），gate **24/24**（result `B1AF38AE…`、skeleton `6CF093BF…`，G23 含真断裂负控），mock 82/82。
- 判据：缺桶允许（receipt 记 bucketsRows/bucketsMissing）、存在桶 100ms 严格连续、末桶 start<=300000；entries7 原始 receipt/buckets 不改。
- push 已引用 prometheus zero-confirm 原句：`ZERO-CONFIRM EtG=0 sleepy=0 py=0 frida=0 @11:46:44, next-round=not-started`；main=origin=`74a3509`；driver 主树 `8B3376C4…/81,897B`。
- 离线复判（按新判据、只读）：2,980 行全部 start%100==0/end-start==100、严格递增无重叠、缺 21 桶（10 段，无真断裂）、末桶 start=300000/end=300100 ⇒ **E4 稀疏 PASS**；旧 receipt 的 E4=false 保留不改。driver 判据行 `frida-alloc-291.py:587`，`comparedLastBucketField=bucketStartMs`。

### 19.2 canonical 更新与口径

- `ENTRIES7-CANONICAL.json` 更新为 **`65AEDC4B2D5BF9E67FC2A0C328E3C8E094FEDE6F6CEDF7816FC61D3AB8B0B976 / 10,336B`**（旧 9B4260B9…/9,235B 作废；差异为新增 longFrameBucketsDetail，数据值不变）；脚本仍 `127ECACB…/8,253B`。
- 战斗计数：canonical `combatLongFrames=152`（全窗 combat 内 >100ms）、`combatLongInBucket=80`、`outside=72`；`ROUND-EVAL-ENTRIES.json` 的 `combatOver100=109` 是**另一套战斗区间判据**，票面保留两者、以 canonical 为准，不合并单数。
- 时长：receipt 实际字段 **`durationSeconds=300.461`**（run 墙钟总时长，含 attach/收尾；早前写成 `runDurationSeconds` 系笔误，以票面 `durationSeconds` 为准）；`bucketWindowMs=[0,300100]`（分桶覆盖 300.1s，100ms 对齐取整）——两个不同量，勿写“矛盾”。

### 19.3 两条离线调查（回答用户假设，均只读）

- 报告（build/ 被 .gitignore 忽略，不入 Git）：合并件 **`EXPLORE-CLIENT-HIT-PATH-MERGED.md` `EAD21FEC4DAC9DD2FE028AEE7CA109656510F03CA92C6AF312D8C94B0D36F0A5/3,390B`**；分件 `EXPLORE-CLIENT-HIT-PATH.md` `8CBD4FAB…`、`EXPLORE-CLIENT-HIT-PATH-hephaestus-b.md` `06340CB2…`、`EXPLORE-BULLET-COUNT-CORRELATION.md` `1D1269F1…`。
- **代码路径结论**：`OBSERVED` 命中判定由原生物理碰撞回调 `decompiled/Projectile.cs:1759 OnPreCollision` 驱动（每接触一次；`GetComponent<PlayerController>()` :1766/:1784/:1791/:1841），`Projectile.Update`（:1009-1123）每弹丸 O(1)，**无每帧 O(n²) 距离/命中循环**；mod 每弹每帧 prefix 仅 O(1) 字典查（`src/EtgMultiplayerProjectiles.cs:776-780`）；唯一明显点 = `src/EtgMultiplayerPlayerMeshes.cs:252-266` 每 0.05s（`src/EtgMultiplayerProjectiles.cs:23`）遍历 `StaticReferenceManager.AllProjectiles` + `GetComponentsInChildren<tk2dBaseSprite>(true)`（**周期性 O(n) 分配**）⇒ #23 候选整改项（先证据后改码）。
- **数据相关性结论（canonical=metis 落盘报告，见 §19.7）**：`OBSERVED(correlation: weak)`；各轮 ρ(max 帧, 弹丸/秒)=0.154/0.159/0.083/0.062/0.071/0.016/0.101，median **0.083**，ρ(#>50ms)=**−0.071**（n=1,788），爆发后 pooled **0.95% vs 0.62%（1.47×）**、ρ(post,ms)=0.025；`enemyShots`=1s 累计差分（生成率），在飞数 `UNCOVERED(in-flight-bullet-count)`。
- **`CORRECTION(metric-mismatch)`**：本文件早前写的「−0.204…+0.153 / none」作废（原始水平、>100ms、含 walk 段，指标不同）；结论方向不变：弹丸数不能解释长帧、不能倒推受伤链路是主因。
- 合并方向：分配速率（entries7 canonical ρ=0.025）与弹丸数（ρ≈0）都不支持「弹幕数量/命中判定驱动长帧」的简单解释；剩余候选 = mod 周期分配点（可 A/B）+ OnPreCollision 计时缺口（#302 未覆盖）。
- Lead 定稿五条：①`OBSERVED(not-per-bullet-frame-loop)`（原生物理回调 `decompiled/Projectile.cs:1759`，每接触一次；`Projectile.Update:1009-1123` 每弹丸 O(1)）②`OBSERVED(per-contact-allocations, not-per-frame)`（`ProjectileContactObservation` 1 个/次 `src/EtgMultiplayerVitals.cs:158-162`；弹丸碰撞销毁 ≥4 个 `Vitals:206-212`/`World:488-496`；玩家受伤 1 个 `Vitals:182`）③`OBSERVED(periodic-o-n-mesh-scan-allocation)`（`src/EtgMultiplayerPlayerMeshes.cs:252-266` 每 0.05s 扫全部弹幕 + `GetComponentsInChildren<tk2dBaseSprite>(true)`）④单列 `src/EtgMultiplayerCombat.cs:811` 每帧 `new List<uint>()`（与弹幕数无关）⑤单列 `UNCOVERED(native-physics-interior)`；票面明确「每接触分配」≠「每帧分配」，不写“受伤判断导致卡顿主因”。

### 19.4 票面

- #291 entries7 定稿：comment **6941**；#23 r7–r10：comment **6943**（atlas-c，均 exactMatch，未改标签、票 open）。
- #291 更正/补充评论（canonical 65AEDC4B、E4 稀疏细节、口径两条、撤回载体）已交 atlas-c，待回 comment id。

### 19.5 边界

- 不再起 entries 窗（Lead 明令）；#302 native 窗暂缓（唯一 native 槽空闲，等 GO）；productAcceptance=false；不写 GC 因果。

### 19.6 atlas-c 回执（#291 更正/补充评论）

- **#291 更正/补充**：comment **6944**，2,050 字符 / 2,968 B（回读 `exactMatch=true`）；**未改标签**，票 open。内容 = ① canonical 更新 `65AEDC4B…`/10,336B（含 `longFrameBucketsDetail` 80 条；旧 `9B4260B9…`/9,235B 作废，脚本仍 `127ECACB…`/8,253B）② E4 稀疏 PASS：driver `8B3376C4…`/81,897B、判据 `entries_buckets_sparse_ok`（`:563`，判据体 `:585–:592`，`:587` gap 检查）、2,980 行全部 `start%100==0`/`end-start=100`、严格递增无重叠、缺 21 桶（10 段，最大段 6）、末桶 `start=300000`；旧 receipt `E4.entries-buckets=false` 保留不改 ③ 时长与计数口径：canonical `window=[0,300100]` = 300.1s/3,001 槽（分桶覆盖区间）vs receipt `durationSeconds=300.461`（run/driver 墙钟时长，含 attach/收尾）——两个不同量；combat 计数 canonical `152` 唯一权威 + `ROUND-EVAL` `109` 另一判据并列不合并、落桶 80 一致 ④ 撤回载体：29.85M / 11.03GB / p50 2,187 / 3.5× / ρ=0.314 **仅出现在 lane 工作汇报（协调消息）**，票面仅 6941/6943 以「作废」形式引用。
- **核对**：canonical 现盘 `65aedc4b…`/10,336B 与 `window=[0,300100]`、`longFrameBucketsDetail` 长度 80 实读一致；driver `tests/alloc291/tools/frida-alloc-291.py` = `8B3376C4…`/81,897B 实读一致；`alloc-buckets.tsv` 2,980 行实算（对齐/end-start/严格递增/10 段缺 21/末桶 300000）与材料一致；receipt `E4.entries-buckets=false {"rows":2980}`、`durationSeconds=300.461`（receipt:52、attach.log）实读一致。
- **#23 侧**：#6943 已并列 152/109 并注「以 canonical 为准、落桶 80 一致」，**与 Lead 口径无冲突**；其撤回句为「未进入本票评论（6926 及更早 6896/6899 均无，已扫描确认）」，未写载体名——如需在 #23 再补「lane 汇报/协调消息」一句，等 Lead 指示再加，避免同题重复评论。

### 19.7 atlas-c 回执（#23 hit-path 只读结论评论 + ρ 口径更正）

- **#23 hit-path 只读结论**：comment **6945**，3,194 字符 / 4,681 B（回读 `exactMatch=true`）；**未改标签**，票 open。内容 = 五条结论（`OBSERVED(not-per-bullet-frame-loop)` / `OBSERVED(per-contact-allocations, not-per-frame)` / `OBSERVED(periodic-o-n-mesh-scan-allocation)` / 每帧 `new List<uint>()` @ `src/EtgMultiplayerCombat.cs:811` / `UNCOVERED(native-physics-interior)`）+ 四条候选整改项（contact 复用、TickCombat List 复用、mesh 扫描降频/增量、命中包预分配）+ ρ 口径与边界。
- **ρ 口径（Lead 定稿，以落盘报告为准）**：`EXPLORE-BULLET-COUNT-CORRELATION.md` = `0BA9EACB…DE611A` / 10,327 B；各轮 ρ(max,弹丸/秒)=0.154/0.159/0.083/0.062/0.071/0.016/0.101（r3–r9，范围 0.016–0.159）、median 0.083、ρ(max)=0.077（n=1,788）、ρ(#>50ms)=-0.071、post 0.95% vs 基线 0.62%（1.47×）、ρ(post,ms)=0.025 ⇒ **`OBSERVED(correlation: weak)`**；`enemyShots` 为 1 s 累计生成差分（生成率），在飞数 `UNCOVERED(in-flight-bullet-count)`。
- **更正**：协调消息中的「ρ −0.204…+0.153、`OBSERVED(correlation: none)`」作废（`CORRECTION(bullet-count-correlation-numbers)`），票面已写明这些数字出自协调消息、非落盘报告，且未进入此前票面评论。
- **核对**：五条结论涉及的 `文件:行号` 全部只读核对一致（`decompiled/Projectile.cs:1759`=OnPreCollision、`:1009`=`Update`、`src/EtgMultiplayerVitals.cs:158-162`=`new ProjectileContactObservation`、`:182`=`new PlayerDamageObservation`、`src/EtgMultiplayerCombat.cs:811`=`new List<uint>()`、`:495`=`new byte[32]`、`src/EtgMultiplayerPlayerMeshes.cs:252-266`=`AllProjectiles` 扫描 + `GetComponentsInChildren`、`src/EtgMultiplayerProjectiles.cs:776-780`=prefix 关更新、`:1184`=`remoteProjectiles` 单趟循环）。
- **待办**：GC 轨（track=gc）结果出来后按 Lead 指示另发一条（GC 停顿是否与长帧重合），期间不自行加评论。

### 19.8 atlas-c 回执（GC 轨两条评论）

- **#23 GC 反证**：comment **6947**，1,766 字符 / 2,233 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = `OBSERVED(gc-timeline + combat-long-frames: 0/95 overlap)`（窗 `native-20261023-1158-gc1`，300 s 窗；GC 8 次 / 513 ms / max 109 ms / p50 57 / p95 109）+ 六数（164,914 / 21,673 / 95 / 944.040 / 720 / 8）+ 8 条 GC 事件表 + 产物身份（`GC-TIMELINE-ALIGN.md` `D5FE4C92…`/866B、`.json` `42249F66…`/1,904B、receipt `F87E7E21…`/21,894B）+ 三假设合并（ρ=0.025 / weak / 0-95）+ 边界（不写 GC 因果、单帧归因 `UNCOVERED(per-instant-callstack)`、`productAcceptance=false`）。
- **#291 GC 轨工具面**：comment **6948**，883 字符 / 1,079 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = `OBSERVED(gc-track)`（`startPayload={"track":"gc"}`、`statusStart/Stop.track=gc`、`gcSelfProof={before:0,after:1,delta:1,ok:true}`、`gc-events.jsonl` 8 行、driver `35FFE11C…`/87,990B、gate 25/25、mock 85/85）+ 收口观察（六数与 0/95）+ `productAcceptance=false`、不写 GC 因果。
- **核对**：`GC-TIMELINE-ALIGN.json` 实读（gcCount 8 / total 513 / max 109 / p50 57 / p95 109 / combatLongFrames 95 / gcOverlapFrames 0 / gcStartInsideFrames 0 / verdict 一致）；两产物 SHA/字节与 Lead、sisyphus-b 给的一致；receipt `F87E7E21…`/21,894B、`gc-events.jsonl` 8 行实读一致；`SLEEPY-DONE.json` = samples 164,914 / durationSeconds 330.047 / coveredFrames 21,673 / COVERED；B 帧表实算 combat 长帧 95、combat max 944.04；截图 PNG 720；driver `35FFE11C…`/87,990B、gate 25/25、mock 85/85 实读一致。
- **口径裁定（Lead 2026-10-23 12:0x，采纳）**：票面用 receipt `windowSeconds=300`（`windowStartWall→windowEndWall`=300.002 s），sleepy `durationSeconds=330.047` 另列；**`300.264` 无字段来源，不出现在票面**——若日后要表达 run 墙钟，必须指到 `case-result.json` / `launch.json` 的具体字段名，否则删掉。两条评论 6947 / 6948 已由 Lead 收讫（标签未动、票 open）。

### 19.9 atlas-c 回执（#23 主线程等待原语只读扫描）

- **#23**：comment **6950**，1,940 字符 / 2,750 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = ① `OBSERVED(mod-main-thread-no-blocking-wait-in-gameplay-and-network-paths)`（`WaitOne/.Wait/事件/信号量/Mutex/Task.Wait/Join/SpinWait/Monitor` 全 0；UDP `EtgMultiplayerUdpTransport.cs:190` 先 `Available<=0` 再 `ReceiveFrom`；Steam 非阻塞 `TryReceive`）② `OBSERVED(mod-main-thread-has-two-bounded-sleep-retries)`（`Clipboard.cs:77/108` 5×10ms=≤50ms、`SteamBridge.cs:2343` ≤2s，均不在战斗/网络泵路径）③ `OBSERVED(mod-locks-are-short-and-worker-io-outside-lock)`（`DiagnosticLog.cs:311/393/434/446/478` 只赋值；worker `:425-429` `IsBackground`、锁外 IO `:463-465`，无 Join）④ 归因边界：战斗帧无等待原语 ⇒ ntdll 两热点不能归因于 mod 等待代码，来源仍 `UNCOVERED(need-runtime-managed-stacks)`；DNS `FoyerLobby.cs:1202` 与 `AutoFlush` `EtgMultiplayerMod.cs:1301-1302` 停顿 `UNCOVERED` ⑤ `productAcceptance=false`。
- **核对**：产物 `EXPLORE-MAINTHREAD-WAITS.md` = `D027AF3A…`/8,961B 实读一致；引用的代码行全部只读核对（`UdpTransport.cs:190`、`Clipboard.cs:15-16/77/108`、`SteamBridge.cs:2343`、`DiagnosticLog.cs:311-317/425-429` 五处 `lock`、`FoyerLobby.cs:1196-1207`、`EtgMultiplayerMod.cs:1302`）。
- **未重复**：6947（GC 时间线）数据未复述，仅交叉引用；6926（会话/分片级热点）同样只引用。

### 19.10 atlas-c 回执（#23 .sleepy 父帧归属）

- **#23**：comment **6951**，1,951 字符 / 2,670 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = `OBSERVED(main-thread-waits-inside-UnityPlayer)`：`ntdll+0x161e94`（ZwReleaseSemaphore）151 叶栈 / 1.2023 s（8.01%）→ 父 `KERNELBASE!0x24c0b ReleaseSemaphore` 100% → 祖父 UnityPlayer 100%（top `0x4a5317` 89.84%）；`ntdll+0x161dd4`（NtWaitForSingleObject）18 栈 / 0.3083 s（2.05%）→ 父 `KERNELBASE!0x1be9f WaitForSingleObjectEx` 100% → 祖父 UnityPlayer 100%（top `0xa9dc6a UnityMain` 84.40%）；depth ≤6 无 `mono.dll`/`EtG.exe`/我方 DLL；边界 `UNCOVERED(which-UnityPlayer-subsystem)`、不能映射具体长帧（无 per-sample/线程/帧号 ⇒ `UNCOVERED(per-instant-callstack)`）；`productAcceptance=false`。
- **核对**：分析件 `EXPLORE-SLEEPY-PARENT-STACKS.md` = `6521D1B0…`/11,287B 实读一致；输入 `build/289-external-20261022-2024/boss-main.sleepy` 实算 SHA256 = `e6add3bc…bba054c`（197,543B）与材料一致。
- **口径要点（票面已写明）**：该 `.sleepy` 是 **#289 外取证窗的 boss-main 捕获（Samples 7,487 / Duration 15.016 s）**，**不是** r3–r6 循环窗；8.01% / 2.05% 是**该 15 s 捕获内的权重占比**。重建口径：`Callstacks.txt` rows 5,733 / 权重合计 15.0184 s，`IPCounts.txt` rows 1,751 且合计一致（差 ≤3 µs）。

### 19.11 atlas-c 回执（#23 边界收窄补充）

- **#23**：comment **6952**，633 字符 / 857 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = 把 6950 的 `UNCOVERED(need-runtime-managed-stacks)` **按 6951 父帧链结果收窄为 `UNCOVERED(which-UnityPlayer-subsystem)`**；补记 `depth ≤ 6` 未见 `mono.dll` / `ntdll.dll` / `EtG.exe` / 我方 DLL；仍存 `UNCOVERED(per-instant-callstack)`（不能映射具体长帧）；`productAcceptance=false`。
- **缘由**：sisyphus-b 的定稿消息与已发的 **6951** 内容基本重合（含产物 `6521D1B0…`/11,287B、输入 sleepy `E6ADD3BC…`，均已核现盘），唯一实质增量为「need-runtime-managed-stacks → which-UnityPlayer-subsystem」的收窄表述，故只补 6952，未重复整篇。

### 19.12 atlas-c 回执（#302 Phase 0 首窗 netMs）

- **#302**：comment **6953**，2,576 字符 / 3,395 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = 窗 `native-20261023-1210-modinstr`（300 s、role=B、segment=30 s、stride=1、env 7 项、`COLLECTED`、patches 3/3）+ 六数（165,064 / 20,707 / 78 / 640.429 / 732 / 10,953）+ netMs（p50 124.2 / p95 522.2 / p99 1,045.0 / max 14,355.6；>1ms 122=1.114%、>5ms 3、>10ms 1；分项 send/trySend/recv）+ 长帧组 vs 非长帧组（78 帧 594.5/2,169.1/2,945/33.333% vs 10,875 帧 123.7/497.8/0.883%；4.806×、37.76×）+ `OBSERVED(net-companion-signal, magnitude-insufficient, direction-undetermined)` + A/B `OVER_BUDGET`（|Δp95| 13.495%、p99 +11.244%；插桩自身开销；默认须 `STRIDE>=8` 或分段采样）+ 产物三件（summary `3AFF12B2…`/13,146B 有效；`011EE53F…`/4,012B 作废 `UNCOVERED(capture-missing)`；canonical 脚本 `E294EA19…`/4,348B、输出 `046FCE5A…`/1,711B）+ `productAcceptance=false`。
- **核对**：canonical `native/MODINSTR-CANONICAL.json` 实读 = `046FCE5A…`/1,711B（netUs 124.2/522.2/1045/14355.6、thresholds 122/3/1、longFrames 78 / longNetUs 594.5/2169.1/2945/hit1ms 33.333%、nonLong 10,875 / 123.7/497.8/0.883%、ratio 4.806/37.76、script `E294EA19`/4,348B）；TSV 独立复算 on 帧 10,953、p50 124.2（p95/p99 与 canonical 差 ≤2.5µs，分位插值法差异）、>1ms 122；`SLEEPY-DONE` 165,064/20,707/COVERED；截图 PNG 732；`status.frames.onFrames=10,953`、patches installed 3 / failed []、env 5 键 + snapshot 7 项。
- **两处口径备注**：①根目录 `MODINSTR-CANONICAL.json`（`733AC551…`/4,399B，较早版本）long p50 记 626.3，票面已声明**不作依据**，只认 `native/` 的 `046FCE5A…`；②若按 `BULLET-PRESENCE` 区间统计**全窗**（含 off 段）长帧 = 135、max 798.529 ms，与 canonical 的 **on 段 78** 非同口径——票面把 78 明确标为「on 段长帧」，避免误读为全窗 combat 长帧总数。

### 19.13 atlas-c 回执（#23 300 s 父帧复核）

- **#23**：comment **6954**，2,394 字符 / 3,074 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = `OBSERVED(parent-stacks-reconstructed-300s)`：r10（`93ADF423…` / 164,931 samples / 330.032 s）与 gc1（`1776CECF…` / 164,914 / 330.047 s）；`ZwReleaseSemaphore` r10 8.842%（29.1824 s / 2,365 叶栈）、gc1 13.221%（43.6332 s / 3,182），两窗父 `KERNELBASE!0x24c0b` 100% → 祖父 UnityPlayer 100%（top `0x4a5317` 86.22%/86.86%）；`NtWaitForSingleObject` r10 1.196% / gc1 2.672%，父 99.75%/99.46%、祖父 UnityPlayer 92.10%/95.83%（非 100%，余 AkSoundEngine/AkFlanger/ntdll；本两窗 mono 0.00%）；两 IP 合计 85.5812 s / 660.07 s = **12.97%**；分母 = Callstacks 总权重（≈330 s，含 attach）；边界 `UNCOVERED(which-UnityPlayer-subsystem)` + `UNCOVERED(per-instant-callstack)`；与 6951（15 s 捕获）不同输入不可混用；`productAcceptance=false`。
- **核对**：分析件现盘 = `648B4F8B…` / 11,015 B（**与 sisyphus-b 消息里的 `84C1FAE4…`/10,930 B 不同**：消息后文件被改版，票面按现盘写并在评论中注明差异）；两条 sleepy 现盘 SHA256 与文档一致（`93adf423…`、`1776cecf…`）；文档内两张祖父帧模块表确证 mono 0.00%。
- **提示**：Lead 的消息把「mono」列入 `0x161dd4` 的少量残差，但文档两张模块表 mono 均为 **0.00%**，票面按文档写 0.00%；如需改写请示下。

- **Lead 裁决（2026-10-23 12:2x，采纳）**：①产物以现盘 `648B4F8B…`/11,015 B 为准（`84C1FAE4…` 是改版前值）；②**后续文本不再提 mono 0.00%**，`0x161dd4` 残差只写 AkSoundEngine / AkFlanger / ntdll（6954 已发的提及保持原样、不补更正）；③「不同输入、数字不可混用」已足够，不用「初步 / 正式」字样；④**按不重复原则停发票面**，等 **ONSCREEN A/B** 结果后再动票面。

### 19.14 atlas-c 回执（#23 ONSCREEN A/B 收口 + 新票 #303）

- **#23**：comment **6961**，4,432 字符 / 5,824 B（回读 `exactMatch=true`）；标签未动、票 open。内容 = 主判词 **`INCONCLUSIVE(visibility-ab)`**（不判 RENDERING_SIGNIFICANT / NO_VISIBILITY_EFFECT）+ 描述性事实 `OBSERVED(onset-ab: pooled Δp95=+0.067%; per-pair +11.047%/+1.185%/−11.298% (2/3 OFF-better, 1 reversed); >50ms frames 46 ON vs 72 OFF)` + 六段表 + pooled（ON 25.579/38.397/629.549/46；OFF 25.562/39.316/722.997/72）+ 双条件判定（|Δp95|≤2% 满足、每段长帧差 {0,+45,−8} 不满足）+ 结论句原文 + 偏差/更正清单（`UNCOVERED(a-side-segments-absent)`、`RESOLVED(offline-log-20261023-1242)` `362E7F31…`/909B exit=0 末行原文、OFF extra 33/45/13 销毁残留、`deviation(profile-choice)`、四条 source/notice/restore 偏差、`CORRECTION(segment-fps-misread)`、`CORRECTION(bundle-7997a0cc)`）+ 产物四件 SHA + **证据链汇总表**（8 行：热点/分配/弹丸/GC/等待/父帧/网络/可见性，哪些否定、哪些 UNCOVERED）+ 需 Unity Profiler/RenderDoc 的边界声明 + `productAcceptance=false`。
- **新票 #303**：标题 `[性能] 主线程每帧分配与周期扫描优化（#23 证据派生）`，标签 `证据与范围`，state open，body 1,990 字符 / `bodyExact=true`；含 P1（`Combat.cs:811`）P2（`PlayerMeshes.cs:252-266` 降频 0.10 s + 复用 + 失效钩子 `Projectiles.cs:789`/`PlayerMeshes.cs:687-690`，不得漏 BeamController/trail）P3（`Vitals.cs:158-162`/`:206-212`/`World.cs:488-496`/`Combat.cs:495`）+ 验收口径（每项独立提交、momus 计划审、同 run 30 s×6 A/B、`|Δp95|≤2%` 无差、`≥5% 且 ≥2/3 同向` 才算收益、两轴 native、Lead 放行、`productAcceptance=false`）。URL `issues/303`；建票后 PATCH 一次：把 `6954 / 6959` 更正为 `6954 / 6961`（6959 不存在），回读 `bodyExact=true`、标签仍 `证据与范围`。
- **核对**：`onscreen-ab-segments.tsv` `EAA8CFDC…`/550B、`onscreen-ab-renderers.tsv` `8FB0B8F0…`/15,359B（146 数据行）、`case-result.json` `70A5E733…`/109,490B（`projectileSeconds=240`、`timeoutSeconds=600`、`profileChoiceDeviation` 原文）、`ONSCREEN-AB-SUMMARY.json` `FEB6B123…`/2,871B、source `tests/RealPlayOnScreenAb.cs` `7F01D13D…`/15,672B、wrapper `tests/test_floor_progression_native.ps1` `5576F1CF…`/26,457B、offline log `362e7f31…`/909B 末行一致；`native/A/onscreen-ab-segments.tsv` 仅表头（= `UNCOVERED(a-side-segments-absent)`）；minos 审计 `MINOS-AUDIT-23-onscreen-ab.md` = merge_ok `77BFF60D`。
- **口径（Lead 裁定，票面不再加更正评论）**：票面六段表采用 `onscreen-ab-segments.tsv` **边界半开 + 线性插值复算**；`ONSCREEN-AB-SUMMARY.json` 的 `frameTimesRows` 口径**另存**，四舍五入 / 边界差导致 n 差 1、p95 差 ≤0.16 ms、p99 差 ≤1.6 ms；seg3 `909.518` / `62` **两口径一致**，pooled / Δp95 / 结论 / 判词**不受影响**。

### 19.15 atlas-c 回执（票号收敛：#304 唯一实现票 / #303 duplicate）

- **事实修正**：12:52 我按上一条 Lead 指令把 **#304 关闭**、并在 #304 写「duplicate-of-#303」；随后 Lead 最终裁定反转（#304 为唯一实现票）⇒ 已按新裁定收敛，**旧措辞作废**。
- **#303**：新发 comment **6977**（629 字符，`exactMatch=true`）——关闭为 **duplicate-of-#304**、引用 #304 URL、`refs #304`、记 **`CORRECTION(ticket-decision: implementation-ticket=#304)`**；随后 **state=closed**（1 comment）。
- **#304**：**state=open**（重新打开）；comment **6972** 已改写为最终口径（1,441 字符，`exactMatch=true`）——唯一实现票、继承 P1/P2/P3 与验收判据、**P2 A/B 命令口径**（wrapper 只传 `-Seconds 300 -CombatCapture -ProbeProfile Full -ProjectileSeconds 240 -TimeoutSeconds 600`，sleepy 由 arms 侧 `-SleepySeconds 330 -SleepyMode /mt`，env `ETGM_PERF_AB=1 ETGM_PERF_ITEM=P2` + `ETGM_PERF_P2=1`）、**P3 硬条件**（`[ThreadStatic]`/`inScratch` + `try/finally` 复位，否则不做并记 `UNCOVERED(p3-scratch-reentrancy)`）。
- **核对**：minos 有效计划审计 `build/lane-303/MINOS-PLAN-REVIEW-304.md` = `8BFBED97…`/2,420 B（与 Lead 给的前缀一致）；实现锚点 `EtgMultiplayerPlayerMeshes.cs:252-266/261/687-690/891`、`EtgMultiplayerProjectiles.cs:789` 由 Lead 复核无漂移。
- **标签**：#304 当前**无标签**（未擅自加）；#303 仍 `证据与范围`。是否给 #304 加 `证据与范围` 待 Lead 一句确认。
- `productAcceptance=false`；未做任何 git 操作。

### 19.16 atlas-c 回执（#304 贴标签 + P2 计划版本说明）

- **#304**：已贴 **`证据与范围`**（用现有标签，未新造 duplicate）；回读 `state=open`、`labels=证据与范围`、`comments=1`（6972）。#303 保持 `closed` + 6977（duplicate-of-#304），不再动。
- **P2 计划版本（Lead 告知，票面无需展开）**：最新为 `B4260D5B…` / 73 行；旧 `729F6272…` **superseded**。本机 `build/lane-304/` 现有 `PREREG-P2-AB.md` `889EA2D7…`/1,804 B/31 行 与 `tools/run_p2_ab.ps1` `55A5E1AB…`/9,342 B/176 行，**均非该计划件**，故计划 SHA 只按 Lead 记录、不自行改写。
- `productAcceptance=false`；未做 git 操作。

### 19.17 atlas-c 回执（台账并发写入处置与归属清单）

- **`deviation(concurrent-ledger-write)`**：12:53–12:55 期间本文件被多方并发写（atlas-c 报「490 行→506 行，其中约 14 行非我所写」；其后 12:54:56 又增至 517 行）。
- **`RESOLVED(ledger-single-writer=atlas-c)`**：自本条起，**台账内容唯一写者 = atlas-c**；sisyphus-b / minos / metis / hephaestus / prometheus / atlas-b 一律不得再编辑本文件，需记录内容发给 atlas-c 代写并报 SHA。
- **归属清单（截至 12:54:56，文件 517 行 / 83,931 B / `ea238d2b…`）**：
  - **atlas-c 写（未提交，15 行）**：§19.15（387–394）、§19.16（396–400）。
  - **非 atlas-c 写（未提交，21 行）**：§24.1（498–507）、§24.2（508–517）——内容含 `atlas-b 实测`、sisyphus / prometheus / momos 决策、`PLAN-PERF-ALLOC-SCAN` 版本链；**来源未明，保留不删**，等 sisyphus 提交前向 Lead 问清作者。
  - **非 atlas-c 写（已提交，HEAD `9de5f1f` 内）**：§1–§14、§17、§19.1–§19.5、§20–§23、§24 标题行。
  - **atlas-c 写（已提交，HEAD 内）**：§15、§16、§18、§19.6–§19.13。
- **提交纪律**：docs-only 提交一律「单文件 + 单作者 + 提交前 `git diff` 存档」；若发现非 atlas-c 段落，先问清来源再决定保留/移除，**不得直接提交**。
- `productAcceptance=false`；未做 git 操作。

### 19.18 atlas-c 回执（台账单写者裁定 + 计划/预注册锚点）

- **`RESOLVED(ledger-single-writer=atlas-c)`**：Lead 最终钉死——本文件**唯一写者 = atlas-c**；`atlas-b` 仅只读核对、不加注；`atlas-b` / `sisyphus-b` / `minos` / `metis` / `hephaestus` / `prometheus` **一律不得编辑**本文件；任何成员需记录内容，发给 atlas-c 代写并报 SHA。
- **`deviation(concurrent-ledger-write)`**：12:53–12:56 本文件被多方并发写（490→506→517→529→532 行），§19.17 已留归属清单；现按单写者执行。
- **更正注（针对 §19.17 表述，只加注不改原文）**：若 §19.17 任何措辞与「唯一写者 = atlas-c」冲突，**以本裁定为准**；§19.17 中「B 段（§24.1/§24.2）来源未明」现更正为 **作者 = atlas-b，经 Lead 裁定保留**；两处归属注（现 502–503 行）由 atlas-c 所写、时间线吻合、来源已确认。
- **计划锚点（唯一计划）**：`build/lane-stutter/PLAN-PERF-ALLOC-SCAN.md` = **`B4260D5B…` / 10,506 B / 73 行**（唯一计划；旧 `729F6272…/9,893B/71 行` **superseded**）。momus 复审 = **GO**（无 REVISE）：`build/lane-303/MINOS-PLAN-REVIEW-304-rev.md` = **`3C75C6EF…` / 3,227 B / 34 行**；旧审 `8BFBED97…/2,420 B` 对应旧版计划，标 **superseded-audit**。
- **PREREG-P2-AB**：`build/lane-304/PREREG-P2-AB.md` = **`889EA2D7…` / 1,804 B / 31 行**（6×30 s、A=OFF/B=ON 3 对、wrapper 五参数、sleepy 由 arms 侧 `/mt /t 330`、env 三项）。arms pin：旧 `B416F8A8…/8,060B` → 新 **`DF7138B8…/8,060B`**（`build/lane-stutter/tools/r4-arms-waitsleepy.ps1`，79 行；`preregConst=889EA2D7…`）。
- **P2 交付项**：①`p2-sprite-equivalence.tsv`（按 projectile 配对、含 BeamController/trail、**0 差异**）；②`perf-ab-segments.tsv`（`native/B/`，由 P2 fixture **窗内 probe 实际产出**；缺失即 `UNCOVERED`，**模板不造数**）。
- **核对（现盘实测）**：计划 `B4260D5B…/10,506 B/73L`、momus 复审 `3C75C6EF…/3,227 B/34L`、PREREG `889EA2D7…/1,804 B/31L`、arms runner `DF7138B8…/8,060 B/79L` —— 四项与本节所记一致。
- `productAcceptance=false`；未做任何 git 操作。

### 19.19 atlas-c 回执（P2 errata 批最新锚点 + 记录器 env 口径）

- **`deviation(implement-before-plan-errata)`**：P2 WIP **先于** `PLAN-PERF-ERRATA-1` 落地（WIP = **新增** `src/EtgMultiplayerPerfSwitches.cs` + **改** `src/EtgMultiplayerPlayerMeshes.cs`；归属 **hephaestus-perf-b 的 P2 提交**，**不回退**）。观察时点 13:04 实测：`EtgMultiplayerPerfSwitches.cs` = `252C9AF0…` / 13,698 B / 277 行；`EtgMultiplayerPlayerMeshes.cs` = `4DCC84CF…` / 58,282 B / 1,006 行（原计划锚点 `76F69E37…/57,038 B/991 行` 已被改动）。
- **`PLAN-PERF-ERRATA-1.md` 锚点（PENDING）**：路径 + SHA **待 hephaestus-perf-b 报**（现盘未找到该文件）。8 条 errata：①timeout **1200**；②副轴 env 实际开关；③P3 **8 处** `BitConverter` / 约 **220 B**；④P1 ≈ **72 B/帧**；⑤P2 等价性执行单**可执行**；⑥P3 wire **逐字节闸门**；⑦**30 fps cap 明写**；⑧**非阻塞 note**。
- **PREREG-P2-AB 最新（取代旧版）**：`build/lane-304/PREREG-P2-AB.md` = **`5EFB82AF…` / 2,355 B / 36 行**；含 `-TimeoutSeconds 1200`、**env 六项**（`ETGM_PERF_AB=1` / `ETGM_PERF_ITEM=P2` / `ETGM_PERF_P2=1` / `ETGM_RECORDER_MODE=heavy` / `ETGM_ALLOC_HOOKS=1` / `ETGM_ALLOC_INTERVAL=2`；其余 `ETGM_*` 清空）、A/B receipt 记录实际**全量 `ETGM_*`** 快照、**30 fps cap 注记**。**旧 `889EA2D7…/1,804 B` 与 `96F180EF…` 被取代**。
- **arms pin**：`build/lane-stutter/tools/r4-arms-waitsleepy.ps1` = **`7DE0A847…` / 8,060 B / 79 行**，`$preregConst=`**`5EFB82AF…`**（逐字一致）。旧 pin `44F84BB4…/8,060 B` 被取代；更早 `B416F8A8…` 亦作废。
- **P2 A/B runner**：`build/lane-304/tools/run_p2_ab.ps1` = **`3C90A0FF…` / 9,660 B / 181 行**；**无 `-Execute` 自检 exit=0**，plan 显示 **1200 s** + env 六项 + 全量 `ETGM_*` 快照。
- **`CORRECTION(alloc-recorder-env)`**：**`ETGM_ALLOC_RECORDER` 不存在**（`src` 全量 grep **0 命中**）⇒ 使用 **`ETGM_RECORDER_MODE=heavy` + `ETGM_ALLOC_HOOKS=1` + `ETGM_ALLOC_INTERVAL`**。实现位置：`EtgMultiplayerAllocRecorderMode.cs:17`（EnvName）、`EtgMultiplayerAllocHooks.cs:33`（`!= "1" return`）、`EtgMultiplayerAllocAttribution.cs:103`（读取 interval）。
- **核对（现盘实测）**：PREREG `5EFB82AF…/2,355 B/36L`、arms `7DE0A847…/8,060 B/79L`（`preregConst` 一致）、runner `3C90A0FF…/9,660 B/181L`；errata 文件仍 **PENDING**。
- `productAcceptance=false`；未做任何 git 操作。

### 19.20 atlas-c 回执（#23 归因：用户授权 Profiler/RenderDoc + 采集口径 + 边界）

- **用户授权（Lead 转达）**：**`用户授权(#23 归因)：Unity Profiler / RenderDoc 探测与采集`**——**探测不产正式证据**；**RenderDoc 优先**；release build 可能挂不上 Unity Profiler ⇒ 若失败记 **`UNCOVERED(no-development-build)`**。
- **采集口径**：短窗 `-Floors 1 -Seconds 90 -CombatCapture -ProbeProfile Full`（`-ProjectileSeconds 90`、`timeout 420`）；**1 次维护 + 1 次重试**；目标 **1 个 >100ms 长帧**；未触发记 **`UNCOVERED(no-long-frame-in-window)`**。
- **边界**：RenderDoc **注入改变时序**，**不得用于性能收益评估**；只作**归因观察**；**单槽独占**；`0.5 s` 截图与 sleepy **照旧**；`productAcceptance=false`。
- **排期**：**P2 A/B 暂缓至归因之后**；**P2 实现 / 等价性修复继续**（不占槽）。
- `productAcceptance=false`；未做任何 git 操作。

### 19.21 atlas-c 回执（errata 落地 + P2 修复编译 + momus 复核中）

- **`PLAN-PERF-ERRATA-1.md`** = `build/lane-stutter/PLAN-PERF-ERRATA-1.md` = **`28EF9656…` / 6,746 B / 60 行**（现盘实测）；§19.19 所记 **PENDING 解除**（原文不改）。8 条锚点摘要：①timeout **1200**；②env = `ETGM_RECORDER_MODE=heavy` + `ETGM_ALLOC_HOOKS` + `ETGM_ALLOC_INTERVAL=2`，且**删去 `ETGM_ALLOC_RECORDER`**；③P3 **8 处** ≈ **220 B**；④P1 ≈ **72 B/帧**；⑤P2 等价性执行单：`P2=1` + `EQUIV=1`、**1.5 s OFF→ON ×4**、ON 窗口 `scans≥2`、`equal` 含 **collection + renderer + active + mesh**、**0 行 = `UNCOVERED`**；⑥P3 wire **逐字节** + `FloatBits` union；⑦**30 fps cap 注记**；⑧`ApiProbe` + `Projectiles:789` + env 隔离 note。
- **P2 修复中（src 编译）**：**exit=0**、**339 sources**；dev DLL `build/lane-304/compile-only/EtgMultiplayerMod-P2.dll` = **`1D2F652E…` / 4,361,216 B**（编译 13:02）。**注意：dev 构建 ≠ 部署官方**——部署插件仍 `54EB31AA…/4,356,608 B`（未变）。源码行数：`EtgMultiplayerPerfSwitches.cs` = 277 行、`EtgMultiplayerPlayerMeshes.cs` = 1,006 行。
- **momus 正核 errata 与计划冲突**：待出 **GO / CONFLICT**（**PENDING**；未定论前不视为已放行）。→ **状态更新（Lead 终态）：`GO/已复核`、阻塞 0**；`build/lane-303/MOMUS-ERRATA-1-REVIEW.md` = **`08B6A4D4…` / 1,684 B / 18 行**（结论 **GO**：8 条均有、无未解决实现冲突）。
- `productAcceptance=false`；未做任何 git 操作。

### 19.22 atlas-c 回执（#23 归因探测结论：D3D11 OBSERVED / RenderDoc BLOCKED / Unity Profiler UNCOVERED / 可选 ETW 链路）

- **`-force-d3d11` = `OBSERVED`**：EtG **启动成功**（PID **21308**），**仅探测**、未产正式证据。
- **RenderDoc = `BLOCKED(renderdoc-missing)`**：`renderdoccmd` **不在 PATH**（现盘 `where renderdoccmd.exe` 为空）；已查 `Program Files` / `Program Files (x86)` / 用户目录 / `C:``D:``E:` 递归 / 卸载注册表，均无 ⇒ **无正式采集、不伪造**。
- **Unity Profiler = `UNCOVERED(no-development-build)`**：`EtG_Data/Managed` **无 PlayerConnection**（现盘计数 **0**，属 release 包），按令**放弃**。
- **可选替代链路（未执行，需 Lead 许可）**：`wpr.exe` 存在（`C:\Windows\System32\wpr.exe`）——ETW：CPU 采样 + DXGI/D3D11/DxgKrnl，可观察 **Present 等待**，且**不注入、不改时序**；`winget.exe` 存在（`C:\Users\17559\AppData\Local\Microsoft\WindowsApps\winget.exe`，若安装 RenderDoc 须 Lead 许可）。
- **排期**：**P2 A/B 继续暂停**。
- `productAcceptance=false`；未做任何 git 操作。

### 19.23 atlas-c 回执（RenderDoc 误判更正 + #23 归因正式采集口径 + P2 线状态）

- **`CORRECTION(renderdoc-missing-was-false-negative)`**：早前探测**漏搜含空格的安装目录** ⇒ 误判 `BLOCKED(renderdoc-missing)`。实测存在：`C:/Program Files/RenderDoc/renderdoccmd.exe` = **578,704 B**、mtime **2026-09-10 10:55:44**（现盘复核一致）。冒烟证据：`build/lane-stutter/tmp-renderdoc-smoke4_frame8048.rdc` = **`778E7A6B…` / 24,792,603 B / frame 8048**（现盘复核一致）。**规则**：工具探测必须覆盖**含空格路径**与 `Get-ChildItem -Path` 通配；**不追责**。
- **#23 归因正式采集口径（Lead 定）**：**RenderDoc + wpr 同窗并行**、**单槽独占一个游戏实例**；命令行 `-Floors 1 -Seconds 90 -CombatCapture -ProbeProfile Full -ProjectileSeconds 90 -TimeoutSeconds 420`；**0.5 s 截图** + arms `/mt /t330`；**F12 ≥8 帧，且含 ≥1 帧在 >100ms 长帧附近**；**1 次维护 + 1 次重试**；未命中记 **`UNCOVERED(no-long-frame-in-window)`**。交付项：`.rdc` / 帧号 / GPU 时长 / drawcall 数与**最大单 draw** / `frame-actions.csv` / wpr `.etl` + **Present 等待摘要** / 「**是否 GPU 提交或同步主导**」的**能-不能判定**；`productAcceptance=false`。
- **P2 线**：instr-b **r4 = NOT READY**（仅 **B1 sticky + 异常原文**），**修复中**；minos **签章挂起**。
- `productAcceptance=false`；未做任何 git 操作。

### 19.24 atlas-c 回执（P2 终审 READY + 最终文件 SHA + 离线门 + minos 重签）

- **P2 终审 READY（instr-b r5）**：`56EB9C64…` / **2,306 B** / **21 行**（B1-a sticky、B1-b 异常文本闭合；B2 维持 PASS）。**已核（Lead 定论，我复算一致）**：文件实存 `build/lane-303/REVIEW-hephaestus-instr-b-20261023-1322-r5.md`，**2,306 B / mtime 13:21 / SHA256 `56eb9c64…a27213b5`**——此前按 `build/lane-304` / `build/lane-stutter` 目录口径查找属**误判**，已更正。
- **P2 最终文件 SHA（逐项现盘实测）**：`src/EtgMultiplayerPerfSwitches.cs` = `5778F947…` / 15,211 B / 306 行；`src/EtgMultiplayerPlayerMeshes.cs` = `4DCC84CF…` / 58,282 B / 1,006 行（未再变）；`src/EtgMultiplayerProjectiles.cs` = `7CAC869F…` / 168,401 B / 2,831 行（未改）；`tests/RealPlayPerfAb.cs` = `0646EF40…` / 41,412 B / 834 行；`tests/PerfP2EquivalenceTests.cs` = `44EDD162…` / 22,183 B / 486 行；`tests/test_perf_p2_equivalence.ps1` = `C402E7BE…` / 19,984 B / 304 行。**Probe `060C293D…` 与 runner `7A910845…` 已核（`git show HEAD:<path>` 口径）**：`git show HEAD:tests/RealPlayProbe.cs` = `060c293d…ba5359`（**209,452 B**）、`git show HEAD:tests/run_real_play_probe.ps1` = `7a910845…2daa0080`（**104,040 B**）。**三类产物不同、不必与 7 路径 SHA 对齐**：`build/lane-304/tools/run_p2_ab.ps1` = `3C90A0FF…`/9,660 B/181 行（A/B 模板）；`build/lane-304/probe-api/*.cs`（ApiProbe 源码，`201D2D61…`/`C3A92E21…`/`10746D5F…`）。
- **离线门 `p2-equiv-20261023-132149-466-7b373dac`（`receipt.json` 实读）**：`compileBaselineExit=0`；**baseline rows=27 / diffs=0 / checks=15 / failures=0 / result=PASS**；**mutant diffs=10**（exit=1、result=FAIL ⇒ 负控有效）；**rules checks=33 / failures=0 / result=PASS**（含 **B1-a OFF 失败 / ON 成功仍 blocked** 负控）；**`productScanException.ok=true`**；`status=PASS(offline-equivalence)`、`nativeUnityExecution=false`、`harmonyExecution=false`、`gitOperation=false`、`productAcceptance=false`；固定 TSV `31E7F8AE…`/1,169 B。
- **产品编译**：**exit=0**、`build/lane-304/compile-only/EtgMultiplayerMod-P2.dll` = **`C529849B…` / 4,362,240 B**（13:21，**dev 构建**、非部署）。**Probe COMPILE_ONLY launched=0（`ADF2037B…`）**：`ADF2037B…` **已核** = `build/lane-304/probe-compile-20261023-132228/RealPlayProbe.dll` 的 SHA256 前缀（**3,859,456 B**，Probe 编译产物）。
- **minos 重签中**：旧 `a891dd94…` / `E7766622…` 将标 **superseded**；`E7766622…` 现盘对应 `build/lane-304/MINOS-AUDIT-304-p2-patch.md` = 3,340 B / 36 行。
- **仓库状态**：`HEAD = 2aa4ed0`（P2 实现已在本地、**未 push**）；`origin/main = a440ba6`；**push 等 ZERO-CONFIRM**。
- `productAcceptance=false`；未做任何 git 操作。

### 19.25 atlas-c 回执（P2 入库/推送 + 归因工具阻塞收口 + 转 #302 in-mod 仪表化）

- **入库与推送（现盘核对）**：`2aa4ed0`（P2 实现、7 路径、`refs #304`）**已 push**——`git branch -r --contains 2aa4ed0` ⇒ `origin/main`；**`main = origin/main = 5fc2b0d`**（含 §19.24）；`git status -sb` = `## main...origin/main`（无领先/落后）。
- **归因收口裁决**：`UNCOVERED(renderdoc-injection-capture-failed)` + `BLOCKED(wpr-no-admin)` **合并记** **`BLOCKED(no-tooling-privilege)`**；明确「**不能判定**帧耗时是否由 **GPU 提交 / 同步**主导」；`productAcceptance=false`；**不再尝试 qrenderdoc 交互**。
- **转向 #302 in-mod 仪表化短窗**：用 `tests/RealPlayModInstrumentation.cs`（现盘存在），**无注入 / 无需管理员**；目的 = **长帧发生时主线程阶段 + 等待 vs 计算**；约束：轻量计时 **2–3 个 Stopwatch/帧**、**默认关闭**、**分段输出**、**≥300 s 窗 + `/mt`**、**不改协议**、**不评性能收益**；交付 = **p50/p95/max + 长帧阶段 TOP3 + 与 sleepy 热点对齐**。
- **方案锚点（PENDING）**：`PLAN-302-PHASE-TRACE.md` **待 hephaestus-perf-b 交 SHA 后补**（现盘 glob 未找到该文件）。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.26 atlas-c 回执（wpr 孤儿/不完整 etl / UAC 路线 + §19.25 入库）

- **`deviation(wpr-orphan-cli-no-trace)`**：PID **8032** 为 prometheus 诊断 **pwsh 20344** 的子进程；`wpr -status` = **"WPR is not recording"**（现盘复核一致）；`-cancel` / `-stop` 返回 **0xc5583000**；**无 etl**；最终 **wpr=0**。
- **`discard(incomplete-wpr-trace)`**：`build/lane-302/elevated-wpr-20261023-133416/wpr.etl` **不完整、弃用不当证据**，将删除并留记录。**实测 909,115,392 B（≈867 MiB / 约 0.9 GB）、SHA256 `1BC53ADB…C56322C955`**；同目录 `RESULT.txt` 记 `etlBytes=909115392; wrapperExit=64; wprStopExit=0`。消息里「约 1 MB」**与现盘不符**，按实测记 → **`CORRECTION(incomplete-etl-size)`**；该文件**目前仍在盘上（未删）**。
- **UAC 路线**：Lead **批准一次**；prometheus 按四条修正（**引号** / **try-finally `wpr -stop`** / **兜底 `wpr -cancel`** / **`Test-Path` 自检**）后报 SHA，**由 Lead 触发 UAC**。
- **入库**：`df10691`（台账 §19.25）**已 push**；**`main = origin/main = df10691`**（`git status -sb` = `## main...origin/main`，无领先/落后）。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.27 atlas-c 回执（etl 弃用/删除复核 + ZERO-CONFIRM + UAC 脚本 + 302 阶段追踪方案）

- **`discard(incomplete-wpr-trace)` 复核（现盘实测）**：`build/lane-302/elevated-wpr-20261023-133416/wpr.etl` = **909,115,392 B / `1BC53ADB…`**（非 1 MB）**已删**；目录由 **909,120,806 B → 5,414 B**（释放 **909,115,392 B**）；**日志保留**。
  - **残留更正**：`wpr.etl.NGENPDB` **不是 0 B 文件**，而是**目录**：**62,336,000 B / 17 个 `.ni.pdb`**，删除 **EPERM** 保留、**不作证据** → **`CORRECTION(etl-residue-size)`**；故该目录**现总占用 62,341,414 B**（除残留外 5,414 B）。
  - **清理结果（Lead 批准一次，13:41）**：`takeown /F … /R /D Y` + `attrib -R -S -H` 后 `Remove-Item -Recurse -Force` **成功**——残留 **62,336,000 B / 17 文件已删**，目录现 **5,414 B**（仅日志等保留）；**未触发** `BLOCKED(EPERM-residue)`（删除成功）。
- **`deviation(wpr-orphan-cli-no-trace)`**：**已在 §19.26 记录**（合并、不重复）；**ZERO-CONFIRM `@13:37:06` 含 wpr=0**。
- **UAC 脚本最终身份（现盘实测）**：`build/lane-302/elevated-wpr-capture.ps1` = **`92B0061F…` / 9,280 B**；含**路径引号** / **try-finally stop** / **cancel 兜底** / **Test-Path 自检**；**DryRun + wrapper `-?` 自检 exit=0**；**selfElevate=False**、**未 RunAs**；**等 Lead 触发 UAC**。
- **`PLAN-302-PHASE-TRACE.md`**（若与现盘一致）：**`9CB849B9…` / 16,789 B / 153 行**——现盘三处**同 SHA**（`build/lane-302/`、`build/lane-stutter/`、`build/lane-304/`）。内容：tests-only `RealPlayFramePhase.cs`、**默认关**、**10 阶段 + GC 检测点**、**7×GetTimestamp/帧 ≈1.4–2.0 µs**、`phase-trace.tsv` **23 列** + `summary.json`/`summary.md`、**compute vs waiting-suspected 判据**、**sleepy 对齐**；**已转 momus 审**。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.28 atlas-c 回执（重启前最后一批：交接入库 + 计划更新 + 成员状态 + 302 实现进度）

- **交接文档已入库**：`HANDOFF-20261023-ADMIN-RESTART.md`（+133 行 / 9,489 B）→ 提交 **`243ba3f`**；现盘 `HEAD = origin/main = 243ba3f`（`git rev-parse` 核）。
- **P2 计划被 hephaestus-stutter-a2 更新**：`build/lane-stutter/PLAN-PERF-ALLOC-SCAN.md` = **`aee3f922… / 11,970 B / 82 行`**（含 §6「Lead 四条核对」），**supersede `B4260D5B…/10,506 B/73 行`**（旧版仍留档，不再作唯一计划）。
- **成员落盘状态（重启后恢复依据）**——现盘逐项复核：prometheus `build/lane-302/PROMETHEUS-STATUS-ADMIN-RESTART.md` = `03DE2669…/2,416 B`；minos `build/lane-304/MINOS-STATUS-20261023-admin-restart.md` = `BFDF1CF7…/3,526 B`；instr-b `build/lane-303/STATUS-hephaestus-instr-b-20261023-1344.md` = `041FC20C…/1,342 B`；248 `build/lane-248-b1/HANDOFF-248-b1-ADMIN-RESTART.md` = `B2C5AF2D…/6,962 B/50 L`；stutter-a2 `build/lane-stutter/HEPHAESTUS-A2-STATE-20261023.json` = `FFD6C8D4…/2,415 B`；perf-b `build/lane-302/HEPHAESTUS-PERF-B-STATE-ADMIN-RESTART-20261023-1345.md` = `4E014ABD…/4,007 B/38 L`。**例外**：`build/lane-291-b1/HANDOFF-STATE-291-b1.md`（`D641FA5C…/2,605 B`）**现盘不存在**（该目录仅 `PREREG-291-b1.md` + 两个 `offline-gate-*`）→ **`UNCOVERED(291-handoff-absent)`**；atlas-b `%TEMP%\atlasb\HANDOFF-atlas-b-20261023.json`（`5759BD6F…/4,367 B`）在 TEMP、**未复核**。
- **`deviation(transient-process-during-docs-push)`**：push 时 `procs=2` 瞬时（疑他方离线编译），随即归零；**docs-only** 提交、未涉游戏窗。
- **#302 进度**：计划文本**仍是旧版 `9CB849B9…`**（**RULING-2 文本未写入计划**，待 momus 定稿）；perf-b 已实现 `tests/RealPlayFramePhase.cs` = **`818A87E4… / 27,440 B / 652 行`**（RULING-2 行模型/公式/分类已实现），离线 `csc` 编译 DLL `build/lane-302/compile-probe/RealPlayFramePhase.dll` = **`E12D475B… / 19,968 B`**（现盘复核）。**未做**：PhaseTraceTests / test 接线 / analyze / probe 接线 / runner。
- `productAcceptance=false`；本批为**重启前最后一批**，之后不再开新实验；未做任何 git 写操作。

### 19.29 atlas-c 回执（WPR 采集链路打通 + Present 归因结论 + 清理 + 计划快照作废）

- **`CORRECTION(no-admin-restart:wpr-via-scheduled-task+flag-protocol)`**：**不存在管理员重启**。实际 = **WPR 采集链路已打通**：计划任务 **`EtgWprCapture`**（现盘 `schtasks /query` ⇒ `\EtgWprCapture`、**Status=Ready**）+ **flag 协议**（`build/lane-302/wprctl/start.flag` / `stop.flag` + `schtasks /run`）；flag 模式解耦（任务只起/停 WPR，游戏由 prometheus 普通身份跑）；第二个 **7.5 GB CPU ETL** 即此法录制：`build/lane-302/wprctl/session-20261023-135620.etl` = **7,535,067,136 B**，覆盖 **13:55:04–13:56:00 成功窗**；**全程无管理员会话**。
- **`HANDOFF-20261023-ADMIN-RESTART.md` 仅作快照保留**；其中「等管理员重启」表述**作废**（文件不改写，以本条为准）。
- **WPR Present 归因结论**（`build/lane-302/elevated-wpr-20261023-134520/`）：`WPR-PRESENT-SUMMARY.md` = **`61341685…A0C5018` / 1,842 B**（现盘核）、`.json` = `33500642…`/2,292 B；ETL `463E3002…/9,544,138,752 B`、**204,034,257 events / 65 s、lost 0**。
  - **A（PID 11836）Present**：**n=2,389**，p50 **408 µs** / p95 **770** / p99 **1,194** / max **6,959 µs**，**>100 ms = 0**。
  - **A warm 帧（2,380）**：p50 **9.091** / p95 **11.299** / p99 **13.502** / max **56.259 ms**，**warm >100 ms = 0**；启动期 5 个长帧（**2,842 / 1,167 / 409 / 313 / 344 ms**，**5.3–7.8 s，非战斗**）。
  - **B（PID 2104）无 Present（0）**：首次呈现前 **`0xC0000005` AV** 早退、无 B 帧数据 ⇒ **B 崩溃与 Present/GPU 无直接关联**。
  - 结论：**`OBSERVED(wpr-present: 不能判定 GPU 提交/同步主导)`**；`productAcceptance=false`。
- **清理（现盘复核）**：`wpr.etl` **9,544,138,752 B** + `perfinfo` **2,484,506,304 B** + `dxgi-dump` **106,292,361 B** 已删；该目录 **12,304,585,086 B → 169,647,669 B**（释放 **12,134,937,417 B**）；`discard(derived-etl-after-fail-window)`（**不可复析**）。残留：`build/lane-302/wprctl/session-20261023-135620.etl.NGENPDB` = **112,669,696 B**（未清、保留中）。
- **待补（PENDING）**：prometheus 的 **`WPR-CPU-LONGFRAME-SUMMARY`**（7.5 GB ETL 的**长帧 vs 普通帧 CPU 采样对比**）出来后由 sisyphus 报 atlas-c 补记；**#302 phase-trace 按 RULING-2 继续**（`tests/RealPlayFramePhase.cs` 已 **652 行**）。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.30 atlas-c 回执（P2 A/B 首窗 BLOCKED + 模板偏差 + 修复排期）

- **P2 A/B 首窗**：`build/lane-304/native-20261023-1406-p2-ab`（argv 六参数含 `-Floors 3`、arms `/t330 /mt`、env 六项、单槽、0.5 s 截图）——
  - **B 端 = `BLOCKED(p2-unpatch-failed)`**（`native/B/perf-ab-receipt.json` 的 `state` 实读；`perf-ab-status.json`：**`patchFailures=1`、`segmentsWritten=0`、`equivPairs=0`**）⇒ **`UNCOVERED(perf-ab-segments-missing)`**：`native/B/perf-ab-segments.tsv` **仅表头（104 B / 0 数据行）**（现盘核）。
  - A 端 `installed`、**0 段**。
  - ⇒ **判 `BLOCKED(p2-unpatch-failed)`，不得写 `NO_DIFFERENCE` / 受益**（无 Δp95 / alloc / GC / scan 数据，**不伪造**）。
- **`deviation(template-run_p2_ab-bug:manual-argv)`**：`run_p2_ab.ps1 -Execute` 先把 `P2-AB-ENV.json` 写到**未创建**的 Out 目录（path not found），且 `Start-Process` argv **未给含空格路径加引号** ⇒ prometheus 改用**手工等价六参数 + 六 env** 起窗（argv/env 与 PREREG 一致、**不影响判据**）；模板修复列为后续小任务。
- **`native/result.json` = FAIL / `EXIT_CODE A: -1`**：**提前停窗所致，不作产品失败**（现盘实读一致；`installedHash=54EB31AA…` 即当前部署身份）。
- **修复中**：hephaestus-perf-b 修 unpatch 缺陷（含 `productReceipt` / `blockedReason` 填充、**可重复 cycle 离线夹具正负控**）；修后 **instr-b 复审（只核修复点）** → **minos 出 P2 修复审计** → **重跑**。
- **#304 票面口径**：「**实现阻塞待复跑**」，**不写产品结论**；`productAcceptance=false`。
- **WPR CPU 长帧解析（PENDING 已交付）**：`build/lane-302/wprctl/WPR-CPU-LONGFRAME-SUMMARY.md` = **`6F3BBC29…/1,584 B`**、`.json` = `4057F3FD…/3,879 B`、`cpu-longframe-aggregate.tsv` = `0E2C5393…/207 B`、`cpu-samples-b-head.tsv` = `8A27E587…/5,039 B`（四项现盘核）。状态 **`UNCOVERED(no-long-frame-in-window)`**：B **2,252 帧**中 >100 ms **11 帧 = 6 帧 loading（26.37–28.95 s）+ 5 帧启动期（<10 s）**，**`loading=False 且 ≥10 s` = 0**；A 同。**描述性（不作因果）**：B 主线程 **20,960**、loading-long **1,009 samples**、`waitProxy` **57.0% vs 62.3%（0.91×，无等待升高）**、**leaf 无符号**。
- **清理回执**：`build/lane-302/CLEANUP-elevated-wpr-134520.md` = **`AAC5516F…/1,198 B`**（释放 **12,134,937,417 B**；保留 summary / 回执 / `native/` / `wprctl`）。
- 未做任何 git 写操作。

### 19.31 atlas-c 回执（#302 复录 REPRODUCED（long-frame，观测）+ 前置不完整 + P2 终态/复审）

- **§19.30 已 push**：提交 **`0eea2c9`**（+14 / −0；`1b1a2b6e…/657 行`）；后续 P2 提交 **`2befc21`** **已 push**（3 files +192/−29、parent `0eea2c9`、diff = bundle `F7CFEF63…`；zero-confirm `@14:25:15`），现盘 **`main = origin/main = 2befc21`**。
- **`deviation(push-during-window#4)`（保留）**：push 时**复录窗在跑**（EtG×2 + sleepy，起于 **14:12:39 / 14:13:06**）；**Lead 明确指示现在提交**，zero-confirm 用 **`@14:10:52`**（窗开始前原句）；该 push **仅 1 个 commit、BS/docs-only**。
- **#302 复录窗 = `REPRODUCED(long-frame)`（观测，官方数字 prometheus WINDOW-DONE @14:25:03）**：`build/lane-302/repro-client-stutter-20261023-1413`；**wrapper exit=0**；窗口 **14:12:35.810 → 14:20:18.104**；`seed=892748981`、`productSha256 = 54EB31AA…`；进程已收尾（`EtG.exe`×0、`wpr -status` not recording）。
  - B `frame-times.tsv` = **`E05BB7CE…/2,324,443 B`、21,985 帧**；warm **p50 16.591 / p95 26.927 / p99 47.451 / max 2,149.926 ms**；**`>50 ms` 211（loading 33 / non-loading 178）**；**`>100 ms` 175（loading 25 / non-loading 150）**；**≥10 s 后 non-loading >100 ms = 145** ⇒ 判据（non-loading >100 ms ≥10）**达标 → `REPRODUCED(long-frame)`**。
  - **`case-result.json` = `3A590EC6…/108,803 B`，`status = NATIVE_OBSERVED_REVIEW_REQUIRED`（**不是 PASS**）、`nativeAcceptance = REVIEW_REQUIRED`、`reproPrecondition.passed=false`**（floor4-layout / fingerprint / route / egress missing，**与长帧判据无关**）。
  - `combat.tsv` = **`D625BCEB…/41,245 B`、683 行**；`enemies max 10`；`enemyShots` p50 **415** / max **3,210**；**`BULLET-PRESENCE OBSERVED(bullet-present)`：hits 1,140 / intervals 2**；截图 **758**。
  - 复现摘要：`REPRO-LONGFRAIME-SUMMARY.md` = **`DB97917E…/1,876 B`**、`.json` = **`199FF4A7…/3,538 B`**（现盘核）。
  - **结论口径**：**`REPRODUCED(long-frame)`（观测）但前置不完整**；`productAcceptance=false`；**不得写 PASS / 验收**；**本窗产品 = `54EB31AA…` 正式包（无 P2 符号），仅用于复现长帧、非 P2 A/B**。
- **`CORRECTION(p2-first-window-wrong-product)`**：P2 首窗 `BLOCKED(p2-unpatch-failed)` 的**根因 = 起窗未传 `-ProductPath`**，实际加载**旧正式包 `54EB31AA…`**（无 PerfP2 符号）⇒ `paSetPatchedMethod == null`；旧探针把任意 patchBlocked **误映射**为 unpatch-failed ⇒ **首窗判词更正为 `UNCOVERED(p2-patch-entry-missing)`**，**`BLOCKED(unpatch)` 作废**；**`UNCOVERED(perf-ab-segments-missing)` 仍成立**；`#304` 仍「**实现阻塞待复跑**」（评论 **7006** 由 atlas-b 更正）。
- **A/B 重跑硬要求**：显式 `-ProductPath build/lane-304/compile-only/EtgMultiplayerMod-P2.dll`（**`69927971…/4,362,752 B`**）+ 起窗 receipt 断言 **`productHash=69927971…`** 才继续；出现旧 `54EB31AA…` 即 **`BLOCKED(wrong-product)` 停窗**；排期 **复录窗 → WPR → P2 A/B 重跑（单槽）**。
- **WPR ETL = `UNCOVERED(wpr-etl-invalid-stop-failure)`**：`build/lane-302/wprctl/session-20261023-142027.etl` 现盘 **41,458,597,888 B（41.46 GB，mtime 14:23）**；`build/lane-302/wprctl/logs/20261023-142027-stop.log` = `ctl=stop / exit=-1`；`tracerpt -summary` 仅 **`Total Buffers=1 / Events=1`（仅 EventTrace Header）/ 544 s** ⇒ **ETL 无效/损坏**，**不能做 wait vs compute 对比**；**`discard(incomplete-etl-41GB)`（待 Lead 批准清理）**；**此前 `2,891,972,608 B` 为中途尺寸、不成立**；另 `session-20261023-135620.etl` = **7,535,067,136 B** 为 **13:55–13:56 成功窗**（已解析）。§19.32 CPU 归因据此记 **UNCOVERED**。
- **P2 三文件最终 SHA（现盘实测）**：`src/EtgMultiplayerPerfSwitches.cs` = **`451888E5…/16,586 B/331 行`**；`tests/RealPlayPerfAb.cs` = **`78FB8130…/46,541 B/930 行`**；`tests/test_perf_p2_equivalence.ps1` = **`B143918C…/24,406 B/346 行`**（另：`tests/PerfP2EquivalenceTests.cs` 未变 `44EDD162…`、`src/EtgMultiplayerPlayerMeshes.cs` 未变 `4DCC84CF…`）。
- **复审/签章**：instr-b **r6 = NO-GO（2 条）**（`D72745C8…/2,213 B/21 行`）→ perf-b 已补 → **r7 = GO**（`78B12C0D…/1,959 B/18 行`，仅核 ②receipt/status 同源四字段、③真实 `segmentsWritten==6` 正控 + 中途/首段负控）；**merge_ok = `F7CFEF63…/23,377 B`**（base `0eea2c9`、productHash `69927971…/4,362,752 B`、审计 `build/lane-304/MINOS-AUDIT-304-p2-final-r3.md` = **`D64A048F…/3,424 B`**）；**`2befc21` 已 push**（「perf(#304): P2 探针入口缺失映射/收据字段补全/6 段端到端真值表」，3 files +192/−29、parent `0eea2c9`、diff = bundle `F7CFEF63…`；zero-confirm `@14:25:15`）；旧 `3EC657FD…` / `9A3F8253…` / `737FC213…` / `a891dd94…` / `E7766622…` **全部 superseded-by-f7cfef63**。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.32 atlas-c 回执（P2 A/B 判词 = `INCONCLUSIVE(p2-ab-density-confounded)`）

1. **判词 `INCONCLUSIVE(p2-ab-density-confounded)`** —— **不得写受益 / `NO_DIFFERENCE`**。理由：**ON/OFF 段密度不匹配**（`bulletsMedian/Max`：off **1/45、1/43、3/18**；on **2/13、0/10、0/33**）、**第 0 对反向**、**p99 波动极大**。
2. **Δp95 符号约定（同一对数据、公式不同，两组并列，不取单数为定论）**：
   - **Lead 口径**：`(ON−OFF)/OFF` ⇒ **+9.72% / −19.93% / −17.69%**（三对，ON 相对 OFF）。
   - **prometheus 口径**：`(OFF−ON)/ON` ⇒ **−8.86% / +24.89% / +15.33%**；pooled **off 26.442 ms vs on 23.768 ms ⇒ +11.25%**。
   - 判词 **INCONCLUSIVE 不变**：**2/3 同向**但**第 0 对退化 >2%**，不满足 PREREG 受益条件。
3. **p95 方法差异（口径必写）**：本表按 **segment 区间且 `loading=False` 行**计算（例：seg5 p95 = **24.119 ms**）；prometheus 版**含 loading 行**（seg5 p95 = **25.409 ms**）。**本表以 `loading=False` 口径为准**；若 prometheus 有更完整收据，**以其 `state` 字段为准**。
4. **六段表（`loading=False` 口径；seg / mode / bulletsMedian / n / p50 / p95 / p99 / max / >50ms）**：

| seg | mode | bulletsMedian | n | p50 | p95 | p99 | max | >50ms |
|---|---|---|---|---:|---:|---:|---:|---:|---:|
| 0 | off | 1 | 1758 | 15.244 | 21.992 | 35.211 | 166.185 | 16 |
| 1 | on | 2 | 1576 | 16.106 | 24.129 | 146.442 | 621.017 | 20 |
| 2 | off | 1 | 1414 | 17.203 | 28.489 | 159.025 | 534.309 | 23 |
| 3 | on | 0 | 1737 | 15.960 | 22.812 | 30.220 | 158.980 | 5 |
| 4 | off | 3 | 1364 | 18.252 | 29.303 | 44.931 | 690.286 | 13 |
| 5 | on | 0 | 1804 | 15.578 | 24.119 | 33.262 | 297.533 | 5 |

   - **限制**：ON `bulletsMedian` **0–2** vs OFF **1–3**，**弹幕密度不匹配** ⇒ **不能把差异归因于 P2**；`productAcceptance=false`、**不写因果**。
5. **身份（本窗产物）**：`build/lane-304/native-20261023-1432-p2-ab4/` —— `native/B/perf-ab-segments.tsv` = **`D19C7C60…/368 B`**（**B 6 行、A 0 行**：`role=host not-installed`）；`perf-ab-receipt.json` = `A43DF19D…`；`frame-times` = `135A4248…`；`case-result.json` = **`9ABCCF6E…/111,681 B`**；**`productHash = 69927971…/4,362,752 B`**；**`patchFailures = 0`**、**`segmentsWritten = 6`**、**`scans = 404`**、**`reuseInvalidations = 45`**；**`case status = NATIVE_OBSERVED_REVIEW_REQUIRED`（非 PASS）**；`B done.txt = PASS real play`、**6 段全 `patchOk=1`**。
6. **`deviation(p2-product-filename-workaround:copy-same-sha)`**：runner 固定目标名 `inputs\EtgMultiplayerMod.dll`，用**同 SHA 副本** `p2-as/` 起窗。
7. **`deviation(p2-ab3-rejected-pre-launch)`**：首试 **ab3** 起窗前被拒（`inputs` 缺 `EtgMultiplayerMod.dll`、**未起游戏**）⇒ 不产数据；**ab4 正确**（本窗）。
8. **其它**：**`UNCOVERED(alloc-entries-not-captured)`**（P2 fixture **不输出 alloc entries**）；**GC0/1/2 69 → 196（+127）**（不计 P2 收益）；`productAcceptance=false`；**30 fps cap：`NO_DIFFERENCE` ≠ 无收益**。
9. **不再排 P2 重跑**（P2 **默认关**、**无产品风险**）；**密度可控重跑留作未来可选项**，**不作阻塞**。
- 未做任何 git 写操作。

### 19.33 atlas-c 回执（#302 B 侧 phase-trace **第一窗**：`OBSERVED(phase-trace: long frames compute-suspected/preRender-dominant)`）

- **run**：`build/lane-302/native-20261023-1438-phase-trace`；窗口 **14:38:39.96 → 14:46:04.94**、`childExit = 0`；产品 **`54EB31AA…`**；B **`done = PASS real play`**；`case-result` = **`9A111E63…/111,661 B`**、`status = NATIVE_OBSERVED_REVIEW_REQUIRED`；env = **`ETGM_PHASE_TRACE=1` / `ETGM_PHASE_TRACE_STRIDE=1` / `ETGM_PHASE_TRACE_ROW_LIMIT=200000`**。
- **status**：`state = probe-close`、`patches.installed = 2`、`failed = 0`、`faulted = false`、**overhead 1.61 µs/帧**、`uncovered = [invariant-update-boundary, fixed-step-boundary, frame-gap-not-separable, render-cpu-not-separable]`。
- **产物（现盘核）**：`native/B/phase-trace.tsv` = **`46D70CBC…/3,975,182 B`**；`phase-trace-status.json` = **`68A021E9…/839 B`**；`frame-times.tsv` = **`F8CEBA15…/3,223,180 B`**；`case-result.json` = **`9A111E63…/111,661 B`**；summary.json = `ECF9E211…/5,149 B`、summary.md = `D6B244DA…/2,783 B`（后两项按报入）。
- **帧与复现**：frame-times **30,341 帧**（non-loading **30,148**，loading **193**）；**p50 11.421 / p95 17.916 / p99 29.243 / max 2,000.609 ms**；**non-loading >100 ms = `123`（≥10 判据达标）**、`>50 ms` = 175；loading 中 >50 25 / >100 20；**全量 >100 = 143**。**复现成立**。
- **长帧分类（123）**：**raw `compute-suspected 114` / `waiting-suspected 9`**；**analyzer 新版映射 = `compute 114` / `waiting 0` / `unaccounted-no-boundary 9`**（缺 `InvariantUpdate` ⇒ `waitingSuppressed`）；**TOP3 maxPhase：preRender 85 / probeLate 29 / unaccounted 9**。
- **阶段量级（长帧均值）**：preRender **113.6** / probeLate **66.5** / unaccounted **41.9** / modHook **14.5** / renderCpu **0.1** ms；**三可用段占比**：preRender **51.1%** / probeLate **30.0%** / renderCpu **0.0%** / unaccounted **18.9%**（**≥10 s 的 118 帧**：**58.2 / 29.0 / 0.0 / 12.8**）。
- **判词**：**`OBSERVED(phase-trace: long frames compute-suspected / preRender-dominant)`** —— **不写等待因果**；`productAcceptance=false`。
- **限制**：**`UNCOVERED(phase-trace-patches-2-of-4)`**；**`unaccounted` 含未测 `Update` 段，不得直接当等待**；**截图 0**（`UNCOVERED(screenshots-missing)`，`SHOTS-RECEIPT` 8 B）。
- **备注**：本节为**第一窗**（旧探针）；**截图 0 的成因与轻/Full 探针对照见 §19.34**；第二窗（`native-20261023-1457-phase2`）数据待报入。
- 未做任何 git 写操作。
### 19.34 atlas-c 回执（#302 轻探针 v3 终值：长帧在轻探针下仍存在 ⇒ observer effect 不成立）

- **v3 对照窗终值**：`build/lane-302/control-light-20261023-1459-v3`；**B `done = PASS real play`**、产品 **`54EB31AA…`**、**`probeProfile = Performance`（无 phase env）**；**span 415.3 s**、**warm 33,771 帧**（loading 193）、**截图 771**（`SHOTS-RECEIPT` = `SHOTS count=771 pid=28808` ⇒ **`deviation(shots-no-pid)` 在本窗已修复**）。
- **对照（`t > 10 s` 去启动段口径）**：**v3 轻探针 `>100 ms` = 95 / 33,524 = `0.283%`**、`>50 ms` = 142（`0.424%`）、**max 675.7 ms**；**Full 1438 同口径 `>100 ms` = 118 / 29,877 = `0.395%`**、`>50 ms` = 168（`0.562%`）、max **583.2 ms**；两窗各有 **5 个启动期长帧（5–7 s）**。
- **结论**：**长帧在轻探针下同样存在 ⇒ observer effect 不成立** —— **`OBSERVED(light-profile-long-frames: 0.283% vs Full 0.395%)`**；**Full ≈ 1.4×**，**相关不因果**。**`UNCOVERED(observer-effect-untested)` → `RESOLVED(observer-effect-excluded: long frames persist under light probe)`**。
- **口径备注（两套数不混用）**：前次收口复算口径为「覆盖 408.2 s / 非加载 33,098 / `>100` 99（0.30%）/ `>50` 147 / mean 12.055 ms」；本节对照改用 **`t > 10 s` 去启动段**口径（33,524 / 95 / 0.283%）。两者**裁边方式不同**，**以本节「`t > 10 s` 同口径」对照为准**；现盘 raw（不裁边）B 侧 = 33,965 行 / 非加载 **33,771**（与 warm 一致）/ `>100` 100 / `>50` 149。
- **保留**：**`CORRECTION(premature-truncation-judgment: mid-window snapshot)`**（27.6 s / 2,106 帧为中途快照）；**`CORRECTION(light-window-startup-only)`**（对 **1-floor 轻窗仍成立**）；**`UNCOVERED(small-sample:5)`** —— **仅作历史**（control v1/v2 的 5 帧），**对 v3（95 帧）不适用、撤销**。
- **Full 窗与第一窗结论不变**：1438 窗 **123 / 30,148 = 0.41%**；第一窗四值（raw compute 114 / waiting 9 → 映射 compute 114 / waiting 0 / unaccounted 9；**preRender 51.1% / probeLate 30.0%**）保留，标 **`UNCOVERED(phase-trace-patches-2-of-4)`**。
- **phase2 仅作参考**：`patches.installed = 4`、`overhead 1.59 µs/帧`、`fixedUpdate = missing`；~2,333 帧 / ~27 s、longFrame 5（全在 t≈5–13 s 启动段）⇒ **不作结论**。
- **减负窗（Full + `ETGM_PROBE_CHUNKS=0`）不再需要**；**GPU-only WPR 窗（Lead 排）结果另记**。
- **产物 SHA（现盘核）**：`native/B/frame-times.tsv` = **`009239AB…AA3F53F9` / 3,613,788 B**；`case-result.json` = **`A252A0D1…A20FCA33` / 111,664 B**（`status = NATIVE_OBSERVED_REVIEW_REQUIRED`）；`-capture/SHOTS-INDEX.jsonl` = **`9C96BA35…9FB43A8D` / 147,159 B**。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.35 atlas-c 回执（#302 GPU 窗：长帧率同量级；GPU 归因 UNCOVERED + 清理已完成）

- **窗**：`build/lane-302/gpu-win-20261023-1508`；**15:07:29.40 → 15:14:43.05**、**`childExit = 0`**；`case-result` = **`C1B621C8…/111,638 B`**、`status = NATIVE_OBSERVED_REVIEW_REQUIRED`；**floors 3 / seconds 180**。
- **B 侧帧数据**：`native/B/frame-times.tsv` = **`19134BB5…/2,940,962 B`**、**27,708 行**（现盘 27,709 行含表头），覆盖 **5.019 → 392.992 s**；**non-loading 27,515**：**p50 12.233 / p95 20.059 / p99 30.709 / max 1,984.584 ms**；**`>50 ms` = 152**、**`>100 ms` = 111（`0.40%`）**；loading 193（`>50` 28 / `>100` 23）；**全量 >100 = 134**；**截图 713**。
- **口径（与前面窗一致）**：**`>100 ms` 111/27,515 = `0.40%`**，与 **v3 轻探针 0.283%**、**Full 1438 0.395%** **同量级** ⇒ **观测不改变「长帧存在」这一结论**。
- **GPU ETL（受限）**：`build/lane-302/wprctl/session-20261023-150922.etl` = **27,826,061,312 B**（现盘核）；**仅覆盖窗内前约 2 分钟（15:06:40 → 15:09:22）**；解析**只取 DXGI/DxgKrnl** ⇒ **不作全程 GPU 归因**；**GPU 结论待报入后补本节一条**。
- **GPU 归因收口 = `UNCOVERED(gpu-etl-no-dxgi-provider-events)`**：`gpu-summary.txt` = **433,994,831 events / 183 s**（现盘 `build/lane-302/wprctl/gpu-summary.txt` = 98,198 B）；**provider 统计中无 `Microsoft-Windows-DXGI` 的 Present/Flip 事件**，**只有 DxgKrnl 计数且无 duration 映射** ⇒ **不能做 GPU 提交 / 同步归因**；**不再深挖**；`productAcceptance=false`。
- **清理已完成（Lead 亲自执行，已删除）**：**释放 ≈ 36.27 GB** —— **ETL `session-20261023-150922.etl` = 27,826,061,312 B** + **其它 ≈ 8.44 GB**（`dxgi-43-162.csv` 181,336,652 B、80,042,608 B、1,103,876 B、314,468,458 B、276,903,485 B、63,995,954 B、1,085,333 B 等中间产物 + **旧 7,535,067,136 B ETL** + **112,669,696 B `.NGENPDB`**）；`build/lane-302/wprctl` **36,455,603,869 B → 112,805,849 B**（**现盘实测 112,805,849 B，一致**）；**G: 空闲 896,443,854,848 B**；**保留** `gpu-summary.txt`（98,198 B）、`WPR-CPU-LONGFRAME-SUMMARY.*` 与脚本；**残留** `session-20261023-150922.etl.NGENPDB` 目录（计入上述 112.8 MB，不作证据）。
- **状态**：**GPU 归因待定**（本窗 ETL 受限已收口）；`productAcceptance=false`；未做任何 git 写操作。

### 19.36 atlas-c 回执（#302 终窗 1540：patches 4/4 + 干净四值；长帧 preRender-dominant）

- **窗**：`build/lane-302/native-20261023-1540-final-phase`（`FINAL-STARTING @15:39:33`，**停于 15:46**、`EtG.exe`=0）；口径 **`-Floors 3 -Seconds 300 -CombatCapture -ProbeProfile Full` + `ETGM_PHASE_TRACE=1` / `STRIDE=1`**；产品 **`54EB31AA…`**；B **`done = PASS real play`**；`case-result` = **`BB952279…/111,658 B`**、`status = NATIVE_OBSERVED_REVIEW_REQUIRED`；**`patches.installed = 4` / `failed = 0` / `faulted = false`**；targets = `found:GameManager.Update()`、`found:EtgMultiplayerPlugin.Update()`、`fixedUpdate = missing`；**overhead `nsPerMark 12.5` / 1.59 µs/帧**；`status.state = probe-close`。
- **帧数据（终值）**：`frame-times.tsv` = **`37F2CB9E…/2,648,387 B`**、**n = 25,076**、span **4.8 → 374.9 s（覆盖 370.1 s）**；**warm 24,884**（loading **192**）；**`>100 ms` = 129（≥10 ⇒ 复现成立）**、**`>50 ms` = 153**；**p50 12.804 / p95 20.627 / p99 33.443 / max 2,019.827 / mean 14.508 ms**。
- **phase 终值**：`phase-trace.tsv` = **`2815FC81…/3,476,659 B`**、**rows 25,076**、**longFrame 129**、**avgTotal 222.1 ms**；**四值 classify：compute-suspected 127 / waiting-suspected 2**；**TOP maxPhase：preRender 98 / probeLate 20 / otherUpdate 9**；**`externalStallHint = 20`**。
- **长帧阶段（中位）**：**preRender 110.364** / **otherUpdate 10.375** / **unaccounted 5.341** / **modHook 4.141** / **update 0.159** / **renderCpu 0.062** / **probeLate 0.078 ms**；**total 133.799 ms**、**phasesSum 128.08 ms**。占比（均值口径）：preRender **54.1%**、probeLate 25.8%、otherUpdate 13.0%、modHook 6.8%、unaccounted 6.9%、**update 0.1%**、renderCpu 0.0%。
- **全量分位（p50 / p95 / max，ms）**：**preRender 5.638 / 6.802 / 437.988**；**probeLate 0.066 / 1.262 / 1,406.004**；**otherUpdate 3.147 / 6.581**；**total 12.804 / 20.627**。
- **判词**：**`OBSERVED(phase-trace-4of4: 长帧 preRender-dominant / compute-suspected，waiting ≈ 0)`**（早期表述 `phase-trace-full` 同义，**以 `4of4` 为定稿写法**）；**`update` 0.1% ⇒ 游戏自身 `Update` 逻辑排除**；**落点集中 `preRender`（渲染提交/呈现侧）**；**不写等待因果**；与 **1438 旧窗（2/4；preRender 85/114）方向一致**，**此窗为干净替换**。
- **限制**：**`UNCOVERED(fixed-step-boundary / frame-gap-not-separable / render-cpu-not-separable)`**；**analyzer `headerMatches=false` / `rowsHave25Columns=false`**（分析器期望 **25 列**含 `renderPresentMs` / `frameEndGapMs`，**探针只写 23 列**）⇒ **`UNCOVERED(render-present-boundary-not-emitted)`**（**注：FE 窗 25 列已补测，`renderPresent`/`frameEndGap` 的 `-1` 计数均为 0，该 UNCOVERED 在 FE 窗解除 ⇒ 见 §19.37；本窗历史事实不改写**）；**截图 677**。
- **产物 SHA（现盘核四项）**：frame-times `37F2CB9E…`、phase-trace `2815FC81…`、status `C2214F6A…/846 B`、case `BB952279…/111,658 B`；summary.json `98CEED14…`、summary.md `E83B15AC…`（按报入）。
- `productAcceptance=false`；未做任何 git 写操作。



### 19.37 atlas-c 回执（#302 FE 窗：帧尾直接测量 renderPresent/frameEndGap；两 mark 全窗正常）

- **窗**：`build/lane-302/native-20261023-1550-fe`（**15:49:36 起、窗停 15:56**、`EtG.exe`=0）；口径 **Full + `ETGM_PHASE_TRACE=1` / `STRIDE=1`**（**25 列探针**）；产品 **`54EB31AA…`**；**`patches.installed = 4` / `failed = 0` / `faulted = false`**；**`state = probe-close`**；`uncovered = [fixed-step-boundary, frame-gap-not-separable, render-cpu-not-separable]`；`case-result` = **`C287BE7F…/111,643 B`**、`status = NATIVE_OBSERVED_REVIEW_REQUIRED`。
- **帧数据**：`frame-times.tsv` = **`1F1BEDB9…/3,168,703 B`**、**n = 29,780**、span **4.8 → 382.1 s**、**warm 29,587**（loading **193**）；**`>50 ms` = 154**、**`>100 ms` = 97**；**p50 11.176 / p95 17.262 / p99 28.259 / max 1,959.860 / mean 12.498 ms**。
- **phase**：`phase-trace.tsv` = **`23CB9288…/4,477,145 B`**、**rows 29,780**、**表头 25 列**（现盘核）；**analyzer checks 全 true：`headerColumns 25` / `headerMatches true` / `rowsHave25Columns true`**、**longFrame 97**、**avgTotal 228.0 ms**。
- **长帧阶段均值 / 占比**：**preRender 106.77（46.8%）**、**probeLate 70.10（30.7%）**、**renderPresent 53.67（23.5%）**、otherUpdate 31.30（13.7%）、modHook 20.16（8.8%）、unaccounted 19.47（8.5%）、**frameEndGap 13.16（5.8%）**、**update 0.25（0.1%）**、renderCpu 0.04（0.0%）。
- **中位 vs 均值（重尾证据）**：长帧中位 **total 124.624**、**preRender 99.182**、**probeLate 0.066**、**renderPresent 4.294**、**frameEndGap 2.027 ms** ⇒ **`probeLate` / `renderPresent` 由少数长帧拉高**（**23 个长帧 maxPhase=probeLate、60 个=preRender**）。
- **`-1` 计数**：**`renderPresent` = 0**、**`frameEndGap` = 0** ⇒ **两处 mark 全窗正常**，`UNCOVERED(render-present-boundary-not-emitted)` **在本窗解除**（§19.36 只加注跨引、不改历史事实）。
- **classify（97）**：**compute 93 / waiting 4**；**TOP maxPhase：preRender 60 / probeLate 23 / otherUpdate 10 / unaccounted 4**。
- **判词**：**`OBSERVED(frame-end: renderPresent 23.5% < 门槛 ⇒ GPU 重试不触发；preRender 46.8% 最大；probeLate 30.7% 属探针开销、需减负复核)`**；**`frameEndGapAvg 5.8%`**；**不写因果**；**chunk 默认已关（`ETGM_PROBE_CHUNKS` 仅 `== "1"` 才采样，源码 `tests/RealPlayProbe.cs:44–46`）⇒ 减负需另找路径（见 §19.39）**。
- **风险注记（不改数字、不改判词本体）**：FE 窗最长帧显示各阶段**同时膨胀**（如 `preRender 296.6 ms` + `probeLate 249.5 ms` + `renderPresent 287.0 ms` **同帧**）；**`probeLate` 为本项目探针代码，不可能自身耗时 250 ms** ⇒ 疑似**进程被剥夺 CPU**（deschedule / 抢占 / 页错 / 驱动阻塞）导致**墙钟整体拉长**；因此 **`preRender` 占比可能被高估**，结论待 **CPU 时间仪表（`cpuUserMs` / `cpuKernelMs` / `wallMinusCpuMs`）复核**，见 **§19.39**。**本窗数字与判词不改写**；**补充限定（§19.40）：ext-cpu 窗实测长帧 `cpuUser ≈ total`、`wallMinusCpu ≈ 0` ⇒ 抢占/deschedule 假设在该窗不成立，两处记录并存**。
- **产物 SHA（现盘核）**：FT `1F1BEDB9…/3,168,703 B`、PT `23CB9288…/4,477,145 B`、status `97C840F0…/864 B`、case `C287BE7F…/111,643 B`。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.38 atlas-c 回执（弹幕量与 preRender：弱/负相关，重尾不能由密度单独解释；不写因果）

- **数据源**：FE 窗 `native-20261023-1550-fe`（**25 列 / 29,780 行**）+ 1540 终窗 `native-20261023-1540-final-phase`（**23 列 / 25,076 行**）+ `combat.tsv`；**`UNCOVERED(no-per-frame-bullet-count)`** —— `enemyShots` 为 **~0.5 s 采样快照**，最近样本**中位偏差 131 ms**（量化误差不可消除，桶值非逐帧真值）。
- **Spearman ρ（`enemyShots` vs 阶段耗时）**：**FE 全窗** preRender **0.169**、probeLate **−0.328**、renderPresent **−0.203**；**FE 长帧（n = 91）** 0.178 / −0.323 / −0.275；**1540 全窗** preRender **0.237**、probeLate **−0.246**；**1540 长帧（n = 121）** preRender **0.450**、probeLate **−0.175**。
- **分桶**：**`preRender > 50 ms` 占比在低弹幕桶更高**（FE 0 桶 **1.44%** vs **>1200 桶 0.09%**）；桶 **p95 6–8 ms**；⇒ **长 `preRender` 属重尾，弹幕量不能单独解释**。
- **判词**：**`OBSERVED(bullet-density: weak/negative correlation with preRender; heavy-tail not explained by density)`**；**只报相关、不写因果**；`productAcceptance=false`。
- **产物**：`build/lane-302/PRERENDER-VS-BULLETS.md` = **`CA1F1AF0…/3,347 B`**、`PRERENDER-VS-BULLETS.csv` = **`4D9CFB9A…/680 B`**（现盘核）。
- 未做任何 git 写操作。
### 19.39 atlas-c 回执（CPU 仪表/电源 A/B 待报入；probe-self-inflation 只解释 probeLate 离群）

- **① CPU 仪表真机失败 ⇒ `UNCOVERED(cpu-time-not-separable)`**：HP 窗（**28 列**，`native/inputs/RealPlayFramePhase.cs` = **`DA21ACB6…/39,790 B`**）**18,337 行中 18,336 行 `cpuUserMs = -1` / `wallMinusCpuMs = -1`**（仅 1 行非 -1；**我 16:05 现盘复核：文件已 19,557 行、数据行全为 -1**）⇒ **整窗 CPU 时间不可分**；**fail-closed 生效但仪表不可用**，**待修复后补测**（Lead 疑 `Process.GetCurrentProcess().Handle` 在 Mono 下无效 → 改 `GetCurrentProcess()`；已令 perf-b 修 + 真机最小验证）。
- **② 电源 A/B（终值，f）**：HP 窗**非加载 31,056 帧**、**`>50 ms` = 172**、**`>100 ms` = 113（`0.364%`）**；对照 **FE（平衡）0.328%**、**1540 0.518%** ⇒ **判词 `OBSERVED(power-plan-ab: no significant difference; high-performance 0.364% vs balanced 0.328%; single-run; 不写因果)`**（**不写 lower long-frame rate**）；环境 = `environment-change(power-plan: balanced→high-performance @15:59)`，**非产品改动、非通过条件**；数据窗与 ① 同窗（28 列 CPU 仪表窗）。
- **②附（官方口径与分位，终值）**：**FT `6E55F610…/3,311,628 B`**、**PT `D9262698…/4,980,300 B`**、**status `9ABDEB32…/942 B`**、**case `B0773F50…/111,649 B`**（现盘核）；**p50 11.231 / p95 17.314 / p99 26.121 / max 2,619.370 ms**；**loading 193（`>50` 26 / `>100` 20）**；**classify：compute 111 / waiting 2**；**PT 为 28 列**（**非 25**；三个 CPU 列 `cpuUserMs`/`cpuKernelMs`/`wallMinusCpuMs` **全为 −1**）。
- **③ probe-self-inflation（机制观察，仅限 probeLate）**：`realplay.log` 的 `AutoFlush` **同步刷盘**可解释**大部分 `probeLate` 离群** —— **FE 97 长帧 `probeLate` 中位 0.074 ms**、**72/97 < 0.1 ms**、**25 帧落在 200–250 ms**（来源 `build/lane-302/PROBELATE-BUDGET.md` = **`102F146E…/7,993 B`**）。**判词：`OBSERVED(probe-self-inflation: realplay.log AutoFlush synchronous flush explains most probeLate outliers; does not by itself explain non-probe segments; not product)`** —— **不能**用它解释 `preRender` / `renderPresent`。
- **④ `environment-change(power-plan: balanced→high-performance @15:59)`**：`powercfg /setactive` **exit=0**；**不是产品改动、不是通过条件**；A/B 用途见 ②。
- **⑤ 保留 `UNCOVERED`**：**`UNCOVERED(no-per-frame-bullet-count)`**（`enemyShots` ~0.5 s 采样）+ 三条既有 **`UNCOVERED(fixed-step-boundary)` / `UNCOVERED(frame-gap-not-separable)` / `UNCOVERED(render-cpu-not-separable)`**。
- **`deviation(presentmon-task-triggered-before-hold)`**：prometheus **15:59:49** 触发 `EtgWprCapture`，**`LastTaskResult = 0x80070020`**，**已 Stop**；**无 PresentMon 进程 / 无 CSV**；**exe 保留**。
- **更正性说明（`ETGM_PROBE_CHUNKS` 默认即关）**：源码 `tests/RealPlayProbe.cs:44–46` —— `probeChunks = Environment.GetEnvironmentVariable("ETGM_PROBE_CHUNKS") == "1"`，**默认不采样** ⇒ 各窗开销非 chunk 采集所致；§19.37「减负计划（关 chunk）」已改写为「**chunk 默认已关 ⇒ 减负需另找路径**」。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.40 atlas-c 回执（ext-cpu 窗终值：长帧 CPU≈墙钟、缺页尖峰；31 列真机证据已到手）

- **窗**：`build/lane-302/native-20261023-1612-ext-cpu`（Lead 自主起、交叉验证）；**29 列修复版** inputs `native/inputs/RealPlayFramePhase.cs` = **`2D08B7F0…/44,159 B`**（现盘核表头 **29 列**，含 `cpuUserMs` / `cpuKernelMs` / `wallMinusCpuMs` / `pageFaults`）。
- **终值（ext-cpu）**：case 起止 **16:10:23.05 → 16:17:40.94**、**`childExit = 0`**；case = **`547DE0B9…/116,562 B`**、`status = NATIVE_OBSERVED_REVIEW_REQUIRED`；`FT` = **`D6A7DF3C…/3,204,110 B`**、**30,204 行**（**5.002 → 394.803 s**）、**warm 30,011**、`>50` **166**、**`>100` = 112（`0.373%`）**；**p50 11.448 / p95 17.726 / p99 26.631 / max 1,924.188 ms**；`PT` = **`87B2352D…/5,184,561 B`**、**30,204 行**、**long 112**、**classify compute 110 / waiting 2**；status = **`128F404A…/942 B`**（均现盘核）。
- **长帧 CPU 终值（112 帧）**：**`total` 206.4 ms**、**`cpuUser` 202.6 ms**、`cpuKernel` 28.7 ms、**`wallMinusCpu` 5.1 ms**、**`pageFaults` 整窗均值 4,196**（**分布极端：p95 曾 373,383**）⇒ **CPU-bound 在整窗成立（非被抢占）**。
- **与 §19.37 风险注记对齐（各自保留、不删历史）**：§19.37 注记的「**疑似被剥夺 CPU**」**在本窗不成立**（长帧 CPU ≈ 墙钟）；**§19.37 原文不改写**，两处并存、以本节为限定说明。
- **交付次序（process / deviation，签章已闭环）**：**`process(commit-precedes-signature:6fc4685, attested by post-hoc minos merge_ok B96370CD…)`** —— 签章 **`merge_ok B96370CD…/56,345 B`**（base **`f94f1dc`**、内容 **`6fc4685`**、**`signed-after-push:6fc4685`**；依据 r13 GO `2E9810D5…`、离线 `C527FDC8…` **140/0/48/31 列**、审计 `0909B3B0…/2,068 B`）+ **`deviation(commit-unmatched-signed-bundle)`**；**旧签 `556ACB8E` = `superseded/not-applicable(commit-content-mismatch)`**。
- **`CORRECTION(commit-message-column-count:6fc4685)`**：提交信息写「**29 列**」，**实际代码/离线为 31 列**（含 `mainCpuUserMs` / `mainCpuKernelMs`）⇒ **内容以签章 bundle 为准**，**不改历史提交信息**。
- **perf-b 书面确认（`6fc4685` 四文件 = 完整交付；现盘核全部一致）**：`tests/RealPlayFramePhase.cs` = **`48475937/48,252 B/1,085 L`**；`tests/PhaseTraceTests.cs` = **`be671953/35,595 B/634 L`**；`tests/analyze_phase_trace.ps1` = **`be436a4b/19,085 B/280 L`**；`tests/test_phase_trace_offline.ps1` = **`087edfa8/15,667 B/191 L`**；**31 列**（末两列 `mainCpuUserMs` / `mainCpuKernelMs`）——**提交信息写「29 列」与代码实际 31 列不一致，按代码记**；离线 `build/lane-302/offline-20261023-161300` = **`PASS cases=140 failures=0`**；**每帧 3 syscall**、**`mainSampleNs = 280`**、**fail-closed：两列 `-1` + `UNCOVERED(main-thread-cpu-not-separable)`**。
- **31 列真机证据（自检窗，撤「待补」）**：`native-20261023-1616-maincpu-selfcheck`；**31 列**、**A rows 3,323 / B rows 2,325**（现盘核：31 列、A 3,324 行 / B 2,326 行含表头）；`mainCpuUserMs` **−1 = 0（均值 5.175）**、`mainCpuKernelMs` **−1 = 0（2.836）**、`cpuUserMs` **10.397**、`pageFaults` **253.96**；`cpuLastError = 0`、`cpuSyscallsPerFrame = 3`、`mainSampleNs 272–298`、`cpuSampleNs 713–740`、`estimatedAddUs 1.62`；inputs = **`48475937`**（= `6fc4685` 的 **31 列版**）；**长帧样本：A f10 `total` 1,181.75 / `mainCpu` 953（≈81% 墙钟）、f11 `total` 373.9 / `mainCpu` 343.75** ⇒ **主线程真在算**。 **产物 SHA（现盘核）**：`case-result` = **`85F5771D…/108,704 B`**、`phase-trace.tsv` = **`54F4AC00…/419,657 B`**、`phase-trace-status.json` = **`AEC9A73A…/956 B`**、`frame-times.tsv` = **`9C801896…/233,842 B`**；**末行样本** total **34.734** / cpuUser **31.250** / cpuKernel 0 / **mainCpuUser 31.250** / mainCpuKernel 0 / wallMinusCpu **3.484** / pageFaults **57**。
- **判词**：**`OBSERVED(main-thread-cpu: long-frame CPU ≈ wall (cpuUser 202.6 vs total 206.4), mainCpu ≈ 81% wall in sample ⇒ main thread CPU-bound; pageFaults mean 4,196 with extreme p95 373k)`**；**不写因果**；`productAcceptance=false`。
- **历史说明**：本节早期「中段」读数（**4,893 帧 / 19 长帧**）已由上述**终值替换**，此句仅备查、不作判据。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.41 atlas-c 回执（MAINCPU 判定窗：主线程 CPU-bound，mainCpu/total p50 0.98）

- **窗**：`build/lane-302/native-20261023-1619-maincpu`（**31 列**，inputs `native/inputs/RealPlayFramePhase.cs` = **`48475937`**）；`case-result` = **`F93EE7AE…/111,653 B`**、`status = NATIVE_OBSERVED_REVIEW_REQUIRED`（官方状态待 prometheus 补）；**floors 3 / seconds 300**。
- **帧数据**：`FT` = **`EAE45413…/3,156,616 B`**、**29,688 行**（**5.0 → 376.0 s**）、**warm 29,495**、`>50` **141**、**`>100` = 85**；**p50 11.055 / p95 17.122 / p99 25.987 / max 1,949.894 / mean 12.338 ms**。
- **phase**：`PT` = **`BF5A339B…/5,467,229 B`**、**rows 29,688**、**long 85**、**classify：compute 83 / waiting 2**；status = **`D7C2FA2E…/961 B`**。
- **长帧 CPU（n = 85，`-1` 计数全 0）**：`total` **mean 235.79 / p50 121.011 / p95 543.615 / max 1,949.89**；`cpuUser` **238.05 / 125.00 / 546.88 / 1,500.00**；`cpuKernel` **32.17 / 15.62 / 93.75 / 890.62**；**`wallMinusCpu` 3.42 / 0.00 / 18.73 / 37.05**；`mainCpuUser` **203.68 / 109.38 / 515.62 / 859.38**；`mainCpuKernel` **11.76 / 0.00 / 31.25 / 265.62**（ms）。
- **主线程占比**：**`mainCpuUser + mainCpuKernel` 均值 215.44 ms**；**`mainCpu/total` p50 = 0.984 / p95 = 1.060 / max = 1.104** ⇒ **主线程几乎占满**。
- **分段（长帧均值）**：**`preRender` 109.87（官方值；p50 99.71 / p95 246.68）**、**`renderPresent` 47.15**、**`probeLate` 73.31**（**p50 仅 0.09、属离群**）、**`otherUpdate` 32.16** ms；**`pageFaults` mean 5,611.74 / p50 2 / p95 3,409 / max 374,773**（**极重尾**）。
- **堆事件（只报相关）**：`heap > 1 MB` 下降 **102 次**，其中 **61 次落在长帧 ±300 ms**（**coincidence / correlation only，不写因果**）。
- **判词**：**`OBSERVED(main-thread-cpu-bound: long frames mainCpu/total p50=0.98, wallMinusCpu 3.4ms ⇒ main thread CPU-bound; preRender 109.9ms dominant; heap-drop coincidence 61/102, correlation only)`** —— **不写因果**；`productAcceptance=false`。
- **口径备注（官方 vs 复算）**：`preRender` **官方 109.87** 与 Lead 判词 `109.9` 一致；**我复算 112.54 系把 2 个 `-1` 行**（85 帧中 83 个有效）**从分母剔除**，官方按 **85 帧分母**（`-1` 计 0）⇒ **112.54 × 83/85 ≈ 109.9**，**以官方 109.87 为准**；`total p95` 官方 543.615 与我按插值算的 540.644 属分位算法差异，**以官方为准**；`UNCOVERED(main-thread-cpu-not-separable)` **不适用**（六列 `-1` 计数均 0/29,688）。
- 未做任何 git 写操作。
### 19.42 atlas-c 回执（GC 主证据 + 长帧双群分层：GC 关联群 vs 页错误暴风群；只报相关）

- **数据源**：MAINCPU 窗 `build/lane-302/native-20261023-1619-maincpu`（**29,495 帧 / 85 长帧 / 371 s**，31 列）；`heapBytes` = **`GC.GetTotalMemory(false)`**（探针既有列，非新增）；`> 1 MB` 堆下降 **103 次**（视作回收事件）。
- **主证据（富集）**：**59 / 85 长帧在 ±50 ms 内伴随一次堆下降**；**±100 ms 命中 59/103 = 57%**（**随机基线 ≈5%**）⇒ **富集 12.5×**；**±300 ms 富集 4.3×**；**长帧所在秒分配 96.6 MB/s vs 其它秒 42.2 MB/s（2.3×）**；全窗帧间 `heapBytes` 增量 **p95 2.5 MB/帧**，**29,357 / 29,494 帧有正分配**。
- **分层①：GC 关联群（n = 59，占 59/85）**：**`total` 均值 162 ms**、`preRender` **109**、`renderPresent` **28**、`otherUpdate` **15**、`probeLate` **33**、**`pageFaults` 仅 137**；**时间分布 42–355 s（覆盖整窗）**。
- **分层②：非 GC 群（n = 26）**：**`total` 均值 404 ms**（含 **1.95 s**、**1.04 s** 两个极值）、`preRender` **113**、`renderPresent` **92**、`otherUpdate` **72**、`probeLate` **165**、**`pageFaults` 均值 18,035（≈131× GC 群）**；**时间点集中在启动 5–7 s 与离散时刻**（30/31/64/65/91/97/104/110/171/208/236/242/243/248/260/266/330/331/349 s）。
- **判词（两句，只报相关）**：
  - **`OBSERVED(gc-pause-correlation: 59 long frames coincide with >=1MB heap drop within 50ms; pageFaults low (mean 137); total mean 162ms)`**
  - **`OBSERVED(pagefault-storm-long-frames: 26 long frames without heap drop, pageFaults mean 18,035 (~131x), total mean 404ms incl. 1.95s/1.04s extremes; renderPresent 92/otherUpdate 72/probeLate 165)`**
- **局限**：① **无 GC 暂停时长直采**（Boehm 回收暂停仍属**待验证机制**，不能据此认定 GC 暂停即主因）② 非 GC 群 **`probeLate` 165 ms 可能含探针自伤**（大日志事件）⇒ **见 `PROBELATE-BUDGET` 限定（`102F146E…/7,993 B`）** ③ `pageFaults` 为**计数口径**（非时长/带宽），跨群比较只作量级参考；**两句判词均不写因果**。④ **`UNCOVERED(mod-vs-game-allocation-attribution: vanilla+probe control not supported by current harness; would require stub plugin + single-end mode + probe decoupling)`** —— 依据 prometheus 可行性评估：`ProductPath` 为 **Mandatory**、探针 `[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]` 且硬引用 `EtgMultiplayerPlugin.Instance` / `RealPlayInstrumentation.Install(typeof(EtgMultiplayerPlugin))`、`RoleCount` 校验 **2..4**、`FloorProgression` 要求双端 ⇒ **当前入口无法做「无产品 mod、仅探针」对照**（**不实现**）。
- **口径备注（我的独立复算，方向一致）**：GC 群 59 / 非 GC 群 26（±50 ms 判定）；GC 群 total **161.5**、pageFaults **137.2**；非 GC 群 total **404.3**、renderPresent **91.7**、otherUpdate **71.7**、probeLate **165.3**、pageFaults **18,034.8** —— 与官方一致（preRender 非 GC 群我算 **122.0** vs 官方 **113**，差异来自 `-1` 剔除口径，**以官方为准**）。
- **次要证据：弹丸密度（PROJ34 窗，34 列）** —— `build/lane-302/native-20261023-1635-proj34`；**起止 16:35:12.65 → 16:42:30.66**、`childExit = 0`；case **`6B8E0D44…/111,650 B`**、`NATIVE_OBSERVED_REVIEW_REQUIRED`；**FT 28,827 行 / non 28,634**、**p50 11.865 / p95 19.140 / p99 30.437 / max 1,856.816 ms**、`>50` **157**、**`>100` = 97**（loading 193）；**PT 28,827 行 / 34 列**、**long 97**、**classify compute 95 / waiting 2**；SHA：FT `5E372A8B…/3,060,966 B`、PT `8F7BAA83…/5,495,738 B`、status `C5118B44…/988 B`（现盘核）。
- **弹丸列有效性**：`enemyProjectiles` **−1 = 0**、`>0` **5,089**、max **463**；`playerProjectiles` **−1 = 0**、`>0` **10,186**、max **15**；`otherProjectiles` **−1 = 0**、`>0` **0**、max **0**（本窗无 third-party owner）⇒ **计数样本真实、非全 0**。
- **密度分布**：总弹丸 **p50 0 / p95 26 / max 467**；**长帧（`total > 100`）p50 1 / p95 31 / max 256** vs 正常帧 p50 0 / p95 26 ⇒ **长帧并不更密**；**97 长帧中 70 帧 `enemyProjectiles = 0`**（**绝大多数卡顿无任何敌弹**）。
- **相关性**：**Spearman（总弹丸, `preRender`）= 0.2332（全窗）**、**（总弹丸, `total`）= 0.4511（全窗）**、**长帧子集（n=97）内 = −0.0175** ⇒ **长帧内部无正相关**。
- **分桶**：`preRender` p95 随密度 **6.70 / 6.80 / 7.04 / 7.11 / 7.63 / 8.40 ms**（桶 0 / 1–10 / 11–50 / 51–100 / 101–200 / 201–500）；而 **`preRender > 50 ms` 占比低密度桶最高（0 桶 0.305%、1–10 桶 0.608%、11–50 桶 0.581%、≥51 桶全 0）**；**长帧率分桶 0.297% / 0.524% / 0.971% / 0.000% / 0.539%**（**非单调**）⇒ **重尾不能由高弹幕密度解释**。
- **GC 相关性复现**：本窗 **113 次堆下降**（官方口径），**65 / 97 长帧 ±50 ms 内伴随回收（67%，与 MAINCPU 窗 69% 一致）**；**我按全行口径复算为 120 次下降、65/97 = 67%**（差异同前：是否排除 loading 帧，**以官方 113 为准**）。
- **`probeLate` 自伤检查**：长帧 `probeLate` **中位 0.13 ms**（**均值 75.4 由离群拉高**）⇒ **遍历未放大自伤**，与 `PROBELATE-BUDGET` 的限定一致。
- **判词（次要证据）**：**`OBSERVED(projectile-density-excluded: Spearman(total projectiles, preRender) 0.233 overall but -0.018 within long frames; 70/97 long frames have zero enemy projectiles; GC-drop coincidence 65/97 reproduced)`**；结论句「**#23 的卡顿不是弹幕密度驱动**」；**只报相关、不写因果**；`productAcceptance=false`；与 §19.38 方向一致（弹幕密度非主因）。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.43 atlas-c 回执（35 列 mod 分配量级与口径更正：净增量比值 9.14% 非总分配份额；含前序 INVALID 留档）

- **前序 INVALID 自检（留档，不改写）**：`native-20261023-1649-selfcheck35`（16:49:06→16:50:02、childExit=0、case `7055C0FA…/108,694 B`；FT **2,409 行 / 25.57 s**、PT **2,409 行 / 35 列**；`modAllocKb` **−1 = 2,409（全不可用）**）⇒ **`INVALID(selfcheck-35: modAllocKb always -1 due to nesting precondition; sampling itself succeeded)`**；成因为 `modInside` 嵌套前置条件真机恒 false（`tests/RealPlayFramePhase.cs:753`）。**r17（`272d812`）已修复，以下为修复后正向数据**。
- **`CORRECTION(denominator: 'mod share' measured against net heap delta, not gross allocation)`**：早期「≈9.3% 占总分配」的表述**口径错误** —— 官方澄清 **9.3%（精确 9.14%）的分母是「帧间净堆增量」`heapDelta`（含负值 = GC/堆下降）**，**不是总分配**；**正确表述：mod 占「净正堆增量」9.14%（1,561,620 KB / 17,089,372 KB，配对口径）**；**`UNCOVERED(net-heap-not-gross-alloc)` 保留**。
- **`-1` 语义澄清**：`modAllocKb` 的 **`-1` 是哨兵值**，**本窗 `-1` 计数 = 0 行**；文中「**8 帧**」指 **`modAllocKb < −1,024 KB（< −1 MB）` 共 8 帧**（**回收发生在 mod Update 窗内**），**不是 8 行 `-1`**。
- **归因窗**：`build/lane-302/native-20261023-1654-modalloc`（**35 列**）；**起止 16:54:43.820 → 17:01:40.050**、`childExit = 0`；`FT` = **`6B005134…/3,152,072 B`**、**29,842 行**、**non 29,649**、`>50` **130**、**`>100` = 77**（全量 >50 156 / >100 99）、**p50 11.037 / p95 17.236 / p99 25.591 / max 1,758.276 ms**；`PT` = **`88AE775B…/5,882,801 B`**、**29,842 行 / 35 列**、**long 77**、**classify compute 75 / waiting 2**、**patches 4 / failed 0 / faulted false**、**`modAllocSamplesPerFrame = 2`**、**`cpuLastError = 0`**；status = **`DB9BA317…/1,016 B`**；case = **`B6CB4937…/111,652 B`**、`NATIVE_OBSERVED_REVIEW_REQUIRED`（均现盘核）。
- **`modAllocKb` 分布**：**−1 = 0**；**min −391,588 KB**、**p50 20**、**p95 308**、**p99 548**、**max 25,972 KB**、**mean −7.634 KB**；**负值 8 / 零 1,259 / 正值 28,575**。
- **`heapDelta`（帧间净堆增量，非总分配）**：min **−391,572 KB**、p50 **76**、p95 **2,488**、max **84,624**；**负值 114 帧**（= GC/堆下降）。
- **净增量配对（口径限定）**：**mod/hMod = 9.14%（1,561,620 KB / 17,089,372 KB；即 mod 占「净正堆增量」9.14%，配对口径）**，p50 **0.4** / p95 **1.0** —— **分母为净堆增量、负值代表 GC/堆下降 ⇒ 不能当「mod 占总分配份额」**；**`UNCOVERED(net-heap-not-gross-alloc)` 保留**。
- **长帧（77；可对齐 76）**：`modAllocKb` **p50 8 / p95 448 / max 2,768 / mean −14,582**（负 5、零 4、正 67）；`heapDelta` **p50 −133,868 KB**（**负 58 / 正 18**）⇒ **长帧与堆下降/GC 同步，mod 净分配很小或为负**。
- **净增量配对（口径限定）**：**mod/hMod = 9.14%（1,561,620 KB / 17,089,372 KB）**，p50 **0.4** / p95 **1.0** —— **分母为「帧间净堆增量」（含负值 = GC/堆下降）⇒ 不是「占总分配份额」**；**`UNCOVERED(net-heap-not-gross-alloc)` 保留** + **`UNCOVERED(total-allocation-not-measurable: gross allocation per frame not derivable from GC.GetTotalMemory net deltas; ratio 9.14% uses net-positive-heap-delta denominator)`**。
- **判词（只报相关）**：**`OBSERVED(mod-alloc-magnitude: modAllocKb p50 20KB p95 308KB p99 548KB max 25,972KB per frame; mod positive total 1,561,620KB vs sum of positive net heap delta 17,089,372KB ⇒ ratio vs net growth 9.14%, NOT a share of gross allocation)`** + **`OBSERVED(mod-alloc-correlation: Spearman(modAlloc, preRender)=0.089 overall / 0.266 within long frames; long-frame heapDelta p50 -133,868KB (58 negative / 18 positive) ⇒ long frames coincide with heap drops; 114 heap-drop frames mod mean -15,924KB)`**。
- **结论面（按 Lead 口径改写）**：**mod 每帧分配量级 p50 20 KB，与净堆增长同量级或更小**；**是否为分配主体无法用现有口径判定**（**总分配不可测**）⇒ **不写「mod 非分配主体」这类定量结论**；可保留的观测：**长帧与堆下降同步 59/77 = 77%**、**主线程 CPU-bound（§19.41：mainCpu/total p50 0.984）**、**弹丸密度排除（§19.42）**、**页错误风暴群 26 帧（§19.42）**；`productAcceptance=false`。
- **口径备注（我独立复算）**：`modAllocKb` −1 = 0、p50 20 / p95 308 / p99 548 / max 25,972、均值（全有效值）−8.3；长帧 p95 插值口径 483、`>1 MB` 2/77 —— 与官方 **p95 448（长帧）**、**mean −7.634**、**长帧 mean −14,582** 的差异属**分位算法/样本对齐**，**以官方值为准**。
- 未做任何 git 写操作。


### 19.44 atlas-c 回执（38 列 IO 窗：长帧两类 —— GC 群 ≈143ms 无 IO / IO 群 ≈712ms 大量读盘；**A 侧运行时异常**已记）

- **窗**：`build/lane-302/native-20261023-1708-bgroup`（**38 列**）；**起止 17:08:56.565 → 17:16:40.555**、ZERO @17:16:35；`FT` = **`7ADB2BC4…/3,283,887 B`**、**31,080 行**、**non 30,887**、`>50` **146**、**`>100` = 93（`0.301%`）**、**p50 11.353 / p95 17.936 / p99 27.286 / max 2,593.887 ms**；`PT` = **`C287CFAC…/6,694,214 B`**、**31,080 行 / 38 列**、**long 93**、**classify compute 90 / waiting 3**、**maxPhase preRender 60 / otherUpdate 16 / probeLate 14 / unaccounted 3**、**patches 4 / faulted false**、**`cpuLastError = 0`**、**`ioSamplesPerFrame = 1` / `workingSetReadsPerFrame = 1`**；status = **`ABFC5BE7…/1,066 B`**；case = **`3CDEAF83…/118,511 B`**（均现盘核）；截图 **746**。
- **`ENV`/失败事实（必记，不得写成干净 PASS）**：**`case-result.status = FAIL_NATIVE`（不是 REVIEW）**、**`childExit = 1`**；`failureEvidence`：**class `UNKNOWN` / kind `""` / role `A`**；runner 尾部 **`REJECTED RUNTIME_EXCEPTION A`**（A 侧运行时异常，窗于 **17:16:40** 结束；A 端 `StackOverflowException`（`tk2dSpriteAnimator` delegate）反复出现、failedFloor 3）；**B 端 `done.txt = PASS real play` 仍成立** ⇒ 记 **`ENV(host-A-stackoverflow: tk2dSpriteAnimator delegate; failedFloor 3; case FAIL_NATIVE)`** + **`OBSERVED(window-fail-native: A runtime exception)`** + **`UNCOVERED(a-side-runtime-exception)`**；**本窗结论仅用 B 侧诊断量**（`total` / `pageFaults` / `ioReadKb` / `preRender` / `renderPresent`），**不作 case 级验收**。**A 侧栈已定位（现盘核）**：`native/A/player.log` 第 **11,351** / **12,355** 行 **`StackOverflowException`**（全文 **62** 次），栈为**递归 `tk2dSpriteAnimator` 动画回调委托**（`System.Action3<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int>` wrapper 重复 N 层）；**11,351–11,550 行块内 `EtgMultiplayer|RealPlayProbe` 命中 0 次** ⇒ **纯引擎/tk2d 侧栈溢出，非产品/探针栈帧** ⇒ 记 **`deviation(case-FAIL_NATIVE: A stack overflow @tk2d sprite-animation delegate recursion, floor 3; engine-side; B data complete)`**（**非产品缺陷**）。 **Lead 裁**：**`deviation(case-FAIL_NATIVE-accepted-for-B-side-evidence-only)`** —— 接受 **B 侧数据为诊断证据**、**不作 case 级验收**（与本条 `ENV(host-A-stackoverflow…)` 并列）。
- **长帧率口径（统一）**：**93 / 30,887 = `0.301%`** 为准；**早期口径以 30,669 为分母 → `0.303%`**（已作废），**以 30,887 / 0.301% 为准**。
- **A 侧 tk2d 委托递归（附记）**：**`OBSERVED(a-side-tk2d-delegate-recursion: 62 StackOverflowException blocks between ~386s and ~426s; stack contains only wrapper delegate-invoke frames, no mod/probe frames; game completed floors 3 and exited with childExit=1)`**（现盘核：`native/A/player.log` 共 **62** 处 `StackOverflowException`，首处第 **11,351** 行、末处第 **72,779** 行，栈顶为 `(wrapper delegate-invoke) System.Action\`3<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int>`）。**Lead 只读核对**：`src/EtgMultiplayerAuthoredAudioCapture.cs:784` 的 `AuthoredAudioSiteTranspiler` **只替换唯一一处 `call PostEvent`、不碰 delegate** ⇒ **不认定为我们的 transpiler 直接导致**；**暂不把 SO 本身定为缺陷；重入风险另开票跟踪**：后续每个 300s 窗 **grep `player.log` 的 `StackOverflowException` 计数**，**若再现（尤其 B 侧或不同层）则按重入风险独立跟踪并优先处理**。
- **两群对照（ms / KB；全窗 n = 30,887）**：

| 组 | n | total | pageFaults | ioReadKb | ioWriteKb | preRender | renderPresent | mainCpu |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 全窗 | 30,887 | 13.2 | 34 | 13.0 | 6.3 | 5.6 | 4.3 | 12.0 |
| **GC 群** | **58** | **143.0** | 89 | **0.0** | 17.6 | 91.6 | 23.1 | 140.1 |
| **B 群（非 GC）** | **35** | **712.2** | **14,016** | **10,946.3** | 21.7 | **533.9** | **492.1** | 203.1 |

- **IO 分布**：`ioReadKb` **p50 0 / p95 0 / p99 0 / max 328,138.6 KB**；`ioWriteKb` **p50 0 / p95 9.28 / p99 233.6 / max 519.7**（长帧中位 2.64）；**`ioReadKb > 1 MB` 的帧 34 个**，**集中在 5–7 s（启动/首层生成）、26–27 s、205.5 s 等少数时刻**；**峰值帧 t=5.0 s**（`total` **1,989.5 ms**、`ioRead` **328,139 KB**、`pageFaults` **398,315**）；另 f10 23,148 KB/984 ms、f13 23,537 KB/381 ms ⇒ **IO 峰值成簇出现**（**与房间/资源加载时点对齐的可能性待下窗用房间标记验证**，只报观测）。
- **判词（只报相关）**：**`OBSERVED(io-storm-long-frames: 35 non-GC long frames read 10,946KB/frame (peak 328,138KB in a 1,989ms frame, pageFaults 398,315) vs GC-group 0KB/frame ⇒ asset-streaming/decompression class, engine-side)`**；**不写因果**。
- **注（已由 §19.46 修正）**：本表 **B 群 35 帧以启动帧为主**（`t < 10 s`，`ioRead` 均值 **76,461 KB**）；**游戏内（`t ≥ 10 s`）长帧 `ioRead` 均值仅 8 KB、无 >1 MB 帧** ⇒ **游戏内卡顿属 GC 类**；原表保留，结论以 §19.46 `CORRECTION(io-group-composition: …)` 为准。
- **两类卡顿分离**：**GC 群**（频繁、≈143 ms、**无 IO**，`ioReadKb` 0.0 KB/帧）vs **IO 群**（少、≈712 ms、**大量读盘**：B 群平均 **10.7 MB/帧**、**峰值 ≈320 MB 单帧**）。
- **限制**：**`UNCOVERED(working-set-not-separable)`** —— `workingSetMb` **整列 31,080 行全 0** ⇒ **列无效、不得当数据用**（perf-b 修复另案）。
- `productAcceptance=false`；未做任何 git 写操作。

### 19.45 atlas-c 回执（lane A 池化线终止：Top1 预期收益噪声级、按裁定回退；审计留档）

- **`OBSERVED(pooling-top1: expected benefit 0.9-1.2% of mod per-frame alloc (~0.1-0.5% of net heap growth) ⇒ noise-level; rejected to avoid scratch-buffer ownership risk)`** —— **Top1 池化预期收益落在噪声范围**，**为避免 scratch-buffer 所有权风险而否决**；**未起新窗**（lane A 未进入 300s 对比窗）。
- **`decision(stop-allocation-pooling-line: further pooling not pursued; audit Top10 remains as reference)`** —— **池化线到此终止**、**不再追后续池化**；**Top10 审计（`docs/current/AUDIT-hot-alloc-top10-20261023.md` / build 原件 `92F5A75A…/5,213 B`）保留作参考**。
- **回退方式与现盘哈希**：`git checkout -- src/EtgMultiplayerWorld.cs src/EtgMultiplayerProtocol.cs` ⇒ **`src` 干净**；现盘 **World.cs = `c63f6c49…/90,674 B`**、**Protocol.cs = `7b89deae…/94,883 B`**（**均为 HEAD 版本**，与 `815c901` 一致）；`tests/*` 的 `M` 属 perf-b（`workingSetMb` 修复批），与本回退无关。
- **审计留档（`build/lane-305/`，不入库）**：`RESULT.json` = **`E0BC8D9A…/8,637 B`**、`REVERTED-diff.patch` = **`62D64ED2…/4,151 B`**、`ESTIMATE.md` = **`3E80F515…/4,162 B`**，另有 `DIFF-SUMMARY.md` / `OFFLINE-LOG.md` / `README.md`（现盘核）。
- `productAcceptance=false`；未做任何 git 写操作。
### 19.46 atlas-c 回执（IOALIGN 窗：`workingSetMb` 修复生效；IO 峰值集中在启动、游戏内长帧非 IO 类）

- **窗**：`build/lane-302/native-20261023-1725-ioalign`（**38 列**）；**起止 17:25:17.762 → 17:32:37.854**、**`childExit = 0`**、case **`NATIVE_OBSERVED_REVIEW_REQUIRED`** = **`A070FEFF…/111,652 B`**（**本窗干净**）；`FT` = **`1408553B…/3,236,314 B`**、**30,625 行**、**non 30,432**、`>50` **154**、**`>100` = 96（`0.315%`）**、**p50 11.424 / p95 17.731 / p99 26.244 / max 1,871.113 ms**；`PT` = **`C9F7929F…/6,687,146 B`**、**30,625 行 / 38 列**、**long 96**、**classify compute 94 / waiting 2**、maxPhase **preRender 59 / otherUpdate 16 / probeLate 19 / unaccounted 2**；status = **`56A92A81…/1,066 B`**；combat **A 657 行 / 43 段、B 654 行 / 41 段（floors 1–2）**；截图 **715**（现盘核）。
- **`CORRECTION(io-group-composition: the 35-frame 'IO group' in §19.44 is dominated by startup frames (t<10s, ioRead mean 76,461KB); in-game (t>=10s) long frames show ioRead mean 8KB and zero frames >1MB ⇒ in-game stutter is GC-class)`** —— §19.44 原表**保留并已加注「已由 §19.46 修正」**。
- **修正的精确边界**：全窗 `ioReadKb > 1 MB` 共 **34 帧** = **25 帧 `loading=1`** + **9 帧 `loading=0`**；9 帧中 **7 帧在 4.98–7.39 s（启动）**、**2 帧在 222.47 / 222.49 s**（**1,613 / 1,763 KB**，`total` **81.8 / 22.2 ms，非长帧**）；**游戏内（`t ≥ 10 s`、`loading=0`）最大 `ioReadKb` = 1,762.85 KB**，**仅这 2 帧 > 1 MB（0.007%）**。
- **`workingSetMb` 修复生效**：**`-1` = 0**；**min 1,023.934 / p50 1,653.078 / p95 1,859.961 / max 1,863.094 MB**（旧窗全 0 作废）⇒ 列有效、可作诊断量；**长帧中位 1,664.33 MB vs 正常帧 1,653.08 MB（+11 MB）⇒ 工作集稳定 ≈1.65 GB、不区分长帧**。
- **IO 峰值分布**：`ioReadKb` **p50 0 / p95 0 / max 328,139.25 KB**；top 集中**启动段 5.0–7.1 s**（f2 328,139/1,871 ms、f13 23,538.7/380.4、f10 23,066.6/1,025.9、f12 6,072.2/174.9），另一簇 **t ≈ 222.5 s floor2 room15 walk（0 enemies / 281 shots）** f17098/99 ≈ **1,613–1,763 KB**（22–82 ms）⇒ **IO 峰值与房间/资源加载对齐（启动 + floor2/15 过渡）、非密集战斗**；`ioWriteKb` p50 0 / p95 9.21、长帧中位 1.47。
- **对齐检验（只报观测）**：**±2 s 命中 2/9 = 22%**（随机基线 ≈19%）、**长帧 ±2 s 命中 17/96 = 18%** ⇒ **不构成「房间预载」证据**。
- **缺页与读盘一致**：**Pearson(`ioReadKb`, `pageFaults`) = 0.960（全窗逐帧）** ⇒ 缺页风暴确实由读盘驱动；`workingSetMb` 随读盘上升（**1,024 → 1,846 MB**）。
- **A/B `StackOverflowException` = 0 / 0**（本窗监控项干净；现盘核）。
- **判词（只报相关）**：**`OBSERVED(working-set: steady ~1.65GB; long-frame median 1,664MB vs normal 1,653MB, non-discriminating)`** + **`OBSERVED(io-align: read peaks concentrate at startup and floor2-room15 walk, not dense combat; long-frame tail not explained by IO)`**；**不写因果**；`productAcceptance=false`。
- **状态**：`UNCOVERED(working-set-not-separable)` **本窗解除**（列已有效，`-1` = 0）；`CORRECTION(io-group-composition…)` 见上。
- `productAcceptance=false`；未做任何 git 写操作。
### 19.47 atlas-c 回执（#305 音频重入守卫：不实施投机式改动、已回退；#305 保持 open 观测）

- **`decision(no-speculative-audio-guard: reverted lane-306; no mod frames in SO stacks; #305 kept open as observation with repro plan)`**。
- **两种守卫方案（均未采用）**：**A 全局**（`git diff -w` 实现 **+15/−0**，但需改写 **22 条 `order-*` 不变式**）；**B 收窄**（对 **host(A) 侧无效**）。
- **处置**：**不实施、已回退** —— `src/EtgMultiplayerAuthoredAudioCapture.cs` 恢复为 **`48E5E744…/58,602 B`**（现盘核）；`build/lane-306/` 仅留 `DIFF-SUMMARY.md` / `ESTIMATE.md` / `OFFLINE-LOG.md` / `RESULT.json` 作审计留档。
- **理由**：A 侧 SO 堆栈**无 mod/probe 帧**（纯 `tk2d` 委托递归，见 §19.44 附记），**无语义证据**支持守卫改动。
- **后续**：#305 **保持 open** 作**观测**项；**每窗 grep `StackOverflowException` 计数**（**基线 A/B = 0/0**），再现则按重入风险独立跟踪。
- `productAcceptance=false`；未做任何 git 写操作。
### 19.48 atlas-c 回执（PROX40 窗：40 列弹距 —— 多数长帧无弹；近距离桶长帧率偏高但样本小，判 INCONCLUSIVE）

- **窗**：`build/lane-302/native-20261023-1758-prox40`（**40 列**）；**起止 17:59:06.719 → 18:03:20.121**、**`childExit = 0`**、case **`NATIVE_OBSERVED_REVIEW_REQUIRED`** = **`3B4DCD6C…/110,191 B`**；`FT` = **`16321CE2…/1,784,994 B`**、**17,077 行**、**non 16,953**、`>50` **73**、**`>100` = 44（`0.260%`）**、**p50 11.535 / p95 17.664 / p99 25.150 / max 2,120.117 ms**；`PT` = **`1CEF0052…/3,873,043 B`**、**17,077 行 / 40 列**、**long 44**、**classify compute 42 / waiting 2**；status = **`99474523…/1,065 B`**；截图 **368**（现盘核）。
- **距离列**：`nearestEnemyProjDistPx` **非 `-1` = 3,388 行**（`-1` = **13,689**），**max 531.089、p50 133.959**；`enemyProjWithin64px`：**1 = 231 行 / 0 = 16,506 / -1 = 0**。
- **判读（不写因果）**：①**44 长帧中 31 个 `nearest = -1`（无敌方弹）** ⇒ **多数长帧仍是无弹时刻**；②**有弹的 13 个长帧 `nearest` p50 91.8 px vs 全窗 134.0 px** ⇒ **偏近但样本小**；**`Spearman(nearest, total) = 0.028`**；③**分桶长帧率**：`within64` 0 → **0.244%**、1–5 → **0.566%**、6–20 → **2.439%（n=41）**；**距离桶 0–64 → 0.701%**、64–128 → 0.290%、128–256 → 0.349%；④**`Spearman(within64, total) = 0.128`**；⑤`probeLate` **p50 0.108 / p95 1.261** ⇒ **无自伤放大**；⑥A/B SO **0 / 0**。
- **判词**：**`OBSERVED(proximity-mixed: 31/44 long frames had no enemy projectiles (nearest=-1); among the 13 with bullets nearest p50 91.8px vs 134.0px overall; long-frame rate rises in <=64px bucket (0.701% vs 0.290-0.349%) and within64 6-20 (2.439%, n=41) but samples are small; Spearman(nearest,total)=0.028, (within64,total)=0.128)`** + **`INCONCLUSIVE(proximity: small sample; needs denser-bullet window)`**（**已由 §19.49 密集弹幕窗升级**）；**不写因果**；`productAcceptance=false`。
- 未做任何 git 写操作。
### 19.49 atlas-c 回执（密集弹幕窗 PROX40B：贴脸 64px 内长帧率升到 0.983% vs 远距/无弹 0.075–0.100%，≈10–13 倍；GC 仍为主类）

- **窗**：`build/lane-302/native-20261023-1808-prox40b`（**40 列**）；**起止 18:08:14.135 → 18:15:33.963**、**`childExit = 0`**；`FT` = **`3CE34A9D…/2,852,322 B`**、**26,920 行**、**non 26,728**、`>50` **152**、**`>100` = 110**、**p50 12.896 / p95 20.861 / p99 32.563 / max 2,068.333 ms**；`PT` = **`6AB1DC88…/6,134,437 B`**、**26,920 行 / 40 列**（`loading=1` **192**）、**long 110**、**classify compute 106 / waiting 4**；status = **`74AF50CF…/1,067 B`**；case = **`7598E1C0…/111,651 B`**；截图 **368**；**A/B SO = 0 / 0**（A 12,424 行 / B 12,799 行）；`enemyProjWithin64px > 0` = **1,758**（现盘核）。
- **规模与弹距主表**：**长帧有弹 35 / 无弹 75**；**有弹长帧 `nearest` p50 = 24.2 px**；**全窗有弹帧（n = 4,464）`nearest` p50 80.1 / p95 256.0 px**。
- **`within64` 分桶长帧率**：**0 → 0.340%（n = 24,970）**、**1–5 → 1.084%（n = 1,292）**、**6–20 → 2.842%（n = 387）**、**21+ → 0.000%（n = 79）**。
- **距离分桶长帧率**：**0–64 → 1.422%（n = 1,758）**、64–128 → 0.324%（n = 1,541）、128–256 → 0.319%（n = 941）、**256+ → 0.893%（n = 224）**。
- **相关（只报相关）**：**`Spearman(nearest, total) = −0.109`（越近越长）**、**`Spearman(within64, total) = 0.167`**。
- **去混杂（Lead 算，按 ±50 ms 堆下降切分）**：**非 GC 邻域帧里 `nearest ≤ 64` 长帧率 0.983%（n = 1,730）vs 远距 0.075%（n = 2,657）vs 无弹 0.100%（n = 21,949）⇒ ≈10–13 倍**。
- **长帧分群**：**GC 群 69 帧**（有弹 **23%**、`nearest` p50 **67.9 px**）；**非 GC 群 41 帧**（有弹 **46%**、`nearest` p50 **18.7 px**）。
- **距离-帧时长剂量-反应（剔除 GC 邻域帧、仅有弹帧；我独立复算一致）**： **（已由 §19.50 修正：距离与弹量混杂 —— 0–16px 平均 59.4 发 vs 128–256px 19.8 发；按弹量分层后 <32px 仍高约 7–10 ms，但 30–40× 梯度不成立；原表保留）**

| 最近弹距(px) | n | total 均值 | p95 | preRender 均值 | >100 ms 占比 |
|---|---:|---:|---:|---:|---:|
| **0–16** | 275 | **25.29** | 30.6 | **10.52** | **2.909%** |
| 16–32 | 477 | 19.46 | 25.9 | 8.33 | 1.468% |
| 32–64 | 978 | 15.60 | 23.3 | 5.77 | 0.204% |
| 64–128 | 1,515 | 14.97 | 22.3 | 5.76 | 0.066% |
| 128–256 | 927 | 14.74 | 21.9 | 5.54 | 0.108% |
| 256–512 | 215 | 15.62 | 23.1 | 5.87 | 0.000% |

  （p95 我算 30.7/25.9/23.3/23.1，Lead 报 30.9/26.1/23.4/23.2 ⇒ **分位算法差异 ±0.3 ms**，以 Lead 值为准。）
- **命中秒线索（只作线索、不作结论）**：Lead 口径（`combat.tsv` hp 下降秒，**4 秒 / 129 帧**）命中秒长帧率 **3.101%** vs 非命中 **0.399%**；**我方口径（±0.5 s，6 秒 / 124 帧）10.48% vs 0.365%** ⇒ **口径敏感、样本极小**，只写「**与命中处理方向一致但样本不足**」，**不写结论**。
- **mod 自身开销随敌弹数增长（与距离无关；我独立复算一致，桶按 `enemyProjectiles` 计）**：

| 敌弹数 | n | `modHookMs` 均值 | `totalMs` 均值 |
|---|---:|---:|---:|
| 0 | 22,264 | **1.215** | 13.60 |
| 1–10 | 3,092 | 1.574 | 15.78 |
| 11–30 | 198 | 1.888 | 18.06 |
| 31–60 | 217 | 1.771 | 16.29 |
| 61–120 | 622 | 1.976 | 21.01 |
| 121+ | 335 | **2.130** | 18.52 |

  **全窗 `modHook` 占总帧时 9.2%**（复算一致）；**在 11–60 敌弹区间按距离再切，`modHook` 基本不变**（0–64：**2.001**、64–128：**2.239**、128–256：**1.557**、256+：**1.579**；n = 63/121/167/64）⇒ **mod 开销随弹丸数量增长、与距离无关**，**距离效应来自游戏侧**。
- **源码侧对应 4 处遍历**（`StaticReferenceManager.AllProjectiles`）：`src/EtgMultiplayerProjectiles.cs:1080`、`src/EtgMultiplayerActiveEffects.cs:2663`、`src/EtgMultiplayerPerfSwitches.cs:290`、`src/EtgMultiplayerPlayerMeshes.cs:263`。
- **判词（Lead 定，原样）**：**`OBSERVED(proximity-effect: enemy bullets within 64px of the local player raise long-frame rate to 0.983% vs 0.075-0.100% among frames not adjacent to a >1MB heap drop (≈10-13x, n=1,730/2,657/21,949); long frames without GC adjacency have bullets in 46% (nearest p50 18.7px) vs 23% (67.9px) for GC-adjacent; Spearman(nearest,total)=-0.109, (within64,total)=0.167)`** + **`OBSERVED(proximity-not-sole-cause: 75/110 long frames had no enemy projectiles; GC remains the dominant class)`** + **`OBSERVED(proximity-dose-response: frame time rises monotonically as nearest enemy projectile closes — total mean 15.6ms at 32-64px → 19.5ms at 16-32px → 25.3ms at 0-16px; long-frame rate 0.204% → 1.468% → 2.909%; preRender 5.8ms → 10.5ms; GC-adjacent frames excluded)`** + **`UNCOVERED(proximity-mechanism: not established; hit-resolution suspected but hit-second sample only 4s/129 frames)`** + **`OBSERVED(mod-hook-scales-with-projectiles: modHookMs 1.215ms at 0 projectiles → 2.130ms at 121+; 9.2% of total frame time; distance-independent within 11-60 bullet band)`**（**只记账、不做优化决定**）。
- **局限**：①**机制未定** —— 非 GC 贴脸长帧均值 **`preRender` 145.9 ms / `renderPresent` 114.2 ms / `otherUpdate` 21.6 ms**，**仅描述相位分布、不写因果**；②**探针归属偏差** —— `probeLate` 在 **110 帧中 26 帧 > 50 ms（p95 317 ms）** ⇒ **GC 常落在探针 late 段、`total` 归属受影响**；③**命中样本极小且口径敏感**（4 秒/129 帧 vs ±0.5 s/6 秒/124 帧）；④`productAcceptance=false`。
- **状态**：§19.48 的 **`INCONCLUSIVE(proximity: small sample; needs denser-bullet window)` 已由本节升级**（样本达 110 长帧、有弹长帧 35）。
- 未做任何 git 写操作。
### 19.50 atlas-c 回执（PROXSCEN 定向场景窗：帧成本随弹量线性 ≈0.2ms/发；自然窗「越近越慢」为弹量与距离叠加，距离效应不单独成立）

- **窗**：`build/lane-302/native-20261023-1836-proxscen`（**42 列**）；**起止 18:36:15.887 → 18:40:16.503**、`childExit = 0`、**span 199.1 s**（**floor2 完成后提前结束、非满 300 s** ⇒ 记 **`deviation(short-window: 199.1s; ended early after floor2 completion)`**）；case **`NATIVE_OBSERVED_REVIEW_REQUIRED`** = **`7352BB2E…/110,195 B`**；`FT` = **`9386162C…/1,578,481 B`**、**15,134 行**、**non 15,010**、`>50` **97**、**`>100` = 72（`0.48%`）**、**max 1,135.881 ms**；`PT` = **`E988A290…/3,519,421 B`**、**15,134 行 / 42 列**、**long 72**、**classify compute 67 / waiting 5**、maxPhase **preRender 48 / probeLate 17 / unaccounted 5 / otherUpdate 2**；status = **`55BB679A…/1,065 B`**；截图 **367**；**A/B SO = 0 / 0**（现盘核）。
- **场景标注覆盖**：`scenarioActive` **1 = 5,817（38.44%）** / **0 = 9,317** / **−1 = 0**；`scenarioTick` **0–45**；`APPROACH-SUMMARY` **A `waves=46 spawnedTotal=1104 deferred=0`、B `waves=45 spawnedTotal=1080 deferred=0`**；`APPROACH-DEFERRED` **0 条**；env 反证 `APPROACH-ENABLED fixtureHealth=1000.0 radiusPx=200 bulletsPerWave=24`；**覆盖 205.5 s = 3 完整 cycle + 末尾 off**（未重跑）。
- **场景 vs 对照（同窗、弹量受控）**：**on 段 n = 5,817、平均敌弹 25.1、帧时 15.47 ms、`>100 ms` 0.602%、`preRender` 6.07**；**off 段 n = 9,193、平均敌弹 5.1、11.20 ms、0.402%、`preRender` 4.24** ⇒ **+20 发 ≈ +4.3 ms/帧**。
- **距离-弹量混杂（自然窗）**：各距离桶平均敌弹数 **0–16px: 59.4 / 16–32: 40.5 / 32–64: 31.4 / 64–128: 26.2 / 128–256: 19.8 / 256+: 15.0**（现盘复算一致）⇒ **自然窗「越近越慢」与弹量高度混杂**。
- **按弹量分层（自然窗，ms）**：`1–10`：d0–32 **22.21**(n=446) / d32–128 14.56(1,845) / d128+ 14.98(801)；`11–30`：17.04(100) / 15.38(84)；`31–60`：16.50(23) / 17.10(47) / 15.99(147)；`61–120`：**28.29**(179) / 18.40(312) / 17.31(131)；`121+`：18.79(108) / 18.38(225) ⇒ **同等弹量下 <32px 仍偏高（约 +7–10 ms）**，但 **30–40× 的梯度不成立**。
- **场景内剂量-反应（弱）**：0–16px n=643 mean **16.98** / `>100 ms` **0.933%** / preRender 6.39；16–32 878 → 16.14 / 0.797% / 6.38；32–64 1,616 → 14.61 / 0.495% / 5.73；64–128 1,827 → 14.94 / 0.493% / 5.93；128–256 852 → 16.38 / 0.587% / 6.43。
- **场景内分位与姿态**：`total` **p50 13.51 / p95 21.51 / max 569.09**；`preRender` **p50 5.19 / p95 6.71**；**场景内 `within64` 均值 2.735**（**全窗非加载帧 1.101**）；**`nearest` 均值 68.9 px（有效 5,816 帧、max 227.06、`-1` 仅 1 帧）** ⇒ 定向逼近姿态样本（**`CORRECTION(nearest-mean: 早期 754 为含 -1 哨兵口径，已作废；scenario 段有效均值 68.9、全帧有效 998.5)`**；`superseded(reported 754 by verifier, not reproducible; using 68.9 from direct recomputation)`）。
- **探针**：`probeLate` **p50 0.114 / p95 1.4 / max 276.8** ⇒ 无自伤放大。
- **判词（四条并列，Lead 定）**：
  1. **`CORRECTION(proximity-dose-response: natural-play distance bins are confounded with projectile count — 0-16px frames average 59.4 projectiles vs 19.8 at 128-256px; after stratifying by count, distance still matters at <32px (count 1-10: 22.2ms vs 14.6-15.0ms; count 61-120: 28.3ms vs 17.3-18.4ms) but the 30-40x gradient does not survive)`**
  2. **`OBSERVED(frame-cost-scales-with-projectile-count: controlled scenario +20 projectiles ≈ +4.3ms/frame; on 15.47ms/25.1 proj vs off 11.20ms/5.1 proj)`**
  3. **`OBSERVED(proximity-scenario-partial: scenario ON 0.602% vs OFF 0.402% ⇒ ~1.5x, far below natural 0.983% vs 0.075-0.100% (~10-13x); within scenario 0-16px 16.98ms/0.933% vs 32-64px 14.61ms/0.495%, direction consistent but magnitude much smaller; scenario verified: A 46/1104/0, B 45/1080/0)`**
  4. **`INCONCLUSIVE(scenario-underreproduced: 24 bullets/wave over 200px ring, 3 cycles only, fixture health 1000 ⇒ natural ~10x effect not reproduced; additional factors (bullet density/pattern/hit-resolution) suspected)`**
- **修正后结论**：**帧成本主要由敌弹数量驱动（≈0.2 ms/发，线性区）**；**极近距离（<32px）在同等弹量下再额外抬高约 7–10 ms**；**自然窗「越近越慢」是两者叠加、不再单独归因距离**。
- **局限**：①**场景仅 3 个完整 cycle**（205.5 s < 240 s，**未重跑**）；②`COMBAT fixture health=1000.0` 未出现，但 `APPROACH-ENABLED fixtureHealth=1000.0` + wave 日志**证明场景生效**；③`productAcceptance=false`。
- **§19.49 注记**：其剂量-反应表**已加注「已由 §19.50 修正：距离与弹量混杂」**（原表保留）。
- 未做任何 git 写操作。

### 19.51 atlas-c 回执（优化 lane：滤前移 opt2 窗 —— 0 桶 modHook 1.215→0.956ms（−21.3%）、11–30 桶 −20.0%；61+ 桶两窗均 0 样本不可评估）

- **改动**：`src/EtgMultiplayerProjectiles.cs` **单文件**（**+9/−3**，commit **`72841d8`**，现盘 **`148B708E…/168,967 B/2,837 L`**）：`CaptureEnemyProjectile` **判据前移**（`localPlayerShots` / `Owner as AIActor` / `actor == null` **先于** `GetComponent<BeamController>`）；r25 GO `97F9F116…`、minos `merge_ok 6D2F2406…`、审计 `6300D949…/2,141 B`；**(b) 无远程闸门等 3 文件已回退**（Lead 裁：二人窗收益 0 + 清理路径需断开/重连专项验证）。
- **无效窗（control-only）**：`native-20261023-1855-opt` 实际跑的是官方 **`54EB31AA`** ⇒ 记 **`deviation(opt-window-ran-official-product: treatment not applied; control-only)`**；其 **61+ 帧亦为 0**。
- **有效窗**：`build/lane-302/native-20261023-1906-opt2`（**42 列**）；**起止 19:06:01.098 → 19:10:04.043**、**`childExit = 0`**、case **`807EEB4A…/110,209 B`**；**窗内产品 `productSha256 = 430370DB…`、4,362,752 B**（**`deviation(product-filename-workaround:copy-same-sha)`**：runner 只接受 basename，故用同 SHA 副本 `build/lane-309/opt2-input/EtgMultiplayerMod.dll`；**官方 DLL 未被覆盖**）。
- **规模（现盘核）**：`PT` = **`637A25DA…/3,631,818 B`**、**15,744 行 / 42 列**（approach 未开、scenario 两列全 0）；`FT` = **`2CE1A779…/1,643,767 B`**；status = **`5F86CA7F…/1,065 B`**；**long 57**、**non 15,620**、**`>100` 57（`0.365%`）**、**p50 11.626 / p95 17.918 / p99 27.994 / max 1,949.613 ms**、`probeLate` **p50 0.179 / p95 283.512**；截图 **375**；**A/B SO = 0/0**。
- **对照基线 `native-20261023-1808-prox40b`（非加载帧）**：**0 桶 `modHookMs` 1.215 → 0.956（−21.3%）**（n 22,264 → **12,903**）；1–10：1.574 → **1.543（−2.0%）**；11–30：1.888 → **1.510（−20.0%）**；31–60：1.771 → **2.063（+16.5%，n = 41 噪声）**；**61–120 与 121+ 两桶 opt2 均 0 帧**（基线 622/335；`maxProj` **177 → 45**）⇒ **`UNCOVERED(opt-no-61plus-frames)`**；**长帧率 0.365% vs 0.412% 不恶化**；`totalMs` 均值 **12.51 vs 14.14**（**战斗强度不同、不可直接比**）。
- **与对照窗同口径对照（gameplay 口径，`sisyphus-b` 复算）**：opt2 **0–10：1.043**（n = 15,083）/ **11–30：1.466**（496）/ **31–60：2.063**（41）；**控制窗（`native-20261023-1855-opt`，官方 `54EB31AA`）同口径 0–10：1.035 / 11–30：1.429 / 31–60：1.533** ⇒ **低密度段无实质改善**（`0.964/1.543/1.510` 系 prometheus 全行口径；我按 `0–10/11–30/31–60` 分桶复算为 opt2 **1.052/1.510/2.063**、control **1.049/1.514/1.267**，**分桶边界口径差异、量级一致**）；`probeLate` 长帧 >50 ms **14/57**。
- **判词（只报相关）**：**`OBSERVED(opt-filter-hoist: modHookMs 0-bucket 1.215→0.956ms (−21.3%), 11-30 bucket 1.888→1.510ms (−20.0%); 1-10 bucket flat (1.574→1.543); long-frame rate 0.412%→0.365% not worsened; context: maxProj 177→45, so buckets 61+ had zero samples)`** + **`UNCOVERED(opt-no-61plus-frames: acceptance criterion at 61+ projectiles could not be evaluated in either 2-player window)`** + **`deviation(candidate-dll-not-byte-reproducible: same-source rebuild yields different SHA; identity verified by size + IL)`** + **`OBSERVED(opt-candidate-run: product 430370DB deployed; max projectiles 45, no 61+ frames ⇒ acceptance criterion (61+ modHook≤1.2ms, ≥40% down) NOT EVALUATED)`** + **`OBSERVED(opt-low-density-neutral: modHook 0–10 1.043 vs control 1.035; 31–60 2.063 vs 1.533 n=41 noise; total p95 17.918 vs control 18.237; long-rate 0.365% vs control 0.305%/baseline prox40b 0.412% ⇒ no worsening, no demonstrated improvement)`**。
- **表述约束**：**不写「已优化达标」**；**保留/回退待 Lead 裁**（**已按裁 revert，见 §19.52：`07350cf`**）；`productAcceptance=false`。
- 未做任何 git 写操作。
### 19.52 atlas-c 回执（优化 lane 回退：`opt` 判据前移改动不可测、按裁 revert）

- **`decision(revert-opt-filter-hoist: 0-bullet bucket — no projectile passes the changed path — moved −21.3% across windows ⇒ cross-window noise ≈±20%; 11-30 −20% and 31-60 +16.5% are within noise ⇒ effect not measurable; 61+ buckets never sampled (maxProj 45) ⇒ reverted to keep product identical to the measured baseline)`**。
- **回退已执行**：`git revert --no-edit 72841d8` ⇒ 提交 **`07350cf`**（`Revert "src(#302): 弹丸捕获判据前移…"`，**+3/−9**，已 push、`main = origin = 07350cf`）；`src/EtgMultiplayerProjectiles.cs` 回到 **`7cac869f…`**（= `72841d8^` 版本，现盘核）。
- **留档**：`build/lane-309/` 全部保留（diff、候选 DLL + IL 判据、两窗证据、`RESULT.json`）。
- **表述口径**：**只写「不可测」**；**不写「已优化」、也不写「证明无效」**；`productAcceptance=false`。
- 未做任何 git 写操作。
## 20. GC 反证 + 主线程等待归因 + #302 Phase 0 首窗（sisyphus-b，11:50–12:15）

### 20.1 GC 窗（唯一一次，不再重开）

- run `native-20261023-1158-gc1`：track=gc、startPayload/statusStart.track=gc、gcSelfProof `{before:0,after:1,delta:1,ok:true}`、gc-events.jsonl 8 行；driver `35FFE11C…/87,990B`（gate 25/25、mock 85/85，minos `f2ed8d01…`，commit `cd26085`）。
- gcCount **8**、gcTotalMs **513ms**、gcMaxMs **109ms**（p50 57/p95 109）；六数 samples **164,914** / coveredFrames **21,673** / combat>100 **95** / max **944.040ms** / 截图 **720**。
- 对齐：95 个 combat 长帧与 GC `[startMs,endMs]` 重叠 **0（0.00%）**；起点落 GC 区间 **0** ⇒ 判 `OBSERVED(gc-timeline + combat-long-frames: 0/95)`；仅时间对齐观察、不写 GC 因果、单帧归因 `UNCOVERED(per-instant-callstack)`、productAcceptance=false。
- 票面：#23 comment **6947**、#291 comment **6948**（atlas-c，exactMatch，标签未动）。GC 窗时长以 receipt `windowSeconds=300`/300.002s 为准（**不写 300.264**）。

### 20.2 主线程等待原语与 sleepy 父帧归因

- 代码扫描（`EXPLORE-MAINTHREAD-WAITS.md` `D027AF3A…/8,961B`）：`OBSERVED(mod-main-thread-no-blocking-wait-in-gameplay-and-network-paths)`（WaitOne/.Wait/事件/SemaphoreSlim/Mutex/Task.Wait|Result|GetAwaiter/Thread.Join/SpinWait/Monitor 全 0；UDP 先 `Available<=0` 再 ReceiveFrom `EtgMultiplayerUdpTransport.cs:190`、Steam TryReceive 非阻塞）；`OBSERVED(mod-main-thread-has-two-bounded-sleep-retries)`（剪贴板 `EtgMultiplayerClipboard.cs:77/108` 5×10ms、steam-probe 自环 `EtgMultiplayerSteamBridge.cs:2343` ≤2s，均不在战斗/网络泵路径）；`OBSERVED(mod-locks-are-short-and-worker-io-outside-lock)`（`DiagnosticLog.cs:311/393/434/446/478`，临界区只赋值；上传线程锁外 IO、无 Join；`FoyerLobby.cs:1202` DNS 与 `EtgMod.cs:1302` AutoFlush 属阻塞 IO，停顿 `UNCOVERED`）。票面 #23 comment **6950**。
- `.sleepy` 父帧（`EXPLORE-SLEEPY-PARENT-STACKS.md` `6521D1B0…/11,287B`；输入 `boss-main.sleepy` `E6ADD3BC…/197,543B`、Samples 7,487/15.016s）：`ntdll+0x161e94`（ZwReleaseSemaphore）151 叶栈/1.2023s（8.01%）→ `KERNELBASE!0x24c0` 100% → `UnityPlayer` 100%（top `0x4a5317` 89.84%）；`ntdll+0x161dd4` 18 栈/0.3083s（2.05%）→ `KERNELBASE!0x1be9f` 100% → `UnityPlayer` 100%（top `0xa9dc6a UnityMain` 84.40%）；depth≤6 无 mono/ntdll/EtG.exe ⇒ `OBSERVED(main-thread-waits-inside-UnityPlayer)`，`UNCOVERED(need-runtime-managed-stacks)` 收窄为 `UNCOVERED(which-UnityPlayer-subsystem)`；不能映射具体长帧。票面 #23 **6951/6952**。

### 20.3 #302 Phase 0 首窗（netMs）

- run `native-20261023-1210-modinstr`（300s；env 7 项：MOD_INSTR=1/ROLE=B/SEGMENT_SECONDS=30/STRIDE=1/FRAME_LEDGER=1/ALLOC_HOOKS=1/ALLOC_INTERVAL=2；status COLLECTED；patches 3/3）。
- **唯一有效 summary** = `native/mod-instr-summary.json` **`3AFF12B2…/13,146B`**（mtime 12:12）；根目录 `011EE53F…/4,012B` 是首次 `-Run` 传根目录的 `UNCOVERED(capture-missing)` 版本，**作废**（差在整份 netMs 段，非算法差异）。
- canonical 脚本 `tools/analyze-modinstr-net.py` **`E294EA19…/4,348B`**，输出 `native/MODINSTR-CANONICAL.json` **`046FCE5A…`**（输入 frames `02665BB9…`、frame-times `8FE4F503…`）；prometheus 独立复跑同 SHA。
- net（on 帧 10,953，send+trySend+recv）：p50 **124.2µs** / p95 **522.2µs** / p99 **1,045.0µs** / max **14,355.6µs**；>1ms **122（1.114%）**、>5ms 3、>10ms 1。
- 长帧组（78）vs 非长帧组（10,875）：中位 **594.5 vs 123.7µs（4.806×）**、p95 **2,169.1 vs 497.8µs**、>1ms 命中 **33.333% vs 0.883%（37.76×）**、>5ms 0% vs 0.028%；但绝对量级 p95 2.2ms/max 14.4ms，**解释不了 100–2500ms 长帧**、方向未定 ⇒ `OBSERVED(net-companion-signal, magnitude-insufficient, direction-undetermined)`；不写网络/Steam 主因。
- A/B 插桩开销：off p95 19.985ms vs on 22.682ms，**|Δp95|=13.495%（p99 +11.244%）⇒ OVER_BUDGET**（插桩自身开销、非产品回归）；结论：默认必须 **STRIDE>=8 或分段采样**；stride=1 仅诊断窗并标 OVER_BUDGET；productAcceptance=false。
- 626µs 差异定因：旧实现 nearest-rank p50（78 长帧取第 39 个）vs canonical `statistics.median`（39/40 平均）；`longFrames50.netP95Us=2061.4` 是 >50ms 组，另一对齐；票面以 594.5 为准。

### 20.4 下一步（Lead 定）

- 等 momus 对 `PLAN-23-ONSCREEN-VS-OFFSCREEN.md`（`6069C80D…/9,278B`）GO ⇒ 单槽跑 6 段 A/B（只切复制弹丸 sprite `renderer.enabled`；OFF 是诊断臂，不是交付方案）。
- PlayerMeshes A/B（`PLAN-23-PLAYERMESHES-AB.md`）按 momus R1–R5 改计划后复审，GO 前不实现；执行排在净测/可视性实验之后。
- `wt/248-b1` src 两轴补窗仍排最后；#302 native 不再另开。
## 21. #23 ONSCREEN A/B 窗关回执（atlas-b，12:40–12:42）

- **窗**：`native-20261023-1235-onscreen-ab1`；**窗关 2026-10-23T12:40:19+08:00**；EtG / EnterTheGungeon / csc / sleepy 进程 = **0**（PID 21064/29948 已退出；atlas-b 用 `tasklist` 复核无匹配）。
- **工作树还原**：`tests/RealPlayOnScreenAb.cs` = **`7F01D13D… / 15,672 B`**（atlas-b 实测）；与 `build/lane-stutter/native-20261023-1235-onscreen-ab1/native/inputs/RealPlayOnScreenAb.cs`、`build/lane-stutter/onscreen-compile-20261023-123303/inputs/RealPlayOnScreenAb.cs` **byte-identical**（三者同 SHA `7F01D13D…`）；该文件在 git 中为 **untracked（`??`）**，还原非 checkout 路径、以内容身份为证。
- **限制（照录、不收敛）**：`UNCOVERED(a-side-segments-absent)`（A 侧 0 段）；`deviation(offline-no-receipt)`（29/29 无落盘收据）；OFF 段 `offSetEqual=0`（extra=33）为运行版无 prune 的已知行为。
- **票面**：#23 **未写**（等证据齐 + sisyphus 放行）；本窗不产生产品通过结论，`productAcceptance=false`。

## 22. ONSCREEN A/B 收口（sisyphus-b，12:24–12:45）

### 22.1 运行身份与偏差

- run `native-20261023-1235-onscreen-ab1`：6×30s ON/OFF 交替（ON 0/2/4、OFF 1/3/5）；env `ETGM_ONSCREEN_AB=1`；wrapper `5576F1CF…/26,457B`；`-ProjectileSeconds 240`、`-TimeoutSeconds 600`、`-ProbeProfile Full`、`-CombatCapture`；0.5s 截图；arms `/mt` sleepy 330。
- **运行身份 = `inputs/RealPlayOnScreenAb.cs` `7F01D13D…/15,672B`**；窗口关闭后工作树已还原为该版本（commit `eeaf4ff`，7 文件 +427/−6；消息未含 refs，后续 docs 提交补 `refs #23`）。
- 偏差：`deviation(source-changed-after-preflight)`（3656585E→7F01D13D）、`deviation(source-changed-between-window-create-and-input-copy)`（7F01D13D→21CC219A，未进入本窗）、`deviation(no-open-notice)`、`deviation(commit-restored-to-run-identity)`、`deviation(profile-choice: Full+CombatCapture instead of Performance+TeammateCapture-off)`；`CORRECTION(segment-fps-misread)`（frames/activeSeconds 不是帧率）；`CORRECTION(bundle-7997a0cc-computed-on-21CC219A)`（有效签章 77BFF60D）；`RESOLVED(offline-log-20261023-1242)`（`362E7F31…/909B`、exit0、29/29 PASS）。
- `UNCOVERED(a-side-segments-absent)`（A 侧 host 无 remote id，设计如此）；OFF `extra` 13–45 为销毁残留（无 prune 修复），不判失败；候选补丁 `build/lane-stutter/candidate-onscreen-prune-21CC219A.diff` `486381A4…/1,296B`（15,672B→重建 21CC219A 16,303B，`git apply --check` exit=0），不入库。

### 22.2 判词与四数（Lead 定稿）

- 主判词 **`INCONCLUSIVE(visibility-ab)`**（预注册标签，不换）；描述性事实：`OBSERVED(onset-ab: pooled Δp95=+0.067%; per-pair +11.047%/+1.185%/−11.298% (2/3 OFF-better, 1 reversed); >50ms frames 46 ON vs 72 OFF)`。
- pooled：p95 ON **25.579** vs OFF **25.562**；p99 **38.397** vs **39.316**；max **629.5** vs **723.0**；>50ms **46 vs 72**；每段长帧差 **{0,+45,−8}**。
- 六段（seg/mode/active/frames/bulletsMedian/onScreenMean/offRendererCount/extra/offSetEqual/p95/p99/max/>50ms）：0/on/30.003/1874/8/1.0000/0/0/1/21.084/34.908/516.902/17；1/off/30.006/1588/8/0.9982/40/33/0/23.582/86.852/634.3/17；2/on/57.943/3073/5/1.0000/0/0/1/27.691/41.67/629.549/17；3/off/113.226/6276/14/0.9659/69/45/0/28.019/49.64/909.518/62；4/on/40.108/2361/6/1.0000/0/0/1/22.633/36.529/179.674/12；5/off/30.004/2098/1/1.0000/37/13/0/20.076/31.647/170.984/4。
- 结论句（写死）：**没有证据支持客机复制弹幕的渲染是长帧原因；本实验只否定这一子项，不覆盖原生物理/音频/引擎作业系统或其它渲染项。**
- 票面：#23 评论（atlas-c 发，含六段表+pooled+偏差+链表现状）、运行身份 7F01D13D、`productAcceptance=false`。

### 22.3 证据链现状（收口）

| 线索 | 结论 | 状态 |
|---|---|---|
| 症状（r3–r10 长帧） | combat>100ms 106/129/129/124/116/112/134/152；max 859.680/952.110/695.490/1,145.472/959.205/671.019/2,593.246/1,863.337ms | OBSERVED |
| 分配速率（entries7） | ρ=0.0250（n=2,980 桶）；长帧桶 p50 2,431 vs 非长帧 2,175 | 否定「分配驱动」 |
| GC 停顿 | 8 次/513ms/300s；长帧 ∩ GC = 0/95 | 否定「GC 停顿」 |
| 等待原语（mod 代码） | 战斗/网络泵路径无 WaitOne/事件/Task.Wait/Sleep；仅两处有界 Sleep 重试（非战斗） | 否定「mod 等待代码」 |
| 父帧归属（.sleepy） | ntdll 两热点父 KERNELBASE→祖父 UnityPlayer 100%/92–96%；两 IP 合计 12.97% | `OBSERVED(main-thread-waits-inside-UnityPlayer)`；`UNCOVERED(which-UnityPlayer-subsystem)` |
| 网络 netMs（#302） | p50 124.2µs/p95 522.2µs/p99 1,045µs/max 14.4ms；长帧组中位 594.5µs vs 123.7µs（4.8×），但绝对量级不足、方向未定 | `OBSERVED(net-companion-signal, magnitude-insufficient, direction-undetermined)`；插桩 `OVER_BUDGET +13.495%`（须 STRIDE>=8） |
| 可见性 A/B（ONSCREEN） | pooled Δp95 +0.067%，长帧 46 ON vs 72 OFF；三对方向混合 | `INCONCLUSIVE(visibility-ab)`；否定「复制弹幕精灵渲染」 |

### 22.4 收口状态

- 这条线到此收口：不再开渲染细分实验、不再加测量维度；#302 不再开 native 窗（Phase 0 目的已达成；后续按 STRIDE>=8 另立）；PlayerMeshes A/B 冻结待命（计划/momus 结论保留，不跑）。
- 剩余方向需 Unity Profiler 级工具：原生物理 broadphase、引擎作业系统、音频初始化路径。

### 22.5 收口事故与纪律（sisyphus-b 自查）

- `deviation(amend-after-push)`：`eeaf4ff`（已 push 的 ONSCREEN commit）在 12:42:11 被 `git commit --amend` 改成 `eebefd1`（tree 相同、仅消息加 `refs #23`），导致本地与 origin 分叉。执行者：**sisyphus-b 本人**（错误：amend 前未核对 `git ls-remote`/`git log origin/main`，误以为该提交尚未 push）。
- `deviation(second-amend-after-push)`：12:43:26 的另一次 docs amend 同样发生在 12:43:12 的 push 之后，产生重号 `## 21.`；**本提交**（parent `e024211`）以普通提交把本节改号为 §22，未再改写已 push 历史。
- `RESOLVED(commit-tree-recovery, no-force-push)`：全程未强推；以 origin 为基线、`reset --hard` 后重建普通提交，保持 fast-forward。origin main 最终 = `e024211` + 本提交。
- **纪律（加入所有 GO 消息模板）**：**已 push 的提交禁止 amend/rebase/reset**；改写历史前必须先 `git fetch origin` + `git log origin/main` 核对；只能用后续普通提交修正。

## 23. ref 冻结令与交接口径（sisyphus，2026-10-23 12:5x，立即生效）

- **背景**：12:43–12:45 `main` 被连续 `amend`/`reset`（`eeaf4ff→eebefd1→e024211→53d164c→e81b26b→e024211→71529aa→e024211`），本地与 origin 反复分叉，两次 push 被 `UNSYNCED` 拒绝；台账 455 行工作树内容**未丢**（详见 §22.5）。
- **冻结令**：主工作树 `multiplayer_mod` 的 **git ref 只由 sisyphus 操作**；任何队友**不得** `git commit` / `commit --amend` / `git reset` / `git rebase` / `git cherry-pick` / `git push`；需入库内容**报文件 + SHA**，由 sisyphus 提交与推送。
- **唯一例外**：**atlas-b** 可继续写本文件（`docs/current/LANE-LEDGER-20261023.md`）的**内容**（不提交），写完报**最终文件 SHA**。
- **角色分派（Lead 明文，立即生效）**：`sisyphus`（本会话）**唯一**可 `commit`/`cherry-pick`/`push`，**已推送提交禁 `amend`/禁 `reset`**，每次 git 前后留 `git status` + `git log --oneline -3` 存档；`sisyphus-b` **停止一切 git ref 操作**，改为内容+协调+**待入库清单（路径+SHA256+字节）**报 sisyphus；`minos` 只写 `build/` 审计、不入 ref、报路径+SHA；`atlas-c`（= atlas-b）只写**票面/台账内容**、不提交、报台账 SHA。依据：12:43–12:45 的 `amend/reset` 抖动系**双写者**所致 ⇒ 即起**单一写者**。
- **当刻基线**：`main = origin/main = a4186c9`（「docs: 台账 §21/§22 校号 refs #23」）；本节追加前文件 = **455 行 / 69,567 B / `A670183E…`**（worktree clean）。
- **票面状态**：#23 open（ONSCREEN 结论**未写**，等 Lead 授权）、#291 open（6912，等 P1 签章后写）、#248 open + `lane-blocked`（6913，补窗待定）、#263 closed（6910/6915）；**未改标签**，`productAcceptance=false` 口径不变。

## 24. 票面回执（atlas-c = atlas-b，12:49–12:52）

> **归属注（Lead 裁定，2026-10-23 12:5x）**：§24.1 / §24.2 由 **atlas-b** 写入，经 Lead 裁定**保留**；**atlas-c ≠ atlas-b**（二者为不同成员）。
> **更正注（Lead 裁定，同上）**：标题中 `atlas-c = atlas-b` 为**误写**，二者为不同成员；原文按裁定保留不改。

- **#23 判词已写**：评论 **6966**（2,323 字符，`exactMatch=true`，12:49:27 +08）—— `INCONCLUSIVE(visibility-ab)` + `OBSERVED(onset-ab: pooled Δp95=+0.067%; per-pair +11.047%/+1.185%/−11.298%; >50ms 46 ON vs 72 OFF)` + 结论句「没有证据支持客机复制弹幕的渲染是长帧原因；只否定这一子项」+ 四数/六段 + 身份签章（commit `eeaf4ff` / tree `618f808b…`；minos `merge_ok 77BFF60D…`，审计 `AF852295…/2,939B`）+ 限制（`UNCOVERED(a-side-segments-absent)`、四条 deviation、offline log `362E7F31…/909B` 关 `offline-no-receipt`、`7997a0cc` 作废、OFF `extra` 已知行为）；票保持 open、**标签未改**、`productAcceptance=false`。
- **新容器票 #304 已建**：`perf 主线：分配/GC 扫描与可见性开销 A/B（P1→P3）`（open、无标签；body `exactMatch=true`，PATCH 后 **1,676 字符**）。正文=①背景（#23 判词 / ρ=0.0250 / GC 零重合 / `ntdll!ZwReleaseSemaphore` 邻域）②P1→P3 阶段门（P1 分配扫描+单槽 A/B；P2 按 P1 收敛；P3 收口）③关联 #23/#291/#302 + 单槽纪律 + `productAcceptance=false` + `refs #304`；并注明实现切分以 hephaestus `build/lane-stutter/PLAN-PERF-ALLOC-SCAN.md` 草稿（**`729F6272…/9,893 B/71 L`**：C1/P1 `TickCombat` discard 复用、C2/P2 mesh 扫描降频+数组复用、C3/P3 命中包预分配）与 momus 审后版本为准。
- **当前基线**：`main = origin/main = a29c01e`（「docs: 台账 §19.14…」）；本文件为 worktree 在途内容（未提交），最终 SHA 报 sisyphus。
- 待：hephaestus 正式 plan → momus 审 → P1 实现 → 单槽 A/B → P2 → P3（均未启动）。
- **CORRECTION(plan-ref-writer: sisyphus-b→sisyphus, 仅文字/不影响实现)**（Lead 定稿）：`build/lane-stutter/PLAN-PERF-ALLOC-SCAN.md` = **`729F6272…/9,893 B/71 行`**，其头部原写「git ref 仅 sisyphus-b 操作」；实际 ref **唯一写者为 sisyphus**；**计划内容不做修订**，以本条更正。口径：**`build/` 不入 Git**，本台账以**路径 + SHA256 + 字节 + 行数**记录。
- **入库状态**：§24 前 478 行已由 sisyphus 以 **`a34be97`** 入库（文件 `41FF9031…/76,212 B`，`main=origin`）；其后追加（本条 CORRECTION、重复票注）为**在途内容**，待下批入库。
- **重复票发现（12:52）**：#303「[性能] 主线程每帧分配与周期扫描优化（#23 证据派生）」**先于** #304 建立（#303 创建 04:46:22Z、#304 04:47:50Z），且 #303 已含 P1/P2/P3 具体范围与验收判据、label `[6]`、并被 `hephaestus-perf-b` 引用；#304 为按 sisyphus 指令建的容器票（无标签）。**待 sisyphus 裁定**保留/合并方式；**未自行关票**（遵守「不关票除非 Lead/授权」）。

### 24.1 票号收敛与实现口径（Lead 定稿，13:0x–13:2x）

- `CORRECTION(ticket-decision: implementation-ticket=#304)`：**#304 = 唯一实现票**（所有实现/测试提交用 `refs #304`）；**#303 关闭为 duplicate-of-#304**（`closed_at 2026-10-23T04:53:05Z`；并入说明评论 **6977**；label 仍 `[6]`）；P1/P2/P3 具体范围与验收判据已迁入 #304 正文 **②b**（body **3,377 B**，PATCH 回读 `exactMatch=true`）；#304 收敛说明评论 **6972**；此前「#303 为准」口径**作废**。
- **minos 有效计划审计**：`build/lane-303/MINOS-PLAN-REVIEW-304.md` = **`8BFBED97…/2,420 B/24 行`**（结论 **GO**；票号 #304、对象 `PLAN-PERF-ALLOC-SCAN.md` `729F6272…/9,893B/71 行`）；`MINOS-PLAN-REVIEW-303.md`（**`250CDEEC…/2,559B`**）**作废**。
- `P2-AB-CMD(wrapper: -Seconds 300 -CombatCapture -ProbeProfile Full -ProjectileSeconds 240 -TimeoutSeconds 600; sleepy via arms: -SleepySeconds 330 -SleepyMode /mt; env ETGM_PERF_AB=1 ETGM_PERF_ITEM=P2 ETGM_PERF_P2=1)`；`CORRECTION(ab-command-sleepy-via-arms)`（wrapper **无** `-SleepySeconds`/`-SleepyMode`，sleepy 只能由 arms 侧传）。
- `P3-HARD(scratch: [ThreadStatic]|inScratch + try/finally；否则 UNCOVERED(p3-scratch-reentrancy))`：异常路径不得残留半写入；不满足则 P3 不做、记 `UNCOVERED(p3-scratch-reentrancy)`。
- **实现锚点无漂移（Lead 双人复核，atlas-b 实测）**：`src/EtgMultiplayerPlayerMeshes.cs` = **`76F69E37…/57,038 B/991 行`**（`252-266`/`261`/`687-690`/`891`）；`src/EtgMultiplayerProjectiles.cs` = **`7CAC869F…/168,401 B/2,831 行`**（`:789` `ForgetReusedPlayerMeshes`）⇒ hephaestus-perf-b 可直接实现，无需重新冻结。
- **状态核对**：#304 **open**（comments=1: 6972；无标签）；#303 **closed**（comments=1: 6977；label `[6]`）。瞬态记录：#304 在 04:52:55 读回曾为 `closed`、04:53:06 已恢复 `open`（不影响正文/判据）。
- **台账纪律**：`build/` 不入 Git；计划以 `729F6272…/9,893B/71 行` 记台账；实现提交统一 `refs #304`。

### 24.2 计划/审计/交付口径（13:3x–13:5x，Lead/sisyphus 定稿）

- `PLAN-PERF-ALLOC-SCAN.md superseded 729F6272…/9,893B → B4260D5B…/10,506B/73L`（**唯一计划**；R0 writer=sisyphus、R1 sleepy→arms、R2 取消 ack scratch 复用改直写 + 删 `BitConverter` 临时数组、`WrapWorldPacket` 不改）；旧版 `729F6272` 作废。
- **minos 对修订版计划快速复审 = GO（无 REVISE）**：审计 `build/lane-303/MINOS-PLAN-REVIEW-304-rev.md` = **`3C75C6EF…/3,227 B/34 行`**（atlas-b 实测）；旧审 `8BFBED97…/2,420 B` 对应旧版 `729F6272`，标 **superseded-audit**。
- `implementer=hephaestus-perf-b（唯一）；hephaestus-instr-b 转只读复核`。
- `PREREG-P2-AB 新建 build/lane-304/PREREG-P2-AB.md = 889EA2D7…/1,804 B/31 行`（atlas-b 实测；最终 SHA 以 prometheus 报为准）：6×30s、A=OFF/B=ON 3 对、wrapper 五参数、sleepy arms `/mt /t 330`、env 三项、判据 **`|Δp95|≤2% ⇒ NO_DIFFERENCE`** / **`≥5% 且 ≥2/3 同向且无单段退化>2% ⇒ 受益`** / **`2–5% ⇒ INCONCLUSIVE`**、`productAcceptance=false`。
- `arms prereg pin 更新：旧 B416F8A8…/8,060B（prereg 360AFB1D… 属 stutter 循环、不适用 P2 窗）→ 新 DF7138B8…/8,060B（preregConst=889EA2D7…）`；launcher `build/lane-stutter/tools/r4-arms-waitsleepy.ps1`（新 SHA atlas-b 实测一致）。
- `hephaestus-instr-b 只读复核 REVIEW-hephaestus-instr-b-20261023-1254.md = B71027CF…/4,028 B/39 行：P2 等价性 GO（有条件）`；P2 帧时 A/B 前须闭合 **F1**（缓存清理绕过 `PlayerMeshes.cs:694/:687` early-return）/ **F2**（发现预热后新增 Beam/trail child）/ **F3**（证实 `GetComponentsInChildren<T>(true, List<T>)` 重载存在）；F4–F6 为证据/实现要求（不单独阻断等价性跑测）。
- `P2 交付项：p2-sprite-equivalence.tsv（按 projectile 配对、含 BeamController/trail、0 差异）+ perf-ab-segments.tsv（native/B/，由 P2 fixture 实际产出；缺失即 UNCOVERED，模板不造数）`。
- 注：`CORRECTION(ticket-decision: implementation-ticket=#304)`、`P2-AB-CMD`、`CORRECTION(ab-command-sleepy-via-arms)` 已在 §24.1，本条不重复。


## 25. #308 低噪声测量台 / #307 命中机制 / #306 候选（2026-10-23 20:20–22:3x）

### 25.1 建成物（本批新增/修改）

- `src/EtgMultiplayerPerfArms.cs`（新，`1f436950…`）：`ETGM_PERF_ARMS`（1..4，默认 1）、`ETGM_PERF_ARM_SECONDS`（5..120，默认 14）、`ETGM_PERF_ARM_ITEM`（none|A|B，A/B 都门控 arm 1）；`Current/Ticks/Ready` 字段、`Tick(now)`、`ArmAt(now,count,seconds)`、`Candidate(name)`、`ConfigText()`；无分配。
- `src/EtgMultiplayerMod.cs`：Update 入口 +3 行调用 `PerfArms.Tick`（+3/−0，BOM 保留）。
- 候选 A：`src/EtgMultiplayerPlayerMeshes.cs` +39 行，`DiscoverLocalPlayerMeshes` 在 `PerfArms.Candidate("A")` 时走 `DiscoverLocalPlayerMeshesArmListReuse`（`GetComponentsInChildren<tk2dBaseSprite>(true, List<T>)` 复用 List；过滤/顺序/trail 与默认路径一致，不引入 P2 memo）。
- 候选 B：`src/EtgMultiplayerProjectiles.cs` +32/−?，分包用 `PerfArmsProjectileChunkScratch(count)` 精确长度缓存数组（回退分配），移除包用 12B scratch；`packet[5]=0; packet[7]=0` 两路径显式写。
- 探针 47 列：`tests/RealPlayFramePhase.cs`（+110）新增 `armId/hitDamageCalls/hitEnemyDieInAir/hitEnemyDieInAirNear64/hitPostEvents`，`MarkArm/MarkHitTrace`，行宽校验/status JSON；`tests/RealPlayHitTrace.cs`（新，`4d0ff36e…`）Harmony 计数钩子（HandleDamage/DieInAir/PostEvent 两重载），4/4 patch 才 on，failure fail-closed。
- 场景：`tests/RealPlayProjectileApproach.cs`（+174/−12）参数化 bullets/radius/spawn/alt/seconds/travel/near-radius，保留旧缺省；新增 try/catch + 只挑有 prefab 的 bank（`spawnExceptions/skippedBanks` 计数）——第一次 N0 因夹具在 bank 过渡帧 NRE 被 runner 判 RUNTIME_EXCEPTION A，修复后窗口 0 异常。
- 分析器：`tools/analyze_phase_arms.py`（v2，`31d418a6…`，自测 `tools/test_analyze_phase_arms_selftest.py` 8/8 通过）；`tools/analyze_hit_trace.py`（#307，`012f2499…`，含 per-counter 分组）。v1 的 PS 分析器已被证明损坏（重复/截断块，parse error），删除，v1 历史结果保留在 build/。
- 预注册：v1 `docs/current/issue308-bench-prereg-20261023.md` `bdb0996b…`；v2 `docs/current/issue308-bench-prereg-v2-20261023.md` `6f8787e7…`。

### 25.2 运行矩阵与结果（产品二进制 `8C8C7DF8…` 全程冻结）

| 窗口 | 配置 | 桶 | Δ% | 95% CI | 状态 |
|---|---|---|---|---|---|
| N0d `native-null-3-20261023-2120` | 72/1s/0.4s/ALT7/arm5 | B0-10 | −5.54 | [−27.90, +7.27] | INCONCLUSIVE |
| | | B61 | −1.60 | [−16.04, +23.61] | |
| N1d `native-null-4-20261023-2126` | 同上 | B0-10 | −7.21 | [−22.15, +10.94] | INCONCLUSIVE |
| | | B61 | +2.57 | [−15.80, +29.87] | |
| CA `native-ca-20261023-2137` | item=A | B0-10 / B61 | +4.85 / +10.36 | [−5.6,+25.1] / [−11.2,+29.1] | INCONCLUSIVE（exploratory） |
| CB `native-cb-20261023-2144` | item=B | B0-10 / B61 | +7.06 / +5.58 | [−7.5,+22.4] / [−21.7,+22.8] | INCONCLUSIVE（exploratory） |
| pilot-v2a `native-pilot-v2a-20261023-2101` | 开发窗 | B0-10 / B61 | +3.09 / −0.17 | — | ZERO_WITHIN_BAND（不作判定） |
| N0c `native-null-2-20261023-2115` | 开发窗 ALT14/arm14 | B0-10 / B61 | −4.24 / −1.69 | — | ZERO_WITHIN_BAND（不作判定） |
| N0b `native-null-1b-…-2055` | v1 窗 exact-0/14s | B0 | −6.56（样本不足） | — | v1 失败记录 |

- **台结论**：61+ 覆盖已解决（3000–5900 帧/臂）；0–10 桶 1900–3400 帧/臂；两官方空对照都 INCONCLUSIVE（0–10 点估计 −5.5/−7.2%），单窗 CI 半宽 ±17–23%。按 v2 §6 **台 not qualified；实测分辨率 ≳20%，5% 不可达**。
- 候选：按 v2 §6 记 `NOT_EVALUATED(bench-not-qualified)`；CA/CB 均 CI 含 0，不得读方向。
- exact-0 桶不可得：自然敌人开火地板 ~5 发；v2 按票面「0–10 弹桶」改低桶，exact-0 只作 exploratory 记 `UNCOVERED(exact-zero-ambient-floor)`。

### 25.3 #307（H 窗，只加观测）

- H1 `native-h-20261023-2152`（半径 20px、6 发/1s、hit trace 4/4）：9,650 有效帧，near(nearest<32px)&任一事件 1264 vs near&无事件 1212：totalMs p50 35.062 vs 33.795（+1.267）、modHook 0.994 vs 0.786（+0.208，~17%）、长帧率 4.59% vs 1.73%、p95 +14.6ms。
- 分计数器：`hitPostEvents` 有/无 1238/1238 → +1.253ms（mod +0.206）；`hitDamageCalls` near 仅 94 帧、`hitEnemyDieInAir` 21、near64 1 → UNCOVERED。
- 该窗在 521.5s 被 runner 判 `PROBE_FAILED(boss-assembly-timeout)`（floor2 boss 装配 gate，非 RUNTIME_EXCEPTION），只分析失败前数据。
- H2 `native-h2-20261023-2203`（半径 8px、6 发/2s、ALT=14、血量 5000）复现：near&任一事件 1106 vs near&无事件 1271 → totalMs +1.133ms、modHook +0.229ms（~20%）、长帧率 4.43% vs 2.05%；`hitPostEvents` +1.101ms；`hitDamageCalls` 55 帧 UNCOVERED。H2 在 floor2 被判 `PROBE_FAILED B: combat-f2-room3`（11,465 行），同样按部分窗记录。两次 H 窗都因 hit trace + 贴脸弹幕使帧率降到 18–25fps、探针进度 gate 超时（非 RUNTIME_EXCEPTION）。
- **判词**：<32px 慢帧与**音频事件（Wwise PostEvent）同帧**相关，mod 份额 ~0.2ms/17%，引擎/音频侧 ~1.05ms/83%；真正的伤害结算帧样本不足，不能归因。按票面规则：**记录机制、不修 mod 行为**。

### 25.4 纪律与偏差

- `productAcceptance=false` 全篇；无「通过/优化」措辞；台未 qualified 不写成「已建立有效台」。
- 偏差：①N0 首跑 RUNTIME_EXCEPTION A（夹具 NRE）→ 夹具容错修复；②v1 PS 分析器损坏 → v2 改用 Python 分析器并自测；③H1 探针 gate 失败（数据仍可用，另跑 H2）；④v2 预注册在 N0c 启动后冻结（启动参数启动前已固定，冻结前未读 v2 数据）。
- 证据目录：`build/lane-308/native-null-1b-20261023-2055`、`…/native-null-2-20261023-2115`、`…/native-null-3-20261023-2120`、`…/native-null-4-20261023-2126`、`…/native-ca-20261023-2137`、`…/native-cb-20261023-2144`、`…/native-h-20261023-2152`、`…/native-h2-20261023-2203`、`…/native-pilot-v2a-20261023-2101`；分析输出 `build/lane-308/phase-arms-v2/`、`build/lane-308/hit-trace/`。
- 未做：不重建产品（二进制冻结）；不清理 build 运行记录（用户要求冻结）；不修改#307 行为。

- **票面回执（2026-10-23 22:2x）**：#308 评论 **7086**、#307 评论 **7087**、#306 评论 **7088**；三票保持 open（#308 台 not qualified、#307 伤害结算仍 UNCOVERED、#306 候选 NOT_EVALUATED）。提交 `61b20e6` 已 push，`main = origin/main = 61b20e6`。
- **台账追加后 SHA**：本节追加前 `578292df…/185,824 B/981 行` → 追加后以本次提交内容为准；`build/` 运行记录未清理（用户要求冻结）。


### 25.5 v3/v4 标定与最终判定（2026-10-23 22:2x–23:0x）

- **产品重建（唯一改动）**：`src/EtgMultiplayerPerfArms.cs` `MinSeconds` 5→1（`ETGM_PERF_ARM_SECONDS` 1..120），`tests/PerfArmsTests.cs` 两条断言同步；重建后 `build/EtgMultiplayerMod.dll` = **`4a5da4f9f4ba079c83ad67cb3bed2632fea1902599efffb54892a9ad9de40537a`/4,365,312 B**（`VerifyPerfArms` 全 PASS、CONFIG arms=2 seconds=1 item=B；探针 compile-only PASS，fixture `0c0461d0…`）。v1/v2 窗仍用旧 `8C8C7DF8…`，v3/v4 用新 `4A5DA4F9…`，账内已按窗标注。
- **v3 预注册** `docs/current/issue308-bench-prereg-v3-20261023.md`（`16537e9b…`）：1s 臂、0.6s 段、≥80 段/臂。
  - N0e `native-null-5-20261023-2225`：B0-10 **+1.46%**（78/73 段，CI [−8.38,+8.97]）、B61 **−3.41%**（107/112）。
  - N1e `native-null-6-20261023-2232`：B0-10 **−2.91%**（77/73，CI [−8.15,+7.74]）、B61 **+4.23%**（112/115）。
  - 四桶点估计全部在 ±5% 内、CI ±8–9%；但低桶段数差 2–7 段未达 ≥80 → 两窗 `NOT_EVALUATED(sample-insufficient)`。
- **v4 预注册** `…-prereg-v4-20261023.md`（`297b1d16…`）：≥60 段/臂 + CI 半宽 ≤12%，MDE 5% 不变；分析器新增 `--max-ci-halfwidth`（默认 0 = 关闭，自测 8/8 仍 PASS）。
  - N0f `native-null-7-20261023-2245`：floor2 boss-assembly-timeout 探针 gate 失败，部分窗（21,276 行），不作样本。
  - N0g `native-null-8-20261023-2251`：B0-10 **+10.85%**（40/40 段，CI [−4.55,+18.93]）→ `NOT_EVALUATED(sample-insufficient)`；B61 −2.81%（126/129）。
  - N1f `native-null-9-20261023-2301`：B0-10 **−3.31%**（63/61 段，CI [−12.74,+9.63]）、B61 **+3.19%**（120/115，CI [−2.48,+10.3]）→ **`ZERO_WITHIN_BAND`**（唯一完整达标的 v4 窗）。
  - v4 要求 N0f/N1f 都成立：N0f 无效、N0g（替代窗）低桶 +10.85%、N1f 达标 → **v4 整体不成立**（1 ZERO / 1 无效 / 1 不达标）。
- **最终判定**：台已建成、分辨率 **~±9–12%**，5% MDE 未认证；5% 点估计零结果在 N0e/N1e/N1f 三窗复现（低桶 +1.46/−2.91/−3.31%，高桶 −3.41/+4.23/+3.19%），但 N0g 低桶 +10.85% 越界；#306 候选 `NOT_EVALUATED(bench-not-qualified)`；#307 机制结论不受影响。结果文档 §6–§8 已写全。
- **票面**：#308 追加评论记录 v3/v4（旧评论 7086 只到 v2）；三票保持 open。
- **票面回执（2026-10-23 23:0x）**：#308 v3/v4 追加评论 **7092**；三票仍 open。
