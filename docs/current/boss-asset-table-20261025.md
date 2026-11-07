# Boss 资产表（Boss 主线 45 票）2026-10-25

> **用途**：任何 lane 开工前取 Boss 的三件事实——`bossGuid(32hex)`、**真实房名**、**层/tileset**——都引用本表，不再各自猜。
> 猜错会直接造成 `INVALID(fixture:seed-baseline-diverged)` / `INVALID(fixture:boss-not-placed)` 或假路线。
>
> **取值边界**：本表**只**从仓库现有离线资料取证（`docs/current/*`、`tests/**`、`decompiled/*`）。不读游戏资源、不启动游戏、不猜、不填占位。
> 每个非 UNVERIFIED 的单元格都必须能按「来源文件+行号」复核。
>
> **`verified` 判定（严格）**：guid **和** 房名都至少有一条**非计划稿**的原始来源（原生日志读数 / 资源实读记录 / 实测观察记录），且行号在本表可查。
> 只有其一成立、或来源本身是计划稿/待执行夹具参数，一律 `unverified`，并在「备注」写清缺哪一项。
>
> **验证方式列**：写取证路径本身（`文件:行号` / 「原生 Resolve how」/「本会话原生收据 run+字段」）。不允许只写 true/false。

## 1. 层 ↔ tileset 权威对应（`decompiled/GameManager.cs:975-986`）

| 层 | tileset | 依据（`decompiled/GameManager.cs`） | 备注 |
| --- | --- | --- | --- |
| 1 | `CASTLEGEON` | :975 `CASTLEGEON => 1` | 城堡 Keep |
| 2 | `GUNGEON` | :976 `GUNGEON => 2` | Gungeon Proper |
| 3 | `MINEGEON` | :977 `MINEGEON => 3` | Black Powder Mine |
| 4 | `CATACOMBGEON` | :978 `CATACOMBGEON => 4` | **Hollow 的 tileset 是 CATACOMBGEON，不是 CATHEDRALGEON**；次序见 :960 `MINEGEON => CATACOMBGEON`、:962 `FORGEGEON => HELLGEON` |
| 5 | `FORGEGEON` | :979 `FORGEGEON => 5` | Forge |
| 6 | `HELLGEON` | :980 `HELLGEON => 6` | Bullet Hell |
| 隐藏（Oubliette） | `SEWERGEON` | :981 `SEWERGEON => 2` | 出口回 2 层；入口证据 `decompiled/SecretFloorInteractableController.cs:10-20,189-203`（见 `docs/current/issue81-prereg.md:21`） |
| 隐藏（Abbey） | `CATHEDRALGEON` | :982 `CATHEDRALGEON => 3` | 出口回 3 层；王冠祭坛路线见 `docs/current/issue78-oldking-prereg.md:133` |
| 隐藏（鼠王巢穴） | `RATGEON` | :983 `RATGEON => 4` | |
| 隐藏（R&G 部门） | `OFFICEGEON` | :984 `OFFICEGEON => 5` | |
| 隐藏（Gunslinger 过去） | `FINALGEON` | :985 `FINALGEON => 6` | |

- 枚举原值（flags）：`decompiled/GlobalDungeonData.cs:7-25`（`GUNGEON=1, CASTLEGEON=2, SEWERGEON=4, CATHEDRALGEON=8, MINEGEON=0x10, CATACOMBGEON=0x20, FORGEGEON=0x40, HELLGEON=0x80, …`）。**不要用枚举数值当层号**，层号只看 `GameManager.cs:975-987`。
- 跨层对照：`tests/FourPlayerBossCasesScenario.cs:3279`（`AuditFloor(1, CASTLEGEON)`）、`:3319/:3321`（`HoldFloor(2, GUNGEON)`）、`tests/FourPlayerAmmocondaScenario.cs:309/:311`（`2, GUNGEON`）——与本表 1/2 层一致，可作回归核对。

### 1.1 `BossTable_XX_<Boss>` 前缀到底是不是层号

- 表名来自 `GenericRoomTable.name`：`decompiled/BossFloorEntry.cs:25,36`（`"Adding valid boss: " + Bosses[i].TargetRoomTable.name + "|" + …`、`"Returning valid boss: " + list[j].TargetRoomTable.name`）⇒ 原生日志那行 `BossTable_XX_Name|1` 的 `BossTable_XX_Name` 就是表资源名，**不是** prefab 名。
- **普通层：前缀 = 层号**，证据三处：
  - `tests/FourPlayerParitySweepScenario.cs:463-464`（`BossTable_01_GatlingGull`、`BossTable_04_Statues`；01=1 层、04=4 层）；
  - `docs/current/enemy-native-presence-inventory-20261019b-run20.md:171`（3 层 Boss 表 `BossTable_03_*`：`Powderskull`/`Tank`/`MineFlayer`）；
  - `docs/current/issue92-dragun-prereg.md:62,164`（同 bundle 有 `BossTable_05_Dragun` ⇒ 第 5 层）。
- **例外：带字母后缀的表属于同 tileset 的秘密/覆盖表，不能只按数字推层**：`docs/current/issue81-prereg.md:21`（`BossTable_01a_Blobulord` = Oubliette/SEWERGEON，不是 1 层）。
- 生成选择逻辑：`decompiled/BossManager.cs:16-31`（按 `AssociatedTilesets` 选 `BossFloorEntry`）、`decompiled/BossFloorEntry.cs:16-40`（按权重选 `IndividualBossFloorEntry`）⇒ **层→tileset→表** 是运行时数据，离线只能靠上述日志/注释/资源读记录取证。

### 1.2 资产级「层↔Boss 表」权威映射（UnityPy 只读实读，2026-10-25，`#80` 代查）

来源：`<游戏>/EtG_Data/StreamingAssets/Assets/brave_resources_001` 里的 `BossManager` 序列化资产，对象名 `AAA_BOSS_MANAGER`（pathId `5974075702160152746`，脚本 `BossManager`），字段路径 `BossFloorData[]`；与 `decompiled/BossManager.cs:16-31` 的 `AssociatedTilesets` 选择逻辑对应。

| `BossFloorData` 下标 | `Annotation`（资产内原文） | `AssociatedTilesets` | Boss 表（`TargetRoomTable`） |
| --- | --- | --- | --- |
| 0 | `Castle` | `2` = `CASTLEGEON` | `BossTable_01_BulletBros` / `01_BulletKing` / `01_GatlingGull` |
| 1 | `Gungeon` | `1` = `GUNGEON` | `BossTable_02_Bashellisk` / `02_Beholster` / `02_Meduzi` |
| 2 | `Mines` | `16` = `MINEGEON` | `BossTable_03_Powderskull` / `03_Tank` / `03_MineFlayer` |
| 3 | `Cataclombs` | `32` = `CATACOMBGEON` | `BossTable_04_DemonWall` / **`02a_HighPriest`** / `04_Statues` |
| 4 | `Forge` | `64` = `FORGEGEON` | `BossTable_05_Dragun` |
| 5 | `Bullet Hell` | `128` = `HELLGEON` | `BossTable_06_Lich` |
| 6 | `Sewers` | `4` = `SEWERGEON` | `BossTable_01a_Blobulord` |
| 7 | `Cathedral` | `8` = `CATHEDRALGEON` | `BossTable_04_OldKing` |

