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
## 9. 更正（本轮内自查发现，2026-10-19 02:5x）

第 3 节里"`stateClipIndex=-1 / stateFrameIndex=-1` 是产品状态"这一条**读错了，撤回**：

- 夹具 `tests/RealPlayCapture.cs:182-183` 用 `Member<int>(state, "clipIndex")` 读字段，
  而产品里的类型是 `byte`（`src/EtgMultiplayerMod.cs:261`、`:713`）；
- `Member<T>` 是直接强转 `(T)field.GetValue(obj)`（如 `tests/RealPlayCoopTests.cs:202` 同形），
  `(int)(object)(byte)` 会抛 `InvalidCastException`，被 `RealPlayCapture.cs:187` 的 `catch (Exception) {}` 吞掉，
  于是两列保持初值 `-1`。

⇒ 那两列是**读数假象**，产品的副本动画状态在 run3 里**未知**。已把真实值加进 `BOSS-ANIM`
（`stClip=` / `stFrame=`，直接从 `EnemyState` 读 `byte`），由下一轮跑测取值。

本节之外的第 3 节结论仍然成立：`animPlaying=0`、`clip=none`、`spriteId=144` 是**直接读对象**得到的，
不受该缺陷影响。
## 10. run5：副本状态与动画器其实是好的，缺的是"可见性"

冻结身份：候选 DLL `811B1D813671B1E7BB61D38DDB8D4B1D6399B6330572E0E1DCD0535A9CEBBC95`，
run `build/bossstate-run5-20261019-0255`，同一夹具参数。

`BOSS-ANIM` 末 8 条（进 boss 房前后，`native/B/player.log`）：

| 字段 | 实测 | 说明 |
| --- | --- | --- |
| `stClip` / `stFrame` | **5 / 0..1** | 副本动画状态**有效**（与第 9 节撤销量对应：真值不是 -1） |
| `clip` / `frameIdx` | **`fire_right` / 0..1** | 复制体动画器**在播**，不是"没在播" |
| `sprite` | 92 ↔ 93 交替 | 贴片逐秒变化 |
| `animOn` | 1 | 动画器使能 |
| `bodyOn` | **0** | 主机 `flags & 4 == 0` ⇒ 本端把本体 renderer 关掉 |
| `introSpr` / `introOn` | 92 / **0** | 入场替身已创建，但主机 `flags & 16 == 0` ⇒ 不画 |
| `fIntroSpr` | 92 | 主机开始填 `introSprite`（run4 时还是 0） |
| `flags` / `phase` | 105 / 1..2 | bit0=入场在跑、bit3=Gull、bit5=枪、bit6=影子 |

⇒ **复制体动画通道本身没问题**：状态有效、animator 在播、贴片在变。
本轮能确定的可见性状态是"本体与入场替身都被关掉、只有枪与影子打开"，而这正好是入场 phase 1~2。
该窗口在 168 帧 boss-shots 后就因夹具断言中断（见第 6 节），所以**没有采到入场真正可见的那些 phase**。

### 与第 3 节的差异（未解决）
run3 的 169 帧窗口内 `animPlaying=0`、`clip=none`、`spriteId=144` 全常量；run5 同一位置却是
`clip=fire_right`、sprite 92/93 交替。两次都是"进 boss 房后极短窗口"，差别可能来自截到的是不同的
phase/帧段。**未验证**，需要完整 boss 窗口（不受断言截断）才能判定。

## 11. 下一轮的两个前置

1. **必须先让 boss 窗口完整**：`COMBAT live native boss observed before first clear`（`tests/RealPlayCombat.cs:1978`）
   在客机进 boss 房数帧内就抛，是 #242 拿"改前后对比"的硬阻塞。
2. 之后再谈动画要不要改：现有证据指向**可见性/flags 通道**与**10Hz 采样**，不是动画器没跑。
## 12. run9：找到并修掉真因——客机 boss 副本没有"唤醒"

### 12.1 真因（run8 的 COMBAT-ENEMY-SNAPSHOT 直接读出来的）

```
56.53 COMBAT-ENEMY-SNAPSHOT ... 1:EtgmEnemy_39 active=1 dead=0 gone=1 boss=1 parent=null posRoom=GatlingGullRoom05
```

