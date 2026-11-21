# 剩余路线：运行模式与可达集合交叉审计

2026-11-21。基线为主库 `6c814c9e64ff54890a5b0042e87c50e843d9f609`，fetch 后 `origin/main` 同值。本报告只分析，不建/改 Issue 或 PR，不提交、不改产品、测试及当前文档。

## 边界与结论摘要

- PowerShell 7.6.5，`login:false`；启动已核 cwd、Git 根、HEAD、原有差异及仓库 AGENTS。游戏目录及祖先未找到 AGENTS；TEMP/decompiled 下未找到附加 AGENTS。
- 产品与文档只读固定提交的 `git show` / `git grep`；未进入任何独立工作树，未读 #1360/#1361 在途树。原有 CodeGraph 配置及五个 tracked 差异、历史 untracked 保持，不把它们作为本审计输入。
- CodeGraph 先 query/node 定位 FoyerGate、TeleporterPrototype、Turbo 与加载入口。索引有过期行号、替身重名及未索引文件，最终证据以固定提交和原版 decompiled 为准；未 index/sync。未读测试文件；图谱返回的替身不作为产品证据。
- 当前路线输入为 `docs/current/level-flow-review-20261121.md`、`game-route-branches-20261115.md`、`multiplayer-flow-audit-20261115.md`；去重输入为 NPC 专题、外围服务/Rainbow 摘要及开放票复核。已读远端最新提交、41 个开放 Issue、3 个里程碑，下一页均空；相关 #12/#575/#634/#638/#1034/#1063 正文与评论已取，评论分页有重复，按唯一 id 和票面数量核对，不把第二页重复当新增。
- **高置信缺陷两项**：Foyer 的教程 custom 门在团队未开局时允许各端局部进入；原型传送在 BossRush/Super 的合法 Next 路径丢失描述符模式，主机仍保 Rush，客机变 NORMAL，主机 readiness 不成立。
- **关键反证**：Rush 并非“没有正常来源，所以原型 Next 不可达”。原版资源闭合了已解锁 item449 → 正常 Boss 奖励 → 实际持有/可用 → Next 的链。Next 用主线游标，不等同 Rush 下一站。
- **已有覆盖不重报**：Shortcut 集合/模式/首层、Rainbow 权威 getter/恢复、Challenge 模式通道、Turbo 恢复缓存、个人 Blessed、Paradox 已登记纹理与 observer 缺口。
- 明确排除 #1357/#1358/#1360/#1361、终局 page、鼠锁、普通坑；不再审故障箱地图旧误报。全程未运行 Unity、游戏、编译、CLR/Harmony 或测试。未用 WINDOW，N/T 与采样间隔不适用。

## 1. 高置信缺陷：教程门绕过团队入口，Foyer 可局部离开

### 实际可达输入，不是注入 custom 字符串

本轮 UnityPy 1.25.4 内存只读 `foyer_002` / `foyer_003` 及依赖：

| 原版 serialized file | GameObject / FoyerGungeonDoor pathId | 实际字段 |
|---|---|---|
| `BuildPlayer-Foyer` | `Foyer_Archway_Lower_Left` / `1022` | `LoadsCustomLevel=1`，`LevelNameToLoad=tt_tutorial`，其它三种门标志均 0 |
| `BuildPlayer-Foyer_Coop` | 同名 / `496` | 同上 |
| `BuildPlayer-Foyer` | `Foyer_Bullet_Door` / `980` | 普通前门；`LoadsCustomLevel=0`，其余门标志 0 |

### 确定调用链

