# 挺进地牢四人联机 Mod (Enter the Gungeon 4-Player Multiplayer Mod)

[English README](README.en.md) | [更新日志 (CHANGELOG)](CHANGELOG.md) | [开发与编译指南](DEVELOPMENT.md) | [参与贡献](CONTRIBUTING.md)

让《挺进地牢》（*Enter the Gungeon*）从原版的单人 / 本地同屏双人，扩展为支持**最多 4 名玩家协同联机**的开源 Mod（MIT 协议）。支持**局域网 / IP 直连（首选推荐）**与 **Steam 在线联机**，每位玩家拥有独立视角与走位空间，一起探索地牢、分工迎战 Boss 与分配战利品。

![四人联机战斗实机画面](docs/feature-analysis-20260929/images/01-four-player-combat.png)

---

## 核心特性

- **最多 4 人独立视角联机**：打破原版本地双人同屏限制，4 名玩家可各自走位、切房探索、同步触发机关与配合集火。
- **双网络方案（首选局域网直连）**：
  - **局域网 / IP-UDP 直连（首选推荐）**：默认基于 UDP `7777` 端口直连，低延迟、不依赖 Steam 房间服务器，适合同局域网或自定义组网环境。
  - **Steam 在线联机（Steam Sockets）**：通过内置 C++ 原生网络桥（`etgm_steamnet_bridge.dll`）走 Steam 官方通道，免去端口映射，支持公开房与好友房。
- **全流程联机同步**：
  - **战斗与弹幕**：覆盖 257 种敌人同步、Boss 出场与多阶段表现、弹幕轨迹与对象池/GC 性能优化（经多轮双开实机高密度弹幕压测）。
  - **交互与战利品**：支持宝箱、祭坛、NPC、商店、地面液体（Goop）、环境陷阱以及个人/共享掉落物分配。
- **团队协作与容错**：
  - **倒地与救援**：队友阵亡后进入幽灵状态，支持队友协作救援复活。
  - **掉线保座与重连**：已开局队友意外掉线后自动保留原席位，房主可选择**暂停等待**或继续推进，掉线玩家可重连回原席位。
  - **无麦快捷沟通**：内置快捷信号轮盘、地图标点、道具分享提示与完整的简体中文 / 英文双语界面。

---

## 当前版本与功能边界（坦诚说明）

当前主线版本：**`v0.388.2`**（兼容代 `compat=388` / 协议 `wire=255`）。

| 功能 / 状态 | 当前支持情况 | 说明 |
| :--- | :---: | :--- |
| 4 人前厅集结并开局 | **已支持** | 支持全员在裂隙前厅集结后统一发车进入地牢 |
| 局域网 / IP-UDP 直连 | **已支持（首选）** | 延迟最低、最稳定，默认 UDP `7777` |
| Steam Sockets / P2P 联机 | **已支持** | 适合异地好友免配置开房 |
| 掉线保座、可选暂停与原席重连 | **已支持** | 队友掉线后保留席位，支持暂停等待与重连恢复 |
| **全新玩家中途热加入（Late Join）** | **暂未实现** | 已完成架构可行性评估，目前尚不支持在闯关途中让全新玩家热加入当前楼层 |
| **局域网 + Steam 混合传输联机** | **暂未实现** | 当前版本中局域网直连与 Steam 通道互斥，同一房间需使用相同网络方式 |
| 全部 257 种敌人同步 | **已支持** | 已完成隔离双开实机验证 |
| 全量 379 把武器同步 | **基础已支持** | 开火/切枪核心同步可用，极少数冷门武器逐帧动画仍在持续打磨 |

---

## 快速安装

> **联机铁律**：房主与所有队友必须安装**完全一致的 Mod 版本**（当前最新为 **`v0.388.2`**，兼容代 `388`），不同版本无法互相连接。

### 方式 A：首次安装（推荐，使用整包）

1. 完全退出《挺进地牢》游戏。
2. 前往 [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest) 下载最新 **整包**（文件名包含 `-full-`，如 `EtG-Multiplayer-v0.388.2-full-20261202.zip`）。
3. 将压缩包直接解压到《挺进地牢》**游戏根目录**（即包含 `EtG.exe` 的目录），覆盖合并即可。
   - *提示*：整包内含 BepInEx 引导框架，会覆盖 `doorstop_config.ini`；如有自定义配置请提前备份。

### 方式 B：已有 BepInEx 环境（仅更新 Mod 插件）

1. 完全退出游戏。
2. 前往 [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest) 下载最新 **插件升级包**（如 `EtG-Multiplayer-v0.388.2.zip`）。
3. 将压缩包内的 **`EtgMultiplayerMod.dll`** 以及整个 **`etgm_native/`** 文件夹**一并**复制到 `BepInEx/plugins/` 目录下覆盖旧文件。
   - *重要*：**切勿只替换 DLL！** `etgm_native/` 内含原生网络桥 `etgm_steamnet_bridge.dll` 与版本校验文件 `etgm_steamnet_bridge.dll.build.txt`，必须保持版本严格匹配。

---

## 联机指南

### 首选方案：局域网 / IP 直连（推荐）

局域网直连不依赖第三方房间匹配服务器，丢包率更低、连接最稳定，**推荐作为日常联机的首选方式**（异地玩家也可配合虚拟局域网或公网端口映射使用）。

