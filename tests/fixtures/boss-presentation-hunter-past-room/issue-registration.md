## 原生 Boss 过去场景测试夹具登记

- 关联 Issue：#110（猎人过去 BossFinalGuide 与 Dr. Wolf）
- `test_id`：`boss-presentation-hunter-past-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-hunter-past-room/`
- 专属观察器：`RealPlayBossPresentationHunterPast.cs`
- 目标楼层：0（过去场景）；场景 `fs_guide`；
  Boss GUID：`8d441ad4e9924d91b6070d5b3438d066`（BossFinalGuide）；
  同伴 GUID：`ce2d2a0dced0444fb751b262ec6af08a`（Dr. Wolf）。
- 路线：`past-scene`，主机 `LoadCustomLevel("fs_guide")`，客机跟随产品层描述符。
- wrapper：`tests/fixtures/boss-presentation-hunter-past-room/run.ps1`
- 回执：`boss-presentation-hunter-past-room.json`、`boss-presentation-hunter-past-room.trace.log`、
  `A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。N1 原生前置博士/狗/陷阱与上下半身、N2/N3 博士 `buff` 和
  WolfBot `10000/4` → `1/8`、N4 根 `die`/子动画器关闭/白闪/退休、N5 Phantom 对白/
  玩家与狗动作/镜头/冻结/TimeTube credits/团队结算均需双端证据。
- 客机运行原生 `HandleBossKilled` 表现协程；其前三项持久化写入只能由主机产生。
  客机本地写 `KILLED_PAST` 或 `BOSSKILLED_GUIDE_PAST` 即失败。
- 夹具血量上限 100 是测试输入，不代表正常难度验收；不能伪造 intro、Buff、死亡或退场。
- 音频转 #334，本夹具不判音频。
- 本目录只登记一次，后续证据追加到同一 Issue。

## 运行参数与读数口径（2026-10-27 修订）

- 1P 必须是 Guide（wrapper 传 `DifferentCharacters`）。原生
  `GuidePastController.HandleDogGoingNuts()` 会在 `m_guide.companions[0]` 上直接解引用。
- 前置剧情完成判据是 `GuidePastController.m_hasTriggeredBoss`；`GenericIntroDoer.m_isRunning`
  在客机恒为 false（产品 `BossAssemblyIntroPrefix` 对客机直接跳过本地入场）。
- 结局观察窗口需覆盖原生 time-tube credits：`observationSeconds=480`、
  `postKillHoldSeconds=480`。胜利页只在 credits 结束后由
  `AmmonomiconController.OpenAmmonomicon(isDeath,isVictory)` 触发。
- 狗的读数按本端实际拥有者取：主机读 `player.companions[0]`，客机读同伴线 proxy，
  并在 N5 里报 `dogSource`/`dogProxyDistance`。
- phantom 可见性分四项报（active / sprite / spriteActive / renderer），不合并成一个布尔。
- Past 路线在观察结束后**两端各自**调用 `Application.Quit()`：多人胜利结算是终结性 UI，
  不返回游戏；只让一端退出时 runner 仍会判 `EARLY_EXIT_OR_INCOMPLETE`（`end5` 实测）。
  其它 Boss 夹具不受影响（只在 Past 路线分支内）。

- N3 的 `10000/4` → `1/8` 只在主机侧成立：客机副本没有 `behaviorSpeculator`，
  客机的 `probability=1.0 cooldown=8.0` 是未强化基线，不能当作主机强化未生效。
