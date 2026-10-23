# #297 lane a2：启动隔离修复 + `-SanityLaunch`（tests-only，实现与交付说明）

- 日期：2026-10-24 (+08) | owner：hephaestus-297-a2 | 票：#297 | 任务板：task-21
- worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-297-a2`（分支 `wt/297-a2`）
- **attempt-1 交付 base = 9074ce2（当时 main，已合入 main，HEAD 507959b）**；**attempt-2 交付 base = 329ac58（当时 main）**。建 lane 时 main=da2ed44。`tests/run_room_snapshot_fixture.ps1`、`tests/RealPlayRoomSnapshotFixture.cs` 在 da2ed44..9074ce2、507959b..329ac58 两段间均未被 main 改动，rebase 零冲突。
- 范围：只修「启动隔离」+ 新增 `-SanityLaunch`；不跑原生、不做产品窗、不改 src、不碰共享四文件。
- 性质：tests-only 启动修复。`productAcceptance` 恒 `false`；sanity 通过 ≠ 产品通过。

## 1. w1/w2 事实与根因

已只读核对（未改动 a1 证据）：

| 证据 | 内容 |
|---|---|
| `build/lane-297-a1/abort-native-20261024-297-a1-w1.json` | attempt3 真的起了 EtG（Lead 见 pid 33800），但树内/游戏目录均无 `player.log` 与 `BepInEx/LogOutput.log` |
| `build/lane-297-a1/receipt-native-20261024-297-a1-w2.json` | 125s 到 `fixture-ready-A.txt` 超时；树内只有 `BepInEx/`+2 个标记；任何位置都没有 BepInEx 活动 |
| `build/lane-297-a1/diag-bepinex-launch-20261024.log` | 游戏目录正常启动时 BepInEx 链完整（`Chainloader started`、`Loading [EtG Multiplayer 0.138.3]`、`UDP_READY`），201,623B |
| 旧 `tests/run_room_snapshot_fixture.ps1:453-459`（a1 版） | 启动 argv 里的路径值**全部未加引号** |
| `tests/run_real_play_probe.ps1:896-905,1038` | 主线成熟路径对同形状 argv 的路径值**显式加引号** |

**根因**：`Start-Process -ArgumentList`（本机 PS 7.6.5）把数组元素用单空格拼成命令行，**不自动加引号**。本仓库路径含空格（`Enter the Gungeon`），于是：

```
--doorstop-target G:SteamLibrarysteamappscommonEnter     <- 截断点
                  the Gungeon...ootABepInExcoreBepInEx.Preloader.dll
