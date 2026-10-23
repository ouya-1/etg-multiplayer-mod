# #92 枪龙 High Dragun：普通/濒死心脏形态与裂纹死亡 —— 定位与夹具计划（2026-10-24）

票：[#92](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/92) ｜ lane：hephaestus-92-a1 ｜ worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-92-a1` ｜ 分支：`wt/92-a1`
baseCommit：`b0e4fae`（= origin/main，建 worktree 时）；src epoch=1；主树未动、产品未部署、未跑原生。
票面测试 ID：`boss-presentation/dragun-normal`（docs/current/boss-presentation-discovery-20261016.md:1052-1069）｜ 本 lane 实例 ID：`boss-presentation-dragun`
定位文档：docs/current/issue92-dragun-locate-20261024.md（含全部 file:line 与通道结论）。

## 1. 定位第一判：通道在位，缺的是原生双端入口与证据

| 票面关闭条件（矩阵行） | 现有产品通道（只读核对） | 结论 |
| --- | --- | --- |
| N1 入场：Generic/SpecificIntro 的根精灵/显隐/相位；头/双臂/枪/入场子对象；余烬/烟/入场粒子 | 0x70 boss 帧（intro running bit0、phase、zoomTarget/zoomCurrent、body bit2、shadow bit6）：src/EtgMultiplayerBosses.cs:194-236 采集、:521-561 客机应用；0xBB DragunIntroWire：src/EtgMultiplayerDragunIntroWire.cs:10 + Capture:52-108 / Sampler:33-109 / Resources:27-45 / Visual:48-155 / Transport:33-178；0xAD 子精灵（DraGunIntroDoer 白名单）：src/EtgMultiplayerBossChildren.cs:59-71 | 通道在位；客机不重播 GenericIntro 生命周期（gull-only 缺口） |
| N2 战斗：身体动作/姿态/显隐/生命值；头部追踪/手臂/枪/transition dummy；坑 caustics；0.75 战斗镜头 | 0x70（body/health/zoom/shadow）同上；0xAD 全子精灵 + 裂纹材质（:281-320/:332-344/:492-577）；镜头 zoom 经 0x70 下发（:549-550） | 通道在位；spotlight/caustics/运动限制只在本地原生，只记录 |
| N3 转阶段：NearDeath hit_react/roar/blank 替身与心脏状态；头部覆盖位置/手/替身显隐；清弹 | DraGunController.cs:417-472 全程原生；裂纹材质 `_CharAmount/_CrackAmount/_CrackBaseColor/_CracksTex` 经 0xAD 采集/应用（src/EtgMultiplayerBossChildren.cs:288-290/:332-344 与客机 :514-552）；替身 sprite 姿态经 0xAD 稳定路径 | 通道在位（材质+姿态）；相位本身不是独立 wire |
| N4 死亡：裂纹、骨骸/死亡替身、离体碎片、爆炸、fade/闪光、死亡镜头/UI/input 锁流 | DV：宿主 remove 包 `DeathFlagsStreamedBoss`（src/EtgMultiplayerWorld.cs:906）→ src/EtgMultiplayerMod.cs:3787 → src/EtgMultiplayerBossChildren.cs:79-114 退役+BossDeathView；客机 0xAF：src/EtgMultiplayerBossDeathViewWire.cs:7-30、src/EtgMultiplayerBossDeathView.cs:22-74/:76-145 | 通道在位；入口资格 = DraGunDeathController + DragunCracktonMap（:73-77） |
| N5 退场：实体退休/尸体末态；死亡桥/坑边界与骨骸末态；spotlight 销毁与灯光复原；镜头解锁 | 死亡桥环境态 kind=7：src/EtgMultiplayerDragunBridge.cs:10-79；实体退休走 remove 包 + DV；0x74/0xB8 房间态未改 | 通道在位 |

判定：**tests-only**。不写 src、不申请 src 改动、不扩大允许路径。

已登记产品缺口（只登记 file:line，不改不判失败）：`UNCOVERED(product-gap:client-boss-intro-gull-only)` —— src/EtgMultiplayerBosses.cs:199-233/:588/:791（客机入场叠加精灵/相位只对 Gatling Gull 放开）。

## 2. 允许路径（write_scopes）

- `tests/RealPlayBossPresentationDragun*.cs`
- `tests/analyze_dragun*.py`
- `tests/fixtures/boss-presentation/dragun/**`
- `tests/projectile-instances/boss-presentation-dragun.json`
- `tests/test_boss_presentation_dragun_native.ps1`（本票自有 wrapper，sisyphus 预批）
- `docs/current/issue92-*`
越界即停：src/**、共享三文件（只按 W-SHARED-16 窗口 append）、其它 lane 的子目录与文件、主树、他人 worktree、正式插件目录。

## 3. write_files

| # | 文件 | 动作 | 内容 |
| --- | --- | --- | --- |
| 1 | `tests/RealPlayBossPresentationDragun.cs` | 新增 | 驱动（`RealPlayProbe` partial，前缀 `BpDr`）：A 侧 EnemyDatabase 运行时发现真实 prefab → 原生 `GenericIntroDoer.TriggerSequence`（先 `ConfigureOnPlacement`）→ 战斗窗 → 真实掉血到 NearDeath（等 `DraGunNearDeathBehavior` Weak 相位）→ 真实 `HealthHaver.ApplyDamage` 击杀；B 侧只读产品副本表；4 case + stage 行 + 两端 per-case 收据 |
| 2 | `tests/projectile-instances/boss-presentation-dragun.json` | 新增 | 实例记录（schema 1 / issue 92 / native_entry.admitted / script / wrapper / arena / observation / cases / 未覆盖 / 血量口径 / boundary） |
| 3 | `tests/fixtures/boss-presentation/dragun/cases.json` | 新增 | case 表、每 case 的 A/B cells 期望与判据、跨端不变式 |
| 4 | `tests/fixtures/boss-presentation/dragun/receipt.schema.json` | 新增 | 收据/证据字段契约与 invariants（含 fixtureHealth=100、product gap 必发） |
| 5 | `tests/fixtures/boss-presentation/dragun/README.md` | 新增 | 票面映射、判据来源（decompiled/src file:line）、离线门命令、未覆盖 |
| 6 | `tests/fixtures/boss-presentation/dragun/golden/{pass,fail-intro,fail-death,invalid-missing}/{input,expect}.json` | 新增 | analyzer 正负控（pass=PASS、fail-intro=FAIL_NATIVE、fail-death=FAIL_NATIVE、invalid-missing=INVALID） |
| 7 | `tests/analyze_dragun_receipts.py` | 新增 | 离线复算器（只用标准库）：公共头校验、按 RULES 独立重算 4 case、跨端不变式、exit 0/1/2、`--self-test` |
| 8 | `tests/test_boss_presentation_dragun_native.ps1` | 新增 | wrapper：身份 SHA 绑定、barrier 静态守卫、`-ValidateOnly`/`-CompileOnly`/`-Repeats`/`-BudgetSeconds`、调既有 runner（不带 `-LaunchGame` 即 compile-only）、调 analyzer |
| 9 | `docs/current/issue92-dragun-plan-20261024.md` | 新增 | 本计划 |
| 10 | `docs/current/issue92-dragun-evidence-20261024.md` | 待离线门/原生后 | 交付说明（离线门实测、patchHash、未跑原生、未覆盖） |

共享登记不进本 lane 的 `git add`：见 §4，只出 patch，等 W-SHARED-16。

## 4. watch_files：共享三文件 append-only（10 处，锚点 = base b0e4fae）

| # | 文件 | 锚点（base） | append 内容 |
| --- | --- | --- | --- |
| 1 | `tests/run_real_play_probe.ps1` | :240 ProjectileObservation allowlist | 数组末尾 `'boss-presentation-dragun'` |
| 2 | 同上 | :253 arena 准入 allowlist | 数组末尾 `'boss-presentation-dragun'` |
| 3 | 同上 | :616-631 源清单 foreach | 追加 `'RealPlayBossPresentationDragun.cs',` |
| 4 | 同上 | :783-791 csc 源清单 | 追加 `(Join-Path \$inputs 'RealPlayBossPresentationDragun.cs') \`` |
| 5 | 同上 | **:944-947「参数转发 -cin 数组」**（#84 教训硬门） | 数组末尾 `'boss-presentation-dragun'`（漏这处 ⇒ `-etgm-projectile-observation` 不转发 ⇒ Performance 窗被记成 Motion、性能轴作废） |
| 6 | 同上 | :978-984 per-instance argv 块（cannonbalrog 之后） | 新块 `:985` 前插入 `if ($ProjectileInstance -ceq 'boss-presentation-dragun') { ... '-etgm-boss-presentation-boss','dragun' }` |
| 7 | `tests/RealPlayProbe.cs` | :528-530 每帧派发 | 追加 2 行注释 + `if (BossPresentationDragunMode) ObserveBossPresentationDragunFrame();` |
| 8 | 同上 | :1875-1876 检查协程派发 | 追加 2 行 + `else if (BossPresentationDragunMode) yield return BossPresentationDragunChecks();` |
| 9 | `tests/RealPlayProjectileInstanceArena.cs` | :156-157 实例常量区 | `public const string BossPresentationDragunInstanceId = "boss-presentation-dragun";` |
| 10 | 同上 | :595-596 准入表 | `new Admission(BossPresentationDragunInstanceId, Default),` |

静态自查（patch 生成后可做，compile 槽临时 apply 时复核）：
- `grep -c 'boss-presentation-dragun' tests/run_real_play_probe.ps1` **必须 = 4**（#1/#2/#5/#6；#3/#4 是文件名 `RealPlayBossPresentationDragun.cs`，另计）；
- `grep -c 'RealPlayBossPresentationDragun.cs' tests/run_real_play_probe.ps1` = 2（#3/#4）；
- `tests/RealPlayProbe.cs`：`BossPresentationDragunMode` 2 处（#7/#8）；
- `tests/RealPlayProjectileInstanceArena.cs`：`BossPresentationDragunInstanceId` 2 处（#9/#10）；
- 本 entry 复用通用 `-etgm-boss-presentation-cases/-repeats`，不新增 argv 开关。

## 5. 验收映射（票面/矩阵逐条 → 收据 cells → 独立 check）

一个窗口一条序列：`intro → combat → near-death → death`；两轴（Motion/Performance）各一份收据；每 check 单独成行，组通过由 analyzer 从 checks 重算。

### 5.1 N1 入场（case `intro`）
- A 侧：`intro.trigger{Frame,Seconds}`（显式 `TriggerSequence` + `ConfigureOnPlacement` 帧）、`intro.runningSeen`、`intro.completed`（`GenericIntroDoer.m_isRunning` true→false）、`intro.endFrame`、`intro.introDummyClip`（`intro`）、`intro.transitionClips`（`roar`/`idle`）、`intro.bodyHiddenFrames`、`intro.limbsHidden`（Neck/Wings/LeftArm/RightArm 四件入场期关闭帧）、`intro.cameraZoomMax`（0.75）、`intro.cameraManualFrames`、`intro.bossIntroFlagFrames`、`intro.genPhaseFirst/Last`、`intro.endBodyOn`、`intro.endLimbsOn(0..4)`、`intro.cameraZoomAfter`、`intro.pitCells/BlockedCells`、`intro.roomPlaceableCount=0`、`intro.embersRouteUnavailable=true`。
- B 侧：`intro.replicaSeen`、`intro.streams`、`intro.framesMaxParts`、`intro.visiblePartsMax`、`intro.particlePartsMax`、`intro.sequenceMax`、`intro.streamEnded`、`intro.bossIntroRunningFrames`、`intro.bossBodyVisibleFrames`、`intro.clientZoomMax`、`intro.childrenParts`、`intro.childrenVisibleMax`。
- 独立 check：`hostIntroTriggered`、`hostIntroCompleted`、`hostIntroDummyClip`、`hostTransitionRoar`、`hostBodyHiddenDuringIntro`、`hostLimbsHiddenDuringIntro`、`hostCamera75DuringIntro`、`hostBossIntroFlag`、`hostEndRestore`、`hostCameraAfterIntro`、`hostPitTilesBlocked`、`hostEmbersRouteAbsent`；`clientIntroStream`、`clientIntroParts`、`clientBossIntroRunning`、`clientBossBodyVisible`、`clientZoom75`、`clientChildrenMirrored`；未覆盖：客机 GenericIntro 生命周期 → `UNCOVERED(product-gap:client-boss-intro-gull-only)`。

### 5.2 N2 战斗（case `combat`）
- A 侧：`combat.bodyOn`、`combat.limbsOn`、`combat.shadowOn`、`combat.headTrackFrames`、`combat.headTargetDeltaMax`（player x 变化后 head.TargetX 跟随，容差写进 fixture）、`combat.motionRestrictor`、`combat.cameraZoom`、`combat.spotlightFrames`（记录）、`combat.caustic{Power,Max,Min}`（记录）、`combat.childParts`、`combat.bodyCrackAmount`。
- B 侧：`combat.bodyVisibleFrames`、`combat.childrenParts`、`combat.childrenVisibleMax`、`combat.childPathsSample`、`combat.clientCrackAmount`、`combat.bossZoomTarget`。
- 独立 check：`hostCombatBodyAndLimbs`、`hostHeadTracks`、`hostMotionRestricted`、`hostCamera75Combat`、`clientCombatBodyVisible`、`clientChildrenMirrored`、`clientCrackMaterial`。

### 5.3 N3 濒死/心脏形态（case `near-death`）
- A 侧：`nearDeath.healthBefore`、`nearDeath.triggerFrames`、`nearDeath.isNearDeath`、`nearDeath.transitionDummyClips`（hit_react/roar/blank 三段）、`nearDeath.isTransitioningFrames`、`nearDeath.bodyHiddenFrames`、`nearDeath.cracktonCharMax`、`nearDeath.cracktonCrackMax`、`nearDeath.ambientBefore/After`、`nearDeath.minimumHealthAfter`（0）、`nearDeath.damageableCollidersAfter`、`nearDeath.behaviorStateMask`（Attacking/WeakIntro/Weak/WeakOutro）、`nearDeath.weakFrames`、`nearDeath.vulnerableFrames`、`nearDeath.killWindowOpened`。
- B 侧：`nearDeath.clientCrackMax`、`nearDeath.clientBodyOffFrames`、`nearDeath.clientDummyVisibleFrames`、`nearDeath.childrenPartsStable`。
- 独立 check：`hostNearDeathTriggered`、`hostTransitionClips`、`hostCracktonApplied`、`hostAmbientShift`、`hostMinimumHealthZeroed`、`hostWeakPhaseVulnerable`、`clientCrackMaterial`、`clientBodyHidden`。

### 5.4 N4 死亡 / N5 退场（case `death`）
- A 侧：`death.killed`、`death.deadSeen`、`death.heartBurstSeen`、`death.deathDummyDieSeen`、`death.renderersOffFrames`、`death.crackAmountMax`（≥ 250 判据，量程可到 50000）、`death.crackColorChanged`、`death.fadeMax`、`death.transitionFrames`、`death.cameraRestored`、`death.pitRestored`、`death.bonesVfxDelta`（记录）、`death.draGunKilled`（预期 0）、`death.bridgeExtended`（预期 0）、`death.inputOverrideLeft`（记录，teardown 由驱动清除并登记）。
- B 侧：`death.bodyVisibleFrames`、`death.childrenStillPresent`、`death.deathViewSeen`（预期 0）、`death.bridgeReplayed`（预期 0）、`death.retirementSeen`（预期 0）。
- 独立 check：`hostDeathEntry`、`hostHeartBurst`、`hostDeathDummy`、`hostCrackRamp`、`hostFade`、`hostCameraAndPitRestored`、`hostEpilogueAbsent`（把「原生尾声在 arena 不可达」如实标成 observed 的 0 值，不折进 N4/N5 通过）、`clientDeathViewAbsent`（同上）。
- 未覆盖（如实发布）：`UNCOVERED(fixture-no-dragun-room-placeable)`（死亡尾声/死亡桥/0xAF 客机视图/实体退休）、`UNCOVERED(near-death-phase-not-a-wire)`、`UNCOVERED(native-audio)`、`UNCOVERED(lighting-and-screenshake)`、`UNCOVERED(arena-trigger-route)`、`UNCOVERED(steam-four-peer)`。

### 5.5 公共字段
`schema/issue/testId/instanceId/role/case/status/passed/measurement/productSha256/argv/cells/checks/uncovered/unobserved/fixtureHealth=100/fixtureHealthNoRefill=true/arena*/productAcceptance=false/issueClosureEligible=false/boundary`；`measurement` 必须等于 argv 的 `-etgm-projectile-observation`（防 #84 类错记）。

## 6. 原生免除与否及理由

**不免除**：需要原生，2 个窗口（Motion、Performance）。理由：票面全部判据是运行时表现状态 —— 原生 `GenericIntroDoer` 相位与 `DraGunIntroDoer` 替身 clip、`DraGunController` 镜头/运动限制/spotlight、`DraGunNearDeathBehavior` 状态机与 `HealthHaver` 可变窗口、`DragunCracktonMap` 材质、`DraGunDeathController` 死亡流；以及 0x70/0xAD/0xBB/0xAF/环境态的客机副本，全部只在双端实机存在。
边界：本 lane 只做离线门（AST/analyzer selftest/JSON 契约/compile-only）；原生由 prometheus 独占执行，本 lane 不启动游戏、不部署插件。

## 7. 依赖自检

- 无新依赖：编译走 runner 既有 csc 路径（`tests/run_real_play_probe.ps1:783-807`），输出 `build/.../RealPlayProbe.dll`；analyzer 只用 Python 标准库（同 `tests/analyze_cannonbalrog_receipts.py`）。
- 夹具血量：#314 唯一口径（`RequestFixtureHealth`；上限 100、掉血不补）；不写 `SetHealthMaximum(1000)`、不逐帧回满、不碰 `ETGM_FIXTURE_HEALTH`。
- arena：只用冻结 default（`new Admission(..., Default)`）；不改几何/roomEvents/旧准入项；不构造 `DraGunRoomPlaceable`/`MovingPlatform` 替身。
- 不改伤害/碰撞/权限/正式角色配置；死亡只经真实 `HealthHaver.ApplyDamage`；濒死只经真实掉血（不直接写 health、不改 `NearDeathTriggerHealth`）。
- 共享三文件：append-only、W-SHARED-16 窗口提交、本 lane 不 `git add`；未轮到时 patch 存 `build/lane-92-a1/shared/` 并 `git restore`。
- 离线门顺序：driver → 实例记录/夹具 → analyzer → wrapper → 共享 patch → compile-only（临时 apply/还原）→ COMMIT-READY。
- 身份口径：patchHash = `git diff --binary --output=<file> <base>..HEAD -- src tests` 的 sha256（不经 PowerShell 管道）；三元组按 blob/LF（sha256+bytes+lines）。

## 8. nativeWindowPlan（prometheus 执行；本 lane 不触发）

- 2 个 GO，串行：GO-M（Motion）、GO-P（Performance）；每 GO 内 wrapper `-Repeats 2` 各自独立 launch、独立收据目录。
- 命令形状：
  `pwsh -NoProfile -File tests/test_boss_presentation_dragun_native.ps1 -ProductPath <candidate>\EtgMultiplayerMod.dll -Out build/lane-92-a1/native-92-<stamp>-{m,p} -Seconds 120 -Cases all -Repeats 2 -Observation Motion|Performance -BudgetSeconds 1200`
- 固定 argv（wrapper 内部，经 runner 转发）：`-ProjectileInstance boss-presentation-dragun -ProjectileInstanceArena true -ProjectileSeconds 120 -ProjectileObservation Motion|Performance -ProjectileFrameRate 60 -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 900 -BossPresentationCases all -BossPresentationRepeats 1`。
- 回执路径：`native-r<k>/native/{A,B}/dragun-evidence.json` + `receipts/receipt-<case>.json`；`analysis/summary.json|csv`；wrapper `result.json`（含产品/实例/驱动/analyzer SHA 与 argv）。
- 采信边界：`productAcceptance=false`、`issueClosureEligible=false`；§5.4 未覆盖项原样发布；缺样本/仅编译不充当通过。

## 9. 收尾

离线门 + COMMIT-READY → 等签章/合并 → W-SHARED-16 第二段 → 等 native → 证据包 `docs/current/issue92-dragun-evidence-20261024.md` → 删 `build/` → 删 worktree+分支 → `LANE_IDLE #92 | 任务:completed | worktree:removed | build:removed | agents:idle | in-flight:none`。
