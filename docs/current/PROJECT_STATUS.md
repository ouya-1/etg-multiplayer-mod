# 当前项目状态

更新：2026-11-07（#705/PR707，234、2/4）。按用户要求本会话收尾停止，不再扩范围。整体未完；只B归属，不实机/写档/部署/合并/推main。必要PR703不代验收。

## 当前检查点与发行

- 主树/远端`fb92a9be`；候选正常承接PR703，保main707围巾/踢声/身体缓存。下载仍 **v0.151.0 / 协议151**、tag `a6b41111`（PR410），累计说明`32bbe9e3`；未发行/部署。
- [下载与累计变化](RELEASE-v0.151.0.md)；[历史部署/发行台账](RELEASES-LEDGER.md)。V47只是历史接管增量，不是最新下载或重新开发的起点。
- 会话/传输、大厅/角色、探索、战斗奖励、交互、救援、重连/楼层检查点及HUD/结算已有实现，不等全量终验。
- 默认`LegacyP2P`，Sockets显式选择。主机仅楼层边界续局，非任意崩溃还原；Boss身体快照不代附属特效/材质/镜头/换体/特殊路线验收。
- 个人装备约25%降档/60%同档/15%升档，边界合并、token/席位缓存，可重复；用host库/解锁，非各客机池。Master Round另行。
- 救援3秒/2.5范围，重连不免费复活；共享收入、个人支出，普通商店/钱包有本地边界。

## 当前优先项

