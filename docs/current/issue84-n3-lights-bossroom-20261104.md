# #84 N3「灯光/屏幕」：真 boss 房判为不适用（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「灯光/屏幕适用性与精确绑定待核」。

上一轮我在 ENTRANCE 房判过一次“不适用”，被核验驳回：`MeduziWaterHelper.Start()`
会把 helper 移出 actor 层级，所以「actor 上 0 盏灯」是**结构决定的空读数**。
那一轮我撤回得对。

这一轮换成**真 2 层 `MeduziRoom01`**，并且**扫的是房间层级**（helper 所在的那一层），
所以这次的零不再是「看不到」。

## 实测

窗口 `native84light-20261104-220000`（`productSha256 F227DC83…6BEC79`，91.6 s，五线全通）：

```
A  roomLightFrames=106  roomMaxLights=0   actorMaxLights=0
B  roomLightFrames=103  roomMaxLights=0   actorMaxLights=0
```

每 30 帧扫一次 `AdditionalBraveLight`（本作真正的 boss 灯组件，不是 `UnityEngine.Light`），
扫描根是 `waterHelper.transform.parent` —— 也就是 `room.hierarchyParent` 那一棵，
**恰好是上一轮证明“只看 actor 会漏掉”的那一层**。106 / 103 次采样，零命中。

## 静态面

- 12 个 Meduzi 反编译文件里，`Light` 只有一处命中：
  `MeduziScream2.cs:45` 的 `BulletArcLightningController`——那是**弹幕电弧**，
  该类型（`decompiled/BulletArcLightningController.cs`）里没有任何 `Light` 成员。
  不是灯光，也不是屏幕效果。
- 房间自己的事件表（UnityPy 直读 `shared_auto_001/MeduziRoom01` 的 `roomEvents`）只有两条：

  ```
  condition=3 (ON_ENTER_WITH_ENEMIES) -> action=0 (SEAL_ROOM)
  condition=2 (ON_ENEMIES_CLEARED)    -> action=1 (UNSEAL_ROOM)
  ```

  枚举顺序见 `decompiled/RoomEventTriggerAction.cs` 与 `RoomEventTriggerCondition.cs`。
  **没有 `BECOME_TERRIFYING_AND_DARK`**——那是唯一会改
  `Pixelator.pointLightMultiplier` / `RenderSettings.ambientIntensity` 的房间级路径
  （`decompiled/Dungeonator/RoomHandler.cs:731-752`）。这间房没有这条路。

## 结论

N3「灯光/屏幕」对 Meduzi 判**不适用**：活体（房间层级，106/103 次采样）与
静态（12 文件零命中、房间事件表无暗化事件）两条独立证据同向。

## 边界

- 这一条判的是「这具 boss 的转阶段没有灯光/屏幕要同步」，不是「产品同步得好」。
- 采样频率是每 30 帧一次（这一格问“有没有”，不是逐帧波形）；如果将来要精确绑定时刻，
  需要提高采样率，并注意 `GetComponentsInChildren` 扫整棵房间层级的开销。
