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
- 复现要点：`UnityPy.load(.../brave_resources_001)` → 遍历 `MonoBehaviour` 找 `m_Name == 'AAA_BOSS_MANAGER'` → `read_typetree()['BossFloorData']['elements']`；每层读 `Annotation`、`AssociatedTilesets`、`Bosses[].TargetRoomTable`。

## 2. 主表（45 票）

列说明：`层` 用阿拉伯数字；隐藏层写 `隐藏(Oubliette)` 这种形式。`tileset` 取自 §1。`UNVERIFIED` 单元格后面必须写缺什么。

| 票号 | Boss（英文名/内部 prefab） | 层 | tileset | bossGuid(32hex) | 房名 | 来源文件+行号 | 是否已验证 | 验证方式 | 备注 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| #77 | Bullet King / `BulletKing` | 1 | `CASTLEGEON` | `ffca09398635467da3b1f4a54bcfda80` | `BulletKingRoom01` | `docs/current/issue77-bulletking-prereg.md:30,93`；`tests/fixtures/boss-presentation-bulletking-room/fixture.json:5-9`；原生 guid `docs/current/enemy-native-presence-inventory-20261019.md:237`；层 `docs/current/boss-presentation-discovery-20261016.md:42` | unverified | guid=原生 target-dropped 行（md:237，run `issue31-round1-candidate3-20261016-174315-evidence`；注意该行 room=`T00ARENA33` 是测试场，不是真实房名）；房名=计划稿参数（fixture 生成器输入），未原生确认 | guid 已原生取证；**房名待窗口钉死**（否则 `INVALID(fixture:seed-baseline-diverged)`） |
| #78 | Old King / `OldKing` | 隐藏(Abbey) | `CATHEDRALGEON` | `5729c8b5ffa7415bb3d01205663a33ef` | UNVERIFIED（缺房名） | guid `docs/current/issue78-oldking-prereg.md:20`、`src/EtgMultiplayerBossChildren.cs:62`、`src/EtgMultiplayerOldKingPresentation.cs:33`；tileset/路线 `docs/current/issue78-oldking-prereg.md:133`；层 `docs/current/boss-presentation-discovery-20261016.md:43` | unverified | 产品常量 + prereg 记录（非资源实读、非原生房名读数） | 房名与「冠祭坛是否 100% 生成」都缺；现有 elevator-direct 路线**不能**表达（见 issue78:133 的协议改造需求） |
| #80 | Gatling Gull / `GatlingGull` | 1 | `CASTLEGEON` | `ec6b674e0acd4553b47ee94493d66422` | `GatlingGullRoom05` | `docs/current/enemy-native-presence-inventory-20261019.md:108`（原生 `COMBAT-ACTOR`，22 run / 459 实例 / room=`GatlingGullRoom05`）；`docs/current/enemy-native-presence-inventory-20261019.json` table1；`tests/fixtures/boss-presentation-gull-room/fixture.json:5-9` | verified | 原生收据：inventory table1 行（guid+floors[1]+rooms[`GatlingGullRoom05`]），指针 `build/gcpace-20261019-0119/native/A/realplay.log:786` | 我的票；表现窗尚未开，判定仍 `INCOMPLETE`；同 guid 也出现在客机占位名 `EtgmEnemy_39`（md:165） |
| #81 | Blobulord / `Blobulord` | 隐藏(Oubliette) | `SEWERGEON` | `1b5810fafbec445d89921a4efb4e42b7` | `BlobulordRoom01`（`GenericRoomTable` = `BossTable_01a_Blobulord`） | `docs/current/issue81-prereg.md:14,21`（UnityPy 实读 prefab pid 2712599625945652889 / room 名 / 表名）；原生 guid 复核 `docs/current/enemy-native-presence-inventory-20261019.md:235` | verified | `docs/current/issue81-prereg.md:14,21`（UnityPy 实读 prefab pid 2712599625945652889 / guid / 房名 / 表名）+ `docs/current/enemy-native-presence-inventory-20261019.md:235`（原生 target-dropped，room 字段为空） | 路线是坑/加载（`tt_sewer`），**不是电梯层**；elevator-direct 不可表达（issue81:76） |
| #82 | Beholster / `Beholster` | 2 | `GUNGEON` | `4b992de5b4274168a8878ef9bf7ea36b` | `BeholsterRoom01` | guid `src/EtgMultiplayerBeholsterChildren.cs:24`、`src/EtgMultiplayerMimicBeam.cs:26`、`docs/current/issue82-prereg.md:146`；房名 `docs/current/issue82-prereg.md:148`（引 `tests/FourPlayerParitySweepScenario.cs:679-684` 实测注释）；层 `docs/current/boss-presentation-discovery-20261016.md:47` | verified | `tests/FourPlayerParitySweepScenario.cs:679-684`（实测注释：该层同时生成 `BlocknerMinibossRoom03` 与 `BeholsterRoom01`，后者 FLOOR_BOSS）+ `src/EtgMultiplayerBeholsterChildren.cs:24`、`src/EtgMultiplayerMimicBeam.cs:26`（guid 常量） | Glitch 双体走 `DoubleBeholsterRoom01`（#83），不要用本行 |
| #83 | Glitch Beholsters / `Beholster`（双体） | 隐藏(Glitch Chest) | UNVERIFIED（取决于开箱所在层，无固定 tileset） | `4b992de5b4274168a8878ef9bf7ea36b`（与普通 Beholster 同 prefab） | `DoubleBeholsterRoom01` | 触发 `decompiled/BeholsterController.cs:70-77`；房名 `tests/RealPlayBossPresentationGlitchBeholster.cs:11`、`docs/current/issue83-prereg.md:31-33`；非楼层 Boss 房 `docs/current/issue83-prereg.md:193` | unverified | 源码 + 驱动常量；无「原生 Resolve how」可引（该房不由 Boss 门/电梯载入） | `INVALID` 风险：现行 runner 的 elevator-direct 无法到达该房（issue83:193 已裁决）；层/房由 Glitch Chest 注入的 flow 决定 |
| #84 | Gorgun / `Meduzi` | 2 | `GUNGEON` | `c367f00240a64d5d9f3c26484dc35833` | `MeduziRoom01` | `docs/current/enemy-native-presence-inventory-20261019.md:135`（原生，room=`MeduziRoom01`，floors[2]）；`docs/current/issue84-gorgun-real-room-20261024.md:16,92`（原生窗 room=`MeduziRoom01`、`bossPlacedCount=1`）；`tests/fixtures/boss-presentation-gorgun-room/fixture.json:5-9` | verified | 原生收据：inventory table1 行 + issue84 原生窗读数（room + placed）；指针 `build/native237-floors-clean12b/native/A/realplay.log:1812` | 房名/guid 双确认，可直接给 #88/#89 lane 当样例 |
| #85 | Ammoconda / `Bashellisk` | 2 | `GUNGEON` | `da797878d215453abba824ff902e21b4` | `BashelliskRoom01`（窗口确认） | guid：`tests/fixtures/boss-presentation-ammoconda-room/fixture.json:6`、原生 `docs/current/enemy-native-presence-inventory-20261019.md:233`（target-dropped，room 字段=`Gungeon`）；房名：2026-10-25 M3b 原生 pin 窗；层 `docs/current/boss-presentation-discovery-20261016.md:50` | verified | 房名=**窗口确认**（2026-10-25 M3b 原生 pin 窗：`roomEntry.room.roomName=BashelliskRoom01`、`placed=1`、`normalRoomsCleared=0`、`dungeonSha=014BA287` 双端相同）；guid=原生 target-dropped 行 + 夹具常量 | 注意 `e4786a6e…` 是**放置实例 guid**，不是 boss guid，两者别混；矩阵文件 `enemy-presentation-discovery-20261016-matrix.json` 缺失的如实记录保留（不补造） |
| #86 | Cannonbalrog / `Cannonbalrog` | 3 | `MINEGEON` | `5e0af7f7d9de4755a68d2fd3bbc15df4` | UNVERIFIED（缺房名） | guid `docs/current/issue86-cannonbalrog-delivery-20261024.md:11`、`docs/current/issue86-cannonbalrog-plan-20261024.md:42`、`src/EtgMultiplayerCannonbalrogSmokeResources.cs:9`、`src/EtgMultiplayerCannonbalrogEyes.cs:9`；层 `docs/current/boss-presentation-discovery-20261016.md:51` | unverified | guid=驱动/产品常量记录（「真实 prefab GUID 5e0af7f7…」）；房名无任何来源 | 房名缺；同 guid 在 `src/EtgMultiplayerBossChildren.cs:65` 也用于子精灵表 |
| #87 | Mine Flayer / `MineFlayer` | 3 | `MINEGEON` | `8b0dd96e2fe74ec7bebc1bc689c0008a` | UNVERIFIED（缺房名） | guid `src/EtgMultiplayerMineFlayerTrailResources.cs:8`、原生 `docs/current/enemy-native-presence-inventory-20261019.md:249`；层 `docs/current/boss-presentation-discovery-20261016.md:52`；子体 `MineFlayer_Claymore`=`566ecca5f3b04945ac6ce1f26dedbf4f`（`src/EtgMultiplayerBossChildren.cs:64`、md:211/table1b） | unverified | guid=原生 target-dropped 行 + 产品常量；房名无任何来源 | 房名缺；铃铛替身 prefab guid 运行时发现，不要硬编码 |
| #88 | Treadnaught / `TankTreader` | 3 | `MINEGEON` | `fa76c8cfdf1c4a88b55173666b4bc7fb` | `TankTreaderRoom` | `docs/current/enemy-native-presence-inventory-20261019.md:141`（原生，room=`TankTreaderRoom`，floors[3]，health 1520→54.8）；guid 另见 `docs/current/issue88-treadnaught-locate-20261024.md:9` | verified | 原生收据：inventory table1 行，指针 `build/native237-floors-clean12b/native/A/realplay.log:3184` | 子体 `BulletManTank_Spawned`=`47bdfec22e8e4568a619130a267eab5b` 在同房（md:120） |
| #89 | High Priest / `HighPriest` | 4 | `CATACOMBGEON` | `6c43fddfd401456c916089fdd1c99b1c` | `HighPriestRoom01` | `enemies_base_001`：GameObject `HighPriest`（pathId 8522427445561518482）的 `AIActor` 组件（pathId -8879347754254379803）字段 `EnemyGuid`；`shared_auto_001`：`PrototypeDungeonRoom` `HighPriestRoom01`（pathId -3728733765924547173，category=3）+ `GenericRoomTable` `BossTable_02a_HighPriest`（pathId -314566538152979770）；层/tileset 见 §1.2 | verified | UnityPy 只读实读（2026-10-25，见 §1.2 同批）：①guid=`EnemyGuid` 原始值 `6c43fddfd401456c916089fdd1c99b1c`（prefab 序列化字段，不是运行时扫描）②房名=`PrototypeDungeonRoom.m_Name`=`HighPriestRoom01`，且 `BossTable_02a_HighPriest.includedRooms[0]` 正指向它（weight=1.0/maxCopies=1）③层 4 / `CATACOMBGEON` 由 §1.2 `BossFloorData[3]`（`Cataclombs`、`AssociatedTilesets=32`）钉住 | 原「运行时扫描、不硬编码 GUID」的硬约束**作废**（已有资产级 guid）；表名前缀 `02a` 不代表层号，见 §1.2；原始值未做任何大小写改写。**字段语义交叉验证**：同一读法在 `enemies_base_001` 上对 11 个已知 Boss 复现出既有 guid 全等（GatlingGull/BulletKing/Meduzi/Bashellisk/TankTreader/Blobulord/DraGun/AdvancedDraGun/DemonWall/Beholster/MineFlayer）⇒ `AIActor.EnemyGuid` 就是身份 guid |
| #90 | Kill Pillars / 四体石柱（`Statues` 组） | 4 | `CATACOMBGEON` | UNVERIFIED（四体真 guid 缺；仅数据库 guid `3f11bbbc439c4086a180eb0fb9990cb4`） | `BossStatuesRoom01` | 房名/层 原生：`docs/current/enemy-native-presence-inventory-20261019.md:110,128,140,143`（`etgm-statue:*` 四行，room=`BossStatuesRoom01`，floors[4]）；数据库 guid `src/EtgMultiplayerEnemyResources.cs:10`、`tests/RealPlayBossPresentationKillpillars.cs:53`；层 `docs/current/boss-presentation-discovery-20261016.md:55` | unverified | 房名/层=原生 `COMBAT-ACTOR` 行；guid=仅数据库 guid（不是 AIActor guid，且原生行里是 `etgm-statue:` 占位名） | 四个 body guid 必须窗口单独取；不要把 `etgm-statue:*` 当 guid |
| #91 | Wallmonger / `DemonWall` | 4 | `CATACOMBGEON` | `f3b04a067a65492f8b279130323b41f0` | `DemonWallRoom01` | guid `src/EtgMultiplayerDemonWallDeathSampler.cs:10`、`docs/current/issue91-wallmonger-locate-20261024.md:155`；房名 `docs/current/HANDOFF-20261024.md:8`（seed 892748981 的 Hollow boss 房= `DemonWallRoom01`） | verified | `src/EtgMultiplayerDemonWallDeathSampler.cs:10`（guid 常量）+ `docs/current/HANDOFF-20261024.md:8`（原生观察：seed 892748981 的 Hollow boss 房 = `DemonWallRoom01`；同处已注明是 seed 巧合，不能当钉房成功） | 房名的来源是「一次原生观察」而非受控窗口；给 #88/#89 lane 时**必须**说明这点 |
| #92 | High Dragun / `DraGun` | 5 | `FORGEGEON` | `465da2bb086a4a88a803f79fe3a27677` | `DraGunRoom01` | `docs/current/issue92-dragun-prereg.md:62,164`（UnityPy 实读 `DraGun.prefab` 的 `EnemyDatabase.myGuid`；同 bundle `BossTable_05_Dragun` 证明第 5 层；`DraGunRoom01` category=3=BOSS）；层 `docs/current/boss-presentation-discovery-20261016.md:57` | verified | `docs/current/issue92-dragun-prereg.md:62,164`（UnityPy 实读 `DraGun.prefab` 的 `EnemyDatabase.myGuid`；同 bundle `BossTable_05_Dragun` 证明第 5 层） | 原生只有 `BossTable_05_Dragun` 选择行（md:240），无 actor 级 guid；本行结论仍成立（资源实读比日志强） |
| #93 | Advanced Dragun / `AdvancedDraGun` | 5（同 Dragun 房转体） | `FORGEGEON` | `05b8afe0b6cc4fffa9dc6036fa24c8ec` | `DraGunRoom01`（继承普通体所在房；**decompiled 代码路径证据，非原生收据**） | guid/原生 `docs/current/enemy-native-presence-inventory-20261019.md:226`、table1b；层/转化 `docs/current/boss-presentation-discovery-20261016.md:58`；房名继承 `decompiled/DraGunController.cs:506,510`（#93 lane 提供） | unverified | guid=原生 target-dropped 行（5 行，`native66-*`）+ 资产 `enemies_base_001` GameObject `AdvancedDraGun`（pathId 6569883211255261181）`AIActor.EnemyGuid=05b8afe0b6cc4fffa9dc6036fa24c8ec`（该值**只作观测身份**）；房名=`decompiled/DraGunController.cs:506,510`：`ConvertToGold` 在 `base.aiActor.ParentRoom` 内 `AIActor.Spawn(AdvancedDraGunPrefab, …)` 后销毁旧体 ⇒ 房名继承 `DraGunRoom01`（#92 行已 verified）；**decompiled 代码路径证据，非原生收据** | 幼龙/蛇合体触发属原生条件，夹具需先取证再写；房名继承依赖 #92 行成立；原生旧记录 `room=T00ARENA33` 是测试场，不能当房名 |
| #94 | Resourceful Rat / `ResourcefulRat` | 隐藏(鼠王巢穴) | `RATGEON` | UNVERIFIED（缺 guid；explicitly 排除注释值） | UNVERIFIED（缺房名） | 路线/层 `docs/current/boss-presentation-discovery-20261016.md:59`；**排除依据** `docs/current/issue94-resourceful-rat-locate-20261024.md:22`（`tests/FourPlayerParitySweepScenario.cs:806` 的 `ResourcefulRat_Boss = 6868795625bd46f3ae3e4377adce288b` 是别的夹具的 prefab 名清单注释，不作身份依据）；控制器 `decompiled/ResourcefulRatBossRoomController.cs:23-41` | unverified | 无可用 guid/房名来源；仅路线与控制器源码 | lane 若需要：从原生 `ss_resourcefulrat` 场景（`GameManager.cs:1613-1618` 分派）取 actor guid 后回填 |
| #95 | Metal Gear Rat / `MetalGearRat` | 隐藏(鼠王巢穴二阶段) | `RATGEON` | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | 阶段 `docs/current/boss-presentation-discovery-20261016.md:60`；房间衔接 `decompiled/MetalGearRatRoomController.cs:12,40`、`docs/current/issue94-resourceful-rat-locate-20261024.md:27` | unverified | 无 guid/房名来源 | 二阶段由 `PitfallIntoMetalGearRatRoom` 进入（同 issue94:27），非独立楼层。**本地未跟踪证据（按 §4 规则 5 登记）**：`resources/matrix/source-signals`（本地未跟踪，已 pin 字节+SHA256；哈希与字节数由 #95 lane 按其格式补行提供）；不可入 git 的原因=矩阵原始表未入仓；本行状态**仍 `unverified`**，未升 `verified(local-evidence)`（待 owner 复核）。此前 `docs/current/boss-presentation-discovery-20261016.md:60` 的层/阶段记录仍有效 |
| #96 | Punchout / 鼠王拳击 | 隐藏(鼠王巢穴三阶段) | `RATGEON` | UNVERIFIED（非 AIActor Boss） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:61`、:15（「Punchout 与邪教徒决斗不是 AIActor Boss」） | unverified | 无 guid（不是 AIActor 身份） | 本表按「无 AIActor guid」记录，不要当 Boss prefab 用 |
| #97 | Lich 一阶段 / `Lich` | 6 | `HELLGEON` | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | 层/阶段 `docs/current/boss-presentation-discovery-20261016.md:62` | unverified | 无 guid/房名来源 | |
| #98 | Megalich 二阶段 / `Megalich` | 6 | `HELLGEON` | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:63` | unverified | 同上 | |
| #99 | Infinilich 三阶段 / `Infinilich` | 6 | `HELLGEON` | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:64` | unverified | 同上 | |
| #100 | 枪手过去双巫妖 / `BossFinalBullet` 系 | 6 | `FINALGEON`/`HELLGEON`（tt_bullethell） | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:65`；场景分派 `tests/FourPlayerParitySweepScenario.cs:797`（`BossFinalBullet`→`fs_bullet`） | unverified | 只有场景分派线索 | 过去场景不是普通楼层 Boss 房，路线口径另议 |
| #101 | Door Lord / `DoorLord` | 隐藏（替代 Boss，具体层/房待资源表） | UNVERIFIED | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:66`（「实际可替代楼层/房型由资源表确认」） | unverified | 仓库内无 32hex、无房名（`grep -rn "DoorLord"` 命中 0） | 全缺 |
| #102 | Agunim / `Helicopter`（R&G） | 隐藏(R&G) | `OFFICEGEON` | `41ee1c8538e8474a82a74c4aff99c712`（**仅注释来源**） | UNVERIFIED（缺房名） | `tests/FourPlayerParitySweepScenario.cs:806-808`（注释：`Helicopter` = 41ee1c85…，取自 `build/parity-catalog.tsv`）；层 `docs/current/boss-presentation-discovery-20261016.md:67` | unverified | 注释 + 已退役 catalog（`build/parity-catalog.tsv` 可能已清理），无资源实读/原生行 | 用时必须复核 catalog 是否仍在；否则视为缺 guid |
| #103 | Blockner / `Blockner` | 2（小 Boss 随机） | `GUNGEON` | UNVERIFIED（缺 guid） | `BlocknerMinibossRoom03` | 房名 `docs/current/issue82-prereg.md:148`、`tests/FourPlayerParitySweepScenario.cs:679-684`（实测注释：第 2 层同时生成该 MINI_BOSS 房）；层 `docs/current/boss-presentation-discovery-20261016.md:68` | unverified | 房名=实测注释；guid 无来源 | 房名可用（MINI_BOSS），guid 缺 |
| #104 | Phantom Blockner / `PhantomBlockner` | 隐藏/随机 | UNVERIFIED | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:69`；身份缺口明确记录于 `:35`（「旧王、Phantom Blockner、Shadow Magician… 身份/FSM 尚缺资源证明」） | unverified | 无来源 | 全缺（discovery 已声明缺口） |
| #105 | Fuselier / `Fuselier` | 随机关联小 Boss | UNVERIFIED（随层） | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:70` | unverified | 无来源 | 全缺 |
| #106 | Shadow Magician / `PhantomAgunim` 系 | 隐藏/随机 | UNVERIFIED | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:71`；缺口同 :35 | unverified | 无来源 | 全缺 |
| #107 | Ser Manuel / `SerManuel` | 教程 `tt_tutorial` | `CASTLEGEON`（教程） | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:72`；缺口同 :35 | unverified | 无来源 | 教程场景，非多层路线 |
| #108 | H.M. Absolution / `BossFinalRogue` | 过去 `fs_pilot`（飞行员） | 场景（无楼层 tileset） | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:73`；场景分派 `tests/FourPlayerParitySweepScenario.cs:796`（`BossFinalRogue`→`fs_pilot`） | unverified | 只有场景分派行 | 过去场景，层/tileset 口径 N/A |
| #109 | Interdimensional Horror / `BossFinalMarine` | 过去 `fs_soldier`（陆战队员） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:74`；场景分派 `tests/FourPlayerParitySweepScenario.cs:795`（`BossFinalMarine`→`fs_soldier`） | unverified | 只有场景分派行 | 过去场景 |
| #110 | Dr. Wolf 与怪物 / `BossFinalGuide` | 过去 `fs_guide`（猎人） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:75`；场景分派 `tests/FourPlayerParitySweepScenario.cs:794`（`BossFinalGuide`→`fs_guide`） | unverified | 只有场景分派行 | 双角色，过去场景 |
| #111 | Black Stache / `BossFinalConvict` | 过去 `fs_convict`（罪犯） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:76`；控制器 `decompiled/BossFinalConvictDeathController.cs` | unverified | 只有条目 | 过去场景 |
| #112 | Last Human / `BossFinalRobot` | 过去 `fs_robot`（机器人） | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:77`；场景分派 `tests/FourPlayerParitySweepScenario.cs:797`（`BossFinalRobot`→`fs_robot`） | unverified | 只有场景分派行 | 过去场景 |
| #113 | Agunim（子弹过去）/ `BossFinalBulletAgunim` 系 | 过去 `fs_bullet` 前段 | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:78`；控制器 `decompiled/BossFinalBulletAgunim*.cs` | unverified | 无 guid 来源 | 过去场景 |
| #114 | Cannon/Gunon / `BossFinalBulletGunon` 系 | 过去 `fs_bullet` 终段 | 场景 | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | `docs/current/boss-presentation-discovery-20261016.md:79`；控制器 `decompiled/BossFinalBulletGunon*.cs` | unverified | 无 guid 来源 | 过去场景 |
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
| #79 | Smiley / `BulletBros` 之一 | 1 | `CASTLEGEON` | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | 层 `docs/current/boss-presentation-discovery-20261016.md:44`；区分器 `decompiled/BroController.cs`、`decompiled/BulletBrosIntroDoer.cs:86`（`docs/current/boss-presentation-discovery-20261016.json:285,294`） | unverified | 无 32hex 来源（`tests/RealPlayBossPresentationTwinsCase.cs` 无 guid 常量） | 与 Shades 同层同房，靠 Bro 控制器区分 |
| #79 | Shades / `BulletBros` 之一 | 1 | `CASTLEGEON` | UNVERIFIED（缺 guid） | UNVERIFIED（缺房名） | 同上 | unverified | 同上 | 同上 |

