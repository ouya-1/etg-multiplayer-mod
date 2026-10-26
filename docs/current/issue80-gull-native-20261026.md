# #80 Gatling Gull 原生双端取证记录（2026-10-26）

工作树 `etgm-gunon-goal-329`，分支 `feature/boss-gull-80-332`，基于已合并的
`main=bd0d0ef9`。产品候选 `C13B827F4E2CECE288492097F35FCD3B0E479B92E527262449151188704D849C`
（#79 收口同一份字节，未正式部署，本轮未改动 `src/`）。

## 承接位置

#80 上一轮以 `BLOCKED(gauge:client-replica-table-not-instrumented)` 停在 open，
把两条判据挂到 #316 的帧级 instrument。本轮先按「夹具 0 ≠ 产品 0」核实前提：
产品在候选上确实回放了 Gull 的入场与群鸦退场（见下方实测），阻塞前提不成立。

## 产品侧实测（夹具修好之前就已经在跑）

g8/g10/g12 三窗的客机产品日志：

- `GULL INTRO voice created id=37 clip=15 total=1`
- `GULL INTRO summary voices=1 audio=18 shakes=1 music=1/1`
- `GULL boss music start event=Play_MUS_Boss_Theme_Gull starts=1`，
  `GULL boss music end why=outro-replica seconds=45.4 ends=1`

主机：

- `Native corpse captured enemy=37 instance=-147722 debris=False gull=True`
- `GULL OUTRO source enemy=37 crows=100`
- 客机 `GULL OUTRO draw enemy=37 seq=1..N parts=102` 连续绘制到 `parts=0` 收尾；
  102 = body + native shadow + 原生 100 只 `GatlingGullCrowController`。

即：入场 6 个脚本 `AkSoundEngine.PostEvent`、落地震动、Boss 主题起停、群鸦退场均真实回放；
此前的 `crowMax=-1 outroSeen=0` 是夹具观测面缺口，不是产品没实现。

## 本轮修掉的五处缺陷

| # | 缺陷 | 证据 | 性质 |
| --- | --- | --- | --- |
| 1 | 包装判据读 `entry.fourLines`，FullSerializer 把同一字典的第二次出现写成 `{"$ref":"1"}`，于是恒为 false | g8 `transportPassed=False` 而各条字段实为 `True`；根级 `receipt.fourLines` 完好 | 夹具包装（ammoconda/gorgun 早已加过回退，gull 漏了） |
| 2 | `analyze_probe_experience.ps1` 的 `Peak()` 在 `Set-StrictMode -Version 2.0` 下访问缺失属性抛 `PropertyNotFoundException` | g9 `EXPERIENCE_ANALYSIS_FAILED`；同型错误也在 `bulletking-native-20261026-b5/b6/b12` | **共享分析器**，会打挂任意窗口 |
| 3 | 击杀后 4 s 拆场，而原生群鸦要等 `BossKillCam.EndSequence` 播完才 `TriggerSequence` | g8 死亡 06:40:06.672 抓到 corpse，06:40:07.60 已拆场 | 夹具窗口 |
| 4 | 客机 `BossFixtureFindBoss` 在入场素材开始前返回 null，量具恒报 `replicaTableHit=0` | g10 B `replicaTable=1 hit=0 fields=3(count\|ids)` | 夹具量具 |
| 5 | 观测器只在活体 boss 上采样群鸦，而群鸦挂在 corpse 上 | g12 A `bossRetired=1 outroSeen=0 crowMax=-1` 而产品已 `crows=100` | 夹具观测面 |
| 6 | 修好 5 之后仍不变：`GullRoomAccumulator.Accept` 在 `!bossPresent` 时直接 return，尸体侧读数根本没进累加器 | g14 A：产品 07:22:09.634 `crows=100`，夹具 N4 仍 `crowMax=-1`；且 g14 观察到 47 帧「心跳在走、samples 不增」（`samples=4042` 从 45 s 停到 70 s） | 夹具累加器 |
| 7 | `FindObjectsOfType<GatlingGullOutroDoer>()` 跳过未激活对象，而承载尸体的对象在原生退场开始时通常已 inactive | g15 A：产品 07:28:33.808 `crows=100`，夹具仍 `crowMax=-1`，且 `samples=3967` 同样从 50 s 停到 70 s | 夹具扫描面（库内既有先例：`FourPlayerProgressionScenario.cs:554` 对 FSM 组件记录过同一陷阱） |

