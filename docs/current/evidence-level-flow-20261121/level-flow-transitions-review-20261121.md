# 普通、隐藏楼层入口/出口与主客换层独立静态审计

日期：2026-11-21。结论：发现 **2 项高置信源码缺陷**；普通电梯、Boss Rush 表、隐藏层游标、鼠迷宫、纹章献祭及故障箱布局已有专门实现，不能重新报成“尚无同步”。本文不代表实机、测试、全流程或 #12 验收通过。

## 1. 实际输入、操作与边界

- 审计原树：`C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`。开场及收尾 `HEAD`、本地 `origin/main` 都是 `ecca64756d3418e2242fcdb7df528c2525ec7d9b`；`git diff --name-only -- src` 无输出。
- 使用 `C:/Program Files/PowerShell/7/pwsh.exe`，`login:false`；实际 PowerShell 7.6.5。核过从盘根至仓库的祖先 AGENTS：游戏目录及其上级均不存在，仓库根 AGENTS 已读；`src`、`decompiled`、`docs/current` 下未找到更深 AGENTS。TEMP 祖先未发现额外 AGENTS；主代理独立树根 AGENTS 也已读。
- 工作区既有修改为 `codegraph.json`、四个已跟踪 tests 文件及既有未跟踪 tests/docs 目录；未编辑、暂存或执行它们。未 fetch/pull 改动本轮指定树，也不声称重新核过远端分支。主代理独立树 `C:/Users/admin/AppData/Local/Temp/etgm-level-flow-audit-20261121` 未写入。
- 先调用原树 CodeGraph `query/explore/node --help`，再实际 `explore`、`query`、`node -f` 定位 Floors、BossRushFloors、HiddenFloorEntry、Exits、CrestOffering、RatTrapdoor、TeleporterPrototype、Clone；随后用 `rg` 与带行号的定向文件读取补齐调用链。CodeGraph 对 `FloorModes` 无结果，当前 src 也无该名称文件/符号；模式职责实际分布在 `BossRushRoutes.cs`、`EtgMultiplayerFoyerBossRush.cs`、`EtgMultiplayerBossRushFloors.cs`、`EtgMultiplayerRainbowMode.cs` 等，未把不存在的命名当缺实现。
- 对照 `docs/current/game-route-branches-20261115.md`，但其资产结论仅作为已有输入。本轮未重新读取游戏 bundles；发现与当前 decompiled 不符的部分列在第 6 节。
- 用户补充后，通过 `python -I -B -X utf8 tools/gitea_api.py GET` 读取 #12 正文及评论；未写 Gitea。按 `limit=50&page=1/2/3` 查询。第 1 页 21 条，正文元数据 `comments=21`；第 2、3 页重复返回完全相同的 21 个 ID，没有新增 ID，接口未按 page 返回空尾页。21 个唯一评论正文已分三批读全，未以截断输出代替读取。
- 全部唯一评论 ID：291、297、315、317、321、333、337、345、348、352、358、366、374、3129、3996、4053、4520、4959、5272、10291、21026。开放 39 Issue、无 open PR、3 里程碑沿用主代理已核事实，本工作者未重复核查或冒称独核。
- 未构建、未运行测试或游戏、未部署、未建 Issue/PR、未提交。唯一写入为本 TEMP 报告。未使用 WINDOW；无采样间隔、N/T 或双端时序结果。

## 2. #12 对本审计的约束

票名为“同步组：合法就绪与真实换层（floor-readiness）”，当前 open，正文最近复核保留 `当前进度：已勾 0/0（本轮 +0）`。本轮不改票面，0/0 也不是功能完成分母。

