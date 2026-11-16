# Cerebral Bore 选敌夹具（#1068）

交付及真实负控基线 `a25bc9bf`，产品源提交 `9684cf83df7c6d674ef0875cfed6027a65f0683b`，已由 lead 整合为 `b2edc332`／PR1070。实际实现树的产品父提交 `0bd4573f` 是正常合并 main `5bf9ea83` 后的检查点；产品目标文件在该父提交与交付基线间没有差异。没有在未提交修改上 stash/reset/rebase/merge。lead 只需 cherry-pick 本次测试差量；不重复整合旧 #1060。

实现、独立静核、命令执行分立。执行输入`7315841c`：Bore候选16/0/0、真a25bc9bf基线精确七失败/九通过/0ERROR；Homing候选10/0/0。编译均0错误，Bore各3警告、Homing2警告，test0/1/0、各runner0。独立产品/fixture静核接受；完整497源组合编译0错误/102警告。未实机、未用WINDOW，无N/T。

## 产品与真实来源

产品只增加 `CerebralBoreProjectile.AcquireTarget` 的 Harmony 安装项，并让原 `PlayerProjectileTargetsTranspiler` 接收 `MethodBase __originalMethod`：Homing 的来源保持 `this.m_projectile`，Bore 的来源为 `this`。两个原生 query 都改调现有 `PlayerProjectileRoomTargets`，不改 room 表达式或候选筛选规则。

外部只读来源是安装目录 `multiplayer_mod/decompiled`：

- `CerebralBoreProjectile.cs:71` 完整 `AcquireTarget`，以及它直接使用的四个真实字段 `m_targetEnemy/m_startPosition/m_initialAimPoint/m_currentBezierPoint`。玩家路径保留 `Owner.CurrentRoom` 和 `unadjustedAimPoint`，非玩家路径保留 Owner 绝对房间和弹丸位置；未改写为直接调用 helper。
- `BraveUtility.cs:337/342/347` 三个完整 `GetClosestToPosition<T>` 重载。真正选择最近目标的循环、sprite/transform位置分支、Unique谓词调用及严格小于比较都执行这些方法，未在夹具中复制选择器。
- 原 Bore `:42` Start、`:106` Move 调用 AcquireTarget；`:127` HandleBoring 与`:212` OnDestroy释放占用标记。这些是静态调用/生命周期依据，本套不执行它们，不冒充完整钻头、stun、伤害或爆炸验收。

正常资源范围沿用已独立核实的362/717以及624强charge Drill；393正常Charged实际Anvil，不以普通残留槽作为反例。本套不给三个枪ID分别凑相同断言，也不从模型对象名称推导资源绑定；不加载实际prefab。Bore选敌没有随机调用，等距时保留当前输入枚举首项，不新增排序，不声称网络复制体枚举顺序与原生注册顺序必然一致。

## 实际执行链及依赖

复用 `test_player_projectile_targets_temp.ps1`，新增 `-Suite Bore -Control Current|Baseline`。每个control在独占新TEMP目录编译为独立进程，使用同一当前fixture及同一外部原生算法；产品文件 `EtgMultiplayerPlayerProjectileTargets.cs` 则分别取当前工作树或 `git show a25bc9bf` 完整原文。Mod中的installer调用从相应版本静读，实际installer在CLR进程由fixture调用。

`真实 InstallPlayerProjectileTargetHooks → 实际 Harmony.Patch → 抽取原生 AcquireTarget → 被改写的 room query → 实际 PlayerProjectileRoomTargets → 原生 GetClosestToPosition 重载链 → 原生 m_targetEnemy/UniquePlayerTargetFlag 写入`。

夹具通过反射调用真实受保护的 AcquireTarget和读取私有字段；没有在副本方法里直接调用helper来伪造transpiler效果。IL结构用例另读取原方法指令、在两处query附标签后调用实际transpiler，核两次 `ldarg.0/call`、标签/异常块保留及非query指令对象原样；此结构用例不替代安装后的行为用例。

共享模型补最小数据/API：Component绝对房间、Transform.right、向量加法/缩放/平方长度、玩家aim、AIActor继承BraveBehaviour及Unique标记，以满足真实方法约束。Unity对象真假、房间注册/查找、网络复制体标记及资源位置仍是CLR模型。外部源仅在TEMP抽取，不入库；三份最近方法与Bore字段/方法的源路径/起始行保留在spans.json。未运行原生Start/Move、轨迹、池、stun、伤害、爆炸、OnDestroy或实际游戏Harmony。

旧Homing套仍为完整外部 `HomingModifier.cs` 加原10项用例，唯一用例正文差异是直调 `PlayerProjectileTargetsTranspiler(original, native)`，其中 `native` 明确来自 `HomingModifier.ModifyVelocity` 的MethodInfo。该套的空Bore方法仅满足新增安装依赖，不证明Bore行为。`-Suite Bore` 在TEMP将整个空Bore类替换为实际提取类，不保留重复声明。

2026-11-15 #1112 相邻夹具维护基于正常合入 `00e8b51a` 的产品：共享模型补空 `ChainBulletsModifier.DoChain`、`SpeculativeRigidbody.UnitCenter` 和按既有Dungeon数据查房的 `Vector2.GetAbsoluteRoom`，仅满足新增installer/helper依赖，不构成Chain行为证据。Homing原10项与Bore原16项断言、真基线及负控预期保持；本轮仅编辑，未编译、未测试、未调用API，旧结果不改写，未用WINDOW。

