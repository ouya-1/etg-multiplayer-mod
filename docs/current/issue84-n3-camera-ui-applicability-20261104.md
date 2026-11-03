# #84 N3「镜头/UI 与灯光/屏幕」的适用性核实（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「灯光/屏幕适用性与精确绑定待核」「镜头/UI 适用性待核」。

票面要求「未确定格须补证或给出**有依据的不适用理由**」。本轮做的是后者。

## 镜头/UI：不适用（硬依据）

Meduzi/Gorgun 的全部 12 个行为文件，检索 `Camera` / `GameUIRoot` / `BossHealth` /
`Minimap`，**全部为 0 命中**：

```
decompiled/MeduziDeathController.cs            0
decompiled/MeduziIntroDoer.cs                  0
decompiled/MeduziScream1.cs                    0
decompiled/MeduziScream2.cs                    0
decompiled/MeduziSpinFire1.cs                  0
decompiled/MeduziStoneEyesBehavior.cs          0
decompiled/MeduziUnderwaterBehavior.cs         0
decompiled/MeduziUziFire1.cs                   0
decompiled/MeduziUziFireDown.cs                0
decompiled/MeduziUziFireLeft.cs                0
decompiled/MeduziUziFireRight.cs               0
decompiled/MeduziWaterHelper.cs                0
```

也就是说：**转阶段（dive / surface / crawl）期间，Gorgun 自己不碰镜头、也不碰 UI。**
票面这一格问的「转阶段的镜头/UI 是否同步」在原版里没有对应物可同步。

对照：入场阶段确实有镜头与 UI 动作，但那走的是 `GenericIntroDoer`
（`SetInputOverride` / `CameraController` / `GameUIRoot.HideCoreUI`），
属于 **N1** 那一行，且 N1 的「镜头/UI」格已经勾了。

## 灯光/屏幕：不能一并判「不适用」

检索 `Light` / `PostProcess` / `BraveLight` / `Palette` 只有两处命中，且都**不是**场景灯光：

| 文件:行 | 内容 | 实际属于 |
|---|---|---|
| `MeduziScream2.cs:45` | `BulletArcLightningController` | 弹幕电弧效果 |
| `MeduziWaterHelper.cs:48,54` | `floorWaterMaterial.SetColor("_LightCausticColor", …)` | **水面材质** |

第二条是水面材质的焦散颜色在变（`0.5,0.5,0.5` ↔ `1,1,1`），
它属于票面「粒子/拖尾/材质」那一列的「水下透明到正常材质」，
**不属于**「灯光/屏幕效果」。

所以这一格本轮**不勾、也不记不适用**：它没有场景级灯光动作可以否证，
但同一次检索暴露的材质变化是另一格的事，不能借「灯光不适用」把它盖过去。

## 关于那个材质变化：夹具结构上就验不了（已登记 UNCOVERED）

`src/EtgMultiplayerRoomPresentation.cs` 确实在同步水面状态：

```
:175  return NativeWaterHelperType.GetMethod("ToggleToState", ...)
:211      ? ReassertRoomWaterPresentation(entry, reflections) : false;
:547  private bool ReassertRoomWaterPresentation(RoomWater entry, bool reflections)
```

但 Gorgun 夹具用的是 **ENTRANCE 房间**，而原生 `MeduziWaterHelper.Start` 要求
`AIActor.ParentRoom.hierarchyParent`（`decompiled/MeduziWaterHelper.cs:16-24`），
产品也只对真 Boss 房 re-assert（`src/EtgMultiplayerRoomPresentation.cs:463`）。
所以这个 arena **根本不会起水面 helper**，`_LightCausticColor` 无从读起。

这一点夹具里早已显式登记（`RealPlayBossPresentationGorgun.cs:1897-1900`）：

```csharp
BossPresentationGorgunUncoveredItem("the room water/reflection helper channel",
    "the fixture arena is an ENTRANCE room; MeduziWaterHelper.Start needs
     AIActor.ParentRoom.hierarchyParent ... so the arena cannot carry that channel");
```

**结论：这不是产品缺口，也不是夹具缺陷，而是夹具场景的结构性边界。**
要验它需要真 Boss 房夹具（#298/#315 那一类），不在本票当前能力内。

（这份文档我先写成「产品不同步」、又写成「产品已实现但缺采样」，两次都读得不全；
以上是核对 `ToggleToState` 调用点与既有 UNCOVERED 登记后的结论。）

## 这一轮实际改变了什么

- N3「镜头/UI」：从「适用性待核」变为**有依据的不适用**（12 个文件零命中）。
- N3「灯光/屏幕」：**仍未确定**，不做结论。
- 「水下透明到正常材质」：确认是**夹具场景边界**（ENTRANCE 房没有水面 helper），
  已由既有 UNCOVERED 条目覆盖，本轮无需改动。

## 边界

纯静态核实，**没有跑原生窗**，产品源码与夹具本轮都未改动。
按票面「静态不算产品验收」，本文件不勾任何格。
