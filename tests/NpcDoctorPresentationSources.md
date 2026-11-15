# 医生个人治疗的远端呈现候选

2026-11-15，refs #1100，WIP PR1102。工作树 `etgm-npc-doctor-presentation-20261115`，原基线 `3333de2a`，医生首次冻结提交 `fcb1d1ac`。随后正常merge已fetch的 `origin/main 58073f0e`（包含用户指定的 `57676130`），形成 `9ae0b68f`，无冲突，当时保留主线 `0.301.0 / compat301`。`f5c2f420`仅修夹具SetActive参数名，产品源码与 `9ae0b68f` 相同；`dcb5827a`补原始结果。Popper独核后另修同进程重连补报，`92b1cb16`定向独立正控24/0、负控8/1且errors0；最终组合 `454280d2` 独立完整编译504源、0错误、102warning，见末节。`0x6B`由主线预留，`0x6A`属于Ox。旧独立完整编译、77项局部正控、四负控和两次首编译失败均保留。没有实机、声音或像素验收，未使用WINDOW。

## 原生来源

- Greet Dungeon FSM `-1129151603591680764`，Smash Dungeon FSM `-1844839129212747750`，SmashTent组件 `1219226720789040874`。Greet的Do状态原生调用tent的DoSmash，并将两医生个人mode设为完成；旁观呈现不调用这些动作、不写mode。
- `SmashTentController.HandleSmash`原生先移动本人、diagnose，后播放smash。实际资源 `drsmash_smash` 是28帧/8fps/Once，frame6 `grabbottle`隐藏桌瓶，frame24 `smash`直接Instantiate瓶子效果、在本人身上PlayFairyEffectOnActor、启动HandleHearts。输入、治疗、FSM和协程继续原生运行一次。
- clap结束后原生解除SuppressGlobalTransitions，Smash位移 `+1.375` 并重建原碰撞。IsProcessing在clap结束前已经清除，不能以它单独判断呈现完成。
- `GameActor.PlayFairyEffectOnActor/HandleFairyFlyEffect`在患者身上运行4.5秒轨迹，最后Despawn。发送实际sprite和相对患者的位置，旁观端跟随对应远端患者，不重算一套治疗轨迹、不执行ApplyHealing。
- 实际 `VFX_Bottle_Smash`动画 `bottle_smash` 是6帧/10fps/Once。600ms是动画时长，不是已证实的对象销毁时长：资产中的SpriteAnimatorKiller禁用，Once停在碎片末帧。候选保留实际捕获的末态，不把它当瞬时烟雾删除。
- `NPC_SmashTent_Room`资源 `525579722390602710` 在基础placedObjects放tent，spawnChance=1，无additionalObjectLayers。`Dungeon.Regenerate → DungeonData.Apply → RoomHandler.WriteRoomData/PlaceObjectsFromLayer → InstantiateObject/ConfigureOnPlacement`在生成完成之前实例化；无需轮询等进房生成。

## 最小呈现与生命周期

`EtgMultiplayerNpcDoctorPresentation.cs`包装HandleSmash迭代器，区分正常迭代完毕和Dispose中断；只替换HandleSmashEvent中两处效果创建调用以取得原返回对象。开始和瓶子生成立即发布，其余活动状态最多20Hz。正常Complete要等原协程结束且仙女退出；任何无包时长都不生成Complete。

旁观端只创建sprite及终态idle animator，不创建TalkDoer/FSM/AIActor/碰撞。原医生和桌瓶只遮renderer，真实active、位置、交互资格、付款、治疗和mode均不受远端包修改。终态携带实际桌瓶隐藏、碎片和Smash位置；两医生继续资源中的idle。已静核四个idle片段均4帧/6fps/Loop，未带动画事件或音频。

本人Interact前恢复原显示，持续优先依据真实TalkingPlayer关联、IsTalking、原生IsProcessing及已开始的本人服务。本人治疗开始后，本层该tent保留本人原生显示，结束后也不被别人的终态覆盖。仅交谈后拒绝服务则恢复旁观呈现。远端多人同时使用时，保持已选活动演出，结束后选其他活动来源；同批按slot选择。其他患者仙女各自显示，不要求同时显示重叠的两套医生身体。

