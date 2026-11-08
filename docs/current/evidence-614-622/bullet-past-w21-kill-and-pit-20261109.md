# #622 Bullet Past：line4Kill 成立、line3 判据修正、坑位衔接缺口

## w21 的决定性读数（`build/native-622-bullet-w21`）

```
A  evidence line1Room=1 line2Gather=1 line3IntroCardBar=0 line4Kill=1 all=0
B  evidence line1Room=1 line2Gather=1 line3IntroCardBar=0 line4Kill=1 all=0
A  boss health zero frame=23809 gunShots=1 fightSeconds=48.5
FINAL hp=1.0 maxHp=3.0 reflectHits=137
```

**`line4Kill=1` 首次成立。** 上一轮记录的「`line4Kill` 在结构上不可能成立」已被
`0b95ae4f` 推翻：用原版 `PassiveReflectItem.ReflectBulletsInRange` 反弹 Agunim 自己的
弹丸，血量从 `hp=3.0` 依次掉到 `2.0`、`1.0`，最终 `frame=23809` 归零、`fightSeconds=48.5`。
这条路径不是伪造伤害——`ReflectBulletsInRange` 是 `Gun.cs:1661` 原版自用的公开静态 API，
`Projectile.ReflectProjectiles`（`:1928`）只改方向、不改 `damageTypes`，命中时
`ApplyDamage(..., coreDamageTypes, ...)`（`:2427`/`:2494`）原样传递。

## line3IntroCardBar=0 的根因：判据把 Gunon 的名片套到了 Agunim 上

两端都是 `intro seen=1 ... card=0 bar=1`。名片不出现**不是产品缺陷**：

| prefab | `GenericIntroDoer.SkipBossCard` |
| --- | --- |
| `BossFinalBullet_Agunim` | **1** |
| `BossFinalBullet_Gunon` | 0 |

`decompiled/GenericIntroDoer.cs:357-370`：`Phase.BossCard` 整块包在 `if (!SkipBossCard)` 里，
`SkipBossCard` 为真时既不调 `m_specificIntroDoer.OnBossCard()`，也不调
`TriggerBossPortraitCR`（`:882-886`）。**原版 Agunim 本来就没有出场名片。**

判据这里错了两次：

1. `BossFixturePastIsGunon()`（`tests/RealPlayBossPastFixture.cs:193-197`）按
   `scene == "fs_bullet"` 判断，而 `fs_bullet` 里有两具 boss（Agunim 在前、Gunon 在后），
   于是 `BossFixtureIntroLine()` 的「非 Gunon 豁免」永不命中。
2. 即使命中，豁免也只是「跳过名片」，没有回答「这一具 boss 本来该不该有名片」。

修正（本轮）：`BossFixtureIntroLine()` 改为读**实机这一具 boss 自己的 prefab 声明**
`GenericIntroDoer.SkipBossCard`（新增 `BossFixtureIntroCardExpected()`），
不再按场景猜。`IntroSeen` 与 `BarSeen` 仍是硬条件。

## 同名不同物的两个假读数（已删）

| 读数 | 原判据 | 为什么是假 |
| --- | --- | --- |
| `credits=1` | `GameUIRoot.Instance.Manager.transform.Find("CreditsPanel").activeInHierarchy` | `CreditsPanel` 是 DF GUI 常驻件，恒真。w21 从 boss 尚未受伤的第一行 heartbeat 起就是 1 |
| `throne=1` | 相机手动控制且贴玩家 | 原生 boss 入场/击杀镜头本就满足；同样从第一行起就是 1 |

`credits` 只保留 `TimeTubeCreditsController.IsTimeTubing`（原版自己维护的静态标志，
`:94` 置真 / `:329` 置假）。`throne` 改为读 `ThroneRoomDoorTrigger.OnEnterTrigger`
上 `EnteredThroneDoorTrigger` 委托是否已被移除——原版被踩到时唯一可观测的动作就是
把自己从回调链里 `Delegate.Remove`（`decompiled/BulletPastRoomController.cs:205-217`）；
`enabled` 不适用（它由 `HandleRoomBCleared` 在 `:218-221` 置真，是「房间清空」不是「踩到」）。