```

doorstop 拿不到 preloader ⇒ 无托管代码 ⇒ 游戏以原版继续跑，**任何位置都不产生 BepInEx 日志**；`-etgm-snapshot-root`/`-etgm-snapshot-identity`/`-logFile` 同样被截断。与 w1/w2 观察完全自洽。

离线复现（未跑游戏；证据 `build/lane-297-a2/argv-test/argv-quoting-evidence.txt`）：

```
--- VARIANT unquoted (the #297-a1 runner shape) ---
0:<--doorstop-target>
1:<G:\SteamLibrary\steamapps\common\Enter>
2:<the>
3:<Gungeon\...\root>
4:<A\BepInEx\core\BepInEx.Preloader.dll>
--- VARIANT quoted (the probe / #297-a2 shape) ---
0:<--doorstop-target>
1:<G:\SteamLibrary\steamapps\common\Enter the Gungeon\...\BepInEx.Preloader.dll>
2:<-etgm-snapshot-root>
3:<G:\SteamLibrary\steamapps\common\Enter the Gungeon\...\root A>
```

**不是「树内缺 winhttp/doorstop_config/UnityPlayer/EtG_Data」**：runner 启动的是**游戏目录** `EtG.exe`，loader `winhttp.dll` 只从 exe 同目录加载，树内副本惰性；`doorstop_config.ini` 的 `targetAssembly` 也仍是 exe 相对路径。BepInEx root 由 doorstop 的 `DOORSTOP_MANAGED_FOLDER_DIR`（preloader 所在 `BepInEx/core` 的父目录）决定；主线 probe 用**同一树形状**在 `build/` 下留下 756 份**树内** `BepInEx/LogOutput.log`（例：`build/lane-314/native-314-hp100-20261024-0325/native/A/BepInEx/LogOutput.log` 含 `Chainloader started` 与 `Loading [Isolated Real Play Probe 1.0.0]`，同目录 `player.log` 存在）。树隔离本身早已被主线证明可行，缺的只是引号。

## 2. 路线选择：拒绝 (a)，采用 (b) 的实证形态

- **(a) 树内补齐 doorstop 依赖——拒绝**：`winhttp.dll` 的加载位置由 exe 目录决定，树内副本惰性；要让树内 doorstop 生效必须把 `EtG.exe`+`UnityPlayer.dll`+`EtG_Data` 也搬进树（junction/大拷贝），引入新的原生面且与主线已验证路径不一致，收益为零。
- **(b) 复用主线成熟路径——采用**：以 `tests/run_real_play_probe.ps1` 的实证形态为准（树内 `BepInEx/core`+`plugins`+identity、`--doorstop-target` 指向树内 preloader、路径值引号化），**不**做游戏目录插件替换/备份还原（会碰部署件，本票不需要）。另加**加载链早期门**（主线 probe 没有）：启动后 ≤30s 树内 `LogOutput.log` 未出现 `Chainloader started`+`Loading [Room Snapshot Fixture` 立即 `INVALID(launch-chain)`，不再盲等 120s。

## 3. 改动清单（2 个实现文件 + 本文档）

### 3.1 `tests/run_room_snapshot_fixture.ps1`（498 → 889 行，+417/−26）

1. 新增 `Quote-Arg` / `New-LaunchArguments`：`--doorstop-target`、`-etgm-snapshot-root`、`-etgm-snapshot-identity`、`-logFile` 四项路径值全部引号化（与 probe 形态一致）。
2. 抽出 `New-RoleTree`（产品与 sanity 共用同一树形状：`BepInEx/core` 拷贝、fixture+candidate 到 plugins、`input-identity.json`、`generation-probe-owned.txt`，并逐个复算部署后的 sha256），避免两套隔离写法漂移。
3. 产品 `-LaunchGame`：A/B 启动后都先过 `Wait-LaunchChain`（≤30s；缺任一行 ⇒ `INVALID(launch-chain)`；证据 `<out>/launch-chain-<role>.json` 含日志路径、字节数、两条布尔、等待秒数、**日志末 20 行**），再等 ready/suite；其余断言、收据契约、A/B 错峰不变。
4. 新增独占模式 `-SanityLaunch`（配 `-DryRun`、`-SanityRunId`、`-SanityTimeoutSeconds` 默认 90、范围 30–120）：
   - 准入：`-FixtureDll` 必填；`-CandidateManifest` 可选（给了则校验 `ok=true/drift=false/retained.sha256`；没给则用游戏目录当前部署 DLL 并记录 `candidateSource=deployed`）；已有 EtG 进程拒绝；输出目录必须全新；预检游戏目录 `winhttp.dll`/`doorstop_config.ini` 存在且 `enabled=true`。
   - `-DryRun`：只打印 `SANITY_DRY_RUN_NOT_LAUNCHED` 计划（含完整 argv、树路径、loader 预检、4 条 checksExpected），不建目录、不建树、不启动进程。
   - 真跑：只起 A 端一条；轮询树内 `BepInEx/LogOutput.log`/`sanity-ready-A.json`/进程退出；到超时仍存活时只 `CloseMainWindow()` 并等 ≤10s（总 ≤115s），**从不 Kill**；写 `sanity-result.json`（`kind=sanity-launch`、`lane=297-a2`、`productAcceptance=false`、4 条 checks 各带 `passed/detail/evidence`、进程秒数/exit code、`externalMonitoring={tool:none,covered:false,consequence:UNCOVERED(no-coverage)}`、`uncovered[]`）与 `launch-argv.json`。
   - 4 条全过 ⇒ `SANITY_PASS`（exit 0）；任缺 ⇒ `SANITY_FAIL(missing:...)`，写结果后 throw。

### 3.2 `tests/RealPlayRoomSnapshotFixture.cs`（1325 → 1412 行，+89/−2）

1. 新增 `-etgm-snapshot-sanity <runId>` 分支：通过既有树守卫（`Paths.BepInExRootPath` 的父目录 == `-etgm-snapshot-root`/role 且 owned 标记存在）与 identity 读取后，**不进入** case 流程、**不写** `suite-result.json`，写 `sanity-ready-<role>.json`（`schema,kind,issue,status,suiteRunId,pid,role,mode,root,output,bepInExRoot,fixtureSha256,candidateSha256,deployedSha256,argv[],frame,gameManagerReady,utc`），并在 `Update` 内等 `GameManager.Instance != null`（或 180 帧上限）后补写 `READY_QUIT` 并 `Application.Quit()` ⇒ 自行优雅退出、留 exit code。
2. 产品路径（无 `-etgm-snapshot-sanity`）行为与收据形状不变。

## 4. prometheus 验收 4 条 → 机器判据

| # | 验收 | `sanity-result.json` `checks[]` 判据 |
|---|---|---|
| i | 树内日志出现 `Chainloader started` + `Loading [Room Snapshot Fixture` | `launch-chain`：树内 `<tree>/BepInEx/LogOutput.log` 两条正则均命中；证据含日志路径/字节/sha256/首次命中秒数/末 20 行 |
| ii | 同一日志证明 BepInEx root=树内 | `bepinex-root`：日志就在 `<tree>/BepInEx/LogOutput.log`（BepInEx 只写自己的 root）+ 标记里 `bepInExRoot`==`<tree>/BepInEx` + 夹具树守卫必须已通过（否则标记不会出现）+ 负控 `game-dir BepInEx/LogOutput.log` sha256 启动前后不变 |
| iii | 夹具自写 ready 标记（suiteRunId/pid/role）在树内 | `fixture-ready`：`<tree>/sanity-ready-A.json` 存在且 `suiteRunId`==请求值、`pid`==被启动进程 pid、`role`==`A` |
| iv | 超时内自行退出并留 exit code（只 CloseMainWindow，不强杀） | `graceful-exit`：`exited=true`、`exitCode=0`、`wallSeconds<=90`、`selfExited=true`、`closeMainWindowRequested=false`、`forcedKill=false` |

缺任一条 = 失败/UNCOVERED，不放行产品窗。

## 5. 离线门（本 lane 实跑结果，未跑游戏）

| 门 | 命令 | 结果 |
|---|---|---|
| compile-only | `pwsh -NoProfile -File tests/run_room_snapshot_fixture.ps1 -CompileOnly -OutputDirectory build/lane-297-a2/compile-20261023211241` | `COMPILE_ONLY_PASS exit=0 psParseErrors=0`；fixture DLL sha256 `3689F92D1FAD54EAA2FD52A0521024699D54BC9FD1027F0F7BEA0272C9290D49`；`compile-result.json` |
| PS7 AST | `build/lane-297-a2/offline/ast-check.ps1` | `PS_AST_ERRORS=0` |
| analyzer selftest | `python tests/analyze_room_snapshot.py --selftest` | `SELFTEST_PASS 8/8`，exit 0 |
| sanity 自检 | `-SanityLaunch ... -DryRun` | `SANITY_DRY_RUN_NOT_LAUNCHED`，exit 0；argv 中四项路径值均带引号且含完整 `Enter the Gungeon` 母串；`outputDirectoryExists=false` |
| List/Validate 回归 | `-List` / `-ValidateOnly` | 均 exit 0，字段不变 |

证据目录（worktree，收 lane 时删）：`build/lane-297-a2/offline/`、`build/lane-297-a2/compile-20261023211241/`、`build/lane-297-a2/argv-test/argv-quoting-evidence.txt`。

## 6. prometheus sanity 窗完整 argv（A 端一条，≤120s）

把 `<HHMM>` 换成窗口号；`-OutputDirectory` 必须全新：

```
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a2\tests\run_room_snapshot_fixture.ps1" -SanityLaunch -SanityRunId sanity-native-20261024-<HHMM> -SanityTimeoutSeconds 90 -FixtureDll "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a2\build\lane-297-a2\compile-20261023211241\EtgRoomSnapshotFixture.dll" -OutputDirectory "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a2\build\lane-297-a2\sanity-native-20261024-<HHMM>"
```

- 注意：`-Seconds`（夹具 case 观测秒，默认 8）**不用于 sanity**；sanity 超时参数是 `-SanityTimeoutSeconds 90`（30–120，默认 90）。
- 候选：默认用游戏目录当前部署的 `EtgMultiplayerMod.dll`（`candidateSource=deployed`，sha256 记入结果）；若要冻结候选，追加 `-CandidateManifest "<保留候选 result.json 绝对路径>"`。
- 期望输出：stdout `SANITY SANITY_PASS checks=launch-chain:True,bepinex-root:True,fixture-ready:True,graceful-exit:True exit=0 seconds=<5-30> out=...`；目录内 `sanity-result.json`、`launch-argv.json`、`root/A/BepInEx/LogOutput.log`、`root/A/sanity-ready-A.json`、`root/A/player.log`。
- **证据留档**：这些产物在 a2 worktree 的 `build/` 下，a2 收 lane 会删 worktree；请把 `sanity-result.json` + `LogOutput.log` + `sanity-ready-A.json` 复制到 prometheus 自己的窗口证据目录。

## 7. #298 a2 复用配方

1. **引号化已存在，需要保留**：核对 `tests/run_boss_restore_fixture.ps1:271-277`，`--doorstop-target`/`-etgm-boss-root`/`-etgm-boss-cases`/`-logFile` 已经显式加引号——#298 不需要重做引号修复，但**任何新增路径参数必须继续引号化**（判据：`Start-Process` 数组元素含空格就必须自带 `"..."`）。
2. **#298 缺的是同款早期门与 sanity**：`run_boss_restore_fixture.ps1:287-293` 只在 `fixture-error.txt`/`HasExited` 上等，启动后若 BepInEx 链断（同 w2）会一直空等到超时；建议照搬本 lane 的 `Wait-LaunchChain`（≤30s，缺 `Chainloader started`/`Loading [<298 夹具插件名>]` ⇒ `INVALID(launch-chain)` + 日志路径 + 末 20 行）与 `-SanityLaunch` 四判据形态。
3. 树形状照旧（只 `BepInEx/`），`-WorkingDirectory <tree>`，`-FilePath <game>/EtG.exe`；不要往树里放 `winhttp.dll`/`EtG_Data`（惰性）。
4. 把 `lane`/`sanityRunId` 换成 298 的值；`productAcceptance=false`、`uncovered[]` 必填不变。
5. **握手死锁自查（两查，产品窗前必做）**：(i) ready 是否依赖「已进局/已在战斗房」——若依赖，B 永远起不来，A 就永远等不到满员（本例 297 attempt-1 就是这三方互锁）；(ii) runner 是否给 A 传 `-etgm-autohost -etgm-listen <port>`、给 B 传 `-etgm-connect 127.0.0.1:<port>`（本地 UDP）——不传则 lobby roster 永远不满，mod 门禁（`src/EtgMultiplayerFoyerGate.cs:87-111` + `:34-44`）不会开跑。两条任一不成立，产品窗必然 0 数据。

## 8. 边界 / UNCOVERED

- 本 lane **不含**产品窗与任何原生执行；4/4 sanity 通过只是「隔离可证明」，不是 #297 夹具/产品验收。
- sanity 只跑 A 端一条；B 端、双端同步、case 数据一致性不在本 lane。
- 引擎级静默（doorstop 在别处注入等）只由上述日志/标记/负控证明，未反向审计 doorstop 二进制行为。
- 若 sanity 中进程未自行退出：结果为 `SANITY_FAIL(missing:graceful-exit)`，只记录 `closeMainWindowRequested` 与 `aliveAfterWindow`，**不 Kill**，由 prometheus 按窗口规则处理残留进程。
- 游戏目录部署件、存档、配置一律不改；`build/lane-297-a1/` 只读；本 lane 证据只写 `build/lane-297-a2/`。

## 9. 产品窗 attempt-1 死锁与 a2-2 修复（2026-10-24）

- attempt-1 结果（prometheus，非产品失败）：`multiplayer_mod/build/lane-297-a2/receipt-product-native-20261024-297-a2-p1.json` = `INVALID(fixture-ready)`；`launch-chain-A.json` = `LAUNCH_CHAIN_OK`（chainloaderStarted/fixtureLoadingSeen @3.08s，候选 4B41B945… 与夹具都真加载）⇒ **隔离修复有效**，失败在握手/入场编排。
- 事实链（file:line）：
  - `player.log:353/357` `Doing startup foyer checks!` / `Attempting to generate flow: Foyer Flow`；`:82` mod 规则「Foyer front door waits for the full online party…」。
  - `src/EtgMultiplayerFoyerGate.cs:34-44` prefix 拦原生 `FoyerGungeonDoor.OnTriggered`；`:87-111` `TickFoyerGate/EvaluateFoyerGate` 要求 lobby 成员全部在 party door `ExitGateRadius` 内（present/required，required>=2）才 `RequestLobbyStart()`。
  - 旧夹具只在 `GameManager+PrimaryPlayer+room` 后写 ready（旧 `RealPlayRoomSnapshotFixture.cs:240-282`），旧 runner 只在 A ready 后起 B（旧 `run_room_snapshot_fixture.ps1:562-566`）⇒ 三方互锁：A 等 B 才离大厅 / B 等 A ready / ready 要求已在战斗房。
  - 另：a1 runner 从未传 `-etgm-autohost`/`-etgm-listen`/`-etgm-connect`，即使 B 起了也不会入会话；主线 probe 的成熟写法见 `tests/run_real_play_probe.ps1:1006-1009`。
- a2-2 修复（只动本 lane 的 runner+fixture；共享文件只读、未改）：
  1. **会话参数**（runner `New-LaunchArguments -WithSession`，复刻 `tests/run_real_play_probe.ps1:1006-1009`）：A = `-etgm-autohost -etgm-listen <BasePort>`，B = `-etgm-listen <BasePort+1> -etgm-connect 127.0.0.1:<BasePort>`（BasePort 默认 19441；admission 先试绑 19441/19442）；`-SanityLaunch` 不传这些，隔离/启动形状不变。
  2. **握手解耦**：A 在 `PrimaryPlayer` 就绪（大厅）即写 `fixture-ready-A.txt`（内容 `suiteRunId|pid|role|stage|lobby|frame`，日志 `room-snapshot ready written at lobby…`），runner 据此起 B；**case 仍在 `!IsFoyer` 且真进战斗房后才开始**。
  3. **foyer 入场编排**（复刻 `tests/FourPlayerFoyerScenario.cs:119-136` 与 `tests/RealPlayProbe.cs:1566-1607` 的既有模式，不新造产品通道）：`EnterSharedRun()` = 等主菜单（`MainMenuFoyerController.Initialized` 反射）→ `NewGameInternal` → 选角（`FoyerCharacterSelectFlag.CanBeSelected` + `Foyer.Instance.OnSelectedCharacter`）→ 等 `PrimaryPlayer` → 等 mod 反射字段 `lobbyFoyerMask/lobbyMembers == (1<<roles)-1` → host `InitializeForRunWithSeed(seed)` → 双方 `WarpToPoint` 到 `foyerPartyDoor.specRigidbody.UnitCenter + down*1.5`（每 2s 重试）→ 等 `!IsFoyer`。mod 实例经 `Chainloader.PluginInfos["com.local.etg.multiplayer"].Instance` 反射取得（不引用产品 dll、不改 src）。
  4. **新顺序**：A 起（autohost/listen）→ 主菜单/选角 → 大厅写 ready → runner 起 B（connect）→ B 同样入场 → roster 满 → host 播 seed → 双方 warp 到 party door → mod 门禁开跑 → `!IsFoyer` → 各自 `SeekCombatRoom` → 9 case/role → suite。**为什么不再死锁**：ready 只依赖大厅 player（不再依赖战斗房），B 在 A 等 roster 前就被拉起；会话走本地 UDP；门禁 assembly 由夹具主动 warp 满足；case 判据/收据形状/阈值全部未动。
  5. **失败分类**：入场编排失败写 `INVALID(foyer:main-menu|new-game-hook|character-select|no-player|roster|departure-timeout)`（suite 收据照常写，非 `SNAPSHOT_OBSERVED`），**不算产品失败**；runner 侧原有 `INVALID(launch-chain)` 保留。

## 10. attempt-2 交门前离线门与启动守卫（2026-10-24 05:41 +08，全部离线，未跑游戏）

| 门 | 命令 / 产物 | 结果 |
|---|---|---|
| compile-only | `-CompileOnly -OutputDirectory build/lane-297-a2/compile2-20261023214149` | `COMPILE_ONLY_PASS exit=0 psParseErrors=0`；DLL sha256 `0490C57F07E2F94729ED6C01B5696422762738B6267AAAF142841BF5ED0E380E`、52,736 B；`compile-result.json` |
| PS7 AST | `build/lane-297-a2/offline/ast-check.ps1` | `PS_AST_ERRORS=0` |
| analyzer selftest | `python tests/analyze_room_snapshot.py --selftest` | `SELFTEST_PASS 8/8`，exit 0 |
| PlanOnly | `-PlanOnly -Actions snapshot,rewind,respawn -Repeat 3 -Roles A,B` | `PLAN_ONLY cases=9 roles=A,B estimatedWindowSeconds=165`（9 case/role、18 total 不变） |
| List | `-List` | exit 0，字段不变 |
| ValidateOnly | `-ValidateOnly -Actions snapshot,rewind,respawn -Repeat 3 -Roles A,B` | `INPUT_VALIDATED_NOT_RUN`、`caseCountPerRole=9`、`nativeUnityExecution=false`、`productAcceptance=false` |
| SanityLaunch DryRun | `-SanityLaunch -SanityRunId sanity-gate2-<ts> -SanityTimeoutSeconds 90 -FixtureDll <compile2 DLL> -DryRun` | `SANITY_DRY_RUN_NOT_LAUNCHED`、`timeoutSeconds=90`、`outputDirectoryExists=false`；四路径值仍带引号且含完整母串 |
| LaunchGame DryRun | `-LaunchGame -DryRun -UserAuthorizedLive -SaveProtectionWaived ...`（完整 argv 见 §10.1） | `DRY_RUN_NOT_LAUNCHED`、`outputDirectoryExists=false`、`launchGuards` 见下表 |

- 证据目录：`build/lane-297-a2/offline/{launchgame-dryrun.json, sanity-dry-run-a2-2.json, validate-only.json, planonly.json, list.json, analyzer-selftest.log, ast-check.ps1}`、`build/lane-297-a2/compile2-20261023214149/compile-result.json`。

### 10.1 启动守卫表（Lead 硬门；取自 `launchgame-dryrun.json` 原文）

| 键 | 值 |
|---|---|
| `launchGame` | `true` |
| `dryRun` | `true` |
| `userAuthorizedLive` | `true`（真实 LaunchGame 无此旗拒绝启动） |
| `saveProtectionWaived` | `true`（真实 LaunchGame 无此旗拒绝启动；本 runner **不实现**存档备份/还原，waiver 即明示：产品窗会 `NewGameInternal` 起新 run，可能写 `%USERPROFILE%\AppData\LocalLow\Dodge Roll\Enter the Gungeon`；仓库根 `save_backup` 已有用户备份。若 Lead 要求备份模式，请在 GO 前说明） |
| `saveBackup` | `none: this runner implements no save backup/restore; -SaveProtectionWaived records the waiver` |
| `outputDirectory` | `G:\...\etgm-297-a2\build\lane-297-a2\dryrun-final-20261023214149`（显式绝对路径） |
| `outputDirectoryExists` | `false`（fresh 检查通过） |
| 候选/夹具 | `candidateSha256=0FB286FF…`（dry-run 用 a1 保留候选示例；attempt-2 GO 必须换成本轮保留候选）、`fixtureSha256=0490C57F…` |
| A 末段 argv | `… -logFile "<abs>\root\A\player.log" -etgm-autohost -etgm-listen 19441` |
| B 末段 argv | `… -logFile "<abs>\root\B\player.log" -etgm-listen 19442 -etgm-connect 127.0.0.1:19441` |

## 11. 提交

- 同批提交：`tests/run_room_snapshot_fixture.ps1`、`tests/RealPlayRoomSnapshotFixture.cs`、`docs/current/issue297-a2-launch-isolation-20261024.md`（docs 与实现同批，按 sisyphus 要求）。
- attempt-1 提交：`507959b`（base 9074ce2，已合入 main）。
- attempt-2 提交：rebase 后 base=当时 main（`329ac58` → `c783b0e` → `9cd7d1a`，每次 rebase 后重算）— `tests/run_room_snapshot_fixture.ps1`（引号化/会话参数/加载链早期门/`-SanityLaunch`/launchGuards）、`tests/RealPlayRoomSnapshotFixture.cs`（sanity 分支/foyer 入场/握手解耦/peer 屏障）、本文档。
- 三个 base 下本 lane 的 2 个实现文件逐字节相同（#86/#90/#85 的 shared registration 未碰它们）⇒ `patchHash` 稳定：`63D2FB38D8C66B9E121E59DB698C537DEB541457EC8B216AC56A20CC00D7F896`、21,618 B。
- `patchHash` = `git diff --binary <当时 main>..HEAD -- src tests` 直写文件后的 sha256（byte-exact，不经 PowerShell 管道）。
