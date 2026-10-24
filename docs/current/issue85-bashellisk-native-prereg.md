# #85 弹药巨蛇 Ammoconda/Bashellisk 原生双端终验 —— 冻结预注册（PREREG）

- 票：Gitea #85「[Boss表现] 弹药巨蛇 Ammoconda/Bashellisk」；两个独立测试 ID：`boss-presentation/ammoconda-normal`、`boss-presentation/ammoconda-fed`。
- lane：`hephaestus-85-a2` | attempt=a2 | **src epoch=3（epoch_ack=3；2026-10-25 main 三次 ff 前进：`62a41bc` 入 #84 WIP、`34d2ad1` 入 build 脚本 AnimationModule 引用、`9f6ab46` 入本票 3 文件）** | 证据 lane（不改 src、不部署、不合并）
- worktree：`.claude/worktrees/85-a2`；branch `wt/85-a2`；baseCommit `9f6ab467924ed2494645a65e6e4d4d7e5f3b7215`（2026-10-25 三次快进：`a6b820f` → `62a41bc`（main 合入 #84 未验收 WIP 旁支 `wip/84-scream2`，用户授权，**不等于 #84 验收**，本票判据与 #84 无关）→ `34d2ad1`（`build_and_run.ps1` 补 AnimationModule 引用，已 push/ SYNCED）→ `9f6ab46`（**本票 3 文件 ff 合入 main**：驱动布局修复 + analyzer docstring + 本 PREREG；本 lane 工作树 HEAD == main））
- 本文件唯一 docs 写路径：`docs/current/issue85-bashellisk-native-prereg.md`
- 冻结声明：本文件在本票任何原生窗口开始**之前**冻结。冻结后不改判据、不改阈值、不改 UNCOVERED 清单、不改执行参数；确需改动必须重冻并在 §11 写明理由与旧记录（不改写历史、不美化失败）。
- 执行分工：原生窗口只由 **prometheus** 执行（一窗一 GO、独占游戏进程）；本 lane 负责冻结判据、离线门、证据装配与判定建议。本 lane 不启动游戏、不跑原生、不部署、不合并、不写票面文本。

## 1. 六项格式门（sisyphus 计划门；缺一项即拒）

### ① 允许路径

- 全部写入限制在 worktree `.claude/worktrees/85-a2` 内；不改主工作树、不改其他 worktree。
- 允许：`docs/current/issue85-bashellisk-native-prereg.md`（本文件）；`tests/RealPlayBossPresentationAmmocondaCase.cs`（仅 §3 布局修复，sisyphus 2026-10-25 批准）；`tests/analyze_ammoconda_receipts.py`（仅 docstring 三行）；`build/lane-85-a2/**`（离线门日志、候选身份、证据包、清理记录）；`build/EtgMultiplayerMod.dll`（G1 主线构建产物；本 lane 不构建、不部署）；**§12 合规夹具改造新增 `tests/fixtures/boss-presentation-ammoconda-room/**` 6 文件（受控，见 §12.2；旧 `tests/RealPlayBossPresentationAmmocondaCase.cs` 只作单元证据、已退出原生路径）**。
- 禁止：`src/**`、其它 `tests/**`（尤其共享三件 `tests/run_real_play_probe.ps1`、`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs`）、`docs/**` 其它文件、Gitea 票面/评论、`local/**` 直接删除、`BepInEx/plugins` 永久部署、任何 merge/push/force-push。

### ② write_files

| 路径 | 动作 | 依据 |
| --- | --- | --- |
| `docs/current/issue85-bashellisk-native-prereg.md` | 新建（本文件） | 本 lane write_scopes |
| `tests/RealPlayBossPresentationAmmocondaCase.cs` | 改（+89/−7 量级）：共享根取 `-etgm-real-root`、布局前置门、A/B 收据配对断言、cross 表 A-only | sisyphus 2026-10-25 裁定 a) |
| `tests/analyze_ammoconda_receipts.py` | 改 docstring 用法（`--root <run>/ammoconda/run-*`） | 同上 |
| `build/lane-85-a2/**` | 新建：离线门日志、候选身份、证据包、清理记录 | 本 lane |
| `build/EtgMultiplayerMod.dll` | G1 主线 `build_and_run.ps1 -BuildOnly` 产物（不部署；本 lane 不再自行构建） | sisyphus 2026-10-25 裁定 e) + G1 门禁 |
| `tests/fixtures/boss-presentation-ammoconda-room/**` | 新建 6 文件（`fixture.json`、`RealPlayBossPresentationBashellisk.cs`、`run.ps1`、`static-gate.ps1`、`issue-registration.md`、`README.md`） | §12.2 合规夹具改造；sisyphus 2026-10-25 批准（minos 2026-10-25 要求 §1① 字面授权） |

### ③ watch_files（只读，不写）

- 产品通道：`src/EtgMultiplayerBossPartsWire.cs`、`src/EtgMultiplayerReplicaParts.cs`、`src/EtgMultiplayerBosses.cs`、`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerTransportPolicy.cs`、`src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerBashelliskDeathWire.cs`、`src/EtgMultiplayerBashelliskDeathCapture.cs`、`src/EtgMultiplayerBashelliskDeathVisual.cs`、`src/EtgMultiplayerWorld.cs`。
- 夹具/入口：`tests/projectile-instances/boss-presentation-ammoconda.json`、`tests/fixtures/boss-presentation/ammoconda/{catalog,ammoconda-normal,ammoconda-fed}.json`、`tests/RealPlayBossPresentationAmmocondaCase.cs`、`tests/RealPlayBossPresentationAmmocondaChecks.cs`、`tests/analyze_ammoconda_receipts.py`。
- 共享运行时（只读、不改）：`tests/run_real_play_probe.ps1`、`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs`、`tests/ProbeRunRules.ps1`、`tests/ProbeAuthorizedLive.ps1`、`tools/go_precheck.ps1`、`tools/measure_workspace_storage.ps1`。
- 票面与历史：`docs/current/boss-presentation-discovery-20261016.md:590-641`（矩阵）、`docs/current/issue85-boss-presentation-plan-20261024.md`、`docs/current/issue85-boss-presentation-evidence-20261024.md`（a1；其 §4 的落盘位置按本 PREREG §3 更正）、`docs/current/NATIVE_TEST_AUTHORIZATION.md`、`docs/current/boss-analyzer-layout-audit-20261024.md`。

### ④ 验收映射

§4 逐条给出票面 2×5×6 格的判据（读数/阈值/角色）与 UNCOVERED 处置；§5 独立复算；§6 性能轴；§7 判定层级。

### ⑤ 原生免除与否及理由

**不免除，必须原生双端窗口。** 理由：票面关闭条件明文要求「独立原生双端观察 + 实际负载性能」；产品通道（0xAC 身体节段 / 0xB9 逐节死亡）在 main 已实现，但本票**从未跑过任何原生窗口**——`tests/projectile-instances/boss-presentation-ammoconda.json` 记 `native_status: not_run`，`build/` 无任何 `*ammoconda*` 产物，游戏根无 `ammoconda/` 目录。离线门（analyzer `--self-test` / `--offline`、runner compile-only）只能证明「入口可编译、判据可复算」，**不能**证明呈现同步。

### ⑥ 依赖自检（共享注册点 / 拿不准项）

| 项 | 事实（file:line） | 处置 |
| --- | --- | --- |
| runner 参数转发 | `tests/run_real_play_probe.ps1:1009` 的 `-cin` 数组含 `boss-presentation-ammoconda`，转发 `-etgm-projectile-observation` | 已核在册；两轴命令都显式写 `-ProjectileObservation` |
| runner boss-presentation argv | `tests/run_real_play_probe.ps1:1074-1080` 转发 `-etgm-boss-presentation-cases/-repeats/-boss ammoconda` | 已核 |
| arena 准入 | `tests/RealPlayProjectileInstanceArena.cs:163-164`（常量）、`:621`（准入） | 已核 |
| probe 钩子 | `tests/RealPlayProbe.cs:1960-1961` 把 `output/role` 交给驱动；`:104-106` output=每端运行根；`:117` root=`-etgm-real-root` | §3 布局修复据此 |
| 启动授权门 | `tests/ProbeRunRules.ps1:5-14`：无 `-SaveProtectionWaived` 时启动直接抛 `NATIVE_STORAGE_ISOLATION_UNVERIFIED`；`tests/ProbeAuthorizedLive.ps1:2-10` | 执行单固定三 flag（§8.3） |
| go_precheck 必需 flags | `tools/go_precheck.ps1:39-42` 要求 `LaunchGame,UserAuthorizedLive,SaveProtectionWaived` | GO 前必须 `GO-PRECHECK PASS` |
| 候选部署路径 | `tests/run_real_play_probe.ps1:361` 读已装插件 hash；`:628` 正式文件审计清单；`:655` 候选复制到 `<run>/inputs`；`:883-887` 复制进每端 `plugins` 并比 hash；`:1432` 收窗后比对已装 hash | P0 用它证明「跑的是候选、正式插件未被改」 |
| 夹具健康 #314 | 收据 `fixtureHealth=100`、`fixtureHealthRequested=false`、`fixtureHealthNoRefill=true` | P0 逐条核（§9） |
| **拿不准 1**：0xB9 死亡流是否同时驱动客机 boss 血条退休 | 驱动只记 `clientDeathSeen`（死亡终态），不记血条帧 | 票面 N4 的「镜头/UI」只判「客机观察到死亡终态」；血条退休记 `UNCOVERED(not-observed:boss-bar-retire)` |
| **拿不准 2**：性能窗观察器开销 | 驱动场景扫描每 3 帧、残留每 5 帧（Motion/Performance 都付）；`-ProbeProfile Performance` 只关产品侧重型采集（`run_real_play_probe.ps1:110-121,1458-1487`） | 性能结论只对本夹具有效、不外推（§6） |
| **拿不准 3**：两端同写同一 windowDir 的日志时序 | 修复后同目录；A 在 `Begin` 清 stale `ammoconda-*` | 已加 peer-log 豁免；窗内禁止人工干预 |

## 2. 定位结论（实现已在 main；本票缺的是窗口，不是实现）

