# v0.325.0 原生桥构建交付

- Issue #1285；基线 b525e976，提交 ec2ca86e27765cb33101e3b4fe01ea04c766a50e，分支 release/325-native。未推送。
- 工作树 C:/Users/admin/AppData/Local/Temp/etgm-release325-native-worktree；源码实际来自 native/steamnet_bridge/src，含已合入 PR1284 的原生改动。
- DLL：本目录 etgm_steamnet_bridge.dll；运行时 stamp：etgm_steamnet_bridge.dll.build.txt。
- ABI 4，buildId 2026112001，sdkHeaderId SteamworksSDK165:013/004。
- 实际编译器 MSVC 19.44.35230 x64；工具目录标签 14.44.35207；官方包版本 Compilers 14.44.35230、CRT.Headers 14.44.35220、CRT.x64.Desktop/Store 14.44.35226。Windows SDK 10.0.26100.0（发行包 10.0.26100.18）。
- 官方微软 manifest 来自 https://aka.ms/vs/17/release/channel；只解包到本轮 TEMP/msvc 与 TEMP/winsdk。Windows SDK 先采用 msiexec /a 管理解包；后续组合命令被自动审批以 blocked by policy 拒绝，未重试安装器命令，缺失共享头使用 expand.exe 普通 CAB 解包与 MSI 表只读路径映射完成。
- Steam SDK 为公共镜像 rlabrecque/SteamworksSDK 的 v1.65 提交 90130b9126ed2e8e2cfdc25005b44ba6b0ab6f52 的 public/steam 44 个真实头文件，独立下载至 ../sdk165/steam。README 标 v1.65，2026-07-23；Sockets013/Utils004 与源码标签一致。本次不使用旧 stub fixture 的目录作为 SDK 来源。
- MSVC Release /MT /O2 /EHsc；编译 0 错、2 条 SDK 非当前代码页字符 C4819 警告，链接成功。命令与输出见 build.log、link.log、compiler-version.log。
- PE x64 / PE32+；27 个 EgmNet 导出全部未修饰、可执行、非转发。dumpbin 采用 ordinal/hint/RVA/name 完整行匹配并核退出码，删除错误的 pe_exports.py 文本备用。额外用现有 PE parser 返回对象核实 exec/forwarder，见 pe-parser-check.log。
- 全部静态导入：KERNEL32.dll、VERSION.dll；延迟导入目录 RVA/size 均 0。无 VC redistributable、动态 UCRT、LLVM-MinGW runtime 或 Steam DLL 静态导入。Steam 接口仍由产品在游戏内借用既有运行时，本轮未加载游戏、Steam 或桥。
- EgmNet_GetAbiLayout RVA 0x4B60；反汇编 0x180004B96 将 0x78C40401（2026112001）写入 [rcx+8]。见 abi-disassembly.log；未执行 DLL。
- 保留 loader 所需 moduleBytes/moduleSha256 运行时字段；不生成审计哈希清单、不输出摘要值、不将其作为发行验收。源码 SDK_HEADERS.sha256 构建门已移除。
- -Clean 立即拒绝，不删除目录；OutputDirectory 必须全新。默认保留 probe 构建（run_probe_host.py 消费），发行使用 -SkipProbe；没有编译或运行 probe。PowerShell 语法、Clean 拒绝及既有输出拒绝见 entry-checks.log。
- 旧 SDK 哈希门、不安全递归 Clean、导出备用误报均如实登记后修复。LLVM-MinGW 默认 ABI 与微软回调 ABI 不等价，微软 ABI 试编仅产出对象且链接未完成，未作为发行产物；最终完全使用 MSVC。
- 本轮不重跑既有159项产品 fixture，不做实机、不部署。未用 WINDOW；N/T 不适用。独立发行审核由主发行工作者另行完成，本记录为构建执行者证据。
- 清理 BLOCKED：本轮拟删除下载压缩包、CAB 解包副本、旧 release 输出、obj/import library、全量反汇编、试编对象与 API 临时正文；检查绝对路径/祖先/所有权/活跃消费者后清理的整条命令被自动审批拒绝，仅返回 blocked by policy。没有执行删除、没有重试或改道，所有文件原位保留。当前 DLL/stamp、MSVC/Windows SDK/Steam SDK 为发行与复现输入，工作树供 cherry-pick 保留。先前受拒工具目录未触碰。

## 复现命令

在 PowerShell 7 -NoProfile、上述工作树中执行。fresh-output 替换为新的未存在路径；环境变量仅对该进程有效。

```powershell
$buildRoot = 'C:/Users/admin/AppData/Local/Temp/etgm-release325-native-406b40075f674b3c8683ec25aac423be'
$msvcRoot = "$buildRoot/msvc/VC/Tools/MSVC/14.44.35207"
$sdkRoot = "$buildRoot/winsdk/Windows Kits/10"
$env:INCLUDE = "$msvcRoot/include;$sdkRoot/Include/10.0.26100.0/ucrt;$sdkRoot/Include/10.0.26100.0/shared;$sdkRoot/Include/10.0.26100.0/um"
$env:LIB = "$msvcRoot/lib/x64;$sdkRoot/Lib/10.0.26100.0/ucrt/x64;$sdkRoot/Lib/10.0.26100.0/um/x64"
& ./native/steamnet_bridge/build_bridge.ps1 -Configuration Release -OutputDirectory "$buildRoot/fresh-output" -SdkDirectory "$buildRoot/sdk165/steam" -Compiler "$msvcRoot/bin/Hostx64/x64/cl.exe" -SkipProbe
```