1. 网络菜单入厅 `src/EtgMultiplayerMenu.cs:1179` **明确设置原生 `CurrentGameType=SINGLE_PLAYER`**。网络队友是 Mod 的席位/ghost，不是原生 COOP_2_PLAYER。
2. `src/EtgMultiplayerFoyerGate.cs:29` 的 `IsMainFoyerDoor` 排除所有 `LoadsCustomLevel`；`:35` 的 `FoyerPartyDoorPrefix` 因此放行真实教程门，不参与普通前门的全员集合/准备/倒计时。
3. 原版 `decompiled/FoyerGungeonDoor.cs:30` 只有 **COOP_2_PLAYER** 才拒绝 custom 门。网络入厅的 SINGLE_PLAYER 不命中；`:43` 本端 PrimaryPlayer 触发 `HandleLoading`。
4. `decompiled/FoyerGungeonDoor.cs:80` 起先隐藏 UI、置 NoInput、淡出；`:116` 调 `DelayedLoadCustomLevel(0.75f, LevelNameToLoad)`，`:127` 调 `Foyer.OnDepartedFoyer`。
5. 大厅阶段 `sessionStarted=false`，`src/EtgMultiplayerFloors.cs:483` 的延迟 custom guard 和 `:497` 的实际 custom hook 都在 **未开局时直接 return true**。没有广播团队目的地、提交 session 或拒绝局部离厅；主机/客机均如此。
6. `decompiled/Foyer.cs:639` 的 `OnDepartedFoyer` 只修改本端 IsFoyer/武器等；不启动 Mod 团队局。`src/EtgMultiplayerFoyerLobby.cs:81` 的 `LocalFoyerReady` 此后为 false。真实 StartSession 位于 `FoyerLobby.cs:826` 的集合 commit，不由教程门触发。

**确定影响**：已连接且进入选角前厅的队伍中，一名玩家正常踩教程拱门即可只在自己进程加载 `tt_tutorial`；其它成员仍在前厅，原共享出发条件丢失。无需超时、损坏数据、跨端竞争或强制加载。这里只确定局部加载和团队 readiness 失效，不声称实测永久黑屏或所有教程对白必死锁。

**反证/政策边界**：路线文档“合作模式下该门 return”准确描述原生双人条件，**不能外推本网络团队禁止教程**；相反，现代码确实允许局部进入。`BossRushFloors.cs:50` 对 `tt_tutorial/nextIndex=0` 的合法描述符支持，及 `NpcTutorial.cs:124` 中要求 sessionStarted 的具名 enemyKilled 消费，只证明已运行团队局里的相关处理存在，不能代替大厅教程入口。

**仍缺政策**：所读当前规则/路线材料未明确网络教程应“整队进入”还是“组队时禁止”。不能由原版 COOP 禁入擅自替用户选择；但无论选哪一种，现有“保持团队连接却各端局部加载”均未提供完整入口政策。若刻意支持个人教程，需要明确其离队/回厅语义，当前没有这条入口事务。

这是当前主前门/Shortcut 之外的独立入口缺口，不推翻 #1034 已合修复，也不扩大为教程全部同步失败。

## 2. 原型在 BossRush/Super 确有正常获得和 Next 触发链

### 2.1 原版资源：资格、掉落表与场景对象闭合

只读游戏 `EtG_Data/StreamingAssets/Assets`；未导出二进制、未执行游戏程序集。以下是本轮重新读到的具体锚点，不仅沿用旧报告。

| 对象 | bundle / serialized file / pathId | 实际证据 |
|---|---|---|
| item449 | `brave_resources_001` / `CAB-a8f24eb0ea0aa32d916e54aecc3fb639` / controller `5933279905867760846`，GO `-5603162138676593854` | `TeleporterPrototypeItem`，`PickupObjectId=449`，quality=3（B），damageCooldown=450，Next=0.009999999776482582 |
| item449 资格 | 同文件 EncounterTrackable `-3421667071463194544` | 唯一 prerequisite：FLAG `240008`，requireFlag=1；不是 Rush 排除/角色/tileset 前置 |
| 正常解锁商店 | `shared_auto_001` / `CAB-c08bb01b886a371577487435434d15c0` / `NPC_Beetle_Merchant_Foyer` controller `5120158692205007780` | `baseShopType=6`，真实 `shopItems` 指 `Shop_Beetle_Meta` `-8416303919429006040`，该表有 pickupId449、weight22、附加前置空；有真实蓝图 prefab/两个售卖位置 |
| 普通物品奖励池 | 同文件 `All_Item_Loot_Table` `5090939938936364485` | pickupId449、weight1、附加前置空；RewardManager 的 ItemsLootTable 确指此表 |
| Bossrush 首层 | `flows_base_001` / `CAB-966bf12bc685b293fb0f8deead7b0f98` / `Bossrush_01_Castle` `5731230768732275253` | 三个 BOSS 节点分别真实引用 Gull/Bros/King 房表；不是只有理论生成方法 |
| 可正常领奖的 Boss 房 | `shared_auto_001` / 同上 CAB / `BulletKingRoom01` `-7638767618033163866` | 位于上述真实 King 表 `2763405170091497542`，有 rewardChestSpawnPosition=(18,12)；Gull/Bros 房也有实际奖励位置 |
| 真奖励台 | `base_castle` 的 Dungeon `5104245029004107976` → shared settings `1056171823026138583` → GO `2726650319959585956` / RewardPedestal `2826028876293613245` | ChestsForBosses 唯一条权重1为 `Boss_Reward_Pedestal`，UsesSpecificItem=0；并非 Rush 专用只掉枪物件 |
| 首层 Boss 覆盖表 | `enemies_base_001` 的 BulletKing/Bros/GatlingGull AIActor | CustomLootTable 均 null，正常原链不强制替换成排除449的 Boss 表 |

