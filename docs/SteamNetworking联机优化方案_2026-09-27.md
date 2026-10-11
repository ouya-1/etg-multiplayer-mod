# 挺进地牢联机 Mod：Steam Networking 优化方案

> **实施顺序已被新版取代。** 根据后续要求，迁移已弃用的 `ISteamNetworking` 是必做主线，不再以“先优化 Legacy、以后再考虑迁移”为执行方案。请以 [SteamNetworkingSockets 迁移实施方案](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移实施方案_2026-09-27.md>) 为准。本文保留为早期源码调查资料；下文原有优先级和阶段顺序不再作为实施依据。

编写日期：2026-09-27，Asia/Shanghai。

范围：**只分析当前工作目录中的联机 Mod 源码，并对照 Steamworks 官方网络文档。** 本文是实施方案，不是已完成的优化报告。

其他会话正在修改其他方向的 bug，属于正常并行开发。本文不将源码、build、已安装 DLL 的差异列为问题，不要求同步部署，也不以历史日志推断当前源码仍存在同一缺陷。本文只新增方案文档，不修改产品源码。

**结论：有优化空间，但当前最有价值的工作不是立即替换 Steam DLL。应先修整现有传输热路径、可观测性和流量调度，再经过兼容性验证引入现代 Steam Networking API。地图一致性和事务正确性仍由 Mod 负责，SDR 不会自动解决。**

## 1. 执行摘要

建议按以下顺序推进：

1. **先在现有后端减轻主线程负担。** 优化逐包重复的 Steam 成员校验、重复可读探测、固定顺序扫通道，以及旧积压抢占新控制消息的问题。
2. **把流量按语义治理。** 状态保新、事务保正确、基线保进度；发送端同时考虑 CPU 预算、字节速率、对端处理能力。
3. **改善建连和重连。** 不让首次 HELLO 与可过期姿态共用无差别 `UnreliableNoDelay`；拆分路由就绪、业务握手、基线安装等阶段。
4. **独立验证现代 API 可用性。** 当前源码依赖游戏原有 Steamworks 绑定，实际调用的是旧 P2P 接口；新增 Messages、Sockets、Utils 时应先验证绑定、ABI 和生命周期，不假定可直接替换。
5. **验证通过后优先考虑 Sockets。** 当前是主机加三个客户端的拓扑，已有 `PeerHandle` 和恢复状态机，适合显式连接、状态回调、批量接收和 lanes。Messages 是低改动替代方案，不是性能更差的方案，也不要求先迁 Messages 再迁 Sockets。
6. **用真实四账号、四机器验收。** 本机四开、API 返回成功、允许 relay，均不能替代真实 SDR 路由和长时间联机证据。这是未来优化的验证要求，不是要求现在停止其他会话或统一部署。

### 1.1 优先级定义

| 优先级 | 本文含义 |
| --- | --- |
| P0 | 测试可信度与正确性前置条件；未满足时不发布优化版 |
| P1 | 第一批性能、可诊断性和弱网稳定性改造 |
| P2 | 依赖前序基础或现代 API 的较大改造 |
| P3 | 收益尚不明确、暂不进入主线的方向 |

### 1.2 优化清单

| 编号 | 事项 | 优先级 | 可在旧后端实施 | 核心验收 |
| --- | --- | --- | --- | --- |
| N01 | Steam 成员授权缓存与单次准入判定 | P1 | 是 | 稳态成员 SDK 查询不随包数增长；撤权测试不回归 |
| N02 | 接收结果语义、公平调度、减少探测 | P1 | 是 | 持续控制流和旧积压下其他流仍有进度 |
| N03 | 首包与关键控制发送策略 | P1 | 是 | 冷启动、路由未就绪和重连握手不依赖偶然重发 |
| N04 | 按 peer 的发送节流与明确背压 | P1 | 是 | 慢客户端不拖垮其他客户端；队列有界 |
| N05 | 基线分片定向修复、安装确认与信用窗口 | P1/P2 | 是 | 丢少量分片不反复全量广播；只在安装完成后解锁 |
| N06 | 网络、队列、主线程分层诊断 | P1 | 是 | 一次掉线可区分收不到、拒收、积压、未应用 |
| N07 | 缓冲区生命周期和分配优化 | P2 | 是 | 无提前归还、长度错误和重复释放；分配量下降 |
| N08 | 现代 Steam API 兼容性验证 | P1 前置研究 | 不改旧后端 | 类型、ABI、生命周期、真实双端验证全部通过 |
| N09 | Sockets 后端、lanes、批量收发 | P2 | 否 | 与旧后端业务结果相同，弱网队列与帧时改善 |
| N10 | 自适应显示缓冲、状态带宽分级 | P2 | 是 | 抖动改善且碰撞、命中、跨房间行为不回归 |
| N11 | 连接恢复和安全生命周期统一 | P1/P2 | 部分 | 旧回调/旧包不能影响新会话；失败原因准确 |
| N12 | 地图/内容一致性的联动回归边界 | 回归要求 | 是 | 网络改造不破坏既有生成与就绪屏障，不重复其他方向修复 |

## 2. 当前基线与证据边界

### 2.1 当前源码事实

| 源码位置/对象 | 读取到的实现 |
| --- | --- |
| 协议 | `WireProtocol.Revision = 79`，`DatagramBudget = 1200` |
| Steam 数据通道 | `SteamNetworking.SendP2PPacket / ReadP2PPacket` |
| Steam 可靠性 | 全局 `ReliableMode`；默认四类通道均为 UnreliableNoDelay |
| 后端抽象 | `ITransport`，已有 UDP 和 Legacy Steam 实现 |
| 成员准入 | 实际 sender SteamID、Lobby 成员与稳定参与者绑定 |
| 当前编译脚本 | Windows Framework 编译器，`-langversion:5`，引用游戏自带程序集 |
| 现代 API 改造 | 需要新增适配与生命周期验证，不能视为已实现能力 |

**本文以当前工作副本为准，不评价安装状态。** 行号仅用于定位分析时读到的实现；其他会话继续修改后，实施者应按函数名重新确认相关代码，不要求冻结整个工程。[C01][C03][C09]

### 2.2 已有架构值得保留

```text
Steam Lobby：发现、邀请、成员及房间元数据
                   |
会话握手：参与者、槽位、进程代次、楼层、恢复与内容约束
                   |
玩法：状态快照 / 事件事务 / 世界基线 / 持久化检查点
                   |
ITransport + PeerHandle + ChannelId
          |                          |
      UdpTransport             SteamP2PTransport
                               旧 ISteamNetworking
```

当前已经具备：

- `ITransport`、不透明 `PeerHandle`、Control/State/Event/Bulk 分类，不必重建整个网络层。
- Steam 数据来源以实际收包返回的 SteamID 为准，结合 Lobby 成员和参与者绑定做校验。
- 应用事务身份、去重、提交前缀、恢复和持久化语义，不只是简单“收到就执行”。
- `FrameWorkGovernor` 的整帧预算、部分按类别和 peer 的公平调度、批量窗口。
- 200 数据报/帧、接收软预算 2ms、硬停止检查 3ms，及 1024 包/2MiB 的延迟队列。
- 三样本位置历史、序号拒旧、有限外推；玩家网格发送已有 latest-wins 思路。
- Goop 基线分片、哈希、缓存重播、限速、分帧安装等机制。

