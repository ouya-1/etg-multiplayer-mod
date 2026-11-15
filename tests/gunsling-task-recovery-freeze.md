# Gunsling个人任务恢复候选

2026-11-15，refs #1076，父#10。隔离分支`fix/npc-gunsling-task-recovery-20261115`，起点`6560220d`，已正常合入main`3333de2a`。本文只记录本票输入和替身边界，不代当前总表。作者没有执行测试、编译或游戏；当前只有源码/资产静读、语法解析和diff检查。等待#1073进入main后整合，尚未宣布最终执行冻结。

## 普通复现与修复范围

客机正常接受Gunsling任务并付款，在Accepted对话仍显示时退出进程，或任务进行/失败/成功待领/已领奖后退出；按现有客户端journal恢复到同层。旧journal只恢复库存和通用原生状态，新的King和Manservantes仍从modeBegin开始，实际任务与库存脱节。已有MinusOne枪字段恢复、临时目标传输不等于恢复个人任务。

候选只追加具名任务数据到现客户端journal，复用原恢复事务，不创建通用NPC任务引擎或独立持久文件。保存实际付款阶段、类型、来源房与最终目标房、King模式、选中枪prefab、真实持枪实例在库存中的索引、侍从物品/退款/统计的已执行位，以及本人实际未领取地面礼物。

- Accepted的真实扣款之后立即记Paid；不等待modeQuest。Paid恢复停在Idle，下一次正常交互续接Accepted并建立原生BeginConversation，跳过已付扣款，原对话结束后走Begin Quest。普通付后退出对话也走此入口。
- Active恢复来源房injectionTarget后再进入原生checker，重建四类型监听和临时挑战入口。指定枪只绑定库存恢复出来的实际新实例，并恢复SelectGunslingGun.SelectedObject及原生替换文本；满枪栏原生return null时没有持枪索引，不补枪。
- Failed/Succeeded恢复模式而不调用Fail/Succeed。King已modeComplete仍可保侍从modeQuest待领。下一次领奖使用当时TalkingPlayer，不固定为付款人。
- Gift and End真实sequence中SpawnPickup、GiveConsumable、ChangeSaveStat各自原生Finish后才记对应位；恢复跳过已经完成的动作，未完成部分仍经原生Reward对话进入。不把一次给物等同整段领奖完成。
- 满栏来源caller由独立#1073负责。本票仅在实际SpawnPickup调用范围内观察SpewLoot的真实结果，复用既有个人来源判断/生成hook与PickupState。没有真实地面对象就不制造地面奖励；已领取后不恢复旧地面副本。
- 同层按当前scene的Resources全对象绑定King/侍从，包含inactive；不把enabled/Fsm.Active作为恢复完成条件。已启动的FSM当场安装，未启动的各自等原生Start/OnEnable首次安装，随后不反复覆盖模式。目标房权威记录仍须到达。跨层不恢复旧任务；旧journal无task字段保持未知，不据MinusOne或永久完成旗补造付款。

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

普通远房恢复阻断已修：原生RoomHandler.cs:619按当前房/相邻房/摄像机范围决定active，633/641对房间MotionHandler根SetActive(false)。产品Rooms只维持本人/远端占用及相邻房，不保证远处Gunsling房active。Reconnect.cs:292 ProtectForRecovery锁输入，740的worldReady发生在Commit内WarpToPoint之前；因此把FindObjectsOfType活动对象及enabled/Fsm.Active置为ready门槛会卡住恢复，玩家也不能移动触发激活。候选改scene内全对象并延迟安装，不强激活房间、不强开FSM。实际PlayMaker.dll的Start在未Started时调用Fsm.Start，OnEnable先处理RestartOnEnable；本票postfix只安装尚未安装的具名task，设置RestartOnEnable=false以免后续房间启用退回Idle。夹具覆盖首次OnEnable早于Start、未激活先写journal及侍从后启用/已领奖再启用。

## 验证入口（未执行）

```powershell
pwsh -NoProfile -File tests/test_npc_gunsling_task_recovery.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-task-recovery-20261115' `
  -SourceRevision '<最终冻结提交>'
```

默认仅正控，每次新GUID独占TEMP；不复用旧101项/8负控或snapshot-retirement定向结果。runner要求显式安装/反编译/源码目录，支持提交选择；真实Harmony及C#5离线提取，写compile/run日志和result.json，首编译/运行ERROR应交回作者，不自行修复。清理仅本轮登记的直接scratch文件，核绝对路径、祖先重解析点、创建时owner、进程HasExited及实际消费者；阻断就保留目录，不停止或绕删。

具名场景：Paid未结束与退出重进、四类型新对象/实际fallback、三种失败和错误beam、指定枪新实例/满枪栏null、King完成但侍从待领、later TalkingPlayer、真实物品/退款动作后的sequence切点、满栏实际地面礼物领取前后、Rainbow、已失败/已领取重启、房间权威及远房inactive首次启动、重复事务、跨层和旧无task。

夹具执行整段task产品、实际Capture/Encode/DecodeClientJournal及RestoreClientJournalTransaction、真实NpcTradeLedger嵌套codec及jail codec、实际6560220d旧12和8eb412c9旧13 payload writer、所列原生checker和各给取动作、CheckRoom及LootEngine两给物函数。PlayMaker调度是按已核资产建模，Finish与空event语义显式；UI、动画、通胀计算/固定15金额、DaveStyle随机池、场景生命周期、房间网络到达、Unity克隆/物理为替身。库存与PickupState codec只模拟先前已接受的字段恢复和新实例，不冒库存全测；钱包/身份/空contribution/vitals替身不代其事务验收，非空无关trade/jail玩法恢复抛范围外（jail数据编解码可真实共存）。Gift切点是在实际动作完成后截取journal，不伪造领奖位。没有执行完整Unity/网络/磁盘framing，不使用WINDOW。

## 整合约束与剩余缺证

392 PR1071已进main8eb412c9，CJ13接受12，HCP14。本票已正常merge到5c1b79fa并解决唯一journal追加冲突，按npcTransactions→jail→task排列，旧12无jail/task、旧13无task均未知。最终CJ14接受13/12由主线协调，本票不改版本常量；协调前不可把分支尾布局当发行格式。

#1073的17b5abd5提供侍从具名个人来源caller，本票不重复该条件，最终正常merge含它之后再冻结执行满栏场景。不是复用1059旧结论。恢复不重演已经完成的成功/失败/礼物统计；原生全局存档与客户端journal不是同一个磁盘事务，不声称任意机器掉电时两个文件原子提交。无task的历史库存保原状，不追认任务。两名不同本地玩家的库存跨进程迁移不是现客户端primary journal能力；later TalkingPlayer测试使用当前本地primary更替，真实领奖不绑付款人。
