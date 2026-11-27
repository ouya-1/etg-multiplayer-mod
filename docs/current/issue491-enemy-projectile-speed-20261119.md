# #491 客机有效敌弹减速贡献

2026-11-20，实施工作者交接。基线 `b36e61bd0af10650146a6e18dc47d50c5f7a239a`，隔离分支 `fix/remote-enemy-speed-491-20261119`，工作树 `C:\Users\admin\AppData\Local\Temp\etg-491-fix-20261119`。开工核实 PS7.6.5、HEAD、分支及干净差异；已读工作树规则、NEXT_GOAL、PROJECT_STATUS 和指定的 #491 正文/评论。游戏目录及其父目录均未找到 AGENTS.md；按用户给定 PS7/禁 profile、主仓 CodeGraph 查询规则执行。

## 当前结论

范围仅 S1/S2 源码与离线。独立验证已完成：专套102/0及12个实际行为负控、Charge28/0及基线28/8、Stats70/0；Mod实际安装与compat324/version0.324.0已独核。最终组合544源0错102警告。当前进度：已勾 2/4（本轮 +2），PR1272已合，已按源码交付行政关闭。限定两件具名道具乘法来源及现役生命周期，不外推任意加法stat23分解。R1/R2实机未验，旧失败/缺证不改，未用WINDOW。证据见[本轮索引](evidence-open-review-20261120/verification.md)。

## 2026-11-27：倍率夹具的生命周期依赖（#1898）

在 `120b58d1` 上，默认入口编译 `Boundary.cs` 时有 5 个 CS0103：同一个 `vitalsEquipment` 缺两次，另缺两个分页游标和 `ResetHeartStorageSlot`，业务未运行。这五处编译错误本身不能证明游戏倍率算法失效。夹具现为装备分页提供可清空、按席移除的集合及游标，并给红心存储提供不参与本套判定的退席出口；真实 `ResetVitalsSession` 和 `ReleaseDepartedSeat` 继续调用产品统计清理。用例在重置后先查实际表已空，在退席后先查实际行已删除，再查倍率，排除了仅靠断线过滤造成的假绿。旧 #491 的验收及实机缺证不改写。

独立执行现役 `-IncludeMutations` 入口：正控 102/102；12 个负控全部编译成功、各执行 102 项、测试进程均退出 1。下列为每个变异实际的**业务失败数**，不是新发现的游戏缺陷：

| 采集与 Turbo | 失败 | 报告与消费 | 失败 | 连接与生命周期 | 失败 |
|---|---:|---|---:|---|---:|
| 漏采集 | 28 | 漏传字段 | 25 | 缺连接过滤 | 2 |
| 重复计入 Turbo | 10 | 漏乘远端贡献 | 21 | 复用旧席位贡献 | 1 |
| 按模式而非已装修饰符去 Turbo | 1 | 漏装 Harmony 钩子 | 21 | 不按楼层重置 | 3 |
| 重算不标脏 | 6 | getter 不刷楼层 | 1 | 会话未清表 | 1 |

例如：移除连接判定后，超时席位仍给出 0.8 而非 1；移除会话清表后，直接命中“重置后后续快照不应含旧行”。使用真实 Harmony 与原生源码投影，未测 Unity 飞行、网络、装备分页或红心存储。独占 TEMP 清去生成源码和 EXE，保留结果和编译/业务日志。未实机、未用 WINDOW。

## 产品改动

- `EtgMultiplayerStatsWire.cs` 在原 20 项后追加索引 23，位置 20。0x94 为 113B/count21；0x95 为 `12 + 109 × records`，四人 448B。原索引与 chargeAmount 位置不动。字段语义是所属端 `GetStatValue(stat23)` 除以该玩家已安装的 `m_turboEnemyBulletModifier.amount`，没有 Turbo 修饰符时原值上报。
- `EtgMultiplayerStats.cs` 继续依赖原生重算事件、实际采集/上行、主机所属槽接收、现役重发和快照对账。没有读装备 ID、拼两件道具常数、修改个人 StatValues 或主动触发 RecalculateStats。读取实际已安装 Turbo 修饰符，避免标志刚切换但原生尚未重算时按模式标志误除。
- `EtgMultiplayerEnemyProjectileSpeed.cs` 给原生 `PlayerStats.GetTotalEnemyProjectileSpeedMultiplier` 加 postfix。仅会话中的主机将当前连接的远端贡献乘入原生结果；主机原生 Primary/Secondary 结果原样保留，原生 `Projectile.UpdateEnemyBulletSpeedMultiplier` 继续处理 base、Dungeon 和原生 coop 因子。没有改敌弹移动、伤害、广播或客机副本速度。
- 核源码发现正常换层不总经 `ResetCombatSession`，超时移除连接也不经显式 `ReleaseDepartedSeat`。因此统计在采集、接收、快照入口及主机倍率消费时按现役楼层号切换基线；报告记录当时的 Peer，消费要求仍是当前连接。新楼层首次报告即使先于 tick 到达也不会再被 tick 清掉；新连接同值报告仍更新归属，旧连接行不会被新座位继承。显式离开及会话重置沿用已有清表入口。

## 产品整合边界

1. 集成候选在现有 `InstallVitalsHooks(h)` 安装位置调用 `InstallEnemyProjectileSpeedHooks(h)`，独立源码核已确认；主机原生消费依赖该实际安装调用。
2. 集成候选统一到 compat324/version0.324.0，byte wire保持255；20→21项不能在旧compat323下交付。协议同步与分派检查通过，握手实机未跑。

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

