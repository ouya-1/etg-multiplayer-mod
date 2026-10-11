# 挺进地牢联机 Mod：SteamNetworkingSockets 迁移实施方案

编写日期：2026-09-27。依据：当前工作副本源码、Steamworks 官方网络文档、Valve 公开的网络头文件。

**本文的前提是必须迁移 API：将 Mod 的 Steam 数据通道从已弃用的 `ISteamNetworking` 迁至 `ISteamNetworkingSockets`，同时引入 `ISteamNetworkingUtils`。不是先优化旧 API，再决定要不要换。**

本文只交付设计与实施文档，不修改、编译或部署产品代码。其他会话可以继续修改其他方向的 bug；源码、build、已安装 DLL 不一致不属于本文的问题。行号是调查时定位，实施时以函数名及最新代码为准。

文中的代码标为“实施草案”，表示接口和控制流建议，**不是已通过编译、ABI 验证或真实 Steam 联机测试的补丁**。`Native.*`、`EgmNet_*` 等为本文要求新增的桥接接口，不是 Steam SDK 自带函数。

## 1. 最终要交付什么

### 1.1 技术决策

| 项目 | 本方案的明确选择 |
| --- | --- |
| Steam 传输 API | `ISteamNetworkingSockets`，不把 Messages 作为必须经过的中间层 |
| 辅助 API | `ISteamNetworkingUtils`，用于 relay 预热、消息分配、时间与诊断 |
| Lobby | 保留现有 Steam Matchmaking、邀请、目录和成员管理 |
| 游戏拓扑 | 保留一主机、最多三客户端；不新增客户端间全连接 |
| 游戏权威/恢复 | 保留现有主机权威、参与者身份、事务、恢复和楼层屏障 |
| 原生接入 | 新增 Mod 自有、窄接口的 C++ native bridge；C# 不直接映射 Valve 大结构体 |
| 游戏 Steam runtime | 继续由游戏拥有；Mod 不另行 `SteamAPI_Init/Shutdown` |
| 数据包格式 | 第一阶段保留现有包体、1200B 上限和应用层确认；连接能力另行协商 |
| Steam 后端标识 | 保留 `TransportKind.Steam` 为家族，新增 `SteamBackendKind` 区分实现 |
| 接收内存 | 第一版 exact-length `byte[]`，native 消息复制后立即释放 |
| 正式发送策略 | 按 opcode 语义区分 Reliable、Unreliable、NoDelay；不再用全局可靠性开关 |
| Legacy | 仅限过渡测试版本明确选择；最终发布路径移除旧数据 API，不能静默回退 |
| UDP | 保留原来的独立 IP 联机能力，随公共接口修改补回归，不等于替代 Steam 迁移 |

Sockets 与 Messages 使用相同的底层网络能力。选择 Sockets 是因为当前项目已经有 peer 句柄、会话状态和恢复流程，需要显式连接、poll group、lane 和连接诊断，**不是因为 Messages 天生更慢**。[S1][S2][S3]

### 1.2 “换 DLL”和“换 API”的区别

必须做的是把调用、状态机、收发所有权、错误处理真正改到新 API。只替换 `steam_api64.dll`，源码仍调用 `SendP2PPacket`，不叫迁移。

当前构建使用 C# 5、游戏程序集和旧运行环境。[C01] 本文不主张先覆盖游戏的 Steam DLL：

1. 先证明在游戏现有 Steam user/pipe 上可以取得所选 SDK 版本的 Sockets/Utils 接口。
2. 可以取得时，由 Mod bridge 调新接口，保留游戏原有 DLL 和 Lobby 绑定。
3. 不能取得时，**迁移的 runtime 接入关卡未完成**。需要单独验证受支持的 native runtime 更新路径及游戏回归，不能改成“那就继续 Legacy 并算完成”。
4. 不手工猜 vtable、结构体偏移或 callback ID；不通过改名加载第二套 Steam DLL 假装完成兼容。

更换 native 库可能提供新接口入口；新 API 才提供连接状态、批量收发、lanes 和新诊断。它们都不能自动解决游戏对象同步错误、地图生成差异、存档事务或所有网络延迟。

### 1.3 完成标准

- 正式 Steam 房间实际使用 `CreateListenSocketP2P/ConnectP2P`，不调用旧 P2P 数据接口。
- 首次连接、四人游戏、掉线重连、退房及卸载，均通过同一套 Sockets 生命周期。
- 不泄漏 native 消息，不重复释放，不让旧连接事件清理新连接。
- Control 不被基线长期堵塞，状态不会无限排队；慢客户端不会拖垮其他客户端。
- 应用层安装/提交确认保留，不能把 SDK 发送成功当作游戏已经应用。
- 新旧版本不兼容时在加入阶段明确拒绝，不等到 HELLO 超时。
- 有离线测试、native POC 和真实多账号结果；没有以本机 SocketPair 代替 SDR 验证。

## 2. 当前代码与必须改变的调用链

### 2.1 当前结构

```text
Steam Lobby / SteamLobbySession
        |
OpenSteamTransport / BeginSteamHostSession
        |
SteamP2PTransport.Accept / Listen
        |
ITransport.TrySend / TryReceive
        |
ISteamNetworking.SendP2PPacket / ReadP2PPacket
```

当前关键事实：

- `SteamP2PTransport.Accept` 成功后立即把适配器视为 Connected；Sockets 不能沿用这个判断。[C03]
- `OpenSteamTransport` 调 `Accept` 后，立即 `NoteTransportOpened`、`BeginSteamClientSession`。[C04]
- `TickSteamReconnect` 也把 `Accept` 成功当作重连建立。[C04]
- `ITransport.PendingBytes` 被 `PumpReceive` 用作是否读取的条件；旧 Steam 实现只返回某通道头包长度，并非完整积压。[C02][C03][C05]
- `SendTo` 返回 `void`，除 Sent/BufferConsumed 外一律算错误，无法把 SDK 队列满反馈给基线 outbox。[C05]
- `ChannelIdOf` 只有少数 State/Control/Bulk 白名单，余下全部 Event；新增高频消息会落入默认 Event。[C05]
- `SteamLobbyMetadata.TryParse` 严格接受 `p/r/c/h/s/j` 六个键，未知键直接拒绝。[C06]

### 2.2 改成的结构

```text
Steam Lobby + Transport capability
        |
SteamBridge：异步建连、准入、重连、业务阶段衔接
        |
ISteamPeerTransport / SteamSocketsTransport
        |
EtgSteamSocketsNative：C# 5 P/Invoke，Mod 自定义稳定 DTO
        |
etgm_steamnet_bridge：所选 Steamworks SDK 头文件编译
        |
ISteamNetworkingSockets + ISteamNetworkingUtils
```

Native bridge 管 API、ABI、native 消息和连接令牌；managed adapter 管 `PeerHandle`、有界队列和传输统计；现有业务层继续管参与者、槽位、楼层、事务及安装完成。

### 2.3 旧调用到新调用的逐项映射

| 旧实现 | 新实现 | 不能遗漏的修改 |
| --- | --- | --- |
| `AllowP2PPacketRelay(true)` | `InitRelayNetworkAccess()`；查询 relay/auth 状态 | 预热不等于已使用 relay，也不等于建连成功 |
| `Listen()` 只改本地状态 | `CreatePollGroup` + `CreateListenSocketP2P` | 检查无效句柄，失败不能发布可加入房间 |
| `AcceptP2PSessionWithUser(host)` 主动侧 | `ConnectP2P(remoteIdentity, virtualPort, ...)` | 返回句柄仅表示开始；等有效 Connected 事件 |
| `P2PSessionRequest_t` 被动侧 | `SteamNetConnectionStatusChangedCallback_t` 的 Connecting | 校验 listener、实际 remote identity、成员、容量，再 `AcceptConnection` |
| `P2PSessionConnectFail_t` | ClosedByPeer / ProblemDetectedLocally | 记录 end reason，释放连接；只影响对应 peer |
| `IsP2PPacketAvailable` + `ReadP2PPacket` | `ReceiveMessagesOnPollGroup` | 批量读取，每条必 `Release`；无数据与拒收分开 |
| `SendP2PPacket` | `AllocateMessage` + `SendMessages` | 正式 lane 发送必须填 `m_idxLane`，逐条处理结果 |
| 旧 channel 参数 | 应用 ChannelId -> SDK lane 映射 | channel、lane、可靠性是三个不同维度 |
| `GetP2PSessionState` | `GetConnectionInfo` + `GetConnectionRealTimeStatus` | 区分状态、待发、未确认、排队时长、lane |
| `CloseP2PSessionWithUser` | `CloseConnection` | Close 后句柄失效；终止事件也必须清理 |
| 全局 session 清空 | 逐连接 Close，再 CloseListenSocket/DestroyPollGroup | 不调用游戏 runtime 的 Shutdown |

POC 可以先用 `SendMessageToConnection` 测单 lane，但该方法**没有 lane 参数**，不能把它写成四 lane 正式实现。[S3]

## 3. 按文件拆解修改范围

下表为实施清单，不要求在本次文档任务中创建这些代码文件。

| 文件 | 修改点 | 保留点 |
| --- | --- | --- |
| `src/EtgMultiplayerTransport.cs` | 增加 Connecting；明确 ReceiveResult、SendResult 和发送策略；增加 Steam 专用接口 | 不透明 PeerHandle、UDP endpoint 只用于边界 |
| 新增 `src/EtgMultiplayerSteamSocketsNative.cs` | P/Invoke、bridge 能力检查、DTO；把 native 错误映射为稳定结果 | 不暴露 Valve 结构布局到 gameplay |
| 新增 `src/EtgMultiplayerSteamSocketsTransport.cs` | Sockets adapter，连接表、poll group、收发、Close、统计 | 1200B 包长、exact-length 收包 |
| 新增 `native/steamnet_bridge/*` | 固定 SDK 的 C++ bridge、导出头文件、ABI 测试、构建配置 | 不初始化/关闭游戏 Steam runtime |
| 新增 `src/EtgMultiplayerTransportPolicy.cs` | opcode -> Channel/Delivery/lane/排队策略 | 使用原协议的 inner opcode，不重新设计游戏消息 |
| `src/EtgMultiplayerSteamTransport.cs` | 工厂改为新 adapter；过渡版旧类隔离，最终删除旧数据 API 实现 | 不把旧 `Accept` 塞进新类装作兼容 |
| `src/EtgMultiplayerSteamBridge.cs` | Install/Open/BeginHost/BeginClient/Reconnect/Leave/Probe 全部改到异步连接 | Lobby 回调、原重连成员恢复、业务握手 |
| `src/EtgMultiplayerSteamLobby.cs` | 元数据添加版本化传输字段；保持业务 Phase | Connected 与 Playing 分开 |
| `src/EtgMultiplayerSteamDirectory.cs` | 目录、加入和发布都校验同一 transport capability；成员授权缓存 | owner、真实成员、可恢复席位校验 |
| `src/EtgMultiplayerMod.cs` | backend 工厂、TransportReady、PumpReceive、SendTo、ChannelIdOf、Dispose | 原生退出停发闸门、既有解析与玩法 |
| `src/EtgMultiplayerUdpTransport.cs` | 适配公共 Receive/Send 签名；校验 offset/count | UDP socket 与现有 IP 流程 |
| FoyerLobby/Identity/Session/LobbyRemoval/TeamEntry/Menu | 移除 Legacy concrete adapter 依赖，使用 Steam peer 接口 | 原身份与菜单逻辑 |
| GoopBaseline/CheckpointTransfer/WorkScheduler | 分阶段加入 per-peer 背压及安装信用；后续减少重复重发 | hash、分片校验、安装确认、恢复 |
| `tests/*`、`docs/lobby-v1/review-tests/*` 中相关 harness | 更新接口 fake、元数据 fixture、异步建连断言 | 不能把旧同步 Accept 的测试原样当新后端证明 |
| `build_and_run.ps1` 及新增 native 构建脚本 | 独立构建 bridge、架构/ABI 校验、打包依赖 | C# 5 兼容、游戏已有程序集 |

