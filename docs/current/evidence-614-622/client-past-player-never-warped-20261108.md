> **本文结论已被更正。** 见 `client-past-view-destroyed-on-floor-load-20261108.md`：
> 客机玩家**确实在** Past 场景内，黑屏根因是 view 在换场时被销毁且永不重建。
> 本文依据的 `PAST-VIEW-DIAG` 读数取样于换场**之前**，不能用于判断场景内行为。

# 客机 Past 黑屏：玩家与相机都没进入场景（w23/w24 两窗读数）

## 完整读数（w24 客机，`client=1 myFloor=2`）

```
PAST-VIEW-DIAG client=1 views=1 camManual=0
  camPos=(175.0, 21.0, -10.0)  camOverride=(0.0, 0.0, 0.0)  camZoom=1.00
  playerPos=(174.5, 21.0, 21.5)  myFloor=2
  sample=kind=mesh pos=(47.3, 27.8, 28.8) scale=(1.0,1.0,1.0) layer=22
         sortLayer=-1981987969 sortOrder=2 enabled=1 active=1
         mat0=tk2d/CutoutVertexColorTilted verts=4
```

对照主机（同窗口，`gun combat` 行）：

```
主机 playerPos=(61.0, ...)   bossPos=(59.0, ...)
```

## 位置关系

| | 位置 |
|---|---|
| 主机玩家 | `(61.0, …)` |
| 客机玩家 | `(174.5, 21.0, 21.5)` |
| 客机场景视图 | `(47.3, 27.8, 28.8)` |

**主机玩家与场景视图同区域；客机玩家差了 113 个单位。**

## 排除项

- **不是 view 的问题**：`enabled=1 active=1 verts=4`，
  材质 `tk2d/CutoutVertexColorTilted` 正常解析，`layer=22`、排序都有值。
- **不是楼层的问题**：`myFloor=2`，与主机一致；
  `HandlePastScene:809` 的 `packet floor == myFloor` 检查能过（否则 `rx` 不会增长）。
- **不是通道的问题**：`PAST-SCENE rx` 持续增长、`views` 稳定 20–27。

## 根因：Warp 帧没有把玩家送进场景

`Warp` 帧的唯一发布点是 `PastSceneWarpPostfix`
（`EtgMultiplayerPastScene.cs:133-134` 挂在 `PlayerController.WarpToPoint` 上）
与 `PastSceneSpinfallPostfix`（`:135` 挂 `DoSpinfallSpawn`）。

也就是说：**只有主机调用 `WarpToPoint` / `DoSpinfallSpawn` 时才会发 Warp 帧。**

而客机的 `playerPos` 从头到尾停在 `(174.5, …)`，
说明它**从未应用过任何 Warp 帧**。

## 待确认（下一步的第一条读数）

- 主机在整个 Past 期间**是否调用过** `WarpToPoint` / `DoSpinfallSpawn`？
  如果 Pilot Past 的原生流程不用这两个方法，就根本不会发 Warp 帧，
  那么客机永远拿不到重定位指令 —— 这才是黑屏的最终原因。
- 若主机确实调用了，则要查 `PastSceneWarpPostfix` 的
  `plugin.pastSceneActive`（`:407`）在该时刻是否为真。

## 为什么之前没发现

前几轮我一直盯着 `roomOk` / `enemyStates` / `views` 这些计数，
它们都「正常」，但没人检查**玩家坐标**。

`views=27` 只说明视图建出来了；`rx` 增长只说明字节到了。
**玩家不在场景里这件事，只有读 `playerPos` 才能发现。**

## 边界

- 两窗读数（w23 首条、w24 首条）一致，但都是窗口开头。
  **未验证战斗阶段的 `playerPos`** —— 有可能后来被 Warp 过去了。
- 未取主机 `WarpToPoint` 的调用记录。
- 未验证其他 Past 场景（fs_guide / fs_robot / fs_bullet）是否同样。
