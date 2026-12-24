# 联机游玩流程审查

**#3446 翻桌归属（2026-12-24）**。`e10523ec5` 的房主、旁观客机重放都会把本机玩家传给 `ForceSetFlipper`。#2216 限制的是 `TableFlipItem`，挡不住其他 `OnTableFlipped` 订阅者和原生震动。主机处理客机请求不再冒认，客机只为首次来源槽位、绑定均匹配的本人恢复原生玩家。保留主机半径 2 微清弹、方向与首次来源，协议未改。

原实现先复现房主误领，单修主机后复现旁观客机误领。W8-09 执行请求和回放方法，覆盖来源与微清弹标志四种组合、另一玩家再翻、本人回送、旧绑定、无玩家来源与位置刷新。W8-05、R7/R12B 空响和 R9B 会话定向通过。事件及物理用替身，未验证原生增益、震动或网络时序，未用 WINDOW。

PR #3448 集成复验（`c6f223254`）：和矿车、机关重放改动共用请求与回放代码。W8-09 的旁观者、本人回送及换绑反例均通过；R7 空响 71 项、R12B 45 项、R9B 会话 56 项通过。仅离线验证，未实机。

2026-11-16 #1158发行复核已PR1160合入并发315：结算265/0、真实Outcome36/0和真旧6/2失败，补授权与原生页接管；枪魂journal可选团队水位补队友最新落点，商店221/0，独核接受。Prototype两轮独立同房/晚ACK失败均保；最终333/0、原样独立310/0+压力5/5及静核接受，相邻342/0、74/0。双包真实下载391项通过。Unity/Steam/实机未验，枪魂0/4、1134 1/3和五旧FAIL保；[证据](evidence-release315-20261116/verification.md)、[累计说明](RELEASE-v0.315.0.md)。

目标是通读项目，核对联机正常游玩、隐藏/特殊路线、结束与再开，修复有充分证据的问题并提供对应 Issue/PR。首批三修复已PR1010/1012/1014合入，对应#1006/#1011/#1009关闭；**Ark原版团队选路与跨端状态已由#1018/PR1023实现，未完成全项目审计**。原版基准见[路线全集](game-route-branches-20261115.md)，最新用户允许调整强制结算设计；不启动游戏、不部署，正式安装仍271。

## 基线与已审范围

首批独立工作树 `etgm-play-flow-20261115`，基线 `6fdf819d`。原工作树正在处理武器目录，NPC也有独立在途修复，本专题不接管它们。已读实时开放Issue两页、开放PR、里程碑和最新提交；定向读#436/#438/#655/#982/#12及全部评论。

已沿源码读取：`Lifecycle`死亡/胜利/重开入口、`Scoreboard`建账/最终确认/冻结/补正/显示、`TeamSettlement`返回按钮、`Restart`协调回前厅、`Floors`原生入口/描述符/跟随、`PastScene`结果事件。原版核对Ark、GameManager的延迟重开以及PauseMenu调用链；独立审查另核隐藏坑、地狱抓取、普通捷径和Eevee接力。

## 修复与验证

### #1006 / PR1010已合入：结算总截止被统计/确认更新推迟

- 问题：`TickSettlement`先检查统计revision变化并早退，之后才检查六秒总期限；`HandleFinalStatsReady`又会刷新稳定计时。持续更新可无限推迟冻结。起点0被`>0`排除。普通缺确认时到期也额外等待稳定窗口。
- 修复：六秒总期限在稳定窗口之前判定，仍调用现有`FreezeSettlement`保留真实缺端/未确认/未落地标记和补正；正常稳定0.5秒路径保留。未改胜负、复活优先级或消息结构。
- 纠错：创建本票时误把`settlementVisible`读为`settlementPending`。已在票面撤回；真实主机入口正常建账，不为误报修改产品。新增组合测试抽取真实`RequestVictorySettlement`、`BeginSettlement`和ready处理，替换旧夹具的建账/就绪替身。
- 执行：`tests/test_settlement_correction.ps1 -OutputDirectory <全新TEMP>`；基线加`-BaselineRevision 6fdf819d -ExpectRegression`。最终current-r4为237项0失败，baseline-r5为165项30失败（截止），基线缺最终包而跳过72项后续断言。覆盖真实主客入口/ready、稳定提前收尾、0/40秒起点、三种结算reason、持续revision/ready、积压、在线未确认、保留席位的实际断线及补正后的缺端/未确认标记。完整488源编译成功、0错误/102警告，非实机。
- 失败保留：首个夹具CS0176修正后初版99/24、147/0；独核指出缺端用例未断席，补测current-r2/r3分别24/12失败，原因是夹具把离线席位当在线未确认并要求它等满六秒。已改真实断席及独立预期，未改产品迎合测试。此前未提交文档预写的124/36及172/0无执行证据，已撤回。
- 边界：游戏对象/暂停/网络/GUI/存档写入为替身；真实方法覆盖入口、tick、ready、冻结、完整性、codec、ACK及补正。未验真实伤害、Unity画面、Steam或四端。未使用WINDOW，N/T不适用。
- [最终轻量证据](evidence-flow1006-20261115/current-result.json)及同目录基线/编译结果已收录。PR1010合入`28fd7a4a`，Issue已按源码合入关闭，5/5仅源码/离线，实机未验。融合PR1008后完整编译仍488源/0错误/102警告，见`%TEMP%/etgm-flow1006-integrated-full-r1/result.json`。产品与最终测试独立只读核验无阻断；三秒排空精确时点未单独断言。
- 清理：`%TEMP%/etgm-flow1006-{baseline-r1,baseline-r2,baseline-r5,current-r1,current-r2,current-r3,current-r4,full-r1,integrated-full-r1}`只保轻量结果/日志；生成EXE/抽取源及完整编译DLL/响应文件均已清理，旧失败不改写。

