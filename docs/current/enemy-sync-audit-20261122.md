# 敌人同步全量复审（2026-11-22）

## #3529 卡膛之主召唤时的主机诅咒（2026-12-26）

诅咒罐让主机从 9 升到 10 时，原生在属性重算内请求召唤，早于下一次生命上报。队友为 9 时，旧版按 9 拒绝。现在主机前缀先用本次读数更新槽 0，再按在场均值 9.5 取整为 10 放行。原生确认生成后才广播存在状态。

[定向回归](../../etg-test-lab/offline/Gameplay/test_lord_of_the_jammed_curse.ps1) 在 `ff79cc82a` 复现误拒，修后 9/9，覆盖客机上报与重放、低均值、离线槽位、重复采样、心跳和单机。BuildOnly 通过，Core 单并发 11/11。使用原生对象替身，未实机，未用 WINDOW。

## #1814 骷髅枪兵再生受击盒（2026-11-27）

同一个 `SkullRegeneration` 状态既可仅开头骨受击盒，也可在落坑再生时两盒都关。按现有 D4 八字节记录同步两盒的实际 Enabled；未带采样位的旧记录不改盒子，移动盒与其它家族不受影响。生产采样、编解码、应用同一夹具修前 193 项 6 败，修后 193/0；另有 wire 112/0、快照刷新 36/0、Wizard 139/0、兼容准入 32/0。组合 642 源全编 0 错 48 警。源码候选 379，wire 字节仍 255；未实机验证碰撞、伤害或帧序，未用 WINDOW。未改正式安装或测试发行。

## #1444 狼扑击与RED_RIDING减益

基线`5d67b015`（compat345），候选346/wire255；PR #1445已合，#1444已关闭，保留源码/离线3/3、实机未验。正常492默认Dog_Past（GUID `ededff1deaf3430eaf8321d0c6b2bd80`）唯一Wolf Attack[0]：起扑严格1<距离<2、预测0.75×目标速度、蓄力0.25、leapTime约0.3、最长5；End实际调用5/Wolf/狼SRB当前速度，不叠BattleStandard/Lute射弹倍率。m_elapsed原生未重置，不改计时或声称每扑固定0.3秒。

346+492 RED_RIDING为ACTIVE且需装备346；另一DOG_AND_WOLF为INACTIVE，Puppy_Wolf空攻击表不计第二来源。减益speed0.5/cooldown1/health0.5/保持比例、Refresh5秒、identifier effect/无Tint，Overhead实引用VFX_Debuff_Status（sprite148 buff_down_icon_001），引用表索引0非空。SackKnight为另一poison4DPS/3.5秒/独立毒图标，不冒称相同Debuff族。

当前核心独立Wolf scope在真实End两调用边捕获，0x30沿既有命中事务，32B伤害或52B含action8真实源GUID；保原目标/Owner重读，目标变为另一敌人则0伤+effect请求，不造Projectile。原资格仅actor/health/本层，不新增dead/Gone/normal/engaged门，host/remote直接伤害归实际slot。直接ACK/统计先于减益，最终current/max走生命通道，避免把100→95→47.5/50中的缩上限计作52.5伤害。初版即时effect-only多造ApplyDamage0，独核纠正后`cf074414`补!nativeWolf，与延期一致；初版接受不能代修后行为验证。

图标以0x80采样实际effect/runtime成对条目及仍存活的Overhead实例，不按通用identifier猜测；客机取真实狼资源，初始按原生Boss/普通布局，后续按hitbox顶点量化或transform跟随，IsGone只隐藏，清位/退休销毁，不ApplyEffect。原生死亡可留下effect条目但销毁图标，正常死亡由既有终态Drop清客户端对象，不能声称死体必发一次零位。

源码/离线最终证据：候选346已合最新main至`fc0550e5`；完整构建563源/63 PNG/18 refs，0错50警。原生资源参数（距离2/蓄力0.25/飞跃0.3/lead1/bark/attack，减益5秒、速度/生命0.5、AffectsPlayers=false）进入提取原生路径；BehaviorSpeculator自然完成/Interrupt→End、目标/Owner重读、直接/延期/重复/致死/无敌/无协同，**153/0**。ACK仍为直接5/95，最终47.5/50、二次扑击42.5/50、刷新到期85/100及速度回调撤销由原生命通道验证。

状态图标独立采样/收发/延期/退休/跟随/隐藏/销毁及原生Apply/Remove片段**54/0**；真实资源解析按既有492/GUID和本地资源模型，Unity运行时/资产/像素仍未验。LifeOrb ACK31/0；Freeze219/0、Stun272/0、ExplosionFreeze268/0、Blank218/0、HealthFire339/0；状态序列600/0、快照36/0、颜色24/0、状态回归57/0、位置38/0、配对38/0、Stun VFX48/0、Green Fire32/0。独核接受三项源码验收；PR #1445已合入，实机未验、不部署不发行。

共8项Wolf负控在完整runner版本逐一触发指定失败；Status定向变异含效应列表错配、Unity-null、遗漏pending/sequence/terminal Drop均触发失败。早期失败保留：最初编译10错（桩重复成员/缺动画成员），最小跑0/1（测试prefab未建AttackBehaviors），split首跑55/4（ACK偏移读错及延期只drain一项）；相邻status首编译缺debuffVfx/transform等桩和依赖，现已修复并复跑。真实死亡回调、HealthHaver伤害数值实现、完整Unity特效生命周期/物理/像素仍是边界；不将窗口配对用于此票，N/T不适用。当前进度：已勾3/3（本轮 +3），实机未验；保留旧失败/清理BLOCKED。

## #1472 Blue Guon升级270反击

基线`2a88017b`（compat346），候选347/wire255；源码6/7，未实机。真实upgrade prefab的shot反击15/3秒；普通270不启用（10/3秒的IDOLHANDS orbital是另一来源），协同357需270及158/286/69之一。原生由Owner的碰撞弹击中orbital、Owner.CurrentRoom内CenterPosition半径100且只查actor/HealthHaver。

新transpiler只替换`PlayerOrbital.HandleRigidbodyCollision`内的房间查询边；升级270且Owner为本端PrimaryPlayer才接管。客机按副本本层、绝对房间与严格`<100²`逐个排队`0x34`，空方向/None/15，不执行本地房间回调；循环遇单个排队失败只跳过该目标。主机保留原生房间查询与15/空来源，不另设dead/Normal/Gone/碰撞体门；回调期间slot0，finally恢复先前值。接收端即时/延期允许零伤害Blue，ACK实际扣血；`0x34`精确32B，0x35–0x37保留`ignoreFrames/ignoreCaps`低位。

完整564源/63PNG/18引用0错50警；Devolver182/0，三条负控分别严格半径（含精确100边界2项）、主机slot0归属、延期空来源各命中指定断言。Freeze219/0、Wolf153/0、opcode221/221。真实Harmony/离线事务与完整编译已验；资源加载、物理、Unity帧序、像素及异地四人未验，未用WINDOW，N/T不适用。

## #1441 同伴共同选敌输入

基线`a238b8ad`（compat344），当前345/wire255；修复PR #1442已合（`73ddfe75`），#1441按源码口径关闭，实机未验，父总表开放。41开放Issue/1PR/3里程碑、#13正文59评论与#1382正文3评论已核，无重复修复。真实创建链核到24不同prefab，23装TargetPlayerBehavior：普通/协同同伴、四创建入口及Payday处理器归属成立；SimpleTurtle没有该Target，不强造攻击。客机网络敌人不入原生活动表，Target.Update唯一GetActiveEnemies未接副本列表。现只替换该调用边并追加真实BehaviorBase.m_aiActor，本端玩家所属客机同伴复用PlayerReplicaRoomTargets，host/其它owner仍原查询；不硬编码23GUID、不把副本登记回房间。

保原生GridPosition房间、最近目标、Normal/Gone/harmless/self/PreventAllDamage、隐身/保持/重选规则，不增Radius/LOS或engaged筛选。旧Follow推论已纠正：ClientHasNoActiveEnemies虽名称旧，实际用networkRooms的enemy数/flags提供布尔结果，不需要另加Follow补丁。目标缺失仍可使原Follow不走战斗Continue，原生远处Target→Follow/Seek验证在做；GetAbsoluteParentRoom按位置求房，不依赖未填ParentRoom字段。

560源/63PNG/18引用编译0错误101警告，准入兼容30/0、角标42/0、opcode219/219。完整原生Target/Follow/Seek/基类及提取的BehaviorSpeculator启动/Upkeep/分派执行，真实room prefix与产品query通过Harmony安装；最终71/0两方。六负控每项71检查：缺hook41失败、错owner1、错房间2、共享scratch1、缺已有room同步2、另加半径34，主线程独立复现前三项。安装1、最小5、movement8、filters13、owner/room18、retention21、IL/scratch5；没有把新候选原本不筛IsDead改成新要求，原保持期检查顺序不变。

