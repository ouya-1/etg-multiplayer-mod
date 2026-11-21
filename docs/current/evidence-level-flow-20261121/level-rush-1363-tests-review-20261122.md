# #1363 普通 Rush flow 夹具最终独立静核

日期：2026-11-22，Asia/Shanghai。报告：`C:/Users/admin/AppData/Local/Temp/level-rush-1363-tests-review-20261122.md`。

## 1. 对象、交接与结论

- 已等到 Faraday 最终交接，并实读 `TEMP/etgm-1363-implementation-handoff-8fdb8c34.json` 与候选 `tests/BossRushOrdinaryFlowTests.md`。
- 最终树：`C:/Users/admin/AppData/Local/Temp/etgm-rush-ordinary-flow-1363`；实核 HEAD `8fdb8c341ddd3f3ea24dc813476734b1c730a5d9`，基线 `6c814c9e`，工作树 clean。以下测试/产品行号相对此树；原版行号相对游戏主仓库 `decompiled`。
- 范围仅新 `BossRushOrdinaryFlowTests.cs`、改版 `BossRushFloorTests.cs`/`test_bossrush_floors.ps1`、交接文及其直接产品依赖。没有将 #1361 的增量通过证据移植成 #1363 通过。
- **结论：主要模式/游标/loader/描述符、checkpoint 外层/native-context codec、continuation 调用与 Clone 分支确实绑定实际源码；普通 GameManager loader 不是重写的业务算法。源码身份 SHA/manifest 已从此现役 runner 移除；编译错误不能被该 runner 接受为业务负控。可交独立执行，但本报告不是正控/29负控/完整产品编译 PASS。**
- 恢复 inventory/ownership/layout/统计记录、原生异步生成、真实网络/Harmony/剧情仍是替身边界。它们限制结论，不构成本报告新增的产品失败或强制迁移任务。

本代理只读完成核查；PowerShell 7、`login:false`，核 cwd/git/规则。候选 CodeGraph 查询明确返回未初始化，未创建/更新索引，随后直接读源码。没有编译、runner/PrepareOnly、测试、游戏或 Harmony 执行，没有修改产品/测试、票、PR、提交或远端；唯一写入是本报告。未使用 WINDOW，N/T 不适用。

## 2. 真源码绑定与旧 suite

`tests/test_bossrush_floors.ps1:28` 用 Roslyn 读取类型并拒语法错误；`:39` 按类直接成员/字段变量名选择，缺失或歧义立即抛异常。不是从名称相近的测试 setter 替换产品。`:75` 的成员表从明确 `SourceDirectory` 读取：

| 路径 | 实际抽取/调用 | 限定结论 |
| --- | --- | --- |
| 普通目的地与描述符 | `Floors` 的 `DescribeNativeDestination/BuildFloorDescriptor/AcceptFloorDescriptor`、`FloorDescriptor`、Past/Shortcut 规则 | 4/5 写入 byte27、往返保留原生模式/游标；非法模式及 scene/index 拒绝；不代完整网关/来源校验 |
| 专用/普通 loader 与就绪 | `BossRushFloors` 的 `FloorDestinationAvailable/NativeBossRushFloorMatches/InvokeNativeFloorDestination`，`Floors` 的 destination/standing/ready 方法 | 普通 4/5 用原生 2/3 mode 与普通 loader；专用 2/3 仍要求真 flow 名和 force 条件；原输入就绪谓词由 fixture 输入决定 |
| checkpoint | `HostCheckpointState` 的 `EncodeHostCheckpoint/DecodeHostCheckpoint`、native-context/stat/string/bool codec；`HostContinuation.AssembleHostCheckpoint`；`CheckpointTransfer.CompleteCheckpointBarrier` | 真外层字段及模式/游标编解码、装配和加载分流；内部 inventory/stats/network/layout 不能按完整产品数据验收 |
| 继续 | 真 `HandleHostRestoreChunk/ApplyCheckpointNativeContext/TickHostContinuation/PrepareHostContinuationForFloorLoad` | 相同 scene/seed 下错 mode/cursor 拒收；host/client 局部恢复安装正确 loader/cursor；不代完整恢复事务/最终握手 |
| Clone | 真 `CloneSetNextLevelIndex/CloneDelayedNextLevel/CloneDelayedBossrushFloor` | 普通 BOSSRUSH 与 Super 原有专用分支保留，客户端不独立改 index/load；不代 Clone 原生死亡/物品消耗及 transpiler 联装 |

