# #491 客机有效敌弹减速贡献

2026-11-20，实施工作者交接。基线 `b36e61bd0af10650146a6e18dc47d50c5f7a239a`，隔离分支 `fix/remote-enemy-speed-491-20261119`，工作树 `C:\Users\admin\AppData\Local\Temp\etg-491-fix-20261119`。开工核实 PS7.6.5、HEAD、分支及干净差异；已读工作树规则、NEXT_GOAL、PROJECT_STATUS 和指定的 #491 正文/评论。游戏目录及其父目录均未找到 AGENTS.md；按用户给定 PS7/禁 profile、主仓 CodeGraph 查询规则执行。

## 当前结论

范围仅 S1/S2 源码候选与独立离线测试。当前进度：已勾 0/4（本轮 +0）。实施者仅编译，未执行行为测试或独立验收；S1/S2 仍待主集成者接线、统一兼容代及独立验证。R1/R2 实机未验，旧失败/缺证不改。未用 WINDOW，N/T 不适用。未调用 API、推送、实机、部署；Issue 正文与结论评论由主集成者更新。

## 产品改动

- `EtgMultiplayerStatsWire.cs` 在原 20 项后追加索引 23，位置 20。0x94 为 113B/count21；0x95 为 `12 + 109 × records`，四人 448B。原索引与 chargeAmount 位置不动。字段语义是所属端 `GetStatValue(stat23)` 除以该玩家已安装的 `m_turboEnemyBulletModifier.amount`，没有 Turbo 修饰符时原值上报。
- `EtgMultiplayerStats.cs` 继续依赖原生重算事件、实际采集/上行、主机所属槽接收、现役重发和快照对账。没有读装备 ID、拼两件道具常数、修改个人 StatValues 或主动触发 RecalculateStats。读取实际已安装 Turbo 修饰符，避免标志刚切换但原生尚未重算时按模式标志误除。
- `EtgMultiplayerEnemyProjectileSpeed.cs` 给原生 `PlayerStats.GetTotalEnemyProjectileSpeedMultiplier` 加 postfix。仅会话中的主机将当前连接的远端贡献乘入原生结果；主机原生 Primary/Secondary 结果原样保留，原生 `Projectile.UpdateEnemyBulletSpeedMultiplier` 继续处理 base、Dungeon 和原生 coop 因子。没有改敌弹移动、伤害、广播或客机副本速度。
- 核源码发现正常换层不总经 `ResetCombatSession`，超时移除连接也不经显式 `ReleaseDepartedSeat`。因此统计在采集、接收、快照入口及主机倍率消费时按现役楼层号切换基线；报告记录当时的 Peer，消费要求仍是当前连接。新楼层首次报告即使先于 tick 到达也不会再被 tick 清掉；新连接同值报告仍更新归属，旧连接行不会被新座位继承。显式离开及会话重置沿用已有清表入口。

## 主集成者需完成的两处接线

1. 当前没有独立 Stats 安装入口；在 `EtgMultiplayerMod.cs` 的现有安装位置，将 `try { InstallVitalsHooks(h); }` 改为 `try { InstallVitalsHooks(h); InstallEnemyProjectileSpeedHooks(h); }`，沿用该处 catch。工作者未改 Mod；**未完成这一步时原生总倍率不会消费远端贡献**。
2. `EtgMultiplayerProtocol.cs` 的 `CompatibilityRevision` 当前为 323，由主集成者与同轮变更统一合法升版，并同步插件版本及协议说明；byte wire revision 已为 255，勿溢出。此次 20→21 项不允许在旧 compat 下交付。工作者未改 Protocol 或全局状态。

## 离线测试入口与覆盖

新增 `EnemyProjectileSpeedFixture.cs`、`EnemyProjectileSpeedTests.cs` 和 `test_enemy_projectile_speed.ps1`，独立于历史 charge/convergence 夹具。编译完整产品 Stats/StatsWire/EnemyProjectileSpeed；从指定主仓反编译源提取原生 GetStatValue、GetTotalEnemyProjectileSpeedMultiplier、UpdateTurboModeStats、UpdateEnemyBulletSpeedMultiplier、ApplyStatModifier、ownerless/passive 遍历及终值公式。采集→实际 Tick 上报→接受→原生 getter→原生 Projectile 倍率计算由真实源码驱动，测试运行时使用真实 Harmony；不会复制游戏 DLL 或反编译文件进工作树。

用例覆盖 0.85/0.8 分属和同属、非具名任意倍率与零值、四槽 Turbo 一次、实际 Turbo 字段和切换顺序、原生 base/Dungeon/Secondary/coop 分支、重算标脏丢弃、连接超时/退出/换主、换层基线/先包后 tick、会话重置、新旧包形状、非有限/越界拒收、槽位归属和暂拒重发。

十二个可执行源码变体分别移除采集、Turbo 归一、实际 Turbo 来源、wire 字段、主机消费、钩子安装、连接筛选、连接归属、楼层重置、getter 楼层刷新、会话清表、重算标脏。负控必须完整输出行为汇总且非零失败，编译失败/崩溃不当反例通过。

独立验证者在新独占 TEMP 输出目录执行（不要加 `-CompileOnly`）：

```powershell
pwsh -NoProfile -File 'C:\Users\admin\AppData\Local\Temp\etg-491-fix-20261119\tests\test_enemy_projectile_speed.ps1' `
  -SourceRoot 'C:\Users\admin\AppData\Local\Temp\etg-491-fix-20261119' `
  -NativeRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -Game 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -Out (Join-Path $env:TEMP ('etg-491-independent-' + [guid]::NewGuid().ToString('N'))) `
  -IncludeMutations
```

整合后将 `-SourceRoot` 指到整合源码。测试自身调用产品安装方法；因此还须独立核对 Mod 实际安装调用与 compat 升版，不能以夹具的手动安装代替产品接线。历史 `ChargeStatsTests` 的 20 项/108B 断言及既有 `StatsConvergenceTests` 的 partial stub 尚未迁移，不能将这些旧夹具当本轮已通过；本轮未改它们。

## 已执行与局限

- 产品编译：主仓 `tools/build_review_candidate.ps1 -SourceDirectory <本工作树/src>`，543 源，0 错误、102 警告。结果在 `%TEMP%\etg-491-product-compile-20261120-r1\result.json`；只编译，候选已按工具清理。
- 测试编译：上述脚本加 `-IncludeMutations -CompileOnly`，正控及十二个负控都编译成功；最新结果 `%TEMP%\etg-491-compile-20261120-r2\result.json`，状态 `COMPILED_NOT_RUN`，全部 `testExit=null`。r1 重复编译记录已按绝对路径、祖先、所有权及活跃消费者检查后清理。
- 原生重算仅投影本票乘数来源与终值公式，省略协同、生命等无关副作用；传输、几何、其余生命周期依赖为夹具替身。不证明真实游戏重算时序、网络封套接包、Rigidbody 速度、像素、Steam 或双端/四端行为。两件道具倍率取自原票资源证据，本轮未重读游戏资源。
- 输出清理限定本轮独占 TEMP 目录中的生成投影和可执行文件；编译/测试日志与 result 保留作最小交接证据。未触及正式插件、资源、存档、配置、local 或 .codegraph。既有产品统计摘要逻辑未改，新增测试没有哈希或身份回执断言。
