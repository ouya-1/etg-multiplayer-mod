# 原版游玩流程分支全集（入口对象 / 门禁 / 证据）2026-11-15

> 用途：回答「原版到底有多少条分支路线、各自怎么触发」。**只做离线取证**：`decompiled/` 只读源码 +
> `EtG_Data/StreamingAssets/Assets` 只读资源（UnityPy 1.25.4）。本文**不含实机结论**，不替代 #15 终验；
> 凡资源侧未定位到的入口一律标 `未定位`，不补造。票面：[#982](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/982)。

## 0. 结论摘要

- 主流程是**一条 7 层缓冲游标**（`dungeonFloors` + `nextLevelIndex`），不是树：
  `Breach(0) → 1 Keep → 2 Gungeon Proper → 3 Black Powder Mine → 4 Hollow → 5 Forge → 6 Bullet Hell`。
  每层内部是**加权随机 flow**（同层 1–8 套布局），层与层之间只靠「出口房电梯」推进。
- 在此骨架上挂 **5 个隐藏层**（Oubliette / Abbey / Rat's Lair / R&G Dept / Bullet Hell 之外还有
  Tutorial 与 7 个 Past 场景），每个隐藏层都有**独立入口对象**与**独立门禁**，且都能绕过主游标直接
  `LoadCustomLevel`。
- 隐藏层**没有层号**：它们不在 `dungeonFloors` 里，UI 取 `IndexOf` 得 -1，于是显示
  `Chamber ???`（`LevelNameUIManager.cs:70`、`MinimapUIController.cs:1256`）。
  **「1.5 / 2.5 / 4.5」是社区记法，游戏内从不显示小数**——这是本文件里最容易被误当成 bug 的一条。
- 触发口径分三类，全文逐条标注：
  `[源码]` = `decompiled/*.cs` 可读逻辑；`[资产]` = 本次 UnityPy 只读实读（bundle + pathId 可复核）；
  `[未定位]` = 本轮扫描未找到入口/表，保持缺证。

## 1. 底座：层表、游标与出口

### 1.1 `dungeonFloors`（决定「膛室 N」的那个表）[资产]

`brave_resources_001` → MonoBehaviour `GameManager`（pathId `-8577660782479486955`），字段 `dungeonFloors`：

| idx | scene | prefab | tileset | damageCap | bossDpsCap | price× | enemyHP× | flow 数 |
|---|---|---|---|---|---|---|---|---|
| 0 | `tt_foyer` | `Base_Foyer` | 1 (GUNGEON) | -1 | -1 | 1.0 | 1.0 | 1 |
| 1 | `tt_castle` | `Base_Castle` | 2 (CASTLEGEON) | 300 | 30 | 1.0 | 1.0 | 6 |
| 2 | `tt5` | `Base_Gungeon` | 1 (GUNGEON) | 300 | 42 | 1.2 | 1.3 | 8 |
| 3 | `tt_mines` | `Base_Mines` | 16 (MINEGEON) | 300 | 60 | 1.4 | 1.6 | 5 |
| 4 | `tt_catacombs` | `Base_Catacombs` | 32 (CATACOMBGEON) | 300 | 70 | 1.5 | 1.85 | 4 |
| 5 | `tt_forge` | `Base_Forge` | 64 (FORGEGEON) | 300 | 78 | 1.6 | 2.1 | 5 |
| 6 | `tt_bullethell` | `Base_BulletHell` | 128 (HELLGEON) | 300 | 80 | 2.0 | 2.1 | 1 |

- 层号 = 本表下标，显示见 `LevelNameUIManager.cs:56-70`（`#LEVEL` + 下标；`≤0` 打 `???`）。
- `dungeonFloors[*].flowEntries` 在资源里**全为空**；主线 flow 不是从这里选的，见 1.2。

### 1.2 `customFloors`（隐藏层全在这）[资产]

17 条，顺序即资源序列：`tt_tutorial / tt_belly / tt_cathedral / tt_future / tt_jungle / tt_nakatomi /
tt_phobos / tt_sewer / tt_west / ss_resourcefulrat / fs_pilot / fs_convict / fs_soldier / fs_guide /
fs_coop / fs_robot / fs_bullet`。其中：

| scene | 用途 | tileset | `LevelOverrideType` | 备注 |
|---|---|---|---|---|
| `tt_tutorial` | 教程 | 2 | 2 = TUTORIAL | `#TUTORIAL_DESC`=「Chamber 0」 |
| `tt_sewer` | Oubliette | 4 (SEWERGEON) | 0 | bossCap 42 / price 1.2 / hp 1.3333 |
| `tt_cathedral` | Abbey | 8 (CATHEDRALGEON) | 0 | bossCap 60 / price 1.4 / hp 1.6666 |
| `ss_resourcefulrat` | Rat's Lair | 32768 (RATGEON) | **3 = RESOURCEFUL_RAT** | 唯一强制 flow `ResourcefulRatLair_flow` |
| `tt_nakatomi` | R&G Dept. | 2048 (OFFICEGEON) | 0 | 与 Forge 同级数值：bossCap 78 / price 2.0 / hp 2.1 |
| `fs_*`（7 个） | 各角色 Past | 16384 (FINALGEON) | **5 = CHARACTER_PAST** | 各自 `Ending_Scenario_*_Flow` |
| `tt_belly/future/jungle/phobos/west` | 未启用 | — | 0 | flow 只有 `Testing/Single Room Demonstration Flow` |

### 1.3 推进：`nextLevelIndex` + 出口电梯 [源码]

- `GameManager.cs:179` `nextLevelIndex = 1`；`LoadNextLevel()`（`:1943`）按该下标取 `dungeonFloors[i]`，
  加载后 `nextLevelIndex++`（`:1986-1987`）。越界回 0（`:1962-1965`）。
- **出口房**是 `RoomCategory.EXIT`（`PrototypeDungeonRoom.cs:20`）。主线出口房资源名统一是
  `Exit_Room_Basic`（`shared_auto_002`，pathId `-6767730034964588312`），内含
  `DungeonPlaceable` → `Elevator_Departure`（`ElevatorDepartureController`）。
- 触发：站上电梯地板 → `OnElevatorTriggerEnter`（`ElevatorDepartureController.cs:416`）→
  `DoDeparture()` → `TransitionToDepart()`（`:287`）→ **`DelayedLoadNextLevel`**（`:333`）。
  合作模式下要求**所有存活玩家都在电梯碰撞体内**才触发（`:423-440`）。
- Forge 的出口房是专用的 `Exit_Room_Forge`（`dungeons/base_forge`，pathId `4108918633113017237`），
  不走 `Elevator_Departure`，见 §5。
- `decompiled/ExitController.cs` 也做 `DelayedLoadNextLevel`，但本轮**在所有 bundle 里没有找到任何房间放置它**
  → 标记 `未定位`（疑似遗留组件，不影响主线）。

### 1.4 每层 flow 清单（决定同层布局分支数）[资产]

flow 来自各层 prefab 的 `Dungeon.PatternSettings.flows`；选法是
`SemioticDungeonGenSettings.GetRandomFlow()`（`Dungeonator/SemioticDungeonGenSettings.cs:25`）：
**等概率**（每条 +1f，不读权重），生成失败换一条重试（`LoopDungeonGenerator.cs:52`）。

| 层 | flow（节点数） |
|---|---|
| 1 Keep | `F1_Castle_Flow_01`(16) / `_02_TwoBigWings`(17) / `_03_TwoPathsToBoss`(17) / `_04_FourSmallWings`(17) / `_05_QuickBoss`(17) / `_06_StandardVariant`(18) |
| 2 Gungeon | `F2_Gungeon_Flow_01`(19) / `_02_SnowflakeLoopBranches`(18) / `_03_TripleCellBlock`(19) / `_04_BranchesOffBigLoop`(19) / `_05_QuadCellBlock`(19) / `_06_LongRewardChains`(19) / `_07_StandardVariant`(19) / `_08_ImmediateHubThreePaths`(19) |
| 3 Mine | `F3_Mines_Flow_01`(20) / `_02_LoopSeries_ExitThroughGiftShop`(24) / `_03_ManyShortChainsSpidering`(25) / `_04_BossFoyerLoop`(19) / `_05_TwoBigLoops`(21) |
| 4 Hollow | `F4_Catacomb_Flow_01`(20) / `_02_AncientTomb`(21) / `_03_SpookyGauntlet`(19) / `_04_Maze`(21) |
| 5 Forge | `F5_Forge_Flow_00_CriticalBlacksmith`(21) / `_01`(21) / `_02_TheChain`(22) / `_03_ThreeWaysToGo`(23) / `_04_TwoGreatHalls`(21) |
| 6 Bullet Hell | `F6_BulletHell_Flow_01`(21) |
| Oubliette | `F1a_Sewers_Flow_01`(17) / `_02_RewardsNearBoss`(16) |
| Abbey | `F2a_Cathedral_Flow_01`(20) |
| R&G Dept | `FS4_Nakatomi_Flow`(14) |
| Rat's Lair | `ResourcefulRatLair_flow`(56) |
| Tutorial | `Tutorial Flow`(18) |
| Past ×7 | `Ending_Scenario_{Pilot,Convict,Soldier,Guide,Coop,Robot,Bullet}_Flow` |

- **Forge 首次必给带铁匠的 flow**：`GetRandomFlow` 开头有特判
  （`SemioticDungeonGenSettings.cs:27`）——`FORGEGEON && !BLACKSMITH_MET_PREVIOUSLY` 直接返回 `flows[0]`，
  即 `F5_Forge_Flow_00_CriticalBlacksmith`。其余情况等概率。
- `GameLevelDefinition.LovinglySelectDungeonFlow`（`GameLevelDefinition.cs:29`）只在 `flowEntries.Count>0` 时生效，
  主线为空 → 不走它；`ss_resourcefulrat` 走它（`forceUseIfAvailable=1` 锁死鼠巢 flow）。

## 2. 主线逐层的「层内分支」与 Boss 选择

### 2.1 层内节点语义 [源码]

flow 节点按 `roomCategory` 分：`n` 普通 / `h` HUB / `b` BOSS / `r` 奖励 / `s` 特殊 / `t` 秘密 /
`e` 入口 / `x` 出口（`DungeonFlow.cs:175-192`）。每层固定结构大致是
`入口(或电梯入口) → 若干普通链 → 特殊(商店) → BOSS → 奖励/出口`，分支数就是 §1.4 的 flow 条数 ×
每条 flow 内部的循环/子链随机（`minChainLength`/`maxChainLength`/`loopTargetNodeGuid`）。

- **入口房**：1 层是 `Gungeon Entrance`（`shared_auto_002`，pathId `-6010779070167058981`）；
  2–5 层是 `Elevator Entrance`（`shared_auto_002`，pathId `-758436126465909349`）；
  6 层（Bullet Hell）是 `Boss Foyer`（`-8360114059367985544`）+ 一个 cat0 入口（pid `935938276097439983`，本轮跨 bundle 未解析）。
- `ElevatorArrivalController`（`ElevatorArrivalController.cs:83`）按 tileset 决定是否挂「电梯维修牌」，
  也就是「这一层还能不能从 Breach 电梯直达」。

### 2.2 Boss 选择（每层 1–3 张表 + 一次全局限定）[资产]+[源码]

`brave_resources_001` → `BossManager` `AAA_BOSS_MANAGER`（pathId `5974075702160152746`）：

| `BossFloorData` | tileset | Boss 表 |
|---|---|---|
| Castle | 2 | `BossTable_01_BulletBros` / `BossTable_01_BulletKing` / `BossTable_01_GatlingGull` |
| Gungeon | 1 | `BossTable_02_Bashellisk` / `BossTable_02_Beholster` / `BossTable_02_Meduzi` |
| Mines | 16 | `BossTable_03_Powderskull` / `BossTable_03_Tank` / `BossTable_03_MineFlayer` |
| Cataclombs | 32 | `BossTable_04_DemonWall` / `BossTable_02a_HighPriest` / `BossTable_04_Statues` |
| Forge | 64 | `BossTable_05_Dragun` |
| Bullet Hell | 128 | `BossTable_06_Lich` |
| Sewers | 4 | `BossTable_01a_Blobulord` |
| Cathedral | 8 | `BossTable_04_OldKing` |

- 1 层两张表的 `GlobalBossPrerequisites` 是 `ENCOUNTER / GREATER_THAN / NUMBER_ATTEMPTS / 0`，
  即「该 Boss 房遇到过 >0 次就不再抽」，把三选一压成按未见过者轮换。
- 权重：`IndividualBossFloorEntry.GetWeightModifier()`（`IndividualBossFloorEntry.cs:20-45`）——
  房间 differentiator 0/1/≥2 → 1.0 / 0.5 / 0.01；同 tileset 上次抽到同一张表再 ×0.5。
- **门之王（Boss Door Mimic）**：`OverrideBosses` 一条，`AssociatedTilesets=49`(=1|16|32：Gungeon/Mines/Hollow)、
  `ChanceToOverride=0.0133333`(=1/75)、前置为空。`BossManager.SelectBossRoom()`（`BossManager.cs:33-76`）
  在正常抽表**之前**用 `BraveRandom.GenerationRandomValue() < ChanceToOverride` 判一次，
  命中就把整层的 Boss 换成 `BossTable_XX_BossDoorMimic`；`HasOverriddenCoreBoss` 一旦置真本局不再触发
  （`GameManager.cs:2901` 在 `ClearActiveGameData` 里复位）。
- **Glitch 双 Beholster**不走 Boss 表，见 §6.6。

## 3. 隐藏层入口总表（本文核心）

所有「隐藏层入口」都是**场景里一个具体对象**；下表每个入口都给到 bundle + pathId + 门禁。
`SecretFloorInteractableController` 的通用语义（`SecretFloorInteractableController.cs`）：
`IsResourcefulRatPit=1` 时 `GetDistanceToPoint` 返回 1000（**不能按 E**），改成把脚下格子设成 PIT，
靠**掉坑**进入（`InstantiateObject` `:38-80`、`Update` `:214-245` 解除 `fallingPrevented`）；
`WorldLocks` 未全开时 `IsValidForUse()` 为假（`:247-258`），坑不打开。

### 3.1 Oubliette（`tt_sewer`，社区「1.5」）

| 项 | 内容 | 证据 |
|---|---|---|
| 入口对象 | `GungeonSewersExit`（`SecretFloorInteractableController`，pathId `6252418923529866082`） | 资产 `dungeons/base_castle` `[资产]` |
| 所在房 | `Castle_Special_SewersEntrance_01`（cat 6 SECRET，pathId `-7126396876642666688`） | `[资产]` |
| 怎么出现 | Castle flow 的 `sharedInjectionData`=`Castle Common Injection Data` 里条目 `Sewers Exit`：`exactRoom` 指该房、`placementRules=[4]=RANDOM_NODE_CHILD`、`chanceToSpawn=2.0`（>1 即必出）、无前置 | `[资产]` |
| 怎么进房 | 房名含 `SewersEntrance` → `SecretRoomBuilder.cs:629-632` 把 `revealStyle` 设成 `FireplacePuzzle`：**浇灭壁炉火**（水/不可燃 goop/光束，`FireplaceController.cs:96-152`）后壁炉可交互 | `[源码]` |
| 门禁 | `WorldLocks` 两个 `InteractableLock`，`lockMode=0`(NORMAL)、`UnlockAnimName=lock_open` → **每把要 1 把钥匙**（`InteractableLock.cs:178-186`） | `[资产]`+`[源码]` |
| 目标 | `targetLevelName=tt_sewer`，`TargetTileset=4`，`GoesToRatFloor=0`；解锁后 `Update()` 放坑，掉下去 `LoadCustomLevel("tt_sewer")`（`:300-306`） | `[资产]` |
| 备选入口 | ①`TeleporterPrototypeItem`有Castle→Sewer源码分支，但实际item449的前置Boss前厅阈值0.17覆盖隐藏阈值0.13，现配置不可达；②中途存档 `levelSaved=SEWERGEON` → `DelayedLoadMidgameSave` 直接 `tt_sewer`（`GameManager.cs:1611`） | `[源码]`+`[资产复核]`，见6.2 |

### 3.2 Abbey of the True Gun（`tt_cathedral`，社区「2.5」）

| 项 | 内容 | 证据 |
|---|---|---|
| 入口对象 | `GungeonCrestStairs`（`CrestDoorController`，pathId `-2708953610059825475`） | 资产 `shared_auto_002` `[资产]` |
| 所在房 | `Gungeon_Special_CathedralEntrance_01`（cat 2，pathId `5910122994678688577`） | `[资产]` |
| 怎么出现 | Gungeon flow 的 `sharedInjectionData`=`Gungeon Common Injection Data`（`shared_auto_002` pathId `9125458096295562516`）条目 `Cathedral Entrance`：`placementRules=[1]=END_OF_CHAIN`、`chanceToSpawn=1.0`、唯一前置 `DEMO_MODE(requireDemoMode=0)` → **条件恒真** | `[资产]` |
| 门禁 | 交互（`CrestDoorController.cs:216`）弹 `#CATHEDRAL_PROMPT`/`#CATHEDRAL_YES`，`canUse = interactor.healthHaver.HasCrest`（`:231`）；接受 → `Open()`（`:152`）**移除所有玩家的 `CathedralCrestItem`**（`:160-170`）并滑开石棺 4 s；随后走进打开的台阶触发 `HandleGoToCathedral`（`:108-141`）→ `DoMidgameSave(CATHEDRALGEON)` + `DelayedLoadCustomLevel(0.5f,"tt_cathedral")`（`:137-138`） | `[源码]` |
| 冠 | `CathedralCrestItem`（`PickupObjectId=305`，GO `2894408304369954781`）；拾取时 `HasCrest=true` 且 **+1 护甲**，**受到任何伤害即掉冠并移除**（`CathedralCrestItem.cs:3-19`） | `[资产]`+`[源码]` |
| 冠的刷新点 | 本轮扫遍 30 个 bundle，只有 `brave_resources_001` 引用该 prefab，**没有找到任何房间把它摆出来** → `未定位`（游戏内是随机祭坛/神殿给，资源侧入口可能在未扫描的注入表里） | `[未定位]` |
| 备选入口 | ①`TeleporterPrototypeItem`有Gungeon→Cathedral源码分支，但现资源阈值遮蔽，实际不可达（见6.2）；②Oubliette 里还有 `Cathedral Crest Room` 注入（`sharedInjectionData`=`Sewers Common Injection Data`，`exactRoom=Cathedral_Special_CrestRoom`，`placementRules=[1]`，`chanceToLock=0.5`，前置 `DEMO_MODE`）——**给走下水道路线的人补冠** | `[资产]` |
| 目标 tileset | 8 (CATHEDRALGEON)，`GetNextTileset(CATHEDRALGEON)=MINEGEON` → 打完回主线 3 层 | `[源码]` `GameManager.cs:954-968` |

### 3.3 Rat's Lair（`ss_resourcefulrat`，社区「3.5」）

两个地下入口通向同一场景；Mines表面活板门是地下入口A的上游，不是绕过咬痕锁的第三条直达路线：

| # | 入口对象 | 位置 | 门禁 | 证据 |
|---|---|---|---|---|
| A | `ResourcefulRat_MinesGrate`（`SecretFloorInteractableController`，pid `-5518004536912230917`） | `ResourcefulRat_SecondSecretRoom_01`（cat 6，Mines） | `WorldLocks` 1 把 **`lockMode=1`(RESOURCEFUL_RAT)**、`UnlockAnimName=resourcefulrat_lock_open`；进入时消耗背包里的 `SpecialKeyItem`（**咬痕钥匙**，`PickupObjectId=316`） | `[资产]` `InteractableLock.cs:187-198` |
| B | `SewersRatExit`（pid 同族） | `SewersToResourcefulRat_Room`（cat 5 SPECIAL，Oubliette） | 1 把 `lockMode=1` 的锁（同样吃咬痕钥匙） | `[资产]` |
| C（A的上游） | `ResourcefulRat_MinesTrapdoor`（`ResourcefulRatMinesHiddenTrapdoor`，pid `-7215646904070512659`） | 由 `Dungeon.PlaceRatGrate()` 在 **Mines** 的随机地面生成（`Dungeonator/Dungeon.cs:433-437,1213-1217`） | ①生成要求`BLACKSMITH_BULLET_COMPLETE`（`:435`）；②`Lock` 是 `lockMode=0`(NORMAL) → 1 把普通钥匙；③爆炸/空包分别 +0.125/+0.5、均封顶0.3，仍需正常揭土至1才 `Open()`；打开后创建同层三房簇并设置坑落点，地下仍需A的咬痕锁（`ResourcefulRatMinesHiddenTrapdoor.cs:118-140,245-310,311-398`） | `[资产]`+`[源码]` |

- 房间结构（`ResourcefulRatLair_flow`，56 节点）：`ResourcefulRat_Entrance`(cat7) →
  **`RAT_BASE` 迷宫**（`ResourcefulRatMazeSystemController`：方向序列由
  `GameManager.GetResourcefulRatSolution()` 依 **本机 deviceUniqueIdentifier 哈希**生成，6 步、无回头；
  前两次错误各进入临时失败房；已有errors≥2后再次离开时进入 `RAT_FailRoom_Elevator` 永久失败分支（`ResourcefulRatMazeSystemController.cs:152-159`））→ 6 个居住房 → `ResourcefulRatRoom01`(cat3 BOSS) →
  `MetalGearRatRoom01`(cat3，拳击) → `baby_dragun_room_001`(cat6，`RatJailDoor` `lockMode=3` RAT_REWARD) →
  `ResourcefulRat_RewardRoom_01`(cat5，4 只 `ChestIdentifier=RAT` 的鼠箱 + 8 座固定物品台，同样吃 RAT_REWARD 锁) →
  `ResourcefulRat_DepartureSplitHallway` → 两个出口。
- 出口（都是 cat8 EXIT）：`Rat Exit Catacombs` 内 `Elevator_Departure_Rat`（`UsesOverrideTargetFloor=1`，
  `OverrideTargetFloor=32`）→ `tt_catacombs`；`Rat Exit Forge` 内 `Elevator_Departure_Rat_Forge`（override 64）→ `tt_forge`。
  因为当前 `LevelOverrideState=RESOURCEFUL_RAT`，**不会写中途存档**（`ElevatorDepartureController.cs:315-330`）。
- 咬痕钥匙316用于地下`RESOURCEFUL_RAT`锁，商店按 `AMOUNT_PAID_FOR_RAT_KEY` 累计到1000出售（`ShopItemController.cs:58-72,320-336,505-546`）；确切进货表资源仍未定位。
- 拳击结束按 `Opponent.NumKeysDropped` 最多掉6把**鼠奖励钥匙727**（`PunchoutController.cs:560-585`、`GlobalItemIds.cs:49`），增加 `ResourcefulRatKeys`、用于`RAT_REWARD`门/鼠箱；不是咬痕钥匙，不能用来替代入口钥匙。

### 3.4 R&G Dept.（`tt_nakatomi`，用户举例的「膛室 4.5」）

| 项 | 内容 | 证据 |
|---|---|---|
| 入口 | **不是门，是 Hollow 商店的售价坑**：在 `CATACOMBGEON` 的 `STANDARD_SHOP`/`WEIRD_SHOP` 房里掉进坑 | `PlayerController.cs:5651-5654` `[源码]` |
| 前提 1 | 坑要**先被打开**：`SellCellController.HandleSellPitOpening()` 要求 `m_thingsSold>=3 && m_masteryRoundsSold>0`（**至少卖 3 件且其中含 1 枚 Master Round**），且 tileset 必须是 `CATACOMBGEON`；打开后把坑格 `fallingPrevented=false` | `SellCellController.cs:64-118,196-203` `[源码]` |
| 前提 2 | 卖货台本身要是「爆炸款」：`DungeonPlaceable.SelectVariantByWeighting` 在 `CATACOMBGEON && MasteryTokensCollectedThisRun>0` 时才允许抽到 `SellPit` 变体 | `DungeonPlaceable.cs:551-582` `[源码]` |
| 前提 3 | 该特殊房注入 `Sell Creep (Nakatomi)` 带 `RequiresMasteryToken=1`、`chanceToSpawn=100`、`placementRules=[1]` | `[资产]` `base_catacombs` |
| 落点 | `LevelToLoadOnPitfall="tt_nakatomi"` → 掉坑协程先 `DoMidgameSave(OFFICEGEON)` 再 `LoadCustomLevel("tt_nakatomi")` | `PlayerController.cs:6108-6119` `[源码]` |
| 层内 | `FS4_Nakatomi_Flow` 单线 14 房：`OFFICE_01_Entrance_Closet`(cat7) → 办公区 → `OFFICE_13_Fire_escape_01` → **`HelicopterRoom01`(cat3 BOSS)** | `[资产]` |
| 离开 | ①`HelicopterLadder`（`UsableBasicWarp`，`IsHelicopterLadder=1`）把玩家传送到 Boss 房中心（`UsableBasicWarp.cs:66-76`）；②打完直升机：`HelicopterDeathController.HandleFlightPitfall()` 给所有玩家设 `LevelToLoadOnPitfall="tt_forge"` 并强制坑内坠落 → **直接落到 Forge**（`HelicopterDeathController.cs:103-128`） | `[源码]` |

> 这就是「4.5」的来历：入口在 4 层商店、出口是 5 层 Forge，UI 却只会写 `Chamber ???: R&G Dept.`
> （`DungeonFloorName=#NAKATOMI_SHORTNAME_V1`，`LevelNameUIManager.cs:70`）。另两个本地化别名
> `#NAKATOMI_SHORTNAME_V2="R&D"`、`_V3="ACCOUNTING"` 本轮未找到代码引用 → `未定位`。

### 3.5 Bullet Hell（`tt_bullethell`，真·第 6 层）

不是隐藏 customFloor，而是 `dungeonFloors[6]`；入口是 **Forge 尽头的「虚空之幕后」**：

| 步 | 内容 | 证据 |
|---|---|---|
| 1 | 杀 Dragun → `DraGunRoomPlaceable.ExtendDeathBridge()` 放桥（`DraGunDeathController.cs:122-126`） | `[源码]` |
| 2 | 走进 `Exit_Room_Forge`（cat8），撞上 `ForgeToEndTimesWarpPoint`（`BulletVeilController` + `WarpPointHandler warpTarget=4`，pid `-6081912159582394866`）→ 与 `WarpDoerExtreme`（`OnlyReceiver=1`，pid `711107113754298938`）配对传送 | `[资产]` |
| 3 | 传送落点是 **`EndTimes_Chamber`**（cat2 特殊节点，pathId `5440270934315317790`）里 `EndTimes` 预制体；`OnWarping` → `ActivateEndTimes()` 置 `Dungeon.IsEndTimes=true`（→ `LevelOverrideState.END_TIMES`），关 HUD/小地图、播 End Times 音乐 | `BulletVeilController.cs:134-161` `[源码]` |
| 4 | 同一 `EndTimes_Xform` 下挂着 `G_CacheOfTheAmmulich`（`ArkController`）、`VFX_HellHole`（`HellDragZoneController`） | `[资产]` |
| 5 | **黑洞门禁**：`AllCorePastsBeaten()`（= Pilot/Convict/Soldier/Guide 四人的 `KILLED_PAST`，`GameStatsManager.cs:625-628`）**且** (`不是 Gunslinger` 或 `GUNSLINGER_UNLOCKED`) **且** (`不是随机枪模式` 或 `BOSSKILLED_LICH`)；首次（`TIMES_REACHED_BULLET_HELL==0`）或「Eevee+四 Past 齐+未解锁 Gunslinger」→ 触发区走进去；否则洞可见、靠近 2.5 内被拖入 | `HellDragZoneController.cs:32-52,94-104,164-182` `[源码]` |
| 6 | 被拖入 → `DoMidgameSave(HELLGEON)` + `DelayedLoadNextLevel()`（`nextLevelIndex` 已推到 6） | `HellDragZoneController.cs:140-144` `[源码]` |
| 7 | 同一个 `EndTimes_Chamber` 里的 `Ark`（骨灰匣）是**打 Past 的入口**，见 §5 | — |

- `TIMES_REACHED_BULLET_HELL>=1` 时 `EndTimes` 还会生成 `CryoButton`（冰电梯），按它 → 存 `HELLGEON` 回角色选择（`HellDragZoneController.cs:52-68,133-139`）。
- 因为 `HELLGEON` 在 `DelayedLoadMidgameSave` 的 switch 里**没有分支**，走 default → `DelayedLoadNextLevel`；
  正确层号由 `FinalIntroSequenceManager.cs:766` 的 `GetTargetLevelIndexFromSavedTileset(HELLGEON)=6` 先设好。

## 4. 运行模式（不是路线，但改变可达集合）

| 模式 | 触发 | 影响 | 证据 |
|---|---|---|---|
| SHORTCUT | Breach 电梯选中某层并踩下 | `CurrentGameMode=SHORTCUT`、`LastShortcutFloorLoaded=1..4`、直接 `DelayedLoadCustomLevel(tt5/tt_mines/tt_catacombs/tt_forge)`；本层入口房额外刷 `Merchant_Rat_Placeable` | `ShortcutElevatorController.cs:286-360`、`DungeonData.cs:390-402` `[源码]` |
| BOSSRUSH | 同上选 `bossrush!`（`requiredFlag=30400`，即四条捷径全开） | `CurrentGameMode=BOSSRUSH`，`SetNextLevelIndex(1)`，逐层 `InstantLoadBossRushFloor(1..5)` = Castle→Gungeon→Mines→Hollow→Forge；Dragun 死 → `SHERPA_BOSSRUSH_COMPLETE` + 胜利页 | `ShortcutElevatorController.cs:320-328`、`GameManager.cs:1838-1898`、`DraGunDeathController.cs:164-178` `[源码]` |
| SUPERBOSSRUSH | 选 `superbossrush`（`requiredFlag=30021`，档位表见 `shared_auto_002` 的 `definedShortcuts`） | 8 层：Castle→Sewer→Gungeon→Abbey→Mines→Hollow→Forge→**Bullet Hell**；Infinilich 死 → `SHERPA_SUPERBOSSRUSH_COMPLETE` | `GameManager.cs:1842-1872`、`InfinilichDeathController.cs:259-270` `[源码]` |
| Challenge / Mega | 前厅 Daisuke 对话（`SetExoticPlayerFlag.SetChallengeModTrue/SetMegaChallengeModeTrue`） | `ChallengeModeType`；每层按 `ChallengeFloorData` 抽 min/max 条挑战，进战斗触发；直播者剪影 `ChallengeModeRibbon` | `HutongGames.PlayMaker.Actions/SetExoticPlayerFlag.cs:20-36`、`ChallengeManager.cs:157-289` `[源码]` |
| Rainbow | 前厅 Bowler 对话（`ToggleRainbowRun`） | `rainbowRunToggled`；`IsRainbowRun` 在 FOYER/TUTORIAL/CHARACTER_PAST 恒 false；箱子变彩虹箱、Bowler 现身、`BOWLER_RAINBOW_RUN_COMPLETE` | `SetExoticPlayerFlag.cs:38-52`、`GameStatsManager.cs:96-106`、`Chest.cs:503-510` `[源码]` |
| Turbo | 前厅 Tonic（`ToggleTurboMode`） | `isTurboMode`，敌人移速/冷却/唤醒缩放；`TONIC_TURBO_MODE_COMPLETE` + 成就 `COMPLETE_GAME_WITH_TURBO_MODE` | `SetExoticPlayerFlag.cs:74-100`、`AIActor.cs:1139-1176,3002-3006` `[源码]` |
| Gun Game / Blessed | 前厅 Sorceress（`SetGunGameTrue`） | `CharacterUsesRandomGuns=true` **并删光除第 0 把以外的枪**；`SORCERESS_BLESSED_MODE_COMPLETE` | `SetExoticPlayerFlag.cs:24-27,89-118`、`AIActor.cs:2999-3003` `[源码]` |
| Paradox / Eevee | Gungeon/Mines/Hollow 生成时 20% 刷 `VFX_ParadoxPortal`（`AnyPastBeaten && !FLAG_EEVEE_UNLOCKED && 非临时 Eevee`） | 交互 → `IsTemporaryEeveeForUnlock=true`（临时宇宙身体） | `Dungeonator/Dungeon.cs:439-443,1204-1211`、`ParadoxPortalController.cs:34-44` `[源码]` |

- **Shortcut 电梯的解锁条件就是四个 `SHERPA_UNLOCK*_COMPLETE` 标志**（`ShortcutElevatorController.cs:172-190` 只把
  `requiredFlag==NONE` 或已置真的条目放进 `availableShortcuts`）。踩电梯时会把**所有**已可用条目的 requiredFlag 置真
  （`:299-303`），这是原版「坐一次电梯就把该段捷径记成已开」的行为。
- `SHERPA_HAS_UNLOCKED_BOSSRUSH/SUPERBOSSRUSH`（30020/30021）在 `decompiled/` 里**只有声明没有 C# 读者**
  → 这两个标志由 prefab FSM 读写，`[未定位]`（本轮不反编译 PlayMaker 资产）。

## 5. 终点分支：Ark（骨灰匣）与「打 Past」

`EndTimes_Chamber` 里的 `G_CacheOfTheAmmulich`（`ArkController`，pid `4234930682669812530`）
是 `EndTimes` 预制体的子物体（`EndTimes_Xform` 17 个子节点之一），**只有走 §3.5 的虚空之幕进来才存在**；
`ArkController.Update` 在非 `END_TIMES` 时早退（`ArkController.cs:61-64`，只影响视差），
`Interact` 本身无状态门槛（`:112`）。
打开后进入瞄时针小游戏：把准星对准**自己**（`CheckPlayerTarget`，0.625 单位内）或**地狱裂缝**
（`CheckHellTarget`，仅当 `AllCorePastsBeaten()`）并按住 4 s（`ArkController.cs:313-405`）。

| 命中 | 结果 | 证据 |
|---|---|---|
| 地狱裂缝（四 Past 齐） | `DoMidgameSave(HELLGEON)` + `LoadCustomLevel("tt_bullethell")` | `ArkController.cs:333-337,418-422` |
| 自己 + CoopCultist | `IsCoopPast=true`，`fs_coop` | `:423-427` |
| 自己 + Gunslinger 且剧情完成 | `IsGunslingerPast=true`，**`tt_bullethell`**（真·双 Lich 路线） | `:429-435` |
| 自己 + 其它角色且剧情完成 | `DoMidgameSave(FINALGEON)` + `fs_<char>`（Pilot/Convict/Guide/Soldier/Robot/Bullet） | `:436-472` |
| 自己但剧情未完成 | 直接开胜利/死亡书（无 Past） | `:475-483` |

> 顺序敏感：先判**玩家**（主玩家，其次合作二号），只有两者都没命中且 `AllCorePastsBeaten()` 才判地狱裂缝
> （`:326-337`）。所以四 Past 齐的档位下，准星放在自己身上仍是「打本角色 Past」，放空处对准裂缝才是去 Bullet Hell。

- 「剧情完成」= `BLACKSMITH_BULLET_COMPLETE && PrimaryPlayer.PastAccessible`
  （`ArkController.CharacterStoryComplete`，`:523-526`）。`PastAccessible` 只由 `BulletThatCanKillThePast.Pickup` 置真
  （`BulletThatCanKillThePast.cs:38`），即**铁匠修好的「能杀过去的子弹」**；`BLACKSMITH_BULLET_COMPLETE`
  由铁匠收齐 5 件子弹零件后置真。
- 7 个 `fs_*` 场景各自只有一条 `Ending_Scenario_*_Flow`，层名/副标题各不相同（`#HEGEMONYSPACE_NAME`、
  `#NIGHTCLUB_NAME`、`#SCIENCELAB_NAME`、`#NAZICASTLE_NAME`、`#FOYER_NAME`+`#COOPEND_DESC`、
  `#TERMINATOR_NAME`、`#BULLETPAST_NAME`），全部 `LevelOverrideType=5`、tileset 16384。
- Past 打完置 `CharacterSpecificGungeonFlags.KILLED_PAST`（各 `*PastController`，如
  `ConvictPastController.cs:332`），并 `OpenAmmonomicon(isDeath:true, isVictory:true)`。

### 5.1 Bullet Hell 的三段 Boss 与两个结局

- `LichRoom01`（`shared_auto_001` pathId `-2338695688953118624`）挂 `requiredInjectionData`
  = `Lich Injection Data`，两条 `NO_LINKS` 注入：`megalich → LichRoom02`、`infinilich → LichRoom03`
  （`[资产]`）。即三段是**同一次加载内的三个无连接房间**，由死亡协程把玩家传过去：
  `LichDeathController.HandlePostDeathCR()`（`:108-243`）→ Megalich；
  `MegalichDeathController.OnDeathCR()`（`:104-215`）→ Infinilich。
- `InfinilichDeathController.OnDeathExplosionsCR()`（`:210-350`）：`CLEARED_BULLET_HELL=true`（`:230`）+ 时间隧道 credits；
  `CurrentGameMode==SUPERBOSSRUSH` 时改走 `SHERPA_SUPERBOSSRUSH_COMPLETE` + 胜利页（`:259-270`）。
- **Gunslinger 解锁线**：若主玩家是 `Eevee` 且 `GUNSLINGER_UNLOCKED` 未置真，Infinilich 死亡后
  直接把 `LastUsedPlayerPrefab` 换成 `PlayerGunslinger` 并 `QuickRestart`（`:231-246`，`yield break`，
  不走 credits）→ 下一轮用 Gunslinger 重开。另一条：若本局是 `IsTemporaryEeveeForUnlock`（Paradox 传送门给的
  临时宇宙身体）则正常走 credits 后置 `FLAG_EEVEE_UNLOCKED`（`:279-282`）。
  下一轮 `IsGunslingerPast` 由 Ark 设定 → `LichIntroDoer.DoubleLich=true`（`LichIntroDoer.cs:25`）→
  **两只 Lich 同房**；双杀后 `HandleDoubleLichPostDeathCR` 置 `GUNSLINGER_PAST_KILLED`/`GUNSLINGER_UNLOCKED`
  并播真·Past 立体书（`LichDeathController.cs:261-300`、`TimeTubeCreditsController.cs:53`）。
- Dragun 侧同理有 **Advanced Dragun**：普通 Dragun 血 ≤150（`NearDeathTriggerHealth`）转「濒死」，
  若本局带过 `BabyDragunController`（鼠巢 `baby_dragun_room_001` 的笼子救出的小龙）且它已 `BecomeEnemy`，
  则 `MaybeConvertToGold()` 改成金色强化版（`DraGunController.cs:204-206,407-415,474-520`、
  `DraGunNearDeathBehavior.cs:110-120`）；击杀置 `BEAT_ADVANCED_DRAGUN`。

## 6. 其它会改变可达集合的分支

| 分支 | 触发 | 结果 | 证据 |
|---|---|---|---|
| 教程 | Breach 下方拱门 `Foyer_Archway_Lower_Left`（`FoyerGungeonDoor LoadsCustomLevel=1, LevelNameToLoad=tt_tutorial`） | `tt_tutorial`；**合作模式下该门直接 `return`（进不去）**（`FoyerGungeonDoor.cs:26-31`） | `[资产]`+`[源码]` |
| 教程离开 | `Tutorial Exit` 的 `Elevator_Departure_Tutorial`（`ReturnToFoyerWithNewInstance=1`） | `DelayedReturnToFoyer` | `[资产]` |
| 6.1 Glitch Chest | 箱子初始化：Castle/Gungeon/Mines 且 `NUMBER_ATTEMPTS>10` 且 `BOSSKILLED_BEHOLSTER` 且非教程，`Random.value<0.001`；或 `ForceGlitchChest` | 开箱时 `InjectedFlowPath="Core Game Flows/Secret_DoubleBeholster_Flow"` + `DelayedLoadNextLevel` → **正常推进下一层游标并使用双 Beholster 布局**，没有回退为同层重生成 | `Chest.cs:647-650,1111-1124`、`GameManager.cs:1986` `[源码]`；flow `Secret_DoubleBeholster_Flow`(4 节点) `[资产]` |
| 6.2 Teleporter Prototype | item449实际字段Next/Eye/Special/Boss/Secret分别1%/1%/10%/5%/1%；一次Random按else-if顺序判断 | Next区间在Forge/Hell无动作；Eye需非战斗，否则落Special；Boss阈值0.17在隐藏阈值0.13之前，故现配置隐藏路线不可达。目标不存在不重抽。DOUBLE_TELEPORTERS在Eye/Special/Boss分支按原DidDamage减少冷却 | `TeleporterPrototypeItem.cs:97-213`及实际PickupObjectDatabase[449] `[源码]`+`[资产复核]`；[只读字段结果](evidence-flow1063-20261115/assets-r1.json)，更正初版仅源码推断的“1%隐藏入口” |
| 6.3 Clone | `ExtraLifeItem(CLONE)` 死亡触发 | 满血复活，`SetNextLevelIndex(1 (+LastShortcutFloorLoaded))`，重开本局第 1 层（合作会把幽灵队友拉回） | `PlayerController.cs:3892-3975` `[源码]` |
| 6.4 Quick Restart | 死亡页 Space | 清中途存档，`nextLevelIndex=1 (+LastShortcutFloorLoaded)`；BOSSRUSH 直接回第 1 层；**SUPERBOSSRUSH 按钮被禁** | `GameManager.cs:1187-1263`、`AmmonomiconDeathPageController.cs:628-645` `[源码]` |
| 6.5 继续游戏 | 前厅 Continue（`MainMenuFoyerController.cs:226-243`） | `DelayedLoadMidgameSave`：SEWER→`tt_sewer`、CATHEDRAL→`tt_cathedral`、RATGEON→`ss_resourcefulrat`、OFFICEGEON→`tt_nakatomi`、FINALGEON→`fs_<char>`（Gunslinger→`tt_bullethell`）、其它→`DelayedLoadNextLevel` | `GameManager.cs:1606-1653` `[源码]` |
| 6.6 死亡/掉坑 | `PlayerController.Fall()` | `LevelToLoadOnPitfall` 非空则先黑屏，落地后 `DoMidgameSave`+`LoadCustomLevel`；特殊：Hollow 商店坑 → `tt_nakatomi`，直升机死亡 → `tt_forge` | `PlayerController.cs:5620-5666,6080-6122` `[源码]` |
| 6.7 秘密房 | `SecretRoomBuilder` 按房名/楼层预算决定 `Simple / ShootToBreak / FireplacePuzzle / ComplexPuzzle`，Complex 从 `Dungeon.SecretRoomComplexTriggers` 抽 | 只影响同层资源，不改路线 | `SecretRoomBuilder.cs:600-645`、`SecretRoomManager.cs:185-228` `[源码]` |

## 7. 「Chamber 4.5」这类编号到底怎么来的

- 游戏内层号 = `dungeonFloors.IndexOf(当前层)`（`LevelNameUIManager.cs:66-70`）。
  隐藏层在 `customFloors`，`IndexOf` 返回 **-1** → 显示 `#LEVEL` + `???`。
- 隐藏层的**层名**是各自本地化串：`#SEWERS_SHORTNAME="Oubliette"`、`#ABBEY_NAME="Abbey of the True Gun"`、
  `#NAKATOMI_SHORTNAME_V1="R&G Dept."`、`#RESOURCEFUL_RAT_LAIR_SHORTNAME="???"`。
  于是屏上是 `Chamber ???: R&G Dept.` 这类组合。
- 社区把「4 层与 5 层之间」记成 **4.5**，正好对应「入口在 Hollow、出口在 Forge」；
  同理 Oubliette=1.5、Abbey=2.5、鼠巢=3.5。**游戏数据里没有任何 "4.5"/"1.5" 字符串**
  （本地化全表检索 0 命中），本文件不把它们当官方编号。

## 8. 未定位 / 缺证清单（照实保留）

1. `CathedralCrestItem`（305）的**刷新点**：30 个 bundle 全扫，只有 `brave_resources_001` 引用其 prefab，
   没有房间摆放 → 具体祭坛/神殿入口未定位。
2. 咬痕钥匙（`SpecialKeyItem` 316）的**商店进货表**：`Shop_Key_Items_01` 的 17 个 pickupId 里没有 316；
   `Merchant_Rat` 的 `shopItems` 指向 `shared_auto_002` 外部表（`m_FileID=2`），本轮未解析到该表。
3. `SHERPA_HAS_UNLOCKED_BOSSRUSH(30020)` / `SUPERBOSSRUSH(30021)` 的写入点：C# 里无读者，
   应在 PlayMaker FSM 资产内（未反编译）。
4. `ExitController` 的放置：组件存在，无任何 bundle 引用其 GameObject。
5. Bullet Hell 入口 flow 的 cat0 房 `935938276097439983`：跨 bundle 未解析到名字。
6. `tt_belly/future/jungle/phobos/west` 五个 customFloor 只有测试 flow，是否曾用于正式内容未知。

## 9. 复核方法（可重跑）

```text
UnityPy.load(<游戏>/EtG_Data/StreamingAssets/Assets/<bundle>) → 遍历 MonoBehaviour
  cb.read().m_Script.read().m_ClassName  取脚本类名
  cb.read_typetree()                     取序列化字段
  cb.m_GameObject.m_PathID / .read().m_Name  取对象名
跨 bundle 放置解析：obj.get_raw_data() 里按 pathId 小端 8 字节搜引用方
```

主要资产锚点：`brave_resources_001`（`GameManager` `-8577660782479486955`、
`AAA_BOSS_MANAGER` `5974075702160152746`）、`shared_auto_002`（`Elevator_Departure*`、
`GungeonCrestStairs` `-2708953610059825475`、`Exit_Room_Basic` `-6767730034964588312`、
`Gungeon_Special_CathedralEntrance_01` `5910122994678688577`）、
`shared_auto_001`（`BossTable_*`、`LichRoom01/02/03`）、
`dungeons/base_{castle,mines,sewer,catacombs,forge,nakatomi,resourcefulrat}`、`flows_base_001`（Bossrush flows）。

> 本文所有「源码」行号对应当前 `decompiled/` 快照；资源 pathId 对应本机 Steam 版
> `EtG_Data`。两者均未在本轮实机复验，**不构成任何路线可玩性/同步验收**。
