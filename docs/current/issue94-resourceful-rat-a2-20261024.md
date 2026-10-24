# #94 资源丰富的鼠王 Resourceful Rat（一阶段）— a2 lane 定位与离线证据（2026-10-24）

- 票：#94；实例：`boss-presentation-rat`；测试：`boss-presentation/rat-phase-one`
- lane：hephaestus-94-a2；worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-94-a2`（分支 `wt/94-a2`）
- base：`ecfa878`（= origin/main，w2 起点；`7718bc9` 之后 main 又前进 `ad07106`/`ecfa878` 两提交，均不触碰本 lane 文件。a1 证据在 `main:build/lane-94-a1/`，两段代码 `c0d013c`/`3edd1e3` 已合入）
- 状态：**w1 已跑（INVALID，11 项 analyzer failures，全部定位为夹具缺陷）；w2 FIX-READY 完成，等 compile 槽与最后一窗 Motion**；`productAcceptance=false`、`issueClosureEligible=false`
- 预算：本票只有两窗（w1 已用，w2 为最后一次）；w2 不今天跑，由 sisyphus 下批排期。

## 1. 定位结论：a1 的共享登记缺了 C# admission 表（窗口必死的根因）

a1 的 `compile-receipt-94-a1.json` 与 evidence 文档声称「fixture arena 白名单追加 boss-presentation-rat」，但
`git show --stat 3edd1e3` 只有 `tests/RealPlayProbe.cs`（+6）与 `tests/run_real_play_probe.ps1`（+16/-4）两个文件；
**`tests/RealPlayProjectileInstanceArena.cs` 的 `ProjectileInstanceArenaPlan.Admissions` 里没有 rat**。

- runner 侧白名单已含 rat：`tests/run_real_play_probe.ps1:240/:253/:961/:1007`（所以离线 CLI 校验能过）；
- 运行时 C# 表没有 rat：`tests/RealPlayProjectileInstanceArena.cs:527-627`（a1 起点 `Admissions`，无 `boss-presentation-rat`）；
- probe 启动边界 `tests/RealPlayProbe.cs:131-143`：`-etgm-projectile-arena true` 且 `AdmitsRequest(...)=false` ⇒ 写
  `instance-startup-failure.txt` 并 `Environment.Exit(86)`。窗口会在 <10 秒内以 `EXIT_CODE A: 86` 判 INVALID，
  一帧夹具数据都拿不到——这正是本票「有夹具、零数据」的第二层原因。
- 修法（W-SHARED）：只加 const + `Admission(Default)`。补丁 `build/lane-94-a2/w-shared-94-a2.patch`
  （2079 B / 25 行，sha256 `7E1A7ACD85BF87BC04DE14CB79D086A2FBED5BF1499C9AEF4A6AAB8888DABA4B`，`git apply --check` 对 b966a93 通过）；
  已由 sisyphus 以 **`7718bc9`** 落 main（`tests/RealPlayProjectileInstanceArena.cs` +7 行：const 在 :168、Admission 在 :624）。
- 防回归：新 wrapper 的 `-ValidateOnly` 在树里缺 const 或缺 Admission 行时直接
  `INVALID(shared:arena-admission-missing)`，GO 漏不过去。

## 2. a2 交付文件

| 文件 | 作用 | 本 lane 变更 |
| --- | --- | --- |
| `tests/test_boss_presentation_rat_native.ps1` | 原生 wrapper：身份绑定 + 布局预演 + 三旗委派 + runner 调用 + analyzer 复算 | 新增 |
| `tests/analyze_rat_receipts.py` | 离线复算器：`--self-test`/`--offline`/`--run`，新增 `--expect-observation` | 空见证 FI-015、轴校验、别名族裁切；自测控制 8→11（新增 `clip-alias-run-dodge`、`killcam-absent`、`text-empty-source-empty`） |
| `tests/RealPlayBossPresentationRatChecks.cs` | 窗口/case/收据/评估 | `okBasis`；pitfall/frames 空见证 UNOBSERVED；w2：别名匹配、pitfall 采样时刻、文本采样时序、B 正控、killcam 条件判定 |
| `tests/RealPlayBossPresentationRatCase.cs` | 夹具主体 | w2：文本源诊断、宿主正控、客户端正控、副本仪器位移、staged inert BossKillCam |
| 共享三文件 | RealPlayProbe.cs / RealPlayProjectileInstanceArena.cs / run_real_play_probe.ps1 | 只登记（前者已合入）；arena 由 `7718bc9` 补齐 |

## 3. wrapper 参数与 GO 口径（一窗一轴）

- `-ProductPath`（必填）、`-Out`（必填，绝对、build 子目录、全新）、`-Cases`（默认 `dialogue,burrow`；
  只允许 `dialogue|burrow|mech-transition`）、`-Seconds 180`、`-Observation Motion`、`-TimeoutSeconds 900`、
  `-BudgetSeconds 1200`、`-CompileOnly`、`-ValidateOnly`。
- 产品窗 wrapper 对 runner 逐字发 `-LaunchGame -UserAuthorizedLive -SaveProtectionWaived`；runner 写
  `<out>/live-authorization.json`（`nativeIsolationVerified=false`、`saveProtectionWaived=true`），wrapper 原样保留，
  **豁免 ≠ 隔离成立**。
- 收据布局 canonical direct：`<out>/<role>/projectile-instance.json`、`<out>/<role>/receipts/cycle-1/<case>.json`；
  analyzer `resolve_role_dir` direct 优先、legacy `native/<role>` 仅兜底（wrapper 会把 fallback 记进 `nativeFallback`）。
- 本窗建议 case = `dialogue,burrow`（a1 的 W1）。`mech-transition` 的 `MetalGearRatIntroDoer.Init` 是 harness 前置，
  同窗失败会让整窗 `harnessFailed` → INVALID，一窗预算下不绑；该轴按 UNCOVERED 记录。

## 4. 离线门（本 lane 已跑）

| 门 | 命令 | 结果 |
| --- | --- | --- |
| analyzer 自测 | `python tests/analyze_rat_receipts.py --self-test` | `controls=11 ok=True`：pass / clip-alias-run-dodge→PASS / killcam-absent→INVALID / text-empty-source-empty→INVALID / fail-dialogue / fail-burrow / fail-transition→FAIL_NATIVE / missing-case→INVALID / client-zero-is-evidence→PASS / empty-witness-performance→INVALID / pitfall-unobserved→INVALID |
| analyzer 契约 | `python tests/analyze_rat_receipts.py --offline` | `RAT-OFFLINE problems=0` |
| wrapper ValidateOnly | `pwsh -NoProfile -File tests/test_boss_presentation_rat_native.ps1 -ProductPath <cand> -Out build/lane-94-a2/validate-only-a2-w2 -ValidateOnly` | exit 0，`VALIDATION_OK`；只写 `%TEMP%\\rat-validate-d41c0054e5904b92acc2c5664daac875.json`，**Out 未创建**；布局预演 runnerDirect/analyzerDirect/analyzerNativeFallback/driverWritesRoleOutput/probeOutputIsRoleDir 全 true；`fixtureGuard required=14 forbidden=7 id0SentinelOk=true`；`arenaAdmission.admitted=true` |
| wrapper 静态守卫（fixture） | 同上 ValidateOnly 内 | 驱动文本 14 项必需串仍在（含 6 条 `UNCOVERED(...)` 与 `writeReadBack`），7 项禁用串 0 命中，id0 sentinel 规约未破 |
| compile-only | `pwsh -NoProfile -File tests/test_boss_presentation_rat_native.ps1 -ProductPath <cand> -Out build/lane-94-a2/compile-94-a2-w2-20261024034437 -CompileOnly -Cases dialogue,burrow -Observation Motion -Seconds 180 -TimeoutSeconds 900 -BudgetSeconds 1200` | exit 0，`status=COMPILE_OK`、`compileOnly=true`、`launchRequested=false`、`runnerExit=0`、`COMPILE-ONLY NOT-LAUNCHED`、**error CS=0**；`RealPlayProbe.dll` sha256 `C6D16AF44E4A9664FADF9D9E422D39BC0E196DA1164DAAA2BF177A5FFAE708D1`，5,157,376 B（A/B/根三份一致）。首跑在 `c62e16d` 上被 `CS1626`（client 正控的 `yield` 落在 try/catch 内）证伪，已由 `2f403d7` 修（wait 移出 try），复跑通过 |
| go_precheck | `pwsh -NoProfile -File tools/go_precheck.ps1 -Out build/lane-94-a2/go-precheck-out-w2b -Candidate <cand> -CandidateSha 4B41…1001 -Wrapper tests/test_boss_presentation_rat_native.ps1 -PatchBase ecfa878 -PatchHead HEAD -PatchExpectSha A86834DE454E1315C2B412749F1B3EA8E6DC620B59C4D5314A1E76C87C3C666C -PatchExpectBytes 45636 -FileShaMap build/lane-94-a2/go-filesha-w2.json -Json` | `status=PASS failures=[]`；patchHash `A86834DE…C666C`/45,636 B；7 文件 sha 全 match；out 新鲜 |

wrapper sha256：`16A8E5F3BE1AFEDAC20B7D0E817DC446EF96F8E47D7023E1D20A78E2C7098D09`（24822 B，本 lane 未改）。

## 5. w1 窗口结果与 w2 修复（FIX-READY）

w1 窗口（prometheus 执行，main 树 `build/lane-94-a2/native-w1-motion-gob3f3`）：机器层健康，A/B 各 19.7 s、无 startup-failure、无 exit 86；
analyzer 原文 `verdict=FAIL_NATIVE failures=11`。证据边界：窗口结束后 A/B 目录与逐 case 收据 JSON 在复核前已被清理（保留
`wrapper-result.json`、`result.json`、`live-authorization.json`、`network-result.json`、`process-finalization.json`、`source-hashes.json`、
`rat-analysis.json/.txt` 与 prometheus 汇总收据 `receipt-native-94-motion-w1.json`），因此 w2 前逐条从源码定位根因，不重跑猜。

| # | w1 failure | 根因（file:line） | w2 修法 | 定性 |
| --- | --- | --- | --- | --- |
| 1 | `A burrow` clip 序列缺 `move`/`dodge` | 原生请求 legacy 名（`decompiled/ResourcefulRatDeathController.cs:37/:51/:59`），本构建 animator 解析成 `run_left`/`dodge_left` | analyzer 与 driver 同时按别名族匹配 `move∈{move,run_*,walk_*}`、`dodge∈{dodge,dodge_*,roll_*}`、`pitfall∈{pitfall}`；fixture 不改 clip 名 | 规则（非产品缺口） |
| 2 | `A burrow` pitfall 16→16 | w1 在 `RealPlayBossPresentationRatChecks.cs:399`（旧行号）采样 before，早于夹具挂 RoomController 的 LateStart；`LateStart` 的 `EnablePitfalls(false)` 才把 `fallingPrevented` 置 true（`decompiled/ResourcefulRatBossRoomController.cs:40/:86-97`） | 采样移到 late-start 等待之后、`ApplyDamage` 之前；**before=16 是未接线基线，不是产品没开坑** | 夹具时序 |
| 3 | `A dialogue` text=- | 驱动首帧就按 advance（旧 `boxNow && frame-lastRequestFrame>12`，初值 -100）；intro 用 `ShowTextBox(instant:false)`，该路径先把 mesh 置空（`decompiled/TextBoxManager.cs:606-615`）再由 reveal 协程在 0.06 s 缩放后填字（`:366-412`），盒在填字前被清 | 等采样到非空 text 或 90 帧 grace 再按；并新增文本源诊断（语言/期望 key/各候选解析）与宿主正控（自建 TextBox 读回） | **夹具时序，不是产品缺口** |
| 4 | 跨角色 `text -` / 缺 move / 缺 dodge / pitfall 16→16 / BossKillCam 0.5 unseen | 同上 1-3；BossKillCam 见 #5 | 同 1-3；BossKillCam 见 #5 | 夹具 |
| 5 | BossKillCam countdown 0.5 unseen | arena 是 entrance room，没有 `BossKillCam` 对象；原生调用被 `Object.FindObjectOfType<BossKillCam>()` 判空挡住（`decompiled/ResourcefulRatDeathController.cs:62-66`） | w2 在 burrow 前 staged 一个 **inert** `BossKillCam`（`m_isRunning=false`，`decompiled/BossKillCam.cs:140-145` 立即 return），让原生真实分支执行；staging 失败则记 UNOBSERVED/INCOMPLETE，不判 FAIL | 夹具预置 |

w2 另加的两项运行时正控（sisyphus 允许留批后，已实现且可降级：失败不判产品）：

- B 侧合成 TextBox 正控：B 在 dialogue 阶段自建一次 `TextBoxManager.ShowTextBox`，通过同一个 `ExtantTextBoxCount` 采样证明「客机 textboxMax=0」不是仪器不动；
  合成盒不计入 `ratClientTextboxMax`（证据仍是 0）。
- B 侧副本仪器位移：`replicaInstrumentMoved` 依据副本行记录到真实 clip 变化或 goneFrame 判定。

### w1 未变的口径（票面声明）

- `-1` / `frames=0` / 缺回执 / no-checks：维持 **FI-015**——权威端空见证记 UNOBSERVED/INCOMPLETE（analyzer→INVALID），不判 FAIL_NATIVE；
  客机 0/空只作证据（analyzer 自测 `client-zero-is-evidence` = PASS）。
- **本夹具用 UNCOVERED 承载缺测，不用 UNOBSERVED 标记**：缺测/未覆盖项写在 `uncovered[]` 的 `UNCOVERED(...)` 行（如 `product-gap:rat-intro-dialogue`、
  `fixture:pitfall-physics`、`cell:rat-dialogue-mouth-animation`）；`unobserved[]` 只承载「本轮没采到、需下轮补」的仪器事实，不冒充 PASS。

## 6. 五项快判（本 fixture 的口径）

1. **0 是合法 id**：副本 id 只用 `-1` 作 sentinel（`RealPlayBossPresentationRatCase.cs:642/:648-658`），没有 `!=0`/`>0` 身份判空；
   wrapper 静态守卫把 `id > 0`/`id != 0` 回归列为 INVALID（`fixtureGuard.id0SentinelOk`）。
2. **writeRead 式样**：本夹具是 checks/cases 二元组（没有 frames/groups 量）：
   `ok=(checksRead==checksWritten)&&(casesRead==casesWritten)&&checksWritten>0&&casesWritten>0`
   （`RealPlayBossPresentationRatChecks.cs:839-840`，case 收据 `:915` 为 `ok=(checksRead==checksWritten)&&((checksWritten>0)||(!selected))`）；
   **`okBasis` 已补**（summary/case 各一处），公式与字段均未放宽/未删。
3. **空见证 FI-015**：客机 0/空本来只作 UNCOVERED 证据（analyzer 自测 `client-zero-is-evidence` PASS）；
   本轮把两类「权威端也为 0/缺失」的见证改成 UNOBSERVED/INCOMPLETE：pitfall 4x4 扫描 `-1` sentinel
   （driver 记 `RatUnobserved`，analyzer 归 INVALID）与 frames=0（同）；**不再误判 FAIL_NATIVE**。
4. **聚合由 failed**：driver `total==0→INVALID(incomplete)`、`failed==0→NATIVE_OBSERVED_REVIEW_REQUIRED`、否则 FAIL_NATIVE
   （`RealPlayBossPresentationRatChecks.cs:696-698/:895-897`）；wrapper 只看 analyzer exit（0/1/2），`runnerExit` 强制 `[int]`，
   status 里出现 DIAG 直接 throw。
5. **ValidateOnly 不污染 Out**：只写系统 temp，实测两次 `OUT_CREATED=no`。

## 7. 预算与收口（窗口后填）

- 两窗（Motion，`dialogue,burrow`，候选 sha `4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001`，4,365,824 B）：
  w1 已用（INVALID，根因全部落在夹具，见 §5）；w2 为最后一窗，由 prometheus 执行，本 lane 不启动游戏、不编译产品 DLL。
- w2 若仍 INVALID：按「卡住了」收口，写缺陷清单 + file:line + 收据 sha，不申请第三窗。
- 收窗后只读复核 `<out>/<role>/projectile-instance.json` 的 `writeReadBack`/`binding`/`replica.*` 与 analyzer 原文，
  按四行口径（机器层 / 产品层 / 性能轴 / 部署）写进本文件并交 sisyphus 裁定。

## 8. 边界

不改 `src/`、不改产品/夹具语义、不生成合成弹/演出、不部署正式插件、不提交凭据；共享文件只交 W-SHARED patch（已由 `7718bc9` 落地）。

## 9. w2 窗口结果（`gob3f4`，prometheus 执行，本 lane 只读复核）

- 窗口：`<main>/build/lane-94-a2/native-w2-motion-gob3f4`，canonical direct 布局 `A/`、`B/`；
  `wrapper-result.status=NATIVE_OBSERVED_REVIEW_REQUIRED`、`runnerExit=0`、`launchRequested=true`、`compileOnly=false`、
  `analyzerRun.exit=0`；`result.json.status=PASS`；`rat-analysis.txt` 原文 `RAT-ANALYSIS verdict=PASS failures=0`（`problems=[]`，`mech-transition=SKIPPED`）。
- 身份/授权：`live-authorization.json` `mode=USER_AUTHORIZED_LIVE`、`nativeIsolationVerified=false`、`saveProtectionWaived=true`（**豁免≠隔离**）；
  `source-hashes.json` `EtgMultiplayerMod.dll=4B41B945…1001`、`run_real_play_probe.ps1=21B8E1C2…FD22`；
  `process-finalization.json` 双进程 `disposed=true`、`failures=[]`；`network-result.json` cleanup `failures=[]`。
- 收据：A 端 10 checks / B 端 3 checks 全 True；双角色 `writeReadBack.ok=true` 且 **`okBasis` 已落盘**
  （`ok=(checksRead==checksWritten)&&(casesRead==casesWritten)&&checksWritten>0&&casesWritten>0`，公式未放宽）。
- **w1 的 11 项 failure 全部消失**，逐项对账：
  - dialogue：`textboxText` 非空，原文 **`我刚刚热了身，现在我要融化你！`**（15 字符；`sourceLang=CHINESE`，原生 key `#RATFIGHTINTRO_START_POSTVICTORY`，因存档已有击杀标记）；
    `textboxSeen=True parentIsRat=True completed=True advancePresses=1 phasesSeen=5`；宿主正控 `textboxPositiveControl=True`、`controlText=ETGM-RAT-TEXTBOX-CONTROL`；`textSourceResolvedEmpty=false`；`textboxRows=15`。
  - burrow：`clipSequence=idle_left>intro_idle>idle_front>idle_right>run_left>dodge_left>pitfall`（move/dodge 别名命中）；
    `pitfallBefore=0 → pitfallAfter=16 cells=16`；`killCamSeen=True countdownSeen=True staged=True`；`actorGoneFrame=5681`。
  - B（证据，不判 PASS）：`textboxMax=0`、`textboxPositiveControlSeen=True max=1`（仪器能动）、`ratGoneFrame=3312 ratLastClip=idle_left`、`replicaInstrumentMoved=True`；
    产品缺口仍由 `UNCOVERED(product-gap:rat-intro-dialogue)`/`UNCOVERED(product-gap:rat-burrow-death-show)` 承载。