| 面 | 事实（file:line） |
| --- | --- |
| 0xAC 协议 | `src/EtgMultiplayerBossPartsWire.cs:7` `MsgBossParts=0xAC`；HeaderSize 16 / RecordSize 32 / MaxParts 32；`Valid()` 校验 magic+revision+len+NaN |
| 0xAC 生产 | `src/EtgMultiplayerReplicaParts.cs:95` `BroadcastBossParts`；发送节奏 `src/EtgMultiplayerBosses.cs:411`（`bossPartsSendTimer=0.05f`） |
| 0xAC 接收 | `src/EtgMultiplayerReplicaParts.cs:142` `HandleBossParts`；只接 `BashelliskHeadController`（`:35-40`）；分派 `src/EtgMultiplayerMod.cs:5957`、校验 `:6174-6175`；传输策略行 `src/EtgMultiplayerTransportPolicy.cs:321` |
| 0xB9 逐节死亡 | `src/EtgMultiplayerBashelliskDeathWire.cs:9` `Message=0xB9`；`:11` End；`:12` KindSprite/KindParticle/KindClippedSprite；`src/EtgMultiplayerBashelliskDeathCapture.cs:49`（`OnDeathCR` 迭代器）；客机重建 `src/EtgMultiplayerBashelliskDeathVisual.cs:135/:240`；分派 `src/EtgMultiplayerMod.cs:5964`、校验 `:6190-6191`、tick `:1629/:1633` |
| wire 版本 | `src/EtgMultiplayerProtocol.cs:563` `Revision = 139`；`:442` 注释「Revision 74 adds bounded, host-authored Ammoconda body snapshots (0xAC)」 |
| 夹具已合并 | 提交 `152b066`「test(#85): ammoconda boss-presentation entry (tests-only) refs #85」，是当前 base `62a41bc`（旧 base `a6b820f` 的后继）的祖先 |
| 从未跑过 | 实例记录 `native_status: not_run`、`closure_requires: [native, performance]`；`build/` 无 `*ammoconda*`；游戏根无 `ammoconda/` |

## 3. 窗口前置：布局修复（F-01 族；未合并则不排原生 GO）

**缺陷（静态可证）**：runner 给每一端独立运行根（`run_real_play_probe.ps1:958` `$runtime = <run>/<role>`；`:919` 把 ownership marker 写进该目录；`RealPlayProbe.cs:104-106` 断言 marker 就在 `output` 里 ⇒ `output=<run>/<role>`）。而驱动把 `windowDir` 建在 `output/ammoconda/run-<sha8>-s<sec>-r<rep>`，窗内**所有跨端文件屏障**都走这个目录：A 写 plan（驱动 `TickPlan`）、B 等 plan（超时 `PlanSeconds=60` ⇒ `INVALID(plan-timeout)`）、ready/done（`ReadyPath?/DonePath?`）、等对端 finished（`RunChecks`，`BarrierSeconds=45`）、`JudgeReceipts(windowDir)`、cross 表。判据侧要求每个 (case,cycle) 都有 A/B 两份（`RealPlayBossPresentationAmmocondaChecks.cs:229-257`），分析器只认单一扁平 root（`analyze_ammoconda_receipts.py:36-52`）。⇒ 未修时两端各写各的目录：B 必然 plan 超时，A 只判到自己半份（半窗假过风险），分析器只能看到一端。**本入口现状不能直接跑通。**

**修复（本 lane 已改，待合并；只改 1 个测试文件 + 1 行 docstring，判据零改动）**：

1. `Begin` 的共享根取 `-etgm-real-root`（runner 传入 `<run>`；`run_real_play_probe.ps1:967`），缺省回退本端 `output`；必须**绝对路径且存在**，否则 `INVALID(layout-preflight:shared-root-missing)`（不静默回退）。
2. `windowDir = <sharedRoot>/ammoconda/run-<sha8>-s<sec>-r<rep>`：两端同目录，文件名仍带 `A`/`B` 后缀。
3. 新增布局断言 `WriteLayoutPreflight()`：窗口结束枚举 `ammoconda-*-c*-*.json`，按 (case,cycle) 要求 A/B 双份，落 `ammoconda-layout-preflight-<role>.tsv` 与一行 `LAYOUT-PREFLIGHT ...` 日志；缺任一端 ⇒ 该端判 `INVALID(layout-preflight:paired-receipts-missing)`（与产品 FAIL 分开记）。
4. `ammoconda-cross.tsv` 只由 A 写（两端同写会抢句柄）；A 的 stale 清理跳过对端日志 `ammoconda-<peer>-log.txt`。
5. 布局前置失败时 `RunChecks` 必须抛出（静默 return 会被上层读成「检查跑完了」）。

**前置门**：修复未合并（ff-only、只动 `tests/` 与 docs）或离线门未过 ⇒ 不排原生 GO；窗口按 `INVALID(layout-preflight:...)` 记录而不是产品 FAIL。

## 4. 判据映射（票面 2 个测试 ID × 5 阶段 × 6 列）

### 4.1 `boss-presentation/ammoconda-normal`（cycle 1；case n1/n2/n4/n5）

| 阶段 | 观测面（票面列） | 判据与读数（来源） | 不成立时 |
| --- | --- | --- | --- |
| N1 入场 | 入场状态机 | A 收据 `introRunningSeen=true` 且 `introFinishedSeen=true` 且 `introPhasePeak>=2` | `FAIL(intro-machine)`（`Checks.RoleVerdict`） |
| N1 | 客机头部件 | B 收据 `clientHeadSeen=true` 且 `clientPartFirst>=0` | `FAIL(intro-client)` |
| N1 | 客机身体副本节奏 | 分析器 n1：`samples>=5`、`countRate>=0.99`、`posP95<=1.0`、`spriteRate/flipRate/colorRate>=0.99`（`frames.tsv` 复算；暖机 1.0 s、抖动 0.06 s、色差 8） | `FAIL(n1/c1:count-rate` 等 6 个 slug`)` |
| N2 身体节段 | 主机节段 | A 收据 `hostBodyFirst>=1` | `FAIL(host-no-body)` |
| N2 | 客机镜像 | B 收据 `clientPartFirst>=0` + 分析器 n2 同上 6 项 | `FAIL(n2/c1:...)` |
| N3 吞食强化 | —— | normal 周期不产 n3（`BuildQueue` 只在 cycle>1 追加 n3） | 见表 4.2 / `UNCOVERED` |
| N4 逐节死亡 | 主机终态 | A 收据 `hostSegmentTotal>=1` 且 `hostSegmentGone>=1` 且 `hostActorGone=true` | `FAIL(death-host)` |
| N4 | 客机终态 | B 收据 `clientDeathSeen=true` 且 `clientDeathPartPeak>=1` | `FAIL(death-client)` / `n4/c1:client-no-death-parts` |
| N5 退场 | 主机 | A 收据 `hostActorGone=true` | `FAIL(exit-host)` |
| N5 | 客机残留 | B 收据 `clientResidue==0`（每 5 帧场景扫描） | `FAIL(exit-residue)` / `n5/c1:client-residue` |
| 跨端 | 收据配对 | 每个 (case,cycle) 都有 A/B 两份（`JudgeReceipts` ⇒ `PASS(receipts=N)`）+ §3 布局断言 `PASS(keys=N)` | `INVALID(layout-preflight:paired-receipts-missing)` / `FAIL(missing-fed-receipts)` |

### 4.2 `boss-presentation/ammoconda-fed`（cycles 2..3；case n1..n5，含 n3 吞食强化）

| 阶段 | 观测面（票面列） | 判据与读数（来源） | 不成立时 |
| --- | --- | --- | --- |
| N1/N2 | 同 4.1 | 每周期各一份，判据同 4.1 | 同 |
| N3 吞食强化（主轴 1） | 主机吞食链 | A 收据 `hostPickupPeak>=1` 且 `hostGrowDelta>=1` 且 `hostBiteOpenSeen=true` | `FAIL(feed-chain)` / `n3/c*:no-pickup|no-grow|no-bite-open` |
| N3 | 客机增长镜像 | B 收据 `clientGrowFrames>=0` 且 `clientPartPeak>=max(1, hostBodyPeak-1)` | `n3/c*:client-no-grow|client-part-lag` |
| N3 | 服务端权威动作 | `hostHealthAfterFeed/hostMaxHealth` 只记录不设阈值；权威判据是 `hostGrowDelta`（Grow 次数） | 记录项，不判 |
| N4 逐节死亡（主轴 2） | 主机链 | 同 4.1 N4 主机 | `FAIL(death-host)` |
| N4 | 客机链 | 同 4.1 N4 客机（含 `clientDeathParticlePeak`） | `FAIL(death-client)` |
| N5 | 同 4.1 | 同 | 同 |

阈值来源双实现：驱动 `RealPlayBossPresentationAmmocondaCase.cs`（`PosTolerance=1.0f`、`MatchRateMinimum=0.99f`）与独立分析器 `analyze_ammoconda_receipts.py:25-33`（`POS_TOLERANCE=1.0`、`MATCH_RATE_MINIMUM=0.99`、`COLOR_TOLERANCE=8`、`TIME_TOLERANCE=0.06`、`WARMUP_SECONDS=1.0`、`EXPECTED_CASES=n1..n5`、`REQUIRED_UNCOVERED` 2 条）。**两处都必须过**：驱动 PASS 但分析器 FAIL ⇒ 记 `TOOL_DISCREPANCY`（不判产品 PASS）。

### 4.3 UNCOVERED 清单（必须原样声明，不得省略）

| 票面格 / 面 | 处置 slug | 原因（证据） |
| --- | --- | --- |
| 入场：镜头 | `UNCOVERED(not-observed:intro-camera)` | 驱动不读相机；窗口固定 `-CameraView room`，原生入场镜头需 `native` 视角 |
| 入场：UI（boss 名卡/血条出现） | `UNCOVERED(not-observed:boss-intro-ui-card)` | 驱动不读 UI 层级 |
| 入场：音效 | `UNCOVERED(authored-audio-bite)` | 0xBF/0xC0 只挂 4 个动画 callsite（`Checks.cs:32`） |
| 入场：灯光/屏幕 | `UNCOVERED(cell-U:lighting-screen)` | 产品无 Boss 专灯通道（`Checks.cs:28`） |
| 身体节段：材质/形状 | `UNCOVERED(no-channel-battle-material)` | 0xAC 只带色值不带材质（`Checks.cs:35`） |
| 入场：客机入场回放通道仅 Meduzi + GatlingGull 两条，Ammoconda 两者皆无 | `product-gap:client-boss-intro-gull-only` ※ | `Checks.cs:27`；`src/EtgMultiplayerBosses.cs:598`（调用 `TryStartClientMeduziIntro`）、`:880-886`（定义，门槛 `MeduziIntroDoer`）、`:199-200`（bit3 仅 gull）、`:223-229`（仅 `gullAnimator` 填入场素材）、`:599`（`(flags & 9) != 9` 早退）；`grep -n Gorgun src/EtgMultiplayerBosses.cs` = **0 命中** |
| 吞食：客机 PickupCR / buffEffect / 强化材质 | `product-gap:ammoconda-feed-pickupcr` | `Checks.cs:31`；`src/EtgMultiplayerReplicaParts.cs:35-40,95-99`、`src/EtgMultiplayerMod.cs:2320-2345,2384-2520` |
| 死亡：死亡灯光/震屏/淡出 | `UNCOVERED(cell-U:death-light)` | `Checks.cs:37` |
| 死亡：逐颗出血粒子轨迹 | `UNCOVERED(not-observed:particle-tracks)` | 0xB9 只发 anchor kind，粒子在客机本地生成；只判 `clientDeathParticlePeak>=1` |
| 死亡：客机 boss 血条退休 | `UNCOVERED(not-observed:boss-bar-retire)` | 驱动不记血条帧（§1⑥ 拿不准 1） |
| 角色互换（真 host/client 交换） | `UNCOVERED(order-bias-control:role-swap-unsupported)` | runner 固定 A=authority/B=client；互换需改共享 runner，本轮不做（§8.4 只用交替分析顺序，**不是**角色互换） |
| 性能轴 | 见 §6 | 单候选单窗、无基线臂、不宣称提速 |


※ token 名**沿用历史命名** `gull-only`（多票已用同码，不改名）；**实际语义 = 该 Boss 无专属客机入场通道，通用回放仅对 GatlingGull 生效**。当前实测共有**两条**客机入场通道：Meduzi 专属（`TryStartClientMeduziIntro`）与 GatlingGull 专属（flags bit3 + `introSprite`）。
#### 4.3.1 `UNCOVERED` 承接票映射（2026-10-25；Lead 裁定：产品侧通道类一律挂伞票 **`#318`**）

| slug | 承接票 | 说明 |
| --- | --- | --- |
| `product-gap:client-boss-intro-gull-only` | **`#317`**（客机入场泛化） | 唯一仍归 #317 的产品缺口 |
| `UNCOVERED(authored-audio-bite)` | **`#318`**（专属音频通道） | 客机侧音频表现通道 |
| `UNCOVERED(no-channel-battle-material)` | **`#318`**（复制体部件材质通道） | 0xAC 只带色值不带材质 |
| `product-gap:ammoconda-feed-pickupcr` | **`#318`**（复制体部件 / 吞食通道） | 客机 `PickupCR`/`buffEffect`/强化材质 |
| `UNCOVERED(cell-U:lighting-screen)` | `#318`（房间 ambient / 屏幕表现） | 产品无 Boss 专灯通道 |
| `UNCOVERED(cell-U:death-light)` | `#318`（死亡灯光/震屏/淡出） | 同族表现通道 |
| `UNCOVERED(not-observed:particle-tracks)` | `#318`（骨屑/碎屑表现通道） | 客机本地生成，轨迹不可采 |
| `UNCOVERED(not-observed:boss-bar-retire)` | `#318`（黑化血条通道） | 客机 boss 血条退休表现 |
| `UNCOVERED(not-observed:intro-camera)` | `#316`（帧级采样：相机位姿） | 量具缺口，非产品缺口 |
| `UNCOVERED(not-observed:boss-intro-ui-card)` | `#316`（帧级采样：UI 层级） | 量具缺口 |
| `UNCOVERED(order-bias-control:role-swap-unsupported)` | `#86` 需求（route 能力票：A/B 角色互换） | runner 固定 A=authority |
| 性能轴（§6） | `#86` 需求（route 能力票：基线臂/重复窗） | 单候选单窗，无基线臂 |

规则：①**不得**再用「超出本票范围」代替归属；每条 `UNCOVERED` 必须落到 `#316`/`#317`/`#318`/`#86` 之一。②产品侧通道类（音频/碎屑/ambient/血条/部件/灯光）一律 `#318`；帧级采样与 UI/相机读数类归 `#316`；route 能力类归 `#86` 需求。③`#318` 与本票互补不重叠：它只做**客机侧表现通道**，不改阈值与既有通道语义；其验收「每项至少一窗原生真实呈现」不阻塞本票开窗，只阻塞本票「通过关闭」的条件 2。
### 4.4 客机入场回放自证（Lead 裁定 2026-10-25；本票选 **A**）

**结论：A —— Ammoconda 的客机入场走通用路径，而通用路径当前只有 GatlingGull 有素材 ⇒ 入场段不可判 PASS。**

证据（`grep` 实测，不猜）：

- `src/EtgMultiplayerBosses.cs:200`：`| (gull != null ? 8 : 0)` ⇒ flags **bit3 仅在 `GatlingGullIntroDoer != null` 时置位**；
- `src/EtgMultiplayerBosses.cs:223-229`：`if (gull != null && gull.gullAnimator != null) { … frame.introSprite = sprite.spriteId; frame.introPosition = …; frame.introHeight = …; }` ⇒ **只有 Gull 填入场素材**；
- `src/EtgMultiplayerBosses.cs:599`（同 `:802`）：`if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` ⇒ 客机入场回放要求 `flags&9==9`，只有 Gull 满足；
- 全 `src` grep `Bashellisk|Ammoconda`：仅命中 `src/EtgMultiplayerBashelliskDeathCapture.cs`（**死亡捕获**，`OnDeathCR` postfix/池/特效），**无任何入场实现**；
- 客机入场**实测有两条通道**，均非 Ammoconda：Meduzi（`src/EtgMultiplayerBosses.cs:598` 调用、`:880-886` 定义，门槛 `MeduziIntroDoer`，另需 `frame.flags & 1`）与 GatlingGull（`:199-200` bit3、`:223-229` 入场素材、`:599` 早退）；`grep -n Gorgun src/EtgMultiplayerBosses.cs` = **0 命中**（无 Gorgun 专属入口）。
- 游戏侧 Ammoconda **确有**原生入场 doer：`decompiled/BashelliskIntroDoer.cs:6-7` `[RequireComponent(typeof(GenericIntroDoer))] public class BashelliskIntroDoer : SpecificIntroDoer` ⇒ 主机侧 `GenericIntroDoer` 存在（`BossStateIntro` 可读到 `running/phase`），但**产品侧没有任何客机回放入口**处理 `BashelliskIntroDoer`（全 `src` grep `BashelliskIntro` = 0）⇒ 客机看不到入场动画，结论 A 不变。
- boss 专属 IntroDoer 仅存在于：`src/EtgMultiplayerBossAssembly.cs:439`（`BulletBrosIntroDoer`）、`:452/477`（`GatlingGullIntroDoer`）、`src/EtgMultiplayerBlobulordPresentation.cs:166`（`BlobulordIntroDoer`）；`src/EtgMultiplayerMeduziVisuals.cs` **全文件无 `intro` 字样**（纯视觉广播）。

判据后果（写死）：

1. 本票判定时**强制**记录 `UNCOVERED(product-gap:client-boss-intro-gull-only)`（§4.3 已声明；本条细化为「客机入场段**不可判 PASS**」）。
2. **不得**以主机侧读数（`N1.intro seen/start/end`、`introRunningSeen`）替代客机回放判定；两者不是同一面。
3. 仍可判的部分：主机入场状态机（§4.1 行 92）、客机部件/副本（`replicaBodyFrames` 的 `frames/parts` 与部件 `sprite/color/pos`，§4.1 行 93/96 的存在性部分）。**只有**「客机入场动画回放」一面不可判 PASS。
4. 改判条件：atlas「Gull-only 泛化」产品票落地并合入后，需新的 PREREG 修订 + minos 复签，方可改判该面；本票不得自行放宽。

### 4.5 观察器读数契约（v2.4；`N1..N5` / 日志行 / `notes` token 的唯一权威定义）

观察器实现：`tests/fixtures/boss-presentation-ammoconda-room/RealPlayBossPresentationBashellisk.cs`；其中 `// >>> selfcheck-state` 与 `// <<< selfcheck-state` 之间是**无 Unity 依赖**的状态机，离线自检脚本**按标记原样抽取**编译并喂合成帧序列（不是副本，改代码即改自检）。

| 字段 | 实现读数 | 缺失/未发生时的写法 |
| --- | --- | --- |
| `N1` | `intro seen/start/end`（宿主 `BossFixtureIntroSeen/StartFrame/EndFrame`）+ `clientPhases`/`clientIntroSprites` + `introSource=generic-gull-only` | 阶段未发生 ⇒ `unobserved(phase-absent:<原因>)` |
| `N2` | `hostSegments first/max/last/growEvents`（`BashelliskHeadController.Body` 遍历）+ `clientFramesMax`/`clientPartsMax`（`Field<IDictionary>("replicaBodyFrames")`） | 无段读数 ⇒ `MISSING(segments)`；客机无副本 ⇒ `unobserved(phase-absent:no-replica-frames)` |
| `N3` | `pickupMax`/`midPickupEdges`/`feedCompleted`（`BashelliskHeadController.AvailablePickups`、`IsMidPickup` 上升沿/下降沿）+ `grows` + `clientPartsGrowth` | 无 pickups 通道 ⇒ `MISSING(pickups)` |
| `N4` | `hostDeath`、`deathSegments`(max)、`deathSegmentsMin`、`gone = hostSegments max − deathSegmentsMin`、`clientDeathStreams/closed/views/terminal`（`Field<IDictionary>("bashelliskDeathStreams")` 的 `view/closed/terminalReceived`）、`clientDeathPartPeak` | 无死亡边沿 ⇒ `unobserved(phase-absent:no-death-edge)`；客户端死亡但无流读数 ⇒ `MISSING(death-streams)` |
| `N5` | `hostRetired`/`clientRetired`/`headController`/`samples` | 同上规则 |
| `notes` | `product`、`role`、`room`、`samples`、`hpFirst/hpLast/hpMax`、**`stageSeconds={fight,death,retire}`**、**`fixtureHealth=100.0 fixtureHealthRequested=false fixtureHealthNoRefill=true`**、`deathChain`、`retire` | 读不到玩家血量 ⇒ `fixtureHealth=MISSING(fixture-health)` |

写死规则（判据）：

1. **禁止**出现 `unobserved(not-implemented)`：无实现即视为未过门（自检与静态门都拦）；只允许 `unobserved(phase-absent:<具体原因>)`（该阶段确实未发生）与 `MISSING(<字段>)`（输入缺失，必须显式报错，**不得静默 0**）。
2. `N1..N5` 与 `notes` 在**每个采样点**回填共享 `BossPresentationFixtureObservation`（不只结尾），因此即便运行被提前收尾也不会退回默认 `unobserved`。
3. **观测终止条件**（与战斗时长解耦）：击杀 → 死亡链完成（`hostDeath=1 ∧ gone>=1 ∧ clientDeath=1 ∧ terminal=1`）→ 退役完成（`hostRetired=1 ∧ clientRetired=1`）→ 立即结束；死亡边沿之后最多再等 **60 s**，超时记 **`INCOMPLETE(death-chain-timeout)`**（**不是** PASS）；总预算仍受 `observationSeconds=240` 约束。窗口期可用时长由 #86 新增能力保证：本夹具 `fixture.json` 设 **`postKillHoldSeconds=30`**（整数秒 1..120，runner 侧 `[ValidateRange(1,120)]`，非法值显式 `INVALID(fixture:post-kill-hold-invalid)`），因此击杀后至少还有 30 s 观测窗，与战斗长短无关。
4. 日志读法：`BASHELLISK-BEGIN`（身份/角色/房间/预算）、`BASHELLISK-HEAD`（段/吞食状态，变化才打）、`BASHELLISK-REPLICA`（客机副本 frames/parts）、`BASHELLISK-DEATH-HOST`（死亡边沿剩余段）、`BASHELLISK-DEATH-CLIENT`（客机死亡流）、`BASHELLISK-TIMEOUT`（死亡链超时）、`BASHELLISK-RESULT`（`notes` 全量）、`BASHELLISK-N1..N5`（五组终值）。
5. **收据字段（#86 批 1 已合入，2026-10-25 起生效）**：
   - `stageSeconds={fight,death,retire}` 仍写在驱动可写的 `observation.notes`（harness 未提供顶层字段）。
   - `fixtureHealth` / `fixtureHealthRequested` / `fixtureHealthNoRefill` **已是收据顶层字段**：共享夹具无条件写，未提供时恒为 `MISSING(<field>)`。本驱动在观察开始即调用 `BossFixtureProvideFixtureHealth(100f, 0f, true)` ⇒ 顶层恒为 `100.0` / `0.0` / `true`（`0.0` 表示「未请求」，即 `Requested=false` 的数值写法，格式由共享夹具决定）。`notes` 内的 `fixtureHealthTopLevel=…` 仅作**同一次调用的回显**，判定以**顶层字段**为准。
   - 这两类都是**采集通道**，不是 `#316` 的帧级采样。
## 5. 独立复算与离线门（窗口前必须全绿）

| 门 | 命令 | 通过判据 |
| --- | --- | --- |
| 分析器自检 | `py -3 -B tests/analyze_ammoconda_receipts.py --self-test` | 打印 `SELF-TEST PASS`，exit 0（含 4 个反向控制被拒） |
| 分析器离线契约 | `py -3 -B tests/analyze_ammoconda_receipts.py --offline` | 打印 `OFFLINE PASS`，exit 0 |
| runner 编译门 | `tests/run_real_play_probe.ps1 ... -CompileOnly -OutputDirectory build/lane-85-a2/compile-<ts>` | 打印编译成功且 `COMPILE-ONLY NOT-LAUNCHED`；不产生任何启动 |
| GO 前置 | `tools/go_precheck.ps1` | `GO-PRECHECK PASS`（含 `LaunchGame,UserAuthorizedLive,SaveProtectionWaived`、候选 sha、输出目录不存在） |
| 布局修复合并 | `git merge-base --is-ancestor <fix-commit> HEAD` 于 main | 0 |

窗口后复算：`py -3 -B tests/analyze_ammoconda_receipts.py --root <run>/ammoconda/run-<sha8>-s<sec>-r<rep> --write` ⇒ exit 0 (`PASS`)，并落 `ammoconda-analysis.tsv`（列：`case,cycle,hostFrames,clientFrames,hostBodyPeak,clientPartPeak,hostGrowDelta,clientGrowFrames,hostSegmentGone,clientDeathPartPeak,clientResidue,countRate,posP95,spriteRate,flipRate,colorRate,samples`）。exit 1 = FAIL；exit 2 = INVALID（输入/契约不成立）。

## 6. 性能轴（独立窗口、独立判据；单候选、无基线臂）

- 数据源：`-ProbeProfile Performance` 强制开帧表（`run_real_play_probe.ps1:111,117-119`），runner 逐端要求 `<run>/<role>/frame-times.tsv` 非空（`:1444-1457`），并要求 `capture-profile.json` `phase=close`、`closeReason=probe-close`、`profile=Performance`、且所有 heavy collector `installed=false` 且 `executed` 全 0（`:1458-1487`）。
- 列（`tests/RealPlayProbe.cs:204`）：`seconds, deltaMs, frame, loading, wallClock, clockText, gc0, gc1, gc2, heapBytes, heapSizeBytes`；统计对象 = `deltaMs`，排除 `loading=1` 帧与首帧。
- 发布量（逐端 + 合并）：`frames`、`p50Ms`、`p95Ms`、`p99Ms`、`maximumMs`、`framesOver50`、`framesOver100`、`gc0` 增量。
- 冻结判据（只到「无新增长帧 / 无异常」，不宣称相对基线提速）：
  - `PERF_INVALID`：任一角色 `frame-times.tsv` 缺失/0 数据行，或 `capture-profile.json` 不满足上条。
  - `PERF_PASS`：两端 `framesOver100==0` 且 `p99Ms<=50` 且 `maximumMs<=250`。
  - `PERF_ATTENTION`：`framesOver100>0` 但只出现在窗口前/收尾段（记录帧号与秒数，标注不可归因）；判 `PARTIAL(perf-spikes-unattributed)`，不据此判产品失败。
  - `PERF_FAIL`：`framesOver100>0` 且落在 case 运行段，或 `maximumMs>250`；判 `FAIL(perf)` 并附帧号/秒数。
- 声明限制：本窗口的帧表**包含观察器自身开销**（驱动每 3/5 帧场景扫描），只对本夹具有效，不外推到无观察器运行；不宣称相对基线提速（sisyphus 2026-10-25 裁定）。

## 7. 判定层级与失败分类

| 层级 | 记法 | 触发 |
| --- | --- | --- |
| 窗口无效 | `INVALID(<reason>)` | 身份未绑定、布局前置失败、缺收据配对、plan/ready/finished 屏障超时、进程超时/崩溃、`frame-times.tsv` 空、`capture-profile.json` 不合约、save 指纹变化 |
| 产品不成立 | `FAIL(<slug>)` | 判据不成立（§4/§6 的任一格） |
| 部分覆盖 | `PARTIAL(<slug>)` | 判据成立但有声明外的 UNCOVERED 面或不可归因尖峰 |
| 覆盖不足 | `UNCOVERED(<slug>)` | §4.3 清单 |
| 通过 | `PASS` | 全部判据成立 + 分析器 exit 0 + P0 全绿 + UNCOVERED 清单原样声明 |

硬规则：**到达、启动成功、进程 exit 0、编译成功、离线门通过、`result.json status=PASS` 中的任何一项单独都不构成原生 PASS**；只有 §9 P0 全绿 + §4/§6 判据全绿 + 独立分析器 exit 0 才可判 PASS。任一 FAIL 记录不得以「重跑一次」覆盖；重跑须新窗口、新 GO、并在证据里保留旧窗口记录。

## 8. 执行单（prometheus；一窗一 GO）

### 8.1 前置链（顺序不可换）

1. 布局修复合并进 main（ff-only，只动 `tests/` 与 docs），离线门全绿（§5）。
2. 候选构建（**G1：主线、合并后、交付 GO 前**）：`git rev-parse HEAD`=`9f6ab46…`、`git status --porcelain src` 为空，然后 `build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`；报告 sha256/字节数/src 文件数+总字节/`error CS=` 计数（必须 0）。
   **已发生（sisyphus，2026-10-25，G1 主线；三次构建，同一 `src`）**：
   - 构建① base `34d2ad1`：exit 0 / error CS=0 / warning 72 / 346 源文件 / DLL `fa03c254…4f5a` / 4,412,416 B / rsp `58f00210…` —— **作废**（base 已被取代）。
   - 构建② base `9f6ab46`：同参数 / DLL `ed7fb0ce424e9c2cd2f2b6071ad0703308cc016d35f01f30fc4a9a2b0a07ddf5` / 4,412,416 B —— **作废**（被第三次构建覆盖，从未跑窗口）。
   - 构建③ base `850a29a`（= 本票 PREREG 定稿合并后的 main）：exit 0 / `BUILD-OK NOT-DEPLOYED` / error CS=0 / 346 源文件 / DLL sha256 `8c0b1c0067a0c8f3e161af8733bda21fdb224f9656f11754d6e7db50a8a83aa1` / 4,412,416 B / rsp sha `58f00210a3a599eada868d38fb808fabedcf7bd3dc4c9c44dd737509fb283078` / 构建时刻 `2026-10-25T02:35:41+08:00` / 构建时 HEAD=`850a29a` —— **本票唯一候选**。
   **构建不可复现（必须记住的事实）**：同一份 `src` 在 `34d2ad1` 与 `9f6ab46` 两次构建，DLL 字节数相同（4,412,416）但 sha256 不同（`fa03c254…` → `ed7fb0ce…`）。因此本票**不声称任何「同一候选 sha256」「可复现构建」**；候选身份一律写成「**本次构建事实**」三元组：构建 HEAD + 构建时刻 + rsp sha，外加该次产出的 DLL sha256/bytes。
   本 lane 在旧 base `a6b820f` 上产出过的候选（sha256 `9CD80978…6DFE` / 4,365,824 B）**作废**：从未跑过任何窗口，不得作为本票候选，也不得作为任何判定输入（原因为 base 前进 + 构建不可复现）。
3. minos 签章（PREREG + 修复 diff + 离线门日志）。
4. `tools/go_precheck.ps1` `GO-PRECHECK PASS`。
5. GO 下达（prometheus 独占游戏进程；同一时间只有一票在 native）。

### 8.2 身份四元组（每个窗口都必须齐）

| 项 | 字面值（2026-10-25，G1 主线构建事实） |
| --- | --- |
| 候选构建时 HEAD | `850a29a96167fb588ce96cc632237a9df791a11e`（主线 == 本 lane 工作树；**窗口时 HEAD 另行记录**，两者都必须出现在窗口记录里） |
| 部署件 SHA | `8c0b1c0067a0c8f3e161af8733bda21fdb224f9656f11754d6e7db50a8a83aa1`（4,412,416 B；runner `:884` 每端复核）。旧值 `ed7fb0ce424e9c2cd2f2b6071ad0703308cc016d35f01f30fc4a9a2b0a07ddf5` **作废**（被构建③覆盖、从未跑窗口、不作判定输入） |
| 候选 SHA | 同上 `8c0b1c00…`（sha8=`8c0b1c00`；收据 `candidateSha256` 与窗口 token `<sha8>` 取此值 ⇒ 收据目录 `run-8c0b1c00-s<秒>-r<重复>`）；旧值 `ed7fb0ce…` 作废 |
| wire Rev | `139`；候选由上述 HEAD 构建 |
| 构建事实 | **构建时 HEAD = `850a29a`**、构建时刻 `2026-10-25T02:35:41+08:00`、rsp sha `58f00210a3a599eada868d38fb808fabedcf7bd3dc4c9c44dd737509fb283078`、`build_and_run.ps1` sha256 `b9a55214…`；**窗口时 HEAD** 由窗口记录单独给出（GO 文本同时写两者）；**不声称可复现** |

候选路径：主线 `build/EtgMultiplayerMod.dll`（**G1 产物**）；`ETGM_CANDIDATE_PATH` 指同一文件。四元组任一缺失/不一致 ⇒ `INVALID(identity-unbound)`。若窗口内实测 `candidateSha256` 与 `ed7fb0ce…` 不同 ⇒ `INVALID(candidate-mismatch)` 并停窗上报（不得现场改值凑合）。

### 8.3 两轴命令（逐字；相对仓库根执行）

**Motion 窗（正确性：n1/n2/n4/n5 + 吞食强化 n3 + 逐节死亡；1 窗）**

```
tests\run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
  -ProjectileInstance boss-presentation-ammoconda -ProjectileInstanceArena `
  -ProjectileSeconds 240 -BossPresentationCases all -BossPresentationRepeats 3 `
  -ProjectileObservation Motion -ProbeProfile Motion -ProjectileFrameRate 60 `
  -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product `
  -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity `
  -TimeoutSeconds 900 -ProductPath build\EtgMultiplayerMod.dll `
  -OutputDirectory build\lane-85-a2\native-85-motion-<yyyyMMdd-HHmmss>
```

**Performance 窗（性能轴；1 窗）**

```
tests\run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
  -ProjectileInstance boss-presentation-ammoconda -ProjectileInstanceArena `
  -ProjectileSeconds 180 -BossPresentationCases all -BossPresentationRepeats 2 `
  -ProjectileObservation Performance -ProbeProfile Performance -ProjectileFrameRate 60 `
  -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product `
  -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity `
  -TimeoutSeconds 900 -ProductPath build\EtgMultiplayerMod.dll `
  -OutputDirectory build\lane-85-a2\native-85-perf-<yyyyMMdd-HHmmss>
```

`-OutputDirectory` 必须是 `build` 下**不存在**的新目录（`run_real_play_probe.ps1:346-355`），命名用语义时间戳，不用随机数；不预设 `-installedHash`（由 runner 读实际部署值）。

> **G1/G2 路径口径（sisyphus 2026-10-25）**：G1 = 所有候选的产品编译只在主线做（合并后、交付 GO 前）；G2 = 原生窗口一律在主线跑。故上面两条命令的「相对仓库根」= **主线仓库根**；证据包一律落主线 `build\lane-85-a2\native-85-*`，不落 worktree。命令与参数本身不变。

### 8.4 批次与顺序（声明的限制）

- 一个窗口内分 2 个交替批次，**只用同一份 A/B 收据，只交替判定分析顺序**：批 1 以 A 为主读、B 为镜像（覆盖 cycle 1..2），批 2 以 B 为主读、A 为镜像（覆盖 cycle 3；性能窗为 cycle 2）。判据/阈值两批完全相同。
- 这**不是**角色互换验证：真 host/client 互换需要改共享 runner，本轮不做，原样声明 `UNCOVERED(order-bias-control:role-swap-unsupported)`。

### 8.5 与 a1 计划的差异（逐字 argv diff）

| 项 | a1（`issue85-boss-presentation-evidence-20261024.md`） | 本 PREREG | 理由 |
| --- | --- | --- | --- |
| 启动授权 | 只有 `-LaunchGame` | 增加 `-UserAuthorizedLive -SaveProtectionWaived` | 不加则 `NATIVE_STORAGE_ISOLATION_UNVERIFIED`（`ProbeRunRules.ps1:5-14`） |
| 收据落盘 | 写「落盘在游戏根」 | `<run>/ammoconda/run-<sha8>-s<sec>-r<rep>/`（两端同目录） | 布局修复（§3） |
| 角色差异 | 未声明 | `-DifferentCharacters` | 两端不同角色才会走到「客机呈现」路径 |
| 性能 | 未给独立窗口 | §6 独立窗口 + 冻结判据 | 票面要求「实际负载性能」 |
| 存档保护 | 未声明 | `-SaveProtectionWaived` + `Slot*` `Get-FileHash` 前后快照（补偿：豁免后 runner 跳过 `save-before.json`/`save-after-audit.json`，`run_real_play_probe.ps1:1417`） | 保存补偿不可省 |

### 8.6 窗内禁止

不改参数重跑、不中途 kill、不手工改/删收据、不复制上一窗文件进新窗、不并行跑第二张票、不动存档与正式插件。

## 9. P0 窗口有效性（缺一条即 INVALID，不得记 PASS）

1. 身份四元组齐（§8.2），候选 sha 与收据 `candidateSha256` 一致。
2. `result.json` 存在且 `status=PASS`（`run_real_play_probe.ps1:1510-1530`；`:1598-1600` 是 FAIL 重写）。
3. 布局：`ammoconda-layout-preflight-A.tsv`/`-B.tsv` 均 `PASS(keys=N receipts=2N)`，`LAYOUT-PREFLIGHT PASS` 日志两端各一行。
4. 驱动 VERDICT：`PASS(receipts=N)`（`Checks.cs:229-257`），无 `INVALID(...)`。
5. 独立分析器 exit 0（§5），`ammoconda-analysis.tsv` 全行无 `-` 关键列缺失。
6. 收据齐：`ammoconda-plan.tsv`、两端 `-ready.ok`/`-A-done.ok`、`ammoconda-finished-A.ok`/`-finished-B.ok`、每个 case 的 `-A.json`/`-B.json` + `-frames.tsv` + `-facts.tsv`。
7. 夹具健康：收据 `fixtureHealth=100`、`fixtureHealthRequested=false`、`fixtureHealthNoRefill=true`。
8. 存档补偿：`Slot*` 的 `Get-FileHash` 前后快照集合完全一致（本 lane 在 prometheus 起窗前/收窗后各跑一次，落 `build/lane-85-a2/save-fingerprint-<ts>-{before,after}.tsv`）；不一致 ⇒ INVALID 并立即上报。
9. 正式插件未被改：`result.json.installedHash` == 窗口前 `BepInEx/plugins/EtgMultiplayerMod.dll` 的 sha256（`run_real_play_probe.ps1:361,1432`），`formal-files-after.json` 与 before 一致。
10. 无异常：两端 `player.log`/`realplay.log` 无未捕获异常行；`process-finalization.json` 正常；无二次启动。
11. 布局修复提交在 `HEAD` 祖先内（§5）。

## 10. 证据包与清理（AGENTS.md 存储规则）

- 证据包（保留，轻量）：`build/lane-85-a2/<window>/` 下只留 `result.json`、`live-authorization.json`、`process-finalization.json`、`formal-files-before/after.json`、`save-fingerprint-*.tsv`、`ammoconda/run-*/`（收据 json + facts.tsv + plan.tsv + layout-preflight + cross.tsv + 分析器 tsv）、两端 `frame-times.tsv`（性能窗必需）、以及 `EVIDENCE.md`（身份四元组、P0 逐条、逐格读数、UNCOVERED、判定建议）。
- 删除（每窗结束立即）：`build/lane-85-a2/<window>/<role>/` 的运行时副本（游戏目录镜像、BepInEx 拷贝、日志原文件、截图、存档副本）、重复快照、缓存；`build/lane-85-a2/compile-*` 仅留日志。
- 记录：每窗在结论里写「清理范围 + 清理前后 `build/` 与 worktree 占用（`tools/measure_workspace_storage.ps1`）+ 未清理项及用途」；清理受阻记 `BLOCKED` 并列出残留，不宣称已清理。

## 11. 冻结与变更记录

| 日期 | 变更 | 理由 |
| --- | --- | --- |
| 2026-10-25 | 初版冻结（a2） | 票面要求先冻结再开窗；布局缺陷修复后重排窗口 |
| 2026-10-25 | §8.3 追加 G1/G2 路径口径；新增 §11.1 非判据补充（P0-8 存档指纹落点、G1/G2 路径口径、minos 记录项） | sisyphus 2026-10-25 批准：只补落点/方向/记录，不改判据、阈值、UNCOVERED 清单、执行参数；minos #85 PASS 附记录项 |
| 2026-10-25 | base `a6b820f` → `62a41bc` → `34d2ad1ab8caf96f4e9156040168afa97424fe3a`（header/§2 祖先关系/§8.1 候选构建/§8.2 候选路径/§1② 产物来源），旧 base 候选作废说明；`epoch` 0→1→**2**；记录 G1 首轮主线 compile-only 读数 | main 连续两次 ff 前进（#84 WIP 入 main、build 脚本补 AnimationModule 引用，均已 push/ SYNCED，用户授权，≠ #84 验收）；G1 要求候选只在主线构建。判据、阈值、UNCOVERED 清单、执行参数均不变 |

| 2026-10-25 | base → `9f6ab46`（本票 3 文件已 ff 合入 main）；`epoch` 2→**3**；§8.2 四元组填字面值（候选 `ed7fb0ce…` / 4,412,416 B / rsp `58f00210…` / HEAD `9f6ab46` / wire `139`）；新增「构建不可复现」事实与「本次构建事实」三元组口径；worktree 旧候选 `9CD80978…` 标作废 | main ff 合入本票 patch 后按 G1 重跑 compile-only（exit 0 / error CS=0 / warning 72 / 346 源文件）；**同一 `src` 两 base 构建字节相同但 sha 不同**（`fa03c254…` → `ed7fb0ce…`）⇒ 以后只写本次构建事实、不得声称可复现。判据、阈值、UNCOVERED 清单、执行参数均不变 |
| 2026-10-25 | §8.1/§8.2 候选值 `ed7fb0ce…` → `8c0b1c0067a0c8f3e161af8733bda21fdb224f9656f11754d6e7db50a8a83aa1`（4,412,416 B、构建时刻 `2026-10-25T02:35:41+08:00`、构建时 HEAD `850a29a`、rsp `58f00210…`、sha8=`8c0b1c00`）；`ed7fb0ce…` 明标作废；四元组表头改为「候选构建时 HEAD」并强制窗口时 HEAD 另行记录 | 主线因合入本 PREREG 定稿（`850a29a`）重构建，候选 sha `ed7fb0ce`→`8c0b1c00`；`src` 字节未变（同一 src 三次构建三个 sha：`fa03c254`→`ed7fb0ce`→`8c0b1c00`）；**不声称可复现**。判据、阈值、UNCOVERED 清单、执行参数均不变 |

### 11.1 非判据补充说明（2026-10-25，sisyphus 批准；只补落点/方向/记录，不改判据）

- **P0-8 存档指纹落点**：存档根 = `%USERPROFILE%\AppData\LocalLow\Dodge Roll\Enter the Gungeon`（`run_real_play_probe.ps1:356`）；指纹对象 = 该目录下 `Slot*.save`（与 `run_real_play_probe.ps1:906` 同一 glob）；补偿快照 = 起窗前 / 收窗后各一次 `Get-FileHash -Algorithm SHA256`；两次集合不一致 ⇒ `INVALID(window-save-drift)` 并立即上报。§9 第 8 条的判据文字不变。
- **G1/G2 路径口径**：G1 = 所有候选的产品编译只在主线做（合并后、交付 GO 前）；G2 = 原生窗口一律在主线跑（worktree 只放代码与离线门）。因此 §8.3 的「相对仓库根执行」= 主线仓库根；证据包一律落主线 `build\lane-85-a2\native-85-*`。§8.3 的命令与参数不变。
- **minos #85 = PASS 记录项**：diffHash `04BF925E…DAC3`（11,799 B）、越界 0（3/3 在允许清单、0 src）、需修点 0；minos 只覆盖「范围 + 计划一致性」，**不代替** BUILD / 离线门 / 原生门。实际净变更 **+92/−7**（tests 1 个文件），§1② 原写「+89/−7 量级」是量级描述，以本行为准；判据不变。
- **NO-OP 说明（无效尝试，未参与任何判定）**：2026-10-25 曾尝试 driver+checks+arena 的隔离编译以提前抓 C# 错误，因传参写法错误（CS2005 / `-out:` 规格）失败，未产出候选 DLL、未参与任何判定；中间件（`build/lane-85-a2/three-file-check.rsp` 等）在收窗清理时删除并在清理记录里列名。
- **文件身份（不改写历史）**：本文件三次已记录版本 —— `FC6E06BDBD5A360C949A9D164611235E525B83A6010EB028BDF0990F078C49C7`（266 行 / 27,742 B，初版冻结）→ `9E91D3A80B5556C65EC39D4101ABFCD1DE470C75BC90C8A7DBD4501A0406E5DE`（277 行 / 30,306 B，§11.1 补充）→ `12744DE698B6A08CB9CC3FF14887A3884841BE616E8B60BEDCC4FE7D6A159925`（279 行 / 31,992 B，base 34d2ad1 迁移）→ 本版（四元组字面值 + 构建不可复现，sha256/行数记于 `build/lane-85-a2/prereg-identity.tsv`，旧→新逐条留档）。

## 12. 合规夹具改造（2026-10-25 全量冻结令 + Lead 裁定；未开窗）

裁定：所有原生窗冻结至夹具合规门通过；本票原「AIActor.Spawn 直生成 Boss」的原生路径作废，GO-85-M 改判 **INVALID(fixture-noncompliant:direct-spawn)**，证据保留但不计产品 PASS/FAIL。合规路径唯一范例 = `tests/fixtures/boss-presentation-gorgun-room/`，门内驱动 = `tests/RealPlayBossRoomEntry.cs`。

### 12.1 路线与房间名证据（不许猜）

- **房名 `BashelliskRoom01`**：`docs/current/enemy-presentation-discovery-20261016-matrix.json:1`（单行 JSON）中 Bashellisk 记录（`AIActor` `EnemyGuid` componentRef = `da797878d215453abba824ff902e21b4`、`prefab=Assets/Data/Enemies/Bosses/Bashellisk.prefab`、`registryIndex=131`）的 `placements[0]`：`{"class":"PrototypeDungeonRoom","name":"BashelliskRoom01","asset":"CAB-c08bb01b886a371577487435434d15c0","pathId":"-4511638257533273086","field":"$.placedObjects[0].enemyBehaviourGuid","conditions":{"category":3,...}}`。
- 该字段确为 Boss 放置点：`decompiled/PrototypeDungeonRoom.cs:79` `public List<PrototypePlacedObjectData> placedObjects;`；`decompiled/RoomHandler.cs:2419-2449` 用 `prototypePlacedObjectData.enemyBehaviourGuid` 生成 AIActor ⇒ 该房型原型放置的就是本 Boss。
- 该房是 BOSS 房：`decompiled/PrototypeDungeonRoom.cs:10-21` `enum RoomCategory { CONNECTOR, HUB, NORMAL, BOSS, REWARD, SPECIAL, SECRET, ENTRANCE, EXIT }` ⇒ `category:3` = **BOSS**。
- **楼层 2**：票面路线「普通二层」`docs/current/boss-presentation-discovery-20261016.md:587`；matrix 同条 `reachabilityUnconfirmed:true` ⇒ 静态探索未确认可达性，楼层由窗口硬门决定：双端 `roomEntry.transport.floorAfter==2` 且 `room.roomName==BashelliskRoom01`，不满足即 `INVALID(route)`（→ `NEEDS_NATIVE/UNCOVERED(route:*)`），不得改判、不得放宽。

### 12.2 落地物（`tests/fixtures/boss-presentation-ammoconda-room/`，tests-only）

| 文件 | 作用 |
| --- | --- |
| `fixture.json` | testId `boss-presentation-ammoconda-room` / issue 85 / bossType `Bashellisk` / bossGuid `da797878…` / targetFloor 2 / expectedRoom `BashelliskRoom01` / observationSeconds 240 / mode `native-elevator-direct-boss-room` / **`driverFiles[]`（仅本夹具驱动+wrapper，显式排除旧 direct-spawn 驱动）** |
| `run.ps1` | 模板 wrapper：强制 native-elevator mode、`-BossRoomEntry <testId>`、`-BossRoomMode native`、`-BossPresentationFixtureSource <observer>`、preview 边界串；并**从 `-ProductPath` 现算 SHA256 注入 `ETGM_CANDIDATE_SHA/ ETGM_CANDIDATE_PATH`**（修 D2 身份缺陷） |
| `RealPlayBossPresentationBashellisk.cs` | 只读观察器：P0-1 身份（插件程序集 SHA256 现算 + env 覆盖）、host `BashelliskHeadController.Body` 逐节 sprite/pos/clip/broken、`AvailablePickups`/`IsMidPickup` 吞食边沿、`BashelliskDeathController` 死亡序列；client `replicaBodyFrames`（0xAC 帧/部件/颜色/位置）、`bashelliskDeathStreams`（0xB9 closed/terminal/view）；N1–N5 汇总，默认 `INCOMPLETE(...)`，不得自动 PASS |
| `static-gate.ps1` | 一次性静态门：只扫 `driverFiles`，出现 `AIActor.Spawn|WarpToPoint|Teleport` 即 FAIL；并校验 testId/目录、mode、floor 绑定、preview 边界串、身份修复存在 |
| `issue-registration.md` / `README.md` | 模板生成登记与说明 |

### 12.3 原生路径改造

- 原生窗路径改为：`run.ps1` → `tests/run_real_play_probe.ps1 -BossRoomEntry boss-presentation-ammoconda-room -BossRoomMode native` → `RealPlayBossRoomEntry`（电梯直达 2 层 → 双端集合 → 真实 Boss 门 → 原生战斗）→ 本夹具观察器（经 `-BossPresentationFixtureSource` 编译为 `RealPlayNamedBossFixture.cs`）。**不 Spawn Boss、不 WarpToPoint 进房、不清普通房、不跑 RunFloorProgression。**
- 旧 `tests/RealPlayBossPresentationAmmocondaCase.cs`（`AIActor.Spawn`，:361）**退役为单元/离线证据**，不进 `driverFiles`、不进任何原生窗编译路径；其 `ETGM_CANDIDATE_*`/窗口 token 逻辑不再承判。

### 12.4 判据是否变化：**零变化**（阈值/两轴/UNCOVERED 全保留）

- 两轴仍是「节段/入场（normal）」+「吞食强化（fed）」+「逐节死亡终态」；阈值沿用 §4（位置 1.0 / 颜色 8 / 匹配率 0.99 / 时间 0.06 / warmup 1.0 s）；UNCOVERED 12 条不删不缩。
- 仅**判定载体**换成合规 harness 的回执：`A|B/projectile-instance.json` 的 `roomEntry`（transport/room/gather/intro/kill/fourLines）+ `observation.N1..N5` + `BASHELLISK-*` 日志行；`tests/analyze_ammoconda_receipts.py` 与旧 `ammoconda-*.json/plan.tsv` 载体随旧驱动一并退役（阈值常量先迁入 §4 表再删）。
- 旧窗 `build/lane-85-a2/native-85-motion-20261025-023852` 记 `INVALID(fixture-noncompliant:direct-spawn)`（Lead 裁定），其中暴露的 D1（`get_Instance` 只查属性而产品是 `public static` 字段 `src/EtgMultiplayerMod.cs:916`）/D2（runner 从不设置 `ETGM_CANDIDATE_SHA` ⇒ `product=-`、`run-nohash`）已在新路径消除：D1 = 换用 `Field<T>`（`tests/RealPlayProbe.cs:388` 字段读取）+ 门内驱动；D2 = wrapper 现算注入。

### 12.5 M2 前置（冻结解除后按序）

① 本夹具 + PREREG §12 经 sisyphus 批准 → ② minos 签章（tests-only）→ ③ sisyphus ff 主线 → ④ 主线 compile-only（G1）→ ⑤ 发 GO-85-M2（新候选 sha 必须由主线重建后重新登记进 §8.1/§8.2）→ ⑥ 开窗。窗口内硬门：BEGIN 行 `product=<sha8>(...)`、双端 `roomEntry` 四线一致、`normalRoomsCleared=0`、`pinUsed=false`、`forbidden=none`；任一不满足即 INVALID，不判产品。
### 12.6 口径与门读数（2026-10-25，sisyphus 裁定后补齐）

- **收据目录口径（Lead/ sisyphus 裁定）**：冻结令 g 条本意 = 双端收据都在同一个 `<run>` 根下、可被 direct-first 发现，**不要求同一子目录**；保持 `<run>/<role>/projectile-instance.json`，由 wrapper/analyzer 做 direct-first 发现（`root/<role>` 优先、回退 `root/native/<role>`）+ layout preflight，证据里写 `layout=<run>/<role>`。**不改共享驱动。**
- **runner 统一注入 `ETGM_CANDIDATE_SHA`：暂不批**（归 #86 infra 提交统一做）；本票保留 wrapper-local 现算 + 观察器 env 优先 + 程序集 SHA256 兜底。
- **基线红（不是本票引入）**：`tests/test_boss_presentation_fixture.ps1 -Root <gate worktree @de8a41c>` → 27 项 **FAIL 2**：`unchanged-attack:BossFixtureKillBoss`、`unchanged-attack:BossFixtureObserveClientFight`（比较 `tests/RealPlayBossPresentationGorgun.cs` 与共享 harness `RealPlayBossPresentationFixture.cs`）。主线段 detached 快照与 worktree 结果一致 ⇒ **基线红**，记入 PREREG、不作本票证据、不据此改判；待 #84/#91 处置。
- **G1' 合并前编译门（新规则）读数**：detached worktree `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-85-gate`（`git worktree add --detach … de8a41c`；用完删除），执行 `build_and_run.ps1 -BuildOnly`：`BUILD_EXIT=0`、`BUILD-OK NOT-DEPLOYED`、`error CS=0`（仅既有 CS0649 警告）、`src` 346 个 `.cs`、产物 `build/EtgMultiplayerMod.dll` sha256 `F37F93A738261069D3840033F2E1CE22DFA808138B962CD3D93239F3C309BE1C` / 4,412,416 B。**这是第 4 次构建事实（不可复现）**，只作「基线可编译」门读数，不与窗口候选身份（§8.1 `8c0b1c00…` 或 M2 新候选）混用。
- **epoch**：4（base `de8a41c`）。
## 13. driver 离线编译门（2026-10-25，GO-85-M2 窗未开后补）

### 13.1 事件（诚实记录，不美化）

- **GO-85-M2 实际未开窗**：执行人 prometheus 在 runner 的编译步骤失败，游戏从未启动、存档 6/6 unchanged。
- 两处 C# 错误都在本票观察器 `tests/fixtures/boss-presentation-ammoconda-room/RealPlayBossPresentationBashellisk.cs`：① `CS1061`：`Dungeonator.CellArea` 不含 `name`（我写了 `room.area.name`）；② `CS0266`：`tk2dBaseSprite` 不能隐式转 `tk2dSprite`（`segment.sprite` 是基类）。
- **根因（流程缺口，本 lane 责任）**：观察器从未被真正编译过 —— 原 `static-gate.ps1` 只做文本扫描、G1' 只编产品 `src`，错误直到开窗才暴露。
- 处置标记：本窗记 `INVALID(fixture:driver-compile)`，不计产品 PASS/FAIL；prometheus 侧无责。

### 13.2 修复

- 房名改回真实成员：`room.GetRoomName()`（`decompiled/Dungeonator/RoomHandler.cs:774` `public string GetRoomName()`）；`room.area` 是 `CellArea`，只用于 `basePosition`。
- sprite 统一用基类 `tk2dBaseSprite`（`spriteId`/`color`/`GetComponent` 都在基类上），客户端部件用 `as tk2dBaseSprite` 并判空。

### 13.3 新硬门（离线、可重复、无需游戏）

- 新增 `tests/fixtures/boss-presentation-ammoconda-room/compile-gate.ps1`：用**与 runner 同一编译器与同款引用集**（`csc.exe -noconfig -nostdlib+ -codepage:65001 -langversion:5 -target:library`；18 个引用 = `EtG_Data/Managed` 16 项 + `BepInEx.dll` + `0Harmony.dll`）编译**观察器副本**（`RealPlayNamedBossFixture.cs`）+ `compile-gate-harness-api.cs.txt`（只镜像观察器消费的 harness API：`Field<T>`、`BossFixtureMemberValue`、`BossFixtureLogBoth`、`BossFixtureFindBoss`、`BossFixtureFindReplicaBoss`、`BossFixtureBarVisible`、`BossFixtureIntro*`、`BossFixtureClient*`、`RegisterBossPresentationFixture` 与两个 identity/observation 类）；`error CS == 0` 且退出码 0 才 `PASS`。
- `static-gate.ps1` 现在每次调用编译门（检查项 `driver-compiles-offline`），并加**两层**漂移检查：① 10 条关键项 `harness-api:*`（手工清单）；② **从 stub 文件全量自动派生的 16 条** `harness-api-derived:*`（正则取 stub 里所有 `BossFixture*`、两个 identity/observation 类名、`RegisterBossPresentationFixture`、`Field`），逐个要求仍出现在真实 `tests/RealPlayBossPresentationFixture.cs` / `tests/RealPlayProbe.cs`。派生式清单保证以后 stub 新增成员不会漏检、任一侧改名立刻 FAIL。
- **新规则**：任何夹具 driver 未过编译门 ⇒ 不得申请原生窗；窗内 evidence 必须附 `compile-gate.json`。

### 13.4 本地读数（2026-10-25T03:10:33+08:00）

- `compile-gate.ps1` 跑过两次，**随窗提交的是第二次**：
  - 随窗（本次采用）：`build/lane-85-a2/offline-gates/compile-gate-m3-final/compile-gate.json` → `status=PASS`、`exitCode=0`、`errorCS=0`、产物 `fixture-observer-gate.dll` 18,944 B / sha256 `114669C4B7AB4CD4…`、`builtAt=2026-10-25T03:11:13+08:00`、18 引用。
  - 首次（已被后者取代，仅留历史）：`build/lane-85-a2/offline-gates/compile-gate-m3/compile-gate.json` → 同参数、dll 18,944 B / sha256 `D39AD315E4F9ECD2…`、`builtAt=2026-10-25T03:10:33+08:00`。
- `static-gate.ps1`：**44/44 PASS**（17 项原始检查 + `driver-compiles-offline` + 10 条关键 `harness-api:*` + 16 条自动派生 `harness-api-derived:*`；2026-10-25 扩门后读数）。
- 判据、阈值、两轴、UNCOVERED 清单：**零变化**。
### 13.5 复核后补正（2026-10-25，minos 退回点）

- 退回点 1（门太窄）：`$required` 只有 10 条手写名字，而 stub 有 16 个 harness 名（漏 `BossFixtureSamplePhase`、`BossFixtureIntroStartFrame`、`BossFixtureIntroEndFrame`、`BossFixtureClientIntroSprites` 及 identity/observation 字段）。已改为**从 stub 文本自动派生全量名字**（正则取 `BossFixture*` / 两个类名 / `RegisterBossPresentationFixture` / `Field`）叠加原 10 条关键项，任一侧改名即 FAIL；检查数 28 → **44**。
- 退回点 2（读数与留档不一致）：§13.4 已改为并列写两次运行，并指明**随窗采用** `compile-gate-m3-final/compile-gate.json`（dll 18,944 B / `114669C4B7AB4CD4…` / 03:11:13），首次 `compile-gate-m3/`（`D39AD315…` / 03:10:33）仅作历史。
- 记录项 a：反编译路径更正为 `decompiled/Dungeonator/RoomHandler.cs:774`。
- 未改：driver 逻辑、§12 判据/阈值/两轴/UNCOVERED、`fixture.json` 的 a–g 字段。
### 13.5 v2.4 离线门读数（2026-10-25；`docs/current/boss-asset-table-20261025.md` epoch 24 基线）

| 门 | 命令 | 读数 |
| --- | --- | --- |
| 观察器编译门 | `pwsh -NoProfile -File tests/fixtures/boss-presentation-ammoconda-room/compile-gate.ps1 -Out <dir>` | `status=PASS` / `exitCode=0` / `errorCS=0` / `fixture-observer-gate.dll` **23,552 B** / sha256 `2E493D9AED495C22…`（#86 批 1 rebase 后重跑） |
| 观察器离线自证 | `pwsh -NoProfile -File tests/fixtures/boss-presentation-ammoconda-room/selfcheck.ps1 -Out <dir>` | `status=PASS`；正向 `OBSERVATION-GATE-CHECKS checked=7 failed=[]` + `SELFCHECK-PASS`；**4 条负控**（`--omit-pickups`/`--omit-segments`/`--omit-streams`/`--omit-fixture-health`）全部 `SELFCHECK-NEG-PASS`（缺输入 ⇒ 显式 `MISSING(...)`，非静默 0） |
| 静态门（含自证） | `pwsh -NoProfile -File tests/fixtures/boss-presentation-ammoconda-room/static-gate.ps1` | `status=PASS` / **46/46**（#86 批 1 后 stub 多一条 `BossFixtureProvideFixtureHealth` ⇒ `harness-api-derived:*` 增 1） |
| 路线计划门 | `pwsh -NoProfile -File tests/test_boss_route_plan.ps1` | `SUMMARY pass=19 fail=0` |
| 五夹具编译门（G1'） | `pwsh -NoProfile -File tests/test_boss_presentation_fixture.ps1 -Root .` | 见 §13.6 读数 |
| 产品编译（只编译不部署） | `<clean worktree @ main bd075dc>/build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED` / exit 0 / `build/EtgMultiplayerMod.dll` **4,468,736 B** / sha256 `a904c7a659c0dfd8…`（main 源，无本 lane src 改动） |

**自证口径**：`selfcheck.ps1` 按 `// >>> selfcheck-state` 标记从观察器**原样抽取**无 Unity 依赖的状态机（不是副本），编译成独立 exe 后喂合成帧序列：入场（seen/start/end/phases/sprites）→ 战斗（段 3→5、吞食 0→1→0、hp 100→0）→ 死亡（段 5→0）→ 客机（frames/parts、死亡流/terminal、退役）→ 退役；断言五组字段均产出真实数值 + `notes` 内含 `stageSeconds={fight,death,retire}` 与 `fixtureHealth=100.0`。

**资产表对齐**：`docs/current/boss-asset-table-20261025.md` 第 56 行 #85 = floor **2** / tileset **GUNGEON** / guid `da797878d215453abba824ff902e21b4` / 房名 `BashelliskRoom01`（表内标注 unverified）。本票 **M3b 原生窗已实测** `room=BashelliskRoom01`、`placed=1`、`guid=e4786a6e…`（放置实例 guid，非 boss guid）⇒ 房名一项可据此由表内 unverified 升级为「窗口确认」；guid/层沿用表中值，不从旧会话猜。
## 14. 载体映射（等价复现类；PREREG v2，2026-10-25）

裁定来源：sisyphus 2026-10-25 复核（14 条中 12 条直接批准 + M4 改差值式 + M6 补逐组配对 + M8/M3 限定），Lead 生效前复核批准原话要点：Z 段阈值原文完整、§12.4 行 317/318 原样、M4 差值式且留 v1 误植修正记录、M6 有 `∀(case,cycle): |A|=1 ∧ |B|=1` + `Σ×2==|receipts|` + `dungeonSha` 相等、M8/M3 限定在位、4 项 NOT-REPRODUCIBLE 与更弱类明确排除。
边界：**只用于复判已存在收据**（不重开窗）；**阈值一个不动**；未列入条款仍记 `INCOMPLETE(...)`，票保持 open。

| M1 | §4.1 行 95 N2 主机节段 | A 收据 `hostBodyFirst>=1` | `observation.N2` 的 `hostSegments first`（`BsHostSegmentsFirst`，首次采样时 `BashelliskHeadController.Body` 的节点数） | 同一观测对象（`Body` 链表节点数）、同一时点（首次采样）、同一比较（`>=1`）；只是字段名从旧驱动的 `hostBodyFirst` 换成新观察器汇总串的同义项 |
| M2 | §4.2 行 109 N3 主机吞食链（3 项） | `hostPickupPeak>=1` 且 `hostGrowDelta>=1` 且 `hostBiteOpenSeen=true` | `observation.N3`：`pickupMax`（`head.AvailablePickups.Count` 全程峰值）、`grows`（`Grow()` 事件计数，段数上升 +1/次）、`feedCompleted`（`head.IsMidPickup` 1→0 的完成边沿） | 三项一一对应同一引擎状态源：`AvailablePickups.Count` 峰值 ↔ `hostPickupPeak`；`Grow()` 次数 ↔ `hostGrowDelta`；`IsMidPickup` 完成边沿 ↔ `hostBiteOpenSeen`（旧驱动同名语义）。判据比较式（`>=1`/`true`）不变。**补充（minos 记录项 ③）：`feedCompleted` 只是 1→0 下降沿，可能对应「吃完」也可能对应「中断」；本项是**合取**（还需 `grows>=1` 且 `pickupMax>=1`），中断路径拿不到 `Grow()` 计数 ⇒ 判据不被放宽，无需额外收紧。** |
| M3 | §4.2 行 111 N3 服务端权威动作（**记录项，不判**） | 记录 `hostHealthAfterFeed/hostMaxHealth` | `observation.notes`：`hpFirst/hpLast/hpMax` | 同为「记录不设阈值」；血量三项仍是同一 `healthHaver` 读数，仅字段名/时点表述变化。**说明：本项为记录项、不设任何阈值（原文 §4.2 行 111「只记录不设阈值」），本映射保留该性质，故不参与任何 PASS/FAIL 判定。** |
| M4 | §4.1 行 98 N4 主机终态 | `hostSegmentTotal>=1` 且 `hostSegmentGone>=1` 且 `hostActorGone=true` | `observation.N2.hostSegments max>=1`（= `hostSegmentTotal`，同一 `BashelliskHeadController.Body` 全程峰值）+ **`observation.N2.hostSegments max − observation.N4.deathSegmentsMin >= 1`**（= `hostSegmentGone`）+ `observation.N5.hostRetired=1`（`BossFixtureFindBoss` 返回 null = `hostActorGone`） | 三项同源：`SegmentTotal` ↔ `hostSegments max`；`SegmentGone`（**消失段数**）↔ **`hostSegments max − deathSegmentsMin`**；`ActorGone` ↔ `hostRetired`。**采样窗口（代码依据，2026-10-25 修正）**：`RealPlayBossPresentationBashellisk.cs:114-121` 在 `healthHaver.IsAlive==false` 首次观测时置 `BsHostDeathSeen`，段数统计在同一 `SampleBashelliskHost` 调用内进行（`:122-154`），即**采样起点 = 死亡边沿当帧**；`:177-183` 只在 `BsHostDeathSeen` 后累计。**修正：minos 指出「死亡后剩余段**峰值**」会退化为「死亡后第一次采样值」，若首采早于首段销毁则与 `hostSegments max` 相等、差值恒 0 ⇒ 系统性假阴性；现已新增 `BsHostDeathSegmentsMin`（`:58-61` 字段、`:179-184` 累计死亡边沿后的**最小**剩余段数、`N4` 与 `BASHELLISK-DEATH-HOST` 同时输出 `deathSegmentsMin`/`remainingSegmentsMin`），判据改用最小值得出「掉了几段」，比较式仍 `>=1` / `=true`，**阈值不动**。**v2.1 追加（minos 第二轮：新假阳性）**：`deathSegmentsMin` 的 `-1` 哨兵只在 `BsHostDeathSeen` 为真时赋值，若收据 `hostDeath=0`（未采到死亡边沿）却 `hostRetired=1`，则 `-1` 会算成 `max − (−1) = max + 1 >= 1` ⇒ **恒真**。故 M4 判据前必须加 **`deathSegmentsMin >= 0 ∧`**；当 `deathSegmentsMin == -1`（或 `hostDeath=0`）时判 **`INCOMPLETE(no-death-edge-observed)`**（新增 `INCOMPLETE` 码，**不是**改阈值、不是 FAIL）。 *（本条为 v2.1 版本；v2 的 `hostSegments max − deathSegments >= 1` 与 `hostSegments max − deathSegmentsMin >= 1`（无 `>=0` 前置）两种写法均已作废，复判不得使用。）* |
| M5 | §4.1 行 100 N5 主机 | `hostActorGone=true` | `observation.N5.hostRetired=1` | 同一判据（Boss 主机侧 AIActor 消失），仅字段名变化 |
| M6 | §4.1 行 102 跨端收据配对 + §3 布局断言 | 「每个 (case,cycle) 都有 A/B 两份」（`JudgeReceipts` ⇒ `PASS(receipts=N)`，§3 布局断言 `PASS(keys=N)`） | **逐 (case,cycle) 配对计数断言（必须显式判定，不得只看总数）**：对收据集合按 `(case,cycle)` 分组，要求 **每一组恰好有 A 一份 + B 一份**，即 `∀(case,cycle): |A∩group|=1 ∧ |B∩group|=1`；并由 `Σ_pairs(case,cycle) × 2 == |receipts|` 交叉校验；再叠加 `A.roomEntry.room.dungeonSha == B.roomEntry.room.dungeonSha`（同一次生成）+ 证据行 `layout=<run>/<role>`（direct-first 发现）+ 布局读数（`windowCount=2 / overlap=false / allOnScreen=true / sideBySide=true`） | 旧判据实质是「**每个 (case,cycle) 都成对**且同一生成」，故新判据必须逐组配对计数（`∀ group: A=1 ∧ B=1`），而不是仅 `receipts.Count==2`；`Σ×2 == |receipts|` 消除漏组/多组，`dungeonSha` 相等保证同源（粒度不降，反增 sha 级证明） |
| M7 | §9-1 身份四元组 | 候选 sha 与收据 `candidateSha256` 一致 | wrapper `productSha256` + 双端 `BASHELLISK-BEGIN product=<sha8>(<bytes>B)` | 同一事实（候选 DLL 的 sha256）在两个独立产出点校验；旧 `candidateSha256` 与新 `productSha256` 同源（均由 `-ProductPath` 现算，wrapper 修 D2 后注入） |
| M8 | §9-2 `result.json status=PASS` | 同 | runner `<run>/result.json.status` | 文件名与层级未变（runner 自身产物），判据字面不变。**限定：`result.json.status` 属 harness 握手字段（Lead 裁定握手字段可引用），此处仅作「runner 正常收尾」判据，不作产品验收结论。** |
| M9 | §9-3 布局 preflight 双端 PASS | `ammoconda-layout-preflight-A/B.tsv` = `PASS(keys=N receipts=2N)` + 两端 `LAYOUT-PREFLIGHT PASS` 日志 | runner `ProbeWindowLayout` 读数（`window-layout-preflight.json` + `window-layout-summary.json` + 日志行）+ 双端 `window-layout.json`（M3 attempt 1 被误删，M3b 保留） | 同一目的（双窗并排、无重叠、全在屏内、可截图）；新载体把「keys=N receipts=2N」换成等价的窗口几何断言（`overlap=false`、`allOnScreen=true`、`windowCount=2`），判据意图不变 |
| M10 | §9-6 收据齐 | 旧 `ammoconda-plan.tsv` / `-ready.ok` / `-A.json` / `-B.json` / `-frames.tsv` / `-facts.tsv` | 双端 `projectile-instance.json`（direct-first）+ `roomEntry`（transport/room/gather/intro/kill/fourLines）+ `observation` + `BASHELLISK-*` 行 + runner `result.json`/`formal-files-before|after.json`/`process-finalization.json`/`save-before.json` | 「成对且可判」这一实质不变；文件集合按 §12.4 换代为合规 harness 的输出集合，不减少任一端证据 |
| M11 | §9-8 存档补偿 | `Slot*` 窗前后一致 | 本 lane `save-fingerprint-<ts>-prewindow.tsv` / 窗后 tsv + runner `save-before.json` + `save-backup/` | 同一事实（存档集合逐文件 sha256 一致），载体从旧 tsv 换成同名同格式 tsv（本 lane 继续用 `Get-FileHash`） |
| M12 | §9-9 正式插件未改 | `result.json.installedHash` == 窗口前插件 sha256，`formal-files-after` == before | 同（判据不变；`installedHash` 与窗前后插件文件逐文件比对、`formal-files-before/after.json` 逐文件比对） | 判据字面不变。**注意：`54EB31AA…` / 4,356,608 B 是「本 lane 上次窗口（GO-85-M3 attempt 1）实测的示例值」，不是期待值**；每个窗口都必须以开窗前现算的插件 sha256 为基线 |
| M13 | §9-10 无异常/无二次启动 | 两端 `player.log`/`realplay.log` 无未捕获异常；`process-finalization.json` 正常 | `<run>/<role>/player.log` 异常行扫描 + `<run>/process-finalization.json` + runner `result.json.launched` | 同一判据（无未捕获异常、单次启动），载体沿用 runner 原生产物 |
| M14 | §9-11 布局修复在 HEAD 祖先 | — | `git merge-base --is-ancestor e65b445 <HEAD>`、`bc11046 <HEAD>` | 纯 git 事实，与旧判据同义 |

### 14.1 使用约束

1. 仅用于复判**已存在收据**；不重开窗、不复用旧窗结论。
2. 不新增阈值、不改阈值；所有比较式沿用 §4 原文（`>=1`、`=true`、`=0` 等）。
3. **未列入本表、且已退役载体而无新观测的 4 项**，本表**不得**替代，一律记 `INCOMPLETE(...)`（minos 记录项 ① 要求点名）：
   - (a) **速率类 6 项**：`samples>=5`、`countRate>=0.99`、`posP95<=1.0`、`spriteRate>=0.99`、`flipRate>=0.99`、`colorRate>=0.99`（§4.1 行 94/96，原载体 `frames.tsv` + `analyze_ammoconda_receipts.py`）⇒ `INCOMPLETE(carrier-retired:rate-metrics)`；
   - (b) **`clientDeathPartPeak`**（§4.1 行 99，死亡瞬间部件峰值；新载体只有全程 `clientPartsMax`）⇒ `INCOMPLETE(carrier-retired:client-death-part-peak)`；
   - (c) **分析器 exit 0**（§5 行 145 / §9-5，`analyze_ammoconda_receipts.py` 已随 §12.4 退役）⇒ `INCOMPLETE(analyzer-retired)`；
   - (d) **`fixtureHealth` 三字段**（§1④ 行 55 / §9-7 行 258：`fixtureHealth=100`、`fixtureHealthRequested=false`、`fixtureHealthNoRefill=true`；合规路径 0 命中）⇒ `INCOMPLETE(fixture-health-not-in-carrier)`。
4. 「更弱类」候选（`introPhasePeak→clientPhases`、`clientPartFirst→parts>=1`、客机增长镜像、`clientResidue→clientRetired`）**不在本表**，需 Lead 逐条批准，未批准前一律 `INCOMPLETE`。

## 15. 修订记录（PREREG v2）

| 日期 | 版本 | 内容 | 载体/判据影响 |
| --- | --- | --- | --- |
| 2026-10-25 | v1 | §13 driver 离线编译门（csc 同 runner 参数 + harness API stub + 自动派生漂移检查 44/44） | 门增强，不改判据 |
| 2026-10-25 | v2 | 新增 §14 载体映射 14 条（等价复现类，M1–M14）；M6 采用逐 (case,cycle) 配对计数 + `Σ_pairs×2 == |receipts|`；M8 限定 `result.json.status` 仅判 runner 正常收尾；M3 保留记录项不设阈值。*M4 的 `deathSegments` 写法已被 v2.1 取代，复判不得使用。* | 判据、阈值、两轴、UNCOVERED 均**不变**；仅新增载体说明 |
| 2026-10-25 | v2.1 | minos 记录项落实：M4 改用 `deathSegmentsMin`（死亡边沿后**最小**剩余段数，新增 `BsHostDeathSegmentsMin`，见驱动 `:58-61/:179-184`）并写明采样窗口，且判据前置 `deathSegmentsMin >= 0`（`-1` ⇒ `INCOMPLETE(no-death-edge-observed)`）；M2 补「`feedCompleted` 下降沿 + 合取 `grows>=1` ⇒ 不放宽」；M12 标注 `54EB31AA…/4,356,608 B` 为上次窗口示例值；§14.1.3 点名 4 项 NOT-REPRODUCIBLE（速率类 6 项 / `clientDeathPartPeak` / 分析器 exit 0 / `fixtureHealth`） | 判据、阈值、两轴、UNCOVERED **仍不变**；仅驱动新增一个观测量与文档措辞 |
| 2026-10-25 | v2.2 | 依 Lead 裁定新增 §4.4「客机入场回放自证」：本票选 **A**（Ammoconda 走通用路径、通用路径仅 Gull 有素材 ⇒ 入场段不可判 PASS），并写死判定时强制记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`、不得以主机侧读数替代、改判需新修订+复签 | 判据、阈值、两轴、UNCOVERED 条数**不变**；仅把既有 UNCOVERED 的判定要求写实 |
| 2026-10-25 | v2.3 | 依 sisyphus 口径补充：§4.3 入场行改为「客机入场回放通道仅 Meduzi + GatlingGull 两条，Ammoconda 两者皆无」+ token 脚注（历史命名 `gull-only`，语义=无专属通道）；§4.4 补两通道实测与 `BashelliskIntroDoer`（游戏侧存在、产品侧无回放入口） | 判据、阈值、UNCOVERED 条数与 token 名**均不变** |
| 2026-10-25 | v2.4 | 真观察器落地：新增 §4.5 读数契约（`N1..N5`/`notes` 字段级定义、`unobserved(phase-absent:…)` 与 `MISSING(…)` 规则、禁止 `not-implemented`、每采样点回填、`stageSeconds={fight,death,retire}`、`fixtureHealth` 三字段、死亡链 60 s 有界超时 `INCOMPLETE(death-chain-timeout)`）；新增 §13.5 离线自证门（`selfcheck.ps1`，7 项断言 + 4 条负控，静态门 45/45） | 判据、阈值、两轴、UNCOVERED 条数**不变**；仅把观测量与门写实 |未定项（窗口前必须清）：① ~~布局修复合并提交 sha~~ = `9f6ab46`（已合入 main）；② ~~候选 sha256/字节数~~ = `ed7fb0ce…` / 4,412,416 B（G1 主线构建事实）；③ ~~minos 签章~~ = PASS 并已随 `9f6ab46` 入 main；④ GO 编号（等 sisyphus 发 GO-85-M / GO-85-P）；⑤ 两窗 `-OutputDirectory` 实际时间戳。
| 2026-10-25 | v2.5 | 依 Lead 收单政策新增 §16「收单形态自评」：三条件逐条对照、P0-1…P0-13 逐条状态表、当前形态 **`卡住了` `BLOCKED(#317:client-boss-intro-泛化未落地)`**、禁止项四条自检 | 判据/阈值/UNCOVERED 条数**不变**；仅收单形态与归属写实 |
| 2026-10-25 | v2.6 | 依 Lead 伞票 `#318` 裁定新增 §4.3.1 `UNCOVERED` 承接票映射：产品侧通道类 8 条 → `#318`、帧级采样 2 条 → `#316`、客机入场 1 条 → `#317`、route 能力 2 条 → `#86` 需求；取消「超出本票范围」写法 | 判据/阈值/UNCOVERED 条数**不变**；仅归属写实 |

## 16. 收单形态自评（Lead 政策 2026-10-25）

### 16.1 三条充分条件逐条对照

| 条件 | 本票现状（M3b 已收窗、M3c 未开） | 缺口 / 归属 |
| --- | --- | --- |
| 1) **P0/主判据全部有真实原生读数且 PASS**（不接受推算、不接受主机侧替代客机侧） | **未满足** | 路线类 P0-1…P0-6 已有 M3b 原生读数且 PASS（下表）；`N1..N5` 五组在 M3b 为默认值属**量具缺陷**（已于 `34d9ae5` 修，待 M3c 实测）；**客机入场回放**一条**结构不可达**（#317） |
| 2) 每条 `UNCOVERED(...)` 有明确归属 | **已满足（文档层）** | 12 条逐条落到 §4.3.1：产品侧通道类 8 条 → **`#318`**（音频/材质/吞食/ambient/死亡灯光/碎屑/血条），帧级采样类 2 条 → **`#316`**，客机入场 1 条 → **`#317`**，route 能力类 2 条（角色互换、性能轴）→ **`#86` 需求**；**不再使用「超出本票范围」替代归属** |
| 3) 每条 `INCOMPLETE(...)` 分类且不含「没实现却当没发生」 | **已满足（文档层）** | **载体退役**：速率类 6 项、分析器、`fixtureHealth` 旧口径（§14.1.3 逐条点名）；**相位未发生**：`unobserved(phase-absent:…)`；**量具缺陷**：M3b 的 `N1..N5` 默认值（已修）。`INCOMPLETE(no-death-edge-observed)`/`INCOMPLETE(death-chain-timeout)` 属**相位未发生/量具有界**，均在 §4.5 写死来源 |