- **结论**：`BossTable_` 的数字前缀**不是可靠层号**，只是历史命名：`02a_HighPriest` 属 **Cataclombs（4 层）**、`01a_Blobulord` 属 **Sewers（隐藏）**、`04_OldKing` 属 **Cathedral（隐藏）**。层判定以 §1.2 为准，§1.1 的「前缀=层号」只对 01/02/03/04(DemonWall/Statues)/05/06 的普通 Boss 成立。
- tileset 枚举值原样：`decompiled/GlobalDungeonData.cs:7-25`（`CATACOMBGEON = 0x20` 即 32）；层号仍看 `GameManager.cs:975-987`。
- `BossFloorData` 内**没有** `BossTable_XX_BossDoorMimic`：门之王走 `OverrideBosses` 覆盖（`ChanceToOverride`≈1/75、`AssociatedTilesets=49`=2/3/4 层）。这条由 #80 与 #101 lane **双人独立复现**。
- 复现要点：`UnityPy.load(.../brave_resources_001)` → 遍历 `MonoBehaviour` 找 `m_Name == 'AAA_BOSS_MANAGER'` → `read_typetree()['BossFloorData']['elements']`；每层读 `Annotation`、`AssociatedTilesets`、`Bosses[].TargetRoomTable`。

## 2. 主表（45 票）

列说明：`层` 用阿拉伯数字；隐藏层写 `隐藏(Oubliette)` 这种形式。`tileset` 取自 §1。`UNVERIFIED` 单元格后面必须写缺什么。

