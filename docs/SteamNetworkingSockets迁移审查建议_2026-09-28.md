# SteamNetworkingSockets 迁移审查与下一步建议

审查日期：2026-09-28。审查快照：北京时间 10:04:37。

交付前复核：2026-09-28 10:15:25（UTC+08:00），快照清单中的 159 个文件与工作目录 SHA256 均一致；本文链接已检查。

实施时请同时阅读配套的[代码修改细则](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets代码修改细则_2026-09-28.md>)：其中给出具体签名、替换代码、调用点与测试接线。本文保留缺陷依据和原始证据，不把尚未应用的建议当成已修复。

**结论：迁移基础设施已有实质进展，但目前不能认定 Sockets 首次连接和重连可用。建议先修复下列 5 项 P1 问题，再继续扩大 P2.5 联机验证。现有测试全绿，没有覆盖到产品 adapter、native ABI 与业务入口组合起来的关键断点。**

本文中的 P1/P2 是缺陷严重级别，与实施方案的 P0-P5 阶段编号不同。

## 1. 先看问题清单

| 编号 | 严重级别 | 问题 | 证据与建议归属 |
| --- | --- | --- | --- |
| R01 | P1 | 真实 native 事件泵每次被未初始化的 `structSize` 拒绝；批量参数还存在独立的封送风险 | W01 真 DLL 反例；重开 P2.1/P2.2 的事件泵验收 |
| R02 | P1 | 第一个合法入站连接就被当成重复连接拒绝 | W02，直接执行提取的产品准入方法；修 P2.2c |
| R03 | P1 | `ConnectionToken` 实际等于 context token；同 SteamID 的旧终止回调能摘掉新连接 | W03A/W03B；重开 P2.3 |
| R04 | P1 | 远端关闭后只删 managed 记录，没有释放 native connection | W04；修 P2.1 生命周期，不应只留给业务掉线处理 |
| R05 | P1 | 重连宣告成功，但 `manualPeer` 仍然是旧句柄 | W06，直接执行提取的产品绑定方法；P2.5 前先修 |
| R06 | P2 | SDK 队列满、NoDelay 主动丢弃均被映射为 `Failed` | W05；P3 背压接线前修正底层契约 |
| R07 | P2 | UDP 接受非零 offset，却发送数组开头的数据 | W09，本机 UDP 实包反例；补 P1.5/T27 |
| R08 | P2 | 接收侧缺 lane/token 校验，拒收与无归属包不消耗条数预算 | W08 加源码核查；纳入正在进行的 P2.4 |
| R09 | P2 | SDK 时间戳以首包接收时间作时钟锚点，积压会变成后续包的“未来时间” | W07；P2.4 诊断口径修正 |

W01-W09 中 W03 分为两个观察点，因此共 **10 个反例观察点，10/10 复现**。这不是“10 项产品测试通过”，而是确认这些缺陷表现存在。

## 2. 审查范围与证据边界

- 对照了指定的[实施方案](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移实施方案_2026-09-27.md>)与[进度记录](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移进度_2026-09-27.md>)，检查了 transport、native bridge、SteamBridge、Lobby/Directory、公共收发入口及 UDP。
- 进度文档最新完成项为 P2.3；磁盘代码已包含 P2.4 的批次额度、时间戳与 A22-A24。这部分按“正在实施”审查，不把未写完的阶段当作已交付。
- 目录不是 Git 工作树，无法据 `git diff` 判定每个缺陷由哪次修改引入。本文针对当前代码及其验收缺口，不把所有问题都归因于本轮迁移。
- 按要求先使用 CodeGraph；它提示关键源码已偏离索引，新 Sockets 文件也未有效命中，因此改读磁盘源码，未重建索引。
- 为避免与另一位 agent 争用，保存了 159 个文件的审查快照及逐文件 SHA256；未修改产品源码、原有测试、实施方案、进度文档，未构建或部署游戏 Mod，未启动/终止游戏或切换 Steam 账号。
- 本次自行执行了快照的 Adapter 模式：**A01-A24，24/24 PASS**。另执行了本文反例。进度记录中的历史 R1/R12/R13、Native N01-N10 与游戏冒烟结果属于原记录，本次没有全部重跑。
- 真 DLL 反例仅调用无副作用的事件导出参数校验，不初始化 Steam、不创建 Lobby、不建立真实连接。W09 仅使用本机临时 UDP 端口。其他反例使用现有 DTO 级 FakeBridge。

