# Pilot Past三原账归属候选（#676）

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各54/0，十八负控case及只读25/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

日期：2026-11-07。本票仅B32，#554矩阵仍B01–B47实际47行；三种账各自裁定，不代全Past/A–D完成。当前2/4，[实际draft PR683](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/683)，本轮只S2 +1；原生/持久化未验。

## 裁定与原来源

三项逐项均为**全队共享 / 回写各自存档 / 降级为现正常Ark团队胜利 / 对象不适用**：真正Pilot原路线抵达的事实给当次在场账号，不新增当前角色或存活门，不改变原解锁条件/数量，不把Ark普通胜利当Pilot完成。

- `decompiled/PilotPastController.cs:269`的OnBossKilled先原本机复活，再于`:279`启动HandleBossKilled。`:282`生成iterator5的MoveNext依次在`@0045`三参原writer置Pilot0/KILLED_PAST1000、`@0055`置BOSSKILLED_ROGUE_PAST18001、`@0066`原stat50/+1f。真`BossFinalRogueDeathController.cs:133`调用OnBossKilled。
- `PilotPastController.cs:225`的EndPastSuccess生成iterator2在`@002d`只再置Pilot1000；不能因入口叫success就授world/stat。11主bundle与7Past bundle直接EndPastSuccess字符串零匹配，只是有限caller未绑定，不证明全局不可达，不删除公开入口。
- 原18001不只上述一处：UnityPy仅读`enemies_base_001`中Rogue actor，guid `b98b10fca77d469e80fb45f3c5badec5`，AIActor path `-4654721749584568985`、GO `-8779662412469817534`，SetsFlagOnDeath=1/FlagToSetOnDeath=18001。父#504已钩原AIActor.HandleRewards的字段SetFlag；集合增加18001后该world原调用也发布。原两次world写各保留，不同eventId，不重放Actor奖励、不增加stat或提前授角色；不加旧true门抑制合法原事件。

wiki The_Past、Hegemony_Space、Co-op经Jina200实读，仅作内容/原双人来源，不代四网络账号实机。GSM三参角色writer按指定角色写本端session或历史，副作用由本端Primary衣装/tempEevee决定，非host快照。

## 固定Pilot，不按当前角色误授

只读真实`Assets/dungeons/finalscenario_pilot`：Dungeon `-4393072396360098033`的ForceRegenerationOfCharacters=1、StripPlayerOnArrival=0；defaultPlayerPrefab file4/path181091431091280954，external `CAB-a8f24eb0ea0aa32d916e54aecc3fb639`对应brave_resources_001的PlayerRogueShip，组件`-26235323405993151`的characterIdentity=0/Pilot。其它五Past的regenerate0，不能外推。

`Dungeon.cs:1516`重建前保存本人衣装/tempEevee，随后恢复到本人新船。`PlayerController.cs:1347`仅无session才BeginNewSession，新身体不是旧session角色已改的证明。`GameStatsManager.cs:480`三参指定角色写，`:508`起本人副作用；`CharacterCostumeSwapper.cs:25`及GSM AllCorePastsBeaten`:627`消费固定角色1000。故consumer必须明确Pilot，不能把client当前Robot1000当Pilot账，也不能复制host衣装。Peirce设计审只支持固定角色核心，身份/副作用仍缺原生证据，不作为用户授权或实测。

## 基线与最小实现

11:46:10 freshmain0/EtG0，从origin/main `2764a75e`/154建本人稀疏`etgm-676-audit`；11:46:13正常merge自有PR674 `a898a822`，含670→663→644必要host-only前置。只Mod/Protocol版本冲突，保两侧全部产品解224；没有reset/rebase或改main/他人工作。父PR仍open。Orca已明确572=222/D9、671=223/E9kind2、676=224/E9kind3/4、555=225，不同树/public局部hook业务不交叉，不要求停工。

- `src/EtgMultiplayerBossFlagProgress.cs:134`只精确替换三参角色和float stat调用，同栈wrapper先原调用一次后发布；Handle的world沿原matcher+同一集合18001。
- `src/EtgMultiplayerMod.cs:1504`给Handle两个transpiler，End MoveNext仅角色；End factory复用现`PastSceneStartPrefix`，host原路、client空iterator。父644已有Pilot Start/Update/OnBossKilled门，Outcome只结算，不代本人写账。
- E9/EA仍20B/12B、固定观众/run/eventId/ACK/去重/retry。kind0/world25、kind1/1100、kind2/meta25保持；kind3仅1000且consumer明确Pilot，kind4仅stat50/+1。host原active且正常返回才发stat；client未applied且无session不writer/applied/ACK，等旧retry；已applied重复仍ACK。不新增TTL/readiness/迁移/通用meta引擎/hash/理论guard。

## 独立验证计划与边界

Hilbert已审实际产品diff为有限STATIC可用，并用实际源码/Cecil补核：Mod:1492已挂AIActor.HandleRewards，E9:175逐次++eventId、:217只按eventId查重；原动态field world与Pilot三账/End独立角色一致。其byte kind担忧已由byte[]事实排除，不加下界guard。实现、命令执行和静态分开，S1只按STATIC勾。

原资源后补核SetsCharacterSpecificFlagOnDeath0/CharacterSpecificFlagToSetOnDeath0，无额外无参角色来源。资源GUID仅主编排亲验，独审未复验。CLR证明两world发送与普通三账消费，但未单独断言两笔18001在client各应用一次，仍只源码支持，不冒已测该项。

