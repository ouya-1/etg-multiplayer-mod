# 当前项目状态

2026-11-24。**全量同步**未完。

## 检查点与发行

- **全量静态审查（2026-11-24）**：用真实 `Assembly-CSharp` 反射索引核验 1543 处 Harmony 挂点（0 处目标缺失）、5 处内部迭代器名、218 行出站策略与 196 条入站白名单（无「能收不能发」）。六票已合关：
  - #1446/PR1448：README 最新下载从 v0.330.0 修到实际 v0.336.0；退役结算自绘面板遗留 409 行、前厅大厅 28 个死字段、AllocAttribution 零读写字段等。警告 **101→59**。
  - #1447/PR1450：九个「只打印不自增」的诊断计数器——3 个补真实自增点、6 个退役；`goopRepairGaveUp==0` 的恒真断言改为可失败断言。警告 **→50**。
  - #1449/PR1455：16 个夹具不再硬编码兼容代 281/336（实际 345）；9 处过期 kind 上界 `Range(11,245)`→`Range(12,244)`。16/16 runner 全绿。
  - #1451/PR1454：`0xF0` GunSoulReset 的 `IsCompletePacket` 从无条件 `return true` 改为真实长度门，5 项负控覆盖。
  - #1453/PR1456：退役 `ShrineUseLedger.Relays`（重复僵尸计数）与恒 false 的 `settlementPanelRetired` 死标志。
  - #1408/PR1452：修正 v0.336.0 累计说明「五项修复却列九类」的措辞。
  - 全部仅源码/离线，**实机未验**，未部署、未发行；560 源 0 错、警告 50、opcode 219/219。

