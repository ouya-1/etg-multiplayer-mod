# #1267 纹章开门消费提交

基线 main `a0ce3631`，隔离分支 `fix/crest-offering-commit-20261119`。核心候选 `0bba1a14`；本次增量按授权完成 RecoveryJournal、RecoveryCommit、NpcHostJournal、NpcTradeStorage、HostCheckpointState 持久化接线及回归源码。未运行测试/编译、未实机、未部署、未写 Gitea、未推送。原 #1259 的历史离线结果不改写。

当前进度：已勾 4/4（本轮 +4），仅本票源码/离线条件。PR1271已合入main，Issue按源码合入关闭、实机未验；全部共享接线、0x6C白名单及checkpoint epoch迁移补齐。机制129/0与8负控、最终持久204/0与9负控、IL29、最终542源编译及消息可达性检查通过，独立静核有限接受。[持久化证据](evidence-five-sync-20261119/crest/verification-e52e1213.md)。未部署、未用WINDOW。下文实现阶段待接/待执行描述为历史过程，当前以此段为准。

## 开门提交

- `CrestOfferingWire.Message=0x6C`，自定义头 schema=1；`[5]` schema、`[6]` command、`[7]` slot 保留。未找到 World envelope 内包全局 `[7]` 版本门，不为头部风格移字段。已删除 `Complete` 包装；接收 handler 作为语义边界只 `TryRead` 一次。磁盘恢复 codec 自己的外部边界仍解析一次。
- Request/Prepare/Offer/Commit/Ack/Reject/Query/Cancel 使用同一事务 GUID。主机按连接身份收集每个拥有者的本机精确物品令牌，不再用异步 vitals 装备串证明确认时持有。请求者 Offer 必须对应确认时那件；非请求者也持久保存准备时那件，空令牌表示没有祭品。
- 主机持久写 Commit 后启动原生 Open，并把 Commit 发给参与端。个人消费只通过原令牌映射到原生物品引用，使用原生 RemovePassiveItem；重复 Commit 只补 Ack，不能重新捕获替代件。4 秒门完成广播只是视觉重放，库存 scope 为空。
- Crest门表现仍用环境kind11；RatMaze20、RatTrapdoor19、既有BigShotgun18互不占用。`0x7D`保持不可靠State，不承载消费承诺。0x6C为可靠Event/run scope，不按新楼层过滤旧楼层Commit/Query。
- 请求仍走生产 HostEnvironmentQueue。主机个人对话时仅取出 Crest 请求，其它请求相对顺序和原执行条件不变。排队与收集共享首次接收起的 5 秒期限，重试不续期；持久提交结果不因超时撤销。

## 已完成持久化接线

三种载体均增加 `CrestRecoverySnapshot`，保存令牌→被动库存索引、Prepare/Commit 完整帧。令牌只在同份库存实际安装成功后绑定到新原生实例，绝不按 pickup ID 搜索当前替代件。捕获库存前冻结精确引用，原生序列化回调若替换已绑定物品则本次快照失败，沿既有保存重试。

| 载体 | 写与读 | 恢复语义 |
| --- | --- | --- |
| ClientRecoveryJournal | CaptureClientJournal 同时捕获库存与 Crest；Encode/Decode 写读末尾 | RecoveryCommit 仅 `appliedInventory` 分支在 ApplyRecoveryInventory 成功后绑定；预安装路径保留已有绑定，不套用旧索引 |
| NpcHostJournal | PersistNpcHostJournal 同时捕获；Encode/Decode 追加尾段；既有 successor 检查保留已 Commit 的 operation/拥有者令牌 | EnsureNpcHostTransactions 成功读回后合并事务历史，绝不绑定该日志索引到任意当前库存；既有临时 journal 比较也携带 Crest 尾段 |
| CheckpointPlayer | 非 newRun 时同库存捕获；Encode/Decode 写读尾段 | 主机 slot0 已含全队提交，无需在 HostCheckpoint 另复制；外层 checkpoint 验证事务 epoch/源楼层；新局不继承旧事务 |

保留 CJ17 / HCP16 / NPC2：沿用末尾可选字段约定。无 Crest 尾段解码为 null，不给旧日志补造令牌。客机尾段位于已有可选 `gunSoulWorldSequence` 后，只有实际有该水位才允许写 Crest；旧日志的 nullable 未知水位不改为零。网络互通由主控 compat323 约束，旧程序不保证读新版尾段。

`RestoreCrestRecovery` 先构建并验证完整临时绑定表，再一次交换；索引不符不会留下半张表。库存安装后的已有 Commit 保留且重新按绑定应用；已消费的快照不含原 token，替代件不会被消费。事务恢复保留 operation/源楼层，epoch 承接当前会话；主机未提交 Prepare 取消，不重新授权开门。