### #1011 / PR1012已合入：普通图鉴被Past事件误判为胜利

- 原版暂停菜单`DoShowBestiary`调用`OpenAmmonomicon(false,false)`；Lich第一阶段死亡后`pastSceneActive`继续覆盖同层后续阶段。旧前缀没有检查两个参数，发布Outcome；客机消费者只看`Values[0]==0`就调用胜利。主机没有对应结算、客机却冻结；客机本地图鉴同时被前缀拦截。
- 候选只让原生真正`isDeath && isVictory`进入胜利发布；普通/失败Outcome在消费者修改控制状态、退役身体及结算前退出。没有把普通图鉴转成新界面，没有改原结算/死亡旗writer或restart分支。
- `tests/test_past_scene_outcome.ps1 -OutputDirectory <全新TEMP>`；基线`-BaselineRevision 28fd7a4a -ExpectRegression`为27项11失败，候选27项0失败。抽取完整前缀和完整消费方法、真实wire编解码，验证主客/单机/场景状态、普通页/失败/胜利、旧编码非胜利帧不退役与restart保持。游戏对象/画面/网络/最终结算请求为替身，非Unity或真实接包。
- [轻量证据](evidence-flow1011-20261115/current-result.json)含基线、候选及独立完整编译488源/0错误/102警告。独核原版死亡/胜利及重开语义无阻断；源码方法测试不执行Harmony，不能用单前缀返回值推断其它前缀未执行（本机HarmonyX以AND累积结果）。执行者核对原test.log及result一致；原编译静默未产生compile.log，runner已补空输出也写文件，不倒填旧日志。PR1012已合入`fb647bb1`，Issue按源码/离线3/3关闭，实机未验。输出`%TEMP%/etgm-flow1011-{baseline-r1,current-r1,full-r1}`只保轻量日志/result，EXE/生成源/编译DLL已清，未用WINDOW。

### #1009 / PR1014已合入：延迟重开在写loading前协调返回

- 原版`DelayedQuickRestart_CR`先置loading再调用`QuickRestart`；旧Mod到内层才转`RestartToFoyer`，又被loading门拒绝，原生入口也被取消。现把同一已有前缀挂在延迟外层，保原加载门、单机和协调入口；客机暂停菜单在`DoQuickRestart`进入原生确认/换角色/隐藏HUD前退出，并在原按钮显示“仅主机可重开”。主机确认/取消不改。
- 独立工作树`etgm-flow-restart-20261115`，产品`86939987`；正常融合PR1010/1012得到`2c551e09`。实现者与执行者分开，独立只读原版源码/IL及HarmonyX顺序审查无阻断。
- `tests/test_DelayedQuickRestart.ps1 -OutputDirectory <全新TEMP>`使用真实三个钩子注册、产品前缀/协调返回及四个原版方法，在替身引擎执行Harmony：正控22/0；`-NegativeControl no-delayed-hook`为22/7、`no-menu-hook`22/3、`allow-loading`22/1，均编译0、普通业务反例退出1。
- [轻量证据](evidence-flow1009-20261115/positive-result.json)含四组正反控及三修复组合完整编译488源/0错误/102警告。未覆盖`NumMetas>0`二次确认、完整剧情Harmony链；原生QuickRestart主体/传输/画面/teardown为替身，不代实机或Eevee接力。未用WINDOW。
- PR1014已合入`4d25ce3a`，Issue按源码/离线3/3关闭，实机未验。已清本轮4组测试的复制依赖DLL、EXE及抽取原版源码，保compile/test/result；组合编译DLL/响应文件已清。

