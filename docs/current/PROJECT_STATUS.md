# 当前项目状态

更新：2026-11-05（#480候选）。开场读实时Gitea、fetch origin与本地差异。整体目标是**全部玩家可见机制与效果同步**，尚未完成。

## 当前检查点与发行

- 最新主线夹具已推进至`c3649ce0`（#94判据修订），本内容候选从`d4c2765e`分出；不把夹具提交当全功能验收。#369历史两FAIL/max12及#370合法零号修复保留。最新下载仍 **v0.151.0 / 协议151**、tag `a6b41111`（PR410），累计说明纠正`32bbe9e3`；本轮未发行或部署。
- [下载与累计变化](RELEASE-v0.151.0.md)；[历史部署/发行台账](RELEASES-LEDGER.md)。V47只是历史接管增量，不是最新下载或重新开发的起点。
- 已有会话/传输、大厅/角色、独立探索、战斗奖励、世界交互、倒地救援、重连与楼层检查点、HUD/结算实现；有代码或局部实测不等于全量终验，不提供失真的统一完成百分比。
- 传输默认仍为`LegacyP2P`，Sockets需显式选择。主机恢复是楼层边界续局，不是任意崩溃房间还原；Boss身体快照通过不能代替附属特效、粒子、材质、镜头、阶段换体和特殊路线验收。
- 普通个人装备按同类约25%降档、60%同档、15%升档抽取，边界合并，按token/席位缓存；仍可能重复或回退，使用主机物品库/解锁状态，不是各客机独立解锁池。Master Round等另行处理。
- 救援持续3秒、范围2.5；死亡状态重连不免费复活。经济采用共享收入与个人支出的设计，普通商店/钱包有本地边界，不能把所有不同步都当作缺陷。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23关闭**。两窗40具、16,470对，按产品`(id,slot,seq)`严格同seq，收到的clip/frame差≤2全部达标；v1错读本地播放头的4处已证伪，不用WINDOW | 原v7两FAIL/max12及rootpose死后位移缺口保留；[配对](issue369-child-anim-strict-20261102.md)、[死亡边界](issue369-raw-tick-evidence-20261101.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。本轮勾 #135：票面通过条款只有两条（根 clip+帧差、碎片簇），无子对象条款，「只验收独立子对象」是该族共用抬头行。失败条款的 `0x10` 指 `MsgEnemySnap` 报文，判据 1 读的是两端 animator 实时读数 | 四色：判据 1 78/62/16/63 ms、帧差 0；判据 2 tx==rx 8/8/6/10、`cardRange=[4,10]`。[窗口](issue135-clean-window-20261102.md)、[三族](issue370-mimics-three-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n` 按票面逐子项点名：9 项形态迁移全在门限内（15–109ms）、0xD4 配对 39/39 max 78ms。末项 **#213** 判据1成立——`EnemyForm` 适配器表只登记六个有状态字段的控制器，`ReadEnemyForm` 末尾 `return false` 无通配无默认；两具原生本就无形态控制器；`Transmogrify` 产出全新普通 AIActor、只置 `IsTransmogrified` 作二次变形保护 | **关闭只表示本票清单内判据逐项判定**，不代表各族战斗表现整体验收；头盔碎片属 #370，公共身体/房间/状态/黑化/动画音频仍按 #13/#14。[记录](issue213-no-form-controller-20261102.md)、[点名覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | 票面 **3/6（本轮 +1）**。第2项 `dragun-spawnbones-debris`：`native-318-audit-20261030-155849` 主机 `bones totalSent=15`、客机 `recv=15 replay=15 bonesMissing=0`。第1项 `g2-direct-audio`：`src/EtgMultiplayerDragunThunderAudio.cs` 复用 site 3，原生窗两端 `TickCount` 相差 31 ms、客机恰好 1 次。第3项 `room-customAmbient`：`Angle` 写回客机本端 `runtimePrototypeData`，原生窗 `roomAmbient=191` | 剩余第4项 `boss-healthbar-jammed` 原生无对应物、第5项 `jammed-replica-body-parts` 覆盖有限、第6项 treadnaught exhaust BLOCKED。不能再加 site：`ValidEvent` 把 `Site>4` 当枪 tenure。[六项盘点](issue318-status-20261102.md)、[SFX](issue318-dragun-thunder-native-20261103.md)、[ambient](issue318-room-customambient-20261103.md) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | 票面0/32，并入子票不算验收。#91首次挨打材质克隆使MaterialKey=0/0xBE沉默，已修；四组回放转PASS。碰撞判据改按原生逐体反转；墙位改共享TickCount严格配对（457对、median0.48/max0.5） | `i91k`仍有收尾、推进与cycle2墙公式/镜头四类失败，原结论保留；[#91详情](issue91-wallmonger-0xbe-silent-20261103.md)。#77截图门已修，A58/58、B14/14及独立42/42有限通过；retirement登记不适用/未覆盖，不代整族终验 |

上表各票按各自状态，不由文档精简新增验收。#21/#389暂缓；#368有限收口不含#182/#194。#194为1/2，0xC6原生窗sent40/rx24；父票移交不是覆盖声明。#182为2/2关闭，PowderSkullParticleController豁免已修且两端LateUpdate独立确认；粒子散布约2.7倍、80.6%残差未归因，未见可见画错，保UNCOVERED。

## 内容归属候选

- C神龛/NPC矩阵45项已交开放draft PR472（#470老者沿原生拒赠）/479（#464魔眼共享配方、个人供品与在场清零，协议169），未合并/未实机；历史失败保留。独立静态/替身结果不代正常放置与真实个人档验收。
- A矩阵30项分类：既定9、沿原生6、已定待实现6、缺证8、NO_SAMPLE1，不是完成率；B/D尚未完成。Tailor就是内部Elevator Sherpa，已更正别名；Hector未绑定不猜。猎杀表现包缺原生奖励资格，不能直接加永久进度。
- #480已交[draft PR482](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/482)：本人A–D原槽，hostA/clientB合法；host11/client12、income10/NPC2，协议173。最终PlanOnly/私有编译通过，替身43/0、只读IL21/0，独立静态接受，2/4（+1）。未验证，需实机并先备份存档；未游戏/存档/部署，结构变更保BLOCKED，详见[专题](content-ownership-a-20261105.md)。

## 整体仍需验收

- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能继续按实时票面。#375三子项未验收，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 本项目已有历史真实Steam使用/传输证据，不能写“从未测过Steam”；App480双账号实验只证明对应路由，不是后续S4改动或本版四人游戏验收。旧BossRush协议115因客机倒地整跑失败，既不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

开场文档精简及用户规则修订见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)，只整理文档，不新增产品验收。在现有章节/表格中更新当前状态，保持≤8 KiB；不要继续追加逐轮接续、哈希/回收量或重复全文。每轮详情放对应Issue及专题记录，发布累计变化放发布说明。开场按[NEXT_GOAL](NEXT_GOAL.md)，操作按根AGENTS；专题只按需展开。

旧流水账见Git提交`32bbe9e3`及[历史检索](../README.md#历史)；旧结论/专题/兼容fixture保留，退役输入须重新生成，不补记重放通过。
