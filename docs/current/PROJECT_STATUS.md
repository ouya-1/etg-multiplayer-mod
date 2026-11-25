# 当前项目状态

2026-11-25。**全量同步**未完。

## 检查点与发行

- **联机项目审查**：[第三轮11票/2PR已合](project-review-20261125.md)、[证据](evidence-project-review-20261125/verification.md)。PR1599/1601修属性/名字/时钟/拳击/医生/结算/SDK/Goop归并及音频池销毁，576源0错49警，compat362/wire255。前两轮20票/11PR保；未实机，旧Goop/存心/平台物理仍缺。
- **霸权币每人独立拾取（已合）**：#1570/PR1572 入 `caec9baf`（`compat360/0.360.0/wire255`）；元货币改每端独立拾取（禁发 `MsgCoinRemove`、主机跳过期/续发、客机防复刷、拦幽灵与跨端磁吸）；0错50警、离线全过，**未实机**。
- **非 Boss 补漏（已合）**：#1543–#1556/PR1544–1560 入 `d46341a0`；#1564（隐形桥/陷阱启用器/地牢蛋）PR1565 入 `72376a2c`（`compat359`）；离线全过，**未实机**。
- **特殊 Boss 补齐（已合）**：#1535（美杜莎/枪龙灯）PR1536；#1537（激光/机器人过去）PR1538；#1539（恶魔墙压底）PR1540；#1541（毒雾/境界火炬/枪龙空响弹）PR1542 入 `28707590`（`compat354`）；**实机未验**。
- **多阶段 / 大 Boss / 飞行员过去（已合）**：#1529（子弹人过去/巫妖阶段）PR1530 入 `b08b3b51`；#1531（大Boss镜头/枪龙封坑）PR1532；#1533（飞行员过去飞船/巨炮/滚动/幽灵）PR1534 入 `1578c117`；**实机未验**。
- **老鼠与并行拳击（已合）**：#1517/#1519/#1521/#1523/#1525/#1527 PR1518–1528 入 `f5c303dd`（`compat350/wire255`），修切图/镜头/钥匙/电梯迷宫/捕鼠夹箱锁及全员0延迟并行拳击；#651 延后，**实机未验**。

- **v0.348.0已发**：#1516，Release16/tag`d1aa85f8`，compat348/wire255（前版v0.336.0）。564源0错50警、Build452与Verify443过；含十票敌人权威与表现/传输/鼠锁变更，未实机；正式271不变，桥沿ABI4。[说明](RELEASE-v0.348.0.md)、[证据](evidence-release348-20261124/verification.md)。

- **动画同步（已合）**：#1503/1506/1507/1508/1512/1514 随 PR1504/1509/1510/1511/1513/1515 入 `cab8fb37`（16项），离线全过、未实机。[记录](animation-sync-audit-20261124.md)

- **全量静态复审（2026-11-24）**：1303 wiki/1543挂点；#1446/#1447/#1449/#1451/#1453/#1408 合 PR1448/1450/1455/1454/1456/1452。离线过、未实机。[记录](wiki-map-audit-20261124.md)

- [枪械道具审查](gun-item-audit-20261123.md)：#1387/1389/1392/1394/1396 随 PR1388/1391/1393/1395/1397 合关（3/4，未实机），`572bece3`。
- [流程复审](level-flow-review-20261121.md)：PR1371/1373、#1374合；离线143/0、TEMP BLOCKED，教程/鼠锁/Coop缺证，未实机。
- [敌人同步复审](enemy-sync-audit-20261122.md)：#1438/#1441/#1444合关；#1472 6/7，`compat347/wire255`；**未实机**。下项Charm/Cheese。
- [玩家反馈](player-eight-feedback-audit-20261121.md)：#1355/PR1356合2/3（七旧票关），compat332，549源/836过；丢弃未定因，未实机，旧FAIL/BLOCKED保。
- [近战复审](melee-audit-20261120.md)：八票合关、#1329补修；65刀圈/539尸体弹/Owner/Agunim/旧FAIL保，未实机。
- [敌怪三轮](enemy-animation-review-r3-20261120.md)：PR1321/1411合；#1312 2/3、#332 8/33，旧FAIL/BLOCKED保。[图像淡化](issue-displacer-image-fade-20261123.md)：#1406/PR1407合，随336发。
- [Steam卡顿](steam-stutter-audit-20261120.md)：PR1284、#1273–#1283关，随325发；#377/#8及旧FAIL保，未实机。[开放票](open-issue-review-20261120.md)：PR1272合、11关/39开，compat324。
- [弹幕暂停时钟](issue23-projectile-motion-20261015.md)：PR1403/1411合34/0；#23仍0/0、#33及实机未验。
- 正式安装**271**；发行不替换插件。[台账](RELEASES-LEDGER.md)。会话默认`LegacyP2P`；仅楼层边界恢复。
- [丢弃](player-drop-sharing-audit-20261117.md)12票合；[死亡](player-death-audit-20261117.md)#1212–#1219/#413合（3/6）；compat322–323：[PR1261–1264](issue1159-matter-antimatter-20261119.md)、[五项](player-five-sync-audit-20261119.md)PR1269/1271合，未实机。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23 已收口（关闭）**。严格同seq配对16,470对，clip/帧差达标；原v7 FAIL/max12保 | [配对方法](issue369-child-anim-strict-20261102.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。四色clip/帧差与碎片簇达标；失败条款保留 | [窗口](issue135-clean-window-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n`9项迁移15–109ms、0xD4配对39/39 max78ms；末项**#213**判据1成立 | 仅本票判据，不代各族战斗。[记录](issue213-no-form-controller-20261102.md)、[覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | **6/6，已关闭**。原版黑化血条N/A；音频/骨屑/ambient、两族phantom部件与舱盖/pop/可见排气按原票收口 | 旧204条emission统计差、FAIL及像素/枪精灵边界保。[排气](issue318-exhaust-visible-recompute-20261106.md)、[黑化](issue318-jammed-replica-parts-20261103.md) |
| [#623 高级龙死亡材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/623) | **3/3，已关闭**。第1项A同sprite454/material-633108、alpha0.036→0.259；第3项w3双端RoarDummy alpha0→1 | 修复分支**未进PR641 head、未部署**；w4已并main复验，跨端同刻/异地四人未验。[w4](evidence-623-w4-20261110/summary.json) |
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