### #1018 / PR1023：Ark原版选路与跨端状态

- 续接`e5c36574`，已正常快进整合NPC PR1017后的`5a8f628c`；独立流程工作树，不改武器/NPC工作树。有效主机Ark交互候选调用原生演出与资格/瞄准分派，保客机交互入口拒绝；没有在入口写完成旗。原生真正终点仍进入现有团队结算。
- 描述符分开携带常驻`pastMode`（Coop/Gunslinger两位）和本次`arkReset`（无/完整重置/保装备）。普通地狱和枪手Past虽然同为`tt_bullethell`仍可区分；原生Clone不会清枪手Past旗，后续非地狱场景也必须保留模式，不能按场景推算。主机动作取自真正`ArkController.ResetPlayers`调用，检查点屏障完成之前不清；单次动作不能在续局重播。
- 原生`ResetToFactorySettings(true,true)`会卸装备、销毁临时掉落并给初始/最终战装备。既有装备持久化门在客机加载中拒绝卸除，候选按原生`IsResettingPlayers`放行对应拾取/卸除并跳过共享掉落记账。活者资格须在换层复活之前记录；演出清理须在重置之前执行。
- 旧journal跨Ark按原背包恢复之后执行单次重置；同层journal及主机续局不重播。当前写盘只在`lastFollowedFloor == myFloor`等持久化门之后，Accept至重置/原生加载结束之间不会写出新楼层journal。factory满血可能被恢复ACK中的旧血甲覆盖，候选只对此次确实factory的准备状态保留原生新血甲，仍执行主机真实死亡判定及原统计合并，不修改历史journal。
- 演出候选登记Ark根/盖子/视差、独立浮枪与持枪，复用Clockhair、镜头、credits及星云事件。View增至26值传枪/手/身体隐藏；Ark不把客机身体移到主机位置，清理恢复本地原件与渲染覆盖。浮枪发现依赖原生无父对象及合法交互单次生成；0.05秒为配置采样门限，不代首帧或像素验收。
- 首轮演出独核五项缺口已修：未进终界的客机临时激活、终点清演出并交还暂停/控制、同伴隐藏、长credits结束面板、星云销毁语义。低画质恢复不二次访问已销毁云对象。恢复独核又纠正了“背包已恢复但未ACK跨Ark”漏动作及原测试错误预期；旧失败、夹具编译问题和格式预期失败均保留于[验证记录](evidence-flow1018-20261115/verification.md)。
- 独立执行入口25/0、最终路线145/0、演出444/0、原Outcome27/0、NPC检查点178/0；路线11个首轮及7个相关修订负控、演出9个、NPC28个内置负控均编译成功后命中业务失败。独立产品/夹具静态复核无新增阻断；完整编译489源/0错误/102警告。抽取真实方法和codec，Unity/GUI/网络/部分恢复通知为替身，非原生全流程或像素验收。
- 已正常融合武器/NPC同期main，最终compat287、主机检查点格式13；源码/离线4/4口径，不代实机。旧格式按原入口拒绝，不声称跨版本续局兼容。未发行/部署，未用WINDOW，N/T不适用。各TEMP runner已清生成源码、复制依赖、EXE/DLL/RSP，保最小日志/result；活跃隔离树保留。

## 确定缺口与后续实现顺序

### #1054 / PR1057：Eevee→Gunslinger第二局接力

- 基线`77b7ffde`。仅转译原Infinilich死亡协程的QuickRestart调用；资格、旧角色通关flag、主机Prefab换枪手均由原生分支执行。先排队，等该旧局Boss/个人进度ACK清空后消费，不将Outcome日志当换层。
- 复用StartSession的新run/epoch/统计清理，接力保SHORTCUT起点、禁大厅定时加载；restart描述符驱动客机真实QuickRestart重建各自角色。先清旧演出/NPC贡献，客机清旧钱包命名空间；不提前写枪手解锁或Past。SUPER接力单次改为NORMAL，避免原版保SUPER却生成普通Castle的混合模式；不补发原接力分支已跳过的Super奖励。
- 主机合法checkpoint中枪手尚未解锁时，以未激活临时参数对象复用原Foyer选角生成，随后销毁参数；不提供永久旗或解锁、仍走原背包/统计恢复。Mod直接回厅入口补原生未解锁Gunslinger→Eevee条件，主客各按自己本地Prefab/解锁状态处理。
- 独立执行接力243/0、选择23/0、费用21/0、前厅390/0、延迟重开22/0、路线419/0；接力九类与选择五类负控编译成功后命中业务FAIL。完整495源/0错误/102警告，产品/夹具/临时对象生命周期与首层恢复独核无新增在线阻断，4/4仅源码/离线。coordinated首轮INFRA与前厅夹具初轮缺依赖编译失败保留，修订另记。[证据与投影边界](evidence-flow1054-20261115/verification.md)。
- 原生接力分支投影与完整QuickRestart/身体清理/统计会话方法执行；世界加载、装备资源、层统计归档服务、收发及Unity时序为替身。接力首层主机checkpoint被restart门跳过，客户端journal不含完整原生sessionStats/synergy属既有边界，均不补造验证。已融合NPC及武器PR1053，compat292/host14；不实机/发行/部署，未用WINDOW。
- 已确认边界：当前接力仅在场队伍；既有ResetParticipantRun移除离线记录，旧epoch journal不能恢复第二局，不声称离线跨接力成立。缺端与全流程边界如实保留，不据字典保留伪造恢复。
- PR1057已合入`976abf19`，#1054按源码已合入、实机未验关闭。4/4只限源码/离线，独立树已正常快进并核本地HEAD=origin/main。

