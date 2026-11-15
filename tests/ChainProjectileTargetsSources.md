# Chain 查询夹具（#1112 / PR1114）

产品固定 `56845bc9d968eeca93987a51fd4b079abae8711a`，lead已整合为 `272b1e4c`，关联#1112 / PR1114。票面真基线统一为 `8a3a41f7f6317a4f28bbbdddc7c48d9a1c3f27ce`（兼容303），已含1090 Spawn修复、尚无Chain适配；与原draft基线960cc的目标产品文件差异为空。产品独核已接受；本夹具未编译、未执行，判据为预期而非结果，不调用API。未用WINDOW，无N/T。

## 可达性证据与测试边界

2026-11-15已独立只读UnityPy解析安装资源 `EtG_Data/StreamingAssets/Assets/{brave_resources_001,shared_auto_001,shared_auto_002}`，并核安装Assembly-CSharp.dll的Cecil IL。该证据是资源/源码审计，不是本runner执行结果：

| 390绑定 | 实际输入与原生可达性 |
|---|---|
| Gun | Mjolnir，rawVolley/alternateVolley为空，singleModule.shootStyle=3（Charged） |
| 普通projectiles[0] | Thunderstrike_Projectile，pathID `5930325806287996448`；不能据此声称短按直接发它 |
| charge0 | ChargeTime=0，Mjolnir_Uncharged_Projectile，pathID `8320687211812250088`；未带ChainBullets |
| charge1 | ChargeTime=1.5，Mjolnir_Charged_Projectile，pathID `-1080224101708581372`；启用InstantProjectileEffect，whiteflash=true，RoomDamageRadius=10，radialmodule=true |
| charge1径向模块 | UseCurrentGunProjectile=false，SpecifiedProjectile指向上述同一Thunderstrike；Min/Max=4/6、NumberWaves=1、SpiralWaves=false，原整数Range产生4或5发 |
| Thunderstrike | ChainBullets.enabled=true；GuaranteedNumberOfChains=1、ChanceToContinueChaining=0.25、BounceRandomlyOnNoTarget=false、EnemyDetectRadius=6；IsRadialBurstLimited=false、AdditionalBurstLimits为空 |

这些Projectile引用同属资源文件 `CAB-a8f24eb0ea0aa32d916e54aecc3fb639`；pathID仅标识已读到的资源引用，不作为runner身份断言。

原生 `Gun.ShootSingleProjectile → GetChargeProjectile → charge1`；`InstantProjectileEffectModifier.Start`在其协程下一帧调用`RadialModule.DoBurst`；`PlayerItemProjectileInterface.GetProjectile`按false返回SpecifiedProjectile，`RadialBurstInterface.ImmediateBurst → DoSingleProjectile`创建Thunderstrike并赋实际Player Owner/Shooter。Cecil已确认这些调用。短按charge0不走普通槽，结论限定强charge的径向子弹。主产品`af02058f`中的伤害转发不取消普通Projectile.OnHitEnemy；replica刚体按hittable可碰撞，ParentRoom则未通过ConfigureOnPlacement填充。

**本套不执行上述Gun/径向发射/实际资源加载/物理命中。** 夹具以390径向子弹的已确认参数为输入，验证从原生Chain Start订阅到选敌及链反应调用的局部机制，不把构造Projectile称作实际390发射。不包含InstantProjectileEffect的范围伤害、白闪、屏震或派生表现同步验收。

## 实际抽取与连接

独立入口 `test_chain_projectile_targets_temp.ps1` 只读共享 `PlayerProjectileTargetsTests.cs`；首次夹具交付未修改1090四个冻结文件。TEMP模型将AIActor声明改partial并替换Random类，使专用模型能提供ParentRoom属性、概率/圆内随机记录。两control使用同一模型，不向基线产品或原生算法注入修复。

2026-11-15 #1112 相邻夹具维护基于正常合入 `00e8b51a` 的产品：共享模型新增Homing/Bore/Spawn所需的空Chain安装依赖和命中房间模型；本入口定义 `PLAYER_PROJECTILE_TARGETS_CHAIN`，排除共享空Chain类、简化刚体及GetAbsoluteRoom扩展，继续只编译完整原生Chain抽取、本套刚体和原生查房方法，避免重复类或扩展。本套18项冻结逻辑、真基线、负控预期及既有独立完成结果不改、不重跑；本轮仅编辑依赖与runner编译条件，未编译、未测试、未调用API，未用WINDOW。不包含 `1c90b0c1` 的Instant产品。

2026-11-15 #1115 必要相邻维护：clean 树正常合入 `origin/main c7903dc5`，保留 `fc1b4fda` 条件依赖。共享模型补空 `InstantlyDamageAllProjectile.Move` 和调用即抛出的 `RoomHandler.ApplyActionToNearbyEnemies`，只服务新增installer/helper；已有 `Vector2.magnitude` 沿用。Chain18逻辑、原生抽取与真基线预期不动，runner只补边界声明；真实 #1115 范围夹具使用独立文件，不读取共享空壳。本轮未编译、未测试、未调用API，不将旧执行结果扩称本轮通过，未用WINDOW。

外部原生源仅生成至独占TEMP，不入Git：

- 完整`ChainBulletsModifier`类，包含真实五字段、Start、HandleHitEnemy、DoChain。
- `BraveUtility.GetClosestToPosition`全部三个完整重载，保原native循环及excluded/maxDistance实现。
- `Vector3Extensions.GetAbsoluteRoom(Vector2)`完整方法，TEMP装入扩展类；向下取整及Dungeon room数据由CLR模型提供。
- 完整`HomingModifier.cs`为实际installer依赖；Bore/Spawn的共享空方法只满足安装依赖，Chain套不执行其行为用例。

