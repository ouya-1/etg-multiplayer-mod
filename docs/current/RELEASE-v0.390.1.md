# 挺进地牢四人联机 Mod v0.390.1 说明（大白话版）

**发布时间**：2026-12-05
**版本兼容**：产品版本 `0.390.1` · 兼容代 **`390`**（与 `v0.390.0` 兼容；`v0.389.0` 及更早版本不可混连） · 玩法内包 wire byte `255` · 原生网络桥接 **ABI 5 (`buildId=2026120301`)**（与 `v0.388.5`～`v0.390.0` 相同）
**包含范围**：**PR #2172**（`#2171` 兼容 Thunderstore / r2modman 插件子目录自动加载 Steam 原生桥接）与 Thunderstore 标准发行包支持，Tag `v0.390.1`（`091ea83c72b5e867b063a88ec759cdecee755a14`）。

> **实机验证声明**：**实机未验证**——本版已完成全量编译、核心 18/18 离线回归门禁、双包结构/下载回读复验与 Thunderstore 包结构校验，尚未在真实《挺进地牢》进程或 r2modman 环境中执行实机联机验收。

---

## 用大白话讲：这一版改了什么？

1. **兼容 Thunderstore / r2modman 一键安装直接用 Steam 联机（#2171 / PR #2172）**：
   - 以前用 Thunderstore Mod Manager / r2modman 一键装 Mod 时，管理器会把文件放进 `BepInEx/plugins/ouya_1-EtgMultiplayerMod/` 子目录，但代码找 Steam 原生桥接（`etgm_steamnet_bridge.dll`）只认 `BepInEx/plugins/etgm_native/`，导致用管理器装的玩家想用 Steam Sockets 联机时还得手动挪文件夹。
   - 现在 `SteamSocketsBridgeRoot()` 会先检查插件 `EtgMultiplayerMod.dll` 同级的 `etgm_native/` 目录，找不到再回退到 `BepInEx/plugins/etgm_native/`；无论手动解压还是 Mod 管理器一键安装，LAN/UDP 与 Steam Sockets 都能开箱即用。
2. **Release 同步附带 Thunderstore 标准发行包**：
   - 新增 `ouya_1-EtgMultiplayerMod-0.390.1.zip` 附件，内置 `256x256` 正式 Logo（`icon.png`）、`manifest.json`、`README.md`、`CHANGELOG.md`、`LICENSE` 以及 `plugins/` 完整产物，可直接上传 Thunderstore 或在 r2modman 中本地导入。

---

## 离线验证摘要（实机未验证）

- **全量编译与核心门禁**：
  - `.\build_and_run.ps1 -BuildOnly`（`091ea83c` / `0.390.1`）：0 个 `error CS`（`BUILD-OK NOT-DEPLOYED`，`EtgMultiplayerMod.dll` = `7,044,096` 字节，SHA256 `844D5932D37D2D74657A7A57381BF4682EFB770119F5AD5F1E15EE3F51DFD8CF`）。
  - 核心 18 套离线回归（`tools/build_and_verify.ps1`）：**18/18 通过**。
- **三包打包与 Gitea 下载回读复验（Release `id=38`）**：
  - `tools/release_packages.ps1`：`Build` **468/468**、本地 `Verify` **460/460**、上传后下载回读 `Verify` **460/460** 全部通过，三包 SHA256 逐字节一致：
    - 插件升级包 `EtG-Multiplayer-v0.390.1.zip`：`3,043,205` 字节，SHA256 `7F551B492AA9EC0A85A13B301C1C4B332D9F4E74D38483F42AA3A4DDC809959E`
    - 首次安装整包 `EtG-Multiplayer-v0.390.1-full-20261205.zip`：`3,638,979` 字节，SHA256 `D82243CE1D51A74D1F24276E57E9A996A889C67B7E370B04A2A69F2BF3F3BD6C`
    - Thunderstore 标准包 `ouya_1-EtgMultiplayerMod-0.390.1.zip`：`3,172,538` 字节，SHA256 `5690904AAA1EE19D5B820AECBC826EBCDD0142903628A8C4E8A3F795DFC09C25`
