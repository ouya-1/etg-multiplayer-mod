# w16：客机 verdict 与主机同级，六窗以来第一次（2026-11-09）

## 窗口

`build/native-621-robot-w16`，含本会话全部七处夹具判据修复。
夹具 `boss-presentation-robot-past-room`。

## 决定性读数

```
A  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=102 credits=1
B  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=0   credits=1
B  最后心跳  pastViews=289/289on
```

**客机 verdict 第一次与主机同级。** w11–w14 客机是 0 条（从未产出），
w15 产出但停在 `INCOMPLETE(robot-native-observation)`（`credits=0` 判据错配），
w16 两端都是 `NATIVE_OBSERVED_REVIEW_REQUIRED`。

## 客机 `deathFrames=0` 是预期，不是缺陷

主机的 `deathFrames=102` 来自 boss 的 `tk2dSpriteAnimator` 死亡剪辑；
客机走 PAST-SCENE 的 Mesh 视图（`pastViews=289/289on`），**不播 animator 剪辑** ——
`PastSceneDeathPrefix`（`src/EtgMultiplayerPastScene.cs:159-163`）在客机直接 `return false`。
`bb129657` 已把客机判据改成读 `pastViews`（`RobotPastViewEverSeen`），正是为此。

所以「两端 `status` 相同」是对的：判据按角色取对应量具，不是让客机模仿主机的量。

## 七处夹具判据修复一览

| 提交 | 缺陷 | 证据 |
|---|---|---|
| `a87d1c2c` | 收尾不等 observer | w14：客机心跳 70 条 / status 0 条 |
| `66c8682c` | 客机只等 `RobotBoss`（恒 null）白等 420 秒 | w13：observer 1827 行启动、7759 行才出心跳 |
| `bb129657` | 客机用主机专属的 animator 判据 | 客机 deathFrames 恒 0 |
| `16c5e281` | `pastViews` 采样被 `actor==null` 挡掉 | w13 `0/0on` → w15 `283/283on` |
| `2936c297` | Pilot 夹具缺 `GameDirectory` | w71 首跑 `STARTUP_NO_FRAME_HEARTBEAT A` |
| `e7834254` | 飞船扳机挂在会被停的 tick 上 | w71 早期 `shipHits=0` → 后期 `matched=1..4` |
| `2a47d4ae` | 客机读本地 `IsTimeTubing`（恒假） | w15 `credits=0` → w16 `credits=1` |

全部是**夹具判据**缺陷，没有一条改产品行为。

## 边界的诚实说明

`status` 现在可用了，但它衡量的是**夹具观察器**能读到什么，
不等于产品表现全部验收。本轮之前拿 `status` 当客机结论的所有记录都已标注不可引用
（见 `w14-client-verdict-absent-20261109.md`）。

本窗口不改变 `line1Room..line4Kill` 那条独立判据链的任何结论。
