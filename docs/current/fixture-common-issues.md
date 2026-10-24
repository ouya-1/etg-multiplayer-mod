# 测试夹具共性问题清单（可复用）

用途：prometheus / hephaestus 领取任务后、动新夹具或跑新用例前先读本清单，避免重复踩坑；prometheus 在验收中发现「测试夹具共性问题」时用短句报 sisyphus，由 sisyphus 确认后追加进本清单（不改产品源码、不改票面）。

引用方式：新建/派发 prometheus、hephaestus 任务时，在 description 末或派工消息里写「开工前先读 docs/current/fixture-common-issues.md（已知夹具共性问题清单）」。

## FI-001 选角大厅（foyer）集合/寻路超时，导致进不了地牢、无本票读数
- 来源：#21 C21-A1（prometheus-21，2026-10-20 两轮实机，同一参数）。
- 症状：两轮均在进入地牢前卡住；System.TimeoutException: Combat native foyer entrance walk（tests/RealPlayProbe.cs:1152-1162，:1159 throw）；host 卡在 (20.5/20.6, 39.6)、path=0/0 约 50 s+；B 端已到门口 local=(37.8,56.3) 但无法集合进地牢；约 92–94 s 当场抛异常。
- 影响：A/B 两端 [occ-diag]=0、[room-pres]=0 → 门1 NO_SAMPLE，门2/3/4 未评估；按「夹具/超时失败」记（不计退回额度）。证据：build/issue21-live-a-20261020-030057/、build/issue21-live-a-20261020-030331/（prometheus-evidence-c21-a1.md、prometheus-evidence-manifest.json）。
- 复现参数：Combat native foyer entrance walk（tests/RealPlayProbe.cs:1152-1162）；两轮同参数、时间 03:01 / 03:04。
- 规避建议：需要进地牢的原生用例不要依赖该 foyer 走位集合；优先用已在室内的出生点或可重复直达入口；prometheus 遇到同类卡住保留 runner.log/result.json 与进程终态后短句报 sisyphus，不硬重跑。

### FI-003 damage 归因窗口假阴性（#45）
- 位置：tests/RealPlayInstantRoomInstance.cs:942-971 `OnInstantRoomDamage`，:953 要求 `diedFrame`/`firstFrame` == 当前 frame；`diedFrame` 实际由 DieInAir 前缀(:709-715)写入、OnDestruction(:796-799) 只补 ending；Move 内 ApplyDamage 与窗口时序错开。
- 症状：6 发 × 3 目标 healthBefore 99990→99940（每发 −10，共 60）证明原版 ApplyDamage 已落地，但夹具 damaged=0 → A 23 checks 2 错、exit 1。
- 证据：build/native45-motion-20261019-194306Z（Motion -Shots 6 -Seconds 20，exit=1、status=FAIL_NATIVE）；归因窗口假阴性，非产品缺陷。
- 规避建议：下轮 damage 判据改按 Move 实际帧 / 同 actor received 行 + health 差；不要用 diedFrame 窗口。

### FI-004 ambient VFX 观测根 ≠ 生成根（#45）
- 位置：tests/RealPlayInstantRoomInstance.cs:1265-1288 只在 Dungeon.transform 下按 tk2dBaseSprite 名计数；原版 SpawnManager.SpawnVFX 生成对象挂 SpawnManager.VFX（decompiled/SpawnManager.cs:19/:247-254/:412-417）。
- 症状：ambientObjects=0、ambientOutlived 恒 false；不是原版未生成。
- 规避建议：从 SpawnManager.VFX / SpawnVFX 入口取证（或在生成回调处记账），不要只在 Dungeon.transform 搜索。

### FI-005 Combat 房间走位超时 GatlingGullRoom05（#21 A1b）
- 位置：tests/RealPlayProbe.cs `WalkCombatRoom` / `WalkCombatRoute`（HEAD 5f6b773 附近；`Combat native room walk` 路径）。
- 症状：#21 C21-A1b（prometheus-21 非实现者单次跑，Out build/issue21-live-a2b-20261020-044238）A 端 `PROBE_FAILED A: FAIL combat progression incomplete; System.TimeoutException: Combat native room walk GatlingGullRoom05`；A 在战斗房推进阶段走位卡住超时，门1–4 读数未取得。
- 性质：夹具走位/覆盖被砍断（FI-001 同类），非产品失败；按 v4 计划只记不重试、不开 FIX3；C21-FIX2 + A1b 预算已用，下轮继续前必须先解决该走位。
- 证据：build/issue21-live-a2b-20261020-044238（result.json status=FAIL，failure=上述原文；productHash EB39B31E…）。