接包先存最新状态，不扫描场景；Tick通过既有 `FloorAlreadyStandsHere(currentFloorDescriptor)` 后才扫描一次，包括已经实例化但inactive的对象。没有把尚在生成的空扫描结果缓存为本层完成。离房隐藏副本并解除遮罩，回房恢复最新状态。换层/会话清理由既有ClearNetworkRooms接入；不写存档或新账本。

断线将仍Active的呈现标Interrupted、去仙女，保留已观测的桌瓶/碎片/位置；不冒充原生正常结束、不回滚已治疗的血量，也不补播治疗。本端协程中断同样发布实际已运行副作用，不代原生解除输入锁。这里没有扩展此前缺少正常反例的锁修复。

## 收发与输入约束

使用既有floor envelope和 `Event / ReliableNoNagle`，没有第二套ACK、定时重试或协议账本。主机在普通HandleFloorReady第一次进入loadedFloor，以及既有恢复握手就绪路径补发本层最新呈现。同进程客户端实际重新获席后，在本层ready分支补报自己保留的最后状态；需要磁盘/主机checkpoint恢复的仍沿既有成功握手补报。补报递增序号并静音。新进程没有医生个人服务存档恢复，本候选只接收主机尚持有的本层呈现，不据此消耗或恢复本地治疗资格。

固定169字节：

| 字节位置 | 含义 |
| --- | --- |
| 0..3 | 既有Magic |
| 4 | `0x6B` |
| 5 | 患者slot，0..3 |
| 6 | 低两位Active=0/Complete=1/Interrupted=2；bit2为Replay；无其他位 |
| 7 | 既有ProtocolRevision |
| 8..11 | 非零uint序号 |
| 12..19 | tent PlayerStandPoint的世界X/Y |
| 20..23 | Greet/Smash idle clip索引各ushort，存index+1 |
| 24..168 | 五份各29字节的显示：int spriteId、visible/flipX/flipY三位、六个float（X/Y/Z/Height/ScaleX/ScaleY） |

五份依次为Greet、Smash、桌瓶、瓶子效果、仙女；只有仙女位置相对患者。副本关闭自动深度管理，使用源端实际Z；仙女原生AttachRenderer依患者深度，不能在副本上再按仙女自身Y调用UpdateZDepth。统一包入口校验固定长度、Magic/版本、slot/阶段/flags、非零序号、非负spriteId、有限浮点数。Read不重复校验。主机上行绑定connection的slot和originBinding；下行沿现有主机来源及floor/session门。按slot+tent坐标拒绝旧序号。

资产解析边界在本层生成完成后核tent坐标、各实际collection的sprite范围、两医生各自具名idle clip。未知tent或不匹配资源不创建显示；不添加理论坐标阈值、全局注册表或长期结果存储。来源按自然tent生命周期持有最后状态。

## 音频

瓶子frame0实际事件是 `Play_NPC_faerie_heal_01`。现有 `PostAuthoredAudio → CaptureAuthoredAudioEnemyOwner → AuthoredAudioObservationAdmitted`需要联网AIActor/敌人owner；瓶子没有AIActor。枪械入口仅接WPN/duck，impact入口需要个人弹体，均不承接该瓶子事件。原生本端声音不被截断或重放。

因此接收端只在这一次演出首次看见瓶子可见状态、且当前确实显示该演出时，读取本地BottleSmashVFX默认clip frame0的原事件名调用PostEvent一次。重复帧、离房回房、排队切换、Complete/Interrupted和Replay均不重新播放；没有新音频opcode。已核首态发布点，但没有首帧到达/像素可见或可听结果保证。20Hz不能证明逐帧呈现。

## 独立执行入口及边界

`test_npc_doctor_presentation.ps1`默认只执行正控；可单独选择Capture、LocalPriority、Fairy、NativeSideEffect四个负控。默认独占GUID Temp，无hash；使用完整两份产品源、真实Harmony、完整原生SmashTentController及原生GameActor两段仙女方法。异常独立记errors，负控必须compile0/test1/errors0且命中具名断言。前提失效保留断言并停止相应依赖场景，不将异常算检出。

协程由局部调度器推进；AIAnimator时间、动画事件、交谈进入、Unity对象、移动、血量/UI、网络和音频是明确替身。覆盖实际协程尾段、瓶子创建捕获、正常终态、来源中断、本人后续治疗、并行患者、晚加载/补发、资源边界与清理；不等于真实FSM/Unity/像素/声音/Steam执行。实现作者未执行runner或构建；以下为独立执行后的原始result/log只读核验，不扩大替身证据范围。

