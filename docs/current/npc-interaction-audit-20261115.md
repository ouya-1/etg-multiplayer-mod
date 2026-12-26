# NPC 交互审查

2026-12-26 #3525 贝洛驱逐（待审）。原生在按键动画停播时检查异房封锁。主机现在同帧检查客机房间，保留原生禁传。基线 ff79cc82a 在动画中封房、结算前清房时主机和消息仍禁传，客机夹具驱逐 0 次。修复后两处均允许，客机调用一次 EscapeRoom。持续封房、刚封房、同房和原生禁传对照均过。覆盖更新前缀、发布、编解码和回放，房间与动画用替身。BuildOnly、Core 串行 11/11 通过，实机未验，未用 WINDOW。

2026-11-16 #1158发行复核：Winchester已合1147后独核确认原生Start覆盖保存属性、末弹未回绑与等待条件偏离；隔离修复597dfa3c并整合，25场景732/0、五变异及真旧四组有效失败，非实现者独核接受。526源完整编译过，已PR1160合入并发315，真实下载双包391项通过。其余NPC测试依赖维护见[1158报告](../../tests/NpcReleaseReview1158.md)，原输入3500检查及GunSoul尾段后690检查分记。Synergrace/Lost/医生本人普通服务恢复仍缺口，商店0/4及旧失败保留；[累计说明](RELEASE-v0.315.0.md)、[证据](evidence-release315-20261116/verification.md)。

2026-11-15，起点 `56237532`（wire255/compat284）。用户要求通读项目，找出联机 NPC 交互的错误、不一致、低效和过时内容；确定项修复并交 Issue/PR。总目标仍在进行，不以本轮工具修正或少量回归代替整个审查。当前不做实机、部署或发行，未用 WINDOW。

## 覆盖与边界

| 范围 | 已读内容与当前结论 |
|---|---|
| 对话准入、选项、输入/HUD 锁 | 通读 NpcInteraction、NpcTalkAdmission、NpcResponses、NpcConversationLocks、CrestConversation；对照 TalkDoerLite、BeginConversation、EndConversation、DialogueBox 及对应测试。普通路径已有保护，未随意删除。实际铁匠 FSM 已绑定脚本自动 locked 缺陷，另 #994 修复。 |
| 交易与恢复 | 通读 NpcTradeLedger/Wire、NpcTradeAdmission/Network/Storage/Delivery、NpcHostJournal/Checkpoint；追读恢复、库存、楼层、生命周期和网络入口。独立核到主机倒地、奖励落地顺序、半配方重建和不变 Query 的问题，分项列于下表。 |
| 扣枪、配方、奖励来源与 giver | 通读 NpcGunActions/GunPayment/MuncherCycles/Contributions/RewardOrigin/Receipt/Delivery 及对应测试；对照 GunberMuncherController、WitchCauldronController、BasicInteractItemGiver、LootEngine、GunInventory。既有精确实例扣枪、复用周期及 ForceAsExtant 正常路径保留。 |
| 外围 NPC 服务 | 已读商店九类BaseShop与ShopItem购买/偷窃支路、Bello/Sell、Winchester全部15房型目标/枪弹结束、挑战、前厅模式、铁匠/Frifle/Ox/Ledge/OldMan/Tinker及Vampire/Lost/Doctor/Albern；具名资产和实际行为见[外围记录](evidence-npc-audit-20261115/peripheral-services.md)。确认满栏赠物来源与Albern解封新缺口；Vampire本人收款/扣血、Frifle前厅领奖暂无破坏证据。仍核商人变体、Gunsling与远端演出；不以名字扫描充当覆盖，老者#470、镜头#500、BossRush#629原缺证保留。 |
| 验证工具 | 已合主线及各冻结候选分别记录完整编译；Bowler/Ox最新组合结果不复用旧构建。编译不表示逐文件行为审查或全部NPC可用。NPC旧runner/替身覆盖按具体消费者迁移，已完成IL、回复、Tinker等现役入口，剩余不盲跑。 |

本工作树无 CodeGraph 索引；安装主仓已有索引只用于定位，结论逐处对照当前工作树。游戏父目录 AGENTS 不存在，保留本仓 PowerShell7/禁 profile 等现行规则。反编译源码仅只读，不进入提交。

