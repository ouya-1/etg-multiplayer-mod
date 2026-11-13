# A：元进度与存档归属

更新：2026-11-13（仅#486当前融合）。原审计从`78e6e910`增量继续；#480原候选基线`d4c2765e`、#486原候选基线`c6ef1c20`及下文2026-11-06证据保留。当前从`e6908a7d`正常融合正式PR496 head `9ef18613`，受检W`0d108cf7`/应用C`86649f59`；wire255/compat266/0.266.0不变，已PR897合main`6292cce6`/关功能486及原496、正文state回读；实机未验。分类和建票数量不是功能完成率。

## 边界与事实源

- 主树tracked改动或EtG运行时只读审计/Issue，不编译、编辑或提交。00:12:30重新fetch并核两者空闲后建`../etgm-486-audit`；每大段编辑和执行前独立再核。主树在此期间继续推进，未reset/rebase/覆盖他人工作。
- 实时Issue/PR/里程碑逐页读完，相关正文/全部唯一评论核count。原生以只读decompiled及实际资源绑定为准；主树CodeGraph优先，独立worktree无索引直接读。wiki raw403改Jina正文，不混Enter/Exit。
- 未启动/结束游戏、Steam或他人进程；未部署、联机、写/读/复制/迁移玩家存档，未执行真实Save、SetFlag、SetCharacterSpecificFlag或RegisterStatChange。CLR替身允许，编译只读程序集引用。所有持久化均**未验证，需实机并先备份存档**。
- 沿用#14 E14个人永久档合同，不复制整个m_flags。#480专题的完整首轮矩阵/失败与证据保留在draft PR482，不改写历史结论；本页增量维护同名专题，不再造另一份根目录进度。未用WINDOW，N/T不适用。

## 矩阵（30项）

模式/世界对象无对应的记“—”；支持只指目标，不是实机已通过。

