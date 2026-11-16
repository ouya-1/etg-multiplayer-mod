# 外围 NPC 行为与实际资产

2026-11-15，refs #10。只读源码和实际资源，未实机，不将源码缺链写成运行失败。反编译路径以游戏安装主仓`multiplayer_mod/decompiled`为根；资源来自`EtG_Data/StreamingAssets/Assets`。独立审者核到以下范围，名字扫描本身不算覆盖。下列原缺陷链保留来源；当前处理以各节已合说明和[NPC总摘要](../npc-interaction-audit-20261115.md)为准。

## 四种服务

| 服务 | 实际资源与执行链 | 当前结论 |
|---|---|---|
| Vampire | shared_auto_002 Dungeon FSM3596613946077604304，7/15检查本人生命>0.5，14依次GiveConsumable钱包、TakeConsumable半心，11记吸血次数；Jail FSM-5720101175600897429写59501。Give/Take经BravePlayMakerUtility取TalkingPlayer。 | 未发现本人收入/扣血被世界掉币通道共享；NpcModeServices仅拦Daisuke，EnemyKillProgress不共享该次数。实际钱包/保存未验。 |
| Lost Adventurer | shared_auto_001 Dungeon FSM4205417534983450683，6/7调用CheckEntireFloorVisited(false,false,true)，24 Gift为DaveStyleFloorReward+GiveToPlayer。Foyer FSM-2740390807173299863的24540/24545/24555、Jail2638690867526788320的24501均个人旗。 | 原生CheckEntireFloorVisited认可RevealedOnMap，现Rooms提供共享揭示；正常直接入包未证破坏。满栏溢出礼物缺个人来源，待修。 |
| Patches & Mendy | shared_auto_001 Greet FSM-1129151603591680764、Smash FSM-1844839129212747750；房间525579722390602710绑定SmashTent1219226720789040874。Greet状态8 SendMessage DoSmash，SmashTent取TalkingPlayer、移动/锁输入、动画事件治疗本人。动画库-4922858018761241291的drsmash_smash第6/24帧为grabbottle/smash。Robot状态14/16/17 GiveToPlayer120/127/558。 | 未证治疗对象/事件链错误；Robot满主动栏抽到558会落入个人来源缺口。远端医生演出仍待核，不以治疗路径静核替代表现。 |
| Albern | shared_auto_001 FSM-8072008586635222845、Watcher519132839355980812；房间5513892774266322306的TruthChest-5201455547554087579初始Locked/Sealed均真。两答案进Doubt，OpenTruthChest(delay=3,openOnEarlyFinish=true)。 | 原生只解封本端；现Environment从Chest.Open才发开箱状态。A回答但未开箱时B仍被IsSealed挡住。不是整箱奖励都不可领取，解封最小闭环继续独核。 |

满栏来源的原触发：主机Robot主动栏满，医生给558，溢出空瓶留地面至扫描。实际558为brave_resources_001 EmptyBottleItem-8898561393642216880。SpawnPickup:94→LootEngine:495满栏SpewLoot→:540 Debris→WorldLoot:654扫描→Pickups:384登记→WorldLoot:757/810给其它席重掷。Lost满栏礼物同链。**现已#1059/PR1066保具名GiveToPlayer来源至本人领取**，不全局排除558或强塞背包；Albern已#1046/PR1055接原生解封入口至环境状态。具体执行边界见总摘要，以上表格记录首次发现链。

## Winchester

shared_auto_001 WinchesterRoomTable-8251009019328789982全部15房型已读：原始、Joe、AG&D各001–005，均四靶四发，Joe两次反弹，其余三次。核到放置、靶路径/移动障碍、激活/命中、末发和离房结束至HandleReward；未执行小游戏。

ArtfulDodgerTargetController:30/82、ArtfulDodgerGunController:22/39、ArtfulDodgerRoomController:76/187为原生链。现PlayerShots:1173经RocketSync:385只建远端sprite，PlayerShots:1244禁Collider，无Projectile/ArtfulDodgerProjectileController，有具体反证支持远端展示弹不能命中本人目标。个人奖励箱另在来源候选处理中；#500镜头旧缺证保留。