## 确定发现与处理

| 发现 | 处理与证据边界 |
|---|---|
| #986 旧检查与现役代码冲突 | 已经 PR993 合入并关闭，3/3；无调用的 `Audit_NPC05_08.ps1` 退役。IL runner 显式指定候选、取消哈希；客户端格式改12，Calls正确处理extern无Body。独立完整编译、175/0及静核完成，首轮失败保留；不是原生交互验收。 |
| #989 奖励死分支及重复工作 | **PR995合入，3/3关闭。** 删除恒handled之后的旧host Track/Publish死路径；真实授权路由对published短路，停止重复编码/分配。夹具已改为执行现役路由，generation免写盘的既有事实保留。 |
| #991 原生奖励落地丢失 | **PR995合入，3/3关闭。** 维护先绑定后落地时，补写同一原始debris的native.grounded，保落地前拒领、外来debris拒绝及领取后导出。与#989共用285项修前41失败→修后0，真实网络/原生入包未验。 |
| #992 主机倒地阻断活客机 | **PR996合入，3/3关闭。** 主机账本读取/写入及复核按世界条件判断，不要求主机角色存活；实际付款/领取者条件和库存错版拒绝保留。85case修前12失败→修后0，库存/贡献codec及文件外封装仍是替身。 |
| #994 铁匠脚本自动锁定对话被拒 | **PR997合入，3/3关闭。** 实际Blacksmith FSM-3872438279788387988的54 Explain、71 Wait3（End→Begin→Wait）已绑定；Normal/Default自动关联恢复并继续现有租约。71项修前5失败→修后0及16负控通过，实际剧情未验。 |
| #1004 普通吞枪机第一枪后重启客机 | **PR1017合入，3/3关闭。** 在第二次授权扣枪前以同交易Paid+Removed证据恢复第一prefab槽及贡献上下文，不重扣第一枪。r2修前275项/55失败→候选296/0，独核接受。r1的289/61→310/5保留：唯一余项为不符合真实生命周期的换玩家保旧cycle模型；修正模型后另记r2。 |
| #1003 不变 Query 回包重复快照 | **PR1017合入，3/3关闭。** 仅变化才替换整表/增generation，保授权动作与待持久化重试；独立19case/485项修前142失败→候选0，限定静核接受。最终字节比较本来会免写盘，不误报重复写文件或未测帧率收益。 |

第二批四票已PR1017合入并按源码/离线3/3关闭，源码已合入、实机未验；本表不是关闭总目标的证据。未核完的外围服务、实际资源与缺证保留，既有 #10 总表不因子票合入关闭。

## 外围候选，继续独立反驳

各项分别记录已交付与仍待修边界；具名源码/资产线索不自动等于原生验收。确定最小完整修法后关联 Issue/PR，不先开无修复的空票。

