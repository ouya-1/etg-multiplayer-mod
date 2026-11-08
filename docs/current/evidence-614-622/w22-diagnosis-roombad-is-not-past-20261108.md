# w22 诊断：`roomBad` 的真因不是 Past 场景，是 boss 帧在客机换层完成前就到达（2026-11-08）

## 决定性读数

w22 装在 `ReportBossRoomMatch` 里加了四项诊断（`descNull` / `descScene` /
`pastScene` / `managerPast` / `pastActive`），第一条输出：

```
08:33:38.679 BOSS-ROOM-MATCH id=39
  frame.room=(116,152) player.Room=(165,11) match=0
  actorRoom=(116,152)
  descNull=0  descScene=tt_castle  pastScene=0
  managerPast=0  pastActive=0
  flags=8 phase=0 intro=0
```

## 这三个判据为什么同时为假——因为客机那时根本不在 Past

```
08:33:29.078  FLOOR-TRANSITION floor=1 target=tt_castle  stage=descriptor-accepted
08:33:29.078  Accepted world 1 destination=tt_castle
08:33:38.679  BOSS-ROOM-MATCH  descScene=tt_castle  ...
```

`currentFloorDescriptor.scene` 是 **`tt_castle`**（城堡），不是 `fs_pilot`。
`managerPast=0`、`pastActive=0` 与之一致——客机**还在城堡楼层的加载流程里**。

而 boss 帧（`frame.room=(116,152)`，Past 场景的坐标）**在这个时刻就已经到达了**。
原因是主机已经在 Past 场景打 boss，客机还没走完换到 Past 的流程。

## 这推翻了我前三轮的全部假设

| 轮次 | 假设 | 结果 |
|---|---|---|
| w20 | `pastSceneActive` 置位太晚（LateUpdate + IsLoadingLevel 早退） | `roomOk=0 roomBad=36` |
| w21 | 改用 `currentFloorDescriptor.scene` + `IsPastScene`，比 pastSceneActive 早 | `roomOk=0 roomBad=29` |
| w22 | 加诊断直接读判据输入 | **`descScene=tt_castle`** —— 判据读数正确，是我的归因错了 |

w20/w21 的「改进方向」都是在一个错误前提上做优化：**我假设客机收到 boss 帧时
已经在 Past 场景里**。诊断证明不是。

`roomBad` 的语义是「客机在**还没进入 boss 所在楼层**时收到了该楼层的 boss 帧」，
不是「客机在 Past 场景里房间坐标不匹配」。

## 那么 `roomBad` 是不是一个真缺陷？

**不一定。** 客机在换层过程中短暂收到目标楼层的 boss 帧，是正常的时序重叠——
只要客机完成换层后房间判据能成立就行。而实测：

```
08:14:19.066  frames=1   roomBad=0    enemyStatesNow=2
08:14:40.693  frames=49  roomBad=29   enemyStatesNow=0   ← boss 副本已销毁
```

`roomBad` 停止增长后 `enemyStatesNow=0`——**boss 副本被销毁了**。
所以真正的问题不是房间判据，是 `:803-808` 的 `actorNull` 早退：
boss 副本在客机换层完成之前就被销毁，之后再也没有可显示的 actor。

## 结论：三条改动都应撤回

- w20 的 `pastSceneActive` 分支：无效。
- w21 的 `currentFloorDescriptor` 分支：无效。
- w22 的诊断字段：只用于定位，不应留在产品里。

**真正该查的是**：为什么客机的 boss 副本在换层完成前就被销毁
（`enemyStatesNow: 2 → 0`）。这属于敌人副本生命周期，不是 boss 房间判据。

## 边界

- 这是**失败的归因**记录，不是修复。
- 本轮三次改动**都没有让 `roomOk` 转正**，全部应撤回。
- 诊断读数本身有一项价值：`descScene=tt_castle` 这一条直接证伪了
  「客机在 Past 场景里房间不匹配」这个前提。
- 未查：`enemyStatesNow` 归 0 的原因（`EtgMultiplayerEnemyHealth` /
  副本销毁逻辑）。这是下一条要查的方向。