- 口径注意（不重开窗口）：burrow 的 `killCamCountdown` 字段是**最大值聚合**（4.983913），来自原生 killcam 的
  `OverrideKillCamTime=5`（`decompiled/BossKillCam.cs:237-243`）；「0.5 被接受」的判据是 `killCamCountdownSeen=True`
  （采样到 `0<v<=0.75`），不是该字段本身；下次该字段应拆 min/max 两列。

### 四行裁定（供 sisyphus 终审）

1. **机器层：健康**。180s 单窗，A/B 各 811/813 帧；`runnerExit=0`、analyzer exit 0、双进程 disposed、无 network cleanup 失败；
   收据 direct 布局、双角色 `writeReadBack.ok=true` 且 `okBasis` 在；无 exit 86 / startup-failure。
2. **产品层：本票 A 端原生事实全部通过**（10/10；别名、pitfall 0→16、对白非空、BossKillCam 0.5 见证、actor 消亡全部闭合）。
   B 端仍是产品缺口证据（0x70 无对话、死亡当帧移出 alive 表导致无 move/dodge/pitfall 回放），只记 UNCOVERED，既不作 PASS 也不作 FAIL。
3. **性能轴：只发布不裁定**。Motion 单窗 A/B p50≈16.567/16.567 ms、p95≈16.567/17.446 ms、max=1314.89 ms（over50=1/over100=1，单个长帧）；
   按「轨迹/表现与性能分开测量」，本窗不足以给性能结论，**记 `UNCOVERED(performance-axis)`，不得引申为「性能无回归」**；下批若要 Performance 轴另开单窗。
