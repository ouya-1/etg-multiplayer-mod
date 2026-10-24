# #78 route v3（隐藏层入口）需求：交 #86 评审

> 本文件是**需求文档**，不改任何 route 代码、不改 `tests/**` 实现。owner = #86（route 抽象唯一实现者）。
> #78 状态：`BLOCKED(entry-capability)`，与 #81（Oubliette）、#93（Bullet Hell）同类；票保持 open。

## 1. 为什么需要 v3

- Old King 只在隐藏层 **Abbey**（`CATHEDRALGEON`）。`decompiled/GameManager.cs:966` 显示楼层链 `GUNGEON(2)` → `CATHEDRALGEON` → `MINEGEON(3)`。
- 入口方式（不可放宽）：二层特殊房 `CrestDoorController` 祭坛放冠 → `GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.CATHEDRALGEON)` → `GameManager.Instance.DelayedLoadCustomLevel(0.5f, "tt_cathedral")`（`decompiled/CrestDoorController.cs:121-139`）。
- 冠 = `CathedralCrestItem`（`decompiled/CathedralCrestItem.cs`），`GlobalItemIds.CathedralCrest = 305`（`decompiled/GlobalItemIds.cs:21`）。**任何正伤害都会掉冠**：`decompiled/HealthHaver.cs:681-683`。
- 资产侧（UnityPy 只读）：`shared_auto_002` 内特殊房 prefab `Gungeon_Special_CathedralEntrance_01`，其对象 `GungeonCrestStairs` 挂 `CrestDoorController`；`flows_base_001` 的 `SharedInjectionData`/`DungeonFlow` 没有任何 `crest/abbey/cathedral/altar/sarco/secret` 注解字符串 ⇒「该房 100% 生成」**目前只是待观测证伪/证实的假设，不得当结论**。
- 现行 route v2（`tests/fixtures/boss-presentation-template/new_fixture.ps1:20-25`）只产 `kind=elevator-direct`（`elevator → boss-door` 两步，`bossDoorStep=1`、`gatherRequired=true`、`allowRoomClears=false`、`saveAdvance=false`、`multiActor=false`），`TargetFloor` 是电梯层（`ValidateRange(1,8)`）。隐藏层没有电梯路径，**用其它 TargetFloor 生成就是假路线**。

## 2. v3 需要新增的能力（需求，不是实现）

### 2.1 route 段增量字段
- `kind`：在现有词表外新增 `level-load`（一次原生楼层加载）与 `crest-open`（祭坛交互腿）。**入口方式不因层号放宽**：`level-load` 必须显式声明 `targetTileset`。
- `steps[]`：每步带 `kind` / `expect` / `allowRoomClears=false`；`level-load` 步必须写 `expect.tileset = "CATHEDRALGEON"`、`expect.loadMethod = "DelayedLoadCustomLevel"`、`expect.levelName = "tt_cathedral"`。
- `targetTileset`（新，顶层）：隐藏层的 `GlobalDungeonData.ValidTilesets` 值（本票 = `CATHEDRALGEON`）；与 `targetFloor` 互斥，二者必须恰好一个存在。
- `precondition`（新）：`room-generated`（该特殊房本局确实生成）与 `damage-guard`（路线段不受伤）两条。
- `damageGuard`（新）：取值 `off | scripted`；`scripted` 表示驱动在路线段只走位、不开枪不交战，并由收据证明 `damageTakenDuringRoute=0`。

