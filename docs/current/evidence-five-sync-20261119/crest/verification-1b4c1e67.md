# #1267 集成 Crest 离线回归

2026-11-19，集成源码 HEAD `1b4c1e678ac831f6d0b9f7fc6ab8ffbf4e6435a3`。**主机制 129/0、八个负控命中；持久化 79/0、六个负控命中。两条脚本命令退出码均为 0，无编译失败或非预期业务失败。**

## 命令与证据

PowerShell 7.6.5、`login=false`，工作目录为 `C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119`。运行前已明确脚本自建 `build/crest-offering-时间` 目录；两套输出各自新建、不覆盖。

| 命令 | 基线 / 负控 | 结果 |
|---|---|---|
| `pwsh -NoProfile -File tests/test_crest_offering.ps1 -Mutations` | baseline exit=0，129/0；8 mutations exit=1 且各自期望 FAIL 命中 | [原结果](mechanism-1b4c1e67-result.json) |
| `pwsh -NoProfile -File tests/test_crest_offering.ps1 -Persistence -Mutations` | baseline exit=0，79/0；6 mutations exit=1 且各自期望 FAIL 命中 | [原结果](persistence-1b4c1e67-result.json) |

全部 16 个夹具变体完成编译并执行；runner 在任何非零编译退出时会立即停止该套，不会继续负控。本次没有触发此停止条件。每变体编译日志的错误数均为 0；主机制通常 9 条警告，NoQualification 10 条；持久化各 35 条。原 JSON 没有独立 compileExit 字段，归档不补造此字段。

[execution-1b4c1e67.json](execution-1b4c1e67.json) 保存两条完整命令、执行时间、脚本退出码、基线检查数、每变体测试退出、全部预期失败文案及警告数。原输出：

- 主机制：`C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119\build\crest-offering-20261119-222739-026`。
- 持久化：`C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119\build\crest-offering-20261119-222825-829`。

## 负控失败均保留

| 负控 | 实际预期 FAIL |
|---|---|
| NoQueueDeadline | expired queued request never begins collection |
| NoCollectionDeadline | collection deadline does not renew |
| NoDialogDrain | host dialog does not block crest queue |
| NoQualification | replacement cannot qualify original confirmation |
| NoCommitJournal | failed host journal cannot authorize open |
| NoExactReference | concurrent rejection never recaptures replacement |
| NoNonrequester | requester and nonrequester consume at commit |
| NoRecoveryBinding | recovery binds old token to restored exact inventory |
| NoClientTail | client carrier retains exact token and cross-floor commit |
| NoHostTail | host carrier retains exact token and cross-floor commit |
| NoCheckpointTail | checkpoint carrier retains exact token and cross-floor commit |
| NoHostRead | host restart loads durable commit without rebinding inventory |
| NoCommitBinding | client restore installs exact saved binding |
| NoFailureCleanup | failed native replacement removes dead old bindings |

上述变体测试退出 1 是预期拒绝，runner 判 passed=true；不表示负控产品逻辑本身通过。

## 验证边界

两套编译实际 Crest partial/wire/recovery/ledger，并提取实际 HostEnvironmentQueue、TickHostEnvironmentRequests 与对话条件；持久化额外提取生产载体类、编解码、完整 NpcHostJournal、EnsureNpcHostTransactions、RestoreClientJournalTransaction。输出证明这些投影路径在该夹具条件下的结果。

原生游戏对象、CrestDoor Open/库存移除、协程和时间均由夹具端点提供；Harmony.Patch 为桩，未执行真实 Harmony patch 或原生游戏方法。网络为进程内队列显式传包，不证明真实 Steam、外层网络准入/信封、两端恢复次序或主控共享接线全链。持久化使用本次独占输出内的合成文件与原子替换；其它 NPC/钱包/原生库存安装、恢复环境与通用序列化为替身。RatTrapdoor 分支仍为明确抛错的不可达桩，不提供鼠机制验收。

完整产品编译已通过，见 [整合编译](../integrated/verification-1b4c1e67.md)。后续同一候选的 [Crest IL 检查](native-il-verification-1b4c1e67.md) 为 29 项通过，独立记录，不将静态 IL 当运行验收。两套离线夹具没有重跑；未执行 Unity/游戏或像素验收，未用 WINDOW。

## 清理与归档

Crest runner 不自带清理。本轮针对上述两个新输出的生成 C#/test.exe/合成 .bin 发起清理时，自动审批审查拒绝，工具仅返回 `blocked by policy`，未给更具体原因。命令未执行，未换方式重试；只读复查确认这些产物仍留原 build 目录，清理状态 **BLOCKED_POLICY**，见 [记录](cleanup-1b4c1e67.json)。计划中的删除前检查位于被拒命令内，不能声称已完成。此阻断不改写 129/0、79/0 及负控结果。

本轮两套夹具归档为两份原 result.json、一份精简执行记录、清理记录和本说明；后续另归档 IL 轻量结果。未复制生成源码、日志、二进制或合成存储，未修改产品/测试，未写 Gitea、未提交推送。旧 Save 及本段所述 Crest 清理拒绝未重试；整合 DLL 不在本次两套夹具清理目标内，其后续 IL 消费与独立清理阻断另记于整合编译记录。
