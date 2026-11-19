# #1267 纹章开门消费提交

基线 main `a0ce3631`，工作分支 `fix/crest-offering-commit-20261119`。本轮只实现 Crest 事务、限定环境队列接入、机制回归与本专题；未运行测试/编译、未实机、未部署、未写 Gitea、未推送。原 #1259 的历史离线结果不改写。

当前进度：已勾 0/4（本轮 +0；待共享接线、独立执行及静态核查）。

## 实现约定

- `CrestOfferingWire.Message=0x6C`，版本 1；可靠 Event、run scope。Request/Prepare/Offer/Commit/Ack/Reject/Query/Cancel 使用同一事务 GUID。主机从认证连接取得拥有者身份，不再读取异步 vitals 的装备串证明祭品。
- 请求携带确认时精确纹章的 GUID；主机冻结本次参与者，向各端收集本机第一件纹章的令牌。请求者的 Offer 必须对应确认时那件。非请求者也保存精确引用；不在迟到完成态到达时捕获当前 305。
- 各端的准备记录与精确令牌随已有库存 journal 原子保存。主机将 Commit 写入已有 host journal 后启动原生 Open，并发给参与端。个人消费按令牌映射到原物品，使用原生 RemovePassiveItem；后续替代件没有该令牌，不会被误删。
- 4 秒门终态仅做原生门重放，消费 scope 为空。消费事务不随 ClearEnvironmentState 删除，Commit/Query 可跨层；重连恢复绑定只使用同份库存快照中的被动索引，不按 pickup ID 重找。
- 同门并发请求只让一个事务收集；另一请求收到 Reject，不影响已准备的其它事务。重复 Commit 不重新消费，但重新回复 Ack。
- Crest 请求仍进入生产 HostEnvironmentQueue。主机个人对话期间仅挑出 Crest 请求，保留其它请求相对顺序及原执行条件。队列与收集阶段共享从首次接收开始的 5 秒期限，重试不续期；已持久提交的结果不因超时回滚。
- 复用 `PersistNpcContributionState()`，由其选择既有 client journal 或 host journal。现有 NPC trade/contribution 编码只接纳枪械服务，因此没有把被动纹章冒充成枪械支付，也没有新建磁盘存储系统。

## 主控必需共享接线

下列文件不在本工作者写集中，**本提交不会替主控修改**。缺任一持久化接线不能声称完成换层/重连验收。新类型和方法均定义在 `Crest*.cs`，无需向通用恢复库存增加通用物品令牌。

### 消息

1. `EtgMultiplayerProtocol.cs`：`RunScopedTypes` 加 `CrestOfferingWire.Message`。兼容号由主控统一更新。
2. `EtgMultiplayerTransportPolicy.cs`：增加 `Row(CrestOfferingWire.Message, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CrestOffering")`。
3. `EtgMultiplayerMod.cs` 的完整载荷检查 switch：`case CrestOfferingWire.Message: return CrestOfferingWire.Complete(data);`。
4. 同文件 `HandleWorldPacket(byte[] data, PeerHandle from)`：客户端分发 `HandleCrestOfferingPacket(data, from)`。
5. `EtgMultiplayerWorld.cs` 的 `HandleClientWorldPacket`：主机分发 `HandleCrestOfferingPacket(packet, source)`，保留既有连接认证和 recovery/readiness 准入。需要 ACK/Query 在恢复期间提前接收时，仍调用同一 handler，不另外解释载荷。

Tick 已由本写集的 `TickPlayerVitals` 接入，不需要 Mod 增加第二个 tick；既有 `0x7D` 校验继续用于门终态及拒绝旧版无物品令牌请求。

### 客机 journal

`EtgMultiplayerRecoveryJournal.cs`：

- `ClientRecoveryJournal` 增加 `public CrestRecoverySnapshot crest;`。
- `CaptureClientJournal()` 在捕获 `journal.inventory` 后设置 `journal.crest = CaptureCrestRecovery(player);`。
- `EncodeClientJournal()` 最后写 `WriteCrestRecovery(writer, journal.crest);`。当前可选 `gunSoulWorldSequence` 位于尾部：写 Crest 尾段前必须先写 `writer.Write(journal.gunSoulWorldSequence ?? 0u)`，避免把 Crest presence 当成旧的 uint。
- `DecodeClientJournal()` 在读完可选 `gunSoulWorldSequence` 后、检查 EOF 前调用 `journal.crest = ReadCrestRecovery(reader);`。读方法支持无尾段返回 null，不能给旧日志补造令牌。
- `EtgMultiplayerRecoveryCommit.cs`：仅在实际恢复了该 journal 对应的原生库存后调用 `RestoreCrestRecovery(restore.snapshot.crest, player)`。不要在只恢复世界/位置、保留当前库存的路径上按旧索引绑定。应与同份库存的实际应用分支绑定；后续 pending Commit 在恢复结束后由 tick 应用。
- `EtgMultiplayerReconnect.cs` 还有预先安装库存的路径（基线约 690 行 `ApplyRecoveryInventory(player, journal.inventory, journal.gunSoul)`）：成功后调用 `RestoreCrestRecovery(journal.crest, player)`。相应 `RecoveryCommit.cs` 中仅 `appliedInventory=true` 的实际安装分支需要再次绑定；不能遗漏这个预安装入口。

