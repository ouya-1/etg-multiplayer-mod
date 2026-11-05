# A：元进度与存档归属

更新：2026-11-06。#492基线`cb449b38`，协议176已交[draft PR522](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/522)；#512仅快进自有父候选`ce33b14d`，协议178已交[draft PR525](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/525)。A当前38项，不从V47重做。C45项已有draft PR472/479，B/D未完成。主题PR保持open，不合并、关票、发行、部署或推main。

## 边界与事实源

- 原任务禁止游戏/Steam启停、真实存档读写/复制/迁移/删除和真实Save/SetFlag/SetCharacterSpecificFlag/RegisterStatChange执行。普通CLR替身和只读程序集引用/Cecil允许，不执行游戏方法体。
- 主树tracked dirty或EtG运行只读/Issue；每段编辑/验证/提交/推送同次重核空闲。#492/#512各独立worktree，主树不切分支、不reset/rebase/覆盖他人工作。
- 主树CodeGraph优先，独立树无索引；相关Issue正文/全部唯一评论核count，全状态Issue/PR/里程碑分页。反编译是原行为事实源，实际资源UnityPy只读；wiki raw403用Jina正文，不混续作或无正文名称。
- 持久化统一**未验证，需实机并先备份存档**。静态/替身/编译/IL不代正常双端或磁盘验收；未用WINDOW，N/T不适用。

## 当前矩阵（38项）