boss 副本 `EtgmEnemy_39` **`boss=1` 但 `gone=1`**。链路：

1. boss prefab 带 `invisibleUntilAwaken`；`AIActor.OnEnable`（`decompiled/AIActor.cs:2052-2070`）在
   `!HasBeenAwoken` 时置 `IsGone = true`、`CollideWithOthers = false`、关 renderer；
2. `HasBeenAwoken => State != Inactive && State != Awakening`（`AIActor.cs:650`）；
3. 副本不跑原生 Awaken ⇒ `State` 恒为 `ActorState.Inactive` ⇒ `IsGone` 恒 true；
4. 原生退出条件是 `State == ActorState.Normal`（`AIActor.cs:1217-1226`：`CollideWithOthers=true`、
   `IsGone=false`、`invisibleUntilAwaken=false`），客户端从未走到；
5. 因此夹具 `CombatEnemies` 的 `IsGone` 判据把 boss 过滤掉 ⇒ 客机进 boss 房即被判"清房" ⇒
   断言 `COMBAT live native boss observed before first clear` 抛 ⇒ 每次跑测在 boss 窗口开端被砍断。

`src/` 里 `ActorState` 此前**零命中**（全仓 grep），即这条能力此前根本不存在。

### 12.2 修法（`src/EtgMultiplayerBosses.cs`，`TickBossSync` 客户端分支）

收到 `(frame.flags & 3) != 0`（主机那边已经在入场或已交战）的帧时：
`actor.State = AIActor.ActorState.Normal`，并把 `actor.IsGone` 清 false。不碰刚体（刚体碰撞归副本身体通道）。
新计数打在 `[diag]`：`awake=` / `goneClr=`。

### 12.3 前后对比（同夹具、同 head `7141ce6f`）

| 指标 | 修前 run8（DLL `811B1D81…`） | 修后 run9（DLL `5CB64F0B…`） |
| --- | --- | --- |
| 客机 boss 房 `COMBAT-ENEMY-FILTER` | `sawEnemy=0 bossesSeen=0 reject=gone:1551` | **`sawEnemy=1 bossesSeen=1 reject=gone:0`** |
| `[diag]` `roomOk`（room 判据成立帧数） | 0 | **341** |
| boss 房停留 | ~8.3 s（进房即判清房） | **55.8 s**（143.31 → 199.08） |
| 夹具结论 | `PROBE_FAILED B: COMBAT live native boss observed before first clear`（run2/3/4/5/6/7b/8 全中） | **`status=PASS`、`childExit=0`、`floors=2`** |
| boss 窗口截图 | 168~169 帧后被中断 | 150 帧、`errors=0`、12 s 预算跑满 |

### 12.4 boss 动画现状（run9，`native/B/boss-shots/index.tsv`）

- 入场窗口 143.320→155.213（11.89 s，150 帧）：`spriteId=144` **恒定**、`animPlaying=0`、`clip=none`、
  `isBossIntro=1`（147/150）。⇒ 该窗口内客机 boss 本体仍是静止贴片。
- 战斗期（同 run 的 BOSS-ANIM 末段）：`clip=fire_left / move_fire_south / hit_east`、`animOn=1`、`bodyOn=1`、
  `sprite=94/185/72/149/148` ⇒ **本体动画在战斗中正常推进**。
- 入场期 `fIntroSpr=0`、`introSpr=-1` ⇒ 主机没有下发入场替身贴片，客机没有替身可放。

⇒ 结论修正：#242 的"卡"**不是**"动画器没跑"，而是 (a) 副本没有被唤醒（已修）、
(b) 入场窗口内主机不下发 `introSprite` 且本体 `bodyOn=0`、客机无替代画面。
(b) 仍**未修**，也没有主机侧同窗口截图作对照（夹具只截 B 端）。
## 13. 更正（2026-10-19，用户追问后复核）：入场替身动画其实在跑，§12.4 的判据测错了对象

§12.4 写"入场窗口客机 boss 本体仍是静止贴片"，依据是 `boss-shots/index.tsv` 里 `spriteId=144` 恒定。
**那个字段取的是 `actor.sprite`（boss 本体）**，而 Gatling Gull 的入场期本体是**隐藏**的（`flags&4==0`），
屏幕上是另一具**替身**（`GatlingGullIntroDoer.gullAnimator.Sprite`）。所以那次度量测的是一个不在画面上的对象。

