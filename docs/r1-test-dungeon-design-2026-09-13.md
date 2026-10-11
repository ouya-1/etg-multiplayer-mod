# R1 测试地图、用例与脚本设计（2026-09-13）

## 交付状态与适用范围

**R1-INFRA-READY，公共 DoD 未关闭。** 最新结果与原始证据见 [交付记录](r1-delivery-2026-09-13.md)，
写新测试使用 [作者指南](r1-test-authoring.md)。下方 18:43/15:35/14:13 及早期设计均保留为历史，不覆盖最新结果。
用户澄清 R1 是场地和规范/工具，少量具体用例用来验证设施；完整玩法专项按后续功能批次增补。
实际只支持 `groups|probe`，没有 star/chain 兜底；基线在 Prepare 内、AllReady **之前**捕获。
旧映射中的 migrate/reuse 表示复用去向，不代表全部迁移已验收；catalog 中 28 个 draft 明确保留未实现。
三次最新四端各 18/18，参考组四端产品各 73/73；已知产品 FAIL 保留，未改 protocol 17/recovery 2 或冻结 DLL。

## 18:43 接续：九房实测布局

实际采用 `flow.json` 的 15 节点树：Entrance->Hub->T01->Exit，Hub->G1/G2，
G1->T02/T03/T04，G2->T05/T06/G3，G3->T07/T08/T09。不是下方早期 star/chain 草稿。
入口 NORTH 有两个原生出口，按房间本地坐标排序后显式选择 index 0；不会静默换房。
T02 三道横墙从一格修为两格，符合 `DungeonData.CheckIntegrity` 原生规则，未放松格子校验。

三次四开确定性已实测通过，证据 `build/next-round/r1-repeatability-20260913-184251-104`：
每次四端各 16/16，15 个实际节点，layout SHA256
`5D0B728137F172046148795FB844C17582E1C33FC719D6CA81F209680145FE75`。
每次设施启动/加载/退出总 wall 为 46.93/44.82/45.63s；尚不是机制 case 的效率对照。
结果仅 infra PASS/product NOT_RUN，R1-M01 通过；R1 其他合同未自动通过。

目前入口为 `tests/run_r1_dungeon.ps1` 的 `-CompileOnly` 或明确 `-LaunchGame`，
`-TestLayout groups|probe`、`-CaseSet facility|<caseId>`；`probe` 不再是 case selector。
`tools/run_contract_tests.ps1 -Batch R1` 只编译并运行纯合同，不启动游戏。
旧自然地图入口保留；产品仍冻结 protocol 17/recovery 2，R1 未达 INFRA-READY。

## （历史）15:35 接续与安全限制

exact-room probe 已四端实测通过，完整 groups 仍原生生成失败，不能把本文件的九房设计当作已加载完成。
分组图目前为 Entrance->Exit/Hub，Hub->T01/G1/G2，G1->T02/T03/T04，
G2->T05/T06/G3，G3->T07/T08/T09；节点 GUID 固定，degree/出口预检已加入，但该版尚未得到可用九房实测。
移动脚本改为自行驱动原生 HandleForcedMove 枚举器，消除相邻 ForceMoveToPoint 协程交叉取消。
用户反馈后已结束测试并释放鼠标；后续实机启动需显式开关，不能自动再开四端。
新的 cursor guard/watchdog/生成限次只编译及离线验证，不计 Unity PASS。
逐 attempt、已实施/失败/未测列表见 [R1 安全记录](r1-runner-safety-2026-09-13.md)。
**R1 未达 INFRA-READY，产品与公共 DoD 未关闭，范围仍只到 R1。**

## 接续核验与本次设计修正（2026-09-13 14:13）