| ID / 内容 | 归属 / 进度 | 模式 / 对象 | 原生 / 当前源码 / 票 | 结论与剩余 |
|---|---|---|---|---|
| A01 全局flags | 个人 / 回写各自存档 | — / — | GameStatsManager:22/450；HostCheckpointState:301；#14 E14 | 既定：生成上下文不复制个人永久m_flags |
| A02 角色flags | 个人 / 回写各自存档 | — / — | GameStatsManager:480/499；Past replay；#14/#108–114 | 既定：角色、账号保真，不全队授同角色Past |
| A03 session统计 | 个人 / 回写各自存档 | — / — | GameStatsManager:422/324/201；HostCheckpointState:275；#7 | 既定：恢复统计不是一次原生增量事件 |
| A04 成就提示 | 个人 / 回写各自存档 | — / — | GameStatsManager:465/1081；#14 E14 | 沿原生：合法本地writer触发原判断，不直接全开平台成就 |
| A05 普通Boss首杀 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | AIActor:2970/2976/2983/3019；EnemyReplicaLifecycle:28/37；#6/#14 | 已定待实现：只传真实资格和实际绑定flag；BulletBro/Statues直接writer另核，Past/教程/模板不混 |
| A06 Dragun个人条件 | 个人 / 回写各自存档 | — / 主机裁决后广播 | AIActor:2984–3006按原角色/模式 | 已定待实现：Robot/Bullet/Eevee各看本人，Blessing/Turbo留B，不广播主机角色结论 |
| A07 原生击杀累计 | 全队共享 / 回写各自存档 | — / 主机裁决后广播 | AIActor:3013；Combat:1054仅PlayerRunStats | 已定待实现：同一原生有效事件，在场各账号计原1；death/remove无资格，猎杀hook先于累计writer不能混称同点 |
| A08 mod结算击杀 | 主机权威 / 仅会话内临时 | — / 主机裁决后广播 | Combat:1054/1123；#436 PR437 | 既定：致命信用与世界Boss总数，不写个人永久击杀 |
| A09 KillsThisRun | 个人 / 仅会话内临时 | — / — | HealthHaver:741；DeathPage:240/248；Lifecycle:439 | 既定：失活原双人页不代永久ENEMIES_KILLED，本局走mod结算 |
| A10 倒地次数 | 个人 / 仅会话内临时 | — / 主机裁决后广播 | PlayerController:4460；Lifecycle:525；#7/#413 | 既定：救起能继续的倒地不永久+1 |
| A11 普通最终死亡 | 个人 / 回写各自存档 | — / 主机裁决后广播 | PlayerController:5094/5096；Lifecycle:206/439；#486 | 已定待实现：本人最终reason1一次；15行候选，替身/编译通过；Pig/Clone/Past与持久化未验 |
| A12 Frifle普通猎杀 | 个人 / 回写各自存档 | — / 主机裁决后广播 | MonsterHuntProgress:108；AIActor:2970/2974；#492 refs #10/#14 | 已定待实现：#492为1/4仅裁定；各自ActiveQuest/GUID/原数，不用退休actor推断资格 |
| A13 石柱猎杀/领奖 | 个人 / 回写各自存档 | — / 主机裁决后广播 | BossStatueDeathController:135/139；MonsterHuntProgress:84/59；TriggerNextMonsterHunt:26/29 | 缺证：最终Kali整组一次，领奖属于交互者，5枚币沿实际拾取，不在死亡时直接授所有奖励 |
| A14 铁匠四材料 | 个人 / 回写各自存档 | — / — | BlacksmithDetectItem:48；TakeBlacksmithPickup:34/70；#10 | 沿原生：交材料者推进，完整FSM/奖励未验 |
| A15 机器人电视 | 个人 / 回写各自存档 | — / — | BlacksmithDetectItem:72；TakeBlacksmithPickup；角色flag51101 | 沿原生：交付账号解锁，准入不代交付/可选验收 |
| A16 Ox跨局层数 | 个人 / 回写各自存档 | — / 主机裁决后广播 | RobotArmQuestController:19/107；Dumbwaiter:89/92 | 缺证：保原5→0与Forge前置，动态部件归属未闭环 |
| A17 机械臂/气球持有 | 个人 / 仅会话内临时 | — / 主机裁决后广播 | RobotArmItem:74；BalloonsItem:75；QuestController:83 | 缺证/适配：远端不是完整PlayerController，不以副本代销毁 |
| A18 Tailor/Tinker捷径 | 个人 / 回写各自存档 | — / — | SherpaDetectItem:47；TakeSherpaPickup:53/75；Shortcuts | 沿原生：同一内部Elevator Sherpa，不拆另一裁缝；付款个人，世界进入留B/D |
| A19 霸权币余额 | 个人 / 回写各自存档 | — / 主机裁决后广播 | CurrencyPickup:131；FourPlayerMetaScenario:22/114；#14 | 既定：仅拾取者，不套普通硬币共享收入 |
| A20 前厅meta库存 | 个人 / 回写各自存档 | — / — | MetaShopController:273/278；ShopItemController:630/649；#10 | 沿原生：买者解锁本人库存，不复制公共地牢货位 |
| A21 偷窃解锁 | 个人 / 回写各自存档 | — / — | ShopItemController:604/607；#10/#442 | 既定：行动者记stat/flag，仇恨广播不授全队 |
| A22 角色可选 | 个人 / 回写各自存档 | — / — | 9个实际FoyerCharacterSelectFlag；Foyer:306；flag:31/47/51；#494 | 缺证收窄：正常个人门保留；续局重建错误复用5/7meta门，#494为1/4仅裁定；主机成功快照覆盖临时扣款，不虚称全路径双扣 |
| A23 服装/起始枪皮肤 | 个人 / 回写各自存档 | — / — | 7具CharacterCostumeSwapper:25/112；AlternateGunShrine:70 | 沿原生：实际服装看本人角色KILLED_PAST；枪皮肤看KILLED_PAST_ALTERNATE_COSTUME；PS special恒false，不私自开启 |
| A24 Ledge等任务 | 个人 / 回写各自存档 | — / — | LedgeGoblinHelmet:26/49–57；实际FSM SetSaveFlag；#10/#14 | 缺证收窄：救出28501、三次28505/28515/28525、领奖28540已绑；完整个人交付/生成未闭环，Tailor已归A18 |
| A25 Hector | 未裁 / 未裁 | — / — | 无已绑定具名源/FSM或可靠wiki对象 | NO_SAMPLE：不猜Hegemony，不称原版不存在 |
| A26 六角色Past | 个人 / 回写各自存档 | — / 主机裁决后广播 | Pilot284/Marine251/Guide270/Convict332/Robot265/BulletPast360；#108–114 | 缺证：场景角色与完成参与者须B闭环，不删既有replay屏障 |
| A27 Cultist过去 | 个人 / 回写各自存档 | — / 主机裁决后广播 | CoopPastController:96/123/124；GameStatsManager:504 | 缺证：四网络席不是本地P2，不因缺P2授全员 |
| A28 Infinilich终态 | 个人 / 回写各自存档 | — / 主机裁决后广播 | InfinilichDeathController:230/264–266/281；#99/#12 | 缺证：角色/模式/10meta拆开，不统挡也不把演出重放当奖励权限 |
| A29 原生槽续局 | 个人 / 回写各自存档 | 支持本人原槽 / 主机裁决后广播 | SaveManager:28/213/313；#480 PR482 | 已定待实现：2/4，协议173候选，hostA/clientB合法；结构与持久化BLOCKED |
| A30 楼层继续/永久档 | 主机权威 / 仅会话内临时 | 支持楼层边界 / 主机裁决后广播 | SaveButton；GameManager:1561/1574；HostCheckpointState:275/284 | 既定：不任意房间回滚，不覆盖永久flags，不把生成只读覆盖当漏写 |

