# #87 夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾 —— 实现计划（lane 87-a1）

- 票：#87 [Boss表现] 夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾
- lane：hephaestus-87-a1 | attempt=a1 | worktree `<game>/etgm-87-a1` | 分支 `wt/87-a1` | baseCommit=**8d44586**（main 当时 HEAD；建 worktree 时 8d77a9a，重建到 8d44586）| src epoch=1
- 计划状态：**待 sisyphus 过格式门**（本文件即计划原件，SHA256/字节/行数见 PLAN-READY 汇报）
- 本轮纪律：**src 零改动**（本轮 src 冻结；发现的产品缺口只登记 file:line）、tests-only、不跑原生、不合并、不 push、不写票面、不碰 Gitea 凭据
- 共享三文件（tests/RealPlayProbe.cs、tests/run_real_play_probe.ps1、tests/RealPlayProjectileInstanceArena.cs）**未开 W-SHARED 窗口前只出 patch**，工作树还原；窗口队列 #87 排在 #86 之后

## 1. 定位第一判：有实现缺口（缺"可执行的 #87 表现观测入口"），tests-only 交付

票面三项关闭条件在当前 main 的**产品通道**与**测试入口**分别如下（逐项只读核对）：

| 票面关闭条件 | 产品通道（现状） | 现有测试入口 | 判定 |
|---|---|---|---|
| 铃铛替身：创建、被选中、销毁的完整身份接线（不得以"收到倒计时包"视为替身完整） | 铃铛 = `MineFlayerShellGameBehavior` 在 Gone 态用 `AIActor.Spawn(enemyGuid)` 生成的真实 AIActor（`decompiled/MineFlayerShellGameBehavior.cs:293-311`），随后 `m_myBell = BraveUtility.RandomElement(m_spawnedActors)`（:306），Reappear 时对齐并全体 1e10 击杀（:312-337）；跨端只走通用敌人通道 0x13 出生（`src/EtgMultiplayerMod.cs:2260-2346`、`src/EtgMultiplayerWorld.cs:777-818`）/0x10 姿态显隐/0x11 移除；**"被选中"没有专用线上字段** | **无**。#59 的 `tests/RealPlayMineFlayerInstance.cs` 只驱动 `MineFlayerMineSeeking1` 的地雷落地与复制体，源码内 bell/Bong/ShellGame/trail/bossChildren 命中 **0** | **入口缺口**（tests-only） |
| 倒计时必须跟随该次实际对象 | 倒计时 = 地雷 actor（guid `566ecca5…`，`MineFlayer_Claymore`）的直接子对象 "vfx ring"/`VFX_Enemy_Collection`（`src/EtgMultiplayerMineFlayerVisuals.cs:7-22`）；按 actor id 走 0xAD 子对象表，语义路径 `$etgm-mine-flayer/countdown/`（`src/EtgMultiplayerBossChildren.cs:59-71,192-196,252-253`），客机在 `TickBossChildren` 用 `actor.transform.position + offset` 跟随该 id 的复制体（:492-577，建 sprite :533-543，SetSprite :553-554，位置 :556-572） | 仅离线变异测试 `tests/MineFlayerCountdownTests.cs` + `tests/test_mine_flayer_countdown.ps1`（提取源方法 + 12 个变异负控，无原生、无跨端读数） | **入口缺口**（tests-only） |
| Mine Flayer 原生拖尾 | 原生 `CustomTrailRenderer` 条带按 0xBC 采样/回放；宿主侧仅当 owner actor guid=`8b0dd96e…`（`MineFlayer` 本体，`src/EtgMultiplayerMineFlayerTrailResources.cs:8`）且 bank 模板名 "bounce" 时采集（`src/EtgMultiplayerMineFlayerTrailCapture.cs:116-144`，gate :39-42）；客机 `TickMineFlayerTrailStreams` 建 `MineFlayerTrailVisual` 并绘制（`src/EtgMultiplayerMineFlayerTrailTransport.cs:60-153`） | 仅离线单测 `tests/MineFlayerTrail*.cs` + `tests/test_mine_flayer_trails.ps1`；无端到端（宿主采集→客机绘制）读数 | **入口缺口**（tests-only） |

