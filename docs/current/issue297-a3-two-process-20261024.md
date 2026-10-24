# #297 lane a3：双进程编排（FI-010 修法验证，tests-only 实现说明）

- 日期：2026-10-24 (+08) | owner：hephaestus-297-a3 | 票：#297
- worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-297-a3`（分支 `wt/297-a3`，base `620359b`）
- 范围：**只做双进程编排 + FI-010 修法验证**。改 `tests/run_room_snapshot_fixture.ps1`、`tests/RealPlayRoomSnapshotFixture.cs`、本文档、`docs/current/fixture-common-issues.md` 的 FI-010 条目。不改 `src/`、不改 `tests/RoomSnapshotReceipt.cs`（#297-a1 的 v1 DTO）、不碰共享三文件、不做部署。
- 性质：tests-only。`productAcceptance` 恒 `false`；sanity 通过 ≠ 产品通过。

## 1. 事实链（a1/a2 共 6 次窗口 0 产品数据的根因）

| 证据 | 内容 |
|---|---|
| `build/lane-297-a1/abort-native-20261024-297-a1-w1.json` | 起了 EtG 但树内/游戏目录都没有 BepInEx 日志（argv 路径未引号，a2 已修） |
| `build/lane-297-a2/attempt2-20261024-0520/suite-result.json` | sha256 `B31BAB6315301498948E805A5F0C7F4B50005512CBFF4125BAEFE42EE33B770B`，`INVALID(foyer:main-menu)`，cases=0，roleB=空 |
| `build/lane-297-a2/attempt2-20261024-0520/launch-chain-A.json` | `LAUNCH_CHAIN_OK`：候选与夹具都真加载（`Loading [Room Snapshot Fixture 1.0.0]`） |
| `build/lane-297-a2/attempt2-20261024-0520/player.log:344/348` | `Doing startup foyer checks!` / `Attempting to generate flow: Foyer Flow`；90 s 内无主菜单初始化 |
| `src/EtgMultiplayerFoyerGate.cs:34-44` | prefix 拦截原生 `FoyerGungeonDoor.OnTriggered`，门禁改由 roster 统一触发 |
| `src/EtgMultiplayerFoyerGate.cs:87-111` | `TickFoyerGate` 只在 host 端评估；`required>=2` 且全员在 party door 半径内才 `RequestLobbyStart()` |
| 旧 runner（a2）| A 写 lobby ready 后才起 B ⇒ A 到不了 lobby 时 B 永不启动（单进程耗完整窗） |

**根因（FI-010）**：单进程夹具与 mod 的 Foyer 门结构不兼容——门禁要求「lobby 全员到 party door」才开跑，一个人永远等不到满员；a2 又把「起 B」锚在 A 的 lobby ready 上，形成「A 等 B / B 等 A 启动」的耦合。再叠加夹具缺 `Foyer.DoIntroSequence=false`（主线所有 real-play 夹具都有这一句），主菜单初始化门可能整窗不开。

## 2. 修法（本 lane 实现）

### 2.1 会话与起停顺序（`tests/run_room_snapshot_fixture.ps1`）

- A：`-etgm-autohost -etgm-listen 19441`；B：`-etgm-listen 19442 -etgm-connect 127.0.0.1:19441`（复刻 `tests/run_real_play_probe.ps1:1006-1009`）。
- 起停：起 A → 等 A 的 `session-status-A.json` 里 `listening=true`（UDP 已绑定）→ 错峰起 B。**不再等 A 到 lobby**（a2 的耦合点）。
- 端口/角色/会话显式化：`-BasePort 19441`（预检 19441/19442 free，占用即 `NO-GO(port-in-use)`，不换端口）、`-Roles A,B`、`suiteRunId=<UTC>-<role>`。
- 单一窗口 deadline：`-TimeoutSeconds`（范围 300–900，默认 600）；窗口内**没有任何 <300s 的一次性 deadline**；每 5 s 一行诊断（数据源 = 夹具每 2 s 写的 `session-status-<role>.json`）：
  `diag t=<s> phase=<..> A[state,stage,isClient,mySlot,sessionStarted,isFoyer,listenPort,menuFound,hasGameManager,isLoading,initialized,foyerMask,roster,hosting,peers,history] B[...] ready A:..,B:.. exit A:..,B:..`
- failure 串一律带值（`Get-FailureValues`：state/stage/menuFound/initialized/isFoyer/foyerMask/roster/hosting/peers/mySlot/sessionStarted/partyDoor/exit/ready）。
- 结果落盘：`launch-plan.json`、`launch-chain-<role>.json`、`window-diag.log`、`window-result.json`（含 `sessionPlan`、两端收据 sha、criteria）。

### 2.2 夹具入场状态机（`tests/RealPlayRoomSnapshotFixture.cs`）

1. **Awake**：`Foyer.DoIntroSequence=false`（主线 `RealPlayProbe.cs:165`、`FourPlayerScenario.cs:147` 同款）+ `Application.runInBackground=true`（双窗口不抢焦点），立刻写首份 `session-status-<role>.json`（`stage=armed`）。
2. **boot 双锚点**：`主菜单 `Initialized`` **或** `角色选择已开（`Foyer.Instance.CurrentSelectedCharacterFlag != null`）`二者任一即推进；主菜单就绪时才反射调原生 `MainMenuFoyerController.NewGameInternal`。
3. 选角（原生 `FoyerCharacterSelectFlag`）→ 等 `PrimaryPlayer`；写 `fixture-ready-<role>.txt`（`stage=lobby`）。
4. 等 roster：mod 反射字段 `lobbyFoyerMask == lobbyMembers == (1<<roles)-1`。
5. host `InitializeForRunWithSeed(seed)`；双方 `WarpToPoint(partyDoor.specRigidbody.UnitCenter + down*1.5 + slot 偏移)`（与 `src/EtgMultiplayerFoyerGate.cs:46-50` 的 `FoyerAssemblyPoint` 同点、与 `tests/RealPlayProbe.cs:1633-1634` 同侧的横向偏移），每秒重试；门禁自己 `RequestLobbyStart()` 后等 `!IsFoyer`。
6. 进战斗房 → 原 case 流程（未改判据/阈值/收据形状）。

> 所有等待都是无限循环（由 runner 窗口 deadline 兜底），失败分类由 runner 依据 status 值写 `INVALID(foyer:<stage>)` / `INVALID(window-deadline)` 等，不再由夹具自己 90 s 超时。

### 2.3 产品 3 判据（`criteria-<role>.json`，逐条独立）

每个 rewind case 产 3 行，互不清零：

| id | 判据 | 证据 |
|---|---|---|
| `intro-restored` | reset + 重进房后同一房间且 `visibilityCurrent=true`、`entry.frame` 前进、敌人 >0 | guid/visibility/entryFrame/敌人数 |
| `decorations-restored` | 所有 `decor[]` diff 相等（kind+位置≤1、present/visible/broken/materialState） | `decorDiffs/equal` |
| `rewind-diff` | 所有 diff 行相等（room/enemy/decor；位置≤0.25、血量≤0.5） | `diffRows/equal` |

- 无法评估的行写 `passed=false` + `UNCOVERED(...)`，不静默通过；空列表按 `INVALID(fixture:empty-list)` 分类。
- v1 收据保持 `RoomSnapshotReceipt.cs` 的形状（本 lane 不改 DTO），3 判据走独立文件。

### 2.4 no-jsonutil 与写读往返（硬门 7）

- 新增列表产物（`session-status` 的 `history[]`、`criteria` 的 `criteria[]`、`write-read-check` 的 `rows[]`）全部由夹具自写托管 writer（手写 JSON + 转义）生成。
- 每份写盘后立即读回并计数：`history` 计 `"seq":`、`criteria` 计 `"id":`、`rows` 计 `"artifact":`；`writeCount>0 且 readCount=0 ⇒ INVALID(fixture:empty-list)`，`readCount≠writeCount ⇒ INVALID(fixture:write-read)`。session-status 第二写把测得的计数写回同一文件，runner 直接打印。
- v1 收据仍由 `JsonUtility` 写（契约形状）：写后读回比对 `suite.cases` ↔ `"caseId":`/`"receiptPath":`、每份 case 收据 `snapshots` ↔ `"path":`、`diffs` ↔ `"item":`，结果落 `write-read-check-<role>.json`；不等即 `INVALID(fixture:empty-list|write-read)`。

## 3. 离线门（本 lane 实跑，未跑游戏）

| 门 | 命令 / 产物 | 结果 |
|---|---|---|
| compile-only（CR-C6 修法后，2026-10-24 09:55） | `-CompileOnly -OutputDirectory build/lane-297-a3/compile-20261024095513` | `COMPILE_ONLY_PASS exit=0 psParseErrors=0`；`EtgRoomSnapshotFixture.dll` sha256 `D69D4CFB7551755FAA229246EBB14422521F89ECD472751EB6E48CAA1F881B94`（75,264 B）；`compile-result.json`。csc 未加 `/deterministic`，每次编译 MVID 不同 ⇒ 窗口必须用当次编译产物 |
| PS7 AST（runner） | `Parser::ParseFile` | `PS_AST_ERRORS=0` |
| PS7 AST（窗口助手） | `save-backup.ps1` / `save-compare.ps1` / launcher | 三者 `PS_AST_ERRORS=0` |
| analyzer selftest | `python tests/analyze_room_snapshot.py --selftest` | `SELFTEST_PASS 8/8` |
| List | `-List` | exit 0 |
| ValidateOnly | `-ValidateOnly -Actions snapshot,rewind,respawn -Repeat 3 -Roles A,B` | `INPUT_VALIDATED_NOT_RUN`、caseCountPerRole=9、fixture 源 sha `4BEDEEAE…` |
| PlanOnly | `-PlanOnly -Actions snapshot,rewind,respawn -Repeat 3 -Roles A,B` | `PLAN_ONLY cases=9 roles=A,B` |
| SanityLaunch DryRun | `-SanityLaunch -SanityRunId sanity-native-20261024-gob3d7 -SanityTimeoutSeconds 90 … -DryRun` | `SANITY_DRY_RUN_NOT_LAUNCHED`、timeoutSeconds=90、outputDirectoryExists=false（`build/lane-297-a3/sanity-dryrun-gob3d7.json`） |
| 产品 launcher DryRun | `launch-product-native-20261024-297-a3-gob3d8.ps1 -DryRun` | `CHECKER_AUTHORITATIVE=PASS`、`OUT_HAS_NONCE=True`、`RUNNER_DRYRUN exit=0`（splatKeys=19、extraKeys=0、duplicates=0、三旗=true） |

## 4. sanity 窗（nonce `gob3d7`，≤120 s，只 A 端，prometheus 执行）

```
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile
  -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a3\tests\run_room_snapshot_fixture.ps1"
  -SanityLaunch -SanityRunId sanity-native-20261024-gob3d7 -SanityTimeoutSeconds 90
  -FixtureDll "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a3\build\lane-297-a3\compile-20261024095513\EtgRoomSnapshotFixture.dll"
  -CandidateManifest "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261024-051812063-3b802902\result.json"
  -OutputDirectory "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a3\build\lane-297-a3\sanity-native-20261024-gob3d7"