换成替身自己的读数量（同一 run，`native/B/player.log` 的 `BOSS-ANIM`）：

```
grep -h BOSS-ANIM build/bossawake-run9-20261019-0350/native/B/player.log | grep -o "introSpr=[-0-9]* introOn=[-0-9]*" | sort | uniq -c
    136 introSpr=-1  introOn=-1     ← 替身还没建立（入场前的大段）
      1 introSpr=12  introOn=1
      1 introSpr=127 introOn=1
      1 introSpr=130 introOn=1
      1 introSpr=143 introOn=1
      1 introSpr=9   introOn=1      ← 5 个采样 5 个**不同**贴片 id
      2 introSpr=92  introOn=0
```

⇒ 替身在 `introOn=1` 的 5 个采样里取了 5 个不同 sprite id ⇒ **客机的入场替身动画是在推进的**。
结论更正：#242 里"动画器没跑/替身从不重放"这条**不成立**；当前**没有**已证实的入场动画缺陷。

同一 run 的 `flags` 序列也支持这一点：

```
112 flags=8   phase=0     ← 入场前
  1 flags=105 phase=1 / 1 flags=105 phase=2   ← 入场开始，本体仍不画
  1 flags=123 phase=4
  1 flags=91  phase=7 / 10 / 12（共 4 条）    ← bit4=16 置位 = 替身 renderer 开
  2 flags=74 / 22 flags=78 phase=14
```

`flags=91 = 64+16+8+2+1`：影子/替身/gull/已交战/入场中 —— 替身这一段确实在画。

### 13.1 仍然没解决的（不许混为一谈）

- **非 Gull boss 的入场通道从未被观测到**：run9 / run11 / run12 / run16 / run17 的 `BOSS-ANIM` 全部只有 `id=39`
  （Gatling Gull），尽管 run16/run17 的 `PROGRESSION-FLOOR floor=2 passed=True`。夹具走进 2 层后就停在 240/700 秒，
  没走到 2 层 boss 房（`COMBAT-ROOM ... category=BOSS` 每轮只有 1 条），所以"2 层也卡"里的 boss 部分**至今零观测**。
- **入场期玩家控制权不对称**：客机 150 帧全部 `timeScale=1.000`、`inputOverride=1`；
  主机原生入场会把 `Time.timeScale` 压到 0。位移本身没有逐帧记录 ⇒ "客机入场时玩家能移动"**未验证**（只有 inputOverride 这个间接量）。
- **验收口径要改**：boss 动画的"每秒不同帧数 / 最长连续相同帧"必须对**替身**或屏幕区域取，
  不能对 `actor.sprite` 取（本轮就是这么错的）。
## 14. run20：首次观测到非 Gull boss —— 因为 `-Floors N` 只清 1..N-1 层的 boss

### 14.1 为什么之前 5 轮都只有 Gatling Gull

`tests/RealPlayFloorProgressionInstance.cs:1566-1580`：

```csharp
for (int floor = 1; floor <= floors; floor++)
{
    ...WaitFloorProgressionReady / Evidence / Exchange...
    if (floor >= floors) break;          // ← 1577：最后一层**不清**，只验到场
    yield return ClearFloorProgression(floor);   // :1579 这里才走 boss 房
}
```

⇒ `-Floors 2` 永远只打 1 层 boss；`-Seconds` 加到 700 也没用（run17 实测）。
**`-Floors 3` 才会走 2 层 boss 房**。这是本轮唯一需要的改动，不用改代码。

### 14.2 run20 读数（`build/floors3-run20-20261019-0900`，候选 `CBCC631D…`，`-Floors 3 -Seconds 240`）

```
PROGRESSION-ASSEMBLY-ROUTE floor=2 role=B approach=Boss Foyer (south) boss=MeduziRoom01 rooms=8
COMBAT-ROOM floor=2 step=9 name=MeduziRoom01 category=BOSS
native status=PASS  floors=3
```

`BOSS-ANIM` 首次出现两个 id：`id=18`（132 条，2 层 Gorgun/Meduzi）+ `id=39`（155 条，1 层 Gull）。

### 14.3 非 Gull boss 的客机动画（id=18）

