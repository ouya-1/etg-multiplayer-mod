# 网络教程入口与 CoopPast 归属政策复审

2026-11-22。只读审计，未修改源码/测试/仓库文档，未游戏、编译、测试、建票、改票、提交或推送。唯一写入对象为本报告，含 PR1362 合入后的续核。未使用 WINDOW，N/T 不适用；本轮没有新增验收。

## 基线与读取边界

- 原库：`C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`。已核 cwd、Git 根与现行 AGENTS；父游戏目录无 AGENTS.md。命令均 PowerShell 7.6.5、`login:false`。
- 初查快照为 `origin/main=6c814c9e64ff54890a5b0042e87c50e843d9f609`，compat332/wire255，保留当时依据。续核已 fetch 并通过 API 确认 PR1362 为 closed/merged，合入 `873a34e58259f8c1993e914eb60ad773fdd79b77`，compat333/wire255；其后文档提交先到 `67be4a9e4e4649ac60c5874e552a118c827e238e`，收尾又核到主代理推进 `origin/main=1854af973aee1ecf9018150804ae37c19dcaecbf`，本地 HEAD 同值。原树已有 CodeGraph 配置/测试及未跟踪差异全部未触碰。
- 初查还读取过主代理集成分支 `fix/level-flow-audit-20261121=04c46675f795cb6e5f999b9c59890b4b73dfb7bd`。现直接比较初查 main 与最新 main：FoyerGate/FoyerLobby/Floors/Menu/Restart/CoopPastDuel/BossFlagProgress 无产品差异，Mod 仅插件版本 0.332.0→0.333.0；教程准入、敌人隔离、回厅分支未改。`873a34e5..1854af97` 的 src 无差异。#1361 已合入的验收由主代理台账负责，本审计未重跑或独立认证 r3。
- CodeGraph 优先读取 `HandleOutro`、`LoadCustomLevel`、`ToggleTutorialBlocker`、`SetStoryPastFlag`、`OnDepartedFoyer`、`ReturnToFoyer`、`RequestLobbyStart`、`OnEnemyEnabled`、`CoopPastDuelCompleteFinal` 调用关系；陈旧行号以现行源码为准，不修改索引。图对 RequestLobbyStart 返回零 caller，实际源码有 UI/tick 调用，不能将图的零结果当不可达证据。
- Gitea 初查开放票42，续核40（均不足一页），全部3里程碑及最新提交已读；按 tutorial/CoopPast/Cultist/Foyer 搜索旧票，Foyer分页为50/50/0。重点读取 #12、#107、#115、#625、#699、#554、#1018、#1136、#793、#1072 正文及评论；续核补读 #1096、#1106 与 #480 归属表/全部评论，不把大型历史矩阵当当前验收。#12评论21、#554评论21、#625评论5、#699评论4、#115/#107各2、#1136评论2、#1018/#1072各1、#793评论2、#1096评论1、#1106评论5、#480评论10；相关评论页均不足50，按末页结束。续核 tutorial 搜索16、Manfred 2、Manuel 6、TUTORIAL_COMPLETED 0，未发现独立教程完成归属裁定；不把检索零结果声称为全仓所有旧政策绝对不存在。

## 结论摘要

