# 网络教程入口与 CoopPast 归属政策复审

2026-11-22。只读审计，未修改源码/测试/仓库文档，未游戏、编译、测试、建票、改票、提交或推送。唯一新文件为本报告。未使用 WINDOW，N/T 不适用；本轮没有新增验收。

## 基线与读取边界

- 原库：`C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`。已核 cwd、Git 根与现行 AGENTS；父游戏目录无 AGENTS.md。命令均 PowerShell 7.6.5、`login:false`。
- fetch 后 `origin/main=6c814c9e64ff54890a5b0042e87c50e843d9f609`，compat332/wire255；实时最新提交和当前两摘要与此一致。原树已有 CodeGraph 配置/测试差异全部未触碰。
- 另核主代理集成分支 `fix/level-flow-audit-20261121=04c46675f795cb6e5f999b9c59890b4b73dfb7bd`（当时已含 compat333 协调与后续文档）。本报告涉及 FoyerGate/FoyerLobby/Floors/Menu/Restart/CoopPastDuel/BossFlagProgress 产品文件相对上述 main 无差异；Mod 的相关教程准入、敌人隔离、回厅分支不在其改动内。#1361 r3 未运行或宣称完成，本报告不重核终局协调验收。
- CodeGraph 优先读取 `HandleOutro`、`LoadCustomLevel`、`ToggleTutorialBlocker`、`SetStoryPastFlag`、`OnDepartedFoyer`、`ReturnToFoyer`、`RequestLobbyStart`、`OnEnemyEnabled`、`CoopPastDuelCompleteFinal` 调用关系；陈旧行号以现行源码为准，不修改索引。图对 RequestLobbyStart 返回零 caller，实际源码有 UI/tick 调用，不能将图的零结果当不可达证据。
- Gitea 实时读取开放票列表（42、不足一页）、全部3里程碑及最新提交；按 tutorial/CoopPast/Cultist/Foyer 搜索旧票，Foyer分页为50/50/0。重点读取 #12、#107、#115、#625、#699、#554、#1018、#1136、#793、#1072 正文及评论；#480仅作个人存档槽背景，不把大型历史矩阵当当前验收。#12评论21、#554评论21、#625评论5、#699评论4、#115/#107各2、#1136评论2、#1018/#1072各1、#793评论2；相关列表均不足50，按末页结束。

## 结论摘要

| 项目 | 本轮判定 | 是否已有无需另定政策的窄修根因 |
|---|---|---|
| 前厅未开局的主机独自进教程 | 现行源码放行；不会自动开始团队 run。未证必然异常或永久卡死；不等于网络教程已支持 | 仅“允许单端进教程”本身不是缺陷，不能据此禁止 |
| 前厅未开局的客机独自进教程 | 入口放行，但客户端敌人隔离仍生效，主机没有对应教程世界/死亡事件；正常教程战推进缺口有闭合源码链 | **有：本地教程模式与网络客机敌人权威不一致**。不能只放宽所有客机 AI 或把它误改成共享开局 |
| 已存在共享教程 run 的单端原生返回前厅 | 原生装载被有意放行，但 Mod run/descriptor没有沿该返回退休；留旧楼层与等待态的条件性根因明确 | **有：原生 ReturnToFoyer 与 Mod run 生命周期脱节**；当前自然共享教程入口未闭合，不冒已实机复现 |
| CoopPast真实断线/显式离房 | 既有名册/席位清理和决斗断线裁决可达；不能将“原生两人假设”直接定性为单端离场必崩 | 未证新的单端离场崩溃根因；完成奖励与断线结算必须分开 |
| CoopPast到达两旗 | #699已裁定并有实现，不能重新当无归属/无代码 | 不需要另授或重做 |
| CoopPast固定Cultist完成账 | 原writer被抑制而自定义终点混死亡/断线/双KO；旧#554附录已明确 NO_FAITHFUL_MINIMAL_HOOK_FOUND | 缺口真实，但**现有终点不足以直接补旗**，四端叙事归属与合法完成事实映射仍未定 |

## 一、教程入口为什么在网络前厅仍能进入