| 票号 | Boss（英文名/内部 prefab） | 层 | tileset | bossGuid(32hex) | 房名 | 来源文件+行号 | 是否已验证 | 验证方式 | 备注 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| #77 | Bullet King / `BulletKing` | 1 | `CASTLEGEON` | `ffca09398635467da3b1f4a54bcfda80` | `BulletKingRoom01` | `docs/current/issue77-bulletking-prereg.md:30,93`；`tests/fixtures/boss-presentation-bulletking-room/fixture.json:5-9`；原生 guid `docs/current/enemy-native-presence-inventory-20261019.md:237`；层 `docs/current/boss-presentation-discovery-20261016.md:42` | unverified | guid=原生 target-dropped 行（md:237，run `issue31-round1-candidate3-20261016-174315-evidence`；注意该行 room=`T00ARENA33` 是测试场，不是真实房名）；房名=计划稿参数（fixture 生成器输入），未原生确认 | guid 已原生取证；**房名待窗口钉死**（否则 `INVALID(fixture:seed-baseline-diverged)`） |
| #78 | Old King / `OldKing`（内部 prefab `OldBulletKing`） | 隐藏(Abbey/Cathedral) | `CATHEDRALGEON` | `5729c8b5ffa7415bb3d01205663a33ef` | `OldBulletKing_Room_01` | ①guid=asset-read：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200 pathId -183747650856433220（GameObject `OldBulletKing` → `AIActor.EnemyGuid`）②房名=asset-read：`shared_auto_001` CAB-c08bb01b886a371577487435434d15c0 pathId 1403402735205491066（`PrototypeDungeonRoom`，category=3，经 `BossTable_04_OldKing` includedRooms[0] 引用）③层/tileset=`BossFloorData[7]` `Cathedral` / `AssociatedTilesets=8`=`CATHEDRALGEON` | verified | asset-read(enemies_base_001:-183747650856433220) + asset-read(shared_auto_001:1403402735205491066) + cross-validated(BossFloorData[7]) | **离线资源反查，非原生收据**；层名沿用「隐藏(Abbey/Cathedral)」（`BossFloorData` 只给 tileset 组、不给层号）；elevator-direct 不能表达该路线（issue78:133 协议改造需求未变） |
| #80 | Gatling Gull / `GatlingGull` | 1 | `CASTLEGEON` | `ec6b674e0acd4553b47ee94493d66422` | `GatlingGullRoom05` | `docs/current/enemy-native-presence-inventory-20261019.md:108`（原生 `COMBAT-ACTOR`，22 run / 459 实例 / room=`GatlingGullRoom05`）；`docs/current/enemy-native-presence-inventory-20261019.json` table1；`tests/fixtures/boss-presentation-gull-room/fixture.json:5-9` | verified | 原生收据：inventory table1 行（guid+floors[1]+rooms[`GatlingGullRoom05`]），指针 `build/gcpace-20261019-0119/native/A/realplay.log:786` | 我的票；表现窗尚未开，判定仍 `INCOMPLETE`；同 guid 也出现在客机占位名 `EtgmEnemy_39`（md:165） |
| #81 | Blobulord / `Blobulord` | 隐藏(Oubliette) | `SEWERGEON` | `1b5810fafbec445d89921a4efb4e42b7` | `BlobulordRoom01`（`GenericRoomTable` = `BossTable_01a_Blobulord`） | `docs/current/issue81-prereg.md:14,21`（UnityPy 实读 prefab pid 2712599625945652889 / room 名 / 表名）；原生 guid 复核 `docs/current/enemy-native-presence-inventory-20261019.md:235` | verified | `docs/current/issue81-prereg.md:14,21`（UnityPy 实读 prefab pid 2712599625945652889 / guid / 房名 / 表名）+ `docs/current/enemy-native-presence-inventory-20261019.md:235`（原生 target-dropped，room 字段为空） | 路线是坑/加载（`tt_sewer`），**不是电梯层**；elevator-direct 不可表达（issue81:76） |
| #82 | Beholster / `Beholster` | 2 | `GUNGEON` | `4b992de5b4274168a8878ef9bf7ea36b` | `BeholsterRoom01` | guid `src/EtgMultiplayerBeholsterChildren.cs:24`、`src/EtgMultiplayerMimicBeam.cs:26`、`docs/current/issue82-prereg.md:146`；房名 `docs/current/issue82-prereg.md:148`（引 `tests/FourPlayerParitySweepScenario.cs:679-684` 实测注释）；层 `docs/current/boss-presentation-discovery-20261016.md:47` | verified | `tests/FourPlayerParitySweepScenario.cs:679-684`（实测注释：该层同时生成 `BlocknerMinibossRoom03` 与 `BeholsterRoom01`，后者 FLOOR_BOSS）+ `src/EtgMultiplayerBeholsterChildren.cs:24`、`src/EtgMultiplayerMimicBeam.cs:26`（guid 常量） | Glitch 双体走 `DoubleBeholsterRoom01`（#83），不要用本行 |
| #83 | Glitch Beholsters / `Beholster`（双体） | 隐藏(Glitch Chest) | UNVERIFIED（取决于开箱所在层，无固定 tileset） | `4b992de5b4274168a8878ef9bf7ea36b`（与普通 Beholster 同 prefab） | `DoubleBeholsterRoom01` | 触发 `decompiled/BeholsterController.cs:70-77`；房名 `tests/RealPlayBossPresentationGlitchBeholster.cs:11`、`docs/current/issue83-prereg.md:31-33`；非楼层 Boss 房 `docs/current/issue83-prereg.md:193` | unverified | 源码 + 驱动常量；无「原生 Resolve how」可引（该房不由 Boss 门/电梯载入） | `INVALID` 风险：现行 runner 的 elevator-direct 无法到达该房（issue83:193 已裁决）；层/房由 Glitch Chest 注入的 flow 决定 |
| #84 | Gorgun / `Meduzi` | 2 | `GUNGEON` | `c367f00240a64d5d9f3c26484dc35833` | `MeduziRoom01` | `docs/current/enemy-native-presence-inventory-20261019.md:135`（原生，room=`MeduziRoom01`，floors[2]）；`docs/current/issue84-gorgun-real-room-20261024.md:16,92`（原生窗 room=`MeduziRoom01`、`bossPlacedCount=1`）；`tests/fixtures/boss-presentation-gorgun-room/fixture.json:5-9` | verified | 原生收据：inventory table1 行 + issue84 原生窗读数（room + placed）；指针 `build/native237-floors-clean12b/native/A/realplay.log:1812` | 房名/guid 双确认，可直接给 #88/#89 lane 当样例 |
| #85 | Ammoconda / `Bashellisk` | 2 | `GUNGEON` | `da797878d215453abba824ff902e21b4` | `BashelliskRoom01`（窗口确认） | guid：`tests/fixtures/boss-presentation-ammoconda-room/fixture.json:6`、原生 `docs/current/enemy-native-presence-inventory-20261019.md:233`（target-dropped，room 字段=`Gungeon`）；房名：2026-10-25 M3b 原生 pin 窗；层 `docs/current/boss-presentation-discovery-20261016.md:50` | verified | 房名=**窗口确认**（2026-10-25 M3b 原生 pin 窗：`roomEntry.room.roomName=BashelliskRoom01`、`placed=1`、`normalRoomsCleared=0`、`dungeonSha=014BA287` 双端相同）；guid=原生 target-dropped 行 + 夹具常量 | 注意 `e4786a6e…` 是**放置实例 guid**，不是 boss guid，两者别混；矩阵文件 `enemy-presentation-discovery-20261016-matrix.json` 缺失的如实记录保留（不补造） |
| #86 | Cannonbalrog / `Cannonbalrog`（资产内 prefab 名 **`GiantPowderskull`**） | 3 | `MINEGEON` | `5e0af7f7d9de4755a68d2fd3bbc15df4` | `GiantPowderskullRoom01` | ①guid=asset-read：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200 pathId -2378767490298003649（GameObject `GiantPowderskull` → `AIActor.EnemyGuid`，与既有产品常量 `5e0af7f7…` 相同）②房名=asset-read：`shared_auto_001` CAB-c08bb01b886a371577487435434d15c0 pathId -211513616214956678（`PrototypeDungeonRoom` category=3，经 `BossTable_03_Powderskull` includedRooms[0]）③层/tileset=`BossFloorData[2]` `Mines` / `16`=`MINEGEON` | verified | asset-read(enemies_base_001:-2378767490298003649) + asset-read(shared_auto_001:-211513616214956678) + cross-validated(BossFloorData[2]) | **离线资源反查，非原生收据**；票面 `Cannonbalrog` 是社区名，资产内 prefab/表名是 `GiantPowderskull`——找表要按内部名，不能按票面名 |
| #87 | Mine Flayer / `MineFlayer` | 3 | `MINEGEON` | `8b0dd96e2fe74ec7bebc1bc689c0008a` | `MineFlayerRoom01`（同表变体 `MineFlayerRoom_AG&D_02`） | ①guid=asset-read：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200 pathId 1345610877572430295（`MineFlayer` → `AIActor.EnemyGuid`）②房名=asset-read：`shared_auto_001` CAB-c08bb01b886a371577487435434d15c0 pathId 5318413969644310614（`MineFlayerRoom01`，category=3；同表另含 pathId 7830789245089332329 `MineFlayerRoom_AG&D_02`）③层/tileset=`BossFloorData[2]` `Mines` / `16`=`MINEGEON`；子体 `MineFlayer_Claymore`=asset-read pathId -4708960587239269571 guid `566ecca5f3b04945ac6ce1f26dedbf4f` | verified | asset-read(enemies_base_001:1345610877572430295) + asset-read(shared_auto_001:5318413969644310614) + cross-validated(BossFloorData[2]) | **离线资源反查，非原生收据**；铃铛替身 `MineFlayer_Bell`（guid `78a8ee40dff2477e9c2134f6990ef297`）仍按运行时发现，不硬编码 |
| #88 | Treadnaught / `TankTreader` | 3 | `MINEGEON` | `fa76c8cfdf1c4a88b55173666b4bc7fb` | `TankTreaderRoom` | ①原生收据：`docs/current/enemy-native-presence-inventory-20261019.md:141`（room=`TankTreaderRoom`，floors[3]，health 1520→54.8）②asset-read 复核：`enemies_base_001` pathId -5825469136457944708（`TankTreader` → `AIActor.EnemyGuid`=`fa76c8cf…`）；房 `shared_auto_001` pathId -7971630535326282763（`TankTreaderRoom`，经 `BossTable_03_Tank`）③`BossFloorData[2]` `Mines` / `16`=`MINEGEON` | verified | native-window(build/native237-floors-clean12b/native/A/realplay.log:3184) + asset-read(enemies_base_001:-5825469136457944708) + cross-validated(BossFloorData[2]) | 子体 `BulletManTank_Spawned`=`47bdfec22e8e4568a619130a267eab5b` 在同房（md:120）；本节为复核，不是新结论 |
| #89 | High Priest / `HighPriest` | 4 | `CATACOMBGEON` | `6c43fddfd401456c916089fdd1c99b1c` | `HighPriestRoom01` | `enemies_base_001`：GameObject `HighPriest`（pathId 8522427445561518482）的 `AIActor` 组件（pathId -8879347754254379803）字段 `EnemyGuid`；`shared_auto_001`：`PrototypeDungeonRoom` `HighPriestRoom01`（pathId -3728733765924547173，category=3）+ `GenericRoomTable` `BossTable_02a_HighPriest`（pathId -314566538152979770）；层/tileset 见 §1.2 | verified | UnityPy 只读实读（2026-10-25，见 §1.2 同批）：①guid=`EnemyGuid` 原始值 `6c43fddfd401456c916089fdd1c99b1c`（prefab 序列化字段，不是运行时扫描）②房名=`PrototypeDungeonRoom.m_Name`=`HighPriestRoom01`，且 `BossTable_02a_HighPriest.includedRooms[0]` 正指向它（weight=1.0/maxCopies=1）③层 4 / `CATACOMBGEON` 由 §1.2 `BossFloorData[3]`（`Cataclombs`、`AssociatedTilesets=32`）钉住 | 原「运行时扫描、不硬编码 GUID」的硬约束**作废**（授权出处：**sisyphus 裁定 2026-10-25（#89 解阻塞指令：以资产表 + `BossFloorData` 为准，允许使用 UnityPy 实读数）**；已有资产级 guid）；表名前缀 `02a` 不代表层号，见 §1.2；原始值未做任何大小写改写。**字段语义交叉验证**：同一读法在 `enemies_base_001` 上对 11 个已知 Boss 复现出既有 guid 全等（GatlingGull/BulletKing/Meduzi/Bashellisk/TankTreader/Blobulord/DraGun/AdvancedDraGun/DemonWall/Beholster/MineFlayer）⇒ `AIActor.EnemyGuid` 就是身份 guid |
| #90 | Kill Pillars / 四体石柱（`Statues` 组） | 4 | `CATACOMBGEON` | UNVERIFIED（四体真 guid 仍缺；占位体 `BossStatuesDummy` 的 `AIActorDummy.EnemyGuid`=`3f11bbbc439c4086a180eb0fb9990cb4` 不能当身份） | `BossStatuesRoom01` | 房名/层 原生：`docs/current/enemy-native-presence-inventory-20261019.md:110,128,140,143`（`etgm-statue:*` 四行）；asset-read 复核：`BossStatuesDummy`=`enemies_base_001` pathId 4800116914677462382（脚本 `AIActorDummy`）、`BossStatues` GameObject pathId -3781080039924384096 **没有** `AIActor.EnemyGuid`；房 `shared_auto_001` pathId 1022966591015784506（`BossStatuesRoom01`，经 `BossTable_04_Statues`）；`BossFloorData[3]` Cataclombs/32 | unverified | native-window(COMBAT-ACTOR `etgm-statue:*` ×4) + asset-read(enemies_base_001:4800116914677462382, AIActorDummy) | 缺什么：四个 body 各体的 `AIActor.EnemyGuid`（必须窗口逐体取）；`etgm-statue:*` 与 dummy guid 都不能顶替；`BossStatues` 容器无身份字段这条已由 asset 证实 |
| #91 | Wallmonger / `DemonWall` | 4 | `CATACOMBGEON` | `f3b04a067a65492f8b279130323b41f0` | `DemonWallRoom01` | guid `src/EtgMultiplayerDemonWallDeathSampler.cs:10`、`docs/current/issue91-wallmonger-locate-20261024.md:155`；房名 `docs/current/HANDOFF-20261024.md:8`（seed 892748981 的 Hollow boss 房= `DemonWallRoom01`） | verified | `src/EtgMultiplayerDemonWallDeathSampler.cs:10`（guid 常量）+ `docs/current/HANDOFF-20261024.md:8`（原生观察：seed 892748981 的 Hollow boss 房 = `DemonWallRoom01`；同处已注明是 seed 巧合，不能当钉房成功） | 房名的来源是「一次原生观察」而非受控窗口；给 #88/#89 lane 时**必须**说明这点 |
| #92 | High Dragun / `DraGun` | 5 | `FORGEGEON` | `465da2bb086a4a88a803f79fe3a27677` | `DraGunRoom01` | `docs/current/issue92-dragun-prereg.md:62,164`（UnityPy 实读 `DraGun.prefab` 的 `EnemyDatabase.myGuid`；同 bundle `BossTable_05_Dragun` 证明第 5 层；`DraGunRoom01` category=3=BOSS）；层 `docs/current/boss-presentation-discovery-20261016.md:57` | verified | `docs/current/issue92-dragun-prereg.md:62,164`（UnityPy 实读 `DraGun.prefab` 的 `EnemyDatabase.myGuid`；同 bundle `BossTable_05_Dragun` 证明第 5 层） | 原生只有 `BossTable_05_Dragun` 选择行（md:240），无 actor 级 guid；本行结论仍成立（资源实读比日志强） |
| #93 | Advanced Dragun / `AdvancedDraGun` | 5（同 Dragun 房转体） | `FORGEGEON` | `05b8afe0b6cc4fffa9dc6036fa24c8ec` | `DraGunRoom01`（继承普通体所在房；**decompiled 代码路径证据，非原生收据**） | guid/原生 `docs/current/enemy-native-presence-inventory-20261019.md:226`、table1b；层/转化 `docs/current/boss-presentation-discovery-20261016.md:58`；房名继承 `decompiled/DraGunController.cs:506,510`（#93 lane 提供） | unverified | guid=原生 target-dropped 行（5 行，`native66-*`）+ 资产 `enemies_base_001` GameObject `AdvancedDraGun`（pathId 6569883211255261181）`AIActor.EnemyGuid=05b8afe0b6cc4fffa9dc6036fa24c8ec`（该值**只作观测身份**）；房名=`decompiled/DraGunController.cs:506,510`：`ConvertToGold` 在 `base.aiActor.ParentRoom` 内 `AIActor.Spawn(AdvancedDraGunPrefab, …)` 后销毁旧体 ⇒ 房名继承 `DraGunRoom01`（#92 行已 verified）；**decompiled 代码路径证据，非原生收据** | 幼龙/蛇合体触发属原生条件，夹具需先取证再写；房名继承依赖 #92 行成立；原生旧记录 `room=T00ARENA33` 是测试场，不能当房名 |
| #94 | Resourceful Rat / `ResourcefulRat` | 隐藏(鼠王巢穴) | `RATGEON` | UNVERIFIED（缺 guid；explicitly 排除注释值） | UNVERIFIED（缺房名） | 路线/层 `docs/current/boss-presentation-discovery-20261016.md:59`；**排除依据** `docs/current/issue94-resourceful-rat-locate-20261024.md:22`（`tests/FourPlayerParitySweepScenario.cs:806` 的 `ResourcefulRat_Boss = 6868795625bd46f3ae3e4377adce288b` 是别的夹具的 prefab 名清单注释，不作身份依据）；控制器 `decompiled/ResourcefulRatBossRoomController.cs:23-41` | unverified | 无可用 guid/房名来源；仅路线与控制器源码 | lane 若需要：从原生 `ss_resourcefulrat` 场景（`GameManager.cs:1613-1618` 分派）取 actor guid 后回填 |
| #95 | Metal Gear Rat / `MetalGearRat` | 隐藏(鼠王巢穴二阶段) | `RATGEON` | `4d164ba3f62648809a4a82c90fc22cae` | `MetalGearRatRoom01` | ①guid=asset-read：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200 pathId -7351504717110166094（`MetalGearRat` → `AIActor.EnemyGuid`）②房名=asset-read：`dungeons` CAB-fd8a04dc3f857eaf443ecef04a043a93 pathId -6970797982886637866（`MetalGearRatRoom01`，category=3）③层：`BossFloorData` 的 8 层表里没有 RATGEON 组（鼠王巢穴是特殊流程）⇒ 层沿用「隐藏(鼠王巢穴二阶段)」，不做资产推断 | verified | asset-read(enemies_base_001:-7351504717110166094) + asset-read(dungeons:-6970797982886637866) + local-evidence(tests/fixtures/boss-presentation-metal-gear-rat-room/identity-binding.json, sha256 3ddf9eab…) | **离线资源反查，非原生收据**；本地未跟踪证据：`tests/fixtures/boss-presentation-metal-gear-rat-room/identity-binding.json`（22,631 B，sha256 `3ddf9eab…`）；guid/房名另有来源 `docs/current/enemy-presentation-discovery-20261016-resources.json`（`503BF8B9…`）/`...-matrix.json`（`99D524C7…`），均未入 git、哈希已 pin；myGuid 另有已入 git 交叉核对 `src/EtgMultiplayerEnemyBeamHold.cs:23`；二阶段由 `PitfallIntoMetalGearRatRoom` 进入（issue94:27） |
| #96 | Punchout / 鼠王拳击 | 隐藏(鼠王巢穴三阶段) | `RATGEON` | UNVERIFIED（非 AIActor Boss） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:61`、:15（「Punchout 与邪教徒决斗不是 AIActor Boss」） | unverified | 无 guid（不是 AIActor 身份） | 本表按「无 AIActor guid」记录，不要当 Boss prefab 用 |
| #97 | Lich 一阶段 / `Lich` | 6 | `HELLGEON` | `cd88c3ce60c442e9aa5b3904d31652bc`（UnityPy 直读 `enemies_base_001` 的 `AIActor.EnemyGuid`） | `LichRoom01/02/03`（`shared_auto_001` 的 `PrototypeDungeonRoom`） | 层/阶段 `docs/current/boss-presentation-discovery-20261016.md:62` | unverified | 无 guid/房名来源 | |
| #98 | Megalich 二阶段 / `Megalich` | 6 | `HELLGEON` | `68a238ed6a82467ea85474c595c49c6e`（UnityPy 直读 `enemies_base_001` 的 `AIActor.EnemyGuid`） | `LichRoom01`（`shared_auto_001` 的 `PrototypeDungeonRoom`） | `docs/current/boss-presentation-discovery-20261016.md:63` | unverified | 同上 | |
| #99 | Infinilich 三阶段 / `Infinilich` | 6 | `HELLGEON` | `7c5d5f09911e49b78ae644d2b50ff3bf`（UnityPy 直读 `enemies_base_001` 的 `AIActor.EnemyGuid`） | `LichRoom01`（`shared_auto_001` 的 `PrototypeDungeonRoom`） | `docs/current/boss-presentation-discovery-20261016.md:64` | unverified | 同上 | |
| #100 | 枪手过去双巫妖 / `BossFinalBullet` 系 | 6 | `FINALGEON`/`HELLGEON`（tt_bullethell） | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:65`；场景分派 `tests/FourPlayerParitySweepScenario.cs:797`（`BossFinalBullet`→`fs_bullet`） | unverified | 只有场景分派线索 | 过去场景不是普通楼层 Boss 房，路线口径另议 |
| #101 | Door Lord / `DoorLord`（内部 prefab `BossDoorMimic`） | 2/3/4（`OverrideBosses` 覆盖，非 `BossFloorData`） | `GUNGEON`/`MINEGEON`/`CATACOMBGEON`（`AssociatedTilesets=49`） | `9189f46c47564ed588b9108965f975c9` | `BossDoorMimicRoom01` | ①guid=asset-read（对象级）：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200，GameObject `BossDoorMimic` pathId 1879267110389208846 → `AIActor` 组件 pathId -2054859828545216836 的 `EnemyGuid`（与 `src/EtgMultiplayerMimicBeam.cs:25` 的 `MimicBeamGuid` 同值 ⇒ 门之王本体就是挂 `AIBeamShooter` 的 actor）②房名=asset-read：`shared_auto_001` CAB-c08bb01b886a371577487435434d15c0 pathId -3118112171485319133（`BossDoorMimicRoom01`，category=3，`BossTable_XX_BossDoorMimic` includedRooms[0]）③覆盖机制：`AAA_BOSS_MANAGER`（pathId 5974075702160152746）`OverrideBosses` → `ChanceToOverride=0.013333333656191826`（≈1/75）、`AssociatedTilesets=49`（GUNGEON(1)+MINEGEON(16)+CATACOMBGEON(32)）、`TargetRoomTable=BossTable_XX_BossDoorMimic`、`GlobalBossPrerequisites` 1 条（内容未解，勿猜）；`BossFloorData` 8 层表内**无** Mimic 表 | verified | asset-read(enemies_base_001:-2054859828545216836) + asset-read(AAA_BOSS_MANAGER:5974075702160152746, OverrideBosses) + asset-read(shared_auto_001:-3118112171485319133) | **离线资源反查，非原生收据**；双人独立复现（#80 代查 + #101 lane）；收单码 `BLOCKED(route:override-rng-1of75)`：route 不可自然到达（1/75 掷点 + 判据禁 pin） |
| #102 | Agunim / `Helicopter`（R&G） | 隐藏(R&G) | `OFFICEGEON` | `41ee1c8538e8474a82a74c4aff99c712`（**仅注释来源**） | UNVERIFIED（缺房名） | `tests/FourPlayerParitySweepScenario.cs:806-808`（注释：`Helicopter` = 41ee1c85…，取自 `build/parity-catalog.tsv`）；层 `docs/current/boss-presentation-discovery-20261016.md:67` | unverified | 注释 + 已退役 catalog（`build/parity-catalog.tsv` 可能已清理），无资源实读/原生行 | 用时必须复核 catalog 是否仍在；否则视为缺 guid |
| #103 | Blockner / `Blockner` | 2（小 Boss 随机） | `GUNGEON` | `edc61b105ddd4ce18302b82efdc47178` | `BlocknerMinibossRoom01/02/03`（表 `BlocknerMiniboss_Table_01`） | ①guid=asset-read：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200 pathId -3676476403344994834（`BlocknerMiniboss` → `AIActor.EnemyGuid`）②房名=asset-read：`shared_auto_001` CAB-c08bb01b886a371577487435434d15c0，`BlocknerMiniboss_Table_01.includedRooms` = pathId 5513152224399310951/`BlocknerMinibossRoom01`、-4777268917098839045/`BlocknerMinibossRoom02`、282232656717973673/`BlocknerMinibossRoom03`（`issue82-prereg.md:148` 的实测注释只覆盖 Room03） | verified | asset-read(enemies_base_001:-3676476403344994834) + asset-read(shared_auto_001:5513152224399310951) | **离线资源反查，非原生收据**；小 Boss 表不进 `BossFloorData`，层沿用 discovery（第 2 层 GUNGEON）；三个候选房都可能出现，别当单房 |
| #104 | Phantom Blockner / `PhantomBlockner` | 隐藏/随机 | UNVERIFIED | UNVERIFIED（asset:no-prefab —— 12 个 bundle 全扫，无 `PhantomBlockner`/`Phantom_Blockner` 的 `AIActor` prefab） | UNVERIFIED（缺房名） | asset 搜索命中：`PhantomSystem`(brave_resources_001)、`NPC_Phantom`(dungeons)、`Phantom_Agunim_Collection`/`PhantomAgunim`(enemies_base_001，属 #102)；普通体 `BlocknerMiniboss` guid `edc61b10…` 在 #103 行 | unverified | asset-read(exhaustive scan, 0 match) | 缺什么：①PhantomBlockner 的 `AIActor` prefab（若资产里没有，说明它是运行时改色/改属性，需要 decompiled 证据）②房名 |
| #105 | Fuselier / `Fuselier` | 随机关联小 Boss | UNVERIFIED（随层） | UNVERIFIED（asset:no-prefab —— 12 个 bundle 全扫，无 `Fuselier`/`Fusilier` 的 `AIActor` prefab） | UNVERIFIED（缺房名） | asset 全量扫 `GameObject` / `PrototypeDungeonRoom` / `GenericRoomTable`，0 命中 | unverified | asset-read(exhaustive scan, 0 match) | 缺什么：内部 prefab 名可能与票面名不同（先例：Cannonbalrog 实为 `GiantPowderskull`），需要先定内部名/ID 再查 |
| #106 | Shadow Magician / `PhantomAgunim` 系 | 隐藏/随机 | UNVERIFIED（`BossFloorData` 无对应组） | UNVERIFIED（asset:no-prefab —— 无 `ShadowMagician`/`Magician` 的 `AIActor` prefab；`PhantomAgunim` 的 `db97e486ef02425280129e1e27c33118` 属 #102，不能顶替） | UNVERIFIED（缺房名） | asset：`PhantomAgunim_Table_01` 的房 = `PhantomAgunimRoom02/03/05`（属 #102）；`PhantomAgunim` GameObject pathId 1862110028305402200 | unverified | asset-read(exhaustive scan, 0 match for ShadowMagician) | 缺什么：ShadowMagician 自己的 prefab/身份；别用 `PhantomAgunim` 代替 |
| #107 | Ser Manuel / `SerManuel` | 教程 `tt_tutorial` | `CASTLEGEON`（教程） | UNVERIFIED（asset:no-AIActor-guid —— `NPC_Monster_Manuel` 是 NPC prefab，无 `AIActor.EnemyGuid`） | `NPC_Monster_Manuel_Room`（category=6，非 Boss 房） | asset-read：`shared_auto_001` CAB-c08bb01b886a371577487435434d15c0 → GameObject `NPC_Monster_Manuel` pathId -4638820916491260596；`PrototypeDungeonRoom` `NPC_Monster_Manuel_Room` pathId -5067487908687884760（category=6） | unverified | asset-read(shared_auto_001:-4638820916491260596, no AIActor guid) | 缺什么：战斗体 prefab/guid（若复用别的 actor，需要 decompiled 证据） |
| #108 | H.M. Absolution / `BossFinalRogue` | 过去 `fs_pilot`（飞行员） | 场景（无楼层 tileset） | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:73`；场景分派 `tests/FourPlayerParitySweepScenario.cs:796`（`BossFinalRogue`→`fs_pilot`） | unverified | 只有场景分派行 | 过去场景，层/tileset 口径 N/A |
| #109 | Interdimensional Horror / `BossFinalMarine` | 过去 `fs_soldier`（陆战队员） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:74`；场景分派 `tests/FourPlayerParitySweepScenario.cs:795`（`BossFinalMarine`→`fs_soldier`） | unverified | 只有场景分派行 | 过去场景 |
| #110 | Dr. Wolf 与怪物 / `BossFinalGuide` | 过去 `fs_guide`（猎人） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:75`；场景分派 `tests/FourPlayerParitySweepScenario.cs:794`（`BossFinalGuide`→`fs_guide`） | unverified | 只有场景分派行 | 双角色，过去场景 |
| #111 | Black Stache / `BossFinalConvict` | 过去 `fs_convict`（罪犯） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:76`；控制器 `decompiled/BossFinalConvictDeathController.cs` | unverified | 只有条目 | 过去场景 |
| #112 | Last Human / `BossFinalRobot` | 过去 `fs_robot`（机器人） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:77`；场景分派 `tests/FourPlayerParitySweepScenario.cs:797`（`BossFinalRobot`→`fs_robot`） | unverified | 只有场景分派行 | 过去场景 |
| #113 | Agunim（子弹过去）/ `BossFinalBulletAgunim` 系 | 过去 `fs_bullet` 前段 | 场景 | `1ffc5cf829894f0dbb7f7c0ec9785af7`（实读 `EncounterTrackable.m_encounterGuid`，`tools/inspect_bullet_past_boss_guids.py`；产物 `docs/current/evidence-614-622/bullet-past-boss-guids-20261108.json`） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:78`；控制器 `decompiled/BossFinalBulletAgunim*.cs` | unverified | 无 guid 来源 | 过去场景 |
| #114 | Cannon/Gunon / `BossFinalBulletGunon` 系 | 过去 `fs_bullet` 终段 | 场景 | `d60cb515fd584a789f37642c28f0c8d5`（同源实读） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:79`；控制器 `decompiled/BossFinalBulletGunon*.cs` | unverified | 无 guid 来源 | 过去场景 |
| #115 | 邪教徒过去决斗 | 过去 `fs_coop` | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:80` | unverified | 无来源 | 非 AIActor Boss（同 :34） |
| #116 | Boss 黑化变体（通用） | 随原 Boss | 随原 Boss | 随原 Boss（无独立 guid） | 随原 Boss | `docs/current/boss-presentation-discovery-20261016.md:81` | unverified | 变体不改 guid；无独立身份 | 用原 Boss 行，不另立身份 |
| #117 | 挑战石柱变体 | 4 | `CATACOMBGEON` | 同 #90（UNVERIFIED） | `BossStatuesRoom01` | 变体条目 `docs/current/boss-presentation-discovery-20261016.md:82`；房名/层同 #90（md:110 等） | unverified | 同 #90 | 变体只改行为/Goop，不改房/guid |
| #118 | 挑战墙魔变体 | 4 | `CATACOMBGEON` | `f3b04a067a65492f8b279130323b41f0`（同 #91） | `DemonWallRoom01` | 变体条目 `docs/current/boss-presentation-discovery-20261016.md:83`；guid/房同 #91 | unverified | 同 #91（房名来源为 HANDOFF 观察） | 变体只改狙击手/瞄准线 |
| #119 | 挑战大祭司变体 | 4 | `CATACOMBGEON` | 同 #89（UNVERIFIED） | UNVERIFIED（同 #89） | 变体条目 `docs/current/boss-presentation-discovery-20261016.md:84` | unverified | 同 #89 | 黑房/蜡烛/Goop 清理属变体行为 |
| #120 | 挑战枪龙 Rage | 5 | `FORGEGEON` | `465da2bb086a4a88a803f79fe3a27677`（同 #92） | `DraGunRoom01` | 变体条目 `docs/current/boss-presentation-discovery-20261016.md:85`；guid/房同 #92 | verified | 身份沿用 #92：`docs/current/issue92-dragun-prereg.md:62,164`（UnityPy 实读）；Rage 只改时标/节奏 | Rage 只改时标/节奏，不改身份 |
| #121 | Boss Rush / 超级 Boss Rush | 多（连续楼层） | 随所选 Boss | 无单一 guid（组合） | UNVERIFIED（缺房名/路线表） | `docs/current/boss-presentation-discovery-20261016.md:86` | unverified | 无来源（路线变体，非单 Boss） | 需要时按每场 Boss 引对应行 |

