# d794be10 最终候选全量构建

2026-11-19，集成源码 HEAD `d794be10931eb43541b7f0ec4240b3a25f50d0da`，启动无 src 未提交；工具为主仓 `b5bcfcd87561547bc00f7e82e27b66928a7886d0`。
PowerShell 7.6.5，login=false；执行主仓 `pwsh -NoLogo -NoProfile -File tools/build_review_candidate.ps1 -SourceDirectory C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119\src -OutputDirectory C:\Users\admin\AppData\Local\Temp\etgm-final-d794be10-build-20261119-a93f61c8`，未使用 RetainCandidate。
23:25:34–23:25:39 +08，脚本/编译退出均 **0**；**542 源文件、0 错误、102 警告**，63 PNG、18 引用，stage=compiled、ok=true。
归档：[build-d794be10-result.json](build-d794be10-result.json)，**仅换行归一，字段不改**；a8ff 及其它旧编译结果保留。
原输出：`C:\Users\admin\AppData\Local\Temp\etgm-final-d794be10-build-20261119-a93f61c8`，保留 result.json 与 command.log。
构建工具正常自清：cleanup=DELETED、residual=[]、confirmed=true；无保留候选 DLL，本轮未追加清理或重试旧拒绝。
仅编译资格；未部署、启动游戏或执行 Unity，不替代运行时与完整接包验收，未用 WINDOW。
本轮唯一配套机制复验见 [Crest d794 说明](../crest/verification-d794be10.md)：129/0 + 8负控；未重跑持久、IL、opcode、协议或其它旧套。