### FI-006 Boss actor 的 AIBulletBank 无可直接生成的普通 Projectile（#71）
- 来源：#71 Performance r2b（build/native71-perf-r2b-20261020-020325Z；HEAD a3bb5b9f、productSourceCommit 07dce08、status=FAIL_NATIVE、childExit=1）。
- 症状：Meduzi(Clone) 自身 AIBulletBank 经 #47 同款过滤 0 命中 → driver `RealPlayProbe.InstanceFatal`（tests/RealPlayProbe.cs:1618-1622）抛 `System.InvalidOperationException: the spawned actor's own AIBulletBank carries no spawnable original projectile`；Performance 轴无样本（native/A|B/projectile-instance.json 未生成），按 FAIL_HARNESS 记。
- 证据缺口：未公布 actor bank 逐条 Entry 扫描。tests/projectile-instances/meduzi-stone-eyes-wave.json:107 明确要求「公布 Entry/prefab/speed/逐发位置方向/存活峰值；bank 无可用 Entry 记 FAIL_HARNESS 并公布扫描」，本轮只有结论、没有扫描明细。
- 性质：夹具资源/绑定前置缺口，**非产品失败**；Boss bank 不能假定提供普通弹（窄过滤、特殊弹种、ramp、脚本弹都可能 0 命中）。
- 规避建议：真实背景弹改用 live EnemyDatabase 里的真实普通 Projectile（或走 #47 先例路径）；先公布 actor bank 逐条 Entry 扫描与拒绝原因，再作 FAIL_HARNESS 判定；禁伪造弹体、禁手工 Fire BulletScript。

### FI-007 共享 tests 树内他票 WIP 文件编译错误打断无关 runner（#71）
- 来源：#71 Performance r2（build/native71-perf-r2-20261020-015942Z；HEAD ceb49ed8、productSourceCommit 07dce08、status=FAIL_NATIVE、childExit=1）。
- 症状：native/inputs 冻结副本 `HelicopterLightningInstance.cs(1259,57): error CS0266: 无法将类型“float”隐式转换为“int”（是否缺少强制转换?）` → Probe 编译失败，native/ 下无 A/B projectile-instance.json、无两端读数，整轮落到 wrapper 层 FAIL_NATIVE。
- 性质：共享 tests 树里他人/他票 WIP 文件导致本票 runner 编译失败；**非本票产品/夹具判据失败**（该文件属他票待提交内容，证据冻结在当时快照）。
- 规避建议：跑前在槽内先做 `-CompileOnly` 自检；发现他票未完成/WIP 文件编译错误，先报 Lead（附文件:行+错误码），**不要重试硬跑**，也不要改他票文件。
### FI-009 共享 runner live-authorization schema 缺三旗字段（#90 Performance w4/w5）
- 位置：tests/run_real_play_probe.ps1:862-873 的 [ordered]@{mode='USER_AUTHORIZED_LIVE'; nativeIsolationVerified=$false; ... saveProtectionWaived=...} 固定字段表，未写 launchGame/userAuthorizedLive。
- 症状：#90 Performance w4（lane 违规窗）与 w5（prometheus 合规窗）的 live-authorization.json 均只有 8 键 / 611B；GO 七门槛②「三旗全 true」字面失败。实际 launcher splat 三旗=true、checker 三 true、mode=USER_AUTHORIZED_LIVE、saveProtectionWaived=true。
- 裁定：Lead 按 A（证据链）接受 w5 计入，但**不得写成“三旗齐备”**。修复排下一批 W-SHARED：在 :868 对象补 launchGame=[bool]$LaunchGame; userAuthorizedLive=[bool]$UserAuthorizedLive; 两个 bool（不改变行为、只补证），之后重跑窗口 gate2 才能字面通过。
- 证据：build/lane-90-a1/native-90-performance-w5-goa91c/live-authorization.json sha256=84e8889b57523378ee617363557573b7661d06c9518f2e8963184e35e45b427f；receipt-native-90-performance-w5-goa91c.json sha256=1b8c7b79d85d1ef608f2f4c126d31860d11661dfecc0ed395ba9955accdcdac2；native-90-performance-20261024-w4 的 audit-90-performance-w4.json。
- 规避建议：新票涉及 live-authorization 三旗时先查本清单；用 launcher splat + checker + mode + saveProtectionWaived 证据链并在收据注明 schema 缺口，不伪造字段、不宣称三旗齐备。

### FI-008 Unity 2017.4 `JsonUtility` 双向丢 `List<T>`，收据会「静默变空」（#298 sanity 第 2 窗）

