# 架构 V2 接手断点（2026-12-19，#3158）

## 08:25 当前断点：#3158 仍 2/4，未合入

**先保护现场。** Batch14 无活动客户端。14a、14c 于 08:25 超时，routing 分别为 done/499，无结果文件，两个隔离树截至 08:25 干净；不能据此断言远端 Astra 一定停写。接手先查两树和路由，不自动重派、回收或覆盖。无新实机授权需求，继续仅离线。下一步优先处理 13c 和 14b 在树差异、恢复存档槽跨域投影；不要启动旧波次或把当前分支当作通过候选。

- 静态核对：当前实验室 912 个受管 PS1 解析零错；按现役规则可发现 704 个 offline 脚本，618 个登记、86 个尚未准入，另有名称过滤及隔离区，不能当作 Full 结果。`Require-Rsp` 复查：独立树真实安装通过，错误 GameRoot 和旧外部 publicized RSP 均被拒。真实探针冻结列表的 165 个字面输入存在；R1 清单 31/77 缺件仍为历史阻塞。仅记录静态完整性，未运行探针。清理本轮合成日志副本，保留 `3158-verdict01` 两个裁决摘要。

- #3159 已单独登记 0/2，未改产品。独立 DLL 用 Cecil 对 168 条登记逐项核实：`authoredPlayback.audioPlaybackTail`、`dropInfoBinding.dropInfoTextLocalState`、`playerPresentationRuntime.playerPresentationState` 实际在三个实例服务，涉及 2+5+1 个集合字段（不表示运行时非空）。保留 O1 失败；V2 单独修并验证标签、去重、双实例、禁用路径和错类型负控。
- `eaf99fead` 从隔离区恢复 Networking 玩家、战斗、角色、经济真实差分，`3158-packets05` 最终路径四项及共享矩阵均退出 0；Whole/Slice/Shape 对照旧基线，B04 是 56 项归属、9 个操作码运行时验证。`6cc355737` 恢复四端裁决及弹丸分类合成负控，`3158-verdict01` 两项退出 0（24、63），不含实机。manifest 618 项无重复/悬空，不等于全量通过。独立树当前仍 c67a6c636，必须先核新 HEAD 和输入再快进。`3158-bind02/03` 及验证树 `3158-bind/04` 的临时编译源、运行副本与复制引用已清；保留轻量报告、日志和独立树 build 用于核验，未碰旧清理拒绝项。

