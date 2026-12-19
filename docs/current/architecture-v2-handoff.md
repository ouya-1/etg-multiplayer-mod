# #3158 测试治理接力断点（2026-12-19 19:33，已暂停交由 Codex 接手）

## 目标与验收口径

- 用户已授权：一轮准入收口 → 真实 `Full` 分类（不深剥已过 `MIXED`，不要求全绿）→ 修复真实基础设施/新回归 → 更新 `architecture-v2-handoff.md` / `NEXT_GOAL.md`（≤4 KiB）/ `PROJECT_STATUS.md`（≤8 KiB）→ PR + 复核 + `gitea_sync.py check` 合入 `main` → 更新并关闭 `#3158` → **停止（严禁本专项启动 Architecture V2 产品重构或改 `src/`）**。
- 产品源码仍冻结于 `34fe8d50f`；`main=origin/main=547049867`；未实机、未用 WINDOW、未部署。

## 当前分支与工作树状态

- 开发分支：`refactor/unify-test-lab`（`C:\workbase\etg-wt-test-migration`）
  - 最新代码基线：`ecabb1c99`（已推送，过 `gitea_sync.py check`）
  - 已完成收口：`Core 11/11`、`etg-test-lab/` 唯一正式根（旧 `tests/` 已删、4 处活消费者及 `build_managed_host.ps1` 10 路径已切）、原字节恢复 `etg-test-lab/support/steam-pair/{SteamPairTests,QueueStatsFreshnessTests}.cs`、`run_offline.ps1:13` 补 `Gameplay→World` 与 `Presentation→World`、正式 `RETIRE` 4 项（`H4` `2623803fc`、`H2` `78cc5ea18`、`w6_06` `23da02c6c`、`Q1` `09512402f`，不计 `PASS`）、`H3` 裁定 `KEEP`、清单净数 **691**（`752 = 691 + 5 名排 + 56 未登记`）。
- 保留的验证现场（勿删，供 Codex 直接续查）：
  - 干净 detached 候选树：`C:\workbase\etg-wt-ag3158-final-cand`（HEAD `ecabb1c99`，已生成 `build/publicized/Assembly-CSharp.dll` 与 `build/EtgMultiplayerMod.dll`）
  - 候选独占临时目录：`C:\workbase\etg-tmp-ag3158-final`（含 `recovery_save_slot` 失败日志 `etgm-gate-env-fcf7b29dde58429fbdd4966778092e28\output\compile.log`）
  - `Full` / `Core` / `Affected` JSON 报告：
    - `C:\workbase\etg-wt-ag3158-final-cand\etg-test-lab\runs\offline\build-verify-full-a1c2cd558d43452fa2ee4de3e4fc5556.json`
    - `C:\workbase\etg-wt-ag3158-final-cand\etg-test-lab\runs\offline\final-core-ecabb1c99.json`
    - `C:\workbase\etg-wt-ag3158-final-cand\etg-test-lab\runs\offline\final-affected-camerazoom-ecabb1c99.json`
  - 完整验证日志：`C:\Users\admin\.gemini\antigravity\brain\6f550c95-b287-4119-a3e3-414fec410981\scratch\final_verify_ecabb1c99\build_and_verify.log`
- 在途任务：**0**（刚启动 ~20s 的 `w70` 只读归因 `3+3+3` 已立即终止，零文件改动；其 prompt/manifest 保留在 `C:\workbase\etg-refactor-plan-v10\v2-3158\ag3158-w70\` 可直接复用）。
- 既往保留阻塞：不碰 `%TEMP%\etg3158-c103/c104/c105-*`；`native/steamnet_bridge/tools/{build_game_relay,gen_managed_dto}.py` 有 2 处历史扁平 `src/` 路径（非 `tests/` 迁移引起）；`tools/sync_audit/audit.py:73–87` 有旧根存在时才触发的条件分支；`tests/steam-pair/` 另有 22 份无直接 `-Test` 消费者文件未盲恢复。

## `ecabb1c99` 真实全量验证结果（已实跑完成，耗时 21m40s）

- **`BuildOnly` + `publicized`**：PASS（`build/publicized/Assembly-CSharp.dll` `7,727,616 B` + `.stamp`，`build/EtgMultiplayerMod.dll` `8,756,224 B`）。
- **`Harmony` 静态契约**：PASS（`CheckedMemberRefs=18710 CheckedAccessTools=1682 CheckedPatchPairs=2608 UnresolvedDynamicPatchSites=0 Errors=0 Warnings=0 AuditedBaselineExceptions=30`）。
- **4 项安装产物检查**：4/4 PASS（`packet_range_2096` `123/0`、`sewer_perf_latency_fix` `27/0`、`boss_intro_native_il` `18/0`、`boss_assembly_behavior` 正负控全过）。
- **12 项必测历史门禁**：12/12 PASS（含 `compat_beam_relay`、`simple_packet_range`、`version_badge` 等）。
- **`Core`**：**PASS=11 / FAIL=0 / TIMEOUT=0 / MISSING=0 / BLOCKED=0**（`exit 0`）。
- **`Affected`（`src/Presentation/EtgMultiplayerCameraZoom.cs`）**：**PASS=389 / FAIL=5 / TIMEOUT=0 / MISSING=0 / BLOCKED=31**（5 项 `FAIL` 均属 `Full` 子集）。
- **`game-dll` 17 项**：**PASS=12 / BLOCKED=4 / FAIL=1**
  - 4 项预期程序化 `BLOCKED`：`LifeOrb`、`#539`（缺 `decompiled/KilledEnemiesBecomeProjectileModifier.cs`）、`Cannonbalrog`、`Raiden`。
  - **唯一待查 `FAIL`**：`etg-test-lab/support/game-dll/Session/test_recovery_save_slot.ps1:934`（`CS0246: CrestDoorController`，`errors=45`；其 `CompileOnly` 已 PASS）。
