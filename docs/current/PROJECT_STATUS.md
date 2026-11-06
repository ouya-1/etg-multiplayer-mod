# 当前项目状态

更新：2026-11-06（#543候选）。开场读实时Gitea、fetch origin与差异。目标**全部玩家可见机制与效果同步**，尚未完成。

## 当前检查点与发行

- 主线/本票基线`cb449b38`（#456量具），不代全功能验收；#369两FAIL/max12与#370合法零号修复保留。下载仍 **v0.151.0 / 协议151**、tag `a6b41111`（PR410），累计说明纠正`32bbe9e3`；未发行或部署。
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
| [#332 Boss表现总表](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | 票面0/32，并入子票不算验收。#91首次挨打材质克隆使MaterialKey=0/0xBE沉默已修，四组回放转PASS；碰撞按原生逐体反转，墙位共享TickCount严格配对457对、median0.48/max0.5 | `i91k`仍有收尾、推进与cycle2墙公式/镜头四类失败；[#91](issue91-wallmonger-0xbe-silent-20261103.md)。#77截图门已修，A58/58、B14/14、独立42/42有限通过，retirement不适用/未覆盖，不代全族 |

上表按各票自身状态，精简不新增验收。#21/#389暂缓；#368有限收口不含#182/#194。#194为1/2，0xC6原生窗sent40/rx24，父票移交不是覆盖声明。#182为2/2关闭，两端LateUpdate独立确认；粒子散布约2.7倍、80.6%残差未归因，未见可见画错，保UNCOVERED。

## 内容归属候选

- A38项（既定9/沿原生10/待实现10/缺证8/NO_SAMPLE1），不是全部成就/stat穷举；C45项已有draft PR472/479，B/D未完成。[A专题](content-ownership-a-20261105.md)。
- #492 draft PR522/176/2/4、#512 draft PR525/178/2/4已同步，普通/组资格按本人任务，41/0与84/0替身、19/0与29/0只读IL/full仅离线；不重跑旧窗口。
- #494 draft PR514/2/4本人续局免再5/7费；#480 draft PR482/173/2/4原槽、#486 draft PR496/2/4本人终局。旧证据/失败保留，持久化未验。
- #506 [draft PR528](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/528)已同步/179/2/4，真实session IncrementStat后观察，E7/E8专用run事件不混猎杀/历史AddStats；48/0替身、18/0只读IL/PlanOnly/full及独立静态仅离线。
- #504 draft PR530/180/2/4原22Boss旗、#505 child PR532/182/2/4本人枪龙三位已同步；52/17与73/20替身/只读IL/full仅离线，181撞号已避让不改旧结果。
- #508 [draft PR535](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/535)已同步/183/2/4，base为PR528主题：E7明确20B/有限stat，不重放FloorCleared；97/0替身、22/0只读IL/full与独立静态仅离线。
- #515 draft PR542/184/2/4已同步，Key80原次数保持，107/0替身/IL27/full仅离线。#543 [draft PR546](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/546)已同步/185/2/4，base PR542主题，仅Master永久94；125/0替身/IL33/full离线。run双计/房级无伤/COMPLETION_TIME缺证；未验证，需实机并先备份存档。未用WINDOW/清理BLOCKED。

## 整体仍需验收

- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能继续按实时票面。#375三子项未验收，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 本项目已有历史真实Steam使用/传输证据，不能写“从未测过Steam”；App480双账号实验只证明对应路由，不是后续S4改动或本版四人游戏验收。旧BossRush协议115因客机倒地整跑失败，既不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

开场文档精简及用户规则修订见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)，只整理文档，不新增产品验收。在现有章节/表格中更新当前状态，保持≤8 KiB；不要继续追加逐轮接续、哈希/回收量或重复全文。每轮详情放对应Issue及专题记录，发布累计变化放发布说明。开场按[NEXT_GOAL](NEXT_GOAL.md)，操作按根AGENTS；专题只按需展开。

旧流水账见Git提交`32bbe9e3`及[历史检索](../README.md#历史)；旧结论/专题/兼容fixture保留，退役输入重新生成，不补记重放通过。
