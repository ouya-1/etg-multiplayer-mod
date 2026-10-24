# #89 大祭司 High Priest：证据回执（native_status=FAIL_NATIVE；票面判定：卡住了）

- lane：hephaestus-89-a1 | worktree：`<game>/etgm-89-a1` | 分支 `wt/89-a1` | src epoch=1
- 测试 ID：`boss-presentation/high-priest-normal` | 实例：`boss-presentation-highpriest`
- 段2 追加修正（同属本 lane）：`entry.introCompleted` 别名（分析器读该键）、head/amulet 晚解析（prefab 的 head 动画器可能晚于 Awake 赋值）。
- 定位第一判：**无 src 实现缺口**（0xAD 头部/项链镜像与 0xB8 黑房通道均已存在）⇒ 本 lane 为 tests-only，src 零改动。
- 产品验收：`productAcceptance=false`；`issueClosureEligible=false`。本文件所有行都是证据位，不是通过。

## 1. 身份

| 项 | 值 |
|---|---|
| 计划 | docs/current/issue89-highpriest-plan-20261024.md（blob sha256 `484ebaea125393b5b0cc48665a86b4d459e95e1a8e4ab070ef26922127086745` / 19046 B / 156 行） |
| 驱动 | tests/RealPlayBossPresentationHighpriest.cs（**2202 行**，sha256 `c23bdf403bcc68ff935b30b40720dff6ae9d2f9800974a7379da0eda7333f24f`；含 introCompleted 别名、head/amulet/shadow 晚解析、`writeRead` 写读自检、Mergo 泵/血量 gate 诊断、gate 未触发 UNCOVERED 分支） |
| 分析器 | tests/analyze_highpriest.py（**413 行**，sha256 `5299623162750db259e238456c6dc0f99929fa7f687092c4c9a73ecb4e281f5c`；`resolve_role_dir` 布局兜底、`writeRead` 断言、shadow 三方判据、gate/health 判据；含 `--expect-observation`） |
| 实例记录 | tests/projectile-instances/boss-presentation-highpriest.json |
| 夹具 | tests/fixtures/boss-presentation/highpriest/case.json + receipt.schema.json |
| wrapper | tests/test_boss_presentation_highpriest_native.ps1（**185 行**，sha256 `1757d355879888f9a4bf3155db70ed88994a53d3b1c687e9f841742c122d9c94`；身份绑定 / Repeats / CompileOnly / ValidateOnly / analyzer / `runnerArgv`+`requiredLaunchArgv`；授权委派给 runner） |
| 第一段提交 | `816c0c9`（已 ff 合并；patchHash `7565d911dd62cdb177ab988210abe95fd70b41f8e7239c835f4ddc9c9c423982` / 160072 B，base `6bb6385`） |
| 第二段（登记） | 待 W-SHARED-12：patch `5bf5ef34ffbb0df54aac2503ee60efab3c9fc359bd32bd9e240915254e5c8cb1` / 98 行 / 20015 B（base `329ac58`，10 处插入，apply-check=0） |
| 候选 DLL | 编译期 `multiplayer_mod/build/EtgMultiplayerMod.dll` sha256 `3A77179C…` / 4365824 B；**原生窗口**候选 `multiplayer_mod/local/issue4-20261024-051812063-3b802902/EtgMultiplayerMod.dll` sha256 `4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001` |

## 2. 离线门（已执行；原生门未跑）

