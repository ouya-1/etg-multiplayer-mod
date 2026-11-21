# 当前项目状态

2026-11-22。**全量同步**未完。

## 检查点与发行

- [流程复审](level-flow-review-20261121.md)：PR1359/1362/1364/1366/1368七票已合、compat334；坑324/终局255/Rush300/29控/551源及结算296/终局255过。**#1370/PR1371待审**：冻结Rush/Super首层自动启动，foyer399/0、floor300/0、551源/99警告，S1源码1/3、S2独核缺、R1未实机。教程/鼠锁/Coop缺证，旧FAIL/BLOCKED保。
- [玩家反馈](player-eight-feedback-audit-20261121.md)：#1355/PR1356已合关2/3，compat332，549源编译/836项过；七旧票已合关。丢弃未定因，实机未验，旧失败/清理BLOCKED保。未部署发行。
- **v0.330.0已发**：#1339/PR1340、Release13，tag`1a86def2`；compat330/wire255，桥ABI4/buildId2026112001。[说明](RELEASE-v0.330.0.md)、[编译/双包/实际下载独核证据](evidence-release330-20261121/verification.md)。HCP16/CJ17/NPC2保持；实机未验、正式271不变。
- [近战复审](melee-audit-20261120.md)：八票已合关，真实ActorName倍率已补修#1329；仅源码/离线。65刀圈、539尸体弹、Owner/Agunim/旧FAIL保留。
- [敌怪三轮](enemy-animation-review-r3-20261120.md)：PR1321合关；#1312保2/3、#332仍8/33；旧FAIL/清理BLOCKED保，实机未验。
- **v0.325.0已发**：#1285/PR1286、Release12/tag`4a4f1411`，compat325/wire255、桥ABI4。双包/下载443过，[说明](RELEASE-v0.325.0.md)、[证据](evidence-release325-20261120/verification.md)；实机未验、不部署。
- [Steam卡顿审查](steam-stutter-audit-20261120.md)：PR1284已合、#1273–#1283按源码口径关票，随325发行。覆盖构包、检查点、诊断、网格/反射、音频子源、Legacy入口、普通挑战、Goop和性能工具；混合source与高产前缀经反驳补修，离线及独核完成。实机未验、未部署，#377/#8及旧FAIL保留；不宣称卡顿全部定因。
- [开放票复核](open-issue-review-20261120.md)：50票/1041评论核完，**PR1272已合、11票已关、余39票开放**。compat324修#491敌弹速度、#509壁链、#640/#642/#647水位退休及#916图标材质；补#1159回归，#643/#646已有实现、#928/#942审查及#598撤误报收尾。#491/#509各2/4(+2)，其它保原勾选；#916保0/8开放。544源0错102警告、限定独核/离线完成，壁链runner清理失败与旧失败保留；实机未验、未部署、未发行。
- **v0.321.0已发**：Release11/tag`829d7fdb`、PR1257，532源编译、双包/下载独核396过。[说明](RELEASE-v0.321.0.md)、[证据](evidence-release321-20261119/verification.md)。草稿偏差/清理BLOCKED保，实机未验。
- 正式安装仍**271**，[部署/回退](evidence-release271-20261113/deployment.md)另授权；发行不替换插件。[台账](RELEASES-LEDGER.md)。
- 会话/大厅/救援/重连/HUD结算已有，非全量终验。默认`LegacyP2P`，Sockets显式选；主机仅楼层边界恢复，Boss身体不代附属/特殊路线。
- [丢弃共享](player-drop-sharing-audit-20261117.md)12票PR合关；1208离线3/3、1209退役2/2；存心2/3及清理BLOCKED保，实机未验。
- [死亡与救援](player-death-audit-20261117.md)：#1212–#1219及#413已PR1220合关；#413保3/6、旧失败及实机缺证保留。救援3秒/范围2.5；死亡重连不免费复活。
- compat322，532源编译过；#1259/1260/1258已PR1261–1264关：鼠层65+重连51、纹章147、暂停233/0离线过，双端未验。[#1159](issue1159-matter-antimatter-20261119.md)离线24/24与基线负控过，双端未验。
- [五项反馈](player-five-sync-audit-20261119.md)：#1265/#19已PR1269合关；#1266迷宫/#1267纹章/#1268入口/#1270图鉴交接已PR1271合关，源码检查点`0ccfc1a2`、compat323。542源0错102警告、opcode/协议通过；迷宫193与16负控、纹章129/持久204与17负控、入口526及7负控、Book1159/菜单636与11负控，独核有限接受。按源码合入行政关闭，旧FAIL/INFRA及清理BLOCKED保留，实机未验、未部署。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23 已收口（关闭）**。严格同seq配对16,470对，clip/帧差达标；原v7 FAIL/max12保 | [配对方法](issue369-child-anim-strict-20261102.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。四色clip/帧差与碎片簇达标；失败条款保留 | [窗口](issue135-clean-window-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n`9项迁移15–109ms、0xD4配对39/39 max78ms；末项**#213**判据1成立 | 仅本票判据，不代各族战斗。[记录](issue213-no-form-controller-20261102.md)、[覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | **6/6，已关闭**。原版黑化血条N/A；音频/骨屑/ambient、两族phantom部件与舱盖/pop/可见排气按原票收口 | 旧204条emission统计差、FAIL及像素/枪精灵边界保。[排气](issue318-exhaust-visible-recompute-20261106.md)、[黑化](issue318-jammed-replica-parts-20261103.md) |
| [#623 高级龙死亡材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/623) | **3/3，已关闭**。第1项A同sprite454/material-633108、alpha0.036→0.259，verifier confirmed；第3项w3双端RoarDummy alpha0→1（同entity/partKey/sprite），root退役`retired=1/material=0` | 修复工作分支**未进PR641 head、未部署**；w4已并main复验，跨端同刻/异地四人未验。[w4](evidence-623-w4-20261110/summary.json) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | **8/33（本轮+0）**。PR641整合12候选已main（协议231/0.231.0），未部署；#613–#616/#620为2/3，#623/#612为3/3关 | #620纹理生效，End早于排队Mesh、m24半径差未过；#436结算A=1/B=0；#613缺离房换层/四人；#617 combat门WINDOW过、入场缺证。[专题](issue332-five-candidate-integration-20261107.md) |

未重核按实时票面，小怪/Boss优先，#21/#389暂缓。#368收口不含重开#182/#194；#194为1/2，#182**2/2已关**。UNCOVERED(particle-offset-residual-80.6%)：客机粒子散布约主机2.7倍，仅解释19.4%，余未归因；未见画错。`707be705`（协议155/0.155.0未部署）：#643围巾**2/4（+2）**；#642/#646窄修独核仍**0/4**。[候选](player-feedback-candidates-20261107.md)。

**PR/无PR积压**：[台账](issue411-pr-backlog-20261111.md)。9PR经#968合main；#969/#971合关；#457PARTIAL、#609未实现。原530/532、550/653链合关2/4，911/912合关3/3。Meduzi入场音频已合、图标材质待核；928审查4/4、942为2/2按本轮复核收尾，未证候选不改通过。[八反馈](player-eight-regressions-20261114.md)。

**[弱网审查](weak-network-audit-20261112.md)**：[#899/905](weaknet-audio-relay-end-20261113.md)已PR910合关3/3(+0)；#898/904合关3/3(+1)，binding缺证；#887/900 1/3、#892/901 2/3；#860/894诊断48/3FAILED、未修0/3。[#906/913](weaknet-audio-cold-capture-20261113.md)已合关3/3(+0)。#710仍open：pending expiry只挡cut不证明停装，旧哈希门`BLOCKED/NOTRUN`。

## 待验收

- #766/#769已PR776合关3/3(+0)；真实币同步及原BLOCKED未验。PR698/#695/#711/#713/#714已关停，卡顿根因与GC残差未归因。[专题](issue695-native-gc-20261108.md)。
- #5–#13、#14/#15及#372–#377按实时票面；同伴/orbital/音频/特殊路线/统计结局不能缩出目标。公网Steam、异地四人、正常难度全流程及全Boss像素/死亡生命周期**未重新验收**。
- 旧失败/清理BLOCKED保留；性能候选`TickEnvironmentSends`的`RemoveAt`仅在无现役帧证据下登记，不按理论改。

## 后续维护

#1158[三会话复核](evidence-release315-20261116/verification.md)已PR1160合发315；武器1144 3/4、667 2/4、商店0/4、枪魂0/4及1134 1/3保。全量/实机未验，安装271。历史与未验边界见[历史入口](../history/INDEX.md)、[台账](RELEASES-LEDGER.md)及对应Issue。
