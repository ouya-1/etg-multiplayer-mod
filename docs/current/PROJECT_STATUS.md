# 当前项目状态

## 当前阶段：Architecture V2 进行中（仅离线）

Wave1–3+D10 与 PR #3177/#3180/#3184/#3185 已合入（`PacketActors` 零插件引用、`PacketEconomy` 调用 3→0）。本批（#3186/#3187）抽出 `0x3A EnemyHitBatchAckWire`（`PacketCombat` 调用 6→5）并让 `PacketEconomy` 直引 `CoinBaselineWire`/`NpcTradeWire`（常量 64→61）。BuildOnly、Harmony、2096（132/0）、Core 11/11 过，Affected 707/0/52（0 差异）。见[交接](architecture-v2-handoff.md)。未实机或用 WINDOW。

## 发行与现场记录

[`v0.401.0`](RELEASE-v0.401.0.md)（12/13，C401/wire255/ABI5）。`20261213-1` [四人 UDP 排查](steam-stutter-audit-20261120.md)：#2360–#2366 各 0/2。客机房间耗时高、4P 收包积压；金币拒领、鼠箱缺件有记录。仅分析，未修复或复测。

[394.4](RELEASE-v0.394.4.md)：#2261/#2260 重连与热加入 12 项，隔离双开冒烟过，已发未部署。

#2367 [大厅难度草案](lobby-difficulty-design.md)：三档＋自定义，不随机配双王。#2173 [特殊模式审查](special-modes-redteam-20261205.md)：04 覆写、FSM、彩虹、HCP、祝福阻断，误报见原文。均未改产品、未实机。

12/04 [三人复检](three-player-review-20261204.md)：`fix/3p-review-followups-r2`仅离线，未合推/部署/实机；#2135–#2146旧验收保留。

[388.9](RELEASE-v0.388.9.md)：H1–H4、#2129–#2132 见 [NEXT_GOAL](NEXT_GOAL.md)，未永久部署。

#2297–2310、2312–2358 [弹幕等](steam-stutter-audit-20261120.md) C399 离线过；#377 帧时、公网及四人长局待验。

#2413–2415 [重构](project-review-20261125.md)离线过；#2418同步。

## 检查点与发行

- #1930/PR1931已合，离线/固定房双开过，公网Steam/部署未验；运动策略由#2073修订。