| 门 | 命令 | 结果 |
|---|---|---|
| 真实 runner compile-only | 本 lane worktree 临时 apply 登记 patch → `test_boss_presentation_highpriest_native.ps1 -CompileOnly`（不带 -LaunchGame）→ `git checkout --` 还原 | **PASS**：`COMPILE-ONLY NOT-LAUNCHED`，RealPlayProbe.dll **4669952 B**，sha256 `caf2c082fc9d0a1b0b0549b69b31b73b387b1b57518297ac4640551d942b0dc2`（base `329ac58`） |
| 编译期失败（已修） | 首次 compile-only | `RealPlayBossPresentationHighpriest.cs(750,54): error CS0103 当前上下文中不存在名称 ActiveEnemyType` → 该枚举是 `RoomHandler.ActiveEnemyType`（嵌套），已修 |
| python 语法 | `python -m py_compile tests/analyze_highpriest.py` | 0 |
| 夹具/实例记录契约 | JSON 解析 + 断言（schema/issue_id/native_entry.script/wrapper/test_id 交叉一致） | 0 |
| 分析器正负控 | 合成 A/B 收据：PASS 形状 → 期望 0；B 端 measurement=Performance（A=Motion）→ 期望 1 | **PASS**：`PASS_OFFLINE` exit 0 / `FAIL_NATIVE(measurement-mismatch)` exit 1 |
| 收据写读往返自检 | 驱动写 `projectile-instance.json` → 用同进程 FullSerializer 解析回来 → 逐列表比对 written/read 计数并落进收据 `readback`（A 侧要求 checks/darkness.callRows/head.spriteIds/amulet.spriteIds 全部非空且相等；不等 ⇒ `harnessFailed=true` ⇒ `FAIL_HARNESS`，绝不静默通过） | 实现于 tests/RealPlayBossPresentationHighpriest.cs（`BossPresentationHighpriestVerifyReceiptReadback`） |
| wrapper 授权委派 | 补齐三旗（`LaunchGame` + `UserAuthorizedLive` + `SaveProtectionWaived`），形状同 tests/test_bossintro_gull_native.ps1:242-244；缺旗时 fail-closed 抛错（不落到 `NATIVE_STORAGE_ISOLATION_UNVERIFIED`）；`-ValidateOnly` 输出 `authorizationDelegated=true`；授权判据仍由 runner 的 `Assert-ProbeLaunchMode` 执行 | 静态解析 `PS-PARSE-OK`；compile-only 与原生由后续窗口复核 |
| compile-only（收官） | `test_boss_presentation_highpriest_native.ps1 -ProductPath <cand> -Out build/lane-89-a1/compile-10 -CompileOnly`（不带 -LaunchGame） | **PASS**：exit 0、`error CS` 0、日志含 `COMPILE-ONLY NOT LAUNCHED`；RealPlayProbe.dll 5,112,320 B sha256 `1fbd1af4004573ff565ddd8b46ec53f2d084c94a26abc30a5357da8238ba91d5` |
| `writeRead` 断言（收官） | 驱动逐列表写读回比 + analyzer 断言 | A 4781/4781 frames、17/17 checks、4/4 groups；B 4778/4778、10/10、4/4；`ok=true`（三 cycle 同） |
| wrapper 语法/绑定 | PowerShell AST 解析 + `-ValidateOnly` 实跑 | PASS：`PS-PARSE-OK`，`VALIDATED_NOT_RUN` / `authorizationDelegated=true` / exit 0。**注意**：`Split-Path -LiteralPath … -Parent` 是非法组合（Split-Path 两参数分属互斥参数集，运行期报 AmbiguousParameterSet），已改为 `[IO.Path]::GetDirectoryName` |

## 3. 验收映射（票面 → 收据字段）

| 票面要求 | 证据字段（receipt） | 判据 |
|---|---|---|
| 头部与项链分别记录 | `head` 与 `amulet` 两块（`present`/`sprite`/`collection`/`clips`/`spriteIds`/`rows`），B 端 `children.head` / `children.amulet` 各自帧集合 | 两块都存在、各自 `spriteIds` ≥2、B 的帧集合 ⊆ A 的集合、稳定路径 `$etgm-high-priest/head/` 与 `$etgm-high-priest/amulet/` 都要出现 |
| 黑房：战斗进入 | `darkness.combatEnterFrame` | ≥0 且最早 |
| 黑房：转阶段进出 | `darkness.phaseExitFrame` / `phaseEnterFrame` | 两个独立时刻，`phaseExit < phaseEnter` |
| 黑房：清房黑暗复原 | `darkness.clearRestoreFrame` + `preDeathEndFrame` | 最晚；`preDeathEndFrame` 必须由原生 `OnActorPreDeath` 路径产生（若走了兜底则记 `clearRestoreForced=true` 且判据失败） |
| 四时刻不合并 | 四个 frame 值 | 四个都 ≥0 且严格递增、互不相等 |
| 消失/返回=攻击子状态 | `mergo.attackSubState` + `renderersOffFrame`/`renderersOnFrame` + `introViolationFrames` | 同一次攻击内向消失并返回、`introViolationFrames=0`、`introReplayedOnVanish=false` |
| 「黑房恢复已存在」≠ 整演出通过 | `checks`/结论分组 + `uncovered` | 只有全部组通过且无 unobserved 才 PASS；`UNCOVERED(product-gap:client-boss-intro-gull-only)` 永不计入通过 |
| 客机一致 | B 端 `replica`/`children`/`roomState` + 交叉校验 | B 看到复制体、头部/项链路径、黑房进入与复原；A/B `measurement` 一致（`--expect-observation`） |