快照及完整证据目录：

[sns-review-20260928-100437](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review-20260928-100437>)

以下源码行号按该快照定位；同名文件位于快照的 `src/`、`native/`、`tests/` 下。实施时以函数名与最新源码为准。

## 3. 五项优先修复

### R01 [P1] 真实事件泵没有跨过 ABI 参数检查

定位：[PumpEvents](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:307>)、[事件 DTO](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsNative.cs:292>)、[DrainEvents 委托](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsNative.cs:724>)、[native 槽位检查](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2077>)。

当前 `eventBuffer` 是默认初始化的数组，adapter 未设置各元素的 `structSize`，就调用：

```csharp
exports.EgmNet_DrainEvents(contextToken, ref eventBuffer[0],
    eventBuffer.Length, ref count);
```

native 在查询 context 或队列之前，逐槽检查 `structSize`。第一槽为 0，直接返回 `EGMT_ERR_BUFFER_TOO_SMALL(-10)`。adapter 只记 `BridgeErrors/LastError` 并退出本次泵，不向安装流程报告失败，也不消费事件。

**实测 W01：** 用实际 bridge DLL 替换 FakeBridge 的 DrainEvents 委托，运行产品 `PumpEvents`，得到：

```text
adapter-error=DrainEvents failed: EGMT_ERR_BUFFER_TOO_SMALL(-10)
initialized-single-slot-control=-12
```

控制组提供尺寸正确的单槽后返回 `CONTEXT_NOT_OPEN(-12)`，符合本测试没有打开 context 的设定。这证明产品调用卡在更早的参数关，而非 Steam 登录、relay 或 callback 派发。

还有第二个独立问题：`EgmNetEvent` 含 `ByValArray byte[] endDebug`，不是可直接按 native 布局排列的 blittable 结构。`ref EgmNetEvent` 声明的是一个结构，而非 32 个 native 槽位。**只补第一槽的尺寸不能视为完成修复**；native 后续对 `outEvents[i]` 的访问会超出该参数所承诺的单结构内存。本文没有执行危险的多槽越界写来“证明崩溃”。

现有[FakeBridge 的说明和实现](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/FakeBridgeExports.cs:17>)特意只返回一条事件，并且不验证调用者的槽位尺寸，因此 A01-A24 不会暴露这个断点。

建议：

1. 短期先使用严格单槽调用，初始化尺寸并验证真 DLL 路径，恢复可工作的事件泵。
2. 正式批量实现使用明确的连续 native buffer：分配 `EventSize * capacity`、逐槽初始化、通过 `IntPtr` 传入，再按步长复制/解析；或使用经实际运行时验证的数组封送声明。
3. 空泵也断言返回 OK；每次提供 1/2/32 条事件，检查完整内容、顺序、边界与重用后的尺寸。
4. 将持续 DrainEvents 失败接成可见故障，诊断至少输出 `BridgeErrors/LastError`。当前“装载成功 + 无异常日志”不足以说明事件泵健康。

### R02 [P1] 入站去重把待准入连接自身算进去了

定位：[AdmitSteamIncoming](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamBridge.cs:515>)、[HasLivePeerForSteamId](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:413>)。

事件泵先为入站连接创建 `PeerRecord`，其状态为 Connecting，再向业务层发 `IncomingConnection`。业务层随后查询同 SteamID 是否已有活跃连接，查询自然命中当前连接自己；调用者没有排除 `existing == peer`，便执行 `duplicate-connection` 拒绝。

**实测 W02：** 在成员授权为真的边界假件上，调用从源码原样提取的 `AdmitSteamIncoming`：

```text
first-inbound lookup-self=True accept-calls=0
refusal=duplicate-connection:76561198000000002
```

这不是只测了 helper：反例走了实际准入方法。A18 验证“未接受连接也会被查询到”，反而解释了为何 helper 通过、组合流程却失败。

建议让查询显式接收 `excludedPeer`，并查找是否存在任何其他匹配记录。仅检查返回的第一个结果是否等于自己仍不充分：字典先返回自己时可能遗漏第二条重复连接。

验收：首个合法连接恰好 Accept 一次；同 SteamID 的第二条请求只拒绝新增请求，原连接不受影响；两个不同 SteamID 均能通过。

### R03 [P1] 连接代次没有真正绑定到 native 对象

定位：[出站 NewRecord 调用](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:299>)、[已知连接事件分支](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:835>)、[入站 NewRecord 调用](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:827>)。