### 2.1 双子拆行（#79，按 sisyphus 要求单独两行）

| 票号 | Boss | 层 | tileset | bossGuid | 房名 | 来源 | 是否已验证 | 验证方式 | 备注 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| #79 | Smiley / `BulletBros` 之一 | 1 | `CASTLEGEON` | `ea40fcc863d34b0088f490f4e57f8913` | `BulletBrosRoom01` | ①guid=asset-read：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200 pathId -2165346577226449571（`BulletBrosSmiley` → `AIActor.EnemyGuid`）②房名=asset-read：`shared_auto_001` pathId 4856816522955198782（`BulletBrosRoom01` category=3，经 `BossTable_01_BulletBros`）③层/tileset=`BossFloorData[0]` `Castle` / `2`=`CASTLEGEON`；区分器 `decompiled/BroController.cs`、`decompiled/BulletBrosIntroDoer.cs:86` | verified | asset-read(enemies_base_001:-2165346577226449571) + cross-validated(BossFloorData[0]) | **离线资源反查，非原生收据**；两兄弟同房同层，靠 Bro 控制器区分 |
| #79 | Shades / `BulletBros` 之一 | 1 | `CASTLEGEON` | `c00390483f394a849c36143eb878998f` | `BulletBrosRoom01` | ①guid=asset-read：`enemies_base_001` CAB-42ab63df5f6567654c12f066d52a9200 pathId -8215811735428991110（`BulletBrosShades` → `AIActor.EnemyGuid`）②房名同 Smiley 行（`BulletBrosRoom01` pathId 4856816522955198782）③层/tileset=`BossFloorData[0]` `Castle` / `2`=`CASTLEGEON` | verified | asset-read(enemies_base_001:-8215811735428991110) + cross-validated(BossFloorData[0]) | **离线资源反查，非原生收据**；与 Smiley 同房同层 |