- 来源：run=#298 sanity 第 2 窗（`sanityRunId=sanity-298-a2-20261024-1050`，lane 工作树 `etgm-298-a2`）；直接证据 `build/lane-298-a2/sanity-20261024-1050/root/A/jsonutil-probe.txt`，203 B，sha256 `407CE962F4AE67BCB110A05FDF54492C25CF915E8CCADD8B55207F6FF977D3D2`。
- 现象：catalog 1,334 B、3 个 case（`schema=1 issue=298`，`intro-off/intro-on/intro-mid`）→ `JsonUtility.FromJson<BossRestoreCaseCatalogV1>` 得 `cases=0`；托管侧构造 3 个 case → `ToJson` 只输出 131 字符；`ToJson→FromJson` 往返得到 `-1`（`cases == null`）。两个方向都不抛异常：文件在、`schema` 在、列表条数 0。
- 根因：Unity 2017.4 的 `JsonUtility` 走引擎原生序列化入口，对本插件程序集里 `[Serializable]` 普通 C# 类的 `List<T>` 字段支持不完整（读丢元素、写整段省略）；离线进程调不动该入口，只能在窗内取证。sanity 第 1 窗的 `Boss restore catalog invalid.`（tests/RealPlayBossRoomRestoreFixture.cs 旧 :213-218）即 `cases==null||Count==0` 子句命中，同因。
- 影响面：所有用 `JsonUtility` 读写列表型 DTO 的夹具/收据——catalog `cases`、suite `cases`、cycle `snapshots`/`diffs`/`negativeControls`、snapshot `decorations`/`enemies`/`uncovered`。下游可能报 empty-list，最坏被当「无数据但通过」。
- 规避：①列表读写改托管实现（只用 `System`/`System.Collections`/`System.Text`）；#298 lane 实现在 `tests/RealPlayBossRoomRestoreFixture.cs` 的 `BossRestoreJson`（读）与 `BossRestoreJsonWriter`（写，反射遍历 public 实例字段）；②写读往返自检（见下）；③空列表必须显式 `INVALID(fixture:empty-list)`。
- 复现命令（离线、不启动游戏）：
  `pwsh.exe -NoProfile -File "<lane>/tests/run_boss_restore_fixture.ps1" -CatalogCheck -OutputDirectory "<lane>/build/lane-298-a3/catalog-check-<时间戳>"`
  该模式把夹具源码 `// ===== catalog-json-begin/end =====` 之间的同一段 DTO + 托管读写器，连同只读 `tests/RoomSnapshotReceipt.cs` 编成 console 程序，跑三组控（时钟比较 / catalog 往返 / suite+cycle 收据列表写读往返），输出 `SELFTEST_CONTROLS ... writer=managed status=PASS` 与 `offline-controls.json`（含 region/shared DTO/exe sha256、compileExit/checkExit）。
- 窗内原文（供复核）：
  ```text
  builtRoundTripError="BossRestoreJson: catalog identity invalid schema=1 issue=298 cases=0"
  jsonutil-probe catalogFileCases=0 builtCases=3 builtToJsonChars=131 builtRoundTripCases=-1 suiteCasesWritten=-1
  ```

## native 收据强制自检（自 2026-10-24 起，产品窗与 sanity 收据都必须满足）

| # | 强制项 | 判据 |
| --- | --- | --- |
| 1 | 列表非空 | 本应非空的列表（`cases`/`snapshots`/`diffs`/`decorations` 等）`count > 0` |
| 2 | 读回条数 == 写入条数 | 从**落盘文件**用托管 reader 读回，`readCount == writeCount` |
| 3 | 空列表显式失败 | 违反 1 时必须 `INVALID(fixture:empty-list)`，不得当作通过 |
| 4 | 收据落字段 | 收据或同目录 `receipt-integrity.json` 记录 `writeCount`/`readCount`/`serializer` 名称（如 `managed:BossRestoreJsonWriter.reader=BossRestoreJson`）；写 `JsonUtility` 的收据不认 |

- 分析器侧的「列表非空」检查不能替代第 2 项：分析器只看到落盘结果，看不到写入时写了几条。
- 本清单只约束新增/重跑的 native 收据；历史收据不改写，按原结论保留。

### FI-010 单进程夹具与 Foyer 门结构不兼容（#298 产品窗 / #297 attempt2）

- 来源与证据：
  - #298 产品窗 out `...\etgm-298-a2\build\lane-298-a2\window-298-w1-go4d2e`；`wait-diagnostics.log` 581 s、sha256 `236A3D5D C22F52F2 41F5786C D85E5B96 E8B1EF01 4EB0F0A5 08E4162F 251651F1`（连写）；回执 `build/lane-298-a2/receipt-window-298-w1-go4d2e.json` sha256 `A8E39410F0D11AEAA2748B424F7D58800B34D4FDDC70D2299C0430B8E7028615`。
  - #297 attempt2：`build/lane-297-a2/attempt2-20261024-0520/suite-result.json` sha256 `B31BAB6315301498948E805A5F0C7F4B50005512CBFF4125BAEFE42EE33B770B`。