因此，不建议重新发明可靠 UDP、全面改锁步、重写存档恢复或一并换游戏权威模型。[C04][C05][C06][C07][C08]

### 2.3 结论强度

下文明确区分三种表述：

- **代码事实**：当前函数的调用、分配、循环顺序、常量与返回值语义。
- **可优化风险**：由实现推导出的条件性问题，例如持续流量下可能饥饿；不等于已经取得实测性能损失。
- **实施建议**：需要未来通过契约、集成和真实 Steam 测试验证的改造。

历史 bug 是否已被其他会话修复、当前 DLL 是否同步，都不作为本方案的问题项。地图和 Boss 等其他方向只保留网络改造必须遵守的回归边界。

## 3. Steam 官方文档对本项目的实际含义

| 官方说明 | 对本 Mod 的判断 |
| --- | --- |
| `ISteamNetworking` 已弃用，官方建议迁移新接口 | 存在长期维护风险，应安排迁移验证；不是宣称旧接口今天已经不可用 |
| Messages 建立在 Sockets 的同一底层之上，路由和发送效率相同 | 不应宣称“用了 Sockets 天然比 Messages 快”；选型取决于控制和可观测需求 |
| Messages 适合 UDP 式按身份发送 | 对现有 `TrySend(PeerHandle, ...)` 改动较小，但会话成功/关闭反馈较弱 |
| Sockets 有显式连接、poll group、连接状态、lanes | 对 1 主机 + 3 客户端及恢复流程更合适，前提是本机 SDK 桥接可行 |
| 可靠有序只在规定范围成立；跨 channel/lane 不保证全局顺序 | baseline、spawn、state、remove 仍需自身依赖和序号，不能用“先发送”代替 |
| `NoDelay` 是无法及时发出时允许丢弃，不是保证低延迟送达 | 适合会过期的状态；不应无差别用于首次握手和一次性命令 |
| `NoNagle` 与 `NoDelay` 不同 | 前者避免额外聚合等待，后者涉及丢弃；可靠消息不可使用 `NoDelay` |
| `InitRelayNetworkAccess` 可提前启动中继网络初始化 | 新后端可在网络入口预热并观察就绪状态，旧绑定没有此入口 |
| 新 API 的大消息支持分片，仍可能存在排队或整消息丢失 | 不能把所有基线直接改成超大消息，仍需资源上限与分帧安装 |
| 开源 GameNetworkingSockets 不包含 Valve 中继访问 | 不能通过下载开源库就承诺免费 SDR 接入 |

来源：[S1][S2][S3][S4][S5][S6][S7]。

### 3.1 SDR 能做与不能做的事

SDR 可以改善部分网络路径、减少直接暴露地址的需求、协助连接及提供传输层保护。实际延迟和稳定性必须在目标网络测量，不能承诺“必然更快”或“固定降低百分之多少延迟”。

SDR 不执行本地 Unity AI、地图生成、反序列化、主线程消息处理、实体创建或事务提交。主机一帧卡 100ms、生成输入不一致、基线尚未安装，换中继不会自动修复。

`AllowP2PPacketRelay(true)` 只是允许旧接口使用中继，不是“本局已使用 SDR”的证据。旧接口的 `m_bUsingRelay` 可作为旧会话中继观察值，但不应将其等同于现代后端全部路由能力。[C09][S7]

## 4. 第一批：不换 SDK 也能做的优化

### N01. 消除逐包重复的 Steam 成员枚举

**代码事实：**

- `IsActualSteamMember` 查询成员数并遍历 SteamID。
- `IsExpectedSteamMember` 在主机侧还创建 `List<string>`、再次枚举成员并更新 `steamLobby`。
- 主机安装传输时把 `IsSteamControlPeer` 设为 `Authorize`；`PumpReceive` 和 `HandlePacket` 又调用 `SteamPacketAuthorized`。

因此同一个正常包可能经过多次成员读取、SteamID 字符串转换和名单构建。四人规模不大，但乘上高频弹幕和快照后是明确的热路径候选，实际耗时尚需 profile。[C10][C11][C12]

实施：

1. 由 Steam Bridge 维护最多四名成员的只读授权快照，含 Lobby ID、owner、操作代次、成员集合、保留席位、移除状态和快照版本。
2. 创建、加入、成员变化、踢人、离房、owner 变化和恢复操作驱动更新；以低频重新核对弥补漏回调。
3. 已建立会话的逐包路径只读快照并校验实际 sender、会话/进程/槽位，不再每包枚举 Lobby。
4. 新成员准入、首次 HELLO、恢复换绑等低频边界仍执行权威成员核对。
5. 已撤权成员立即禁止玩法包，保留既有“只能完成移除确认”的受限路径。
6. 队列条目携带授权版本；出队应用前进行廉价再校验，防止包排队期间玩家已离房。

不是简单“缓存 5 秒就信任”。缓存不确定或已失效时，不扩大权限；必须考虑丢回调、房间切换和保留席位恢复。

验收：稳态 SDK 成员查询次数随回调/核对周期变化，而不随 packets/s 线性增长；成员离开、踢出、重新加入、重复 ParticipantId 的原有用例全部保持有效。

### N02. 改善接收公平性与结果语义

**代码事实：**

- Steam `PendingBytes` 返回第一个可读包的大小，不是队列总字节。
- 接收循环条件读一次 `PendingBytes`，profile 参数又读一次；`TryReceiveSteam` 再从 channel 0 扫描。
- 每次读取从 Control 开始，低编号通道持续繁忙时，高编号通道可能长期得不到读取。
- `PumpReceive` 先处理上一帧 deferred FIFO，旧积压可能先耗尽 200 包或时间预算。
- adapter 拒绝一个来源时返回 `false`，上层把它当作“本帧没有更多包”并停止读取。

这些是可重现的调度/接口风险，不是已测得的平均帧时损失。[C09][C13]

实施分两步：

**第一步，不改 wire：**

- 引入带原因的接收结果，区分 `Packet / Empty / Rejected / Fatal`；拒绝一个包后允许继续有界读取。
- 所有物理读取尝试，包括拒收与超限 drain，都消耗本帧配额，防止无效流量导致无界循环。
- 将“是否有消息”与“队列统计”拆开，缓存一次有效探测结果供紧接的读取使用，保留唯一读取者约束。
- 在 Steam adapter 中轮转起始通道，或使用有界加权轮询；保留控制服务份额，但不允许持续控制流完全饿死 State/Event/Bulk。
- deferred drain 与新流量交替服务；记录最老条目等待时间，而非仅记录队列长度。

**第二步，完善按语义调度：**