### 16.2 P0/主判据逐条（M3b 实测 / M3c 待测）

| # | P0 判据 | M3b 原生读数 | 状态 |
| --- | --- | --- | --- |
| P0-1 | 候选身份（product / installed） | `productHash=1A02F823…`、`installedHash=54EB31AA… / 4,356,608 B`、saves 6/6 未变 | **PASS（原生）** |
| P0-2 | pin 三件套翻转 | `pinUsed=true`、`armWrites=498/1145`、`AuditFloor matched` | **PASS（原生）** |
| P0-3 | 房间身份 | `room=BashelliskRoom01`、`placed=1`、`bossGuid=da797878…` | **PASS（原生）** |
| P0-4 | 原生路线 | 电梯直达 2 层 → 集结 2/2 → 真门 → 战斗 | **PASS（原生）** |
| P0-5 | 击杀终态 | `healthZero=true`、`roomCleared=true` | **PASS（原生）** |
| P0-6 | 双端同副本 | `dungeonSha=014BA287` 双端相同、`normalRoomsCleared=0` | **PASS（原生）** |
| P0-7 | N1 入场（主机状态机 + **客机回放**） | 主机段 M3b 未读数（量具缺陷）；**客机回放结构不可达** | `PARTIAL` + `UNCOVERED(product-gap:client-boss-intro-gull-only)` ⇒ **不满足条件 1** |
| P0-8 | N2 身体节段（host/client） | M3b `N2` 为默认值（量具缺陷，`34d9ae5` 已修） | 待 M3c |
| P0-9 | N3 吞食（`hostPickupPeak`/`hostGrowDelta`/`hostBiteOpenSeen`） | 同上 | 待 M3c |
| P0-10 | N4 逐节死亡（含 `clientDeathPartPeak`） | 同上；`BASHELLISK-DEATH-*` M3b 为 0 行 | 待 M3c |
| P0-11 | N5 退役/残留 | 同上 | 待 M3c |
| P0-12 | 四行视觉闸（`room/gather/introCardBar`） | M3b `fourLines` 三项 true | **PASS（原生）** |
| P0-13 | 速率类 6 项（`samples/countRate/posP95/sprite|flip|colorRate`） | 无（`frames.tsv` 由分析器算，分析器为退役载体） | `INCOMPLETE(carrier-retired:rate-metrics)`，挂 `#316` |

