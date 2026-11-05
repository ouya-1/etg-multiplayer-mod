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

### 六点八之一：为什么不能改走同伴通道（本轮追加核实）

2026-11-05 又核了一遍，确认幼龙在合体后**两条既有通道都不覆盖**：

- **`player.orbitals`**：`BabyDragunController.BecomeEnemy`（`decompiled/BabyDragunController.cs:205-213`）
  在 `if (IsEnemy) return;` 与 `GetComponent<PlayerOrbital>()` 之后，第一个动作就是
  `:212` `component.DecoupleBabyDragun()`；后者在 `decompiled/PlayerOrbital.cs:187`
  `m_owner.orbitals.Remove(this)` 并 `:193` `Object.Destroy(this)`。所以合体当帧它就离开了环绕体枚举。
  **注意 `Destroy(this)` 销毁的只是 `PlayerOrbital` 组件，不是 GameObject**——
  同一个方法接着在 `:219/:228/:231` 继续操作这具对象并启用 `AIBulletBank`/`BehaviorSpeculator`；
  原生 `DraGunController.cs:518-521` 后来还能 `FindObjectOfType<BabyDragunController>()` 找到并销毁它。
- **`player.companions`**：`List<AIActor>`（`decompiled/PlayerController.cs:183`），
  全库只有 `CompanionController.cs:152` 一处 `owner.companions.Add(base.aiActor)`
  ——幼龙没有 `AIActor`，也从不经过 `CompanionController`。

另核了三处可能藏它的注册表，都不含它：`StaticReferenceManager.AllEnemies` 是
`List<AIActor>`（`:14`）；房间的 `activeEnemies` 同样是 `List<AIActor>`
（`decompiled/Dungeonator/RoomHandler.cs:209`，`GetActiveEnemies` 在 `:3931-3942`
只是把它原样返回或过滤）；`AllHealthHavers` 是 `List<HealthHaver>`——而 UnityPy 直读
`brave_resources_001` 证实 `BabyDragunFollower` 的组件只有
`Transform / SpeculativeRigidbody / BabyDragunController / PlayerOrbital / AIBulletBank /
BehaviorSpeculator`，**没有 `HealthHaver`，也没有 `AIActor`**（2026-11-05 实读）。

⇒ 合体后它是一具**只存在于场景里、不属于任何玩家列表**的 `MonoBehaviour`。
这条缺口不是「再调一次 `RegisterConvertedBabyEnemy`」能补的，
而是要给它一条不以 `AIActor` 为载体的同步通道。

PREREG 的 `P1`（`docs/current/issue93-advanced-dragun-prereg.md`）对这个情形写死的退路是
**「停手报 sisyphus：② 需要独立『关联体』通道（新协议位），不在本票静默降级」**。
本轮遵守该条：不新建协议位、不把幼龙塞进 `enemyStates`。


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

> 上面这四条「仍然没有的」**已被后续窗口逐条推翻**，见六点十。保留原文是为了
> 不改写旧的失败记录。

## 六点十、`deathClip`/`deathView` 到手；`advancedIntroEnded` 是死字段（2026-11-05）

窗口 `adv93-roar-20261105a` 首次采到（原始窗口已按逐轮清理删除，读数见
`evidence-93/deathclip-deathview-20261105.json`）：

```
host N3 advancedDeathPresent=1 advancedAlive=0 deathClip=death deathView=1
```

`deathClip=death` 与 `decompiled/AdvancedDraGunDeathController.cs:57` 的
`m_roarDummy.Play("death")` 逐字对应；`deathView=1` 是 `:54` `ToggleRenderers(false)`
关掉本体 renderer 的实证。上一轮记的「采样窗太窄」是**读错对象**——
本体被关掉了，death 剪辑在 `RoarDummy` 上。

### `advancedIntroEnded` 是夹具死字段，从来不是产品缺口

`grep -rn advancedIntroEnded --include=*.cs .` 在主检出里只命中两行：
结构体声明（`:17`）和格式串（`:35`）——**全仓没有一处赋值**。于是每一轮都印
`advancedIntroEnded=0`，被连续几轮当成「高级体入场序列没走完」的产品缺陷追。

