# #84 蛇发女妖 Gorgun/Meduzi 真实专属房夹具（2026-10-24 收口）

票：#84 [Boss表现] 蛇发女妖 Gorgun/Meduzi（本会话不重开、不改票面）；结果记录到父票 #315。
性质：tests-only 真实专属房夹具验证；**productAcceptance=false / issueClosureEligible=false**；不改 src、不部署、不建 Team、不开其他票。

lane：lane-84-gorgun  
最终窗口：build/lane-84-gorgun/native-gorgun-room-14  
一个 GO、一个窗口、无静默重跑。

## 1. 最终结论

夹具主链**已跑通**，A/B 四行均成立：

| 行 | A（authority） | B（client） |
| --- | --- | --- |
| ① 房间 | MeduziRoom01，bossPlacedCount=1 | 同 A |
| ② gather | present=2/required=2、phase2、boarded、boardings=1 | 同 A |
| ③ intro/card/bar | intro/card/bar 均观测 | intro/card/bar 均观测 |
| ④ health/death/room clear | healthZero=true（健康来源 health）、deathChain、roomCleared | healthZero=true（来源 death-remove）、deathChain、roomCleared |

**wrapper-result：** `status=NATIVE_OBSERVED_REVIEW_REQUIRED`，`fourLines.all=true`，`windowSeconds=85.9`，dungeonSha A=B=268572BE。  
`-AnalyzeOnly` 复判输出：`ANALYZE status=NATIVE_OBSERVED_REVIEW_REQUIRED all=True`。  
该状态是包装器的人工复核闸门，不是四行失败；四行证据已全部为 true。

### 客机第④条的口径

客机看到的不是本地生成 ghost，而是产品 `enemyStates` 里的 Meduzi 复制体（id=18，guid=c367…）。  
最终窗口 B 的实测过程：

- 战斗日志：`hp=57.1 max=975.0 alive=1 pos=(133.3,19.6)`
- 客机瞄准：`aim=(133.4,19.5)`，玩家 `(132.8,22.6)`，枪 `Mask_Gun 338`
- 随后复制体被产品移除：`client replica boss gone`
- B 收据：`healthZero=true, healthZeroSource=death-remove, deathChain=true, roomCleared=true, gunId=338`

所以客机 ④ 是**权威死亡/移除事件等价成立**，不是客机本地看到血条数字 0。  
`BossFrame` 明确拒绝 `frame.health <= 0f`（src/EtgMultiplayerBosses.cs:328），因此不能把“字面健康 0”作为客机唯一口径；收据保留 `healthZeroSource` 供审计。  
客机 `roomCleared` 也来自权威复制体消失，而不是本地 ghost 的 `IsCleared`。

## 2. 本次真正修掉的两个问题

### 2.1 客机拿错 boss：本地 ghost 不是复制体

早期客机用 `room.GetActiveEnemies()` 找 Meduzi，拿到的是 host 空间 ghost：

```
playerPos=(125.6, 28.2)
bossPos=(630.5, 528.7)      ← 本地 ghost
roomCenter=(130.0, 26.5)
```

于是客机：

- 血条一直是 975，不随 host 伤害下降
- 瞄准右上角，打不到房间里的真实 boss
- host 已经死亡，客机 ④ 仍为 0

修复：客机改为从产品 `enemyStates` 找匹配 guid 的 **复制体**，并优先观察它的 health/death；本地 ghost 只作为“复制体出现前”的 fallback。  
实现：`BossPresentationGorgunRoomEntryFindReplicaBoss()`。

### 2.2 客机瞄准点

最终客机用复制体的位置/精灵位置作为 aim point；复制体不在本房间时才退回房间中心。  
因此不再出现“始终朝右上角空放”的鬼影瞄准，也不是简单硬编码房间中心。

### 2.3 客机退出

客机在 host 退出后不再挂着等满 budget：

- 记录曾连上 host（`mySlot>0` 且 `peers>0`）
- 连续 2 秒 `peers==0` → 释放 trigger/forcedInput/aim
- 写 `client host closed; quitting peer`，走 probe 正常 Finish 退出

窗口 14 客机已自行退出，没有手工杀进程。

## 3. 主链（可复用到其他 boss）

### 3.1 换层

正常起局到第 1 层 ready → `FindRunElevator` 找到本层原生电梯 → A/B 到电梯平台 →  
platform-trigger 原生换层（floor counter 1→2）→ 第 2 层 ready。

不使用：