### #1063 / PR1067：传送原型目的地与原生效果

- 基线`976abf19`。原profile7仅选普通房，主机自用仍原版；候选按原字段及else-if顺序单次抽签，恢复特殊/秘密房、Boss前厅、下一层及眼球房，不改Forge/Hell抽中Next无动作或原隐藏分支被前阈值遮蔽的语义。原#541队友保护与2/3缺证保持；#502只曾登记uncovered，不重开其桌技事项。
- 眼球房沿现有Drill有序历史/ACK/replay新增独立创建op，使用真实24×24资源和主机位置，不虚构Chest/Participant；主机原生创建同样登记。客户端等房存在再进入，保0.25秒及原15秒自回。journal位置与布局交互另独核，尚未完成验收。
- 同层接回EscapeRoom、上游开锁/秘密门、1.5秒原生telefrag与本人协同半冷却；真实伤害调用归属使用者，VFX沿现有Poof下行，Flash单独分流不退目的地pending。下一层由现有Floors描述符完成，旧层答复只承担可丢过渡效果，无新增锁或ACK屏障。
- 已融合NPC PR1075、武器PR1070及回厅PR1074，候选compat299/host14/CJ13，4/4（+4）仅源码/离线。主机制246/0与眼房246/0、50负控成立；ACK新负控首轮runner误判保留，修转换后有效。旧Authority328/0、Submit最终66/0，原65/1由夹具错误更换Primary导致，原失败保留。完整501源/0错/102警告，最终产品/夹具/回厅与Jail交叉独核无阻断。[全部失败与替身边界](evidence-flow1063-20261115/verification.md)。不实机/发行/部署，未用WINDOW。
- PR1067已合入`c16488dc`，#1063按源码已合入、实机未验关闭，当前树正常同步。原#541的2/3与实机缺证保持，不按本票关闭旧缺口。

### #1043 / PR1045已合入：隐藏坑/地狱入口副作用前分流

- 基线`a37bb35c`。已核两个地狱外层触发在Grab之前会改洞/委托状态，故在外层前缀拒客机普通路线，Cryo为真保原生保存退出。隐藏坑飞行和直接交互先拒客机，保Remain的Cryo路径。
- `PlayerController.Fall`通过转译只过滤`LevelToLoadOnPitfall`读取：联机客机普通跨层返回空，`midgamesave`保留。该点覆盖Fall内部写`tt_nakatomi`；原base.Fall、伤害、同层TargetPitfallRoom和回坑均继续原生，不用传送/免伤消除失败。
- 主代理实现，独立隔离树编写真实Harmony/原版方法夹具，编译/执行与静态核验分开。最终260/0、10首轮及3修订相关负控、493源/0错/102警告、独核完成，4/4仅源码/离线。首轮两个Fall负控只命中空值差异，修订后真实tt_sewer命中；Cryo先飞行再Remain组合已补。[证据](evidence-flow1043-20261115/verification.md)保旧局限，伤害/同层移动endpoint为替身。原#413的3/6与落坑复活缺证保持。不实机/部署/发行，未用WINDOW。
- PR1045已合入`1a9110d1`，对应Issue按源码已合入、实机未验关闭；正常融合武器PR1044，沿用compat290。

### #1034 / PR1037已合入：普通捷径准备与路线状态

