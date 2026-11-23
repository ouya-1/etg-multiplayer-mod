# 客机隔离敌人原生房间登记（2026-11-22）

关联 #1382 / #6 / #343；基线 `origin/main` `588749ec`（compat335/wire255）。Wiki敌人实现地图把 `AIActor.ConfigureOnPlacement(RoomHandler)` 列为主体落地状态入口。

## 根因与修复

客户端 `AIActor.OnEnable` 前缀把本地生成敌人标记 `NativeEnemyQuarantine`、移屏并禁用AI，但原生对象放置配置在 `Instantiate` 返回后执行。`AIActor.ConfigureOnPlacement` 随后仍调用 `RoomHandler.RegisterEnemy`。反编译 `AIActor.OnDisable` 为空；`RegisterEnemy` 会加入 `activeEnemies`、注册auto-aim并发出 `OnEnemyRegistered`。这使一个被本端冻结且不属于联网敌人的对象进入原生房间名单。

在 `RoomHandler.RegisterEnemy` 原生边界增加前缀：只有带 `NativeEnemyQuarantine` 的对象跳过 active/auto-aim/注册事件，保留 `EverHadEnemies` 历史位；其余对象照常执行。网络复制体在 `spawningDummy` 窗口激活，不走本地隔离分支，也不带此标记，因此仍进入房间列表。

## 验证

`tests/test_native_enemy_placement.ps1` 通过：20项检查、7个变异被拒。契约桩分别核隔离对象不进入active/auto-aim/注册事件列表但保留房间历史位，以及附带 `NetworkEnemyReplica` 但无隔离标记的复制体保持原生登记。独立静态复核沿实际创建时序确认标记归属与Harmony目标/参数正确；该桩不执行Unity。

完整产品编译：551源、63 PNG、18引用，0错误99警告，生成物已由构建入口清理。未启动游戏、未部署或发行。未用WINDOW，N/T不适用。

## 边界

源码证明隔离对象被错误纳入原生名单，不外推为本轮实机封门/增援结果。`AIActor.ConfigureOnPlacement` 的其余放置逻辑继续执行；本修复只排除 `RoomHandler.RegisterEnemy` 及其原生副作用。

## 2026-11-23 整合补修

PR1411整合原PR1384。独立复核发现原生BossLightHelper直接读取房间首个活动敌人，过滤后失去来源；实际网络复制体也不自动登记该列表。现客机Start等待同房当前楼层网络Boss并绑定已同步HealthHaver，按原参数运行原生灯光更新。死亡登记直接补绑并传递零血/零护甲终态，不调用伤害或游戏死亡入口。24项实际生产方法/完整原生灯光类离线通过，断开调用负控8项失败；VFX32/0、child21/0、最终553源0错101警。独立静核与执行通过。

当前进度：已勾 2/2（本轮 +0）。原勾选与失败保留；实机未验，未用WINDOW，未部署/发行。完整记录见[整合验证](evidence-enemy-integration-20261123/verification.md)。