有两层缺口：

1. 出站把 `result.contextToken`、入站把 `ev.contextToken` 作为 `PeerRecord.Token`，之后对外叫 `ConnectionToken`。同一 context 下不同连接共享此值，并不是不复用的连接身份。
2. 已知 native handle 只有在 SteamID 不一致时才查询当前对象；同一玩家重连时 SteamID 本来就相同，旧事件的 `userData` 完全没有参与判断，旧 `newState` 被直接写进新记录。

**实测 W03A/W03B：** 关闭旧连接、同账号重连并模拟复用 native handle；新连接的实际状态仍是 Connected。注入携带旧 userdata 的终止回调后：

```text
token1=1515847681 token2=1515847681 userdata1=1 userdata2=2
removed-current=True runtime-state=3 queries=0 emitted-attempt=2
```

尤其危险的是 `emitted-attempt=2`：旧 native 回调被套上新记录的代次。上层再检查 Operation/Attempt 已经无法辨别它的来源。

因此 P2.3“回调只当线索，动作一律按当前查询”的描述与实际控制流不一致；A21 主要覆盖了远端身份不一致的分支，没有覆盖同账号重连。

建议：

1. 明确唯一的 connection-token 所有者，context/listener/connection 分开；按方案优先让 bridge 持有真正不复用的连接令牌及 native handle 绑定。
2. 建连时原子安装正数 token；入站认领时从 listener 标记转换为该连接独立 token，不能让所有入站长期共享 listener userdata。
3. 回调、当前对象查询、记录及消息 userdata 联合校验。userdata 不匹配或尚未安装时按当前对象确认，不将历史终态赋给现有记录。
4. 上层过期代次事件应明确早退；目前 `HandleSteamSocketsEvent` 的 stale 分支只计数，仍可能落入后续分支。

验收要包含同 SteamID/不同 SteamID、同 native handle/不同 handle、旧 Connected/旧 terminal、入站 userdata 安装前快照、跨 context 重装。只测试不同身份矛盾不能关闭 T03-T05。

### R04 [P1] 终止事件只移除 managed 映射，native 句柄仍留着

定位：[HandleEvent 的 terminal 分支](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:872>)、[Release/CloseRecord](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:986>)。

terminal 分支入队后直接 `Release(record)`，只从两个字典删除记录；真正的 `EgmNet_CloseConnection` 只在 `CloseRecord` 里调用。记录一旦被摘除，后续 `Close(peer)`、`CloseAll`、adapter `Dispose` 都找不到它。

固定 SDK 的[连接终止契约](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/include/steam/isteamnetworkingsockets.h:998>)要求收到 ClosedByPeer/ProblemDetectedLocally 后仍显式 Close 以释放本地资源。产品 native bridge 的 CloseConnection 也按此实现。

**实测 W04：** 远端关闭后依次执行 Pump、Close、CloseAll、Dispose，native fake 的 Close 调用次数仍为 0，句柄仍存在。

bridge 的 `CloseContext` 最终可能清理已跟踪的残留连接，所以这里不是断言“进程退出后仍泄漏”。问题在于正常长生命周期 context 下无法及时回收；其 tracked connection 表上限为 128，反复掉线可能累计占用。

建议先通过 R03 的所有权校验，再对当前已终止连接执行一次 native Close，最后摘除映射。不要无条件 Close 旧回调里的原始 handle，否则会反过来关闭新连接。

另外，adapter `CloseAll` 先关 listener 再逐连接关；[SDK 声明](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/include/steam/isteamnetworkingsockets.h:193>)关 listener 会非正常关闭其入站连接。应先停准入，再对连接做可归账的 Close，随后释放 listener/poll group，并覆盖 SDK 隐式关闭与重复关闭的行为。

验收：remote-close、local-problem、主动 Close、超时、退房、部分失败各自恰好释放一次；资源回到会话前基线，不依赖整个 context 卸载。

### R05 [P1] 重连成功分支没有重新绑定新 PeerHandle

定位：[CompleteSteamClientBinding](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamBridge.cs:582>)、[ReconnectCurrentClient](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerReconnect.cs:538>)。

`recovering == true` 时仅清 `helloTimer`、调用 `NoteReconnectEstablished`，随后返回；真正的 `SetManualPeer(target)` 位于其后。新 adapter 每次连接都会分配新的进程唯一 PeerHandle，不能沿用旧 Legacy “同 SteamID 还是同句柄”的假设。

