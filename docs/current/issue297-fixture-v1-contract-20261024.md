# #297 snapshot/receipt v1 契约（lane 297-a1，tests-only）

- 日期：2026-10-24 (+08) | owner：hephaestus-297-a1 | 票：#297 | lane worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-297-a1`（分支 `wt/297-a1`，base `302f7c0`）
- 用途：#297 房间敌人快照 / 回卷 / 重生夹具的收据与快照格式；**#298 lane 只读复用本契约与 DTO**（Boss 侧 Intro/装饰实现不在本契约范围，字段仅保留）。
- 性质：tests-only 夹具观测格式。**productAcceptance 恒 false**，收据不是产品通过承诺。

## 1. 文件与所有权

| 文件 | 角色 |
|---|---|
| `tests/RoomSnapshotReceipt.cs` | 共享 DTO v1（**本 lane 独有所有权**；#298 只读引用，不改） |
| `tests/RealPlayRoomSnapshotFixture.cs` | #297 房间侧夹具实现（#298 不写本文件） |
| `tests/run_room_snapshot_fixture.ps1` | runner：List/ValidateOnly/CompileOnly/PlanOnly/AggregateResult/AggregateSuite/LaunchGame |
| `tests/analyze_room_snapshot.py` | 独立复算/校验器（Python 3.7，无第三方包） |
| `tests/fixtures/room-snapshot/cases.json` | case 目录（snapshot/rewind/respawn × repeat≥3） |
| `tests/fixtures/room-snapshot/room-snapshot.schema.json` | v1 JSON Schema（draft-07） |

## 2. 版本与硬性约束（v1）

- `schema=1`；`cameraView` 只能是 `room`（本 lane 强制；runner/analyzer 双重校验）。
- `productAcceptance=false` 是常量语义，任何 `true` 均判无效。
- `uncovered[]` 必填（可为空数组）；缺观测通道、保真度未证、外部监测未覆盖必须落项，**不得用「跑通」顶替**。
- `inputRestored="NA"` + `inputRestoredNote="fixture-injects-no-input"`：本夹具不注入输入，禁默认 true。
- `externalMonitoring` 必填对象；离线 `tool="none", covered=false`；native 窗口必须记录 attach/起采时机/覆盖帧数，未覆盖 → `UNCOVERED(no-coverage)`。
- 夹具自身失败写 `INVALID(<分类>)`（如 `INVALID(no-exit)`、`INVALID(no-reentry)`、`INVALID(reset-exception:<type>)`、`INVALID(identity)`、`INVALID(no-combat-room)`），不静默重试、不刷样本。
- 符号：`namespace EtgMultiplayer.Tests`；C#5/Unity 2017.4 兼容；`[Serializable]` public 字段（Unity JsonUtility 可序列化）。字段只增不改语义；改语义 → `schema=2` 且先与 #298 lane + sisyphus 商定。

## 3. 逐 case 收据（`result-<caseId>.json`，每轮一份）

必填：`schema, issue(297), runId, suiteRunId, caseId, action, repeatIndex, repeatsRequested, observeFrames, status, error, argv[], candidateSha256, fixtureSha256, deployedSha256, cameraView(currently room), cameraZoom, roleMode(actor|observer), roleA, roleB, launchStartUtc, launchEndUtc, launchSeconds, windowStartFrame, windowEndFrame, windowFrames, observationDrops, inputRestored(NA), inputRestoredNote, nativeUnityExecution, productAcceptance(false), snapshots[], diffs[], negativeControls[], externalMonitoring{}, uncovered[]`。

- `runId = <suiteRunId>-<caseId>`；`caseId = <action>-r<k>`。
- `snapshots[]`：`{path(相对收据目录), sha256, kind}`；kind ∈ `baseline | after-rewind | after-respawn | after-respawn-enter | intro`。
- `diffs[]`：`{item, expected, observed, equal, reason}`；`equal=false` 必须带非空 `reason`。容差：敌人位置 ≤0.25 world units（4×1/16 cell）、同类敌人血量 ≤0.5；装饰按 kind+位置 ≤1 匹配，比较 present/visible/broken/materialState。
- `negativeControls[]`：≥5 条且全 `passed=true`（schema 缺 candidate/runId/argv、cameraView=native、productAcceptance=true；有敌人时再加 diff 扰动/缺敌两条）。

## 4. 快照（`snapshots/<caseId>/*.json`）

- `room{name,guid,category,baseX,baseY,width,height,procedural,visibility,visibilityCurrent}`。
- `camera{view(room),zoom}`；`entry{frame,seconds,phase}`（phase=抓取点标签）。
- `enemies[]`：`slot, enemyGuid, name, cellX, cellY, posX, posY, health, maxHealth, spawnGroup, wave, phase(enter|combat|exit), spawnFrame, firstSeenFrame, clip, rendererEnabled, vfx[]`。
  - `phase`：`exit`=actor.IsGone；`enter`=本轮夹具 spawn 后 ≤2 帧；其余 `combat`。
  - `vfx[]` 只记对象级名字（ParticleSystem），不代表视觉验收；音频/像素/粒子观感 = `UNCOVERED`。
  - `spawnGroup/wave` 只记活动敌人层（`active-enemies`/0）；真实波次/增援层不在对象级暴露 → 不作为波次判据。