分类仍为既定9、沿原生6、已定待实现6、缺证8、NO_SAMPLE1。A22只补正常授权绑定，发现续局可能再次收费后不将该行升作已覆盖；完整角色取得/Past等仍在各行。

## #486当前融合（2026-11-13）

- 仅原六路径正常merge正式PR496，保原祖先与当前Scoreboard/Freeze/补正/结算/ghost/coin后继；产品仍是两处真正finalized后本人NUMBER_DEATHS+1、reason1/普通NONE/本人连接mask及记录身份限制，本会话once由ResetSettlement清。协议、Mod、版本及存储不改。
- 两旧期望独立8calls/4source核确认过期，仅改新版补正revision11/correction1/write1/deaths5/ACK3和真正非法reason4，原22Check不增删、不回退reason1..3/补正。runner按actualcodec/IsFinite及明确duration/bossUI边界维护SourceRoot/OutputRoot/显式引用与freshTEMP清理。actual r2 full464/63/18/compilerouter0/0diag100汇总warn、CLR22/0、Cecil10/0、badge42/0+wiring5/266；原r1只静态未跑，不造FAILED，旧389/22/10独立历史保。
- 源码12calls/6source及执行原文3Read/0source分立限定核完成，Git/input/apply/现场清理只main来源；C对受检W src/tests/tools空diff，应用后full/badge另0，CLR/Cecil只相同输入有限复用不冒C重跑。Cecil弱首finalized-store结构由源码true接线补足；wire255/compat266是源assert+actualPASS非raw直接读数，raw该读数仍unverifiable。
- 当前进度：已勾2/4（本轮+0），S1/S2保原静态/代码/构建，N1/N2、Pig/Clone/圣君坎/Past/飞船及真实存档未验。已按用户规则合关，不当持久化通过、不关父。本轮不做实机/Save/部署/发行/WINDOW；跨显式离会/进程永久去重不承诺。
- 当前生成源/exe/copiedCecil等现役入口具名自清、literal后重复日志退役，保必要输入/current/rollbackDLL/原文；旧local或清理拒绝不碰，原裁定/勾选/冻结失败与历史BLOCKED不洗绿。接受后具名退役stagedDeath及旧ReinforcementDLL，保currentDeath/rollbackCoin与Git最小证据，未强删trackedlocalW。

## #486原最小候选与历史证据（2026-11-06）

采用甲：个人 / 回写各自存档 / 普通最终失败由主机裁决、各实际接收端记本人1；乙只记主机留下客机永久账缺口，不采用。refs #7/#14；#413复活及#436/#438/#440显示/补正不重做。

- `EtgMultiplayerScoreboard.cs:101`增加本会话once状态；`:1037`冻结后与`:1187`接收后调用同一小函数；`:1196`只在reason1、NONE、本人连接位/冻结记录归属成立时原生NUMBER_DEATHS+1，`:1495`既有ResetSettlement清状态。产品15行，产品源无新文件/协议/存储格式、Save、全档复制或迁移；新增3测试与2文档路径。
- 两处实际最终化入口复用，不是单次helper。重复同版直接ACK、不再进入写入；Republish换settlementId但不清once。不把倒地数字乘入永久数，不遍历远端/离线槽代写。
- 正常same-run重连ResetCurrentClientForReconnect不调用ResetSettlement，仅静态证据；显式离会/原生保存退出也会Reset，不能据此承诺跨显式离会再入、跨进程严格一次。现主线拒已冻结不同revision的#438旧失败保留，候选不顺修；测试点名旧拒绝，而不是称补正已应用。
- `tests/test_settlement_death_stat.ps1`从实际源提取Freeze/Handle/Reset/Republish、once函数及统计codec；native session/世界/传输/检查点为替身。`SettlementDeathStatTests.cs`22个具名控制覆盖主客本人+1、非倒地数、重传/直接重复、主机补正、首收到新版、胜利、无结算、无连接位、别人的记录、新局reset、其它场景、既有非法记录/原因拒收。
- 独立执行r1实际22/0、compile/test exit0；`%TEMP%/etgm-486-p151-20261106-0020-tests-r1/result.json`。PlanOnly/full均exit0，389源/63PNG/18引用；full0错误/73既有警告，当前唯一审查DLL为`etgm-486-p151-20261106-0020-compile-r1/EtgMultiplayerMod.dll`。full前00:28重新核空闲，编译00:28:57开始。不重跑已结束480/C或旧失败。
- `SettlementDeathStatNativeIlTests.cs`只读Cecil实际10/0，csc/checker均exit0，无警告；只复制Cecil，不复制/执行游戏程序集。结果在`%TEMP%/etgm-486-p151-20261106-0031-il-r1`。首次命令Cecil路径错误exit6、未建输出，纠正路径后fresh门执行；未改写失败/重跑已结束checker。无输出的compile.log事后补空，不伪造编译文本。IL取首个finalized store，仅结构证据；独立源码审确认真正true之后两处调用，接受S2，票面2/4（本轮+1）。
- 正常本端退出静态链：Menu:249/295调用原LoadMainMenu；GameManager:1330/2883/2884先合并session并Save，ClearActiveGameData:2932结束session；:2649/2655正常EndSession(true)/Save，GameStatsManager:324合入本角色。独立核无mod拦截/提前丢弃，Guide/Convict writer屏障只在自己的Past replay MoveNext活跃，普通NONE结算不被拦。候选不新增Save；该链仅静态，不当真实磁盘落盘已验证。
- Pig/圣君坎在原生HandleDeath_CR救援，Clone/ExtraLife走其它链，飞船有Die override永久writer；不改/禁用它们，不以原生强杀制造通过。N1/N2均本会话不执行，**未验证，需实机并先备份存档**。

