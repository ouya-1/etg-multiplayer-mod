# 武器特殊弹幕：限定验证

2026-11-15，发现/修前基线`56237532`；候选合入NPC工具PR993后继续融合。未实机、未部署/发行；未用WINDOW。这里记录实际方法与边界，不把检查数视为武器覆盖或功能完成率。

## #1104：玩家原生爆炸直接伤害

产品8b341f75/34d0c420整合1f9da6e9/9b8b6f2e，三处来源调用绑定本端玩家，factory消费pending并沿ScopedNativeIterator跨delay延续；仅原生iterator直接engaged getter和ApplyDamage调用适配。snap0x80至pending/live/marker，EnemyHit0x04明确爆炸语义；主机inline/deferred不套玩家Boss倍率，以engaged交原HealthHaver判断。协议仍wire255、32B EnemyHit，compat305。八位mask已满后恒false检查删除，历史counter保留。产品独立源审接受。

fixture6d6ed599整合4753828f，完整外部Exploder iterator/factory、ExplosiveModifier及Bore HandleBoring/OnDestroy只抽取到TEMP；实际Harmony接源→iterator→NetworkDamagePrefix→BeforeEnemyDamage→Queue→host inline/deferred/ACK及快照pending/live。HealthHaver伤害副作用、Unity、几何/协程、连接与传输仍CLR模型，不称完整Bore、Goop/击退/状态效果/视听或已发run-scope跨层验收。

r1当前22/0、真2fe41037基线7通过/15精确失败已执行，但独核发现桩Fire/Ice/Poison及Unstoppable数值不符，参数结论受限。06246260仅改使用子集为原生4/8/16及5（不称完整枚举镜像），独立核值与22/15集合未变。修后r2绑定38fd12aa，当前22/0/0、真基线7通过/15指定失败/0ERROR；两侧Roslyn.Emit成功，warnings148/74、各hidden1、errors0，test0/1、runner0。完整负控名字/消息见tests/player-explosion-damage-1104.md与result，编译失败或任意异常不算负控。

相邻presence使用新TEMP入口及-SkipMutations，仅当前1331/0，名称baseline不代表历史源码；height当前30/0。两套编译/test/runner均0，warnings28/11、errors0，生成物已清，保日志/result。维护c754cc61经非实现者独核接受，原C#用例/提取/变异不变。BossRush八位mask、Clock marker与visual合同仅源码适配；旧BossRush/Clock入口仍含SHA/local约束，本次未执行，不记通过。

完整编译r1绑定4753828f为502源，r2绑定bbf419ae为503源；最终r3绑定ec63c43d，保换主机/F9离会主线后仍503源。三套均63资源/18引用、0错误/103警告、compiler/runner0、cleanup=DELETED/confirmed、residual=[]，仅保result。focused受测方法未改，不重跑。TEMP为etgm-player-explosion-full-20261115-r{1,2,3}、etgm-player-explosion1104-{current,baseline}-20261115-r{1,2}、etgm-enemy-{presence,height}1104-current-20261115-r1。所有已完成runner登记生成源/exe/DLL已清，保必要日志/spans/result。未实机/未用WINDOW/未部署发行，旧API清理拒绝保留、未重试或绕过。

PR1105已合入accfda63，#1104正文3/3（+3）、关闭及短评论回读，注明源码已合入、实机未验；父总表保持开放。正式271/发行0.284.0不变。

## #1112/#1113：链反应与持续口焰

PR1114产品56845bc9整合272b1e4c，持续口焰861a2ee4/52169c29/2f3f6c37整合c5f5ab0a/538839b1/407f9961，产品独立源审接受。Chain仅替DoChain.GetActiveEnemies，以实际hit.UnitCenter定位房间；保原最近算法、排除、概率、平方距离直接与原radius比较、穿透及SendInDirection。390普通槽Thunderstrike不直接证明正常发射；真正来源是1.5秒强蓄力Charged→InstantEffect径向模块SpecifiedProjectile，4或5发。持续口焰只在有效当前Fire/op/lease补缺VFX，lastStartOperation约束音频edge，captured锁存跨同op局部重建，flags3不重复退休；普通/无效池不每draw再Resolve/建池/记日志。595双Beam/continuous/Single池8帧10fps Loop为资源只读证据，#220独立音频不冒缺失。

冻结夹具b91f15a6：Chain真实完整Start订阅→OnHitEnemy→HandleHitEnemy→DoChain，实际Harmony与三个closest重载、原GetAbsoluteRoom；当前18/0，真8a3a41f7为13通过/5精确失败、0ERROR。仅限定原null ParentRoom发生阶段的NullReference转指定失败，其余异常不通过；SendInDirection是调用记录器，非Unity移动/碰撞。双方compiler0/3warnings、test0/1、runner0，未跑真实Gun径向生成。

Continuous执行真实footer/descriptor/visual/Tick/Start/Retire/池包装与freshness/prune/dispose，28项当前全过，真8a3a41f7为14指定失败，初版861a2ee4为10指定失败；各0ERROR、compiler0/27warnings、test0/1/1、runner0。Presentation原104项当前104/0、compiler/test/runner0、27warnings。四套编译均CS0169×10/CS0649×17，stderr空、无超时。captured位是接收边界输入，body删除由harness在实际freshness后驱动，不冒整个TickGhosts、原生动画、音频引擎或像素执行。两套夹具独立静核接受，执行日志另核。

TEMP为etgm-chain1112-{current,baseline}-20261115-r1、etgm-continuous-muzzle-1113-20261115-r1、etgm-continuous1113-presentation-20261115-r1；生成源/exe/依赖已清，保日志/spans/result。前执行器断线前已完整执行并清理，接任执行者只读复核，未重跑这些套件。最终00e8b51a含爆炸/离会主线完整503源/63资源/18引用编译0错误/103警告、compiler/runner0；TEMP/etgm-chain-continuous-full-20261115-r1仅保result，cleanup=DELETED/confirmed、residual=[]。

相邻维护f2eb7cfd整合fc1b4fda：仅补Chain空安装依赖、UnitCenter/GetAbsoluteRoom模型，三套旧断言不变；专Chain定义编译符号排除空壳，仍抽完整原生类，独立差量核接受。主执行者在fc1b4fda运行Homing10/0、Bore16/0、Spawn16/0，warnings3/4/3、errors0、compiler/test/runner均0；TEMP/etgm-chain1112-{homing,bore,spawn}-20261115-r1已清生成物。审查者另在原f2eb7cfd错误地重复执行相同三套，结果相同，TEMP/etgm-chain1112-adjacent-{homing,bore,spawn}-f2eb7cfd-20261115-r1亦已清；不把重复次数当新增覆盖，已要求停止执行。产品未变，不重复full或Chain18。未实机、未用WINDOW、未部署发行。

PR1114已合入36ddf424，#1112/#1113正文各3/3（+3）、关闭与短评论回读，源码已合入、实机未验。合并同时main加入医生PR1102及兼容306，因此原503源full只代表合前组合；已独立另跑postmerge r2绑定36ddf424，505源/63资源/18引用、0错误/103警告、compiler/runner0，TEMP/etgm-chain-continuous-full-20261115-r2仅保result，cleanup=DELETED/confirmed、residual=[]。focused方法不变未重复；发行/安装与父总表不动。

## #1115：相机范围选敌

产品1c90b0c1整合ac9ad032，true baseline00e8b51a。仅在InstantlyDamageAllProjectile.Move唯一ApplyAction调用追加this，本端client复用当前floor/弹丸room复制体，保原负radius、严格平方距离、lambda实距和原ProcessEnemy；host/offline/foreign回原私有activeEnemies。实际481 charge.25与618 strong1.5资源是已有只读来源，fixture没有加载prefab；只修选敌，不称618慢速或全玩法同步。产品独立静核接受。

fixture00498e17整合838db470，外部完整Instant类、原Projectile Owner/OwnerName/ModifiedDamage、原房间action/两种GetAbsoluteRoom只抽TEMP；真实Harmony installer→Move/ProcessEnemy→NetworkDamagePrefix→Before/TryFind/Queue进入实际32B包。HealthHaver为模型、传输仅记录，未执行完整combat installer/postfix、ACK/host接收、slow迭代/Unity/视听；DamageToBosses属性是恒3输入桩（索引桩0而原生22），只证明实际乘法和包值。

r1实际当前18/0、真基线8过/10指定失败，但独核P2确认异房目标在100半径外，不能独立证明房间排除，旧结果按此限制保留。c686259b在同一case原探针后加Fresh/shot(249,10)、同房(248,14)、异房(251,14)，两目标都在100内，只同房进入visits/sent；case18及十条精确失败名/消息保持，差量独核接受。修后r2绑定c686259b当前18/0/0、真基线8过/10指定失败/0ERROR，Roslyn.Emit成功，warnings99/92（CS1701×90/83、CS0649×7、CS0169×2），0error/hidden，test0/1、runner0、stderr空。TEMP/etgm-instant1115-{current,baseline}-20261115-r{1,2}已清生成源/exe/DLL，保日志/spans/result。补探针为fixture纠正，不当新产品修复；没有重跑旧失败或改旧结果。

