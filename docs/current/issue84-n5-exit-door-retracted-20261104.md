# #84 N5「出口」：这个夹具测不了，判据已撤回（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「血条/出口有通道；退场镜头/UI 周期待验」。

本轮尝试补「出口」那一半，**失败并撤回**。记下来免得下次重犯。

## 本来想验什么

`DungeonDoorController.IsSealed` 是公开属性（`decompiled/DungeonDoorController.cs:187-191`），
`Update` 在房内没有 `HasBeenEngaged` 的普通敌人且 `UnsealConditionsMet()` 时
调 `UnsealInternal()`（`:462-484`）。所以「清完房 → boss 门放行」看起来可判。

## 实测把它否掉了

窗口 `native84door-20261104-111500`，A 端：

```
roomClearFrame       = 4219     （OnEnemiesCleared 触发）
exitDoorSamples      = 1616
exitDoorSealedSamples= 0
exitDoorUnsealed     = True
exitDoorFrame        = 2861     ← 比清房还早 1358 帧
```

**门从来没有被封过。** 9861 帧里 `IsSealed` 一帧都没为真，
所谓「放行帧」只是我第一次采到它时它本来就开着。

原因在 arena 身份：收据自己的 `arenaIdentity` 写着
`category=ENTRANCE … exits=1`。这是**入场房**，不是 boss 战房；
原生 boss 门的封印来自 `DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS` /
`FINAL_BOSS_DOOR` 那条路径（`DungeonDoorController.cs:456-484`），
而本夹具的房间根本没有那套门。

这和之前 N3 水下通道那次是同一类错误：**用缺席证明缺席**。
判据当时还会「通过」，因为 `exitDoorUnsealed` 早就为真了——
一条永远为真的判据比没有判据更糟。

## 处理

整段代码已删除（`git diff` 为空），没有留下任何读数或勾选。
票面 N5「血条/出口」那一格**仍然不勾**：血条那半已有两端证据
（见 `issue84-n5-boss-bar-retire-20261104.md`），出口这半**没有证据**。

## 要真正验「出口」还需要什么

需要**真 boss 房**夹具（有 `BOSS_DOOR_ONLY_UNSEALS` 的门），
在封印→清房→放行整条链上采样。在本 ENTRANCE 夹具上加几行补不出来。
