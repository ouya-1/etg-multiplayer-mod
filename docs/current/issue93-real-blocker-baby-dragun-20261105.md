# #93 的真实阻塞点：不是产品缺口，是夹具缺「幼龙」输入（2026-11-05）

关联 [#93](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/93)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、先纠正一处会误导人的旧记录

`docs/current/issue93-advanced-dragun-plan-20261024.md` 第 1 节列了三个
`UNCOVERED(product-gap:...)`：幼龙合体未接线、高级体子件未镜像、高级死亡秀未重放。

**这三条在 2026-10-25 的 `2cfef636` 里已经闭合了**（610 行，8 个文件）：

```
① EtgMultiplayerCompanions.cs  BabyDragunController.BecomeEnemy 前后缀 + 主机侧登记；
                                PlayerOrbital.OnDestroy 前缀（仅跳过 Owner==null 的复制体）
② EtgMultiplayerEnemyResources.cs  新增 etgm-dragun-advanced 与 etgm-orbital-item:<id> 身份
③ EtgMultiplayerBossChildren.cs    子件镜像与流式死亡资格扩到 AdvancedDraGunIntroDoer /
                                   AdvancedDraGunDeathController
④ EtgMultiplayerMod.cs             旧体静默退役标记（仅 2 行）
```

分析器同步改成了「反向断言」：

```python
REQUIRED_GAPS  = (GAP_INTRO,)                                   # 只剩入场回放
FORBIDDEN_GAPS = (GAP_BABY, GAP_CHILDREN, GAP_DEATH, GAP_ORBITAL_PROXY)
```

即**这四个缺口一旦重新出现，就判为产品回归**，不是「允许的缺口声明」。
预登记 `issue93-advanced-dragun-prereg.md:232` 也记了同一件事。

⇒ 谁再照 `plan-20261024` 读「#93 有三个产品缺口」，就会得出错误结论。
该文件应视为历史计划，当前口径看 prereg。

## 二、真正的阻塞点：夹具里没有幼龙

换体链是硬编码的一条路，没有旁路：

```
decompiled/DraGunController.cs:249-261   isAdvanced || !HasBeenEngaged || HasConvertedBaby → return
                                         否则每 1s 找一次 FindObjectOfType<BabyDragunController>()
                                         找到就 BecomeEnemy(this) 并置 HasConvertedBaby = true
decompiled/DraGunNearDeathBehavior.cs:117  if (m_dragun.MaybeConvertToGold())
decompiled/DraGunController.cs:407-415     MaybeConvertToGold() 只在 HasConvertedBaby 时启动协程
```

`HasConvertedBaby` **只有** `DraGunController.cs:260` 一处写 `true`，前提是场景里真有一个
`BabyDragunController`。也就是说：**场上没有幼龙 ⇒ 换体永不发生 ⇒ 高级体的一切表现无从判定。**

而幼龙的唯一原生来源是 **Gungeon Egg** 道具：

```
decompiled/GungeonEggItem.cs:17,19   BabyDragunItemId / BabyDragunPlaceable
decompiled/GungeonEggItem.cs:58      BabyDragunPlaceable.InstantiateObject(absoluteRoom, …)
```

`GungeonEggItem : PlayerItem`（主动道具），孵化另有 `TimeInFireToHatch = 4f` 的火焰条件。

## 三、已确认的现状

- 夹具 `boss-presentation-advanced-dragun-room` 跑的是**真实** `DraGunRoom01`
  （`mode: native-elevator-direct-boss-room`，`seed=0`，真实电梯路线），
  能打到普通枪龙——`issue93-route-hits-plain-dragun-20261105.md` 已实测确认
  打的是 `465da2bb…`（普通 DraGun），`advancedSeen=0`。
- 夹具的 `fixture.json` / `route.json` / 驱动里**没有任何**幼龙相关配置或代码。
- 仓库里**没有任何测试**碰过 `GungeonEgg` / `BabyDragunPlaceable` / `BabyDragunItemId`。

## 四、要推进 #93 需要什么（尚未开工）

**幼龙资产的真实位置已定位**（UnityPy 直读 `EtG_Data/StreamingAssets/Assets/`）：

| 资产 | 所在 bundle | 说明 |
|---|---|---|
| `GungeonEggItem`（GameObject） | `brave_resources_001` | 蛋道具本体 |
| `BabyDragunItem`（GameObject） | `brave_resources_001` | 孵化后的幼龙道具 |
| `BabyDragunFollower`（GameObject） | `brave_resources_001` | 跟随体 |
| `BabyDragunJail` | `shared_auto_002` | 牢笼（本票不需要） |

`GungeonEggItem` 组件上的实际字段值（UnityPy 读 typetree，不是猜的）：

```
BabyDragunItemId   = 735
BabyDragunPlaceable = pathId 3207280770047931395
TimeInFireToHatch  = 4.0
```

⇒ 幼龙道具就是 **item id 735**，夹具可直接
`PickupObjectDatabase.GetById(735)` 取到它，无需去解析蛋的火焰孵化逻辑。

夹具侧一次性能力，不改产品：

1. `PickupObjectDatabase.GetById(735)` 取幼龙道具（`BabyDragunItem`），
   用 `PlayerController.AcquirePassiveItemPrefabDirectly` 或原生 `PlayerItem` 拾取路径交到玩家手上；
   ——**不必**走蛋的火焰孵化（`TimeInFireToHatch = 4f`），那是另一条更长的路；
2. 若第 1 步的幼龙没有自动变成 `BabyDragunController` 场景实例（它可能需要
   `BabyDragunPlaceable.InstantiateObject(room, cell)` 才成体），
   则用蛋组件上那个 `BabyDragunPlaceable`（pathId 3207280770047931395）在真实房间里实例化；
3. 等 `BabyDragunController` 出现在场景里；
4. 再按既有流程击杀普通枪龙，观察 `MaybeConvertToGold → ConvertToGold` 换体。

> **一处必须记住的弯路**：本轮第一次扫「全部 bundle」时把路径写成了
> `StreamingAssets/` 根目录，而那里只有 `SaveIcon.png` 与 `version.txt`，
> 真正的 bundle 全在 `StreamingAssets/Assets/`（11 个文件 + `dungeons/` 子目录共 30 个）。
> 因此当时得出的「蛋不在任何 bundle 里」是**扫描路径错误造成的假结论**，
> 已在修正后推翻。写这类普查脚本时先 `ls` 确认目录结构，别按印象拼路径。

## 五、边界

- 本轮**没有改产品源码**，**没有跑原生窗口**，**没有改夹具**。
- 不据此声称「#93 产品已验收」——产品实现是合入了，但换体路径从未在原生窗口里发生过，
  高级体的入场/死亡表现一次都没观察到。
- 不据此声称「#93 不可做」——资产已定位，阻塞是夹具能力，不是产品能力或资源缺失。
- #93 票面 `0/2` 保持不变。

## 六、夹具改动与首次原生验证（2026-11-05 追加）

### 6.1 改动

`tests/fixtures/boss-presentation-advanced-dragun-room/RealPlayBossPresentationAdvancedDragun.cs`：

- 新增 `AdvBabyDragunItemId = 735`（取自真实 prefab 的 `GungeonEggItem.BabyDragunItemId`）；
- 新增 `AdvGrantBabyDragun(room)`，用 `PickupObjectDatabase.GetById(735).Pickup(PrimaryPlayer)` 交付；
- 在 `ObserveAdvancedDragunPresentation` 开头、**只在 A 端**调用
  （观察协程在 gather/入场之前启动，所以来得及；客机交付会多出一具自己的幼龙，破坏双端对照）。

编译：`COMPILE_ONLY_DIAGNOSTICS=errors=0 warnings=159`。

### 6.2 首次原生验证：`adv93-baby-20261105a`

```
ADVDRAGUN-BABY grant=ok id=735 prefab=BabyDragunItem type=PlayerOrbitalItem
ADVDRAGUN-HOST phase=fight advanced=0 convertedBaby=1
BP93-BABY: converted baby carries no AIActor; enemy replica not registered (itemId 735)
```

**两条成立**：幼龙交付成功；`convertedBaby=1` 证明原生
`BabyDragunController.BecomeEnemy` 真的被调用了。

**一条不成立**：`advanced=0`——换体没发生。原因不是换体失败，而是**枪龙没打到近死**
（窗口只采到 2 个 fight 采样点，`MaybeConvertToGold` 的触发条件从未到达）。
这是夹具时长/战斗推进问题，不是产品缺陷。

### 6.3 顺带暴露的一处真实产品缺陷

```
BP93-BABY: converted baby carries no AIActor; enemy replica not registered (itemId 735)
```

`RegisterConvertedBabyEnemy`（`src/EtgMultiplayerCompanions.cs:1022-1023`）先
`baby.GetComponent<AIActor>()`，再 `GetComponentInParent<AIActor>()`，两个都拿不到就返回。

**但原生 `BabyDragunController` 从来不创建 `AIActor`**——`decompiled/BabyDragunController.cs`
全文没有 `AIActor` 引用、也没有 `AddComponent`；它靠 `AIBulletBank` + `SpeculativeRigidbody`
独立作战。⇒ 那两行查找**永远为 null**，`companionBabyEnemiesRegistered` 永远是 0，
**幼龙合体后的敌人复制体从未被登记过一次**。

这不是补个空判断能修的：`enemyStates` / `ObserveEnemyShooter` / `BuildEnemyDefinition`
整条链都以 `AIActor` 为载体。要让幼龙被复制，得先回答「一具不是 `AIActor` 的敌人如何进入
`enemyStates`」——那是架构级问题，不是本次能做的小修。

**本轮不修它**，如实登记。


## 六点五、换体确实启动了：`minHp` 是铁证（2026-11-05 追加）

用户实机观察：「看到 500 血 boss 开始加载动画，客机客户端提前关闭或崩溃。」

为了定位 500 血卡死，在共享夹具的 `gun combat` 诊断行加了一个字段
`minHp=<HealthHaver.minimumHealth>`（单行内联，无新 helper）。

窗口 `adv93-minhp-20261105a` 读数：

```
host: hp 3817.8 -> ... -> 619.8 -> 500.0 后不再下降
host: vulnerable 1 -> 0
host: minHp 0.0 ... 190.38s 变为 1.0
host: state=Normal gone=0 bodyEnabled=1 bodyCollide=1（184s 仍然）
client: 180.06 BOSS-FIXTURE client replica boss gone frame=16938
client: 184.20 client fight observed bossGone=1 roomCleared=1 -> PASS real play
```

**`minHp` 由 0.0 变 1.0 是换体已启动的铁证**：
`decompiled/DraGunNearDeathBehavior.cs:117-121` 里
`minimumHealth = 1f` **只在** `if (m_dragun.MaybeConvertToGold())` 分支内写，
而 `MaybeConvertToGold` 只在 `HasConvertedBaby` 时返回 true。
同时 `ConvertToGold` 开头（`decompiled/DraGunController.cs:476`）设
`IsVulnerable = false`——与实测 `vulnerable` 由 1 变 0、血量停在 500 完全一致。

⇒ **用户的观察是对的**：500 血处正是换体开始。之前把 `advanced=0` 归因为
「枪龙没打到近死」是错的，实际是**换体已经起跑，但高级体没有出现**。

### 双端状态分叉（本轮新发现，未定性）

客机在 180.06s 报 `client replica boss gone`，而主机到 184s 仍是
`state=Normal gone=0`、枪龙还在场上。**两端对「boss 还在不在」的判断不一致。**

不过「主机枪龙还在场上」这句要打折：夹具读的是 `BossFixtureFindBoss(room)`,
而原生换体在 `decompiled/DraGunController.cs:505-512` 里是三步连做：

```csharp
AIActor advancedDraGun = AIActor.Spawn(AdvancedDraGunPrefab, ...);  // ① 建高级体
base.healthHaver.EndBossState(triggerKillCam: false);                // ② 收 boss 状态
UnityEngine.Object.Destroy(base.gameObject);                         // ③ 销毁普通体
```

②③ 都会让产品看见「这具 boss 没了」，而 ① 产生的是**另一具 `AIActor`、另一套身份**。
夹具在 184s 仍读到 `state=Normal gone=0`，说明它读到的那具身体**不是**已经
`Destroy` 的那具——很可能是换了 `FindBoss` 的命中对象，而不是「主机没换体」。
这一点本轮没有证实，按未定性记录。

**未核实**：客机是否在普通体移除前收到高级体的 enemy 定义。
产品侧 `AIActor.Spawn` 会触发 `OnEnable → EnemyEnableHook → OnEnemyEnabled` 登记，
但若移除包先到，客机会先给该 id 建墓碑。这个时序本轮没有测到。

本轮不判定归属（产品通道 or 夹具时序），只记录事实。

### 一处我自己的读数错误（记下来避免重犯）

我曾据 `B/player.log` 最后时间戳 91.5s 判断「客机提前停止」，**这是错的**：
客机 `realplay.log` 跑到 174.2s 并以 `PASS real play` 结束，
`player.log` 的 91.5s 只是该文件被截断，不是进程终态。
判进程终态看 `done.txt` / `realplay.log` 的 `done` 行，不看 `player.log` 尾部时间戳。


## 六点七、换体链首次完整观测到（2026-11-05，两处夹具缺陷已修）

上一节把 `client replica boss gone` 记成「双端状态分叉」。**那是夹具缺陷，不是产品问题。**
两处都已定位并修复：

### 缺陷 1：复制体查找只认普通体 guid

`BossFixtureFindReplicaBoss`（`tests/RealPlayBossPresentationFixture.cs`）
用 `actor.EnemyGuid == BossFixtureBossGuid` 过滤，而注册的只有普通体
`465da2bb086a4a88a803f79fe3a27677`。换体后场上那具是高级体
`05b8afe0b6cc4fffa9dc6036fa24c8ec`（UnityPy 直读 `enemies_base_001`），
⇒ 查找器永远找不到它，于是报 `boss gone`。

修法：改走已有的家族判定 `BossFixtureIsTargetGuid`（认 `bossGuids` 全集），
夹具注册补上高级体 guid。

### 缺陷 2：客机侧读错了对象

修完 guid 后客机仍报 `clientBodyOnFrames=0`。原因：夹具读的是**复制体自己的**
`replica.sprite.renderer`，而产品在 `src/EtgMultiplayerBossChildren.cs:641` 显式把
`part.source.renderer.enabled = false`，交给 0xAD 镜像件绘制（`:640`）。
⇒ 读对了才有鬼。改成读产品镜像表（`bossChildren[key].parts[*].sprite.renderer`）。

### 修完之后的实测（`adv93-mirror-20261105a`）

```
host   N1 normalBodySeen=1 convertedBaby=1 advancedClip=body_idle
host   N2 advancedSeen=1 oldBodyGone=1 crackChar=0.00 crackAmount=0.00
host   N3 advancedDeathPresent=1 advancedAlive=1 deathClip=MISSING deathView=0
host   N5 hostSeen=1
client N4 clientSeen=1 clientBodyOnFrames=355 clientChildrenParts=26
client N5 clientBodySeen=1
```

**换体链第一次跑通**：幼龙交付（id 735）→ 原生 `BecomeEnemy` →
`MaybeConvertToGold` → 普通体销毁（`oldBodyGone=1`）→ 高级体出现（`advancedSeen=1`）
→ **客机画着 26 个可见部件、身体可见 355 帧**。

### 仍然没有的（如实记录）

- `N3 deathClip=MISSING deathView=0 advancedAlive=1`——高级体本窗口没被打死，
  **死亡表现一次都没观测到**。
- `advancedIntroEnded=0`——高级体入场序列未走完。
- `crackChar=0.00 crackAmount=0.00`——金化裂纹材质未出现。
- 所以 #93 票面**仍然 0/2**：这三项才是票面要的验收内容。


## 六点八、`RegisterConvertedBabyEnemy` 是死分支——已用资产实读坐实（2026-11-05）

6.3 记过这条，当时只有「原生 `BabyDragunController` 不创建 `AIActor`」这一半证据。
本轮把另一半也读了：**整个 prefab 的父链上都没有 `AIActor`**。

UnityPy 直读 `EtG_Data/StreamingAssets/Assets/brave_resources_001`，逐级走父链：

```
BabyDragunFollower  (自身组件) AIBulletBank / BabyDragunController /
                               BehaviorSpeculator / PlayerOrbital / SpeculativeRigidbody
                    (父链)     <无父级，就是根>
BabyDragunItem      (自身组件) EncounterTrackable / PlayerOrbitalItem / tk2dSprite
```

`AIActor` 一个都没有。而 `RegisterConvertedBabyEnemy`
（`src/EtgMultiplayerCompanions.cs:1022-1023`）正是：

```csharp
AIActor actor = baby.GetComponent<AIActor>();
if (actor == null) actor = baby.GetComponentInParent<AIActor>();
if (actor == null) { …return; }
```

⇒ **这两行永远返回 null，该函数必然在第一个 `if` 处返回。**
`companionBabyEnemiesRegistered` 恒为 0，幼龙合体后的敌人复制体从未、也不会被登记。
这是**死分支**，不是偶发失败。

**为什么不本轮修**：修它要先回答「一具不是 `AIActor` 的敌人如何进入 `enemyStates`」。
`enemyStates` / `ObserveEnemyShooter` / `BuildEnemyDefinition` / 快照 / 死亡流
整条链都以 `AIActor` 为载体。给幼龙造一条并行身份通道是架构改动，不是补个判空。
按「严禁为理论上更稳私自膨胀代码」，本轮只登记事实，不动它。


## 六点九、高级体全生命周期跑通（2026-11-05，`adv93-final-20261105a`）

修完三处夹具缺陷后，第一次拿到**自洽的完整读数**：

```
host   N1 normalBodySeen=1 convertedBaby=1 advancedClip=body_idle samples=446
host   N2 advancedSeen=1 oldBodyGone=1 crackChar=0.00 crackAmount=0.00 advancedIntroEnded=0
host   N3 advancedDeathPresent=1 advancedAlive=0 deathClip=MISSING(field-absent) deathView=0
host   N4 advancedRetired=1
host   N5 hostSeen=1
client N4 clientSeen=1 clientBodyOnFrames=425 clientChildrenParts=26
client N5 clientBodySeen=1 clientRetired=1
```

**换体 → 在场 → 死亡 → 退役，两端都观测到了**（高级体 5199.6 血全程真实枪械伤害打到 0）。

### 本轮修掉的第三、第四处夹具缺陷

**③ 摘要与 teardown 赛跑，一行都不出。**
观察协程要等 `observationSeconds` 到期才调 `SummarizeAdvancedDragun()`，
但进程在 `postKillHold`(4s) 之后 teardown；把 `observationSeconds` 设成 900 时
协程永远等不到，设成 300 时进程又在 295s 结束——两次都是零摘要。
修法：接上 `BossFixtureObserverFinalize` 钩子，teardown 时必定产出一份（加
`AdvSummaryEmitted` 保证只输出一次）。

**④ `advancedAlive=1` 与 `advancedRetired=1` 自相矛盾。**
`SampleAdvancedHost` 在 `boss == null`（已销毁）时只置 `advancedRetired`，
`advancedAlive` 停在最后一次采样值 1。修法：已见过高级体时把它归零。

### 仍然没有的

- `deathClip=MISSING(field-absent)`：死亡瞬间的 animator 没被采到——
  GameObject 销毁快于 0.5s 采样间隔，`deathClip` 只在该帧 `!Alive` 且 animator
  可读时记录，两者同时成立的时间窗太窄。
- `deathView=0`：高级体自己的死亡视图未观测到。
- `advancedIntroEnded=0`：入场序列完成标记未置位。
- 摘要采样点的 `crackChar/crackAmount` 是 0.00，但 fight 期实测到过
  **crack=0.45 峰值**（见 `evidence-93/advanced-killed-20261105.json`），
  不是常驻 0——那条读数没有被摘要采样点捕捉。

⇒ **#93 票面仍 0/2**：票面要的「金化换体」与「独立死亡」两项，
换体已证明、死亡表现仍缺 `deathClip`/`deathView` 这两条硬证据。

## 七、当前状态

- #93 票面 `0/2` 不变。高级体的入场/死亡表现至今**一次都没观察到**。
- 换体链已推进到第 3 步：**换体协程已启动**（`minHp` 0.0→1.0 为铁证），
  但高级体没有出现，且**双端对 boss 是否还在场的判断分叉**（见 6.5）。
- **换体链已跑通**（6.7）：普通体销毁、高级体出现、客机可见 26 个部件 × 355 帧。
- 下一步（按信息量排序）：
  1. 让高级体被打死，才能观测 N3 死亡表现（`deathClip`/`deathView`）；
  2. 高级体入场序列走完（`advancedIntroEnded=0`）与金化裂纹（`crackAmount=0`）；
  3. 6.3 的 `AIActor` 架构问题——幼龙那一具在客机始终不可见。