相邻维护66210d0e整合270ad0e9，只给共享fixture新增Instant.Move安装空壳及调用即抛的Room action，四套断言保持，独核接受。Current Homing10/0（270ad0e9）、Bore16/0、Spawn16/0、Chain18/0（后3为仅合NPC文档的1446a4fb），warnings3/4/3/3、0error、compiler/test/runner均0。TEMP/etgm-instant1115-{homing,bore,spawn,chain}-20261115-r1已清生成物；无负控重跑。

合前full r1绑定838db470为505源；postmerge r2绑定fc7ee486，保并行Ox后为508源、compat307。两套均63资源/18引用、0error/103warnings、compiler/runner0，TEMP/etgm-instant-area-full-20261115-r{1,2}仅保result，DELETED/confirmed、residual=[]。PR1116合入fc7ee486，#1115正文3/3（+3）、关闭/短评论回读，源码已合入、实机未验。不部署发行，未用WINDOW，API清理旧拒绝保持、不绕过。

## #1124：玩家链闪电直接伤害

真基线36ddf424；产品4d794537/59b9a682整合f3149c2e/456fd336，保相机/Ox后候选compat308/plugin0.308.0/wire255。仅真实ApplyLinearDamage的敌人getter/伤害调用追加modifier，玩家调用不变；actual local projectile owner限定engaged marker读取和链电归因。原相交/cooldown/result保持，32B EnemyHit 0x08保Chain Lightning来源，0x04仍爆炸；inline/deferred用engaged准入、无额外Boss倍率，普通0保既有行为。单一byte替原bool，三调用分别0/4/8，产品与差量独核接受。

fixture6cb2c60c整合56660694：真实原生ApplyLinearDamage两分支、HandleDamageCooldown、LineIntersectsAABB/LineIntersectsLine与HasBeenEngaged属性临时抽取；实际Harmony与Combat/Queue/inline/deferred/ACK。AllEnemies由模型登记，原Awake不执行；健康副作用、调度、Unity、玩家伤害策略和传输/信封是明示模型；marker输入不冒快照到达证据，VFX/粒子/完整连线生命周期未验。原几何完全在框内false合同保持，原玩家分支另检查。

当前绑定56660694，24/0/0；真36ddf424基线运行时工具HEAD55acf02e（只多爆炸runner依赖维护，不改变该专套），11过/13指定失败/0ERROR。Roslyn.Emit成功，warnings301/265（共同CS0169×9、CS0649×74；CS1701×218/182），error/hidden0，test0/1、runner0。全部case、精确异常类型/消息及模型边界见tests/PlayerChainLightningDamageFixtureSources.md；原生方法不进Git。独立fixture与落盘结果核验接受。

55acf02e仅让旧爆炸runner按所选Combat引用抽同版链电常量，真2fe基线不读新文件、无参数替换，22/15原判据不变，独核接受。相邻仅Current：爆炸22/0、相机18/0，warnings148/99、errors0、hidden1/0，test/runner0，旧负控未重复。TEMP/etgm-chain1124-{current,baseline,explosion,instant}-20261116-r1已清生成源/exe/DLL，保日志/spans/result。

完整full r1绑定55acf02e；合入Steam1119新产品后r2绑定f34f914b。两套均509源/63资源/18引用、0错误/103警告、compiler/runner0，TEMP/etgm-chain-lightning-full-20261116-r{1,2}仅保result，DELETED/confirmed、residual=[]。49acafd9只合main文档未重跑，f34保留新Steam代码和双方状态，源码冲突为自动合并、唯一文档冲突已手工保留双方。专项及相邻受测方法未变，不重复。未实机、未用WINDOW、未部署发行，旧API清理拒绝不重试，正式271/发行0.284.0不动。

PR1125已合入5b95a13a，#1124正文3/3（+3）、关闭与短结论回读，源码已合入、实机未验。合前新增Steam产品已r2组合编译，后续只并NPC文档、未改变编译输入；本地HEAD已快进main。独立网格/材质及LifeOrb放魂另实施，父总表不关闭，不按票数计算整体完成率。

## 早期结果表

| 范围 | 当前候选 | 相同夹具的修前/变异 | 实际边界 |
|---|---|---|---|
| #990模板 | 11检查、0失败；compile/test=0 | 原56237532正常编译，11检查中7失败、test=1 | 六个产品方法原样提取；Unity sprite和数据库为桩，覆盖同帧多档/模块、池编号、动画推进、跨库强弱优先及兼容回退 |
| #667残影r1 | 30检查、0失败；compile/test=0 | 六种变异全部正常编译、test=1，分别缺消费者、错资源、漏Stop、错shader、错误余寿命、漏材质释放 | 实际消费者与创建/退休方法；手建328配置，不运行原生prefab/shader。缺消费者/错资源仅7检查且6失败；其余分别10/1/11/6失败，不宣称每组都跑满30项 |
| #667门限r2 | 更新正控35检查、0失败；compile/test=0 | 仅新增两个门限变异各5检查，分别1/2失败、test=1；旧六变异未重跑 | 25ms即使位移0.06仍等待，50ms可生成；0.049/恰好0.05不生成，0.06生成。检出误用0.01间隔或0.2位移门限 |
| #987网格 | 12场景、2076检查、0失败；compile/test=0 | 原56237532正常编译，12场景、2061检查、60失败、test=1 | 实际采集/发送/重组/退休方法，Unity/SDK桩；25/49/128项轮询、失效项、字节预算、RGBA、正负顶点/UV舍入、微小头字段变化、同编码去重；两侧原#849六场景均保留通过 |
| #988生产 | production 136/0、model 16/0；两套compile/test=0 | 原56237532两套正常编译；production136中恰好7目标失败、test=1；model16/0、test=0 | 九个完整产品文件与原有夹具；Unity、资源、准入、传输为桩，Harmony只patch CLR夹具。三目标共享预热、终态合批、失败重试、240条上限与活弹同源分包均覆盖 |

执行者与各自实现者分开；独立静态核验由另一审查者完成。#988静态确认只对ending放宽seq/time，owner/target域保留；成功流量仍按收件人累计，模型只按entry源version推进。同版本重试用例直接Flush固定version以隔离去重；正常Tick采样另有既有用例，不冒真实网络流量。

## 原生资源只读证据

现役工具`tools/inspect_weapon_projectile_resources.py --gun-ids 328 390`在实际`EtG_Data/StreamingAssets/Assets`的brave_resources_001/shared_auto_001/shared_auto_002执行成功，5条绑定。UnityPy1.25.4；只读、不执行Unity。

- 328 charge0：Charge_Shot_Projectile_Big，Projectile路径-5689271122537791208，sprite323、collection2926577187181167723；AfterImage启用，delay≈0.05、lifetime≈0.2、minTranslation≈0.05、minEmission0/maxEmission200、targetHeight=-2，RGBA≈(0.7401623,1,0.6911765,1)，OptionalImageShader空、UseTargetLayer0。
- 390 charge0/1：Mjolnir_Uncharged_Projectile、Mjolnir_Charged_Projectile，均sprite241/collection2926577187181167723，高档另有InstantProjectileEffectModifier。证明名称能区分而帧不能；不声称同帧必然有本体像素差。
- 不限gunId的同工具扫描：379把Gun、755条default/rawVolley normal/charge绑定；不包含final/alternate、运行时协同或间接派生。统计不是完整原生功能覆盖。

## 已发生失败与清理

- #990 r1缺System.Core引用，编译失败；修runner后r2才得到有效正/负控。r1不改写为通过。
- #988首次runner解析失败，未生成输出；之后r1 production136/0，但model中无效版本负控`255+1`发生编译期byte溢出。只改为unchecked保留无效版本语义；r2完整四编译及用例通过，r1失败保留。
- #987 r1用例结果有效，但整体runner退出受清理`OUTPUT_HAS_LIVE_CONSUMER`阻断。规则仅排除自身PID、还会匹配包含输出参数的外层pwsh命令行，执行方式存在这一误匹配条件。事后只读观察无匹配活进程；原执行未记录具体阻断PID，不能事后断言具体PID。拒绝目录没有重删或换工具绕过，源码/exe/原始日志保留，cleanup仍BLOCKED。
- #990 r2、#988 r2及#667 r2的生成源/fixture副本/DLL/exe已由现役runner清理，保留轻量日志/结果。#667 r1当前仅轻量日志/结果，旧result无清理审计字段，不倒填此前进程/所有权检查。
- 原始证据位于本机TEMP的`etgm-shot990-{current,base}-20261115-r2`、`etgm-shot667-current-20261115-r1`、`etgm-mesh987-current-20261115-r1`、`etgm-shot988-current-20261115-r{1,2}`；保留首轮失败。资源JSON及UnityPy临时依赖用于后续未完成审计。未清理历史local、其他会话工作树、正式插件、资源、存档或.codegraph。