- 现象：夹具卡在 `wait floor ready`（`wait-diagnostics.log` 中 37 行），诊断值恒为 `isFoyer=true;foyerMask=0;roster=0;currentRoom=Gungeon Entrance`；插件 `[diag]` 行 `link=Listening, listen=7777, hosting=False, mySlot=0, peers=0`；`gateFrames/gateRescue` 每帧 +1（例 `gateFrames:161118/gateRescue:161117` → `gateFrames:162692/gateRescue:162691`）。
- 根因：`src/EtgMultiplayerFoyerGate.cs:34-44`（`FoyerPartyDoorPrefix` 只在 `hosting || IsClient` 且处于 Foyer 时拦截原生 `OnTriggered`）与 `src/EtgMultiplayerFoyerGate.cs:87-111`（`TickFoyerGate` 同样只在 `hosting || IsClient` 时推进，且 `required >= 2` 才 `RequestLobbyStart()`）。单进程下 `hosting=False` 且不是 client，大厅永不开局；夹具只做了「选角色 + 传送到门口」，没有触发门的转场入口；兜底 `GameManager.LoadCustomLevel` 后 `IsFoyer` 仍为 true，`FloorReady()` 的 `!IsFoyer` 永不满足。
- 影响：房间类/回卷类夹具在**单进程**形态下进不了地牢——#298 产品窗 0 cycle、0 suite part；#297 attempt2 同因失败（见上 sha）。sanity 的「隔离/加载链 PASS」不能当作产品覆盖。
- 规避：房间类夹具必须走**双进程 + autohost/listen/connect + 会话编排**（host 让 lobby 达标、client 连入并在 party door 集合），由 mod 的 `RequestLobbyStart` 推进；若坚持单进程，则应事先声明「进不了局」，不得在夹具里伪造开局、跳过会话编排或把 Foyer 卡住写成通过。
- 复现：按 #298 产品窗命令启动（`-LaunchGame -UserAuthorizedLive -SaveProtectionWaived -CandidateManifest ... -OutputDirectory <out>`），观察 `wait-diagnostics.log` 的 `wait floor ready` 行与上述诊断值。
#### FI-010 修法（#297 lane a3，2026-10-24：双进程编排，取代单进程形态）

- 会话参数（复刻 `tests/run_real_play_probe.ps1:1006-1009`）：A `-etgm-autohost -etgm-listen 19441`；B `-etgm-listen 19442 -etgm-connect 127.0.0.1:19441`。
- 起 B 的锚点：A 的 `session-status-A.json` 报 `listening=true`（UDP 已绑定），**不是** A 到 lobby；两实例由同一 runner 串起，每 5 s 打印两端 7 项诊断（menuFound/hasGameManager/isLoading/initialized/foyerMask/roster/hosting/peers + stage/ready/exit），窗口单一 deadline `-TimeoutSeconds 600`（无 <300 s 一次性 deadline）。
- 夹具启动：Awake 里 `Foyer.DoIntroSequence=false`（主线 `tests/RealPlayProbe.cs:165` / `tests/FourPlayerScenario.cs:147` 同款）+ `Application.runInBackground=true`；入场按「主菜单 initialized 或 角色选择已开」双锚点推进，roster 达标后 host `InitializeForRunWithSeed` + 双方 `WarpToPoint(partyDoor 中心)`，等门禁 `RequestLobbyStart`。
- a2 attempt-2 补充事实：`build/lane-297-a2/attempt2-20261024-0520/` 的 `launch-chain-A.json` 为 `LAUNCH_CHAIN_OK`（候选与夹具都真加载），但 `suite-result.json`（sha256 `B31BAB63…B770B`）为 `INVALID(foyer:main-menu)`、cases=0、`roleB=""`；`player.log:344` `Doing startup foyer checks!`、`:348` `Attempting to generate flow: Foyer Flow`，90 s 内主菜单 `Initialized` 一直是 false；旧 runner 只在 A 写 lobby ready 之后才起 B ⇒ A 到不了 lobby 时 B 永不启动。
- 收据：3 判据（intro-restored / decorations-restored / rewind-diff）逐条独立落 `criteria-<role>.json`；列表产物托管 writer + 写读计数（对齐本清单「native 收据强制自检」第 1–4 条）。
- 实现与窗口命令：`docs/current/issue297-a3-two-process-20261024.md`；双进程实机结果见该文档 §9（含日志 sha）。若双进程仍 0 数据，该节记录「双进程也失败」本身，不再由后续 lane 重复尝试。
- **实测（#297 a3，gob3e4，2026-10-24）：双进程成立、0 case 的原因已不是门禁**——两端 `roster=3/foyerMask=3`、A `hosting=true/peers=1`、B `isClient=true`；A `player.log:1299` `World 1 destination=tt_castle seed=305216`、`:1301` `Departed foyer`（`RequestLobbyStart` 真的换层）。失败点是夹具换层竞态：`IsFoyer` 翻 false 的瞬间读 `PrimaryPlayer.CurrentRoom` ⇒ `INVALID(no-room)`（`window-result.json` sha256 `AC093D96…76CD`、`window-diag.log` sha256 `24CADFD1…766F`）。配套修法：`Run()` 走 `WaitForLoadedRoom()`（`!IsLoadingLevel && CurrentRoom != null`，120 s ⇒ `INVALID(room-load:no-room)`）、`while (IsFoyer)` 加 120 s ⇒ `INVALID(departure-stalled)`、session-status 增 `hasRoom/roomName`、失败路径落 `status=PENDING` 的判据文件；细节见 `docs/current/issue297-a3-two-process-20261024.md` §9.3–9.4。
- **实测（#297 a3，gob3e5，2026-10-24，本批收口=卡住了）**：楼层切换也成立（host `FLOOR-FINGERPRINT … layout=E9AC53FD` 与 client 同指纹；client `FLOOR-TRANSITION … ready-send-attempt`），`wait floor ready satisfied` 已出现（`root/A/player.log:1686`），**卡点是夹具换房**：`root/A/player.log:1690-1691` `NullReferenceException … PlayerController+<HandleTeleport>c__Iterator5.MoveNext()`（`AttemptTeleportToRoom` 在楼层 intro/换边期间炸掉协程链）⇒ 600 s 0 case。收据 sha：`window-result.json` `F64E05E8…B1E2E2`、`window-diag.log` `0D274DA5…08308B0`。修法：`SeekCombatRoom` 改用 `WarpToPoint(room.area.UnitCenter,false,true)`（#298 同款）＋起始房敌人 90 s 窗口＋失败分类 `INVALID(no-combat-room:<values>)`；细节见 `docs/current/issue297-a3-two-process-20261024.md` §9.5–9.6。

