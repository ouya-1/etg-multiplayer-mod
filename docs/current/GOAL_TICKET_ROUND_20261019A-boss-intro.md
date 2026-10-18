# 客机卡顿主线 A 轮次记录（2026-10-19 凌晨）

范围：本文件只记录**本轮实际做过的测量与结论**。凡未测量的写"未验证"。
副线 B（历史跑测记录 → boss/小怪清单 → #143–#214 对照）见
`docs/current/enemy-native-presence-inventory-20261019.md`。

## 0. 冻结身份

| 项 | 值 |
| --- | --- |
| head | `7918b357b16074a41979a5a63d5cf1c896742179` |
| 候选 DLL（run1） | `7289B22536E152F34D80246D203709BAC82AF55D3F9B13B91992A4F0BCAE390D` |
| 候选 DLL（run2/run3） | `3CABA26659B4CE309E21A4E761C7BE6A2D6099529F19A94AD1B2F0CC5A26975E` |
| 夹具 | `tests/test_floor_progression_native.ps1`（run1 用 `-Floors 1 -Seconds 180`，run2/run3/run4 用 `-Floors 2 -Seconds 240`） |
| 命令原文 | `& ./tests/test_floor_progression_native.ps1 -ProductPath ./build/EtgMultiplayerMod.dll -Out build/<run> -Floors 2 -Seconds 240` |
| 编译 | `& ./build_and_run.ps1 -BuildOnly`（BUILD-OK NOT-DEPLOYED，未部署正式插件） |

## 1. 目标里的"最高优先前提"被实测推翻

目标文档写的判据是 `src/EtgMultiplayerBosses.cs` 那条 room 判据"一旦恒真 → 永不设 running"。
本轮把它量了出来（新仪器 `BOSS-ROOM-MATCH` / `BOSS-HOST-ROOM`，每帧精确计数打在 `[diag]`，
日志行按"翻转 + 每秒一条"有界输出）。

run3（`build/bossroom-run3-20261019-0240`）实测：

| 侧 | 行 | 值 |
| --- | --- | --- |
| 主机 | `native/A/player.log` `BOSS-HOST-ROOM` | `frame.room=(116,152) actorPosRoom=(116,152) hostPlayer.Room=(165,11)` → 随后 `(145,38)` |
| 客机 | `native/B/player.log` `BOSS-ROOM-MATCH` 前段 | `frame.room=(116,152) player.Room=(165,11) match=0 playerNull=0 roomNull=0 actorRoom=(116,152)` |
| 客机 | 同文件，玩家进入 boss 房后 | `frame.room=(116,152) player.Room=(116,152) match=1 ... flags=105 phase=1` |

结论：

1. `frame.room` 与主机 actor 实际所在房间**一致**（`actorPosRoom` 同值），不是错的房间；
2. 客机 `match=0` 只发生在玩家**还没进 boss 房**的时候，这是正确行为；
3. 玩家进房后 `match=1`，闸门打开。

因此"room 判据恒真/永不开门"这个前提不成立。此前"22 条采样 `intro=0` ⇒ 从未执行"是
**采样窗口错**：boss actor 从进层起就存在并被 10Hz 广播，玩家在其他房间清怪的那几分钟里
`intro` 当然是 0。

## 2. 客机 boss 入场流程确实执行（169/169 帧）

`build/bossroom-run3-20261019-0240/native/B/boss-shots/index.tsv`：169 帧，realtime
157.050 → 165.466（**8.42 s**），全帧常量：

| 字段 | 值 | 含义 |
| --- | --- | --- |
| `isBossIntro` | **1（169/169）** | `GameManager.IsBossIntro`，只有 `BeginClientBossIntro()` 会置真 |
| `inputOverride` | **1（169/169）** | `SetInputOverride("etgm-boss-intro")` 生效 |
| `timeScale` | 1.000 | 时间轴未冻结 |

⇒ `BeginClientBossIntro()` 不是"从未被调用"，而是整段 8.4 秒都在生效。

## 3. 真正的缺陷：客机 boss 本体从未进入"播放动画"状态

同一份 index，169 帧**全帧常量**：

```
spriteId=144  spriteName=gatling_gull_start_feathered_002
animEnabled=1  animPlaying=0  clip=none  clipFrame=-1
stateClipIndex=-1  stateFrameIndex=-1
bossX=638.13  bossY=673.69（不动）
```

- `spriteName` 是 GatlingGull **入场序列第 2 帧** ⇒ 本体贴片整个 8.42 秒钉在这一帧上；
- `animPlaying=0`、`clip=none` ⇒ 动画器处于"使能但没在播"的状态；
- `stateClipIndex=-1 / stateFrameIndex=-1` ⇒ **产品自己的副本动画状态没有有效 clip/frame**，
  即"主机到底发了什么"这一层就已经是 -1。

