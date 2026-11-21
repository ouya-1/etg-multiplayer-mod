# 鼠锁个人归属与物理入口衔接复核（2026-11-22）

## PR1362合入后窄复核

本地HEAD与origin/main现均为`873a34e58259f8c1993e914eb60ad773fdd79b77`（PR1362，compat333）。本轮仅对照此前基线到当前main的相关src差异：DoorLock/Wire、RatTrapdoor/State/Wire、NpcJail、个人库存/锁/商店恢复、Floors与普通模式原生装载入口未变。HiddenFloorEntry已纳入F1本次协程无伤回坑实现；不改变RESOURCEFUL_RAT的个人支付，也未新增该锁广播或恢复。

**窄结论不变：个人资源政策下，正常主机/客机物理入口链没有确证矛盾。** 双端各自持实际item时都能走原生个人消费；主机合法进层后客机直接跟随描述符，不再以自己的WorldLocks作装载门槛。仅客机付费不能推导主机应获资格。外部盖板三房/本层target坑已有广播；F1合法跨层坑回坑误伤已随PR1362合入，不能再拿旧F1当当前鼠锁归属反例。

个人已付后同层重建的RESOURCEFUL_RAT开态恢复仍是独立缺证项，不转PASS；未补读资产、不执行游戏/测试，不泛审鼠迷宫或奖励玩法。此次仅确认合入变化不推翻原有限STATIC反驳。

## 结论

**当前正常在线路径未建立“主机/客机已经各自合法付咬痕钥匙，但必然不能进入鼠层”的确定矛盾。不能据特殊锁未广播就报共享解锁bug。**

- 已确认咬痕钥匙是个人被动物品，RESOURCEFUL_RAT锁消费本人SpecialKeyItem；不是KeyBullets，也不是NPC监狱钥匙392。
- 已确认外部矿洞盖板/运行时三房/表面同层坑目标已有专门主机广播；这条路径与内部咬痕锁不是同一个状态。
- 已确认内部RESOURCEFUL_RAT锁保本端原生支付/开锁。主机合法通过后决定跨层目的地，客机跟随描述符装载不要求再走本机锁/坑；因此“未解自己的锁就不能跟主机换层”的推断不成立。
- “仅客机已买/已用咬痕钥匙、主机没有”不能导出主机应获得钥匙或入口资格；当前各自付费、主机选层政策下，不构成确定缺陷。
- **仍保留一个更窄的恢复缺证项**：客机已用钥匙打开自己的RESOURCEFUL_RAT锁，进程重启/同层重建后，库存能恢复已消费状态，但当前未找到该个人特殊锁的解锁恢复记录。此项不是PASS，也不是本轮已证实的可达软锁；需要确定实际资产绑定、重建与位置重放后锁仍是必经门才能定性。

本轮不建议实施“全队共享咬痕钥匙/共享消耗/所有特殊锁广播”。若继续审F2，应聚焦上述个人已付状态的恢复，而不是推翻各自付费。

## 基线与只读边界

- 原树：`C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`。
- 本轮起止HEAD及本地origin/main均为`6c814c9e64ff54890a5b0042e87c50e843d9f609`。这是本地检查点；未fetch，不声称NAS main此刻与它一致。
- 只读当前src、decompiled、相关原Issue正文/评论；CodeGraph先query/node，再以rg/Get-Content核当前文本。没有重建索引、没有执行测试/编译/游戏、没有读取运行时资源包证明资产值。
- 游戏父目录无AGENTS；已核现有仓库AGENTS及TEMP祖先规则。shell为PowerShell7、NoProfile、login:false。
- 原树已有codegraph.json、PersonalMenuInput/RealPlay相关tests改动及历史untracked，未碰；报告是唯一新增文件且在TEMP。未改Issue/PR、未提交/推送。
- 原树`src/EtgMultiplayerHiddenFloorEntry.cs:41`仍是旧目的地过滤实现；本轮不将隔离F1候选当成当前main，也不把F1问题混为鼠锁归属缺陷。