## 监牢392与Ledge

shared_auto_002 Generic Jailed NPC-3801349073400695561的variant8/9/10绑定Ledge第二至第四层；前置28504/28510/28520，完成28505/28515/28525。锁3701141757770132219为NPC_JAIL、JailCellKeyId392。钥匙为brave_resources_001 NPCCellKeyItem-6603228678444634660。

InteractableLock:61生成后分配→DungeonData:2048敌人AdditionalSimpleItemDrops→AIActor:2697/2720死亡SpawnDebris。NPCCellKeyItem:33离房自动拾取、:75碰撞、:124 AcquirePuzzleItem，PlayerController:5161存additionalItems。InteractableLock:198消耗本人的钥匙并广播本端npcCellUnlocked，Ledge FSM-5605076864468643732经Core Switch 2写个人完成旗。

首次核对时PickupState分类、Pickups具体类hook/登记和WorldLoot扫描不收392；货币链不能代替。客机本地敌人隔离、复制体禁奖励；DoorLock只同步普通锁，排除NPC_JAIL。DropPuzzleItem未找到反编译调用者，掉坑重生不能补首次来源，普通装备恢复也不保additionalItems；该缺链现由下述PR1071修复。

因此双方任务阶段一致、正常生成上述监牢且客机无旧钥匙时，击杀携钥敌人后存在源码缺链。最低完整修复需要个人392分发、正常Acquire/消费以及同层已持有/已消费恢复；仅增加kind4会漏掉扫描前自动拾取。其它NPC监牢可能共用此链，但尚未逐个核完全部放置，不扩称所有救援失败。

392现已#1065/PR1071合关4/4：来源/领取/掉坑、持有/消费及非活跃NPC恢复独立69/0、四负控5/20/3/7；CJ13兼容12，最终499源编译/个人477/修订schema21均通过限定检查。旧schema19/0交易替身不合法，保有限边界；源码已合入、实机未验。统一主机监牢布局下每端有个人实体锁，原生锁生成后不再按救援旗筛钥匙；本人消费后读写本端真旗，不需再按客机旧阶段删钥匙。未用WINDOW，不改旧失败。

## Gunsling King与旧验证入口

实际King Dungeon FSM4586636926397711481四类共用15×原生价格倍率的个人付款。原客机Temporary目标未进入主机driver且被host快照覆盖，**现已#1058/PR1064修复**：OwnerProfile上报实际目标、离房保任务、清空才退休并保同层结束快照次序。主机发起原有组与快照保留。原成功只看目标房清空，不能新增本人击杀或到场门；Manservantes FSM-1494507222154087784给后来TalkingPlayer DaveStyleFloorReward及原倍率金币，不擅自改奖给原付款者。

指定枪实际表31/378/26/197/541，五prefab均可丢/可卖/允许保存。SpawnGunslingGun运行时置不可丢卖及IsMinusOneGun；原恢复漏字段问题**已#1047/PR1055修复**。完整任务FSM恢复仍缺：普通已付款并保存后新进程King回modeBegin，选枪prefab/库存实例及checker丢失；成功未领时Manservantes也回modeBegin。具体候选覆盖四任务、已扣款对话未结束、失败/待领/已领，不把恢复枪标记当完整任务恢复。

旧runner清点基准7f304cc9、与9737802c相关入口相同：五入口仍含取消的工具hash/身份栅栏，结果入口另有已不存在空声明与重复fixture成员，属于基础设施缺陷。**现已#1052/PR1056维护五入口并退役无独有消费者的transaction_api_compile**；53负控与六组正控成立，旧ERROR保留。产品报文完整性与DeriveGuid保留，不改历史结果。

## Ox首次来源及组合恢复

实际415/416分别为RobotArmItem与RobotArmBalloonsItem；RobotArmPlaceable的BasicInteractItemGiver给415、flag0、取得后销毁，Forge的ArmPoint和前厅Ox最终交付FSM847484998505504048已绑。首次415原Pickup分配416至AI AdditionalSimpleItemDrops；后续目标层setup分配415/416。客机隔离本地敌人、复制体禁奖，现EquipmentKind不收两者，故首次/后续来源确有缺链。

