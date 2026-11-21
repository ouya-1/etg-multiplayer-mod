# #1361 真终局协调产品独立反驳

审查完成日期：2026-11-22（Asia/Shanghai，跨日继续）。指定候选 `d13f1e6666060aa415b60ff883b0ef4ec90ce94f`。

候选绝对目录：`C:/Users/admin/AppData/Local/Temp/etgm-terminal-coordination-1361`。启动核实 HEAD 为上述候选；结束时 worker 已推进到 `3acf96d5ca0618176ca14a8ed0924a924c11873f`，工作树仍干净。增量仅改3个旧fixture runner的编译参数数组展开，`d13f1e66..3acf96d5` 的 src 差异为空，所以本报告产品结论仍指同一8src产品。审查相关原有调用者和旧 fixture；未审 #1360、未编辑产品或测试、未运行编译/测试/游戏。

## 结论

**限定产品静态审查可接受：本轮没有发现可以确定为 #1361 产品阻断的问题。** 已逐序推演 lease 创建之前的场景判别、local-first、host-first、final-first、phase1/phase2生命状态、合法最终表 ACK 和延后展示、失去 Outcome 的 UDP 最终表兜底、迟到 DeathView、失败不冒充完成、finished lease 与 ClearBossState 退役。

这不等于执行测试、真实 Harmony 安装或实机验收通过。特别是同 scope fixture 和 source-shape 检查不能证明真实剧情执行；独立执行由主代理另排。本报告列出具体待执行输入和预期，不伪报运行结果。

当前产品与原最小方案的一处有意实现差异：合法 `reason=2` 的最终结算表也调用 `ReceiveHostVictoryOutcome`，成为 host 胜利授权兜底，而不是必须另收到 Outcome 包。该表来自已有主机结算通道，仍经过原有入口/协议/校验/记录解析；它不表示客机本地终点，不会把 phase1/phase2 life 或本地 true/true 改成胜利授权。此差异符合本次要求的 droppedOutcome final 兜底。

## 环境与方法

- 工作命令 PowerShell 7.6.5、login:false；核 cwd 为主仓库，目标 Git 根为指定 worker 目录。
- 读取适用 worker 根 AGENTS；src 未发现下级 AGENTS。用户最新只读/不执行要求优先，本轮不写票、PR、提交或推送。
- CodeGraph 优先 query 尝试指定 worker 路径，返回未初始化；没有建索引或修改 codegraph，随后直接读取最终候选 diff 与带行号源码。
- 8 个产品文件：TerminalCoordination、Lifecycle、PastScene、Scoreboard、GuideDeathReplay、ConvictDeathReplay、BossDeathView、Bosses。相关旧 PersonalBook 与 Driver 只为确认实际调用作用；没有重新泛扫终局或 #1360。
- 阅读限定旧 fixture 及 runner 源码，不执行。静态分析、fixture 形状、运行证据分开。
- 没有 WINDOW、双端采样或 N/T 判断，没有游戏进程操作。

下述 `src/...` / `tests/...` 路径均相对上述 worker 目录；原版依据 `decompiled/...` 来自主仓库已有反编译材料。

## 产品接点

| 产品位置 | 本轮核实 |
|---|---|
| `src/EtgMultiplayerLifecycle.cs:335` | 主机真实 session 内 true/true 先 PublishHostVictoryOutcome 再 RequestVictorySettlement；客机普通 true/true return false，只在明确的本地重放 MoveNext 栈记 NativeVictoryReached |
| `src/EtgMultiplayerTerminalCoordination.cs:34` | hostOutcomePackets 非空时不重复生产；原有 PastScene 控制包编码保留，并另持有 packets 引用 |
| `src/EtgMultiplayerTerminalCoordination.cs:10` | 即便 ending lease 尚未创建，当前 descriptor 的 fs_guide/fs_convict 仍判必须等本地剧情 |
| `src/EtgMultiplayerTerminalCoordination.cs:20` | localReady 要求 Finished、NativeVictoryReached、Driver.Result=Completed 三者同时成立；不把定时器或状态包当本地完成 |
| `src/EtgMultiplayerTerminalCoordination.cs:48` | host授权后仍先核本地 ready；开页函数返回并确定 victorySettlementRequested 后才退役 lease；最终表延后 ApplyReceivedSettlement |
| `src/EtgMultiplayerPastScene.cs:1070` | 普通胜利 Outcome 在设置 pastSceneActive 之前分支，避免启动 Guide/Convict 远端导演 |
| `src/EtgMultiplayerPastScene.cs:1089` | 原有非胜利 Outcome 参数拒绝保留；正常胜利先交协调，不立即释放身体/开页 |
| `src/EtgMultiplayerLifecycle.cs:1649` | life phase记录为 terminalSettlementPhase；Guide/Convict待剧情期间 phase1 通常不进入 settlementPending；phase2 life不直接发胜利 |
| `src/EtgMultiplayerScoreboard.cs:1201` | 合法最终表存缓存并立即 ACK；reason2只交终局协调，reason1/3沿原有失败/决斗结算 |
| `src/EtgMultiplayerScoreboard.cs:1425` | life phase非零仍可发送 FinalStatsReady，不要求先设置本地 pending；收到最终包后停止重复 ready |
| `src/EtgMultiplayerScoreboard.cs:1458` | 最终表未 ACK 的发送分支同时补发 host Outcome；不依赖已停止的 TickPastScene |
| `src/EtgMultiplayerLifecycle.cs:552` | 真正交接时先 ClearPastScene、ClearBossDeathView，再 PauseRaw，然后用独立 clientVictoryPageOpening 调原生书 |
| `src/EtgMultiplayerBossDeathView.cs:22` | 已请求胜利后不再建立迟到死亡视图；原接收入口在 view=null 时直接返回 |
| `src/EtgMultiplayerBosses.cs:2096` | ClearBossState 先 ResetTerminalCoordination，后清视觉与 replay；使 waiting lease Restore 不被旧 pending/finalized 阻止 |

