# 架构 V2 接手断点（2026-12-19，#3158）

## 15:14 开发分支 #3158，2/4，禁止合入或关闭

- 本次以 `870df26a1` 为基础，选测补 Gameplay→Networking，明确未执行不算通过。独立存档槽分帧 9、释放 6 通过（`c103/framing.log`），清单 675。视觉脚本已归安装门禁，改用 `probes` 本源，删除无独立消费者的同名副本，`c103/visual01.log` 33 过、18 变异拒绝。DLL 共 17 项，拆出 metadata 但保留原完整夹具；错误 GameRoot 负控全 BLOCKED、退出 2（`c103/no-game.json`），实际组合待冻结复验。剩余名称过滤：链枪原生和会调用原生包装器的选项、外部代理/首领快照、Live20260929 纯夹具。104a 已返回待审，103a/b 客户端尚在，未重派。

- 账本和回执已同步 `870df26a1`。批次 104 见 `C:\workbase\etg-refactor-plan-v10\v2-3158\codex104\{tasks.json,results\*.status.json,results\*.md}`。独立 `etg-wt-testgov-104a` 仅 Gameplay 的 W4-12/W5-09，104b 仅 Gameplay W2-03/F6；104c/d 在旧验证树只读核实未登记项和副本（103e/f 确认未启动）。不要重发。主会话仍负责共享入口和串行集成。

- 接力文档已推 `97d9a8cd4`。本次在其上集成 R5/R7/R40A 和 R7 登记；`etg-test-lab/runs/offline/c103/` 的 `test_r5_active_r4d-3.log`、`test_r7_active_r6d-3.log`、`r40.log` 分别退出 0（25、738、回执与驱逐负控，三项热测 0 B）。清单 674，不代表 Full。下一步处理共享 R3 的跨域选测、存档槽模式和未准入脚本。
- 103c R12C 在隔离树仍有版本、Applied 数组复用和 240 B 分配失败，未集成；103d 已审、已集成。103e/f 路由 502，未开始静核；103a/b 查实时状态。旧独立树 `3e68fe048` 外置 `%TEMP%\etg3158-c103-slot01` 的 `-CompileOnly` 退出 0（本树 publicized），**非完整夹具**；`slot02` 默认编译失败 45 项缺失类型（CrestDoorController 等），没有执行产物。保持 FAIL。

- 只在 `C:\workbase\etg-wt-test-migration` 的 `refactor/unify-test-lab` 继续，接手 HEAD=origin 同名分支 `3e68fe048`，干净，无 `tests/`，产品 `34fe8d50f` 未变。主仓 `main=origin/main=547049867` 的交接页止于 08:25，**不要回退或从主仓重做**。仅离线，禁原生/部署/改网关或产品，不动 #3159，未用 WINDOW。`git fetch origin; git status -sb -uall; git log -4 --oneline; git worktree list` 先核实现场。
- 反重力 `8230e47c-180d-422e-a000-770088dd7349` 最后结果与调度 `C:\workbase\etg-refactor-plan-v10\v2-3158\antigravity-governance\state.json` 相符。旧 230 项客户端 219 返回、11 超时/错误；100b、101a/b、102a/b 路由 499，不代表远端停写。保留 `C:\workbase\etg-wt-testgov-` 下 100b（表现三项和 K7）、97b（env、R32C、K5，W12-02 已集成）、101b（shot relay）、102b（接手干净）及其他历史树，先比对分支和基线，不套旧补丁。
- 独立树 `C:\workbase\etg-wt-3158-verify-3e68fe048\etg-test-lab\runs\offline\verify-3e68fe048` 留存构建及 Harmony 日志、`core.json` 11/11、`full.json` 638 PASS/46 FAIL/77 BLOCKED，无超时/缺失、`gamedll.log` 10/1/4。R12B 仓内 TEMP 有干扰，旧失败保留。manifest 673，pending 14，restored-companions 13。O1 #3159、CorpsePresentation 与 Reset 可变状态暴露不改产品、不弱化判据。
- 首批 103 以 `3e68fe048` 隔离。先看 `C:\workbase\etg-refactor-plan-v10\v2-3158\codex103\{tasks.json,results\*.status.json,results\*.md}` 和 Magpie 当天 routing；未见结果先核进程及树，不重复投单。`C:\workbase\etg-wt-testgov-103{a,b,c,d}` 独占 `etg-test-lab/offline/` 内 a Session replica_root_playback_recovery、t3_p2_w18_01；b Session session_authority_connection；c World r12_c_goop；d World r40_a_activeeffects。e/f 只读旧独立树，核十项准入和同名探针/伴随夹具。主会话独占共享工具、文档、清单、存档槽、R5/R7 及串行集成。接管首改仅文档。
- 下一步在仓外独占 TEMP/TMP 检查 save slot 编译日志，修复 R5/R7 并复验；逐族消化旧树及返回。冻结后**另建** detached 树执行 `pwsh -NoProfile -NonInteractive -File ./build_and_run.ps1 -BuildOnly -BuildGameRoot $game`，Harmony、Stage1.6/6.16、`pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Core -JsonOut "core-$([guid]::NewGuid()).json"`、按实际路径 Affected、Full、`pwsh -NoProfile -NonInteractive -File etg-test-lab/support/game-dll/run_game_dll_contracts.ps1 -GameRoot $game`。`$game='C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'`。旧失败/阻塞不可当新结论。

