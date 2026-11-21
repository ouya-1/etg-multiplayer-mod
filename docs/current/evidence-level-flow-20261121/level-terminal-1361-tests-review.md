# #1361 新终局专项测试独立静核

日期：2026-11-22（Asia/Shanghai）。报告实际绝对路径：`C:\Users\admin\AppData\Local\Temp\level-terminal-1361-tests-review.md`。

## 1. 对象、职责与结论

- 主候选：`C:\Users\admin\AppData\Local\Temp\etgm-level-flow-audit-20261121`；实读 HEAD `10b6c4406e94f37ddd628acf113f987a1acfff75`。专项来源 `164e3108`。以下产品、测试行号均相对于该候选；原版行号相对于游戏主仓库的 `decompiled`。
- 新专项实际文件是 `tests/TerminalSettlementStubs.cs`、`tests/TerminalSettlementTests.cs`、`tests/test_terminal_settlement.ps1`。不重审整个 #1361 产品，不审 #1360，不动任何产品、测试、未提交证据、CodeGraph、票或 PR。
- 本人只读源码、生成源码和既有日志；没有运行 runner、PrepareOnly、编译、测试、游戏或 Harmony 安装。PowerShell 7，`login:false`。候选 CodeGraph 未初始化，未创建或更新索引，改用直接读取。已核候选 Git 根、HEAD、适用祖先规则；检查时 tracked diff 为空。
- **静态结论：final/ACK、终局协调、replay driver/scheduler 并非 setter/空方法伪装；专项确实绑定了相应原方法。但原生剧情、恢复依赖、真实清场与迟到 DeathView 尚不能由这一专项验收。没有从这些缺口推导出新的产品阻断。**
- r1 是 **INFRA_COMPILE_FAILED**，不是产品业务失败，更不是业务 PASS。用户已告知 Avicenna 修复 runner 的 const 抽取；本报告不等待修复或 Locke 的后续正控，不把未读到的结果补成通过。
- 写报告后复核时候选已前进到 `b577503adeed666bd60b40a0bb2545c701eb2b5b`（修 terminal source constant selection）。实读与 `10b6c440` 的差异只有 runner:157 的 const token 选择及布尔分组，改用 `Modifiers.ValueText -contains 'const'`；产品、stubs、用例、projection 和结果裁定没有改变。这里仅补记修复已落，未编译或宣称修复后执行通过；本报告业务边界仍适用。

## 2. 实际源方法与 projection/替身分界