- 正文要求合法 readiness、真实原生操作，以及断流/重启/重连/丢包和换层的组合时序；不能靠强制 ready、强开门、传送或测试注入证明接受。
- 评论 358/374 的 193 项等是当时离线席位生命周期证据；保留其接受范围。本次既未重跑，也没有据此给当前候选新增通过项。
- 评论 4520 的 F1–F6 还包括全量布局与合法控制、真实入口/出口、旧层小地图退役、秘密房揭示前 UI、不把中途加入/断线混入正常格，以及短两层入口未接线前不称可执行。本报告覆盖路线源码，**未覆盖小地图像素/秘密 UI/旧包重放与真实网络组合**。
- 评论 4959 已确定主机原生 Ark 资格和选择决定唯一目的地，不能无条件提前胜利；“等待产品决定”已经失效。当前 `EtgMultiplayerFloors.cs:396` 在 END_TIMES 中允许合法主机 `BeginArkScene` 后继续原生交互，已不是旧无条件 RequestVictorySettlement。本轮只核这条楼层入口边界，最终胜利页消费者和原生终局生产者留给其它审计者。
- 评论 10291 记录 followLoadTimer 一值两用设计债；当前 `FloorWindowState.Decay/Complete/PoseGate`（`EtgMultiplayerFloors.cs:18`、`:27`、`:37`）已有对应修复。本轮没有实际失败理由要求为了这项债务重写屏障。
- 评论 21026 明确换层/Ark 误判已有修复，但合法进入、断流、重连和跨接力尚未整体闭合。2026-11-11 用户规则及本轮只读指令优先于旧评论的重试次数、实机排期、哈希/容量回执和“终验才能关功能票”等规则；不复活旧恢复计划，不行政关闭 #12 总表。

## 3. 公共换层链及矩阵记号

矩阵中的 **D** 指已读到的共享链，并不表示跑通：主机 `LoadNextLevelHook`（`src/EtgMultiplayerMod.cs:2425`）或 `LoadCustomLevelHook`（`src/EtgMultiplayerFloors.cs:497`）描述目的地；必要时通过 `TryBeginHostCheckpoint`/`CompleteCheckpointBarrier`（`src/EtgMultiplayerCheckpointTransfer.cs:224`、`:437`），再 `BeginHostFloor`（`Floors.cs:776`）。描述符含 scene、nextIndex、seed、generation、BossRush/Shortcut/Past 标志及鼠解法（`:269`、`:808`）。

客机 `AcceptFloorDescriptor`（`Floors.cs:841`）收新世代，`TickExplicitFloor`（`:1491`）等主机生成快照后，设置游标并经 `InvokeNativeFloorDestination`（`BossRushFloors.cs:78`）加载。`NativeFloorReady`（`Floors.cs:1018`）要求真实场景/模式/游标、玩家房间、非坠落及可接受输入；`ExplicitFloorRecoveryReady`（`:1042`）还包含布局与鼠迷宫基线。随后才发 FloorReady（`:1597`）。本轮未证实真实运行时这些条件能全部达成。

**E** 指电梯团队门禁：`src/EtgMultiplayerExits.cs:72` 拒绝客机本地出发，`:103` 及 `:281` 按在线存活席位位置裁定，`:302` 轮询已到站电梯。不是单靠原生 AllPlayers，也不是所有隐藏坑都使用 E。

**L** 指主机实际房图导入：`src/EtgMultiplayerDungeonLayout.cs:24`、`:56`、`:89` 捕获/回放 GenerateDungeonLayoutDeferred 的结果，`:377` 加载主机 flow 引用资源。不能把系统简化为“仅同步种子”。

下表“已有链”仅表示源码路径已覆盖；“缺证”表示本轮未验证相应可达配置或端到端行为。

## 4. 路线覆盖矩阵

