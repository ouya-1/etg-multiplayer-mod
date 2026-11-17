# v0.317.0 发行证据

关联Issue #1221，上一实际发行v0.315.0 tag `709ba977a2539f950f877c97a6cbfd96101df33c`。发行源码基线main `ee79cc54f19f88cebca3d90a5179477d2075a31b`，分支 `release/v0.317.0-20261117`。产品版本0.317.0 / compat317 / wire255；正式安装仍271。

## 构建与累计核对

产品候选由独立命令执行者使用 `tools/build_review_candidate.ps1 -SourceDirectory src -RetainCandidate` 在私有TEMP输出构建：528源码、63资源、18引用、编译退出0、0错误103警告。结果和DLL路径留主线交付记录。编译不代Unity/游戏验收。315以来累计API审查覆盖40个Issue/PR条目、35条唯一评论；相关范围正文/全部评论已核并保留既有票面进度。独立静核后，将#533/#524远端被动奖励及包内CHANGELOG累计范围补全；较早包候选退役，最终构建/验证如下。

## 双包与实际下载

插件包为 `EtG-Multiplayer-v0.317.0.zip`，根目录DLL用于升级已有BepInEx插件；整包为 `EtG-Multiplayer-v0.317.0-full-20261117.zip`，依赖沿上一实际v0.315.0整包。两包由现役 `tools/release_packages.ps1` Build/Verify 处理。发行步骤：先建立draft并上传双包；从Gitea取回实际附件至独占TEMP目录，再以现役Verify检查；通过后公开为测试版并回读Release/tag及附件元数据。

上一实际整包路径为 `%TEMP%/etgm-release315-final-pack-20261116-91e49243232d4966958947fe129fef53/EtG-Multiplayer-v0.315.0-full-20261116.zip`。整包运行依赖、第三方许可从该实际Release9/asset29承接；桥stamp从ZIP内读取。其stamp保留原桥构建必需的SHA字段，不生成新包身份校验值。

本地Build检查412项、非实现者独立Verify检查403项均通过。两包分别包含根DLL和整包游戏根插件DLL，程序集版本0.317.0、compat317、wire255、63资源；整包12 core程序集。

包检查覆盖可读压缩流、允许的安装路径、产品程序集版本/协议/兼容代/嵌入资源、整包依赖元数据/许可和中文说明。包检查不认证文件字节身份，不代表安装、启动、Steam或原生运行。

## 发布与清理

产品DLL结果：`%TEMP%/etgm-release317-product-20261117-c3d21c2bef98409182c385b05aaefdac/result.json`；候选DLL在同目录。定稿包内说明经静核补入#533/#524未实机边界、自包含315以来摘要并移除旧发行文件缺失引用。Build 412项：`%TEMP%/etgm-release317-publish-pack-20261117/result.json`；非实现者独立Verify 403项：`%TEMP%/etgm-release317-publish-verify-20261117/result.json`。Verify非Gitea实际下载结果。

发行PR合入后建立draft、上传双包、下载Gitea实际附件再Verify，随后公开为测试版并回读tag/Release/资产元数据。完整闭环结果待发布成功后追加。本轮保留候选、上一实际整包输入及最小JSON结果；不修改正式插件、资源、存档配置或`.codegraph`。未使用WINDOW，N/T不适用。