- 更新本页前 `main=origin/main=ffcb0a044`，迁移树 `refactor/unify-test-lab=origin/refactor/unify-test-lab=6cc355737`（已逐提交安全检查）。**当前可恢复点为 6cc355737**，已合入接手规则，无旧根、产品冻结。唯一未提交修改 `etg-test-lab/support/game-dll/Session/test_recovery_save_slot.ps1`：递归查源后失败于 MaxCheckpointPlayerBytes。实际需对齐 DifficultyScaling 的宿主与 HostCheckpointCodecAndState、RecoveryCompletion/ClientJournalCodecPolicy、FoyerGate 的 RetireSessionRecovery 以及 NpcGunPayment 的常量，不得恢复旧产品字段。
- `3340c1e7b` 单项：F5 直接比对主客双实例采样、记录器、报表/重置与空窗（`3158-F5-02`），宝箱搬运 52/52、11 个变异负控（`3158-carry01`）均退出 0。`482c1432b` 实际改造 CheckpointTransfer 而非 ChestCarrySource，故 #3048 已关不等于原拆分已做，#3054 开放不等于未做；票面未改。`src` 目前未找到 MultiplayerProfilingRuntime 或 WorldEnvelopeAndReplicaRuntime，不能按旧票面假设已抽出。
- 已补回 21 项旧审核固定输入并保留历史导航原有审查链接，`pwsh -NoProfile -NonInteractive -File tools/update_document_index.ps1 -Check` 332/21 通过，纯解析 GoalAudit 83 项；恢复 Gitea 路径负控（3 测试通过），切换现役开发和隔离文档，旧测试根不再是同步允许目录。`#3158` 正文和评论已更新。O1 核实旧 `audioPlaybackTail` 元数据未追随 `authoredPlayback` 下实际持有者；尚未改断言或产品。
- 已发 Batch14，基线 c67a6c636，4 棵独立 detached 树 `C:\workbase\etg-wt-3158-<id>`，调度根 `C:\workbase\etg-refactor-plan-v10\v2-3158\batch14`，`tasks.json`、`<id>.txt`。只写实验室内：14a `offline/Gameplay/test_wf6_enemy_hit_pool.ps1`、`test_we_g1_g2_combat_batch_ack.ps1` 与 `offline/Networking/EnemyHitPoolTests.cs`（共享投影串行）；14b `support/game-dll/Gameplay/test_plan_539_corpse_projectile.ps1`；14c `offline/Gameplay/test_r36_a_combat.ps1`；14d `offline/World/test_t3_p3_w19_01.ps1`。专属输出各树 `runs/offline/<id>/`，禁止其他修改、提交、原生；结果以主会话审查为准。
- Batch14 的 14d 已集成并去掉固化 partial 的检查，14b 仅静态改好前段守卫，仍有 15 个历史 Part 锚点未核，保留其树未集成。两条 dots4 超时均非测试失败，下一批降载。已集成的 13a/b/d 与 14d 原树保留为差异审查输入，不强删含未提交变更的树。
- 独立验证树已严格快进至 c67a6c636（产品、构建脚本和输入未变），`runs/offline/3158-bind04`：Affected Diagnostics 73 PASS / 4 FAIL / 5 BLOCKED，退出 1，Full8 原诊断通过项无丢失。失败为 R38、W1-12、F5（后续单测已修）、O1。原四个安装检查分别退出 0（含 Boss IL 18、Boss 行为 11 个变异拒接）。复测时在新独占 TEMP/TMP 下运行 `pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Affected -Domain Diagnostics -JsonOut "diag-$([guid]::NewGuid()).json"`。整套 DLL 待 #539 和存档槽核实后再复验。未重跑 Full。
- Batch13 已全部返回，任务与结果 `C:\workbase\etg-refactor-plan-v10\v2-3158\batch13\{tasks.json,<id>.txt}`。四棵 detached `C:\workbase\etg-wt-3158-<id>` 基线 191869e4d：13a 收包、13b 命中、13d Q7 的单脚本差异已审、集成并另修；**不要再覆盖集成版本**。13c 仅 `etg-test-lab/offline/Session/test_reconnect_{broadcast_streams,wait}.ps1` 的两份未提交中间成果未集成，仍失败于 DeathStreamReplication 和 SettlementScoreboard；保留该树。
- 集成后单项实测（迁移树 `etg-test-lab/runs/offline/`）：`3158-pump01` 中 B07 的 68f9f7f9 和 Q7 的 e1154440 两条差分各 55 帧 0 败；Q7 负控与 10 万次零分配通过。`3158-ack03` 的嵌套异常、借用缓冲归还、等待/终态、重复与错误绑定通过，800 ACK 零分配；只模拟伤害与传输，不代表完整 World 路由或原生。`3158-bind03` 光束、过去关 burst 分别退出 0（14、71），没有重跑 15 项总门禁或 Full；旧结果不改写。

- `191869e4d` 构建修复：显式 BuildGameRoot 改用本树从安装生成的 publicized 引用，拒绝外部 override；去掉 5 项门禁用 HEAD 代替被测源码的分支。增援包分配脚本默认独占 TEMP 子目录，迁移树单测退出 0（294 语义、34 检查，0 失败，输出 `runs/offline/3158-v2-bind01`）。不代表整套通过。
- 本轮独立验证树 `C:\workbase\etg-wt-3158-verify`（初始 detached 191869e4d，无 build 和 tests），输出 `build/`、`etg-test-lab/runs/offline/3158-bind/`；外部覆盖负控被拒，BuildOnly、Harmony（保留已审例外）、Core 11/11（含 Stage1.6/6.16）均退出 0。`pwsh -NoProfile -NonInteractive -File etg-test-lab/support/game-dll/run_game_dll_contracts.ps1 -GameRoot $game` 退出 1，8 PASS（含全部 7 个 RSP）、3 FAIL（过去关 Mesh 夹具、光束 TEMP 前缀、#539 投影）、4 BLOCKED（存档槽平铺路径、LifeOrb 外部源、Cannonbalrog 外部输入、Raiden 原生包装器）。不要复用其他树 DLL。尚非完整 build_and_verify。
- Batch12 静核 6/6 回报，不能据此准入；查到 138 组同名探针/离线文件、8 个 P3B 只解析未执行、6 个被名称过滤的 test 脚本、旧 Gitea 安全负控漏迁。