1. **房主建房**：进入游戏后按 `F9`（或在主菜单/前厅联机入口）打开联机面板，选择 **IP / UDP 直连** 模式创建房间。
   - 默认监听 **UDP `7777`** 端口（可在 `BepInEx/config/` 对应的配置文件中修改 `Network.ListenPort`）。
   - 若使用 Windows 防火墙或第三方安全软件，请在弹出提示时允许 `EtG.exe` 访问专有/公用网络，或手动放行 **UDP 7777**。
2. **队友加入**：队友在联机面板中选择 **IP / UDP 直连**，输入房主的局域网 IP（如 `192.168.1.100`）与端口（默认 `7777`）即可直连进房。
3. **跨公网/异地直连**：房主需在路由器上将 **UDP `7777`**（或自定义端口）映射至本机内网 IP，队友填入房主公网 IP 与端口即可。

### 备选方案：Steam 在线联机

如果不方便做端口映射或异地组网，可使用内置 Steam 通道：

1. **默认 Steam Sockets（`sns2`）**：Steam 启动选项保持**留空**，进入游戏后在联机面板创建 **好友房** 或 **公开房**，队友从房间列表或 Steam 好友列表直接加入。
2. **原生桥异常排查**：若提示“缺少原生桥”或“桥版本过旧”，请退出游戏并检查 `BepInEx/plugins/etgm_native/` 下是否同时存在 `etgm_steamnet_bridge.dll` 与 `etgm_steamnet_bridge.dll.build.txt`。
3. **备用旧 Steam P2P 通道（仅特殊网络排障用）**：如 Sockets 在特定网络环境下无法握手，可让**全队**退出游戏，在 Steam → 游戏属性 → 启动选项 中添加 `-etgm-steam-backend p2p` 后重启游戏并开**非公开好友房**；删除该启动项即恢复默认。*注意：Sockets 房间与 P2P 房间无法混连。*

---

## 默认快捷键与常用配置

以下键位均可在游戏内或 BepInEx 配置文件中自定义：

| 按键 | 功能说明 | 配置项 |
| :---: | :--- | :--- |
| `F9` | 打开 / 关闭联机主面板 | `UI.PanelKey` |
| `F10` | 呼出 Steam 好友邀请 | `UI.InviteKey` |
| `F7` / `F8` | 前厅面板快捷操作 / 准备状态 | 前厅内置快捷键 |
| `F` | 分享当前聚焦/脚下掉落物信息给队友 | `UI.ShareKey` |
| `V` | 切换 / 轮换拾取重叠掉落物 | `UI.PickupCycleKey` |
| `T` | 呼出快捷协作信号轮盘 | 协作通信面板 |
| `H` | 在当前位置 / 小地图发送标点信号 | 协作通信面板 |

常用网络配置（位于 `BepInEx/config/`）：
- `Network.ListenPort` / `Network.RemotePort`：局域网直连监听与目标端口（默认 `7777`）。
- `Network.SendRateHz`：状态同步发包频率（默认 `60` Hz）。

---

## 常见问题（FAQ）

- **Q：看得到房间或连不上，怎么办？**
  - 先确认所有人 Mod 版本号与兼容代完全一致；
  - 若走局域网直连，确认双方在同一网段且房主防火墙已放行 **UDP 7777**；
  - 若走 Steam 联机，确认全队均使用相同的后端模式（不可与 `-etgm-steam-backend p2p` 混连）。
- **Q：支持打到一半让新朋友中途加入吗？**
  - 目前**暂不支持全新玩家中途热加入（Late Join）**；但如果原本一起开局的队友中途意外掉线，系统会保留他的席位并支持房主暂停等待其重连回队。
- **Q：怎么临时关闭 Mod 玩原版单人？**
  - 打开游戏根目录下的 `doorstop_config.ini`，将 `enabled=true` 改为 `enabled=false` 保存即可；若要彻底卸载，删除 `BepInEx/plugins/EtgMultiplayerMod.dll` 和 `BepInEx/plugins/etgm_native/` 即可。

---

## 项目结构与源码编译

- `src/` — BepInEx C# 托管插件源码（网络同步、协议、大厅 UI、本地化等）
- `native/` — C++ 原生 Steam Networking Sockets 桥接库源码
- `tests/` — 离线回归测试、同步审计夹具与双开实机自动化探针脚本
- `tools/` — 构建与发布打包辅助脚本
- `assets/` / `docs/` — 原创大厅 UI 资源、架构图与分析文档

如需从源码编译或参与代码贡献，请阅读 [开发与编译指南 (DEVELOPMENT.md)](DEVELOPMENT.md) 与 [参与贡献 (CONTRIBUTING.md)](CONTRIBUTING.md)。

---

## Contributors

感谢以下作者与 AI 协作伙伴在本项目开发、测试与文档建设中的贡献：

- **ouya**（项目作者与核心维护者）
- **ChatGPT**
- **Grok**
- **Gemini**
- **DeepSeek**
- **GLM**
- **Kimi**
- **HY**

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。Copyright (c) 2026 ouya。

> *免责声明：本 Mod 为社区开源项目，与 Dodge Roll 或 Devolver Digital 无官方关联。本仓库不包含任何游戏本体文件、BepInEx 二进制或专有 SDK，请支持正版《挺进地牢》。*