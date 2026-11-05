# 挑战与修改器族：多人语义审计

日期：2026-11-05。源码基线 `5c6e46be`，协议151；本轮不实机、不部署、不合并、不推main。主树后来由另一会话推进到 `c7a7f26b`，只涉及 #93 夹具及其证据，本轮未改动那些路径。候选是独立 `fix/457-*`、`fix/458-*`、`fix/459-*` 分支，不是已接受产品。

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
| Dark Was The Night / Darkness | 单Pixelator、主镜头投影和P1/P2两锥；`decompiled/DarknessChallengeModifier.cs:25`、`:64` | #13/#14；独立镜头与四席照明属后续语义，不由 #459 覆盖 |
| Don't Blink / BooRoom | 两视线锥OR决定本房普通敌眩晕/去黑化或黑化；`decompiled/BooRoomChallengeModifier.cs:61`、`:67` | 视觉与权威敌状态必须分判；#457/#6，四人视线并集留后续 |
| Explosive Pyre / ExplodingEnemies | 全本地玩家订同一死亡广播，合格尸体爆炸；`decompiled/ExplodingEnemiesChallengeModifier.cs:10`、`:24` | #6；广播次数线索未等于当前四端四次爆炸，见下文 |
| Final Attack / EnemyDeathBurst | 致死设置死亡弹幕；已有弹幕保证概率1；`decompiled/EnemyDeathBurstChallengeModifier.cs:76` | #6/#373；重复设置不等于重复发射，不新凑语义票 |
| Ghost of the Shell / Haunted | 合格死亡默认50%抽幽灵，并取BestActive房；`decompiled/HauntedChallengeModifier.cs:25`、`:35` | #457/#6；按人数重复抽签为后续线索，未实测当前数量 |
| Gorgun's Gaze / FloorShockwave | 波环逐人检查朝向/无敌后锁枪，采点取全员5–9格交集；`decompiled/FloorShockwaveChallengeModifier.cs:57`、`:95` | #6/#373；消费者不限两人，分散后的采点域后续判 |
| Gull's Revenge / SkyRocket | 每3秒抽Primary/Secondary，锁目标房落点；`decompiled/SkyRocketChallengeModifier.cs:36`、`decompiled/GameManager.cs:1149` | #6/#373；四席候选/房域后续判，不改每实例发射频率 |
| Gun Queue / GunQueue | 锁切枪；空弹夹/装填/计时对调用者换枪，共用本端timer；`decompiled/GunQueueChallengeModifier.cs:25`、`:75` | 每端通常仅本地一人，不能指控客机reload重置其他端timer；activation归 #457 |
| Hammer Time / HammerTime | Primary房生成锤；COOP控制器已有房内活人列表；`decompiled/HammerTimeChallengeModifier.cs:20`、`decompiled/ForgeHammerController.cs:229` | #430 已有锤世界状态候选；不误称控制器固定二人；房组归 #457 |
| High Stress / HighStress | 受害者事件调用个人5秒NextShotKills；`decompiled/HighStressChallengeModifier.cs:7`、`decompiled/PlayerController.cs:9065` | 个人伤害语义已有原版定义，未因四人另开票；activation归 #457 |
| Last Bullet Standing / BestForLast | 房内随机一敌无敌，其他清房敌尽灭后解除/换图标；`decompiled/BestForLastChallengeModifier.cs:39`、`:115` | 房内共同击杀次序，不是每人一个目标；#457/#6，未逐项验收 |
| Long Live The King / KingEnemy | 本房King死后解除其他敌无敌，解除时重取Primary房；`decompiled/KingEnemyChallengeModifier.cs:32`、`:91` | 原房销毁归属是 #457 具体消费者，未逐项验收 |
| Poison Pursuit / PoisonTrail | 按AllPlayers各分追踪点、非Ghost各留毒圈，Boss镜头停生；`decompiled/PoisonTrailChallengeModifier.cs:23`、`:49` | 个人归属已有列表，世界Goop归 #9；不新开重复规则 |
| Pot Shots / BreakableProjectile | Primary房破物挂回调，满3秒向最近有效玩家射弹；`decompiled/BreakableProjectileChallengeModifier.cs:14`、`:27` | 最近目标已有全员选择；#457/#6，未逐项验收 |
| Rat's Revenge / FlameTrap | BestActive房铺火陷阱，只为其留5格安全区，收尾停定时触发；`decompiled/FlameTrapChallengeModifier.cs:17`、`:46` | #457/#6；四席开场安全区后续判，未逐项验收 |
| Shockwave / CircleBurst | 预警后闭合电链环，采点距每个本地玩家5–9格；`decompiled/CircleBurstChallengeModifier.cs:74`、`:159` | 已有 #72（关闭）及 #373；分散导致交集为空是后续语义线索，不改旧票 |
| Thermal Clips / GunOverheat | 空弹夹装填在调用者脚下半径3生火Goop；`decompiled/GunOverheatChallengeModifier.cs:18`、`:25` | 纯事件/Goop闭环移交 #6/#9，不重复开适配票 |
| Unfriendly Fire / FriendlyFire | 全局PVP开关，本地投射反弹后变敌弹；`decompiled/FriendlyFireChallengeModifier.cs:8`、`:54`、`:68` | 跨房开关、碰撞与个人投射不可一刀全禁；#457/#6/#5，后续语义 |
| Something Wicked / HighPriest | Primary房改Mergo权重、黑房结束生蜡烛；销毁以Primary清Goop；`decompiled/HighPriestChallengeModifier.cs:44`、`:55`、`:65` | 已开 #119→#332；房消费者属 #457 依赖，不改旧失败/验收 |
| Extremely Bad Chess / BossStatues | Primary房默认4×4棋盘交替Goop；`decompiled/BossStatuesChallengeModifier.cs:26`、`:39` | 已开 #117→#332/#9；没有人数倍率，不新票 |
| Night's Watch / DemonWall | Primary房给Boss挂两只无敌静止狙击手；`decompiled/DemonWallChallengeModifier.cs:19`、`:37` | 已开 #118→#332；不把普通墙魔通过当挑战变体通过 |
| Dragun Rage / DragunRage | Primary房选Boss，Breath反弹、Boss LocalTimeScale按攻击改变；`decompiled/DragunRageChallengeModifier.cs:15`、`:48`、`:63` | 已开 #120→#332；局部Boss钟不是揭示全局源，完整弹幕变体本轮未深判 |
| Zone Control / ZoneControl | 每框×每人推进同一个progress，inside加dt/outside减dt×Decay；`decompiled/ZoneControlChallengeModifier.cs:84`、`:96`、`:119` | #457/#14；不得换成“每房每tick只加一次”，会删单人重叠框贡献；后续语义 |
| NPC临时挑战 | FSM指定目标房、全本地玩家伤害/枪监听，设Temporary manager；`decompiled/HutongGames.PlayMaker.Actions/CheckGunslingChallengeComplete.cs:51`、`:62`、`:76` | #10/#14已有NPC范围；本轮只覆盖入口，永久flag/奖励不改，#457须保资格 |
| Blessing | P2跟随Primary随机枪模式flag，清房按个人timer换枪；`decompiled/PlayerController.cs:2065`、`:3643`、`:3653` | Recovery `:86` / `:425`已存取flag；全程武器/奖励未验收，不新定个人物品池 |
| Rainbow | 全局Run开关；入口彩箱任一物品消失即毁余项；`decompiled/Chest.cs:1440`、`:1483` | #10共享领取已有定稿；不从箱规则重造四份奖励，模式恢复未逐项验收 |
| 诅咒 | GetTotalCurse只加Primary/Secondary并写全局最大值；`decompiled/PlayerStats.cs:77`、`:82`、`:86` | #14范围；四席总诅咒人数域留后续，不能把黑化通道当合计已适配 |

