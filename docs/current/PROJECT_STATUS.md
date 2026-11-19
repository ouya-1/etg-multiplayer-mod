# 当前项目状态

2026-11-19。**全量可见同步**未完成。

## 检查点与发行

- **v0.321.0 / wire255 / compat321**已发，Release11/tag`829d7fdb`、PR1257合；532源0错102警告，双包Build404/下载与独核396。[说明](RELEASE-v0.321.0.md)、[证据](evidence-release321-20261119/verification.md)。草稿偏差/清理BLOCKED保，实机未验。
- 正式安装仍**271**，[部署/回退](evidence-release271-20261113/deployment.md)另授权；发行不替换插件。[台账](RELEASES-LEDGER.md)。
- 已有会话、大厅、探索、交互、救援、重连与HUD/结算；非全量终验。
- 默认`LegacyP2P`，Sockets显式选。主机恢复仅楼层边界；Boss身体不代附属、镜头、换体与特殊路线验收。
- [丢弃共享](player-drop-sharing-audit-20261117.md)12票均PR合关；1208离线3/3、1209退役2/2，组合编译过；存心2/3及清理BLOCKED保，compat316/实机未验。
- 救援3秒/范围2.5；死亡重连不免费复活。共享收入/个人支出，商店/钱包保本地边界。
- [死亡与救援](player-death-audit-20261117.md)：#1212–#1219及#413已PR1220合关；528源0错103警告，compat317。限定离线通过；#413保3/6、旧失败及实机缺证保留，不部署。
- 源码compat322/0.322.0，532源编译过；敌怪扩审止[台账](enemy-animation-audit-20261114.md)。[#1259](issue1259-crest-client-offering-20261119.md)PR1261关、[#1260](issue1260-loading-personal-pause-20261119.md)PR1262关、[#1258](issue1258-rat-solution-20261119.md)PR1263关：鼠层65+重连51、纹章147、暂停233/0（含“菜单先开后清层”负控）离线通过；双端因1920×1080布局门与单进程主菜单前退出均未验。[#1159](issue1159-matter-antimatter-20261119.md) 274湮灭来源离线24/24与基线负控通过，真实双端未验。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23 已收口（关闭）**。严格同seq配对16,470对，clip/帧差达标；原v7 FAIL/max12保 | [配对方法](issue369-child-anim-strict-20261102.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。四色clip/帧差与碎片簇达标；失败条款保留 | [窗口](issue135-clean-window-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n`9项迁移15–109ms、0xD4配对39/39 max78ms；末项**#213**判据1成立（两具原生无形态控制器） | 仅本票判据，不代各族战斗；公共身体/房间/状态/黑化/动画音频仍按#13/#14。[记录](issue213-no-form-controller-20261102.md)、[覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | **6/6，已关闭**。原版黑化血条N/A；音频/骨屑/ambient、两族phantom部件与舱盖/pop/可见排气按原票收口 | 旧204条emission统计差、FAIL及像素/枪精灵边界保，不按旧3/6重做。[排气](issue318-exhaust-visible-recompute-20261106.md)、[黑化](issue318-jammed-replica-parts-20261103.md) |
| [#623 高级龙死亡材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/623) | **3/3，已关闭**。第1项A同sprite454/material-633108、alpha0.036→0.259，局部变浅早于全屏白闪，verifier confirmed。第3项w3双端RoarDummy alpha0→1（同entity/partKey/sprite），root退役`retired=1/material=0`；`bf4e5198`移override到tick最后 | 修复工作分支**未进PR641 head、未部署**；w4已并main复验，跨端同刻/异地四人未验。[w4](evidence-623-w4-20261110/summary.json)、[候选](issue623-roardummy-candidate-20261107.md) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | **8/33（本轮+0）**。PR641整合12候选已main（协议231/0.231.0），未部署；#613–#616/#620为2/3，#623/#612为3/3关 | #620纹理生效，End早于排队Mesh、m24半径差未过；#436结算A=1/B=0；#613缺离房换层/四人；#617 combat门WINDOW过、入场缺证；不可达/旧FAIL保。[专题](issue332-five-candidate-integration-20261107.md)、[m21](evidence-620/m21-window-20261110.md) |

未重核按实时票面，小怪/Boss优先，#21/#389暂缓。#368收口不含重开#182/#194。#194补DynaM80 0xC6登记，194d原生主机sent40/客机rx24，1/2（条件2父票口径已复核）。#182 **2/2已关**：复制体缺`PowderSkullParticleController`豁免已修。UNCOVERED(particle-offset-residual-80.6%)：客机粒子散布约主机2.7倍，仅解释19.4%，余未归因；未见画错。玩家反馈`707be705`（协议155/0.155.0未部署）：#643围巾**2/4（+2，S1/S2）**，原生R1/R2未跑；#642踢击漏采集/#646身体重建缓存已窄修独核，仍**0/4（+0）**，非整条视听验收。[候选](player-feedback-candidates-20261107.md)。

**PR/无PR积压**：[台账](issue411-pr-backlog-20261111.md)。9PR经#968合main；#969/#971亦合关。#457PARTIAL、#609未实现。
- 原530/532、550/653链合关2/4，911/912合关3/3；原32积压与17旧票经707收尾。详情及离线证据见台账，首轮失败/Day缺证保，实机未验。
- Meduzi入场音频已合，图标材质待核。父928审查4/4、942为2/2，均开放。[八反馈](player-eight-regressions-20261114.md)。
- 原无PR专项23票分类保历史；#533/#524已PR1182合关2/4，实机未验。#914经PR971合关3/3，仅离线328/0与真负控；#860旧FAIL保。

**[弱网审查](weak-network-audit-20261112.md)**：[#899/905](weaknet-audio-relay-end-20261113.md)已PR910合关3/3(+0)、实机未验；#898/904合关3/3(+1)，仅第三限定核，binding缺证；#887/900 1/3、#892/901 2/3；#860/894诊断48/3FAILED、未修0/3。[#906/913](weaknet-audio-cold-capture-20261113.md)已合关3/3(+0)，422/0、修前8目标，实机未验。#710仍open：55币远低于终端容量4096，pending expiry只挡cut不证明停装；prepare/ready拒绝路径同形但未证，专用runner旧哈希门`BLOCKED/NOTRUN`。

- #466/#469不代幽灵整体；弱网#826/#828/#829/#830/#837/#841/#840已合关，#841后验partial保。#473/867、#481/878均合关5/5(+0)仅静态/构建；旧失败/Hero4FAIL、实机未验/清理BLOCKED保。[S1](issue481-ghost-form-20261105.md)。
- #487/880及原499合关6/6(+0)，静态/构建已检，wire255/compat265；旧D6 FAIL、实机/间接域缺证保，不关父。[S4](issue487-ghost-shots-20261106.md)。
- #501/881及原507合关5/5(+0)仅静态，旧失败/实机缺证保。[S5](issue501-ghost-lifecycle-20261106.md)。
- #464/PR885关2/4(+0)原静态；#486/897关2/4；#492/908/原522关2/4(+0)。均实机未验，[原失败](content-ownership-a-20261105.md)。

## 待验收

- [#766红心](heart-coin-conversion-20261111.md)/[#769霸权币](meta-coin-auto-collect-20261111.md)已PR776合关，保3/3(+0)；组合离线及限定核完成，原BLOCKED保，真实币同步未验。
- **PR698已main**（`36d2d4c9`），#695/#711/#713/#714按用户要求关停追测；关闭不补勾、不代卡顿根因解决。布局哈希减分配、挑战读取、永久Closed引用释放已合，未发行部署。[专题](issue695-native-gc-20261108.md)；第五层GC/缺根与非GC残差未归因，Closed释放无暂停收益实测，旧FAIL/partial保。
- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能缩出目标。
- #14/#15及#372–#377总表按实时票面。#375三子项未验，长局增长归属#377/#274；#954已经PR968合关、保0/4，实机未验；五层对照非≥30分钟四人通关。
- 历史Steam证据保留，App480双账号仅对应路由；旧BossRush协议115客机倒地失败保。本版公网Steam、异地四人、正常难度全流程及全Boss像素/死亡生命周期**未重新验收**。
- 旧失败/清理BLOCKED保留，不恢复隔离研究。
- 性能候选（未建票/未修改）：`EtgMultiplayerEnvironment.cs` 的 `TickEnvironmentSends` 在高积压时逐项 `RemoveAt` 为二次开销；无现役帧耗时证据，暂不按理论优化。

## 后续维护

#1158[三会话复核](evidence-release315-20261116/verification.md)已PR1160合发315，旧失败保。武器1144 3/4、667 2/4；商店0/4、服务缺口；枪魂0/4、1134 1/3及五FAIL保。全量/实机未验，安装271。
