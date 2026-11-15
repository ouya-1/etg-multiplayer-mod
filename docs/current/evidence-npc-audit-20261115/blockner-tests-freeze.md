# Blockner 专测冻结说明

链电并行接续：PR合并请求返回405后回读确认未合入，main已新增PR1125至50f973a8。正常merge为d5e01eaa，产品冲突仅版本两常量保309，链电源码/安装随main保留，CJ15/HCP14不变。该新组合独立511源、18引用、63PNG编译0错103警告，compiler/outer0，输出`%TEMP%/issue4-candidate-build-72fed7439b3c432cb1cab20089557bf6`，scratchDELETED，保DLL/最小结果；没有重跑148/16。

最终接续：主代理正常合main65a28ca7，产品组合c82e9b94保留Steam1119的实际UDP/F9准入，产品源码只有该并行增量，三个摘要冲突保两边最新事实。对c82e9b94另独立完整编译510源、18引用、63PNG，0错103警告、compiler/outer0；输出`%TEMP%/issue4-candidate-build-a5e290fefec04ea8b5463cad3bf29076`，scratchDELETED，无原生执行。旧25dd1ff1构建仍独立归档，不把它充当该新组合结果；本次未重复148项或十六负控。兼容309/CJ15/HCP14保持。

2026-11-15冻结，2026-11-16记录整票接受及主线组合。测试作者工作树 `etgm-npc-blockner-20261115`，分支 `fix/npc-blockner-20261115`，原产品基线 `57676130`；受检产品`8ecd2925`，受检测试`e1f1868f`，证据`da662a6c`，Popper已整票限定接受，无剩余静核阻断。五项返修与旧缺陷记录保留，旧夹具`06ba6a5e`门外直调retry模型缺口没有伪称执行绿。关联#1106/WIP PR1107，当前进度：已勾0/3（本轮+0），不等同实机验收。本轮正常merge `origin/main=52b4cb98`，兼容设309/0.309.0、CJ15/HCP14不变；已验Blockner行为和三测试/runner未改，未重跑148/16，`25dd1ff1`组合独立510源整编已完成，后续最新main同步及合并窄核交主代理，详见[组合说明](blockner-design.md)。

## 入口

以下保留已经结束的原独立执行命令，PowerShell 7无profile；不作为要求重跑，最终组合仅另做完整编译和合并窄核：

```powershell
pwsh -NoProfile -File .\tests\test_npc_blockner.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-blockner-20261115' `
  -SourceRevision 8ecd2925 -Case All -IncludeMutations
