## 原生 Boss 专属房测试夹具登记

- 关联 Issue：#119
- `test_id`：`boss-presentation-challenge-highpriest-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-challenge-highpriest-room/`
- 专属观察器：`RealPlayBossPresentationChallengeHighPriest.cs`
- 目标楼层：4；Boss GUID：`6c43fddfd401456c916089fdd1c99b1c`；原生房间名：`HighPriestRoom01`。
- 选择器：`boss-presentation-challenge-highpriest-room`；使用 #84 的原生电梯直达目标 Boss 层，不清普通小怪，集合进门后保留原角色攻击和原生伤害。
- wrapper：`tests/fixtures/boss-presentation-challenge-highpriest-room/run.ps1`
- 回执：`boss-presentation-challenge-highpriest-room.json`、`boss-presentation-challenge-highpriest-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。必须补 N1–N5 真实资源、开始、更新、停止/销毁及恢复证据，不得只凭原生清怪或 exit 0 验收。
- 将本文件内容发布到对应 Issue 的评论，保留精确 `test_id` 与目录；不能以仓库已有登记代替 Issue 登记。每 Boss 的专属目录只登记一次，后续证据追加到同一 Issue。
- 本轮生成器、命名、电梯和原攻击主体回归见 `tests/test_boss_presentation_fixture.ps1`；原生证据目录放在专属夹具 `evidence/`，不得复制其他 Boss 的观察结论。

### 本条目与 #89 的差别：场景输入

本条目复用 #89 的 Boss、房间与共享夹具，唯一的差别是**主机在观测起点打开挑战模式**：

```csharp
ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
```

这与原生 NPC 动作 `SetExoticPlayerFlag.OnEnter` 的 `SetChallengeModTrue` 分支是同一句
（`decompiled/HutongGames.PlayMaker.Actions/SetExoticPlayerFlag.cs:30`）。

**这不是产品行为**：产品 `src/` 里 `_ChallengeManager` 与 `CHALLENGE_MODE_ACTIVE` 零引用
（全仓 grep 为空），联机路径没有任何代码打开挑战模式；`ChallengeModeType` 只在恢复路径
被读写过三次（`src/EtgMultiplayerRecoveryState.cs:90/119/427`），那是把**存档里捕获过的值**
在本地回放写入。客机侧不执行这个输入。

### 判据边界

本条目只回答 `HighPriestChallengeModifier` 的三个副作用在客机上的可见结果：
Mergo 权重/冷却被改写、退出黑房时 `SpawnWave()` 生成 6 具蜡烛、销毁时清 Goop。
它不重跑 #89 的普通大祭司矩阵（头部/项链/Mergo 状态轨迹）。

`postKillHoldSeconds` 设为 40：客机必须活到主机清房的修饰器销毁之后。窗口
`chp-native-2/3/5` 实测，用固定帧数猜这段延迟会读到「还没清」的中间值，那是量具离场，
不是产品行为。详见 `docs/current/issue119-challenge-highpriest-20261106.md` 第三节。
