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
    - 批次 3（1 项带尸体主动 `-TargetMode corpse`，run `20261215_194932_470`）：`0 GREEN / 1 YELLOW / 0 RED`（`#403 Melted Rock`，尸体落地动画需延长等待）
  - **累计已验证 GREEN（24 项）**：首轮 7 项（`#447`、`#201`、`#644`、`#65`、`#237`、`#411`、`#662`）+ 本轮新增 17 项（`#242 Napalm Strike`、`#252 Air Strike`、`#443 Big Boy`、`#66 Proximity Mine`、`#71 Decoy`、`#108 Bomb`、`#109 Ice Bomb`、`#206 Charm Horn`、`#234 iBomb Companion App`、`#308 Cluster Mine`、`#366 Molotov`、`#438 Explosive Decoy`、`#460 Chaff Grenade`、`#499 Elder Blank`、`#448 Boomerang`、`#320 Ticket`、`#439 Bracket Key`）。
  - **剩余待复核项**：6 项需进一步查清同步通道/二段引爆（`#136 C4`、`#155 Singularity`、`#205 Poison Vial`、`#432 Jar of Bees`、`#820 Shadow Clone`、`#403 Melted Rock`）、3 项特殊条件 `can_use_false`（`#643 Daruma`、`#663 Resourceful Sack`、`#558 Bottle`），其余为纯本地数值/自回血/隐身/飞行 Buff 类。

### 5. 常规敌人（`enemies`：目录 189 / 151 项可执行 / 38 项排除）
- **状态**：已完成全量 151 项 5 分片实测（Host `AIActor.Spawn` → `enemyStates` 绑定 → Client 副本可见性抽样 → `EraseFromExistence(true)` 清理与零残留校验）。
- **排除项（38 项）**：宝箱怪（Mimic）、房控/机关炮塔（Turret/Pit/Phaser/GripMaster）及需特殊房间的敌人。
- **实测结果（5 分片，每片 30–31 项，耗时 133.7s–135.1s）**：
  - 分片 0/5：`28 GREEN / 3 YELLOW / 0 RED`
  - 分片 1/5：`30 GREEN / 0 YELLOW / 0 RED`
  - 分片 2/5：`30 GREEN / 0 YELLOW / 0 RED`
  - 分片 3/5：`30 GREEN / 0 YELLOW / 0 RED`
  - 分片 4/5：`30 GREEN / 0 YELLOW / 0 RED`
  - **合计 151 项**：**148 GREEN / 3 YELLOW / 0 RED（98.0% GREEN，0 RED）**
  - **3 YELLOW**：`FleshCubeGuy`、`GrenadeGuy`（生成后极快自爆/消亡，样本数为 0 但清理干净）、`BulletML_Mule_For_Dave`（开发测试占位体，无可见 Sprite）。

### 6. 通用 Boss 试点（`BossesPilot`：6/6 项）
- **状态**：已完成 6 个固定 GUID 通用 Boss 的 1 层安全地板双开实测（`20261215_190526_175_enemy_sweep_BossesPilot_s0of1`，103.57s）。
- **覆盖对象**：`Beholster`、`GatlingGull`、`BulletKing`、`Blobulord`、`Meduzi`、`GiantPowderskull`。
- **实测结果**：**6 GREEN / 0 YELLOW / 0 RED**（全部完成 Host `enemyStates` 绑定、Client 副本可见抽样与房间零残留清理）。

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
| [#2409](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2409) | `open` | `[P1]` 主动道具 41 项 `client_local_only` 同步盘点与 5 项目标型道具带靶敌夹具 | 区分纯本地 Buff 与待接入世界效果；补带靶敌夹具 |
| [#2410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2410) | `open` | `[P2]` 剩余 32 项特殊/多阶段 Boss 与 38 项特殊排除敌人专属夹具 | DraGun / Wallmonger / Rat / Lich 与 Mimic / 炮塔类专属夹具 |
| [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | `open` | `[P3]` 其他目录实体（拾取物/NPC/机关）覆盖与遗留协同边界项收口 | `other_pickups`/`other_actors`/`npcs_and_encounters` 与协同 3R/7Y 收口 |

---

## 三、未完成情况与后续优先级

| 优先级 | 关联 Issue | 类别 / 项目 | 规模 | 当前状态 | 建议推进方式 |
|---|---|---|---:|---|---|
| P1 | [#2409](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2409) | **主动道具 `client_local_only` 深化** | 41 项 YELLOW + 5 项 `can_use_false` | 已完成基线盘点 | 区分纯本地数值 Buff 与应跨端同步的世界效果/投掷物/召唤物；为目标依赖项建带靶敌夹具 |
| P2 | [#2410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2410) | **剩余特殊 Boss 与排除敌人** | 32 项 Boss + 38 项敌人 | 通用 6 Boss + 151 常规敌人已完成 | 为多阶段/脚本化 Boss（DraGun / Wallmonger / Rat / Lich）与 Mimic/炮塔建专属房间夹具 |
| P3 | [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | **其他目录项与遗留协同边界项** | 110 项其他实体 + 协同 3 RED / 7 YELLOW | 已有目录与复现记录 | 按联机风险优先覆盖可交互拾取物/NPC/机关，并逐项收口协同边界项 |

> 全量脚本用途与命令行用法请参见 [SCRIPTS_REFERENCE.md](./SCRIPTS_REFERENCE.md)。
