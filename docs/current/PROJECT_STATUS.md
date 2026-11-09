# 当前项目状态

更新：2026-11-09。此页只保当前摘要；新会话须读取实时Gitea、fetch origin并核本地未提交工作，不能把下面的版本/勾选当永久接续点。整体目标是**全部玩家可见机制与效果同步**，尚未完成。

## 当前检查点与发行

- 最新可下载测试版仍为 **v0.151.0 / 协议151**，产品tag `a6b41111`（PR410），双包/累计说明纠正`32bbe9e3`；本轮未发行、未替换正式插件。
- [下载与累计变化](RELEASE-v0.151.0.md)；[历史部署/发行台账](RELEASES-LEDGER.md)。V47只是历史接管增量，不是最新下载或重新开发的起点。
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
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | 票面 **3/6（本轮 +1）**。第2项 `dragun-spawnbones-debris`：`native-318-audit-20261030-155849` 主机 `bones totalSent=15`、客机 `recv=15 replay=15 bonesMissing=0`。第1项 `g2-direct-audio`：`src/EtgMultiplayerDragunThunderAudio.cs` 复用 site 3，原生窗两端 `TickCount` 相差 31 ms、客机恰好 1 次。第3项 `room-customAmbient`：`Angle` 写回客机本端 `runtimePrototypeData`，原生窗 `roomAmbient=191` | 剩余第4项 `boss-healthbar-jammed` 原生无对应物、第5项 `jammed-replica-body-parts` 覆盖有限、第6项 treadnaught exhaust BLOCKED。不能再加 site：`ValidEvent` 把 `Site>4` 当枪 tenure。[六项盘点](issue318-status-20261102.md)、[SFX](issue318-dragun-thunder-native-20261103.md)、[ambient](issue318-room-customambient-20261103.md) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | 两批共12个候选已汇入 **PR #641**（`integ/332-five-candidates`，`1228640d`），统一协议 **220 / 0.220.0**。PR仍open、未合并，未部署；不据合并或离线结果新增验收 | 编译与离线结果见PR正文及[首批记录](issue332-five-candidate-integration-20261107.md)。本轮未重跑整合树；原生双端、像素及四人负载均未验 |

本轮未新增原生验收；未重核条目以实时票面为准。小怪/Boss优先；#21/#389暂缓。具名VFX #368已收口的有限范围不含另票重开的#182/#194。#194 补 DynaM80 的 0xC6 登记，原生窗 194d 主机 sent=40/客机 rx=24，票面 1/2（关闭条件 2 是父票点名口径问题，已复核：父票那行是「已重开…单独跟踪」的移交，不是覆盖声明）。#182 **2/2 已收口（关闭）**：复制体缺 `PowderSkullParticleController` 豁免已修，独立核验 confirmed 两端同一条 `LateUpdate`。UNCOVERED(particle-offset-residual-80.6%)：客机粒子散布仍约主机 2.7 倍，传递函数只解释 19.4%，其余未归因；未见可见画错。

当前源码 `707be705`（协议155/0.155.0，未部署）：#643持续围巾 **2/4（+2，S1/S2）**，原生R1/R2未跑。#642本地踢击漏采集与#646身体重建缓存已窄修并独立复核，两票仍 **0/4（+0）**；不把局部修复当整条视听验收。见[玩家反馈候选](player-feedback-candidates-20261107.md)。

## 整体仍需验收

- #695有限4/4、#713 3/3：[证据](issue695-native-gc-20261108.md)、[151 全窗](issue695-alloc-window-rate-20261109.json)、[r155–r157](issue695-phase-chunks-heavy-r155-r157-summary-20261109.json)、[r169](issue695-r169-fullslice-20261109.json)、[r170](issue695-r170-tickdetails-20261109.json)、[r173](issue695-r173-fivefloor-20261109.json)、[r174](issue695-r174-hash-time-20261109.json)。151客机407窗/471014帧/207GC、主机410窗/238932帧/194GC；正净非实际分配；锁60减半与堆长满未获因果。r167各1帧>100ms；r168暂停不随used单调，B17113 75.81ms/A17488 69.13ms为GC后独立尾。r169首层Boss客机0/12120、主机1/12120超100ms；r170两端12120帧均0超100ms，B长帧窗PumpReceive82.51ms、A0.22/TickSession0.12ms；非同帧因果。r172首层出口desktop截图遮挡失败，2–5层UNCOVERED；r173仅改unity截图，两端78316/77843帧、dropped=0，5层/5 Boss/4换层/宝箱ending PASS，>100ms A108/B95，剔loading后floor-span A56/B48、非GC A6/B4；cap587.3MiB，F1→5 GC约90/114/116/130/133ms，REPRODUCED(五层诊断长帧)、UNREPRODUCED(稳定客机独有)，根因UNCOVERED。coverage先崩于`$script:checkFiles`，只留夹具FAIL；仅修作用域后外层收据仍FAIL，不算官方PASS。
- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能继续按实时票面。#375三子项未验收，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 本项目已有历史真实Steam使用/传输证据，不能写“从未测过Steam”；App480双账号实验只证明对应路由，不是后续S4改动或本版四人游戏验收。旧BossRush协议115因客机倒地整跑失败，既不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

按[NEXT_GOAL](NEXT_GOAL.md)及根AGENTS接续；入口整理见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)。本页≤8 KiB，专题/发行细节仅链接，不追加逐轮流水。

旧长记录在Git `32bbe9e3`，见[历史检索](../README.md#历史)。产物退役后须重新生成输入，不将未运行检查记作通过。
