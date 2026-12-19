# #3158 测试治理接力（2026-12-19 16:43，2/4）

## 当前现场

- **开发分支 `refactor/unify-test-lab` 已推送至 `0cd995e5f`**（相对 `cdffd4874` 已串行集成 **14 项**经独立交叉复核/裁决的结果，均过 `gitea_sync.py check`）：
  - `f02211760`：`offline/Presentation/test_r19_c_compatpersistentvi.ps1`（`APPROVE_INTEGRATE_AND_ADMIT`，10,382/0、双 5,000 轮 0 B；**待登记 manifest**）。
  - `eb9a7f413`：`offline/World/test_track_k7_state.ps1`、`offline/World/test_stage4_11_to_14_mastery_domains.ps1`。
  - `fac03796a`：`offline/World/test_r32_c_goopbaseline.ps1`（不含 `#3160`）、`offline/Gameplay/test_stage5_5_6_cleanup_and_leave.ps1`（保留 **`#3161`** 9.4 MB 闭包分配 FAIL）。
  - `4b8816eec`：`offline/World/test_r38_a_world.ps1`（25/0、6,000×48 0 B）。
  - `5a645f867`：`offline/World/test_t3_p3_w13_11.ps1`（37/37）、`offline/World/test_track_m2_sites.ps1`（26/0）、`offline/Session/test_cross_session_coin_reset.ps1`（11/11）。
  - `7551558f1`：`offline/Session/test_stage5_13_exit_cleanup_matrix.ps1`（155/155）、`offline/Session/test_session_state_sites.ps1`（`INTEGRATE_KEEP_FAIL`，`EtgMultiplayerCorpsePresentation.cs:457`）。
  - `ddab97a27`：`offline/World/test_track_k5_state.ps1`（返修通过 99+4 变异）、`offline/Gameplay/test_lifecycle_local_baseline.ps1`（70/70+2 变异）。
  - `0cd995e5f`：`offline/Presentation/test_plan_2311_w3_g2_pending_vfx_and_index_bench.ps1`（`APPROVE_INTEGRATE_AND_ADMIT`，#24/#25+6 变异；**待登记 manifest**）。
- **Dot 路由实况（未重启网关、未改路由、未用 dots4/5）**：
  - `dots/dot`：按用户纠偏跑满 **1500s、3 并发** 后 3/3 均 499 超时取消（`1500002–1500003 ms`，零写入）。**已暂停**，将 `105b`/`105c` 转入 `dots3/dot` 队列（`w13`/`w14`）。
  - `dots2/dot`：累计 **`36/36`** HTTP 200（每批约 4–6 分钟）；当前运行 `w13_dots2`（`task-454`：`w3_05`/`w16_01`/`r26a`）。
  - `dots3/dot`：累计 **`18/18`** HTTP 200；当前运行 `w9_dots3`（`task-444`：`rat`/`muzzle`/`w12_01`）。
- **独立调度目录**：`C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-common\dispatch_account.py` 与 `ag3158-w1..w14\`。

## 在途与待审队列

- **`w9_dots3` 在审（`task-444`）**：`rat_pit_sweep`（57/0+4 负控）、`continuous_muzzle`（105/0+10 万 0 B）、`w12_01`（876/0+6 负控）。
- **`w10..w14` `dots3` 待审队列**：`w6_05`、`w7_04`、`w9_01`、`w19_05`、`i8`、`c6`（行为 44/44，裁决 `Plugin partial`）、`i9`、`n1`、`meduzi`、`n3`、`k4fix`（13/13）、`s556align`（106/107 仅余 `#3161`）、`105b` 只读诊断、`105c` 只读诊断。
- **`w13_dots2` 在途（`task-454`）**：`w11-w305`（`test_t3_p2_w3_05.ps1`）、`w11-w1601`（`test_t3_p3_w16_01.ps1`）、`w13-r26a`（未准入共享夹具 `test_r26_a_session.ps1`，同时解阻 `v8_r2_income_baseline_gate`）。
- **`w14` `dots2` 队列**：`w14-i7fix`（`test_track_i7_state.ps1` 余 4/8 全文差分+`I7Probe`）、`w14-goop255`（未准入 World）、`w14-act`（未准入 Gameplay）。
- **留存边界**：`glitchbeholster_offline` 双跑 exit 0（`:148–149` 标签误标待注）；`Owned`（R13 91/0，主套 81 编译错）；`player_shot_relay`（历史 40/105，候选 66 编译错，pending）；`environment_alive_pending_temp`（历史 3 负控，候选 97→68，pending）；`#3159`、`#3160`、`#3161` 与 `EtgMultiplayerCorpsePresentation.cs:457` 保持产品冻结 `34fe8d50f`；`103a/b` 相关 4 项（`replica_root_playback_recovery`、`t3_p2_w18_01`、`session_authority_connection`、`stage6_13_14`）及 `R12B` 外置 TEMP 待后续批次收尾。

## 历史证据与下一步

- 最后完整 Full：`3e68fe048` 638/46/77（`verify-fb121de5a` 干净未跑；最终须从新冻结 HEAD 建独立 detached 树外置 TEMP 跑 BuildOnly、publicized、Harmony、Stage1.6/6.16、Core、Affected、Full、4 安装检查、17 程序集门禁）。
- `%TEMP%\etg3158-c103/c104/c105-*` 清理被策略拒绝勿绕过；本会话各 Dot 自建 TEMP 均正常清理。`main=origin/main=547049867`。未实机、未用 WINDOW、禁改产品、禁合入 `main`、禁关 `#3158`。
- 下一步：收 `w9_dots3`/`w13_dots2` 并滚动推进 `w10..w14` -> 串行 Dot 独占更新 `offline_manifest.json`（准入 `R19C`/`G2` 及后续过审未准入项） -> 收 `105b`/`105c`/`103a/b` 及剩余未准入/pending -> 冻结全量复验。
