# #1266 集成 b60ec7c0 最终局部回归

2026-11-19，runner 与 SourceRoot 均为 `C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119`，执行 HEAD `b60ec7c028a67ee7a47b42c356e61efd6438051c`；产品基线 a8ff6950，b60 增量仅测试。
PowerShell 7.6.5，login=false，子进程 -NoLogo -NoProfile；仅执行以下两项，未重跑 SaveSlot、全编译或其它旧测试。

| 命令 | 脚本 / 编译 / 测试退出 | 结果 |
|---|---|---|
| `tests/test_rat_maze_authority.ps1 -SourceRoot <集成树> -NativeRoot <主仓>/decompiled -Game <游戏根> -Out <新TEMP> -IncludeMutations` | 0 / 全部0 / 正例0、16负控各1 | **193/0 + 16负控**；[原结果](rat-maze-b60ec7c0-result.json) |
| `tests/test_floor_slot_assignment.ps1 -SourceRoot <集成树> -Out <新TEMP>` | 0 / 0 / 0 | **87/0**，无超时；[原结果](floor-slot-assignment-b60ec7c0-result.json) |

Maze 原输出：`C:\Users\admin\AppData\Local\Temp\etgm-ratmaze-final-b60ec7c0-20261119-7bd239ca`；Floor 原输出：`C:\Users\admin\AppData\Local\Temp\etgm-floor-final-b60ec7c0-20261119-f03a87d2`。各目录保留 result.json、命令与测试文本日志。
Maze 提取真实 `ResetCurrentClientForReconnect`、`ClientRecoveryBlocked`、`AcceptWireSession` 与 `SlotAssign` 分支，以初次获席、换绑定、同 epoch 连续两次短重连输入驱动；完整原生 SystemController、答案、同行 Warp 与纸条缓存方法进入局部夹具，使用真实 Harmony。
Floor 执行真实 SlotAssign、AcceptWireSession 及 descriptor/wait/ready/Tick/reset 路径；恢复依赖与原生环境仍由夹具提供，不能据此宣称鼠迷宫 readiness。
几何、物理、传输、dispatcher admission/lastRx、恢复依赖和个人恢复为模型；未证明完整接包或跨端重连链路，未执行 Unity/游戏、Steam、UDP、像素或全流程，未用 WINDOW。
16 负控由 runner 按非零退出判定；本说明记录实际退出码，不追加逐项精确失败标签匹配结论。
两脚本已正常清理各自生成源码、测试二进制及适用依赖；Maze cleanup 成功，Floor cleanup.blocked=null。未额外清理、未重试旧拒绝。
仅归档两份轻量结果；**仅换行归一，字段不改**，旧失败与旧正例保持原样；未复制生成源码、原始日志或 DLL，未修改产品/测试、提交或写 Gitea。