本节修正下方未验草稿，保留原文供追溯。本次仅授权 R1，不执行 R2。
输入已复制至 `build/next-round/r1-inputs-20260913-141355-183`（138 项）。
52 个产品源码、build/deployed DLL 均匹配冻结 `0DBECB82...`。
已有 3 个测试文件相对历史 manifest 改动，另有 12 个 R1 草稿文件，均先归档再接续。
正式 plugins 中的 fixture 为 `0F282EE8...`，与最近失败 probe 的输出相同；不删除或覆盖。
新增 runner 使用独立 runtime/config/plugins/save/recovery，正式目录全程保持只读。

- 固定版 Alexandria 已实际读取 `BuildFromResource`、`ApplyRoomData`、
  `AddEnemyToRoom`、`AddObjectDataToReinforcementLayer`、`AddExit`、
  `GetNewPrototypeDungeonRoom`、`RoomData`，不只是 README。
- `BuildFromResource` 自带 `DungeonHandler.Register` 全局注入且 Build 异常回退空房，
  不可直接用于本测试。采用等价 JSON 资源，显式 native factory，坏资源立即 INVALID。
- 参考 `AddExit` 直接构造 direction+两格 containedCells；不再从边墙格猜朝向。
  给房间唯一固定 RoomId，初始化所有 collection。native floor cells 由生成器包外墙，
  内墙仅用于 T01 回廊、T02 lane、T03 反弹墙、T06 分区。
- 固定 `groups`：Entrance 连接 Exit 和 Hub；Hub 直接连接 T01、G1、G2、G3；
  G1->T02/T03/T04，G2->T05/T06/T07，G3->T08/T09。不使用长链兜底。
  `probe` 仅 Entrance->Hub->T01 + Exit，先做兼容验证，再装全部九房。
- T01-T09、Hub、Group 的资源在 `tests/assets/test-dungeon/*.room.json`。
  锚点是精确 room-local cell，禁止最近格自动纠正坏锚点；记录 SHA256 和实际可走格/门连接。
  完整 53 文件迁移表是同目录 `legacy-migration.csv`，旧入口全部保留。
- 阶段固定 Prepare->AllReady->Execute->Observe->Quiesce->Reset。
  每端先保存本地原生基线和 EventKey，再发布 Ready；状态带 run/case/ordinal，
  慢 Prepare/Observe 角色由相同序号计算。未准备、未执行、未观测均不能发布成功。
- 同一 case 内的 +10/消费3/旧包重放连续观察；不能按余额回写。
  复活通过原生伤害至倒地和 held rescue input，不直接设置 HP。
- 故障代理解析 v17 外层 12B envelope 及内层 msg/txn/entity，独立于文件协调通道。
  随机选择按 seed/lane/direction/packet ordinal；定向故障由动作阶段激活，
  记录接收、排队、丢弃、实际发送序号和 payload hash，不把 jitter 当成显式乱序。
- 预算分别为 startup 120s、floor setup 60s、setup teleport 1s、短走门 30s、
  机制执行 5-90s、观察 3-20s、Quiesce 5s、同房复位 5s、原生出口 90s。
  实测逐端输出 setup/move/execute/wait/reset 与 fixture CPU，不用预算冒充实测。

历史核验更正：currency `20260912-213318-141` 归档 DLL 为 `650B9139...`，
environment `20260912-233204-216` 为 `BAE345A6...`，后者 A 实际 146/146，
不是顶部历史文字的 129/129。历史 PASS 保留，但不是本次冻结 DLL 的重跑。
历史整轮仍为 18/21 + 两项 LOAD-LADDER FAIL；公共 DoD 未关闭。

依据：`docs/next-round-implementation-plan-2026-09-13.md` 第 4 节（R1）；参考固定版本
GungeonAPI `62cda63a78acb0550cc8ab4ae6ebb5a768bfb132`、Alexandria `d88fe7a6c22c72fa84dab7ddbb9355bf5b6faed9`。
本文件是 R1.1 的设计交付（布局/锚点/映射/schema/阶段机/oracle/故障/时间预算/设施验收），
实施结果与实测数值在后面的“实测记录”一节追加，不覆盖本文的设计值。

产品基线在 R1 期间固定：协议 17、恢复格式 2、DLL
`0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`。R1 只改测试侧。