## 07:50 历史快照（下述调度、候选和下一步均已失效）

- 更新本页前 `main=origin/main=4d9ee9479`，迁移树 `refactor/unify-test-lab=origin/refactor/unify-test-lab=3f54a4a16`（已逐提交安全检查）。**当前可恢复点为 3f54a4a16**，无旧根、产品冻结。唯一未提交修改 `etg-test-lab/support/game-dll/Session/test_recovery_save_slot.ps1`：已改为递归查找真实源并找到 RoomAdmission 入口，但下一处缺 HostCheckpointCodecAndState 的 MaxCheckpointPlayerBytes，不能算通过。先核真实所有权再接续。
- Batch13 已全部返回，任务与结果 `C:\workbase\etg-refactor-plan-v10\v2-3158\batch13\{tasks.json,<id>.txt}`。四棵 detached `C:\workbase\etg-wt-3158-<id>` 基线 191869e4d：13a 收包、13b 命中、13d Q7 的单脚本差异已审、集成并另修；**不要再覆盖集成版本**。13c 仅 `etg-test-lab/offline/Session/test_reconnect_{broadcast_streams,wait}.ps1` 的两份未提交中间成果未集成，仍失败于 DeathStreamReplication 和 SettlementScoreboard；保留该树。无在途 Dot。下一步恢复 Gitea 路径负控、切换现役文档、核实余下夹具和副本。
- 集成后单项实测（迁移树 `etg-test-lab/runs/offline/`）：`3158-pump01` 中 B07 的 68f9f7f9 和 Q7 的 e1154440 两条差分各 55 帧 0 败；Q7 负控与 10 万次零分配通过。`3158-ack03` 的嵌套异常、借用缓冲归还、等待/终态、重复与错误绑定通过，800 ACK 零分配；只模拟伤害与传输，不代表完整 World 路由或原生。manifest 611 项无重复/悬空。`3158-bind03` 光束、过去关 burst 分别退出 0（14、71），没有重跑 15 项总门禁或 Full；旧结果不改写。

- `main=origin/main=7913eaeea`（更新本页前）。迁移树已从首次 WIP 续至 **`191869e4d`**，同远端分支，干净；仅改 9 个构建与测试脚本。显式 BuildGameRoot 改用本树从安装生成的 publicized 引用，拒绝外部 override；去掉 5 项门禁用 HEAD 代替被测源码的分支。增援包分配脚本默认独占 TEMP 子目录，迁移树单测退出 0（294 语义、34 检查，0 失败，输出 `runs/offline/3158-v2-bind01`）。不代表整套通过。
- 本轮独立验证树 `C:\workbase\etg-wt-3158-verify`（detached 191869e4d，创建时无 build 和 tests），输出 `build/`、`etg-test-lab/runs/offline/3158-bind/`；外部覆盖负控被拒，BuildOnly、Harmony（保留已审例外）、Core 11/11（含 Stage1.6/6.16）均退出 0。`pwsh -NoProfile -NonInteractive -File etg-test-lab/support/game-dll/run_game_dll_contracts.ps1 -GameRoot $game` 退出 1，8 PASS（含全部 7 个 RSP）、3 FAIL（过去关 Mesh 夹具、光束 TEMP 前缀、#539 投影）、4 BLOCKED（存档槽平铺路径、LifeOrb 外部源、Cannonbalrog 外部输入、Raiden 原生包装器）。不要复用其他树 DLL。尚非完整 build_and_verify。
- Batch12 静核 6/6 回报，不能据此准入；查到 138 组同名探针/离线文件、8 个 P3B 只解析未执行、6 个被名称过滤的 test 脚本、旧 Gitea 安全负控漏迁。

