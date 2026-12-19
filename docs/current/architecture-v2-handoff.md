# #3158 测试治理接力（2026-12-19 16:20，2/4）

## 当前现场

- **开发分支 `refactor/unify-test-lab` 本次在 `4b8816eec` 之上继续集成 `W13-11`、`M2`、`cross_session_coin_reset`**（相对 `cdffd4874` 累计串行集成 9 项经独立交叉复核/裁决的结果，均过 `gitea_sync.py check`；最新 SHA 以 `git rev-parse HEAD` 为准）：
  - 本次合入：`offline/World/test_t3_p3_w13_11.ps1`（37/37、3 负控）、`offline/World/test_track_m2_sites.ps1`（26/0、4 hooks、9 位点）、`offline/Session/test_cross_session_coin_reset.ps1`（11/11、222 条终态清理、2 负控）。
  - `f02211760`：`offline/Presentation/test_r19_c_compatpersistentvi.ps1`（`APPROVE_INTEGRATE_AND_ADMIT`，10,382/0、双 5,000 轮 0 B；**尚未登记 `offline_manifest.json`**）。
  - `eb9a7f413`：`offline/World/test_track_k7_state.ps1`（64/0、双 10,000 轮 0 B）、`offline/World/test_stage4_11_to_14_mastery_domains.ps1`（13/0 + WE-G1/G2 0 B + Stage2.7 951 文件 0 外写）。
  - `fac03796a`：`offline/World/test_r32_c_goopbaseline.ps1`（726/0、双 8,192 轮 0 B，不覆盖 `#3160`）、`offline/Gameplay/test_stage5_5_6_cleanup_and_leave.ps1`（`INTEGRATE_KEEP_FAIL` 102/107：4 项为 `53503ea4d` 演进契约待单列对齐；1 项真实空槽清理闭包分配回归 8,192 次 9.4 MB 已新开 **`#3161`**）。
  - `4b8816eec`：`offline/World/test_r38_a_world.ps1`（25/0、6,000×48 暖循环 0 B）。
- **Dot 路由实况（未重启网关、未改路由、未用 dots4/5）**：
  - `dots/dot`：按用户纠偏已恢复 **3 路并发、统一 1500s 超时**（此前 480s 过早截断不计失败），运行 `w5_dots1`（`task-206`：`w5_d1a/b/c` 三项只读）。
  - `dots2/dot`：累计 `24/24` HTTP 200（每批约 4–6 分钟）；当前运行 `w9_dots2`（`task-329`：`w19_05`/`c6`/`i8`）。
  - `dots3/dot`：累计 `12/12` HTTP 200；当前运行 `w7_dots3`（`task-330`：`w5_rev_i7`/`w6_rev_ssites`/`w6_rev_s513`）。
- **独立调度目录**：`C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-common\dispatch_account.py` 与 `ag3158-w1..w10\`。
- **验证边界**：`C:\workbase\etg-wt-3158-verify-fb121de5a` 仍干净未跑门禁；基线已变，最终候选须另建独立 detached 树。未新跑 Full（最后完整 Full 仍为 `3e68fe048` 638/46/77）。

## 已完成待独立交叉审查（自报 PASS 不可当已验收）

- **`w7_dots3` 在审（`task-330`）**：`w3-i7`（`i7_state` 停 `:317` 待核 28+8+5 vs 39）、`w4-ssites`（`session_state_sites` 精确命中 `EtgMultiplayerCorpsePresentation.cs:457`）、`w4-s513`（`stage5_13_exit_cleanup_matrix` 155/155）。
- **`w8` 队列**：`w5-k5fix`（K5 按 `w2_rev_k5` 返修，99 断言+4 变异）、`w4-g2`（G2 #25 按 `aaa2f2f0b` 契约修复，三档+4 反例）、`w5-lc`（`lifecycle_local_baseline` 70/70）。
- **`w9` 队列**：`w5-rat`（`rat_pit_sweep` 57/0+4 负控）、`w5-muzzle`（`continuous_muzzle` 105/0+10 万 0 B）、`w7-w1201`（`w12_01` 876/0+6 负控）。
- **`w10` 队列**：`w7-w605`（`w6_05` 39/0+4 负控）、`w7-w704`（`w7_04` 52/0+4 负控）、`w7-w901`（`w9_01` 30/0+5 负控）。
- **其他留存发现**：
  - `glitchbeholster_offline`：原样双跑 exit 0（23/23、30/30、6 突变拒绝；另发现 `:148–149` 标签偏差 `single 1→2` 误标 `pair`）。
  - `Owned`（`w1-d3c`）：`KEEP_PARTIAL`（R13 91/0，主套 81 编译错）。
  - `player_shot_relay`（`w1-d3a`）：历史 40/105 过，候选 66 编译错，留 pending。
  - `environment_alive_pending_temp`（`w1-d3b`）：历史 3 负控命中，候选诊断 97→68，留 pending。
  - `#3159`（CacheCensus）、`#3160`（Goop End 重发 240 B）、`#3161`（空席位清理 9.4 MB 闭包）均保持产品冻结 `34fe8d50f`。
- **暂避/保留旧树**：`103a/b` 涉及的 `replica_root_playback_recovery`、`t3_p2_w18_01`、`session_authority_connection`、`stage6_13_14` 暂未重派；所有历史 `codex103..105` 与旧 WIP 树原位保留。

## 历史证据与约束

- `3e68fe048` 验证树：`BuildOnly`、`Harmony`、`Core` 11/11、`Full` 638/46/77、`gamedll.log` 10/1/4。R12B 仓内 TEMP 干扰待外置复验。
- `%TEMP%\etg3158-c103/c104/c105-*` 清理被策略拒绝，保留勿绕过；本会话各 Dot 自建 TEMP 均已正常清理。
- `main=origin/main=547049867`。未实机、未用 WINDOW、禁改产品、禁合入 `main`、禁关 `#3158`。

## 下一步

1. 推进 `dots2/dot` 消化剩余 Gameplay FAIL（`w19_05`/`c6`/`i8`/`i9`/`k4`/`n1`/`n3`/`meduzi`/`income`）及 Networking/未准入/pending 清理。
2. 推进 `dots3/dot` 消化 `w6..w10` 交叉审查队列并持续串行集成。
3. 收 `dots/dot` `w5_d1a/b/c`（1500s）报告并续作 `105b`/`105c`。
4. 独立串行 Dot 独占更新 `offline_manifest.json`（含 `R19C` 等准入），冻结后新建干净 detached 树外置 TEMP 执行完整门禁（BuildOnly、publicized、Harmony、Stage1.6/6.16、Core、Affected、Full、4 安装检查、17 程序集门禁）。
