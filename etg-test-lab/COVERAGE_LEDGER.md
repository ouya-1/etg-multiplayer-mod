# EtgMultiplayerMod 自动化测试覆盖进度台账

> 基准目录：`etg-test-lab/catalog/catalog.json`（SHA-256 `0e28c35beeb1fc3f9494f2635b35424e5d50a039b8bbb529013c39411ae1f52e`）
> 所有已记录结果均来自无头双开 Host+Client 实测，且满足 `hostExit=0`、`clientExit=0`、`RESIDUAL_ETG=0`。

---

## 一、已完成情况

### 1. 枪械（`guns`：目录 379）
- **状态**：已完成全量基线扫描、Client 弹道/激光同步观测与复测修复。
- **关键提交**：`775a0e8b`、`5ef427d5`、`d33f33ed`（含 `-Pilot10` 回归 `10/10 GREEN`）。
- **结论**：379 把枪械基线与 Client 同步链路验证完成，核心问题已收敛。

### 2. 枪械协同（`synergies`：目录 440 / `synergyProcessors`：386）
- **状态**：已完成运行时协同目录导出、同 ID 协同 `0x77` 强制中继修复与三大核心套件实测。
- **关键提交**：`3620d606`、`4274c5c3`、`81220a07`（`NeedsSynergyRelay` + `-2 - id` 强制中继编码）、`d33f33ed`。
- **实测结果**：
  - `Golden12`（12 项）：**12 GREEN / 0 YELLOW / 0 RED**
  - `CoreMechanisms`（46 项：DualWield / GunForme / Hovering / Reload / Beam）：**39 GREEN / 6 YELLOW / 1 RED**
  - `TransformGun`（73 项，3 分片）：**70 GREEN / 1 YELLOW / 2 RED**

### 3. 同伴与环绕物（`PassivesCompanions`：22 项可执行 / 2 项隔离）
- **状态**：已完成全量扫描，并完成 `PlayerOrbitalFollower` 同步缺口修复与全绿复测。
- **隔离项**：`#451 Pig`（防死消耗型）、`#664 Baby Good Mimic`（需模仿目标夹具）。
- **修复内容**（`src/EtgMultiplayerCompanions.cs`）：
  - 在 `RefreshLocalCompanions()` 增加 `player.trailOrbitals`（`PlayerOrbitalFollower`）采集与 `m_extantOrbital` 精确归属。
  - 在 `CompanionItemPrefab()` 增加 `OrbitalFollowerPrefab` / `UpgradeOrbitalFollowerPrefab` 解析。
  - 在 `ReadLocalCompanionState()` 增加 `PlayerOrbitalFollower` 位置/贴图/动画读取。
  - 在 `EnsureCompanionReplicaHooks()` 增加 `PlayerOrbitalFollower.OnDestroy` 无主副本保护前缀，防止销毁时 `m_owner` 空引用。
- **实测结果**：
  - 修复前：`20 GREEN / 0 YELLOW / 2 RED`（`#232 Space Friend`、`#249 Owl` 未在 Client 生成代理）。
  - 修复后复测：**22 GREEN / 0 YELLOW / 0 RED**（153.24s，全部 `spawn=1, destroy=1`）。

### 4. 主动道具（`active_items`：目录 71 / 54 项可执行 / 17 项隔离）
- **状态**：已完成 Client→Host 反向触发模式（`-ActorRole Client`）与全量 54 项 3 分片实测。
- **隔离项（17 项）**：楼层传送/换房/开箱/剧情/不可逆改背包类（`306, 449, 573, 625, 356, 239, 276, 485, 291, 637, 77, 525, 412, 351, 409, 272, 203`）。
- **实测结果（3 分片，每片 18 项，耗时 133.7s–135.4s）**：
  - 分片 0/3：`1 GREEN / 16 YELLOW / 1 RED`
  - 分片 1/3：`2 GREEN / 16 YELLOW / 0 RED`
  - 分片 2/3：`4 GREEN / 14 YELLOW / 0 RED`
  - **首轮基线（54 项）**：`7 GREEN / 46 YELLOW / 1 RED`。
  - **升级探针与夹具后复测（#2409，接入二段按键、`SendEnvironmentAck`、`SendBlankAck` 与 `-TargetMode enemy` 靶敌夹具）**：
    - 批次 1（20 项世界/投掷/瞄准/空响弹主动，run `20261215_194436_262`）：**14 GREEN / 6 YELLOW / 0 RED**（164.48s）
    - 批次 2（4 项带靶敌主动 `-TargetMode enemy`，run `20261215_194722_463`）：**4 GREEN / 0 YELLOW / 0 RED**（128.03s，`#448 Boomerang`、`#320 Ticket`、`#206 Charm Horn`、`#439 Bracket Key`）
    - 批次 3（5 项终检 + 黑洞隔离复跑，runs `20261215_195552_588`、`20261215_195958_276`）：新增 **3 GREEN**（`#136 C4` 二段引爆 `envAck=1`、`#155 Singularity` `bhUplink=40`、`#205 Poison Vial` `envAck=1`），并在 `DriverPlugin.cs` 增加每项后 `BlackHoleDoer` 清理防止跨项串扰。
  - **最终累计已验证 GREEN（27 项，#2409 已收口关闭）**：首轮 7 项（`#447`、`#201`、`#644`、`#65`、`#237`、`#411`、`#662`）+ 复测新增 20 项（`#242`、`#252`、`#443`、`#66`、`#71`、`#108`、`#109`、`#136`、`#155`、`#205`、`#206`、`#234`、`#308`、`#366`、`#438`、`#460`、`#499`、`#448`、`#320`、`#439`）。
  - **最终盘点结论**：
    - **真实剩余同步缺口（仅 2 项）**：`#432 Jar of Bees`（客机瓶碎生成本地蜜蜂未上行）与 `#820 Shadow Clone`（`IsKageBunshinItem` 在 `EtgMultiplayerActiveEffects.cs:1808` 显式排除，影分身仅在本地存在）。
    - **已有钩子但需特殊实战条件（4 项）**：`#403 Melted Rock`（已接入 `ActiveProfileCorpseBlast`，待常规击杀落尸夹具）、`#643 Daruma`（闪避近弹）、`#663 Resourceful Sack`（吞弹充能）、`#558 Bottle`（房内拾取物）。
    - **纯本地/其他状态包承载（20 项）**：自回血/护甲/数值 Buff/隐身/飞行等，以及 `#224 Blank`（进入 `player.Blanks`）。