| 候选 | 实际入口与需核闭环 |
|---|---|
| #1059 客机个人服务箱及缓存/变体 | **PR1066合入、源码/离线4/4关闭，实机未验。** Synergrace/Dodger箱保本人来源，枪克隆已领标记、缓存两阶段恢复/Active Drop接续；Mimic/Glitch走主机实际原生入口和现账本。个人477/0及七有效负控，最终Ark419/Truth61正控、compat294组合497源编译0错/102警告及独核完成。Glitch后续layout链仅静核。[证据](../../tests/NpcPersonalRewardSources.md)。 |
| #1059 主机个人地面奖励被全队重掷 | **同PR1066已修。** 铁匠具名303来源从Spawn到本人领取保持，已领取后正常丢出仍分享；不全局排除物品ID。 |
| #1002 Bello未变化快照覆盖本地偷窃失败 | **PR1017合入，3/3关闭。** 按PresentationOwned管理接管，偷窃失败恢复本地动画及离店，消费较早/同阶段共享包但不回退本地。r1候选223项仅旧协议负控失败：当前协议255使旧赋255没有损坏数据；改为翻位真负控后r2修前223/111失败→候选223/0，静核接受。r1失败保留。 |
| Bello 表现包写个人解锁（撤回） | 初审按“未参与开枪”判缺陷过宽。独立回读#442正文/4评论及原生ShopItemController:155、BaseShopController:766：共享Gone对本地未解锁Payday货物本来就写旗，无开枪者或实际购买要求。保留现役行为，不私加参与掩码；货位索引错配另需正常反例，本轮未证。 |
| #1001 Daisuke客机付费模式被主机覆盖 | **PR1017合入，3/3关闭。** 具名TakeConsumable付款拦客机并RESTART→Idle/End后提示房主发起，保主机/单机和其它服务。实际付款/收尾方法配真实Harmony回归112项修前51失败→候选0；FSM调度/存档/UI仍为替身，完整编译及独核完成。 |
| #1013 客机卖出缺PitDweller原生回应 | **PR1020合入，3/3关闭。** 在操作者客机当前楼层成功终包/缩小完成时发一次原生playerSoldSomething，不重跑出售/金币；旁观客机无新增，主机原生回应保留。具名PitDweller Passive/Unlocked资产已绑，116项修前4失败→0、两个负控分别4/8失败，完整489源编译0错/102警告及独核完成；实际FSM/UI未验。 |
| #1021 Tinker合法空选项事件被拒 | **PR1025合入，3/3关闭。** 移除两行误拒，保数组/索引/选中事件身份及会话租约检查；四层16个实际顺序状态[空,"no"]与PlayMaker null语义已绑。65项修前12失败→0、14真负控、compat285组合489源编译0错/102警告及175项IL/0失败、独核完成。实际FSM/付款/四层解锁未验。[证据](evidence-npc-audit-20261115/tinker-inputs.md)。 |
| #1035 Ox同层新进程恢复遗漏持有物 | **PR1040合入，源码/离线3/3关闭，实机未验。** 独立12case/41项0失败、Capture/Restore/双接线负控11/20/22失败及静核。flags高两位保存415/416，同层静默装配本人持有与气球、退役当前场景同种重生来源，保跨层清空/另一类/他人持有。不是整个Ox任务验收。[来源和证据](../../tests/NpcOxRecoverySources.md)。 |
| #1026 Bowler入口彩虹箱两端存在性不一致 | **PR1040合入，源码/离线3/3关闭，实机未验。** 主机描述符提供Rainbow判断，保原生排除及客机本机偏好，checkpoint复用native.rainbow；修前112项/36失败→0380候选113/0，最终9场景177/0、独核成立；兼容288/0.288.0组合492源编译0错/102警告。Rainbow不另增磁盘字段，Ark带format13，不称整体布局未变；不改#534八选一。[证据](evidence-npc-audit-20261115/rainbow-inputs.md)。 |
| #1027 Tonic恢复后Turbo修饰丢失 | **PR1032合入，3/3关闭。** 重建ownerless列表时清三个原生缓存，随后原生LateUpdate重建瞬态修饰。真实同一玩家恢复即触发，280项修前105失败→0，完整489源编译0错/102警告、独核完成。普通开关免费、付费为个人镀金；不写瞬态修饰入保存，不改模式偏好。实际倍率/帧序/完整装备未验。[夹具与证据](../../tests/NpcTurboRecoveryTests.md)。 |
| #1065 监牢392来源及同层恢复 | **PR1071合入、源码/离线4/4关闭，实机未验。** kind4接本人来源/自动领取/掉坑，CJ13兼容12保存已持/消费、个人锁/真旗及inactive NPC状态，首次安装后保后续状态。r2为69/0与四负控，最终499源编译、个人477/0及修订schema21/0/独核成立；旧19/0的无效nested边界保留。[证据](../../tests/NpcJailKeySources.md)。 |
| Sorceress祝福不同（反证） | 实际6 Meta购买本人CharacterUsesRandomGuns，#575/#634允许主客祝福不同，现恢复已有个人flags捕获/还原；不能把个人祝福未复制主机当缺陷。监牢→前厅与所有模式组合仍未全核。 |
| #1059 Lost/医生满栏赠物来源丢失 | **同PR1066已修。** 具名Gift/Empty Bottle的GiveToPlayer溢出到本人领取保来源，保原生物品选择/容量/纸条及直接入包；不全局排除558。 |
| #1046 Albern回答后的解封不共享 | **PR1055合入、源码/离线3/3关闭，实机未验。** 现环境通道接共同解封入口，保原生时点/原请求账本，补终态、Opened先到、晚生重放及coop锁恢复。独立61/0、七真负控、静核接受；组合291完整494源编译通过。旧ChestRevival缺Sell接口、Fireplace owner门阻断保留，不称其它环境回归通过。[证据](../../tests/truth-chest-freeze.md)。 |
| #1047 指定枪恢复 | **PR1055合入、源码/离线3/3关闭，实机未验。** PickupState bit16保实际MinusOne语义，恢复后禁丢卖并可由有效checker成功/失败原逻辑清理。独立165项修前40失败→0、静核及组合编译完成；完整新进程任务FSM未验。[证据](evidence-npc-audit-20261115/gunsling-recovery-inputs.md)。 |
| #1058 Gunsling客机临时挑战 | **PR1064合入、源码/离线3/3关闭，实机未验。** OwnerProfile上报原生目标，主机按King injection/fallback启动现组；离房保任务、清空退休。同层保快照序号、None记水位，避免结束拒收/UDP迟到重启。101项/八负控，追加定向133项旧14失败→0；compat293最终496源编译0错/102警告及独核成立。原完成只需目标清空，付款/后来TalkingPlayer奖励保留；真实Singleton调度/网络/效果未验。[证据](../../tests/gunsling-challenge-freeze.md)。 |
| #1073 侍从满栏赠物来源 | **PR1075合入、源码/离线3/3关闭，实机未验。** 原Gift and End满active栏落地漏个人来源，现具名caller复用原来源链，保当前领取者/领取后Drop分享。旧82项10失败→新106/0；最终compat298组合499源编译0错/102警告及限定静核完成。另补#1065空rooms早返回保held/flags，未测耗时收益。[证据](../../tests/NpcPersonalRewardSources.md)。 |
| #1081 甲虫清层概率 | **PR1082合入、源码/离线3/3关闭，实机未验。** 客机清层事实按本人真实资格更新五主层概率，原stat/ACK/去重及Used概率保留。53项旧5失败→0，最终compat300组合501源编译/独核完成；另空NPC待办免List分配，无实测性能收益。商店概率持久恢复另继续。[证据](../../tests/NpcBeetleProgressSources.md)。 |
| #1096 秘密房Manuel满栏赠物 | **PR1097合入、源码/离线3/3关闭，实机未验。** 实际Tutorial Knight Intro FSM/Set Mode的Dave赠物补本人来源，保领取后Drop分享。旧82项10失败→新106/0，最终compat302组合501源编译及限定独核完成；这是秘密房赠物，不是教程Boss战。host真实sweep/client手调ObserveLocalDrop等边界见[证据](../../tests/NpcManuelRewardSources.md)。 |
| #1076 Gunsling完整任务恢复 | **PR1079合入、源码/离线4/4关闭，实机未验。** Paid、四类型/fallback/已给枪实例、Gift三个实际完成点与未领地面、inactive原生FSM调度退出均限定核验；行为192/0、合法schema26/0、七有效负控，全票独核接受。最终含并行武器组合304完整502源编译过，CJ14接受13/12、HCP14；首次Init仅静核、首编译失败与旧suite缺口保留。[证据](evidence-npc-audit-20261115/gunsling-task-recovery-results.md)。 |
| #1100 医生旁观演出与同进程重连 | **PR1102合入，源码/离线3/3，实机未验。** 真实协程/瓶碎片/各患者fairy纯显示、本地服务优先及终态保留，真实分席→ready补报离线完成且静音。表现77/0、重连24/0、五有效负控与全范围独核完成；最终医生+爆炸compat306组合505源编译0错103警告。首CS1739/CS1513编译失败保留，像素/声音和真实网络未验。[证据](../../tests/NpcDoctorPresentationSources.md)。 |
| #1091 Ox个人来源及阶段恢复 | **PR1093合入，源码/离线4/4关闭，实机未验。** 本人资格、真实敌人分配/奖励、原生领取组合及自然消失恢复，保既有已持装配。业务150/0、真实旧12/13/14与新15格式106/0、十一有效负控及全票独核完成；最终compat307/CJ15/HCP14组合508源编译0错103警告。旧r3无限重造缺陷保留；物理敌人死亡、真实网络/磁盘未验。[证据](../../tests/NpcOxSourceSources.md)。 |
| #1106 Blockner具名开战与战后结果 | **PR1107合入，源码/离线3/3关闭，实机未验。** 主机原FSM开战、Boss及骑士清场后NPC终态/完成旗；五正常入口缺陷已修。独立148/0、十六有效负控、全范围和最终合解静核完成；含链电/Steam的309组合511源编译0错103警告。实际伤害/PlayMaker图/网络仍为明确边界。[证据](evidence-npc-audit-20261115/blockner-tests-freeze.md)。 |
| #1052 六个旧验证入口 | **PR1056合入，工具/源码离线3/3关闭，实机未验。** 五现役runner移除工具hash门、明示输入/独占输出，七结果场景沿真实共享提取；API compile退役。正控97/46/64/350/178/86均零失败、53负控检出、独核接受；初编译/异常失败保留，不改历史实测。[当前维护证据](issue10-dsh-transaction-review-20261013.md)。 |