## 原票口径及读取范围

读取#12、#583、#1268、#1266正文及全部现有评论。

- #583 D18：个人持物/临时进度/支持；正文明确原生各端各付，不能套NORMAL扣钥匙。D19鼠奖励钥匙另列缺证。矩阵的“主机裁决后广播”不是已经定义“把一人的咬痕支付变成全员锁资格”的操作合同；当前用户再次明确各自付费，优先于此类概括措辞。
- #1268：已合PR1271的对象是矿洞盖板揭示、合法正常开启结果、三房及坑目标；正文强调保正常钥匙/咬痕钥匙消耗和主机换层。不能扩大为所有内部RESOURCEFUL_RAT锁已经共享/恢复。
- #1266：已合PR1271的对象是进入鼠层后的迷宫推进/落点/恢复和纸条答案；明确入口挖掘/运行时房间另核，不替代内层特殊锁恢复。
- #12：合法入口/真实换层和恢复总范围仍开放。旧注释/旧计划中实机、哈希和旧排期口径不覆盖当前用户只读授权。

API每次使用`limit=50`。#12正文comments=21，page1实际取到21个唯一评论：291、297、315、317、321、333、337、345、348、352、358、366、374、3129、3996、4053、4520、4959、5272、10291、21026；长正文分批补读。#583为3个：13013、17318、17343；#1268为20925；#1266为20919。请求page2时NAS返回了与page1相同的集合，另改limit也未产生正常分页。因此不能声称page2为空；以票面comment数量与page1完整唯一集合相符确认本轮全部现有评论已取，不无限重复请求。

## 调用链：买钥匙与用钥匙

1. `decompiled/ShopItemController.cs:131`的InitializeInternal依据SpecialKeyItem类型及RESOURCEFUL_RAT_LAIR枚举标记IsResourcefulRatKey。
2. `decompiled/ShopItemController.cs:512`进入个人咬痕购买分支；不足全价时`:531`只累积AMOUNT_PAID_FOR_RAT_KEY并扣掉当前个人钱，随后返回。这是分期付款，不等于已有本局钥匙。
3. 足价`:550`扣本人Currency、`:551`计个人付款，`:573`GivePrefabToPlayer把实际物品交给该interactor。
4. `decompiled/SpecialKeyItem.cs:15`Pickup调用PassiveItem原生Pickup并更新HUD；持物判据是本人passiveItems中有对应SpecialKeyItem。
5. `decompiled/InteractableLock.cs:185`RESOURCEFUL_RAT分支搜索**传入player**的passiveItems；`:192`取PickupObjectId，`:193`RemovePassiveItem，`:221`置本实例IsLocked=false，`:224`执行OnUnlocked，随后播UnlockAnimName。
6. `decompiled/PlayerController.cs:5588`RemovePassiveItem按id找到本人被动，`:5601`从本人集合删除/Destroy/重算stats。不修改伙伴库存。

以上链不需要把numeric id316编码成新同步协议；真实匹配靠类型和keyType。未读资产包，316在本轮只沿既有称呼，未重新证明prefab id。

### 反驳“SpecialKey同步能帮另一端开锁”

- `src/EtgMultiplayerRecoveryState.cs:134`CaptureRecoveryInventory在`:156`保存本人所有passives；`:410`ApplyRecoveryInventory、`:463`MountRecoveryItem恢复本人库存。是个人恢复，不是复制到主机/伙伴passiveItems。
- `src/EtgMultiplayerNpcShopRecovery.cs:447`CaptureNpcShopPersonal和`:464`RestoreNpcShopPersonal保个人ratKeyPaid/ratSeed；不会将分期余额直接变成SpecialKeyItem，也不会打开实际锁。
- `src/EtgMultiplayerRecoveryJournal.cs:248`inventory、`:253`shop是独立记录；不能把支付统计/库存恢复说成锁IsLocked同步。
- NORMAL耗KeyBullets；RESOURCEFUL_RAT耗SpecialKeyItem；NPC_JAIL耗additionalItems里的NPCCellKeyItem；RAT_REWARD耗ResourcefulRatKeys。四者在`decompiled/InteractableLock.cs:181`、`:185`、`:198`、`:212`分别实现，不能相互代证。

