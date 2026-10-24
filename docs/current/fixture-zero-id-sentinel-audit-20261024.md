# 跨票「0 当哨兵」夹具审计（2026-10-24，a3 只读）

范围（29 个文件）：`tests/RealPlayBossPresentation*.cs`、`tests/RealPlayRoomSnapshotFixture.cs`、`tests/RealPlayBossRoomRestore*.cs`、`tests/RealPlayProjectileInstance*.cs`、`tests/BossPresentationProbeGuard.cs`。

方法：逐文件全量 grep `(!=|==|>=|<=|>|<)\s*0`、`<\s*1`、`id\s*\+\s*1`，共 1,151 行原始命中；再按“标识符确实是实体/线路 id（enemy wire id、replica id、probe entry id）”筛出下表逐行读上下文判定。计数、数组下标、可见性位、材质/精灵/进程/Unity instance id、字符串偏移不计入“0 当哨兵”判定。

结论先行：
- **确认 BUG 2 处**：#77 的 BulletKing 驱动（`BossPresentationKingRegistered`，0 既是合法 id 又是“未登记”哨兵）；#87 的 Mineflayer 驱动（`myBellId > 0`，首只铃铛 id=0 时误失败）。
- **#88 Treadnaught / #92 Dragun 的驱动不在 BUG 清单**：它们用 actor 引用或 -1 哨兵，0 被当合法 id；本审计**不提供**用“0 当哨兵”重判这两票 INVALID 的依据。
- `tests/RealPlayBulletKingInstance.cs:310-314`（已接受的 #30 配方）用 actor 引用判断登记，是新 #77 驱动应回退到的正确形状。

## 1. 确认 BUG

| 文件:行 | 该行原文 | 判语 |
|---|---|---|
| `tests/RealPlayBossPresentationBulletKing.cs:1198` | `private bool BossPresentationKingRegistered(out int id)` | BUG：方法契约把 `0` 当“未登记”，但产品 `enemyStates` 的 wire id 从 0 起 |
| `tests/RealPlayBossPresentationBulletKing.cs:1200` | `id = 0;` | BUG：初始值与合法 id 0 重叠 |
| `tests/RealPlayBossPresentationBulletKing.cs:1209` | `return id != 0;` | BUG：命中合法 id 0 时返回 false |
| `tests/RealPlayBossPresentationBulletKing.cs:1318` | `int kingId = 0;` | BUG：调用方沿用 0 哨兵 |
| `tests/RealPlayBossPresentationBulletKing.cs:1324` | `if (kingId == 0)` | BUG：注册成功（id=0）被误判为未登记 |
| `tests/RealPlayBossPresentationMineflayer.cs:1011` | `bool naturalSelected = nat != null && nat.myBellId > 0;` | BUG：`myBellId` 来自 `MineflayerEnemyId`（:492），0 是合法 wire id；首只铃铛 id=0 时 `bellSelected` 误失败 |

BUG 影响：
- #77：首只敌人（本窗唯一 AIActor = Bullet King）分配 id=0；`BossPresentationKingRegistered` 返回 false，10s 后写 `INVALID(registration-precondition)`。A `realplay.log:162` 的 `enemyStates=1 registeredId=0` 正是“已登记但被 0 哨兵读成未登记”。证据：A `player.log:1528` `boss children mapped id=0 guid=ffca… valid=True`；B `player.log:1097/1100/1436` `replica … id=0 guid=ffca…`；产品分配器 `src/EtgMultiplayerEntityIds.cs:12-13` 明写 “0 is a live id, never a sentinel”。
- #87：若本窗第一只铃铛的 wire id 为 0，`naturalSelected` 为 false，`MineflayerCheck("bellSelected", …)` 会失败/写 INVALID；应改为 `>= 0`（与 :484 的 `id < 0` 一致）。

## 2. #88 / #92 复核结论