## 完整融合与追加回归

独立执行者对融合`d71ac469`运行安装目录现役`tools/build_review_candidate.ps1 -SourceDirectory <本工作树/src>`：488份源码、63资源、18引用，compiler=0、错误0、警告102。真实游戏程序集仅作编译引用；输出`etgm-weapons-full-20261115-r1`的编译进程已退出，工具清理私有DLL与scratch，保留result.json。未单独跑PlanOnly，完整编译已执行该入口的AST规则/输入检查。

同一融合的delay-step回归r1因旧fixture缺`ChallengeFriendlyFireVisualEnded`边界桩编译失败，未运行测试；只补空桩保持既有断言后r2编译/测试均0，28检查0失败，生成源/exe已清理。#667门限追加结果见表；追加仅修改测试，不改变已编译产品。独立源码核验分别确认#667消费者、#987调度/编码、#988owner合批与逐版本记账、#990强弱匹配，无产品阻断。不能用focused CLR代完整插件编译，不能用离线检查代R1/R2实机。

PR #998已合入`d1e08473`。最终合并还包含并行NPC的五个产品文件，因此独立执行者另跑完整编译r2覆盖该最终组合：488源码/63资源/18引用、compiler=0、错误0、警告102，cleanup=DELETED；`etgm-weapons-full-20261115-r2`仅保留result.json。此追加有新源码变化依据，不重复旧原生窗口。四票正文进度/勾选和≤300字结论评论已回读核对；#667保两项原生未勾，#987保清理BLOCKED；关票不等实机通过，不关父总表。

## 第二批：#1000目录发布与位置ID

修前`a638272f`，产品候选`4c1a2ad7`。World唯一产品改动：新资源按原Compare有序插入并发布；已有项无额外发布，容量仍4096；Publish清除定向游标，保工作等待年龄。消息布局、指纹语义、客户端排序与终态旧指纹拒绝保持原合同。

独立命令执行：`tests/test_projectile_catalog_flow.ps1`，r1当前8/0、原8/6；独立审查补17→18目录增长/定向part0恢复场景后，r2当前9/0、原9/7，四次编译均0、原test1为实际目标失败。原案例未修改为通过；r2是追加真实场景后的新结果。输出`etgm-catalog1000-{current,base}-20261115-r{1,2}`保compile.log/test.log/result.json，生成源/exe已清。

覆盖实际BuildEnemyDefinition、HandleEnemyRequest、CatalogIdFor、Publish/ServiceCatalogBroadcast、BuildCatalogChunk、HandleTemplateCatalogRequest/Chunk、HandleEnemyTerminalDefinition及ResolveEnemyTemplate。原样提取产品成员及完整Descriptor/Wire源码；native对象、数据库、预算/传输是桩。用例验证逆序发现、首次终态入目录、插入更早资源、重复资源不发布、33项三片乱序/重复、旧fp拒绝后新答复、广播延期、目录增长重启、满表保旧ID。没有把纯Fingerprint/Sort测试当集成。

独立源码核验确认排序前提仅空表/有序插入/客户端排序/换层clear，两个真实新增调用入口完整；定向流切版本时游标归零保留公平等待年龄。限制：removal为桩，目录补发/再次owner请求由夹具调度，未跑完整dispatcher、传输封装、真实pending重试时序；不称真实网络恢复通过。

独立完整编译`etgm-catalog1000-full-20261115-r1`绑定`4c1a2ad7`：488源、0错误、102警告、compiler0；仅保result，私有候选/scratch已清。之后并入并行NPC仅文档，无新增产品差异。票面曾误记3/3而完整编译尚未执行，已立即更正2/3并保原错误评论；full完成后已勾第三项并经PR1008合关。后续回读发现正文仍混有旧PR998、0/3及第三项未勾残留，现已统一为当前3/3（本次+0），不重跑旧验证、不删除错误评论。未实机/部署/发行，未用WINDOW。

## 第二批：#1007爆炸几何

实现基线`a638272f`；`73dde0f2`在主树整合为`44430439`，随后保留并行结算PR1010，focused输入`8185be32`。实际Explode观察收集Contact或UnitCenter与原sourceNormal，单条终态44B末16B独立传递爆炸几何；碰撞事实仍独立保存。live/prepared在退休前使用同一位置/法线播放VFX、旋转及两种debris重载。仅12B复用PerfArms B scratch，28/44B按实际长度分配；wire255、源码compat285/plugin0.285.0，发行仍284。

执行前独立静态发现并修正两个夹具阻断：抽取presentation字段与fixture重复声明、误把有碰撞位的合法包当无碰撞占位反例；另将suppressed-wall用例两端真实设置SuppressHitEffects。以上均为静态发现，不能说成已运行失败。修正后独核确认可执行。

独立执行`tests/test_explosion_terminal_geometry_temp.ps1`，输出`etgm-explosion1007-current-20261115-r1`：候选17场景/155检查/0失败/0异常，编译/测试退出0；同夹具修前17场景/143检查/52失败/0异常，编译0、测试1，11项指定行为负控全部命中。双侧各33条切片未赋值/未使用警告，无错误或超时。runner退出0，已清生成切片/exe/重复源，保留原始compile/test日志与result。

覆盖body/object/wall/air、首次弹跳后命中、斜墙法线改写、禁HitEffects、prepared/pending/unknown/重复终态、12/28/44与同长度batch、finite边界、默认/空effect/不旋转、声/scorch、doExplosion=false及arm B。产品观察、编码、准入、解码、回放和退休为真实切片；Unity/资源/音频/传输/池是桩，未执行真实Harmony钩子或像素效果。未用WINDOW，完整组合编译见下。

## 第二批：#1005原生先退休与组合编译

产品仅在live remote原生OnDestruction删身份前Stop/Restore；Stop增加nativeDestruction参数，避免Arc原生已清落点标记后再提前执行OnDespawned/Cleanup。其他正常网络退休保原Arc路径，host/local没有新增入口；不扩大为所有销毁入口或visualOnly全部字段原值恢复。

旧`etgm-retire1005-current-r1`因fixture错误Dictionary<Projectile,uint>.Remove(uint)编译失败，未运行测试，无有效负控；保留原失败。替换fixture后独核确认同实例注册、原禁用组件、第二次登记后的晚到旧ID、Arc原生顺序及负控归因。组合抽取曾静态发现NetworkProjectile新增terminalExplosion却漏提取同级类型；仅runner按所选源码存在性补类型，未运行该不完整版本、未改产品或增加case。

独立执行r2候选输入`bdbfbc30`，10场景/0失败/0异常；同夹具`a638272f`编译成功、10场景中5个指定断言失败、0异常。失败分别为回池前未恢复、表现表泄漏、重借未追踪动画器、原生下一消费者继承disabled动画器、Arc原生路径未恢复组件；正常network退休、host/local、无订阅池前缀、Arc网络退休五个对照通过。两侧compiler0，test分别0/1，runner认可预期语义失败。执行者另对`11004883`完成一次ExtraArcCleanup：10场景仅Arc原生额外OnDespawned断言失败，9个对照过、0异常，compiler0/test1；未跑另三种变异。三组各80条夹具警告、runner退出0。输出`etgm-retire1005-{current,base,extraarc}-20261115-r2`已清生成源/exe，保留compile/test/spans/result。此处依据执行者最终报告补记已发生的Arc负控，纠正此前误写“四种均未执行”。

实际提取创建/订阅/销毁/重用/移除方法以及完整Pooling/Presentation源；Unity对象、clone、Arc标记、池广播、动画器、时钟、反射与本地弹钩子为模型。NetworkProjectileReused由夹具显式调用，Harmony安装/原生副作用/网络/像素未验。独立静态与命令执行分立，未用WINDOW。

独立完整组合build r1绑定`4af56f5e`，随后正常并入并行PR1012/1014/1016带来的Lifecycle/Menu/PastScene三个产品变更，故新增r2绑定`11004883`；两次均488源/63资源/18引用，compiler0、0错误、102警告，cleanup=DELETED。`etgm-retire-explosion-full-20261115-r{1,2}`仅保result。并行变更不触两票产品切片，focused未重复。无实机/部署/发行，正式271和原#987清理BLOCKED保留。

PR1019创建后，main新合并NPC PR1017，正常保留其五个产品文件（含新增NpcModeServices），仅文档冲突已合并双方状态。独立full r3绑定`9f97363e`，489源/63资源/18引用，compiler0、0错误、102警告、diagnostics空，cleanup=DELETED；`etgm-retire-explosion-full-20261115-r3`仅保result，focused未重跑。PR1019已合入`2459948c`；#1005/#1007正文各3/3（+3），≤300字结论与关闭均完成，明确源码已合入、实机未验。未关父总表，#1015和全量审计继续。

## #1022空火箭快照

基线`3cbc4c45`，产品`b2bc9f34`仅TickRocketSync四个Count条件，空表不构造快照。独核确认rocketSendTimer仍每帧递减、主机到期即重置50ms；非空快照、循环内删除、模板重试、完成记录→落地→ACK顺序未动。主机本帧新排入的终态仍处理，两个空终态return不影响调用方后续工作。不报实机分配采样、GC暂停或FPS收益。

