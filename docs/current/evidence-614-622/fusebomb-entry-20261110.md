# #610 Fuselier：真实宿主是 `Fusebomb`，入口是共享注入条目（2026-11-10）

关联 [#610](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/610)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

`boss-asset-table-20261025.md:96` 给 #105/#610 记的是 `UNVERIFIED(asset:no-prefab —— 12 个
bundle 全扫，无 Fuselier/Fusilier 的 AIActor prefab)`。本轮直读后这条要更正：
**票面名不叫 `Fuselier`，宿主 prefab 叫 `Fusebomb`。**

## 一、宿主与四条地刺

`enemies_base_001`：

| 项 | 值 |
|---|---|
| GameObject | `Fusebomb`，pathId `-8222762618449003094` |
| `AIActor.EnemyGuid` | **`39de9bd6a863451a97906d949c103538`** |
| `TrapSpawnerController` | pathId `-3180554042542272297` |
| `SpawnOnIntroFinished` | `1`（入场演出结束后才开始铺刺） |
| `DestroyOnDeath` | `1` |
| `RoomPositionOffsets` | **`[(13,0),(15,0),(13,2),(15,2)]` —— 4 项，这才是「四具」的依据** |
| `SpawnDelays` | `[1.0, 0.1, 2.0, 0.1]` —— 同 4 项，但只决定每具的等待 |
| `VfxLeadTime` / `AdditionalTriggerDelayTime` | `0.1` / `1.0` |
| `VfxOffset` | `(1.0, 1.75)` |
| `Trap` / `PoofVfx` | 都非空（`m_FileID=1` 的引用） |

> 2026-11-10 更正（独立静态核验）：`SpawnTraps` 的循环上界是 `RoomPositionOffsets.Count`
> （`TrapSpawnerController.cs:71`），`SpawnDelays[i]` 只在 `i < SpawnDelays.Count` 时给出等待
> （`:73-75`）。所以「四条 `SpawnDelays` ⇒ 四具地刺」不成立；补读 `RoomPositionOffsets` 得 4 项，
> 四具成立但依据换成该字段。同轮更正行号：`Start()` :34-46、`OnIntroFinished` :53-59、
> `SpawnTraps` :69-80、`SpawnTrap` :82-102、`DestroyTraps` :104-113、`DestroyTrap` :115-126。

`decompiled/TrapSpawnerController.cs:34-46`：`Start()` 里把 `OnIntroFinished` 挂到
`GenericIntroDoer`、`OnDeath` 挂到 `healthHaver`；`:69-80` 按 `RoomPositionOffsets` 逐项
`SpawnTrap`、其间按 `SpawnDelays[i]` 等待；`:82-102` 每次先 `SpawnManager.SpawnVFX(PoofVfx, …)`、
再按 `VfxLeadTime` `Instantiate(Trap)`，并给
`BasicTrapController.TemporarilyDisableTrap(AdditionalTriggerDelayTime)`；
`:104-126` 死亡时 `DestroyTraps()` 逐具 `DestroyTrap`。所以
「四具地刺 + 真实 poof + 销毁」这条对应的是**同一具 `Fusebomb` 上的原生控制器**，
不是某个名叫 Fuselier 的敌人。

## 二、入口：共享注入条目 "Fuselier's Fuselair"

`shared_auto_001` 的 `Phantom Agunim Injection Data`（pathId `-8057541955761144696`，
`SharedInjectionData`）里三条 `InjectionData`：

| annotation | `exactRoom` | `roomTable` | `placementRules` | `chanceToSpawn` | `selectionWeight` | `OncePerRun` | `DEBUG_FORCE_SPAWN` |
|---|---|---|---|---|---|---|---|
| Phantom Agunim | 0 | `4183391573485353599` | `[2]` | 1.0 | 1.0 | 0 | 0 |
| Blockner's Revenge | 0 | `-5771267876350830316` | `[2]` | 1.0 | 1.0 | 0 | 0 |
| **Fuselier's Fuselair** | **`-5236465130894785976`**（=`FusebombRoom01`） | 0 | `[2]` | **1.0** | 1.0 | 0 | 0 |

`decompiled/Dungeonator/ProceduralFlowModifierData.cs:10-21` 的
`FlowModifierPlacementType`：ordinal 2 = `HUB_ADJACENT_CHAIN_START`（`:14`）；
`GetPlacementRule()`（`:79-82`）从 `placementRules` 里随机取一项，单元素 `[2]` 因而确定为 2。

> 2026-11-10 更正（独立静态核验）：原先写的「这条注入**每个 run 都会生效**」是错的。
> `OnlyOne` 置位时三条**不是各自独立判定**：`LoopFlowBuilder.HandleNodeInjection` 先打乱、
> 用 `ChanceToSpawnOne` 卡整组（`LoopFlowBuilder.cs:433-455`），再按 `selectionWeight`
> 汇总（`:458-464`）**只挑一条**。三条权重都是 1.0 ⇒ 这条被选中约 1/3，不是每个 run。
> `chanceToSpawn = 1.0` 只说明它自己那一关的 RNG 不会失败，
> `PrerequisitesMet` 对空数组 + `RequiresMasteryToken = false` 返回 true（`:60-77`）只说明
> **永远有资格**，不说明**一定被抽到**。之后还有一道放置校验（`LoopFlowBuilder.cs:396-398`、
> `:423` 的 `return flag3`），可以在 RNG 之后再把它否掉。

顺带一条对入口结构更关键的事实：`LoopFlowBuilder.AcquirePrototypeRoom`
（`decompiled/Dungeonator/LoopFlowBuilder.cs:1025-1036`）的分支顺序是
`node.UsesGlobalBossData → BossManager.SelectBossRoom()`，**否则才看 `node.overrideExactRoom`**。
`BossManager.SelectBossRoom()` 自身（`decompiled/BossManager.cs:33-90`）只从
`BossFloorData` 的 `TargetRoomTable` 里按权重抽房。也就是说
**`FusebombRoom01` 是被注入按 `overrideExactRoom` 指定的，不经 `BossManager`**——
夹具里 `RealPlayBossRoomEntry.Resolve` 只遍历 `BossFloorData`，刻意找不到它，
`BossManager.PriorFloorSelectedBossRoom` 那条 pin 通道对这条路线也不生效
（`BossManager.cs:34-37` 只在 `SelectBossRoom()` 被调用时才有意义）。

## 三、这对 #610 意味着什么

- 票面「Fuselier 入场四具动态地刺及死亡烟尘未同步」的**生产者**现在有确定身份：
  `Fusebomb`（guid `39de9bd6a863451a97906d949c103538`）+ `TrapSpawnerController`。
  产品侧 `src/EtgMultiplayerFuselierTraps.cs` 接的正是这个控制器
  （`AccessTools.Field(typeof(TrapSpawnerController), "m_traps")`、
  `SpawnTrap`/`DestroyTrap` 的 postfix）。
- **入口已经有实测过的路线**：`tests/ProbeBossRoutePlan.ps1:180` 里
  `'5:892748981:fresh' → room=FusebombRoom01, dungeonSha=313D769E`
  是 2026-10-25 的生成扫描实测基线（`build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv`，
  该目录现已退役）。也就是说：**第 5 层（Forge）+ seed 892748981 + fresh 存档**会把这个房间抽出来。
  现役 `elevator-direct` 模板的楼层/种子口径能表达它，不需要新的 route kind。
  这与 #83（Glitch Chest）/ #81（Oubliette）不同——那两条靠宝箱/坑，与电梯无关。
- RV：这条路线是**注入链带来的**，不是 Forge 的 Boss 门。房间 `category = 3`（`BOSS`，
  `decompiled/PrototypeDungeonRoom.cs:15`）、`placedObjects[0].enemyBehaviourGuid = 39de9bd6…`
  且 `spawnChance = 1.0`、`placedObjectPositions = (13,17)`、房间 30×23
  ⇒ 它是「主厅相邻链起点」上的一间**按 exactRoom 指定**的 boss 房。
  所以它和 `MeduziRoom01` 那种「BossManager 抽出的 boss 房」在夹具里**不是同一条入口**：
  `RealPlayBossRoomEntry.Resolve` 走 `BossFloorData`，对 `FusebombRoom01` 返回 false，
  `Arm(PriorFloorSelectedBossRoom)` 也不生效（见上一节末的 `AcquirePrototypeRoom` 分支）。
- 但**它只在 fresh 下成立**：同一 seed 的 `5:892748981:unlocked` 抽到的是 `DraGunRoom01`
  （`:181`）。现役 Past/Boss 夹具用的是 `FreshHost=$false` + 正式存档，
  所以照搬那套会抽不到这一间；要跑 #610 必须用 fresh 存档口径，或另找 unlocked 下的 seed。
- 之前把「12 个 bundle 全扫无 Fuselier prefab」读成「不可达」是**名字错**导致的：
  宿主叫 `Fusebomb`，而它在资源里完全存在、房间也在 seed 基线里被实测抽出来过。

## 三之二、要跑 #610 还缺什么（尚未实现）

第 2/3 项要的原生窗，最小缺口有三条，都不是「照模板生成」：

1. **路由入口**：现役夹具的 boss 房选择只有 `BossManager.SelectBossRoom()` 一条路
   （`tests/RealPlayBossRoomEntry.cs:196-236` 只遍历 `BossFloorData`）。
   `FusebombRoom01` 由 `overrideExactRoom` 指定，需要在夹具里另加一条
   「按房间名/guid 直接钉住生成节点」的入口，或改走真实的注入链（后者要跑完整次生成）。
2. **fresh 存档口径**：`run_real_play_probe.ps1:1485` 的 `$useProgression` 在
   `-FreshHost` 时给的是**客机** fresh、主机换代存档；要主机 fresh 必须
   `-FreshHost` 且不给 `-HostSaveDirectory`，与现役 Past 夹具的取法相反。
3. **驱动**：四条地刺按 `SpawnDelays=[1.0,0.1,2.0,0.1]` + `VfxLeadTime=0.1` 展开，
   `AdditionalTriggerDelayTime=1.0` 期间不可触发；判据要分开记「出生时刻 / poof 先后 /
   触发可用 / 死亡回收」四段，并同时读主机 `m_traps` 与客机副本。

## 四、边界

- 全部是 UnityPy 直读 bundle + `decompiled/` + 现有 seed 基线表；**未启动游戏、
  未跑窗口、未改产品**。
- `5:892748981:fresh → FusebombRoom01` 是 2026-10-25 的**生成扫描**基线（房间名 + dungeonSha），
  那次扫描**没有**进入房间、没有打这具怪、没有观察四条地刺。
- `HUB_ADJACENT_CHAIN_START` 具体落在第 5 层的哪条链、与 Forge 的 Boss 门是不是同一间房，
  仍要实测。
- #610 的第 2/3 项保持不勾。

## 五、独立静态核验

2026-11-10 由只读、无 shell 的独立 verifier 复核，它对本文的判定：

| 子项 | 判定 |
|---|---|
| `TrapSpawnerController` 生命周期（intro/death/poof/销毁） | **CONFIRMED**（行号已按它的读数更正） |
| 「四条 `SpawnDelays` ⇒ 四具地刺」 | **REFUTED**（循环上界是 `RoomPositionOffsets`；补读后四具成立） |
| ordinal 2 = `HUB_ADJACENT_CHAIN_START`、`GetPlacementRule` 单元素确定 | **CONFIRMED** |
| 「注入每个 run 都生效」 | **REFUTED**（`OnlyOne` 只挑一条，约 1/3） |
| 「电梯直入表达不了这条路线」 | **REFUTED**（`ProbeBossRoutePlan.ps1:180` 已有 seed pin） |
| 产品侧 `EtgMultiplayerFuselierTraps.cs` 接的正是 `TrapSpawnerController` | **CONFIRMED**，并注明 hook 比 `Fusebomb` 更宽：接受**任意** `Trap` 非空的 `TrapSpawnerController`，不按名字/guid 过滤 |
| `FusebombRoom01` 已被测试 pin | **CONFIRMED** |
| guid `39de9bd6a863451a97906d949c103538` 出现在 `src/` 或 `tests/` | **REFUTED**（只在 docs 资源清单与本文） |
| 资源侧全部字段值（prefab 名、pathId、delay、注入字段） | **UNVERIFIABLE**（verifier 无 UnityPy/执行能力，只有本文作者的直读） |

它同时指出：地刺是否真的在原生运行中出生/poof/销毁、在第几层哪个 seed 上，**完全没有实测**；
最近的东西只是那条 seed 路线记录，那不是对地刺的观察。

