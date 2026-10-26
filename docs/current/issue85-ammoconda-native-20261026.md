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
