# Convict Past三原账候选（#679）

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各44/0，二十四负控case及只读24/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

日期：2026-11-07。B33三项逐项**全队共享 / 回写各自存档 / 降级为现正常Ark团队胜利 / 对象不适用**；仅原Convict终点事实，不把普通Ark团队胜利或客户端本地演出当完成。当前2/4（本轮+2），[实际draft PR686](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/686)，原生未验。B矩阵#554仍47唯一行，不代功能率；父Pilot #676/PR683原2/4保留。

## 原来源与个人条件

- `decompiled/ConvictPastController.cs:309` OnBossKilled(Transform)启动`:330` HandleBossKilled；原iterator4 MoveNext的`@0041`三参Convict1/KILLED_PAST1000 true→`@0051`BOSSKILLED_CONVICT_PAST18002 true→`@0062`stat50/+1f，先于车行/credits。真BossFinalConvictDeathController`:18`由OnPreDeath调用。不是Pilot EndPastSuccess双入口。
- UnityPy仅读enemies_base_001：Convict guid `8b913eea3d174184be1af362d441910d`，AIActor `-1260181995154433500`、GO `7861733149766655800`，SetsFlagOnDeath1/FlagToSetOnDeath18002；角色on-death开关/值均0。原AIActor.HandleRewards`:2983`另写world，原stat22不是Past50。原两world调用各保，不靠旧true吞、不宣称资源值证明两来源时序。
- 真实finalscenario_convict Dungeon `-4382900451782730090` regenerate0/strip0，不外推Pilot强制重建。GSM`:480/:491/:497`指定角色写本人session或历史，`:508`本人Primary衣装/tempEevee决定副作用；不复制host条件，不给client当前Robot1000。
- wiki Black_Stache/Co-op经Jina200实读，只确认原内容与Cultist伴随，不代网络四账号验收，不使用wiki漏洞跑法。

## 保#111原表现，不让演出造账

原#111已接受驾车/credits和client blockedWrites3/localPastFlagFalse历史保留。`src/EtgMultiplayerConvictDeathReplay.cs:100`只client+同步MoveNext深度+lease拦三writer；`:290`只Driver.Tick时depth1，finally清0。正常Update收包不在该同步调用链，lease仍存活不拦外部consumer。

Maxwell实际只读独审确认上述分工。其“可能重入需改结构”没有确定PumpReceive嵌套边，已撤回，不凭未来回调假设增加guard；其额外身份比对不采作证据，不再生成哈希/逐字节回执。本票不改#111围栏、狗/车辆/credits、原时钟或镜头。

## 合法基线与最小补丁

main8437eb87/154，父为已交PR683 `bcffaf3b`（产品98e33ac0，含674→670→663→644）。12:54:55 freshmain0/EtG0创建本人no-checkout稀疏树；未物化index就尝试merge导致Git内部恢复并自然exit2。期间不结束/重启进程或并发写树。12:58:16核新树仅.git/index0、无个人工作，`read-tree -m -u HEAD`初始化；12:58:18 clean再正常merge父成功，无冲突，不reset/改main/他人。无local/.codegraph物化。

13:00:09 freshmain0/EtG0写三产品源**19增14删**：

- 现Pilot三参flag/floatstat matcher与两wrapper改名StoryPast，两条真实source现在共用，不复制第二套代码或提前建meta框架。`SetStoryPastFlag`先原writer，然后按已绑定source的Pilot/Convict角色选择kind3/5；原固定flag1000不改。
- Convict HandleBossKilled MoveNext新增两个hook；world18002加现唯一集合26，原Actor hook同样覆盖。stat50/+1共用原kind4及本端session有效边界，原返回无增量不发/不误ACK，已有retry不变。
- consumer kind5明确三参Convict1000，kind3仍Pilot，kind4仍50；kind0/world26、kind1/1100、kind2/meta25不变。byte边界0..5，E9/EA20B/12B、run/eventId/binding/固定观众/ACK/dedup/retry原样。
- Mod/Protocol228；适配owner明确228本票，222/225/226/227属其当前候选。不增opcode、不改World/Policy，不添加角色/alive/旧true/offset/TTL/readiness/迁移或理论guard。

## 独立STATIC与首次新窗口

Sartre已读实际三源diff未见确定产品缺陷；其测试旧命名意见来自本地尚在编写的快照，13:06:23 fresh门后父测试兼容已更新Story名称/228/kind边界和三角色consumer。父Mains及原#676/#111窗口不执行；不把未提交当新S1条件，也不冒实际draft已建。

