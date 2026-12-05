# 挺进地牢四人联机 Mod v0.390.0 说明（大白话版）

**发布时间**：2026-12-05
**版本兼容**：产品版本 `0.390.0` · 兼容代 **`390`**（由 `389` 升级，**不向后兼容**） · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5`～`v0.389.0` 相同）
**包含范围**：**PR #2167**（`#2163` Batch 1 变形枪影子同步与防假绿回归）、**PR #2168**（`#2164` Batch 2 过去场景 `0xF5` 同步风暴/零拷贝解码与卡顿打点细化）、**PR #2169**（`#2165` Batch 3 Boss Rush 客机首枪保底/软保底掉落与 9 基座越界防护）、**PR #2170**（`#2166` Batch 4 大厅 Boss Rush 入口电梯双向同步与协议升至 `compat 390 / v0.390.0`），Tag `v0.390.0`（`5d79fe0c8941123d3904c9dff0c7ddd42e58a208`）。

> **重要兼容性警告（必读！）**：本版将协议兼容代从 `389` 升级至 **`390`**。**旧版本（`v0.389.0` 及更早）客户端无法与 `v0.390.0` 联机，联机的所有玩家必须同步升级到 `v0.390.0`。**
> **实机验证声明**：**实机未验证**——本版已完成全量编译、核心 18/18 离线门禁、4 批次专项离线测试与双包结构/下载回读复验，尚未在真实《挺进地牢》进程或 Steam 联机环境中执行实机联机验收。

---

## 用大白话讲：这一版帮大家解决了什么？

这一版针对三人联机实测日志定位出的 4 类硬伤，按 4 个批次全部修完并合入主干：

1. **变形枪（TrickGun）影子同步与防崩溃（#2163 / PR #2167）**：
   - 以前队友切换变形枪（例如枪弹双生、三叉戟等 `IsTrickGun` 武器）时，客机/主机上的影子角色因为 `m_moduleData` 缺少新形态键会直接报 `KeyNotFoundException` 崩溃，或者把旧形态的射线残留在场上。
   - 现在形态切换时先调用 `Gun.ClearBeams()` 再对残留射线逐一执行 `DestroyBeam()` 清理，并在 `MoveBulletsIntoClip` 之前补齐 `m_moduleData` 键值；离线测试夹具也补齐了真实 `SwapShadowTrickGunForm` 与 `rawVolley` 投影，避免假绿。
2. **过去场景（0xF5）同步风暴治理与解码减负（#2164 / PR #2168）**：
   - 以前过去场景过场每帧画面都在变，`LastHash != frameHash` 会绕过 `NextRefreshAt` 导致每帧全量连发 `0xF5`，再加上大网格包解码分配过多，容易把帧率拖成幻灯片。
   - 现在在 `ShouldPublishFrame` 统一加上 `MinChangeIntervalSeconds = 0.10f` 最小变更发布间隔，把 `PastSceneWire` 解码改为栈上 `ByteReader` 与 `Buffer.BlockCopy`，同时把 `GhostProfile` 细分为 5 段耗时打点并去重 `enemy cache:` 重复日志。
3. **Boss Rush 客机首枪保底/软保底掉落与 9 基座越界防护（#2165 / PR #2169）**：
   - 以前在 Boss Rush 里客机经常拿不到枪；且连续掉落到第 9 个基座时 `FloorRewardManifest.GetNextBossReward` 可能越界报错。
   - 新增 `EtgMultiplayerBossRushDrops.cs`，为客机提供每层个人首枪硬保底与跨槽位 `hostCommittedGunsBySlot` 软优先分配（同时保留胜者子弹 Master Round、香料 Spice 与指定道具的原版豁免规则），并对 9 基座越界加了安全防护 Prefix。
4. **大厅 Boss Rush 入口电梯双向同步与协议升至 compat 390（#2166 / PR #2170）**：
   - 新增控制消息 `MsgFoyerShortcutSync (0xC5)` 与 `EtgMultiplayerFoyerBossRush.cs`：客机哪怕本地存档还没解锁捷径，也能正常绑定踏板并由主机统一裁决 `TryHostRotateShortcut`；通过 `EnumeratorMoveNext` Transpiler 保护客机本地 `GameOptions.lastUsedShortcutTarget` 不被联机污染；电梯静态状态按 `Play -> SetFrame(len-1) -> Stop()` 终帧对齐，并同步广播 Boss Rush 付费状态。
   - 按协议升级规范同步将兼容代升级至 `390`、产品版本升级至 `0.390.0`（`wire=255` 不变）。

---

## 离线验证摘要（实机未验证）

- **全量编译与核心门禁（4 个 PR 逐一通过）**：
  - `.\build_and_run.ps1 -BuildOnly`（基于 `5d79fe0c` / `0.390.0`）：0 个 `error CS`（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,043,584` 字节，SHA256 `9F8FEBAF9BC41C4E4AC3F67C832DDF5DD544EC8421EE1B97EB0A705A800696AB`）。
  - 核心 18 套离线回归（`tools/build_and_verify.ps1`）：**18/18 通过**。
- **4 批次专项离线测试**：
  - Batch 1：`test_compat_shadow_guns.ps1 -NegativeControls` **14/14 + 3/3 阴性对照**；
  - Batch 2：`test_floor5_past_perf_cache.ps1` **141/141**；
  - Batch 3：`test_bossrush_drops.ps1` **3/3 契约 + 19/19**、`test_personal_loot_dedup.ps1`、`test_pedestal_teardown.ps1` **58/58**、`test_npc_jail_key.ps1` **109/109**、`test_fullrun_pedestals.ps1` **119 + 34 变异**；
  - Batch 4：`test_foyer_shortcut_sync.ps1` **6/6 契约 + 17/17**、`test_opcode_reachability.ps1`、`test_hotfix_b_1958.ps1` **81/81**、`test_compat_custom_chest.ps1` **84/84**、`test_compat_chest_reconnect.ps1` **20/20**。
- **双包打包与 Gitea 下载回读复验**：
  - `tools/release_packages.ps1`：`Build` **468/468**、本地 `Verify` **460/460**、上传 Gitea（Release `id=37`）后下载回读 `Verify` **460/460** 全部通过，双包 SHA256 逐字节一致：
    - 插件升级包 `EtG-Multiplayer-v0.390.0.zip`：`3,045,090` 字节，SHA256 `BDA267737FBB462B83D570BE0BAD1F8B73134FE8C659AE856B1926D0349CCAB1`
    - 首次安装整包 `EtG-Multiplayer-v0.390.0-full-20261205.zip`：`3,640,864` 字节，SHA256 `CDC326162BC60334825FB76BF4B31C16E462E5DBA994A8B7CA643741FD3B0927`
- **实机验证状态**：**实机未验证**（未运行真实游戏进程或 Steam 联机局）。

---

## 未覆盖边界

- **未实机验收**：变形枪实机切换手感、过去场景真实帧率曲线、Boss Rush 全流程掉落体验与大厅电梯多人实机踩踏板交互均待后续真机联机确认。
- **既有基线问题单**：`#2129`–`#2132` 继续保持开放留待后续排期。