结论：**实现缺口 = 当前 main 没有可在本机执行的 #87 专用表现观测入口**（旧入口属 #59 的范围；倒计时/拖尾只有离线单测）。产品通道本身存在，本轮 **src 一律不动**；发现的产品缺口按 §4 只登记。

### 与 #59 的边界（不重复判据）
- 就地雷"落地变敌人"本身（9/12 枚、14 单位圆、60 tick 直飞、`WaitThenChargeBehavior` 延迟、Claymore Death 击杀）：**属 #59，本票只把它当"取得真实地雷 actor"的前置**，只发 `preconditionMineActors` 收据行，不作产品判定、不计入结论组。

## 2. 交付物（write_files，全部 tests-only）

| 文件 | 作用 |
|---|---|
| `tests/RealPlayBossPresentationMineflayer.cs` | 驱动主体（partial RealPlayProbe）：三阶段一窗内串行——S1 shell game 两轮（自然 MaxGoneTime 轮 + 提前击杀被选中铃铛轮）、S2 真实 `MineFlayerMineSeeking1` 落地出的地雷 actor 倒计时跟随、S3 真实 `MineFlayerSoundWaves1` 的 "bounce" 弹拖尾；每阶段两端收据 + 逐帧采样表 |
| `tests/RealPlayBossPresentationMineflayerRules.cs` | 纯判据（Unity-free）+ `Main` 自检：铃铛 id 集合相等、位置容差、选中身份、倒计时按 actor id 绑定/不串线、拖尾 sequence→顶点数一致、退役判定；离线可编译运行 |
| `tests/projectile-instances/boss-presentation-mineflayer.json` | 入口记录（schema 1）：身份/绑定/argv 面/cases/产品缺口/收据布局/`fixture_health=100` |
| `tests/fixtures/boss-presentation/mineflayer/cases.json` | case 矩阵：S1a/S1b/S2/S3 的期望、来源行、UNCOVERED 清单 |
| `tests/fixtures/boss-presentation/mineflayer/receipt-schema.json` | 收据字段契约（分析器按它校验） |
| `tests/fixtures/boss-presentation/mineflayer/README.md` | 使用与边界 |
| `tests/analyze_mineflayer.py` | 离线复算 + `--selftest` golden 正负控：公共头、结论组重算、跨端不变式（铃铛 id 集合/选中锚点/倒计时绑定/拖尾 sequence 顶点数/退役） |
| `tests/test_boss_presentation_mineflayer_native.ps1` | 原生 wrapper（**申请新增路径**，见 §7）：`-ValidateOnly` / `-CompileOnly` / `-Repeats`；只调用既有 runner 与 analyzer，不启动游戏 |
| `docs/current/issue87-mineflayer-plan-20261024.md` | 本计划 |
| `docs/current/issue87-mineflayer-evidence-20261024.md` | 证据回执模板（初版 `native_status=not_run`） |

共享登记（**W-SHARED 窗口后单独提交**，本段提交不含；窗口未开时 patch 存 `build/lane-87-a1/registration.patch` 并还原工作树）：
- `tests/RealPlayProbe.cs` 3 处：诊断安装 1 行、逐帧 observer 1 行、check 组分派 1 行（与 #84 同形，见 `8d44586` 的 diff）
- `tests/RealPlayProjectileInstanceArena.cs` 2 处：const + Admission（Default 房间，与 boss-presentation 家族一致）
- `tests/run_real_play_probe.ps1` 6 处：观测白名单（:240）、arena 白名单（:253）、源清单 refs（:616）、csc 输入清单（:786）、argv 实例转发块、**参数转发 `-cin` 数组（:941）**——最后一处是 #84 被 minos 拒的教训：漏了它 `-etgm-projectile-observation` 不转发，Performance 收据会把 measurement 记成 Motion

## 3. 验收映射（票面 → 判据，全部为收据字段，分析器独立复算）