另正常生成setup读到的40500/40501及Forge统计可能来自主机覆盖，但CurrentRobotArmFloor仍为本人，阶段不同会错误抑制或启用来源；续局覆盖也须核。#1035只解决实际已持物，静默恢复415不能补首次动态416。正常退出已保存减后任务层数时不会重生原阶段，不能误报必坏；仅journal先存持有零而原生任务阶段未保存的中断窗口缺绝对阶段证据。完整修法在独立树处理本人资格、主机真实携带/死亡与待领来源、组合绝对阶段，保已持装配，不新建通用任务框架。Dumbwaiter未发现发行资产绑定，不用作现役绕路。

现#1091/PR1093已合关4/4。独核确认415/416实际RespawnsIfPitfall=false；候选r3误认坑落销毁为未生成而无限重造，r4用来源State4记录实际自然消失，沿Report/Snapshot/journal保留，不写Taken/Combined、不改防坑。业务150/0及七负控、真实schema106/0四负控、最终兼容307/CJ15/HCP14组合508源编译与独核完成。没有实机/真实坑伤死亡结论，专测只执行奖励/掉落物坑销毁两段。

## 补充组件与场景导航

2026-11-15按另外21个bundle的NPC前缀对象补读启用FSM动作，新增31个FSM对象、57类动作；再按实际MonoScript类TalkDoerLite读取全部安装bundle，定位112个组件绑定。此数含prefab/场景重复，不是NPC总数或验收分母。唯一未解析引用为brave_resources_001外部unity default resources脚本12001；未把它当不存在。只读脚本首两次因空脚本指针和缺外部资源中断，修正为跳空指针/明确记录缺资源后才得到该索引，无产品测试结论。

| 补读范围 | 当前线索及证据边界 |
|---|---|
| 非NPC前缀8对象 | robot past的emperor/welcome_bot_01、Cop同伴、hunchie/squintie/beakie三巫、CultistBaldBowLeft_cutout及Shopkeep。三巫投枪沿既有TossCurrentGunInPot；Past已有PastSceneController具名接管。名字缺席不等于没有同步，须核各自实际消费者。 |
| 教程 | base_tutorial十个Knight FSM；SpawnChest/SpawnEnemies/BecomeHostile/EndHositlity/Room等启用动作。现Floors允许tt_tutorial索引0，客机本地AI仍隔离；007 FSM唯一正常结束边为enemyKilled→Success，而主机原生HealthHaver.FinalizeDeath只本端广播、客机复制体无该原生终局。**#1136/PR1137已合关3/3（源码/离线，实机未验）**：0x6D可靠具名事件按实际007房/FSM及session发一次；客机仅同房/同007/同`Tutorial Knight 003 pits`且`Wait For Fight End`应用，旧重复seq不清更高pending、回Wait消费更高新包、非会话不耗seq。最终12/77/0/0、8负控、515源/0诊断/103警告；首版12/65及REJECT保留。真实PlayMaker Started/Active、动画/对白/门链、Steam/UDP、四人教程未验；前段枪/封门链仍逐段核。 |
| 矿洞ManfredRival | 已确认为Blockner，五矿洞flow正常注入且无coop排除，前置2000=true/2002=false/到达矿洞>1。#1106/PR1107已合关3/3：主机原开战、清场终态及2002旗接续，五正常入口问题返修；148/0十六负控、最终511源编译及独核完成。仅源码/离线，实机未验；不混同教程enemyKilled链。 |
| CryoButton | CallGenericTalkDoerCallback实际连接Crest/Elevator/SecretFloor/Hell保存退出；已有流程Cryo分流，不能误当普通NPC路线请求遗漏。 |
| 鼠偷取 | shared_base_001真实ThievingRatGrabby携TargetObject，按原生距离/房间/模式判据偷取；TrackPickup的IgnoredByRat保护从初始Git基线已存在，不删除。ID463鼠戒自身防鼠，不保护未登记个人奖励。实际个人奖不走TrackPickup，鼠戒替换从prefab另生物品漏来源，**#1128/PR1129已合关、票面0/3（源码/离线，实机未验）**：最小传递保原戒指消耗/同品质/统计与领取后分享。定向16/204/0/0、完整511源/0诊断/103警告；独立接受仅夹具/Harmony/IL，真实Unity/FSM、随机奖励、物理/网络未验。主机全队重掷、客机未领枪被grounded销毁，非枪不套同一即时链。 |

