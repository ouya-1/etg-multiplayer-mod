# boss-presentation/wallmonger

#91 [Boss表现] 墙魔 Wallmonger：移动房墙、死亡眼睛/油与镜头 的夹具数据目录。

- 驱动：tests/RealPlayBossPresentationWallmonger.cs（partial RealPlayProbe）
- 入口记录：tests/projectile-instances/boss-presentation-wallmonger.json（test_id boss-presentation/wallmonger-normal）
- wrapper：tests/test_wallmonger_native.ps1（-ValidateOnly / -CompileOnly / -LaunchGame / -Repeats / -Observation / -CameraView）
- 分析器：tests/analyze_wallmonger.py（--self-test 正负控；逐 case/逐 cycle 收据复算 + A/B 墙位置对齐）
- 收据 schema：receipt.schema.json；case 表：wallmonger-normal.case.json

## 身份

运行时条目名 DemonWall，GUID f3b04a067a65492f8b279130323b41f0（src/EtgMultiplayerDemonWallDeathSampler.cs:10）。
组件族：GenericIntroDoer + DemonWallIntroDoer + DemonWallController + DemonWallMovementBehavior +
DemonWallDeathController（deathEyes/deathOil）。运行时按组件族枚举 EnemyDatabase，不硬编码选择。

## 边界

- 只跑本机两端（A=authority, B=client）；Steam/异地四端由 #15 跟踪。
- 玩家血量只走 RequestFixtureHealth：上限 100、掉血不补（#314 唯一口径）；teardown 由 probe 的 InstanceRestoreFixtureHealth 负责。
- 行为器/伤害/碰撞/粒子/权限均保留；不使用减弹或隐藏特效。
- 移动限制的安装是显式调用控制器自己的 private RestrictMotion(true)（arena 玩家先于 Boss 入场，原生
  PlayerEnteredRoom 路径无法自触发），收据里固定发布 staging source；不冒充“按键走不过去”。
- 主臂用 -CameraView native：room 相机夹具会在 ManualControl=false 时接管镜头并遮住客机原生镜头行为。

## 产品缺口（本轮不改 src，只登记 file:line）

- UNCOVERED(product-gap:wallmonger-combat-camera) — src/EtgMultiplayerBosses.cs:542-560（只在入场 running 分支写镜头）；
  原生 decompiled/DemonWallController.cs:43-66,:224-237、decompiled/DemonWallMovementBehavior.cs:33-59
- UNCOVERED(product-gap:client-boss-intro-animation) — src/EtgMultiplayerBosses.cs:199-233,:588,:791
- UNCOVERED(product-gap:wallmonger-camera-release) — decompiled/DemonWallController.cs:68-87,:131-140（客机从不取锁）

## GPL

只参考本机反编译行为与本仓库既有 API 面，未复制 Dashboard 代码/二进制/资源。