| 票面要求 | case | 判据字段 |
|---|---|---|
| 铃铛**创建** | S1a/S1b | 宿主：`bells.count == shellGame.enemiesToSpawn (>0)`、每只 guid==`shellGame.enemyGuid`（运行时发现的 prefab guid，不硬编码）、`myBellId` 属于该集合；客机：铃铛复制体 id 集合与宿主**完全相等**、guid 相等、出生位置差 ≤0.5、复现帧 ≤120 |
| 铃铛**被选中** | S1a/S1b | 宿主 `myBellId`（用 `enemyStates` 反查 wire id）与客机同一 id 存在且可见；S1b 提前击杀被选中铃铛后：宿主 `m_correctBellHit=true`、离开 Gone 的帧数 < 自然轮（MaxGoneTime 5s）；两端"本体重现位置"== 该铃铛位置 + (-6,-2) ≤0.05（`decompiled/MineFlayerShellGameBehavior.cs:316`）。**"选中"的显式线上身份不存在 → 单列 UNCOVERED(product-gap:mineflayer-bell-selection-no-channel)，判据只认可观测锚点** |
| 铃铛**销毁** | S1a/S1b | 宿主：全体铃铛以 `Bell Death`/1e10 死亡（Harmony 计数）、`OnCorpseVFX=None`、`EndContinuousUpdate` 后 `m_spawnedActors` 清空；客机：全部铃铛 id 在宿主移除后 ≤120 帧内从 `enemyStates` 消失、无可见残留 sprite、窗口结束时铃铛 id 一个不剩 |
| 倒计时**跟随该次实际对象** | S2 | 每只地雷 actor wire id：客机 `bossChildren[id]` 恰有 1 个 path=`$etgm-mine-flayer/countdown/` 的 part、sprite 非空、spriteId 与宿主同 id 帧桶一致、sprite 位置 == 该 id 地雷复制体位置 + 宿主偏移 ≤0.05；**两只以上地雷 → 每只各自一条、不串线**；地雷 actor 移除后该 part 随之退休/隐藏 |
| Mine Flayer **原生拖尾** | S3 | 宿主：owner guid=`8b0dd96e…`、模板 "bounce" 的捕获 ≥1 条，逐 (projectileId,sequence) 发布顶点数；客机：同 id 有 `View!=null` 的流，`Drawn` 序列 ⊆ 宿主发布集合且顶点数相等，ended 帧后流被 Dispose；**客机不得出现宿主从未采集的拖尾流** |
| 地雷转敌人（**不在本票**） | S2 前置 | 只发 `preconditionMineActors`（`mines>=1`、每只落地 actor 真实存在）；不作产品结论，不替代 #59 |
| Boss 入场 N1 / 灯光 / 音频 / VFX | — | UNCOVERED（见 §4） |

## 4. 产品缺口与 UNCOVERED（只登记 file:line，本轮不改）

| slug | 文件:行 | 现状 | 影响判据 |
|---|---|---|---|
| `product-gap:mineflayer-bell-selection-no-channel` | `decompiled/MineFlayerShellGameBehavior.cs:306`、`:312-325` | `m_myBell` 是主机本地 `RandomElement`，线头没有"哪只铃铛是真身"的字段；客机复制体不跑行为 | "被选中"只能按本体重现锚点间接判定；显式身份记 UNCOVERED |
| `product-gap:replica-frozen-behaviour`（通用） | `src/EtgMultiplayerMod.cs:2294-2309` | 客机敌人复制体把所有 MonoBehaviour 关掉（只留 sprite/animator），铃铛/本体的行为驱动表现不会跑 | 铃铛自身行为动画、脚本驱动的显隐只能靠 0x10 姿态帧；其余记 UNCOVERED(channel-absent) |
| `product-gap:client-boss-intro-gull-only` | `src/EtgMultiplayerBosses.cs:199-233`、`:588`、`:791` | 客机 Boss 入场 sprite/相位只对 Gatling Gull 放开 | 本票 N1 入场行记 UNCOVERED，不判 FAIL |
| `channel-absent:bells-vfx-audio` | — | 铃铛受击/死亡 VFX、铃铛音效没有专用通道（0xAD 只覆盖倒计时子对象，0xBF 只覆盖四处动画 callsite） | 记 UNCOVERED，不冒充通过 |

## 5. nativeWindowPlan（本轮 lane 不跑；由 prometheus 在窗口执行）

- **1 个 GO = 1 个窗口 = wrapper 一次调用**；窗口内一次进程启动串行跑完 S1a→S1b→S2→S3（每阶段 A 端布场 + 两端 Barrier + 两端收据），不重开进程、不裁剪样本。
- argv（Motion 轴，正确性）：
  `-ProductPath <candidate EtgMultiplayerMod.dll> -ProjectileInstance boss-presentation-mineflayer -ProjectileInstanceArena true -ProjectileObservation Motion -CameraView room -ProjectileSeconds 90 -ProjectileFrameRate 60 -RoleCount 2 -DifferentCharacters -ClockSource product -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 600 -OutputDirectory <build 新子目录>`