## 本轮三项判定与交付

| Issue | 判定 | 子范围/候选 | 证据与台账 | 协议 |
|---|---|---|---|---|
| #457 | A 房内共享、主机裁决 | BLOCKED，文档WIP；需房组状态及逐类消费者归属，不写通用Primary替换 | [八段](issue457-challenge-room-semantics-20261105.md)；[草稿PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461) | 不改151，不预占opcode |
| #458 | A 主机共享世界加速 | BLOCKED，文档WIP；依赖 #457 及真实OnPreDodgeRoll事件/结束状态 | [专题](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/458-adrenaline-clock-semantics/docs/current/issue458-adrenaline-semantics-20261105.md)；[草稿PR462](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/462) | 不改151；实际实现须升版 |
| #459 | B 保个人揭示、去自身慢速 | 仅MoveNext中两种clock调用operand，同签名网络no-op/离线原生；不跳UI | [专题](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/459-personal-challenge-reveal/docs/current/issue459-personal-challenge-reveal-20261105.md)；[开放PR463](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/463) | 不改151 |

判定分布：**A=2、B=1、C=0、D=0**。不需要用户再选技术方向。32项中本轮深判3项、新票3张；0项新增原生适配完成。其余条目是有证据的覆盖/移交，不是29个新产品缺陷。

## 后续线索与同步移交

