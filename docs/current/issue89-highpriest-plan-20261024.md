# #89 大祭司 High Priest：独立头部、项链与黑房状态 —— 定位与夹具计划（2026-10-24）

票：[#89](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/89) [Boss表现] 大祭司 High Priest：独立头部、项链与黑房状态
lane：hephaestus-89-a1 ｜ worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-89-a1` ｜ 分支：`wt/89-a1`
baseCommit：`8d44586`（建 worktree 时 main=origin/main）｜ src epoch=1 ｜ 主树未动、产品未部署、未跑原生。
票面测试 ID：`boss-presentation/high-priest-normal`（docs/current/boss-presentation-discovery-20261016.md:835-845，HEAD 上为 `planned_not_implemented`）
本 lane 实例 ID：`boss-presentation-highpriest`（= `tests/projectile-instances/boss-presentation-highpriest.json` 文件名）
范围确认：sisyphus 已批 `tests/test_boss_presentation_highpriest_native.ps1`（本票自有 per-instance wrapper，非共享）。

## 1. 定位第一判：无 src 实现缺口，缺的是表现入口与证据

| 票面关闭条件 | 现有产品通道（只读核对，不改） | 结论 |
| --- | --- | --- |
| 独立头部与项链子对象**分别**记录 | 0xAD bossChildren 按身份分别镜像 head 与 amulet：白名单 `src/EtgMultiplayerBossChildren.cs:68`；amulet 身份解析 `:145-164`；源集合 `:197-208`；稳定路径 `$etgm-high-priest/head/` 与 `$etgm-high-priest/amulet/` 在 `:254-259` | 通道在位；缺 A/B 两端分别记录的表现入口 |
| Mergo 黑房：战斗进入 / 转阶段进出 / 清房黑暗复原分别记录 | 0xB8 lighting 快照（room flags `Active/Dark/PlayerLight`：`src/EtgMultiplayerRoomLightingWire.cs:8-11`）承载 Become/End：host 采样 `src/EtgMultiplayerRoomLighting.cs:58-129`、广播 :19-33；客机应用 `src/EtgMultiplayerRoomLightingVisual.cs:24-81`、恢复 :89-119；清房复原 `src/EtgMultiplayerRoomDarkness.cs:7-25`（调用点 `src/EtgMultiplayerRooms.cs:786`） | 通道在位；缺「三个时刻分别记录」的原生窗口 |
| 消失或返回按**攻击子状态**处理，不假定重播入场卡 | 原生 `HighPriestMergoBehavior` 状态机 OutAnim→Fading→Firing→Unfading→InAnim：`decompiled/HighPriestMergoBehavior.cs:68-191`；Become :107；End :128/:186/:202；`OnActorPreDeath` :198-205 在黑中死亡时结束黑房；显隐经 actor 渲染器/影/材质与 0x10、0xAD 可见性通道镜像 | 通道在位；缺把消失/返回记为攻击子状态并证明「入场卡未重播」的窗口 |

判定：**tests-only**。不写 src、不申请 src 改动、不扩大允许路径。

### 已登记的产品缺口（本轮 src 冻结，只登记 file:line，不改不判失败）

- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：客机只对 Gatling Gull 回放入场演员（host 只给 Gull 采 `introSprite/introPosition`：`src/EtgMultiplayerBosses.cs:199-233`；客机仅 `(frame.flags & 9) == 9`（running+gull）才创建/持有入场精灵：`:588`；同理 `:791`）。大祭司 body/head/amulet 的 GenericIntro 入场在客机**不重播** ⇒ 票面 N1 的客机入场按此缺口登记，不折进通过，也不判产品失败。
- 补充边界：即使 0xAD 在入场期间镜像了 head/amulet 的帧，也不等于客机重播 GenericIntro 生命周期；两者在收据中**分开记录**（`children.*` 与 `intro.*`），不互相替代。

## 2. 允许路径（write_scopes）

- `tests/RealPlayBossPresentationHighpriest*.cs`
- `tests/fixtures/boss-presentation/highpriest/**`
- `tests/analyze_highpriest*.py`
- `tests/projectile-instances/boss-presentation-highpriest.json`
- `docs/current/issue89-*`
- 追加（sisyphus 本轮批准）：`tests/test_boss_presentation_highpriest_native.ps1`

越界即停：`src/**`、共享三文件（只按 W-SHARED 窗口 append）、其它 lane 的子目录与文件、主树、他人 worktree、正式插件目录。

## 3. write_files

| # | 文件 | 动作 | 内容 |
| --- | --- | --- | --- |
| 1 | `tests/RealPlayBossPresentationHighpriest.cs` | 新增 | 驱动：A 侧生成并驱动原 prefab 的 intro + Mergo 行为 + 真实 ApplyDamage 死亡；B 侧只读产品副本表；写每端一份 `projectile-instance.json` 收据 |
| 2 | `tests/projectile-instances/boss-presentation-highpriest.json` | 新增 | 实例记录（schema 1 / issue_id 89 / native_entry.admitted=true / script / wrapper / arena / observation / 未覆盖声明 / 血量口径 / boundary） |
| 3 | `tests/fixtures/boss-presentation/highpriest/case.json` | 新增 | case 定义：票面测试 ID、argv、收据必需字段、cells（objectExists / screenVisible / peersSync / performance） |
| 4 | `tests/fixtures/boss-presentation/highpriest/receipt.schema.json` | 新增 | 收据 schema（字段名/类型/必需项；供 analyzer 与 CI 静态校验） |
| 5 | `tests/analyze_highpriest.py` | 新增 | 离线复算：从 checks 重算组通过、跨端黑房与 head/amulet 不变式、exit 0/1/2 口径（同 `tests/analyze_gorgun.py` 风格，仅标准库） |
| 6 | `tests/test_boss_presentation_highpriest_native.ps1` | 新增 | wrapper：身份绑定（候选 DLL SHA + 实例记录 SHA + argv）、`-Repeats`（默认 3）逐周期独立 runner 运行与独立收据、`-CompileOnly` 离线门、analyzer 调用；**不含**共享文件改动 |
| 7 | `docs/current/issue89-highpriest-plan-20261024.md` | 新增 | 本计划（PLAN-READY 载体） |
| 8 | `docs/current/issue89-highpriest-evidence-20261024.md` | 待原生窗后 | 证据包与边界（productAcceptance=false） |

共享登记不在本 lane 的 `git add` 范围：按 §4 以 patch 形式排队，窗口内由窗口持有人统一提交（**不 add 共享三文件**）。

## 4. watch_files：共享三文件 append-only，10 处登记逐项列全（锚点=base 8d44586）

窗口：W-SHARED-12（队列 #84→#83→#82→#80→#85→#86→#87→#88→**#89**→#90）。未轮到前：patch 存 `build/lane-89-a1/shared/`，`git restore` 还原工作树，不提交。

| # | 文件 | 锚点 | append 内容（append-only，不改旧行） |
| --- | --- | --- | --- |
| 1 | `tests/run_real_play_probe.ps1` | :239-243 `ProjectileObservation` allowlist | 数组末尾加 `'boss-presentation-highpriest'` |
| 2 | 同上 | :251-255 arena 准入 allowlist | 数组末尾加 `'boss-presentation-highpriest'` |
| 3 | 同上 | :615-631 源清单 foreach（输入冻结 + SHA 台账） | 追加 `'RealPlayBossPresentationHighpriest.cs',` |
| 4 | 同上 | :783-803 csc 源清单 | 追加 `(Join-Path $inputs 'RealPlayBossPresentationHighpriest.cs') ` |
| 5 | 同上 | **:941-944「参数转发 -cin 数组」** | 末尾加 `'boss-presentation-highpriest'`（漏这处 ⇒ `-etgm-projectile-observation` 不转发 ⇒ Performance 窗被记成 Motion、性能轴作废 = #84 被拒原因） |
| 6 | `tests/RealPlayProbe.cs` | :299-300 诊断安装 | `InstallBossPresentationHighpriestDiagnostics(observation);` |
| 7 | 同上 | :512 每帧采样分发 | `if (BossPresentationHighpriestMode) ObserveBossPresentationHighpriestFrame();` |
| 8 | 同上 | :1835 检查协程分发 | `else if (BossPresentationHighpriestMode) yield return BossPresentationHighpriestChecks();` |
| 9 | `tests/RealPlayProjectileInstanceArena.cs` | :139-141 实例常量区 | `public const string BossPresentationHighpriestInstanceId = "boss-presentation-highpriest";` |
| 10 | 同上 | :575-579 准入表 | `new Admission(BossPresentationHighpriestInstanceId, Default),` |

自查（静态 grep，窗口前可做）：
- `grep -c boss-presentation-highpriest tests/run_real_play_probe.ps1` **必须=3**（#1/#2/#5；#3/#4 是文件名 `RealPlayBossPresentationHighpriest.cs`）；
- `tests/RealPlayProbe.cs` 3 处（#6/#7/#8）、`RealPlayProjectileInstanceArena.cs` 2 处（#9/#10）；
- 本 entry **不新增任何 argv 开关**（无 case/repeat 参数块，默认单序列），故 :954-975 的 per-instance argv 块不改；
- 静态门 `tests/ProjectileInstanceArenaTests.cs:944` 要求 arena 原型 `room.roomEvents` 为空（arena 永不 seal）——本 lane 不改 arena 几何/事件。

## 5. 验收映射（票面三条逐条 → 收据字段 → 独立 check）

一个窗口一条序列（intro → Mergo#1 完整周期 → Mergo#2 中死亡 → 房间清空收尾），两轴（Motion/Performance）各一份收据；每条 check 单独成行、组通过从 checks 重算。

### 5.1 独立头部与项链子对象分别记录

- A 侧（authority，只读原组件状态）：`children.head` 与 `children.amulet` **两个独立对象**，各含
  `present / collection / spriteName / clip / frame / animatorEnabled / rendererEnabled / position / heightOffGround`；
  `children.headIntro`：`showHeadEventFrame`（`HighPriestIntroDoer.BodyAnimationEventTriggered` 的 "show_head" 生效帧，:90-97）、
  `gunAppearIntroClip`/`clipFrames`（head 的 "gun_appear_intro"，:95/:109-115）、`headDisabledFrames`（`head.enabled=false`）、
  `recloakFrame`、`headEnabledRestoredFrame`（`BodyAnimationComplete` "priest_recloak" → `head.enabled=true`，:99-107）、`cleanupFrame`（`OnCleanup` 重开 head animator，:62-65）。
- B 侧（client，只读产品副本表）：`children.head.path == "$etgm-high-priest/head/"`、`children.amulet.path == "$etgm-high-priest/amulet/"`，
  各自 rows（`frame / spriteId / position / visible / color / material`）、`samples`、`rowsDropped`。
- 独立 check：`headMirrored`、`amuletMirrored`、`headAndAmuletSeparate`（两条稳定 path 各自有样本、帧序列不合并计数、互不替代）；
  跨端 `headFrameMatchesAuthority` / `amuletFrameMatchesAuthority`（同一采样帧比较，容差固定并写进 fixture）。

### 5.2 Mergo 黑房：三个时刻分别记录

| 时刻 | 驱动 | 收据字段（A、B 各一份） | 独立 check |
| --- | --- | --- | --- |
| 战斗进入 | 开战后第一次 Mergo `Fading` 的 `BecomeTerrifyingDarkRoom`（:107） | `darkness.combatEnter.{frame, isDarkAndTerrifying, ambientIntensity, pointLightMultiplier, playerIsLight, playerLightRadius, playerLightIntensity}` | `darknessCombatEnterObserved`（A 与 B 都在有限帧内 dark） |
| 转阶段进出 | Mergo#1 的 `Firing→Unfading` `EndTerrifyingDarkRoom`（:128）= 退出；Mergo#2 的 `Fading`（:107）= 再进入 | `darkness.phaseExit` 与 `darkness.phaseEnter` **两段独立行**（同上字段 + 帧差） | `darknessPhaseExitObserved`、`darknessPhaseEnterObserved`（不得合并成一次「黑房有变化」） |
| 清房黑暗复原 | 在 dark 中的 Mergo#2 `Firing` 期间用真实 `HealthHaver.ApplyDamage` 杀死（`OnActorPreDeath` :198-205 结束黑房）→ 房间清空 | `darkness.clearRestore.{deathFrame, roomClearedFrame, aRestoreFrame, bRestoreFrame, aAmbientAfter, bAmbientAfter, bResidualDark, bResidualAppliedLighting}` | `darknessClearRestoreObserved`：A/B 均回到照明、B 无残留 dark/applied 值；**「黑房恢复已存在」≠ 整个 Mergo 演出通过**，此 check 只覆盖复原时刻 |

边界：arena 原型 `roomEvents` 为空（`tests/ProjectileInstanceArenaTests.cs:944` 静态门），原生房间的 `ON_ENEMIES_CLEARED→END_TERRIFYING_AND_DARK` 事件在夹具中不存在 ⇒ 清房复原只按**观察到的 dark→light 与客机无残留**记，产品 `ReconcileClearedRoomDarkness`(`src/EtgMultiplayerRoomDarkness.cs:7-25`) 的触发归属单列为未覆盖（见 §7）。

### 5.3 消失/返回按攻击子状态，不假定重播入场卡

- `mergo.states`：Idle→OutAnim→Fading→Firing→Unfading→InAnim 的逐段 `{state, enterFrame, exitFrame, durationSeconds, updates, continuousFrames}`（读 `m_state` 只读反射，不改参数）。
- `mergo.vanish`：`renderersOffFrame`（`ToggleRenderers(false)` 后 actor 渲染器/本体 sprite 关闭）、`bodyHiddenSeen`、`shadowAlphaMin`（:100-105 影子 alpha 1→0）、`shadowSpriteColorAlpha`、`specRigidbodyDisabled`（:88）。
- `mergo.return`：`renderersOnFrame`、`shadowAlphaRestored`（:156-165）、`specRigidbodyEnabled`（:166）、`outlineRestored`（:164）。
- `mergo.introNotReplayed`：消失/返回全程采样 `GenericIntroDoer` 相位与 `GameManager.IsBossIntro`（与 RealPlayProbe 既有只读取法一致）；全程 = 战斗相位且无第二次入场卡/镜头/锁输入。
- `mergo.attackSubState`：`vanish`/`return` 记在该 Mergo 攻击实例下（`attackIndex`），不记成 intro 事件。
- 独立 check：`vanishIsAttackSubState`、`returnIsAttackSubState`、`introNotReplayedOnVanish`。
- 跨端：B 的副本在 A 隐去后同一窗口内不可见（产品 0x10/0xAD 可见性），回返后恢复；只记录固定容差帧差，不设产品通过阈值。

### 5.4 性能与收据公共字段

- `performance`：两轴各自 p50/p95/p99/max、>50ms/>100ms 帧数、采样帧数；**只发布分位数，不设通过阈值**。
- `measurement` 字段必须等于本次 argv 的 `-etgm-projectile-observation`（Motion/Performance），用于抓 #84 那类「Performance 窗被记成 Motion」。
- 公共：`schema/issue/case/instanceId/role/validated/passed/harnessFailed/status/binding/arena*/fixtureHealth/collisionAndDamageUnmodified/nativeEffectsUnmodified/unobserved*/uncovered*/productGapCandidates/productAcceptance=false/issueClosureEligible=false/boundary`。
- `binding`：runtime EnemyDatabase 扫描（不硬编码 GUID）：prefab 的 AIActor 必须同时具备 `GenericIntroDoer + HighPriestIntroDoer`、`healthHaver.IsBoss`，且能在 `behaviorSpeculator.AttackBehaviors` 树里找到**唯一** `HighPriestMergoBehavior`（0 命中 = FAIL_HARNESS，不记产品失败；多命中不猜，登记拒绝计数）。

## 6. 原生免除与否及理由

**不免除**：需要原生，2 个窗口（Motion 轴、Performance 轴）。
理由：本票三条关闭条件全部是运行时表现状态——actor/子精灵渲染器显隐与 animator clip/frame、`RoomHandler.IsDarkAndTerrifying`、`RenderSettings.ambientIntensity`、`Pixelator.pointLightMultiplier`、`Dungeon.PlayerLight*`、0xAD 客机 rows；这些只在真双端实机存在，离屏替身无法产生；产品同步链路（0xB8/0xAD/0x10）也只有双进程才走。
边界：本 lane 只做 compile-only 离线门与离屏复算；原生由 prometheus 独占执行，本 lane 不启动游戏、不跑原生、不占 native 队列。

## 7. 未覆盖 / 产品缺口（如实登记，不折进通过）

1. `UNCOVERED(product-gap:client-boss-intro-gull-only)`：`src/EtgMultiplayerBosses.cs:199-233/:588/:791` —— 客机只回放 Gull 入场；大祭司客机入场（body/head/amulet GenericIntro 生命周期）不重播。本轮不改 src。
2. `UNCOVERED(client-cleared-room-reconcile-not-attributed)`：arena 原型 `roomEvents` 为空且静态门禁止 seal（`tests/ProjectileInstanceArenaTests.cs:944`），原生房间的清房黑房事件不在夹具内；产品 `ReconcileClearedRoomDarkness`（`src/EtgMultiplayerRoomDarkness.cs:7-25`）只被离屏 `tests/RoomDarknessTests.cs` 覆盖，原生窗只记观察到的复原与客机无残留，不把触发路径记成已验证。
3. `UNCOVERED(arena-trigger-route)`：arena 无原生 boss 触发区，入场用显式 `GenericIntroDoer.TriggerSequence`（同 #81/#84 先例），显式调用帧逐帧登记。
4. `UNCOVERED(native-audio)`：黑房/入场音乐与 Wwise 事件不在本夹具判据（0xBF/0xC0 仅四处 callsite，非全局 PostEvent）。
5. `UNCOVERED(challenge-variant)`：#119 挑战大祭司变体（蜡烛/Goop 清理）不在 #89 范围。
6. `UNCOVERED(player-death)`：Mergo 弹幕可能打死客机/主机玩家（`#314` 血量口径：上限 100、掉血不补）；玩家倒地只记录、不作为失败判据，也不据此认为演出未发生。

## 8. 依赖自检

- 无新依赖：编译走 runner 既有 csc 路径（`tests/run_real_play_probe.ps1:770-804`，输出 `build/.../RealPlayProbe.dll`）；analyzer 只用 Python 标准库（同 `tests/analyze_gorgun.py`）；不装包、不改 PATH。
- 夹具血量：#314 唯一口径 —— 只走 `RequestFixtureHealth`/`InstanceApplyFixtureHealth`（`tests/RealPlayProjectileInstance.cs`），上限 100、掉血不补；不写 `SetHealthMaximum(1000)`、不逐帧回满、不碰 `ETGM_FIXTURE_HEALTH`。
- arena：只用冻结 default 40x30（`new Admission(..., Default)`）；不改几何/roomEvents/准入旧项。
- 不改伤害、碰撞、权限、正式角色配置；死亡只经真实 `HealthHaver.ApplyDamage`；不部署正式插件；不写主树/他人 worktree。
- 共享三文件：append-only、W-SHARED-12 窗口提交、本 lane 不 `git add` 共享三文件；未开窗时 patch 存 `build/lane-89-a1/shared/` 并 `git restore`。
- 离线门（WINDOW-CLOSED 后）：① compile-only（runner，成功标志 `COMPILE-ONLY NOT-LAUNCHED` + 生成 `RealPlayProbe.dll`）；② analyzer 自测：手工构造 PASS/FAIL 收据 → 期望 exit 0/1；③ fixture/收据 schema 自检（python 或 PS 读 JSON 校验必需字段）；④ 静态自查 §4 的 10 处登记齐全（grep 计数）。
- 顺序依赖：driver(=1) → 实例记录(2) → fixture/schema(3,4) → analyzer(5) → wrapper(6) → 共享登记（窗口） → compile-only → COMMIT-READY。
- 身份口径：patchHash = `git diff --binary <base>..HEAD -- src tests` 的 sha256；rebase 后字节相同也重报六项。

## 9. nativeWindowPlan（prometheus 执行；本 lane 不触发）

- 2 个 GO，同日串行：**GO-M**（Motion 轴）、**GO-P**（Performance 轴）；每次 GO 内 3 个独立 cycle（每 cycle 一次 runner 运行、一份独立收据）。
- wrapper 方案（已批 scope）：
  `pwsh -NoProfile tests/test_boss_presentation_highpriest_native.ps1 -ProductPath <candidate>/EtgMultiplayerMod.dll -Out build/lane-89-a1/native-<stamp>-m -Seconds 90 -Repeats 3 -Observation Motion -LaunchGame`
  P 轴同参、`-Observation Performance`。候选必须 basename `EtgMultiplayerMod.dll`（runner pre-launch 限制）。
- 固定 argv（wrapper 内部）：`-ProjectileInstance boss-presentation-highpriest -ProjectileInstanceArena -ProjectileSeconds 90 -CameraView room -ProjectileObservation Motion|Performance -ProbeProfile Performance`；本 entry 不新增其它 argv。
- 回执路径：`build/lane-89-a1/native-<stamp>-{m,p}/cycle-<n>/native/{A,B}/projectile-instance.json`；`highpriest-analysis.{csv,json}`；`wrapper-result.json`（含产品 SHA256、实例记录 SHA256、argv、`measurement`）。
- 采信边界：`productAcceptance=false`、`issueClosureEligible=false`；§7 未覆盖项原样发布；缺样本/仅编译不充当通过。
- 窗口纪律：compile-only 与 native 都等 `WINDOW-CLOSED`；#297 等他人窗在跑时不申请、不抢槽、不催合并。

## 10. 收尾

原生与合并后：写 `docs/current/issue89-highpriest-evidence-20261024.md` → 删 `build/` → 删 worktree+分支 → `LANE_IDLE #89 | 任务:completed | worktree:removed | build:removed | agents:idle | in-flight:none`。
