# 票收口 O 轮 — 客机冻结的跨票影响、六维度缺口、弹幕票推进（2026-10-18）

## 一、最重要发现：客机时标冻结是**跨票的通用产品缺陷**，不限 boss

`#58`（SkyRocket 弹幕票，**非 boss 票**）实机时客机整机卡死：

```
B/realplay.log 末尾：  7.06 CHECK True native entrance registered
                       7.06 WAIT native floor 1        ← 之后无输出
A/realplay.log 同期： 33.25 → 33.96                    ← 主机跑完换层与竞技场设置
B/frame-times.tsv：   185帧 7.838ms | 186帧 9.451ms | 187帧 1935.684ms | 再无线
B/frame-heartbeat.txt：187（停住）
runner.log：FRAME_HEARTBEAT_STALLED B
```

⇒ 客机第 187 帧耗时 **1935ms** 后心跳停死。根因同 #78：
`TickBossSync` 早退（`CanCreateEnemyDummies()` 为假）位于唯一解除点之上，
而该函数在**读盘/换层**（`IsLoadingLevel`、`IsGenerating`、`pendingStartSeen`、
`followLoadTimer >= 0`）时即为假 ⇒ `Time.timeScale` 恒 0 ⇒ 客机冻死。

**意义**：这个缺陷影响的是**每一个原生双端测试**，不只是 boss 票。
未带该修复的工作树（w7w06 原状）会在换层阶段就卡死客机，
使任何票都拿不到有效读数 —— 这解释了此前多轮「客机读数全 0」的一部分现象。

修复：主仓库 `68a074b`（初版）+ `0c8a5f0`（去抖版，消除频闪）。

## 二、六维度客机同步：新建 #236

用户点名 boss 表现要按六维度确认客机同步。核查结果：**音效/音乐、附属对象、身体动画三项零票**。

| 维度 | 客机现状（实测） |
|---|---|
| 身体动画 | 缺：副本 `clip=king_idle` 全程不变 |
| 附属对象 | 部分：王座/侍从/影子有，**座上国王本体在对齐时刻缺失** |
| 粒子/拖尾/材质 | 未测 |
| 灯光/屏幕效果 | 未测 |
| 镜头/UI | 缺：客机**全屏入场演出未播**（t≈43.0s 主机全屏卡片+立绘，客机空房间） |
| 音效/音乐 | 缺：客机 `switchToBossMusicSeen=False`、无 `Play_MUS_Boss_Theme_Beholster`、无 `Play_UI_boss_intro_01` |

**音效根因（读码）**：产品唯一音乐模块 `src/EtgMultiplayerRoomMusic.cs` 只 patch
`NotifyEnteredNewRoom` / `NotifyRoomSuddenlyHasEnemies`；全仓库
`grep SwitchToBossMusic|BossMusicEvent|EndBossMusic src/` **零命中**。
客机 `musicEvent` 读到了事件名 ⇒ 不是 SoundBank 缺失，是**从未触发**。

**票面漏检**：#78 的全部音效断言都在 `ValidateHost`，
`ValidateClient` 里音效/动画/演出**一条断言都没有** ⇒ 客机完全没有 boss 音乐也会判通过。

## 三、弹幕票推进

按用户「先开几个弹幕票出去」的要求，核查后**不新开弹幕票** ——
已有 **51 张**弹幕票（多数 open 且带在途修复），再开重复票与目标（把未关闭票收成定状态）相反。
改为**核验并跑测已有票**：

| 票 | 夹具修复 | 我的核验 | 实机 |
|---|---|---|---|
| #58 SkyRocket | 两处：存活计数改用引擎返回的 GameObject；**客机侧改读副本表** | 自核通过 | **已跑两轮，退回修正** |
| #44 InstantDamageOneEnemy | 删重复 `oneFrameLife` 键（`Dictionary.Add` 重键抛异常） | 自核通过 | 待跑 |
| #70 Helicopter Lightning | `scriptCaptured` 锁存，出生快照不再被后续 tick 覆盖；删无效 `trueResidual=0` | 自核通过 | 待跑 |

### #58 实机两轮（本票第一次拿到有效读数）

**第一轮 `build/native58c`**（并入时标修复后）：卡死消失，两侧 `.ok` 齐全，
第一次拿到属于 SkyRocket 判据的读数。主机发出 **16 发真弹**（`FireRocket` 原厂路径），
`d7e241d` 的存活计数修复生效（修复前窗口读成 `no frame with a live rocket`，现在 695/1800 帧有活弹）。

**第二轮 `build/native58d`**（修客机侧存活计数后）：客机判据由 Failed 转 Passed：