旧 `BossRushFloorTests.Main:186` 仍先执行 mode2 的五站和 mode3 的八站、非法 route、force/name/mode/input 就绪、host/client hook 与 barrier 成败分支，之后调用新增普通 flow/checkpoint/Past/IL 用例。原非法值4改为当前非法6是新合法语义变化，不是删掉非法模式测试。旧16负控仍在 runner 列表，新增13项，合计29；`PriorReadiness` 仍为显式旧源码输入的可选额外项，不传不宣称通过。

绑定并不等于所有边界执行：`TryBeginHostCheckpoint/BeginHostFloor` 在 `BossRushFloorTests.cs:115` 附近是记录 descriptor 的桩；`InstallBossRushFloorHooks` 真方法运行于假 Harmony，该 Harmony 仅记录 patch target（同文件`:8`），没有真实补丁安装。`ClientDelayedFloorGuard/LoadCustomLevelPostfix` 在 fixture 是固定桩。此 suite 不能证明完整前缀/后缀、host 生成窗口、客机 deferred follow 与真实 ready ACK 端到端成立。

## 3. 原版普通 loader 投影

最终 runner `:98` 从显式 `DecompiledDirectory/GameManager.cs` 提取完整五个原方法：

- `LoadCustomLevel`（原版`:1465`）、`LoadNextLevel`（`:1943`）。普通主线查表、自增游标、custom 保游标、tutorial 置0、InjectedLevelName 优先并清除等判断都来自原方法正文，不是 fixture 自写一套普通 loader。
- `InstantLoadBossRushFloor`（`:1838`）是旧 route 测试独立 oracle，未用 `BossRushRoutes.TryResolve` 生成预期表。
- 最终已加入 `DelayedLoadBossrushFloor`（`:1816`）及其 `_CR`（`:1828`），旧 fixture 中手写的 delayed Rush 方法已移除。自然出口的 target 捕获/自增和 dispatcher 条件因此来自原版。

`BossRushOrdinaryFlowTests.cs:165` 在两种 mode 下：真实 Describe → 原版 LoadNextLevel → 真 descriptor codec → 真 adapter → 真 readiness，检查 mode、scene、cursor 和普通/专用调用差别；随后通过上述原版 delayed Rush 回到专用 dispatcher。custom 用例覆盖 `tt_sewer/fs_pilot/tt_bullethell`，不是调用原型 DoEffect 去随机获得这些路线。

仍需明确投影端点：`BossRushFloorTests.cs:66` 的 `DelayedLoadNextLevel` 直接调用 LoadNextLevel，没有真实 delay；`:71` 的 StartCoroutine 会同步 drain；`:72` 的 `LoadNextLevelAsync_CR` 是观测桩，记录 definition/InjectedFlowPath、设 last 与 loading=false，不执行真实生成/FSM/场景。LoadCustomFlowForDebug 同样只记录调用，没有执行完整 flow 生成。七主线与 Sewer/Pilot definition 是新 fixture 显式数据，不是实际资源清单或 seed/layout 证据。

`BossRushOrdinaryFlowTests.cs:338` 的 Cecil 检查读取显式 GameDirectory 下实际 `Assembly-CSharp.dll` 的 `TeleporterPrototypeItem.DoEffect`，确认存在 GameManager.DelayedLoadNextLevel 且无 DelayedLoadBossrushFloor。该方法是真只读 IL 检查，不是 fixture 自己的原型方法；但它只检查直接 call 存在/不存在，不验证该随机分支触达、物品获得概率/资源身份、原型完整副作用或真实两端自然出口。

## 4. checkpoint/Past/Clone 的覆盖边界

### checkpoint 具有真实外层，不等于完整恢复

`CheckOrdinaryCheckpoints:245` 用实际 CompleteCheckpointBarrier 和 Assemble，随后真 Encode/Decode/native-context 及 Pack/Unpack 往返；两种普通 Rush 4/5 的 captured=false/true 均有测试。真实 mode/cursor 字段没有由空 Encode/Decode 刷绿。

继续测试故意将 `checkpoint.native.mode` 改 NORMAL，再经真 TickHostContinuation 调 adapter，断言 mode 恢复成2/3、游标3与普通 loader；随后第二次 Tick 检完成分支。client 先投递真外层编码，执行真 HandleHostRestoreChunk、PrepareHostContinuationForFloorLoad(true) 与 adapter。错 mode/cursor 场景最终已显式令 `checkpoint.floor.seed = floor.seed`（`:300`/`:306`），避免因 seed 不同先拒而掩盖被测 mode/cursor 门。

