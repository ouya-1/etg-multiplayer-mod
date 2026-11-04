# #84 N5「出口」：真 boss 房封印已观测，放行未取到（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「血条/出口有通道；退场镜头/UI 周期待验」。

**这一格本轮不勾。** 下面是已经拿到的、和卡住的地方。

## 先纠正上一轮的判断

上一轮我在 **ENTRANCE** 房加 `IsSealed` 采样，读到 `sealedSamples=0`，
据此写「本夹具的门从不封印，出口门测不了」。**那只对 ENTRANCE 房成立。**

UnityPy 直读 `EtG_Data/StreamingAssets/Assets/shared_auto_001` 里 `MeduziRoom01` 的
`roomEvents`，只有两条：

```
condition=3 (ON_ENTER_WITH_ENEMIES) -> action=0 (SEAL_ROOM)
condition=2 (ON_ENEMIES_CLEARED)    -> action=1 (UNSEAL_ROOM)
```

（枚举顺序见 `decompiled/RoomEventTriggerAction.cs`、`RoomEventTriggerCondition.cs`；
`RoomHandler.IsSealed` 是公开属性，`decompiled/Dungeonator/RoomHandler.cs:352`。）

所以真 boss 房**确实会封印、也确实会在清房时放行**，这条路可测。

## 已经拿到的：封印那一半

窗口 `native84seal2-20261105-000000`（`productSha256 F227DC83…6BEC79`，95.7 s）：

```
A  roomSealSamples=3543  roomSealedFrames=3543  roomSealFrame=5061  roomUnsealFrame=-1
B  roomSealSamples=3444  roomSealedFrames=3432  roomSealFrame=3799  roomUnsealFrame=-1
```

两端都读到这间房进入封印并长时间保持——**「出口门通道存在且被走到」这一半成立**。

## 没拿到的：放行那一半

`roomUnsealFrame=-1` 有三层原因，我逐层查过：

1. **第一层是我的采样范围（已修）**：`SampleCrawl` 原先只在 `while (health.IsAlive)`
   循环里调用，而放行发生在 boss 死**之后**。已把采样接进死后的清房等待循环。
2. **第二层是等待窗口可能太短**：修完后还没跑成，无法判断这一段够不够。
3. **第三层是环境**：修完后连续 **4 次**运行（`seal3`/`seal4`/`seal5` 及一次重试）都卡在
   同一个故障上——floor-1 等待阶段出现 3.9–4.0 s 的 `FRAME-SPIKE` / `FOCUS-STALL`，
   随后 `runStatus=FAIL`，两端都不产出收据。这不是判据问题，也不是我的改动：
   同一路径在此之前已经多次跑通（`roomw5`、`tog`、`light` 都正常）。

   机器状态：物理内存 31.8 GB，空闲约 4.5 GB；等待后没有回升。

## 为什么不再继续重试

连续四轮同一个启动故障 ⇒ 按「两轮连续无进展即停」的口径停手，不做第五次盲跑。
也不去改 runner 的超时/重试参数来「绕过」——那会把环境问题伪装成判据通过。

## 要收掉这一格还需要什么

一次不被 floor-1 帧尖峰打断的运行，读出 `roomUnsealFrame > 0` 且晚于 `healthZeroFrame`。
代码路径已经就位，缺的只是那一次干净的窗口。
