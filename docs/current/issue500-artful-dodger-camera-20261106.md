# Winchester射击房：独立镜头归属

更新：2026-11-07。refs #500 / #10 / #464 M22 / #14。产品基线 `2150b17d`，候选分支 `fix/500-artful-dodger-camera`，实际产品 `d732311f` 已正常topic推送并交 [PR503](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/503)（open/未合并、base=main）。本轮仅补镜头族只读矩阵，现役源另核 `origin/main=8437eb87`，未将新main合入本候选、未改产品或重跑旧测试；本专题不代表主线合入、原生验收或发行。

## 2026-11-11 主线整合检查

本轮基线PR741 `ede93740`；原PR503正常merge至独立候选`fb26d0f7`，再与#517/#558顺序整合为`0ab1c484`。协议244/0.244.0不改，保主线首领结算。此段是最新状态，下文为原历史，不改写旧失败或清理拒绝。

独立候选完整编译433源、0错误/73警告；真实TickRemoteRoomEvents/IsLivingLocalRoomOccupant模型38/0，现代基线`fa983545`同夹具38/7，均实际compile0，test分别0/1。七红仅相机调用计数，不把同一机制七种输入称七个缺陷。组合候选另完整编译435源/63PNG/18引用、0错误/73警告，并复验模型38/0。投影源码与独立受检候选无Git差异；组合阶段未重新运行旧基线。独立静态核验支持有限归属分流，不当原生镜头、minimap或像素验收。

原命令/超时/退出码及日志在`%TEMP%/etgm-triage-20261110/parallel-500-r1/`和`integrated-500-517-558-{build,models}-r1/`；内部模型结果为`%TEMP%/etgm500-10000000-0000-4000-8000-00000000000{1,2}/`与`etgm500-20000000-0000-4000-8000-000000000001/`。生成源/EXE、full scratch已自清，保日志/result和当前组合DLL。旧拒绝范围未动。

**当前进度：已勾 2/3（本轮 +0）**。按用户口径整合PR合入后关闭#500及重复原PR503，不补R1；未实机、部署、发行，未用WINDOW，N/T不适用。

## 大白话与本轮范围

队友在射击房里，你已经去了另一个房间。旧代码仍把队友踩中的区域事件在你的进程全部执行，射击房的镜头事件因此能把你的画面拉回射击场、隐藏你的小地图。问题不是“队友少看到一个特效”，而是“队友踩的区域不该指挥你的屏幕”。

选择 **C 各自独立**：每端本地角色决定自己的射击镜头；远端占区仍触发共享世界事件，但不触发本端的 `ArtfulDodgerCameraManipulator`。本票不改付款、临时枪、目标、奖励箱、成绩或存档，这些继续归 #10 / #464 M22。普通技术选择已经定好，不再询问方向。

## 镜头与视角族矩阵（20项）

本轮扩展原8格去重索引，反编译为事实，现役src锚点均指 `8437eb87`；未合入PR单列。C表示各端独立计算视图，A表示已有主机裁决的共同演出，不表示所有镜头都应逐帧相同。每进程的本地玩家/屏幕和远端展示体不能混为原版本地双人；出现 `PrimaryPlayer` 本身不是缺陷证据。此表不是全族终验或20项产品通过。