## 3. 未取证清单（按「补什么」归组；2026-10-25 资产批量后重算）

| 缺什么 | 票 | 补齐路径（仅列仓库内可做的） |
| --- | --- | --- |
| guid 缺、房名已有 | #90 Kill Pillars（四体各体）、#107 Ser Manuel、#117 挑战石柱 | 原生窗口逐体读 `AIActor.EnemyGuid`；#90 的 `BossStatuesDummy`=`3f11bbbc…` 与 `etgm-statue:*` 都**不是**身份 |
| 房名缺、guid 已有 | #102 Agunim/Helicopter（phantoms 房已读，主体房缺）、#121 Boss Rush | 首个非判定窗口读 `roomEntry.room.roomName` 回填；资产侧先查 `PrototypeDungeonRoom`/`GenericRoomTable` |
| guid 与房名全缺 | #94 #96 #97 #98 #99 #100 #104 #105 #106 #108 #109 #110 #111 #112 #113 #114 #115 #119 | 先定**内部 prefab 名**（先例：Cannonbalrog→`GiantPowderskull`、Door Lord→`BossDoorMimic`），再按 §1.2 同法读 `AIActor.EnemyGuid`+房表；仍取不到才等窗口 |
| 有来源但非原生（继承/变体/单次观察） | #77 #83 #93（房名继承 `DraGunRoom01`，decompiled 路径）#116 #118 | 按行内「验证方式」升级：`decompiled(...)`→原生窗口；`asset-read(...)`→原生窗口收据 |

