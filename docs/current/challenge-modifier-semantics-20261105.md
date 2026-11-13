# 挑战与修改器族：多人语义审计

更新：2026-11-06。审计原基线 `5c6e46be` / 协议151；下表原版事实与初审线索保留，不能将初审现状当成当前实现。#457已有房组/产物/锤/链电/受击，候选173；#458共享钟保原验收，候选174。本轮#488从#457真实候选764e6413堆叠，只改Circle/Gorgun单波采点规则，协议不变。主树他会话至 `c3649ce0`，不接管其路径。不实机、不部署、不合并PR、不推main；候选不是已接受产品。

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
| Dark Was The Night / Darkness | 单Pixelator、主镜头投影和P1/P2两锥；`decompiled/DarknessChallengeModifier.cs:25`、`:64` | #457已本房启退，各端原本地Primary/镜头/Pixelator实现个人视角；不以没有四席共用shader判缺陷，#459不覆盖该视觉 |
| Don't Blink / BooRoom | 两视线锥OR决定本房普通敌眩晕/去黑化或黑化；`decompiled/BooRoomChallengeModifier.cs:61`、`:67` | #457主机已有本房四席OR，视觉保持每端本地，二者分判；未将共享视口要求追加为新验收 |
| Explosive Pyre / ExplodingEnemies | 全本地玩家订同一死亡广播，合格尸体爆炸；`decompiled/ExplodingEnemiesChallengeModifier.cs:10`、`:24` | #6；广播次数线索未等于当前四端四次爆炸，见下文 |
| Final Attack / EnemyDeathBurst | 致死设置死亡弹幕；已有弹幕保证概率1；`decompiled/EnemyDeathBurstChallengeModifier.cs:76` | #6/#373；重复设置不等于重复发射，不新凑语义票 |
| Ghost of the Shell / Haunted | 合格死亡默认50%抽幽灵，并取BestActive房；`decompiled/HauntedChallengeModifier.cs:25`、`:35` | #457/#6；按人数重复抽签为后续线索，未实测当前数量 |
| Gorgun's Gaze / FloorShockwave | 波环逐人检查朝向/无敌后锁枪，采点取全员5–9格交集；`decompiled/FloorShockwaveChallengeModifier.cs:57`、`:95` | #488 A共享一波，全员Near安全/任一Far近域；原波20半径可能不覆盖远方成员，保原数值/频率，原生未验 |
| Gull's Revenge / SkyRocket | 每3秒抽Primary/Secondary，锁目标房落点；`decompiled/SkyRocketChallengeModifier.cs:36`、`decompiled/GameManager.cs:1149` | #6/#373；四席候选/房域后续判，不改每实例发射频率 |
| Gun Queue / GunQueue | 锁切枪；空弹夹/装填/计时对调用者换枪，共用本端timer；`decompiled/GunQueueChallengeModifier.cs:25`、`:75` | 每端通常仅本地一人，不能指控客机reload重置其他端timer；activation归 #457 |
| Hammer Time / HammerTime | Primary房生成锤；COOP控制器已有房内活人列表；`decompiled/HammerTimeChallengeModifier.cs:20`、`decompiled/ForgeHammerController.cs:229` | #430 已有锤世界状态候选；不误称控制器固定二人；房组归 #457 |
| High Stress / HighStress | 受害者事件调用个人5秒NextShotKills；`decompiled/HighStressChallengeModifier.cs:7`、`decompiled/PlayerController.cs:9065` | 个人伤害语义已有原版定义，未因四人另开票；activation归 #457 |
| Last Bullet Standing / BestForLast | 房内随机一敌无敌，其他清房敌尽灭后解除/换图标；`decompiled/BestForLastChallengeModifier.cs:39`、`:115` | 房内共同击杀次序，不是每人一个目标；#457/#6，未逐项验收 |
| Long Live The King / KingEnemy | 本房King死后解除其他敌无敌，解除时重取Primary房；`decompiled/KingEnemyChallengeModifier.cs:32`、`:91` | 原房销毁归属是 #457 具体消费者，未逐项验收 |
| Poison Pursuit / PoisonTrail | 按AllPlayers各分追踪点、非Ghost各留毒圈，Boss镜头停生；`decompiled/PoisonTrailChallengeModifier.cs:23`、`:49` | 个人归属已有列表，世界Goop归 #9；不新开重复规则 |
| Pot Shots / BreakableProjectile | Primary房破物挂回调，满3秒向最近有效玩家射弹；`decompiled/BreakableProjectileChallengeModifier.cs:14`、`:27` | 最近目标已有全员选择；#457/#6，未逐项验收 |
| Rat's Revenge / FlameTrap | BestActive房铺火陷阱，只为其留5格安全区，收尾停定时触发；`decompiled/FlameTrapChallengeModifier.cs:17`、`:46` | #457/#6；四席开场安全区后续判，未逐项验收 |
| Shockwave / CircleBurst | 预警后闭合电链环，原函数要求全员Near/Far交集；真实prefab8–9格（源码默认5不是实值）；`decompiled/CircleBurstChallengeModifier.cs:74`、`:159` | #72→#373保原预警链电验收；新#488 A仅改几何目标域，始终用全员Near/任一Far，不是fallback，不重写发射或复做同步 |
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
| 诅咒 | GetTotalCurse只加Primary/Secondary并写全局最大值；`decompiled/PlayerStats.cs:77`、`:82`、`:86` | Vitals.AverageCurse已有在场四席整数均值，Mimic/Jammed/LotJ复用；不能由原函数仅二人认定全未适配，其他原生全程未验 |