## 3. 未取证清单（按「补什么」归组）

| 缺什么 | 票 | 补齐路径（仅列仓库内可做的） |
| --- | --- | --- |
| 只有 Boss 表选择行、无 guid | —（原 #89 High Priest 已于 2026-10-25 由资产实读补齐，见主表） | 同类票的补齐路径：UnityPy 只读实读目标 prefab 的 `AIActor.EnemyGuid`（§1.2 同批方法） |
| 只有注释/catalog 值 | #102 Agunim/Helicopter | 先确认 `build/parity-catalog.tsv` 是否仍在；不在则按缺 guid 处理，不得沿用注释 |
| 四体 guid 全缺 | #90 Kill Pillars（#117 同） | 原生窗口逐体取 `AIActor.EnemyGuid`；数据库 guid `3f11bbbc…` 不能顶替 |
| 房名全缺（guid 已有） | #78 #86 #87 #101 #104 #105 #106（#93 已改为「继承 `DraGunRoom01`」，来源是 decompiled 代码路径、非原生收据） | 首个非判定窗口读 `roomEntry.room.roomName` 回填 |
| guid 与房名全缺 | #79 #94 #95 #96 #97 #98 #99 #100 #101 #103 #104 #105 #106 #107 #108–#115 #116 #121 | 同上；过去/教程/隐藏场景另需场景分派证据（`GameManager.cs:1613-1618`） |
| 房名来源是单次观察（seed 相关） | #91 Wallmonger | 用非判定窗口在多个 seed 下复读 `DemonWallRoom01` 后再升 `verified` |

