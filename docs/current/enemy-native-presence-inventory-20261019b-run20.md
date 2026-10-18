# Boss / 小怪 原生出现记录：增量盘点（run20 与 02:29 后新增跑测）

> 增量快照：2026-10-19 04:18:00，对 `build/` 的只读静态扫描结果。
>
> 本文件是 `docs/current/enemy-native-presence-inventory-20261019.md` 的**增量附录**，独立成文，未改动原文件。
>
> **本文件全部数字与原文件不可混用。** 原文件是 2026-10-19 02:29:51 / 496 个跑测目录的快照；本文件是 2026-10-19 04:18:00 / 503 个目录的快照，其中 **8 个目录纳入统计**（另有 2 个见第 8 节），只覆盖 02:29:51 之后新增或更新的跑测目录，不复核、不改写原文件第 0–8 节。
>
> 本文件只回答一个问题：**这些实体在新增跑测日志里到底有没有出现过**。有记录 **不等于** 已验收；本文件**不给任何票的通过 / 退回结论**，不修改任何票状态。

---

## 0. 摘要

| 项目 | 数值 | 说明 |
| --- | --- | --- |
| 纳入统计的增量跑测目录 | **8 个** | 新目录 1 个 `floors3-run20-20261019-0900` + B3 已列的 7 个；另 2 个（run21/run22）见第 8 节，未并入 |
| 增量日志 | 16 份 `player.log` + 16 份 `realplay.log` | 8 目录 × A/B 双端 |
| 已解析 prefab 名（去重） | **17 个** | 全部 guid 在原盘点里出现过 → **新增实体 0 个** |
| 新增 guid | **0 个** | 17 个 guid 全在原盘点 guid 集合内 |
| 客机占位名 | 41 个 → **14 个 guid** | 14 个 guid 全部可回指已知 prefab |
| `BOSS-ANIM` id | **39** = GatlingGull；**18** = Meduzi | 仅 B（客机）侧；A 侧 0 行 |
| 2 层 boss 首次出现实例读数 | **Meduzi**，1 例 | 原盘点只有 Boss 表选择行；本增量首次有 `COMBAT-ACTOR` + `BOSS-GULL identity` + assembly + egress |
| `#143–#214` 增量内有读数 | 11 票（A 7 / C 3 / D 1） | 这 11 票在原盘点里都**已有** Tier |
| **从 NONE 变成有记录** | **0 票** | 原盘点 43 张 NONE 票在本增量内仍全部零观测 |
| **Tier 变化票数** | **0 票** | 合并口径仍是 A=23 / B=1 / C=4 / D=1 / NONE=43，与原盘点相同 |
| 仍零观测 | **43 票** | 票号清单见 5.3 |
| 字面量 `Gorgun` | **0 条日志** | 只出现在 Gitea 票面文本；2 层 boss 的 prefab 名是 `Meduzi` |

---

## 1. 增量范围与证据源

### 1.1 判定口径

- 判定：目录本身、或其中 `native/{A,B}/player.log`、`native/{A,B}/realplay.log` 的 mtime 晚于原盘点快照（2026-10-19 02:29:51）→ 计入增量。
- 结果：命中 **8 个**目录，全部有 A/B 双端两份日志，且都有 `case-result.json`。
- 目录基数：`build/` 现有 **503** 个目录（含 `build/__pycache__`）、64 个散落文件，顶层 567 项。原盘点记的是 496 目录 / 555 项，**两者不要互相换算或混用**。
- 时长口径沿用原盘点：`realplay.log` 内首行时间戳 → 末行时间戳，**不同 run、不同侧不可混用**。

### 1.2 数据源分层（与原盘点 1.3 节同口径）

| # | 源 | 文件 | 本增量命中 | 能证明 | 不能证明 |
| --- | --- | --- | --- | --- | --- |
| S1 | `COMBAT-ACTOR` | `native/<A/B>/realplay.log` | 8 run / 16 份 | 实例级 prefab 名 + guid + 楼层 + 房间 + 坐标 + 血量 + dead/gone | 表现是否正确、双端逐帧是否一致 |
| S2 | `BOSS-GULL identity` | `realplay.log` | run20 的 A/B 各 2 条 | Boss prefab 名 + guid + healthMax + 房间 | 战斗过程是否正确 |
| S3 | `<ENTITY>-CHECK/-CAPTURE` | `realplay.log` | **0 个实体级标签** | 该 run 跑过该实体专项脚本 | — |
| S4 | `enemy target dropped:` | `player.log` | 8 run / **123 行** | 该 prefab 实例进入目标候选后被打掉（带 guid） | 逐帧读数 |
| S5 | `Tried to spawn a … invalid location` | `player.log` | 8 run / **153 行** | 该 prefab 曾在某房间尝试落点 | 是否真的生成成功 |
| S6 | `Adding/Returning valid boss` | `player.log` | 8 run / **42 + 14 行** | Boss 表选中了该 Boss 名 | 该 Boss 是否真的入场 |
| S7 | `BOSS-ANIM` | `player.log` | 8 run，**全部在 B 侧** | boss 动画相位（id + clip + frameIdx） | prefab 名（须靠 id → key → guid 反查） |
| S8 | `PROGRESSION-ASSEMBLY-ROUTE` | `realplay.log` | run20 的 4 行（A/B 各 2） | approach 房间 + boss 房间 + rooms 数 | 组装是否成功（另有 `boss-assembly.tsv`） |

> 与原盘点一致：`ENEMY-SPAWN`、`BOSS-ASSEMBLY`、`GENERATED-OBJECTS`、`asset role=` 在日志里仍是 **0 行**；`DEATH-BOSS` 仍只存在于源码副本。

### 1.3 8 个增量目录