| ID / 子项 | 归属 / 进度 | 原生与当前合同 | 结论/剩余 |
|---|---|---|---|
| A01 全局flags | 个人 / 回写各自存档 | GameStatsManager22/450；HostCheckpointState301；#14 E14 | 既定：生成上下文不复制m_flags |
| A02 角色flags | 个人 / 回写各自存档 | GameStatsManager480/499；Past replay；#108–114 | 既定：账号/角色保真，不授所有Past |
| A03 session统计 | 个人 / 回写各自存档 | GameStatsManager422/324/201；checkpoint275；#7 | 既定：原增量与恢复不混 |
| A04 成就提示 | 个人 / 回写各自存档 | GameStatsManager465/1081；#14 | 沿原生：合法writer触发原条件，专项逐项核 |
| A05 Boss首杀 | 全队共享 / 回写各自存档 | AIActor2970/2976/2983/3019；ReplicaLifecycle28/37；#504 | 已定待实现：1/4，普通22旗标与Bro/Statues直接writer，不凭bar/enum授所有 |
| A06 Dragun个人条件 | 个人 / 回写各自存档 | AIActor2984–2996；#505 | 已定待实现：1/4，Robot/Bullet/Eevee本人；Blessing/Turbo留B，不加存活门 |
| A07 原生击杀累计 | 全队共享 / 回写各自存档 | AIActor3013；Combat1054仅mod账；#506 | 已定待实现：1/4，只真实原1，不用更早ProcessKill或整个奖励返回代事实 |
| A08 mod击杀结算 | 主机权威 / 仅会话内临时 | Combat1054/1123；#436 PR437 | 既定：致命信用/世界Boss总数，不写个人永久累计 |
| A09 KillsThisRun | 个人 / 仅会话内临时 | HealthHaver741；DeathPage240/248；Lifecycle439 | 既定：旧双人页不代永久ENEMIES_KILLED |
| A10 倒地次数 | 个人 / 仅会话内临时 | PlayerController4458；Lifecycle525；#413 | 既定：救起倒地不永久+1 |
| A11 普通最终死亡 | 个人 / 回写各自存档 | PlayerController5096；#486 PR496 | 已定待实现：2/4，22/0替身/IL10/full仅离线，Pig/Clone/Past与持久化未验 |
| A12 Frifle普通猎杀 | 个人 / 回写各自存档 | AIActor2970/2974；MonsterHuntProgress108；#492 | 已定待实现：2/4，41/0替身、19/0只读IL、PlanOnly/full及独立静态已收；原生/持久化未验 |
| A13 石柱/领奖 | 个人 / 回写各自存档 | StatueDeath135/139真Kali；实际35114/原3/GUID空；#512/#10 | 已定待实现：2/4，组资格本人原任务一次，84/0替身/29/0只读IL/full仅离线；36014/5币只原NPC领奖 |
| A14 铁匠四材料 | 个人 / 回写各自存档 | base_forge实际FSM；348/351/349/350→50105..08；Take34/49/70；#10 | 沿原生：先取后写，四true→Spawn303→50120；世界领取/路线未验 |
| A15 机器人电视 | 个人 / 回写各自存档 | 同FSM TestPickup409→Set51101→Take409；#10 | 沿原生：本人解锁，原先Set后Take非原子，不代实际消费/可选 |
| A16 Ox跨局层数 | 个人 / 回写各自存档 | Dungeon458→RobotArmQuest19/107；MetaShopkeeper末写40502/01；#10/#14 | 缺证/移交：保本人5→0/Forge前置，不复制host层数；未绑Dumbwaiter不当活跃根因 |
| A17 臂/气球持有 | 个人 / 仅会话内临时 | 415/416入additionalItems；PickupState35/50拒kind0、Pickups203未纳；#10/#13 | 缺证/同步移交：原AllPlayers可跨本地人，UsePuzzleItem只删指定列表，不称双端对称消费 |
| A18 Tailor/Tinker | 个人 / 回写各自存档 | SherpaDetect47/Take53/75；Shortcuts | 沿原生：同一内部Elevator Sherpa，付款个人，世界进入留B/D |
| A19 霸权币余额 | 个人 / 回写各自存档 | CurrencyPickup131；FourPlayerMeta22/114；#14 | 既定：只实际拾取者，不套普通coin共享 |
| A20 前厅meta库存 | 个人 / 回写各自存档 | MetaShop273/278；ShopItem630/649；#10 | 沿原生：买者本人unlock |
| A21 偷窃解锁 | 个人 / 回写各自存档 | ShopItem604/607；#10/#442 | 既定：行动者，不以仇恨广播授全队 |
| A22 角色可选/续局费 | 个人 / 回写各自存档 | 9实际prefab、原5/7费用；#494 PR514 | 已定待实现：2/4、draft已同步，本人继续不再收费；正常unlock/费用不动 |
| A23 服装/枪皮肤 | 个人 / 回写各自存档 | 7具CharacterCostumeSwapper25/112；AlternateGunShrine70 | 沿原生：本人过去与皮肤位，PS special恒false，不以无实例控制器代绑定 |
| A24 Ledge任务 | 个人 / 回写各自存档 | shared_auto_002实际28525true/28540false→Reward Set28540；#10 | 沿原生：领奖无Spawn，Cultist7拒绝；正常交互未验，不造全队任务 |
| A25 Hector | 未裁 / 未裁 | 无已绑定具名源/FSM或可靠对象 | NO_SAMPLE：不猜Hegemony/Ledge或宣称不存在 |
| A26 六角色Past | 个人 / 回写各自存档 | Pilot284/Marine251/Guide270/Convict332/Robot265/BulletPast360 | 缺证：场景与参与者须B闭环，replay屏障保留；不凭缺grep批量加guard |
| A27 Cultist过去 | 个人 / 回写各自存档 | CoopPast96/123/124；Stats504本地P2 | 缺证：四网络席不是原P2，不因缺P2授全员 |
| A28 Infinilich终态 | 个人 / 回写各自存档 | Infinilich230/264–266/281；BossDeath通用白名单；#99/#12 | 缺证：角色/模式/10meta分开，白名单不证真实Clockhair终点或writer执行 |
| A29 本人原槽续局 | 个人 / 回写各自存档 | SaveManager28/213/313；#480 PR482 | 已定待实现：2/4，协议173、hostA/clientB合法；结构/持久化BLOCKED |
| A30 楼层继续/永久档 | 主机权威 / 仅会话内临时 | SaveButton；GameManager1561/1574；checkpoint275/284 | 既定：主机楼层边界，不回滚永久flags，不任意房间恢复 |
| A31 Boss EncounterCount | 未裁 / 未裁 | Stats1036/1048真实GUID原+1；AIActor3027在Rewards前 | 缺证：CatThrone实际>20/wiki10、Ticket>20/wiki20冲突保留；GullSummon无Trackable |
| A32 永久清层次数 | 全队共享 / 回写各自存档 | Dungeon1410–1458原14tileset；AIActor3187–3212；#508 | 已定待实现：1/4，只真实FloorCleared原+1，不复制旧总数，不重放Challenge/Beetle |
| A33 到达层/开局次数 | 个人 / 回写各自存档 | Dungeon483/826/832/841/842/884；GenerationAuthority30/35/531 | 沿原生：各端装配仍原FloorReached；RAT先+1、仅NONE再+1，Castle attempts/runs分开 |
| A34 Ruby永久重铸 | 个人 / 回写各自存档 | base_forge Take440→Set51501→Give440；Passive RequiredFlag51501；#10 | 沿原生：本人升级，Pickup缓存与写位分开；真实重给未验 |
| A35 Master无伤记账 | 未裁 / 未裁 | RoomHandler1376房旗、1439资格、1486永久stat/1487 run；Pickups1087只run | 缺证：生成记账不等拾取，跨端房级无伤与账号资格未闭环，不私授或删已有补记 |
| A36 Key专门累计 | 全队共享 / 回写各自存档 | KeyBulletMan65/67，实际Key67/Chance-1；PegasusBoots526原>14；#515 | 已定待实现：1/4，每次真实writer原+1给在场各档；Cheese原可两次，不按actor压一次 |
| A37 原生TIME_PLAYED | 个人 / 回写各自存档 | PlayerController2040/2042本人Primary、排暂停/加载/生成；Stats123；#440 | 沿原生：本人unscaled累计，不复制host秒数或改mod elapsed；落盘未验 |
| A38 COMPLETION_TIME | 未裁 / 未裁 | TrackedStats21枚举；实际decompiled全文仅枚举命中 | 缺证：producer/consumer未绑定，不用TIME_PLAYED/mod結算代入 |