依赖适配只补外部呈现空方法，旧判据未改：`test_first_floor_seat_lifecycle.ps1`、`test_floor_readiness_product.ps1`、`test_recovery_handshake.ps1`、`test_recovery_completion.ps1`、`test_npc_gunsling_challenge.ps1`、`test_room_admission.ps1`、`test_challenge_rooms_offline.ps1`、`test_metal_skin_lifecycle.ps1`、`test_player_shot_lease.ps1`、`test_scarf_mesh_model.ps1`、`test_shrine_identity.ps1`、`test_ping_hud.ps1`及使用`extract_player_shot_admission.ps1`的PlayerShotAdmission夹具。列出依赖不表示授权或建议整套重跑；旧runner自身边界仍保留。

## 独立执行与首失败保留

本节已只读核对六份医生 `result.json`、相应 `compile.log/run.log` 及完整编译 `result.json`，未重跑、未改原始输出。下列目录均位于 `%TEMP%`。

| 候选/用例 | checks / failures / errors | compile / test | 原result状态 | mutationDetected | 输出目录 |
| --- | --- | --- | --- | --- | --- |
| `9ae0b68f` 首正控 | 未执行，三字段均null | 1 / null | ERROR | false | `etgm-npc-doctor-c0afe300e12d417abaed74523466a233` |
| `f5c2f420` 正控 | 77 / 0 / 0 | 0 / 0 | PASS_SCOPED | false | `etgm-npc-doctor-156000a118674259bcb607f460600d22` |
| `f5c2f420` Capture | 5 / 1 / 0 | 0 / 1 | FAIL | true | `etgm-npc-doctor-27252882a2df4594a9d888620cd70d7b` |
| `f5c2f420` LocalPriority | 64 / 4 / 0 | 0 / 1 | FAIL | true | `etgm-npc-doctor-1e93ce5be82542b88b1b139cc0dbed76` |
| `f5c2f420` Fairy | 64 / 9 / 0 | 0 / 1 | FAIL | true | `etgm-npc-doctor-493c2c36f2404233bcf1c8c548f6f9fc` |
| `f5c2f420` NativeSideEffect | 18 / 4 / 0 | 0 / 1 | FAIL | true | `etgm-npc-doctor-2b9c74dcaed041c8aa9dd63047481f86` |

首失败为 `SmashTentController.cs(120,43) CS1739`：抽取的原生 `SetActive(value: false)` 与夹具 `SetActive(bool active)` 参数名不符。`f5c2f420`只将夹具参数名改为value，保留首次ERROR/compile1/未执行，不将其改写成行为测试失败或通过。独立执行者报告该次outer1。

四负控的run.log分别命中 `native show emits doctor frame`、`local service takes doctor display priority while remote fairy continues`、`frame captures bottle hide smash and native fairy`、`observer causes no native healing bottle consumption FSM or input changes`。均为compile0/test1/errors0且mutationDetected=true；runner识别到预期失败后返回0，原result仍保留FAIL和test1。各负控在前提失败后停止相应依赖场景，故checks少于正控，不是漏跑后假报77项通过。

独立执行者报告正控及四负控exec外层均0；正控为脚本直接调用，调用后LASTEXITCODE为空，不能将该空值写成单独runner进程的exit0。result本身记录的是编译器和测试exe退出码，未记录exec外层字段。五个成功编译的局部运行各有一条CS0649（夹具manualPeer保持默认0）；未混入完整产品的警告计数。

完整编译绑定 `9ae0b68ffd4c14d20420bae889206db85981a9d2`：输出 `issue4-candidate-build-46b45f82963a49e89809afc0edee71dc`，result为503个源码、63个资源、18个引用，compile exit0、0错误诊断、102warning、stage=compiled、ok=true；独立执行者报告outer0。`f5c2f420`没有改产品源码，此处保留原构建归属，不冒称重新编译了该提交。

六份医生输出均确认 `GENERATED_INPUTS_AND_BINARIES_REMOVED_LOGS_RETAINED`，目录当前只留result和日志；完整编译scratch清理状态DELETED、residual为空，保留候选DLL与result。没有再次清理或重建旧scratch。本节仅建立原候选独立编译/局部机制证据，真实原生场景、音频、首帧/像素及跨进程收发仍未验；最终主线组合编译另见末节。

