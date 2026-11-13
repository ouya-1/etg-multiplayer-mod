# Marine普通终点三原账（#680）

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各41/0，二十四负控case及只读22/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

日期：2026-11-07。B34三项分别**全队共享 / 回写各自存档 / 降级为现正常Ark团队胜利 / 对象不适用**。仅原Marine终点事实，不用Ark团队胜利或本地演出猜授。当前2/4（本轮+2），[actual draft PR689](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/689)，原生未验。父Pilot PR683与Convict PR686原2/4保，不代本票；B矩阵仍47唯一行。

## 原来源是普通方法，不是协程

`decompiled/PastLabMarineController.cs:248`普通void OnBossKilled先置m_inCombat=false，`:251`三参Soldier5/KILLED_PAST1000 true→`:252`stat50/+1f→`:253`world18003 true，`:254`才启动HandleBossKilled。原IL对应`@0013/@0024/@0034`，原iterator7 MoveNext不含这三writer；不能照搬Pilot的MoveNext接点。真BossFinalMarineDeathController`:77` DeathAnimationComplete后等待2秒、`:81`调用普通入口。

UnityPy仅读enemies_base_001：Marine guid `dc3cd41623d447aeba77c77c99598426`，AIActor `-8551320355732505237`、GO `-452317828989578724`，SetsFlagOnDeath1/Flag18003，角色on-death开关/值均0。原AIActor.HandleRewards`:2983`另有原world来源，stat22不是Past50，不由world提前合成角色/stat，不按旧true吞两笔合法world。

真实finalscenario_soldier Dungeon `7428556081230360163` regenerate0/strip0，不外推Pilot飞船重建。GSM`:480/:491/:497`三参指定角色写本人session/历史，`:508`衣装/tempEevee看本人Primary，不复制host条件或写client当前Robot1000。wiki Interdimensional_Horror/Co-op经Jina200只读，不代四账号已验。

## 基线、前置与最小补丁

main8437eb87/154；13:28:29 freshmain0/EtG0新建本人稀疏etgm-680-audit，先read-tree初始化no-checkout索引，clean/index3882，无local/.codegraph物化。13:28:32 fresh门正常merge自有PR686 `c0f25977`，含683→674→670→663→644，无冲突、不reset/改他人。123开放PR实源229无占，适配方222/225–227不动。

13:29:25 fresh门写三产品源**12增5删**：

- 现StoryPast同栈matcher复用，原三参指定Soldier增加kind6，原stat50/+1继续kind4，world18003加唯一集合27。
- `src/EtgMultiplayerMod.cs:1516`两个hook直接装普通OnBossKilled，未用EnumeratorMoveNext；原HandleBossKilled不装额外producer。
- consumer kind6明确三参Soldier1000，保Pilot3/Convict5/hell1/meta2，kind0..6单包边界及原E9/EA20B/12B、run/binding/eventId/固定观众/ACK/去重/retry保持。
- 原PR644的PastSceneClientDirectorPrefix仍拒正常client入口，ApplyPastSceneFrame控制分支不调用Marine.OnBossKilled，Outcome仅结算。未改导演/镜头/原数值、未加role/alive/offset/旧true/TTL/readiness/迁移/meta框架或理论guard。Mod/Protocol229，无新opcode或World/Policy接线。

## 独立STATIC与新验证计划

Hypatia实际三源diff核普通入口/原次序/参数、client门、三账分离及旧可靠层。其两疑点均独立反驳撤回：20B没有第二角色字段，kind3/5/6本身就是固定角色判别，+16仅flag1000，不存在可表达的“kind3+Soldier”；无需再校验/增加字段。Marine测试role/stat/world顺序与原普通方法一致，不是Pilot role/world/stat。S1只STATIC，不冒测试。

13:38:13 freshmain0/EtG0完成父当前测试229/kind≥7/四角色consumer兼容及Convict负控锚点适配，旧Mains/已结束窗口不跑，不改历史失败。13:39:16已核四新根均不存在/main0/EtG0/csc0，事前登记`C:\Users\17559\AppData\Local\Temp\etgm-680-20261107-1342-p229-{plan,full,clr,il}-r1`。

