# Boss / 小怪 原生出现记录盘点（build/ 历史跑测）2026-10-19

> 快照时间：2026-10-19 02:29:51（本文件所有计数都是该时刻对 `build/` 的一次只读静态扫描结果）。
>
> 本文件只回答一个问题：**这些实体在 `build/` 的历史跑测日志里到底有没有出现过**。
>
> 有记录 **不等于** 已验收、不等于通过、也不等于可以关票。本文件不给任何通过 / 退回结论。

## 0. 摘要

- `build/` 顶层 555 项 = **496 个跑测目录** + 59 个散落文件；其中 **214 个目录**有 `player.log`，**282 个目录没有**。
- 扫描了 436 个 `player.log`（118,891,211 B）、436 个 `realplay.log`（25,084,837 B）、224 个 `runner.log`（1,672,180 B）。
- 实例级实体读数：`COMBAT-ACTOR` 4255 行，来自 **33 个跑测目录**；去重后 2000 个实例、**66 个不同实体名**（其中 19 个是客机占位名 `EtgmEnemy_N`，没能解析到 prefab 名）。
- `#143–#214` 共 **72 张**「小怪表现待核」票逐票对照：
  - **23 张**有原生实例级读数（Tier A，`COMBAT-ACTOR`）
  - **1 张**只有专项场景用例标签（Tier B，`<ENTITY>-CHECK/-CAPTURE`）
  - **4 张**只有 `player.log` 文本行（Tier C）
  - **1 张**只有 Boss 表选择行（Tier D）
  - **43 张完全没有原生出现记录**（Tier NONE）

## 1. 扫描范围与缺口

### 1.1 目录与文件

| 项目 | 数量 | 字节 | 说明 |
| --- | --- | --- | --- |
| `build/` 顶层项 | 555 | — | 496 目录 + 59 文件 |
| 有 `player.log` 的目录 | 214 | — | 每个目录 A/B 两份 |
| 无 `player.log` 的目录 | 282 | — | 见 1.2 |
| `player.log` 文件 | 436 | 118,891,211 | Unity 侧 + 插件日志 |
| `realplay.log` 文件 | 436 | 25,084,837 | 插件结构化 trace（本盘点主数据源） |
| `runner.log` 文件 | 224 | 1,672,180 | 跑测编排日志 |
| 全部 `.log` 文件 | 8355 | 450,918,459 | 含 6021 个 `error.log`、424 个 `LogOutput.log` 等 |

时间跨度（目录 mtime）：**2026-10-09 11:26:58 → 2026-10-19 02:29:51**（最早 `npc-transaction-result-coordinator119-20261009-112658-108`，最新 `bossroom-run3-20261019-0240`）。

> 扫描期间 `build/` 仍在产生新跑测目录（本快照最新目录 `bossroom-run3-20261019-0240`，mtime 2026-10-19 02:29:51）。所以本文件按 **496 个目录**统计，与任务书里写的「549 个」不一致——549 是更早某时刻的顶层项数，本文件不沿用该数字。

### 1.2 没有 player.log 的目录（如实列出分布）

| 无 `player.log` 的目录中…… | 数量 |
| --- | --- |
| 仍有 `realplay.log` | 0 |
| 仍有 `runner.log` | 10 |
| 仍有 `case-result.json` | 18 |
| 仍有 `result.json` | 195 |
| 仍有任意 `.log`（多为 `compile.log` / `error.log` / `baseline.log` 等构建类） | 167 |
| 完全没有任何日志 / 结果文件 | 65 |

即：**496 个目录里只有 214 个带完整 A/B `player.log` + `realplay.log` 双端日志**；其余 282 个目录不可能提供任何实体出现证据（它们不是双端实机跑测）。

### 1.3 数据源分层（每层能证明 / 不能证明什么）

| # | 源 | 文件 | 行数 | 覆盖目录 | 能证明 | 不能证明 |
| --- | --- | --- | --- | --- | --- | --- |
| S1 | `COMBAT-ACTOR` | `native/<A|B>/realplay.log` | 4255 | 33 | 实例级 prefab 名 + guid + 楼层 + 房间 + 位置 + 血量 + dead 标记 | 表现是否正确、双端是否一致 |
| S2 | `BOSS-GULL identity` | `realplay.log` + `boss-gatling-*.json` | 34 | 15 | Boss 名 + guid + healthMax + 房间 | 战斗过程正确性 |
| S3 | `<ENTITY>-CHECK/-CAPTURE/-UNOBSERVED` | `realplay.log` | 24 个标签 | 见 JSON | 该 run 跑过该实体专项场景脚本 | 场景内表现是否合格 |
| S4 | `enemy target dropped: <Prefab>(Clone) guid=… room=…` | `player.log` | 453 | 63 | 该 prefab 实例曾进入目标候选并被丢弃（含 guid/房间） | 逐帧读数 |
| S5 | `Tried to spawn a <Prefab>(Clone) in an invalid location in room <room>` | `player.log` | 642 | 33 | 该 prefab 曾在某房间尝试落点 | 是否真的生成成功 |
| S6 | `Adding / Returning valid boss: BossTable_XX_Name|1` | `player.log` | 334 | 64 | Boss 表选到了该 Boss 名 | 该 Boss 是否真的入场 |
| S7 | `ENEMY-HEALTH key=N …` | `player.log` | 3663（`src=spawn` 1065） | 17 | 有敌人血量同步读数 | **不含实体名**，不能用于实体对照 |
| S8 | `Mimic roll chest … -> True/False` | `player.log` | 300（True 1） | 64 | 拟态判定发生过 | 没记录生成的是哪种拟态 |

### 1.4 任务书列出的行前缀，哪些在日志里真的存在

| 前缀 | 日志里的实际情况 |
| --- | --- |
| `PROGRESSION-FLOOR` | 存在，97 行 / 33 个目录，形如 `PROGRESSION-FLOOR floor=1 role=A passed=True A.floorCounter=1 …` |
| `BOSS-GULL` | 存在，34 条 `identity` 行 / 15 个目录（另有 intro / death / landed / feather 等子行） |
| `BOSS-ANIM` | 存在，但只出现在个别 boss 场景（如 `BOSS-ANIM id=39 … gullFlags=9`），不带 prefab 名 |
| `ENEMY-HEALTH` | 存在，3663 行，只有数字 `key`，无名字 |
| `DEATH-BOSS` | **日志里 0 行**；只在 `build/*/inputs/**/EtgMultiplayerEnemyVisuals.cs` 的注释里出现（源码副本，不是日志） |
| `remap` | 作为子串有 610 个文件命中，但没有以 `remap` 为行前缀的结构化实体行；本盘点不使用 |
| `asset role=` | **日志里 0 行**；同上，只出现在 `build/*/inputs/` 的源码注释里 |
| `PROGRESSION-DEPART` | 存在，但只出现在 `inputs/` 的源码副本里作为常量；日志行是 `PROGRESSION-DEPART-BEGIN/LOADED` |
| `BOSS-ASSEMBLY` | **日志里 0 行**（日志里是 `PROGRESSION-ASSEMBLY[-BEGIN/-STAGE/-ROUTE]`） |
| `ENEMY-SPAWN` | **日志里 0 行**，全仓库日志都没有这个名字 |
| `GENERATED-OBJECTS` | **日志里 0 行**；实际产物是 `native/<A|B>-generated-objects<N>.tsv`（TSV 文件，不是日志行） |
| `[diag]` | 存在（13319 行），但内容是会话 / 同步诊断；实体名只在极少数行里以 goop 名等子串出现，不能作为实体出现证据 |

结论：任务书给的 12 个前缀里有 **4 个在日志中完全不存在**（`ENEMY-SPAWN`、`BOSS-ASSEMBLY`、`GENERATED-OBJECTS`、`asset role=`），`DEATH-BOSS` 只存在于源码副本。真正能支撑实体对照的是 `COMBAT-ACTOR`。

