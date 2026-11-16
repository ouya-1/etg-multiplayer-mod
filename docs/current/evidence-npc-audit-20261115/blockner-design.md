# Blockner具名开战与战后生命周期候选

2026-11-16，原基线`57676130`，初版产品`5ebdd661`；已验产品`8ecd2925`包含`1fb39198`、`fb33d295`及集结入口、锁内重试、异房首次问候返修，测试冻结`e1f1868f`，证据`da662a6c`，见[专测交接和实际结果](blockner-tests-freeze.md)。独立树`etgm-npc-blockner-20261115`，分支`fix/npc-blockner-20261115`。Popper已整票接受此限定产品/夹具，无剩余静核阻断。独立正例148/0、16负控检出、503源/18引用/63 PNG编译0错102警告/退出0均保原输入归属；构建目录`TEMP/issue4-candidate-build-77ea79a53f6f46e8bc34ee9edeac6062`，scratch DELETED，候选DLL及结果保留，旧`5ebdd661`首构建另保。关联#1106/WIP PR1107，当前进度：已勾0/3（本轮+0）；本次`25dd1ff1`组合已独立510源编译0错103警告，后续最新main同步及合并窄核交主代理。作者未自行编译、执行测试或实机，未用WINDOW。

## 主线组合冻结（2026-11-16）

按用户授权正常merge `origin/main=52b4cb98`。唯一文本冲突在NpcInteraction安装入口及partial声明，合并保留Blockner、Ox、Gunsling任务、医生四项；原conversation→Blockner顺序保留。Mod自动合并保Blockner包准入和main医生LateUpdate、Ox tick、Gunsling tick及敌人engaged位。Floors、World、Session、Rooms、Recovery和相机选敌/流程接线沿main原样保留。

兼容号按主线分配设`309/0.309.0`，避开链电#1124/PR1125候选308；wire255、CJ15、HCP14保持，CJ旧12/13/14兼容及Ox/Gunsling尾部未改。Blockner行为六文件（BossAssembly、BossFlagProgress、Environment、NpcBlockner、NpcBlocknerWire、NpcConversationLocks）相对`8ecd2925`不变，原三测试/runner相对`e1f1868f`不变。直接提取消费者已只读核对：个人奖励runner随源码提取全部partial声明，既有TickEnvironmentSends可选参数声明保留；Blockner选取的readiness/账本/room entry成员未引入main新依赖，无需增加其它替身。旧依赖补齐记录仍保留，不将未执行消费者称为已编译。

组合产品冻结提交`341d2717`，父提交为`da662a6c`与`52b4cb98`；文档提交`25dd1ff1`没有src差异。该组合现已独立完整编译：实际sourceHead为`25dd1ff1`，510源、18引用、63 PNG、0错103警告、compiler exit 0，执行者回传outer exit 0。结果目录`TEMP/issue4-candidate-build-d8b325eb12c54bac95deb4f8e3b3ddbe`；只读核对`result.json`为compiled/ok、failure null、scratch DELETED且residual为空，目录保候选DLL及结果。旧503源结果仍单独绑定`8ecd2925`产品，不用其替代此510源构建。作者只补证据，未重跑148/16、未编译或清理产物。主线后续已到`8f2b8839`（用户回传，流程Steam pending），由主代理接树正常merge并检查；本次510源结果不覆盖该后续组合，作者不再合main。

## 实际来源

以下来自安装游戏的Unity资产只读解析和反编译，不提交原资产、原生源码或生成二进制。

| 对象 | 发行资源绑定 |
| --- | --- |
| NPC | `dungeons/base_mines`中`NPC_ManfredRival_001`，GameObject路径ID `5265120171772654724`；FSM `ManfredRival`，路径ID `7609944910515245008`，25个状态。中文名封锁者布洛克纳，非Albern。 |
| 房间 | `ManfredsRivalRoom01`，路径ID `1196844903790231113`，BOSS房，`InvalidInCoop=false`。 |
| 可达入口 | `Mines Common Injection Data`路径ID `5748403452526125623`的Blockner注入；旗2000为真、2002为假，`TIMES_REACHED_MINES>1`及非demo要求。现役五个F3 flow均引用此注入，矿洞PatternSettings使用这些flow。 |
| 骑士 | 房间NPC_TRIGGER_A（60）增援层，两个`ec8ea75b557d4e7b8ceeaacdf6f8238c`，位置(29,32)/(12,32)，由Final Notice的真实SpawnEnemies触发。 |
| Boss | Begin Fight的BecomeHostile绑定`bb73eeeb9e584fbeaf35877ec176de28`；敌人库映射`Assets/Data/Enemies/Bosses/ManfredsRival.prefab`，带ManfredsRivalKnightsController，实际检查的prefab没有GenericIntroDoer。 |
| 成功旗 | 该Boss实际AIActor设置`SetsFlagOnDeath=true`、`FlagToSetOnDeath=2002`。`ForceDeath→HandleRewards→GameStatsManager.SetFlag`是生产者，2002会触发BEAT_MANFREDS_RIVAL成就。 |