#### #298 lane a3 的双进程实测（2026-10-24；与 #297 同形，两条独立 lane 的口径）

- attempt-1（gob3d6，双进程首跑，0 产品数据）：A（autohost+listen）在主菜单 `Initialized` 后 98.1s 写出 `fixture-ready-A.txt`（`isFoyer=true;hosting=true;roster=1;foyerMask=0`），B（connect）加载链 OK @4.1s；但 B 的 companion 协程从 Awake 同帧直接进开局流程、**没有先等主菜单** ⇒ frame 0 `INVALID(foyer:main-menu-missing)`（lane 侧 bug）。教训：`MainMenuFoyerController` 在 frame 0 不存在，任何角色（含 companion）都必须先等 `Initialized` 再 `NewGameInternal`。
- attempt-1 的另一条成本读数：把 B 的启动锚点放在 **A 的 foyer lobby marker** 会把两个 ~100s 主菜单启动串行化（+103s/case）；锚点必须放在 **A 的 UDP listener**（mod 自报 `[diag] link=Listening, listen=<port>`），与 #297 的 `listening=true` 锚同义。
- attempt-1 回答「主菜单为什么 ~96–100s」：不是 `wait native main menu` 判据太严，而是夹具没关 foyer intro。主线 real-play 夹具都设 `Foyer.DoIntroSequence=false`（`RealPlayProbe.cs:165`、`FourPlayerScenario.cs:147`、`RealPlayRoomSnapshotFixture.cs:206`）；不设则 foyer intro 门让 `Initialized` 保持 false ~96–100s。#298-a3 的 attempt-2 已按同款补上，并把 `doIntroSequence=` 写进诊断行。
- 收尾纪律（Lead 规则）：per-role BepInEx 树会被 cleanup 删掉，`run-result.json` 的 `launches[]` 必须在清理前记录已部署 `plugins/*.dll` 的 path/sha256/bytes，否则事后无法复算加载副本身份。

### FI-011 探针在对象销毁后读取 / 单个 hook 失败拖垮整块通道（A 族，#80 w2 + #82 w1）

- 来源与证据：
  - #80 w2 窗 `build/lane-80-a3/native-80-motion-w2-gob3d2`（receipt `12F260BF…`）：`A/realplay.log:11` 与 `B/realplay.log:11` 均为 `GULL instrumentation FAILED HarmonyException: IL Compile Error (unknown location)`；同窗 `deathFrame=-1` 却 `outroEndFrame=20109`、`landingShakeSeen=false`/`featherShakeSeen=false`、audio 表 0 条、`clientOutroFrames=390` 却 accepted 0。
  - #82 w1 窗 `build/lane-82-a1/receipt-native-82-motion-20261024-w1.json`（harnessDefect）：`NullReferenceException` 栈 `BeholsterTentacleController.get_CurrentAdds -> get_IsReady -> RealPlayProbe.ObserveBossPresentationBeholsterTentacles -> ... -> RealPlayProbe.LateUpdate`（`A/player.log:1525-1531`）；同窗 `entityRetired=true` 但 `finalized=false`、`bodyHealthFirst=825` 而 `bodyHealthLast=NaN`。
