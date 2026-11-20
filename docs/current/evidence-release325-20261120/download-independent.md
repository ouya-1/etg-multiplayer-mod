# Release12 实际上传附件第二次独立核验

2026-11-20，关联 #1285。限定 PASS：公开前要求的实际上传后下载件独核完成；未发布、未改 Issue 或源码。

通过项目 tools/gitea_api.py 的用户级安全凭据访问 Release12，直接从 Gitea 的 asset34 插件附件与 asset35 整包附件下载至本独核者的新 TEMP 子目录。两个 HTTP GET 均为 200；没有使用主控的 etgm-release325-downloaded 副本或本地构建 ZIP 代替远端附件。下载过程和地址见 downloads.json。

## 远端状态

下载前、下载后、核验结束后均回读 Release12：draft=true、prerelease=true，附件为 asset34 / EtG-Multiplayer-v0.325.0.zip 和 asset35 / EtG-Multiplayer-v0.325.0-full-20261120.zip。tag v0.325.0 指向 4a4f1411831660a67cff406ff0423ffa9a84c913。最后回读为 2026-11-20T04:06:41.9059431Z，仍为草稿。见 release-before-download.json、release-after-download.json、release-after-verification.json。本独核记录仅证明这些观测点，不替代主控此前 POST/上传前状态记录。

## 实际下载件

PowerShell 7、NoProfile 调用发行树 tools/release_packages.ps1 Verify，Version=0.325.0、Compat=325、RequireBridgeBuildId=2026112001；PreviousFullZip 使用独立下载的 Release11/asset33，Cecil 使用游戏 BepInEx/core/Mono.Cecil.dll。退出0，443项通过，详见 verify/result.json 和 verify-console.txt。所用工具与发布 tag 的同名源码无差异。

两包均为 0.325.0 / compat325 / wire255，63项精灵资源；整包12个core。实际ZIP安装布局和README对应：升级包根DLL及etgm_native一起进入BepInEx/plugins，整包解压至游戏根。

分别读取两个下载ZIP的实际桥与stamp，并执行PE静态解析、dumpbin导出/导入/反汇编：

- 两桥为x64 PE32+，27个本地可执行、非转发导出；普通导入仅KERNEL32.dll和VERSION.dll，延迟导入为空，无额外VC动态运行库依赖。
- GetAbiLayout实际指令写ABI=4、buildId=0x78C40401（2026112001），GetDtoLayout另行确认同值。与两包stamp一致，见disassembly-verdict.json和各包反汇编。
- 五个stamp字段均唯一且完整。moduleBytes匹配包内桥长度，moduleSha256仅核格式有效，不计算或对照摘要；sdkHeaderId为SteamworksSDK165:013/004。
- 整包THIRD-PARTY-LICENSES.txt完整正文与上一实际整包在忽略空白后相同，MIT及CC0内容保留。两包BUILD-INFO含Microsoft Visual C++静态CRT来源和许可入口；无Steam SDK再分发物。

结构化证据见zip-static.json，各包目录保留导出/导入/依赖/PE头、反汇编、说明和许可证文本。没有按字节或摘要认证包身份，没有将静核记为运行测试。

## 边界与清理

未执行桥/游戏/Steam，未部署，未调用历史产品fixture，未用WINDOW。公开操作仍由主控完成；本次只执行GET及本地核验。

核验结束后，先核实四个新生成文件的绝对路径、祖先/重解析点、所有权、本轮来源、活跃进程及依赖，再独占只读打开检查占用；随后只删除本轮两个下载ZIP和两份提取桥DLL。保留最小文本/JSON证据及脚本；远端附件未修改，主控副本未触碰。此前synthetic清理BLOCKED保持，未重试旧拒绝。早先只读路径盘点命令有一次PowerShell语法错误，修正后完成检查，未影响下载或核验结果。