## Popper独核后的同进程重连返修

`dcb5827a`存在普通路径遗漏：`HandleParticipantHello`仅在process身份变化时置recoveryRequired；同进程离线结束原生协程后，本端留下Complete，主机仍留断线时Interrupted。旧夹具手调RepublishLocalDoctorPresentation只证明方法，不覆盖实际分席入口，因此旧77/0和四负控不能反证该缺陷。

最小产品改动只有 `EtgMultiplayerSession.cs` 和 `EtgMultiplayerFloors.cs`：合法SlotAssign首次从mySlot=0取得席位时清现有clientReadyAdvertisedEpoch/Floor；实际已站本层且ExplicitFloorRecoveryReady成立的发送分支，在非个人/主机checkpoint恢复时补报一次，再沿原逻辑记录ready。重复SlotAssign和周期FloorReady不重新补报；真正再次断线获席可再补一次。保原恢复握手接线和换层清理，不新增字段、协议、持久账本或重试循环。

两包不保证顺序：0x0C为Control/lane1，0x6B为Event/lane2，均ReliableNoNagle；Legacy按不同channel读，Sockets按不同lane发。保此窄接法的依据是实际接收门不依赖peer.loadedFloor，而不是假定ready先到。主机 `Identity.HandleParticipantHello → BuildSlotAssignment → BindPeerOrigin`先安装peer席位/origin后下发；客户端SlotAssign先写localOriginBinding、mySlot后才可能进入后续ready tick。`World.HandleWorldEnvelope`核epoch/wire/floor，`HandleClientWorldPacket`核已连接席位、recoveryRequired及主机全局recoveryReadiness，`HandleDoctorUplink`核slot/origin。普通同进程回接不置recoveryRequired、不重绑主机全局恢复namespace；`RecoveryBaselineReady`和两个IncomeDomainProvider的hosting分支不等待该peer FloorReady。因此在该具名路径，医生包先于FloorReady到达也可接收；不声称任意恢复门拒收或传输发送失败都有本轮新增补救。

`test_npc_doctor_presentation.ps1 -Case reconnect`单独运行新组，`-Case reconnect -Mutation Reconnect`仅移除真实ready分支的补报调用；原默认presentation组和四个旧负控保留，不安排重跑。新增 `NpcDoctorReconnectTests.cs`复用真实医生协程，离线期间继续至Complete；runner逐字抽取SlotAssign完整if块、TickExplicitFloor已在当前层的完整if块、完整ExplicitFloorRecoveryReady/HandleFloorReady，以及主机三个准入if块。用例包括正常获席、未ready暂不发送、重复席位/周期ready、第二次重连、磁盘/主机checkpoint恢复不提前补报、来源换层退役、无来源、主机倒序收到医生包、错误origin/恢复门、旁观静音且无治疗。

边界：没有执行完整HandlePacket/TickExplicitFloor外层、真实envelope/transport、主机全局恢复状态机或Steam；native readiness/layout、连接断开与交付、未涉及的路由协作者仍是替身。新组不手调Republish来满足目标断言。作者未编译或运行，新正控首编译失败、修后独立结果及最终组合完整编译见下，旧首失败及77/四负控结果不改写。

新增公共依赖仅补空入口/字段，旧断言不改：`test_first_floor_seat_lifecycle.ps1`、`test_floor_readiness_product.ps1`（及其RecoveryProbe消费者）、`test_floor_slot_assignment.ps1`、`test_ark_route.ps1`、`test_gunslinger_relay.ps1`、`test_player_shot_lease.ps1 -IdentityProbe`。列出用于最终整合排程，不要求重跑旧套。

`a75064fa`新reconnect首独立正控输出 `%TEMP%/etgm-npc-doctor-7218c17f6bbc410db4c4920b4838e2a4`：已只读核对result及compile.log，`Routing.cs(175,95) CS1513`缺闭括号，compileExit=1、status=ERROR，testExit/checks/failures/errors均null、mutationDetected=false；执行者报告实际outer1。scratch已清，原始result/编译日志保留，不能记为行为测试执行。原因是runner新增DoctorFixtureUplink包装后，末尾仍只有两个闭括号，未同时闭合方法、partial class和namespace。本次仅将该拼接尾部补为三个闭括号并更新此说明，不改产品条件或断言；修后未自跑、未编译，不声称已通过。

