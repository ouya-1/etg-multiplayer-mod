# #3158 测试治理接力（2026-12-19 15:31，2/4）

## 当前现场

- **交给新 Antigravity 会话，Codex 已停新派单**。开发树代码 `fb121de5a` 已推，后续本次仅交接文档。`C:\workbase\etg-wt-3158-verify-fb121de5a` 为新建干净 detached 树，无 build 或 tests，**尚未运行任何门禁**；基线变更需另建。调度提示词 `$plan\ANTIGRAVITY_3158_PROMPT.md`。15:31 客户端全部结束，103a/b 于 15:26 超时，routing 499，两树干净，远端未确认停止，勿重派。dots2、dots3 已实返。105b 旧 Live 28/33，105c 两个 Stage6 仍编译失败，105d 末次可证 FAIL 在 GhostShotReceiveSequenceCore 父类型定位，均保留原树，未审未集成。查 `codex105/results/105{b,c,d}.md` 及实际差异。
- **工作量不是新 Full 结果**：对照 3e68fe048 的 46 败，R5、R40A、W2-03、W4-12、W5-09、F6 六项已单测修通，剩 40 项无通过复证（Gameplay 18、Networking 3、Session 9、World 9、Diagnostics 1）。旧 77 未准入中 R7、Q2 和 104c 十项都已实跑准入。当前 offline 751 可发现，686 登记无重复悬空，65 未准入（Gameplay 33、Networking 13、Session 14、Presentation 3、World 1、Diagnostics 1）。另有 5 名称过滤、14 pending、13 伴随夹具。不要简单相加或声称全套通过。
- `etg-test-lab/runs/offline/c105`：Q2 控制器及真实两读者已修，16 变异+2 缺成员、双 8192 轮 0 B、会话反射均通过。103c R12C 接回真生产链，W4-10 现役要求旧发送缓冲写坏不污染重发，替换旧同一可写引用假设；W4-10 和 `-BeforeR12C` 命中预期。`R12-2.log` 131 项剩暖测 **FAIL** 240 B，5 次 End 重试全在客户端回执路径，保留零分配门限，已单列 #3160；`R12old-2.log` 两个历史负控。97b 的 R32C 只接仓外临时路径并对齐版本，仍缺旧 activeItemUseSent 投影，非通过。

- 104 全返回，104c 十项见迁移树 `c104/test_*.log`。105 基线 `34b79ac8e`，调度 `codex105`，每人独立 `C:\workbase\etg-wt-testgov-105<字母>`。105a 仅 Gameplay Q2，已审集成并另修读者；105b 仅 Gameplay test_live_20260929 和 Live20260929Tests.cs；105c 仅 Networking Stage6_7_8_15 和 6_9_to_12；105d 仅 Gameplay Stage5_5_6。未动涉及 103a 的 Gameplay Stage6_13_14。

- **只续开发分支** `C:\workbase\etg-wt-test-migration`，`refactor/unify-test-lab`。先 `git fetch origin; git status -sb -uall; git log -4 --oneline; git worktree list; git rev-parse HEAD origin/refactor/unify-test-lab main origin/main`。接手主仓 `main=origin/main=547049867` 只写到 08:25，不要用主仓旧交接覆盖开发树。产品冻结 `34fe8d50f`，无根 `tests/`，仅离线，禁实机、部署、改网关、改产品、合入 main 和关票。未用 WINDOW。
- 代码 `870df26a1`、`d5a16fd4a` 已逐提交检查同步。本次在后者上串行集成 104a/b 四个 Gameplay 脚本、烟雾真实消费路径和 Q2 两个读者，去掉与现役探针重复的 PickupSweep；当前提交用 `git log -1 --oneline -- docs/current/architecture-v2-handoff.md` 核实。无产品修改。此前迁移记录 `git show d5a16fd4a:docs/current/architecture-v2-handoff.md` 和 `git show 547049867:docs/current/architecture-v2-handoff.md`，旧下一步无效。
- 调度根 `$plan='C:\workbase\etg-refactor-plan-v10\v2-3158'`，每批查 `Get-Content "$plan\codex104\results\104.log" -Tail 8`，另看 `tasks.json`、`results\<id>.status.json` 和 `.md`、`$HOME\.config\magpie\routing\2026-12-19.jsonl`、对应树 `git status -suall`。超时不代表远端停止，不重复派发、覆盖或回收。不要重跑启动脚本。
- 103（`3e68fe048`）：`C:\workbase\etg-wt-testgov-103a` 独占 offline/Session 的 replica_root_playback_recovery、t3_p2_w18_01，103b 同域 session_authority_connection；103c R12C、103d R40A 已集成，勿覆盖；103e/f 502 未启动。104（`870df26a1`）：104a 仅 Gameplay W4-12/W5-09，104b 仅 W2-03/F6，均已审及复跑；104c/d 只读独立旧树，核准入及探针、伴随夹具，结果在 `codex104`。保留编辑树用于对照，禁整树复制。
- 反重力 `8230e47c-180d-422e-a000-770088dd7349` 末记录与 `$plan\antigravity-governance\state.json` 对齐；230 个客户端 219 返回、11 超时/错误，100b、101a/b、102a/b 路由 499。保留 `etg-wt-testgov-100b`（表现三项和 K7）、97b（env、R32C、K5，W12-02 已集成）、101b（shot relay）、102b（接手干净）和其余旧树。先核树及分支差异再用。无重派 13/14 或 W23–27。

