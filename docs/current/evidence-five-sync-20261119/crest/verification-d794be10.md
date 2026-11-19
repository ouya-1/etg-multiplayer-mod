# #1267 d794be10 入队删减机制复验

2026-11-19，集成树 HEAD `d794be10931eb43541b7f0ec4240b3a25f50d0da`，启动无 src 未提交；仅 CrestOffering 入队初始化 5→3 行，移除未读取的 packet 构包及 txn/source 赋值。
命令：集成树 `pwsh -NoLogo -NoProfile -File tests/test_crest_offering.ps1 -Mutations`；PowerShell 7.6.5，login=false。
23:25:08–23:25:11 +08，脚本退出 **0**；正例 **129/0**、测试退出0；**8负控**均编译成功、测试退出1并命中各自 expected 断言。
归档：[mechanism-d794be10-result.json](mechanism-d794be10-result.json)，**仅换行归一，字段不改**；旧结果未覆盖。
使用此次生产入队代码及抽取的真实 PendingEnvironmentRequest、HostEnvironmentQueue、HostEnvironmentQueueFor、TickHostEnvironmentRequests；Crest 请求 packet 默认 null 的正常队列消费、对话期间排队和过期拒绝路径进入本轮机制执行。
环境、传输及原生开门为夹具端点；不证明完整 envelope 接包、网络 readiness 或 Unity/游戏行为，未用 WINDOW。
原输出：`C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119\build\crest-offering-20261119-232509-074`，含原 result.json、command.log 与各 case 编译/结果日志。
该 runner 无自清逻辑，生成源与 exe 保留原输出；本轮未追加清理或重试旧拒绝，未将其复制进证据目录。
未跑持久、IL、opcode、Maze、Trap、Book 等旧项；未改产品/测试、部署、启动游戏、提交或写 Gitea。
