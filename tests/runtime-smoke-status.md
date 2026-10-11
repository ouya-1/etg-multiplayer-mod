# `run_runtime_smoke.ps1` 状态：**已废弃（DEPRECATED，第 12 轮 2026-09-21）**

**结论：废弃，不修。** 脚本本体已换成"只打印废弃通告并 `exit 2`"的 shim（不编译、不部署、不起游戏），
本文件是它的替代路径、覆盖损失与复活配方的记录。

## 1. 判定证据（全部只读复现）

| # | 事实 | 证据 |
|---|---|---|
| 1 | 它是**编译通过**的，所以坏在**运行期**，编译器看不见 | 把脚本里那 31 个源文件用 `csc -langversion:5` 单独编译：`EXIT=0`，只有既有 warning |
| 2 | 产品的 peer 表已改成 `Dictionary<PeerHandle, Peer>` | `src/EtgMultiplayerMod.cs:398`（R13.3："连接身份是 transport-neutral 的句柄"） |
| 3 | 但**十个** runtime 测试文件里还有**十一处**用 `IPEndPoint` 当键 | `BossAssemblyRuntimeTests.cs:50`（及其后 `peers[1..3]` 的用法）、`EnemyViewportRuntimeTests.cs:19`、`FloorRuntimeTests.cs:95`、`HostCheckpointRuntimeTests.cs:244`、`IdentityRuntimeTests.cs:45` 与 `:61`、`LifecycleRuntimeTests.cs:73`、`PickupRuntimeTests.cs:100`、`SessionRuntimeTests.cs:118` 与 `:231`、`WorldRuntimeTests.cs:381` |
| 4 | 只有**一个**文件被迁移过，说明漂移是"半途而废"而不是"已修" | `EnemyVisualRuntimeTests.cs:182-190`（它构造 `EtgMultiplayer.PeerHandle`，注释里写明"peers table is now Dictionary<PeerHandle, Peer>"） |
| 5 | 它的契约是"产品的**私有**反射形状不变" | 31 个源文件里 198 个不同成员名走反射（`GetModField("…")`/`SetField(…,"…")`/`Value<T>(…,"…")`）；任何一次产品重构都会静默让它失效，而它**没有任何离线门** |

另有一份**独立的** 2026-09-14 记录已经观察到同一件事：`docs/r5-mesh-twoslot-2026-09-14.md:41` 写"676 项
`run_runtime_smoke.ps1` … **先失败后挂起**"，首个异常正是夹具侧 `TestClientPlayerSlots`（即 §1 表里 `SessionRuntimeTests.cs` 那条）。

⇒ 这十一处在第一次插入 peer 时就会抛（`IDictionary[IPEndPoint]` 打到 `Dictionary<PeerHandle,Peer>`），
整跑必然红；而且**修也不可验证**：它只能靠"部署插件 + 起游戏"验证，本轮纪律不允许，修完即为"盲修"。

## 2. 替代路径（**没有覆盖损失的部分**）

| 覆盖面 | 现在的入口 |
|---|---|
| 四端真实行为（30+ 场景） | `tests/run_four_player.ps1 -Scenario <name>` |
| 夹具全表编译 | `multiplayer_mod/build/compile-fixture-check.ps1`（`csc -langversion:5` × `tests/r1-fixture-sources.txt`） |
| 产品/夹具契约（离线、可反复跑） | `tests/test_r1_contracts.ps1`（**214/214**）、`test_r1_runner_contracts.ps1`、`test_exit_gate_contracts.ps1`、`test_aliveset_contracts.ps1`、`test_ui_contracts.ps1`、`test_opcode_reachability.ps1`、`test_r2/r3/r4/r12/r13_contracts.ps1` |
| 第 12 轮新增的门（离线可重跑） | `tests/test_shots_class_gate.ps1`（34 例）、`tests/test_bosscase_gates.ps1`（25 例） |
| 卡顿读数 | `tests/summarize_stutter.ps1`（`run_four_player.ps1` 跑完自动调）+ `<run>/gate-accounting.tsv` |

## 3. 覆盖损失（**明说，不藏**）

丢掉的是**进程内、单元级**的内部路径覆盖：主机伤害仲裁（`CombatRuntimeTests.TestHostDamageArbitration`）、
恢复/检查点状态机（`RecoveryRuntimeTests`/`HostCheckpointRuntimeTests`）、逐数据报记账（`EnemyViewportRuntimeTests` 等）
这类"直接在单进程里驱动产品内部字段"的断言。四端 runner 覆盖的是"真实四进程下的可观察行为"，不会把这些内部不变式逐条钉住。

## 4. 复活配方（若将来要恢复）