- Control 有保留配额与限流。
- State 在通过身份/形状/作用域校验后按实体保留最新有效样本。
- Event 不能因被叫作“非控制包”就随意丢弃；按既有事务/生命周期规则处理。
- Bulk 有最低服务份额、总字节上限和 per-peer 上限。
- 首版继续沿用现有 200 包、2ms/3ms 参数，先验证调度变化收益，再调整预算。

3ms 只是两次操作间的停止检查，不能抢占一个已经运行 10ms 的 handler。超长 handler 必须另做分帧解析/安装，不能声称加预算检查就能硬封顶。

验收用例：

| 输入形状 | 必须观察到的结果 |
| --- | --- |
| Control 持续可读，其他通道也非空 | 所有合法通道在有限帧内获得服务 |
| deferred FIFO 满载，同时收到心跳/终态 | 新控制不被旧 FIFO 长期挡住 |
| 非法 sender 后紧跟合法 sender | 有限配额内可继续读取合法包 |
| 连续非法包/超限包 | 时间、读取次数、内存有上界 |
| 大量新旧状态混排 | 旧样本不覆盖新样本，销毁墓碑不被复活 |

### N03. 建连控制不再无差别使用 NoDelay

**代码事实：** `ReliabilityFor(channel)` 实际忽略参数；默认四类全用 `k_EP2PSendUnreliableNoDelay`，打开全局开关后四类全用 reliable。官方明确说明，旧 NoDelay 用于首包时几乎必丢。[C14][S7]

这不等于“当前一定无法建连”：HELLO 等重发路径可能补救。但首次响应时间受重发节奏影响，且策略不表达消息真实需求。

建议拆分语义，而不是立即全部 reliable：

| 消息类别 | 旧后端第一步建议 | 新后端候选 |
| --- | --- | --- |
| HELLO、握手控制 | 普通 Unreliable 加既有有界重试；或单独实验可靠控制 | Reliable，按需要 NoNagle |
| 心跳/探活 | 小包、有界频率，保留回执；不与整个状态流等价 | 依据探活设计选不可靠，丢一次不判死 |
| 姿态/可替代快照 | 保持 UnreliableNoDelay | Unreliable，确实可过期时使用 NoDelay |
| 拾取/命中/结算等事务 | 先保留原应用可靠语义 | 按 domain 逐项采用传输可靠，仍保留业务确认 |
| 基线与检查点分片 | 保留应用可靠/重试并修复背压 | 独立可靠 lane，继续有界分块 |

注意：

- 全局 reliable 会使旧姿态被重传并排队，不能作为通用“更稳”开关。
- 全局 NoDelay 会丢掉建连阶段的关键消息，也不能作为通用“更快”开关。
- 旧 `ReliableWithBuffering` 的聚合等待与现代 Nagle 默认值不同，不按名字机械映射。
- 先统计冷启动到首次 HELLO 回复的阶段耗时，不预设改后一定降低多少毫秒。

### N04. 在已有 CPU 调度上补网络字节节流

**现状：** `FrameWorkGovernor` 已有类别、peer 公平性和 4MiB bulk 窗口，值得复用；但 CPU 工作花了多少时间，不等于网卡发出了多少数据，也不等于对端应用了多少数据。[C07]

`SendTo` 返回 `void`，adapter 结果主要进入全局计数。Goop 出队调用广播后释放应用 outbox 预算，并不以“所有接收端成功处理”作为出队条件。[C15][C16]

实施：

1. 每个 peer 持有独立的应用发送速率预算与排队字节；全主机另有总出口预算。
2. 同时检查 CPU 预算、应用排队量、可用传输背压、接收端 credit，避免只优化一个环节。
3. 增补语义清晰的发送结果：`Accepted / WouldBlock / DroppedStale / NotConnected / InvalidPacket / Fatal`。具体命名随工程习惯，不能把“已复制数据”当成“对端已应用”。
4. 暂时拥塞时，可靠业务保持同一业务 ID 和同一待确认对象，稍后重试；不能重新分配新 ID。
5. State 在进入传输队列前替换旧样本；事务/终态不能通过丢弃来伪装低延迟。
6. 某客户端 credit 低时只限制该端 Bulk/表现流，不暂停另外两端；共享不可变快照可复用内容，进度仍按接收者维护。
7. modern Sockets 下读取 `GetConnectionRealTimeStatus` 和 lane 统计；`LimitExceeded` 作为明确背压，`Ignored` 作为可区分的 NoDelay 丢弃。

**旧接口限制：** 官方将 `GetP2PSessionState` 定位为调试信息。其 queuedBytes 可用于观察/实验性辅助判断，不应成为生产信用窗口的唯一正确性依据，更不能用“查询失败”直接判定全队掉线。[S7]

重试策略分层：

- UDP/旧不可靠路径仍需应用重发；优先在一个 domain 试验 RTT 感知的退避。
- 可测试 `RTO = clamp(SRTT + 4 * RTTVAR, 150ms, 1500ms)`，这是初始实验值，不是 Steam 推荐参数。
- 不用存在重传歧义的样本直接估算 RTT；重试增加抖动，避免全队同步爆发。
- 已在 reliable 传输排队的字节不要再由应用快速重复塞入；业务未确认时可查询/慢重试，但持久化与去重继续保留。
- 既有 0.15/0.35/0.4/0.5 秒等各业务重试器须逐项梳理，不能一次全局替换。

### N05. 基线从“全量重播”向“定向修复”演进

**代码事实：** Goop 基线已有 800B 分片负载、哈希、缓存与分帧安装；`SendGoopBaseline` 的 peer 参数主要记录请求者，outbox 最终广播。缓存命中时重新排入整份缓存，且现有窗口主要约束本端 outbox。[C16][C17]

优化目标不是移除这些保护，而是让一个慢端只补自己缺少的部分。

建议增量协议：

```text
BaselineBegin(session, floor, transferId, schema, totalBytes, partCount, hash)
BaselineChunk(transferId, partIndex, payload, partHash)
BaselineProgress(transferId, receivedRanges, creditBytes)
BaselineInstalled(transferId, finalHash, appliedWatermark)
BaselineAbort(transferId, reason)
```

以上是逻辑字段草案，不是已分配 opcode 或已可发送的 wire 格式。

实施要点：

1. 单个 transfer 的内容不可变；以 session/floor/transferId 隔离。
2. 缺片用有界 bitmap/range ACK 表达，只对请求者补发。
3. 首次同一基线可以共享序列化结果并发给多人，各端 ACK、credit、超时独立。
4. 同时定义 `bytesQueued / bytesAcceptedByTransport / bytesInFlight / bytesReceived / bytesInstalled`，不能把一个计数同时用作这些含义。
5. SDK 收到完整消息后，业务仍可能因内存、内容不支持或地图尚未就绪拒绝安装，所以必须保留应用层 installed 确认。
6. 分片接收、校验、解码、Unity 安装分阶段计时；把不可分割的大安装操作登记为长任务。
7. 新基线替代旧基线时，完整释放旧分片、native 消息和缓存引用，不让旧 End 解锁新楼层。
8. 映射到可靠 lane 后，网络缺片修复可交给 Steam，但断连恢复、业务安装失败和最终一致性仍由应用处理，不做第二套无差别传输 ACK。

