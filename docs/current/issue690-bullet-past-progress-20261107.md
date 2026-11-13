# Bullet原两参角色账与原世界旗（#690）

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各38/0，十八负控case及只读21/0，不补造stat50。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

日期：2026-11-07。B37逐项：角色1000**个人 / 回写各自存档**，world18006**全队共享 / 回写各自存档**；两项均**降级为现正常Ark团队胜利 / 对象不适用**。当前2/4（本轮+2），[actual draft PR697](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/697)；不因Cannon像素或胜利UI猜授固定Bullet。

## 原版确实是两参，不套其它Past

`decompiled/BulletPastRoomController.cs:356/:358/:360`普通TriggerBulletmanEnding仅ROOM_D执行两参SetCharacterSpecificFlag(KILLED_PAST,true)，`:361`才启动无writer的TriggerBulletmanEnding_CR。GSM`:475/:477`转本人m_sessionCharacter；与Guide/Robot三参固定角色不同，不能擅改为每端固定Bullet。GunonDeathController`:81–86`死亡尾段遍历PastRoom再原DeathAnimationComplete，原两控制器无stat50/world，不补+1或第二world。

原enemies_base_001 Gunon guid `39dca963ae2b4688b016089d926308ab`，AIActor -8798665976304022242/GO9007909677547743886，SetsFlagOnDeath1/Flag18006、角色on-death0/0；world由原AIActor.HandleRewards`:2983`发，原stat22不是50。真实finalscenario_bullet Dungeon -7531617861456978657 regenerate0/strip0。GSM`:503/:504/:508/:512`本人Primary/若Cultist则本人Secondary的服装副作用保留，不复制host历史或身份。wiki The_Bullet/Cannon/The_Past经Jina200实读；#114已接受表现及零本地1000写入历史保留，不重开/重跑/改绿。

## 基线与最小实现

14:40:52/56两freshmain0/EtG0，从main/origin fb92a9be建本人稀疏etgm-690-audit，read-tree初始化index3893，正常合自有父PR694/92217b72无冲突，保主线707围巾等及全部前Past。127开放PR实源232無占，已向适配会话通知拟号，不动其单例/Environment/Poof。

14:41:46 fresh门三产品**12增9删**：

- world18006加入现唯一集合30，原Actor matcher复用。
- 已有Hell两参matcher/wrapper准确改名为PersonalCharacterProgressTranspiler/SetPersonalCharacterProgressFlag，供两个真实两参来源，不复制一套helper；原call在前，1100仍kind1、原1000新增kind9。
- consumer9仍原两参1000，各自session角色由GSM处理，kind0..9单边界；原五个固定Past角色、stat4/meta2保持。Mod普通TriggerBulletmanEnding装一matcher，不装视觉CR；版本232，E9/EA20B/12B/可靠层不变。
- 不改ROOM_D原门、原数值/条件、GunonReplay或PastScene，不新增guard/角色/alive门/迁移/meta框架/hash。

原`EtgMultiplayerGunonDeathReplay.cs:75–132`在同步Gunon步跳普通writer，直接跑视觉CR；PR644另有PastSceneClientDirectorPrefix。初稿曾猜两者顺序会使交接1或0，首次CLR已证伪，详见r1失败；本机HarmonyX2.9.0执行所有prefix后才AND决定是否跳原方法，不据错误假设修改产品。网络consumer不进入任一导演入口。

## 新离线计划与独审

Lorentz已独立只读实际source/三源/原Gunon资源，确认ROOM_D两参/本人session（Cultist本人Secondary）、Actor18006/无50、mapper1/9与普通入口，S1有限STATIC成立，不拿执行结果作依据。源码仅能证明两prefix共存/安装，不冒原生视觉；撤回“scene-first必跳Gunon”的假设。14:43–47新Bullet测试、当前父版本232/边界≥10/consumer计数及更名引用适配；修假GSM的Cultist衣装选择为本人Secondary，前五固定Past假类型语义不变。旧Hell/Super父IL漏跟consumer数的静态期望也校当前7次/两次两参，不重跑旧Mains、旧失败不改。