独立执行次序，每段fresh门、首失败停后段：

1. 现役无hash `etgm-414-audit/tools/build_review_candidate.ps1`，本树src，PlanOnly→full/RetainCandidate，私有输出不部署。
2. `tests/test_marine_past_progress.ps1`：完整E9/Protocol/Policy/ReliableStream，真Harmony patch普通CLR假void入口，精确抽现client director prefix；原GSM/副作用/账号/导演/传输/时钟全部显式假类型，不引用原游戏Module。
3. 双序正控核原Actor world→普通角色/stat/world、两world各次client消费、本人旧账/衣装/tempEevee、client入口被拒、无session/重复/晚入/binding/ACK及三角色不串。12负控：漏角色源/漏stat源/错Marine kind/漏world/错consumer角色/漏stat消费/host无session发/client吞/重复/错增量/漏binding/禁用client入口门，须compile0/test1普通FAIL。
4. `tests/test_marine_past_progress_native_il.ps1`仅Cecil仅读原Module与私有候选，核普通void三writer栈、非协程source、候选hook/client门/consumer/229，不执行原GSM/Save/platform。

### 首次新窗口实际结果

独立Helmholtz四段startMs对应13:42:19.629/13:42:27.611/13:42:35.007/13:42:51.267，每入口main0/EtG0/csc0且新根不存在，阶段exit全0；原JSON/log已回读。Plan399源/63PNG/18引用、ran=false；full399源0错73既有warning、自然EXITED/drained，私有未部署候选保留。sourceHead8437eb87，源码含已合父与当时未提交三源229，不冒已提交产品。

新CLR双序各**41/0**。12变异双序compile0/test1普通FAIL：漏角色源5、漏stat源5、错Marinekind2、漏world5、错consumer1、漏stat消费7、host无session发1、client吞4、重复4、错增量4、漏binding1、禁用client门6。前两漏源/漏world只有11项，错kind/错consumer15项，其余41项，明确普通失败退出不拿异常当红。原void接点/两原world各次消费/三角色不串/现client门仅假类型覆盖。

只读Cecil **22/0**，编译/运行exit0，仅原IL/候选普通hook与consumer，不执行原GSM/Save/platform。S2仍含actual draft，尚未勾。原#671 IL28/1及补证1/0、#676夹具编译FAIL、#679新44/24有限结果不重跑/洗绿。

13:45:52 freshmain0/EtG0，123开放PR实源229无占后明确53路径stage/index安全；13:46:10 fresh门正常merge commit8b7223fe，唯一待推commit现役安全检查；13:46:12 fresh门只topic正常push，远端tip一致。actual PR689已回读open/draft/unmerged/base父686，22相对父路径与远端三源/229同本地diff；S2仅此后勾，#680为2/4（本轮+2），#554仍2/4(+0)。父全open，不合并/关票/main。

## 未验证与清理

**未验证，需实机并先备份存档**：正常双端/四人Marine真正终点、角色/世界/原统计/本人副作用、平台及退出保存、负控与恢复。N1/N2本会话不执行，不游戏Steam启停/结束进程/玩家档操作复制/真实writer/部署/合并/关票/main/Release。未用WINDOW，N/T不适用。

四新根13:44仅读核绝对路径/本人owner/祖先与后代reparse0/外部consumer0，保399私有候选和原JSON/log；仅本680 CLR/IL执行副本的删除命令在CreateProcess前策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**，未执行/未删，不换shell/拆项/搬移/重试。残留执行副本与必要证据分开，不全冒必要。

旧676/679及更早TEMP拒删、655local哈希阻断完全排除。源码由后续实际主题/PR承载，clean稀疏树再正常移除，不把清理或代码行数当功能验收。Robot两原账另#688只读0/4，无额外stat50，不混入本票产品。