独立执行既有`test_rocket_landing_spawn.ps1 -Variant Candidate -PrepareOnly`：静态8/0；随后.NET4编译其真实产品提取源码并执行既有RocketLandingSpawnTests，CLR19/0、compiler/test均0、8条夹具警告。两者不合计为27项产品测试。无新镜像测试，不跑旧基线/变异；此次回归因实际Tick改动而执行。Unity Instantiate/Exploder/VFX、模板、传输及场景准入为桩，不是原生执行。

完整full r1绑定`b2bc9f34`；随后保留并行SellDelivery产品改动，r2绑定`38c63baa`。两次489源/63资源/18引用、0错误/102警告、compiler0、cleanup=DELETED，仅留result。focused输出`etgm-rocket1022-current-20261115-r1`在核TEMP绝对路径/祖先无重解析/所有权/无活跃消费者后，清PreparedSource.cs/exe，保原始prepare/compile/execution日志及两份result；full目录`etgm-rocket1022-full-20261115-r{1,2}`。未实机/部署/发行、未用WINDOW。

PR1024合入`5a53875f`时又保留并行Tinker的NpcResponses两行产品变更，因此独立postmerge full r3另核该组合：489源、0错误/102警告、compiler0、cleanup=DELETED，仅保`etgm-rocket1022-full-20261115-r3/result.json`；focused未重跑。#1022正文2/2（+2）、结论评论及关闭已完成，明确源码已合入、实机未验；父总表和#1015继续。

已清本轮#1000纠正文及#1005/#1007/PR1019完成后的临时API JSON输入。保留#1015当前输入、资源只读JSON和UnityPy依赖用于后续审计；旧#987拒绝目录及历史local未触碰。

## #1015规范枪弹目录

实现基线`4af56f5e`，隔离提交`14aff7a9`在现主线整合为`a32dc15a`。DB原枪的main→alternate→每个main/alternate模块的finalVolley按原顺序寻址，保空槽和重复引用；finalProjectile追加到普通变体尾。0x30两个生产入口、玩家0x77描述/解析、0x79共享解析及直线模型模块判断同义；bank0/Beholster override3保持优先，beam限制仍在通道入口。源码compat286/plugin0.286.0、wire255/各record长度不变。

独立源审确认无sprite的敌枪名称匹配、原普通索引、charge优先、#990强度与跨库回退保持。明确分配边界：0x30新Describe会先构造临时NetworkProjectile，再注册新state；原Volley路径多一次描述对象，无Volley同时省原临时List及数组，不声称此次全程更省分配。这是已知非阻断代价，未测FPS。

新`test_player_shot_variant_catalog.ps1`实际提取player/enemy/Beholster捕获、注册、两resolver、资源键/缓存插入命中、网格捕获解析、模型模块及弹壳选择；候选93/0，真实基线4af同夹具93中45失败（44行为断言及1个compat286版本差异），双侧编译成功、各4警告、test0/1，包含14项指定行为反例。覆盖395切换拖尾、464两个beam网格、184末发保持原枪弹壳、91末发、6别名、ordinary/charge、默认缓存预热后alternate、双向tuple/cache、空槽和重复引用。反向预热是夹具显式用玩家描述调用真实RememberBulletTemplate，不冒生产0x77接收会写缓存。

既有当前回归：模板11/0、delay28/0、production136/0、model16/0，compiler/test均0；production/model按现无hash temp执行步骤只跑current完整9产品文件，未调用旧hash runner或旧负控。Harmony仅patch CLR夹具。Unity/资源/物理采样/生命周期/传输/birth groups/协程调度仍为桩，未实机/像素。完整build `a32dc15a`为489源/63资源/18引用、0错误/102警告、compiler0，cleanup=DELETED。

TEMP结果`etgm-variants1015-focused/templates/delay/production-20261115-r1`（各独立目录）保原始compile/test/result；生成切片、完整源副本、fixture副本、DLL/exe已清。full目录`etgm-variants1015-full-20261115-r1`仅保result。新fixture与旧依赖修正后首次执行即上述结果；未用WINDOW，不新记原生通过。旧Beholster runner保历史父目录游戏引用/hash清单限制，本轮不运行其旧变异或身份清单。

PR1031已合入`2b5f29f4`，#1015正文3/3（+3）与三项勾选一致，结论评论及关闭已回读确认。源码已合入、实机未验；父总表保持开放，#1028/#1029/#1030及其余全量审计继续，发行284/正式安装271不动。

## #1028/#1029/#1030：枪口租约、分类与追踪候选

三票实现/修前基线`a1bf5cd9`，隔离源提交分别`42413675/a7f32b73/c02b6803`，主树组合`d7a0d6c9`。独立源码核验分别由非实现者完成，focused输入`818f4e24`（仅并入Turbo产品变化）。

- #1028：实际提取安装、捕获、租约/退休方法，以真实Harmony patch CLR SpawnManager/PrefabPool模型，不直接调用产品hook。当前12场景0失败0异常；真基线12中精确8项指定断言失败、4对照通过、0异常，双侧compiler0/test0或1。覆盖上层/显式pool/直接底层/FIFO回池、跨槽/同槽重借、无scope原生借用、非池销毁与正常退休/容量。底层prefix与上层重复观察为一次归属解除，单租约列表删除，无每帧/全租约扫描；原生广播/激活/killer仍为模型。
- #1029：实际Drain、发布语句、Replay/选pool按count消费，当前73/0、真基线73中23断言失败，双侧compiler0/test0或1；包含五个指定反例，不把23条断言当23个独立缺陷。同类fire分批、保预算/旧枪丢弃/reload元数据/scene位；reload不改op，用已接纳pose序号区分批次。真实发布顺序防RemoteGunVisual结构写回覆盖序号。child消费者明确为桩，Planet597同reload相同批次只确认条件性判重；实际资源及原Gun装填门已核，正常在线完整触发尚缺证，不据此宣称全fire消费者一致或普通597已坏。
- #1030：实际产品query/transpiler和完整原Homing源码（仅TEMP复制），真实Harmony安装于CLR模型，当前10/0/0；NoHook仅跳安装，10中精确3指定行为失败，另7过、0异常，双侧compiler0/test0或1。核IL栈/标签、protected m_projectile/AssignProjectile、房间/楼层、原筛选/Helix/OverrideMotionModule、列表复用及host/nonlocal原查询。Unity数学/真值/对象/room为桩，未执行游戏程序集或实机轨迹；查询仍扫描enemyStates，不宣称无扫描成本。

各TEMP `etgm-vfxlease1028-current-20261115-r1`、`etgm-vfxbatch1029-current-20261115-r1`、`etgm-homing1030-{current,nohook}-20261115-r1`已清登记的生成源码/原生源码临时副本/DLL/exe，保compile/test/spans或result。无非预期执行失败；未用WINDOW。完整组合r1(d7a0d6c9)、保Turbo后的r2(818f4e24)均490源/0错误/102警告。main又合入Ark的多处产品/兼容287变化后，r3绑定`4ad8865d`，490源/63资源/18引用、compiler0、0错误/102警告、cleanup=DELETED；三套已测输入未变，focused不重复。`etgm-gun-vfx-homing-full-20261115-r{1,2,3}`仅保result。PR1033已合入`ae412261`，三功能票正文各3/3（+3）、结论评论与关闭已回读，注明源码已合入、实机未验。父总表开放，未部署/发行。

PR1033已完成的API临时JSON已核TEMP绝对路径、祖先无重解析点、同所有者及无活跃消费者后删除；上述原始验证结果、当前资源审计输入和隔离工作树保留，#987旧清理拒绝未重试。

## #1036：退休铲子孔洞协程

实现`1c9fe60b`，主树组合`b0113da3`；基线`ae412261`。唯一产品变更是DigRoutine循环观察entry.holder。实际550资源无自然回池killer；本票只修切枪/容量退休后的多余轮询，不新增池归属系统。

实现、独核、命令执行由不同工作者完成。`test_shovel_dig_retirement_temp.ps1`抽取实际完整IEnumerator、身份门、entry跟踪/容量/退休、枪视觉销毁链，MoveNext驱动编译后的真实迭代器。当前7场景0失败0异常；真基线7中精确switch-retirement与capacity-retirement两项“仍yield”失败，其余5项通过，双侧compiler0/test0或1、各22警告，runner0。正常存续、销毁、六种身份失效、延迟期失效及切枪不取消已排定生成保持。

Unity销毁假null、池仅停用、时钟、锚点与无关表现为模型。fixture回池计数只证明成功回池次数；重复Despawn桩先抛且产品会吞，不独立证明“没有重复调用”。独核通过实际控制流确认holder已空时尾部不再调用Despawn。未执行游戏程序集、Unity或实机，无GC/FPS收益测量。