## 2. 表1：有实例级读数的实体（66 个，来源 S1 `COMBAT-ACTOR`）

列说明：

- **楼层**：该实体被观测到的 `stateFloor` 取值。
- **房间 / 坐标**：`transformRoom` 与实例坐标（网格单位）。
- **出现轮次**：出现该实体的 run 目录名（`build/<名字>/`），最多列 2 个，完整列表见同名 JSON。
- **是否进入战斗**：`是` = 有被 `COMBAT-VOLLEY` 锁定 / 掉血 / dead 读数中至少一项；`仅间接` = 只有同房间观测。
- **双端读数**：该 prefab 的实例在同一 run 的 A、B 两份 `realplay.log` 都出现过的 run 数（0 = 只有单端）。

> 关于 guid：`COMBAT-ACTOR` 里的 `guid` 是 **prefab 级 id**（同一 prefab 的所有实例共用一个 guid，例如全部 BulletMan 都是 `01972dee89fc4404a5c408d50007dad5`）；`instance` 才是实例 id，而且**同一实体在 A、B 两侧的 instance 值不同**（例：key=36 在 A 是 -90802、在 B 是 -145584）。因此本文件的「双端读数」是 **prefab 级**，不是逐实例配对。

### 2.1 已解析到 prefab 名的实体（47 个）

