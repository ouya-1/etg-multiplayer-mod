# SteamNetworkingSockets 代码修改细则

日期：2026-09-28。基于 10:04:37 审查快照；10:24:23 复核时相关工作文件尚未变化。

本文件补充[审查报告](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移审查建议_2026-09-28.md>)，给实施 agent 具体改法，而非再次罗列问题。R01-R09 与原报告对应，反例及日志仍以原报告为准。

接续入口：[新会话提示词](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets新会话接续提示词_2026-09-28.md>)。交付前于 10:39:30 再核对快照清单，159 个原始文件仍全部一致。

**性质：代码级修改建议，尚未应用到产品代码，也没有声称下面的新增实现已经编译或联机通过。** “替换代码”表示应替换的具体实现；“接线清单”表示必须一起修改的已有调用点。实施时先核对最新源码，不按旧行号机械覆盖。

## 0. 本轮范围与修改顺序

1. R01 可以单独修：先让真 DLL 的事件读取调用合法。
2. R02 可以单独修：准入查询排除正在准入的连接。
3. R03/R04 必须同批落地：真实连接 token、归属校验、终态 Close 和资源对账。
4. R05 在 R03/R04 后落地：重连换句柄与断开范围处理。
5. R06/R07 可独立落地；R08/R09 一起完成收包入口的预算和时间口径。
6. 上述回归通过后再继续原方案 P2.5/P3/P4/P5，不能据此省略双账号、四端及弱网验收。

本轮不改游戏存档格式、插值、伤害权威和地图生成，不替换游戏 `steam_api64.dll`，不删 Legacy 过渡后端，不改变正式 opcode 策略的启用时点。

### 文件清单

源码统一位于：

`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\src`

| 文件 | 必改内容 |
| --- | --- |
| `EtgMultiplayerSteamSocketsTransport.cs` | 事件内存、peer token、当前对象核验、Close、去重、发送结果、收包元数据与时间 |
| `EtgMultiplayerSteamSocketsNative.cs` | 新 native 导出的声明/解析、错误码、ABI 版本 |
| `EtgMultiplayerSteamTransport.cs` | 创建 Sockets adapter 时注入 profileClock；保持 Legacy 分支不变 |
| `EtgMultiplayerSteamBridge.cs` | 入站排除自身、过期事件早退、绑定新 peer、终态业务处理、泵故障上报 |
| `EtgMultiplayerReconnect.cs` | 提取已有重连重置逻辑，允许经验证的 Steam peer 替换 |
| `EtgMultiplayerMod.cs` | `TrySendTo`、attempt/物理读预算、到达时间接入、deferred 再授权 |
| `EtgMultiplayerTransport.cs` | ReceivedPacket 增加仅托管使用的连接 token/lane |
| `EtgMultiplayerUdpTransport.cs` | 非零 offset 实际发送 |
| `EtgMultiplayerCheckpointTransfer.cs` | 发送被拒时不推进 cursor；属于背压第一处消费者 |
| `native/steamnet_bridge/include/etgm_steamnet_bridge.h` | 新导出及稳定错误码 |
| `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` | token 分配、入站认领、checked close、SDK 当前时钟 |
| `tests/steam-sockets/*` | fake 与真实契约一致、加入组合测试 |

## 1. R01：先交付安全的单事件泵，再恢复批量

定位：[PumpEvents](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:307>)。

### 1.1 最小修复：完整替换 PumpEvents

当前委托是 `ref EgmNetEvent`，本次第一步明确只传一个槽位。不要在同一补丁中继续传 `maxEvents=32`。

先增加字段和辅助方法：

```csharp
private bool transportFatal;
internal bool HasFatalError { get { return transportFatal; } }

private void SetTransportFatal(string message)
{
    transportFatal = true;
    lastError = message;
    state = TransportState.Failed;
}
```

然后替换：

```csharp
public void PumpEvents()
{
    if (disposed || transportFatal) return;

    int pumped = 0;
    while (pumped < MaxEventsPerPump)
    {
        eventBuffer[0].structSize = (uint)EventSize;
        if (eventBuffer[0].endDebug == null
            || eventBuffer[0].endDebug.Length != 128)
            eventBuffer[0].endDebug = new byte[128];

        int count = 0;
        int native = exports.EgmNet_DrainEvents(
            contextToken, ref eventBuffer[0], 1, ref count);
        LastCallbackPumpMs = (long)(clock() * 1000.0);

        if (native != (int)EgmNetResult.EGMT_OK)
        {
            BridgeErrors++;
            SetTransportFatal(Describe("DrainEvents", native, null));
            return;
        }
        if (count < 0 || count > 1)
        {
            BridgeErrors++;
            SetTransportFatal("DrainEvents returned an invalid count: " + count);
            return;
        }
        if (count == 0) break;

        HandleEvent(ref eventBuffer[0]);
        pumped++;
        EventsPumped++;
        if (transportFatal) return;
    }
    RecomputeState();
}
```

接线清单：

- `RecomputeState()` 在 `disposed` 判断后增加 `if (transportFatal) { state = TransportState.Failed; return; }`，避免把 Fatal 改回 Connected。
- `BeginListen`、`BeginConnect` 在入口拒绝 `transportFatal`，错误文本用 `LastError`；不能在同一个损坏 adapter 上盲目重试。
- `TickSteamSocketsFlow()` 调 `PumpEvents()` 后检查 `HasFatalError`。本次安装失败应中止并清理，不继续等 20 秒连接超时。
- `LastCallbackPumpMs` 现在表示成功/失败均实际尝试过 pump 的时间；另外保留“最后有事件时间”时必须另起字段，不能混为一谈。

`TickSteamSocketsFlow` 里的故障分支可按以下顺序接入：

```csharp
steamSocketsTransport.PumpEvents();
if (steamSocketsTransport.HasFatalError)
{
    string error = steamSocketsTransport.LastError;
    LeaveSteamLobby("sockets-pump-failed");
    UninstallSteamBridge();
    steamError = error;
    SetSteamEvent("sockets-pump-failed");
    return;
}
```

增加 `steamSocketsFaulted` 闩锁，在以上故障分支调用 Leave/Uninstall **之前**设置为 true；`InstallSteamBridge` 的 Sockets 分支与 `TickSteamBridge` 的自动安装入口均检查它。普通远端断开不得设置该全局闩锁。`TrySend` 的 Fatal 入口返回 NotConnected 并保留错误诊断；`Receive` 返回 Fatal，不能继续调用已损坏的 native context。

特别注意：现有 `RetrySteamAvailability()` 是每 5 秒自动调用的方法，不是显式重试按钮，不能在其中无条件清除闩锁。增加单独的用户动作入口 `RetryFaultedSteamSockets()`，仅由明确的菜单重试动作调用，依次清除闩锁、重新 Install，并重建所需的会话；普通帧循环不得调用这个入口。若本批暂不增加菜单动作，应明确要求重启 Mod 后重试，不做自动卸载/安装循环。

