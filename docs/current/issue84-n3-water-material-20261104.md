# #84 N3「水下透明材质」：把一条**错误的不适用理由**换成实测理由（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「水下透明到正常材质：实际参数/时序待验」。

**这一格不勾。** 本轮做的是把一条一直没人核过的 UNCOVERED 理由查清楚——结论是
**理由错了，但结论碰巧是对的**。

## 原来的说法

夹具里一直登记着：

> the fixture arena is an ENTRANCE room; `MeduziWaterHelper.Start` needs
> `AIActor.ParentRoom.hierarchyParent` ... so the arena cannot carry that channel

## 前半句是错的

arena 不是手搭的空壳，它是 `DungeonData.rooms` 里的**真房间**。
`RoomHandler.WriteRoomData` → `MakePredefinedRoom` 会给 `hierarchyParent` 赋值
（`decompiled/Dungeonator/RoomHandler.cs:3254`），和是不是 ENTRANCE 无关。
活体也读到了：`parentRoomPresent=True`、`roomHierarchyPresent=True`。

所以「ENTRANCE 房 ⇒ 没有 hierarchyParent ⇒ 通道不可能起」这条因果链**不成立**。

## 但结论仍然成立，原因不同

`MeduziWaterHelper.Start` 的标志性副作用是把自己挂到 `m_room.hierarchyParent` 下：

```csharp
// decompiled/MeduziWaterHelper.cs:20
base.transform.parent = m_room.hierarchyParent;
```

所以我加了一个直接判据 `waterHelperReparented =
helper.transform.parent == room.hierarchyParent`。实测：

```
native84water5 / water6    waterHelperPresent=True   waterHelperReparented=False
```

**`Start` 没跑。** helper 只是 prefab 的孩子，还挂在 actor 下面。
于是逐帧读到的 `_LightCausticColor=(0.5,0.5,0.5)` 是**资源序列化默认值**，
不是原生 `ToggleToState` 写出来的。

这也解释了为什么之前一直没人发现：读数和「反射开」那一档长得一模一样。

## 中途我自己也判错了一次

看到 `waterHelperPresent=True` + `0.5` 时，我先写下「通道是活的、原来那条注记是错的」，
还据此加了一条「材质保持合法档位」的判据并通过了。

核验指出：`GetComponentInChildren<MeduziWaterHelper>` **按构造就会在它还挂在 actor
下面时命中**——那正是 `Start` 之前的形态。所以「组件存在」根本不是「通道已通」的证据。
补上 `waterHelperReparented` 后立刻变成 False。

随后我把那条判据改成要求 `reparented`，窗口 `native84water6` **如预期变红**
（`passed=False reparented=False`）——这说明判据真的能红，不是摆设。
但让窗口因为**夹具做不到**而失败是错的，所以最终把它改为 UNCOVERED 登记，
读数照常发布。

## 现在票面上的状态

`uncoveredItems` 里那一条改成了实测理由：

> the original note blamed a missing ParentRoom.hierarchyParent; that reason is wrong
> (this arena's room does have one, RoomHandler.cs:3254). The measured reason:
> MeduziWaterHelper.Start reparents itself under m_room.hierarchyParent
> (MeduziWaterHelper.cs:20) and waterHelperReparented=False, so Start never completed.
> The readable _LightCausticColor=0.500 over 469 frames is therefore the prefab default,
> not a value the native ToggleToState path wrote; the cross-peer caustic comparison is
> uncovered along with it

窗口 `native84water8-20261104-062256`：两端 PASS，
`analyze_gorgun.py` 复算 `PASS_OFFLINE 42 checks / 0 failed / 0 incomplete`。

## 边界

- 这一格仍然**不勾**：材质切换本身没验到，跨端一致性也没验到。
- 这一轮的实际产出是**修正了一条错误的记录**，并把「为什么做不到」换成了实测原因。
- 夹具改动，**产品源码一行未动**。
