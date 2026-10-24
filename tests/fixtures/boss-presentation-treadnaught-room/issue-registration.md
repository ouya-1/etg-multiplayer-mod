## 原生 Boss 专属房测试夹具登记

- 关联 Issue：#88
- `test_id`：`boss-presentation-treadnaught-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-treadnaught-room/`
- 专属观察器：`RealPlayBossPresentationTreadnaught.cs`
- 目标楼层：3；Boss GUID：`fa76c8cfdf1c4a88b55173666b4bc7fb`；原生房间名：`TankTreaderRoom`。
- 选择器：`boss-presentation-treadnaught-room`；使用 #84 的原生电梯直达目标 Boss 层，不清普通小怪，集合进门后保留原角色攻击和原生伤害。
- wrapper：`tests/fixtures/boss-presentation-treadnaught-room/run.ps1`
- 回执：`boss-presentation-treadnaught-room.json`、`boss-presentation-treadnaught-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。必须补 N1–N5 真实资源、开始、更新、停止/销毁及恢复证据，不得只凭原生清怪或 exit 0 验收。
- 将本文件内容发布到对应 Issue 的评论，保留精确 `test_id` 与目录；不能以仓库已有登记代替 Issue 登记。每 Boss 的专属目录只登记一次，后续证据追加到同一 Issue。
- 本轮生成器、命名、电梯和原攻击主体回归见 `tests/test_boss_presentation_fixture.ps1`；原生证据目录放在专属夹具 `evidence/`，不得复制其他 Boss 的观察结论。