fixture先调用真实产品installer，Harmony实际patch抽取的DoChain。每个行为case通过原生Start订阅的`Projectile.OnHitEnemy`委托触发原生HandleHitEnemy与DoChain，**不直接调用helper或把callback改写成fixture实现**。null-parent case还先挂已有回调，核原生Delegate.Combine未吞旧订阅。碰撞引擎的委托调用时机由fixture显式驱动。

`PierceProjModifier`是纯字段模型，GetOrAddComponent是按类型保存组件的模型；penetration和penetratesBreakables由真实DoChain写入。`SendInDirection`是调用记录器，核真实DoChain选择的方向、调用次数、resetDistance=false及updateRotation默认true；不执行原生移动、刚体速度、MotionModule或Unity轨迹。概率与insideUnitCircle为确定输入和计数模型，不冒充随机分布验收。

IL case读取原方法，核唯一GetActiveEnemies替换后的`ldarg.1 / ldarg.2 / call`及原labels/blocks转移，所有非query指令保持。人工标签/异常块只用于直接transpiler结构断言，不输入Harmony执行；真实DoChain无异常处理块。行为case独立验证实际安装后的方法。

## 固定预期

候选预期 **18 PASS / 0 FAIL / 0 ERROR**；真8a3a41f7预期 **13 PASS / 5 FAIL / 0 ERROR**。runner逐字匹配以下五条：

| 基线失败case | 精确消息 |
|---|---|
| chain-il-query-proj-hit-stack | `Chain installer did not patch DoChain` |
| chain-null-parent-real-callback | `native DoChain dereferenced null ParentRoom before selecting replicas` |
| chain-hit-room-not-owner-or-shot | `Chain did not resolve the hit body room independently of ParentRoom owner and projectile` |
| chain-floor-room-replica-membership | `Chain did not choose a current-floor replica in the hit room` |
| chain-no-extra-target-filters | `Chain candidates acquired non-native targeting filters` |

null-parent基线是已明确的原native空引用路径。只在这一case捕获NullReferenceException，且要求异常栈顶是原ChainBulletsModifier.DoChain、ParentRoom确实null、先前订阅已调用一次、bounce计数和circle抽取各1、尚无穿透/SendInDirection，才转换为上述指定FAIL。其他来源/类型/阶段异常继续作为ERROR；不能把编译错、缺依赖或任意crash当产品反例。捕获规则两control相同，current命中此FAIL仍失败。

三个其他行为负控分别用可访问的旧room空列表或native干扰目标，使修前产生明确的选敌差异，不依赖额外crash。候选room来自hit.UnitCenter，刻意与Owner.CurrentRoom、Projectile位置及旧ParentRoom分开；不向native列表注册副本、不写ParentRoom。

其余13个对照实际执行：sprite优先/transform回落最近、平方radius原值比较、排除刚命中actor、原singleton excluded特例、保证次数后概率、无目标仍消耗保证次数、随机无目标、随机有目标覆盖方向且只增一次穿透、host原ParentRoom、foreign原ParentRoom、无plugin/会话关闭/非玩家/null owner原查询、无AI原合同、空列表无转向。需要比较同一原生算法的对照将同一候选放入native与replica列表，不让基线仅靠空列表通过。

距离case明确用6对应平方5可选、平方6.25不可选（虽线性距离2.5小于6），另用4对应平方4验证等号包含；不平方传入radius。excluded保留原实现的`excluded.Length >= sources.Count`特例：只有hit一个候选时原生仍选它，夹具锁定该合同，不借本修复纠正原游戏逻辑。概率用首次保证不抽value，其后0.24通过、0.25及0.9拒绝，拒绝不消耗circle、不增bounce或penetration。无目标随机false仍抽circle但不转向，random=true按原顺序先增穿透。

## 执行参数及清理（仅输入，尚未运行）

在PS7 `pwsh -NoProfile` 会话中，从候选树执行；这不是要求实施者运行：

```powershell
$game = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
$parameters = @{
    NativeDirectory = "$game/multiplayer_mod/decompiled"
    CoreDirectory = "$game/BepInEx/core"
}
& ./tests/test_chain_projectile_targets_temp.ps1 @parameters -Control Current -Out "$env:TEMP/etgm-chain1112-current-r1"
& ./tests/test_chain_projectile_targets_temp.ps1 @parameters -Control Baseline -Out "$env:TEMP/etgm-chain1112-baseline-r1"
```

本票负控使用默认8a3a41f7，也可显式传同一 `-Baseline '8a3a41f7f6317a4f28bbbdddc7c48d9a1c3f27ce'`，不用移除任意hook的变异代替它。源文件取current工作树或`git show`完整产品；Mod仅静读唯一installer调用，fixture实际执行所选版本installer。无需修改product/version，不重跑已结束Homing/Bore/Spawn。

Roslyn只做抽取，ParserDirectory默认PS7目录；Framework64 csc C#5显式引用System/System.Core/0Harmony，复制原Cecil/RuntimeDetour/Utils依赖。总数、全case名、summary、退出码、0ERROR及精确失败消息都须满足，正/负控test退出预期0/1，runner满足判据及清理后正常退出。

Out必须为绝对路径且是尚不存在的TEMP直属子目录。所有生成源/exe/依赖副本登记ownedPaths，finally核绝对目标、祖先重解析点、目录/文件所有者和活跃进程消费者，再逐文件删；无递归删除。保留compile.log/test.log/spans.json/result.json，后者记录明确outputDirectory和真基线。外部原生源、冻结fixture、正式游戏、local与其他worktree均不进入删除目标。本次仅交付夹具源码，无运行生成物、无清理执行，旧结果不改写。