失败语义遵循真实 ApplyRecoveryInventory：原生库存成功替换后，后续世界恢复失败不会自动复原旧物品。因此 RecoveryCommit 失败出口仅剔除已经离开玩家的精确引用：原生安装前失败保留旧绑定，原生中途失败不按未完成索引绑定新物品，安装成功后其它步骤失败保留仍在身上的新绑定与已提交结果。不得盲目恢复旧索引；原生恢复已有 quarantine/失败记录继续生效。`clientJournalRestoreActive` 期间不准备或消费 Crest，Tick 也不推进，收到 Commit 只保留结果供恢复退出后重试。

真实可达时序：非请求者持有端写 Prepare，主机写 Commit 并开始开门，网络晚到遇到 loading，客机已有 PersistClientRecovery 返回 false，消费暂留；完成新层恢复后重试。同份 prepared journal 恢复原纹章后 Query 可拿到主机旧层 Commit；postdebit journal 恢复则不会再借用新纹章消费。主机分支历史读取只回答 Commit，不把旧物品索引套到当前替代件。

`recoveryRuntimeEnabled` 在产品源码仅有 Reconnect 的 `= true` 初始化，无菜单、ConfigEntry、命令行关闭或其它赋值；设置 false 仅见测试夹具。现有命令行只允许设置 recovery 目录。未增加关闭恢复时绕过持久提交的分支。TickPlayerVitals 在主循环每帧调用，Crest 在 vitals 上报限频前；本次把已提交消费/保存重试移到原 0.35 秒重试节拍，空事务表直接返回，不分配遍历 List。5 秒排队期限仍每帧检查。

## 主控剩余接线

这些文件不在本工作者当前写集中，仍由主控完成：

1. Protocol：0x6C 加 RunScopedTypes，统一 compat323。
2. TransportPolicy：`Row(CrestOfferingWire.Message, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CrestOffering")`。
3. Mod 的 IsCompletePacket case 只检查 `data.Length >= CrestOfferingWire.Header && data.Length <= CrestOfferingWire.Header + 128`；不调用已删除的 Complete。Mod 客机分发和 World 主机分发均调用 `HandleCrestOfferingPacket`，保原认证/准入。Tick 已由 Vitals 接入，不新增第二个 tick。
4. Reconnect 预安装入口：`ApplyRecoveryInventory(player, journal.inventory, journal.gunSoul)` 成功后立即 `RestoreCrestRecovery(journal.crest, player)`。该入口失败清理时可调用 `RetainMountedCrestBindings(player)`，仅剔除不再存活于该库存的引用；不要重绑索引。RecoveryCommit 已处理它自己实际安装和失败分支。
5. HostContinuation 的 RestoreCheckpointPlayer：`ApplyRecoveryInventory(player, saved.inventory, saved.gunSoul)` 成功后立即 `RestoreCrestRecovery(saved.crest, player)`；对应原生恢复失败出口同样保留实际库存语义，可调用 `RetainMountedCrestBindings(restore.player)`。覆盖主机和客机 checkpoint 恢复。

Floors 不改；Abbey 目的地仍由原生主机路线决定。重连/HostContinuation 两个主控入口、外层网络准入及实际客户端保护解除顺序须在集成候选独立核验，专属切片不能代替全产品证据。

## 待独立执行

按集成Environment接线给Crest夹具补RatTrapdoor kind19不可达stub，一旦走到明确失败，不模拟鼠暗门成功。Blockner17、BigShotgun18、RatMaze20与生产一致。完整提取生产TickHostEnvironmentRequests；RatTrapdoor行为由专项测试负责。

所有下列结果均 **NOT RUN**。新增 `-Persistence` 直接编译生产五文件中的载体类、编解码、完整 NpcHostJournal 写入、EnsureNpcHostTransactions 与 RestoreClientJournalTransaction；共用真实 Crest handler/队列/消费逻辑。其它 NPC/钱包/原生库存安装、恢复环境准备和通用库存序列化由夹具提供，文件原子替换使用独占 build 目录下的夹具存储；不使用真实存档、Unity、Steam。测试回归不是实机验收。

覆盖内容：三种载体带尾段/旧无尾段、未知水位、截断与错拥有者/epoch/物品索引、原生捕获替换、绑定整体失败、恢复前/中/后失败、预安装后索引变化、恢复中晚到 Commit、checkpoint 新 epoch、主机分支读回、非请求者 prepared/postdebit journal 在新层恢复及重复可靠 Commit、消费后保存失败的限频重试、真实主机 writer 写盘失败不启动开门。负控移除三种尾段、主机读回、实际安装绑定或失败清理，要求对应行为断言失败。

原机制入口继续覆盖合法确认先于装备上报、主客与非请求持有、同门并发 Unknown、替代件、重复 Commit/Ack、5 秒期限、对话锁、清层及旧视觉终态。`tests/test_crest_state.ps1` 仍转调它；旧 CrestStateTests 只作历史输入。独立执行者另做完整编译和生产 IL 核查：

```powershell
pwsh -NoProfile -File tests/test_crest_offering.ps1 -Mutations
pwsh -NoProfile -File tests/test_crest_offering.ps1 -Persistence -Mutations
pwsh -NoProfile -File tests/test_crest_state_native_il.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -ProductPath '<集成后全量编译 DLL 绝对路径>'
```