1. 把 §1 表里那十一处 `IPEndPoint` 键迁到 `PeerHandle`（照 `EnemyVisualRuntimeTests.cs:182-190` 的写法）；
2. **加一条形状契约**（离线可跑）：扫 `tests/*RuntimeTests.cs` 里的反射成员名/类型，与产品源码对不上就红
   —— 否则同样的烂法会再发生一次（这正是本文件存在的理由）；
3. 记住验证仍需"部署插件 + 起游戏"，所以它天然比离线门贵。**例外只有一个**（实测更正，见 §6）：
   `tests/TransactionCounterexamples.cs` 与其依赖的五个产品源文件是纯 .NET，已用 `csc` 离线跑通（51/51）；
   `StutterFixtureAccounting.cs` / `StutterFixtureCounterexamples.cs` 虽然**不写** `using UnityEngine`，但
   `StutterFixtureAccounting.cs:130` 的 `LiveEnemies(List<AIActor>)` 直接引用**游戏类型**，编译期就需要
   `Assembly-CSharp.dll`，运行期要活体 `AIActor` ⇒ **不能**离线复活。

## 5. ⚠️ 孤儿清单（待用户裁定 —— **不删任何文件**）

`run_runtime_smoke.ps1` 废弃后，它那 31 份源文件变成"孤儿"：**当前不在 `tests/r1-fixture-sources.txt`、
无 runner 编译、全仓 `grep` 0 命中**。按 Main 的裁定：**先写清状态，不删**（删除是破坏性动作，需用户拍板）。
下表逐个列出（"它测什么"取自文件里实际的 `Test*`/入口方法名，不是臆测；反射命中数 = 该文件里
`GetModField/SetField/Value<T>` 这类**私有形状**取数的条数，是"会随产品重构静默腐烂"的度量）。

