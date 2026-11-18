# v0.321.0 发行证据

关联 #1256。用户授权“发布一版”，不部署、不运行游戏。上一实际测试发行是Release10/v0.317.0，不使用Gitea latest接口返回的旧正式版143.1作为依赖。

产品基线 `a301d7a3`，v0.321.0/compat321/wire255。独占TEMP完整构建532源、63PNG、18引用，0错102警告；正式271插件未写。实际上一整包已从Gitea Release10/asset31下载，依赖和许可由现役 `tools/release_packages.ps1` 继承。

先核中文累计说明与双包。PR1257合入main `829d7fdb`，tag v0.321.0固定该提交，产品src与`a301d7a3`无差异；正常推tag，不移动旧tag。Release11已公开为测试版，两个附件及tag目标均回读。

累计说明独核、双包检查、PR合入、上传下载及公开回读均完成。构建532源0错102警告。最终Build404，本地与独立本地Verify396、Gitea实际下载及非实现者独立重下载Verify396项通过。asset32插件、asset33整包，保63精灵资源和12个core。实际下载元数据与结果见draft-uploaded.json、download-independent-metadata.json、package-downloaded.json、package-independent-downloaded.json、published.json。没有安装或运行游戏，正式271不变，未用 WINDOW。

操作偏差：创建Release请求显式传draft=true/prerelease=true，创建阶段曾认为确认草稿；随后上传前回读明确draft=false/prerelease=true，流程立即停止，PATCH恢复true并再次确认才上传。记录这一短暂公开，不断言Gitea或其他原因，不伪称全程草稿。最终下载/独核后PATCH公开，回读draft=false/prerelease=true。#1256原S3全程草稿约束未满足，保未勾。317旧调用遗漏及其他失败不改写。

收尾：README、当前摘要、导航、发布流程/台账、诊断版本及轻量结果已安全同步。#1256按实际3/4关闭，S3保未勾，不因已公开补验收。主控核路径/祖先重解析点、归属与活跃消费者后清本轮初版双包、重复下载ZIP、317依赖输入、候选DLL及临时上传助手，保最终321双包和所有轻量红绿/发布结果。独立执行者目录的重复下载因属主核验不匹配记BLOCKED，未改归属或重试。发行源码worktree保留作PR回溯；正式插件、游戏资源、存档配置、local及他人工作未动，工作者全部停止。

最终中文说明修订后双包Build404、本地Verify396、独立Verify396通过，0失败。插件与整包均0.321.0/compat321/wire255、63精灵资源；整包12个core及原生桥/许可齐。对应轻量结果见package-build.json、package-verify.json与package-independent.json。说明终审和发布操作另核，不将包检查数当产品完成率。

首版双包Build404、本地与独立Verify各396项通过，但说明独核未放行：Form失败口径、Gull/专用音频去重、317旧缺口和时钟工具依赖遗漏。仅修中文说明后另用新独占目录重建双包；首版包检查不是最终可发布结论，不改原结果。
