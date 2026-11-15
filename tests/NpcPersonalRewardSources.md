# NPC个人服务奖励来源与验证边界

关联[#1059](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1059)，父项#10。候选原基线`5dbbe2e3`，分支`fix/npc-personal-rewards-20261115`；现已正常合入截至`8baec164`的main（含Gunsling合并`93d2ec17`及后续文档），最终wire255/compat294/0.294.0。Erdos已接受冻结产品、r3、main合入及20个依赖夹具限定范围，无必修阻断；Dewey最终完整编译、个人/Ark/Truth最小正控已完成，详见末节。实现作者未自行执行编译或测试。静核接受不等于Glitch后续传播或真实副作用已运行验证。

## 具名来源

源码入口位于[EtgMultiplayerNpcPersonalRewards.cs](../src/EtgMultiplayerNpcPersonalRewards.cs)，由[NpcInteraction](../src/EtgMultiplayerNpcInteraction.cs)安装。下表列的是实际筛选条件，不是对同物品ID的全局豁免。

| 来源 | 原生入口及参数 | 当前来源链 |
| --- | --- | --- |
| Synergrace | `SynergraceGiveSelectedPickup.OnEnter`，对话者`TalkingPlayer`，`RewardManager.Synergy_Chest` | `NpcSynergraceSpawnChest → Chest.Spawn → Instantiate`后标记箱；原生解锁及`forceContentIds`保留。失败时原`TryGivePrefabToPlayer`分支未替换。 |
| Winchester | `ArtfulDodgerRoomController.HandleReward`迭代器，`gamePlayingPlayer`，原调用`ForceNoMimic=true` | `NpcDodgerSpawnChest`仅设置生成期间来源，原箱模板、付款、奖励与随机选择仍由原生执行。 |
| Blacksmith | Owner为`NPC_Blacksmith`或`(Clone)`；`SpecifyPickup`、303、`OffsetFromTalkDoer` | `NpcBlacksmithSpawnItem → LootEngine.SpawnItem → SpawnInternal`，在枪掉落观察或地面扫描前标记。原生领取303的子类效果继续执行。 |
| Doctor Robot | Owner为`NPC_Doctor_Greet`或`(Clone)`；`Dungeon FSM / Empty Bottle`；`SpecifyPickup`、558、`GiveToPlayer` | `NpcPersonalGivePrefab → TryGivePrefabToPlayer`；有空栏仍原生入包，满active栏经`SpewLoot(single)`产生本人可领的debris。 |
| Lost Adventurer | Owner为`NPC_LostAdventurer`或`(Clone)`；`Dungeon FSM / Gift`；`DaveStyleFloorReward`、`GiveToPlayer` | 与医生共用具名调用包装，物品仍由原生楼层奖励选择；满栏落地保来源，Rainbow时原生纸条分支保留。 |

前置FSM独核定位Blacksmith为`-3872438279788387988`的states25/56/78；当前产品不按FSM数字硬编码。Doctor/Lost条件来自前置`remaining-service-states.json`核查；本轮文档核查未在安装树或当前main工作树找到该生成文件，因此不把这些资源参数描述为本轮重新抽取的证据。runner执行具名参数下的原生`SpawnPickup.OnEnter`，不实际加载FSM资源。

## Manservantes具名遗漏候选（refs #1073）

本增量关联[#1073](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1073)，父项#10，基线`a25bc9bf`，冻结源`17b5abd5`，分支`fix/npc-manservantes-reward-20261115`；独立于已合PR1066/#1059的范围与旧结果。直接只读解析现役`shared_auto_001`确认Owner为`NPC_Manservantes`（GameObject `-2021715971361501966`），`Dungeon FSM -1494507222154087784`，`Reward`状态5经FINISHED进入`Gift and End`状态6；首个启用动作SpawnPickup的mode=2（DaveStyleFloorReward）、spawnLocation=0（GiveToPlayer）。后续15金币的原倍率处理、GiveConsumable和完成状态动作保留。

原奖励由当前TalkingPlayer领取，不能改成原付款者。满active栏时`TryGivePrefabToPlayer → SpewLoot(single)`留下尚未领取的装备；此前具名过滤只含Doctor/Lost，主机扫描将其当普通世界奖励给其它席重掷。候选仅在`NpcPersonalGivePrefab`增加`NPC_Manservantes[/Clone] / Dungeon FSM / Gift and End / DaveStyleFloorReward / GiveToPlayer`，复用现有生成作用域、对象来源标记、扫描排除和本人领取；领取后原生Active Drop仍走分享。没有新增wire字段、schema、账本或公共hook，不按物品ID豁免；最终正常接入武器PR1070后使用compat298/0.298.0，wire255/CJ13/HCP14保持。

定向入口为`test_npc_personal_rewards.ps1 -Case manservantes`，仍需原GameDirectory与DecompiledRoot。只选择新Manservantes用例；不传Case或传all仍执行原总套，不自动加跑本组或7个变异。`-SourceRevision a25bc9bf`（同义`-MainSourceRevision`）只换产品源码，保留当前fixture；独立执行时旧产品应编译成功，以具名来源/扫描断言报FAIL且errors=0，不能用编译失败或异常代替检出。新旧两次均使用runner默认GUID独占TEMP目录，不由外层传绝对OutputDirectory；原安全清理与日志保留合同不变。

用例覆盖host/client角色、Owner原名/Clone、有空栏/满active栏、对话者更换、扫描前来源、旧对话者拒领、原生丢出旧active腾位、本人领取及领取后Active Drop克隆/分享；同一奖励的Owner/FSM/state/mode/location及非本地talker不匹配保持旧路由，Rainbow保原生纸条。满栏使用原生TryGive/Pickup填入已领物，腾位也调用原生Drop；前提断言失败后停止依赖该结果的case，不继续对缺失/未持有物操作，不捕获任意异常为通过。

执行主体抽取原生OnEnter、TryGive、SpewLoot、Active Pickup/Drop/CopyStateFrom与产品扫描/领取代码，使用真实Harmony。资源FSM调度、DaveStyle随机选择、Unity、物理、GetEquippedWith容量处理、世界重掷/网络发布是替身；client的Scan是受控ObserveLocalDrop入口，不声称原生客机有周期扫描。未执行后续金币动作，也不包含原NativeEdges整套。普通角色枪上限为int.MaxValue，本组不伪造普通满枪栏；Synergrace fallback没有正常缺资源证据，不扩修。作者未编译/执行，未用WINDOW；不重跑旧477或7负控。

Dewey旧源对照已只读核`%TEMP%/etgm-npc-personal-check-1b64389b3c6546bab3e40d32a66a6238`的result、run及compile日志：`SourceRevision=a25bc9bf / Case=manservantes / Mutation=none`，compile0、44警告，test1、82项/10失败/errors0，主线回传outer1。原名/Clone在host/client各缺扫描前来源和扫描后存活，host另缺两项npc-personal扫描判定；是具名行为失败，非异常检出。

Dewey新源结果位于`%TEMP%/etgm-npc-personal-check-16aa7332932c4c45967186801eba9658`，已只读核result、run及compile日志：冻结`17b5abd5`产品/fixture（report记录WORKTREE），`Case=manservantes / Mutation=none`，compile0、44警告，test0、106项/0失败/errors0，主线回传outer0。旧源因前提失败提前停止相应用例，所以断言数较少。两次scratch均由runner清除、日志保留；原report的issue=10保持原样，现入口关联1073。两次仅定向manservantes，未重跑旧477/7负控；结果不代表最新main合入后的最终组合完整编译或独立窄核。当前票面0/3不补勾，不将旧1059结果移作本票通过。

确认Dewey旧新结果落盘、scratch清理完成后，以`6e3ef7eb`正常merge `5c1b79fa`，第二父项即该main；无冲突，未rebase或重贴文件。保392的PickupState/Pickups/WorldLoot/journal恢复接线及其ClientJournalFormat13，个人fixture自动合入`NPCCellKeyItem`依赖声明。整合后相对main包括具名条件、定向fixture/runner、本文侍从段、PluginVersion/CompatibilityRevision两处常量及下述392等价早返回。

原`2d247c3c`由Dewey独立完整编译：499源/18引用/63PNG，0错误/102警告，compiler与实际outer均0。独占TEMP `issue4-candidate-build-62ede32a3c07450b814312d0ad8f298b`保result及DLL，scratch清理DELETED。随后武器PR1070占用297，以`7ae30b0d`正常无冲突合入main3333de2a并升298；NPC与夹具主体未改。该最终实际组合另行独立499源编译0错/102警告、compiler/outer0、EXITED/drained，TEMP `issue4-candidate-build-360859ac48ab4f27ba302d2261126a45`保result/DLL，scratch清理DELETED、无残留。两组合证据分开，未重跑侍从106、个人477或392。本票未实机、部署或发行。

refs #1065：按Erdos独核补充，在CaptureNpcJailRecovery完成held/flags采集后、scene读取前加入`if (rooms.Count == 0) return saved;`，保非null恢复对象及已采字段，省去空房集合必无结果的FSM全量扫描，不加缓存/注册表，不改其它r2链；无耗时收益测量、不新增或重跑专测，完整编译使用此次最终组合，#1065仍4/4（本轮+0）。

## 箱、掉落、领取与缓存

来源组件`NpcPersonalRewardSource`随箱/装备对象存在；生成调用使用临时作用域，在`Chest.Spawn`和两个`SpewLoot`重载的`Instantiate`后、以及`SpawnInternal`前传递来源。标记排除`CurrencyPickup`，不接管原生金币。不存在按303/558全局禁重掷、通用NPC事务或永久领取账本。

个人普通箱的Open和Break保持本端原生执行，`Chest.SpewContentsOntoGround → LootEngine.SpewLoot`把来源传给延迟落地物。Environment不登记该箱的普通世界ID，也不广播它的普通开/破箱环境事件；复活箱表现和Rainbow公共处理按来源分流。Pickups和WorldLoot在掉落观察/地面扫描时识别来源，避免将它重掷为全队世界奖励或在客机销毁。普通世界/神龛箱和未命中具名来源的NPC献枪奖励保持既有路径。

本人领取仍经`EquipmentPickupPrefix / FilterEquipmentPickup`和原生`Pickup`，保留恢复、倒地等既有入口条件。枪以`HasBeenPickedUp`结束个人来源效果，不能使用`[NonSerialized] HasEverBeenAcquiredByPlayer`：原生地面枪Pickup会通过`CreateGunForAdd`克隆入包，瞬态字段不复制而来源组件可复制。Passive/Active使用既有本局领取字段。已领取物随后原生丢出进入既有分享入口。

ChestTeleporter采用`NpcPersonalChestData : CachedChestData`及原序列化字符串尾缀`|npc-personal`，不新增缓存账本。普通缓存仍交原共享通道。反序列化只还原数据；真正持于本地active栏的载体在原生换层回调，或原生存档/客户端恢复发布/主机恢复完成点，才启动个人部分的原生`LaunchChestSpawns`。包装器每次推进原生枚举器时暂换个人缓存，随后恢复共享列表，使用原`m_isSpawning`。

`PlayerItem.Drop`的实际克隆不会复制私有`m_chestos`；`CopyStateFrom`后置接线把个人缓存交给丢出载体并从旧载体移除。地面/远端载体反序列化不生箱；双阶段恢复中的创建反序列化和挂载后反序列化也不提前生箱。夹具覆盖真实枪入包clone、Active Drop、双阶段恢复、地面复制，以及等待期间丢出缓存。

## Mimic与Glitch原生可达性及实施

反编译源码根为游戏安装目录下`multiplayer_mod/decompiled`，未将反编译源码或游戏程序集加入仓库。

- `Chest.MaybeBecomeMimic`（`decompiled/Chest.cs:1919`）在`lootTable.CompletesSynergy`时返回，正常Synergy箱受此原生条件限制。Winchester首次生成传`ForceNoMimic=true`；`CachedChestData`只保存品质、glitch、rainbow、锁和synergy，不保存ForceNoMimic，重生调用普通`Chest.Spawn`，因此可走原生mimic判定。实现未额外禁变体或改概率。
- `Chest.Initialize`的Glitch分支（`decompiled/Chest.cs:646`）先于mimic判定，并未以CompletesSynergy或ForceNoMimic排除这两类箱；自然发生仍受原生层型、统计和随机条件约束。夹具显式设置变体状态，不证明自然抽中概率或资源配置。
- 客机个人mimic在原`DoMimicTransformation`前请求主机；主机实例化匹配模板，设置来源、房间、mimic GUID及偏移，再调用实际原生`DoMimicTransformation(contents)`。没有复制一份并行转化算法，也不再调用会重新随机的`Chest.Spawn/Initialize`。临时源不登记交互/小地图，调用期间保存并恢复原占用格，最后销毁临时源；原生方法负责实际AI生成、奖励追加、对齐和身体重置。
- 仅在原生`AIActor.Spawn`挂钩传递owner和该次`AdditionalSafeItemDrops`范围；`HandleLootPinata`两个安全掉落生成点传来源，主机经既有`RegisterOwnedHostPickup`登记给原参与者，客机经既有领取授权取得后可正常丢出。原金币、范围外掉落和Rainbow纸条不被改成个人装备。敌人继续沿现主机权威/副本通道；其网络生命周期不是本runner的实机证据。
- 客机个人Glitch请求由主机匹配临时源执行实际`Chest.Open`，设置原生`InjectedFlowPath`并调用`DelayedLoadNextLevel`。未扩FloorDescriptor或另造换层协议。普通箱的既有Glitch策略保留。

## 环境请求与未确认回执

特殊变体在现`MsgEnvironmentState`中扩展kind16载荷（54字节头及每物品2字节），不是“无wire变化”。兼容号由主线整合协调，本候选未改PluginVersion、compat或检查点版本。

通用接包入口一次校验形状，`ReadNpcPersonalVariant`只解析及解析物品/模板引用。复用现Environment队列、连接上的`EnvironmentTransactionLedger`（最近64条）、`IsNew / Contains / StatusOf / Admit / Update`和ACK。排队记Busy、执行后更新结果；重复请求读取既有状态。没有Dungeon逐请求结果组件、第二套结果扫描、长期存储或无限重试。

Busy继续原事务的普通环境重试，使用现初始0.35秒、上限1.6秒退避及总5秒期限。收到Applied/Terminal才退休客机原箱。Unknown、过期结果和无回执期限到达都只记录未确认：原箱保留但仍锁定，不清`variantRequest`重造事务，不将Unknown解释为“主机未执行”。这可能留下本次未能领取/未能确认的源；当前源码和离线结果不提供跨期限、断线、换层后的持久恢复或成功保证。

夹具覆盖排队/已执行重复、Busy同事务重试、ledger淘汰后Unknown、跨层排队请求拒绝、Unknown不重造及5秒到期。ACK传输和队列时序仍为受控模型，不是实际丢包网络或跨机最终确认。

## Glitch后续团队换层：静核链

下列路径/行号以本候选基线为准；它们说明现有layout如何承接主机实际flow，不能当作本轮已执行的全流程：

1. `decompiled/Chest.cs:1096`原生Open在Glitch分支写`Core Game Flows/Secret_DoubleBeholster_Flow`，调用`DelayedLoadNextLevel(0.5f)`。
2. `decompiled/GameManager.cs:1920`延迟协程调用`LoadNextLevel`；`src/EtgMultiplayerMod.cs:2368`的`LoadNextLevelHook`进入既有checkpoint门。`src/EtgMultiplayerCheckpointTransfer.cs:463`通过bypass重进原生加载；`OnBeforeLoadNextLevel → BeginHostFloor`建立种子、世代和描述符并广播。
3. `decompiled/GameManager.cs:2168`读取InjectedFlow，`AssignFlow`后运行`GenerateDungeonLayoutDeferred`；生成结果进入`PregeneratedDungeonData`。
4. `src/EtgMultiplayerDungeonLayout.cs:56`的`RecordDungeonLayout`记录实际`m_assignedFlow`名称与完整`DeferredGeneratedData`；`src/EtgMultiplayerGenerationAuthority.cs:148`将其以`DL:1`加入权威快照。
5. `src/EtgMultiplayerFloors.cs:1484`等待包含layout的完整快照，随后沿描述符调用原生目的地。`UseHostDungeonLayout → ReplayDungeonLayout`替代客机本地生成；`DecodeCore:380`加载主机flow资产并还原完整数据。
6. `decompiled/Dungeonator/Dungeon.cs:408`使用导入的`PregeneratedDungeonData`。现`RestoreReplicaGlitchBeholsterVisuals`按`DoubleBeholsterRoom01`恢复副本表现与`Dungeon.IsGlitchDungeon`，接线在`src/EtgMultiplayerMod.cs:3109`。

所以FloorDescriptor没有直接携带InjectedFlowPath并不单独构成缺口。runner真实执行到原生Open调用受控`DelayedLoadNextLevel`入口即止；延迟协程、checkpoint、描述符发送、主机实际生成、layout传输及客机Replay没有在该runner中执行。

## 独立执行记录

以下为Fermat/Dewey独立执行，本轮只读核对其`result.json / run.log / compile.log`。`checks/failures`是断言数量，不是功能完成率。r1/r2的JSON没有独立errors字段；其“ERROR行”只能按留存日志报告，不能倒填成新版结果。r3将异常独立计数；`errors>0`不能满足负控检出。

| 轮次 | 结果 | 准确边界 |
| --- | --- | --- |
| r1正控 | compile0，41警告；test1；469/2；日志ERROR行0 | 两项都是`repeated floor callback shares native spawning flag`。旧scratch源码及保留EXE的IL均为全局`List<IEnumerator>.Count == 1`，源箱出场协程未随Destroy取消。此FAIL保留。 |
| r2正控 | compile0，41警告；test0；477/0；日志ERROR行0 | 夹具改为owner协程计数、Destroy取消、检查原m_isSpawning；产品未为该FAIL增加guard。 |
| r2三项异常负控 | drop311/6、gift342/4、mimic394/6，各日志ERROR行1 | 目标失败后仍继续访问缺失箱、丢出未持有物或Single多匹配。旧runner0/test1且mutationDetected=true属于不完整检出，不接受为有效负控；当时failures含异常计数。 |
| r3正控 | compile0，41警告；test0；477/0/errors0 | 修正负控前提失败后的case退出；异常与断言分计，产品未变。 |
| r3三项负控 | drop453/2、gift465/4、mimic455/3；errors均0 | 均compile0/test1/runner0、命中具名断言；gift编译42警告，其余41。r2另四有效负控没有重跑。 |
| 旧组合完整编译 | 490源、63资源、18引用；exit0、0错102警告 | `sourceHead=5dbbe2e3`加本树产品候选，非最新main整合后的编译；无Unity启动、实机、部署或发行。 |

7项变异的有效证据跨r2/r3组成，不声称新版runner重跑过全部7项：

| 变异 | 实际改坏内容 | 指定失败断言 | 有效结果 |
| --- | --- | --- | --- |
| `gun-transient-flag` | 枪来源终止改用瞬态HasEverBeenAcquiredByPlayer | acquired service reward reenters sharing 100 | r2 477/4，日志ERROR行0 |
| `deserialize-spawn` | 反序列化后立即启动个人缓存 | even held carrier deserialization only restores data | r2 477/4，日志ERROR行0 |
| `drop-cache-lost` | 删除CopyStateFrom的个人缓存交接 | teleporter CopyStateFrom transfers personal cache before drop observation | r3 453/2/errors0 |
| `gift-source-lost` | 禁用具名GiveToPlayer来源 | named full-inventory gift retains personal source | r3 465/4/errors0 |
| `mimic-owner-lost` | AI奖励owner改空 | mimic native safe drops retain only original participant ownership | r3 455/3/errors0 |
| `glitch-native-skipped` | 跳过主机原生Open调用 | personal glitch host executes native route once | r2 477/2，日志ERROR行0 |
| `unknown-retry` | Unknown后清variantRequest | Unknown cannot create a replacement transaction | r2 477/1，日志ERROR行0 |

全部有效负控均compile0/test1；独立执行者报告runner0表示检出了指定回归，不表示变异产品通过。当前runner要求`testExit=1 && errors=0 && failures>0`并命中指定断言才设置mutationDetected。前提失败会保留目标FAIL并停止相应case，不吞任意异常为绿。

本机证据定位如下，目录均位于`%TEMP%`；只是现有结果位置，不是跨机器可用性保证：

| 记录 | 目录名 |
| --- | --- |
| r1正控 | `etgm-npc-personal-check-20261115-positive` |
| r2正控 | `etgm-npc-personal-check-6c18e11fd26e448687a7c7524bc829d2` |
| r2 gun / deserialize | `etgm-npc-personal-check-d05ddc33564b4180b001e2530cd0fe73` / `etgm-npc-personal-check-d636bdce113c40ebbdacd4217137388c` |
| r2 drop / gift / mimic旧异常 | `etgm-npc-personal-check-a0ad84eee2d44c81b5cdc847640257be` / `etgm-npc-personal-check-28c89eb7d6d444c1afe8c16f67abf2cc` / `etgm-npc-personal-check-f49461e4e9e64f6d81ced3209e98d1be` |
| r2 glitch / unknown | `etgm-npc-personal-check-71d0b177c8b641a1a2ae583f894fe4ae` / `etgm-npc-personal-check-4327f220b00e43cba2add2832712d75a` |
| r3正控 | `etgm-npc-personal-check-3aff8f1f82054ee383b4f420d78028ff` |
| r3 drop / gift / mimic | `etgm-npc-personal-check-75bee31bdd3f42749f461fd0fd254494` / `etgm-npc-personal-check-29c796bd990543e79737b6cfb43d0312` / `etgm-npc-personal-check-94c34cecaf324c0f9227cfbc0a7fa001` |
| 完整编译 | `issue4-candidate-build-845859121eef44e990c5adf6e2137a05` |

r1清理因`OUTPUT_HAS_LIVE_CONSUMER`受阻，旧scratch及FAIL保留、不续删。事后消费者为0，且缺当时PID，不能断言唯一阻断来源。r2/r3生成scratch已清，仅留日志/JSON；完整编译清scratch、保DLL与JSON。未新增hash校验或清理绕过。

## 执行能力与未验边界

[runner](test_npc_personal_rewards.ps1)用实际Harmony以及抽取的原生方法体执行Synergrace、SpawnPickup、Chest.Spawn/Open/DoMimicTransformation/OnDamaged/Spew、LootEngine生成/赠物、Gun入包clone、Active Drop、缓存序列化与换层回调；执行产品扫描、领取、恢复、变体排队/ACK和原ledger。Cecil核查安装程序集调用边属于静态证据。

Unity对象/序列化克隆、资源、地形、动画、Winchester协程、Break表现、teleporter放置/升级、active容量、AI生成、网络和部分恢复发布为受控夹具。协程同步推进至首次yield并按owner管理；源箱退休在夹具中立即执行，原生为0.8秒延迟。native InitializePlayerData和主机恢复完成只核hook接线；客户端恢复主体执行产品方法，但发布准入为夹具。不能用这些结果替代真实Unity调度、支付资源FSM、敌人副本传输、自然Glitch全流程或多人实机。未用WINDOW配对。

## 提交与整合边界

候选仅涉及新增个人奖励模块、NpcInteraction安装，以及Pickups/Environment/WorldLoot/RainbowLoot/ChestCarry/ChestCarrySource/ChestRevival/Mod的必要公共接线，另含本说明、夹具和runner。不含Sell、Tinker、四票已集成产品改写或版本号回退。

本轮读取的`origin/main`为`f46321dd`。与基线相比，Environment已有Truth请求/状态/重放及按status清理；合并时必须同时保留Truth筛选与个人变体排除，不能互选整段。ChestRevival已有`RunCoopChestTransform(chest, ...) → RestoreTruthChestUnseal`，个人来源的coop分流必须与之并存。Pickups已有`ArkController.IsResettingPlayers`入口；PickupState的MinusOne恢复、RecoveryCommit/RecoveryState的Ox接线，以及Mod的新hook、主线版本和检查点内容不能被旧文件覆盖。这里只记录已见重叠，最终冲突以主线实际三方合并结果为准。

原产品提交`9cd5e857`以`refs #1059`关联；原交付未merge/push，后续正常merge见下节授权接续。Erdos限定静核已由主线回传接受，整合后检查和最终票面仍由主线收口。

## 合并后夹具依赖冻结

主代理已在本分支以`fe07fa41`正常合入`f46321dd`。实际冲突合解保留：Ark重置return先于个人掉落登记；过期队列ledger清理同时包含个人变体和Truth；按对象清理保留status筛选并排除个人请求。夹具适配以`fdfe18a5`提交，仅20个tests路径，不修改这些产品逻辑。随后按接续授权以`6dff5ce3`正常merge origin/main；核实其第二父项为`8baec164`，包含`93d2ec17`及随后文档更新。自动合解Mod与ArkRouteTests，没有新增冲突。主线随后以`1d313d06`配置personal compat294；当前`880ad337`的产品源码与之相同。本轮仅调整Truth runner入口和说明，不再改产品或版本。未push。

个人夹具补充Ark状态、Gun原生MinusOne及可丢/可售字段、Truth箱/状态字段、PlayerController三个私有Turbo修饰字段。这些用于当前抽取方法编译和反射绑定，不代表新增Ark/MinusOne/Truth/Ox/Turbo场景验收。Ox恢复主体未被个人runner抽取，本轮没有伪造Ox效果。

其他限定夹具把NPC个人来源判定建模为无来源，新增的个人执行/ACK方法为明确不支持的外部边界；原普通对象仍走原产品方法。普通缓存夹具的个人换层启动是无个人缓存的空操作。个人完整来源验证仍由`test_npc_personal_rewards.ps1`承担，不拿这些普通夹具补个人场景证据。

| 受影响的已有runner | 本轮依赖适配 |
| --- | --- |
| `test_npc_personal_rewards.ps1` | `NpcPersonalRewardTests.cs`补合并后字段；报告注明替身范围。 |
| `test_chest_revival.ps1` | `ChestRevivalTests.cs`补个人箱分类、开箱调用依赖；仍编译真实ChestRevival文件。 |
| `test_chest_source_retirement.py` | `ChestSourceRetirementTests.cs`补个人缓存子型/换层入口及个人箱分类边界。 |
| `test_truth_chest.ps1` | `TruthChestFixture.cs`补个人变体类型、连接owner、队列/ACK依赖；新增可选`-PositiveOnly`仅跳过7项mutation，默认仍执行正控及全部变异。 |
| `test_environment_alive_pending_temp.ps1`、`test_environment_reordered_request_temp.ps1` | 共用`EnvironmentAlivePendingTests.cs`，补个人来源、队列/ACK及连接owner。 |
| `test_environment_legacy_temp.ps1 -Suite Major`、`test_major_damage_context.ps1` | `MajorDamageContextTests.cs`补个人来源及请求入口；Terminal子套未新增依赖。 |
| `test_environment_related_temp.ps1`的Fireplace/Kickable/Torch/Water，以及各原`test_fireplace.ps1 / test_kickable.ps1 / test_torch_state.ps1 / test_demon_face_water.ps1` | 四个对应fixture补个人变体请求/执行依赖；Torch/Water另补身份分类与ACK。 |
| `test_kickable_fuse.ps1` | 复用已适配的`KickableTests.cs`。 |
| `test_curse_pot_presentation.ps1` | `CursePotPresentationTests.cs`补个人分类、packet分流/校验及ACK边界。 |
| `test_clover_generation.ps1` | `CloverGenerationTests.cs`补EnvironmentId个人来源判定。 |
| `test_environment_identity.ps1`、`test_environment_identity_review.py` | `EnvironmentIdentityTests.cs`补相同判定；未改这些历史入口的hash/输出行为，不授权执行仍含已取消hash合同的入口。 |
| `test_ark_route.ps1` | `ArkRouteTests.cs`补个人掉落登记边界，Ark reset仍由该套原用例执行。 |
| `test_coin_pickup_entry.ps1` | `CoinPickupEntryTests.cs`补Ark reset及个人拾取边界。 |
| `test_gun_soul_pile.ps1` | `GunSoulPileTests.cs`补Ark reset及个人掉落登记边界。 |
| `test_rainbow_loot.ps1` | `RainbowLootTests.cs`补个人来源分类与领取入口。 |
| `test_sell_creep_drop.ps1` | 只在runner生成的partial中补个人拾取外部依赖；未编辑任何Sell*.cs。 |

此清单是受影响入口映射，不是建议全量重跑。旧7项个人负控没有因整合而重跑。r1/r2/r3与旧组合490源结果保留，不能移作新组合的执行结果。

主线已读真实result及日志：最终组合由Dewey独立执行，所有本次scratch已清，候选DLL和轻量日志保留，不部署。

| 范围 | 实际输入与结果 | 独占TEMP输出 |
| --- | --- | --- |
| 完整产品 | 880ad337，与1d313d06产品相同；497源/18引用/63PNG，0错/102警告，compiler0、ok=true | `issue4-candidate-build-4379f8229f2c4d358265d6d83132cb2f` |
| 个人来源正控 | 当前整合源与适配夹具，477项/0失败/errors0，compile0/test0 | `etgm-npc-personal-check-5853b45e599b482dbd2991f61e725577` |
| ArkRoute route正控 | 当前整合源，419项/0失败，compile0/test0；保原Ark reset优先入口 | `etgm-npc-ark-route-r2-b6913413aa7c48bdb2fbacc230700de7` |
| Truth正控 | 589b8b7c `-PositiveOnly`，61项/0失败，compile0/test0 | `etgm-truth-chest-30b76d8e54d24130a81973df91bc8293` |

Truth实际执行使用`test_truth_chest.ps1 -PositiveOnly`及原必需GameDirectory/DecompiledRoot参数；报告`positiveOnly=true`，`cases`仅含原`baseline`正控，`mutations=[]`。PASS仅表示该正控按原判据通过，不表示7项Truth变异本次执行。未传开关仍执行原正控与七变异，判据不变。编译、异常、清理及失败退出合同保持，Erdos已窄核接受。

EnvironmentAlivePending当前入口硬跑旧/新组合，本次未运行；不把依赖适配称为全部环境回归通过。ChestRevival前次已有Sell常量/helper缺失编译4错且确认基线存在，不重启该阻断；Fireplace旧owner门阻断不绕过。其他未执行套件不记通过。fixture语法检查、完整编译、离线执行及静核分开，不代实机；Glitch后续传播仍只有前述静核链。