- 主仓 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod`，接手 `main=origin/main=31a2e8b9a`；此后 main 仅同步交接文档，实时值用 `git fetch origin; git worktree list; git rev-parse main origin/main`。迁移树 `C:\workbase\etg-wt-test-migration`，`refactor/unify-test-lab` 首次 WIP **`1d9bafde0`**，基于 `34fe8d50f`，无 `tests/`。核过原 1611 删除仅属旧根，补齐显式 1510 新路径及 31 修改；索引和提交安全检查过，未改 `src/`。不能据此合入 main 或重复迁移。原树 `etg-wt-refactor`、`etg-wt-t3-p3-w23_24_25`、`etgm-lobby-difficulty-2367` 均未动；不复启 W23–27 或 Stage 3C。
- **用户已授权**：先完成测试迁移或形成能可靠保护产品的独立验收基线，然后另提交、另验证 V2（先 CacheCensus 真实所有权，再 Networking 纯协议去反向依赖）；不再等待方案审阅。仅离线，不启动游戏/Steam、部署或改网关。#3158 仍 2/4，本次未实机、未用 WINDOW。07:20 及更早均为历史，旧“下一步”不再执行。
- 历史报告保留迁移树 `etg-test-lab/runs/offline/3158-{core-final2,affected-final2,full8}.json`，Full8 529/92/87，无超时或缺失，不代表提交后通过。未解：RSP 引用根外 publicized DLL 与 15 项独立门禁冲突、92 FAIL、87 未准入、56 个 contracts-pending、21 个 restored-companions、同名探针/离线副本与名称过滤、历史缺失的 R1 输入、16 个有调用方脚本。旧失败与清理拒绝不覆盖。
- 旧 Dot 11 批均已返回。Batch12 只读 `1d9bafde0`，调度结果 `C:\workbase\etg-refactor-plan-v10\v2-3158\batch12\<id>.txt`：12a/12b 按路径排序前后各 28 个 pending 追溯独立契约；12c 查 restored-companions/被名称过滤脚本；12d 查同名探针和消费者；12e 查工具、在用调度与文档旧路径；12f 查 Full8 BLOCKED 中 enemy_hit_batch 及同族依赖。以目录中派单记录、返回文件和 Magpie routing 为准，勿重复派发。共享入口、manifest、构建由主会话串行改。
- 下一步在迁移树处理 RSP/安装门禁、必填输出和投影，再核查各族；验证输出使用独占新名。`$game='C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'; pwsh -NoProfile -NonInteractive -File ./build_and_run.ps1 -BuildOnly -BuildGameRoot $game`；`pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Core -JsonOut "3158-core-$([guid]::NewGuid()).json"`。冻结后独立树复验 Harmony、Stage1.6/6.16、Core、Affected、Full 和程序集，不借其他树产物。长任务前先保存本页。

## 07:20 历史断点（#3158 至 Full8）

- **Architecture V2 产品重构保持暂停**：主仓与迁移树 `src/` 均零改动（`SRC_DIFF_EMPTY=True`），未派发任何 A1–A4 / B0–B3 源码实现任务；三份只读勘察与方案留待用户审阅决策。
- **本轮新增 4 批并发 Magpie Dot（Batch 8–11，累计 11 批 76/76 全部 `ok`，`dots4/dot` + `dots5/dot`）收口成果**：
  - **`test_boss_intro_native_il.ps1` 退出挂起根因修复**：原 `foreach` 复用 PowerShell 自动变量 `$input` 导致重定向 stdin 保持打开时挂起；改为 `$artifactPath` 并修正隔离产物目录后，保持重定向 stdin 打开、30s 硬超时连续 2 次均自然退出 **`0`**（`874ms` / `901ms`，`PASS checks=18`、`nativeUnityExecution=false`）。
  - **`contracts/` 纯净收口**：最后 1 个非 `$core` 脚本 `test_steam_packet_membership.ps1` 已迁至 `support/contracts-pending/`，`contracts/` 顶层仅余 `11` 个 `$core` `test_*.ps1`（加 `PacketDomainProjection.ps1`）。
  - **清单与非离线隔离**：`offline_manifest.json` 扩至 **`610` 条**（0 重复/0 违规/0 悬空）；无覆盖迁出 `46+1`（含 `#539` 至 `support/game-dll/Gameplay/`，已补录 `run_game_dll_contracts.ps1` 至 15 目标）；`16` 项因写集外调用方保留并记 `SKIPPED_HAS_CALLER`（32 条调用边按 5 组归档于 `batch10/result_10b_skipped16.json`）。
  - **消除提交删根隐患（`10D` 检出、`11B/11C` 修复）**：`test_teammate_presentation_offline.ps1` 已改读本地落盘夹具 `support/restored-companions/TeammatePresentationCaptureTests.cs`（27/27 过，移除 `HEAD:tests/`）；`test_track_j1_state.ps1`、`BossAssemblyHandshakeTests.cs`（6 路径）、`test_r4_contract_core.ps1`（固定到 `34fe8d50f:tests/`）已纠偏；`923` 个 Lab `.ps1` 全量 AST `0` 语法错误。