真正的产品信号是 `DraGunController.HasDoneIntro`：全仓唯一写 `true` 的地方是
`decompiled/AdvancedDraGunIntroDoer.cs:120`（`EndIntro()` 末尾）。已接线：

```csharp
if (controller.HasDoneIntro) AdvFacts.advancedIntroEnded = true;
```

**这不是产品修复，是夹具的判据修复**——产品一直在正常置位，夹具从来没看过它。

### 裂纹记峰值

`DragunCracktonMap.PreGold()`（`:94-95`）把 `_CharAmount`/`_CrackAmount` 都置 1，
随后 `HandleGoldConversion()`（`:118`）在 3.83s 内把 `_CrackAmount` 从 1 衰减到 0。
摘要采样点取的是**末值**，于是永远读到 0.00，读起来像「从未金化」。
改成记峰值后本窗口读数：

```
host N2 advancedSeen=1 oldBodyGone=1 crackChar=1.00 crackAmount=1.00
```

`1.00` 与 `PreGold` 的写入值逐位一致。

### 双端 N3/N4 硬证据（产品自己的日志）

主机 `etgm_pid71720.log`：
```
boss children mapped id=85 guid=05b8afe0b6cc4fffa9dc6036fa24c8ec count=31 valid=True
boss children death retained id=85 replica=False advanced=1
boss children death released id=85 ended=False
```

客机 `etgm_pid51100.log`：
```
boss children mapped id=85 guid=05b8afe0b6cc4fffa9dc6036fa24c8ec count=31 valid=True
boss children death retained id=85 replica=True advanced=1
boss death view authorized id=85 room=235,276 roomSource=replica-position
boss death view first frame id=85 sequence=1
boss children death released id=85 ended=False
```

⇒ 高级体的 31 件子精灵双端都映射成立，死亡保留 + 死亡视图**双端都真的跑了**。

证据：`docs/current/evidence-93/crack-peak-and-dual-death-20261105.json`。

## 七、当前状态

- **换体链、独立死亡都已双端跑通**（六点十、七之二）。旧记录「一次都没观察到」
  指的是 2026-11-05 早前几个窗口，已被后续窗口推翻，保留原文不改写。
- 换体链已推进到第 3 步：**换体协程已启动**（`minHp` 0.0→1.0 为铁证）。
- **换体链已跑通**（6.7）：普通体销毁、高级体出现、客机可见 26 个部件 × 355 帧。
- 6.3 的 `AIActor` 架构问题仍未动：幼龙那一具在客机始终不可见
  （产品日志 `BP93-BABY: converted baby carries no AIActor; enemy replica not registered (itemId 735)`，
  与静态结论一致，仍在 `UNCOVERED`）。

## 七之二、按票面 `variant_id` 逐条对账（2026-11-05）

票面 `0/2` 的分母是**两个 variant_id**，不是两句话：
`advanced-dragun-gold` 与 `baby-dragun-associated`（`^### ` 分段实测：9 段里前两段是
variant，其余是「相关实现/证据分层/独立验收」等公共段）。

### variant 1 `advanced-dragun-gold`：金化换体 + 独立死亡，双端原生已跑通

`tests/fixtures/boss-presentation-advanced-dragun-room` + PREREG ④ 的映射逐条：