1. `src/EtgMultiplayerMenu.cs:1179` 网络前厅入口显式设置 `CurrentGameType=SINGLE_PLAYER`。这是每端本地拓扑，不代表没有远端连接。
2. `decompiled/Foyer.cs:190` 的 TutorialBlocker允许 Convict/Guide/Pilot/Soldier；只有原生 `COOP_2_PLAYER` 才把资格改为 false。结合上条，不能用原版“双人禁止教程”推导本 Mod 网络前厅一律不可进入。其他角色不因本轮审计获得教程资格。
3. `src/EtgMultiplayerFoyerGate.cs:29` 的 IsMainFoyerDoor排除 LoadsCustomLevel、LoadsCharacterSelect、ReturnToFoyerFromTutorial和southernDoor；`:35` 的 FoyerPartyDoorPrefix对这些门返回 true。教程不套正门集合门是已有明确行为，旧 `tests/FoyerGateRuntimeTests.cs:71` 也只确认 custom门不被误认为正门，不证明教程网络全流程。
4. 原 `decompiled/FoyerGungeonDoor.cs:28` 的 custom门拒绝条件是 `COOP_2_PLAYER`；非该拓扑的本机 PrimaryPlayer会进入 HandleLoading。`:78` 先隐藏UI、NoInput、走门/淡出；`:118` 才调用 DelayedLoadCustomLevel；`:127` 调用 OnDepartedFoyer。
5. `src/EtgMultiplayerFloors.cs:483/:497` 两处都在 `!sessionStarted` 时返回 true；它们不会因 hosting/HasManualPeer单独建立 run。原 `decompiled/Foyer.cs:639` 的 OnDepartedFoyer只清 IsFoyer/重开枪与外观，不调用 Mod StartSession。
6. `src/EtgMultiplayerFoyerLobby.cs:634/:722` 的正常 StartSession仍在真实前厅就绪、成员集合、物理集结和prepare/ACK/countdown之后。独自进入教程没有走这条链。原 `GameManager.LoadCustomLevel:1465/:1521` 正常加载tt_tutorial并将nextLevelIndex置0；`Floors.cs:555` 的同值描述符支持只说明**已开始的合法run可以描述教程目的地**，不补出上述前厅团队入口。

以上是源码条件推导。现行专题已经把前厅custom门识别为教程入口，本轮未重新解析资产中的具体门实例/LevelNameToLoad字段，不把条件表当真实资源或像素测试。

## 二、单端教程对现行状态的影响

### A. 主机进入，其他人仍在前厅

- `hosting=true、sessionStarted=false`不变；`hostFloorCounter`没有由 BeginHostFloor推进。主机原生教程敌人仍可运行，而世界广播在未开session时不能构成共享教程。
- `LocalFoyerReady`要求本机真实 `gm.IsFoyer`（FoyerLobby.cs:80），进入后变false，正常大厅tick不再开始run；未看到“单端教程自动成为团队第一层”的路径。
- 正常原生教程出口走 ReturnToFoyer，若此前没有run，返回前厅仍是未开局状态；后续正常StartSession会执行既有ResetCombatSession/ClearEnemies，不能仅因曾登记教程敌人就断言下一局ID账一定坏。
- 队伍连接未自动离房，其他人需要等主机回来才能正常集合。这是当前行为，不是已证崩溃。期间显示/跨场景同floor0姿态等尚无运行证据，不泛称完全安全。

### B. 客机进入，主机仍在前厅：明确的权威断链

- `src/EtgMultiplayerMod.cs:1181` 的 IsClient仅为 HasManualPeer，**不以sessionStarted为条件**。进教程并不取消对主机的连接，所以它依然是客机。
- `Mod.cs:2813/:2835` 的 OnEnemyEnabled对非伴侣/非已有特殊豁免的客机本地AIActor禁用行为/碰撞/renderer并流放；该分支没有 `sessionStarted` 条件。教程敌人并没有“单端私有教程”的准入特例。不要为修本路径把整个客机敌人隔离关闭。
- 主机此时没有开始或加载相同教程；未开run的世界广播不提供对应host spawn。`src/EtgMultiplayerNpcTutorial.cs:53` 的击败事件生产还明确要求 `manager.InTutorial && sessionStarted && !IsClient`。因此客机不会获得对应主机教程战/007完成事件，#1136的现有0x6D消费者不能救这条无主机生产的单端路径。
- **可以确定的是正常敌人战斗/战后FSM的来源缺失，不能称已观测崩溃或全部教程第一帧必死。** #1136只修共享run里007真HostileObject死亡→Wait For Fight End的enemyKilled，没有授予独立客机教程模式，也没有证明自然网络入口。
- 待实施选择要先明确教程是“允许本端私有并暂时脱离网络世界”还是“主机协调的团队教程”。目前未查到独立已接受的教程入口政策。不能自行永久禁教程、静默踢人、把客机进门升级成团队开局，或无范围地放行客机AI。

### C. 已开始run时，本地进门/单端返回的不同风险