| ID | 机制／原版行为与单屏假设 | 现役src、具名票与判定 |
| --- | --- | --- |
| V01 | 普通跟随：不足两名本地玩家取本机，否则取活体均值；`decompiled/CameraController.cs:344` | C，`src/EtgMultiplayerMod.cs:5353`的MakeGhost剥除非tk2d逻辑，远端是展示体；原生单玩家路径自然作用于各端，不能把远端塞入 `AllPlayers` 或同步host常规机位。V10–12的演出接管不是普通跟随 |
| V02 | 鼠标偏移只在allowAimOffset且SINGLE_PLAYER时读本机鼠标，手柄偏移另有原条件；`decompiled/CameraController.cs:394` / `:439` | C，`src/EtgMultiplayerBackgroundInputGuard.cs:98` / `:110`已有失焦瞄准/偏移处理；按实际CurrentGameType走原条件，不把网络席位数当原生GameType、不重做或新增总镜头guard |
| V03 | 手柄封房时RoomLock、开房后FollowPlayer；`decompiled/CameraController.cs:502` / `:434`读本机CurrentRoom | C，`src/EtgMultiplayerRoomAdmission.cs:89`有本地入房封门路径；房间状态缺证沿#6/#21，不能把 `AssignBoundingPolygon:725` 空方法当已生效的几何约束 |
| V04 | zoom目标/当前值驱动本端Pixelator宏像素；`decompiled/CameraController.cs:267` / `:488` | C为普通视图，A演出另列；`src/EtgMultiplayerBosses.cs:928`明确只在入场分支写host两值，不是全程同步所有人的zoom |
| V05 | Bloodied Scarf长按落点受本人可视范围限制，blink用玩家位置override；`decompiled/PlayerController.cs:6983` / `:7246` / `:7484` | C，原生本机瞄准/镜头；#640/#647的poof实现不代镜头验收。该路径不置ManualControl，不能用来证明V11误接管 |
| V06 | NPC正常对话锁TalkingPlayer并平移本端镜头，结束归还；`decompiled/HutongGames.PlayMaker.Actions/BeginConversation.cs:71` / `:95`，`EndConversation.cs:49` | C，`src/EtgMultiplayerNpcConversationLocks.cs:72` / `:145`已有本端合法conversation接线；镜头/UI完整边界仍沿#10，不凭全局静态单例另造四人冲突 |
| V07 | 地图/任意点传送保存本人镜头相对位移，传送期取manual再还回；`decompiled/PlayerController.cs:3112` / `:3358` | C，`src/EtgMultiplayerMapTeleport.cs:193`只移动本进程玩家，ActiveEffects`:2691` / `:2851`只应用发起者位移；地图结果沿#6，非Boss manual与V11交叉仍缺正常可达证据 |
| V08 | Winchester区域Trigger不带玩家，LateUpdate改唯一镜头/zoom/minimap；`decompiled/ArtfulDodgerCameraManipulator.cs:28` / `:36` | C，#500/[PR503](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/503)已有4加1删实码，远端派发只排除Artful事件；本地进入/退出保持。2/3，R1未验；支付/枪/目标/成绩沿#10/#464 |
| V09 | Dragun入厅按本端PrimaryPlayer的y位置1→0.75缩放；`decompiled/DraGunRoomPlaceable.cs:60` | C，主机/客机各按本端PrimaryPlayer同房条件计算，不是遍历全部网络/本地玩家；`src/EtgMultiplayerBossAssembly.cs:82`有客机房初始化接线，#93/#95沿原票。离厅未还zoom是wiki也记载的原版问题，不冒称联机新增缺陷 |
| V10 | Boss入场停止跟随、manual平移、收尾恢复；`decompiled/GenericIntroDoer.cs:604` / `:800` | A共同演出、各端实际镜头独立应用；`src/EtgMultiplayerBossAssembly.cs:241` / `:481`全员集结，Bosses`:890` / `:921`只同房选running。已有#332，不以“镜头独立”为由删入场同步 |
| V11 | 墙魔战斗manual随墙推进；`decompiled/DemonWallController.cs:43` / `:224` | A同场演出，`src/EtgMultiplayerBosses.cs:597` / `:1785`实际包级manual与客机租约。#91已验有限墙魔范围；不把它外推成NPC、任意房间、所有manual来源均已验 |
| V12 | Boss击杀镜头锁本进程AllPlayers、追终弹/死亡身体；`decompiled/BossKillCam.cs:61` / `:216` | A沿已有有限死亡表现/镜头范围；`src/EtgMultiplayerBossDeathView.cs:103`按本机所在死亡房应用/清理，#84/#332保留，不让客机重新跑权威killcam；不将原生整段输入/免伤等副作用外推为已验 |
| V13 | GenericIntro战斗cameraFocus/roomPositionCameraFocus、LockToRoom、fusebomb瞄准限制；`decompiled/GenericIntroDoer.cs:370` / `:918` | C本机玩家与具名focus共同构图；现役Bosses机位/zoom接线不证明客机已有这些原生focus对象或限制。列#332既有表现范围待核，不新开“所有Boss镜头未实现”泛票 |
| V14 | 世界一次震屏按origin到本端屏幕中心距离衰减，波形随机；`decompiled/CameraController.cs:909`，AIAnimator`:957`，Exploder`:711` | C，各端震幅/随机轨迹不要求逐帧相同。`src/EtgMultiplayerEnemyVfx.cs:760`已有PlayVfx/OtherScreenShake重放；仅原Exploder末尾doScreenShake调用未在EnemyExplosionVisuals`:213`整方法回放。此具名爆炸路径缺口不等于所有VFX缺震屏，不是新规则 |
| V15 | 枪与持续震屏按原source配对停止，玩家枪×0.75、本地双人选项×0.3；`decompiled/Gun.cs:3540` / `:4795`，CameraController`:770` / `:809` / `:841` | C，本人武器反馈、每端原设置；不能把网络session硬当共屏COOP_2_PLAYER以改变数值。`src/EtgMultiplayerGunonDeathReplay.cs:381`已有一条具名持续震屏清理，不代#374全部枪/beam覆盖 |
| V16 | Rat迷宫跳接前后保存cp与镜头相对偏移；`decompiled/ResourcefulRatMazeSystemController.cs:192` / `:204` | C为视图；路线、同行玩家和房间选择是特殊路线族。只读源未证明新镜头冲突，沿#14路线覆盖，不据PrimaryPlayer关键词开票 |
| V17 | InfiniteMinecartZone按本机矿车循环并保持camera-cart偏移；`decompiled/InfiniteMinecartZone.cs:20` / `:37` | C为本端视图；`src/EtgMultiplayerMineCart.cs`已有四座/驾驶者规则，不证明这处资源绑定及循环全链。该组合保持缺证，不凭类名改共享矿车玩法 |
| V18 | Past对话/拳击/决斗等占唯一屏幕；`decompiled/PastCameraUtility.cs:5` / `:19`，PunchoutController`:116` | A共同场景由既有专项判定，#625/PR657、PR659、PR644等已有实码；不抢他会话场景/协议，不把本地锁存在当新空实现 |
| V19 | Gameplay视口参与敌人采点，而非控制玩家镜头；`decompiled/CameraController.cs:798`及原Viewport消费者 | C取目标玩家视口；`src/EtgMultiplayerEnemyViews.cs:69`上报、`:297`本端矩形、`:415`消费，#415/#421/#485等已有范围。它与V11的manual租约不是一件事 |
| V20 | Portal的FacewallCamera只画洞口；黑洞以本端WorldToViewportPoint算屏幕效果；`decompiled/PortalGunPortalController.cs:116`，BlackHoleDoer`:139` | C为本端渲染；前者不是MainCamera，后者不是权威世界坐标。当前矩阵未确认各特效通道完整性，留#14相关具名表现范围，不全局同步视口坐标 |