### 1) fourLines `$ref`

```powershell
$four = if ($null -ne $entry) { $entry.fourLines } else { $null }
if ($null -eq $four -or $null -eq $four.room) { $four = $receipt.fourLines }
```

### 2) 严格模式下的属性读取

`tests/ProbeBossRoutePlan.ps1:3` 的 `Set-StrictMode -Version 2.0` 被
`run_real_play_probe.ps1:131` dot-source 后留在同一会话，随后同进程调用的 analyzer
继承了它。诊断行本身是异构的（`send=` 没匹配到的那一行就没有 `sendErrors` 属性），
所以 `$_.$Property` 必须防御式读取。同一处 `Where-Object lossText` 也按同一规则改写。

这不只是 gull 的问题：`build/bulletking-native-20261026-b12/experience-analysis-error.txt`
是逐字相同的报错，b5/b6 同样。

### 3) 击杀后观察窗

`fixture.json` 增加 `postKillHoldSeconds: 30`，`run.ps1` 像 ammoconda 一样转发到
`-etgm-boss-post-kill-hold-seconds`。未加前 g8 的 corpse 抓到后 0.9 s 就拆场。

### 4) 替身表按 id 寻址

产品 `SnapshotBossIntroSpriteForActor` 依赖 `SnapshotBossIntroIdForActor`，后者遍历
`enemyStates` 找 `ReferenceEquals(state.actor, actor)`；客机入场前 body renderer 是关的，
房间敌人扫描返回 null，整窗读到 `hit=0`。夹具改用产品自己的 `SnapshotBossIntroSprite(int)`
按表内 id 寻址（id 来自表本身，不预设产品选了哪个 id）。

### 5) 尸体侧群鸦读数

`SampleGullRoomFrame` 原来在 `boss == null` 时直接返回；补 `FillGullCorpseOutro`，
只在活体缺失时读场景里真实存在的 `GatlingGullOutroDoer`。判据是
`m_extantCrows` **可读**（原生在 `TriggerSequence` 里才 `new` 它），
仅对象存在不记为已观测——否则每具尸体都会在起飞前被记成 outro seen。

### 6) 累加器丢弃尸体侧样本

`Accept` 的第一段是 `if (!sample.bossPresent) { BossRetired = true; return; }`，
于是第 5 处修好后读到的 `crows=100` 在进入 `CrowMax` 之前就被丢掉了。
抽出 `AcceptOutro` 供活体与尸体两条路径共用；`BossRetired` 语义不变。
这条也可由体外的 `samples` 计数独立证实：g14 的 `GULL-ALIVE` 心跳从 45 s 到 70 s
一直停在 `samples=4042`，说明循环仍在跑、只是有效样本被上面的 return 吃掉了。

### 7) 未激活对象扫不到

第 6 处修好后 g15 仍然 `crowMax=-1`，`samples` 也照样停在 `3967`。原因是尸体承载对象
在原生退场开始时已经 inactive，而 `Object.FindObjectsOfType<T>()` 不含未激活对象。
改成 `Resources.FindObjectsOfTypeAll(typeof(GatlingGullOutroDoer))`。
仓库里已有同型先例：`tests/FourPlayerProgressionScenario.cs:551-561` 记录过
「只能靠 `Resources.FindObjectsOfTypeAll(fsmType)` 扫到子物体/未激活物体上的那一台」。

## 8)–12) 尸体读数链路与包装判据（后续五处）

