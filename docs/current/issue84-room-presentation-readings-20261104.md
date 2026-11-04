# #84 真实 boss 房接入表现采样（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)

窗口 `native84roomp2-20261104-152000`：真实 2 层 `MeduziRoom01`，
四线全通（`fourLines.all=true`，`dungeonSha` A=B=`268572BE`），
并在同一窗口里首次读到了表现采样。

## 首次在真 boss 房拿到的读数

```
A  underwaterFound=true    parentRoomPresent=true   roomHierarchyPresent=true
   lightFrames=3614        maxLights=0
   crawlActiveFrames=712   crawlStatesSeen=[None]
   stateClipFrames: None/idle_gun=591 None/dive=1017 None/surface=217 None/eye=132
                    None/spin_charge=164 None/spin=360 None/spin_out=39
                    None/fire_right=253 None/scream=841
   materialYOffset=NaN     quantizeBad=0  velocityBad=0

B  underwaterFound=false   父链/房间同样缺失（副本无 ParentRoom，已知边界）
```

两点直接结论：

1. **`maxLights=0` 且这次是有 3614 帧采样的真 boss 房。** 上一轮 ENTRANCE 房读到的
   `maxLights=0` 被核验驳回，理由是「helper 被移出 actor 层级、用缺席证明缺席」。
   现在换成真 boss 房、采样 3614 帧，`AdditionalBraveLight` 仍然是 0。
2. **`crawlStatesSeen=[None]`**：这具在真 boss 房的整场战斗里，水下状态机从未离开 `None`。
   但本体剪辑里 `dive`（1017 帧）和 `surface`（217 帧）都播过——
   也就是说 **`dive`/`surface` 剪辑可以在 `None` 状态下播放**，不能靠状态名去认水下段。
   这直接影响 N3「dive/surface 与组合状态同帧配对」那一格在新证据下的解释力。

## 我自己在这一轮里犯的一个错

第一次跑（`native84roomp4` → `native84roomp-...`）之后我在真 boss 房读到
`waterHelperPresent=false`，差点写成「通道没起」。查了产品才发现：

`src/EtgMultiplayerRoomPresentation.cs:503-520` 的 `ScanForWaterHelper` 是**两步查找**——
先扫 `room.hierarchyParent` 下的全部子物体，扫不到才退回「活跃敌人子物体」。理由写在
`:32-41`：原生 `Start()` 成功时会把 helper 移出 actor 层级。

而我的采样器只用了 `boss.GetComponentInChildren<MeduziWaterHelper>(true)`，
**只扫了 actor 层级**。所以那次 `false` 是**我的查找方式错了**，不是通道没起。

已改成与产品一致的两步查找。这条在修正后需要重跑才能下结论。

## prefab 侧的补充事实

只读 UnityPy 直读 `EtG_Data/StreamingAssets/Assets/enemies_base_001`：
持有 `floorWaterMaterial` / `ReflectionQuadPrefab` 的那个 MonoBehaviour（pathID
`-9009165903496210842`）所在的 GameObject 叫 `water helper`，
父链是 `water helper ← Meduzi`。**它确实挂在 Meduzi prefab 下**，
所以「actor 层级里有它」在原版 prefab 上成立——这也是我先前误判的来源。

## 边界

- 夹具改动。产品源码一行未动。
- 本窗口 `roomEntry.presentation` 是新增的读数字段，不参与四条验收线，
  也不改变 `fourLines.all` 的判定。
- 修正查找顺序后的重跑尚未完成，`waterHelperReparented` 的真实值仍待测。
