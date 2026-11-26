# v0.378.0 发行验证

2026-11-26，关联 #1804。基线 `651eeba97be5f557a09f817bc6ae57d18a6bde75`，上一实际发行 v0.348.0（Release16，tag `d1aa85f8`）。本轮以实际下载的 Release16 整包作为上一输入，不替换正式插件、不启动游戏，不把包检查或离线结果当实机验收。

## 输入与范围

- 版本源已在基线中为 `PluginVersion=0.378.0`、`CompatibilityRevision=378`、wire `Revision=255`。
- 累计范围为 `d1aa85f8..651eeba9`：123 个已合并 PR、206 个 `src` 文件，+35,880/−2,865 行。产品范围见 [RELEASE-v0.378.0.md](../RELEASE-v0.378.0.md)。
- 上一整包从 Gitea 实际下载为 `EtG-Multiplayer-v0.348.0-full-20261124.zip`，3,159,098 字节，与 Release16 asset43 元数据一致。包内桥 260,096 字节，stamp 为 ABI4/buildId `2026112001`。
- 恢复格式在范围内由 HCP16/CJ17 升至 HCP17/CJ18（`4a88cab2`，refs #1583），NPC journal 仍为 NPC2。

## 原生桥重建

- `native/steamnet_bridge` 在范围内有一条产品级修改：`3576f2e1`（refs #1604）让 `EgmNet_ReceiveMessages` 把 `bytesTruncated` 累加进全局接收计数。旧桥不具备该行为。
- 按源文件 `EGMT_BUILD_ID` 注释（"behaviour or reported data changes" 时提升，防旧 DLL 冒充新桥），构建号由 `2026112001` 提升为 `2026112601`；ABI 仍为 4，头文件 `etgm_steamnet_bridge.h` 未变（sha256 `1122995597…b60e17`），SDK 仍为 SteamworksSDK165:013/004。
- 构建入口为仓库现役 `native/steamnet_bridge/build_bridge.ps1`，Release/MSVC 19.44.35230 x64，`/MT` 静态 CRT。本轮宿主机未安装全局 MSVC/SDK，工具链取自上一轮会话留下的私有 TEMP 提取物，只注入子进程环境，未做全局安装。
- 构建结果：`etgm_steamnet_bridge.dll` 260,096 字节，stamp `moduleSha256=e82a66d6…bb9725`；`dumpbin /exports` 27 个未修饰 `EgmNet_*` 导出；PE32+ x64；`/dependents` 与 `/imports` 只有 KERNEL32.dll、VERSION.dll，无 VC/UCRT 动态 CRT 依赖。
- 桥离线验证：`native/steamnet_bridge/tests/run_receive_counter_fixture.ps1` 用真实桥源码与生产 `EgmNet_ReceiveMessages` 执行，候选 54 项 0 失败；`-NegativeControl` 对基线 `ae57c42d` 同样 54 项出现 2 项指定失败。未执行 DLL、probe、游戏或 Steam。结果见 [bridge-counter-fixture.json](bridge-counter-fixture.json)。

## 托管编译

使用现役入口 `tools/build_review_candidate.ps1 -RetainCandidate`，输出到本轮独占 TEMP 目录：

- 输入：642 个 C# 源、63 个 PNG、18 个程序集引用。
- 结果：退出 0、0 诊断、49 条既有警告；候选 `EtgMultiplayerMod.dll` 6,433,280 字节保留。
- 编译不写 `build/`、`BepInEx/plugins`、存档或配置；结果见 [managed-build.json](managed-build.json)。

## 双包检查

使用 `tools/release_packages.ps1 -Mode Build`，显式传根 DLL、本轮重建的桥/stamp、`-RequireBridgeBuildId 2026112601`、包内说明和游戏 `BepInEx/core/Mono.Cecil.dll`。生成：

- `EtG-Multiplayer-v0.378.0.zip`：根 DLL + `etgm_native` + 包内说明。
- `EtG-Multiplayer-v0.378.0-full-20261126.zip`：继承实际 348 整包的 core/加载器/Doorstop/许可，替换本版插件与桥，附同样说明。

