# #3158 测试治理接力（2026-12-19 17:25，2/4）

## 目标与验收口径调整（立即生效）

- **纯迁移过程检查允许直接退役，只保留具有独立长期回归价值的测试。不设最低保留比例，不要求所有历史测试重新通过。**
- 核心判据：若未来产品完成一次完全正确的重构且业务行为、协议、状态语义、外部契约与性能均未退化，该测试是否仍应通过？仅因内部实现/布局/搬迁变化失败且无独立长期契约的测试（含已 PASS / 已登记测试）经独立 Dot 复核确认不丢覆盖后直接 `RETIRE`；混合测试按 `MIXED` 剥离迁移断言、保留行为与负控；重复项按 `MERGE`。
- 分类维度：`KEEP`、`REPAIR`、`MERGE`、`RETIRE`、`BLOCKED`、`PRODUCT_DEFECT`、`MIXED`。不仅凭文件名、年代、票号、失败或缺失外部输入直接退役。
- 严禁退役真实产品缺陷（`#3159`、`#3160`、`#3161`、`EtgMultiplayerCorpsePresentation.cs:457` 等）、有效回归或重要负控；历史失败不改写，退役不统计为通过。
- 目标：精简可靠的 `etg-test-lab/` 唯一测试根、快速稳定的 `Core`、准确的 `Affected`、仅含全部有效纯离线测试的 `Full`、清晰分类的安装程序集/外部输入/原生验证。

## 当前现场

- **开发分支 `refactor/unify-test-lab` 已推送至 `9b1a72f94`（相对 `cdffd4874` 累计串行集成 23 项提交改动，均经独立交叉复核/裁决并通过 `gitea_sync.py check`）**：
  - 前期已入库（至 `956aa03fd`）：`R19C`（待准入）、`K7`、`Stage4`、`R32C`（不含 `#3160`）、`Stage5_5_6`（留 `#3161`）、`R38A`、`W13-11`、`M2`、`cross_session_coin_reset`、`Stage5_13`、`session_state_sites`（留 `EtgMultiplayerCorpsePresentation.cs:457`）、`K5`、`lifecycle_local_baseline`、`G2 #24/#25`（待准入）、`rat_pit_sweep`、`W7-04`、`W19-05`。
  - 最新已入库：`596709eb9` `meduzi_intro`；`a4cf4ebb5` `udp2363`（待准入）+ `K4` + `Stage5_5_6` 对齐 `53503ea4d`（仅余 `#3161` 9.4 MB）；`7b38cb0e7` `w12_01`；`ab7f959d4` `active_item_authority`（407/407 + 19/19 变异，待准入）；`9b1a72f94` `continuous_muzzle`（105/0 + 100k 0 B + 副手漏清负控）。
- **三账号全速 3+3+3=9 路（统一 1500s，未改网关/路由，未用 dots4/5）**：
  - `dots3/dot`：`w20_dots3`（`task-696`）在审 `w6_05`/`w9_01`/`i8`。
  - `dots/dot`：`w22_dots1`（`task-728`）在审 `n3`/`105b`（查是否真实弹道缺陷）/`stage6_7_8_15`。
  - `dots2/dot`：`w22_dots2`（`task-729`）在修 `R26A.ps1`/`stage6_9_to_12`/`i7`（返修结果届时按新口径审视，不勉强保留纯迁移断言）。
  - 以上在途工作者不强行中断；返回后按新标准重审。
- **已返待按新口径复核（`w21_dots2`）**：`beam2365`（wire 255/compat 410，8192 热帧 0 B，独立协议价值）、`n1_w705`（真实宿主双切换与负控）、`i9_suite`（8/8 变异含 GC/cosmic/HUD）。
- **独立调度目录**：`C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-common\dispatch_account.py` 与 `ag3158-w1..w22\`。

## 测试库存与待分族价值审查

- `offline/` 共 **756** 个 `test_*.ps1`（`offline_manifest.json` 已登记 **686**，未登记 **70**；其中 5 个受名过滤 `live|probe` 规则拦截），分布：`test_t3_*` **273**、`test_r*` **102**、`test_track_*` **50**、`test_plan_*` **44**、`test_stage*` **25**、`test_v*` **11**、其余业务域 **251**。
- `support/contracts-pending/` **14** 个、`support/restored-companions/` **13** 个、`offline/*/restored/` **103** 个。
- 已知边界：`#3159`（CacheCensus）、`#3160`（Goop End 240 B）、`#3161`（空槽清理 9.4 MB）、`EtgMultiplayerCorpsePresentation.cs:457`（可变 `sessionAuthority`）；`plan_255_goop_transform_timers` 缺外部反编译输入（`BLOCKED`，禁误删）；产品冻结 `34fe8d50f`，`main=origin/main=547049867`。未实机、未用 WINDOW、禁改产品、禁合入 `main`、禁关 `#3158`。

## 下一步

1. 并行启动 `w23` 按族价值审查（优先覆盖 `test_track_*` 50 项、`contracts-pending` 14 项、`restored-companions` 13 项、`test_t3_p2/p3` 273 项、`test_stage*` / `test_r*` 及 70 项未登记脚本；已 PASS / 已登记同样受审）。
2. 收回 `w20`/`w22` 后按新口径裁决（`KEEP`/`REPAIR`/`MERGE`/`RETIRE`/`BLOCKED`/`PRODUCT_DEFECT`/`MIXED`）；`105b` 如确认产品缺陷另建 Gitea Issue。
3. 重要 `RETIRE`/`MERGE` 结论经独立 Dot 复核确认不丢覆盖后串行执行清理；同步收缩/更新 `offline_manifest.json`（准入经审有效未登记项，移出确认退役项）。
4. 冻结最终候选后新建干净 detached 树，外置独占 TEMP/TMP 执行 BuildOnly、publicized、Harmony DLL、Stage1.6/6.16、Core、Affected、Full、4 安装检查与 17 项程序集门禁，并如实报告真实缺陷与外部阻塞。