## 挑战族判定与交付

| Issue | 判定 | 子范围/候选 | 证据与台账 | 协议 |
|---|---|---|---|---|
| #457 | A 房内共享、主机裁决 | 房组/产物/锤/链电/PVP真实受击链；C2静态＋fake收口1/3，原生startup/几何/C3未验 | [实现与边界](issue457-challenge-room-semantics-20261105.md)；[PR461](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/461) | 173 / E1(kind5)、E3、E4 |
| #458 | A 主机共享世界加速 | 真实OnPreDodgeRoll、按房累计及单镜像源；更新#457父依赖，C1/C2原验收保留，原生未验 | [专题](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/458-adrenaline-clock-semantics/docs/current/issue458-adrenaline-semantics-20261105.md)；[PR462](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/462) | 候选174 / 0xE2 |
| #459 | B 保个人揭示、去自身慢速 | 仅MoveNext中两种clock调用operand，同签名网络no-op/离线原生；不跳UI | [专题](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/branch/fix/459-personal-challenge-reveal/docs/current/issue459-personal-challenge-reveal-20261105.md)；[开放PR463](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/463) | 不改151 |
| #488 | A 房内共享单波采点 | 全员Near安全/任一Far近域，原随机单抽与nullable不改；实际6行diff，119项旧5失败→新0、完整编译/独立静审，2/3仅STATIC | [本票](issue488-challenge-burst-placement-20261106.md)、[PR490](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/490) | 不改父173 |

累计判定分布：**A=3、B=1、C=0、D=0**。前轮#457/#458/#459的三项不重新计票；本轮新增仅#488一项A，矩阵仍32机制。没有新增原生适配完成；Darkness/Boo/诅咒线索按现有代码反驳，不将覆盖矩阵剩余项冒称新产品缺陷。不需要用户再选普通技术方向。

## 后续线索与同步移交

1. ExplodingEnemies / Haunted：`decompiled/HealthHaver.cs:737`→`decompiled/PlayerController.cs:3679` 对每个原生玩家广播同次伤害，有重复爆炸调用/独立抽签潜力；EnemyDeathBurst仅重复设置，不能同推四圈。当前远端无PlayerController，因此“假设四个原生角色”不等于当前四端数量；留后续判“一尸一次”与原本地双人次数，不新增去重guard或改概率。
2. 本轮先反驳旧线索：Boo四席OR与Gull四席/房目标、Zone每框贡献已在#457代码，诅咒均值已有现役实现，不能再据名称开未实现票。新#488只处理已同步原样仍会无解的采点域，不扩原生/共享视口条件。
3. Thermal Clips / PoisonTrail 的实际原生事件与世界Goop、Final Attack死亡弹幕只属同步/原生证据闭环，分别引用 #6/#9/#373。在既有票下留下范围建议，不另建同缺口适配票；NPC与四挑战Boss不改原票正文。