- 现象（同一族，五个通道）：
  1. 单个 hook 安装异常终止整块安装：w2 的 `InstallBossPresentationGullDiagnostics` 用一个 try/catch 顺序装 7 个补丁，第一个（`AkSoundEngine.PostEvent`）失败即整块 abort，后续 spawn/shake/death 全部未装——所以 audio/shake/death 表不是「没发生」，而是「从未记录」。
  2. 销毁后读取：检查在收尾时读仍为 Unity 活引用的 `gullActor` / `gullActor.healthHaver.IsBoss`；死亡链销毁 actor 后 Unity fake-null 让 `!= null` 为假，于是 `crowSpawned=100` 的同窗却报 `prefab+actor+IntroDoer bound=False`、`IsBoss=false`。
  3. 死亡帧缺填：`HealthHaver.Die` prefix 没装成，`deathFrame` 停在 -1，与 kill cam 已触发的 `outroEndFrame=20109` 自相矛盾。
  4. accepted 与 frames 不同源/不同时：`gullClientOutroFrames` 只在 `GullGroupObject` 末尾（checks 之后）从产品 `gullOutroFrames` 复制；`peersSync` 早于它执行 → 收据同时出现 `clientOutroFrames=390` 与 accepted 0。
  5. 终态观测被提前 return 截断：`ObserveGullOutroClient` 在 `gullOutroReplicas` 为空时先 return，产品的 `gullOutroFrames/Errors/Finished` 计数与「副本表已排空」终态永远读不到。
- 位置（修前基线 `cc1bdda` 的 #80 驱动）：`tests/RealPlayBossPresentationGull.cs` 安装块 :196-231、audio 记录 :285-293、shake 记录 :319-336、death 记录 :338-355、client outro 观测 :816-873、收尾检查 :1541/:1544/:1558/:1580。#82：`tests/RealPlayBossPresentationBeholsterInstance.cs:912-945`（轮询 `tentacle.IsReady/CurrentAdds`）、`:2167-2180`（销毁后读 health/IsDead）、`:2196-2199`（用 live 读推导 `finalized`）、`:2200-2218`（boss bar/tentacle renderers 销毁后读）。
- 修法（#80 a3，可复用）：
  - 新增共用守卫 `tests/BossPresentationProbeGuard.cs`（只依赖 System/UnityEngine/HarmonyLib，C#5）：`Alive`（Unity fake-null 判空）、`TryPoll`（逐帧轮询 try/catch + 首错记录 + Retire，绝不再抛出）、`Snapshot<T>`（销毁前快照；无快照发布 null + `INVALID(fixture:no-snapshot)`，禁 NaN）、`ProbeLifecycle`（`finalized` 只由 `Finalize(source)` 写一次，`Retire(source)` 另记；一次发布 retired/finalized/frame/source）、`WriteReadRow`（落盘后读回计数；空必填列表 `INVALID(fixture:empty-list)`，计数不等 `INVALID(fixture:write-read-mismatch)`）、`TryHook`（逐 hook 安装隔离，失败行 `GULL-HOOK name=fail <Type.Method>: <ExType>: <Message>[:<Inner>]` 同时进日志与收据）。
  - #80 驱动：7 个 hook 改为逐个 `TryHook`；参数注入统一 `__0/__1` 位置名、`PostEvent` 用 `object[] __args`（与产品 `EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs:118` 同形），不再假设原生参数名；audio/shake 关键旗先于行预算设置（表满也记 `Play_ANM_Gull_Outro_01`/landing/feather）；`gullHealthHaver`/`gullLandingSettings`/`gullFeatherSettings`/IsBoss/IntroDoer 在 spawn 时快照；死亡帧由 `HealthHaver.Die` 或 `IsDead` 观测兜底并发布 `deathFrameSource`；client 帧计数每帧从产品 `gullOutroFrames` 单调同源更新、删除 checks 之后的复制；副本表排空即 `Finalize(replica-table-drained)`；收据新增 `hooks/writeRead/writeReadInvalid/serializer/finalized/entityRetired`。
- 如何被 #82 复用（不改 #82 文件，只按此接入）：
  1. 轮询（:912-945）：`row.instance` 先 `BossPresentationProbeGuard.Alive(...)`；`tentacle.IsReady` 等 live 读取包进 `TryPoll(tentacles, delegate { ... }, fault)`；首次异常后立即 `fault.Retire(tentacle-poll-error)` 并发布 fault 行，LateUpdate 不再抛 NRE。
  2. health/IsDead（:2167-2180）：杀死前一帧与 death 帧用 `Snapshot<float>.TryCapture(() => haver.GetCurrentHealth(), seconds)` 取快照；销毁后发布快照值，无快照发 null + `INVALID(fixture:no-snapshot)`，不再 NaN。
  3. `entityRetired/finalized`（:2196-2199）：删除 live 推导；death 路径 `lifecycle.Retire(actor-destroyed)` + 死亡动画完成时 `lifecycle.Finalize(death-animation-complete)`；收据只从 `lifecycle.Publish(row)` 出值。
  4. boss bar/tentacle renderers（:2200-2218）：改为 retire 前快照；renderer enabled 读数同样不得在销毁后取。
  5. client accepted（若 #82 也有同形）：产品字段唯一来源、每帧单调更新，禁止 checks 后补赋值。
