# 挺进地牢多人联机 Mod v0.388.7 说明（大白话版）

**发布时间**：2026-12-03
**版本兼容**：产品版本 `0.388.7` · 兼容代 `388` · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5` / `v0.388.6` 相同）
**包含合并**：**PR #2113**（Batch A `#2111`）、**PR #2114**（Batch B `#2112`）、**PR #2117**（Batch C `#2115`）、**PR #2118**（Batch D `#2116`），Tag `v0.388.7`（`184e81667b40cf02df3d6151de0424debbb3d143`）。

---

## 用大白话讲：这一版帮大家解决了什么？

`v0.388.6` 打通了 Publicized 程序集与首批 6 个文件去反射后，我们接着拉了一轮 3,120 帧双开战斗实测抓性能剖面，结果抓出了四个“明明场上没 Boss / 没打多少怪，却一直在白烧帧时间、或者某个动作突然卡十几毫秒”的大头问题，于是在 `v0.388.7` 分四个批次一口气修掉了：

1. **Batch A（#2111 / PR #2113）—— 无 Boss 普通房不再空转扫全图**：
   - 以前哪怕第一层普通小怪房根本没有 Boss，巫妖（`LichIntroDoer`）、枪龙（`DraGun*`）、履带战车、雕像 Boss 柱等模块还是**每帧对全层每个小怪做 `GetComponent` 遍历**，加上每帧重复查 10 多次房间列表、敌人循环里每个怪都要重新扫一遍 `Camera.main` 和 `EnemyDatabase.GetOrLoadByGuid`，导致“Boss 表现 + 预警”在无 Boss 房间里白吃掉了 `combat` 阶段 **85.8%** 的耗时。
   - 现在改为按已登记 Boss/预警候选集早退、修复雕像拖尾节流 bug、帧级缓存 `CanCreateEnemyDummies()` 和 `LocalGameplayViewport`、音频所有者 O(1) 直查 + 发射器池化、客机 `Guid -> EnemySwitchState` 缓存、敌怪形态 `AdapterNone` 负缓存、无弹壳巫师直接跳过、兜底尸体认领移入 10Hz 门控。
2. **Batch B（#2112 / PR #2114）—— 消掉客机收包时 6–15ms 的突然卡顿**：
   - 以前客机每次收到 `0x11`（移除敌人，高达 14.8ms）或 `0x1A`（敌人死亡，10.5ms）时，会在网络收包循环里现场实例化粒子、跑死亡动画甚至冷加载尸块 Shader；`0x2C` 合包里夹的 `0x7D` 环境状态在索引未命中时也会在收包期 `FindObjectsOfType`（~6.5ms）；远端换弹 `0x01` 还会现场生成弹壳并写盘日志（~3.5ms）。
   - 现在 `0x11` / `0x1A` 收包内依然**同步立即关闭敌怪碰撞体**（保证不误伤），而把粒子/动画/尸块移入 `Update()` 队列并预热尸块 Shader；`0x2C` 增加内层子包耗时记账，`0x7D` 缺失走克隆延迟重放，`0x01` 零延迟弹壳延到下一帧生成，`pumpHardStop` 只在确认真有待处理积压时计数。
3. **Batch C（#2115 / PR #2117）—— 战斗收发缓冲复用，减少 GC 分配**：
   - 补齐 12 类高频同步消息（如状态、子动画、VFX、环境请求、受击确认等）到 `CanBorrowEnvelopeInner` 零拷贝借用白名单，所有延迟入队分支显式克隆；
   - 复用敌怪快照、玩家位姿、`PlayerShotProduction` 批次与 `PlayerMeshes` 临时列表/字节缓冲，把主机 `NetworkProjectile`（69 个字段完整重置 + 1 帧延迟归还保护同帧销毁音效）及无分配发包逻辑转正为默认路径；并顺手修复 Boss 终局后被旧 `0x16` 帧唤醒及切回大厅旧层房间引用滞留的问题。
4. **Batch D（#2116 / PR #2118）—— Publicized 第 2 批强类型去反射（重点 Goop）**：
   - 把 `src/EtgMultiplayerGoopNativeAdapter.cs` 原先 94 处反射、`DynamicMethod` 与 `IDictionary`/`IntVector2` 值类型装箱，彻底改写成强类型直访 `DeadlyDeadlyGoopManager.m_goopedCells`、`GoopPositionData` 公开字段与 5 个原生公开方法（`AddGoopedPosition`、`RemoveGoopedPosition`、`IgniteCell`、`SetDirty`、`ForceClearGoopsInCell`）；
   - 同时消除了 `EtgMultiplayerEnemyStatus.cs`、`EtgMultiplayerCorpses.cs`（注册尸体时缓存 `DebrisObject`）和 `EtgMultiplayerProjectiles.cs` 的残余高频字段反射。

---

## 实机与验证摘要

- **独立代码审查与字节码检查**：
  - Batch A/B（`PASS WITH MINOR NOTES`）、Batch C/D（双 `PASS`，0 缺陷）均通过独立只读审查。
  - Mono.Cecil IL 检查（`build/cd4-perf/D-final-cecil.log` 与 `test_publicized_hotpaths.ps1`）：47 个目标方法（Goop 适配器 32 + 调用点 10 + 敌怪状态/尸体/弹丸 5）全部 **`reflect_ops=0`**、**`IDictionary_ops=0`**、**`IntVector2_box=0`**。