狼真实输入：Target35/LOStrue/ObjectPermanencetrue/SearchInterval0.25；Follow DisableInCombattrue、Ideal3、CatchUpRadius8、accel3/speed6/max10；Seek CustomRange−1/StopWhenInRangefalse/ReturnToSpawnfalse/PathInterval0.25。owner2、同伴0、敌20，真实原生分派产生Pathfind请求；位置不被夹具推进。只证选敌→Follow让位→Seek请求，不证实际导航、物理/完整调度/狼攻击，不曾加载全部23prefab或跑CopMovement。GridPosition与body中心同值，不声称偏移覆盖。相邻Homing10/Bore16/Spawn16/Chain18/Melee19/Instant18共97/0，主独立Homing/Chain/Instant46/0；这些空Target安装依赖不计同伴验收。

旧准入runner含取消的hash/manifest，旧入口未执行；本轮更新原checker删除身份记录，SourceDirectory+fresh TEMP，仅生成必要输入并按所有权/活跃消费者清scratch，原NativeCompanionAdmissionTests未改。正例312/0两方、六接线检查；22原变异各312完成并检出，失败数按原序4/5/1/3/1/2/1/1/3/4/1/2/1/2/1/247/4/3/3/4/1/4。此套不代原生创建/选敌，旧native IL复制入口仍NOTRUN。

失败保留：movement首编译3条CS0117为桩继承层级漏behaviorSpeculator/aiShooter，未运行；修后14/0再扩71/0。相邻首次Homing缺Target类型、首次Instant缺ReplicaRootPlayback/两个Roll常量/applyingEffectAttributionSlot，均编译失败未执行；补依赖后过。准入迁移首次-noconfig漏System/System.Core引用，4条Linq/HashSet/Stopwatch错误未执行，补真实引用后312/0。独立产品与有限测试核验接受。当前进度：已勾 3/3（本轮 +3），仅源码/离线，不将行政关闭当实机通过。未实机、未用WINDOW，N/T不适用。测试/构建生成物已清，留独占TEMP日志；旧失败/清理BLOCKED不重试，未部署发行。

## #1438 毒火命中与持续伤害归属

基线`fbc42b66`（compat343），当前344/wire255；修复PR #1439已合（`e709352c`），#1438按源码口径关闭，实机未验，父总表开放。40开放Issue/0PR/3里程碑及#6正文38评论、#432正文3评论已核；#432只呈现，不含玩法上行，旧3/5及协同入口/自然结束缺证保。客机实际毒火ApplyEffect未上行，blank等已装的DOT无首次实例来源。现沿既有20B有序动作增加4/5普通Health/Fire、6/7beam；保原生概率、partial、混合顺序与存活门，不另发状态包。

共享冻结来源表及枪模块寻址，支持普通枪、ProjectileSynergy、BulletStatus、Chaos；同地址精确类型分派、同ID完整静态配置匹配。Health/Fire直接返回资源引用且不重置计时，冻结继续复制动态amount；此协议只携资源地址，不证明远端原始运行实例分组或火焰精确相位。首次原生OnEffectApplied调用边记录明确slot，Refresh/Stack保首runtime；实际Remove/AIActor销毁清理，Health基类tick作用域只执行一次，未登记DOT显式unknown并阻止近期环境窗口补认领。

559源/63PNG/18引用编译0错101警告。资源237/0两方、七负控各237检查：忽略DPS2失败、忽略FireVFX4、类型混淆13、错误clone18、Freeze共享源13、错比动态amount14、忽略duration8；主线程复现类型/clone。原native API与夹具编译均过，两个CS0169仅提取的Fire私有计时字段。生产resolver与真实枪模块助手执行，DB/对象/资源引用为合成输入；不代实际资源加载或协同激活。独立资源静核接受，资源正例133/0→235/0→237/0，无非预期失败。

原生Health/Fire最终339/0两方：真实Projectile/GameActor/Health/Fire片段、Harmony生产hook及事务，零/6直接伤害后DOT每tick一次、玩家/房间统计、Refresh首runtime/原effect/owner、自然移除/派生销毁、真实环境窗口及异常恢复通过。普通/beam混合变形/毒/冻/火/眩晕顺序、概率/partial、首发完整动作、延期与重试、致死及自焚后原调用顺序、双目标共享Fire独立runtime和真实私有timer均执行。真实延迟iterator先效果→DOT1.5→独立直伤ACK98.5，未重复状态；client原生活动效果为0。解析地址为注入字典，资源另套验证。

十一原生负控：缺捕获20/12、提前发送20/12，各运行两个普通remote用例；丢延期8/2运行两个延期用例，其余完整339检查：缺owner安装29失败、倒序4、删原生概率门4、错致死门2、丢partial5、环境抢归4、重新判状态死亡2、漏finalizer13。均编译成功、指定失败且无用例异常，独核逐日志接受；主线程复现捕获/环境/倒序。概率负控不是主机重新掷随机。Devolver152/0与旧爆炸24/0两方，Sword31/0主线程；冻结219/0、眩晕272/0、爆炸冻268/0、空响218/0及准入30/0、角标42/0、opcode219/219。独立产品、资源及有限原生测试静核接受。

失败保留：首轮scope/install未整合23/11，集成后118/0、扩展290/0。339/1为夹具误期望Fire两目标timer0.4，原生每目标0.5合1，修断言后339/0。四相邻suite编译成功后因共享桩参数data与真实effectData不同在Harmony安装失败、无summary；修桩后冻结/眩晕/空响过，爆炸冻268/1仅旧compat341断言，改成当前PluginVersion与CompatibilityRevision一致后268/0。无产品新修被这些夹具失败掩盖，所有旧结果保留。

真实资产样本：207毒3DPS/2.5秒/None概率0.5，336红火4/4/Fire；722 green_fire4/120，来自336+407/570/631任一的337协同变形。Chaos569毒5/10、火4/4，两权重2；333协同48毒10/5（beam），598+152协同189火4/4但AffectsPlayers1/None，不套普通枪模板。毒共享实际头顶资源，绿火独立颜色/VFX；普通毒/红火显示仍取既有Goop定义，不冒称本票解决无Goop显示或精确粒子相位。

当前进度：已勾 3/3（本轮 +3），仅源码/离线，不将行政关闭当实机通过。Health算术、Unity生命周期/显示/Goop端点、资源装载为明确边界，beam遍历/调度有限驱动；共享资源地址不复原原始实例分组/粒子相位/随机序列，Fire计时不直接决定DOT和每actor寿命。未实机、未用WINDOW，N/T不适用，未部署发行。结束的测试生成物已清仅留日志，主最终`etgm-health-final-main-d5b43e2d67ac444e9d2efd9293fcf890`；旧清理BLOCKED不重试。Bleed、Aura/trail/Ioun动态Goop、后续点燃Goop归属及同伴等仍在全量目标。

后续同伴缺口：狼492缺Wolf5伤害/RED_RIDING上行，并因TargetPlayerBehavior读取空activeEnemies而不选副本。此前把Follow.HasActiveEnemies也按空表判断是静核误判，已由#1441重核纠正：现有ClientHasNoActiveEnemies提供同步布尔结果，无需新增Follow补丁；目标缺失仍影响原战斗移动分支，近距离直接伤害样例不代自然接敌。Blue270升级反击另读ApplyActionToNearbyEnemies空表，单加伤害scope不够；100f/真实Owner/冷却及原资格须保持。远端同伴代理已有禁碰撞/注销物理/移除玩法，不新增重复guard。减益VFX及火粒子相位仍独立待审，不先开无修复PR票。

## #1435 Gold空响单次原生伤害

基线`f300b4a2`（compat342），源码compat343/wire255；修复PR #1436已合（`3820a8f5`），#1435按源码口径关闭，实机未验，父总表开放。Gold321真实配置50伤害/25半径，旧remote原生10/7后手工50/25，导致外圈少10、内圈两次命中，以及中心距离、含边界、ignoreFrames与原生资格差异。新transpiler仅替换TriggerSilencer内真正DoRadialDamage调用边，接收原生基础值后合并capability伤害/最大半径，调用一次原生径向逻辑。作用域绑定实际silencer实例，保嵌套host值、ForceNoDamage门、原生hitbox严格距离和其它参数；finally恢复。删除旧manual loop、HasGameplay与三个无消费者计数；MakeBlankDealDamage独立控制加成，不额外要求正伤害。

完整558源/63PNG/18引用编译0错误101警告；profile26/0两方通过，新正伤害过滤负控26项2失败，另四负控分别12/1/7/13失败。ACK11/0、旧caller97/0、reconnect19/0、wire22/0两方过，准入30/0、角标42/0、opcode219/219，最终共享runner冻结219/0、眩晕272/0。产品和有限测试独立静核无阻断，静核不代动态执行。当前进度：已勾 3/3（本轮 +3），仅源码/离线判据，不将行政关闭当实机通过。

原生suite最终218/0两方通过：host/remote近处和7外25内均一次60，双份一次110；无Gold10、小半径/静音、严格边界/矩形几何、Gone/非正常/失活过滤，ForceNoDamage门与两个ignore参数均保原生。提取真实HealthHaver invulnerability及per-hit/boss-DPS cap分支，110按单次cap40落血，统计记实际损失；排队/已完成重试无新增伤害。原生AdditionalEffects→击退→一次伤害顺序、host/remote来源及既有冻结自然移除保持。五负控每项218检查：缺安装38失败、丢半径18、丢实例隔离3、绕cap12、丢恢复4；主线程独立复现安装/实例/cap三项。它们是定向变异，不是旧manual整链重建。