- 活跃run的客机若走同一custom门，门动画/NoInput/UI隐藏/淡出先执行，直到DelayedLoadCustomLevel才被 `ClientDelayedFloorCustomGuard`记录待办并拒绝。无随后的host目的地时没有实际load完成来归还该门的原生输入；这与Ark“副作用之后晚拦截”的因果形式相同。**但正常前厅session未开始，本轮未证自然流程能在session=true前厅再次触发教程门**，故记条件性源码风险，不当已复现自然入口。
- 若教程已在共享run内合法加载，原教程出口 `FoyerGungeonDoor.cs:110`→`GameManager.cs:1356/:1377`，先置m_loadingLevel再ReturnToFoyer；ReturnToFoyer设IsReturningToFoyerWithPlayer并结束原GSM局。
- `Mod.cs:2418/:2425` 的 NativeBreachReturnSignal对此**有意**放行LoadNextLevel，不开始团队下一层。`Mod.cs:8408` 的TickNativeSessionExit却只认IsReturningToBreach，代码说明明确“IsReturningToFoyerWithPlayer不是离会”，所以不能把这条回厅改成保存退出踢房。
- 原ReturnToFoyer不调用 `src/EtgMultiplayerRestart.cs:197` 的EnterFoyerRestart。后者才执行旧run清理、RetireFoyerRecovery/RetireFoyerLobby、sessionStarted=false、floor/epoch复位并保持网络席位；原返回路径没有等价的Mod处理。
- 客机单端返回后仍留教程currentFloorDescriptor、myFloor和lastFollowedFloor；`Floors.cs:1568` 的已跟随分支不会因scene已不同就自动生成新合法目的地，`:1042` 的ExplicitFloorRecoveryReady因gm.IsFoyer/场景不符返回false并再次置pendingStartSeen。未出现把这当新大厅成功/新FloorReady的合法出口。主机若先单端返回，同样仍是sessionStarted=true，正常FoyerLobby被排除，不能正常开启下一run。
- 心跳/姿态仍沿 `Mod.cs:7993` 的TickSend发送，包楼层来自旧myFloor/hostFloorCounter（`:8096`）；这与真实leave的三连发+停发不同，不能靠PeerTimeout自动收口，也不能用纯ConnectedMask等价于“仍在教程”。
- **这是明确的原生回厅与Mod run生命周期脱节；仍须分清“本端退出教程”与“主机结束团队教程”的归属。** 普通原生ReturnToFoyer的通行和保连接裁定已有，修复方向应维持它，而非新增禁止/踢房策略。当前自然共享教程入口未证明，所以不升级为已实机FAILED。

### D. 不能混淆的真实离房

原生保存并退出 `IsReturningToBreach` 已有 TickNativeSessionExit→三连leave→唯一发送口停发→延后本地清理；主机HandlePeerLeaveRequest复用DropConnection并ReleaseDepartedSeat（`Session.cs:982/:1022`）。这条机制允许真正单端离会，旧#12的席位收缩/恢复证据保留。不能因为教程返回不走这条机制就说所有单端离开会把四人状态崩坏；教程ReturnToFoyer、保存退出、LEAVE MULTIPLAYER是不同动作。

## 三、CoopPast到达与完成的既有裁定

### 已接受的B38到达两旗，不重做

- 原 `decompiled/CoopPastController.cs:10/:121/:123/:124`：Start启动intro，先一yield，再写 `COOP_PAST_REACHED=100000`、`ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK=177000`，随后才访问两玩家/对白/PVP。到达事实不要求配对成功、至少两名网络连接、当前角色或冠军。
- #699正文与评论14038/14068/17861明确：**全队共享、回写在场各自原档**；原单yield，不绑开打/冠军，不授固定Cultist完成或额外Past统计。#699已随原PR707祖先组合合入并按源码口径关闭，2/4，实机/保存仍缺证。
- 当前 `CoopPastDuel.cs:104/:112` 主机在被抑制Start分支运行ShareCoopPastArrival，保一个yield后两次SetSharedBossFlag；正常原Intro路径的Mod.cs:1696 matcher仍捕获原writer。当前BossFlagProgress集合包含两旗，沿既有绑定/观众/ACK重试；晚加入不能因此追补旧到达事实。
- #699文档中的“Ark仍降级”是当时路线边界，已被#12评论4959与后续#1018/PR1023恢复合法Ark选路替代；**不据旧句子重新禁止fs_coop**。这不改变“到达不等于完成”的裁定。

### B39固定Cultist完成账：原事实明确，多端归属尚未完成裁定

