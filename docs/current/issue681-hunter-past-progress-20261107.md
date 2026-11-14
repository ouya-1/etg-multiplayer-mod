# Hunter三原账与原重放禁写（#681）

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各44/0，二十四负控case及只读22/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

日期：2026-11-07。B35三项各自**全队共享 / 回写各自存档 / 降级为现正常Ark团队胜利 / 对象不适用**。只原Guide终点事实，不从狗、博士、死亡像素或胜利UI猜授。当前2/4（本轮+2），[actual draft PR692](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/692)；前项Pilot PR683、Convict PR686、Marine PR689各2/4仅离线，不代本票。

## 原来源与本人账

`decompiled/GuidePastController.cs:263`启动HandleBossKilled，`:270`三参Guide6/KILLED_PAST1000 true→`:271`stat50/+1f→`:272`world18004 true，`:276`才首次yield。原iterator4 MoveNext三个call分别@004d/@005e/@006e；次序不是Pilot的role/world/stat。`BossFinalGuideDeathController.cs:43`原死亡完成后`:61`调用入口。

原enemies_base_001 Guide boss guid `8d441ad4e9924d91b6070d5b3438d066`，AIActor3929318278968027996/GO6972496954371336893，SetsFlagOnDeath1/Flag18004，角色on-death位0/0。AIActor.HandleRewards`:2983`另有原world，原统计22不是Past50；两笔world各自是事实，不按旧true吞，不推导额外角色/+1。

真实finalscenario_guide Dungeon -2908951585432146728 regenerate0/strip0，不外推Pilot换船。GSM`:480/:491/:497`固定角色写本人session/历史，`:508/:512`副作用看本人Primary衣装/tempEevee，不复制host或授当前Robot1000。wiki The_Hunter/Dr._Wolf/Co-op经Jina200只读，Monster专页SSL错误不作证据。

## 当前合法基线与实现

14:05 main/origin均fb92a9be，含707be705围巾/踢声/金属皮缓存修复。freshmain0/EtG0创建本人稀疏etgm-681-audit，初始化index3893，无local/.codegraph物化；正常合自有父PR689/821d9768，保689→686→683→674→670→663→644。Mod/Protocol仅版本冲突，短状态同时保最新main与父内容，手工合并、不reset/rebase。124开放PR实源无230占，适配会话确认仅PR577文档，不占本票三源。

14:06 fresh门最小接线，Hunter三产品自改**11增5删**；相对PR689三源24增5删另含最新main13行围巾/身体修复，不记成本票实现：

- world18004加入现唯一集合28，复用原Actor/world同栈matcher。
- SetStoryPastFlag保先原三参call，再按Pilot3/Convict5/Soldier6/Guide7发布；client不发布。kind7显式三参Guide1000消费，kind4仍原有效session的stat50/+1。
- `src/EtgMultiplayerMod.cs:1521`仅给Guide HandleBossKilled真实MoveNext装world和Story两个matcher，原factory/狗/credits不另授。
- Mod/Protocol230；E9/EA20B/12B及原run/binding/eventId/固定观众/ACK/retry/dedup保持，无新opcode/World/Policy内容接点、无角色/alive/旧true/TTL/readiness/迁移/meta框架或理论guard。

`src/EtgMultiplayerGuideDeathReplay.cs:72/:140/:152/:160/:169/:339`原入口与三个writer prefix完全不动：同步MoveNext内部wrapper确实执行，但其调用原GSM被prefix拒，wrapper随后因IsClient不发布；不是“wrapper不运行”。原Advance的finally清depth，yield间lease仍在不阻断正常网络consumer。保#110 end9原表现与blockedWrites3/local flag未写历史，不重开、不重跑、不改绿。

## 独立STATIC与新验证计划

Lorentz已独立只读核已落地三源，确认原三writer/本人副作用/同步围栏、双MoveNext接点/Guidekind7和旧角色保持，S1有限STATIC成立，不拿命令结果当静审。其“只保>6会拒world18004”被独立反驳：world为kind0，受拒仅kind7；“+5为5字节”的误读也撤回，+5是offset，不为两误报增加guard。未来Robot/Bullet新增源必须按各自原语义接线，不把当前四固定角色映射当泛型兜底。