| # | 缺陷 | 证据 | 性质 |
| --- | --- | --- | --- |
| 8 | `GullRoomSample` 是 struct，`FillGullCorpseOutro(sample)` 按值传递，写入全部丢失 | g23 诊断 `withCrows=1` 而 `crowMax=-1` | **我引入的缺陷**，靠诊断行锁定 |
| 9 | 我一度把 `Resources.FindObjectsOfTypeAll` 放在活体每帧路径，造成启动期 `FRAME_HEARTBEAT_STALLED` | g22 连续停顿 | **我引入的性能回归**，已移除 |
| 10 | `ReadGullReplica` 在 sprite 解析失败时 `return reading`，群鸦读取在它之后 ⇒ `boss==null` 永远读不到 | g35 B 端 `replicas=0` 而产品画出 102 部件 | 夹具顺序 |
| 11 | 客机副本被产品保活（`Normal`/`IsGone=false`），永远不会走 `!bossPresent` 退休分支 | g36 B `crowMax=100` 但 `bossRetired=0` | 夹具寿命判据 |
| 12 | 包装 `Test-GullFieldObserved` 读 `$receipt.observation`（实际在 `roomEntry.observation`），且从 `observedSeconds` 属性取窗口秒数（该属性不存在，只在 `notes` 文本里） | g38 五格全部实测仍 `presentationPassed=False` | 夹具包装 |

第 10 处补在产品只读快照 `SnapshotGullOutroCrowForActor`（`src/EtgMultiplayerGullOutro.cs`），
与 #316 的 `SnapshotBossIntro*` 同一约定：返回值全部是值拷贝、不返回活引用、不改写入时机。
客机的群鸦由产品按 0xB7 自建（`replica.birds`），原生 `GatlingGullOutroDoer.m_extantCrows`
在客机永远是 null，因为产品特意不跑 `TriggerSequence`。

第 11/12 处让 N4/N5 在两端自洽：退休由**退场证据**（非空群鸦表）驱动，而不是「找不到 actor」；
`crowMax=0` 不再当作有效证据（那是"退场尚未开始"，会冻结整窗）。

## g39 / g40 最终结果

g39 用含诊断的产品候选 `09C8A428…` 首次达成双端 `NATIVE_OBSERVED_REVIEW_REQUIRED`；
随后删除仅供本轮定位的诊断日志，重新构建得 `4AC9A3AD…`，g40 在同一通道复核通过。
最终产品候选：`4AC9A3ADE566C8431698E2233F954E8EA652DAB83AC39D30C46127BB2EFE1126`
（未正式部署）。`NATIVE_OBSERVED_REVIEW_REQUIRED`、
`transportPassed=True`、`presentationPassed=True`、`runnerError=None`：

g39 与 g40 两端读数逐字一致：

| 角色 | N4 | N5 |
| --- | --- | --- |
| A（主机） | `bossRetired=1 outroSeen=1 crowMax=100` | `crowMax=100 crowVfx=VFX_Crow outroSeen=1 bossRetired=1` |
| B（客机） | `bossRetired=1 outroSeen=1 crowMax=100` | `crowMax=100 crowVfx=- outroSeen=1 bossRetired=1` |

B 端 `crowVfx=-` 是预期：客机没有原生 `CrowVFX` 引用（产品只保留模板），
主机侧 `VFX_Crow` 已确认。入场侧客机 `GULL INTRO summary voices=1 audio=18 shakes=1 music=1/1`。

性能（同轮原生帧表按窗口切分，非 GPU/跨机/Steam 终验）：

g40（击杀帧 7595）：

| 窗口 | 帧数 | p50 | p95 | p99 | max | >50 ms |
| --- | --- | --- | --- | --- | --- | --- |
| A 战斗 300–7595 | 7223 | 8.159 | 16.463 | 24.803 | 138.886 | 5 |
| A 群鸦退场 7595+300 | 301 | 7.130 | 19.313 | 27.749 | 94.682 | 1 |
| B 战斗 300–7595 | 7234 | 8.289 | 13.671 | 21.450 | 86.330 | 9 |
| B 群鸦退场 7595+300 | 301 | 7.247 | 15.355 | 19.080 | 22.060 | 0 |

g39 同窗口读数相近（A 战斗 p95 16.434 / 退场 p95 16.484；B 战斗 p95 13.314 / 退场 p95 14.590），
两轮一致，不取单轮最优。

## 13)–14) 离线判据的两处复核