## 1. 参考源码核对结论（R1.1）

逐文件核对了固定版本的 `dungeongen/DungeonHandler.cs`、`dungeongen/SampleFlow.cs`、
`GAPIModule.cs`、`dungeongen/DungeonHooks.cs`、`dungeongen/StaticReferences.cs`，以及
Alexandria 的 `DungeonAPI/RoomFactory.cs`（上游固定 commit，未在审查证据目录内，按需联网核对签名）。

| 参考 | 实际机制（读源码得出） | 本项目采用 | 明确不照搬 |
| --- | --- | --- | --- |
| `DungeonHooks.LoopGenConstructor` | 用 MonoMod `Hook` 包 `LoopDungeonGenerator(Dungeon,int)` 构造函数，先 `orig`，再从私有 `m_assignedFlow` 取流，抛 `OnPreDungeonGeneration` 事件 | 用本仓库已有的 Harmony 1.x 给同一个构造函数挂 **postfix**，在受控测试标记下调用公开的 `AssignFlow` 替换 flow；卸载时 `UnpatchAll` | MonoMod RuntimeDetour（本仓库只有 0Harmony）；不做全局常驻注入 |
| `DungeonHandler.OnPreDungeonGen` | `flow.name != "Foyer Flow"` 且非回 Breach 时替换；`debugFlow` 开关 | 只在 fixture 的 `-etgm-test-flow=1` 且 `GameManager` 当前正在生成非 Foyer 楼层时替换；替换与否写入 manifest | `GlobalRoomWeight=100`、向 `RoomTables` 注入 `includedRooms`（会污染正常地牢） |
| `SampleFlow.CreateNewFlow` | `ScriptableObject.CreateInstance<DungeonFlow>()`，抄 `subtypeRestrictions/flowInjectionData/sharedInjectionData/fallbackRoomTable/evolvedRoomTable/phantomRoomTable`，再 `Initialize()` | 完全采用这个“新 flow + 借用原生 fallback 表”的骨架 | — |
| `SampleFlow.CreateEntranceExitFlow` | `NodeFromAssetName(flow,"elevator entrance")` 作 `FirstNode`，再挂 `exit_room_basic` | 保留“原生入口房作 `FirstNode`”的思路（电梯/DoorController 等原生 placeable 必须来自原生房间资产） | 依赖 `StaticReferences` 资产包加载（本机未安装该参考 Mod） |
| `SampleFlow.CreateDebugFlow` | 遍历 `RoomFactory.rooms.Values`，每房之间再插一个空 hub 的长链 | 节点按稳定逻辑 ID 顺序构建（不用字典遍历顺序），布局为 Hub + 分组 hub | 每房一 hub 的长链；字典遍历顺序 |
| `SampleFlow.NodeFromAssetName` / `StaticReferences.GetAsset<T>` | 从 `shared_auto_001/002`、`brave_resources_001` 资产包按名字 `LoadAsset<T>` | 用 `Resources.FindObjectsOfTypeAll<PrototypeDungeonRoom>()` 在**已加载**资产里按名字定位原生入口房/出口房（不改资产、不新增包） | 自行 `ResourceManager.LoadAssetBundle` 加载包 |
| `GAPIModule` | `BepInDependency("alexandria.etgmod.alexandria")`，`ETGModMainBehaviour.WaitForGameManagerStart(GMStart)` 后才建 flow/hook | 只要 game-manager ready 后才允许替换 flow（fixture 的 scenario 本来就在 floor 就绪后才触发） | 把 Custom Rooms/Alexandria 变成产品依赖 |
| Alexandria `RoomFactory.BuildFromResource/Build/ApplyRoomData` | `.room` 文件 = **PNG 贴图 + `***DATA***` + JSON**（`enemyGUIDs/enemyPositions/enemyReinforcementLayers/exitPositions/exitDirections/floors`）；`ApplyRoomData` 逐个 `AddExitPosition`、`AddEnemyToRoom`、placeable、event trigger，最后设 category/subcategory | 采用它的**字段语义**（enemyGUID+position、exit position/direction、reinforcement layer、category/subcategory、treadmill/pit 等）在 C# 里直接建 `PrototypeDungeonRoom` | 二进制的 `.room` 资源 + 资产包；吞异常后返回空房（会让坏资产静默变成空房，违反 R1-M02） |
| Alexandria `RoomFactory.CreateEmptyRoom` | `ScriptableObject.CreateInstance<PrototypeDungeonRoom>()`、四向 exit、整房 FLOOR/Stone、`UpdatePrecalculatedData()` | 采用同一构建顺序（先 Width/Height，再 cell 数组，再 exit，再 `UpdatePrecalculatedData`） | 全房地板无边墙的 12x12 空房（没有门/清房语义） |

