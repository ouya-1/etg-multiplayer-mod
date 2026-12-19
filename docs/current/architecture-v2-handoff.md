# #3158 测试治理接力（2026-12-19 18:21，2/4）

## 目标与验收口径

- **纯迁移过程检查允许直接退役，只保留具有独立长期回归价值的测试。不设最低保留比例，不要求所有历史测试重新通过。**
- 退役须经独立 Dot 复核确认不丢覆盖，不统计为通过；严禁退役 `#3159`、`#3160`、`#3161`、`EtgMultiplayerCorpsePresentation.cs:457`、`t3_p2_w7_02`（`GunSoul Reset.cs:314`）、有效回归或重要负控。

## 当前现场

- **开发分支 `refactor/unify-test-lab` 已推送至 `7a7ce9bd3`（新增多批独立复核集成，均过 `gitea_sync.py check`）**：
  - 本段（`2623803fc` 之后）新增：`8f6acea9a` `c5_projectile_partition`（待准入）、`9808e8df1` `2367_boss_f1_f3`、`1f40125af` `r2_batch1_goop_recovery`、`b80a689d5` `r2_batch2_boss_past_music`、`2091468b0` `birth_group_policy`、`53f5e929e` `w15_12` 脱离 `H2`、`af2481936` `2367_lobby`/`run` TEMP 隔离、`7a7ce9bd3` `c6_currency_partition`（44/44 + 3/3 负控）、`fec76fced` `stage4_3` 承接 `w6_06` 双 Harmony 钩与 ABI。
  - 已正式退役（`RETIRE`，非 `PASS`）：`Diagnostics/restored/test_track_h4_player_shot_ends.ps1`（`2623803fc`）。
  - 待独占 `offline_manifest.json` 准入（已独立过审 **7** 项）：`R19C`、`G2 #24/#25`、`udp2363`、`active_item_authority`、`beam2365`、`c2_weapons_split`、`c5_projectile_partition`。
- **全实验室价值审查已 100% 完成（831 项）**：`offline/` 756/756 + `contracts/` 11/11 + `contracts-pending/` 14/14 + `restored-companions/` 13/13 + `support/` 24/24 + `probes/` 13/13。
- **4 项条件合并（`APPROVE_MERGE`）收口进度**：
  - `H2`：`w15_12` 已脱离并入库（`53f5e929e`）；`R28B` 已自动内置 `-BeforeR28B` 负控（58/58 + 8,192 0 B，`w44-r28b`，待独立复核后即可退役 `H2`）。
  - `H3`：`packet_allocation` 默认并入 `-SupplementOnly`（`w43_d3_fix_core_b_v2` 在修，过审后即可退役 `H3`）。
  - `Q1`：`L2` 两实例隔离补强中（`w43_d3_fix_l2q1_two_inst` 在修，过审后即可退役 `Q1`）。
  - `w6_06`：`stage4_3` 已入库（`fec76fced`）；`run_offline.ps1:13` 补 `Gameplay→World` 依赖（`w46-ro` 就绪，过审后即可退役 `w6_06`）。
- **三账号持续 3+3+3=9 路（统一 1500s，未改网关/路由，未用 dots4/5）**：
  - `dots/dot`（`task-1110` `w45_dots1`）：`core16` 诊断码 `HARMONY_TYPE_CONTEXT_DRIFT`、`i8` 构造器独立 `new Loot`、`p1` Heart 双活实例计数。
  - `dots3/dot`（`task-1099` `w43_dots3`）：`Core A/B v2`（5 项精确漏检 + `packet_allocation` 并入 `-SupplementOnly`）、`L2` 两实例隔离。
  - `dots2/dot`：`w46_dots2`（`run_offline.ps1` `Gameplay→World`、`t3_fast.ps1` 57 路由+自测、`enemy_shard_fx`/`corpse_blast`/`hot_wire_writers`）建树中（`task-1119`）。
- **待复核与已定位边界**：`R31B playershots` 已跑通 9/9（8,192×20 均 0 B，非产品缺陷，待复核）；`R34B corpses`、`R4 beams` 在 `w30-net410` 已 exit 0（待剥离复核）；其余未登记 `net_410`/`gp_410b`/`flush`/`projmot` 如实保留为夹具待修（不伪造 PASS）。`t3_fast.ps1` 查出 57 错路由 + 6 真缺文件（`F3`/`I5`/`L5`/`M1`/`N4`/`P2`）。`#3159`、`#3160`、`#3161`、`EtgMultiplayerCorpsePresentation.cs:457`、`t3_p2_w7_02`（`Reset.cs:314`）及 7+ 外部输入 `BLOCKED` 全部保留。产品冻结 `34fe8d50f`，`main=origin/main=547049867`。未实机、未用 WINDOW、禁改产品、禁合入 `main`、禁关 `#3158`。

## 下一步

1. 派发 `w46_dots2` 与 `w45`/`w43`/`w44-r28b` 独立复核。
2. 过审后串行集成 `Core` 全部 10 项、`i8`、`p1`、`R28B`、`L2`、`run_offline.ps1`、`t3_fast.ps1`，并同步执行 **`H2`/`H3`/`Q1`/`w6_06` 正式退役 + `offline_manifest.json` 准入 7+ 过审新项**。
3. 视情况再收口高价值剩余 `REPAIR`/`MIXED`，随即转入 **最终冻结候选独立干净树验证**（`BuildOnly`、publicized、Harmony DLL、Stage1.6/6.16、`Core`/`Affected`/`Full`、4 安装检查与 17 项程序集契约）。