- **23 个不同 sprite id**；clip 取值 `intro / idle_gun / spin / spin_charge / spin_out / dive / surface / eye / fire_right / fire_left`；
- `animOn=1` 且 `frameIdx` 取 13/5/4/2/1/7… ⇒ **客机本体动画在逐帧推进**；
- 入场期 `flags=71 = 64+4+2+1`（影子+本体画+已交战+入场中）⇒ **Gorgun 入场期本体是画出来的**，
  与 Gull 相反（Gull 入场期画替身、本体 `flags&4==0`）；
- `introOn=1` 采样数 **0**、`introSpr=-1`：Gorgun **没有**入场替身对象，符合预期——替身通道本来就是 Gull 专属
  （`src/EtgMultiplayerBosses.cs:208` `if (gull != null && gull.gullAnimator != null)`），不是缺陷。

⇒ 结论：**非 Gull boss 的客机动画与入场动画都是通的**（首次实测）。

### 14.4 仍然没有的对照

- 主机（A）侧从不打 `BOSS-ANIM`（logminer：全库 17 个含该行的 player.log 全在 `/native/B/`），
  所以"客机画得对不对"仍缺主机同窗口读数；
- `boss-shots` 只在 1 层 Gull 触发（212 帧，143.027..155.013），2 层 boss 没有截图；
  需要让截图通道对每层 boss 都开一次。

## 15. 直接 boss 夹具与客机镜头修复（2026-10-19 05:0x-05:2x）

### 15.1 新夹具：入口后直接到 boss 门

用户要求"进入 1 层后直接传送到 boss 房门口，然后进去打 boss"，不再用逐房间清场的长路线。
测试入口：`ETGM_DIRECT_BOSS=1`（仅夹具读取，产品无此开关），实现在
`tests/RealPlayFloorProgressionInstance.cs` 的 `RunDirectBossFloor()`：

1. `WaitFloorProgressionReady(1)`；
2. 取 `FLOOR_BOSS` 房与产品自己的 `BossAssembly.meeting` 点；
3. `WarpToPoint(meeting)`，然后走原有的 `AssembleBossDoor(boss, 1)`；
4. 原生产物按 `gate.landing` 把两端同时 board 进 boss 房，再 `WalkCombatRoom(boss, 1, 1)`。

命令原文：

```
$env:ETGM_DIRECT_BOSS='1'
& ./tests/run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived \
  -ProductPath ./build/EtgMultiplayerMod.dll -FloorProgression -ProgressionFloors 1 \
  -ProgressionSeconds 60 -OutputDirectory build/directboss-run35-20261019-0530 \
  -RoleCount 2 -DifferentCharacters -ClockSource product -CameraView native \
  -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 300
```

该夹具不写 floor progression 的完整 per-floor 收据；`run35` 在 boss 窗口之后因
`CombatDamageWaitHolds` 中止，**不是 PASS**。入场窗口的日志与截图完整，下面只用这一段。

### 15.2 观测：入场开始同步，镜头不同步

run35 墙钟：

| 事件 | 主机 A | 客机 B | 差 |
| --- | --- | --- | --- |
| `Boss boarding` | 05:21:25.976 | 05:21:25.994 | 18 ms |
| 入场起点 | `Boss assembly committed` 05:21:26.225 | `BOSS-CLIENT-INTRO-BEGIN` 05:21:26.333 | **108 ms** |
| 入场终点 | — | `BOSS-CLIENT-INTRO-END` 05:21:52.064 | 未取主机同刻 |

run32 逐秒截图（墙钟对齐，起始 `A_0001=05:14:37.271` / `B_0001=05:14:37.357`）：

| 墙钟 | 主机 A | 客机 B |
| --- | --- | --- |
| 05:14:37.27 | boss 房，`timeScale=0`，巢+枪 | 走廊，`timeScale=1` |
| 05:14:39.27 | boss 房巢中心 | 走廊，仍在“铅王的城堡主楼” |
| 05:14:41.28 | boss 房巢中心 | 走廊 |

同一时刻客机产品日志 `local=(117.4,165.5)`、`player.Room=(116,152)`、`BOSS-ROOM-MATCH match=1`
⇒ **玩家已经在 boss 房，镜头还在走廊**。

### 15.3 真因（代码级）

`src/EtgMultiplayerBosses.cs:355` 的闸门：