## #1884：挑战房收到资料后仍找不到玩家

枪王临时挑战的 `OwnerProfile` 与过热/子弹落点共用 `HandleClientRoomChallengePacket`。主机 `HandleClientWorldPacket` 将 `peers[source]` 的认证连接交给它；出生公告创建的另一份 `remotePlayers[assignedSlot]` 才接收角色足迹、楼层和采样时间。用连接查房会在 `!hasPos` 提早返回，甚至还没到枪王目标判定。即使客机位置正常、消息已到也会发生；不是任务支付或睡眠 NPC 查找失败。#458 的同类修复只在独立的翻滚消息中。现在沿认证槽位取角色，仍由原来的 `ResolveRemoteRoom` 检查该角色，资料与事件水位仍记在认证槽位。未改信封、线格式和实际效果。

- 先跑原 `entry-profile-snapshot`：旧夹具缺模式读取依赖，三个 CS0103，无行为执行。最终夹具读取模型的原生模式，不测试恢复缓存；不再从上报包回填角色房间。所有 profile 由独立的发送者姿态布置位置，接收器输入仍只有连接。新增过热/落点用例只记录效果入口的种类与次序，不把它算作实际生成 Goop 或敌人。
- 同一最终夹具 `-Case All`：父产品 `b66f9a01` 编译 0 错 6 警告，9 个场景执行 223 项、9 败、0 异常（7 项目标房及后续流程、2 项合法效果未到）；缺组早退后的断言未运行。候选同为 9 场景，238 项全部通过，0 异常；编译 0 错 6 警告。无角色、他席有姿态、本人错房、异房落点、错代/类型、重复/过期事件的拒绝都保留。原 #1058 的历史结果与冻结负控不改写，旧负控本轮未跑。
- 生产全编 642 源、63 PNG、18 引用，0 错 48 警告；独立静核未见阻断。两次夹具与全编已清临时源码/程序，保留轻量报告。未实机、未用 WINDOW；不等同真实四人占房、UDP/Steam 送达、原生几何或完整任务验收。