### 16.3 收单形态结论（当前 = `卡住了`）

- **形态：`卡住了`**，码 `BLOCKED(#317:client-boss-intro-泛化未落地)`；票保持 **open**。承接票落地后形态不变：`#318` 只影响「通过关闭」的条件 2 归属，不解除 `#317` 对条件 1 的结构性阻塞。
- 理由：P0-7 的「客机入场回放」在**产品侧结构不可达**（实测仅 Meduzi + GatlingGull 两条客机入场通道，Ammoconda 皆无，§4.4）⇒ **只要 `#317` 未落地，条件 1 不可能满足**。
- 因此本票**不可能**以「通过关闭」收单；也**不**以「退回修正」收单（M3b 无产品失败读数，`INVALID(fixture:seed-baseline-diverged)` 是夹具/seed 基线问题，非产品缺陷）。
- 形态随读数变化：M3c 后若 `N1..N5` 全为真实读数且除入场面外全 PASS ⇒ 仍 `卡住了`（码不变）；若出现**产品失败读数**（如客机部件不跟随、死亡流缺失）⇒ 改 `退回修正`，码 `RETURN(product-failure:<clause>)`。

### 16.4 禁止项自检

1. **不把 UNCOVERED 当 PASS**：12 条 UNCOVERED 全部标「不可判 PASS」，入场面另加 §4.4 强制记录 + §4.5 分侧规则。
2. **不把 INCOMPLETE 当通过**：wrapper 的 `INCOMPLETE(native-presentation-not-implemented)` 只是机器标记；产品判定逐格走 §4.5。
3. **不用「次数够多」替代判据**：单候选单窗，不重复跑替代判据；分析器仅作复算。
4. **不用主机侧冒充客机侧**：§4.4 第 2 条写死；`N1..N5` 的 host/client 分侧独立统计，`N2/N4` 客机字段只取 `replicaBodyFrames` / `bashelliskDeathStreams`。
