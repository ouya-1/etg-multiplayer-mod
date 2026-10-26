# #85 Ammoconda/Bashellisk 原生双端窗记录（2026-10-26）

关联：[#85](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/85)、伞票
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。
base = `main` @ `5335d46d`；lane = `etgm-85-a4`，分支 `feature/boss-ammoconda-85-332`。

取代 #85 的三次 `BLOCKED(instrument:death-chain-close-not-reached)`（M3c / M3c2 / M3c3）。

## 1. 上一轮为什么停

三窗共同现象：`closeReason=MISSING(close)`、`summarize-reason=pending`、
`stageSeconds=null`、`deathChain=pending`、`BASHELLISK-RESULT=0`。

历史读数（M3c3，`native-m3c3-20261025-072916`，136.7 s）：

```
BASHELLISK-DEATH-HOST phase=host edge=1 inferred=1 segmentsLast=12 segmentsMax=12 hpLast=4.9 seconds=43.9
```

死亡边沿在观察相对时间 **43.9 s** 被接受，兜底阈值 `FallbackAfterSeconds=55`，
所以兜底要等到 **98.9 s**；进程在观察窗内被夹具收尾，协程被杀 ⇒ **它的 `finally` 从不执行**
（迭代器状态机被宿主丢弃）。M3c2 加的 `try/finally` 因此从未跑过。

## 2. 本轮修掉的量具缺陷（全部在 tests/gate，`-- src` = 0）

### 2.1 收尾权交给夹具（本票核心，对应 #92 的同类修复）

`tests/RealPlayBossPresentationFixture.cs` 在 #92 已新增可选收尾钩子
`Action<RealPlayProbe> BossFixtureObserverFinalize`，`BossFixtureChecks()` 的 `finally`
**先**关量具、**后**发 teardown 快照。本票把 Bashellisk 量具接上去：

- `FinalizeBashelliskObservation()`：`CloseStages("teardown")` + `Summarize()`；
- `BashelliskStarted` 守卫：从未进房的失败窗不发表任何 N 值；
- `BashelliskSummarized` 守卫：循环自身出口与收尾钩子只发布一次。

**效果**：两窗的 `closeReason` 从 `MISSING(close)` 变成 `teardown`，
`BASHELLISK-RESULT` / `N1..N5` 两端都真正发布出来了。

### 2.2 客机样本计数恒 0

`BashelliskObservationState.Client()` 从不递增 `Samples`（只有 `Host()` 里 `Samples++`），
所以回执对一直在采样的客机打印 `samples=0`，读起来像「客机没跑」。
t1 实测客机 `samples=0` 而同窗 `BASHELLISK-REPLICA` 有 58 行读数。

修：`Client()` 同样计数。t2 客机 `samples=287`。

### 2.3 N1 从未接线

状态机有 `Intro(seen, start, end, clientPhases, clientIntroSprites)`，但**全文件无调用点**，
于是 N1 两端恒 `intro seen=0 start=-1`。而同窗共享夹具自己的行是
`intro seen=1 start=5893 end=8124 card=1 bar=1`（主机）与
`intro seen=1 start=4128 end=5113 card=1 bar=1 clientFrames=985 clientPhases=4`（客机）。

⇒ 这是量具断线，不是产品没入场。

修：新增 `RefreshBashelliskIntroState()`，从共享夹具的
`BossFixtureIntroSeen / BossFixtureIntroStartFrame / BossFixtureIntroEndFrame /
BossFixtureClientPhases / BossFixtureClientIntroSprites` 读，每次发布前刷新。
t2 两端 N1 变为 `seen=1`，客机 `clientPhases=4 clientIntroSprites=2`。

### 2.4 包装三处（#86/#89 同族）

| 缺陷 | 旧判据 | 后果 |
| --- | --- | --- |
| `FloorCount = targetFloor` | 层数绑目标层 | `tests/run_real_play_probe.ps1:263` 要求 boss-room-entry **恰好 2 层**；目标 2 层时凑巧成立，其它层必崩。改为常量 2 |
| pin 两端同判 | `pinUsed -ne pinBossRoom`（两端） | pin 是主机权威，客机明写 `pinAuthority=client(n/a)`、`pinUsed=false` ⇒ 每个客机窗判红（#86 已记录同一缺陷）。改为主机硬判据 + 客机只禁止自称 host |
| `presentation = status -eq 'PASS'` | 读 `observation.status` | 只读观察器**永不写 PASS**（`INCOMPLETE(native-readings-recorded; …)`）⇒ 每个真实窗判红（#89 同一缺陷）。改为判 N1–N5 都已发布且不含 `input-missing:` |

编译前门也需同步：`compile-gate-harness-api.cs.txt` 的
`RegisterBossPresentationFixture` stub 是 3 参数，共享夹具已加第 4 个可选收尾参数
⇒ 不同步就 `CS1501`。已加。

`static-gate.ps1` 44 → **53**（新增 6 项收尾钩子断言，含负控）。

## 3. 原生双端窗

| 窗 | 结果 | 关键读数 |
| --- | --- | --- |
| t1 `native85-20261026-183516` | `NATIVE_OBSERVED_REVIEW_REQUIRED`（transport/presentation 双真） | 收尾钩子生效，两端首次发布 N1–N5；但客机 `samples=0`、两端 N1 `seen=0`（§2.2/§2.3） |
| t2 `native85-20261026-184013` | 同上 | N1 两端 `seen=1`；客机 `samples=287`。逐节死亡仍缺（§4） |

t2 两端实测：

```
A: N1 intro seen=1 start=5893 end=8124
   N2 roleScope=host hostSegments first=11 max=13 last=13 growEvents=2
   N3 roleScope=host pickupMax=2 midPickupEdges=2 feedCompleted=1 grows=2
   N4 hostDeath=1 deathEdgeInferred=1 …(逐节读数见 §4)
   N5 hostRetired=1 samples=302
B: N1 intro seen=1 start=4128 end=5113 clientPhases=4 clientIntroSprites=2
   N2 roleScope=client clientFramesMax=1 clientPartsMax=12
   N3 roleScope=client clientPartsGrowth=1
   N4 hostDeath=0 … clientDeathStreams=0
   N5 clientRetired=1 headController=1 samples=287
```

主机侧节段**确实在长**（`first=11 → max=13`，`growEvents=2`）且吞食强化完成
（`pickupMax=2 midPickupEdges=2 feedCompleted=1`）—— 对应票面的 `ammoconda-fed` 形态。

## 4. 阻塞本票的产品缺陷（已登记，不在本票修）

### 4.1 主机死亡采集一次失败就丢弃整条流 → 客机永远收不到逐节死亡

主机打死 Boss 后立刻：

```
Bashellisk death observation failed: System.InvalidOperationException: Bashellisk legacy sampled material changed
  at EtgMultiplayer.BashelliskDeathResources.CaptureMaterial (tk2dBaseSprite sprite)
  at EtgMultiplayer.BashelliskDeathSampler.Sample (...)
  at EtgMultiplayerPlugin.<ObserveBashelliskDeathIterator>b__29 (...)
```

`src/EtgMultiplayerBashelliskDeathCapture.cs:251`：

```csharp
try { SampleBashelliskCapture(pair.Value); PublishBashelliskCapture(pair.Value); }
catch (Exception error) { expired.Add(pair.Key); BashelliskCaptureFailed(error); }
```

⇒ 一次采样异常 = capture 出字典 = 死亡流永久终止。全 run `publish lines = 0`。
客机只收到「权威清房」（`Client applied the authoritative room clear of BashelliskRoom01`），
`clientDeathStreams=0 clientDeathPartPeak=unobserved terminal=0`。

抛点守卫在 `src/EtgMultiplayerBashelliskDeathResources.cs:172`，要求采集到的精灵与 legacy 资源
在 layer / SortingOrder / sortingLayerID / ignoresTiltworldDepth / sharedMaterial 上逐字段相等。

**已登记 #347**。本票 `-- src` 保持 0。

### 4.2 因此 N4「逐节死亡」格在本票内仍为 UNCOVERED

`N4` 的主机侧只有 `hostDeath=1 deathEdgeInferred=1`，节段末态因 actor 同帧销毁记
`unobserved(phase-absent:post-death-actor-removed)`；客机侧整格缺失。
按票面「只有源码、编译、离线替身、启动或缺样本不能关闭」，**本票不满足关闭条件**。

## 5. 离线门

| 门 | 项数 |
| --- | --- |
| `static-gate.ps1` | **53**（含 6 条收尾钩子断言与 1 条负控） |
| `selfcheck.ps1` | `OBSERVATION-GATE-MUTANTS checked=7 caught=7 compiled=7 acceptIntact=6` |
| `compile-gate.ps1` | 真 csc 离线编译，`exit 0` |
| 编译 | `sources=136` / `FIXTURE_INCLUDED=True` |

## 6. 验收边界

- 受控原生 prefab 房 ≠ 自然二层路线。
- 音频只到 L2/L3。
- 同机双端不是 Steam / 异地四端终验。
- 本轮**不做**性能验收结论（未做同机使用隔离）。
- `NATIVE_OBSERVED_REVIEW_REQUIRED` 只代表夹具与传输通过，**不代表本票矩阵的 N1–N5 全部覆盖**。

## 7. 清理

见 §8；两窗原始目录在收口后退役，判定所需读数保留于本文件。

## 8. 两窗原始读数（退役前抽取）

### native85-20261026-183516
- wrapper: `NATIVE_OBSERVED_REVIEW_REQUIRED` transport=True presentation=True err=None

#### A (21839 lines)

```
BOSS-FIXTURE intro seen=1 start=5840 end=8120 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
Bashellisk death observation failed: System.InvalidOperationException: Bashellisk legacy sampled material changed
Bashellisk death observation failed: System.InvalidOperationException: Bashellisk legacy sampled material changed
BOSS-FIXTURE BASHELLISK-DEATH-HOST phase=host edge=1 inferred=1 segmentsLast=14 segmentsMax=14 hpLast=8.0 seconds=48.5
BOSS-FIXTURE BASHELLISK-RESULT product=57b1b248(env) role=A room=BashelliskRoom01@248,95 samples=305 hpFirst=899.6 hpLast=8.0 hpMax=1799.2 stageSeconds={fight=48.5,death=0.0,retire=29.9} closeReason=teardown summarize-reason=teardown fallbackAfterSeconds=-1 deathChain=closed-by-death-edge fixtureHea
BOSS-FIXTURE BASHELLISK-N1 intro seen=0 start=-1 end=-1 clientPhases=0 clientIntroSprites=0 introSource=generic-gull-only
BOSS-FIXTURE BASHELLISK-N2 roleScope=host hostSegments first=11 max=14 last=14 growEvents=3 clientFramesMax=unobserved(phase-absent:no-replica-frames) clientPartsMax=unobserved(phase-absent:no-replica-parts)
BOSS-FIXTURE BASHELLISK-N3 roleScope=host pickupMax=2 midPickupEdges=3 feedCompleted=1 grows=3 clientPartsGrowth=0
BOSS-FIXTURE BASHELLISK-N4 hostDeath=1 deathSegments=unobserved(phase-absent:post-death-actor-removed) deathSegmentsMin=unobserved(phase-absent:post-death-actor-removed) gone=unobserved(phase-absent:post-death-actor-removed) deathEdgeInferred=1 clientDeath=0 clientDeathStreams=0 closed=0 views=0 ter
BOSS-FIXTURE BASHELLISK-N5 hostRetired=1 clientRetired=0 headController=0 samples=305
```

#### B (24968 lines)

```
BOSS-FIXTURE intro seen=1 start=4149 end=5141 card=1 bar=1 clientFrames=992 clientSprites=2 clientPhases=4
BOSS-FIXTURE BASHELLISK-RESULT product=57b1b248(env) role=B room=BashelliskRoom01@248,95 samples=0 hpFirst=-1 hpLast=0.0 hpMax=0.0 stageSeconds={fight=-1(reason=no-edge),death=-1(reason=no-edge),retire=-1(reason=no-retire)} closeReason=teardown summarize-reason=teardown fallbackAfterSeconds=-1 death
BOSS-FIXTURE BASHELLISK-N1 intro seen=0 start=-1 end=-1 clientPhases=0 clientIntroSprites=0 introSource=generic-gull-only
BOSS-FIXTURE BASHELLISK-N2 roleScope=client hostSegments first=-1 max=0 last=0 growEvents=0 clientFramesMax=1 clientPartsMax=13
BOSS-FIXTURE BASHELLISK-N3 roleScope=client pickupMax=0 midPickupEdges=0 feedCompleted=0 grows=0 clientPartsGrowth=1
BOSS-FIXTURE BASHELLISK-N4 hostDeath=0 deathSegments=unobserved(phase-absent:no-death-edge) deathSegmentsMin=unobserved(phase-absent:no-death-edge) gone=unobserved(phase-absent:no-death-edge) deathEdgeInferred=0 clientDeath=0 clientDeathStreams=0 closed=0 views=0 terminal=0 clientDeathPartPeak=unobs
BOSS-FIXTURE BASHELLISK-N5 hostRetired=0 clientRetired=1 headController=1 samples=0
```

### native85-20261026-184013
- wrapper: `NATIVE_OBSERVED_REVIEW_REQUIRED` transport=True presentation=True err=None

#### A (21678 lines)

```
BOSS-FIXTURE intro seen=1 start=5893 end=8124 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
Bashellisk death observation failed: System.InvalidOperationException: Bashellisk legacy sampled material changed
Bashellisk death observation failed: System.InvalidOperationException: Bashellisk legacy sampled material changed
BOSS-FIXTURE BASHELLISK-DEATH-HOST phase=host edge=1 inferred=1 segmentsLast=13 segmentsMax=13 hpLast=12.3 seconds=47.9
BOSS-FIXTURE BASHELLISK-RESULT product=57b1b248(env) role=A room=BashelliskRoom01@248,95 samples=302 hpFirst=899.6 hpLast=12.3 hpMax=1799.2 stageSeconds={fight=47.9,death=0.0,retire=29.9} closeReason=teardown summarize-reason=teardown fallbackAfterSeconds=-1 deathChain=closed-by-death-edge fixtureHe
BOSS-FIXTURE BASHELLISK-N1 intro seen=1 start=5893 end=8124 clientPhases=0 clientIntroSprites=0 introSource=generic-gull-only
BOSS-FIXTURE BASHELLISK-N2 roleScope=host hostSegments first=11 max=13 last=13 growEvents=2 clientFramesMax=unobserved(phase-absent:no-replica-frames) clientPartsMax=unobserved(phase-absent:no-replica-parts)
BOSS-FIXTURE BASHELLISK-N3 roleScope=host pickupMax=2 midPickupEdges=2 feedCompleted=1 grows=2 clientPartsGrowth=0
BOSS-FIXTURE BASHELLISK-N4 hostDeath=1 deathSegments=unobserved(phase-absent:post-death-actor-removed) deathSegmentsMin=unobserved(phase-absent:post-death-actor-removed) gone=unobserved(phase-absent:post-death-actor-removed) deathEdgeInferred=1 clientDeath=0 clientDeathStreams=0 closed=0 views=0 ter
BOSS-FIXTURE BASHELLISK-N5 hostRetired=1 clientRetired=0 headController=0 samples=302
```

#### B (24462 lines)

```
BOSS-FIXTURE intro seen=1 start=4128 end=5113 card=1 bar=1 clientFrames=985 clientSprites=2 clientPhases=4
BOSS-FIXTURE BASHELLISK-RESULT product=57b1b248(env) role=B room=BashelliskRoom01@248,95 samples=287 hpFirst=-1 hpLast=0.0 hpMax=0.0 stageSeconds={fight=-1(reason=no-edge),death=-1(reason=no-edge),retire=-1(reason=no-retire)} closeReason=teardown summarize-reason=teardown fallbackAfterSeconds=-1 dea
BOSS-FIXTURE BASHELLISK-N1 intro seen=1 start=4128 end=5113 clientPhases=4 clientIntroSprites=2 introSource=generic-gull-only
BOSS-FIXTURE BASHELLISK-N2 roleScope=client hostSegments first=-1 max=0 last=0 growEvents=0 clientFramesMax=1 clientPartsMax=12
BOSS-FIXTURE BASHELLISK-N3 roleScope=client pickupMax=0 midPickupEdges=0 feedCompleted=0 grows=0 clientPartsGrowth=1
BOSS-FIXTURE BASHELLISK-N4 hostDeath=0 deathSegments=unobserved(phase-absent:no-death-edge) deathSegmentsMin=unobserved(phase-absent:no-death-edge) gone=unobserved(phase-absent:no-death-edge) deathEdgeInferred=0 clientDeath=0 clientDeathStreams=0 closed=0 views=0 terminal=0 clientDeathPartPeak=unobs
BOSS-FIXTURE BASHELLISK-N5 hostRetired=0 clientRetired=1 headController=1 samples=287
```

### 清理记录

| 项 | 值 |
| --- | --- |
| 退役范围 | `build/native85-20261026-{183516,184013}/`（两端 `player.log`、截图、生成对象表、编译产物），`build/compile85-*`、`build/lane-85-a2/offline-gates` |
| 清理前占用 | 1,464,962,776 B（约 1.36 GiB） |
| 清理后 | 0 B（本 lane `build/` 内不再保留 #85 整窗） |
| 保留 | 本文件 §8 的逐窗读数、`run.ps1`/`fixture.json`/gate 等工作输入 |
| 未清理 | 无（`EtG` 进程数 = 0） |
| 说明 | 删除后 `player.log` 行号级回放失效；N1–N5 与死亡失败栈已逐字保留在 §8/§4 |

---

# 2026-10-27 追加：死亡流打通，客机逐节死亡首次取得真实读数

base = `origin/main` @ `fd9272d7`；lane = `etgm-85-a5`，分支 `feature/boss-ammoconda-85-332`。
候选 = `tools/build_review_candidate.ps1 -RetainCandidate` 构建的
`local/issue4-20261027-070018624-9f08e55c/EtgMultiplayerMod.dll`
（sha256 `de63ce3a281e164ed41174430a782abe93e5d56738fea2322a6b37e2e35579ba`，4,538,368 B，
`HEAD` 干净、`-- src` 相对上一轮仍为 0）。

## A. §4 的两条阻塞都已解除（不在本票实现，随 #347 入 main）

§4.1 记录的主机死亡采样一次异常即丢弃整条流，已由 #347 修好：
`src/EtgMultiplayerBashelliskDeathResources.cs:172` 起不再要求采集到的精灵与 legacy 资源逐字段相等，
未入目录的材质改为 `ResolveLegacyForCapture` 回落到声明的 legacy 资源，采样不再抛。
本窗主机侧 **0 次** `Bashellisk death observation failed`，`publish seq=2/3/4`、
`capture end steps=14 samples=154` 全是正常收尾。

§4.2 因此 N4「逐节死亡」在本票内**已不再是 UNCOVERED**。

## B. 本轮修掉的量具缺陷（`-- src` = 0，全在 tests/gate）

### B.1 客机逐节死亡读数结构上永远取不到（夹具缺陷，不是产品零值）

`ClientPartsAtDeath` 只在 `!sample.ReplicaAlive` 分支采样副本部件数；而死亡视图本身会销毁副本，
所以这一格在结构上恒为 `unobserved`。上一轮报的 `clientDeathPartPeak=unobserved` 是这个缺陷的产物，
**不是产品没发死亡表现**。

改为从死亡视图自己的场景对象读数（`tests/fixtures/boss-presentation-ammoconda-room/RealPlayBossPresentationBashellisk.cs`）：
`BashelliskClientSample` 新增 `HasDeathViewObjects` / `DeathViewParts` / `DeathViewEffects`，
Unity 侧采样器用 `FindObjectsOfType` 数 `EtgmBashelliskDeath_*`（精灵）与
`EtgmBashelliskDeathFx_*`（粒子系统）；观察状态记录 `ClientDeathViewPartPeak` /
`ClientDeathViewEffectPeak`。N4 行相应拆成三格：

- `clientDeathPartPeak=` / `clientDeathEffectPeak=` —— 死亡视图自己的对象（新的逐节判据）
- `clientReplicaPartsAtDeath=` —— 旧事实，现在诚实标注
  `unobserved(phase-absent:replica-destroyed-by-death-view)`

### B.2 离线自检补三条断言与一个负控

`BashelliskSelfCheck.cs` 新增 `ScenarioDeathStreamWithoutViewObjects`：
有死亡流、没有死亡视图对象时必须报 `unobserved(phase-absent:no-death-view-parts)`，
不许退化成 0，也不许拿流表冒充逐节读数。断言数 18 → 21，
`OBSERVATION-GATE-CHECKS checked=21 failed=[]`，变异体 `checked=7 caught=7 compiled=7`。

### B.3 两个阻断所有 Boss 窗口的编译/范围缺陷（#82 遗留）

1. `tests/RealPlayProbe.cs:306` 无条件调 `InstallBhProjectileTrace`，而该方法只定义在 Beholster 夹具驱动里
   ⇒ 任何**非 Beholster** 夹具的编译预检都是 `error CS0103`，一个都跑不了。
   已把 `#82` 的 0x30 观测块（原驱动 963–1496 行）整体移入共享输入
   `tests/RealPlayBossPresentationBeholsterInstance.cs`（该文件每次编译预检都在源集里），
   驱动文件保持只含本夹具自己的内容。
2. `tests/run_real_play_probe.ps1:563` 用本地 `main` 分支算 `merge-base`。lane worktree 的本地 `main`
   是共享引用，可能落后 `origin/main`，于是**已经合入上游的提交**被当成「本批改动」，
   `TOUCHED_IN_SOURCE_SET=False` 让无关窗口全红。改为：`origin/main` 是 `HEAD` 祖先时用它做 base，
   否则回落 `main`，并把实际用的 base 打成 `COMPILE_ONLY_TOUCHED_BASE=`。
3. `#82` 新增的独立离线套件 `tests/ProjectileDescriptorTerminalTests.cs` 既没有 runner，
   也不在 `offlineSuiteNames` 里。已补 `tests/test_projectile_descriptor_terminal.ps1`
   （编译 + 3 个变异体）并登记进排除名单；同批把另外 4 个只有自家 runner 的辅助件
   （`BeholsterProjectileRealApi.cs`、`BossChildrenRetirementTests.cs`、`R4GoopContractTests.cs`、
   `BeholsterObserverSelfCheck.cs`）一并登记，理由写在代码注释里：它们是各自 runner 编译的独立套件，
   不是 probe 源。

## C. 原生双端窗 `native85-20261027-0730`

`tests/fixtures/boss-presentation-ammoconda-room/run.ps1 -LaunchGame`，
wrapper = `NATIVE_OBSERVED_REVIEW_REQUIRED`（`transportPassed=true`、`presentationPassed=true`），
`precheckStatus=PASS`，两端同一 `dungeonSha`、同一 `product=de63ce3a`。

### A（主机）

```
BASHELLISK-DEATH-HOST phase=host edge=1 inferred=1 segmentsLast=14 segmentsMax=14 hpLast=2.6 seconds=48.5
BASHELLISK-RESULT samples=303 stageSeconds={fight=48.5,death=0.0,retire=29.7} deathChain=closed-by-death-edge
BASHELLISK-N1 intro seen=1 start=3838 end=5025 clientPhases=0 clientIntroSprites=0
BASHELLISK-N2 roleScope=host hostSegments first=11 max=14 last=14 growEvents=3
BASHELLISK-N3 roleScope=host pickupMax=2 midPickupEdges=3 feedCompleted=1 grows=3
BASHELLISK-N4 hostDeath=1 deathEdgeInferred=1 deathSegments=unobserved(phase-absent:post-death-actor-removed)
              clientDeath=0 clientDeathStreams=0 clientDeathPartPeak=unobserved(phase-absent:no-death-view-parts)
BASHELLISK-N5 hostRetired=1 samples=303
```

主机死亡采集（§4.1 的对照，逐字）：

```
Bashellisk death capture begin id=25 segments=14 pools=14
Bashellisk death publish seq=2 parts=43 chunks=11 ended=False
Bashellisk death publish seq=3 parts=40 chunks=10 ended=False
Bashellisk death publish seq=4 parts=40 chunks=10 ended=False
Bashellisk death capture end id=25 steps=14 samples=154 remaining=0.00
```

### B（客机）

```
BASHELLISK-RESULT samples=289 closeReason=teardown deathChain=pending deathEvidence=absent
BASHELLISK-N1 intro seen=1 start=2753 end=3749 clientPhases=4 clientIntroSprites=2
BASHELLISK-N2 roleScope=client clientFramesMax=1 clientPartsMax=13
BASHELLISK-N3 roleScope=client clientPartsGrowth=1
BASHELLISK-N4 hostDeath=0 clientDeath=1 clientDeathStreams=1 closed=1 views=1 terminal=1
              clientDeathPartPeak=40 clientDeathEffectPeak=1
              clientReplicaPartsAtDeath=unobserved(phase-absent:replica-destroyed-by-death-view)
BASHELLISK-N5 clientRetired=1 headController=1 samples=289
```

客机死亡流接收（证明 40 是**收到**的，不是本地产物）：

```
Bashellisk death frame assembled id=25 seq=2 parts=43 ended=False
Bashellisk death frame assembled id=25 seq=3 parts=40 ended=False
Bashellisk death view created id=25 packets=21 invalid=0 frames=2 hasFrame=True closed=False
Bashellisk death view apply parts=40 seq=3 closed=False
Bashellisk death frame assembled id=25 seq=4 parts=40 ended=False
Bashellisk death view apply parts=40 seq=4 closed=False
Bashellisk death frame assembled id=25 seq=5 parts=40 ended=False
Bashellisk death view apply parts=40 seq=5 closed=False
Bashellisk death view dropped leave=False expired=True terminal=True
```

N4 判据链：`clientDeathStreams=1`（收到流）→ `views=1`（死亡视图建起来）→
`closed=1`（流收尾）→ `terminal=1`（终态到达）→ `clientDeathPartPeak=40`（视图自己的精灵对象峰值）→
`clientDeathEffectPeak=1`（粒子系统峰值）。每一格都有独立真值来源，没有任何一格由日志文本自证。

## D. 仍然为 UNCOVERED / 不判的格

| 格 | 状态 | 原因 |
| --- | --- | --- |
| A 的 N2 `clientFramesMax` / `clientPartsMax` | 主机侧不适用 | 主机没有副本，夹具按角色诚实报 `unobserved(phase-absent:no-replica-parts)`，不是缺失 |
| B 的 N2 `hostSegments` | 客机侧不适用 | 节段权威在主机 |
| A/B 的 `clientReplicaPartsAtDeath` | 结构性不可观测 | 死亡视图销毁副本，改由 `clientDeathPartPeak` 承担该事实 |
| 音频 | 转 #334 | 本窗不判音频 |

## E. 验收边界

- 受控原生 prefab 房 ≠ 自然二层路线。
- 同机双端不是 Steam / 异地四端终验。
- `NATIVE_OBSERVED_REVIEW_REQUIRED` 只代表夹具与传输通过。
- 本窗不做性能结论。

## F. 清理

| 项 | 值 |
| --- | --- |
| 清理前占用 | 727,787,000 B（`build/native85-20261027-0730` 726,890,960 B + `build/sc3`/`build/lane-85-a2` 等离线门产物） |
| 退役范围 | 上述整窗目录（两端 `player.log`、截图、生成对象表）、`build/sc3`、`build/compile-preflight-*`、失败的 `build/native85-0717.log` |
| 保留 | 本文件 §C 的逐字读数、`run.ps1`/`fixture.json`/gate 等工作输入、候选 DLL 与 `result.json` |
| 说明 | 删除后本窗 `player.log` 行号级回放失效；N1–N5 与死亡采集/接收行已逐字保留在 §C |
