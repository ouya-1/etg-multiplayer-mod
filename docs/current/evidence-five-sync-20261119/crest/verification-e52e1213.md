# #1267 Crest checkpoint epoch 迁移回归

2026-11-19。**新增持久化套件 204/0，九个负控全部命中 runner 登记的期望失败。** 脚本退出 0；所有十个变体编译成功，baseline 测试退出 0，九负控测试退出 1。没有非预期失败，常规机制129、旧 IL29及全量编译均未重复。

## 基线与执行

按主控指定在集成树 `C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119` 执行，启动 HEAD `e52e12136b56c81c22813f5519928f58acbf2bdb`，原 Crest 增量为 `16a580d9`。当时 RatMaze/Reconnect/Session 有未提交修改，此 runner 不读取这些文件；该状态已登记，不声明集成整树干净或完整共享接线已验。

PowerShell 7.6.5，`login=false`：

```powershell
pwsh -NoProfile -File tests/test_crest_offering.ps1 -Persistence -Mutations
```

脚本新建输出 `C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119\build\crest-offering-20261119-230811-680`。逐变体完成编译后才运行测试；基线编译若失败会直接停止，本次没有触发。原结果 [persistence-e52e1213-result.json](persistence-e52e1213-result.json) **仅换行归一为 LF，字段不改**；完整命令时间/退出和各变体失败文本见 [execution-e52e1213.json](execution-e52e1213.json)。原日志与生成物留原输出，不复制到仓库。

旧六个持久化负控 NoClientTail/NoHostTail/NoCheckpointTail/NoHostRead/NoCommitBinding/NoFailureCleanup 在本套继续通过判据。新增三项实际失败：

| 负控 | 实际期望失败 |
|---|---|
| NoCrestCheckpointRebase | `FAIL: rebased crest checkpoint encodes before native restore` |
| HostOnlyCrestCheckpointRebase | `FAIL: rebased crest checkpoint encodes before native restore` |
| ChangeCrestSourceFloor | `FAIL: checkpoint migration preserves crest operation source floor owner and token` |

runner 判据为非零退出且输出包含登记的 `FAIL: ...` 文本；不将它描述为额外的唯一失败标签校验。原 79/0 和本次 204/0 分开保留。

## 新增覆盖与边界

夹具提取真实 RebaseNpcCheckpoint/ValidateNpcCheckpoint、完整 HostCheckpoint 类及外层 Encode/Decode/String/Bool。通过生产顺序 Rebase → 更新外层 epoch → EncodeHostCheckpoint → 夹具文件写读 → DecodeHostCheckpoint → 安装夹具库存 → RestoreCrestRecovery/ApplyCrestOffering，验证主机/请求者/非请求持有者/空拥有者两次 epoch 迁移、源楼层/operation/拥有者令牌/库存索引与目的地保持、精确消费及替代件不重扣。先验证只改外层 epoch 的旧路径会在 encode 拒绝；新增负控证明两行迁移赋值及不改源 floor 的必要性。

**没有执行完整 BeginHostContinuation、实际游戏库存安装、真实文件外壳或 Unity 加载。** NPC 数据为空，NPC codec/authority、native context/统计/资源及部分序列化是夹具；网络仍为本地显式队列。不是完整 Crest envelope、跨端接包或 readiness 验收，未用 WINDOW。

旧 native IL29 不含 Rebase 路径，本轮未重复；最终组合编译后须按新增覆盖核查，不能借旧29声称已静核此路径。最终 `test_opcode_reachability.ps1 -Detailed` 待冻结命令，handler129/持久204不替代 World.IsWorldPayload/完整 envelope 路由验证。

## 清理

本 runner 不自动清理。仅本次新输出生成源、exe、合成存储与新 Book r2 输出发起清理时，自动审批审查拒绝 `blocked by policy`，未给更具体理由；命令未执行、其中计划检查未执行，产物仍保留，见 [清理记录](cleanup-e52e1213.json)。未换方式重试、未触碰旧被拒目录，未改写成功结果。仅指定证据目录归档，无产品/测试修改、Gitea 写入、提交或部署。