- **#88 Treadnaught 不命中**：登记等待 `tests/RealPlayBossPresentationTreadnaught.cs:832-840` 直接遍历 `enemyStates` 并比较 `actor` 引用，没有把 id 0 当哨兵。其余 0 比较是 `lastSpriteId` / `replicaHatchFirstSpriteId` 等精灵 id，初始 -1、用 `>= 0`，0 被接受。
- **#92 Dragun 不命中**：`BpDrClientId`（`tests/RealPlayBossPresentationDragun.cs:1031-1048`）对表键用 `>= 0`，无命中返回 -1；`bpDrClientEntryId` 初始 -1（:123），所有入口用 `< 0` 判缺失（:1052/:1053/:1061/:1112/:1145），`states.Contains(id)` 对 0 正常；没有 `id != 0` / `id == 0` 的实体判定。
- 因此 #88/#92 的 INVALID **不能**用本案“0 当哨兵”重判；若它们的收据里出现 `registeredId=0` 或 `id=0` 作为失败原因，再按本清单复核。Mineflayer（#87）与 #77 才需要按 BUG 处理。

## 3. 全量 id 语义清单（OK / 非 wire id）

### 3.1 OK：wire id / replica id 使用 -1 哨兵或 actor 引用，0 被接受

| 文件:行 | 该行原文 | 判语 |
|---|---|---|
| `tests/RealPlayBossPresentationMineflayer.cs:395` | `private int MineflayerEnemyId(AIActor actor)` | OK：找不到返回 -1，0 正常返回 |
| `tests/RealPlayBossPresentationMineflayer.cs:484` | `if (id < 0)` | OK：只拒绝 -1 |
| `tests/RealPlayBossPresentationMineflayer.cs:492` | `round.myBellId = id;` | OK：赋值接受 0（但 :1011 的 `>0` 是 BUG） |
| `tests/RealPlayBossPresentationMineflayer.cs:1114` | `if (row.instanceId != 0 && instances.Add(row.instanceId)) distinct++;` | OK：Unity instance id 非 0，0 是“无对象”哨兵 |
| `tests/RealPlayBossPresentationMineflayerDrive.cs:311` | `return MineflayerEnemyId(mineflayerActor) >= 0;` | OK：接受 0 |
| `tests/RealPlayBossPresentationGull.cs:83` | `private int gullIntroWireId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationGull.cs:623` | `if (id >= 0 && phases != null && phases.Contains(id))` | OK：0 被接受 |
| `tests/RealPlayBossPresentationGull.cs:744` | `if (gullIntroWireId >= 0) return gullIntroWireId;` | OK |
| `tests/RealPlayBossPresentationGull.cs:757` | `if (gullIntroWireId < 0 && phases != null && phases.Count == 1)` | OK |
| `tests/RealPlayBossPresentationGull.cs:764` | `if (table == null || id < 0 || !table.Contains(id)) return null;` | OK |
| `tests/RealPlayBossPresentationGull.cs:771` | `if (states == null || gullIntroWireId < 0 || !states.Contains(gullIntroWireId)) return null;` | OK |
| `tests/RealPlayBossPresentationGull.cs:1511` | `private bool GullHostWireRegistered()` | OK：`return GullHostWireId() >= 0;`（:1513） |
| `tests/RealPlayBossPresentationDragun.cs:123` | `private int bpDrClientEntryId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationDragun.cs:831` | `row.clientChildren = BpDrClientChildParts(bpDrClientEntryId >= 0 ? bpDrClientEntryId : BpDrClientId());` | OK：0 被接受 |
| `tests/RealPlayBossPresentationDragun.cs:1040` | `if (entry.Key is int && (int)entry.Key >= 0) return (int)entry.Key;` | OK：接受 0 |
| `tests/RealPlayBossPresentationDragun.cs:1044` | `if (entry.Key is int && (int)entry.Key >= 0) return (int)entry.Key;` | OK：接受 0 |
| `tests/RealPlayBossPresentationDragun.cs:1052` | `if (bpDrClientEntryId < 0) bpDrClientEntryId = BpDrClientId();` | OK |
| `tests/RealPlayBossPresentationDragun.cs:1053` | `if (bpDrClientEntryId < 0) return null;` | OK |
| `tests/RealPlayBossPresentationDragun.cs:1055` | `if (states == null \|\| !states.Contains(bpDrClientEntryId)) return null;` | OK：0 键可查 |
| `tests/RealPlayBossPresentationDragun.cs:1061` | `if (id < 0) return 0;` | OK |
| `tests/RealPlayBossPresentationDragun.cs:1111` | `int id = bpDrClientEntryId >= 0 ? bpDrClientEntryId : BpDrClientId();` | OK |
| `tests/RealPlayBossPresentationDragun.cs:1112` | `if (id < 0 \|\| !children.Contains(id)) return;` | OK |
| `tests/RealPlayBossPresentationDragun.cs:1144` | `int id = bpDrClientEntryId >= 0 ? bpDrClientEntryId : BpDrClientId();` | OK |
| `tests/RealPlayBossPresentationDragun.cs:1145` | `if (id < 0 \|\| !children.Contains(id)) return best;` | OK |
| `tests/RealPlayBossPresentationOldKing.cs:222` | `private int bossIntroOldKingEnemyId = -1, ...` | OK：只上报，不作 0 判定 |
| `tests/RealPlayBossPresentationOldKing.cs:777` | `bossIntroOldKingEnemyId = bossIntroOldKingPrefab.EnemyId;` | OK：赋值；非哨兵检查 |
| `tests/RealPlayBossPresentationOldKing.cs:1056` | `yield return Wait("Old King native actor registered", delegate {` | OK：:1057-1058 比较 actor 引用，不看 id |
| `tests/RealPlayProjectileInstance.cs:821` | `yield return Wait("projectile instance source registered by product", delegate {` | OK：:822-824 比较 actor 引用 |
| `tests/RealPlayProjectileInstance.cs:946` | `if (instanceWorldIds[i] != 0u) continue;` | OK：产品 projectile id 从 1 起（`src/EtgMultiplayerProjectiles.cs:890` `++nextProjectileId`），0 表示未登记 |
| `tests/RealPlayProjectileInstance.cs:959` | `for (...) if (instanceWorldIds[i] == 0u) return true;` | OK：同上 |
| `tests/RealPlayProjectileInstance.cs:1268` | `for (...) ids = instanceWorldIds[i] != 0u;` | OK：同上 |
| `tests/RealPlayBossPresentationTreadnaught.cs:835` | `foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))` | OK：:836 比较 `state.actor`，不看 id |
| `tests/RealPlayBossPresentationTreadnaught.cs:89` | `public int lastSpriteId = -1;` | OK：精灵 id，-1 缺失，:152 `>= 0` 接受 0 |
| `tests/RealPlayBossPresentationTreadnaught.cs:170` | `public int replicaHatchFirstSpriteId = -1, replicaHatchLastSpriteId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationTreadnaught.cs:171` | `public int replicaGuyFirstSpriteId = -1, replicaGuyLastSpriteId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationTreadnaughtChecks.cs:128` | `int spriteId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationTreadnaughtChecks.cs:152` | `if (turret.lastSpriteId >= 0 && turret.lastSpriteId != spriteId) turret.spriteIdChanges++;` | OK：接受 0 |
| `tests/RealPlayBossPresentationTreadnaughtChecks.cs:465` | `if (state.replicaHatchFirstSpriteId < 0) state.replicaHatchFirstSpriteId = lastSpriteId;` | OK：-1 哨兵 |
| `tests/RealPlayBossPresentationTreadnaughtChecks.cs:470` | `if (state.replicaGuyFirstSpriteId < 0) state.replicaGuyFirstSpriteId = lastSpriteId;` | OK：-1 哨兵 |
| `tests/RealPlayBossPresentationKillpillars.cs:91` | `public int hostId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationKillpillars.cs:101` | `public int replicaId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationKillpillars.cs:870` | `if (...replicaId >= 0 && actor.name == "EtgmEnemy_" + ...replicaId)` | OK：接受 0 |
| `tests/RealPlayBossPresentationKillpillars.cs:1013` | `state.hostId = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationKillpillars.cs:1115` | `if (!state.dead \|\| state.hostId < 0) continue;` | OK：接受 0 |
| `tests/RealPlayBossPresentationKillpillars.cs:1610` | `if (id < 0) return 0;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationKillpillars.cs:1624` | `if (id < 0) return false;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationKillpillars.cs:1712` | `if (dead != null && dead.hostId >= 0 && ...)` | OK：接受 0 |
| `tests/RealPlayBossPresentationRatCase.cs:94` | `public int id = -1;` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationRatCase.cs:642` | `if (row.id < 0) { row.id = Convert.ToInt32(entry.Key, ...); ... }` | OK：-1 缺失 |
| `tests/RealPlayBossPresentationRatCase.cs:648` | `if (ratClientRat != null && ratClientRat.id >= 0)` | OK：接受 0 |
| `tests/RealPlayBossPresentationRatCase.cs:657` | `if (ratClientMech != null && ratClientMech.id >= 0 && ...)` | OK：接受 0 |
| `tests/RealPlayBossPresentationWallmonger.cs:1116` | `int id = -1;` | OK：样本 id 初始 -1；无 0 比较 |
| `tests/RealPlayBossPresentationGlitchBeholster.cs:862` | `for (...) if ((int)bodies[i]["wireId"] < 0) wireIds = false;` | OK：只拒绝负 id，接受 0 |
| `tests/RealPlayBossPresentationGorgun.cs:777` | `if (key == 0) { chosen = entry.Value; chosenKey = 0; break; }` | OK：这是“优先选 slot 0”的采样偏好，不是 id 判空；`chosenKey` 初值 -1 |
| `tests/RealPlayProjectileInstanceArena.cs:493` | `if (RoomId() <= 0) { failure = "arena room id " + RoomId(); return false; }` | OK：`RoomId` 是 1900000000+hash，按构造恒正，不是 0 基 id |
| `tests/RealPlayBossRoomRestoreFixture.cs:1110` | `int processId = 0;` | OK：OS 进程 id 非 0；`0` 只是初始化 |
| `tests/RealPlayRoomSnapshotFixture.cs:493` | `int processId = 0;` | OK：同上 |

### 3.2 非 wire id / 计数 / 索引（不参与判定）

| 文件:行 | 该行原文 | 判语 |
|---|---|---|
| `tests/RealPlayBossPresentationBulletKing.cs:807` | `int id = Convert.ToInt32(entry.Key, ...);` | N/A：读 `bossChildren` 键做记录，无 0 判空 |
| `tests/RealPlayBossPresentationAdvancedDragun.cs:114` | `private int bpAdBabyItemId = -1;` | N/A：item id，非 wire id；-1 缺失 |
| `tests/RealPlayBossPresentationAdvancedDragun.cs:397` | `itemId = -1;` | N/A：同上 |
| `tests/RealPlayBossPresentationAdvancedDragun.cs:425` | `try { itemId = item.PickupObjectId; } catch { itemId = -1; }` | N/A：item id |
| `tests/RealPlayBossPresentationAdvancedDragun.cs:941` | `int advancedId = -1;` | N/A：探测序号，-1 缺失 |
| `tests/RealPlayBossPresentationAdvancedDragun.cs:982` | `if ((row.clientNormal == 0 && ...) \|\| (advancedId < 0 && ...))` | N/A：探测序号 |
| `tests/RealPlayBossPresentationAdvancedDragun.cs:984` | `if (advancedId >= 0)` | N/A：探测序号接受 0 |
| `tests/RealPlayBossPresentationAdvancedDragun.cs:1387` | `BpAdCheck("hostBaby", bpAdBabyItemId > 0 && bpAdBabyAcquired,` | SUSPECT（非 wire id）：`PickupObjectId` 若 0 基，首件会被当缺失；与 #88/#92 无关，需单票确认 item id 基数 |
| `tests/RealPlayBossPresentationBeholsterInstance.cs:211` | `public int ordinal, frame, parts, enemy, bodySpriteId = -1;` | N/A：精灵/行索引；-1 缺失 |
| `tests/RealPlayBossPresentationBeholsterInstance.cs:2125` | `if (row.spawnGunId < 0) gunIdsReal = false;` | N/A：gun 对象 id，-1 缺失 |
| `tests/RealPlayBossPresentationGlitchBeholster.cs:126` | `if (bodyMaterialId == 0 \|\| prefabMaterialId == 0) return false;` | N/A：Unity 材质 instance id 非 0；0 表示“无/单 body” |
| `tests/RealPlayBossPresentationGlitchBeholster.cs:128` | `if (siblingMaterialId != 0 && bodyMaterialId == siblingMaterialId) return false;` | N/A：同上 |
| `tests/RealPlayBossPresentationHighpriest.cs:981` | `if (isHead && spriteId >= 0 && ...)` | N/A：精灵 id，0 可接受 |
| `tests/RealPlayBossPresentationHighpriest.cs:983` | `if (isAmulet && spriteId >= 0 && ...)` | N/A：精灵 id |
| `tests/RealPlayBossPresentationWallmonger.cs:980` | `if (spriteId >= 0) bossPresentationWallmongerEyesSprites.Add(spriteId);` | N/A：精灵 id |
| `tests/RealPlayBossPresentationWallmonger.cs:998` | `if (spriteId >= 0) bossPresentationWallmongerOilSprites.Add(spriteId);` | N/A：精灵 id |
| `tests/RealPlayBossPresentationCannonbalrog.cs:722` | `row.replica = 0;` | N/A：布尔/状态位，不是 id |
| `tests/RealPlayBossPresentationDragun.cs:843`（及 787/885/917/936/969/1005/1015/1023） | `if (row.body == 0) ...` | N/A：可见性位，不是 id |
| `tests/RealPlayProjectileInstance.cs:588` | `if (live[i].Tick != 0) ...` | N/A：起始 tick，不是 id |
| `tests/RealPlayProjectileInstance.cs:608` | `if (i == 0 \|\| sample == 0f) ...` | N/A：索引/速度采样 |
| `tests/RealPlayRoomSnapshotFixture.cs:1473` | `if (byGuid != 0) return byGuid;` | N/A：字符串比较结果，不是 id |
| `tests/RealPlayBossRoomRestoreFixture.cs:508` | `if (value < 0)` | N/A：十六进制 digit，不是 id |
| `tests/RealPlayBossRoomRestoreObserve.cs:176` | `int id = target.GetInstanceID();` | N/A：Unity instance id 非 0 |
| `tests/BossPresentationProbeGuard.cs:114` | `if (fault.Errors == 0)` | N/A：错误计数 |
| `tests/BossPresentationProbeGuard.cs:247` | `row["empty"] = writeCount == 0;` | N/A：计数 |

（其余 1,151 行原始命中为 `Count > 0`、`i == 0`、`Length != 0`、JSON/字符串偏移、浮点阈值等，逐文件已核对，不涉及 id 哨兵；未发现其它 enemy wire id 的 0 判空。）

## 4. 覆盖与未覆盖

- 覆盖：29 个文件全量 grep；上表逐行给出所有 identity-id 判空/赋值/out 参数/+1 写法；BUG 2 处、SUSPECT（非 wire）1 处。
- 未覆盖：没有运行任何夹具（只读）；没有检查 `tests/RealPlayBulletKingInstance.cs` 之外的旧驱动；`PickupObjectId` 的 0 基/1 基未由源码证明，故仅记 SUSPECT，不据此改 #88/#92。
- 处置建议：#77 修 `BossPresentationKingRegistered`（改为 actor 引用或返回 -1/bool；调用方 `kingId` 不再用 0 哨兵）；#87 修 `myBellId > 0` 为 `>= 0`；其余票不需要因 0 哨兵重判。