## 真实缺口：Agunim 死后玩家没有掉进坑，Gunon 段不衔接

w21 里 Agunim 在 `frame=23809` 死亡后：

```
agunim=0 gunon=1   gunonDeath=0   gunonClips=[idle_back]   (持续 440 秒)
```

Gunon 从头到尾没被触发。原因是原版的进入方式：

1. `TriggerAgumimFloorBreak()` 把 4×4 格的 `fallingPrevented` 置假
   （`decompiled/BulletPastRoomController.cs:340-353`）。
2. 玩家**自己走上破地板** → `PlayerController.PitRespawn` 检测
   `IsFallingIntoOtherRoom`（`:5935`）→ 传送到 ROOM_D → 调
   `CurrentRoom.OnTargetPitfallRoom()`（`:6020-6022`）→ `PitfallIntoGunonRoom()`
   → `DoGunonPitfall()`（`:155-182`）。

夹具的战斗循环与 post-kill hold 只做原地绕圈（`BossFixtureKillBoss`），
从不把玩家带到坑上。**这是夹具缺口，不是产品缺口**——产品的
`PastSceneWire.FloorBreak` 通道两侧都已实现：
主机 `PastSceneFloorBreakPostfix`（`src/EtgMultiplayerPastScene.cs:438-443`）→
客机 `TriggerAgumimFloorBreak` 应用（`:1033-1038`）。

本轮修法（`tests/RealPlayBossPresentationFixture.cs`）：post-kill hold 里
新增 `BossFixtureWalkIntoFloorPit`，只用 `usingForcedInput`/`forcedInput`
把玩家朝坑中心走（不改 `fallingPrevented`、不传送、不调 `PitRespawn`）；
掉不掉由原版自己判定。这是原版玩家的操作方式。

### 坑的位置不能从 `AgunimFloorChunk.transform` 推（w22 实测）

第一版按 `AgunimFloorChunk.transform.position + (2.5, 2.5)` 算坑中心，w22 走了整整
400 秒没掉下去。原因是 `TriggerAgumimFloorBreak()` 在解锁格子**之前**就把
`AgunimFloorChunk.transform.localPosition` 改成 `(9.75, 10.625, 12.375)`
（`decompiled/BulletPastRoomController.cs:344`），而真正被解锁的 4×4 格用的是
`m_agunimFloorBasePosition` —— 它在 `Start()` 里由**改写前**的
`AgunimFloorChunk.transform.position.IntXY() + (2,2)` 算好（`:120`），此后不变。

修正：用反射读私有字段 `m_agunimFloorBasePosition`（`BossFixtureAgunimFloorBase`），
以 `int.MinValue` 表示读取失败（调用方据此跳过，而不是拿 `(0,0)` 去走）。

### w23 实测：Gunon 段真的开始了

同一窗口里 `gunonClips` 从 w21 的 `[idle_back]` 变成 12 个：

```
attack_back_left, attack_front_right, gun_in, gun_in_back, gun_out, gun_out_back,
idle_back, idle_front_no_gun, intro_pre, pound, teleport_back, teleport_front
```

`intro_pre` / `gun_in` / `pound` / `teleport_*` 都是 Gunon 自己的战斗剪辑，
**说明玩家确实掉进了坑、`DoGunonPitfall` 与 Gunon 的入场都执行了**。
同时 `throne=0 freeze=0 credits=0 settlement=0` 现在是**真读数**（假阳性判据已删）。

## w23 最终结果：双端四条全过

```
A  evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
   done role=A stage=combat observerFinalized=1 teardown=ran problem=- elapsed=780.9
B  evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
   done role=B stage=combat-client observerFinalized=1 teardown=ran problem=- elapsed=768.2
```