`decompiled/WeightedGameObject.cs:29` 的 gameObject getter 从非负 pickupId 查数据库，故 rawGameObject=0 不意味着 item449 表项无对象。

**解锁不是理论注入**：`decompiled/GungeonFlags.cs:380` 将240008命名为 `BLUEPRINTBEETLE_TELEPORTERPROTOTYPE`。真实 Beetle 表包含449；`BaseShopController.cs:900` 正常选未解锁蓝图，`:1013` 起生成蓝图并从目标 item 的 FLAG 前置写 `SaveFlagToSetOnAcquisition`；`ItemBlueprintItem.cs:9` 的 Pickup 调 `HandleEncounterable`，`PickupObject.cs:194` 写此旗。合法已购账号是正常输入，不需控制台 Give/改档/注入 prefab。未验证本机账号当前解锁状态，也不声称一进前厅立即售卖此档。

### 2.2 正常掉落到实际使用

- `decompiled/Dungeonator/RoomHandler.cs:1612` 真 FLOOR_BOSS 清场调用 HandleBossClearReward；`:1397` 排除 Past/Hell/Rat，**没有排除 BOSSRUSH/SUPERBOSSRUSH**；`:1446` 生成真奖励台，并把 lootTable 设为该房 OverrideBossRewardTable（上述首层原 Boss 为 null）。
- `decompiled/RewardPedestal.cs:254` 非 Rainbow 的 Boss 奖励，没有指定表时走正常 RewardManager/seeded manifest；`:321` 的合法领取调用 GivePrefabToPlayer。不是传送注入物品。
- 非 seeded：`RewardManager.cs:310` 只让每层第一次走 GetRewardObjectBossStyle 时保底枪，**不是整层/整局所有奖励只能枪**。领了新枪后 `Gun.cs:3568` 置 HasReceivedNewGunThisFloor；Super 的后继奖励也不再因缺新枪而强制枪。非 Blessed、原生低随机值可以落 Item 分支；`:323` 的 Dave 品质有非零 B 区间，实际 item449 在池中。
- seeded：Mod 在 `EtgMultiplayerMod.cs:3713` / `Floors.cs:791` 初始化真实非零种子。`RewardPedestal.cs:271` 可用 FloorRewardManifest；`RewardManager.cs:289` 的 seeded Boss 抽取有 Item 分支，`:795` 的过滤只核真实品质/前置等，不按 Rush 排除449。即使不依赖“首个保底枪之后”的非 seeded 说明，合法 seeded 掉落仍可给449。不是本轮跑出了某个种子的掉落，只证明真实池与正常生产分支非空。
- 两种 Rush 均正常加载 `Bossrush_01_Castle`，源码 `GameManager.cs:1838` 与上述 flow 实物互证。普通 Rush 的后续层及 Super 各层亦有原 Boss/奖励流程；取得449在第一层已有合法来源，无需假设 Rush 内存在普通商店/宝箱房。
- `TeleporterPrototypeItem.cs:25` 的 CanBeUsed 排除 Rat、minecart、CompletelyPreventLeaving、Hell Boss及刚封房半秒等，**无 Rush 模式排除**；`RoomHandler.cs:2634` 的 CanBeEscaped 原返回 true。已领物后在正常可活动的首层入口/清场房使用即可，不必在不可离开的 Boss 剧情中使用。
- `PlayerItem.cs:316` 先核 cooldown，`:329` 调真实 DoEffect；原型 `:97` 一次 Random.value 命中实际 Next <1% 阈值，Castle 非 Forge/Hell，`:103` 真调用 DelayedLoadNextLevel。此后重复使用仍须正常冷却；本报告不把每次抽奖都当到达。

