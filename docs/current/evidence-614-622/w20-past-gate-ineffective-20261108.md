# w20：修复未生效的真正原因——`pastSceneActive` 的置位晚于 boss 帧到达（2026-11-08）

## 结论

用 `pastSceneActive` 作 room 判据的 Past 分支**不可行**。
修复代码已正确加载（DLL 逐字节核对一致），但 `roomOk` 仍为 0、`roomBad` 反而从 26 涨到 36。

## 运行时读数（w20 客机，用了修复后的 DLL）

```
07:49:22.057  BOSS-LOOP frames=1   roomBad=0   enemyStatesNow=2  player.Room=(165,11)
07:49:22.280  BOSS-ROOM-MATCH id=39 frame.room=(116,152) player.Room=(165,11) match=0
07:49:24.153  PAST-SCENE rx=1                    ← pastSceneActive 此刻才为真
07:49:43.498  BOSS-LOOP frames=56  roomBad=36  enemyStatesNow=0
07:51:21.641  BOSS-LOOP frames=58  roomBad=36  enemyStatesNow=0
07:54:44.007  BOSS-LOOP frames=59  roomBad=36  enemyStatesNow=0
```

DLL 核对：
```
build/native-619-w20/B/BepInEx/plugins/EtgMultiplayerMod.dll
  == local/issue4-20261108-074755591-c35ff11c/EtgMultiplayerMod.dll   identical: True
```

所以不是「跑错 DLL」，是判据本身覆盖不到。

## 为什么覆盖不到

两条独立的执行顺序问题叠在一起：

1. **`Update` 早于 `LateUpdate`。**
   `TickBossSync` 在 `EtgMultiplayerMod.cs:1871`（`Update` 内），
   `TickPastScene` 在 `:2029`（`LateUpdate` 内）。同一帧里 boss 判据先跑，
   `pastSceneActive` 后跑。这本身还算一帧延迟。

2. **`TickPastScene` 在加载期间整体早退。**
   `src/EtgMultiplayerPastScene.cs:528`：
   ```csharp
   if (manager.IsLoadingLevel) return;
   ```
   而 `pastSceneActive = true` 只发生在扫描到 Past 控制器之后（`:532-536` →
   `RegisterPastSceneController:255`）。加载没完成，就永远不会置位。

两条叠加的结果（实测时间线）：

| 时刻 | 事件 |
|---|---|
| 07:49:22 | boss 副本已存在（`enemyStatesNow=2`），boss 帧开始到达，`roomBad` 开始累加 |
| 07:49:22–07:49:24 | 场景仍在加载，`TickPastScene` 早退，`pastSceneActive` 仍假 |
| 07:49:24 | 加载完成，扫描到控制器，`pastSceneActive = true` |
| 07:49:43 | `enemyStatesNow=0`，boss 副本被销毁，之后走 `:803` 的 `actorNull` 早退 |

**`roomBad` 的 36 次全部落在 07:49:22–07:49:43 这段，而 `pastSceneActive`
只在最后 19 秒为真，且那 19 秒里 boss 帧已经稀疏。** 判据生效时，可判的帧已经没有了。

`roomBad` 在 07:49:43 之后确实停止增长（36 → 36 → 36），这至少说明修复代码
在它生效的那段时间里没有再判失败——但样本太少，不能算验证。

## 下一步该怎么办（未做）

不能再依赖 `pastSceneActive`。候选判据：

- **`IsPastScene(currentFloorDescriptor.scene)`**（`EtgMultiplayerFloors.cs:256`）——
  楼层描述符在换层一开始就存在（早于场景加载），也不依赖 `LateUpdate`。
  需要确认它是 `internal static` 还是实例方法，以及 `currentFloorDescriptor`
  在客机的可用性。
- **`frame.room` 与 `player.CurrentRoom` 都不可靠时直接放行**——
  但这会削弱判据在非 Past 场景的作用，不可取。

本轮**不继续改**：要先把候选判据的时序证据补齐（例如查
`currentFloorDescriptor.scene` 在 07:49:22 时刻的取值），否则又是一轮试错。

## 边界

- 这是**失败的验证**，不是成功。`roomOk` 仍然是 0。
- 修复代码本身没有引入新问题：`roomBad` 停止增长、没有异常、没有改变非 Past 场景行为。
- 已知的另一个残余缺口仍在：`enemyStatesNow=0` 后 `:803` 的 `actorNull` 早退
  会丢弃后续所有帧。即使 room 判据修好，boss 副本被销毁后仍然没有呈现。
- 本轮未改产品源码之外的东西；w20 的 DLL 来自 `local/issue4-20261108-074755591-c35ff11c`。
