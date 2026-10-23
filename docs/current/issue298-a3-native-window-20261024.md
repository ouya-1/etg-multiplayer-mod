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

## 5. sanity 窗计划（GO gob3d5，≤120s，只 A 端）

```powershell
pwsh.exe -NoProfile -File "<wt>/tests/run_boss_restore_fixture.ps1" `
  -SanityLaunch -SanityRunId sanity-298-a3-gob3d5 -SanityTimeoutSeconds 90 `
  -CandidateManifest "<main checkout>/local/issue4-20261024-051812063-3b802902/result.json" `
  -OutputDirectory "<wt>/build/lane-298-a3/sanity-gob3d5"
```

- 四判据：launch-chain（树内 `Chainloader started` + `Loading [Boss Room Restore Fixture`）、bepinex-root（树内日志 + marker 的 BepInEx root + 游戏目录日志 sha 不变）、fixture-ready（marker pid/suiteRunId/role=A）、graceful-exit（自退 exit=0，无 Kill）。
- 超时只 `CloseMainWindow()`，不 Kill；`productAcceptance=false`。

## 6. 产品窗计划（GO gob3d6，一次窗口）

```powershell
pwsh.exe -NoProfile -File "<wt>/tests/run_boss_restore_fixture.ps1" `
  -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
  -CandidateManifest "<main checkout>/local/issue4-20261024-051812063-3b802902/result.json" `
  -Case all -Repeats 3 -CameraView room -Seed 17317 -TimeoutSeconds 1200 -BasePort 19441 `
  -NativeWindowId 298-a3-gob3d6 `
  -OutputDirectory "<wt>/build/lane-298-a3/window-298-a3-gob3d6"
```

- out 必须是全新目录（launcher 锁：已存在/第二实例 ⇒ `NO-GO(out-locked)`，启动前退出）。
- **repeats 折算**：票面契约 `minRepeats=3` 不变（Intro N=3/path、装饰 N=1/path、9 份 cycle 收据 + 3 份 suite part）。编排从"每 case 1 次启动"变成"每 case A+B 2 次启动"⇒ 3 case = **6 个进程**；预计墙钟 **8–12 min**（a2 单进程估计 5–7 min 的两倍量级），单 case 上限 1200s（下限 300）。sanity 不计入产品窗。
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

- sanity（gob3d5）与产品窗（gob3d6）结果、分类与清理回执：**待窗后补于本文件 §10（C3 提交）**。
