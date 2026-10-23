# #85 弹药巨蛇 Ammoconda/Bashellisk 表现 —— 实现计划与缺口台账（2026-10-24）

- lane：hephaestus-85-a1 | attempt=a1 | src epoch=1（epoch_ack=1）
- worktree：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-85-a1`（branch `wt/85-a1`，起点 e4d9dab）
- baseCommit：交付时 main（sisyphus 报当前 9545556a、即将 06711b9，最终值以合并通知为准；交付前 rebase 到最终 main 并重报六项）
- 票面：docs/current/boss-presentation-discovery-20261016.md:585-641 两个 test id
  `boss-presentation/ammoconda-normal`、`boss-presentation/ammoconda-fed`（均为 planned_not_implemented）；关闭条件按该文档「独立验收」：
  独立原生双端观察 + 实际负载性能，源码/编译/离线替身/启动都不够。
- 本 lane 不跑原生（原生只有 prometheus）、不写票面、不碰 src、不提交 main。

## 1. 定位第一判（结论：有实现缺口，且是 tests-only 入口缺口）

**结论**：当前 main 相对 #85 关闭条件缺的是「可在当前 main 执行的 Ammoconda 表现观测入口」，不是 src 通道缺失。
本轮按 #77/#78/#79 同一模式补 tests-only 入口；**src 一律不改**，票内 src 缺口只登记 product-gap（第 5 节）。

事实依据（只读核对）：

| 事实 | 证据 |
|---|---|
| main 只有 old-king/twins 两条 boss-presentation 入口接线，没有 ammoconda | `tests/RealPlayProbe.cs:507-510,1828,1846`；`tests/RealPlayProjectileInstanceArena.cs:139-142,571-573`；`tests/run_real_play_probe.ps1:948-960` |
| 同批 #77/#78/#79 的入口都是驱动 + 实例记录 + fixture + 分析器 + 共享登记（W-SHARED） | `tests/RealPlayBossPresentationTwinsCase.cs`、`tests/RealPlayBossPresentationOldKing.cs`、`docs/current/issue77-boss-presentation-plan-20261024.md` |
| 身体节段通道 0xAC 存在：主机每 0.05s 广播 Bashellisk Body（prefab 下标/spriteId/offset/角/缩放/z/颜色/flip/可见），客机重建 sprite + 命中盒 | src/EtgMultiplayerReplicaParts.cs:35-40(`ScheduleReplicaBodyParts` 只认 `BashelliskHeadController`)、:95-160(`BroadcastBossParts`)、:162-318(`TickReplicaBodyParts`)；src/EtgMultiplayerBosses.cs:411（0.05s 定时）；src/EtgMultiplayerMod.cs:2563、3898、3988（客机调度/驱动） |
| 逐节死亡通道 0xB9 存在：主机在原生 `BashelliskDeathController.OnDeathCR` 迭代器上捕获节段/头 VFX 池、材质、粒子，客机按 Paced 部件重建 | src/EtgMultiplayerBashelliskDeathCapture.cs:49-155（Harmony 装点）；src/EtgMultiplayerBashelliskDeathVisual.cs:135-267（客机对象名 `EtgmBashelliskDeath_<enemy>_<id>`、粒子 `EtgmBashelliskDeathFx_...`） |
| 原生入口与触发点已核读（不造演出） | decompiled/BashelliskHeadController.cs:54-431（Start/Grow/PickupCR/SpawnBodyPickup/OnPostRigidbodyMovement）、BashelliskDeathController.cs:25-80（逐节延迟爆破 0.3s×0.9 衰减）、BashelliskSeekTargetBehavior.cs:105-189（只有 `SeekPickup` 态置 `CanPickup=true`）、BashelliskIntroDoer.cs:36-93（入场：锁朝向 + 圆轨迹 + `Play_BOSS_bashellisk_move_02`） |
| 敌人生成/退休是通用通道，喂食目标（`BashelliskBodyPickupController`）按普通敌人身份走 0x13/0x10/0x11 | src/EtgMultiplayerMod.cs:2320-2345（OnEnemyEnabled 登记）、:2384-2520（HandleEnemySpawn 建副本并只保留 sprite/粒子/灯光） |

结论细化：
1. **normal（普通节段形态）**：0xAC 节段 + 0xB9 逐节死亡 + 0x10 姿态都在，缺的是把「主机原生触发 → 网络生产 → 客机接收 → 客机实际呈现 → 终止」逐格写成可复算收据的驱动。
2. **fed（吞食强化）**：原生链是 `Update` 血量 <80% ⇒ `SpawnBodyPickup()` ⇒ `BashelliskSeekTargetBehavior` 进 `SeekPickup` ⇒ `CanPickup=true` ⇒ 头命中 ⇒ `PickupCR`（heal 1×目标当前血 + `Grow()` + `ApplyEffect(buffEffect)` + 销毁 pickup）。产品侧**没有** PickupCR/buffEffect 的专属通道，身体增长只能经 0xAC 间接体现（`head.Body` 变长 ⇒ 广播条数变多），见第 5 节 product-gap。驱动按「能观测到就断言、观测不到就只登记」处理。

## 2. 允许路径 / write_files / watch_files

允许路径（sisyphus 已裁定）：
- `tests/RealPlayBossPresentationAmmoconda*.cs`
- `tests/fixtures/boss-presentation/ammoconda/**`
- `tests/analyze_ammoconda*.py`
- `tests/projectile-instances/boss-presentation-ammoconda.json`
- `docs/current/issue85-*`
- （共享三文件 `tests/RealPlayProbe.cs` / `tests/run_real_play_probe.ps1` / `tests/RealPlayProjectileInstanceArena.cs` 走 W-SHARED-8 队列，**提交不含**）

write_files（自有新文件，全部新增，不改他人文件）：

| 文件 | 作用 |
|---|---|
| tests/RealPlayBossPresentationAmmocondaCase.cs | 驱动：自包含静态类，phaseloop 跑 n1/n2/n3/n4/n5 × repeats；A 侧发现 prefab 并写 plan.tsv，B 侧读 plan；两端 plan/ready/kill 屏障；逐 (case,repeat,role) 收据 JSON；每帧采样 `-etgm-boss-presentation-cases/-repeats` 与 `-etgm-projectile-seconds` |
| tests/RealPlayBossPresentationAmmocondaChecks.cs | 判据与单元格定义（与 analyzer 共用同一张表）：cells[] 的 expected 生成、verdict 归并、ALL-OF 收据门（全部 PASS 才算通过） |
| tests/analyze_ammoconda_receipts.py | 离线复算器：`--self-test`（内存合成正控 + 4 类负控：windowFrames=0、feed 段数不减、death part 缺失、fixtureHealth≠100）；`--offline`（实例记录/fixture 契约）；`--root <dir> --write`（原生后独立复算，输出 tsv） |
| tests/fixtures/boss-presentation/ammoconda/catalog.json | 条目、两个 test id、case 与矩阵格映射、UNCOVERED 清单、argv 面 |
| tests/fixtures/boss-presentation/ammoconda/ammoconda-normal.json | normal 的 case 矩阵：N1-N5 逐格 expected/reason/来源行 |
| tests/fixtures/boss-presentation/ammoconda/ammoconda-fed.json | fed 的 case 矩阵：N3 吞食链（spawn→seek→bite→grow）逐判据 |
| tests/projectile-instances/boss-presentation-ammoconda.json | 实例记录（schema 1、issue_id=85、native_entry.admitted=true、cases、uncovered、closure_requires） |
| docs/current/issue85-boss-presentation-plan-20261024.md | 本计划 |
| docs/current/issue85-boss-presentation-evidence-20261024.md | 证据回执模板：argv 全量、离线门、native_status=not_run、UNCOVERED 与清理 |

本地不提交：`build/lane-85-a1/w-shared-8.patch`（共享登记 patch，约 14 行/3 文件）+ `build/lane-85-a1/` 下的编译日志；自测后工作树带回并 checkout 还原。

watch_files（只读，不提交）：tests/RealPlayProbe.cs、tests/run_real_play_probe.ps1、tests/RealPlayProjectileInstanceArena.cs（W-SHARED）；参考实现 tests/RealPlayBossPresentationTwinsCase.cs、tests/RealPlayBossPresentationTwinsChecks.cs、tests/analyze_twins_receipts.py、tests/RealPlayBossPresentationOldKing.cs；产品只读 src/EtgMultiplayerReplicaParts.cs、src/EtgMultiplayerBosses.cs、src/EtgMultiplayerMod.cs、src/EtgMultiplayerBashelliskDeath*.cs；反编译 decompiled/Bashellisk*.cs。

## 3. W-SHARED-8 共享登记（本地 patch，排队第 8）

| 文件 | 位置 | 改动 |
|---|---|---|
| tests/RealPlayProbe.cs | :510 后 | `if (RealPlayBossPresentationAmmocondaCase.Mode) RealPlayBossPresentationAmmocondaCase.Step();` |
| tests/RealPlayProbe.cs | :1846 前 | `else if (RealPlayBossPresentationAmmocondaCase.Mode) yield return RealPlayBossPresentationAmmocondaCase.RunChecks(output, role);` |
| tests/RealPlayProjectileInstanceArena.cs | :142 后 / :573 后 | `BossPresentationAmmocondaInstanceId = "boss-presentation-ammoconda"` + `new Admission(..., Default)` |
| tests/run_real_play_probe.ps1 | 源列表 :631 / :783 | 增加 Case + Checks 两个文件名 |
| tests/run_real_play_probe.ps1 | argv :959 块 | `$ProjectileInstance -ceq 'boss-presentation-ammoconda'` 时转发 cases/repeats/boss=ammoconda |
| tests/run_real_play_probe.ps1 | 准入表 :240 / :253 / :264 | 增加 `'boss-presentation-ammoconda'`（Motion 观测 + fixture arena） |

风险：与 #79/#80/#82/#84 的同段冲突；rebase 后按 sisyphus 口径重报六项。

## 4. 验收映射（矩阵格 → 收据判据）

票面单元格用 `阶段|列` 表示；A/P 格断言，C/U、C/P 中仅产品有通道的部分断言，U/N 记 UNCOVERED 或 n/a。收据每格一条 `cells[]`：`stage/column/expected/observed/equal/reason`，`equal=null` 表示本角色不可断言。

| case | 格 | 判据（主机 + 客机） | 收据字段 |
|---|---|---|---|
| n1 入场 | N1 身体（E+B） | 主机：真 prefab 上有 GenericIntroDoer+BashelliskIntroDoer；原生 `TriggerSequence` 被调用，`m_isRunning` true→false，`m_currentPhase` 单调推进到 Cleanup；头机 animator 面向 -90° 起始；入场期头位移轨迹非空 | `intro.triggered/phaseTrace/runningFrames` |
| n1 | N1 附属（BA） | 入场期 `head.Body.Count` 与客机 `EtgmBossPart_*` 数量一致（容差 ±0，帧级对齐后取多数）；客机每部件 spriteId/flip 与主机一致 | `intro.bodyHost/bodyClient/matchRate` |
| n1 | N1 镜头/UI（B） | 主机原生：`GameManager.IsBossIntro`、`SetInputOverride("BossIntro")`、`PreventPausing`、相机 zoom target 被写入；客机侧只登记同帧 `MainCameraController` 值（不作为判据） | `intro.hostUi/clientCamera` |
| n2 战斗 | N2 身体（E+B） | 8s 真实战斗：主机头存在、血量变化、`Body.Count` 稳定；客机头副本存在且位置误差 p95 ≤ 1.0 unit | `fight.headErrorP95/hostBodyCount` |
| n2 | N2 附属（BA+E） | 每帧客机 `EtgmBossPart_*` 数量 == 主机 `Body.Count-1`；逐部件位置误差 p95 ≤ 1.0、spriteId 一致率 ≥ 0.99、flip 一致率 ≥ 0.99、颜色 RGBA 一致率 ≥ 0.99 | `fight.partCountMatch/posP95/spriteRate/flipRate/colorRate` |
| n2 | N2 粒子/材质（BA+C） | 战斗期节段只有 sprite/颜色通道；shader/材质不在 0xAC ⇒ 记 UNCOVERED(no-channel-battle-material) | `fight.material` = null |
| n3 吞食 | N3 身体（E+BA） | 真伤打到 <80% ⇒ 下一帧 `AvailablePickups.Count≥1`（原生 `SpawnBodyPickup`）；`IsMidPickup` 出现 true；`bite_open` 被播放；成功后 `Body.Count` +1、血量上升（heal）、pickup 消失 | `feed.pickupSpawned/midPickup/biteClip/growDelta/healDelta` |
| n3 | N3 附属（BA+E） | 客机 `EtgmBossPart_*` 数量在 grow 后 30 帧内跟上主机 `Body.Count-1`；客机是否出现 pickup 副本（普通敌人 0x13）如实记 observed | `feed.clientGrowFrames/clientPickupSeen` |
| n3 | N3 特效/材质（C/U） | 产品无吞食特效/强化材质通道 ⇒ UNCOVERED(product-gap:ammoconda-feed-pickupcr) | `feed.vfx` = null |
| n4 死亡 | N4 身体（BA+D） | 真伤 `ApplyDamage` 致死 ⇒ 原生 `OnDeathCR` 跑完：主机节段从尾到头逐个消失（记录每节消失帧/间隔，衰减 0.9）、头 VFX 池被 Spawn、actor 最终销毁；客机副本在同一顺序窗口内消失 | `death.segmentOrder/segmentDelayHost/clientGoneFrames` |
| n4 | N4 附属（BA） | 主机死亡期 `head.Body` 逐节移除；客机 `EtgmBashelliskDeath_*` 部件出现（头 1 + 节段 N），数量与主机死亡流一致 | `death.partsHost/partsClient` |
| n4 | N4 粒子/材质（BA） | 客机 `EtgmBashelliskDeathFx_*` 粒子出现且材质 id 非 0（0xB9 MaterialState）；TTL 内回收 | `death.particles/materials/cleaned` |
| n4 | N4 血条（B） | 主机 `healthHaver.IsDead` 后 Boss 血条退休；客机 0x70 帧不再有该 id 的活动血条 | `death.barRetired` |
| n5 退场 | N5 身体（E+D） | 主机无该 actor；客机副本与 `EtgmBossPart_*`/`EtgmBashelliskDeath_*` 在 3s 内清零；无残留尸体对象 | `exit.hostGone/clientResidue` |
| n5 | N5 附属/粒子（BA） | 死亡流部件生命周期结束、客机无孤儿 sprite/粒子 | `exit.deathPartsCleaned` |

未跑/不可断言的格（U/N、产品无通道）一律写进收据 `uncovered`，不当作通过也不当作失败。

## 5. UNCOVERED 与 product-gap 登记（不改 src）

| slug | 证据（file:line） | 影响 |
|---|---|---|
| UNCOVERED(product-gap:ammoconda-feed-pickupcr) | src 侧无 `PickupCR`/`BashelliskBodyPickupController`/`buffEffect` 任何引用（grep src 命中 0）；现有补件只覆盖 `head.Body`：src/EtgMultiplayerReplicaParts.cs:35-40、:95-99；喂食目标仅按普通敌人走 0x13/0x10/0x11：src/EtgMultiplayerMod.cs:2320-2345、:2384-2520 | 吞食的 bite 动画、buff effect、强化特效/材质在客机无专属通道；身体增长只能经 0xAC 间接可见。N3 特效/材质格记 UNCOVERED，不判 FAIL |
| UNCOVERED(product-gap:client-boss-intro-gull-only) | src/EtgMultiplayerBosses.cs:193-200（bit3=8 只在 `gull != null` 时置位）、:588（`(frame.flags & 9) != 9` 直接销毁入场 sprite 并 return） | 非 Gull Boss 的客机入场「根精灵 + intro phase」通道不存在；n1 的客机 intro-sprite/phase 记 UNCOVERED。Ammoconda 入场头位移本身走 0x10 姿态，仍可断言 |
| UNCOVERED(no-channel-battle-material) | 0xAC 只带色值不带材质/shader：src/EtgMultiplayerReplicaParts.cs:95-160 | N2 材质格 UNCOVERED |
| UNCOVERED(cell-U:lighting-screen) | 票面 N1/N2/N3/N4/N5 灯光列均 U/U；src 的 0xB8 灯光快照不覆盖 Boss 专灯（src/EtgMultiplayerRoomLighting*.cs 为房间级） | 各阶段灯光列 UNCOVERED |
| UNCOVERED(authored-audio-bite) | 0xBF/0xC0 只挂 4 个动画 callsite（src/EtgMultiplayerAuthoredAudioCapture.cs:75 起）；bite 动画事件是否命中未绑定 | N3 音频格 UNCOVERED |

## 6. 原生免除与否

**不免除**。#85 关闭条件要求独立原生双端观察 + 性能，本 lane 只交付入口与离线门，native 由 prometheus 跑；本 lane 不占原生槽、不起游戏、不部署正式插件。

## 7. 依赖自检（交付前全部执行并写进 evidence 文档）

1. **真实 runner compile-only**（应用 W-SHARED patch 后）：`run_real_play_probe.ps1 -CompileOnly ... -ProjectileInstance boss-presentation-ammoconda` → 期望 `COMPILE-ONLY NOT-LAUNCHED`、无 `error CS`；随后 `git checkout -- tests/RealPlayProbe.cs tests/run_real_play_probe.ps1 tests/RealPlayProjectileInstanceArena.cs` 还原，patch 存 build/lane-85-a1/。
2. **analyzer --offline**：校验实例记录（schema/issue_id/admitted/script 路径/两个 test id）与两个 fixture 矩阵（case 集合、格集合、UNCOVERED 与票面一致）。
3. **analyzer --self-test**：内存合成 A/B 收据 → 正控 PASS；4 类负控必须 RED（windowFrames=0、feed growDelta=0、death partsClient=0、fixtureHealth=1000）。
4. **依赖存在性**：上述 src 通道 file:line 全部可命中（脚本核对，输出写入 evidence）；不引用任何其他 lane 的子目录；不新增 wrapper（driver 自带 cases/repeats/seconds argv，满足「一次调用多 case」）。
5. **夹具血量**：全程只走 `RequestFixtureHealth`（上限 100、掉血不补），禁 `SetHealthMaximum(1000)`/逐帧回满/`ETGM_FIXTURE_HEALTH` 选值；收据写 `fixtureHealth=100`、`fixtureHealthNoRefill=true`。
6. **提交自检**：`git diff --cached --name-only` 只含第 2 节自有文件；`git diff --binary <base>..HEAD -- src tests` 的 sha256 作为 patchHash。

## 8. nativeWindowPlan（1 窗 ≤30min）

- **窗 1（正确性，全部 case × repeats=3）**：
  ```
  tests/run_real_play_probe.ps1 -LaunchGame -ProjectileInstance boss-presentation-ammoconda
    -ProjectileInstanceArena true -ProjectileSeconds 240 -BossPresentationCases all
    -BossPresentationRepeats 3 -CameraView room -ProjectileObservation Motion
    -ProbeProfile Motion -RoleCount 2 -DifferentCharacters -GraphicsBackend native
    -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 900
    -OutputDirectory build/lane-85-a1/native-85-<ts> -ProductPath <候选 EtgMultiplayerMod.dll>
  ```
  驱动按库内周期：n1≈6s、n2≈8s、n3≤30s、n4≤15s、n5≈4s ⇒ 单周期最坏 ≈63s ×3 ≈ 190s；加双端启动/进层/收尾 ≈90–120s ⇒ **预计 5–7 min，上限 30 min**。n3 若在 30s 内没观测到吞食 ⇒ 记 `INVALID(feed-not-observed)` 并跑完其它 case，不重跑刷样本。
- **窗 2（性能，另一次 GO，串行）**：同 argv 改 `-ProjectileSeconds 180 -ProjectileObservation Performance -ProbeProfile Performance -BossPresentationRepeats 1` ⇒ 预计 4–5 min；未跑时票面记 `UNCOVERED(performance-axis-not-run)`。
- 两窗合计 ≈10–12 min；任一窗 >30min 视为 harness 问题停窗报 sisyphus。

## 9. 实施顺序

1. 计划门通过（本文件）→ 2. 写 Case/Checks/analyzer/fixtures/instance/evidence → 3. W-SHARED patch 本地应用 + runner compile-only → 4. 还原共享文件、只提交自有文件 → 5. 离线门 4 项全绿 → 6. COMMIT-READY（worktree 绝对路径、branch、baseCommit、patchHash 全值、文件+行数、离线门、argv、status 空）→ 7. 等签章/合并/原生 → 8. 证据包 → 9. 删 worktree+分支 → LANE_IDLE。

## 10. 风险与回退

- `SeekPickup` 的 `minPickupDelay/maxPickupDelay` 是 prefab 实值、未知：n3 用 30s 上限 + 逐帧采样如实记录等待时长；等不到就 INVALID，不伪造。
- 喂食目标可能被玩家武器打死（它是普通 AIActor）：n3 期间主机不主动攻击 pickup，只对头施加真实伤害；pickup 被误杀则记 `INVALID(pickup-killed)` 并继续。
- 客机 `EtgmBossPart_*` 对象名是产品实现细节：若产品改名导致 0 命中，先按 plugin `replicaBodyFrames` 反射兜底，再不行记 INVALID(product-observable-renamed)，不改 src。
- W-SHARED 冲突：rebase 后按最终 main 重算 patchHash 并重报六项。