| run 目录 | 目录 mtime | `realplay.log` 时长 A / B（s） | `COMBAT-ACTOR` 行 A / B | 不同 instance 值 A / B | guid A ∩ B / 并集 | `COMBAT-ROOM` A / B | `PROGRESSION-FLOOR` passed | `BOSS-ANIM`（B 侧） |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `aboff-run12-20261019-0500` | 2026-10-19 03:19:15 | 245.7 / 235.5 | 57 / 87 | 31 / 30 | 10 / 10 | 8 / 8 | 1, 2 | id=39×162 |
| `allocattr-run11-20261019-0430` | 2026-10-19 03:12:56 | 246.0 / 235.8 | 53 / 78 | 30 / 31 | 10 / 10 | 8 / 8 | 1, 2 | id=39×152 |
| `audiohook-run18-20261019-0740` | 2026-10-19 03:46:00 | 214.7 / 204.5 | 29 / 47 | 18 / 30 | 8 / 10 | 8 / 8 | 1, 2 | id=39×125 |
| `bossawake-run9-20261019-0350` | 2026-10-19 03:00:49 | 231.6 / 221.2 | 63 / 32 | 31 / 15 | 7 / 10 | 8 / 8 | 1, 2 | id=39×143 |
| `bossroom-run3-20261019-0240` | 2026-10-19 02:33:00 | 174.5 / 163.5 | 50 / 77 | 31 / 31 | 9 / 9 | 7 / 7 | 1 | id=39×114 |
| `bosssnap-run8-20261019-0340` | 2026-10-19 02:54:52 | 156.9 / 146.3 | 32 / 51 | 25 / 30 | 10 / 10 | 7 / 7 | 1 | id=39×96 |
| `bossstate-run5-20261019-0255` | 2026-10-19 02:42:18 | 161.2 / 150.5 | 33 / 58 | 27 / 31 | 9 / 10 | 7 / 7 | 1 | id=39×100 |
| `floors3-run20-20261019-0900` | 2026-10-19 04:03:59 | 425.6 / 415.2 | 69 / 120 | 37 / 50 | 15 / 17 | 18 / 18 | 1, 2, 3 | id=18×155, id=39×132 |

- 7 个旧 run 的 `COMBAT-ACTOR` 行数（144 / 131 / 76 / 95 / 127 / 83 / 91）与 B3 第 8.1 节一致；本文件没有回改它们。
- 5 个 run 有 `PROGRESSION-FLOOR` floor=2 passed=True：4 个旧 run + run20；run20 另有 floor=3。
- 但**2 层的房间与敌人读数只有 run20 有**：其余 4 个 2 层 run 的 2 层 `COMBAT-ROOM` 为 0 行、2 层 `COMBAT-ACTOR` 行 0、`stateFloor=2` 0 行。
- 7 个旧 run 的 `COMBAT-ROOM` 全部是 floor=1。

---

## 2. run20 专章：`floors3-run20-20261019-0900`

### 2.1 基本信息

| 项目 | 值 | 证据指针 |
| --- | --- | --- |
| 用例 | `NativeFloorProgression`，`floors=3`，`seconds=240` | `build/floors3-run20-20261019-0900/case-result.json` |
| 状态字段 | `status=NATIVE_OBSERVED_REVIEW_REQUIRED` / `nativeAcceptance=REVIEW_REQUIRED` | 同上 |
| 起止 | `2026-10-19T03:56:24+08:00` → `2026-10-19T04:03:59+08:00` | 同上（`startedAt` / `completedAt`） |
| 产品身份 | `CBCC631DBDE9AED53EDE5C277938FAD2EAF7D238E70C1ED2D4F85F9E1DC19786` | 同上 `productSha256` |
| `realplay.log` 时长 | A=425.6 s（1.58→427.14）、B=415.2 s | 两侧首末行 |
| 楼层 | 1、2、3（`PROGRESSION-FLOOR` 全 passed） | `build/floors3-run20-20261019-0900/native/A/realplay.log:164` / `build/floors3-run20-20261019-0900/native/A/realplay.log:1146` / `build/floors3-run20-20261019-0900/native/A/realplay.log:2168` |
| 战斗统计 | `combatBossesSeen=2`，`combatFloors=2`，`combatHits=244/312` | `case-result.json` 的 `peerSummaries` |

> 注意：3 层只出现在 `PROGRESSION-FLOOR` 与 `floor-progression.tsv` 里，**没有任何 3 层房间或敌人读数**（见 2.6）。

### 2.2 房间序列（A 侧 `COMBAT-ROOM`，18 行）

| 楼层 | step | 房间 | 类别 | 出现时间（s） | 指针 |
| --- | --- | --- | --- | --- | --- |
| 1 | 1 | `Castle_Easy_Bulletman_Dance_002` | NORMAL | 49.92 | `build/floors3-run20-20261019-0900/native/A/realplay.log:166` |
| 1 | 2 | `Castle_SDU_Joe_006` | NORMAL | 62.15 | `build/floors3-run20-20261019-0900/native/A/realplay.log:245` |
| 1 | 3 | `Castle_Whirlydoos` | HUB | 73.03 | `build/floors3-run20-20261019-0900/native/A/realplay.log:295` |
| 1 | 4 | `Castle_Monicas_Apartment_001` | NORMAL | 89.07 | `build/floors3-run20-20261019-0900/native/A/realplay.log:395` |
| 1 | 5 | `Castle_Hub_003` | HUB | 99.00 | `build/floors3-run20-20261019-0900/native/A/realplay.log:464` |
| 1 | 6 | `Boss Foyer (east)` | SPECIAL | 138.63 | `build/floors3-run20-20261019-0900/native/A/realplay.log:689` |
| 1 | 7 | `GatlingGullRoom05` | BOSS | 152.12 | `build/floors3-run20-20261019-0900/native/A/realplay.log:745` |
| 1 | 8 | `Exit_Room_Basic` | EXIT | 206.77 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1075` |
| 2 | 1 | `Gungeon_SDU_Joe_020` | NORMAL | 232.21 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1183` |
| 2 | 2 | `Gungeon_Joe_Trap_004` | NORMAL | 242.98 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1263` |
| 2 | 3 | `Gungeon_Brent_Hub_02` | HUB | 263.67 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1357` |
| 2 | 4 | `Gungeon_Normal_SunGuysBelchingBullets` | NORMAL | 298.60 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1541` |
| 2 | 5 | `Gungeon_Bat_Snipe_001` | CONNECTOR | 309.61 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1599` |
| 2 | 6 | `Gungeon_Joe_Learn_014` | NORMAL | 326.93 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1707` |
| 2 | 7 | `Gungeon_SDU_Joe_011` | NORMAL | 337.71 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1776` |
| 2 | 8 | `Boss Foyer (south)` | SPECIAL | 348.45 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1831` |
| 2 | 9 | `MeduziRoom01` | BOSS | 356.11 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1870` |
| 2 | 10 | `Exit_Room_Basic` | EXIT | 403.80 | `build/floors3-run20-20261019-0900/native/A/realplay.log:2098` |

