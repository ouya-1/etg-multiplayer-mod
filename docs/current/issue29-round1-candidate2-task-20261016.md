# #29 第一轮：新候选交单（2026-10-16）

- 票：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/29>，用例 `enemy-black`。
- 票型：**只欠跑测**。本轮没有 #29 行为修改；已有独立入口直接执行，不扩边界。
- 旧 `issue29-round1-task-20261016.md` 只是未派单备单，从未执行；输入原样保存在 `build/issue29-prepared-v1-inputs-20261016-153600/identity.json`（9个源文件408992B）。旧 DLL 不改、不把旧身份算通过。**本文件才是实际派单**。

## 冻结身份

源码提交（产品+本轮夹具接线均已推送）：`98fb2d44075d96adc07d0202b50e9aa9d6407a63`。

`-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-154134818-1241e735\EtgMultiplayerMod.dll'`

DLL SHA256：`2046CE2697BB34322C56EE2B7A3E33C1451BB50319319257E02BCD89ABC7982E`。同目录 `result.json` 编译/来源/保留均通过；304产品源文件8019148B，无产品修改。构建临时物3957964B/4文件→0B/0文件，编译进程退出。当前 HEAD 可有后续仅文档提交，回执仍登记此被测源码提交，不混淆。

关键夹具 SHA256（其余编译输入由 runner 保存真实指纹）：

| 输入 | SHA256 |
| --- | --- |
| `tests/test_projectile_motion.ps1` | `E02CC4974A4E73D887981ACD439AE95252C919CA716FC1E1C08A496DA26D2163` |
| `tests/ProjectileMotionTests.cs` | `1249138B221D715106A4287327D5BFCBA02549F493E627904B50E6BBF86B6D0A` |
| `tests/test_projectile_case.ps1` | `7BE9220A6FDD898C45CCD0CAB91564BC3878590647428ACEA7BCC892D0218EC8` |
| `tests/run_real_play_probe.ps1` | `49497C827567AFDD70266594F85D9FB69ECBD048186AD38F9C55E579AF8C33C5` |
| `tests/RealPlayProjectileCases.cs` | `762A7F2D562DA62B41378FAF9947E9271A914DAB83CA5326CA1E20C39F132AA5` |
| `tests/RealPlayProjectileInstance.cs` | `E0A5534097F2B58C214490E95BAB725C7537D34428950A1D125133791557804F` |
| `tests/RealPlayBulletKingInstance.cs` | `566905E3B0F6044FBAE1ADA368D2C3E83D61AD0A82A5831F8D2F65F0531A6A74` |

这些被测输入、DLL和以下全新输出目录不得覆盖。本轮独占跑测位，可立即执行。

```powershell
./tests/test_projectile_motion.ps1 -Case black-bullet-transition-keeps-motion-and-damage -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue29-round1-20261016-154134-offline'
./tests/test_projectile_case.ps1 -Case enemy-black -Mode Native -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-154134818-1241e735\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue29-round1-20261016-154134-native'
```

## 独立跑测范围及直接交票

你是**为本轮新建**的独立 zcode，未实现本轮代码。只做两件事：跑上面命令；直接把回执、贴纸和票状态写进 Gitea。不改源码/夹具/文档，不构建另一产品，不提交 Git，不派第三方，不新增验收条件。

先读本/父 AGENTS、README、两份 current 入口（可变状态读顶部最新执行点，不调查旧历史），先 CodeGraph 再搜索。业务 Shell 用 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，不传 sandbox/审批参数；文件读取用专用工具。git/Gitea 前清掉 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。

原票关闭条件：独立离线真过；原生双端实际发射/接收/运动/结束，本弹种同权威时间轨迹/阵列无同步诱发回拉/周期瞬移、伤害/碰撞不削弱；本负载/时长/帧耗时与未覆盖齐全；进程终态、正式/存档审计与清理齐全。混合高压归 #23，不加要求。实机已授权，允许倒地；夹具增血等价正常难度验收，记录数值/范围，不改正式角色、不取消伤害/碰撞/权限。

通过 `./tools/gitea_api.ps1` POST `repos/admin/etg-multiplayer-mod/issues/29/comments`，回执附中文贴纸：
- `ACCEPTED / 通过`：满足本票全部原条件，随后 PATCH `repos/admin/etg-multiplayer-mod/issues/29`，`@{state='closed'}`。
- `CHANGES_REQUIRED / 退回修正`：明确实现缺口及修正点，保持 open。
- `BLOCKED / 卡住了`：明确缺少的业务决策/资料/外部条件，保持 open。

回执必须含票号/ID、上述提交/DLL SHA/命令原文、原始输出或文件:行号、实际负载/样本时长、p50/p95/p99/max及长帧、未覆盖、进程终态、正式/存档审计与清理前后占用。仅离线/编译不能写原生通过。用现有证据定一次状态，不扩边界追加调查。

每轮结束立即清理本轮拥有的临时运行副本/缓存，留必要输入、最小证据和轻量结果；核绝对路径/重解析点/消费者，记清前后字节。`local/` 不动；必须清时只能 `tools/prune_local.ps1`。受阻如实记 BLOCKED 和残留。

**结果只写票面，不回传主控。** 完成后按新 preamble 发一次 `worker_done`，transport 只含直接交票完成及评论链接（report-path 可用生成的 `case-result.json`）；不承接其他任务。主控在轮次边界结算后释放、关闭并核退出，不复用本实例。