- 基线`d5617453`。普通捷径原入口在主机尚未开会话时直接发车，客机原入口却始终拒绝。复用现有集合、准备、倒计时与提交，保原版可选项、资格和Boss Rush付款，不让客机本地转盘决定团队路线。
- 描述符沿用28字节头，byte7低四位保Past/Ark，新增起始捷径1–4与首次生成位。原生生成会消费首次标志；就绪只比较模式/起点，后续换层及Clone不重开首次生成。检查点保存目标层的首次生成参数，主机续局重新生成时应用，同层恢复不重播生成。
- 原版`ReturnToFoyer`保GameManager且不清`CurrentGameMode`；新局`StartSession`清旧SHORTCUT/起点/首次位，快捷电梯在提交后由原版`TriggerShortcut`重新写入本次选择。融合NPC PR1040后候选compat289、主机格式14；旧格式按现有入口拒绝，不承诺跨版本续局。rainbow使用byte24，不与捷径byte7混位。
- 独核发现成员变化清stage却留冻结电梯，补`ResetLobbyReadiness`同步清入口。最终入口390/0、11首轮及4修订相关负控成立。路线初版Clone/索引失真已纠正，最终419/0、11首轮及4融合相关负控成立；NPC检查点186/0、30内置负控成立。完整492源/0错/102警告，产品/恢复/最终夹具独核无新增阻断，4/4仅源码/离线。[证据](evidence-flow1034-20261115/verification.md)保旧失真/未覆盖记录，完整恢复编排仅静态核验。不实机/发行/部署，未用WINDOW，N/T不适用。
- PR1037已合入`477c493f`，对应Issue按源码已合入、实机未验关闭；4/4不是实机完成率，父总表保持开放。
- 后续纠错PR1049：按原版资源表，主线七项且Hell为index6，r2/r3误列custom，不能证明真实Forge→Hell游标。产品通用计算nextIndex7正确；修订r4为419/0、四相关负控有效、独核无遗漏，明确主客游标7。旧结果不覆盖，原“真实列表”静态口径撤回。

以下是源码结论，尚未据此声称修复或功能验收；只在实际准备实施时开子票，确保每张新票都有对应修复PR。

| 路径 | 当前证据 | 待处理 |
|---|---|---|
| 普通图鉴与Past/Lich结果事件（#1011） | PR1012已合入，27/0及基线11失败 | 源码已合入、实机未验 |
| 暂停菜单延迟重开（#1009） | PR1014已合入，22项正控/三负控/组合完整编译/独核已完成 | 源码已合入、实机未验 |
| END_TIMES Ark（#1018/PR1023） | 已恢复原版分派，完整衔接模式、单次重置、恢复与演出；源码/离线4/4 | 实机未验；不代Eevee自动续局 |
| 地狱洞/隐藏坑（#1043/PR1045） | 副作用前分流，保普通落坑/同层目标/Cryo；260/0与负控/493源编译/独核 | 4/4仅源码/离线，实机与跨端抓取演出未验 |
| 普通捷径（#1034/PR1037） | 入口390/0、路线419/0、NPC186/0及负控/独核；492源编译过 | 4/4仅源码/离线，实机未验 |
| Eevee→Gunslinger接力（#1054/PR1057） | 主机换枪手、队友保角色；新run/epoch、SHORTCUT与正常失败回Eevee；243/0及负控/495源编译/独核 | 4/4仅源码/离线；离线跨接力及首层主机checkpoint未支持，实机未验 |
| 传送原型item449（#1063/PR1067） | 恢复主机原规则选路、眼房创建/返回与位置恢复、原生telefrag/冷却，主/眼房各246/0、50负控及旧回归/501源编译/独核 | 4/4仅源码/离线；资源隐藏分支阈值遮蔽保持，真实世界/Steam/像素未验 |

独立准入/回厅审查#1072/PR1074已合关：退休旧局恢复/续局工作，保角色/连接席位并移除重复Reset。3/3仅源码离线，159/0及17负控、旧三回归和最终499源编译通过，未声称明显性能收益；细节见下方专题。

## 未完成范围

复活恢复续审：Client journal把vitals.flags覆写为倒地bit1，重启后Clone/枪魂waiting字段未恢复，随后新Vitals覆盖主机等待资格。Clone已进入#1085/PR1086。枪魂缺口还包含待执行限制、当前CursedMaximum/原生hollow材质、私人魂堆的489与币、篝火生成集合/发送水位及进行中phase1–3计划；不能用补两字段代完整恢复。原生取魂用PlayerIDX归属，恢复钱/物及解除hollow，不是直接满血。枪魂与英雄完整恢复链继续审，尚未开无实现的票。另窄核普通/高级龙BOSSRUSH终点、Super Infinilich终点及相邻Harmony无新增误结算；非全Boss验收。

### #1072 / PR1074：回前厅退休旧局恢复状态

