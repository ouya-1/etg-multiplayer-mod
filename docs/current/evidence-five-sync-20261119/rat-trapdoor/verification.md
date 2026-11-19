# #1268 RatTrapdoor 独立局部执行

2026-11-19。**最新 r3：正例 526/0，恢复位置两项新负控精确命中。** 见 [r3 验证](verification-r3.md)。此前 [r2](verification-r2.md) 169/0、五负控及以下原 `13167cdf` 六份编译失败记录全部保留；旧五负控未重复，执行者未修改产品、测试或 runner。

## 输入与执行

启动核验：`C:\Users\admin\AppData\Local\Temp\etgm-rat-hidden-entrance-20261119` 是实际 Git 根，HEAD `13167cdfa97b313e76275b280f81ff06319aaca1`，工作树干净。PowerShell 7.6.5，exec `login=false`，子脚本 `-NoProfile`。仅读冻结树，不使用集成树中正在修改的共享接线。

默认 `GameDirectory` 已核为 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon`；默认 `DecompiledDirectory` 已核为其 `multiplayer_mod\decompiled`，三个所需 native 文件及四个 Harmony 运行依赖均存在。

按 doc1268 执行 `pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory <冻结树>/src -OutputDirectory <新TEMP直子>`；五负控各增加 `-NegativeControl <名称>`。每 run 独占新输出，完整命令、时刻、退出码及精简诊断见 [compile-diagnostics.json](compile-diagnostics.json)。

| Run | 脚本退出 | Roslyn compileSuccess | testExit | 原结果 |
|---|---:|---|---|---|
| positive / none | 1 | false | null（未运行） | [positive-result.json](positive-result.json) |
| dirty-not-cleared | 1 | false | null（未运行） | [dirty-not-cleared-result.json](dirty-not-cleared-result.json) |
| drop-client-dig | 1 | false | null（未运行） | [drop-client-dig-result.json](drop-client-dig-result.json) |
| skip-client-open | 1 | false | null（未运行） | [skip-client-open-result.json](skip-client-open-result.json) |
| local-cluster-origin | 1 | false | null（未运行） | [local-cluster-origin-result.json](local-cluster-origin-result.json) |
| replayed-explosion-reported | 1 | false | null（未运行） | [replayed-explosion-reported-result.json](replayed-explosion-reported-result.json) |

编译为脚本进程内 Roslyn Emit，没有独立编译器退出码；不能将 compileSuccess=false 转写为某个实际 csc 退出码。runner 第 132 行均抛出 `Native fixture compilation failed; see compile.log.`。所有原 result.json 原样复制。

## 完整具体错误

六份 compile.log 均包含同一个错误和 111 条 CS1701 警告：

```text
(410,29): error CS7036: 未提供与“TK2DInteriorDecorator.PlaceLightDecorationForCell(Dungeon, tk2dTileMap, CellData, int, int)”的所需参数“vertical”对应的参数
```

只读定位：`tests/RatTrapdoorNativeStubs.cs:300` 的桩声明五个参数，末尾为 `int horizontal, int vertical`；真实调用 `decompiled/Dungeonator/Dungeon.cs:2273` 传四个参数，最后一个是 IntVector2；真实定义 `decompiled/TK2DInteriorDecorator.cs:161` 也是四参数、末参 `IntVector2 currentPosition`。这是夹具签名不匹配；执行者只报告，不自行修复。

警告均为 CS1701：0Harmony 引用 mscorlib 2.0.0.0，而当前编译引用 mscorlib 4.0.0.0。完整不重复诊断文本及每 run 警告数已归档 compile-diagnostics.json；原始 compile.log 和 command.log 留在各自 TEMP，不复制进仓库。

正例原日志：`C:\Users\admin\AppData\Local\Temp\etgm-rattrapdoor-local-positive-20261119-e033082d\compile.log`。其余五个原目录在 compile-diagnostics.json 的 output/compileLog 字段中。

## 判定边界与清理

本次只尝试专属局部夹具的编译。由于全部编译失败，尚未执行真实 Harmony installer、挖掘/揭示/三房创建/钥匙/爆炸来源等业务路径，也没有测试程序退出码或业务 FAIL 断言。原 result.json 中 nativeMethods、realHarmony 和 boundary 是 runner 的计划能力描述，不代表这些路径在失败前已经执行。

即便夹具后续通过，其网络仍为显式传包，Environment 入站、队列、事务账本、ACK/retry、世界信封、DoorLock 网络扣款、真实 Steam 和共享接线不在此局部范围。GPU/原型房内容/光照/pathfinder/动画/协程等待仍为端点；全 Exploder/Rocket 不在爆炸来源夹具执行范围。本次未跑游戏、全量产品编译或集成树全链，未用 WINDOW。

六个 runner 均报告 `SCRATCH_REMOVED_LOGS_RETAINED`；独立只读核验各自 exe 和四个依赖 DLL 均不存在，test.log 也未产生。未删除或重试任何旧 policy 拒绝清理目录。

本归档仅含六份原结果 JSON、一份精简诊断 JSON 和本说明，无生成源码、原始日志、DLL。只写集成树指定 evidence 子目录，不写 Gitea，不提交/推送，不操作菜单 PR。
