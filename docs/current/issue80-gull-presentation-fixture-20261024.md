# #80 Gatling Gull 表现夹具（lane-80-a1 实施记录）

- 日期：2026-10-24
- 票：#80 [Boss表现待核] 加特林鸥 Gatling Gull：入场羽毛、落地与群鸦退场
- lane：hephaestus-80-a1 | attempt a1 | baseCommit 302f7c0（当前 main 6d5293b，提交前 rebase）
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
| `tests/test_bossintro_gull_native.ps1` | 单窗 wrapper：3×Performance + 1×Motion，逐 repeat 独立收据，30 分钟上限、INVALID 即停不重跑；`-ValidateOnly` 离线模式 |
| `tests/analyze_gull_presentation.py` | 独立复算器：从收据重算判定，`--self-test` 合成 1 正控 + 7 负控 |
| `docs/current/issue80-gull-presentation-fixture-20261024.md` | 本文件 |

## 3. 收据形状

每个 peer 写 `native/A|B/projectile-instance.json`（schema 1，issue 80，instanceId `bossintro-gull`）：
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
3. 退场经显式 `GatlingGullOutroDoer.TriggerSequence`（arena 无 kill cam），与 `BossKillCam.EndSequence` 同一入口。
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
- 性能轴只发布 p50/p95/p99/max/over50/over100，不当作"性能通过"结论。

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
- [x] compile-only：`build/lane-80-a1/compile-80b` exit=0，`COMPILE-ONLY NOT-LAUNCHED`，
  `RealPlayProbe.dll` sha256 `1bba673473a27f31432050020b91f1fee89e68a4305efb50e567e4a3a473d58b`；
  首轮 `compile-80` exit=1（5 个编译错误）保留为证据。
- [ ] 原生窗口（prometheus 单槽，本 lane 不跑）

**状态：wired_not_run。** 未运行游戏，没有原生结果，不得读作通过。