| # | 缺陷 | 证据 | 性质 |
| --- | --- | --- | --- |
| 13 | `static-gate.ps1` 用 `& git show 996fe34c:src/EtgMultiplayerBosses.cs` 取 base，原生进程 stdout 按本机代码页 GB2312(936) 解码，CJK 注释成乱码后连换行都被吞掉 | `product-block-destroy`/`-shadow-write` 恒 `FAIL`，base 块 797 B vs HEAD 788 B；同块按 UTF-8 取字节则逐个相同 | 夹具 gate（环境相关，假 DIFF） |
| 14 | `Test-GullHeightSourceSymmetric` 的取字助手只读顶层 `observation`，而真收据在 `roomEntry.observation` 下 | g39/g40 都写着 `heightSource{A=gullAnimator.GetBounds, B=replicaTable.GetBounds, verdict=incomplete}` | 夹具包装（与第 12 处同型，漏改一处） |

第 13 处的判据：`[Console]::OutputEncoding`/`$OutputEncoding` 显式设为
`UTF8Encoding($false)`（与 `tests/test_hybrid_evidence_chain.ps1:26` 同一做法），
之后 `static-gate` 由 `FAIL(2)` 变 `PASS(77 checks)`。
这条闸门的期望值是**基准提交字节相等**，不是「我这一轮没动 `src/EtgMultiplayerBosses.cs`」；
`git diff src/EtgMultiplayerBosses.cs` 为空只说明工作树与 HEAD 一致，真正的比对发生在
`996fe34c` 与 HEAD 之间 —— 那里确实有 #80 自己的 `FinishGullIntroPresentation(id)` 收尾调用，
所以「块内容变了」本身并不稀奇，稀奇的是它连**没有变**的块也判不等。

第 14 处修好后，用修订后的包装函数对**已保留**的 g39/g40 收据重算（不改写原日志）：
`observed=True/True`、`heightA=gullAnimator.GetBounds heightB=replicaTable.GetBounds`、
`verdict=same-source`。重算只回答「包装判据在真收据上是否成立」，不把 g39/g40 原轮升格为新观测。

## 离线闸门（本轮终态）

| 闸门 | 结果 |
| --- | --- |
| `static-gate.ps1` | `PASS`，77 checks，`failures=[]` |
| `observation-gate.ps1` | `OBSERVATION-GATE-PASS checked=29 failed=[]` |
| `room-variant-gate.ps1` | `ROOM-VARIANT-GATE-PASS checks=7 (positive=6, negative=1)` |
| `transport-gate.ps1` | `TRANSPORT-GATE-PASS checked=4 failed=[]` |
| `analyze_gull_presentation.py --self-test` | `SELFTEST-PASS positives=2 negatives=20` |

## 15)–17) N1 影子/枪的读数口径

收据复查先看到的是 B 端 N1：`gunActive=0 animatorEnabled=0 shadowEnabled=0`，而 A 端是 `1/1/1`。
逐字段回读源码后，这三处都是**夹具读数**问题，不是产品缺陷：

| # | 缺陷 | 证据 | 性质 |
| --- | --- | --- | --- |
| 15 | 影子两端读的不是同一个量：A 读 `GatlingGullIntroDoer.m_shadowAnimator.enabled`（组件是否启用），B 读 `ShadowObject` 的 renderer | g40 A `shadowEnabled=1` / B `0` | 夹具量具 |
| 16 | 影子只有 `bool shadowEnabled`，读不到 renderer 时与「读到且为 0」写成同一个 0 | 行里无法区分 | 夹具量具（与第 10/12 处同型） |
| 17 | 枪表只有 actor 寻址入口；客机复刻体不在 `enemyStates` 时 actor 版本返回 MISSING，读成 `gunActive=0` | 与第 4 处 sprite 表同坑，sprite 已修、gun 漏了 | 产品只读访问面 + 夹具 |

第 15 处的判据是原生自己：`ToggleShadowVisiblity`（`decompiled/GameActor.cs:1065`）与
`GatlingGullIntroDoer` 的相位 8（`decompiled/GatlingGullIntroDoer.cs:499`）改的都是
`ShadowObject` 的 `Renderer.enabled`，产品发/收 bit6 用的也是它 —— 夹具原来的 A 侧读的是另一个字段。
两端现在同读 `GameObject boss.ShadowObject → tk2dSprite.renderer.enabled`。

第 16 处把影子改成三态：`shadowReadable` 为假时行里写
`unobserved(shadow-missing:shadowRenderer)`，包装的 `Test-GullFieldObserved` 按子串拒绝
（它能出现在行中间，前缀判不够）。离线侧配了正负控：读不到 ⇒ 该 token 出现且不出现
`shadowEnabled=0`；读到且关 ⇒ `shadowEnabled=0` 且不出现该 token。