失败保留：旧基线真实最小对照104/7揭示remote中心两次、外圈50；产品中间态profile仍引用已删counter导致2条编译错误、未执行。完整产品正例208/0后扩展218/0。半径负控中间216/17含一次夹具ArgumentOutOfRangeException，不计有效负控；修正缺调用时的索引后218/18，runner也拒用例异常。早期208版五负控37/17/3/8/4失败保留，不替代最终表。首轮完整编译因worktree相对引用缺失在inputs退出，实际游戏根入口后通过；opcode默认Roslyn缺失后显式PSHOME通过，均不改写。

边界：真实Harmony及原生Trigger/径向伤害/几何、生产事务执行；Health扣血及未提取修饰/死亡流程仍为模型，每目标只有一刚体，未验证多体遍历或死亡活动表移除。ForceNoDamage在原生入口设置；嵌套/异常由测试driver注入，仅证明实例隔离/恢复，不称真实自然触发。火毒仍为调用端点，不证后续DOT。实际资源加载、Unity/Steam、显示、物理运动与调度未验。测试与编译生成物已清，留独占TEMP日志结果（主线程最终`etgm-gold-native-final-main`前缀）；既有清理BLOCKED不重试。未用WINDOW，N/T不适用，未发行部署。

实际资源独核：GunNut GUID `ec8ea75b557d4e7b8ceeaacdf6f8238c`，正常敌人基础HP100，Hitbox[1]为28×40px（1.75×2.5单位）；中心(25.5,0)、左下角(24.625,-1.25)时，中心在25外但原生矩形距离24.625在内。序列化currentHealth18由Awake覆盖，不当基础生命。Blue Wizard实际TeleportBehavior的GoneTime1秒使其暂时被径向伤害排除；物品442的Cop真实IsNormalEnemy0/HP600也被blank的damagePlayers=false排除。均为真实资源/源码证据，不冒称实机触发。

重复321存在有条件的普通获取路径：Blank商店表收录321，候选不足时第二遍忽略Encounter筛选，普通奖励池也有包含已遇见项的回退；拾取只拒同实例重复，不拒另一个同ID。商店仍去除本批已选商品，321未开forceDuplicatesPossible；不能描述成无条件重复抽取，未构造seed/实机。实际同栈新blank可由MinorBreakable.HandleSynergies的MINOR_BLANKABLES进入BestActivePlayer.ForceBlank；当前嵌套测试驱动的边界另记，不能把Knockback注入点称真实原生回调。

## #1432 空响护符附加效果与能力列表

后续 #3569：#3426 移除空 user 回调后，远客护符的敌人状态也丢失。主机现按解析顺序、各自半径和概率处理眩晕、点燃、中毒与冻结，仍跳过用户绑定回调。R7 旧基线漏状态，修复后 77 项通过，能力包 27 项、BuildOnly、Core 11 项通过。仅离线，未验实机与第三方动态属性，未用 WINDOW。

PR #1433已合入main（`bb904f70`），#1432按源码口径关闭；实机未验，父总表保持开放。

基线`e77ffc98`，候选compat342/wire255。40开放Issue/0PR/3里程碑及#1122正文/全部评论已核；旧票仅ACK编号，不含真实空响效果。原user=null主机重放不调用护符AdditionalEffects，profile只记录最大force/stun；列表去重并限4条。现保实际份数/顺序、按每件原生倍率连乘，解析出的BlankModificationItem逐份调用原生私有方法，再执行唯一TriggerSilencer。最小52B布局与空relay保留，请求按count延长，byte255最多1056B，既有payload比较涵盖第五以后ID。

实际PickupDB及普通掉落表确认六件321/322/325/342/343/344均可获取，无4件上限；全部RegainAmmoFraction0、Reflectfalse，不为闲置字段新增null库存防护。322 force5/stun3，344冻概率0.5/积冻105/10秒/stun1，325火毒冻各独立0.5，342毒0.5半径30，343火0.5，其它效果半径25、stun1；321启用额外伤害50。新调用保中心房间ActiveEnemyType.All及各item的BlankDamageRadius，不能误用清弹半径或旧spec.damageRadius。

host实际TriggerSilencer(user=PrimaryPlayer)与远端ExecuteHostBlank分别在同步阶段保持slot0/请求slot及Freeze首次实例归属，finally恢复；不以4秒环境窗口代解冻归属。首版曾按“客机ForceBlank会向副本施加状态”增加额外ApplyEffect调用边拦截；回读真实房间选择发现网络复制体不ConfigureOnPlacement且AIActor禁用，不进入房间活动表，隔离原生体也已由#1382排除，因此删除这段无普通路径证据的拦截，不用人工列表夹具制造防护需求。保旧基础/额外伤害路径，仅确认本票不重复施加，尚不声称Gold321的旧外圈基础伤害语义等于原生；该旧缺口继续独核。

初稿、删冗余拦截及恢复旧额外伤害replay边界后均558源/63PNG/18引用编译0错误101警告；准入30/0、角标42/0、opcode219/219。能力profile两方23/0，四负控每项23检查：四槽12失败、倍率取max1、去重7、只解析首项11，主线程独立复现去重23/7。原生对象/库存为CLR边界，实际六资源另核。ACK11/0、旧caller/lifecycle97/0、reconnect19/0两方过，旧local/hash入口未运行，不记完整identity suite通过。

profile首轮生成源码漏using UnityEngine导致Mathf编译失败，未执行断言；reconnect首轮缺ResetRatMazeRecoveryBaseline一条CS0103，未执行，补依赖后另记通过。原生护符夹具首轮提取EnemyStunPrefix错误退出未编译，后一次7条ProtocolRevision/EnemyIdForActor缺依赖编译失败；修后真实322/344的ForceBlank→请求→延期→native效果→ACK基础32/0，扩展78/0后继续补边界，主线程最新97/0。

变长wire套件实际执行Collect/Resolve/Build/Write/Read/IsComplete分支及可靠ledger、重试、ACK与relay；22/0两方通过，最大count255=1056B、重复ID/六ID、固定revision而第五/六ID改变冲突、丢ACK完整重试与ownEcho均覆盖。四负控22检查：只比较前四ID4失败、旧固定长度14、重复份数丢失2、重试截断2；主线程独立复现尾部比较22/4。首轮漏blanksBroadcastReceived一条CS0103未执行，补真实成员后通过。此suite效果为记录端点，不代原生效果验收。

原生效果suite执行完整Silencer Trigger/AdditionalEffects与PlayerController.ForceBlank、Exploder径向伤害/击退/几何方法，实际Harmony开放委托与生产空响事务；profile使用实际ID对应合成配置。两份322得到25倍率且按距离只击退一次，344概率成功/等于0.5/未命中与重试不重掷，两个房间/25与30半径、不同效果原引用/顺序、null原生user不借host被动、基础10及旧额外50各一次、host/remote自然解冻与Stun自焚归属均执行。完整97/0两方通过；五负控每项97检查：漏附加调用35失败、漏force3、旧解冻归属2、新remote/host来源入口4、重复执行7。主线程独立复现漏附加、旧归属及新入口三项。首次重复效果负控锚点匹配request/relay两处而编译前退出，改成先提取HandleBlankUsed再变异后97/7，旧失败保留；无非预期正例运行失败。冻结219/0、眩晕272/0主线程相邻通过。

房间表/对象/Health扣血、物理位移、VFX与HandleSilence显示协程为明确边界，客机不登记网络体是生产静核及夹具条件而非真实注册调度执行。live activeEnemies原生正序循环保留，Stun死亡移除导致下一项跳过是原版语义；Health模型未真实执行房间注销，不能冒称验证了这条跳项。Gold321旧外圈差异已独核确认：完整位于7外25内时原生60而旧remote50，本票保原旧damage路径，不宣称它已修。没有游戏/Unity/Steam或像素验收。

当前进度：已勾 3/3（本轮 +3），真实效果/事务、变长列表、负控与有限测试独核均接受，修复PR #1433已合入。已有scope嵌套被动空响按实际user取来源，保存/恢复成立，不把外层remote原因误当内层host原生施加者。测试/编译生成源码、exe/DLL已清，只留独占TEMP日志结果，主线程完整结果`etgm-blank-native-expanded-main-f0615c10fdbb4676b49ffb89dfd9049f`。未实机、未用WINDOW，N/T不适用，未部署发行，旧失败/缺证与清理BLOCKED保留。反射/特殊blank回调、Gold旧伤害范围、毒火持续DOT来源等仍在总目标，不以本票代全量。

## #1429 玩家爆炸冻结权威

PR #1430已合入main（`f2e463e9`），#1429按源码口径关闭，实机未验，父总表保持开放。

