# v0.336.0 发行验证

2026-11-23，关联 #1408。基线 `0866f78040821c5a9d64b4d2c1ab21d2b0f589bc`，上一实际发行 v0.335.0（Release14，tag `4c9eb0b6`）。本轮以实际下载的 Release14 整包作为上一输入，不替换正式插件、不启动游戏，不把包检查或离线结果当实机验收。

## 输入与范围

- 版本源已在基线中为 `PluginVersion=0.336.0`、`CompatibilityRevision=336`、wire `Revision=255`。
- 累计范围为 `4c9eb0b6..0866f780`，覆盖实际 335 发行后的 #1387/PR1388、#1389/PR1391、#1392/PR1393、#1394/PR1395、#1396/PR1397，以及 #1406/PR1407。
- 上一整包从 Gitea 实际下载为 `EtG-Multiplayer-v0.335.0-full-20261122.zip`，大小与 Release14 asset39 元数据一致（3,131,462 字节）。包内桥为 260,096 字节，stamp 为 ABI4/buildId `2026112001`。
- `v0.335.0..0866f780` 没有原生桥源码变化（`native/` 的变化集为空），所以本版沿用上一整包桥，不宣称重新编译原生桥。

## 托管编译

`tools/build_review_candidate.ps1` 把游戏引用解析为工作树的父目录 `EtG_Data/Managed` 与 `BepInEx/core`。本次发行工作树并不位于游戏根下，直接运行因 `REFERENCE_MISSING` 停止；未改产品源码。为不修改入口路径规则，使用一个新 TEMP 薄包装目录，放入 `multiplayer_mod` 的副本和从游戏目录复制的 Managed/core 只读引用，然后运行同一入口：

- 输入：551 个 C# 源、63 个 PNG、18 个程序集引用。
- 结果：编译子进程正常退出（exit0），0 错误、101 条既有警告，候选 `EtgMultiplayerMod.dll` 保留，5,781,504 字节。
- 编译不写 `build/`、`BepInEx/plugins`、存档或配置；未执行 Unity 原生方法体或游戏程序集。

## 双包检查

使用 `tools/release_packages.ps1 -Mode Build`，显式传根 DLL、实际 335 整包提取的桥/stamp、`RequireBridgeBuildId 2026112001`、包内说明和游戏 `BepInEx/core/Mono.Cecil.dll`。生成：

- `EtG-Multiplayer-v0.336.0.zip`：根 DLL + `etgm_native` + 包内说明，2,537,976 字节。
- `EtG-Multiplayer-v0.336.0-full-20261123.zip`：继承实际 335 整包的 core/加载器/Doorstop/stamp/许可，替换本版插件、加入同源桥，附同样说明，3,133,750 字节。

首次 Build 的 BUILD-INFO 误取复制树中的“待回填”旧值；发现后修正复制树并重建，不沿用首包。重建后在独立输出目录以 `-Mode Verify` 读取两个包，检查 ZIP 路径/流、重复项、符号链接、安装布局、BepInPlugin 元数据、wire/compat、63 个嵌入 sprites、12 个 core 程序集版本、Doorstop、winhttp 导出、第三方许可、桥 DLL/stamp 成对存在、ABI4/buildId 及可调用导出。结果以实际 `result.json` 为准：

- Build 452 项、本地 Verify 443 项通过。
- 独立只读检查：两包 DLL 相同、桥相同、产品 DLL 与包内一致；插件包 7 个条目、整包 22 个条目；63 个嵌入 PNG、四个中文说明及版本/兼容代/wire/桥 buildId 字段通过，见 [independent.json](independent.json)。

这些是包检查，不是运行测试。

## 发布顺序与回读

PR1409 正常合并为 `64575cb0bc8c54355de32046c1d4208c698199f5`，tag `v0.336.0` 固定该合并树。Release15 创建时显式传 `draft=true`、`prerelease=true`；创建后、两次上传后、下载前和独立验证结束均回读草稿。两个附件上传后，从 Gitea 重新下载实际文件到新目录，再次 Verify 443 并独立检查；全部通过后才 PATCH 为 `draft=false`、`prerelease=true`。最终回读 tag、标志、asset40/41 的名称和大小成立；见 [publication.json](publication.json)、[下载 Verify](download-verify.json)、[下载独立核验](download-independent.json)。

本轮操作失败如实保留：

- 首次打包读取的 BUILD-INFO 仍是旧复制树的“待回填”，包内检查发现后修正复制树并重建，不沿用首包。
- `gitea_api.ps1 -UploadFile` 使用 `token` 认证头，本机存储凭据并非 token，上传返回凭据无效；未上传成功。随后使用 Python 内置 `http.client` 的 Basic auth 小型附件工具，多段上传因请求体处理返回 404；项目内 PowerShell `Invoke-WebRequest -Form` 以同一安全凭据上传两个 ZIP，返回 HTTP 201。
- 临时 JSON 删除和部分 TEMP 清理被执行策略拒绝；未绕过。

## 边界

- 335 与 336 的 wire byte 都是 255，但兼容代不同，不能混用。HCP16/CJ17/NPC2 格式号保持；旧读取器拒绝带新尾段的恢复资料，降级须恢复旧插件、旧桥和升级前资料。
- 包检查不代安装、启动、Steam、LAN、异地四人、正常难度全流程、Unity 输入/渲染、Wwise 听觉或像素验收。本版未启动游戏，正式安装仍为 271。
- #1387/#1389/#1392/#1394/#1396 各 3/4，#1406 2/2，均为源码合入、实机未验；全量敌人同步审查继续。#332 仍 8/33，#1312 仍 2/3；#17、#374、#916 和全量同步总表不因发行关闭。
- 未用 WINDOW，N/T 不适用。

## 清理

已移除项目内 `release-upload-336/` 的两个上传副本。TEMP 中保留实际下载的 335 整包、薄包装副本、编译候选、双包、下载件和 Verify 结果；检查时未发现本轮活跃构建/验证进程。TEMP 的最终删除与部分临时 JSON 删除被执行策略拒绝，记为 `CLEANUP_BLOCKED`，未以其它方式绕过。Git 侧只保轻量结果，未提交 ZIP、DLL 或游戏资源。主工作区他人未提交文件未触碰。
