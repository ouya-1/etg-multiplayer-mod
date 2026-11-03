# #84 真实 boss 房窗口跑通（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)

窗口 `native84room-20261104-120000`，走的是既有但一直没被跑过的
`tests/test_gorgun_room_native.ps1` + `-etgm-boss-room-entry` 路径：
**真实 2 层 boss 房**（`MeduziRoom01`），通过游戏自己的电梯下行 1→2，
不用 warp / LoadLevel / -StartFloor>1 / 清普通房。

## 四条验收线全部成立

```
status = NATIVE_OBSERVED_REVIEW_REQUIRED
fourLines.all = true
windowSeconds = 99.3

line1Room       A/B roomName=MeduziRoom01  bossGuidMatches=1  floor=2
line2Gather     A/B gathered=true present=2 required=2 boardings=1
line3IntroCardBar  A/B introSeen/cardSeen/barSeen 全部 true
line4Kill       A/B healthZero=true deathChain=true roomCleared=true
dungeonSha      A=268572BE  B=268572BE  equal=true
```

`transport = descend:warp-elevator`、`normalRoomsCleared = 0`、`floor1BossDefeated = false`，
即没有走违规捷径，也没有为了到 2 层去清普通房。

## 两个直接读数

### 1. kill cam 两端不对称（N4「死亡镜头」）

```
A  killCam = true     B  killCam = false
```

这里 `killCam` 的语义是「死亡后 8 秒窗口内，`MainCameraController.ManualControl` 是否曾为真」。
主机 true、客机 false —— 这就是 N4 那一格一直缺的**跨端不对称事实**。

它**不等于**「主机被 BossKillCam 接管」：上一轮已经证明主机在死亡阶段之前就已是 manual
（`preDeathManual=True`），所以 true 不能归因到 kill cam。能说的是：
**真实 boss 房里，两端在这段窗口上的镜头控制状态确实不同**，客机从未进入手动控制。

### 2. 真实 boss 房的清房确实发生

```
A/B roomCleared = true
```

这是「房内已无存活敌人」。**它不是门放行**——门放行是 `DungeonDoorController.IsSealed`
转假（`decompiled/DungeonDoorController.cs:462-484`），本路径没有采样它。

## 它推翻了我上一轮的一个判断

上一轮我在 ENTRANCE 夹具里加 `IsSealed` 采样，读到 `sealedSamples=0`，
据此写了「本夹具的门从不封印，出口门测不了」。**那个结论对 ENTRANCE 夹具成立，
但我说「需要真 boss 房夹具」时并不知道真 boss 房路径早就存在且能跑通。**
这条路径（`test_gorgun_room_native.ps1`）本轮第一次实际跑出完整四线。

所以「出口门要真 boss 房」这句话现在有了可执行的落地方式，不再是「做不了」。

## 这条路径现在还不能给 N1–N5 供数

真实 boss 房窗口写的是另一份**精简收据**：只含 `roomEntry`（room/gather/intro/kill），
没有 `crawl` / `waterHelper` / `light` / `children` / `replica` 那些表现采样。
所以本窗口把「进得去、打得死、清得掉」这条链证明了，
但**没有**回答水下通道、灯光、crawl 子对象、客机副本这些格。

要把那些接进来，得把表现采样挂到这条房间路径上——那是下一步的活，不在本窗口结论里。

## 一个流程瑕疵

运行时 wrapper 一度写 `INVALID(runner-exit-or-missing-receipt)`，
但收据其实齐全；用同一份收据 `-AnalyzeOnly` 复判即 `NATIVE_OBSERVED_REVIEW_REQUIRED`
`all=True`。原因是运行时判定早于收据落盘。判定结果以复判为准，原始 `INVALID` 已覆盖。

## 窗口

`build/native84room-20261104-120000`，99.3 s，两端 `status=PASS`。