重点复核的是V08的实际归属修复、V10–12既有共同演出边界、V14–15本端震屏语义；V06–07与V11的交叉仍待证。主判定索引为A四项、C十六项（V04只把演出指向A项，不重复计数），B/D本族未新增；不是验收数量。复用已具名Issue/实码，不为凑3–6张新票把原本成立的机制改一遍。原8格中的个人Pause/图鉴、选枪、挑战揭示分别已有#419/PR427、#420/PR428、#459/PR463；时间/UI族继续持有，不在镜头族重复计数。

### 覆盖索引与未成证线索

- 本轮wiki.gg raw与API均403；改用Jina Reader实际200读取 [Co-op](https://enterthegungeon.wiki.gg/wiki/Co-op)、[Winchester_(NPC)](https://enterthegungeon.wiki.gg/wiki/Winchester_(NPC))、[Bosses](https://enterthegungeon.wiki.gg/wiki/Bosses)、[High_Dragun](https://enterthegungeon.wiki.gg/wiki/High_Dragun)、[Wallmonger](https://enterthegungeon.wiki.gg/wiki/Wallmonger)、[Bloodied_Scarf](https://enterthegungeon.wiki.gg/wiki/Bloodied_Scarf)。索引覆盖双人、射击场、Boss、走廊缩放、墙魔推进和blink；不把wiki当运行事实。
- 最初的 `Winchester` 页面是枪而非NPC，已换正确页面；`Rooms` 返回200但正文说页面不存在，不算已读到房间机制。BreezeWiki只回到加载壳，也不算正文证据。
- `BroadcastBossState:476`给各BossFrame写host同一机位，`:597`读取host非暂停manual；客机`:1795`只选本地房的frame。这证明来源未分类，不单独证明错误。主机普通NPC/地图传送确实置manual，但还需同一正常流程证明客机能同时保有合格BossFrame，不用测试强置状态凑反例。
- 已排除Scarf blink作manual例子；`HealthHaver.cs:304`的HasHealthBar明确排除SubbossBar，不能用未开场miniboss构造0x70接管；BossAssembly全员集结又排除“任意两人分房开Boss”的假设。没有证明所有逃脱/重入路径都安全，这部分保持未定，未新增来源guard、超时或协议字段。
- #91的墙魔已验与#95的0.66 zoom已验只沿原范围保留；不修改#332票面、不把未验证交叉写成FAIL，也不将一次关键字零命中说成“没有代码”。本轮#500仍 **2/3（本轮 +0）**，产品和S1/S2旧离线结果未变化，R1未执行；未用WINDOW，N/T不适用。
- V14爆炸路径缺调用已在#249追加静态发现并移交同步会话。#249原关闭范围只有默认爆炸声，不改其closed和旧验收；#368也未新判失败。同步会话后续选择具名子票与实际实现，本会话没有提交一张仅方案的震屏PR。
- 只读API侧车核对末次509张Issue、178张PR、3个里程碑，列表按id/number去重；镜头直接相关票读正文与全部评论，非全库评论穷举。主线程读#500评论时，超末页仍返回同两条，已停止自有只读循环；确认两条独立评论，不把重复响应计为新证据。无新运行副本/缓存或原始API落盘，旧清理拒绝不再处理。
- 独立STATIC文档复核有限接受；按意见明确V02原GameType条件、V09本端PrimaryPlayer、V12仅有限镜头/表现、V14仅Exploder末尾调用缺口。未采纳“网络通常不走SINGLE_PLAYER”这一无源码支持的推断，网络席位不等于本地GameType。此文档审查不是重新测试或新增产品验收。

## 八项判定依据

1. **原版行为**：wiki [Winchester_(NPC)](https://enterthegungeon.wiki.gg/wiki/Winchester_(NPC)?action=raw) 是射击游戏覆盖入口，本轮 Jina Reader 返回200。相机行为以只读反编译 Artful `Trigger:28` / `LateUpdate:36` 为准；wiki写四发四目标，不据此改变房参数或奖励。
2. **单人假设**：`RoomEventTriggerArea.Trigger:41` 只接收区域序号，不接触发玩家，原生单人/本地双人共享一块屏幕。网络四席独立探索时，共享世界触发和个人镜头不能继续共用这个归属。
3. **多人破坏点**：现役 `ObserveNetworkRooms:531` → `TickRemoteRoomEvents:547`；仅本地活人同房早退，远端身体命中格后旧 `:557` 整体 `area.Trigger(i)`。该方法 `RoomEventTriggerArea.cs:41` 逐个调用全部事件，Artful后续就写本端唯一镜头、小地图。
4. **候选代价**：A任一占区全端切射击场，需相机裁决/传输，拉走不在场玩家并隐藏其地图，无存档变化；C本地占区决定本地视图，不改协议/数值/UI结构/存档，旧端仍有旧归属错误，需安装新候选但不新加混版门；D多人禁用区域镜头，不需wire，却删掉原射击构图。只比较这三种，不另造个人镜头同步框架。
5. **推荐**：C只切开世界事件与本地镜头的责任；A影响无关玩家，D削弱原内容。独立审查已更正初始“纯同步”分类为 `OWNERSHIP-SPLIT / 新语义`，不是由主代理标签替代反驳。
6. **影响面**：仅 `src/EtgMultiplayerRooms.cs:557`，4行加入/1行删除，净增3行；实际语义是在既有函数内循环 `areas[i].events`，只跳 Artful 类型，其他事件保原顺序和原区域 `i`。协议151/版本0.151.0与报文布局不动；无helper、ThreadStatic、全局camera guard、try/catch、额外数据校验、数值或资源改动。
7. **静态判据**：只过滤单事件，不丢整个area；本地原生进入/释放保持，远端资格和函数后半清null敌、timed wave/clear/unseal完全不改。完整真实方法fake与全编译只证明这些有限源逻辑，不证明实际镜头像素。
8. **待实机**：正常双端各自进区/离区，在下述延迟reward窗口观察另一房玩家镜头/minimap不动，触发者仍原生缩放并在退出/完成归还。用真实动作与位置/手动控制/zoom/minimap观察，不强制Completed、传送或强杀；本轮不执行，R1保持未勾。

## 实际资产与可达反例

- UnityPy **1.25.4** 只读 `EtG_Data/StreamingAssets/Assets/shared_auto_001`：`WinchesterRoom_Joe_003`，25×22、93个placed object、roomEvents=0。
- placedObjects[0]以 `nonenemyBehaviour` 绑定 `ArtfulDodger_CameraPoint`，根只有Transform/Artful组件，`linkedTriggerAreaIDs=[0]`，实际 `OverrideZoomScale=0.75`，房内camera位置(17,11)、spawnChance=1、无instancePrerequisites。
- area0为40格完整矩形，x=5..8、y=7..16。placedObjects[84]也是同area link，但NPC根及四个子对象无 `IEventTriggerable`，按原 `AddGameObject:49` 不成为该区事件。本房静态已知可派发相机，**混合世界事件只作为fake回归，不冒称本房真实存在混合owner**；未穷举其它房/运行时动态加入。
- 正常路径：host先真实Activate射击房，发弹后离房；`ArtfulDodgerGunController.cs:67`销临时枪并开`:39`延迟reward，末发弹仍存活则最多等待5秒BraveTime；`ArtfulDodgerRoomController.cs:41`已激活camera，`:86`到reward才Completed。这段实际原生允许的窗口里remote仍占area0，而local已在另房，旧派发静态可达，不依赖未来小游戏同步或测试强改状态。
- 独立反驳排除了本地同房早退、BossAssemblyHolding、普通conversation相机门和失焦输入门；源链静态可达与资产绑定由不同只读审查者核实。尚无原生复现，不能写真实“已修复画面”。

轻量资产结果：`%TEMP%/etgm-artful-dodger-probe-20261106-a/artful-dodger-room-binding.json`。只提交文字结论，不提交probe/游戏资源/反编译体。

## 交付与验证

- 当前产品最小改动已明确单路径提交、安全检查、正常topic推送并核PR503 head一致；独立静审接受4行diff的有限S1范围，未发现真实可达的世界事件/顺序/继承或本地进入/归还缺陷，不为列表理论风险加guard。S1/S2仅STATIC＋fake，R1未验，票面本轮共+2，不计原生完成。
- 独立执行PR417工具 `c9be5d38`，先PlanOnly后full；两个入口真实exit0，389源/63PNG/18引用，full `ran=true/exit=0/terminal=EXITED/drained=true`，0错误/73警告，无RetainCandidate，scratch/DLL自清。Plan只核输入与编译规则，不冒称执行编译。
- Plan结果 `%TEMP%/etgm500-plan-b107343837a945098b50a21382c814c5/result.json`；full结果 `%TEMP%/etgm500-build-ffdcd5a48a954972a30c589485fa0bc9/result.json`。主代理已回读实际cases/inputs/fixture字段，两根仅留result.json。执行者实测PS7 7.6.5、主代理7.6.9，均显式固定pwsh.exe/no-profile。
- 定向测试编写与命令执行分离；同一完整真实Tick/IsLiving方法夹具 **38项旧7失败→新0**，两轮compileExit=0，旧testExit=1/runnerExit=1、新testExit=0/runnerExit=0，不是把编译失败或工具拒绝当红例。R1未执行。未启动/停止游戏或Steam，未执行Unity/Wwise/游戏方法体，未部署、发行、写存档、改规则、推main或合并。
- 初版runner把SourceRevision也要求已有新camera guard，旧基线会在编译前拒绝；第二版又同时编译已含fixture的combined和fixture，并缺原area.Trigger替身。主审均在执行前发现并修正，**没有跑、不记产品baseline失败**。最终取消产品形状门，完整提取实际Tick/IsLiving方法，只编译combined；fake用global IEventTriggerable、HashSet/List和原area fanout，镜头只记Trigger调用，mixed世界事件保顺序/index。
- 定向输入采用实际40格矩形和合法slot2/3，另核同房活人早退、倒地/ghost/dead非早退、无/空body或areas、非命中、清null敌、timed waves及正常unseal。镜头类型/世界事件fake不执行LateUpdate或游戏方法体，本地镜头原生进入/退出仅静态核验，测试不冒像素通过。
- 旧7项失败分别为camera-only、mixed exact/derived、多area、local downed/ghost/dead的镜头Trigger录数，均是同一归属缺陷的不同输入，不是七个新bug；世界事件顺序/原非零index及清房条件正控均保留通过。初版尚未执行的工具错误与真实旧红分开记录。
- 旧结果 `%TEMP%/etgm500-914963f08a8746888bc2f7955e63def9/result.json`；新结果 `%TEMP%/etgm500-a7919aec2ca04906a6cc879817a1ad5b/result.json`。命令 `pwsh.exe -NoProfile -File tests/test_artful_dodger_room_events.ps1 -SourceDirectory <etgm-500-audit仓库根> -OutputDirectory <fresh etgm500-GUID>`；旧轮仅多 `-SourceRevision 2150b17d`，**SourceDirectory不是src**。两轮同步csc/EXE均完成、cleanupConsumers=0、executionError/cleanupError=null，提取源/EXE自清，仅保result/compile.log/test.log，主代理已回读。
- 第三独立只读审查者接受38项及runner的有限STATIC范围，复核源提取、真实fake契约、旧红不是编译失败、世界/unseal正控和两轮清理。实际两轮由独立执行者运行；主审和静审只读结果，没借静审冒称重新执行，也不要求罕见防御框架。
- **未用WINDOW**；没有双端采样窗口，N/T与采样间隔不适用。

## 清理边界

原实现轮的两个新稀疏树在checkout前排除local/assets/build/decompiled；不复制主树在办文件、不改旧local准入或旁路prune。当时保留候选树供开放PR审查；测试树是两份测试的重复工作副本，最终仅候选tests版本实际执行。原测试/构建均用独占fresh TEMP，提取源/EXE/scratch/DLL自清，保轻量结果，不回头清旧目录。

资产worker两次清理调用均在执行前被策略拒绝，未删除；探针、中间JSON和最小结果仍留，记 `BLOCKED_BY_POLICY`，不改方式重试。此前#493及更旧清理拒绝不再触碰，不将未删包装成全部清空，不统计回收量。

原实现轮回收自有重复测试树 `../etgm-500-tests` 与API payload目录 `%TEMP%/etgm-artful-api-ce88c713be84475497a4ad2e1a26b2d0` 的整条命令又在 `CreateProcess` 前被策略拒绝，**核验与删除均未执行**，两项保留 `BLOCKED_BY_POLICY`，不改方式重试。重复测试树内两份未跟踪旧测试不是继续运行入口，最终已验/已推版本在本候选tests；API payload仅为已回读的票面/PR输入。当时另留 `../etgm-500-audit` 供PR503审查，不将这三个树/目录作为永久证据。此前fake/PR417自清真实完成分开记，功能2/3与原生未验不变。

2026-11-07只读接续没有新运行副本/原始API文件，源码和两份文档均由原topic供PR审查，不再依赖旧源码树常驻。收尾只对 `../etgm-500-audit` 核绝对路径、祖先重解析点、净树、远端提交及消费者后执行正常 `git worktree remove`，实际结果写Issue；旧测试树/API拒绝对象不碰。需要后续原生验证时按当时的有效候选重建输入，不能凭删除后的旧产物声称重跑。