- [兼容路线图](mod-compat-roadmap.md)：10/24 已合，C384/wire255。[#1951 / PR1952 三场双开](mod-compat-pr10-verification.md)六端通过，未部署。#1915 保留 `0x38–0x3A`。
- [383.0](RELEASE-v0.383.0.md)默认Sockets，p2p仅好友；[复验](evidence-release383-20261127/verification.md)保留，未实机，正式安装271。

- 无伤隐藏/道具弹幕 #1646–#1790 已随 PR1652–1792 合入 `af2c5f6a`，未实机。
- [图鉴](drop-info-details-20261114.md) #1711/1798/1810/1856/1862/1864；#1868拾取去重；#1872反引号冲突。小地图#1802。未实机。
- NPC #1638/1640、返厅 #1632/1634/1870、网格 #1874/1876、巨蛇 #1886/1888、滚桶/瞬移及战利品去重见历史记录；未实机。
- [泛扫已暂停](project-review-20261125.md)：#1706 Goop 558/0、2/3 关闭，S3 两败保留；#7/#9/#14 开放。
- **霸权币（已合）**：#1570/PR1572入`caec9baf`（compat360）；元货币独立拾取，离线过、**未实机**。
- 特殊 Boss/飞行员 #1529–1564、老鼠并行拳击 #1517–1527 已合；离线记录见发行/历史，未实机。

- [动画同步](animation-sync-audit-20261124.md)：六票合 `cab8fb37`，未实机。

- **静态复审（2026-11-24）**：1303 wiki/1543挂点；#1446–1453/#1408合PR1448–1456，离线过。[记录](wiki-map-audit-20261124.md)
- [枪械道具](gun-item-audit-20261123.md)：#1387/1389/1392/1394/1396 已合，3/4，`572bece3`。
- [流程](level-flow-review-20261121.md)：143/0；清理 BLOCKED，教程/鼠锁/Coop 缺证。
- [敌人复审](enemy-sync-audit-20261122.md)：#1438/1441/1444合；#1472 6/7，compat347。#1720 首姿态、#1723 变形离线过；#1731 已合378、2/3；#1734、#1739 已合。#1814 骷髅再生受击盒源码379，离线193/0，未发行。
- [玩家反馈](player-eight-feedback-audit-20261121.md)：#1355/PR1356合2/3，compat332；丢弃未定因，旧FAIL/BLOCKED保。
- [近战复审](melee-audit-20261120.md)：八票合关、#1329补修；65刀圈/539尸体弹/Owner/Agunim/旧FAIL保。
- [敌怪三轮](enemy-animation-review-r3-20261120.md)：PR1321/1411合；#1312 2/3、#332 8/33。[图像淡化](issue-displacer-image-fade-20261123.md)：#1406/PR1407合。
- [Steam卡顿](steam-stutter-audit-20261120.md)：查表#1830/#1832；夹具#1834/1836/1846/1858，诊断#1839/1850/1851/1854。#377/#8开。[开放票](open-issue-review-20261120.md)。
- [弹幕](issue23-projectile-motion-20261015.md)：#23仍0/0。#1818短记录、#1824遇阻12→1、#1826显示坐标、#1828缺证分列、#1866日志节流。380/wire255未发行。
- 以上离线项均未实机。正式安装 271。仅楼层边界恢复。
- [丢弃](player-drop-sharing-audit-20261117.md)12票合；[死亡](player-death-audit-20261117.md)#1212–#1219/#413合（3/6）；[PR1261–1264](issue1159-matter-antimatter-20261119.md)、[五项](player-five-sync-audit-20261119.md)PR1269/1271合。

## 既有专题验收

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| #369 子动画与挂点 | **23/23 已收口（关闭）**。严格同seq配对16,470对，clip/帧差达标；原v7 FAIL/max12保 | [配对方法](issue369-child-anim-strict-20261102.md) |
| #370 死亡附属物 | **11/11 整票收口**。四色clip/帧差与碎片簇达标；失败条款保留 | [窗口](issue135-clean-window-20261102.md) |
| #371 形态与材质 | **10/10，已关闭（用户确认）**。`native-371n`9项迁移15–109ms、0xD4配对39/39 max78ms；末项**#213**判据1成立 | 仅本票判据，不代各族战斗。[记录](issue213-no-form-controller-20261102.md)、[覆盖](issue371-named-coverage-20261102.md) |
| #318 Boss剩余通道 | **6/6，已关闭**。原版黑化血条N/A；音频/骨屑/ambient、两族phantom部件与舱盖/pop/可见排气按原票收口 | 旧204条emission统计差、FAIL及像素/枪精灵边界保。[排气](issue318-exhaust-visible-recompute-20261106.md)、[黑化](issue318-jammed-replica-parts-20261103.md) |
| #623 高级龙死亡材质 | **3/3，已关闭**。1A同sprite454/mat-633108/alpha0.036→0.259；3w3 RoarDummy 0→1 | 未进PR641 head、未部署；w4并main复验，跨端同刻/异地四人未验。[w4](evidence-623-w4-20261110/summary.json) |
| #332 Boss表现总表 | **8/33（本轮+0）**；PR1380由PR1411整合、未部署。#613–#616/#620为2/3，#623/#612为3/3关 | #93四名震屏转发、18秒归属；离线32/0，未实机。[R3专题](enemy-animation-review-r3-20261120.md)；旧FAIL/缺证保留 |

原小怪/Boss队列：#21/#389暂缓。#368收口不含重开#182/#194；#194为1/2，#182**2/2已关**。UNCOVERED(particle-offset-residual-80.6%)：客机粒子散布约主机2.7倍，仅解释19.4%，余未归因；未见画错。`707be705`（协议155未部署）：#643围巾**2/4**；#642/#646窄修独核仍**0/4**。[候选](player-feedback-candidates-20261107.md)。

**PR/无PR积压**：[台账](issue411-pr-backlog-20261111.md)。9PR经#968合main；#969/#971合关；#457PARTIAL、#609未实现。原530/532、550/653链合关2/4，911/912合关3/3。Meduzi入场音频已合、图标材质待核。[八反馈](player-eight-regressions-20261114.md)。

**[弱网](weak-network-audit-20261112.md)**：[#899/905](weaknet-audio-relay-end-20261113.md)PR910合关3/3；#898/904合关3/3，binding缺证；#887/900 1/3、#892/901 2/3；#860合PR1661关3/3，旧48/3FAIL保。[#906/913](weaknet-audio-cold-capture-20261113.md)合关3/3。#710仍open：旧哈希门`BLOCKED/NOTRUN`。

## 待验收

- #766/#769已PR776合关3/3；真实币同步及原BLOCKED未验。PR698/#695/#711/#713/#714已关停，卡顿根因与GC残差未归因。[专题](issue695-native-gc-20261108.md)。
- #5–#13、#14/#15及#372–#377按实时票面；公网Steam、异地四人、正常难度全流程及全Boss像素/死亡生命周期**未重新验收**。
- #1816 保留存档审计失败。#1712 集结八例过，帧耗未验。旧 FAIL/清理 BLOCKED 保留。

## 后续维护

#1158已PR1160合发315；武器1144 3/4、667 2/4、商店0/4、枪魂0/4、1134 1/3保，未实机。[历史](../history/INDEX.md) · [发行](RELEASES-LEDGER.md)。
