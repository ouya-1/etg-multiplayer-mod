# 原生终局生产者与多人结果接入独立审计

2026-11-21；基线 ecca64756d3418e2242fcdb7df528c2525ec7d9b。仓库：C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod。

本文件为按用户最新指定路径重新交付的审计报告，替代先前仓库 TEMP 路径的交付指向。下文已修正此前 CoopPast 结论：不能仅从原版 Outro 被替换推断应向所有角色或所有参与者授予 Cultist 旗标。

## 范围和核验口径

- 核实 cwd/Git 根、祖先规则；游戏目录及上级祖先 AGENTS 不存在，遵循用户提供的规则。使用 PowerShell 7.6.5、login:false；CodeGraph query/explore/node 优先，索引过时项用当前源码核实。未重建索引。
- 初始及接续核实 HEAD 与本地 origin/main 为上述基线，src/decompiled 无未提交差异。本轮固定基线审计，没有 fetch、Gitea 写入、建票、PR、提交或推送。
- 审计原生生产者、终局分支、挂钩、结果事件发布入口。结算表内部和结果页消费由主代理/另一代理负责；普通隐藏层入口另有代理。
- 仅源码审阅；未运行游戏、编译、测试。未编辑产品、测试、codegraph 或他人工作。本报告是允许的审计产物。
- “确定”仅指源码证据；“缺证”不升级为通过。没有 WINDOW 或双端实测。

## 排期结论

1. **高置信：Guide/Convict 客机独立结尾可以先于主机进入本地胜利入口。** 建议列下一修复，必须保留剧情，不能只屏蔽客机开书。
2. **高置信：BossRush 两种龙、Guide/Convict 的原生结尾通常不发布 PastScene Outcome。** 主机通用结算入口仍存在，不能把该缺口说成主机完全不结算或所有客机结果必然消失。统一 Outcome 应注册在真实原生胜利入口。
3. **CoopPast 个人通关归属待核，不列确定产品缺陷。** 原版 Outro 写入 Cultist.KILLED_PAST，而多人 Outro 被替换，这是源码事实；是否应补、补给谁，必须结合既有个人进度裁定及 ProgressDirect 调用。撤回此前“直接补主机 Cultist 写入并广播”的建议，不向所有角色授旗。

## 公共挂钩

| 标记 | 入口与发布 | 意义 |
|---|---|---|
| L | src/EtgMultiplayerLifecycle.cs:175 注册 OpenAmmonomicon(bool,bool)，:335 的 CoopVictoryPagePrefix 在 session + true/true 下调用 RequestVictorySettlement；:525 主机进入 BeginSettlement | 所有显式原生胜利开书均有主机结算入口 |
| P | src/EtgMultiplayerPastScene.cs:201 注册同一方法；:580 只有 pastSceneActive 时在 :589 发布 Outcome；:606 编码广播 | 视觉导演 active 同时限制终局信号覆盖 |
| D | src/EtgMultiplayerPastScene.cs:135 死亡名单，:207 主机死亡启用，:329 controller 登记，:669 发现器 | 不包含 Guide/Convict 和两种 Dragun 的正常启用链 |
| G | src/EtgMultiplayerMod.cs:1653 至 :1699 的进度 transpiler；src/EtgMultiplayerBossFlagProgress.cs:68/:94/:120/:147 | 进度，不是结果事件；不能据旗标写入时间推断提前结算 |
| R | src/EtgMultiplayerGunslingerRelay.cs:14 替换 Infinilich QuickRestart；:37 入队、:50 等进度确认后协调重启 | Paradox 接力，不是胜利 |
| C | src/EtgMultiplayerCoopPastDuel.cs:85 替换原版导演；:396 最终 Complete；:879 请求 reason=3 | 多人决斗自有终局 |
| X | src/EtgMultiplayerLifecycle.cs:155/:160 挂普通玩家/飞船 Die，:165 挂 DoGameOver | 多人倒地/全灭接管 |

