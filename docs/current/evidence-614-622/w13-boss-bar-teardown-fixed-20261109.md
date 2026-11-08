# w13：血条收尾回归已修，且持续可见不被破坏（2026-11-09）

## 窗口

`build/native-621-robot-w13`，候选含 `dad3a8b5`（收尾补 `DisableBossHealth`）。
夹具 `boss-presentation-robot-past-room`。

## 客机 `BOSS-BAR` 四条

```
1  rebuild visible=0 active=0/0/0 reg=0 dereg=0 clear=0 skipNoFlag=0    havers=0 lit=0/0
2  rebuild visible=0 active=0/0/0 reg=0 dereg=0 clear=0 skipNoFlag=1    havers=0 lit=0/0
3  rebuild visible=1 active=0/0/0 reg=1 dereg=0 clear=0 skipNoFlag=3068 havers=1
           hp=1195.0/1200.0 nhp=1195.0/1200.0 alive=1                  lit=0/1
4  prune   visible=0 active=0/0/0 reg=1 dereg=1 clear=1 skipNoFlag=3068 havers=0 lit=22566/22566
```

## 三条判据同时成立

| 判据 | w12（修复前） | w13（`dad3a8b5` 后） |
|---|---|---|
| 注销执行 | `dereg=1` | `dereg=1` |
| 收尾执行 | `clear=0` | **`clear=1`** |
| 血条收起 | `active=1/0/0`（空条永久残留） | **`active=0/0/0`** |
| 战斗期持续可见 | `lit=19065/19065` | **`lit=22566/22566`** |

`lit` 严格相等且 `BossBarCountFrames` 的 `visible==0 且 IsActive` 分支会给分子 +1 ——
相等即证明该分支未执行，分子不含「无可见 boss 却亮着」的帧。
扣掉注册当帧（第 3 条 `lit=0/1`）：**22565 / 22566 帧血条亮着**，缺口仅为注册那一帧。
收尾修复**没有**牺牲战斗期可见性。

## 为什么这个回归必须修

`active=1` 残留时，`GameUIRoot.BossHealthBarVisible`（`decompiled/GameUIRoot.cs:230`）
= `bossController.IsActive || bossController2.IsActive || bossControllerSide.IsActive` 恒真 ⇒
- `AmmoPickup.cs:108/143`、`EmptyBottleItem.cs:471/510` 的拾取分支被跳过；
- `EncounterTrackable.cs:278`、`PassiveItem.cs:283`、`PlayerItem.cs:540` 的遭遇通知被抑制；
- `tankSprite.IsVisible` 永久为真（`GameUIBossHealthController.cs:276` 是唯一把它置 false 的地方，
  且只在 `DisableBossHealth` 内）。

## 静态核验

独立 Opus 静态核验结论 **CONFIRMED**，附两条限定（均已核实、不影响结论）：

1. `RegisterBossHealthHaver:212-214` 在重新注册到 index 0 时也会把 `m_barsActive[0]` 置 false
   并 `m_cachedPercentHealths[0]=1f` —— 所以新 boss 注册会自行修复卡住的血条；
   这让本修复在「同一场遭遇结束」时仍有独立意义（那正是 `EndBossState` 存在的场景）。
2. `EndBossState` 的 `DisableBossHealth` 受 `flag` 门控（`:983-986`：房间内还有别的存活 boss 就 return）
   且两次受 `HasHealthBar` 门控（`:978`/`:991`）。产品侧用的是同构条件 `visible.Count == 0`。

核验同时指出：「bar 仍在画」的精确含义是 `IsActive=true` 且 `tankSprite.IsVisible=true`，
`FillAmount` 已被推到 0 —— 即屏幕上留一条空槽。与 w12 观察一致。

## 窗口最终判定

```
result.json  status=PASS   failure=   launched=2
A  BOSS-FIXTURE done role=A stage=combat        problem=- elapsed=668.8 (teardown=ran)
B  BOSS-FIXTURE done role=B stage=combat-client problem=- elapsed=668.9 (teardown=ran)
A/B  line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
```

## 一个必须写清楚的缺口：客机 verdict 从未产出

`BOSS-FIXTURE evidence` 行里两端 `line*` 全 1，但 `status` 字段：

```
A  status=NATIVE_OBSERVED_REVIEW_REQUIRED
B  status=INCOMPLETE(native-presentation-not-implemented)
```

B 的那个值**不是**判据得出的结论，而是 `tests/RealPlayBossPresentationFixture.cs:42` 的
**字段默认值**——客机的 `RobotWriteVerdict()` 从未执行，所以 `PILOT-OBSERVE status=` 一条都没有：

| 窗口 | 客机 `PILOT-OBSERVE status` 条数 | 主机 |
|---|---|---|
| w11 | 0 | 2 |
| w12 | 0 | 2 |
| w13 | 0 | 2 |

**根因（夹具缺陷，非产品缺陷）**：observer（`ObserveRobotPresentation` /
`ObservePilotPresentation`）是独立协程，它的判据在循环结束后的 `RobotWriteVerdict()` 才发布；
而主流程跑完 `BossFixtureKillBoss` / `BossFixtureObserveClientFight` 后**立刻**
`BossFixtureSamplePhase("done")` 收尾。observer 时长上限 = 前置 420 秒等 boss +
`observationSeconds`(600) = 1020 秒，主流程只有 600 秒 ⇒ 客机 observer 被抢跑。
实测客机心跳只有 38（w12）/ 44（w13）条，主机 118 条。

**所以本窗口不能用 `status` 判客机表现。**客机侧成立的是 `line*` 全 1
（`BossFixtureObserveClientFight` 自己维护的判据：replica 出现、血量同步下降、复刻体退役）。

修法 `a87d1c2c`：收尾前给 observer 一个 120 秒窗口写完判据。w14 验证。

## 边界

- 血条名称、位置、多段血条的视觉细节不在本轮范围。
- `lit` 只在 `UpdateClientBossBars` 被调用时累加（有 boss 帧的期间），不是整个游戏时长。

