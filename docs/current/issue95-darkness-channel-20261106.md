# #95 N1 客机暗房：产品通道完整，卡在夹具（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

**产品源码本轮未改。** 这一轮是把「客机侧重不进去」从「不可归因」查到「通道完整」。

## 一、原来说法

`UNOBSERVED(fixture:client-dark-same-room)` 写的是「arena 单房间，分不清产品没送
与这间本不该暗」。本轮核实：**产品那条通道是完整的**，问题只在夹具的分辨力。

## 二、产品链路（静态可证，三处都在）

**① 主机采样**：`EtgMultiplayerRoomLighting` 给原生
`RoomHandler.HandleBecomeTerrifyingDarkRoom` 挂后置（`src/EtgMultiplayerRoomLighting.cs:62`）。
原生进协程第一句就 `IsDarkAndTerrifying = !reverse`
（`decompiled/Dungeonator/RoomHandler.cs:733`），所以采样时该值已经是目标态。

协程结束时采八个值 + 三个标志位（`:106-116`）：

```csharp
float[] values = { RenderSettings.ambientIntensity, dungeon.PlayerLightRadius,
                   dungeon.PlayerLightIntensity, pixelator.pointLightMultiplier,
                   color.r, color.g, color.b, color.a };
byte flags = (byte)((active ? RoomLightingWire.Active : 0)
    | (room.IsDarkAndTerrifying ? RoomLightingWire.Dark : 0)
    | (dungeon.PlayerIsLight ? RoomLightingWire.PlayerLight : 0));
```

**② 传输**：按房间 `area.basePosition` 建流（`RoomLightingStream`），128 条上限。

**③ 客机还原**（`src/EtgMultiplayerRoomLightingVisual.cs:67-80`）：

```csharp
RenderSettings.ambientIntensity     = lightingApplied[0];
lightingDungeon.PlayerLightRadius   = lightingApplied[1];
lightingDungeon.PlayerLightIntensity= lightingApplied[2];
lightingPixelator.pointLightMultiplier = lightingApplied[3];
lightingDungeon.PlayerLightColor    = new Color(...);
lightingDungeon.PlayerIsLight       = lightingAppliedPlayer;
lightingRoom.IsDarkAndTerrifying    = lightingAppliedDark;   // ← 本格要的那一项
```

**八个光值 + `IsDarkAndTerrifying` 全都在客机写回。** 不需要新协议字段。

## 三、为什么窗口里读不到

客机 `ratClientDarkSeen=False`。静态上有三条可能，都属夹具：

1. **`TickRoomLightingVisual` 的执行门**（`:29-31`）：要求 `IsClient && sessionStarted &&
   !IsLoadingLevel && Dungeon != null && room != null && room.area != null && Pixelator.HasInstance`。
2. **房间 key 匹配**（`:39`）：流按 `area.basePosition` 索引。夹具把机甲 spawn 在**鼠王同一间**
   arena 里，主机广播 key 也是这一间，理论上对得上——但 `mech-transition` 的
   `BecomeTerrifyingDarkRoom` 来自 `MetalGearRatIntroDoer.Init()`
   （`decompiled/MetalGearRatIntroDoer.cs:46`），而客机副本的 MonoBehaviour 全关、不会跑 `Init()`。
3. **`lightingSuppressedRoom`**（`:44`）：本地协程期间抑制。

第 2 条是最可能的：夹具单房间 staged 下，客机没有「走进机甲房」这个动作，
`MetalGearRatIntroDoer.Init()` 在客机上根本没被调用过；而主机那次调用在**同房**触发，
客机最终能否落到 `lightingRoom` 上，取决于 `TickRoomLightingVisual` 那六个门的组合。
一个房间同时扮演「鼠王房」和「机甲房」时，这条读数无法分离两种来源。

## 四、这一格的结论

- **不能**说产品缺暗房同步：三段代码都在，写回那一行明确写了 `IsDarkAndTerrifying`。
- **不能**据静态推理勾格：窗口里客机确实读到 `False`。
- 描述从「不可归因」更正为**「产品通道完整；夹具单房间下无法分离两种来源」**。

与 #95 N3 的结论同型：都是夹具缺真实跨房，不是产品缺通道。这两格现在指向同一个夹具缺口。

## 五、#95 整体仍 0/4

| 子项 | 状态 |
|---|---|
| N1 入场（主机） | 成立（`darkSeen`、`ambientIntensity 1→0.1`、`ambientSettled=1`） |
| N1 客机侧 | **产品通道完整**，夹具单房间无法分离 |
| N2 附属对象 | 成立（0xAD 镜像 12 个变化点） |
| N3 转阶段（主机） | 成立（Punchout 六对象） |
| N3 客机镜头 | 产品通道完整（0x70 带缩放），夹具缺跨房 |
| N4 死亡演出 | 成立（`death` + 两具部件死亡剪辑 + 播完退休） |

剩下三格全部指向同一个夹具缺口：**`mech-transition` 用 `AIActor.Spawn` 单房间 staged，
没有复现「玩家走进机甲房」**。补齐它需要新写跨房驱动，不是加读数。
