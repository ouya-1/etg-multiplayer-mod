# #610 fuse1：pin 入口被原生生成证伪，`FusebombRoom01` 是 MINI_BOSS（2026-11-10）

关联 [#610](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/610)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

窗口 `build/native-610-fuse1-20261110`，runner `exit=1`，
`A: FAIL INVALID(fixture:elevator-floor-not-ready)`。
关键行转录见 `fusebomb-pin-refuted-key-lines.txt`。

> **本页推翻我在 #610 票面写的入口方案**：我曾把 `ResolveByName` + `pinBossRoom=true`
> 当成「已做出入口能力」。原生窗证明这条路对 `FusebombRoom01` **走不通**。

## 一、窗口读数

主机侧完整轨迹（`A/player.log`）：

```
pin resolve resolveByName=FusebombRoom01/c340e50c-… category=BOSS loaded=81
pin early-arm armed before generation targetFloor=5
READY native floor 1 seconds=16.2
transport=descend:warp-elevator before=1 after=2     READY native elevator floor 2 seconds=5.1
transport=descend:warp-elevator before=2 after=3     READY native elevator floor 3 seconds=5.6
transport=descend:warp-elevator before=3 after=4     READY native elevator floor 4 seconds=5.7
pin arm-first currentFloor=4 targetFloor=5 pinned=FusebombRoom01/c340e50c-…
transport=descend:warp-elevator before=4 after=5
wait native elevator floor 5 elapsed=10.1 floorCounter=5 currentFloor=0
… 每 10 秒一行，直到 150 秒超时 …
TIMEOUT native elevator floor 5 seconds=150.0
FAIL INVALID(fixture:elevator-floor-not-ready)
```

**第 1–4 层全部正常**（各 5.1–5.7 秒就绪），**只有第 5 层卡死**：
`hostFloorCounter=5` 已是 5，但 `currentFloor=0`、`NativeFloorReady` 恒假。

同窗日志里 Forge 生成失败 **33 次**，全部是同一个 flow：

```
Failed generation iteration on: F5_Forge_Flow_00_CriticalBlacksmith   （×33）
```

`Succeeded generation iteration` 共 5 次（前四层 + Foyer），第 5 层一次也没有。

## 二、根因：`PriorFloorSelectedBossRoom` 是无条件的

`decompiled/BossManager.cs:33-38`：

```csharp
public PrototypeDungeonRoom SelectBossRoom()
{
    if (PriorFloorSelectedBossRoom != null)
        return PriorFloorSelectedBossRoom;      // ← 不看楼层、不看房间类型
    …
}
```

`LoopFlowBuilder.AcquirePrototypeRoom`（`decompiled/Dungeonator/LoopFlowBuilder.cs:1033-1039`）
先判 `node.UsesGlobalBossData`，为真就走 `SelectBossRoom()`。
而 `UsesGlobalBossData`（`decompiled/DungeonFlowNode.cs:92-104`）的条件是
`overrideExactRoom == null && roomCategory == BOSS`——**普通 boss 节点正是这种情况**。

所以我把 `FusebombRoom01` 提前钉进 `PriorFloorSelectedBossRoom` 之后，
**每一层的 boss 节点都拿到了它**，Forge 的 flow 生成校验随即失败；
`GetNewFlowForIteration()` 重抽 flow，但那个静态字段仍然非空，于是无限失败。

**这是夹具的错，不是产品的**。前四层的 boss 节点同样被顶替了，只是那些 flow
碰巧还能生成出来——这也解释了为什么窗口一路跑到第 5 层才炸。

## 三、`FusebombRoom01` 根本不该进 boss 节点

UnityPy 直读 `shared_auto_001`（只读脚本 `build/t610/inspect_fusebomb.py`）：

| 字段 | 值 |
|---|---|
| `m_Name` | `FusebombRoom01` |
| `category` | `3`（`BOSS`） |
| **`subCategoryBoss`** | **`1` = `MINI_BOSS`**（`PrototypeDungeonRoom.cs:29-33`，`FLOOR_BOSS=0, MINI_BOSS=1`） |
| `GUID` | `c340e50c-c1ff-41c8-b9c8-1e8ff3372183` |
| `RoomId` / `QAID` | `33` / `Xb0013` |
| `placedObjects` | 1 项，`enemyBehaviourGuid=39de9bd6…`、`spawnChance=1.0` |

**它是小 Boss 房（MINI_BOSS），不是楼层 Boss 房（FLOOR_BOSS）。**
`BossFixtureFindFloorBossRoom`（`tests/RealPlayBossPresentationFixture.cs:459-462`）明写
只找 `FLOOR_BOSS`，即使生成成功也不会把它认成目标房。

## 四、它到底怎么进图的：注入的 `exactRoom`

`build/t610/inspect_injection.py` 的读数：

```
injection set: Phantom Agunim Injection Data entries= 3 OnlyOne= 1 ChanceToSpawnOne= 1.0
  'Phantom Agunim'      exactRoom=0                     roomTable= 4183391573485353599  rules=[2]
  "Blockner's Revenge"  exactRoom=0                     roomTable=-5771267876350830316  rules=[2]
  "Fuselier's Fuselair" exactRoom=-5236465130894785976  roomTable=0                     rules=[2]   <== FUSEBOOM
```

`-5236465130894785976` 正是 `FusebombRoom01` 的 pathId。三条权重都是 1.0、`OnlyOne=1`，
所以**每个 run 只会被抽到一条**，这条约 1/3。

同时我核了「是不是有 flow 节点用 `overrideExactRoom` 指它」——**没有**：

```
shared_auto_001 overrideExactRoom nodes = 0
shared_auto_002 overrideExactRoom nodes = 0
shared_base_001 overrideExactRoom nodes = 0
flows_base_001  overrideExactRoom nodes = 0
```

所以 #610 票面与 `fusebomb-entry-20261110.md` 里写的
「由注入按 `overrideExactRoom` 指定」**不准确**：它是 `ProceduralFlowModifierData.exactRoom`
（`decompiled/Dungeonator/ProceduralFlowModifierData.cs:33`），
在注入真正落地时把房间放进对应的 flow 节点，而不是某个预制节点自带的 `overrideExactRoom`。

## 五、对 `5:892748981:fresh → FusebombRoom01` 这条基线的更正

`tests/ProbeBossRoutePlan.ps1:180` 那行是 2026-10-25 **生成扫描**的读数
（房间名 + dungeonSha），跑的是自然生成、**不是 pin**。
它证明「这个 seed + fresh 下第 5 层会出现 FusebombRoom01」，
**不证明**「pin 能把它放进去」，也不证明它就是那一层的楼层 Boss 房。
本轮窗口说明后一点是错的：它是 mini-boss，出现在第 5 层的**非 boss 节点**上。

## 六、#610 现在的真实入口缺口

要跑第 2/3 项，需要的是**自然生成 + 走到那间房**，而不是 pin：

1. 不 pin（`pinBossRoom=false`），seed 892748981 + 主机 fresh；
2. 让注入链自己把 `FusebombRoom01` 放到第 5 层的 hub-adjacent 链起点——
   这要求 `OnlyOne` 那一抽恰好选中 "Fuselier's Fuselair"（约 1/3），
   同一 seed 下是否确定，本轮**没有实测**；
3. 跑到第 5 层后按**房间名**在 `dungeon.data.rooms` 里找这间 MINI_BOSS 房，
   再由玩家真的走过去（不是 boss 门，没有 boss 门集合点）。

这三条现有夹具模板都表达不了：模板的 `bossDoorStep`、`BossFixtureFindFloorBossRoom`
的 `FLOOR_BOSS` 过滤、`BossRoomBudget` 的结束条件都绑在「楼层 Boss 房 + boss 门」上。

**#610 第 2/3 项保持不勾**，而且缺的不是跑的次数，是**一条能表达 mini-boss 自然入口的夹具路径**。

## 七、边界与清理

- 真实双端原生窗，私有候选 DLL，未替换正式插件、未部署、未发行。
- 单机双进程，不是异地四人。干净失败，没有伪造 readiness。
- **本轮跑窗前未登记 N/T，不标 `WINDOW`、不据窗口勾任何验收项。**
- 资源读数来自 UnityPy 直读，未经独立复核。
- 本页结论：pin 方案适用性 = **REFUTED**（原生 33 次生成失败 + 资源 `subCategoryBoss=1`）。
- 窗口只保留 `A/player.log`、`fixture-compliance.json` 与本页引用的行；
  其余运行副本、GZip 回放与探针 DLL 在记录后删除。
- 保留：本页、`fusebomb-pin-refuted-key-lines.txt`、
  `fusebomb-pin-refuted-compliance.json`（窗口 `fixture-compliance.json` 原件，
  `pinBossRoom=true`、`seedBaseline=matches`、`driverFiles.lines=115`、`clean=true`）。
  窗口 `build/native-610-fuse1-20261110`（71 MB）整目录删除。
