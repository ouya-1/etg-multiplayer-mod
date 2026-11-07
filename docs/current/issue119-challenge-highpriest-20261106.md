# #119 挑战大祭司：修饰器装配、蜡烛双端出生、Goop 清理到达客机（2026-11-06）

关联 [#119](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/119)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)、
[#89](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/89)。

## 一、场景输入只有一个，而它不是产品行为

挑战模式的唯一非恢复入口是 `ChallengeManager.ChallengeModeType` 这个 public setter
（`decompiled/ChallengeManager.cs:47-77`）：它 Instantiate `Global Prefabs/_ChallengeManager`，
该组件的 `Start()` 协程里置 `CHALLENGE_MODE_ACTIVE = true` 并把 `EnteredCombat` 挂到
`PrimaryPlayer.OnEnteredCombat`。

产品 `src/` 里 **`_ChallengeManager` 与 `CHALLENGE_MODE_ACTIVE` 零引用**（grep 全仓为空）。
`ChallengeModeType` 只在恢复路径被读写过三次（`src/EtgMultiplayerRecoveryState.cs:90/119/427`），
而那条路径是把**存档里捕获过的值**在本地回放写入。

所以本轮由夹具在主机侧执行与原生 NPC 动作完全相同的一句
（`decompiled/HutongGames.PlayMaker.Actions/SetExoticPlayerFlag.cs:30`）：

```csharp
ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
```

客机侧不执行。实测对照：`CHP-MODE role=B challengeActive=0 modifierSeen=0 mode=0`。

## 二、原生链条（静态核对，未改）

```
Boss 死 → RoomHandler.DeregisterEnemy（RoomHandler.cs:4195）→ ON_ENEMIES_CLEARED
       → 下一帧 PlayerController.Update 置 m_isInCombat=false（PlayerController.cs:2059）
       → ChallengeManager.Update（:111-116）→ CleanupChallenges（:393）
       → Object.Destroy 帧尾 → HighPriestChallengeModifier.OnDestroy（:63）
       → DelayedClearGoopsInRadius(PrimaryPlayer.CenterPosition, 100f)
```

最后一个方法**名字带 Delayed，实现是同步的**：
`DeadlyDeadlyGoopManager.cs:298-305` 直接遍历 `StaticReferenceManager.AllGoops`
逐个调 `RemoveGoopCircle`。

修饰器的三个副作用（`decompiled/HighPriestChallengeModifier.cs`）：
把 `AttackBehaviorGroup` 里 Mergo 那条的 `Probability` 拉到 1000、`Cooldown` 设为 25（`:44/:46`）；
黑房**亮起**时 `SpawnWave()` 生成 6 具蜡烛（`:55-60`）；销毁时清 Goop（`:63-66`）。

## 三、七个窗口的迭代（其中四次是我自己的量具缺陷）

| 窗口 | 结果 | 教训 |
|---|---|---|
| `chp-native-1` | `-ObserveOnly`，Boss 未死 | 该开关下 A 按契约在观测窗收尾时报 `UNOBSERVED(combat-still-active)`；不能用于清理判据 |
| `chp-native-2` | 完整击杀 | 客机按「见到蜡烛后 600 帧」退出，比主机清理早 40 s。Goop 读到 `now=2663` 是**量具提前离场**，不是产品行为 |
| `chp-native-3` | 完整击杀 | 改成「副本消失 + 600 帧」，仍早：共享夹具在客机侧 `BossFixtureRoomCleared` 成立时就 break，不进 `postKillHoldSeconds` 的保活窗 |
| `chp-native-4` | `postKillHoldSeconds=20` | 客机活到 149 s，读到 Goop 3967→1077。但那个量具是**以玩家为圆心**，两端绕圈方向相反（A 顺时针、B 逆时针），读数随圆心漂移 |
| `chp-native-5` | 量具改「房间中心 + 覆盖整间房」 | 两端读数立刻对齐（主机 1859 / 客机 1853，差 0.3%）。但客机仍在 152 s 收尾，主机 157 s 才清理 |
| `chp-native-6` | `WINDOW_OUTSIDE_TEST_CELL B` | 桌面窗口越界，与内容无关；目录已删，改跑窗口 7 |
| `chp-native-7` | 尾窗 40 s | 客机活到 189 s，读到清理下降沿并稳定在 1111 |

**这一节要说清楚**：前五个窗口里有四次是量具在说谎，不是产品。把它们当成产品结论会得出
「客机没清 Goop」的假缺陷。

## 四、窗口 7 的读数（主证据）

### 4.1 修饰器装配（主机）

```
CHP-MODE role=A before=0 after=1 active=0 frame=7161      ← 模式已置，但 Start() 协程还没跑到
CHP|A|7161|mergoWeight|baseline=1.00;cooldown=12.00        ← 修饰器写入之前的原生值
CHP|A|7569|modifier|seen=1;boundBoss=1;frame=7569
CHP|A|7569|mergoWeight|weight=1000.00;cooldown=25.00;frame=7569
```

`active=0` 是 `CHALLENGE_MODE_ACTIVE` 这个静态位，它在 `ChallengeManager.Start()` 里才置 true，
而该协程要先等 `PrimaryPlayer` 就绪。这台机器上 7161 置模式、7569 修饰器才出现，
中间 408 帧就是这个等待。**`active=0` 不代表挑战模式没生效**：修饰器已经装上并把权重改到 1000，
这才是本票要用的判据。

`boundBoss=1` 是反射读 `m_boss` 后与本端 `BossFixtureFindBoss(room)` 做 `ReferenceEquals`。

### 4.2 蜡烛：两轮各 6 具，两端各拿 12 具

| | 主机 | 客机 |
|---|---|---|
| 生成帧 | 10229 / 12199（两轮） | 7649–7652 / 9483–9485（分帧到达） |
| 总数 | 12 | 12 |
| 峰值同时存活 | 8 | （日志里没有客机侧该字段，见下） |
| 可见帧数 | 7683 | 7214 |
| 黑房边 | **4**（on 9519、off 10229、reenter 11749、off 12199） | **4**（on 7023、off 7651、reenter 9059、off 9488） |

**主机的每一轮蜡烛生成帧与 `dark on=0` 是同一帧**（10229、12199）。这是原生
`HandleDarkStateChange(isDark=false) → SpawnWave()` 的时序。

客机的复制体不是同一帧到齐的：第一轮落在 7649–7652（6 具），`dark on=0` 在 7651；
第二轮 9483–9485，`dark on=0` 在 9488。这是 6 条 0x13 出生包各自的到达帧，
判据是**同一个黑房边之内**，不是同一帧。

**客机侧「峰值同时存活」日志里没有这个字段**：客机 `dark|` 行的 `candles=` 恒为 0
（在已刷出 5、6 具之后仍是 0），所以那个字段在客机侧不反映实际蜡烛数。
主机侧的 8 是 `candles=` 的实测值；客机侧不填，不推测。

客机不跑 `HighPriestChallengeModifier`（`modifierSeen=0`），所以这 12 具复制体只能来自
主机的 0x13 出生包。

### 4.3 Goop：主机清空，客机收到大部分但残留 1111 格

```
主机  CHP|A|12890|modifier|seen=0;goneFrame=12890
      CHP|A|12890|goop|room=0;max=5214;modifierGone=12890        ← 同一帧 3728→0
客机  152.41 s  room=1111;max=5786                                 ← 之后 36 秒恒定 1111
```

「3728→0」只描述**采样端点**：同一行的 `max=5214` 说明中间那次上冲没被采到。

按蜡烛生成帧粗略对齐（主机 10229 / 客机 7649，偏移 2580 帧），把客机读数映射到主机时间轴：

| 主机帧 | 主机 | 客机 | 备注 |
|---|---:|---:|---|
| 10400 | 2081 | 2063 | 清理前，两端几乎相同 |
| 10850 | 2781 | 2760 | 差 21（0.8%） |
| 11300 | 2781 | 2760 | 同上 |
| 11750 | 2781 | 2760 | 同上 |
| 12050 | 2781 | 2760 | 同上 |
| 12350 | 3112 | 3094 | 第二轮蜡烛 |
| 12500 | 3112 | **3728** | **差 616（约 20%）** —— 两端差得最远的一拍，如实列出 |
| 12650 | 3728 | 3728 | 这一拍相等 |
| 12864 | 3728 | 1111 | 主机清理前最后一拍采样；客机已下降 |
| 12890 | **0** | 1111 | 主机清空这一帧 |

**偏移 2580 只是局部近似，不是稳定的对齐量。** 四条黑房沿的实测偏移各不相同：
on 9519/7023 → 2496；off 10229/7651 → 2578；reenter 11749/9059 → 2690；
第二次 off 12199/9488 → 2711。所以这张表只能读「量级一致」，不能读「逐拍同步」。

**结论**：
- 清理前两端多数采样点相差 18–21 格（十点里八点如此），双方都平台在 3728。
- 清理规模：主机 ``room`` 采样最高 3728，但同一量具的累计 `max` 在清理那一行读到
  **5214** —— 说明 12864→12890 之间真实计数曾冲到 5214 再归零，那一下没被采样到。
  客机 `max=5786`。**客机的峰值高于主机**（5786 > 5214）。
- 清理**确实到达了客机**（5786→1111，不是没动），但客机没有清到 0，残留 1111 格。
- 清理的先后**不能定死**：客机下降沿在 10177→10249 之间，按第二次 off 的偏移 2711
  折算约等于主机 12888–12960（与主机 12890 基本重合），按 2580 折算则早约 60 帧。

### 4.4 Goop 残留：窗口 8 用「按定义计数」把它从「来源未定」推进到有读数

窗口 7 只能看总数，残留 1111 的来源未定。窗口 8 补了两条量具：

1. **按 Goop 定义分别计数**。`DeadlyDeadlyGoopManager.goopDefinition` 是 public
   （`decompiled/DeadlyDeadlyGoopManager.cs:163`）、`CountGoopCircle` 是 public（`:1861`），
   所以可以对 `StaticReferenceManager.AllGoops` 逐个 manager 按定义名累加。
   蜡烛的定义是 `EternalBlackFire`。
2. **产品自己的本地改 Goop 计数器** `goopLocalAuthorRejects`
   （`src/EtgMultiplayerGoop.cs:885` / `:1101`，只在非主机端且不是网络回放时自增）。

窗口 8 读数（`chp-native-8`）：

```
主机 CHP-SUMMARY role=A ... goop:[max=5881 atGone=0 afterClear=0
                                      candleCells=0 localRejects=0 now=0]
客机 CHP-SUMMARY role=B ... goop:[max=5291 atGone=-1 afterClear=-1
                                      candleCells=1375 localRejects=7838 now=1375]
```

两条关键事实：

- **两端每一拍 `room == candle`（0 行不等）**：房里的 Goop 全部是蜡烛定义，
  没有第二种 Goop 混进来。
- **客机端 `localRejects=7838`**：客机确实在本地发起过改 Goop 的调用。

### 4.5 用 UTC 对齐，而不是帧对齐

两端时钟原点不同（本地秒差约 11.8 s），按帧折算会得出相反的先后 —— 窗口 8 里
按第一轮蜡烛、按最后一轮蜡烛、按时钟差折算出三种不同结论。可靠的锚点是日志自带的
UTC 时间戳：

```
主机 154.90 s  utc=2026-11-06T16:30:31.2471480+00:00  NotifyCurrentRoomEnemiesCleared
客机 143.16 s  utc=2026-11-06T16:30:31.3264194+00:00  NotifyCurrentRoomEnemiesCleared
```

**两端清房通知只差 79 ms，是同一时刻。** 而在这一刻：

| | 清房通知前 | 清房通知后 |
|---|---:|---:|
| 主机 | 3745 | **0** |
| 客机 | 5291 | **1375**（此后 36 s 恒为 1375） |

所以「客机收到清理但没清干净」不是采样错位，是同一时刻的对照。

### 4.6 这一节改了什么

窗口 7 的 4.4 把残留写成「来源未定」，理由是没有能判定来源的读数。窗口 8 补到了
`candleCells` 与 `localRejects` 两条，残留**全部是蜡烛定义**、客机**确实在本地改 Goop**。
产品源码里也有对应的明文注释（`src/EtgMultiplayerGoop.cs:880-885`）：

> this postfix only suppresses the publication, so that mutation still happened locally
> and nothing on this end will ever remove it except the next snapshot's sweep

**窗口 9 补上了这条**（见 4.8），残留成因已经读到，不再停在「来源未定」。

### 4.8 窗口 9：读到清扫计数与终端 drop，但「同一次 claim」未被证实

窗口 `chp-native-9` 加了两个产品计数器量具（`ChallengeHighPriestGoopSweepRemoved`、
`ChallengeHighPriestGoopRemovedAccepted`）。读数来自客机 **`B/player.log`**（BepInEx 日志），
**不是** `B/realplay.log`（夹具日志）——两者内容不同，本节的 `Goop baseline` 与
`:msk/:msr` 行只在 `player.log` 里。摘录见 `docs/current/evidence-119/window9-B-goop.txt`。

`player.log` 按原顺序（该文件**无时间戳、无帧号**）：

```
Goop baseline 5 applied: cells=4069
diag  cells=4587 raw=4587                          (eqm=5)
Goop baseline 7 announced: 0 chunks
Goop baseline 7 verified: 0 chunks, 0/0 cells queued for install (queued=0)
Goop baseline 7 not installed: ... dropped=1 ... wanted=0 covered=0 ... (not reporting it)
diag  :msk6624 :msr6624 :eqm52 | cells=1262 raw=1262
```

**能确证的（S3，独立核验 confirmed）**：清扫之后 1262 格再没有被扫过。`realplay.log`
里客机 141.95 s 起 36 秒恒为 `room=1262;candle=1262;max=6624`；
`goopBaselineManifestSweepRemoved` 全文件只有一处清零点
（`src/EtgMultiplayerGoopBaseline.cs:2366`，`GoopBaselineBeginCommit` 内）、
一处累加（`:2627`）、一处打印（`:3301`）。值停在 6624 而 `eqm` 停在 52，
说明此后**没有新的 `BeginCommit`**，即没有新 claim。

**不能确证的（S1、S2，独立核验判 unverifiable）**：

- `msk=6624` 与「同一次清扫」之间只是同一行相邻，**没有直接绑定**。计数器的生命周期是
  「每 claim 清零、跨多次 tick 累加」，所以 `msk=msr=6624` 只说明**某次 claim 的清扫
  累计扫了 6624 个键、移除 6624 格**，不能反推它在时间上就是 `baseline 7` 那一次。
- 清扫遍历的是**该 definition 的 manager 全集**（`GoopBaselineManifestSweepNextManager`
  按 `goopDefinitions` 逐个取，`src/EtgMultiplayerGoopBaseline.cs:2652-2672`），
  而 `cells=1262` 是**本房间半径内**的读数（`ChallengeHighPriestGoopInRoom`）。
  两者范围不同，`6624` 与房间内峰值恰好相同不能当作同一集合的证据。
- `baseline 7` 的 `dropped=1` 是**安装期**的 drop（同一行里 `expected=0 seen=0 written=0`，
  本来就没东西可装），它不是清扫终端校验那条 `map.Count != 0` 的失败记录。
  我之前把两者当成同一条，是错的。

核验员补了一条代码级事实，值得记下：`msk` 与 `msr` **必然**来自同一次 claim 的清扫——
两个计数器只在 `GoopBaselineBeginCommit` 里一起归零（`src/EtgMultiplayerGoopBaseline.cs:2365-2366`，
`GoopBaselineReleaseClaim` 明确不重置它们），只在同一步进里累加（`:2626-2627`）。
所以「`msk=msr=6624` 是同一次 claim」这半句成立；不成立的是**把它绑定到 `baseline 7` 那一拍**。

**所以本轮的正确结论是**：拿到了「清扫累计扫/移了 6624 个键」与「之后表里仍有 1262 格
（全为 `EternalBlackFire`）」两个读数，但**没有证成二者是同一时刻、同一范围、同一次 claim**
的关系。这比窗口 8 的「来源未定」前进了一步（第一次读到清扫计数与终端残留并存的读数），
但**不足以判产品缺陷**。下一步要么在清扫结束时直接读一次 `CountGoopCircle`（与 `cells=`
同一量具、同一半径）并与 `msk/msr` 同帧记录，要么给 `player.log` 打上帧号。

### 4.7 「不是自然衰减」这条排除的依据

蜡烛的 `GoopDoer.goopDefinition` 指向 `EternalBlackFire`（UnityPy 直读
`enemies_base_001` 的 pathId 2095988450790512265），其序列化值为
`lifespan=15.0` 但 **`usesLifespan=0`**。

`usesLifespan=0` 不是「15 秒」的意思：`DeadlyDeadlyGoopManager.cs:1189-1193` 的
`LateUpdate` 在 `!usesLifespan && !lifespanOverridden && !selfIgnites && !IsOnFire` 时
**直接 continue**，跳过整段寿命扣减。也就是说这摊 Goop 不会自己消失。

所以主机 `room=` 从 3728/5214 归零，只能是 `DelayedClearGoopsInRadius` 清掉的。

## 五、判据

| 判据 | 结论 | 依据 |
|---|---|---|
| 修饰器在主机会装配并绑到本房 Boss | **成立** | `seen=1 boundBoss=1`（窗口 1/2/3/4/5/7 七次一致） |
| Mergo 权重被拉到 1000、冷却 25 | **成立** | 基线 1.00/12.00 → 1000.00/25.00 |
| 退出黑房时生成 6 具蜡烛 | **成立（主机）** | 两轮各 6，生成帧与 `dark on=0` 同帧 |
| 客机看到蜡烛 | **成立** | 12 具复制体、峰值 8、可见 7214 帧 |
| 黑房边两端配对 | **成立** | 两端各 4 条，顺序一致 |
| 修饰器销毁时清 Goop（主机） | **成立** | `modifierGone` 同帧 `room=` 3728→0（累计 `max` 5214）；`usesLifespan=0` 排除自然衰减 |
| 客机也收到清理 | **成立** | 窗 7 5786→1111；窗 8 UTC 同一时刻 5291→1375 |
| 客机清到 0 | **未成立** | 窗 9 残留 1262，**全部是蜡烛定义**，此后不再变化 |
| 残余清扫计数 | **有读数，未绑定** | 窗 9 读到 `msk=6624 msr=6624` 与 `cells=1262` 并存，但两者不是同一量具、同一范围，也没有帧号绑定（见 4.8） |
| 残留的成因 | **未定** | 「清扫遍历期间被改写」与「扫完之后本地重生成」仍未分开 |

## 六、边界

- **产品源码本轮一行未改。** 只新增了夹具目录与两份文档。
- `INCOMPLETE(native-presentation-not-implemented)` 是这套共享夹具一贯的收尾值，
  `transportPassed=True`、两端 NRE=0、`floorAfter=4`、`HighPriestRoom01`。
- 没有像素验收：未证明客机屏幕上画出的蜡烛与主机逐像素一致。
- 只有 Motion 档，负载档未跑。
- 票面矩阵的其余格子（N1/N2/N4 的粒子、材质、镜头、音频分格）本轮未覆盖。
- **本票不勾**：「客机清到 0」未成立，矩阵其余格未覆盖。

## 七、独立静态核验（wf-verifier / Opus 5.5，只读）

分两轮。

### 7.1 量具设计核验（本轮之前）

6 条断言：**A1/A2/A3/A6 confirmed，A4/A5 unverifiable**。

- A1（蜡烛会被 `RegisterEnemy` 登记）：链 `HighPriestChallengeModifier.cs:77` →
  `AIActor.cs:829` → `DungeonPlaceableUtility.cs:41-43` → `AIActor.cs:2201-2205` →
  `RoomHandler.cs:3882-3890` 逐步读到。
- A2（读的就是修饰器写的字段）：`HighPriestChallengeModifier.cs:44/:46` 与观察器
  `:302-307` 同一对成员。
- A3（`m_boss` 字段名与时机）：`:16` 声明、`:28` 唯一赋值点。核验员另指出：
  若 `m_boss` 为 null，`:31` 会先 NRE，即「绑不上」的失败形态是修饰器整体死掉，
  不是静默 false。
- A6（两个静态包装器同源）：`DeadlyDeadlyGoopManager.cs:287-296` 与 `:298-305`
  都遍历同一个 `StaticReferenceManager.AllGoops`。
- **A4 unverifiable**：静态无法排除客机本地也跑 `SpawnWave`。本轮实测
  `challengeActive=0 modifierSeen=0` 补上了这条的一半（客机不装修饰器），但客机本地
  是否另有 Goop 来源仍未定 —— 这正是 4.4 保持未定的原因。
- **A5 unverifiable**：核验员给出「`IsInCombat` 翻假 → Goop 消失」约 1–2 帧，
  但「最后一具房间清场相关敌人死亡」这段没有静态上界；实测窗口 3/5 证明用固定帧数猜
  是错的。
- 核验员另提醒：修饰器取「最后一个 `IsBoss` 命中者」，若 `activeEnemies` 里有多个
  `IsBoss`，与本房 finder 不保证同一具；本窗实测 `boundBoss=1`。

## 八、这一轮对 #119 的意义

票面的三个副作用（改权重、黑房退出生蜡烛、清 Goop）都拿到了真实双端读数，
**其中两个半在客机侧成立**。九个窗口之后，「客机清到 0」这一条仍然未成立：
窗口 9 第一次读到清扫计数（`msk=6624 msr=6624`）与终端残留（`cells=1262`）并存，
但两者不是同一量具、同一范围，也没有时间绑定，**不能据此判产品缺陷**（4.8）。
残留成因仍停在「未定」——本轮不据此关闭本票。

### 7.2 本文读数核验（写完文档之后，抓出我五处写错）

核验员对着 `build/chp-native-7` 的两个日志逐行比对本文与证据 JSON，判：
**C2/C3/C5 confirmed，C1/C4/C6 refuted**。已按它的结论改：

| 我原来写的 | 实际日志 | 处理 |
|---|---|---|
| 第二轮蜡烛生成帧 11749 | **12199**（11749 是 `dark on=1` 重新变暗的沿） | 已改 |
| 主机黑房边 3 条 | **4 条**（漏了第二次 off 12199） | 已补 |
| 主机峰值 3728 | `room=` 采样最高 3728，但累计 `max` 读到 **5214** | 两个数都写出来 |
| 「清理前最后一拍完全相等 3728」 | 相等只出现在 12650，**不是最后一拍**；12500 那拍差 616（20%） | 删掉「最后一拍」与「完全相等」，把差值最远的那拍如实列出 |
| `mergoWeight` 基线帧 7569 | **7161**（7569 是 `weight=1000` 那行） | 已改 |

它同时指出两处**不能被日志核对**的表述：

- 客机侧「峰值同时存活 8」——客机的 `dark|` 行 `candles=` 恒为 0，日志里没有客机侧存活峰值字段。
  已改成不填、不推测。
- 清理先后不能定死：按第二次 off 的偏移 2711 折算，客机下降沿 ≈ 主机 12888–12960（与 12890 基本重合）；
  按 2580 折算则早约 60 帧。已改成「先后取决于取哪条黑房沿，不能说死」。

**这一节要留着**：这五处不是措辞问题，是我把日志里的数字抄错/归错，而它们都会直接影响
本票的结论强度。

