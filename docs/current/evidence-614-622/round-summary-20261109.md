# 2026-11-09 本轮汇总：#622 Bullet Past 与 #620 Marine Past

## 一、#622 进展（2/3 → 仍 2/3，但技术面全部打通）

### 已经成立的事实

w23/w24/w25/w26/w27 五个窗口里，**双端 `fourLines` 全部为真**
（`room` / `gather` / `introCardBar` / `kill` / `all`）：

```
A  fourLines {room: True, gather: True, introCardBar: True, kill: True, all: True}
B  fourLines {room: True, gather: True, introCardBar: True, kill: True, all: True}
```

w27 是最好的一轮：

```
runner PASS   failure ''
A  status NATIVE_OBSERVED_REVIEW_REQUIRED
A  BULLET-VERDICT gunonDeathFrames=1088 freeze=1 credits=1 settlement=1 timeScaleRestored=1
B  fourLines 全过 | INCOMPLETE(native-presentation-not-implemented)
客机 NullReferenceException = 0
```

完整段确实跑到了：Agunim 死 → 玩家掉进打穿的地板 → Gunon 出场 →
Gunon 死（`gunonDeathFrames=1088`）→ 冻结帧 → credits → 结算可见。

### 本轮修的九处

| commit | 类型 | 内容 |
| --- | --- | --- |
| `427c5248` | 判据 | 名片按 prefab 声明判（Agunim `SkipBossCard=1`）；删 `CreditsPanel.activeInHierarchy` 与「相机贴玩家」两个恒真假读数；`throne` 改读触发体回调是否已移除 |
| `427c5248` | 夹具 | post-kill hold 里走进破地板（`BossFixtureWalkIntoFloorPit`，`usingForcedInput`，不改 `fallingPrevented`、不传送） |
| `427c5248` | 夹具 | 坑位置反射读私有 `m_agunimFloorBasePosition`——不能从 `AgunimFloorChunk.transform` 推，`TriggerAgumimFloorBreak` 在解锁格子前就改了它（`:344`） |
| `271206af` | 判据 | Bullet 驱动补 `BulletObservation.status` 与 `BossFixtureObserverFinalized++` |
| `de3f9275` | 判据 | 死亡剪辑整词匹配 `die`/`death`（Gunon 的剪辑叫 `die`） |
| `252ce46e` | 判据 | 结算读持久 `settlementVisible`，不是瞬时 `victorySettlementRequested` |
| `47bab510` | **产品** | 加载期不应用 `PastSceneWire.Warp` 帧（NRE，四窗三次） |
| `74a21294` | 判据 | 收尾前给结局至多 90 秒有界等待（verdict 曾比 `settlement visible` 早 269 行） |
| `28a7fbf7` | 判据 | 客机 observer 找不到副本时读共享夹具的 `BossFixtureRoomClearedState` |

### 仍未成立

**B 端 `status`**。客机 observer 循环启动晚于副本寿命（它排在 420 秒 post-kill
hold 之后），`BULLET-OBSERVE agunim=- gunon=-`。`28a7fbf7` 已改客机分支去读
共享夹具的持久判据，w28 待跑。

注：B 端 `fourLines` 不受影响，五个窗口里都是全过。

### B 端 status 的三轮追查（w29 → w30 → w31）

| 窗口 | 客机 observer 状态 | 结论 |
| --- | --- | --- |
| w29 | armed 27 秒，但第一次心跳在 457 秒 | 430 秒全花在等一个不会再出现的副本上，600 秒窗跑不完，`BulletWriteVerdict` 从未执行 |
| w30 | 立刻启动（`e932290a` 之后），跑满 118 次心跳 | verdict 终于打印，但 `BULLET-VERDICT` 在 106983 行、`client fight observed ... roomCleared=1` 在 108100 行——observer 窗口仍先到期，读数全 0 |
| w31 | `28b3fb3b` 加 240 秒固定等待 | 仍相差 584 行；240 秒不够覆盖 420 秒 post-kill hold |
| w32 | `6e6dadcf` 改成等 `BossFixtureHealthZero`（窗口 = postKillHold + 120 秒） | verdict 落在 **627.25 秒**、正好是 600 秒窗到期；`BossFixtureHealthZero` 其实早在 258 秒就置位了——所以等待循环立刻通过，问题不在等待 |
| w33 | `76fe5055` 让客机按两个 guid 分别认人 | 待跑 |

**w32 查出的真正缺口**：客机 `gunonClips` 在全部 120 次心跳里都是空的。
根因是 `BossFixtureFindReplicaBoss()` **只认注册时的主 guid**（Agunim），
而主机确实把 Gunon 也放进了 `BOSS-SEND-SET`
（`id=3:bar=MainBar/dead=0/guid=39dca963…/boss=加农`）。
所以客机侧从来没有 Gunon 的 `AIActor`，`gunonDown` 永远为假。

`76fe5055` 的修法：客机分支直接遍历产品的 `enemyStates`，按两个 guid 分别认人；
`BossFixtureRoomClearedState` 置位时两具副本各自记退役；采样对两具分别做
（主机与客机现在共用同一段采样代码）。