Build 458 项通过（[package-build.json](package-build.json)）。在另一独立输出目录以 `-Mode Verify` 读取两个包：检查 ZIP 路径/流、重复项、符号链接、安装布局、BepInPlugin 元数据、wire/compat、63 个嵌入 sprites、12 个 core 程序集版本、Doorstop、winhttp 导出、第三方许可、桥 DLL/stamp 成对存在、ABI4/buildId 及可调用导出。Verify 449 项通过（[package-verify.json](package-verify.json)）。

独立只读检查（不经过上面两个入口，直接读 ZIP，见 [independent.json](independent.json)）：两包 DLL 与编译候选同哈希、桥与构建件同哈希、stamp 内 `buildId/moduleBytes/moduleSha256` 与实际模块一致且与上一版桥不同；插件包 7 个条目、整包 22 个条目；从 348 继承的 15 个 core/加载器/许可文件逐一同哈希；整包相对上一版无增删文件；四个中文说明的版本/兼容代/wire 字段通过。17 项检查全部成立。

这些是包检查，不是运行测试。

## 发布顺序与回读

发行文档先合入 main（PR #1805，合并点 `122ffb8c`），tag `v0.378.0` 固定 `122ffb8c50a71173452ff096182e814b866e034e`。

Release17 创建时显式传 `draft=true`、`prerelease=true`，创建后回读仍是草稿；随后上传两个附件（asset44 插件包 2,783,293 字节、asset45 整包 3,379,067 字节），再次回读仍是草稿。

接着从 Gitea 重新下载两个实际附件到新目录：本地 Verify 449 项通过（[download-verify.json](download-verify.json)），独立只读 17 项检查确认下载件与构建件 DLL/桥同哈希、条目数与继承文件一致（[download-independent.json](download-independent.json)）。全部通过后才 PATCH 为 `draft=false`、`prerelease=true`；最终回读为 Release17、tag 指向 `122ffb8c`、两个附件名称与大小成立（[publication.json](publication.json)）。

本轮操作失败与偏差如实保留：首次调用接收计数夹具时用了自建输出目录，被 `New-OfflineFixture` 的命名/新建规则拒绝，未产生夹具目录；改用工具默认的全新 TEMP 目录后通过。桥构建第一次用了已存在的输出目录，被 `build_bridge.ps1` 的 "OutputDirectory must be new" 拒绝，未产生输出；换新目录后重编。第二次构建前已提升 `EGMT_BUILD_ID`，因此重编才得到 `2026112601`。宿主无全局 MSVC/SDK，工具链取自上一轮私有 TEMP 提取物。

## 边界

- 348 与 378 的 wire byte 都是 255，但兼容代不同，不能混用；降级须全员恢复旧插件、旧桥和升级前恢复资料。
- 恢复格式 HCP17/CJ18：旧读取器拒绝带新尾段的资料。本轮只检查格式方向，不等于做过跨版本整局恢复实机验收。
- 包检查不代安装、启动、Steam、LAN、异地四人、正常难度全流程、Unity 输入/渲染、Wwise 听觉或像素验收。本版未启动游戏，正式安装仍为 271。
- 本版包含的功能票全部为源码合入、离线通过、实机未验；#332 仍 8/33，#23 仍 0/0。总表 #4/#14/#15/#374/#916 等不因发行关闭。
- 未用 WINDOW，N/T 不适用。

## 清理

本轮输出集中在独占目录 `%TEMP%\etgm-release378-20261126`，另有夹具自建的 `%TEMP%\etgm-receive-counters-*` 两批。收尾时删除本轮生成的编译候选、双包、桥构建中间物与夹具 scratch，只保留本页提交的轻量 JSON 与说明。Git 侧未提交 ZIP、DLL 或游戏资源。上一轮遗留的私有 MSVC/SDK 与桥构建目录不属于本轮所有权，未删除。