## 验证及边界

- #459定向静态checker已跑6项通过；PlanOnly输入资格与全产品私有编译通过：390源码、63PNG资源、18引用，编译exit0/0错误/73警告。调用的是未合入 **PR417 / #414** 工具候选 `c9be5d38`，`-SourceDirectory`明确指向 #459 工作树；没有运行main旧哈希/共享build入口。警告不据此修无关代码。
- #457/#458初轮确实没有产品实现，旧结果不改写；现在原PR中补实际代码，不再以文档代表实现。#457真实driver/连接移除/Wire离线104检查，独立Boss收尾5场景/41检查，私有全构建395源、0错误/73警告；#458已完成397源全编译及92项离线，包含真实identity边界提取与同句柄/换句柄重连红绿。26类原生消费者不是这些数字的验收分母。#459仍仅3/4非原生资格，C4未验。
- 第二名只读审者确认矩阵实际32行、22普通＋4Boss与Reader目录一致，无基类/Script混计、死亡数量与ZoneControl/BooRoom边界误判；仅对文档计数/映射与已有上下文负责，不给所有未深判机制背书。
- 八段复核写定的最后成员离战/重新进战新抽组已进入真实driver；Adrenaline未Clamp房乘积、单专属镜像Set入原栈已进入产品源。#457剩余动态生成物/PVP/附属特效未闭环，不因协议存在就勾完整逐类验收。
- 独立执行核验者另跑 #459 checker6/6和`git diff --check`均exit0；只读回核既有私有构建报告的工具/SourceDirectory、ran/exit/drained/EXITED及cleanup。未再编译、未执行原生；实现、命令执行检查、静态反驳职责分开。
- 未启动游戏/Steam/Unity/Wwise、未结束他人进程，未写 `local/`、共享build、正式插件、资源、存档或配置。**未用WINDOW**，没有采样间隔或N/T数据，不给旧窗口倒填口径。
- 收尾拟仅删本轮独占TEMP/三个自有worktree，不涉及历史清理拒绝、主树untracked、他人树或`.codegraph`。**本轮两个新TEMP结果目录的删除命令被策略拒绝，未执行，保留BLOCKED_BY_POLICY，不换方法重试。** 完整worktree checkout还带tracked `local/`/`assets/`；local只能走prune，现役入口仍要求已取消的SHA门，不能直接git worktree remove绕过，三个树均保留并记BLOCKED。不是承诺永久保留，不将清理失败当产品失败，也不因收尾阻断取消已核静态/编译资格。
- 残留用途：两个TEMP轻量result留作此次构建最小记录；`%TEMP%/etgm-challenge-audit-20261105-1f764669682e40118e350ecf90592383`为本轮Gitea payload/回读，不含凭据，与本轮策略拒绝同类收尾保留，未换方法续删；三个`etgm-457/458/459-audit`为本轮开放候选checkout。旧清理拒绝未重试，未运行新的local清理，也不统计回收量。
- 初轮文档PR的推送回读保存在Git历史；本轮产品交付须重新核topic/PR head和票面，不能借初轮“已同步”代证新源码已上传。#9/#373移交建议与#459原3/4保留，不改其正文或旧验收。

本轮实际受击链补原force/方向、直接概率与发射已选Fire295、BGH协同/CLEAR源、普通/midair/deathAny VFX和normal-death子路径，不做任意GameActorEffect序列化框架。实际资产反驳不适用PVP的回调、毒/冰/魅惑/奶酪/beam流血和synergy slow误判；额外HitIndex门会丢新victim晚到Claim，未添加。原15场景69项保留，最终完整源20场景115项、真实snapshot6场景17项与协议173全编译403源0错74警告通过。C2静态＋fake1/3（本轮+1），C1原生启动/终止及几何、C3未验；#458按实际新父依赖回归，不借这些结果报原生。原PR持续有源码，不再只交方案。
