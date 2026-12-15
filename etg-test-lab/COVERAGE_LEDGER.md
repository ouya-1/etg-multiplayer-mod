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
  - **协同 6 项专项复测（`20261215_231119_992_synergy_sweep` + `analyze_synergy_sweep.py` 修复后）**：**4 GREEN / 2 YELLOW / 0 RED**（`#347 #MASTER_CHIEF`、`#326 #BUSTERGUN`、`#229 #DESTINY`、`#228 #INSECTKINGDOM` 转 GREEN；`#182 #CRASHBUSTER` 与 `#369 #CEREBRAL_BROS` Host 侧 `playingId` 两轮干净耗尽、Client 侧为影子静音路径 `client:U6:no_post` 保留 YELLOW）。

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
  - **最终盘点结论与修复闭环**：
    - **`#432 Jar of Bees`（#2416，已修复关单 `e0219ad0`）**：Client/Host 双端复测 GREEN（`hostShotsReceived: 0→52`、`shot77=16`，`#205/#366` 无回归）。
    - **`#820 Shadow Clone`（#2417，已修复关单 `b96a283c`）**：新增 kind 5 视觉代理与 `CloneShotSource820` 派生弹幕同步，Client/Host 双端复测 GREEN（`paired_lifecycle=1`）。
    - **已验证 GREEN 累计 29 项**（含 `#432` 与 `#820`），主线同步缺口已清零。
    - **已有钩子但需特殊实战条件（4 项）**：`#403 Melted Rock`（已接入 `ActiveProfileCorpseBlast`，待常规击杀落尸夹具）、`#643 Daruma`（闪避近弹）、`#663 Resourceful Sack`（吞弹充能）、`#558 Bottle`（房内拾取物）。
    - **纯本地/其他状态包承载（20 项）**：自回血/护甲/数值 Buff/隐身/飞行等，以及 `#224 Blank`（进入 `player.Blanks`）。

### 5. 全量敌人（`enemies`：目录 189 = 151 项常规 + 38 项原排除）
- **状态**：已完成常规 151 项（5 分片）与原排除 38 项（2 批：非宝箱怪 28 项 + 宝箱怪/炮塔 10 项）全量双开实测。
- **常规 151 项（5 分片，每片 30–31 项，耗时 133.7s–135.1s）**：**148 GREEN / 3 YELLOW / 0 RED**
  - **3 YELLOW**：`FleshCubeGuy`、`GrenadeGuy`（生成后极快自爆/消亡，样本数为 0 但清理干净）、`BulletML_Mule_For_Dave`（开发测试占位体，无可见 Sprite）。
- **原排除 38 项（#2410 实测，2 批）**：
  - 非宝箱怪排除敌人 28 项（`20261215_200929_367_enemy_sweep_NormalEnemies_s0of1`，144.52s）：**27 GREEN / 1 YELLOW / 0 RED**；后续 `BossFinalRobot_Critter01` 单跑复测（`20261215_233547_143_enemy_sweep_Pilot_s0of1`，90.44s）**GREEN**。
  - 宝箱怪与炮塔 10 项（`20261215_201155_926_enemy_sweep_NormalEnemies_s0of1`，127.55s）：**10 GREEN / 0 YELLOW / 0 RED**（6 类箱怪 + `PedestalMimic` + `WallMimic` + 2 类 `Tutorial_Gun_Turret` 全绿）。
- **全量敌人合计（189 项）**：**186 GREEN / 3 YELLOW / 0 RED（98.4% GREEN，0 RED）**。

