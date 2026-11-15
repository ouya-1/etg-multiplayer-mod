# Gunsling个人任务恢复候选

2026-11-15，refs #1076，父#10。隔离分支`fix/npc-gunsling-task-recovery-20261115`，起点`6560220d`。本文只记录本票执行输入和替身边界，不代当前总表或Issue进度。受检候选`49cf8a8c`含main`2fe41037`，compat302/0.302.0、CJ14接受13/12、HCP14不动。作者未执行本票测试、编译或游戏；独立执行结果、首轮夹具编译失败和模型局限见[执行证据](../docs/current/evidence-npc-audit-20261115/gunsling-task-recovery-results.md)。

最终组合已在证据提交`e9a34c06`之后正常merge指定main`1e7cb814`，merge提交`d08db81a`，保Manuel PR1097及现有流程修复；冻结`dedd790a`为compat303/0.303.0，CJ14接受13/12、HCP14不变。Gunsling任务产品、行为/schema夹具和runner相对49cf不变；局部结果仍归属49cf，未重跑。主代理独立完整编译dedd790a已完成：502src/18refs/63PNG、0error/102warnings、compiler/outer0、scratch清，具体输出见执行证据；不代全票独核。

新增无任务依赖提交`d5cf0a38`后，以`1e42bdaa`正常merge指定main`2c55ce2c`，无冲突；保flow1094取消恢复与flow1098保护顺序，compat303/CJ14/HCP14不变。任务产品和专测仍未修改；新main的Clone提取组合另补空任务capture/read/write声明。交接消息的最终冻结commit供主代理完整编译，新增依赖及合解由独立核验者查看，不重复局部任务验证；main原五个合成观察FAIL保留，不当作已通过。

## 普通复现与修复范围

客机正常接受Gunsling任务并付款，在Accepted对话仍显示时退出进程，或任务进行/失败/成功待领/已领奖后退出；按现有客户端journal恢复到同层。旧journal只恢复库存和通用原生状态，新的King和Manservantes仍从modeBegin开始，实际任务与库存脱节。已有MinusOne枪字段恢复、临时目标传输不等于恢复个人任务。

候选只追加具名任务数据到现客户端journal，复用原恢复事务，不创建通用NPC任务引擎或独立持久文件。保存实际付款阶段、类型、来源房与最终目标房、King模式、选中枪prefab、真实持枪实例在库存中的索引、侍从物品/退款/统计的已执行位，以及本人实际未领取地面礼物。

- Accepted的真实扣款之后立即记Paid；不等待modeQuest。Paid恢复停在Idle，下一次正常交互续接Accepted并建立原生BeginConversation，跳过已付扣款，原对话结束后走Begin Quest。普通付后退出对话也走此入口。
- Active恢复来源房injectionTarget后再进入原生checker，重建四类型监听和临时挑战入口。指定枪只绑定库存恢复出来的实际新实例，并恢复SelectGunslingGun.SelectedObject及原生替换文本；满枪栏原生return null时没有持枪索引，不补枪。
- Failed/Succeeded恢复模式而不调用Fail/Succeed。King已modeComplete仍可保侍从modeQuest待领。下一次领奖使用当时TalkingPlayer，不固定为付款人。
- Gift and End真实sequence中SpawnPickup、GiveConsumable、ChangeSaveStat各自原生Finish后才记对应位；恢复跳过已经完成的动作，未完成部分仍经原生Reward对话进入。不把一次给物等同整段领奖完成。
- 满栏来源caller由独立#1073负责。本票仅在实际SpawnPickup调用范围内观察SpewLoot的真实结果，复用既有个人来源判断/生成hook与PickupState。没有真实地面对象就不制造地面奖励；已领取后不恢复旧地面副本。
- 同层按当前scene的Resources全对象绑定King/侍从，包含inactive；目标房权威记录须到达。King在事务内初始化原生FSM并进入保存阶段，Active立即建立原生监听；仅该恢复任务的King disabled/inactive时由插件Update/LateUpdate续调Fsm.Update/LateUpdate。原生Fail/Succeed已经发生但事件因inactive被拒时，走实际失败/成功状态及Idle，不重调Fail/Succeed；恢复终态本身不重演副作用。侍从仍等正常Start/OnEnable安装当前领奖资格。跨层不恢复旧任务，无task不据MinusOne/永久旗补造付款。

## 原生与实际资源依据

游戏根`C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon`；反编译根为其`multiplayer_mod\decompiled`。定位曾优先使用安装主仓CodeGraph，再以本票src和同路径原生源码核实；索引不代表本票候选。实际读取`EtG_Data/StreamingAssets/Assets/shared_auto_001`，只记录轻量绑定，不提交资源或反编译原件。