| 路径 | 实际绑定与驱动 | 可以说明什么 | 不能说明什么 |
| --- | --- | --- | --- |
| 主机 true/true | runner:97 抽 `CoopVictoryPagePrefix`、`RequestVictorySettlement`、`OpenClientPastVictoryPage`；runner:184 读完整 `EtgMultiplayerTerminalCoordination.cs`；tests:590 给替身 `AmmonomiconController.OpenAmmonomicon` 安装该真实 prefix | 主机不依赖 `pastSceneActive` 发布、去重；普通书/死亡页不授权；客机本地 true/true 被拒 | 实际游戏方法的 Harmony 联装顺序、书已开时的原版拒开、真实 Pause/PersonalBook 交接、Unity 页消费者 |
| Guide/Convict endpoint | runner:216 从原版 `HandleBossKilled` 只取最后两条：yield credits 子协程与 true/true | 两个原版尾部 endpoint 进入真实 prefix；真实 driver 的 parent `MoveNext=false` 与 endpoint 标记共同门控 | 完整 Phantom 对话、FSM、走到车边/上车、驾驶、冻结、credits/shatter/thank-you、副协程、原生进度写入 |
| replay 管理 | runner:118/122 抽真实 Advance/Run/Observe/Tick/Finish/Restore/Clear；runner:291/292 编入完整真实 Driver/Scheduler | 真实 wrapper yield 与 finally、监测不主动消费等待、Completed/失败状态门控、等待 lease 保留 | 实际 StartGuide/StartConvict 的反射入口与 Controller 寿命绑定；Unity 对 child 的调度/停止；真实时钟阈值 |
| Outcome | 真 `PublishPastScene`、`HandlePastScene`，完整 `PastSceneWire` codec/assembler；runner:173 的 Apply 只投影原方法前两条 Outcome 分支 | 合法 Outcome 不把 Guide/Convict `pastSceneActive` 置真，且进入真实协调 | 其余 frame 的 visual/control 应用、PastScene 全生命周期和普通 director 真正被停 |
| final | 真 `BeginSettlement` → `TickSettlement` deadline → `FreezeSettlement` → `BuildSettlementPacket` → 真 `HandleSettlement`、`ReadRunStatsRecord`、`SettlementChecksum`、`ApplyReceivedSettlement` | 主机生成真实 final，校验/缓存/授权、延迟展示、非法字段拒收、真实统计与 view cache 数据更新 | 真 vitals/inventory 获取、真实网络 envelope/来源网关、完整结算 UI 绘制 |
| ACK | 真 `SendSettlementAck`、`BuildPacket`、`WritePacketHeader`、`HandleSettlementAck`；tests:361/480 检坐标及错坐标拒绝 | revision/checksum/id/branch/cut 编解码、重复/补正 ACK、主机认账 | 实际端到端发送/收到 ACK、包来源与槽位网关、ACK 后停止重发的时序 |
| packet gate | runner:175 从真实 `IsCompletePacket` 取首条语句和 Settlement/CoopLife/SettlementAck 三个 switch section | 对这三个 opcode 保留真实形状/协议检查 | 不等于完整网关/dispatcher；FinalStatsReady case 未编入这个投影 |
| CanUseLocalNpc | runner:116 抽完整 `src/EtgMultiplayerNpcInteraction.cs:76` | 在固定健康、已加载、非恢复的 fixture 下，早到 Outcome/final/life 没通过新增 pending/finalized 位阻 NPC 谓词 | 真恢复/checkpoint 依赖、NPC prefix/FSM 真实安装与运行、角色仍能完成互动 |
| BossRush/其他 native 条件 | runner:226 抽两种龙 BOSSRUSH 条件和 Open；runner:237 投影 Paradox relay 在 Super 终点之前的分支；runner:244 投影 Ark `!flag` 判断 | 这些已抽取条件调用真通用 prefix 后是否授权 | 真死亡演出何时到达 endpoint；Paradox 原重启 prefab/options/等待；普通 Infinilich 余下 tail；所有原生终局生产者完整覆盖 |
| DeathView | 真 `ClearBossDeathView`、`SetBossDeathViewLocked`，完整 wire/stream/lifetime；测试直接配置 saved/applied 状态 | 旧视图释放先于 Pause/open，以及一组真实 stream/lifetime 条件 | 真 Begin/Handle/Tick 的迟到事件、重新获取镜头、实际原生演出完整性 |
| delivery | 真 `TickSettlement` 重发与真实 transport policy 查表；SendRun/World/Broadcast 替身只是收集字节数组（stubs:315） | 重发分支存在；有效 reason2 final 可在不调用 Outcome 接收器时授权 | 真实 UDP 丢包/延迟/重排、Steam reliable 路由与 ACK 往返；不证明协议真送达 |

原版依据：`GuidePastController.cs:268` 的完整 ending 包含相机等待、Phantom 对话（:299/:303）、移动、冻结，最后 :327/:328 才 yield credits/open；`ConvictPastController.cs:330` 包含 GoToCarPanel、上车循环（:365）、NoInput（:406/:424）、驾车/隐藏（:437），最后 :475/:476 yield/open。`TimeTubeCreditsController.cs:92` 的真实 routine 从 :94 起设置 credits/UI/input，:313 还有 thank-you shatter 循环，:329 才结束 TimeTubing。专项 `TimeTubeCreditsController` 替身仅 yield null（stubs:153），并未执行这些剧情。

生成文件亦如此：r1 `TerminalSettlementNative.cs:2`/`:6` 分别只有 GuideTail/ConvictTail 两条末端语句；不能把名称中的“native”或“real Completed”解读为运行完整原生剧情。

## 3. 用户重点边界：确定的专项缺口，不是新产品失败