TimeTubeCredits 不是通用终局信号。Ark 继续去 Past/Hell 也调用它；现有 PastSceneCreditsPrefix（src/EtgMultiplayerPastScene.cs:572）仅抑制已接管客机的本地 credits，不发布胜利。

## 逐分支矩阵

| 分支 | 原生触发链/最终出口 | 当前挂钩与结论 |
|---|---|---|
| 普通 DraGun，非 BOSSRUSH | decompiled/DraGunDeathController.cs:42 → :78 → :126 桥；:163 才判 BOSSRUSH | G；不是终局，不直接发胜利 |
| Advanced DraGun，非 BOSSRUSH | decompiled/AdvancedDraGunDeathController.cs:33 → :150 桥；:187 才判 BOSSRUSH | G；不是终局 |
| DraGun BOSSRUSH | decompiled/DraGunDeathController.cs:163 → :175 true/true | L+G；通常无 P，见 F1 |
| Advanced DraGun BOSSRUSH | decompiled/AdvancedDraGunDeathController.cs:187 → :199 true/true | L+G；通常无 P；代码分支确定，自然取得高级龙条件未实机 |
| Ark 无 Past 条件 | decompiled/ArkController.cs:412 TimeTube → :482 → :484 true/true | host ArkInteractPrefix（src/EtgMultiplayerFloors.cs:396/:408）登记 D，L+P |
| Ark 满足条件但 switch 无角色分派 | decompiled/ArkController.cs:436/:440 → :473/:475 true/true | L+P；具体资产可达性缺证 |
| Ark 射 Hell trigger | decompiled/ArkController.cs:418 → :421 LoadCustomLevel | 继续流程，不结算 |
| Ark 射 Cultist | decompiled/ArkController.cs:423 → :427 fs_coop | 继续到多人 C，不在 Ark 结算 |
| Ark Gunslinger Past | decompiled/ArkController.cs:429 → :434 tt_bullethell | 继续到双 Lich；src/EtgMultiplayerFloors.cs:565 保存 pastMode |
| Ark 六种常规 Past | decompiled/ArkController.cs:440 至 :470 六条 LoadCustomLevel | 继续，各自控制器才产最终结果 |
| Pilot 击杀 | decompiled/BossFinalRogueDeathController.cs:133 → PilotPastController.cs:269/:282 → :326 TimeTube → :327 true/true | D+G+L+P |
| Pilot EndPastSuccess | decompiled/PilotPastController.cs:225 → :230 → :231 true/true | src/EtgMultiplayerMod.cs:1676/:1678 显式接入，D+G+L+P；未找到静态调用者，FSM/资产触发缺证 |
| Marine | decompiled/BossFinalMarineDeathController.cs:81 → PastLabMarineController.cs:248/:257 → :299 → :300 true/true | D+G+L+P；进度先写是原版顺序 |
| Robot | decompiled/BossFinalRobotDeathController.cs:18 → RobotPastController.cs:252/:257 → :315 → :316 true/true | D+G+L+P |
| Guide | decompiled/BossFinalGuideDeathController.cs:61 → GuidePastController.cs:263/:268 → :327 → :328 true/true | G+L，缺正常 D/P；专用客机重放有 F2 |
| Convict | decompiled/BossFinalConvictDeathController.cs:18 → ConvictPastController.cs:309/:330 → :475 → :476 true/true | G+L，缺正常 D/P；专用客机重放有 F2 |
| Bullet Agunim | decompiled/AgunimDeathController.cs:62 → BulletPastRoomController.cs:303/:327 地板碎裂 | D；中间阶段，不结算 |
| Bullet Gunon 真终局 | decompiled/GunonDeathController.cs:84 → BulletPastRoomController.cs:356 仅 ROOM_D → :416 → :417 true/true | D+G+L+P；Bullet controller 已登记，客机私有协程重放的结果仍受 active 门槛约束 |
| 原版 CoopPast P1/P2 胜者 | decompiled/CoopPastController.cs:18/:33/:38 → :43 Outro → :96 Cultist旗 → :115 → :116 true/true | 原版链由 C 抑制；不可把原版归属直接扩展至全队 |
| 多人 CoopPast 冠军/无冠军 | src/EtgMultiplayerCoopPastDuel.cs:396 → :405 或 :412 → :879 | 两条最终 Complete 都接 reason=3；中间轮 :377 不直接结算；个人进度归属待核 |
| 单 Lich 第一阶段 | decompiled/LichDeathController.cs:76 → :108 → :240 Megalich intro | D，无最终 Outcome；不是终局 |
| Megalich 第二阶段 | decompiled/MegalichDeathController.cs:63 → :104 → :159 Infinilich，:172 预取资源 | D；预取 TimeTube 不等于结果 |
| Infinilich 普通终局/已解锁枪手的 Paradox | decompiled/InfinilichDeathController.cs:228，不进接力或 Super → :297 → :301 → :350 true/true | D+G+L+P |
| Infinilich SUPERBOSSRUSH | decompiled/InfinilichDeathController.cs:259 → :264 旗标/奖励 → :274 true/true | D+G+L+P，不经过 TimeTube 也能接结果 |
| Paradox 未解锁枪手 | decompiled/InfinilichDeathController.cs:231 → :233 PlayerGunslinger → :246 QuickRestart → :247 yield break | R+G，不发胜利；此分支先于 Super 判断 |
| 双 Lich 第一具 | decompiled/LichDeathController.cs:78/:83 尚有活 boss → :108 → :155 yield break | D，非终局 |
| 双 Lich 最后一具 | decompiled/LichDeathController.cs:94 → :261 旗标 → :318 → :325 → :346 true/true | D+G+L+P；爆炸前写旗标不是提前结果 |
| 普通玩家死亡 | decompiled/PlayerController.cs:5102 → GameManager.cs:1991/:1995 true/false | X；src/EtgMultiplayerLifecycle.cs:301/:327 与 :1427/:1441 接全灭；不是胜利 |
| Pilot 飞船死亡 | decompiled/PlayerSpaceshipController.cs:114/:130 → :151 DoGameOver | X 明确另挂飞船 Die，未漏覆写入口 |
| 旧 GameOver 场景 | decompiled/GameManager.cs:1998 → :2001 LoadScene | 只找到定义；当前 DoGameOver 不调用，不认定为现役漏接 |
| 前厅/菜单图鉴 | decompiled/Foyer.cs:472、PauseMenuController.cs:512 false/false | L/P 参数排除，非终局 |