真实FSM链为：三次Ready回答→Look Behind You→Move Up(StartPathMoving)→Wait For Path Complete(move动画、Wait 3秒、EndConversation)→Wait For Player Approach；实际onAreaEntered/playerInteract→Teleport to Center(BeginConversation、Delay 1秒、StopPathMoving、EnsurePlayersAreInRoomArea)→Final Notice(SpawnEnemies、ManfredKnightsSpawned消息、PreloadBossBar、限时对白)→Begin Fight(封房、EndConversation、BecomeHostile、EnsurePlayersAreInRoomArea)→Wait For Fight End。

成功从`roomCleared→Success`执行EndHositlity、解封、hasWon=true、BecomeGhost，再SetMode进入`Success Speech Shiledless`的原生被动、非锁定对白和RestartWhenFinished。资产Success Without Shield的SetFsmString仍引用旧名`Tutorial Knight 003 pits`；原生该动作查找失败仅警告并Finish，不阻断SetMode，候选不改这个单机资产遗留值。

重置从真实`ResetPredefinedRoomLikeDarkSouls`销毁敌人、发送`resetRoomLikeDarkSouls`、补回增援层；FSM执行`Reset Room→EndHositlity(DontMoveNPC=true)→Wait For Player Approach`。保留现GunSoulWorld对真实重置的接线及已获房间奖励的BOSS不再重置规则。

## 最小具名实现

- 只绑定精确NPC名（含Clone形式）和`ManfredRival`，房间origin使用现NetworkRoomKey。没有通用FSM状态复制、任务引擎、替代敌人生成或强杀清场。
- 客机完成实际确认后，在真实StartPathMoving入口请求Approach；随后实际区域/交互进入EnsurePlayersAreInRoomArea时请求Intro。主机接账本请求后运行原Look Behind You/Teleport to Center状态；主机自己发起沿原FSM执行。主机SpawnEnemies与BecomeHostile保持原代码，现敌人定义/快照和房间链承接骑士与Boss。
- 主机代客机驱动时跳过需要本机输入的对白，避免锁住另一房间的主机。原Ensure矩形(18,14)–(26,18)仅在本机玩家身处目标房间时执行，不把另一房间的人拉进战斗。客机等待主机期间不运行StartPathMoving、StopPathMoving或Ensure副作用；收到阶段后按原动作推进。客机不会执行本地增援和Boss生成。
- 阶段为Idle/Approach/Intro/Combat/Won/Retry；主机每0.1秒发布NPC位置、朝向、敌人ID、attempt和snapshot sequence。客户端只在attempt/phase变化时进入对应具名状态，重复包不重复成功对白；保留最新包等待NPC/FSM启动，敌人定义晚到时继续绑定HostileObject。敌人ID含0和65535，缺失为int -1。
- 客机Intro可以播放其本地路径动作，但BecomeHostile阶段须等真实主机Combat，不凭本地Delay结束认定开战。客户端Success/Reset的EndHositlity使用主机NPC最终位置和朝向，不解引用可能已销毁的复制体；原BecomeGhost、hasWon、SetMode、成功对白仍运行。玩家不在房间时跳过即时对白，之后真实交互仍走成功mode。
- 主机ForceDeath入口保留真实HostileObject终点。只有本房ProcessRoomEvents(ON_ENEMIES_CLEARED)与Boss真实死亡均成立，才补送该NPC的roomCleared。原GameManager广播按BestActivePlayer.CurrentRoom选NPC，主机在别房时会漏本房、别房清场也可误送本房；具名事件入口因此限制真实本房完成。Boss先死、骑士后死时仍能恢复NPC，不能以Boss死亡提前成功。
- 2002加入现BossFlag白名单，保HandleRewards生产者与原ACK。该真实SetSharedBossFlag调用同时标记本次Blockner的Rewarded；阶段快照携此位给同层晚到/重连客户端，只在本地旗未置时写入。不从进入Won推造奖励，也不从既有存档2002反推本场已赢；Boss死亡但尚有骑士与最终全房成功分开。
- 原Reset Room推进attempt、清当前敌人/死亡/清房状态，保同层sequence和已经真实产出的Rewarded。旧attempt请求不能再开战，迟到旧快照不能逆转重置或成功；真实清层/会话结束随ClearEnvironmentState清具名记录。请求复用现5秒重试上限，超时回可交互的原生等待状态，不冒充主机接受。
- 实际资产`RestartOnEnable=true`；RoomHandler.SetRoomActive会停启含NPC的hierarchyParent。具名绑定在会话内关闭该FSM的RestartOnEnable，房间休眠再激活保持当前等待/战斗状态，避免重新进入仅检查HasDoneIntroYet的初态而再开战；ClearNpcBlockner恢复资产原值。真实Reset事件不受影响。
- 安装PlayMaker.dll的只读IL确认：Fsm.Stop在RestartOnEnable=false时保留当前状态；Fsm.ProcessEvent在Active=false时直接返回。Popper后续核实GetComponentsInRoom只找active对象，因此原事件前缀收不到休眠NPC的reset。本候选改由绑定时订阅房间原生OnDarkSoulsReset，在实际重置成立后、销毁敌人前记录休眠等待战斗NPC的PendingReset与Boss朝向；激活后执行原Reset Room。active NPC仍走原广播，只推进一次。换绑/清层解绑该房间回调；同理本房真实清场记录保留到FSM激活再发roomCleared。没有执行PlayMaker或Unity方法来宣称此链实测通过。