- 1 层 8 间（含 `GatlingGullRoom05`，`category=BOSS`）、2 层 10 间（含 `MeduziRoom01`，`category=BOSS`）。
- B 侧同 18 行，房间名与时序一致（逐行比对未做，只比对行数与房间名，见第 6 节）。

### 2.3 1 层 boss：`GatlingGull`

| 证据类型 | A（主机） | B（客机） |
| --- | --- | --- |
| `COMBAT-ACTOR` | `build/floors3-run20-20261019-0900/native/A/realplay.log:764`（10 行、1 实例、health 700→28.43、被锁定 41 次） | `build/floors3-run20-20261019-0900/native/B/realplay.log:803`（`name=EtgmEnemy_39`，health 700→39.0、被锁定 53 次） |
| `BOSS-GULL identity` | `build/floors3-run20-20261019-0900/native/A/realplay.log:731` | `build/floors3-run20-20261019-0900/native/B/realplay.log:764` |
| `BOSS-ANIM` | **0 行** | id=39，132 行，L1410–L6058 |
| `COMBAT-ROOM` | `build/floors3-run20-20261019-0900/native/A/realplay.log:745`（floor=1 step=7 category=BOSS） | 同 18 行之一 |
| `PROGRESSION-ASSEMBLY-ROUTE` | `build/floors3-run20-20261019-0900/native/A/realplay.log:725` | `build/floors3-run20-20261019-0900/native/B/realplay.log:759` |
| `native/A/boss-assembly.tsv` | floor=1、passed=True、present=2/2、boarded=True、introObserved=True | 同文件 peer 列 present |
| `native/A/boss-egress.tsv` | `GatlingGullRoom05` → `Exit_Room_Basic` `PASS` | — |
| `native/A/boss-gatling-1.json` | `bossName`=GatlingGull(Clone)、`bossGuid`=ec6b674e0acd4553b47ee94493d66422、`bossHealthMax`=700、`gull`=True | 同格式，B 侧一份 |

结论（只讲有无）：**有原生出现记录**，且 A/B 双侧都有实例读数和 Boss 身份行，血量从 700 掉到 28.43（A）。

### 2.4 2 层 boss：`Meduzi`（票面写「Gorgun/Meduzi」的那个）

| 证据类型 | A（主机） | B（客机） |
| --- | --- | --- |
| `COMBAT-ACTOR` | `build/floors3-run20-20261019-0900/native/A/realplay.log:1877`（9 行、1 实例、health 974.999939→40.02665、被锁定 35 次） | `build/floors3-run20-20261019-0900/native/B/realplay.log:1989`（`name=EtgmEnemy_18`，health 974.999939→40.02665、被锁定 48 次） |
| `BOSS-GULL identity` | `build/floors3-run20-20261019-0900/native/A/realplay.log:1861` | `build/floors3-run20-20261019-0900/native/B/realplay.log:1968` |
| `BOSS-ANIM` | **0 行** | id=18，155 行，L6804–L11571；clip 前 3：`null ×116、idle_gun ×15、spin ×7` |
| `COMBAT-ROOM` | `build/floors3-run20-20261019-0900/native/A/realplay.log:1870`（floor=2 step=9 category=BOSS） | 同 18 行之一 |
| `PROGRESSION-ASSEMBLY-ROUTE` | `build/floors3-run20-20261019-0900/native/A/realplay.log:1854` | `build/floors3-run20-20261019-0900/native/B/realplay.log:1963` |
| `native/A/boss-assembly.tsv` | floor=2、passed=True、present=2/2、boarded=True | 同文件 peer 列 present |
| `native/A/boss-egress.tsv` | `MeduziRoom01` → `Exit_Room_Basic` `PASS` | — |
| `native/A/boss-gatling-2.json` | `bossName`=Meduzi(Clone)、`bossGuid`=c367f00240a64d5d9f3c26484dc35833、`bossHealthMax`=975、`unknowns`=[`intro-phase-unreadable`] | 同格式，B 侧一份 |

结论（只讲有无）：**有原生出现记录**。2 层 boss 在原盘点里只有 Boss 表选择行（`D 级`），本增量**首次**拿到它的实例读数、身份行、组装凭据与离场凭据。

> `Gorgun` 只是票面标题里的中文/英文艺名（Gitea 票 #84「蛇发女妖 Gorgun/Meduzi」）。**游戏日志里字面量 `Gorgun` 是 0 行**（全 `build/` 扫过 `*.log`/`*.json`/`*.tsv`）；本文件不把票面艺名当 prefab 名。

### 2.5 `BOSS-ANIM` 的 id 如何对应到 prefab（走 key → guid）

| id | 侧 | 行数 | 首/末行 | 同侧 `COMBAT-ACTOR` key | key → guid | A 侧该 guid 的名字 | 房间 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 39 | B | 132 | L1410 / L6058 | 39 | `ec6b674e0acd4553b47ee94493d66422` | `GatlingGull` | `GatlingGullRoom05` |
| 18 | B | 155 | L6804 / L11571 | 18 | `c367f00240a64d5d9f3c26484dc35833` | `Meduzi` | `MeduziRoom01` |

- 映射链：B 侧 `BOSS-ANIM id=N` → B 侧 `COMBAT-ACTOR key=N` → guid → A 侧同名 guid 的 `COMBAT-ACTOR` 行 → prefab 名 + 房间。三处 key 值（39、18）在两份日志里一致，未发现 key 冲突。
- **本文统计的 8 个目录里，A 侧一条 `BOSS-ANIM` 都没有**（A 侧计数全为 0），该行只出现在 B 侧。
- 但**全库不是只有 B 侧**：截至 2026-10-19 04:16，全库 18 个含该行的 `player.log` 里 17 个在 B 侧、**1 个在 A 侧**（`build/bosscap-run22-20261019-0413/native/A/player.log`，仍在写入）——见第 8 节。原盘点的「全库只有 B 侧」在这次快照下已不成立。
- 反向不成立：`bossroom-run3-20261019-0240` / `bosssnap-run8-20261019-0340` 有 Gull 实例与身份行，但 `BOSS-ANIM` 计数为 0 → 不能用「没有 BOSS-ANIM」推断「没有 boss」。
- 边界：`BOSS-ANIM` 行**不带楼层字段**，上表楼层来自同侧 `COMBAT-ACTOR` 反查。

### 2.6 3 层：进度 passed，但零房间零实体

