# #84 N5「出口」：真 boss 房封印→放行双端实测（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「血条/出口有通道；退场镜头/UI 周期待验」。

**出口门这一半本轮取证成功。**

## 通道在哪

UnityPy 直读 `EtG_Data/StreamingAssets/Assets/shared_auto_001` 里 `MeduziRoom01` 的 `roomEvents`：

```
condition=3 (ON_ENTER_WITH_ENEMIES) -> action=0 (SEAL_ROOM)
condition=2 (ON_ENEMIES_CLEARED)    -> action=1 (UNSEAL_ROOM)
```

枚举顺序见 `decompiled/RoomEventTriggerAction.cs`、`decompiled/RoomEventTriggerCondition.cs`。
`RoomHandler.IsSealed` 是公开属性（`decompiled/Dungeonator/RoomHandler.cs:352`），
`SealRoom`/`UnsealRoom` 在 `:3679` / `:3739`。

## 实测（窗口 `native84unseal-20261105-070000`）

```
五线 all=true，94.1 s

A  sealFrame=5256  healthZero=8373  unsealFrame=8632   sealed 3376/3595 采样
B  sealFrame=3822  healthZero=6814  unsealFrame=7062   sealed 3241/3465 采样
```

两端**各自**都满足 `封印 < boss 死亡 < 放行`。

这不是时间敏感的跨端配对：两端各判各的顺序，**没有**比较两端的帧距
（A 端 seal→unseal 跨 3376 帧、B 端跨 3240 帧，差值是采样起点不同造成的，不是同步误差）。

## 前两次为什么读不到（都是我的采样范围，不是产品）

| 窗口 | 现象 | 真因 |
|---|---|---|
| `native84seal2` | `unsealFrame=-1` | 采样只在 `while (health.IsAlive)` 里；放行发生在死后 |
| `native84warm1` | `unsealFrame=-1`，且 `sealSamples==sealedFrames` | 补了死后清房循环，但那个循环一看到 `RoomCleared` 就 break；放行在其后的 `post-kill hold` 里，那段没采 |

第二次的签名很干净：`sealSamples` 和 `sealedFrames` **完全相等**，说明采样次数全落在封印状态里，
采样比放行早停——而不是「房间一直封印着」。

把 `post-kill hold` 循环也接上采样（主机与客机两侧）之后一次就读到了。

## 这一格为什么仍然不勾

票面那一格是「血条/**出口**」，后面还挂着「**退场镜头/UI 周期待验**」。

- 血条退场：两端已验（`issue84-n5-boss-bar-retire-20261104.md`）。
- 出口封印/放行：本轮两端已验（本文）。
- **退场镜头/UI 周期：没有验。** 没有任何读数覆盖「boss 死后镜头/UI 的完整退场周期」。

所以整格仍不勾。缺的是明确的那一项，不是模糊的「待验」。

## 附带：真 boss 房 crawl 子对象读数

同一窗口（`native84warm1` / `native84unseal`）客机侧接上 `SampleChildren` 后读到：

```
B  childPathRows=3377  childVisibleFrames=692
A  childPathRows=0（主机不跑 0xAD 镜像通路，符合设计）
```

这是 N1/N2「附属对象：crawl 化身」在**真 boss 房**的客机读数，
与 ENTRANCE 夹具的 `visibleFrames=166/167/168` 同向。
