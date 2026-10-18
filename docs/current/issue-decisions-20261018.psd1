@{
    Schema = 1
    DecisionId = 'issue-decisions-20261018-v1'
    InspectionBase = '5b7200ea588f8bf774bd177b8271c040173189a0'
    OpenIssueCount = 215
    Scope = '当前21张带卡住了标签的开放票；只作决策，不实施产品或夹具，不启动游戏。'
    Common = @'
本次用户要求根据游戏反编译源码裁定待决事项。本条替代此前对同一事项的“等待业务决定”，不是通过贴纸，不清零失败次数，不改原生/性能验收结论；state、标签、负责人及在途文件所有权保持不变。

后续按本条已定方向实施，不再提相同的选择题。只在指定修正/输入已实际交付、审查并冻结后进入一个新的独立验证轮；不是重跑原失败候选的授权。已在途任务先结算，W1-W7排期不抢占，#17继续暂缓；实现与独立跑测分开，原生同时一票，不调用zcode/pi。

本轮仅源码及定向资源只读核验，未构建、未原生、未部署；测试临时产物0B到0B，无删除，既有build/local产物未动。源码身份、资源证据及逐票回读回执见 docs/current/issue-decisions-20261018.md 及同目录同批文件。
'@
    Decisions = @(
        @{
            Number = 4
            ReviewedComments = @(4039, 4045)
            Kind = '管理口径已定'
            Decision = '伞票保留open用于汇总，不再把“不是一次可判定用例”当成全项目等待决策的理由。'
            Evidence = '正文已有完整目标与关闭边界；评论4039已有29票分解，4045是W1-W7优先的排期状态，不是技术否决。'
            Action = '继续由已有子票交付可见同步能力；本票只汇总已接受证据、实际未覆盖与在途归属，不另建一轮“先穷尽全部规则”的前置。'
            Remaining = '整体目标仍未验收；不因本轮21项决策、子票数或离线断言数关闭。'
        }
        @{
            Number = 5
            ReviewedComments = @(3059, 3979, 4046)
            Kind = '已有实现待原生'
            Decision = '沿已合入的所有权/跨通道实现做owner-channel-native-01，不重套旧补丁，不让#17完整反射阻断普通通道验收。'
            Evidence = '评论3979已说明旧“未合入候选”标签不能代表当前源码。src/EtgMultiplayerProjectiles.cs:548的CaptureEnemyProjectile在552-555排除已由localPlayerShots认领的实体。'
            Action = '按原方案取一发真实玩家弹和一发真实世界弹，核原生身份、单一通道、结束和再次捕获；只修实际命中的生产/退休缺陷。'
            Remaining = '普通通道证据不替代客户端反射、Agunim或完整所有权原生验收。'
        }
        @{
            Number = 6
            ReviewedComments = @(4630, 4633, 4635)
            Kind = '沿用已定规则'
            Decision = '玩家、道具、机关沿评论4630/4633/4635的定稿，不再因六域观察器未实现而退回“权威规则待决”。'
            Evidence = '上述评论已经分别给出所属端身体/冷却、主机世界结果、BasicTrap/PitTrap相位的单一决定；#14评论4636也明确规则与样本分账。'
            Action = '先交付一个具名代表夹具和真实动作闭环，保持已有权威分工；跨协议改动仍受原共享所有权及统一升版约束，不以本条批准同版本扩载荷。'
            Remaining = '六域完整原生效果、加入/恢复等未测格仍未覆盖；本轮没有重新验证或更改既有六域设计。'
        }
        @{
            Number = 7
            ReviewedComments = @(3079, 3983, 4521)
            Kind = '加入装备与模式已定'
            Decision = '允许全新身份加入真正空席，不接管离线者保留席。新身份采用所选合法角色的原生起始装备/个人资源，服从主机当前世界与模式；不复制队友库存，不导入别局存档，不补发加入前奖励。同层重连恢复原身份已提交状态，楼层续关沿既有检查点语义，三者分格。'
            Evidence = 'PlayerController.cs:2894-2933按角色startingGunIds/passives/actives初始化，2065-2067使原生副玩家随机枪模式随队。1361-1375原生本机双人共享consumables对象，但本Mod已采用分participant库存与交易合同，不能把共享引用机械改成每人复制主机余额。Identity.cs:415-447确实允许运行中新身份获空席；RecoveryState.cs:78/380是已存在身份的捕获/恢复，不是新身份装备来源。'
            Action = '先按3983及4521完成同层重连与旧代拒收小闭环。独立midjoin用例按本条初始化新角色，当前层布局/世界基线、主机模式与个人初始库存均提交后才允许控制；尚无合法初始化路径的特殊模式明确拒绝，不半入席、不静默切普通模式。模式由主机决定，不被新客机自己的挑战/随机枪存档覆盖。'
            Remaining = '这是本Mod的产品政策，不声称原版原生支持跨进程中途加入。MidGamePlayerData.cs:72-75不保存老鼠钥匙，不能据此豁免同层重连丢失，也不自动扩展楼层存档格式；缺实际样本的字段照实保留。加入、重连、读档各自仍未完成原生验收，不新增任意房间崩溃精确恢复承诺。'
        }
        @{
            Number = 8
            ReviewedComments = @(3089, 3985)
            Kind = '性能取样口径已定'
            Decision = '默认图形后端的低开销Performance是产品性能证据；single/Allocation和逐弹Motion是诊断证据，不互相顶替。'
            Evidence = '评论3985已指定clock-budget-ring-01复用#25的真实压力输入；原生脚本与性能本来是两条验收轴。'
            Action = '保留既定512弹/波、五波与15秒负载，先修采样容量，再取默认后端性能；与#25共用同源样本，不另造一套压力测试或重做旧时钟模型。'
            Remaining = '长帧、GC和实际在场数照实报告；不减弹/隐藏效果，不新增“GC必须为0”等阈值。'
        }
        @{
            Number = 9
            ReviewedComments = @(3099, 3987)
            Kind = '具名原生增量待做'
            Decision = '采用已定goop-oil-ignite-clear-01先验证真实油面生成、点火、接触与清除；“全量Goop”不是首个样本的前置。'
            Evidence = '评论3987已限定真实GoopDefinition及合法来源，不接受同色粒子或替身充当Goop。'
            Action = '绑定一组真实定义/来源，走现有原生和Mod通道；缺具体资源就记录该格NO_SAMPLE，不把未知资源自动扩成全量重写。'
            Remaining = '油面小闭环不覆盖全部毒、电、协同或Goop恢复；原票保持open。'
        }
        @{
            Number = 10
            ReviewedComments = @(4631, 4632)
            Kind = '沿用已定规则'
            Decision = '掉落领取与交互付款沿4631/4632定稿：共享领取由主机唯一裁决；箱/商店先预约再由实际使用者原生付款一次。'
            Evidence = '两条定稿已分别区分磁吸目标与领取权、普通箱与神龛/NPC服务、可见箱体与合法预知；不再重复裁定同一权威问题。'
            Action = '先补已有pickup-contest或chest-contest的一份独立夹具，使用实际组件和服务入口；不发明统一NPC付款协议，不抢占当前共享协议文件。'
            Remaining = '规则完成不等于付款/奖励/音效/重连实测完成；各服务未覆盖按原票分列。'
        }
        @{
            Number = 11
            ReviewedComments = @(3119, 3991)
            Kind = '已有实现待原生'
            Decision = '继续visual-lease-retire-01，先证明正常结束后旧状态不复活；不以#5的旧“未合入”描述阻止本票。'
            Evidence = '评论3991已纠正#5状态并给出具名入口；decompiled/Projectile.cs:1485的OnDestruction是结束事件，不是要求所有弹体固定寿命的依据。'
            Action = '用真实玩家弹的现有通道、原生结束和旧包重投核展示退休；沿各自弹体/光束/拖尾合同，不统一重放生命周期。'
            Remaining = '普通玩家弹退休不代替所有光束/拖尾或恢复场景。'
        }
        @{
            Number = 12
            ReviewedComments = @(3129, 3996, 4520)
            Kind = '终局路线已定，冻结仍缺证据'
            Decision = '后续产品目标保留原版Ark合法路线，由主机原生交互/资格/选择决定全队唯一目的地；有资格进入过去或子弹地狱时不应无条件提前团队胜利，原生真正结束分支才进入团队结算。客机不独立执行Clockhair或自行跳层。'
            Evidence = 'ArkController.cs:326-336区分玩家与地狱目标，418-484分别加载bullethell/角色过去或真正胜利，525核BLACKSMITH_BULLET_COMPLETE与PrimaryPlayer.PastAccessible。Floors.cs:114-122当前却在END_TIMES一概RequestVictorySettlement，是已确认差异；ArkSettlementTests仅证明旧前缀合同，不证明原版路线支持。'
            Action = '本条解除4520的政策待决，但本轮不改产品、不撤销旧结算回归记录。后续在#12独立路线增量衔接主机选择、原生角色重置与团队换层，不仅把前缀改成return true。当前先完成正常合法换层小闭环；3996的-FullRun -FloorCount 2命令无效，沿4520更正，短夹具未接线前不称可执行，也不为诊断反复跑五层。'
            Remaining = '过去/地狱路线实现与原生样本仍未完成，不以场景字符串或旧团队胜利代替，也不把全过去支持设为#23或普通换层的前置。#236评论4933的共享冻结仍须真实命中主线程栈，源码不能代替；不继续猜已被反驳的钩子，不强开门或强置ready。'
        }
        @{
            Number = 13
            ReviewedComments = @(3998, 4634)
            Kind = '沿用已定规则'
            Decision = '沿4634的owner原生运动/远端真实位置表现及租约分工，继续具名子项，不让父票与子票互等。'
            Evidence = '评论4634已明确0x9E位置、掉线不转移owner及不同召唤者的边界；3998已有#124独立子动画/挂点入口。'
            Action = '按在途归属接一个真实同伴或#124子动画闭环；不重新制定所有复合对象规则，不把无真实定义的Follower换成别的轨道模板。'
            Remaining = '同伴位置设计、普通子动画与全部复合表现仍分别验收；已有未支持实体不计通过。'
        }
        @{
            Number = 14
            ReviewedComments = @(4002, 4636)
            Kind = '管理口径已定'
            Decision = '范围表增量维护，规则已定与原生未测分开；不要求先穷尽全游戏才能继续实现。'
            Evidence = '4636已将六域未决规则定为单一结论；本轮#38/#39又用当前原版资源推翻了两项“资源不存在”的旧判断。'
            Action = '把本批决定、真实资源身份、现成/缺失入口和下一动作回填既有索引。新发现继续补已有责任票，不另造竞争性根目录实时计划。'
            Remaining = '215张open和21张卡住都不是覆盖率分母；无实际样本的格仍未覆盖。'
        }
        @{
            Number = 15
            ReviewedComments = @(4005, 4626)
            Kind = '终验边界已定'
            Decision = '同机双端、同机四端、真实Steam、真实异地四端分别结算；缺某格参与者/环境只阻塞该格，不能停止可执行专项。'
            Evidence = '4005已有拓扑矩阵，4626的Q-R1/Q-R2明确规则和样本分账；反编译源码无法产生真实联网或性能样本。'
            Action = '先运行已具备输入的格；真实外部条件缺失时准确登记参与者/后端/环境缺口，不以离线或同机结果冒充。'
            Remaining = '真实Steam/异地四端等未覆盖不由本轮决策豁免，完整终验仍open。'
        }
        @{
            Number = 23
            ReviewedComments = @(4009, 4057)
            Kind = '主线与测量口径已定'
            Decision = '继续队友真实弹、圆环阵列及高级弹幕的同时间轨迹与独立性能主线；不因伞票标签或#17暂缓停止推进。'
            Evidence = 'decompiled/BashelliskSideWave1.cs:20确有负速反向；HelixProjectile.cs:43按Inverted改变横向相位。原生反向/变相不是网络回拉。'
            Action = '按现有teammate-straight和enemy-ring入口取得源端/客机同一展示时间的样本；本批#30/#33/#34/#38/#39/#61/#62分别按各票决定接续，不互作整票关闭前置。'
            Remaining = '混合密集/高级特效长帧仍开放；零发、源端单独通过、别的专项通过不代替本票。'
        }
        @{
            Number = 25
            ReviewedComments = @(4014, 4058)
            Kind = '可独立执行的专项'
            Decision = '本票不是只能汇总的伞票；按现成enemy-ring独立执行，不等待所有特殊弹种关闭。'
            Evidence = '票面本来就有独立用例与同时间半径/间距条件，4014已纠正误归伞票；#23负责混合密集整体结论。'
            Action = '先修记录容量/采样，再按原负载取得完整圆环和主客同时间几何；与#8共用性能证据而分别结算，不降低原负载。'
            Remaining = '阵列与性能均须真实样本；当前长帧不能因为决定已定而记作通过。'
        }
        @{
            Number = 30
            ReviewedComments = @(3918, 4016, 4059)
            Kind = '调用来源已裁定'
            Decision = '允许复用#31的库存原版HomingRing1类加真实Bullet King homingRing bank直接构造专项；不再要求攻击菜单必须挂着同名selector。'
            Evidence = 'decompiled/BulletKingHomingRing1.cs:19绑定homingRing且forceBlackBullet=true，54-63原生根发24颗SmokeBullet。现有tests/RealPlayBulletKingPattern.cs:67的CreateBulletKingPatternSelector已走原类；#31评论2387已接受该来源的模式证据。原票要求原类/真实资源，并未要求自然AI菜单。'
            Action = '复用现有原根/原bank创建路径，记录sourceMode=stock-script-direct；只补本票逐ID600 tick展开/转向/结束与压力，不再扫描原来9个菜单格或原样第四次盲跑。'
            Remaining = '不宣称正常Boss AI会选中该攻击，不直接继承#31通过；原生碰撞提前结束单列，不能强保活或用自编环替代。'
        }
        @{
            Number = 33
            ReviewedComments = @(1907, 3919)
            Kind = '旧外部阻塞失效'
            Decision = '允许接续并审核已有压力/几何WIP后纳入新候选；“wrapper还未跟踪/实现通道曾拒绝”不是需要用户再次选方案的事项。'
            Evidence = '3919已明确旧实现通道阻塞消失。decompiled/BashelliskSideWave1.cs:15-25规定Wait20、两轮9到-2再到9，29-33保留正负90度双发。'
            Action = '保留tests/test_bashellisk_side_wave_pressure.ps1等现场WIP，由后续实现者审差异、补完并明确路径提交；默认512发压力与同时间几何独立出结果，复用现有运动入口。'
            Remaining = 'WIP不是已验收输入；真实反向要保留，不能以零反向或源端两发观察代替双端/压力。'
        }
        @{
            Number = 34
            ReviewedComments = @(1908, 3920, 4037)
            Kind = '入口已存在待补比较'
            Decision = '复用23a38481交付的独立ring夹具，不从零重写，不再等待旧实现通道，也不拿#35 mouth通过替代。'
            Evidence = 'decompiled/ChancebulonBouncingRing1.cs:67-78明确18环点加2侧点和1 mouth；tests/RealPlayChancebulonInstance.cs:281-311已单列ring核验，4037已交付独立wrapper及离线结果。'
            Action = '补该夹具已有同机时戳轨迹的同时间几何比较，再新冻结做1组Motion、16组Performance；每组仍完整20 ring+1 mouth。'
            Remaining = '比较器与原生/性能仍待完成。300外层wait加30压缩wait是原版路径，不要求被真实碰撞截断的弹体强活到末尾。'
        }
        @{
            Number = 38
            ReviewedComments = @(2957, 3167, 4063)
            Kind = '资源缺失判断已证伪'
            Decision = '使用原版普通362号Cerebral_Bore，不允许把“挂有变形组件”当成“当前协同换装”，不需要放宽成协同载体。'
            Evidence = 'decompiled/TransformGunSynergyProcessor.cs:37-56只有owner具备HasActiveBonusSynergy且状态切换才Transform。当前brave_resources_001直接解析：Gun362.singleModule指向5077291551496272584；其组件NonSynergyGunId=362、SynergyGunId=717、SynergyToCheck=328。普通来源确实存在。'
            Action = '修CerebralBoreUsesSynergy/准入，装备362并读取真实owner协同状态及实际发射的CerebralBoreProjectile。保留跨帧按下/释放、TRACKING到BORING、Spark、伤害/爆炸和退休；48行采样不足由窗口预分配或流式保存解决，不放宽零丢样。'
            Remaining = '现main没有该独立驱动，须从既有交付审查恢复并接线；本轮只证普通资源与错误准入，未证明双端表现通过。'
        }
        @{
            Number = 39
            ReviewedComments = @(3168, 4064)
            Kind = '真实成对来源已确认'
            Decision = '维持正反双相范围，固定原版230号Twin_Energy_Blaster的同一Volley双模块；删除“成对必须mirror=true”的错误准入，不降为单相。'
            Evidence = '当前brave_resources_001的Gun230.rawVolley=9129496455606656313：模块0为mirror=0/inverted=0，指向-7111440880895435178；模块1为mirror=0/inverted=1，指向-6920288322920940059。Gun.cs:572取modifiedVolley或rawVolley，4540逐模块写Inverted；4626的mirror只是另一种生双弹方式。HelixProjectile.cs:43-48直接读取每颗的Inverted。'
            Action = '发现器识别同一实际Volley的正反模块，按同一轮次绑定两个原生弹体。两资源均wavelength=6、amplitude=2、speed=15，周期0.8秒；保留各自原生5度散布，按各自出生轴与源时间比较相位/间距，不强求世界坐标绝对镜像，不手置mirror/inverted或替换运动模块。'
            Remaining = '现main没有该驱动；恢复、编译和原生双端/压力仍待做。旧“全库无成对来源”已被本轮资源反证，不是测试通过。'
        }
        @{
            Number = 61
            ReviewedComments = @(4645, 4664, 4699)
            Kind = '寿命计分已裁定'
            Decision = '选择按原生结束原因分流的A：完整走到原脚本Vanish的misfire样本核180 tick；真实碰撞提前结束单列，不要求碰撞后仍活满。'
            Evidence = 'ResourcefulRatCheeseWheel1.cs:45-51是反向后Wait180再Vanish；Projectile.cs:1438-1450区分DieInAir/HitRigidbody/HitTile，Brave.BulletScript/Bullet.cs:274碰撞终止置Destroyed。Wait不是无敌承诺。'
            Action = '保留现有175-185容差，只对实际脚本完整结束样本评分；碰撞样本仍计生成/身份/同步/终止，不从总数抹去。无完整样本则NO_SAMPLE。用已有Vanish/DestroyBullet来源区分脚本终结，不能仅凭DieInAir判为完整结束。'
            Remaining = 'HitRigidbody只证明撞刚体，不能凭y位置认定是墙；原脚本35-36还忽略瓦片和High/LowObstacle。旧“世界几何截断”归因未证实，历史失败不改写。'
        }
        @{
            Number = 62
            ReviewedComments = @(4668, 4670, 4733)
            Kind = '范围已定待定位'
            Decision = '80发碎屑全数属于本票验收面；不接受漏1发豁免，不恢复旧偶然通过，也不把补必要观测说成扩大验收范围。'
            Evidence = 'decompiled/ResourcefulRatCheeseWheel1.cs:84-89原生中心轮明确Fire80个cheese，票面已有完整80碎屑和逐ID比较。src/EtgMultiplayerProjectiles.cs:614-631登记后立即发布，659-672单独退休；732后的remoteProjectiles只是当前活对象视图，不是收包账本。'
            Action = '保留既有序列化移出主线程及停止写集合的修复；下一候选只补该轮中心/碎屑ID在登记、发送、接收、创建、退休边界的有界记录，先分清未收到、已收到未创建、已创建但帧观察漏到。不能只换随机种子再赌一次。'
            Remaining = '963对962证明当前证据缺1个ID，不足以认定网络丢包或允许忽略。缺失因果未定前继续open；正常提前终止须有事件证据，不能补造曾经可见或伤害通过。'
        }
    )
}
