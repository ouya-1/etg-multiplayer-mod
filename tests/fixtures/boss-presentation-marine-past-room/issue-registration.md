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

**两端读各自真正承载表现的对象。** 产品的分工是：客机**不跑**本地 Past 导演
（`RegisterPastSceneController` 在客机上 `StopAllCoroutines()` 并禁用全部 `TalkDoerLite`，
`src/EtgMultiplayerPastScene.cs:276-284`；`PastSceneClientDirectorPrefix` 只在
`pastSceneApplyingControl` 为真时放行 `Update`/`OnBossKilled`，`:222-226`），
客机看到的传送门/演员/对白全部由 PAST-SCENE 通道的 view 与 `Dialogue` 帧呈现。
所以主机读控制器字段，客机读通道状态，两套读数落在同一组具名量上。

| 量 | 主机 | 客机 |
| --- | --- | --- |
| `portal` | `PastLabMarineController.TerrorPortal.activeInHierarchy`（`Engage()` `:74` 激活） | 通道 view 里存在 `/TerrorPortal/` 且 renderer 开着 |
| `fogN` / `fogRadius` | `DimensionFogController.radius`（`decompiled/DimensionFogController.cs:13`） | 同一字段，由 `ApplyPastSceneFrame` 的 `Fog` 分支按主机帧写入（`:1014-1025`） |
| `actorsMax` / `actorsHidden` | 四具 `LeftRedMarine`…`RightGreenMarine` 的 `activeInHierarchy` 计数（`:7-13`）；`HandleBossKilled()` `:270-273` 统一关闭 | 通道 view 里四具具名演员各自的 renderer 是否还开着（按**演员**计，不数 renderer——每具自带上阴影 sprite，数 renderer 会得 8） |
| `victoryTalk` | `VictoryTalkDoer.activeInHierarchy`（`:274` 激活、`:288` `Interact`） | 通道 `Dialogue` 帧写入的 `pastSceneShownTexts` 里，**boss 倒下之后**首次出现的文本（`:1304-1327`） |
| `freeze` / `credits` / `timeScaleRestored` | `Pixelator.saturation` / `TimeTubeCreditsController.IsTimeTubing` / `Time.timeScale` | 同（两端都采，对应 `:279-297`） |
| `settlement` | 产品 `settlementVisible`（`victorySettlementRequested`/`settlementPending` 只作补充） | 同 |

`actorsMax=4` 在客机上是**通道里四具演员的 view 都可见**，不是本地控制器字段——
m1/m2 的 `actorsMax=0` 曾把「采样路径写死 `role == "A"`」误读成「客机没有对象」，
m3 的 `MARINE-CONTROLLER` 探针才证明两端控制器字段完全相同。判据读数为 0 时
必须先分清是对象不存在、还是采样路径没走到。

## 不采用的量具

- `GameUIRoot.Instance.Manager.transform.Find("CreditsPanel")`：DF GUI 常驻件，
  `activeInHierarchy` 恒真。w21（#622）实测它从 boss 未受伤的第一行起就是 1，
  是零证据量的假读数，已从两个驱动里删除。
- 任何把「相机手动控制 + 贴玩家」当作过场证据的判据：原生 boss 入场/击杀镜头
  本来就满足它，同样恒真。
- **`TerrorPortal.transform.localScale.x`**：m1–m4 四窗实测恒为 `1.0`。
  `HandlePortal()`（`decompiled/PastLabMarineController.cs:78-88`）只改材质
  `_LocalTime` 并推进 `ela2`，**不动缩放**，所以那个「`radiusMin`」读数不携带信息。
  雾半径改读真正的 `DimensionFogController.radius`。
- **客机的本地 `PastLabMarineController` 字段**：`TerrorPortal.activeInHierarchy`、
  四具演员的 `activeInHierarchy`、`VictoryTalkDoer.activeInHierarchy` 在客机上
  永远是假——`StopAllCoroutines()` 停掉了 `HandlePortal()`/`HandleBossKilled()`，
  没有任何东西会去激活它们。拿它们要求客机等于要求一个产品明确不做的事。
- **客机 `pastSceneShownTexts` 的「非空」**：`PastLabMarineController.Engage()`（`:63`）
  的入场对白 `#PRIMERDYNE_MARINE_ENTRY_01` 走同一条 `Dialogue` 通道，从入场起表就非空。
  只认 boss 倒下之后**首次出现**的文本，才对应 `HandleBossKilled()` 的胜利对白。

## 边界

- 夹具血量上限 100 是测试输入，不代表正常难度验收。
- 不伪造入场、死亡或退场；死亡由普通枪的弹丸碰撞产生。
- 对话推进复用原版 `BraveInput.MenuInteractPressed` 聚合点（`decompiled/BraveInput.cs:261`），
  这是原版对白循环本来就在等的键，不是伪造输入。
- 本目录只登记一次，后续证据追加到同一 Issue。