### 5. 全量敌人（`enemies`：目录 189 = 151 项常规 + 38 项原排除）
- **状态**：已完成常规 151 项（5 分片）与原排除 38 项（2 批：非宝箱怪 28 项 + 宝箱怪/炮塔 10 项）全量双开实测。
- **常规 151 项（5 分片，每片 30–31 项，耗时 133.7s–135.1s）**：**148 GREEN / 3 YELLOW / 0 RED**
  - **3 YELLOW**：`FleshCubeGuy`、`GrenadeGuy`（生成后极快自爆/消亡，样本数为 0 但清理干净）、`BulletML_Mule_For_Dave`（开发测试占位体，无可见 Sprite）。
- **原排除 38 项（#2410 实测，2 批）**：
  - 非宝箱怪排除敌人 28 项（`20261215_200929_367_enemy_sweep_NormalEnemies_s0of1`，144.52s）：**27 GREEN / 1 YELLOW / 0 RED**（1 YELLOW 为 `BossFinalRobot_Critter01`）。
  - 宝箱怪与炮塔 10 项（`20261215_201155_926_enemy_sweep_NormalEnemies_s0of1`，127.55s）：**10 GREEN / 0 YELLOW / 0 RED**（6 类箱怪 + `PedestalMimic` + `WallMimic` + 2 类 `Tutorial_Gun_Turret` 全绿）。
- **全量敌人合计（189 项）**：**185 GREEN / 4 YELLOW / 0 RED（97.9% GREEN，0 RED）**。

### 6. Boss 扫测（`bosses`：目录 38，已验证 18 项 GREEN）
- **通用 Boss 试点（6/6 GREEN）**：`20261215_190526_175_enemy_sweep_BossesPilot_s0of1`（103.57s），覆盖 `Beholster`、`GatlingGull`、`BulletKing`、`Blobulord`、`Meduzi`、`GiantPowderskull`。
- **标准竞技场 Boss 扩展批次（14 项，`20261215_200739_217_enemy_sweep_BossesPilot_s0of1`，108.41s）**：**11 GREEN / 1 YELLOW / 2 RED**
  - **+11 GREEN**：`Bashellisk`、`BulletBishop`、`BulletBrosSmiley`、`HighPriest`、`ManfredsRival`、`MineFlayer`、`OldBulletKing`、`Psychoman`、`TankTreader`、`TutorialKnightBeastMode`、`Shopkeep_Boss`。
  - **1 YELLOW**：`BulletBrosShades`（5 次有效采样，未移动/未换帧）。
  - **2 RED（夹具因素）**：`BossDoorMimic`（Client `wireId=65` 5 次采样且已移除，但 Host 销毁时触发 `BossDoorMimicDeathController.OnBossDeath` 空引用，导致 `hRemoved=False, childrenLeft=1` 并中断后续 `Lich`）。
- **`Lich` 独立复测（`20261215_205510_512_enemy_sweep_Pilot_s0of1`，104.97s）**：**1 GREEN / 0 YELLOW / 0 RED**（`wireId=53, bindMs=429, samples=5, sprite=True`）。
- **剩余 17 项**：`BunkerBoss`（需 7×9 净空单独试跑）、`BossDoorMimic`（非死亡退场复测）、`Megalich`/`Infinilich`、`DraGun`/`AdvancedDraGun`、`DemonWall`、`Helicopter`、`ResourcefulRat_Boss`/`MetalGearRat`、7 个 `BossFinal*` 过去关 Boss。

