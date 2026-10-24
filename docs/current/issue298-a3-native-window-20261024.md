# #298 lane a3：Boss 房回卷/Intro/装饰恢复夹具——a2 遗留重放 + 双进程会话编排（tests-only）

- 日期：2026-10-24 (+08) | owner：hephaestus-298-a3 | 票：#298 | 任务板：本批 a3
- worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-298-a3`（分支 `wt/298-a3`）
- base：**620359b**（建 worktree 时 main == origin/main）
- 性质：**tests-only**。不改 src、不改协议、不部署正式插件、不替 Boss 表现票下结论；lane 不启动游戏（原生只由 prometheus 执行）。
- productAcceptance 恒 `false`；sanity 通过 ≠ 产品通过。
- 候选：`4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001`（manifest `local/issue4-20261024-051812063-3b802902/result.json`，retained.path 指向主检出 `multiplayer_mod/local/issue4-*/EtgMultiplayerMod.dll`）
- 已部署：`54EB31AA07A9F13DE8548F760EB3030B7102EDA30B3FD6792D80451566930341`
- 共享 DTO（只读）：`tests/RoomSnapshotReceipt.cs` = `36DC018F14699048636DDC2651B6495084EA1F45A2C80FD753E0DC07450CE7DF`
- catalog / contract：`1F67773B3D3D4CDC4FE86BAA0F0CD468F93FD6F6D3DB4573A973566BB126F2BE` / `B3AC97026A8F6D101DE1CDA67A8E792721741DF316416D818C49787517FC3396`

## 1. C1：a2 遗留按当前 main 重放

- 来源：`multiplayer_mod/build/lane-298-a2/issue298-a2-6517650.patch`（161,653 B，sha256 `4FE85948F3ED03EBCBE34F1CF6E0F5181F8DC9750FA363739C0370146E9DB4F9`，base 5024d3f，5 文件）。
- 处理：按 620359b 重新 `git apply --3way`（3 个 tests 文件干净重放；`fixture-common-issues.md` 与 main 漂移，改为在 main 现有 FI-001/FI-009 之后**追加** FI-008 / FI-010，不重号、不覆盖）。提交者改为本 lane（`hephaestus-298-a3`），保留 a2 正文；a2 文档顶部加一行重放说明。
- 结果：C1 = `c935558`（5 文件，+2248/−110；tests +2021/−110、docs +228/−0）。

## 2. FI-010 解：双进程会话编排（不新造产品通道）

单进程结构不兼容的根因（FI-010）：`src/EtgMultiplayerFoyerGate.cs:34-44` 只在 `hosting || IsClient` 时拦截 party door；`:87-111` 的 `TickFoyerGate` 只在 host 侧推进，且 `required >= 2` 才 `RequestLobbyStart()`。因此产品窗改为每 case 两个进程：

| 角色 | argv 追加 | 作用 |
|---|---|---|
| A（唯一产品观测者） | `-etgm-autohost -etgm-listen <port>` | 开 host 会话、进 foyer、写 ready marker、跑 3 case×3 repeat |
| B（companion） | `-etgm-listen <port+1> -etgm-connect 127.0.0.1:<port>` | 只作为会话对端入局，让 roster 满、门开局；等 A 终态后退出，**不写产品收据** |

端口 `port = 19441 + 2*caseIndex`（每 case 一对，避免 UDP 端口复用）。

握手（复刻 #297-a2-2 的 `EnterSharedRun`，不新造产品通道）：

1. A 起（autohost/listen）→ 主菜单 → `NewGameInternal` → 选角 → `PrimaryPlayer` → **写 `fixture-ready-A.txt`（stage=lobby）**；
2. runner 见到该 marker 才起 B（"先等 A 就绪再起 B"，等待上限 `-TimeoutSeconds` ≥300s、每 5s 诊断行；不预置短 deadline）；
3. A/B 各自等 mod 反射字段 `lobbyFoyerMask/lobbyMembers == 0b11`（>=300s + 5s 诊断）；
4. host 调 `GameManager.Instance.InitializeForRunWithSeed(17317)`（成熟 foyer 形态 `tests/FourPlayerFoyerScenario.cs:119-136`）；
5. 双方每 2s `WarpToPoint(party door.specRigidbody.UnitCenter + down*1.5 + slot 偏移)`；
6. mod 的门禁判定 assembly 达标后 `RequestLobbyStart()` → `StartSession()` → `LoadNextLevel()`；双方等 `!IsFoyer`（>=300s + 5s 诊断），再 `WaitFloor`；
7. A 跑 3 case×3 repeat（v1 收据契约不变）；B 写 `companion-ready-B.json` 后等 `<root>/A/done.txt`，写 `companion-done-B.json` 并 `Application.Quit()` 优雅退出。

v1 契约不变：A 的收据 `roleA="A"`、`roleB=null`，`uncovered` 仍含 `B_SIDE_NOT_OBSERVED`（B 侧数据不冒充客机观测），analyzer 不改判据。`<root>/A/cycles` 与 `<root>/suites/*.json` 布局不变。

## 3. 实现改动（C2）

### 3.1 `tests/run_boss_restore_fixture.ps1`（a2 版 1,220 行 → 本 lane）

1. **双进程产品窗**：每 case 先建 A/B 两棵树（`<out>/A`、`<out>/B`，各含 BepInEx/patchers/save），先起 A、每角色 `Wait-BossLaunchChain`（≤30s，早期门）→ `Wait-BossRoleReady`（A 的 lobby marker）→ 起 B → `Wait-BossLaunchChain(B)` → `Wait-BossDualCase`（等 A 退出；每 5s 一行 `WAIT case=... A[exited;elapsed;logBytes;done;error;suite;lastSignal] B[...]`，`lastSignal` 是夹具每 5s 的 `wait/heartbeat` 行，含八值 `menuFound/hasGameManager/isLoading/initialized/foyerMask/roster/hosting/peers`）→ `Wait-BossCompanionExit`（≤120s，卡住只 `CloseMainWindow` 并记 `cleanup`）。
2. **候选路径收窄例外**（守卫收窄，不是放开）：新增 `Assert-BossRestoreCandidatePath`。`manifest.retained.path` 只允许：①本 lane worktree 内；或 ②主检出 `<game>/multiplayer_mod/local/issue4-<stamp>-<id>/EtgMultiplayerMod.dll`（正则精确到文件名，且全路径逐级禁重解析点）；两者都继续断言 sha256 与 `manifest.retained.sha256`/`candidate.sha256` 一致。**其余写入**仍走 `Assert-BossRestorePath $Path $build`（只能落在本 worktree 的 `build/`），未放宽。原报错 `:306 → :87 Path is outside its output root: …multiplayer_mod\local\issue4-20261024-051812063-3b802902\EtgMultiplayerMod.dll` 由该例外消除（离线 DryRun 已验，见 §4）。
3. **启动器/参数**：`New-BossLaunchArguments` 新增 `-Role`/`-SessionPort`；三旗、`-CandidateManifest` 必填（dry-run 可省）、out nonce、launcher 锁、存档全量备份+只比对、每 case 独立 deadline（默认 1200s，下限 300）全部保留；`-SanityLaunch` 仍 A 单条、无会话参数。
4. **plan/receipt**：`launch-game-plan` 增 `mode=dual-process`、`roles`、`basePort`、`session{shape,perCasePorts,readyHandshake,note}`、每 case 的 A/B 两条 argv；`run-result.json` 增 `companions[]`（B 的退出码/优雅退出/companion-done）与 `session`。日志按 `logs/<case>-<role>.LogOutput.log` 保存。

### 3.2 `tests/RealPlayBossRoomRestoreFixture.cs`

1. 角色：接受 `A|B`；sanity 仍只允许 A；`companionMode = role=="B" && !sanity`。
2. A：`PrimaryPlayer` 后就写 `fixture-ready-<role>.txt`（stage=lobby），再等 roster（0b11）、host 设 seed、双方 warp、等 `!IsFoyer`（新 `WaitFoyerDeparture`：300s + 每 5s 诊断 + 每 2s 重试 warp；失败 `INVALID(foyer:departure-timeout:k=v,…)`），然后 `WaitFloor`。删除旧的 `LoadCustomLevel` 兜底（FI-010 要求不得伪造开局）。
3. B（companion）：`CompanionRun` 只走同一入场序列 + 写 `companion-ready-B.json` → 等 A 的 `done.txt`/`fixture-error.txt`（上限 timeoutSeconds）→ 写 `companion-done-B.json` → `Application.Quit()`；不写 SnapshotReceiptV1/SuiteReceiptV1（`Fail` 时也跳过 `WriteSuite`）。
4. 诊断八值：`DiagnosticsLine()` 增加 `hosting`（插件 `hosting` bool）与 `peers`（插件 `peers` 字典 Count）。所有 Wait 仍 ≥300s 地板（低于地板直接 `INVALID(schema)`）。
5. `IssuedLane = "298-a3"`；所有收据仍走托管 writer，落盘读回 `writeCount/readCount` 自检不变。

### 3.3 未改动的文件

`tests/RealPlayBossRoomRestoreObserve.cs`、`tests/analyze_boss_restore.py` 本 lane 无改动（a2 patch 也未改 analyzer；v1 契约/负控/判据不变）。共享四文件（`RoomSnapshotReceipt.cs`/`RealPlayProbe.cs`/`RealPlayProjectileInstanceArena.cs`/`run_real_play_probe.ps1`）只读。

## 4. 离线门（本 lane 实跑，全部未跑原生）

| 门 | 命令 / 产物 | 结果 |
|---|---|---|
| compile-only | `-CompileOnly -OutputDirectory build/lane-298-a3/compile-final-20261024-0805` | `COMPILE-DONE exit=0 psParseErrors=0`；fixture DLL sha256 `E044C19B8987B6FEF457FEFCF00B31F6F7ED0613A96A30074DAEA43DAD9316D4`、82,944 B；源码 fixture `1215592C…`、observe `FDAA84F7…`、runner `648407F1…`、DTO `36DC018F…`；6 个 csc warning（均为既有/未使用字段），0 error |
| PS7 AST | `build/lane-298-a3/offline/ast-check.ps1`（Parser::ParseFile） | `PS_AST_ERRORS=0` |
| 离线控制组 | `-CatalogCheck` | `SELFTEST_CONTROLS … catalogCases=3 catalogRoundTrip=3 suiteWriteCases=3 suiteReadCases=3 receiptWriteSnapshots=2 receiptReadSnapshots=2 receiptWriteDiffs=1 receiptReadDiffs=1 writer=managed status=PASS`；`OFFLINE_CONTROLS exit=0` |
| analyzer self-test | `-SelfTest` | `SELFTEST OK contractSchema=1 cases=3 suitePartsMin=3`（12 类负控全拒）+ 离线控制组 PASS |
| list | `-List` | 3 case（intro-off/on/mid，repeats 3） |
| ValidateOnly（候选路径例外正控） | `-ValidateOnly -Case all -Repeats 3 -CandidateManifest <主检出 manifest>` | `INPUT_VALIDATED_NOT_COMPILED`；`candidateSha256=4B41B945…`（与 manifest 一致）；此前 `:306 Path is outside its output root` 已不再出现 |
| sanity DryRun | `-SanityLaunch -SanityRunId sanity-298-a3-gob3d5 -SanityTimeoutSeconds 90 -CandidateManifest <manifest> -DryRun` | `SANITY_DRY_RUN_NOT_LAUNCHED`、`outputDirectoryExists=false`、`candidate.source=manifest`；argv 含完整四路径且均带引号 |
| launch DryRun | `-LaunchGame -DryRun -UserAuthorizedLive -SaveProtectionWaived -CandidateManifest <manifest> -Case all -Repeats 3 -Seed 17317 -TimeoutSeconds 1200 -BasePort 19441 …` | `DRY_RUN_NOT_LAUNCHED`、`mode=dual-process`、三旗 true、out 不存在、`etgProcesses=0`；perCasePorts `[19441,19443,19445]`；每 case A/B 两条 argv，A 末段 `-etgm-autohost -etgm-listen 19441`、B 末段 `-etgm-listen 19442 -etgm-connect 127.0.0.1:19441` |
| 启动器绑定 checker | `tests/tools/check-launcher-binding.ps1 -Launcher/-Runner 同一文件 -Candidate <dll> -ExpectedCandidateSha256 4B41… -DryRun` | `extraKeys=[]`、`duplicateKeys=[]`、三旗 true、`outputExists=false`、`candidateSha256=4B41B945…`、`etgProcesses=0`；`missingKeys` 恒为 probe-runner 专属 9 键（与 a2 §7 同口径：非 probe runner 以 extraKeys 证明绑定） |

证据目录：`build/lane-298-a3/compile-final-20261024-0805/compile-result.json`、`build/lane-298-a3/offline/{ast-check.ps1,sanity-dryrun.json,launch-dryrun.json}`、`build/lane-298-a3/catalog-check-20261024-0752/offline-controls.json`、`build/lane-298-a3/selftest-controls-20261024-074531/`。

### 4.1 C3 增量门（attempt-1 修复后，全部离线；2026-10-24 08:08）

| 门 | 命令 / 产物 | 结果 |
|---|---|---|
| PS7 AST | `ast-check.ps1 -Runner tests/run_boss_restore_fixture.ps1` | `PS_AST_ERRORS=0`（12,099 tokens） |
| compile-only | `-CompileOnly -OutputDirectory build/lane-298-a3/compile-c3b` | `COMPILE-DONE exit=0 psParseErrors=0`；fixture DLL `8B93D72C67C1887ACB811996697BD728AF3F8A7013A126EF879D861C2B7CE493`、83,456 B；源码 fixture `8FBD7A7B…`、runner `201A7EB2…`、observe 仍 `FDAA84F7…`（未改）；0 error |
| sanity DryRun | `-SanityLaunch -SanityRunId sanity-298-a3-gob3e1 … -DryRun` | `SANITY_DRY_RUN_NOT_LAUNCHED`、`outputDirectoryExists=false`、`candidate.source=manifest` |
| smoke DryRun | `-LaunchGame -DryRun … -Case intro-off -Repeats 3 -BasePort 19441 -NativeWindowId 298-a3-gob3e1` | `DRY_RUN_NOT_LAUNCHED`、`mode=dual-process`、`repeats=3`、`perCasePorts=[19441]`、三旗 true、`etgProcesses=0` |
| full DryRun | `-LaunchGame -DryRun … -Case all -Repeats 3 -BasePort 19441 -NativeWindowId 298-a3-gob3e2` | `DRY_RUN_NOT_LAUNCHED`、`cases=[intro-off,intro-on,intro-mid]`、`perCasePorts=[19441,19443,19445]`、`repeats=3`、三旗 true、`etgProcesses=0` |

- 说明：Lead 原提议 smoke 用 `-Repeats 1`，但 runner 的 `-Repeats` 有 `minRepeats=3` 契约守卫（`INVALID(fixture:repeats)` 同源），降参数等于自行放宽产品契约 ⇒ smoke 改为 **单 case × Repeats 3**（入口判据不变，仍远短于 3 case 全量）。
- `launches[].deployed`（清理前留证）只在真实运行时写入；DryRun 不建树、不出该字段，属预期。

## 5. sanity 窗计划（GO gob3d5，≤120s，只 A 端）

```powershell
pwsh.exe -NoProfile -File "<wt>/tests/run_boss_restore_fixture.ps1" `
  -SanityLaunch -SanityRunId sanity-298-a3-gob3d5 -SanityTimeoutSeconds 90 `
  -CandidateManifest "<main checkout>/local/issue4-20261024-051812063-3b802902/result.json" `
  -OutputDirectory "<wt>/build/lane-298-a3/sanity-gob3d5"
```

- 四判据：launch-chain（树内 `Chainloader started` + `Loading [Boss Room Restore Fixture`）、bepinex-root（树内日志 + marker 的 BepInEx root + 游戏目录日志 sha 不变）、fixture-ready（marker pid/suiteRunId/role=A）、graceful-exit（自退 exit=0，无 Kill）。
- 超时只 `CloseMainWindow()`，不 Kill；`productAcceptance=false`。

## 6. 产品窗计划（两段窗：gob3e1 smoke → gob3e2 全量）

```powershell
# 第一段 smoke（唯一目标：B 能进 foyer / roster=0b11 / 门 RequestLobbyStart / A、B 都 !IsFoyer）
pwsh.exe -NoProfile -File "<wt>/tests/run_boss_restore_fixture.ps1" `
  -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
  -CandidateManifest "<main checkout>/local/issue4-20261024-051812063-3b802902/result.json" `
  -Case intro-off -Repeats 3 -CameraView room -Seed 17317 -TimeoutSeconds 1200 -BasePort 19441 `
  -NativeWindowId 298-a3-gob3e1 `
  -OutputDirectory "<wt>/build/lane-298-a3/window-298-a3-gob3e1"

# 第二段 全量（只在 smoke 通过后跑）
pwsh.exe -NoProfile -File "<wt>/tests/run_boss_restore_fixture.ps1" `
  -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
  -CandidateManifest "<main checkout>/local/issue4-20261024-051812063-3b802902/result.json" `
  -Case all -Repeats 3 -CameraView room -Seed 17317 -TimeoutSeconds 1200 -BasePort 19441 `
  -NativeWindowId 298-a3-gob3e2 `
  -OutputDirectory "<wt>/build/lane-298-a3/window-298-a3-gob3e2"
```

- out 必须是全新目录（launcher 锁：已存在/第二实例 ⇒ `NO-GO(out-locked)`，启动前退出）。
- **两段窗（Lead 裁决 2026-10-24）**：attempt-1（gob3d6）因 lane 编排 bug 0 数据（见 §10.1）后，重试拆两段：
  1. **gob3e1 smoke**：单 case `intro-off` × `-Repeats 3`（`-Repeats` 有 `minRepeats=3` 守卫，不降契约；见 §4.1），唯一目标 "B 进 foyer / roster=0b11 / RequestLobbyStart / A、B 都 !IsFoyer"（入口：A/B 并行启动，预计 40–70s 到 lobby）；
  2. **gob3e2 全量**：`-Case all -Repeats 3`，只在 smoke 通过后跑（预计 7–10 min）。
- **attempt-2 的入口提速（已进 C3）**：夹具设 `Foyer.DoIntroSequence=false`（与 `RealPlayProbe.cs:165`、`FourPlayerScenario.cs:147`、`RealPlayRoomSnapshotFixture.cs:206` 同款）＋B 锚在 A 的 UDP listener 上并行启动；gob3d6 实测的 ~96–100s 主菜单等待来自 foyer intro 门，不是判据太严。
- **repeats 折算**：票面契约 `minRepeats=3` 不变（Intro N=3/path、装饰 N=1/path、9 份 cycle 收据 + 3 份 suite part）。编排从"每 case 1 次启动"变成"每 case A+B 2 次启动"⇒ 全量 3 case = **6 个进程**。attempt-2 起改为 **A 的 UDP listener 就绪即拉 B**（不再等 A 到 foyer lobby）：A/B 的 ~100s 主菜单启动并行，单 case 入口从 attempt-1 实测的 ~205s（A 98s + B 107s 串行）降到预计 ~110–130s；全量墙钟预计 **7–10 min**，单 case 上限 1200s（下限 300）。sanity 不计入产品窗。
- **部署身份留证**（Lead 规则）：`run-result.json` 的 `launches[]` 每角色记录已部署 `plugins/…dll` 的 path/sha256/bytes（清理前写入），避免清掉 per-role BepInEx 树后无法复算。
- 存档：开窗前全量快照 + `Copy-ProbeFullSaveBackup` 到 `<out>/formal-save-backup`（逐文件 sha/长度），窗后 `Get-ProbeSaveAudit -ExcludeRelative Analytics` **只比对不还原**；`run-result.json.save` 记录结论与 changed/added/missing。
- 收口：A 的 `done.txt` 必须 `SNAPSHOT_OBSERVED`、`suite-result.json` 存在且拷到 `<out>/suites/<case>.json`；analyzer `--root <out>` exit 0 才算 `OBSERVED_REVIEW_REQUIRED`。

## 7. 判据与失败分类

- Intro 恢复：每 path N=3（repeat0 natural + repeat1/2 fixture-replay）；analyzer 按 repeat 复核 trigger 类型、相位不变量、mid 注入。
- 装饰恢复：仅 repeat0 pristine 的逐项 diff（存在/可见/材质/位置），analyzer 从快照独立重算与收据对账；repeat1/2 标 `UNCOVERED(decoration-baseline-not-pristine)`。
- rewind：每 cycle 的 after-rewind 快照 + Path V 前置（playerNotInRoom/visibility/hasGivenReward/visibilityAfterReset）+ reset 仪器行。
- 分类：入口编排失败 = `INVALID(foyer:main-menu|character-select|no-player|roster|departure-timeout:k=v,…)`（夹具/编排失败，非产品失败）；等待超时 = `INVALID(harness-truncated)`（带 elapsed + 八值）；加载链 = `INVALID(launch-chain)`（每角色）；B 侧 = `INVALID(companion:…)`；`FAIL_NATIVE` 只在夹具产品判据/analyzer 判负时出现。

## 8. 清理计划

- 窗后删除每棵树 `BepInEx/`、`save/` 大件（先复制树内 `LogOutput.log` 到 `<out>/logs/<case>-<role>.LogOutput.log`）；保留 `A/cycles/`、`suites/`、`launch-chain-*`、`wait-diagnostics.log`、`formal-save-backup` 清单、`analysis.json`、`run-result.json`。
- lane 收尾：删除 `build/lane-298-a3/compile*`、`catalog-check*`、`selftest-controls*` 等可再生中间件；最小证据（本文件、窗口结果、compile-result、dry-run、launch-chain、wait-diagnostics、suite/cycle 计数与 sha、analysis/save 清单）复制到主检出 `multiplayer_mod/build/lane-298-a3/` 后再删 worktree/branch。

## 9. 边界 / UNCOVERED（原样保留，不改写）

- `UNCOVERED(B_SIDE_NOT_OBSERVED)`：B 只是会话对端，客机侧装饰可见性/Intro 表现仍未观测。
- `UNCOVERED(DECORATION_RESTORE_FIDELITY_UNPROVEN)`、`UNCOVERED(no-coverage)`、`UNCOVERED(decoration-baseline-not-pristine)`（repeat1/2）不变。
- 引擎级静默、客机同步、3/4 人、Boss Rush、29 Boss 逐票不在本票范围；本夹具是支撑，不替表现票下结论。

## 10. native 结果

### 10.1 attempt-1 产品窗 gob3d6（2026-10-24 07:58–07:59，FAILED(lane-bug)，0 产品数据）

- out：`etgm-298-a3/build/lane-298-a3/window-298-a3-gob3d6`（run-result/failure/两角色 launch-chain/wait-diagnostics/logs/A、B 树）。
- 结果：runner `status=FIXTURE_ERROR`，`error=INVALID(companion): case=intro-off role=B INVALID(foyer:main-menu-missing:…,frame=0)`；`cleanup=CLEANED`、`save.conclusion=FORMAL_SAVE_UNCHANGED`；0 cycle、0 suite part。
- 时序（一手）：A 链 OK @3.68s → A 主菜单 `initialized` ~96s → **A 写 `fixture-ready-A.txt` @98.1s**（`4ddee50b…-intro-off|24412|A|lobby|lobby|19646`，此刻 `isFoyer=true;hosting=true;roster=1;foyerMask=0`，随后 heartbeat `foyerMask=1;currentRoom=Gungeon_Foyer`）→ runner 起 B → B 链 OK @4.1s → B 在 frame 0 抛 `main-menu-missing`。
- 根因①（我方 C2 缺陷）：`CompanionRun()` 直接从 Awake 同帧进入 `StartNewRun()`，而后者第一步就 `FindObjectOfType<MainMenuFoyerController>()`；frame 0 主菜单场景未建 ⇒ B 必死。A 的 `Run()` 先等主菜单，故 A 端与 sanity 证据不受影响。
- 根因②（编排串行）：B 的启动锚点用了 A 的 **foyer lobby marker**，把两个 ~100s 的主菜单启动串行化（每 case 多 ~103s）。
- 根因③（入口慢的真因，回答 Lead 的 103s 疑问）：夹具**没有**像主线所有 real-play 夹具那样关掉 foyer intro（`RealPlayProbe.cs:165`、`FourPlayerScenario.cs:147`、`RealPlayRoomSnapshotFixture.cs:206` 都设 `Foyer.DoIntroSequence=false`）。不关它，foyer intro 门会让 `MainMenuFoyerController.Initialized` 一直 false ~96–100s——不是 `Wait("native main menu")` 判据太严，而是开场序列本身在跑。
- 修复（C3）：①`CompanionRun()` 顶部加与 A 完全相同的 main-menu Wait（300s 地板 + 5s 诊断，`hasGameManager=true/initialized=false/frame=0` 时继续轮询）；②runner 改为 **A 的 UDP listener 就绪即拉 B**——轮询 A 树 `BepInEx/LogOutput.log` 的 `link=Listening, listen=<port>`（mod 自报，非固定短等待；上限 `-TimeoutSeconds`、每 5s 诊断）；③`launches[]` 记录每角色已部署 dll 的 path/sha256/bytes（清理前写入）；④夹具 `Initialize()` 首行 `Foyer.DoIntroSequence=false`，并把 `doIntroSequence=` 加进 `DiagnosticsLine()` 以便窗内直接看到是否生效（本票观测对象是 Boss 房 intro，不是 foyer intro）。
- C3 离线门：见 §4.1（AST 0 错、compile exit 0 / fixture DLL `8B93D72C…`、sanity/smoke/full 三份 DryRun 全绿；smoke 因 `minRepeats=3` 守卫用单 case × Repeats 3）。
- 裁决：Lead 按「夹具类原生失败不消耗产品重试预算」给重试窗 gob3e1 smoke → gob3e2 全量；gob3d6 作废不复用。
- 未受影响：sanity gob3d5 `SANITY_PASS`（A 单条路径未改）；候选路径收窄例外在 gob3d6 中把主检出 retained DLL 正常冻结进 `inputs/`（`candidate.sha256` 4B41B945…）。

### 10.2 attempt-2 smoke gob3e1（2026-10-24 08:16–08:21，entry 全通、卡在门不出发）

- out：`multiplayer_mod/build/lane-298-a3/window-298-a3-gob3e1`（主检出；run-result/failure/两角色 launch-chain/logs/A、B 树）。
- 结果：`status=FIXTURE_ERROR`，`error=INVALID(foyer:departure-timeout:menuFound=true,hasGameManager=true,isLoading=false,initialized=true,doIntroSequence=false,isFoyer=true,foyerMask=3,roster=3,hosting=true,peers=1,currentRoom=Gungeon_Foyer,frame=69535)`；`cleanup=CLEANED`、`save.conclusion=FORMAL_SAVE_UNCHANGED`；0 cycle、0 suite part。
- **C3 三处修复在原生全部成立**：①intro 跳过——A 的 `wait native main menu` 秒级通过，`initialized=true;doIntroSequence=false` 在 ~2–3s 出现（gob3d6 为 96s）；②listener 锚——`LISTENING case=i role=A port=19441 seenSeconds=1.5`，runner 随即起 B；③companion 修复——B 写出 `fixture-ready-B.txt`、`link=Connected peers=1`、`lobbyFoyerMask=3`。
- **B 真进 foyer、roster 满**：~40s 时 A 侧 `foyerMask=3;roster=3;hosting=true;peers=1;isFoyer=true;currentRoom=Gungeon_Foyer`；B 打出 `LOBBY_EVENT P2 加入`；双方进入 `wait foyer departure`。
- **卡点**：A 的 `TICKS sess:TickFoyerGate n=2228` 持续在跑，但到 300s 也没出发，且没有 `Lobby depart refused` 行 ⇒ 根本没走到 `RequestLobbyStart`。
- 根因（判断，待 §10.3 验证）：夹具用 `UnityEngine.Object.FindObjectOfType<FoyerGungeonDoor>()`（`tests/RealPlayBossRoomRestoreFixture.cs:1095`，任意第一扇门）取门；mod 门禁只认 `IsMainFoyerDoor`（`src/EtgMultiplayerFoyerGate.cs:28-32`：`!LoadsCustomLevel && !LoadsCharacterSelect && !ReturnToFoyerFromTutorial && !southernDoor`），集合点是那扇门的 `specRigidbody.UnitCenter + down*1.5`（`:46-50`）。foyer 有多扇 `FoyerGungeonDoor`，取到南门之类 ⇒ 两人被传到错的门 ⇒ 真集合点恒空 ⇒ `EvaluateFoyerGate` 的 `required>=2` 不过。
- **Lead 规则已在原生验证**：`launches[0].deployed` = `{fixtureDll, fixtureSha256=C7DF9BFE…, fixtureBytes=83,456, candidateDll, candidateSha256=4B41B945…, candidateBytes=4,365,824}`，且在 cleanup 删树前写入 `run-result.json`。
- 修复（C4，只改夹具）：`FindMainFoyerDoor()` 按 mod 同款谓词挑主门（并要求 `specRigidbody != null`），替换那个 `FindObjectOfType`；并新增一行日志打印选中门的 `center`/`southern`/`tutorialReturn`/`custom`/`charSelect` 作为下一次 smoke 的直接证据。
- C4 离线门：AST `PS_AST_ERRORS=0`；`-CompileOnly` exit 0 / `psParseErrors=0`、fixture DLL `1446590A…`（源码 `811BCEF…`）；smoke DryRun `DRY_RUN_NOT_LAUNCHED / mode=dual-process / perCasePorts=[19441] / etgProcesses=0`。

### 10.3 C5（Lead/minos 三项补充，C4 合并后单提交）

1. **缺主门改显式 INVALID**：`FindMainFoyerDoor()` 返回 null 时抛 `INVALID(fixture:main-foyer-door-missing:doors=<n>;#0{center=…;southern=…;tutorialReturn=…;custom=…;charSelect=…;gateMain=…}…)`，不再解引用 `door.specRigidbody`；仅 `specRigidbody` 缺失时仍报 `INVALID(foyer:party-door-missing:…)`。
2. **每扇门都留证**：`LogFoyerDoors()` 先打 `foyer doors=<n> selectedIndex=<i>`，再逐扇打 `center/southern/tutorialReturn/custom/charSelect/gateMain/selected`（不只选中的那扇）。
3. **case id 单字母 bug 修复**：`$launchCases = if (...) { @(...) } else { @(...) }` 单元素时被 PowerShell 展开成字符串，`$launchCases[$i]` 于是索引到**字符**——这就是 `launch-chain-i-*` / `failureCase=i` / `A-i.LogOutput.log` 的来源（DryRun 已复现 `argvByCase[0].caseId='i'`）；改成 `@(if (...) {...} else {...})` 后 DryRun 变回 `intro-off`。另把 `-Case` 原值写进 `request.json`（`caseFilterRaw` + `caseIds`）。
- C5 离线门：AST `PS_AST_ERRORS=0`（12,111 tokens）；`-CompileOnly` exit 0 / `psParseErrors=0`、fixture DLL `C73C7866…` / 85,504 B（源码 fixture `37056147…`、runner `58C0F188…`）；smoke DryRun：`caseFilter=intro-off`、`cases=[intro-off]`、`argvByCase[0].caseId=intro-off`、`DRY_RUN_NOT_LAUNCHED / mode=dual-process / repeats=3 / perCasePorts=[19441] / etgProcesses=0`。

### 10.4 C6（try-3 前的五项收口；Lead 2026-10-24 批准）

1. **visibility 双值**：`INVALID(visibility:boss-room-obscured:visibility=…;bossRoom=<name>@<base>;playerRoom=<name>@<base>;playerInBossRoom=…;playerPos=<x,y>)`；`wait reset-visibility` 每 5s 诊断行追加同一串。
2. **把房主玩家放进 boss 房**：`PrimeBossRoom()` 在 `WaitFloor()` 之后、任何 case 之前执行（仅 A）：同帧记 `before=<room;pos>` → `WarpToPoint(bossRoom.area.UnitCenter)` → 下一帧记 `room/pos/visibility/inBossRoom/introPhases` → `ConnectedRoom(bossRoom)` 传出门再记 `leave=room/visibility`。只用传送，无其它魔法；`EnterBossRoom()` 同时补 `boss room entry warp/satisfied` 两行证据。
3. **逐门四谓词 INFO**：C5 起已是 Info（gob3e1b 实测 `foyer doors=3 selectedIndex=1` + `#0..#2` 每扇一行，含 `center/southern/tutorialReturn/custom/charSelect/gateMain/selected`）；本轮不改。
4. **`caseFilterRaw/caseIds`**：`A/request.json` 里本来就是正确值，缺的是 `run-result.json`；C6 补 `caseFilterRaw=$Case`、`caseIds=@($caseIds)`。
5. **失败也落 criteria**：`run-result` 之前对 A/B 各写 `criteria-<role>.json`（不存在才写，`status=NOT_EVALUATED, count=0, reason=<failure>`；B 注明 v1 `roleB=null`）。
- 存档口径：`run-result.save` 增 `changedCount`、`beforeManifestSha256`（`save-before-manifest.json` 的 sha256）。
- C6 离线门：AST `PS_AST_ERRORS=0`（12,275 tokens）；`-CompileOnly` exit 0 / `psParseErrors=0`、fixture DLL `4A8293D1…` / 89,600 B（源码 fixture `09AF3BAC…`、runner `BC207121…`）；smoke DryRun `DRY_RUN_NOT_LAUNCHED / mode=dual-process / repeats=3 / perCasePorts=[19441] / argvByCase[0].caseId=intro-off / etgProcesses=0`。
- 本轮同时产出可复用形态：`docs/current/fixture-floor-transition-reusable-20261024.md` + `fixture-common-issues.md` 的 FI-012（供 #297-a3 接入）。

### 10.5 C7（gob3e1d 前最后一轮修夹具；Lead 2026-10-24 清单）

gob3e1c 结论：`caseFilterRaw/caseIds`、失败 `criteria-A/B.json`、visibility 双值三项已实测生效；失败仍是 `INVALID(visibility:boss-room-obscured:…playerInBossRoom=false;playerPos=127.25,113.13)`。根因：`PrimeBossRoom()` 跑在 `bossRoom` 赋值之前（frame 3029，`bossRoom=null`）→ `prime skipped`，随后 295s reset 等待必然超时。

1. **prime 时机**：移到 `Run()` 里 `bossRoom = FindBossRoom()` + 名字/guid 解析**之后**（`WaitFloor()` 已成功、当前层已加载）。`FindBossRoom()` 先读当前层权威指针 `Dungeon.data.BossRoom`（反射，`source=dd.BossRoom`），缺失才回落到 `data.rooms` 的 `BOSS + FLOOR_BOSS` 扫描（`source=category-scan`），并打 `boss room resolved source=… room=… rooms=N category=…`。
2. **prime 被跳过不再烧 295s**：`bossRoom==null` 立刻 `INVALID(visibility:prime-skipped:bossRoom=null;…)`。
3. **同帧验证进房**：`WarpToPoint(bossRoom.area.UnitCenter)` → 下一帧要求 `player.CurrentRoom==bossRoom` **且** `visibility != OBSCURED`，否则 `INVALID(visibility:prime-warp-failed:<frame/room/pos/visibility/inBossRoom/introPhases/before>)`；通过后仍走 `ConnectedRoom` 传出门并记 `prime leave`。
4. **criteria 落角色树**：`<out>/A/criteria-A.json`、`<out>/B/criteria-B.json`（canonical direct 布局，不再写 out 根）。
5. **analyzer `resolve_role_dir`**：`tests/analyze_boss_restore.py` 新增 `resolve_role_dir(root, role="A")`（direct 优先、`<root>/native/<role>` 兜底），`receipt_base` 与各 `cycles` 读取点改用它。

### 10.6 C8（boss 门集合握手入场；Lead 2026-10-24 `C8-GO`）

gob3e1c/gob3e1d 的 `visibility=OBSCURED` 不是夹具时序问题，而是**产品硬门**：
- `src/EtgMultiplayerBossAssembly.cs` `BossRoomEntryPrefix`（:155-165）：`WarpToPoint` 只改 body，原生 PlayerEnter 后到的一帧要初始化 visibility/AI；`gate.phase != 2` 且 token 不匹配时前缀直接挡下 ⇒ 传送进 boss 房永远 `OBSCURED`。
- `BossAssemblyDoorPrefix`（:197-211）：`phase < 2` 时 boss 门 proximity Update 被按住。
- `EvaluateBossAssembly`（:228-245）：present 只统计 `gate.meeting` 半径 `ExitGateRadius` 内、且 `present == required` 才 commit；commit 后 :445-465 进 phase 2 起原生 intro，:347-368 把每个参与者传到自己 `gate.landing`。
⇒ 双进程下"进 boss 房"= **集合握手**，单人"撞门即传送"已被产品替换。

C8 实现（`tests/RealPlayBossRoomRestoreFixture.cs`，单独一提交）：
1. **删除 `PrimeBossRoom()`**（C6/C7 的 WarpToPoint 硬闯）：无后门、无 `-AllowWarp` 开关。
2. **新增 `GatherAtBossDoor()`（A/B 都调用）**：反射 `EtgMultiplayer.EtgMultiplayerPlugin.Instance` → 私有 `GetBossAssembly(room)`，读 `phase/present/required/token/meeting/landing[slot]`；两端 `WarpToPoint(gate.meeting)` → 等自身进 2.5 半径 → 等 `phase==2` → 等产品 boarding（`CurrentRoom==bossRoom && visibility!=OBSCURED`）→ 才进 case；每 5s 心跳、每段 ≥300s。
3. **B 端**：`CompanionRun()` 自行 `FindBossRoom()` 后 gather；gate 读不到时 `indirect=true`，用 `DungeonDoorController`（`BOSS_DOOR_ONLY_UNSEALS`/`FINAL_BOSS_DOOR`）位置当 meeting 并只以 `IsPlayerInBossRoom()` 判 boarding（间接判据，不改产品）。
4. **失败分类**：`INVALID(boss-assembly:gate-unavailable:role=…)`、`INVALID(boss-assembly:meeting-timeout:…distance/phase/present/required)`、`INVALID(boss-assembly:phase2-timeout:…)`、`INVALID(boss-assembly:landing-wrong-room:room/expected/pos/visibility)`。
- C8 离线门：AST `PS_AST_ERRORS=0`（12,307 tokens）；`-CompileOnly exit=0 psParseErrors=0`、fixture DLL `5A18A56F…` / 95,744 B（源码 fixture `290CC323…`）；DryRun `DRY_RUN_NOT_LAUNCHED / dual-process / repeats=3 / perCasePorts=[19441] / argvByCase[0].caseId=intro-off / etgProcesses=0`。
- 实测待验：gob3e1d 的 `boss-assembly gather role=B …` 行决定 B 端是走 gate 还是 indirect。
- §10.5 收尾 — C7 离线门：AST `PS_AST_ERRORS=0`（12,307 tokens）；analyzer `--self-test SELFTEST OK contractSchema=1 cases=3 suitePartsMin=3`；`-CompileOnly exit=0 psParseErrors=0`、fixture DLL `A01129FE…` / 90,112 B（源码 fixture `BF206412…`、runner `D828B530…`、analyzer `51C3DE86…`）；DryRun `DRY_RUN_NOT_LAUNCHED / dual-process / repeats=3 / perCasePorts=[19441] / argvByCase[0].caseId=intro-off / etgProcesses=0`。

## 11. 收口（2026-10-24，Lead 判定 `卡住了`；产品验收 `false`）

### 11.1 结论

`#298` 的**产品判据未达成**：3 条判据（Intro 恢复 / 装饰恢复 / 回卷）在 attempt-5 全部 `UNCOVERED`，评级 0；analyzer 33 条仪器违规。按 Lead 收敛规则收口为 **`卡住了`**，不下"通过"结论。

### 11.2 已达成的基础能力（attempt-4 = `window-298-a3-gob3e1d`，实测行）

双进程 + 产品 `bossAssemblies` 集合握手全链走通，`OBSCURED` 零出现、四类 `INVALID(boss-assembly:*)` 零出现：

```
[Info :Boss Room Restore Fixture] boss room resolved source=category-scan room=GatlingGullRoom02@106,122 rooms=22 category=BOSS
[Info :Boss Room Restore Fixture] boss-assembly gather role=A plugin=true phase=0;present=0;required=0;token=0;meeting=124.50,115.50;landing=0.00,0.00;room=GatlingGullRoom02@106,122;currentRoom=Gungeon Entrance@100,43
[Info :Boss Room Restore Fixture] boss-assembly meeting satisfied role=A seconds=0.0 phase=0;present=1;required=2;...
[Info :Boss Room Restore Fixture] boss-assembly phase2 role=A indirect=false frame=4743 phase=2;present=2;required=2;token=1;landing=124.50,124.50
[Info :Boss Room Restore Fixture] boss-assembly boarded role=A frame=4743 room=GatlingGullRoom02@106,122 visibility=CURRENT pos=125.25,125.13
[Info :Boss Room Restore Fixture] boss-room-restore boss room entry satisfied frame=4750 room=GatlingGullRoom02@106,122 visibility=CURRENT pos=125.75,136.13
[Info :Boss Room Restore Fixture] boss-assembly phase2 role=B indirect=false frame=2955 phase=2;present=2;required=2;token=1;landing=124.50,122.50
[Info :Boss Room Restore Fixture] boss-assembly boarded role=B frame=2955 room=GatlingGullRoom02@106,122 visibility=CURRENT pos=125.25,123.13
```

- 形态：`gather`（反射 `EtgMultiplayerPlugin.Instance → GetBossAssembly(room)` 读 `phase/present/required/token/meeting/landing[slot]/room`）→ 两端传送到 `gate.meeting` → `phase==2`（`present=2;required=2;token=1`）→ 产品把各端 board 到自己的 `landing`（A `124.50,124.50` / B `124.50,122.50`）→ `visibility=CURRENT`（不再是 `OBSCURED`）→ 才进 case。
- 该能力已作为可复用形态写入 `docs/current/fixture-floor-transition-reusable-20261024.md` + FI-012，供 #297/#80/#82 等房间类夹具接入。

### 11.3 attempt-5（`window-298-a3-gob3e1f`，`-Case all`）：范围已对、判据未过

- 范围：3 发射 / 9 cycle，`suites/{intro-off,intro-on,intro-mid}.json` 各 1 份，suite 汇总 `SNAPSHOT_OBSERVED`，9 份 cycle 收据全 `SNAPSHOT_OBSERVED`（`pristineCoverage` 每路径 1）。
- analyzer `analysis.json`：**33 条违规**，分类计数：`negative-control diff-detects-perturbation` **9/9**、`intro replay unavailable on repeat 1/2` 3×2 路径、`intro-trigger instrument row marked unequal` 若干、`introDoer 'none' recorded without uncovered(intro-unavailable)` 6、`mid path did not record an injection` 3、`path did not record an injection`（intro-on）3 ⇒ 3 判据 `UNCOVERED`、0 评级。

### 11.4 剩余缺陷清单（下批入口，按 prometheus 优先级）

1. **`negative-control diff-detects-perturbation` 9/9 失败**（仪器自检，最高优先）：说明 snapshot diff 对注入扰动不敏感，恢复保真度无法被独立证明。
2. **intro 重放未发生**（repeat 1/2）：`intro replay unavailable on repeat 1`，重入 boss 房未触发原生 intro，故 Intro 三路径不可比对。
3. **`introDoer none`**：`FindIntroDoerName()` 未解析到 `GenericIntroDoer`，且未同时写 `uncovered(intro-unavailable)` RFID 令牌。
4. **`intro-on`/`intro-mid` 未记录 injection**：skip 注入行缺失（`InjectionRow` 未落）。
5. **日志把 prefab 名与 display name 分开打**：现在 `room=` / `introDoer=` 混用，定位时需要两级映射。

### 11.5 收据身份（本 lane 自算，逐文件 sha256）

| 文件 | attempt-4 `gob3e1d` | attempt-5 `gob3e1f` |
|---|---|---|
| `run-result.json` | `f024dd3ff47ab83c6fe5…` | `0b72655086494f359aba…`（全文 sha256 见该文件） |
| `analysis.json` | `a3b85fde046b611c1534…` | `4cc04f6b393b2e1c7500…` |
| `A/suite-result.json` | `5d5eb8d92f7c065ed2662a9502bda1b4d94bd7f4135de38833aa60e319da8735` | `245fee3b07db56e2c65fe5bdfef376506c88fe4fdccde3e23db4915ea24f5765` |
| `suites/intro-off.json` | `5d5eb8d92f7c065ed2662a9502bda1b4d94bd7f4135de38833aa60e319da8735` | `a49b3f151680e147dafbebeeed6e5e08367530112d2cba422eee2c256c21228a` |
| `suites/intro-on.json` | —（单 case 窗） | `cbb2bf84f64f30ce26d81e2f15c85d61820df4de04b7754d60ce83161856e41e` |
| `suites/intro-mid.json` | —（单 case 窗） | `245fee3b07db56e2c65fe5bdfef376506c88fe4fdccde3e23db4915ea24f5765` |
| `launches.json` | `433750bda9e0057010f4770e93aec3ae0592278d2f38d0de293fef5742a76a2d` | `c448c19d89da4776b8f2c47b840702f90dd48ad832725c36293c950da92243d8` |

- Lead 口报的 `attempt-4 988385AA…` / `attempt-5 14110B90…` 在以上两个 out 目录里**没有同名 sha 的文件**（可能是中间产物/别处记录）；票面请引用本表可复核值。

### 11.6 存档与清理

- 两窗均 `save.conclusion=FORMAL_SAVE_UNCHANGED`、`changedCount=0`；`save.beforeManifestSha256`：attempt-4 `5A168A1598DD16F2…`、attempt-5 `1AACEB2824865BBA…`（不同窗的 manifest 自身内容不同，非存档变更）。
- 新存档基线：`SlotA.save=D7865F76…`、`SlotA.options=EF251FB7…`（按 Lead 口报记录，待 prometheus 复核独立确认）。
- 清理：两窗 `cleanup=CLEANED`（按角色删除 `BepInEx/`、`save/` 子树）；`logs/`、收据、`analysis.json`、`launches.json`、`formal-save-backup/` 保留为证据：`window-298-a3-gob3e1d` 24 MB、`window-298-a3-gob3e1f` 25 MB（其中 save 备份各 18 MB），保留理由 = 复核 11.2/11.3 原始行与 sha。
- **收口清理（2026-10-24 10:35，本 lane 执行）**：`build/lane-298-a3` **245 MB → 18 MB**。
  - 保留：`evidence-298-a3/attempt-4|attempt-5/`（`run-result.json`、`analysis.json`、`criteria-A/B.json`、`launches.json`、`handshake-lines.txt`、`receipt-shas.txt`、attempt-5 另加 `violations.json`）、两窗目录（仅保留 `run-result.json`/`analysis.json`/`launches.json`）、7 份 `receipt-window-*.json` + `receipt-sanity-gob3d5.json`、**最近一份**存档备份 `save-backup-go298gob3e1f-1027`（18 MB，含 manifest）。
  - 删除：`window-298-a3-gob3e1`/`-gob3e1b`/`-gob3e1c` 三个旧窗；两窗内的 `A/`、`B/`、`logs/`、`inputs/`、`compiled/`、`formal-save-backup/`；6 份旧存档备份及其 manifest；`compile-*` 中间产物；本 lane 一次性探测脚本（`probe-*/collect-*/precheck-*/preopen-*.ps1` 等）。
  - `local/` 未改动（本轮无需，规则要求时只走 `tools/prune_local.ps1`）。