只读输出保留于本轮ignored build目录供后续定位，未提交资产或反编译内容；未跑游戏、未使用WINDOW。

医生#1100/PR1102已合关3/3：独核发现的同进程重连漏终态已接真实分席→楼层ready，表现77/0、重连24/0及五有效负控/最终505源编译/独核完成，首两次编译失败保留。Shop#1101/PR1103已合入c29c4178，票面保持**0/4**、实机/schema未验；最终Review 7/54/0、PurchaseBoundary 7/0、BelloState 4/0，PurchaseEarlyPersist 1/7/5与BelloStringLost 1/4/2命中目标，513源/0诊断/103警告。首All INFRA与Codec修前结果保留；Bello夹具不证真实Shopkeeper FSM资源图，最终CJ15/HCP14旧writer兼容未验。远房Start死锁猜测经普通生成时序核不足以成立，不因理论风险加guard。

## 普通服务同层新进程恢复

从ed495348核到636d505b，上述相关journal/commit没有以下普通服务状态；NpcJailRecovery仅收监牢FSM，来源标签及医生旁观显示不代本人服务进度。这些是具名源码/实际资产缺链，不是实跑FAIL；不重开已接受来源/表现scope。

| 服务 | 实际正常反例 | 最小恢复范围及边界 |
|---|---|---|
| Winchester | FSM-6925718138578747228付款后Give Gun & Start，打中一靶、剩弹已保存再新进程。枪剩弹已恢复，但新靶初始隐藏/无碰撞，唯一激活来自SpawnArtfulDodgerGun，journal不存激活/命中/结算。251 prefab无动态PostShootProjectileModifier，默认弹反弹10次，而15房Joe为2、其余3；该组件不实现IGunInheritable。 | 具名保存Paid未发枪、进行中、结算/个人箱终态，绑定原房/实际枪/四靶及参数，不重扣/重抽/统计/已领箱。末发在途/结算中断边界继续核；枪Start是否绑错房取决实际warp时序，不报必现。隔离实现进行中。 |
| Lost Adventurer | FSM4205417534983450683的16/40/53置complete→24 Gift；正常领完且入包/保存后新进程回modeBegin，全图条件仍满足可再领奖。245xx永久旗不拦本层重复Gift。 | 保本人本层任务/给物实际阶段，区分感谢已置complete但Gift未执行、已入包、满栏落地；不能只存mode推断已给物。 |
| Synergrace | FSM6797059063603321228的Accepted5非sequence立即扣款、等待对白后bless10→Give Gun17；期间保存重启，钱包已扣但Paid和SelectedPickupGameObject丢失，重进再次付款。 | 保已扣款、实际选定物、已生成个人箱及领取终态，不重扣/重抽/祝福统计。普通地面箱尚无journal恢复，传箱缓存已有专用恢复不能代替。 |
| 医生本人服务 | Greet FSM-1129151603591680764的Do8置双方complete，Robot14/16/17给物后18complete；正常完成再受伤/保存，重启均回begin，可再次治疗/给礼，无本层永久完成旗。 | 保本人实际完成/Robot赠物结果；若收中断需区分进入Do和实际治疗事件，不能把modeComplete当已治疗。新旁观演出只恢复sprite，不修改本人FSM。 |

定位：RecoveryJournal.CaptureClientJournal、RecoveryCommit.RestoreClientJournalTransaction；原生ArtfulDodgerTargetController:18、SpawnArtfulDodgerGun:97/99、Gun:5616。实际RoomTable-8251009019328789982覆盖原始/Joe/AG&D各五房，均四靶四发。未实机、未用WINDOW；不以名字数量代实际审查。