| # | 文件 | 行 | 它测什么（实测提取的 `Test*` 方法） | 状态/建议 |
|---|---|---|---|---|
| 1 | `TransactionCounterexamples.cs` | 217 | `Run(check)`：Blank 交易账本反例（F6 模板 key 折叠、墓碑账本、位置采样历史）51 条 | ✅ **已复活**（§6，`tests/run_orphan_counterexamples.ps1`，实测 51/51） |
| 2 | `StutterFixtureAccounting.cs` | 203 | 卡顿 soak 的**记账规则**（`CountsAsCleared`/`CountsAsReallyCleared`/`WalkArrived`/`CountsAsDescended`/`HasValidPlay`/`LiveEnemies`） | ⚠️ 想复活须先去掉 `AIActor` 依赖（`:130`）：把规则改成对最小字段的纯函数；本轮判**不复活** |
| 3 | `StutterFixtureCounterexamples.cs` | 182 | `Run(check)`：上面那些记账规则的**反例** | ⚠️ 与 #2 同生共死（它调用 `StutterFixtureAccounting`）⇒ 同上 |
| 4 | `IdentityRuntimeTests.cs` | 81 | `TestStableParticipantIdentity` | ⚠️ 源码无 Unity，但反射产品私有字段 ⇒ **能否离线跑未实测**；且 `:45`/`:61` 是那 11 处键站点之一，**必须先迁键** |
| 5 | `RoomRuntimeTests.cs` | 103 | `TestIndependentRoomState` | ⚠️ 同上（无 Unity，反射私有字段，未实测；`:?` 也有 1 处 `IPEndPoint`） |
| 6 | `RuntimeSmokeTests.cs` | 766 | `TestLocalEnemyVisibility` / `TestDeferredEnemyCreation` / `TestEnemyLifecycle` / `TestDestroyedActorBroadcast` / `TestPlayerFloorStamp` | ❌ 需 Unity/BepInEx + 私有反射形状（70 处反射命中，含 11 处 `IPEndPoint`）⇒ 建议弃 |
| 7 | `MenuRuntimeTests.cs` | 171 | `TestNativeMultiplayerMenu` | ❌ 同上（80 反射命中）；原生 UI 菜单的"能开"已在 `FourPlayerMenuScenario` 里跑真进程 |
| 8 | `SessionRuntimeTests.cs` | 404 | `TestFourPlayerSession` / `TestHostRelay` / `TestClientPlayerSlots` / `TestRosterEpochIsolation` / `TestConnectTargetParsing` / `TestSessionControlReplay` | ❌ 同上（86 反射命中，16 处 `IPEndPoint`）；`run_four_player.ps1` 的多场景启动/重连已覆盖行为面 |
| 9 | `WorldRuntimeTests.cs` | 439 | `TestWorldRecovery` / `TestEnemySampleOrdering` / `TestHostDefinitionResponse` / `TestSnapshotChunking` / `TestWorldEnvelopeScope` | ❌ 80 反射命中；`FourPlayerEnvironmentScenario`/`FourPlayerEnemyTeleportScenario` 覆盖可观察面 |
| 10 | `PlanARuntimeTests.cs` | 284 | `TestEnvironmentRequestDeadline` / `TestEnemyRemovalWireFormat` / `TestWorldEnvelopeBudgetClass` / `TestRemovalStopsResurrection` / `TestEnvironmentIndexReuse` | ❌ 52 反射命中；`FourPlayerEnvironmentScenario`/`EnemyVisualRuntimeTests`（已迁移那份）覆盖同类 |
| 11 | `CombatRuntimeTests.cs` | 331 | `TestHostDamageArbitration` / `TestGodModeOptOut` | ❌ 28 反射命中；**四端伤害归属**已在 `FourPlayerCombatScenario`（`TotalDamage()` 断言）跑真进程 |
| 12 | `VitalsRuntimeTests.cs` | 185 | `TestVitalsProtocol` / `TestNativeVitalsObservation` | ❌ 32 反射命中；`run_four_player.ps1 -Scenario vitals` 覆盖 |
| 13 | `TargetRuntimeTests.cs` | 161 | `TestRemoteEnemyTargets` | ❌ 31 反射命中 |
| 14 | `EnemyViewportRuntimeTests.cs` | 147 | `TestRemoteViewport` | ❌ 含 :19 键站点；视口可见性已在 `FourPlayerEnemyTeleportScenario`/`AliveSetContractCases` 覆盖 |
| 15 | `EnemyVisualRuntimeTests.cs` | 227 | `TestEnemyVisibilityReplication` | ⚠️ **唯一被迁移过的那份**（`:182-190` 构造 `PeerHandle`）；若要复活，它是唯一现成样板 |
| 16 | `FloorRuntimeTests.cs` | 127 | `TestExplicitFloorProtocol` | ❌ 含 :95 键站点；楼层/换层行为在 `FourPlayerRoutesScenario` + `FourPlayerProgressionScenario` |
| 17 | `ProjectileRuntimeTests.cs` | 223 | `TestProjectileRecordValidation` | ❌ 21 反射命中；弹幕记录校验的**当前面**在 `FourPlayerShotsScenario` + 本轮新增的 `ShotsVisibility*` 规则/反例 |
| 18 | `ExitGateRuntimeTests.cs` | 143 | `TestExitGatePolicy` / `TestExitGateObservedSlots` | ❌ **有具名后继**：`tests/ExitGateContractTests.cs` + `test_exit_gate_contracts.ps1`（离线复跑实测 `EXIT_GATE_RESULT infra=PASS failures=0 mutantControlsMissed=0`，自己带负控） |
| 19 | `PickupRuntimeTests.cs` | 222 | `TestPickupProtocol` | ❌ 31 反射命中；拾取在 `FourPlayerPickupsScenario`/`FourPlayerEquipmentChecks` |
| 20 | `PickupRuntimeScenario.cs` | 187 | 单进程复现多人掉落流程（无 `Test*`，场景脚本） | ❌ 同上 |
| 21 | `LifecycleRuntimeTests.cs` | 268 | `TestCoopProtocol` | ❌ 含 :73 键站点；倒地/救援在 `FourPlayerLifecycleScenario` |
| 22 | `RocketRuntimeTests.cs` | 75 | `SetRocketField`（无 `Test*`，故障注入工具） | ❌ 火箭/Beholster 故障已在 `FourPlayerBossScenario -Scenario boss` + jammed 矩阵 |
| 23 | `BossRuntimeTests.cs` | 176 | `TestBossAndRocketProtocol` | ❌ 36 反射命中；Boss 协议已被 `FourPlayerBossScenario`/`FourPlayerBossCasesScenario` 取代 |
| 24 | `BossAssemblyRuntimeTests.cs` | 138 | `TestBossAssemblyGate` | ❌ 56 反射命中，含 :50 键站点 |
| 25 | `DebugRuntimeTests.cs` | 85 | `TestDebugGodModeControl` | ❌ 24 反射命中 |
| 26 | `SharingRuntimeTests.cs` | 147 | `TestPrivatePickupSharing` | ❌ 33 反射命中；私有拾取共享在 `FourPlayerEquipmentChecks` |
| 27 | `PlayerShotRuntimeTests.cs` | 123 | `TestPlayerShotVisualProtocol` | ❌ 含 :? 键站点；弹幕视觉协议被**本轮**的 shots 夹具/规则/反例全面接管 |
| 28 | `PlayerMeshRuntimeTests.cs` | 483 | `TestPlayerMeshTwoSlotInterleave` / `TestPlayerMeshTwoSlotBounds` / `TestPlayerMeshProtocol` | ❌ **有具名后继**：`FourPlayerMeshesScenario` 的 `M02 ... reassembly window` 两槽交错/界限用例是同一断言语义的迁移版 |
| 29 | `RecoveryRuntimeTests.cs` | 444 | `TestRecoveryPreload` / `TestRecoveryFileStorage` / `TestRecoveryProtocol` | ❌ 96 反射命中，含 :? 键站点；恢复面在 `FourPlayerHostContinuationScenario`/`FourPlayerReconnectScenario` |
| 30 | `HostCheckpointRuntimeTests.cs` | 336 | `TestHostCheckpointState` / `TestCheckpointTransferCodec` / `TestHostGuard` | ❌ 100 反射命中，含 :244 键站点 |
| 31 | `FoyerGateRuntimeTests.cs` | 84 | `TestFoyerPartyGate` | ❌ **有具名后继**：`FourPlayerFoyerScenario`（第三方进门前厅 party gate） |