先在 Goop 做试点，再复用经验到生成权威数据/检查点；不在同一补丁里强行统一所有既有分片协议。

### N06. 建立可归因的网络诊断

当前有大量计数、链路 trace 和 profile，问题是部分指标语义混在一起，而非“没有日志”。

**具体缺口：**

- Steam `PendingBytes` 是队首包大小，却进入名为 `kernelPendingBytes*` 的统计。
- `ReceivedPacket.receivedAt` 在旧 adapter 中是应用读取时刻，不是 SDK/线路实际到达时刻。
- 未经 deferred 的包在 `PumpReceive` 被记为排队延迟 0，无法反映它在 SDK 内已经等待多久。
- SDK 接受发送、对端业务应用、主线程停顿需要分开解释。

建议每 1 秒输出一条有界结构化摘要，异常时补一次短诊断：

| 层级 | 建议指标 |
| --- | --- |
| 传输 | backend、连接阶段、peer、RTT、可获取的丢包/质量、route/relay、发送错误分类 |
| 发送 | 每类 acceptedBytes/s、appQueuedBytes、oldestQueuedMs、wouldBlock、staleDrop |
| 接收 | physicalRead、unauthorized、invalidShape、wrongSession、wrongFloor、fresh/deferred |
| 调度 | 各 channel/peer 等待 p50/p95/p99、最长饥饿帧数、预算退出原因 |
| 业务 | txn 受理/执行/终结、重试次数、baseline 接收/安装进度 |
| 引擎 | frame p95/p99、Mod exclusive 时间、GC、实体创建和地图生成长帧 |

现代 API 的 `m_usecTimeReceived` 可与 `GetLocalTimestamp()` 在本进程内相减。**不同机器的这些时间戳不能直接相减。** 旧接口没有相应到达时间时应标 `unknown`，不能伪造 SDK 排队延迟为 0。[S5]

断线诊断至少区分：

```text
transport failed
no physical receive
received but unauthorized / wrong namespace
received but waiting for main thread
applied state not progressing
lobby membership changed
baseline / content / layout rejected
explicit leave / kick
```

输出要求：

- 原始 SteamID/IP 在默认导出里脱敏；恢复凭证和存档内容不写入诊断摘要。
- 高频网络回调不做同步磁盘 flush；日志缓冲有总量上限与丢日志计数。
- 新 API 的 debug callback 可能在服务线程/锁内执行，只入有界日志队列，不调用其他 Steamworks API，也不操作 Unity。[S5]
- `GetDetailedConnectionStatus` 文本用于人读诊断，不能作为稳定业务协议解析。[S3]

## 5. 现代 Steam Networking 的迁移决策

### N08. 先做兼容性验证，不直接升级原版依赖

当前源码的编译依赖和 adapter 按旧 Steamworks API 编写，不能把添加 `SteamNetworkingSockets.ConnectP2P(...)` 视作已经完成迁移。[C03][C09]

**仅从当前 Mod 源码不能确定目标机器完整的现代 native 能力。** 实施时可复用工程已有的只读 surface 检查脚本，再验证接口获取、ABI 和生命周期；这属于未来迁移的兼容性工作，不是本次要求修改游戏安装。[C02]

验证分为四关：

| 关卡 | 必须回答的问题 | 失败处理 |
| --- | --- | --- |
| A：构建/ABI | 选定 SDK 和封装是否支持本游戏架构、C# 编译目标、结构体布局、指针和回调约定？ | 保留旧后端；不得靠试错 P/Invoke 签名发布 |
| B：生命周期 | 能否接入原游戏已经初始化的 Steam runtime？回调由谁泵？何时销毁？ | 不增加第二套全局 Init/Shutdown |
| C：隔离共存 | 新绑定是否与嵌入 `Steamworks.*` 重名？native DLL 是否与原版冲突？ | 独立命名空间/程序集和明确 native 桥接方案 |
| D：真实网络 | 两个真实账号能否以本 AppID 建连、交换消息、取得身份和路由状态？ | 记录失败阶段；不把编译通过当成 SDR 可用 |

边界：

- 保留原版 `SteamManager` 的 Init/Shutdown 所有权。
- 不覆盖 `Assembly-CSharp-firstpass.dll`、`CSteamworks.dll`、游戏根目录 Steam DLL 来碰运气。
- 优先选择维护中的封装/官方接口适配；薄桥接必须经过签名和生命周期审查。
- 若需要新增 native 组件，先在独立测试副本验证；记录来源、版本、架构、许可与再分发条件。
- 不假定 Mod 作者拥有 AppID 311690 的 Steamworks 合作伙伴配置权限。
- 普通 Steam P2P 不要求先自建专用服务器或票证服务；但 Mod 是否能以现有游戏上下文使用所选接口仍须实证。
- 无法满足桥接或授权条件时，N01-N06 仍可交付，现代迁移保持实验状态。

### 5.1 后端选择表

| 路线 | 优势 | 成本/不足 | 建议 |
| --- | --- | --- | --- |
| 继续 Legacy P2P | 无新增原版依赖风险；已有产品路径 | API 已弃用，状态/批量能力有限 | 短期维护与回退 |
| NetworkingMessages | 接近现有 send-to 模型；复用现代底层 | 显式连接反馈较弱；channel 不是 lane QoS 的替代 | 桥接更简单时可选 |
| NetworkingSockets | 显式主客机、poll group、状态、lanes、细化背压 | 需要连接生命周期及新绑定验证 | 能力验证通过后的首选 |
| 开源 GameNetworkingSockets | 可用于普通 IP 传输、测试与自有基础设施 | 不自带 Valve 中继访问 | 不作为“免费 SDR”捷径 |
| 自建 relay/专用服务器 | 可控基础设施 | 运营、带宽、部署、认证成本高；原版游戏非现成 headless server | 暂不进入本轮 |

### N09. Sockets 后端目标结构

```text
现有 Steam Lobby + 会话/身份/恢复
                 |
            ITransport
     +-----------+--------------------+
     |           |                    |
    UDP      Legacy Steam        Steam Sockets
                               connection handle
                               status callbacks
                               poll group
                               bounded native buffers
                               per-peer lanes/status
```

不要把现代后端塞进现有 `SteamP2PTransport` 再加大量分支。保留独立 adapter，让业务层继续使用 `PeerHandle`。

生命周期建议：

1. 游戏 Steam 已可用且用户进入网络流程后，启动 relay 预热并监听状态，不每帧强制重新测 ping。
2. 主机创建 P2P listen socket；客户端连接由已验证房间元数据确定的 host identity。
3. Connecting 回调先检查本地准入快照，及时 Accept/Close，不在回调里等待地图生成。
4. Connected 只表示传输建立，然后仍走 HELLO、槽位/身份、内容校验、基线与 GameplayBegin。
5. 主机将三条连接加入 poll group，按小批次读取；批次取 16/32 等仅作压测起点，仍受帧预算限制。
6. 断连时先保存原因和必要统计，再关闭句柄并释放资源；旧句柄回调以连接代次过滤。