```csharp
if (!sessionStarted || !CanCreateEnemyDummies())
{
    ... // 3 秒救援后 EndClientBossIntro()
    return;
}
```

客机原生入场把 `timeScale` 压到 0 后，`CanCreateEnemyDummies()` 翻假 ⇒ 每帧在这里 return；
而写主机镜头的 `gm.MainCameraController.OverridePosition = running.camera`
在同函数后段。入场期间永远走不到，客机镜头停在第一帧的走廊位置。

另：run31 未加保护时，`BOSS-CLIENT-INTRO-BEGIN/END` 每 3.05 秒循环一次（3 秒救援把仍在进行的
入场掐断），画面反复回到入场开头；这是"客机完全不播 boss 动画"的直接原因之一。

### 15.4 改动

| 文件 | 改动 |
| --- | --- |
| `src/EtgMultiplayerBosses.cs` | 闸门关闭但 `clientBossIntro && HostBossIntroStillRunning()` 时**不再 return**，继续走客机分支（逐帧镜头/动画/血条）；新增 `HostBossIntroStillRunning()`；`BeginClientBossIntro/End` 加墙钟日志 |
| `src/EtgMultiplayerBossAssembly.cs` | boarding 时把 `OverridePosition` 与渲染相机 transform 一起落到 `gate.landing`，避免原生入场把走廊位置当演出起点 |
| `tests/RealPlayProbe.cs` | `ETGM_DIRECT_BOSS=1` 分支 |
| `tests/RealPlayFloorProgressionInstance.cs` | `RunDirectBossFloor()` |

### 15.5 修复后（run35，候选 `919C8247…`）

- 客机截图在同一墙钟进入 boss 房：`B_0040` 05:21:28.431 已是 boss 房；`B_0170` 05:21:35.253
  与主机 `A_0180` 05:21:35.235 都显示 Gull 展翅（**18 ms** 差）。
- 客机 `BOSS-CLIENT-INTRO-BEGIN/END` 各 1 次，未再 3 秒循环。
- `tests/analyze_boss_shots.py`（中央 480x270 裁剪）：

| 指标 | 主机 A | 客机 B |
| --- | --- | --- |
| 采样帧 | 239 | 228 |
| 每秒不同帧数 | 19–20 | **17–21** |
| 最长连续相同帧 | 0.09 s | **0.26 s** |

⇒ 客机 boss 动画已可见、逐秒在变；仍比主机多约 0.17 s 的最长静止，是不是网络/复制帧率造成**未验证**。

### 15.6 未验证

- run35 在 boss 窗口后中止，没有 boss 死亡/清房/退出的完整通过证据。
- 非 Gull boss（Meduzi/Gorgun）未用该夹具跑到；`-Floors 3` 的旧路线才有 2 层。
- 客机 `timeScale=1.000`、主机 `timeScale=0.000` 仍不对称；内容在墙钟上接近，但时间轴语义未统一。
- 客机掉帧（用户报"受击明显掉帧"）未在本轮测量。



### 15.7 run37：抬血后打到 boss 死亡

夹具在 direct 模式调用 `RequestFixtureHealth()`（1000 HP，伤害/碰撞/权限不变）后，两端都打完 Gull：

- A：`BOSS-GULL close ... death=True`、`CHECK True COMBAT native room clear flag`、`PASS real play`；
- B：`BOSS-GULL close ... death=False`、`CHECK True COMBAT native room clear flag`、`PASS real play`；
- 但 wrapper 最终 `status=FAIL / RUNTIME_EXCEPTION A`（A 在 PASS 之后退出异常），**不算完整夹具 PASS**。

`RunDirectBossFloor` 另外放宽了 direct 模式的 `sawInsideMeetingCircle` 观测：host 可能在夹具采样前就 commit
（run36 `failing=meeting`，但 `phase=2 present=2/2 boarded=True intro=True`）。phase/landing/boarding/intro
仍由 `BossAssemblyHandshake` 要求。


## 16. 客机音频 PostEvent 快路径（2026-10-19 05:3x）

`src/EtgMultiplayerAuthoredAudioCapture.cs` 的 `PostAuthoredAudio` 原先在客机也继续执行：

