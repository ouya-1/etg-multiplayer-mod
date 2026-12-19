# #3158 测试治理接力（2026-12-19 17:08，2/4）

## 当前现场

- **开发分支 `refactor/unify-test-lab` 已推送至 `956aa03fd`（相对 `cdffd4874` 累计串行集成 17 项，均经独立交叉复核/裁决并通过 `gitea_sync.py check`）**：
  - `f02211760`：`R19C`（`APPROVE_INTEGRATE_AND_ADMIT`，10,382/0、双 5,000 轮 0 B，待清单准入）。
  - `eb9a7f413`：`K7`、`Stage4`；`fac03796a`：`R32C`（不含 `#3160`）、`Stage5_5_6`（保留 **`#3161`** 9.4 MB 分配 FAIL）；`4b8816eec`：`R38A`。
  - `5a645f867`：`W13-11`、`M2`、`cross_session_coin_reset`；`7551558f1`：`Stage5_13`、`session_state_sites`（保留 `EtgMultiplayerCorpsePresentation.cs:457`）。
  - `ddab97a27`：`K5` 返修、`lifecycle_local_baseline`；`0cd995e5f`：`G2 #24/#25`（`APPROVE_INTEGRATE_AND_ADMIT`，待清单准入）。
  - `2d21358ba`：`rat_pit_sweep`（57 断言 + 4/4 变异）；`b88318308`：`W7-04`（52 断言 + 4/4 负控）；`956aa03fd`：`W19-05`（63/63，真实枪魂迭代器）。
- **三账号全部健康，全速 3+3+3=9 路（统一 1500s，未改网关/路由，未用 dots4/5）**：
  - `dots/dot`：用户修复后已恢复！首轮 `3/3` HTTP 200（`w7_04`/`w6_05`/`w9_01`，精准构建 Roslyn 反例拦截两项漏检）；当前 `w16_dots1`（`task-558`：`105b` 诊断已返，`i9`/`n1` 在审）。
  - `dots2/dot`：累计 **`51/51`** HTTP 200；当前 `w18_dots2`（`task-607`：`w6_05`/`w9_01`/`i8` 返修）。
  - `dots3/dot`：累计 **`24/24`** HTTP 200（前 8 批全过）；当前 `w13_dots3`（`task-573`：`105c` 诊断与 `N3` `REJECT_FIX` 已返，`meduzi` 在审）。
- **独立调度目录**：`C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-common\dispatch_account.py` 与 `ag3158-w1..w19\`。

## 关键诊断与待滚动队列

- **`w19` `dots2` 已备妥（基线 `956aa03fd`）**：
  - `w19-105b`：`Live20260929Tests.cs` + `test_live_20260929.ps1`（依 `w16_d1_105b_ro` 诊断修 5 组弹道夹具与三项内存负控，禁改 `src/`）。
  - `w19-105c`：`test_stage6_7_8_15_mod_extracts.ps1` + `test_stage6_9_to_12_mod_extracts.ps1`（依 `w13_d1c_ro` 先 7/8/15 后 9–12，保 100,000 批/200,000 投递/0 B）。
  - `w19-n3`：`test_track_n3_state.ps1`（依 `w13_rev_n3` 补强 `NextDeathStreamSeq()` 递增与宿主禁挂旧字段）。
- **已返待复审（`w14`/`w18` 队列）**：`w16-muzzle`（105+漏清变体）、`w16-w1201`（877+清包变体）、`w16-act`（未准入 **407/407 + 19/19 变异，推荐 Windows 准入**）、`w12-k4fix`（13/13）、`w12-s556`（106/107 仅余 `#3161`）、`w16-udp2363`（未准入 exit 0，推荐准入）、`w14-i7fix`（`I7Probe` 已通，余 4/8 全文差分）。
- **已定位阻断/返修**：`R26A.ps1`（`w15-r26a-shared` 修通身份准入 8/8，余 35 失配选择器）；`beam2365`（`:22` 要求旧 `compat 403`，现 `410`）；`projmot`（需配套 `ProjectileMotionTests.cs`）；`player_shot_flush`（需适配 `PlayerShotProductionFlow` typed Port）；`goop255`（缺被忽略反编译输入）；`c6`（待 `w18-c6` 对齐 `CurrencyClaimCoordinator`）。
- **产品缺陷与边界**：`#3159`（CacheCensus）、`#3160`（Goop End 240 B）、`#3161`（空槽清理 9.4 MB）、`EtgMultiplayerCorpsePresentation.cs:457`（可变 `sessionAuthority`）；产品冻结 `34fe8d50f`。`103a/b` 相关 4 项及 `R12B` 外置 TEMP 待后续收尾。`main=origin/main=547049867`。未实机、未用 WINDOW、禁改产品、禁合入 `main`、禁关 `#3158`。

## 下一步

1. 收 `w16_dots1`/`w13_dots3`/`w18_dots2`，立即滚动 `w19`（`105b`/`105c`/`n3`）与 `w14`/`w18` 复审批。
2. 安排 `w18-c6`、`beam2365`、`R26A` 余 35 选择器、`i7` 余 4/8、`projmot`+`.cs`、`flush`+`.cs` 及剩余未准入/pending。
3. 独立串行 Dot 独占更新 `offline_manifest.json`（准入 `R19C`、`G2` 及过审 `act`/`udp2363` 等）。
4. 冻结后新建干净 detached 树，外置独占 TEMP/TMP 执行 BuildOnly、publicized、Harmony DLL、Stage1.6/6.16、Core、Affected、Full、4 安装检查与 17 项程序集门禁。