| 对象/资产 | pathID | 关键事实 |
|---|---:|---|
| NPC_GunslingKing GameObject | 7190780363206288466 | TalkDoer -6335527322726361968 |
| King Dungeon FSM | 4586636926397711481 | prefab disabled，startState Idle，currentMode modeBegin |
| King Location FSM | -4063171018092015900 | 初始延迟后启用Dungeon FSM |
| NPC_Manservantes GameObject | -2021715971361501966 | TalkDoer 3666196818608361570 |
| Manservantes Dungeon FSM | -1494507222154087784 | prefab disabled，startState Idle，currentMode modeBegin |
| Manservantes Location FSM | -1433120264141845447 | 初始延迟后启用Dungeon FSM |
| GunslingKing_StartRoom | 3778930580573054362 | King(8,4)、侍从(4,4)，未见实例字段覆盖 |

King实际状态：7 Accepted为非sequence，DialogueBox在前，TakeConsumable在后；Currency、cost变量、success/failure空事件。FINISHED→9 Begin Quest（EndConversation、SetMode modeQuest/jump）→10 Wait For Quest Complete。14 Challenge Type Switch依0/1/2/3进入无伤/禁翻滚/指定枪/Daisuke。指定枪26 Check Player Money 2→19 Give Gun→7；拒绝/没钱不产生本票Paid记录。10的成功→12 Succeed（modeSucceed），失败→8 You are a failure（失败统计、modeFail）；完成说明20/21→modeComplete，失败说明13→modeCompleteFail。RESTART/playerWalkedAway→Idle；Idle正常交互仍先SET COST/成就提示，再Mode Switchboard。

侍从：modeQuest→5 Reward（BeginConversation、DialogueBox）→6 Gift and End。状态6是sequence，顺序为SpawnPickup(DaveStyleFloorReward/GiveToPlayer)、SetIntValue(15)、ModifyVariableByInflationRate、ConvertIntToFloat、GiveConsumable(Currency)、SetMode(modeComplete,不跳)、EndConversation、ChangeSaveStat(完成统计)、RestartWhenFinished。King完成说明与侍从领奖不是同一状态。

| 原生文件（decompiled相对路径） | 行 | 核实内容 |
|---|---:|---|
| HutongGames.PlayMaker.Actions/TakeConsumable.cs | 36 | 成功扣款后Event(success)，最后Finish；空event不表示失败 |
| HutongGames.PlayMaker.Actions/CheckTargetRoomComplete.cs | 44 | CheckRoom实际修改source.injectionTarget为fallback |
| HutongGames.PlayMaker.Actions/CheckGunslingChallengeComplete.cs | 51 | OnEnter重新读类型及source.injectionTarget、订阅玩家事件/临时模式 |
| 同上 | 81 | Succeed永久旗、清枪、通知侍从、事件；恢复不可重放 |
| 同上 | 135 | Fail清枪/失败统计/事件；资产失败状态另有统计动作，沿原生不改 |
| 同上 | 150 | GunToUsePrefab非null才按MinusOne和原名清理实际枪 |
| 同上 | 173 | beam及197 projectile依据SelectGunslingGun.SelectedObject检测错误枪 |
| 同上 | 217 | OnExit解绑；234伤害、251翻滚、267侍从、286清房结算 |
| HutongGames.PlayMaker.Actions/SpawnGunslingGun.cs | 8 | 只有真实返回Gun才写MinusOne及checker两枪字段 |
| LootEngine.cs | 449 | 满枪栏可SpewLoot并return null；付款不证明持枪 |
| LootEngine.cs | 473 | TryGivePrefabToPlayer满主动栏/满枪栏走实际SpewLoot；不强发 |
| HutongGames.PlayMaker.Actions/SpawnPickup.cs | 65 | 实际TalkingPlayer、DaveStyle选择、Rainbow纸条/直接给物支路 |
| HutongGames.PlayMaker.Actions/GiveConsumable.cs | 31 | 使用当次TalkingPlayer退款 |
| HutongGames.PlayMaker.Actions/ChangeSaveStat.cs | 22 | 真实统计副作用 |
| HutongGames.PlayMaker.Actions/SetMode.cs | 30 | 变量赋值与原生跳转 |
| HutongGames.PlayMaker.Actions/ModeSwitchboard.cs | 16 | 根据currentMode事件路由 |

另只读检查实际PlayMaker.dll的IL：FsmState.ActivateActions对非sequence继续后续OnEnter；Finish只登记完成而非同步强制FINISHED跳转；空FsmEvent返回。BeginConversation默认Normal/Default和overrideNpcScreenHeight=-1；不在恢复阻塞期强行开启对话。房间HasActiveEnemies现由EtgMultiplayerMod.ClientHasNoActiveEnemies读取networkRooms，等待目标记录后才恢复checker，避免将未收到权威数据的空本地列表当成清房。