| PREREG ④ 条目 | 本窗口观测 | 判定 |
| --- | --- | --- |
| ③ 金化换体：客机出现高级体、旧体不是尸体 | 客机 `replica silhouette id=87 guid=etgm-dragun-advanced … clip=body_idle`；`boss children mapped id=87 count=31 valid=True`；主机 `BP93-GOLD: replaced dragun body marked silent retire ids=1 (total 1)` | 成立 |
| ③ 主机端 `BP93-GOLD` | 同上，主机 1 条 | 成立 |
| ④ 独立死亡：客机死亡视图 + 子件镜像保留/退休 | 客机 `boss children death retained id=87 replica=True advanced=1`、`boss death view authorized … roomSource=replica-position`、`boss death view first frame id=87 sequence=1` | 成立 |
| ④ 宿主 `death retained … replica=false advanced=1` | 主机 `boss children death retained id=87 replica=False advanced=1`（16:38:47.492）vs 客机 `replica=True`（16:38:47.501）⇒ **Δt=9ms** | 成立 |
| ④ `advancedChildrenParts>0` | 客机 `clientChildrenParts=26`（上限 64，未触顶） | 成立 |
| ④ 移除包 flags 含 `0x02` | 由客机那一行反推：`RetainBossChildrenForDeath` 只在 `(flags & 0x02)!=0` 时才被 `TryRetainStreamedBossTerminal` 调到（`src/EtgMultiplayerBossChildren.cs:94-101`） | 成立（见下方独立核验） |
| ① 客机不因复制体拆除崩溃 | 客机 `player.log` `NullReferenceException` = 0；`COMPANION: replica orbital … has no owner; native OnDestroy skipped` 2 条（≤3） | 成立 |
| ② 幼龙合体 | `convertedBaby=1`（`HasConvertedBaby` 已置位）成立；但客机复制体**未登记**：`BP93-BABY: converted baby carries no AIActor; enemy replica not registered (itemId 735)` ⇒ `mergeReplicaSeen` 不成立 | **部分成立，不勾** |
| N1 客机入场 | PREREG 已声明 `UNCOVERED(product-gap:client-boss-intro-gull-only)`；本窗口客机 `introSeen=1 clientPhases=4`（收到 4 个阶段）但不重放 SpecificIntro | 按既有声明不判 PASS |
| N2 战斗 | 主机 `advancedClip=body_idle`、裂纹峰值 `1.00`；客机 26 件子精灵 15534 帧 | 成立（主机侧） |
| 性能 | `perf-ab-status.json` `mode=off segments=0`，无对照基线 | **未取得** |

**结论**：`advanced-dragun-gold` 的 ③④（本票核心）双端原生成立，①②的客机侧与性能
未取得。**该 variant 不整条勾选**——按「只勾真实验收子项」的规则，①②客机侧缺证即缺证。

### variant 2 `baby-dragun-associated`：已在三处判为「有理由的不适用」+ 一处真实缺口

票面自身把 N2/N3/N4/N5 判为 `N 不适用`（baby 不是独立 Boss，无独立战斗/死亡流）。
唯一有实现要求的是 N1 附属对象与 N3 「旧跟随者销毁」。

- **N3 旧跟随者销毁**：`DraGunController.ConvertToGold()`（`decompiled/DraGunController.cs:512-518`）
  在 `HasConvertedBaby` 时 `Destroy(babyDragunController.gameObject)`——本窗口
  `convertedBaby=1` 且 `advancedSeen=1`，该分支必然执行过；但夹具**没有**单独观测
  幼龙对象是否消失，只有间接证据。
- **N1 客机侧幼龙可见**：产品日志明确 `converted baby carries no AIActor; enemy replica
  not registered` ⇒ 客机从未见过幼龙。这是真实缺口，不是不适用。

**结论**：`baby-dragun-associated` **不勾**。

## 八、GO-93-P 性能判据首次逐条测量（2026-11-05）

窗 `adv93-perf-20261105a`，DLL `6f4a8d0a…`（与上一窗同一候选）。量具是新增的
`tests/measure_go93p.py`，只读日志，四条判据逐条给结论：

| # | PREREG 判据 | 结果 |
| --- | --- | --- |
| ① | 帧率跌幅 > 20% 即不过 | **PASS**：客机 p95 19.96→21.14（+5.91%）、主机 17.64→18.93（+7.31%），方向是变慢但未超阈值 |
| ② | `enemyStates`/`companionProxies` 退役后回落 | **UNVERIFIED**：`enemy tick` 每 300 tick 才打一行，死亡结算后剩余 tick 不足，一行都没出 |
| ③ | 无重复 NRE / `BP93-` 刷屏（每类 ≤ 3） | **PASS**：两端 NRE=0；主机 BP93=2（`BP93-BABY` + `BP93-GOLD` 各一条，本就该各打一次）、客机 0 |
| ④ | 弹幕数量与原生一致 | **MISSING**：`ETGM_PERF_AB` 只测 P2 弹体扫描补丁，不是 boss 弹幕计数，需另造量具 |