基线`eae7a4fd`，源码compat341/wire255。已重新核40开放Issue/0PR/3里程碑及#1104正文与全部评论；旧票明确仅直接爆炸伤害，不覆盖状态。本项沿已有PlayerExplosionSource跨原生等待，捕获Exploder.HandleExplosion实际Freeze ApplyEffect，同目标伤害与冻结首次完整发送，保0x04爆炸资格及#EXPLOSION来源。32B纯伤害、52B附单冻结；Lawgiver doDamage0/doForce1用零伤害效果请求，不造ApplyDamage(0)。

独立真实资源核查纠正前轮初判：Glacier130/Chamber659的raw damageRadius=2，但forceUseThisRadius=false，所用VFX_Frost_Explosion_Small带ExplosionRadiusDefiner.Radius=3，实际GetDefinedDamageRadius=3，与freezeRadius相同；没有先前推测的2–3纯冻结外圈，不将该推断当实际验收输入。Lawgiver184末发四选一冰弹实际doDamage0/doForce1，冻结101/12秒成立。Glacier55/10、Chamber659为70/10；后者由正常枪647在Hollow变形选659。默认Ice转换真实DefaultFreezeExplosionEffect为120/10，静态配置与Gun597普通variant6一致；转换用raw damageRadius设freezeRadius，随后伤害才取定义半径，二者不得混同。原始轻量摘要保留TEMP `player-explosion-freeze-agent5-47dba267b0e54d22aadddcf1d4bc4525`，仅资源/源码非运行验收。

实现不改共享ScopedNativeIterator：实际原生MoveNext装finalizer，清当前来源的请求列表后发送，外层原有wrapper随后还原scope，正常/yield/异常均有收尾。主机本地冻结记录slot0，原生效果/自然解冻继续执行；主机玩家直接爆炸伤害也只在原生ApplyDamage调用边保持slot0，避免既有unknown，不重复观察，finally恢复。onExplosionBegin仍在该范围外；ApplyDamage内部同步伤害可继承上下文，不能笼统声称全部callback不受影响。即时/延期沿既有动作解码与ACK，Gone只挡冻结不挡原爆炸伤害。核心、资源整合及主机归属补修均558源/63PNG/18引用编译0错误101警告；准入30/0、角标42/0、opcode219/219可达。独立核心/资源联接/主机直接归属静核接受，定向夹具继续。

资源kind6按同类型ExplosiveModifier实际component序号登记doExplosion/isFreezeExplosion配置，不要求doDamage；复制保真实资源及duration12区别。实现者与主线程最终125/0，主线程错误要求doDamage负控125项10失败。实现者十二负控各125检查：漏爆炸31失败、误收disabled2、误收未启用冻结2、要求damage10、错组件1、忽略duration6；旧共享模板13、丢爆裂15、比较动态量14、错协同组件3、漏beam4、忽略资源2。r1为122/0及11项预期负控，r2增加duration判据；没有非预期失败。CLR资源引用为合成对象，真实资产证据独立记录。r1前一条临时API编译/清理命令在CreateProcess前被策略拒绝，未启动、未求值GUID且未创建目标；后专用runner使用新独占目录，未处理原被拒目标，拒绝不当编译已执行。

旧爆炸直接伤害回归已两方24/0/0，保持32B类别和旧engaged消费者；该夹具ApplyEffect明确不适用、不代新冻结。早期旧爆炸a1在pending-spawn adoption锚点不唯一处退出、未编译；a2缺AIBeamShooter及ReplicaRootPlayback.Restore两条编译错误，程序未执行，补依赖后24/0，旧失败保留。Stun相邻compat340硬编码1失败已改为PluginVersion与compat配对，主线程272/0。冻结最终两方219/0；Devolver两方152/0，主线程Sword31/0。其它普通命中runner只补必要范围外依赖，未执行项不记通过。

`tests/test_explosion_freeze.ps1`复用现有冻结/健康/事务模型，执行完整原生ExplosiveModifier、ExplosionData、Exploder.HandleExplosion协程与三个工厂、真实Harmony源/factory/MoveNext transpiler/finalizer，真实GameActor效果与解冻链。最终两方268/0；Lawgiver纯冻结无直接伤害调用，默认Ice取raw冻结半径、实际伤害取VFX definer，严格边界/房间/ignore/engaged/Gone/致死保，源弹销毁后等待、嵌套来源、重试/延期及纯32B对照均覆盖。两次Glacier直接伤6加自然解冻33.33，inline/deferred/host均玩家及房间45.33、world0，首次实例归属及清理成立；声明的是有限健康桩下统计，不代实际游戏血量。

实现者扩展负控：提前发送183检查80失败、漏延期229/19、错半径251/7、丢量268/22、错Gone268/2、错致死268/3、丢解冻归属268/3、仅正常返回收尾267/2、丢host伤害归属268/2、伪零伤害268/2；主线程独立复现提前发送、错半径、仅正常收尾三项。部分负控缺包会使后续步骤异常，按实际完成检查数记，不假称全部268。早期基础50/0及缺冻结transpiler31/14、缺finalizer12/8保留，未称最终版本重跑。

完整原生ExplosionData.GetDefinedDamageRadius参与执行，配置RadiusDefiner与冻结资源地址为夹具输入，资源发现另由125项及只读资产证明。Unity销毁时刻/对象、协程时钟/物理遍历、Health扣血、VFX/Goop/击退/通知/弹丸清除为明确边界；Bore和MatterAntimatter调用点安装但本新套件不冒称覆盖，它们直接伤害仍由旧24项承担。首扩展232项1失败为夹具Object真值判断遇未初始化组件，修后259项1失败为重复爆炸复用首次收包的累计计数断言；最终按本次前后delta验证，旧失败保留。

本轮编译/定向/资源/相邻生成源码/exe/DLL均已清、保独占TEMP日志结果；主线程最终输出`etgm-explosion-freeze-final-main-e5001cce6bde4a70a8780441cc73d189`。旧资源脚本及此前清理BLOCKED不重试。

当前进度：已勾 3/3（本轮 +3），产品/资源/事务定向及最终独立测试审查均接受；普通命中相邻补必要范围外依赖，Devolver152/0、提前发负控120/44、伪零伤害152/4。补依赖中的重复Hold与负控多行锚点问题由静核发现并在执行前修正，不记虚假运行失败。修复PR #1430已合入。未实机、未用WINDOW，N/T不适用，未部署发行，旧失败/缺证及清理BLOCKED保留。IceBomb109/ProximityMine、blank/同伴及其它状态来源另行处理，不以本票代全量。

## #1426 眩晕命中权威

PR #1427已合入main（`9a2250c5`），#1426按源码口径关闭；实机未验，父总表保持开放。

基线 `950e0588`（已合冻结compat339），候选compat340/wire255。实时开放41票/1PR、3里程碑及分页末尾已核，#456正文与4条全部评论已读，旧星环下行及3/4历史验收不改。本票仅承接普通Projectile与BasicBeamController实际Stun调用上行；纯眩晕弹进入既有命中scope，主机原生Stun保概率、Max计时、免疫/无敌帧与中断语义，0x2C有序动作新增kind3。普通非致死门与beam致死后实际调用分开，保冻结/退化顺序，不改星环下行。

修复PR #1427已合入。产品已整合真实Stun调用点wrapper及kind3参数：flags bit0为createVFX、bit1为beam允许本次致死后的调用，offset8为有限float时长，其它保留位入口检验一次；普通动作保原非致死门。捕获scope核实际source projectile，多目标沿最近对应pending，零伤害效果不伪造ApplyDamage；原生EnemyStunPrefix仍负责范围外副本调用。本轮核心及后续衰减补修均558源/63PNG/18引用编译0错误101警告；准入30/0、角标42/0、opcode入口exit0。相邻Devolver152/0及既有星环48/0两方各执行一次，实现者fake-zero-damage负控152项4失败；相邻夹具不代新Stun功能。

主线程检查原生GameActor.Update发现BeamStatusAmount原来每帧减DeltaTime/2；客机AIActor禁用后只加不减，导致331门槛提前、停火后不回落。已在现有client TickEnemyGhosts有效actor之后、parked/outage/无快照早退之前补同一原生公式，使用BraveTime.DeltaTime而非unscaled dt。独立静核确认现役client每帧一次、host不重复执行；定向时钟/停火验证待收口，不声称跨端同帧相位。

独立最终核心审查确认实际HarmonyX2.9按ParameterType注入MethodBase，不要求transpiler参数名；真实游戏IL两处Stun各一次，beam的BraveBehaviour.projectile getter及压栈顺序成立，Glaive独立碰撞入口未被重复捕获。另发现确定中断副作用：真实BulletManVest15HP、explode动画12帧均非无敌，Gun539伤12后成功Stun会经Interrupt→EndContinuousBehavior→ExplodeInRadius.EndContinuousUpdate同步self-immolation，原初稿action前已恢复命中slot，使剩余3血与击杀归unknown。已在真实Stun期间保存/设置/恢复现有applyingEffectAttributionSlot，remote用请求slot、hostlocal用0，保原生自焚/奖励；ACK仍只记直接伤害，不把结束回调伤害再并入。此补修后再完整558源编译0错101警告，独立最终静核接受，实际中断链正负控待补验。

