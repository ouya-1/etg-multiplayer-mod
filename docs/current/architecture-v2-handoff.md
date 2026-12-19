# #3158 测试治理接力（2026-12-19 18:01，2/4）

## 目标与验收口径调整（立即生效）

- **纯迁移过程检查允许直接退役，只保留具有独立长期回归价值的测试。不设最低保留比例，不要求所有历史测试重新通过。**
- 分类维度：`KEEP`、`REPAIR`、`MERGE`、`RETIRE`、`BLOCKED`、`PRODUCT_DEFECT`、`MIXED`。退役须经独立 Dot 复核确认不丢覆盖，不统计为通过。严禁退役 `#3159`、`#3160`、`#3161`、`EtgMultiplayerCorpsePresentation.cs:457`、`t3_p2_w7_02`（`GunSoul Reset.cs:314`）、有效回归或重要负控。

## 当前现场

- **开发分支 `refactor/unify-test-lab` 已推送至 `2623803fc`（相对 `cdffd4874` 累计串行集成 36 项测试改动 + 规则/交接 + 首项退役，均过 `gitea_sync.py check`）**：
  - 本段新增：`7f47cbeb0` `n1`/`w7_05`、`928b92678` `i9`/`w21_01`/`w17_08`、`86c74620a` `s6b`（100k 批/200k 投递/0 B）、`9253666d4` `beam2365`（待准入）、`71b17c29a` `c2_weapons_split`（待准入）、`c34d2b114` `s6_7815`（`LogBoth` + 延迟双负控）、`34d8698cc` `2367_boss_f4_f6`、`c97844c03` `2367_boss_secret`、**`2623803fc` 正式退役 `Diagnostics/restored/test_track_h4_player_shot_ends.ps1`（`RETIRE`，非 `PASS`）**。
  - 待清单准入（已过审 6 项）：`R19C`、`G2 #24/#25`、`udp2363`、`active_item_authority`、`beam2365`、`c2_weapons_split`（`c5` 在审）。
- **全仓 756/756 `offline/` + 11 Core + 14 `contracts-pending` + 13 `restored-companions` 已完成价值审查（15 份报告，去重 `w4_05`/`w8_02` 后 796 条）**：
  - `KEEP 200` / `MIXED 502` / `REPAIR 58` / `MERGE 22` / `RETIRE 1`（已执行）/ `BLOCKED 7` / `PRODUCT_DEFECT 6`（5 个缺陷源）。
  - `w25_d1_rev_retire_merge_a` 交叉复核：`H4` `APPROVE_RETIRE`（已删）；`h2`/`h3`/`q1`/`w6_06` `APPROVE_MERGE`（附前置迁移）；`p3`/`w13_01`/`w20_04`/`w6_12`/`w13_02`/`player_shot_relay` `REJECT_KEEP_OR_MIXED`（保独有覆盖）。
- **三账号全速 3+3+3=9 路（统一 1500s，未改网关/路由，未用 dots4/5）**：
  - `dots/dot`（`task-941` `w31_dots1`）：`support/` 24 + `probes/` 13 审查 + `c5` 准入复核。
  - `dots2/dot`（`task-990` `w36_dots2_rev`）：复核 `bf13` 返修、`i8_v2`（3 漏洞返修 + 等价搬移）、`Core stage1_6/6_16`（完成全部 10/10 Core `MIXED` 剥离）。
  - `dots3/dot`（`task-982` `w35_dots3`）：未登记 `Networking` 6 项 + `Gameplay` 5 项 `compat 403→410`/路径对齐 + `c6_currency_partition` `MIXED` 对齐。
- **已返待交叉复核**：
  - `w28_dots2`：`Core` 前 8/10 项 `MIXED` 剥离 + `2367_lobby`（189/189）/`2367_run`（55/55）TEMP 卫生（`w34\manifest_dots1_rev_w28.json` 已备妥）。
  - `w33_dots2_merge_prep`：`w15_12` 脱离 `H2`（48+48）、`L2` 吸收 `Q1` 全部 25 行为+12 负控、`stage4_3` 吸收 `w6_06` 双 Harmony 钩+ABI（待 `w37` 复核后即可退役 `H2`/`Q1`/`w6_06` 壳并同步清单）。
  - `w26_dots3_repairs`：`r2_batch1`、`r2_batch2`、`birth_group_policy`（待复核）；`w25-p1` 待核是否仅汇总壳；`w25-income` 已剥 `InvalidatePair 7 vs 4`（122/56），下游 `R26A` 卡在 `HighLockSources.ps1:161` 缺 `IdentityAnnouncementContextCurrent`。
- **独立调度目录**：`C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-common\dispatch_account.py` 与 `ag3158-w1..w36\`。
- **已知边界**：`#3159`、`#3160`、`#3161`、`EtgMultiplayerCorpsePresentation.cs:457`、`t3_p2_w7_02`（`Reset.cs:314`）；`plan_255` 等 7 项外部输入 `BLOCKED`。产品冻结 `34fe8d50f`，`main=origin/main=547049867`。未实机、未用 WINDOW、禁改产品、禁合入 `main`、禁关 `#3158`。

## 下一步

1. 滚动派发 `w34`（`Core A/B` + `2367_lobby/run` 复核）、`w37`（`w15_12`/`L2`/`stage4_3` 合并前置复核）与 `w26`（`r2b1`/`r2b2`/`bgp`）复核。
2. 独立复核过审后，串行集成并执行 `H2`/`Q1`/`w6_06` 退役（含 `H3` 补 `-SupplementOnly` 后退役），同时开展独占 `offline_manifest.json` 串行任务（准入过审新项 + 移除退役项）。
3. 推进余下未登记 `compat 403→410`（`r32b`/`r33a`/`r34c`/`r36b`/`r29b` 等）与 `track_*`/`stage*` 高影响 `MIXED` 剥离。
4. 冻结最终候选后新建干净 detached 树，外置独占 TEMP/TMP 执行 BuildOnly、publicized、Harmony DLL、Stage1.6/6.16、Core、Affected、Full、4 安装检查与 17 项程序集门禁。