### 主机 journal

`EtgMultiplayerNpcHostJournal.cs`：

- `NpcHostJournal` 增加 `public CrestRecoverySnapshot crest;`。
- `PersistNpcHostJournal()` 中 `CaptureNpcHostTransactions(journal)` 后设置 `journal.crest = CaptureCrestRecovery(player);`。
- 编码末尾 `WriteCrestRecovery(writer, journal.crest)`；解码末尾、EOF 检查前 `journal.crest = ReadCrestRecovery(reader)`。
- `EtgMultiplayerNpcTradeStorage.cs` 的 `EnsureNpcHostTransactions()`，确认 journal 身份/楼层且成功读入后调用 `RestoreCrestTransactions(journal.crest)`。这是同分支主机提交历史读取，只恢复事务，不把该日志的索引绑定到当前库存。本工作者已在主机请求处理/开始收集前调用现有 Ensure 方法。

### Checkpoint 与 rat worker

`EtgMultiplayerHostCheckpointState.cs`：

- `CheckpointPlayer` 增加 `public CrestRecoverySnapshot crest;`。
- `CaptureCheckpointPlayer()` 获取实际玩家库存时设置 `result.crest = CaptureCrestRecovery(player);`；全新一局仍为空，不继承上局事务。
- `EncodeCheckpointPlayer()` 最后写 `WriteCrestRecovery(writer, player.crest)`；`DecodeCheckpointPlayer()` 在其它尾段后、EOF 检查前读 `player.crest = ReadCrestRecovery(reader)`。
- 主机的 CheckpointPlayer 已携带全队主机提交，不需再给 HostCheckpoint 增加重复的全局副本。

请 rat worker 在 `EtgMultiplayerHostContinuation.cs` 的 `RestoreCheckpointPlayer(saved)` 中，`ApplyRecoveryInventory(player, saved.inventory, saved.gunSoul)` 成功后调用 `RestoreCrestRecovery(saved.crest, player)`；该方法同时覆盖主机与客机恢复。恢复器把事务 epoch 接到当前会话，但保留原 operation/物品令牌。不要写 Floors：本实现不修改 Abbey 目的地、不增加换层拦截。

恢复格式及公共兼容号由主控根据并行更改统一处理；本工作者不修改 Protocol/RecoveryState/短状态。

共享接线后还需在恢复回滚路径确认 Crest 令牌与实际采用的库存快照同时回滚，避免失败的原生恢复留下索引绑定。现有快照已把 Crest 状态封在同一载体，不能另取一份更新或更旧的库存来套索引。

## 待独立执行

机制回归应直接覆盖生产可靠 handler、环境队列、消费和恢复 codec：合法请求先于装备报告、主机/客机/非请求者持有、同门并发、替代件、重复 Commit/Ack、5 秒队列过期、对话输入锁、已提交后清层、恢复到新原生实例、晚到原门终态不消费。

执行者还需做新接线的完整编译和独立静态核查。所有结果当前均为 NOT RUN；无 WINDOW 判定。原实机缺证继续保留。

现役机制入口 `tests/test_crest_offering.ps1 -Mutations`；原 `tests/test_crest_state.ps1` 转调该入口。旧 `CrestStateTests.cs` 保留作历史输入定位，不再用它的旧消费时点证明当前产品；新夹具还覆盖原生观察器的初始 yield/完成、重复、取消与 epoch 失效。旧结果不改写。IL 入口已适配新的提交职责，并增加 `-GamePath` 以支持隔离 worktree。

供独立执行者使用（本工作者未执行）：

```powershell
pwsh -NoProfile -File tests/test_crest_offering.ps1 -Mutations
pwsh -NoProfile -File tests/test_crest_state_native_il.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -ProductPath '<共享接线后全量编译候选 DLL 绝对路径>'
```
