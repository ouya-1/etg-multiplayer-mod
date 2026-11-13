# #699 Cultist到达两旗

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各32/0，二十二负控case及只读19/0，原单yield/两旗不等于通关。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

## 范围与父候选

本票只B38两个世界旗：`COOP_PAST_REACHED=100000`、`ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK=177000`。逐项裁定均为**全队共享 / 回写各自存档 / 降级现普通Ark团队胜利 / 对象不适用**。不新增fs_coop入口，不将到达当Cultist完成或冠军。

主树/远端基线`fb92a9be`（main产品707/155）；独立分支`fix/699-cultist-arrival-progress`先正常承接PR697内容链，再正常合入PR657决斗`fe9aaaf8`，保全部父功能。候选233/0.233.0已交[实际draft PR703](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/703)，base PR697，24路径；PR657为额外必要前置，不能单装main或据此自动合并父PR。四源本票增量18增5删，不把父决斗实现算成新功能。

## 原版事实

- `decompiled/CoopPastController.cs:10` Start启动HandleIntro；`:121`一yield，`:122`原淡入，`:123`、`:124`两旗，`:126`以后才双玩家/对白，`:147`才PVP。两旗无连接人数、配对成功或胜负门。
- 原`:96`固定Cultist1000属Outro完成，真假胜者分支都会走，**不在本票范围**；不补stat50。
- `decompiled/GameStatsManager.cs:450` true先加入可序列化`m_flags`，再走`HandleFlagAchievements`，两到达旗不命中实际成就分支。`:201`另负责Save，本票不额外调用保存。
- wiki [The Cultist](https://enterthegungeon.wiki.gg/wiki/The_Cultist?action=raw)经Jina只读200：Number2/Sunlight为到达，完成衣装无论谁胜；皮肤表另写reach，精确writer时点按原source，不能据wiki推提前授完成。

## 最小实现

- `src/EtgMultiplayerCoopPastDuel.cs:104`沿原Suppress判定：不抑制仍走原Start；抑制只host在原控制器启动`ShareCoopPastArrival`，client不启动。`:112`仅一yield后按原顺序两次SetSharedBossFlag。C#5不能内联iterator，该协程是保yield所需，不增bool/ready/人数门/guard/trycatch。
- `src/EtgMultiplayerMod.cs:1529`现world matcher挂原HandleIntro真正MoveNext，覆盖原Start被放行的合法source。同次Start两支互斥；不在每match的Begin/PresentIntro/CompleteFinal写到达旗。
- `src/EtgMultiplayerBossFlagProgress.cs:31`唯一世界集合30→32，kind0/E9/EA原长度与run/binding/固定观众/eventId/ACK/retry不变；六Past/Hell/meta不改，无新opcode。
- PR657既有死亡认领、reason3结算、网络接收与清理，以及main707围巾/踢击/身体缓存均保留。不会删除父版既有防护，也不为理论重入新增防护。

## 验证与边界

当前 **2/4**：S1独立`STATIC_LIMITED_CONFIRMED`；S2新离线及actual draft703已回读open/draft/unmerged，原生N1/N2未勾。独审先前`STATIC_PARTIAL`保留，新轮只补未读原GSM及六父接线；静态不代真实发收或保存。

新输出事前登记：`%TEMP%/etgm-699-20261107-1545-p233-{plan,full,clr,il}-r1`。独立执行结果：Plan/full均404源、63资源、18引用；full exit0、0诊断/73warning，候选私有保留；CLR双安装序各32/0，11负控双序均compile0/test1且具名FAIL；Cecil只读19/0。旧窗不重跑，新窗结果不代原生。

CLR编入完整E9/protocol/policy/reliable-stream和原决斗生命周期安装器、四prefix、scene/suppress及新增iterator；GSM、账号、调度器、导演与网络均假类型。父Mains不执行。假GSM评估计数不是实际成就（两旗原分支无成就）。每match无source按静态/IL验证，不声称这个CLR执行完整四人决斗；真实一帧与所有相位未验。

**未验证，需实机并先备份存档**：正常双/四端到达各自两旗、实际时点/退出保存；非到达、原Ark降级、别的Past、等待对手、换match、晚入与binding/run负控。不传送、强开门、强杀或改档制造通过。本会话不执行原生/Steam启停/真实GSM/Save/platform，不操作或复制玩家档。未用WINDOW，N/T不适用。

## 真实停点与清理

上一轮15:27编辑前门main0/EtG0；EtG于15:31启动，两个未运行测试初稿及摘要实际15:34写入，仅本人独立树但与游戏重叠。首次检测后已停手并记票，不隐去或改成全程合规；四产品写入在15:22，早于游戏。未影响共享产物/主树/存档/部署，也未编译运行。15:40新Goal轮实核EtG0后才继续，修摘要8221B超限29B，不改写旧事实。

产品提交`4c89c6dd`与父承接提交均已逐个安全检查、正常topic push并核远端一致；main仍`fb92a9be`未由本会话推送。早先UNSYNCED已解除，旧停点保留。源码树待本轮中文摘要同步、clean/依赖核后正常移除。

本轮新四TEMP根独立只读核绝对路径、owner、祖先与后代reparse0、外部消费者0。仅CLR/IL再生源码、复制DLL及EXE的一次删除命令在CreateProcess前被工具拒绝，**CLEANUP_BLOCKED_TOOL_POLICY，未执行/未删除**，不换shell/入口/拆项/搬移/重试。plan/full私有候选及JSON/log保必要证据；残留执行副本不是都必需，不能称全部清完。builder scratch已正常清，旧拒删范围不续删。未WINDOW。