主机续局回厅的continuingHostCheckpoint与客机恢复未完回厅的peer.recoveryRequired原会堵住真实Lobby排他/准入门。现退休旧局工作并保连接/席位，已有前厅无玩家时只保本人角色选择；未解锁枪手回Eevee，游戏内恢复仍不绕过。去两处重复ResetCoop调用。真实方法159/0、17业务负控、接力243/0、延迟22/0、入口390/0与499源编译/独核完成；3/3仅源码/离线，实机未验。[证据及端点替身](evidence-flow1072-20261115/verification.md)。传送原型#1063/PR1067另按自身证据合关4/4。

### #1083 / PR1084已合入：个人菜单阻止后台选角/选枪输入

基线`9b1abece`。个人菜单不置全局IsPaused，原生Foyer.HandleCharacterSelect和GameUIRoot.HandleMetalGearGunSelect仍直接读它：前者无PrimaryPlayer时仍导航/确认，后者UI输入绕过身体override。两处真实MoveNext接已有PersonalPauseInputTranspiler，保原选角刚关菜单抑制、轮盘提交/锁清理和独立倍率来源。不新增全局暂停，不清其它输入锁。普通图鉴关闭永久锁未证实，不改它；原#419/#420的3/4与实机缺证保持。

已融合NPC PR1082与武器PR1080/源码301；3/3（+3）仅源码离线。最终完整编译501/0错/102警告；旧pause静态16/16、输入hooks14/0与三负控、gun静态7/7成立。完整原选角/轮盘首轮180/0，保wheel误关菜单断言缺失/Flush替身过度清动作的局限；修订后208/0及六业务负控成立，产品/最终夹具独核无阻断。[证据](evidence-flow1083-20261115/verification.md)。未实机/部署/发行，未用WINDOW。

PR1084已合入`58073f0e`，#1083按源码已合入、实机未验关闭；合入时本地HEAD与origin/main一致，未部署。

### #1085 / 草稿PR1086：同层重启恢复Clone等待资格

基线`009f4176`，隔离树`etgm-flow-clone-recovery-20261115`。Capture仅在倒地且真实waiting时保存bit4；成功completion以原journal的死亡/层、host life未复活/未推进死亡及最终仍倒地重算并发布等待。允许host死亡计数滞后，不补旧缺位资格，hostResume保原。首轮专项25/0但旧completion252/49失败，由#1098修真实保护顺序；最终`13d0ed08`专项25/0及15目标负控、组合业务277/0、完整501源0错/102警告、独核完成，3/3（+3）仅源码离线。五合成观察仍原断言FAIL，不代全绿；旧252/49保。[证据与端点](evidence-flow1085-20261115/verification.md)。原#521的2/3不变，枪魂/英雄另审。未实机/部署/发行，未用WINDOW。

### #1087 / PR1088已合入：同高亮仍提交恢复角色

基线`2fe41037`，隔离树`etgm-flow-recovery-character-highlight-20261115`。原Foyer.CurrentSelectedCharacterFlag每帧反映高亮，不能证明玩家已创建；SelectRecoveredCharacter的同高亮早退可使恢复一直player-missing，低余额Eevee/Gunslinger也无法普通确认。已去错误早退，保现有免费恢复提交/解锁资格，日志只在高亮不同时输出。旧cost夹具错误PASS预期已纠正，历史保留。完整原创建/费用方法组合45/0；重加错误早退为45/12目标失败，runner原FAIL保；最终合菜单组合501源0错/102警告，产品/夹具独核完成，3/3（+3）仅源码离线。[证据及替身边界](evidence-flow1087-20261115/verification.md)。不改原#494证据，未实机/部署/发行，未用WINDOW。

PR1088已合入`5b3091eb`，#1087按源码已合入、实机未验关闭；独立树合入时HEAD与origin/main一致。

### #1094 / PR1095已合入：取消加入退休恢复待办并通知主机

基线`58073f0e`，主树`etgm-play-flow-20261115`切`fix/flow-cancel-join-recovery-20261115`。未准入即可设置的pendingClientJournal在取消后残留，能阻塞随后自建房；已准入但仍Connecting时取消也漏leave。现先以旧句柄发既有leave，再走ResetLocalSessionState，最后保原Steam取消和页面返回。回厅退休尾部提为共用RetireSessionRecovery，离会先释放保护/退休本次恢复，保available记录和磁盘，不安排旧角色重选。普通断线恢复不接终止清理，不改GUID生命周期。最终115/0及11负控、回厅159/0与7退休负控、含NPC302完整501源0错/102警告、产品/夹具独核完成，3/3（+3）仅源码离线。[证据](evidence-flow1094-20261115/verification.md)保首轮CS1502/1503和二轮112/1（夹具误套create-cancel），修订只限定正确分支，实机未验。

