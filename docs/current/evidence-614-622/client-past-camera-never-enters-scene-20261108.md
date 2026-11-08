> **本文结论已被更正。** 见 `client-past-view-destroyed-on-floor-load-20261108.md`：
> 客机玩家**确实在** Past 场景内，黑屏根因是 view 在换场时被销毁且永不重建。
> 本文依据的 `PAST-VIEW-DIAG` 读数取样于换场**之前**，不能用于判断场景内行为。

# 客机 Past 黑屏的根因读数：相机从未进入 Past 场景（2026-11-08）

## 决定性读数（w23 客机，第一条 `PAST-VIEW-DIAG`）

```
views=1
camManual=0
camPos=(175.0, 21.0, -10.0)
camOverride=(0.0, 0.0, 0.0)
camZoom=1.00
sample=kind=mesh pos=(47.3, 27.8, 28.8) scale=(1.0,1.0,1.0) layer=22
       sortLayer=-1981987969 sortOrder=2 enabled=1 active=1
       mat0=tk2d/CutoutVertexColorTilted verts=4
```

**相机 x=175，场景 x=47，相差 128 个单位。** 两者不在同一画面里。

## 这排除了什么

view 本身是**健康的**：

- `enabled=1`、`active=1` —— 渲染器开着、对象激活
- `verts=4` —— 网格有实际顶点
- `mat0=tk2d/CutoutVertexColorTilted` —— 材质解析出来了，是正常的 tk2d 材质
- `layer=22`、`sortLayer=-1981987969`、`sortOrder=2` —— 层与排序都有值

所以「view 没建对」和「材质/网格有问题」两个假设**可以排除**。
问题在相机。

## 相机为什么没对上

`src/EtgMultiplayerPastScene.cs:1004-1005`：

```csharp
bool manual = frame.Values[10] != 0f;
camera.SetManualControl(manual, false);
if (manual) camera.OverridePosition = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
```

`camManual=0` 且 `camOverride=(0,0,0)` —— **`manual` 一直是假，位置从未被写入**。

`Values[10]` 由主机侧发布（`:665`）：

```csharp
camera.ManualControl ? 1f : 0f
```

所以主机在发帧时 `MainCameraController.ManualControl` 为假。

但主机自己的画面是对的——说明主机**不需要** `ManualControl` 也能看到场景，
它的相机就是正常跟随玩家的游戏相机，而玩家已经身处 Past 场景。

客机则不同：玩家的 `transform.position` 或许被 `Warp` 帧改过（`PastScene.cs:901`），
但 `camPos=(175,21,-10)` 与 `sample pos=(47.3,27.8,28.8)` 差了 128 单位，
说明**客机玩家也不在场景位置**。

## 待确认（下一窗的第一条读数）

- 客机玩家的 `transform.position` 是多少？它与 `camPos=(175,21,-10)` 一致吗？
- `Warp` 帧是否真的到达并被应用？`HandlePastScene` 的 `:790` 要求
  `packet floor == myFloor`，而 w22 的 `descScene=tt_castle` 说明楼层可能还没切。
- 主机的 `ManualControl` 在整个 Past 期间是否一直为假？

## 诊断代码的一个 bug（本轮发现）

`PAST-VIEW-DIAG` 只输出了一次，后续不再打印，而同一代码块里的 `PAST-SCENE`
一直在输出（`views=20..27`）。两者只差一个 `IsClient &&` 条件。

已把该条件改为只判 `pastSceneViews.Count > 0` 并把 `client=` 打进读数，
下一窗就能看出到底是 `IsClient` 变了还是别的原因。

**但这不影响上面的结论**——第一条读数已经给出了相机与场景的位置差。

## 边界

- 这是**一条**读数（窗口开头），不是全程。未验证 `camManual` 在后来的战斗阶段是否变成 1。
- 未验证主机 `ManualControl` 全程取值。
- 未验证客机玩家位置。