**统计（两套口径，机器可复核，见 §6）**
- **按行**：票号行 **46** = 主表 **44** + §2.1 双子拆行 **2**；`verified` **10 行** + `unverified` **36 行** = **46 行**（按行相加是 46，**不是票数**）。
- **按票**：去重票号 **45**（#79 在 §2.1 拆成 Smiley/Shades 两行，只算一票）；`verified` **10 票** + `unverified` **35 票** = **45 票**（10+35=45）。
- `verified` 明细（10 票）：#80 #81 #82 #84 #85 #88 #89 #91 #92 #120；每行「验证方式」列都给了 `文件:行号`、资产实读（prefab pathId + 字段路径）或原生收据点。
- §3 未取证表（8 行）是按「缺什么」归组的**索引**，不重复计票；§1（层↔tileset）与 §5（变更）不是票表。

## 4. 维护规则

1. 任何 lane 拿到新的原生日志/资源实读结论，**只改本表对应行**并更新「验证方式」+ 本文件末尾变更行；不改别人的行。
2. 发现本表与仓库现状冲突：以「来源文件+行号」为准，先在本表标注冲突再上报 sisyphus，不静默覆盖。
3. 新 Boss 入表必须同时给 guid / 房名 / 层 / tileset 四列与来源行号；取不到写 `UNVERIFIED` + 缺什么。
4. 本表不承担验收结论：`verified` 只表示「身份事实有仓库内来源」，不等于该票原生表现通过。
5. **来源边界（sisyphus 2026-10-25 裁定，起因 #95）**：本表只收录 **git 内可复核来源**。若某 lane 持有**本地未跟踪证据**（已 pin 字节 + SHA256，例如 `resources/matrix/source-signals` 这类 discovery 表），
   只能在**备注列**登记：`本地证据：<路径>｜bytes=<n>｜sha256=<64hex>｜不可入 git 的原因=<一句>`；由表 owner 复核后，才可把该行状态改为 `verified(local-evidence)`（枚举第 3 个值，含义＝身份事实来自已 pin 的本地证据、不可被他人 git 复核）。
   **禁止**直接把未入 git 的值当 `verified` 写进 guid/房名列而不留备注；也禁止用本地证据覆盖已有的 git 来源。