PR1095已合入`81d2bfea`，#1094按源码已合入、实机未验关闭；合入时主树HEAD与origin/main一致。

### #1098 / PR1099已合入：幽灵恢复保护写入顺序

基线`5b3091eb`，隔离树`etgm-flow-recovery-damage-order-20261115`。旧completion恢复前先把nativeDamage预期改成coop保存值（常false），但新ghost表现段先校验、后写实际保护，正常true恢复保护因此触发不一致并阻止完成。`76537ab8`删提前赋值，公共helper传当前保护，尾部原计算统一还原，不改公共helper/普通复活/校验。最终`98f9d364`业务277/0（新增30/0）、旧顺序277/62目标负控、含NPC302与取消加入组合501源0错/102警告、产品/夹具独核完成。五合成观察仍原断言FAIL、未发布/未持久化/不重放均成立，整体带限制而非全部零失败。3/3（+3）仅本票源码/离线。[证据](evidence-flow1098-20261115/verification.md)。

原252/49失败静态分解为8正常、24故障端点未到达、12退休端点未到达，与顺序缺陷吻合；另5条在碰撞字段/材质/动画/ghost手部替身后人工退休，要求每端点立即停，超出真实分组校验及原生回调保证。旧FAIL保留，不能补guard或改stub抹掉；新结果必须单列合成观察与真实产品判据，不预写全通过。

PR1099已合入`2c55ce2c`，#1098按源码已合入、实机未验关闭；五项合成旧FAIL与父总表保持，合入时独立树HEAD与origin/main一致。

### #1108 / 草稿PR1109：换目标与F9停止显式离会

基线`4f5b0b01`，主树`fix/flow-replace-stop-session-20261115`。`c98588ea`提正式LeaveNetworkSession供换房/F9停止/CloseTeamRoom共用，先通知再Reset与Steam退出，保同目标重连/未开局重试与UI分离。最终replace259/0及16负控、cancel115/0、LAN entry250/0+两负、LAN address60/0+负控，含NPC/Gunsling304组合502源0错/102警告，产品与夹具独核无阻断。[证据](evidence-flow1108-20261115/verification.md)。3/3（+3）仅源码离线，旧#709仅A诊断1/4，不补B/C。

### #1110 / 草稿PR1111：同局重连保留广播账本

两条host本层流均origin0且计数不随接收者重连重置；原DropAll让Blank重放、Death消费10/缺11/hold12后先到13跳过旧hold。`4d1ce858`去重连全registry清空，保同层账本及待办一起存续；真正换层/换局及非零请求域退休保持。0/3（+0），产品独核无阻断，夹具编写中；隔离树`etgm-flow-reconnect-streams-20261115`。

英雄续审已读完整原生死亡/坑恢复尾部与完成回执：自动超时重连保内存，显式重连会清；已授权牺牲由CoopLife驱动，不能仅由journal缺bit8判故障。牺牲中途进程退出没有完整协程断点恢复保证，未据此声称已通过或另开无实现票。

仍需通读大厅/准入/连接/断线退出、角色与运行模式、常规出口/隐藏层门禁、生成与就绪、保存恢复、Clone/英雄/枪魂及全灭、各角色Past/BossRush/SuperBossRush结局、结算后继续/回前厅，再跨查战斗/NPC/经济等对流程的调用影响、重复工作和不可达旧代码。并行武器/NPC专题仅作关联输入，不以它们已有修复替代本审计。

### #1119 / PR1120：Steam在途操作阻止UDP旁路

OpeningTransport尚无manualPeer时F9原可改UDP，旧有效Connected再绑定Steam句柄；开主机按钮也漏共用准入。`57e78caf`用实际SteamLobbySession非Idle/Unavailable状态拒绝，检查先于UDP快速返回，F9消费结果且显示错误。专项292/0与三具名业务负控、换房259/0、取消115/0、LAN250/0及60/0和三旧负控、508源编译/独核完成。初轮医生依赖及LAN缺System.Core的编译失败原样保留。[证据与端点](evidence-flow1119-20261115/verification.md)。

#1119已PR1120合入`8f2b8839`，3/3仅源码离线、实机未验；最终含相机组合508源0错103警告，合入时本地HEAD与origin/main一致。

#1110修正双peer/真实IsClient夹具后为19/2，幸存Blank请求ACK错误暴露#1122/PR1123：内部Txn Accepted2/Executed4/Aborted5不能直接充当wire ACK1/2/0。窄修映射已11/0及旧caller97/0、两负控7/3具名失败，含Ox/相机最终508源编译及独核完成，3/3仅源码离线；1110组合19/0待最终独核，旧19/2不改写。[ACK证据](evidence-flow1122-20261115/verification.md)。#1117/PR1121个人枪魂快照与#1118/PR1127世界历史均0/4；集成树`etgm-flow-gunsoul-integration-20261115`正接CJ16/动态房间拓扑→历史→原事务/当前NPC→个人结果，首个510源编译过，未当整链通过。同层早装库存违反原事务预检已撤，未执行测试或作为接受候选。