- 防复发：新增/重跑 native 收据必须满足本清单「native 收据强制自检」1–4 条；任何探针不得在可能销毁的 Unity 对象上做 live 读取，关键量必须快照；`finalized` 不得由 live 对象推导；hook 必须逐个安装并发布失败行。
- 本轮验证状态（#80 a3，2026-10-24，head `914a056`，窗 `native-80-motion-w3-gob3da`，nonce `gob3da`）：修法已在 w3 全量验证——A/B `passed=true`、`unobserved=[]`、groups 4/4、`hooksFailed=0`（7 hook 全 applied）、`deathFrame=11708`（`HealthHaver.Die`，w2 为 -1）、`landingShakeSeen/featherShakeSeen=true`、`outroAudioSeen=true`、`actorSnapshotFrame=5346`（`actorBound/introBound/actorIsBoss=true`，销毁后仍可读快照）、`finalized=true`（`outro-ended`，单写者）、`entityRetired=true`（`actor-destroyed`）、`writeRead` 12 行 `invalid=[]`/`finalOk=true`；B `clientOutroFrames=390` 与产品 `byProduct=390` 同值、`errors=0`、`lifetimeEnded=true`（frame 12277）；w2 的 14 条失败检查与 2 条 unobserved 全部清零。wrapper=`NATIVE_OBSERVED_REVIEW_REQUIRED`，独立 `analyzer` exit 0/passed。**产品层未裁定；性能轴未覆盖**（`UNCOVERED(performance-axis:not-run-this-batch)`，mode=off）。证据 `build/lane-80-a3/native-80-motion-w3-gob3da`（receipt `2298AF57…`、A/B receipt `59DACCB3…`/`64E99FB6…`）。
- 同一 head 的离线门：PS7 AST 0 error；analyzer `--self-test` positives=2/negatives=11；`-ValidateOnly` `VALIDATED_NOT_RUN`/exit 0/未创建 out（`validate-only-w3-gob3da.json` sha256 `6324863E…`）；compile-only exit 0、`error CS` 0、`COMPILE-ONLY NOT-LAUNCHED`、`RealPlayProbe.dll` `4BE0B91F…`（5,130,752 B），编译副本 61,175,916 B 已清理。

## FI-012 双进程房间类夹具的通用进场步骤（2026-10-24 lane a3 抽自 #298 gob3e1b）

- 适用范围：任何需要"进到非 foyer 房间才开始观测"的 real-play 夹具（#297 房间快照、#298 Boss 房回卷、#80/#82 A 系表现窗同理）。
- **通用步骤（顺序固定，缺一步都不算进场）**：
  1. **选主门**：`FindMainFoyerDoor()` 按 `src/EtgMultiplayerFoyerGate.cs:28-32` 的四条谓词挑门（`!LoadsCustomLevel && !LoadsCharacterSelect && !ReturnToFoyerFromTutorial && !southernDoor` + `specRigidbody != null`）。**不要**用 `FindObjectOfType<FoyerGungeonDoor>()`——#298 gob3e1 就是这么把两人传到南门（`southern=true;charSelect=true`），roster 满、gate 在 tick，却 300s 不出发。
  2. **等 roster 满**：`lobbyFoyerMask == lobbyMembers == (1<<roleCount)-1`（#298 用 `0b11`）；两端都要看到。
  3. **触发 departure**：host 侧 mod 门禁自己 `RequestLobbyStart()`（`src/EtgMultiplayerFoyerGate.cs:87-111`），夹具侧只等 `!IsFoyer`，不要自己调 `LoadNextLevel`/`LoadCustomLevel`。
  4. **等 FLOOR-TRANSITION 三阶段**：client 侧日志出现 `FLOOR-TRANSITION … stage=descriptor-accepted → snapshot-wait → …`，直到阶段推进完成；host 侧等到 `wait floor ready satisfied`（`!IsFoyer && !IsLoadingLevel && PrimaryPlayer.CurrentRoom != null && Dungeon.data.rooms.Count > 0`）。
  5. **等 B 端 `entered <room>`**：client 观测行 `Remote slot <hostSlot> entered <room> (client observation)`（`src/EtgMultiplayerRooms.cs:509,703`）；建议同时收 `FLOOR-FINGERPRINT end=client floor=<n> scene=<scene> layout=<hash>` 证明两端同 floor。
  6. **才进 case**：以上全部满足后才写 baseline 快照/收据。