星环旧夹具首轮43条编译错误（compileExit1、testExit-1、checks0）保留，原因是现役BraveTime、材质/精灵/碰撞体、身体字段、ProjectileWire及Displacer退休字段依赖缺失，未执行断言。随后补齐依赖与旧8字节状态/版本/间隔期望才48/0；后者仅阅读发现，不伪作首轮断言失败。首轮目录`etgm-1426-stun-vfx-current-20261123-a1`保result，旧runner未写compile.log，错误数量来自当次工具输出、不重跑补造。

实现者另核Gun539带霜子弹时，普通Projectile在状态块前只算一次killedTarget；Stun中断自焚后仍会继续调用列表冻结。候选已将普通状态资格缓存为直接伤害后存活结果，kind1/普通kind3使用该值，Devolver实时死亡资格及beam调用语义保持。恢复的是原生调用一致性，未宣称已证像素或玩法损失；独立复核确认0x28/0x2C解析互斥、入口没有更早独立退化动作污染该资格。最后此窄修完整558源0错101警告，原生混合顺序正负控随定向suite交付。

`tests/test_stun_hits.ps1`复用冻结runner而非另造伤害模型，编译真实BehaviorSpeculator.Stun/IsInterruptable/Interrupt/EndContinuousBehavior/类级中断/OnPreDeath/EndStun/VFX退休与原生计时语句；Stun调用保留在被真实Harmony改写的Projectile.HandleDamage与BasicBeamController.FrameUpdate体内。原生ExplodeInRadius.EndContinuousUpdate实际经生产NetworkDamagePrefix/Postfix和房间/击杀账；即时/延期/host自焚均伤害15、击杀1、world0，ACK仍12/3，异常finally还原原归属。光束真实概率/门槛及每帧积累与衰减对照，停火回零后重新积累；普通自焚后仍按原生调用列表冻结。

实现者完整272/0，主线程最后将278基准积冻量校为33后独立272/0；基础191/0、扩展首轮249/0保留，本轮Stun夹具无非预期编译/运行失败。实现者十负控每项272检查：漏延期25失败、丢VFX9、错beam致死门2、反序4、改概率3、时长累加3、误拒不可中断2、丢归属3、漏衰减10、状态阶段重判死亡2，均命中指定断言。主线程独立复现最后三项，272/3、272/10、272/2。早期缺Projectile transpiler125/34、缺beam transpiler191/16保留，未称最终版本重跑。冻结最终相邻主线程219/0；旧Devolver152/0及星环48/0保留。负控锚点因存活资格缓存变更已同步，静态核对不单算测试通过。

行为夹具对资源解析使用显式地址边界，Health扣血、Unity对象、VFX、生成/奖励、碰撞遍历与调度仍有桩；beam充能/发射/状态门执行原生条件，骨骼/渲染工作不模拟。副本衰减执行生产foreach前缀并静态核真实client调用资格，不宣称Unity更新帧序或跨端阈值相位。实际资源只读报告不代运行时加载。生成源码/exe/DLL均在独占TEMP清理，主线程最终结果保留`etgm-stun-final-main-0dc0d1d024c44223870bed3af41c0d1d`，负控/相邻结果同前缀各自独占；旧资源脚本清理BLOCKED不绕过。

当前进度：已勾 3/3（本轮 +3），独立最终静核接受产品及有限测试保真性，恢复动态死亡门的负控对应实际原生调用差异。修复PR #1427已合；未实机、未用WINDOW，N/T不适用，未部署发行；旧失败/缺证及清理BLOCKED保留。该票不代爆炸/blank/同伴或其它状态来源。

独立只读真实资源确认Gun539未蓄力/蓄力档分别12/200伤害，眩晕均0.3概率/3秒；普通正控使用前者。Gun331 Disintegrator实际ShootStyle.Beam/AppliesStun=1、眩晕3秒，BasicBeamController的statusEffectChance≈0.6、TimeToStatus0.5、chargeDelay≈0.6；beam概率由原生SliceProbability而非弹丸默认StunApplyChance=1决定。Barrel7为0.2/2.5秒，H4MMER91末发0.2/3.5秒，Pillow335第二模块1/5秒，Tachyon562同类型协同组件0为0.25/1秒。Camera481协同属于特殊区域攻击，不自动算入本票。资源报告保留于TEMP `stun-resources-agent5-0e4a416aa61a4fbf924659583db1f27a`；两份本轮资源检查脚本清理在执行前被策略拒绝，标BLOCKED、不换方式重删。报告前首次stdin读取因输出路径错误退出，无失败报告或解包产物；不是产品行为反例。

## #1423 冻结命中权威

PR #1424已合入main（`4d0eae0c`），#1423按源码口径关闭；实机未验，父总表保持开放。

基线 `9312bafc`，源码候选compat339/wire255，修复PR #1424。开放Issue40张、PR0张已核，独立发现的寒45命中缺口见后续审查。本项把实际GameActorFreezeEffect调用及原生配置来源、FreezeAmount、partialAmount附入现有命中事务；不重掷概率，不把冻结抗性/积累规则改写成手工公式。普通Projectile伤害路径只在非致死时施加；BasicBeamController原生在伤害/OnHitEnemy之后施加冻结，即使本次致死也会调用，按独立action保留其语义。冻结与Devolver共同出现时保存实际调用顺序。

普通碰撞、无外层碰撞的Projectile.HandleDamage（如钻头路径）及有冻结配置/被动来源的beam建立作用域；无此能力的beam不额外分配等待列表。0x2C类型沿32B命中头，后接20B动作（退化或冻结，来源地址及实际积冻参数）；即时/延期、重试与ACK继续既有0x20机制。来源表按PickupObjectDatabase及现有gun module/variant助手解析普通/蓄力/最终弹、alternate/final volley、弹丸/beam协同、BulletStatusEffectItem、ChaosBulletsItem和Clear IounStone。接收时复制真实配置并仅改FreezeAmount，保留晶体、爆裂和头顶资源引用，不修改共享模板或先前活动效果。

独立静核发现自然解冻的Freezer Burn发生在命中作用域外，原初稿会失去玩家归属。已在真实OnEffectApplied记录该运行实例的来源slot，OnEffectRemoved执行自然伤害时恢复归属；同identifier后续积累不抢走原实例归属，原生OnDestroy清理登记。主机本地同样记录slot0；不手工制造解冻伤害。游戏所用mscorlib无ConditionalWeakTable，使用实例表与原生生命周期清理。后续静核又发现AIActor覆盖OnDestroy且不调用基类，原217项中的直接基类调用不足以证明实际敌人销毁；产品已补挂真实AIActor入口，真实派生OnDestroy片段及缺派生钩子负控已补验，保留这一缺陷及旧夹具边界。AIActorDummy继承该入口，原生继承链未见其它覆盖；独立最终静核接受。

生产行为入口 `tests/test_freeze_hits.ps1` 编译完整原生GameActorFreezeEffect、GameActorEffect及RuntimeData，配合原生ApplyEffect/抗性/移除/更新、Projectile伤害/延迟、变形/擦除和实际被动beam回调；真实Harmony及生产安装、包、即时/延期、重试/ACK、伤害Postfix和房间账参与。最终主线产品与完整Devolver夹具整合后，实现者与主线程各219项0失败，缺派生钩子负控各219项2失败。真实AIActor.OnDestroy通过反射调用其DeclaredOnly入口；确认原生房间/枪VFX/回调注销路径，Unity销毁调度仍未执行。

此前版本两方217/0保留，主线程缺安装97项44失败、丢解冻归属217项3失败；实现者缺销毁清理217项2失败，均为预期反例。更早候选8项负控按当时版本记，不追认新版重跑：缺安装91/40、丢积冻量188/22、丢partial188/4、漏延期188/9、客机本地施加188/38、反序188/2、改概率188/2、beam致死门188/5。首轮夹具Object漏partial的CS0260编译失败保留，不当行为反例；后续派生入口与完整相邻夹具整合首次编译/执行均成功。

上述夹具FreezeCrystals为空，图形分支仅编译；来源地址注入、beam遍历为有限driver，Unity、时钟、生命扣减、生成/奖励和传输仍有桩边界。独立资源入口 `tests/test_freeze_resources.ps1` 执行生产解析器、现有gun助手与原生字段声明，六类配置和资源对象为人工数据库；实现者与主线程各85/0，主线程共享模板变异85项4失败。实现者另执行全部六负控，每项85检查：共享模板4失败、丢爆裂资源1、错误比较积冻量2、错component2、漏beam4、忽略资源1；均命中指定反例。它证明解析/复制语义，不代真实资源加载或Unity画面。