### 1.2 批量版本必须另做内存改动

如果恢复批量，委托改为：

```csharp
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate int EgmNet_DrainEventsDelegate(
    ulong contextToken, IntPtr outEvents, int maxEvents, ref int outCount);
```

adapter 分配 `Marshal.AllocHGlobal(EventSize * PumpBatchEvents)`，逐槽写入 `structSize`；调用后用 `Marshal.PtrToStructure` 逐槽读取。native DTO 的字符串数组是内联内容，不要把含 managed 数组引用的 `EgmNetEvent[]` 当原生连续数组 pin 后传入。

具体地址计算沿用 .NET 3.5 能力，不使用 `IntPtr.Add`：

```csharp
private IntPtr EventAddress(int index)
{
    return new IntPtr(eventMemory.ToInt64() + (long)index * EventSize);
}

// 每次调用前：所有 native 会检查的槽位都初始化。
for (int i = 0; i < offered; i++)
    Marshal.WriteInt32(EventAddress(i), EventSize);

// 返回后先校验 0 <= count <= offered。
EgmNetEvent value = (EgmNetEvent)Marshal.PtrToStructure(
    EventAddress(i), typeof(EgmNetEvent));
```

释放放在 adapter `Dispose` 的 finally 中；构造中途失败也要释放已经分配的 native buffer 与 GCHandle。FakeBridge 的 DrainEvents 同步改成 IntPtr 写槽，不再特意限制一次一条。

验收：真 DLL 空泵返回 OK；1/2/32 条事件内容完整；所有槽位尺寸错误均明确拒绝；重复 pump 不丢字段；Dispose 后不再访问 eventMemory。单槽补丁通过不代表批量版本已经通过。

## 2. R02：去重查询增加 excludedPeer

定位：[HasLivePeerForSteamId](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:413>)。

保留旧重载，避免无关调用点同时改动；新增真正用于准入的重载：

```csharp
internal bool HasLivePeerForSteamId(ulong steamId, out PeerHandle existing)
{
    return HasLivePeerForSteamId(steamId, default(PeerHandle), out existing);
}

internal bool HasLivePeerForSteamId(
    ulong steamId, PeerHandle excludedPeer, out PeerHandle existing)
{
    existing = default(PeerHandle);
    if (steamId == 0UL) return false;
    foreach (KeyValuePair<uint, PeerRecord> pair in byNative)
    {
        PeerRecord record = pair.Value;
        if (record.Released || record.CloseIssued) continue;
        if (record.Peer.Equals(excludedPeer)) continue;
        if (record.SteamId != steamId) continue;
        if (record.State != StateConnected && !IsConnectingState(record.State))
            continue;
        existing = record.Peer;
        return true;
    }
    return false;
}
```

在 `AdmitSteamIncoming` 把调用替换为：

```csharp
if (steamSocketsTransport.HasLivePeerForSteamId(
        ev.RemoteSteamId, peer, out existing))
{
    RefuseSteamIncoming(peer, "duplicate-connection:" + id,
        DisconnectReason.LocalClose);
    return;
}
```

不能只写 `HasLivePeerForSteamId(...) && existing != peer`：如果字典先命中自身、随后还有另一条连接，那种写法会漏掉真正的重复。

测试必须调用产品 `AdmitSteamIncoming`：首个请求 Accept=1；第二个请求被拒；原连接仍连接；改变字典插入顺序，结果不变。

## 3. R03/R04 共用的 native 接口补丁

### 3.1 明确选型

本轮采用：**native 分配连接 token，SDK ConnectionUserData 保存绑定，managed record 持有同一个 token，关键关闭操作在 native 再校验 token。**

不再把 context token 当 connection token，也不让 managed 自己从 raw handle 推测代次。

为控制本轮补丁范围，下面仍保留现有 bridge DTO 内部的 raw handle 字段；它们只能在 adapter/native 层使用。原实施方案要求的“所有 native connection/listener 操作改为不透明 64 位 token”仍是最终 ABI 收口项，不能把本补丁说成已经完成全部该项。后续收口应按本节的绑定规则实现，不另造第二套代次。

### 3.2 固定新增契约

在 native 导出头增加四个函数，`EGMT_CALL` 继续为 cdecl：

```cpp
EGMT_API int32_t EGMT_CALL EgmNet_AllocateConnectionToken(
    uint64_t contextToken, uint64_t* outToken);

EGMT_API int32_t EGMT_CALL EgmNet_ClaimIncomingConnection(
    uint64_t contextToken, uint32_t connection, uint32_t listener,
    int64_t expectedListenerTag, uint64_t expectedSteamId,
    uint64_t* outToken);

EGMT_API int32_t EGMT_CALL EgmNet_CloseConnectionChecked(
    uint64_t contextToken, uint32_t connection, uint64_t expectedToken,
    int32_t endReason, int32_t enableLinger);

EGMT_API int32_t EGMT_CALL EgmNet_GetLocalTimestamp(
    uint64_t contextToken, int64_t* outUsec);
```

追加两个错误码，两边数值一致：

```cpp
EGMT_ERR_CONNECTION_MISMATCH = -14,
EGMT_ERR_TOKEN_EXHAUSTED = -15
```

现有 context/connection DTO 布局不必为这四个导出改变。建议 ABI 由 3 升为 4，因为产品要求的导出集合和连接所有权契约改变；native build id 使用新值，不复用 `2026092704`。

### 3.3 token 分配器

放在 bridge 的模块级状态区，不能放进 `EgmContextClearOpenState` 清理范围：

```cpp
static SRWLOCK g_connectionTokenLock = SRWLOCK_INIT;
static uint64_t g_nextConnectionToken = 0;

static int32_t EgmAllocateConnectionTokenValue(uint64_t* outToken)
{
    if (!outToken) return EGMT_ERR_INVALID_ARGUMENT;
    *outToken = 0;
    AcquireSRWLockExclusive(&g_connectionTokenLock);
    if (g_nextConnectionToken >= UINT64_C(0x7ffffffffffffffe))
    {
        ReleaseSRWLockExclusive(&g_connectionTokenLock);
        return EGMT_ERR_TOKEN_EXHAUSTED;
    }
    *outToken = ++g_nextConnectionToken;
    ReleaseSRWLockExclusive(&g_connectionTokenLock);
    return EGMT_OK;
}

EGMT_API int32_t EGMT_CALL EgmNet_AllocateConnectionToken(
    uint64_t contextToken, uint64_t* outToken)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outToken) return EGMT_ERR_INVALID_ARGUMENT;
        *outToken = 0;
        if (!EgmContextSockets(contextToken)) return EGMT_ERR_CONTEXT_NOT_OPEN;
        return EgmAllocateConnectionTokenValue(outToken);
    EGMT_TRY_END(result)
}
```