`TEMP/etgm-shovel1036-current-20261115-r1`已清生成源/exe，保原始日志/spans/result。`TEMP/etgm-shovel1036-full-20261115-r1`绑定组合b0113da3，490源/63资源/18引用、compiler0、0错误/102警告，cleanup=DELETED、residual为空、无retained，仅保result。无超时或非预期失败；未用WINDOW。PR1039已合入`7727cfbf`，正文限定2/2（+2）、结论评论与关闭回读确认；源码已合入、实机未验。

## #1038/#1041/#1042：真实释放、场景去重与预算复用

三位实施者分别提交LifeOrb `c5ba9e89/8c9799af`、scene `66252f15`、budget `c333b2f5`；独立交叉源审与另一工作者执行。组合先保NPC `e1e97d57`，再正常合并捷径 `a37bb35c`，兼容顺延290。产品冻结`8d0f7fdb`；仅测试依赖修正后最终验证`de7cada4`。PR1044已合入`a472fd9d`，三票正文限定3/3（+3）、2/2（+2）、2/2（+2）及结论评论/关闭回读确认，注明源码已合入、实机未验；父总表保持开放。不把单一产品修复或本批离线数当全量完成率。

- LifeOrb：真实外部完整LifeOrbGunModifier源码只临时复制TEMP，以实际安装语句做Harmony CLR hook；抽实际ClearSoul observer、队列/Drain、operation、footer写读语句、pose gate/reset和消费者。当前10场景0失败0异常；OldRelease替换7f304cc9的旧clear/state/replay成员，10中精确8指定失败、2对照过、0异常。双侧compile0/test0或1，warnings10/12，runner0。此负控是旧释放路径变异，不是完整基线，八项失败不代八个独立机制证明。按键/Gun.Reload、level-store、信封/marker、Unity/room/VFX为桩，非完整真实接收、原生资源生成或伤害验收。Peer水位保visual重建、仅namespace清；595排Shovel、未见旧level仍释放、释放后新level保留。pulse丢包/绘制前覆盖/切枪容量丢弃、既有level归属及房间伤害仍未修。
- Scene：真实Spawn/Dig入口、helper与scene dispatcher并入batch。首轮f52ebad0当前28/0、真9bc基线28中精确5失败；默认Batch73/0、真a1bf基线23断言失败。1038确改Drain/fixture依赖后，最终8d0f7fdb的r2重新得到相同结果，双侧compile0/test0或1，warnings各21、runner0。计数仅协程调度，资源/锚点/租约查找/协程为模型；同seq修订使用人为payload marker。真实PosePayloadHash不含footer，单改scene位/op/phase不被接纳；已接纳修订的分派结论不能扩大为实际footer解码验收。普通196 reloadTime0反驳保留。
- Budget：12完整产品文件、7实际World/发送方法，current71/0；真9bc基线71中精确3个容器复用/清空目标失败，其余68过，双侧compile0/test0或1、runner0。另各7项AST wiring单列。现役runner已移除旧文件SHA/prune依赖；编译/warn:0抑制警告，不称零warning。嵌套8预算、异常busy/grant复位与下帧新预算保持，Clear释放键/值但保容器；每peer预算及重入快照仍分配，不称Tick零分配或FPS改善。

首次失败原样保留：`TEMP/etgm-lifeorb1038-current-20261115-r1`缺System.dll，Queue类型编译1、test未跑，不算负控；`TEMP/etgm-reflection1042-current-20261115-r1`编译0、71中唯一malformed-header失败，基线未跑，因为旧fixture把版本字节置255而当前合法值已255。a3d0af46补显式System/System.Core和两处受Session reset影响的Peer模型字段；21282830仅令坏版本字节异或1，保产品拒绝判据，另记sourceHead。独核接受这两修正，r2使用新目录，不改r1结果。

最终TEMP目录：`etgm-lifeorb1038-{current,oldrelease}-20261115-r2`、`etgm-reflection1042-current-20261115-r2`、`etgm-reload1041-{batch,dedupe}-20261115-r{1,2}`均清登记的生成源码/exe/依赖，保原始compile/test/spans或wiring/result。上述失败目录也已清可再生成物，原日志/result保留。`etgm-weapon-events-full-20261115-r1`绑定de7cada4，492源/63资源/18引用、compiler0、0错误/102警告，ok=true、diagnostics为空、cleanup=DELETED、residual为空、retained=null，仅保result。未用WINDOW、无N/T，未实机/部署/发行。#987旧清理拒绝与历史验收不动。

## #1048/#1050/#1051：反射等待、双持操作与本地活弹接纳

三票修前基线均为`cc9011c7`，共同PR1053已合入`027dd549`。实现、独立源审、命令执行分立；三票正文各3/3（+3）、结论评论与关闭回读确认，注明源码已合入、实机未验。最终组合`b75d9f33`正常保留NPC Truth/任务枪/工具变更，源码compat291/plugin0.291.0、wire255；本批产品本身不扩wire长度或要求新兼容版本。父总表、全量目标及旧缺证保持。

- #1048产品`880aa465`：只在当前AwaitingApplication、endpoint已让出模拟、实际holder匹配有效peer/route时保留disabled world弹，原0x30续发最后有效采样并把网络速度置零、跳ReadHostProjectile。null/inactive/缺body/普通disabled/死亡/离线/namespace退休保持。另`5ea57e03`在真实晚Applied入口拒绝已退休null projectile，避免Dictionary null键异常。冻结不是授权瞬间精确位置，原stopped/刚体快照不被改写；Applied原水位拦晚freeze，含uint回绕。
- #1050产品`9ac3ca57`：两手各自operation counter，UpdateOperation显式ref，两个既有footer分别写；主手fire drain/scene不推进副手。资源35/22冷却0.1/0.3秒、协同后各9弹，可主手先空后装填、副手再开火。副手AdjustedReloadTime继承主手，两者用0.7秒；35六枚shell第2帧/12fps，20Hz模型中0.20秒首批完成、0.35副手开火、0.55不得再出六枚。两reload效果池为空，不声称重复非空VFX；charge条件性分支不纳本次。
- #1051产品`2994f575`：成功业务Hello落实binding后记录完整接纳tuple，仅后续有效本地活样本补独立target；同槽替换不堆积，同tuple不重置。模型None允许新target birth，成功记流量后返回，不改共享锚点/lastSent/warmup；WouldBlock保留重试。Flush缓存、ended、非法样本和relay旧entry不补目标。旧接纳tuple保留但现peer/绑定fence校验仍成立，没有新增namespace状态或TerminalReplay位。

独立执行结果：

| 范围 / 输入 | 当前 | 真修前或明确变异 | 编译 / 警告 |
|---|---|---|---|
| #1048 r2 / `929e01e7` | 8场景/0失败/0ERROR | cc9011c7：8中4指定失败、4对照过、0ERROR | 双侧0 / 各89 |
| #1050 / `968f0650` | 25/0/0 | cc9011c7：25中9指定失败、16对照过、0ERROR | 双侧0 / 各8 |
| 受改Batch / `968f0650` | 73/0 | a1bf5cd9：73中23断言失败 | 双侧0 / 各21 |
| 受改ReloadSceneDedupe / `968f0650` | 28/0 | 9bcf6f20：28中5指定失败 | 双侧0 / 各21 |
| 受改LifeOrb / `968f0650` | 10/0/0 | OldRelease成员变异：10中8指定失败、2对照过 | 双侧0 / 10与12 |
| Presentation r3 / `f0930331` | 104/0 | 本轮未再跑旧变异 | 0 / 26 |
| #1051 production / `fb95cec5` | 159/0 | cc9011c7：159中6指定失败、153通过 | 双侧0 / 各19 |
| #1051 model / `fb95cec5` | 16/0 | cc9011c7：16/0 | 双侧0 / 各16 |

所有上述runner退出0；当前test0、预期失败对照test1，#1051基线model test0。#1048四条精确负控分别是request-tick-applied-resume的`awaiting reflection retired at world tick`、freeze-keeps-replica-past-ttl的`awaiting reflection retired before freeze renewal`、applied-watermark-wrap的`awaiting reflection retired before wrapped watermark`、retired-late-applied的`retired Applied used null projectile dictionary key`。最后一项只在真实handler处认可ArgumentNullException且ParamName=key，其他异常为ERROR。89警告分别CS0169×15、CS0414×1、CS0649×73。

#1051原136生产和16模型项保留，新增23项；六项基线均InvalidOperationException，late-join/reconnect/steam为`Accepted recipient missed the live shot birth.`，independent为`Live entries did not receive independent target receipts.`，两个model-none为`No independent accepted-recipient target.`。`6065a715`在执行后收紧runner固定159/16与完整失败行；executor和reviewer只读核r1原stdout、汇总、退出码均满足，没有重跑产品或宣称新runner已执行。默认#988模式未改。

