# 客机 Past 黑屏的真正根因：view 在换场时被销毁且永不重建（2026-11-08 更正）

> 本文更正 `client-past-player-never-warped-20261108.md` 与
> `client-past-camera-never-enters-scene-20261108.md` 两文的结论。
> 那两文建立在**一条取样时机错误的读数**上，因果说反了。

## 决定性证据：90,555 次 NRE，跨四窗一致

w24 客机 `player.log`（1,274,993 行）中的异常统计：

```
90,555  PastSceneVisual.Apply            ← 每帧 Mesh/Particles 帧都抛
 1,373  PastSceneCapture.ApplyMaterial
   189  PastSceneVisual.Describe          ← 我加的诊断，每 5 秒一次全抛
```

第一条异常的**精确栈顶**：

```
NullReferenceException
  at (wrapper managed-to-native) UnityEngine.GameObject.set_layer (int)
  at EtgMultiplayer.PastSceneVisual.Apply (Frame) <0x0006a>
```

`PastSceneVisual.cs:217` 第一行就是 `root.layer = frame.Layer;`。
`root` 是已销毁的 Unity 对象。

紧邻的日志：

```
[Info] GEN-RANDOM isolating GameManager.LoadNextLevelAsync_CR
FLOOR-WAIT role=client phase=hide gen=2 reason=native-start
Unloading 4909 unused Assets to reduce memory usage
UnloadTime: 112.2 ms
NullReferenceException ... GameObject.set_layer
```

**客机加载自己的 fs_pilot 时，Unity 把 view 的 GameObject 销毁了。**

## 跨窗一致（诊断代码加入之前就有）

| 窗口 | `PastSceneVisual.Apply` | `Describe` | `PAST-VIEW-DIAG` |
|---|---|---|---|
| w19 | 90,359 | 0 | 0 |
| w22 | 90,770 | 0 | 0 |
| w23 | 90,310 | 209 | 1 |
| w24 | 90,555 | 189 | 1 |

**w19/w22 在 `Describe`/`DIAG` 存在之前就已经各抛 9 万次。**
这是预存的产品缺陷，不是本轮诊断代码引入的。

## 为什么永不恢复

`EtgMultiplayerPastScene.cs:825`：

```csharp
if (!pastSceneViews.TryGetValue(frame.Id, out visual))
{
    ...
    visual = new PastSceneVisual(...);
    pastSceneViews[frame.Id] = visual;
}
visual.Apply(frame);        // ← 已销毁的 visual，抛 NRE
```

key 只要在字典里就**复用**，从不检查 `root` 是否已失效。
于是每一帧都走同一条路径，永远抛异常、永远不重建。

`ClearPastScene()`（`:1183`）本来会清空字典，但它只由 `ClearBossState()`
（`EtgMultiplayerBosses.cs:1891`）调用，客机换层路径不经过它。

## 这解释了全部现象

- `views=20~27` 一直有数 —— 字典条目还在（对象已死）
- `rx=66,000+` 一直增长 —— 字节确实到了
- `PAST-VIEW-DIAG` 只打 1 条 —— `Describe()` 访问已销毁对象，每 5 秒抛一次，189 次
- `ApplyPastSceneView()`（`:565`）**从未执行** —— 它在 `TickPastScene` 里排在 DIAG 之后，
  DIAG 抛异常就跳过了它，所以相机从未被设置
- 画面全黑 —— 没有任何顶点/材质被写进 view

## 更正：客机玩家**确实在** Past 场景里

前两文说「玩家从未被传送进场景」，依据是 09:25:03.014 那条 DIAG 的
`playerPos=(174.5, 21.0, 21.5)`。

**那条读数取样的时刻是错的**：

| 时刻 | 事件 |
|---|---|
| 09:25:03.014 | 唯一一条 DIAG —— 客机**还在 tt_castle** |
| 09:25:03.055 | `LoadNextLevelAsync_CR` 才开始 |
| 09:25:22.632 | `FLOOR-NATIVE-READY floor=2 waited=19.6` |

也就是说那条读数的 `playerPos` / `camPos` 全部是换场**之前**的位置，
不能用于判断 Past 场景内的行为。

**w24 `realplay.log` 中客机在 Past 场景内的真实位置**（fixture 每 5 秒采一次）：

```
132.58s  playerPos=(57.1, 32.2)  roomCenter=(56.0, 56.0)  bossPos=(59.0, 46.5)
152.60s  playerPos=(54.9, 51.3)  dist=6.3
202.63s  playerPos=(58.6, 60.1)  dist=13.5
```

`BOSS-FIXTURE past-ready hinge ... room=Pilot_End_Room inRooms=True` 从 30.73 秒起持续成立。

**客机玩家就在 Past 房间里，`roomCenter=(56, 56)`，绕 boss `(59, 46.5)` 走动，
距离在 5–15 之间变化。** 「没被 Warp 进场景」这条推断是错的。

## 仍然成立的结论

- **客机 Past 场景画面全黑**（w19/w22 像素级证据），这是真的
- 根因是 view 对象在换场时被销毁且永不重建，不是相机、不是楼层门控、不是 Warp 缺失

## 待验证

- 修好重建后，相机是否能正常跟随（`ApplyPastSceneView` 从未跑过，它的行为未知）
- 其他 Past 场景（fs_guide / fs_robot / fs_bullet）是否同样