| 项目 | 本轮判定 | 是否已有无需另定政策的窄修根因 |
|---|---|---|
| 前厅未开局的主机独自进教程 | 现行源码放行；不会自动开始团队 run。未证必然异常或永久卡死；不等于网络教程已支持 | 仅“允许单端进教程”本身不是缺陷，不能据此禁止 |
| 前厅未开局的客机独自进教程 | 入口放行，但客户端敌人隔离仍生效，主机没有对应教程世界/死亡事件；正常教程战推进缺口有闭合源码链 | **有：本地教程模式与网络客机敌人权威不一致**。不能只放宽所有客机 AI 或把它误改成共享开局 |
| 已存在共享教程 run 的单端原生返回前厅 | 原生装载被有意放行，但 Mod run/descriptor没有沿该返回退休；留旧楼层与等待态的条件性根因明确 | **有：原生 ReturnToFoyer 与 Mod run 生命周期脱节**；当前自然共享教程入口未闭合，不冒已实机复现 |
| CoopPast真实断线/显式离房 | 既有名册/席位清理和决斗断线裁决可达；不能将“原生两人假设”直接定性为单端离场必崩 | 未证新的单端离场崩溃根因；完成奖励与断线结算必须分开 |
| CoopPast到达两旗 | #699已裁定并有实现，不能重新当无归属/无代码 | 不需要另授或重做 |
| CoopPast固定Cultist完成账 | 原writer被抑制而自定义终点混死亡/断线/双KO；旧#554附录已明确 NO_FAITHFUL_MINIMAL_HOOK_FOUND | 缺口真实，但**现有终点不足以直接补旗**，四端叙事归属与合法完成事实映射仍未定 |
| 教程完成旗、首次奖励资格与霸权币余额 | 原完成旗/首次奖励资格有 writer，但未找到网络归属裁定；霸权币余额则已有“实际拾取者本人”裁定 | 不把余额归属、Blockner旗或秘密房Manuel赠物外推成教程旗全队共享 |

## 一、教程入口为什么在网络前厅仍能进入

1. `src/EtgMultiplayerMenu.cs:1179` 网络前厅入口显式设置 `CurrentGameType=SINGLE_PLAYER`。这是每端本地拓扑，不代表没有远端连接。
2. `decompiled/Foyer.cs:190` 的 TutorialBlocker允许 Convict/Guide/Pilot/Soldier；只有原生 `COOP_2_PLAYER` 才把资格改为 false。结合上条，不能用原版“双人禁止教程”推导本 Mod 网络前厅一律不可进入。其他角色不因本轮审计获得教程资格。
3. `src/EtgMultiplayerFoyerGate.cs:29` 的 IsMainFoyerDoor排除 LoadsCustomLevel、LoadsCharacterSelect、ReturnToFoyerFromTutorial和southernDoor；`:35` 的 FoyerPartyDoorPrefix对这些门返回 true。教程不套正门集合门是已有明确行为，旧 `tests/FoyerGateRuntimeTests.cs:71` 也只确认 custom门不被误认为正门，不证明教程网络全流程。
4. 原 `decompiled/FoyerGungeonDoor.cs:28` 的 custom门拒绝条件是 `COOP_2_PLAYER`；非该拓扑的本机 PrimaryPlayer会进入 HandleLoading。`:78` 先隐藏UI、NoInput、走门/淡出；`:118` 才调用 DelayedLoadCustomLevel；`:127` 调用 OnDepartedFoyer。
5. `src/EtgMultiplayerFloors.cs:483/:497` 两处都在 `!sessionStarted` 时返回 true；它们不会因 hosting/HasManualPeer单独建立 run。原 `decompiled/Foyer.cs:639` 的 OnDepartedFoyer只清 IsFoyer/重开枪与外观，不调用 Mod StartSession。
6. `src/EtgMultiplayerFoyerLobby.cs:634/:722` 的正常 StartSession仍在真实前厅就绪、成员集合、物理集结和prepare/ACK/countdown之后。独自进入教程没有走这条链。原 `GameManager.LoadCustomLevel:1465/:1521` 正常加载tt_tutorial并将nextLevelIndex置0；`Floors.cs:555` 的同值描述符支持只说明**已开始的合法run可以描述教程目的地**，不补出上述前厅团队入口。

以上是源码条件推导。现行专题已经把前厅custom门识别为教程入口，本轮未重新解析资产中的具体门实例/LevelNameToLoad字段，不把条件表当真实资源或像素测试。

**旧票入口措辞的证据限度：** #1136正文曾称“Foyer四人路线可达，原生COOP限制由mod的共享Foyer门/SINGLE设置绕开”。当前 SINGLE 设置确实绕过原生两人资格限制，但教程 custom 门恰不经过共享正门集合/开局链。因此该句不足以证明自然四端教程入口；tt_tutorial索引支持也不足以补证。#1136已接受的007战后FSM修复与3/3限定源码/离线勾选仍保留，它对真实共享run有作用；本报告只收窄其入口前提，不改写原验收或否定已有消费者。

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

