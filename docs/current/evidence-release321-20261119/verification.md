# v0.321.0 发行证据

关联 #1256。用户授权“发布一版”，不部署、不运行游戏。上一实际测试发行是Release10/v0.317.0，不使用Gitea latest接口返回的旧正式版143.1作为依赖。

产品基线 `a301d7a3`，v0.321.0/compat321/wire255。独占TEMP完整构建532源、63PNG、18引用，0错102警告；正式271插件未写。实际上一整包已从Gitea Release10/asset31下载，依赖和许可由现役 `tools/release_packages.ps1` 继承。

本轮先核中文累计说明与双包，再将发行文档PR合入main、固定tag；之后显式draft/prerelease创建Release、上传并下载两个实际附件，独立Verify后公开测试版。本页随后记录真实结果，不以计划代执行。

当前证据：编译通过；累计说明独核、双包检查、PR合入、上传下载及公开回读尚待完成。旧发行偏差、产品失败和实机缺证保留。未用 WINDOW。

最终中文说明修订后双包Build404、本地Verify396、独立Verify396通过，0失败。插件与整包均0.321.0/compat321/wire255、63精灵资源；整包12个core及原生桥/许可齐。对应轻量结果见package-build.json、package-verify.json与package-independent.json。说明终审和发布操作另核，不将包检查数当产品完成率。

首版双包Build404、本地与独立Verify各396项通过，但说明独核未放行：Form失败口径、Gull/专用音频去重、317旧缺口和时钟工具依赖遗漏。仅修中文说明后另用新独占目录重建双包；首版包检查不是最终可发布结论，不改原结果。
