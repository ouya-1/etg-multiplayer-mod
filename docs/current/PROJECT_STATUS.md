# 当前项目状态

更新：2026-11-10。此页只保当前摘要；新会话须读实时Gitea、fetch origin并核本地未提交工作，不能把下面版本/勾选当永久接续点。整体目标是**全部玩家可见机制与效果同步**，尚未完成。

## 当前检查点与发行

- 最新可下载测试版仍为 **v0.151.0 / 协议151**，产品tag `a6b41111`（PR410），双包/累计说明纠正`32bbe9e3`；本轮未发行、未替换正式插件。
- [下载与累计变化](RELEASE-v0.151.0.md)；[历史部署/发行台账](RELEASES-LEDGER.md)。V47只是历史接管增量，不是最新下载或重新开发起点。
- 已有会话/传输、大厅/角色、独立探索、战斗奖励、世界交互、倒地救援、重连与楼层检查点、HUD/结算实现；有代码或局部实测不等于全量终验，不提供失真的统一完成百分比。
- 传输默认仍为`LegacyP2P`，Sockets需显式选择。主机恢复是楼层边界续局，不是任意崩溃房间还原；Boss身体快照通过不能代替附属特效、粒子、材质、镜头、阶段换体和特殊路线验收。
- 普通个人装备按同类约25%降档、60%同档、15%升档抽取，边界合并，按token/席位缓存；仍可能重复或回退，使用主机物品库/解锁状态，不是各客机独立解锁池。Master Round等另行处理。
- 救援持续3秒、范围2.5；死亡状态重连不免费复活。经济采用共享收入与个人支出的设计，普通商店/钱包有本地边界，不能把所有不同步都当作缺陷。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23 已收口（关闭）**。严格同 seq 配对 16,470 对，clip/帧差全达标；原 v7 FAIL/max12 缺口保留 | [配对方法](issue369-child-anim-strict-20261102.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。四色 clip/帧差与碎片簇达标；失败条款保留原口径 | [窗口](issue135-clean-window-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n` 按票面逐子项点名：9 项形态迁移全在门限内（15–109ms）、0xD4 配对 39/39 max 78ms。末项 **#213** 判据1成立——`EnemyForm` 适配器表只登记六个有状态字段的控制器，`ReadEnemyForm` 末尾 `return false` 无通配无默认；两具原生本就无形态控制器；`Transmogrify` 产出全新普通 AIActor、只置 `IsTransmogrified` 作二次变形保护 | **关闭只表示本票清单内判据逐项判定**，不代表各族战斗表现整体验收；头盔碎片属 #370，公共身体/房间/状态/黑化/动画音频仍按 #13/#14。[记录](issue213-no-form-controller-20261102.md)、[点名覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | **6/6，已关闭**（实时票面已核，本轮无新增验收）。原版黑化血条N/A；音频/骨屑/ambient、两族phantom部件与舱盖/pop/可见排气按原票口径收口 | 旧204条emission统计差、旧FAIL及像素/枪精灵边界保留，不按旧3/6重做。[排气复算](issue318-exhaust-visible-recompute-20261106.md)、[黑化部件](issue318-jammed-replica-parts-20261103.md) |
| [#623 高级龙死亡材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/623) | **3/3，已关闭**。第1项：A 同 sprite454/同 material-633108、alpha 0.036→0.259 期间真实截图局部变浅且在全屏白闪前，独立 verifier confirmed。第3项：w3 双端 drawn RoarDummy alpha 均 0→1（同 entity/partKey/sprite），两端缓存 root 真实消失（`retired=1`、material=0）。修复 `bf4e5198` 把 override 写入移为本 tick 最后（`IsPerpendicular→ForceBuild→UpdateMaterial` 此前会换回 materialInst） | 修复只在工作分支`7402031c`，**未进PR #641 head、未合并main、未部署**；客机死亡 clip 名仍 field-absent，`clientBodySeen` 终态0有源码解释但未单列通过。[w3证据](evidence-623-w3-20261110/summary.json)、[候选记录](issue623-roardummy-candidate-20261107.md) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | **8/33（本轮 +0）**。PR #641整合12候选，协议 **231 / 0.231.0**，draft/open、未合并部署。子票：#613/#614/#615/#616/#620 均 **2/3**；#623 **3/3已关闭**；#612 **1/3** | g窗（`6f2311df`）主机按远端proxy身份接管：A `prefix/postfix/conversions=1/1/1`、`slot=0 sourceSlot=1 key=1 item=735`、`ownerPresentAfter=0`；B `held735` 1→0。#613 第3项仍缺离房换层/四人，Mimic对幼龙不可达（735 `CanBeMimicked=0`）。#612 层序：两端高度均7.000、主机`y-z=6.750`、客机7.000（复制体跳`AIActor.Start()`丢`depthUsesTrimmedBounds`），三窗众数均6.750，像素层序未证。[整合专题](issue332-five-candidate-integration-20261107.md) |

本轮#613主机接管窗不新增勾选；#623 已 3/3 关闭，修复未进 PR #641 head。未重核条目以实时票面为准。小怪/Boss优先；#21/#389暂缓。具名VFX #368已收口的有限范围不含另票重开的#182/#194。#194 补 DynaM80 的 0xC6 登记，原生窗 194d 主机 sent=40/客机 rx=24，票面 1/2（关闭条件 2 是父票点名口径问题，已复核：父票那行是「已重开…单独跟踪」的移交，不是覆盖声明）。#182 **2/2 已收口（关闭）**：复制体缺 `PowderSkullParticleController` 豁免已修，独立核验 confirmed 两端同一条 `LateUpdate`。UNCOVERED(particle-offset-residual-80.6%)：客机粒子散布仍约主机 2.7 倍，传递函数只解释 19.4%，其余未归因；未见可见画错。

主线玩家反馈源码 `707be705`（协议155/0.155.0，未部署；Boss整合另见PR641）：#643持续围巾 **2/4（+2，S1/S2）**，原生R1/R2未跑。#642本地踢击漏采集与#646身体重建缓存已窄修并独立复核，两票仍 **0/4（+0）**；不把局部修复当整条视听验收。见[玩家反馈候选](player-feedback-candidates-20261107.md)。

## 整体仍需验收

- **PR698已合入main**（`36d2d4c9`），#695/#711/#713/#714 已按用户要求关闭并停止追测；关闭不补勾、不代表卡顿根因已解决。布局哈希减分配、挑战读取、永久Closed引用释放已合入，未发行部署。[专题](issue695-native-gc-20261108.md)；第五层GC/缺根与非GC残差未归因，Closed释放无实测暂停收益，旧FAIL/partial/UNCOVERED保留，r184清理拒绝不重试。
- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能按实时票面。#375三子项未验，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 历史真实Steam使用/传输证据存在，不能写“从未测过Steam”；App480双账号只证明对应路由，不是本版四人验收。旧BossRush协议115因客机倒地失败，不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

按[NEXT_GOAL](NEXT_GOAL.md)及根AGENTS接续；入口整理见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)。本页≤8 KiB，专题/发行细节仅链接，不追加逐轮流水。

旧长记录在Git `32bbe9e3`，见[历史检索](../README.md#历史)。产物退役后须重新生成输入，不将未运行检查记作通过。
