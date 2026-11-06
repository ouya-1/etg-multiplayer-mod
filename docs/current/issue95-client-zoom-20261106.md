# #95 N3 客机镜头跟随：成立；此前读不到是我的量具写反了（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、连续两轮的错误读数

我连着几次读到客机 `zoomMax=1`，先记成「夹具缺跨房」，再记成「闸门恒假」，
最后记成「三段已通、缩放缺读数」。

**根因是我自己的量具方向写反了**：

```csharp
// 原来
if (camera.OverrideZoomScale > ratClientZoomMax) ratClientZoomMax = camera.OverrideZoomScale;
```

原生推近镜头是把 `OverrideZoomScale` 往**小**调——`MetalGearRatIntroDoer.ModifyCamera(true)`
设的就是 `0.66f`（`decompiled/MetalGearRatIntroDoer.cs:158`），拉远才回 `1.0`。
取最大值时 `0.66` 永远输不过初始的 `1.0`，读数恒为 1。**产品一直在推，是量具看不见。**

## 二、两处修正

**① 夹具量具取最小值**（`tests/RealPlayBossPresentationRatCase.cs`）：

```csharp
if (ratClientZoomMin < 0f || camera.OverrideZoomScale < ratClientZoomMin)
    ratClientZoomMin = camera.OverrideZoomScale;
if (camera.OverrideZoomScale > ratClientZoomMax) ratClientZoomMax = camera.OverrideZoomScale;
```

两个都记：`zoomMin` 是「推得最近」，`zoomMax` 留给「有没有被拉远过」。

**② 产品加一条有界诊断**（`src/EtgMultiplayerBosses.cs`，无行为改动）：
在写回镜头缩放的那两行之后记一条 `BOSS-ZOOM-WRITE`，只在值变化时打、上限 32 条。
`BOSS-LOOP` 是 1 秒节流，覆盖不了入场那几百毫秒的窗口。

## 三、窗口 `rat95-zoommin-20261106`

```
RAT-ANALYSIS verdict=PASS failures=0

夹具读数   zoomMin=0.660000026226044   zoomMax=1   bossIntro=True
产品日志   BOSS-ZOOM-WRITE id=1 target=0.660 current=0.660 now=0.00
```

两条独立证据指向同一件事：**客机确实把主机的 0.66 写进了镜头**。
`target` 与 `current` 都是 0.66，说明写的是主机读数，不是本端自己算的。

## 四、N3 客机镜头现在成立

整条链路四段全部有读数：

| 段 | 证据 |
|---|---|
| 0x70 包通道 | `bossRx=acc:382/stale:0/bad:0` |
| 客机 id 解析 | `extant=1` 出现 17 次 |
| 客机入场分支 | `running=1` 出现 7 次 |
| 客机缩放跟随 | **`zoomMin=0.66` + `BOSS-ZOOM-WRITE target=0.660`** |

判据 `the client followed the host's camera zoom-in (MGR ModifyCamera sets 0.66)` 通过。

## 五、仍然不成立的部分

客机**跨房接管**本身仍缺：`WarpToPoint` 传送全部玩家、`TransformToDestroyedRoom` 改房间、
`Instantiate(PunchoutMinigamePrefab)` 起拳击——这三件是权威写，客机按设计不跑。
镜头跟随成立不改变这一点。

## 六、#95 的子项分布

| 子项 | 状态 |
|---|---|
| N1 入场（主机） | 成立 |
| N1 客机侧暗房 | 成立（`darkSeen`/`0.10`/`darkEndFrame`/`ambientAfterEnd=1`） |
| N2 附属对象 | 成立（0xAD 镜像 12 个变化点） |
| N3 转阶段（主机） | 成立（Punchout 六对象、`IntroState`、1.6 缩放、退场归还） |
| N3 客机镜头 | **本轮成立**（`zoomMin=0.66`） |
| N4 死亡演出 | 成立（`death` + 两具部件死亡剪辑 + 播完退休） |
| 客机跨房接管 | 仍缺（权威写，设计边界） |

**#95 仍 0/4**：整票四个子项是入场/战斗/转阶段/退场的完整链路，「战斗」与「跨房接管」
仍没有客机侧证据。但 N3 客机镜头这一格从「缺读数」翻成成立。

## 七、教训

「量具看不见」和「产品没做」在读数上长得一模一样。这一条在 #93 N4 上已经犯过一次
（读 `part.source` 而不是 `part.sprite`），这次是第二次（读最大值而不是最小值）。
下次遇到「主机有、客机没有」的读数，先确认量具的方向与语义，再往产品上归因。
