# 医生个人治疗的远端呈现候选

2026-11-15，临时关联 refs #10。工作树 `etgm-npc-doctor-presentation-20261115`，原基线 `3333de2a`，医生冻结提交 `fcb1d1ac`。随后正常merge已fetch的 `origin/main 58073f0e`（包含用户指定的 `57676130`），无冲突，保留主线 `0.301.0 / compat301`，不自增版本。`0x6B`由主线预留，`0x6A`属于Ox。以下是源码与资产静核及待独立执行的候选说明，没有编译、测试、实机、声音或像素通过结果，未使用WINDOW。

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

使用既有floor envelope和 `Event / ReliableNoNagle`，没有第二套ACK、定时重试或协议账本。主机在普通HandleFloorReady第一次进入loadedFloor，以及既有恢复握手就绪路径补发本层最新呈现。同进程客户端恢复握手成功后补报自己保留的最后状态；补报递增序号并静音。新进程没有医生个人服务存档恢复，本候选只接收主机尚持有的本层呈现，不据此消耗或恢复本地治疗资格。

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

协程由局部调度器推进；AIAnimator时间、动画事件、交谈进入、Unity对象、移动、血量/UI、网络和音频是明确替身。覆盖实际协程尾段、瓶子创建捕获、正常终态、来源中断、本人后续治疗、并行患者、晚加载/补发、资源边界与清理；不等于真实FSM/Unity/像素/声音/Steam执行。未运行此runner、未编译全产品，不存在可报的通过计数。

依赖适配只补外部呈现空方法，旧判据未改：`test_first_floor_seat_lifecycle.ps1`、`test_floor_readiness_product.ps1`、`test_recovery_handshake.ps1`、`test_recovery_completion.ps1`、`test_npc_gunsling_challenge.ps1`、`test_room_admission.ps1`、`test_challenge_rooms_offline.ps1`、`test_metal_skin_lifecycle.ps1`、`test_player_shot_lease.ps1`、`test_scarf_mesh_model.ps1`、`test_shrine_identity.ps1`、`test_ping_hud.ps1`及使用`extract_player_shot_admission.ps1`的PlayerShotAdmission夹具。列出依赖不表示授权或建议整套重跑；旧runner自身边界仍保留。