分类：既定9、沿原生10、已定待实现10、缺证8、NO_SAMPLE1，共38。当前具名范围不是全成就/stat穷举或功能完成率；普通世界事件主机裁决后广播，不强塞B模式支持承诺。

## #492当前最小候选

采用个人 / 回写各自存档 / 主机裁决后广播。共享的是原AIActor奖励链真正进入ProcessKill的资格，不是主机任务增量。主机任务不同、为空或已满仍发；客户端自己的ActiveQuest.ContainsEnemy→原ForceIncrementKillCount，原数量/上限/Complete/通知保持。石柱#512、领奖#10、其它stat#506/#515不混。

- 五产品源：新`EtgMultiplayerHuntProgress.cs`只观察ProcessKill postfix；Mod接安装/更新/分发/校验/显式离会清理，World接payload与ACK；Protocol176、Plugin0.176.0、Event/ReliableNoNagle两policy。开放各主题E5/E6占用已核，不混其它候选。
- E5 48B：header、独立eventId、事件时recipient originBinding、32位ASCII原EnemyGuid；E6 ACK12B。run envelope沿现有wire/epoch/source；不重写同层门或全局writer屏障。原Contains精确字符串保持，不用Guid归一化。
- 事件观众固定当时已分配/未超时/可发连接的handle/binding；只给该连接重发与ACK，换绑定或离开不补旧事件。客户端nonmatch/空任务也消费ID，不在换任务后补旧事；同run换层保留applied，wire/epoch变清delivery而不改个人任务。ACK只确认个人消费尝试，不代磁盘落盘。
- 实际HuntData62目标均32位小写；安装261个AIActor只有四雕像子体空GUID。原StatueDeath147→HealthHaver1305/1314→AIActor2120/2949/3034/2974可到普通ProcessKill；首稿固定32编码会越界。仅一行排已证空串，原A12本就不计，A13仍另票；不加null/长度/大写/格式理论guard。
- r1 CLR编译失败exit1（三条缺ReliableTransactionReceiver），测试未执行；PlanOnly首次冲突参数被拒无产物，随后正确PlanOnly exit0。旧失败保留。新r2纳真实ReliableStream依赖/石柱负控：完整产品文件、Protocol/Policy在普通CLR执行41/0、compile/test exit0；native completion/transport/clock/peer owners显式替身。PlanOnly r2 exit0/390源63PNG18引用，仅输入资格。
- 独立静态五源未发现其它实际root缺陷；full r2 exit0、390源63PNG18引用、0错误/73既有警告，编译器真实退出/drained，独占TEMP DLL保留未部署。首次只读Cecil19/0、csc/checker exit0；真实native资格/Contains→Force/原回调及候选安装/分发/清理接线已核，未执行游戏writer。先前未运行的auto-property假设修正为get_IsTransmogrified，实际IL确认，未制造假失败。S2只按这些离线条件勾选，N1/N2保持未勾；真实Harmony/任务/恢复/落盘仍未验证。

