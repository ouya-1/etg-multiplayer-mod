# PR积压整合台账

## 当前积压入口

2026-11-14基线main `667053d2`；9个原PR947/952/953/956/957/958/959/961/964已作为真实祖先经[整合PR968](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/968)正常合main `43ce3f1f`。原PR行政关闭，平台merged不伪填；11张关联票正文、短评论与关闭已回读，原勾选全保、本轮+0。后续#969/#971亦正常合入，当前源码0.282.0/wire255/compat282、正式0.271.0不动；父928/942/916/924仍open，未rebase或覆盖公共工作区。以下旧32PR及PR715等记录均为历史。

## 没有实现PR的开放票核查

用户追加要求后，以main `1c294063`完整分页读取59个开放Issue、1个开放PR（#969）和3里程碑。两独立只读核查覆盖下列23票完整正文、评论及全部361个PR的归属，核查相关提交是否已在main；正文提到PR不等于该票已有实现。结果为15票未实现、7票已有全部或部分源码、1票撤回；这些数字仅为这23票分类，不是全项目完成率。

| 票 | 当前源码与剩余范围 |
|---|---|
| #483 / #527 | 未实现：喷气背包三件挂点/排气/焰迹，战斗旗帜挂件姿态与终点；身体姿态或伤害增益不代替挂件。 |
| #491 / #502 / #509 / #591 | 未实现：敌弹减速真实stat23贡献、桌技愤怒真实作者、客机壁链交互请求、玩家翻桌原生微清弹。#568排队重放不覆盖#509。 |
| #524 / #533 | 2026-11-17已PR1182合入，各2/4关闭、源码已合入实机未验。0x5C三位真实持有报告进入两处BankBag/一处AmazingChest判断；保原倍率资格。源码compat316未发行，静态/离线与残余见[奖励审查](issue712-personal-loot-audit-20261117.md)。 |
| #637 / #638 / #650 / #651 | 未实现：Downwell残影、玩家宇宙材质、纸箱身体动画、奶酪变形与恢复。敌人Lich材质或本地恢复不代玩家复制体。 |
| #662 / #667 / #672 | 未实现：香烟碎片/烟雾退休、蓄力枪真实AfterImage尾迹、Astral销毁zap；普通枪弹sprite与pop声不覆盖它们。 |
| #519 | 部分实现已main：a3cf855f/646808fe有真实prefab和退场，仍按Rage位每秒重建，缺受伤事件与刷新相位。原3/4不能证明完整等价。 |
| #639 / #640 / #647 | 639的0xD7已main（0930799b），票面0/4待核；640/647共用0xD8已有源码，各2/4，真实poof生命周期缺证。 |
| #642 / #643 / #646 | 已有a387f77f/2764a75e及707be705窄修；踢击、围巾、MetalSkin仍有原生或完整绑定验收缺口，不因未有独立PR重做。 |
| #598 | 原候选已撤回，PR600未合，正常四端原个人诅咒读数成立；没有已证实的新产品修复范围，保留0/3及反驳。 |

另核#914主机序号空洞，已按原票64位退休窗口修复并经PR971合关，3/3仅离线；#712剧情物品候选已PR1163限定普通表资格修复，2/3关闭、实机未验，后续相邻修复见[奖励审查](issue712-personal-loot-audit-20261117.md)；#860仅诊断PR已合、48/3真实FAIL且交错Goop未修；#710旧币故障根因未定。#962两个BGM指控已由当前实现反驳，不造无意义修复；#21/#17继续暂缓。总表和只有实机缺证的票保持原勾选，不因此次盘点行政关闭。只读盘点本身没有执行产品测试，未用WINDOW。

本轮产品交付：#914原候选authority328/0，旧源同夹具328/15，16变异有效；原290含#911的79项两侧全PASS，产品/夹具/raw独核confirmed。[弱网](weak-network-audit-20261112.md)/[轻证](evidence-active914-20261114/result.json)。随后正常合入#969（ed1f1ee6），#965保4/4、#967保3/3，均+0；复核作者原始Timing346/0及修前275FAIL、接纳30/0等证据，无新阻断，[延迟](ping-audit-20261114.md)。两票产品文件互不重叠，组合67c5ff94另完整483源/63PNG/18refs编译0错误102警告，行为套件按原候选复用，不冒重跑。PR971最终合main5c01cb87；三关联票注明源码已合入、实机未验，父票不关。旧失败保留，未部署发行或WINDOW。

新生成程序集已由入口清除。TEMP `etgm-914-check-20261114`的旧源导出/zip及重复stdout/stderr清理被自动审批拒绝（仅报blocked by policy），保留BLOCKED、不重试绕过；原始逐项结果/命令与轻证保留用于审计。既有工作树含tracked local，整树退役仍受现役prune旧SHA要求阻断；不动原公共WIP和旧拒绝范围。

交付前完整分页回读：开放Issue57、开放PR0；期间新增#970 Steam性能票，未计入上述23票专项。#914/#965/#967均closed，PR969/971均merged=true；父总表保持开放。

## PR968已完成检查

本轮限定复核与修补：

- #941退役、#948稳态颜色/闪光、#949 Keybullet、#950刷新、#940垂直力、#960拟态手合同；#951纹理异常释放、#955替身归属、#954图鉴详情、#966音乐通道。#963只有缺口文档，没有枪姿态实现。
- 独核发现并修正Flash错误消费前一帧delta、Boss `IntroDummy` 路径与真实映射不符、归属正文残留共享指令、伤害充能被标秒；序号/零号捕获夹具补新依赖。状态与图鉴测试冲突保留双方有效覆盖。两个现役测试删除取消的文件哈希清单，不改变产品身份字段。
- 第一批实际10入口exit0：序号600/0及9变异、Keybullet110/0、刷新33/0及8变异、shard17/0、drop28/0、dropwire84/0、helmet85/0、宽限15/0、手211/0及9变异。
- 第二批颜色23/0，旧源23/5真FAIL；序号600/0及9变异；zero8/0、shardwire及8变异；Boss归属8/0、旧源命中重复clone断言，旧合同48/0；图鉴详情54/0、图标31/0。首批zero静态阻断、两个旧哈希入口BLOCKED保留，不把未执行记录改绿。第三批拾取25/0及11接线、音频428/0、full483源/103警告/0错；独核随后确认Lich两直接阶段曲尚无0xCF承接，旧428绿不抵消该缺口。
- 最终产品候选`36010354`保两条Lich现有转发，原声库3166/95混类统计已更正。第四批音频430/0、IL四点0失败；旧976源配新两例2/2真FAIL（其余428跳过），仅证明新断言能抓误吞。最终full483源/63PNG/18引用、103警告/0错，candidate未保留；其它已通过且输入未变项不重复。
- 实现、独立源码核验、命令执行分开。轻量结果见[evidence](evidence-pr-backlog-20261114-b/result.json)，原文在本机TEMP `etgm-backlog-check-b` / `-b2` / `-b3` / `-b4`。首批、第四批及full生成物已清；b2/b3删除被自动审批拒绝（仅报blocked by policy），生成切片/程序集保留，不绕过。工作树含385个历史tracked local输入，prune仍需取消的SHA参数，整树退役BLOCKED，不绕过删local。交付树`%TEMP%/etgm-backlog-20261114-b`的main与origin/main同步；原游戏仓工作区未提交内容保持原状。
- 所有功能票保原勾选，本轮+0；源码合关不代实机通过。父#928/#942/#916/#924不关；#963即使行政关仍为0/3、未实现，在父票保留缺口。未用WINDOW，无N/T配对；未实机、部署或发行。