- **#298 实测行（gob3e1b，可作为接入对照）**：


  - A：`LOBBY_EVENT P2 加入` → `LOBBY_EVENT 已发起出发` → `wait foyer departure satisfied after 8.1s … isFoyer=false` → `wait floor ready satisfied after 0.0s` → `wait boss room exit satisfied after 0.0s`。
  - B：`Remote slot 0 entered Boss Foyer (client observation)`、`FLOOR-TRANSITION floor=1 epoch=44992234 wire=a2c89598 target=tt_castle stage=descriptor-accepted terminal=False frame=1356`、`FLOOR-FINGERPRINT end=client floor=1 scene=tt_castle seed=25236 index=1 foyer=1 loading=0 rooms=4 layout=B3415992`。
- **失败分类**：没出发 = `INVALID(foyer:departure-timeout:…十项诊断…)`；出发了但 B 没进房 = `INVALID(fixture:floor-transition-timeout:party=departure;bEntered=false)`；卡在某 stage = 把最后一条 `FLOOR-TRANSITION … stage=<stage> terminal=False` 原样贴进失败串。所有等待 ≥300s + 每 5s 诊断。
- 可复用代码与 runner 段：`docs/current/fixture-floor-transition-reusable-20261024.md`（#298-a3 抽取，供 #297-a3 直接粘贴）。

## FI-014 suite 仪器自检必须自证能检出扰动（2026-10-24 lane a3 收口新增）

- 现象（#298 attempt-5 `window-298-a3-gob3e1f`，3 发射 / 9 cycle）：analyzer 33 条违规，其中 `negative-control not passed: diff-detects-perturbation` **9/9 全失败（含 pristine repeat 0）**。
- 影响：**仪器不过 ⇒ 3 判据无从评级**。本票 3 判据（Intro 恢复 / 装饰恢复 / 回卷）全部 `UNCOVERED`、评级 0 的**直接原因就是这条**，不是产品没做（产品链已实测走通：`boss-assembly boarded … visibility=CURRENT`、`boss room entry satisfied frame=4750`）。
- 修法方向：人为制造**已知扰动**（改一行装饰坐标 / 删一个 boss phase / 翻一个 reset 前置位），断言 instrument 报 `unequal`；再对未扰动样本断言相等。即"自证灵敏度"，而不是只跑一次负控打印失败。
- 硬要求：**房间快照 / 回滚这一族（#297、#298）在开真窗口前必须先跑离线负控**（合成收据 + 注入扰动），不许拿真窗口试仪器。
- 关联：`tests/analyze_boss_restore.py` 的 `--self-test` 已含 `intro-phases-reversed` 等负控并通过，但**真收据上的 `diff-detects-perturbation` 没检出**——说明离线负控与真收据的扰动样本不是同一形态，需要统一。
- 剩余缺陷（本票收口清单，下批入口）：①`diff-detects-perturbation` 9/9（最高优先）②intro 重放未发生（repeat 1/2）③`introDoer 'none'` 未同时写 `uncovered(intro-unavailable)` ④`intro-on`/`intro-mid` 未记录 injection 行 ⑤日志把 prefab 名与 display name 分开打。
- 存档基线（#298 收口时）：`SlotA.save=D7865F76…`、`SlotA.options=EF251FB7…`。

## FI-015 空见证不得作判据（2026-10-24 Lead 通则，lane a3 收口新增）

- 规则：任何判据的关键见证量，如果在权威端（主机/A 侧）也是 0 或缺失，就必须记 `UNOBSERVED`/`INCOMPLETE`，**严禁记 `FAIL_NATIVE`**。
- 实例（#88）：判据 `replica.deathShowStarts` 客端计数为 0，但主机（权威端）同项**也是 0** ⇒ 空见证，推不出「客机没回放」；四项计数 25/25、6/6、10/10、1/1 全部相等（两端一致）；反证客机确实重放：B `player.log:2108` `boss death show started via TankTreaderDeathController.OnBossDeath`。
- 修法：
  1) analyzer 侧：跨端判据先查权威端见证量，`witness_authority == 0/缺失` ⇒ `UNOBSERVED(empty-witness:…)`（计入 uncovered、不判失败）；被判据但 `observed` 缺失 ⇒ `INCOMPLETE(missing-observed)`（exit 2）。
  2) 收据侧：跨端收据必须带权威端见证量（主机帧数/生成行数/peak 等），不能只写客端的 0。
- #78 落地：`tests/analyze_old_king.py` 新增 `CROSS_END_WITNESS`（client.frames ← A window.frames；client.rxInvalid/nativeIntro ← B client.frames；client.deathShow ← A death.explosions rows；children.mirror ← A attachments.animators peak）+ `--self-test` 负控「权威 0 / 客端 0 ⇒ PASS_OFFLINE、failed=0」通过。
- 同类三陷阱：**0-哨兵、布局 direct、空见证**——共同点都是把仪器缺陷当产品结论。