```

通过条件（4 条全过才放行产品窗）：①树内 `BepInEx/LogOutput.log` 含 `Chainloader started` + `Loading [Room Snapshot Fixture`；②BepInEx root=树内，且游戏目录 `BepInEx/LogOutput.log` sha 前后不变；③`sanity-ready-A.json` 的 `suiteRunId/pid/role` 匹配；④进程自退出 `exit=0`。

## 5. 产品窗（nonce `gob3d8`，双进程，prometheus 执行）

```
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile
  -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a3\build\lane-297-a3\launch-product-native-20261024-297-a3-gob3d8.ps1"
  -Candidate "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261024-051812063-3b802902\EtgMultiplayerMod.dll"
  -ExternalMonitoringRecord "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a3\build\lane-297-a3\extmon-native-20261024-297-a3-gob3d8.json"
  -OutputDirectory "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-297-a3\build\lane-297-a3\window-native-20261024-297-a3-gob3d8"
```

- launcher splat（19 键，全部在 runner 参数表内）：`LaunchGame/UserAuthorizedLive/SaveProtectionWaived=true`、`Mode=room`、`Actions=snapshot,rewind,respawn`、`Repeat=3`、`RoleMode=actor`、`Roles=A,B`、`CameraView=room`、`Seconds=8`、`ObserveFrames=30`、`BasePort=19441`、`TimeoutSeconds=600`、`Python=python`、`CandidateManifest`、`FixtureDll`、`ExternalMonitoringRecord`、`NativeWindowId`、`OutputDirectory`。
- 准入断言：`-Candidate` 必填 + sha 冻结 `4B41B945…1001`；dep 冻结 `54EB31AA…0341`；fixture `D69D4CFB…1B94`；candidate manifest `ok=true/drift=false` 且 retained.sha 一致；extmon 存在（prometheus 窗内落，`tool=none/covered=false`）；out 必须新且含 GO nonce；EtG=0；19441/19442 可绑；采样器 0（隔 3 s 两次）。
- 存档：开窗前 `save-backup.ps1` 备份 `%USERPROFILE%\AppData\LocalLow\Dodge Roll\Enter the Gungeon` → `<out>/save-backup/` + `<out>/save-backup.manifest.json`；窗后 `save-compare.ps1` **只比对不还原**（`<out>/save-compare.json`，`restored=false`）。
- 预计墙钟：A 启动 ~35 s、B 错峰 ~2 s + 启动 ~35 s（重叠）、入场 ~60–120 s、18 份 case ~160 s、退场 ~10 s ⇒ 约 300–420 s；budget 600 s。

## 6. 失败分类与回退

| 情况 | 分类 | 处置 |
|---|---|---|
| 端口被占 | `NO-GO(port-in-use)` | 不换端口、不重试 |
| 加载链断 | `INVALID(launch-chain)` | 带 logBytes/chainloaderStarted/fixtureLoadingSeen |
| A 状态文件始终缺失 | `INVALID(window-deadline)` / `INVALID(fixture:no-suite)` | 带两端 state/stage/peers/exit |
| B 连不上（mySlot=0/peers=0） | `INVALID(window-deadline)`（窗口满时） | 带 hosting/peers/mySlot/isClient |
| Foyer 门仍不开跑 | `INVALID(window-deadline)` + state=`departing` | 带 foyerMask/roster/partyDoor/sessionStarted |
| 写读计数不符 | `INVALID(fixture:empty-list|write-read)` | 带 artifact/field/write/read |
| 产品判据不相等 | 收据 `diffs[]` + `criteria[]`（`passed=false` + reason） | 视 reason 归 FAIL_NATIVE 或 UNCOVERED |

- 产品窗若仍 0 数据：收口「卡住了」，把「双进程也失败」写进 `docs/current/fixture-common-issues.md` FI-010（带 file:line 与日志 sha），不重跑、不改 `src/`、不降判据。

## 7. UNCOVERED（如实保留）

1. 3/4 人、24 Boss 不覆盖；本 lane 只 2 端。
2. `SeekCombatRoom` 的 teleport 寻房路径一旦被用到会记 `ROOM_SEEK_TELEPORT:<room>`（不假定与自然走位等价）。
3. 外部监测：prometheus 窗内记录 `tool=none/covered=false` ⇒ `UNCOVERED(no-coverage)`。
4. 音频/材质像素/粒子观感仍只到对象级记录。
5. 本 lane 离线门通过 ≠ 实机行为通过；sanity 通过只证明加载链与隔离。

## 8. 清理

- 收 lane 时删除：`build/lane-297-a3/`（compile、dryrun、窗口证据副本、存档备份）、worktree、分支 `wt/297-a3`。
- 证据保留：`window-result.json` + `window-diag.log` + `root/*/session-status-*.json` + `root/*/criteria-*.json` + `root/*/suite-result.json`（按窗口需要复制到 prometheus 证据目录后再删）。

## 9. 实测（prometheus 执行、本 lane 只读）

### 9.1 sanity（nonce `gob3d7`，2026-10-24 08:03，≤120 s，只 A 端）

`status=SANITY_PASS`、4/4 checks、exit=0、17.58 s。`sanity-result.json` sha256 `97A456A36B0B09CD4A7911D6E2B93B82F85B372E2AFABA96F94B03A1C9563064`；树内 `LogOutput.log` 17,670 B（sha `D44E8DE0AF3164E0F2E0B4916BDE3E8603E9A7C984D360D0AE5170B222FB5B66`），`Chainloader started`+`Loading [Room Snapshot Fixture` 同现 3.09 s；游戏目录 `BepInEx/LogOutput.log` sha 前后均为 `8C901FFF2C5B523CD5C093529A99184FD095844C6D31290028380DAB3806408C`（隔离成立）；`sanity-ready-A.json` sha `DEEF97E1756A66287A085E1545E28889BBABA2D1212490FEEE705652035BE178`（suiteRunId/pid=33844/role=A 匹配）。

### 9.2 产品窗 gob3e3（NO-GO，未起游戏）

`NO-GO(launcher:out-dirtied-before-runner)`：旧 launcher 把存档备份写进自己的 Out，再交给要求「Out must be fresh」的 runner。已修（备份移到 `<lane>/save-backup-<nonce>/`、写后复验 Out fresh、失败即 `NO-GO(out-dirty-after-backup)`）；0 次启动、存档未动，不计产品预算。

### 9.3 产品窗 gob3e4（2026-10-24 08:25–08:35，600 s，双进程）

**结论：双进程修法成立；失败点已移到夹具的「离开 Foyer 后换层等待」上，0 case。**

- 窗口产物：`window-result.json` sha256 `AC093D9696CB1304E8CC5B951E18A26FF48827E52F47788F5815030FDA5076CD`（status `INVALID(window-deadline): seconds=600`）；`window-diag.log` 121 行 / sha256 `24CADFD1B24943F70FFDAC5ACF90307A8B56C7E110CE2582F7B6B8CEB356766F`（`running×119、exited×1、deadline×1`）。
- 会话成立：A pid 24060（`-etgm-autohost -etgm-listen 19441`）、B pid 16912（`-etgm-listen 19442 -etgm-connect 127.0.0.1:19441`）；两端 `roster=3(0b11) foyerMask=3 sessionStarted=true partyDoor=true`，A `hosting=true peers=1`、B `isClient=true`。
- 门真的开了：`root/A/player.log:1299` `World 1 destination=tt_castle seed=305216`、`:1301` `Departed foyer - guns unlocked for 1 player(s)`、`:1301` 附近 `GEN-RANDOM isolating GameManager.LoadNextLevelAsync_CR`；即 `Foyer.DoIntroSequence=false` + roster + party-door 集合 + `RequestLobbyStart` 链路在双进程下有效。
- 失败点：`root/A/player.log:1306` `entered the shared run` 后紧接 `:1309` `fixture finished status=INVALID(no-room)`；同帧 `:1302` 仍在 `Unloading 4 Unused Serialized files`。对应 `tests/RealPlayRoomSnapshotFixture.cs` 旧 `Run()` 在 `IsFoyer` 翻 false 的瞬间读 `PrimaryPlayer.CurrentRoom`（换层竞态）。A 自退（exit=0）后 B 独留 Foyer（B 日志 98/99 条 `isFoyer=True`、`peers` 1→0），整窗 0 case、无 `criteria-B.json`。
- 证据文件：`root/A/player.log` sha256 `4C412A735216A36FF53991EC29032F8A4E863B25D7A9F747BE279478F38843ED`；`root/B/player.log` sha256 `830509124747E4E91AFEAAE0E82471852AF191E35885C9E40BEB81065581F3E1`。
- 存档：`save-compare.json` unchanged=74 / changed=2（`SlotA.options` `36C0ADD2…`→`EF251FB7…`、`SlotA.save` `3BA9B758…`→`E7B0091053019F9EECA8EEAD65CF80760F3C02D29055E9B83BDAA2D310B8459B`，因为真的离开门厅并写进度）/ added=3（Unity 分析文件）/ removed=0，`restored=false`；备份 `build/lane-297-a3/save-backup-gob3e4/` + manifest sha `7DAF9DF3C9800C54967C53FE02AC3F2FBA7BFB21592820A9F60073D86D6DDD15`。**下一次窗以这份「窗后」存档为基线**（launcher 每次窗开前重新备份，无需改代码）。
- 外部监测：`extmon-native-20261024-297-a3-gob3e4.json` sha `FCD40B4C3431AF3BE3D33F8BD46304E5A8D15884748352E3C01071E3AF2D952D`（`tool=none/covered=false` ⇒ `UNCOVERED(no-coverage)`）。
- cleanup：A exit=0、B exit=-1（runner 清理时 kill）、EtG=0、无孤儿；窗口助手 `save-compare` 只比对不还原。

### 9.4 C5（gob3e4 之后的修法；楼层切换段复用 #298 形态，不另造）

顺序固定（`docs/current/fixture-floor-transition-reusable-20261024.md` 同源）：主门由 mod 解析 → `lobbyFoyerMask == lobbyMembers` → **mod 门禁自己 `RequestLobbyStart`**（夹具不 `LoadNextLevel/LoadCustomLevel`）→ 等 `foyer departure` → 等 `floor ready` → 才进 case。

1. 三段等待（每段 `FoyerWaitSeconds = 300 s`，5 s 一条 `room-snapshot wait … <values>`）：`foyer departure` = `!IsFoyer && !IsLoadingLevel`；`floor ready` = 再加 `PrimaryPlayer.CurrentRoom != null && Dungeon.data.rooms.Count > 0`；等待期间每秒把玩家贴到 party door（mod 门禁的集合判据），但**不自己开局**；
2. 失败分类（带值）：没出发 ⇒ `INVALID(foyer:departure-timeout)`；出发了但目标房未就绪 ⇒ `INVALID(fixture:floor-transition-timeout:party=departure;bEntered=false)`；两者都附 `DiagnosticFields()`（stage/isFoyer/isLoading/hasRoom/roomName/peers/hosting/roster/sessionStarted…）；
3. B 端证据不另立断言：runner 每角色打印 `DEPARTURE role=… remoteSlotEntered=… floorStage=… fingerprint=… lobbyEvents=… departureInitiated=… waitDepartureSatisfied=… waitFloorReadySatisfied=…` 并写入 `window-result.json` 的 `results[].departure`；B 是否进房以 mod 自报的 `Remote slot <host> entered <room>` / `FLOOR-TRANSITION … stage=` / `FLOOR-FINGERPRINT` 为准（`src/EtgMultiplayerFloorTransitionTrace.cs:116-145`），夹具只等结果行；
4. 失败路径也有判据文件：夹具在写 lobby ready 时先落 `criteria-<role>.json`（`status=PENDING`、count=0、带 reason），runner 对空判据打印 `CRITERIA_ZERO role=… source=… status=… reason=…`；
5. 首行 diag 自相矛盾（`A[missing]` 与 `exit A:running` 同现）：无 status 文件时改印 `[no-status-yet,pid=…,exit=…]`。

### 9.5 产品窗 gob3e5（2026-10-24 09:32–09:42，600 s，双进程）——本批收口：**卡住了**

- 窗口产物：`window-result.json` sha256 `F64E05E814564115175691647220C729D6DDD4619DB8AA70BA1EE4DC42B1E2E2`（status `INVALID(window-deadline): seconds=600`）；`window-diag.log` sha256 `0D274DA5278B1D9E821698193560A7B85E90725F5D2AEF334444C24808C308B0`（121 行）；`root/A/player.log` sha256 `1EAB496031E1B08ABB18A6BFDA2B0EAC1EFD6A21031BD96B0D30844438612A0B`；`root/B/player.log` sha256 `E1B3A9C3205A7DA49187353BA243007D1E16773C16F2C30F260B9C86652E789B`。
- **双进程与楼层切换都成立**（比 gob3e4 又进一步）：两端都离厅；`root/A/player.log:1682` `FLOOR-FINGERPRINT end=host floor=1 scene=tt_castle seed=305216 index=2 foyer=0 loading=1 rooms=22 layout=E9AC53FD`；`root/B/player.log:885` 起 `FLOOR-TRANSITION … stage=descriptor-accepted → snapshot-wait → native-invoke → native-wait → ready-send-attempt`，B 最终指纹 `layout=E9AC53FD` **与 host 相同**（即 `window-result.floorTransition.fingerprintsEqual` 的输入）。
- **`wait floor ready` 实际 satisfied 过**：`root/A/player.log:1686` `room-snapshot wait floor ready satisfied after 0s`（B 侧同计数 `waitFloorReadySatisfied=1`）。**真正卡点在下一处**：`:1690-1691` `NullReferenceException … at PlayerController+<HandleTeleport>c__Iterator5.MoveNext()` —— 夹具 `SeekCombatRoom` 用 `AttemptTeleportToRoom` 换房，恰在楼层 intro/换边（`ACTIVE_SIDE_B`）期间触发原生传送协程 NRE，夹具协程链被 Unity 终止 ⇒ 不再推进、不写 suite/criteria，state 冻在 `wait:floor ready`，烧满 600 s。
- 旁证：A `root/A/player.log:1057` `LOBBY_EVENT 已发起出发`、`:2037` `LOBBY_EVENT 出发已取消`（收窗时 mod 复位）；两端 `peers=1`、`sessionStarted=true`、`isFoyer=False`、`hasRoom=True`。
- 存档基线（窗后）：`SlotA.save` `D7865F7682CE46484E79B50CBA620C0368A7C1A949923EFDEB6483F76F1CB533`（349,458 B）、`SlotA.options` `EF251FB734B46892DACAABD8713E97315857234952B25ACF6004D571E7435FEA`（5,100 B）。
- **结论：卡住了**（不是门禁、不是双进程、不是 floor transition；是夹具换房用了会炸的原生传送入口）。C6 已把 `AttemptTeleportToRoom` 换成 #298 同款 `WarpToPoint(room.area.UnitCenter,false,true)`，换房前先给起始房 90 s 敌人刷新窗口、换房后等 10 s 敌人，失败分类 `INVALID(no-combat-room:<values>)`——离线可自证，本批不再开窗。

### 9.6 C6（收口提交；离线自证，不占窗口）

1. **剩余缺陷与处置**（gob3e5 收据可复现）：
   - ①`waitFloorReadySatisfied=1` 与 `state=wait:floor ready` 同现：根因是等待已 satisfied、后续协程被 NRE 终止、state 没再推进；修法＝等待通过后立刻 `SetState("combat")`+`AddStage("combat-ready …")`，新增 `lastStageAge`/`lastStageAgeSeconds` 中途检查点（写进 status、5 s 诊断行与失败串）；
   - ②criteria 只写一次 `PENDING` 不刷新：现在 `shared-run-started` 与 `combat-ready` 各重写一次（reason 随之更新），suite 完成时仍覆盖为真判据；
   - ③floor transition 停滞无中途检查点：已加 `lastStageAge`（夹具）+ runner 5 s 诊断行/失败串携带；
   - ④两端 FLOOR-TRANSITION 日志未对比：`window-result.json` 新增 `floorTransition` 块（hostStage/clientStage/hostFingerprint/clientFingerprint/fingerprintsEqual/hostDeparted/clientDeparted/hostWaitFloorReady/clientWaitFloorReady/remoteSlotEntered/hostLastStageAge/clientLastStageAge），并打印 `FLOOR_TRANSITION …` 一行；
   - ⑤launcher 的 `OUT_FRESH_*` 与准入行只在 stdout：launcher 同时落 `<lane>/launcher-admission-<nonce>.txt`（Out 同级、Out 外），stdout 保留。
2. **换房修法**：`SeekCombatRoom` 弃用 `AttemptTeleportToRoom`；先等起始房敌人（90 s），再对至多 2 个候选房 `WarpToPoint` + `Wait("combat room entry", …, 60f)` + 10 s 敌人等待，全失败 `INVALID(no-combat-room:<values>)`。