## 验证边界

- `C:\workbase\etg-wt-3158-verify-3e68fe048\etg-test-lab\runs\offline\verify-3e68fe048` 留存 BuildOnly、Harmony、`core.json` 11/11、`full.json` 638 PASS/46 FAIL/77 BLOCKED、无超时缺失、`gamedll.log` 10/1/4。R12B 仓内 TEMP 干扰不抹旧失败。旧 Full8 529/92/87，非当前候选。
- 迁移树 `etg-test-lab/runs/offline/c103/`：R5、R7、R40A（`*-3.log`、`r40.log`）通过，热测各 0 B；`framing.log` 存档分帧 9、释放 6 通过；视觉 `visual01.log` 33 过、18 变异拒绝，现读 probes 真源。17 项程序集错误安装路径 `no-game.json` 全 BLOCKED 退出 2。旧独立树仓外 `%TEMP%\etg3158-c103-slot01` 有本树 publicized 时 `-CompileOnly` 退出 0，非执行；`slot02` 完整夹具 45 个编译错误（缺 CrestDoorController 等），无产物执行。不能以部分通过覆盖完整 FAIL。
- `c104/*.log` 集成树实跑 W2-03、W4-12、W5-09、F6 均退出 0，含 7、6、9 个负控及遗漏清包反例。N2 退出 0，烟雾合成 611 项，81 锚点非变异执行；不代表 RealApi 已编译。Q2 初败保留，修后见 c105。13 伴随文件都有引用，DropInfo/P527/ReportedIssues 只验证部分投影；静核见 104d。#3159 诊断 O1 和 CorpsePresentation/Reset 可变状态暴露保留。`%TEMP%\etg3158-c103-*`、`c104-*`、`c105-*` 本轮独占夹具清理命令被策略拒绝，保留原位，禁止绕过；本树 `runs/offline/c103` 至 `c105` 保留日志。

## 下一步

先核 105d、103a/b，再续 105b/c、旧树和隔离项。原生链枪与调用包装器的选项、代理程序集及 BossRush 快照不可按名称直接准入。冻结后从实际 HEAD 建独立 detached 树，外置独占 TEMP/TMP，不借产物。示例在新树根执行：

```powershell
$game='C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
pwsh -NoProfile -NonInteractive -File ./build_and_run.ps1 -BuildOnly -BuildGameRoot $game
pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Core -JsonOut "core-$([guid]::NewGuid()).json"
pwsh -NoProfile -NonInteractive -File etg-test-lab/support/game-dll/run_game_dll_contracts.ps1 -GameRoot $game
```

另核 Harmony DLL、Stage1.6/6.16、按变更 Affected 及 Full，保留必测失败/缺证。文档与 #3158 逐次更新；仅明确路径、逐提交安全检查和开发分支正常同步。清理不绕 gate scratch 拒绝，不触碰历史树、原生或 `local/`。