下一步继续枪魂两票、英雄/全灭及Steam保存退出/旧局加入；1119/1122/1110已合关，整体审计未完。普通ExitController只有独立资源prefab、未找到正式放置/加载链，暂不改；教程出口是已受管电梯/前厅门，故障箱Open已有提前接管。未实施范围不提前开无修复PR的Issue。

### #1110 / PR1111：同局重连保Blank/Death接收账本

两条主机本层流均origin0且发送序号不随接收者重连改变。`4d1ce858`去同局重连的`blankStreams.DropAll`，保Blank接收/待办和Death hold/游标；真实换层/换局及非零请求域退休保持。初轮18/0但三个夹具弱点（假IsClient、单peer、仅参数host错误）经纠正。r2实际19/2，暴露#1122真实ACK映射；修复组合r3为19/0，drop-all 19/11、host-generation 19/2、adapter-host 19/1均命中具名目标，完整508源0错103警告。Pascal最终独核无阻断，旧r1/r2保留。[证据与端点](evidence-flow1110-20261116/verification.md)。

游戏父目录及其祖先未发现AGENTS.md；已使用仓库现行规则和PowerShell7禁profile。新工作树CodeGraph未初始化，查询明确失败后转源码检索；未改`.codegraph`。工作树含既有tracked local输入，作为活跃审计工作树保留，未自行删除或启动历史清理。

### #1117/#1118 / PR1133：枪魂个人与世界恢复集成

候选313，CJ16/HCP15，已合最新390范围伤害主线。修未选中waiting卡恢复、本人复活后仍倒地及保护/生命交接、同tick后继结果漏落点、live阶段重复治疗/落地和ghost外观残留、原489实例取回被旧退役标记阻止；独核另发现断线旧plan使主Tick跳过Hello，已交接至现有世界恢复。真实helper/live/断线组合216/0、world接收回放86/0、私人原生取回41/0、online真实ACK18/0、历史schema171/0、商店182/0、save-slot44/0及具名负控；旧FAIL/BLOCKED保留。[详细边界与证据](evidence-gunsoul1117-1118-20261116/verification.md)。PR1133已合main `576edd89`，两票按约定关闭并保0/4；实机未验，安装271不动。

### #1134 / 原生结果页边界

合并后基线`fb462cb4`（含`origin/main=d8e288ab`）。#1135的phase0接收补丁前提不成立：主机取消pending后没有已证实会广播phase0的生产者。当前候选改为让原生结果页只在它真正拥有画面时承接，并修全灭前缀重复登记/重复开页。

- `CoopVictoryPagePrefix`只保留`Priority.First`；不再使用同owner `before={PluginGuid}`（确认会形成自依赖/反序）。原生`OpenAmmonomicon(true,true)`登记`nativeDeathPageOwnsSettlement`并放行，后台共享表继续跑但不冻结输入/不叠自绘页。
- 全灭：`StartNativeGameOverSettlement`只登记一次，`OpenRegisteredNativeGameOver`是唯一裸`DoGameOver`调用点，靠`nativeGameOverEntryPending`放行自身那一次；其它裸调用拦截。`DoGameOver`异常回退自绘结果、释放原生ownership；`ResetCoopSession`清pending。
- 客机Past：收到权威Outcome才`OpenClientPastVictoryPage`，在`pastSceneApplyingControl`内打开原生页；无原生书回退自绘。普通本地`(true,true)`仍拒绝。
- 客机Past换层加载期收到Warp会丢弃传送并复位`pastSceneApplyingControl`，避免标志残留误放行本机后续原生胜利/重启；outcome新增回归及具名反例。
- 四端夹具改为原生页ownership、原生页已发现、自绘隐藏/0卡；只做了夹具编译，未跑四端。

最终重跑：settlement256/0及10类负控、past_outcome32/0及2条Warp负控、past_scene484/0及28/8负控、hero1434/0及三组负控、clone327/0、revival41/0+12变异、ghost5组24负控、四端夹具0错。完整产品编译524源/0错/103警告；[证据](evidence-flow1134-20261116/verification.md)。仅源码/CLR/离线，未用WINDOW；Unity、实际Harmony安装、Steam、实机、四端运行均未验。`deathSummaryPagesSeen`只是发现计数，不证明只开一次；客机`LoadCharacterSelect`退出语义另票处理。