真实路径与模型边界：#1048抽15whole＋6文件成员，执行Request/Suspend/world Tick/0x30 codec/TTL/Applied/resume/sequence；client endpoint Execute的postState由delegate构造，不证明原生ReflectBullet/caller tail/Owner/mask或HeroSword入口。#1050完整footer writer/reader、原operation和装填协程，观察实际shell出口；原生输入/Gun.Attack/Reload、Unity/资源/动画/pose外层是模型。#1051实际Hello/Drop/Bind/Release/Assignment及完整生产、编码、接收、Flush；内容指纹、Steam名册/物理transport、Unity及无关清理为桩，不是外层dispatcher或真实Steam入网。负控、静态、完整编译不冒实机或像素验收。

历史失败不改写：反射`TEMP/etgm-reflection-pause1048-current-20261115-r1`编译1，旧ReflectionNativeTestEntry引用未抽取入口，test/baseline未跑；PowerShell `$name`误覆写`$Name`导致编译日志名ETGM_REPLICA_VISUAL_ONLY.stdout.log。`d60ea41e`仅排除旧入口和改环境循环变量后另跑r2。Presentation r1缺pastSceneViewFlags/PastSceneWire/RestoreRemoteGhostFormMaterial，11条CS0103，test未跑；328a补完整三协议文件、flags=None与材质恢复边界桩。r2编译0、104中1旧downed灰tint断言失败；已合#481历史4099e10b让顶点白色、shader负责幽灵色。8a8仅纠正case名/Color.white预期，保可见/隐藏/outline/计数检查，r3另记104/0；不证明ghost shader或Past材质恢复。

TEMP保留：`etgm-reflection-pause1048-current-20261115-r{1,2}`、`etgm-dual1050-{current,batch,dedupe,lifeorb-current,lifeorb-oldrelease}-20261115-r1`、`etgm-dual1050-presentation-20261115-r{1,2,3}`、`etgm-admission1051-current-20261115-r1`的原日志/spans/result。各runner核绝对路径、祖先重解析、owner及活跃消费者后已清本次源码/exe/依赖副本；资源审计输入和隔离worktree仍供后续审计，历史#987拒绝不重试。

完整build r1绑定`929e01e7`，493源/63资源/18引用、0错误/102警告；因main增加真实NPC产品，r2绑定`b75d9f33`重做最终组合，494源/63资源/18引用、compiler/runner0、0错误/102警告、ok=true、diagnostics=[]。`TEMP/etgm-reflection-dual-rejoin-full-20261115-r{1,2}`的cleanup=DELETED、confirmed=true、residual=[]、retained=null，仅保result。受测focused源码未变，不重复。未实机、未部署/发行；未用WINDOW、无N/T采样。

PR1053完成后的API输入清理另记BLOCKED：18个明确TEMP直属JSON（本批三张Issue创建/关联/验收/结论，PR草稿/最终/合并及关闭输入）均核普通文件、同owner、祖先无reparse、无活跃消费者，但自动审批审查在执行前拒绝逐文件Remove-Item，仅返回“blocked by policy”。全部保留，无删除，不换方式重试；测试原日志/资源审计输入/工作树及local未触碰。这不是前述runner生成物清理失败。

## #1077/#1078：恢复期额度与蓄力枪口池

下一批PR1092另记：#1089产品350ff173、#1090产品960cc664，主树a04a8009/3b221266；独立具体产品源审接受。#1090已3/3（+3，仅限定离线），#1089仍0/3（+0）。完整build r1绑定`af02058f`、compat302：501源/63资源/18引用，compiler/runner0、0错误/102警告、ok=true、diagnostics=[]、failure=null；cleanup=DELETED、confirmed=true、residual=[]、retained=null。保`TEMP/etgm-mesh-spawn-full-20261115-r1/result.json`。保并行个人菜单3行后r2绑定`f183c75e`（src同d0c8896d），同为501/63/18、0错误/102警告、compiler/runner0、ok=true；清理同r1，保`TEMP/etgm-mesh-spawn-full-20261115-r2/result.json`。不部署/原生，不以编译替代行为。

#1090 fixture1ada8c75整合`f62ddbe5`：Spawn实际16/0，真2fe41037基线精确6指定失败/10过、零ERROR；一项安装结构与五项行为差异，不作六个独立机制。两侧compiler0/CS0649×3、test0/1、runner0。完整实际原生Update/SpawnProjectile/Room随机查询临时抽取，真实Harmony接线、原Spawn写Owner/Shooter，Unity/资源/随机模型边界不代实际分布或像素。随后共享installer/transpiler新输入在`f183c75e`执行Homing10/0（3warnings）/Bore16/0（4warnings），compiler/test/runner0，未重跑旧NoHook或Bore基线。产品/夹具独核接受。四套TEMP为`etgm-spawn1090-{current,baseline,homing,bore}-20261115-r1`，生成源/exe/依赖均清，保日志/result及适用spans。

#1089 fixture6854d402整合f183c75e，提取器冲突保留原Recovery与新MeshOwner各自分支。r1/r2/r3首次提取null调用，均未编译/执行22项；r1无stack，r2定位Select-Members87，r3显式spans仍在元数据构造行失败，排除List为空猜测。独立只读节点诊断确认PS读取node.SyntaxTree为空、GetLocation有效；f860整合0ee2改取行。r4通过candidate AST7/7后CS0102：大小写不敏感选择把PlayerVitals类型和playerVitals字段一起抽入；486整合4b4改-ccontains根治，原失败保留不作负控。共享HitHistory排除、旧mesh及五份非mesh退休依赖已适配并独核；原生反射消费者仅源码维护，退役RuntimeSmoke不恢复。r1/r2/r4生成物已清；r3活跃消费者清理BLOCKED保留，随后只读确认仅四Git日志/result，无生成物和活跃消费者，未重试删除。目录为`TEMP/etgm-mesh1089-current-baseline-20261115-r{1,2,3,4}`。

#1089 r5绑定`4b4e48f9`：候选22/0、真2fe41037精确12条MeshOwnerAssertionFailure/10过，零ERROR；AST接线每侧7/7单列。compile0、各49warnings（CS0414×5、CS0649×44）、test0/1、runner0，无超时、stderr空。实际Hello/Leave/Bind、mesh生产/重组/中继/owner退休、Envelope与ACK104 capture/publication执行；dispatcher/名册分发、完整恢复原生副作用、Unity/资源/transport为桩，保真实边界。r5登记生成源/exe已清，保日志/spans/result。

旧mesh新组合输入`354f5584`在`TEMP/etgm-mesh1089-lease-20261115-r1`实际current2076/0、真562基线2001过/60失败（实际2061条判定，不冒2076同分母），原BEAM849六组全过，22条指定目标失败均在60中。compiler0/警告11与7（均CS0649）、test0/1、runner0，零ERROR/超时，stderr空，清理成功。非mesh完整Lease新入口CandidateOnly在`8fcd3a41`只跑当前production136/0＋model16/0，compiler/test/runner0，warnings11/16，零ERROR/hidden/超时、stderr空，baselineRevision/Commit=null；未重复旧负控/Relay/Recovery/full。`TEMP/etgm-mesh1089-shotreg-20261115-r1`源码/fixture/库/exe已清，保日志/result；空mesh边界不代mesh行为验收。

保并行Manuel及Reconnect变更后最终full r3绑定`7fe8f5f6`、compat303/plugin0.303.0：501源/63资源/18引用，compiler/runner0、0错误/102警告、ok=true、diagnostics=[]；cleanup=DELETED、confirmed=true、residual=[]、retained=null。保`TEMP/etgm-mesh-spawn-full-20261115-r3/result.json`；后续仅夹具/文档变化。

合前main新增取消加入/恢复保护顺序，正常保留后最终full r4绑定`f0a9b3e2`：501源/63资源/18引用、compiler/runner0、0错误/102警告、ok=true、diagnostics=[]、failure=null；cleanup=DELETED、confirmed=true、residual=[]、retained=null，保`TEMP/etgm-mesh-spawn-full-20261115-r4/result.json`。修改位于未被本票提取的恢复原生应用方法及菜单/重启入口，focused实际输入保持，不重复运行。

PR1092已合入`94648ae8`，#1089/#1090正文各3/3（+3）、≤300字结论及关闭均回读，源码已合入、实机未验；父总表仍开放。测试生成物已清，r3原清理BLOCKED不改写；本批API输入保留，不重试此前保护拒绝。后续爆炸PR1105在独立集成树，未部署发行。

基线`3333de2a`，产品`6dc005e8`与`921b35ca/1c76cccf`，主树分别be10caac、26c6c2bd/8b2dd8c1，修复PR1080。独立产品/夹具静核接受；初版枪口地址误进入PosePayloadHash，后续恢复从RoomFootprintWire.Offset起，排除完整footer；旧发现保留，不新增同seq脚注接纳。规范地址4B使footer42B、pose91B、footprint74、副手56及descriptor58B保持。保并行NPC/传送后最终compat301/plugin0.301.0、wire255，两票各3/3（+3），仅限定源码/离线。

