# #318 / room-customAmbient：0xBB 只覆盖 Dragun 濒死窗，房间 ambient 仍是真缺口（2026-11-02）

## 这轮要回答的问题

上一轮修的 0xBB screen 记录里，`screenAmbient` 已经带了 `usesCustomAmbient` 标记
（`src/EtgMultiplayerDragunIntroSampler.cs:214-219`：`if (usesCustomAmbient) screenAmbient.Angle = 1f`），
那么 #318 的 `product-gap:room-customAmbient` 是不是**已经被覆盖**、可以勾掉？

**答案：不是。仍是未实现的缺口。** 依据如下。

## 覆盖范围不重合

| 判据 | 0xBB screenAmbient | `room-customAmbient` 要的东西 |
|---|---|---|
| 采样窗口 | `SampleScreen` 开头 `if (controller == null \|\| (!controller.IsNearDeath && !controller.IsTransitioning)) return null;`（`EtgMultiplayerDragunIntroSampler.cs:203-204`）——**只有枪龙濒死/转换窗** | 任意房间、任意时刻 |
| 采样对象 | `RenderSettings.ambientLight`（**全局**渲染设置，已被 `PlayerController` 逐帧 lerp 之后的当前值） | `RuntimePrototypeRoomData.customAmbient` / `usesCustomAmbient` / `customAmbientLowQuality`（**房间原型数据**） |
| 客机应用 | `ApplyScreenAmbient` 只写回 `RenderSettings.ambientLight = new Color(part.X, part.Y, part.Z)`（`EtgMultiplayerDragunIntroVisual.cs:127-135`），**完全不读 `Angle`** | 需要客机自己按房间原型数据跑同一条 lerp |

三点都不成立，所以 0xBB 那条记录不是这条缺口的载体。

## 原生写房间 ambient 的地方（全部在 decompiled 里）

`usesCustomAmbient`/`customAmbient` 的**运行时写点**只有两处，都在 `DragunCracktonMap`：

- `decompiled/DragunCracktonMap.cs:52-54`（普通枪龙金化：`0.92,0.92,0.92`）
- `decompiled/DragunCracktonMap.cs:116-118`（金化支：`1, 0.78, 0.6`）

写入之后由 `PlayerController.HandleCurrentRoomExtraData`（`decompiled/PlayerController.cs:8920-8950`）
逐帧消费：`RenderSettings.ambientLight = MoveTowards(current, customAmbient * ambientIntensity, 0.35 * INVARIANT_DELTA_TIME)`。
同一函数还有另外两条分支：`Dungeon.OverrideAmbientLight`（写点见下）与默认 `decoSettings.ambientLightColor`。

`OverrideAmbientLight` 另有三个写点：`decompiled/LabAmbientLightController.cs:44`、
`decompiled/MetalGearRatIntroDoer.cs:49-54/141-143`、`decompiled/ThunderstormController.cs:140-153`。

## 现有 0xB8（房间光照）为什么不覆盖它

`src/EtgMultiplayerRoomLighting.cs:107-109` 采的是
`RenderSettings.ambientIntensity, dungeon.PlayerLightRadius, dungeon.PlayerLightIntensity,
pixelator.pointLightMultiplier, PlayerLightColor.rgba` —— **没有 `customAmbient`、没有 `usesCustomAmbient`、
没有 `OverrideAmbientLight`**。而且它挂在 `RoomHandler.HandleBecomeTerrifyingDarkRoom` 上（`:62`），
只在"房间变恐怖黑房"这条协程里采，不是常驻。

## 产品里没有任何地方读 `customAmbient`

`grep -rn "customAmbient\|usesCustomAmbient" src/` 只命中 0xBB 那几处（采样器、wire 注释、资源层），
`SetAmbient`/`HandleCurrentRoomExtraData` 一类的消费路径在 `src/` 里**不存在**。

## 判定

`product-gap:room-customAmbient` **保持未勾**。它不是"已被 0xBB 顺带做了"，而是：

- 0xBB 只覆盖枪龙濒死窗的**全局** `RenderSettings.ambientLight` 快照；
- 房间原型 ambient（含低画质变体）与 `OverrideAmbientLight` 三条写点都没有镜像通道；
- 客机侧的 `HandleCurrentRoomExtraData` 仍在跑原生逻辑，读的是**客机自己的**房间原型数据
  ——房间是同一份（dungeon layout 同步），所以静态原型值两端本来就相同；
  真正没镜像的是**运行时被上述写点改过之后**的值。

## 边界

- 全部结论来自静态阅读 `src/` 与 `decompiled/`，本轮**没有**开原生窗；
  按 #318 验收条件「每一项至少一个原生窗证明客机侧真实呈现」，本项仍是不满足。
- `Dungeon.OverrideAmbientLight` 那一支（Lab / MetalGearRat / Thunderstorm）在原生里是**全局**状态，
  与房间解耦；它的镜像需求与 `customAmbient` 是两件事，将来若实现应分别取证，不要合并成一个"环境光"项。
- 本轮未改任何产品代码。

## 未使用 WINDOW

纯静态审阅，没有跨序号/跨时间窗口配对。