| 检查项 | 读数 | 指针 |
| --- | --- | --- |
| `PROGRESSION-FLOOR` floor=3 | passed=True，t=426.89 | `build/floors3-run20-20261019-0900/native/A/realplay.log:2168` |
| `floor-progression.tsv` floor=3 | True（A、B 各一行） | `build/floors3-run20-20261019-0900/native/A/floor-progression.tsv` |
| `COMBAT-ROOM` floor=3 | **0 行** | — |
| `COMBAT-ACTOR` `stateFloor=3` | **0 行** | — |
| 3 层 Boss 表 | Adding `BossTable_03_*` ×3（`Powderskull` / `Tank` / `MineFlayer`），Returning `Tank` | `build/floors3-run20-20261019-0900/native/A/player.log:10647 / :10651 / :10655 / :10659` |
| 3 层 boss 实例 | **0 行**（无 identity、无 `COMBAT-ACTOR`、无 assembly floor=3） | — |

结论（只讲有无）：3 层**有进度与 Boss 表选择记录，没有任何房间/敌人/boss 实例记录**。本轮在到达 3 层后随即结束（末行 t=427.14 为 `PASS real play`）。

### 2.7 run20 的 16 个点名实体（A 侧 `COMBAT-ACTOR`）

| 实体（prefab） | guid | 楼层 | 房间 | 出现时间（s） | 行 / 实例 | healthMax | 被锁定 | 掉血 | dead / gone | 首次指针 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `Bullat_Giant` | `1a4872dafdb34fd29fe8ac90bd2cea67` | 2 | Gungeon_Bat_Snipe_001 | 317.3–317.3 | 1 / 1 | 15.7999992 | 4 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:1639` |
| `BulletMan` | `01972dee89fc4404a5c408d50007dad5` | 1,2 | Castle_Easy_Bulletman_Dance_002, Castle_Hub_003, Castle_Monicas_Apartment_001, Gungeon_SDU_Joe_020 | 54.9–237.2 | 17 / 15 | 19.5 | 64 | 是 | F / T | `build/floors3-run20-20261019-0900/native/A/realplay.log:199` |
| `BulletRifleMan` | `31a3ea0c54a745e182e22ea54844a82d` | 2 | Gungeon_Bat_Snipe_001 | 317.3–317.3 | 1 / 1 | 24.4399986 | 5 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:1640` |
| `BulletShotgunMan` | `128db2f0781141bcb505d8f00f9e4d47` | 1 | Castle_Hub_003 | 105.1–110.1 | 3 / 2 | 30.0 | 9 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:495` |
| `BulletShotgunMan_Blue` | `b54d89f9e802455cbb2b8a96a31e8259` | 1 | Castle_Hub_003 | 120.1–125.1 | 3 / 2 | 34.0 | 7 | 是 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:606` |
| `Cubulon` | `864ea5a6a9324efc95a0dd2407f42810` | 2 | Gungeon_Brent_Hub_02 | 292.3–292.3 | 2 / 2 | 39.0 | 8 | 否 | F / T | `build/floors3-run20-20261019-0900/native/A/realplay.log:1489` |
| `DynamiteGuy` | `c0260c286c8d4538a697c5bf24976ccf` | 1 | Castle_Hub_003 | 105.1–105.1 | 1 / 1 | 10.0 | 0 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:497` |
| `FloatingEye` | `7b0b1b6d9ce7405b86b75ce648025dd6` | 2 | Gungeon_SDU_Joe_011 | 342.3–342.3 | 2 / 2 | 26.0 | 4 | 否 | F / T | `build/floors3-run20-20261019-0900/native/A/realplay.log:1795` |
| `GatlingGull` | `ec6b674e0acd4553b47ee94493d66422` | 1 | GatlingGullRoom05 | 155.1–200.2 | 10 / 1 | 700.0 | 41 | 是 | F / T | `build/floors3-run20-20261019-0900/native/A/realplay.log:764` |
| `Ghost` | `4db03291a12144d69fe940d5a01de376` | 2 | Gungeon_AG&D_Room_043 | 357.3–407.4 | 11 / 1 | 32.5 | 0 | 否 | F / T | `build/floors3-run20-20261019-0900/native/A/realplay.log:1876` |
| `GrenadeGuy` | `4d37ce3d666b4ddda8039929225b7ede` | 1 | Castle_Hub_003 | 120.1–120.1 | 2 / 2 | 13.0 | 2 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:604` |
| `GunNut` | `ec8ea75b557d4e7b8ceeaacdf6f8238c` | 1,2 | Castle_Hub_003, Castle_SDU_Joe_006, Gungeon_SDU_Joe_020 | 70.0–237.2 | 4 / 3 | 100.0 | 20 | 是 | F / T | `build/floors3-run20-20261019-0900/native/A/realplay.log:278` |
| `GunNut_Chain` | `463d16121f884984abe759de38418e48` | 1 | Castle_Whirlydoos | 80.0–80.0 | 1 / 1 | 84.0 | 22 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:338` |
| `Meduzi` | `c367f00240a64d5d9f3c26484dc35833` | 2 | MeduziRoom01 | 357.3–397.4 | 9 / 1 | 974.999939 | 35 | 是 | F / T | `build/floors3-run20-20261019-0900/native/A/realplay.log:1877` |
| `RubberBulletMan` | `6b7ef9e5d05b4f96b04f05ef4a0d1b18` | 1 | Castle_Whirlydoos | 85.0–85.0 | 1 / 1 | 7.0 | 19 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:372` |
| `WizardYellow` | `206405acad4d4c33aac6717d184dc8d4` | 2 | Gungeon_Bat_Snipe_001 | 322.3–322.3 | 1 / 1 | 24.4399986 | 9 | 否 | F / F | `build/floors3-run20-20261019-0900/native/A/realplay.log:1679` |

- 「被锁定」= 同侧 `COMBAT-VOLLEY` 的 `target=` 命中该实例名的次数；「掉血」= 同一 instance 的首末 health 出现下降。
- run20 的 B 侧**没有任何点名实体**：120 行 `COMBAT-ACTOR` 全是 `EtgmEnemy_N` 占位名（见 2.8）。所以 run20 的「双端读数」只能在 prefab/guid 级说，不是逐实例配对。
- run20 **没有任何 dead=True 读数**：`GatlingGull` 与 `Meduzi` 本体 dead 恒为 False，只有 gone=True。
- 本增量全部 3 条 dead=True 都在 A 侧、health=0.0：`BulletMan`（`build/aboff-run12-20261019-0500/native/A/realplay.log:596`）、`RubberBulletMan`（`build/bossroom-run3-20261019-0240/native/A/realplay.log:486`）、`BulletMan`（`build/bosssnap-run8-20261019-0340/native/A/realplay.log:233`）。

