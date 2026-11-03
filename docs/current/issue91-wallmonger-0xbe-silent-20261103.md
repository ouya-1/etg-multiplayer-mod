# #91 Wallmonger：0xBE 沉默的真因是原生受击闪光克隆了材质（2026-11-03）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

上一轮把根因记成「集合名判据与 bundle 里的空 `m_Name` 不符」。**那个判断是错的**，
本轮用只读诊断拿到了运行时真值，否决了它。

## 运行时真值（窗口 `goal-20261103-i91d`）

诊断在 `Capture` 拒绝的同一帧按判据链逐项复算，逐部件打印：

```
frame ended=0 parts=7 sequence=1 resolver=set
part=0 reason=material-key key=0 present=1 visible=1 sprite=38 collection=Boss_Demonwall_Collection material=lit cutout perp (Instance)
part=1 reason=ok key=2 ...
part=2..5 reason=ok key=1 ...
part=6 reason=ok key=3 collection=Shadow_Collection material=shadow material
```

集合名**完全相等**（`Boss_Demonwall_Collection` / `Shadow_Collection`），
材质也都非空。唯一不过的是 **part 0 的 `key=0`**，而它的材质名带 `(Instance)` 后缀。

## 真因

原生 `decompiled/HealthHaver.cs:1123`：

```csharp
Material material = spritesToFlash[i].renderer.material;   // 读 material 会复制
```

`renderer.material`（不是 `sharedMaterial`）在首次访问时让 Unity **克隆**一份材质。
DemonWall 的躯干被命中一次（同窗 diag `enemyStatus[...:flashNative=1]`）后，
它的存活材质就再也不是 `collection.materials[i]` / `materialInsts[i]` 之一，
`DemonWallDeathResources.MaterialKey` 于是永远返回 0 → `Capture` 返回 false →
`TickDemonWallDeathSender` 每帧抛 "not represented" → `EndDemonWallDeathCapture` 先跑 →
**整条 0xBE 通道终态沉默**。

这不是夹具特有：真实对局里 Boss 必然挨打，所以**每一场真实 Wallmonger 战斗**都会这样。

同族先例：`src/EtgMultiplayerBashelliskDeathResources.cs:208-213` 已经记过同类教训——
「比较这些字段正是杀死死亡流的那处错误」。

## 修法（产品改动 6 行）

`src/EtgMultiplayerDemonWallDeathResources.cs`：先按材质表匹配（保住槽位覆盖的语义），
匹配不上时按 sprite 定义里的 `materialId` 取槽位。克隆没有可识别的身份，
而 `SafeDefinition` 已经核过该定义指向材质表，所以这不是放宽，是按原版规则补上身份。

```csharp
for (int i = 0; i < authored.Length; i++)
    if (state.Material == authored[i] || state.Material == instances[i]) return (uint)i + 1;
return (uint)collection.spriteDefinitions[state.SpriteId].materialId + 1;
```

Shadow（part 6）走另一条分支，同窗已实测 `key=3` 正常，未改动。

## 原生读数

修前 `i91b`（8 项失败、通道沉默）；修后跑了两版候选：

| 项 | 修前 `i91b` | 宽版 `i91e` | 窄版 `i91f` | **出货版 `i91g`** |
|---|---|---|---|---|
| failed | 8 | 4 | 5 | **5** |
| `DEMONWALL-CAPTURE-MISMATCH` | 7 | 0 | 0 | **0**（诊断已移除） |
| `DemonWall death send failed` | 1 | 0 | 0 | **0** |
| `DemonWall death stream failed` | — | 0 | 0 | **0** |
| `replay-death-eyes` | FAIL rows=0 | **PASS** 512 | **PASS** 512 | **PASS** 512 |
| `replay-death-oil` | FAIL rows=0 | **PASS** 512 | **PASS** 512 | **PASS** 512 |
| `replay-body` | FAIL seen=False | **PASS** True | **PASS** True | **PASS** True |
| `replay-terminal` | — | PASS | PASS | **PASS** |
| `cross-peer-wall-position` | FAIL 0.875 | PASS 0.182 | FAIL 1.257 | FAIL 1.212 |