个人奖励r1的469/2保留：旧全局协程计数混入源箱动画，改真实owner/销毁模型后另记r3。七有效负控为r2四+r3三；r2另三项目标失败后异常曾误记检出，已修runner但保留ERROR。最终main组合已独立477/419/61正控及497源编译。r1输出`%TEMP%/etgm-npc-personal-check-20261115-positive`的cleanup活跃消费者阻断保留不重试，后续consumer0不抹旧阻断，无当时PID不判唯一原因。

392旧r1的52/0不覆盖距离/激活缺陷；首schema19/0嵌套交易长度0不合法，修真实codec后另记21/0，不代历史磁盘/非空交易。Ox CJ15固定空Gunsling尾段后写Ox，格式输入绑定77204643，业务输入ea90fe4d；最终f5560abb编译及窄核后PR1093合入c7ece4b5，后续仅文档。旧150/192及各自七负控未重跑，旧suite最小接口适配不算执行。

补读其余21个bundle后，NPC前缀索引新增31个FSM对象/57动作类；另按真实TalkDoerLite组件扫描安装bundle，定位112个绑定，包含8个非NPC前缀对象。唯一未解析脚本引用为brave_resources_001的unity default resources外部资源，不冒完整覆盖。资产名称/数量仅导航；教程链、矿洞Manfred决斗与鼠偷取仍逐处核真实触发和现役消费者。Past控制器已有专用接管，不能因通用NPC表无名字报缺陷。详见[外围记录](evidence-npc-audit-20261115/peripheral-services.md)。主线已正常接入并行PR1080（`2fe41037`，compat301），未重复任何旧测试。