## #512当前最小候选

选择个人 / 回写各自存档 / 主机裁决后广播。只在真实`MonsterHuntProgress.ProcessStatuesKill` postfix观察权威调用，主机原方法保持，不再给主机写一次；客户端kind1直接调用本人原`ProcessStatuesKill`。原35114、数量3、上限、Complete/通知由原方法保持。不同/空/满host任务仍发资格，不复制任务、flags或历史进度，不重放Boss死亡/修改控制器m_level。领奖36014与5枚世界币继续#10，普通累计/清层/解锁不纳本票。

- 独立树从origin/main创建，再仅快进自有已审PR522父候选`ce33b14d`；child draft以`fix/492-personal-hunt-progress`为base，父PR继续draft/open未合并。三产品源HuntProgress/Mod/Protocol共34增13删；普通和组两个真实来源共用`PublishHuntProgress`，不是通用meta engine/ledger。协议178/plugin0.178.0，避让#521在途177；不新opcode。
- E5 `[6]`：kind0保48B/原GUID，kind1为16B/eventId/recipientBinding/无GUID。接收边界按kind精确长度分派，组不读GUID；E6仍12B、复制头后明确`[6]=0`。两kind共用同run事件号、固定事件时连接观众、已有ACK/0.35s重发，nonmatch/null任务也消费ID；同run换层保留，换wire/epoch清delivery。只消费本人的原任务，不拿ACK代原进度或落盘。
- 04:30–04:42 EtG活动仅只读/Issue；04:46:15同次main0/EtG0后写首稿，04:48:02同次空闲只修未执行runner计数84。独立静态主路径无已证root缺陷，源码检查数不是执行。首次执行入口前遇游戏活动，四输出未创建、未运行；04:49:58再核空闲通知按每段独立fresh门执行新r1，不重跑父票已结束窗口。
- 本票新CLR r1：完整Hunt产品文件/Protocol/Policy/ReliableStream，实际84/0、csc/test exit0；原任务完成、transport、clock和peer/session owners显式替身。覆盖四空GUID不产事件、真实group source、本人不同/空/满/3组原限、普通/组共用事件号、ACK归零、重传/晚加入/换绑定、新run与kind/长度/旧revision负控。不执行游戏writer，不把手算模型当产品行为。
- PlanOnly r1 exit0：390源/63PNG/18引用，仅输入资格；full r1 exit0、0错误/73既有警告，compiler真实EXITED/drained，唯一私有候选保留未部署。首次只读Cecil r1实际29/0、csc/checker exit0；原35114/上限/Complete、真实Kali/m_level/单次源调用及候选两postfix、本人ProcessStatuesKill/普通Contains→Force/安装/分发/清理已核，只读安装模块和候选，不执行任何游戏方法体。