| 实体（prefab） | guid | 楼层 | 房间 / 坐标（例） | 出现轮次 | 是否进入战斗 | 双端读数 | 实例数 | 首次证据指针 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `BulletMan` | `01972dee89fc4404a5c408d50007dad5` | 1, 2, 4 | Castle_Easy_Bulletman_Dance_002 (152.1, 41.7)<br>Castle_Easy_Bulletman_Dance_002 (157.0, 55.3) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 33 个 | 是（被锁定 1121 次，血量 45.0→0.0，死亡读数 5 轮） | 31 / 33 轮 | 1318 | `build/gcpace-20261019-0119/native/A/realplay.log:194` |
| `GunNut_Chain` | `463d16121f884984abe759de38418e48` | 1 | Castle_Whirlydoos (107.3, 78.4)<br>Castle_Whirlydoos (98.9, 77.7) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 33 个 | 是（被锁定 602 次，血量 135.0→3.0） | 31 / 33 轮 | 439 | `build/gcpace-20261019-0119/native/A/realplay.log:325` |
| `GunNut` | `ec8ea75b557d4e7b8ceeaacdf6f8238c` | 1, 2 | Castle_SDU_Joe_006 (129.8, 61.1)<br>Castle_Hub_003 (115.1, 132.1) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 32 个 | 是（被锁定 394 次，血量 150.0→4.0） | 30 / 32 轮 | 305 | `build/gcpace-20261019-0119/native/A/realplay.log:270` |
| `BulletShotgunMan` | `128db2f0781141bcb505d8f00f9e4d47` | 1, 3, 4 | Castle_Hub_003 (116.7, 136.2)<br>Castle_Hub_003 (116.6, 137.3) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 30 个 | 是（被锁定 213 次，血量 55.5→0.0，死亡读数 3 轮） | 28 / 30 轮 | 151 | `build/gcpace-20261019-0119/native/A/realplay.log:533` |
| `RubberBulletMan` | `6b7ef9e5d05b4f96b04f05ef4a0d1b18` | 1, 2 | Castle_Monicas_Apartment_001 (148.7, 85.8)<br>Castle_Whirlydoos (93.5, 76.6) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 30 个 | 是（被锁定 208 次，血量 39.0→0.0，死亡读数 1 轮） | 28 / 30 轮 | 274 | `build/gcpace-20261019-0119/native/A/realplay.log:445` |
| `BulletShotgunMan_Blue` | `b54d89f9e802455cbb2b8a96a31e8259` | 1, 3 | Castle_Hub_003 (130.5, 128.9)<br>Castle_Hub_003 (115.5, 129.9) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 28 个 | 是（被锁定 170 次，血量 64.0→1.0） | 27 / 28 轮 | 314 | `build/gcpace-20261019-0119/native/A/realplay.log:597` |
| `GrenadeGuy` | `4d37ce3d666b4ddda8039929225b7ede` | 1, 3 | Castle_Hub_003 (106.6, 129.9)<br>Castle_Hub_003 (119.8, 127.5) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 26 个 | 是（被锁定 73 次，血量 19.5→1.0） | 25 / 26 轮 | 424 | `build/gcpace-20261019-0119/native/A/realplay.log:593` |
| `LeadWizard` | `cf2b7021eac44e3f95af07db9a7c442c` | 1 | Castle_Monicas_Apartment_001 (137.5, 92.7)<br>Castle_Monicas_Apartment_001 (137.5, 92.7) | gcpace-bossanim3-20261019-0151<br>gcpace-bossanim4-20261019-0154<br>… 共 25 个 | 是（被锁定 185 次，血量 22.5→0.0，死亡读数 1 轮） | 16 / 25 轮 | 71 | `build/gcpace-bossanim3-20261019-0151/native/A/realplay.log:447` |
| `GatlingGull` | `ec6b674e0acd4553b47ee94493d66422` | 1 | GatlingGullRoom05 (140.9, 176.3)<br>GatlingGullRoom05 (140.9, 176.3) | gcpace-20261019-0119<br>gcpace-bossanim3-20261019-0151<br>… 共 22 个 | 是（被锁定 573 次，血量 700.0→4.0） | 22 / 22 轮 | 459 | `build/gcpace-20261019-0119/native/A/realplay.log:786` |
| `DynamiteGuy` | `c0260c286c8d4538a697c5bf24976ccf` | 1, 3, 4 | Castle_Hub_003 (118.6, 117.5)<br>Castle_Hub_003 (117.0, 118.3) | gcpace-20261019-0119<br>gcpace-bossanim7-20261019-0221<br>… 共 17 个 | 是（被锁定 52 次，血量 18.5→4.0） | 15 / 17 轮 | 38 | `build/gcpace-20261019-0119/native/A/realplay.log:534` |
| `AK47` | `etgm-statue:AK47` | 4 | BossStatuesRoom01 (100.6, 127.4)<br>BossStatuesRoom01 (100.6, 127.4) | native237-floors-clean12b | 是（血量 555.0→13.5） | 1 / 1 轮 | 17 | `build/native237-floors-clean12b/native/A/realplay.log:4370` |
| `Bird` | `ed37fa13e0fa4fcf8239643957c51293` | 3 | Mine_Joe_Guano_011 (284.5, 75.2)<br>Mine_AG&D_Room_006 (249.5, 66.2) | native237-floors-clean12b | 是（被锁定 7 次，血量 19.2→16.2） | 1 / 1 轮 | 3 | `build/native237-floors-clean12b/native/A/realplay.log:2276` |
| `Blizzbulon` | `022d7c822bc146b58fe3b0287568aaa2` | 4 | Connector_SpookyCatacomb_002 (170.0, 98.6)<br>Connector_SpookyCatacomb_002 (178.8, 95.9) | native237-floors-clean12b | 是（被锁定 16 次，血量 39.0→15.0） | 1 / 1 轮 | 6 | `build/native237-floors-clean12b/native/A/realplay.log:4007` |
| `Bullat` | `2feb50a6a40f4f50982e89fd276f6f15` | 3 | Mines_Table_Fight_002 (97.1, 72.2)<br>Mines_Table_Fight_002 (95.8, 71.8) | native237-floors-clean12b | 是（被锁定 1 次） | 1 / 1 轮 | 2 | `build/native237-floors-clean12b/native/A/realplay.log:2937` |
| `Bullat_Giant` | `1a4872dafdb34fd29fe8ac90bd2cea67` | 2, 3 | Gungeon_Bat_Snipe_001 (107.0, 107.8)<br>Gungeon_Bat_Snipe_001 (107.5, 107.3) | native237-floors-clean12b | 是（被锁定 10 次，血量 41.6→33.8） | 1 / 1 轮 | 5 | `build/native237-floors-clean12b/native/A/realplay.log:1588` |
| `Bullat_Shotgun` | `2d4f8b5404614e7d8b235006acde427a` | 3 | Mines_Table_Fight_002 (97.3, 73.4)<br>Mines_Table_Fight_002 (95.9, 73.3) | native237-floors-clean12b | 是（被锁定 4 次） | 1 / 1 轮 | 2 | `build/native237-floors-clean12b/native/A/realplay.log:2938` |
| `BulletMachineGunMan` | `db35531e66ce41cbb81d507a34366dfe` | 3, 4 | Mine_Joe_Guano_012 (159.7, 78.1)<br>Mine_Joe_Guano_012 (163.6, 81.1) | native237-floors-clean12b | 是（被锁定 26 次，血量 83.2→21.5） | 1 / 1 轮 | 16 | `build/native237-floors-clean12b/native/A/realplay.log:2664` |
| `BulletManMagic` | `43426a2e39584871b287ac31df04b544` | 4 | Hollow_Agonizer_Square_003 (178.5, 151.4)<br>Hollow_Wizards_First_Rule_001 (175.5, 120.4) | native237-floors-clean12b | 是（被锁定 16 次，血量 46.2→22.2） | 1 / 1 轮 | 11 | `build/native237-floors-clean12b/native/A/realplay.log:3785` |
| `BulletManMiner` | `3cadf10c489b461f9fb8814abc1a09c1` | 3 | Mine_AG&D_Room_006 (252.5, 57.4)<br>Mine_AG&D_Room_016 (218.1, 82.1) | native237-floors-clean12b | 是（被锁定 30 次，血量 24.0→6.0） | 1 / 1 轮 | 7 | `build/native237-floors-clean12b/native/A/realplay.log:2384` |
| `BulletManTank` | `df7fb62405dc4697b7721862c7b6b3cd` | 3 | Mine_Joe_Guano_012 (160.8, 80.0)<br>Mine_Joe_Guano_012 (161.0, 79.6) | native237-floors-clean12b | 仅间接（只有同房间观测，无锁定/掉血/死亡读数） | 1 / 1 轮 | 2 | `build/native237-floors-clean12b/native/A/realplay.log:2666` |
| `BulletManTank_Spawned` | `47bdfec22e8e4568a619130a267eab5b` | 3 | TankTreaderRoom (44.6, 112.0)<br>TankTreaderRoom (12.5, 111.7) | native237-floors-clean12b | 是（被锁定 5 次） | 1 / 1 轮 | 6 | `build/native237-floors-clean12b/native/A/realplay.log:3288` |
| `BulletRifleMan` | `31a3ea0c54a745e182e22ea54844a82d` | 2, 3 | Gungeon_Bat_Snipe_001 (115.2, 103.3)<br>Mine_Joe_Guano_011 (289.5, 77.1) | native237-floors-clean12b | 是（被锁定 20 次，血量 30.1→1.9） | 1 / 1 轮 | 8 | `build/native237-floors-clean12b/native/A/realplay.log:1589` |
| `BulletSkeleton` | `336190e29e8a4f75ab7486595b700d4a` | 4 | Hollow_Wizards_First_Rule_001 (153.9, 118.9)<br>Connector_SpookyCatacomb_002 (164.3, 84.0) | native237-floors-clean12b | 是（被锁定 12 次，血量 29.2→3.2） | 1 / 1 轮 | 6 | `build/native237-floors-clean12b/native/A/realplay.log:3875` |
| `BulletSkeletonHelmet` | `95ec774b5a75467a9ab05fa230c0c143` | 4 | Hollow_AG&D_Room_020 (153.4, 148.1)<br>Hollow_AG&D_Room_020 (149.2, 148.0) | native237-floors-clean12b | 是（被锁定 5 次，血量 27.0→9.0） | 1 / 1 轮 | 4 | `build/native237-floors-clean12b/native/A/realplay.log:3589` |
| `ChanceBulletMan` | `a446c626b56d4166915a4e29869737fd` | 4 | Hollow_AG&D_Room_011 (126.8, 63.7)<br>Hollow_AG&D_Room_011 (127.4, 61.3) | native237-floors-clean12b | 是（被锁定 14 次） | 1 / 1 轮 | 4 | `build/native237-floors-clean12b/native/A/realplay.log:4135` |
| `Chancebulon` | `1bc2a07ef87741be90c37096910843ab` | 4 | Hollow_AG&D_Room_020 (152.2, 151.5)<br>Hollow_Agonizer_Square_003 (186.7, 154.8) | native237-floors-clean12b | 是（被锁定 28 次，血量 265.5→26.5） | 1 / 1 轮 | 10 | `build/native237-floors-clean12b/native/A/realplay.log:3629` |
| `CoalGuy` | `9d50684ce2c044e880878e86dbada919` | 3 | Mines_CP01_Brent_Square_01 (81.0, 115.0)<br>Mines_CP01_Brent_Square_01 (88.0, 127.6) | native237-floors-clean12b | 是（被锁定 8 次，血量 30.7→18.7） | 1 / 1 轮 | 3 | `build/native237-floors-clean12b/native/A/realplay.log:3101` |
| `Cubulon` | `864ea5a6a9324efc95a0dd2407f42810` | 2 | Gungeon_Brent_Hub_02 (86.5, 173.1)<br>Gungeon_Brent_Hub_02 (80.5, 176.1) | native237-floors-clean12b | 是（被锁定 8 次，血量 39.0→7.5） | 1 / 1 轮 | 8 | `build/native237-floors-clean12b/native/A/realplay.log:1434` |
| `DesertEagle` | `etgm-statue:DesertEagle` | 4 | BossStatuesRoom01 (110.8, 127.4)<br>BossStatuesRoom01 (110.8, 127.4) | native237-floors-clean12b | 是（被锁定 27 次，血量 555.0→22.5） | 1 / 1 轮 | 17 | `build/native237-floors-clean12b/native/A/realplay.log:4373` |
| `DisplacerBeast` | `45192ff6d6cb43ed8f1a874ab6bef316` | 4 | Hollow_AG&D_Room_011 (131.3, 65.9)<br>Hollow_AG&D_Room_011 (142.0, 60.2) | native237-floors-clean12b | 是（被锁定 12 次，血量 88.8→47.0） | 1 / 1 轮 | 5 | `build/native237-floors-clean12b/native/A/realplay.log:4133` |
| `FloatingEye` | `7b0b1b6d9ce7405b86b75ce648025dd6` | 2 | Gungeon_SDU_Joe_011 (139.0, 74.9)<br>Gungeon_SDU_Joe_011 (135.0, 73.9) | native237-floors-clean12b | 是（被锁定 2 次） | 0 / 1 轮 | 2 | `build/native237-floors-clean12b/native/A/realplay.log:1737` |
| `Ghost` | `4db03291a12144d69fe940d5a01de376` | 2 | Gungeon_AG&D_Room_043 (0.0, 0.0) | native237-floors-clean12b | 仅间接（只有同房间观测，无锁定/掉血/死亡读数） | 0 / 1 轮 | 11 | `build/native237-floors-clean12b/native/A/realplay.log:1811` |
| `IceCubeGuy` | `f155fd2759764f4a9217db29dd21b7eb` | 4 | Hollow_AG&D_Room_011 (138.0, 70.1)<br>Hollow_Joe_Ice_Giant_020 (125.0, 86.3) | native237-floors-clean12b | 是（被锁定 4 次，血量 39.0→15.0） | 1 / 1 轮 | 4 | `build/native237-floors-clean12b/native/A/realplay.log:4132` |
| `KeybulletMan` | `699cd24270af4cd183d671090d8323a1` | 2 | Gungeon_Brent_Hub_02 (97.5, 162.1)<br>Gungeon_Brent_Hub_02 (83.3, 163.5) | native237-floors-clean12b | 仅间接（只有同房间观测，无锁定/掉血/死亡读数） | 1 / 1 轮 | 2 | `build/native237-floors-clean12b/native/A/realplay.log:1380` |
| `LeadWizard_Blue` | `c50a862d19fc4d30baeba54795e8cb93` | 4 | Hollow_Agonizer_Square_003 (184.5, 151.7)<br>Hollow_Wizards_First_Rule_001 (162.8, 119.8) | native237-floors-clean12b | 是（被锁定 3 次，血量 32.4→14.4） | 1 / 1 轮 | 5 | `build/native237-floors-clean12b/native/A/realplay.log:3712` |
| `Meduzi` | `c367f00240a64d5d9f3c26484dc35833` | 2 | MeduziRoom01 (130.5, 28.7)<br>MeduziRoom01 (130.5, 28.7) | native237-floors-clean12b | 是（被锁定 42 次，血量 975.0→20.2） | 1 / 1 轮 | 19 | `build/native237-floors-clean12b/native/A/realplay.log:1812` |
| `Met` | `9b4fb8a2a60a457f90dcf285d34143ac` | 3 | Mines_Table_Fight_002 (91.5, 67.7)<br>Mines_Table_Fight_002 (84.5, 80.7) | native237-floors-clean12b | 是（被锁定 7 次） | 1 / 1 轮 | 8 | `build/native237-floors-clean12b/native/A/realplay.log:2826` |
| `MushroomGuy_Small` | `f905765488874846b7ff257ff81d6d0c` | 3 | Mine_Joe_Cart_Shamble_004 (277.5, 52.9)<br>Mine_Joe_Cart_Shamble_004 (283.5, 53.9) | native237-floors-clean12b | 是（被锁定 14 次） | 1 / 1 轮 | 14 | `build/native237-floors-clean12b/native/A/realplay.log:2224` |
| `PhaseSpider` | `98ca70157c364750a60f5e0084f9d3e2` | 3, 4 | Mine_AG&D_Room_016 (224.3, 82.6)<br>Hollow_AG&D_Room_020 (153.8, 155.4) | native237-floors-clean12b | 是（被锁定 24 次，血量 111.0→12.0） | 1 / 1 轮 | 7 | `build/native237-floors-clean12b/native/A/realplay.log:2502` |
| `Shelleton` | `21dd14e5ca2a4a388adab5b11b69a1e1` | 4 | Hollow_Agonizer_Square_003 (190.0, 157.2)<br>Hollow_Agonizer_Square_003 (192.0, 159.2) | native237-floors-clean12b | 是（被锁定 10 次，血量 144.3→12.3） | 1 / 1 轮 | 6 | `build/native237-floors-clean12b/native/A/realplay.log:3784` |
| `Shotgun` | `etgm-statue:Shotgun` | 4 | BossStatuesRoom01 (101.2, 135.3)<br>BossStatuesRoom01 (101.2, 135.3) | native237-floors-clean12b | 是（血量 555.0→44.2） | 1 / 1 轮 | 22 | `build/native237-floors-clean12b/native/A/realplay.log:4371` |
| `TankTreader` | `fa76c8cfdf1c4a88b55173666b4bc7fb` | 3 | TankTreaderRoom (33.0, 114.3)<br>TankTreaderRoom (33.0, 114.0) | native237-floors-clean12b | 是（被锁定 42 次，血量 1520.0→54.8） | 1 / 1 轮 | 21 | `build/native237-floors-clean12b/native/A/realplay.log:3184` |
| `TaserBulletMan` | `98fdf153a4dd4d51bf0bafe43f3c77ff` | 2 | Gungeon_Brent_Hub_02 (92.5, 162.6)<br>Gungeon_Brent_Hub_02 (69.5, 169.6) | native237-floors-clean12b | 是（被锁定 6 次） | 1 / 1 轮 | 4 | `build/native237-floors-clean12b/native/A/realplay.log:1382` |
| `Uzi` | `etgm-statue:Uzi` | 4 | BossStatuesRoom01 (111.3, 135.3)<br>BossStatuesRoom01 (111.3, 135.3) | native237-floors-clean12b | 是（被锁定 13 次，血量 555.0→82.5） | 1 / 1 轮 | 18 | `build/native237-floors-clean12b/native/A/realplay.log:4372` |
| `WizardBlue` | `9b2cf2949a894599917d4d391a0b7394` | 3, 4 | Mines_Table_Fight_002 (81.5, 74.6)<br>Mines_Table_Fight_002 (93.5, 74.6) | native237-floors-clean12b | 是（被锁定 15 次，血量 44.4→0.0，死亡读数 1 轮） | 1 / 1 轮 | 10 | `build/native237-floors-clean12b/native/A/realplay.log:2824` |
| `WizardPurple` | `56fb939a434140308b8f257f0f447829` | 4 | Hollow_Wizards_First_Rule_001 (166.9, 121.8)<br>Hollow_Wizards_First_Rule_001 (167.4, 122.1) | native237-floors-clean12b | 是（被锁定 11 次） | 1 / 1 轮 | 2 | `build/native237-floors-clean12b/native/A/realplay.log:3873` |
| `WizardYellow` | `206405acad4d4c33aac6717d184dc8d4` | 2 | Gungeon_Bat_Snipe_001 (109.2, 107.3)<br>Gungeon_Bat_Snipe_001 (105.5, 106.6) | native237-floors-clean12b | 是（被锁定 7 次） | 1 / 1 轮 | 4 | `build/native237-floors-clean12b/native/A/realplay.log:1628` |