- `decorations[]`：kind ∈ `Door | FlippableCover | MinorBreakable | TallGrassPatch | DecalObject | Light | Other`；Door 记 `materialState=open|closed;locked=...;mode=...`；Light 记 intensity。
- `boss`：`introDoer(GenericIntroDoer|none), phases[], phaseFrames[], clips[], musicEvents[], bossCardSeen, skipPath`（#298 字段保留，本 lane 不判 Boss）。

## 5. suite 收据（`suite-result.json`，每次进程一份）

必填：`schema, issue, suiteRunId, status, error, argv[], mode, roleMode, roleA, roleB, cameraView(room), candidateSha256, fixtureSha256, deployedSha256, launchStartUtc, launchEndUtc, launchSeconds, wallClockSeconds, windowStartFrame, windowEndFrame, windowFrames, repeatsRequested, observeFrames, inputRestored(NA), inputRestoredNote, nativeUnityExecution, productAcceptance(false), externalMonitoring{}, cases[], uncovered[]`。

- `cases[]`：`{caseId, action, repeatIndex, status, receiptPath(相对), receiptSha256, snapshotCount, diffCount, unequalDiffs, uncoveredCount}`。
- 一个 suite = 一次窗口内一次进程；A/B 两个进程各写自己 tree 下的 suite。

## 6. 独立复算（analyzer 判据）

`python tests/analyze_room_snapshot.py --suite <suite-result.json>`：

1. suite/收据必填字段、schema/issue/cameraView=room/productAcceptance=false/inputRestored=NA；
2. 每个 `snapshots[].sha256` 重算并比对；
3. 按快照 JSON 独立重算 baseline vs `after-<action>` 的 enemy/decor/room diff，与收据 `diffs[]` 逐 item 比较 equal/reason；
4. 每个 action 的重复数 ≥3；`negativeControls[]` 全过；
5. 输出 `analysis.json`；失败 exit 2。
- `--selftest`：临时目录合成收据/快照（非实机证据），断言合法样例通过、缺字段/sha 漂移/扰动 diff/N<3/cameraView=native/productAcceptance=true/负控失败均被拒。

## 7. 离线门与 native 用法

- 离线门：`pwsh -NoProfile -File tests/run_room_snapshot_fixture.ps1 -CompileOnly -OutputDirectory build/lane-297-a1/compile-<ts>`（csc 4.0/C#5，fixture+DTO 两源；PS7 AST 解析），`analyze_room_snapshot.py --selftest`，`-PlanOnly`。
- native（只有 prometheus，一次窗口多 case）：
  `-LaunchGame -NativeWindowId <id> -CandidateManifest <retained receipt> -FixtureDll <from CompileOnly> -ExternalMonitoringRecord <json> -Actions snapshot,rewind,respawn -Repeat 3 -Roles A,B`
  A 先起（`fixture-ready-A.txt`），B 后起（错峰）；每端 9 case ⇒ 18 份独立收据 + 2 份 suite；预计 ≤210s、timeout 300s。
- 缺 `-NativeWindowId`/`-CandidateManifest`/`-ExternalMonitoringRecord` 时 `-LaunchGame` 必须 throw，不得静默启动。

## 8. UNCOVERED（首版如实保留）

1. vanilla reset 对已破坏 cover/草/桶的恢复保真度未证（差异逐项 reason，不假定相等）。
2. Boss 已给奖励后 reset no-op（Boss 侧归 #298）。
3. procedural 房不重实例化 placedObjects（回卷需 Path S，fidelity 风险记录）。
4. 音频听感/材质像素/粒子视觉仅对象级记录。
5. 3/4 人、24 Boss、#122–#214 93 张小怪票不逐一覆盖；本夹具不替表现票下结论。
6. `spawnGroup/wave` 只到活动敌人层，不还原真实增援波次。
7. 本契约描述的 native 路径本单未执行；离线门通过 ≠ 实机行为通过。

## 9. GPL 边界

只参考 ETG-Gameplay-Dashboard（GPL-3.0-only）的行为/API 面与文档路径；不复制其代码/二进制/资源/反编译产物；不加载其运行时；夹具与 analyzer 100% 自写。

## 10. #298 复用方式

- 只读引用 `tests/RoomSnapshotReceipt.cs`（加入自己的 csc 源列表）与本文档；不要修改 DTO 字段语义。
- Boss 侧收据使用同一 `SnapshotReceiptV1/SuiteReceiptV1` 形状，issue=298；`cameraView` 仍为 room；`productAcceptance=false`；`uncovered[]` 必填。
- 如需新增 Boss 专用字段：先与本 lane 报 `DTO-CHANGE-REQUEST`（字段名/类型/默认/是否破坏 v1），本 lane 落地后再引用。