官方要求连接接受应及时处理，通常在 1-2 秒内。地图加载导致游戏回调泵长时间停顿时，不能只靠延长超时掩盖；要测 callback gap，并评估如何在不重复泵原版回调、不跨线程操作 Unity 的前提下及时处理连接。[S3]

### 5.2 Channel、Lane、优先级不是同一概念

- 当前 `ChannelId` 是业务类别。
- Legacy/Messages 的 channel 用于接收分流，不能据此声称有独立拥塞控制或公平带宽。
- Sockets lane 才是同一连接内的发送排队/有序域及优先级/权重配置。
- 独立 lane 不等于独立网络容量；多个 lane 仍共享一条连接和路径。
- 任何后端都不提供跨 lane/channel 的业务因果顺序。

起步保持四类映射，避免为了“更细”增加几十个 lane：

| 类别 | 数据语义 | 候选 lane 策略 |
| --- | --- | --- |
| State | 高频、可替代 | 独立；可丢；进入 Steam 前 latest-wins |
| Control | 小且关键 | 独立；保留应用发送份额；限流 |
| Event | 业务事务与生命周期 | 独立；按事务 domain 保留正确性 |
| Bulk | 基线、检查点 | 独立可靠；应用 credit 与分片窗口 |

首版可使用同等 lane priority 配不同权重，同时用应用调度限制 Bulk，降低严格优先级饥饿风险。后续若引入严格高优先级，必须同时验证 Bulk 最低服务。

权重只在同优先级内有意义。具体数值、优先级大小方向和发送 lane 字段以选定 SDK 的头文件/实际接口为准，不能只照中文文档示例实现；官方网页的局部说明可能存在翻译或版本差异。[S3]

### 5.3 批量发送与缓冲所有权

初版可先用复制型发送，建立正确性；profile 证明复制开销明显后再试验 `SendMessages`。

`SendMessages` 接管消息结构，使用自定义缓冲时，缓冲必须保持有效直到 free callback；回调可能来自任意线程，甚至在调用返回前发生。不能把 Unity 对象生命周期或局部数组 pin 的结束时刻当成网络发送结束。[S3]

接收消息必须最终 `Release()`：

| 路径 | 所有权要求 |
| --- | --- |
| 正常处理 | finally 释放 |
| 身份/大小/协议拒绝 | 同样释放 |
| 延后应用 | 明确转交给有界队列，处理/取消/超时都释放 |
| peer 关闭、楼层切换 | 清理所有持有消息 |
| 应用缓冲复制 | 完成复制后释放 native 消息，不让两套所有权混淆 |

## 6. 状态、内存与游戏一致性

### N07. 缓冲池先改契约，再谈零分配

当前 Steam 每包创建 `byte[] copy`，再构造 `ReceivedPacket`；发送 offset 非零时也复制。但接收端下游大量使用 `data.Length`，且 `PumpReceive` 直接取 `received.buffer`，没有普遍传播 offset/count。[C09][C13]

**不能直接换成租来的 2048B 数组然后声称无行为变化：** 原来 100B 消息可能会被当成 2048B，导致形状校验失败或尾部旧数据进入解析。

建议顺序：

1. 定义可释放 packet lease，明确 `buffer/offset/count` 和唯一归还者。
2. 让 envelope、形状验证、授权、解码、deferred 队列逐步接受逻辑长度，不假定数组长度等于消息长度。
3. 最先在 adapter 与已审计的解析路径启用池；未改造模块保留精确长度复制。
4. 新 runtime 依赖是否提供 `ArrayPool<T>` 需验证，不直接把现代 .NET 示例粘进 C#5/旧 Unity 工程。
5. UDP adapter 的 `TrySend` 当前忽略 offset，现有上层调用是 offset=0；这是接口潜在缺口。池化或批量发送前增加非零 offset、越界、closed、oversize 契约测试。
6. SteamID 内部保留数值类型，格式化字符串放在低频日志/UI 边界。

不要以 `GC.GetTotalMemory` 一次前后差作为分配量证明；用可用的 Unity/Mono profiler 或明确的分配计数，并说明测量工具限制。

### N10. 先改善时间轴，再试提高发送频率

当前基线：玩家配置 20Hz、敌人快照 10Hz、弹丸快照 20Hz；已有三样本历史和最长 250ms 外推，不是完全没有平滑。[C08][C18]

建议：

- 玩家、敌人和弹丸分别测“新样本间隔分布”和显示误差，不能使用同一个插值参数。
- 现有 `PositionSampleHistory.TrySample` 主要从最新样本做有限外推。可新增真正的延迟呈现路径：在较早的 render time 对包围它的两个样本插值，短缺时才有界外推。
- 自适应显示缓冲可从 50-120ms 的玩家档位做 A/B，但仅为实验起点；下降缓慢、上升受限，避免缓冲本身导致画面加减速。
- 三样本容量是否足以覆盖目标缓冲需计算。例如 20Hz、120ms 缓冲可能需要更长历史；按时间窗口和内存上限设计，而不是只改一个常量。
- spawn/remove、翻滚、传送、换层等离散变化需 reset/fence，不能被普通位置插值拖延。
- 本地玩家操作不增加显示缓冲；涉及敌弹碰撞的副本不能只延迟视觉而不检查碰撞时间轴。
- 命中归属、伤害累计和敌人权威维持现有设计，不借网络优化重写整套战斗判定。

带宽优化：

1. 先记录每 opcode 的总字节占比，再选择最高成本流。
2. 表现数据按“有接收者会看到/马上需要”分级，静止实体降低频率，状态突变立即发。
3. 全局名单、任务/收入/物品事务、终态及关键地图状态不能按距离裁剪。
4. 玩家可独立探索，必须按每个接收者当前房间、跨门预取和重入基线做 interest，而不能只按主机相机。
5. delta 必须声明基准版本，并有全量 keyframe/resync；未收到基准不能应用增量。
6. 不给所有小包加压缩。仅对经测量较大的 baseline 试验压缩，设置解压尺寸和 CPU 上限。

若未来试验 30Hz/60Hz，应当作为独立实验项，不能以“更高 Hz 一定更顺”替代带宽、帧时和误差比较。

### N12. 地图生成一致性作为联动回归边界

当前源码已有生成权威和布局相关逻辑。本文不重复其他会话正在处理的地图 bug，只要求网络改造保留这些模块的契约，并将传输送达与生成/安装成功分别验证。[C19]

建议将“进关卡成功”拆为：

```text
同一候选/兼容内容
  -> 权威生成描述接收完整
  -> 哈希/版本/楼层一致
  -> 本地生成与权威布局核对
  -> 关键世界基线安装
  -> 各端 Ready
  -> 主机 GameplayBegin
```