14:08/14:10 fresh门加入新Hunter CLR/IL与两runner，并适配父当前测试230、kind≥8拒绝、四固定角色consumer计数与负控锚点；旧Mains/已结束窗口不跑、历史结果不改。

14:12:19实核main0/EtG0/csc0、四输出根均不存在，事前登记：

`C:\Users\17559\AppData\Local\Temp\etgm-681-20261107-1415-p230-{plan,full,clr,il}-r1`

独立执行职责按序，每段fresh门，失败停止后段：

1. 现役无hash `etgm-414-audit/tools/build_review_candidate.ps1`，本树src，PlanOnly→full/RetainCandidate，私有候选不部署。
2. `tests/test_hunter_past_progress.ps1`：完整E9/Protocol/Policy/ReliableStream，真Harmony仅CLR假源，精确抽现Guide入口与三个writer prefix；原GSM/账号副作用/导演/重放推进/传输/时钟均显式假类型，不引用原游戏Module。
3. 双安装顺序正控核Actor world→Guide角色/stat/world、两world各次消费、本人旧账/衣装/tempEevee、client原replay仍拒三writer而yield间正常consumer可写、无session/重复/晚入/binding/ACK及四角色不串。12负控各须compile0/test1普通FAIL，不以异常退出当红。
4. `tests/test_hunter_past_progress_native_il.ps1`只Cecil读原Module与新私有候选，核原三writer栈、MoveNext接点、原Guide围栏与consumer/230，不执行原GSM/Save/platform。

## 未验证与清理

**未验证，需实机并先备份存档**：正常双端/四人Guide真正终点、原世界/角色/统计/本人副作用、平台及退出保存、负控与恢复。N1/N2本会话不执行，不游戏Steam启停/结束进程/玩家档操作复制/真实writer/部署/合并/关票/main/Release。未用WINDOW，N/T不适用。

独立Goodall四段每次freshmain0/EtG0/csc0及新根不存在，阶段exit均0，14:15:10最终自然退出。Plan401源/63PNG/18引用、ran=false；full401源0错73既有warning，自然EXITED/drained，私有候选保。sourceHead仍fb92a9be，源含已合父和当时未提交Hunter230，不冒已提交产品。

新CLR双序各**44/0**。12负控双序compile0/test1普通FAIL：漏角色源5、漏stat源5、错Guidekind2、漏world6、错consumer1、漏stat消费6、host无session发1、client吞4、重复3、错增量4、漏binding1、禁用原replay门6。漏角色/漏stat/漏world各12项，错kind/错consumer各18项，其余44项，普通返回不冒异常红。只假类型证明两world各次消费/Guide围栏/本人副作用，不代原生。

只读Cecil **22/0**，编译/运行exit0，不执行原GSM/Save/platform。旧#671 IL28/1及单项补证1/0、#676夹具编译FAIL与前Past窗口不重跑/改绿。

14:19明确58路径stage/index安全、正常merge commit56b2dce6、唯一待推commit安全；14:20 fresh门只topic正常push、tip相同，125开放PR实源重核无230占后创建actual draft692。已回读open/draft/unmerged、base父689及51相对父路径/三产品远端源，51路径含最新main增量，不算本票自改规模。S2仅此后勾，#6812/4（本轮+2），#5542/4（本轮+0）；父全open，原生N1/N2不勾。

14:16已只读核四新根绝对路径/本人owner/祖先与后代reparse0/外部consumer0，保401私有候选及原JSON/log。仅本681 CLR/IL的source/复制DLL/EXE删除命令在CreateProcess前策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**，未执行/未删、不换shell/拆项/搬移/重试；残留副本不冒必要证据。旧676/679/680等TEMP拒删及655local哈希阻断完全排除。源码树最终正常移除不能冒清理全部成功或功能验收。