## 环境账本与格式

复用`0x7D`的40字节包，kind17（基线无冲突）；普通World envelope继续提供会话/楼层边界。没有新opcode或落盘schema。

| 字节 | 含义 |
| --- | --- |
| 0–7 | 原magic/type；5为请求slot或快照0，6为具名阶段，7为现wire revision |
| 8–15 | 房间key；请求transaction或主机snapshot sequence |
| 16–23 | NPC X/Y；请求为0 |
| 24–27 | 请求6/快照5、kind17、Rewarded 0/1、reserved0 |
| 28–35 | attempt、NPC facing（请求facing为0） |
| 36–39 | int敌人ID，-1表示尚无实体；请求固定-1 |

真实入口为`IsCompletePacket→HandleWorldEnvelope/HandleHostRequest→HandleEnvironmentRequest→现EnvironmentTransactionLedger/HostEnvironmentQueue→TickHostEnvironmentRequests→ApplyNpcBlocknerRequest`；返回走现0x85 ACK。快照走`HandleEnvironmentState→HandleNpcBlocknerState→TickNpcBlockner`，具名tick在TickEnvironment的输入就绪门之前、真实楼层已生成的门之后推进；其它环境世界工作保原门。边界检查在包入口，内部直接读合法结构。主机按本连接slot与现TryCoopPosition确定请求人仍在该房，重复交易由原账本应答，另一交易重复确认由phase/RemoteDriven避免重开原动作。

## 独立审核与夹具交接

以下是本票判据；独立执行结果、日志路径和warning边界见`blockner-tests-freeze.md`，不把离线夹具当作Unity/Steam实测。

1. 真实资产状态表加真实StartPathMoving/Ensure/SpawnEnemies/BecomeHostile入口；专测调用真实InstallNpcBlocknerHooks和InstallNpcConversationLockHooks，同时安装于实际HarmonyX。外围InstallNpcInteractionHooks其余服务不加载，经真实环境admission/queue/ACK，从客机确认到主机两骑士加Boss；主机自身发起、远房主机不被锁/拉、不同NPC旁路。
2. 原敌人ID分配和定义晚到覆盖0/65535/-1；客户端生成入口不能被替身自行变成host生成。仅有Intro不能声称Combat，确认/开战重试以及两个客户端重复请求不能重复增援。
3. 从真实ForceDeath/HandleRewards/既有BossFlag transpiler，到真实DeregisterEnemy/ProcessRoomEvents；覆盖Boss最后死与Boss先死骑士后死，另房清场不能发成功。用真实2002生产者，不能fixture直接设Rewarded/hasWon伪称闭环。
4. Boss复制体缺失/已销毁后真实EndHositlity调用仍显示NPC；进入原Success/BecomeGhost/SetMode/RestartWhenFinished、本地成功对白；同阶段重复包不重放。绑定或FSM晚启动、先收到Won、即时不在房后再交互均要覆盖。
5. 真实ResetPredefinedRoomLikeDarkSouls和现GunSoulWorld边界，核补回增援层、DontMoveNPC与下次开战；旧attempt请求、同层迟到Combat/Won包不能倒退。真实RoomHandler停启房间后保当前战斗状态；休眠时实际reset事件不能丢失，Boss/骑士已清场但FSM休眠时激活后完成。ClearEnvironmentState清层重置记录且恢复RestartOnEnable，不能在fixture手写清序算法。
6. 真实奖励之后断线重新绑定，持续Rewarded快照补本地旗且重复包不重复SetFlag；奖励前不补旗。世界包楼层/会话、连接世代、忙队列、5秒失败恢复沿现账本验证。
7. 本候选增加Environment依赖`NpcBlocknerWire`、`ApplyNpcBlocknerRequest`、`HandleNpcBlocknerState`、`TickNpcBlockner`、`ClearNpcBlockner`。旧消费者已补最小依赖声明，范围见下文；不把缺依赖编译失败当行为红。NoteNpcBlocknerReward是partial调用，允许旧独立BossFlag切片不包含具名产品实现。没有重跑旧夹具，补声明不构成专测。