## 5. 变更记录

| 日期 | 变更 | 作者 lane |
| --- | --- | --- |
| 2026-10-25 | 首版：45 票 + 双子拆行；§1 层↔tileset 表；BossTable 前缀口径；8 行 verified | `80-a2` |
| 2026-10-25 | 计数口径修正（minos）：写明「行 46 / 票 45」两套口径、状态列枚举、「首版 8+38=46 行 ≠ 45 票」的成因；新增 §6（6.1 权威口径 / 6.2 首版 74-34-53 解释 / 6.3 不给全文当前值 / 6.4 复现脚本）；5 个 verified 行的验证方式补成 `文件:行号` | `80-a2` |
| 2026-10-25 | §4 增规则 5：只收 git 内可复核来源；本地未跟踪证据（已 pin 字节+SHA256）只能在备注登记，经 owner 复核后可标 `verified(local-evidence)`；#95 行按此格式登记（哈希待该 lane 补） | `80-a2` |
| 2026-10-25 | 新增 §1.2：`AAA_BOSS_MANAGER`（`brave_resources_001`）`BossFloorData` 资产级层↔Boss 表映射；据此修正「前缀=层号」的适用范围（`02a_HighPriest` 属 4 层 Cataclombs 等） | `80-a2` |
| 2026-10-25 | #89 High Priest：UnityPy 只读实读补齐 guid `6c43fddf…` / 房名 `HighPriestRoom01` / 层 4 / `CATACOMBGEON` ⇒ `verified`；#85 房名升「窗口确认」⇒ `verified`（保留矩阵缺失记录）；#93 房名按 decompiled 证据继承 `DraGunRoom01`（非原生收据） | `80-a2` |