## 逐时序静态矩阵

“静态成立”只表示当前代码会走所列分支，未运行确认。

| 编号 / 输入序列 | 产品实际流程与预期 | 静态结论 |
|---|---|---|
| T01 Guide scene，死亡演出尚未建立 ending lease，host Outcome到 | TerminalCoordination:14–16 由 fs_guide 识别 required；Ready=false，:53返回。PastScene:1076 在 active之前分支，不 Pause、不启动远端 credits。死亡演出仍可在 GuideDeathReplay:274 创建 lease | 成立；需执行覆盖“无lease”而非只测Running lease |
| T02 Convict scene，同样 host先于lease | fs_convict 判required，等待本地；ConvictDeathReplay:215 后创建lease。不能只凭null lease立即开页 | 成立 |
| T03 任一上述scene，合法reason2 final先于lease且Outcome丢失 | Scoreboard:1201存final、:1202 ACK、:1203记host授权；required/ready仍使协调返回。不设置pending/finalized、不阻NPC和上车 | 成立 |
| T04 local-first：原生尾部true/true，随后Driver Completed，host未到 | Lifecycle:342–346只标该lease NativeVictoryReached并拒开；Finish置Finished，调用协调因无host返回，lease引用保留。不Restore，不增加失败计数，不Pause | 成立 |
| T05 T04后 host Outcome到 | 双条件满足后Lifecycle:552交接，Pause在本地剧情完成后；TerminalCoordination:58/63计completed并移除lease。Tick不再推进原Driver | 成立 |
| T06 T04后只收到合法reason2 final，Outcome仍丢 | final数据/ACK先处理，final调用同一host授权，双条件满足后开一次并ApplyReceivedSettlement | 成立 |
| T07 host-first：本地对白/上车/驶离/TimeTube仍在运行 | host flag仅存授权；required且ready=false不进OpenClientPastVictoryPage。尚无settlementPending/finalized，不触发原NPC settled拒绝、TickSettlement Freeze或PauseRaw | 成立；需真实/独立执行确认完整原生序列仍推进 |
| T08 T07后本地true/true，尚在同步MoveNext栈 | prefix只标NativeVictoryReached并return false，不直接开页。Driver记录Completed之后Run的finally调用Finish，MoveNextDepth已经归零才协调开页 | 成立；不会在未记录Completed时Pause枚举器 |
| T09 host在本地TimeTube工厂启动之前到 | 普通胜利Outcome不启用active；原PastSceneCreditsPrefix仍只在active时抑制。Guide/Convict未被添加到Start/发现器，完整重放不因这一Outcome跳过credits | 成立 |
| T10 phase1 life先到，Guide/Convict有存活队友、尚未完成 | Lifecycle:1650–1652因required且未request且非RosterAllDead不设置pending。terminalPhase=1使Scoreboard:1425允许最终vitals ready报告；原NPC准入的!pending/!finalized仍成立 | 成立；life本身不等于host胜利授权 |
| T11 phase2 life先到，final/Outcome均未到 | 只存terminalPhase=2；不会直接pending/finalized/开胜利书，仍可报告ready。等待可靠最终表或Outcome | 成立 |
| T12 phase1里RosterAllDead=true | 原全灭例外仍可进pending；随后原全灭路径处理失败。该条件不是“正常存活剧情”的延迟范围，不应把真实全灭改成胜利 | 按原失败边界保留；需独立负控与T10分开 |
| T13 Running lease时reason2 final到，随后补正/同版重传 | final字段已存、ACK已回，ready未满足不Apply。finalSettlementPacket而非finalized承担版本比较；同版回ACK返回，新版替换数据/ACK后仍等本地终点 | 成立；不会因尚未finalized丢失版本规则 |
| T14 phase2/final先到，localReady后交接 | 原合法final缓存不重新构造，交接后Apply设置finalized，TickSettlement正常EnsureView；nativeOwner=true且settlementVisible=false，不再覆盖剧情/原生页 | 成立；视觉真正创建仍未执行 |
| T15 Completed但没NativeVictoryReached | Finish判completed=false，移除lease、记aborted、Restore；scene仍required而Ready=false，host已到也不会成功开页 | 成立；不把Driver.Completed单独当原版终点 |
| T16 Failed/Stalled/TimedOut/SourceDestroyed/Aborted，host已到或final已缓存 | 除Completed+endpoint之外全部走原失败Restore；不通过hostflag伪造Ready。scene required仍阻止自动成功 | 成立；失败后等待/处置不冒充胜利 |
| T17 本地普通true/true，不在两种MoveNext栈 | return false，无NativeVictoryReached、无胜利请求；pastSceneApplyingControl=true也不能代替专用开页授权 | 成立 |
| T18 已停导演的其它Past | required=false，host Outcome或合法reason2 final可立即交接。无须等待本地终点，这些场景不能套Guide/Convict等待 | 成立 |
| T19 BossRush首次Outcome丢失，phase1或phase2照常到 | 仍走ready/主机现有有限冻结流程；final可到并作为host授权，不能永久只等那一发Outcome | 成立；网络实收未验 |
| T20 final首次也丢失 | host finalized分支每0.35秒给未ACK者重发final并带Outcome；原表ACK策略保留。不能宣称SDK的Reliable策略使UDP自动可靠 | 成立；实丢包需另执行 |
| T21 final先到并ACK，Outcome全部丢失 | reason2 final本身已调用ReceiveHostVictoryOutcome，因此ACK停止其重发不丢授权；Guide/Convict仍只等本地，不要求重新到一份Outcome | 成立 |
| T22 结果开页前已经有DeathView，稍后又到旧DeathView帧 | OpenClient先清view及锁、恢复旧镜头，再Pause/开新书；后到frame因view=null被忽略，不可能再把旧镜头写到新书 | 成立 |
| T23 结果开页之后才到死亡terminal，企图建立DeathView | BeginBossDeathView因victorySettlementRequested拒建；后续无view可接收旧frame。BossChildren身体退役仍是既有显示逻辑，不是胜利授权 | 成立 |
| T24 localReady待host的Finished lease被ClearBossState退役 | 先Reset清hostflag、cached final、pending/finalized；ClearGuide/Convict见Finished后Restore并清引用，不再Tick/Abort完成的Driver；Convict anchor已在Finish销毁 | 成立 |
| T25 Running lease被ClearBossState | reset后原Abort/StopCoroutine/Finish恢复；已到host的旧授权被清，不能在下一关消费 | 成立 |
| T26 重复Outcome/final在已开页之后到 | 已request不再OpenClient；final缓存可继续合法补正，已finalized不重复apply。无额外lease计数/开书 | 成立 |