| 路线 | 入口 / 门槛 | 主机执行 | 客机跟随 | 出口 / 判定 |
|---|---|---|---|---|
| Breach → Keep | 前厅主门、队伍准备与集合 | `FoyerGate.cs:93` → Lobby prepare/commit（`FoyerLobby.cs:634`、`:816`）→ StartSession | 首层描述符、L、首层成员屏障 | 首层 nextIndex=2；已有链，真实开局缺证 |
| Keep → Gungeon Proper | Boss 后出口电梯，全员 E | 原生 `ElevatorDepartureController.cs:287` → DelayedLoadNextLevel → D | D/L，scene=tt5、nextIndex=3 | 继续 Mines；已有链 |
| Gungeon Proper → Mines | 同上 | E → D | tt_mines、nextIndex=4 | 继续 Hollow；已有链 |
| Mines → Hollow | 同上 | E → D | tt_catacombs、nextIndex=5 | 继续 Forge；已有链 |
| Hollow → Forge | 同上 | E → D | tt_forge、nextIndex=6 | Forge 专用出口，不能再当普通电梯；已有链 |
| Keep → Oubliette | 壁炉浇灭/交互开秘密房，两把普通锁；坑解锁后可落下 | Fireplace 请求/状态（`EtgMultiplayerFireplace.cs:40`）及 NORMAL 锁同步；主机特殊坑 → tt_sewer | D 保留主机 nextIndex=2；客机自己的特殊坑被过滤 | Oubliette → tt5；**缺陷 F1**；飞行悬停/Interact 仅主机选层 |
| Oubliette → Gungeon Proper | 正常出口电梯 | E → DelayedLoadNextLevel | D/L，tt5、nextIndex=3 | 不按“1.5+1”推层；已有链 |
| Gungeon Proper → Abbey | 有未受损纹章，接受献祭，石棺滑开，再站台阶超过 0.5 秒且非翻滚 | `CrestConversation.cs:170` → `CrestOffering.cs:238` 提交献祭 → 原生 Open；主机台阶触发 custom tt_cathedral | 全队实际献祭和开门状态同步（`CrestState.cs:256`）；客机台阶在副作用前拒绝（`CrestConversation.cs:82`），随后 D | nextIndex 保留3；已有修复；不再报“只有主机能献纹章” |
| Abbey → Mines | 正常出口电梯 | E → D | tt_mines、nextIndex=4 | 已有链 |
| Mines 表面活板门 → 鼠入口地下房簇 | BLACKSMITH_BULLET_COMPLETE、揭土至可用、普通钥匙开锁 | `ResourcefulRatMinesHiddenTrapdoor.Open` 生成矿车房及两个秘密房，设置 targetPitfallRoom | `RatTrapdoor.cs:80`、`RatTrapdoorState.cs:131` 同步揭土与房簇原点；同层落坑原生 Warp | **这是同层前置段，不是直接 ss_resourcefulrat**；不属于 F1 的跨层目标过滤 |
| 鼠地下第二秘密房 → Rat's Lair | MinesGrate 的 RESOURCEFUL_RAT 锁，消耗咬痕钥匙 SpecialKeyItem | 主机本地解锁后特殊坑 → ss_resourcefulrat | D 带6步解法；特殊锁当前各端本地，客机坑过滤 | **F2**（锁不共享）及 **F1**（客机特殊坑伤害）；不是“普通钥匙即可进入鼠层” |
| Oubliette 的 SewersRatExit → Rat's Lair | 既有文档定位到入口资产及咬痕锁；本轮未重核实际 flow 放置概率/可达性 | 若生成，走相同 SecretFloor → custom 路由 | D 带6步解法；同 F1/F2 | 出口仍显式 Hollow/Forge；入口资产存在不等于本轮证明通常会生成 |
| 鼠迷宫成功 → Boss 前厅 | 按主机六步解法走对；原生方向、房间、InExitCell 判断 | `RatMazeInput.cs:57` 选主/客驾驶者；主机运行原生 Update/Continuance/Victory | `RatMaze.cs:140` 应用步骤/错误数/房间/落点；客机不独立开奖 | 同层推进；已有客机带路/主机倒地选择实现，实机缺证 |
| 鼠迷宫失败 → FailRoom 电梯 | 原生错误计数达到分支条件，再离开中央房 | 原生 HandleFailure（`ResourcefulRatMazeSystemController.cs:297`）经输入/落点替换 | RatMaze 状态与 Warp 回放 | 失败房电梯走 E/D；其具体资产目标本轮未重读，不能凭名字硬填 |
| 鼠层 → Hollow | Rat Exit Catacombs；E | override32 → DelayedLoadCustomLevel(tt_catacombs)，原生 `ElevatorDepartureController.cs:319` | D，nextIndex=5 | 之后 Forge；RESOURCEFUL_RAT override 下不写普通层中途存档 |
| 鼠层 → Forge | Rat Exit Forge；E | override64 → DelayedLoadCustomLevel(tt_forge) | D，nextIndex=6 | 之后 Forge 专用出口；双出口不会由客机自己的游标选错 |
| 鼠奖励门 → 小龙支路 | RAT_REWARD 锁；消耗 ResourcefulRatKeys | 当前本地原生 Interact | 未找到此锁模式的状态同步，通用锁收发明确拒绝 | **F2 同根扩展**；小龙救出至强化龙战斗未审，不声称该全链已证 |
| Hollow → R&G | 特殊卖货台生成门槛含 Mastery；累计卖≥3件且含Master Round，坑打开 | 主机实际卖货；`SellPresentation.cs:241` 发布开坑阶段；原生 Fall 选择 tt_nakatomi | 开坑状态含 fallingPrevented；D 保留nextIndex=5；客机自行落坑过滤 | **F1**；卖货开坑已有同步，不能报“无 R&G 入口” |
| R&G 消防梯 → 直升机房 | 原生 UsableBasicWarp.IsHelicopterLadder | `UsableBasicWarp.cs:65` 同层 Warp 到 Boss 房 | 本地原生 Warp 与常规位置/房间同步；无新楼层描述符 | 同层路线，团队集合和战斗入场实际行为缺证 |
| R&G → Forge | 击败直升机后地面坑/飞行强制坠落 | 原生 `HelicopterDeathController.cs:102` 设置 tt_forge → PlayerController.PitRespawn → D | 直升机客机走专用表现回放（`HelicopterDeath.cs:317`），不直接重跑换层导演；D 接管楼层 | nextIndex=6；主机自然出口有链，客机地板/落坑表现缺证 |
| Forge → End Times | 龙后桥、虚空之幕；仍是同层 | 原生 BulletVeil/Warp 激活 End Times | PastScene 已有场景镜像；本轮只核楼层边界 | 不生成新的 FloorDescriptor；桥/帷幕跨端完整触发不在本轮验收 |
| End Times → Bullet Hell（黑洞） | 四核心Past完成；Gunslinger/随机枪附加资格；首次触发或已激活洞靠近 | `HellDragZoneController.cs:30`、`:123` → DelayedLoadNextLevel | `HiddenFloorEntry.cs:27` 在客机抓取前拦住；D scene=tt_bullethell、nextIndex=7 | 最终 Boss/胜利生产者不审；黑洞显示与双方档位差异未验 |
| End Times → Bullet Hell（Ark裂缝） | 主机原生准星与资格 | 原生选择 custom tt_bullethell，D | 主机唯一选择；D | 只核目的地边界；Clockhair/终局不审 |
| End Times → Gunslinger Past | Ark 主机故事资格/角色条件 | pastMode 中 Gunslinger 位 + custom tt_bullethell | D 同步pastMode/arkReset；仍是合法主线场景，nextIndex=7 | 双Lich及解锁结局交另一代理 |
| End Times → 7个Past | fs_pilot/convict/soldier/guide/robot/bullet/coop；原生角色资格 | 主机 Ark，`Floors.cs:433` 记重置；custom load | D 的 pastMode/arkReset；fs_*不伪造主线游标 | Past内部/终局不审；只证明入口/加载表达已存在 |
| Breach → 四条 Shortcut | 电梯已解锁档位；主机选择，在线队伍集合 | `FoyerBossRush.cs:107`；原生 TriggerShortcut 设置1..4、首次层标志 | D 同步shortcutFloor/firstShortcutFloor，`BossRushFloors.cs:83`设置模式 | 分别直达tt5/tt_mines/tt_catacombs/tt_forge；后续按正常出口 |
| Boss Rush 5层 | 前厅解锁/支付和集合 | Castle→Gungeon→Mines→Hollow→Forge；每次原生 InstantLoadBossRushFloor → LoadCustomFlowForDebug | `BossRushRoutes.cs:9`、`:19`、`:33` 与 `BossRushFloors.cs:17` 对应真实 flow/prefab，D后专用loader | 各层间 E；最后终局不审；未发现表的下标偏移 |
| Super Boss Rush 8层 | 前厅Super档位资格与集合 | Castle→Sewer→Gungeon→Abbey→Mines→Hollow→Forge→BulletHell | 同表mode=3，nextIndex是Rush游标，不当普通层游标 | 各已定义目的地有链；Forge→Hell触发及最终终局由生产者审计，不以路由表代替触发证据 |
| 故障箱：Castle/Gungeon/Mines → 下一主线层故障布局 | 普通随机条件见文档，或ForceGlitch；主机开箱 | Chest 设置InjectedFlowPath，再 **LoadNextLevel** | D决定下一主线场景，L传主机故障房图；客机不直接跑Chest.Open换层 | 故障房出口接下一个游标；已有链；文档“同层重生成”有误，见D1 |
| 原型传送：下一层 | item449抽到Next，排除Forge/Hell | 本地主机原生；客机使用经主机判结果（`ActiveEffects.cs:2088`）→ D | 全队D | 当前层正常游标推进；无证据支持按用户位置独立分层 |
| 原型传送：眼房 | 抽到Eye且非战斗 | AddRuntimeRoom 24×24；`TeleporterEye.cs:22`记运行时房间事件 | 运行时房间回放与使用者Warp，非换层 | 眼房回程细节未深入，保留缺证 |
| 原型传送：特殊房/Boss前厅/普通随机房 | 同一次随机的else-if，受CompletelyPreventLeaving限制 | `TeleporterPrototype.cs:102` 按原生次序选房 | 结果给使用者；常规位置/房间同步 | 同层；普通传送/伤害效果未做全面道具审计 |
| 原型传送：Sewer/Abbey | 有源码分支，但现文档资产阈值Boss 0.17先覆盖Hidden 0.13 | 如非现配置才可能到custom load | 代码有D路径 | **现配置不可达，不作为缺少隐藏入口的产品缺陷** |
| Tutorial进入/离开 | 前厅教程门；原生COOP_2_PLAYER拒绝；出口ReturnToFoyer | custom tt_tutorial将nextIndex置0；原生返回前厅 | D有tutorial=0处理；但前厅未开始会话时教程门不经过团队StartSession | 网络教程入口可达/队伍语义缺证，不能以原生co-op限制直接断言此Mod不可达 |
| Cryo保存退出 | 电梯/纹章/秘密坑/黑洞的cryo模式 | 原生DoMidgameSave→DelayedLoadCharacterSelect | 有意保留个人离场路径；`Mod.cs:2418`识别原生回Breach，不当下一层 | 本地保存退出≠全队换层/全队存档；跨端继续未验 |
| Continue：普通/隐藏/Past | 本地中途存档 | `GameManager.cs:1606`按tileset分派；正常索引由GetTargetLevelIndexFromSavedTileset设置 | 会话中的D可跟随；网络HostContinuation另有保存上下文 | 本地Continue准入与网络续局不能合称已完成；#7组合范围未审 |
| Clone → 本局起点 | 原生Clone死亡条件；Shortcut加原起始档位 | `Clone.cs:24`选实际持有者；主机设置游标，BossRush/Super走专用分支 | `cloneSlot`使各端准备同次Clone，客机不独立改游标或再次装载 | 路由已有修复；完整死亡/库存生命周期本轮不验 |
| QuickRestart | 协调重开；普通/Shortcut/BossRush分派 | `Restart.cs:245`原生QuickRestart | restart描述符与原生重开 | 原生Super重开按钮限制及终局发起者不审；不推断支持任意跨模式接力 |