已归入 15 个显式原生 true/true 开书点、11 个 TimeTube 调用点及两个 DoGameOver 直接调用者。计数只是检索校账，不是功能完成率或测试通过数。

## F1：通用终局事件缺口（确定）

原生 BossRush 开书点 DraGunDeathController.cs:175、AdvancedDraGunDeathController.cs:199，以及 GuidePastController.cs:328、ConvictPastController.cs:476，都进入 src/EtgMultiplayerPastScene.cs:580；但 :583 在 active=false 时返回，未走 :589 Outcome 发布。

反查 D 的死亡名单、Start/OnBossKilled 接点、定时发现器均无这四类。不能借上一场 Ark 的 active：换层 src/EtgMultiplayerFloors.cs:784/:940 → EtgMultiplayerMod.cs:5473 → EtgMultiplayerBosses.cs:2098 → EtgMultiplayerPastScene.cs:1828 会清掉它。

反证：src/EtgMultiplayerLifecycle.cs:335 的 L 仍调用胜利请求，主机 :525 仍能 BeginSettlement。因此确定缺少的是统一 Outcome 控制生产者，不能据此断言不存在通用结算包或所有客机必然无结果。消费者最终表现由另一代理审。

最小建议：复用 src/EtgMultiplayerLifecycle.cs:175 已注册的 OpenAmmonomicon(bool,bool) hook，在 CoopVictoryPagePrefix:335 的主机 true/true 分支、RequestVictorySettlement 之前发统一 Outcome。合并或委托 PastSceneOutcomePrefix:580 的旧发布，避免一个开书调用发两次。生产条件不依赖视觉 active，不为此启用整套 Dragun 死亡导演。