- [枪械道具审查](gun-item-audit-20261123.md)：#1387/PR1388、#1389/PR1391、#1392/PR1393、#1394/PR1395、#1396/PR1397已合关（各3/4，离线/负控全过，实机未验），检查点`572bece3`。
- [流程复审](level-flow-review-20261121.md)：PR1371修Rush离场；PR1373修巫妖客机悖论；#1374修故障箱客机转发2/3，离线143/0、负控1，TEMP清理BLOCKED。教程/鼠锁/Coop缺证，旧FAIL/BLOCKED保，未实机。
- [敌人同步全量复审](enemy-sync-audit-20261122.md)：毒火 #1438及同伴目标 #1441已合关，main345。狼 #1444/PR1445候选346，接入另一会话#1448清理后561源0错59警；End事务59/0、LifeOrb31/0，完整生命周期/图标验证进行中0/3。另一会话负责#1447诊断。Blue反击、Charm/Cheese及变形音画仍缺，全量未完、实机未验、未发行部署。
- [玩家反馈](player-eight-feedback-audit-20261121.md)：#1355/PR1356已合关2/3，compat332，549源编译/836项过；七旧票已合关。丢弃未定因，实机未验，旧失败/清理BLOCKED保。
- [近战复审](melee-audit-20261120.md)：八票已合关，真实ActorName倍率已补修#1329；仅源码/离线。65刀圈、539尸体弹、Owner/Agunim/旧FAIL保留。
- [敌怪三轮](enemy-animation-review-r3-20261120.md)：PR1321合关；#1312保2/3、#332仍8/33；PR1379的ID0终态由PR1411整合，实机未验，旧FAIL/清理BLOCKED保。
- [敌人同步复审](issue-displacer-image-fade-20261123.md)：#1406/PR1407已合。**v0.336.0已发**：#1408/PR1409、Release15/tag`v0.336.0`@`64575cb0`；[说明](RELEASE-v0.336.0.md)、[证据](evidence-release336-20261123/verification.md)。551源0错101警，Build452/Verify443、下载443过；实机未验、清理BLOCKED，全量审查续。
- [Steam卡顿审查](steam-stutter-audit-20261120.md)：PR1284已合、#1273–#1283按源码口径关票，随325发行。实机未验、未部署，#377/#8及旧FAIL保留；不宣称卡顿全部定因。
- [开放票复核](open-issue-review-20261120.md)：50票/1041评论核完，PR1272合、11关/39开。compat324修#491/#509/#640/#642/#647/#916，补#1159；#928/#942/#598收尾。#491/#509各2/4(+2)，#916为0/8，其它勾选保原。544源0错102警，独核/离线完成；壁链runner清理失败、旧FAIL保留，未实机/部署/发行。
- [弹幕暂停时钟](issue23-projectile-motion-20261015.md)：PR1403由PR1411整合，34/0；#23仍0/0(+0)，#33几何/压力及实机未验。分裂出生、传送、目标集合及无Owner敌弹见敌人复审。
- 正式安装仍**271**，[部署/回退](evidence-release271-20261113/deployment.md)另授权；发行不替换插件。[台账](RELEASES-LEDGER.md)。
- 会话/大厅/救援/重连/HUD结算已有，非全量终验。默认`LegacyP2P`，Sockets显式选；主机仅楼层边界恢复，Boss身体不代附属/特殊路线。
- [丢弃共享](player-drop-sharing-audit-20261117.md)12票PR合关；1208离线3/3、1209退役2/2；存心2/3及清理BLOCKED保，实机未验。
- [死亡与救援](player-death-audit-20261117.md)：#1212–#1219及#413已PR1220合关；#413保3/6、旧失败及实机缺证保留。救援3秒/范围2.5；死亡重连不免费复活。
- compat322，532源编译过；#1259/1260/1258已PR1261–1264关：鼠层65+重连51、纹章147、暂停233/0离线过，双端未验。[#1159](issue1159-matter-antimatter-20261119.md)离线24/24与基线负控过，双端未验。
- [五项反馈](player-five-sync-audit-20261119.md)：#1265/#19合于PR1269；#1266/#1267/#1268/#1270合PR1271，compat323。542源编译、协议/离线独核有限接受；旧FAIL/INFRA与清理BLOCKED保，实机未验、未部署。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23 已收口（关闭）**。严格同seq配对16,470对，clip/帧差达标；原v7 FAIL/max12保 | [配对方法](issue369-child-anim-strict-20261102.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。四色clip/帧差与碎片簇达标；失败条款保留 | [窗口](issue135-clean-window-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n`9项迁移15–109ms、0xD4配对39/39 max78ms；末项**#213**判据1成立 | 仅本票判据，不代各族战斗。[记录](issue213-no-form-controller-20261102.md)、[覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | **6/6，已关闭**。原版黑化血条N/A；音频/骨屑/ambient、两族phantom部件与舱盖/pop/可见排气按原票收口 | 旧204条emission统计差、FAIL及像素/枪精灵边界保。[排气](issue318-exhaust-visible-recompute-20261106.md)、[黑化](issue318-jammed-replica-parts-20261103.md) |
| [#623 高级龙死亡材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/623) | **3/3，已关闭**。第1项A同sprite454/material-633108、alpha0.036→0.259，verifier confirmed；第3项w3双端RoarDummy alpha0→1（同entity/partKey/sprite），root退役`retired=1/material=0` | 修复工作分支**未进PR641 head、未部署**；w4已并main复验，跨端同刻/异地四人未验。[w4](evidence-623-w4-20261110/summary.json) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | **8/33（本轮+0）**；PR1380由PR1411整合、未部署。#613–#616/#620为2/3，#623/#612为3/3关 | #93四名震屏转发、18秒归属；离线32/0，未实机。[R3专题](enemy-animation-review-r3-20261120.md)；旧FAIL/缺证保留 |

未重核按实时票面，小怪/Boss优先，#21/#389暂缓。#368收口不含重开#182/#194；#194为1/2，#182**2/2已关**。UNCOVERED(particle-offset-residual-80.6%)：客机粒子散布约主机2.7倍，仅解释19.4%，余未归因；未见画错。`707be705`（协议155/0.155.0未部署）：#643围巾**2/4（+2）**；#642/#646窄修独核仍**0/4**。[候选](player-feedback-candidates-20261107.md)。

**PR/无PR积压**：[台账](issue411-pr-backlog-20261111.md)。9PR经#968合main；#969/#971合关；#457PARTIAL、#609未实现。原530/532、550/653链合关2/4，911/912合关3/3。Meduzi入场音频已合、图标材质待核；928审查4/4、942为2/2按本轮复核收尾，未证候选不改通过。[八反馈](player-eight-regressions-20261114.md)。

**[弱网审查](weak-network-audit-20261112.md)**：[#899/905](weaknet-audio-relay-end-20261113.md)已PR910合关3/3(+0)；#898/904合关3/3(+1)，binding缺证；#887/900 1/3、#892/901 2/3；#860/894诊断48/3FAILED、未修0/3。[#906/913](weaknet-audio-cold-capture-20261113.md)已合关3/3(+0)。#710仍open：pending expiry只挡cut不证明停装，旧哈希门`BLOCKED/NOTRUN`。

## 待验收

- #766/#769已PR776合关3/3(+0)；真实币同步及原BLOCKED未验。PR698/#695/#711/#713/#714已关停，卡顿根因与GC残差未归因。[专题](issue695-native-gc-20261108.md)。
- #5–#13、#14/#15及#372–#377按实时票面；同伴/orbital/音频/特殊路线/统计结局不能缩出目标。公网Steam、异地四人、正常难度全流程及全Boss像素/死亡生命周期**未重新验收**。
- 旧失败/清理BLOCKED保留；性能候选`TickEnvironmentSends`的`RemoveAt`仅在无现役帧证据下登记，不按理论改。

## 后续维护

#1158复核已PR1160合发315；武器1144 3/4、667 2/4、商店0/4、枪魂0/4、1134 1/3保。实机未验，安装271。[历史](../history/INDEX.md) · [发行](RELEASES-LEDGER.md)。
