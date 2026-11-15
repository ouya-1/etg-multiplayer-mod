# InstantlyDamageAllProjectile 范围选敌窄修

refs #1115，当前集成基线00e8b51a；产品1c90b0c1整合ac9ad032，依赖PR1114的Chain产品。#1112 Chain fixture及其已冻结文件不改、不重跑；本差量不改版本、不增加slow协议、不添加全局 `ApplyActionToNearbyEnemies` hook。

## 原生依据

CodeGraph先定位到外部原生 `InstantlyDamageAllProjectile.Move` 唯一调用（`decompiled/InstantlyDamageAllProjectile.cs:39`），再以Assembly-CSharp的Cecil只读核对：

```text
absoluteRoom.ApplyActionToNearbyEnemies(
    base.transform.position.XY(), 100f, ProcessEnemy);
```

Move没有异常处理块，唯一目标方法调用的原生栈为 `room, position, radius, Action<AIActor,float>`。原生 `RoomHandler.ApplyActionToNearbyEnemies` 的循环为：`activeEnemies == null`直接返回；逐个Unity-truthy actor；`radius < 0f`直接命中，否则严格 `vector.sqrMagnitude < radius * radius`；命中时把 `vector.magnitude`作为第二参数传给lambda。产品helper保持这四项语义及原`ProcessEnemy`委托，不复制或替换ProcessEnemy本体。

Move后续白闪、镜头闪、环境VFX、Slow、Stun、DamagedEnemyVFX、其他Projectiles处理及 `DieInAir` 均未改。`ProcessEnemy`仍由原生完整执行，包含原`IsNormalEnemy`、`healthHaver`、`IsGone`、伤害来源、Slow、Stun与VFX判断。

## 产品连接

现有 `PlayerProjectileTargetsTranspiler` 增加一个按声明类型区分的 `InstantlyDamageAllProjectile` 分支：匹配唯一 `ApplyActionToNearbyEnemies(Vector2,float,Action<AIActor,float>)`，把原调用替换为：

```text
原栈 room, position, radius, action
追加 ldarg.0（实际 InstantlyDamageAllProjectile / Projectile）
调用 PlayerProjectileNearbyEnemyAction(room, position, radius, action, projectile)
```

原调用的labels和blocks移到追加前的 `ldarg.0`；其他IL指令保持。该分支不读取玩家房间、不写RoomHandler.activeEnemies、不修改全局房间注册。

`PlayerProjectileNearbyEnemyAction`只在现有本端判定全部成立时适配：插件存在、session started、是client、projectile.Owner为本端PrimaryPlayer。local client路径调用既有 `PlayerProjectileRoomTargets(room, All, projectile)`，复用当前floor、按位置解析房间的replica scratch list；逐项计算 `actor.CenterPosition - position`，保持原`radius < 0f || offset.sqrMagnitude < radius * radius`，命中时把 `offset.magnitude`传入原Action。radius为负时不会先用平方结果筛除，保持原无限范围合同。

其余路径直接调用原`room.ApplyActionToNearbyEnemies(position, radius, action)`：host、offline、非本端玩家Owner、非玩家Owner、无plugin均保留native activeEnemies与原房间语义。helper不添加空room、回调或异常防护；输入契约沿native调用流转。

## 资源与范围边界

已确认资源事实仅用于触发边界：481的charge.25为Camera路径；618只有strong 1.5的MegaFlash。普通/强charge的具体资源选择、闪光与slow属于资源及现有产品边界。本差量只修该Projectile的本地client范围候选来源，**不**声称同步slow、Camera/MegaFlash表现、实际Unity伤害、网络传输或像素结果。

原生`ApplyActionToNearbyEnemies`与完整`ProcessEnemy`未进入本次产品源码；未来fixture如需验证，应抽取实际Move/ProcessEnemy并以真实Harmony安装连接，不能用单独helper调用代替Move路径。本次只交付产品及这份来源边界说明，未编译、未测试、未调用API。