**裁定**：在已合法解锁、正常掉落/领取、合法可用状态下，**BossRush 和 Super 的原型 Next 均真实源码/资源可达**。没有游戏实跑证据，不能记产品通过；但不能再以“Rush 无法获得449”否定后述缺陷。

Rainbow 的 Boss 台会被 `RewardPedestal.cs:260` 截成纸条，不用上述 Boss 物品链证明“Rainbow+Rush 必掉449”。Rainbow 入层彩虹箱另有 B 权重（Chest.cs:503），未在本轮闭合其每个 Rush 入口生成/领取组合，不必为证明非 Rainbow 的正常反例追加这个条件。

## 3. 高置信缺陷：Rush 原型 Next 被描述成 NORMAL，主机模式不归一

### 正常触发示例

两端已按现入口开启普通 BossRush 或 Super；主机在 Castle 正常获得449，在正常可用状态抽中 Next。主机自用即可触发，不依赖客机请求包或主动技能重放错误。

| 当前真实场景/模式 | 原型调用的加载器 | 实际下一场景 | 描述符/客机 | 主机保留 |
|---|---|---|---|---|
| Castle / BOSSRUSH | `DelayedLoadNextLevel` → `LoadNextLevel` | 主线 index2 `tt5`，普通 Gungeon flow | bossRushMode=0，shortcutFloor=0 → NORMAL | BOSSRUSH |
| Castle / SUPERBOSSRUSH | 同上 | **主线 index2 `tt5`，跳过 Super 下一站 Sewer** | 同上 → NORMAL | SUPERBOSSRUSH |

普通 Rush 下一站同为 Gungeon，但原型的加载器并不加载 `Bossrush_02_Gungeon`；场景名相同不能证明 flow/运行模式相同。Super 更直接展示两套游标集合不同。该跳法是原版原型自身行为，**本报告不把“原型没有调用 Rush 下一站”当 Mod 缺陷或要求改原规则**。

### 当前 Mod 不一致闭链

1. 原版 `TeleporterPrototypeItem.cs:97` 无模式分派，Next 真调用普通延迟入口。客机权威执行路径 `src/EtgMultiplayerActiveEffects.cs:2095` 同样调普通入口；正常 Rush 电梯却在 `decompiled/ElevatorDepartureController.cs:304` 另走 DelayedLoadBossrushFloor。
2. `src/EtgMultiplayerFloors.cs:527` 的 DescribeNativeDestination 给普通/自定义加载器建立描述符，`:557` new FloorDescriptor；只在 `:567` 为 SHORTCUT 填起点。**没有填 BOSSRUSH/SUPERBOSSRUSH，也没有把主机 CurrentGameMode 改 NORMAL**。Rush flow 的 mode 由另一处 `BossRushFloors.cs:17` 专用前缀生产，原型普通 Next 不调用它。
3. `EtgMultiplayerMod.cs:2425` 的 LoadNextLevelHook 经 DescribeNativeDestination/OnBeforeLoadNextLevel，`:8742` 将同一普通目标传 BeginHostFloor；`Floors.cs:776` 将描述符设为 currentFloorDescriptor，并置 hostFloorLoading=true、广播。
4. `BossRushFloors.cs:80` 的客机 InvokeNativeFloorDestination 对 bossRushMode=0、shortcutFloor=0 **明确设置 NORMAL**，再 LoadCustomLevel(floor.scene)。它不是仅调整显示标签。
5. 主机 `decompiled/GameManager.cs:1943` 的 LoadNextLevel 使用原主线定义、递增游标；原加载/清每层数据链没有清 CurrentGameMode。该模式仍是原 BOSSRUSH/SUPERBOSSRUSH。
6. `BossRushFloors.cs:61` 的 NativeBossRushFloorMatches 对 mode0 要求主机 CurrentGameMode=NORMAL（或有效 SHORTCUT）；当前必为 false。`Floors.cs:996` → `:1018` 的真实 NativeFloorReady 因此不成立；`:1509` 无法把 hostFloorLoading 清 false。不是丢包/采样配对推测。
7. checkpoint 不补偿：`CheckpointTransfer.cs:437` 的 CompleteCheckpointBarrier 对 mode0 + next 原样重调 LoadNextLevel；没有调用 mode0 的 InvokeNativeFloorDestination 来归一主机。保存 context 仍捕获 Rush mode，恢复 `HostContinuation.cs:449` 后又用目标描述符设 NORMAL，原反例状态未被“有检查点”自动解决。