> **上表已被独立核验推翻一部分。** 量具第一版有三处「缺数据判 PASS」：
> ③ 对不存在的文件返回 0（缺 `player.log` 或缺角色目录即判 PASS）、
> ② 只读到 `enemyStates=0` 而 `companionProxies` 读不到时仍判 PASS（应为 AND）、
> ① 不看 `frame-times-status.json` 的 `closeReason`（截断帧表 p95 偏低会偏向 PASS）。
> 已修：`tests/measure_go93p.py` 改为缺数据一律 `UNVERIFIED`，并新增
> `tests/test_measure_go93p_negative.py`（5 个负控 + 1 个正控，全绿）。
> **但派生窗口已在写证据后按逐轮清理删除，无法用修好的量具重算**——上表读数
> （尤其③的 PASS）不得当作已验收结论。下次开窗必须用修好的量具重测。

### 八之二、用修好的量具重测（2026-11-05，`adv93-perf2-20261105a`）

| # | 判据 | 重测结果 |
| --- | --- | --- |
| ① | 帧率跌幅 > 20% 即不过 | **PASS**：客机 p95 19.96→20.60（+3.21%）、主机 17.64→18.20（+3.17%）；帧表 `closeReason=probe-close`、`rows=23418`，采集完整 |
| ② | `enemyStates`/`companionProxies` 退役后回落 | **UNVERIFIED**（结构性不可观测，见下） |
| ③ | 无重复 NRE / `BP93-` 刷屏 | **PASS**：两端 NRE=0；主机 BP93=2、客机 0 |
| ④ | 弹幕数量与原生一致 | **MISSING**：`ETGM_PERF_AB` 不是 boss 弹幕计数 |

**② 为什么是结构性不可观测**：`TickEnemyGhosts` 在 `enemyStates.Count == 0` 时
**先 return 再打点**（`src/EtgMultiplayerMod.cs:4291`），而 `COMPANION:` 行在全零时
也被静默（`src/EtgMultiplayerCompanions.cs:2459-2462`）。也就是说「计数降到 0」
这个要判定的状态，恰好是两条日志都不打的状态。要测它必须先补一条"降空"打点——
那是新的量具，不是本轮能顺手加的修复。

本窗同时第四次独立复现完整生命周期（`advancedIntroEnded=1`、`deathClip=death`、
`deathView=1`、客机 15047 帧、两端 `problem=-`）。

证据：`docs/current/evidence-93/go93p-perf2-20261105.json`。

### 八之三、判据④补量具后的第三次测量（2026-11-05，`adv93-perf3-20261105a`）

本轮给夹具加了一行**只读**计数（`StaticReferenceManager.AllProjectiles.Count`，
`tests/fixtures/.../RealPlayBossPresentationAdvancedDragun.cs` 的 `SampleAdvancedDragun`），
零产品改动。成果：

| # | 判据 | 结果 |
| --- | --- | --- |
| ① | 帧率跌幅 | **PASS**：客机 p95 19.96→19.31（快 3.26%），`probe-close` 采集完整 |
| ② | 退役后回落 | **UNVERIFIED**（结构性，见下） |
| ③ | NRE/`BP93-` 刷屏 | **PASS**：两端 NRE=0；主机 BP93=2、客机 0 |
| ④ | 弹幕数量 | **PARTIAL**：主机峰值 383、客机 380（99.2%），客机**未被减弹**；但两端峰值非同时刻，缺逐样本序列做配对 |

**② 为什么这次仍不可判**——已经量到具体原因，不是泛泛的"读不到"：

```
17:51:30.035  客机 boss children death retained id=87 replica=True advanced=1
17:51:34.800  transport closed.
```

击杀到进程关闭只有 **4.8 秒**。而 `enemy tick` 每 300 tick 才打一行
（`src/EtgMultiplayerMod.cs:4293`）、`snap rx` 每 50 包才打一行（`:3984`），
4.8s 内两个都还没到下一个打印点。死亡前最后一次读数是 `tracked=45`。
**读不到不等于 0**，所以维持 UNVERIFIED。

要真正判定，需要在 `enemyStates` 降到空时补一条打点，或把 post-kill 观察窗拉长到
≥300 tick。前者是产品改动（不是本轮范围），后者要改夹具节奏——都已登记，未做。

证据：`docs/current/evidence-93/go93p-perf3-20261105.json`。

### 八之四、拉开 post-kill 观察窗后 ② 首次判出结果（`adv93-perf4-20261105a`）