### 1.1 本机依赖兼容实验结论

- 本机 `BepInEx/plugins` 只有 `EtgMultiplayerMod.dll`；**Alexandria 与 Custom Rooms/GungeonAPI 均未安装**。
  `RoomFactory.BuildFromResource` 依赖资产包内嵌资源，本机没有对应包，也不允许为测试安装/升级依赖。
- 因此按计划 4.1 的“确不兼容时实现经验证的最小测试侧 factory”分支：`tests/TestDungeonFactory.cs`
  用原生 `PrototypeDungeonRoom`/`PrototypePlacedObjectData`/`PrototypeRoomExitData` 直接构建，**不复制**
  参考实现代码，只复用上面列出的字段语义。所需原生成员已在 `decompiled/` 中核对：
  `PrototypeDungeonRoom.FullCellData/Width/Height/exitData/placedObjects/placedObjectPositions/roomEvents/
  UpdatePrecalculatedData()`、`PrototypePlacedObjectData.enemyBehaviourGuid/nonenemyBehaviour`、
  `PrototypeRoomExitData.AddExitPosition(ix,iy,parent)`（内部按 `GetFloorDirection` 推方向，门朝向房间外）、
  `DungeonFlow/AddNodeToFlow/FirstNode/Initialize`、`LoopDungeonGenerator.AssignFlow`、
  `CellArea.PrototypeRoomName`（生成后按名字找回房间）。
- 依赖差异已记录为“测试侧资产来源差异”，不影响产品：exact room 仍是原生 `PrototypeDungeonRoom`，
  门/走廊/封门/清门仍由原生 flow builder 生成。

## 2. 九房布局与锚点（R1.2）

```text
TestFloor F1 (tt_castle 地牢 prefab, 同一 seed)
  Native Entrance（原生 "elevator entrance" 房：电梯平台 = F1->F2 原生出口）
    -> Hub（20x16，四个 spawn pad、协调锚点、短门回路、清单屏障）
       -> T01 Player 24x18
       -> T02 Weapon 36x24
       -> T03 Projectile 32x24
       -> T04 Enemy 48x32
       -> T05 Pickup 28x20
       -> T06 Effects 40x28
       -> T07 Death/Revive 24x20
       -> T08 Reconnect 28x24
       -> T09 Stress 48x36
  Native Exit（电梯离场 = 下一次生成同一 TestFloor 的 F2 命名空间）
```

- 布局变体可切换（`-etgm-test-layout star|groups|chain`）：`star` 为上面的单 Hub 九子房；
  `groups` 为 Hub -> G1/G2/G3 三个分组 hub，各挂三间；`chain` 为参考实现的长链兜底。
  三种都按稳定逻辑 ID 建节点。**默认 star**；若原生生成器在实测中拒绝该布局，记录实测证据后
  才切到 groups，不允许静默换成普通房。
- 尺寸是初始设计值，必须用实测的原生加载/可达性/四端视野结果修正；实测值写在下面的
  “实测记录”里，不能把设计值写成已实测。