**实测 W06：** 执行原样提取的产品绑定方法，新连接确实 Connected，仍得到：

```text
reconnect-established=True still-bound-old-peer=True bind-calls=0
```

后续发给旧 manualPeer 的流量无法到达新记录；新连接来包也可能与客户端保留的旧来源句柄不匹配。并且现有 `ReconnectCurrentClient` 要求 `manualPeer.Equals(target)`，不能直接指望它接受新句柄。

建议新增明确的“相同稳定参与者/host，替换 transport peer”恢复步骤：保留恢复账本与会话身份，迁移相关 peer 绑定，作废旧连接的待发队列/序列空间，再推进恢复握手。不能为了换句柄把整个恢复状态清成首次加入。

验收：新 HELLO 目标是新 peer；旧 peer 不再发送；相同恢复事务不重复应用；新 peer 上的 baseline 确实安装后才恢复业务阶段。

## 4. 契约与诊断修正

### R06 [P2] 错误分类尚未实现真正的 SDK 背压语义

定位：[TrySend 的结果分支](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:709>)。

只有 `messageNumber == 0` 返回 WouldBlock，所有负结果均 Failed。但 adapter 每次只发一条消息，SDK 的 0 表示“同批中同连接前一条失败，后续未尝试”，不是正常队列满的反馈；单条提交不能用它代表实际背压。

**W05：** 注入 SDK `LimitExceeded(-25)` 和 `Ignored(-41)`，产品均返回 Failed，WouldBlock 计数为 0。对照固定 SDK 的[发送错误契约](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/include/steam/isteamnetworkingsockets.h:262>)与[批量返回语义](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/include/steam/isteamnetworkingsockets.h:294>)。

建议至少实现 LimitExceeded -> WouldBlock、合法 NoDelay 的 Ignored -> Dropped、参数错误 -> InvalidPacket、连接不可用 -> NotConnected，并保留原始 native 原因。最好由 bridge 统一映射成稳定自有状态码，避免业务层重复依赖 SDK 数值。

当前 native 使用 SDK165 的 `bDeleteFailedMessages=false`，依据消息指针是否被置空管理所有权，这部分不应误改成旧版本“全部无条件交给 SDK”的假设。错误码映射与所有权处理分别测试。

`SendTo` 仍返回 void，outbox 无法得知是否提交成功，这是明确待做的 P3/P4 接线；应继续保留在待办，不把有 `SendResult` 枚举算成背压已闭环。

### R07 [P2] UDP 没有兑现公共接口的 offset

定位：[UdpTransport.TrySend](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerUdpTransport.cs:165>)。

参数校验允许非零 offset，但发送调用仍为 `client.Send(buffer, count, peer.endpoint)`，忽略 offset。

**W09 本机实包：**

```text
input=10,11,20,21 offset=2 count=2
expected=20,21 actual=10,11
```

目前公共 `SendTo` 传 offset=0，所以不能据此断言现有所有 UDP 游戏流量均损坏；但公共契约与方案 T27 未满足，未来切片/池化调用会直接发错数据。由于没有 Git 历史，本项归为“本轮契约验收漏检”，不声明是迁移新引入。

建议使用支持 offset/count 的底层发送重载，或只对非零 offset 复制精确子段。测试应比较接收的实际字节，不只检查签名、越界参数和 Sent 返回值。

### R08 [P2] 接收校验与帧预算仍有缺口

定位：[Receive 批次处理](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:569>)、[PumpReceive](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:4624>)。

native 已提供 lane、connectionUserData，adapter 却仅凭 raw connection handle 映射 peer 并分配数组，没有核验 lane 范围及 token。**W08** 注入 lane=99，得到 Packet 且 peer 有效。此反例证明 transport 元数据校验缺失，不等于已经绕过所有 gameplay 授权。

另外，`Rejected`、`!from.IsValid`、授权失败三条路径均直接 continue，不增加 `processed`；下一轮 `remaining = MaxDatagramsPerFrame - processed` 仍不变。批次大小有限，不等于整帧消费的非法条目总数有限。现有 hard deadline 能限制时间，本文不将其描述为无限循环，但方案的 attempts/条数上限仍未成立。

建议：