## 4. 原生窗口（已跑：w1/w2/w3，逐窗见 §4b/§7；executor=prometheus）

- 2 GO = 2 窗：Motion 与 Performance 各一窗，每窗 `-Repeats 3` 独立周期。
- argv：`-ProjectileInstance boss-presentation-highpriest -ProjectileInstanceArena true -ProjectileSeconds 90 -CameraView room -ProjectileObservation <Motion|Performance> -TimeoutSeconds 600`。
- 收据：`cycle-<n>/native/<role>/projectile-instance.json`；分析器：`python tests/analyze_highpriest.py <outRoot> --expect-observation <Motion|Performance> --csv ... --json ...`。
- 期望 wall clock：3–6 min/窗。

## 4b. w1（nonce `gob3e7`）诊断与修复

窗口 `build/lane-89-a1/native-89-motion-w1-gob3e7` 三轮 A/B 均未通过；按 Lead 裁定记夹具缺陷，不记产品 FAIL_NATIVE。诊断与修复（全部在测试侧，src 零改动）：

| 观察 | 根因 | 修复 |
|---|---|---|
| A `binding.shadow=false`、B `shadow=true` 不一致（同 prefab `6c43fddf…`） | `ShadowObject` 由 `GameActor.CreateShadow` 赋值（decompiled/GameActor.cs:1080-1145），晚于 Awake/Start；Spawn 帧读到 null 就冻结为 false；B 端原为无条件 `true`（未观测） | A 每帧晚解析 `ShadowObject`；B 从 `enemyStates` 的 replica actor 读真实 `ShadowObject`（收据 `replica.actorSeen`/`replica.shadow`）；analyzer 增 `FAIL_NATIVE(authority-shadow-missing / client-replica-actor-missing / client-shadow-missing)` |
| A 三轮 `FAIL_HARNESS receipt readback failed`（A 1,057,341 B > B 931,846 B） | 必填口径把 `darkness.callRows>0` 当写读自检必填；callRows 只有在黑房触发后才非空，而本轮黑房从未触发（callRows=0）；实际写读完全一致（checks 17/17、headIds 21/21、amuletIds 21/21、paths 0/0） | 必填只保留 writer-owned 列表（`checks`、A 侧 `head.spriteIds`/`amulet.spriteIds`）；`callRows`/B 侧 paths 的空值交 analyzer 判 `FAIL_NATIVE`；`detail` 带列表名与 written/read 计数 |
| `mergo.statesSeen=[Idle]`、`attackStarts=0`、`updates=0`、`combatEnter=-1`（60s 无攻击） | **血量阈值驱动**：`BasicAttackBehavior.IsReady` 在 `HealthThresholds.Length>0 && m_healthThresholdCredits<=0` 时 false（decompiled/BasicAttackBehavior.cs:235），credits 仅在 Upkeep 中血量跨阈值时累加（:179-188）；满血泵 Update 永远就绪不了 | 泵内 1Hz 记录 gate 快照（cooldown/credits/thresholds/health/enemies/LOS/group/usages）到 `mergo.gateRows/gateFirst/gateLast`；就绪前按下一授权阈值把 boss 打到阈值下方（`DamageCategory.Unstoppable`，记 `mergo.healthGateDamageCount/Total`）；`clearRestoreFrame` 仅在真见过黑房后发布 |
| 布局争议（第五种约定） | 我的 `<out>/cycle-N/<role>` 中 `<run>=<out>/cycle-N`，收据位于 `<run>/<role>` | 即 canonical direct；analyzer `resolve_role_dir` direct→native 兜底并支持单 run 根；wrapper 收据检查 direct 优先；合成收据 direct-single / direct-cycles / nested-cycles 三布局均 `PASS_OFFLINE` |
| argv 回显只有 7 token | 三旗未写进 wrapper-result | 增 `runnerArgv`（原生时含 `-LaunchGame -UserAuthorizedLive -SaveProtectionWaived`）与 `-ValidateOnly` 的 `requiredLaunchArgv` |

### 4b-补记（w2，nonce gob3eb）

w2 三轮 A/B：readback 全部 `listsOk=true`（口径修复生效）、A `binding.shadow=true` 且 B `replica.actorSeen/shadow=true`（shadow 修复生效）；但 `mergo.updates=0`、`statesSeen=[Idle]`、`gateRows` 为空、`healthGateDamageCount=0`、`combatEnter=-1`。