- 房间都只开一扇门（除 Hub 开 11 扇：入口 1 + 九房 9 + 出口 1，按实际布局调整），Hub 的门分别在
  四边均匀分布，形成短门回路；`Hub<->Txx` 是唯一允许的原生走门证据。
- 每房锚点（room-local cell 坐标，manifest 里带房间实际 `basePosition` 换算成世界坐标）：

| 房间 | 尺寸(初始) | 锚点 | 原生对象 | 迁移的旧用例 |
| --- | --- | --- | --- | --- |
| Hub | 20x16 | `spawn0..3`(四人独立起点)、`center`、`syncMarker` | 无敌人 | FourPlayerFoyerScenario 的四人 formation/走门 |
| T01 Player | 24x18 | `spawn0..3`、`north/south/east/west` 八向锚点、`rollPad`、`hitPad` | 无敌人 | FourPlayerRoutesScenario 的 pose/formation/走门断言 |
| T02 Weapon | 36x24 | 4 条 lane 的 `laneE<0..3>`/`laneW<0..3>`、`supply` | 4 个低血量靶（BulletMan） | FourPlayerShotsScenario / MeshesScenario 的枪/弹道 witness |
| T03 Projectile | 32x24 | `bounceN/bounceS`、`pierceA/pierceB`（共线）、`ownerTerminal` | 2 个靶 | ProjectileRuntimeTests 的真实弹/终态断言 |
| T04 Enemy | 48x32 | `arena0..5`、`bossBay`、`sealWest` | 6 个普通敌 + 1 个 Boss bay 占位 | FourPlayerCombatScenario / BossScenario / EnemyVisual |
| T05 Pickup | 28x20 | `coinSource`、`walkIn`、`consume`、`equipA/equipB` | 无（奖励由真实敌人死亡产生） | FourPlayerCurrencyScenario（C-T1..C-T3）、FourPlayerPickupsScenario |
| T06 Effects | 40x28 | `waterZone`、`oilZone`、`poisonZone`、`iceZone`、`tableA/tableB`、`breakA/breakB` | 桌/破坏物（能定位到原生 placeable 时预置，否则阶段内原生动态生成并登记） | FourPlayerEnvironmentScenario（含 event2/event3 屏障） |
| T07 Death/Revive | 24x20 | `downA/downB`、`rescueNear`、`cancelZone` | 无敌人（伤害由原生敌弹/环境产生） | FourPlayerLifecycleScenario 的倒地/救援/取消 |
| T08 Reconnect | 28x24 | `snapshotPad`、`outagePad`、`lateJoinPad` | 2 个靶 | FourPlayerReconnectScenario / HostContinuationScenario |
| T09 Stress | 48x36 | `arenaCenter`、`spawnRing0..7`、`churnA/churnB` | 驻留靶 + 可替换 churn 组 | FourPlayerStutterScenario 的工作量输入与计数口径 |

## 3. 旧用例迁移表（不丢旧断言）

| 现有文件/场景 | R1 处理 | 新落点 | 保留的断言 |
| --- | --- | --- | --- |
| `FourPlayerScenario.cs`（WaitFor/Mark/AllMarked/CleanSharedStageFiles） | 复用为运行支撑，新增 `ScenarioCoordinator` 在其上做阶段化 | 全部 T 房 | 屏障语义不变 |
| `FourPlayerCurrencyScenario.cs` | 保留原场景可跑；在 T05 增加固定锚点版本 | T05 | 真实敌人奖励 10、四钱包各 +10、唯一世界副本、零拒绝 |
| `FourPlayerEnvironmentScenario.cs` | 搬到 T06；event2/event3 改基线先锁定 | T06 | 真桌翻、真破坏、blank 事务恰好一次、VFX 锁存 |
| `FourPlayerRoutesScenario.cs` | 迁到短原生门/出口用例 | Hub<->T01、F1->F2 | 真实 tileset/楼层断言，setup teleport 单独计数 |
| `FourPlayerShots/Meshes/Combat/Boss/EnemyVisual*` | 保留原场景，机制 witness 落到 T02/T03/T04 | T02/T03/T04 | 原生 sprite/mesh/伤害归属 |
| `FourPlayerLifecycle/Reconnect/HostContinuation` | 保留原场景，在 T07/T08 建同机制 case | T07/T08 | 倒地/救援/恢复/库存证据不删 |
| `FourPlayerStutterScenario` + `StutterFixtureAccounting/Counterexamples` | 保留，T09 提供同一输入与统一计数作用域 | T09 | 帧/队列/内存门槛与反例 |
| 纯逻辑 runtime tests（53 个文件） | 全部保留，R1 不改断言 | — | ⚠️ **已废弃（2026-09-21）**：`run_runtime_smoke.ps1` 自该日起只打印废弃横幅并 `exit 2`，"仍全绿"**不再成立**（其 runtime tests 仍用 `IPEndPoint` 当 peer 表键，产品已是 `Dictionary<PeerHandle, Peer>`）；替代 `run_four_player.ps1` + `build/compile-fixture-check.ps1`，判定见 `tests/runtime-smoke-status.md` |