**确定影响**：普通目标已被广播为 NORMAL，客机按 NORMAL 加载，主机保持 Rush；主机就绪条件持续拒绝这个组合，不能完成正常共享就绪。无需新防护、不涉及终局 Outcome，也不以窗口推导时限。未执行网络/Unity，故不宣称测得具体卡屏像素、持续秒数或退出行为。

**排除其它补偿**：已检索固定提交全部 CurrentGameMode 赋值，正常 Next/BeginHostFloor/布局与检查点完成路径没有清主机模式。QuickRestart/接力的赋值只属于各自入口，不在本次物品换层调用链。

**最小处理方向**：须在正常可达的混合加载器入口保留两端相同的原运行语义，并让描述符/就绪能表达“Rush 模式下普通 flow”。不因这个反例擅改原型为 DelayedLoadBossrushFloor，也不能只放宽主机 readiness 而留下客户端 NORMAL 差异。如何编码属于后续实现，本报告不设计新通道/备用路径。

## 4. 模式 × 可达集合 × 继续恢复：覆盖与缺证

| 范围 | 原版取得/路线影响 | 固定基线已有覆盖与本轮结论 |
|---|---|---|
| Turbo / Tonic | SetExoticPlayerFlag.ToggleTurboMode 写 isTurboMode，原版 GameOptions.Save；不直接增加楼层目的地。TurboModeController.cs:33/46/55 使用原模式，含本人移速/翻滚与敌人倍率 | HostCheckpointState.cs:307 捕获 turbo，HostContinuation.cs:449 恢复；RecoveryState.cs:453 清三个旧瞬态缓存，保 #1027/PR1032 已完成修复。**不重报缓存丢失**。正常新局各端 Tonic 偏好不同时应采用何种本人/全局口径、首层实测、混合模式实际倍率仍缺证；“发现没有同名 wire 字段”不能单独定全套 Turbo 同步缺陷 |
| Blessed / Sorceress | 原 Foyer FSM 实际 Set Gun Mode 调 SetExoticPlayerFlag；原方法设置本地 AllPlayers 的 CharacterUsesRandomGuns、删其它枪。不直接新增隐藏楼层；会影响掉落/个人资格 | RecoveryState.cs:142 保存本人bit2，:459还原。#575/#634已明确**允许主客 Blessing 不同、个人资格各自记**；不要求复制 host Blessing，也不把个人差异当新缺陷。买祝福中途协程/全模式组合未验，不扩审已排除的终点 |
| Challenge / Mega | 实际 Daisuke Foyer FSM 与 SetExoticPlayerFlag 设置 ChallengeModeType；修饰战斗，不直接更改主线/隐藏层表 | ChallengeRoomTransport.cs:69 已采纳主机模式；RecoveryState.cs:147/:461 捕获/还原挑战根，NpcModeServices.cs:16 已拒客机无效付款。**没有“全无模式支持”的新缺陷**；恢复统计/时序、Mega混合路线及正常战斗仍缺证 |
| Rainbow / Bowler | SetExoticPlayerFlag.ToggleRainbowRun 保存偏好；GameStatsManager.cs:96 在 Foyer/Tutorial/Past 排除，仅其它层有效。会改变掉落来源，不能沿用非 Rainbow Boss 台来源 | RainbowMode.cs:10/:22 在原 getter 的 raw读后采用主机 floor.rainbow；Floors.cs:665/:778与包:823携带，HostCheckpointState.cs:507恢复 descriptor值，HostContinuation.cs:462保客机本地偏好。#1026/PR1040已覆盖，不重报同步/落盘字段。正常箱八选一、各模式入口与实机结果仍缺证 |
| 普通 Shortcut | 主机实际电梯选择起点1..4，改变首层、后续游标与 Clone 起点；不等同 Rush 的五/八站表 | FoyerBossRush.cs:107 实际兼管普通捷径集合；Floors.cs:567/:817带起点/first，BossRushFloors.cs:85加载前应用，checkpoint codec保存。#1034/PR1037及游标测试纠错PR1049已有覆盖，**不重报旧绕集合/首层不同步**。真实恢复编排/全组合未验 |
| Paradox 获取 | Dungeon.cs:439 在 Gungeon/Mines/Hollow、AnyPastBeaten、未解锁、本人未temporary时20%尝试；:1204仅NONE放原 portal。ParadoxPortalController.cs:34真实 Primary交互先写CosmicTex再置temporary；不换当前角色identity、不当场改变关卡集合 | RecoveryState.cs:144保存bit32/:460恢复；**新进程 CosmicTex 缺失是已登记 B41，不新报**。原 MidGameSaveData.cs:139先取真实portal.CosmicTex再置临时位；Mod源码无portalEeveeTex赋值。live ghost材质缺口已为开放#638，非本轮新功能。完整Eevee选角/随机装备、已登记接力缺证保持，不审终局解锁时刻 |
| 继续恢复总入口 | 原 Continue 根据levelSaved走正常/隐藏custom；Mod团队主机继续按合法楼层checkpoint，不承诺中层战斗或协程断点 | HostContinuation.cs:516先恢复本人 inventory/challenge，:517应用原native模式/turbo/rainbow等，:523加载真实目标；正常模式字段并非全部漏存。**本轮只确认这些接线仍在，不把静态调用当端到端恢复通过**。Rush混合普通加载器的具体反例见第3节；Paradox纹理已有缺口单列 |