**更正 w1 的根因判断**：`BossPresentationHighpriestPumpMergo()` 在 w1/w2 都没有任何调用点（`BossPresentationHighpriestObserveAuthority` 只调用了 `SampleMergo`），泵从未执行——不是（至少不只是）血量阈值阻塞。修复：在 stage=`mergo`/`mergo2` 分支先调 `PumpMergo()` 再 `SampleMergo()`（`tests/RealPlayBossPresentationHighpriest.cs`，泵调用点 1 处，驱动 2134 行 sha256 `3a674822281bd8a650c627c857fadc975181d04cda72d1d7b0f5602f21ae1d45`）。血量阈值推进与 gate 快照保留，作为泵运行后的就绪诊断；其真实性由下一轮 `mergo.gateRows` 决定，不预先宣称。

修复后离线门：py_compile=0；wrapper `PS-PARSE-OK`；`-ValidateOnly` exit 0；compile-only（`build/lane-89-a1/compile-6`）**COMPILE_OK**、error CS 0、RealPlayProbe.dll 5,110,784 B sha256 `2382e1ee5a6e35e5f095168125977c320b2c98a89f1c73a890b67c5dee2556c3`；w1 的 A/B 收据仍作为失败记录保留在 `build/lane-89-a1/native-89-motion-w1-gob3e7`，不作为通过证据。

## 7. 收官判定（w3，nonce gob3f2，executor=prometheus）

**票面判定：卡住了**（本批最后一窗完成，不再追加窗口）。`productAcceptance=false`；`issueClosureEligible=false`。

### 7.1 四行判定

| 层 | 判定 |
|---|---|
| 机器层 | **FAIL_NATIVE 6 条** = 3×`FAIL_NATIVE(death-clear)`（A 三 cycle：death `7527`/`7487`/`7543`，`roomCleared=-1`）+ 3×配套 `FAIL_NATIVE(status)`；analyzer exit 1、cycles=3、receipts=6、checks=81、uncovered=0 |
| 产品层 | **无评级 / 待正控**（B 全零与 A `death-clear` 均未证明是产品行为，见 7.3/7.4） |
| 性能轴 | `UNCOVERED(performance-axis:not-run-this-batch)`（本批只跑 Motion） |
| 部署 | 未部署（本地候选加载；未发布、未替换正式插件） |

### 7.2 已达成

- `writeRead` 恢复：A 4781/4781 frames、17/17 checks、4/4 groups；B 4778/4778、10/10、4/4；`ok=true`（三 cycle 同）。
- Mergo 泵生效：A `updates=2`、`attackStarts=2`、`attackEnds=1`、六态完整（OutAnim→Fading→Firing→Unfading→InAnim→Idle）；`renderersOff 5978 → renderersOn 6591`；`shadowAlpha 0.0→1.0`；`continuousFrames=893`、`fireFrames=492`。
- 黑暗完整观察：A `darkSeen=true`、`combatEnter=5978`、`phaseExit=6530`、`phaseEnter=7465`、`clearRestore=7577`、`preDeathEnd=7577`（`explicit=true`、`forced=false`）；B 侧产品表也生效（`replica.darkFrame=3566`、`darkCleared=true`、`clearFrame=4118`）。

### 7.3 B 侧「全零」= 仪器作用域，不是产品缺口（正控）

- 分发即作用域：`tests/RealPlayBossPresentationHighpriest.cs:477-478` 只在 A 调 `ObserveAuthority()`、B 只调 `ObserveReplica()`；`mergo.*` 由 A 的 `PumpMergo()` 写，`darkness.combatEnter*/phase*` 由 A 进程内的 `BecomeTerrifyingDarkRoom`/`EndTerrifyingDarkRoom` postfix 写（`:303`/`:312`）。
- B 的接线正控**在数据里已经动了**：B 收据 `replica.darkFrame=3566`、`darkCleared=true`、`clearFrame=4118`、`replica.actorSeen=true`、`replica.shadow=true`；B 10 条 check 全 PASS，其中含「client applied the Mergo black room the authority published」「client restored the lighting after the black room ended」。⇒ 客机确实收到并应用了黑房，B 的 0/`-1` 只是仅属权威侧的计数器。
- 结论：**不把「A 有 B 零」写成产品缺口**。更强的「喂合成表行」正控需新窗口（本轮无窗口），列为剩余缺陷 1。

### 7.4 A 侧 `death-clear`：量具未定性（不判产品缺口）