**统计（两套口径，机器可复核，见 §6）**
- **按行**：票号行 **46** = 主表 **44** + §2.1 双子拆行 **2**；`verified` **18 行** + `unverified` **28 行** = **46 行**。
- **按票**：去重票号 **45**；`verified` **17 票** + `unverified` **28 票** = **45 票**（#79 两行都 verified，只算一票）。
- `verified` 明细（17 票）：#78 #79 #80 #81 #82 #84 #85 #86 #87 #88 #89 #91 #92 #95 #101 #103 #120；每行「验证方式」列都已枚举化（`native-window(...)` / `asset-read(...)` / `decompiled(...)` / `cross-validated(...)`）。
- §3 本表是按「缺什么」归组的**索引**，不重复计票；§1（层↔tileset/表）、§2.1（双子拆行）、§5（变更）不是票表。

## 4. 维护规则

1. 任何 lane 拿到新的原生日志/资源实读结论，**只改本表对应行**并更新「验证方式」+ 本文件末尾变更行；不改别人的行。
2. 发现本表与仓库现状冲突：以「来源文件+行号」为准，先在本表标注冲突再上报 sisyphus，不静默覆盖。
3. 新 Boss 入表必须同时给 guid / 房名 / 层 / tileset 四列与来源行号；取不到写 `UNVERIFIED` + 缺什么。
4. 本表不承担验收结论：`verified` 只表示「身份事实有仓库内来源」，不等于该票原生表现通过。
5. **来源边界（sisyphus 2026-10-25 裁定，起因 #95）**：本表只收录 **git 内可复核来源**。若某 lane 持有**本地未跟踪证据**（已 pin 字节 + SHA256，例如 `resources/matrix/source-signals` 这类 discovery 表），
   只能在**备注列**登记：`本地证据：<路径>｜bytes=<n>｜sha256=<64hex>｜不可入 git 的原因=<一句>`；由表 owner 复核后，才可把该行状态改为 `verified(local-evidence)`（枚举第 3 个值，含义＝身份事实来自已 pin 的本地证据、不可被他人 git 复核）。
   **禁止**直接把未入 git 的值当 `verified` 写进 guid/房名列而不留备注；也禁止用本地证据覆盖已有的 git 来源。
