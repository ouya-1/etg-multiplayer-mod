# #30 第一轮独立跑测交单（2026-10-16，备单未派发）

票 <http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30>；固定 ID `PRJ-BOSS-BULLETKING-HOMING-RING`，实例 `bulletking-homing-ring-projectile`。

票型原为**还欠实现**：已补原版 `BulletKingHomingRing1`/`SmokeBullet`/真实 `homingRing` 原生入口并接入。源码提交 `98fb2d44075d96adc07d0202b50e9aa9d6407a63`，已推送，消息只 `refs #30`。开发编译 exit=0 不是功能通过；现在只欠下面一次独立跑测定状态。

## 冻结身份

- 产品及接线源码：`98fb2d44075d96adc07d0202b50e9aa9d6407a63`。
- `-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-154134818-1241e735\EtgMultiplayerMod.dll'`
- DLL SHA256 `2046CE2697BB34322C56EE2B7A3E33C1451BB50319319257E02BCD89ABC7982E`；同目录 source-bound `result.json`。
- `tests/RealPlayBulletKingInstance.cs` SHA256 `566905E3B0F6044FBAE1ADA368D2C3E83D61AD0A82A5831F8D2F65F0531A6A74`。
- `tests/test_bulletking_homing_ring_native.ps1` SHA256 `4002DC28A68E8CC6E53A97BD75DD6F93AAE03A9478BD953B185EFB1FF75196A6`。
- 实例 JSON SHA256 `9BD319AEF929B14F6CF2B3E69BD7F99FBC60B8A616436FCFD42787B5D3ECA27C`。
- 共享 runner SHA256 `49497C827567AFDD70266594F85D9FB69ECBD048186AD38F9C55E579AF8C33C5`；其余真实编译输入由 runner 冻结记录。
- 产品构建临时3957964B/4文件→0B/0文件；开发 fixture 编译临时 guard/DLL904765B→0B。保留必要产品 DLL/manifest、编译脚本/原始日志。没有原生执行或通过声明。

不得改这些被测输入、DLL或覆盖以下全新 build 目录。原 #33 压力源码仅为保留已有共享编译依赖，不是恢复其停止任务或改变其结论。

## 票面独立命令

**当前 #29 在测，本备单不得自行启动。** 获本票新建 Dispatch 后本票独占跑测位，直接依次跑以下三条命令，分别保留独立结果，不用 Source-only 代替 Native：

```powershell
./tests/test_projectile_instance.ps1 -ProjectileId PRJ-BOSS-BULLETKING-HOMING-RING -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue30-round1-20261016-154134-source'
./tests/test_bulletking_homing_ring_native.ps1 -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-154134818-1241e735\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue30-round1-20261016-154134-motion'
./tests/test_bulletking_homing_ring_native.ps1 -Measurement Performance -Groups 8 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-154134818-1241e735\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\issue30-round1-20261016-154134-performance'
```

Motion 一组真实24发，Performance 八组真实24发（192发），后者关闭逐逻辑帧轨迹，不删弹、不隐藏效果。原版脚本45逻辑帧间隔发组，不自造环形轨迹。夹具本轮 primary player 最大血量1000、finally恢复；强制移动输入走原角色普通移动，保留伤害/碰撞/权限。用户授权该增血诊断等价正常难度验收，允许倒地，不改正式角色配置。实际结果、负载、样本与未覆盖由跑测者记录，不在此预判。

## 跑测方仅两件事

你必须是**本轮全新**独立 zcode，不是实现方。先读父/本 AGENTS、README、current顶部最新执行点、Gitea #30 原票及相关评论；先 CodeGraph 后搜索。所有业务 Shell 固定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，不传 sandbox/审批参数；文件读取用专用工具。git/Gitea 前清掉 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。

只跑上述命令并直接交票。不改产品/夹具/文档、不构建别的产品、不提交 Git、不派第三方、不设审计轮、不新增验收条件。按**原票**关闭条件定一次状态：原版真实资源/组件/视觉、600帧收展/旋转/追踪、黑弹伤害与swept collision、同权威时刻原生轨迹/碰撞/结束、详细轨迹关闭下的多组24发帧耗时/GC/真实在世/主客计数、来源/清理。仅源码断言、编译或替身不足以通过；已知失败/缺样如实写，不能因补了入口就继续无止境接线。

用 `./tools/gitea_api.ps1` POST `repos/admin/etg-multiplayer-mod/issues/30/comments`，完整回执含票号/ID、提交与DLL SHA、三条命令原文、原始输出或文件:行号、实际样本时长/负载、p50/p95/p99/max/长帧、GC/实际计数、未覆盖、进程终态、正式/存档审计、每次清理前后占用。贴：
- `ACCEPTED / 通过`：原票条件全部满足，再 PATCH `repos/admin/etg-multiplayer-mod/issues/30` 为 `@{state='closed'}`。
- `CHANGES_REQUIRED / 退回修正`：明确实现缺口/修正点，保持 open。
- `BLOCKED / 卡住了`：写缺失的必要业务决策/资料/外部条件，保持 open。

每个原生小测试结束立即清理，不等三条全跑完；只管理本轮所有进程/输出。留必要输入、最小证据/轻量结果，删运行副本/重复缓存。核绝对路径/重解析点/依赖，记录字节；`local/` 不动，必须清时仅 `tools/prune_local.ps1`，受阻记 BLOCKED/残留，不绕过。

**详细结果只写 Gitea，不回传主控。** 最后按注入 preamble 发一次 `worker_done`，transport仅评论链接与生成的最小回执路径，不承接新任务；主控轮次边界结算后释放、关闭并核退出，不复用。
