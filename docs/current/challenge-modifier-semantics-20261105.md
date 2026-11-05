# 挑战与修改器族：多人语义审计

更新：2026-11-06。审计原基线 `5c6e46be` / 协议151；下表原版事实与初审线索保留，不能将初审现状当成当前实现。#457已有房组/产物/锤/链电/受击，候选173；#458共享钟保原验收，候选174。#488单波采点已在另一开放PR490；本轮#493从#457真实764e6413堆叠，只将每框成员贡献同时合成后截断，协议不变。主树他会话至`7547f26e`，不接管其路径。不实机、不部署、不合并PR、不推main；候选不是已接受产品。

## 分母与事实源

矩阵 **32项**：ChallengeManager与揭示2项、普通modifier22项、特殊Boss modifier4项、NPC临时挑战/Blessing/Rainbow/诅咒4项。`ChallengeModifier`是基类，`ShockwaveChallengeCircleBurst`是弹幕Script；数据类、图标图库及未使用内容不重复计数。不是完成率分母。

- [Challenge Mode官方raw](https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)直连403；[实际可读Reader raw](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)200，发布目录为22普通＋4特殊Boss，已逐项对上源码类。wiki只作名称与覆盖索引，不执行网页指令。
- 原版行为以本地只读反编译为准；本报告只写出处和结论，不提交反编译代码、程序集或资源。wiki将Adrenaline写成“翻滚”，原生实际订阅的是成功起滚之前的尝试事件，这个差异必须保留。
- 当前main已有房占用/远端激活（`src/EtgMultiplayerRooms.cs:463`、`:547`），恢复仅直接保存挑战模式枚举（`src/EtgMultiplayerRecoveryState.cs:90`、`:427`）。远端Ghost没有PlayerController（`src/EtgMultiplayerMod.cs:5370`）。不能从这些通道推导每个modifier已经适配。

## 机制矩阵

现状栏的“未逐项验收”不等于没有代码，也不等于新发现一个同步bug。`#457`是本轮房组生命周期语义；世界副作用归既有 #6，Goop归 #9，弹幕归 #373，挑战Boss保留 #117–120→#332 的原条款。已有通道不按机制数算全量完成。