对照组：`build/gcpace-bossanim6-20261019-0212`（此前候选，DLL `709FF106…`）同一判据
167 帧 / 8.31 s，同样 `isBossIntro=1`、`spriteId=144` 常量、`animPlaying=0`、`clip=none`。
⇒ 这不是本轮新引入的，是既有缺陷。

补充观测（run4，`build/bosslayers-run4-20261019-0248`，boss 房外 102 条采样）：
`bodyOn=0`（主机报本体 renderer 关闭）、`fIntroSpr=0`（主机**没有**填 `introSprite`，
虽然 `gullFlags=8` 说明 `gull != null`）⇒ 主机侧 `GatlingGullIntroDoer.gullAnimator` 在这些时刻
为 null，客机因此拿不到入场替身的贴片。

## 4. `resync=3821` 归因（已独立复核）

报告：`docs/current/resync-attribution-20261019.md`。主协调复核了其中可机检的部分：

- `grep replicaBodyResyncs src/*.cs` 只命中 3 行（声明 `:3943`、自增 `:3865`、打印 `:7223`），
  **唯一自增点**属实；
- 判据 `:3854-3859`（`collisionChanged || bodyStale`，`ReplicaBodyResyncEpsilon = 1f/32f` 在 `:3945`）原文属实。

结论：`resync` 不是失步告警，而是"副本刚体位置只由 `Reinitialize()` 对齐"这一设计的每帧工作量计账。
量级：整进程 24.5 次/秒、有敌人区间 ≈1.0 次/秒/副本。**不能靠修 bug 降下来**；
要不要降是"命中盒容差 0.5 px → 1 px"的产品决定，未做。

## 5. 冻结成因取证：#241 的系统级解释**没有证据支持**

| 检查 | 结果 |
| --- | --- |
| `System` 日志 Event ID 26（应用被裁剪到页面文件），近 21 天 | **0 条** |
| `Microsoft-Windows-Resource-Exhaustion-Detector/Operational` | 仅 1001/1002 启停，**无 2004（裁剪）** |
| 采样时整机内存 | 总量 31861 MB、可用物理 17459 MB、可用提交 21274 MB |

⇒ 目前**没有任何系统级证据**支持"内存耗尽/换页"解释 81 秒整帧冻结。
**未验证**：冻结时段本身的 Available/Pages 序列**仍未取到**——本轮写的采样器（每 2 s 三次 CIM 查询）
在跑测重叠期负载过重，已主动停用，未产出序列。下一轮改用更轻的采样（单次查询、5 s 间隔、
或 `typeperf` 计数日志）在独立时段取数。

## 6. 夹具挡住了 #242 的验收观测（新发现）

run2/run3/run4 三连在客机侧抛 `COMBAT live native boss observed before first clear`
（`tests/RealPlayCombat.cs:1978`），run3 的抛点就在客机`match`刚变成 1 的那几帧之后。

矛盾点：同一时刻 `boss-shots` 连采 169–170 帧并且 `isBossIntro=1` —— 夹具自己的截图通道
认为 boss 在场，而 `CombatEnemies(room)`（`tests/RealPlayCombat.cs:287`）返回空，
于是 `clear` 条件成立、2 秒后 break、随后断言失败。

⇒ 这条断言在客机侧**当前不可用**，而它会恰好在 boss 窗口开端砍断跑测。
#242 的"改前后对比"必须先绕开它（或先修它的客机判据），否则每次跑测都拿不到完整 boss 窗口。

## 7. 本轮改动的性质

| 文件 | 性质 |
| --- | --- |
| `src/EtgMultiplayerBosses.cs` | **只加观测**：`BOSS-ROOM-MATCH`、`BOSS-LOOP`、`BOSS-HOST-ROOM`、`BOSS-ANIM`（采样点移到主循环，非 Gull boss 也覆盖）；`[diag]` 加 `loop/actorNull/roomOk/roomBad/animSamples`。另修正了一段自相矛盾的注释（行为不变） |
| `src/EtgMultiplayerMod.cs` | 沿用此前未提交的"复制体本地播放动画"改动（`liveAnim.Play` / 限流 `SetFrame`）+ `[diag]` 加 `animOn/nudge`；GC 节拍器停用注释 |
| `tests/` | 未改 |
| `docs/current/` | 本文件、`resync-attribution-20261019.md`、`enemy-native-presence-inventory-20261019.{md,json}` |

## 8. 未验证清单

- 客机 boss **入场替身**（`introSpr`）在 boss 房内是否 >0、是否逐秒变化：run4 的 102 条采样都在
  boss 房外（`introSpr=-1`），boss 房内的 169 帧通道当时还没上这一层字段。**未验证**。
- 非 Gatling Gull 的 boss：采样点已移到主循环，但本轮没有跑到 2 层 boss，**未验证**。
- 战斗期 >100ms 帧数 / p99 的改前后对比：**未做**（本轮没有可用的性能改动）。
- 冻结时段的内存/换页序列：**未取得**。
- `COMBAT live native boss observed` 断言在客机侧到底该判什么：**待定**。