### 6. Boss 扫测（`bosses`：目录 38，累计 27 GREEN / 0 当前 RED / 11 未覆盖）
- **通用 Boss 试点（6/6 GREEN）**：`20261215_190526_175_enemy_sweep_BossesPilot_s0of1`（103.57s），覆盖 `Beholster`、`GatlingGull`、`BulletKing`、`Blobulord`、`Meduzi`、`GiantPowderskull`。
- **标准竞技场 Boss 扩展批次（14 项，`20261215_200739_217_enemy_sweep_BossesPilot_s0of1`，108.41s）**：**11 GREEN / 1 YELLOW / 2 RED**
  - **+11 GREEN**：`Bashellisk`、`BulletBishop`、`BulletBrosSmiley`、`HighPriest`、`ManfredsRival`、`MineFlayer`、`OldBulletKing`、`Psychoman`、`TankTreader`、`TutorialKnightBeastMode`、`Shopkeep_Boss`。
  - **该批次 1 YELLOW**：`BulletBrosShades`；后续单跑复算见下表。
- **专项单跑补绿（+3 GREEN）**：
  - `Lich`（`20261215_205510_512_enemy_sweep_Pilot_s0of1`，104.97s）：**GREEN**（`wireId=53, bindMs=429, samples=5, sprite=True`）。
  - `BunkerBoss`（`20261215_230718_912_enemy_sweep_Pilot_s0of1`，103.06s）：**GREEN**（`wireId=53, samples=6, child=True`）。
  - `BossDoorMimic`（`20261215_233403_487_enemy_sweep_Pilot_s0of1`，102.2s，接入非死亡退场与 `EtgmDeathFx_` 自然销毁等待）：**GREEN**。
- **12 月 16 日补测与归档复算（+7 GREEN）**：

  | 目录实体 | 归档（`runs/`） | 用时 | 判定及证据范围 |
  |---|---|---:|---|
  | `BulletBrosShades` | `20261216_001205_130_enemy_sweep_Pilot_s0of1` | 98.42s | 原归档 YELLOW；只对本 GUID 精确识别 `VFX_BulletBros_ShadesShades(Clone)` 为装饰后，按事件在内存复算 GREEN；未改原报告 |
  | `BossFinalConvict` | `20261216_005238_351_enemy_sweep_Pilot_s0of1` | 88.96s | GREEN |
  | `BossFinalBullet_Agunim` | `20261216_005408_596_enemy_sweep_Pilot_s0of1` | 87.18s | GREEN；`EtgMultiplayerPastScene.cs` 修正非 `fs_bullet` 场景误保留身体，仅证普通退场，不代替 Bullet Past 过场验收 |
  | `BossFinalBullet_Gunon` | `20261216_005537_027_enemy_sweep_Pilot_s0of1` | 90.03s | GREEN |
  | `ResourcefulRat_Boss` | `20261216_005708_388_enemy_sweep_Pilot_s0of1` | 89.87s | GREEN |
  | `BossFinalGuide` | `20261216_005839_523_enemy_sweep_Pilot_s0of1` | 87.86s | GREEN |
  | `BossFinalRobot` | `20261216_010008_641_enemy_sweep_Pilot_s0of1` | 88.45s | GREEN；不是敌人目录的 `BossFinalRobot_Critter01` |

- **累计 27/38 GREEN，当前 0 RED**：按目录 GUID 去重，历史首轮 RED 不计入已被复测覆盖的当前状态。早期 GREEN 采用各自归档判据，后续普通竞技场结果不等于原生专用房或 Past 剧情验收。
- **剩余 11 项（互斥）**：
  - **2 项大型 Boss 夹具阻断（YELLOW，均未生成）**：`MetalGearRat`（`20261216_010138_326_enemy_sweep_Pilot_s0of1`，主机 seq232：`FOOTPRINT_UNVERIFIED`、`footprintSource=groundNotManual`）；`Helicopter`（`20261216_010307_408_enemy_sweep_Pilot_s0of1`，主机 seq233：占地 `10×12`，Entrance `20×20`，99/99 个候选矩形先被主机距离约束拒绝，`rejectHost=99` / `validRectangles=0`，未证明房间地面不可用）。
  - **7 项待专用原生房/Past 夹具**：`Megalich`、`Infinilich`、`DraGun`、`AdvancedDraGun`、`DemonWall`、`BossFinalMarine`、`BossFinalRogue`。
  - **2 项目录模板，未计 GREEN**：`_BossTemplate`、`BossStatuesDummy`。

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