- 只同步 seed 不必然保证原版程序在不同进程生成同一地图。
- 传输成功不证明内容齐全；`GENAUTH-MISS` 需要统计缺项类别及其影响。
- 同一份权威描述可能仍有生成次序、资源版本、原生状态或浮点/随机源差异。
- 布局指纹有冲突时不以 `AllowLayoutMismatch` 放行真实验收。
- 失败需要明确指向“缺权威描述/内容不兼容/布局不同/基线超时”，而不是统一显示“网络错误”。
- 回归至少包含新开局、主机续局、客户端晚加入、跨层重连和不同角色/道具生成状态。

## 7. N11：连接恢复与安全边界

### 7.1 分开看四条生命周期

```text
Lobby：成员是否在房间
Transport：是否建立可用通道
Session：参与者/槽位/进程/协议是否确认
Gameplay：楼层/世界/库存是否安装就绪
```

原工程已有相应状态，不建议再造一套并行状态机；需要明确现有状态之间的触发关系。[C20]

原则：

- Lobby 加入不等于游戏连接成功。
- Transport Connected 不等于库存/地图可用。
- Lobby owner 自动变化不等于游戏主机迁移，未经恢复协议不得把新 owner 当成新的游戏权威。
- Steam 身份认证不等于允许该账号进入此局；成员、保留席位、踢人和参与者绑定继续校验。
- UDP 源 endpoint 不具有 Steam 身份保证。保留现有身份/代次检查；如要抵御公网伪造，另行设计成熟认证方案，不自创密码学。

### 7.2 超时和重连

当前业务存在 8 秒 `PeerTimeout`。先观测最后物理包、最后通过校验包、最后业务进展和主线程 callback gap，再决定是否改阈值。[C21]

- 初始建连、路由切换、玩法无响应和基线安装采用不同期限。
- 已确认活动会话短时失联进入恢复，不立即丢掉持久化事务与玩家身份。
- 恢复必须增加连接代次，旧 callback、旧 peer handle、旧 ACK、旧基线都不能复活旧状态。
- 指数退避加随机抖动；进入前厅、换房或主动退出时取消旧重试。
- Messages 方案下，不无条件使用 `AutoRestartBrokenSession` 绕过应用恢复流程；主动关闭与闲置超时可能不提供期望的回调，保留应用心跳。[S2]
- 不通过所有端一律把超时从 8 秒改成 60 秒掩盖长期不收包或主线程卡住。
- 不在 gameplay 会话中无协商切换 Legacy/UDP/Sockets，避免身份、重传和旧包跨后端混入。

### 7.3 新后端接入时继续保留的防护

每 peer 的数据率、包长、分片数、并发 transfer、未完成事务数和 native 接收持有字节都有上限。格式检查在昂贵分配/解压前完成；异常只关闭对应 peer，除非传输实例自身确实已经不可恢复。

跨 channel/lane 的 Begin/Chunk/End、spawn/state/remove 必须支持乱序和依赖未就绪。可靠传输也不能成为跳过 payload 校验的理由。

## 8. 参数与容量预算

下面区分“已存在值”与“建议实验值”，不得将后者写成已验证最佳配置。

| 项目 | 已存在/观察值 | 建议 |
| --- | --- | --- |
| 共同数据报预算 | 1200B，含应用 envelope | 第一阶段保持；每 opcode 测最大封包长度 |
| 玩家/敌人/弹丸更新 | 20/10/20Hz | 先测带宽与抖动，不一并提高 |
| 接收包数 | 200/帧 | 先改调度，并纳入拒收次数 |
| 接收时间 | 2ms soft、3ms hard check | 与整帧 governor 关联观测；不可宣称可抢占 handler |
| deferred | 1024 包或 2MiB | 增加 age/语义；不直接扩大掩盖延迟 |
| governor bulk 窗口 | 4MiB | 保留总量约束，补 per-peer/in-flight/installed 口径 |
| 业务 peer 超时 | 8s | 先拆阶段和原因，不统一拉长 |
| 现代 Nagle | 文档默认 5ms | 读回实际值；关键控制可 NoNagle，普通小包允许聚合 |
| 批量接收 | 未采用现代批量接口 | 16/32 消息两档试验，受时间和内存预算限制 |
| 诊断摘要频率 | 存在多类日志 | 建议 1Hz；异常限频补充 |

粗算示例，仅用于检查量级，不是实测：

```text
主机应用负载出口 ≈ 每客户端 bytes/s 的总和

若每端平均需要 30 KiB/s，3 个客户端约 90 KiB/s，
还未包含 Steam/UDP/IP 开销、重传与其他上传流量。

排队延迟下界 ≈ 排队字节 / 实际排空速率
例如 128 KiB 队列在 64 KiB/s 下约需 2 秒，
因此“没有丢包”不代表“实时性良好”。

无重传的分片消息完整概率：
P(完整) = (1 - p)^n
若 p=1%、n=20，约为 81.8%。
前提是独立丢包；真实突发丢包可能更差。
```

1200B 是应用当前选择和旧不可靠 API 限制的交集，不是对任意网络路径物理 MTU 的保证。现代接口允许更大消息，也不代表应该放松所有应用资源上限。

## 9. 实施顺序、工作量与回退

以下是熟悉工程的开发者工作量粗估，不含无法预知的 Steam ABI/接入问题和外部四机协调时间。

| 阶段 | 内容 | 粗估 | 出口条件 |
| --- | --- | --- | --- |
| A | 诊断基线与压力场景 | 1-2 人日 | 记录受测源码范围，可定位端到端延迟组成 |
| B | N01/N02，缓存与接收公平性 | 2-4 人日 | 授权不回归、洪泛/积压有界 |
| C | N03/N04，发送策略与 per-peer 节流 | 2-4 人日 | 冷启动与慢端隔离通过 |
| D | N05，单种基线定向修复试点 | 3-5 人日 | 丢片只补缺项、安装确认可信 |
| E | N08，现代绑定验证 | 1-3 人日初探 | 给出可行/不可行及具体证据 |
| F | N09/N11，新后端和恢复 | 4-8 人日 | 双端后四端，同业务 oracle 通过 |
| G | N07/N10，分配和显示/带宽优化 | 按 profile 另排 | 改善有数据支撑、碰撞不回归 |

N08 可与旧后端优化并行研究，但不阻塞 B/C 的交付。N12 只定义跨模块回归边界，不新增地图修复工单；相关修复由现有工作方向继续处理。

### 9.1 补丁边界建议

- 一批只变更一个主要维度：成员缓存、接收调度、发送可靠性、基线协议、SDK 后端、插值分别提交。
- 不同时升级协议、换 SDK、改 Hz、改地图生成再凭“感觉更顺”验收。
- 调度/缓存内部改动可先保持 wire 不变；新增 credit、baseline ACK、capability 等字段时按现有兼容规则升协议。
- 保留 Legacy 和 UDP 后端作为经验证回退；选择后端在会话开始时完成。
- 若候选握手前发现无共同能力，可明确选择双方支持的后端；进入会话后失败则走正常结束/恢复，不静默换传输。
- 回退只换候选代码/后端选择，不删除玩家恢复文件，不用旧协议强行读取新格式存档。

### 9.2 预期修改位置