第 17 处在产品只读区新增 `SnapshotBossIntroGun(int id)`（与第 7 处 `SnapshotBossIntroSprite(int)`
对称，仍只返回值拷贝），夹具按 sprite 行自己的 id 读枪、actor 版本仅作回退；
`rendererReadable=false` 时 `gunActive` 保持 -1，不再写 0。

这三处改动必须重新取一次原生窗口才能作数：g40 的 B 列是在旧量具下产生的。
候选见下节。

## g41 候选

`build_and_run.ps1 -BuildOnly` 产出
`30B35F8CC53DCA5E570ABB418EF911A6FB130EBD24B1115BAFFF4C7DFAAE38BF`（未部署）。
`-BuildOnly` 不是字节可复现的（编译时间戳进 PE 头），身份以**实际加载的**那一份字节为准。
夹具 `CompileOnly` 预检 `errors=0 sources=136`（`build/compile-preflight-boss-presentation-gull-room-20261026-114243-297`，
`RealPlayProbe.dll` `13A0F4AF…`）。

### 本轮作废的两次启动

- g41/g41b/g41c：我把 `-ClientSaveDirectory build/gull-savedir-20261026`（空目录）传给了包装。
  runner 在 `run_real_play_probe.ps1:544-549` 硬校验目录里必须有 `SlotA.save`，直接抛
  `ClientSaveDirectory must contain SlotA.save.`；**游戏没有启动**，也没有产生窗口。
  这正是 `docs/current/issue80-prereg.md:761` 记的已知边界（空临时档位需要先有一个真实新档种子）。
- 作废轮不记作产品结论，也不记作夹具缺陷；g39/g40 的部署方式本来就是不带该参数
  （g40 收据 `useProgression.clientSaveDirectoryBound=false`），g42 按同样方式重跑。
- 作废轮的临时产物（`compile-preflight-gull-g41*`、`gull-g41*-stdout.log`）已在本轮清理中删除。

## 18) 影子读数取错层（g42 暴露）

g42（候选 `30B35F8C…`，A/B 两端都跑完整窗）结论：`status=INCOMPLETE(native-presentation-not-implemented)`，
`transportPassed=True`、`presentationPassed=False`、`runnerError=None`。A 端 N1/N2/N4/N5 全绿，
B 端只有 `shadowEnabled=unobserved(shadow-missing:shadowRenderer)` 一条不过 —— 这正是本轮新增的
三态闸门在起作用（旧写法会把它写成 `shadowEnabled=0` 并通过）。

B 端同一窗口的产品侧读数证明影子**在**：
`replica visuals: ... shadowOn=1 ...`、`replica silhouette id=37 guid=ec6b674e… shadow=1`。
根因是我把新加的 `ShadowObject` 读取留在了 `if (intro != null)` 块里：客机复刻体**没有**
`GatlingGullIntroDoer`（产品只回放替身表），所以整段被跳过，`shadowReadable` 恒为 false。

改法（第 18 处）：把影子读移到 `intro` 块之外，并且按原生自己的写法读
`ShadowObject.GetComponent<Renderer>()`（`decompiled/GameActor.cs:1065` 的
`ToggleShadowVisiblity` 写的就是 `Renderer.enabled`），不再要求它必须是 `tk2dSprite`；
`ShadowObject` 存在即记 `shadowReadable=1`（对象在但渲染器读不到时 `shadowEnabled` 保持 0，
这与「读到且关」在读数上仍可区分：前者会同时留下 `shadowReadable` 的语义边界——
g42 之后这一类只能在 `ShadowObject == null` 时出现）。

## 19) 影子读的是「房敌人表里的那个 Gull」，不是产品画的那个（g43 暴露）

g43（同一候选 `30B35F8C…`，夹具已带第 18 处修复）仍是
`INCOMPLETE(native-presentation-not-implemented)`，B 端只有 `shadowEnabled=unobserved(...)` 不过。
产品侧同一窗口写着 `replica silhouette id=37 guid=ec6b674e… shadow=1`、`shadowOn=1`，
说明影子确实被画了；而夹具读到的那个 `AIActor.ShadowObject` 是 null。