### 8. 地面拾取物、神龛、SellPit 与普通锁箱（#2411）
- **`pickup_sweep` 累计 8 种 GREEN**：原 5 种 `#67` 钥匙、`#68` 铜币、`#73` 半心、`#120` 护甲、`#78` 弹药（`20261215_205656_885_pickup_sweep`，138.04s，含满容量对照 **14/14 阶段 GREEN**）；新增 `#70 Coin_Silver`、`#74 Coin_Gold`、`#85 FullHeart`（`20261216_001006_116_pickup_sweep`，117.38s，**6/6 阶段 GREEN**）。
- **`shrine_sell_sweep` GREEN**（`20261215_232918_008_shrine_sell_sweep`，108.52s）：Cleanse（4 壳拒付、5 壳清诅咒、终端 ACK 重放去重）与 SellPit（修复正向 DropAck 未销毁非活动 `DebrisObject` 父壳；`netId=1, operation=1, itemId=51, expected=16`）两例均 GREEN。
- **`chest_key_sweep` GREEN**（`20261216_012717_392_chest_key_sweep`，88.92s；前次 `20261216_005022_886_chest_key_sweep` 同绿）：普通 C 箱，客机同帧两次原生 `Chest.Interact` 合并去重；主机一次开箱、一次扣公共钥匙，余额 `1→0`、版本 `0→1`；且通过严格主机 `DetermineContents >= 1` 正对照与客机 `== 0` 校验。
- **`shrine_pair_sweep` 整套 GREEN**（`20261216_012545_133_shrine_pair_sweep`，90.78s，`yv_case: GREEN` + `glass_case: GREEN`，exit=0）：在接入 `shrine_ledger`（`slot/binding/txn` + 0x97 授权早于生效 + Glass 重试 `Spent`）、`0x9F endsAccepted` 逐键验收与原版 `PlayerOrbital.Initialize`（`^new orbital tier: \d+ and index: \d+$`）精确白名单后实机整套 GREEN。

### 9. 目录互斥分类（#2411）
下列为 [Wave S9 Task3 设计盘点](./runs/dot_wave_s9_task3_2411_design.md)，类别计数不是通过数；新实测状态见上节。

- **`npcs_and_encounters` 62**：历史 GREEN 2（Cleanse、SellPit）；其余神龛组 13（含 YV、Glass，不另加计）；Forge Hammer / Super Reaper 2；个人吃枪机 2；Tutorial Knight 教学 10；大厅/模式 10；Shortcut Sherpa 8；Jailed 6；Pilot/Soldier 结局房 2；特殊遭遇 7（ManfredRival_001、两种 ResourcefulRat、Blacksmith_Forge、Sorceress_Gang、LedgeGoblin_Dungeon、Truth_Knower）。普通 Chest / ShopItemController 不占这 62，分流也不等于纯单机。
- **`other_actors` 30**：28 个 Companions + 2 个 Fakery。专项报告 22 GREEN 中只有 10 个是本目录 actor（Dog、SuperSpaceTurtle、R22、Cop、Blanky、Dog_Past #492、Cucco、SackKnight、Turkey、BabyShelleton），另 12 个是环绕物，不计入这 30。余为其他套件双端旁证 4（Phoenix、SimpleTurtle、Payday_Shoot、GatlingGull_Summon，非同伴专项 GREEN）；隔离 2（Pig、BabyGoodMimic）；待证 12（Payday_Block、Payday_Stun、Cop_Robo、Pigunon、SuperSpaceTurtle_Xtreme_Synergy、PortableTurret、Puppy、Blankford、BulletMan_Friendly、HungryHungryCaterpillar、Raccoon、Puppy_Wolf）；Fakery 2（BulletManEyepatch、BandanaFakery，未证纯单机或已覆盖）。