模式补充：Rainbow 的取值经 `EtgMultiplayerRainbowMode.cs:10`/`:22` 从主机描述符读取，仍保留原生对FOYER/TUTORIAL/PAST的排除；Challenge另有房间通道（`EtgMultiplayerChallengeRoomTransport.cs:66`）。Turbo、Blessed以及Paradox资格会改变路线门槛，但本次没有审完它们的整套跨端状态/恢复/效果；不是额外楼层，也不能据FloorDescriptor存在宣称全部模式已验收。

## 5. 高置信缺陷

### F1 / P2：客机合法特殊坑被降成普通伤害坑

**代码锚点**：`src/EtgMultiplayerHiddenFloorEntry.cs:41`，重点 `:53`–`:57`（过滤函数）；`decompiled/PlayerController.cs:5651`、`:5659`、`:5952`、`:6063`、`:6072`；`src/EtgMultiplayerVitals.cs:178`、`src/EtgMultiplayerCombat.cs:323`。

**可达触发链**：会话中的存活客机先走入已经正常打开的 Sewer 或 R&G 跨层坑，主机尚未进入/发出下一层描述符。SecretFloor.HandleTriggerEntered把目的地写入LevelToLoadOnPitfall（`decompiled/SecretFloorInteractableController.cs:189`）；Hollow商店坑则由Fall自身写tt_nakatomi。Transpiler在Fall每个该字段的ldfld后调用过滤器，将除midgamesave之外的字符串变成空。于是`:5659`缓存为空，PitRespawn不走`:5952`的无伤换层分支；没有targetPitfallRoom/维修井等其它分支时，进入`:6063`的普通坑分支，`:6072`对本机施加0.5环境伤害并走本层回坑。