1. ExplodingEnemies / Haunted：`decompiled/HealthHaver.cs:737`→`decompiled/PlayerController.cs:3679` 对每个原生玩家广播同次伤害，有重复爆炸调用/独立抽签潜力；EnemyDeathBurst仅重复设置，不能同推四圈。当前远端无PlayerController，因此“假设四个原生角色”不等于当前四端数量；留后续判“一尸一次”与原本地双人次数，不新增去重guard或改概率。
2. Don't Blink四人视线并集、Gull’s Revenge四席/房目标域、ZoneControl每框贡献、诅咒合计是真正新规则线索；本轮不扩第二组3–6项，不假称被揭示B解决。
3. Thermal Clips / PoisonTrail 的实际原生事件与世界Goop、Final Attack死亡弹幕只属同步/原生证据闭环，分别引用 #6/#9/#373。在既有票下留下范围建议，不另建同缺口适配票；NPC与四挑战Boss不改原票正文。

## 验证及边界

- #459定向静态checker已跑6项通过；PlanOnly输入资格与全产品私有编译通过：390源码、63PNG资源、18引用，编译exit0/0错误/73警告。调用的是未合入 **PR417 / #414** 工具候选 `c9be5d38`，`-SourceDirectory`明确指向 #459 工作树；没有运行main旧哈希/共享build入口。警告不据此修无关代码。
- #457/#458无产品改动，所以没有对其声称编译/启动/事件/协议通过。独立只读反驳确认逐类房消费者依赖、Adrenaline原生尝试事件与最终1.5 Clamp、揭示源不混用。#459候选独立源码/真实IL复核确认MoveNext有2处Register＋2处Clear、Dispose无钟调用；同签名operand透传、网络两调用no-op/离线实参、无状态与全局钩子。测试多行flag漏检已修、重跑6项并独立回读确认。#459仅勾3/4非原生资格，C4未验；静态不代原生。
- 第二名只读审者确认矩阵实际32行、22普通＋4Boss与Reader目录一致，无基类/Script混计、死亡数量与ZoneControl/BooRoom边界误判；仅对文档计数/映射与已有上下文负责，不给所有未深判机制背书。
- 八段复核指出房组结束和客机钟层级含糊，已明确：本房最后合格成员离战结束（Primary亦同），全员撤离后重新进战新抽组、不强清房；Adrenaline只同步未Clamp的房因子乘积，以单专属权威镜像Set进原栈，不送最终全钟、不重复乘、不提前Clamp。协议/逐类实现仍BLOCKED，不因写定规则勾产品。
- 独立执行核验者另跑 #459 checker6/6和`git diff --check`均exit0；只读回核既有私有构建报告的工具/SourceDirectory、ran/exit/drained/EXITED及cleanup。未再编译、未执行原生；实现、命令执行检查、静态反驳职责分开。
- 未启动游戏/Steam/Unity/Wwise、未结束他人进程，未写 `local/`、共享build、正式插件、资源、存档或配置。**未用WINDOW**，没有采样间隔或N/T数据，不给旧窗口倒填口径。
- 收尾拟仅删本轮独占TEMP/三个自有worktree，不涉及历史清理拒绝、主树untracked、他人树或`.codegraph`。**本轮两个新TEMP结果目录的删除命令被策略拒绝，未执行，保留BLOCKED_BY_POLICY，不换方法重试。** 完整worktree checkout还带tracked `local/`/`assets/`；local只能走prune，现役入口仍要求已取消的SHA门，不能直接git worktree remove绕过，三个树均保留并记BLOCKED。不是承诺永久保留，不将清理失败当产品失败，也不因收尾阻断取消已核静态/编译资格。
- 残留用途：两个TEMP轻量result留作此次构建最小记录；`%TEMP%/etgm-challenge-audit-20261105-1f764669682e40118e350ecf90592383`为本轮Gitea payload/回读，不含凭据，与本轮策略拒绝同类收尾保留，未换方法续删；三个`etgm-457/458/459-audit`为本轮开放候选checkout。旧清理拒绝未重试，未运行新的local清理，也不统计回收量。
- 交付回读：PR461/462均draft=true、PR463非草稿，全部open/unmerged；三topic正常push且各自远端tip与本票HEAD一致，每待推commit均安全检查。主树HEAD由其他会话推进，仅观察fetch并核与origin/main一致，不切主树分支、不把其在办差异纳入本轮。**无UNSYNCED；没有合并main或关闭票。** 已回读三Issue正文、实际checkbox与全部评论：#457/#458 0/3（+0）、#459 3/4（+3），各结论评论≤300字；#9/#373同步范围建议已贴并回读，未改其正文/旧验收。

最值得下一轮真实联机验证的是 **#459**：独立房战斗中另端揭示UI不写自身时钟、同时保离线选项与无关慢镜源。#457/#458先补房实例与事件设计/逐类实现，不能直接拿半成品跑通过。
