## 原生 Boss 过去场景测试夹具登记

- 关联 Issue：#111（罪犯过去 BossFinalConvict / ConvictPastController 驾车结局）
- `test_id`：`boss-presentation-convict-past-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-convict-past-room/`
- 专属观察器：`RealPlayBossPresentationConvictPast.cs`
- 目标楼层：0（过去场景）；场景 `fs_convict`；
  Boss GUID：`8b913eea3d174184be1af362d441910d`（BossFinalConvict）。
- 路线：`past-scene`，主机 `LoadCustomLevel("fs_convict")`，客机跟随产品层描述符。
- 单 Boss：`multiActor=false`。Hegemony 增援是 PlayMaker `BecomeHostile` 生成的场景 NPC，
  不是第二个 Boss prefab，也没有第二具 Boss `HealthHaver`。
- wrapper：`tests/fixtures/boss-presentation-convict-past-room/run.ps1`
- 回执：`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。N1 前置剧情与增援、N2 增援索降 `rappel`、N4 根 `death` 与退休、
  N5 Baldo `die`/GoToCarPanel/上车/尾气/车灯/车右移/冻结/credits/团队结算均需双端证据。
- 客机运行原生 `ConvictPastController.HandleBossKilled` 表现协程；其前三项持久化写入
  （`KILLED_PAST`、`BOSSKILLED_CONVICT_PAST`、`TIMES_KILLED_PAST`）只能由主机产生。
  客机本地写其中任何一项即失败。
- 音频转 #334，本夹具不判音频。
- 本目录只登记一次，后续证据追加到同一 Issue。

## 运行参数与读数口径

- 1P 必须是 Convict（wrapper 传 `DifferentCharacters`）。过去开场是 Convict 自己的场景对白
  （`InitialTalkDoer` → `BaldoTalkDoer` → `HmonSoldiers[0]` → `BaldoBossTalkDoer`），
  夹具只注入 `InteractAction` 的推进输入，不设置 `IsTalking`、不驱动 FSM。
- 前置剧情完成判据是 `ConvictPastController.m_hasStartedBossSequence`（`:37`，`HandleBossStart`
  `:253-257` 写入）。`GenericIntroDoer.m_isRunning` 在客机恒为 false
  （产品 `BossAssemblyIntroPrefix` 对客机直接跳过本地入场），不能用作双端判据。
- 结局观察窗口需覆盖原生 time-tube credits：`observationSeconds=600`、
  `postKillHoldSeconds=600`。胜利页只在 credits 结束后由
  `AmmonomiconController.OpenAmmonomicon(isDeath,isVictory)` 触发。
- N3 显式记为不适用：`BossFinalConvict*` 八个文件里没有入场/阶段控制器，
  攻击是四个独立 `BasicAttackBehavior`，不存在作者级阶段机。这不是"未观测"。
- Past 路线在观察结束后**两端各自**调用 `Application.Quit()`：多人胜利结算是终结性 UI，
  不返回游戏；只让一端退出时 runner 仍会判 `EARLY_EXIT_OR_INCOMPLETE`。
- 车/车灯/尾气是**场景对象**，不在 Boss 根子精灵通道里：读数直接取
  `ConvictPastController.Car` / `CarHeadlightsRenderer` / `Car.GetComponentsInChildren<ParticleSystem>(true)`。
