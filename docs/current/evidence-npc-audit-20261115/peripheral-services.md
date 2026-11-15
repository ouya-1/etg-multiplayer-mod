# 外围 NPC 行为与实际资产

2026-11-15，refs #10。只读源码和实际资源，未实机，不将源码缺链写成运行失败。反编译路径以游戏安装主仓`multiplayer_mod/decompiled`为根；资源来自`EtG_Data/StreamingAssets/Assets`。独立审者核到以下范围，名字扫描本身不算覆盖。

## 四种服务

| 服务 | 实际资源与执行链 | 当前结论 |
|---|---|---|
| Vampire | shared_auto_002 Dungeon FSM3596613946077604304，7/15检查本人生命>0.5，14依次GiveConsumable钱包、TakeConsumable半心，11记吸血次数；Jail FSM-5720101175600897429写59501。Give/Take经BravePlayMakerUtility取TalkingPlayer。 | 未发现本人收入/扣血被世界掉币通道共享；NpcModeServices仅拦Daisuke，EnemyKillProgress不共享该次数。实际钱包/保存未验。 |
| Lost Adventurer | shared_auto_001 Dungeon FSM4205417534983450683，6/7调用CheckEntireFloorVisited(false,false,true)，24 Gift为DaveStyleFloorReward+GiveToPlayer。Foyer FSM-2740390807173299863的24540/24545/24555、Jail2638690867526788320的24501均个人旗。 | 原生CheckEntireFloorVisited认可RevealedOnMap，现Rooms提供共享揭示；正常直接入包未证破坏。满栏溢出礼物缺个人来源，待修。 |
| Patches & Mendy | shared_auto_001 Greet FSM-1129151603591680764、Smash FSM-1844839129212747750；房间525579722390602710绑定SmashTent1219226720789040874。Greet状态8 SendMessage DoSmash，SmashTent取TalkingPlayer、移动/锁输入、动画事件治疗本人。动画库-4922858018761241291的drsmash_smash第6/24帧为grabbottle/smash。Robot状态14/16/17 GiveToPlayer120/127/558。 | 未证治疗对象/事件链错误；Robot满主动栏抽到558会落入个人来源缺口。远端医生演出仍待核，不以治疗路径静核替代表现。 |
| Albern | shared_auto_001 FSM-8072008586635222845、Watcher519132839355980812；房间5513892774266322306的TruthChest-5201455547554087579初始Locked/Sealed均真。两答案进Doubt，OpenTruthChest(delay=3,openOnEarlyFinish=true)。 | 原生只解封本端；现Environment从Chest.Open才发开箱状态。A回答但未开箱时B仍被IsSealed挡住。不是整箱奖励都不可领取，解封最小闭环继续独核。 |

满栏来源的具体触发：主机Robot主动栏满，医生给558，溢出空瓶留地面至扫描。实际558为brave_resources_001 EmptyBottleItem-8898561393642216880。SpawnPickup:94→LootEngine:495满栏SpewLoot→:540 Debris→WorldLoot:654扫描→Pickups:384登记→WorldLoot:757/810给其它席重掷。Lost满栏礼物同链。NpcRewardOrigin:62只识别吞枪机/女巫；有容量时未登记赠物仍沿Pickups:552原生路径。应保具名GiveToPlayer的来源至溢出物，不能全局排除558或强塞背包。

## Winchester

shared_auto_001 WinchesterRoomTable-8251009019328789982全部15房型已读：原始、Joe、AG&D各001–005，均四靶四发，Joe两次反弹，其余三次。核到放置、靶路径/移动障碍、激活/命中、末发和离房结束至HandleReward；未执行小游戏。

ArtfulDodgerTargetController:30/82、ArtfulDodgerGunController:22/39、ArtfulDodgerRoomController:76/187为原生链。现PlayerShots:1173经RocketSync:385只建远端sprite，PlayerShots:1244禁Collider，无Projectile/ArtfulDodgerProjectileController，有具体反证支持远端展示弹不能命中本人目标。个人奖励箱另在来源候选处理中；#500镜头旧缺证保留。

## 监牢392与Ledge

shared_auto_002 Generic Jailed NPC-3801349073400695561的variant8/9/10绑定Ledge第二至第四层；前置28504/28510/28520，完成28505/28515/28525。锁3701141757770132219为NPC_JAIL、JailCellKeyId392。钥匙为brave_resources_001 NPCCellKeyItem-6603228678444634660。

InteractableLock:61生成后分配→DungeonData:2048敌人AdditionalSimpleItemDrops→AIActor:2697/2720死亡SpawnDebris。NPCCellKeyItem:33离房自动拾取、:75碰撞、:124 AcquirePuzzleItem，PlayerController:5161存additionalItems。InteractableLock:198消耗本人的钥匙并广播本端npcCellUnlocked，Ledge FSM-5605076864468643732经Core Switch 2写个人完成旗。

当前PickupState分类、Pickups具体类hook/登记和WorldLoot扫描均不收392；货币SpawnItem/Trigger/SpawnDebris观察与宣告接收限定CurrencyPickup，不能代替。客机本地敌人隔离、复制体禁奖励；DoorLock只同步普通锁，明确排除NPC_JAIL。DropPuzzleItem未找到反编译调用者，掉坑重生需先有本端钥匙，不能补首次来源。恢复普通装备也不保该additionalItems。

因此双方任务阶段一致、正常生成上述监牢且客机无旧钥匙时，击杀携钥敌人后存在源码缺链。最低完整修复需要个人392分发、正常Acquire/消费以及同层已持有/已消费恢复；仅增加kind4会漏掉扫描前自动拾取。其它NPC监牢可能共用此链，但尚未逐个核完全部放置，不扩称所有救援失败。

上述问题仍在审查/实现，没有新增验收勾选。未用WINDOW，N/T不适用；不改写旧原生失败或行政关闭状态。

## Gunsling King与旧验证入口

实际King Dungeon FSM4586636926397711481四类共用15×原生价格倍率的个人付款。CheckGunslingChallengeComplete.OnEnter只在本机设Temporary和目标房；现ChallengeRooms禁会话内原生EnteredCombat启动，组创建只在host，主机未接任务时客机没有modifier组，且ChallengeRoomTransport会按host快照覆盖本机模式。主机发起已有目标组与快照，不误报全部Gunsling无支持。原成功只看目标房清空，不能新增本人击杀或到场门；Manservantes FSM-1494507222154087784给后来TalkingPlayer DaveStyleFloorReward及原倍率金币，不擅自改奖给原付款者。

指定枪实际表31/378/26/197/541，五prefab均可丢/可卖/允许保存。SpawnGunslingGun运行时置不可丢卖及IsMinusOneGun；原生Gun.MidGameSerialize和产品PickupState均漏三字段，恢复从prefab重建变普通枪，而GetRidOfSuppliedGun依赖IsMinusOneGun清枪。限定字段修复与完整任务FSM恢复分开记录，后者未由库存修复自动解决。

旧runner清点基准7f304cc9、与9737802c相关入口相同：talk_admission、reward_origin、transactions、transaction_service_identity、transaction_result_regressions仍含取消的工具hash记录/身份栅栏；末者还强制替换已不存在空声明，并与共享fixture重复EphemeralObject/DropGun/delivery字段，属于编译前基础设施缺陷，不能充当行为红。transaction_api_compile无独有行为消费者，可由现役私有完整构建取代。现client journal12/host checkpoint13断言已更新，NpcContributionTests仅说明文字v10过时；产品报文完整性与DeriveGuid不随工具hash一起删除。六入口维护已在独立树进行，未运行旧hash流程，不改历史结果。