| Issue | 已合入与当前边界 | 下一步/按需证据 |
|---|---|---|
| [#369 子动画与挂点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/369) | **23/23关闭**。两窗40具、16,470对，按产品`(id,slot,seq)`严格同seq，收到clip/frame差≤2全部达标；v1错读本地播放头的4处已证伪，不用WINDOW | 原v7两FAIL/max12和rootpose死后位移缺口保留；[配对](issue369-child-anim-strict-20261102.md)、[死亡边界](issue369-raw-tick-evidence-20261101.md) |
| [#370 死亡附属物](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) | **11/11 整票收口**。本轮勾 #135：票面通过条款只有两条（根 clip+帧差、碎片簇），无子对象条款，「只验收独立子对象」是该族共用抬头行。失败条款的 `0x10` 指 `MsgEnemySnap` 报文，判据 1 读的是两端 animator 实时读数 | 四色：判据 1 78/62/16/63 ms、帧差 0；判据 2 tx==rx 8/8/6/10、`cardRange=[4,10]`。[窗口](issue135-clean-window-20261102.md)、[三族](issue370-mimics-three-20261102.md) |
| [#371 形态与材质](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371) | **10/10关闭（用户确认）**。九项迁移15–109ms，0xD4配39/39、max78ms。#213无形态控制器，EnemyForm仅六具名控制器、末尾false无通配；新变形actor有保护位 | 仅本票清单，不代全战斗；碎片#370，其余#13/#14。[记录](issue213-no-form-controller-20261102.md)、[覆盖](issue371-named-coverage-20261102.md) |
| [#318 Boss剩余通道](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) | 票面 **3/6（本轮 +1）**。第2项 `dragun-spawnbones-debris`：`native-318-audit-20261030-155849` 主机 `bones totalSent=15`、客机 `recv=15 replay=15 bonesMissing=0`。第1项 `g2-direct-audio`：`src/EtgMultiplayerDragunThunderAudio.cs` 复用 site 3，原生窗两端 `TickCount` 相差 31 ms、客机恰好 1 次。第3项 `room-customAmbient`：`Angle` 写回客机本端 `runtimePrototypeData`，原生窗 `roomAmbient=191` | 剩余第4项 `boss-healthbar-jammed` 原生无对应物、第5项 `jammed-replica-body-parts` 覆盖有限、第6项 treadnaught exhaust BLOCKED。不能再加 site：`ValidEvent` 把 `Site>4` 当枪 tenure。[六项盘点](issue318-status-20261102.md)、[SFX](issue318-dragun-thunder-native-20261103.md)、[ambient](issue318-room-customambient-20261103.md) |
| [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) | **8/33、open**。PR641两批12候选整合为220/0.220.0，未合并/部署，不据离线新增验收；原五PR和644/645保持open | 本轮未重跑整合树，原生/像素/四人负载未验；[首批记录](issue332-five-candidate-integration-20261107.md)。旧sync_audit缺依赖、#256 FAIL与[#413](issue413-offline-suites-broken-20261105.md)边界保留 |
| [#625](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/625) | **2/3**；PR657决斗215/FB与PR659拳击216/F9各有离线和392源编译，均open | 原生未验，[决斗](issue625-cooppast-duel.md)，整合另行 |

上表按各票自身状态，精简不新增验收。#21/#389暂缓；#368有限收口不含#182/#194。#194为1/2，0xC6原生窗sent40/rx24，父票移交不是覆盖声明。#182为2/2关闭，两端LateUpdate独立确认；粒子散布约2.7倍、80.6%残差未归因，未见可见画错，保UNCOVERED。

#643持续围巾在main707/155为2/4（S1/S2），原生未跑；#642踢击漏采集/#646身体重建缓存窄修并独审，仍各0/4，不代整条视听验收。[玩家反馈](player-feedback-candidates-20261107.md)。

## 内容归属候选

- A至少46/C45裁定及D有限候选保，非全成就/stat穷举；[A专题](content-ownership-a-20261105.md)。B01–B47实际47行/词汇无空白不代功能率，完整矩阵#554，过去/Clockhair与恢复纯机制不猜授。
- #504/PR530、#505/PR532、#508/PR535各2/4仅离线：22世界旗/本人角色/原TIMES_CLEARED分开；原52/73/97窗口不重跑。#492/#512/#506、#494/#480/#486等个人账草稿保。
- 五模式#554/#559/#566/#570/#575、付款#629/PR631均2/4；#634/PR653本人55515、#655/PR658 Ark说明各2/4仅离线，均open未合、不重跑。
- #661/PR663本人1100原2/4保。#665/PR670两旗2/4、221双43/0/五负控/IL18/0保，[范围](issue665-super-rush-flags-20261107.md)。#671/PR674直接10meta实际stacked draft2/4：223双61/0、七负控/full397；原IL28/1误认Br保留，新Ret补证1/0只读，不代原生，[范围](issue671-super-rush-meta-20261107.md)。
- 六Past草稿各2/4，仅离线、树已移除：[Pilot#676/PR683](issue676-pilot-past-progress-20261107.md)、[Convict#679/PR686](issue679-convict-past-progress-20261107.md)、[Marine#680/PR689](issue680-marine-past-progress-20261107.md)、[Hunter#681/PR692](issue681-hunter-past-progress-20261107.md)、[Robot#688/PR694](issue688-robot-past-progress-20261107.md)、[Bullet#690/PR697](issue690-bullet-past-progress-20261107.md)。Bullet232新双38/0、旧r1scene38/1保。[#699/PR703两旗](issue699-cultist-arrival-progress-20261107.md)2/4，双32/0、IL19/full404；旧编辑重叠保，不推完成。保存须备份验证；未WINDOW，拒删不绕。
- [#705/PR707双Lich两旗](issue705-gunslinger-past-flags-20261107.md)2/4；旧内存FAIL保，新r2双25/0/八负控/IL17/full404。B39完成source混断线移交#625，不伪授。

## 整体仍需验收

- #5–#13的权威、恢复、时钟/预算、Goop、事务、展示租约、换层和独立拥有者；同伴/orbital、音频、复合特效、特殊路线、统计/结局等不能因当前优先项缩出目标。
- #14全量机制分母与#15终验，#372音频、#373弹幕、#374枪械、#375拾取提示、#376夹具、#377性能继续按实时票面。#375三子项未验收，长局剩余增长归属#377/#274；五层对照不等于≥30分钟四人通关。
- 本项目已有历史真实Steam使用/传输证据，不能写“从未测过Steam”；App480双账号实验只证明对应路由，不是后续S4改动或本版四人游戏验收。旧BossRush协议115因客机倒地整跑失败，既不是当前版本复现，也不是通关通过。本版真实公网Steam、异地四人、正常难度连续全流程及全Boss像素/死亡生命周期**未重新验收**。
- 测试授权、编译/启动、静态核验、局部读数和原生产品验收分开。存档豁免不证明隔离，不恢复隔离研究；旧失败、未知和清理BLOCKED不改成功、不换方式绕过。

## 后续维护

按[NEXT_GOAL](NEXT_GOAL.md)及根AGENTS接续；入口整理见[#411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/411)。本页≤8 KiB，专题/发行细节仅链接，不追加逐轮流水。

旧长记录在Git `32bbe9e3`，见[历史检索](../README.md#历史)。产物退役后须重新生成输入，不将未运行检查记作通过。
