# #298 lane a2：Boss 房回卷/Intro/装饰恢复夹具——启动隔离修复、sanity 与产品窗编排（tests-only）

- 日期：2026-10-24 (+08) | owner：hephaestus-298-a2 | 票：#298 | 任务板：task-25
- worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-298-a2`（分支 `wt/298-a2`）
- base：**5024d3f**（建 worktree 时 main == origin/main；#88/#90 的 main 前进不影响本 lane 文件，sanity 阶段按 Lead 指示不 rebase）
- 性质：**tests-only**。不改 src、不跑原生、不写票面。本 lane 负责把 attempt-a1 已合入的夹具**修到能在实机跑出数据**：启动隔离、加载链早期门、全部等待口径、真实三旗、存档备份/只比对，以及产品窗编排。
- productAcceptance 恒 `false`；sanity 通过 ≠ 产品通过。
- 重放说明（lane 298-a3，2026-10-24）：本文件是 a2 窗的一手记录，由 lane a3 按 a2 交付 patch（`build/lane-298-a2/issue298-a2-6517650.patch`，sha256 `4FE85948F3ED03EBCBE34F1CF6E0F5181F8DC9750FA363739C0370146E9DB4F9`）原文重放提交，未改正文；a3 的双进程编排、候选路径收窄例外与窗口结果见 `docs/current/issue298-a3-native-window-20261024.md`。

## 1. attempt a1 事实与 a2 范围

attempt a1 的夹具（7 文件 +3817 行，已在 main）从未在 native 跑成：它的 runner 与 #297 attempt-1 同一套启动/等待写法，而 #297 已被实机证明在

1. `Start-Process -ArgumentList` 未引号化（路径含空格被截断 ⇒ doorstop 拿不到 tree-internal preloader ⇒ **夹具根本不加载**），
2. `ready` 与「已进战斗房」互锁 / 主菜单 90s 一次性 deadline，
3. 编排侧 120s 死线

三处失败（见 `docs/current/issue297-a2-launch-isolation-20261024.md` §1/§7/§9）。a1 runner 的引号化已存在（旧 `:271-277`），但**没有**加载链早期门、**没有** `-SanityLaunch`、**没有**真实三旗参数，且等待口径仍是 `while (-not HasExited)` 只轮询 `fixture-error.txt` 的哑等；夹具侧主菜单 90s / 选角 40s / 玩家 40s / floor 60–180s / 战斗房 15s 全是短 deadline，且失败串不带诊断值。

a2 只做这些修复，不改收据契约、不改 `analyze_boss_restore.py` 判据、不改共享四文件（`RoomSnapshotReceipt.cs` / `RealPlayProbe.cs` / `RealPlayProjectileInstanceArena.cs` / `run_real_play_probe.ps1` 只读）。

## 2. 启动隔离路线：复用主线成熟形态（不往树里搬 winhttp/EtG_Data）

- **采用 (b) 复用主线成熟路径**（与 #297 §2 同一结论）：树形状只 `BepInEx/`；启动 `<game>/EtG.exe`、`-WorkingDirectory <tree>`；`--doorstop-target` 显式引号化并指向**树内** `BepInEx/core/BepInEx.Preloader.dll`；BepInEx root 由 preloader 位置决定 ⇒ 日志/插件 root 都在树内。
- **不采用 (a) 树内补齐 doorstop 依赖**：`winhttp.dll` 只从 exe 同目录加载，树内副本惰性；要让树内 doorstop 生效必须搬 `EtG.exe`/`UnityPlayer.dll`/`EtG_Data`（junction/大拷贝），引入新原生面且与主线已验证路径不一致。派单里的「补齐 winhttp.dll + doorstop_config.ini 到树内」按 #297 §2 的实证结论**不成立**，本 lane 以「引号化 + 树内 preloader + 游戏目录 loader」证明 root 落在树内（sanity 判据 ii 的负控）。
- **加载链早期门**（a1 缺）：每次启动 ≤30s 内读树内 `BepInEx/LogOutput.log`，必须同时出现 `Chainloader started` 与 `Loading [Boss Room Restore Fixture`；缺任一行立即 `INVALID(launch-chain)`（带 log/logBytes/两个布尔/lastSignal/末 3 行），不再盲等 1200s。
- 证据：sanity 判据 i/ii；产品窗每 case 写 `launch-chain-<case>.json`。

## 3. `tests/run_boss_restore_fixture.ps1` 改动（344 → 984 行）

1. **真实三旗**：新增 `[switch]$UserAuthorizedLive`、`[switch]$SaveProtectionWaived` 与 `[switch]$LaunchGame` 一起在真实启动门强制（dry-run 也拒绝缺旗）；删除旧 `:205-207` 的硬写自证 `Assert-ProbeLaunchMode ... $true $true $true`，改为传 `([bool]$UserAuthorizedLive)`/`([bool]$SaveProtectionWaived)`。
2. **冻结启动器 = runner 自身**：`-LaunchGame` 段内含 `$splat = @{ LaunchGame = $true; UserAuthorizedLive = $true; SaveProtectionWaived = $true; CandidateManifest/OutputDirectory/Case/Repeats/Seed/CameraView/TimeoutSeconds/NativeWindowId ... }`（11 键，全部是 param() 声明的参数）；静态门 `tests/tools/check-launcher-binding.ps1 -Launcher <本文件> -Runner <本文件>` 直接读该块。理由：write_scope 只允许本票 4 个实现文件，新增 `tests/*launcher*.ps1` 超出范围；同文件即启动器可保证「checker 读到的参数集」=「真正执行的参数集」。
3. **`-SanityLaunch [-DryRun]`**（配 `-SanityRunId`、`-SanityTimeoutSeconds` 30–120 默认 90、可选 `-FixtureDll`）：只起 A 端一条；树形状 / 引号化 / loader 预检（游戏目录 `winhttp.dll`+`doorstop_config.ini enabled=true`）/ 已有 EtG 进程拒绝 / 输出目录必须全新；`-DryRun` 只打印 plan（含完整 argv、绝对 out、`outputDirectoryExists`、四判据清单、loader 预检），不建目录不启动；真跑时窗内自编译夹具（无 `-FixtureDll` 时）→ 建树 → 启动 → 轮询日志/标记/进程，超时只 `CloseMainWindow()` 且总时长 ≤115s，**从不 Kill**；写 `sanity-result.json`（4 checks 各带 evidence、process、launch、loader、uncovered、productAcceptance=false）与 `launch-argv.json`。
4. **产品窗 `-LaunchGame`**：三旗 + `-CandidateManifest` 强制（dry-run 可省）；loader 预检；每 case 一棵独立树；**每 case 独立 deadline**（修 a1「一次性 `$deadline` 跨 3 次启动」的 bug），默认 `-TimeoutSeconds 1200`（下限 300）；轮询循环每 5s 打 `WAIT case=... exited/logBytes/done/error/suite/lastSignal`（`lastSignal` 直接取夹具每 5s 的诊断行，含 `menuFound/hasGameManager/isLoading/initialized/isFoyer/foyerMask/roster/currentRoom`）并落 `wait-diagnostics.log`；失败串带同组值（`INVALID(launch-chain)` / `INVALID(harness-truncated)` / `INVALID(exit-code)` / `INVALID(no-done)` / 夹具自己的 `INVALID(foyer:<step>:...)`）。
5. **存档**：开窗前 `Get-ProbeSaveSnapshot` 全量快照 + `Copy-ProbeFullSaveBackup` 到 `<out>/formal-save-backup`（逐文件 sha/长度校验）+ `save-before-manifest.json`；窗后 `Get-ProbeSaveAudit -ExcludeRelative Analytics` 写 `save-after-audit.json`，**只比对，绝不还原**；`run-result.json` 记 `saveProtectionWaived=true`、`save.conclusion`（FORMAL_SAVE_UNCHANGED/CHANGED）、`save.changed[]`、`formalChanged/Added/Missing[]`、`failures[]`。
6. **证据留存**：收尾删除每个 runtime 的 `BepInEx/`、`save/` 前，先把树内 `BepInEx/LogOutput.log` 复制到 `<out>/logs/<case>.LogOutput.log`；`player.log` 保留。
7. 其余（catalog/contract 校验、DTO freeze、候选 manifest 门、`-List/-ValidateOnly/-CompileOnly/-Analyze/-SelfTest`、`compile-result.json`）保持 a1 语义，另在 compile 回执追加 `psParseErrors`。

## 4. 夹具改动（`RealPlayBossRoomRestoreFixture.cs`）

1. **sanity 分支**：`-etgm-boss-sanity <runId>` ⇒ 通过既有树守卫/identity 读取后**不进 case**、**不写任何产品收据**，写树内 `sanity-ready-A.json`（schema/kind/status/suiteRunId/pid/role/mode/root/output/bepInExRoot/fixture+candidate+deployed sha/argv/frame/gameManagerReady/utc），随后 `SanityQuit()` 等 `GameManager.Instance != null`（≥300s + 每 5s 诊断）→ 补写 `READY_QUIT`/`gameManagerReady=true` → `Application.Quit()` 优雅退出留 exit code。
2. **全部等待 ≥300s 且每 5s 诊断**：`Wait(label,predicate,seconds)` 加 **300s 地板**（低于地板直接 `INVALID(schema)` 自证），满足/超时都打 `wait <label> <secs> ... menuFound=..;hasGameManager=..;isLoading=..;initialized=..;isFoyer=..;foyerMask=..;roster=..;currentRoom=..;frame=..`；超时抛 `INVALID(foyer:<label>:k=v,...)`。`WaitVisibilityAdmitsReset` 同口径 300s。
3. **调用点抬升**：主菜单 90→300、选角 40→300、玩家生成 40→300、foyer 门→floor 60→300、floor ready 180→300、战斗房进入/离开 15→300、reset 可见性 5→300。
4. `foyerMask/roster` 由 mod 插件实例反射读取（`Chainloader.PluginInfos["com.local.etg.multiplayer"].Instance` 的 `lobbyFoyerMask/lobbyMembers`，读不到记 `n/a`）；不引用产品 dll、不改 src。
5. 失败串带诊断：`INVALID(no-boss-room:...)`、`INVALID(foyer:main-menu-missing:...)`、`INVALID(foyer:party-door-missing:...)`、`INVALID(foyer:floor-ready:...)`、suite 截断 `INVALID(harness-truncated:...)`。
6. 心跳 10s 行附同一组诊断；fixture 默认 `timeoutSeconds` 900→1200、argv 下限 300。

## 5. 等待超时表（硬要求逐项）

| 位置 | 旧 | 新 | 诊断 |
|---|---|---|---|
| runner 每次启动（每 case） | 一次 900s 共享 deadline | **每 case 1200s（下限 300）** | 每 5s `WAIT` 行 + `wait-diagnostics.log` |
| runner 加载链早期门 | 无（盲等） | ≤30s，两行缺失即 `INVALID(launch-chain)` | `launch-chain-<case>.json` + lastSignal |
| 夹具主菜单 | 90s | 300s | 5s |
| 夹具选角 | 40s | 300s | 5s |
| 夹具玩家生成 | 40s | 300s | 5s |
| 夹具 foyer 门→floor | 60s | 300s | 5s |
| 夹具 floor ready | 180s | 300s | 5s |
| 夹具战斗房进入/离开 | 15s | 300s | 5s |
| 夹具 reset 可见性 | 5s | 300s | 5s |
| 夹具 suite 墙钟上限 | 900s | 1200s（argv 下限 300） | 失败串带诊断 |
| sanity 总窗 | — | ≤120s（默认 90s），超时只 CloseMainWindow | 每 5s `WAIT sanity` |

## 6. 单进程（role A）与「握手死锁」自查——需要 Lead 明确裁决的差异点

- #298 v1 收据契约是**单进程 role A**：`roleA="A"`、`roleB=null`，`uncovered` 必须含 `B_SIDE_NOT_OBSERVED`（`issue298-boss-room-restore-fixture.md` §3/§6.1，analyzer 对 `roleB != null` 直接判负控失败）。因此本票**不拉起 B 端**；派单里「A 大厅写 ready → 起 B → 等 roster → host InitializeForRunWithSeed → 双方 WarpToPoint → 等 !IsFoyer」是 #297/#88 的**双进程**形态，若要照搬到 #298，等价于改 v1 契约（`roleB`、B 侧观测、analyzer 负控），属于扩范围，请 Lead 决定是否豁免。
- 单进程为什么不回退到「互锁」：`src/EtgMultiplayerFoyerGate.cs:34-44` 的 prefix 只在 `plugin.hosting || plugin.IsClient` 时接管 foyer 门（并返回 false 拦截原生 `OnTriggered`）；本 runner **不传** `-etgm-autohost/-etgm-listen/-etgm-connect`，mod 处于非会话态 ⇒ prefix 直接 `return true`，vanilla 路径放行；夹具走 `NewGameInternal → 选角 → InitializeForRunWithSeed(seed) → WarpToPoint(party door + down*1.5) → 等 !IsFoyer`，没有 roster 依赖，因此不存在 #297 attempt-1 的三方互锁。
- 夹具侧 roster/foyerMask 诊断值仍照打（读不到就是 `n/a`），失败的 `INVALID(foyer:...)` 串同样带这七值。

## 7. 离线门（本 lane 实跑，全部未跑原生）

| 门 | 命令要点 | 结果 |
|---|---|---|
| compile-only | `-CompileOnly -OutputDirectory build/lane-298-a2/compile-20261024-0604` | `COMPILE-DONE exit=0 psParseErrors=0`；fixture DLL sha256 `E8EFA6527C45D7C4375D8E3D43D6277193C8D60EFE1FA18D6EBAA7214E793749`、61,440 B；DTO sha256 `36DC018F…D7DF` |
| PS7 AST | `build/lane-298-a2/offline/ast-check.ps1`（Parser::ParseFile） | `PS_AST_ERRORS=0` |
| analyzer self-test | `-SelfTest` | `SELFTEST OK`：正控 9 receipts + 3 suite parts；13 类负控全拒 |
| list | `-List` | 3 case（intro-off/on/mid，repeats 3） |
| sanity DryRun | `-SanityLaunch -SanityTimeoutSeconds 90 -DryRun` | `SANITY_DRY_RUN_NOT_LAUNCHED`；`outputDirectoryExists=false`；argv 四路径值均带引号且含完整 `Enter the Gungeon` |
| launch DryRun | `-LaunchGame -DryRun -UserAuthorizedLive -SaveProtectionWaived` | `DRY_RUN_NOT_LAUNCHED`；`launchGuards` 三旗 true / out 绝对且不存在 / etg=0；三 case argvByCase 齐全 |

静态门（launcher==runner）：`tests/tools/check-launcher-binding.ps1` 输出 `extraKeys=[]`、`duplicateKeys=[]`、`launchGame/userAuthorizedLive/saveProtectionWaived=true`、`outputDirectory` 绝对且 `outputExists=false`、`candidateSha256` 与 GO 一致、`etgProcesses=0`；`missingKeys` 恒为 `ProductPath/Projectile*/ProbeProfile/TeammateCapture/BossPresentation*` 这 9 个 **probe-runner 专属**键（checker 的 required 列表硬编码 `run_real_play_probe.ps1`），因此 checker exit=1 不代表 #298 绑定缺陷——与 #297 交付记录 §4.2「非 probe runner 用 extraKeys 证明绑定」同一口径。

## 8. sanity 窗（≤120s，只 A 端）

    pwsh.exe -NoProfile -File ".../etgm-298-a2/tests/run_boss_restore_fixture.ps1"       -SanityLaunch -SanityRunId sanity-298-a2-20261024-<HHMM> -SanityTimeoutSeconds 90       -OutputDirectory ".../etgm-298-a2/build/lane-298-a2/sanity-20261024-<HHMM>"

- 夹具 DLL：不给 `-FixtureDll` 时窗内编译（同一源码，同一 DTO）；也可给预编译 `E8EFA652…`。
- 四判据见 §3.3；注意加载链正则用**本票插件标题** `Loading [Boss Room Restore Fixture`（不是 #297 的 `Room Snapshot Fixture`）。
- 期望：`SANITY SANITY_PASS checks=launch-chain:True,bepinex-root:True,fixture-ready:True,graceful-exit:True exit=0 seconds≈10-40`。
- 证据：`<out>/sanity-result.json`、`launch-argv.json`、`root/A/BepInEx/LogOutput.log`、`root/A/sanity-ready-A.json`、`root/A/player.log`（收 lane 前复制出 worktree）。

## 9. 产品窗（独立 GO；本票最多 2 次 native 窗）

    pwsh.exe -NoProfile -File ".../tests/run_boss_restore_fixture.ps1"       -LaunchGame -UserAuthorizedLive -SaveProtectionWaived       -CandidateManifest "<RetainCandidate result.json 绝对路径>"       -Case all -Repeats 3 -CameraView room -Seed 17317 -TimeoutSeconds 1200       -NativeWindowId 298-a2-p1       -OutputDirectory ".../etgm-298-a2/build/lane-298-a2/product-20261024-<HHMM>"

- 一次窗口内 3 次顺序启动（intro-off / intro-on / intro-mid），每次 3 repeat；首启 repeat 0 为自然进场 + pristine 装饰基线，repeat 1/2 为 fixture-replay 且装饰基线非 pristine（`UNCOVERED(decoration-baseline-not-pristine)`）。
- 三条票面判据**逐条独立**：Intro 恢复 = 每 path N=3 相位/repeat 类型 + analyzer `intro-trigger` 复核；装饰恢复 = 仅 repeat 0 的逐项 diff + analyzer 独立重算（N=1/path）；rewind = after-rewind 快照 + Path V 前置 + reset 仪器行。
- 收口：产品窗若仍 0 数据且归因夹具/编排侧，本票按 Lead 口径记「卡住了」，不叠第三个窗口。

## 10. sanity 窗 attempt-1（2026-10-24 06:07，prometheus 执行）与修复

- 结果：**隔离成功、夹具启动即死**。树内 `LogOutput.log` 有 `Chainloader started` 与 `Loading [Boss Room Restore Fixture 1.0.0]`（launch-chain 判据成立）；失败在夹具 `Awake → Initialize`：`System.InvalidOperationException: Boss restore catalog invalid.`（旧 `RealPlayBossRoomRestoreFixture.cs:213-218`）。
- 归因：catalog 文件本身合法（`tests/fixtures/boss-room-restore/cases.json`，schema=1/issue=298/3 cases）。失败子句只能落在 `catalog == null || schema != 1 || issue != 298 || cases == null || cases.Count == 0`；结合 Unity 2017.4 的 `JsonUtility.FromJson` 行为，判为 **List<BossRestoreCaseV1> 未反序列化**（Unity 的托管序列化器在插件程序集 DTO 上的已知不可靠面）。这一条在离线不可复现（JsonUtility 需要引擎原生入口），所以修复方式是**不再依赖它**并给出可离线证明的等价实现。
- 修复 1（解析）：新增**托管 JSON 读取器**（`BossRestoreJson`，只用 System/Collections/Text），catalog 与 request 都由它解析；`Awake` 的失败串改成 `INVALID(fixture:catalog:...)` 并带 path/head。
- 修复 2（诊断前置）：identity/argv/夹具 sha 在**任何解析之前**读取；sanity 模式在解析前先写 `sanity-ready-A.json`（status=`READY_EARLY`），解析成功后再写 `READY`，退出前写 `READY_QUIT`。这样即使 Awake 后段抛异常，`fixture-ready`/`bepinex-root` 判据仍有可评估证据。
- 修复 3（归因）：runner 的 sanity 结果新增 `classification` 与 `fixtureError`；夹具错误串命中 `fixture:catalog` 时整窗记 **`INVALID(fixture:catalog)`**，不把「Awake 死 ⇒ 没写标记」误报成 `bepinex-root` 违规。本次 attempt-1 实测 `logInsideTree=true`、游戏目录 `LogOutput.log` sha 前后不变 ⇒ **隔离本身没有失败**。
- 修复 4（离线门）：新增 `-CatalogCheck`。它把夹具源码里 `// ===== catalog-json-begin/end =====` 之间的**同一段 DTO + 解析器源码**抽出来，编成 console 检查程序，对同一份 catalog 打印 `cases.Count` 与首个 case id；同时记录 catalog/fixture/region/exe 的 sha256。
- 修复 5（JsonUtility 取证）：sanity 窗口内新增 `jsonutil-probe`（`<out>/root/A/jsonutil-probe.txt` + 日志行）：对同一 catalog 跑 `JsonUtility.FromJson` 计 cases、对内存对象跑 `ToJson→托管解析`、再对 `SuiteReceiptV1` 的 list 做一次写读核对。这样第二次窗能同时回答「JsonUtility 到底丢没丢 list」和「共享 DTO 的 suite list 能否落地」。
- 标记文件改为**托管 writer 输出**（`BossRestoreJson.Quote` + 临时文件原子替换），marker 不再依赖 JsonUtility。
- 预算：Lead 裁定本次「启动即死、0 case、无 in-game 时间」**不消耗产品窗**；sanity 重跑最多 2 次（attempt-1 计第 1 次）。

## 11. 边界 / UNCOVERED（原样保留）

- `UNCOVERED(B_SIDE_NOT_OBSERVED)`（单进程 role A）、`UNCOVERED(DECORATION_RESTORE_FIDELITY_UNPROVEN)`、`UNCOVERED(no-coverage)`（无外部采样器）、`UNCOVERED(decoration-baseline-not-pristine)`（repeat 1/2）与 a1 文档 §6 其余项不变。
- 本 lane 不改 `src`、不改正式部署件、不改存档（只备份+比对）、不改共享四文件；不跑原生（原生只有 prometheus）。
- 29 Boss 逐票、3/4 人客机、Boss Rush 不在本票范围；本夹具是支撑，不替表现票下结论。

## 12. sanity 第 2 窗结果（2026-10-24 06:18，sanity-20261024-1050）与两次修复

- 四判据全 True：launch-chain（树内 `Chainloader started` + `Loading [Boss Room Restore Fixture`）、bepinex-root（树内 `BepInEx` + 游戏目录日志 sha 不变）、fixture-ready（早期/最终标记 pid/suiteRunId/role）、graceful-exit（exit=0、selfExited、无 force kill、wall=17.87s）。
- 窗级分类 `INVALID(fixture:init)`，fixtureError=`INVALID(harness-truncated):suite wall clock exceeded 1200s ... frame=1`：根因是 `Update()` 用 `DateTime.UtcNow - suiteStartedUtc` 算 deadline，而 sanity 分支在给 `suiteStartedUtc` 赋值前就 `return` 了，默认 `DateTime.MinValue` 让 elapsed 变成天文数字；与 1200/90 参数无关。
- 修复 A（deadline）：sanity 分支先赋 `suiteStartedUtc/launchStartUtc`；`Update()` 在 sanity 模式直接返回，并在 `suiteStartedUtc == DateTime.MinValue` 时不做 deadline 判定；比较统一走 `BossRestoreClock.Exceeded(elapsed, limit)`；失败串带 `elapsed=` 实测值。`-etgm-boss-timeout` 解析下限从 300 降到 30（sanity 用 90，产品 runner 仍强制 ≥300）。
- 修复 B（writer）：窗内 `jsonutil-probe` 证明 JsonUtility **双向丢 List**（读 3→0；写 3→131 字符；往返 -1）。所有收据/快照改用托管 writer `BossRestoreJsonWriter`（反射遍历 public 实例字段，支持 string/bool/整数/float/double/enum/IList/嵌套对象），marker 也已改为托管输出。
- 强制自检：`WriteReceipt`/`WriteSuite`/`WriteSnapshot` 落盘后立刻用托管 reader 从**文件**读回，断言 `readCount == writeCount`；计数写 `receipt-integrity.json`（kind/path/serializer/writeCount/readCount/passed）。本应非空的列表若写入 0 条 → 显式 `INVALID(fixture:empty-list)`。
- 负控改写：`diff-detects-perturbation` 不再用 JsonUtility 往返，改为原地改 `baseline.decorations[0].posX` 后重算 diff、finally 还原；schema 两控改查 `"field":null` + `IsHex64`。

## 13. 产品窗 argv 草案（离线 DryRun 已通过，未启动）

```powershell
pwsh.exe -NoProfile -File "<lane>/tests/run_boss_restore_fixture.ps1"   -LaunchGame -UserAuthorizedLive -SaveProtectionWaived   -CandidateManifest "<build_review_candidate -RetainCandidate 回执>/candidate-manifest.json"   -OutputDirectory "<lane>/build/lane-298-a2/window-298-20261024-w1"
```

- out 必须是不存在的绝对 build 子目录（`window-298-20261024-w1`）；不传 `-Case` 即 3 case × 3 repeats。
- `-CandidateManifest` 是产品窗硬要求（`run_boss_restore_fixture.ps1` 的 LaunchGame 分支拒绝缺失）；无回执时 DryRun 可省略，但真窗必须给，否则 `candidate.sha256` 为空会让夹具报 `INVALID(fixture:identity)`。
- DryRun 结果：`status=DRY_RUN_NOT_LAUNCHED`、三旗 true、out 绝对且不存在、etg=0、candidateSha=null；`argvByCase` 3 条（每 case 同一棵树 `<run>/A`，`-etgm-boss-root <run>`）。
- 分析器 root=`<run>`：suite 在 `<run>/suites/<case>.json`，cycle 在 `<run>/A/cycles/`，日志在 `<run>/A/logs/`。

## 14. 产品窗（2026-10-24 06:40–06:50，out nonce go4d2e）→ 单进程无法越过 Foyer 门

### 14.1 窗口事实（全部来自落盘文件，未做主观推断）

| 项 | 值 |
| --- | --- |
| out | `build/lane-298-a2/window-298-w1-go4d2e`（绝对路径见 wait-diagnostics 抬头） |
| executor | prometheus（本 lane 未启动任何游戏进程；锁文件 `<out>.launcher-lock` 由 launcher 写出：`pid=33684 ... window=window-85a2aa17`） |
| runner | `tests/run_boss_restore_fixture.ps1` sha256 **81568898…**（compile-result.json 的 `sources[kind=runner]` 同值） |
| 夹具源 | fixture `A210E4E7…`、observe `FDAA84F7…`（compile-result.json `sources`） |
| 夹具 DLL | `B5EDA8E6…`（`compiled/BossRoomRestoreFixture.dll` == `A/BepInEx/plugins/BossRoomRestoreFixture.dll`） |
| 候选 | `candidate.sha256` = **4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001**；`inputs/EtgMultiplayerMod.dll`、`A/BepInEx/plugins/EtgMultiplayerMod.dll` 复算同值；主检出 `local/issue4-20261024-051812063-3b802902/EtgMultiplayerMod.dll` 复算同值（与 GO 时给的 4B41B945… 逐字节一致） |
| 已部署插件 | 54EB31AA…（`deployed.sha256`） |
| 加载链 | `launch-chain-intro-off.json`：`LAUNCH_CHAIN_OK`，chainloader 3.7 s、fixture loading 3.7 s |
| 结果面 | **0** cycle 收据（无 `A/cycles/`）、**0** suite part（无 `suites/`）、无 `done.txt`、无 `fixture-error.txt`、无 `run-result.json`（prometheus 按授权收窗，launcher 被外部终止） |
| 证据原文 | `A/BepInEx/LogOutput.log`（851 KB，含 fixture `catalog path=… chars=1334 sha=1F67773B…` 与 `start suite=85a2aa17…-intro-off cases=3 repeats=3 seed=17317 floor=tt_castle`）、`wait-diagnostics.log`（581 s） |

说明：sisyphus 转述的派生 manifest `1B5BD5B6…` 的 json 文件不在本 lane 可见路径内，本 lane 未复算该 json 的 sha；上表候选 sha 是**本 lane 对实际加载文件逐字节复算**的结果。

### 14.2 卡住位置与关键诊断行（原文）

```text
WAIT case=intro-off exited=False;elapsed=581s;logBytes=851080;done=-;error=-;suite=False;lastSignal=[Info   :Boss Room Restore Fixture] wait floor ready 180.1s menuFound=false;hasGameManager=true;isLoading=false;initialized=false;isFoyer=true;foyerMask=0;roster=0;currentRoom=Gungeon Entrance;frame=161919
```

时间线（均由 `wait-diagnostics.log` 记录）：

1. `wait native main menu` 0–90 s：首窗有开场 Intro，`initialized` 先 false 后 true，属正常启动耗时。
2. `wait native character selector / native player` 通过：`Foyer.NewGameInternal` → 选 `PlayerRogue` → `OnSelectedCharacter` → `PrimaryPlayer != null` → `InitializeForRunWithSeed(17317)`。
3. `WarpToPoint(door.specRigidbody.UnitCenter + Vector2.down * 1.5f)` 后等 `!IsFoyer`：**没有发生门转场**，300 s 静默超时后走夹具兜底 `GameManager.LoadCustomLevel("tt_castle")`。
4. 兜底加载后 `currentRoom=Gungeon Entrance`、`isLoading=false`，但 `isFoyer` 仍为 **true**；`WaitFloor()` 的 `FloorReady()` 要求 `!manager.IsFoyer`，因此 `wait floor ready` 再等 180 s 直到外部收窗。

### 14.3 根因（形态不匹配，不是隔离/加载链失败）

- 单进程 role A 既不是 host 也不是 client。mod 的 Foyer 门/大厅路径只在这些角色下接管：
  `src/EtgMultiplayerFoyerGate.cs:34-44`（`FoyerPartyDoorPrefix`：仅在 `hosting || IsClient` 且处于 foyer 时拦截原生门）、
  `src/EtgMultiplayerFoyerGate.cs:87-111`（`TickFoyerGate`：仅 `hosting || IsClient` 才推进集合/开局，`required >= 2` 才 `RequestLobbyStart()`）。
- 本窗 `foyerMask=0 / roster=0` 即「无大厅成员」；单进程没有第二条会话可集合，因此 mod 不会替夹具开局；而夹具只做了「选角色 + 传送到门口」，没有直接调用门的转场入口，原生门在该 harness 下也没有触发。
- 兜底 `LoadCustomLevel` 能加载关卡（`currentRoom=Gungeon Entrance`），但 `GameManager.IsFoyer` 保持 true，于是 `FloorReady()` 的 `!IsFoyer` 永远不成立 → 卡在 `wait floor ready`，**0 条 cycle、0 个 suite part**。
- 结论：**单进程形态无法越过 Foyer 门**（与 #297 同一根因）。下一批需要**双进程 + autohost/listen/connect 与会话编排**：一个进程 host 并让 lobby 达标（`required >= 2`），另一个进程 client 连接并到门口，由 mod 的 `RequestLobbyStart` 推进；或者由夹具显式调用门转场入口并同时修正 `FloorReady` 对 `IsFoyer` 的严格假设（后者只是 harness 侧兜底，不能替代会话编排）。

### 14.4 sanity PASS ≠ 产品覆盖

- sanity 第 2 窗四判据 PASS（launch-chain / bepinex-root / fixture-ready / graceful-exit）只证明：**隔离成立、加载链成立、夹具能进 Awake、进程能优雅退出**。
- 产品窗证明的是另一件事：**单进程 role A 无法产出本票数据**（0 cycle / 0 suite part），因此 #298 的产品覆盖仍为 **UNCOVERED**，不能把 sanity PASS 写成产品通过。

### 14.5 票面结论

- #298 记「**卡住了 / fixture-chain-not-converging**」；票保持 open + lane-blocked。
- 保留证据：本文件、`build/lane-298-a2/window-298-w1-go4d2e/`（launch-chain / wait-diagnostics / compile-result / request.json / save 备份清单）、sanity 第 2 窗目录 `build/lane-298-a2/sanity-20261024-1050/`（含 `jsonutil-probe.txt`）。
- 未覆盖项（原样保留，不改写）：`UNCOVERED(decoration-baseline-not-pristine)`、`UNCOVERED(B_SIDE_NOT_OBSERVED)`。
