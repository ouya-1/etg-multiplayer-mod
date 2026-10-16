# #24 本轮跑测任务（2026-10-16）

## 领票与票型

- 票：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/24>。
- 用例：`enemy-scripted`。票型：**只欠跑测**；入口已存在，直接跑，不扩展验收。
- 本会话仅协调，不实现、不独立审计。你是独立 zcode 跑测方，不是已有实现方；只按票面关闭条件给贴纸。
- 所有业务 Shell 必须由 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile` 执行。读/写文件用专用工具。git/Gitea 前清掉 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。
- 先读本目录及父目录 AGENTS、README、PROJECT_STATUS、NEXT_GOAL；先 CodeGraph，再搜索。用户本轮规则覆盖旧接续：实现/跑测分离且均用zcode，不设独立审计、不加条件，增血诊断与正常难度验收等价。不得派任何其他工作者。

## 冻结身份（开始测试前核同，之后不改）

- 工作区：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。
- HEAD/origin/main：`359784a7f578101c4b6b7cc74e99d2279d19587d`。
- 产品：`local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`。
- DLL SHA256：`327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`。
- 构建manifest为同目录result.json，构建时baseline `889101053b8c2cb65b7c991f4777d05e9be3b387`；产品304源/8019148B、source digest `69FDC6E349733D488526C5144123F48EEC6A1AC819A59EAF73FFD6D5EC50365F`。核当前src与manifest身份匹配，不重新构建，不把构建时提交伪写成当前提交。
- 本轮冻结：src、tests、上述候选目录、游戏测试输入；当前tests存在g197遗留未提交改动（RealPlayProjectileInstance.cs、run_real_play_probe.ps1、bashellisk-side-wave.json及新增pressure文件），不得覆盖、提交或修复。将实际测试输入SHA与本地差异如实登记到本轮回执，不冒称clean tree。
- 旧g197 Dispatch已failed且原终端exited，不恢复旧任务；当前没有已知活跃测试游戏。
- 两个全新输出目录分别为 `build/issue24-round1-20261016-134123-offline` 与 `build/issue24-round1-20261016-134123-native`；不得复用存在目录。

## 原命令

固定PS7 -NoProfile下执行，命令stdout/stderr及exit code保存为本轮证据（原始游戏日志不能入Git）：

```powershell
./tests/test_projectile_motion.ps1 -Case script-correction-velocity-is-not-extrapolated -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue24-round1-20261016-134123-offline'
./tests/test_projectile_case.ps1 -Case enemy-scripted -Mode Native -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-041652853-6b3535e5\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue24-round1-20261016-134123-native'
```

离线失败也如实记录；有可信外部阻塞可不启动已知不可执行的原生。除此直接跑原生，不拿接线状态当留在本票的理由。原生授权长期生效，允许倒地，夹具可增血（记录数值及作用范围），不得取消伤害/碰撞/权限、不改正式角色配置，不永久部署。只管理本轮拥有进程，不改DLL/tests，出现缺口直接定状态，不现场修。

## 原票关闭条件（不追加）

1. 独立用例真实通过，准确输入身份、结果、用例ID，不能用其他弹种通过代替。
2. 原生双端直接构造该弹种；实际发射、接收、运动、结束；同时间轨迹/阵列无同步诱发回拉或周期瞬移，伤害/碰撞不削弱。
3. 本弹种负载、样本时长、帧耗时、未覆盖边界齐全；密集混合整体仍归#23。
4. 每轮进程终态、正式文件/存档审计、清理范围及前后占用齐全；离线/仅编译不能关闭原生专项。

## 交付与所有权

你只拥有两个新build目录及 `docs/current/issue24-round1-20261016.md`（轻量中文回执）；可在自己的新build目录添加结果处理脚本。不修改其他docs/src/tests/tools，不调用Gitea写接口、不Git提交、不建票、不扩大范围。
每个测试结束立即用现有清理入口清理本轮临时生成物；清理前核绝对路径、重解析点、进程及实际依赖。local/不动；如确需清理由tools/prune_local.ps1，不现场拼删除。清理受阻写BLOCKED与残留用途，不绕过或重试。保留轻量身份和最小证据，失败不保留整套无用副本。

回执必须明确：`ACCEPTED（通过）` / `CHANGES_REQUIRED（退回修正）` / `BLOCKED（卡住了）`之一；含票号/用例、提交/DLL SHA、命令原文与原始输出、实际样本时长/负载、帧p50/p95/p99/max（涉及性能时）、未覆盖、进程终态、正式审计、清理前后字节和范围。每个结论给文件:行号或命令原始输出，缺原生样本不写原生通过。
- ACCEPTED：票面范围全部满足。
- CHANGES_REQUIRED：明确实现/夹具缺口，列一次修正所需的具体位置；本票只允许协调方安排一次修正后重测。
- BLOCKED：缺业务决定/必要资料/外部条件，写缺什么及具体下一步。不自动恢复。

完成后按Orca注入preamble发送一次worker_done，report-path为上述真实回执，之后idle。状态由你给出，协调方机械贴票，不增加审计轮。