另一子代理用UnityPy只读真实序列化资产，核到六类41个来源地址，以下元组依次为pickup/sourceKind/projectileKind/module/variant/component。Cold45 `223/0/1/0/0/0`积冻30、Ice Breaker `225/0/2/0/0/0`积冻30、Ice Giant `387/0/1/1/0/0`积冻80、Tachyon协同 `562/1/1/0/0/1`积冻30、Super Soaker光束协同 `10/2/1/0/0/0`积冻200、Condenser `278/3/0/0/0/0`积冻33、Chaos `569/4/0/0/0/0`积冻150、LightBlue Ioun `264/5/0/0/0/0`积冻30（Identifier=1=CLEAR）。Tachyon同类型组件0不开冻结、组件1才开启，产品component索引成立。各配置三种有序晶体及跨bundle爆裂资源指向一致，头顶资源为null；未把运行时克隆引用或非序列化crystalNum当资源实测。

该只读核验还找到Lawgiver184最终volley的模块1/普通variant2冰爆炸：ExplosiveModifier的FreezeAmount101、duration12，六类表未登记且无法按配置匹配。它属于票面排除的独立爆炸来源；另一子代理核到Exploder协程等待后才施加，普通冰爆炸无命中scope且延迟时外层scope已退，因此是既有爆炸上行缺口，不是本修复吞掉效果，不计入已覆盖。原始轻量交接保留在TEMP `issue1423-freeze-resources-agent5-4f0067a90fa94adbbaadafbc3bb24755`，不拷贝游戏资源；爆炸链另行审查。

资源整合后与派生销毁补修后均完整557源、63PNG、18引用编译0错误101警告，准入30/0、角标42/0、opcode219/219及策略reasons=0。相邻Devolver152/0、Punchout25/0、Sword31/0均由实现者与主线程各运行一次；实现者fake-zero-damage负控152项4失败。旧命中夹具明确排除新冻结分支并由定向suite负责；其余旧runner只补依赖，未重跑则不记通过。当前进度：已勾 3/3（本轮 +3），仅源码/离线判据；PR #1424已合入，实机未验。

本轮行为/资源/产品及相邻输出在独占TEMP目录，生成源码/exe/DLL已清、仅留结果。最初资源目录`etgm-freeze-resources-20261123`的Git链接所指工作区配置实际指向`8781/multiplayer_mod`，停止使用并保留原稿，不改旧Git配置；合法v2工作区的提交才被整合。旧API临时目录及freeze-native-rg.txt先前清理受策略拒绝，保持BLOCKED、不换方式重删。其它旧失败/清理BLOCKED保留。不运行实机、不用WINDOW，N/T不适用，未部署发行。

## #1420 Devolver命中权威

交付状态：PR #1421已合入main，#1420按源码口径关闭，实机未验。

基线 `e6f5ceb8`，修复PR #1421，compat338/wire255。已复核40张开放Issue、3个里程碑；本项无重复修复票。针对真实 `DevolverModifier.HandleHitEnemy` 回调，普通弹碰撞和BasicBeamController帧处理内先保留本次实际伤害请求，在原生概率与层级选择执行后把退化目标附入首次发送的0x20包；不重发同序号的升级包。0x28类型使用32B旧头及按顺序16B GUID目标，允许仅效果的零伤害请求。沿现有重试、去重与预算延期；主机先落真实伤害并记录ACK血量，再调用原生Transmogrify，致死跳过。无直接伤害及延迟伤害前的退化不补造伤害；主机原生入口保留，不给复制体设置ParentRoom。

补充核实：`HealthHaver.IsVulnerable` 的getter本身读取 `!spriteAnimator.QueryInvulnerabilityFrame()`，所以前轮“无敌帧OnHitEnemy可达”不足以证明可成功换体。该路径仍按原生资格判断，不能把设计疑点当新产品缺陷。

独立静核检出初稿统计错误：30血受6伤害后退化，原生Erasure清除剩余24血被追加到玩家及房间伤害，虽然ACK仍为6。已用真实变形健康对象和Erasure来源记录本次清理，保留死亡/击杀归属后跳过伤害累计；本端主机Devolver也使用同一语义。新旧体登记及奖励链已有消费者；直接SpawnVFX的poof未被现有具名VFX捕获，wizardred音频虽有hook但源对象在下一次投递前销毁会丢失租约，两者仍未修。

`tests/test_devolver.ps1` 的152项由实现者与主线程独立执行，均0失败。编译完整原生DevolverModifier/DevolverTier，以及原生Projectile伤害/延迟协程、Transmogrify/EraseFromExistence/IsVulnerable切片；真实Harmony和生产安装/收发/延期/ACK/Postfix/房间账参与执行。普通与beam多目标、原生概率/层级/拒绝、零伤害与延迟顺序、列表多目标及异常作用域均覆盖；即时、延期及主机本地路径均为伤害6、房间6、击杀记账1、Spawn调用1及奖励调用1，接收ACK为6/24。碰撞/beam遍历、Unity对象、调度、生命扣减及Spawn/奖励内容仍为边界桩，不能当真实生成、掉落或游戏验收。

九个变异均检出：缺安装95项29失败、缺transpiler95/26、提前发送120/44、漏延期152/16、致死前换体152/7、擦除后取ACK152/2、伪造零伤害调用152/4、缺finalizer152/3、清理伤害入账152/8。主线程另独立复现缺安装及清理入账两项。负控中的缺失结果使部分后续夹具步骤异常，按实际完成项记数，不冒充全部152项；runner均确认指定行为反例。首次夹具CS1738为旧C#5编译器不支持原生反编译命名参数语法，改Roslyn后通过，失败记录保留。

初稿及统计补修后完整555源/63PNG/18引用均编译0错误101警告，准入30/0、版本角标42/0。opcode入口首次因默认Roslyn目录缺失退出，改用现有PS7 parser参数后219/219可达、策略reasons=0；保留首次工具失败。独立静核接受统计补修，并以实际HarmonyX 2.9 IL及安装顺序核实现有Vitals接触记录与Devolver作用域在普通路径下互不覆盖。当前进度：已勾 3/3（本轮 +3），仅源码/离线判据；修复PR #1421，未实机。

相邻Punchout 25/0、Sword 31/0由实现者和主线程各执行一次；旧命中切片补齐非Devolver依赖，明确不代新功能覆盖，Sword原有长度遍历排除新的0x28–0x2B类型并交本票定向suite验证。其它定位发现旧夹具缺roll依赖、ReplicaRootPlayback、AIBeamShooter、Exploder.Explode及旧pending-spawn提取锚点失配；未当通过。LifeOrb/knife attribution补roll常量后未复跑，原失败保留。只读真实Assembly-CSharp IL另核实普通弹先伤害后OnHit、Beam三个回调、Devolver单一Transmogrify调用，以及换体Spawn→HandleRewards→Erase与原生IsVulnerable动画帧门；属于静态证据，不是游戏执行。

本轮编译、准入、角标及相邻测试均已清理其生成源码/exe/DLL，只留结果。旧失败/清理BLOCKED保留，未实机、未用WINDOW、N/T不适用，未部署发行。其它变形来源、独立poof与音频同步继续审查，本票不代全量。

## #1413 出生队列的定义顺序

接续基线 `d4171d65`，compat337/wire255。已重新读取40张开放Issue、全部开放PR（0张）、3个里程碑及#1390正文/全部评论。沿Wiki `SpawnEnemyOnDeath.HandleSpawn` 到原生延迟物理、主机初始/最终定义、客机建体边界继续检查。

`HandleEnemySpawn` 原来只给已创建复制体做位置序号比较，未就绪或每帧两具建体额度耗尽时则直接覆盖 `pendingEnemySpawns[id]`。IP适配器不保证顺序；较新落点先到而旧出生定义后到，可把新定义覆盖。旧包在下一帧额度恢复后到达时还会直接建体，删除更新的pending。pending pose偶尔能纠正它，但不是建体前置条件；主体隐藏也不能纠正先到死亡的原生特效位置。

候选仅在入口从incoming/pending选择较新序号的整份定义，随后继续原就绪、额度与建体流程，保留最早排队时间。序号回绕沿用现有比较；已有序号的pending不会被无序号重试抹掉，纯旧格式继续原行为。不新增消息、协议字段、重排队列或防御框架。

`tests/test_enemy_spawn_position.ps1` 新增实际 `HandleEnemySpawn` 资源解析前路径；Unity建体替换为记录包、位置和最早arrival。覆盖两个创建限制、限制解除时旧包到达、重复/回绕、新旧格式、墓碑和额度。主线程及独立执行基线 `-SourceRevision d4171d65` 均为54项12失败（exit1预期负控），候选54/0（exit0）。夹具开发中的重名变量和缺Vector3.zero编译失败先修后执行，不当行为负控。完整553源、63PNG、18引用编译0错误101警告；独立反驳确认IP和每帧预算下可达，静核接受。相邻高度46/0、存在性1331/0及26变异通过（入口exit0；变异程序exit1预期）。

当前进度：已勾 2/2（本轮 +2），PR #1414已合、功能票关闭。未实机、未用WINDOW、未部署发行；N/T不适用。出生测试内存编译；高度、存在性和私有产品编译自动清除生成物，仅留TEMP日志/结果：`etgm-pending-spawn-20261123-product`、`etgm-pending-spawn-height-114688aec9da485fbb25f330c65cf5c6`、`etgm-pending-spawn-presence-6fa025c55fc447648f9e7d591633951c`。旧失败和清理BLOCKED保留。#1390票面此前总数3/3但勾选实际2/3，已依据PR1411最终编译补回第3项，明确本轮+1；旧失败不改。