### 2.2 只有客机占位名、没解析到 prefab 的实体（19 个）

这些名字形如 `EtgmEnemy_<key>`，只在客机 `realplay.log` 里出现；同一 guid 在主机侧没有对应的 `COMBAT-ACTOR` 行，因此**无法确定它是哪个 prefab**。不要用 key 数字去猜实体名。

| 占位名 | guid | 楼层 | 房间 / 坐标（例） | 出现轮次 | 是否进入战斗 | 双端读数 | 首次证据指针 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `EtgmEnemy_44` | `c0260c286c8d4538a697c5bf24976ccf` | 1 | Castle_Hub_003 (115.6, 122.6)<br>Castle_Hub_003 (119.3, 116.7) | gcpace-bossanim3-20261019-0151<br>… 共 6 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:532` |
| `EtgmEnemy_45` | `4d37ce3d666b4ddda8039929225b7ede` | 1 | Castle_Hub_003 (102.5, 129.7)<br>Castle_Hub_003 (102.5, 129.7) | gcpace-run2-20261019-0128<br>… 共 4 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:524` |
| `EtgmEnemy_46` | `4d37ce3d666b4ddda8039929225b7ede` | 1 | Castle_Hub_003 (113.5, 131.7)<br>Castle_Hub_003 (113.5, 131.7) | gcpace-run2-20261019-0128<br>… 共 4 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:533` |
| `EtgmEnemy_47` | `4d37ce3d666b4ddda8039929225b7ede` | 1 | Castle_Hub_003 (118.5, 127.7)<br>Castle_Hub_003 (118.5, 127.7) | gcpace-run2-20261019-0128<br>… 共 4 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:534` |
| `EtgmEnemy_48` | `4d37ce3d666b4ddda8039929225b7ede` | 1 | Castle_Hub_003 (111.5, 129.7)<br>Castle_Hub_003 (111.5, 129.7) | gcpace-run2-20261019-0128<br>… 共 4 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:535` |
| `EtgmEnemy_56` | `6b7ef9e5d05b4f96b04f05ef4a0d1b18` | 1 | Castle_Whirlydoos (93.5, 76.6)<br>Castle_Whirlydoos (93.5, 76.6) | gcpace-bossanim6-20261019-0212<br>… 共 3 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:317` |
| `EtgmEnemy_57` | `6b7ef9e5d05b4f96b04f05ef4a0d1b18` | 1 | Castle_Whirlydoos (103.5, 76.6)<br>Castle_Whirlydoos (103.5, 76.6) | gcpace-bossanim6-20261019-0212<br>… 共 3 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:318` |
| `EtgmEnemy_3` | `cf2b7021eac44e3f95af07db9a7c442c` | 1 | Castle_Monicas_Apartment_001 (132.1, 99.3)<br>Castle_Monicas_Apartment_001 (137.5, 92.7) | gcpace-20261019-0119<br>… 共 2 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:440` |
| `EtgmEnemy_49` | `b54d89f9e802455cbb2b8a96a31e8259` | 1 | Castle_Hub_003 (129.5, 129.9)<br>Castle_Hub_003 (129.5, 129.9) | gcpace-run4-20261019-0136<br>… 共 2 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:536` |
| `EtgmEnemy_50` | `b54d89f9e802455cbb2b8a96a31e8259` | 1 | Castle_Hub_003 (113.5, 127.9)<br>Castle_Hub_003 (113.5, 127.9) | gcpace-run4-20261019-0136<br>… 共 2 个 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:537` |
| `EtgmEnemy_35` | `ec8ea75b557d4e7b8ceeaacdf6f8238c` | 1 | Castle_SDU_Joe_006 (131.0, 63.3) | gcpace-run4-20261019-0136 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:258` |
| `EtgmEnemy_39` | `ec6b674e0acd4553b47ee94493d66422` | 1 | GatlingGullRoom05 (140.2, 176.3) | native237-floors-clean4b | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:794` |
| `EtgmEnemy_53` | `ec8ea75b557d4e7b8ceeaacdf6f8238c` | 1 | Castle_Hub_003 (116.0, 130.3) | gcpace-run4-20261019-0136 | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:540` |
| `EtgmEnemy_6` | `ffdc8680bdaa487f8f31995539f74265` | 2 | Gungeon_Normal_SunGuysBelchingBullets (99.0, 143.1) | native237-floors-clean12b | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:525` |
| `EtgmEnemy_7` | `ffdc8680bdaa487f8f31995539f74265` | 2 | Gungeon_Normal_SunGuysBelchingBullets (113.5, 143.8) | native237-floors-clean12b | 是 | 0 | `build/gcpace-20261019-0119/native/B/realplay.log:526` |
| `EtgmEnemy_73` | `e61cab252cfb435db9172adc96ded75f` | 3 | Mines_Table_Fight_002 (80.5, 69.6) | native237-floors-clean12b | 是 | 0 | `build/native237-floors-clean12b/native/B/realplay.log:2949` |
| `EtgmEnemy_75` | `b1540990a4f1480bbcb3bea70d67f60d` | 4 | Hollow_Wizards_First_Rule_001 (160.5, 121.7) | native237-floors-clean12b | 是 | 0 | `build/native237-floors-clean12b/native/B/realplay.log:3169` |
| `EtgmEnemy_84` | `b8103805af174924b578c98e95313074` | 3 | Mines_Table_Fight_002 (87.5, 68.2) | native237-floors-clean12b | 是 | 0 | `build/native237-floors-clean12b/native/B/realplay.log:3065` |
| `EtgmEnemy_85` | `b8103805af174924b578c98e95313074` | 3 | Mines_Table_Fight_002 (87.5, 68.2) | native237-floors-clean12b | 是 | 0 | `build/native237-floors-clean12b/native/B/realplay.log:3063` |