| 客机判据 | 修复前 | 修复后 |
|---|---|---|
| `measured window contained frames with live rockets` | False，0/1791 帧 | **True，1089/1791 帧，峰值 12** |
| `an in-fire screenshot landed on disk` | False | **True** |
| `HARNESS-FAILURE` | 有 | **无** |

根因：`GatlingGullRocketLiveCount()` 只数 `gatlingGullRocketFlights`，
而**客机按设计不生成任何本地弹** ⇒ 客机该计数恒为 0。与先前 `flight.projectile`
**同一类错**：读了该角色上根本不存在的东西。提交 `54daf68`。

**仍未解决（退回修正的主因）**：主机侧 **54 条判据为 False**，其中：
- 16×3 条（`sprite=null width=0 height=0`、`damage=0`、`worldId=0`）已定位成因：
  `components=UnityEngine.Transform;SkyRocket` ⇒ 弹根节点无 Projectile（精灵在子对象），
  且 `sprite` 是在**生成钩子时机**读的，彼时 `SkyRocket.Start()` 尚未解析 sprite。
- 5 条聚合（升力曲线/悬停/降级精灵/爆炸/VFX）与 2 条轮次判据的**成因未定位**，如实记为待查。

## 三点五、#77 实机（boss 票，用户点名先跑）

| | A（主机） | B（客机） |
|---|---|---|
| 帧数 / 心跳末值 | 3606 / 3606 | 2433 / 2433 |
| p50 / p95 / p99 帧耗时 | 8.87 / 17.33 / 21.38 ms | 9.90 / 17.58 / 28.09 ms |
| 尾部帧耗时 | 17.0/16.7/16.7/16.5/16.9 ms | 17.0/17.0/21.2/11.2/16.8 ms |

⇒ **两侧都不再卡死**（客机换层冻结在本工作树已消除，`bossRx=acc:172`）。但本票判据
**一条都没跑到**：卡在 `BossIntroBulletKingInstance.cs:1217` 的前置 Wait
「产品先登记 Bullet King 的 `enemyStates` 条目」。
**修复前的 `build/native77` 报同一条失败** ⇒ 不是本轮引入，是本票既有缺口。

## 四、客机冻结修复的收口

- 主仓库 `68a074b` 是**无条件释放**版，会逐帧 End/Begin 交替 ⇒ **客机整屏频闪**（用户实机报告）。
- 去抖版 `0c8a5f0` 原先只在 `etgm-w7w17` 分支上。本轮已**并入主仓库**（`fc65ae1`）并 push。
  实测 `native78g`：`gateFrames=1701 / gateRescue=975`（非逐帧释放），`bossRx=acc:342`。
- 同步并入到缺该修复的工作树：`etgm-w7w19`(#80) `d3ebf71`、`etgm-w7w20`(#81) `ec41691`。
  两处均编译通过。

## 五、方法教训（写入记忆）

- **夹具 0 ≠ 产品 0**：判「产品没发帧」前必须先读产品 `etgm_logs/etgm_pid*.log` 的 `bossRx=`。
  `HandleBossState` 有两处裸 early return 不递增任何计数器，所以「三个 rx 计数同时为 0」
  **不能**推出「handler 没跑过」。
- **A/B 截图不能按序号配对**：两端 `requestUnscaledTime` 起点差约 11 秒（A 34.18s / B 23.51s），
  必须按时间配对（本轮 38 对，dt ≤ 0.35s）。按序号比会得出假的「客机丢了 boss」。
- **0.5s 间隔的截图看不到 60Hz 频闪**：证明频闪要用产品的门计数器
  （`gateFrames`/`gateRescue`），不能靠截图；截图只能证明「内容差异」。
- **「计数器恒 0」要问「这张表在该角色上存在吗」**：#58 连中两次
  （`flight.projectile` 在 A 侧不存在、`gatlingGullRocketFlights` 在客机侧必为空）。

## 六、清理

保留：`etgm-w7w17/build/native78c..78g`（boss 通路证据链）、
`etgm-w7w06/build/native58c..58d`（本票两轮读数）、`etgm-w7w16/build/native77a`、
`etgm-w7w19/build/native80a`。
`native78`/`78a`/`78b`、`native58b`、`native77` 为更早基线，下轮可删。
`.tmpgoal/` 为本轮临时区，收尾时清。

## 七、未覆盖

- 六维度只以旧王一轮取样，其它 23 个 boss 票未逐一核。
- #58 主机侧 54 条 False 中 7 条的根因未定位。
- #77 四段判据全部未跑到（被前置挡住）。
- #80/#81 本轮只编译通过，未跑实机。
- 客机全屏入场演出的产品实现未做（属 #236）。