**预期**：客机不能决定队伍下一层，但合法无伤跨层入口仍应维持无伤属性，等待主机选层或给出明确的本地等待行为。

**实际源码语义**：选择权虽被正确拦下，入口语义也被删除；普通存活、非坑免疫且不持Mermaid Gun的客机会被真实扣血/扣护甲。带纹章时还可能触发`CathedralCrestItem.PlayerDamaged`（`decompiled/CathedralCrestItem.cs:14`）移除纹章。无需异常网络或竞争条件，客机先踩坑即可。若主机已开始换层或其它免伤成立，表现可能被掩盖，不外推成每次必扣。

**反驳核验**：已读伤害前缀，它对本机HealthHaver放行并记录损失；GhostPitRespawnTranspiler是在ApplyDamage之后处理网络幽灵，并不为存活特殊坑免伤；HeroSacrifice只包自己的专用死亡流程。鼠表面活板门使用targetPitfallRoom的同层落坑另有分支，不能误算入此缺陷。

**最小修复建议**：在特殊入口层保留“合法跨层坑”的分类，将客机入坑转为等待主机/明确的无伤处理；不要清空目的地后让普通PitRespawn兜底。阻止客机自行加载的既有D门仍保留，普通危险坑继续正常伤害。不借用midgamesave哨兵冒充保存退出，也不全局取消坑伤害。

