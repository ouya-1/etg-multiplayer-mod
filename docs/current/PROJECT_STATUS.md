# 当前项目状态

更新：2026-11-06。当前摘要不代实时Gitea、fetch及本地差异核验。整体目标是**全部玩家可见机制与效果同步**，尚未完成。#564/PR577枪魂全灭单目标与原房重置候选192已交2/3（STATIC/496fake及元数据/编译），未原生/合main/部署；[专题](issue564-team-gunsoul-reset-20261106.md)。

## 当前检查点与发行

- 最新有限量具源 `4420746d`：#369只补默认关闭逐seq/实际应用边界，新Spectre窗两FAIL/max12保留，不是功能验收。#370此前`90adf1de`迟发同具归属及D3 2→2有限证据保留，可见归属仍未验；`c657728c`合法零号修复不回退。最新可下载测试版仍为 **v0.151.0 / 协议151**，产品tag `a6b41111`（PR410），双包/累计说明纠正`32bbe9e3`；本轮未发行、未替换正式插件。
- [下载与累计变化](RELEASE-v0.151.0.md)；[历史部署/发行台账](RELEASES-LEDGER.md)。V47只是历史接管增量，不是最新下载或重新开发的起点。
- 已有会话/传输、大厅/角色、独立探索、战斗奖励、世界交互、倒地救援、重连与楼层检查点、HUD/结算实现；有代码或局部实测不等于全量终验，不提供失真的统一完成百分比。
- 传输默认仍为`LegacyP2P`，Sockets需显式选择。主机恢复是楼层边界续局，不是任意崩溃房间还原；Boss身体快照通过不能代替附属特效、粒子、材质、镜头、阶段换体和特殊路线验收。
- 普通个人装备按同类约25%降档、60%同档、15%升档抽取，边界合并，按token/席位缓存；仍可能重复或回退，使用主机物品库/解锁状态，不是各客机独立解锁池。Master Round等另行处理。
- 救援持续3秒、范围2.5；死亡状态重连不免费复活。经济采用共享收入与个人支出的设计，普通商店/钱包有本地边界，不能把所有不同步都当作缺陷。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23，关闭**。full29具/dense11具双端窗按`(实体id,slot,seq)`严格同seq读客机收到值，16,470对clip及帧差≤2达标；v1误读播放头的4处假报已按原记录纠正 | 原v7两FAIL/max12、rootpose死后位移缺口保留；[配对](issue369-child-anim-strict-20261102.md)、[死亡](issue369-raw-tick-evidence-20261101.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。本轮勾 #135：票面通过条款只有两条（根 clip+帧差、碎片簇），无子对象条款，「只验收独立子对象」是该族共用抬头行。失败条款的 `0x10` 指 `MsgEnemySnap` 报文，判据 1 读的是两端 animator 实时读数 | 四色：判据 1 78/62/16/63 ms、帧差 0；判据 2 tx==rx 8/8/6/10、`cardRange=[4,10]`。[窗口](issue135-clean-window-20261102.md)、[三族](issue370-mimics-three-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，用户确认关闭**。`native-371n`9项迁移15–109ms、0xD4配对39/39 max78ms；#213两具原无形态控制器，适配表仅六类、尾部false，Transmogrify产全新普通AIActor | 仅清单验收，不代全战斗；碎片归#370，公共通道归#13/#14。[#213](issue213-no-form-controller-20261102.md)、[点名](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | **3/6**。第2项bones主发15/客收重放15、missing0；第1项g2音效复用site3，两端TickCount差31ms、客恰好1次；第3项ambient写客本端runtimePrototypeData，原生roomAmbient=191 | 第4项jammed血条原生无物、第5项jammed部件覆盖有限、第6项treadnaught exhaust BLOCKED。Site>4已属枪tenure，不再加site。[盘点](issue318-status-20261102.md)、[SFX](issue318-dragun-thunder-native-20261103.md)、[ambient](issue318-room-customambient-20261103.md) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | 票面0/32，子票不代总验收。#91材质实例导致0xBE沉默已修，四类replay转PASS；死亡碰撞判据改为原逐体反转。墙位置457对严格TickCount配对，median0.48/max0.5（预算2.0） | `i91k`仍FAIL：replay-ended、advance-travel及cycle2的wall-formula/camera-follows-wall；[详情](issue91-wallmonger-0xbe-silent-20261103.md)。#77截图门已修：A58/58、B14/14，独立receipts42/42，B真实PNG0→17；client.retirement显式不适用/uncovered。G5门与44个wrapper旧哈希断言已修 |

状态以票面为准，小怪/Boss优先；#21/#389暂缓。#368有限收口不含#182/#194。#194补DynaM80 0xC6，sent40/rx24，1/2，父票只移交不声明覆盖。#182已2/2关闭，PowderSkullParticleController豁免修后两端同一LateUpdate独立核实；客机粒子散布仍约2.7倍，80.6%偏移残差未归因，未见可见画错。精简不新增验收。

## 整体仍需验收

- 适配审计候选仅topic/open，不合main：#457/PR461真实挑战房源码1/3，#458/PR462真实共享翻滚钟2/3；#541/PR544逃房与#548/PR553友情饼各2/3，未实机。#558/PR561枪魂私人尸包2/3（STATIC/fake/编译），整层Reset未适配；[本票记录](issue558-personal-gunsoul-pile-20261106.md)。不重跑旧窗或把编译/fake当原生。
- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能继续按实时票面。#375三子项未验收，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 本项目已有历史真实Steam使用/传输证据，不能写“从未测过Steam”；App480双账号实验只证明对应路由，不是后续S4改动或本版四人游戏验收。旧BossRush协议115因客机倒地整跑失败，既不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

开场文档精简及用户规则修订见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)，只整理文档，不新增产品验收。在现有章节/表格中更新当前状态，保持≤8 KiB；不要继续追加逐轮接续、哈希/回收量或重复全文。每轮详情放对应Issue及专题记录，发布累计变化放发布说明。开场按[NEXT_GOAL](NEXT_GOAL.md)，操作按根AGENTS；专题只按需展开。

本次精简前的大段历史流水账保存在Git提交`32bbe9e3`，见[历史检索说明](../README.md#历史)。旧结论没有改写，专题证据/兼容fixture未删除；旧原始产物退役后需要的新输入必须重新生成，不能补记重放通过。