---

## 二、Gitea Issues 进度索引

| Issue | 状态 | 标题 | 范围 / 结论 |
|---|---|---|---|
| [#2406](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2406) | `closed` | 枪械全量（379）与枪械协同双开扫测及 0x77 中继修复 | 枪械 379 + `Golden12` 12/12 + `CoreMechanisms` 39G/6Y/1R + `TransformGun` 70G/1Y/2R |
| [#2407](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2407) | `closed` | 同伴与环绕物（22/22）全量扫测及 `PlayerOrbitalFollower` 同步修复 | 修复 `#232 Space Friend` / `#249 Owl`，复测 22/22 GREEN |
| [#2408](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2408) | `closed` | 主动道具（54）、常规敌人（151）与通用 Boss 试点（6/6）双开扫测 | 主动 7G/46Y/1R；常规敌人 148G/3Y/0R；通用 Boss 试点 6/6 GREEN |
| [#2412](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2412) | `closed` | 全量被动道具（`PassivesAll` 194/194 全绿）双开扫测与 Pilot 初始被动隔离 | 194/194 GREEN（0 YELLOW / 0 RED），补齐自毁地图与 Pilot 初始被动隔离 |
| [#2409](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2409) | `closed` | `[P1]` 主动道具 41 项 `client_local_only` 同步盘点与 5 项目标型道具带靶敌夹具 | 已收口：累计 **27 GREEN**，真实剩余缺口仅 `#432 Jar of Bees` / `#820 Shadow Clone` |
| [#2410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2410) | `open` | `[P2]` 剩余 32 项特殊/多阶段 Boss 与 38 项特殊排除敌人专属夹具 | 38 项原排除敌人已全绿（总敌人 186/189 GREEN，0 RED）；Boss 27/38 GREEN、当前 0 RED；余 2 大型夹具、7 原生房/Past、2 模板 |
| [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | `open` | `[P3]` 其他目录实体（拾取物/NPC/机关）覆盖与遗留协同边界项收口 | 拾取物 8 种 GREEN（14/14 + 6/6 阶段）；`shrine_sell_sweep`、`shrine_pair_sweep`、`chest_key_sweep` 三套实机全 GREEN；协同 6 项 4G/2Y/0R |
| [#2416](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2416) | `closed` | `[主动道具同步]` 客机使用 `#432 Jar of Bees` 砸碎后未在房主端生成同步蜜蜂 | 已修复关单（`e0219ad0`），客机/房主双端实机复测 GREEN |
| [#2417](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2417) | `closed` | `[主动道具同步]` `#820 Shadow Clone`（影分身）在对端不可见与复制弹幕同步补齐 | 已修复关单（`b96a283c`），客机/房主双端实机复测 GREEN |

---

## 三、未完成情况与后续优先级

| 优先级 | 关联 Issue | 类别 / 项目 | 规模 | 当前状态 | 建议推进方式 |
|---|---|---|---:|---|---|
| P2 | [#2410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2410) | **剩余特殊 Boss** | 余 11 项（2 大型、7 原生房/Past、2 模板） | 186/189 敌人 GREEN（0 RED），27/38 Boss GREEN（当前 0 RED） | 先证 `MetalGearRat` 原生占地与 `Helicopter` 安全房，再接原生房/Past 夹具；模板单列 |
| P3 | [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | **其他可交互实体与协同音轨决策** | 其余 NPC/机关 + 协同 2 YELLOW（`#182`/`#369`） | 8 种拾取物、Cleanse/SellPit、普通锁箱 GREEN；神龛组合两例 GREEN、聚合 YELLOW；协同 4G/2Y/0R | 确认神龛良性日志精确白名单复算；扩展商店/其他箱型/NPC，并确认远端钻头弹音效策略 |

> 全量脚本用途与命令行用法请参见 [SCRIPTS_REFERENCE.md](./SCRIPTS_REFERENCE.md)。
