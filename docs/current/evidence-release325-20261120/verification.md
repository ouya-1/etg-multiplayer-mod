# v0.325.0 发行验证

2026-11-20，关联#1285。上一实际发行v0.321.0（Release11，asset33整包），本轮以main `b525e976`为产品基线；采用隔离worktree，保留主工作区既有未提交修改。

已重新完整编译当前托管产品：544源、63PNG、18引用，0错误、102条既有警告。构建入口为主仓 `tools/build_review_candidate.ps1 -SourceDirectory <发行树>/src -RetainCandidate`，输出 `%TEMP%/etgm-release325-managed`，未触正式插件。编译scratch按入口成功清理。

当前原生桥从PR1284源码及更新的buildId重编：MSVC19.44.35230 x64 /MT、真实SteamworksSDK v1.65 Sockets013/Utils004，0错2条SDK字符编码警告；27个非转发可执行导出，普通导入仅KERNEL32.dll/VERSION.dll、延迟导入为空。静态反汇编确认2026112001，未执行DLL。工具链只解包到自有TEMP，未全局安装；SDK管理解包组合命令拒绝保留，后续采用普通CAB内容提取；最终构建及此前LLVM试编失败见[native-build.md](native-build.md)。

实际依赖取Release11/asset33。最终双包Build452、本地与独立Verify各443通过，含当前托管产品和新桥，所有ZIP流可读、安装布局/资源/依赖及中文说明符合工具检查。独立者另从两包提取桥检查27个非转发可执行导出、普通及延迟导入，并反汇编ABI4/buildId2026112001；包内托管IL与stamp五字段保既有加载契约，未执行loader或对照哈希。许可证完整正文保留。详见[本地独核](package-independent.md)。发行包路径 `%TEMP%/etgm-release325-packages`。

PR1286已合入main，tag `v0.325.0`固定在合入点`4a4f1411831660a67cff406ff0423ffa9a84c913`。Release12创建显式传draft=true/prerelease=true；POST返回、立即GET、每次上传前及下载前回读均为草稿。插件asset34、整包asset35均已上传；主控和独立者分别从Gitea重新下载实际两个附件，各Verify443项通过。独立者再次核PE、ABI/buildId和许可，下载前后及核验结束均回读草稿，详见[下载独核](download-independent.md)。随后PATCH公开，最终draft=false/prerelease=true、tag及两个附件回读成立，见publication.json。本次观测顺序满足先草稿检查后公开，旧版本偏差不变。

独立累计审查核对8个产品PR及#1159独立修复，补正HCP15→16无法直接续用、CJ17/NPC2新尾段的兼容方向、Goop旧结果是48项中3失败，以及具名旧FAIL和功能缺口。升级README明确DLL与桥一起复制、整包覆盖同名Doorstop配置。内容静核不代产品验收。

包入口新增成对桥输入与`RequireBridgeBuildId=2026112001`。独立执行26个合成用例全部通过：4成功路径、22预期拒绝路径；输出见package-tool-independent.json。使用合成托管元数据与PE表，不执行产品，不证明实际桥。ABI/buildId先按stamp核验，实际PE及运行字段另核。

新旧入口差异：旧原生构建要求SDK_HEADERS哈希门，按当前规则不能直接沿用，记录为退役入口阻断；本PR正常修改该入口。现有loader仍要求moduleBytes/moduleSha256等运行stamp字段，保留既有生成契约，不新增发行hash清单或身份比对。旧备用PE检查仅匹配名字，可能把NOT EXPORTED当成功，纳入入口修复。

本轮独立累计审查与包核验分开；不重复已结束的产品回归、不做实机。未使用WINDOW，N/T不适用。旧321发行#1256保持3/4、S3未勾，旧发布偏差、旧FAIL与清理拒绝保留；本次发行不能将历史未验改成通过。

清理：包工具实现者的TEMP合成夹具因所有权不匹配未删；独立合成夹具及原生工作者下载/试编/中间产物的清理命令被自动审批以`blocked by policy`在执行前拒绝，不能声称命令内预检已完成。这些范围保BLOCKED，不重试、不换方法。独立者已检查来源、路径/重解析点/所有权/消费者后删除本轮两次提取DLL和上传后下载ZIP，保轻量证据。三个隔离worktree含仓库历史tracked local，现役prune旧哈希门阻断，整树保留不通过git worktree remove绕过。

发布后主控拟清理自有托管候选、说明生成目录、重复下载ZIP和上一版依赖ZIP；含路径/祖先/所有权/消费者预检的单次PowerShell命令在CreateProcess前被自动审批以`blocked by policy`拒绝，预检和删除均未执行。这些输入原位保留，不拆项、换方式或重试。最终双包和轻量结果保留，API临时文稿保本轮操作追溯；未触正式插件、资源、存档、用户配置及.codegraph。