1. 将“native 实际消费数”“staging 交付数”“handler 已处理数”分开；拒收同样消耗物理读/attempt 预算，staging 排出不重复计物理读。
2. 在进入 gameplay 前验证当前 peer 绑定、连接状态、userdata/token、长度、lane，失败有独立计数。
3. 增加全非法批次、全未授权、混合批次、额度只剩一条、staging 非空但 SDK 空、关闭后旧 staging 等测试。
4. 测试应覆盖 `PumpReceive + adapter` 组合，而不只是 A22 的单次 `slotCount` 上限。

### R09 [P2] 时间戳锚点取错，且业务泵仍未使用接收时间

定位：[ReceiveTimestamp](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:614>)、[业务泵延迟统计](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:4728>)。

当前偏移为 `clockNow - firstMessageReceivedTime`，把“首包在队列里等了多久”混进两个时钟的偏移。

**W07：** 首包在 SDK 时间 5s 到达，到 SDK 时间 10s、本地时间 100s 才处理。当前实现把首包换算为 100s，积压年龄变成 0；下一条刚到达的消息被换算为 105.1s，而本地仅 100.1s，产生 5s 的未来时间。

应从 SDK 的当前 `GetLocalTimestamp` 与本地单调时钟配对采样得到偏移，而不是用某条消息的历史接收时间代替“SDK 现在”。建议用本地调用前/后的时间界定采样误差。

修正 adapter 后还要继续接入业务统计：当前 PumpReceive 忽略 `received.receivedAt`，立即处理路径仍写 `pendingDatagramQueueDelay = 0`，deferred 也从取包时才开始计时。只增加字段和 A24 不能算 §8.5 完成。

## 5. 对进度记录的建议调整

| 实施阶段 | 本次判断 | 建议记录方式 |
| --- | --- | --- |
| P0 native/ABI/探针 | 有实际 native 库、SDK165 头文件、历史探针/SocketPair/自连证据；这些不能替代产品 managed 调用链 | 保留已取得的证据，同时将“产品 adapter 到真 bridge 集成”列为未通过 |
| P1 公共接口与 metadata | 新旧 transport capability 已接入发布、目录和 LobbyEnter；六键旧格式/八键新格式分开解析 | 保留进度；补 R07 与真实 send-result 契约用例，不宣称全部公共行为已验证 |
| P1.3 策略表 | 已有正式目标表与兼容档；当前业务仍用兼容档，这与阶段安排一致 | 明确“表已建立，正式发送策略未启用”，不要用 68 行覆盖等同全 opcode 正式策略 |
| P2.1 adapter | 24 项离线用例通过，但 R01/R03/R04/R06 显示核心契约仍有缺口 | 标为“实现存在，关键验收待补”，不撤销已通过的局部测试 |
| P2.2c 会话接线 | R02/R05 直接阻断首连/重连组合流程 | 重开准入与绑定验收 |
| P2.3 旧事件隔离 | 同 SteamID 重连反例明确失败 | 不宜继续标为行为已完成，补同身份/句柄复用测试后再关闭 |
| P2.4 | 代码已先于进度文档出现 A22-A24，仍在开发中 | 将 R08/R09 作为当前阶段修正项，区分“代码已加”与“集成生效” |
| P2.5 | 进度已明确未通过真实 Sockets 双端握手与恢复 | 保持未完成；先让产品入口离线组合测试通过，再投入真实账号验证 |
| P3/P4/P5 | 正式 opcode 策略、背压、公平调度、credit、真实四端/弱网/最终 Legacy 清理仍待做 | 不要求现在删掉过渡 Legacy，也不把 UDP 冒烟当成 Sockets 验收 |

值得继续保留的做法：严格 capability 隔离、显式选后端且不静默 fallback、native 收包复制后释放、区分 transport Connected 与业务安装完成、保留应用层事务 ACK、保留每项证据的 `productVerified=false` 边界。

建议在长篇进度文档顶部增加一个简短的“当前可运行程度”表：已验证到哪层、当前阻断项、下一验收命令、对应源码 hash。不要只在历史小节末尾解释限制。

## 6. 推荐的下一轮顺序