原因在**对象**而不是读数：`BossFixtureFindBoss` 走 `room.GetActiveEnemies`，客机复刻体不在房敌人表里
（产品把它登记在自己的 `enemyStates`），观测器从头到尾拿着**另一个** Gull。同一窗口
`ReadGullReplica` 能读到替身表，是因为它在第 4 处已经改成按表内 id 寻址，绕过了这个问题；
影子这一路没绕。

第 19 处：客机侧改读产品真正在画的那个 actor —— 复用既有 `BossFixtureFindReplicaBoss()`
（它读产品 `enemyStates` 里同 GUID 的 actor），按 0.5 s 与替身扫描同一节奏缓存，
不进每帧路径；`GULL-SAMPLE` 行新增 `actors=read=<room|replica> boss=... replica=...`，
把「看的是谁、各自有没有影子、影子开没开」逐窗落成可核对的一行。
下一次窗口若两侧都还是 null，那就不是选错对象，而是产品真的没建 —— 这一行负责把两者分开。

## g44：最终候选与双端结果

g44 用候选 `30B35F8CC53DCA5E570ABB418EF911A6FB130EBD24B1115BAFFF4C7DFAAE38BF`
（`build_and_run.ps1 -BuildOnly`，**未正式部署**）在同一真实房间路线重跑，
`status=NATIVE_OBSERVED_REVIEW_REQUIRED`、`transportPassed=True`、`presentationPassed=True`、
`runnerError=None`、`precheckStatus=PASS`、`freshHost=True`、双进程 `disposed=True failures=[]`。

两端读数（g44）：

| 角色 | N1 | N2 | N4 | N5 |
| --- | --- | --- | --- | --- |
| A（主机） | `phases=0..14 runFrames=2517 animators=2 introHeight=108 heightSource=gullAnimator.GetBounds animatorEnabled=1 shadowEnabled=1 gunActive=1` | `samples=5216 gunActive=1 animatorEnabled=1 shadowEnabled=1` | `bossRetired=1 outroSeen=1 crowMax=100` | `crowMax=100 crowVfx=VFX_Crow outroSeen=1 bossRetired=1` |
| B（客机） | `phases=0..13 animators=1 (replicaTable) introHeight=108 heightSource=replicaTable.GetBounds animatorEnabled=1 shadowEnabled=1 gunActive=1 replicaTable=1 hit=1 fields=15` | `samples=5175 gunActive=1 animatorEnabled=1 shadowEnabled=1` | `bossRetired=1 outroSeen=1 crowMax=100` | `crowMax=100 crowVfx=- outroSeen=1 bossRetired=1` |

N3 两端 `native=none(GatlingGullIntroDoer has no phase transition; ticket cell N/A)`，
与 `decompiled/GatlingGullIntroDoer.cs` 的 0–14 单向相位序列一致。
身高口径两端 `same-source`（A `gullAnimator.GetBounds` / B `replicaTable.GetBounds`）。
B 的 `crowVfx=-` 是预期：客机没有原生 `CrowVFX` 引用，主机侧已确认 `VFX_Crow`；
客机群鸦由产品 0xB7 自建，`crowMax=100` 与 A 相同。
g44 的 `GULL-SAMPLE` 首行带 `actors=read=room boss=...shadow=n replica=null` 诊断 ——
入场第 0 帧产品还没建复刻体，0.5 s 后的采样已切到可见的那一个，这就是第 19 处修复生效的直接证据。

性能（同轮原生帧表切分，非 GPU/跨机/Steam 终验；输入保留在
`build/gull-evidence-min/g44-performance.json`）：

| 窗口 | 帧数 | p50 | p95 | p99 | max | >50 ms |
| --- | --- | --- | --- | --- | --- | --- |
| A 战斗 300–8081 | 7709 | 8.404 | 16.209 | 25.184 | 99.506 | 7 |
| A 群鸦退场 8081+300 | 300 | 8.732 | 14.917 | 18.278 | 20.517 | 0 |
| B 战斗 300–6722 | 6361 | 8.625 | 13.736 | 20.790 | 98.356 | 9 |
| B 群鸦退场 6722+300 | 300 | 7.249 | 16.553 | 20.907 | 21.719 | 0 |

