# #3158 测试治理接力（2026-12-19 15:27，2/4）

## 当前现场

- 最新：103a/b 于 15:26 退出超时，routing 499，两树 15:26 干净，远端未确认停止，勿重派；dots2、dots3 已实返。104c 十项和 105a Q2 已在主集成树默认单测通过并准入，清单 686。105b 旧 Live 28/33，105c 两个 Stage6 仍编译失败，均保留原工作树，未覆盖分支。105d 查 `codex105/results`。此前已推 `34b79ac8e`，本次提交接续其上。
- `etg-test-lab/runs/offline/c105`：Q2 控制器及真实两读者已修，16 变异+2 缺成员、双 8192 轮 0 B、会话反射均通过。103c R12C 接回真生产链，W4-10 现役要求旧发送缓冲写坏不污染重发，替换旧同一可写引用假设；W4-10 和 `-BeforeR12C` 命中预期。`R12-2.log` 131 项剩暖测 **FAIL** 240 B，5 次 End 重试全在客户端回执路径，保留零分配门限，已单列 #3160；`R12old-2.log` 两个历史负控。97b 的 R32C 只接仓外临时路径并对齐版本，仍缺旧 activeItemUseSent 投影，非通过。

- 15:20 `34b79ac8e` 已同步。104 全返回，104c 建议的十项在迁移树 `c104/test_*.log` 各自默认入口均退出 0，登记中。105 基线 `34b79ac8e`，调度 `codex105`，每人独立 `C:\workbase\etg-wt-testgov-105<字母>`。105a 仅 Gameplay Q2；105b 仅 Gameplay test_live_20260929 和 Live20260929Tests.cs；105c 仅 Networking Stage6_7_8_15 和 6_9_to_12；105d 仅 Gameplay Stage5_5_6。未动涉及 103a 的 Gameplay Stage6_13_14。先查状态再续。

- **只续开发分支** `C:\workbase\etg-wt-test-migration`，`refactor/unify-test-lab`。先 `git fetch origin; git status -sb -uall; git log -4 --oneline; git worktree list; git rev-parse HEAD origin/refactor/unify-test-lab main origin/main`。接手主仓 `main=origin/main=547049867` 只写到 08:25，不要用主仓旧交接覆盖开发树。产品冻结 `34fe8d50f`，无根 `tests/`，仅离线，禁实机、部署、改网关、改产品、合入 main 和关票。未用 WINDOW。
- 代码 `870df26a1`、`d5a16fd4a` 已逐提交检查同步。本次在后者上串行集成 104a/b 四个 Gameplay 脚本、烟雾真实消费路径和 Q2 两个读者，去掉与现役探针重复的 PickupSweep；当前提交用 `git log -1 --oneline -- docs/current/architecture-v2-handoff.md` 核实。无产品修改。此前迁移记录 `git show d5a16fd4a:docs/current/architecture-v2-handoff.md` 和 `git show 547049867:docs/current/architecture-v2-handoff.md`，旧下一步无效。
- 调度根 `$plan='C:\workbase\etg-refactor-plan-v10\v2-3158'`，每批查 `Get-Content "$plan\codex104\results\104.log" -Tail 8`，另看 `tasks.json`、`results\<id>.status.json` 和 `.md`、`$HOME\.config\magpie\routing\2026-12-19.jsonl`、对应树 `git status -suall`。超时不代表远端停止，不重复派发、覆盖或回收。不要重跑启动脚本。
- 103（`3e68fe048`）：`C:\workbase\etg-wt-testgov-103a` 独占 offline/Session 的 replica_root_playback_recovery、t3_p2_w18_01，103b 同域 session_authority_connection；两个 dots/dot 15:01:18 发出，15:17 无返回，勿重派。103c World R12C 在树中未集成，版本 403/410、Applied 引用复用及暖测 240 B 仍 FAIL；103d R40A 已集成。103e/f 502 未启动。104（`870df26a1`）：104a 仅 Gameplay W4-12/W5-09，104b 仅 W2-03/F6，均已审及复跑；104c/d 只读独立旧树，核准入及探针、伴随夹具，结果在 `codex104`。保留编辑树用于对照，禁整树复制。
- 反重力 `8230e47c-180d-422e-a000-770088dd7349` 末记录与 `$plan\antigravity-governance\state.json` 对齐；230 个客户端 219 返回、11 超时/错误，100b、101a/b、102a/b 路由 499。保留 `etg-wt-testgov-100b`（表现三项和 K7）、97b（env、R32C、K5，W12-02 已集成）、101b（shot relay）、102b（接手干净）和其余旧树。先核树及分支差异再用。无重派 13/14 或 W23–27。

## 验证边界

- `C:\workbase\etg-wt-3158-verify-3e68fe048\etg-test-lab\runs\offline\verify-3e68fe048` 留存 BuildOnly、Harmony、`core.json` 11/11、`full.json` 638 PASS/46 FAIL/77 BLOCKED、无超时缺失、`gamedll.log` 10/1/4。R12B 仓内 TEMP 干扰不抹旧失败。旧 Full8 529/92/87，非当前候选。
- 迁移树 `etg-test-lab/runs/offline/c103/`：R5、R7、R40A（`*-3.log`、`r40.log`）通过，热测各 0 B；`framing.log` 存档分帧 9、释放 6 通过；视觉 `visual01.log` 33 过、18 变异拒绝，现读 probes 真源。17 项程序集错误安装路径 `no-game.json` 全 BLOCKED 退出 2。旧独立树仓外 `%TEMP%\etg3158-c103-slot01` 有本树 publicized 时 `-CompileOnly` 退出 0，非执行；`slot02` 完整夹具 45 个编译错误（缺 CrestDoorController 等），无产物执行。不能以部分通过覆盖完整 FAIL。
- `c104/*.log` 集成树实跑 W2-03、W4-12、W5-09、F6 均退出 0，含 7、6、9 个负控及遗漏清包反例。N2 退出 0，烟雾合成 611 项，81 锚点非变异执行；不代表 RealApi 已编译。Q2 接真实读者后仍于 :38 失败，原因控制器已迁离插件，需核 `PickupHighlightController`。13 伴随文件都有引用，DropInfo/P527/ReportedIssues 只验证部分投影；静核见 104d。清单 675，pending 14。#3159 诊断 O1 和 CorpsePresentation/Reset 可变状态暴露保留。

## 下一步

审 104c 及回报并按族实跑；修 Q2、纯夹具 Live20260929、旧树未集成和隔离项。原生链枪与调用包装器的选项、代理程序集及 BossRush 快照不可按名称直接准入。冻结后从实际 HEAD 建独立 detached 树，外置独占 TEMP/TMP，不借产物。示例在新树根执行：

```powershell
$game='C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
pwsh -NoProfile -NonInteractive -File ./build_and_run.ps1 -BuildOnly -BuildGameRoot $game
pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Core -JsonOut "core-$([guid]::NewGuid()).json"
pwsh -NoProfile -NonInteractive -File etg-test-lab/support/game-dll/run_game_dll_contracts.ps1 -GameRoot $game
```

另核 Harmony DLL、Stage1.6/6.16、按变更 Affected 及 Full，保留必测失败/缺证。文档与 #3158 逐次更新；仅明确路径、逐提交安全检查和开发分支正常同步。清理不绕 gate scratch 拒绝，不触碰历史树、原生或 `local/`。
