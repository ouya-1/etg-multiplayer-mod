# #671：Super BossRush 原直接10霸权币

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各61/0，十四负控case；旧IL28/1 FAILED不重跑，仅新session-return1/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

更新：2026-11-07。关联 [#671](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/671)、#554 B08、#665、#661、#615、#508、#355。当前 **2/4（本轮 +2）**，S1有限STATIC、S2离线及实际[draft PR674](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/674)回读已收，N1/N2本会话不执行。

## 原来源与裁定

仅原直接 `TrackedStats.META_CURRENCY25 / 10f`：**全队共享 / 回写各自存档 / 支持 / 对象不适用**。事件当时在场账号各增原10，host原写一次，旧余额不复制、晚入/离线不补历史。与两世界旗30023/19705、本人1100、Past、物币拾取/花费/历史独立，不改入口/金额/原模式资格。

- [Boss Rush wiki原文](https://enterthegungeon.wiki.gg/wiki/Boss_Rush?action=raw)本轮Jina200实读：普通不掉霸权币、普通奖励/费用；未讲Super直接10，不据wiki冒证数值。
- `decompiled/InfinilichDeathController.cs:212/:227/:231/:247/:259/:264/:265/:266`：death→Clockhair→本人1100→Eevee可能先restart退出→Super分支两原旗→直接10→胜利。
- 原MoveNext唯一stat调用`@03b4`、receiver GSM.Instance、stat25/float10；mode3门`@0341/@0346/@0347→0437`，两flag`@0393/@03a3`与1100`@012e`不混。source限定同一方法不是监听全部meta。
- `GameStatsManager.cs:140/:422/:424/:428/:430/:431`：无session正常返回但不Increment；有session且固定合法10才Increment。`:589–607`仅累加字典读取，不切换session；`GameStats.cs:23/:91/:95/:99`原读/增量，`GSM:316–332`结束合入本人历史。不能以调用返回或UI猜授。
- #508 E7只15个原+1stat，不含META；`CurrencyPickup.cs:126/:128/:131`物币本人拾取不等本直接奖励，#355有限真实位姿/拾取验收不重做。

## 候选与最小实现

11:00:34/37 freshmain0/EtG0从origin/main创建本人稀疏`etgm-671-audit`，正常merge本人PR670 `740efea1`（含PR663→PR644 host-only终体）。创建时origin已由他人更新到`cb4f79be`/153，非此前读到的`d88ebf67`：11:00:35 reflog、实际HEAD与原builder sourceHead均确认，包含#640/647本机门/去重修复。只Mod/Protocol版本冲突，11:02:02 fresh门保main两通道/旧注记及父全部产品，版本223。未改main/父/他人工作；后续main `2764a75e`/154不自动算本候选已接。

PR644 client原OnBossDeath被prefix拒绝，Outcome只走结算，没有直接10消费；本票必须带必要父，不单装main旧generic链。Orca协调572使用222/D9，本票223/E9kind2无新opcode；Mod仅原Infinilich第三hook与版本，World/Policy等仅正常merge两侧已有接线，不抢572产品。

- `src/EtgMultiplayerBossFlagProgress.cs:106`精确`RegisterStatChange(TrackedStats,float)`同栈transpiler，只装原Infinilich生成MoveNext。
- `src/EtgMultiplayerBossFlagProgress.cs:124`在同manager原调用前读IsInSession，始终调用原writer一次；原有session且正常返回、现host活动会话才发布kind2。无新mode/金额/角色/存活门。
- 原20B E9/12B EA、观众/run/eventId/去重/ACK/重试复用；kind0世界24/kind1仅1100不变，kind2单包边界仅25，消费本人原+10。未applied的kind2无session时不调用零增量writer、不applied/ACK，留既有retry；已applied重复仍ACK，不加readiness/TTL/全局scope/reversepatch/通用meta引擎。
- 主机与客机IsInSession各是本端原零增量分支及持久化边界，不是层层重复校验。业务完整source绑定成立，不用高概率/罕见异常新防护替代。

## 独立静态与新验证

Newton严格无工具设计审接受固定25/10+原active+正常返回的有限源推理，点明client无session返回不能ACK。Mendel审实际diff STATIC可用；附带“plugin==null可删”已由Planck独立核原Awake先Instance=this后装hook、OnDestroy未unpatch及Unity destroyed-null反驳，沿现活动发布边界保留，不新添guard。无工具审不代编译/测试/原生。

11:08:31/11:09:29合法fresh门写当前父假类型/版本兼容与新CLR，11:12:45/11:14:10合法门补runner/只读IL。busy期间只read/Issue，无绕门。父Mains及已结束665/661结果不重跑；新增测试自己的真Harmony三transpiler两序只patch普通CLR假iterator，实际GSM/游戏/存档未执行。

11:16:07 freshmain0/EtG0/csc0，四新TEMP `etgm-671-20261107-1118-p223-{plan,full,clr,il}-r1`事前均不存在。独立命令者依次：

1. 现役无hash `etgm-414-audit/tools/build_review_candidate.ps1`，本人src，PlanOnly再full，独占输出/只保私有DLL。
2. `tests/test_super_rush_meta.ps1`：完整产品/Protocol/Policy/ReliableStream，三family两序；七产品负控去source、host无session发、client无session吞、漏消费、重复副作用、金额1、漏binding，须compile0/test1普通FAIL。
3. `tests/test_super_rush_meta_native_il.ps1`：Cecil只读原Module/候选，不执行GSM/Save/platform或Unity，不冒patch后原生运行态。

独立实际Plan11:17:17、full11:17:34、CLR11:17:44、IL11:17:59各freshmain0/EtG0/csc0；Plan397源/63PNG/18引用、ran=false/ok；full397源0错73既有warning、自然EXITED/exit0/drained。原JSON/log已回读，sourceHead实为cb4f79be，未据错旧基线冒证。

新CLR两序各**61/0**；七变异各双序compile0/test1普通FAIL：去source为23项/12FAIL（缺事件后显式普通退出），其余61项，host无session发1、client吞4、漏消费8、重复6、金额1为6、漏binding1。父Mains与旧窗口未运行。

原Cecil r1 **28项/1FAIL**：`native-register-retains-no-session-log-and-skip-branch`误要求Br/Br_S；11:19原Module只读证明`0001 ldfld session→0006 brtrue0016；null→0010 LogError→0015 ret；nonnull0016→原合法值门→004f Increment`，实际是提前Ret不是无条件Br。其余27PASS不改；产品不因量具误断言修改。当前checker仅纠正该谓词为真实field/Brtrue目标/相邻ldstr→LogError→Ret，原28项不重跑、不冒28/0。

独占`etgm-671-20261107-1122-session-return-r1`新单项只读补证独立执行exit0、**1/0**，首跑前PS7/main0/EtG0/csc0/新根不存在，原result已回读。Hooke独立无工具确认旧谓词与真实分支不符，补证使用明确邻接和target==Ret.Next，不靠松Any放水；不是原生或重新运行原28项。

S2仅在补证和actual draft回读后才勾。11:25:17/20/36各freshmain0/EtG0，明确38路径（必要父导入及本票）stage/index安全/commit、唯一待推merge commit安全检查及正常topic push，远端tip一致。PR674以`fix/665-shared-super-completion`为base，open/draft/unmerged，相对父31路径全部回读；三产品本票净41增5删之外为正常main整合与测试/文档，远端223/第三hook/kind2与session门确认。父670/663/644保持open，不推main；source/CLR/原IL存在不代真实网络/账号/时序/落盘。

## 未验证与清理

**未验证，需实机并先备份存档**：正常双端/四人Super原终点、各账号原10与不同旧余额、原Clockhair/入口/存档持久化，N1/N2本会话不执行。未启动游戏/Steam、不结束进程、不玩家档操作/复制、不真实writer/部署/合并/关票/main/Release。未用WINDOW，N/T不适用。

新四输出11:23仅读核绝对路径/本人owner/祖先和后代reparse0/外部消费者0，保397源候选与原JSON/log、单项补证结果。仅新CLR/IL可再生EXE、工具DLL与source副本的删除在CreateProcess前被策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**，未执行未删、不换入口/拆项/搬移/重试；这些残留与最小结果用途分开，不冒全部保留必要。

旧665两轮/661/634拒删及655local哈希阻断全排除，不续删。源码/测试由主题/PR承载，不依赖无local/.codegraph的稀疏树，最终正常同步后按clean/归属/依赖核查移除。A–D整体未完，B47矩阵不是功能率；下一项为Past各角色个人原账与当前降级入口，机制导演仍另会话，不重复本两Super票。
