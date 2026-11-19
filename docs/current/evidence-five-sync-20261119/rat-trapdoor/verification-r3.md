# #1268 三房迟建恢复位置 r3

2026-11-19。**正例 526/0；skip-journal-resume、journal-any-room 两项新增负控精确命中。** 三条命令退出 0，Roslyn compileSuccess=true；正例测试退出 0，负控测试退出 1。旧五负控、r2 169/0 和原六份编译失败全部保留，本轮未重复旧五负控。

启动核实原树 `C:\Users\admin\AppData\Local\Temp\etgm-rat-hidden-entrance-20261119` HEAD `2a1fd80b11441321792e0bad527b57168c9f8dfd`、工作树干净。主控报告集成为 `aecb8c21`；本次输入为原冻结树，未运行集成共享链路。

PowerShell 7.6.5、`login=false`，逐次执行 `pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory <原树>/src -OutputDirectory <新TEMP>`，负控增加 `-NegativeControl <名称>`。默认 Game/Decompiled 指向此前已核实的主仓实际安装路径。

| Run | 检查行数 / 结果 | 归档 |
|---|---|---|
| positive | 526/0 | [r3-positive-result.json](r3-positive-result.json) |
| skip-journal-resume | 179，`FAIL rebuilt rat room resumes the actual pending journal position` | [r3-skip-journal-resume-result.json](r3-skip-journal-resume-result.json) |
| journal-any-room | 361，`FAIL rat cluster leaves another runtime room journal pending` | [r3-journal-any-room-result.json](r3-journal-any-room-result.json) |

输出分别为以下 TEMP 直子目录，内有完整 command.log、compile.log、test.log；归档 JSON **仅换行归一为 LF，字段不改**：

- `C:\Users\admin\AppData\Local\Temp\etgm-rattrapdoor-r3-positive-20261119-197e22fc`（23:04:05–23:04:08，+08:00）。
- `C:\Users\admin\AppData\Local\Temp\etgm-rattrapdoor-r3-skip-journal-resume-20261119-cd7f23ee`（23:04:31–23:04:34）。
- `C:\Users\admin\AppData\Local\Temp\etgm-rattrapdoor-r3-journal-any-room-20261119-1f7cae66`（23:04:34–23:04:36）。

新增覆盖以真实三房创建后执行实际 TickTeleporterJournalPosition / RestoreTeleporterJournalPosition 为核心；原 journal 几何判定与成功挂起语句为 AST 投影。检查矿车房和两个秘密房的 Warp 端点、目标房、pending 清除、持久化端点及延迟等待中的 owner/epoch/floor/data/位置变化撤销；其他运行时房间及墙体格不消费挂起恢复。

**未执行完整事务准入、库存提交、恢复握手或真实持久化 IO。** 地板格填充、Warp、协程调度仍为端点，0.25 秒 yield 仅检查并手动推进，不证明真实时限。共享 Environment ingress/queue/ledger/ACK/retry/world envelope、真实 Steam/Unity/游戏和像素均未验，未用 WINDOW；局部恢复通过不能替代完整重连链路。

三个 runner 都报告 SCRATCH_REMOVED_LOGS_RETAINED，独立只读核实各自无 `.cs/.exe/.dll` 残留。没有复制生成源码、原始日志或 DLL，没有重复 full 编译或旧清理拒绝。