约束：正数 token，-1 保留给 SDK，-2/-3 等负数用于 listener；失败的连接尝试也消耗 token，不回退计数器。跨 context 重开不复用；bridge 真正卸载前必须完成 callback 静默与资源归零，不能让新模块实例承接旧模块事件。

### 3.4 认领入站连接

该调用在第一次发现当前入站对象之后、发送 managed IncomingConnection 事件之前执行：

```cpp
EGMT_API int32_t EGMT_CALL EgmNet_ClaimIncomingConnection(
    uint64_t contextToken, uint32_t connection, uint32_t listener,
    int64_t expectedListenerTag, uint64_t expectedSteamId, uint64_t* outToken)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outToken || !connection || !listener
            || expectedListenerTag >= -1 || !expectedSteamId)
            return EGMT_ERR_INVALID_ARGUMENT;
        *outToken = 0;
        ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
        if (!sockets) return EGMT_ERR_CONTEXT_NOT_OPEN;
        SteamNetConnectionInfo_t info;
        memset(&info, 0, sizeof(info));
        if (!sockets->GetConnectionInfo(connection, &info))
            return EGMT_ERR_CONNECTION_MISMATCH;
        if (info.m_hListenSocket != listener
            || info.m_nUserData != expectedListenerTag
            || info.m_identityRemote.m_eType != k_ESteamNetworkingIdentityType_SteamID
            || info.m_identityRemote.GetSteamID64() != expectedSteamId
            || (info.m_eState != k_ESteamNetworkingConnectionState_Connecting
                && info.m_eState != k_ESteamNetworkingConnectionState_FindingRoute))
            return EGMT_ERR_CONNECTION_MISMATCH;

        uint64_t token = 0;
        int32_t rc = EgmAllocateConnectionTokenValue(&token);
        if (rc != EGMT_OK) return rc;
        if (!sockets->SetConnectionUserData(connection, (int64_t)token))
            return EGMT_ERR_CONNECTION_MISMATCH;
        if (!EgmTrackConnection(connection))
        {
            sockets->CloseConnection(connection,
                k_ESteamNetConnectionEnd_App_Generic, "registry-full", false);
            return EGMT_ERR_INTERNAL;
        }
        *outToken = token;
        return EGMT_OK;
    EGMT_TRY_END(result)
}
```

必须同时把 `EgmTrackConnection` 改为幂等，因为 Claim 已跟踪，旧 Accept 路径还会跟踪：

```cpp
// 插在现有 EgmTrackConnection 加锁之后、检查容量之前。
for (int32_t i = 0; i < g_trackedConnectionCount; ++i)
{
    if (g_trackedConnections[i] == handle)
    {
        ReleaseSRWLockExclusive(&g_messageLock);
        return 1;
    }
}
```

未接受的 pending 入站连接也必须被 context 清理覆盖。认领失败时不要对未经归属确认的 raw handle 调无条件 Close；当前对象确属自己 listener 的拒绝/超时，使用专门校验 listener+userdata 的路径关闭，或先成功认领再 checked close。

### 3.5 checked close

```cpp
EGMT_API int32_t EGMT_CALL EgmNet_CloseConnectionChecked(
    uint64_t contextToken, uint32_t connection, uint64_t expectedToken,
    int32_t endReason, int32_t enableLinger)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!connection || !expectedToken
            || expectedToken > UINT64_C(0x7ffffffffffffffe))
            return EGMT_ERR_INVALID_ARGUMENT;
        ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
        if (!sockets) return EGMT_ERR_CONTEXT_NOT_OPEN;
        SteamNetConnectionInfo_t info;
        memset(&info, 0, sizeof(info));
        if (!sockets->GetConnectionInfo(connection, &info))
        {
            EgmUntrackConnection(connection);
            return EGMT_OK;
        }
        if (info.m_nUserData != (int64_t)expectedToken)
            return EGMT_ERR_CONNECTION_MISMATCH;
        if (!sockets->CloseConnection(connection, endReason,
                "etgm-bridge", enableLinger != 0))
            return EGMT_ERR_INTERNAL;
        EgmUntrackConnection(connection);
        return EGMT_OK;
    EGMT_TRY_END(result)
}
```

这段依赖现有“产品生命周期操作在同一游戏主线程串行执行”的纪律。不要随后引入一个并行调用 Close/Connect 的线程，又假设 GetInfo 与 Close 之间天然原子；若引入该线程，必须把全部相关操作统一串行化。

### 3.6 C# 绑定与配套文件

新增对应 delegate：

```csharp
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate int EgmNet_AllocateConnectionTokenDelegate(
    ulong contextToken, ref ulong outToken);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate int EgmNet_ClaimIncomingConnectionDelegate(
    ulong contextToken, uint connection, uint listener,
    long expectedListenerTag, ulong expectedSteamId, ref ulong outToken);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate int EgmNet_CloseConnectionCheckedDelegate(
    ulong contextToken, uint connection, ulong expectedToken,
    int endReason, int enableLinger);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate int EgmNet_GetLocalTimestampDelegate(
    ulong contextToken, ref long outUsec);
```

逐项修改，不能只增加声明：

| 位置 | 修改 |
| --- | --- |
| `EgmtConstants.EGMT_ABI_VERSION` / native `EGMT_ABI_VERSION` | 两边改成 4 |
| `EgmNetResult` 两端 | 追加 -14/-15，不重排旧值 |
| `EgmNetExports` | 新增四个 delegate 字段 |
| `EgmNetExports.AllNames` | 增加四个准确导出名 |
| `EgmNetExports.TryResolve` | 四次 GetProcAddress + GetDelegateForFunctionPointer |
| `build_bridge.ps1` 导出白名单 | 同步四个导出；build stamp 由脚本重新生成 |
| `NativeTests.cs` N01 | 原 23 个改为 27 个；最好比较预期名称集合 |
| `FakeBridgeExports.cs` | 实现 token 分配、Claim 更新 Conn.UserData、checked Close、当前 SDK 时钟 |
| C++ probe 的导出表 | 同步解析并新增测试，不把新增导出放在可选加载路径 |

接口/错误码改动不修改游戏 wire protocol；若后续改变 HELLO、credit 或游戏包格式，另按原方案升级兼容标记。

## 4. R03：adapter 的 token 和事件处理具体改法

### 4.1 PeerRecord 增加 listener 归属

```csharp
public uint Listener;
```

`Token` 必须是真 connection token。`contextToken` 只存在 adapter 字段与 native 事件的 context 检查，不再传给 `NewRecord` 的 token 参数。

出站 `BeginConnect`：

```csharp
ulong connectionToken = 0;
int tokenResult = exports.EgmNet_AllocateConnectionToken(
    contextToken, ref connectionToken);
if (tokenResult != (int)EgmNetResult.EGMT_OK || connectionToken == 0UL)
{
    error = Describe("AllocateConnectionToken", tokenResult, null);
    return false;
}
request.connectionTag = checked((long)connectionToken);
```

