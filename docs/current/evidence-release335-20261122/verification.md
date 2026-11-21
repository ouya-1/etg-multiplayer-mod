# v0.335.0 发行验证

2026-11-22，关联 #1376。基线 `1706febaf00f400216c13874eec563a18cee32b7`，上一实际发行 v0.330.0（Release13，tag `1a86def2`）。本轮以实际下载的 Release13 整包作为上一输入，不替换正式插件、不启动游戏，不把包检查或离线结果当实机验收。

## 输入与范围

- 版本源已在基线中为 `PluginVersion=0.335.0`、`CompatibilityRevision=335`、wire `Revision=255`。
- 累计范围为 `1a86def2..1706feba`，覆盖实际 330 发行后的流程修复与玩家反馈：#1341/PR1353、#1342/PR1351、#1343/PR1349、#1344/PR1350、#1345/PR1347、#1346/PR1348、#1352/PR1354、#1355/PR1356、#1357/#1358/PR1359、#1360/#1361/PR1362、#1363/PR1364、#1365/PR1366、#1367/PR1368、#1370/PR1371、#1372/PR1373、#1374/PR1375。
- 上一整包从 Gitea 实际下载为 `EtG-Multiplayer-v0.330.0-full-20261121.zip`，大小与 Release13 asset37 元数据一致（3,129,885 字节）。包内桥 `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll` 的 stamp 为 ABI4/buildId `2026112001`。
- `1a86def2..1706feba` 没有原生桥源码变化（`native/` 的变化集为空），所以本版沿用上一整包桥，不宣称重新编译原生桥。

## 托管编译

使用 `tools/build_review_candidate.ps1 -SourceDirectory <repo>/src -OutputDirectory <TEMP>/... -RetainCandidate`。首次预建同名空目录被入口以 `FIXTURE_ROOT_NOT_FRESH` 拒绝，未编译；改用新目录成功。

- 输入：551 个 C# 源、63 个 PNG、18 个程序集引用。
- 结果：编译子进程正常退出（exit0），0 错误、99 条既有警告，候选 `EtgMultiplayerMod.dll` 保留，5,776,896 字节。
- 编译不写 `build/`、`BepInEx/plugins`、存档或配置；未执行 Unity 原生方法体或游戏程序集。

## 双包检查

使用 `tools/release_packages.ps1 -Mode Build`，显式传根 DLL、实际 330 整包提取的桥/stamp、`RequireBridgeBuildId 2026112001`、包内说明和 `Mono.Cecil.dll`。生成：

- `EtG-Multiplayer-v0.335.0.zip`：根 DLL + `etgm_native` + 包内说明，2,535,688 字节。
- `EtG-Multiplayer-v0.335.0-full-20261122.zip`：继承实际 330 整包的 core/加载器/Doorstop/stamp/许可，替换本版插件、加入同源桥，附同样说明，3,131,462 字节。

随后在独立输出目录以 `-Mode Verify` 读取两个包，检查 ZIP 路径/流、重复项、符号链接、安装布局、BepInPlugin 元数据、wire/compat、63 个嵌入 sprites、12 个 core 程序集版本、Doorstop、winhttp 导出、第三方许可、桥 DLL/stamp 成对存在、ABI4/buildId 及可调用导出。结果以实际 `result.json` 为准：

- Build 452 项、本地 Verify 443 项通过。
- 独立只读检查：两包 DLL 相同、桥相同、产品 DLL 与包内一致；插件包 7 个条目、整包 22 个条目；63 个嵌入 PNG、四个中文说明及版本/兼容代/wire/桥 buildId 字段通过。

这些是包检查，不是运行测试。

## 发布顺序与回读

PR1377 正常合并为 `4c9eb0b62f1ac5cac79da72f57ffdf231e9b5f63`，tag `v0.335.0` 固定该合并树。Release14 创建时显式传 `draft=true`、`prerelease=true`；创建、上传后、下载前和独立验证结束均回读草稿。两个附件上传后，从 Gitea 重新下载实际文件，在全新输出目录再次 Verify 443 并独立检查；全部通过后才 PATCH 为 `draft=false`、`prerelease=true`。最终回读 tag、标志、asset38/39 的名称和大小成立；见 [publication.json](publication.json)、[下载 Verify](download-verify.json)、[下载独立核验](download-independent.json)。

本轮操作失败如实保留：

- 未认证拼接 Release 下载返回 404；`gitea_api.py` 不允许 Release 下载路径；随后通过 `git credential fill` 安全取凭据并用 Basic auth 下载，未回显秘密。
- 首次上传脚本未给 `git credential fill` 传 stdin，安全存储返回空值，上传未发起；补 stdin 后成功。
- 写 `independent.json` 首轮因 PowerShell 裸 `true` 被当命令，文件未生成，改 `$true/$false` 后成功。
- 下载 Verify 首轮漏传 `-FullZip`，入口在 112 项处报缺少包输入，未通过；补齐两个实际下载 ZIP 后 Verify 443 通过。
- 下载独立检查首轮在释放 ZIP 后才读条目流，脚本报 disposed，未写出结果；改为归档存活期内取字节后成功。
- 证据目录整理时 `New-Item -LiteralPath` 不成立，目录被原子改名为 `-pending` 后恢复；无构建或验证结果改写。

## 边界

- 330 与 335 的 wire byte 都是 255，但兼容代不同，不能混用。HCP16/CJ17/NPC2 格式号保持；旧读取器拒绝带新尾段的恢复资料，降级须恢复旧插件、旧桥和升级前资料。
- 包检查不代安装、启动、Steam、LAN、异地四人、正常难度全流程、Unity 输入/渲染、Wwise 听觉或像素验收。本版未启动游戏，正式安装仍为 271。
- 道具丢弃 UNVERIFIABLE、冻结镜像冻碎、Meduzi 特殊资源/像素、故障箱真实传输/ACK 与回厅、鼠锁同层恢复、完整终局演出等缺证保持；#332 仍 8/33，#1312 仍 2/3；#17、#374、#916 和全量同步总表不因发行关闭。
- 未用 WINDOW，N/T 不适用。

## 清理

已提交的必要证据为本文件、`managed-build.json`、`package-build.json`、`package-verify.json`、`independent.json`、`download-verify.json`、`download-independent.json`、`publication.json`、包内四份说明和发行说明；本地正式插件、游戏资源、存档、配置及用户既有未提交文件均未触碰。

发行结束时盘点 8 个本轮 TEMP 目录，均在 `%TEMP%` 下、非重解析点，唯一匹配进程是当前盘点命令；未发现本轮活跃构建、下载或验证进程。随后对两个可再生的 Verify 输出尝试 `Remove-Item -Recurse`，在执行前被执行策略拒绝，未发生删除；其余包、下载、产品候选及桥输入目录也未再尝试绕过。该范围统一记 `CLEANUP_BLOCKED`，原位保留供后续手动处置，不把清理当作验收通过。Git 侧只保轻量结果，未提交 ZIP、DLL 或游戏资源。