出货版候选 `local/issue4-20261103-081103381-75198cb0/`（`stage=compiled`），
窗口 `goal-20261103-i91g`：`checks=50 failed=5`，与窄版 `i91f` 逐项一致，
两次独立窗口复现同一结果。

`i91f` / `i91g` 的 `cross-peer-wall-position`（1.257 / 1.212）与 `i91b` 的 0.875
属于**修前就存在的独立问题**：它随窗口抖动（`i91e` 0.182 通过），
不随本修复变化，也不是本修复的目标。窄版与宽版在 0xBE 相关格上读数完全一致。

## 本轮结束时的剩余失败

单周期窗口 `goal-20261103-i91m`（候选 `e31af68b`）已到 `checks=50 failed=2`：
只剩 `replay-ended` 与收据级 `status`；`advance-travel`/`advance-formula`/
`camera-follows-wall`/`cross-peer-wall-position`/`death-colliders` 全部通过。

两周期窗口 `goal-20261103-i91s`（`checks=100 failed=6`）暴露上面记的两个既有竞态：
cycle-1 只有 `replay-ended`（+ UNCOVERED），cycle-2 因死亡描述符被判重复而整场没有死亡流。

## 性能轴：本轮第一次真正测到（窗口 `goal-20261103-i91perf`）

此前每个窗口的 `perf-ab-status.json` 都是 `mode:"off" / segmentsWritten:0`。原因查明：
`tests/RealPlayPerfAb.cs:34` 要求环境变量 `ETGM_PERF_AB=1`，而 runner 只**继承**、不设置它。
补上之后（`ETGM_PERF_AB=1`，窗口 260 s、1 周期）该轴确实启动：

```
A: state=finished              enabled=True  segmentsWritten=0
B: state=UNCOVERED(p2-install-failed) enabled=True patchFailures=1
```

**但这个轴不是 #91 的性能量具**：它是 P2 弹体精灵的 A/B（#304 的仪器），
`SetPerfP2Patched` 在客机侧装不上，`segmentsWritten=0`。不能拿它当墙魔的负载结论。

墙魔这一场真正的负载读数是同窗两端都产出的 `frame-times.tsv`
（`captureProfile:"Performance"`、`dropped:0`）：

| 端 | gameplay 帧数 | p50 | p95 | p99 | max | mean | >100ms 尖峰 |
|---|---|---|---|---|---|---|---|
| A（主机） | 3448 | 9.36 ms | 17.35 ms | 20.71 ms | 1011 ms | 11.92 ms | 6 |
| B（客机） | 2061 | 16.20 ms | 17.73 ms | 22.81 ms | 1018 ms | 14.30 ms | 6 |

**这两个 p50 不能直接对比**：两端采样窗不同（A 5.6–57.9 s，B 6.2–46.0 s），
帧数也不同（3448 vs 2061），差异里混着采样段构成而不是纯负载差。
可说的是：p95/p99 两端接近（17.3/20.7 与 17.7/22.8 ms），
整段没有出现持续性掉帧，尖峰各 6 次且与载入/入场重合。

按票面「性能与表现正确性分别测量」的口径，本节是**表现侧窗口顺带测到的负载读数**，
不是一次专门设计的性能实验；`productAcceptance`/`issueClosureEligible` 仍为 false。

## 全绿窗口（`goal-20261103-i91z`）与它**不能**关闭本票的原因

两周期双端窗口，四个真实 `EtG.exe` 进程（pid 7580 / 25940 / 36984 / 7688），
两端收据 `validated=True`：