`projectile-instance.json` 两端 `fourLines` 均为
`{room: True, gather: True, introCardBar: True, kill: True, all: True}`。

**这是 #622 第一次四条全过**，也是第一次跑完双 boss 全灭的完整段：

| 量 | 读数 | 来源 |
| --- | --- | --- |
| Agunim 血量归零 | `boss health zero frame=12702 fightSeconds=35.6` | 反射弹丸打回（`reflectHits` 递增） |
| Gunon 出场 | `gunonClips` 12 项含 `intro_pre`/`gun_in` | 玩家掉坑 → `DoGunonPitfall` |
| Gunon 死亡 | `gunonDeath=884 gunonGone=1` | 普通枪弹丸碰撞 |
| 收尾链 | `freeze=1 credits=1 settlement=1 timeScaleRestored=1` | 原版结局协程 |

`status` 仍是 `INCOMPLETE(native-presentation-not-implemented)` —— 那是驱动字段的
**默认值**，因为 Bullet 驱动从没写过 `BulletObservation.status` 与
`BossFixtureObserverFinalized++`（Pilot 等驱动都有）。这不影响 `fourLines`：
后者由共享 `BossFixtureChecks` 独立计算。已在 `271206af` 补上，待 w24 验证。

### w24 复现 + status 字段生效

第二次完整窗口四条再次全过，且 A 端 `status` 不再是默认值：

```
A  fourLines {room: True, gather: True, introCardBar: True, kill: True, all: True}
   status INCOMPLETE(bullet-past-native-observation)     ← 驱动自己写的
B  fourLines {room: True, gather: True, introCardBar: True, kill: True, all: True}
A  done role=A problem=- elapsed=638.5
B  BULLET-VERDICT gunonDeathFrames=784
```

判据未转正的原因是 `settlement=0`，而**产品日志明确显示结算发生过**：
`Normal victory entered custom multiplayer settlement`、`settlement visible ... frame=23703`。
见下面「结算判据的时序」。

## 本轮又修的两处判据

### 死亡剪辑名是 `die` 不是 `death`（`de3f9275`）

w24 的 `gunonClips` 里出现了 `die`，而计数器判的是 `Contains("death")`，
所以 `gunonDeath` 仍是 0。Gunon 的死亡剪辑就叫 `die`
（同一个坑在 Convict 上踩过）。改成整词匹配 `die`/`death`，
不用 `Contains("die")`——那会误命中 `idle`。

### 结算判据的时序（`252ce46e`）

w23 读到 `settlement=1`、w24 读到 0，但两次窗口的产品日志都有
`Normal victory entered custom multiplayer settlement`
（w23 `settlement visible frame=25931`、w24 `frame=23703`）。
`victorySettlementRequested` / `settlementPending` 是**瞬时请求标志**，
会在 observer 采样间隔之间翻转又落下。

改读产品的持久状态 `settlementVisible`
（`src/EtgMultiplayerLifecycle.cs:414/454/1362` 三处置真），瞬时标志保留作补充。
Robot Past 驱动（`RealPlayBossPresentationRobotPast.cs:421`）已经在这么读。

## w25：A 端 status 转正，双端四条第三次全过

```
A  status NATIVE_OBSERVED_REVIEW_REQUIRED
   BULLET-VERDICT gunonDeathFrames=1040 freeze=1 credits=1 settlement=1 timeScaleRestored=1
   gunonClips 含 die 与 death_win
B  fourLines 全过
runner status=FAIL failure=RUNTIME_EXCEPTION B
```

两处修复都生效：`die` 被计入（`gunonDeathFrames=1040`），`settlementVisible`
让判据读到结算（`settlement=1`），A 端 `status` 从默认值变成
`NATIVE_OBSERVED_REVIEW_REQUIRED`。

窗口仍判 FAIL 的唯一原因是客机那 1 次 NRE。

## 客机加载期 Warp 的 NRE（`47bab510` 已修）