4. **部署：未部署、未 merge、未碰 Gitea**。候选 `4B41…1001` 仅经 runner 测试加载；`productAcceptance=false`、`issueClosureEligible=false`；
   清理已过 `tools/cleanup_gate.ps1` 干跑：`GATE=PASS expected=16 matched=16`、`DELETE_FILES=341 DELETE_BYTES=51123866`、`KEEP_FILES=16 KEEP_BYTES=170515`（等 sisyphus 点头才 `-Apply`）。

### 本窗保留/清理清单

- 保留（16 文件 / 170,515 B）：A/B 的 `projectile-instance.json`、`receipts/cycle-1/{dialogue,burrow,mech-transition}.json`、`wrapper-result.json`、
  `live-authorization.json`、`result.json`、`source-hashes.json`、`network-result.json`、`process-finalization.json`、`rat-analysis.json`、`rat-analysis.txt`。
- 待删（341 文件 / 51,123,866 B）：A/B 运行时副本（BepInEx/plugins、日志、截图、experience 报告等）与 `inputs/` 运行副本；命令：
  `pwsh -NoProfile -File tools/cleanup_gate.ps1 -Out <out> -Expect <16 项> -Apply`（**需 sisyphus 批准**）。
- **执行结果（sisyphus 批准后）**：w2 out `GATE=PASS expected=16 matched=16`、`APPLIED=True`、`PRUNED_DIRS=28`、**`POSTCHECK=ok`**，
  357 文件/51,294,381 B → 16 文件/170,515 B（释放 51,123,866 B）；compile 目录 `compile-94-a2-w2-20261024034407`
  （32,487,644 → 24,745 B，释放 32,462,899 B）与 `…034437`（61,333,801 → 24,729 B，释放 61,309,072 B）同样 `GATE=PASS`/`POSTCHECK=ok`，
  仅留 `wrapper-result.json` 等 5 个小文件。合计释放 **144,895,837 B**；复核时临时读取文本的 `_textbox_text.txt` 已删、无残留。
- 追加（sisyphus 批准）：`compile-94-a2-20261024032233`（61,290,549 → 24,717 B，释放 61,265,832 B，`GATE=PASS`/`POSTCHECK=ok`）；
  `save-backup-go94w1-1124` 与 `save-backup-go94w2-1146` 各 82 文件/18,026,312 B 的存档副本已按「保留 manifest、删副本」口径删除
  （删除前核绝对路径/非重解析点/无 EtG 进程；两份 `.manifest.json` 保留），释放 36,052,624 B。main 树 `build/lane-94-a2` 由 36,350,956 B → **298,332 B**。
  **本 lane 累计释放 242,214,293 B**。