其原“wrapper不进入围栏”措辞已澄清：wrapper确实在原MoveNext调用点执行，先调用GSM，原prefix拒绝持久化体；随后wrapper因IsClient不publish。world/stat同型，正常接收在同步栈外消费，不增加第二本地producer。S1按实际有限STATIC勾，不代运行期。

13:08:42核四新根均不存在/maintracked0/EtG0/csc0，事前登记：`C:\Users\17559\AppData\Local\Temp\etgm-679-20261107-1310-p228-{plan,full,clr,il}-r1`。每阶段重新fresh门，首失败停后段，独立命令执行，不覆盖旧结果。

1. 现役无hash `etgm-414-audit/tools/build_review_candidate.ps1`，本树src，PlanOnly→full/RetainCandidate，只独占TEMP候选，不部署。
2. `tests/test_convict_past_progress.ps1`：完整E9/Protocol/Policy/ReliableStream，精确抽现Convict entry/三writer prefix原body，真Harmony patch CLR假iterator及假GSM。角色/衣装/原副作用、replay推进、账号、transport/clock全是假依赖；不引用原游戏Module，不冒真实Unity执行。
3. 新双序检查三原账、两world原事件在client各一次、三writer重放仍拒而lease存活外部consumer放行、本人旧账/副作用、重复/无session/晚入/binding/ACK及Pilot兼容。12负控：漏角色源/漏stat源/错角色kind/漏world/错consumer角色/漏stat消费/host无session发/client无session吞/重复副作用/错增量/漏binding/关原replay围栏，均须compile0/test1普通FAIL。
4. `tests/test_convict_past_progress_native_il.ps1`用Cecil只读原Module与私有候选，核原栈/原session返回、实际hook/原depth finally/三prefix、固定角色consumer/228。原生、存档、平台方法均不执行。

### 新窗口实际结果

独立命令者Popper的Plan13:11:38.373、full13:11:48.992、CLR13:12:04.034、IL13:12:28.367入口均freshmain0/EtG0/csc0且新根不存在，阶段exit全0，原JSON/log已回读。Plan399源/63PNG/18引用、ran=false；full399源0错73既有warning、自然EXITED/drained，私有候选保留。产品当时是8437eb87+正常merge父683+未提交三源228，不冒已提交产品。

新CLR双序各**44/0**。12变异各双序compile0/test1普通FAIL：漏角色源6、漏stat源6、错kind2、漏world5、错consumer1、漏stat消费6、host无session发1、client吞4、重复3、错增量4、漏binding1、关replay围栏6。前两源/漏world只有13项，错kind/错consumer18项，其余44项；明确普通失败退出，不拿异常当红。两原world在client各一次、原replay仍blocked3且lease存活时网络消费已由本假类型组合覆盖。

只读Cecil **24/0**，原角色栈/原stat50、候选两source/三prefix/同步depth finally与consumer成立；不执行原Module/GSM/Save/platform。13:16实际121开放PR实源228无占，适配方227/DC已交，未抢号。原#671 Cecil28/1及补证1/0、#676旧CLR编译FAIL均保持，不重跑或改绿；本票S2仍含实际draft，尚未勾。

13:18:50 freshmain0/EtG0明确48路径stage/index安全；13:20:09 fresh门正常merge commit6072d077，唯一待推commit现役安全检查；13:20:11 fresh门仅topic正常push，远端tip一致。实际PR686已回读open/draft/unmerged、base父PR683，20相对父路径与远端三产品source/228同本地diff；S2仅此后勾，#679为2/4（本轮+2），#554仍2/4(+0)。所有父保持open，不推main/合并/关票。

## 未验证与清理

**未验证，需实机并先备份存档**：正常双端/四人Convict真正终点、原剧情/角色副作用/平台与各自退出保存、原两world与stat一次、负控/重连。N1/N2本会话不执行；不游戏Steam启停/结束进程/玩家档操作复制/真实GSM/Save/platform/部署/合并/关票/main/Release。未用WINDOW，N/T不适用。

新四根13:16:59仅读核绝对路径/本人owner/祖先与后代reparse0/外部consumer0，保本399私有候选及原JSON/log；CLR/IL复制执行工具/source无后续消费者。13:17仅清本679新执行副本的命令在CreateProcess前被策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**，未执行/未删，不拆项/换shell/搬移/重试。残留与必要证据分开，不全冒必要。

旧676及更早TEMP拒删、655local哈希阻断完全排除。源码由后续实际主题/PR承载，clean自有稀疏树再正常移除，不以清理降低功能结论。
