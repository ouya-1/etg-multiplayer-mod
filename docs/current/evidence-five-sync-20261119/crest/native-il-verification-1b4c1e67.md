# Crest native/product IL 独立检查

2026-11-19，**29 项通过，夹具编译退出 0、IL 检查退出 0，PASS_STATIC_IL_ONLY**。结果见 [native-il-1b4c1e67-result.json](native-il-1b4c1e67-result.json)。没有重跑产品编译、主机制 129/0 或持久化 79/0。

读取既有 541 源编译候选：`C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integrated-build-20261119-b0770188\EtgMultiplayerMod.dll`，产品来源 `1b4c1e67`。检查夹具来自集成树 `62198e57` 的 `tests/CrestStateNativeIlTests.cs`。原生 Assembly-CSharp 和 Mono.Cecil 均来自已核游戏根 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon`，与编译输入游戏一致。

现有 PowerShell wrapper 会复制原生/product 输入并写 source-manifest.json；本次不运行该 wrapper、不改它，直接使用同一 C# 夹具与其编译参数 `/nologo /utf8output /langversion:5 /reference:<游戏>/BepInEx/core/Mono.Cecil.dll`。输出到 fresh TEMP：`C:\Users\admin\AppData\Local\Temp\etgm-crest-native-il-20261119-40f35434`。编译 tests.exe 后传入原生 DLL、既有产品 DLL、独占 contracts.il 路径；完整参数和时刻记录于结果 JSON。未新增哈希/manifest 或输入快照。

29 项包括 native Crest Start/Open/RemovePassiveItem 签名与 IL 顺序、产品观察器/作用域 finally、Environment 安装/分派/tick/reset、持久提交先于开门、精确库存对象与恢复/对话入口等结构检查，以及三项内存 IL mutation 拒绝。Mono.Cecil 只读磁盘程序集，负控仅改内存 IL，不回写 DLL。

**静态 IL 不执行原生游戏方法、Harmony 安装、真实库存、协程时序、Unity、Steam 或共享全链。** IL 中存在调用和先后关系不代表这些运行路径已实机通过；没有补造 readiness 或像素证据，未用 WINDOW。

结果已轻量归档，原 compile.log/test.log/result.json 留 TEMP。原始 contracts.il 不入仓库。消费后检查了候选/IL 文件绝对路径、祖先重解析点、所有权与活跃消费者（0），随后删除命令被自动审批审查拒绝 `blocked by policy`，未执行、未换方式重试。候选 DLL、tests.exe、临时 Mono.Cecil.dll、contracts.il 保留原目录，见 [清理阻断](../integrated/candidate-il-cleanup-1b4c1e67.json)。旧 Save/Crest 已拒清理未重试；不因清理阻断改写 IL 结果。