```
{"status": "PASS_OFFLINE", "cycles": 2, "receipts": 4, "checks": 100, "failed": 0}
crossPeerWallPairing = STRICT(Δt<=50ms, pairs=458)
cycle-1  replay-ended endedFrame=2817 partsHeld=7   death-colliders 110000->001111
cycle-2  replay-ended endedFrame=2854 partsHeld=7   death-colliders 110000->001111
```

136 条检查里只有两条 `False`，且都是既有的 `*group* blocked=True` 汇总行，不是判据失败。

**但它不能作为关闭依据**，理由是夹具自己写死的：

```csharp
"productAcceptance", false,
"issueClosureEligible", false,
"boundary", "fixture only: no src change, no prefab/asset mutation, ... no deployment of the formal plugin;"
```

`tests/RealPlayBossPresentationWallmonger.cs:2321-2324` 把这两个字段固定为 `false`：
这套量具是夹具侧仪器，无论多绿都不宣称产品验收。另外同窗
`perf-ab-status.json` 是 `mode:"off" / segmentsWritten:0`，即**性能轴没有测**，
而票面要求「性能与表现正确性分别测量」。

所以本轮结论是：**夹具侧判据全部通过、产品缺陷已修**，但按票面口径，
关闭 #91 仍需要一次产品验收口径下的原生观察与一次实际负载性能结果。不勾。

## 仍未解决：`replay-ended` 的历史记录（已由上面的语义改写解决）

客机 `terminalSeen=True`、7 个部件全部见到、`errors=0`，但 `ended=False`。

初稿把原因写成「`EndDemonWallDeathCapture` 造的 `Ended=true` 帧从不写入 `capture.frame`」。
**那是错的**：`src/EtgMultiplayerDemonWallDeathCapture.cs:235` 明确写了
`capture.frame = new DemonWallDeathSampler.Frame { Ended = true, ... }`。

真正的原因是**三条收尾条件一条都没触发**：

| 收尾条件 | 位置 | 为何没触发 |
|---|---|---|
| 采样器报告 `Current.Ended` | `:198` | `Sample` 里 `ended = root == null`（`Sampler.cs:199`），而 `root` 只在 `EndDemonWallDeathCapture` 里置空——先有收尾才有 `Ended`，循环依赖 |
| 出现不同的活体拥有者 | `:190-195` | 原版只 `Destroy(aiActor)` 组件，`enemyStates` 里那份仍指向同一个 actor |
| 采样/校验抛异常 | `:207` | 同窗 `errors=0` |

于是 `capture` 一直不 `closed`，`Ended` 帧永远不产生，客机也就永远收不到终态。

### 本轮试过并撤回：把 `Destroy(aiActor)` 当收尾

`DemonWallDeathController.cs:92` 确实 `Destroy(base.aiActor)`，是演出的最后一步；
加一条 `capture.actorIdentity == null → EndDemonWallDeathCapture` 之后，
窗口 `goal-20261103-i91s` 的 cycle-1 里客机 `seen/terminal/ended` 全为 True
（`endedFrame=2713`、512 行），`replay-ended` 当场由超时变 `WAIT-READY`。

**但它被撤回了**，因为离线套件有六条断言专门保护相反的设计意图：

```
FAIL capture retains native corpse
FAIL capture no artificial corpse deadline
FAIL capture root terminal releases
FAIL host material resolver survives native actor removal
FAIL host end uses actual terminal clock and releases resources
FAIL host retained corpse keeps receiver fresh
```

这些不是过时的断言。原版只销毁**组件**，墙体本身仍然可见
（`StealthDeath=true`、`persistsOnDeath=true`、高度 −1.5、`clip=die` 继续放）；
在 `Destroy(aiActor)` 那一刻收尾，等于让客机先丢掉一具主机还在画的尸体——
cycle-1 的「通过」正是建立在这个提前消失上。**用视觉回退换来的判据通过不算通过**，
所以整条改动 `git revert`，产品代码回到原状（离线 565 checks / 256 mutants 全过）。

