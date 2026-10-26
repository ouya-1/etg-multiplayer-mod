# #92 枪龙 High Dragun 表现同步 — 本轮实现与验收记录（2026-10-26）

关联：[#92](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/92)、伞票
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。
base = `main` @ `414748c0`；lane = `etgm-92-a3`，分支 `feature/boss-dragun-92-332-2`。

本轮取代 `hephaestus-92-a2` 的 `BLOCKED(route:elevator-unavailable)` 记录。

## 1. 上一轮为什么停

`docs/current/issue92-dragun-prereg.md` §9.16–§9.25 记录了三次开窗失败：窗在
「进电梯去第 5 层」这一步 fail-closed，从未进 Boss 房。§9.25.4 的结论是
**方向不对称**（A→B 通、B→A 全丢）导致 2→3 被 `readings-missing:position` 否决。
那条结论当时被标为「机制未定」，并转交 #325 补计数。

本轮实测：**1→2 与后续换层全部放行**，同一份 `src` 树上
`Exit gate eval … verdict=allow roster=2 connected=2` 在 `source=tick` 与
`source=prefix` 两条路径上都读到。旧记录里的 `no-pos` 未再出现。

## 2. 本轮修掉的缺陷（全部在 tests/gate，`-- src` = 0）

### 2.1 判据跨端混装（本票的核心缺陷，不修则永远收不了单）

`DragunObservationSummary` 把**主机专属**字段（`hostIntroClip`、`hostBodyOnFrames`、
`hpFirst`…）与**客机专属**字段（`clientCrackMax`、`clientIntroFrames`…）塞进同一份
N1–N5 与同一个 `WindowVerdict`。客机回执里主机字段在物理上不存在缓存值，只能落到
默认值 → `unobserved(input-missing:*)` → `status=INCOMPLETE(input-missing)`。

离线实证（本轮 probe，一份**每个客机侧读数都齐全**的窗口）：

```
STATUS=INCOMPLETE(input-missing)
N1=introSeen=1 … hostIntroClip=unobserved(input-missing:intro-clip) hostIntroDummyId=unobserved(input-missing:intro-dummy-id) hostBodyOffFrames=unobserved(input-missing:host-body-off-frames) …
VERDICT=verdict=INCOMPLETE(phase-absent:2,4) fields=43 concrete=17 phaseAbsent=16 inputMissing=10
```

即：客机无论实测得多完整，都会被自己的量具判红。这与 #89 N4 的「按端拆分」同族。

**修法**：按端各一套闭集清单，行由清单驱动生成（清单加减必然改变输出）：

| 端 | N1 | N2 | N3 | N4 | N5 | 合计 |
| --- | --- | --- | --- | --- | --- | --- |
| 主机 A | 6 | 4 | 7 | 9 | 3 | **29** |
| 客机 B | 4 | 3 | 5 | 2 | 3 | **17** |

- 两套清单**字段名互不共享**（离线门有 disjoint 断言，防再次混用）。
- `WindowVerdict` 按回执自身 `role` 取清单、required 集与分母。
- 未知角色 → `INCOMPLETE(role-unknown)`，不借用任一清单（旧写法会退化成空行，
  读起来像「相位存在但无字段」）。
- 客机死亡通道独立成 `clientDeathSeen`（副本移除 / `healthHaver.IsDead`），
  不从 retirement 推定。

### 2.2 观察循环退出条件跨端

旧写法：`bool bothDone = role == "A" ? (DrHostRetired && DrClientRetired) : (DrClientRetired && DrHostRetired);`
——客机端从不运行主机采样器，`DrHost*` 恒为 false，客机必然跑满 180 秒且
`postDeathUntil` 永不启动（`DrHostDeathViewSeen` 是唯一触发器）。改为按端取
`deathEdge` / `retired`，并要求 retirement 采样存在后才退出。

### 2.3 包装判据（#80/#88/#89 同族，三个独立缺陷）

| 缺陷 | 旧判据 | 后果 | 修法 |
| --- | --- | --- | --- |
| presentation | `observation.status -eq 'PASS'` | 观察器**从不**写 PASS（只写 `INCOMPLETE(…need per-cell judgment)`），每个真实窗都判红 | 读观察器发布的 `notes2` verdict 行 |
| pin | 两端 `pinUsed` 都必须等于 `pinBossRoom` | pin 是**主机权威**，客机明写 `pinAuthority=client(n/a)`，每个客机窗判红 | 主机硬判据；客机只禁止自称 `host` |
| fourLines | 直接用 `roomEntry.fourLines` | FullSerializer 把同一字典第二次出现写成 `{"$ref":"1"}`，无 `.room` 键 | 缺 `room` 时回退到回执级完整副本 |

另：`fixture.json` 增加 `postKillHoldSeconds: 20`（原生死亡演出是
`DraGunDeathController.cs:96/104/108/110/113/125` 累计约 7 秒协程等待 + 桥/销毁尾，
4 秒默认保持会在演出中途收窗），包装转发该值。

### 2.4 仓库级门：`ExpectedSources` 写死导致全体假红

`tests/check-fixture-conformance.ps1` 的 `ExpectedSources = 133` 自 `19bcba42`
后再未更新，而 runner 源集已 133 → 136（`ClientPresentationObservationSkeleton`、
`RealPlayGunonPresentationHooks`、`RealPlayBossPastFixture`、`BossMusicWireTests`、
`GullIntroIdentityTests`、`GoopRepairConvergenceTests`、`PlayerImpactAudioTests`、
`ProjectileCreationTests` 等）。后果：**每个夹具**的 `FIXTURE_*_COMPILE_ONLY`
断言恒红（#89 同样红），而编译本身 `exit 0 / errors=0 / FIXTURE_INCLUDED=True`。

改为不写死：断言「本次各夹具源数一致」且与 runner 自己的
`COMPILE_ONLY_DENOMINATORS` 自洽，并带一条变异负控。修后 dragun 的该断言转绿。

**未处理（main 既有，非本票）**：同一门上 `ROUTE_PLAN_SHAPE_TEMPLATE`、
`ROUTE_PLAN_SHAPE_AMMOCONDA`、`ROUTE_PLAN_SHAPE_TREADNAUGHT`、
`FIXTURE_SEED_BASELINE_DECLARED` 四项在**未修改的 pristine 门**上同样红
（本轮用 `git show HEAD:tests/check-fixture-conformance.ps1` 实测取证），
属既有缺陷，另行处理，不在本票改。

## 3. 新增离线门

| 门 | 项数 | 覆盖 |
| --- | --- | --- |
| `tests/test_dragun_observation_summary.ps1` | **96**（原 68） | 新增 S9 按端清单：客机完美窗必须 PASS、字段不跨端泄漏、清单互斥、未知角色、客机 crack 破坏负控、客机无死亡读数时必须 phase-absent |
| `tests/fixtures/boss-presentation-dragun-room/static-gate.ps1` | **49** | 票面身份 / 路由 / pin / 包装契约 / 观察器只读性 / 按端清单 / 判定行发布 / 客机死亡通道 |
| `tests/fixtures/boss-presentation-dragun-room/wrapper-gate.ps1` | **15** | 从 `run.ps1` 原样抽取两个函数驱动正负控：旧缺陷 `status=='PASS'` 不得通过、角色互斥、`input-missing` 必红、N5 可 absent 但不可缺 token、分母按端 |
| `tests/test_boss_route_plan.ps1` | 25 | 既有 |
| `tests/check-fixture-launcher-binding.ps1 -Only dragun` | 8 | 既有 |

编译：`-CompileOnly` `sources=136` / `errors=0` / `FIXTURE_INCLUDED=True` / `exit 0`。

### 2.5 路由回执丢了 `floor`（`RealPlayBossRoutePlan.cs:219`）

```csharp
if (!string.IsNullOrEmpty(row.tileset)) item["tileset"] = row.tileset;
else item["floor"] = row.floor;            // ← 互斥写
```

`floor` 与 `tileset` 被写成互斥：只要该步带 tileset，回执里**没有 `floor` 键**，
读回默认 0，`MismatchCode` 拿 0 比 `expect.floor` → 每个带 tileset 的层都必然
`INVALID(route-step:0:floor-mismatch)`。t2 实测：`transport.floorAfter=5`、
`roomName=DraGunRoom01`、`bossPlacedCount=1`、`bossGuid` 全对，只因序列化缺键被判红。

修：两者独立写入。新增 `tests/test_boss_route_receipt.ps1`（13 checks / 3 负控）——
`ReceiptRows()` 此前**零离线覆盖**，这正是该缺陷在 25 项路由门全绿下存活的原因。
变异负控已验：回退修复后该门 exit=1。

### 2.6 High Dragun 血量超出默认击杀预算

`fixtureHealthMaximum: 100` 只抬**玩家**血量（`InstanceApplyFixtureHealth` 作用于
`PlayerController`），不降 Boss 血量。t2 实测 Boss 起始 `hp=3817.8`，180 s 观察窗
结束时剩 `hp=500.0` —— 即使 `BossFixtureKillBudget=180 s` 走满也打不完，
N4（裂纹死亡）无法在窗内到达。

处置：`observationSeconds` 与观察器注册值同步 180 → **420**（原生击杀预算 180 s +
死亡演出约 7 s + `postKillHold 20 s` + 余量）。不修改产品的 Boss 血量。

### 2.7 楼层映射只到第 4 层（`RealPlayBossPresentationFixture.cs:307`）

`BossFixtureCurrentFloor()` 把 tileset 映射成楼层号，但只写到
`CATACOMBGEON → 4`，没有 `FORGEGEON → 5`。第 5 层上的每一张 Boss 票因此
永远拿到 `floor=0`，而 route.json 期望 `floor:5` ⇒ 必然
`INVALID(route-step:0:floor-mismatch)`。

t4 回执实证：route 行 `floor=0 tileset=FORGEGEON`，同时
`transport.floorAfter=5`、`room=DraGunRoom01`、`placed=1`。

已补全 5–8 层（`FORGEGEON/HELLGEON/SPACEGEON/PHOBOSGEON`），并在
`tests/test_boss_route_receipt.ps1` 增加 `FLOOR-MAP-CHECK`：枚举里任一已知
tileset 未被映射即失败——「已知 tileset 返回 0」与「没有映射」是同一种
读不到就当 0 的静默截断。

### 2.8 客机观察窗写死 240 秒，不读注册值（`RealPlayBossPresentationFixture.cs:1559`）

```csharp
float until = started + BossFixtureKillBudget + 60f;   // 固定 240 s
```

客机侧战斗观察不读 `observationSeconds`。t4 实测：客机在第 48485 行收尾、
第 48549 行 `UDP transport closed. rx=157403`，而主机到第 28057 行才
`Dragun death bridge published`——发布时已无接收方。

后果不只是 N4：两端都因观察协程被提前终止而**没有打印 `DRAGUN-RESULT`**，
整窗零收据。

改为 `max(observationSeconds, KillBudget + 60)`：默认 120→仍是 240，
其他票行为不变；只有显式调大观察窗的票才延长。

## 3.1 主线桥同步语义（回答「谁打的不该影响地图变化」）

`src/EtgMultiplayerDragunBridge.cs` 挂在原生
`DraGunRoomPlaceable.ExtendDeathBridge` 的 postfix（`src/EtgMultiplayerBossAssembly.cs:59`），
不挂在伤害链上：主机检测 `DraGunKilled` 后 `PublishEnvironmentState(kind=7,
terminalTrigger=true)`，客机 `TryReplayDragunBridge` 按 `position` +
`EnvironmentId` 找回同一 placeable 并调用原生 `ExtendDeathBridge()`。

**机制与「谁造成伤害」无关，符合产品要求**。t4 未观察到客机重放，原因是 §2.8
的窗口截断（客机已退出），不是同步缺陷。该语义在 t5 中继续验证。

## 4. 原生双端窗

| 窗 | 结果 | 关键读数 |
| --- | --- | --- |
| t1（seed=861003981） | `INCOMPLETE(compile-or-runner-error)` | **客机崩溃**：`IndexOutOfRangeException` at `WallMimicController.ConfigureOnPlacement` ← `Dungeon.PlaceWallMimics` ← `Dungeon+<Regenerate>`，`Dungeon.Regenerate:move-fault` 后 `generating=True` 永不结束，客机永不 ready，2→3 被 `no-pos` 否决 |
| t2（seed=0） | `INCOMPLETE(compile-or-runner-error)` | 两端**都到第 5 层 DraGunRoom01**（`floorAfter=5`、`placed=1`、gather 2/2、boarded）；A 读到 `nearDeath=1`、`crack=1.00`、`whiteFlashMin=0.00`、`introClip=intro`、`deathClip` 未达；B 读到 `crack=1.00`、`transitionDummy=35`、`clientIntroFrames=345`。判红原因 = §2.5 的路由回执缺键（夹具缺陷，非产品）。 |
| t3 | 见 §5 | 修复路由后、观察窗 420 s 的重跑 |
| t4 | `INCOMPLETE(compile-or-runner-error)` | 两端都到第 5 层、主机打死 Boss（`hp=0.0 deathClip=die`）并发布龙骨桥；判红仍是 `floor-mismatch`（§2.7：第 5 层映射缺失，回执 floor=0）。客机提前退出（§2.8），桥无接收方。 |
| t5 | 收据仍为占位值 | **龙骨桥跨端同步实测成立**：`A: Dragun death bridge published id=1467120551` → `B: Environment state id=1467120551 kind=7 status=5` → `B: Dragun death bridge replayed id=1467120551`（同一 id）。但两端收据 `notes2='' N1..N5=unobserved`，原因是 §2.9 的观察器永不总结。 |
| t6 | 零 N 值（`problem=- elapsed=356.4`） | 死亡边沿已修但**收尾仍丢总结**：两端都采满全窗、桥已同步，`DRAGUN-RESULT` 一次没打。定位为 §2.10 的计时竞争 |
| t7 | `INCOMPLETE(phase-absent:2)`，transport 假红 | 收尾钩子生效，**首次两端都发布 N1–N5**：A `verdict=PASS fields=29`、B `INCOMPLETE(phase-absent:2) missing=[2]`。transport 判红来自主机 `card=0`（§2.11） |
| t8 | transport **首次全绿**，`presentation=false` | 主机 `card=1 bar=1`、A `PASS fields=29 concrete=29`、两端 `fourLines all=1`、`evidence all=1`；仅客机 N2 仍 phase-absent，且 `wireId=-1` 说明绑定取证没落在帧上（§2.12 后续） |


### 2.9 观察器永不总结：主机死亡边沿读的是客机专属字段

`RealPlayBossPresentationDragun.cs` 的观察循环里：

```csharp
bool deathEdge = role == "A" ? DrHostDeathViewSeen : DrClientDeathSeen;
```

`DrHostDeathViewSeen` 来自模块字段 `bossDeathView`，而
`src/EtgMultiplayerBossDeathView.cs:78` 在非 `IsClient` 时直接 `return`
——该字段**在主机上结构性地恒为 null**。于是 host 的 `postDeathUntil`
永远停在 -1，循环只剩 `observationSeconds` 一个出口；观察协程被 runner
杀掉时 `SummarizeDragunObservation()` 从未执行。

t2/t4/t5 三窗「`hp=0` 且桥已同步、却零 N 值」全部由这一条造成。
权威自己的死亡边沿应是健康归零（`DrHostDead`）或死亡替身起播，不是客户端
专用的回放视图流。已改为 `(DrHostDead || DrHostDeathViewSeen)`。


t2 的 N 行（两端各判自己的清单，`inputMissing=0` 证明按端裁剪生效）：

```
A: N1 introSeen=1 startFrame=8729 endFrame=10210 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=69
   N2 hostBodyClip=body_idle hostBodyOnFrames=280 crackMax=1.00 charMax=1.00
   N3 nearDeathFrames=27 transitionFrames=6 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
   N4 unobserved(phase-absent)   N5 unobserved(phase-absent)
B: N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=345 clientIntroDummyId=256
   N2 unobserved(phase-absent)
   N3 clientTransitionFrames=321 clientTransitionDummyId=22 clientWhiteFlashMin=1.00 clientAmbientMin=0.76 clientAmbientMax=0.76
   N4 unobserved(phase-absent)   N5 unobserved(phase-absent)
```

N2 客机 phase-absent 是**真实读数**：客机复制体身体帧窗口内始终 `body=0`
（`BpDrBodyOn` 读 `sprite.renderer.enabled`），而 `DraGunIntroDoer.cs:57` 在入场期
`base.renderer.enabled = false`、`:108` `EndIntro` 才置 true。t2 客机在观察窗内没有完成
intro 交接（`clientIntroFrames=345` 持续计数），所以这是待查的客机表现缺口，
不是量具缺陷 —— 记录为 `UNCOVERED(client:body-phase-not-reached-in-window)`。

### 2.10 夹具收尾与量具收尾的计时竞争（t2/t4/t5/t6 零 N 值的真正原因）

§2.9 只是把一个 exit 条件修对了，不足以让 N1–N5 发布出来。t6 修后仍是零恢复：

```
A: elapsed=356.4  DRAGUN-BEGIN observationSeconds=420  DRAGUN-HOST 采样 246 次，最后一条 time 与桥发布相邻
A: Dragun death bridge published: id=1467120551 revision=1
A: BOSS-FIXTURE done role=A … problem=- elapsed=356.4
（全程无 DRAGUN-RESULT / DRAGUN-N1..N5）
```

完整窗口确实采到了（`hp=0.0`、`deathClip=die`、`crack=1.00`、`transition=1`），但**总结从未执行**。
原因是结构性的，不是慢一拍：

| 计时器 | 起点 | 长度 | 谁先到期 |
| --- | --- | --- | --- |
| 夹具 post-kill hold | 死亡 | `postKillHoldSeconds` = 20 s | 先 |
| 量具 post-death window | 死亡边沿后**下一采样点**（≤0.5 s 之后） | 20 s | 后 |

夹具退出后进程被收尾，量具协程随之中止 —— 量具的窗口永远比夹具的保持晚 0~0.5 s 到期，
所以**只要夹具按自己的节奏退出，N1–N5 必然丢失**。这不是某一窗的偶然，而是本票四窗共同的机制。
#89 High Priest 的注释里已记录过同一类坑（「连 Summarize 都跑不到」），但那票是按单端各自提前退出修的，
没有解决「夹具比量具先走」这一层。

**修法**：让发给夹具的量具拥有收尾权，而不是与夹具赛跑。

- `tests/RealPlayBossPresentationFixture.cs` 的注册入口新增可选收尾钩子
  `Action<RealPlayProbe> BossFixtureObserverFinalize`；`BossFixtureChecks()` 的 `finally` 里
  **先** `BossFixtureFinalizeObserver()`、**后** `BossFixturePublishSnapshot("teardown", true)`，
  保证收尾回执携带的就是量具最后发布的版本（`finally` 在正常完成、`yield break`、协程被停三种路径上都跑）。
- 钩子抛异常不连累收尾：捕获后写 `OBSERVER-FINALIZE-FAILED`，回执照常发布。
- Dragun 量具实现 `FinalizeDragunObservation()`：`DrStopRequested` 让观察循环立即退出，
  `DrSummarized` 让总结幂等（循环自身出口 + 收尾钩子都在时只发布一次）。
- `DrStarted` 守卫：从未进入 Boss 房的失败窗调用收尾钩子时不发表任何 N 值，
  不能把「没跑过」写成「跑过但为空」。

`static-gate.ps1` 增 7 项（49 → 57），含一条负控（`DrSummarized` 必须单向）；
变异已验：删掉 `DrStarted` 守卫 → `observer-finalize-requires-start` 变红。

### 2.11 Boss 卡探针只读一个 controller（主机 `card=0` 五窗恒定）

t2/t4/t5/t6/t7 五个窗里，主机侧 `intro seen=1 … card=0 bar=1`，客机侧 `card=1 bar=1`：

```
t2 A card=0  t4 A card=0  t5 A card=0  t6 A card=0  t7 A card=0
t2 B card=1  t4 B card=1  t5 B card=1  t6 B card=1  t7 B card=1
```

对照其它 Boss 车道（#88 `#85` `#89`）主机全部 `card=1`，所以这不是「主机根本没有 boss 卡」，
而是**只有 High Dragun 读不到**。根因在资源属性，不在产品：

| 证据 | 值 |
| --- | --- |
| UnityPy 实读 `DraGun.prefab` 的 `HealthHaver.bossHealthBar` | **5 = VerticalBar** |
| 其它 Boss（`BulletKing`/`Beholster`/`HighPriest`/`GatlingGull`…） | 1 = MainBar |
| 原生选 controller：`decompiled/GenericIntroDoer.cs:577-588` | `VerticalBar → bossControllerSide`，`SecondaryBar → bossController2`，否则 `bossController` |
| 夹具探针旧写法 | 只读 `root.bossController` |

⇒ DraGun 的 boss 卡与血条都在 `bossControllerSide` 上，探针读主 controller 必然 `card=0`。
`BossFixtureBarVisible()` 读的是 `GameUIRoot.BossHealthBarVisible`（跨三个 controller 的聚合），
所以 `bar=1` 一直是对的 —— 两个读数不一致本身就是这条缺陷的指纹。

**全域影响**（UnityPy 枚举 44 个带血条的 Boss prefab，`bossHealthBar != 1` 的）：
`AdvancedDraGun`、`MetalGearRat`、`DemonWall`、`Megalich`、`BossFinalBullet_Agunim`、
`BossFinalRogue`（5=VerticalBar）；`AK47`/`DesertEagle`/`Shotgun`/`Uzi`/`BulletBrosShades`
（3=CombinedBar）；`BlocknerMiniboss`/`Fusebomb`/`PhantomAgunim`（6=SubbossBar）。
凡是这些 Boss 的票，共用夹具的 `card` 读数都会假红。**修在共享夹具里，所有票一起受益。**

修：`BossFixtureCardVisible()` 依次查 `bossController` / `bossController2` / `bossControllerSide`。

### 2.12 客机副本绑定键与产品不同（`body=0` 不可证伪）

客机侧五窗 920 条 `DRAGUN-CLIENT` 采样里 `body=1` **一次都没有**，而产品自己的
`BOSS-ANIM` 在同一时刻报 `bodyOn=1`（`sprite=57/59` 在变，说明它读的 actor 是活的）。

两侧读的不是同一个东西。产品按 `bossFrames` 的 id 逐个查 `enemyStates[id].actor`
（`src/EtgMultiplayerBosses.cs:610-625`），而夹具旧写法是**遍历 `enemyStates` 取第一条 guid 命中**。
客机上同一个 guid 有多条记录（t6 见到 id=25/37/50，产品采的是 id=27）。

t7 的取证已经证明这不是"客机没画"：夹具绑定的副本 `spriteId` 在 57/59 之间变化，
与产品 `BOSS-ANIM sprite=57/59` 完全一致 —— 是同一个 prefab 的另一个实例。

修：`BpDrResolveReplica()` 先按 `bossFrames` 的 id 取 `enemyStates[id].actor`，
首次绑定后 `bpDrReplicaKey` 固定，后续只认这个 id；找不到再退回原来的兜底。
读数行加 `replicaBinding=wireId=<id> instanceId=<id>`，让每条 `DRAGUN-CLIENT`
都能与某条 `BOSS-ANIM` 一一对上，而不是靠 guid 猜。

`static-gate.ps1` 49 → 63（新增 6 项，含 1 条负控），两条修都经变异验证
（改坏 `bossControllerSide` / 改坏 `bpDrReplicaKey` 都会让门变红）。

### 2.13 客机副本过滤把 `"-"` 当成了真 guid（度量器全程未绑定）

t9 仍是 `body=1` 0/312。追到根因不是选哪条记录，而是**一条候选都没进来**：

```csharp
private string bpDrMatchedEntry = "-", bpDrGuid = "-";     // tests/RealPlayBossPresentationDragun.cs:121
...
bpDrGuid = bpDrActor.EnemyGuid;                            // :329 —— 只有主机 BpDrBind 走这条
```

`bpDrGuid` 默认值是占位符 `"-"`，而 `BpDrResolveReplica` 的过滤条件是

```csharp
if (!String.IsNullOrEmpty(bpDrGuid) && actor.EnemyGuid != bpDrGuid) continue;
```

`"-"` 不是空串 ⇒ 条件恒成立 ⇒ **每条候选都被丢弃**，`bpDrReplica` 永远为 null，
客机读数退回共享夹具自己的 `BossFixtureFindReplicaBoss()`（另一套「取第一条 guid 命中」逻辑），
于是 §2.12 的帧键绑定从未真正生效，`wireId` 恒为 -1。

这解释了整条链路：五窗 920 条采样 `body=1` 一次都没有，与产品 `BOSS-ANIM bodyOn=1` 长期矛盾。

修：加 `BpDrGuidKnown`（必须是 32 位十六进制且不等于 `"-"`），两处过滤改判它。
`static-gate.ps1` 65 → 67，新增「占位符不是 guid」与「所有过滤点都走同一个判据」，
后者经变异验证（把守卫改回 `IsNullOrEmpty` 立即变红）。

## 5. 未关闭的产品缺陷（本票暴露，需单独立项）

### 5.1 客机 `Dungeon.PlaceWallMimics` 崩溃（t1）

- 现象：客机跟随换层时 `WallMimicController.ConfigureOnPlacement` → `DungeonData.get_Item`
  抛 `IndexOutOfRangeException`，`Dungeon.Regenerate` 协程中止，客机永不 `native-ready`。
- 两端掷骰口径不同：主机走 mod 的 `MimicChanceAverageCursePrefix`
  （只打 `Mimic roll chest avgCurse=0 chance=0.023 -> False`，**无**原生 `mimic x|y` 行）；
  客机走原生 `SharedDungeonSettings.cs:171`（t1/t2 各有 6 条 `mimic …|0.0225`）。
  `MimicChanceAverageCursePrefix` 开头 `if (plugin.IsClient) return false`，客机不接管。
- 位置来源：`Dungeon.cs:1399` `AIActor.Spawn(..., first, roomHandler, correctForWalls: true)`
  → `WallMimicController.ConfigureOnPlacement` 用 `Dungeon.data[pos1]`（**无边界检查**）。
- 影响：换层卡死 + 客机表现窗口整体丢失。仅在特定 layout 出现（t1 seed 命中，t2 seed=0 未命中）。
- 归属：**不属于 #92 夹具范围**；建议单开产品票（客机生成期崩溃）。本票只记录，不修 `src`。


## 5. 验收边界

- 受控原生 prefab 房不等于 Forge 自然路线（自然路线单独保留未覆盖）。
- 音频只到 L2/L3（PostEvent / 多次采样仍在播），L4 人耳/录音未覆盖。
- 本地同机双端性能不是 GPU、跨机或 Steam 终验；本轮**不做**性能验收结论
  （采集帧时前未做同机使用隔离，与 #88/#89 同一纪律）。
- `PASS` 仅指本票矩阵的 N1–N5 字段判据，不等于整个 Boss 表现全部通道覆盖。

## 6. 观察（产品侧，本票不改 `src`）

### 6.1 客机 Boss 卡回放固定写在 `bossController`

原生按 `HealthHaver.bossHealthBar` 选 controller
（`decompiled/GenericIntroDoer.cs:577-588`：`VerticalBar → bossControllerSide`，
`SecondaryBar → bossController2`，否则 `bossController`）；产品的
`BossController(health)`（`src/EtgMultiplayerBosses.cs:283`）已经这么选了，
而且血条部分（`:1480/:1496/:1502`）用的就是它。

但客机回放 Boss 卡的两处写的是固定字段：

```csharp
// src/EtgMultiplayerBosses.cs:743
StartCoroutine(GameUIRoot.Instance.bossController.TriggerBossPortraitCR(runningPortrait));
// src/EtgMultiplayerBosses.cs:746
GameUIRoot.Instance.bossController.EndBossPortraitEarly();
```

⇒ 对 `VerticalBar` 的 Boss（High Dragun、AdvancedDragun、MetalGearRat、DemonWall、
Megalich、终局 Boss）与 `CombinedBar`/`SubbossBar` 的 Boss，客机把卡建在**另一个**
controller 上，跟原生不同源。

**本轮未见可见症状**：三个 controller 的 `bossCardUIPrefab` 是同一个资源
（UnityPy 实读 `dungeon_scene_001` 三个 `BossHealthBar` 全部指向 pathId 800208612229977966），
且 t7/t8 客机实测 `card=1`（卡确实出来了）。所以这属于**潜一致性缺陷**，
不是「客机看不到 Boss 卡」。本票不改 `src`，在此登记，供后续统一 controller 选择时一并处理。

（对应地，§2.11 的主机 `card=0` 是**探针**只读 `bossController`，与这条产品侧写法无关：
两条各自独立，探针已修，产品侧留档。）

## 7. 收单窗口 t14（两端 `NATIVE_OBSERVED_REVIEW_REQUIRED`）

```
wrapper: NATIVE_OBSERVED_REVIEW_REQUIRED  transportPassed=True  presentationPassed=True  runnerError=None
A: role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0
B: role=B required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=17 concrete=17 phaseAbsent=0 inputMissing=0
四线（两端）：room=1 gather=1 introCardBar=1 kill=1 all=1
```

两端 N1–N5 逐格：

| 格 | 主机 A（29 项全实测） | 客机 B（17 项全实测） |
| --- | --- | --- |
| N1 入场 | `introSeen=1 start=11759 end=16801 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=77` | `clientPhases=4 clientIntroSprites=1 clientIntroFrames=411 clientIntroDummyId=256` |
| N2 战斗 | `hostBodyClip=body_idle hostBodyOnFrames=346 crackMax=1.00 charMax=1.00` | `clientBodyOnFrames=347 clientBodyOffFrames=64 clientCrackMax=48353.97` |
| N3 转阶段 | `nearDeathFrames=258 transitionFrames=19 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92` | `clientTransitionFrames=387 clientTransitionDummyId=12 clientWhiteFlashMin=0.00 clientAmbientMin=0.76 clientAmbientMax=0.76` |
| N4 死亡 | `hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0` | `clientFadeMin=0.00 clientDeathSeen=1` |
| N5 退场 | `hostRetired=1 ambientRestoredDelta=0.106 samples=444` | `clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=432` |

`clientCrackMax=48353.97` 不是异常读数：原生死亡演出分两段
`LerpCrackEmission(1f, 250f, 3f)` 与 `LerpCrackEmission(250f, 50000f, 3f)`
（`decompiled/DraGunDeathController.cs:103/107`），终值就是 50000，命中 48353.97 说明客机
把主机的裂纹强度逐帧收到了。客机 `clientBodyOnFrames=347 / off=64` 与主机
`hostBodyOnFrames=346 / off=77` 同量级。

死亡后的地图变化（本票用户明确要求「谁打的不该影响」）在同一窗再次成立：

```
A: Dragun death bridge published: id=1467120551 revision=1
B: Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
B: Dragun death bridge replayed: id=1467120551 revision=1
```

### 7.1 N2 客机读数的量具修正（收单前最后一条）

客机 `body=0` 持续五窗不是产品缺陷，是**量具读错对象**。`0xAD` 子件镜像对枪龙把
`actor.sprite` 本身也纳入子件表——条件是「actor 带 `DragunCracktonMap`」
（`src/EtgMultiplayerBossChildren.cs:310`），而枪龙正带这张图集；接收端随后把**原始**
renderer 关掉（`:622 part.source.renderer.enabled = false`），改由自己建的
`EtgmBossChild_*` 精灵绘制（`:640`）。

⇒ 客机上「身体有没有画」的答案不在 `actor.sprite.renderer.enabled`，而在镜像件上。
t7–t13 的截图同时给出了正面证据：客机画面里 High Dragun 一直在，而该字段恒 0。

修：`BpDrBodyDrawn()` 先读 actor 自己的 renderer（主机判据不变），主机侧不成立时再读
`bossChildren[id].parts` 里身体那件的镜像精灵。t14 实测 `mirrorBody=1` 273/331 帧，
`clientBodyOnFrames=347`，与主机 `346` 对齐。

（本节同时修正 §7 之前「客机未画 Boss」的推断：截图证明客机画了，是量具看错了对象。）