## 调用链：外部盖板到内部入口

### A. 外部矿洞隐藏盖板（已有明确衔接）

`decompiled/ResourcefulRatMinesHiddenTrapdoor.cs:280`LateUpdate在揭示完成后取消Lock.Suppress；`:305`看到该外部Lock已经解锁后调用Open。

`Open`的`:328`AddRuntimeRoomCluster创建TargetMinecartRoom、FirstSecretRoom、SecondSecretRoom；`:337`AssignPitfallRoom；`:397`AssignPitfallRoom把盖板格cellData.targetPitfallRoom指到本层运行时房；`:354`等待0.4秒后`:361`取消表面坑fallingPrevented。

联机链：

- `src/EtgMultiplayerRatTrapdoor.cs:48`安装LateUpdate/Open/cluster钩子；`:80`客机LatePrefix只收集本端挖掘贡献，不运行主机原生揭示裁决。
- `src/EtgMultiplayerRatTrapdoorState.cs:53`PublishRatTrapdoor在`:74`读取m_createdRoom，在`:75`发布Open/LockVisible及目标origin；不是发布内部SpecialKey锁IsLocked。
- `src/EtgMultiplayerEnvironment.cs:2803`分派kind19状态到HandleRatTrapdoorState；`src/EtgMultiplayerRatTrapdoorState.cs:160`看到Open后用ratTrapdoorReplay调用door.Open。
- `src/EtgMultiplayerRatTrapdoor.cs:227`允许这次主机结果回放；`:268`用TargetX对齐运行时cluster原点，`:233`对已挂起且落在新房的个人恢复位置续接。
- 表面入坑的`decompiled/PlayerController.cs:5918`GetCurrentCellPitfallTarget与`:5963`IsFallingIntoOtherRoom分支仍为**本层房间转移**，不要求跨层目的地字符串，也不是RESOURCEFUL_RAT内部锁支付。

因此“#1268没给入口广播，客机根本没三房/表面坑目标”的广泛断言已经被当前源码反驳。

### B. 内部SecretFloor/咬痕锁（原生个人门槛）

`decompiled/SecretFloorInteractableController.cs:82`Start逐个把WorldLocks注册到本房原生交互列表；本机真实PlayerController可以正常选择锁交互，不依赖网络ghost当interactor。

`IsValidForUse`在`:247`逐锁检查IsLocked及当前动画是否仍播放；`:214`Update在合法时置m_hasOpened、播开坑动画，并于`:241`取消实际坑格fallingPrevented。`:178`HandleTriggerEntered写LevelToLoadOnPitfall，`:135`飞行入口及`:300`Interact也读原生合法条件。

联机前缀不挡RESOURCEFUL_RAT个人付费：