原生保存并退出 `IsReturningToBreach` 已有 TickNativeSessionExit→三连leave→唯一发送口停发→延后本地清理；主机HandlePeerLeaveRequest复用DropConnection并ReleaseDepartedSeat（`Session.cs:984/:1024`）。这条机制允许真正单端离会，旧#12的席位收缩/恢复证据保留。不能因为教程返回不走这条机制就说所有单端离开会把四人状态崩坏；教程ReturnToFoyer、保存退出、LEAVE MULTIPLAYER是不同动作。

### E. 教程相关归属：哪些已有裁定，哪些没有

| 对象 | 原生事实 / 当前产品 | 已有裁定及不能外推的边界 |
|---|---|---|
| 教程入口、单端回厅 | custom门不走共享正门；原生ReturnToFoyerWithPlayer有意放行并保网络连接 | 现有行为不等于已裁定私有教程或团队教程；本轮未查到禁止单端进入/回厅的政策，不能擅自封入口或踢房 |
| `TUTORIAL_COMPLETED=2001` | `AIActor.cs:2978/:2983` 的原 SetsFlagOnDeath writer；`GameStatsManager.cs:1279`触发本账号 BEAT_TUTORIAL 成就；不在 sharedBossFlags 集合 | 未查到四端授予裁定。#480 A05普通Boss明确不混教程，不能按一起打Boss就授所有人 |
| `TUTORIAL_RECEIVED_META_CURRENCY=2010` | `AIActor.cs:2978`先看本账号旧旗，首次则`:2980`写资格旗并`:2981`令additionalMetas=10，随后才写完成旗/产出掉落 | 这是本次原生首次产出资格，不是“已实际拾取10币”的事实，也未查到网络共享授予裁定；不能因名称含 RECEIVED 就预先给每账号记余额 |
| 实际霸权币余额 | `CurrencyPickup.cs:126/:131`只在实际拾取时加本账号 META_CURRENCY；`Currency.cs:646/:647/:693`保原生meta拾取，后置仅撤除同一枚世界物 | #480 A19明确**个人 / 回写各自存档，仅实际拾取者增长**；不能因为一起打Boss复制余额。这是已明确的余额政策，不等于教程首次产出旗已经裁定个人或共享 |
| `TUTORIAL_KILLED_MANFREDS_RIVAL=2002` | `BossFlagProgress.cs:16`已列入世界共享旗；#1106 actual base_mines Blockner真Boss死亡/最后骑士清场完成链，原HandleRewards供旗 | 已有共享旗与具名矿洞机制；不是 tt_tutorial Ser Manuel完成旗2001，不把枚举 Tutorial 前缀当同一归属 |
| 秘密房Manuel赠物 | #1096实际 `NPC_Monster_Manuel` / secret room注入，前置2003；名字含 Tutorial 的FSM并不把它变成教程Boss | #1096已明确**当前 TalkingPlayer领取者本人来源，领取后正常Drop分享**，3/3限定源码/离线；不提供教程入口、完成旗或首次奖励归属裁定 |

首次奖励还有明确时点区别：`AIActor.cs:3014`才传additionalMetas到HandleLootPinata；`:2582`教程普通Boss币量先归零，`:2586`再加additionalMetas，其后仍受原模式/玩家条件与`:2618`无伤倍量影响，`:2634`才SpawnCurrency。故“additionalMetas=10”不能简化为必然立刻到账10，更不能用授flag替代掉落/实际拾取。此处只核源码链，没有读取本次实际教程Boss prefab绑定，不声明资源配置或真实掉落已验。