## `92b1cb16` 修后独立执行（已完成）

主代理独立执行 `tests/test_npc_doctor_presentation.ps1 -Case reconnect`：`etgm-npc-doctor-6a3610e4a5934c419585f5e8a70c9362`，`compileExit=0/testExit=0`，`checks=24/failures=0/errors=0`，result=`PASS_SCOPED`，scratch清理结果为 `GENERATED_INPUTS_AND_BINARIES_REMOVED_LOGS_RETAINED`。该组仍是离线局部夹具，不是Unity、Steam、真实envelope或像素/音频验收。

主代理独立执行 `-Case reconnect -Mutation Reconnect`：`etgm-npc-doctor-967217a0b1744be8af39214f4c5a82ea`，`compileExit=0/testExit=1`，`checks=8/failures=1/errors=0`，`mutationDetected=true`，命中 `same-process ready branch republishes retained doctor terminal exactly once`，result按负控保留 `FAIL`，scratch清理结果同上。一次较早因主代理误用workdir导致的CreateProcess OS267没有启动，不计入这次编译或行为结果；随后正确路径才得到上述有效负控结果。该负控不改产品验收结论。

这两组未重跑既有77项正控、四个旧负控或旧首失败。医生最终整合使用主线分配的compat305；CJ14/HCP14保持不变，主代理对合入组合的独立完整编译见末节。

两份result、run.log与compile.log均已只读核对；正控14warning，负控15warning，均无编译错误。执行者报告两次实际outer0；负控outer0是runner检出预期失败后的退出码，不改变test1/FAIL。两目录当前只留result与日志，没有再次清理旧输出。

主代理已转达Popper接受本次重连窄修及新24项正控、Reconnect负控的限定证据，产品无需再改；该独立静核结论不代最终主线组合编译或实机验收。

## 最终主线组合及独立完整编译

证据提交 `87e92ad6` 后正常merge指定main `67600025`，形成 `860337cd`，不rebase或重贴文件。仅两文件发生冲突：`EtgMultiplayerMod.LateUpdate`同时保留Gunsling的TickNpcGunslingTasks(true)和医生TickDoctorPresentation；`EtgMultiplayerNpcInteraction`同时保留两者安装调用及partial声明。主线Clone恢复、选角、取消加入、玩家网格和目标选择等变更随正常合并保留。随后正常merge当前fetch所见origin/main `07427114`，无冲突，保留#1108换主机与F9停止显式离会的源码、夹具及证据；医生产品语义没有追加修改。

版本只将主线 `0.304.0 / compat304` 升为分配给医生的 `0.305.0 / compat305`，CJ14/HCP14及wire255不变，不改Ox候选。该组合只做合并差异、待提交内容和提交后安全检查，没有作者编译/测试；旧503源构建及77/24局部结果仍绑定原候选，不能当本组合完整编译结果。

主代理随后独立完整编译冻结提交 `454280d2ecfab082b4677356b4d071b154846e25`，输出 `%TEMP%/issue4-candidate-build-00fdcd8799ee49a69c9893777228b937`。作者已只读核对原始result：sourceHead与该冻结一致，504个源码、18个引用、63个PNG资源，compiler exit0、0错误诊断、102warning，stage=compiled、ok=true；执行者报告实际outer0。scratch清理状态DELETED、residual为空、子进程EXITED，保留候选DLL及result。此次只补文档，不改变已编译产品或夹具、不再次合main、编译或运行。该结果只证明指定组合可编译，不扩为Unity、Steam、原生运行、像素/音频或部署验收；旧首失败和局部替身边界保留。

PR1102已正常合入 `d3fb5e94`；其父主线含玩家爆炸PR1105，同样曾分配305。合后 `ed495348` 统一为compat306/0.306.0，CJ14/HCP14保持。主代理对该实际组合另行完整编译：`%TEMP%/issue4-candidate-build-21e0b32ccf7f43ab9120230418c26403`，505源码、18引用、63PNG，compiler/outer0、0错误、103警告，scratch已清、当前DLL与最小结果保留。此结果绑定ed495348，不冒覆盖随后链反应/枪口焰PR1114。源码已合入、实机未验；原始失败与模型边界保持。