每个旧文件都在本节登记“复用/迁移/保留自然地图/需补用例”四选一，新增用例必须在
`TestCaseCatalog` 里带 `relatedFinding`/`migratedFrom` 字段回指。

## 4. case schema 与阶段机（R1.3）

结构化 case 记录（`TestCaseCatalog`，TSV+代码双份，产品不解析原生 RoomData）：

```text
caseId, roomId, mechanismTags, relatedFinding, migratedFrom, requiredAssets, participants,
initialState, actions, expectedObservations, faultProfile, deadlines, resetPolicy, observationSchema
```

- `caseId` 固定为 `<ROOM>-<NN>`（如 `T05-01`），不随协议升级改变；子集执行按 room/case/tag 选择。
- 阶段机（`ScenarioCoordinator`）：

```text
Load/ResolveRoom -> Prepare(锁四端基线) -> AllReady -> Execute(原生操作) -> Observe(逐事件验证)
  -> Quiesce(等本 case 终态) -> Reset(残留检查) -> 下一 case
任一阶段失败 -> 保存 trace/截图/状态 -> 保留 FAIL/INVALID
```

- EventKey = `runId/attemptId/stage/role/actionOrdinal`，再关联现有产品 txn/实体 ID；
  R1 不伪造产品未实现的 Branch/Incarnation 字段。
- 复位：每阶段先释放输入、取消本 fixture 发起的计时/故障计划，保留最后状态再清理；
  `SameRoomReset`（同房复位，便宜）/`ReloadFloor`（重生成整层）/`NewSession`（新会话）三档，
  在同一 case 内连续观察的步骤合并，不为每条断言重开四进程。
- 禁止用直接写钱包/HP/统计/ledger/tombstone/水位来让断言通过；`Prepare` 里设置的初始资产
  必须登记在 `initialState` 并在结果里回显。

## 5. Oracle、故障与驱动（R1.5）

- `ScenarioOracle` 只读原生结果：`PlayerController.carriedConsumables.Currency`、
  `HealthHaver`/`PlayerVitals`、`Dungeon.data.rooms`/`RoomHandler.IsSealed`/`GetActiveEnemies`、
  `tk2dBaseSprite` renderer/mesh/collider、`CurrencyPickup` 对象集合、Goop cell。
  产品 counter 只作辅助诊断；fixture 永不“写 counter 再验证 counter”。
- event2/event3/silent：先锁定基线（`Prepare` 四端 AllReady 后读），再执行；不使用
  `lastExecutedTxn != baseline` 这类会被抢先执行破坏的观察方式。
- body 与 shadow/gun/outline 分开定位；截图带 instanceId/collection/clip/frame。
- `FaultScript`：版本化包选择（按当前协议 17 的 envelope 解析 message id）、固定 seed、
  定向首请求/首 ACK/终态丢失、重复、2->1、1->3->2、0.5s/2s outage；输出实际入/出顺序日志。