结论是分别保留已裁的**霸权币个人余额、Blockner世界旗、秘密房本人赠物**；教程完成/首次产出旗及私有/团队入口仍是未查到裁定，不据邻项自行授予或禁止。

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
2. 教程边界至少分别记录未联网单机、连接但未开局host/client、原生COOP_2_PLAYER、活跃run、回厅与真实leave；入口资源/FSM若未绑定保持缺证。旧#1136只承接教程战完成，不扩大为入口全部通过。完成旗2001、首次产出旗2010与霸权币实际拾取分开：余额已有个人政策，但前两旗不可由A05/#1106/#1096推授。
3. CoopPast：维持#699已接受B38。B39继续沿#625/#554的原移交，不新开“按冠军授旗”票；若后续恢复合法完成事实，必须区分正常最后一场、非最后场、纯断线、双KO/无冠军及到达，固定角色、备用衣装副作用和在场账号资格单独核定。
4. 本报告只是源码/历史裁定审计，不标功能PASS；旧#107/#115原生/表现失败、#625 2/3、#699/#554 2/4及#12当前缺证原样保留。用户要求只读且只交TEMP报告，因此没有更新Issue勾选/正文或添加评论，没有新产品提交。

## 六、最小方案续核：个人退出还是团队教程（供一次用户决策）

2026-11-22续核仍只写本TEMP报告，未改产品/测试/仓库文档或Issue，未运行游戏/编译/测试、建票或提交。本轮读取CodeGraph进门/离会/开局调用关系，再以现行源码补图的陈旧行号；新增读取#1108正文/1评论、#793正文/2评论，#12相关正文与21评论。ASCII旧票检索save分页50/50/50/2、leave14、lobby27，未找到“进入教程自动离会”的已接受授权。执行期间主代理已合PR1364，收尾fetch为`origin/main=279ff0a545ffc91868f699b63091e80a87f172b6`，本地HEAD同值，compat334/wire255。相对前轮1854af97，FoyerGate/FoyerLobby/TeamEntry/SessionLeave/Menu无变化，Mod只版本变更；Floors改普通loader的Rush模式/现有匹配，不改变这里的教程进门、StartSession和离会结论。

### 1. 现行明确口径：有离会机制，不等于教程获离会授权

- **显式离会是彻底离开，不是保席暂停。** `Session.cs:1024/:1185`接客户端leave后移除连接、释放参与者/席位；回来是重新加入，不沿断线恢复保席。#1108明确有效换主机与F9停止也使用正式离会，但这是对应实际入口的授权，不是任何本地换场景都能自动套用。
- **主机离会会解散原房。** `TeamEntry.cs:150`通知所有已分配队友；`SessionLeave.cs:9`原host-left消费者清会话，并令处于网络前厅的队友回原主菜单。现有规则不包含“房主去私有教程、队友保留无主大厅”或自动选新房主，不能把这种行为藏在“暂退会”里。
- **原生保存退出与教程是不同动作。** `Mod.cs:8390/:8408`的规格B限原生`IsReturningToBreach`；同处明确`IsReturningToFoyerWithPlayer`不是离会。教程入口是`DelayedLoadCustomLevel(tt_tutorial)`，不置保存退出标志；教程出口是后者保连接返回标志。因此现有显式离会规则只授权离会后的处理，**没有自动授权把走教程门解释成退出/解散房间**。
- 暂时断开而保席、教程后自动重连/恢复原房，都不是现有显式离会合同；本最小方案不包含这些承诺，也不借超时假装正常退出。

### 2. 个人教程：技术上存在直接、较小的路径

**判断：源码层可行，但需用户明确把教程进门定义成离会动作。** 不需要放宽客机AI/NPC条件，也无需新网络协议或暂停/恢复状态机。

实际边界应在**原生已经承认本机PrimaryPlayer这次触发之后、HandleLoading第一次原生副作用之前**：`FoyerGungeonDoor.cs:28`过滤原生COOP与重复触发，`:43/:45`确认本机玩家并设m_triggered，`:46`调用HandleLoading；该协程`:80`才HideCoreUI/NoInput，`:118`才计划tt_tutorial装载。故可在教程这次HandleLoading协程创建入口退出网络后，原样继续原协程；不要在任意碰撞前缀提前退出，也不要到DelayedLoadCustomLevel才补清会话。