## 资格与绑定增量（只读）

- A12真实ProcessKill只有AIActor:2974调用，位于已奖励/新变形actor排除之后；ForceDeath及EraseWithRewards会到达，普通Erase是否到达依死亡剪辑/销毁路径，不能按名字断言全不计。Transmogrify原actor:2944仍HandleRewards，新actor:2929才IsTransmogrified，不能宽说“整个变形零计”。
- OnHandleRewards为可空delegate且在LootPinata之后，不是唯一资格入口。普通hunt可在客户端用自己的ActiveQuest.ContainsEnemy(guid)再原ForceIncrementKillCount；不需要退休actor，也不复制主机任务/完成flag。Complete在本人达到原数时写本地QuestFlag；领奖TriggerNextQuest另行，不直接提前授奖励/5币余额。
- A07 ENEMIES_KILLED在ProcessKill之后的3013，二者不同真实writer位置；继续核最小事件，不能让猎杀hook提前声称累计已写。现表现death/remove只有静音/Boss/streamed标记，没有奖励资格。需协议时先刷新开放候选revision，不占用已知174。
- UnityPy只读9个实际选角prefab与7具普通CharacterCostumeSwapper，原生条件/数量未改。FoyerCostumeController在已核八输入无实例，RequiredFlag不能代实际服装门；PS special存在但Start恒false，不是自动解锁承诺。原5/7meta写入只读未执行；网络表现位不授永久角色/皮肤。旧SelectNextLobbyCharacter只由休眠按钮调用，不能将其Eevee/Gunslinger排除说成现役限制。
- 独立源审发现Reconnect:539及HostContinuation:425再次运行Foyer.OnSelectedCharacter；原Foyer:577 BeginNewSession、:592 PlayerCharacterChanged最终到flag:226/230扣5/7。恢复之前CanBeSelected看余额，已保存角色低余额无法生成；主机/client-host成功后RestoreCheckpointNativeStats覆盖该临时session扣款，普通client journal无此覆盖。故不称所有路径永久双扣。原midgame continue:1660直接生成不收费；#494个人继续不收新费用，1/4仅裁定，无代码/PR。
- A24实际资源补核：NPC_LedgeGoblin_Jailed/Set Rescued Flag=28501，Dungeon三Mark状态分别28505/28515/28525，前厅Reward=28540；SetSaveFlag:32按本人GameStatsManager写。Helmet踢落:49/53/57触发后续个人任务。wiki的四次包含首次救出与三次踢盔后再救，Exit小游戏不混Enter。完整放置/领奖网络归属仍缺证，不从绑定五个flag宣布完成。

## 原交付与保留（2026-11-06）

#480两提交及draft PR482已同步，43/0与21/0、最终编译/2/4边界保留；C PR472/479与2/3、2/4边界不混本票。#486候选`8a6d5f71`已安全检查六路径并推主题`fix/486-final-death-stat`，[draft PR496](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/496)保持open/unmerged，远端主题tip/PR head一致；2/4，S2仅独立静态/替身/IL/编译，不推main、不合并/关票/Release。#492/#494各1/4仅裁定，无代码/测试/PR，整体A–D目标仍未完成。

00:35:41只读盘点本票四TEMP根：绝对路径、祖先/子项无重解析点，owner为本用户，无活跃消费者。轻量结果及唯一当前审查DLL保留，测试exe/投影源/IL依赖可再生。此前TEMP删除保护拒绝不换方法重试，local现役ApprovePlanSha256门仍BLOCKED，不用worktree remove绕过；只记清理范围/用途/阻断，不计字节/hash。主树他人游戏/进程/资源/正式插件不动。