八之三查明 ② 缺观测是因为击杀到关进程只有 4.8s。本轮把 `-PostKillHoldSeconds`
从 4 提到 60（wrapper 与 `run.ps1` 透传到夹具，无产品改动），第一次拿到读数：

```
18:03:04.729  boss children death retained id=85 replica=True advanced=1
18:03:25.905  enemy tick: driving 62 frozen enemies
…（共 13 行，稳定在 62）
```

| # | 判据 | 结果 |
| --- | --- | --- |
| ① | 帧率跌幅 | **PASS**：客机 p95 19.96→21.98（慢 10.12%，未超 20%），`probe-close` 28k 行 |
| ② | 退役后回落 | **PASS**：死前 65 → 死后 62，稳定在 62，`proxies=0`，死亡后 13 行 tick |
| ③ | NRE/`BP93-` 刷屏 | **PASS**：两端 NRE=0，主机 BP93=2、客机 0 |
| ④ | 弹幕数量 | **PARTIAL**：主机 381 / 客机 382（100.3%），客机未减弹；仍缺同时刻配对 |

**判据 ② 的口径也修了一次。** 原先要求「死亡后计数必须为 0」，那是错的：
同房间还有 62 只活敌（主机最后一份 `BOSS-SEND-SET` 是 81 个 `dead=0`），
boss 退役只该让计数**回落**（65→62 正好是那 3 具高级体系族）。改成
「回落且稳定、`proxies=0`」后判 PASS，并补了 `no-drop` 负控（死亡后计数一行不降 = FAIL）。

**死亡剪辑这次更深**：`deathClip=death_body_head_explode`
（`decompiled/AdvancedDraGunDeathController.cs:121`，双臂爆炸之后的最后一段），
此前几窗停在 `:57` 的 `"death"`。是 60s 观察窗让序列跑得更深，不是产品变化。

证据：`docs/current/evidence-93/go93p-perf4-20261105.json`。

### 八之五、GO-93-P 四条判据全绿（`adv93-perf5-20261105a`）

判据 ④ 之前卡在「两端峰值不是同一时刻读的」。查清根因：两端 `realplay.log`
的时间前缀是各自进程的 `Time.realtimeSinceStartup`（`tests/RealPlayProbe.cs:852`），
**原点不同，本来就无法按 `t=` 直接配对**。而判据问的是「客机是不是少见了弹幕」——
那是分布问题：若客机为省性能减弹，计数分布会整体低于主机。

本轮据此：

1. 夹具按 0.5s 节流写 `ADVDRAGUN-PROJ t=… n=…`（两端各一份，逐帧写会有两万多行）。
2. 新增 `tests/analyze_go93p_projectiles.py`：比分布不比时刻，阈值**开窗前写死**为
   「客机中位数不得低于主机 80%」。
3. `tests/test_analyze_go93p_projectiles_negative.py` 六个负控全绿
   （缺一端→UNVERIFIED、客机减到 30%→FAIL、两端一致→PASS、85%→PASS、主机全 0→UNVERIFIED）。

| # | 判据 | 结果 |
| --- | --- | --- |
| ① | 帧率跌幅 > 20% | **PASS**：客机 p95 19.96→18.69（反而快 6.36%） |
| ② | 退役后回落 | **PASS**：死前 45 → 死后 42，稳定 42，`proxies=0` |
| ③ | NRE/`BP93-` 刷屏 | **PASS**：两端 NRE=0，主机 BP93=2、客机 0 |
| ④ | 弹幕数量 | **PASS**：主机 538 样本 / 客机 526；中位数 9 vs 11（122.2%）、均值 47.08 vs 47.69（101.3%）、峰值 370 vs 373（100.8%） |

**④ 的边界**：它证明的是「客机没有系统性减弹」，不证明逐帧一一对应——
两端时钟原点不同，逐点配对本就不可能。这一句必须跟着读数一起读。

生命周期第 7 次复现：`advancedIntroEnded=1`、`deathClip=death_body_head_explode`、
`deathView=1`、客机 15846 帧 / 26 件子精灵、两端 `problem=-`、`elapsed≈333s`。

证据：`docs/current/evidence-93/go93p-perf5-20261105.json`。