S2仅按上述离线条件勾为2/4（本轮+1），N1/N2保持未勾；真实Unity/Harmony、正常组完成、双端任务、落盘与恢复均未验证，需实机并先备份存档。未用WINDOW，N/T不适用。

## 其它A候选与专项缺证

#494产品`a14cd630`、文档tip`0a4d180b`、[draft PR514](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/514)已同步open，2/4。本人续局免再5/7选角费，两源13增/5删；原unlock/新费用保持。替身21/0、只读IL14/full及独立已收不重跑；IL包装读缺compile.log返回1仍保留。主机成功快照覆盖临时fee，不能称所有旧恢复都永久双扣；普通client落盘未验。

#480 draft PR482/2/4（协议173）保43/0替身/IL21/full，结构/持久化BLOCKED；#486 draft PR496/2/4保22/0替身/IL10/full，Pig/Clone/Past及旧补正失败不改写。#504/#505/#506/#508/#515均1/4只静态，无产品/测试/PR。A14–17/24/34真实NPC服务已落#10，纯同步不另票、不复制host任务。

Master三账分开：1376无伤flags有NONE门；1439 Master资格无该门，但1397排Past/Hell/Rat，还依非Chest且RewardPedestal/未给Master。1486永久stat与1487 run在生成时写；PlayerDamaged4263只本端置房级受伤，src未维护该字段。产品个人拾取1087只增run，setter982到5授Lead God；恢复赋值/Robot护甲/passive flag不代永久stat。wiki明确不必拾取，跨端无伤与账号资格保缺证，不私授或删已有补记。

Key实际67/Chance-1，Springheel原>14与wiki15一致；Cheese127先Force、130再通用奖励，原两次可能保留。A26原六Past角色writer保留，Pilot/Marine/Robot客机终点链缺证，不批量加屏障；Infinilich通用白名单不证Clockhair终点/writer已执行。

## 交付与清理

#512当前2/4（本轮+1），S2仅离线。八明确路径提交`d467e3d1`经index/待推提交安全检查，04:56:58暂存、04:57:12提交、04:57:27推送均同次fresh main0/EtG0；只推主题且远端tip一致。04:58:00再核空闲开放child draft PR525，以PR522主题为base，回读draft/open/未合并和八路径。两当前文档补链接另作安全主题提交；不向main推送，不合并/关票/Release。#492/#494已同步，旧验收/失败不重跑或改写，不提供main同步保证；总A–D未完成。

本票输出事前限定TEMP `etgm-492-p176-20261106-0145-*r1` 与 `0400-*r2`；旧失败轻量结果、当前候选/最小证据保留，编译scratch由现役#414工具清。收尾六个实际输出根核绝对路径/祖先、重解析点0、本用户owner/活跃消费者0；test EXE/Cecil副本可退役但既有TEMP删除保护拒绝不换法重试，历史local现役ApprovePlanSha256门BLOCKED，不用worktree remove递归旁路。不统计回收量/hash，不碰正式插件、资源、存档配置或.codegraph。

#512新四输出根事前限定TEMP `etgm-512-p178-20261106-0448-tests-r1/plan-r1/compile-r1/il-r1`（各独立目录）；04:55:31只读核全部绝对路径/祖先与子项重解析点0、同用户owner、活跃消费者0。保最小结果/日志和唯一私有候选，Plan/full scratch由现役工具清。CLR EXE/IL EXE/Cecil副本为可退役残留，但既有TEMP保护拒绝不换法续删；worktree历史385条tracked local已materialize，旧hash门BLOCKED，不用remove绕过。未统计回收量，不碰正式插件、资源、存档配置/codegraph；清理不改变离线/原生判定。