但是这些固定桩必须保留在结果口径：

- `BossRushOrdinaryFlowTests.cs:101` 的 BeginCheckpointNativeRestore 只构造记录；RequireCheckpointNativeRestore、RestoreCheckpointPlayer/NPC/protection 等为空；Matches 仅检查非空/failed（`:109`）。实际 ownership/连接/恢复事务及 inventory 副作用未测试。
- `:138` 的统计 Write/Read 是只写槽位的桩，`StatsRecordSize=36`（`:117`）不是当前产品 Combat 的完整统计布局；CheckpointPlayer 内层也是18字节桩。因而只能说真 checkpoint **外层**与 native-context codec，不可说完整 checkpoint 原字节/所有装备/vitals/统计复原通过。
- `:149` 的 ReceiveCheckpointChunk 固定交付预置 bytes，无网络片段收集、来源、ACK/重试证据；checkpoint checksum/layout/玩家资产等不能以此代验。
- `CheckpointLayoutHash:114` 固定1，测试也将 checkpoint.layout 设1。真实 host layout 分支因恒等值放行，不是实际房间/布局验收；本报告不据此增加 hash 判据。
- 没有执行完整 BeginHostContinuation 读盘/新epoch流程、TickClientHostContinuation 最终恢复握手。两次 host Tick 及 client Prepare 是限定子路径。

旧 CheckBarrier（`BossRushFloorTests.cs:306`）的 captured×assembleFail×loadFail 八组合还在：通过真 barrier 方法及错误捕获，验证专用 loader、bypass finally、release/cancel和错误计数；loadFail 由 native endpoint spy 主动抛异常，不是原生异常实证。普通4/5新增只覆盖 captured成败，不把旧专用八组合自动当普通所有失败边界已验。

### Past 与注入 flow

`CheckOrdinaryPastCheckpoints:352` 覆盖0/4/5、`fs_pilot/tt_bullethell`，真外层 codec 保 mode/arkReset/pastMode/cursor，再 ApplyContext/adapter/readiness；拒专用 Rush 携普通 Ark reset和非法 reset。另覆盖0模式 Shortcut/firstShortcut，以及普通 Rush 不继承 Shortcut 输入。

Past 主游标例外测试是真 `NativeFloorDestinationMatches`，不是笼统放宽 all routes；测试里修改 Pilot cursor后仍 ready 的例外来自产品原规则。它不执行 Ark ResetPlayers/剧情/玩家复原，也不能以两个代表 scene 宣称所有 Past、教程政策、Rat或其它隐藏层全覆盖。tt_sewer普通目的地仅代表一条 custom 隐藏层。

InjectedNext 检查中，CompleteCheckpointBarrier 保留原 Next 的 InjectedLevelName消费/清除，ApplyCheckpointNativeContext 保 InjectedFlowPath。flow 被实际异步生成消费的部分由 `LoadNextLevelAsync_CR` spy模拟，不能当真实注入 flow/layout 一致证据。

### Clone

`:227` 真 CloneDelayedNextLevel 在两种原生 Rush模式和 teamCloneSlot=1 下记录 checkpoint descriptor：普通BOSSRUSH为4，Super仍3专用。client SetNext/DelayedNext不加载、不改cursor。TryBeginHostCheckpoint是固定捕获桩，不执行 Clone transpiler/完整 PrepareLocalClone、消耗/恢复道具或自然重开；该桩的 PrepareLocalClone为空，不能放大为 Clone全链通过。

## 5. SHA/checksum/manifest 移除口径