14:48:47 freshmain0/EtG0/csc0且四根不存在，登记：

`C:\Users\17559\AppData\Local\Temp\etgm-690-20261107-1450-p232-{plan,full,clr,il}-r1`

独立命令者每段fresh门、首FAIL停后段：

1. 现役无hash私有builder PlanOnly→full/RetainCandidate，本树src，不部署。
2. 真Harmony仅CLR普通Bullet/Actor/原Hell假源，精确抽现Gunon与PastScene两prefix，分别gunon-first/scene-first。原视觉调度/lease/GSM副作用/账号/传输均是假类型，无原游戏引用。
3. 验原ROOM_A/B/C无账、ROOM_D两参1000、Actor world不推角色或50、本人非Bullet/Cultist当前角色与Primary/Secondary副作用、重复/绑定/观众/ACK和原Hell1100。r1原计划九变异第九scene-first会UNOBSERVED的假设已被所装HarmonyX规则证伪；r1实际未跑负控，原计划保此记录，r2九变异两序均须compile0/test1普通FAIL。
4. Cecil只读原Module和新候选IL，核普通两参原门、全原类无50/world、原Gunon入口、双client门、consumer及232；不执行GSM/Save/platform。

## 未验证与清理

**未验证，需实机并先备份存档**：正常双端/四人Bullet全程、每端原session角色/18006/本人副作用、平台与退出保存，原双prefix视觉交接与必要父整合。N1/N2不执行，不实机/游戏Steam启停/结束进程/玩家档操作复制/真实writer/部署/合并/关票/main/Release。未用WINDOW，N/T不适用。

首次r1由Goodall每段fresh门执行：Plan/full自然exit0；CLR gunon-first38/0、scene-first38/1，唯一失败是初稿误设scene-first视觉交接0。按规则停后段，九负控与IL均未执行，il-r1未创建，14:51:26自然退出；r1失败保留不改绿。实际本机0Harmony.dll产品为HarmonyX2.9.0；该tag上游`Harmony/Public/Patching/HarmonyManipulator.cs:184/:209/:223`依次运行全部prefix后AND结果，才跳原方法，否定按vanilla Harmony猜后prefix跳过的错误。

14:52:47 freshmain0/EtG0/csc0确认新`etgm-690-20261107-1455-p232-{clr,il}-r2`不存在，登记新测试。14:53只改两测试文件：两序visualSteps/handoffs都1并打印实际值，移除错误UNOBSERVED例外。产品和full候选不变，Plan/full及r1不重跑，不把测试修复冒产品验收。

Goodall新r2每段freshmain0/EtG0/csc0、输出新根不存在后独立执行。CLR两序各**38/0**，实际各visualSteps=1/handoffs=1；九负控双序compile0/test1普通FAIL：漏个人源5、错kind2、漏world5、固定Bullet误授1、造+1为3、重复1、漏binding1、禁场景门6、禁Gunon门1。漏源/漏world各11项、错kind/consumer各18项、其余38项，不拿异常作红。Cecil只读 **21/0**使用未改r1私有候选；full401源/63PNG/18引用、0错73warning、EXITED/drained。原r1scene38/1依旧FAIL，r1负控/IL未执行。

15:00 fresh门明确68路径stage/index安全、正常merge commit81dc2d10及唯一待推commit安全；15:01 fresh门仅topic正常push/远端一致，128开放PR实源重核无232占后创建actual draft697。已回读open/draft/unmerged/base父694、28路径/三产品远端源232，S2仅此后勾，#6902/4（本轮+2），#5542/4(+0)；原生N1/N2不勾，父全open，六主角草稿不等全流程验收。

14:56核本票五新根绝对路径/本人owner/祖先与后代reparse0/外部consumer0，保私有候选/原r1失败与r2通过JSON/log。仅本690两个CLR/r2IL副本删除命令在CreateProcess前策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**，未执行/未删、不重试/拆项/换法/搬移。旧688/681及更早TEMP拒删、655local哈希阻断排除。14:48信箱CLI报告Orca runtime_unavailable，14:50按现役open返回新runtime ready并重列handles；不是持续在线，适配旧handle已换，新handle归属待回信。