### 2.8 run20 的客机占位名（41 名 → 14 个 guid）

| guid | 解析出的 prefab | 占位名 | 楼层 | 出现 run 数 |
| --- | --- | --- | --- | --- |
| `01972dee89fc4404a5c408d50007dad5` | `BulletMan` | `EtgmEnemy_0`, `EtgmEnemy_2`, `EtgmEnemy_4`, `EtgmEnemy_6`, `EtgmEnemy_7`, `EtgmEnemy_8`, `EtgmEnemy_9`, `EtgmEnemy_10`, `EtgmEnemy_11`, `EtgmEnemy_20`, `EtgmEnemy_36`, `EtgmEnemy_38`, `EtgmEnemy_51`, `EtgmEnemy_52`, `EtgmEnemy_58` | 1,2 | 8 |
| `6b7ef9e5d05b4f96b04f05ef4a0d1b18` | `RubberBulletMan` | `EtgmEnemy_1`, `EtgmEnemy_37`, `EtgmEnemy_56`, `EtgmEnemy_57` | 1,2 | 8 |
| `cf2b7021eac44e3f95af07db9a7c442c` | `LeadWizard` | `EtgmEnemy_3` | 1 | 6 |
| `128db2f0781141bcb505d8f00f9e4d47` | `BulletShotgunMan` | `EtgmEnemy_12`, `EtgmEnemy_13` | 1 | 7 |
| `c367f00240a64d5d9f3c26484dc35833` | `Meduzi` | `EtgmEnemy_18` | 2 | 1 |
| `ec8ea75b557d4e7b8ceeaacdf6f8238c` | `GunNut` | `EtgmEnemy_19`, `EtgmEnemy_35`, `EtgmEnemy_53` | 1,2 | 8 |
| `7b0b1b6d9ce7405b86b75ce648025dd6` | `FloatingEye` | `EtgmEnemy_31`, `EtgmEnemy_32` | 2 | 1 |
| `463d16121f884984abe759de38418e48` | `GunNut_Chain` | `EtgmEnemy_33`, `EtgmEnemy_34` | 1,2 | 8 |
| `ec6b674e0acd4553b47ee94493d66422` | `GatlingGull` | `EtgmEnemy_39` | 1,2 | 8 |
| `864ea5a6a9324efc95a0dd2407f42810` | `Cubulon` | `EtgmEnemy_40` | 2 | 1 |
| `206405acad4d4c33aac6717d184dc8d4` | `WizardYellow` | `EtgmEnemy_42`, `EtgmEnemy_43` | 2 | 1 |
| `c0260c286c8d4538a697c5bf24976ccf` | `DynamiteGuy` | `EtgmEnemy_44` | 1,2 | 7 |
| `4d37ce3d666b4ddda8039929225b7ede` | `GrenadeGuy` | `EtgmEnemy_45`, `EtgmEnemy_46`, `EtgmEnemy_47`, `EtgmEnemy_48` | 1,2 | 7 |
| `b54d89f9e802455cbb2b8a96a31e8259` | `BulletShotgunMan_Blue` | `EtgmEnemy_49`, `EtgmEnemy_50` | 1 | 8 |

> 「解析」只表示该 guid 在某一 run 的 A 侧出现过同名行；**不等于**该占位实例被逐帧核对过。14 个 guid 全部可回指，未被解析的 guid 为 0 个。

---

## 3. 8 个增量 run 的实体并集（17 个已解析 prefab）

列说明：**双端 run 数** = 同一 run 内 A、B 两侧都出现该 guid 的 run 数（prefab 级，不是逐实例配对）。