2026-11-15 #1115 必要相邻维护：clean 树正常合入 `origin/main c7903dc5`，带入 `fc1b4fda` 的Chain条件依赖。共享模型只增空 `InstantlyDamageAllProjectile.Move` 和调用即抛出的 `RoomHandler.ApplyActionToNearbyEnemies` 安装依赖；已有 `Vector2.magnitude` 沿用。Homing10/Bore16断言、原生抽取、负控与旧结果不改；不构成Instant行为证据，真实范围链由独立 `InstantAreaTargetsFixture.cs` 执行。本轮未编译、未测试、未调用API，未用WINDOW。

真实基线installer仍只安装Homing，且transpiler仍只有一个参数。runner仅在基线TEMP模型内把那个不执行的旧Homing直调参数表适配回 `(original)`，不改基线产品、installer或Bore原生方法。Bore的IL用例先检查实际安装信息；基线在明确的缺安装断言处失败，随后各行为用例独立运行，不会以反射参数数量错误充当负控。

## 固定用例与真基线预期

Bore固定16项，执行符合预先冻结的判据：候选16通过、0错误，真实基线精确7失败、9通过。7个失败分为1项安装结构和6项消费者观察，不等于7个独立产品机制。runner同时锁定完整用例名、总数、失败名和具体失败消息；编译失败、ERROR、缺失摘要、少跑、多跑或其他断言失败均为执行失败。

| 指定基线失败名 | 类别与输入 |
|---|---|
| bore-il-two-queries-this-preserved | 安装结构：基线实际installer没有安装AcquireTarget；预期消息精确为 `Bore installer did not patch AcquireTarget` |
| bore-local-aim-selects-replica | 本地玩家：近弹丸副本、近aim副本及native干扰目标同时存在；应选择近aim副本并只设置其标记，基线选择native干扰目标 |
| bore-owner-room-not-projectile-room | 玩家位于房间A、弹丸及aim在B；A副本仍是正确候选，基线空native列表得null |
| bore-unique-flags-separate-targets | 已有reserved近目标被排除；两枚Bore顺序调用应分别占用其余最近两个副本，基线两次均null |
| bore-query-keeps-native-filter-policy | 最近副本带IsGone/不值得射击/不可见/不可命中等模型属性；原Bore只有Unique谓词，不借Homing额外筛除，基线null |
| bore-room-floor-replica-membership | 错楼层、非复制体、异房及越界输入排除，只剩当前楼层同房副本；基线null |
| bore-native-closest-transform-fallback | 无sprite目标用transform；有sprite目标用sprite中心，即使其transform另处也不混用，基线null |

其余9个对照为：等距保持当前枚举、host原查询与aim/标记、其他玩家原房间查询、非玩家按弹丸位置选择、无plugin/未启动会话回落、null Owner不查、玩家null room提前返回、空列表清空目标并初始化路径字段、全reserved无目标。等距与全reserved对照把同样候选放入native列表，使基线能验证相同选择语义，而不是所有对照都因空列表偶然通过。

行为用例都调用实际被Harmony安装的AcquireTarget。检查null只导致普通断言失败，不再解引用未选择的目标；反射/编译异常记录ERROR而不是预计失败。非玩家Owner第二query确实可达，用明确绝对房间及两个不同距离的native目标核原回落与位置选择。

## 执行入口与清理

以下三项已由独立executor各完成一次，实际目录为 `TEMP/etgm-bore1068-{current,baseline,homing}-20261115-r1`。公共参数 `-CoreDirectory '<游戏>/BepInEx/core'`、`-NativeSource '<游戏>/multiplayer_mod/decompiled/HomingModifier.cs'`：

1. `tests/test_player_projectile_targets_temp.ps1 -Suite Bore -Control Current -Out "$env:TEMP/etgm-bore1068-current-r1" -NativeBoreSource '<decompiled>/CerebralBoreProjectile.cs' -NativeUtilitySource '<decompiled>/BraveUtility.cs'`，加上述两个公共参数；预期16/0/0。
2. 同一入口 `-Suite Bore -Control Baseline`，独占目录 `etgm-bore1068-baseline-r1`；产品固定真实 `a25bc9bf`，预期指定7失败/9通过/0错误，runner正常退出。
3. 同一入口 `-Suite Homing -Out "$env:TEMP/etgm-bore1068-homing-r1"`，加上述公共参数；原10项候选回归。`NoHook`旧入口保留但本票不以它代替真基线，也不要求追加旧mutation全套。

均由 `pwsh -NoProfile -File` 启动。显式引用Framework System.dll/System.Core.dll、外部Harmony及原有依赖。原有finally先核绝对路径、祖先非重解析点、所有者与活跃进程消费者，只逐个删除本次登记源码/exe/依赖副本；新抽取源码全部纳入同一清单。保留compile.log/test.log/result.json及Bore spans，不递归删目录，不把原生源路径加入删除目标，不触碰local、正式插件或其他worktree。

三套生成物已清，原日志/result保留，Bore另保spans。三套均CS0649×2（模型visible/hittable未赋值），Bore额外CS0414×1（路径字段赋值未读）。无非预期失败；首次只读工具cwd拼写错误导致命令未启动，不算测试执行或负控。完整组合r1绑定13946362，focused输入产品相同；未重复NoHook或旧套件。
