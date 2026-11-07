# #95 N3 客机镜头接管：量具读数与真实卡点（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

**产品源码本轮未改。** 这一轮是把「客机镜头为什么不跟」查到可判定的程度。

## 一、票面原来的说法

`UNCOVERED(product-gap:rat-mech-room-transition)` 写的是「客机没有跨房执行器」。
本轮核实：**产品侧其实有 0x70 boss 帧通道，而且缩放字段早就在包里**。卡点在别处。

## 二、产品侧确实是通的

`MetalGearRatIntroDoer.ModifyCamera`（`decompiled/MetalGearRatIntroDoer.cs:151-175`）
在 `value: true` 时做五件事：

```csharp
mainCameraController.OverrideZoomScale = 0.66f;
mainCameraController.LockToRoom = true;
mainCameraController.AddFocusPoint(head);
Projectile.SetGlobalProjectileDepth(4f);
BasicBeamController.SetGlobalBeamHeight(4f);
```

前三条是镜头状态，后两条是全局弹体深度。而 0x70 的 `BossFrame` **已经携带**
`zoomTarget` / `zoomCurrent`（`src/EtgMultiplayerBosses.cs:181-182`，包内 offset+80/+84），
发送端逐帧写主机读数（`:478-479`），接收端在 `running != null` 时逐帧写回本端
（`:928-929`）。所以「缩放同步」这条通道是现成的，不需要新协议字段。

## 三、窗口 `rat95-zoom-20261106` 的读数

```
候选 build/EtgMultiplayerMod.dll（BUILD-OK NOT-DEPLOYED）
-Cases mech-transition -Seconds 200 -Observation Motion
RAT-ANALYSIS verdict=PASS
```

| 项 | 读数 |
|---|---|
| 主机发送 | `BOSS-SEND-SET n=2 id=0 … guid=6868795625bd46f3ae3e4377adce288b/boss=机智大鼠`<br>`id=1:bar=VerticalBar/dead=0/guid=4d164ba3f62648809a4a82c90fc22cae/boss=机械鼠` |
| 客机 `BOSS-LOOP` | `frames=1056 actorNull=1 roomOk=1055 roomBad=0 extant=0 running=0 intro=0` |
| 客机 boss 帧新鲜度 | `framesAge=0.0`（帧到得了，不是丢包） |
| 夹具读数 | `cameraZoomMax=1 bossIntro=True bossFrameMax=2 mechReplicaId=1` |

**`framesAge=0.0` 与 `extant=0` 同时成立**是这一格的关键：0x70 帧到了、也是新的，
但主循环里没有一具能解析成 `enemyStates` 里的活体。

## 四、因此卡在哪

`TickBossSync` 的主循环（`src/EtgMultiplayerBosses.cs:797-800`）：

```csharp
if (!enemyStates.TryGetValue(frame.id, out state) || state.actor == null)
{
    bossLoopActorNull++;
    continue;
}
```

`extant.Add(frame.id)` 在循环体后段，所以解析失败就永远不进 `extant`，
后面对 `running` 的赋值也就不会发生，缩放写回那一行（`:928`）自然不执行。

而夹具的 `mech-transition` 是**单房间 staged**：机甲由 `AIActor.Spawn` 在
arena 里直接生成，走的是 0x10 敌人快照那条路，不是「玩家走进机甲房」。
原生 `MetalGearRatIntroDoer.PlayerWalkedIn`（`:75-80`）在真实跨房路径上才被调用。
⇒ 两端对「这是不是同一具」的 id 空间在这一窗里没有对齐过。

**这不是产品缺通道，是夹具没有复现跨房进入。** 与上一轮 #95 N2 的
`fixture:staged-same-room` 是同一个根因，只是这次具体到了 id 解析这一步。

## 五、这一格的处理

本轮到此为止：

- 不因为 `cameraZoomMax=1` 就断言产品缺镜头同步（通道在、字段在、写回也在）；
- 也不因为通道在就勾这一格（窗口里确实没读到接管）。

#95 N3 客机侧仍是 **UNCOVERED**，但描述要更正为：
「夹具没有复现真实跨房进入，0x70 的 boss 帧 id 与客机 `enemyStates` 对不上」。

## 六、#95 整体仍 0/4

| 子项 | 状态 |
|---|---|
| N1 入场（主机） | 成立 |
| N1 客机侧 | 不可归因（单房间夹具） |
| N2 附属对象 | 成立（0xAD 镜像 12 个变化点） |
| N3 转阶段（主机） | 成立（Punchout 六对象） |
| N3 客机镜头 | **本轮查明卡在夹具的跨房复现，不是产品缺通道** |
| N4 死亡演出 | 成立（`death` + 两具部件死亡剪辑 + 播完退休） |
| 客机跨房接管 | 仍缺 |