- `CaptureAuthoredAudioOrigin()`（客机恒 default，但仍调用）；
- `CaptureAuthoredAudioEnemyOwner()`（遍历全部 `enemyStates`）；
- `CaptureAuthoredAudioEmitterOwner()`（必要时 `AddComponent`）；
- `AuthoredAudioJournal.Reserve()`。

客机不产生 authored audio；这些工作对客机没有语义。受击/密集弹幕时同帧几十次 `PostEvent`，
正好对应用户"客机受击明显掉帧"。已加客机快路径：隔离源仍返回 0，其余直接原生 `PostEvent` 后返回。

run38（`build/audiofast-run38-20261019-0545`，候选 `8B7DD4BE…`，direct-boss 夹具，1000 HP）：
- wrapper `status=PASS`、`failure=""`；两端打完 Gull。
- 入场起点 host commit 05:29:44.943 → client BEGIN 05:29:45.114（171 ms）。
- 客机 `FRAME-STATS` 末窗：p99 **99.20 ms**、over100 37/4096；run37 同夹具 p99 96.93、over100 26/4096。
- 客机 `AUDIO-HOOK` 仅 1–9 calls/10s ⇒ 该窗口音效密度太低，**测不出快路径的收益**；密集战斗未验证。

⇒ 快路径是减少每事件开销的确定性改动，但本窗口没有可测帧耗时改善；不能声称"受击掉帧已修"。

## 17. 密集战斗 A/B 未成立（run39）

`ETGM_AUDIO_FAST=0` 可在同一候选里关掉客机音频快路径（仅测试 A/B）。
run39（`build/combat-audio-off-run39-20261019-0555`，候选 `2228E096…`，`-Combat -FloorCount 2`）在 113 s 因
`Combat bot downed; survival not passed` 中止，未进入 boss/高密度段：

- 客机 `AUDIO-HOOK` 仅 2–5 calls/10s；
- 客机 `FRAME-STATS` p99 20.05–71.47 ms、over100 **0**；
- 没有可比的 on/off 窗口。

⇒ 音频快路径在密集战斗中的收益**未验证**；当前 `-Combat` 夹具的 bot 存活不足，先要解决/绕过 bot 倒地才能做 A/B。

## 18. run40：抬血后仍未到密集段

`ETGM_FIXTURE_HEALTH=1` 只对 `-Combat` 抬血 1000；run40
（`build/combat-health-run40-20261019-0600`，候选 `2228E096…`）跑到 154 s 时因`Combat walk fallback exhausted`（Castle_Monicas_Apartment_001 → Castle_Hub_003）中止，仍未进入 boss/高密度段：

- 客机 `FRAME-STATS` 末窗 p99 **101.33 ms**、over100 **44/4096**；
- 客机 `AUDIO-HOOK` 仅 **1 call/10s**。

⇒ 抬血没有解决夹具的导航中止；音频快路径 A/B 仍无法在该夹具上成立。

## 19. 手持武器消失：generic hide override（2026-10-19 06:2x）

用户报告："自己视角武器开枪后，手持武器就消失了。"

代码链：

1. 原生死亡路径 `PlayerController.HandleCoopDeath` 调 `ToggleGunRenderers(false, "")`（`decompiled/PlayerController.cs:4643`），
   空 reason 走 `m_hideGunRenderers.ClearOverrides()` + `SetOverride("generic", true)`（`decompiled/PlayerController.cs:7565-7579`）。
2. `OverridableBool.Value` 只要有任意 override 就取反（`decompiled/OverridableBool.cs:17`），
   于是 `value2 = !Value` ⇒ 枪 renderer 关闭（`:7580-7587`）。
3. 产品复活路径 `RestoreCoopPlayerNative` 只调 `ToggleGunRenderers(true, CoopDownInput)`，
   它只删 `CoopDownInput` 这个键，**不会删 generic** ⇒ 复活后枪/手仍然隐藏。

修复：`src/EtgMultiplayerLifecycle.cs` 在恢复 `CoopDownInput` 之后追加
`ToggleGunRenderers(true, "generic")` / `ToggleHandRenderers(true, "generic")`，只清 generic，
不动 bullet veil / katana / demon face 等其他 reason。

候选 `D41E24DA…`，`build_and_run.ps1 -BuildOnly` BUILD-OK。
**未实机验证**：没有现成的"客机倒地→复活→开枪"夹具；需要下一次实机按这个路径复现并截图前后对比。