### 2.3 覆盖范围限制

- 楼层只覆盖 **F1, F2, F3, F4**（`COMBAT-ROOM` 的 floor 取值：1, 2, 3, 4）；**没有第 5 层及以后、也没有任何 past / DLC 楼层**的实例读数。
- 只有 **33 个 run** 的 `realplay.log` 带 `COMBAT-ACTOR`，占带 `player.log` 的 214 个目录的 15%。
- 这 33 个 run 的 `realplay.log` 时长（首行时间戳→末行时间戳）：**最短 103.5 s、中位 227.2 s、最长 875.3 s**；逐个 run 的值见 2.4 附表与同名 JSON 的 `runs`。引用任何数字都要带上 run 目录和该 run 时长，**不同 run 的数字不可混用**。

### 2.4 附表：带 `COMBAT-ACTOR` 的 33 个 run 及其时长（基线纪律）

| run 目录 | `realplay.log` 时长（s） | 实例数 | 实体名数 | 字段 |
| --- | --- | --- | --- | --- |
| `gcpace-20261019-0119` | A=252.51 / B=241.61（取 252.5） | 58 | 40 | `realplay.log` |
| `gcpace-bossanim3-20261019-0151` | A=195.78 / B=185.29（取 195.8） | 52 | 37 | `realplay.log` |
| `gcpace-bossanim4-20261019-0154` | A=162.2 / B=151.93（取 162.2） | 59 | 39 | `realplay.log` |
| `gcpace-bossanim5-20261019-0200` | A=149.64 / B=139.45（取 149.6） | 56 | 37 | `realplay.log` |
| `gcpace-bossanim6-20261019-0212` | A=149.31 / B=139.02（取 149.3） | 50 | 35 | `realplay.log` |
| `gcpace-bossanim7-20261019-0221` | A=152.27 / B=141.67（取 152.3） | 59 | 41 | `realplay.log` |
| `gcpace-run2-20261019-0128` | A=227.21 / B=216.94（取 227.2） | 50 | 34 | `realplay.log` |
| `gcpace-run3-20261019-0131` | A=103.45 / B=93.02（取 103.5） | 15 | 12 | `realplay.log` |
| `gcpace-run4-20261019-0136` | A=112.08 / B=103.02（取 112.1） | 51 | 37 | `realplay.log` |
| `gcpace-run5-20261019-0137` | A=161.15 / B=150.63（取 161.2） | 57 | 37 | `realplay.log` |
| `gcpace-run7-20261019-0141` | A=243.63 / B=232.92（取 243.6） | 62 | 41 | `realplay.log` |
| `gcpace-run8b-20261019-0150` | A=158.76 / B=148.26（取 158.8） | 59 | 38 | `realplay.log` |
| `native237-ab-capture-off` | A=243.28 / B=233.21（取 243.3） | 62 | 42 | `realplay.log` |
| `native237-ab-capture-on` | A=221.96 / B=211.58（取 222.0） | 60 | 40 | `realplay.log` |
| `native237-floors-clean10` | A=348.25 / B=337.71（取 348.2） | 61 | 41 | `realplay.log` |
| `native237-floors-clean11` | A=296.77 / B=286.03（取 296.8） | 62 | 42 | `realplay.log` |
| `native237-floors-clean12b` | A=875.27 / B=865.32（取 875.3） | 234 | 117 | `realplay.log` |
| `native237-floors-clean2` | A=204.15 / B=194.44（取 204.2） | 49 | 34 | `realplay.log` |
| `native237-floors-clean3` | A=236.0 / B=225.92（取 236.0） | 52 | 37 | `realplay.log` |
| `native237-floors-clean4` | A=199.6 / B=188.31（取 199.6） | 54 | 37 | `realplay.log` |
| `native237-floors-clean4b` | A=232.52 / B=218.32（取 232.5） | 61 | 41 | `realplay.log` |
| `native237-floors-clean5` | A=243.76 / B=233.97（取 243.8） | 14 | 11 | `realplay.log` |
| `native237-floors-clean5b` | A=247.64 / B=237.57（取 247.6） | 16 | 12 | `realplay.log` |
| `native237-floors-clean6` | A=249.18 / B=239.32（取 249.2） | 57 | 40 | `realplay.log` |
| `native237-floors-clean7` | A=146.02 / B=135.59（取 146.0） | 58 | 38 | `realplay.log` |
| `native237-floors-clean7b` | A=333.81 / B=324.22（取 333.8） | 64 | 42 | `realplay.log` |
| `native237-floors-clean8b` | A=278.48 / B=269.69（取 278.5） | 56 | 37 | `realplay.log` |
| `native237-floors-clean9` | A=340.86 / B=331.48（取 340.9） | 66 | 42 | `realplay.log` |
| `native237-floors-impaired2` | A=236.97 / B=227.18（取 237.0） | 64 | 42 | `realplay.log` |
| `native237-floors-impaired3` | A=223.42 / B=213.49（取 223.4） | 53 | 38 | `realplay.log` |
| `native237-ticks` | A=274.97 / B=265.83（取 275.0） | 63 | 42 | `realplay.log` |
| `real-play-20261015-004252-552` | A=166.29 / B=159.14（取 166.3） | 113 | 39 | `realplay.log` |
| `real-play-20261015-012153-535` | A=133.4 / B=125.0（取 133.4） | 53 | 38 | `realplay.log` |

