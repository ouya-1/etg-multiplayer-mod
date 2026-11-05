# 当前项目状态

更新：2026-11-06。本主题仅新增#521 Clone候选，不改主线接受点。新会话须读取实时Gitea、fetch origin及本地差异，不能把本页当永久接续点；全部玩家可见同步尚未完成。

## 当前检查点与发行

- 本轮真实main基线`cb449b38`（#456量具/原生结果），不回退；#369原Spectre两FAIL/max12、#370历史有限证据保留。最新下载仍 **v0.151.0 / 协议151**，产品tag`a6b41111`（PR410），双包/累计说明纠正`32bbe9e3`；本票177/0.177.0只是开放候选，未发行/正式部署。
- [下载与累计变化](RELEASE-v0.151.0.md)；[历史部署/发行台账](RELEASES-LEDGER.md)。V47只是历史接管增量，不是最新下载或重新开发的起点。
- 已有会话/传输、大厅/角色、独立探索、战斗奖励、世界交互、倒地救援、重连与楼层检查点、HUD/结算实现；有代码或局部实测不等于全量终验，不提供失真的统一完成百分比。
- 传输默认仍为`LegacyP2P`，Sockets需显式选择。主机恢复是楼层边界续局，不是任意崩溃房间还原；Boss身体快照通过不能代替附属特效、粒子、材质、镜头、阶段换体和特殊路线验收。
- 普通个人装备按同类约25%降档、60%同档、15%升档抽取，边界合并，按token/席位缓存；仍可能重复或回退，使用主机物品库/解锁状态，不是各客机独立解锁池。Master Round等另行处理。
- 救援持续3秒、范围2.5；死亡状态重连不免费复活。经济采用共享收入与个人支出的设计，普通商店/钱包有本地边界，不能把所有不同步都当作缺陷。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23 已收口（关闭）**。两轮原生双端窗（full 29具 / dense 11具），按产品自己的`(实体id,slot,seq)`三元组**严格同 seq**配对、不用时间窗口，客机侧读收到的记录帧号：合计 16,470 对，clip 名与 frame 差≤2 **全部达标、零超出**。v1 曾误把客机本地播放头当收到值而假报 4 处超差，已用同一条记录 `rxframe frame=0/aframe=3` 证伪并更正 | 原v7两FAIL/max12与新rootpose死后位移缺口原样保留，未被本次收口洗绿；[配对方法](issue369-child-anim-strict-20261102.md)、[死亡边界](issue369-raw-tick-evidence-20261101.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。本轮勾 #135：票面通过条款只有两条（根 clip+帧差、碎片簇），无子对象条款，「只验收独立子对象」是该族共用抬头行。失败条款的 `0x10` 指 `MsgEnemySnap` 报文，判据 1 读的是两端 animator 实时读数 | 四色：判据 1 78/62/16/63 ms、帧差 0；判据 2 tx==rx 8/8/6/10、`cardRange=[4,10]`。[窗口](issue135-clean-window-20261102.md)、[三族](issue370-mimics-three-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10，已关闭（用户确认）**。`native-371n` 按票面逐子项点名：9 项形态迁移全在门限内（15–109ms）、0xD4 配对 39/39 max 78ms。末项 **#213** 判据1成立——`EnemyForm` 适配器表只登记六个有状态字段的控制器，`ReadEnemyForm` 末尾 `return false` 无通配无默认；两具原生本就无形态控制器；`Transmogrify` 产出全新普通 AIActor、只置 `IsTransmogrified` 作二次变形保护 | **关闭只表示本票清单内判据逐项判定**，不代表各族战斗表现整体验收；头盔碎片属 #370，公共身体/房间/状态/黑化/动画音频仍按 #13/#14。[记录](issue213-no-form-controller-20261102.md)、[点名覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | 票面 **3/6（本轮 +1）**。第2项 `dragun-spawnbones-debris`：`native-318-audit-20261030-155849` 主机 `bones totalSent=15`、客机 `recv=15 replay=15 bonesMissing=0`。第1项 `g2-direct-audio`：`src/EtgMultiplayerDragunThunderAudio.cs` 复用 site 3，原生窗两端 `TickCount` 相差 31 ms、客机恰好 1 次。第3项 `room-customAmbient`：`Angle` 写回客机本端 `runtimePrototypeData`，原生窗 `roomAmbient=191` | 剩余第4项 `boss-healthbar-jammed` 原生无对应物、第5项 `jammed-replica-body-parts` 覆盖有限、第6项 treadnaught exhaust BLOCKED。不能再加 site：`ValidEvent` 把 `Site>4` 当枪 tenure。[六项盘点](issue318-status-20261102.md)、[SFX](issue318-dragun-thunder-native-20261103.md)、[ambient](issue318-room-customambient-20261103.md) |
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | 历史摘要0/32；并子票不算验收。#91 MaterialKey首次受伤后克隆材质使0xBE沉默，6行修复后四类PASS；死亡collider应按原逐体反转，严格TickCount配墙457对median0.48/max0.5 | 历史i91k仍有replay-ended/advance-travel/wall-formula/camera-follows-wall失败，保留于[#91详情](issue91-wallmonger-0xbe-silent-20261103.md)，后续按实时票面；#77截图门修复A58/58、B14/14，retirement具名不适用不是全面通过 |
| [#521 Clone](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/521) | [PR526](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/526)实际9产品路径：全灭主机只选一件，各端原效果保库存回起始路线；177未合入。最终Plan/full390源0错、CLR75/0、独立STATIC，2/3(+2) | R1双端/四端、多Clone、普通/Shortcut/rush与检查点未验；Super有意映射非原dispatch。[规则与边界](issue521-team-clone-20261106.md)，不以普通救援/restart代Clone |

上述旧摘要按实时票面接续；#521不改小怪/Boss验收。#21/#389暂缓。#368有限收口不含#182/#194重开：#194历史194d为1/2；#182历史2/2关闭，粒子散布残差80.6%未归因，保留旧结论不洗绿。#457/458等前提PR均已有实际源码，本轮不重复实现。

## 整体仍需验收

- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能继续按实时票面。#375三子项未验收，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 本项目已有历史真实Steam使用/传输证据，不能写“从未测过Steam”；App480双账号实验只证明对应路由，不是后续S4改动或本版四人游戏验收。旧BossRush协议115因客机倒地整跑失败，既不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

开场文档精简及用户规则修订见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)，只整理文档，不新增产品验收。在现有章节/表格中更新当前状态，保持≤8 KiB；不要继续追加逐轮接续、哈希/回收量或重复全文。每轮详情放对应Issue及专题记录，发布累计变化放发布说明。开场按[NEXT_GOAL](NEXT_GOAL.md)，操作按根AGENTS；专题只按需展开。

本次精简前的大段历史流水账保存在Git提交`32bbe9e3`，见[历史检索说明](../README.md#历史)。旧结论没有改写，专题证据/兼容fixture未删除；旧原始产物退役后需要的新输入必须重新生成，不能补记重放通过。