把成功后的创建替换为：

```csharp
PeerRecord record = NewRecord(result.connection, connectionToken,
    operation, attempt, steamId, true);
record.Listener = 0;
```

删除 managed `tagCounter` 分配连接 token 的路径。listener 的负数计数仍独立；原 `listenerTagCounter <= -MaxTag` 判断方向错误，计数实际是正向累加，应改为 `listenerTagCounter >= MaxTag`。

### 4.2 当前归属核验统一成一个函数

```csharp
private bool TryGetOwnedInfo(PeerRecord record, out EgmNetConnectionInfo info)
{
    if (!QueryConnectionInfo(record.Native, out info)) return false;
    if (record.Token == 0UL || record.Token > (ulong)long.MaxValue) return false;
    if (info.connectionUserData != (long)record.Token) return false;
    if (info.remoteIdentityType != 16 || info.remoteSteamId != record.SteamId)
        return false;
    if (!record.Outbound && info.listenSocket != record.Listener) return false;
    return true;
}
```

`16` 在该文件可命名为 `IdentityTypeSteamId`，与当前固定 SDK 枚举对照测试。更理想的最终 ABI 将身份类型转换为 bridge 自有枚举；本轮不要直接新增另一套未经验证的 Steamworks 结构绑定。

这里返回 false 后，**不能立即据历史 ev.newState 修改或关闭 record**。实际实现建议把查询结果拆为 `Owned/Gone/Mismatch/NativeError`：

- Owned：用查询结果推进状态。
- Gone：确认该 native 对象不存在，可移除 managed 记录并通知结束。
- Mismatch：只记 stale/contradicted；必要时让本 adapter 显式失败并对账，不关闭该 raw handle。
- NativeError：上报 native 调用错误，不伪造远端断开。

不要沿用当前 `QueryConnectionInfo` 把查询调用失败与 `exists=0` 合并后的 bool 来决定破坏性操作。

### 4.3 HandleEvent 重写顺序

保持现有 Enqueue/统计助手，但按下面顺序重写主体；这是控制流要求，不是额外再包一层旧 HandleEvent：

1. `eventType` 不符直接忽略；`ev.contextToken != contextToken` 记 stale 并返回。
2. raw handle 已有 record：先校验事件快照的正 token 等于 record.Token；不相等的旧事件直接计数并早退。通过快照过滤后，无论 SteamID 是否一致，都查询当前对象并再次校验 record.Token。删除“只有 SteamID 不同才 Reconcile”的条件。
3. raw handle 尚无 record：查询当前对象，以当前 listener、负数 listenerTag、Steam identity、Connecting 状态认领，不先相信 `ev.newState`。
4. 调 Claim 获得独立 token，再 `NewRecord(raw, token, operation, 0, currentSteamId, false)`，保存 `record.Listener = listener`。
5. 在本地 `effective` DTO 里填写当前查询的 state/SteamID/endReason/endDebug，以及已认领 token，不把旧事件字段回填到新记录。
6. Connected：入站还没有 Accepted 时拒绝异常推进；否则只发一次 Connected。
7. Terminal：先制作业务终止事件，再按第 5 节 checked close，最后移除记录。
8. Connecting：未 Accepted 且尚未上报时只发一次 IncomingConnection。

已知 record 的核心替换：

```csharp
if (ev.userData <= 0 || (ulong)ev.userData != record.Token)
{
    EventsStale++;
    return;
}
EgmNetConnectionInfo current;
if (!TryGetOwnedInfo(record, out current))
{
    EventsContradicted++;
    return;
}
EventsReconciled++;
record.State = current.state;

EgmNetEvent effective = ev;
effective.newState = current.state;
effective.remoteSteamId = current.remoteSteamId;
// 已在入口校验过相等；保留真实事件快照的 token，不给旧事件补标签。
effective.userData = ev.userData;
effective.endReason = current.endReason;
effective.endDebug = current.endDebug;
```

上述片段仅演示 Owned 分支；Gone/NativeError 按前一节分别实现，不能全部永久 return 导致幽灵记录。

入站 NewRecord 必须用 Claim 返回值，不能继续写 `NewRecord(... ev.contextToken ...)`。认领后同一次处理要么重新查询，要么将已确认的 current userdata 更新为新 token；不能拿旧的 listenerTag 再走一次 token 检查，把刚认领的连接误拒。

必须区分首次认领与已绑定事件：

- 首次未绑定入站的旧回调只用于提示查询。当前查询确实属于当前 listener/tag 时，Claim 成功后直接走“首次认领”分支，生成一个当前认领事实的 IncomingConnection 事件并返回；不要将原生历史回调伪造成带新 token 的 Connected/terminal 回调。
- 已绑定后排队的旧负 listenerTag、0、-1 或旧正 token 回调不允许驱动状态；上面的过滤必须执行。
- 为避免认领前产生的终态回调被过滤后留下记录，在每次 PumpEvents 结束前增加一次有界当前对象对账：对 `byNative.Values` 建立快照，每帧最多检查 `MaxEventsPerPump` 条，超过时保存轮转游标；调用 Owned/Gone/Mismatch/NativeError 分类查询，仅按当前查询结果生成一次状态转换。该路径不接收历史 ev 参数，不借用历史 endReason；诊断计为 reconciliation。在有界队列的现有容量内运行，不能遍历无限增长容器。
- Accept 成功后也将该 record 加入下次对账，覆盖 SDK 没有再次送出正 token 回调的边界。终态对账仍执行 checked close，不能绕过第 5 节。

这些区别与固定 SDK [SetConnectionUserData 注释](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/include/steam/isteamnetworkingsockets.h:197>)一致：队列中的回调保留入队时 userdata，而待接收消息会更新到最新 userdata。FakeBridge 应模拟两者的不同，不能在 Claim 时回填已排队回调。

### 4.4 上层代次过滤必须真正 return

`HandleSteamSocketsEvent` 开头替换仅计数的分支：

```csharp
if (ev.OperationGeneration != steamSocketsOperation
    || (ev.AttemptGeneration != 0
        && ev.AttemptGeneration != steamSocketsAttempt))
{
    steamSocketsStaleEvents++;
    return;
}
```

入站 attempt=0 仍必须属于当前 listener operation，不能完全绕过 operation 检查。相同 operation 下只有当前尝试的 Connected 才能进入客户端绑定；非当前出站事件不能被伪装成 inbound connected。

`BeginSteamHostListener` 不要在已有 listener 时无理由增加 operation；`CloseSteamTransportSessions` 先增加 operation、清待消费 managed events，再释放资源。

验收保留原 W03A/B 形状，改为断言：不同连接 token 不同；旧 userdata 的同账号终态不能使当前连接失效；发出的事件代次不能由新 record 替旧回调“洗成”新 attempt。

