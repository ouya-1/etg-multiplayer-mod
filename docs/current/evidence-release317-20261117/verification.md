# v0.317.0 发行证据

关联Issue #1221，上一实际发行v0.315.0 tag `709ba977a2539f950f877c97a6cbfd96101df33c`。发行源码基线main `ee79cc54f19f88cebca3d90a5179477d2075a31b`，分支 `release/v0.317.0-20261117`。产品版本0.317.0 / compat317 / wire255；正式安装仍271。

## 构建与累计核对

产品候选由Turing使用 `tools/build_review_candidate.ps1 -SourceDirectory src -RetainCandidate` 在私有TEMP输出构建：528源码、63资源、18引用、编译退出0、0错误103警告，[构建结果](build.json)。编译不代Unity/游戏验收。累计API核对62个Issue/PR条目及56条唯一评论，评论数与API计数相同；相关PR已合入。独立静核Nash拒绝首版说明漏#533/#524及ZIP内历史引用缺文件；补齐自包含CHANGELOG、回退边界后重建定稿，早期拒绝保留。

## 双包与实际下载

插件包为 `EtG-Multiplayer-v0.317.0.zip`，根目录DLL用于升级已有BepInEx插件；整包为 `EtG-Multiplayer-v0.317.0-full-20261117.zip`，依赖沿上一实际v0.315.0整包。两包由现役 `tools/release_packages.ps1` Build/Verify 处理。最终[Build412项](package-build.json)、主线程本地Verify403项(package-verify.json)通过；主线程实际下载Gitea双附件后Verify403项(package-downloaded.json)通过。Descartes独立执行者对Gitea实际下载双附件再Verify403项，回执 `%TEMP%/etgm-release317-remote-verify-20261118/result.json`。本地包校验不冒称独立执行。

上一实际整包路径为 `%TEMP%/etgm-release315-final-pack-20261116-91e49243232d4966958947fe129fef53/EtG-Multiplayer-v0.315.0-full-20261116.zip`。整包运行依赖、第三方许可从该实际Release9/asset29承接；桥stamp从ZIP内读取。其stamp保留原桥构建必需的SHA字段，不生成新包身份校验值。

两包分别包含根DLL和整包游戏根插件DLL，程序集版本0.317.0、compat317、wire255、63资源；整包12 core程序集。最终上传件插件asset30为2400138字节，整包asset31为3096250字节，实际下载来自Gitea服务端，没有用本地输入代下载件。

包检查覆盖可读压缩流、允许的安装路径、产品程序集版本/协议/兼容代/嵌入资源、整包依赖元数据/许可和中文说明。包检查不认证文件字节身份，不代表安装、启动、Steam或原生运行。

## 发布与清理

产品DLL保留于 `%TEMP%/etgm-release317-product-20261117-c3d21c2bef98409182c385b05aaefdac/`，最终发行包位于 `%TEMP%/etgm-release317-publish-pack-20261117/`。实际下载来源为 `%TEMP%/etgm-release317-remote-download-20261117-r2/`；独立执行回执为 `%TEMP%/etgm-release317-remote-verify-20261118/result.json`。上述轻证已入Git，二进制不入Git。

[PR1222](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1222)正常合入main `8c25589744468f725dd2b6c48a2e1a6444724b60`。Release10/tag `v0.317.0`绑定PR提交`63421607fc63ed6d8008f4fbb7c4cd96e31c7192`，它已在main历史内，且与合入提交Git树无差异。最终回读draft=false/prerelease=true、tag/target及两资产成立，见[公开结果](published.json)。发行11-17开始、11-18完成复核；名字和文件日期保持原本11-17。#1221恢复原4项，S3草稿/合入顺序偏差保未勾；不以发布结果改写流程为通过。S4待本文与摘要安全同步后据实登记。

操作失败保留：主线程创建Release正文漏传draft/prerelease，初次默认公开，发现后补设草稿/测试版；这是调用遗漏，不是Gitea忽略字段。最初下载错用API前缀得到404，两轮Verify因输入缺失失败，未当包通过；改正确网页下载地址后成功。PR创建先后参数类型和缺head、merge缺Do得到422，回读确认未写后修正。曾尝试把tag改到合入提交，409拒绝；删除草稿期tag后按原`63421607`重建，目标未移动。原本创建时曾短暂公开，所以不声称全程草稿。最终公开前实际下载与独立Verify均成立，旧失败不抹除。

本轮不启动游戏、不部署，正式271、游戏资源、存档配置和`.codegraph`未动。TEMP清理首轮因PowerShell目录对象方法不支持停在删除前；改用Get-Acl核属主后发现SID与当前用户不同，立即BLOCKED。未删除、改属主或另法续删；所有副本保留，[记录](cleanup.json)。正式插件及旧清理BLOCKED不触碰。不使用WINDOW，N/T不适用。