## #1415 增援编码临时分配

基线 `9ae96b65`。#884已复用集合，本项只处理 `ReinforcementVfxWire.Encode` 的每字段 `GetBytes` 和记录临时float数组。原每包有7个头字段数组、每记录15个临时数组。复用既有小端writer直接写独立返回包，uint64拆为低/高32位；签名/布局/保留位/读取器均保持。空快照承担终态补发与音频水位，发送频率、空包、ToArray及音画语义全部保留。

同x64 CLR预热后4096次，基线空/单/17条满批分配为1,146,880 / 3,506,176 / 41,254,912B，候选229,376 / 491,520 / 4,685,824B，分别等于独立返回包。旧基线294项wire语义通过、3项成本失败；候选294项+24项字段/分配检查通过，独立执行复现相同读数。其后补齐total字段和10个浮点负零位模式检查，主线程最终294+34项全部通过（不追认为独立执行过新版）。完整553源0错101警告；独立静核接受字段偏移、uint64高位、带符号房间及浮点位语义。

验证入口 `tests/test_reinforcement_wire_allocations.ps1`，基线带 `-SourceRevision 9ae96b65 -ExpectAllocationFailure`。基线runner exit0/内部程序exit1为预期负控，候选均exit0。旧wire/集合runner仅补writer编译依赖；旧集合入口锁定已不存在的特定PowerShell路径，未绕过执行。额外运行旧 `test_spawn_reticle_audit.py`：16项12过4失败，原因是旧音频字段/调用串、插件号等于wire byte及旧22B定义锚点；不改变无关旧检查或其失败。

当前进度：已勾 2/2（本轮 +2），PR #1417已合、功能票关闭；仅codec分配证据，不代表Unity GC或Steam帧率。未实机、未用WINDOW、未部署发行，#513保7/9、#884保1/3及旧失败。所有本轮codec输出位于TEMP `etgm-reinforcement-wire-*`，入口已删除源码副本/exe，保留compile/test/result；构建仅留结果，旧清理BLOCKED不重试。

环境消费者审查：Meduzi正常房间的隔离actor仍由原生PlaceObjects挂在room层级，递归水面扫描足以覆盖，未当缺陷修；独立屋顶雪景见#1416。Devolver客机命中变形的权威缺口已由#1420修复，证据及剩余表现边界见本专题首节；不以Health/Status/Form存在当覆盖。

## #1416 屋顶雪景网络Boss绑定

实现基线 `9ae96b65`，整合基线 `8b150e9e`。原生 `HelicopterSnowController.OnEnable` 只查一次房间活动敌人；客机隔离的原生敌人和网络复制体均不在该表，`ProcessParticles` 因无boss而将涡旋范围置负。实际资源链 `Base_Nakatomi → FS4_Nakatomi_Flow → HelicopterRoom01` 的0号Helicopter与9号独立 `HelicopterBossPlaceable_Alt` 均必生；Snow System启用该组件，半径10、速度约0.05、250粒子/秒。此缺陷仅取消涡旋，普通降雪仍存在。

客户端OnEnable改为等待同楼层、同房、GUID `41ee1c8538e8474a82a74c4aff99c712` 的网络actor，绑定后退出等待；原生Start/Update/ProcessParticles继续执行。每次重启取消旧等待并清旧绑定，禁用、销毁、换层或退出client结束等待；原生死亡body仍保留涡旋到对象销毁。0.1秒实时等待每次新建，遵循本游戏Unity中构造时固定截止时间的语义；不恢复原生活动表、不传粒子、不改协议。主机保持原生入口。

`tests/test_helicopter_snow.ps1` 编译完整原生控制器、真实Harmony安装入口与生产绑定方法，Unity生命周期/调度/粒子为夹具。实现者与主线程各42/0；禁用安装反例均42项15失败。其余6个变异：错楼层8失败、错GUID7、错房间8、重复等待1、旧绑定1、复用等待1，均被指定断言检出。BossLight相邻入口两方24/0；placement实现者直接编译20/0。主线程整合554源、63PNG、18引用编译0错101警告。独立静核接受：带位置Instantiate在OnEnable前定位、跨字典移除不破坏枚举、同步完成可清登记、重启取消旧协程且死亡引用寿命成立。当前进度：已勾 2/2（本轮 +2），PR #1418已合，功能票已按源码口径关闭；交付仅限源码与离线判据。

开发失败保留：首轮执行异常缺汇总，查明Harmony桩参数名不符；修后41项7失败为销毁桩漏处理组件，修桩41/0；随后真实Unity IL揭示等待对象不可复用，改产品并增加负控后42/0。placement首次相对路径被旧csc误解析，三条CS1504，绝对路径重跑20/0；这些不是产品基线行为反例。

TEMP `etgm-helicopter-snow-*` 下雪景/相邻BossLight/产品编译已清生成源码、exe及DLL，只留日志结果；主线程产品结果 `etgm-helicopter-snow-product-9ba412ec179845dc8c7cd26ce79dd12c`。实现者placement输出 `etgm-helicopter-snow-placement-6e37b4cc505e4b8380b00e669c834c5c` 的exe因自动审批 `blocked by policy` 保留，未换方式重删。未实机、未用WINDOW，N/T不适用；无部署发行，#332仍8/33，旧失败和清理BLOCKED保留。

## 2026-11-23 当前整合

当前基线 `d112d2f4`（v0.336.0）。已读远端48张开放Issue清单、10张开放PR、3个里程碑，以及本批相关票正文和全部评论。API评论端点实际一次返回完整列表并忽略分页，按评论ID去重确认结束。Wiki网页返回404，但同仓库 `.wiki.git` 可读；取得 `33770063` 的联机实现地图、主题覆盖与本批函数页。地图1303主题不等于本项目已完成覆盖；游戏目录现有CodeGraph可用，再回读反编译具体实现。游戏父目录AGENTS当前不存在，继续遵守本仓库和会话提供的规则。

PR #1411已合入main（`b67f6b1b`），保留十个原PR提交；八张功能票按源码口径关闭，#23与#332仍开放，均已更新正文进度与结论评论。本轮+0，不改写旧验收或失败。Gitea不允许手动标记合并，原十PR在核实提交均为main祖先后关闭并注明经1411整合。源码compat337/wire255，未发行、未部署。

| Issue / 原PR | 子范围 | 当前复核 |
|---|---|---|
| #1378 / #1379 | 合法ID 0终态弹丸模板 | 产品路径成立；补齐主线五参数移除方法和出生位置字段测试桩 |
| #1381 / #1383 | 血量编码临时数组 | 限定codec优化成立，非整链或实机性能证明 |
| #1382 / #1384 | 隔离敌人的房间登记 | 补齐BossLightHelper网络血量/死亡绑定，24/0，断线负控24项8失败 |
| #1385 / #1386 | 子弹王零号事件与死亡子件 | 独立核验未发现新增阻断 |
| #1390 / #1398 | 原生物理后的分裂落点 | 独立位置接收时刻修复旧快照预测回跳，36/0，旧候选36项6失败 |
| #1399 / #1400 | 同房全员传送距离 | 原生COOP同样要求所有玩家满足Min/Max；独核成立 |
| #1401 / #1402 | 目标集合复用 | 限定暂存分配优化成立，Unity销毁和实机收益未验 |
| #1404 / #1405 | 无Owner的AI shooter弹丸 | 空Owner回退及权限边界成立 |
| #23 / #1403 | hit-stop新弹时钟与续包 | 补修历史淘汰后的队友弹暂停爬行，34项修前1失败/修后0失败 |
| #332 / #1380 | 高级龙死亡震屏 | 四名仅属OtherScreenShake，原生末震约12.85秒、身体销毁约15.68秒，18游戏秒覆盖 |

最终完整编译553源、63PNG、18引用，0错误101警告；兼容准入30/0、版本角标42/0、opcode可达219/219，策略reasons=0。高度46/0、存在性1331/0及26变异、根时标123/0通过；修复前锚点缺失和负控profile失败保留。完整命令结果、独核及清理边界见[验证记录](evidence-enemy-integration-20261123/verification.md)。

未运行游戏、Unity或Steam，未使用WINDOW，N/T不适用。#332仍8/33，#23仍0/0，旧实机失败和清理BLOCKED保留。全项目仍有未审函数、特殊路线及四人/异地/正常流程证据缺口，不以此批PR代全量完成。

## 初审基线与覆盖

本轮基线为 `origin/main` `588749ec`（compat335/wire255）。整体目标继续 #6/#4；该台账追踪当前发现，不把已修几个边界当作全量完成。

Wiki 分类目录克隆于 `%TEMP%\etg-enemy-wiki-audit-20261122`，本地核到152个敌人分类记录；按其落地函数映射得到446个不同函数名。项目 CodeGraph 索引覆盖6,280个文件且 up-to-date；逐条分析仍需回到本仓库现行实现及 `decompiled/` 原版调用链核实。Wiki克隆未修改、未提交。分类映射不等于446个函数均已完成产品验收。

