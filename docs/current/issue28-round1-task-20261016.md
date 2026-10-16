# #28 第一轮独立跑测交单（2026-10-16）

票：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/28>；固定用例 `enemy-turning`。票型：**只欠跑测**；`tests/RealPlayProjectileCases.cs:806-809` 已实现原生转向轨迹，本轮不改产品或夹具、不追加关闭条件。

## 冻结身份

- 已提交产品源码：`359784a7f578101c4b6b7cc74e99d2279d19587d`；304 个 src 文件无未提交变更。
- ProductPath：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-150459076-80ffdc75\EtgMultiplayerMod.dll`。
- DLL SHA256：`DFEAEFDB5FA7E83A7D8CCB3D1E4FEE1F4F70127D7ADD398FAC87A151B797FD61`。沿用已冻结私有候选，不覆盖 #27 的 DLL、夹具或 build。
- 构建 manifest：同目录 `result.json`，`ok=true / stage=compiled / RETAINED`；源摘要 `69FDC6E349733D488526C5144123F48EEC6A1AC819A59EAF73FFD6D5EC50365F`，304 文件/8019148B。构建临时产物已清理 3957964B/4 文件 → 0B/0 文件，编译进程 EXITED。
- 夹具输入身份与原有 #33 未提交改动的逐项 SHA 与 `docs/current/issue27-round1-task-20261016.md` 完全相同；不改写、不夹带提交、不伪称 clean tree。原生 runner 另记录其余实际测试输入 SHA。产品构建提交与测试启动时 HEAD 分别登记。

工作区 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。**本文件只是冻结交单，主控正式派发前不得自行开测**；同一时间最多一张票在跑测。正式派发后无需额外询问主控，使用两个全新目录：

```powershell
./tests/test_projectile_motion.ps1 -Case turning-trajectory-preserves-the-corner -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue28-round1-20261016-150459-offline'
./tests/test_projectile_case.ps1 -Case enemy-turning -Mode Native -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-150459076-80ffdc75\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue28-round1-20261016-150459-native'
```

## 执行及关闭条件

你为另一独立 zcode 跑测方，不是实现方；仅跑票面命令与直接写 Gitea，不改产品/夹具/文档、不 Git 提交、不派工作者、不增设审计或验收条件。先读本/父 AGENTS、README、两份 current 入口；先 CodeGraph 再搜索。所有业务 Shell 固定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，不加 sandbox/审批参数，文件读取专用工具。git/Gitea 前清掉 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。

本票原关闭条件：
- 本独立用例真实通过，记录输入身份、结果、ID，不用其他弹种代替。
- 原生双端实际发射/接收/运动/结束；同时间基准的轨迹、阵列无同步诱发回拉或周期瞬移，伤害、碰撞不削弱。
- 记录本弹种负载、样本时长、帧耗时及未覆盖；密集混合压力整体归 #23。
- 进程终态、正式文件/存档审计、清理范围与前后占用齐全。

实机长期授权有效，允许倒地；夹具增血等价正常难度验收，只记录数值、作用范围，不改正式角色配置、不取消伤害/碰撞/权限。罕景由本专项构造，不自然闯关碰运气。

每个测试结束即按既有规则清理，仅管理本轮拥有的进程与上述全新 build 目录，核绝对路径/重解析点/实际依赖；留必要输入与最小证据，删除临时运行副本、重复快照和缓存。local 不动，确需清理仅 `tools/prune_local.ps1`。受阻写 BLOCKED 与残留，不重试换方式。

## 结果直接交票

`./tools/gitea_api.ps1` POST `repos/admin/etg-multiplayer-mod/issues/28/comments`：完整回执及中文贴纸 `ACCEPTED / 通过`、`CHANGES_REQUIRED / 退回修正` 或 `BLOCKED / 卡住了`。通过时由你再 PATCH `repos/admin/etg-multiplayer-mod/issues/28`，`@{state='closed'}`；其他状态保持 open，明确实现缺口或缺失外部条件。

回执必须含 #28/ID、被测源码提交/DLL SHA、命令原文、原始输出及文件:行号、实际负载/样本时长、帧 p50/p95/p99/max、未覆盖、进程终态、正式/存档审计、清理范围和前后字节。离线替身或仅编译不得当原生通过，缺数据不编造，不在票面条件之外追加边界。

不回报主控、不交主控审计；完成只按新 preamble 发一次 worker_done transport（直接交票声明与评论链接，report-path 可用原生 case-result.json），随后 idle。主控只按 Gitea 贴纸机械跟进。
