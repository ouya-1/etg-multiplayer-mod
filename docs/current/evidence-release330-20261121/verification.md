# v0.330.0 发行验证

2026-11-21，关联 #1339。基线 `420155a2b45ad77950ad9c30dfc971b26654190d`，上一实际发行 v0.325.0（Release12，tag `4a4f1411`）。本轮以实际下载的 Release12 整包作为上一输入，不替换正式插件、不启动游戏，不把包检查或离线结果当实机验收。发行说明按用户要求采用 ELI5 写法。

## 输入与范围

- 版本源已在基线中为 `PluginVersion=0.330.0`、`CompatibilityRevision=330`、wire `Revision=255`。
- 累计范围覆盖 v0.325.0 到 v0.330.0：敌怪动画/状态三轮（PR1298/1309/1321，compat326/327/328）、近战第一批（PR1328，compat329）、近战第二批（PR1337，compat330）及真实 `PlayerController.Start` ActorName 的 Boss 倍率补修（PR1338）。
- 上一整包从 Gitea 实际下载为 `EtG-Multiplayer-v0.325.0-full-20261120.zip`，大小与 Release12 asset35 元数据一致（3,121,015 字节）。包内桥 `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll` 为 260,096 字节，stamp 为 ABI4/buildId2026112001。
- `4a4f1411..420155a2` 没有原生桥源码变化（`native/`、`*.c`、`*.cpp`、`*.h` 的变化集为空），所以本版沿用上一整包桥，不宣称重新编译原生桥。

## 托管编译

使用 `tools/build_review_candidate.ps1 -SourceDirectory <repo>/src -OutputDirectory <TEMP>/managed-build-r1 -RetainCandidate`。首次预建同名空目录被入口以 `FIXTURE_ROOT_NOT_FRESH` 拒绝，未编译；改用新目录成功。

- 输入：548 个 C# 源、63 个 PNG、18 个程序集引用。
- 结果：编译子进程正常退出（exit0），0 错误、100 条既有警告，候选 `EtgMultiplayerMod.dll` 保留。
- 编译不写 `build/`、`BepInEx/plugins`、存档或配置；未执行 Unity 原生方法体或游戏程序集。

## 双包检查

使用 `tools/release_packages.ps1 -Mode Build`，显式传根 DLL、上一整包提取的桥/stamp、`RequireBridgeBuildId 2026112001`、ELI5 包内说明和 `Mono.Cecil.dll`。生成：

- `EtG-Multiplayer-v0.330.0.zip`：根 DLL + `etgm_native` + 包内说明。
- `EtG-Multiplayer-v0.330.0-full-20261121.zip`：继承实际 325 整包的 core/加载器/Doorstop/stamp/许可，替换本版插件和桥，附同样说明。

随后由同一工具在独立输出目录以 `-Mode Verify` 读取两个包，检查 ZIP 路径/流、重复项、符号链接、安装布局、BepInPlugin 元数据、wire/compat、63 个嵌入 sprites、12 个 core 程序集版本、Doorstop、winhttp 导出、第三方许可、桥 DLL/stamp 成对存在、ABI4/buildId 及 27 个可调用导出。结果以实际 `result.json` 为准，不固定条目数。Build 452 项、独立 Verify 443 项通过；这只是包检查，不是运行测试。

## 发布顺序与回读

PR1340正常合并为`1a86def2`，tag `v0.330.0`固定该合并树。Release13创建请求显式`draft=true`、`prerelease=true`；创建、上传前、下载前和独立验证结束均回读草稿。两个附件上传后，从Gitea重新下载实际文件，在全新输出目录再次Verify443通过；独立只读检查核实两包63个嵌入PNG、桥ABI4/buildId2026112001、四个说明字段及7/22个条目。全部通过后才PATCH为`draft=false`、`prerelease=true`。最终回读tag、标志、asset36/37名称和大小成立；见[publication.json](publication.json)、[下载Verify](download-verify.json)、[下载独立核验](download-independent.json)。

## 边界

- 包检查不代安装、启动、Steam、LAN、异地四人、正常难度全流程、Unity 输入/渲染、Wwise 听觉或像素验收。
- 近战与敌怪修复的限定离线结果保留在各自专题；旧失败、partial、UNVERIFIABLE 和清理 BLOCKED 不改写。
- 65 远端刀圈、539 满星尸体转换、完整原生 Owner/Agunim 反射生命周期仍开放；#332、#17、#374、#916 和全量同步总表不因发行关闭。
- 本版不是正式部署；正式安装仍为 271。未用 WINDOW，N/T 不适用。

## 清理

已提交的必要证据为 `managed-build.json`、`package-build.json`、`package-verify.json`、`download-verify.json`、`download-independent.json`、`publication.json`、包内四份说明和本页；本地正式插件、游戏资源、存档、配置及用户既有未提交文件均未触碰。

本轮临时目录为 `%TEMP%/etgm-release330-20261121`。盘点确认根不在重解析点、无本轮活跃进程后，尝试清理可再生成的下载包/解压目录/候选DLL/旧Build-Verify目录和临时脚本；组合删除、显式路径列表删除及单文件删除均在 CreateProcess 前被执行策略拒绝，均未发生删除。该范围记 `CLEANUP_BLOCKED`，不重试、不绕过；临时目录原位保留，供后续手动处置。Git 侧只保轻量结果，未提交 ZIP 或程序集。
