# #27 第一轮独立跑测交单（2026-10-16）

票：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/27>；用例 `enemy-accelerating`。
票型：**只欠跑测**。原生加速轨迹已在 `tests/RealPlayProjectileCases.cs:805`，本轮无产品/夹具修改；不得因旧票“正在接线”继续停留。

## 冻结身份与命令

- 产品源码提交（已在 origin/main）：`359784a7f578101c4b6b7cc74e99d2279d19587d`。304 个 src 文件无未提交变更，构建来源为同一提交。
- `-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-150459076-80ffdc75\EtgMultiplayerMod.dll'`
- DLL SHA256：`DFEAEFDB5FA7E83A7D8CCB3D1E4FEE1F4F70127D7ADD398FAC87A151B797FD61`。
- 同目录 `result.json`：`ok=true, stage=compiled, retained.state=RETAINED`；源集摘要 `69FDC6E349733D488526C5144123F48EEC6A1AC819A59EAF73FFD6D5EC50365F`，304 文件/8019148B。此次构建临时目录已清理 3957964B/4 文件 → 0B/0 文件，编译进程 EXITED。保留 DLL 与 manifest，供本轮及下一张无产品改动票使用。
- 产品源码、DLL、所有被测夹具在本轮结束前不再修改。已有 #33 未提交夹具不是本轮实现，不夹带提交、不伪称 clean tree；实际夹具 SHA 如下。原生 runner 会记录其余实际输入 SHA；测试启动时的 HEAD 与产品构建提交分别登记，不混淆。

| 输入 | SHA256 |
| --- | --- |
| `tests/test_projectile_motion.ps1` | `E02CC4974A4E73D887981ACD439AE95252C919CA716FC1E1C08A496DA26D2163` |
| `tests/ProjectileMotionTests.cs` | `1249138B221D715106A4287327D5BFCBA02549F493E627904B50E6BBF86B6D0A` |
| `tests/test_projectile_case.ps1` | `7BE9220A6FDD898C45CCD0CAB91564BC3878590647428ACEA7BCC892D0218EC8` |
| `tests/projectile-cases.json` | `80155B914FCA6634400B169A7D8D04358C5D7525542B751FD90DE388DC31D431` |
| `tests/run_real_play_probe.ps1` | `96CF5B34043CCFC1C00677891589CC11189A346930FCFF9B37F9D4A6A4B04AA8` |
| `tests/RealPlayProjectileCases.cs` | `762A7F2D562DA62B41378FAF9947E9271A914DAB83CA5326CA1E20C39F132AA5` |
| `tests/RealPlayProjectileInstance.cs`（原有 #33 未提交） | `3A83A0095A0A6535D61CFE5B584C2833821775B8BAA5C0A06E086B39E7BBA026` |
| `tests/RealPlayBashelliskPressure.cs`（原有 #33 未提交） | `01B5F40535EBB5E671A69AEFFA49DBDDB7FB315B587CE5D182D08E3413ABA7FC` |

工作区 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。以下两个目录必须全新；本票独占跑测位，可直接执行，不需等主控授权或向主控提问：

```powershell
./tests/test_projectile_motion.ps1 -Case accelerating-trajectory-follows-position-samples -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue27-round1-20261016-150459-offline'
./tests/test_projectile_case.ps1 -Case enemy-accelerating -Mode Native -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-150459076-80ffdc75\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue27-round1-20261016-150459-native'
```

所有业务 Shell 仅由 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile` 执行，不传 sandbox/审批参数；文件读取用专用工具。git/Gitea 前清掉 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。先读本/父 AGENTS、README、两份 current 入口，先 CodeGraph 再搜索。

## 跑测方范围（仅两件事）

你是另一独立 zcode，不是实现方。只跑以上票面命令并直接写回执、贴纸与 Gitea 状态；不改产品/夹具/文档，不提交 Git，不派工作者、不另设审计、不新增验收条件。必要的现有观测结果读取与清理属于跑测。实机长期授权有效，允许倒地；本项目夹具增血诊断等价正常难度验收，只记录增血数值/作用范围，不改正式角色配置，不取消伤害、碰撞或权限。

原票关闭条件（不追加）：
- 本独立用例真实通过，准确输入身份、结果、ID，不用其他弹种代替。
- 原生双端直接构造加速弹，实际发射、接收、运动和结束；同时间基准轨迹/阵列无同步诱发回拉或周期瞬移，伤害/碰撞不削弱。
- 记录本弹种负载、样本时长、帧耗时与未覆盖；密集混合整体仍归 #23。
- 进程终态、正式文件/存档审计、清理范围及前后占用齐全。

测试结束立即按既有规则清理，只管理本轮拥有的进程与上述全新 build 目录。核绝对路径、重解析点和依赖，留下最小证据/必要输入，删临时运行副本与缓存。`local/` 不动（必须动时仅用 `tools/prune_local.ps1`）。受阻如实写 BLOCKED 与残留，不换方式重试。

## 结果只写 Gitea，不回传本会话

用 `./tools/gitea_api.ps1`，POST `repos/admin/etg-multiplayer-mod/issues/27/comments`，包含**完整回执与中文贴纸**：
- `ACCEPTED / 通过`：满足本票关闭条件；再 PATCH `repos/admin/etg-multiplayer-mod/issues/27`，`@{state='closed'}`。
- `CHANGES_REQUIRED / 退回修正`：明确实现缺口，写修正点，票保持 open。
- `BLOCKED / 卡住了`：缺业务决策、必要资料或外部条件，明确缺什么，票保持 open。

回执含票号/ID、被测源码提交与 DLL SHA、命令原文、原始输出及文件:行号、实际样本时长/负载、帧耗时 p50/p95/p99/max、未覆盖、进程终态、正式/存档审计与清理前后字节。离线替身或仅编译不能贴原生通过；缺数据不编造。沿票面关闭条件定一次状态，不扩边界追查。

完成仅按新注入 preamble 发送一次 `worker_done`（可用原生 `case-result.json` 作 report-path，transport 仅声明直接交票完成与 Gitea 评论链接），随后 idle。不得把详细跑测报告回传主控，主控只读票面贴纸机械跟进。