6. **「验证方式」列必须枚举化**（sisyphus 2026-10-25）：只能是 `native-window(<收据路径或 sha>)` / `asset-read(<bundle或CAB>:<pathId>[, 字段])` / `decompiled(<file:line>)` / `cross-validated(<依据>)` / `local-evidence(<路径>, sha256 <前缀>)`，可用 ` + ` 组合；**不许只写 true/false**，也不许写「产品常量」「有来源」这类无锚点词。
7. `verified(local-evidence)` 当前 **0 行**（本行为保持声明；一旦升级某行，必须同步行数与哈希）。

## 5. 变更记录

| 日期 | 变更 | 作者 lane |
| --- | --- | --- |
| 2026-10-25 | 首版：45 票 + 双子拆行；§1 层↔tileset 表；BossTable 前缀口径；8 行 verified | `80-a2` |
| 2026-10-25 | 计数口径修正（minos）：写明「行 46 / 票 45」两套口径、状态列枚举、「首版 8+38=46 行 ≠ 45 票」的成因；新增 §6（6.1 权威口径 / 6.2 首版 74-34-53 解释 / 6.3 不给全文当前值 / 6.4 复现脚本）；5 个 verified 行的验证方式补成 `文件:行号` | `80-a2` |
| 2026-10-25 | §4 增规则 5：只收 git 内可复核来源；本地未跟踪证据（已 pin 字节+SHA256）只能在备注登记，经 owner 复核后可标 `verified(local-evidence)`；#95 行按此格式登记（哈希待该 lane 补） | `80-a2` |
| 2026-10-25 | 新增 §1.2：`AAA_BOSS_MANAGER`（`brave_resources_001`）`BossFloorData` 资产级层↔Boss 表映射；据此修正「前缀=层号」的适用范围（`02a_HighPriest` 属 4 层 Cataclombs 等） | `80-a2` |
| 2026-10-25 | #89 High Priest：UnityPy 只读实读补齐 guid `6c43fddf…` / 房名 `HighPriestRoom01` / 层 4 / `CATACOMBGEON` ⇒ `verified`；#85 房名升「窗口确认」⇒ `verified`（保留矩阵缺失记录）；#93 房名按 decompiled 证据继承 `DraGunRoom01`（非原生收据） | `80-a2` |
| 2026-10-25 | **资产批量（Lead 批准）**：UnityPy 只读实读回填 #78 `OldBulletKing`/`5729c8b5…`/`OldBulletKing_Room_01`、#79 Smiley `ea40fcc8…`/Shades `c0039048…`/`BulletBrosRoom01`、#86 `GiantPowderskull`/`5e0af7f7…`/`GiantPowderskullRoom01`、#87 `MineFlayer`/`8b0dd96e…`/`MineFlayerRoom01`、#88 复核、#95 `MetalGearRat`/`4d164ba3…`/`MetalGearRatRoom01`、#101 `BossDoorMimic`/`9189f46c…`/`BossDoorMimicRoom01`+1/75 覆盖、#103 `BlocknerMiniboss`/`edc61b10…`/三候选房；#104/#105/#106/#107 按实读记 `UNVERIFIED(asset:…)`；新增 §4 规则 6/7（验证方式枚举化、`verified(local-evidence)` 0 行）；§3 清单重算 | `80-a2` |

