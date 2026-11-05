# #94 `mech-transition` case 首次跑通；一处判据缺陷（2026-11-06）

关联 [#94](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/94)、
[#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)。

`#94` 的第三个 case `mech-transition` **从来没跑过**：前两轮 wrapper 都只选
`dialogue,burrow`，#94 的 PASS 收据里它一直是 `SKIPPED`。它同时是 #95
（Metal Gear Rat 机甲）唯一的原生入口，所以本轮先把它跑起来。

**产品源码本轮未改**，只改夹具 `tests/RealPlayBossPresentationRatCase.cs`。

## 一、第一轮：`FAIL_NATIVE`，是我判据写错了

窗口 `rat-mech-native-a`（`-Cases mech-transition -Seconds 180 -Observation Motion`）：

```
A  peersSync      the native room controller wired TargetPitfallRoom + OnTargetPitfallRoom   True
A  screenVisible  the native DoMetalGearPitfall set the 0.66 room camera                     True
A  harness        MetalGearRatIntroDoer.Init ran in the arena                                True
A  screenVisible  the native metal gear rat intro was triggered by the pitfall chain          True
A  peersSync      the native chain overrode player input and spun the players down           False   ← 唯一红
A  performance    frame samples were collected                                               True
```

四项已 True，独独「input override + spinfall」判红。根因在判据：

```csharp
if (ratPlayer != null && ratPlayer.IsFalling) ratMechSpinfallSeen = true;   // 永远是 false
```

`DoMetalGearPitfall` 调的是 `PlayerController.DoSpinfallSpawn(3f)`
（`decompiled/ResourcefulRatBossRoomController.cs:149`），而
`HandleSpinfallSpawn`（`PlayerController.cs:5743-5788`）全程**不碰 `m_isFalling`**——
它设的是 `m_handlingQueuedAnimation`（`:5758` 置真、`:5784` 置假），并播
`spinfall` / `spinfall_armorless`。用 `IsFalling` 当判据，会把一条**已经播了 spinfall**
的链报成失败。

改法：读 `m_handlingQueuedAnimation`（反射，protected 字段 `PlayerController.cs:386`）
或当前剪辑名 `spinfall`/`spinfall_armorless`。这是**看对信号**，不是放宽判据。

## 二、第二轮：两端都过

窗口 `rat-mech-native-b`，同一候选：

```
A  status=NATIVE_OBSERVED_REVIEW_REQUIRED  caseFailed=0  checks=6/6
   wiring      TargetPitfallRoom + OnTargetPitfallRoom（sameRoom=True forcePitfallForFliers=True）
   camera      zoomAtCallback=0.660  cameraLocked=True
   input       inputOverrideSeen=True  spinfallSeen=True
   intro       mechInitSeen=True  mechIntroTriggered=True  mechIntroPhaseSeen=2
   frame       wiringFrame=5500 → callbackFrame=5634
B  status=NATIVE_OBSERVED_REVIEW_REQUIRED  caseFailed=0  checks=2/2
   ratReplica  id=0  tombstoned=True  retiringClips=[run_left,dodge_left,pitfall]
               retiringFrame=1534  retiringGoneFrame=4072
   camera      cameraZoomMax=1.0            ← 客机没拿到 0.66 镜头
   bossIntro   clientBossIntro=True  bossFrameMax=2
```

## 三、客机侧仍然缺的那一半（不是新缺陷）

`UNCOVERED(product-gap:rat-mech-room-transition)` 原样成立：客机没有跨房执行器/机甲房接管
通道，本轮读数（`cameraZoomMax=1.0`、`mechReplicaId=-1`）与这条一致。
另有两条夹具边界同样成立：`fixture:staged-same-room`（arena 单房间，
`TargetPitfallRoom` 指向同房，只触发回调后的导演链）与 `fixture:pitfall-physics`
（玩家没有真的坠入 PIT 格）。

**所以这一 case 通过的是「主机原生链 + 客机可见副本」，不是「客机完成机甲房接管」。**
#95 的 N3 那格也因此仍不勾。

## 四、边界

- 两个真实 `EtG.exe`，同一候选 DLL；`-Observation Motion`，`-Seconds 180`。
- 不动伤害/碰撞/权限，不部署，不写共享 build/插件/存档。
- 证据 `docs/current/evidence-94-rat-mech-transition-20261106.json`。
