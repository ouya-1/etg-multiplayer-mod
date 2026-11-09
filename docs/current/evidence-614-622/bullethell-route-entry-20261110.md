# `tt_bullethell` 入口：路由不是阻塞点，夹具门才是（2026-11-10）

关联 [#614](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/614)、
[#615](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/615)、
[#616](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/616)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

三张票的第 3 项都卡在同一条路线：Lich / Megalich / Infinilich 只存在于 `tt_bullethell`。
2026-11-05 的 `lich-route-blocked-20261105.md` 用 **elevator-direct** 试过，停在第 5 层
（`INVALID(fixture:elevator-unavailable) scanned=0`），结论是「结构上不可达」。本轮把那个结论收窄：
**不可达的是「乘电梯」，不是「加载这个场景」。**

## 一、`tt_bullethell` 在普通层表里，可以直接 `LoadCustomLevel`

UnityPy 直读 `EtG_Data/StreamingAssets/Assets/brave_resources_001` 里带 `dungeonFloors` 的那份
GameManager 预制（这是 `GameManager.cs:2423 LoadDungeonFloorsFromTargetPrefab` 的填充源）：

| # | `dungeonSceneName` | `dungeonPrefabPath` | `enemyHealthMultiplier` | `priceMultiplier` |
|---|---|---|---|---|
| 0 | `tt_foyer` | `Base_Foyer` | 1.0 | 1.0 |
| 1 | `tt_castle` | `Base_Castle` | 1.0 | 1.0 |
| 2 | `tt5` | `Base_Gungeon` | 1.3 | 1.2 |
| 3 | `tt_mines` | `Base_Mines` | 1.6 | 1.4 |
| 4 | `tt_catacombs` | `Base_Catacombs` | 1.85 | 1.5 |
| 5 | `tt_forge` | `Base_Forge` | 2.1 | 1.6 |
| 6 | **`tt_bullethell`** | **`Base_BulletHell`** | **2.1** | **2.0** |

`fs_*` 七个 Past 场景**不在**这张表里，它们在 `customFloors`（`FinalScenario_*`）。
所以 `GameManager.LoadCustomLevel("tt_bullethell")`（`GameManager.cs:1465-1530`）走的是
**`dungeonFloors` 分支**、`nextLevelIndex = 7`、`LoadNextLevelAsync_CR`，
和 `tt_forge` 完全同类；而 `fs_soldier` 那种走的是 `customFloors` + `SceneManager.LoadScene`。

由此推出两条对夹具的直接结论：

- **电梯不可达是真，但只是「没有一台从 5 层开到 6 层的电梯」**（`ElevatorDepartureController`
  按 `GetNextTileset` 链走，FORGEGEON 之后那一步在原生流程里由骷髅口/Ark 触发，不是电梯）。
- **直接加载不需要那条链**：现役 `boss-presentation-*-past-room` 夹具的主机侧就是
  `GameManager.Instance.LoadCustomLevel(scene)`（`tests/RealPlayBossPastFixture.cs:434`）。
  把 `scene` 换成 `tt_bullethell` 落到的是普通层表分支，仍应加载出 `Base_BulletHell`。

## 二、真正的阻塞点：夹具的 Past 场景门没有 `tt_bullethell`

`BossFixtureHasPastSceneController()`（`tests/RealPlayBossPastFixture.cs:201-232`）把 scene 映射到
「该场景自己的导演」：`fs_guide→GuidePastController`、`fs_soldier→PastLabMarineController`……
`tt_bullethell` 不在映射里，走到 `:215` 的 `unsupported-scene` →
`:505 INVALID(fixture:past-scene-controller-missing)`。这是**夹具门**，不是产品路由。

同时产品侧也**刻意**不把 `tt_bullethell` 当 Past：
`src/EtgMultiplayerFloors.cs:110-113` 的 `PastSceneNames` 明确不含它，
理由是它在 `dungeonFloors` 里有正常 `nextIndex`（与 `tt_forge` 同类），不需要 Past 的绕行；
`tests/FirstFloorSeatLifecycleTests.cs:473` 也钉了 `nextIndex == 7`、`IsPastScene == false`。

## 三、但 Lich 的表现通道仍然会起来

`src/EtgMultiplayerPastScene.cs:99` 的 `PastSceneDeathTypes` 包含
`LichDeathController` / `MegalichDeathController` / `InfinilichDeathController`；
`PastSceneDeathPrefix` 是挂在**死亡控制器**上的，不依赖场景名。所以主机上 Lich 一死，
`pastSceneActive` 会置真、View/Material/Warp 帧开始发布。这条通道与 `PastSceneNames` 是两件事。

## 四、下一张票要补的入口能力（尚未实现）

要让 #614 的第 3 项有原生窗，需要一份新夹具，最小集合：

1. `fixture.json`：`routeKind = "past-scene"`、`targetFloor = 0`、`scene = "tt_bullethell"`、
   `bossGuid = cd88c3ce60c442e9aa5b3904d31652bc`（Lich，`boss-asset-table` 已核）、
   `expectedRoom = "LichRoom01"`。
2. `BossFixtureHasPastSceneController()` 加一条 `tt_bullethell` 的权威锚——**不能**照抄
   「某 PastController」的做法（原生没有），要么以第一个 `Lich` AIActor 自身为锚，
   要么以 `LichRoom01` 的 `RoomHandler` 为锚；选哪个要先看真机上哪个先可用。
3. 驱动：P1→P2→P3 三段各自的判据（`LichDeathController.HandlePostDeathCR` 的
   HellDrag / `LichRoom02` 搬人；`MegalichDeathController` 的 `LichRoom03`；Infinilich 的
   Clockhair 与结局），以及客机侧读 `PAST-SCENE` 通道的对应量。

第 2 步是**新的入口能力**，不是照模板生成；#93 已经证明这类扩展需要单独一轮。
本轮不写、不跑，也不声称任何一段成立。

## 五、边界

- 本节的一、二、三都是**资源/源码静态读数**（UnityPy 直读 bundle + `decompiled/`），
  **没有**原生窗口、没有启动游戏、没有产品改动。
- 独立静态核验（只读、无 shell）对二/三/四 判 **CONFIRMED**，对一给出
  「源码机制 CONFIRMED，资源表那一半未能独立复核（无执行能力）」；它自己指出
  下一步应由 UnityPy 复核层表——那一半是本文第一节直读的，verifier 没有重做。
- 「`LoadCustomLevel("tt_bullethell")` 能加载出来」是**由层表分支推出**的，不是实测；
  真机上 `Base_BulletHell` 就绪、`Dungeon.IsGenerating` 走多久、Lich 是否在 `LichRoom01`
  生成，都还要实测。
- 三张票的第 3 项保持不勾。

