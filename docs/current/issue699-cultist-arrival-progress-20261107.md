# #699 Cultist到达两旗

## 范围与父候选

本票只B38两个世界旗：`COOP_PAST_REACHED=100000`、`ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK=177000`。逐项裁定均为**全队共享 / 回写各自存档 / 降级现普通Ark团队胜利 / 对象不适用**。不新增fs_coop入口，不将到达当Cultist完成或冠军。

主树/远端基线`fb92a9be`（main产品707/155）；独立分支`fix/699-cultist-arrival-progress`先正常承接PR697内容链，再正常合入PR657决斗`fe9aaaf8`，保全部父功能。候选233/0.233.0，最终PR应stack在PR697；PR657为额外必要前置，不能单装main或据此自动合并父PR。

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

当前 **1/4**：S1独立`STATIC_LIMITED_CONFIRMED`；新离线已完成，但S2还需actual draft，原生N1/N2未勾。独审先前`STATIC_PARTIAL`保留，新轮只补未读原GSM及六父接线；静态不代真实发收或保存。

新输出事前登记：`%TEMP%/etgm-699-20261107-1545-p233-{plan,full,clr,il}-r1`。独立执行结果：Plan/full均404源、63资源、18引用；full exit0、0诊断/73warning，候选私有保留；CLR双安装序各32/0，11负控双序均compile0/test1且具名FAIL；Cecil只读19/0。旧窗不重跑，新窗结果不代原生。

CLR编入完整E9/protocol/policy/reliable-stream和原决斗生命周期安装器、四prefix、scene/suppress及新增iterator；GSM、账号、调度器、导演与网络均假类型。父Mains不执行。假GSM评估计数不是实际成就（两旗原分支无成就）。每match无source按静态/IL验证，不声称这个CLR执行完整四人决斗；真实一帧与所有相位未验。

**未验证，需实机并先备份存档**：正常双/四端到达各自两旗、实际时点/退出保存；非到达、原Ark降级、别的Past、等待对手、换match、晚入与binding/run负控。不传送、强开门、强杀或改档制造通过。本会话不执行原生/Steam启停/真实GSM/Save/platform，不操作或复制玩家档。未用WINDOW，N/T不适用。

## 真实停点与清理

上一轮15:27编辑前门main0/EtG0；EtG于15:31启动，两个未运行测试初稿及摘要实际15:34写入，仅本人独立树但与游戏重叠。首次检测后已停手并记票，不隐去或改成全程合规；四产品写入在15:22，早于游戏。未影响共享产物/主树/存档/部署，也未编译运行。15:40新Goal轮实核EtG0后才继续，修摘要8221B超限29B，不改写旧事实。

本人源码树当前是活跃未交付输入，不能先删。旧及新拒删TEMP不续删、不换入口；本轮新测试产物结束后另按绝对路径/owner/reparse/活跃消费者与证据需求核清，结果待登记。未推的父承接提交目前UNSYNCED，不声称已交实际PR。