- `src/EtgMultiplayerDoorLock.cs:207`非NORMAL直接放行，`:223`NativeLockInteract的host postfix状态也仅NORMAL。
- `src/EtgMultiplayerDoorLockWire.cs:166`请求校验只接受NORMAL InteractableLock；`src/EtgMultiplayerDoorLock.cs:886`开层快照收集也只NORMAL。`:946`解析能比较其他lockMode不等于有可达特殊锁请求/快照生产者。
- `src/EtgMultiplayerNpcJailKey.cs:25`只记录NPC_JAIL；`src/EtgMultiplayerNpcJailRecovery.cs:49`只保存NPC_JAIL已开锁。不是RESOURCEFUL_RAT。
- `src/EtgMultiplayerNpcInteraction.cs:32`guarded目标是ShopItemController、BasicInteractItemGiver、CrestDoorController、两个售/换枪服务；没有InteractableLock或SecretFloor。CanUseLocalNpc/NpcInteractionPrefix是本端服务准入，不是万能锁状态注册/广播。
- 当前src没有名为NpcGate的万能注册器；真正锁入口是DoorLock和NpcJail两套明确范围。原生WorldLocks注册存在，网络RESOURCEFUL_RAT目标状态注册未找到；这两个结论不矛盾。
- `src/EtgMultiplayerEnvironment.cs:3300`通用ENV索引按Minor/Major/Breakable/Table播种，trap另有TrapController家族通道，kind19是上述外部盖板专链。没有采集SecretFloor.WorldLocks/IsValidForUse/IsLocked的分支。锁继承BraveBehaviour而非MinorBreakable/MajorBreakable/BreakableObject，不能凭有Component就说ENV会自动抓到。

本轮未读游戏资源包，因此**没有独立证明**哪一个运行时SecondSecretRoom prefab的WorldLocks数组确含RESOURCEFUL_RAT，也未证明具体OnUnlocked绑定。这里只能在该真实绑定成立时使用上述源码链，不能用类存在替代资产可达性。

## 主机决定跨层、客机跟随链及覆盖矩阵

主机在合法内层入口后：原生SecretFloor直接/飞行LoadCustomLevel，或Fall缓存目的地→`decompiled/PlayerController.cs:6119`PitRespawn.LoadCustomLevel；`src/EtgMultiplayerFloors.cs:497`LoadCustomLevelHook走主机描述目的地、checkpoint/BeginHostFloor，`:776`建立并广播FloorDescriptor。

客机：`src/EtgMultiplayerHiddenFloorEntry.cs:35`拦本地SecretFloor直接/飞行加载；`:53`过滤本地跨层pit目的地。收到合法主机FloorDescriptor后，Floors的AcceptFloorDescriptor/TickFloors跟随链等待主机布局；`:1708`followingHostLoad=true，`:1724`InvokeNativeFloorDestination；`src/EtgMultiplayerBossRushFloors.cs:78`普通模式直接gm.LoadCustomLevel(floor.scene)。这一装载不调用本机RESOURCEFUL_RAT.Interact，也不再次核本机WorldLocks或持SpecialKeyItem。楼层ready判据是装载/布局/恢复，不是全员特殊锁已开。

| 可达条件/次序 | 主机侧 | 客机侧 | 是否建立确定矛盾 |
|---|---|---|---|
| 双端各自已买到实际SpecialKeyItem，各自开内层锁 | 原生消费本人item，开本人锁/坑 | 原生消费本人item，开本人锁/坑 | 否；当前前缀均不挡这种个人支付 |
| 客机先开自己的锁，主机后开并自然进鼠层 | 主机合法入口形成统一目的地 | 本地入口不独立选层；随后跟主机描述符 | 否；不要求客机再次付费；F1误伤为另一已立项边界 |
| 主机先合法入鼠层，客机买了item但尚未使用 | 主机自然加载 | 直接描述符跟随，item是否保留按原生库存 | 未证bug；各自付费是个人取得/使用规则，不等于全员必须先支付特殊锁的团队ready合同 |
| 仅客机有item/已开自己的锁，主机无item | 主机不因别人支付获得自己的本地锁资格 | 客机不独立发起换层 | 不是确定bug；由当前政策即可解释，不能私自授主机钥匙/入口 |
| 两人只累积分期付款，未拿到实际item | 原生锁不接受统计余额 | 同左 | 否；“已付部分款”不是“已有咬痕钥匙” |
| 外部盖板主机已开，客机迟到/重连 | kind19保持Open和目标origin | 主机状态重建三房/表面target坑 | 代码有明确衔接；无本轮实机/离线执行结果 |
| 客机用掉个人SpecialKeyItem后在矿洞重启，重新走自己内层锁 | 主机锁资格依主机本人支付 | 库存可恢复缺item；个人特殊锁解锁恢复未找到 | 条件性恢复疑点，见下一节；不报已证实软锁 |