## 5. R04：终态也经过 checked close；CloseAll 改释放顺序

定位：[CloseRecord](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:995>)。

### 5.1 替换 CloseRecord 的 native 调用

```csharp
private void CloseRecord(PeerRecord record, DisconnectReason reason)
{
    if (record == null || record.Released) return;
    if (!record.CloseIssued)
    {
        int native = exports.EgmNet_CloseConnectionChecked(
            contextToken, record.Native, record.Token, EndReasonFor(reason), 0);
        if (native == (int)EgmNetResult.EGMT_ERR_CONNECTION_MISMATCH)
        {
            EventsContradicted++;
            Release(record); // 只摘自己的 managed 映射，不碰新 native 对象。
            return;
        }
        if (native != (int)EgmNetResult.EGMT_OK)
        {
            BridgeErrors++;
            SetTransportFatal(Describe("CloseConnectionChecked", native, null));
            return; // 未确认释放，不提前遗失可对账记录。
        }
        record.CloseIssued = true;
    }
    Release(record);
}
```

terminal 分支中，用 `CloseRecord(record, DisconnectReason.RemoteClose)` 替换直接 `Release(record)`。事件的 EndReason/EndDebug 先从当前查询复制出来，再 Close；本地 Close 的应用原因不覆盖诊断里的实际终止原因。

`EndReasonFor` 也要改：不要把 SDK 系统原因 `5003` 当应用自定义关闭码传回。应用主动超时使用 1000-1999 内自有值，例如 1002；SDK 回报的 5003 保留在事件诊断即可。

### 5.2 Release 条件删除，清理该 peer 的 staging

```csharp
private void Release(PeerRecord record)
{
    if (record == null || record.Released) return;
    record.Released = true;
    record.State = StateDead;
    PeerRecord mapped;
    if (byNative.TryGetValue(record.Native, out mapped)
        && ReferenceEquals(mapped, record))
        byNative.Remove(record.Native);
    if (byPeerId.TryGetValue(record.Peer.id, out mapped)
        && ReferenceEquals(mapped, record))
        byPeerId.Remove(record.Peer.id);

    int count = pendingPackets.Count;
    for (int i = 0; i < count; i++)
    {
        ReceivedPacket packet = pendingPackets.Dequeue();
        if (!packet.peer.Equals(record.Peer)) pendingPackets.Enqueue(packet);
    }
}
```

### 5.3 CloseAll 顺序

增加 `closingAll` 字段，入站认领与新 BeginConnect/BeginListen 检查该字段。CloseAll 使用 try/finally 恢复闩锁：

1. `closingAll=true`，不再准入；清 managed 事件队列。
2. 对 `byNative.Values` 的快照逐条 CloseRecord。
3. 若任一 checked close 失败，不声称本次已归零；让卸载流程由 CloseContext 最终清理并记录残留。
4. 再关闭 listener，最后 DestroyPollGroup；只有 native 成功或 context 已确认销毁后才清对应句柄字段。
5. 清 staging，`started=false`。正常 CloseAll 后状态为 Closed，不保留现在“started=true 所以永远 Connecting”的行为。

`RecomputeState` 的优先级固定为：disposed -> Closed；transportFatal -> Failed；listener 存在 -> Listening；有 Connected -> Connected；有在途连接 -> Connecting；其余 -> Closed。主机失去一个客户端，不改变 listener 的 Listening 状态。

在 `Dispose` 中使用 finally 释放所有 pin/native buffer；若 native 清理失败，仍由上层 CloseContext 做最终兜底，并将 failure 带入报告。

验收：远端关闭后 CloseCalls=1；重复事件/重复 Dispose 仍为 1；不等到 CloseContext 才清零；listener 关闭不能掩盖未按 peer 归账的资源。

## 6. R05：重连分支绑定新 peer，复用原恢复重置逻辑

定位：[CompleteSteamClientBinding](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamBridge.cs:562>)与[ReconnectCurrentClient](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerReconnect.cs:538>)。

### 6.1 保存稳定 host 与绑定 peer

在 SteamBridge 增加：

```csharp
private ulong steamSocketsAttemptHost;
private ulong steamSocketsBoundHost;
private PeerHandle steamSocketsBoundPeer;
```

- BeginConnect 成功时记录 `steamSocketsAttemptHost = host`。
- 完成绑定先要求 `ev.RemoteSteamId == steamSocketsAttemptHost`，不能只判断它是任意合法成员。
- 第一次成功绑定后记录 BoundHost/BoundPeer。
- 普通连接断开时保留 BoundHost，供重连核验；真正 Leave/卸载时三者清零。
- `CompleteSteamClientBinding` 成功前再次确认该 host 与当前 `steamLobby.HostSteamId` 一致；房主已经更换时走原拒绝/恢复流程，不换绑新房主。

### 6.2 提取恢复重置的公共尾部，不复制两份

把 `ReconnectCurrentClient` 中 `peers.Clear()` 到 `ProtectForRecovery()` 的原有代码提取为：

```csharp
private void ResetCurrentClientForReconnect()
{
    peers.Clear();
    foreach (int slot in new List<int>(remotePlayers.Keys))
        RemoveRemotePlayer(slot);
    mySlot = 0;
    hasRosterRevision = false;
    sinceLastRx = PeerTimeout;
    helloTimer = 0f;
    link = LinkState.Connecting;
    linkError = "";
    int droppedStreams = blankStreams.DropAll();
    Log.LogInfo("reliable streams dropped on reconnect: dropped="
        + droppedStreams + " " + blankStreams.Describe());
    ProtectForRecovery();
}
```

保留旧入口的等价行为：

```csharp
private bool ReconnectCurrentClient(PeerHandle target)
{
    if (!recoveryRuntimeEnabled || !IsClient || !sessionStarted
        || !manualPeer.Equals(target)) return false;
    PersistClientRecovery();
    ResetCurrentClientForReconnect();
    return true;
}
```

新增 Sockets 专用换绑入口，调用方已经完成 expected-host 核验：

```csharp
private bool RebindSteamClientForReconnect(PeerHandle target, ulong host)
{
    if (!IsClient || !HasManualPeer || !target.IsValid
        || activeTransportKind != TransportKind.Steam
        || SelectedSteamBackendKind() != SteamBackendKind.Sockets
        || steamSocketsBoundHost == 0UL || steamSocketsBoundHost != host
        || steamSocketsTransport == null
        || !steamSocketsTransport.IsPeerConnected(target))
        return false;

    ulong actualHost;
    if (!steamSocketsTransport.TryGetSteamId(target, out actualHost)
        || actualHost != host) return false;

    PeerHandle old = manualPeer;
    if (sessionStarted && recoveryRuntimeEnabled)
        PersistClientRecovery(); // 失败时保留现有有效 journal，不清成首次加入。
    SetManualPeer(target);       // 同时生成新的 admissionAttemptId。
    steamSocketsBoundPeer = target;
    DropDeferredPacketsFrom(old);

    if (sessionStarted && recoveryRuntimeEnabled)
        ResetCurrentClientForReconnect();
    else
    {
        peers.Clear();
        mySlot = 0;
        hasRosterRevision = false;
        sinceLastRx = PeerTimeout;
        helloTimer = 0f;
        link = LinkState.Connecting;
        linkError = "";
    }
    return true;
}
```

