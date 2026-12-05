# 挺进地牢四人联机 Mod v0.390.4 说明（大白话版）

**发布时间**：2026-12-05
**版本兼容**：产品版本 `0.390.4` · 兼容代 **`390`**（与 `v0.390.0`～`v0.390.3` 兼容；`v0.389.0` 及更早版本不可混连） · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5`～`v0.390.3` 相同）
**包含范围**：**PR #2179**（`#2178` 修复锁定 NPC 对话 / 神龛 / 医生帐篷中断及切房传送残留锁与同房 `TalkPartner` 卡死），Tag `v0.390.4`（`55229149be1346142a04ca195d76f6f7feda4fa3`）。

> **实机验证声明**：**实机未验证**——本版已完成全量编译、核心 18/18 离线回归门禁、NPC 对话锁/准入/协作修复专项与变异回归测试，以及三包结构与 Gitea 下载回读复验，尚未在真实《挺进地牢》联机对局中复测。

---

## 用大白话讲：这一版改了什么？

在 `v0.390.2` 修完非锁定 NPC 离开房间残留 `TalkPartner` 的问题后，进一步排查了所有同类交互/对话锁路径，这一版把剩余的 5 个同构卡死点一次性补齐（#2178 / PR #2179）：

1. **正在和铁匠、商人、Bello 等“会锁操作”的 NPC 对话时被Boss集结传走或倒地中断，后续不再全层按 `E` 失灵**：
   - 以前这种锁定对话中途被传送打断后，虽然输入解锁了，但 NPC 身上的 `HasPlayerLocked`、`TalkingPlayer` 和玩家身上的 `TalkPartner` / `IsTalking`、小地图禁用、黑边、手动相机等都没清干净，导致本层接下来所有 NPC 按 `E` 都会继续被拦死。
   - 现在一旦检测到 NPC 失活、FSM 结束或会话重置等不可逆中断，插件会自动把这组残留锁与相机/小地图状态全部收尾并释放锁租约。
2. **站在神龛对话框或医生帐篷治疗途中被队友触发 Boss 集结传走，不再被永久锁在原地动不了**：
   - 以前清理逻辑写在协程 `finally` 里；Boss 传送同一帧把旧房间停用时，Unity 会直接停掉旧房间挂着的协程而不触发 `finally`，导致输入锁 `shrineConversation` / `smash test`、选项栏、神龛使用次数或医生帐篷处理状态全部泄漏。
   - 现在改为由插件逐帧与会话重建跟踪神龛/医生帐篷幂等租约，并在 `PlayerController.WarpToPoint` 执行Boss集结或跨房传送停用房间前先主动中止租约并收尾对话。
3. **同一房间多个 NPC 切换、孤立对话状态或温彻斯特打靶恢复切换目标时，不再残留旧绑定**：
   - 同房未锁定且状态处于 `TalkingState.None` 的旧 NPC 在按 `E` 找新 NPC 时会自动让位；
   - 如果玩家身上意外残留 `IsTalking == true && TalkPartner == null` 的孤立状态，也会自动自愈清理；
   - 原生/恢复代码（如温彻斯特打靶结束）直接写 `npc.TalkingPlayer = player` 时，也会自动断开玩家此前挂着的未锁定旧 `TalkPartner`。

---

## 离线验证摘要（实机未验证）

- **全量编译与核心门禁**：
  - `.\build_and_run.ps1 -BuildOnly`（`55229149` / `0.390.4`）：0 个 `error CS`（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,079,424` 字节，SHA256 `EF78B867DD05B9E1F2A1777EAC22DB3CDB2BA39434B9341A6B2B92DB7AA8CF65`）。
  - 核心 18 套离线回归（`tools/build_and_verify.ps1` 全部 18 套，改以 `-Command` 逐套运行）：**18/18 通过**（含 `test_version_badge` `42/0`）。
  - 专项回归：`test_npc_conversation_locks` **78/0**（18/18 变异全拦截）、`test_npc_talk_admission` **117/0**（11/11 变异全拦截）、`test_npc_coop_fixes` **PASS**（9 组规则与源码接线契约）。
- **三包打包与 Gitea 下载回读复验（Release `id=41`）**：
  - `tools/release_packages.ps1`：`Build` **468/468**、本地 `Verify` **460/460**、上传后下载回读 `Verify` **460/460** 全部通过，三包 SHA256 逐字节一致：
    - 插件升级包 `EtG-Multiplayer-v0.390.4.zip`：`3,057,984` 字节，SHA256 `AB33CC481214EA957E1B030DEDE3D2C84FFBD8C16754712A69E07D6638D797D3`
    - 首次安装整包 `EtG-Multiplayer-v0.390.4-full-20261205.zip`：`3,653,758` 字节，SHA256 `71DC07594ED53A80D600CFE8F5021E06E3020D7DF06F3CA186FAECC09F8CA99E`
    - Thunderstore 标准包 `ouya_1-EtgMultiplayerMod-0.390.4.zip`：`3,149,699` 字节，SHA256 `1FE0F1AEFBFDE54A963B7CBDE34204BAB4930B575D06985D67A1B0F3CC2E44F7`