工程命名为建议。实施时复用已有命名习惯，但职责和测试不能省略。

## 4. Native 接入必须有可执行的关卡

### 4.1 为什么选择窄 bridge

当前 Mod 引用游戏提供的 Steamworks 类型。并列引用一个同名 `Steamworks.*` 新绑定，可能出现类型冲突、旧 Mono 不支持、回调结构 ABI 不匹配等问题。

本方案让现有 Lobby 继续用旧托管绑定，新数据通道只经一个 Mod 自有 native 库。C# 只传整数、字节数组和自己的定长 DTO，Valve 的 identity/message/callback/status 结构全部在同一套 SDK 头文件下处理。

不是“写一套 Steamworks”。bridge 只封装本项目用到的十余类操作，禁止向游戏业务暴露任意 native 指针调用。

### 4.2 P0 要输出的能力报告

新增只读 `ProbeCapabilities`，至少输出：

```text
bridge_abi_version
bridge_build_id
process_architecture / bridge_architecture
steam_runtime_owned_by_game=true
runtime_module_identity
sdk_header_version
sockets_interface_requested / acquired
utils_interface_requested / acquired
local_identity_matches_game
callback_delivery_mode
lanes_supported
relay_availability / authentication_availability
failure_stage / native_result
```

这些是未来 POC 字段，本文没有实测数值。报告不输出认证材料、完整系统路径或玩家私密信息到 Lobby。

**接口获取必须做成明确结果，而不是“try/catch 后默默用旧 API”。**

1. 用匹配进程架构的 bridge，确认游戏 runtime 已初始化。
2. 按所选 SDK 的公开接口获取路径，请求准确的 Sockets/Utils interface version。
3. 优先复用当前 Steam runtime；若需用 `ISteamClient` 的通用接口入口，必须核验该 runtime 和所选版本支持这种获取方式。
4. 不因游戏旧 DLL 缺少新版静态导出，就直接声明“新版接口不存在”；也不因 Steam 客户端新，就宣称一定能取到。
5. 任一接口未取得，返回 `ApiUnavailable`，Steam 新后端菜单显示清楚原因，禁止创建 Sockets 房间。
6. 不猜测接口版本字符串或按其他版本的 vtable 顺序调用。

确定的技术目标是 Sockets；未确定的是这份游戏安装所承载 runtime 的**受支持接入方式**。这是必须通过的工程关卡，不能在文档中伪造为已验证。

### 4.3 回调策略

主选：bridge 用所选 SDK 正式的 Steam callback 机制注册连接回调，借用游戏已有 `SteamAPI.RunCallbacks` 派发。连接通知进入 native 有界事件队列，managed 在更新循环消费。

- 不同时让旧托管 callback、新托管 callback、native callback 分别处理同一连接事件。
- 不增加另一个全局 `SteamAPI.RunCallbacks` 循环，不用 manual dispatch 抢走游戏的 Lobby/成就回调。
- 如果 POC 选择 SDK 支持的 per-listener/per-connection callback configuration，则创建对象时安装，先验证它所需的派发方式，再确定唯一的 pump 所有者。
- 不全局覆盖其他模块的网络回调或 debug handler。
- 回调只复制必要字段、入有界队列，禁止调用 Unity、写阻塞日志、跑地图逻辑。
- `SetDebugOutputFunction` 的回调可能在 SDK 内部线程/持锁上下文执行，只做有界入队，不在其中调用 Steam API。[S5]

记录 `last_callback_pump_at`、事件队列长度、overflow、从事件到 `AcceptConnection` 的延迟。入站请求应在约一两秒内处理；加载地图长时间不泵回调可能导致超时，这是 SDK 明确指出的行为。[S3]

首版不凭空新增后台线程操作 Unity。先保证更新路径在菜单、连接、暂停时都消费网络事件；测出加载停顿后，再决定拆分加载还是为 native 接入采用经验证的独立事件服务方案。

### 4.4 建议 bridge 边界

```text
EgmNet_ProbeCapabilities
EgmNet_OpenContext / EgmNet_CloseContext
EgmNet_InitRelay / EgmNet_GetAvailability
EgmNet_CreateListener / EgmNet_CloseListener
EgmNet_Connect / EgmNet_Accept / EgmNet_CloseConnection
EgmNet_DrainEvents
EgmNet_ReceiveBatch
EgmNet_ReadMessageHeader / EgmNet_CopyMessage / EgmNet_ReleaseMessage
EgmNet_SendCopy
EgmNet_GetConnectionStats
```

契约：

- context/listener/connection 对 managed 暴露 **64 位不复用的 bridge token**，不是直接把 `HSteamNetConnection` 当业务身份。
- 消息 handle 仅用于一次短期读取，Release 后不能再次使用。
- DTO 带 ABI version/struct size；使用 `uint32/int32/uint64/int64` 等明确宽度。
- boolean 用双方约定的整数，不让 C++ `bool` 与 C# 默认 marshaling 猜大小。
- calling convention、字段偏移、对齐、字符编码均写入 bridge 头文件；native `static_assert` 与 managed `Marshal.SizeOf/OffsetOf` 对照测试。
- 不允许 C++ 异常跨过 C ABI；失败走明确结果码。
- bridge 不卸载游戏的 Steam 模块，拥有的只是自己创建的 context、listener、连接、poll group 和注册资源。
- 进程退出前可能仍被回调调用的 bridge 代码不能先卸载；先注销、停止入队、清资源，再释放自己的资源。

这一设计把 Valve ABI 风险收在一处，并不意味着本方案已证明任意 SDK 都与旧游戏兼容。

### 4.5 C ABI 与 C# 5 对接示例

以下是建议自有 ABI 的发送部分，用来明确“托管代码调用的到底是什么”。不是直接对 Valve 结构做 `DllImport`。

```cpp
// egm_steamnet_bridge.h, implementation compiled with the selected SDK.
#include <stdint.h>

#pragma pack(push, 8)
struct EgmSendReceipt
{
    uint32_t structSize;
    int32_t nativeResult;
    int64_t messageNumber;
};
#pragma pack(pop)

extern "C" __declspec(dllexport) int32_t __cdecl EgmNet_SendCopy(
    uint64_t contextToken,
    uint64_t connectionToken,
    const uint8_t* buffer,
    int32_t bufferLength,
    int32_t offset,
    int32_t count,
    int32_t lane,
    int32_t delivery,
    EgmSendReceipt* receipt);
```

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct NativeSendReceipt
{
    public uint StructSize;
    public int NativeResult;
    public long MessageNumber;
}

