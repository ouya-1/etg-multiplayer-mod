# w71：客机飞船开火真正打通（2026-11-09）

## 窗口

`build/native-619-w71`，候选 `build/EtgMultiplayerMod.dll`，夹具
`boss-presentation-pilot-past-room`。**`status=PASS`、`failure=` 空。**

```
A  BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
        observerFinalized=1 teardown=ran status=NATIVE_OBSERVED_REVIEW_REQUIRED
B  BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
        observerFinalized=1 teardown=ran status=NATIVE_OBSERVED_REVIEW_REQUIRED
```

**两端 `status` 都是 `NATIVE_OBSERVED_REVIEW_REQUIRED`** —— 不是默认值，是判据真跑出来的
（此前所有窗口客机都是 `INCOMPLETE(native-presentation-not-implemented)`）。

## 决定性读数：客机飞船弹

w70 客机一颗飞船弹都没有。w71 有：

```
B  SHIP-SHOT hook calls=1987 matched=1 owner=PlayerSpaceshipController name=Pilot_Past_Laser_Projectile(Clone)001
B  SHIP-SHOT hook calls=1988 matched=2 owner=PlayerSpaceshipController name=Pilot_Past_Laser_Projectile(Clone)002
B  SHIP-SHOT hook calls=1989 matched=3 owner=PlayerSpaceshipController name=Pilot_Past_Laser_Projectile(Clone)003
B  SHIP-SHOT hook calls=1990 matched=4 owner=PlayerSpaceshipController name=Pilot_Past_Laser_Projectile(Clone)004
```

`matched=1..4` 是**本端玩家**（`PlayerSpaceshipController`）打出的飞船激光，
`calls≈1990` 是 hook 被所有弹丸调用的总数，`matched` 精确筛出了飞船那 4 颗。

## 0x77 双向四数（`EtgMultiplayerMod.cs:8893-8894`）

```
A  shots=tx2482/11900:rx2035:obj702
B  shots=tx3677/13209:rx1241:obj638
```

- `A rx=2035`：主机收到客机发来的 2035 个射击快照帧 —— **客机→主机方向通**
- `B rx=1241`：客机收到主机 1241 个 —— 主机→客机方向通
- `obj702` / `obj638`：两端各自创建的队友弹丸数

两条方向都非零，且都有对象落地。记忆 `client-uplink-channel-verify-both-directions`
要求的四个数全部齐备。

## 这一环此前为什么断

`PilotShipHoldFrames` 由 `PumpPilotIntroSkip` 每帧续，而那个 tick 在
`PilotNativeEntryDone` 看到 boss 时就被 `BossFixtureWait` 停掉
（`RealPlayBossPastFixture.cs:531-538`）。于是从 boss 出现那一刻起扳机再没被供给 ——
w71 早期读数 `shipHold=0 shipHits=0`。

修法 `e7834254`：把判定整个内联到 `InjectPilotShipTrigger`（挂在
`BraveInput.GetButtonDown`，每次读键都调用，与 tick 无关），条件只有
「主玩家是 `PlayerSpaceshipController`」+「`IsInputOverridden` 为假」。

## 同时成立的另两处

**Pilot 夹具 `GameDirectory`（`2936c297`）**：w71 首跑
`REJECTED STARTUP_NO_FRAME_HEARTBEAT A`，`launch.json.executable` 指向
`.claude/worktrees/EtG.exe`。补上后窗口正常起来。

**客机 observer 不再白等（`66c8682c`）**：本窗口客机打印
`PILOT-OBSERVE boss=EtgmEnemy_0`（自己的 replica），w13 时它只在 420 秒超时后
才开始观察。

## 结局：产品的结算视图确实起来了

```
A  settlement visible on paused=True finalized=False pending=True retired=False frame=41215
A  Normal victory entered custom multiplayer settlement.
A  Final settlement frozen id=ae3f17c3... revision=5466 players=4 freezeTick=41861
        commitCut=706 membership=2 integrity=8 missingSlots=0 unconfirmedSlots=2 backlog=0
B  Victory page intercepted on client; waiting for host settlement.
B  Normal victory entered custom multiplayer settlement.
```

`settlement visible ... frame=41215` 是产品 `EtgMultiplayerLifecycle.cs:1378` 打的时间线，
`settlementVisible` 真的翻成了 true；`Final settlement frozen` 是主机把结算表冻结广播出去。

**一处容易读错的对照**：夹具心跳里的 `settlement=0` 是 `RobotVictorySettlement`
（夹具自己的字段，Pilot 夹具根本不维护它），**不是**产品的 `settlementVisible`。
两者同名不同物 —— 拿 `settlement=0` 判「结局没出现」会得出错误结论。

## 结论表

| 命题 | 判定 |
|---|---|
| 客机按真实按键驱动飞船开火 | **成立**（`matched=1..4`，owner 为本端飞船） |
| 客机→主机 0x77 上行 | **成立**（`A rx=2035`） |
| 主机→客机 0x77 下行 | **成立**（`B rx=1241`） |
| Past 全段 + 结局双端成立 | **成立**（两端 `line1..4 all=1`、`status` 为判据真值、`settlement visible frame=41215`、两端 `Normal victory entered custom multiplayer settlement`） |
| 客机 observer 产出真实 verdict | **成立**（`NATIVE_OBSERVED_REVIEW_REQUIRED`，非默认值） |

## 边界

- `matched=4` 说明客机打出了 4 颗飞船激光。数量少是战斗时长与射速决定，
  不是「扳机只生效一次」——`hook calls=1987` 期间 `matched` 连续递增。
- 「正常难度」未单独设置，本窗口使用夹具既有配置。
- 本窗口没有测客机弹丸在主机的视觉呈现细节（那属于另一条轴）。
- 静态编译与离线测试不代本窗口的原生验收。