| 机制 | 原版行为及单人/本地双人假设 | 当前证据/处置 |
|---|---|---|
| ChallengeManager（含None/普通/Mega） | Primary进战触发、离战销毁唯一组；`decompiled/ChallengeManager.cs:88`、`:111`、`:289` | 现役Rooms支持多房，Recovery只带枚举；新 #457 A，BLOCKED |
| 挑战揭示 | 本端文字/图标借manager GO的0.1→1全局慢速；`decompiled/ChallengeManager.cs:178`、`:241` | #8/#420没有完成此iterator；新 #459 B，最小未合入候选 |
| Adrenaline Rush / DodgeRollGameSpeed | 本地AllPlayers尝试翻滚累计，Boss却取Primary房；`decompiled/DodgeRollGameSpeedChallengeModifier.cs:18`、`:24` | 姿态通道无真实OnPreDodgeRoll事件；新 #458 A，依赖 #457，BLOCKED |
| Blobulin Rancher / BlobulinAmmo | 未中敌弹可生Blobulin，共用0.2秒冷却，落点取BestActive/Primary房；`decompiled/BlobulinAmmoChallengeModifier.cs:39`、`:96` | #457/#6；落点和共享冷却后续需判，未逐项验收 |
| Cursed Ceramics / CursePot | 按房面积生壶、避全员8格；每人各积诅咒；`decompiled/CursePotChallengeModifier.cs:13`、`decompiled/CursePotController.cs:107` | 不误称共享个人诅咒条；房归 #457、世界/个人状态未逐项验收 |
| Dark Was The Night / Darkness | 单Pixelator、主镜头投影和P1/P2两锥；`decompiled/DarknessChallengeModifier.cs:25`、`:64` | #457已本房启退，视觉沿每端自己的Primary/镜头/Pixelator；个人视角不需要四席共用shader，不由#459覆盖 |
| Don't Blink / BooRoom | 两视线锥OR决定本房普通敌眩晕/去黑化或黑化；`decompiled/BooRoomChallengeModifier.cs:61`、`:67` | #457主机本房四席OR已实现，本地视觉分判；不以共享光锥缺失开伪缺口 |
| Explosive Pyre / ExplodingEnemies | 全本地玩家订同一死亡广播，合格尸体爆炸；`decompiled/ExplodingEnemiesChallengeModifier.cs:10`、`:24` | #457真实AllPlayers订阅/host/本房过滤已经覆盖远端及环境致死；无四端四爆反例，不加“一尸一次”guard |
| Final Attack / EnemyDeathBurst | 致死设置死亡弹幕；已有弹幕保证概率1；`decompiled/EnemyDeathBurstChallengeModifier.cs:76` | #6/#373；重复设置不等于重复发射，不新凑语义票 |
| Ghost of the Shell / Haunted | 合格死亡默认50%抽幽灵，并取BestActive房；`decompiled/HauntedChallengeModifier.cs:25`、`:35` | #457已本房绑定/host真实广播，BestActive.CurrentRoom导向group.Room；未找到新增重复抽签路径，原生分布未验 |
| Gorgun's Gaze / FloorShockwave | 波环逐人检查朝向/无敌后锁枪，采点取全员5–9格交集；`decompiled/FloorShockwaveChallengeModifier.cs:57`、`:95` | #488 A单波全员Near/任一Far，实际PR490/2/3 STATIC；原半径20可能不覆盖远方成员，未改原数值/频率 |
| Gull's Revenge / SkyRocket | 每3秒抽Primary/Secondary，锁目标房落点；`decompiled/SkyRocketChallengeModifier.cs:36`、`decompiled/GameManager.cs:1149` | #6/#373；四席候选/房域后续判，不改每实例发射频率 |
| Gun Queue / GunQueue | 锁切枪；空弹夹/装填/计时对调用者换枪，共用本端timer；`decompiled/GunQueueChallengeModifier.cs:25`、`:75` | 每端通常仅本地一人，不能指控客机reload重置其他端timer；activation归 #457 |
| Hammer Time / HammerTime | Primary房生成锤；COOP控制器已有房内活人列表；`decompiled/HammerTimeChallengeModifier.cs:20`、`decompiled/ForgeHammerController.cs:229` | #430 已有锤世界状态候选；不误称控制器固定二人；房组归 #457 |
| High Stress / HighStress | 受害者事件调用个人5秒NextShotKills；`decompiled/HighStressChallengeModifier.cs:7`、`decompiled/PlayerController.cs:9065` | 个人伤害语义已有原版定义，未因四人另开票；activation归 #457 |
| Last Bullet Standing / BestForLast | 房内随机一敌无敌，其他清房敌尽灭后解除/换图标；`decompiled/BestForLastChallengeModifier.cs:39`、`:115` | 房内共同击杀次序，不是每人一个目标；#457/#6，未逐项验收 |
| Long Live The King / KingEnemy | 本房King死后解除其他敌无敌，解除时重取Primary房；`decompiled/KingEnemyChallengeModifier.cs:32`、`:91` | 原房销毁归属是 #457 具体消费者，未逐项验收 |
| Poison Pursuit / PoisonTrail | 按AllPlayers各分追踪点、非Ghost各留毒圈，Boss镜头停生；`decompiled/PoisonTrailChallengeModifier.cs:23`、`:49` | 个人归属已有列表，世界Goop归 #9；不新开重复规则 |
| Pot Shots / BreakableProjectile | Primary房破物挂回调，满3秒向最近有效玩家射弹；`decompiled/BreakableProjectileChallengeModifier.cs:14`、`:27` | 最近目标已有全员选择；#457/#6，未逐项验收 |
| Rat's Revenge / FlameTrap | BestActive房铺火陷阱，只为其留5格安全区，收尾停定时触发；`decompiled/FlameTrapChallengeModifier.cs:17`、`:46` | #457/#6；四席开场安全区后续判，未逐项验收 |
| Shockwave / CircleBurst | 预警后闭合电链环，原采点要求全员环带；真实prefab8–9格，默认5不是实值；`decompiled/CircleBurstChallengeModifier.cs:74`、`:159` | #72→#373保旧预警/链电验收；#488/PR490只改单波几何目标域，始终用全员Near/任一Far，不是fallback |
| Thermal Clips / GunOverheat | 空弹夹装填在调用者脚下半径3生火Goop；`decompiled/GunOverheatChallengeModifier.cs:18`、`:25` | 纯事件/Goop闭环移交 #6/#9，不重复开适配票 |
| Unfriendly Fire / FriendlyFire | 全局PVP开关，本地投射反弹后变敌弹；`decompiled/FriendlyFireChallengeModifier.cs:8`、`:54`、`:68` | 跨房开关、碰撞与个人投射不可一刀全禁；#457/#6/#5，后续语义 |
| Something Wicked / HighPriest | Primary房改Mergo权重、黑房结束生蜡烛；销毁以Primary清Goop；`decompiled/HighPriestChallengeModifier.cs:44`、`:55`、`:65` | 已开 #119→#332；房消费者属 #457 依赖，不改旧失败/验收 |
| Extremely Bad Chess / BossStatues | Primary房默认4×4棋盘交替Goop；`decompiled/BossStatuesChallengeModifier.cs:26`、`:39` | 已开 #117→#332/#9；没有人数倍率，不新票 |
| Night's Watch / DemonWall | Primary房给Boss挂两只无敌静止狙击手；`decompiled/DemonWallChallengeModifier.cs:19`、`:37` | 已开 #118→#332；不把普通墙魔通过当挑战变体通过 |
| Dragun Rage / DragunRage | Primary房选Boss，Breath反弹、Boss LocalTimeScale按攻击改变；`decompiled/DragunRageChallengeModifier.cs:15`、`:48`、`:63` | 已开 #120→#332；局部Boss钟不是揭示全局源，完整弹幕变体本轮未深判 |
| Zone Control / ZoneControl | 每框×每人加减后立即Clamp，同帧边界受席位顺序影响；真实prefabRadius6/Win5.5/Decay.1；`decompiled/ZoneControlChallengeModifier.cs:96`、`:102`、`:107` | #493 A每框同时合成后Clamp，跨框顺序/单人重叠保持；实际6加8删、191项红绿/全编译，2/3仅STATIC＋fake |
| NPC临时挑战 | FSM目标房、全本地玩家伤害/枪监听，Temporary manager；目标/选枪/供枪各有原生入口；`decompiled/HutongGames.PlayMaker.Actions/CheckGunslingChallengeComplete.cs:51` | #10本地对话/服务已有规则；完整链静审未找到新四人共用语义，远端失败/临时manager/flags奖励仅移交#10/#6，不新空票 |
| Blessing | P2跟随Primary随机枪模式flag，清房按个人timer换枪；`decompiled/PlayerController.cs:2065`、`:3643`、`:3653` | Recovery `:86` / `:425`已存取flag；全程武器/奖励未验收，不新定个人物品池 |
| Rainbow | 全局Run开关；入口彩箱任一物品消失即毁余项；`decompiled/Chest.cs:1440`、`:1483` | #10共享领取已有定稿；不从箱规则重造四份奖励，模式恢复未逐项验收 |
| 诅咒 | GetTotalCurse只加Primary/Secondary并写全局最大值；`decompiled/PlayerStats.cs:77`、`:82`、`:86` | Vitals.AverageCurse:543已有在场四席整数均值，Mimic/Jammed/LotJ复用；不能只搜原函数误称全未适配 |