- **`Full`**：**PASS=689 / FAIL=13 / TIMEOUT=0 / MISSING=0 / BLOCKED=56 / NOT_RUN_FAILFAST=0**
  - 56 项 `BLOCKED` = 56 项未登记脚本，已与 `w63_d1_verify_unreg_matrix.md`（`26+2+6+1+15+1+2+1+1+1=56`）零缺口闭合。
  - **4 项已知产品缺陷 `FAIL`**（保留失败，不退役）：
    1. `offline/Diagnostics/test_track_v8_o1_cache_census.ps1` → `#3159`（`O1: live holder audioPlaybackTail`）
    2. `offline/World/test_r12_c_goop.ps1` → `#3160`（`clientReplyBytes=240`）
    3. `offline/Gameplay/test_stage5_5_6_cleanup_and_leave.ps1` → `#3161`（`absentSlot=9437184 bytes`）
    4. `offline/Session/test_session_state_sites.ps1` → `#3162`（`SESSION_ESCAPE owner.sessionAuthority` / `host.sessionAuthority`）
  - **另 2 项未登记已建票缺陷/ABI**：`#3163` `GunSoulReset.cs:314`（`t3_p2_w7_02.ps1:79` 首错只读 `Sequence`）；`#3164` `SteamBridge.cs:97`（`65876ba60` `public long` 字段改只读属性，`test_track_j1_state.ps1:37` 先报 48≠51）。
  - **待 Codex 归因/处置的 9 项 `Full` `FAIL`**：
    1. `offline/Session/test_session_authority_connection.ps1:31`（`Unexpected authority access: host.sessionAuthority`，疑似与 `#3162` 同根，待核实）
    2. `offline/Diagnostics/test_steam_sockets_runner.ps1:59`（缺 `missing-product\runner.json`）
    3. `offline/Gameplay/test_stage6_13_14_mod_extracts.ps1:34`（`Wrong partial or offline guard: ModReplicaPlayback`）
    4. `offline/Gameplay/test_v8_r2_income_baseline_gate.ps1:18`（`Call count: InvalidatePair`）
    5. `offline/Session/test_replica_root_playback_recovery.ps1:19`（`Missing or ambiguous production method or thresholds`）
    6. `offline/Session/test_t3_p2_w18_01.ps1:227`（`incomplete owner/caller inventory`）
    7. `offline/Session/test_t3_p2_w3_05.ps1`（`tools/test_input_index.ps1:177` `TEST_INPUT_MISSING HostCheckpointHandoffCore`）
    8. `offline/Session/test_t3_p3_w16_01.ps1:11`（`Missing private const byte MsgHello`）
    9. `offline/World/test_track_i7_state.ps1:217`（`Floors field counts or non-field state member`）

## Codex 接手下一步

1. 完成上述 **9 项 `Full` `FAIL` + 1 项 `game-dll` `FAIL`（`test_recovery_save_slot.ps1:934`）** 的归因（可直接复用 `ag3158-w70/` 下的 9 份 prompt）。
2. 若存在真实基础设施/投影/新回归 bug，最小修复并在干净候选树复验；若仅历史迁移断言导致的失败，按新决策如实分类或小修/退役（不掩盖真实缺陷）。
3. 按用户 10 项要求更新 `docs/current/architecture-v2-handoff.md`、`docs/current/NEXT_GOAL.md`（≤4 KiB）、`docs/current/PROJECT_STATUS.md`（≤8 KiB）（可参考 `ag3158-w58/results-dots2/w58_d2_v2_handoff_facts.md` 与 `ag3158-w66/results-dots3/w66_d3_check_affected_blocked_note.md`）。
4. 走 PR `refactor/unify-test-lab` → `main`（独立复核 + `gitea_sync.py check`）→ 核实本地 `main == origin/main` → 更新并关闭 `#3158` → **停止（不开展 V2 产品重构）**。