本票首次新窗口，事前登记四个独占TEMP根：`C:\Users\17559\AppData\Local\Temp\etgm-676-20261107-1206-p224-{plan,full,clr,il}-r1`；12:04:10均不存在，maintracked0/EtG0/csc0。每阶段另fresh核门，首失败停后段，旧结果不重跑或改绿。

1. 现役无hash `etgm-414-audit/tools/build_review_candidate.ps1`，本人src，PlanOnly→full/RetainCandidate；只私有输出，不部署。
2. 新`tests/test_pilot_past_progress.ps1`：完整E9/Protocol/Policy/ReliableStream与真Harmony，两个CLR假Pilot iterator双序、精确抽现有End prefix；原GSM/账号、注册、传输、时钟全为明确假类型。早期Actor仅world、后Handle三账、End只角色、本人衣装/tempEevee、无session/重复/绑定/晚入/旧kind；九负控须compile0/test1且普通FAIL，不以异常当红。
3. 新`tests/test_pilot_past_progress_native_il.ps1`只Cecil读取原Module与私有候选，核原writer栈/角色/顺序、原无session提前Ret、原生成角色字段、候选hooks/consumer/224；不执行原Module/GSM/Save/platform。

父假类型/版本与IL预期仅兼容新增kind；父Mains/已结束窗口不运行。父meta负控锚点改为只命中META_CURRENCY发布，避免本次新增同形session判断造成重复锚点；不宣称旧套件重跑。

### 首轮实际结果与新补证

独立命令者各阶段核main0/EtG0/csc0。Plan exit0，399源/63PNG/18引用、ran=false；full于12:07:11开始、自然EXITED/exit0/drained，0错误/73既有warning，私有候选保留，正常scratch清理。sourceHead为2764a75e，源码含未提交本票增量，不冒已提交产品。

CLR r1编译exit1，`PilotPastProgressTests.cs:179`局部second与`:88`transpiler名冲突，CS0128带出4个类型错误；result保持INCOMPLETE/cases空。两序、九负控、IL均未执行，不能当负控预期红。12:08:33 freshmain0/EtG0仅将两transpiler名改为firstTranspiler/secondTranspiler，产品不改、不重跑Plan/full。

事前另登记新CLR `C:\Users\17559\AppData\Local\Temp\etgm-676-20261107-1210-p224-clr-r2`，原失败根不复用/覆盖；通过后才首次执行已登记未创建的il-r1。同一九负控/双序判据不变，旧编译失败完整保留。

Volta独立实际入口CLR12:09:09.602、IL12:09:25.400各main0/EtG0/csc0，新根不存在，阶段均exit0。原JSON/log已回读：新CLR双序各**54/0**；九负控各双序compile0/test1普通FAIL，去角色源8、去stat源14、去world15、错当前角色2、漏stat消费9、无session吞4、重复副作用7、错增量4、无End客户端门2。去角色/错角色仅16项、去stat33项，其余54项，明确普通失败提前退出，不以异常代红。NoEndClientGate只有CS0162不可达warning。

只读IL **25/0**，核原两iterator栈、本人角色副作用、原session提前Ret、候选hook/consumer/224；Cecil原Module只读不是原生。12:11后main摘要忙只是新入口门，命令者已确认此前两段实际完成，不重跑/改写旧r1。

12:11–12:46主会话持有main摘要/玩家反馈专题，仅read/Issue。期间新登记#679 Convict、#680 Marine、#681 Hunter原账，均0/4、无产品/测试/PR，不扩入本补丁。12:46:11其正常提交8437eb87仅两文档；12:46:42实际fetch确认maintracked0/EtG0且与origin一致。12:47:57/12:48:11分别fresh门、明确43路径/index安全与本产品merge commit98e33ac0；12:48:44正常merge最新main，只短状态冲突，保两方现边界/PR641220和642/646更正。仅文档接齐，不改已编译产品或重跑窗口，实际draft仍待创建。

12:49:44/59 freshmain0/EtG0明确三文档stage/index安全及正常merge commit，12:50:13 fresh门仅topic正常push，两个待推commit逐个现役安全检查，远端tip一致。再次119开放PR实源224无占后实际建PR683，open/draft/unmerged，base必要PR674，32相对父路径与远端三产品source/224已回读。S2此时才勾，#676为2/4（本轮+1），#554仍2/4(+0)；父644/663/670/674全open，未推main或合并。

## 未验证与清理

**未验证，需实机并先备份存档**：正常双端/四人Pilot真实终点、各账号本人角色/两world原调用/原stat一次及衣装/tempEevee、正常退出持久化、非Pilot/失败/晚入/换run或binding负控。N1/N2本会话不执行，既不游戏Steam启停/结束进程，也不操作复制玩家档/真实writer/部署/合并/关票/main/Release。未用WINDOW，N/T不适用。

新五根12:13仅读核绝对路径/本人owner/祖先和后代reparse0/外部consumer0，保私有399候选及原轻量JSON/log。12:51仅针对本676 CLR r1/r2和IL可再生EXE、复制工具DLL/source的删除在CreateProcess前被策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**；未执行/未删，不换shell/拆项/搬移/重试。残留执行副本不全冒必要证据，清理拒绝不降低验证结论。

旧634/661/665/671拒删及655local哈希阻断完全排除，不续删。本人676树在磁盘无local/.codegraph，历史tracked local全skip-worktree而未物化，正常remove不触其内容；源码由已同步主题/PR承载，后续需从新合法候选重生输入。最终文档正常同步后核clean/owner/依赖再移除，不冒已清或原生通过。
