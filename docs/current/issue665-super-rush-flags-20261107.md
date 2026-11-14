# #665：Super BossRush 两原完成旗

## 当前280真实祖先组合（2026-11-14）

从已接受mainb801cc46/compat275正常融合本票原PR及十一真实祖先；kind2..10保当前Day1、原角色/数值/writer资格，未重做Past路线或加存活门。当前进度：已勾2/4（本轮+0），原未验框/FAIL/BLOCKED保留。

实际本套：两个序列各43/0，十负控case及只读18/0。十套合168负控中58提前返回、无末尾SUMMARY，不冒全部完整末尾；各序列数量不是跨序列累计或功能率。组合完整482源编译0/101警告，源码与分轮原文限定独核完成，见[原轮](evidence-final280-20261114/round1.md)、[补项](evidence-final280-20261114/round2.md)。

本组合已由原PR707正常合入mainb6b1e24c，本功能票按授权行政关闭、原进度2/4（本轮+0），源码已合入、实机未验，不补N/关父。实机/平台/存档/Steam/正常四端未验，正式271不动，未用WINDOW。下列原冻结检查与失败保留，不改写。

更新：2026-11-07。关联 [#665](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/665)、#554 B08、#615、#661。当前 **2/4（本轮 +1）**，S1沿原STATIC，S2新221离线及实际[draft PR670](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/670)回读已收；N1/N2本会话不执行。

## 裁定与范围

两项均 **全队共享 / 回写各自存档 / 支持 / 对象不适用**：

| 原永久旗 | 当次资格 | 多账号处理 |
| --- | --- | --- |
| SHERPA_SUPERBOSSRUSH_COMPLETE30023 | 原Super终点真实SetFlag | 事件当时在场账号写本人同名位 |
| BOSSKILLED_SUPERBOSSRUSH19705 | 原同分支后继SetFlag | 各账号原writer一次，不复制旧档 |

不含直接10meta、角色1100、TIMES_CLEARED、普通BossRush或个人Past；不改入口六旗/角色/存活/费用/奖励值。两旗不等于B08整体或Super正常通关验收。

## 原生事实

- [Boss Rush 原wiki](https://enterthegungeon.wiki.gg/wiki/Boss_Rush?action=raw)经Jina200已读，只证普通入口/费用/Bracket Key/no DPS；未讲Super奖励，不能冒其证实本项数值。
- `decompiled/InfinilichDeathController.cs:212`死亡迭代器：`:215`death等待→`:227`Clockhair→`:230`本人1100→`:231`Eevee可能提前新局→`:259`原Super分支→`:264/:265`两SetFlag→`:266`10meta→胜利页。
- 只读原IL：MoveNext `@0341`读mode、`@0346`常量3、`@0347 bne.un @0437`跳过Super尾段；两原GSM/30023或19705/true writer在`@0393/@03a3`；`@03b4`独立stat25/10，`@0480`Eevee130001。
- `@012e`是精确两参数`SetCharacterSpecificFlag`，不是`SetFlag`；world/personal的两个`Calls(MethodInfo)`互斥，双顺序逻辑同映射。先前混淆方法名/独立receiver22的静审意见分别被Russell/Copernicus独立证伪，未因此添加offset matcher或guard。
- `brave_resources_001`仅读9337个MonoBehaviour的direct m_prerequisites，30023/19705零匹配、读失败0；不是全consumer不存在证明，不因此免个人账。

## 基线与最小实现

10:17:37/39分别freshmain0/EtG0，从origin/main `5e83d57c`建本人稀疏`etgm-665-audit`，正常ff自有 [PR663](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/663) `0cea1517`；无local/.codegraph。主树他人提交`0930799b`/#639/152，随后自行正常同步远端；本票不代推或覆盖，候选不含#639新增产品。

PR663含#504 E9与PR644 host-only终体前置；`src/EtgMultiplayerPastScene.cs:91/:98/:157/:161`把client原OnBossDeath截断。旧generic仍在源码中但调用已patch的方法，不应删旧产品；main旧缺证不洗绿，**本票不能单独装main，必须含父**。

114开放PR实源当时220未占；10:32提交前115PR刷新发现PR641新占220，本票改 **221**，不改他人/父或旧r1结果。10:21 fresh门后三产品路径 **6增3删**：

- `src/EtgMultiplayerBossFlagProgress.cs:27`只加两enum，原单一sharedBossFlags从22→24；发送判断与收包边界同时用此字段，不另收端表。
- `src/EtgMultiplayerMod.cs:1468`对原Infinilich生成MoveNext再装既有BossFlagProgressTranspiler，原HellClearProgressTranspiler保留。
- Protocol/plugin现 **221 / 0.221.0**；E9仍20B、EA仍12B、kind0世界/kind1仅1100、原观众/run/eventId/dedup/ACK/retry不变。Eevee被同栈包装但本地原写一次/非白名单不发布；META未截。无新helper/guard/writer/ledger/hash/格式。

实际stacked draft PR670以`fix/661-personal-hell-clear`为base，只审本票13路径增量；父PR663/644与本PR均open/draft/unmerged，不推main/Release/部署。10:43:09/12 freshmain0/EtG0明确stage/index安全/commit，10:43:40 fresh门后唯一新提交安全检查与正常topic push，远端tip一致；API逐文件及远端两hook/两enum/221回读，不把父main冲突擅自合并。

交付后主树他人#640/#647新改动期间仅read/Issue，未绕忙门；10:54:25 freshmain0/EtG0后才补本两文档。主线/远端已由他人同步`d88ebf67`/153，本票不含#639/640/647新增源。Orca协调确认#572自行避让已发布221、另核222，彼此不抢树；本票未改World/Policy/dispatch/shape/Peer接线，只有Mod/Protocol版本行未来整合需处理。

## 验证范围与状态

Kierkegaard严格无工具对真实三源diff STATIC接受，无具体缺陷；不代测试。原#504/#661已结束52/64/17/24窗口不重跑，当前父测试只假enum/版本期望兼容新候选，不改冻结结果。

新独占TEMP根`etgm-665-20261107-1028-{plan,full,clr,il}-r1`事前均不存在，独立执行者逐阶段freshmain0/EtG0/csc0：

- Plan/full只现役无hash`etgm-414-audit/tools/build_review_candidate.ps1`、本人src，full只保私有候选。
- 新完整E9/Protocol/Policy/ReliableStream与真实Harmony，只patch普通CLR FakeSuperRushDirector生成MoveNext；world-first/personal-first两个新进程，父Mains不执行，GameStats/资格/peer/time/transport明确替身。
- 五mutation（漏30023、漏19705、去world hook、去world consumer、重复副作用）各双顺序，compile0/test1普通FAIL才算负控捕获；不以编译红冒成功。
- 新Cecil仅读原Module及候选，不执行原game/iterator/GSM/Save/platform；原source/未patch IL不冒真实Harmony runtime终态。

实际独立门时间：Plan10:28:29、full10:28:37、CLR10:28:52、Cecil10:29:18，四阶段自然exit0。Plan原JSON ok/393源/63PNG/18引用、ran=false仅输入；full compiler EXITED/exit0/drained、0诊断73既有warning，唯一私有DLL未部署。执行者“Plan result已不可读”误述已主线程回读原JSON证伪，未重跑或改原结果。

CLR正控两安装顺序各 **43/0**；五mutation每种双顺序均43项、compile0/test1普通FAIL：漏30023 **17**、漏19705 **17**、去worldhook **17**、去worldconsumer **7**、重复副作用 **4**。原日志已回读，父Mains与旧窗口未执行。新Cecil **18/0**、compile/checker0，只读原IL与候选hook/集合/消费接线，不是原生Harmony执行或持久化。

以上原220/r1结果不代221。全新四根`etgm-665-20261107-1034-p221-{plan,full,clr,il}-r2`事前登记不存在，独立命令者首次核221：Plan10:35:13、full10:35:28、CLR10:35:44、IL10:36:00各fresh0/0/csc0、四自然exit0。新Plan/full393源/63PNG/18引用，full0错误73既有warning、EXITED/drained；两顺序各43/0、五负控各双序17/17/17/7/4普通FAIL、Cecil18/0。原JSON/log已主线程回读，业务/判据不变，未重启/覆盖r1或父窗口；仅221本轮新结果。

S2在actual stacked draft回读后才勾。真实正常双端/四人、原Clockhair/入口、本人binding/存档持久化均**未验证，需实机并先备份存档**。本会话不实机/进程启停/玩家档操作或复制/真实writer；未用WINDOW，N/T不适用。

## 清理

r1四根原只读盘点保留；其CLR/IL执行工具与source副本删除在CreateProcess前被策略拒绝，**CLEANUP_BLOCKED_TOOL_POLICY**，未执行未删、不换法/搬移/重试。旧220结果、DLL与拒删残留不改。

r2四新根10:42只读核绝对路径/本人owner/祖先及后代reparse0；consumer1是盘点pwsh自身，10:46排除当前盘点进程后外部消费者0。仅新CLR/IL可再生EXE、工具DLL与source副本的删除命令也在CreateProcess前被策略拒绝，整条未执行，未删除、不重试/拆项/搬移。原JSON/log、221唯一候选及全部未清副本保留，清理不改判定。源码/测试以已同步主题/PR保留，稀疏树无local/.codegraph，不承担后续运行输入。

旧661策略拒删TEMP、未知tmp与655local哈希入口BLOCKED完全不碰、不续删。旧失败/违规和本票实际失败不得洗绿；A–D整体未完成，B47矩阵不是功能率。