“内部未广播”与“没有团队换层消息”是不同命题。当前主机真实加载→描述符广播已经存在，不能要求再广播一遍个人支付才承认跨层链存在。

## 尚未定性的恢复疑点（不是PASS）

源码可确定的部分：

1. `decompiled/InteractableLock.cs:19`IsLocked为NonSerialized并初始化true；正常消费会删除本人item且解锁内存实例。
2. `src/EtgMultiplayerReconnect.cs:520`PersistClientRecovery在合法状态保存个人journal；`src/EtgMultiplayerRecoveryJournal.cs:248`保存消费后passives，`:251`保存jail，`:253`保存shop。未找到RESOURCEFUL_RAT已开id/个人入口位。
3. 当前NPC_JAIL恢复只在`src/EtgMultiplayerNpcJailRecovery.cs:49`采该mode；`src/EtgMultiplayerRecoveryCommit.cs:491`回放也仅此专链。通用Door快照排除RESOURCEFUL_RAT；kind19仅恢复外层盖板。
4. `src/EtgMultiplayerReconnect.cs:754`以真实楼层装载后worldReady执行`:767`RestoreClientJournal；`src/EtgMultiplayerRecoveryCommit.cs:468`恢复库存，`:483`位置能落在合法FLOOR时恢复坐标，否则挂起等待运行时房间。

潜在触发链：客机本人item→RESOURCEFUL_RAT.Interact合法消费→journal记录item已无→进程重启并同层重建锁→个人库存恢复无钥匙，但个人内层锁未恢复开态。若此时主机尚未能选鼠层、恢复坐标仍在锁前/再次往返必须过此锁，则存在个人已付结果丢失风险。

仍需反驳/补证：

- 实际SecondSecretRoom/SecretFloor prefab是否就是这把锁、锁是否必经；本轮仅decompiled，未读取绑定资产。
- 重建是否确实产生一个新的locked实例，而非仍用内存实例/位置直接恢复到锁后已可继续。
- 主机已经进入鼠层时，描述符直接跟随可绕开旧矿洞锁；这种场景不能充作软锁反例。
- 主机尚未支付时等待主机本身是政策允许状态；要证缺陷应证明**同一客机原本已取得的个人开锁结果**丢失，而不是要求主机代付。

若上述实际触发被独立确认，最小修复方向应是：记录本人已合法消费的RESOURCEFUL_RAT锁/入口结果，并在本人同层恢复及三房重建后还原该实例；不复制item、不更改付款统计、不授其他端资格、不把全部特殊mode塞进NORMAL网络扣钥匙通道。本轮不实施、不建票。

## 本轮实际覆盖与遗漏

覆盖：原生咬痕分期/取得/个人被动消费，NORMAL/RESOURCEFUL_RAT/NPC_JAIL/RAT_REWARD区别；原生WorldLocks注册/动画门槛/开坑；外部盖板主机广播与三房target坑重建；当前DoorLock、NpcJail、Npc准入、ENV索引范围；个人库存/咬痕付款恢复与缺少特殊锁恢复记录；主机加载/描述符/客机跟随装载的相关调用链；四张原Issue完整票面评论。

未覆盖：游戏prefab/WorldLocks/OnUnlocked真实资产绑定、真实交互目标距离/碰撞可达性、实际Steam双端/输入动画帧序/网络时序、已用特殊钥匙后的重启重连实测、全部鼠层/迷宫/奖励锁与终局。未跑任何测试或编译，未用WINDOW，N/T不适用。

结论等级：**限定STATIC反驳成立；正常已付路径未新增确定缺陷；个人特殊锁恢复保持UNVERIFIABLE，绝不记PASS。**
