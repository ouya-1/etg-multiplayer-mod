# Boss 专属房测试夹具模板

每个 Boss 复制生成一份专属目录，并以同一个名称登记 Issue、配置、观察器、日志和回执。

- 目录：`tests/fixtures/boss-presentation-<boss>-room/`
- `test_id` / 实例选择器：`boss-presentation-<boss>-room`
- 专属观察器：`RealPlayBossPresentation<BossType>.cs`
- wrapper：`run.ps1`
- 回执：`boss-presentation-advanced-dragun-room.json`、`boss-presentation-advanced-dragun-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。

生成示例（替换实际 GUID 与原生房间名，不照抄另一 Boss 的结果）：

```powershell
& .\tests\fixtures\boss-presentation-template\new_fixture.ps1 -BossSlug meduzi -Issue 84 -BossGuid <32位GUID> -TargetFloor 2 -ExpectedRoomName MeduziRoom01 -BossType Meduzi
& .\tests\fixtures\boss-presentation-meduzi-room\run.ps1 -ProductPath <候选DLL> -Out .\build\<新窗口> -LaunchGame
```

`-ObserveOnly` 仅延长表现采样，不提供产品验收。登记文件必须同步发布到对应 Issue；模板目录和 Gorgun 示例均不是另一个 Boss 的观察结果。

## pinBossRoom 与 seed（#86）

- `pinBossRoom` **默认 false**。打开后，共享夹具在目标层生成窗口内每帧调用 `RealPlayBossRoomEntry.Arm`，目标层 ready 后 `Clear` 并 `AuditFloor`，校验生成房 `roomName`、`bossGuid` 与 `placed>0`；`armWrites<=0` 或审计未跑一律 `INVALID(fixture:pin-audit-failed)`，不允许“房间碰巧对”假绿。
- `pinBossRoom` 只改变选中哪间 Boss 房，不改变血量、弹幕、伤害或表现；gorgun 已验收夹具保持 false，不重跑、不改边界串。
- 目标层由原生 `GameManager.GetNextTileset` / `GetTargetLevelIndexFromSavedTileset` 链解析，不硬编码 1–4；解析不出才 `INVALID(fixture:pin-unsupported-floor)`。房间解析失败 `INVALID(fixture:pin-resolve-failed)`。
- `seed` 仅用于**复现/交叉核对**，不是选 Boss 的保证。已确认表只有 `floor 2 + 892748981 -> MeduziRoom01`；`pin=false` 时 seed 与 expectedRoom 不符**开窗前** `INVALID(fixture:seed-baseline-diverged)`；`pin=true` 时只记 `seedBaseline=matches|diverged|unknown`，不阻断，最终判据是 AuditFloor 收据。
- 生成示例：`new_fixture.ps1 ... -Seed 892748981 -PinBossRoom`；wrapper 会把 seed/pin 传给 runner。未确认 seed 的夹具不要写 `seed`（或写 0），不要为了让门变绿伪造 seed 表。

共享模板目录不是测试用例，不注册到原生实例。交通固定为 #84 的原生电梯直达目标 Boss 层，不打普通小怪；角色攻击逻辑和原生伤害不变。专属观察器只增加该 Boss 的真实表现证据，不另写角色战斗。

