## 原生 Boss 过去场景测试夹具登记

- 关联 Issue：#620（陆战队员过去 BossFinalMarine）
- `test_id`：`boss-presentation-marine-past-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-marine-past-room/`
- 专属观察器：`RealPlayBossPresentationMarinePast.cs`
- 目标楼层：0（过去场景）；场景 `fs_soldier`；
  Boss GUID：`dc3cd41623d447aeba77c77c99598426`（BossFinalMarine）。
- 路线：`past-scene`，主机 `LoadCustomLevel("fs_soldier")`，客机跟随产品层描述符。
- wrapper：`tests/fixtures/boss-presentation-marine-past-room/run.ps1`
- 回执：`boss-presentation-marine-past-room.json`、`boss-presentation-marine-past-room.trace.log`、
  `A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`。
- 默认 INCOMPLETE。

## GUID 来源

`docs/current/boss-asset-table-20261025.md` 的 #109 行长期标「UNVERIFIED（缺 guid）」。
本轮用与 `tools/inspect_bullet_past_boss_guids.py` 同一手法直读 `enemies_base_001`：

```
BossFinalMarine  EnemyGuid = dc3cd41623d447aeba77c77c99598426
BossFinalRogue   EnemyGuid = b98b10fca77d469e80fb45f3c5badec5   （对照组，与现役 Pilot 夹具一致）
```

**判据只认 `AIActor.EnemyGuid`。** `EncounterTrackable.m_encounterGuid` 是图鉴编号，
是另一套体系，混用会被夹具守卫 `INVALID(fixture:past-boss-not-found)` 当场证伪
（#622 初版踩过）。

## prefab 直读读数（UnityPy，只读）

```
BossFinalMarine  HealthHaver: bossHealthBar=1  OnlyAllowSpecialBossDamage=0  maximumHealth=1150.0
                 GenericIntroDoer: SkipBossCard=0
```

`bossHealthBar=1` 是 `MainBar`，所以 `BossFixtureCardVisible()` 的
`bossController` 分支命中，不需要 #622 里那种 VerticalBar 特例。
`OnlyAllowSpecialBossDamage=0` 意味着**普通枪就能打**，不需要
`PassiveReflectItem` 那套反射路径。

## 观察项（对应 #620 子范围）

| 量 | 来源 | 说明 |
| --- | --- | --- |
| `portal` / `radiusMin` | `PastLabMarineController.TerrorPortal` | 传送门 `Engage()` 在 `:74` `SetActive(true)`，`HandlePortal()`（`:78-88`）逐帧推进；读 `localScale.x` 的最小值 |
| `actorsMax` / `actorsHidden` | `LeftRedMarine` / `LeftGreenMarine` / `RightRedMarine` / `RightGreenMarine` | 实验室四具演员（`:7-13`）；`HandleBossKilled()` 在 `:270-273` 统一关闭 |
| `victoryTalk` | `VictoryTalkDoer` | `:274` 激活、`:288` `Interact`，是收尾对白唯一的真实量具 |
| `freeze` / `credits` / `timeScaleRestored` | `Pixelator.saturation` / `TimeTubeCreditsController.IsTimeTubing` / `Time.timeScale` | 对应 `:279-297` 的冻结帧与时间管 credits |
| `settlement` | 产品 `victorySettlementRequested` / `settlementPending` | 只读产品字段，不从画面猜 |

## 不采用的量具

- `GameUIRoot.Instance.Manager.transform.Find("CreditsPanel")`：DF GUI 常驻件，
  `activeInHierarchy` 恒真。w21（#622）实测它从 boss 未受伤的第一行起就是 1，
  是零证据量的假读数，已从两个驱动里删除。
- 任何把「相机手动控制 + 贴玩家」当作过场证据的判据：原生 boss 入场/击杀镜头
  本来就满足它，同样恒真。

## 边界

- 夹具血量上限 100 是测试输入，不代表正常难度验收。
- 不伪造入场、死亡或退场；死亡由普通枪的弹丸碰撞产生。
- 对话推进复用原版 `BraveInput.MenuInteractPressed` 聚合点（`decompiled/BraveInput.cs:261`），
  这是原版对白循环本来就在等的键，不是伪造输入。
- 本目录只登记一次，后续证据追加到同一 Issue。
