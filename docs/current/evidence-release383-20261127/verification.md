# v0.383.0 发行验证

2026-11-27，测试版预发行，构建基线 `2b2ff49b2971623995b071d7b682e8324d89df93`，上一实际发行 v0.378.0（Release17，tag `122ffb8c`）。本轮以从 Gitea 实际下载的 Release17 整包作为上一输入，不替换本地正式插件（仍为 v0.271.0），不启动游戏，不把打包验证或离线检查当实机验收。

## 输入与范围

- 版本源已在基线 `2b2ff49b` 中确立：`PluginVersion=0.383.0`、`CompatibilityRevision=383`、wire `Revision=255`、默认 Steam 后端 `SteamBackendKind.Sockets`（`t=sns2`，支持 `-etgm-steam-backend p2p` 显式回退）。
- 累计范围 `122ffb8c..2b2ff49b`：共 **60 个已合并 PR**、78 个文件变更（`+2778/-822` src 行，全范围详见 [RELEASE-v0.383.0.md](../RELEASE-v0.383.0.md)）。
- 上一整包从 Gitea Release17 实际下载：`EtG-Multiplayer-v0.378.0-full-20261126.zip`，3,379,067 字节，与 Release17 asset45 元数据一致。
- 恢复格式保持 `HCP17 / CJ18 / NPC2`。

## 原生桥构建（ABI 5 / 2026112704）

- 源码 `native/steamnet_bridge` 自 v0.378.0 起新增每连接速率/按房型 ICE/`FlushMessagesOnConnection`/菜单 SDR 预热/`PingLocation` 估算与 PE 头 `buildId` 导出，ABI 升至 **5**，`EGMT_BUILD_ID` 为 **2026112704**。
- 使用 `native/steamnet_bridge/build_bridge.ps1 -Configuration Release -SkipProbe` 与本机私有 TEMP MSVC 14.44.35207 / Windows SDK 10.0.26100.0 / Steamworks SDK 165 构建：
  - 产物：`etgm_steamnet_bridge.dll` **263,168 字节**，SHA256 `36de78a2d3cf1da58469409f302217ffacad1064e49e183989e158e15dad49e4`
  - stamp：`abiVersion=5`、`buildId=2026112704`、`sdkHeaderId=SteamworksSDK165:013/004`、`moduleBytes=263168`
  - 导出与 PE：x64 PE32+、`/MT` 静态 CRT、31 个未修饰 `EgmNet_*` 导出、无动态 CRT 依赖。

## 托管编译

- 使用 `tools/build_review_candidate.ps1 -Target Product -RetainCandidate` 在独占临时目录全仓编译：
  - 输入：660 个 C# 源、63 个嵌入 PNG、18 个引用。
  - 结果：退出 0、**0 错误**、**48 条既有警告（新增警告 0）**；产出 `EtgMultiplayerMod.dll` **6,474,752 字节**，SHA256 `1482d5eac375e39a6d88d0c05ac6a922f501b6a92c0ac664d8d9d5f92b466377`。

## 双包构建与校验

- 入口 `tools/release_packages.ps1`，传入新编 `EtgMultiplayerMod.dll`、ABI 5 原生桥及 `.build.txt`、`-RequireBridgeBuildId 2026112704`、实际下载的 `v0.378.0` 整包与游戏 `Mono.Cecil.dll`。
- 产出：
  - `EtG-Multiplayer-v0.383.0.zip`：**2,803,957 字节**，7 个条目，SHA256 `53c70868e9c59ddd07c28180cdd003e7790479bd809aec6da2052be4523b71a7`
  - `EtG-Multiplayer-v0.383.0-full-20261127.zip`：**3,399,731 字节**，22 个条目，SHA256 `f4e5f3488ff1edc36020d8e79ad91fb8d60dabaaaefc901ab2d332c0cdf7c2a8`
- **Build**：468 项检查通过（[package-build.json](package-build.json)）。
- **本地 Verify**：460 项检查通过（[package-verify.json](package-verify.json)）。
- **独立只读核对**：两包内 `EtgMultiplayerMod.dll` 与 `etgm_steamnet_bridge.dll` / `.build.txt` 与构建产物 SHA256 完全一致；整包从 `v0.378.0` 继承的 15 个 `BepInEx/core`、加载器、Doorstop 与第三方许可文件逐字节一致（[independent.json](independent.json)）。

## Gitea 发布与上传后下载重验

- tag `v0.383.0` 绑定随文档提交后的发布 commit，以 `draft=true` / `prerelease=true` 创建 Release 并上传上述两份 ZIP 后，重新从 Gitea 下载两份真实附件再次运行 `Verify` 与 SHA256 对照（见 [download-verify.json](download-verify.json) 与 [publication.json](publication.json)），全部通过后再公开为非草稿 `prerelease=true`。

## 边界

- 本页记录仅覆盖源码构建、原生桥 PE/导出校验、ZIP 包结构/元数据/笔记与上传后下载一致性检查；**未运行游戏、未启动 Unity、未实测 Wwise 音频或真实 Steam 双端/四人联机**。
- `378` 与 `383` 兼容代不同，不能混连；降级须全员恢复旧 DLL、旧桥与升级前恢复资料。