真实触发依据：decompiled/GameManager.cs:1890 的普通 BossRush 第五站加载 Bossrush_05_Forge；DraGunDeathController.cs:30 订阅 OnPreDeath → :42 → :78 原生死亡演出 → :163 BOSSRUSH 判断 → :175 开书。不能在 OnBossDeath、桥出现、BossFlagProgress 处提前发最终胜利。Super Forge/BulletHell 分站 :1863/:1866，真终局为 Infinilich.cs:274。

高级龙转换由 decompiled/DraGunController.cs:249/:256 检测 BabyDragun → DraGunNearDeathBehavior.cs:117 → MaybeConvertToGold:407 → ConvertToGold:474/:506 生成高级龙；此代码未排除 BossRush。但自然取得 BabyDragun 的可达性未核，保留缺证。

测试缺口候选：从 fresh floor 且 active=false 的 BossRush 触发原生 true/true；检查主机终局事件仅一次并能被客机接入；非 BOSSRUSH 龙、Super 中途、Paradox 接力保持不结算。限只读 src/decompiled，未读取 tests，不能宣称现有测试确定缺少这些用例。

## F2：Guide/Convict 客机提前本地结果（确定路径，未实测提前时长）

Guide：src/EtgMultiplayerGuideDeathReplay.cs:271/:276 → :294 反射完整 HandleBossKilled → 原版 GuidePastController.cs:299 本地对话、:327 本地 credits、:328 true/true。

Convict：src/EtgMultiplayerConvictDeathReplay.cs:212/:217 → :244 反射完整 HandleBossKilled → 原版 ConvictPastController.cs:475 本地 credits、:476 true/true。

两场通常 active=false，所以 PastSceneCreditsPrefix（src/EtgMultiplayerPastScene.cs:575）与 OutcomePrefix:583 放行。CoopVictoryPagePrefix（src/EtgMultiplayerLifecycle.cs:339）也只拦 active=true 的未经主机准入客机；随后 :340 请求、:341 放行原生开书。可确定本地结果入口不必等主机终局，不推断权威结果表被改写。

原版 TimeTubeCreditsController.cs:188 至 :193 按本端 Shoot/Interact 加速 credits，最高 50 倍。两端独立对话/credits 的快慢不同是自然触发条件，无需假设罕见竞争。

最小修复必须保留剧情，推荐仅迁移死亡/结尾到已有 PastScene：

| 接点 | 必要范围 |
|---|---|
| 主机入口 | GuidePastController.OnBossKilled:263、ConvictPastController.OnBossKilled:309 登记场景后继续原生协程；可改已有 GuideClientEndingPrefix/ConvictClientEndingPrefix 的 host 分支，避免竞争 prefix |
| 死亡连续接管 | 两种 BossFinal death controller 进入 PastSceneDeathTypes:135 / DeathPrefix:207 并登记所属 controller；客机 Mod.cs:4544 的 TryRetainPastSceneTerminal 先于 :4566 的旧重放分流 |
| 退出旧结尾重放 | GuideDeathReplay.cs:273/:294、ConvictDeathReplay.cs:214/:244 的私有协程调用不能与新流并行；只挡公开 OnBossKilled 拦不住反射私有协程 |
| 客机登记时间 | 从主机死亡/结尾信息绑定；不要无条件把两种 controller 加进 PastScene.cs:669 的整层发现器，因为 Register:329 会 StopAllCoroutines，提前打断未迁移开场 |
| Guide 对象 | PhantomEndTalkDoer 及其独立 specRigidbody；主角 Warp、离场、狗 Warp 保留主机逻辑并核接现有玩家/同伴通道 |
| Convict 对象 | PhantomEndTalkDoer、BaldoBossTalkDoer 及独立刚体、Car 及排气子树、CarHeadlightsRenderer、ExitDoorRigidbody；保留主机上车距离、关门、隐藏与驶离判断 |
| Convict 上车提示 | 原版 ConvictPastController.cs:352 创建 GoToCarPanel、:360 移入、:400 销毁。PastScene.cs:320 与 :1597 发送/接收只认两种 CompletePanel。须补双方识别、dfControl/子 label 与隐藏销毁；不能只加发送名 |
| Convict 车灯 | 原版 ConvictPastController.cs:319/:325 写 _TintColor alpha；PastSceneVisual.cs:17 向量属性没有它，登记 renderer 不足以保留渐变 |
| NPC FSM | 主机保留 TalkDoerLite.Interact:754 → playerInteract:785 → BeginConversation/DialogueBox/EndConversation；客机按本次 controller 对象引用停止独立 FSM 和本地交互，显示主机对白。TalkDoer.enabled=false 并不自动停止独立 PlayMakerFSM，OnDisable:644 只清文本/UI，Interact 不检查 enabled |
| 终局 | 主机原生 credits 结束的 true/true 才发统一 Outcome；普通图鉴替换、暂停、输入锁交接留给另一代理 |

