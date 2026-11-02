# #318 第 3 项 `room-customAmbient`：客机镜像主机房间环境光（2026-11-03）

## 缺口（此前记为"真缺口"，本轮落到具体一行）

主机在枪龙濒死/金化时跑 `DragunCracktonMap.HandleAmbient`
（`decompiled/DragunCracktonMap.cs:42-58`）：

```csharp
parentRoom.area.runtimePrototypeData.usesCustomAmbient = true;
parentRoom.area.runtimePrototypeData.customAmbient = new Color(0.92f, 0.92f, 0.92f);
RenderSettings.ambientLight = Color.Lerp(startColor, new Color(0.92f,0.92f,0.92f), t);
```

它把值写在**主机本端**的 `runtimePrototypeData` 上。之后由原生
`PlayerController.HandleCurrentRoomExtraData`（`decompiled/PlayerController.cs:8920-8950`）
逐帧朝 `customAmbient * ambientIntensity` 插值。

客机副本不跑那条协程，自己那份 `runtimePrototypeData` 仍是开战前的值 —— 于是
**原生插值在客机上没有目标**，只能靠 0xBB 每帧把 `RenderSettings.ambientLight` 硬写一遍；
窗口一结束就回滚到旧值，中间也没有原生那条 0.35/秒的收敛。

0xBB 采样器其实**早就**把该标志写进 ambient 部件的 `Angle`
（`src/EtgMultiplayerDragunIntroSampler.cs:214-219`），但客机
`ApplyScreenAmbient` 只读 `X/Y/Z`，从不读 `Angle` —— 标志传到了却没人用。

## 改法（不写第二套插值）

`src/EtgMultiplayerDragunIntroVisual.cs`：

- `ApplyScreenAmbient` 看到 `part.Angle > 0.5` 时，把同一条记录的 `X/Y/Z` 写进**本端**
  房间原型的 `customAmbient` 并置 `usesCustomAmbient = true`。
- 之后的光照收敛交给**原生** `HandleCurrentRoomExtraData`，本 mod 不做插值。
- `Dispose` 与 `frame.Ended` 时回滚成客机自己的旧值（与 `RestoreScreenAmbient` 同一时机）。
- `RoomHandler` 由 transport 传入（`EtgMultiplayerDragunIntroTransport.cs`），
  因为 visual 不持有 actor，而原生消费者读的是每房间结构、不是全局。

计数 `RoomAmbientMirrors` 只在**真的写入**时自增，接进既有的
`dragun-intro apply … roomAmbient=<n>` 行。

## 离线

三门全绿：

```
test_dragun_intro_sampler_visual   OK   (MUTANTS 15 detected)
test_dragun_intro_transport        OK   (MUTANTS 7 + CAPTURE 5 detected)
test_dragun_intro_wire             OK
```

新增 3 条断言：

| 断言 | 内容 |
|---|---|
| `client mirrors the host's usesCustomAmbient…` | 收到 `Angle=1` 后本端原型置位 |
| `client mirrors the host's customAmbient colour` | 颜色等于主机记录里的 `X/Y/Z` |
| `dispose restores the client's own room prototype values` | Dispose 后恢复旧值 |

顺带修了切片夹具与真实类型布局不符：`RuntimePrototypeRoomData` 在**全局命名空间**
（`decompiled/RuntimePrototypeRoomData.cs:4`），夹具原来把它放在 `Dungeonator` 下；
并补上 `CellArea.IsProceduralRoom` 与 `customAmbient` 两个成员。

## 验收边界

- 产品侧**没有做插值**：本项只保证「客机有和主机一样的插值目标」，收敛曲线由原生决定。
- 没有做像素/亮度验收。
- 第 3 项**是否可勾以原生窗读数为准**，见本文件末尾的原生一节。

## 原生

| 窗口 | 候选 | 读数 |
|---|---|---|
| `build/goal-20261103-i318ambient`（全四 case） | 加计数**之前**的构建 | 客机 `dragun-intro apply ok=728 … screenAmbient=339 screenFade=339`；`near-death A=PASS B=PASS`、`combat A=PASS B=PASS`、`death A=PASS B=PASS` |
| `build/goal-20261103-i318ambient2`（`near-death`） | 带 `RoomAmbientMirrors` 计数 | 客机 `screenAmbient=33 → roomAmbient=33`，最终 `roomAmbient=191`；`near-death A=PASS B=PASS` |

第二个窗口是本项的判据：`roomAmbient` 只在 `ApplyRoomCustomAmbient` **真的**写进本端
`runtimePrototypeData` 时自增，所以 `191` 说明客机的房间原型被主机那 191 条 ambient 记录
改写，原生 `HandleCurrentRoomExtraData` 从此有和目标一致的颜色可收敛。

第一个窗口（无计数）仍有用：它证明**全四 case** 下 `near-death` 的 A/B 判据本来就 PASS，
且 `screenAmbient=339 / threw=0`，所以第二窗口只跑 `near-death` 不是挑样本。

## 窗口级标签

两个窗口都不是 `PASS`，如实保留：

- `ambient`（全四 case）：`status=FAIL_NATIVE`，唯一的红行是 `intro/B` 的 `particleMax>0`。
  这是 #92 原有的入场粒子缺口，`issue318-0xbb-screen-20261102.md` 已记同一行修前就红，
  与本项无关。本项相关的 `near-death` / `combat` / `death` 三 case 全 PASS。
- `ambient2`（只请求 `near-death`）：`status=INVALID(analysis)`，`problems` 是缺
  intro/combat/death 三个 case 的六份收据 —— 因为本轮 `-Cases near-death` 只跑了一个 case，
  analyzer 要求四 case 齐全才算 `PASS`。这是取样范围产生的标签，不是判据失败；
  `near-death` 的 12 条规则全部 `ok=True`。

## 勾选依据

#318 的验收条款是「每一项至少一个**原生窗**证明客机侧真实呈现」。
本项有：`near-death` case 的 A/B 判据 PASS + `roomAmbient` 计数 191>0（客机真的改写了本端房间原型）。

## 未使用 WINDOW

离线断言 + 原生逐帧计数直读，没有跨序号/跨时间窗口配对。