| 模块 | 预计职责 |
| --- | --- |
| `EtgMultiplayerTransport.cs` | 接收/发送结果、packet lease、可选统计能力 |
| `EtgMultiplayerSteamTransport.cs` | Legacy 公平读取、可靠性映射、错误分类 |
| `EtgMultiplayerUdpTransport.cs` | 契约一致性、offset/长度测试与池化适配 |
| `EtgMultiplayerSteamBridge.cs` | 生命周期、回调、后端安装，不再直接假定只有 Legacy |
| `EtgMultiplayerSteamDirectory.cs` | 事件驱动授权快照与边界核验 |
| `EtgMultiplayerMod.cs`、`EtgMultiplayerSession.cs` | 接收准入、调度、发送反馈，保留业务约束 |
| `EtgMultiplayerWorkScheduler.cs` | 复用现有 CPU/class/peer 调度，补字节窗口协调 |
| `EtgMultiplayerGoopBaseline.cs` | 首个定向 repair/credit 试点 |
| `EtgMultiplayerProfiler.cs` | 指标语义修正和结构化诊断 |
| `EtgMultiplayerSampleHistory.cs` | 可选择的显示缓冲，不修改事务/权威 |
| 新增现代 adapter/bridge 文件 | 仅在 N08 通过后添加，不在旧实现内堆叠分支 |

## 10. 验证矩阵

### 10.1 四层证据分别记录

| 层级 | 能证明什么 | 不能证明什么 |
| --- | --- | --- |
| 静态检查/离线契约 | 形状、身份、序号、调度、所有权、状态转移 | 跨 NAT、Steam 回调真实行为 |
| 本机多进程 UDP | 业务集成、故障代理、主线程预算 | 真实四机 CPU 分布、SDR |
| 两账号不同网络 Steam | 基本身份、建连、路由、双端恢复 | 四人持续通关和三端并发压力 |
| 四账号四机器真实联机 | 产品拓扑、异地网络、长期运行 | 未测试网络环境的普遍保证 |

现代 `CreateSocketPair` 可测试消息和释放；默认内部回环不经过真实网络，故障注入能力也不同。需要模拟网络时核实 `bUseNetworkLoopback=true` 的行为，但它仍不证明真实 SDR。[S3]

### 10.2 网络档位

以下都是计划中的测试档位，本次未运行：

| 档位 | 单程附加延迟 | 抖动 | 丢包/其他故障 | 重点 |
| --- | --- | --- | --- | --- |
| T0 | 0 | 0 | 无 | 基础吞吐与行为基线 |
| T1 | 40ms | ±10ms | 1% | 常见延迟 |
| T2 | 80ms | ±20ms | 3% | 延续工程已有弱网量级 |
| T3 | 150ms | ±50ms | 5%，另设乱序/重复 | 高延迟下事务与状态 |
| T4 | 同 T1 | 同 T1 | 短时突发断流，分别覆盖 1/3/10 秒 | 不同恢复阶段 |
| T5 | 同 T1 | 同 T1 | 单个客户端低带宽/高延迟 | peer 隔离 |
| T6 | 正常网络 | 正常 | 主线程停顿 100/500/2000ms | 回调/处理饥饿，不冒充网络丢包 |
| T7 | 真实移动热点/多重 NAT 等 | 实测 | 路由改变或重连 | 现代路由与实际 relay 状态 |

延迟是单程附加值，不能把 80ms 单程写成 80ms RTT。带宽限制需要说明是应用 payload 还是链路总量。SDK 故障选项可能是全局范围，仅在隔离测试实例启用并在结束后恢复。

### 10.3 必测业务场景

- 冷启动建房、邀请、加入、前厅集结、首层 GameplayBegin 丢失重发。
- 四人同房弹幕高负载，以及四人分房探索。
- Boss 出生/多部件/死亡/奖励，暂停与演出期间收发。
- 拾取争抢、装备丢弃、伤害结果、收入累计：无重复执行、无悬空事务。
- Goop 或地图基线传输时仍能移动、受击和完成控制确认。
- 丢 Begin、中间 Chunk、End、Installed 各自测试；乱序、重复、旧 transfer 重放。
- 一个客户端慢速/离线，其他端继续；慢端恢复后正确追上。
- 客户端进程重启、主机续局、断线期间换层。
- 主动退出、踢人、房主离房、Steam 离线，分别给出正确原因。
- 退房后马上加入另一个房间，旧回调/数据不能污染新房间。
- 不同协议、不同内容清单、旧恢复文件、超长/畸形包和授权外 sender。
- 地图权威数据已完整但布局不同的独立负例，确认不会被误报为纯网络超时。

### 10.4 建议验收指标

以下是拟定验收线，需要用阶段 A 的基线调整；不是现有性能实测：

| 维度 | 初始验收建议 |
| --- | --- |
| 正确性 | 所有既有关键契约保持通过；无重复发奖/扣款/伤害、无旧层复活、无错误身份换绑 |
| 接收公平 | T0-T2 非空合法流不持续饥饿；正常负载下关键控制应用排队 p95 < 50ms |
| 主线程 | 同机器、同脚本下 Mod 时间和 frame p95/p99 不回归；异常单 handler 单列 |
| 内存 | 所有队列遵守 item/byte 上限；长跑预热后无持续增长趋势 |
| 基线 | T2 连续 20 次有界完成；缺片不诱发无限全量重播；一次慢端不拉长其他端控制尾延迟 |
| 连接 | 按 cold/warm、direct/relay 分类报告成功数、尝试数和耗时分布，不只报告一次成功 |
| 恢复 | 规定故障档位下所有恢复用例完成或明确失败，绝不卡在无进度的“正在连接” |
| 分配 | N07 在相同流量下明显降低分配/包；无长度、释放、异步持有错误 |
| 长跑 | 至少一轮四机 60 分钟压力/玩法联机；正式“通关可用”另需实际完整流程 |

50ms 是应用侧排队目标，不是跨国网络往返保证。若某档位容量不足，应显示降级并限制表现流，不能靠丢事务达标。

### 10.5 现有测试资产复用

先检查并按新接口更新这些测试，不用重建全部夹具：

- `test_r12_contracts.ps1`：传输边界，新增逻辑长度、非零 offset、拒收后续读和所有权测试。
- `test_r13_contracts.ps1`：Steam 策略/状态机，更新对全局 reliable 开关和旧接线的假设。
- `test_r2_contracts.ps1`、`test_r3_contracts.ps1`：事务、恢复与持久化不变式。
- `test_steam_membership.ps1`、`test_steam_directory.ps1`、`test_steam_availability.ps1`：缓存失效、准入与回调失败路径。
- `test_heartbeat_pose.ps1`：心跳和姿态高水位不互相污染。
- `test_genauthority.ps1`、`test_genauthority_ingress.ps1`：地图权威入口和数据组装。
- `test_opcode_reachability.ps1`：新增 wire 类型必须实际可达。
- `run_r1_dungeon.ps1` 与既有 four-player 场景：集成、帧时和视觉验证。