## 重点反驳结果

### A. host授权与本地剧情分离

新的专用开页标志只在 `OpenClientPastVictoryPage` 的调用区间设置，普通客户端原生调用始终被拒。host flag不是本地完成；场景识别覆盖lease创建前间隙。Finished与NativeVictoryReached留在现有lease，不新增全场视觉/FSM路径或长时间“演完”猜测。

原Guide/Convict的完整私有 HandleBossKilled 重放调用未被替换；`Run...`、原native coroutine yield及Unity-owned credits等待保留。当前产品没有为过关直接跳到书、修改剧情任务、让客户端执行主机持久进度写入或给所有角色授Cultist旗标。

### B. final先到不堵对白/汽车

缓存/ACK与本地展示激活已经拆开：reason2 final到时仅更新数据并取得host授权，ready没到不设置finalized。phase1生命状态对required场景延后pending，phase2生命状态也不会直接finalize。原 `CanUseLocalNpc` 的settled拒绝不需要新增宽松路径。

FinalStatsReady沿原本命中/vitals条件发送，不能据此宣称剧情完成。主机现有6秒closing/冻结期限没有被本地对白长度替代；表可先冻结但客机显示仍等真实localReady。

### C. 丢Outcome的UDP路径

产品未给UDP假定自动可靠：最终表仍沿原ACK重发，hostOutcomePackets另持有编码字节引用，因而host `ClearPastScene`清视觉缓存后不影响Scoreboard补发。客户final reason2又补host授权，所以收到表再ACK、不再收到Outcome不会永久卡住。