整合后将 `-SourceRoot` 指到整合源码。测试自身调用产品安装方法；因此还须独立核对 Mod 实际安装调用与 compat 升版，不能以夹具的手动安装代替产品接线。用户安排 Einstein 独立执行这十三种模式，本工作者未重复运行；现役 ChargeStats/StatsConvergence 适配与新增授权下的执行结果见末节。

## 已执行与局限

- 产品编译：主仓 `tools/build_review_candidate.ps1 -SourceDirectory <本工作树/src>`，543 源，0 错误、102 警告。结果在 `%TEMP%\etg-491-product-compile-20261120-r1\result.json`；只编译，候选已按工具清理。
- 测试编译：上述脚本加 `-IncludeMutations -CompileOnly`，正控及十二个负控都编译成功；最新结果 `%TEMP%\etg-491-compile-20261120-r2\result.json`，状态 `COMPILED_NOT_RUN`，全部 `testExit=null`。r1 重复编译记录已按绝对路径、祖先、所有权及活跃消费者检查后清理。
- 原生重算仅投影本票乘数来源与终值公式，省略协同、生命等无关副作用；传输、几何、其余生命周期依赖为夹具替身。不证明真实游戏重算时序、网络封套接包、Rigidbody 速度、像素、Steam 或双端/四端行为。两件道具倍率取自原票资源证据，本轮未重读游戏资源。
- 输出清理限定本轮独占 TEMP 目录中的生成投影和可执行文件；编译/测试日志与 result 保留作最小交接证据。未触及正式插件、资源、存档、配置、local 或 .codegraph。既有产品统计摘要逻辑未改，新增测试没有哈希或身份回执断言。

## 现役回归适配（2026-11-20）

此次单独提交仅修改 `ChargeStatsTests.cs`、`StatsConvergenceTests.cs`、`test_dual_wield_operation_temp.ps1` 的 ChargeStats 分支、`test_stats_convergence.ps1` 边界说明和本专题。没有改产品、共享 WeaponPresentation 模型、历史 `ChargeStatsSources.md` 或历史结果。

ChargeStats 保留原有 charge 索引、跨档时刻、生成次数、零倍率、默认值、槽位、动态更新、释放、操作切换和重置用例；布局更新为21项/113B、单行快照121B/每行109B，stat25仍在位置19，stat23追加位置20。新增有效 stat23/Turbo 归一采集、20项旧包拒收及敌弹倍率不改变蓄力时钟检查；原来的 stat25 非有限值反例固定写104偏移，不随新增尾项悄悄改测 stat23。当前共28项。

ChargeStats 当前负控改为本票实现前 `b36e61bd` 的完整实际成员及 StatsWire，预期只有8项新增采集/布局合同失败，其余20项（含所有蓄力行为）保持通过；不重跑 #1060 已结束的旧 `f46321dd` 控制，也不改其历史23/0及12败结果。runner 对当前28项及负控8个失败名称仍精确核验。

StatsConvergence 保留原62项重发、丢包、self drift、会话闸门、去重及重置用例，四行快照改448B；新增8项覆盖21项布局、Turbo归一后的self drift、只改stat23时的收敛、原生值不改写、换层重发及先接报告后tick。当前共70项。

新增 Stats 依赖的 Peer、楼层、Turbo 修饰符/字段查找均在夹具或该 Suite 的 TEMP 模型内提供。ChargeStats 的现役公共表现成员还依赖 `PlayerShotAfterImage`、Hollow 和死亡 footer 接口，已在 ChargeStats 夹具补空类型/空出口，使旧 charge 用例可继续执行；这些出口未被此套验收，不声称验证死亡/Hollow 表现。真正敌弹 Harmony 消费仍由独立 #491 专套负责。

两条实际运行入口均无当前取消的文件哈希断言，无需删除。ChargeStats 只读取旧 `test_weapon_presentation.ps1` 的 AST 字面量成员表，不执行其中历史 hash/local 流程；该旧 runner 未改。

实施者已执行，独立复核待办：

| 套件 | 结果 | 独占 TEMP 最小证据 |
| --- | --- | --- |
| ChargeStats | 候选28/0；基线28项恰好8败/20通过；两侧编译0、无 CASE_ERROR，runner PASS_OFFLINE | `etgm-charge491-regression-20261120-r3` |
| StatsConvergence | 70/0，compile/test/runner均0 | `etgm-stats-837-491-20261120-r1` |

ChargeStats r1 缺 PlayerShotAfterImage、r2 缺死亡 footer 模型入口而编译失败，保留各自失败日志/result，不能当负控通过；r3补齐后重跑完成。各轮runner已核输出范围、所有权、祖先与活跃消费者并删除生成源码/exe，只保文本证据。没有扩跑 Presentation、DualWield、ContinuousMuzzle 或全测试集，也未重新编译产品。

独立验证者在应用本次 tests 提交的工作树执行，输出目录须为新的 TEMP 直接子目录：

```powershell
pwsh -NoProfile -File tests/test_dual_wield_operation_temp.ps1 -Suite ChargeStats `
  -NativeModuleSource 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled\ProjectileModule.cs' `
  -Out (Join-Path $env:TEMP ('etgm-charge491-review-' + [guid]::NewGuid().ToString('N')))
pwsh -NoProfile -File tests/test_stats_convergence.ps1 `
  -OutputDirectory (Join-Path $env:TEMP ('etgm-stats-837-491-review-' + [guid]::NewGuid().ToString('N')))
```