- **迁移树（`C:\workbase\etg-wt-test-migration`，`refactor/unify-test-lab`，HEAD `34fe8d50f`，`WT_TESTS_EXISTS=False`）最新实测**：
  - `3158-core-final2.json`：**`Core 11/11 PASS`（`exit=0`，`BLOCKED=0`）**。
  - `3158-affected-final2.json`（Session）：`292 PASS / 45 FAIL / 33 BLOCKED`（0 超时/0 缺失）。
  - `3158-full8.json`：**`529 PASS / 92 FAIL / 0 TIMEOUT / 0 MISSING / 87 BLOCKED`**（自接手 `76 PASS / 598 BLOCKED` 净增 **`+453 PASS`、`-511 BLOCKED`**；`build_and_verify` 所需 **`12/12` 项历史离线门禁全部 `PASS`**）。
  - `FAIL=92`（`Diag=5`、`Gameplay=41`、`Net=12`、`Pres=1`、`Session=14`、`World=19`）与 `BLOCKED=87`（`Core=0`、`Diag=5`、`Gameplay=45`、`Net=14`、`Pres=4`、`Session=16`、`World=3`）：主因系跨模块投影迁移、旧波次布局门槛、历史 402/403 vs 410 版本断言、`16` 项带调用方非离线脚本及缺外部反编译/实机资产。未删用例造绿。
  - 另记：`build/product-compile.rsp` 仍引用 GameRoot 外的默认 publicized `Assembly-CSharp.dll`，与 `run_game_dll_contracts.ps1` 的 `Require-Rsp` 边界冲突（未放宽校验）。
- 下一步：待用户确认是否将当前 `#3158` 迁移树（`529 PASS / Core 11/11 / 12/12 必测 / 4/4 程序集检查过`）显式路径审阅并受控集成至 `main`；Architecture V2 继续暂停待审。**勿直接提交当前索引或强删迁移树。**

## 06:42 历史断点（参考）

