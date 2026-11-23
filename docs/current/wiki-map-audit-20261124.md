# wiki 联机实现地图 × 源码：全量对照结论（2026-11-24）

本页归档 [联机实现地图](http://192.168.5.4:51873/admin/enter-the-gungeon-zh-wiki/wiki/%E8%81%94%E6%9C%BA%E5%AE%9E%E7%8E%B0%E5%9C%B0%E5%9B%BE) 与 `src/`（562 源）的逐项核对结果，供后续会话接续，不重复扫。跟踪票 #1462。

## 数据源与方法

- wiki 仓 `enter-the-gungeon-zh-wiki.wiki`：
  - `联机实现地图.md`（405 KB，1678 个落地函数、891 个类型，按类型分组）
  - `联机实现地图-主题覆盖.md`（335 KB，1303 主题逐个标注覆盖结论）
- 1303 主题分布：**共享落地 732**、**存在另行改状态的例外 448**、**组合入口/总览 92**、**未知 31**。
- 方法：提取每个主题的落地函数 `Type::Method`，逐个核对该 `Type` 是否出现在 `src/`，再判断是否被族级通用钩子覆盖。

## 结论汇总

| 分类 | 数量 | 判定 |
|---|---|---|
| 共享落地 | 732 | 走通用函数组，不需逐个 hook（架构正确） |
| 组合入口/总览 | 92 | 地点/物品导航页，被下层主题覆盖 |
| 未知 | 31 | 抽查为被动属性协同，走已 hook 的 `RecalculateStatsInternal` |
| 例外 | 448 | **0 条确认缺口**；17 个疑似，其中 1 组已确证 → #1463 |

## 例外类已核实的族级覆盖

| 族 | 钩子位置 | 排除行数 |
|---|---|---|
| `PickupObject` 全族（含 `OnPickedUp`） | `InstallPickupHooks` 遍历程序集类型 patch `Pickup(PlayerController)`（`src/EtgMultiplayerPickups.cs:210-221`）；`PassiveItem.cs:261` / `PlayerItem.cs:575` 的 `OnPickedUp` 就在 `Pickup` 内触发 | 21 |
| 客机敌人纯表现副本 | 除白名单外的 `MonoBehaviour.enabled=false` + `Collider` 全关（`src/EtgMultiplayerMod.cs:3060-3110`） | 800 |
| 投射物族 | `Projectile::Update/OnSpawned/OnDespawned/HandleDestruction…`（`src/EtgMultiplayerProjectiles.cs:267-295`）+ 0x30 快照 | 324 |
| BulletScript | `BulletScriptSource::Initialize/OnDestroy`（`:275-278`） | 296 |
| PassiveItem 属性 | `PlayerStats::RecalculateStatsInternal`（`src/EtgMultiplayerLifecycle.cs:185`） | 147 |
| 协同判定 | `HasActiveBonusSynergy`（各端本地库存自算） | 186 |
| 玩家枪械/开火 | `GunStateFlags` + `remoteGunState`（`src/EtgMultiplayerWeapons.cs:742` 起） | — |

## 已确认为真缺口并修复

| 缺口 | 票 / PR | 说明 |
|---|---|---|
| `AIActor::Transmogrify(AIActor,GameObject)` 客机零表现 | #1459 / #1461 | wiki 记为变形小蛇/箭子弹怪/鸡/子弹鲨的落地函数。新增 0x1F 可靠事件通道：主机捕获后下发实体 id、新 guid、位置、VFX、是否鸡；客机换形、播 poof 与 `wizardred_appear`（鸡加 cluck）、置 `IsTransmogrified`、旧副本静默退役 |
| 弹药不在武器 footer 里 | #1463 | `EtgMultiplayerWeapons.cs:15` 明写 "no ammo"。`MimicGunController.Update`（`decompiled/MimicGunController.cs:52-66`）与 `AmmoRegenSynergyProcessor`（`:32`）的 `GainAmmo`、`ChamberGunProcessor.ChangeForme`（`:102-106`）都不经过我们订阅的事件 |

## 17 个疑似的逐条判定

| 主题 | 控制器 | 判定 | 依据 |
|---|---|---|---|
| 拟态枪 | `MimicGunController` | **确证 → #1463** | `Update` 里 `GainAmmo` 回满，弹药不在线上 |
| 数把回弹枪 | `AmmoRegenSynergyProcessor` | **确证 → #1463** | 同上，`GainAmmo(num)` |
| 枪膛之枪/胜者之膛 | `ChamberGunProcessor::ChangeForme` | **确证 → #1463** | 直接切枪，不走已订阅事件 |
| 电钻/小丑面具/战利品 | `SpawnPlayerProcessorOnAcquisition::HandlePickedUp` | 已覆盖 | `OnPickedUp` 在 `Pickup(PlayerController)` 内触发（`PassiveItem.cs:261`），已被族钩子覆盖 |
| 至高卡利波尔枪 | `KthuliberProjectileController` | 已覆盖（表现差异待实机） | 派生弹丸走 0x30 快照；`ModifyVelocity` 追踪是弹体本地物理 |
| 微交易枪等 | `InteractableDoorController` | 待实机 | 可能已走 `DungeonDoorController` 族钩子 |
| 方向键/垃圾加农炮 | `SpawnItemOnGunDepletion::Update` | 待实机 | 反编译中无 `GainAmmo`/生成调用的可直接证据 |
| M1/铁血战炮 | `StealthOnReloadPressed` | 已覆盖（表现待实机） | 隐身是目标端本机状态，与 `FireOnReloadSynergyProcessor::HandleReloaded` 并列 |

「已覆盖」指玩法状态由既有通道保证；像素级/相位差异仍需实机，按项目规则不凭静态猜测加通道。

## 边界

全部为静态/离线对照。**实机未验**，未部署、未发行。旧失败与清理 BLOCKED 保留。
