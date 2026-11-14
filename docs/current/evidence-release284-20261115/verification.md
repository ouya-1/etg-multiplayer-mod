# v0.284.0 发行验证

关联#981。产品修复经PR984合入，PR972随后合入；正式插件仍271，未运行游戏或安装。本轮未用WINDOW。

## 发行DLL与本地双包

独立执行从发行分支`10280f18e4eb2b92a8b696150c60e327fab318c2`构建：487源码、63资源、18引用，编译及wrapper退出0，0错误102警告。入口为游戏原仓`tools/build_review_candidate.ps1 -SourceDirectory <本轮src> -OutputDirectory <新的TEMP目录> -Target Product -RetainCandidate`；只读游戏依赖，编译scratch已清，保留DLL供发行。

工具`tools/release_packages.ps1`已独立静态核验；正式Build独立执行退出0，**395项检查、无失败**。两包均为0.284.0 / compat284 / wire255 / 63资源。插件包根目录DLL加四份中文文档；整包保12个core DLL、winhttp/Doorstop、插件、原生桥及build stamp、第三方许可，另含同四份说明。依赖来自实际Gitea Release7的asset25，不取个人配置，不重编桥。

```powershell
pwsh -NoProfile -File tools/release_packages.ps1 -Mode Build -ProductDll <发行DLL> -PreviousFullZip <实际上一full.zip> -NotesDirectory <四份发行说明目录> -Version 0.284.0 -Compat 284 -OutputDirectory <新的独占目录> -CecilAssembly <游戏BepInEx/core/Mono.Cecil.dll>
```

DLL及结果：TEMP的`etgm-release284-product-9d72bba856f54cef9b16bab0d70d8b7e/`。
双包、result.json及execution.json：TEMP的`etgm-release284-packages-8bbc08b0cc1d4d66875929631aabbd8f/`。

校验读取每条ZIP流、长度、路径和重复项，读取插件注册/协议/资源元数据、core引用、桥与加载器导出、许可及中文换行。没有加载产品或原生桥、没有运行Steam，也不生成SHA/逐字节身份清单；不把此结果当安装或实机通过。包内BUILD-INFO记录实际构建提交，后续发行文档提交不改变产品源码。

## 上传与实际附件回检

Release8使用tag `v0.284.0`，目标`ed1d9f7ffc4434a185bdc1ed99b40052044bf099`（PR985合入）。该提交含已接受的全部产品修复、发行工具及累计说明；DLL实际构建源仍按包内BUILD-INFO的`10280f18`记录，后续只有发行说明更新。

实际下载回检通过后公开发行，并回读`draft=false / prerelease=true`、Release8、两个附件名称/ID及tag目标；本地fetch后的v0.284.0也指向上述提交，没有移动旧标签。

实际上传插件asset26 `EtG-Multiplayer-v0.284.0.zip`及整包asset27 `full.zip`，经Gitea实际下载至本轮`build/release284-20261115/actual-download/`。独立Verify退出0，**387项检查、无失败**；两包版本/兼容代/wire/63资源及整包12core均成立。Verify结果及命令保存在TEMP的`etgm-release284-actual-verify-90a2d045cb274d7d9f6b19db475ac4b5/`，不是本地原包改名冒充下载。

```powershell
pwsh -NoProfile -File tools/release_packages.ps1 -Mode Verify -PluginZip <实际下载插件ZIP> -FullZip <实际下载full.zip> -PreviousFullZip <实际上一full.zip> -Version 0.284.0 -Compat 284 -OutputDirectory <新的独占目录> -CecilAssembly <游戏BepInEx/core/Mono.Cecil.dll>
```

必要保留：发行DLL、两个当前发行ZIP、上一实际整包作为依赖输入、中文说明及轻量结果。旧清理BLOCKED未重试；不触碰local、正式插件、游戏资源和存档配置。

实际下载校验完成后，已核绝对路径/祖先无重解析、所有权、目录仅有两份预期ZIP且无活跃消费者，删除本轮actual-download的两个冗余ZIP及空目录。回检结果和命令保留；删除后未再运行包检查，不另记一次通过。其余当前发行输入/产物保留，旧拒绝路径未动。

发布文档更新后，独立执行协议文档同步检查10/0、退出0，三处声明和三处示例均为284；结果在本轮`build/independent-release284-final-protocol-20261115-014103-78be395b/result.json`。没有重复产品或包检查。

## 整包命名更正

2026-11-15按用户后续要求，通过Gitea附件元数据将asset27改名为`EtG-Multiplayer-v0.284.0-full-20261115.zip`，同步发行页、README、台账和#981链接。Release8、tag及附件ID保持；上述初次上传时的`full.zip`与395/387项检查仍是当时记录，不重写。

`release_packages.ps1`新增`-ReleaseDate yyyyMMdd`（默认当天），整包输出使用`EtG-Multiplayer-v<版本>-full-<日期>.zip`。独立检查PS语法零错误，并抽取实际输出赋值验证0.271.0/20261113和0.284.0/20261115两组名称；新URL实际GET为200，Content-Disposition文件名正确，内存中22个ZIP条目全部可读。结果在`build/release284-name-20261115/independent-result-20261115-014917-352c858e.json`。本轮没有重打包、编译或重复原包检查，也未新增下载ZIP副本。#981保持4/4（本轮+0）。
