# v0.348.0 发行验证

2026-11-24，关联 #1516。基线 `e5b97f9d42f35857e2da8e21a3602c762f758d29`，上一实际发行 v0.336.0（Release15，tag `64575cb0`）。本轮以实际下载的 Release15 整包作为上一输入，不替换正式插件、不启动游戏，不把包检查或离线结果当实机验收。

## 输入与范围

- 版本源已在基线中为 `PluginVersion=0.348.0`、`CompatibilityRevision=348`、wire `Revision=255`。
- 累计范围为 `64575cb0..e5b97f9d`：47 个 first-parent 合并（含 PR #1411 整合批次），76 个 `src` 文件 +3,923/−1,052 行。产品票范围见 [RELEASE-v0.348.0.md](../RELEASE-v0.348.0.md)。
- 上一整包从 Gitea 实际下载为 `EtG-Multiplayer-v0.336.0-full-20261123.zip`，3,133,750 字节，与 Release15 asset41 元数据一致。包内桥 260,096 字节，stamp 为 ABI4/buildId `2026112001`。
- `64575cb0..HEAD` 的 `native/` 变化集为空，所以本版沿用上一整包桥，不宣称重新编译原生桥。

## 托管编译

使用现役入口 `tools/build_review_candidate.ps1 -RetainCandidate`，输出到本轮独占 TEMP 目录（工作树位于游戏根下，引用直接解析到 `EtG_Data/Managed` 与 `BepInEx/core`，无需上版的薄包装）：

- 输入：564 个 C# 源、63 个 PNG、18 个程序集引用。
- 结果：`PASS stage=compiled`，0 错误、50 条既有警告；候选 `EtgMultiplayerMod.dll` 5,837,824 字节保留。
- 编译不写 `build/`、`BepInEx/plugins`、存档或配置；结果见 [managed-build.json](managed-build.json)。

## 双包检查

使用 `tools/release_packages.ps1 -Mode Build`，显式传根 DLL、实际 336 整包提取的桥/stamp、`RequireBridgeBuildId 2026112001`、包内说明和游戏 `BepInEx/core/Mono.Cecil.dll`。生成：

- `EtG-Multiplayer-v0.348.0.zip`：根 DLL + `etgm_native` + 包内说明，2,563,324 字节。
- `EtG-Multiplayer-v0.348.0-full-20261124.zip`：继承实际 336 整包的 core/加载器/Doorstop/stamp/许可，替换本版插件、加入同源桥，附同样说明，3,159,098 字节。

Build 452 项通过（[package-build.json](package-build.json)）。在另一独立输出目录以 `-Mode Verify` 读取两个包：检查 ZIP 路径/流、重复项、符号链接、安装布局、BepInPlugin 元数据、wire/compat、63 个嵌入 sprites、12 个 core 程序集版本、Doorstop、winhttp 导出、第三方许可、桥 DLL/stamp 成对存在、ABI4/buildId 及可调用导出。Verify 443 项通过（[package-verify.json](package-verify.json)）。

独立只读检查（不经过上面两个入口，直接读 ZIP）：两包 DLL 相同且等于编译候选、桥相同；插件包 7 个条目、整包 22 个条目；产品 DLL 5,837,824 字节、桥 260,096 字节；四个中文说明与版本/兼容代/wire/桥 buildId 字段通过，见 [independent.json](independent.json)。

这些是包检查，不是运行测试。

## 发布顺序与回读

发行文档先合入 main（`c00106b5`、`a484cf23`、`fb8b8d34`、`700e53bc`、`d1aa85f8`），tag `v0.348.0` 固定 `d1aa85f8c5a2c7ba4ffdfc16b7130722470c490a`。Release16 创建时显式传 `draft=true`、`prerelease=true`；创建后回读到草稿，上传两个附件（asset42 插件包 2,563,324 字节、asset43 整包 3,159,098 字节）后再回读，仍是草稿。

随后从 Gitea 重新下载两个实际附件到新目录：本地 Verify 443 通过（[download-verify.json](download-verify.json)），独立只读检查确认下载件与构建件 DLL 相同、两包 DLL/桥同源、说明字段一致（[download-independent.json](download-independent.json)）。全部通过后才 PATCH 为 `draft=false`、`prerelease=true`；最终回读 tag 指向 `d1aa85f8`、Release16 为 `draft=false/prerelease=true`、两个附件名称与大小成立。

本轮操作失败如实保留：`build_review_candidate.ps1` 与 `release_packages.ps1` 都要求全新输出目录，首次调用因预先建好目录被 `FIXTURE_ROOT_NOT_FRESH` / `New-Item` 拒绝，未产生输出；删除该空目录后重跑通过。上传按上版经验直接使用 PowerShell `Invoke-WebRequest -Form` 与同一安全凭据，两个附件均返回 HTTP 201，未再走会失败的 token 认证头。

## 边界

- 336 与 348 的 wire byte 都是 255，但兼容代不同，不能混用。HCP16/CJ17/NPC2 格式号与 336 相同；旧读取器拒绝带新尾段的恢复资料，降级须恢复旧插件、旧桥和升级前资料。
- 包检查不代安装、启动、Steam、LAN、异地四人、正常难度全流程、Unity 输入/渲染、Wwise 听觉或像素验收。本版未启动游戏，正式安装仍为 271。
- 本版包含的功能票全部为源码合入、离线通过、实机未验；#332 仍 8/33，#23 仍 0/0。总表 #4/#15/#17/#374/#916 不因发行关闭。
- 未用 WINDOW，N/T 不适用。

## 清理

本轮输出集中在独占目录 `%TEMP%\etgm-release348-20261124`：实际下载的 336 整包、提取的桥/stamp、编译候选、双包、上传后下载件与各次 Verify/独立检查结果。检查结束时未发现本轮活跃的构建/验证进程；这些副本在收尾时删除，只保留本页提交的轻量 JSON 与说明。Git 侧未提交 ZIP、DLL 或游戏资源。