## 初审确定缺陷与候选（当前状态以上节为准）

- #1381 / PR1383：`0xC2`敌人血量记录曾按字段创建临时数组；窄修复与零分配夹具已推送，PR待合。应用兼容代不变；实机未验。
- #1382 / PR1384：客机隔离敌人仍被原生 `RegisterEnemy` 放入活动/瞄准/房间事件集合。前缀现跳过这些副作用并保留 `EverHadEnemies`；补足该历史语义后的PR head 为 `38860fcb`，20项离线检查、7个变异及完整编译通过，PR待合；实机封门/增援未验。
- #1385 / PR1386：合法敌人ID从0分配。`0xCE`侍从事件接收端误拒0；死亡接管在状态缺失时把ID伪作0，而子件恢复又拒绝 `id == 0`。修改只拒负ID，并把状态存在性与 `wireId` 分开传递。离线用例覆盖ID 0落杖/丢帽、方向、墓碑、去重、ID 0子件恢复退休与缺状态时保留0号条目；未实机。
- #1378 / PR1379仍是另一条已开终态模板修复：`0x15`合法 owner 0 可恢复；不与 #1385 合并或重复认领。

## 后续审查

- Gun539普通命中及331光束眩晕已#1426/PR1427修复合关，3/3仅源码/离线；#456历史星环3/4及实机边界保持。原生其它Stun来源仍需按实际入口审查，不以本票代全量。
- 其它已定位的后续子范围：Ice_Gun130及Lawgiver184爆炸协程冻结未上行（#1104只含直接伤害）；远端blank以user=null重放，护符状态与击退强化未执行（#1122只修ACK）；狼扑击5点Wolf伤害/减益、升级蓝色Guon15点空来源伤害在客机无上行，主机归属unknown。来源与现役边界已静核，未当实机结果或全族覆盖，不先开没有修复PR的票。
- 后续实际装配证据已补：磁石护符322击退倍率5/眩晕3秒、冰霜护符344冻结概率0.5/积冻105/持续10秒，两者不加直接伤害；344除积冻量外与现六类冻配置/资源一致。狼492确实装配WolfCompanionAttackBehavior，解锁需猎人Past，RED_RIDING需346+492；减益速度/生命各0.5、保持血量比例、5秒Refresh，头顶引用是非空VFX_Debuff_Status（FullSerializer引用0不是null）。蓝Guon270仅升级体开启15点反击/3秒冷却，协同需270与158/286/69之一；普通体未启用。仅资源/源码，未实机，不把库存默认字段当生效。
- 爆炸冻结已开#1429/PR1430，当前实现与资源半径初判纠正见首节。Lawgiver纯效果成立，Glacier所谓外圈被实际RadiusDefiner反驳；不改写为已验。现ScopedNativeIterator的after只在正常MoveNext返回执行，产品改为原生MoveNext finalizer收尾而保共享入口；IceBomb109/ProximityMine入口尚无来源scope，另记未覆盖。
- blank附加效果与份数列表已开#1432/PR1433，当前状态见首节。实际六护符RegainAmmoFraction均0，撤回早期“需要处理补弹null分支”的推断，不新增库存防护；保真效果与事务验证继续，Gold321旧外圈伤害、毒火持续来源等不冒称本票覆盖。
- Item295实际燃烧效果只留客机副本，主机不推进DOT；主机原生毒伤后续tick也缺施加者归属，需保存实际运行效果因果，不能把所有poison硬归slot0。Devolver独立poof与旧体销毁音频另需终态消费；#214/#372既有登记与旧捕获证据不等于该擦除链已验，不改写旧证据。
- 毒火后续真实资产补证：295启用Fire为4DPS/4秒/fire，普通概率0.2；204启用Health为3DPS/2.5秒/poison，普通概率0.5；两者beam均用SliceProbability(0.25,tickRate)，Refresh/None抗性。295点燃Goop、204不点燃；295两种真实身体火焰引用、204毒头顶与拖尾均非空，不把闲置Health/Fire字段当启用效果。两者没有有效GreenFire来源，不冒认绿火资产覆盖。
- 毒火持续归属的准确后续插点已由源码/真实IL确认：GameActor.ApplyEffect新实例分支的OnEffectApplied调用（IL_03BA）登记，旧ID刷新分支提前ret，不抢环境先装实例；RemoveEffect(int,bool)的OnEffectRemoved调用（IL_0042）清理，AIActor.OnDestroy补死亡跳过移除路径。只在Health.EffectTick包来源，Fire仅调用一次基类，避免双扣；不钩共享基类空OnEffectApplied，不按“owner缺项”给已有环境状态补归。当前只读方案，不是已实现或验收。
- 客机投射物状态命中的上行缺口已由源码与实际资源独立确认：Gun223「寒45」普通弹伤害6、AppliesFreeze=1/概率1、FreezeAmount=30积累，命中100HP且无效果抗性的GunNut后，客机原生ApplyEffect只作用于副本，0x20未携效果；主机仅扣血、不增加冻结积累。副本AIActor被禁用又不推进EffectTick。0x8B及#434/#432/#537/#456均为下行表现，#456票面明确不含玩法命中传输。冻结枪弹/beam修复见#1423首节；毒/火/魅惑/奶酪/眩晕和爆炸/blank/同伴等独立入口继续审查，不以冻结一票代全量。
- 冻结配置是内嵌普通C# class，ResourceCache不能按对象查询；实际寒45/Condenser/Chaos的FreezeAmount分别30/33/150，排除固定模板。#1423已按真实来源和动态积冻量编码，不发送Unity实例ID；实际资源地址的独立核验结果与执行边界见首节。
- `DevolverModifier.HandleHitEnemy` 权威缺口曾在 `967445bc` 独立定因，现已#1420/PR1421合入；主机主动Transmogrify的旧#213验收不能证明当时客机请求已覆盖。其它变形来源与独立表现仍在范围内，当前状态见本专题首节。
- 该修复须保留实际modifier配置（枪、Devolver子弹及协同有不同安装/命中概率），并将每次目标命中与真实非致死结果关联；不能在OnHitEnemy阶段升级已经首次发送的同序号伤害包，否则ACK去重/延期队列会忽略新字段。不能给客机补ParentRoom而本地换体。还需处理原生无直接伤害但有回调的路径：动画无敌帧返回HEALTH、零伤害、爆炸怪延迟伤害，以及BasicBeamController的三个OnHitEnemy调用点。仅把变化绑定到一个现有damage pending不足以覆盖这些语义；无实机证据，不把待设计当完成。
- Boss音乐 `0xCF` 把 owner 0 用作全局语义，但敌人ID 0也合法；客机按 `owner != 0` 才查敌人。该身份歧义影响 emitter 选择；原生方法确实把参数对象交给 Wwise，但现有代码称Boss曲为2D，且 `MaxAttenuation=0` 不能证明空间/总线后果。没有听觉或绑定证据证明可见产品偏差，不新建修复Issue。玩家枪龙消失 #924 仍为独立UNVERIFIABLE问题，勿把它归因于此。
- `SpawnEnemyOnDeath` 初审仅发现先Spawn再移动的顺序疑点；后续#1390已对照原生延迟物理消费定位并实现，PR1411补齐跨通道预测时钟。限定源码/离线成立，仍无实机首帧呈现证据。
- 全源码敌人ID零值门扫描确认 #1385 两处误拒已修；`TryFindEnemyActor` 使用 `-1` 表示未找到，其余本次命中的正值条件多属环境/独立对象身份，不直接套用 ushort 敌人ID口径。继续逐Wiki入口检查消息生产、接收、状态及终态闭环。
- 继续按Wiki函数入口审计原生创建/配置、房间归属、根/子表现、状态变化、死亡、退休、重用与迟到包；逐一查重开放Issue/PR。静态证据只用于定因，不取代跨端或实机验收。

## #1385验证边界

候选源基于 `588749ec`。`tests/test_bulletking_presentation.ps1` 经真实 `HandleBulletKingToadieEvents` 与 `PrepareBulletKingNativeDeathShow` 离线切片，71项原有线检查、零ID事件夹具、67项观察器、12项分析器和35项源码接线检查通过；完整构建551源/63 PNG/18引用，0错误99警告。独立静态复核确认正常ID、零ID与缺状态边界；该复核不是动态/实机测试。

没有运行游戏、Unity/Wwise或WINDOW配对；N/T不适用。完整Bullet King侍从特效、王座死亡演出、跨端呈现及全敌人族覆盖仍未验。两处本轮TEMP结果位于 `C:\Users\admin\AppData\Local\Temp\etgm-bulletking-zero-test-8df553385476448e8524afd41758b24d` 与 `C:\Users\admin\AppData\Local\Temp\etgm-bulletking-zero-build-1d1533b2eb314dd5b652fed09a99e097`；清理命令被执行策略拒绝，记录CLEANUP_BLOCKED，未绕过。输出只含离线夹具exe或私有编译DLL/结果，作为本轮结果残留。
