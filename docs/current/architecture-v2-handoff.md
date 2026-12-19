# #3158 测试治理接力断点（2026-12-19 20:13，PR #3166）

## 最新断点

- Codex 接管，`refactor/unify-test-lab`，主线 `547049867`，产品仍冻结。`dbc50ab0a` PR #3166 开放，`codex106/rc` 为前一候选，切勿沿用；其复核 `audit/109a–c` 已返回，Dot 在途 0。109b 已确认三项补救，109a 指出的句柄传递已补，Stage6 回放 18、UI 33 过。Steam 证据 Python 187 项过（不加 `-I`），缺工厂负控与固定修订模式均通过。#3167 跟踪 R26A 投影，#3165 跟踪存档完整执行；前者联测继续明确失败。未实机、未用 WINDOW。
- `dbc50ab0a` Full 695/7/56，较 ecabb1c99 七项修通、一项新回归：Bullat 仍改写了被共享的旧根回放投影。补窗口句柄的 `e77d2f57a`（rc108）也早于这次修复，不作最终候选。Bullat 改用同源投影和实际计数器，实跑 129 项、100000 次 0 B，根回放及 Stage6 联测通过。保留旧结果。
- 最终候选 `C:\workbase\etg-wt-3158-rc109`，日志 `C:\workbase\etg-refactor-plan-v10\v2-3158\codex106\rc109`，独占 TEMP `C:\workbase\etg-tmp-3158-rc109`。先核 `git rev-parse HEAD`、`Get-Content C:\workbase\etg-refactor-plan-v10\v2-3158\codex106\rc109\exit.log`、候选 `etg-test-lab/runs/offline/*.json` 和进程。仅在逐项与前次核对无新增回归且必测全过后按该头合并 #3166、同步 main、回写 #3158；不得掩盖整体失败。
- 独立 V2 树 `C:\workbase\etg-wt-v2-3159` detached `dbc50ab0a`，仅 `etg-test-lab/offline/Diagnostics/test_track_v8_o1_cache_census.ps1` 未提交，初次负控 `C:\workbase\etg-tmp-v2-3159\red.log` 真实 0/0 对预期集合 3/条目 4；109c 后扩充错类型、别名顺序、调用者与当前实例分离。先核新基线，`git merge --ff-only origin/main` 仅限该树无重叠差异，再修 #3159、独立验证。未启动 V2 产品写入。

## 目标与验收口径

- 用户最新授权：Codex 接手收尾、独立候选复验、正常 PR 合入和核同步、更新并关闭 #3158，然后单独开始 V2。#3158 内仍冻结产品。不深剥已过 MIXED；纯迁移检查确认无独立覆盖可退役，不算通过，保留真实失败和负控。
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
- 接管基线 `9379db749`，在独立树 `C:\workbase\etg-wt-3158-close` 合入主线两提交的文档差异（`280589754`），再回迁移树合并。w70 的旧只读派单已终止调度，进程与网关连接均不在，状态文件仍为 RUNNING，远端状态未知，不补派原任务。
- `1325d03a0` 已同步。五项 Steam 运行器对照通过；Affected 对 CacheCensus、AllocHooks 和 AllocAttribution 补 Diagnostics，静核 Full 未增减。完整存档夹具 45 条编译错误，单加安装引用仍有 51 条缺依赖，#3165 保留 FAIL。初始 143 个分支提交逐树安全检查通过。
- `C:\workbase\etg-refactor-plan-v10\v2-3158\codex106` 下 `results`、`review`、`finish` 为 106a–g、107a–c、108a–b，全部返回，工作树 `C:\workbase\etg-wt-testgov-<id>` 保留各自原差异，勿重复集成。`c705149eb` 后合入 107/108。已复跑通过会话接力、准入、身份包、根回放、Stage6 回放 18 + UI 28；I7 两负控、楼层窗口 14，按 107b 补照明真实外层、采样和两秒到期，W11-09 56 项、5 逃逸及 3 变异。R2 130 项、R26A 钱包重绑 13 负控及 8192 次重复 0 B 通过，但后续广域投影缺 `ActiveItemAnswer`，保留联测 FAIL。
- 107c 三项：金币广播补选 Diagnostics；Steam 房间策略固定提交 HEAD 和 34fe8d50f 均含负控退出 0；恢复 NAS Job 父子进程回收（本地假进程 PASS）、Steam 取证 Python、PolicyRelayChecks（需独立 relay 产物，未执行），真实 NAS 入口仅静核。Python 不加 `-I` 才有用户 Pillow。历史纯哈希回执检查不恢复，不改变传输协议。新候选 `C:\workbase\etg-wt-3158-rc106`，核 `git rev-parse HEAD`，独占 `C:\workbase\etg-tmp-3158-rc106`；调度目录 `codex106/rc` 下读日志和 exit，候选 `etg-test-lab/runs/offline` 读 JSON；未结束先核进程，不重跑。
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

1. `git fetch origin` 核当前分支与工作树，按上述失败核实修复；`test_session_authority_connection` 和 `test_session_state_sites` 均命中 #3162 的同一 UI 路径，不改产品。
2. 若存在真实基础设施/投影/新回归 bug，最小修复并在干净候选树复验；若仅历史迁移断言导致的失败，按新决策如实分类或小修/退役（不掩盖真实缺陷）。
3. 按用户 10 项要求更新 `docs/current/architecture-v2-handoff.md`、`docs/current/NEXT_GOAL.md`（≤4 KiB）、`docs/current/PROJECT_STATUS.md`（≤8 KiB）（可参考 `ag3158-w58/results-dots2/w58_d2_v2_handoff_facts.md` 与 `ag3158-w66/results-dots3/w66_d3_check_affected_blocked_note.md`）。
4. 独立树 `pwsh -NoProfile -File tools/build_and_verify.ps1 -GameRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'`，另跑 Core/Affected。逐提交安全检查后 PR `refactor/unify-test-lab` → `main`，核同步与票面。V2 单独先修 #3159（票面已补生命球字典迁出、5 条新增和内存负控），再看 PacketPlayer 五条纯校验经 Gameplay 转回 Dispatcher 的反向依赖。#3048 已关但宝箱仍 partial；#3054 开放却已抽 CheckpointTransferFlow；#3081/#3083 拟抽类型并不存在，不续旧批派单。
