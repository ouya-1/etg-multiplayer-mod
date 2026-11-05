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

## 七、当前状态

- #93 票面 `0/2` 不变。高级体的入场/死亡表现至今**一次都没观察到**。
- 换体链已推进到第 2 步（幼龙在场且被原生转换），卡在第 3 步（枪龙没到近死）。
- 下一步二选一，都需要单独评估：
  1. 让夹具把枪龙打到近死（延长窗口 / 调整战斗推进），才能验证换体本身；
  2. 先解决 6.3 的架构问题，否则即使换体成功，幼龙这一具在客机也仍然不可见。