## 九、更正：客机**见过**幼龙（`adv93-baby-20261105b`）

六点八之一写的「合体后它是一具只存在于场景里、不属于任何玩家列表的 MonoBehaviour」
只在**合体之后**成立。合体**之前**它是带 `SourceItem` 的 `PlayerOrbital`（itemId 735），
走的是既有 0x9E 同伴通道。实测：

```
主管 18:36:39.100  COMPANION: key=1 kind=orbital id=735 owner=0 spawned=1 local=1
客机 18:36:39.109  COMPANION: key=1 kind=orbital id=orbital owner=0 spawned=1 ... pos=(252.25,270.13)
客机 18:37:10.119  COMPANION: local=0 proxies=0 ... spawned=2 destroyed=1 ... (owner said gone)
```

客机在主机交付后 **9 毫秒**就建出了幼龙的代理，并持续显示约 **31 秒**，然后随合体
被正确销毁（`destroyed=1`）。

**所以「客机从未见过幼龙」是错的**——那是我只读了 `BP93-BABY` 那一行得出的。
那一行说的是「**合体之后**那一具没有作为 AIActor 登记」，不是「从未见过」。

仍然成立且仍然只有一次的那行：

```
18:37:08.335 BP93-BABY: converted baby carries no AIActor; enemy replica not registered (itemId 735)
```

它的影响面比原先记的窄：合体后那具身体在客机上的表现由高级体一侧的 0xAD 子件镜像
与死亡流覆盖；缺的只是「它作为一个独立 enemy 的复制体」这条登记，不是「整具不可见」。

证据：`docs/current/evidence-93/baby-visible-correction-20261105.json`。

## 十、找到真实产品缺陷：客机入场替身对 Dragun 族永远不可见（2026-11-05）

前几轮一直把「客机入场回放」记成既有 `UNCOVERED(product-gap:client-boss-intro-gull-only)`。
核实后发现该描述已过时——**#317 已 closed，通用通道代码在位**（`src/EtgMultiplayerBosses.cs`
的 `SelectBossIntroMaterial` / `SelectBossIntroDrawState` / `TickBossSync` 绘制分支）。
但实测它对 Dragun 族**不生效**，原因不是"缺通道"，是**采样错了对象**。

### 读数

主机（`[diag]` 精确计数）：
```
introMat:297/2   ← 297 帧、2 个 Boss 的入场素材确实发出去了
BOSS-INTRO-MATERIAL id=35 sprite=59 phase=0 flags=9  height=-2 visible=0 boss=枪龙
BOSS-INTRO-MATERIAL id=87 sprite=58 phase=2 flags=11 height=-2 visible=0 boss=枪龙
```

客机：
```
BOSS-ANIM … introSpr=58 introOn=0 …, flags=9
introOn 分布：introOn=0 ×31、introOn=-1 ×190、introOn=1 ×0
```

数据到了、校验过了（`introBad=0`）、绘制分支也进了，但 **`introOn` 一次都没变成 1**。

### 根因

通用通道采样的是 `actor.sprite.renderer.enabled`，而 Dragun 族的入场 doer **主动把本体关掉**、
改画 IntroDummy 替身：

- `decompiled/DraGunIntroDoer.cs:58` — `base.renderer.enabled = false;`（`:109` 入场结束才恢复）
- `decompiled/AdvancedDraGunIntroDoer.cs:55` — 同上（`:96`/`:111` 恢复）
- `AdvancedDraGunIntroDoer.cs:41-43` — 入场画的是 `IntroDummy` / `IntroDummy/baby` / `IntroDummy/vfx`

⇒ 主机读到 `visible=0`，wire 不带 bit4，客机把替身 renderer 关着。**替身从来没有被看见过。**

影响面：Dragun 与 Advanced Dragun 两族。其它 Boss（本体 renderer 未被关）不受影响。

### 不是量具问题

主机那三个 `introMat*` 计数器**都是主机侧**的；客机读到 `introMat:0/0` 是正常的，
不是缺陷。判断客机是否真的画出来，要看客机 `BOSS-ANIM` 的 `introOn`。

证据：`docs/current/evidence-93/client-intro-draw-gap-20261105.json`。

