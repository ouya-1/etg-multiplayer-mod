# #3158 测试治理接力（2026-12-19 15:58，2/4）

## 当前现场

- **由 Antigravity 当前会话接管调度，Codex 已停新派单**。开发分支 `refactor/unify-test-lab` 在 `cdffd4874` 基础上已集成经独立复核批准的 `offline/Presentation/test_r19_c_compatpersistentvi.ps1`（`w3_rev_d3c_r19_g2`：`APPROVE_INTEGRATE_AND_ADMIT`，exit 0、10,382 过/0 败、双 5,000 轮 0 B；**尚未登记 `offline_manifest.json`**，待专用串行 Dot 清单任务准入）。`C:\workbase\etg-wt-3158-verify-fb121de5a` 仍为干净未跑门禁树；基线已变，最终候选须另建独立 detached 树。
- **Dot 路由实况（未重启网关、未改路由、未用 dots4/5）**：
  - `dots/dot`：今日 `0×200`、`3×503`（未启用/订阅失效）、`4×499`（含本会话 `w1_d1a/b` 降载 480s 超时取消；`etg-wt-test-migration` 干净、`105b` 原改动未动）。**已暂停**，`w1_d1a/b/c` 转入滚动队列。
  - `dots2/dot`：已返回 `12/12` HTTP 200（每批 3–5 分钟）；当前运行 W5（`task-183`）。
  - `dots3/dot`：W1 返回 `3/3` HTTP 200；当前运行 W2 交叉审查（`task-142`）。