- 主仓 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod`，接手 `main=origin/main=31a2e8b9a`；此后 main 仅同步交接文档，实时值用 `git fetch origin; git worktree list; git rev-parse main origin/main`。迁移树 `C:\workbase\etg-wt-test-migration`，`refactor/unify-test-lab` 首次 WIP **`1d9bafde0`**，基于 `34fe8d50f`，无 `tests/`。核过原 1611 删除仅属旧根，补齐显式 1510 新路径及 31 修改；索引和提交安全检查过，未改 `src/`。不能据此合入 main 或重复迁移。原树 `etg-wt-refactor`、`etg-wt-t3-p3-w23_24_25`、`etgm-lobby-difficulty-2367` 均未动；不复启 W23–27 或 Stage 3C。
- **用户已授权**：先完成测试迁移或形成能可靠保护产品的独立验收基线，然后另提交、另验证 V2（先 CacheCensus 真实所有权，再 Networking 纯协议去反向依赖）；不再等待方案审阅。仅离线，不启动游戏/Steam、部署或改网关。#3158 仍 2/4，本次未实机、未用 WINDOW。07:20 及更早均为历史，旧“下一步”不再执行。
- 历史报告保留迁移树 `etg-test-lab/runs/offline/3158-{core-final2,affected-final2,full8}.json`，Full8 529/92/87，无超时或缺失，不代表提交后通过。须继续按族核对原 FAIL/未准入、剩余 50 个 contracts-pending、21 个 restored-companions、同名探针/离线副本与名称过滤、历史缺失的 R1 输入、16 个有调用方脚本。旧失败与清理拒绝不覆盖。
- 旧 Dot 11 批均已返回。Batch12 只读 `1d9bafde0`，调度结果 `C:\workbase\etg-refactor-plan-v10\v2-3158\batch12\<id>.txt`：12a/12b 按路径排序前后各 28 个 pending 追溯独立契约；12c 查 restored-companions/被名称过滤脚本；12d 查同名探针和消费者；12e 查工具、在用调度与文档旧路径；12f 查 Full8 BLOCKED 中 enemy_hit_batch 及同族依赖。以目录中派单记录、返回文件和 Magpie routing 为准，勿重复派发。共享入口、manifest、构建由主会话串行改。
- 下一步先确认 14a/14c 状态，串行恢复存档槽、#539 及 13c 的真实生产投影；验证输出使用独占新名。`$game='C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'; pwsh -NoProfile -NonInteractive -File ./build_and_run.ps1 -BuildOnly -BuildGameRoot $game`；`pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Core -JsonOut "3158-core-$([guid]::NewGuid()).json"`。冻结后独立树复验 Harmony、Stage1.6/6.16、Core、Affected、Full 和程序集，不借其他树产物。长任务前先保存本页。

## 旧记录

07:20 及之前完整接力记录见 `git show 31a2e8b9a:docs/current/architecture-v2-handoff.md`。旧待审指令和派单计划已被本页取代，历史失败、清理拒绝和未验证边界保留。上一会话参考仅按需读 `C:\Users\admin\.gemini\antigravity\brain\f0822a79-7ee4-41ff-839e-5c5e4e2008d1\scratch` 的 `batch6/v2_recon_report.json`、`batch7/v2_phase_a_plan.json`、`batch7/v2_phase_b_plan.json`、`batch10/result_10b_skipped16.json`，不要改写。