### F2 / P2：鼠层咬痕锁只有本地消费，无法形成共享入口

**代码锚点**：`src/EtgMultiplayerDoorLock.cs:202`–`:207`、`:220`–`:234`、`:879`–`:887`；`src/EtgMultiplayerDoorLockWire.cs:166`、`:231`；`decompiled/InteractableLock.cs:185`–`:233`；`decompiled/SecretFloorInteractableController.cs:247`。

**可达触发链**：仅客机持有咬痕钥匙，在Mines地下通路的RESOURCEFUL_RAT锁上交互。通用前缀对非NORMAL直接放行原生。原生移除该客机SpecialKeyItem，直接写本地IsLocked=false并播开锁动画，不调用ForceUnlock。NativeLockInteractPostfix的__state只对主机NORMAL锁为真，所以不发布结果。主机同一锁仍IsLocked=true，SecretFloor.IsValidForUse仍拒绝开坑；唯一已消费钥匙的客机又不能自行选择楼层。

**预期**：原生同局中一个玩家付出一把咬痕钥匙打开同一入口；网络持有者付费后共享物理入口也应打开。保持个人道具归属不等于每端必须各有一把、各开自己的门。

**实际源码语义**：客机付出道具却不能使主机获得合法鼠层入口；反过来主机开锁时其它端锁/坑也不会因此打开。主机若自己有钥匙仍可进坑并通过D带全队换层，因此不是“鼠层绝对进不去”，而是单一共享入口和客机持钥匙路径失败。

**反驳核验**：ForceUnlock/BreakLock虽有通用后置钩子，原生正常消费路径不调用它们；周期锁快照排除非NORMAL，协议读请求/状态也拒绝非NORMAL。全src对InteractableLock的另一个专用钩子只处理NPC_JAIL，不处理RESOURCEFUL_RAT/RAT_REWARD。RatTrapdoor状态处理的是外层NORMAL锁/揭土/运行时房簇，不能替代地下第二秘密房的咬痕锁。

**同根扩展**：RAT_REWARD奖励门也被这三层排除。其耗材是ResourcefulRatKeys，影响小龙笼门等层内支路；没有据此断言四个鼠箱的专用Chest流程全坏。

**最小修复建议**：给RESOURCEFUL_RAT以及必要的RAT_REWARD添加实际持有者消费结果与主机物理锁状态同步；本地原生成功开锁也要捕获，重连快照包含这些门。不能只删除wire模式拒绝，因为现有NORMAL路径收费是KeyBullets，不能拿普通钥匙替代咬痕钥匙/鼠奖励钥匙。复用现有请求、结果和状态流程即可，无需新增通用防御框架。

## 6. 路线文档与当前反编译的确定差异

这些是文档纠错建议，本轮未编辑仓库文档，也不混计为新的产品缺陷。