```

默认 `All` 包含十个场景。加 `-IncludeMutations` 在同次正例之后执行十六个负控，每个只运行其定向场景；不需先跑All再重复一轮All加负控。局部复核可指定 `-Case boss-assembly-entry`、`-Case conversation-readiness-timeout`、`-Case remote-first-speech`或其它具名case；负控要求 `All`。runner 编译隔离输出到新的 `TEMP\etgm-npc-blockner-run-*`，记录compile/test退出、原始警告/错误、checks/failures/errors及负控检出；校验本次输出的绝对路径、重解析祖先、所有者、活跃消费者后仅清本次scratch，保留日志与 `result.json`。不写游戏资源或正式插件，不计算hash。

## 独立执行证据

执行者使用产品`SourceRevision=8ecd2925ecfd06b02e9f51dbd36aba6f940ebe8e`和测试树`sourceHead=e1f1868fe78998e97c590f5d9f4b2c9886bb5fe0`，输出目录为`C:\Users\admin\AppData\Local\Temp\etgm-npc-blockner-run-d131e1ed1d2b41009ec09dba06c8e859`。`result.json`报告`status=PASS`、`cleanup=SCRATCH_REMOVED_LOGS_RETAINED`；执行者回传runner outer exit 0，含义是正例通过且全部负控被检出的契约成立。目录只读核查保留各compile/test日志与结果，scratch已清理；作者没有重跑或删除结果。

正例：10 cases、148 checks、0 failures、0 errors；compile exit 0、test exit 0、compiler errors 0、warnings 40。十个case均在`candidate.log`出现且总计148/0，`candidate.err.log`与`candidate-compile.err.log`为空。

16项负控各运行1个case，均compile exit 0、test exit 1、compiler errors 0、errors 0；`result.json`逐项`rejected=true`，对应日志均含指定FAIL断言。日志摘要、FAIL行数及警告数经只读核对一致，各`.err.log`为空。负控failure保留为预期变异的行为失败，不把test exit 1写成0。

| 负控 | checks | failures | compiler warnings |
| --- | ---: | ---: | ---: |
| skip-host-start | 1 | 1 | 40 |
| drop-room-clear | 15 | 5 | 40 |
| lose-terminal-position | 15 | 1 | 40 |
| lose-inactive-reset | 9 | 2 | 40 |
| restart-on-enable | 4 | 2 | 40 |
| drop-late-reward | 8 | 2 | 42 |
| reapply-success | 15 | 3 | 40 |
| accept-old-state | 10 | 1 | 40 |
| ignore-run-original | 48 | 18 | 40 |
| restore-input-gated-npc-tick | 5 | 2 | 40 |
| drop-room-reset-subscription | 9 | 2 | 40 |
| restore-blockner-assembly-gate | 3 | 1 | 40 |
| drop-locked-blockner-retry | 5 | 1 | 40 |
| retry-other-kinds-while-locked | 19 | 1 | 40 |
| send-other-kinds-while-locked | 19 | 1 | 40 |
| allow-remote-first-speech | 5 | 3 | 40 |

该结果仅证明离线夹具在指定产品/测试revision下的正例和变异契约；不证明真实Unity、Steam/UDP、PlayMaker运行、实机战斗或Popper独立接受。未使用WINDOW。输出目录由执行者保留作为最小日志证据，后续清理不计入本提交。

独立完整产品编译另记：安装主仓`tools/build_review_candidate.ps1`读取本树`src`，`result.json`记`baseline.sourceHead=e1f1868f`，与产品`8ecd2925`之间无src差异。此次实际输入503源、18引用、63 PNG，compiler exit 0、0 errors、102 warnings；执行者回传outer exit 0。结果为`C:\Users\admin\AppData\Local\Temp\issue4-candidate-build-77ea79a53f6f46e8bc34ee9edeac6062`，`stage=compiled`、`ok=true`、`failure=null`；scratch cleanup `DELETED`、无residual，目录保候选DLL及`result.json`，未部署。此为返修后产品的独立完整编译，区别于旧`5ebdd661`首构建`issue4-candidate-build-69007878991d480a8d4f0abfcbd7bdaf`；两次结果各归其输入，不代后续main组合或运行验收。

主线组合独立完整编译（2026-11-16）另记：同一现役builder读取本树`src`，结果的`baseline.sourceHead=25dd1ff12486542bd080e1e5054f87b0562e4d8e`，对应产品合并`341d2717`（纳入main `52b4cb98`）加文档更新。实际输入510源、18引用、63 PNG，compiler exit 0、0 errors、103 warnings；执行者回传outer exit 0。输出为`C:\Users\admin\AppData\Local\Temp\issue4-candidate-build-d8b325eb12c54bac95deb4f8e3b3ddbe`；作者只读核实`stage=compiled`、`ok=true`、`failure=null`，scratch cleanup `DELETED`、residual为空，目录保候选DLL与`result.json`。本次仅补文档，不重跑/编译、不清理该目录、不部署；旧503与新510分开记录。用户随后通知main已到`8f2b8839`，后续正常merge和组合检查由主代理处理，本次结果不冒充该更新后的构建或Popper合并窄核结论。

十个具名case为：`client-start-remote-host`、`conversation-skip-both-hooks`、`conversation-readiness-timeout`、`boss-assembly-entry`、`remote-first-speech`、`boss-first-last-knight`、`host-start-late-client`、`inactive-reset-stale`、`timeout-duplicates`、`admission-boundaries`。覆盖主机异房请求开战、两组prefix、真实输入锁下丢首包重试/超时/快照推进、真实集结入口、异房问候保已有会话、Boss先死和房间休眠期间最后骑士清场、HostileObject主客双方销毁后成功、主机自选/Boss最后死/晚到NPC绑定、普通停启及原生reset重开、超时和两客机重复确认、换层丢弃与不同NPC旁路。0/65535是codec范围检查，敌人定义复制与ID登记仍是模型；不声称完整Mod.OnEnemyEnable/网络实体通道实测。

## P2 判据

夹具用真实 HarmonyX 安装 `InstallNpcBlocknerHooks` 与 `InstallNpcConversationLockHooks` 两组 hook，读取实际 `BeginConversation` 的两个 prefix，并提取原生 `TalkingPlayer`、`HasPlayerLocked` 属性和 `OverridableBool`。Blockner 的 `Priority.First` prefix 在客机驱动路径返回 false 后，`NpcConversationBeginPrefix` 收到 `__runOriginal=false`，应在 `__state=null` 后立即返回；测试在 `Teleport to Center` 的真实一秒 `Delay` 中多次检查：`TalkingPlayer`/`TalkPartner`/`IsTalking` 无关联、lease 字典为空、原生 input/UI/camera/minimap 均无变化。同房和异房主机都覆盖，且真实 Spawn/BecomeHostile 仍只由主机完成。主机自选路径必须保留原生关联、约束输入/UI lease，并在 `EndConversation` 后释放。

P2负控去掉__runOriginal早退，要求同一远端Delay观察到关联或lease失败，不以“永久锁定”为判据。原两项P1负控恢复输入门阻挡或删除reset订阅；原八项覆盖主机动作、清房、终点姿态、休眠reset、RestartOnEnable、迟到奖励、成功重复包和旧序列。本次再加五项：恢复Blockner集结门、去掉锁内重试、放开在途请求kind过滤、放开pacer kind过滤、允许异房First Speech。总十六项都以对应行为断言失败检出，不以编译/异常当红。不重跑其它套件；建议组合候选加真变异，不将完整旧All当成逐缺陷定向红。单项旧行为可用`-SourceRevision 06ba6a5e -Case boss-assembly-entry`或`-Case conversation-readiness-timeout`；`57676130`缺新partial属基础设施阻断，不能算行为红。

## P1真实入口判据

`EnvironmentSceneReady`、`NativeFloorReady`、`NativePlayerInputReady`、`FloorAlreadyStandsHere`、`IsHostOrClientLoading`和`ReadinessPolicy`全部提取真实源码，连原生`CurrentInputState` getter和真实OverridableBool一起执行。只用等价场景名比较代替更广泛的BossRush/原生索引目的地匹配；对话锁自身没有假就绪返回。Step不再直接调retry：锁内首包故意不交给主机，经真实TickEnvironment前段→TickNpcBlockner→kind17重试取得同transaction重发包，再交主机真实账本。门后保原队列、snapshot节拍与client retry调用；其它kind由真实dispatcher形成在途/排队，锁内不被推进，解锁后才由原门后入口继续。超时与快照也走同一入口。生成窗口、原生生成、加载、描述符缺失/不符及玩家房间不属当前地牢均阻止具名推进。

`GetComponentsInRoom<T>`直接提取原生方法；Unity FindObjectsOfType替身只返回active对象。原Reset方法确实不给inactive NPC发送事件，测试检查该空查询、原生拒绝重置不置PendingReset、OnDarkSoulsReset在实际重置时置pending而不激活NPC、激活后Retry、active广播只推进一次及清层解除订阅。现GunSoulRoomTranspiler静态核对保留OnDarkSoulsReset调用；此专测未安装其完整网络计划/物件重放链，不把它列作运行通过。

## 夹具边界

`boss-assembly-entry`从房外调用原生PlayerEnter，实际安装原InstallBossAssemblyHooks中的该条Harmony patch，执行真实GetBossAssembly/Holding/DoorPrefix相关成员。初态BoolTest→Wait for Player to Enter→本房First Speech→三次确认，不先把玩家摆进房绕过集结。房名改为其它BOSS时仍拒入并建门。OnEntered中的本机房间/位置更新、exit/door几何为模型，非真实物理走入；它只能在真实prefix放行后发生。没有执行集结boarding/intro后段或门动画，没有假清输入锁。

`remote-first-speech`先经真实Begin给另一NPC建立会话，再执行原InvokeRemoteRoomEntered中的NativeRoomEntered.Invoke语句、原OnEntered.Entered事件块、原Start的Entered订阅、完整PlayerEnteredRoom和两个BoolTest，进入资产绑定的First Speech。要求已有TalkingPlayer/TalkPartner/IsTalking、lease、CloseTextBox和UI/input保持，本房对应问候保留。远端occupancy解析、RoomEntryScope的token/物理隔离、OnEntered其余世界职责没有运行；远端调用只保不挪本机玩家的替身边界，不手造physics-ready。CloseTextBox只计调用，不代文本像素验收。

Environment提取Blockner所需的真实请求准入、队列、ACK、重试与状态前缀；Tick保原readiness和门后队列/节拍/client retry顺序，省略无关世界通道。两个hook installer按现NpcInteraction顺序调用（conversation后Blockner），不加载外围NPC服务。完整原生动作类、房间增援/注销/事件/Reset/查询/PlayerEnter方法、关联属性和奖励方法由runner从反编译树提取；去掉编辑器属性、加NoInlining、去掉部分命名参数标签及将OverridableBool表达式属性改成等价C#5 getter，均不改判定。提取清单含源文件/成员/行号写入result.json。

PlayMaker状态转移、逐动作序列/Finish及停启是依据已审实际资产和PlayMaker IL写的具名小模型，未运行PlayMaker引擎；DialogueBox输入与计时、ManfredKnightsSpawned消息、动画动作及遗留缺失SetFsmString目标均为明确边界。Unity渲染、对象销毁帧末、房间可见性停启、输入/UI对象、NPC准入、网络传输和敌人定义用显式替身。Placement按照资产两骑士位置经AIActor.Spawn模型登记，AI与伤害不运行；BecomeGhost调用真实动作但ConvertToGhost只计数。BossFlag包装和2002真实生产者执行，外发ACK链只计数、不称全套BossFlag通道重验。

敌人死亡只提取 `ForceDeath` 的真实 `HandleRewards` 与父房间注销语句，未宣称完整 Unity 战斗或真实 Steam/UDP。测试不手写 `Phase`、`BossDead`、`RoomCleared` 或 `Rewarded` 来制造成功；提取/编译失败记录为 infrastructure error，行为失败才记录 failure。测试exe exit0=通过、1=行为失败、2=执行/模型异常；runner在首编译/运行阻断立即停，保日志和compile/test退出、warning/error原值。前置产品行为断言失败会停止该case后续依赖步骤，保该行为失败，不制造找不到Boss等附带异常。实际执行结果见上方“独立执行证据”，不使用WINDOW。

该夹具不覆盖教程 Ser Manuel、Albern、其它 NPC、Ox、跨层持久任务或实机全流程；旧 `503 source / 0 error / 102 warning` 结果对应原产品候选，不能作为本 P2 或本冻结夹具的实测证据。未使用 WINDOW 配对。