- pin / PriorFloorSelectedBossRoom
- LoadLevel / LoadCustomFlowForDebug
- 跨层 WarpToPoint
- `-StartFloor>1`

### 3.2 房间身份

- FLOOR_BOSS 房间
- 可读房间名 `MeduziRoom01`
- 原型放置 boss guid `c367f00240a64d5d9f3c26484dc35833`
- roomGuid `5f3b1549-226c-44a0-9fd8-744855045a89`
- fingerprint `BOSS/-/5f3b1549-226c-44a0-9fd8-744855045a89 at=107,10 dim=46x33`
- A/B dungeon SHA 相等（268572BE）

### 3.3 gather / intro / card / bar

- gather 走产品 `RealPlayBossRoomEntry.Gather`，只读 present/required/phase/boardings
- intro/card/bar host 看原生状态；client 读产品 `BossFrame` flags/phase/sprites
- A/B 都必须成立

### 3.4 战斗

- 武器：五层实机夹具同一把 `Mask_Gun 338`
- 玩家血量：只走 `RequestFixtureHealth()`，上限 100，不补血
- 触发：`CombatTrigger(true)` 原生按住，枪自身 cooldown 控制射速
- 移动：绕房间中心转圈，不跑地图边缘
- 客机：同一把枪，朝产品复制体瞄准
- 死亡/清房：host 权威；客机观察复制体 health/death/removal

### 3.5 判据

包装器固定四行，**A/B 双端都要成立**；不写 host-only：

- ① room
- ② gather（present==required、phase2、boardings==1）
- ③ intro/card/bar
- ④ healthZero / deathChain / roomCleared

## 4. 源码身份与证据

| 项 | 值 |
| --- | --- |
| 候选产品 DLL | local/issue4-20261024-051812063-3b802902/EtgMultiplayerMod.dll |
| 产品 SHA256 / bytes | 4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001 / 4,365,824 B |
| fixtureHash | 5CE67566F9FA17B56C8D8DF99183483E0E015D20EFA7C32A86E8F296C1C61961 |
| driver SHA256 | C244FFB019C880EA7DD2261138EE0C2770F06EFA3E5C5B20B4B8A8588CA66489 |
| wrapper SHA256 | 81879B365F1595B77481F1A063AA2843730921EDE5D06EFB5C03AD2C29A04289 |
| probe SHA256 | 43712B0E3AB4BBB8B5A84BE1573FAD4E718936F2CF223ABCE03B7C7A87DE38C9 |
| runner SHA256 | 6F39D8728E64A2540D2F471D3A7C62E4642F8E4B4E4520815D4FE165DFB344E8 |
| GO | tools/go_precheck.ps1 PASS（go-precheck-16.json） |
| 窗口 | 85.9 s，≤600 s |

证据路径：

- A 收据：build/lane-84-gorgun/native-gorgun-room-14/cycle-1/A/projectile-instance.json
- B 收据：build/lane-84-gorgun/native-gorgun-room-14/cycle-1/B/projectile-instance.json
- A/B realplay.log、player.log、BepInEx/LogOutput.log
- wrapper-result.json、result.json、launch.json、go-precheck-16.json
- room-view PNG（A/B）
- B 的复制体过程行：`client wait ... hp=57.1 ... aim=(133.4,19.5)`、`client replica boss gone`、`client host closed; quitting peer`

## 5. 与旧窗口的关系

窗口 1 是“host 直接 ApplyDamage + host-only ④”的旧夹具，不再作为验收。  
窗口 2–13 是排查过程（包括 1000 血违规、无移动、客机 ghost、host 退出不关等），均未作为最终验收；对应目录已清理，仅保留 abort 记录。  
本文件只以窗口 14 为最终证据。

## 6. 清理

- 清理前 `build/lane-84-gorgun` = **313,692,922 B**
- 清理后 = **7,645,473 B**
- 删除：compile-15/22、native-gorgun-room-1/11/13、cycle-1/inputs、插件/DLL 运行副本、frame-times/room-camera-gate、experience 目录、save 备份、旧窗口 wrapper 日志、旧 run 的 src 输入副本
- 保留：最终 A/B 收据、realplay.log、player.log、LogOutput.log、launch/identity、wrapper-result、result.json、go-precheck-16、room-view PNG
- 未动 local/、正式插件、游戏资源、存档或配置

## 7. 推广到其他 boss 的模板

建议抽共享壳，不要每个 boss 复制 1500 行：