1. **D1 故障箱并非“同层重生成”**：文档`:307`如此表述，但`Chest.cs:1121`仅注入flow，没有回退nextLevelIndex；`GameManager.cs:1986`使用当前下一层定义后递增。Castle/Gungeon/Mines正常局对应进入Gungeon/Mines/Hollow的故障布局。InjectedFlowPath缺少在FloorDescriptor里，并不能推出客机房图错误：L已传实际房图与flow资源，GlitchBeholster（`src/EtgMultiplayerGlitchBeholster.cs:39`、`:85`）还补了shader与IsGlitchDungeon。已否定“故障箱必然两端不同地图”这一候选。
2. **D2 鼠层C不是绕过咬痕锁的独立直接入口**：文档`:175`和`:181`把三入口并列；当前`ResourcefulRatMinesHiddenTrapdoor.cs:311`生成三房簇，`:398`把坑目标指向同层房间；真正custom楼层仍经地下SecretFloor入口。C应列为A的上游前置链。
3. **D3 拳击掉的不是咬痕钥匙316**：文档`:193`混称“咬痕钥匙来源，0–4把”。`PunchoutController.cs:563`用`GlobalItemIds.RatKey`，其值为727（`GlobalItemIds.cs:49`），并有>=5、>=6分支（`:581`、`:585`）；KeyBulletPickup.IsRatKey增加ResourcefulRatKeys（`:94`）。咬痕钥匙则是SpecialKeyItem/RESOURCEFUL_RAT_LAIR，两种锁不可互换。
4. **D4 揭土数值**：文档`:181`写爆炸+0.25；当前`ResourcefulRatMinesHiddenTrapdoor.cs:124`为+0.125，封顶0.3；空包`:136`为+0.5但同样封顶0.3。还需走掘土/液体像素平均阈值后GraduallyReveal，不能把爆炸若干次写成必达1。
5. **D5 迷宫失败时刻**：文档把“错2次”直接等同传送FailRoom；原生`ResourcefulRatMazeSystemController.cs:152`先判断已有errors>=2，否则临时失败后errors++（`:159`）。第二次错误先到第二个临时失败房，再次离开时才进入永久失败分支。矩阵按实际分支描述，不新增时间判据。

## 7. 已有实现、未决候选和未覆盖范围

已读到并应保留的修复包括：普通/隐藏游标由主机描述、教程游标0；BossRush/Super专用flow表和loader；Shortcut档位与首次层标志；客机Hell/Crest入口前置拦截；鼠解法与主/客带路；纹章真实持有者献祭和门回放；鼠表面活板门揭土/房簇坐标回放；卖货坑打开同步；直升机专用表现与主机实际出口分离；故障箱真实布局回放；Clone的SuperBossRush分支；重开输入锁释放与窗口完成修复。

以下不升级成高置信新缺陷：

- Tutorial在网络前厅的合法团队入口：`FoyerGate.IsMainFoyerDoor`排除custom门，楼层钩子又在sessionStarted前放行；存在局部教程进入的疑点，但本轮未审完前厅菜单/教程政策与全部状态复位。已确认加载目的地支持，不等于确认团队自然入口可用。
- BossRush下若获得原型传送并抽到普通Next分支，原生仍调用DelayedLoadNextLevel，而非Bossrush loader；当前DescribeNativeDestination也只在专用flow前缀写bossRushMode。跨模式后Host NativeFloorReady存在不匹配疑点。**本轮未证明该物品在两种Rush正常资源配置中可取得，所以只列可达性待查，不作为确定缺陷。**
- R&G直升机死亡后客机的地板坑、坠落镜头、输入时序，以及主机已经倒地时出口如何自然发起，未审全；仅确认主机HandleFlightPitfall及客机D链存在。
- Cryo个人退出与网络全队恢复的差异不靠D自动补齐；没有复核#7全量恢复、动态房间/门状态持久化或真实重连。

实际遗漏/委派边界：最终胜利页消费者、所有原生终局生产者、Past内部剧情/战斗、Gunslinger解锁跨局接力、Lich三段导演、强化龙完整救龙链；全NPC服务、黑市/恶魔脸门槛与眼房完整回程、维修井全交互；被文档标未定位的资产放置/锁钥匙进货表；完整模式状态（Turbo/Blessed/Challenge/Paradox）；正常难度、真实Steam、异地四端、断流/丢包/中途加入组合；#12 F3/F4的小地图退役及秘密房UI像素；未知生成异常回退/旧菜单入口。`tt_belly/future/jungle/phobos/west`仅文档测试flow，未当正式可达路线计入。

本报告完成的是路线级源码矩阵与两个可达缺陷的调用链审计。未对每个随机房型、每个Boss战斗过程或每条资源注入组合给出产品验收，也没有把表行数、已有PR数量或静态条件成立换算为完成率。