- **全量编译与离线回归**：
  - `.\build_and_run.ps1 -BuildOnly` 0 错误（`BUILD-OK NOT-DEPLOYED`）；发行清单 18 套离线核心回归 18/18 通过，所有权夹具 109/109、弹丸编码 33,946 例逐字节一致、Goop 定向套件全绿（含热路径 49/49、电化/游标 565/565、变异 10,022/10,022、原生 IL 431/431 等）；打 tag 前 `test_version_badge.ps1`（42/0）通过。
  - 注：Treadnaught 夹具原有 5 项基线失败（源自 `c2c03cf7`）及 S3 汇总的两项既有基线失配（`P301_install_withheld_on_dropped_cell`、`R1_claim_lifecycle`，在 `4edb1064` 即失败）均非本轮引入，保留历史现状。
- **双开 3,120 帧战斗实测三方对比**（`Seed=892748981`，第 1 层，`build/real-play-batch-cd-e1768380` 对比 `v0.388.6` `build/real-play-v03886-candidate`：`STATUS=RECORDED`、窗口布局通过、全 6 份日志 0 异常、Goop 钩子 5/5+6/6 与 16/16 失败数为 0、残留 `EtG.exe` 为 0）：
  - **主机 A（10s 稳态战斗）**：`plugin` 总耗时 `917–1026 ms → 565–637 ms`（**-38% ~ -45%**）；`combat` `296–330 ms → 104–109 ms`（**-65% ~ -67%**，其中 `bossPresentation` 降 **89%–90%**、`telegraphs` 降 **49%–50%**）；`ghosts` `279–314 ms → 156–175 ms`（**-44% ~ -45%**，`ghostParts.enemies` 降 **52%–56%**）；`ALLOC-ATTR` 中位数 `modKB/f` `9.05 → 8.4`、`midKB/f` `7.1 → 6.3 KB/帧`（战斗期 `gc=0`）；`FRAME-STATS` 均值 `16.66 ms` / p99 `17.66 ms`（原 max `866.4 ms` 降至 `160.9 ms`）。
  - **客机 B（10s 稳态战斗 `t=100.9s`）**：`plugin` `854 ms → 660 ms`（**-22.7%**）；`net` `192 ms → 89 ms`（**-53.6%**）；`combat` `165 ms → 135 ms`（**-18.2%**，`bossPresentation` 峰值 `3.300 → 0.175 ms` [**-94.7%**]、`telegraphs` 峰值 `7.158 → 0.136 ms` [**-98.1%**]）；`ghostParts.enemies` 峰值 `4.572 → 0.491 ms`（**-89.3%**）；`0x2C` 峰值 `6.477 → 0.107 ms`（**-98.3%**）；`0x01` 峰值 `3.537 → 0.145 ms`（**-95.9%**）；战斗期 `0x11`（原 14.77ms）与 `0x1A`（原 10.47ms）慢包清零；`RECV-SLOW`（>=2ms）`18 → 2` 条；`pumpHardStop` `32 → 13`（稳态战斗期 0 新增）；`ALLOC-ATTR` 中位数 `modKB/f` `6.6 → 6.2`（`pre` `3.7 → 3.5`、`mid` `2.9 → 2.7 KB/帧`，`gc=0`）；`FRAME-STATS` p99 `19.45 ms → 18.16 ms`。
- **双包与下载回读复验**：`tools/release_packages.ps1` `Build` 468 项、本地 `Verify` 460 项、上传后下载回读 `Verify` 460 项全部通过。

---

## 未覆盖边界

- 公网跨机 Steam 联机长局、四人满编长局、独立第 5 层 Boss 房实机及重 Goop 战斗实机尚未在本版单独复测。
- `ALLOC-ATTR` 稳态仍余约 `6.3 KB/f`（主机 `mid`）与 `3.5 KB/f`（客机 `pre`），后续可通过 `ETGM_TICK_ALLOC` / `RealPlayMethodAllocSweep` 继续定点压降。

---

## 下载与升级注意（重要！）

- **第一次安装**：下载整包 [EtG-Multiplayer-v0.388.7-full-20261203.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.7/EtG-Multiplayer-v0.388.7-full-20261203.zip)，退出游戏解压至含 `EtG.exe` 的根目录。
- **已有 BepInEx 升级**：下载插件包 [EtG-Multiplayer-v0.388.7.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.7/EtG-Multiplayer-v0.388.7.zip)。若你正在从 **`v0.388.4` 或更早版本升级**，退出游戏后**务必同时替换 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录到 `BepInEx/plugins/`**（因为原生桥在 `v0.388.5` 已升至 `2026120301`，只换 DLL 会触发旧桥拦截）；从 `v0.388.5` / `v0.388.6` 升级可同样覆盖更新。
- 兼容代同为 `388`，联机所有玩家仍请同步升级到 **`v0.388.7`**。
