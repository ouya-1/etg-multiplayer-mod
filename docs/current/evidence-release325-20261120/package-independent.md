# v0.325.0 本地实际双包独立核验

2026-11-20，关联 #1285。限定 PASS，适用于本轮提供的本地两包；尚未上传，实际上传下载件独核未执行，不宣称发行完成。

候选发行树 HEAD 为 abd05a29。输入为 `%TEMP%/etgm-release325-packages/EtG-Multiplayer-v0.325.0.zip` 和 `EtG-Multiplayer-v0.325.0-full-20261120.zip`；上一整包使用本独核者此前从 Release11/asset33 实际下载的 321 整包。没有读取构建者 native-release-evidence.md 作为通过依据。

## 命令执行

使用 PowerShell 7、NoProfile 独立调用发行树 `tools/release_packages.ps1 -Mode Verify -Version 0.325.0 -Compat 325 -RequireBridgeBuildId 2026112001`，Cecil 为游戏 BepInEx/core/Mono.Cecil.dll。退出 0，443 项通过，详见 `verify/result.json` 与 `verify-console.txt`。Build452 是构建者结果，本报告不将其记为独立执行。

两包插件均为 0.325.0、compat325、wire255，含 63 项精灵资源；整包有 12 个 core。插件包根目录 EtgMultiplayerMod.dll 与 etgm_native/ 应一起复制到 BepInEx/plugins/；整包解压到游戏根。实际 ZIP 路径与 README 安装说明一致。

## 实际桥与 stamp

分别从两个实际 ZIP 提取桥，用独立 Python PE 解析器和 dumpbin 读取；没有加载或执行桥。

- 两份桥均为 x64 PE32+。27 个必需导出全部存在，全部落在 .text 可执行节且不属于导出转发区；dumpbin 导出表交叉核对成立。
- 普通导入仅 KERNEL32.dll、VERSION.dll，延迟导入目录为空；未发现额外 VC 动态运行库依赖。不据此宣称 Steam 动态绑定或运行可用。
- 两包 EgmNet_GetAbiLayout 的实际代码在 VA 0x180004B8F 写 `[rcx+4]=4`，在 0x180004B96 写 `[rcx+8]=0x78C40401`。按声明的字段偏移分别为 ABI、buildId；0x78C40401 为十进制 2026112001。
- EgmNet_GetDtoLayout 另在 VA 0x1800059A9 写 `[r9+8]=4`，在 0x1800059B1 写 `[r9+0xC]=0x78C40401`；与两包 stamp 的 ABI4/buildId2026112001 一致。反汇编语义结论见 `disassembly-verdict.json` 及各包的具名反汇编文本。
- 两包 stamp 均含唯一的 buildId、abiVersion、moduleBytes、moduleSha256、sdkHeaderId 五字段。moduleBytes 为正并等于相应包内桥长度，moduleSha256 为有效 64 位十六进制文本，sdkHeaderId 为 SteamworksSDK165:013/004。没有计算、对照或输出摘要值，不认证字节身份。
- 发行树构建脚本仍从本次同一 DLL 生成运行时 moduleBytes/moduleSha256。另以 Cecil 直接读取两包托管 DLL 的 IL：五字段解析、加载前长度/摘要检查和加载后 buildId 比较保留。没有执行这些产品方法，因此不能把本结论表述为运行时摘要核验或加载通过。

相关结构化证据为 `zip-static.json`、`packaged-loader-contract.json`，原始 PE 导出/导入/依赖/头与 loader IL 在 `plugin/`、`full/`。

## 许可证与说明

整包 THIRD-PARTY-LICENSES.txt 与实际下载的 321 整包许可全文在忽略空白后内容一致，保留 BepInEx、Harmony、HarmonyX、Mono.Cecil、MonoMod 的完整 MIT 条款及 UnityDoorstop CC0 正文。该检查是许可文本内容保留检查，不是二进制身份清单。

插件包没有重新分发上述整包组件；桥为项目自有源码，包中没有 Steam SDK 头、SDK redistributable 或额外 VC DLL。两包 BUILD-INFO 均注明 Microsoft Visual C++ 静态 CRT 来源及微软分发条款入口。按本轮包内容范围，没有发现新增第三方许可文本缺失；不代表对发行者工具链授权资格另作法律认证。

## 边界与清理

本轮只写自有 TEMP，未改源码或 Issue，未部署、未启动 Unity/Steam，未加载桥或执行历史产品 fixture，未用 WINDOW。尚须在真实上传后重新下载两个附件并独立核验。

核验结束后，仅删除本轮从两个 ZIP 提取的两份桥 DLL；已检查绝对路径范围、祖先及子文件无重解析点、所有权、本轮来源、无活跃消费者，并独占只读打开确认无占用。清理前检查见 `cleanup-precheck.json`。检查均在清理前完成，未将删除后的未运行检查计为通过。输入 ZIP 与轻量证据保留用于后续上传下载核验；此前 synthetic/ 清理拒绝保持 BLOCKED，未重试或触碰旧目录。