```text
BossRoomEntryFixtureConfig
  Issue / Instance / Case
  BossGuid / RoomName / TargetFloor
  GatherBudget / IntroBudget / KillBudget

BossRoomEntryFixture（共享）
  Floor1Ready
  NativeElevatorDescend
  Floor2Ready
  RoomIdentity
  Gather
  IntroCardBar
  NormalGunKill
  DeathAndClear
  Evidence

BossRoomEntryPresentation（每个 boss 一个适配器）
  BossGuid / RoomName / TargetFloor
  该 boss 的额外表现观察
  该 boss 的死亡演出检查
```

每个新 boss 的落地清单：

1. 选定真实 boss 房，记录房间名、boss guid、目标楼层、seed 基线。
2. 包装器注册：instance、room、boss guid、transport、无 pin、无 `-StartFloor>1`。
3. `RealPlayProbe.cs` 加模式 dispatch；`run_real_play_probe.ps1` 加源文件。
4. 正常跑到目标层，原生电梯，不清普通房、不打下层 boss。
5. gather 走 `RealPlayBossRoomEntry.Gather`。
6. A/B intro/card/bar 都看。
7. `Mask_Gun 338` 正常枪击，玩家 `RequestFixtureHealth()` 100 血，不补血。
8. 客机从产品 `enemyStates` 找复制体，不用本地 `GetActiveEnemies` ghost 作 ④ 口径。
9. A/B 双端四行；客机不通过就如实 `UNOBSERVED`，不伪造 health 0。
10. 保留 A/B 收据、dungeonSha、fightSeconds、gunId、healthZeroSource。

## 8. 边界

- 不重开、不改 #84 票面；结果记录 #315。
- 不改 src、不部署、不建 Team、不开新票。
- 旧 Gorgun arena 的 `HealthHaver.ApplyDamage` 段不是本 room-entry 夹具；本驱动只通过原生枪械投射物造成伤害。
- 客机 ④ 使用产品复制体 death/removal 作为权威事件等价；不是客机本地血条数字 0。

## 9. 全程高频截图（2026-10-24 补充）

按用户要求，不再只抓战斗前 12 秒，而是 **boss 战斗全程 10 Hz** 抓 A/B，死亡后额外保持 4 秒；分析完成后删除 PNG，只保留 `index.tsv` 与 `analyze.json`。

实现：

- `tests/RealPlayCapture.cs` 增加 `BossShotsTick(room, seconds, hz)` 与 `BossShotsStop()`；原 20 Hz / 12 s 调用保持不变。
- room-entry 主机/客机战斗循环调用 `BossShotsTick(room, KillBudget+30, 10)`。
- `BossShotActor` 优先取产品 `enemyStates` 中离房间中心最近的 boss 复制体；本地 `GetActiveEnemies` ghost 不再作为截图对象。
- 客机终局循环结束后保持 4 秒抓图，覆盖 death/shatter 窗口。

窗口 18（同一候选、10 Hz）：

| 项 | A | B |
| --- | --- | --- |
| 帧数 | 298 | 298（1 缺失） |
| 截图窗口 | 57.1–86.8 s | 47.3–77.0 s |
| 最长相同 boss 裁剪 | 0 s | 0 s |

A/B 四行仍为 `all=true`，`ANALYZE ... all=True`。

截图分析发现：

- B 在 73.0 s 出现 `boss death show started via MeduziDeathController.OnBossDeath`，但同一帧 `client replica boss gone`。
- B 的 `index.tsv` 在 73.0 s 前仍是 `scream`/`idle_gun`，之后全部 `boss=none`；没有 `death` 或 `burst` 帧。
- 因此客机 **死亡演出/碎裂没有被画面覆盖**，不能把四行 PASS 写成“客机死亡表现完成”。

清理：

- `build/lane-84-gorgun`：**1,591,021,475 B → 669,553,829 B**。
- 删除 window 15/16/17/18 的 `boss-shots/**/*.png`；保留 `index.tsv`、`analyze.json`、A/B 收据与 realplay 日志。

产品 shatter 试验：

- 尝试在客机 `MeduziDeathController` 死亡回放中启用 animator 并在 death clip 后调用 `Shatter`；窗口 18 仍没有 `meduzi client shatter replay` 日志。
- 该 WIP 补丁保存在 `build/lane-84-gorgun/wip-meduzi-shatter.patch`，**未提交、未作为修复结论**。
- #84 的这一项仍开放：客机死亡演出与 corpse shatter 需要在产品层继续修，截图只能作为发现问题的辅助证据。