## 3. 表1b：只有弱证据（S3–S6）出现过的名字（38 个）

这些名字**没有** `COMBAT-ACTOR` 实例读数，只在下列某一类行里出现过。列出来是为了**避免把「没有实例读数」误写成「游戏里不存在」**。

> 注意：本表混了两种东西——真正的实体名（如 `Killithid`、`Necromancer`、`MineFlayer_Claymore`）和**专项场景标签名**（如 `RAIDEN`、`TACHYON`、`INSTANT_SINGLE`，它们是弹种 / 场景脚本名，不是敌人）。最后一列 `该名字是票面 prefab？` 表示该名字是否真的出现在某张票的 prefab 列表里。

| 实体名 | 证据类型 | 出现次数 / 轮次 | 证据指针 | 该名字是票面 prefab？ |
| --- | --- | --- | --- | --- |
| `AdvancedDraGun` | target-dropped | target-dropped 5 行 | `build/native66-motion-20261018-105554Z/native/A/player.log:1519` | 否 |
| `AngryBook` | target-dropped | target-dropped 8 行 | `build/native44-motion-20261018-110352Z/native/A/player.log:1443` | 否 |
| `BLACKHOLE` | scenario-tag | 标签 BLACKHOLE 2 轮 | `build/native47-perf-20261018-094852Z/native/A/realplay.log:127` | 否 |
| `BLOBULORD` | scenario-tag | 标签 BLOBULORD 3 轮 | `build/native81-motion-20261018-111258Z/native/A/realplay.log:128` | 否 |
| `BLUE_SHOTGUN` | scenario-tag | 标签 BLUE-SHOTGUN 6 轮 | `build/issue52-motion-20261018T1535/native/A/realplay.log:121` | 否 |
| `BOOMERANG` | scenario-tag | 标签 BOOMERANG 6 轮 | `build/goal-20261017-issue37-round4/motion/native/A/realplay.log:138` | 否 |
| `BULLETKING` | scenario-tag | 标签 BULLETKING 1 轮 | `build/issue31-round1-candidate3-20261016-174315-evidence/issue31-round1-candidate3-20261016-174315-blank/native/A/realplay.log:141` | 否 |
| `Bashellisk` | target-dropped, boss-table | target-dropped 1 行; Boss表 16 次 / 15 轮 | `build/issue33-native-g117-single/native/A/player.log:1581` | 否 |
| `Beholster` | boss-table | Boss表 16 次 / 15 轮 | `build/gcpace-20261019-0119/native/A/player.log:6917` | 否 |
| `Blobulord` | target-dropped | target-dropped 1 行 | `build/native81g/native/A/player.log:1505` | 否 |
| `BulletBros` | boss-table | Boss表 64 次 / 64 轮 | `build/gcpace-20261019-0119/native/A/player.log:1390` | 否 |
| `BulletKing` | target-dropped, boss-table | target-dropped 3 行; Boss表 64 次 / 64 轮 | `build/issue31-round1-candidate3-20261016-174315-evidence/issue31-round1-candidate3-20261016-174315-blank/native/A/player.log:1422` | 否 |
| `DRAGUN_ROCKET` | scenario-tag | 标签 DRAGUN-ROCKET 6 轮 | `build/native66-motion-20261018-105554Z/native/A/realplay.log:121` | 否 |
| `DemonWall` | boss-table | Boss表 1 次 / 1 轮 | `build/native237-floors-clean12b/native/A/player.log:40532` | 否 |
| `Dragun` | boss-table | Boss表 2 次 / 1 轮 | `build/native237-floors-clean12b/native/A/player.log:46482` | 否 |
| `GRENADE` | scenario-tag | 标签 GRENADE 7 轮 | `build/native43-motion-20261018-093906Z/native/A/realplay.log:124` | 否 |
| `HighPriest` | boss-table | Boss表 1 次 / 1 轮 | `build/native237-floors-clean12b/native/A/player.log:40536` | 否 |
| `INPUT_GUIDED` | scenario-tag | 标签 INPUT-GUIDED 4 轮 | `build/native40-motion-20261018-091730Z/native/A/realplay.log:137` | 否 |
| `INSTANT_ROOM` | scenario-tag | 标签 INSTANT-ROOM 3 轮 | `build/native45-motion-20261018-110822Z-retry/native/A/realplay.log:135` | 否 |
| `INSTANT_SINGLE` | scenario-tag | 标签 INSTANT-SINGLE 5 轮 | `build/native44-motion-20261018-110352Z/native/A/realplay.log:146` | 否 |
| `Killithid` | invalid-spawn | invalid-spawn 1 行 | `build/native237-floors-clean12b/native/B/player.log:13813` | 是 |
| `LEADMAIDEN` | scenario-tag | 标签 LEADMAIDEN 2 轮 | `build/native49o/native/A/realplay.log:127` | 否 |
| `MINEFLAYER` | scenario-tag | 标签 MINEFLAYER 2 轮 | `build/native59-motion-20261018-100801Z/native/A/realplay.log:121` | 否 |
| `MineFlayer` | target-dropped, boss-table | target-dropped 2 行; Boss表 2 次 / 2 轮 | `build/native59-motion-20261018-100801Z/native/A/player.log:1431` | 否 |
| `MineFlayer_Claymore` | target-dropped | target-dropped 11 行 | `build/native59-motion-20261018-100801Z/native/A/player.log:1659` | 是 |
| `NEGATIVE_SPACE` | scenario-tag | 标签 NEGATIVE-SPACE 4 轮 | `build/native64f/native/A/realplay.log:112` | 否 |
| `Necromancer` | target-dropped | target-dropped 1 行 | `build/native237-floors-clean12b/native/A/player.log:42466` | 是 |
| `PURPLE_WIZARD` | scenario-tag | 标签 PURPLE-WIZARD 5 轮 | `build/native55a/native/A/realplay.log:115` | 否 |
| `Poisbulin` | target-dropped | target-dropped 2 行 | `build/native237-floors-clean12b/native/A/player.log:27993` | 否 |
| `Powderskull` | boss-table | Boss表 2 次 / 2 轮 | `build/native237-floors-clean12b/native/A/player.log:9955` | 否 |
| `RAIDEN` | scenario-tag | 标签 RAIDEN 2 轮 | `build/native46-motion-20261018-112247Z/native/A/realplay.log:132` | 否 |
| `ROBOTECH` | scenario-tag | 标签 ROBOTECH 5 轮 | `build/native41-motion-20261018-092802Z/native/A/realplay.log:124` | 否 |
| `SHOTGRUB` | scenario-tag | 标签 SHOTGRUB 3 轮 | `build/native51-motion-20261018-104414Z/native/A/realplay.log:131` | 否 |
| `Statues` | boss-table | Boss表 2 次 / 1 轮 | `build/native237-floors-clean12b/native/A/player.log:40540` | 否 |
| `Sunburst` | target-dropped, invalid-spawn | target-dropped 2 行; invalid-spawn 3 行 | `build/native237-floors-clean12b/native/A/player.log:7461` | 是 |
| `TACHYON` | scenario-tag | 标签 TACHYON 5 轮 | `build/native42-motion-20261018-093115Z/native/A/realplay.log:136` | 否 |
| `TRAILZONE` | scenario-tag | 标签 TRAILZONE 3 轮 | `build/native48-motion-20261018-100047Z/native/A/realplay.log:262` | 否 |
| `Tank` | boss-table | Boss表 4 次 / 2 轮 | `build/native237-floors-clean12b/native/A/player.log:9959` | 否 |

