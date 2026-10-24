# Boss 专属房测试夹具模板

每个 Boss 复制生成一份专属目录，并以同一个名称登记 Issue、配置、观察器、日志和回执。

- 目录：`tests/fixtures/boss-presentation-<boss>-room/`
- `test_id` / 实例选择器：`boss-presentation-<boss>-room`
- 专属观察器：`RealPlayBossPresentation<BossType>.cs`
- wrapper：`run.ps1`
- 回执：`boss-presentation-gorgun-room.json`、`boss-presentation-gorgun-room.trace.log`、`floor-progression.json`、`wrapper-result.json`

共享模板目录不是测试用例，不注册到原生实例。交通固定为 #84 的原生电梯直达目标 Boss 层，不打普通小怪；角色攻击逻辑和原生伤害不变。专属观察器只增加该 Boss 的真实表现证据，不另写角色战斗。