### T1. NPC 谓词原方法是真的，但动态依赖被固定替代

链：tests:218、:359、:433、:439 → 真 `CanUseLocalNpc`（src/NpcInteraction:76）→ 其最后两个依赖被 stubs:204 改成默认 false 的 bool。真实 `ClientRecoveryBlocked` 是 `src/EtgMultiplayerReconnect.cs:171` 的属性，依赖 recoveryRuntimeEnabled、IsClient、sessionStarted、recoveryRequired/hostResume/gunSoul/mySlot/sinceLastRx；真实 `CheckpointLocalBlocked` 是 `src/EtgMultiplayerCheckpointTransfer.cs:73` 的属性，依赖 barrier/continuation/resume。`LocalVitalsReady` 同样被 stubs:294 固定返回 true，`ApplyLocalCoopRevival`、`ApplyHeroSacrificePause` 被 stubs:306/307 置空。

**确定边界：**早到结算事实不抬高 pending/finalized 的局部回归可测；恢复、checkpoint、倒地/复活期间还能否对话不能据此勾选。固定 bool 是可声明的 fixture 边界，不构成偷偷替换整个 NPC 谓词。最小后续：若要验上述依赖，另用真实属性及对应状态输入；至少不要把这些 predicate 检查写成“完整 NPC 剧情通过”。无需为补证修改产品或移植全场 FSM。

### T2. Parent completion 与 native endpoint 双条件有测；异常 Finish/Restore 覆盖不足

链：tests:249 让真实 EmptyRoutine 返回 false，但 :252 **手置 lease.Finished=true** 后只读 Ready getter；tests:256 同样构造 EndpointThenYield，:259 手置 Finished，而真 driver 仍 Running。后者可以击中丢 Driver.Completed 条件的负控；前者可以击中丢 NativeVictoryReached 条件的负控。

真 `BossNativePresentationScheduler.cs:32` 调 routine.MoveNext，`Driver.cs:142` 才记 Completed；真 `FinishGuideEndingReplay`（:388）、`FinishConvictEndingReplay`（:405）在 Completed 但无 endpoint 时应走 aborted/Restore。**当前无 endpoint 用例没有调用这一 Finish 路径。** tests:295 的各失败 exit 最终只断言 exit/!Ready/未开页（:312），未断言 lease 退役、aborted 增加或输入/相机恢复。

最小后续：已有 EmptyRoutine case 在真实 Finish 后断言 lease=null、未授权开页及已恢复其拥有状态；已有 failure case 检查同类恢复。现有 getter 负控继续保留，不能用它替代 Finish 行为证据。

此外 tests:167 的 Advance 无条件将 `UnityResumed=true`；stubs:50 的 child.Complete 只是布尔标记，真实 scheduler 读取的是 resumed predicate，而非该 Completed 字段。tests:290 给 owner.MoveNext 的恢复机会也是测试主动输入。此设计能测“不由监测推进 parent”，但 **child 真完成的时机来自 fixture，不是 Unity 实证**。180/900 秒产品预算（Guide:311、Convict:261）被 tests:208 等替换为 2/100 秒；只能判同机制，不能判真实剧情耗时足够。

### T3. 清场用例顺序与产品相反，且没有 final/授权待交接状态

链：tests:315 local-first tail 完成 → :319/:320 先 ClearGuide/Convict → :321 最后 ResetTerminalCoordination。真实 `src/EtgMultiplayerBosses.cs:2096` 的 `ClearBossState` 在 :2098 **先 Reset**，再 :2104/:2105 清 replay；`RestoreGuideEnding` :411、`RestoreConvictEnding` :437 对 pending/finalized 早退。

该 fixture 没有收到 host Outcome、phase 或缓存 final，pending/finalized 都是假设默认 false；因此不能发现“省掉 Reset/换顺序导致 Restore 被旧结算挡住”。当前断言的 hostVictoryReceived=false 也是 fixture 原有值，并未证明它由 Reset 复位。