### 十之一、修复普通枪龙；高级枪龙需要协议改动（`adv93-introfix-20261105a`）

修法（`src/EtgMultiplayerBosses.cs`，16 行 + 一处调用点替换）：本体 renderer 关着时，
按**结构**找一个「同 collection 且 animator 正在播」的替身来采样，不按 doer 类型或替身名字硬编码
（普通体叫 `IntroDummy`，高级体还有 `baby`/`vfx`，按名字枚举必漏）。

**普通枪龙：修复成立。**

```
修复前  BOSS-INTRO-MATERIAL id=35 sprite=59 flags=9  height=-2   visible=0
修复后  BOSS-INTRO-MATERIAL id=35 sprite=27 flags=25 height=0.3  visible=1
客机    introOn=1 ×20（修复前 0 次）
```

**高级枪龙：仍未修，且原因已查明。**

```
BOSS-INTRO-MATERIAL id=85 sprite=58 phase=2 flags=11 visible=0
```

`AdvancedDraGun` 的 `IntroDummy` 用的是**另一个 collection**——UnityPy 直读
`enemies_base_001`：本体 sprite 指向 `8797435810921243989`（433 帧），
`IntroDummy` 的 `tk2dSprite` 指向 `-3196559154887604386`（135 帧）。
而客机是按 `actor.sprite.Collection` 克隆、再用 wire 上的帧号去 `SetSprite`。
**帧号跨 collection 没有意义**，所以只改采样对象不够，必须让 wire 带上 collection 身份。

这属于协议层改动，不在本轮范围内，也没有在你没点头的前提下动它。

证据：`docs/current/evidence-93/intro-dummy-visibility-fix-20261105.json`。

### 十之二、高级枪龙也修好了：bit6 标「素材来自替身」（`adv93-bit6b-20261105a`）

上一节说「高级枪龙需要协议改动」——**那个判断是错的**，不需要改 revision。

真因由诊断一次问清：

```
BOSS-INTRO-NODUMMY id=87 bodyCollection=Boss_DraGun_Gold_Collection animators=31
  sameCol=none  playing=IntroDummy/on=1  lit=IntroDummy/diffCol
```

替身**正在播、也亮着**，只是它是**另一个 collection**——普通体 `IntroDummy` 与本体共用
`Boss_DraGun_Collection`，高级体替身用 `Boss_DraGun_Gold_Collection`。
第一版修法要求「同 collection」，所以高级体永远选不到。改成只看「在播 + 亮 + 非本体」即可。

客机那边需要知道「这帧的帧号属于替身 collection」，于是加一个标志位：

```csharp
private const byte BossIntroFlagDummySource = 64;   // bit6
```

接收端既有校验是 `(flags & ~127) != 0`，**bit6 本来就在允许范围内**，所以不升 revision、
不改任何既有字段的语义。客机在 bit6 置位时，从复制体子树里按「collection 能容纳该帧号」取源。

结果：

```
普通枪龙  id=35 sprite=9   flags=89 height=0.3 visible=1
高级枪龙  修复前 id=85 sprite=58  flags=11 height=-2 visible=0
          修复后 id=85 sprite=129 flags=91 height=0   visible=1
客机      introOn=1 ×29（只修普通体时 20，最早 0）
```

`sprite=129` 正是 `AdvancedDraGun` 的 `IntroDummy` 在 prefab 里的 `_spriteId`——
证明取到的确实是替身，不是本体凑巧。

无回归：完整生命周期第 11 次复现（`advancedIntroEnded=1`、`deathClip=death_body_head_explode`、
`deathView=1`、客机 15019 帧、`clientRetired=1`、两端 `problem=-`）。

证据：`docs/current/evidence-93/intro-dummy-bit6-20261105.json`。

判据 **未全绿**，不据此勾票。② 与 ④ 的缺证是量具缺口，不是产品缺陷。

顺带：本窗第三次独立复现完整生命周期
（`advancedIntroEnded=1`、`deathClip=death`、`deathView=1`、
客机 `clientChildrenParts=26` × `14543` 帧、`clientRetired=1`），
两端 `problem=-`、`elapsed≈281s`。

证据：`docs/current/evidence-93/go93p-perf-20261105.json`。

当前进度：已勾 0/2（本轮 +0）