切窗基准：每端用自己的 `GULL-OBSERVER exit` 秒数（A 82.05 s → killFrame 8081，B 71.94 s → 6722），
不用对方时钟；`loading=True` 的帧一律剔除。g39/g40/g44 三轮同窗口 p95 均在 13–20 ms 区间。


### g44 输入身份

```
src/EtgMultiplayerBosses.cs                      20d5f043dc5915975af78fe9c8547004dfd9baa097b0f1d9c42731e8f8a69afe
src/EtgMultiplayerGullOutro.cs                   d540134c96da2a5373731d47021c283e9dab59db794384961973c81716818bc2
tests/fixtures/.../RealPlayBossPresentationGatlingGull.cs   fc4a70edce959b8a160ea2f98240053e1d33580377512f44345205603d5d9442
tests/fixtures/.../run.ps1                       cb5ec258098a703bdf80ad7722520d5954178bbb3b307bba7d5728626f9bb7af
tests/fixtures/.../observation-harness.cs.txt     a568b994249e60cbcdf93cb96c9a63da58483ca47fedcd8860f69593c0b5fa68
tests/fixtures/.../static-gate.ps1               3ba14656a5ed134f11bd8e630e8db793b10ee02502a6cedcffc8e46ba05fa837
```

产品：`30B35F8CC53DCA5E570ABB418EF911A6FB130EBD24B1115BAFFF4C7DFAAE38BF`
（`build/EtgMultiplayerMod.dll`，未部署）。g44 收据里 B 端 `N1 shadowEnabled=1 gunActive=1` 与
首行 `actors=read=room … replica=null` 同时成立，说明第 17–19 处补丁已经在该窗生效；
夹具源码此后未再改动，上表即该窗实际加载的夹具字节。
本轮结束时删除了 g44 的原始运行目录（见清理节），保留
`build/gull-evidence-min/g44-observations.json`（状态 + 两端 N1–N5 + notes）与
`build/gull-evidence-min/g44-performance.json`（切窗输入数据）。

## 状态

本票的 `boss-presentation/gull-normal` 通道由 **g44**（最终候选 `30B35F8C…`）达成既定原生双端验收范围；
g39/g40 是同一通道在旧量具下的前序通过，读数见上，不作为最终身份。
`bossintro-gull` arena 通道（显式触发入场/退场）本轮未跑，不作为关闭前置：
它覆盖的是受控 arena 而非真实房间路线，而票面要求的是「真实房间路线」。
关闭评论中明示这一边界。

## 本轮清理

- 测试前声明的输出目录：`build/gull-native-20261026-g4*`（每轮一个，fresh，不复用）、
  `build/gull-offline-final/`（离线闸门回执）、`build/gull-evidence-min/`（轻量取证）。
- `build/` 总量 13,814,320,428 → 12,027,706,164 字节，回收 **1,786,614,264 字节**；
  删除 g42/g43/g44 三个原生运行目录（各约 0.59–0.60 GB）与 3 份启动日志、作废轮预检目录
  与临时切窗脚本。
- 保留：`build/EtgMultiplayerMod.dll`（候选，未部署，4,516,864 B）、
  `build/gull-evidence-min/g44-observations.json` + `g44-performance.json`（本票最终结论的最小证据）、
  `build/gull-offline-final/*`（离线闸门回执 126,315 B）、g39/g40 轻量读数（历史对照）。
- 未删除：`.codegraph`、正式插件 `BepInEx/plugins/EtgMultiplayerMod.dll`（本轮未部署，
  `formal-files` 前后一致）、游戏资源、存档与配置。
- 三次原生窗口都在 `process-finalization.json` 里 `disposed=true`、`failures=[]`；
  清理前复查无残留游戏进程。g42/g43 的运行目录已删，重放需重跑，不写作「可原样回放」。

## 验收边界

- 受控真实一层 Boss 房不等于自然闯关路线。
- 音频只到 L2/L3（PostEvent + 持续 voice 采样），无 L4 人耳/录音对照。
- 本地双端性能不是 GPU、跨机或 Steam 终验。
- 群鸦 100 只是原生 `TriggerSequence` 的固定数量，本票只证明它被如实复制，
  不声称逐只轨迹与原生完全一致。
