# 挺进地牢四人联机 Mod v0.390.2 说明（大白话版）

**发布时间**：2026-12-05
**版本兼容**：产品版本 `0.390.2` · 兼容代 **`390`**（与 `v0.390.0`、`v0.390.1` 兼容；`v0.389.0` 及更早版本不可混连） · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5`～`v0.390.1` 相同）
**包含范围**：**PR #2175**（`#2174` 修复离开非锁定对话 NPC 房间后残留 `TalkPartner` 导致铁匠等 NPC 按 `E` 无反应），Tag `v0.390.2`（`77584f724d0ec77c049ff321f8837f8913b24169`）。

> **实机验证声明**：**实机未验证**——本版已完成全量编译、核心 18/18 离线回归门禁、`test_npc_talk_admission` 与 `test_npc_conversation_locks` 专项单测/变异测试、双包结构与 Gitea 下载回读复验以及 Thunderstore 包校验，尚未在真实《挺进地牢》联机对局中复测铁匠等 NPC 实机互动。

---

## 用大白话讲：这一版改了什么？

1. **修复切房后铁匠等 NPC 按 `E` 没反应、互动不了的问题（#2174 / PR #2175）**：
   - 之前如果玩家在某个房间跟协同宝箱 NPC、雕像等“不锁人”的 NPC 聊过，然后直接走出了房间，游戏原版的 `TalkDoerLite.OnDisable()` 不会把玩家身上挂着的“上次对话对象（`TalkPartner`）”清掉。等玩家再到铁匠等 NPC 面前按 `E` 时，Mod 的对话准入检查发现玩家身上还挂着旧对象，就会直接把这次按 `E` 安静地拦掉，表现就是按 `E` 完全没反应。
   - 现在做了两层修复：
     1. 非锁定对话的 NPC 随房间卸载/切出被禁用（`OnDisable`）时，自动释放仍在指向自己的 `TalkingPlayer`；
     2. 玩家向新 NPC 按 `E` 触发准入检查（`NpcTalkAdmissionPrefix`）时，如果发现挂着的旧 `TalkPartner` 已经销毁、属于已失活的非锁定 NPC、或者是非锁定且处于 `Passive` 状态的对象，会自动放行并清理残留绑定（同时继续保护正在进行的锁定对话和其他正常活跃对话）。
2. **补充 1 秒节流诊断日志与 6 项离线回归单测**：
   - 当对话准入发生拒绝或触发残留自愈让位时，按 `1.0` 秒节流输出原因与抑制计数，方便后续实机日志排查；
   - 新增 6 项回归测试覆盖房间禁用清理、锁定保护以及失活/销毁/被动对象的自愈让位路径。

---

## 离线验证摘要（实机未验证）

- **全量编译与核心门禁**：
  - `.\build_and_run.ps1 -BuildOnly`（`77584f72` / `0.390.2`）：0 个 `error CS`（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,046,656` 字节，SHA256 `DEE0DDC1D1E4C297949358EDEFB39A548C91EEF147D5E8F6BE33D559DD85804E`）。
  - 核心 18 套离线回归（`tools/build_and_verify.ps1` 全部 18 套，因 `-File` 进程退出挂起改以 `-Command` 逐套运行）：**18/18 通过**（含 `test_version_badge` `42/0`）。
  - NPC 对话准入与对话锁专项测试：`test_npc_talk_admission` **111/0**（11/11 变异全拦截）、`test_npc_conversation_locks` **74/0**（18/18 变异全拦截）。
- **三包打包与 Gitea 下载回读复验（Release `id=39`）**：
  - `tools/release_packages.ps1`：`Build` **468/468**、本地 `Verify` **460/460**、上传后下载回读 `Verify` **460/460** 全部通过，三包 SHA256 逐字节一致：
    - 插件升级包 `EtG-Multiplayer-v0.390.2.zip`：`3,044,482` 字节，SHA256 `5CB9F389A5053F2BCC6FCEE1CB3617D73ED6B52672C9F42F191C0ED2FD162847`
    - 首次安装整包 `EtG-Multiplayer-v0.390.2-full-20261205.zip`：`3,640,256` 字节，SHA256 `D9152851AB258993708ACE162B076E69319E4DA0DD4C673AFB62640090B56D2B`
    - Thunderstore 标准包 `ouya_1-EtgMultiplayerMod-0.390.2.zip`：`3,133,961` 字节，SHA256 `F912F489572070D969B4E7410A02A8B7F08A71D49C8C7165148E38866E47B1B9`
