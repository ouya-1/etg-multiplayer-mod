# 挺进地牢四人联机 Mod v0.389.0 说明（大白话版）

**发布时间**：2026-12-04
**版本兼容**：产品版本 `0.389.0` · 兼容代 **`389`**（由 `388` 升级，**不向后兼容**） · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5`～`v0.388.9` 相同）
**包含范围**：**PR #2155**（第一轮审查修复 B1–B4/H2/H3/M1/M5 及 `boss_boarding_ownership` 夹具同步）、**PR #2156**（第二轮审查修复 R1–R5）、**PR #2157**（机制 B `DeferredRewardLedger`）、**PR #2158**（机制 C 阶段 1 金币通告队列与预算）、**PR #2159**（协议兼容代 `388 -> 389` 与产品版本 `0.388.9 -> 0.389.0`）、**PR #2160**（机制 A Channel A 拟态清壳）、**PR #2161**（机制 C 阶段 2 38B 滑动水位与 peer 退休统一收口），Tag `v0.389.0`（`25596be66a0ce93d7ce5ade03be16cf041ae1d61`）。

> **重要兼容性警告（必读！）**：本版将协议兼容代从 `388` 升级至 **`389`**。**旧版本（`v0.388.9` 及更早）客户端无法与 `v0.389.0` 联机，联机的所有玩家必须同步升级到 `v0.389.0`。**
> **实机验证声明**：**实机未验证**——本版已完成全量编译、核心 18/18 离线门禁、全部机制专项离线测试与双包结构/下载回读复验，尚未在真实《挺进地牢》进程或 Steam 联机环境中执行实机联机验收。

---

## 用大白话讲：这一版帮大家解决了什么？

这一版把三人联机审查的两轮修复以及冻结版设计中的三套核心治本机制（机制 A / B / C）完整落地并合入主干：

1. **三人联机审查两轮修复（PR #2155、PR #2156）**：
   - 修复第一轮（B1–B4/H2/H3/M1/M5）与第二轮（R1–R5，关联 `#2136`、`#2137`、`#2140`、`#2143`）发现的奖励保留、拟态重试上限、枪王延迟掉落与 NPC Ox 超时边界问题；
   - 同步补齐 `tests/test_boss_boarding_ownership.ps1` 夹具对 `heliWalkInPendingId` / `heliWalkInPendingFrames` 的字段抽取，消除基线既有红，使 18 套核心门禁恢复 18/18 全绿。
2. **机制 B —— 延迟奖励账本 `DeferredRewardLedger`（PR #2157）**：
   - 新增统一账本管理拳击小游戏队列化发奖与枪王（Gunsling）任务地面交付状态（`groundDeliveryState`），防止多人、切房或延迟落地时奖励丢失或重复发放。
3. **机制 C 阶段 1 —— 金币通告先入表后入队、每帧预算与队头唤醒（PR #2158）**：
   - 将客机金币通告改为先登记后入队，引入每帧发送预算与队头（HOL）唤醒机制，并补全子态 2 本地交接、离世清理、`rejectedCoinObjects` 回收与诊断分流。
4. **协议兼容代升级 `388 -> 389`（PR #2159）**：
   - 显式提升协议兼容代至 `389`、产品版本至 `0.389.0`，并更新 5 处测试硬编码，为机制 A 与机制 C 阶段 2 的新协议语义建立清晰的不兼容边界，防止新旧客户端混联错包。
5. **机制 A —— Channel A 主机权威拟态箱清壳（PR #2160）**：
   - 基于兼容代 `389` 落地 Channel A（`status 12 + kind 24`）主机权威拟态箱清壳状态机，移除冗余的旧 `EtgMultiplayerMimicSources.cs`，消除多人场景下的拟态壳残留与竞态。
6. **机制 C 阶段 2 —— 38B 金币滑动水位与 peer 退休收口（PR #2161）**：
   - 基于兼容代 `389` 引入 38B 金币滑动水位窗口与 24-bit 环形序比较，并将 `EtgMultiplayerMod.cs` 中残留的 `peers.Remove` 统一收口至 `RemovePeerAndRetire`，确保掉线或退场 peer 的水位与会话状态完整退休。

---

## 离线验证摘要（实机未验证）

- **全量编译与核心门禁（全部 7 个 PR 逐一通过）**：
  - `.\build_and_run.ps1 -BuildOnly`（基于 `25596be6` / `0.389.0`）：0 个 `error CS`（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,023,616` 字节，SHA256 `62E059B7E6332F271E57DB54B92480CD18A2850BEBD5C9BF1292E0BA55B67EE8`）。
  - 核心 18 套离线回归（`tools/build_and_verify.ps1`）：**18/18 通过**（含 `test_boss_boarding_ownership.ps1` 193 项检查）。
  - `test_version_badge.ps1`：**42/0 通过**。
- **三机制与审查专项离线测试（均在 `25596be6` 实跑通过）**：
  - 机制 B：`test_deferred_reward_ledger.ps1` **26/0**、`test_minigame_authority.ps1` **ESTABLISHED 113 + RUNTIME 137**、`test_gunsling_deferred_drop.ps1` **13 controls**；
  - 机制 C 阶段 1：`test_coin_announce_c1.ps1` **14/0**；
  - 机制 C 阶段 2：`test_coin_announce_2136.ps1` **39/0**、`test_cross_session_coin_reset.ps1` **11/0**；
  - 机制 A：`test_three_player_mimics.ps1` **ALL PASSED**；
  - R2 NPC Ox：`test_npc_ox_pending_timeout.ps1` **PASS**。
- **双包打包与 Gitea 下载回读复验**：
  - `tools/release_packages.ps1`：`Build` **468/468**、本地 `Verify` **460/460**、上传 Gitea（Release `id=36`）后下载回读 `Verify` **460/460** 全部通过，双包 SHA256 逐字节一致。
- **实机验证状态**：**实机未验证**（未运行真实游戏进程或 Steam 联机局）。

---

## 未覆盖边界

- **实机联机未验证**：尚未进行同机双开/三人/四人实机联机测试或公网 Steam 联机长局验收；
- 既有基线问题单 `#2129`（恢复装备快照 3 字段）、`#2130`（原生反射缓存）、`#2131`（敌怪独立闪光）与 `#2132`（历史抽取夹具漂移清单，含 `test_compat_world_interactions.ps1`）继续保持开放另案排期。

---

## 下载与升级注意（重要！）

- **第一次安装**：下载整包 [EtG-Multiplayer-v0.389.0-full-20261204.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.389.0/EtG-Multiplayer-v0.389.0-full-20261204.zip)，退出游戏后解压至含 `EtG.exe` 的根目录。
- **已有 BepInEx 升级**：下载插件升级包 [EtG-Multiplayer-v0.389.0.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.389.0/EtG-Multiplayer-v0.389.0.zip)。若从 **`v0.388.4` 或更早版本升级**，退出游戏后**务必同时替换 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录到 `BepInEx/plugins/`**；从 `v0.388.5`～`v0.388.9` 升级同样覆盖更新。
- **强制同步升级**：协议兼容代已升级至 **`389`**，旧版本（`v0.388.9` 及更早）客户端无法与本版本联机，请联机所有玩家统一升级到 **`v0.389.0`**。