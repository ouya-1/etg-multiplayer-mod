# Boss 专属房测试夹具模板

每个 Boss 复制生成一份专属目录，并以同一个名称登记 Issue、配置、观察器、日志和回执。

- 目录：`tests/fixtures/boss-presentation-<boss>-room/`
- `test_id` / 实例选择器：`boss-presentation-<boss>-room`
- 专属观察器：`RealPlayBossPresentation<BossType>.cs`
- wrapper：`run.ps1`
- 回执：`boss-presentation-bulletking-room.json`、`boss-presentation-bulletking-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。

生成示例（替换实际 GUID 与原生房间名，不照抄另一 Boss 的结果）：

```powershell
& .\tests\fixtures\boss-presentation-template\new_fixture.ps1 -BossSlug meduzi -Issue 84 -BossGuid <32位GUID> -TargetFloor 2 -ExpectedRoomName MeduziRoom01 -BossType Meduzi
& .\tests\fixtures\boss-presentation-meduzi-room\run.ps1 -ProductPath <候选DLL> -Out .\build\<新窗口> -LaunchGame
```

`-ObserveOnly` 仅延长表现采样，不提供产品验收。登记文件必须同步发布到对应 Issue；模板目录和 Gorgun 示例均不是另一个 Boss 的观察结果。

共享模板目录不是测试用例，不注册到原生实例。交通固定为 #84 的原生电梯直达目标 Boss 层，不打普通小怪；角色攻击逻辑和原生伤害不变。专属观察器只增加该 Boss 的真实表现证据，不另写角色战斗。