## 4. 表2：#143–#214 逐票对照（72 票）

判定口径（只看「有没有原生出现记录」，不含任何验收判断）：

| Tier | 含义 | 需要的最小证据 |
| --- | --- | --- |
| **A** | 有原生实例级读数 | `realplay.log` 里有该 prefab 的 `COMBAT-ACTOR` 行（guid + 楼层 + 房间） |
| **B** | 只有专项场景用例标签 | `<ENTITY>-CHECK/-CAPTURE` 行，说明该 run 跑过该实体专项脚本 |
| **C** | 只有 `player.log` 文本行 | `enemy target dropped:` 或 `Tried to spawn a … invalid location` |
| **D** | 只有 Boss 表选择行 | `Adding valid boss: BossTable_03_Powderskull|1` 之类 |
| **NONE** | 无任何原生出现记录 | 上述四类都没有 |

票面 prefab 名取自 `docs/current/enemy-presentation-discovery-20261016-issue-plans.json`（按票标题精确匹配，72/72 命中），**不是本文件自己拟的名字**。

| 票号 | 票面实体 | 是否有原生出现记录 | 证据指针（file:line） | 缺口说明 |
| --- | --- | --- | --- | --- |
| #143 | Poopulon/Corn（`Poopulon`, `PoopulonCorn`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #144 | Cubulon/Cubulead（`Cubulead`, `Cubulon`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:1434` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收；本次只命中 Cubulon(A)，未命中 Cubulead |
| #145 | T-Bulon（`T-Bulon`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #146 | T-Bulon（`T-Bulon`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #147 | Chancebulon（`Chancebulon`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:3629` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #148 | 木/银/绿拟态（`Mimic_Green`, `Mimic_Silver`, `Mimic_Wood`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #149 | 木/银/绿拟态（`Mimic_Green`, `Mimic_Silver`, `Mimic_Wood`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #150 | 红/黑/鼠拟态（`Mimic_Black`, `Mimic_Rat`, `Mimic_Red`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #151 | 红/黑/鼠拟态（`Mimic_Black`, `Mimic_Rat`, `Mimic_Red`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #152 | 红/黑/鼠拟态（`Mimic_Black`, `Mimic_Rat`, `Mimic_Red`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #153 | 基座拟态（`PedestalMimic`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #154 | 基座拟态（`PedestalMimic`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #155 | 基座拟态（`PedestalMimic`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #156 | 墙拟态（`WallMimic`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #157 | 墙拟态（`WallMimic`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行；**拟态专项**：Mimic roll 判定共 300 次、仅 1 次为 True（build/gcpace-20261019-0119/native/A/player.log:1519），但日志没记录该次生成的是哪一种拟态 → 判定发生过、实例身份未知 |
| #158 | GunNut（`GunNut`） | 有原生实例读数 | `build/gcpace-20261019-0119/native/A/realplay.log:270` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #159 | Chain GunNut（`GunNut_Chain`） | 有原生实例读数 | `build/gcpace-20261019-0119/native/A/realplay.log:325` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #160 | Spectre GunNut（`GunNut_Spectre`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #161 | Spectre（`Spectre`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #162 | GrimReaper（`GrimReaper`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #163 | CursedReaper（`CursedReaper`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #164 | GripMaster（`GripMaster`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #165 | GripMaster（`GripMaster`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #166 | GripMaster（`GripMaster`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #167 | Displacer Beast（`DisplacerBeast`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:4133` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #168 | PhaseSpider（`PhaseSpider`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:2502` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #169 | Killithid（`Killithid`） | 只有 player.log 文本行 | `build/native237-floors-clean12b/native/B/player.log:13813` | 只有 Unity 的「Tried to spawn a … in an invalid location in room …」提示：该 prefab 曾在某房间尝试落点，**没有成功生成的证据**，也没有逐帧读数 |
| #170 | 蓝/黄枪巫（`WizardBlue`, `WizardYellow`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:2824`<br>`build/native237-floors-clean12b/native/A/realplay.log:1628` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #171 | 红枪巫（`WizardRed`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #172 | 紫枪巫（`WizardPurple`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:3873` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #173 | LeadWizard 双色/Jamerlengo/Jamromancer（`Jamerlengo`, `Jamromancer`, `LeadWizard`, `LeadWizard_Blue`） | 有原生实例读数 | `build/gcpace-bossanim3-20261019-0151/native/A/realplay.log:447`<br>`build/native237-floors-clean12b/native/A/realplay.log:3712` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收；本次只命中 LeadWizard(A)、LeadWizard_Blue(A)，未命中 Jamerlengo、Jamromancer |
| #174 | Necromancer（`Necromancer`） | 只有 player.log 文本行 | `build/native237-floors-clean12b/native/A/player.log:42466` | 只有插件「enemy target dropped: … guid=… room=…」行：该 prefab 的实例曾进入目标候选后被打掉，没有逐帧读数 |
| #175 | Cultist（`Cultist`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #176 | Kaliber Cultist（`Cultist_Kaliber`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #177 | Kaliber Cultist（`Cultist_Kaliber`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #178 | Kaliber（`Kaliber`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #179 | LeadMaiden/Fridge（`LeadMaiden`, `LeadMaiden_Fridge`） | 只有场景用例标签 | `build/native49o/native/A/realplay.log:127` | 该实体出现在专项场景脚本的 CHECK/CAPTURE 行，没有逐帧实例读数；本次只命中 LeadMaiden(B)，未命中 LeadMaiden_Fridge |
| #180 | ShotgunCreecher（`ShotgunCreecher`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #181 | 大小蘑菇（`MushroomGuy_Giant`, `MushroomGuy_Small`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:2224` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收；本次只命中 MushroomGuy_Small(A)，未命中 MushroomGuy_Giant |
| #182 | PowderSkull/Black/Head（`PowderSkull`, `PowderSkull_Black`, `PowderSkull_Head`） | 只有 Boss 表选择行 | `build/native237-floors-clean12b/native/A/player.log:9955` | 只证明 Boss 表选中该名，没有该 Boss 的实例读数；本次只命中 PowderSkull(D)，未命中 PowderSkull_Black、PowderSkull_Head |
| #183 | Shelleton（`Shelleton`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:3784` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #184 | Shelleton（`Shelleton`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:3784` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #185 | Shelleton（`Shelleton`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:3784` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #186 | Revolvenant（`Revolvenant`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #187 | Revolvenant（`Revolvenant`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #188 | BulletShark 大小（`BulletShark`, `BulletSharkBig`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #189 | BulletShark 大小（`BulletShark`, `BulletSharkBig`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #190 | Met（`Met`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:2826` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #191 | Met（`Met`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:2826` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #192 | Sunburst 双色（`Sunburst`, `Sunburst_Blue`） | 只有 player.log 文本行 | `build/native237-floors-clean12b/native/A/player.log:7461` | 只有插件「enemy target dropped: … guid=… room=…」行：该 prefab 的实例曾进入目标候选后被打掉，没有逐帧读数；本次只命中 Sunburst(C)，未命中 Sunburst_Blue |
| #193 | Dynamite/DynaM80（`DynaM80_Guy`, `DynamiteGuy`） | 有原生实例读数 | `build/gcpace-20261019-0119/native/A/realplay.log:534` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收；本次只命中 DynamiteGuy(A)，未命中 DynaM80_Guy |
| #194 | Dynamite/DynaM80（`DynaM80_Guy`, `DynamiteGuy`） | 有原生实例读数 | `build/gcpace-20261019-0119/native/A/realplay.log:534` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收；本次只命中 DynamiteGuy(A)，未命中 DynaM80_Guy |
| #195 | Bombshee（`Bombshee`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #196 | CoalGuy（`CoalGuy`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:3101` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #197 | CoalGuy（`CoalGuy`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:3101` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #198 | 冰/肉/金属立方体（`FleshCubeGuy`, `IceCubeGuy`, `MetalCubeGuy`, `MetalCubeGuy_TrapVersion`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:4132` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收；本次只命中 IceCubeGuy(A)，未命中 FleshCubeGuy、MetalCubeGuy、MetalCubeGuy_TrapVersion |
| #199 | 冰/肉/金属立方体（`FleshCubeGuy`, `IceCubeGuy`, `MetalCubeGuy`, `MetalCubeGuy_TrapVersion`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:4132` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收；本次只命中 IceCubeGuy(A)，未命中 FleshCubeGuy、MetalCubeGuy、MetalCubeGuy_TrapVersion |
| #200 | HellFace（`HellFace`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #201 | 钥匙/Chance 子弹（`ChanceBulletMan`, `KeybulletMan`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:4135`<br>`build/native237-floors-clean12b/native/A/realplay.log:1380` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #202 | 钥匙/Chance 子弹（`ChanceBulletMan`, `KeybulletMan`） | 有原生实例读数 | `build/native237-floors-clean12b/native/A/realplay.log:4135`<br>`build/native237-floors-clean12b/native/A/realplay.log:1380` | 只有出现/受击读数，未核对表现、同步与双端一致；不等于验收 |
| #203 | Tarnisher（`Tarnisher`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #204 | Tarnisher（`Tarnisher`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #205 | Mouser（`Mouser`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #206 | Cylinder 双色（`Cylinder`, `Cylinder_Red`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #207 | SnakeGuy（`SnakeGuy`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #208 | Musketball（`Musketball_Man`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #209 | Musketball（`Musketball_Man`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #210 | Terminator 杂兵（`BossFinalRobot_Terminator`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #211 | MineFlayer Claymore（`MineFlayer_Claymore`） | 只有 player.log 文本行 | `build/native59-motion-20261018-100801Z/native/A/player.log:1659` | 只有插件「enemy target dropped: … guid=… room=…」行：该 prefab 的实例曾进入目标候选后被打掉，没有逐帧读数；同名专项场景标签存在：MINEFLAYER(2 轮) |
| #212 | Chicken/Snake 变形结果（`Chicken`, `Snake`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #213 | Chicken/Snake 变形结果（`Chicken`, `Snake`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |
| #214 | Chicken/Snake 变形结果（`Chicken`, `Snake`） | 无原生出现记录 | — | build/ 日志中未找到该 prefab 名的任何出现行 |