如果所有数据包永远丢失当然仍缺网络输入，本轮不把有限/反复丢包补成实收通过。需要独立执行证明指定latency/drop输入下的实际到达，不凭代码存在、同scope计数或Steam策略表宣布通过。

### D. DeathView退役与镜头

旧镜头恢复在新页Pause/打开之前完成，非之后；结果已request时也不能新建迟到DeathView。当前源码没有留下晚到DeathView继续写镜头的正常入口。主体资源退役与镜头生命周期分开；不将DeathView的超时/陈旧结束当localReady。

### E. 失败、Finished等待与清理

Completed没endpoint、任何非Completed退出都仍是失败，没有把host授权改造成“本地剧情通过”。正常Completed+endpoint待host保留lease，原锁不提前Restore。清理时先清终局pending/finalized再Restore Finished lease，避免Restore首句的旧settled早退造成泄锁。成功开页后正常移除lease，不让后续回退函数把玩家恢复到玩法。

源代码可证明上述控制流，不能代替真实枚举器finally/Unity StopCoroutine的执行检查。重复Finish依原Finished判断幂等；对真实关卡退役的验证应包含运行lease与finishedlease两种。

## Fixture检查和交给独立执行的输入

阅读旧 `tests/PastSceneOutcomeTests.cs`、`tests/SettlementCorrectionTests.cs`、`tests/PersonalBookHandoffTests.cs`、`tests/BossDeathViewTests.cs` 及Guide/Convict runner的限定部分；没有执行。

- 旧fixture已更新普通客户端拒开、普通Outcome授权开页、final-first普通胜利、同版/补正表、Pause与个人书交接检查。其字段/stub不证明Guide/Convict真实剧情。
- 上述旧Outcome/Correction fixture只声明EndingReplayLease和scene字段，未见构造Guide/Convict Running/Finished+endpoint时序输入；不能把这些旧用例声称为T01–T16已覆盖。
- Guide/Convict runner新增的是源码Contains检查（Completed+endpoint及TryComplete调用），不是运行local-first/host-first的真实协调。
- 个人书fixture的ClearBossDeathView为stub调用，验证调用次数不证明迟到DeathView接收/terminal不会复建。BossDeathView旧fixture检查一般释放和新镜头保护，尚不能替代结果书活跃时的T22/T23组合。

建议独立执行优先输入（沿原票范围，不追加全场验收）：

1. 两种scene各测无lease、Running lease、Completed+endpoint、Completed无endpoint、Failed/TimedOut/Destroyed；host-first/local-first/final-first分别走真实候选方法，不手工设胜利请求绕过交接。
2. phase1 life在有存活队友的对白/上车阶段先到：检查pending/finalized/paused均未提前激活，仍能发ready；另测真实全灭例外不误授胜利。
3. phase2生命状态先到、final延迟；合法reason2 final到后ACK已发但view/page仍等localReady；同版重传和新revision补正不提前开页。
4. Outcome指定drop、final成功；再测Outcome和第一份final都drop、后续final重发到达。记录实际授权来源、ACK与页交接，不把发送次数当接收证据。
5. 已建立DeathView → 真结果交接 → 迟到active/结束帧；以及真结果交接 → 迟到terminal → 尝试BeginDeathView。新书镜头不得被旧Restore覆写。
6. ClearBossState在Running和Finished等待两种lease时执行：旧hostflag/final缓存/phase清除、原锁恢复、引用退役；下一关/重启不能吃旧授权。
7. 已停导演Past和BossRush不等待不存在的本地true/true；非终局参数、restart Outcome、进度事件不授权胜利。

本轮不对上述执行输入记PASS/FAIL；具体负控运行与产物由独立执行代理完成。

## 交付口径

限定8src静态推演与旧fixture阅读已完成，没有确定阻断。保留运行、实际Harmony、真实剧情/接包/镜头缺证。没有编辑产品或测试、没有运行游戏或测试，没有部署、建票或PR，也没有Git提交。

本报告只用apply_patch写到用户指定TEMP产物位置。源码接受与执行验收分开；统计行数、同scope产物和方法调用计数不是实机证据。
