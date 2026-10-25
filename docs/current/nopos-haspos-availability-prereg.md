# PREREG（草案）：`SameSampleRevision` 不恢复 `hasPos`/`lastPacketTime`（离场门前置缺陷候选）

> 状态：**草案，待 Lead 批**。#92 lane 起草，尚未动码。票号待 sisyphus/Lead 分配；文件名可按分配结果重命名（docs-only）。

## 1. 身份锚
- 观测基线：`src` 树 `3312b24a`（post-#324）、`main` = `4ee913f6`（窗口在更早 main 起跑，产品身份以 `src` 树为准）。
- 证据来源：#92 `GO-92d` 窗（A/B 双方日志）与 `docs/current/issue92-dragun-prereg.md` §9.25；定性按 §9.24.1 **4a**。

## 2. 机制（现源码事实，逐行核过）
- `src/EtgMultiplayerSession.cs:349-357 ResetRemotePoseSpatialState`：`hasPos=false`、`hasPoseSourceTick=false`、`lastPacketTime = lastPoseRenderTime = poseUpdatedAt = -99f`，**保留 `poseSourceTick`**（注释：source sequence/clock 必须跨楼层存活）。
- `:526-527 player.poseSourceTick = sourceTick;` 在分支**之前**赋值。
- `:528-544 if (accepted.SameSampleRevision) { … return; }`：更新 `netPos/lastPos/history/flags/floor`，**不置 `hasPos`、不更新 `lastPacketTime`**。
- `:555-557` 仅非修订路径 `lastPacketTime = arrivalTime; player.hasPos = true;`。
⇒ 换层后若对端只重复**同一 source tick** 的修订包，主机永久停在 `hasPos=false` 且 freshness 陈旧；离场门 `src/EtgMultiplayerExits.cs:273 if (!remote.hasPos) return CauseNoPos;` ⇒ `veto:readings-missing:position`。

## 3. 修法（二选一，**都只改可用性判定，不改位置数值**）
- **方案 A（推荐）**：`SameSampleRevision` 分支在更新 `netPos` 之后，**同时**置 `player.hasPos = true`、`player.lastPacketTime = arrivalTime`（与 `:555-557` 一致的可用性语义）。
- **方案 B**：`ResetRemotePoseSpatialState` **一并清 `poseSourceTick`**（置 `hasPoseSourceTick=false`/`poseSourceTick=0`），使换层后的首包走**正常路径**（`:555-557`）。
- **硬约束（PREREG 明写）**：本票**不改**位置数值（`netPos`/`lastPos`/`history` 的写入内容）、**不改** `PoseGate` 接受条件、**不改**离场门判据（`ExitGateSatisfied`/`ExitGatePositionCause` 的 if 分支）。
- 证伪本约束的机械检查（送签必附）：`git diff -- src | grep -E '^[-+].*(netPos|lastPos|history\.Add|PoseGate|CauseNoPos|anyBlocking|return (true|false))'`：**方案 A 应只命中 `hasPos`/`lastPacketTime` 两行**；若命中其它，须逐条解释或退回。

## 4. 正负控（离线门，必须含）
- **正控 1（同 tick 修订恢复可用）**：构造「已重置 + 收到同 source tick 的修订包」⇒ 断言 `hasPos=true` 且 `lastPacketTime` 更新。
- **正控 2（真换层首包仍走正常路径）**：新 source tick 的首包 ⇒ 断言 `hasPos=true`、`lastPacketTime` 更新，且 `velocity/history` 语义与现行为一致（不因本修法改变）。
- **负控 1（数值不变）**：同 tick 修订包 ⇒ 断言 `netPos/lastPos` **等于包内坐标**（与修法前**同值**），即「只置可用性、不改数值」。
- **负控 2（拒绝路径不变）**：`PoseReject.StaleSequence/DuplicateSample/SessionMismatch` 仍**不**置 `hasPos`，且对应计数照旧自增。
- **负控 3（无重置时行为不变）**：未发生重置时，同 tick 修订不额外刷新 `lastPacketTime` 之外的任何状态（断言 `history` 长度与修法前一致）。
- 门脚本计数带独立分母（`expected=<n>` + DRIFT），不符即 throw。

## 5. 可观测性验收项（R20 缺口三条，随本票一起关）
1. **`hasPos` 迁移日志**：`false→true` / `true→false`（含重置原因）各打一行，带 `instance`/slot 与 `seq`。
2. **`SameSampleRevision` 计数**：`sameRev=` 加入 `[diag]` 行，与五类拒绝计数并列。
3. **拒绝计数 per-slot**：`dupSample/poseSess/poseOrig/barePose/staleSeq` 至少按 slot 分桶（或另打 per-slot 计数行），多远端可归因。

## 6. 验收条件（窗）
- 真实窗口 2→3 **推进**，且 `[s1 …]` 出现**坐标**（`hasPos=true`）；离场门 `source=prefix` 行 `verdict=allow`（或 veto 但 `reason` **不是** `readings-missing:position`）。
- 收据带 `HEAD_src=<新树哈希>`、`stamp`、`plan`、`WINDOW-START` 首行（R9/R19 A 档）。
- 若窗内仍见 `no-pos` ⇒ 按 §9.24.1 重新落格（4b/4c 走对应处理，**不得**用旧判据圆场）。

## 7. 重基线化（`src` 一动即生效）
- R16 **第①类**：必跑 `-BuildOnly`，报 `errors=/warnings=`（现基线 `errors=0 / warnings=72@4ee913f6`，新树需重测）。
- R17：产品身份翻转为**新 `src` 树**；与 `3312b24a` 的窗口读数**分表、不拼同比**。
- #92 的 `GO-92d` 窗读数归 `product=3312b24a` 表；本票落地后的窗归新表。

## 8. 不做（范围边界）
- 不改离场门判据；不改 `PoseGate` 接受条件；不改位置数值；不动 `#324` 的日志格式与 `reason` 闭集；不并入 `#92` 的路线验证票。

