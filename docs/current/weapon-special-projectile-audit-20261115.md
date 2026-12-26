# 武器特殊弹幕审计

2026-11-22 [#1378](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1378)：`0x15` 终态描述符接受合法敌人 ID 0，仍拒零目录 ID；wire255布局与目录协商不变。真实方法切片请求/目录收发/模板解析候选10/0，`588749ec`同夹具9/10且仅零 ID 失败；双侧编译成功，完整551源编译0错99警告。独核确认旧compat335端仍拒ID0，须patched peers互通，下次发行升compat；本PR不发版。未实机、未用WINDOW，旧R4哈希门未执行。临时生成物已清，最小日志结果保留。

2026-11-20 [近战专项](melee-audit-20261120.md)：#1322–#1327已PR1328合关，修剑弧/相位、清弹、反射引用与编码、旋转刀伤害、拳套来源；547源编译、限定正负控与独核完成。满星击杀modifier、413/Katana可达性和原生边界保留，实机未验，不改本专题旧验收。

2026-11-19 #1159 274 湮灭来源已源码实现并通过限定离线正负控：入口捕获 `MatterAntimatterProjectileModifier` 的本地 `projectile`，`DieInAir` 后两处 `Explode` 仍走既有 flag 4 宿主裁决；真实 Unity/Steam/双端未验，详见[专题](issue1159-matter-antimatter-20261119.md)。2026-11-16 #1158复核已PR1160合入并发315，累计范围见[说明](RELEASE-v0.315.0.md)，真实下载双包391项通过。BigShotgun真实客机传输来源19/0、旧11目标失败；慢速中继/ACK/binding初版26/0被回压/身份晚到反例否定，返修主组合55/0，独立四场景4/0并静核接受。原生反射等既有缺口保留。[证据](evidence-release315-20261116/verification.md)保旧失败、3/4、2/4及清理BLOCKED，不代全量验收。

2026-11-15，起点 `56237532`（284源码，wire255/compat284）。用户本次目标是通读项目，排查并修复武器特殊弹幕同步的错误、不一致、低效和废弃路径。本专题是持续审计台账，四项修复不代表全量审计结束。不做实机、部署或发行；未用WINDOW，无N/T采样。

本批[PR #998](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/998)已合入main并按用户口径关四票：#667为2/4（+2，R1/R2未验），#987/#988/#990各3/3（+3，仅限定源码/离线）。最终组合含并行NPC变更，已另做完整编译通过；父#23/#373仍开放，全量Goal继续。

第二批基线`a638272f`：#1000已PR1008合关3/3，9场景0失败、修前7失败，源审和完整编译通过；正文残留旧PR/进度/未勾选已纠正，本次+0。#1005原生先死亡池状态恢复与#1007独立爆炸几何均经PR1019合入main并各3/3关票，仅限定源码/离线；最终组合489源完整编译0错误、102警告，源码compat285/plugin0.285.0、wire255，未发行。#1015切换/末发模板已关联隔离候选，尚未验收。

#1022空火箭表列表快照已四个Count条件窄修，实际Tick/终态/落地19/0、独核与完整编译通过，已PR1024合关2/2；无实机GC/FPS收益数据。#1015已PR1031合关3/3，统一0x30两处枪弹描述、0x77/0x79及共享缓存：DB main→alternate→每模块final，普通变体尾加finalProjectile；保bank0/override3、普通原下标、空槽/重复引用。正控93/0、修前44行为失败+1版本差异、四组回归及完整编译通过。

#1028/#1029/#1030已共同PR1033合入`ae412261`并各3/3关闭：租约12/0、修前8指定失败；分类73/0、修前23断言失败；追踪10/0、NoHook三个指定失败，独核完成。整合并行Ark/Turbo后490源完整编译0错误/102警告，现源码287（Ark升级），发行/安装不动。源码已合入、实机未验；Planet597子粒子不在本次验收，条件性判重不能直接宣称正常玩法已坏。

#1036铲子退休协程已一行改为观察entry.holder；实际IEnumerator当前7/0、真实基线仅切枪/容量两项失败，独核与490源完整编译0错误/102警告完成，已PR1039合入`7727cfbf`、2/2关票，实机未验。无GC/FPS收益实测。

#1038/#1041/#1042已共同PR1044合入`a472fd9d`并按限定3/3、2/2、2/2关闭。保并行NPC及捷径后候选`de7cada4`为compat290/plugin0.290.0。LifeOrb实际ClearSoul捕获/现有队列/footer片段/消费者10场景通过，OldRelease变异精确8指定失败；装填去重28/0、真基线5失败，受改batch73/0、真基线23失败；反射预算71/0、真基线3失败，另7项AST接线单列。独核及492源完整编译0错误/102警告完成，源码已合入、实机未验。首次LifeOrb缺System引用编译失败、反射旧坏包用例将版本改成合法255的失败保留；修正后另跑，详细边界见证据。

#1041保持kind独立、已接纳同seq修订首次另一bit、fire gate与placed reload-op。夹具以人为payload marker接纳修订；真实PosePayloadHash不含weapon footer，仅改bit/op的同seq包不会成为接受修订，不冒完整收包证据。#1042仅finally Clear复用容器，保快照列表、每peer预算分配及嵌套预算；现役runner移除旧文件hash断言，TEMP生成物已清，无GC/FPS收益测量。

#1048/#1050/#1051已PR1053合入`027dd549`，各3/3关票，仅限定源码/离线验收。反射真实Request→Suspend→0x30→Applied当前8/0，真基线4指定失败；双持完整footer/装填调度25/0，真基线9指定失败；本地活弹接纳production159/0＋model16/0，真基线production六指定失败。独立静核接受，最终组合`b75d9f33`保NPC后compat291/plugin0.291.0、wire255，494源完整编译0错误/102警告。Presentation依赖和旧灰tint断言修正后另记104/0，旧失败保留；#1051收紧判据只读复核原日志，未重跑。源码已合入、实机未验，未部署/发行，全量审计继续。

基线`f46321dd`的#1060真实蓄力倍率/临时模块List、#1061运行时剑反射资格已PR1062合入`c33f8027`，各3/3关闭。保并行个人奖励main294，本批compat295/plugin0.295.0、wire255；stats108B/快照104B每行，0x30仍52B。#1060候选23/0，真基线七布局＋五消费者指定失败；Presentation104/0，StatsConvergence62/0。#1061当前20/0（含原1048八项）、真基线精确八Sword失败/十二过，AST9项单列。独核及最终`a9d1145a`完整497源编译0错误/102警告完成；源码已合入、实机未验，原生/模型及首样本边界见证据。274 override正常资源反例已闭合，方案尚未实施，不建仅发现的票。

基线`a25bc9bf`的#1068钻头选敌、#1069中继接纳/首末态已PR1070合入`978fa53e`，各3/3关闭，保监牢主线后compat297/plugin0.297.0。Bore16/0、真基线七指定失败/九过、Homing10/0；relay production178/0＋model16/0，真基线八指定失败，NoRecordFilter变异唯一指定失败，独核及最终499源编译完成。TerminalReplay0x10保持52B，分姿态/结束头，未birth原目标在原0.75秒期限内先末态；不保证下游呈现，End-first/未知首terminal保持。旧Admission入口已归Relay并退役过期断言，原P1静态发现与变异证据分开。源码已合入、实机未验，钻头眩晕/爆炸及未birth恢复积压另待修。

## 本轮修复范围

后续 #3576：生命宝珠的另一实例停用时，手中满魂枪曾丢失联机储魂标志。现保留当前满魂枪的标志，释放、卸下仍由原钩子处理。离线显示夹具修复 MaxPeers 依赖后旧基线复现，修复后 23 项、BuildOnly、Core 11 项通过。实机未验，未用 WINDOW。

#1144 / PR1145已合入e420d3ca，关票保持3/4：601 Big Shotgun客机吸入以真实控制器reload 2.2秒/半径8/11目标，客户端复用kind18事务提交目标与隐藏原生copy，宿主重查楼层/实际GUID/原房间/原点/半径后真实`EraseFromExistence(true)`，仅Applied ACK启动原0.5秒iterator并补原枪弹药；拒绝/超时/清理销毁copy不补弹。表现层以50ms采样原生copy的实际sprite/姿态/偏移，88B `0x6E`线协议经世界信封转发。权威夹具44/44、真基线`fe17b23f`31精确失败/13过、0 error；线协议夹具6/6；521源/73PNG/18引用完整编译0错误/103警告。成功/拒绝/超时/清理四路径材质释放有夹具断言。终审无新增BLOCKER/MAJOR；表现层远端对象/End/空帧仍仅静态审查，未被独立夹具运行；环境相邻runner因目录owner校验保持BLOCKED，`test_weapon_presentation.ps1`因既有`PastSceneWire`缺失引用未跑。实机/Unity/像素/真实Steam未验，未用WINDOW。[证据](evidence-weapon-special-20261115/big-shotgun-1144.md)。

#1142 / PR1143从0bdd6c6c接续390强档一次范围伤害，已合入beb2badc并关票，限定源码/离线3/3（+3），实机未验。真实资源1.5秒/耗弹3/半径10，私有房间表漏副本与projectile来源不上报两缺口成立。产品1edea2ed只替真实MoveNext查询及伤害callback，0x20保持实际ModifiedDamage/类型与宿主inline/deferred原判据，不重复Boss倍率；保一帧yield/VFX/径向/DieInAir，compat312、32B/wire255。组合1bfddcbd主控专测30/0、真基线19精确失败/11通过、相邻链电24/相机18/爆炸22全过，516源编译0错误/103警告，产品/夹具分开独核接受。爆炸首轮边界缺IsNormalEnemy编译失败及作者旧失败保。真实径向Thunderstrike已有Owner/Shooter/捕获/ChainBullets，不重做；Mono仅只读IL、CLR不代Unity/像素/真实网络。[执行与边界](evidence-weapon-special-20261115/instant-effect-1142.md)。

#1104客机原生玩家爆炸直接伤害已由[PR1105](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1105)合入accfda63，3/3（+3）关闭，compat305/plugin0.305.0。三处实际调用绑定来源，ScopedNativeIterator延续，直接engaged/ApplyDamage调用边限定；snap0x80与EnemyHit0x04、inline/deferred保持实际爆炸参数且不加玩家Boss倍率。原夹具枚举偏差已修，r2当前22/0、真基线15指定失败；presence1331/0、height30/0、独核及最终503源编译完成。源码已合入、实机未验；Goop/击退/状态效果、真实HealthHaver副作用及已发run-scope跨层边界不冒修复。

#1112链反应与#1113持续口焰已由[PR1114](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1114)合入36ddf424，各3/3（+3）关闭。Chain仅替DoChain查询，真实命中回调18/0、真基线五指定失败；口焰当前28/0、真基线14失败、初版10失败，Presentation104/0。产品/夹具独核、相邻Homing10/Bore16/Spawn16零失败，保并行医生后最终505源编译完成（compat306）。维护补空安装依赖不代Chain行为。源码已合入、实机未验；390径向来源和595连续池为独立资源证据，不代像素或完整玩法。

#1115相机范围选敌已由[PR1116](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1116)合入fc7ee486，3/3（+3）关闭。产品1c90b0c1整合ac9ad032，仅替481/618的Move范围查询，保原ProcessEnemy。修后r2当前18/0、真00e8基线十指定失败；原异房目标超半径的P2已用半径内房界探针补齐，旧r1限制保留。四相邻套Homing10/Bore16/Spawn16/Chain18零失败、独核与保Ox后508源编译完成，main兼容307。源码已合入、实机未验，618慢速及整体玩法/视听仍未修，无新协议。

#1124链闪电直接敌人伤害已由[PR1125](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1125)合入5b95a13a，3/3（+3）关闭，compat308/plugin0.308.0/wire255。仅替真实ApplyLinearDamage敌人分支的engaged/ApplyDamage，实际modifier绑定本端归属；原生玩家分支、相交和冷却保留。32B EnemyHit的0x08区分链电来源，不补Boss倍率；普通0/爆炸4保持。当前24/0、真36dd基线十三指定失败，爆炸22/0、相机18/0，产品/夹具/维护独核与保Steam1119后的509源编译完成。源码已合入、实机未验；独立连线/材质/粒子未修，不称全链同步。

#1131独立连线网格已由[PR1132](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1132)合入b32db557，按源码合入口径关闭、实机未验，保持0/3（+0）。真实UpdateLinkToProjectile/ClearLink、显式part33、64B头与_BlackBullet/_EmissiveColorPower；原511源编译、mesh owner 22/0与变体94/0结果保留。[PR1140](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1140)专用夹具已合入adf8b505：最终候选25/0、真基线50f973a8精确16失败/9通过，组合main再核25/0。真实安装器、网格整类、36B信封与原生成员在CLR模型执行；Unity几何/资源材质/池/像素仍缺证，#1130重复票不代验收。

#1138 LifeOrb客机放魂已由[PR1139](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1139)合入0b51847e，按源码合入口径关闭、实机未验，保持0/3（+0）。真实HandleReloadPressed/ProcessEnemy、副本房间选敌、owner原点/原100严格边界、0x10单字节命中与ACK跳过累积；普通/0x04/0x08/#1038保持。[PR1141](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1141)夹具已合入f82037e0：最终ce3239f0实跑23/23 PASS、真基线f34f914b精确22失败+1 expected PASS，均0 error。真实安装器与ACK成员在CLR模型执行，HandleEnemyHitAck只承载原单行删除；宿主实际伤害副作用、Unity、像素、真实网络与切枪生命周期仍未验。合并两夹具后的adf8b505完整编译515源/63PNG/18引用，0错误/103警告；当前组合compat311/plugin0.311.0/wire255，正式271/发行0.284.0不动，未用WINDOW。执行与清理边界见[证据](evidence-weapon-special-20261115/fixture-delivery-20261116.md)。

基线`2fe41037`的#1089网格席位复用、#1090的198飞行派生弹选敌已由[PR1092](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1092)合入`94648ae8`，各3/3（+3，仅限定源码/离线）关闭。产品350ff173/960cc664整合a04a8009/3b221266，保Manuel后compat303/plugin0.303.0。Spawn16/0、真基线6指定失败、Homing10/0/Bore16/0；mesh22/0、真基线12指定失败、旧mesh2076/0及真实负控、shot136/0/model16/0、独核和最终501源编译完成。提取/编译r1–r4失败与r3清理BLOCKED保留；原生旧入口只源码维护，退役RuntimeSmoke不恢复。mesh中继保原射手binding、包长保持；源码已合入、实机未验/未用WINDOW/未部署发行。

基线`3e5a075d`的#1153 618/瞬时全房弹径向慢速双向事件已完成源码/离线实现：`0x23`/32B/`Event/ReliableNoNagle`，主机原生慢速广播、客机请求回传与其余客机中继、`(sourceSlot,enemyId)` wrap-aware seq 去重、客机收到答案按真实信封内层清重试、`ClearEnemies` 清层；客机按真实连接槽接受主机与其他客机来源，伪造槽位被拒。专用夹具19/19，旧Hook缺失负控精确失败，慢速组合44/0（清理BLOCKED保留），玩家弹丸136/0，协议10/10、opcode可达性通过，完整526源编译0错误/103警告。源码 compat314/plugin0.314.0/wire255；实机/Unity/网络/像素未验，不补 #1144 第3项。[证据](evidence-weapon-special-20261115/instant-slow-1153.md)。

基线`3333de2a`的#1077恢复期未birth目标积压与#1078真实蓄力枪口池身份已由[PR1080](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1080)合入`a9a33930`，各3/3（+3，仅限定源码/离线）关闭。保并行NPC/传送后compat301/plugin0.301.0；footer42B、pose91B、副手56保持，footprint74。恢复21/0与两项补强2/0及真负控，枪口47/0与真基线38指定失败、组合delta3/0、五套相邻回归、独核与最终501源编译完成。#1077只退休恢复中未birth receipt，保已birth End；#1078规范DB地址随同类批次传递并排除重放回采。初次地址误入PosePayloadHash已修正，排除完整footer；不扩同seq接纳。旧编译失败/原r1缺证另保，源码已合入、实机未验、未用WINDOW。

| Issue | 已确认根因 | 修复范围 | 验证状态 |
|---|---|---|---|
| [#667](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/667) | 328 Charge Shot的0x77裸精灵没有AfterImage消费者，原生依赖Projectile.OnDestruction的清理也不会执行 | 从实际prefab读取残影配置，按远端精灵姿态生成、衰减，统一退休停止生产并释放剩余影/材质 | 源审、离线35/0及六旧/两新变异成立；S1/S2有证，R1/R2仍未验 |
| [#987](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/987) | 网格24帧预算耗尽仍遍历整表，尾部饿死；变化签名遗漏RGBA并与编码精度不同 | 轮询兼顾帧/字节预算与无效项，变化识别对齐实际编码，保#849周期刷新 | 独核通过；12场景2076/0，修前60失败；清理BLOCKED保留 |
| [#988](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/988) | 终态按无用源采样时间分包挤占12包预算；广播到每个收件人都会扣共享预热 | 终态在原owner/目标域合批；模型记账每个已发送源版本一次 | 独核通过；production136/0、model16/0，修前7目标失败 |
| [#990](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/990) | 前面候选的同帧/同图集弱匹配遮住后面的真实模板名称 | 名称→同帧→图集分级搜索，每级先源枪后全库；单模块扫描不再创建临时List | 独核通过；11/0，修前7目标失败 |
| [#1000](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1000) | 主机发现顺序ID与客机排序ID不一致；首次终态资源新增不发布，定向流保旧游标 | 按Compare插入并统一发布，已有项直接返回，新增目录清定向游标 | 实际定义/目录/终态/模板解析9/0、修前7失败；完整编译0错误、102警告与独核通过 |
| [#1005](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1005) | live remote原生先死亡移除身份后，回池漏Stop/Restore；重借清掉未恢复列表 | 原生事件删身份前注销表现并恢复组件；原生Arc跳过额外OnDespawned，保正常网络退休 | 实际创建/订阅/死亡/池前缀/重借/退休10/0，修前10中5失败；独核及完整编译通过，旧r1编译失败保留 |
| [#1007](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1007) | 首次HitEffects几何不能代表真实Explode位置/法线；arm B固定12B容不下扩展 | 捕获Explode实参，44B独立几何驱动VFX/旋转/debris；仅12B复用scratch | 17场景155/0，修前143中52失败；独核及最终完整编译通过，实机未验 |

`tools/inspect_weapon_projectile_resources.py`只读取安装资源中的默认/rawVolley普通与蓄力绑定，不包含final/alternate或运行时协同。328大弹的AfterImage为0.05秒间隔、0.2秒寿命、0.05最小位移、浅绿RGBA、targetHeight=-2；390高低档弹名称不同但均为sprite241/collection2926577187181167723。高档另带InstantProjectileEffectModifier。相同帧不证明本体像素不同，#990证明模板身份选择错误。反编译文件与资源不入Git。

全DB只读扫描得到379把Gun、755条模块/变体绑定（重复资源可多次出现，非验收分母）。BlackHoleDoer对应169；CerebralBoreProjectile对应362/393/624/717；Helix对应230/274/612/708；InputGuided对应372/477/744；SpawnProjModifier同时启用complex与瞄敌字段对应198。InstantlyDamageAll对应481/618；本次范围未找到InstantDamageOneEnemy，不能将类存在直接说成可用原版枪触发。未扫描分支仍按范围声明保留。

另由独立只读审查核379把Gun的final/alternate/reload字段（不是以上工具已支持这些分支）：395/464实际IsTrickGun换弹会交换raw/alternate。旧DescribeGunShot从运行时Volley取下标，Resolve按DB默认Volley读且只检查非空，会把395 Hybrid_Magic_Wand_Projectile、464 Shellegun_Red_Beam错解为普通弹，使PlayerMeshes图集匹配失败；#1015已修复并用实际描述/网格消费者复现。候选仍不代表原生像素验收。

184 Lawgiver旧final目录缺失已由#1015修复：正常火弹现于来源枪名称首轮命中`template184/kind1/module1/variant1`，弹壳读184配置；独立资源/原生Owner setter IL复核后撤回“修后仍回退275丢弹壳”的当前缺陷结论。两弹本体/Trail/Exhaust同图集帧、184每发1枚而275无壳的资源事实保留；已有#1015夹具包含此路径，本次不重跑。6 Zorgun末发RPG/Grenade/CerebralBore都有普通绑定可按名称找到同资源，且自身无壳；撤回“末发必丢模板/弹壳”推断。91 H4MMER旧漏枚举仍能同图集恢复帧585，不能称本体消失，现final目录已补。28 Mailbox末发口焰已有Weapons独立通路。379把rawOptionalReloadVolley均空，alternate模块无Charged；运行时协同/DB外资源仍未排除。以上无实机/像素验收。

## 阅读覆盖及边界

| 链路 | 已读/核对 | 本轮边界 |
|---|---|---|
| 0x77捕获与身体 | PlayerShots的捕获、描述、编码/解码、绘制、结束及模型资格；原Projectile/ProjectileModule/Gun相关发射段 | 继续检查final/alternate、动态协同、派生弹和模板缓存；用户既定“超距”射程设计保留 |
| 生产/租约/路由 | PlayerShotProduction、PlayerShotLease全文；World/Mod/TransportPolicy对应封装、准入、分发和调度 | #1051本地与#1069 relay活弹补目标已合；恢复期未birth积压由#1077候选处理 |
| 0x79网格及持续枪表现 | PlayerMeshes、GunPresentation、GunChildPresentation全文；原TrailController、BasicBeamController、tk2dTiledSprite对应段 | #987限定发送语义；真实材质、光束效果、动态顶点数及并发压力不冒实机通过 |
| 武器脚注与VFX | Weapons的phase、描述符、charge、LifeOrb、开火/装填及调用关系 | 长文件其余段与跨事件关系尚未全部核完，不能标整文件已审 |
| 原生组件玩法 | Combat、ActiveEffects、Companions相关流程；CerebralBore/BlackHole/Helix/InputGuided/InstantDamageOneEnemy/SpawnProjModifier原生逻辑 | 以下候选需资源绑定、跨钩子反驳与实际方法离线复现 |
| 敌弹/火箭共用设施 | ProjectileDescriptor及Wire、ProjectileTemplateKey/Cache、ProjectilePooling/Presentation、Rockets/RocketSync八文件全文；Projectiles对应模板解析、创建、禁用恢复和两类退休分支 | 0x30/反射/陷阱的全部生命周期尚未通读；不将武器票修复扩大为所有敌弹已验 |

CodeGraph先查询安装目录现有索引，再以本工作树源码确认；该工作树无独立索引。游戏父目录AGENTS在当前安装位置不存在，采用用户提供规约与仓库AGENTS、PowerShell7禁profile。开场已fetch并分页读取开放票/里程碑，#373/#374/#667/#849正文与相关评论参与去重。

## 后续候选与待反驳点

这些是尚未交付的审计线索，不新增只有发现而没有修复PR的功能票，不把旧票缺证改成失败：

- 特殊选敌：CerebralBore已#1068合入，SpawnProjModifier自动瞄敌已#1090合入。InstantDamageOneEnemy实际正常枪绑定尚未找到，不凭类存在宣称可达；InstantlyDamageAll的481/618范围查询已有最小产品1c90b0c1待独核/集成，慢速权威仍未修。
- #1030普通Homing已仅替换ModifyVelocity查询，传真实m_projectile、按弹丸room/当前floor取replica，保原算法/host路径。实际593/45/6配置半径10/6/5、角速540/500/600只作输入证据；原Homing源码只临时参与CLR算法/Harmony验证，不是游戏程序集或实机轨迹验收。
- #1028实例→租约反向索引在SpawnManager/PrefabPool自然回池时解除，主动退休/驱逐先摘除再回池；#1029同类分批，装填op不变，以已接纳pose序号区分其后续fire批。均无实机收益或像素结论。
- 装填分支：550实际HoleVFX为无子对象的VFX_Shovel_Hole（pathId6680389880248643878），5帧/10fps/Once无帧事件、无killer，普通自动播放结束不回池，撤回自然结束→跨借用误收推断。切枪/容量退休后的池对象协程空转已由#1036收口，无性能收益实测。ReloadSceneEventFresh相同op超0.5秒再消费旧bit已闭合到逐帧render和至少3秒pose保鲜，归#1041；普通196实际reloadTime=0、RequiresActualReload=false、reload动画7帧/10fps，合法再次DoSpawn时非reload会递增op，不作为“同reload多按同op”的实机证据。#228失败/UNCOVERED保留。
- Planet597实际child启用fire10/reload20，冷却0.7秒，无reload volley，原Gun拒绝装填中继续开火。无有效收件人时真实队列可积8发，在reload中排4+4；但首次挂载有意抑制旧事件，尚未闭合“已有child持续有效、两批均应消费”的正常实例。保留同op同flags的条件性源码结论，不据此修改或新建功能票。
- LifeOrb595释放不能仅按新reload阶段推断：已reload期间再获魂后按键、满弹有魂时按键，原OnReloadPressed仍会释放。#1038候选捕获本地主手595的真实ClearSoul(false)，每次单独排入现有队列；每非fire样本取一个bit7 pulse，accepted pose水位在peer存活至namespace reset，旧reload推断/awaitClear已移除。最新level决定释放后的overhead，保包长/装填operation。丢包、渲染前覆盖及切枪丢弃仍按既有事件边界，不宣称可靠逐次送达；房间ApplyAction缺replica玩法另属未修范围。
- 玩家爆炸直接伤害现由#1104/PR1105限定合入，详见本轮范围；#1007仍仅hostProjectiles终态。replica HealthHaver.Awake已注册AllHealthHavers，未另造敌人列表或调用engaged setter。不在主机重跑整个Exploder；Goop/环境/视听与其他来源仍需独立闭合。393正常Charged实际Anvil，169本体无ExplosiveModifier，吞597才是间接链，不能称全部玩家爆炸已修。
- 活弹重连：#1051本地与#1069 relay补目标/首末态顺序已合，实际Hello/Drop/Bind/生产/收发离线正反控成立，Steam/物理网络仍模型。0x77 flags0x10显式TerminalReplay，仅新接受live record补目标；未知entry首见terminal保既有targets，无法重建历史在线名单。同Pump末态→End按原0.75秒窗口重放，End-first边界保持，不代表全部短命弹必达。恢复期未birth积压由#1077候选处理。
- 黑洞：原`BlackHoleDoer`跳过disabled AIActor；持续伤害的空来源和主机吸力执行是否有等效消费者需闭合，不能只放宽复制体AI检查。
- 601实际BigShotgunController已核enabled、半径8、装填2.2秒和11项TargetEnemies。原LateUpdate每帧reload选敌，ProcessEnemy启动0.5秒吸入并Erase，末尾GainAmmo1；现GunPresentation纯表现仅client观看slot0、每reload-op一次，从枪根按非严格半径筛选且不写Erase/弹药。客机权威擦除/确认补弹及真实copy表现已由#1144/PR1145实现并合入；表现层远端对象/End/空帧未独跑，不以现有吸入图像当完整玩法已验。
- 钻头爆炸与控制：直接伤害、`Exploder`的`#EXPLOSION`来源、附着眩晕/打断分属不同出口；正常命中请求只传伤害，击退方向/力度缺口也需独立复现。原生资源及合法触发还未全部查清。
- 玩家派生/同伴子弹的普通Owner继承已找到原生路径，不报“全部子弹丢Owner”。黑洞吞弹/Outer Limits、死亡召唤、完整反射链和所有特殊材质仍未覆盖。
- 旧#672为敌人Astral销毁音，仍未实现；不混入玩家328残影或用另一pop声音代替。
- #1000已用实际BuildEnemyDefinition/HandleEnemyRequest/目录收发/终态接收/ResolveEnemyTemplate贯通反例验证；手动补目录与再次owner请求不代完整dispatcher/removal/pending重试时序，详细边界见证据。
- #1005/#1007本轮离线修复范围见表；原生Candle/OldKing的dark fireball动画器资源只读证据保留，不能称实机下一帧像素已验。#664/#654原Launch/声/scorch有限结论保持。
- 冗余候选：RocketSync空集合快照已#1022窄修；SpawnManager非池Despawn已Destroy而调用方再次Destroy仍待核。kind3资源键当前空GUID也是接线疑点，但尚无不同owner同tuple对应不同prefab的实证。分别确认消费者与异常分支后再改，不做无依据的架构替换。
- 反射暂停误退休已#1048修复并完成真实调用链正反控；冻结沿最后有效世界采样，连续丢包超过0.75秒仍可能TTL退休，非精确授权瞬间像素。原生采纳缺口独核成立：脚本仍可改速度、原Shooter/碰撞例外/mask及AI伤害分类不变、旧距离继续累计。远端没有真实PlayerController；把Owner填主机玩家会串属性/回调，简单置null也会被移动、Silencer及碰撞当敌弹。修host mask还必须避免client已反射副本重复提伤害请求；旧adopted归属应在后续真实归属变化时终止。不能仅补几个调用宣称完整原生修复，不重跑ReflectBullet随机/缩放/回调或整剑伤害。
- 剑资格#1061已合：实际574 Wonderboy及Agunim真/假弹资源脚本对应成立，0x30 flags0x40传实际值，Apply与反射snapshot保位，false清旧对象状态。出生记录在Fire内已冻结，第一包可能早于赋值，后续采样才修正；不改模板/冻结首包，不冒首帧可反射。417/813消弹、Phantom不同脚本边界保留。
- 蓄力#1060已合：354 Military Training stat25乘1.2、328的0.6秒UsesVfx档为实际反例；现役stats已20项含25，charge消费者按所属slot倍率累计。ResolveChargedModule已移临时List，保空列表不fallback及第一合格优先，无GC/FPS实测；双持完整charge、首份stats前默认1和接收起点偏差保留。
- 网格材质反驳：121 Energy Cannon＋204正常可染色，原始材质EmissivePower约60.4/ColorPower39.9；0x79消费者复制当前sprite definition材质后换同属性shader，ColorPower有自然来源，不能因未传字段就说重置7。发光shader实读无BRIGHTNESS_CLAMP_ON变体；333＋204非发光shader ON仅做RGB/HSV往返，未闭合可见亮度差。713不同子sprite ColorPower线索依赖INACTIVE协同且本体EXCLUDED，不能强生充正常证据；107为Raiden，染色方法为空。无实机/像素结论，不据此建票或扩大为全部材质已验。
- 274 Matter/Antimatter实际rawVolley第0 SemiAutomatic、第1 Charged，1.5秒条目UsedProperties48含muzzle override而不含UsesVfx。正常蓄满释放的End分支第0返回false，第1实际选override。普通VFX_Matter_Antimatter_Muzzleflash动画1帧/18fps，override VFX_Crestfallen_Gun_Muzzleflash动画10帧/23fps；旧捕获分类Normal丢身份。#1078候选以规范地址(274,1,0)传递，当前枪与胶带来源按完整池配置固定首个等价项；274为All单组，多组随机选组与DB外资源不冒覆盖。湮灭来源已由 #1159 补入口捕获，真实双端仍缺证。
- 瞬时全房弹：481实际0.25秒Charged发Camera_Gun_Projectile；618仅1.5秒强档/耗弹5发Mega_Flash，弱档普通弹。两者Move调用弹丸房间ApplyActionToNearbyEnemies，私有activeEnemies不经过GetActiveEnemies。最小产品1c90b0c1仅替该Move调用并传真实this，复用当前room/floor replica，保原radius/实距/ProcessEnemy，已独核、夹具准备中。481初始无slow/stun，618有0倍率慢速1秒hold/0.5秒out；命中通道不携慢速，RadialSlowComposition仅host，不能称全部玩法同步。资源/源码只读，无实机。
- 198 Ashes of a Gunslinger普通module0/variant0的Boo_Projectile启用flight/complex/aimAtEnemies，母弹存活超过2秒时正常发1枚Boo_Small；协同135只把间隔乘0.33。Update直接读空原生房间表，Homing/Bore不能补。#1090/PR1092候选只替此查询、用已初始化p接现复制体候选，保随机/harmless规则、原空或重复break及Owner传递；不把母弹提前死亡算缺陷，不冒子弹伤害/像素结论。
- 0x79席位复用：显式离席释放slot后新participant从mesh1起，旧(slot,id) tombstone可挡到全局Clear；同身份恢复ACK104续ID不属此缺陷。#1089/PR1092候选复用playerShotOwners接纳/退休五表、按原射手binding封套中继；同时让mesh遵守已有恢复门租约退休语义，不只影响离席，不新增独立namespace系统。
- 扩展原生组件审查：29/330正常弹启用ChainLightning，AllEnemies由AIActor.Awake已注册但engaged与“Chain Lightning”伤害出口仍须核，独立生成LinkVFX不在现弹丸子层级/Trail捕获范围；不凭缺类名直接判全部链失效。390强档InstantProjectileEffectModifier有半径10的ApplyAction及“projectile”伤害、径向模块；539强档/541/616的KilledEnemiesBecomeProjectileModifier依赖真实killedEnemy，现确认命中回放仅见Punchout星与LifeOrb专用消费者。484退化、511控制器回调也需权威/原生副作用核对；资源绑定已读，尚待独立反驳和最小方案，不建仅发现票。
- 生产恢复：恢复未完成的已接纳peer身份有效且周期Hello保活，Due阻挡发送，结束条目可占满本地1024额度。#1077候选使初捕/local及relay补目标跳恢复门，扫描退休未birth目标；保accepted tuple以在门开后新live重建。已birth End/普通WouldBlock保留，原256扫描预算不变、非一帧全释放。普通离线8秒清目标，不能概称断网必永久积压；未新增TTL。

## 证据口径

实现、命令执行及静态核验分开。[本轮证据与失败/清理边界](evidence-weapon-special-20261115/verification.md)：融合488源/63资源/18引用完整编译0错误、102警告；离线夹具只替代Unity/资源/时钟/SDK边界，测试实际产品方法。修前负控必须实际运行失败，编译失败不算捕获产品错误。首轮工具/夹具失败原样保留，修正后另跑；#987拒绝目录未绕过删除。正式安装271保留。

#990独立静态核验已确认强度优先、charge顺序、池编号和beam排除保持原合同；同图集无名称的冷解析可能比以前多扫全库，不能将去掉临时List描述为FPS改善。现有模板缓存仍按枪ID/完整实例名/图集名，动态模块同键变更和缓存长期规模未解决。