现有部分契约 runner 要求 **Windows PowerShell 5.1** 和有效 `-CandidateManifest`；不应从 PowerShell Core 直接运行后把基础设施失败记成产品失败，也不应伪造 manifest。[C22]

## 11. 本轮不建议做的事

| 方向 | 暂缓原因 |
| --- | --- |
| 直接覆盖原版 Steam DLL | ABI、初始化、回调及其他原版功能风险不明 |
| 所有消息改 reliable | 旧状态重传积压，容易让“可靠”变成迟到 |
| 所有消息 NoDelay/NoNagle | 关键首包可能被丢；小包聚合效率下降 |
| 把 channel 当网络优先级 | API 不提供这种等价保证 |
| 删除应用 ACK/ledger | 传输送达不等于事务执行或持久化 |
| 只扩大 UDP/Steam 缓冲 | 可能减少溢出却放大排队延迟 |
| 全面上 60Hz | 主机出口、序列化和三端处理量上涨，未证明必要 |
| 将全部 Unity 网络处理搬到后台线程 | 多数游戏对象和原生逻辑不能安全跨线程访问 |
| 全世界快照无差别压缩 | 小包和热点数据的 CPU 成本可能高于流量收益 |
| 全量锁步/全局 rollback | 原版逻辑和生成确定性未成立，远超本轮风险范围 |
| 自动无缝主机迁移 | Lobby owner 迁移与游戏权威迁移不同 |
| 为四人合作先建设专用服务器平台 | 运维和权威重构成本高，当前瓶颈尚未证明在此 |

## 12. 建议的第一张实施工单

**名称：Legacy Steam 热路径与诊断改造，不改协议和 gameplay。**

包含 N01、N02、N06 的最小可验收部分：

1. 按函数重新核对最新源码，记录本批改动范围，与其他会话的变更共存。
2. 添加 per-peer/per-channel 摘要和真实语义的队列指标。
3. 将成员校验改为事件驱动快照，保留边界与撤权检查。
4. 区分接收 Empty/Rejected/Fatal，所有读取尝试计入预算。
5. 轮转通道并限制旧 deferred 队列占用，减少重复 SDK 可读探测。
6. 以同一候选跑授权负例、队列压力、UDP 回归和真实 Steam 双端对照。
7. 只有改善可测且行为不回归，才进入发送策略、基线协议和新 SDK 工作。

这批改造可直接作用于现有用户的 Legacy Steam 路径，且不会将 SDK 迁移、地图修复和性能问题混为一个无法归因的大补丁。

## 13. 本次完成与未完成的验证

已完成：

- 阅读用户提供的网络总览及六份相关 Steamworks 官方接口/SDR 文档。
- 优先使用项目已有 CodeGraph 理解调用关系；对索引标记已变化或未展开的代码补充定点读取。
- 静态检查当前传输、接收泵、成员授权、发送策略、预算、基线、位置历史和生成入口。
- 按当前源码核对协议、共同包长预算、编译约束和已有测试入口。
- 根据用户补充要求，排除安装/build 差异及历史日志归因，只保留源码优化方案。

未完成，也不在本文冒充通过：

- 未运行游戏、未发起新 Steam 房间/联机、未变更 Steam 或系统配置。
- 未修改、编译、部署 Mod 源码或 DLL，未改玩家存档。
- 未执行完整离线/四开回归；本文列的是实施后的验证计划。
- 未测量现代 native 接口获取、ABI 共存、SDR 可用性或真实四机性能。
- 未给出已实现的性能提升百分比，不对其他会话正在修复的 bug 作重复结论。

## 14. 参考与代码定位

### 14.1 官方资料

- [S1：Steam 网络总览][S1]
- [S2：ISteamNetworkingMessages，隐式会话、channel 顺序与 Release][S2]
- [S3：ISteamNetworkingSockets，连接、poll group、批量消息、lanes 与状态][S3]
- [S4：steamnetworkingtypes，发送 flags 和网络配置][S4]
- [S5：ISteamNetworkingUtils，relay 预热、时间戳与 debug callback][S5]
- [S6：Steam Datagram Relay，P2P、接入条件和开源版边界][S6]
- [S7：Legacy ISteamNetworking，弃用、1200B、NoDelay 与调试状态][S7]

以上网页查阅日期均为 2026-09-27。落地时仍应以所选择 SDK 版本的实际头文件和运行时能力为准。

### 14.2 代码索引

| 索引 | 定位 |
| --- | --- |
| C01 | [协议修订与数据报预算][C01] |
| C02 | [只读 Steam API surface 检查脚本][C02] |
| C03 | [编译目标与游戏程序集引用][C03] |
| C04 | [ITransport、ChannelId 与 packet 契约][C04] |
| C05 | [事务身份与可靠接收器][C05] |
| C06 | [接收预算常量][C06] |
| C07 | [FrameWorkGovernor 及既有公平性/批量窗口][C07] |
| C08 | [位置样本历史][C08] |
| C09 | [Steam adapter 可读探测与收发实现][C09] |
| C10 | [逐包成员枚举与授权][C10] |
| C11 | [安装主机会话时绑定 Authorize][C11] |
| C12 | [HandlePacket 中 Steam 授权][C12] |
| C13 | [PumpReceive 的 deferred 优先和接收循环][C13] |
| C14 | [全局可靠性映射][C14] |
| C15 | [SendTo 与 ChannelIdOf][C15] |
| C16 | [Goop outbox 广播与预算释放][C16] |
| C17 | [Goop 基线整份缓存重播][C17] |
| C18 | [弹丸 20Hz 快照间隔][C18] |
| C19 | [生成权威与布局关联][C19] |
| C20 | [Steam 会话阶段][C20] |
| C21 | [业务 PeerTimeout][C21] |
| C22 | [R12 runner 的候选基线约束][C22] |

[S1]: https://partner.steamgames.com/doc/features/multiplayer/networking
[S2]: https://partner.steamgames.com/doc/api/ISteamNetworkingMessages
[S3]: https://partner.steamgames.com/doc/api/ISteamNetworkingSockets
[S4]: https://partner.steamgames.com/doc/api/steamnetworkingtypes
[S5]: https://partner.steamgames.com/doc/api/ISteamNetworkingUtils
[S6]: https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay
[S7]: https://partner.steamgames.com/doc/api/ISteamNetworking
[C01]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProtocol.cs:442>
[C02]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tools/steam_api_surface.ps1:1>
[C03]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build_and_run.ps1:9>
[C04]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerTransport.cs:25>
[C05]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerReliableStream.cs:32>
[C06]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:4298>
[C07]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorkScheduler.cs:27>
[C08]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSampleHistory.cs:16>
[C09]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamTransport.cs:60>
[C10]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamDirectory.cs:67>
[C11]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamBridge.cs:518>
[C12]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:238>
[C13]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:4482>
[C14]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamLobby.cs:295>
[C15]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:5672>
[C16]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:563>
[C17]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:192>
[C18]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProjectiles.cs:14>
[C19]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGenerationAuthority.cs:11>
[C20]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamLobby.cs:18>
[C21]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:26>
[C22]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/test_r12_contracts.ps1:1>
