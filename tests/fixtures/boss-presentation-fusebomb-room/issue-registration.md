## 原生 Boss 房测试夹具登记

- 关联 Issue：#610（Fuselier 入场四具动态地刺及死亡烟尘）
- `test_id`：`boss-presentation-fusebomb-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-fusebomb-room/`
- 专属观察器：`RealPlayBossPresentationFusebomb.cs`
- 目标楼层：5；房间 `FusebombRoom01`（guid `c340e50c-c1ff-41c8-b9c8-1e8ff3372183`）；
  Boss GUID：`39de9bd6a863451a97906d949c103538`（宿主 prefab 名是 **`Fusebomb`**，
  不是票面写的 `Fuselier`）。
- 路线：`elevator-direct`，主机 `FreshHost=$true`（票面点名：主机 fresh 必须
  `-FreshHost` 且不给 `-HostSaveDirectory`）。
- 出口约定：`boss-door`，`expect.bossGuid` 为上面那个 GUID。
- wrapper：`tests/fixtures/boss-presentation-fusebomb-room/run.ps1`
- 回执：`boss-presentation-fusebomb-room.json`、`boss-presentation-fusebomb-room.trace.log`、
  `A/projectile-instance.json`、`B/projectile-instance.json`。
- 默认 INCOMPLETE。

## 入口为什么需要一条新分支

> **2026-11-10 原生窗 `fuse1` 证伪了本节的 pin 用法，原文保留。**
> `pinBossRoom=true` + 早装臂对 `FusebombRoom01` **走不通**：原生 33 次
> `Failed generation iteration on: F5_Forge_Flow_00_CriticalBlacksmith`，
> 第 5 层 `NativeFloorReady` 恒假（`floorCounter=5 currentFloor=0`），150 秒超时。
> 原因：`BossManager.SelectBossRoom()`（`decompiled/BossManager.cs:33-38`）**无条件**
> 返回非空的 `PriorFloorSelectedBossRoom`，于是**每一层**的 boss 节点都被顶替成这间房。
> 加固事实：`FusebombRoom01` 的 `subCategoryBoss = 1 = MINI_BOSS`（UnityPy 直读），
> 本就不该进楼层 boss 节点。详见
> `docs/current/evidence-614-622/fusebomb-pin-refuted-20261110.md`。
> 下方三段仍是「为什么 `Resolve` 抓不到它」的**有效**说明。

`FusebombRoom01` 由注入条目 `Phantom Agunim Injection Data` 的
「Fuselier's Fuselair」（`exactRoom = FusebombRoom01`、`placementRules=[2] =
HUB_ADJACENT_CHAIN_START`）指定。`LoopFlowBuilder.AcquirePrototypeRoom`
（`decompiled/Dungeonator/LoopFlowBuilder.cs:1033-1039`）先判 `UsesGlobalBossData`
再判 `overrideExactRoom`，所以这间房**不经** `BossManager.SelectBossRoom()`。

现役 `RealPlayBossRoomEntry.Resolve` 只遍历 `BossFloorData`，抓不到它，
`BossRoomPinSelectHook` 也不会被调用。本夹具因此新增
`RealPlayBossRoomEntry.ResolveByName(roomName, …)`——按名字从
`Resources.FindObjectsOfTypeAll<PrototypeDungeonRoom>()` 取原型，
与 `tests/RealPlayProjectileInstanceArena.cs:1683` 同一手法，不新造资源、不改产品。

`BossFixtureResolvePin` 只在 `SelectBossRoom` 返回 false（或 tileset 链算不出来）
且夹具点名了房间时才走这条分支，其余路径字节不变。

## 资源核对（UnityPy 直读 `shared_auto_001`）

`FusebombRoom01`：`category=3(BOSS)`、**`subCategoryBoss=1(MINI_BOSS)`**、
`RoomId=33`、`QAID=Xb0013`、`GUID=c340e50c-c1ff-41c8-b9c8-1e8ff3372183`、
`placedObjects` **仅 1 项**，其 `enemyBehaviourGuid=39de9bd6a863451a97906d949c103538`、
`spawnChance=1.0`。

四条地刺的依据是 `Fusebomb` 的 `RoomPositionOffsets` 4 项（**不是** `SpawnDelays` 条数）。

`overrideExactRoom` 复核：`shared_auto_001` / `shared_auto_002` / `shared_base_001` /
`flows_base_001` 四个包里 **0 个**节点带该字段。所以这间房是
`ProceduralFlowModifierData.exactRoom`（`decompiled/Dungeonator/ProceduralFlowModifierData.cs:33`）
在注入落地时才放进 flow 节点的，不是任何预制节点自带 `overrideExactRoom`——
`fusebomb-entry-20261110.md` 与票面里「注入按 overrideExactRoom 指定」的措辞要按这条更正。

## 跑起来还缺什么（2026-11-10 原生窗后）

要跑第 2/3 项，需要的不是 pin，而是**自然生成 + 走到那间房**：

1. `pinBossRoom=false`，seed `892748981` + 主机 fresh；
2. 注入 `OnlyOne=1` 那抽要选中 "Fuselier's Fuselair"（三条权重各 1.0，约 1/3）；
3. 到第 5 层后在 `dungeon.data.rooms` 里按**房间名**找 MINI_BOSS 房，
   玩家真的走过去（没有 boss 门、没有集合点）。

现有模板三处都表达不了：`bossDoorStep`、`BossFixtureFindFloorBossRoom` 的
`FLOOR_BOSS` 过滤（`tests/RealPlayBossPresentationFixture.cs:459-462`）、
以及以「楼层 Boss 房就绪」为结束条件的预算。**在补齐这条路径之前不要再跑本夹具。**

## 判据（只读产品状态，不另造量具）

- `fuselierTrapSequence`（`EtgMultiplayerFuselierTraps.cs:275` 每发一条记录 +1）：
  主机往上走、客机只在真收到记录时跟着走，两端都读。
- `fuselierTrapOwners` / `fuselierTrapBindings` / `fuselierTrapReplicas`：三段生命周期的存活条目数。
- 输出 `FUSELIER-TRAP-VERDICT`：`firstSeen` / `seqPeak` / `ownersPeak` / `bindingsPeak` / `replicasPeak`。

四段（出生时刻 / poof 先后 / 触发可用 / 死亡回收）的细分判据**尚未实现**；
本夹具目前只回答「这一层到底有没有发生过地刺活动」。票面第 2/3 项仍不勾。