ThoughtBubble 特别边界：TextBoxManager.cs:161 直接调用 ShowBoxInternal，不经过 ShowTextBox；当前 PastScene 只 hook ShowTextBox（:183）。终局 Phantom FSM 是否使用 thought bubble 取决于未读资产；全场迁移则确定要补，Guide/Convict 开场源码均直接使用。不得臆造 FSM 状态名或声称完整资产已核。

若扩展为从 Start 接管整场，还必须处理 Guide 的 TargetInteractable.OnInteractionBegan/Finished（GuidePastController.cs:59/:62；PlayerCommentInteractable.cs:38/:144）、Update 位置触发对白/火花、DrWolf 对话和 trap/dog；Convict 的 crowd.OnPanic（:47）、HmonSoldiers FSM BecomeHostile 替代目标（:77）、Initial/Baldo 对话、桌子破裂、HandleBossStart（:236/:247）及 InstantBossFight（:49）。这不是本次终局修复的最小范围。

测试缺口候选：两场分别覆盖客机先结束/主机仍演出，主机先结束/客机仍对话；必须核剧情呈现而非只核阻止开书。车灯、GoToCarPanel、FSM 结束、重复死亡与迟到绑定也需相应验证。本轮未读/执行测试，不声称现有用例确定遗漏。

## CoopPast 归属复核状态（修正此前过强结论）

可确定事实：原版 decompiled/CoopPastController.cs:96 明写 PlayableCharacters.CoopCultist 的 KILLED_PAST；多人 src/EtgMultiplayerCoopPastDuel.cs:85/:131 抑制原版 Outro，:396/:879 产生自定义 Complete/结算。仅这些不足以推导多人奖励所有人、当前角色或固定 Cultist 的合法归属。

此前报告将其列为“确定漏授予并建议广播 Cultist”的结论撤回，改为待核。必须进一步核对既有个人进度归属裁定与 ProgressDirect 的实际调用链；本轮不会据此添加任何旗标，也不将 kind=10（当前角色的个人 KILLED_PAST）当作 Cultist 归属等价物。

## 未发现的误判与剩余

- 未找到 TimeTube 入口直接统一结算的现有实现；不得在那里无条件增加胜利。
- 单 Lich 前两阶段、双 Lich 第一具、Agunim、非 BossRush 龙死亡、Ark 去 Past/Hell 与 Paradox 接力均未发现直接胜利路径。
- 进度早写符合原版顺序，G 未直接触发结算。不能用 KILLED_PAST/CLEARED_BULLET_HELL 写入代替真终局。
- Pilot EndPastSuccess 外部 FSM 调用、旧 GameOver 协程可达性、高级龙 BossRush 自然生成、实际 Harmony 应用和运行时资产均未验证。
- 结算冻结表、包相位/重发/重连、胜利书消费、普通书已开和暂停/输入锁问题由主代理审；本文只交接生产者证据。
- 没有运行游戏或测试，没有修改产品。静态覆盖与调用点统计不能当完成或验收。