### 7. 全量被动道具（`PassivesAll`：194 项可执行 / 25 项隔离）
- **状态**：已完成全量 194 项可还原被动道具双开扫测（6 分片 + 补跑 Pilot 初始被动隔离后的 36 项）。
- **隔离项补充（共 25 项）**：
  - 剧情/防死/不可逆变更类（15 项）：`Clone`、`GunSoul`、`Pig`、`RatNotes`、`RatKey`、`MasterRounds`、`BabyGoodMimic` 等。
  - 自毁型地图/蓝图与 Sprun（8 项）：`137, 296, 418, 429, 497, 501, 575, 578`。
  - Pilot 初始自带被动（2 项）：`#187 Disarming Personality`、`#473 Hidden Compartment`（Host 默认角色自带，重复发放无法还原初始列表；发弹同步本身已实测正常）。
- **实测结果**：
  - 分片 0/6（`20261215_190721_513`）：`33 GREEN / 0 YELLOW / 0 RED`（186.61s）
  - 分片 1/6（`20261215_191029_748`，#187 前）：`5 GREEN`
  - 分片 2/6（`20261215_191223_945`，#473 前）：`23 GREEN`
  - 分片 3/6（`20261215_191505_910`）：`33 GREEN / 0 YELLOW / 0 RED`（186.53s）
  - 分片 4/6（`20261215_191814_007`）：`32 GREEN / 0 YELLOW / 0 RED`（181.97s）
  - 分片 5/6（`20261215_192117_440`）：`32 GREEN / 0 YELLOW / 0 RED`（182.73s）
  - 剩余 36 项补跑（`20261215_192514_524`）：`36 GREEN / 0 YELLOW / 0 RED`（195.13s）
  - **合计 194 项**：**194 GREEN / 0 YELLOW / 0 RED（100% GREEN）**

---

## 二、Gitea Issues 进度索引

| Issue | 状态 | 标题 | 范围 / 结论 |
|---|---|---|---|
| [#2406](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2406) | `closed` | 枪械全量（379）与枪械协同双开扫测及 0x77 中继修复 | 枪械 379 + `Golden12` 12/12 + `CoreMechanisms` 39G/6Y/1R + `TransformGun` 70G/1Y/2R |
| [#2407](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2407) | `closed` | 同伴与环绕物（22/22）全量扫测及 `PlayerOrbitalFollower` 同步修复 | 修复 `#232 Space Friend` / `#249 Owl`，复测 22/22 GREEN |
| [#2408](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2408) | `closed` | 主动道具（54）、常规敌人（151）与通用 Boss 试点（6/6）双开扫测 | 主动 7G/46Y/1R；常规敌人 148G/3Y/0R；通用 Boss 试点 6/6 GREEN |
| [#2412](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2412) | `closed` | 全量被动道具（`PassivesAll` 194/194 全绿）双开扫测与 Pilot 初始被动隔离 | 194/194 GREEN（0 YELLOW / 0 RED），补齐自毁地图与 Pilot 初始被动隔离 |
| [#2409](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2409) | `closed` | `[P1]` 主动道具 41 项 `client_local_only` 同步盘点与 5 项目标型道具带靶敌夹具 | 已收口：累计 **27 GREEN**，真实剩余缺口仅 `#432 Jar of Bees` / `#820 Shadow Clone` |
| [#2410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2410) | `open` | `[P2]` 剩余 32 项特殊/多阶段 Boss 与 38 项特殊排除敌人专属夹具 | 38 项排除敌人已收口（37G/1Y/0R）；Boss 18/38 GREEN（含 `Lich`）；余 17 项特殊/原房 Boss |
| [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | `open` | `[P3]` 其他目录实体（拾取物/NPC/机关）覆盖与遗留协同边界项收口 | 首轮 `pickup_sweep` 5 项 14/14 GREEN；协同 3R/7Y 已审计定性；待测神龛/`SellPit` |
| [#2416](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2416) | `open` | `[主动道具同步]` 客机使用 `#432 Jar of Bees` 砸碎后未在房主端生成同步蜜蜂 | 已修复并通过双端实机复测（客机 `hostShotsReceived: 0→52` GREEN、房主 `shot77=16` GREEN，`#205/#366` 无回归），待提交收口 |

---

## 三、未完成情况与后续优先级

| 优先级 | 关联 Issue | 类别 / 项目 | 规模 | 当前状态 | 建议推进方式 |
|---|---|---|---:|---|---|
| P2 | [#2410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2410) | **剩余特殊 Boss 与排除敌人** | 余 18 项特殊 Boss（38 项排除敌人已 37G/1Y/0R） | 185/189 敌人 GREEN（0 RED），17/38 Boss GREEN | 先补测 `BunkerBoss`、`BossDoorMimic` 非死亡退场与 `Lich`，再按需覆盖原房/过去关 Boss |
| P3 | [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | **其他目录项与遗留协同边界项** | 110 项其他实体 + 协同 3 RED / 7 YELLOW | 已有目录与复现记录 | 按联机风险优先覆盖可交互拾取物/NPC/机关，并逐项收口协同边界项 |

> 全量脚本用途与命令行用法请参见 [SCRIPTS_REFERENCE.md](./SCRIPTS_REFERENCE.md)。