普通远房恢复依据：RoomHandler.cs:619、633/641会停用房间根；Reconnect的输入保护和worldReady先于事务Warp。原生LoopFlowBuilder.cs:151/387把King注入目标前，CheckTargetRoomComplete.cs:44的fallback只选来源相邻房，但这不足以证明恢复落点必在Location FSM的0.5秒初启之后。实际PlayMaker.dll的Fsm.Active检查enabled/activeInHierarchy；ProcessEvent拒绝inactive，Unity也不调其Update。故仅延后安装不能闭合目标房先受伤/翻滚/错枪/清房路径。

候选不强激活远房、不重新实现判据：由原生Fsm.Init/Start/SetState建立四类checker，恢复的inactive任务由插件调原生Fsm.Update/LateUpdate。实际IL显示SetState同步进入状态，checker.OnEnter只建立监听/临时目标，不同步结算；清房在OnLateUpdate，失败来自玩家事件或OnUpdate。RestartOnEnable=false保留状态和订阅；真实Stop在RestartOnEnable=true时调用StopAndReset并逐Entered action执行OnExit，所以销毁/清层先沿此路径解绑。fixture按这几个已读IL分支建模，未执行真实Unity调度。原生成功/失败postfix晚于SetMode，保存最终阶段；恢复期间写盘被事务拒绝时沿已有周期写入，不另加防护。

## 已执行候选的验证入口

以下保留独立执行输入；本轮仅核读结果，不请求重复执行。

```powershell
pwsh -NoProfile -File tests/test_npc_gunsling_task_recovery.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-task-recovery-20261115' `
  -SourceRevision '49cf8a8cdf734f507b42cb5d1530e8229d9fbceb'
