# NPC 监牢钥匙392候选来源与执行边界

2026-11-15，关联[#1065](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1065)，隔离树 `etgm-npc-jail-key-20261115`，分支 `fix/npc-jail-key-20261115`，基线 `e1e97d57`。r2产品/专测`5f9af761`、14个共享fixture`19d7597c`、schema13增量`27909b91`分开提交。`ef113d3d`正常merge main `5bf9ea83`（含personal PR1066），`0ecd5674`再合 `a25bc9bf`（含武器PR1062）；没有rebase或整文件覆盖。最终产品`05efa8f1`使用compat296/0.296.0、ClientJournal13（兼容旧12）、HostCheckpoint14，wire255保留。Dewey已独立完成r2正控/四负控、最终完整编译/schema/个人来源组合正控，分别记下文，旧结果不重跑。实现者未编译、执行专测或游戏、部署、推送；未使用WINDOW，不将局部离线执行称为实机验收。

## 修改范围和正常链

- `EtgMultiplayerPickupState.cs`：392属于kind4，`extra[0]`保存来源层；`uses`仍为0，避免走散弹队友补弹语义。网络/存盘共用的Decode边界校验该字段。
- `EtgMultiplayerPickups.cs`：安装392及原生Pickup hooks；host在首次原生Pickup前登记个人来源，复用个人副本、owner、claim/outcome/grants；client拒绝无归属的本地再生原物。授权owner领取392需近距或本人已离开钥匙房；仍检查玩家状态、当前层和位置消息时效。392 claim携本人副本实际坐标，host更新对应owner条目后判近/离房。旧层终包完成并ACK而不发钥匙，未来层留在现有outcome表等待；已知392副本不被host旧位置拖回坑边。
- `EtgMultiplayerWorldLoot.cs`：kind4复制保持原物；无Debris重建调用原生DropLogic设forceExtant，原生Pickup后以真实additionalItems持有判成功；禁用392组件防止延迟Start重新加描边。正在掉坑销毁的原物不再登记。
- `EtgMultiplayerNpcJailKey.cs`：替换原生掉坑再生入口，沿用同一netId、owner和带来源层的state，复用CreateOwnedSharedPickup；不是新增领取账本。本人原生Interact成功消耗钥匙/开锁后调用现有PersistClientRecovery。
- `EtgMultiplayerNpcJailRecovery.cs`、`RecoveryJournal.cs`、`RecoveryCommit.cs`、`RecoveryState.cs`：ClientJournal尾部保存持有数量、已开稳定锁ID、具名真旗及NPC的FSM/位置/currentMode/talked/hasTalked。只在同层RestoreClientJournalTransaction安装；复用created失败清理和grants去重。预加载ApplyRecoveryInventory与跨层不安装392。锁恢复仅本地ForceUnlock，正常门Update负责物理开门，不广播救援事件。

## 原生来源、拾取和坑洞

反编译根为游戏安装目录下 `multiplayer_mod/decompiled`。

| 原生位置 | 已核事实 |
| --- | --- |
| `InteractableLock.cs` Awake/Start | NPC_JAIL加入AllLocks；生成结束后按JailCellKeyId把原物交给DistributeComplexSecretPuzzleItems，最终挂敌人AdditionalSimpleItemDrops。 |
| `AIActor.cs` 掉落段，约2720行 | 普通392走SpawnManager.SpawnDebris；只有415/416有LootEngine特殊分支。不能以LootEngine hook代替392首次来源。 |
| `NPCCellKeyItem.cs:33` Update | 玩家离开钥匙房间后对BestActivePlayer自动Pickup，可能早于1Hz sweep；没有三格距离条件。只新增kind4会漏掉这一入口。 |
| `NPCCellKeyItem.cs:88` DropLogic及94行Pickup | DropLogic设置forceExtant并清picked；Pickup隐藏刚体/render、处理图鉴，再AcquirePuzzleItem；无Debris且未forceExtant会额外Instantiate隐藏原物。成功须看additionalItems，不能把调用返回当成功。 |
| `PlayerController.cs:5161` AcquirePuzzleItem | 挂到GunPivot，移除描边，加入additionalItems。恢复直接走此方法，不重跑首次Pickup图鉴/提示。 |
| `PlayerController.cs:8632` ClearPerLevelData | 原生跨层销毁并清空additionalItems；旧层恢复不能反向补392。 |
| `DebrisObject.cs` MaybeRespawnIfImportant | 掉坑按DB原物在BestActivePlayer附近重建；原对象随后销毁。默认路径不保联机netId/owner；client个人位置也不保证等于host隐藏副本的位置。 |
| `NPCCellKeyItem.cs:22` Start | 无条件加描边，只有小地图图标受picked约束。只设置picked不足以阻止恢复后一帧表现回生。 |

资源 `EtG_Data/StreamingAssets/Assets/shared_auto_*` 中已核：CellKey pickupId392（pathId `-6603228678444634660`）的RespawnsIfPitfall/PersistsOnDeath均为1；JailDoor锁 `3701141757770132219` 使用392，门 `7081452773693118157` 为单锁且自动开门。

远房容许以392个人owner为前提；HandlePickupClaim先确认owner，ClaimIsInReach保普通三格范围，392超距仅当remote与钥匙均能解析房间且两房不同才允许。同房远处拒绝。未改普通物品距离规则，不把NPC_JAIL加入共享DoorLock广播。client本地敌人隔离/无奖不是另一条可依赖的392来源。

host的外人副本在TrackPickup中SetActive(false)，client本人副本仍参与原生坑洞处理，故client重生位置与host隐藏副本确会分叉。仅按host旧坐标可错误拒绝同房掉坑后回到本人身边的钥匙；不是无限距离的依据。现有24字节claim通过BuildPickupControl→BuildPacket(Vector3.zero)，8..11覆盖netId，12..15/16..19原先都是0。现在仅392填实际副本x/y，其他物品保持0；host确认owner并校验有限坐标后设置entry.position并AlignSharedPickup，使隐藏transform与后续快照同源，然后执行正常近/离房判据。复用原claim重发和outcome去重，不增加领取账本或独立消息；新语义须由主线升compat。房间解析依赖已有remote.netPos和当前生成布局，不把未解析房视为已离房。

## 消耗、旗与FSM恢复顺序

原生Interact先向该房间发送npcCellUnlocked，再销毁/移除本人392，设置IsLocked=false；ForceUnlock没有该房间事件，也不消耗钥匙。反编译中未找到NPC给该锁OnUnlocked追加救援事件的订阅。InteractableDoorController.Update等锁与动画结束后执行Open并关闭门刚体。

稳定锁ID复用DoorIdFor/ComputeDoorId的房间基准格、位置、类别、模式，不另建ID算法。只对保存且当前仍锁住的同层锁恢复NPC；同player短断线已有开锁/NPC对话保持，不重置当前对话。

保存实际 `GameStatsManager.Instance.m_flags` 中的真旗，不调用GetFlag采host生成覆盖值，不把所有旗扩成通用快照。恢复只补缺失真旗，不清假、不调用GameStatsManager.Save。名单来自下面原生救援/首次对话动作：

| NPC | 保存的具名旗 |
| --- | --- |
| Frifle | FRIFLE_ACTIVE_IN_FOYER=35051 |
| Lost Adventurer | LOST_ADVENTURER_RESCUED_FROM_CELL=24501 |
| Jellyfish / Beetle | SHOP_GOOP_ACTIVE=45400 / SHOP_HAS_MET_BEETLE=45602 |
| Ox/Cadence监牢 | META_SHOP_ACTIVE_IN_FOYER=40005 |
| Key / Blank / Curse | SHOP_KEY_ACTIVE=45300 / SHOP_BLANK_ACTIVE=45100 / SHOP_CURSE_ACTIVE=45200 |
| Gunsling King | GUNSLING_KING_RESCUED_FROM_CELL=27501、GUNSLING_KING_ACTIVE_IN_FOYER=27505 |
| Ledge Goblin | LEDGEGOBLIN_ACTIVE_IN_FOYER=28501、COMPLETED_FIRST/SECOND/THIRD_DUNGEON=28505/28515/28525 |
| Vampire | VAMPIRE_RELEASED=59501 |
| Synergrace | SYNERGRACE_UNLOCKED=58001；不补EVER_SPOKEN/EVER_PAID |

`shared_auto_002` 的Ledge dungeon FSM `-5605076864468643732`：npcCellUnlocked走Core Switch2并推进完成旗；Start的Core Switch3按完成旗选择下一轮currentMode。恢复必须保原mode，直接进入Standing Around，不重发事件或Core Switch3。首次Ledge `6894394231780177216` 的talked及Lost `2638690867526788320` 的hasTalked也保存。

**Synergrace具体漏链已补**：`shared_auto_001` Jail FSM `7957107530356943009` 没有npcCellUnlocked全局转换；不能只按该事件筛选。额外限定NPC_Synergrace对象的Jail FSM。其首次救援对话在Set Bool And Flag写58001；开门未交谈时快照不能凭空置真。Location Check `6293427282026972726` 延迟0.5秒后按58001选择Jail/Dungeon。

Vampire Location Check `-8905005284155649557` 的Set Jail FSM Active除EnableFSM外还Deactivate子物体 `7960205301371841151`；只改enabled会漏表现。恢复对已保存Jail FSM调用原生选择器的该终态，再停用选择器/其它分支，恢复变量，进入Idle。该终态无后续转换，EnableFSM/ActivateGameObject的resetOnExit均为false，没有TestSaveFlag、SetSaveFlag或救援事件。

只读核已安装PlayMaker.dll：SetState→SwitchState→EnterState立即执行原生OnEnter；OnDisable→Stop在RestartOnEnable=true时调用StopAndReset退出并清当前态。上述选择器终态动作不因退出回滚。

**远房inactive缺口已修订，r1不覆盖**：原RoomHandler.GetComponentsAbsoluteInRoom只枚举active对象；现在Capture/Restore用Resources.FindObjectsOfTypeAll，仅匹配有效且等于当前Dungeon.gameObject.scene、已开锁房间中的原具名FSM，排除DB/prefab和其他scene。inactive hierarchy不主动激活；给命中的当前恢复对象挂NpcJailRestoredFsm，停用Location Check/其他分支，保存本次mode/talked/hasTalked等待目标FSM实际启用。

该组件仅做首次安装。OnEnable后若原Fsm.Started仍false，等原PlayMakerFSM.Start postfix再装；已Started则OnEnable postfix装。安装设置applied=true、仅该恢复目标的RestartOnEnable=false，再执行已核选择器终态、恢复变量并选Idle/Standing Around。**以后房间re-enable不再SetState/强Idle，不再重放选择器终态**：原Stop保留ActiveState，原OnEnable清Finished后直接续当前动作，后续RESTART等原生事件仍正常处理。Capture在applied前使用暂存值，安装后始终读取FSM实际变量，包括inactive时的真实更新；不存在每次返回都回退旧快照的OnDisable保存/重装逻辑。

Vanish范围静核：shared_auto_001/002中本候选14个监牢FSM（npcCellUnlocked匹配加Synergrace具名Jail）无Vanish/DestroySelf动作；加载的shared_auto_001/002与brave_resources_001已见相应动作属于Truth Knower、Shortcut Sherpa、Rat等非本候选FSM。原Vanish.DoVanish先注销交互、关闭碰撞，随后动画结束或直接Destroy(gameObject)，不是仅SetActive(false)。恢复绑定不查找/重生已销毁对象，不激活隐藏hierarchy，后续启用也不强Idle，因此不重入消失/奖励动作。专测仅证明替身生命周期中当前态不重入、销毁对象不回捕，不冒称执行了原生Vanish或涵盖所有NPC离场机制。

`GenerationAuthority`/`CheckpointGenerationContext`当前只覆盖GetFlag读值，不改m_flags。Dungeon.FloorReached关闭生成读覆盖，然后IsGenerating=false；ClientJournal恢复等world-ready/跟随层就绪。因此不能假定写回旗一定早于NPC选择FSM，本候选显式恢复保存的分支。

## 保存兼容与主线集成

不占用RecoveryInventory.flags；其0x40/0x80继续归Ox。ClientJournal保留原字段顺序，只附加独立尾块。没有尾块的旧v12读为jail=null，表示未知，不推断0持有、不清来源或解锁；现有文件封装保留，并允许kind2旧v12读取。

schema增量已把ClientJournalFormat改为13；UnpackRecoveryFile沿用r2中仅kind2追加接受旧12的条件，其他kind、长度、magic、保留位和完整性逻辑未变。DecodeClientJournal无尾仍为jail=null，不推断零持有。没有引入通用schema框架。schema提交未改compat/PluginVersion；合main后保留HostCheckpointFormat14及shortcut字段。已执行r2仍属于写12的旧候选，不能作为新13交付证据。

现役断言同步范围：NpcInteractionNativeIlTests改client13；RecoverySaveSlotNativeIlTests改client13/host14；test_npc_gun_payment的client-version负控改13→12，并更新其实际编译消费者NpcContributionTests/NpcHostJournalTests的client13断言。NpcContributionTests截断输入改为越过新增空尾presence字节后截断原body，避免把合法旧无尾误当损坏。历史income审计、旧非现役脚本及Ox冻结版本断言未动。

合并仅两处文本冲突：NpcHostJournalTests同时保main的host14与本侧client13；test_npc_gun_payment同时保host14→13、client13→12及main新增shortcut负控。产品文件自动合并后逐处静核：Ark reset仍先于个人来源，个人来源仍先于392普通个人世界物品分发；ground sweep保personal排除；MinusOne位16及~31/还原行为、Ox捕获/恢复、接力源与HCP14均保留。原14fixture与personal依赖增量没有文本冲突，均保留。新交叉编译依赖只做三处窄补：NpcJailKeyTests明确无personal来源边界；NpcPersonalRewardTests增加空392类型；新合入NpcGunslingRecoveryTests增加空392类型及常量。后两套没有执行392专测的替身路径，不据此声称已编译或测试通过。

后续武器main `a25bc9bf`合并无文本冲突。StatsWire的20项/108B/104B布局与蓄力倍率、反射资格0x40的采集/恢复/反射后保留、对应武器测试与runner均原样保留；对该main的差异只来自392候选及明确296版本分配。295已由武器PR1062使用，因此392组合候选使用296。最终499源完整编译、schema三项19/0及个人来源477/0正控已独立完成；schema19/0随后发现嵌套交易替身缺陷，不能作为完整合法旧12交易块兼读证据，修订见下文。产品源码未变，不重跑完整构建或r2四负控，不把历史武器/main结果算成本候选结果。

现有周期PersistClientRecovery仍是对话后真旗/变量的持久化入口；Interact postfix补即时消耗/锁快照。原生SetFlag不等于写磁盘，本实现也未另加Save。最后一次成功journal之后尚未落盘的对话不是已恢复证据。

## 专测入口和执行边界

`tests/test_npc_jail_key.ps1` 从SourceDirectory提取当前产品kind/codec、来源登记、个人副本、SendPickupClaim/BuildPickupControl/BuildPacket/WritePacketHeader/AlignSharedPickup及claim/remove/outcome、CaptureClientJournal及完整journal/inventory codec、文件封装、RestoreClientJournalTransaction/cleanup和真实DoorIdFor/ComputeDoorId；复制两个392产品partial。读取实际NPCCellKeyItem、原生Acquire/ClearPerLevelData、Lock.Interact/ForceUnlock、Debris.MaybeRespawnIfImportant和门Update/Open；Harmony作用于夹具内的这些原生方法。

Unity对象/场景/物理/资源实例化、PlayMaker执行引擎、网络收发、普通装备安装、NPC贡献/收入payload和外层恢复管理由明确替身控制。FSM替身重现已核事件推进、mode选择、enabled/active hierarchy、scene筛选、Start/RestartOnEnable及Vampire子物体显隐；房内枚举现在排除inactive层级，不再无条件返回房内列表。它不证明真实Unity生成、PlayMaker延迟帧序或真实存盘成功。r2的old-journal曾用当前空尾块去掉presence字节构造旧形状；schema增量改从基线`e1e97d57b67147c359358628a063e949e87890ed`实际提取EncodeClientJournal、PackRecoveryFile及ClientJournalFormat，只重命名这三个符号以并存。旧编码器直接产生无尾payload和真12头，当前13读取；NPC交易嵌套边界的后续修正如下，其他明确替身仍保留，不称为历史玩家存档样本。

r2有20个命名case；新增真实client掉坑→claim实包（非零x/y）→host来源承接→近距判定→原生领取，以及inactive捕获/首次激活/后续当前态与三个变量真实更新保留/销毁不回捕。原reach中单改remote坐标却声称pitfall成功的断言已改成同房远处拒绝，离房允许和近距允许独立保留；旧r1覆盖绿不能证明这两处修订。r2独立正控20case/69check/0fail；新反例仅在上述夹具边界内成立，不代真实Unity/PlayMaker执行。

schema增量当前总22个case；`-SchemaOnly`仅选择old-journal、journal13-roundtrip、journal-format-boundary三项，不安装Harmony hooks或运行r2来源/FSM案例，不接受同时指定r2 Mutation。旧实际三项19检查零失败/infra0保留，但Erdos确认其手写NpcTradeCodec.WriteJournal写长度0、ReadJournal接受0；产品ReadJournal要求长度至少4，合法空交易须由NpcTradeCodec.Empty()编码。因此旧19/0仅是该替身边界下结果，不证明真实合法嵌套交易日志兼读。

本次仅修NpcJailKeyTests、runner及本来源说明：移除嵌套手写NpcTradeCodec，runner直接复制候选完整src/NpcTradeLedger.cs参与夹具编译，CaptureLocalNpcTrades明确返回真实Empty()。真实WriteJournal/ReadJournal/Decode/ValidateOwner由原产品journal调用链执行；该文件及其类型自足，不需要引入NpcTradeWire。只读对比基线e1e与当前候选的NpcTradeLedger.cs无差异。原19条判据全部保留，另在旧12及新13回环各确认解出的nested至少4字节、真实Decode接受且为空；DecodeClientJournal原本已调用真实ValidateOwner。这是空交易场景，不声称验证非空交易流程。

修订后Dewey仅执行`-SchemaOnly`三case，21检查/0失败/infra0，compile/test/runner均0、47警告。报告tradeCodecSource指完整真实NpcTradeLedger，schemaOnly/legacySourceRevision明确。Erdos窄核接受实际旧writer加合法空nested，非历史玩家磁盘存档或非空交易流程。旧19/0及result/run.log保留；产品未改，未重复完整build、个人正控或r2四负控。

最终05efa8f1独立执行及主线回读结果：

| 范围 | 实际结果 | 独占TEMP输出 |
| --- | --- | --- |
| 全部产品编译 | 499源/18引用/63PNG，0错/102警告，compiler/runner0 | `issue4-candidate-build-4f81badccb79496394caae607bbdfaf4` |
| SchemaOnly旧替身边界 | 3case/19项/0失败/infra0，compile/test/runner0，47警告；旧writer来自e1e97d57，但nested交易长度0不符合真实codec，保有限证据 | `etgm-npc-jail-key-tests-5099639ca452498680bcb0f40aabd74c` |
| SchemaOnly真实空nested修订 | 2904d19e加本次测试WIP，3case/21项/0失败/infra0，compile/test/runner0、47警告；旧writer及完整交易codec执行 | `etgm-npc-jail-key-tests-6d2e23fff53f4cadb34d9f383958da1e` |
| 个人来源组合正控 | 477项/0失败/errors0，compile/test/runner0，44警告，mutation=none；392为此套范围外依赖 | `etgm-npc-personal-check-f3f2ddbf47b549318fccb87f1a12ba01` |

上述四处scratch已清，保候选DLL与轻量result/日志；未启动游戏、部署或写原生存档。个人正控只核最新Filter/WorldLoot共存，不冒称重跑392全套。

本轮已完成的执行入口（留作来源记录，不要求重跑）：

```powershell
pwsh -NoProfile -NonInteractive -File tests/test_npc_jail_key.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-20261115'
```

同入口`-Mutation Source`关闭真实产品首次来源登记接线；`-Mutation Restore`关闭事务的392恢复接线；`-Mutation Reach`回退为392超距无条件允许；`-Mutation Activation`关闭本次FSM实际启用安装入口。四者是产品接口负控，**不是历史修前源码**；本轮均compile0/infra0、test1，命中指定行为失败，result.json的negativeControl.confirmed均为true。

runner生成全新独占TEMP `etgm-npc-jail-key-tests-<guid>`，输出compile/run日志及result.json，等待每秒轮询、15秒报状态；编译错误单列，不记行为红。结束检查绝对scratch归属、祖先/后代重解析点、进程和使用者，只删除本轮scratch；保日志/结果。没有新增哈希或旧产物清理。实现者本轮无运行产物可清。

r2独立实测结果（五轮均20case、45warning、0编译错误、infra0；cleanup均REMOVED_SCRATCH）：

| 轮次 | case/check/fail | compile/test | 结果路径 |
| --- | --- | --- | --- |
| r2 None | 20/69/0 | 0/0 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-7bc06216715d44e5acb645512652c17c\result.json` |
| r2 Source | 20/69/5 | 0/1 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-ddc48ff0ba95437f8dfb3f10524fac09\result.json` |
| r2 Restore | 20/69/20 | 0/1 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-c4c829144b73418888b29b584c4b5f78\result.json` |
| r2 Reach | 20/69/3 | 0/1 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-8f31a42f28594832bc5b6fd114050faf\result.json` |
| r2 Activation | 20/69/7 | 0/1 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-1e17418c48c048a28fd380e3500d1bee\result.json` |

各目录同级run.log保存具体检查结果。result.json记录compileExit/testExit，未单列runnerExit；这里不把推断的外层进程退出码写成读取事实。负控对应源码入口的行为失败，不记为基础设施阻断。原始结果未修改，本轮未重跑。

首次编译阻断及独立r1旧结果保留（已只读核result.json；r1三轮均47warning、infra0、scratch清，首次阻断另列）：

| 轮次 | case/check/fail | compile/test/runner | 结果路径 |
| --- | --- | --- | --- |
| 首次提取阻断 | 未起test | 1/未起/1 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-cb02225c64074941a83551066148f1f8\result.json`；CS1738两处，0warning，保为非行为红 |
| r1 None | 18/52/0 | 0/0/0 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-4a2c172628e045229ffafa12eec097c4\result.json` |
| r1 Source | 18/52/5 | 0/1/1 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-5d8420d2306347b895cc7ad9b99323fd\result.json` |
| r1 Restore | 18/52/13 | 0/1/1 | `C:\Users\admin\AppData\Local\Temp\etgm-npc-jail-key-tests-77580007bd964064a84393821fbf6888\result.json` |

r1不覆盖同房远距正确性、inactive scene捕获或后续OnEnable不重入原状态。旧日志/结果未修改，也未重跑。

## 共享fixture消费者清单（独立变更组，未跑）

下表14个fixture文件已补最小无392类型/空场景接线，与产品及392专测分开审查。非392场景Capture返回null，尾块写/读false；意外进入392领取则明确NotSupportedException，不伪造成功。未运行这些入口，不据此声称编译或392专测通过，不重跑旧hash runner。以下为实际提取关系：

| runner / fixture | 新依赖 |
| --- | --- |
| test_heart_coin_conversion / HeartCoinConversionTests | NPCCellKeyItem的IsBeingDestroyed/DropLogic/enabled；PlayerController.additionalItems空集合。 |
| test_coin_pickup_entry / CoinPickupEntryTests；test_sell_creep_drop / SellCreepDropTests | Filter新增NPCCellKeyItem.IsBeingDestroyed及CapturePickupState/RegisterPersonalWorldLoot空场景边界。 |
| test_rainbow_loot / RainbowLootTests | NPCCellKeyItem.IsBeingDestroyed、NpcJailKeyId、myFloor；已有hostFloorCounter/IsClient。 |
| test_metronome_recovery / MetronomeRecoveryTests | NPCCellKeyItem、NpcJailKeyId；当前已具备Instance/IsClient/两floor字段。 |
| test_equipment_state_primitives / EquipmentStatePrimitiveTests | NPCCellKeyItem、NpcJailKeyId、Instance/IsClient/myFloor/hostFloorCounter空场景；旧hash入口不运行。 |
| test_gun_soul_pile / GunSoulPileTests；test_pedestal / PedestalTests | EquipmentKind或HandlePickupSpawn新增NPCCellKeyItem类型。 |
| test_npc_muncher_recovery / NpcMuncherRecoveryTests | DecodePickupState需要NpcJailKeyId。 |
| test_npc_ox_recovery / NpcOxRecoveryTests | NpcJailKeyId及RestoreNpcJailRecovery空场景；Ox冻结结果不重跑。 |
| test_recovery_journal_income、test_recovery_floor_receipt、verify_recovery_journal_spans / RecoveryJournalIncomeTests | ClientRecoveryJournal新增NpcJailRecovery类型及Capture/Write/Read空场景；写false/readfalse保无392语义。前两入口复制完整RecoveryCommit，RecoveryCommitFixture还需RestoreNpcJailRecovery空方法。 |
| test_recovery_save_slot / RecoverySaveSlotTests | 同上journal空场景类型/Capture/Write/Read。 |
| test_npc_gun_payment -Contributions / NpcGunPaymentTests | NPC_CONTRIBUTIONS下journal类型及Write/Read空场景，不需要伪造392捕获。 |

test_recovery_completion和verify_recovery_completion_spans只提取CopyRecoveryVitals/RecoveryVitalsSame，未引入392事务调用；audit_consumable_pickup_vfx/audit_demon_face_water是文本审计，不能与上述编译消费者混计。

NpcTurboRecoveryTests仅提取CaptureRecoveryInventory/ApplyRecoveryInventory及库存codec，已有CaptureNpcOxItems空方法，本次392不进入该捕获链，无需新接线。合入main `5bf9ea83`/compat294后保任务枪IsMinusOneGun、pickup flags位16与~31校验及shortcut Host格式14。392专测Gun替身已补默认false的IsMinusOneGun字段供组合后的实际capture使用，不代表已编译组合候选。

Ox下一线索仅保留：首次415本地Pickup动态把416挂AI掉落；client敌人无奖且415/416没有EquipmentKind/Pickup入口。需另核guest个人旗决定的来源，不复制host任务/全队奖旗。本392候选未处理该链，不改Ox冻结代码或结论。