## 5. 「有出现记录」与「已验收」的界线

本文件**只做出现性盘点**：

- Tier A 只说明「主机 / 客机日志里出现过这个 prefab 的实例，并带 guid、楼层、房间、血量读数」。它**不能**说明受击表现、动画相位、附属粒子、音效、镜头、双端视觉一致或帧耗时是否合格。
- Tier B/C/D 连实例读数都没有：B 只是「跑过该实体的专项脚本」，C 只是「文本里提过这个名字」，D 只是「Boss 表选中过这个名字」。
- **本文件不给任何票的通过 / 退回结论，也不修改任何票的状态。**`#143–#214` 这 72 张票在本文件里全部保持 `open`。
- 「有记录」的反面同样不成立：Tier NONE 只表示**在 `build/` 这 496 个目录、这批日志里没找到**，不表示游戏里不存在、也不表示玩家没见过。要下「不存在」的结论需要另一套证据（资源表 / 生成表），本文件没有做那件事。

## 6. 未验证项（明列，不做「应该没问题」的推断）

1. **楼层覆盖**：只有 F1,2,3,4 的实例读数；F5 以后、Bullet Hell、各 past 楼层、Boss Rush 变体全部没有实例读数。
2. **实体覆盖**：`COMBAT-ACTOR` 只覆盖 33 个 run、47 个已解析实体名；72 张票里 43 张完全没有实例读数。
3. **客机占位名**：19 个 `EtgmEnemy_N` 没能通过 guid 反查到 prefab 名（主机侧同 run 没有对应行）；这些实例真实存在但身份未知。
4. **拟态类（#148–#157）**：`Mimic roll` 判定共 300 次、仅 1 次为 `True`（`build/gcpace-20261019-0119/native/A/player.log:1519`），但日志没有记录该次生成的是哪一种拟态（`Mimic_Wood/Green/Silver/Red/Black/Rat/Pedestal/Wall` 一个都没出现）。这批票既不是「无记录」也不是「有记录」，只能记为**判定发生过、实例身份未知**。
5. **`ENEMY-HEALTH` 无法用于实体对照**：3663 行只有数字 `key`，没有 prefab 名或 guid，本文件仅当计数参考。
6. **`boss-gatling-*.json`（36 个）** 只解析了 `bossName` / `bossGuid` 一类字段用于交叉核对 GatlingGull；其余 `boss-*.json`（assembly 等）**没有逐字段解析**。
7. **`build/*/inputs/**` 是源码副本，不是日志**：本文件所有提取都排除该路径。若误把 `inputs/` 里的 `.cs` 当证据，会得到「`ENEMY-SPAWN` 存在」这类错误结论。
8. **双端一致性未核对**：`双端读数` 列只表示「该 prefab 在同一 run 的两份日志里都出现过」，既不表示两端数值 / 位置一致，也不是逐实例配对。
9. **实例级跨端配对未做**：A/B 两侧 `instance` 值不同（key=36 在 A 为 -90802、在 B 为 -145584），本文件只做到 prefab 级配对。
10. **行号口径**：本文件所有 `file:line` 行号按「只以 `\n` 换行符切分」计算（等价于 `grep -n` / `rg -n` 的计数）。部分 `player.log` 含裸 CR 行，用通用换行模式（如 Python 默认）读同一文件会让行号偏大 0–3 行，属口径差异不是指针错误。
11. **扫描期间 `build/` 在变化**：本文件数字是快照，重跑提取会得到略有差异的目录数。

## 7. 中间产物与复现

全部脚本与原始提取结果在 `local/logminer/`（未写到别处）：

| 文件 | 内容 |
| --- | --- |
| `survey.py` / `survey.json` | 目录级 `player.log` 普查 |
| `logfiles.py` / `logfiles.json` | `build/` 下全部 `.log` 清单（8355 个） |
| `extract.py` / `raw_*.json` | `COMBAT-ACTOR`(4255) / `BOSS-GULL identity`(34) / `COMBAT-ROOM`(479) / `COMBAT-VOLLEY`(9713) / 场景标签 提取 |
| `plog.py` / `plog.json` | `player.log` 文本行提取（target dropped / 非法落点 / Boss 表 / `ENEMY-HEALTH`） |
| `aggregate.py` / `entities.json` | 按实体聚合 |
| `finalize.py` / `table1.json` | 表1 数据（含战斗 / 双端判定） |
| `index.py` / `ticket-index.json` | 72 票 → 证据分层 |
| `emit.py` / `write_docs.py` | 生成本文件与同名 JSON |

复现：

```bash
cd <repo>
PYTHONIOENCODING=utf-8 python local/logminer/survey.py
PYTHONIOENCODING=utf-8 python local/logminer/logfiles.py
PYTHONIOENCODING=utf-8 python local/logminer/extract.py
PYTHONIOENCODING=utf-8 python local/logminer/plog.py
PYTHONIOENCODING=utf-8 python local/logminer/aggregate.py
PYTHONIOENCODING=utf-8 python local/logminer/finalize.py
PYTHONIOENCODING=utf-8 python local/logminer/index.py
PYTHONIOENCODING=utf-8 python local/logminer/emit.py
PYTHONIOENCODING=utf-8 python local/logminer/write_docs.py
```

本文件只读 `build/`；只写 `docs/current/` 与 `local/logminer/`；未修改 `src/`、`tests/`；未运行游戏或编译；未调用 Gitea 写接口；未修改任何票。

---

生成脚本：`local/logminer/write_docs.py`（快照 2026-10-19 02:29:51）。本文件不含通过 / 退回结论。