补一个与现有三条 deferred 队列同步的删除函数：

```csharp
private void DropDeferredPacketsFrom(PeerHandle old)
{
    int count = deferredDatagrams.Count;
    for (int i = 0; i < count; i++)
    {
        byte[] bytes = deferredDatagrams.Dequeue();
        PeerHandle source = deferredSources.Dequeue();
        long received = deferredReceivedTicks.Dequeue();
        if (source.Equals(old))
        {
            deferredQueueBytes -= bytes.Length;
            continue;
        }
        deferredDatagrams.Enqueue(bytes);
        deferredSources.Enqueue(source);
        deferredReceivedTicks.Enqueue(received);
    }
    if (deferredQueueBytes < 0) deferredQueueBytes = 0;
}
```

`recovering` 分支替换为：

```csharp
if (recovering)
{
    if (!RebindSteamClientForReconnect(target, ev.RemoteSteamId))
    {
        steamSocketsTransport.Close(target, DisconnectReason.ProtocolError);
        FailSteamConnectAttempt(true, "reconnect-rebind-failed");
        return;
    }
    if (steamLobby != null) steamLobby.NoteReconnectEstablished();
    return;
}
```

注意调用前后 `steamSocketsAttemptHasPeer=false` 只设置一次；失败分支仍能调度下一次退避。首次正常绑定的 `SetManualPeer` 后设置 BoundHost/BoundPeer。

不得在这个分支调用 `PrepareClientRecovery()` 或 `ClearPeerState()`：二者会清掉超出传输连接范围的现有状态。保持 `participantId`、`connectionProcessId`、session/floor identity 和有效 journal；`admissionAttemptId` 因新连接重新分配。无恢复模式下的 in-game 行为需沿用现有产品规则，不能假装完成库存恢复。

### 6.3 终态事件的业务处理

客户端：只有事件 peer 等于 BoundPeer 时才 `steamLobby.NoteSessionFailure(...)`，保留稳定 host、有效 journal，设置 `sinceLastRx=PeerTimeout`、`link=Connecting`。之后由既有 TickSteamReconnect 调退避，不在回调里立即递归 Connect。

主机：复用现有超时清理路径，不能调用“主动退出”的 `HandlePeerLeaveRequest`：

```csharp
private void HandleSteamHostPeerDisconnected(PeerHandle handle)
{
    Peer old;
    if (!peers.TryGetValue(handle, out old) || old == null) return;
    peers.Remove(handle);
    DropDeferredPacketsFrom(handle);
    if (TryHoldLobbySeat(handle, old)) return;
    DropConnection(handle, old, "expired");
}
```

原因：`HandlePeerLeaveRequest` 还会 `ReleaseDepartedSeat`，把应供重连恢复的席位释放掉。此处不得关闭 host listener 或清其他客户端。

验收：W06 改为 `manualPeer == newPeer`、BindCalls=1；重复 Connected 不再次换 admission id；新 HELLO 发向新 peer；一端掉线不摘其他端；重连仍需 baseline/恢复 ACK，不直接置 Playing。

## 7. R06：发送结果映射与第一个背压消费者

### 7.1 adapter 增加纯映射函数

```csharp
internal static SendResult MapSdkSendResult(long value, DeliveryKind delivery)
{
    if (value > 0) return SendResult.Sent;
    // 当前每次 entryCount=1，0 不可能代表同批前一条失败。
    if (value == 0) return SendResult.Failed;
    if (value == -25) return SendResult.WouldBlock;   // LimitExceeded
    if (value == -3 || value == -11) return SendResult.NotConnected;
    if (value == -8) return SendResult.InvalidPacket;
    if (value == -41 && delivery == DeliveryKind.UnreliableNoDelay)
        return SendResult.Dropped;
    return SendResult.Failed;
}
```

固定 SDK 数值需要由 native header 对照测试；不能让 fake 自己定义错误值再自证。例如旧 fake 把 -6 注释成 InvalidState 就应改正。

在 TrySend 内保留所有权检查及 finally unpin，移除旧的 `number == 0 -> WouldBlock`/全部负数 Failed 分支，按上述 result 更新对应计数。新增 `SendsDropped`，不要把 Dropped/WouldBlock 算进 SendsFailed；原始 `messageNumberOrResult` 留在诊断字段。

单条返回 0 计为契约异常。未来真正批量发送时，“后续未尝试”应由批次结果独立表达，不能又混成普通 SDK queue-full。

### 7.2 给 SendTo 加返回值，但不迫使所有旧调用点立即改动

把当前 SendTo 主体移到 `private SendResult TrySendTo(byte[] pkt, PeerHandle to)`，保留兼容包装：

```csharp
private void SendTo(byte[] pkt, PeerHandle to)
{
    TrySendTo(pkt, to);
}
```

原主体的返回点逐项调整：

| 分支 | 返回值 |
| --- | --- |
| native exit gate | NotConnected；保留 nativeLeaveSendsBlocked |
| pkt 为空或小于最小 header | InvalidPacket；不能继续访问 pkt[4] |
| 没有 activeTransport/无效 peer | NotConnected |
| Sent/BufferConsumed | 完成现有统计后原样返回 result |
| WouldBlock/NotConnected/InvalidPacket/Dropped | 完成各自计数后原样返回 result |
| 其他错误 | 完成原错误统计后原样返回 result |

不要另写第二份统计逻辑，也不要在 wrapper 与 TrySendTo 各计一次 attempts。

### 7.3 直接替换 SendCheckpointChunks 的发送循环

```csharp
for (int i = 0; i < budget; i++)
{
    byte[] packet = BuildCheckpointPacket(kind, slot, epoch, floor,
        id, host, process, sender, sender.cursor);
    SendResult result = TrySendTo(packet, endpoint);
    if (result != SendResult.Sent && result != SendResult.BufferConsumed)
        break;
    sender.cursor += CheckpointChunkBytes;
    if (sender.cursor >= sender.bytes.Length) sender.cursor = 0;
}
```

保留现有 `nextSend=now+0.1f`，避免 WouldBlock 后同一帧忙重试。长期 NotConnected 由 checkpoint/session 生命周期取消或恢复，不让底层偷偷缓存。

### 7.4 Goop baseline 不能只把 Dequeue 改成 Peek