已有`LeaveNetworkSession(reason, true)`（`TeamEntry.cs:150`，#1108真实共用入口）正好**不跳原生场景、不启动另一个装载**：先沿既有NativeLeaveSendCount通知，复用ResetLocalSessionState及SteamSessionTeardown。它不同于`LeaveMultiplayerToMainMenu`（`Menu.cs:264`），后者设置重开网络菜单并LoadMainMenu，不能原封调用来进入教程。ResetLocalSessionState会清manualPeer/hosting/session、旧run/descriptor/队友/大厅输入，原生角色与门协程仍由原版继续；在教程创建敌人之前IsClient已经为false，因此原有敌人隔离不再作用，正常原生教程与本账号旗/掉落/拾取可继续。

这不是声明完整Unity门链或Steam投递已通过，只是已闭合的最小源码接点；沿既有退出发送/清理，不另造ACK、guard、lease或备用路径。范围仅**网络前厅、未开始共享run、原生实际tt_tutorial入口**，保持原版角色资格，不把普通custom门、教程返回门或活动run套进去。

明确用户可见结果：客机进门后退出原房并释放席位，其余队员保持原房；房主进门后解散原房，队友走既有host-left去向；进入者独立完成教程、原生回前厅仍是单机，**不自动回原队伍**。个人教程在退出后只走原本本账号writer，不需新设“全员教程旗/奖励”政策。

### 3. 团队教程：Begin/ready可复用，但不是现有入口自然适配

**判断：有复用基础，不能无修改或无需教程归属决策就直接称支持。** 现有tt_tutorial描述符、原生索引0、布局/加载/ready/Begin机制及#1136主机007真死亡消费者可继续使用；没有理由复制一套完整网络框架或全局放宽ready/NPC条件。

但至少三处正常链尚未接通：

1. **目的地与真实集合。** `FoyerGate.cs:29/:127`仅共享正门或已有Rush入口计算集合，教程custom门被排除；`FoyerLobby.cs:634/:816`只在全员真实前厅集合、prepare/ACK/countdown成立后提交。现行教程门不会创建团队出发事务。团队方案必须让教程入口成为具名集合/目的地，保原角色资格和现有提交条件，不把一人进门冒全员同意。
2. **开局初始化不能抢跑普通首层。** `Mod.cs:3658`的StartSession初始化新run后`:3706`设普通nextIndex1，`:3716`启动普通首层timer，`:3791`再LoadNextLevel。直接先StartSession再让教程门原跑会同时留下普通首层请求。需要使同一已提交开局事务采用主机原生tt_tutorial目的地，保run/冻结成员/seed/布局与合法ready/Begin；不是跳过StartSession或强置ready。`Floors.cs:776/:1131`可承接合法目的地与首层屏障，不负责替教程作归属决定。
3. **结束回厅保连接而退休run。** 教程原生ReturnToFoyer不走显式leave，现有合同应保持；需让团队完成的真实回厅退休该run/descriptor并回可再次开局的大厅，而不是客户端各自返回后保旧run。`Restart.cs:197`有保连接退休的现成状态处理参考，但其末尾QuickRestart不是教程原ReturnToFoyer的可直接替代，不能额外跳场景掩盖缺口。

此外不能把“可以复用Begin/ready”写成教程前段枪/门/FSM、角色资格、奖励与整段剧情已适配；缺证仍按具体机制处理，而不增设一串政策提问。本轮不将选择团队教程等同授权全队写2001/2010或复制meta余额，既有明确ownership继续保持，CoopPast B39也不并入此决定。

### 4. 唯一需要用户决定的事项

**网络前厅的教程究竟是个人原生内容，还是保连接的团队内容？** 给用户一次二选一，后果一并说明，不再把入口政策无限挂疑点：

- **A：个人教程（实现更小，建议）。** 确认“实际进教程门=主动离会”，客机退席、房主解散，保原生单机进入/完成/回厅，不自动重连；这次选择即给该入口所缺的明确授权。
- **B：团队教程。** 确认教程是主机协调、全员实际集合提交的共享目的地，保连接并在原生完成后协调回厅；沿已有开局/ready/Begin与作者流程做具名接线，不能仅单端放行。

这次决策只定教程模式与其上述既有离会/团队后果，不新授权授旗、扩角色资格、保留无主房间或禁止全部custom门。决定后技术接线由实现者自行收敛，无需用户再为普通实现细节逐条裁定。本轮尚未替用户选A/B，未编辑产品或建票。