最小后续分两条：未完成 lease 收真实 reason2 final，按实际 ClearBossState 顺序清理并核缓存/phase/授权复位；local-first Finished waiter 收真实死亡结算事实进入 pending/finalized，再按实际顺序核旧锁恢复。后者不把 reason2 授权后已立即交接、退役的 lease 假设为仍在等待。重启/新关卡不复用旧 final；无需扩大成全场视觉测试。**本报告只判该场景专项缺证；没有说产品顺序错误。**

### T4. “迟到 DeathView 不能盖新书”没有经过迟到生产/接收/应用路径

chain：tests:511 配已有锁 → 真 Outcome → :524 重调 ClearBossDeathView；tests:528 在开页前给真实 stream.Accept Active/Ended 帧，:552 开页后检查已释放；tests:558 的 expiredView 是未挂到 plugin 的局部 stream。

真迟到链包括 `BeginBossDeathView`（src/BossDeathView:22，其 :24 拒 victorySettlementRequested）、`HandleBossDeathView`（:76，其 :78 拒 null stream）、`TickBossDeathView` 应用/回收。runner:127 **未抽这三个方法**。当前只证既有资源释放、重复 Clear 不再修改状态，以及 timeout 本身不授权；没有向已开新书的 plugin 投递迟到事件/帧再 tick。

最小后续：若票面要验迟到不抢镜头，增一条真 Begin/Handle/Tick 后 book/pause/camera 不变的局部序列即可。不需要移植全部原生死亡演出。真实产品 guard 已在此前产品静核中单独读过，本轮不将 guard 源码存在当执行通过。

### T5. FinalStatsReady、补正与重发的执行范围需降准描述

- final/ACK 确实真方法，不是“手置 finalized”假替。tests:348 的 final 来自真 Begin/deadline Freeze；tests:476/480/487 调真 host HandleSettlementAck 认账。
- phase1 case tests:423 → :433 只核客户端发出 `MsgFinalStatsReady`；抽入的真 `HandleFinalStatsReady` 没有被专项调用，不能声称完成 host 接受该 ready 与 vitals gate。FinalHost:335 的 7 秒输入走 deadline freeze，而不是通过真实最终状态确认提前稳定冻结。
- tests:369/388 的补正 packet 是克隆已有真 final，手改 revision/damage 后用真 checksum 重算；测到的是真接收、ACK 与 view invalidation。没有触发真实主机 `MaybePublishSettlementCorrection`/`RepublishSettlement` 的 causal-backlog 清空后再冻结条件。抽入方法不等于该分支执行过。
- tests:565 用清空收集列表表示丢首个 Outcome，真 tick 确有重发；:579 完全不调用 Outcome 接收而送有效 reason2 final，是有效的“Outcome 全失仍由 final 授权”机制用例。没有真实 latency/UDP/Steam 或 host 收 ACK 后停止重发的往返证据。
- packet shape 投影保留真三个 case，最终 handler 调用是测试直接调用；不能等同完整 `IsCompletePacket`/网关/来源校验路径。恶意短包只测 shape，不直接越过边界交给内部 handler，符合现有边界设计，不要求内部重复校验。

### T6. 原生生产者覆盖是条件投影，不能当“真实触发全部到终点”

- BossRush 两种龙原版 Open 在漫长 OnDeathExplosionsCR 后部；投影仅保 BOSSRUSH 条件及 Open，删去了死亡动画、桥、清 input、相机/暂停复原和原例程等待。其条件正反能检查统一 prefix 接入，不能证明本地/主机演出真实完结时机。
- Infinilich 投影保留 Eevee + 未解锁 Gunslinger 的 relay 优先级，但 `GetFlag` 在 stubs:149 固定 false，因此不覆盖“Eevee 已解锁、不接力”；原重启 prefab/options 与 :243/:245 等待未保留。普通非 Super 的后续 credits/终局未投影。
- runner:248/:255 对中间 Lich/Megalich 仅搜索指定方法中的直接 terminal 调用；:264 检首具双 Lich 选择 HandlePostDeathCR。这是 source-only contract，不是调用图/传递副作用分析，更不是中间阶段的实机演出或双 Lich 终点执行。
- 上述限制在 runner:92 的 boundary 已主动披露，报告/票面沿用该边界即可；不能把 projection checks 数或 nativeSourceOnlyContracts 数当原生生产者全覆盖。

