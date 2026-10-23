# boss-presentation/beholster

#82 [Boss表现待核] 枪弹魔眼 Beholster：六触手、眼睛、充能与停光束 的夹具数据目录。

- 驱动：tests/RealPlayBossPresentationBeholsterInstance.cs（从 9550f42 的未合入尝试移植并适配到当前 API）
- 入口记录：tests/projectile-instances/boss-presentation-beholster-normal.json（test_id boss-presentation/beholster-normal）
- wrapper：tests/test_boss_presentation_beholster_native.ps1（-ValidateOnly / -CompileOnly / -Mode / -Case / -Boss / -Repeats）
- 分析器：tests/analyze_beholster_presentation.py（--self-test 正负控；逐 case 收据）
- 收据 schema：receipt.schema.json；case 表：cases.json

边界：
- 只跑本机两端（A=authority, B=client）；Steam/异地四端由 #15 跟踪。
- 玩家血量上限 100、掉血不补，只走 RequestFixtureHealth；teardown 用 InstanceRestoreFixtureHealth。
- 行为器/伤害/碰撞/粒子/权限均保留；不使用减弹或隐藏特效。
- 产品缺口（本轮不改 src，T3）：
  - UNCOVERED(product-gap:client-boss-intro-animation) — src/EtgMultiplayerBosses.cs:199-233,:588,:791
  - UNCOVERED(product-gap:beholster-tentacle-children) — src/EtgMultiplayerBossChildren.cs:59-71,:166-241
  - UNCOVERED(product-gap:beholster-direct-postevent-audio) — decompiled/BeholsterController.cs:243,252,278,291
- GPL：只参考本机反编译行为与本仓库既有 API 面，未复制 Dashboard 代码/资源。