未验边界：真实PlayMaker Finish/事件同步重入、Unity帧末Destroy、房间可见性停用/重新启用、真实网络乱序/掉包、动画帧与像素、跨机器全流程；没有以纯包codec代这些验证。主机仍只支持原有楼层边界持久恢复，不增加主机同层磁盘任务恢复。这里只负责当前已绑定矿洞Blockner，教程Manuel与Ox来源保持独立。

## 旧消费者依赖补齐（未执行）

仅增加旧fixture编译所需声明，产品、runner、旧断言和历史结果未改。每份fixture按实际提取入口就近加kind17常量；Blockner请求、接收或校验若意外被调用均抛NotSupportedException，不模拟接受或成功。无Blockner对象的旧场景中，tick/clear是明确空边界，不能用这些替身验Blockner生命周期。

| 实际提取范围 | 旧fixture补项 |
| --- | --- |
| 请求入口及真实队列 | Fireplace、Kickable、TorchState、DemonFaceWater：kind17、ApplyNpcBlocknerRequest |
| 请求及接收 | EnvironmentAlivePending（含Reordered共用）、TruthChestFixture：kind17、ApplyNpcBlocknerRequest、HandleNpcBlocknerState |
| 仅请求admission | MajorDamageContext：kind17 |
| 接收 | EnvironmentTerminalReplay、ChestRevival、ChestSourceRetirement（Python runner）、DragunBridge、HangingDeferredReplay、MajorHitPointsCompletion、Live20260929Round2Audit：kind17、HandleNpcBlocknerState |
| 接收及完整clear | Column：kind17、HandleNpcBlocknerState、ClearNpcBlockner空边界 |
| 接收前缀、tick前缀与包入口 | CursePotPresentation：kind17、HandleNpcBlocknerState、Valid拒绝越界调用；TickNpcBlockner空边界。它的clear仅提取原集合清理语句，不执行完整clear。 |
| 完整BossFlagProgress | BossFlagProgressTests仅补真实枚举TUTORIAL_KILLED_MANFREDS_RIVAL=2002；不新增2002验收断言。 |

本次仅审查源提取关系与Git差异，未编译、未跑这些旧suite，也未新建执行输出。独立503源构建对应原产品候选，不是本次旧fixture编译结果。

本次锁内重试沿已有Environment方法增加可选kind过滤。仅`NpcPersonalRewardTests.cs`的空`TickEnvironmentSends`依赖声明相应加可选参数；没有更改该套判据或重跑旧结果，其它已提取真实send方法的消费者保原无参调用。

## P2双prefix关联修正（已离线执行及限定独核）

Popper核实实际HarmonyX 2.9的WritePrefixes逐个AND结果：Blockner的Priority.First返回false仍会执行后续NpcConversationBeginPrefix。原会话prefix在Teleport to Center的Begin被跳过时，仍给本地主机写TalkingPlayer/TalkPartner/IsTalking并建lease，持续到Delay后End；影响约一秒期间其它交互，未新增原生input/UI锁，也不是永久锁。

修正只给NpcConversationBeginPrefix增加bool __runOriginal参数，在state=null后false立返，不进行关联或lease写入。专测`conversation-skip-both-hooks`从真实客机确认/环境账本请求进入该状态，在Delay中四次观察同房、异房主机；同时读实际关联setter、真实lease字典、UI/input/camera/minimap边界。主机自选仍走真实Begin/End和正常lease；删除早退的真变异必须检出关联/lease，而不是凭UI锁断言。源码与夹具均未由作者编译或执行；旧503源成功不覆盖本P2改动，当前仍0/3（本轮+0）。专测交接见[blockner-tests-freeze.md](blockner-tests-freeze.md)。

## P1实际入口补正（已离线执行及限定独核）

