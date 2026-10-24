## 原生 Boss 专属房测试夹具登记

- 关联 Issue：#84
- `test_id`：`boss-presentation-gorgun-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-gorgun-room/`
- 专属观察器：`RealPlayBossPresentationGorgun.cs`
- 目标楼层：2；Boss GUID：`c367f00240a64d5d9f3c26484dc35833`；原生房间名：`MeduziRoom01`。
- 选择器：`boss-presentation-gorgun-room`；使用 #84 的原生电梯直达目标 Boss 层，不清普通小怪，集合进门后保留原角色攻击和原生伤害。
- wrapper：`tests/fixtures/boss-presentation-gorgun-room/run.ps1`
- 回执：`boss-presentation-gorgun-room.json`、`boss-presentation-gorgun-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。必须补 N1–N5 真实资源、开始、更新、停止/销毁及恢复证据，不得只凭原生清怪或 exit 0 验收。
- 2026-10-25 原生交通证据：`evidence/native-template-01/`；A/B 原生电梯到二层、相同 `dungeonSha=268572BE`、`MeduziRoom01`、集合进门、Intro/卡片/血条和原角色 `Mask_Gun` 伤害链成立。宿主 `healthZeroSource=health`，客机 `death-remove`；不是直接伤害或另一套攻击。
- 该证据只证明交通/原战斗，不证明任何 Boss 的 N1–N5 表现。最终默认观察器仍 `INCOMPLETE`，产品验收与 Issue 关闭资格均为 false。
- 离线命名/电梯/攻击不变性回归 27/27：`evidence/template-regression.json`。最终编译：`evidence/compile-final/`（`COMPILE_OK_NOT_LAUNCHED`，不是新原生验收）。
- 本轮临时输出清理：`evidence/cleanup.json`；未清理正式插件、活动候选或其他任务产物，local 清理另行审查。