## 4. 负控 precise failure 静态核对

runner:29 的 control 表、:135/:185 的一次性精确 mutation 和 :311 的结果裁定一一对应如下。以下全部是 **静态对应关系**，不是负控运行结果。

| NegativeControl | suite | 要求唯一业务失败（完整字符串） | 静态对应触发 |
| --- | --- | --- | --- |
| visual-gates-authority | authority | FAIL host true/true ignores visual active=False | 首个 host visual=false 的 native call |
| duplicate-outcome | authority | FAIL host true/true publishes one Outcome | 重复 host true/true 的 sequence/control 去重 |
| legacy-client-admission | authority | FAIL client local victory denied during unrelated control | 客机 unrelated pastSceneApplyingControl 不能授权 |
| skip-local-ready | replay | FAIL Guide host before lease waits by floor | 首个 Guide 尚未建 lease 的 Outcome |
| ignore-native-endpoint | replay | FAIL Guide Completed without native endpoint is not Ready | 真 EmptyRoutine.Completed + 手置 Finished 的 getter |
| ignore-driver-completed | replay | FAIL Guide endpoint before MoveNext false is not Ready | EndpointThenYield.Running + 手置 Finished 的 getter |
| finish-restores-waiter | replay | FAIL Guide local-first retains original input locks | Guide local-first 完成待 host 时提前 Restore |
| final-displays-early | final | FAIL Guide final-only caches and ACKs without display | final 到后本地尚未建 lease、提前 Apply |
| final-loses-authority | final | FAIL Guide final-only caches and ACKs without display | final 到却不置 hostVictoryReceived |
| duplicate-loses-ack | final | FAIL duplicate final ACKs while waiting | 真重复 final 的 ACK 次数 |
| correction-loses-ack | final | FAIL correction final ACKs while waiting | 真接收补正的 ACK 次数 |
| death-view-after-pause | delivery | FAIL BossRush returns death view before Pause | Pause 替身记录锁是否仍在 |
| skip-outcome-resend | delivery | FAIL dropped first Outcome is retransmitted by real settlement tick | 清列表后真 tick 是否调用 World send |

实际裁定规则：

1. 源类型/成员、投影结构或 mutation 目标缺失/歧义会 throw；不会转换成业务通过。
2. runner:299 保存 compileExit；:301 非零立即 `INFRA_COMPILE_FAILED` 并 throw，**不会运行测试或进入 negative PASS 分支**。
3. tests:13 的失败输出 `FAIL <name>` 并 throw；Main:600 非具名业务异常返回 2，业务 FAIL 才返回 1。
4. 无 mutation 要求 testExit=0 且没有 FAIL 行（runner:307），标 `PASS_OFFLINE_ONLY`。
5. mutation 必须 testExit=1、恰好一条 FAIL，并用 case-sensitive 完整字符串等于 expectedFailure（runner:311）；否则 `UNEXPECTED_NEGATIVE_RESULT`。匹配者仅标 `EXPECTED_BUSINESS_REJECTION`。
6. finally 总写 result.json；`PREPARED_NOT_RUN` 与 compile/runtime/interface 错误不能当正控通过。负控 fail-fast 只证明对应首个具名断言被击中，不证明该 mutation 下后续所有路径都执行。

**本轮未发现把 compile error 算成 PASS 的判定路径；没有实读任何新负控成功日志，因此不报告 13 个负控通过。**

## 5. 实读日志与生成物，不等后续执行

已读目录：`C:\Users\admin\AppData\Local\Temp\etgm1361-terminal-r1`。