- **Architecture V2 产品重构已暂停**：主仓与迁移树 `src/` 均零改动，未派发任何 A1–A4 / B0–B3 源码实现任务；仅产出三份只读勘察/方案供审阅（对话内已汇报要点：`#3048/#3054` 错位、`A1` `CacheCensus`、`A2` 暂空不盲缩、`A3` 暂空不盲删、`A4` 3 组跨域寄存迁出 14 文件、`B0–B3` 与 `Phase C` 排序）。
- **#3158 测试迁移树（`C:\workbase\etg-wt-test-migration`，`refactor/unify-test-lab`，HEAD `34fe8d50f`，无根 `tests/`）验证结果**：
  - 累计完成 7 批并发 Magpie Dot（52/52 全部 `ok`，`dots4/dot` + `dots5/dot`）：`offline_manifest.json` 扩至 **588 条**（0 重复/0 违规/0 悬空）；删除精确重复副本 `offline/Session/test_input_index_self.ps1`；迁出 `9` 个 `probes/`、`14` 个 `support/game-dll/`（配显式 `-GameRoot` 门禁 `run_game_dll_contracts.ps1`）、`12` 个已过契约至 `offline/Networking/contracts/`、`14+1` 个待续契约至 `support/contracts-pending/`（仅余 `test_steam_packet_membership.ps1` 因 `test_t3_fast_self.ps1` 独立扫描暂留 `contracts/`）；升级 `tools/build_and_verify.ps1` 为校验 12 项精确 ID 真实 `PASS`（18 干跑正反例过）。
  - 迁移树实测（仅离线、无实机、无部署、未用 WINDOW）：`BuildOnly` 通过、`check_harmony_contracts.ps1` 退出 `0`、`packet_range_2096` 退出 `0`（123/0）、`sewer_perf_latency_fix` 退出 `0`（27/0）、`boss_assembly_behavior` 退出 `0`（406/0 + 11 个变异负控拒接）；`boss_intro_native_il` 输出 `PASS checks=18` 后挂起约 13 分钟已取消父任务（未获干净退出码，需复核退出挂起原因）。
  - `3158-core-final.json`：**`Core 11/11 PASS`（`exit=0`）**。
  - `3158-affected-final.json`（Session）：`269 PASS / 53 FAIL / 79 BLOCKED`。
  - `3158-full7.json`：**`491 PASS / 108 FAIL / 0 TIMEOUT / 0 MISSING / 157 BLOCKED`**（自接手 `76 PASS / 598 BLOCKED` 净增 `+415 PASS`；`build_and_verify` 所需 **`12/12` 历史离线门禁全部 `PASS`**）。
- 已知历史缺项（非本轮迁移引入）：`R1` 的 31/77 源输入及 `test-dungeon` 资产在 `HEAD:tests/` 亦缺失；`tools/` 4 个活跃依赖已在旧提交 `84b71e622`（Dec 8）删除；108 FAIL 与 157 BLOCKED 主要为旧波次布局断言、缺失伴随夹具或未迁/复杂投影，未删用例造绿。
- 下一步：等待用户审阅 V2 草案，并确认 `#3158` 是否按当前状态受控集成合入 `main`（以及是否继续收口剩余 108 FAIL / 157 BLOCKED / `boss_intro_native_il` 退出挂起）。**勿直接提交当前索引或强删迁移树。**

## 05:43 历史续接断点（参考）

- 主仓起点 `61d11fa4e`，迁移仍在 `C:\workbase\etg-wt-test-migration`（`refactor/unify-test-lab`，HEAD `34fe8d50f`），**`src/` 仍零改动**，未暂存修改 31 个、暂存区 1,611 删除未动。**勿直接提交索引或删树。** 全程仅离线、不部署、未用 WINDOW。
- 已完成 3 批 8 并发 Magpie Dot（`dots4/dot` × 4 + `dots5/dot` × 4，全部 24/24 返回 `ok`）：
  - **Batch 1**：修复 `test_plan_916_meduzi_audio.ps1`（`IHost` / `BeginNative` / `EndNative`）与 `test_goop_cell_capture.ps1`（`CaptureReplayCore` / `LiveJournalPolicy`，96 检查 0 败）；审查 477/598 项 `BLOCKED`（`298 ADMIT_OFFLINE`）；完成无同名旧文件与消费者审计（65 处活跃旧引用、4 处动态引用、12 处混合实机入口）。
  - **Batch 2**：`offline_manifest.json` 增至 366 条；**独立复核 Task A/B 均为 `PASS`**、20 项异常分类全部 confirmed；审查完剩余 `Gameplay-2` 121 项（`105 ADMIT_OFFLINE`）；修复 `8` 处失效消费者/JSON 引用（56 项 `MISSING_TARGET` 含 `r1-fixture-sources.txt` 缺 31/77、`test-dungeon` 在 `HEAD` 亦无）；`Pres/Diag` 5 项与 `Session` 14 项修通；**454 个无同名旧文件深核完成**（`380 GENUINELY_DROPPED_OFFLINE`、`38 PROBE_OR_LIVE`、`33 SUPPORT_OR_FIXTURE_ONLY`、`2 MERGED`、`1 RETIRED`，共 61 项高优先级待补迁）。
  - **Batch 3**：`offline_manifest.json` 扩至 **490 条**（0 重复/0 违规）；在 `Full5`（376 项已准入：**`PASS=240` / `FAIL=136` / `BLOCKED=300`**）基础上按域修通 **`40` 项失败**（`Diag/Pres 10`、`World 11`、`Net 8`、`Gameplay 8`、`Session 3`，均已在清单内）；从 `HEAD:tests/` 独占补迁 `28` 个 `.cs` 夹具至 `support/`、`28` 个契约/wire/steam-sockets/stage3 `.ps1` 至 `contracts/`（PS7 AST 28/28 通过，`test_steam_sockets` 过，15 项待对齐投影/补伴随 C#）；完成 `batch4_plan.json`（含 `3 contracts`、`4 tools`、`31 R1`、`9 MOVE_TO_PROBES`、`14 NEEDS_GAME_DLL_GATE` 及 `5A-5D` 分批）。
