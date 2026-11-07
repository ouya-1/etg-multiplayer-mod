# 当前项目状态

更新：2026-11-07（#676 Pilot候选224，1/4、待draft）。整体同步未完；本轮只B归属，不实机/写档/部署/合并/推main。必要父PR674→670→663→644不代本票验收，[父范围](issue614-past-scene-candidate-20261107.md)。

## 当前检查点与发行

- 主树/远端`2764a75e`（154）；本候选从该main正常merge自有PR674，保#642/646与父产品，仅版本冲突解224。旧失败保留。下载仍 **v0.151.0 / 协议151**、tag `a6b41111`（PR410），累计说明`32bbe9e3`；未发行/部署。
- [下载与累计变化](RELEASE-v0.151.0.md)；[历史部署/发行台账](RELEASES-LEDGER.md)。V47只是历史接管增量，不是最新下载或重新开发的起点。
- 已有会话/传输、大厅/角色、独立探索、战斗奖励、世界交互、倒地救援、重连与楼层检查点、HUD/结算实现；有代码或局部实测不等于全量终验，不提供失真的统一完成百分比。
- 传输默认仍为`LegacyP2P`，Sockets需显式选择。主机恢复是楼层边界续局，不是任意崩溃房间还原；Boss身体快照通过不能代替附属特效、粒子、材质、镜头、阶段换体和特殊路线验收。
- 普通个人装备按同类约25%降档、60%同档、15%升档抽取，边界合并，按token/席位缓存；仍可能重复或回退，使用主机物品库/解锁状态，不是各客机独立解锁池。Master Round等另行处理。
- 救援持续3秒、范围2.5；死亡状态重连不免费复活。经济采用共享收入与个人支出的设计，普通商店/钱包有本地边界，不能把所有不同步都当作缺陷。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23关闭**。两窗40具、16,470对，按产品`(id,slot,seq)`严格同seq，收到clip/frame差≤2全部达标；v1错读本地播放头的4处已证伪，不用WINDOW | 原v7两FAIL/max12和rootpose死后位移缺口保留；[配对](issue369-child-anim-strict-20261102.md)、[死亡边界](issue369-raw-tick-evidence-20261101.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。本轮勾 #135：票面通过条款只有两条（根 clip+帧差、碎片簇），无子对象条款，「只验收独立子对象」是该族共用抬头行。失败条款的 `0x10` 指 `MsgEnemySnap` 报文，判据 1 读的是两端 animator 实时读数 | 四色：判据 1 78/62/16/63 ms、帧差 0；判据 2 tx==rx 8/8/6/10、`cardRange=[4,10]`。[窗口](issue135-clean-window-20261102.md)、[三族](issue370-mimics-three-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10关闭（用户确认）**。九项迁移15–109ms，0xD4配39/39、max78ms。#213无形态控制器，EnemyForm仅六具名控制器、末尾false无通配；新变形actor有保护位 | 仅本票清单，不代全战斗；碎片#370，其余#13/#14。[记录](issue213-no-form-controller-20261102.md)、[覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | 票面 **3/6（本轮 +1）**。第2项 `dragun-spawnbones-debris`：`native-318-audit-20261030-155849` 主机 `bones totalSent=15`、客机 `recv=15 replay=15 bonesMissing=0`。第1项 `g2-direct-audio`：`src/EtgMultiplayerDragunThunderAudio.cs` 复用 site 3，原生窗两端 `TickCount` 相差 31 ms、客机恰好 1 次。第3项 `room-customAmbient`：`Angle` 写回客机本端 `runtimePrototypeData`，原生窗 `roomAmbient=191` | 剩余第4项 `boss-healthbar-jammed` 原生无对应物、第5项 `jammed-replica-body-parts` 覆盖有限、第6项 treadnaught exhaust BLOCKED。不能再加 site：`ValidEvent` 把 `Site>4` 当枪 tenure。[六项盘点](issue318-status-20261102.md)、[SFX](issue318-dragun-thunder-native-20261103.md)、[ambient](issue318-room-customambient-20261103.md) |
| [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | **8/33、open**。PR641整合208，World两行保；compile-only/五套件144、33+32、74+96、28、30/角标42/42/生命周期144/变异22/25预期红仅有限+0。PR644场景214、PR645材质212未合 | 缺sync_audit/bin两项BLOCKED；同伴stub310/0、S2缺#256仍FAIL，旧失败保；[#413](issue413-offline-suites-broken-20261105.md)、[PR641](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/641)。#91材质/四组PASS、#77截图修复与旧i91k失败不代全族 |

上表按各票自身状态，精简不新增验收。#21/#389暂缓；#368有限收口不含#182/#194。#194为1/2，0xC6原生窗sent40/rx24，父票移交不是覆盖声明。#182为2/2关闭，两端LateUpdate独立确认；粒子散布约2.7倍、80.6%残差未归因，未见可见画错，保UNCOVERED。

## 内容归属候选

- A至少46/C45裁定及D有限候选保，非全成就/stat穷举；[A专题](content-ownership-a-20261105.md)。B01–B47实际47行/词汇无空白不代功能率，完整矩阵#554，过去/Clockhair与恢复纯机制不猜授。
- #504/PR530、#505/PR532、#508/PR535各2/4仅离线：22世界旗/本人角色/原TIMES_CLEARED分开；原52/73/97窗口不重跑。#492/#512/#506、#494/#480/#486等个人账草稿保。
- #554/#559/#566/#570/#575五模式原draft各2/4；#629/PR631本人原付款/客机人话2/4不重跑。#634/PR653本人55515两行/217、109/0/IL24/0/负控8/30有限2/4；#655/PR658 Ark UI14行、22/0/IL12/0及七负控有限2/4，均open未合。
- #661/PR663本人1100原2/4保。#665/PR670两旗2/4、221双43/0/五负控/IL18/0保，[范围](issue665-super-rush-flags-20261107.md)。#671/PR674直接10meta实际stacked draft2/4：223双61/0、七负控/full397；原IL28/1误认Br保留，新Ret补证1/0只读，不代原生，[范围](issue671-super-rush-meta-20261107.md)。
- #676 Pilot1/4仅STATIC：固定Pilot1000/world18001/stat50+1本人账，End仅角色；Actor与Handle原world都保。224新CLR双54/0、九负控、只读IL25/0、full399有限通过，旧夹具编译失败保，actual draft待交，[范围](issue676-pilot-past-progress-20261107.md)。#679/680/681仅Convict/Marine/Hunter裁定0/4，无代码/PR。持久化须实机先备份，未WINDOW；旧local/TEMP拒删不绕，665/671树已移除；222/225/226/227归适配方。

## 整体仍需验收

- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能继续按实时票面。#375三子项未验收，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 本项目已有历史真实Steam使用/传输证据，不能写“从未测过Steam”；App480双账号实验只证明对应路由，不是后续S4改动或本版四人游戏验收。旧BossRush协议115因客机倒地整跑失败，既不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

开场按[NEXT_GOAL](NEXT_GOAL.md)与根AGENTS，专题按需展开。当前摘要≤8 KiB，只更新现有章节；每票细节放Issue及专题，不堆接续流水账。文档精简不新增产品验收，规则修订见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)。

旧流水账见Git提交`32bbe9e3`及[历史检索](../README.md#历史)；旧结论/专题/兼容fixture保留，退役输入重新生成，不补记重放通过。