- **独立调度目录**：`C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-common\dispatch_account.py` 与 `ag3158-w1..w5\`（未修改旧 `dispatch_dot.py` 或 `codex103/104/105`）。
- **工作量边界（非新 Full）**：对照 `3e68fe048` Full（638/46/77），`fb121de5a` 已修通 6 项旧 FAIL 并准入 12 项旧 BLOCKED（686 登记/65 未准入/5 名称过滤/14 pending/13 伴随夹具）。本轮**仅 R19C 已独立复核并集成**（尚待 manifest 登记）；其余多份已完成编辑仍待交叉审查，未新跑 Full。

## 本轮已返回与在途（均基线 `cdffd4874` 独立树）

- **已交叉复核批准并集成（待 manifest 准入）**：`etg-wt-ag3158-w1-d3c` 中 `test_r19_c_compatpersistentvi.ps1`（`w3_rev_d3c_r19_g2` 复跑 10,382/0、0 B）。
- **自报 exit 0，待 `dots3/dot` 交叉复核（不可当已验收）**：
  - 在审 `w2_dots3`：`w1-d2b`（`offline/World/test_track_k5_state.ps1`）、`w1-d2c`（`offline/World/test_track_k7_state.ps1`）、`w2-d2c`（`offline/World/test_stage4_11_to_14_mastery_domains.ps1`）。
  - 待审（`w3/w4/w5` 队列）：`w2-d2a`（`offline/World/test_r32_c_goopbaseline.ps1`，726/0、双 8192 轮 0 B，不含 #3160 重试分配）、`w3-r38a`（`offline/World/test_r38_a_world.ps1`）、`w3-w1311`（`offline/World/test_t3_p3_w13_11.ps1`）、`w3-m2`（`offline/World/test_track_m2_sites.ps1`）、`w4-coin`（`offline/Session/test_cross_session_coin_reset.ps1`）。
- **待裁决/续作（保留原 FAIL 与未准入）**：
  - `w2-d2b`（`offline/Gameplay/test_stage5_5_6_cleanup_and_leave.ps1`）：102/107，5 败（`StopCoroutine/Dispose` 异常吞吐差异及空席位清理 8,192 次分配 9.4 MB 闭包）；待 `w3_rev_s556` 裁决是否开产品票。
  - `w3-i7`（`offline/World/test_track_i7_state.ps1`）：停 `:317`（`EtgMultiplayerFloors.cs:89`、`1426–1427`），且报告 `28+8+5=41` 与 `39` 待 `w5_rev_i7` 核实。
  - `w1-d3c` G2 #25（`test_plan_2311_w3_g2_pending_vfx_and_index_bench.ps1`）：交叉裁决确认 `aaa2f2f0b` 有界契约导致旧断言过期（非产品缺陷），待 `w4_fix_g2_25`（树 `w4-g2`）修夹具。
  - `w1-d3c` Owned（`test_owned_presentation.ps1`）：`KEEP_PARTIAL`（R13 91/0，主套 81 编译错）。
  - `w1-d3a`（`contracts-pending/test_player_shot_relay.ps1`）：本地禁协议下历史 40/105 过，候选 66 编译错，留 pending。
  - `w1-d3b`（`contracts-pending/test_environment_alive_pending_temp.ps1`）：历史 3 负控命中，候选诊断 97→68，留 pending。
- **当前在途（`dots2/dot` W5，`task-183`）**：`w4-glitch`（`offline/Session/test_glitchbeholster_offline.ps1`）、`w4-ssites`（`offline/Session/test_session_state_sites.ps1`）、`w4-s513`（`offline/Session/test_stage5_13_exit_cleanup_matrix.ps1`）。
- **已预建干净树**：`w5-lc`、`w5-rat`、`w5-muzzle`（Gameplay 下一批）。
- **暂避/保留旧树**：`103a/b`（15:26 499 超时，勿重派 `replica_root_playback_recovery`、`t3_p2_w18_01`、`session_authority_connection`、`stage6_13_14`）；`105b/c/d`、`97b`、`100b`、`101b`、`102b`、`103c/d`、`104a/b`、`105a` 均原位保留未改。

## 验证边界与历史证据

- `C:\workbase\etg-wt-3158-verify-3e68fe048\etg-test-lab\runs\offline\verify-3e68fe048` 留存 BuildOnly、Harmony、`core.json` 11/11、`full.json` 638 PASS/46 FAIL/77 BLOCKED、`gamedll.log` 10/1/4。R12B 仓内 TEMP 干扰，待外置 TEMP 复验。
- 迁移树 `etg-test-lab/runs/offline/c103..c105` 保留日志。`#3159`（CacheCensus 漏报）与 `#3160`（Goop End 重发 240 B 分配）均保留产品缺陷 FAIL，产品冻结 `34fe8d50f`。`main=origin/main=547049867`。未实机、未用 WINDOW。
- 此前 `%TEMP%\etg3158-c103/c104/c105-*` 清理被策略拒绝，保留原位勿绕过；本轮各 Dot 自建专属 TEMP 均正常清理。

## 下一步

1. 收 `w2_dots3`（K5/K7/Stage4 审查）与 `w5_dots2`（Session 三项）。
2. 续派 `dots3/dot`（`w3` 队列：`w3_rev_r32c`、`w3_rev_s556`、`w1_d1c_ro`；随后 `w4`：`w4_rev_r38a`、`w4_rev_w1311`、`w4_fix_g2_25`；再 `w5`：`w5_rev_m2`、`w5_rev_coin`、`w5_rev_i7`）。
3. 安排 `dots2/dot` 清 Gameplay（`w5-lc`、`w5-rat`、`w5-muzzle` 等）及 `w1_d1a/b` 只读复核。
4. 每批批准后串行集成并用独立 Dot 独占更新 `offline_manifest.json`。冻结后从最新 HEAD 新建独立 detached 树，外置独占 TEMP/TMP 执行完整组合门禁：

```powershell
$game='C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
pwsh -NoProfile -NonInteractive -File ./build_and_run.ps1 -BuildOnly -BuildGameRoot $game
pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Core -JsonOut "core-$([guid]::NewGuid()).json"
pwsh -NoProfile -NonInteractive -File etg-test-lab/support/game-dll/run_game_dll_contracts.ps1 -GameRoot $game
```

另核 Harmony DLL、Stage1.6/6.16、Affected 与 Full（`build_and_verify.ps1` 含 Full 勿重复两轮）。禁改产品、禁合入 `main`、禁关 `#3158`。