`TickGoopBaselineOutbox` 当前一个全局 queue 扇出多个 peer。正确的下一步数据结构是“每 peer 一个 pending queue”，每项至少固定 `{Peer, ConnectionToken, SessionEpoch, Floor, BaselineId, byte[] Payload}`。

具体推进规则：

1. Enqueue 时冻结本批目标，不在每次重试中重新广播给已接收的 peer。
2. 发之前核验 token/session/floor；过期项取消并释放原 governor 计账。
3. round-robin 选 peer，每 peer 每轮最多尝试一项；WouldBlock 不出队，并让下一个 peer 获得尝试机会。
4. 只有 Sent/BufferConsumed 才 Dequeue、扣 pending bytes、调用对应的 EndBulkTransfer。
5. `installed/committed` 仍由原业务 ACK 推进，不由 Sent 推进。

这部分属于后续 P3/P4，不能用单个“所有 peer 都成功才弹出”的全局队首替代，否则一个慢客户端仍阻塞其他端。先落地 TrySendTo/Checkpoint 的可验证改动，再做 per-peer 队列，不把两者混称已完成。

## 8. R07：UDP 非零 offset 的精确替换

定位：[UdpTransport.TrySend](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerUdpTransport.cs:165>)。

最保守、不改变 socket 使用方式的补丁：

```csharp
byte[] payload = buffer;
if (offset != 0)
{
    payload = new byte[count];
    Buffer.BlockCopy(buffer, offset, payload, 0, count);
}
client.Send(payload, count, peer.endpoint);
```

替换原 `client.Send(buffer, count, peer.endpoint)` 一行即可，原参数边界检查和错误分类保留。offset=0 不多分配；非零 offset 仅分配有效子段。

之后确有性能需求时再切到底层 `Socket.SendTo(buffer, offset, count, ...)`，不要为了这次契约修复顺带重构 UDP 生命周期。

验收：`[10,11,20,21], offset=2, count=2` 实际收到 `[20,21]`；offset=0、结尾恰好贴边、负数/溢出拒绝、发送后调用方修改数组均覆盖。

## 9. R08：接收数据、staging 和帧预算同时修改

### 9.1 ReceivedPacket 增加纯 managed 元数据

```csharp
public ulong connectionToken; // UDP 为 0，Sockets 为当前 record.Token。
public int lane;              // UDP 不使用；不进入游戏 wire payload。
```

### 9.2 native 批次内逐槽校验后再分配数组

在当前 `for (int i=0; i<slots; ++i)` 的 Array.Copy 之前：

```csharp
EgmNetReceivedMessage slot = receiveSlots[i];
PeerRecord record;
if (slot.truncated != 0 || slot.copied <= 0
    || slot.copied > MaxDatagramBytes || slot.copied != slot.size
    || slot.lane < 0 || slot.lane >= laneCount
    || !byNative.TryGetValue(slot.connection, out record)
    || record.Released || record.CloseIssued
    || record.State != StateConnected
    || (!record.Outbound && !record.Accepted)
    || slot.connectionUserData <= 0
    || (ulong)slot.connectionUserData != record.Token)
{
    ReceiveRefused++;
    continue;
}
```

随后填 `item.peer=record.Peer`、`item.connectionToken=record.Token`、`item.lane=slot.lane`。不要再用只按 raw handle 的 `PeerOf` 来跳过这些核验。

native 原始消费数应在读回合法 `messagesReceived` 后立即计入 `ReceiveMessagesReceived`，不受后面被拒收/是否分配成功影响。继续验证 `messagesReleased == messagesReceived`；不相等应进入明确的传输故障，而不仅留一个计数继续收。

协议 header/envelope 校验继续使用现有 `IsCompletePacket`，不要在 adapter 中复制另一套游戏解析器。要在 `PumpReceive` 进入延迟队列/业务处理前校验，并把不合格包计入预算。

### 9.3 staging 出队再次检查

```csharp
private bool IsCurrentStagedPacket(ReceivedPacket packet)
{
    PeerRecord record;
    return packet != null && TryGetRecord(packet.peer, out record)
        && !record.CloseIssued && record.State == StateConnected
        && (record.Outbound || record.Accepted)
        && record.Token == packet.connectionToken;
}
```

每次 `pendingPackets.Dequeue()` 后调用。不通过返回 Rejected，并消耗本轮 attempt；不要返回 Packet，也不要无限 while 跳过。R04 的 Release 已主动移除该 peer 的 staging，此处是第二道保护。

### 9.4 SetReceiveBatchLimit 允许真正的 0

```csharp
internal void SetReceiveBatchLimit(int limit)
{
    receiveBatchLimit = Math.Max(0, Math.Min(ReceiveBatchSlots, limit));
}
```

Receive 顺序固定为：disposed/fatal -> Fatal；有 staging -> 尝试交付；limit=0 -> Empty（不读 native）；无 pollGroup -> 按未启动/已故障明确返回；否则做 native batch。

### 9.5 PumpReceive 增加三个独立预算

在方法本地变量增加：

```csharp
int attempts = 0;
int nativeRemaining = MaxDatagramsPerFrame;
```

保留原 `processed` 作为 handler/deferred 工作量，不再把它当作物理读取量。原 hard deadline 继续保留。

主循环的核心接线：

```csharp
// 外层同时检查 attempts < MaxDatagramsPerFrame 和 processed 上限。
if (socketsForReceive != null)
{
    if (nativeRemaining <= 0 && socketsForReceive.StagedCount == 0) break;
    int free = socketsForReceive.StagingCapacity - socketsForReceive.StagedCount;
    socketsForReceive.SetReceiveBatchLimit(Math.Min(nativeRemaining, free));
}

long beforeRead = socketsForReceive == null ? 0L
    : socketsForReceive.ReceiveMessagesReceived;
attempts++;
ReceiveResult receivedResult = activeTransport.Receive(out received);
if (socketsForReceive != null)
{
    long consumed = socketsForReceive.ReceiveMessagesReceived - beforeRead;
    nativeRemaining -= (int)Math.Min((long)nativeRemaining, Math.Max(0L, consumed));
}
```

后面的 Rejected、无归属、未经授权、坏 header 分支可以 continue，因为 attempts/physical budget 已经扣过；不能在这些分支重新加回额度。

deferred 排出也消耗 attempts，避免全无效 deferred 绕过条数上限；它不重复扣 nativeRemaining、不重复记物理收包。对 deferred source 重新检查当前 Steam peer 是否仍连接、`SteamPacketAuthorized` 是否仍为真，然后才能 HandlePacket。

验收：一帧持续灌入 1000 个超限/坏身份包，物理消费不超过配置上限、attempt 不超上限、仍受 hard deadline；全有效流、混合流、只剩一个额度、只有 staging 均覆盖。

## 10. R09：用 SDK 的“现在”对钟，并把到达时间用进业务泵

### 10.1 native 当前时钟导出