四个窗口的次数：w21 = 1、w23 = 1、w24 = 0、w25 = 1。**三次/四窗**，
且每次都让 runner 判 `RUNTIME_EXCEPTION B` —— 这不是「几乎不会发生的边界」，
是每次窗口约 75% 概率挡住验收。

结构原因（`decompiled/`）：

| 方法 | 对 `PhysicsEngine.Instance` 的处理 |
| --- | --- |
| `Initialize()` `:599-626` | `if (PhysicsEngine.Instance != null)` |
| `ForceRegenerate()` `:553-568` | 无条件 `PhysicsEngine.Instance.Register(this)` |
| `Reinitialize()` `:627-643` | 无条件 `PhysicsEngine.Instance.Register(this)` |

世界未就绪（客机正在 `Unloading ... Assets` 重建玩家）时 `m_instance` 为空，
`Reinitialize()` 抛 NRE，整条接收栈被中断。

产品侧修法：`ApplyPastSceneFrame` 的 `Warp` 分支加 `GameManager.Instance.IsLoadingLevel`
门。这与同文件 `TickPastScene:543` 对整条 tick 的处理一致。

**丢帧而不是排队**：Warp 帧记录的是主机玩家当时的位置，客机此时正在加载自己的
Past 场景、玩家由场景自己的 `Start` 放置；事后补一个旧坐标会把人拽回错误的地方。

`FloorBreak` 不加门：它只改 `Dungeon.data[...].fallingPrevented`，加载期执行安全。

离线回归：`PastSceneWireTests PASS 260`、`PastSceneVisualTests PASS 30`，
`build_and_run.ps1 -BuildOnly` → `BUILD-OK NOT-DEPLOYED`。

w26 正在验证这个修复。

### w26 前期读数：NRE 已消除

```
B  NullReferenceException 计数 = 0
   PAST-SCENE tx=0 rx=43547 sources=0 views=8 controls=0 pending=0
A  boss health zero frame=12876 fightSeconds=55.6
```

客机照常收完 43547 帧、`views=8`，没有再抛 NRE。
（完整判定等 w26 收尾。）

### w26 完整结果：runner 首次 PASS

```
runner PASS   failure ''
A  fourLines 全过 | INCOMPLETE(bullet-past-native-observation)
B  fourLines 全过 | INCOMPLETE(native-presentation-not-implemented)
客机 NullReferenceException = 0
```

与 w25（`FAIL / RUNTIME_EXCEPTION B`）对比，产品修复直接消除了 runner 失败。
A 端 status 未转正的原因是 `settlement=0` —— 见下。

## 结算被判据抢跑：verdict 比 `settlement visible` 早 269 行

w26 的行号对比：

```
42583  BULLET-VERDICT   settlement=0
42852  [Etg Multiplayer] settlement visible on ... frame=26060
```

`observationSeconds=600` 到点时 observer 就写 verdict，而结局链还差约 20 秒。
w23/w24 读到 `settlement=1` 只是时序刚好。

修法（`74a21294`）：主观察循环之后、写 verdict 之前，加至多 90 秒的等待，
条件是 credits 已开始且 boss 已下场；不满足立刻返回。

### w27：A 端 status 转正、runner PASS、NRE 0

```
runner PASS   failure ''
A  fourLines 全过 | NATIVE_OBSERVED_REVIEW_REQUIRED
B  fourLines 全过 | INCOMPLETE(native-presentation-not-implemented)
A  BULLET-VERDICT gunonDeathFrames=1088 freeze=1 credits=1 settlement=1
客机 NullReferenceException = 0
```

至此 #622 的第 3 项在 A 端全部成立：双 boss 全灭、结局链完整、结算可见、
runner 无异常。B 端 status 仍是默认值，原因见下。

## 客机 observer 启动晚于副本寿命（`28a7fbf7`）

客机 `BULLET-OBSERVE agunim=- gunon=-` 的根因不是分支逻辑写错，而是**启动时机**：
`ObserveBulletPresentation` 是并行协程，但客机主流程 `BossFixtureObserveClientFight`
先跑 420 秒 post-kill hold，observer 的循环真正拿到时间片时 boss 副本通常已经退役。