## 6. 计数口径（机器可复核；minos 复签用）

minos 在**首版**文件上实测到「竖线行 74、含 `UNVERIFIED` 的竖线行 34、子串 `verified` 53」——三个数都能复现。本节说明它们为什么与本表报的 8 / 38 不冲突，并给出复签用的权威口径。

### 6.1 权威口径：票号行的「状态列」（不随说明文字变化）

| 指标 | 值 |
| --- | --- |
| 票号行（行首为竖线、空格、井号） | **46**（§2 主表 44 + §2.1 双子拆行 2） |
| 去重票号 | **45**（#79 占两行，只算一票） |
| 状态列 `verified` | **18 行 / 17 票** |
| 状态列 `unverified` | **28 行 / 28 票** |
| 状态列枚举 | `verified` / `unverified`；§4 规则 5 另保留 `verified(local-evidence)`，当前 0 行 |

- 18 + 28 = **46 行**；按票 17 + 28 = **45 票**（#79 两行都 verified，只算一票）。首版汇总把「行」和「票」写在同一句里，才显得「8+38≠45」（首版口径是 8/38 行、8/37 票）；现已分开写。

### 6.2 为什么会扫出 74 / 34 / 53（首版读数）

| minos 读数 | 含义 | 解释 |
| --- | --- | --- |
| 74 | 全文以竖线开头的行（含各表表头与分隔行） | §1 13 + §2 46 + §2.1 4 + §3 8 + §5 3 = 74 |
| 34 | 竖线开头且**行内出现** `UNVERIFIED` 的行 | §2 32 + §2.1 2 = 34；另有 4 个 `unverified` 行用「同 #90」「随原 Boss」这类缩写、无字面词元，故 34 而非 38 |
| 53 | **子串** `verified` 出现次数 | 独立 `verified` 13 次 + `unverified` 内含的 `verified` 40 次 = 53；用子串计数必然虚高 |

### 6.3 为什么不再给「全文扫描的当前值」

本节自己也在写 `verified` / `UNVERIFIED` / 竖线表格，**每改一次本节，全文扫描值就变一次**（首版 125 行/74 竖线行/37 行含 `UNVERIFIED`/53 次子串；加入 §4 规则 5 与 §6 后必然变大）。所以：

- 全文扫描值**只用于解释 minos 首版读数**（§6.2），**不作判据、不再登记「当前值」**；
- 复签只认 §6.1 的**状态列**（`verified` 10 行 / `unverified` 36 行；票口径 10 / 35），它与说明文字无关，任何时候都能用 §6.4 的脚本复现；
- §3 未取证表是「补齐路径」索引，不参与行/票计数；§1 与 §5 不是票表。

### 6.4 复现命令

```text
grep -c '^| #' docs/current/boss-asset-table-20261025.md          # 46（票号行；稳定）
grep -c '^|' docs/current/boss-asset-table-20261025.md            # 竖线行；随修订变化，勿当判据
grep '^|' docs/current/boss-asset-table-20261025.md | grep -c UNVERIFIED   # 同上（词元口径）
grep -o verified docs/current/boss-asset-table-20261025.md | wc -l         # 同上（子串口径，必虚高）
```

> **pathId/CAB 的复现前提**：pathId 只在**同一份 bundle/CAB** 内唯一；`enemies_base_001` / `shared_auto_001` / `shared_auto_002` / `brave_resources_001` / `dungeons` / `flows_base_001` 等游戏资源**不入库**。复现时必须指同一 bundle（见各行「来源」列的 CAB 名）；表里只记 `bundle/CAB + pathId + 字段路径`，不复制资源。

```python
import io, re
path = 'docs/current/boss-asset-table-20261025.md'
rows = [l for l in io.open(path, encoding='utf-8').read().splitlines() if l.startswith('| #')]
status = [[c.strip() for c in l.strip().strip('|').split('|')][7] for l in rows]
tickets = {re.match(r'\| (#[0-9]+)', l).group(1) for l in rows}
print('rows', len(rows), 'tickets', len(tickets),
      'verified', status.count('verified'), 'unverified', status.count('unverified'))
# 期望输出: rows 46 tickets 45 verified 18 unverified 28
```
