# Robot Past 窗口 w1：输入锁解开，但战斗仍打不中（2026-11-08）

## 一句话结论

**输入锁第一次在 `fs_robot` 上被正常解开**（`heldBy=[past]` → `[none]`、
`accepting=0` → `1`），补丁与泵的修法在 robot 上同样成立。
但**战斗没打成**：boss 从一开始就是 `hp=1200 bodyCollide=0 state=Inactive gone=1`，
子弹打不到它，`ammo` 从 80 打到 0 而血量**一帧没掉**。
本窗**不是 #621 验收**，且此前一版本文档把它写成「打到 1200」是错的，已在下方更正。

## 主机侧（A）读数

```
37.55 ROBOT-INSTANT set=1 controller=EndingRoom_Robot(Clone) overrides=[past]
37.56 ROBOT-SKIP hooked
37.56 ROBOT-PROBE overridden=1 state=NoInput hits=0 commits=0
       timeScale=1.00 preventPausing=0 accepting=0 heldBy=[past]
49.57 ROBOT-PROBE ... hits=2  commits=12 heldBy=[past]
52.60 ROBOT-PROBE overridden=0 state=AllInput accepting=1 heldBy=[none]   ← 解锁成功
...
122.66 gun combat hp=1200.0 ammo=80  bodyCollide=0 state=Inactive gone=1
140.82 gun combat hp=1200.0 ammo=63
161.16 gun combat hp=1200.0 ammo=44
181.43 gun combat hp=1200.0 ammo=25
201.52 gun combat hp=1200.0 ammo=7
```

**解锁链与 pilot（w11）完全同形**，15 秒内完成（`"BossIntro"` 覆盖
+ timeScale 0 由 `GenericIntroDoer.EndSequence` 正常清掉）。

## 更正：boss 从来没被打到

我曾据 `hp=1200.0 ammo=0` 写成「血量从 5200 打到 1200」。**这是错的。**
逐帧核对首条 `gun combat`：

```
hp=1200.0 bodyEnabled=1 bodyCollide=0 vulnerable=1 state=Inactive gone=1
```

`hp` 从第一个采样起就是 1200，全程未变。对照 pilot w11 的首帧
（`hp=5200.0 bodyCollide=1 state=Normal gone=0`）可见差别：

| | hp | bodyCollide | state | gone |
|---|---|---|---|---|
| pilot w11 | 5200 | 1 | Normal | 0 |
| robot w1 | 1200 | **0** | **Inactive** | **1** |

机器人这个 boss 在本窗里 `state=Inactive` / `gone=1` / `bodyCollide=0`，
即**它根本没被激活、碰撞体也没打开**，所以子弹穿过去、`hp` 恒定。
`ammo` 80→0 只能证明「扳机扣下去了、枪在消耗弹药」，**不能证明命中**。

`shots=0 / hits=0 / liveShots=0` 是 `combatShots` 等回调计数
（`RealPlayBossPresentationFixture.cs:1615`），本窗未挂钩，不反映真实射击。

## 次生问题：客机卡在 `past-scene-load`

```
past-ready hinge session=True foyer=False loading=False player=True inputOverride=True
  falling=False descriptor=set scene=fs_robot want=fs_robot
  floor=2 followed=1 room=Robot_End_Room inRooms=True
```

判据要求 `floor == followed`（`tests/RealPlayBossPastFixture.cs:73`）。
客机产品日志：

```
FLOOR-NATIVE-READY floor=1        ← 只有 floor 1 报过
FLOOR-NATIVE-WAIT floor=2 ... destinationReady=True
  roomInDungeon=True inputReady=False overrides=[etgm-host-past-scene]
```

即客机的 `floor=2` 从未 `FLOOR-NATIVE-READY`，`lastFollowedFloor` 停在 1。
`inputReady=False` 的原因是**产品自己挂的 `etgm-host-past-scene` 键**
（`src/EtgMultiplayerPastScene.cs:13,1014`），而
`NativePlayerInputReady` 的过场锁豁免 `onlyCutsceneLock`
（`src/EtgMultiplayerReconnect.cs:353-354`）只认原生 `"past"`，
且客机上原生 Past `Start` 被产品整体跳过
（`PastSceneStartPrefix` → `PastSceneNoLocalDirector()`，`:190-198`；
`PastSceneRobotStartPrefix` `return !plugin.IsClient`，`:200-206`），
所以客机根本不会有 `"past"` 键。

这是一条**待独立核验的缺陷候选**，本窗未据此改产品，也未改夹具判据。
核验结论另记。

## 本轮做了什么

- 把 pilot 已验证的修法移植到 robot 夹具（补丁挂 `BraveInput.MenuInteractPressed`、
  泵留在 observer 主循环），提交 `5ac55d6d`。
- 加 `ROBOT-PROBE` 读数。
- 编译 `COMPILE_ONLY_DIAGNOSTICS=errors=0`。

## 边界

- 只改夹具，**产品源码未动**。
- 未锁输入覆盖、未改 timeScale、未直接调 `Gun.Attack`。
- 只停自己 `OWNED` 的 PID（A=31948、B=34612）。

## 对票面的影响

**#621 第 3 项不勾。** 解锁是里程碑，但 boss 未激活、未受伤、未死亡：
`death=0 gone=0 clips=[idle] freeze=0 credits=0 settlement=0` 全程，
关机 / 胜利页 / 结算零读数。

## 下一步（未做）

- 查 `boss state=Inactive gone=1 bodyCollide=0` 的成因：`InstantBossFight` 分支
  只 `TriggerSequence` 而没把 `AIActor.State` 置 `Normal`，`GenericIntroDoer` 的
  `EndSequence`（`decompiled/GenericIntroDoer.cs:837-840`）才会设
  `base.aiActor.State = AIActor.ActorState.Normal` 与
  `componentsInChildren2[k].IsGone = false`。本窗虽已进 `EndSequence`
  （输入已解锁），但 boss 的 state 没跟着变——需确认是否 `OnIntroFinished`
  路径或 `m_specificIntroDoer.EndIntro()` 提前返回。
- 客机 `inputReady=False` 的过场锁豁免范围（待核验结论）。