修法：客机分支找不到当前副本时，改读共享夹具的持久判据
`BossFixtureRoomClearedState` —— 那是 `BossFixtureObserveClientFight` 在
「见过副本又看着它消失」时置的（`tests/RealPlayBossPresentationFixture.cs:1941`）。

w28 正在验证。

### 客机 observer 启动时 boss 已退役（观察项，不影响 fourLines）

客机 `BULLET-OBSERVE agunim=- gunon=-`：`ObserveBulletPresentation` 在
`role != "A"` 分支里等 `boss` 非空，而客机走的是 `BossFixtureObserveClientFight`
（另一条协程，先跑 420 秒 post-kill hold），observer 循环启动时 boss 副本早已
`replica boss gone frame=26926`。所以客机的 N1/N2 读数会是空的。

`fourLines` 不受影响：它读 `BossFixtureHealthZero`/`BossFixtureRoomClearedState` 等
主流程字段，客机这四项在 w23 里都是 1。

## 判据修正：名片期望必须在 intro 阶段 latch

`BossFixtureIntroCardExpected()` 原本在收尾时才读 `BossFixturePastBoss` 取
`GenericIntroDoer.SkipBossCard`。但 Agunim 死后
`AgunimDeathController.HandlePostDeathExplosionCR` 会 `Object.Destroy(aiActor)`，
收尾时那个引用已是 Unity 假 null，函数退回「不知道 ⇒ 要求名片」的默认值，
等于没修。改为在 `BossFixtureIntroCardBar()` 开头（boss 必然还活着）求值一次并缓存。

## B 端 1 次 `RUNTIME_EXCEPTION`：加载期 Warp（未修，记录）

w21 B 端 780 秒窗口内 1 次：

```
NullReferenceException
  at SpeculativeRigidbody.Reinitialize ()
  at PlayerController.DMD<PlayerController..WarpToPoint>
  at EtgMultiplayerPlugin.ApplyPastSceneFrame (PastSceneWire/Frame)
  at EtgMultiplayerPlugin.HandlePastScene (byte[])
```

发生时机（同一段日志）：`FLOOR-WAIT role=client phase=hide ... reason=native-start`
→ `Unloading 4910 unused Assets` → 紧接着异常。即客机正在卸载旧场景、重建玩家时，
`HandlePastScene` 收到主机发来的 `Warp` 帧并立即执行。

结构原因：`SpeculativeRigidbody` 的 `ForceRegenerate()`（`:553-568`）与
`Reinitialize()`（`:627-643`）都**无条件**访问 `PhysicsEngine.Instance`，
而 `Initialize()`（`:599-626`）同一处有 `if (PhysicsEngine.Instance != null)`。
世界未就绪时 `m_instance` 为空，前两者 NRE。

对比：`TickPastScene` 有 `if (manager.IsLoadingLevel) return;`（`src/EtgMultiplayerPastScene.cs:543`），
而 `HandlePastScene`（`:910-918`）没有任何加载期门，收包即 `ApplyPastSceneFrame`。
`View`/`Player`/`Mesh`/`Particles` 帧都只是缓存到 Tick 才应用，**只有 `Warp` 与 `FloorBreak` 立即执行**。

**本轮未修。** 三个窗口的实测次数：w21 = 1、w23 = 1、w24 = **0**。后果：客机仍正常收尾
（`done role=B ... problem=- elapsed=781.0`），被中断的只是该包内后续处理。
按项目规则，为「几乎不会发生的边界」新增防护需先说明概率并取得用户确认，
不能凭「理论上更稳」自行加 guard。

## 边界

以上是静态资源读数 + 窗口读数，不含像素级验收。第 3 项仍未勾：
Gunon 衔接与王座房段需要 w22 窗口（本轮已按上述修法重跑）验证。
