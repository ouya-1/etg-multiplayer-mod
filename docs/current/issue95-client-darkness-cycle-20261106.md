# #95 N1 客机侧暗房全周期：实测成立（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

**产品源码本轮未改。** 只给夹具补了客机侧退场读数，拿到后推翻了票面此前
「客机侧不可归因」的结论。

## 一、原来说法

`UNOBSERVED(fixture:client-dark-same-room)` 一直记「arena 单房间，分不清产品没送
与这间本不该暗」。上一轮我又把它从「不可归因」更正为「产品通道完整、夹具分离不了」——
**这一步也还是保守的**。本轮补了客机侧全周期读数后可以更进一步。

## 二、补了什么量具

原来客机的灯光采样写在 `if (ratClientMech.actor != null)` 里面——机甲一死就采不到，
而「暗房解除、环境光回亮」恰好发生在**那之后**。新加的采样按**玩家所在房间**独立跑全周期
（机甲死后那具已没了，只有房间还在）：

```csharp
RoomHandler here = gm.PrimaryPlayer.CurrentRoom;
if (here.IsDarkAndTerrifying) ratClientDarkSeen = true;
else if (ratClientDarkSeen && ratClientDarkEndFrame < 0) ratClientDarkEndFrame = Time.frameCount;
float ambient = RenderSettings.ambientIntensity;
if (ratClientAmbientMin < 0f || ambient < ratClientAmbientMin) ratClientAmbientMin = ambient;
if (ratClientDarkEndFrame >= 0 && ambient > ratClientAmbientAfterEnd)
    ratClientAmbientAfterEnd = ambient;
```

与主机三个字段（`darkSeen` / `darkEnded` / `ambientSettled`）对称。

## 三、窗口 `rat95-teardown-20261106`

```
RAT-ANALYSIS verdict=PASS failures=0
```

| 项 | 主机（A） | 客机（B） |
|---|---|---|
| 见过暗房 | `darkSeen=true` | **`darkSeen=True`** |
| 环境光压暗 | `ambientDark=0.10` | **`ambientMin=0.10`** |
| 点光倍率归零 | `pointLightMin=0.0` | **`pointLightMin=0`** |
| 暗房态解除帧 | `darkEndFrame=5473` | **`darkEndFrame=3155`** |
| 解除后环境光 | `ambientAfterEnd=0.1146` → `ambientSettled=1.0` | **`ambientAfterEnd=1`** |

**两端全周期对齐。** 客机不是「读到 False」，是把变暗与复原**都**跟着走完了。

## 四、这意味着什么

产品那条 0xB8 灯光流在客机上确实完成了两段：

1. `MetalGearRatIntroDoer.Init()` → `BecomeTerrifyingDarkRoom(0f, 0.1f, 1f, ...)`
   → 主机采样 `ambientIntensity=0.1`、`pointLightMultiplier=0` → 客机写回。
2. `EndIntro()` → `EndTerrifyingDarkRoom(1f, 0.1f, 1f, ...)`
   → 主机 1 秒渐变到 1.0 → 客机 `ambientAfterEnd=1`。

`EndClientBossIntro` 本身**没有**调 `EndTerrifyingDarkRoom`——它是靠灯光流被动跟上的。
这条路径成立，说明客机不需要自己跑原生退场。

## 五、同一窗口顺带确认的

主机侧 N5 退场也在这窗完整复现：

```
punchoutParts = player=1 coop=0 rat=1 arena=1 ui=1 timer=1
punchoutLoseFrame = 6578   zoomDuring=1.6 → zoomAfter=1.0
cameraReleased = true      inputReleased = true
mechIntroPhaseSeen = 5     ambientSettled = 1.0
```

## 六、#95 现在的真实分布

| 子项 | 状态 |
|---|---|
| N1 入场（主机） | 成立 |
| N1 客机侧暗房 | **本轮实测成立**（此前记「不可归因」，已推翻） |
| N2 附属对象 | 成立（0xAD 镜像 12 个变化点） |
| N3 转阶段（主机） | 成立（Punchout 六对象、`IntroState`、1.6 缩放、退场归还） |
| N3 客机镜头 | 0x70 通道完整；夹具 id 空间没对齐 |
| N4 死亡演出 | 成立（`death` + 两具部件死亡剪辑 + 播完退休） |

**#95 仍 0/4**：整票的四个子项是「入场/战斗/转阶段/退场」的完整链路，
N3 客机镜头与 Punchout 通道仍缺，所以整项仍不满足。但 N1 客机侧这一格从缺证翻成了成立。

## 七、一处边界

`darkSeen` 在客机上由**玩家所在房间**读，不是机甲那一具的 `ParentRoom`。
单房间夹具下两者是同一间，所以这一窗无法区分「暗的是机甲房」还是「暗的是玩家所在房」。
读数成立，归因粒度留在这里。
