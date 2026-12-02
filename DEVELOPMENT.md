# 开发与编译指南 (Development Guide)

本指南面向希望从源码编译、调试或参与开发《挺进地牢》四人联机 Mod 的开发者。

## 架构概览

项目由两部分组成：
1. **托管 C# 插件（`src/` → `EtgMultiplayerMod.dll`）**：基于 BepInEx 5 与 Harmony，负责游戏逻辑 Hook、状态同步、联机协议、大厅 UI 与本地化。
2. **原生 C++ 网络桥（`native/steamnet_bridge/` → `etgm_native/etgm_steamnet_bridge.dll`）**：封装 Steamworks `ISteamNetworkingSockets`（当前 ABI 5），为托管插件提供低延迟、支持中继的 Steam 联机传输。

## 环境准备

> 本仓库不包含任何游戏本体 DLL、BepInEx 二进制文件或 Steamworks SDK，请在本地合法安装的游戏环境中准备以下依赖：

- **操作系统**：Windows 10 / 11 (x64)
- **PowerShell 7**（`pwsh`）
- **.NET Framework 4.x 编译器**：Windows 自带 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
- **正版《挺进地牢》+ BepInEx 5**：需包含 `EtG_Data\Managed\*.dll` 及 `BepInEx\core\{BepInEx.dll, 0Harmony.dll}`
- **（仅编译原生桥需要）**：Visual Studio / MSVC x64 工具链 + Steamworks SDK（v1.65 或兼容版本的 `steam/` 头文件目录）

## 编译托管插件（C#）

### 方式 1：仓库位于游戏目录子文件夹中
在仓库根目录运行（仅编译，不部署也不启动游戏）：

```powershell
pwsh -NoProfile -Command "New-Item -ItemType Directory -Path build -Force | Out-Null; .\build_and_run.ps1 -BuildOnly"
```

### 方式 2：仓库位于任意独立路径
通过 `-BuildGameRoot` 指定你的《挺进地牢》安装目录（含 `EtG.exe` 和 `BepInEx`）：

```powershell
pwsh -NoProfile -File .\build_and_run.ps1 -BuildOnly -BuildGameRoot "D:\SteamLibrary\steamapps\common\Enter the Gungeon"
```

编译成功后会生成 `build\EtgMultiplayerMod.dll` 并输出 `BUILD-OK NOT-DEPLOYED`。

> **注意**：`build_and_run.ps1` 编译时会自动将 `docs\lobby-v1\assets\sprites` 和 `browser-sprites` 下的 PNG 精灵图作为内嵌资源打包进 DLL，请勿删除该资源目录。

## 编译原生 Steam 网络桥（C++，可选）

如果只修改了 C# 逻辑，直接使用最新 Release 中的 `etgm_native/` 即可，无需重新编译原生桥。

如需修改并重建原生桥，运行 `native\steamnet_bridge\build_bridge.ps1` 并指定本地 Steamworks SDK 头文件目录：

```powershell
pwsh -NoProfile -File .\native\steamnet_bridge\build_bridge.ps1 -SdkDirectory "C:\path\to\steamworks_sdk\public\steam"
```

构建完成后会同时产出 `etgm_steamnet_bridge.dll` 和 `etgm_steamnet_bridge.dll.build.txt`（版本校验文件），部署时必须一并放入 `BepInEx/plugins/etgm_native/`。

## 运行测试

`tests/` 目录包含大量离线单元测试、协议/同步回归测试及实机探针脚本：

- **离线回归测试**（不启动游戏）：按需运行对应专题脚本，例如：
  - `pwsh -NoProfile -File .\tests\test_version_badge.ps1`
  - `pwsh -NoProfile -File .\tests\test_bouncy_shot_perf_goop.ps1`
  - `pwsh -NoProfile -File .\tests\test_playtest_20261201_regressions.ps1`
- **双开实机探针（`tests/run_real_play_probe.ps1`）**：会实际拉起游戏进程进行联机验证，执行前请务必备份个人游戏存档。

## 目录结构

| 路径 | 说明 |
| :--- | :--- |
| `src/` | C# 插件核心源码 |
| `native/` | C++ Steam Networking Sockets 原生桥源码与构建脚本 |
| `docs/lobby-v1/assets/` | 编译时内嵌的 UI 与大厅精灵图资源 |
| `docs/feature-analysis-20260929/` | 联机实机截图与展示素材 |
| `tests/` | 离线回归测试、同步审计测试与实机探针 |
| `tools/` | 发布打包与开发辅助工具脚本 |
| `build_and_run.ps1` | 主构建入口脚本 |
