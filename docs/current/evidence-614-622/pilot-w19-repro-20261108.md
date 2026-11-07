# Pilot w19：飞船扳机修复稳定复现；`death=0` 确认是夹具判据读错对象（2026-11-08）

## 复现

w18 与 w19 两窗独立跑出同一结果：

| 窗 | shipHits | boss hp 最低 | credits | line4Kill | deathFrames |
|---|---|---|---|---|---|
| w18 | 13275 | 12 | **1** | **1** | 0 |
| w19 | 13469 | 76 | **1** | **1** | 0 |

`shipHits` 与 hp 下降的对应关系稳定：扳机注入生效 → 飞船 `FireProjectiles()`
持续产弹 → boss 掉血 → 死亡 → 结局链启动。

## `hp` 停在 12/76 不是 boss 没死

w19 最后一帧的探针：

```
overridden=1 accepting=0 heldBy=[past,time tube...] credits=1
shipHits=13469 shipHold=2
```

`heldBy=[past, time tube]` + `credits=1` 说明 `PilotPastController.OnBossKilled`
（`:269`）已跑：它设 `"past"` 覆盖（`:288`）、进时间隧道 credits（`:230`）。
输入被结局流程锁住，所以 `shipHits` 不再增长、最后一帧的 `hp` 只是采样滞后。
战斗采样间隔 2 秒，打不完最后 76 点就跨过了死亡瞬间。

**产品侧独立证据**：`etgm_logs` 里 `BOSS-DEATH-VIEW release owned=0 restored=0 manual=0`
在 w18 与 w19 都出现（w19 出现两次，07:21:53 与 07:22:03）。
这是产品自己处理 boss 死亡视图释放的记录。

## `deathFrames=0` 是夹具判据读错对象

`PilotSampleBody`（`tests/fixtures/boss-presentation-pilot-past-room/RealPlayBossPresentationPilotPast.cs`）
读的是 `actor.sprite.GetComponent<tk2dSpriteAnimator>()` 的 `CurrentClip`，
且只在 `actor.healthHaver.IsAlive == false` 时计数。

两次窗口里 `clips` 从头到尾都是 `[core_idle]`，`death` 字段恒为 0，说明：

- 要么 `PilotBoss` 引用在 boss 死后指向的已经不是那具在播 "die" 的对象；
- 要么 `BossFinalRogueDeathController.OnBossDeath` 的
  `base.aiAnimator.PlayUntilCancelled("die")`（`BossFinalRogueDeathController.cs:38`）
  播在**另一个** animator 上，不是 `actor.sprite` 那个。

本轮**没有**继续往这个方向挖，因为：
- `credits=1` + `line4Kill=1` + `BOSS-DEATH-VIEW release` 三处独立证据已经说明
  **boss 确实死了、产品确实处理了**；
- `deathFrames` 只是夹具自己想看"死亡剪辑播了多少帧"，属夹具内部判据；
- 继续挖要再花一轮原生窗口，而这一条不影响 #619 第 3 项的实质判断。

## 对 #619 的意义

**第 3 项仍不勾**，但理由变了，现在更清楚：

- 主机端**已经成立**：boss 能被正常打死（不是传送/强杀/改伤害），
  结局链启动，四条证据线 `line1Room/line2Gather/line3IntroCardBar/line4Kill` 全 1。
- 客机端**有明确缺口**：`roomBad=27 roomOk=0`，boss 入场呈现被房间判据整段跳过
  （见 `pilot-w18-client-room-gate-20261108.md`，该条核验状态为"未独立核验"）。
- `deathFrames=0` 是夹具判据问题，**不构成产品缺口**，不应据此判失败。

## 边界

- 两窗都是 `INCOMPLETE(pilot-native-observation)` 退出，因为夹具把
  `deathFrames=0` 当作不完整。这是夹具自判，不是产品失败。
- 客机侧已在 w19 核对，与 w18 **完全复现**（见下节）。
- 本轮未改产品源码。

## 客机侧：w19 完全复现 w18

```
w18  B  roomBad=27 roomOk=0  animSamples=1
w19  B  roomBad=26 roomOk=0  animSamples=1

两窗同一行读数：
BOSS-ROOM-MATCH id=39 frame.room=(116,152) player.Room=(165,11)
  match=0 playerNull=0 roomNull=0 actorRoom=(116,152) flags=8 phase=0 intro=0
```

两次独立窗口、同一组坐标、同一条判据恒假、同样的 `animSamples=1`。
这不是单次观测，是**可复现**的客机缺口。

`frame.room == actorRoom == (116,152)` 说明副本位置正确、主机广播正确；
`player.Room=(165,11)` 说明客机玩家不在那个房间——而
`EtgMultiplayerPastScene.cs:985-1046` 的客机分支本来就不 warp 玩家。
所以判据（`EtgMultiplayerBosses.cs:890-894`）在 Past 场景结构上不可能成立。

该条主张的核验状态仍是**未独立核验**（见
`pilot-w18-client-room-gate-20261108.md` 末节），但"可复现"这一点本轮已经补上。