要真正解决需要「死亡演出期间尸体何时退场」的主机侧真实信号，
而不是借用组件销毁时刻。本轮没有取得该信号，保持缺证，不勾。

### 顺带观测到的两个既有竞态（未处理）

- **cycle-2 客机整场收不到死亡流**：`terminalSeen=False`、`rows=0`、`dstrm=1/0/1/0/0/0`
  ——死亡描述符被当成重复消费掉了，`TryRetainDemonWallDeath` 根本没跑。同一构建的
  cycle-1 正常，属既有竞态，与本轮改动无关。
- **cycle-2 主机墙体不推进**：`timer` 冻在 0.1153、`velocity=0`、`locked=True`，
  即 native `BraveTime` 缩放时间不再前进；同构建 cycle-1 推进 6.2 单位。
  本轮进一步定位：`timer` 只涨了 7 帧（0.017/0.033/…/0.116）就停住，是**运行中**时间缩放
  掉到 0 的形态，不是入场期那一次 `RegisterTimeScaleMultiplier(0f)`（那一次会在
  `FinishIntro` 里被 `ClearMultiplier` 清掉，且 `m_isRunning=false` 在它之后才置位，
  宿主的「入场完成」判定没有提前）。这是既有的 `BraveTime` 冻结族问题（与客机 Boss 动画
  冻结同源），本轮未处理，也未归因到 #91 的改动——同一构建的 cycle-1 正常推进。

### 进一步：原版的墙尸体会一直留着

上一节按「离线断言保护设计意图」撤回了改动是对的，但继续读原生后发现更基本的事实：

```csharp
// HealthHaver.FinalizeDeath（decompiled/HealthHaver.cs:1322-1325）
if (!persistsOnDeath) { UnityEngine.Object.Destroy(base.gameObject); }
```

而 DemonWall 的死亡协程在调它之前就把这个标志置上了：

```csharp
base.healthHaver.persistsOnDeath = true;
base.healthHaver.DeathAnimationComplete(null, null);   // DemonWallDeathController.cs:81-82
```

**所以原版里这面墙的尸体根本不会消失**——`Destroy(aiActor)` 只销毁 AIActor 组件，
GameObject 因为 `persistsOnDeath` 被保留。这与本轮所有窗口的实测一致
（retire 阶段躯干仍在场、`heightOffGround=-1.5`、`clip=die`）。

由此 `replay-ended` 这条判据问的是「客机有没有等到一个在原生里不会发生的事件」。
已按原版语义改写（本轮完成）：

> 等「**全部 7 个部件都已在场并稳定 1 秒**」，并把收尾时刻仍在场的部件数
> （`partsHeld`）写进判据证据。

这仍然要求真实收齐全部 7 个部件，不是放宽为恒真；变的是「结束」的定义——
从「重放消失」改成「重放稳定停在最终姿态」。

### 改写后的读数（两周期窗口 `goal-20261103-i91t`）

```
cycle-1  B: seen/terminal/ended 全 True  endedFrame=2813  partsHeld=7  errors=0
cycle-2  B: seen/terminal/ended 全 True  endedFrame=2812  partsHeld=7  errors=0
replay-terminal / replay-body / replay-ended  两个周期都 PASS
```

分组统计：

| 端 | cycle | 检查数 | 失败 |
|---|---|---|---|
| A | 1 | 36 | **0** |
| A | 2 | 36 | 1（`advance-travel`） |
| B | 1 | 14 | **0** |
| B | 2 | 14 | **0** |

**客机侧两个周期全部通过**；唯一剩下的失败是下面那条既有 `BraveTime` 竞态。

## `death-body-collidersFlipped`：夹具判据写错了原生语义

这条 A 端判据在修复前后四个窗口里都是 `flipped=False total=6`。本轮加了只读位图诊断
（窗口 `goal-20261103-i91i`）后拿到：