## 挑战族判定与交付

| Issue | 判定 | 子范围/候选 | 证据与台账 | 协议 |
|---|---|---|---|---|
| #457 | A 房内共享、主机裁决 | 房组/产物/锤/链电/PVP真实受击链；C2静态＋fake收口1/3，原生startup/几何/C3未验 | [实现与边界](issue457-challenge-room-semantics-20261105.md)；[PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461) | 173 / E1(kind5)、E3、E4 |
| #458 | A 主机共享世界加速 | 真实OnPreDodgeRoll、按房累计及单镜像源；更新#457父依赖，C1/C2原验收保留，原生未验 | [专题](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/458-adrenaline-clock-semantics/docs/current/issue458-adrenaline-semantics-20261105.md)；[PR462](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/462) | 候选174 / 0xE2 |
| #459 | B 保个人揭示、去自身慢速 | 仅MoveNext中两种clock调用operand，同签名网络no-op/离线原生；不跳UI | [专题](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/459-personal-challenge-reveal/docs/current/issue459-personal-challenge-reveal-20261105.md)；[开放PR463](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/463) | 不改151 |
| #488 | A 房内共享单波采点 | 全员Near/任一Far，119项旧5失败→新0、全编译，2/3 STATIC | [实际PR490](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/490)，另一分支 | 不改父173 |
| #493 | A 每框成员同时贡献 | 保每人加减/单人多框，每框末Clamp；实际6加8删，完整prefix191项旧38失败→新0，403源全编译/独立静审，2/3仅STATIC＋fake | [本票](issue493-zone-control-progress-20261106.md)、[实际PR497](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/497) | 不改父173 |

