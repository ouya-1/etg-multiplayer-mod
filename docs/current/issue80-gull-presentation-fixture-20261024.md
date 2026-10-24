# #80 Gatling Gull 表现夹具（lane-80-a1 实施记录）

- 日期：2026-10-24
- 票：#80 [Boss表现待核] 加特林鸥 Gatling Gull：入场羽毛、落地与群鸦退场
- lane：hephaestus-80-a1 | attempt a1 | 起始 baseCommit 302f7c0；第一段已合 ab992a4，第二段 9f4cb83 已合，判据修复 9de3145 已合（当前 main 随队列前移，提交前 rebase）
- worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-80-a1`（branch `wt/80-a1`）
- 计划：`build/lane-80-a1/PLAN-80.md`（SHA256 `A3D9A74B6952010A54141CC935D629C476CF270F0F235BAE08F8BAA0FE956ACA`）

## 1. 定位结论

**有实现缺口，tests-only。** 票面「独立验收」要求可重复小场景直接触发入场/死亡/退场、双端同时间基准、
主机原生触发→网络生产→接收→客机呈现→终止，并要求原生+性能两轴证据。

- 既有 `tests/RealPlayBossGullObservation.cs` 只旁挂 `-FloorProgression` 闯关，单端发布 intro/landing/
  feather/death 段，无 A/B 对照、无 0xB7 生产/接收/呈现/终止、无群鸦退场、无结论组与帧表。
- 群鸦退场实现（`src/EtgMultiplayerGullOutro.cs`、0xB7）只有离线单测；入场羽毛/替身/枪/阴影实现
  （`src/EtgMultiplayerBosses.cs:507/588-610/789-847`）无原生双端观察。
- 非产品通道缺失：不重写既有实现，只新增本票专属双端观察夹具。

## 2. 本轮新增（tests-only）

| 文件 | 作用 |
| --- | --- |
| `tests/RealPlayBossPresentationGull.cs` | #80 驱动（partial RealPlayProbe）：活体 EnemyDatabase 发现 Gull prefab；A 端显式 `GatlingGullIntroDoer.TriggerSequence` → 真实 `HealthHaver.ApplyDamage` → 显式 `GatlingGullOutroDoer.TriggerSequence`；双端逐帧采样与有界收集；四组结论与 rich 收据 |
| `tests/projectile-instances/bossintro-gull.json` | 实例记录 schema 1：身份、入口绑定、原生/性能验收条、uncovered、verification（`planned_not_implemented`/未跑） |
| `tests/test_bossintro_gull_native.ps1` | 单窗 wrapper：默认 3×Performance + 1×Motion；`-Repeats 0 -MotionRepeats 1` 支持 Motion-only 窗口并在 receipt 发布 `UNCOVERED(performance-axis:not-run-this-batch)`；逐 repeat 独立收据、30 分钟上限、INVALID 即停不重跑；`-CompileOnly`/`-ValidateOnly` 离线模式 |
| `tests/analyze_gull_presentation.py` | 独立复算器：从收据重算判定，`--self-test` 合成 1 正控 + 7 负控 |
| `docs/current/issue80-gull-presentation-fixture-20261024.md` | 本文件 |

## 3. 收据形状

每个 repeat 的 runner 输出根即 `runs/rNN-<axis>/`：`A|B/projectile-instance.json`（schema 1，issue 80，instanceId `bossintro-gull`）、`result.json`、`inputs/`（**没有** `native/` 子目录，第一窗的缺收据告警就是这条路径假设造成的）：
- 身份：entry/enemyGuid/prefab/featherPrefab/debrisPrefab/expectedFeathers/portraitSettings/landing&feather shake 名。
- 入场：phases[0..14]（每相位 frames/首末帧/sprite/位置/高度/gun&shadow 帧）、附件行、audio 行、spawn 行、shake 行、1Hz 快照。
- 死亡/退场：death 段、corpse/outro 身份、100 只 crow 行、shrink 行、outro 起止帧/秒、audio。
- 客机：clientPhaseSeen、bossIntro 副本帧、替身/枪/影子启用帧、gullOutroReplicas birds 峰值/位置、body/shadow 隐藏、lifetime 终止、解码错误数。
- 结论：groups{objectExists,screenVisible,peersSync,performance}、checks、unobserved、uncovered；帧表 `gull-frames.tsv`。

## 4. 产品缺口（不改，仅登记；T3）

1. `UNCOVERED(product-gap:gull-landing-shake)`：客机只重放 phase 11 `featherShakeSettings`
   （`src/EtgMultiplayerBosses.cs:803-847`），原生 phase 9 `landingShakeSettings`
   （`decompiled/GatlingGullIntroDoer.cs:510`）从未在客机重放。
2. `UNCOVERED(product-gap:gull-script-direct-audio)`：客机不投递 GatlingGullIntroDoer 脚本直发
   `PostEvent`（`:449/:462/:475/:501/:517/:542`）与 Gull 专曲（`:215`）；产品 authored-audio 仅四处 callsite。

两者都进「产品缺口 wave」，本 lane 不动 src。

## 5. 夹具侧 instrumented（非产品行为）

以下都是**夹具自己的**妥协，收据（wrapper `receipt.json` 的 `instrumented`、case 记录同名数组）与本节逐条明写；
它们不是原生产生的行为，也不冒充产品行为：

1. 入场经显式 `GatlingGullIntroDoer.TriggerSequence`（arena 是 ENTRANCE 房、无 boss 触发区），房间 Entered 路线未走。
2. 原生 `HandlePlayerWalkIn` 在无连通门时提前返回，`m_idealStartingPositions` 为空会让 phase 1 NRE；夹具反射供给两个 coop 落点，
   不伪造房间图、出口定义或触发区。
3. 退场经 `GatlingGullOutroDoer.TriggerSequence`（与 `BossKillCam.EndSequence` 同一入口）。第一原生窗证明本 arena 的原版 kill cam **会**触发它（产品日志 `crows=100`，而 `m_extantCrows` 只在 TriggerSequence 里创建）；因此夹具先等待 kill cam、记录 `outroTriggerSource=native-killcam` 且不重复调用；只有原版没触发时才显式调用（`outroTriggerSource=explicit`）。两路都要求 `crowSpawned` 恰为 100（二次触发会 200/音频两次）。
4. 死亡只经真实 `HealthHaver.ApplyDamage(allowCorpse: true)`；夹具血量 100、不补、teardown 还原。
5. 产品通道（0x70/0xB7、客机呈现与终止）只被观察，夹具从不驱动产品代码路径。

## 6. 未覆盖（如实登记）

- 房间 `Entered -> TriggerSequence` 路线（arena 无 boss 触发区；显式触发已记录）→ #298 域。
- 原生 coop 落点：arena 无真实连通门时 `HandlePlayerWalkIn` 在填 `m_idealStartingPositions` 前返回
  （`decompiled/GatlingGullIntroDoer.cs:91-94`），phase 1 的 `TeleportCoopPlayers` 会解引用空数组；
  夹具自行供给两个 coop 落点并发布（`walkInPositionsSupplied` + 两个坐标），不伪造房间图/出口/触发区。
- N3 转阶段（票面 U/U、无原生来源）；N2 武器/召唤物与独立灯光/后处理（U/U）；N4/N5 环境灯光复位（U/U）。
- 羽毛粒子系统活体粒子数：只发布 prefab 身份与 ParticleSystem 对象存在性（有界场景扫描），不声明 particleCount 阈值。
- Steam/异地四端由 #15 追踪；本窗只本地双端。
- 性能轴只发布 p50/p95/p99/max/over50/over100，不当作"性能通过"结论；本批次 Motion-only 窗口在 receipt 发布 `UNCOVERED(performance-axis:not-run-this-batch)`。
- 原版 kill cam 的触发路径/时机不由夹具控制，只等待并记录来源；显式路径才是夹具可控输入。
- 第一原生窗（2026-10-24）为 `INVALID(case-observation:gull-outro-doer-absent-at-check)`：驱动 `FindGullCorpse` 的 `gullActor == null` guard 在真实死亡（AIActor 已销毁）后恒真，扫描从未执行；已修（去掉 guard、逐 corpse try/catch、触发来源判定、只触发一次、fatal 文案）。同窗 analyzer 的 5 条 problems 中 2 条是 `native/A|B` 路径口径错误、3 条是失败 repeat 收据形状问题，均已修。

## 6. 共享文件（W-SHARED-7，排队，不在本窗合并）

append-only：`tests/RealPlayProbe.cs` 三行 hook；`tests/run_real_play_probe.ps1` 源复制/csc 清单 + 两处 id 白名单；
`tests/RealPlayProjectileInstanceArena.cs` 1 常量 + 1 admission。逐处前/后见 PLAN-80 §9。
窗口到位后 rebase 到最新 main、重报 diffHash 给 minos 重签。

## 7. 离线门与状态

- [x] case JSON 结构校验（schema/issue/admitted/instance/seconds/verification）
- [x] wrapper `-ValidateOnly`（不启动游戏）
- [x] analyzer `--self-test`（1 正控 + 7 负控）
- [x] `tests/test_projectile_instance_arena.ps1`：本地临时应用共享登记后 145 PASS、12 变异负控按预期红；
  另有 2 条过期断言（`runner-arena-wrong-instance-rejected` 仍在找单实例 `-cne 'bashellisk-side-wave'` 写法、
  `runner-arena-argument-gated` 锚点过期）在 main 06711b9 上即已失败，与本票改动无关，未在本 lane 修改该合同。
- [x] compile-only：第二段提交后 `build/lane-80-a1/compile-80d` exit=0，`COMPILE-ONLY NOT-LAUNCHED`，
  `RealPlayProbe.dll` 4,478,464 B，sha256 `BD6A425B33594465363E8CE182AE046B01C24C4AFD46FA5D87534C8DFEB9E507`；
  第一段 `compile-80b`（sha256 `1bba6734…`）与首轮失败 `compile-80`（5 个编译错误）保留为历史证据，`compile-80c` 已被 80d 取代并清理。
- [x] 第一原生窗（2026-10-24，1/4 repeat）：`INVALID(case-observation:gull-outro-doer-absent-at-check)`；按 §6 修正驱动与收据路径，待 Motion 窗复跑。
- [ ] Motion 窗（本批次仅 1 次；只验证夹具闭环与 Motion 判据）
- [ ] Performance 轴（本批次不排；见 `UNCOVERED(performance-axis:not-run-this-batch)`）

**状态：fixture fixed；w3 机器层 PASS(NATIVE_OBSERVED_REVIEW_REQUIRED)，产品层未裁定；性能轴未覆盖（mode=off）。** 第一窗失败是夹具 bug（corpse finder guard）而非产品失败；产品侧 `crows=100`/`GULL OUTRO draw` 只是线索，不得读作通过；w3 结果见 §8.5。

## 8. lane a3（2026-10-24）：A 族探针缺陷通用修法（w2 INVALID 定位与修复）

- worktree `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-80-a3`，branch `wt/80-a3`，base `cc1bdda`；本 lane 只改 tests+docs，产品 DLL 与候选 `4B41B945…` 不变。
- 本票真实交付：A 族「探针在对象销毁后读取」的可复用修法（Lead 要求同时覆盖 #82）。共用守卫与 FI 条目见 `docs/current/fixture-common-issues.md` FI-011。

### 8.1 w2 根因（只读复核 `native-80-motion-w2-gob3d2`，receipt `12F260BF…`）

| 症状 | 根因 | 证据 |
| --- | --- | --- |
| audio 0 条、shake 未记录、deathFrame=-1、feather vfx=0 | 整块 hook 安装被第一个补丁异常 abort，后续 6 个补丁从未安装 | `A|B/realplay.log:11` `GULL instrumentation FAILED HarmonyException: IL Compile Error (unknown location)` |
| `prefab+actor+IntroDoer bound=False`、`IsBoss=false` 与 `crowSpawned=100` 矛盾 | 收尾检查读死亡后已销毁的 `gullActor`（Unity fake-null） | `tests/RealPlayBossPresentationGull.cs`（修前）:1541/:1544 |
| `clientOutroFrames=390` 却 accepted 0 | `gullClientOutroFrames` 在 checks 之后（`GullGroupObject` 末尾）才从产品计数复制 | 修前 :1509 先于 :1580 |
| B 端 no lifetime end / drained | `ObserveGullOutroClient` 在副本表为空时提前 return，产品 `gullOutroFinished/Frames` 永不读取 | 修前 :819 |

修复方向与方向正确性不受影响：同窗 `crowSpawned=100`、`outroTriggerSource=native-killcam`、`outroEnded/outroBodyHidden`、A phases 15、B `clientPhaseSeen=13`、`clientOutroFrames=390` 均成立。

### 8.2 本轮改动（tests-only）

| 文件 | 作用 |
| --- | --- |
| `tests/BossPresentationProbeGuard.cs`（新） | 共用 A 族守卫：`Alive` / `TryPoll` / `Snapshot<T>` / `ProbeLifecycle`（finalized 单一语义）/ `WriteReadRow` / `TryHook`（逐 hook 隔离，失败行同进日志与收据） |
| `tests/RealPlayBossPresentationGull.cs` | 7 hook 逐个安装 + `__0/__1`/`object[] __args` 注入；spawn 时快照 actor/IntroDoer/IsBoss/haver/shake settings；死亡帧走 HealthHaver.Die 或 IsDead 兜底并发布 `deathFrameSource`；audio/shake 关键旗先于行预算；client 帧计数每帧同源单调；副本排空/完成旗写 single `finalizeSource`；收据新增 `hooks/writeRead/writeReadInvalid/serializer/finalized/entityRetired`；写入后用 FullSerializer `fsJsonParser` 读回逐列表计数（不用 JsonUtility） |
| `tests/run_real_play_probe.ps1` | 仅 2 行 append-only 注册守卫文件（W-SHARED-15 窗口内执行，`git diff --numstat` 必须 2/0） |
| `docs/current/fixture-common-issues.md` | 新增 FI-011：A 族现象/file:line/修法/#82 接入步骤 |
| 本文件 | 本记录 |

### 8.3 判据与窗口计划（#80 w3，nonce `gob3da`）

- out：`build/lane-80-a3/native-80-motion-w3-gob3da`（必须新鲜）。
- argv：`pwsh -NoProfile -File tests/test_bossintro_gull_native.ps1 -ProductPath <候选 EtgMultiplayerMod.dll（4B41B945…）> -Out build/lane-80-a3/native-80-motion-w3-gob3da -Seconds 90 -Repeats 0 -MotionRepeats 1 -MaxMinutes 30 -TimeoutSeconds 600 -LaunchGame`。
- 通过判据：wrapper status=`NATIVE_OBSERVED_REVIEW_REQUIRED`；analyzer `--run` exit 0；A `deathSeen/deathViaHealthHaver/deathFrame>=0`、`landingShakeSeen&&featherShakeSeen`、audio 含 `Play_ANM_Gull_Outro_01`、`crowSpawned=100`、phases 15、outroEnded/bodyHidden；B `clientOutroFrames>0`（与产品 `gullOutroFrames` 同值）、birdsPeak>0、lifetimeEnded 或 drained、errors=0；双方 `unobserved=[]`、`writeReadOk=true` 且 `writeReadInvalid` 只含允许为空的列表。
- 失败不重跑；未跑前不把本 lane 读作通过。

### 8.4 离线门状态（head `914a056`，2026-10-24）

- [x] PS7 AST（改动 ps1）：`Parser::ParseFile` 0 error；
- [x] analyzer `--self-test`：`SELFTEST-PASS positives=2 negatives=11`，exit 0；
- [x] `-ValidateOnly`：status=`VALIDATED_NOT_RUN`、exit 0、不创建目标 out（`build/lane-80-a3/validate-only-w3-gob3da.json`，sha256 `6324863E…`，839 B）；
- [x] compile-only（`-CompileOnly`，C#5）：exit 0、`error CS` 0、`COMPILE-ONLY NOT-LAUNCHED`、`RealPlayProbe.dll` sha256 `4BE0B91F…`、5,130,752 B；编译副本 61,175,916 B → 0（保留 patch/日志/ValidateOnly 证据）；
- [x] w3 Motion 窗（executor=prometheus；lane 不启动游戏）：见 §8.5。

### 8.5 w3 Motion 窗结果（2026-10-24，nonce `gob3da`，head `914a056`）

- 机器层：**PASS(NATIVE_OBSERVED_REVIEW_REQUIRED)**。窗口 `build/lane-80-a3/native-80-motion-w3-gob3da`；1×Motion 90 s（`-Repeats 0 -MotionRepeats 1`，只跑 Motion）；候选 `4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001`（`507959b..914a056` src 未变）、deployed `54EB31AA…`。
- 产品层：**未裁定**（本 lane 只陈述观测，不写产品结论）。
- 独立复算：`python tests/analyze_gull_presentation.py --receipt <out>/receipt.json` exit 0、`passed=true, problems=[]`（`analyze-w3.json` sha256 `636CEB2F…`）；wrapper `analysis.json` sha256 `270E8AAD…`、`receipt.json` `2298AF57…`。
- A/B：`validated/passed=true`、`harnessFailed=false`、`unobserved=[]`、groups 4/4（objectExists/screenVisible/peersSync/performance）；检查 A 52 条 / B 29 条全部通过；`frameDrops=0`（A p50 3.25/p95 4.15/p99 6.96/max 78.96，B p50 4.90/p95 5.94/p99 7.95/max 84.08，仅陈述观测）。
- 五项修法字段证据（A 收据 `59DACCB3…`）：

| 修法项 | w3 字段值 | w2 对照 |
| --- | --- | --- |
| ① deathFrame 同 kill cam 路径 | `deathFrame=11708`、`deathFrameSource=HealthHaver.Die`、`deathViaHealthHaver=true` | -1 / 无来源 |
| ② DoScreenShake hook | `landingShakeSeen=true`、`featherShakeSeen=true`（shakes 2 行） | 均 false |
| ③ AkSoundEngine outro 事件 | `outroAudioSeen=true`（audio 30 行，关键旗先于行预算） | 0 行 |
| ④ client accepted 同源计数 | B `clientOutroFrames=390`、`byProduct=390`、`errors=0`、`lifetimeEnded=true@12277` | 0 / 390、false/-1 |
| ⑤ 销毁前快照 | `actorBound=true`、`introBound=true`、`actorIsBoss=true`、`actorSnapshotFrame=5346` | 三项 false |

- 守卫其它字段：`hooks=7` 全 applied、`hooksFailed=0`；`finalized=true`/`finalizeSource=outro-ended`/frame 18592；`entityRetired=true`/`retireSource=actor-destroyed`；`writeRead` 12 行、`writeReadInvalid=[]`、`writeReadFinalOk=true`、`serializer=FullSerializer 写读`（JsonUtility 不用）。`prefabBound` 未单独序列化，其判定已包含在 objectExists 通过项「…bound (snapshot frame 5346)」内。
- 未覆盖/未判定：**性能轴 `UNCOVERED(performance-axis:not-run-this-batch)`（mode=off）**；两条产品 gap 仅作候选挂票面：`gull-landing-shake`（`src/EtgMultiplayerBosses.cs:803-847` 的夹具旁证只回放 phase 11 羽毛，未见 phase 9 landing shake 回放）、`gull-script-direct-audio`；均为候选、非结论。
- 清理：compile 副本 61,175,916 B → 0；保留 `build/lane-80-a3/fix-80a3.patch`（64,173 B）、`compile-80a3-console.log`（34,439 B）、`validate-only-w3-gob3da.json`（839 B）与 w3 证据目录（receipt/analysis/analyze/peer receipts/logs/summary）。