完整build r1绑定`0538c9e9`：499源/63资源/18引用，compiler/runner均0、0错误/102警告，ok=true、diagnostics=[]、failure=null。`TEMP/etgm-recovery-muzzle-full-20261115-r1/result.json`保留，cleanup=DELETED、confirmed=true、residual=[]、retained=null。随后主线加入回前厅恢复退休#1072，正常合并后另做r2；本r1只证明原组合。

#1077 Recovery夹具2aace103整合`84cdda45`独立执行：候选21/0/0，真3333de2a基线21中16精确指定FAIL、5通过、0ERROR；完整case名、InvalidOperationException及消息由runner与executor核原日志。两侧compile0、各31警告（CS0169×1、CS0414×4、CS0649×26），test0/1，runner0，无超时、stderr空。真实Hello/Drop/Bind/主机握手、完整生产与收发执行；transport门及同tuple置恢复为显式模型边界，物理网络/Unity非实测。1536枚正常Capture/End/扫描验证容量，原已birth End、普通WouldBlock、断线重绑等对照保持。

独核发现r1有两段原票证据未闭合：容量耗量后只核再次Capture，未核健康recipient实际birth；同tuple恢复case零速度走Full，未覆盖票面模型None。旧21/0结果保留，随后仅补这两段，不单据r1勾整票。原Relay/Admission/Model历史套件未重跑。`TEMP/etgm-shotrecovery1077-current-20261115-r1`生成源码/fixture/库/exe已清，保compile/test stdout/stderr、提取行号及result。未实机/未用WINDOW/未部署发行；此前API输入清理BLOCKED不绕过。

补强b75c9d42整合68095daf，经独核接受并在`888d6835`执行RecoveryDelta：仅两项候选2/0、真基线2条原指定失败；其余19项执行前过滤，未重跑或重复计数。容量后真实Hello健康peer并核新birth实际包；正常预热、WouldBlock、恢复退休/真实握手后新采样明确None，同tuple新目标实际birth且健康receipt/共享模型保持。`TEMP/etgm-shotrecovery1077-delta-20261115-r2`保日志/行号/result，生成物已清。

完整build r2绑定`0fe58292`，含回前厅恢复退休：499源/63资源/18引用，compiler/runner0、0错误/102警告、ok=true、diagnostics=[]、failure=null；cleanup=DELETED、confirmed=true、residual=[]、retained=null。仅保`TEMP/etgm-recovery-muzzle-full-20261115-r2/result.json`。后续主线又合传送与甲虫，最终r3绑定`203b9fb6`、compat301/plugin0.301.0：501源/63资源/18引用，compiler/runner0、0错误/102警告、ok=true、diagnostics=[]、failure=null；同样cleanup=DELETED、confirmed=true、residual=[]、retained=null，保`TEMP/etgm-recovery-muzzle-full-20261115-r3/result.json`。后续仅测试/文档变化，不重复完整编译。

#1078夹具b4675eb2整合888d6835的首轮`TEMP/etgm-charge-muzzle1078-current-20261115-r1`编译失败：TEMP NativeMethods.cs缺System using，FlagsAttribute/Flags两条CS0246，test/baseline未执行。生成物已清，原compile/result保留；f8470676整合cc9fe265只补using System后另跑r2。此失败不作产品负控。独核另指出原47项未执行override与scene/LifeOrb混排，随后独立delta补原票组合证据，不改产品或扩验收范围。

#1078 r2实际47/0，真3333基线47中38指定失败/9通过、零ERROR；38是4项新布局合同、15项配置拒绝和19项其余行为断言，不等于38个独立缺陷。原生Gun volley End/specific End/HandleShootEffects及模块selector/getter完整临时抽取，实际Harmony捕获→规范映射→queue→footer事件语句→pose gate→replay。274用双模块/1.5/properties48输入闭合(274,1,0)；资源形状为已核资源的CLR模型，未加载实际prefab。完整footer回归另由Dual/Presentation承担。旧70–73本属footprint，两项新地址hash负控只是布局差异，不把旧hash判错；手动固定op的地址token及anchor端点模型也不冒原生输入/胶带挂点实测。

e1af66fa整合`58e0c1ee`的ArbitrationDelta实际3/0：四次真实HandleShootEffects捕获后首包四发override占bit6/7、scene保pending，次nonfire清地址并经实际scene分派各调度一次；release前/后只验真实Drain/footer延期，不以LifeOrb空桩冒burst消费。scene/release为同枪合成组合输入，不证明274具全部这些资源或一次burst；原47及其baseline均不重跑。产品/fixture/delta独核接受。

| 新输入验证 | 当前 | 对照 | 编译warnings当前/对照 |
|---|---:|---:|---:|
| ChargeMuzzle r2 | 47/0 | 真3333：9过/38指定失败 | 28/29 |
| ArbitrationDelta r1 | 3/0 | 未跑 | 31/— |
| Batch r1 | 73/0 | 未跑 | 23/— |
| Dedupe r1 | 28/0 | 未跑 | 23/— |
| DualWield r1 | 25/0 | 真cc901：16过/9指定失败 | 8/9 |
| Presentation r1 | 104/0 | 未跑 | 27/— |
| LifeOrb r1 | 10/0 | 未跑 | 10/— |
| RecoveryDelta r2 | 2/0 | 真3333：2指定失败 | 31/31 |

表中全部0编译error/0测试ERROR/0 hidden，runner均0，当前test0/负控test1。前两套Roslyn.Emit C#7.2成功（compilerExit0为映射，非独立csc退出），其余实际csc0。生成源/exe/复制依赖均清，保日志/result和适用spans。TEMP路径为`etgm-charge-muzzle1078-current-20261115-r2`、`etgm-charge-muzzle1078-arbitration-20261115-r1`及`etgm-muzzle1078-{batch,dedupe,dual,presentation,lifeorb}-20261115-r1`。Mimic42/Room91及硬偏移仅静核适配，未重新执行旧local/hash入口。无实机/像素/GC/FPS结论，多组池随机选组、未知DB外资源、Planet残余与可靠送达仍保边界。

PR1080已合入`a9a33930`，#1077/#1078正文各3/3（+3）、短结论和关闭均回读，注明源码已合入、实机未验；父总表继续开放。本批API输入仍保TEMP，未重试此前“blocked by policy”拒绝的清理或绕过方式；所有测试runner登记生成物已清，仅保必要日志/result，活跃资源审计输入与下一批隔离树保留。

## #1060/#1061：蓄力倍率与剑资格候选

基线`f46321dd`，产品分别`d99b52aa`与`8dcd4291/c462d1f1`，主树整合35cf1316/fc1829c9/1afa999e，共同PR1062已合入。两位非实现者独立产品源审接受；c462仅删已用满8bit后恒false的保留位校验。兼容版本随并行接力/挑战/个人奖励正常顺延，最终compat295/plugin0.295.0、wire255。stats原19索引保序并尾加25，上行108B/快照每行104B；0x30以flags0x40携资格，仍52B。两票聚焦正反控、独核及最终497源完整编译完成，各3/3关闭、实机未验。

独立完整build r1绑定`e7d69c11`，实际495源/63资源/18引用，compiler/runner0、0错误/102警告、ok=true、diagnostics=[]。`TEMP/etgm-charge-sword-full-20261115-r1/result.json`保留，cleanup=DELETED、confirmed=true、residual=[]、retained=null。只做完整编译一次，没有部署/实机或focused通过声明。

已知边界：#1060只有倍率落表后的逐帧累积修正，首份stats前仍默认1，后到值不追补此前elapsed；原接收起点误差保留。直接遍历原模块只消显式临时List/复制数组，不称性能实测。#1061实际574资源/过去赠枪及Agunim脚本真/假分支已只读核，首次出生快照在Fire内早于脚本赋true仍可能为false；后续真实采样才传新值，不能用模板统一赋true或倒改冻结记录。原生Owner/mask/脚本转换未修；未用WINDOW、无N/T采样。

#1060执行输入`ce741eac`：真实采集→报告→Accept→snapshot→镜像→主手绘制→charge消费者贯通，候选23/0、真f46321dd恰好12指定失败/11通过、0CASE_ERROR。其中七项采集/布局合同，五项消费者检查：0.5秒跨档及pool、零倍率、slot2倍率、同charge接收新倍率；名称详见tests/ChargeStatsSources.md。双侧compiler0、警告33/37、test0/1、runner0。只将完整原生GetChargeProjectile方法临时抽入CLR模型，输入/最终属性值/连接分派/Unity/资源/VFX仍模型；未将原生正文提交Git。

相邻Presentation104/0、26警告，StatsConvergence62/0、22警告，compiler/test/runner均0、无超时。Presentation保原常量selector桩，仅回归原104项；stats只将四行快照长度408→428，余断言保持。独立fixture审查接受并核原日志。`TEMP/etgm-charge1060-{current,presentation}-20261115-r1`、`TEMP/etgm-stats-837-charge1060-20261115-r1`已清生成源码/exe，保日志/spans/result，后者仅compile/test/result。后续NPC并入未改这些实际受测方法，不重复focused；含NPC的新组合full另记。