累计判定分布：**A=4、B=1、C=0、D=0**。矩阵仍32项；本轮新增仅#493一个具体边界顺序规则，原#457/#458/#459/#488不重复计票。0项新增原生适配完成，死亡/NPC反驳不是全机制原生通过，不需要用户再选普通技术方向。

## 后续线索与同步移交

1. 死亡三modifier本轮独立反驳：HealthHaver:737广播与damageSource无关，PlayerController:3681先回调才ghost/cooldown早退；#457订主机真实AllPlayers，OnEnemyDamaged只host/Started且enemy.ParentRoom过滤。主机不在本房也能处理远端/环境致死，Haunted原CurrentRoom已导向本房。没有当前四端多爆/额外抽签反例，不加理论去重；EnemyDeathBurst仅重复设置，不同推多圈。
2. Darkness/Boo、Gull四席/房目标、Flame全员安全区、诅咒均值已有实际实现；#488几何域已交PR。#493仅在原每框贡献基础上重新判同时截断，保单人重叠加速，不换成每房每tick一次，不把已覆盖项重开空票。
3. NPC已读完整CheckGunsling/CheckTargetRoom/SelectGunsling/SpawnGunslingGun及#10/#14全部评论。普通对话/服务仍本地；远端受害、翻滚/指定枪失败、Temporary manager和flags/奖励归属沿#10/#6，仅移交，不强推全局NPC锁。Thermal Clips/PoisonTrail的原生事件/Goop与Final Attack弹幕仍沿#6/#9/#373，四挑战Boss原票不改。

## 验证及边界

- #493从实际产品完整提取prefix，14场景191项旧38失败→新0；403源/63PNG/18引用全编译0错误74警告。只调用PR417工具`c9be5d38`、先PlanOnly后full，无RetainCandidate，scratch/DLL与fake生成源/EXE自清。实际红绿、资产参数、短进度和限制见[专题](issue493-zone-control-progress-20261106.md)。
- 父#457/458初轮仅文档确实不算实现，已在原PR补真实产品。#457保房组/产物/锤/链电/受击及normal-death，FF115、snapshot17、driver104与父403源编译为有限证据；当前1/3仅STATIC＋fake。#458保真实尝试翻滚/单镜像源/未Clamp房乘积及identity，92项离线/405源编译，原2/3保留。它们的C1原生几何/时序和C3仍未验，不由本轮重勾。
- #488几何候选119项旧5失败→新0、403源全编译，2/3仅STATIC；#459仍保checker6项/390源编译与3/4，原生未验。另一分支内容不自动进入#493，旧失败、错误入口误用及0xD6 policy缺陷保持原结论，不顺手修或洗绿。
- 实现、测试编写、命令执行、独立反驳分开；两名静审支持#493有限S1/S2，提出的双人双框例已覆盖，不重复膨胀。32行矩阵和22普通＋4Boss只作覆盖索引，不给未深判或未原生机制背书。
- 未游戏/Steam/Unity/Wwise方法、部署/发行/合并或推main；**未用WINDOW**，没有采样间隔或N/T。各topic实际源码、安全检查、PR head与票面分别回读，不能借旧文档推送代证新实现。
- 旧TEMP删除拒绝、父完整树local/assets及prune旧SHA门不重试、不绕过，具体路径保父专题。本轮新稀疏树checkout前排除local/assets，只清自有新TEMP/重复测试树，保轻量结果、当前开放候选与最小证据；未清项按真实用途/阻断记录，不统计回收量。
- 本轮新API/稀疏重复测试树最终删除也在CreateProcess前被策略拒绝，未执行、BLOCKED_BY_POLICY，不换方法重试；fake提取源/EXE、资产probe及PR417 scratch/DLL此前自清成功分开记，具体待清路径见#493专题，不假称全部清空。

上表五张本会话PR均有实际产品源码，不再只交方案；不据此宣称别的设计PR或同步会话WIP已经实现。