| 实体（prefab） | guid | 楼层 | 出现 run 数 | 双端 run 数 | 锁定 run | 掉血 run | 死亡 run | 实例数 | healthMax | 首次指针 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `Bullat_Giant` | `1a4872dafdb34fd29fe8ac90bd2cea67` | 2 | 1 | 0 | 1 | 0 | 0 | 1 | 15.7999992 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1639` |
| `BulletMan` | `01972dee89fc4404a5c408d50007dad5` | 1,2 | 8 | 8 | 8 | 7 | 2 | 104 | 45.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:195` |
| `BulletRifleMan` | `31a3ea0c54a745e182e22ea54844a82d` | 2 | 1 | 0 | 1 | 0 | 0 | 1 | 24.4399986 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1640` |
| `BulletShotgunMan` | `128db2f0781141bcb505d8f00f9e4d47` | 1 | 8 | 7 | 8 | 5 | 0 | 12 | 30.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:549` |
| `BulletShotgunMan_Blue` | `b54d89f9e802455cbb2b8a96a31e8259` | 1 | 8 | 8 | 7 | 5 | 0 | 14 | 40.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:673` |
| `Cubulon` | `864ea5a6a9324efc95a0dd2407f42810` | 2 | 1 | 1 | 1 | 0 | 0 | 2 | 39.0 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1489` |
| `DynamiteGuy` | `c0260c286c8d4538a697c5bf24976ccf` | 1 | 6 | 5 | 3 | 0 | 0 | 6 | 10.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:551` |
| `FloatingEye` | `7b0b1b6d9ce7405b86b75ce648025dd6` | 2 | 1 | 1 | 1 | 0 | 0 | 2 | 26.0 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1795` |
| `GatlingGull` | `ec6b674e0acd4553b47ee94493d66422` | 1 | 8 | 8 | 5 | 5 | 0 | 8 | 700.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:858` |
| `Ghost` | `4db03291a12144d69fe940d5a01de376` | 2 | 1 | 0 | 0 | 0 | 0 | 1 | 32.5 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1876` |
| `GrenadeGuy` | `4d37ce3d666b4ddda8039929225b7ede` | 1 | 7 | 6 | 4 | 1 | 0 | 22 | 13.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:669` |
| `GunNut` | `ec8ea75b557d4e7b8ceeaacdf6f8238c` | 1,2 | 8 | 8 | 8 | 5 | 0 | 16 | 100.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:282` |
| `GunNut_Chain` | `463d16121f884984abe759de38418e48` | 1 | 8 | 8 | 8 | 7 | 0 | 15 | 90.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:337` |
| `LeadWizard` | `cf2b7021eac44e3f95af07db9a7c442c` | 1 | 6 | 6 | 6 | 0 | 0 | 6 | 15.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:446` |
| `Meduzi` | `c367f00240a64d5d9f3c26484dc35833` | 2 | 1 | 1 | 1 | 1 | 0 | 1 | 974.999939 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1877` |
| `RubberBulletMan` | `6b7ef9e5d05b4f96b04f05ef4a0d1b18` | 1 | 8 | 8 | 8 | 0 | 1 | 18 | 13.0 | `build/aboff-run12-20261019-0500/native/A/realplay.log:382` |
| `WizardYellow` | `206405acad4d4c33aac6717d184dc8d4` | 2 | 1 | 1 | 1 | 0 | 0 | 1 | 24.4399986 | `build/floors3-run20-20261019-0900/native/A/realplay.log:1679` |

与原盘点表1（66 个实体）对比：

| 差集 | 数量 | 说明 |
| --- | --- | --- |
| 增量新增、原盘点没有的 prefab | **0** | 17 个名字全部已在原盘点表1 出现过 |
| 增量新增 guid | **0** | 17 个 guid 全在原盘点 guid 集合内 |
| 增量新增的弱证据名字（无实例读数） | **5** | `Bullat`, `Bullat_Shotgun`, `KeybulletMan`, `Sunburst`, `TaserBulletMan` |
| 原盘点 66 个实体里，本增量没出现的 | 49 | 主要是 3、4 层与 F5 以后实体 |

> 关于 `Bullat`、`Bullat_Shotgun`、`TaserBulletMan`：它们**只有弱证据**（`player.log`「`enemy target dropped`」行），没有 `COMBAT-ACTOR` 实例读数，不能升级成 A。

---

## 4. 弱证据计数（S4 / S5 / S6）

| run 目录 | `enemy target dropped` A / B | 非法落点 A / B | Adding / Returning boss | `Mimic roll` 次数 / True |
| --- | --- | --- | --- | --- |
| `aboff-run12-20261019-0500` | 17 / 0 | 0 / 17 | 6 / 2 | 6 / 0 |
| `allocattr-run11-20261019-0430` | 14 / 0 | 0 / 17 | 6 / 2 | 6 / 0 |
| `audiohook-run18-20261019-0740` | 7 / 0 | 0 / 17 | 6 / 2 | 7 / 0 |
| `bossawake-run9-20261019-0350` | 12 / 0 | 0 / 17 | 6 / 2 | 6 / 0 |
| `bossroom-run3-20261019-0240` | 17 / 0 | 0 / 17 | 3 / 1 | 4 / 0 |
| `bosssnap-run8-20261019-0340` | 14 / 0 | 0 / 17 | 3 / 1 | 4 / 0 |
| `bossstate-run5-20261019-0255` | 14 / 0 | 0 / 17 | 3 / 1 | 4 / 0 |
| `floors3-run20-20261019-0900` | 28 / 0 | 0 / 34 | 9 / 3 | 7 / 0 |
| **合计** | **123** | **153** | **42 / 14** | **44 / 0** |

- 8 个 run 合计 44 次拟态判定、**True 0 次** → 本增量仍然没有任何拟态实例出现（与原盘点第 6 节第 4 条一致）。
- `enemy target dropped` **只出现在 A 侧**（8 个 run 全都有，run20 最多 28 行）；B 侧 0 行。
- 非法落点行**只出现在 B 侧**（每旧 run 17 行、run20 34 行）；A 侧 0 行。
- Boss 表行只在 run20 的 A 侧出现 3 层（`BossTable_01_*` / `BossTable_02_*` / `BossTable_03_*`）；其余 run 只到 1、2 层。

---

## 5. #143–#214 逐票增量对照（72 票）

口径沿用原盘点第 4 节，**只看「有没有原生出现记录」**：

| Tier | 含义 | 需要的最小证据 |
| --- | --- | --- |
| **A** | 有原生实例级读数 | `realplay.log` 里有该 prefab 的 `COMBAT-ACTOR` 行（guid + 楼层 + 房间） |
| **B** | 只有专项场景用例标签 | `<ENTITY>-CHECK/-CAPTURE` 行（本增量为 0 个实体级标签） |
| **C** | 只有 `player.log` 文本行 | `enemy target dropped:` 或 `invalid location in room` |
| **D** | 只有 Boss 表选择行 | `Adding valid boss: BossTable_03_Powderskull\|1` 之类 |
| **NONE** | 本增量内无任何原生出现记录 | 上述四类都没有 |

票面 prefab 名直接取自原盘点 JSON 的 `table2[].prefabs` 字段（72/72 一致），不是本文件自拟的名字。名字比对**忽略大小写**（与原盘点一致，例：票面 `PowderSkull` ↔ 日志 `Powderskull`）。

### 5.1 计数

| 口径 | A | B | C | D | NONE |
| --- | --- | --- | --- | --- | --- |
| 原盘点 2026-10-19 02:29:51 | 23 | 1 | 4 | 1 | 43 |
| **本增量（只看 8 个新 run）** | 7 | 0 | 3 | 1 | 61 |
| 合并口径（原盘点 ∪ 本增量） | 23 | 1 | 4 | 1 | 43 |

### 5.2 增量内有读数的 11 票

| 票号 | 票面实体 | 增量内读数 | 命中的 prefab | 证据指针 | 原盘点 Tier | 合并 Tier | Tier 变化 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| #144 | Cubulon/Cubulead | A | `Cubulon` | `build/floors3-run20-20261019-0900/native/A/realplay.log:1489` | A | A | 否 |
| #158 | GunNut | A | `GunNut` | `build/aboff-run12-20261019-0500/native/A/realplay.log:282` | A | A | 否 |
| #159 | Chain GunNut | A | `GunNut_Chain` | `build/aboff-run12-20261019-0500/native/A/realplay.log:337` | A | A | 否 |
| #170 | 蓝/黄枪巫 | A | `WizardYellow` | `build/floors3-run20-20261019-0900/native/A/realplay.log:1679` | A | A | 否 |
| #173 | LeadWizard 双色/Jamerlengo/Jamromancer | A | `LeadWizard` | `build/aboff-run12-20261019-0500/native/A/realplay.log:446` | A | A | 否 |
| #182 | PowderSkull/Black/Head | D | `PowderSkull` | `build/floors3-run20-20261019-0900/native/A/player.log:10647` | D | D | 否 |
| #192 | Sunburst 双色 | C | `Sunburst` | `build/floors3-run20-20261019-0900/native/B/player.log:8826`<br>`build/floors3-run20-20261019-0900/native/B/player.log:8830` | C | C | 否 |
| #193 | Dynamite/DynaM80 | A | `DynamiteGuy` | `build/aboff-run12-20261019-0500/native/A/realplay.log:551` | A | A | 否 |
| #194 | Dynamite/DynaM80 | A | `DynamiteGuy` | `build/aboff-run12-20261019-0500/native/A/realplay.log:551` | A | A | 否 |
| #201 | 钥匙/Chance 子弹 | C | `KeybulletMan` | `build/floors3-run20-20261019-0900/native/B/player.log:7657` | A | A | 否 |
| #202 | 钥匙/Chance 子弹 | C | `KeybulletMan` | `build/floors3-run20-20261019-0900/native/B/player.log:7657` | A | A | 否 |

- 其中 **7 票是 A**：#144, #158, #159, #170, #173, #193, #194。
- **3 票是 C**：#201、#202 只有 `KeybulletMan` 的非法落点行（run20 B 侧 `build/floors3-run20-20261019-0900/native/B/player.log:7657`）；#192 只有 `Sunburst` 的非法落点行（run20 B 侧 `build/floors3-run20-20261019-0900/native/B/player.log:8826`）。三票都没有实例读数。
- **1 票是 D**（#182）：只有 3 层 Boss 表 `BossTable_03_Powderskull|1` 的 Adding 行，**该票两个 prefab（`PowderSkull_Black`、`PowderSkull_Head`）本增量内零观测**。
- 这 11 票在原盘点里**都已有 Tier**，所以合并口径不变。

### 5.3 仍然零观测的 43 票

这 43 票在**本增量的 8 个 run** 里没有任何 `COMBAT-ACTOR` / `player.log` / 实体级场景标签 / Boss 表行。它们与原盘点的 NONE 名单**完全相同**：

| 票号 |
| --- |
| #143, #145, #146, #148, #149, #150, #151, #152 |
| #153, #154, #155, #156, #157, #160, #161, #162 |
| #163, #164, #165, #166, #171, #175, #176, #177 |
| #178, #180, #186, #187, #188, #189, #195, #200 |
| #203, #204, #205, #206, #207, #208, #209, #210 |
| #212, #213, #214 |

按族归类（票面实体，便于扫读）：

| 类别 | 票号 |
| --- | --- |
| 拟态类（木/银/绿/红/黑/鼠/基座/墙） | #148–#157 |
| Poopulon / T-Bulon / Spectre GunNut / Spectre | #143、#145、#146、#160、#161 |
| GrimReaper / CursedReaper / GripMaster | #162–#166 |
| WizardRed / Cultist / Cultist_Kaliber / Kaliber | #171、#175–#178 |
| ShotgunCreecher / Revolvenant / BulletShark 大小 | #180、#186–#189 |
| Bombshee / HellFace / Tarnisher / Mouser | #195、#200、#203、#204 |
| Cylinder 双色 / SnakeGuy / Musketball / Terminator 杂兵 | #205–#210 |
| Chicken/Snake 变形结果 | #212–#214 |

### 5.4 与原盘点的差异结论

| 问题 | 答案 |
| --- | --- |
| 哪些票**从 NONE 变成有记录**？ | **0 票**。43 张 NONE 票在本增量内全部仍零观测 |
| 哪些票**Tier 上升**？ | **0 票**。11 票的合并 Tier 与原盘点一致 |
| 哪些票**Tier 下降**？ | **0 票**。本增量不推翻原盘点任何判定；「本增量内无读数」不等于原盘点读数作废 |
| 新增实体数 | **0 个** |
| 新增 guid 数 | **0 个** |
| 仍零观测票数 | **43 票** |

---

## 6. 未验证项（明列，不做「应该没问题」的推断）

1. **逐实例跨端配对未做**：run20 的 B 侧 120 行全是 `EtgmEnemy_N` 占位名，只能做到 guid 级双端；A/B 的 `instance` 值不同，本文件没有配对到实例。
2. **双端逐帧一致性未核对**：「双端 run 数」只表示同一 run 两侧都出现过该 guid。位置、血量、动画相位是否一致**未验证**。
3. **B 侧 `COMBAT-ROOM` 未逐时间戳对齐**：只比了行数（18 = 18）与房间名集合，没有逐行对时刻。
4. **`BOSS-ANIM` 无楼层字段**：2.5 的楼层归属靠反查；若同一 id 在不同楼层复用，本方法无法区分。本次 id 18 / 39 各对应唯一 guid，未发现复用。
5. **3 层是否真的进入过房间未验证**：只有 floor-counter / `PROGRESSION-FLOOR` 证据；没有 3 层房间、敌人或 boss 实例读数。
6. **`boss-gatling-*.json` 只解析了 5 个字段**（`bossName / bossGuid / bossHealthMax / gull / unknowns`）；其余 `boss-*` 字段未逐字段解析。
7. **`build/*/inputs/**` 是源码副本，不是日志**：本文件全部提取排除该路径。
8. **41 个占位名的「解析」只到 guid 级**：只证明某 run 的 A 侧出现过同名 guid 的点名行，没有逐实例确认。
9. **`Gorgun` 是否为独立 prefab 未验证**：只证明了游戏日志 0 行；票面标题把它与 `Meduzi` 并列，本文件不据此下「不存在」结论。
10. **未覆盖的楼层**：没有 F5 及以后、Bullet Hell、各 past、Boss Rush、DLC 的实例读数。本增量最高到 F3（且 F3 零实体）。
11. **行号口径**：全部 `file:line` 行号按「只以 `\n` 切分」计算（等价 `grep -n` / `rg -n`）。部分 `player.log` 含裸 CR，用通用换行模式读同一文件会让行号偏大 0–3 行，属口径差异。
12. **扫描期间 `build/` 仍在变化**：run20 目录 mtime 为 2026-10-19 04:03:59，本文件数字是该时刻的快照。
13. **不给任何票结论**：本文件不判断 #143–#214、#77–#121 中任何一张的通过 / 退回，也不修改票状态。

---

## 7. 复现与文件清单

全部脚本与中间结果写在 `local/logminer/`（新增文件，未改动原盘点的任何脚本）：

| 脚本 / 文件 | 作用 |
| --- | --- |
| `local/logminer/incr5.py` | 增量目录发现 + `COMBAT-ACTOR` / `COMBAT-ROOM` / `PROGRESSION-FLOOR` / `BOSS-ANIM` 提取 |
| `local/logminer/incr6.py` | 按实体聚合、`BOSS-ANIM` id 直方图、楼层/房间汇总 |
| `local/logminer/incr7.py` | `player.log` 文本行提取（dropped / invalid / boss 表 / mimic / 场景标签） |
| `local/logminer/incr8.py` | 72 票 Tier 对照（大小写不敏感） |
| `local/logminer/incr9.py` | run20 逐实体时间/血量/锁定明细 |
| `local/logminer/incr10.py` | 实体并集 + guid 级双端 |
| `local/logminer/emit_b4_data.py` | 汇总成一份数据 |
| `local/logminer/emit_b4_doc.py` | 生成本 md 与同名 JSON |
| `local/logminer/incr2/raw_b4.json` | 原始提取（189 行 `COMBAT-ACTOR`） |
| `local/logminer/incr2/weak_b4.json` | 弱证据原始行 |
| `local/logminer/incr2/final_b4.json` | 实体并集 |
| `local/logminer/incr2/tickets_b4.json` | 72 票对照原始结果 |

复现：

```bash
cd <repo>
PYTHONIOENCODING=utf-8 python local/logminer/incr5.py
PYTHONIOENCODING=utf-8 python local/logminer/incr6.py
PYTHONIOENCODING=utf-8 python local/logminer/incr7.py
PYTHONIOENCODING=utf-8 python local/logminer/incr8.py
PYTHONIOENCODING=utf-8 python local/logminer/incr9.py
PYTHONIOENCODING=utf-8 python local/logminer/incr10.py
PYTHONIOENCODING=utf-8 python local/logminer/emit_b4_data.py
PYTHONIOENCODING=utf-8 python local/logminer/emit_b4_doc.py
```

### 7.1 只读声明

| 项目 | 值 |
| --- | --- |
| 原 md 快照 SHA256（写本文件前） | `81fd5fa305fb4f20f78286ac2a243af5c15099589396f52df7fdb422a011e8b1` |
| 原 json 快照 SHA256（写本文件前） | `0b435113e0ebd5d2f9d267ee36277d3b527da8e9241eab370766252c5b5ab1ed` |
| 原 md 字节数 | 78786 |
| 原 json 字节数 | 390378 |

- 本文件只读 `build/`、`docs/current/enemy-native-presence-inventory-20261019.md`、`docs/current/enemy-native-presence-inventory-20261019.json`、`local/logminer/` 与两份原盘点文件；只写 `docs/current/enemy-native-presence-inventory-20261019b-run20.md` 与 `docs/current/enemy-native-presence-inventory-20261019b-run20.json`。
- 未修改 `src/`、`tests/`；未运行游戏、未编译、未跑原生测试、未调用 Gitea 接口、未 `git add/commit`。

---

## 8. 快照之后出现的两个目录（未纳入第 0–5 节统计）

分析期间 `build/` 又出现了 2 个新目录。它们**不计入**第 0–5 节的 8 个 run：一个没有 A/B 日志，一个还在写入。这里只记录单次读数，**不与上文相加**。

| 目录 | 状态 | A/B `player.log` + `realplay.log` | 能否提供实体证据 |
| --- | --- | --- | --- |
| `bosscap-run21-20261019-0410` | 已写出 `case-result.json` | **没有** `native/A\|B` 目录（只有 `native/experience-*` 与 `native/inputs`） | **不能**：无 `player.log` / `realplay.log`，本文件记为无记录 |
| `bosscap-run22-20261019-0413` | **进行中**：无 `done.txt`，`realplay.log` 仍在增长 | 有 A/B 两份 | 能，但只是部分读数 |

`bosscap-run22-20261019-0413` 在 **2026-10-19 04:16:16** 的单次读数：

| 项目 | A | B | 说明 |
| --- | --- | --- | --- |
| `COMBAT-ACTOR` 行 | 65 | 81 | 仍在增长 |
| `COMBAT-ROOM` 行 | 16 | 16 | 已到 2 层 `Boss Foyer (south)`，未到 boss 房 |
| `BOSS-ANIM` 行 | **272** | 246 | **首次出现 A 侧 BOSS-ANIM** |
| 其中 id=39 / id=18 | 152 / 120 | 134 / 112 | A 侧**没有**同侧 `key=18` 行可反查（计数 0） |
| `realplay.log` 字节 | 276,213 | 275,502 | 同一秒读数 |

- A 侧点名的 16 个 prefab：`Bullat_Giant`、`BulletMan`、`BulletRifleMan`、`BulletShotgunMan`、`BulletShotgunMan_Blue`、`DynamiteGuy`、`FloatingEye`、`GatlingGull`、`GrenadeGuy`、`GunNut`、`GunNut_Chain`、`LeadWizard`、`RubberBulletMan`、`Sunburst`、`TaserBulletMan`、`WizardYellow`。
- 其中 `Sunburst`、`TaserBulletMan` 在第 1–5 节里**只有弱证据**；run22 里它们出现在 `COMBAT-ACTOR`（`name=Sunburst(Clone)` / `name=TaserBulletMan(Clone)`）。**若 run22 完成并被纳入，#192（Sunburst 双色）会由 C 升 A。本文件不并入，因为该 run 尚未完成。**
- run22 的 `BOSS-ANIM` 行含新字段 `gameIntro=`（第 1–5 节的 8 个 run 没有该字段），说明插件版本不同；**不能把 run22 的行与 run20 的行当成同一格式直接比较**。
- 边界：`id=18` 与 Meduzi 的对应关系**只用 run20 的 key→guid 链证明过**；run22 截至本次读取没有 `key=18` 的 `COMBAT-ACTOR` 行，**不能**据此断言 run22 的 id=18 也是 Meduzi。
- 结论（只讲有无）：run21 **无记录**；run22 **有原生出现记录，但为进行中的部分读数**，不并入任何计数，也不据此改任何票的 Tier。

---

生成脚本：`local/logminer/emit_b4_doc.py`（增量快照 2026-10-19 04:18:00）。本文件不含通过 / 退回结论。