### w33/w34：客机终于看到 Gunon，还差 credits

`76fe5055` 之后，客机第一次采到 Gunon：

```
w33  B  gunonDeathFrames=3406  gunonClips=[death_win,die]     ← 客机首次
     B  freeze=0 credits=0 settlement=0   status INCOMPLETE
w34  B  gunonDeathFrames=3418  gunonClips=[death_win,die]
     B  freeze=1 credits=0 settlement=1 timeScaleRestored=1   status INCOMPLETE
```

`37fe654b` 修掉「客机不采样 freeze/credits/settlement」之后，w34 读到了
`freeze=1 settlement=1`，只剩 `credits=0`。

**credits 是瞬时标志 + 时序错位**：`IsTimeTubing` 覆盖整个 credits 协程
（`decompiled/TimeTubeCreditsController.cs:94` 置真、`:329` 置假），但客机的
credits 序列在 settlement **之后**才开始——w34 实测 `bulletman_ending_party`
首次出现在 70362 行、`BULLET-VERDICT` 在 70615 行，只差 253 行。
而原来的结局等待循环用 `BulletTimeTubeSeen` 当前置条件，credits 还没开始就跳过，
自相矛盾。

`b42a06f3` 按角色分条件：主机等 `settlement` 即止（90 秒），
客机等 `settlement` 且 `credits`（240 秒）。

## w35：客机 status 首次转正

```
B  BULLET-VERDICT gunonDeathFrames=3398 gunonClips=[death_win,die]
   freeze=1 credits=1 settlement=1 timeScaleRestored=1
   status NATIVE_OBSERVED_REVIEW_REQUIRED
```

这是 #622 第一次两端都写出 `NATIVE_OBSERVED_REVIEW_REQUIRED`。

顺带查清一个混淆点：`observerFinalized=1` **不能**证明驱动跑完了。
共享夹具 `BossFixtureSamplePhase("teardown")` 在
`tests/RealPlayBossPresentationFixture.cs:2160` 直接设 `= 1`，
与驱动的 `BossFixtureObserverFinalized++` 是两个来源。

## 二、#620 进展（2/3 → 仍 2/3，但夹具从无到有）

### 新建的夹具

`tests/fixtures/boss-presentation-marine-past-room/`：

- `fixture.json` / `route.json` / `run.ps1`
- `RealPlayBossPresentationMarinePast.cs`（约 380 行驱动）
- `issue-registration.md`

### GUID 从资源直读

`docs/current/boss-asset-table-20261025.md` 的 #109 行长期标「UNVERIFIED（缺 guid）」：

```
BossFinalMarine  EnemyGuid = dc3cd41623d447aeba77c77c99598426
BossFinalRogue   EnemyGuid = b98b10fca77d469e80fb45f3c5badec5   （对照组，与现役 Pilot 夹具一致）
```

判据只认 `AIActor.EnemyGuid`（`EncounterTrackable.m_encounterGuid` 是图鉴编号，另一套体系）。

### prefab 直读

```
BossFinalMarine  HealthHaver: bossHealthBar=1  OnlyAllowSpecialBossDamage=0  maximumHealth=1150.0
                 GenericIntroDoer: SkipBossCard=0
```

`SkipBossCard=0` + `MainBar` ⇒ 标准名片流程，不需要 #622 那种特例；
`OnlyAllowSpecialBossDamage=0` ⇒ 普通枪即可，不需要反射路径。

### 仍未成立

**Marine 一次原生窗口都没跑过。** 编译通过（`errors=0 warnings=160`）不等于
它能在原生里跑通。第 3 项不勾。

## 三、本轮踩到并记录的方法论

1. **判据要读「这一具对象自己的声明」，不是场景名。** `BossFixturePastIsGunon()`
   按 `scene == "fs_bullet"` 判，而 `fs_bullet` 里有 Agunim 与 Gunon 两具 boss。
2. **恒真判据零证据量。** `CreditsPanel.activeInHierarchy`（DF GUI 常驻件）与
   「相机手动控制 + 贴玩家」都从 boss 未受伤的第一行起就是 1（w21 实测）。
3. **同一份资源在流程里会被改写。** `TriggerAgumimFloorBreak` 先改
   `AgunimFloorChunk.localPosition` 再解锁格子，所以坑位置必须读
   `m_agunimFloorBasePosition`（`Start` 里算好、之后不变）。
4. **瞬时标志不能当持久状态用。** `victorySettlementRequested` 会在采样间隔之间
   翻转又落下；`settlementVisible` 才是持久状态。
5. **收尾判据会抢跑结局。** w26 的 verdict 比 `settlement visible` 早 269 行。
6. **死的 boss 引用是 Unity 假 null。** Agunim 死后
   `HandlePostDeathExplosionCR` 会 `Object.Destroy(aiActor)`，所以名片期望必须
   在 intro 阶段（boss 还活着）latch 下来。
7. **产品缺陷要先算频率再决定改不改。** 客机 NRE 四窗三次、每次都让 runner 判
   FAIL，属于必须修；而它恰好落在「加载期调用了依赖 `PhysicsEngine.Instance`
   的原版方法」这个可解释的结构缺口上，不是加防护。