- `result.json`：suite=all、negativeControl=none、status=INFRA_COMPILE_FAILED、compileExit=1、testExit=null、nativeUnityExecution=false、window=NOT_USED。
- `compile.log`：例如生成 `TerminalSettlementProduct.cs:332` 缺 SettlementProtocolOffset，:337 缺 SettlementChecksumOffset，:2233 缺 MsgSettlement；另有 Stats* 等 const 未抽。生成方法确实引用了这些真实布局常量，但原 runner const 抽取段 :154 未将必需声明带入。用户已明确由测试 worker 修 runner，**不是产品缺少这些 const**；产品原声明在 Scoreboard:13/:44 等及 Combat:24/:40 等实存。
- `runner.log`：在 runner:301 抛出 “Compilation error is not a business negative control.”；与 result.json 一致。
- 有 `TerminalSettlementProduct.cs`、`TerminalSettlementNative.cs` 可读，**没有 test.log/测试执行结果**。静核读取这些生成源，不等同跑过其逻辑。
- 未复用旧 book/settlement/full fixtures 的绿灯，也未把 #1360 的旧静态失败改写为 PASS。没有读取或宣称尚未产生/尚未核实的 Locke 后续结果。

## 6. 收口口径

本报告完成的是 **新专项的源方法绑定、projection/替身边界、负控裁定以及现有 r1 INFRA 日志的独立静核**。产品不新增阻断；runner 的首次 const 抽取 INFRA 按用户安排交 Avicenna，不要求改产品迎合测试。

待执行代理给正控/13 项 precise 负控的真实结果；若要勾选恢复/checkpoint、异常 Finish 恢复、缓存 final 下真实 ClearBossState、开书后迟到 DeathView 等子项，当前专项仍缺上述局部序列证据。完整 Guide/Convict 原生剧情、BossRush 演出真终点、网络/Unity/Harmony 联装与实机均未验，不把抽入方法数、断言数、同 scope 产物或行政合入当功能完成。

未使用 WINDOW；无配对采样，没有 N/T 或实机帧序结论。

## 7. cc2921eb / 492a7b7b 三项增量独核补充

2026-11-22。仅核 T2/T3/T4 的新用例、抽取链接、生成源与执行代理已有日志；前文是旧专项的历史静核，不回写其结论。本次主候选 HEAD 实核为 `cc2921eba31c8c41b94f1e39e574fcfd1d8f1371`，集成用户指定测试 revision `492a7b7b`。该增量只改三个 TerminalSettlement 测试文件，`src` 与上一测试候选无差异。候选已有他人修改 `docs/current/level-flow-review-20261121.md`，未触碰。

### 新增证据覆盖

| 增量 | 原方法与新增执行链 | 独核结论及边界 |
| --- | --- | --- |
| T2：真实 Finish | `tests/TerminalSettlementTests.cs:354` 安装 EmptyRoutine；:357 经真实 Advance/Driver 得 Completed；:359 调 :180 的 Finish 分派，进入真实 Guide:388 或 Convict:405；:361 核 lease 退役、aborted=1、两条原锁清除、未 Ready/未开书。:309 的 FailedReplayFinishes 同样对 Stalled/TimedOut/SourceDestroyed/Failed/Aborted 调真 Finish 并核退役、锁恢复及 Convict anchor 清空 | **已补到真实 Finish 行为，而非手置 Finished 后只读 getter。** 证明这些 fixture 状态下的完成无 endpoint/失败清理；不声称完整原生剧情或所有视觉恢复分支运行。 |
| T3：Reset → Clear 与缓存状态 | runner:185 从真实 `ClearBossState` 的顶层调用语句筛取五个相关调用，保留源顺序；r3 生成源:2381 实为 ResetTerminalCoordination → ClearPastScene → ClearBossDeathView → ClearGuideReplays → ClearConvictReplays。tests:370 的 Running lease 收真 host 生成的 victory life/final，核 cached final、phase=2、hostVictoryReceived=true，再清理核 final/phase/授权归零、Driver.Aborted、锁恢复、不开旧结果。:393 的 Finished waiter 收真 death final，核 finalized 后先 Reset 再 Clear，完成驱动保持 Completed 且 Restore 可清锁 | **已补到真 Reset/Guide/Convict Clear 与旧结算状态交互。** cached final、phase 和 hostVictoryReceived 确实先变成非默认状态再核复位。五调用来自原方法的有序 projection，不是执行完整 ClearBossState；ClearPastScene 仍是原先已声明的替身，无关 Boss cleanup 未执行。clientVictoryPageOpening/hostVictoryOutcomePackets 在此 client fixture 原本为空，不把这两个默认值断言夸大为非空主机重发缓存的清理证据。 |
| T4：迟到 Begin/Handle/Tick | runner:128 新抽真实 BeginBossDeathView、HandleBossDeathView、TickBossDeathView；r3 生成源:2267/:2290/:2298 对应真实产品:22/:76/:103。tests:433 首先经三方法获取有效旧视图/镜头/锁；:439 真 Outcome 清旧视图、Pause/open；:444 再调真实 Begin 被胜利请求拒绝；:447 更新帧序号后经真实 Handle/Tick，:450 核 stream/camera 不重建、位置/zoom 不变、不重锁、暂停次数及开书次数不变 | **已补到开书后迟到调用链，不再只有重复 Clear 或孤立 stream.Accept。** 真实入口/接收/tick 运行在 actor、room、camera、UI 等可观察替身上；证明本用例不重获镜头/输入所有权，不等于 Unity 场景几何、完整死亡演出或原生书像素。 |