- 原 `CoopPastController.cs:20/:25` 的真实玩家死亡选择胜者，`:33/:38`启动HandleOutro；两种胜负对白在`:79/:88`开始，结束后`:96`共同写 `PlayableCharacters.CoopCultist / KILLED_PAST=1000`，然后才freeze/credits/true,true开书。原条件不是“只有Cultist赢”，也不是“到达即授”，其写点又早于#1361关注的credits后开页终点。
- `decompiled/GameStatsManager.cs:480` 固定角色账写入session或该角色持久集合；`:504/:506`对Cultist另取本机SecondaryPlayer评估备用衣装副作用，`:512`有对象bool判断。网络本机single拓扑通常没有nativeSecondary，不能将它当远端Cultist，更不能为了授旗伪造Secondary。缺Secondary也不是该bool检查必然抛NullReference的证据。
- #625已接受四席玩法：逐场淘汰/观战、host唯一命中与胜者、双KO与零幸存无冠军，原因3结算；2/3、实机缺证。它不是完成奖励归属裁定。
- #554正文B39行及“B39证据不足附录”（正文约367段起），评论14111；#705专题相同移交明确：**NO_FAITHFUL_MINIMAL_HOOK_FOUND**。旧“个人”标签仍待定，不能解释为已经裁定当前角色/所有人/冠军记固定Cultist账。#699只解决B38，评论14068还明确“再审独立完成账”。
- 当前 `CoopPastDuel.cs:85/:131`抑制原Outro；`:396`的CompleteFinal和`:879`的RequestSettlement既接正常淘汰，也接WinnerOnDisconnect、双KO/无冠军。`:317`ResolveWinner则每场都可能执行，四人第一场尚非终局，也没有原胜负对白写点。`:841`PresentOutro只有现有淡出/朝向，不重放原作者对白/credits。因此“换到当前最终结算回调补一次flag”没有已裁合法完成依据。
- 当前src未见固定CoopCultist/KILLED_PAST替代writer。这个缺口是确定的，但不是能用两行无条件授旗解决的根因；**先需要#625层的正常最终死亡/退出结束与原叙事完成事实映射，再处理账归属**。不要把#1361 reason2授权/Driver.Completed直接推广到原因3决斗，后者不是原导演终点。
- 特别不能把现有 `SetStoryPastFlag`直接用作Cultist消费者：`BossFlagProgress.cs:168`的角色kind映射只列Pilot/Convict/Soldier/Guide，else为Robot；现行源码没有把CoopOutro接上该transpiler，因此不是正在发生的误授Robot，而是错误补接会引入的新问题。

## 四、CoopPast单端离开能否使状态崩坏

- 真离房后主机接收leave/超时清理连接，`CoopPastDuelConnectedMask`只纳本机玩家与有效连接（`:466`），host tick在`:184`检测变化；`:419`WinnerOnDisconnect淘汰离线对手，按仍存活人数换场或最终结算。0冠军有现有明确路径，不依赖原Secondary。#625旧runtime已覆盖断线组织，但不代本轮真实运行。
- 客机连接丢失的DropConnection明确ClearCoopPastDuel；显式本地会话清理经过ClearEnemies/同一决斗清理。玩家控制/render/collision/原相机对话锁按现有ClearCoopPastDuel归还，不能只看到锁字段就断言泄漏。
- 原教程式“保连接的单端ReturnToFoyer”若出现在fs_coop，同样不等价于leave；ConnectedMask未检查客户端实际scene。但是本轮未找到fs_coop中自然触发该教程返回门的源，**不借假设一扇不存在的门定性CoopPast自然单端退出必崩**。合法保存退出/LEAVE已有路径，不新增全局禁止。
- 完成账不写不是当前连接/FSM崩溃的证据。允许断线后正常产生原因3冠军/无冠军结果，也不证明断线幸存者或全体都可获得原固定Cultist完成账；这是本轮最重要的分界。

## 五、可交接的后续范围（本轮不实施、不建票）

1. 教程：根因链已足以组织独立源码/夹具验证——未开局client本地tt_tutorial→HasManualPeer仍真→原AIActor隔离→无host教程生产；以及共享教程原ReturnToFoyer→旧Mod run不退休。前者先确定私有教程/团队教程归属，后者保既有回厅通行与连接口径，不能通过禁止所有custom门或放宽所有客机敌人条件掩盖。
2. 教程边界至少分别记录未联网单机、连接但未开局host/client、原生COOP_2_PLAYER、活跃run、回厅与真实leave；入口资源/FSM若未绑定保持缺证。旧#1136只承接教程战完成，不扩大为入口全部通过。
3. CoopPast：维持#699已接受B38。B39继续沿#625/#554的原移交，不新开“按冠军授旗”票；若后续恢复合法完成事实，必须区分正常最后一场、非最后场、纯断线、双KO/无冠军及到达，固定角色、备用衣装副作用和在场账号资格单独核定。
4. 本报告只是源码/历史裁定审计，不标功能PASS；旧#107/#115原生/表现失败、#625 2/3、#699/#554 2/4及#12当前缺证原样保留。用户要求只读且只交TEMP报告，因此没有更新Issue勾选/正文或添加评论，没有新产品提交。