- runner 新增参数（`run_four_player.ps1`）：`Scenario=dungeon`、`RoomSet`、`CaseSet`、
  `CandidateManifest`、`FaultSeed`、`FaultScript`、`TestLayout`。
  非本批参数一律保持原语义；改名同时更新本文与运行说明。
- 观察器/日志用有界 ring buffer，按事件/失败输出；帧门槛不因“夹具耗时可解释”豁免。

## 6. 时间预算（初始，实测后修正）

| 阶段 | 预算 | 说明 |
| --- | --- | --- |
| 四端启动 + 选人 + Foyer | ≤ 60s | 已有 e2e 实测约 35-50s |
| TestFloor F1 生成 + 九房定位 | ≤ 20s | 新生成，与自然地牢同量级 |
| 单 case Execute+Observe | 20-90s | 按机制（charge/beam/投掷需真实动画时长） |
| 单 case Reset | ≤ 10s | `SameRoomReset` 为主 |
| T01-T09 全组一轮 | ≤ 12min | 与计划 10.3 的“短回归 8-12 分钟”一致 |
| 设施验收（M01+M03+M05+M06） | ≤ 6min | 只跑设施与代表正例/反例 |
| 定向故障档（80ms/150ms + 定向丢失） | 各 ≤ 10min | 只跑相关 case 子集 |

## 7. 设施验收条件（R1-INFRA-READY）

对应计划 4.9 的表，逐条落地方式：

| 编号 | 落地 | 判据 |
| --- | --- | --- |
| R1-M01 | `Scenario=dungeon -RoomSet all` 三次新 run | 九房全部加载；manifest/布局/门/资产 hash 四端一致且三次一致 |
| R1-M02 | `-CaseSet invalid-asset` / 手改 manifest hash | 设施 INVALID 且报出具体房间/字段，不静默替房 |
| R1-M03 | Hub 原生走门 + T04 真清门 + 电梯换层；另有 setup teleport | `nativeEntry` 与 `setupTeleports` 分账，warp 不计 native |
| R1-M04 | 单 case/房间子集/整组，case 失败后清理 | 可直接重跑；无残留对象/输入/故障计划 |
| R1-M05 | 原生正例（敌人真死→门开）+ 当前产品已知缺陷 | 正例有独立 oracle 证据；缺陷保留 product FAIL |
| R1-M06 | 无标记开局 + fixture 装载失败 | 正常地牢未被注入；hook/config/save 恢复 |
| R1-O01 | event3 基线竞态反例（旧 oracle FAIL，新 oracle 关联正确） | 旧反例保留 |
| R1-O02 | 四端轮流慢 Prepare/Observe、重复事件 | 不丢事件、不错归属 |
| R1-O03 | 只留 shadow / 缺 body 的测试副本 | 视觉断言 FAIL |
| R1-O04 | 错误 DLL/fixture/case manifest | INVALID，精确到输入项，不覆盖历史产物 |
| R1-O05 | 产品断言失败与启动超时各一例 | 前者 FAIL 保留，后者才允许有限 infra retry |
| R1-O06 | 80/150ms、定向丢失/乱序、复位 | 实际交付顺序与原生结果可联接 |

`infraResult` 与 `productResult` 分开记录：R1 允许产品红灯，但设施必须绿。

## 8. 实测记录（实施后追加）

见 `build/next-round/<runId>/batch-closeout.md`；本文件在 R1 结束时补实测尺寸、生成器接受率、
门连接、每 case 实际耗时与最终设施验收结论。

## 9. 复用与不照搬清单（交付物摘要）

- 复用：原生 flow 生成器与 `overrideExactRoom`；原生门/走廊/封门/清门/电梯；
  原有 fixture 的屏障、相机、日志、runner 结构；旧场景断言全部保留。
- 不照搬：向正式 room table 注入、`GlobalRoomWeight=100`、每房一 hub 的长链、
  二进制 `.room` 资产包加载、吞异常返回空房、把参考 Mod 变成产品依赖。
