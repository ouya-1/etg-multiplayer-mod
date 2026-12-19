# #3158 测试治理接力（2026-12-19 17:42，2/4）

## 目标与验收口径调整（立即生效）

- **纯迁移过程检查允许直接退役，只保留具有独立长期回归价值的测试。不设最低保留比例，不要求所有历史测试重新通过。**
- 核心判据：若未来产品完成一次完全正确的重构且业务行为、协议、状态语义、外部契约与性能均未退化，该测试是否仍应通过？仅因内部实现/布局/搬迁变化失败且无独立长期契约的测试（含已 PASS / 已登记测试）经独立 Dot 复核确认不丢覆盖后直接 `RETIRE`；混合测试按 `MIXED` 剥离迁移断言、保留行为与负控；重复项按 `MERGE`。
- 分类维度：`KEEP`、`REPAIR`、`MERGE`、`RETIRE`、`BLOCKED`、`PRODUCT_DEFECT`、`MIXED`。严禁退役 `#3159`、`#3160`、`#3161`、`EtgMultiplayerCorpsePresentation.cs:457`（及 `t3_p2_w7_02` `GunSoul Reset.cs:314` 可变服务暴露）、有效回归或重要负控；退役不统计为通过。

## 当前现场

- **开发分支 `refactor/unify-test-lab` 已推送至 `2e39e609a`（相对 `cdffd4874` 累计串行集成 25 项测试改动 + 规则文档 `26c551864`，均过 `gitea_sync.py check`）**：
  - 近期新增：`7b38cb0e7` `w12_01`、`ab7f959d4` `active_item_authority`（407/407 + 19/19 变异，待清单准入）、`9b1a72f94` `continuous_muzzle`（105/0 + 100k 0 B + 副手漏清负控）、`26c551864` 新口径规则文档、`c428f6377` `w6_05` 背压/热加入/清理、`2e39e609a` `w9_01` 恢复提交顺序。
  - 待清单准入候选：`R19C`、`G2 #24/#25`、`udp2363`、`active_item_authority`（另有 `beam2365` 待 `w25` 独立复核）。
- **分族价值审查已完成 **601** 项（均只读，基线 `26c551864`），结论分布**：
  - `w23_dots3`（77 项）：`track_a` 24（`KEEP 2`/`REPAIR 3`/`MERGE 1`/`RETIRE 1` `h4_player_shot_ends`/`PRODUCT_DEFECT 1` `#3159`/`MIXED 16`）、`track_b` 26（`KEEP 1`/`MERGE 3`/`MIXED 22`/`RETIRE 0`）、`contracts-pending` 14 + `restored-companions` 13（`KEEP 10`/`REPAIR 2`/`MERGE 1`/`BLOCKED 3`/`PRODUCT_DEFECT 1` `w7_02`/`MIXED 10`/`RETIRE 0`）。
  - `w23_dots2`（195 项）：`t3_p3_a` 68（`MERGE 1`/`MIXED 67`）、`t3_p3_b` 68（`MERGE 4`/`REPAIR 1`/`MIXED 63`）、`stage_wave_v` 59（`KEEP 6`/`REPAIR 9`/`MIXED 43`/`PRODUCT_DEFECT 1` `#3161`）。
  - `w24_dots3`（168 项）：`r_rem` 60（`KEEP 56`/`REPAIR 2`/`MIXED 1`/`PRODUCT_DEFECT 1` `#3160`）、`plan_rem` 68（`KEEP 25`/`REPAIR 5` 含 3 个 `2367_boss_*` 误写仓库 `build/`/`MIXED 38`）、`other_pd` 29 + `Core contracts` 11（`KEEP 18`/`MIXED 22`，含 Core 10 项可去结构锁）。
  - `w24_dots2`（161 项）：`other_gp` 35（`KEEP 14`/`REPAIR 1`/`MERGE 1`/`MIXED 19`）、`other_net` 68（`KEEP 24`/`REPAIR 7`/`MERGE 3`/`MIXED 34`）、`other_ws` 58（`KEEP 38`/`MIXED 19`/`PRODUCT_DEFECT 1` `CorpsePresentation.cs:457`）。
- **三账号持续 3+3+3=9 路运行（统一 1500s，未改网关/路由，未用 dots4/5）**：
  - `dots/dot`：`w23_dots1`（`task-812`）收尾审查最后 **197** 项 `offline/` 脚本（`t3_p2_a/b` 137 + `unreg_rest` 60）。
  - `dots2/dot`：`w25_dots2_edits`（`task-847`）执行 `s6_7815`（修复 `LogBoth` 假绿 + 剥 `:24-57`）、`i8`（合入符号/待发核心 + 剥 `231→109`）、`income_r2`（剥 `:12-18` 并核查 `R26A` 下游阻塞）。
  - `dots3/dot`：`w25_dots3_edits`（`task-842`）执行 `c2`/`c5`/`p1` 三项未登记价值项修复与剥离。
- **关键历史复核结论**：`w22_d1_rev_105b` 裁定 `live_20260929` 的 3 项弹道红为契约有意变更（非产品缺陷，不新开票）；`w22_d1_rev_n3b` 指出 `n3` 跨宿主 partial 守卫盲区（并入 `N3` `MIXED` 批）；`w22_finish_s6b`（70/0、100k 批/200k 投递/0 B）与 `w21_beam2365` 待 `w25_dots1_rev` 独立复核；`w22_finish_i7` 暂缓全文差分对齐，待按 `MIXED` 剥离。
- **独立调度目录**：`C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-common\dispatch_account.py` 与 `ag3158-w1..w25\`。
- **已知边界**：`#3159`、`#3160`、`#3161`、`EtgMultiplayerCorpsePresentation.cs:457`、`t3_p2_w7_02`（`Reset.cs:314`）；`plan_255_goop_transform_timers` 及 3 项 `contracts-pending`（缺 DLL/Cecil/Harmony/MonoMod）为 `BLOCKED`。产品冻结 `34fe8d50f`，`main=origin/main=547049867`。未实机、未用 WINDOW、禁改产品、禁合入 `main`、禁关 `#3158`。

## 下一步

1. 收 `w23_dots1` 完成全仓 756/756 `offline/` 审查后，立即启动 `w25_dots1_rev`（交叉复核 8 项 `RETIRE`/`MERGE` 结论 + `s6b` + `beam2365`）。
2. 并行预备 `w26`（`2367_boss_*` 写仓库 `build/` 修复、`2367_lobby`/`run` TEMP 清理、`r2_batch1`/`2`、`birth_group_policy`、Core `MIXED` 剥离、`support/`+`probes/` 审查）。
3. 独立复核确认无覆盖损失后串行执行 `RETIRE`/`MERGE`（含迁移共享助手保护）、`MIXED` 剥离及 `offline_manifest.json` 收缩与有效项准入。
4. 冻结最终候选后新建干净 detached 树，外置独占 TEMP/TMP 执行 BuildOnly、publicized、Harmony DLL、Stage1.6/6.16、Core、Affected、Full、4 安装检查与 17 项程序集门禁。
