# Pilot w18：飞船扳机修复成立，boss 被打死，结局链启动（2026-11-08）

## 修复验证

w17 挂 `BraveInput.GetButton` 无效（`shipHits=0`）。w18 改挂 **`BraveInput.GetButtonDown`**
（`BraveInput.cs:967`，有真实方法体、不会内联），这是
`PlayerSpaceshipController.HandlePlayerInput():315` 真正的射击门。

```
t+210s  combat=1  shipHits=0      ammo=80  hp=5200.0
t+240s  combat=1  shipHits=3525   ammo=80  hp=3792.0
t+270s  combat=1  shipHits=7352   ammo=80  hp=2460.0
t+300s  combat=1  shipHits=10851  ammo=80  hp=956.0
t+330s  combat=1  shipHits=13275  ammo=80  hp=12.0
```

**boss 血量 5200 → 12，`shipHits=13275`。** 飞船的原生射击分支被成功驱动，
子弹由控制器自己的 `FireProjectiles()`（`:96`）经 `bulletBank` 产出，
夹具没有直调任何攻击方法、也没有伪造弹体。

`ammo=80` 全程不变是**正确现象**：飞船不用 `Gun` 的弹药，
这也反过来印证了 w16 的 `playerType=PlayerSpaceshipController`。

## boss 死亡与结局链

```
372.18  PILOT-PROBE ... overridden=1 state=NoInput preventPausing=1
        shipHits=13275 heldBy=[past,time tube]
358.70  PILOT-OBSERVE heartbeat ... credits=1 settlement=0
330.26  SNAPSHOT role=A reason=sample-phase:death stage=combat
```

`heldBy=[past, time tube]` 与 `credits=1` 说明 `PilotPastController.OnBossKilled`
（`:269`）已经跑起来：设 `"past"` 覆盖（`:288`）、进入时间隧道 credits（`:230`）。
`PreventPausing=1` 是结局演出压输入，**不是战斗卡住**。

## 仍缺的读数

- **`death=0`**：死亡剪辑帧数仍为 0。`clips=[core_idle]` 说明观察器读的是
  `AIActor` 本体的 animator，而 H.M. Absolution 的死亡演出在
  `BossFinalRogueDeathController`（`BossFinalRogueDeathController.cs:43/57`）
  驱动的独立舰体对象上，不在本体的 `core_idle` 上。**判据读错了对象**，
  与 #93 高级体那次（`AdvancedDraGunDeathController` 把本体藏掉、
  改由 RoarDummy 播 death）是同一类错误。
- **`settlement=0`**：团队结算未采到，结局段还在跑（postKillHold=420s）。
- **客机侧探针仍未采**：本夹具所有 pilot 探针都硬编码 `if (role != "A") return;`，
  B 端只有一行 `PILOT-PROBE-EXIT role=B`。要验「双端」必须给 B 端加采样。

## 产品侧日志读数（A/B 两端）

```
A  PAST-SCENE tx=531523 rx=0      sources=28 views=0  controls=51
B  PAST-SCENE tx=0      rx=101786 sources=0  views=27 controls=0
A  07:06:39.328 BOSS-DEATH-VIEW release owned=0 restored=0 manual=0
```

**这不是缺陷，是 Past-Scene 通道的正常不对称形态**（我一度误读为「回传断了」，
在此更正）：

- 主机是权威方：`sources=28` 是它采集的场景对象，`tx` 持续增长 = 一直在发。
- 客机是消费方：`views=27` 是它持有的呈现视图数，`rx` 持续增长
  （94215 → 101786，每 5 秒约 690 字节），`tx=0` 因为它不需要回传。
- `rx=0` 是**主机**的收包计数——主机不消费客机的 Past 数据，这是设计如此。
- 客机 `rx`/`views` 在 07:07:22 后冻结，对应的是**客机进程被停止的时刻**，
  不是产品停摆。

`BOSS-DEATH-VIEW release owned=0 restored=0 manual=0` 是产品自己处理 boss 死亡
视图释放的记录，与 `credits=1` 互证。

## 边界

- **#619 第 3 项仍不勾。** 本轮打通的是「主机端能把 boss 打死并进入结局链」，
  这是必要但不充分的条件。第 3 项要的是「真实双端正常 Past 全段表现和结局成立」，
  客机侧一行读数都没有。
- `hp=12` 停在最后一帧是采样时点问题（采样间隔 2s），不是 boss 没死——
  `credits=1` 是它已死的直接证据。
- 本轮所有改动只在夹具：`fixture.json` 预算、identity 的 `killBudgetSeconds`、
  `GetButtonDown` 补丁、三个计数读数。产品源码未改。