1. 原TickEnvironment先用EnvironmentSceneReady→NativeFloorReady→NativePlayerInputReady阻挡会话输入锁，连同Blockner收包应用与超时一起停止。现在同一TickEnvironment入口先调用具名TickNpcBlockner，它自行要求会话、生成窗口关闭、当前描述符、无主客加载及真实FloorAlreadyStandsHere；后续环境工作仍保原EnvironmentSceneReady门。没有清输入锁、改变NativePlayerInputReady或放开世界请求队列。原生楼层未生成、房间不属当前地牢、目标楼层不符时具名tick也不推进。
2. 原fixture的GetComponentsInRoom返回所有Npcs掩盖了inactive过滤，已删除并提取原生完整泛型方法；Unity FindObjectsOfType替身只返回active对象。产品使用原ResetPredefinedRoomLikeDarkSouls中已存在的OnDarkSoulsReset回调（原生拒绝条件之后、敌人Destroy之前）；现GunSoulRoomTranspiler保留此回调，毋须复制其reset准入、另作轮询或强活房。原事件前缀的PendingReset代码已移除。实际拒绝重置不置pending，active广播不重复推进，清层解绑列入专测。

以上两项是Popper提出的正常链阻断；修前产品及错误fixture设计保留于Git/会话记录。指定离线组合已执行并记录正例与负控，Popper已限定接受，结果不宣称真实Unity/Steam通过。专测包括真实readiness链、对话锁下超时与快照推进，以及active过滤后的休眠重置。

## 集结入口与真实重试补正（已离线执行及限定独核）

Popper第三项P1：发行房`ManfredsRivalRoom01`为BOSS，首次只有NPC/laser，既无敌人也无intro；原GetBossAssembly先建门，ApplyBossBoarding落地锁输入，StartAssembledBossIntro查不到intro即返回，无法进入phase2。Boss又依赖该NPC三次确认才生成，正常入口互相等待。现在GetBossAssembly在建门前按准确原生房名返回null，交回NPC确认；不依赖NPC已绑定或active、不传送或清锁兜底，普通BOSS继续集结。专测从房外经真实PlayerEnter和原installer中的实际Harmony patch进入，确认没有gate，再由真实Begin和StartPathMoving进入三次确认后的路径；另房名保门作为反例。集结后段、物理走位、门动画没有被夹具执行。

`fb33d295`先修了具名tick位置，但旧未执行fixture在Step门外直接调TickEnvironmentRequests，不能证明正常丢首包时仍重发。已移除该替身绕路；现在TickNpcBlockner经生成/加载门后调用既有请求tick，限定kind17，同时保其它kind的发送排队、重试和超时不被锁内入口推进。普通无参入口仍保原行为，nextRetryAt避免同帧重复重发。新夹具只从提取的真实TickEnvironment入口推进，保原门、主机队列、snapshot节拍和client retry调用，实收重发包交给主机原账本。其它kind先经真实dispatcher形成在途与pacer队列，锁内不推进，解锁后由原环境tick继续；没有手设Blockner phase或伪造ACK。

## 异房首次问候P2（已离线执行及限定独核）

Popper新增正常链：ObserveNetworkRooms首次远端入房→InvokeRemoteRoomEntered→原OnEntered.Entered→TalkDoerLite.PlayerEnteredRoom→First Speech，此时RemoteDriven=false。2026-11-15只读发行FSM再次核实：初态两个BoolTest→Wait for Player to Enter→playerEnteredRoom→First Speech，只有被动BeginConversation与DialogueBox，结束回Idle。被动Begin仍会关联本地主机并CloseTextBox其它NPC，故主机正在另一房对话时会被打断；无新增input锁、非永久锁。

修正就在现有具名Begin/Dialogue分支增加异房First Speech跳过；本房被动问候保留。夹具提取原生Start的Entered订阅、完整PlayerEnteredRoom、OnEntered的真实事件块及产品NativeRoomEntered.Invoke语句，用真实两个BoolTest和资产状态模型走首次问候；另一NPC会话先经真实Begin建立，随后检查关联、lease、CloseTextBox调用和UI/input未变。远端占房识别、RoomEntryScope物理隔离、OnEntered其它职责及文本渲染是明确边界，本票不重验这些通道，也不声称完整PlayMaker运行。移除此判断的负控须检出已有会话被影响；本房经真实PlayerEnter的被动问候仍须存在。

前三项真实缺陷（双prefix、对话输入门、inactive reset）及新增两项均保留记录；指定离线执行为正例148/0、16项负控全部契约检出，Popper已整票限定接受。当前main组合未新增验收勾选，Issue仍0/3（本轮+0），待最终完整编译和合并窄核。