```

默认`-Case all -Mutation none`为任务行为正控，独立执行9cases/192checks/0failures/0errors；同命令加`-Case schema`为合法格式正控，1case/26checks/0failures/0errors。两者compile/test/outer均0。七个具名负控分别传`-Case`和`-Mutation`，均独占新GUID TEMP，实际compile0/test1/outer1/errors0并命中行为断言；原始FAIL照实保留，具体计数与输出见执行证据。不复用旧101/8或snapshot-retirement结果。runner显式安装/反编译/源码目录，C#5及实际Harmony；清理核绝对路径、祖先重解析点、创建时owner、进程HasExited和消费者，保护阻断保留且不绕删。

具名场景：Paid未结束与退出重进、四类型新对象/实际fallback、三种失败和错误beam、指定枪新实例/满枪栏null、King完成但侍从待领、later TalkingPlayer、真实物品/退款动作后的sequence切点、满栏实际地面礼物领取前后、Rainbow、已失败/已领取重启、房间权威及远房inactive首次启动、重复事务、跨层和旧无task。

行为组执行整段task产品、当前Capture/Encode/Decode及Restore事务、真实trade/jail codec、原生checker/给取动作/RestartWhenFinished/CheckRoom/LootEngine两给物函数。库存/PickupState/Vitals/空contribution是行为替身，不证明合法旧格式；UI、动画、通胀/固定15、随机池、场景/网络、克隆/物理为模型。非空无关trade/jail恢复及teleporter待回放位置明确抛范围外。inactive组先在King根inactive且Dungeon disabled时提交，再通过玩家事件与产品Tick发生失败/清房，最后才启用King/侍从，检查终态与领奖不重演；不直接调用inactive checker。

独立schema组使用6560220d旧12、8eb412c9旧13真实payload/framing writer及当前14读写，提取真实ValidateClientJournal、库存/31字节起PickupState/104字节Vitals、contribution含验证、trade、jail、task codec。合法空drops/contributions/trades，非空jail和任务，另用实际MinusOne库存检查旧无task不推断；world drop处理范围外抛异常。framing只在内存，未验真实磁盘、Unity、网络或运行时全流程，不使用WINDOW。

## 整合约束与剩余缺证

追加顺序为npcTransactions→jail→task；旧12无jail/task、旧13有jail无task均保持任务未知。flow1063没有眼房磁盘尾块，保Capture前TickTeleporterJournalPosition和pending位置选择，以及Commit的positionPending/before与completed后pending赋值；flow1072和甲虫/武器主线变更正常merge保留。

#1073的侍从具名个人来源caller已随主线合入，本票不重复该条件。恢复不重演已完成成功/失败/礼物统计；原生全局存档与journal不是同一磁盘事务，不声称任意掉电时两文件原子提交。两名本地玩家库存跨进程迁移不属现primary journal能力；later TalkingPlayer用当前本地primary更替，真实领奖不绑付款人。

首独立完整编译实际输入为`8a157e6c`：502src/18refs/63PNG，0error/102warnings，compiler/outer0。`49cf8a8c`只修夹具WorldCenter类型，产品src未变；不把旧编译登记成新提交实跑。最终dedd790a组合另有独立完整编译结果，见本文开头及执行证据。主代理已回传Erdos全票accept dedd790a；首`Initialized=false`的Init分支夹具未跑，仅有静核支持。后续新增依赖/合解另核，不重复已结束192/schema26/七变异。未验Unity实际调度、磁盘恢复、网络或游戏全流程，未用WINDOW。

## 既有提取夹具的无任务依赖

本次只补声明及随CJ14变化的格式断言，不执行或编译这些套件，不以产品502源完整编译代替提取夹具可编译。任务专测三文件及runner保持49cf输入。各原有非任务场景范围保持；无任务capture返回空表，restore/cleanup只接受空表，非空明确抛范围外。Handshake/Completion的原journal替身不含任务状态，ready固定true仅代表该既有无任务模型。ClearNetworkRooms提供空表及king占位；实际触发任务FSM销毁时抛范围外。

| 实际提取入口 | 最小补充位置与内容 |
|---|---|
| journal-income及其Equipment/PostInventory/HostContinuation、floor-receipt组合 | RecoveryJournalIncomeTests补任务类型、capture/read/write/ready；RecoveryCommitFixture补restore/cleanup。共用该夹具的入口无需重复声明。 |
| save-slot | RecoverySaveSlotTests补类型、capture/read/write；RecoverySaveSlotNativeIlTests的CJ常量改14，HCP仍14。 |
| npc-gun-payment的Contributions组 | NpcGunPaymentTests仅在NPC_CONTRIBUTIONS定义类型/read/write；NpcContributionTests报当前14，runner具名client-version变异由14改13。未扩大普通付款/Actions/Cycles。 |
| npc-jail-key | NpcJailKeyTests补类型、capture/read/write/restore/cleanup；真实旧12 writer不改，当前roundtrip标14，未知未来负控改15。SchemaOnly选择名与runner边界说明同步。 |
| npc-ox-recovery | NpcOxRecoveryTests仅补无任务表和restore/cleanup；其外层快照若有任务则抛范围外，不静默丢任务。无新增任务codec。 |
| teleporter-eye | 实际只提取完整CaptureClientJournal和部分事务投影，TeleporterEyeTests补任务字段/capture；投影未含任务restore/cleanup，所以不补这些调用。 |
| recovery-handshake / recovery-completion | 各自原fixture补NpcGunslingRecoveryReady；没有引入任务场景或完整任务状态模型。 |
| 新main recovery-completion的CloneRecovery组合 | CloneRecoveryBoundaries补类型、capture/read/write；Completion的ready在该编译条件下拒绝非空任务。真实journal类型来自提取，未重复声明字段或扩大Clone场景。 |
| npc-gunsling-challenge / room-admission | 两个fixture补ClearNetworkRooms所需空任务列表和范围外销毁入口；不执行任务FSM恢复。 |
| npc-interaction native IL | 已有CJ常量断言改14；不把程序集检查升级为游戏行为验收。 |

真实CJ14尾顺序仍为contributions→npcTransactions→jail→task。WriteNpcGunslingTasks遇Count0完全不写字节，绝不伪造0byte或int0占位；非空才写int32 GSK1(0x47534b31)、int32 count和记录。无任务fake的read只接受流末尾，余字节按范围外/非法尾处理；完整任务codec及真实旧12/13合法输入已在专测schema26覆盖。旧12缺jail/task与旧13有jail无task均保持未知。后续Ox schema15需要空task占位/分段识别，由主代理组合实现和验证；本次不改schema14已接受语义。

已排除无新增依赖的入口：Ark只提取preload、ACK completion和framing，不提取任务capture/restore/ready/ClearNetworkRooms，HCP14拒旧13的断言不变；boss-walls对ClearNetworkRooms仅做源码Contains，不编译其方法体；NPC mode/personal runner已提取所有具名partial安装声明，无需新增fake。

静读同时看到的既存缺口保持未修、未执行：journal-income仍有11/10及future12的旧断言与旧hash入口；Ox仍有framing固定12的旧断言；Income/SaveSlot/Jail/Ox的部分完整Capture/Commit提取已缺flow1063的TickTeleporterJournalPosition/pendingTeleporterJournalPosition或positionPending/positionBeforeRoomReplay声明。以上在dedd父输入已存在，不能宣称本次最小接线使这些旧套整体可编译/通过；也不伪记一次未执行的COMPILE_FAILED。历史原结果保留。

合入2c55ce2c时RecoveryCompletionTests自动保留本票ready声明及主线保护顺序场景，随后补Clone编译条件下的范围外判定。合入的27个flow1094/1098 JSON既存行尾空白与指定main相同，未改写；本票差异单独检查，安全核不代编译。未执行旧hash入口或任何产品/夹具编译。