[#747](issue747-corpse-grace-20261111.md)/[#749](issue749-playout-source-time-20261111.md)经PR765合入；组合完整442源compile0、死亡宽限15/0、播放28/0及静态4接线，保3/3(+0)。当前#750/#757/#758/#763组合`0f31a4ff`基于`d960feb3`：独立执行完整442源0错误73警告、相位10/0与修前0/2、心跳192/0与修前192/23、重置8/0与修前8/3、补弹12/0与修前12/2；所有负控compile0/run1、正常终点，无少跑。两network产品/runner/full已限定独立确认，额度402原scope停止保留partial/BLOCKED；独立窄scope已交内部日志确认，pickup两票单点修复/四组终点亦独立confirmed。baseline全文仅采用执行checker结论，verifier未亲读来源回执，不将该项说成其独立核验；cleanup仅据回执。未实机/部署/发行、未用WINDOW。

#579经PR774已合、2/3(+0)关闭/实机未验，最新组合`5aac6096`基于已合PR773：full443/73、Hero1428/0与1427/1、1372/7、1428/8，Cookie80/0与80/1、57/25、80/11，NumberTwo62/0/common54、authority211/0+10变异。两独立Opus分核合成边界/全部JSON及authority逐case；Hero/Cookie原始summary/少跑归因只采用执行者及此前来源，未独立亲核；五反射Ordinary枚举静态确认、未原生smoke。#745/PR762新tip`dc0514ef`退役runner残留SHA/字节统计，最新组合`a76bba86`独立full442/73、211/0+10变异及限定机制/结果核完；main误写文档的零执行预检BLOCKED保留，重冻结后仅一次实跑。Safety30仅旧来源，未重跑；全旧增量未独立全核。#754组合`9cc010b5`独立full443/73、入口250/0及负40/64/base104、UDP loopback5/0，runner补精确清理，独立静态/结果限定confirmed，baseline来源仅main交接；#766/#769组合`6932e48c`独立full443/73、heart14/0与修前14/9、meta63/0与修前第52far-metaFAIL早停，后11未跑/无result；独立Opus限定产品/原始结果confirmed，baseline及cleanup仅交接来源；#751/PR753 PARTIAL，入口最终夹具/负控未跑。共享子agent≤10，主线顺序处理；#457 PARTIAL未合、#488等父。关票不当完成率、不关父总表。已合独立旧DLL已来源限定退役，保当前/回退与轻量日志；local及旧被拒范围不动。

#588当前候选`dcfac2a8`：r1 full444/73、Hero1428/0、Cookie80/0，Chest因旧197版本期望137/1，整轮failed保；独立核后仅夹具版本改252，r2正137/0、负137/2、115/13、137/6，major-alive仅AST12/0。独立核原始结果与有限产品路径，原误加“同房”已按原票反驳，不加room guard。完整编译/父兼容只r1来源复用，不冒r2重跑；旧环境SHA入口未执行，实机R1未验、2/3(+0)。详见[宝箱](issue588-team-chest-revival-20261106.md)。

#419组合`e3188b17`基于PR777：独立full445/73、源码16/0、真实两prefix投影/真Harmony假靶14/0与三省安装负控各14/4；限定静态与现有执行结果独立核完，compound命令身份仅main交接，非verifier执行。C4仍实机未验、3/4(+0)，未带Superhot/幽灵链；六生成scratch精确清理仅runner报告，旧拒绝/local不碰。[个人菜单](issue419-personal-pause-20261105.md)。

#604组合`2aebe5ab`基于PR778：独立full446/73、Boss78/0与四负控78/2、27、3、4（编译0/负运行1、正常SUMMARY）；Chest137/0、Hero1428/0、Cookie80/0。独立分核产品有限边界/完整八rawlogs/full及原反编译首台/Forge/短路来源，不冒实机、原IL栈标签或完整副作用；额外台字段读回调仍可调用但不提交复活。Menu/PersonalPause未改、Reconnect只两处Boss清理来自main实际Git比较，非全旧功能实跑。2/3(+0)、R1未验。[Boss复活](issue604-boss-room-revival-20261106.md)。

#771组合`3b192be6`基于PR780、253：r1full446/73、family60/0+两60/12；关联入口先CS0103、补生成using后r2为250/9旧文案期望，均保failed。独立核后仅补namespace/两错误期望，r3入口250/0及负250/40、64，编译0/负运行1/正常汇总；独立有限产品与原始结果核完。full/family按不变输入r1复用，旧peerUDP5/0非本组合重跑；3/3(+0)、实机未验。[地址族](lan-address-family-20261111.md)。

#521组合`20287ce4`基于PR781、254：r1独立full447/73、Clone327/0（逐256flags及pending Hero边界）、Boss78/0、Chest137/0、Hero1434/0；Cookie缺四状态声明编译1，运行未达，整轮failed保。独立核后仅Cookie夹具/清理预检修补，r2正80/0、负80/1、57/25、80/11，全部编译0、负运行1/正常SUMMARY。r1五成功子检查按实际空输入差异复用，不冒r2重跑；限定静态及r1/r2原始结果独立核完，真实Unity/库存/路线加载未验，2/3(+0)、R1不勾。[Clone](issue521-team-clone-20261106.md)。

#709组合`f6999989`基于Clone PR783、254：仅A五入口限流/字段与reset，原判据/Rush/事务不改。独立full447/73、诊断207/0+修前207/48/去日志207/45、回归60/62/14+原wiring；两负compile0/runtime1、完整207同名同序/单SUMMARY。独立静态/full及三份完整raw/result失败名单核完，清理仅main盘点与入口自清；旧hash尾未跑，真实B/C/加载/Steam/双端缺证保持1/4(+0)，行政关闭不代表卡死已解。[前厅诊断](foyer-lobby-diagnostics-20261112.md)。

#418组合`adc3ee5c`基于PR785、255：r1完整448源与opcode因D8撞现役Poof而失败，Python7文本绿不洗旧failed。独立核后仅新Report迁FE、State保D9，r2完整448/73、源码7/0、opcode190可达/policy189/90delta/reasons0与9parser+7policy自测成立。独立数学/source/修补/full及opcode原始结果核完；Pythonraw仅main亲读来源，三旧hash切片入口BLOCKED未跑，未native。保3/4(+0)、C4未验；#420已由API/祖先确认旧PR715合入关闭，本票未改菜单族。[手表](issue418-superhot-clock-20261105.md)。

#784组合`7690b03d`基于PR787、255：独立full448/73、CLI98/0及两98/22、入口250/0及负40/64、地址族60/0及负12；各编译0、负运行1/正常终点。限定解析/延迟绑定/真实切片、full与CLI全JSON及两个raw样本独立核完；42raw未全重读，入口/地址族仅当前执行者结果，不冒逐断言核验。保3/3(+0)，原清理BLOCKED不洗；新scratch自清、主控盘点无生成源/EXE/消费者，当前/回退DLL与轻量证据保，未实机。[命令行](lan-command-line-20261112.md)。

#790候选`8558adb5`基于PR789：保内包byte255，hello/assignment后缀与Steam已有int单源compat256、0.256.0。r1full/角标/席位包成功，接纳Host只读变量零执行BLOCKED、文档V8失败保；独立核后工具/诊断链窄修，r2full448/73、接纳30/0及两30/3（compile0/run1/唯一SUMMARY）、目录52、诊断12、版本10成立。独立IP三源、Steam四源、diagnostic链/tests及full/接纳全部raw/JSON限定核完；原broader零读UNVERIFIABLE保。角标42/席位包69按空输入diff复用，Steam相位新10/0+负2。3/3(+3)仅本票离线；真实SDK/peer/服务/Unity未验，#564仍PARTIAL。[兼容前置](protocol-compatibility-20261112.md)。

#564组合`110652d7`基于PR791/compat257/wire255：r1full451/73、Clone327/0、Hero1434/0、友情饼80/0；此前汇总两名数量对调已纠正。枪魂及箱/Boss首轮编译缺夹具依赖、opcode缺解析器，FAILED保。r2仅夹具补闭包后枪魂496/0与三负496/1、204、2（compile0/负run1/正常SUMMARY），箱/Boss旧254期望与F2名字筛选仍failed。独立核后只维护测试，r3新冻结箱137/0、Boss78/0、opcode193可达/reasons0、版本10、角标42/0成立；此前主控文档一字符导致零执行预检BLOCKED保。位/入口/单目标与guest/原版Room局部尾、投影与最终raw结果限定独立核，完整历史/diff预算缺证、native副作用不洗；不同轮成功仅空输入diff复用。2/3(+0)、R1不勾，未实机。[枪魂](issue564-team-gunsoul-reset-20261106.md)。

#788组合`da043fcd`基于PR795/257：原PR792正常merge，角标runner保新CompatibilityRevision规则与原票结果/清理，不整文件覆盖。完整450源/102警告0错，metrics449/0+wiring16、ping26/0+static8、角标42/0+5/0.257.0、前厅60/69/14各一次成立；产品删除485+193及限定消费者、角标runner/fixture已独立核，原raw结果另核。原255证据与metrics旧FAIL保持，未实机/FPS/外部动态反射；3/3(+0)。四新输出仅轻量日志/结果，当前/回退DLL保。[旧浮层](retired-foyer-ui-20261112.md)。

#793组合`bc4a306b`基于PR797/257：原PR794两UIhunk13+/9-正常融合，保stage0只读入口集结、client非零stage原enabled/false取消、host后部只文字。独立full450/102、真UI语句192/0与固定修前192/108（两compile0/负run1/精确名单/唯一SUMMARY）、前厅60/69/14与六exit0成立；实际UI/fixture/runner限定静态与原始结果独立核，完整旧功能与物理mask/真实收发不在该scope，主控Git确认其余src未改。3/3(+0)，未实机/永久取消/像素；当前生成副本清，light/当前回退DLL保。[集结面板](foyer-ready-panel-20261112.md)。

#529候选`a1353e39`基于PR798/compat258/wire255，原PR531正常融合；独立full451/102、Spice239/0与两删规则负40/1、44/1（compile0/test1/具名FAIL），opcode194可达/reasons0、版本10、角标42/0。共享/个人与冻结/重掷规则、七项真实回执限定独立核；断言未删/投影及清理结构另核，首缺diff与wf-checker零执行BLOCKED保，实跑者为独立通用执行代理。精确应用candidate后src/tests/tools无差异，旧失败/原生概率/持久化缺证不洗，2/3(+0)。[Spice](issue529-team-spice-20261106.md)。

#796组合`643f330f`基于已合PR800/258，原PR799正常merge，产品仅Evaluate11+/6-；独立full451/102、Gate102case918/0、F9真语句192/0与固定旧192/108、前厅60/69/14与六exit0。返回/人数/槽序与实际方法切片已独立核，结果另核；旧652诊断及清理拒绝保，不冒重跑，3/3(+0)、未实机/FPS/GC收益。[门单遍](foyer-gate-single-pass-20261112.md)。

#572组合`e4a903d4`基于PR801/compat259/wire255，原PR573正常merge；r1full453/102、fake126/0及负106/16、126/2、126/5、Cecil10/0、版本10/角标42成立，opcode因主控误加Event channel delta失败。独立核后仅删测试两行，r2opcode195可达/reasons0及parser11/policy7自测成立；主控doc改动使wrapper after dirty/BLOCKED，实际子检查0及旧FAILED保。doc-only冻结后机械空输入diff、精确应用一致，有限源码/原断言/原始结果与修后另核，不冒第三次重跑。2/4(+0)、原生R1/R2未验。[拾取闪光](issue572-consumable-pickup-vfx-20261107.md)。

#802组合`8b5b47e6`基于已合PR803/259，原PR804正常merge，产品仅Clean size一行；独立full453/102、文本44named220/0+65536UTF16六预算393216compare/1966300重叠checks0、directory真源52项PASS。真实旧类/AST/Encoding oracle限定静态及三JSON/小raw独立核；outer0/清理实况只checker来源，旧1187证据不冒新通过，3/3(+0)、未实机/接包/FPS/GC。[文本](steam-room-text-allocation-20261112.md)。

#628当前组合`fc40d1cc`基于已合PR805/compat260/wire255，原PR630 runtime/wire未改。r1full455/102、opcode196可达/policy195/reasons0、版本10/角标42成立；模型正47/0与五负控真实命中但六cleanup BLOCKED，整轮FAILED保。两行量具修后r2正47/0、AST15/[]且自清，主控$error变量碰撞令外层BLOCKED/五负未启动；独立核后r3只补五负46/2、46/2、46/4、47/1、47/1，compile0/model1/wrapper1和具名失败成立。源码/原断言/两行修补及各轮raw限定核完，doc-only与精确应用空输入差异仅main Git来源；其余四负executionError未被verifier逐JSON亲读，实际清理仅执行者盘点，不伪称全面核验。保1/4(+0)、S2含transpiler/原基线/父回归缺证，R1/R2实机未验；旧拒绝输出不续删。[掉盔](issue628-player-armor-drop-20261112.md)。

#608当前组合`93100a1a`基于已合PR807/compat261/wire255，原PR624正常语义融合，保offscreen破裂与#642声音。r1full455/102、opcode196可达/policy195/reasons0、版本10/角标42成立；正模型compile0/model1首FAIL field7，五负控各compile0/model1命中原首FAIL。独立核后只把fixture byte7的无效255改revision-1，r2正146项/compile0/model0、AST12/[]、Fuse22及自清；完整原五组模型不是只Fuse或恒真PASS。原源码/22判据/投影、分轮raw/补丁限定独立核，首轮FAILED/前置BLOCKED与r2后置错误'日志应为空'metadataFAIL保持；真实compile.log九warning。full/opcode/版本/角标空输入差异限定复用，五earlyFuse负保旧候选来源不冒修后全重跑；S2基线/父hash仍缺证、1/4(+0)，R1/R2未实机。[冰桶](issue608-icecube-fuse-20261112.md)。

## 当前结果

已接受main`b801cc46`/产品compat275，八内容原PR557/563/569/574/580/607/626/653已正常祖先合关，保原2/4(+0)、Day缺证及r1NOTRUN。正式0.271.0不动。最新分页为76开放Issue/18PR，后续#928/#929另由小怪会话建票，非完成率。剩17旧PR与927已正常融合未接受`95f9243c`/280；独立一次full482/63/18/101warning编译0，61命令51outer0/10exit1、无timeout，失败及未跑范围见[当前证据](evidence-final280-20261114/round1.md)。Past十套正/168负控与只读IL通过，Gunslinger编译未过；Creation/Authority缺闭包、Drill四旧期望、Jammed/Day累计范围量具需准确维护。原#671 IL28/1失败未重跑。

独立反驳核另确认四个正常产品缺口：Adrenaline连接对象错查、Drill UDP缺号、FF请求及结果单发缺恢复，原fake绿不抵消缺陷；三个隔离范围最小修补。Adrenaline`ef79c3d4`已正常快进：实际94/0，同新fixture编原95仅12/1正常FAIL，后续未跑；完整编译仍仅95来源，待余修补后一次新full及受影响failed/unrun检查，不重跑无关成功。[源码核](evidence-final280-20261114/source-verification.md)、[意见反驳](evidence-final280-20261114/claims-verification.md)。所有票保原验收+0；未远端合入本组合、未实机/部署/发行/WINDOW。

PR925新反馈已正常合入main9bbdb18b，保#911/统计/Boss奖旗。主控核3个小产品hunk与三待合commit安全；采用原独立会话实检Tick12/0、坑镜头13/0及五组真实负控、main467full和方法级/raw限定独核，不重跑其终态、不冒主控独立亲验所有证据。#917/#918/#919各0/2(+0)已关，源码合入实机未验，#916总表0/8/open保、其余五票在办。版本仍274/正式0.271.0不动，生成清理按原来源、不触local/旧拒绝；未部署/发行/WINDOW。[专题](player-eight-first-fixes-20261114.md)。

#911原PR912已正常融合main114a314f为`9b484d4f`，wire255/compat274不动，原3产品测试路径空diff。另一只执行代理新full467/63/18/100warning、authority290/0（原211+79全部运行）和badge42/0各一次outer0无timeout；NoMutation只是未跑额外变异、旧修前290/18不重跑。持续slow与明确Deferred原fast策略、fixture/实际raw限定独核完成，3/3(+0)，原FAILED/BLOCKED保，SDK公网/Unity/性能/实机未验；#914未实现骨架不带不关。生成GUID scratch入口自清，保轻证/freshDLL/必需Roslyn两依赖、旧local拒绝不动。正常原912合关功能票、不关父、不部署发行/WINDOW。见[慢重试](weaknet-active-slow-retry-20261113.md)。

#508/#515/#543/#547实际祖先PR535/542/546/550正常融合mainc5c06682为`0dae3098`、compat274/wire255。只有限17stat/E7尾字段与本人Master生成run/领取不双计，保原writer/资格/诊断guard。一次组合full467/63/18/0diag100warn、CLR136/0、IL39/0、本次freshDLL、opcode205/policy204/reasons0/自检、badge42各outer0无timeout；源码和实际原文限定独核收齐。不是四套各跑136/39，raw badge不输出wiring5/274、JSON仅main来源。四票各2/4(+0)，真实路线/房级远端damage/Cheese/恢复先后/平台落盘未验，不補勾/关父/实机/部署/发行/WINDOW。当前生成EXE/工具依赖/Count投影精确清，freshDLL与Git轻证保、旧local拒绝不动；正常原550合入并行政收三祖先，再直接关四功能票。见[统计链](content-ownership-a-20261105.md#508515543547统计祖先链2026-11-14)。

#505原PR532融合已接受#504/mainb7bff2b7为`0211c8a8`，仅本人枪龙三角色消费/版本273，无新消息/存活门。另一只执行代理full467/63/18/0diag100warn、CLR73/0、IL20/0、本次freshDLL、opcode205/policy204/reasons0及自检、badge42/5均一次outer0无timeout；限定源码/实际原文独核完成。2/4(+0)、N1N2/实机/持久化未验，不补勾不关父，正式0.271.0不动；生成EXE/复制依赖按来源精确清，fresh候选/Git轻证保。正常ff原主题并retarget main后合关，下一共享统计4票祖先链。见[A06](content-ownership-a-20261105.md#a06--505当前融合2026-11-14)。

#504原PR530当前融合`2669750f`基于已接受main1f4a27cf，保原三writer/163行业务和当前全部接线，wire255/compat272。main非编辑实际full467/63/18/0diag100warn、CLR52/0、badge42/0+wiring5成立；r1 IL漏System.Core编译失败、opcode缺Roslyn未运行，整轮FAILED保。r2只补两项，IL17/0读r1实际DLL、opcode231声明205可达/policy204/reasons0与内存自检成立，93delta/1未分类保。独立源码/两轮原文限定核完成，真实22资源绑定未重提取、完整CFG/envelope运输/Unity/平台/持久化未验。2/4(+0)保N1N2，不实机、不部署/发行/WINDOW；当前CLR/IL生成EXE和复制依赖已核绝对路径/祖先重解析/owner/活跃消费者后精确退役，保候选DLL及最小证据，旧local/保护拒绝不动。正常ff更新原主题、合原PR后直接关功能票，详见[A05](content-ownership-a-20261105.md#a05--504当前融合2026-11-14)。

#506原PR528当前`9f40fa68`基于accepted67e2b6c1融合正式peer10432，保原1d161及石柱/普通Hunt/地图/音频，wire255/compat271。main非editor实际full466/63/18/0diag100warn、CLR48/0、只读IL18/0且本次freshDLL、opcode203可达/policy202/93delta/1未分类/reasons0/memoryselftest、badge42/0+wiring5/271，五outer0；首次shell解析失败发生在登记/输出前五项NOTRUN，改固定-File后首次执行，未重跑终态。产品当前结构/三tests维护/raw字段分立限定confirmed，IL内部只读结构由tests核而非raw核确认；完整native/方法内部必写/存档、整体旧功能和全World鉴权未验。C快进同Git无新源输入，仅main来源不冒独立身份核。原2/4(+0)/N1N2保，原179/390及d4/baeb历史不洗；本轮CLR/IL生成EXE/复制依赖和字面后重复logs按来源清，当前DLL/石柱地图回退/Git轻证保，旧拒清/local不碰。已normalff原主题/retarget main、直接PR528合入`1f9047ad`并关506，正文state精确回读；无新重复PR/强推，合后更旧mapDLL退役，当前kill/石柱回退保，不关父、不实机/部署/发行/WINDOW，见[A07](content-ownership-a-20261105.md#506当前融合2026-11-13)。

#512原PR525当前`371fae17`基于accepted d4，正常保原45cc/普通猎杀父祖先及地图/音频全主线，wire255/compat270。main非editor实际full465/63/18/0diag100warn、CLR84/0、Cecil29/0且新DLL/两个30s terminal child、opcode201/policy200/93delta/1未分类/reasons0+memoryselftest、badge42/0+wiring5/270，五outer0。三tests旧版号维护与继承492 runner按actual Git差异保，不删原84/29；src/tests/tools空diff快进同Git，不重跑终态。夹具/raw限定核已收；原产品复合scope交接不足未核保，分派/ordinary当前路径及hook常量窄核confirmed。2/4(+0)/N1N2/实机持久化未验，不补原条款。旧178/390证据与失败/cleanupBLOCKED、hashchecker冲突保。新EXE/复制依赖自清、字面后重复logs按来源退役，当前石柱/回退地图/Git轻证保；已正常快进原主题/retarget main，直接PR525合入`b3f3b7be`并关#512，正文state精确回读；无新重复PR/强推，合后旧冷捕获DLL退役，当前石柱/地图回退保，不关父，见[A13](content-ownership-a-20261105.md#a13--512当前融合2026-11-13)。

#583当前`1fced6ed`从accepted30305510正常融合正式909并保原590祖先，保猎杀/冷捕获/退休终点/位置音频全主线，wire255/compat269。main非editor实际full465/63/18/0diag100warn、CLR34/0、IL14/0且用本次DLL、opcode201/201+policy200/201/1未分类/93delta/reasons0及memory自检、badge42/0+wiring5/269，五outer0。原三tests相对909空diff为main实据；产品源码子claim、夹具/raw限定核完。原生地图调用内部副作用完整保证unverifiable保，非发现反例，不冒实机或全输入binding。整合树快进同Git无新输入，不重跑终态。2/4(+0)保S1/S2/N未验，原195/196失败与旧6943/f488证据及所有旧checker/hash/cleanupBLOCKED原样。新CLR/IL副本与字面归档重复logs已按来源清，当前DLL/回退冷捕获/轻证保，已PR915合main79325b03并关583/原590/重复909、正文state精确回读；合后旧899 DLL退役，当前地图/回退冷捕获保，不关父，见[D](content-ownership-d-20261106.md)。

#906当前`c2d0d6e9`正常融合原PR907与accepted eb860a22，保#899/#898/#492主线及wire255/compat268。main非实现者固定PS7：当前422/0、actualGit eb同fixture422/8精确八首记录/新scope sequence目标，414其它据summary；full465/63/18/0diag100warn、badge42/0+wiring5/268，outer0/0/1/0。整合树快进同Git候选，应用后full/badge另0/0，局部422未重跑；产品ordering、夹具源码结构与raw合同分立限定核完；应用后字段另3Read限定核完，旧raw预算结束时unverifiable保。夹具未读raw不否定独立原文核，不冒全输入binding。3/3(+0)原离线、实机/Wwise/听感/Steam/wholeSession未验，原6943/416与设计refuted/强化claim缺证、旧checker/hash/cleanupBLOCKED保。新生成副本/十一Git源与字面归档后的重复badge日志已按来源退役，候选/回退和轻证留；已PR913合main389a29c3并行政关906/原907、正文state回读；合后current重复冷捕获/旧猎杀DLL退役，保应用后冷捕获/回退899，不关父，见[冷捕获](weaknet-audio-cold-capture-20261113.md)。

#899当前`9868645e`保原PR905祖先和accepted51/#492/268/#898全部能力，仅原Transport两hunk+一注册/两源清单行。main新current409/0、actualGit51修前409/3三个End数量标签line221（其余406据summary）、full465/63/18/0diag100warn、badge42/0+wiring5/268过；产品10/3源、fixture12/6源与raw7/3证据主体限定核完。Destroy恰一次无计数缺证，收窄为Stop/Unregister各1、目标已destroyed及重复ACK/Pump无第二End/Post，不改源或加验收。src/tests/tools对受检e9e8e854空diff只main来源，应用后full/badge另过、原文限定核完，局部409不重跑。3/3(+0)原限定离线、真实Wwise/Steam/native/完整binding未验，原6306 401/0与401/3、初unverifiable/摘要8197失败和所有旧cleanupBLOCKED保。新current51生成源/EXE/依赖/十一Git源及字面后重复日志已按来源退役，候选/轻量证据保；已PR910合main1dcdd616并关899/原905、正文state回读，合后staged终点/旧位置DLL退役、保当前终点/回退猎杀，不关父，见[终点](weaknet-audio-relay-end-20261113.md)。

#492当前`7ee60667`正常保原PR522祖先及accepted6943全部能力，E5/E6资格与ACK、wire255/compat268/0.268.0。main非编辑新full465/63/18/0diag100warn、CLR41/0、Cecil19/0、opcode201可达/policy200/93delta/1未分类/0reasons及自测、badge42/0+wiring5/268均过；应用后full/badge另过，src/tests/tools对受检581dacb7空diff仅main来源，三局部检查有限复用。产品/夹具及两轮原文分立有限核完；原41/19版本维护由原PR差异窄补，初unverifiable保。2/4(+0)，N1/N2/真正Harmony/通知/存档/持久化未验；旧CS0246/Plan拒绝/旧41-19-390/cleanupBLOCKED不洗。当前生成EXE/依赖自清、字面后重复logs已退役，必要current/rollback/真实Parser保；已PR908合mainf71d23b0并关492/原522、正文state回读，合后staged猎杀/更旧续局费DLL退役、保当前猎杀/回退音频，不关父，见[A](content-ownership-a-20261105.md)。

#898当前`ec16800a`正常保原PR902/head0ea8祖先与accepted6306全部主线，wire255/compat267/0.267.0不改。main非编辑新current403/0、actualGit6306修前403/4四target（其余399据summary）、full464/63/18/0diag100warn、badge42/0+wiring5/0.267.0均过；应用后full/badge另过，源及两轮原文分立有限核完，src/tests/tools对受检3133b477空diff仅main来源。原第三条逐句独立5Read/5记录确认只需限定核与来源/失败/清理/缺证保留，补3/3（本轮+1）；此前2/3追加binding门的判断保为历史，完整binding/归档/最终清理独立核及实机仍缺证。原1f46 r1前置403/8FAILED、cold全Session与旧拒清/hashBLOCKED保，新generated集合缺native-compile.log预检BLOCKED/noRemove，不改集合换路。已PR904合main887e1435并关898/原902、正文state回读。不混899、不关220/372；两轮badge四重复logs及staged音频/旧灯光DLL已按来源退役，保当前音频/回退续局费；generated拒清和trackedlocal W不强删。见[位置误播](weaknet-audio-position-20261113.md)与[当前证据](evidence-audio898-current-20261113/current-r1/verification.md)。

#494当前`0c79741d`正常保原PR514祖先，仅两恢复门免新5/7余额和两caller临时fee scope，不改unlock/path/alt/普通新角色费用/存档/255-267版本。main新full464/63/18/0diag100warn、实际源投影21/0、Cecil14/0、badge42/5/267均过；两旧版本expected执行前维护，当前14判据/值获限定支持、相对原PR两处差异仅mainGit来源。源及两轮原文分立有限核完，src/tests/tools对受检538969d7空diff后CLR/Cecil有限沿用，应用后full/badge另过。原21/14/389、缺log包装1/cleanupBLOCKED保；2/4(+0)真实Unity/三恢复/UI/余额/持久化未验，已PR903合main5376beed/关494及原514、正文state回读，generated自清、字面后重复logs/staged续局费与旧存心DLL退役，保当前续局费/回退灯光，旧拒清/trackedlocal W不强删，不关父，见[A](content-ownership-a-20261105.md)。

#892当前`76a58ffa`保原PR896祖先与accepted85主线，仅灯光owner周期current/applied复用、saved独立；wire255/compat267保。main新五入口full464/63/18/0diag100warn、Visual原32后累计980、actualGit85修前compile0/run42在原32后指定MISSING_REUSE、Wire92/Integration15/badge42/5/267通过；应用后full/badge另0，src/tests/tools对受检f4b80de6空diff只main来源。源码/适配与两轮原文分立有限核完，980含32靠fixture源核、raw单独缺证保。旧2290仅历史，hashwrappers/mutationNOTRUN，2/3(+0)独立binding/GC-FPS/native/实机未验，已PR901合mainb8e6e8ad并关892/原896，正文state回读；字面归档后重复logs/staged灯光与旧死亡统计DLL已退役，保当前灯光/存心回退，旧拒清及trackedlocal W不强删；不关77/父，见[灯光](weaknet-lighting-reuse-20261113.md)。

#887当前`8f7870e8`保原PR895祖先与已接受main，single18/slot+txn回复、四槽水位及ACK先于state门，wire255/full20保、compat267/0.267.0推进。main新暂存及应用后full464/63/18/0diag100warn、badge42/5/267均0；src/tests/tools对受检W4ae846a5空diff只main来源，源及两轮原文分立限定核完。旧2290局部74/0、原版70/7仅相同局部source/fixture/runner历史证据，未重跑、outer1/cleanupBLOCKED不洗。1/3(+0)，无条件once-only既有8项环refuted、第三binding缺证保，未实机；已PR900合main08252357并关887/重复895，正文state回读；两轮badge重复logs、staged存心及旧金币DLL已按来源退役，保当前存心/回退死亡统计，旧拒绝输出与tracked-local W不强删；不关父，见[存心](weaknet-heart-transactions-20261113.md)。

#486当前`86649f59`正常保原PR496祖先，产品仅Scoreboard原15行普通finalized/reason1/NONE/本人record记死亡1与once/reset。两过期期望独立核后维护前进11/correction1/一次write与非法reason4，22Check保；main实际full464/63/18/0diag100warn、CLR22/0、Cecil10/0、badge42/5/266全过；应用后full/badge另过、src/tests/tools对受检W0d108cf7空diff只main来源。源码及暂存/当前原文分别限定核完，2/4(+0)仅S1S2/存档实机未验，已PR897合main6292cce6/关486及原496、正文state回读；r1未跑与旧389/22/10/Cecil路径失败保，跨离会/进程once不承诺，见[A专题](content-ownership-a-20261105.md)。

#860当前`2ffc999a`正常保原诊断PR891祖先，基线5faf68a1/当前七tests-docs无产品改动，main实际interleaved compile0/runouter1、48/3FAILED仅kind4/12/14，default0/110-0；src/tests/tools对受检W08bf03e5空diff只main来源，有限复用不冒C重跑。源码模型与原文分别限定核完成；0/3(+0)仍open/产品未修，已PR894合入maina71a1db4/原891关闭、功能860正文state回读，父9不关。旧93948/3、复合unverifiable/geometry/native/自动补偿缺证保，未实机/full本轮未跑，见[诊断](weaknet-goop-interleaved-diagnostic-20261113.md)。

#751当前`7842772e`保原PR753祖先，锁归还+普通HarmonyX `__runOriginal`衔接；r1入口18/6FAILED保，r2真实双prefix/原生碰撞18/0、实际历史6db9同fixture18/6指定负控、claim101/0、full464/63/18/0diag100warn及badge42/5/266成立；应用后full/badge另0，src/tests/tools对受检W9e0a80fc空diff仅main来源。独立源/原文有限核确认第2原离线句，3/3(+1)，未实机；旧skip解释退役、旧compileFAIL保。direct完整回归仍旧local/SHA入口BLOCKED/NOTRUN，不用claim代；已PR893合入main3837882d并关功能751/原753、正文state回读完成，见[金币](coin-pickup-review-20261111.md)。

#884当前f3ad6d22从accepted939正常融合PR886，四热集合readonly复用、前后/现Clear清元素，empty/频率/seq/phase/audio/ToArray保，wire255compat266不变。冻结7项full464/100warning0diag、reusecurrent0/0旧wire294/累计206与旧3628指定缺字段0/1、badge42/5/266三outer0；应用后full/badge另0，src/tests/tools对受检W0913160f空diff只main来源。源/暂存原文限定独立核完、current原文亦限定核完；W摘要8194编辑sizeFAILED保，C摘要人工压8191不洗旧失败。1/3(+0)、旧294全文/全部input独立绑定/GC-FPS/Session/native未验保，父5137/9C4C8不改；已PR890合入main2290e8bd并关功能884/原886，生成物自清/literal后重复logs退役，必要输入/current/rollback保。[专题](weaknet-reinforcement-reuse-20261113.md)。

#853当前21d7f0e基于accepted816e6c4d正常融合PR883，产品仅Begin max→prefix，wire255/compat266保。冻结8项full464/100warning0diag及ordinary actualcurrent0/0、旧0cfc0/1指定TARGET已检；首控制器路径误判overallFAILED保，单NOTRUNbadge42/5/266另过，completed-scope新评估不冒重跑。应用后full/badge另0，src/tests/tools对受检W25e3b0d空diff只main来源。产品静态子声明、r1误判/补齐原文核完成，完整slice/import/补偿/Session仍unverifiable，8.5仅log而非精确assert；current原文亦限定核完。保1/3(+0)、S3两67/2/higher红及实机缺证，已PR889合入main939d8b96、关功能853/原883；生成物自清、literal后重复日志退役，必要输入/current/rollback与旧失败保。[专题](weaknet-goop-baseline-admission-20261113.md)。

#875当前`7f2c429f`基于accepted131a6a58正常融合PR882，产品只环境专用64窗口最大age账本/准入门和Mod/Door类型。冻结21项11入口各outer0：full464/100warnings/0diagnostics、新91/0vs旧0cda70/3、Major137/Terminal49/Alive30vs旧814cd18/3/Common74/Fireplace134/Kick146/Torch87/Water109/Curse75/badge42+5/266。应用后full/badge另各0，相关src/tests/tools对受检W e79c1010空diff仅main命令来源。产品/适配子声明及两轮原文独立限定核完，完整适配claim仍unverifiable；Minor终态重放/全import/Session/原生不冒覆盖，保1/3(+0)、原FAIL及第2/3缺证，已PR888合入main816e6c4d并关功能875/原882、实机未验。生成物自清、literal后重复日志退役，必要current/rollback保，local/旧拒绝/WIP不动。[专题](weaknet-environment-ordering-20261113.md)。

#464组合`6c69c78e`保原PR479祖先、S4/S5与神龛反馈/cache；wire255/compat266。暂存full464/100warnings/0diagnostics、完整fixture190/0、只读Cecil31/0、badge42/5/0.266.0均过；应用后full/角标另各0，src/tests/tools对受检W`c78f2db0`空diff仅main来源。Recipe/事务与native挂点源码结构、暂存原文独立限定核完成；当前原文限定核已完，已PR885合入并关功能464/原479；2/4(+0)原静态。N/实机/存档缺证、159/7FAIL/169证据/清理BLOCKED保；原文未单印StateSize31、旧178名字同序仅main Git对比。暂存/当前生成物自清、literal后重复日志退役，保当前/回退和真实依赖，local/旧拒绝不续。[专题](content-ownership-c-20261105.md)。

#501组合`79ab4dc2`保原PR507祖先，wire255/compat265不变。R1 full464/100warnings/0diagnostics、九源码合同/Cookie80/Hero1434过，Chest137/1；R2 Chest140/1；R3 Chest140/Boss78/NumberTwo62均0fail、Clonecompile1/runtime未到，旧轮均FAILED保。仅Chest旧floor合同/peerfloor输入与Clone已有切片依赖空seam维护，产品不迎合测试、断言不删；单独Clone327/0＋badge42/5/0.265.0过。应用后C full/角标另各0，相关src/tests/tools对受检W Git候选空diff仅main实际来源；原文/源码分立限定核完成，不冒verifier执行Git或实机。5/5(+0)仅原静态/构建，已PR881合入main/关功能及重复507，不关父；原D6/175证据、原生及清理BLOCKED不改。生成物自清、literal后重复日志及stagedS5/旧Env DLL退役，保当前S5/回退S4和真实Parser，inactiveW有trackedlocal不force移除。[S5](issue501-ghost-lifecycle-20261106.md)。

#487当前组合`771665c7`正常保原PR499祖先，17stage/11入口0，full464/0diag100warnings、七源码合同及opcode225声明/199可达/198policy/0reason/全部SelfTest、Cookie80/0、badge42/0。应用后full/badge另0且相关src/tests/tools与受检W Git候选空差异；接线、最终门/定位签名、单fixture闭包及原文分立限定核保。6/6(+0)仍仅静态/构建，未知间接opcode域、Harmony/碰撞/像素/全S4-S5边界未验；原D6FAIL/cleanupBLOCKED不改。已PR880合入main并关#487/原499，不关父幽灵，实机未验。本轮生成slice/exe/scratch入口自清；literal归档后重复Cookie/badge日志、stagedS4与旧S1 DLL已受控退役，保当前S4/回退Env及轻量原文/真实Parser。inactiveW含trackedlocal不force移除，local/旧拒绝/正式资源不碰。[S4](issue487-ghost-shots-20261106.md)。

#874已PR879合关功能/原877，3/3(+0)仅离线、实机未验。当前5238a2cf full461/0diag100warning、local30/0、Major137/Terminal49/0和分立source/adapter/raw核完成，保原18项3fail/parse/compile/legacyouter1缺证。三当前生成物入口自清、重复streams及旧Weapon DLL已受控退役，保当前Env/回退S1/轻量原文与真实依赖，父6/10不关。[环境](weaknet-environment-alive-20261113.md)。

#481当前组合`825bd917`已保原PR484祖先，full461/0diag100warnings、badge42/0+wiring5/0.264.0通过；原W五源码合同/Cookie80/0及修后Hero1434/0、Chest137/0、Boss78/0、NumberTwo62/0按输入相同有限复用。旧Hero1434/4、checker BLOCKED与hash/capture未跑保；5/5(+0)仍仅静态/构建，当前原文限定核完成、已PR878合关功能/原484，实机未验。[S1](issue481-ghost-form-20261105.md)。

#868已PR876合main/关功能与原872，PARTIAL2/3(+0)、第二wholeSession/shotdamage/VFX/实机缺证保。当前856b3290完整460源/0diag100warnings、primary12/charge1/weapon104、haspos49/room290、Monotonic14828+28均通过，源/适配及原文分立限定核完。primary/legacy/playout重复streams/CSV和旧Audio DLL退役，保currentWeapon/rollbackGoop与Git完整原文；旧refuted/compilefail/保护拒保，不关父8/374。

#851/#852已PR873合main并关功能/原866/869，分别2/3(+1)/2/3(+0)，PARTIAL/实机未验、两第二wholefloorreset缺证保；851第三仅据新full独立证据，旧Read阻断不洗。当前761a777b完整460源/0diag100warnings、tail22/0、install38/0及分立源/适配/原文限定核完；重复cut旧signature强保证refuted，只范围纠正。两模型重复streams/旧Wire DLL退役，保currentGoop/rollbackAudio和Git原bytes/原文；父9不关。

#859已PR871合main/关功能与原865，3/3(+0)、实机声音未验；当前d77b32cd完整460/100warnings/0diag、暂拒四case26Check/0及来源26/0各一次，源码/适配与数值原文分立限定核完，outer/Git/物理项保作者来源。origin三生成物/重复logs、audio重复streams及旧473 DLL已退役，保当前859/回退Wire、Git原文及真实ParserRoot依赖。旧CS1061/负控保、不关父372；851/852 PARTIAL另接。

#857/#858已PR870合入关闭及关原862/863，分别3/3(+0)、实机未验。当前24196a6f完整460源/100warnings/0diag、Boss4521Check、hover185功能+1IL/旧literal49均通过；源码/适配与数值原文分立限定核，outer/Git/清理保执行者来源。Boss/Hover重复streams及旧849 DLL已退役，保当前Wire/回退473与Git原文。父332/377不关，旧失败/负控不重写。

#473已PR867合入并关原478/功能票，5/5(+0)仍仅静态/构建、实机未验，旧r1FAILED/复用独立缺证/清理BLOCKED保。当前badge重复log、旧848与W-stage DLL退役，保当前473/回退849及Git轻量原文；editorW有385trackedlocal，未force删除/绕prune。[专题](issue473-ghost-exploration-20261105.md)。

#849已经PR864合入并关本票/原856，保3/3(+0)与实机未验；本轮重复日志/旧840 DLL退役，当前849/回退848与473活跃输入保。当前组合57ecd56a：正常融合原856，非编辑完整458/100warning/0diag及同完整fixture六例各0fail，7CS0649，compile/test/child/outer0、无timeout、前后clean。源码/单侧适配与实际原文限定独立核完；旧negative8未重跑，481PASS仅接片断言，fixed不含Distinct但实际六CASE不同。生产Broadcast bool/Send void、调用丢弃返回，仅attempt。3/3(+0)、实机未验、完整准入/具名枪/Steam缺证保。[专题](weaknet-beam-lease-20261112.md)。

#473 r2仅维护四测试闭包后重跑原三编译失败正控：Cookie80/Hero1434/Chest137均compile/test/outer0、0fail，warning26/15/31，前后30staged无变化。独立修补/原文核completed；r1FAILED保，r1六成功/full/static/Boss/NumberTwo按未变输入复用不冒重跑，产品src段未变。真实W已应用至PR864后C并保原478祖先，当前166e53e0新完整460源/100warning/0diag、badge42/0+wiring5/0.263.0各一次通过；当前原文独立核confirmed，应用/完整复用在该核unverifiable保（主控实际机械核另记，不冒全独立亲验）。5/5(+0)、实机未验。[r2](evidence-ghost473-20261112/staged-r2/verification.md)。

#848原PR855已通过PR861合入并关票，保3/3(+0)、实机未验。当前cf5d999e完整458源/100warning/0diag、110Check0FAIL与分立限定源码/原文核验完成；原负110/24和默认未跑/BLOCKED保。Add3-before-repair条件调用残差另#860 0/3，未执行/未修、自动baseline补偿缺证，不借110通过或关父#9。[专题](weaknet-goop-removal-order-20261112.md)。

#473原PR478已在独立W正常融合已接受PR854，29文件暂存，未应用/合入当前main。r1非编辑完整460源/100warning/0diag、探索6+6内存负控/地图2+7/S2六文本测试、Boss78/0、NumberTwo62/0（common54）通过；Cookie/Hero/Chest三切片compile1、runtime未达、缺test.log，整轮FAILED保。锚点/专用复活/wire次序限定静态核完成，三切片失败归因及探索/地图另核，不把完整编译代全部切片或旧5/5功能实机验收。票面5/5(+0)首轮failed已回读；无实机/部署/WINDOW，原清理BLOCKED保。[当前原文](evidence-ghost473-20261112/staged-r1/result.json)。

#840当前`667edf25`基于PR850正常融合原847，Session/两个测试与原交付同。非编辑full458源/0diag/100warnings及50Check/0失败，模型33warning，compile/test0/无超时、两child/outer0，前后HEAD/status不变，各一次。源码与原始结果分别限定独立confirmed；首次源码身份缺证unverifiable保，main补既有交接后解除、未重复调查。只当前mySlot0合法分配更新waiter wire/slot，不Begin/续期限/清native失败；非终生first、Reject再Assign完整序列缺证保，原r1缺Core/test未跑及r2负50/12级联不重跑。3/3(+0)、未真实UDP/Unity/host接Ready/WINDOW，原生/布局/包形状/dispatcher/transport是stub，已PR854合入并关#840/原847，不关#7/#12/重写#815。重复compile/test日志及旧#837 DLL退役，保当前#840/回退#841与Git原文。[专题](weaknet-floor-assignment-20261112.md)。

#841受检`1cfb714b`基于PR846正常融合原845，Playout字段/Reset/RenderTime及两新增测试同原候选。非编辑full458源/0diag/100warning、聚焦14828/0与原28/0，compile/test0/无超时，编译stdout/3stderr空；suite仅一次。源码与当前raw分别限定confirmed，完整后置冻结仍partial/unverifiable；main写源码报告使后验全树dirty/exit1保partial，main核实际src/tests/tools/build输入空diff与生成slice/exe不存在，不重跑。started游标单调不等任意新增history后位置无回拉，原152重复queryFAIL只旧来源；3/3(+0)，未真实Pump/SDK/Unity/Steam/像素/WINDOW，已PR850合入并关#841/原845，不关#8/重写#366。四份重复stream日志/旧#830 DLL退役，保当前#841/回退#837与Git原文。[专题](weaknet-playout-monotonic-20261112.md)。

#837当前`5526b194`基于PR844正常融合原843，四产品/测试与原交付同。非编辑full458源/0diag/100warning、62Check/0失败、22CS0649中文raw乱码保；两child/outer0，无超时各一次。源码与当前执行原文分别限定confirmed；后置只读foreach命令语法失败后改只读核成功、suite未重跑。稳定0.2s快照/已有self-row漂移强补发/暂拒状态保留，0.25s上行与普通同值去重保。初始SDK接受却全丢而host缺自槽未修，matching快照非完整uplink→host网络链；原62/31级联只旧来源、不重复，旧checker BLOCKED保；3/3(+0)，未Unity/Steam/原生属性/奖励/WINDOW，已PR846合入并关#837/原843、不关#8/#10；重复compile/test日志/旧#829 DLL退役，保当前#837/回退#830与Git原文。[专题](weaknet-stats-convergence-20261112.md)。

#830受检`a1f4f155`基于PR842正常融合原838，Currency四行仅对缓存Accepted/CommitSeq=0且记录CoinId有terminal复发当前revision撤除。独立full458源/0diag/100warnings、coin101/0，26warning，child/outer0、无超时；源码及当前原始记录/接受门分别限定confirmed。终态记录cut后可回收，须缓存/terminal仍保留、claimant继续重试和恢复包到达；native已领取是边界假设，namespace/stamp/transport/wallet/flight为stub。旧修前第25FAIL早停/后续未跑、原checker BLOCKED保，非当前重跑；full警告全文已自清仅摘要、Git/物理清理按各来源。3/3(+0)，已PR844合入并关本票/原838，不关#10/重写#769；重复compile/result日志及旧#828 DLL退役，保当前#830/回退#829与Git证据；未实机/Steam/native credit/WINDOW。[专题](weaknet-meta-removal-20261112.md)。

#829候选`0039ae5b`基于PR839正常merge原835，实际放宽!SourceClock.Legacy负drift接收门，非模型仅本fixture场景，原“仅非模型实现”已反驳撤回。独立full458源/0diag/100warnings、CLR28/0，四场景lastSeq64/advancing48、hold0/184/0/184。源码及当前raw/接受门分别限定confirmed；TRACE accepted只投递计数，模型/warn:0且compile.log实际不存在、不补造；full警告全文已入口退役，Git终态只checker/main来源。原db5负28/10、后四依赖失败/旧checker BLOCKED保，非本轮重跑。3/3(+0)，未model-eligible/负向源钟跳变/真实Steam/实机/WINDOW，已PR842合入并关本票/原835，不关#8/#23。重复test.log/旧#826 DLL退役，保当前#829/回退#828及Git证据。[专题](weaknet-shot-delay-20261112.md)。

#828候选`ac3d889e`基于PR836正常merge原834，Legacy按逐消息Delivery四模式翻译，保probe旧NoNagle；undefined Delivery新增bad-delivery拒发。独立full458源/0diag/100warning、adapter80/0/R13失败0，四内compile/test0/无超时，23/22条CS0649。源码/当前raw接受门及R13维护分别限定confirmed，Git终态只checker/main来源，未在归档独证、不补回执。原db5负42PASS/38FAIL及R13未跑仅旧来源，非当前重跑。3/3(+0)，未实际Steam/Nagle/HOL/实机/WINDOW，已PR839合入关#828/原834、不关#8。五重复adapter/R13日志/旧#469 DLL退役，保当前#828/回退#826与Git完整证据。[专题](weaknet-legacy-delivery-20261112.md)。

#826候选`f5f93d5c`基于PR833正常merge原832，产品4行复制frame/拒pending旧重复seq。当前独立full458源/0diag/100warnings，6例314Check/0失败、compile/test0、四CS0649；真实stdout完整保，源码及当前raw分别限定confirmed。旧508负控6例4FAIL/112checks只原来源，ordering/TTL前置frame遮挡限制保，不冒当前重跑。3/3(+0)、未Unity/tk2d实机/Steam/弱网/WINDOW，不改#196旧验收，已PR836合入关#826/原832。本轮重复Transcript/空模型目录/旧#470 DLL退役，保当前#826/回退#469及Git完整证据，peer旧输入由原会话管理。[专题](weak-network-audit-20261112.md#826当前整合)。

#466/S0原PR468与#469/S2原PR471融合当前PR831，保NumberTwo/救援接线。r1`3a1ad09a`完整458源/100warning/0diag、源码6正/六内存单負各1FAIL成立；NumberTwo缺复活依赖compile1六错误、CLR未跑，整轮FAILED保，执行者外层exit引用瑕疵不代child记录。独立归因后只补fixture枚举/字段，r2`60bbf2fc`编译0/62项0失败（含common54）、4warning。文档范围/输入源码原生签名/单文件修正/分轮raw分别限定confirmed；full与源码仅r1未变输入来源复用。S0保11/11(+0)仅设计、S2保4/4(+0)仅静态/构建；未真实输入/Harmony/飞船/HUD/实机，已PR833合入关#466/#469及原468/471，不代整个幽灵完成。两轮NumberTwo重复日志/旧#629 DLL退役；保r1 FAILED/r2 Git原文、当前#469/回退#470，local/旧拒绝不动。[专题](issue469-ghost-input-20261105.md)。

#470候选`0ab43ee6`基于PR827，原PR472正常merge，15行限定老者前缀/三测试与原be1相同，旧摘要冲突保现行。独立full457源/0diagnostic/100warnings及NPC96/0，两child0；源码/81+15结构和原始接受合同分别限定confirmed。full警告仅builder计数，原始明细scratch已自清；NPC一条CS0649。Event→Finish顺序只源码证，模型查最终值；非实际Harmony/FSM/UI/正常放置/赠礼/存档。原N1未验保2/3(+0)，已PR831合入并关#470/原472。NPC生成副本/重复raw及旧#555 DLL退役，保当前#470/回退#629与Git完整证据，local/旧拒绝不碰。[专题](content-ownership-c-20261105.md#470当前接收)。

#629候选`4792d5e2`基于PR825，保原PR631祖先。旧列表无UI出口经第二独立核确认，修后只接原生ShowInfoBox，不改付款条件/free与3/发车/版本。独立full457源/100warning/0错误，付款54/0，两负各完整54且compile0/run1、26/8FAIL；Cecil22/0保两UNVERIFIABLE且外部期望255/262/0.262.0，前厅60/69/14与六CLI退出0。源码/夹具维护/原始接受契约分别限定confirmed，未实机/付款/持久化/像素；FoyerBossRushTests与旧hash尾未跑。原r1/r2失败和N1/N2未验保，2/4(+0)，已PR827合入并关#629/原631。五输入/付款及IL编译副本/重复raw、旧#655 DLL已退役；保当前#629/回退#555和Git完整证据，local/旧拒绝不碰。[专题](content-ownership-b-20261106.md#629当前接收)。

#555当前`2652963d`基于PR824，保原PR556祖先；水kind15避开CursePot13/Torch14、compat262/wire255。完整457源/100warning/0错误，水109/0+四负93/6、109/3、104/5、109/1；火把87/0+五负58/6、74/9、87/2、87/1、87/1；全部负compile0/run1/unexpected0。诅咒罐75/0，opcode196可达/policy reasons0（92delta/1unclassified保）、版本10、角标42/0+5。核心产品/夹具维护和原始执行/接受契约分别限定独立confirmed；Cecil仅IL局部事实，不冒真实奖励/全接收链；原S1/S2保2/4(+0)、实机R1/R2未验，已PR825合入并关#555/原556，旧失败不洗。14输入快照、水/火把编译副本/重复raw与旧#815 DLL已退役；保Git完整证据、当前#555/回退#655和原结果，local/旧拒绝不动。

#655当前`566d9e68`正常merge原PR658、基线PR823，产品仅Floors14行UI，保原Interact/恢复挑战/261。独立完整455源/100warning/0错误，CLR22/0及七compile0/test1指定FAIL，只读Cecil12/0，三个child0；负控首FAIL即止、不冒22全跑。当前原始结果/接受条件及产品控制流/测试结构分别限定confirmed，已PR824合入并关#655/原658；原389源及N1/N2缺证不洗，2/4(+0)，未实机/存档/部署/WINDOW。[专题](content-ownership-b-20261106.md#655当前接收)。

#815当前`2d0dec81`正常merge原PR820、基线PR822：独立完整455源/63资源/18引用/compiler0、100warning/0diagnostic；current41/0、固定旧Hello37PASS/4预登记FAIL，compile0/0、run0/1，四过程完整无超时。当前25/旧26条warning原文乱码保。十行谓词/直接流程与完整raw/接受契约分别限定confirmed；full警告数、前后Git与清理仅相应runner/主控来源，不冒全面静审或清理实况。旧对照只替换Hello，人工mask0不证明任意后层可达性。3/3(+0)，已PR823合入并关#815/原820，未实机/真实握手/WINDOW；原工具阻断保。退役八份重复准入compile/run日志及旧#700 DLL，保Git完整raw/result、原owner/aggregate及当前#815/前版#706 DLL，local/旧拒绝不碰。[专题](first-load-admission-20261112.md)。

#818原PR819正常merge当前PR821后`7ec96d86`，纯根开发说明导航及轻量记录；原独立目标/限定diff与文本/raw成功路径检查按根入口/目标/AGENTS不变输入复用，主控当前目标存在/diffcheck0，未重跑产品。已PR822合入并关#818/原819，2/2(+0)，数字退出0仅checker报告、原raw无字段，不声称实机或真实消费者影响。

#706当前`a6ad67ad`十路径468增20删，正常merge原PR708保已接受Glass/Ammo/Peace-YV。首轮full455/100warning和六AST20/18/15/13/13/12成立，但事务compile0/test1/178项1FAIL（Glass隔离Case），整体FAILED；原r1负控未跑。独立确认本地Glass粒子误期望和非法非成功flags，仅fixture5+/3-修后fa47：r2正178/0，七首次负控compile0/test1/178summary及指定FAIL，失败7/3/6/5/2/2/4。源码/修补及r2完整raw有限confirmed；固定脚本机制/outer0/clean仅main/checker、七快照纯度未静审，full/六AST不变输入复用而非r2重跑。1/4(+0)，已PR821合入并关#706/原708，原失败/缺证保，未实机。[专题](standard-shrine-feedback-20261112.md)。

#700当前`33550a98`基于PR816及当前文档ee955，原PR704正常merge保祖先；七路径379增5删、产品11增1删。独立full455/100warning、事务172/0及AST18/15/13/13/12完成；七预制单改负控compile0/test1/172summary、具名FAIL齐，失败5/7/3/1/4/3/20，非单红。产品/五Case语义限定STATIC confirmed；raw/新AST/真实缓存投影与固定172接受门另核confirmed；初缺负控partial保，七快照变异纯度只main来源，物理清理仅执行回执，不冒全产品正确。原28AST变体/基线CLR未跑，已PR817合入并关#700/原704，保1/4(+0)、S2/R1/R2缺证，未实机。七负控源码副本/八model重复raw/临时full-verifier包/旧Ammo DLL已退役，保Git轻量原文与原结果、当前/前版#810 DLL，local/旧拒绝不碰。[专题](reusable-shrine-feedback-20261112.md)。

#810当前`c1b95b15`基于PR814/main bb55，正常merge原PR813，产品仅85删；独立full455/100warning、前厅60/69/14及六compile/test exit0，诊断正207/0、固定旧207/48、no-log207/45，compile0/test0–1–1。当前删除/接口、完整raw及正常输出接受契约分别限定核完。原raw核预算partial保，窄核补缺；旧解析器忽略畸形附加SUMMARY的构造边界另独立确认，不在已亲读本轮raw中，未增guard或原票验收。3/3(+0)，原outer1/缺证保，已经PR816合入并关闭#810/原813，未实机/真实LAN/外Mod/性能/旧hash尾。完成后退役四份重复fixture raw和旧UDP DLL，保Git完整轻量raw、原结果及当前/回退，旧路径不保证重放；local/旧拒绝不动。[专题](foyer-orphan-controls-20261112.md)。

#693当前`4fcf14fb`基于PR812/261，原PR696正常merge保祖先，产品仅11增1删。独立full455/102、事务167/0（原163+4Ammo）、AST15/13/13/12完成；十预制负控compile0/test1/167summary及具名FAIL，失败3/2/1/2/3/5/3/3/2/2。产品/四用例移植及原始结果、实际cacheAST宏接线分别限定confirmed，十快照单改仅main声明。主控doc使执行后wholeWT不clean但输入src/tests未改，不冒clean或重跑。保1/4(+0)、S2基线CLR/23AST与R1/R2缺证，未实机，旧缓存/保护拒绝不洗。[专题](ammo-shrine-feedback-20261112.md)。

#806原PR809正常融合261/Glass受检`3c43e123`：独立full455源/102warning、UDP当前54/0及fixedold54/9（oldclient24/9/test1、其余0），两compile0/十SUMMARY/精确FAIL成立。当前两行source及原始回执解释分别限定confirmed；初缺当前diff/unverifiable保。PR811后ba206147正常融合，仅Glassfixture/doc变化，src及专用UDP/构建输入空diff，限定复用不冒重跑。3/3(+0)仅原离线，旧hash未跑、完整Dispatcher/握手/真实Steam/实机未验，不关父表。[专题](udp-recovery-handle-20261112.md)。

#682/#685玻璃同轴候选`814e66ff`基于PR808/261，原PR684/687正常merge保祖先且保#677。完整455源编译0/102warning、四产品事务fixture163项/0失败、Prayer13/audio13/shatter12 AST通过；21主控预制单改负控均compile0/test1/163summary及具名FAIL。原始结果解释限定独立confirmed；源审另发现旧fixture绕真实null身体缓存，窄独立核确认模型差异、原生可达性unverifiable，不加产品guard。仅两测试文件b28e9df0补真实缓存AST与替换恢复，修后正163/0、五负2/4/1/2/1均compile0/test1；修正/正控raw独立confirmed，五负仅checker汇总来源，不冒逐raw核；原S2基线/父hash与R1/R2缺证，保两票1/4(+0)，未实机。重复负控源已限定退役，原raw/轻量生成说明与Git候选保，旧保护拒绝/local不碰。[专题](glass-shrine-feedback-20261112.md)。

- 基线 `b7632247`，整合 PR [#715](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/715)，合并提交 `accddd9b`。
- 2026-11-11 实时 API：开放 Issue **179**、PR **100**；起始为179/134。关闭PR不等于产品验收率上升。
- 已关闭13个head原已在main的PR：#627 #632 #633 #635 #636 #641 #644 #645 #648 #649 #652 #657 #659。Gitea为closed、merged=false；实际提交已在main，不伪造平台merge标记。
- PR715保留20个原分支提交：#416 #422 #428 #439 #445 #455 #463 #489 #702 #523 #549 #578 #586 #589 #594 #602 #606 #656 #675 #691。原PR现已关闭并说明经715整合，分支保留。
- PR #600作为已撤回产品补丁的纠错报告行政关闭，未合入；Issue #598仍open、0/3。原先“保持open”是历史处置，本轮明确更改行政状态，不当验收。
- 20张关联产品Issue和#598的正文及短评论已回写、回读，本轮均+0；未关闭产品Issue。#485/#673分别区分历史文字验收2/4、1/4与当前实际空框0/4，不替补勾选、不撤回历史结论。#473空框属于历史代码块，先前矛盾推断已反驳，票面不改。

## 执行证据与限制

此前主代理在专用整合树执行，不属于独立checker证据：

- `build_and_run.ps1 -BuildOnly`：exit=0、0错误、73警告，`BUILD-OK NOT-DEPLOYED`。最后产品编译对应`83bbcba8`，其后至合并提交没有产品源码变化，只有测试/文档调整；未另跑原生。
- 固定PS7、`-NoProfile -NonInteractive`成对脚本：以`b7632247`为baseline，92个相关PowerShell入口结果为47两侧通过、12候选新增通过、32两侧失败、1候选新增编译失败（ArcProjectile测试桩缺失）。**这轮本身不是全绿。**
- 后续`3e372e5a`补ArcProjectile桩，单跑`test_projectile_creation.ps1 -Out <fresh build child>`：exit=0、36检查、0失败。没有因此把整套92项重写成全部通过；32项baseline失败仍在。
- 先前两项测试对齐：恢复切片补当前CaptureRecoveryChallengeMode依赖；结算去除固定151协议号条件但保留布局检查。对应70/39个离线检查通过。
- Python静态入口：召唤3、钥匙3（条件字符串对齐后）、个人选枪7、挑战揭示6、Coolness源码合同通过。RemoteShoot补当前Summon/Keybullet桩后10项通过。挑战神龛33项通过，缺hook负控29失败是预期拒绝，原生IL只读12项通过。假目标/源码检查不能替代真实游戏。
- Cecil只读原版程序集：GetFleePoint有3处BraveBehaviour.specRigidbody getter；房间奖励两处GetStatValue前紧邻ldc.i4.4；两个迭代器Register/Clear分别2/2与1/1。这是匹配点检查，不是原生Harmony运行验收。
- 四组独立静态核验给出了限定confirmed、refuted与unverifiable，**不是全量通过**：迭代器与部分IL疑问后由主代理只读补查；群组g4对Reconnect hunk的原概括被反驳（实际是readiness临时剥离/恢复原生输入锁）。Arc完整退休路径、更多运行期副作用等未全证。

### 独立执行检查：旧BLOCKED保留，后续限定检查完成

最初wf-checker因developer层定义强制哈希/manifest，与项目规则冲突，仅只读脚本，**没有执行命令**。此旧BLOCKED不改写，没有改代理配置或补造通过。

随后由独立通用代理只承担执行，使用主控固定`check_715.ps1`，实际文档tip `b0778c6a`，产品/测试与PR715合并提交相同。15条命令各一次，整体exit1：编译及恢复70/结算39/弹丸创建36/静态接线/RemoteShoot10/只读IL通过；Arc退休编译CS0101（两个同名ArcProjectile桩）；神龛因TEMP必须直接子目录而未运行；全树diff包含两文档更新，不是产品源码差异。日志在`build/pr715-independent-check/`，原`checks.json`含脚本固定的产品提交，实际doc-tip另由`candidate.log`标明。

确认重复桩后，`243bf932`仅把通用Arc空桩移到完整夹具文件末尾，避开退休测试的共享前缀切片，不改产品或断言。执行方在此commit各重跑一次：Arc退休7/0、弹丸创建36/0、scorch AST7/0、神龛改正确直接TEMP子目录后33/0、缺hook负控29项预期失败、原生IL12/0，四条exit均0。旧失败及参数阻塞保留；新结果写`*-r2.log`，不把原15项结果改成全绿，未重跑92项全套。scorch仅AST、神龛仅假目标真实Harmony；均不是游戏实机验收。

### 仓库安全检查

最初推送仅检查部分新提交和最终树，未完整覆盖引入历史。2026-11-11通过现役`tools/gitea_sync.py.check_tree`补查`b7632247..accddd9b`全部48提交，全部通过。明确记为**合并后审计**，不伪称当时已逐提交预检。后续待推提交必须在推送前逐一检查。

## 未合候选与下一步

PR #538 #552 #571 #582 #597 #678曾在整合试验中导致旧离线夹具编译/源码断言失败，已从最终候选排除；这不等于已经证明产品有缺陷。不得原样重复整批试验，下一轮定位兼容依赖并修复对应夹具。

PR #666 #669 #684 #687 #696 #704 #708单独对旧main无冲突，但与同批候选修改同文件发生冲突；继续按语义逐项整合，不能按mergeable标记一键吞并。其余叠放链与协议变更先核真实依赖，不按标题重复协议号直接判运行缺陷。

## 清理与保留

- `etgm-integ-1110`保留作当前合法候选/文档交付树；`etgm-base-1110`的baseline提交仍可由Git取得。
- 两树337个本轮build子项已核绝对路径、无重解析/消费者、无tracked build后删除；保当前DLL与独立检查/Arc修补的最小日志。后续检查新生成物另按真实依赖收尾。TEMP删除此前收到保护拒绝，本轮不换工具重试该范围。
- 两树local含本轮生成物和历史tracked输入，只能走`tools/prune_local.ps1`；该入口仍需已取消的SHA参数，清理记BLOCKED，不通过删除整个worktree绕过。
- 因误解会话Goal而创建的干净`etgm-goal-1111`已核无变更/消费者后移除；没有修改NEXT_GOAL.md。
- 主检出的原有`native-summary.json`改动及历史untracked不属于本批，不提交、不覆盖。主检出仍落后remote；不得声称所有本地工作树已同步。

未启动游戏、未正式部署、未发行；未用WINDOW，不登记或倒填N/T。