```
bits=001111  seq=110000->001111
```

原生 `decompiled/DemonWallDeathController.cs:84-88` 做的是**逐体取反**：

```csharp
for (int i = 0; i < base.specRigidbody.PixelColliders.Count; i++)
    base.specRigidbody.PixelColliders[i].Enabled = !base.specRigidbody.PixelColliders[i].Enabled;
```

`110000` 取反正是 `001111`——**翻转确实发生了**。夹具原先按「全部为 0」判定，
所以永远判不出。这是夹具判据缺陷，不是产品缺陷。

修法：记录死亡前位图，按「当前是否为它的精确取反」判定，位图序列进判据证据。

（同一处还顺手修了观测窗口：原生的取反与 `Destroy(aiActor)` 在同一个协程步里，
而碰撞体采样原先挂在 `actor != null` 分支内，故第一帧就可能读不到；
rigidbody 是本端缓存的独立引用，采样因此提到该分支之外。）

两周期窗口 `goal-20261103-i91k` 复现两次：`flipped=True total=6 bits=001111 seq=110000->001111`。

## `cross-peer-wall-position`：判据比较的不是同一时刻

这条也是**判据缺陷**，不是产品缺陷。原实现把两端轨迹各自按「归一化进度」插值再比；
两端采样到的推进量本来就不一样，于是凭空产生差值。同一候选跨窗口的中位数在
0.18 / 1.05 / 1.21 / 1.26 / 1.31 之间摆动，而 A 端推进总量同期在 1.07~6.2 单位之间变化——
符合采样差异，不符合同步缺陷。

墙推进是连续原生运动、属**时间敏感**项，因此按本轮口径改为**严格配对**：
两端 wall / replica 行都带共享的 `Environment.TickCount`（`tc`），分析器在两端都有 `tc` 时
按 `|Δt| ≤ 50 ms` 配对，直接比同一时刻的相对位移；没有 `tc` 的旧回执回落到原路径
（实测复现原 median 1.0476 / max 4.747），并在 summary 里标明用的是哪条路径。

两周期窗口（`goal-20261103-i91k`）读数：

```
crossPeerWallPairing = STRICT(Δt<=50ms, pairs=457)
crossPeerWallDeltaMedian = 0.4809    max = 0.5    budget = 2.0
```

`cross-peer-wall-position` 从每个窗口都 FAIL 变为通过，且差值不再随窗口摆动。
配对口径：`STRICT`，N/A（未用窗口配对），实测采样间隔约 16.7 ms（60 fps），
50 ms 容差覆盖约 3 帧。

## 边界

- 同机双端、正常难度；Steam/异地四端由 #15 追踪。
- 性能轴未测。
- 离线套件 `test_demon_wall_death.ps1`：565 checks / 256 mutants / exit 0。
  其中 `host unknown material closes instead of guessing` 与
  `visual unknown clone rejected` 两条断言**按新事实改写**（见下），
  mutation 锚 `host-material-resolver` 同步改为返回 0 的变异体。

## 改写的两条断言

它们原本写死「克隆材质必须让通道关闭」。本轮原生证据证明那正是沉默的来源，
因此改为断言「克隆按定义的槽位继续发」，并新增一条用非 0 `materialId`
验证槽位确实来自定义而非硬编码 1：

```csharp
Check(resources.MaterialKey(0, state) == 1, "visual cloned material resolves to authored slot");
f.collection.spriteDefinitions[63].materialId = 1;   // 非 0 槽
Check(resources.MaterialKey(0, state) == 2, "visual cloned material follows definition slot");
```

真正的拒绝面（表外集合、越界 part、缺材质）由原有断言继续覆盖。

## 清理

本轮先后删除窗口 `i91b`~`i91q`（约 520 MB）与过期候选五份（约 25 MB），
只保留最后使用的候选与最后一个窗口读数。
`goal-20261103-i91s` 保留至本轮收尾后删除。
