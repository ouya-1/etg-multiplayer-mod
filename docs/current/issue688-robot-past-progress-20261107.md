# Robot两原账，不补造Past计数（#688）

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：40/0，八负控case及只读19/0，不补造stat50。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

日期：2026-11-07。B36两项各自**全队共享 / 回写各自存档 / 降级为现正常Ark团队胜利 / 对象不适用**。当前2/4（本轮+2），[actual draft PR694](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/694)；父Hunter#681/PR692230已2/4仅离线，不代本票。

## 原来源与明确不写的账

`decompiled/RobotPastController.cs:252/:254`启动OnBossKilled_CR(Transform)，`:259`原等2秒，取消原killcam后`:265`仅三参Robot2/KILLED_PAST1000 true。原iterator4 MoveNext @0093，后续皇帝/背景机器人/credits无world或stat50；本票不新增原来没有的+1。`BossFinalRobotDeathController.cs:18`是真死亡来源，不从Outcome或胜利UI推账。

原enemies_base_001 LastHuman guid `880bbe4ce1014740ba6b4e2ea521e49d`，AIActor -748131598335742829/GO6273005272177962972，SetsFlagOnDeath1/Flag18005、角色on-death位0/0。world由AIActor.HandleRewards`:2983`原field独立写，原stat22不是50，导演不另发world。

真实finalscenario_robot Dungeon -3985330079665617599 regenerate0/strip0，不外推Pilot换船；GSM`:480/:491/:497`写本人指定角色session/历史，`:508/:512`原衣装/tempEevee取本端，不复制host，也不用client当前Soldier1000。wiki Last_Human/Co-op经Jina200只读，不代四账号保存。#112仅并票关闭，#621/PR644只有限场景证据，不当原生已验。

## 最新基线与最小实现

14:23:17/20两freshmain0/EtG0，从main/origin fb92a9be新建本人稀疏etgm-688-audit，read-tree初始化index3893，正常合父PR692/2ec68de9，无冲突。含692→689→686→683→674→670→663→644及main707围巾/踢声/身体缓存。126开放PR实源231无占，已协调适配会话，不动其单例/Environment/Poof。

14:23:57 fresh门三产品**10增5删**：

- 18005加现唯一world集合29，原Actor matcher复用。
- 现StoryPast精确三参matcher装Robot OnBossKilled_CR真实MoveNext，原方法没有statcall，所以不合成stat；仅一hook、不加world hook、不改原2秒或killcam。
- 角色wrapper原三参先执行，固定Robot新增kind8；consumer8显式Robot1000，边界0..8；旧Pilot3/Convict5/Soldier6/Guide7保，stat4/meta2与原可靠层不变。
- Mod/Protocol231，E9/EA20B/12B不变。没有新opcode/迁移/meta框架/理论guard、角色/alive/旧true门。

必要父`EtgMultiplayerPastScene.cs:104/:106/:111/:214`仍拒client原Robot导演，ApplyPastSceneFrame无Robot OnBossKilled/CR重入；正常网络consumer直接原GSM三参，不补跑导演。原账号无active stat session时仍能写角色历史，不照搬stat门拒Robot角色事实。

## 独立核验与新计划

Lorentz已独立只读确认实际三源10增5删、原Robot角色/无50/必要client门；随后亲用UnityPy1.25.4读原LastHuman Actor，实得world1/18005、角色0/0及GO/guid，原暂缺资源绑定已闭合。S1有限STATIC成立，不代测试。14:25/27 fresh门新增Robot CLR/IL与两runner，父当前测试只231/边界≥9/五固定consumer计数兼容，旧Mains/已结束窗口不重跑，旧失败不改。

14:30:03 main0/EtG0/csc0，以下四新根均不存在，事前登记：

`C:\Users\17559\AppData\Local\Temp\etgm-688-20261107-1432-p231-{plan,full,clr,il}-r1`

独立命令者每段fresh门、首FAIL停后段：

1. 现役无hash `etgm-414-audit/tools/build_review_candidate.ps1`，本树src，PlanOnly→full/RetainCandidate，私有输出不部署。
2. `tests/test_robot_past_progress.ps1`完整E9/Protocol/Policy/ReliableStream、真Harmony仅CLR假Robot iterator及Actor，精确抽现client prefix。两source不同方法，无同方法双transpiler排序问题，单正控即可，不凑双序。
3. 原2秒只是假yield值及IL顺序，不计真实延迟通过。覆盖先world不授角色/stat、到原角色writer才发、始终无50/第二world、本人旧账/衣装/tempEevee、无session仍写历史、client门、重复/晚入/binding/ACK与旧四角色。八负控普通compile0/test1 FAIL，不拿异常当红。
4. `tests/test_robot_past_progress_native_il.ps1`只Cecil仅读原Module和私有候选，核全原类/嵌套仅一角色writer/无world/stat50、原栈/等待、单MoveNext hook/consumer/231，不执行GSM/Save/platform。

## 未验证与清理

**未验证，需实机并先备份存档**：正常双端/四人Robot全程、原两账/本人副作用/平台/退出保存/负控与恢复。N1/N2本会话不执行，不实机/游戏Steam启停/结束进程/档操作复制/真实writer/部署/合并/关票/main/Release。未用WINDOW，N/T不适用。

独立Goodall四段均freshmain0/EtG0/csc0且新根不存在，exit全0，14:32:26自然退出。Plan401源/63PNG/18引用、ran=false；full401源0错73既有warning、EXITED/drained，私有候选保。sourceHead仍fb92a9be，源含已合父与当时未提交231，不冒已提交产品。

新CLR单正控**40/0**；八负控compile0/test1普通FAIL，漏角色源5、错Robotkind2、漏world6、错consumer1、造+1为4、重复2、漏binding1、禁client门2。漏source/world各11项、错kind/consumer各16项、其余40项，普通返回不拿异常作红。Cecil **19/0**、编译/运行exit0，原全类仅角色无50得到只读IL确认；真实原生/保存/2秒仍缺证。

14:35 fresh门明确63路径stage/index安全、正常merge产品commit58ec6efc；摘要当时8206B超18B，推送前独立文档commit1e4cb85a缩至8188B，不改旧提交。两个待推commit各安全检查，14:36 fresh门仅topic正常push/远端tip一致；126开放PR实源重核无231占后创建draft694，回读open/draft/unmerged/base父692、26路径/远端三源231，S2仅此后勾。#6882/4（本轮+2），#5542/4(+0)，N1/N2不勾，父全open。

14:32核四新根绝对路径/owner本人/祖先与后代reparse0/外部consumer0，保401私有候选和原JSON/log。仅新688 CLR/IL可再生副本删除命令在CreateProcess前策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**，未执行/未删、不重试/拆项/换法/搬移。旧681及更早TEMP拒删、655local哈希阻断均排除。源码树结束正常移除；清理不代功能验收。
