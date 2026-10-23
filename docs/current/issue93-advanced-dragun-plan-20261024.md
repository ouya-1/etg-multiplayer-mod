# #93 高级枪龙 Advanced Dragun：定位与夹具计划（2026-10-24）

票：[#93](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/93) ｜ lane：hephaestus-93-a1 ｜ worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-93-a1` ｜ 分支：`wt/93-a1`
baseCommit：`a3c676b`（= 建 worktree 时 origin/main；#92 普通枪龙驱动已合）；src epoch=1；主树未动、产品未部署、未跑原生。
票面测试 ID：`boss-presentation/advanced-dragun-gold` + `boss-presentation/baby-dragun-associated`（docs/current/boss-presentation-discovery-20261016.md:1131-1167；两条均 `planned_not_implemented`）
本 lane 实例 ID：`boss-presentation-advanced-dragun`（`tests/projectile-instances/boss-presentation-advanced-dragun.json`）
定位文档：docs/current/issue93-advanced-dragun-locate-20261024.md（全部 file:line 与通道结论）。

## 1. 定位第一判

**tests-only；三条关闭条件各自独立 check；三个产品缺口只登记 file:line，不改 src。**

| 票面关闭条件（矩阵行） | 现有产品通道（只读核对） | 结论 |
| --- | --- | --- |
| A 幼龙合体（脱离玩家 → 变敌 → 被金化流程消费 → 高级入场 baby 替身） | 只有远端玩家环绕体可视化：`src/EtgMultiplayerCompanions.cs:598-664`（枚举 `player.orbitals` 上报相位）、`:423-487/:1787-1887`（其它端建表现副本） | 产品缺口：`UNCOVERED(product-gap:baby-dragun-merge-not-wired)`（`src/EtgMultiplayerMod.cs:2276-2281`；`src/EtgMultiplayerBossChildren.cs:59-71`） |
| B 金化换体（普通体 → Spawn 高级体 → 销毁旧体；高级入场/金化材质；不是同 ID 改色） | 新体出生/姿态/血条/镜头：`src/EtgMultiplayerMod.cs:2252-2348/:2350-2560`；`src/EtgMultiplayerWorld.cs:777-818`；0x70 `src/EtgMultiplayerBosses.cs:182-284/:427-561`；旧体移除 `src/EtgMultiplayerMod.cs:3741-3824` | 部分在位；缺口：`UNCOVERED(product-gap:advanced-dragun-children-not-mirrored)`（`src/EtgMultiplayerBossChildren.cs:59-71`）、`UNCOVERED(product-gap:client-boss-intro-gull-only)`（`src/EtgMultiplayerMod.cs:2473-2499`；`src/EtgMultiplayerBosses.cs:861-925`） |
| C 独立死亡（`AdvancedDraGunDeathController` 自己的死亡秀，不借普通 Dragun DV） | 不在 DV 资格内：`src/EtgMultiplayerBossChildren.cs:73-77`；手动死亡演出白名单无 `AdvancedDraGunDeathController`：`src/EtgMultiplayerBossDeath.cs:32-49`；移除包 flags `src/EtgMultiplayerMod.cs:3314-3315`；客机只走通用回放 `src/EtgMultiplayerMod.cs:3800-3822` | 产品缺口：`UNCOVERED(product-gap:advanced-dragun-death-show-not-replayed)` |

判定：不写 src、不申请 src 改动、不扩大允许路径。夹具在 A 侧证明原生行为、B 侧只证明产品实际镜像到的子集；缺口如上原样发布，不折进通过。

## 2. 允许路径（write_scopes）

- `tests/RealPlayBossPresentationAdvancedDragun*.cs`
- `tests/analyze_advanced_dragun*.py`
- `tests/fixtures/boss-presentation/advanced-dragun/**`
- `tests/projectile-instances/boss-presentation-advanced-dragun.json`
- `tests/test_boss_presentation_advanced_dragun_native.ps1`（本票自有 wrapper，sisyphus 预批）
- `docs/current/issue93-*`
越界即停：`src/**`、共享三文件（只按 W-SHARED 窗口 append）、其它 lane 的子目录与文件、主树、他人 worktree、正式插件目录。

## 3. write_files

| # | 文件 | 动作 | 内容 |
| --- | --- | --- | --- |
| 1 | `tests/RealPlayBossPresentationAdvancedDragun.cs` | 新增 | 驱动（`RealPlayProbe` partial，前缀 `BpAd`）：A 侧真实 prefab/真实物品/真实伤害；B 侧只读产品副本表。三段 case：`baby`→`gold`→`death`，每段 stage 行 + 两端 per-case 收据。除真实 `AcquirePassiveItemPrefabDirectly`/`MaybeConvertToGold`/`ApplyDamage` 三个原生入口外不写产品状态。 |
| 2 | `tests/projectile-instances/boss-presentation-advanced-dragun.json` | 新增 | 实例记录（schema 1 / issue 93 / test_id=advanced-dragun-gold / covered_test_ids 含 baby-dragun-associated / native_entry.admitted / script / wrapper / arena / observation / cases / 未覆盖 / 血量口径 / boundary） |
| 3 | `tests/fixtures/boss-presentation/advanced-dragun/cases.json` | 新增 | 三个 case 的 A/B cells 与独立 rules、跨端不变式、uncovered_required、argv |
| 4 | `tests/fixtures/boss-presentation/advanced-dragun/receipt.schema.json` | 新增 | 收据/证据字段契约与 invariants（fixtureHealth=100、fixtureHealthNoRefill、productAcceptance=false、issueClosureEligible=false、gap 必发） |
| 5 | `tests/fixtures/boss-presentation/advanced-dragun/README.md` | 新增 | 票面映射、判据来源（decompiled/src file:line）、未覆盖、离线门命令 |
| 6 | `tests/fixtures/boss-presentation/advanced-dragun/golden/{pass,fail-baby,fail-gold,fail-death,invalid-missing}/{input,expect}.json` | 新增 | analyzer 正负控（pass=PASS；fail-baby/fail-gold/fail-death 分别 FAIL_NATIVE；invalid-missing=INVALID） |
| 7 | `tests/analyze_advanced_dragun.py` | 新增 | 离线复算器（只用 Python 标准库）：公共头校验、按 RULES 独立重算三 case、跨端不变式、exit 0/1/2、`--self-test` |
| 8 | `tests/test_boss_presentation_advanced_dragun_native.ps1` | 新增 | wrapper（母版 `tests/templates/launch-native-template.ps1`）：身份 SHA 绑定、barrier 静态守卫、`-ValidateOnly`/`-CompileOnly`/`-Repeats`/`-BudgetSeconds`；调既有 runner（不带 `-LaunchGame` 即 compile-only）、调 analyzer；产品窗三旗 `LaunchGame/UserAuthorizedLive/SaveProtectionWaived` 全 true，并用 `tests/tools/check-launcher-binding.ps1` 出 authoritative 结论 |
| 9 | `docs/current/issue93-advanced-dragun-locate-20261024.md` | 新增 | 定位文档（已写） |
| 10 | `docs/current/issue93-advanced-dragun-plan-20261024.md` | 新增 | 本计划 |
| 11 | `docs/current/issue93-advanced-dragun-evidence-20261024.md` | 待离线门/原生后 | 交付说明（离线门实测、patchHash、未跑原生、未覆盖） |

共享登记（第二段，只出 patch，不进本 lane 的 `git add`）：见 §4。

## 4. watch_files：共享三文件 append-only（10 处，锚点 = base a3c676b；main 75fb510 未改这三文件）

| # | 文件 | 锚点（base a3c676b） | append 内容 |
| --- | --- | --- | --- |
| 1 | `tests/run_real_play_probe.ps1` | :239-241 ProjectileObservation allowlist | 数组末尾 `'boss-presentation-advanced-dragun'` |
| 2 | 同上 | :253 arena 准入 allowlist | 数组末尾 `'boss-presentation-advanced-dragun'` |
| 3 | 同上 | :616-631 源清单 foreach | 追加 `'RealPlayBossPresentationAdvancedDragun.cs',` |
| 4 | 同上 | :783-793 csc 源清单 | 追加一行 `(Join-Path $inputs 'RealPlayBossPresentationAdvancedDragun.cs')` 加行尾续行符 |
| 5 | 同上 | **:944-950「参数转发 -cin 数组」**（#84 教训硬门） | 数组末尾 `'boss-presentation-advanced-dragun'`（漏这处 ⇒ `-etgm-projectile-observation` 不转发 ⇒ Performance 窗被记成 Motion、性能轴作废） |
| 6 | 同上 | :987-1000 per-instance argv 块（ammoconda 之后） | 新块 `if ($ProjectileInstance -ceq 'boss-presentation-advanced-dragun') { ... '-etgm-boss-presentation-boss','advanced-dragun' }` |
| 7 | `tests/RealPlayProbe.cs` | :533-536 每帧派发 | 追加 2 行注释 + `if (BossPresentationAdvancedDragunMode) ObserveBossPresentationAdvancedDragunFrame();` |
| 8 | 同上 | :1883-1887 检查协程派发 | 追加 2 行 + `else if (BossPresentationAdvancedDragunMode) yield return BossPresentationAdvancedDragunChecks();` |
| 9 | `tests/RealPlayProjectileInstanceArena.cs` | :150-162 实例常量区 | `public const string BossPresentationAdvancedDragunInstanceId = "boss-presentation-advanced-dragun";` |
| 10 | 同上 | :595-610 准入表 | `new Admission(BossPresentationAdvancedDragunInstanceId, Default),` |

静态自查（patch 生成后做，compile 槽临时 apply 时复核）：
- `grep -c 'boss-presentation-advanced-dragun' tests/run_real_play_probe.ps1` **必须 = 4**（#1/#2/#5/#6；#3/#4 是文件名 `RealPlayBossPresentationAdvancedDragun.cs`，另计）；
- `grep -c 'RealPlayBossPresentationAdvancedDragun.cs' tests/run_real_play_probe.ps1` = 2（#3/#4）；
- `tests/RealPlayProbe.cs`：`BossPresentationAdvancedDragunMode` 2 处（#7/#8）；
- `tests/RealPlayProjectileInstanceArena.cs`：`BossPresentationAdvancedDragunInstanceId` 2 处（#9/#10）；
- 复用通用 `-etgm-boss-presentation-cases/-repeats`，不新增 argv 开关；
- 与 #92 的待办 W-SHARED 共用同样锚点：按 sisyphus 给的位次先后 apply；若 #92 先落，本 patch 重锚（行号顺延）后再给逐处前后行。

## 5. 验收映射（三 case 各自独立，analyzer 从 cells 重算）

一个窗口一条序列：`baby → gold → death`；两轴（Motion/Performance）各一份收据；每 check 单独成行，组通过由 analyzer 从 checks 重算。

### 5.1 case `baby`（= baby-dragun-associated N1-N3；A 侧原生，B 侧只读）
- A cells：`itemId/itemName/orbitalSpecialId/orbitalName`（运行时发现）、`acquired`、`orbitalCountBefore/After`、`passiveItemPresentBefore/After`、`playerOrbitalComponentBefore/After`、`converted`（`DraGunController.HasConvertedBaby`）、`convertedFrame`、`isEnemy`、`bulletBankEnabled`、`behaviorEnabled`、`parentIsBoss`、`parentHeartBound`、`enemyFrames`、`disposedAtGold`（gold case 回填）、`goldTriggerSource=driver`。
- B cells：`proxySeen`（`companionProxies` 中 `itemId` 命中且 `kind==2`）、`proxyFrames`、`proxyRetiredAfterDecouple`、`mergeReplaySeen=false`（预期缺口）。
- 独立 check：`hostBabyAcquiredFromRealItem`、`hostBabyDecoupled`、`hostBabyBecameEnemy`、`hostBabyParentHeartBound`、`clientBabyProxyVisible`（companion 通道）、`clientBabyMergeNotReplayed`（登记 UNCOVERED，不折进通过）。

### 5.2 case `gold`（= advanced-dragun-gold N1-N3；A 侧原生 + B 侧产品镜像）
- A cells：`goldTriggered`、`advancedSpawned`（新 actor 实例 != 旧 actor）、`advancedIsAdvanced=true`、`oldActorDestroyed`、`oldIdRetired`、`newEntryGuid`、`spawnSource=AdvancedDraGunPrefab`、`introRunningSeen`、`introCompleted`、`introClips`（`intro`/`intro_baby`/`intro_vfx`）、`bodyHiddenFrames`、`limbsHiddenFrames`、`endLimbsOn`、`cameraZoomMax/After`、`goldPreApplied`（`_CharAmount/_CrackAmount==1`，`PreGold`）、`goldAmbient`（记录）、`advancedChildParts`（高级体子精灵数量）、`roarDummyPresent`。
- B cells：`oldReplicaRemoved`、`newReplicaExists`、`newReplicaIsAdvanced`、`bossFrameBodyFrames`、`bossFrameHealthSeen`、`bossFrameZoomMax`、`advancedChildrenParts`（预期 0，登记缺口）、`introDummiesSeen=false`（预期缺口）。
- 独立 check：`hostGoldSpawnedAdvancedBody`、`hostOldBodyRetired`、`hostAdvancedIntroPlayed`、`hostGoldMaterialPreApplied`、`clientAdvancedBodyMirrored`、`clientAdvancedBossFrame`、`clientAdvancedChildrenNotMirrored`（UNCOVERED）、`clientAdvancedIntroNotReplayed`（UNCOVERED）。

### 5.3 case `death`（= advanced-dragun-gold N4-N5；A 侧原生死亡秀，B 侧只读）
- A cells：`killed`、`deadSeen`、`deathFrame`、`roarDummyDeathSeen`、`rigDeathSeen`（左右臂 Animation `DraGunLeft/RightAdvancedDeath`）、`handPredeathSeen`、`headPredeathSeen`、`headDeathSeen`、`armExplodeClips`（`arm_death_explode`/`death_shoulder_*_explode`）、`goldBodySprite`（`dragun_gold_death_body_001`）、`fadeMin`、`cameraRestored`、`pitRestored`、`bonesVfxDelta`、`epilogueUnreachable=true`（`DraGunKilled=false`/`bridgeExtended=false`，因无 placeable）、`killCamTime=16.5`（记录）。
- B cells：`deathViewSeen==0`、`retirementSeen==0`、`deathShowSeen==0`、`genericReplaySeen`（记录通用回放是否有；不判通过）。
- 独立 check：`hostAdvancedDeathShowEntry`、`hostAdvancedDeathRigPhases`、`hostAdvancedDeathFadeAndCamera`、`hostAdvancedDeathEpilogueAbsent`（如实记不可达，不折进 N4/N5 通过）、`clientAdvancedDeathShowNotReplayed`（UNCOVERED）、`clientNoDeathView`（预期缺口）。

### 5.4 公共字段
`schema/issue/testId/instanceId/role/case/status/passed/measurement/productSha256/argv/cells/checks/uncovered/unobserved/fixtureHealth=100/fixtureHealthNoRefill=true/arena*/productAcceptance=false/issueClosureEligible=false/boundary/goldTriggerSource/engagementStagedByDriver`；
`measurement` 必须等于 argv 的 `-etgm-projectile-observation`（防 #84 类错记）。

## 6. 原生免除与否及理由

**不免除**：需要原生，2 个窗口（Motion、Performance）。理由：三条判据全是运行时表现状态 —— 真实物品/环绕体/`BecomeEnemy`/`DecoupleBabyDragun`、`MaybeConvertToGold`/`ConvertToGold`/`AIActor.Spawn`/高级入场替身与金化材质、`AdvancedDraGunDeathController` 死亡秀；以及 0x70/0xAD/0xBB/0x1A/0x11 与 companion 副本的客机侧实际镜像子集，全部只在双端实机存在。
边界：本 lane 只做离线门（PS7 AST / wrapper `-ValidateOnly` / analyzer `--self-test` / fixture JSON 契约 / `-CompileOnly`）；原生由 prometheus 独占执行，本 lane 不启动游戏、不部署插件。

## 7. 依赖自检

- 无新依赖：编译走 runner 既有 csc 路径（`tests/run_real_play_probe.ps1:783-793` 追加源文件），输出 `build/.../RealPlayProbe.dll`；analyzer 只用 Python 标准库（同 `tests/analyze_dragun_receipts.py`）。
- 夹具血量：#314 唯一口径（`RequestFixtureHealth`；上限 100、掉血不补）；不写 `SetHealthMaximum(1000)`、不逐帧回满、不碰 `ETGM_FIXTURE_HEALTH`。
- arena：只用冻结 default（`new Admission(..., Default)`）；不改几何/roomEvents/旧准入项；不构造 `DraGunRoomPlaceable`/`MovingPlatform`/幼龙替身。
- 不改伤害/碰撞/权限/正式角色配置；死亡只经真实 `HealthHaver.ApplyDamage`；金化只经真实 `MaybeConvertToGold`；幼龙只经真实物品 `AcquirePassiveItemPrefabDirectly`。
- 共享三文件：append-only、W-SHARED 窗口提交、本 lane 不 `git add`；未轮到时 patch 存 `build/lane-93-a1/shared/` 并 `git restore`。
- 离线门顺序：driver → 实例记录/夹具 → analyzer → wrapper → 共享 patch → compile-only（临时 apply/还原）→ COMMIT-READY。
- 身份口径：patchHash = `git diff --binary --output=<file> <base>..HEAD -- src tests` 的 sha256（不经 PowerShell 管道）；base 写 rebase 后当时 main；三元组按 blob/LF（sha256+bytes+lines）。
- 启动器：母版 `tests/templates/launch-native-template.ps1`；三旗全 true，用 `tests/tools/check-launcher-binding.ps1` 出 authoritative 结论（extraKeys/duplicates/三旗/out 绝对/cand/etg=0）；禁止固定短 deadline，任何等待 ≥300s 或无限、每 5s 诊断行、failure 串带 `INVALID(<step>:k=v,...)`。

## 8. nativeWindowPlan（prometheus 执行；本 lane 不触发）

- 2 个 GO，串行：GO-M（Motion）、GO-P（Performance）；每 GO 内 wrapper `-Repeats 2` 各自独立 launch、独立收据目录。
- 命令形状：`pwsh -NoProfile -File tests/test_boss_presentation_advanced_dragun_native.ps1 -ProductPath <candidate>\EtgMultiplayerMod.dll -Out build/lane-93-a1/native-93-<stamp>-{m,p} -Seconds 180 -Cases all -Repeats 2 -Observation Motion|Performance -BudgetSeconds 1200`。
- 固定 argv（wrapper 内部，经 runner 转发）：`-ProjectileInstance boss-presentation-advanced-dragun -ProjectileInstanceArena true -ProjectileSeconds 180 -ProjectileObservation Motion|Performance -ProjectileFrameRate 60 -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 900 -BossPresentationCases all -BossPresentationRepeats 1`。
- 回执路径：`native-r<k>/native/{A,B}/advanced-dragun-evidence.json` + `receipts/receipt-<case>.json`；`analysis/summary.json|csv`；wrapper `result.json`（含产品/实例/驱动/analyzer SHA 与 argv）。
- 采信边界：`productAcceptance=false`、`issueClosureEligible=false`；§3 的三个产品缺口与 §1 的 fixture 边界原样发布；缺样本/仅编译不充当通过。

## 9. 收尾

离线门 + COMMIT-READY → 等签章/合并 → W-SHARED 第二段 → 等 native → 证据包 `docs/current/issue93-advanced-dragun-evidence-20261024.md` → 删 `build/` → 删 worktree+分支 → `LANE_IDLE #93 | 任务:completed | worktree:removed | build:removed | agents:idle | in-flight:none`。