### 已实读执行记录

目录：`C:\Users\admin\AppData\Local\Temp\etgm1361-terminal-r3`。本人没有启动任何测试、编译或游戏。

- `result.json` 为 `PASS_OFFLINE_ONLY`，suite=all，negativeControl=none，compileExit=0，testExit=0；sourceDirectory 指向本次主候选 `src`，cleanupProjection 与上述五调用顺序一致，nativeUnityExecution=false，window=NOT_USED。
- `test.log:201`、:227 是 Guide/Convict 的 EmptyRoutine actual Finish 具名 PASS；各五种失败 Finish 退役/锁恢复也有具名 PASS。
- `test.log:217`/:243 核 non-default cached final/phase/host authorization；:218/:244 核 Reset 清除；:219/:245 核 Running lease 回收；:224/:250 核 Finished waiter 在旧 death final 后的 Reset-before-Clear 恢复。
- `test.log:252`、:254、:255 分别是实际 Begin/Handle/Tick 预先获取、胜利后 late Begin 拒绝、late Handle/Tick 不覆盖结果的具名 PASS；末行 :256 为 `checks=255 failures=0 native=false window=NOT_USED`。数字仅是执行摘要，接受范围由上述具体链限定。
- 新增 `reset-retains-final` 负控静态定位在 runner:208，精确删除真实 Reset 内 `finalSettlementPacket=null`，预期唯一失败为 `FAIL Guide reset clears cached final and terminal authorization`。runner:316 仍将编译错误记 INFRA；:326 仍要求 testExit=1 且唯一完整具名 FAIL。读取时未发现该新增负控输出，不宣称它已运行通过，也不把未读到的负控作为新增产品阻断。原 13 项执行不在本次重新审查范围。

### 本次收口

**三增量的真实方法链接成立，且 r3 已提供上述离线局部序列具名通过证据；未发现确证测试缺陷或新的产品阻断。** T2/T3/T4 不再沿用“尚无这些局部用例”的描述；其新增证据不回填到旧 revision，也不升级为完整 ClearBossState、完整原生剧情、真实网络或 Unity 实机通过。未扩大审查范围、未新增无限附加条件；未修改产品/测试，未使用 WINDOW。

### 后续补读：新增 reset 负控

已只读 `C:\Users\admin\AppData\Local\Temp\etgm1361-terminal-reset-r1` 的 result.json、test.log 及生成源。result 为 suite=review、negativeControl=reset-retains-final、compileExit=0、testExit=1、`EXPECTED_BUSINESS_REJECTION`；test.log 恰有一条完整、大小写精确匹配的 `FAIL Guide reset clears cached final and terminal authorization`。生成源:2469 确实仅把 Reset 中清空 finalSettlementPacket 的语句替换成空语句。该证据确认新增 cached-final 断言会拒绝此业务 mutation，不是编译失败冒充命中；属于后续新增离线负控证据，不回改旧 revision/旧结论，不证明完整原生清场或实机。
