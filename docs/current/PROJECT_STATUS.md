# 当前项目状态

[#3502 箱型、#3503 鼠钥匙](coldspot-fixes.md#实机反馈-20261226-1) 分支离线，实机未验。

[P0/P1 六项](player-feedback-412.md#六项返修) 0.416.0/compat416/wire255，仅离线。

## 性能、架构、兼容

[#3493 性能第二波](steam-stutter-audit-20261120.md) 6/7：候选 4b09b1d0c 的 P1/P2/D 三套 Affected 均为 808 PASS / 2 FAIL / 4 BLOCKED，退出 1。BuildOnly、Harmony 2692 对 0 错警、Core 11/11、Stage1.6/6.16 通过。196 B 与固定 4 全链正反序方向相反，命中不退化未证，暂缓合入，未实机。

[#3486](steam-stutter-audit-20261120.md) 3/4：P 配对 12 场景两序 p50/p99 未升高，但实际 Affected 未全绿，保留 2 FAIL 与 4 未准入，继续开放。

[#3490–92](architecture-v2-handoff.md) 二波 E4：定向 11/11；合入 #3486 后 Affected 753 过、R12-C 时序及分配失败、58 未准入。拖拽双序仅单跑过。未实机。

[#3483–85](architecture-v2-handoff.md) 定向 E4 过；743 过、R12-C 败、60 未准入，未实机。

[冷区](coldspot-fixes.md) #3480–82、#2260、#1134/1158、#3487–89：12+9 项仅离线，0.415.0/compat415/wire255 同更。#710 未定因。

[#3418 矩阵](mod-compat-matrix.md) · [限制](mod-compat-runtime-limits.md)：374 包/214 DLL，另 2 空壳，开放 4/5。#3475–79 未随 414 发行。停其他联机、CoopBot、Versus、AllFloorsSafety、GGV Goop；避开 CC 重名。

[#3470/72 原版机制](original-mechanics.md)：414 仅离线；D4 待定。

**[复验](architecture-v2-handoff.md)**：#3412/14/15 仅离线未定因；#3317 实发 374/379。#3315–16 快照、桌面报错及 196 保留。#3290、#3280–83、#3285 已修，双倍宝箱停用。#3288 互捡未增发，挂点报错保留。#3274 核七项；#3276 摇杆 12/12、#3277 末帧。#3271/72 无头过；#3278 桌面 FAIL、手柄待验，#3275 墙王 RED。未部署、未用 WINDOW、未验 Steam/异地。#3232 仍 7/10，#3242 缺新消息、资源、Boss。

#3423–25、#3432、#3446 仅离线；`p3b_07` 旧败保留。[#3417](network-il-roi.md) · [#3421](online-coop-comparison.md)。

## 发行与现场

[#3422 处置 9/9、#3459 处置 8/8](player-feedback-412.md)：实机 0/9、0/8。`ee8403625` 定向 35/35，断流未定因；Affected 718 过、15 败、59 未准入。[#3429、#3437–41](player-feedback-409.md) 离线修复，实机 0/3。

[401.0](RELEASE-v0.401.0.md) [四人 UDP](steam-stutter-audit-20261120.md) #2360–66 各 0/2；#3444 域名仅离线。[394.4](RELEASE-v0.394.4.md) 重连/热加入双开过，已发未部署。

[#2367 难度](lobby-difficulty-design.md) #3442 滑块＋左右按钮（离线）。#2173 [特殊模式](special-modes-redteam-20261205.md)：04 覆写、FSM、彩虹、HCP、祝福阻断，仅审查。

[三人复检](three-player-review-20261204.md) #2135–46 仅离线未合推；[388.9](RELEASE-v0.388.9.md) [H1–H4、#2129–32](NEXT_GOAL.md)。均未部署。

#2297–2310、2312–2358 [弹幕等](steam-stutter-audit-20261120.md) C399 离线过；#377 帧时、公网及四人长局待验。

#2413–2415 [重构](project-review-20261125.md)离线过；#2418同步。

## 检查点

- #3504 药瓶转交定向过，未实机。

- #1930/PR1931离线、固定房双开过；公网/部署未验。#2073改运动策略。

- [兼容](mod-compat-roadmap.md) 10/24 合，C384/255。[#1951/PR1952](mod-compat-pr10-verification.md)三场双开过，未部署。#1915 留 `0x38–0x3A`。
- [383.0](RELEASE-v0.383.0.md)默认Sockets，p2p仅好友；[复验](evidence-release383-20261127/verification.md)保留，未实机，正式安装271。

- 无伤隐藏/道具弹幕 #1646–#1790 已随 PR1652–1792 合入 `af2c5f6a`，未实机。
- [图鉴](drop-info-details-20261114.md) #1711/1798/1810/1856/1862/1864；#1868拾取去重；#1872反引号冲突。小地图#1802。未实机。
- NPC #1638/1640、返厅 #1632/1634/1870、网格 #1874/1876、巨蛇 #1886/1888、滚桶/瞬移及战利品去重未实机。
- [泛扫已暂停](project-review-20261125.md)：#1706 Goop 558/0、2/3 关闭，S3 两败保留；#7/#9/#14 开放。
- #1570/PR1572 霸权币独立拾取合 C360，仅离线过。
- 特殊 Boss/飞行员 #1529–1564、老鼠并行拳击 #1517–1527 已合，未实机。

- [动画同步](animation-sync-audit-20261124.md)：六票合 `cab8fb37`，未实机。

- [静核](wiki-map-audit-20261124.md)1303 wiki/1543挂点；#1446–1453/#1408合PR1448–1456，离线过。
- [枪械道具](gun-item-audit-20261123.md)：#1387/1389/1392/1394/1396 已合，3/4，`572bece3`。
- [流程](level-flow-review-20261121.md)：143/0；清理 BLOCKED，教程/鼠锁/Coop 缺证。
- [敌人复审](enemy-sync-audit-20261122.md)：#1438/1441/1444合；#1472 6/7，compat347。#1720 首姿态、#1723 变形离线过；#1731 已合378、2/3；#1734、#1739 已合。#1814 骷髅再生受击盒源码379，离线193/0，未发行。
- [玩家反馈](player-eight-feedback-audit-20261121.md)：#1355/PR1356合2/3，compat332；丢弃未定因，旧FAIL/BLOCKED保。
- [近战复审](melee-audit-20261120.md)：八票合关、#1329补修；65刀圈/539尸体弹/Owner/Agunim/旧FAIL保。
- [敌怪三轮](enemy-animation-review-r3-20261120.md)：PR1321/1411合；#1312 2/3、#332 8/33。[图像淡化](issue-displacer-image-fade-20261123.md)：#1406/PR1407合。
- [Steam卡顿](steam-stutter-audit-20261120.md)：查表#1830/#1832；夹具#1834/1836/1846/1858，诊断#1839/1850/1851/1854。#377/#8开。[开放票](open-issue-review-20261120.md)。
- [弹幕](issue23-projectile-motion-20261015.md)：#23仍0/0。#1818短记录、#1824遇阻12→1、#1826显示坐标、#1828缺证分列、#1866日志节流。380/wire255未发行。
- 主机仅楼层边界恢复。[#3494 主动道具](connection-resilience.md) 定向过，Affected 717 过、27 败、4 未准入，0/3，未实机。
- [丢弃](player-drop-sharing-audit-20261117.md)12票合；[死亡](player-death-audit-20261117.md)#1212–#1219/#413合（3/6）；[PR1261–1264](issue1159-matter-antimatter-20261119.md)、[五项](player-five-sync-audit-20261119.md)PR1269/1271合。

## 专题验收

- [#369 子动画](issue369-child-anim-strict-20261102.md) 23/23、[#370 附属物](issue135-clean-window-20261102.md) 11/11 已关，v7 FAIL/max12 和旧败保留。[#371 形态材质](issue371-named-coverage-20261102.md) 10/10 确认关闭，仅本票；[#213 判据 1](issue213-no-form-controller-20261102.md)。
- #318 6/6 已关；[排气](issue318-exhaust-visible-recompute-20261106.md)、[黑化](issue318-jammed-replica-parts-20261103.md)。原版黑化血条 N/A，旧 204 条统计差、FAIL 与像素/枪精灵边界保留。
- [#332 Boss 表现](enemy-animation-review-r3-20261120.md) 8/33，#613–616/#620 各 2/3，#623/#612 各 3/3 关。#93 仅离线。[#623 高级龙 w4](evidence-623-w4-20261110/summary.json) 未进 PR641 head、未部署，跨端同刻/异地未验。详见 `091b56828` 本页，旧 FAIL/缺证保留。

小怪/Boss：#21/#389暂缓。#368不含重开#182/#194；#194为1/2，#182已关2/2。客机粒子散布约主机2.7倍，80.6%未归因，未见画错。`707be705`（协议155未部署）：#643围巾2/4；#642/#646独核0/4。[候选](player-feedback-candidates-20261107.md)。

**[积压](issue411-pr-backlog-20261111.md)**：#968–969、#971已合；#457 PARTIAL、#609未实现。530/532、550/653链2/4，911/912链3/3。Meduzi材质待核。[八反馈](player-eight-regressions-20261114.md)。

**[弱网](weak-network-audit-20261112.md)**：[#899/905](weaknet-audio-relay-end-20261113.md)PR910合关3/3；#898/904合关3/3，binding缺证；#887/900 1/3、#892/901 2/3；#860合PR1661关3/3，旧48/3FAIL保。[#906/913](weaknet-audio-cold-capture-20261113.md)合关3/3。#710仍open：旧哈希门`BLOCKED/NOTRUN`。

## 待验收

- #766/#769已PR776合关3/3；真实币同步及原BLOCKED未验。PR698/#695/#711/#713/#714已关停，卡顿根因与GC残差未归因。[专题](issue695-native-gc-20261108.md)。
- #5–15、#372–377 见票面；公网 Steam、异地四人、正常难度全流程、全 Boss 像素/死亡生命周期未重验。
- #1816 保留存档审计失败。#1712 集结八例过，帧耗未验。旧 FAIL/清理 BLOCKED 保留。

#1158已PR1160合发315；武器1144 3/4、667 2/4、商店0/4、枪魂0/4、1134 1/3保，未实机。[历史](../history/INDEX.md) · [发行](RELEASES-LEDGER.md)。