- 预计墙钟 **4–6 min**（S1a≈8s、S1b≈8s、S2≈15s、S3≈12s + 布场/屏障/收尾余量）。
- **性能轴不在票面关闭条件内**：本票只需求"表现/身份接线"正确性；若 sisyphus 追加性能轴，另开窗口并在此加 `-ProjectileObservation Performance`（不阻塞本票判定），未跑记 `UNCOVERED(performance-axis-not-required-by-ticket)`。
- INVALID 分类（记账不静默）：`INVALID(arena)` / `INVALID(prefab-unresolved)` / `INVALID(behavior-missing)` / `INVALID(shadow-missing)` / `INVALID(behavior-not-ready)` / `INVALID(player-down)` / `INVALID(barrier-timeout)` / `INVALID(window-empty)` / `INVALID(bell-not-spawned)` / `INVALID(trail-precondition)` / `INVALID(receipt-*)`。
- 逐帧采样：两端每帧记铃铛 id/位置/存活、选中锚点、倒计时 part 的 spriteId/位置/可见、拖尾流的 (id,sequence,count,drawn)；上限 20000 行，丢弃计数随收据发布。

## 6. 离线门（WINDOW-CLOSED 后执行；WINDOW-OPEN 期间一律不编译）

1. wrapper `-ValidateOnly`：实例记录/argv/barrier 静态守卫 + analyzer `--selftest` 正负控。
2. `tests/run_real_play_probe.ps1 -CompileOnly`：COMPILE-ONLY NOT-LAUNCHED，无 `error CS`。
3. `RealPlayBossPresentationMineflayerRules` csc 自检：基线 0 失败 + 逐条变异负控被对应断言拒绝。
4. analyzer `--selftest`：合成正控 PASS；篡改 id 集合/锚点/绑定/顶点数各一次 RED。
5. 负控（至少一次）：把 `fixture_health` 或 id 集合改坏，wrapper/analyzer 必须 RED。

## 7. 依赖自检与申请

- 依赖：仅仓库内既有 —— csc（.NET Framework 4 x64）、PowerShell 7、python3 标准库、既有 runner/夹具、游戏 Managed 程序集（`MineFlayerShellGameBehavior`/`MineFlayerSoundWaves1`/`MineFlayerMineSeeking1` 均 `public class`，可被 probe 直接引用；`Actor.Spawn`、`BulletScriptSource`/`BulletScriptSelector` 与 #59/#84 同源）。无新包、无联网。
- 血量口径：只走 `RequestFixtureHealth`（上限 100、掉血不补），结束时恢复；**不用** `SetHealthMaximum(1000)` / 逐帧回满 / `ETGM_FIXTURE_HEALTH` 选值；驱动力不关玩家伤害。
- **申请**：允许路径里没有 wrapper 的 glob（`tests_*.ps1`），请 sisyphus 批准新增单文件 `tests/test_boss_presentation_mineflayer_native.ps1`（只此一个，不加别的路径）。若不批，请指明替代落点。
- 共享登记按队列（#84 已合 → #83 → #82 → #80 → #85 → #86 → #87 → …）等 W-SHARED 窗口；未开窗前 patch 存自己 `build/lane-87-a1/`，工作树保持只有自有文件。

## 8. 风险（已按主路径判断，不追加无人要求的边界）

- 铃铛 prefab 的 `MaxGoneTime<=0` 或 `enemiesToSpawn<=0`：prefab 形态不符 → INVALID，不判产品失败（先读公有字段再布场）。
- `MineFlayerSoundWaves1.Reflect()` 在首次撞墙即 `TrailRendererController.Stop()`（`decompiled/MineFlayerSoundWaves1.cs:45-52`）→ 拖尾窗口只在首次反弹前；驱动在开阔方向开火并发布"开火后到首次反弹的帧数"，不足即 INVALID(trail-precondition)。
- 客机铃铛复制体是 dummy：本票不判其 AI 动画，只判 0x10/0x11/0xAD 实际通道给出的量。
- 若窗口内玩家倒地：该阶段 INVALID(player-down)，不重试、不刷样本。