商店#1101/PR1103已合入main c29c4178（最终head a6018b16），源码/夹具/负控/编译范围接受，票面保持**0/4**、实机未验。最终Review 7case/54检查0失败、PurchaseBoundary 7/0、BelloState 4/0；PurchaseEarlyPersist 1/7/5与BelloStringLost 1/4/2均命中目标，完整编译513源/0诊断/103警告。首All 23case/123项、infra1及Codec阶段修前结果保留；Bello夹具不证明真实Shopkeeper FSM资源图，最终schema/旧writer未验。Blockner各503/510/最终511构建分别绑定真实组合，不重复已完成148/16；PR1107在30d1d182合入，源码与最后已编译d5e01eaa无差异。当前NPC二十八票合关，不是全量分母。

继续确认Winchester、Lost、Synergrace和医生本人服务同层新进程缺口，实际FSM和正常反例见[外围记录](evidence-npc-audit-20261115/peripheral-services.md)。Winchester进入具名隔离实现，末发/结算仍须明确恢复边界；其它服务待最小完整候选后配Issue/PR，不将来源或旁观显示已验误作本人服务恢复已验。教程及鼠偷取审查继续，整体未完成。

已为Winchester缺链建立[#1126](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1126)，验收限定为付款阶段/四靶状态/房型反弹参数/结算与奖励终态四项；对应修复PR待隔离实现，不以库存恢复或重新开始小游戏代替。

教程骑士#1136/PR1137已合入main 70514766（最终head e113b05b，产品2e1114f8），源码3/3、实机未验。主机原生`HealthHaver.FinalizeDeath`仅在`InTutorial`、真实session且非玩家时，按实际`NPC_Tutorial_Knight_007_boss`所在房间发一次`enemyKilled`（0x6D，Event/ReliableNoNagle，20B，房间origin+host seq）；客机只对本地同房、同007、同`Tutorial Knight 003 pits`且当前`Wait For Fight End`的FSM应用一次。旧重复seq不清更高pending，applied后可暂存更高新包并在回Wait后消费一次，非会话捕获不耗seq；主机不重放本地事件，客机不重放副本死亡，普通`roomCleared`不改。最终12case/77检查/0失败/0错误、8条负控行为拒绝、515源/0诊断/103警告；首版24f07a35的12/65与独立REJECT保留。真实Unity/PlayMaker状态时序、动画/对白/门链、Steam/UDP及四人教程未验，详见[测试说明](../../tests/NpcTutorialKillSources.md)。

鼠戒替换未领个人奖励#1128/PR1129已合入main 365f4246，源码/夹具/编译范围接受，票面**3/3**、实机未验：原生HandleGrabby从prefab另生物品丢本人来源，主机会全队重掷、客机未领枪会被Drop/grounded链销毁；非枪不套该即时链。f628fbd3仅23行沿原SpawnInternal传目标合法来源，保原戒指消耗/同品质选择/统计与领取后分享。定向16/204/0/0，完整编译511源/18引用/63PNG/0诊断/103警告；独立接受仅限夹具/Harmony/IL，未执行真实Unity/FSM、随机奖励、物理和网络。不改共有物既有防鼠。医生本人正常/进行中服务恢复另隔离实现，来源及旁观显示已验范围不改。

r1夹具归因已用保留scratch与当前文件直接diff确认：旧全局协程计数混入源箱动画，销毁源箱未停止它；新版按MonoBehaviour owner计数、销毁时取消源协程，并检查载体实际m_isSpawning。产品未加guard；新执行待回，不以模型修正倒改r1失败。

旧 `solutionSpace/NPC-10-mode-services-trace.md` 已从当前树退役，原件可在不可变提交`6fdf819d`同路径查阅，不改写其历史结论。现役`ChallengeRoomTransport`发送/采纳ChallengeMode，`BossRushFloors`与Floors承接主机路线，不能再用“无模式支持”描述现状；本轮Daisuke只修客机无效付款。Turbo/Rainbow/Sorceress剩余组合仍需逐项核实，不由已有模式通道推定全通过。NPC专测其它旧runner仍有取消的哈希和过时格式依赖，使用前逐个迁移，不盲跑整套。

## 当前验证

- 独立完整编译：PowerShell7.6.5/NoProfile，487 源码、63 PNG、18 引用，编译退出 0、0 错误、102 警告；编译临时目录已清，唯一 DLL 保留供本轮 IL 检查，不部署。
- #986 首轮原生 IL：编译退出 0，测试进程 `-1073741819`，无最终 summary。已观察客户端格式断言失败，遍历无 IL 方法时异常；首轮不是通过。生成 EXE/Cecil 已清，仅保日志和结果。
- #986 修后：同一个产品 DLL，夹具编译/执行均退出 0，`NPC-NATIVE-IL checks=175 failures=0 nativeUnityExecution=false`；独立静态核验接受三文件限定改动。原奖励死路径的调用存在性检查还不能证明可达性，随 #989 改为真实授权路由检查。命令及边界见[验证记录](evidence-npc-audit-20261115/validation.md)。
- #989/#991、#992、#994均有独立修前/修后执行、完整编译和独立静核；175项IL已改核真实授权路由。四PR993/995/996/997已合入，五子票按源码/离线判据3/3关闭，实机未验、#10保持open。具体命令、失败与模拟边界见[修复记录](evidence-npc-audit-20261115/repairs.md)。
- 第二批#1001–1004组合`5dbbe2e3`已含并行PR1008：独立完整编译489源、18引用、63PNG、0错误/102警告，175项IL/0失败。#1004修正错误断线模型后的r2已296/0；r1失败保留。并行流程PR1010/1012/1014接入后的`a1fe111b`新组合另行独立编译489源0错/102警告、175项IL/0失败，未重复局部套件。
- IL、普通 CLR 替身和完整编译分别记录；都不证明 Unity/Harmony 实机交互、真实付款、存档、Steam 或四人全流程。

本轮原工作目录后来由另一会话切至武器分支，NPC集成转入独立 `etgm-npc-integration-20261115`。已正常接入双方PR并保留并行文档，不触碰对方工作区。仅保必要轻量日志、当前候选及后续输入，不动正式插件/存档/资源。

清理实际边界：各runner的源码/EXE/引用副本及私有测试数据已清；资产venv `etgm-npc-peripheral-assets-20261115-a`、baseline/reward/host/talk四个已替代DLL及随后单独清理的7ed组合DLL，均被自动审批拒绝，仅返回blocked by policy，保留且不重试绕过。四个已合入修复worktree含历史tracked local；现役prune_local.ps1:87仍强制ApprovePlanSha256，按用户规则不执行该旧闸，也不用worktree remove旁路，回收保持BLOCKED。此边界不降低已成立的源码/离线结果，不统计回收量。

第二批5db组合的已替代DLL单独清理同样在CreateProcess前被自动审批拒绝，核验/删除均未执行；保留、不重试，详见修复记录。最新组合与Sell候选保作当前基线/待交付输入，所有新runner scratch已清。

PR1040交付后，单独清理已替代Bowler 0380/f487两份DLL也在CreateProcess前被自动审批拒绝，仅返回blocked by policy；核验及删除均未执行，不改路径或入口重试。具体目录`etgm-npc-rainbow-candidate-03eabe6d4c5349e2bcec6396c0fb9cf2`、`etgm-npc-rainbow-candidate-aede3eb5ad824d27980128147a648e38`保留。最终e3cbab87 DLL与轻量证据为当前基线；local旧hash闸与此前拒绝不绕过，不统计回收量。