1. **先修 R01。** 增加真 DLL 的单槽/多槽参数契约测试与空泵健康检查。未通过前，先不要用游戏画面和无异常日志判断 callback 是否正常。
2. **再修 R02。** 将真实 `AdmitSteamIncoming` 纳入自动测试，避免绕过业务入口直接调用 adapter.Accept 得到误导性通过。
3. **一起修 R03/R04。** connection-token、当前对象校验、terminal Close、资源对账作为同一生命周期提交验证，防止“修泄漏却关错连接”。
4. **修 R05，再补断开范围。** 当前 `HandleSteamSocketsEvent` 已连接后的断开分支只记日志，这一事实进度已坦承；P2.5 必须补主机只移除该 peer、客户端进入 Suspended/backoff，以及新 transport peer 替换旧绑定。
5. **完成 P2.4/R08/R09，顺带补 R07。** 将所有拒收纳入预算；时间戳使用正确时钟并接入诊断；UDP 对实际字节做回归。
6. **进入 P3/P4 前修 R06。** WouldBlock 向 outbox 传播，不出队、不推进 cursor；Control/Event 保留有界重试，State 才按语义 latest-wins；不得提前删应用确认。
7. **最后用产品路径做真实联机。** 首连、重复请求、掉线重连、旧回调晚到、踢人、退房重开均走实际 managed adapter，而不只跑 C++ 探针。沿用已经约定的测试账号/AppID 隔离方式，不影响现有主账号会话。

下一轮还应补两个观察项：

- **事件溢出恢复：** native 队列满只累加 `droppedEvents`；managed 队列满丢最旧事件。当前产品没有将 native overflow 纳入流控/恢复。不能把 Incoming/Connected/terminal 一概视为可丢的诊断事件；溢出后应明确对账当前连接或进入可解释失败。
- **授权与调度：** `IsExpectedSteamMember` 仍会枚举实际 Lobby 成员，部分热路径还构造 List；per-peer/channel 公平调度与接收后的可靠事务保护仍待完成。先修正确性，再以真实测量决定优化，不从 lane 已配置推导 Control 延迟达标。

关于 P0.4 探针：进度记录包含“对多个 SteamUtils 版本调用同一 flat wrapper，直到某个读数等于预期 AppID”的做法。建议单独复核并改为版本与 wrapper 匹配的受支持访问路径；错误版本返回垃圾值，不应以“遍历到一个匹配值”作为 ABI 正确性的终验。本项本次未复跑探针，不推翻已有网络接口测试，也不列为已动态复现的产品缺陷。

## 7. 本次执行结果与复现入口

| 项目 | 本次结果 | 范围 |
| --- | --- | --- |
| C# 5 Adapter 套件 | 24 PASS / 0 FAIL | 快照原有 A01-A24，产品 adapter + 现有 DTO fake |
| W01 | 已复现 | 实际 bridge DLL 的导出调用；无 Steam context |
| W02/W06 | 已复现 | 原样提取的产品准入/绑定方法，周边 Steam/Unity 边界是假件 |
| W03A/W03B/W04/W05/W07/W08 | 已复现 | 原产品 adapter 源码 + DTO fake；不模拟真实网络路由 |
| W09 | 已复现 | 原产品 UDP adapter + 本机临时端口，比较接收字节 |
| 反例汇总 | `REVIEW_SUMMARY reproduced=10/10`，退出码 0 | 退出码 0 表示预期缺陷全部复现，不表示迁移通过 |
| 游戏构建/部署/真实 Steam 双端/弱网 | 本次未执行 | 不与正在开发的 agent 争用游戏和部署产物 |

证据：

- [源码 SHA256 清单](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review-20260928-100437/inputs.csv>)
- [Adapter 24 项结果](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review-20260928-100437/build/next-round/steam-sockets-20260928-100512-093-60d10d84/results.json>)
- [10 个反例完整输出](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review-20260928-100437/review-witnesses.log>)
- [反例源码](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review-20260928-100437/ReviewWitnesses.cs>)
- [从产品提取的方法](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review-20260928-100437/ReviewProductMethods.generated.cs>)
- [复现脚本](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review-20260928-100437/run_review_witnesses.ps1>)

已保存的 native DLL SHA256：

```text
673025B083A6A0CEBCE318A38860D24F66338F247CBECA465B7DEFA0C7EF332F
```

重跑本次冻结快照，不会修改产品源码：

```powershell
$review = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\sns-review-20260928-100437'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$review\run_review_witnesses.ps1" -BridgePath "$review\native-binary\etgm_steamnet_bridge.dll"
```

该脚本验证的是冻结快照；修复后验收需要针对新源码建立新快照，并把这些“缺陷见证”改成期望正确行为的回归断言，不能用旧快照重跑代替新版本验收。

**最终建议：保留已完成的迁移基础，不推倒重来；优先补齐跨层调用的真实契约测试，让“native API 可用”“adapter 可用”“游戏会话可用”成为三层独立证据。**