## 20. 客机移动中受击专项场景（run44，2026-10-19 07:0x）

在已关闭票的 Shotgrub 弹幕夹具（`RealPlayShotgrubManAttackInstance.cs`）上加 `ETGM_HURT_MOVE=1`：

- 本端玩家用 `forcedInput` 连续移动（不是每帧瞬移），仍留在原始 volley 瞄准线附近；
- 1 Hz 截图：`hurt-move-<role>-NNN.png`；
- 额外 2 只 Shotgrub（AI 关闭）与 3 只真实 `MinorBreakable`（Default Pot Blue）克隆；每 3 秒 `Break()` 一只；
- 每 2 秒对本端玩家调用一次原生 `ApplyDamage(0.5)`，记录下一帧耗时/GC/heap。

命令原文：

```
$env:ETGM_HURT_MOVE='1'
& ./tests/run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived \
  -ProductPath ./build/EtgMultiplayerMod.dll -ProjectileInstance shotgrub-grub-wiggle \
  -ProjectileInstanceArena -ProjectileSeconds 30 -ProjectileCount 6 \
  -ProjectileObservation Performance -ProjectileFrameRate 60 \
  -OutputDirectory build/hurtmove-run44-20261019-0700 -RoleCount 2 -DifferentCharacters \
  -ClockSource product -CameraView room -GraphicsBackend native -GraphicsThreading default \
  -ScreenshotCapture unity -TimeoutSeconds 400
```

run44 `status=PASS`。客机 `HURT-MOVE hit`：

| 次序 | 下一帧 ms | gc | heapDelta |
| --- | --- | --- | --- |
| 1 | **543.17** | **1** | **+48,500,736** |
| 2 | 17.27 | 0 | +1,642,496 |
| 3 | 16.08 | 0 | +1,658,880 |
| 4–12 | 15.66–17.05 | 0 | +0.04–1.67 MB |

主机同场景第 1 次：

| 次序 | 下一帧 ms | gc | heapDelta |
| --- | --- | --- | --- |
| 1 | 16.84 | 0 | +1,286,144 |
| 2–8 | 13.71–19.62 | 0 | +0.008–0.135 MB |

⇒ 客机**第一次**受击触发了一次 GC（543 ms、48.5 MB），后续受击 16–17 ms；主机第一次也只是 16.8 ms。
这与"主机受击不卡、客机受击卡"一致，但当前证据只覆盖**每次场景的第一次**。48.5 MB 的具体分配者**未定位**。

截图：`build/hurtmove-run44-20261019-0700/B/hurt-move-B-005.png`、`...-B-015.png`（可见 2 只额外 Shotgrub、密集弹幕、3 只蓝 pot）。

## 21. run48：30 怪 + 100 破坏物 + 玩家射击（2026-10-19 07:5x）

`build/hurtmove-run48-20261019-0805`，候选 `D41E24DA…`，`-ProjectileCount 6 -ProjectileObservation Performance`，`ETGM_HURT_MOVE=1`，wrapper `status=PASS`。

场景内容：

- 两端各 30 只真实 Shotgrub（AI 关闭，仅视觉/组件负载）；
- 两端各 100 只 `MinorBreakable` 克隆（Default Pot Blue），只在主机 `Break()`；
- 本端玩家 `forceFire=true` 持续射击（截图可见蓝色玩家弹幕）；
- 1 Hz 截图 30 张/端。

客机 `HURT-MOVE hit`：

| 次序 | 下一帧 ms | gc | heapDelta |
| --- | --- | --- | --- |
| 1 | **571.33** | **1** | **+31,510,528** |
| 2 | 16.59 | 0 | +1,683,456 |
| 3–… | 16.2–17.0 | 0 | +1.6 MB 级 |

主机第 1 次：`20.49 ms / gc=0 / +1,241,088`。

### 破坏物同步：用户指出的问题成立

产品环境索引只登记原生对象：

```
ENV-PROBE floor=1 minor=12 [Pink_bench_001(Clone), Default Pot(Clone), Default Barrel, Default Urn(Clone), Default Barrel Undecorated, Default Pot Blue(Clone)]
```