```cpp
EGMT_API int32_t EGMT_CALL EgmNet_GetLocalTimestamp(
    uint64_t contextToken, int64_t* outUsec)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outUsec) return EGMT_ERR_INVALID_ARGUMENT;
        *outUsec = 0;
        ISteamNetworkingUtils* utils = EgmContextUtils(contextToken);
        if (!utils) return EGMT_ERR_CONTEXT_NOT_OPEN;
        *outUsec = (int64_t)utils->GetLocalTimestamp();
        return EGMT_OK;
    EGMT_TRY_END(result)
}
```

不传入任何消息时间戳；这里只返回当前 SDK 时钟。

### 10.2 adapter 配对采样

```csharp
private bool TryAnchorReceiveClock()
{
    if (receiveClockAnchored) return true;
    double before = clock();
    long sdkNow = 0;
    int native = exports.EgmNet_GetLocalTimestamp(contextToken, ref sdkNow);
    double after = clock();
    if (native != (int)EgmNetResult.EGMT_OK || sdkNow <= 0 || after < before)
        return false;
    receiveClockOffsetSeconds = (before + after) * 0.5 - sdkNow / 1000000.0;
    receiveClockAnchored = true;
    TimestampAnchors++;
    return true;
}

private double ReceiveTimestamp(long usec)
{
    if (usec <= 0 || !TryAnchorReceiveClock())
    {
        TimestampMissing++;
        return clock();
    }
    double received = usec / 1000000.0 + receiveClockOffsetSeconds;
    double now = clock();
    if (received > now + 0.5)
    {
        TimestampFuture++;
        return now;
    }
    return received;
}
```

正常情况下在首次读取 native batch 前尝试 Anchor，避免把大段收包处理时间混入测量。记录采样区间 `after-before`；过大时下一帧重采，不能把加载卡顿期间的宽误差当精确时钟。context/SDK 时钟世代变化时创建新 adapter，不沿用旧偏移。

### 10.3 注入与 ProfileSeconds 相同的时钟

在 [InstallSteamTransport 的 Sockets 构造点](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamTransport.cs:42>)，将 clock delegate 改为：

```csharp
delegate { return profileClock.Elapsed.TotalSeconds; }
```

核对 `ProfileSeconds` 使用 `Stopwatch.Frequency` 后，增加转换助手：

```csharp
private long PacketReceivedTicks(ReceivedPacket packet, long fallback)
{
    if (activeTransportKind != TransportKind.Steam || steamSocketsTransport == null)
        return fallback;
    double value = packet.receivedAt;
    if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;
    double now = profileClock.Elapsed.TotalSeconds;
    return (long)(Math.Min(value, now) * System.Diagnostics.Stopwatch.Frequency);
}
```

该助手只用于 Sockets 路径；UDP 当前 clock 仍是 Unity 实时钟，不得未经换算直接转换成 profileClock ticks。

`PumpReceive` 拿到合法 packet 后计算一次：

```csharp
long receivedTicks = PacketReceivedTicks(received, profileClock.ElapsedTicks);
```

再修改三个位置：

1. `deferredReceivedTicks.Enqueue(profileClock.ElapsedTicks)` 改为 `Enqueue(receivedTicks)`。
2. 立即处理路径不再重新声明 receivedTicks，也不写 queueDelay=0，改为 `Math.Max(0.0, ProfileSeconds(profileClock.ElapsedTicks - receivedTicks))`。
3. `ProfileDatagram(data, handlerStartTicks, receivedTicks)` 分开传处理开始与真正接收时间。

验收：SDK 当前=10s、本地=100s、首包接收=5s，应得到 receivedAt=95s；后续 SDK=10.1s 的新包应得到 100.1s，而不是 105.1s。立即处理路径也应记录原生队列等待，不只记录 managed deferred 等待。

## 11. 测试与提交拆分

建议新增独立的产品组合测试文件，不覆盖旧测试来“让红灯消失”。测试编号由实施 agent 与当前套件协调，避免抢占 A25 等编号。

| 提交 | 最少测试 |
| --- | --- |
| C1 事件 ABI | 默认槽位失败见证转为正确初始化；真 DLL 空泵；单槽成功；批量另行验证 |
| C2 准入 | 真实 Admit 首次 Accept；排除自身后仍查到另一个重复；不同 SteamID |
| C3 token/lifetime | token 唯一；同 SteamID 旧事件；认领前 listener userdata；remote close 恰好一次；资源归零 |
| C4 reconnect | 新 manualPeer；新 HELLO 目标；恢复身份不变；旧 deferred 丢弃；主机其余两端存活 |
| C5 send/UDP | -25/-41/-3/-8/-11/0；checkpoint 不推进 cursor；非零 offset 字节完全一致 |
| C6 receive/time | 非法 lane/token；全坏包预算；staging 关闭隔离；首包积压 5 秒不污染时钟 |

FakeBridge 必须同步做到：

- DrainEvents 检查调用者尺寸；单槽补丁只允许 count<=1，批量补丁真正写多槽。
- 每次 native token 分配递增；不同连接不得返回固定 context token。
- Claim 把 `Conn.UserData` 改成正 token；Accept 不能再重置为 listener tag。
- Receive 的 `connectionUserData` 来自对应 Conn.UserData，不能继续恒写 0。
- GetLocalTimestamp 返回独立的当前 SDK clock，不从某条 Message.TimeReceivedUsec 推算。
- remote close 不自动让资源消失，必须等 checked Close；listener close 的副作用也要符合 SDK。

原审查 `run_review_witnesses.ps1` 是缺陷见证：修复后其“期待复现”可能返回非零，这不是产品回归。应把它的场景移植为期待正确行为的新测试，并重新建立新源码快照。

### 11.1 不可跳过的集成门

1. C# 5 编译，确保没有引入 `IntPtr.Add`、现代语法或不兼容运行时 API。
2. native bridge ABI/导出验证；所有 DTO size/offset 检查保留，版本缺失明确报错。
3. 产品 managed adapter -> 真 bridge -> SDK 的实际生命周期测试。C++ probe 通过不替代这一层。
4. UDP 与 Lobby 既有回归；邀请/目录/输入 LobbyID 均检查相同 capability。
5. 原 P2.5/P5 的真实账号、四端、弱网与资源压力证据。环境不满足时明确记未验证。

### 11.2 完成记录模板

每个提交或小任务在原进度文件追加：

```text
任务：Rxx / 原阶段 Px.x
修改：文件 + 函数 + 关键契约
源码/bridge：hash + ABI/build id
验证：命令 + 输入快照 + 结构化结果
反例转正：原 Wxx 现在断言什么
未验证：真实 Steam/游戏恢复/弱网的具体范围
下一步：下一个补丁及其依赖
```

不要把“新增函数”“编译通过”“fake 通过”“真 DLL 参数通过”“真实游戏会话通过”合并成一个“完成”。