### 2.2 验证器必须**证明**的（不许自报）
验收器（不是驱动自己打印）需能从可观测状态证明下面每条，缺一条即 `INVALID(route-unproven)`：
1. **真的发生了那次 level load**：加载前 `GameManager.Instance.Dungeon.tileIndices.tilesetId` ≠ `CATHEDRALGEON`，加载后（`Dungeon.IsGenerating` 由 true 回 false 之后）== `CATHEDRALGEON`；且该转换伴随一次 `GameManager.DelayedLoadCustomLevel` 调用（可用 Harmony 观测计数，或 `GameManager.Instance.IsLoadingLevel` 的上升沿 + 层级名 `tt_cathedral` 的 `DungeonFlow` 身份）。
2. **祭坛交互真的发生**：`CrestDoorController` 的 `Interact` 被调用一次、其后 `m_isOpen` 由 false 变 true（私有字段，可用反射读）；同时 `player.healthHaver.HasCrest` 由 true 变 false（放冠）。
3. **没走捷径**：`forbidden` 必含 `AIActor.Spawn`（Boss 直生成）、`teleport`、`RunFloorProgression`；收据 `pinUsed=false`、`normalRoomsCleared=0`、`floorProgressionSwitches=(none)`。
4. **没受伤**：`damageTakenDuringRoute=0`（从进入路线段到 Boss 门开启期间的玩家伤害事件计数）。
5. **双端收据同目录**：两端 `roomEntry` 的 `roomName`/`bossGuid` 与 `fixture.json` 一致（旧王：`bossGuid=5729c8b5ffa7415bb3d01205663a33ef`）。

### 2.3 失败码表（新增）
- `route:precondition-unmet` —— `precondition.room-generated` 不成立（本局没生成该特殊房），记 UNCOVERED，不记 FAIL。
- `route:damage-lost-item` —— 路线段掉冠（`damageTakenDuringRoute>0` 且 `HasCrest` 转 false）。
- `route:level-load-missing` / `route:crest-interaction-missing` —— 2.2 的 1/2 条证明不出来。
- `route:forbidden-path` —— 出现 `AIActor.Spawn`/传送/楼层推进。

## 3. 影响文件（建议由 #86 实现；#78 不改）
- `tests/fixtures/boss-presentation-template/new_fixture.ps1`：新增 `-RouteKind level-load`、`-TargetTileset`、`-Precondition`、`-DamageGuard`；`-TargetFloor` 与 `-TargetTileset` 互斥校验。
- `tests/fixtures/boss-presentation-template/{fixture.example.json,route.schema.json,run.ps1}`：schema/词表/预检同步。
- `tests/run_real_play_probe.ps1`：`-RoutePlan` 允许 `level-load`；新增 `-AllowSaveAdvance` 白名单条目（保存推进只允许 `tt_cathedral` 这一次）；收据字段增量。
- `tests/ProbeBossRoutePlan.ps1`：v3 校验（schema、互斥、步序、失败码）。
- `tests/RealPlayBossRoomEntry.cs`：`level-load`/`crest-open` 腿的驱动器（只走位 + 交互；不开枪；不传送）。
- `tests/test_boss_presentation_fixture.ps1`：按 `route.kind` 分派断言 + 2.2 的「证明」检查 + 失败码断言。

## 4. 兼容与迁移
- v2 fixture（`kind=elevator-direct`）行为不变：缺省 `targetTileset`/`precondition`/`damageGuard` 时按 v2 语义处理。
- 新增 `routeSchema` 版本号（建议 `schema: 2` 或 `routeVersion: 3`），旧 fixture 不写即为 v2。
- 双端收据新增字段用「存在才检查」的方式，避免旧证据失效。

## 5. 非目标（本需求不做）
- 不做隐藏层的通用「任意 tileset 跳转」；只支持显式声明的 `level-load`（同一 tileset 的保存推进不算）。
- 不做「自动清路/自动打怪」；路线段必须无战斗。
- 不改变任何产品码（`src/**`）；`ProtocolRevision` 不变。

## 6. #78 侧验收口径
- 等 v3 落地后，#78 的夹具才可生成；在那之前保持 `UNCOVERED(route:no-elevator-path)` + `NEEDS_NATIVE(route:secret-floor-abbey-pending-protocol)`。
- 「该特殊房 100% 生成」必须由**观测**（多次进入的生成率统计）证伪/证实，不得用代码或资产推断当结论。