原版模式不增加楼层表，不意味着完全不影响可达集合：Rainbow/Blessed 改变掉落来源，Shortcut 改起点，Rush 使用另一套游标，Paradox 的取得与后续已登记接力关联。以上逐项分开，不用一份模式通道证明所有组合可玩。

## 5. 保留的缺证与交付事实

- 教程团队入口政策未定位；源码/实物足以证明局部进入，不足以代用户选择整队或禁入，也未执行真实教程到回厅。
- 原型正常资格/来源/Next可达已闭合，未运行真实随机掉落、Unity使用、网络接包和主机就绪；第3节是确定源码矛盾，不是实机FAIL记录。两种 Rush 初层有反例已足够，不声称扫完所有 item/模式/关卡组合。
- Paradox恢复纹理和observer为已有缺口，个人Blessed与已合模式同步保留；不反向改旧PASS/FAIL、勾选或行政闭票。
- 默认隔离Python没有UnityPy；复用已存在的 `C:/Users/admin/AppData/Local/Temp/unitypy_site13` 中1.25.4，无安装/更新。资源只读解析先前API适配失败不作为证据，所列字段来自随后成功读取；扫描有 `unity default resources` 外链未解析，**不宣称全资产穷尽**，具名门/物品/表/Boss锚点均已实际解析。
- 仅落盘本报告于 `TEMP/level-flow-modes-cross-review-20261121.md`；TEMP既有目录且非重解析点，写前目标不存在，apply_patch实际新增后 `Test-Path -PathType Leaf=True`。无生成运行副本/导出资产，无删除、不触local/正式插件/存档配置。结束HEAD与origin/main仍为指定基线；源码/测试/docs原差异保持。

## 6. 指定绝对路径补交

原报告确实位于仓库 `TEMP/`，此前没有写到用户级 Temp。按用户本次要求，已通过 apply_patch 将上述完整报告补交到 `C:/Users/admin/AppData/Local/Temp/level-flow-modes-cross-review-20261121.md`。新增后 exec 实际返回 `Test-Path -PathType Leaf=True`；Get-Item 返回该完整绝对路径；Get-Content 成功读到全部六个原章节及报告末尾。此补交不重新判定审计结论、不创建新票，不修改 src/tests；新票待主代理读取完整报告后再确定。