100 只测试 pot 克隆不在 `minor` 索引里；主机 `Break()` 后不断出现：

```
ENV-MISS id=… kind=1 src=state ledgerDestroyed=1 listLive=112
```

⇒ 这 100 只 pot 是**本地负载**，不是同步证据；主机碎了客机不会跟着碎。用户判断正确。
要测同步只能使用原生 12 只（或原生房间本身更多的对象），不能把本地克隆算进同步。

### 仍成立

- 客机第一次受击 571 ms + GC，主机同次 20.5 ms；后续客机 16–17 ms。
- 30 只额外怪与 100 pot 都只是测试夹具负载，不是产品实际同步出的实体。

## 22. run54：30 只怪同时攻击的卡顿归因（2026-10-19 09:2x）

`build/hurtmove-run54-20261019-0920`，候选 `D41E24DA…`，wrapper FAIL（Shotgrub 观察断言），但卡顿窗口完整：

| 指标 | 主机 A | 客机 B |
| --- | --- | --- |
| p99 | 53.32 ms | **181.35 ms** |
| >100 ms | 24 / 3756 | **114 / 1795** |
| avg | 16.02 ms | 25.17 ms |

客机 `FRAME-SPIKE`：heap 315→385→418→446→477→562→626 MB，12 s 内 5 次 GC；尖峰帧 `gcAllocDelta` 达 24–30 MB；`pluginFrame` 多数 0.2–18 ms。

### 但这是夹具伪影

这些 30 只怪是**两端各自本地 `AIActor.Spawn` 的 native AI**（本轮为了让它们攻击，把 `behaviorSpeculator/aiShooter` 都打开了）。客机实际在本地跑 30 只完整 AI，而不是产品复制体；因此：

- 客机多出来的 20–30 MB/帧与 GC 是**测试场景自己造出来的 native AI 负载**；
- 主机只跑同一批 AI，没有“复制 + 本地 AI”双份，所以 p99 低；
- 产品真实客机的怪物是 `EtgmEnemy_N` 复制体，AI/Shooter 在 `HandleEnemySpawn` 里被关掉（`src/EtgMultiplayerMod.cs:2410-2435`）。

⇒ run54 的 181 ms / 114 帧**不能算产品客机卡顿证据**；它证明的是"客机本地跑 30 只 native AI 会 GC 卡"。

### 仍然有效的单点

- 第一次伤害（普通或 DOT）单独 592.7 ms / gc=1 / heap +48.3 MB；先打一发 DOT 预热后，普通命中 14.6 ms、后续 16–84 ms。
- 说明"第一次受击卡"是一次性资源/事件成本，不是每次受击都分配 48 MB；但该成本的归属仍**未定位**（vignette/exploder/shake/health-ui 单独预热都只有几十 KB）。

### 下一步

怪物必须只在主机 native 生成，客机只能通过产品复制体看到；若产品不复制 `AIActor.Spawn` 的临时怪，就不能用这个夹具声称“30 怪同步攻击”。破坏物同理（native 12 只才是同步的）。

## 23. 首次受击 50 MB 归因进度（run55–57）

在同一小夹具里逐项预热，单项都只有几十 KB：

| 预热项 | frameMs | heapDelta |
| --- | --- | --- |
| vignette | 14–15 | 16–77 KB |
| exploder | 15–16 | 4–65 KB |
| screen shake | 16 | 0–57 KB |
| health UI | 16–21 | 0–65 KB |
| Debug.Log | 16.3 | 57 KB |
| HealthHaver.FlashOnHit | 26–45 | 12–164 KB |
| Play_CHR_general_hurt_01 | 14–17 | 4–164 KB |
| **DOT hit** | **564–624 ms** | **46–50 MB，gc=1** |
| DOT 之后的普通 hit | **15.6–16.5 ms** | 2.5–3.7 MB，gc=0 |

⇒ 50 MB 发生在 HealthHaver.ApplyDamage 的剩余路径，不在已预热的视觉/UI/日志/音频分支。
剩余候选（未测）：StickyFrictionManager.RegisterPlayerDamageStickyFriction、HandleInvulnerablePeriod、
ModifyDamage 订阅者、OnLostArmor、玩家伤害后某个一次性子系统。

新的接手提示词：docs/current/CLIENT_STUTTER_HANDOFF_20261019.md。