internal static class SteamSocketsNative
{
    [DllImport("etgm_steamnet_bridge",
        CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    internal static extern int EgmNet_SendCopy(
        ulong contextToken, ulong connectionToken,
        [In] byte[] buffer, int bufferLength, int offset, int count,
        int lane, int delivery, ref NativeSendReceipt receipt);
}
```

调用前设置 `StructSize` 为 `Marshal.SizeOf(typeof(NativeSendReceipt))`。本例结构应为 16B，仍要由 ABI 测试确认；字段顺序变化必须升级 bridge ABI。native 同时验证 structSize、token、`offset >= 0`、`count > 0`、`offset <= bufferLength - count`、count 上限、lane 范围和 delivery 枚举。

返回的 `int32_t` 是 **bridge 自定义状态码**，要在导出头文件中固定命名和值并映射到 `SendResult`；`receipt.NativeResult` 仅保存 SDK 原因用于诊断。`delivery` 也是自定义枚举，由 native 映射 SDK flags，禁止 managed 端猜 SDK 常量。

此 API 在返回之前把 payload 复制到 `AllocateMessage` 的内存，故 `[In] byte[]` 不需要在调用结束后继续固定。不要把这个签名改成“返回成功但后台才复制”而不修改所有权契约。

bridge DLL 放在 Mod 管理的插件依赖目录，加载时校验实际模块位置、架构和 build id；不利用当前工作目录或任意 PATH 搜索加载同名 DLL。具体用 BepInEx/Unity 已有 native 搜索路径还是显式安全加载，在 P0 固定并测试，不能默认 `DllImport` 一定能找到子目录。

## 5. 公共传输契约怎么改

### 5.1 `TransportState`

现有枚举值保留，追加 `Connecting = 4`。含义改清楚：

| 状态 | 含义 |
| --- | --- |
| Closed | 适配器未打开或已关闭 |
| Listening | 主机 listener 有效，可以接受连接；不代表已经有客户端 |
| Connecting | 客户端存在当前连接尝试，尚不可发送游戏流量 |
| Connected | 客户端当前 transport peer 已连通；不等于业务握手/基线完成 |
| Failed | 适配器或当前客户端连接不可继续，等待上层明确恢复 |

主机失去一个客户端后仍应保持 Listening，不得把整个 adapter 标为 Failed 或把其他两个客户端一起重置。

### 5.2 拆开接收状态与发送结果

**实施草案，替换接口签名时同步修改 UDP、Legacy 过渡实现和测试 fake：**

```csharp
public enum ReceiveResult
{
    Empty = 0,
    Packet = 1,
    Rejected = 2,
    Fatal = 3
}

public enum DeliveryKind
{
    Unreliable = 0,
    UnreliableNoDelay = 1,
    Reliable = 2,
    ReliableNoNagle = 3
}

public struct TransportSendPolicy
{
    public ChannelId Channel;
    public DeliveryKind Delivery;
}

// Keep existing SendResult values and append these:
// WouldBlock = 4, NotConnected = 5, InvalidPacket = 6.
// Dropped means intentional stale/unreliable drop, not generic failure.

public interface ITransport : IDisposable
{
    TransportState State { get; }
    int MaxDatagramBytes { get; }
    ReceiveResult Receive(out ReceivedPacket packet);
    SendResult TrySend(PeerHandle peer, TransportSendPolicy policy,
        byte[] buffer, int offset, int count);
    void Close(PeerHandle peer, DisconnectReason reason);
}
```

`PendingBytes` 从控制流契约移除，不能用“当前 managed staging 为 0”推断 SDK 无包。保留诊断需要时放到 stats 中，并注明究竟是 SDK 待发、UDP 内核可读还是 managed 队列。

`Receive` 每次必须有界：最多消费一个待处理 native/staging 条目，或填充一个有上限的小批次。`Rejected` 表示确实消费了一个条目；不能原地返回 Rejected 而不前进。

`TrySend` 统一约定：**返回时不再持有调用方 managed buffer**。Sockets 在 native 同步复制后提交。WouldBlock/NotConnected 时重试责任在调用方，不允许 adapter 偷偷另留一份无限排队。

先保留既有 Sent/BufferConsumed 数值以减小测试迁移噪声。Sockets 可统一返回 Sent；其精确含义是“SDK 接受”，不是“已到网卡/远端”。

### 5.3 Steam 专用接口，不再暴露旧类

```csharp
internal interface ISteamPeerTransport : ITransport
{
    SteamBackendKind Backend { get; }
    bool BeginListen(int virtualPort, long operation, out string error);
    bool BeginConnect(ulong steamId, int virtualPort,
        long operation, long attempt, out PeerHandle peer, out string error);
    void PumpEvents();
    bool TryDequeueEvent(out SteamPeerEvent value);
    bool TryAcceptIncoming(PeerHandle peer, out string error);
    bool TryGetSteamId(PeerHandle peer, out ulong steamId);
    bool IsPeerConnected(PeerHandle peer);
    void CloseAll(DisconnectReason reason);
    SteamTransportStats GetStats();
}
```

`SteamPeerEvent` 至少携带 kind、peer、connectionToken、operationGeneration、attemptGeneration、remoteSteamId、endReason；这些 DTO 不是 SDK callback 的直接替身。

`BeginConnect == true` 只表示创建尝试成功。它可以返回一个尚未 Connected 的 PeerHandle，用于诊断/关联；是否绑定为当前业务 manualPeer，要由下一节状态机决定。

`PumpEvents` 有界地从 bridge 取事件、解析 token 并建立 pending peer 映射；`TryDequeueEvent` 只取队列，不做隐式建连。上层校验入站请求后调用 `TryAcceptIncoming`，adapter 执行配置/poll-group/Accept；返回成功仍不等于 Connected。

`steamTransport` 字段由 `SteamP2PTransport` 改成 `ISteamPeerTransport`。`InstallSteamTransport` 工厂构造 `SteamSocketsTransport`；过渡版若启用 Legacy，必须显式选择，禁止自动协商回旧后端。

`TransportKind.Steam` 保留，因此 Menu、TeamEntry 和安全校验不必引入新的家族分支。`TransportName` 改为读取具体 Backend，输出 `steam-sockets`，不要继续记录 `steam-p2p` 让诊断混淆。

### 5.4 PeerHandle 与连接代次

不能直接把 native 32 位 handle 填到 `PeerHandle.id`：该值可能复用，而且 `PeerHandle.Equals` 当前只比较 id。[C02]

建议做法：

- Mod 进程级统一分配非零 PeerHandle id，adapter 重建也不重置计数；禁止溢出后绕回，达到上限则明确失败。
- 每个连接尝试分配新的 bridge connectionToken、attemptGeneration 和 PeerHandle。
- native handle -> token 的映射只在 bridge 内部；managed 用 token -> connection record，再映射 peer。
- 稳定 SteamID/participantId 不是连接代次。断线后的新 peer 通过原恢复流程重新绑定同一个参与者。
- deferred receive 与发送 outbox 至少记录 PeerHandle/connection token 和会话/楼层代次；关闭后旧条目不能在新连接继续应用。

UDP 若目前有独立 id 分配，需纳入同一分配器，或保证后端切换前清除所有跨 adapter 队列并明确拒绝旧来源。推荐统一分配器，避免两个 adapter 恰好分到同一个 id。

## 6. Host/Client 建连的具体改法

### 6.1 `InstallSteamBridge`

保留 Lobby Created/Enter、JoinRequested、ChatUpdate 等既有回调。[C04]

新后端分支删去：

```text
Callback<P2PSessionRequest_t>
Callback<P2PSessionConnectFail_t>
SteamNetworking.AllowP2PPacketRelay(...)
```

加入：

1. `ProbeCapabilities`，只读验证并缓存结果；失败可按现有 availability 重试节奏重试。
2. 创建 bridge context，安装唯一连接通知接入。
3. `InitRelayNetworkAccess()` 预热；可同时 `InitAuthentication()` 并查询状态。
4. 初始化 `steamTransport` 工厂，但此时不假装正在 Listening/Connected。
5. 对部分初始化失败执行对称清理，不留下 callback/context 后再次安装。

### 6.2 `BeginSteamHostSession`

当前 `Listen()` 只是逻辑动作，必须替换为真实 listener 建立：

```text
确认无活动的其他 transport session
    -> UseSteamTransport
    -> 创建 poll group
    -> 创建 P2P listener，传固定 virtualPort 和初始配置
    -> 两个句柄均有效
    -> 保留原 ClearPeerState/ClearEnemies/EnsureWireSession 流程
    -> hosting=true，transport=Listening
    -> 发布 transport capability 和可加入状态
```

任一创建失败，关闭本次已创建资源、恢复未就绪状态，返回 false。不能既显示房间可加入，又等待之后某个包触发隐式 listener。

首版建议固定一个小整数 virtual port，例如 **17，为本方案建议值而非现有配置**，避免默认 0 与同进程其他使用方冲突；在 P0 里确认可用，定版后与 metadata 一起锁定。它不是 UDP 监听端口，不需要引导用户给它做路由器端口映射。

**bridge 中的 API 顺序草案：**

```cpp
HSteamNetPollGroup group = sockets->CreatePollGroup();
if (group == k_HSteamNetPollGroup_Invalid)
    return FailCreatePollGroup();

SteamNetworkingConfigValue_t options[1];
options[0].SetInt64(k_ESteamNetworkingConfig_ConnectionUserData,
    listenerGenerationTag);
HSteamListenSocket listener =
    sockets->CreateListenSocketP2P(virtualPort, 1, options);
if (listener == k_HSteamListenSocket_Invalid)
{
    sockets->DestroyPollGroup(group);
    return FailCreateListener();
}
// Register owned handles in the context before draining queued events.
```

`FailCreate*` 代表 bridge 自定义错误返回。listener 标记必须与连接 token 的编码空间区分；例如连接用正数、listener 用小于 -1 的负数，避免 SDK 默认 -1，分配溢出时拒绝而不回绕。

入站和主动连接共同使用的配置核心：

```cpp
const int priorities[4] = { 0, 0, 0, 0 };
const uint16 weights[4] = { 4, 8, 4, 1 };
EResult laneResult =
    sockets->ConfigureConnectionLanes(conn, 4, priorities, weights);
bool assigned = laneResult == k_EResultOK &&
    sockets->SetConnectionPollGroup(conn, group);
if (!assigned)
{
    // Remove the owned token record and report failure.
    sockets->CloseConnection(conn, 0, "lane-or-poll-group-failed", false);
    return FailConfigureConnection();
}
```

两端都配置自己的发送 lanes，不能只在 host 配置。`SetConnectionPollGroup` 只控制读取归组，不会自动建立业务 peer，不会验证 Lobby 身份。

### 6.3 入站 Connecting 的处理

在新的 `HandleSteamPeerEvent` / bridge admission 流程中：

1. 确认事件属于当前 context/listener/operation，远端 identity 类型为 SteamID 且非零。
2. 主机只允许当前 Lobby 实际成员，且不是自己；客户端只允许已校验的 host，不接受其他客户端发起的连接。
3. 验证当前会话准入规则、被移除/踢出名单、恢复席位、连接尝试数量。
4. 正常同时最多三条客户端连接。额外 pending 请求设单独小上限和短超时，不能由恶意请求填满无界字典。
5. 同一 SteamID 已有活跃连接时，拒绝重复连接；重连替换必须由当前 recovery/attempt 状态明确允许，不能“最后一个请求获胜”。
6. 设置连接 userdata/token、配置 lanes、加入 poll group；每步检查返回值。
7. 调 `AcceptConnection`，只记 accepted，等 Connected 事件才能启用正常发送。
8. 任何校验失败都显式 `CloseConnection`，不要忽略入站请求直到它超时。

连接阶段的准入应使用 `IsSteamControlPeer`/真实成员逻辑，**不能直接调用只允许 SessionHandshake/Playing 阶段的数据包授权函数**，否则新连接会因为业务尚未握手而被自己拒绝。

授权凭据来自 SDK 的实际 remote identity；消息中的 SteamID、昵称或 metadata 不能覆盖这个身份。

### 6.4 `OpenSteamTransport` 拆成开始与完成

当前同步链必须拆开：

```text
旧：
Accept(host) -> NoteTransportOpened -> BeginSteamClientSession

新：
StartSteamClientConnect
    -> BeginConnect -> Connecting / FindingRoute
    -> 当前代次的 Connected
    -> CompleteSteamClientConnect
    -> NoteTransportOpened
    -> 原 HELLO / Slot / Recovery 握手
```

**实施草案：**

```csharp
private bool StartSteamClientConnect(ulong host, bool recovering)
{
    if (!UseSteamTransport()) return false;
    if (!CanStartCurrentSteamAttempt(host, recovering)) return false;

    long attempt = BeginCurrentSteamAttempt(host, recovering);
    PeerHandle pending;
    string error;
    if (!steamTransport.BeginConnect(host, SteamVirtualPort,
        steamLobby.OperationGeneration, attempt, out pending, out error))
    {
        FailCurrentSteamAttempt(attempt, error);
        return false;
    }
    RememberPendingSteamPeer(attempt, pending);
    // No NoteTransportOpened, no HELLO, no sessionStarted here.
    return true;
}

private void OnSteamPeerConnected(SteamPeerEvent e)
{
    if (!MatchesCurrentSteamAttempt(e)) return;
    if (!steamTransport.IsPeerConnected(e.Peer)) return;
    if (!StillAuthorizedSteamPeer(e)) { CloseRejectedPeer(e); return; }
    if (!MarkSteamAttemptCompletedOnce(e)) return;

    if (SteamIsHostSide())
    {
        RegisterConnectedSteamCandidate(e);
        return; // Slot admission remains in the application handshake.
    }

    CompleteSteamClientBinding(e);
    if (CurrentAttemptIsRecovery)
        steamLobby.NoteReconnectEstablished();
    else
        steamLobby.NoteTransportOpened(true, "sockets-connected");
    helloTimer = 0f;
}
```

上面 helper 是待新增的职责，不是声称当前已有这些函数。`CurrentAttemptIsRecovery` 应读取该事件匹配到的当前 attempt 记录，不能取与事件无关的旧全局布尔值。创建失败、超时以及握手前被拒时，应对仍匹配的操作调用 `NoteTransportOpened(false, reason)` 或相应恢复失败入口。

`BeginConnect` 的 native 核心如下，identity 不通过字符串拼接构造：

```cpp
SteamNetworkingIdentity remote;
remote.Clear();
remote.SetSteamID64(remoteSteamId);

SteamNetworkingConfigValue_t options[1];
options[0].SetInt64(k_ESteamNetworkingConfig_ConnectionUserData,
    connectionTokenAsInt64);
HSteamNetConnection conn =
    sockets->ConnectP2P(remote, virtualPort, 1, options);
if (conn == k_HSteamNetConnection_Invalid)
    return FailCreateConnection();

// Register token -> conn, configure lanes and poll group.
// Do not drain callbacks until this registration is complete.
// Do not report Connected here.
```

若底层已在 Connect 返回前产生通知，它只能进入有界原始事件队列；不能从回调重入尚未完成的 `BeginConnect`。前述 token 初始配置用于识别这些早期通知。

### 6.5 `BeginSteamClientSession` 原逻辑放在哪里

当前函数有 `ReconnectCurrentClient(target)`、`PrepareClientRecovery`、ClearPeerState/ClearEnemies、SetManualPeer、link 状态和 helloTimer 初始化。[C04]

改法不是把整个函数在 Start 和 Connected 各调用一次：

| 原动作 | 新位置 |
| --- | --- |
| `UseSteamTransport` | StartConnect 前 |
| `HandleFor(host)` | 删除，使用 BeginConnect 返回的新 peer |
| 判断是否走 `ReconnectCurrentClient` | 完成当前连接绑定时，保留现有恢复分支 |
| 保存/准备恢复上下文 | 开始尝试时保存一次；完成时继续，不重复清空 |
| 新会话 ClearPeerState/ClearEnemies | 只在确认这是全新会话的初始化分支执行一次 |
| `SetManualPeer` | 当前有效 Connected 的完成分支；若已有恢复入口负责绑定，不再重复调用 |
| link=Connecting、连接计时 | StartConnect 时可设置 UI/尝试状态 |
| `helloTimer=0` | Connected 完成绑定后；发送 tick 还要检查 peer connected |
| `sessionStarted=true` | 仍由原业务握手/游戏开始流程设置，不能移到 Connected |

必须保留 `SetManualPeer` 对 `admissionAttemptId` 的更新语义。不要在重复 Connected 回调时再换一次 admission id，让正在进行的握手失效。

### 6.6 Transport pump 不能依赖业务已就绪

当前 `PumpReceive` 顶部有 `if (!TransportReady) return`。[C05] 新增连接事件消费必须放在它之前，或独立放在 Update：

```text
TickSteamRuntimeAndEvents
TickSteamConnectTimeout
TickSteamReconnect
PumpReceive（当前 transport 可以读取时）
既有业务 tick / scheduler / send
```

`TransportReady` 可表示 Listening/Connected 可用于业务传输，但绝不能把它作为“要不要处理 Connected 回调”的前置条件，否则永远等不到就绪。

`BroadcastPacket` 和针对 manualPeer 的 HELLO 发送还需检查目标连接状态。主机 Listening 不等于它名下每个 peer 都 Connected。

## 7. 重连、关闭和旧事件隔离

### 7.1 `TickSteamReconnect`

保留现有最多六次、0.5 秒起、上限 8 秒的退避策略，以及“先确认原 host 仍在 Lobby、自身不在则先恢复成员资格”的逻辑。[C04][C06]

把旧的：

```text
Accept(host) 成功 -> NoteReconnectEstablished
```

改为：

```text
有未超时的当前 connect attempt -> 等待，不每帧再 ConnectP2P
退避到期且成员/host 合法 -> 新 attempt、新 token、新 PeerHandle
ConnectP2P 返回有效句柄 -> 记录 deadline，仍在 Connecting
有效 Connected -> NoteReconnectEstablished -> RecoveryHandshake
失败/超时 -> Close 本 attempt，安排下一次退避
```

不要把 `FindingRoute` 当掉线，也不能因为创建连接返回有效 handle 就重置重试计数、放行 gameplay。

### 7.2 对旧回调的防护必须包含 native 层

只在 managed 字典里加一个 generation 不够：native 数字 handle 可能复用，早期 callback 的 userdata 也可能是旧值。[S3][S8]

要求：

- 主动连接创建时，使用所选 SDK 支持的 `ConnectionUserData` 初始配置原子写入 token，避免“Connect 返回后才设置”漏掉早期事件。
- listener 带不可复用的 listener generation 标记；入站最早 callback 可能只有 listener 标记，没有分配好的 connection token。
- 已绑定连接的事件必须比对其**事件快照内的 token**，不能用收到事件时的“当前连接 token”替旧事件补标签。
- 对入站绑定前的早期事件，只把它当作“需要检查”的提示。重新查询当前 handle 的 connection info，核对当前 listener、userdata、identity，再决定是否创建/更新映射；不直接按旧 callback 的终止状态关闭当前对象。
- callback 的历史状态和当前查询矛盾时，以当前对象校验结果处理，并记录 stale/reconciled；不能无条件套用历史状态。
- Close 接口只接受当前 bridge token；bridge 校验 token 对应的 native handle 仍属于它，不能让上层拿一个旧数字 handle 关闭后来复用的连接。
- 已失效 token 的 Close/事件均幂等忽略。不能在“不认识事件”的分支随手 Close 当前同号 native handle。

P0/P2 要有故意重排“Connecting、设置 userdata、远端关闭、重新连接、旧 callback 到达”的测试。入站 userdata 更新前已入队的 callback 是 SDK 文档特别提醒的竞态，不可省略。[S8]

### 7.3 断开处理范围

| 情况 | 要做什么 |
| --- | --- |
| 主机某个 client ClosedByPeer | 清该连接及其临时队列，通知原 peer-removal/recovery 流程；host/listener 和其他 peer 不变 |
| 客户端到 host 断开 | 清当前 transport peer，保留允许恢复的参与者/事务上下文，进入 Suspended/backoff |
| 被踢/主动退出 | 撤销准入并清理，不自动重连把自己加回来 |
| 地图加载 | 不凭单次帧停顿立即销毁连接；分别记录 callback gap、业务心跳和网络状态 |
| native context fatal | 明确停止该 Steam transport，关闭资源并上报；不静默切 UDP 或 Legacy |

### 7.4 `LeaveSteamLobby` / `UninstallSteamBridge` / `OnDestroy`

关闭顺序：

1. 递增/失效 operationGeneration，设置 closing，先挡住新的建连、自动重连和业务发送。
2. 主机尽可能将房间置为不可加入；成员权限在本地立即撤销，不依赖 Lobby 写入成功。
3. 清当前连接的待发送状态；对基线/事务通知取消或保留为恢复记录，不假装已应用。
4. 对 owned connection 逐一 `CloseConnection`，清 peer/token 映射和 deferred 条目。
5. 关闭 listener，然后销毁 poll group，释放 staging/native messages。
6. 按原流程 LeaveLobby、清 lobby 状态；插件卸载时注销自己注册的回调并关闭 context。
7. 每步允许重复调用；清理不能因为上一阶段异常而跳过其余 owned resources。
8. 不调用 `SteamAPI_Shutdown`，不清除游戏拥有的 Steam callback。

正常退出若需要远端确认 Leave，应在关闭前走有 deadline 的应用层确认。`CloseConnection(..., linger=true)` 不是“可靠保证对端已执行”，关闭后也不能再查询该连接的发送完成情况。[S3]

现有 `localSessionLeftNatively` 停发闸门必须保留，并扩大到新调度器已经排队但尚未提交 SDK 的消息。不能只挡新 `SendTo`，却把旧队列在退出后继续发出。

## 8. 收包实现：poll group、长度、释放、预算

### 8.1 先不要做 native 零拷贝到玩法

当前 `PumpReceive` 和下游大量逻辑直接使用 `byte[].Length`；deferred 队列也持有完整数组。[C05]

第一版明确：

```text
ReceiveMessagesOnPollGroup
 -> 读取 metadata、校验连接/长度/lane
 -> new byte[精确长度]
 -> copy
 -> Release native message
 -> ReceivedPacket(offset=0,count=buffer.Length)
 -> 原解析/业务
```

不能直接给业务一个 4096B 池化数组，却说有效数据只有 80B；旧校验函数可能把尾部当有效包。也不能释放 native message 后把它的数据指针留给 deferred 队列。

保留 `MaxDatagramBytes = WireProtocol.DatagramBudget = 1200`。新 API 支持较大消息不意味着应立即扩大游戏包；共同 UDP 契约、解析器、分片协议与预算仍依赖当前上限。[C07]

### 8.2 native 批次所有权

单次批量建议 16 条，最终值通过压测调整，不能把 200 包预算当作一次无限大 native 接收。

`EgmNet_ReceiveBatch` 返回的是拥有者明确的消息 handle。函数成功返回 N 个，adapter 必须对 N 个全部释放，即使其中一条解析抛异常。

**实施草案：SDK 结构不跨出 native，`ReadHeader/CopyMessage/ReleaseMessage` 是自定义 bridge 方法。**

```csharp
private void FillReceiveStaging(int maxBatch)
{
    int n = native.ReceiveBatch(contextToken, messageHandles, maxBatch);
    if (n < 0) { receiveFatal = true; return; }

    try
    {
        for (int i = 0; i < n; i++)
        {
            IntPtr handle = messageHandles[i];
            try
            {
                NativeMessageHeader h = native.ReadHeader(handle);
                ConnectionRecord c;
                if (!TryResolveCurrentConnection(h, out c) ||
                    h.Size < MinimumWireHeaderBytes ||
                    h.Size > MaxDatagramBytes ||
                    !IsAllowedInboundLane(h.Lane))
                {
                    staging.Enqueue(ReceiveItem.Rejected());
                    continue;
                }

                byte[] data = new byte[h.Size];
                if (!native.CopyMessage(handle, data, data.Length))
                {
                    staging.Enqueue(ReceiveItem.Rejected());
                    continue;
                }
                staging.Enqueue(ReceiveItem.Packet(new ReceivedPacket
                {
                    peer = c.Peer,
                    sender = null,
                    synthetic = false,
                    receivedAt = ToProfileSeconds(h.ReceiveUsec),
                    buffer = data,
                    offset = 0,
                    count = data.Length
                }));
            }
            finally
            {
                messageHandles[i] = IntPtr.Zero;
                native.ReleaseMessage(handle);
            }
        }
    }
    finally
    {
        // Also release the rest when header/copy/allocation throws.
        for (int i = 0; i < n; i++)
        {
            IntPtr handle = messageHandles[i];
            messageHandles[i] = IntPtr.Zero;
            if (handle != IntPtr.Zero) native.ReleaseMessage(handle);
        }
    }
}
```

前提与补充：

- `messageHandles` 为可复用数组，入站 count 不超过其容量。
- `ReleaseMessage` 的 bridge 实现不得抛 managed 异常；native handle 必须是本 bridge 的有效消息。
- 只有 staging 空且有足够 staging 容量时填一批，避免批次导致无界 managed 积压。
- malformed 包被消费并计入预算，不能让垃圾流绕过限额。
- header 验证通过不等于游戏消息合法，之后仍走完整包长、world envelope、session/floor/identity 校验。
- fatal/OOM 清理后进入受控失败；不要吞掉异常后继续声称网络健康。
- POC SocketPair 的 `synthetic=true` 路径与真实 P2P 分开，不能在产品身份校验里通用放行。

### 8.3 `PumpReceive` 修改步骤

删除循环条件中的 `activeTransport.PendingBytes > 0`，以及每包再次读取该属性的 profiler 调用。改成：

```csharp
int attempts = 0;
while (activeTransport != null && attempts < MaxDatagramsPerFrame)
{
    if (profileClock.Elapsed.TotalSeconds >= hardDeadline) break;

    ReceivedPacket packet;
    ReceiveResult result = activeTransport.Receive(out packet);
    attempts++; // Rejected also costs budget.
    if (result == ReceiveResult.Empty) break;
    if (result == ReceiveResult.Fatal) { OnTransportReceiveFatal(); break; }
    if (result == ReceiveResult.Rejected) continue;
    if (packet == null) { OnTransportContractViolation(); break; }

    // Keep existing authorization, profiling and world dispatch here.
    HandleReceivedPacketWithinBudget(packet, softDeadline, hardDeadline);
}
```

沿用现有软预算 2ms、硬停止检查 3ms、200 包/帧作为初始值。[C05] 这些是检查阈值，不保证单个 handler 或 16 条 copy 绝不会使一帧超过 3ms；要单独测 handler 最坏时间。

这里的 200 是消费/处理尝试上限。若 `Receive` 内部预取 16 条，帧尾可能多复制最多 15 条到 staging；必须把它们计入本帧物理接收与 copy CPU 统计，下一帧从 staging 排出时不再重复计数。如果要求物理读取也严格不超过剩余额度，应把本帧剩余 message/copy budget 传给 adapter，让 `nMaxMessages` 取三者最小值：批次上限、staging 空位、剩余预算。不能对外宣称严格 200，却隐瞒批量预取。

### 8.4 deferred 与新流量的调度

第一兼容提交可暂保留旧 deferred 顺序，但正式 lane 策略启用前要同时修正：

- 不先把所有旧 bulk FIFO 用尽预算，再开始看新 Control。
- 在 FrameWorkGovernor 现有类别/peer 调度里加入新接收 staging；为新网络读取和必要 Control 保留进度。
- 同一 peer、同一可靠 lane 的消息保持交付顺序，不能分类后把后来的事务越过前面的事务。
- State latest-wins 只能按实体、房间/楼层、代次、消息语义合并，不可按 opcode 简单覆盖整包。
- 读取到可靠消息之后若因 deferred 满而丢弃，SDK 不会为游戏应用层再补发它。必须保留应用重试/重同步，或在信用窗口内保证可靠队列不溢出。
- 队列达到硬上限时停止给该接收方增加 bulk 工作；必要时明确终止/重同步，禁止静默丢弃不可恢复事务。

Poll group 提高读取效率，不保证恶意 peer 公平。持续超额且被拒的连接应限速/关闭，否则它仍可耗尽其他连接的处理预算。

### 8.5 时间戳

`m_usecTimeReceived` 与 `ISteamNetworkingUtils.GetLocalTimestamp()` 属同一 SDK 本机时钟，不直接等于 `Time.unscaledTime` 或当前 `profileClock`。

context 建立时采样：

```text
offsetSeconds = profileClockSeconds - steamLocalUsec / 1_000_000
receivedAt = receiveUsec / 1_000_000 + offsetSeconds
```

用紧邻采样估计偏移，并对转换误差/负 queue age 做诊断，不能直接相减不同起点。跨机器的两个 Steam 本地时间戳也不能直接相减当单向延迟。

## 9. 发送实现：可靠性和 lane 必须一起设计

### 9.1 兼容阶段与正式策略阶段

为便于定位回归，迁移分两次落地，但两次都在 Sockets：

1. **P2 兼容数据通道**：包体和应用重试不变，使用明确的迁移测试策略模拟当前模式，先验证生命周期、收发及恢复。
2. **P3 正式策略**：启用以下 opcode 策略、4 lanes、背压和有界队列，再移除全局 `ReliableMode`。

兼容阶段只是短期验证基线，不是最终交付。不得因为业务目前有重发，就永久把 HELLO、事务、基线全部设为 NoDelay。

### 9.2 lane 编号与业务 channel 分开

| 业务类别 | SDK lane | 初始权重 | 用途 |
| --- | --- | --- | --- |
| State | 0 | 4 | 高频、可替代状态 |
| Control | 1 | 8 | HELLO、恢复、楼层/会话屏障、关键确认 |
| Event | 2 | 4 | 玩法事务、对象生命周期 |
| Bulk | 3 | 1 | 基线、checkpoint、目录大分片 |

四 lane 首版使用**相同 priority**，权重 `{4,8,4,1}`。这是初始建议，不是已测最优值；相同 priority 可以避免 strict priority 使 Bulk 永久饥饿。Control 权重更大还不够，需要同时限制其他类别入队量。

lane 0 留给高频 State，是因为非零 lane 有少量 wire 额外开销。[S3]

官方网页的 priority 数值说明与其示例存在矛盾；本方案不依据该矛盾写死“0 比 10 高”。首版同 priority 无此歧义，后续 strict priority 必须对所选 SDK 头文件及测试确认方向。

SDK 只保证**同一 lane 的 reliable 消息按发送顺序交付**；不保证跨 lane 顺序，也不保证 unreliable 有序。lane 不能用于隐含“先创建对象再应用另一 lane 的状态”。[S3]

### 9.3 opcode 策略的最低明确集

`ChannelIdOf` 改成统一策略表的薄包装，不再通过 `default Event` 推导可靠性。先完整校验包，再取 `InnerTypeOf`，对 `MsgWorldEnvelope` 内部类型分类。

| 当前消息/消息族 | 目标类别与 Delivery | 应用规则 |
| --- | --- | --- |
| Hello、Reject、SlotAssign、Identity、Roster | Control / ReliableNoNagle | 保留准入/参与者确认；连接成功不替代 HELLO |
| RecoveryHandshake、FloorDescriptor、FloorReady、GenAuthority | Control / ReliableNoNagle | 保留楼层代次和生成屏障；不改其他会话正在修复的生成逻辑 |
| SessionStart、FloorSync、LobbyReady/State/Ack/Name/FoyerReady/GameplayBegin/Kick | Control / ReliableNoNagle | 同连接应用序列、内容能力继续验证 |
| LeaveSession、RestartFoyer | Control / ReliableNoNagle | 退出前提交；退出后禁止其他上行和陈旧重试 |
| Heartbeat | Control / UnreliableNoDelay | 下次新心跳覆盖旧的；不可混入必须持久到达的唯一业务事件 |
| PlayerState、EnemySnap、ProjectileSnapshot、VitalsSnapshot、PlayerMesh | State / UnreliableNoDelay | 保留已有序号、过期、实体生命周期校验 |
| PlayerViewport | State / UnreliableNoDelay | 完整替代型才可合并，按 peer/楼层限定 |
| EnemyHit、ProjectileContact、CoinClaim/Grant/Result、PickupClaim/Share/Result、ActiveItemUse | Event / ReliableNoNagle | 请求/结果/业务 ACK 和事务幂等仍保留 |
| EnemySpawn/Remove/Death、PickupSpawn/Remove、CoinSpawn/Remove、WeaponDescriptor | Event / ReliableNoNagle | 保留生成/移除代次、墓碑和去重 |
| 对应 Hit/Contact/Pickup/Coin/Death 等 ACK | Event / ReliableNoNagle，或审计后明确列入 Control | 不依赖 request 与 ACK 的跨向 lane 顺序 |
| GoopDefinitions、GoopBaselineBegin、GoopChunk、GoopBaselineEnd | Bulk / Reliable | 定义、Begin、Chunk、End 在同一有序事务路径排队 |
| GoopBaselineApplied | Control / ReliableNoNagle | 这是安装确认，不是运输 ACK，必须保留 |
| Checkpoint | Bulk / Reliable | 审查其内部子类型；安装/提交确认不要藏在长 bulk 队列后 |
| TemplateCatalog、CoinBaseline | Bulk / Reliable 候选 | 先审查包内是否还含生命周期事件及现有确认，再定版 |
| EnemyRequest、WeaponDescriptorRequest、TemplateCatalogRequest、GoopRequest | Control / ReliableNoNagle 候选 | 去重、速率限制，防止一个请求触发反复全量发送 |

这里的“候选”必须在 P3 的逐 opcode 审计中落实，不能作为生产运行时“随便选一个”的分支。

当前其他默认落入 Event 的族还包括：

```text
PlayerShots / PlayerShotEnds / PlayerMeshEnds
BossState / BossParts / BossChildren / BossAssembly / BossAssemblyAck
RocketState / RocketEnd / RocketAck
CorpseState / CorpseRemove / CorpseKick / CorpseBlastFx
CompanionState / CompanionEnds / EnemyStatus
MineCartRequest / MineCartState
EnvironmentState / EnvironmentAck / TableFlip / RoomState / RoomSeal
VitalsReport / RunStats / PlayerStats / PlayerStatsSnapshot
JammedAssign / JammedState / LotJPulse / LotJState
MagnificenceState / MagnificencePickup
DoorLockRequest / DoorLockState / MapTeleportRequest / MapTeleportVerdict
ChestCarry / ChestCarryAck / ChestCarryRemove
HeartStorage / HeartDeposit / HeartWithdraw
ShrineUse / ShrineState / CoopLife / RescuePulse
BlankUsed / BlankAck / SpectrePhase / PlayerName
Settlement / SettlementAck / FinalStatsReady / GoopOps
```

**不能只看到 State/Ends/ACK 后缀就决定可丢或可删除。** 例如某个 State 包可能同时首次创建对象；某个 Ends 可能依赖寿命到期、墓碑或持续快照修复。P3 的策略表须记录：是否完整快照、是否含一次性事件、谁拥有重试、丢失后靠什么修复、依赖哪种应用确认。

保守规则：未知语义在兼容测试阶段保留原重试和不合并；正式版只有审计通过的 opcode 才进入策略表。未知/非法 opcode 在发送边界显式拒绝并计数，新增消息的测试必须同时添加策略，避免重新落回隐式 Event。

完整清单应与项目的 opcode reachability/实际 dispatcher 覆盖集合比对，不能直接扫描所有 `Msg*` 常量后把别名误当新消息。

### 9.4 真正选择 lane 的 native 发送草案

以下 C++ 是 API 调用核心示意；`sockets/utils` 已在 P0 成功取得，`conn` 已由当前 bridge token 校验解析，错误结果由 bridge 再映射：

```cpp
int64 SendCopyOnLane(
    ISteamNetworkingSockets* sockets,
    ISteamNetworkingUtils* utils,
    HSteamNetConnection conn,
    const void* bytes,
    int count,
    uint16 lane,
    int flags)
{
    SteamNetworkingMessage_t* msg = utils->AllocateMessage(count);
    if (!msg)
        return -int64(k_EResultFail); // Bridge may expose AllocationFailed separately.

    // count, bytes, lane and flags have already been validated.
    memcpy(msg->m_pData, bytes, count);
    msg->m_conn = conn;
    msg->m_idxLane = lane;
    msg->m_nFlags = flags;

    int64 result = 0;
    sockets->SendMessages(1, &msg, &result);
    // Ownership transferred, INCLUDING failure. Never touch/release msg here.
    return result;
}
```

要求：

- 用 `AllocateMessage(count)` 提供 native payload，managed buffer 只在这次调用期间固定/传入并复制。
- 不把 managed 数组指针交给 SDK 长期持有，不在第一版实现自定义 free callback/长期 pin。
- 调 `SendMessages` 前若出现本 bridge 的验证/填充失败，由本方 Release；调用后无论 result 成功失败都不再 Release。
- `result > 0` 为 SDK 消息编号；失败为负 `EResult`；0 不当作成功。
- SDK message number 是连接/lane 运输编号，不替换 `TransactionKey` 或游戏全局序列。
- 当前网页 `SendMessages` 的“其他字段保留”说明与 lanes 部分不完全同步；`m_idxLane` 用法见 Valve 公开头文件，最终必须由所选 Steamworks SDK 头文件确认。[S3][S8]

第一版每次可只提交一条，先把 ownership 和 lane 做对；随后把同帧候选以有界数组批量提交。批量里必须逐条看结果，不能某一条成功就把整批 outbox 清空。

### 9.5 flags 与错误处理

| 策略 | SDK flags | 返回处理 |
| --- | --- | --- |
| Unreliable | `k_nSteamNetworkingSend_Unreliable` | SDK 接受或背压，不能当有序 |
| UnreliableNoDelay | `k_nSteamNetworkingSend_UnreliableNoDelay` | Ignored 为过时/来不及发送的主动丢弃 |
| Reliable | `k_nSteamNetworkingSend_Reliable` | 允许 SDK 小包合并；适合 bulk |
| ReliableNoNagle | `k_nSteamNetworkingSend_ReliableNoNagle` | 关键控制不等 Nagle，但仍受带宽/拥塞限制 |

`NoDelay` 只适用于 unreliable，不能与 Reliable 拼接。`NoNagle` 不是“永不排队”，也不是 NoDelay 的同义词。新 API 的 `Reliable` 带缓冲，旧 `k_EP2PSendReliable` 更接近新 `ReliableNoNagle`。[S4]

| native 结果 | `SendResult` | 上层责任 |
| --- | --- | --- |
| 正消息编号 | Sent | SDK 已接受，应用确认仍由业务处理 |
| Ignored | Dropped | 只允许可过期消息；记录 stale drop，不刷错误日志 |
| LimitExceeded | WouldBlock | 保留原待发项，暂停该 peer bulk，不本帧忙重试 |
| NoConnection | NotConnected | 当前连接失败/恢复流程，不能原样向下一代次转投 |
| InvalidState | NotConnected 或 Failed | 核对当前连接状态；未就绪不当成正常发送成功 |
| InvalidParam | InvalidPacket | 大小/lane/flags/token 契约错误，告警并停止错误流 |
| 其他错误 | Failed | 明确诊断并采用有界恢复，不能吞掉 |

### 9.6 `SendTo` 返回结果

把 `void SendTo` 改为 `SendResult SendTo`，现有仅作语句调用的代码可暂时忽略返回值；可靠 producer/outbox 必须逐步消费结果。

函数保留原生退出闸门，并按以下顺序：

```text
localSessionLeftNatively -> 拒绝，并撤销未提交队列
pkt/length/envelope/目标验证 -> InvalidPacket/NotConnected
解析一次 inner opcode -> 查一次 policy
activeTransport.TrySend(...)
Sent/BufferConsumed -> 记 SDK accepted 与原发送追踪
WouldBlock -> 记 backpressure，不作为 SEND FAILED 刷屏
Dropped -> 记 stale/intentional，不重发旧状态
NotConnected -> 通知当前连接恢复，不全局重置其他 peer
InvalidPacket/Failed -> 明确记录、限频日志
return result
```

`packetsOut` 当前与 heartbeat 的 datagramsSentTo 关联，改名或文档说明它统计“交给 SDK 的消息”，不能据此声称网络物理包数或远端已应用数。SDK 可以合并/分片一个应用消息。

## 10. 发送背压、事务重试和基线

### 10.1 谁拥有未成功提交的消息

adapter 不隐藏重试；producer/scheduler 拥有待发项。每条记录至少包含：

```text
peer / connectionToken / sessionEpoch / floorEpoch
opcode / transactionKey or stateKey
payload / createdAt / lastAttemptAt
delivery / acceptedMessageNumber / stage
```

stage 区分 `PendingSubmit`、`AcceptedBySdk`、`Applied/Committed`，不能只有一个 sent 布尔值。

| 类型 | WouldBlock 时 | SDK 接受后 | 重连后 |
| --- | --- | --- | --- |
| 可替代 State | 用同 key 新状态替换旧状态 | 不为过时消息做业务重发 | 丢掉旧状态，发送当前快照 |
| 控制屏障 | 留待发队列，合并重复同一尝试 | 等业务阶段确认/超时；同 attempt 不狂发副本 | 按新握手阶段重建 |
| 玩法事务 | 保留同 TransactionKey | 等语义 ACK/提交，继续幂等 | 通过恢复账本判断，不能当新事务重新执行 |
| Bulk 分片 | 暂停该 peer 游标 | 进入接收/安装窗口，不等于已释放所有业务信用 | 重协商 transfer id/缺片，不能盲发旧楼层 |

第一迁移提交可以暂保留现有业务重发以保证兼容，但必须记录重复量。正式策略不能把每 0.5s 的所有重发无脑追加到已有 reliable 队列；应依据 attempt/transaction 状态合并、退避，保留超时和恢复能力。

### 10.2 复用现有 governor

项目已有 `FrameWorkGovernor`、Control/Bulk/Baseline 类别及 4MiB 全局 bulk window。[C08] 不另起一套互不知情的 scheduler。

给它补三个约束：

1. **每 peer**：本地待发字节/最老年龄，慢客户端只压自己的 bulk。
2. **每 connection/lane**：来自 `GetConnectionRealTimeStatus` 的待发、可靠未确认和 queue time。
3. **应用接收信用**：对端允许的未安装 chunk/bytes，不因为网络 ACK 到了就无限推进。

初始可测试阈值：当 SDK queue time 超过 100ms 或该 peer 待发可靠字节超过 128KiB，暂停新 Bulk；降到 50ms 且低于 64KiB 后恢复。另设本地 pending hard cap，例如每 peer 256KiB。**这些是可调起点，不是 SDK 默认值或已验证最佳参数**。

不得将上述值直接解释为全局上限，也不能盲目调大 SDK SendBufferSize 把延迟藏在内存里。超限要反馈、合并可丢状态、终止异常传输或重同步，不能删除不可恢复事件后继续游戏。

### 10.3 `TickGoopBaselineOutbox` 的具体改动

当前路径是出队 -> `BroadcastWorldPacket` -> 释放调度预算；`SendTo` 不反馈真实接纳结果。[C09]

迁移后改为：

```text
baseline cache：共享不可变分片内容
per-peer transfer：每个接收方独立 cursor / credit / inflight

Peek 当前 peer 的下一片
 -> 检查 floor/session/transfer 仍有效
 -> governor 与 receiver credit 允许
 -> TrySendWorldPacketToPeer（保留原 world envelope 构造）
 -> Sent：只推进这个 peer 的 cursor
 -> WouldBlock：不推进、不从待发队列删除，下一调度轮再看
 -> NotConnected：挂起/取消这个 peer transfer，交给恢复
```

不要只是给现有 `SendGoopBaseline(peer)` 的参数赋值：当前基线缓存重播仍经共享广播 outbox，参数不自动等于单播修复。[C09]

预算分两层释放：

- 本地 pending-submit 的调度 reservation 在该项离开本地待提交队列时释放。
- transfer 的未安装窗口/缓存引用按接收信用与 `BaselineApplied` 等业务规则释放。

用同一个 `ReleaseBudget` 同时代表两者会再次把“已发”误判为“已应用”。

### 10.4 保留哪些基线协议

保留 800B 级 chunk、hash、分片范围检查、max cells、分帧安装预算等当前约束。新 API 可运输大消息，不代表一次发完整地图更好。

完整改进流程：

```text
Begin(transferId, floorEpoch, chunkCount, hash)
    -> receiver credit
    -> Chunks，按 peer 独立推进
    -> End
    -> receiver 完整性验证
    -> 分帧安装
    -> BaselineApplied(transferId, hash, installedEpoch)
```

Sockets Reliable 可代替同一连接内的逐运输分片重传需求，**不能代替应用 credit、完整性检查或安装完成确认**。

删除旧 chunk 重试前必须证明：可靠消息在 adapter、staging、deferred、解析、安装队列各段都不会被静默丢弃；重连能重新开始/修复 transfer。否则保留应用超时重同步。

`GoopOps` 与 Baseline 可能跨 lane 到达，仍须通过 floor/branch/transfer 基线屏障防止“End 先于安装”或增量覆盖错基线。不能以“可靠有序”概括跨 lane 的顺序。

### 10.5 事务不能删成裸可靠消息

`ReliableStream` 的 branch/incarnation/domain/txnId、gap window、terminal 状态等仍保留。[C10]

理由：

- SDK reliable 保证当前连接内的运输，不保证断线重连/进程重启后的 exactly-once。
- `SendMessages` 成功不是业务 handler 成功，不是存档提交成功。
- 网络确认不表达“拾取成功”“钱已结算”“基线安装完毕”。
- 对端可能已应用但 ACK 未到，本端重试必须通过业务 key 去重。

允许删减的是被证明重复的“同一连接运输重传”，不是游戏事务账本、幂等、提交或恢复确认。

## 11. Lobby 元数据与新旧兼容

### 11.1 选择版本化 `etgm`，不随意追加键

当前 `etgm` 严格六键。本文选择升级为固定八键 schema，新增：

```text
v = metadata schema version，正式新格式为 2
t = transport capability，正式新格式为 sns1
```

`sns1` 是 Mod 自己定义的传输契约版本，包含 Sockets、固定 virtualPort、lane/policy 约定；不是 Steam SDK interface version。不要把不同 SDK header 版本当成必然互不兼容的游戏协议。

修改 `SteamLobbyMetadata`：

- 加 `MetadataVersion`、`TransportCapability` 字段。
- `Serialize` 新格式恰好输出 `v/t/p/r/c/h/s/j` 八键，沿用现有分隔/编码规则和 512B 上限。
- `TryParse` 对六键旧格式与八键新格式分别验证，拒绝重复键、混合半升级、未知键和值越界。
- 旧六键可以解析为 `Legacy` 用于目录展示“不兼容”，但不能在新后端走 Join。
- 新格式要求 `v=2`、`t=sns1`；不得把未知 t 默认成 Legacy 或 Sockets。
- `MatchesCapabilities` 增加 expected transport capability，所有调用点必须更新。

**实施草案：**

```csharp
public bool MatchesTransport(string expected)
{
    return MetadataVersion == 2 &&
        string.Equals(TransportCapability, expected,
            StringComparison.Ordinal);
}

// Use alongside protocol/recovery/content checks, not instead of them.
```

保留对 label、host id、长度、非法字段的现有防护。metadata 不能放 auth token、真实 IP 或文件路径。

### 11.2 `PublishSteamMetadata` 与 `TrySetSteamRoomJoinable`

发布顺序：

1. `SetLobbyJoinable(false)`。
2. 写新 schema，`j=false`，discovery phase=`publishing`。
3. `BeginSteamHostSession` 真正创建 listener/poll group 成功。
4. 写回 `v=2/t=sns1` 和当前能力，核对 readback。
5. 写 `j=true`、phase=`lobby`；最后才允许 SDK joinable。
6. 任一步失败，保持不可加入并清理本次资源，不发布半成品房间。

现有后续 `TrySetSteamRoomJoinable` 会 parse/serialize metadata，必须保留 v/t，不能一次“准备开始”更新就写回旧六键。[C11]

本地 readback 只证明本地可读，不证明所有远端已收到更新。客户端必须自己读取和完整验证后才 ConnectP2P。

### 11.3 三处加入判断同步更新

| 位置 | 必改 |
| --- | --- |
| `ReadDirectoryRoom` | Compatible 同时包含 schema/transport；不兼容房间不可点击加入 |
| `ValidateSteamRoomAuthority` | LobbyEnter 后再次查 owner、host 真实成员、transport、protocol、recovery、content |
| `SteamLobbySession.HandleLobbyEnter` | 状态机层再次验证相同契约，测试 fake 也覆盖 |

目录预览不是授权。不能只在列表过滤新后端，却让邀请、输入 LobbyID、断线重入绕过 transport 检查。

### 11.4 wire revision 与过渡版本

调查时 `WireProtocol.Revision=79`。[C07] 其他会话可能继续变更，本文不抢占“80”。

上线必须分配新的兼容标记；采用新的 metadata schema/transport 能力，并与当时维护者协调是否合并提高 wire revision。若修改 HELLO 内容、基线 credit 或协议子类型，必须同步按项目规则升级 wire/recovery 能力。

Legacy 与 Sockets 使用不同传输协议，不能在同房间里一个端仍 SendP2PPacket、另一个端只 ReceiveMessagesOnPollGroup。

过渡版若有两个 backend 的测试开关，房间标签必须明确，两端严格相同选择。最终发行删除 Legacy 开关或仅保留离线研究分支，失败时不静默降级。

## 12. 授权热路径与跨文件引用

### 12.1 拆成连接准入与逐包轻校验

当前多个层级会查询 SteamID 和成员身份。[C11][C12] 新后端不应每条消息都枚举 Lobby 成员：

1. 连接准入时查询实际成员、host 和当前权限。
2. 成员回调更新 `membershipGeneration`，对离开/被踢对象立即撤权和关闭连接。
3. 定期有界刷新真实成员，处理回调遗漏；异步刷新失败不能把未知 peer 视为已授权。
4. packet 使用当前 token + SteamID binding + permission snapshot 做 O(1) 检查。
5. 业务层保留 participant/slot/session/floor/transaction 校验，不能用“SDK 身份已认证”替代玩法授权。

被撤权连接的 staging/deferred 必须在实际处理时再次验证，不能依赖入队时曾经合法。

### 12.2 具体替换位置

将下列文件里的 `steamTransport.SteamIdOf(...)` 改为接口 `TryGetSteamId`，`ForgetPeer` 改为统一 Close/RemovePeer 路径，先做资源清理再移除映射：

| 当前文件/位置 | 使用场景 |
| --- | --- |
| `EtgMultiplayerMod.cs`，PeerAddress、PumpReceive | UI 地址显示、Steam 入口授权 |
| `EtgMultiplayerIdentity.cs`，参与者绑定 | SteamID 与稳定身份对应 |
| `EtgMultiplayerSession.cs`，HandlePacket 授权 | 实际连接 sender 与业务身份 |
| `EtgMultiplayerFoyerLobby.cs` | Lobby 名册/成员显示与校验 |
| `EtgMultiplayerLobbyRemoval.cs` | 踢人、摘除连接 |
| `EtgMultiplayerSteamDirectory.cs` | 成员移除、恢复与授权 |
| `EtgMultiplayerSteamBridge.cs` | reconnect、diagnostics、probe |

保留 `TransportKind.Steam` 能避免 Menu/TeamEntry 的 Steam 条件漏掉新后端；但仍要全文检查 concrete class、`Accept`、`HandleFor`、`ForgetPeer` 和 Legacy 统计字段。

`TryGetSteamId` 返回失败时必须拒绝 Steam 数据包，不可回退到消息里自报的 id 或 UDP endpoint。

## 13. 诊断、性能收益与验证口径

### 13.1 新统计结构

`SteamTransportStats` 区分：

- 连接：attempt、Connected、accepted/refused、当前 state、operation/token、endReason。
- 路由：relay/auth availability、当前连接路由可用信息；未知写 unknown，不从“允许 relay”推断实际 relay。
- 发送：submitted/SDK accepted、Ignored、WouldBlock、InvalidParam、local pending bytes/age。
- SDK 队列：pending reliable/unreliable、sent unacked reliable、queue time、各 lane 队列。
- 接收：SDK messages dequeued、copied、released、malformed、unauthorized、stale token。
- 应用：deferred bytes/age、handler 时间、baseline received/installed、transaction applied/committed。
- 生命周期：owned listeners/connections/poll groups/messages、callback queue overflow。

稳态每连接约 1Hz 取一次实时统计即可；发送调度若需要更快快照可限制在固定频率，不每包调用诊断 API。`GetDetailedConnectionStatus` 仅失败/人工诊断时取，文本格式不稳定，禁止解析它驱动 gameplay。[S3]

`steamProbeTransport`、`ProbeSelfP2P` 迁为：

- `CreateSocketPair` 测复制、flags、Release、poll group、关闭。
- `bUseNetworkLoopback=true` 才覆盖本机网络及可用的弱网模拟；默认内存 loopback 不是网络性能测试。
- 真实 Steam 双账号 ConnectP2P 测身份、callback、路由、relay。
- Probe 不在主线程 `Thread.Sleep` 等待 callback，不碰真实存档。

SocketPair 两端初始就 Connected，不会立即发建连 callback；测试必须主动登记这个测试状态，不能等永远不会来的 Connected 事件。两端都要关闭。[S3]

### 13.2 可期待收益，不承诺固定百分比

| 改动 | 可以合理期待 | 不能直接推出 |
| --- | --- | --- |
| 显式 Connected/失败事件 | 建连和重连判断更准确 | 所有掉线消失 |
| poll group + 批量 copy | 减少重复可读查询和 interop 次数 | 零 GC 或零主线程开销 |
| lanes | 减少 bulk 对控制消息的有序阻塞 | 每 lane 独立带宽/拥塞控制 |
| Reliable + 应用去重 | 同连接运输重试交 SDK，重复工作可降低 | 可以删业务 ACK/恢复账本 |
| NoDelay + latest-wins | 旧姿态排队更少 | 唯一事件也能随便丢 |
| Utils 预热 | 可能降低冷启动等待 | InitRelay 返回就一定路由就绪 |
| SDR | 可用时提供 relay、IP 隔离及可能更好的路径 | 任意地区/运营商都降 ping |

SDK 路由与权限必须实测。开源 GameNetworkingSockets 可作头文件/设计参考，但不自动赋予 Valve SDR 服务；Mod 也不自动拥有游戏 AppID 的合作伙伴配置权限。[S1][S6]

### 13.3 与其他优化的边界

这次主线不改插值模型、伤害权威、地图生成算法或存档格式。当前 SampleHistory 的三样本/有限外推可在迁移后用新统计重新评估，不把“换网络 API”包装成能修复所有视觉问题。[C13]

身份授权缓存、公平调度和 baseline 背压属于新 transport 正式可用所需配套；更大的玩法改造应独立提交，方便归因。

## 14. 测试必须怎么写

### 14.1 新增离线测试

建议新增 `SteamSocketsTransportTests.cs`、`SteamSocketsLifecycleTests.cs`、`SteamTransportPolicyTests.cs`、`SteamSocketsBackpressureTests.cs`。使用 fake native bridge，输入可控事件/消息/发送结果，不依赖 Steam 登录。

| 编号 | 用例 | 必须断言 |
| --- | --- | --- |
| T01 | Connect 返回有效 token，尚无 Connected | 无 HELLO、无 NoteTransportOpened、无 Playing |
| T02 | 当前 Connected 重复两次 | manualPeer/admissionAttemptId 只绑定一次 |
| T03 | 旧 attempt Connected 晚到 | 不覆盖当前 peer，不推进当前握手 |
| T04 | 旧终止事件与 native handle 复用 | 不关闭新连接 |
| T05 | 入站 userdata 设置前已排队事件 | 按当前对象重新核验，不套用历史终止状态 |
| T06 | 非成员、非 host、非 Steam identity、重复 peer | 显式拒绝，不分配槽位，不产生无界记录 |
| T07 | 一个 client 断开 | host listener 和其他 client 不受影响 |
| T08 | Listen 创建失败/只有 poll group 成功 | 无可加入 metadata，已创建资源释放 |
| T09 | batch 中间 header/copy 抛异常 | 全批所有 native message 恰好释放一次 |
| T10 | 0B、短头、超 1200B、非法 lane、坏 envelope | 拒绝、有计数、有预算消耗，不进入 gameplay |
| T11 | 80B 消息后接 1200B 消息 | 每个数组长度正确，无尾部复用污染 |
| T12 | Receive Empty/Rejected/Fatal | Empty 停止，Rejected 有界继续，Fatal 明确退出 |
| T13 | 全是非法包的持续流 | 不突破 attempts/时间预算，不无限循环 |
| T14 | receive staging 有数据，SDK 此刻为空 | staging 仍可排出，不依赖 PendingBytes |
| T15 | SendMessages 负结果 | 不重复 Release；逐条结果不误计 accepted |
| T16 | NoDelay/可靠 flags | 禁止 Reliable+NoDelay，正确映射 Ignored |
| T17 | WouldBlock | outbox 不出队、不推进 cursor、不忙重试 |
| T18 | 其中一个 peer 背压 | 其他 peer 的 Control/State 保持进度 |
| T19 | 可靠消息后 deferred 达到上限 | 不静默丢事务；信用/重同步路径可观察 |
| T20 | 原生退出后仍有 pending 队列 | 新提交和旧队列重试都被挡住 |
| T21 | 重连与旧楼层 pending | 不把旧快照/旧 baseline 发到新楼层 |
| T22 | 元数据六键/八键/重复/未知 t/半更新 | 正确展示不兼容或拒绝，不静默 fallback |
| T23 | 所有可发送 opcode | 每个都有显式 policy，无隐式 Event 兜底 |
| T24 | 业务 ACK 丢失后重发同事务 | 远端不重复结算；transport reliable 不替代业务去重 |
| T25 | 同 lane 顺序与跨 lane 重排 | 事务顺序保留；跨 lane 依赖靠应用屏障 |
| T26 | Close/Dispose 连续调用、部分安装失败 | 资源计数归零、无 double free、无游戏 Shutdown |
| T27 | UDP offset/count/新接口 fake | 接口迁移不改变有效数据范围和 UDP 收发行为 |
| T28 | callback 队列满、Accept 延迟超限 | 明确告警/失败，不漏处理导致状态永远悬挂 |

加入测试中区分“发送 ownership”与“应用消息已完成”。不要用一个 `FakeSendAlwaysTrue` 测完全部流程。

### 14.2 现有测试要同步适配

- `test_r12_contracts.ps1`：公共接口签名、SendResult 和 UDP 契约。
- `test_r13_contracts.ps1`：metadata 与 SteamLobbySession 阶段。
- `test_steam_availability.ps1`：新 native 能力缺失/部分安装/重试。
- `test_steam_membership.ps1`：成员撤权、恢复席位、实际 host。
- `test_steam_directory.ps1`：新 capability 发布、目录与加入一致。
- `test_opcode_reachability.ps1`：策略表与实际 opcode 覆盖。
- `test_foyer_lobby.ps1`、`test_exit_gate_contracts.ps1`：连接异步化与退出停发。
- `FourPlayerTeamRecoveryScenario` 的 `TeamOutageTransport`：实现新接口、转发 policy/ReceiveResult，故障注入不吞掉 NotConnected 与 WouldBlock 的区别。

这里只列实施后的测试入口，本文未执行这些产品测试。对历史提取源码 harness，应重新提取/更新待验证方法，不能拿旧 Legacy 的同步逻辑作为 Sockets 结果。

### 14.3 Native POC

关卡顺序：

1. bridge 加载/卸载、ABI size/offset、正确架构。
2. 游戏已初始化 runtime 上取得准确接口，local Steam identity 与游戏一致。
3. callback 派发确实可达，未破坏游戏/Lobby 回调；反复安装失败能清理。
4. SocketPair 单 lane，再 4 lane；验证消息内容、ownership、stats。
5. 创建 P2P listener、真实双账号 Connect、identity、Accept/Connected/Close。
6. 验证 relay/auth 不可用、Steam 掉线时错误可解释，不静默走旧 API。
7. 至少 100 轮建立/关闭，owned resources 归零；压力下 native message 无泄漏。

公共开源头文件只能帮助校对语义，最终 bridge 必须使用已选定、可合法取得的 Steamworks SDK 版本进行构建和 ABI 测试。

### 14.4 真实联机与弱网矩阵

| 场景 | 重点 |
| --- | --- |
| 两账号正常网络 | 冷/热建连、Lobby 邀请/目录、真实 sender |
| 四账号四端 | host 扇出、每 peer 公平、Control 与 bulk 同时运行 |
| RTT 100/200ms、抖动约 30ms | queue age、游戏状态新鲜度、重连 false positive |
| 丢包 1%/5%、乱序、短断网 | reliable 恢复、幂等、应用安装确认 |
| 限速 256/512kbps，单客户端慢 | 只限制慢端 baseline，不阻塞其他客户端 |
| 大量基线 + 弹幕 + 加入/退出 | 控制延迟、主线程 p95/p99、GC、native 内存 |
| 地图加载造成主线程停顿 | callback gap、Accept deadline、连接状态与业务超时区分 |
| native handle/应用恢复代次多次变化 | 旧事件旧包隔离、stable participant 继续一致 |
| 被踢、主动退出、Steam 不可用 | 不自动加回、不静默换后端、不遗留资源 |
| 旧客户端/新房间、新客户端/旧房间 | 加入前明确不兼容，无偶然部分互通 |

弱网工具只作用于专门测试进程/网络，不在玩家正常游戏时更改全局网络配置。模拟规则和作用范围写进测试记录。

性能比较使用相同内容、场景、参与人数及网络条件的固定候选；这是未来测试取证要求，不是要求现在同步其他会话的 DLL。

首轮建议验收目标：

- T01-T28 全部通过；协议/身份/资源错误为零。
- 真实四端连续运行至少 60 分钟，无持续增长的 owned message 或连接泄漏。
- 小样本建连测试每场景至少 20 次，报告成功率及 p50/p95，不只写“能连”。
- bulk 压力下 Control queue age p95 建议目标低于 100ms；不达标则按网络/SDK/managed queue 分层归因。
- State 不出现不断增长的旧快照 FIFO；WouldBlock 后内存仍受限。
- 无重复结算、未安装却提前 Playing、旧连接终止新会话等正确性回归。
- 报告真实数值，不预写“性能提升 30%”。

## 15. 推荐提交顺序与退出条件

| 阶段 | 具体提交 | 阶段退出条件 |
| --- | --- | --- |
| P0 | native bridge POC、SDK/ABI/callback 能力报告、SocketPair | 能获取接口、共享生命周期、可靠释放；失败就继续解决接入，不算迁移完成 |
| P1 | 公共接口、Steam peer 接口、backend 工厂、metadata v2/t | UDP/fake 编译通过；旧新房间明确隔离 |
| P2 | Sockets adapter、异步 Bridge、事件代次、收包复制、关闭/恢复 | 双账号可正常握手与恢复；T01-T14/T20-T22/T26 通过 |
| P3 | opcode policy、4 lane、SendResult 背压、fair scheduling | 全 opcode 明确策略；不可丢语义和跨 lane 屏障通过 |
| P4 | per-peer baseline/checkpoint、credit、减少重复运输重试 | accepted/installed/committed 分层正确，慢端不拖其他端 |
| P5 | 完整真实四端回归、弱网指标、移除 Legacy 路径 | 正式后端不调用旧 API，所有验收证据归档 |

P0/P2 内的小步单 lane 或原重试兼容测试不改变最终迁移目标。P3/P4 的可靠性优化不得先删恢复机制再补测试。

### 15.1 最终清理清单

在产品 `src` 中检查并移除正式 Steam 路径对以下对象的引用：

```text
SendP2PPacket
ReadP2PPacket
IsP2PPacketAvailable
AcceptP2PSessionWithUser
CloseP2PSessionWithUser
GetP2PSessionState
AllowP2PPacketRelay
P2PSessionRequest_t
P2PSessionConnectFail_t
SteamP2PTransport
SteamTransportPolicy.ReliableMode
```

游戏反编译文件、历史文档与专用对照测试可以包含这些名字，不能据此误判产品仍在用；验收检查应限定作用范围，并结合运行时 `backend=steam-sockets` 证据。

构建与打包验证 bridge 缺失、架构不匹配、版本不匹配时错误清晰；不能出现“菜单显示 Steam 可用，直到玩家点加入才崩溃”。

### 15.2 可独立延期的事项

native payload 零拷贝、托管池化、压缩、自动适配插值和更激进的带宽策略可放后续。它们不是完成 API 迁移的借口，也不能挤掉本方案里的生命周期、ownership、backpressure 和兼容性。

## 16. 当前已确认与尚未确认

已确认：当前源码的 Legacy 调用链、接口/收发/授权/元数据的改动点；新 API 的连接、poll group、消息释放、发送所有权及 lane 基本语义；C# 5 构建约束。

尚未实测：这份游戏 runtime 是否能取得所选新版接口、bridge ABI、实际 callback 派发共存、真实 SDR 路由、性能与多机回归。本文提供实现和验证步骤，不把这些关卡写成已经成功。

**最先实施的工作不是换掉一个 DLL 后跑游戏，而是 P0 的受支持 native 接入；随后立即把现有 SteamBridge/Transport 改成真正的 Sockets 生命周期。最终成果是新 API 后端和相应验证，不是 Legacy 的优化版。**

## 17. 参考资料与源码定位

### 17.1 官方资料

- [S1 Steam Networking 总览][S1]
- [S2 ISteamNetworkingMessages][S2]
- [S3 ISteamNetworkingSockets：连接、收发、lanes、状态][S3]
- [S4 steamnetworkingtypes：flags 与类型][S4]
- [S5 ISteamNetworkingUtils][S5]
- [S6 Steam Datagram Relay][S6]
- [S7 已弃用的 ISteamNetworking][S7]
- [S8 Valve 公开 steamnetworkingtypes.h：m_idxLane、userdata 和 callback 配置说明][S8]

查阅日期：2026-09-27。S8 是公开项目的 master 头文件，会变化；它用于核对字段语义，不是本文已选择的 Steamworks 二进制/SDK 版本。实施时固定 SDK 版本和 header hash，作为 bridge 构建证据。

官方对旧 API 的措辞是“已弃用，可能在未来 SDK 中移除”，并未在所引页面给出确定移除日期。**本项目将迁移列为必须完成的目标**，但不将其误写为“今天所有旧版客户端都已不能运行”。

### 17.2 当前源码入口

| 引用 | 源码 |
| --- | --- |
| C01 | [编译脚本与 C# 5 约束][C01] |
| C02 | [ITransport、ReceivedPacket、PeerHandle][C02] |
| C03 | [Legacy Steam adapter][C03] |
| C04 | [Steam Bridge：安装、建连、恢复、关闭][C04] |
| C05 | [PumpReceive；同文件的 SendTo/ChannelIdOf][C05] |
| C06 | [SteamLobbyMetadata 与 SteamLobbySession][C06] |
| C07 | [wire revision 与 datagram budget][C07] |
| C08 | [FrameWorkGovernor][C08] |
| C09 | [Goop baseline outbox][C09] |
| C10 | [可靠事务接收/身份][C10] |
| C11 | [Steam Directory：成员授权、发布、加入校验][C11] |
| C12 | [会话收包授权][C12] |
| C13 | [SampleHistory][C13] |
| C14 | [UDP adapter][C14] |

[S1]: https://partner.steamgames.com/doc/features/multiplayer/networking
[S2]: https://partner.steamgames.com/doc/api/ISteamNetworkingMessages
[S3]: https://partner.steamgames.com/doc/api/ISteamNetworkingSockets
[S4]: https://partner.steamgames.com/doc/api/steamnetworkingtypes
[S5]: https://partner.steamgames.com/doc/api/ISteamNetworkingUtils
[S6]: https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay
[S7]: https://partner.steamgames.com/doc/api/ISteamNetworking
[S8]: https://github.com/ValveSoftware/GameNetworkingSockets/blob/master/include/steam/steamnetworkingtypes.h
[C01]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build_and_run.ps1:9>
[C02]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerTransport.cs:16>
[C03]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamTransport.cs:26>
[C04]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamBridge.cs:442>
[C05]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerMod.cs:4482>
[C06]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamLobby.cs:55>
[C07]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerProtocol.cs:442>
[C08]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerWorkScheduler.cs:27>
[C09]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:563>
[C10]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerReliableStream.cs:32>
[C11]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamDirectory.cs:118>
[C12]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSession.cs:238>
[C13]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSampleHistory.cs:16>
[C14]: <G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerUdpTransport.cs:147>
