# #26 独立跑测任务（2026-10-16）

票：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/26>；固定用例 `enemy-stop-go`。
票型：**只欠跑测**；当前native轨迹已在 tests/RealPlayProjectileCases.cs:803-804实现。
你为独立zcode跑测方，不是已有实现方。本任务只准备身份并跑本票，不修产品/夹具、不新增审计/条件、不派工作者、不Git/Gitea写。协调方只是机械按你的贴纸收尾。

## 当前运行门

#24 `ctx_cb721f92a618` 正在独立跑测。同一时间最多一张票在跑测：
你现在可以读任务/源码、核身份、登记输入SHA、准备命令，但**不得执行离线/原生/编译测试或启动游戏**。
准备完成后通过注入preamble的 `orca orchestration ask` 询问协调方“#26准备完成，等待#24释放跑测位”，并使用同一消息等回复；不要轮询、不要重复提问、不要自行以无游戏进程推定可运行。
只有收到协调方明确授权开始#26，才执行以下两个测试。主协调在其他票的自然检查点处理原#24，不同步等待。

## 固定执行边界

工作区：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。
所有业务Shell用 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`；读写专用工具。git/Gitea前清掉GIT_CONFIG_KEY_0/GIT_CONFIG_VALUE_0/GIT_CONFIG_COUNT。先读本/父AGENTS、README、PROJECT_STATUS、NEXT_GOAL；先CodeGraph再搜索。
当前用户规则覆盖旧接续：实现与跑测分离且均zcode；跑测方给状态，不设独立审计，不加票面条件；夹具增血等价正常难度验收，只记录数值/范围，不改正式角色、不取消伤害碰撞权限。原生长期授权生效，允许倒地，罕景直接构造，不自然闯关碰运气。

被测产品当前来源提交 `889101053b8c2cb65b7c991f4777d05e9be3b387`（原manifest构建baseline）；当前工作区准备基线 `359784a7f578101c4b6b7cc74e99d2279d19587d`。正式开测前登记当时HEAD及实际测试输入SHA，区分构建提交与测试提交，不伪称clean tree。
ProductPath：`local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`。
DLL SHA256：`327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`。
同目录result.json绑定304源/8019148B，source digest `69FDC6E349733D488526C5144123F48EEC6A1AC819A59EAF73FFD6D5EC50365F`；核src匹配后直接跑，不重构建。
当前g197遗留未提交测试改动保留，不改、不提交。#24被冻结输入均不可写，任何修复交下一候选。

开测输出固定为两个全新目录（存在则问协调方，不复用）：
- `build/issue26-round1-20261016-135433-offline`
- `build/issue26-round1-20261016-135433-native`

原命令（固定PS7下执行，保留原始stdout/stderr/exit code）：
```powershell
./tests/test_projectile_motion.ps1 -Case stop-go-resumes-without-rewind -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue26-round1-20261016-135433-offline'
./tests/test_projectile_case.ps1 -Case enemy-stop-go -Mode Native -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-041652853-6b3535e5\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue26-round1-20261016-135433-native'
```
不把“正在接线”当不跑的理由；不得用离线或编译当原生通过。可信外部阻塞时如实BLOCKED，明确实现缺口时CHANGES_REQUIRED，不现场修。

## 原票关闭条件（不追加）

- 本独立用例真实通过，准确输入身份/结果/用例ID，不用其他弹种通过替代。
- 原生双端直接构造该弹种，实际发射/接收/运动/结束；同权威时刻轨迹/阵列无同步诱发回拉或周期瞬移；伤害碰撞不削弱。
- 本弹种实际负载、样本时长、帧耗时与未覆盖；密集混合整体仍归#23。
- 进程终态、正式文件/存档审计、清理范围/前后占用齐全。

每次测试结束即时清理已无用途生成物，只操作本轮拥有进程与新build目录，核绝对路径/重解析点/依赖。local不动；必须动则仅tools/prune_local.ps1。清理受阻BLOCKED并列残留，不换方式/重试。最小证据与输入身份保留，原始游戏日志不得Git提交。

你只拥有上述两个新build目录（获运行许可后）及 `docs/current/issue26-round1-20261016.md` 中文轻量回执；准备过程尽量纯内存，不创建临时副本。
回执给出 ACCEPTED（通过）/CHANGES_REQUIRED（退回修正）/BLOCKED（卡住了）之一；包含#26/ID、实际测试提交和DLL SHA、原命令和原始输出指针（文件:行号）、实际样本时长/负载、帧p50/p95/p99/max、未覆盖、进程终态、正式审计、清理范围与前后字节。BLOCKED写缺业务决定/资料/外部条件及下一步；明确缺口CHANGES_REQUIRED写修正位置，最多一轮修复后重测，不加边界。
完成按注入preamble发送一次worker_done和实际report-path，之后idle。跑测票面状态由你给出，主协调不独立审计。
