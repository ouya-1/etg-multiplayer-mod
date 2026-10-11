# SteamNetworkingSockets 第二轮复审与修改细则

日期：2026-09-28。接续上一审查会话中断后的工作。

**结论：上一轮 R01-R09 的修复已有实质进展，不应推倒重做；但目前仍不是“只差第二账号测试”。本轮确认 4 组问题，其中 3 组 P1、1 组 P2，新增 5 个缺陷观察点全部复现。P4 和 P3 的部分故障恢复仍需代码修正。**

本次只新增文档、独立审查夹具和测试证据，未修改 `src/`、正式 `tests/`、native 源码、原进度或旧建议文件；未部署、运行游戏、切换账号或安装虚拟机。

配套：

- [第二轮新会话接续提示词](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets第二轮新会话接续提示词_2026-09-28.md>)
- [虚拟机双账号测试方案](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets虚拟机双账号测试方案_2026-09-28.md>)

## 1. 审查基线与证据边界

沿用旧会话在 19:01 建立的冻结快照：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\sns-review2-20260928-190127
```

原始清单有 413 个文件；接续时 19:12:35 核对，全部与工作目录 SHA256 一致。CodeGraph 已优先查询，但相关文件被标记为索引后变化，故按当前磁盘源码复核。本文行号针对这份源码，后续实施须按符号重新定位。

交付前复核：2026-09-28 19:22:20（UTC+08:00），413 个原始文件仍全部一致；三份新文档的本地链接与代码块检查通过。

该轮进度最新候选为 `r8-22e60a58fc48-p79-53e4b4`，协议 79、recovery 6；bridge ABI 4、27 exports、29 DTO。原进度中的构建、R12/R13 和 Steam POC 是历史证据，不能写成本次全部复跑。

### 本次及接续前已留存的执行结果

| 验证 | 结果 | 范围 |
| --- | --- | --- |
| Adapter 既有套件，本次复跑 | 60 PASS / 0 FAIL | 产品 adapter + DTO fake，不是真 SDK 路由 |
| Native loader，本次补齐后复跑 | 10 PASS / 0 FAIL / 0 BLOCKED | 真 bridge DLL 装载、stamp、导出、ABI、错误路径；未建立 Steam 会话 |
| 绑定入口 B01-B06，本次复跑 | 6 PASS / 0 FAIL | 原样抽取产品方法；恢复内部等仍为桩 |
| 发送边界 D01-D06，本次复跑 | 6 PASS / 0 FAIL | 原样抽取发送方法 |
| 准入 A53-A56，接续前快照证据 | 4 PASS / 0 FAIL | 产品准入入口 + fake |
| 检查点 C01-C05，接续前快照证据 | 5 PASS / 0 FAIL | 原样抽取检查点发送方法 |
| 本轮新增 W201-W205 | reproduced=5/5 | 缺陷见证；退出码 0 意味着缺陷复现，不意味着产品通过 |
| 游戏全量构建、部署、真实双账号、虚拟机 | 本次未执行 | 不影响用户现有运行环境 |

Native 首次快照运行的 N07 是 BLOCKED，因为快照漏了 `etgm_bridge_probe.exe`，不是产品失败。本次只补复制该 EXE，并另存 `supplemental-probe-input.csv`，随后 Native 10/10。没有启动该探针去登录 Steam。

## 2. 问题总表

| 编号 | 严重度 | 结论 | 证据 |
| --- | --- | --- | --- |
| S2-01 | P1 | 本地待提交高水位挡住自身排空；整份 snapshot 被当成短期待提交窗口，大快照无法启动 | W201/W202 + 产品调用链 |
| S2-02 | P1 | 全局 ActiveCount 闸门破坏 per-peer 隔离；挂起 transfer 绕过跨楼层回收并永久占位 | W203 + 入口及清理链静态核对 |
| S2-03 | P1 | 主机可靠数据丢失升级只调用清理函数，没有摘连接或关闭传输，恢复没有真正开始 | W205 + 实际调用方契约 |
| S2-04 | P2 | 当前对象已证实归属不匹配后，旧记录仍被认为 Connected，发送继续使用 raw handle | W204 + native 发送实现 |

这些不是把“没有真机证据”当作缺陷。每项都有具体控制流问题；其中运行时触发频率、画面表现和真实网络后果仍未实测。

## 3. S2-01：本地高水位不能阻止既有队列排空

### 定位与原因

- [BaselineTransferTracker.TryOpen](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBaselineTransfer.cs:163>)：把整份 `datagrams` 求和，一次 `TryNotePeerPendingBytes(streamPeer, total, ...)`。
- [本地账本和迟滞](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorkScheduler.cs:844>)：超过 128 KiB 置暂停，低于 64 KiB 才解除，256 KiB 为硬上限。
- [TrySendTo 的 Bulk 闸门](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:5954>)：不仅挡“新增生产”，也挡 `TickGoopBaselineOutbox` 提交已经入账的当前分片。
- [排空与扣账](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:672>)：必须得到 Sent/BufferConsumed 才 `NoteAccepted`，后者才释放 pending。

于是形成确定性停滞：

```text
TryOpen 全量入账 >128KiB
-> PeerPendingPaused=true
-> 发送当前 Bulk 分片返回 WouldBlock，未触及 transport
-> cursor 不动、pending 不减
-> 永远达不到 <64KiB 的恢复线
```

W201 将 129 个 1024B、策略表确认为 Bulk 的 `MsgGoopChunk(0x4E)` 条目入队，跑实际排空方法 120 帧：

```text
pending=132096 cursor=0 sends=0 paused=True wouldBlocks=120
```

W202 的 257 KiB 快照在空账本上也无法打开：

```text
snapshot=263168 opened=False refusedByPeerCap=1 pending=0
```

W202 单独看是上限按设计生效；问题在于产品把“整份不可变快照”同时当成“有界待提交窗口”。相同大小的快照稍后重试仍不可能通过，现路径没有分窗进展或明确的业务级失败处理。

上述条目是用于验证发送调度的合成载荷，不是完整有效 Goop 光栅。W201 的世界包装边界为直通桩，真实 sender、tracker、governor、发送策略/闸门均原样编译。这证明字节账与闸门的闭环错误，不宣称已在游戏内复现 129 KiB 地图。

### 修改要求

1. **区分生产准入与排空提交。** `PeerPendingPaused` 用于限制新的待提交条目进入本地窗口；不能无条件阻止已经入账条目的排空。SDK 拥堵闸门仍应作用于真正的 SDK 提交。
2. 优先在拥有 outbox 的生产端完成本地准入与记账，通用 `TrySendTo` 保留 transport 状态、策略和 SDK 背压。若必须区分提交来源，使用明确的内部枚举/专用方法，不用所有调用者都可随意传的 `ignoreBackpressure=true`。
3. **snapshot 存储预算与 pending-submit 窗口分开。** snapshot 可以共享一次并有独立全局/单快照上限；每 peer 只预装一个有界分片窗口，已接收分片释放窗口后再装下一批。整份快照超过 256 KiB，不等于一次向 SDK 或本地窗口提交超过 256 KiB。
4. 明确新增字段的语义，例如 `nextToStage`、`nextToSend`、`stagedPendingBytes`、`snapshotBytesRemaining`。`TotalRemainingBytes` 不再同时冒充所有预算。
5. 线上的封装字节也要有明确计费口径。当前内层 bytes 和 world envelope 不是同一长度；至少为待提交网络窗口计算真实发送长度，snapshot 内存单独统计。
6. 保留应用级 `BaselineApplied` 窗口，不把 SDK accepted 当成安装完成。不加无上限的队列，也不靠把 128/256 KiB 常量调大“修复”。
7. `TryOpen` 中累计长度改为受检查的 `long` 并校验 snapshot 上限；不会因为引入分窗而允许不受控内存增长。

### 修后验收

| 用例 | 必须断言 |
| --- | --- |
| 129 KiB 健康连接 | 有发送进展，最终发完；本地高水位不自锁 |
| 257 KiB 及大于一窗口的有效快照 | 可分窗发完；pending 始终不越硬上限；不是只验证 TryOpen=false |
| SDK 连续 WouldBlock 再恢复 | 同一分片保留，cursor/窗口不虚减；恢复后继续且不重复扣账 |
| 3 个 peer，其中一个阻塞 | 健康 peer 仍推进，Control/Event 不被本地 Bulk 账阻断 |
| 中途取消/换楼/断连 | 已入账窗口准确释放一次；共享 snapshot 不重复归账 |
| 窗口边界 | 64/128/256 KiB 附近及 world envelope 开销都覆盖 |

不要直接把 W201 的“cursor==0”断言保留在正式回归里。正式测试必须改为期望正确进展，并用修前快照验证该正确断言会失败。

## 4. S2-02：per-peer tracker 被全局入口和遗漏清理抵消

### 定位与原因

- [SendGoopBaseline](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:217>)：任意 transfer 存在即拒绝所有新请求，甚至 requester 是另一个空闲 peer。
- [TickGoopBaselineOutbox](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:637>)：先对 Suspended/Complete 退出，后检查 floor。挂起 transfer 永远到不了 floor barrier。
- [Expire](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBaselineTransfer.cs:321>)：明确跳过 suspended 和未发完对象。
- [DiscardConnectionWork](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:764>)、[ClearGoopBaselineFloorState](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoop.cs:1160>)：没有清除新增的发送 tracker。

tracker 的 `TryOpen` 本来允许 suspended/floorMoved 替换，但产品入口先用全局 ActiveCount 返回，使该分支从真实请求路径不可达。不是直接单测 `TryOpen` 能覆盖的问题。

W203：

```text
旧 floor=1 的 2048B transfer -> NotConnected -> suspended
切到 floor=2，时钟推进到 1000 秒，再跑实际 Tick
active=1 suspended=True oldFloor=1 currentFloor=2 pending=2048 floorBarrier=0
```

这是未回收/永久占位的证据，不是“旧包已发送到新楼层”的证据。实际结果更直接：全局入口还看到 ActiveCount>0，从而可以持续拒绝所有玩家的新基线。

即使不断线，某 peer 发完后等待 Applied 的 30 秒窗口，也会阻止另一个 peer 进入。只把字典改成 per-peer，不等于端到端隔离已经完成。

### 修改要求

1. 去掉“任何 active 都阻止任何 requester”的全局语义，改为按目标 peer/连接代次查当前 transfer；同一快照可给不同 peer 开独立游标，某 peer 的未确认窗口只限制它自己。
2. `goopBaselineServedAt` 的全局节流要区分“昂贵 snapshot 生成”与“向新 peer 开启已有 snapshot”。前者可共用缓存/预算，后者不能被不相关 peer 占位无限挡住。
3. 在读取 Verdict 后，**先按实际 transfer 的 floor/session/连接归属判失效，再处理 Suspended/Complete**。不要只给 Send 状态设置 floor barrier。
4. 在 `DiscardConnectionWork` 或其统一连接退休入口加入发送 tracker 清理。参数至少能核对旧 `PeerHandle`；不能只按 assignedSlot 删除，防止迟到清理删掉同槽位的新连接。
5. 推荐断连即释放旧连接的 pending-submit 字节；稳定参与者/恢复意图可保留，重连建立新 PeerHandle 后重新开 transfer。若选择保留 suspended 对象，必须有明确重绑、超时回收和可达的替换路径，不能停在“以后 recovery 会处理”的注释。
6. 换楼时同步清发送端旧楼层对象；退房/卸载时 AbandonAll。确保离开后不再 tick 的情况下也释放，不依赖下一次 `!hosting` 分支。
7. `BaselineApplied` 应核对当前 peer/连接及 floor/transfer 归属；slot 是调度索引，不是稳定的连接身份。保留旧 ACK 不释放新窗口的断言。
8. 同批补公平排空：先登记所有待服务 stream 的等待，再轮转服务；不能总从最小 slot 开始让它吃完 8 条后结束，后面的 stream 连等待年龄都没登记。

### 修后验收

- A 阻塞/等待 Applied，B 第一次请求，B 仍能开启并完成。
- A 断连未发完，B 正常；A 不重连也不能无限占住 B。
- A 同 slot 换新 PeerHandle，新 transfer 可开；旧断开回调和旧 Applied 不影响新对象。
- Send、Suspended、Complete 三种状态分别跨楼层，旧 pending 与窗口均正确退休。
- 退房/Dispose 时不用再 tick，账本也回基线。
- 3 个健康 peer 的多帧序列记录每 peer 的第一次服务帧和最大等待，测试真实 Tick，不只直接调用 tracker。

## 5. S2-03：可靠丢失升级没有真正断开主机侧连接

### 定位与原因

[NoteUntoleratedDrop](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:6083>) 达 32 次后重置计数，主机侧调用 `TryHoldLobbySeat` 或 `DropConnection`。

但 [DropConnection](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:822>) 的既有契约是：**调用者已移除 peers 映射**，函数负责清理业务状态。证据是 `TickPeerMaintenance`、`HandlePeerLeaveRequest`、`HandleSteamHostPeerDisconnected` 都先 `peers.Remove`。新调用点没有执行这一前置步骤，也没有关闭尚存的 transport。

`TryHoldLobbySeat` 同样假设调用者处理连接映射；它会把 `peer.handle` 清成 default，但不移除字典的旧键。

W205 在正在进行的主机会话中，调用真实 `NoteUntoleratedDrop + DropConnection`，连续注入 32 次可靠本地丢失：

```text
escalations=1 retainedPeer=True connected=True closes=0 lastRx=0
```

夹具的 UI/游戏对象清理、日志和 `DiscardConnectionWork` 是桩；后者真实实现已静态核对，没有移除 peers 或关闭传输。正在运行时 `TryHoldLobbySeat` 的真实首行必定拒绝，夹具固定该前提。

因此当前“升级”能移除显示对象和清业务队列，却仍保留可被流量刷新 lastRx 的连接。远端没有收到传输断开，不能指望靠既有退避自动完成重同步。

### 修改要求

1. 建立一个明确的单连接故障处理入口，或复用现有入口并补齐前置条件：捕获旧 handle/身份，隔离旧流量，按当前映射移除，清 deferred/outbox，checked close 旧传输，保留应保留的参与者/恢复账本，再走业务清理。
2. 不要调用显式离开/踢人的释放座位路径代替“需要恢复”。大厅仍按 30 秒席位保留；运行中按现有稳定参与者恢复契约。
3. **不要直接在 BroadcastPacket 的 foreach 内新增 peers.Remove。** 该函数也调用 NoteUntoleratedDrop；直接同步删除将引入集合枚举异常。建议幂等排队故障动作，在安全汇合点执行，并在当帧将该连接标为不可继续派发。
4. 故障队列以旧连接身份去重；操作执行前核对当前映射仍是原对象，避免重复回调关闭新连接。捕获 handle 必须早于 `TryHoldLobbySeat` 清空它。
5. 关 Sockets 应只关该 peer，不关 listener/其他 peer；关闭失败按已有 fatal 契约处理，不能假报“恢复已开始”。
6. 客户端分支 `NoteSessionFailure` 的后续也要用真实 lobby 状态机验证，不只计桩调用次数。保留原退避，不在收包回调递归 Connect。

### 修后验收

- 32 次到阈值：旧 peers 键移除、旧传输 Close 恰好一次、旧包停止业务派发。
- 31 次：按当前阈值设计不触发升级，计数可见。
- 大厅保留参与者与席位，旧键不残留；进行中不被误判主动离开。
- 从 BroadcastPacket 遍历和 Receive backlog 两个真实调用点触发，无枚举异常/重复清理。
- 其他 peer 继续；故障 peer 在新 handle 上完成恢复握手及基线 Applied 后才回业务阶段。

## 6. S2-04：归属不匹配必须使旧记录停止服务

### 定位与原因

- [HandleEvent 的 Mismatch 分支](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:1213>) 只增加计数。
- [ReconcileOwnedRecords 的 Mismatch 分支](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:1383>) 同样只 continue。
- [IsPeerConnected](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:524>) 与 [TrySend](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:1000>) 仍只检查缓存记录。
- [native SendMessages](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2571>) 按 entry.connection 发送，没有 managed 期望 connection token。

W204 把已连接 native fake 对象的 userdata 从 2 改为 102，执行正常 Pump 的当前查询后：

```text
contradictions=1 connected=True send=Sent nativeSendDelta=1 oldToken=2 currentToken=102
```

此用例证明“已经确认归属矛盾仍继续服务”，不证明真实 Steam 正常运行必然出现 userdata 被外部更改。故按有明确前提的 P2 处理，不宣称已发生跨账号数据泄漏。

### 修改要求

1. 区分 **旧快照与当前记录不符** 和 **当前对象与记录不符**：前者应忽略旧事件，后者应隔离/退休旧记录。不能为防止旧事件误伤而连已经证实失去归属的记录也保留为 Connected。
2. Mismatch 处理要使 `IsPeerConnected`、准入重复检测、发送和 staging 交付立即停止承认旧 peer；清旧 staging 和条件删除映射，向上层至多报告一次本地归属失效。
3. 不使用无保护的 raw Close 关闭不属于自己的对象。token 不同的情形可以仅退休 managed 记录；对需要清理的对象，只允许 native checked 路径核实归属后操作。
4. `TryAcceptIncoming` 也应在使用旧记录操作 raw handle 前验证当前归属。当前 native accept 没有 expected-token 字段，不要误以为 checked close 已经保护所有操作。
5. 若要覆盖“最后一次查询以后、发送以前”的竞态，应在 native send/accept 入口增加 expected-token 校验。它是 ABI 变更，须同步 C 头、managed DTO/委托、layout、loader、fake、probe、build stamp 和错版拒绝用例。不要只改一端。
6. 不必为了热路径安全每次无条件多次查询；先把已观察到的 Mismatch 正确失效，再明确由哪一层保证原子归属。

### 修后验收

- 当前 token 不匹配：旧 peer 立即不可发，native send 调用数不增加，新对象不被错误关闭。
- 当前 identity/listener 不匹配：同样不继续承认旧 peer；分类计数明确。
- 仅旧回调 token 不匹配、当前对象仍正确：不得关闭健康连接，原 A29 等继续通过。
- Mismatch 后允许合法新对象重新认领，不永久被旧 byNative/duplicate 表挡住。

## 7. 对旧修复与进度的评价

| 项目 | 本轮判断 | 建议记录 |
| --- | --- | --- |
| R01 事件泵 | 单槽 structSize、错误闩锁已有实现及回归 | 保留离线通过 |
| R02 首连误拒 | 排除自身和真实准入方法测试已补 | 保留离线通过 |
| R03/R04 token/释放 | native 分配、Claim、checked close、条件删除有实质修复 | 保留修复，同时以 S2-04 补当前归属失效路径 |
| R05 重连绑定 | 显式换 peer、稳定 host 校验已接入 | 保留局部证据；不能把带恢复桩的 B05 当作完整恢复验证 |
| R06/R07 | SDK 结果分类、检查点 cursor、UDP offset 已有代码/证据 | 保留；不要因返回类型改变就认定所有生产者闭环 |
| R08/R09 | 接收计数、token/lane、时钟对钟等已补 | 保留；真实 PumpReceive + adapter 组合和时间预算仍需测 |
| P3 | 策略表/边界有离线证据 | 故障升级重新打开 S2-03，不改成整体未实现 |
| P4 | tracker/governor 单测通过，实际闭环存在 P1 | 标记“局部离线通过，S2-01/S2-02 未通过” |
| T01-T28 | 24/28 是该追踪表所选局部证据数量 | 不是整个产品 24 项完整验收；新增组合断言单独追踪 |
| P5 | 仍缺真实环境及运行时门 | 不切默认、不先删除 Legacy |

建议原进度顶部增加这 4 项修复状态、当前候选、源码 hash、下一条可执行验收命令。历史 PASS 保留；不要改旧日志让它看起来从来没失败。

此外，以下是待补证据，不冒充本轮已复现缺陷：

1. managed 事件队列满时 `Enqueue` 会丢最旧事件，IncomingReported/ConnectedReported 不回退；native 也有 droppedEvents。A63 只把关注的入站放在队尾，不能证明关键事件被丢后仍能恢复。补丢 Incoming、Connected、terminal 三类及 native overflow，明确重建/失败策略。
2. 真实 PumpReceive 与 adapter 组合的拒收条数、staging、hard deadline 和队列溢出升级；不要只有单次 SetReceiveBatchLimit。
3. 所有不可丢 Control/Event 生产者面对本地 WouldBlock/Failed 的处置。签名返回 SendResult 不等于所有调用者都消费了它；保留已有业务重试，不盲目给全部消息再加一层重传。
4. T26 的 Sockets 部分安装失败，以及真实恢复内部和基线重新开启；这些多数仍可通过更深的抽取夹具推进，不必全等第二账号。

## 8. 推荐实施顺序

1. 用新候选冻结基线，保留已有 60/10/4/6/5/6 套件和本轮见证。
2. S2-01 与 S2-02 同一主题连续修：分离生产/排空、snapshot/窗口、per-peer 准入、floor/connection 清理、公平 Tick。
3. S2-03：以安全汇合点执行单 peer 故障动作，补真实触发路径测试。
4. S2-04：归属矛盾失效和操作前校验；必要时同步 ABI。
5. 通过修前失败/修后成功的组合断言，再跑既有回归、BuildOnly 和候选契约门。
6. 建立宿主+虚拟机双账号 AppID 480 环境，先验证产品 managed adapter 到真 bridge，再验证真实账号传输。
7. 获得有效 EtG 许可与可用渲染后才测 311690 游戏流程；两端不是四端，单机 VM 也不能代替跨公网弱网矩阵。

## 9. 复现与结果入口

- [原始 413 文件清单](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/inputs.csv>)
- [Adapter 60/60 结果](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/build/next-round/steam-sockets-20260928-191704-754-7952a715/results.json>)
- [Native 10/10 结果](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/build/next-round/steam-sockets-20260928-191704-803-0c5565c6/results.json>)
- [补入探针 hash](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/supplemental-probe-input.csv>)
- [W201-W205 完整输出](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/build/next-round/review2-witnesses-20260928-191641-869/run.log>)
- [见证源码](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/Review2Witnesses.cs>)
- [原样抽取的产品方法](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/build/next-round/review2-witnesses-20260928-191641-869/ProductMethods.cs>)
- [见证编译输入 hash](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review2-20260928-190127/build/next-round/review2-witnesses-20260928-191641-869/inputs.csv>)

重跑冻结见证：

```powershell
$review = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\sns-review2-20260928-190127'
& "$review\run_review2_witnesses.ps1"
```

本次见证首跑 3/4，是夹具把 GoopOps `0x48` 当成了 Bulk，实际它是 Event。修正为 GoopChunk `0x4E` 并增加策略断言后 4/4；补 W205 后 5/5。错误尝试日志保留，不将其记为产品回归。

修复实施时必须针对新源码编译“期望正确行为”的测试；重跑这个旧快照永远只是在重现旧问题。
