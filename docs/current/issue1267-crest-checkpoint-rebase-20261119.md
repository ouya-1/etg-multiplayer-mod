# #1267 Crest checkpoint 续局 epoch 迁移补口

本增量基于专属分支 `fix/crest-offering-commit-20261119` 的 `6d00afbf`。按新增授权修改 `EtgMultiplayerNpcCheckpoint.cs`，主控其它共享文件不改。本轮不运行测试、编译或实机，不部署、推送或写 Gitea；已有独立执行结果不改写。

当前进度见[主台账](issue1267-crest-offering-commit-20261119.md)：4/4（本轮+4），源码/离线范围。此增量最终持久化204/0与9负控通过，独立静核接受epoch迁移补口；原待执行段落仅为实现时记录。实机未验、未用WINDOW。

## 确定失败与修复

真实 `BeginHostContinuation` 的顺序是读取 checkpoint → `RebaseNpcCheckpoint(checkpoint, epoch)` → 更新 checkpoint/floor 的 epoch → `EncodeHostCheckpoint` 落盘 → 后续安装原生库存。原 Rebase 只迁移 NPC，Crest 事务仍保留旧 epoch；外层 Encode 对每名玩家的 Crest 帧校验新 epoch，正常献祭后带事务的存档续局就会在落盘前失败。后续 `RestoreCrestRecovery` 改 runtime epoch 到不了这一点，不能修复它。

在 Rebase 现有提交阶段，对所有 CheckpointPlayer 的非空 `crest.transactions` 更新 `frame.epoch`。不改 operation、command、requester、offerings 的拥有者/令牌、源 floor、库存索引；不改 floor.generation、nextIndex、scene、seed、layout。旧无 Crest 尾段继续为空，原 NPC 全名册校验/复制顺序保留。

## 机制回归与负控（本轮未执行）

`tests/test_crest_offering.ps1 -Persistence` 新增提取真实 `RebaseNpcCheckpoint`、`ValidateNpcCheckpoint`、HostCheckpoint 类及外层 Encode/Decode/String/Bool 方法，调用真实 Crest 绑定与消费。新场景在 `CrestCheckpointContinuationTests.cs`：

- 主机、请求者、非请求持有者、无物品拥有者四份记录，各带 Prepare/Commit 与原始令牌。
- 先验证只改外层 epoch 必须在 Encode 阶段失败，再按生产顺序调用真实 Rebase、改外层 epoch、Encode、写入夹具独占文件、读回 Decode。
- 连续执行两次新 epoch 迁移，逐帧核 operation/源楼层/command/请求者/全部拥有者令牌及库存索引不变；核目的地 nextIndex/scene/generation/seed/layout 不变。
- 从完整 Decode 结果安装夹具原生库存，调用真实 RestoreCrestRecovery 与 ApplyCrestOffering；三名持有者分别消费精确物品，无物品者不消费；重复应用保留之后取得的替代件。主机旧 Prepare 取消，客机旧 Prepare 保留 Query 证据。
- 旧无 Crest 尾段经过实际外层迁移及 codec 仍为空。

三项新增行为负控：删除 Crest epoch 赋值、只迁主机不迁客机，两者必须命中“rebased crest checkpoint encodes before native restore”失败；误改源楼层必须命中源事务身份保持断言。旧 runtime epoch 用例名称改为其实际覆盖的 runtime restore，不再声称覆盖主机续局落盘。

边界：NPC 数据保持为空，NPC trade 编码/authority 校验、原生 context/统计/路线资源及库存安装仍是夹具；完整 HostCheckpoint 与 Crest 编解码、迁移、恢复绑定和消费是提取的生产代码。本场景不声称执行了完整 BeginHostContinuation、真实文件外壳、Unity 楼层加载或实机。

集成后由独立执行者运行：

```powershell
pwsh -NoProfile -File tests/test_crest_offering.ps1 -Persistence -Mutations
```

全量编译及独立静核按主控流程执行；此处不借用此前两套及14项负控的通过结果证明新增迁移已验。