- 下一步：派发 Batch 4（`4A_contracts`、`4B_r1`、`4C_tools_pass`、`4D_probes_and_dll_separation` + 补迁 `contracts` 缺失伴随 C# 并修 15 项恢复失败 + 推进 `5A-5D`），随后重跑 `3158-full6.json` 并按域清理剩余失败/纯布局过期项，最后受控集成并独立复验 `BuildOnly`、`Harmony`、`Core`、`Full`。产品 V2 暂不启动。

## 03:56 历史续接（参考）

- 主仓本轮起点 `5d2e8fa44`。迁移仍只在 `C:\workbase\etg-wt-test-migration`，HEAD `34fe8d50f`，`src` 无差异，暂存仅 1611 删除、1307 未跟踪、31 未暂存修改。**不要直接提交索引或删树。** 本轮 Session、Presentation 两个只读 Dot 都已返回，无待接派单。仅离线，不部署，未用 WINDOW。
- 已按审查额外登记 26 项（共 68 项 + Core 10）。Full 中间报告 `3158-full3.json` 是 **64 PASS / 14 FAIL / 598 BLOCKED**，不是最终数。其后修复结算协调器、恢复提交端口、心跳/大厅、挑战、到达状态、音频和协议投影。最新 `3158-core2.json` 10 PASS，`3158-affected2.json`（Session 路径）42 PASS / 1 FAIL（GoopRecord）/ 276 BLOCKED。上轮 5 个原失败中 4 个已在单测或 Affected 通过；不改历史报告。
- `tools/build_and_verify.ps1` 的 12 项离线必测已全部在单测或套件内分别过；另 4 项安装程序集检查在迁移 DLL 上分别过（含下水道27项、Boss IL、Boss行为）。过去关结算54项及三组指定负控、发送失败负控、Boss 登船21个变异、光束97项分别过。**不是整个 build_and_verify 通过**。本轮输出 `etg-test-lab/runs/offline/3158-*-temp` 与 `build/boss-intro-native-il-*` 留复核，不提交；旧清理拒绝不绕过。
- 下次先 `pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Full -JsonOut 3158-full4.json`（独占新 TEMP/TMP）。最新两个音频单测 w1_g4、w5_g3 已过。已知未解：`offline/Presentation/test_plan_916_meduzi_audio.ps1` 已缩小 ClearMeduziBodyAnimations 投影，下一处为播放方法新增 IHost 参数，参考 `src/Presentation/EtgMultiplayerAuthoredAudioCapture.cs:106` 的 BeginNative/EndNative，保留真实保护深度和重发断言；`offline/World/test_goop_cell_capture.ps1` 仍依赖旧扁平 GoopRecord，参考新修复的 `support/test_sewer_perf_latency_fix.ps1` 投影 CaptureReplayCore、LiveJournalPolicy。`tools/extract_product_members.ps1` 已允许域内非主文件的独立类型，不可把跳过当实际覆盖。后续按域继续核 598 未审及动态路径、漏迁，勿批量放行。产品 V2 暂不启动。

## 当前工作区