#1061 fixture380e0fe5整合为`ad5fdb7c`后独立执行：候选20场景/0失败/0ERROR，真f46321dd20中八条精确Sword断言失败、十二通过、0ERROR；原#1048八场景双方全过。负控分别定位采样未编码、接收拒位、新样本未到请求、后续样本未到请求、无sprite丢位、false未清旧值、prepared commit漏位、反射snapshot清位，完整名称/消息见tests/projectile-sword-entry-1061.md。双方Roslyn.Emit C#7.2成功、0error、各239warnings（CS0169×16、CS0649×97、CS1701×126），另12条hidden CS8019不计warning；无独立csc退出码，test0/1、runner0，无超时、stderr空。九项AST wiring每侧9/9单列，不和行为合计。

实际外部Gun.HandleHeroSwordSlash完整方法仅TEMP提取，执行原资格/距离/角度/owner/blank筛选与真实Tail hook；ReflectBullet prefix为明示转接边界，直接调用真实Forward/队列/codec/delivery，caller scope与lease由模型装配。完整创建/隐藏对象装配为模型，后续解码、Apply、prepared commit实际执行；本套并未执行生产完整prefix或原生反射体。普通首样本→后续样本行为不冒Fire内真实出生组冻结，后者只静核。417/813取资源已知false配置验证原blank分支；复用false清除为对象状态模型，不是Unity池验收。产品/fixture独立静核接受，未发现非预期失败。

`TEMP/etgm-sword1061-current-20261115-r1`已清生成源码/exe/库副本，保日志/spans/result。保并行NPC挑战后的full r2绑定`ad5fdb7c`：496源/63资源/18引用，C#5 compiler/runner0、0错误/102警告、ok=true、diagnostics=[]；`TEMP/etgm-charge-sword-full-20261115-r2` cleanup=DELETED、confirmed=true、residual=[]、retained=null，仅保result。r1/r2分别为495/496源旧组合，最终组合见r3；#1060聚焦未重跑。未实机/部署/发行，未用WINDOW、无N/T。

合并前main又加入PR1066个人奖励、compat294，正常保留其产品并顺延本批compat295/plugin0.295.0。最终full r3绑定`a9d1145a`：497源/63资源/18引用，compiler/runner0、0错误/102警告、ok=true、diagnostics=[]，cleanup=DELETED、confirmed=true、residual=[]、retained=null；仅保`TEMP/etgm-charge-sword-full-20261115-r3/result.json`。r1/r2保原组合结果；四套focused输入未变、不重复。随后仅合并main状态文档，无产品变化。

PR1062已合入`c33f8027`，#1060/#1061正文各3/3（+3）、≤300字结论及关闭已回读，注明源码已合入、实机未验；父总表仍开放。上一批API JSON清理被保护拒绝后未重试，本批API输入亦暂留TEMP，不以换名或替代删除方式绕过；测试生成物已按各runner完成清理，与此阻断分开。当前资源输入及隔离工作树继续用于全量审计。

## #1068/#1069：钻头选敌与中继候选

交付基线`a25bc9bf`，PR1070。Bore产品9684cf83整合b2edc332，installer新增AcquireTarget，现transpiler按MethodBase区分Bore this/Homing.m_projectile，复用实际PlayerProjectileRoomTargets；原生room、aim、UniquePlayerTargetFlag及最近算法不改。独立源审与程序集IL只读核通过，两处query栈room/type追加this匹配helper；不是行为执行。fixture正在实施，0/3。

Relay产品bcb8647b整合6b996bcc：End置TerminalReplay0x10，接收允许该位，live新记录才补合法accepted tuple；header/endHeader分别保最后姿态和结束。原未birth target仅在明确terminal原observedAt后0.75秒内先发record，WouldBlock重试间隔仍挡End、expiry放行。已有End永未Sent时可保留的旧合同不变，不能称entry绝对TTL。静核发现unknown end-only A+同owner live B共窗口时，A在frame合批读空header的P1；277e5ff7整合ac1d1290先排entry.record==null，待差量独核和真实对照。无已执行失败/通过声明。候选compat296、wire255、0x77 52B；0/3，未实机/未用WINDOW。

277e5ff7差量产品独核已接受，End路径使用endHeader不受无record筛除影响；relay行为fixture仍待执行，原P1是静态发现。完整组合r1绑定`13946362`，497源/63资源/18引用、compiler/runner0、0错误/102警告、ok=true、diagnostics=[]；`TEMP/etgm-bore-relay-full-20261115-r1` cleanup=DELETED/confirmed、residual=[]、retained=null，仅保result。

Bore fixture3f50ebd1整合`7315841c`，独立执行当前16/0/0、真a25bc9bf16中精确七指定失败/九通过/0ERROR；七项为安装缺失和六消费者观察，完整名称/消息见tests/CerebralBoreTargetsSources.md，不称七个缺陷。实际Harmony安装产品transpiler在外部AcquireTarget提取体；实际BraveUtility三重载选择，Unity/room注册/replica标记/owner aim仍模型，原Start/Move/附着/伤害/爆炸/OnDestroy未运行。产品与fixture源审接受。Homing原完整外部源码及十项回归10/0/0。三套compile0，Bore各3warning、Homing2warning（共同CS0649×2，Bore多CS0414×1），test0/1/0、runner均0。`TEMP/etgm-bore1068-{current,baseline,homing}-20261115-r1`已清源码/exe/依赖副本，保compile/test/result，Bore另spans；无NoHook重跑/非预期失败。限定#1068为3/3待合，#1069仍0/3，未实机/未用WINDOW。

Relay fixture1ceec29f整合`cc75b59e`后首次独立组合运行已完成：current production178/0、model16/0；真a25bc9bf production178中精确八指定失败/170过、model16/0；NoRecordFilter候选副本变异仅end-only/live共窗口一项指定失败/177过、model16/0。六次compile0/0error，production各19warnings（CS0169×1、CS0414×4、CS0649×14），model各16（CS0169×1、CS0414×1、CS0649×14）；test依次0/0、1/0、1/0，runner0，无ERROR/超时、stderr空。固定完整case集合/数目/type/message全部符合，八项与变异精确消息见tests/player-shot-relay-1069.md。总178由原136＋22本地接纳＋20relay组成，只替换旧relay-unchanged，不声称原159全保；model非法位0x10→0x20后另获本轮16/0。

真实producer Capture/End/采末位置/编码0x77与0x78，经实际Envelope读取、Relay/receiver/Enqueue/Tick/Flush，按原目标核seq/sourceMillis和提交顺序，再由真实收端创建/退休。same-Pump只模拟连续调用顺序，未跑外层网络泵；Unity/资源/物理发送/Steam仍模型，不保证接包或至少显示一帧。首份末态位仅decoder独立case手动OR，其他生产/顺序用双方各自实际包；live admission负控不用新位，归因缺发。NoRecordFilter只TEMP删一次筛选，限定ArgumentNullException(value)、真实BitConverter及Flush栈和end-only状态才转指定FAIL，其余异常拒绝；旧bcb仅静态发现不倒记已执行。产品/fixture与原日志独核接受。

`TEMP/etgm-relay1069-current-20261115-r1`已核路径/owner/无活跃消费者并清生成源码、fixture/库副本、exe；保stdout/stderr、提取行号及result。旧-Admission159合同与当前正确relay接纳冲突，139da82e整合0c24a6f9将-Admission归一为-Relay，默认a25/178＋16，删除旧断言/六失败配置/编译符号；显式cc901基线在建输出前报退休错误。独立差量核确认原Relay有效编译输入与行为不变，未重跑六套；历史1051结果保留，#988默认入口保持。

main加入PR1071监牢恢复、compat296后正常合入，本批顺延compat297/plugin0.297.0。最终full r2绑定`2541b9b2`：499源/63资源/18引用，compiler/runner0、0error/102warnings、ok=true、diagnostics=[]；`TEMP/etgm-bore-relay-full-20261115-r2` cleanup=DELETED、confirmed=true、residual=[]、retained=null，仅保result。r1的497源证据保留，focused输入未变不重复。未实机/部署/发行，未用WINDOW、无N/T。

入口维护独立预检绑定0c24a6f9：PS AST解析0错误，Admission在issue/基线/生成前归Relay，178/16及默认a25成立。实际一次`-Admission -BaselineRevision cc9011c7 -Out TEMP/etgm-relay1069-retired-entry-20261115-r1`在第18行返回明确退休错误、退出1，目录前后均不存在。完整哈希与同前缀条件只静读核；无新产物或文件日志，以原工具输出留证。不计产品失败/负控、不声称全suite再执行。独立差量核确认有效Relay编译分支等价、#988不变，两票限定各3/3待合。

PR1070已合入`978fa53e`，#1068/#1069正文各3/3（+3）、结论评论和关闭回读确认，源码已合入、实机未验，父总表开放。测试生成物按前述runner清理完成；API输入暂留TEMP，上一保护拒绝未重试，不换方式删除。全量审计仍含恢复期未birth积压、274override、网格席位namespace等，不能按已关票数报完成率。