- 最终 `test_bossrush_floors.ps1` 没有 Get-FileHash、source-manifest、源码/程序集身份 SHA 前后比对，也没有新增按 hash 改变判验收失败的负控。旧 runner 的快照SHA清单逻辑已删除；候选/交接使用 Git commit。
- `PackRecoveryFile/UnpackRecoveryFile`（runner`:95`）仍整段抽取实际 `RecoveryState` 原有持久化封装；原方法 `src/EtgMultiplayerRecoveryState.cs:547`/`:562` 使用 SHA256写读存档payload校验。这是**未改的既有产品格式**，不是新增测试身份回执/源码哈希验收。仅无损往返调用，未另加digest预期、篡改hash负控或manifest。不能写成“仓库产品所有checksum已删除”，也不要求为本票删原产品持久化防护。
- `CheckpointLayoutHash`恒1是明确桩，只用于穿过已有继续分支；不构成真实layout证据或本次新增hash认证。
- 其它旧 `test_bossrush_native_il.ps1`/`test_bossrush_probe.ps1` 仍含 Get-FileHash/身份门（例如前者`:15`/`:24`，后者`:9`/`:11`）；新runner未调用它们。本报告未执行这些旧checker，不把它们历史输出沿用本候选，也不声称所有旧suite哈希已全库移除。

## 6. 29负控与真正业务 FAIL

静态核对最终 runner `:111` 列表：旧16项 WireMode、ReadMode、SceneIndex、SameScene、ForceFlow、FlowName、GameMode、Loader、NextIndex、SuperBound、HostMode、ClientGuard、LoadGuard、OfflineValidation、CheckpointFlow、CheckpointBypass；新增13项 InjectedNext、OrdinaryDescribe、OrdinaryMode、OrdinaryCursor、OrdinaryReady、CheckpointModeWrite、CheckpointModeRead、RestoreMode、PastLoader、PastCursor、CheckpointCursor、HostResumeLoader、CloneOrdinary。完整目标与预期文本在最终交接文`:54`，未发现需用编译错误才能满足预期的判定。

关键裁定链：

1. Replace-Once（`:49`）要求精确单次目标；NextIndex专门保护普通setter，仅破坏专用setter，避免错误负控落到别的路径。
2. 每case先编译，`:186` compileExit非0立即throw，不启动exe，不进入负控passed。状态catch写通用FAIL，不能因状态名没有INFRA字样就将其归为产品失败；日志明确“not behavioral evidence”。该失败case可能尚未入cases数组，应同时读compile.log/failure字段。
3. Baseline（`:191`）要求exe exit0、完整BOSSRUSH-FLOORS summary、checks>0；测试Main只在旧/新suite全部走完后输出summary（`BossRushFloorTests.cs:266`）。
4. 负控（`:192`）要求 **testExit=1 且日志包含完整 `FAIL: <case指定文本>` 行**，不是非零或编译输出中包含某字即可过。`Check:173` 失败会throw相应具名文本；Main`:269`打印Exception.Message并return1。因此缺成员、编译异常、普通runtime异常不会自然满足该具名断言。
5. 该比较使用PowerShell `-contains`（完整行但不区分大小写），不是 `-ccontains`，也未另统计FAIL行数量。Main为fail-fast，只捕获打印一个异常；它没有用异常类型区分业务/基础设施，而靠预期完整文本筛选。可准确称“具名完整行匹配”，不要声称实现了大小写严格/多失败精确计数或异常类型分类。
6. 最终只有所有启用case满足预期才写PASS_OFFLINE_ONLY；清理检查拒绝则改CLEANUP_BLOCKED，不能按PASS交付。Output限定fresh OS TEMP直接子目录，原生PowerShell清理仅枚举本轮scratch路径并检查祖先重解析、所有者/消费者；我未执行清理或证明其实际成功。

本报告只核上述映射与裁定，**没有执行任一正控/负控**。Faraday交接明确均NOTRUN；本轮未读取任何#1363执行成功结果。执行者必须读真实compile/test日志判定；编译过不等业务过，代码绑定/预计断言数量不等29负控已接受。

## 7. 最终交付口径

可按最终 `8fdb8c34` 交独立执行：限定普通Rush mode/cursor/loader与相关外层checkpoint/Past/Clone分流机制；旧专用suite相邻仍在。实际原版loader正文与Cecil入口存在，未用新业务重写制造绿灯；新runner的源码身份hash/manifest门已删除。

后续执行/产品独核保留这里列明的替身边界：真实完整布局、持久化磁盘/全inventory恢复、全Past/隐藏层、真实获得449及使用、实际原生协程/场景、自然回厅/终局、UDP/Steam与两端时序均不能靠本夹具直接勾选。最终版本集成/compat更新由主线程负责；此worker未改Protocol/Mod/HCP/CJ，夹具编译不代完整产品编译。

本报告不新增产品guard、验收hash或范围外测试要求，不改票面勾选，不改写任何旧FAIL/缺证。本轮仅静核完成，未用WINDOW。
