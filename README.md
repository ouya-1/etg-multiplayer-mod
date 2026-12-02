# 挺进地牢四人联机 Mod (Enter the Gungeon 4-Player Multiplayer Mod)

[English README](README.en.md) | [更新日志 (CHANGELOG)](CHANGELOG.md) | [开发与编译指南](DEVELOPMENT.md) | [参与贡献](CONTRIBUTING.md)

让《挺进地牢》（*Enter the Gungeon*）从原版的单人/本地双人，变成支持**最多 4 名玩家远程联机**的开源 Mod（MIT 协议）。支持 **Steam 在线联机**与 **局域网 / IP 直连**，开箱即用，不需要折腾复杂的虚拟局域网组网工具。

![四人联机战斗实机画面](docs/feature-analysis-20260929/images/01-four-player-combat.png)

## 用大白话讲清楚：它能做什么？

- **最多 4 人一起下地牢**：内置联机大厅与原生前厅整合，支持创建公开房、好友房或直接输入 IP 加入。
- **开箱即用的 Steam 联机（Steam Sockets）**：默认走 Steam 官方网络通道，房主建房、好友一键加入，省去端口映射和异地组网麻烦；也保留独立的 **IP / UDP 直连** 入口，适合局域网或自定义网络。
- **独立探索 + 协同战斗**：队友之间不再像本地双人那样被绑在同一个屏幕里，可以各自走位、切房、配合打小怪和 Boss，共享或分配战利品与掉落物。
- **倒地救援与断线重连**：队友倒地后支持幽灵态与救援流程；意外掉线时支持保留席位与可选暂停，方便重连回队。
- **中英文完整界面**：内置完整中英文本地化菜单、HUD 队友状态、地图标点与无麦快捷信号轮盘。

> **坦诚说明（当前状态）**：目前项目已迭代至 **`v0.388.2`**，核心四人联机、257 种敌人同步、大部分 Boss/武器/道具/环境交互与弹幕性能优化均已完成并经过多轮实机验证；但《挺进地牢》原版机制极其庞大，**仍有少量冷门机制、部分武器逐帧动画以及“中途热加入”等特性尚未 100% 完工**，欢迎在 Issues 中反馈实机体验！

## 快速安装（3 步上手）

> **联机铁律**：房主和所有队友必须使用**完全相同的 Mod 版本**（当前最新为 **`v0.388.2`**，兼容代 `388`），不同版本无法混连。

### 情况 A：第一次安装（推荐，使用整包）

1. 先完全退出《挺进地牢》游戏。
2. 前往 [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest) 下载最新的 **整包**（文件名带 `-full-`，如 `EtG-Multiplayer-v0.388.2-full-20261202.zip`）。
3. 把压缩包直接解压到游戏根目录（也就是能看到 `EtG.exe` 的文件夹），覆盖合并即可。
   - *提示*：整包包含 BepInEx 引导框架，会覆盖 `doorstop_config.ini`；如果你之前自定义过该文件，请先备份。

### 情况 B：电脑里已经装过 BepInEx（升级安装）

1. 先完全退出游戏。
2. 前往 [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest) 下载最新的 **插件升级包**（如 `EtG-Multiplayer-v0.388.2.zip`）。
3. 把压缩包里的 **`EtgMultiplayerMod.dll`** 和整个 **`etgm_native/`** 文件夹**一起**复制到 `BepInEx/plugins/` 目录下覆盖旧文件。
   - *重要*：**不要只替换 DLL！** 必须连同 `etgm_native/` 目录一起更新（内含原生网络桥 `etgm_steamnet_bridge.dll` 与版本校验文件 `etgm_steamnet_bridge.dll.build.txt`）。

## 怎么开始联机？

### 1. Steam 联机（默认推荐）
- **正常启动**：Steam 启动选项保持**留空**即可，Mod 默认使用新版 Steam Sockets 通道（`sns2`）。
- **建房 / 加房**：进入游戏后在联机菜单创建房间（好友房或公开房），队友直接在房间列表或通过 Steam 好友加入。
- **如果提示“缺少原生桥”或“桥版本过旧”**：退出游戏，确认 `BepInEx/plugins/etgm_native/` 文件夹里同时存在 `etgm_steamnet_bridge.dll` 和 `etgm_steamnet_bridge.dll.build.txt`，且来自当前版本的发布包。
- **备用 P2P 通道（仅特殊网络排障用）**：如确实需要回退旧 Steam P2P 后端，需**全队**退出游戏，在 Steam → 游戏属性 → 启动选项 中填入 `-etgm-steam-backend p2p`，然后重开**非公开好友房**。删除该启动项即可恢复默认 Sockets。*注意：不同通道的房间无法混连。*

### 2. 局域网 / IP 直连
- 在联机菜单中选择 **IP / UDP 直连** 入口，房主开房后，队友输入房主 IP 与端口即可连接（公网 IP 直连需房主侧开放对应 UDP 端口）。

## 常见问题（FAQ）

- **Q：为什么我看得到房间，却加不进去？**
  - 请先确认房主和你的 Mod 版本号完全一致，且都在使用相同的网络模式（默认 Sockets 房间不能和 P2P 房间混连）。
- **Q：支持在打到一半的层数中途加入吗？**
  - 目前还不支持“半路热加入”（Mid-floor hot-join 仍在规划中），但已经支持**队友掉线后保留席位与可选暂停**。
- **Q：如何卸载或切回原版单人？**
  - 删除 `BepInEx/plugins/EtgMultiplayerMod.dll` 和 `BepInEx/plugins/etgm_native/`（或在 `doorstop_config.ini` 中将 `enabled=true` 改为 `false`）即可无损恢复原版游戏。

## 项目结构与开源说明

- `src/` — BepInEx C# 托管插件源码（联机协议、同步系统、大厅 UI、本地化等）
- `native/` — C++ 原生 Steam Networking Sockets 桥接库源码
- `tests/` — 离线回归测试、同步审计夹具与双开实机探针脚本
- `tools/` — 构建辅助与发布打包脚本
- `assets/` / `docs/lobby-v1/assets/` — 原创 UI 与大厅精灵图资源

想自己编译源码或参与贡献？请查看 [开发与编译指南](DEVELOPMENT.md) 和 [参与贡献](CONTRIBUTING.md)。

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。Copyright (c) 2026 ouya。

> *免责声明：本 Mod 为社区开源项目，与 Dodge Roll 或 Devolver Digital 无官方关联。本仓库不包含任何游戏本体文件、BepInEx 二进制或专有 SDK，请支持正版《挺进地牢》。*