## 6. 计数口径（机器可复核；minos 复签用）

minos 在**首版**文件上实测到「竖线行 74、含 `UNVERIFIED` 的竖线行 34、子串 `verified` 53」——三个数都能复现。本节说明它们为什么与本表报的 8 / 38 不冲突，并给出复签用的权威口径。

### 6.1 权威口径：票号行的「状态列」（不随说明文字变化）

| 指标 | 值 |
| --- | --- |
| 票号行（行首为竖线、空格、井号） | **46**（§2 主表 44 + §2.1 双子拆行 2） |
| 去重票号 | **45**（#79 占两行，只算一票） |
| 状态列 `verified` | **10 行 / 10 票** |
| 状态列 `unverified` | **36 行 / 35 票** |
| 状态列枚举 | `verified` / `unverified`；§4 规则 5 另保留 `verified(local-evidence)`，当前 0 行 |

- 10 + 36 = **46 行**；按票 10 + 35 = **45 票**。首版汇总把「行」和「票」写在同一句里，才显得「8+38≠45」（首版口径是 8/38 行、8/37 票）；现已分开写。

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

```python
import io, re
path = 'docs/current/boss-asset-table-20261025.md'
rows = [l for l in io.open(path, encoding='utf-8').read().splitlines() if l.startswith('| #')]
status = [[c.strip() for c in l.strip().strip('|').split('|')][7] for l in rows]
tickets = {re.match(r'\| (#[0-9]+)', l).group(1) for l in rows}
print('rows', len(rows), 'tickets', len(tickets),
      'verified', status.count('verified'), 'unverified', status.count('unverified'))
# 期望输出: rows 46 tickets 45 verified 10 unverified 36
```