**这 31 份的当前状态（实测）**：全部**不在** `tests/r1-fixture-sources.txt`（`grep` 0 命中）；**没有任何 runner 再编译它们**
（`tests/run_runtime_smoke.ps1` 已是 shim）；对全仓 `grep run_runtime_smoke` 只剩本文档与已改向的文档引用。
它们仍能被 `csc` 编译成 smoke 程序集（那 31 份一起编 `EXIT=0`），但那条链**没有任何入口再调用** ⇒ 这就是"孤儿"的定义。

**我的建议排序（有证据的部分）**：

1. **已复活，保留**：`TransactionCounterexamples.cs`（+ 它依赖的 5 个产品源文件）⇒ §6 的离线 runner 已接进 `tests/`。
2. **想复活必须先改设计**：`StutterFixtureAccounting.cs` / `StutterFixtureCounterexamples.cs` ⇒ 卡在 `AIActor`（见 §4.3）：
   把 `LiveEnemies` 这类规则改成"对最小字段集的纯函数"（返回值只看 `IsDead`/`IsGone`/`healthHaver` 三个布尔），
   就能和 #1 一样离线跑；否则只能回游戏里跑。
3. **未实测、但源码无 Unity**：`IdentityRuntimeTests.cs` / `RoomRuntimeTests.cs` ⇒ 值得花 10 分钟试编一次
   （它们反射的是产品私有字段，若那些字段所在的类型是纯 C# 就有可能离线跑）；注意二者都含 `IPEndPoint` 键站点，
   **无论复活与否都要先迁键**。
4. **建议直接弃**：其余 26 份。理由：① 全部依赖 Unity/BepInEx 运行环境（只能"部署 + 起游戏"验证）；
   ② 契约是产品**私有反射形状**（合计 198 个成员名），产品一动就静默失效——这正是它们烂掉的原因；
   ③ 其中 3 份有**具名后继**（`PlayerMeshRuntimeTests` → `FourPlayerMeshesScenario` 的 `M02` 两槽用例；
   `ExitGateRuntimeTests` → `tests/ExitGateContractTests.cs` 离线套件；`FoyerGateRuntimeTests` → `FourPlayerFoyerScenario`），
   行为面已经被真进程或离线门接管。

## 6. 推荐路径：已实测的**离线复活**（`TransactionCounterexamples.cs`）

**判据（机械可判，"不需要部署/起游戏"的原因）**：
① 源文件里没有 `using UnityEngine`、也没有 `UnityEngine.` 调用；② 它引用的产品类型（`ProjectileTemplateKey`/
`TombstoneLedger`/`TombstoneBloomFilter`/`PositionSampleHistory`/`TransactionLedger`）都在**各自独立、同样无 Unity** 的
`src/EtgMultiplayer*.cs` 文件里。两条都成立 ⇒ `csc` 只需这 6 个 `.cs`、**零游戏程序集引用**即可编译，控制台 `Main`
可直接跑断言（和 `tests/ShotsVisibilityCounterexamples.cs` 同形）。

**已落地**：`tests/run_orphan_counterexamples.ps1`（离线，不部署不起游戏）。它做三件事：
1. 先断那 5 个产品源文件**仍然无 Unity** —— 谁哪天给它加了 `UnityEngine` 依赖，这条会**具名红**
   （`ORPHAN-COUNTEREXAMPLES RED <file> now depends on UnityEngine …`），而不是静默失效；
2. 用 `csc -langversion:5 -codepage:65001` 编译 `tests/TransactionCounterexamples.cs` + 那 5 个源文件 + 生成的小 `Main`；
3. 运行并把计数与退出码透传。

**实测**：`ORPHAN-COUNTEREXAMPLES passed=51 failed=0`，`exit 0`，产物在 `build/next-round/orphan-counterexamples-<时间戳>/`。