- 主仓接手基线 `34fe8d50f`，规则与交接入口已同步到 main；旧工作树的 `AGENTS.md` 不含全部新规则，先读主仓版本。原会话暂停，接手后两批各两项只读 Dot 均已返回。只用 PowerShell 7 `-NoProfile`，不启动游戏、不部署、不改网关或 `~/.codex`。
- 继续原树 `C:\workbase\etg-wt-test-migration`，分支 `refactor/unify-test-lab`，仍基于 `34fe8d50f`。先查 `git status -sb -uall`、`git diff --cached --stat`、`git diff HEAD -- src`。截至 03:21，`tests/` 的 1,611 个删除已暂存，实验室 1,307 个新增未跟踪，构建、工具等 30 个修改未暂存。**迁移候选只在原机此工作树；main 不包含这些改动。不要只提交当前索引、不要整库暂存、重置或删除工作树。** 旧输入从基线 Git 树读取，不能依赖另一份工作树通过测试。
- `C:\workbase\etg-refactor-plan-v10\audit_v2` 和同级 `test_migration_logs` 有分类及前人抽测记录，非验收。不要直接重跑旧派发脚本。W23–25 旧候选 `582792cfd` 仅存档，不整批合入；#3109 已单独合入。

## #3158 当前断点：部分完成，不可合入

- `src` 未改。已补回 GC pacer、Boss 门、四窗手动采集、Steam、重连、Goop 等输入并修复路径，消除版本角标重复副本。离线入口移除按内容哈希准入，保留显式离线登记和未知项 BLOCKED；指定 `-Domain` 时不再把整个脏树自动纳入。784 个实验室 PS1 解析无错；543 处 `Join-Path $PSScriptRoot '字面路径'`（ps1/cs/json/py）目标存在，不代表动态引用或覆盖完整。
- 无旧根的迁移树实测：BuildOnly 成功（有编译警告），Harmony 契约退出 0（保留已审例外），Core 10/10（含 Stage1.6、6.16）。Session 路径 Affected 初测 16 PASS / 2 FAIL / 301 BLOCKED；扩充登记后最新 Full **47 PASS / 5 FAIL / 624 BLOCKED**，退出 1。旧树同一产品源码逐项复跑，5 项均同故障：`test_heartbeat_pose` MaxPeers、`test_plan_w2_g6_hot_alloc_c` stream、`test_t3_p2_w5_04` HandleRoomChallengePacket、`test_foyer_lobby` lobbyRemovedSteamIds、`test_goop_cell_capture` GoopDefinitionsSync。不要以此推论未执行部分。未用 WINDOW，未实机。
- 报告在迁移树 `etg-test-lab/runs/offline/3158-{core,affected,full,full2}.json`，以 full2 为准；独占 `3158-*-temp` 和主树 `build/heartbeat-pose-20261219-032108-479` 清理被策略拒绝，不绕过。构建输出留迁移树 `build/` 供契约复核。

## 下一步

1. 从 `3158-full2.json` 取 BLOCKED，优先检查 `tools/build_and_verify.ps1` 所需离线套件。按域分批审查并接入 `support/offline_manifest.json`，将误置 `offline/` 的实机/操作员入口归还 probes 并同步调用方；不批量放行未审脚本。当前 460 个无同名旧文件含合并、改名、漏迁，按 `audit_v2/tests_strict_*.json` 和 `class_d_resolved.json` 核实；继续查动态/拼接路径、重复探针、外部调度器和缺失的协议域夹具。保留原始故障，迁移修复另记。
2. 在迁移树选未用过的输出名，`pwsh -NoProfile -File etg-test-lab/run_offline.ps1 -Suite Core -JsonOut <新名>.json`；Affected 传 `-ChangedPaths src/Session/EtgMultiplayerSessionAuthorityCore.cs`，再查 Full。`build_and_run.ps1 -BuildOnly -BuildGameRoot <游戏安装目录>` 后对该候选 DLL 运行 `tools/check_harmony_contracts.ps1`，显式传游戏 Managed 与 BepInEx core。缺失必测、未知和超时不算通过。
3. 覆盖及消费者核实前不合入。审阅显式路径，受控集成最新 main 后复验，核安全检查和同步；接力时更新本页当前断点和 #3158，不新开并行迁移。

## 产品队列（迁移后，单独验证）

核实 #3048/#3054 票面和源码；#3081/#3083 共同处理 CacheCensus，保留标签、去重、双实例和嵌套 ACK 归还。再试点 V2：先复核无静态写方的端口 setter（不等于无反射消费者），清理跨域寄存；优先将 `PacketEntry`、常量、纯格式校验从插件回调链归还 Networking。保留 Whole/Slice/Shape、原 Harmony 入口、借用缓冲与时序。按试点真实收益决定 World/Session/UI/Goop，不重写产品，不按数量派单。