- 收据：`death=7527`、`clearObservedFrame=9986`（死亡后仍观察 ≈1459 帧 ≈24s）、`activeEnemiesAfterDeath=1`、`actorDestroyedFrame=-1`、`roomCleared=-1`。
- 量具是 `room.GetActiveEnemiesCount(All)==0`；原生 `decompiled/AIActor.cs:1456-1463` 中 `bool flag = !healthHaver.IsBoss` ⇒ boss 跳过 `ParentRoom.DeregisterEnemy(this)`，boss 尸体/注册可能本就不归零，清房由 boss 专用路径或 `RoomHandler` 其它信号给出。⇒ **24s 观察窗内未清房，既可能是产品未清，也可能是量具对 boss 不成立**，未区分；`src/EtgMultiplayerBosses.cs` 只做 boss 血条注册（`:52-58`、`:927-956`），无死亡→清房链可指认。
- 结论：`UNCOVERED(death-clear:量具与产品未区分)`，待新窗口用 `room.IsSealed` / `HasEverBeenCleared` / `GameManager` 原生清房信号复验。

### 7.5 剩余缺陷（5 条）

1. B 侧加强正控未做（需注入合成 0xBB/0xAD 表行；本轮无窗口）。
2. A `death-clear` 定性未完成（量具 vs 产品未区分，见 7.4）。
3. health gate 未武装：`healthThresholds=[]`、`healthGateDamageCount=0`、`health=1.000`（`gateRows` 显示 cooldown 递减、`credits=0`、`used=1/2`）。
4. `UNCOVERED(fixture:mergo-gate-not-reached)` 未发射（analyzer `uncovered=0`/`incomplete=0`；12 条 `gateRows` 只作数据）。
5. `writeRead` 跨角色差异未确认：A 17 checks vs B 10 checks（各角色内部 `ok=true`，跨角色无判据）。

### 7.6 收据/存档/清理

| 项 | 值 |
|---|---|
| 回执 | `build/lane-89-a1/receipt-native-89-motion-w3.json` sha256 `CDC9B50D6750EFE67F91F5511F19EE255967F2C62F4A76CB613F04F3BDDBEAF57` |
| wrapper-result | `5ACB08483E14B1251BB21AF8241E27D85F373315C1E63A9CC855C2343A321F5C`（3682 B） |
| 分析器 json/csv | `A27A0E764AAB940FC3E55348EB6B9735C40022CC0AE40B115EAC224A098F2A84`（1165 B）/ `E589112E0A31CE6AB2E0F30A4AED0F0DDFC9071FCC9057DCCEF99BC94CA72ED8` |
| 6 份 cycle 收据 | A `73EAD6CA…`(c1)、`44E38CF8…`(c2)、`6A2C382B…`(c3)；B `2DF4B081…`(c1)、`C8C09D2D…`(c2)、`354FF48A…`(c3) |
| 新存档基线 | `SlotA.save` sha256 `D7865F7682CE46484E79B50CBA620C0368A7C1A949923EFDEB6483F76F1CB533` 未变；差分 unchanged 76 / changed 0 / added 6 / removed 6（仅 Unity Analytics 轮转） |
| 清理 | `build/lane-89-a1` **829,532,263 B / 4,386 文件 → 17,585,687 B / 65 文件**（省 811,946,576 B）；w3 out 收窗后 5,321,425 B / 9 文件（原 175,236,774 B / 1,038，prometheus 已 prune）；w1/w2 各留 9 件（6 收据+wrapper+analysis）；compile 树与 save 副本已删、manifest 保留 |

## 5. 回填清单（结果见 §7）

- `native_status`：not_run → PASS_NATIVE / FAIL_NATIVE / INVALID(分类)（两窗分别记）。
- 每周期 A/B 收据 SHA256、分析器 json 的 `checks/failed/incomplete`、实际 argv、运行时候选 DLL SHA256。
- 未覆盖行（收据与本文一致）：`UNCOVERED(product-gap:client-boss-intro-gull-only)`、`UNCOVERED(client-cleared-room-reconcile-not-attributed)`、`UNCOVERED(arena-trigger-route)`、`UNCOVERED(native-audio)`、`UNCOVERED(challenge-variant #119)`、`UNCOVERED(player-death)`。
- 明确不做：票面评论/标签、关闭 Issue、产品验收结论、改 src。

## 6. 清理

- 本 lane 收尾：删除 worktree `etgm-89-a1` 与分支 `wt/89-a1`，删除 `build/lane-89-a1/` 全部临时物（含 compile-1/2/3、analyzer-selftest、selftest、commit-ready、shared patch 备份）；不删除 `build/native-*`（属 prometheus 窗口产物）。
