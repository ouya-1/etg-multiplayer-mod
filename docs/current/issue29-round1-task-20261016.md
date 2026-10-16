# #29 第一轮独立跑测交单（2026-10-16）

票：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/29>；固定用例 `enemy-black`。票型：**只欠跑测**；当前黑弹原生输入在 `tests/RealPlayProjectileCases.cs:786-788,809-810`，本轮不改产品或夹具，不追加关闭条件。

## 冻结身份与命令

已提交产品源码：`359784a7f578101c4b6b7cc74e99d2279d19587d`。304 个 src 文件无未提交变更。ProductPath 为 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-150459076-80ffdc75\EtgMultiplayerMod.dll`，DLL SHA256 为 `DFEAEFDB5FA7E83A7D8CCB3D1E4FEE1F4F70127D7ADD398FAC87A151B797FD61`。同目录 manifest `result.json` 为 `ok=true / stage=compiled / RETAINED`，源摘要 `69FDC6E349733D488526C5144123F48EEC6A1AC819A59EAF73FFD6D5EC50365F`，304 文件/8019148B。构建临时输出已清理 3957964B/4 文件 → 0B/0 文件，编译进程 EXITED。

夹具身份沿用 `docs/current/issue27-round1-task-20261016.md` 的逐项 SHA；已有 #33 未提交夹具仅登记、不改写、不夹带提交，不伪称 clean tree。测试启动 HEAD 与产品构建提交分别登记，原生 runner 会记录其余实际输入 SHA。冻结后不修改被测产品、DLL、夹具，不覆盖在跑测的 build。

工作区：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。本文件只是准备冻结；**仅当主控正式派发本票并交出唯一跑测位后**执行，不自行并行开测；正式派发后无需询问主控。两个目录必须全新：

```powershell
./tests/test_projectile_motion.ps1 -Case black-bullet-transition-keeps-motion-and-damage -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue29-round1-20261016-150459-offline'
./tests/test_projectile_case.ps1 -Case enemy-black -Mode Native -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-150459076-80ffdc75\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue29-round1-20261016-150459-native'
```

## 执行范围与原票条件

你为另一独立 zcode 跑测方，不是实现方。只跑上述票面命令、直接写回执与 Gitea 状态；不改产品/夹具/文档、不提交 Git、不派工作者，不新增验收条件或审计轮。

先读本/父 AGENTS、README、两份 current 入口，先 CodeGraph 再搜索；所有业务 Shell 固定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，不加 sandbox/审批参数，文件读取用专用工具；git/Gitea 前清掉 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。

原票关闭条件：
- 本独立用例真实通过并记录准确输入身份、结果、ID，不用其他弹种代替。
- 原生双端直接构造该弹种，实际发射、接收、运动和结束；同时间基准轨迹、阵列无同步诱发回拉或周期瞬移，伤害/碰撞不削弱。
- 记录该弹种负载、样本时长、帧耗时与未覆盖；密集混合压力整体由 #23 追踪。
- 进程终态、正式文件/存档审计、清理范围及前后占用齐全。

实机长期授权已生效，允许倒地；夹具增血等价正常难度验收，只记录数值及作用范围，不改正式角色配置、不取消伤害/碰撞/权限。不自然闯关碰运气。

每次测试结束立即清理，只管理本轮进程与两个全新 build 输出；核绝对路径、重解析点、实际依赖，留最小证据及必要输入，删临时运行副本/重复快照/缓存。local 不动，确需清理仅 `tools/prune_local.ps1`。清理受阻如实记 BLOCKED 和残留，不换方法重试。

## 跑测方直接交票

用 `./tools/gitea_api.ps1` POST `repos/admin/etg-multiplayer-mod/issues/29/comments`：完整回执+中文贴纸 `ACCEPTED / 通过`、`CHANGES_REQUIRED / 退回修正` 或 `BLOCKED / 卡住了`。通过时再由你 PATCH `repos/admin/etg-multiplayer-mod/issues/29`，`@{state='closed'}`；否则保持 open，明确实现缺口或缺少的业务决策/资料/外部条件。

回执含 #29/ID、被测源码提交与 DLL SHA、命令原文、原始输出及文件:行号、实际样本时长/负载、帧 p50/p95/p99/max、未覆盖、进程终态、正式/存档审计、清理范围和前后字节。缺数据不编造；离线或只编译不得充当原生通过；不加票面之外的要求。

不回报主控，不交主控审计。完成只按注入 preamble 发一次 worker_done transport（直接交票声明及评论链接，report-path 可用原生 case-result.json），随后 idle。主控只按 Gitea 贴纸机械跟进。
