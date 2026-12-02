// 迁移计划 3 / 4.4 / 4.5：native SteamNetworkingSockets bridge 的托管侧绑定。
//
// 边界纪律（违反其中任何一条都会让"迁移完成"变成无法验证的说法）：
//   * Steam API 只在 bridge 里被调用。托管侧**看不到**任何 Valve 结构体/常量，
//     也不自己去加载 steam_api64.dll；SDK 常量由 native 翻译成 mod 自己的枚举。
//   * bridge 发出的 64 位 token 是**不透明**的（context/listener/connection 都一样）。
//     native 的 32 位连接 handle 会复用，只能出现在 DTO 字段里，不能当业务身份。
//   * 加载必须显式：给出确定的文件路径与受信根目录，校验模块真实位置、PE 架构、
//     build id 与 stamp，**不**依赖当前工作目录或 PATH 搜索同名 DLL（计划 4.4）。
//   * 任何一步失败都返回稳定失败码，绝不"加载不了就悄悄用旧的 ISteamNetworking"。
//
// 运行期自检：加载时用 EgmNet_GetAbiLayout / EgmNet_GetDtoLayout 把本文件里的
// managed DTO 与 bridge 的实际布局逐字段对照（Marshal.SizeOf/OffsetOf，计划 4.4）。
// 因此 managed 声明过期会**当场失败**，而不是在联机跑到一半时错位读内存。
//
// 本文件里 <generated:bridge-dto> 与 </generated:bridge-dto> 之间的内容由
// native/steamnet_bridge/tools/gen_managed_dto.py 从 include/etgm_steamnet_bridge.h 生成：
// 改布局请改头文件再运行该工具，不要手改生成区。

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace EtgMultiplayer
{
    // <generated:bridge-dto>
    // 以下内容由 tools/gen_managed_dto.py 从 include/etgm_steamnet_bridge.h 生成。
    // 重新生成：py -3.13 native/steamnet_bridge/tools/gen_managed_dto.py

    // bridge 头文件里的常量，名字与 native 侧逐字一致（便于跨语言 grep）。
    internal static class EgmtConstants
    {
        internal const uint EGMT_ABI_VERSION = 5u;
        internal const int EGMT_MAX_PATH = 260;
        internal const int EGMT_MAX_TEXT = 512;
        internal const int EGMT_MAX_VERSION_TEXT = 24;
        internal const int EGMT_MAX_INTERFACE_TEXT = 32;
        internal const int EGMT_MAX_MODULE_NAME = 32;
        internal const int EGMT_MAX_SDK_ID = 64;
        internal const int EGMT_MAX_ARCH_TEXT = 16;
        internal const int EGMT_MAX_BUILD_STAMP = 24;
        internal const int EGMT_MAX_ABI_FIELDS = 64;
        internal const int EGMT_MAX_ABI_FIELD_NAME = 48;
        internal const int EGMT_MAX_EVENT_TEXT = 128;
        internal const int EGMT_MAX_LANES = 8;
        internal const int EGMT_EVENT_QUEUE_CAPACITY = 256;
        internal const int EGMT_MAX_SEND_ENTRIES = 64;
        internal const int EGMT_MAX_RECEIVE_SLOTS = 64;
    }

    internal enum EgmNetResult
    {
        EGMT_OK = 0,
        EGMT_ERR_INVALID_ARGUMENT = -1,
        EGMT_ERR_ABI_MISMATCH = -2,
        EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING = -3,
        EGMT_ERR_STEAM_RUNTIME_NOT_INITIALIZED = -4,
        EGMT_ERR_STEAM_EXPORT_MISSING = -5,
        EGMT_ERR_INTERFACE_UNAVAILABLE = -6,
        EGMT_ERR_INTERNAL = -7,
        EGMT_ERR_NOT_IMPLEMENTED = -8,
        EGMT_ERR_UNSUPPORTED_ARCHITECTURE = -9,
        EGMT_ERR_BUFFER_TOO_SMALL = -10,
        EGMT_ERR_CONTEXT_ALREADY_OPEN = -11,
        EGMT_ERR_CONTEXT_NOT_OPEN = -12,
        EGMT_ERR_IDENTITY_MISMATCH = -13,
        EGMT_ERR_CONNECTION_MISMATCH = -14,
        EGMT_ERR_TOKEN_EXHAUSTED = -15,
    }

    internal enum EgmNetFailureStage
    {
        EGMT_STAGE_NONE = 0,
        EGMT_STAGE_ARGUMENTS = 1,
        EGMT_STAGE_RUNTIME_MODULE = 2,
        EGMT_STAGE_RUNTIME_EXPORTS = 3,
        EGMT_STAGE_RUNTIME_INITIALIZED = 4,
        EGMT_STAGE_SOCKETS_INTERFACE = 5,
        EGMT_STAGE_UTILS_INTERFACE = 6,
        EGMT_STAGE_LOCAL_IDENTITY = 7,
        EGMT_STAGE_INTERNAL = 8,
        EGMT_STAGE_CALLBACK_REGISTRATION = 9,
        EGMT_STAGE_CONNECTION = 10,
        EGMT_STAGE_LISTEN_SOCKET = 11,
        EGMT_STAGE_CONNECT = 12,
        EGMT_STAGE_ACCEPT = 13,
    }

    internal enum EgmNetArch
    {
        EGMT_ARCH_UNKNOWN = 0,
        EGMT_ARCH_X86 = 1,
        EGMT_ARCH_X64 = 2,
        EGMT_ARCH_ARM64 = 3,
    }

    internal enum EgmNetCallbackMode
    {
        EGMT_CALLBACK_MODE_UNKNOWN = 0,
        EGMT_CALLBACK_MODE_NOT_REGISTERED = 1,
        EGMT_CALLBACK_MODE_MANUAL_PUMP = 2,
        EGMT_CALLBACK_MODE_GAME_STEAMAPI_PUMP = 3,
    }

    internal enum EgmNetLaneSupport
    {
        EGMT_LANES_UNKNOWN = 0,
        EGMT_LANES_SUPPORTED = 1,
        EGMT_LANES_UNSUPPORTED = 2,
    }

    internal enum EgmNetDtoId
    {
        EGMT_DTO_ABI_FIELD = 1,
        EGMT_DTO_ABI_LAYOUT = 2,
        EGMT_DTO_PROBE_INPUT = 3,
        EGMT_DTO_PROBE_RESULT = 4,
        EGMT_DTO_CONTEXT_CONFIG = 5,
        EGMT_DTO_CONTEXT_INFO = 6,
        EGMT_DTO_CONTEXT_STATUS = 7,
        EGMT_DTO_EVENT = 8,
        EGMT_DTO_SOCKET_PAIR_REQUEST = 9,
        EGMT_DTO_SOCKET_PAIR_RESULT = 10,
        EGMT_DTO_CONNECTION_STATE = 11,
        EGMT_DTO_SEND_ENTRY = 12,
        EGMT_DTO_SEND_REQUEST = 13,
        EGMT_DTO_SEND_RESULT_ENTRY = 14,
        EGMT_DTO_SEND_RESULT = 15,
        EGMT_DTO_RECEIVED_MESSAGE = 16,
        EGMT_DTO_RECEIVE_REQUEST = 17,
        EGMT_DTO_RECEIVE_RESULT = 18,
        EGMT_DTO_LANE_STATS = 19,
        EGMT_DTO_CONNECTION_STATS = 20,
        EGMT_DTO_MESSAGE_COUNTERS = 21,
        EGMT_DTO_LISTEN_REQUEST = 22,
        EGMT_DTO_LISTEN_RESULT = 23,
        EGMT_DTO_CONNECT_REQUEST = 24,
        EGMT_DTO_CONNECT_RESULT = 25,
        EGMT_DTO_ACCEPT_REQUEST = 26,
        EGMT_DTO_ACCEPT_RESULT = 27,
        EGMT_DTO_CONNECTION_INFO = 28,
        EGMT_DTO_LANE_CONFIG_REQUEST = 29,
    }

    internal enum EgmNetEventType
    {
        EGMT_EVENT_NONE = 0,
        EGMT_EVENT_CONNECTION_STATUS_CHANGED = 1,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetProbeInput
    {
        public uint structSize;
        public uint abiVersion;
        public ulong gameSteamId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetProbeResult
    {
        public uint structSize;
        public int nativeResult;
        public uint abiVersion;
        public uint buildId;
        public int bridgeArch;
        public int processArch;
        public int steamRuntimeOwnedByGame;
        public int steamRuntimeModuleLoaded;
        public int steamRuntimeModuleInGameDir;
        public int steamRuntimeInitialized;
        public int callbackDeliveryMode;
        public int lanesSupported;
        public int failureStage;
        public int socketsInterfaceAcquired;
        public int utilsInterfaceAcquired;
        public int localIdentityAvailable;
        public int localIdentityIsSteamId;
        public int localIdentityMatchesGame;
        public int relayStatusQueried;
        public int relayAvailability;
        public int authenticationAvailability;
        public int reserved0;
        public ulong socketsLocalSteamId;
        public ulong gameLocalSteamId;
        public ulong gameSteamUserId;
        public ulong gameSteamPipeId;
        public ulong runtimeModuleSize;
        public ulong runtimeModuleTimestamp;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] socketsInterfaceRequested;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] socketsInterfaceAcquired_Text;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] utilsInterfaceRequested;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] utilsInterfaceAcquired_Text;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public byte[] sdkHeaderId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 24)]
        public byte[] bridgeBuildStamp;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] bridgeArchText;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] processArchText;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] runtimeModuleName;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 24)]
        public byte[] runtimeModuleVersion;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 260)]
        public byte[] runtimeModulePath;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 260)]
        public byte[] gameExecutablePath;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetAbiField
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)]
        public byte[] name;
        public int size;
        public int offset;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetAbiLayout
    {
        public uint structSize;
        public uint abiVersion;
        public uint buildId;
        public uint fieldCount;
        public uint reserved0;
        public uint reserved1;
        public int probeResultSize;
        public int probeInputSize;
        public int pointerSize;
        public int reserved2;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public EgmNetAbiField[] fields;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetDtoLayout
    {
        public uint structSize;
        public uint dtoId;
        public uint abiVersion;
        public uint buildId;
        public int dtoSize;
        public int fieldCount;
        public int maxFields;
        public int reserved0;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public EgmNetAbiField[] fields;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetContextConfig
    {
        public uint structSize;
        public uint abiVersion;
        public uint flags;
        public uint reserved0;
        public ulong expectedSteamId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetContextInfo
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public ulong localSteamId;
        public int callbackDeliveryMode;
        public int callbackRegistrationIssued;
        public int queueCapacity;
        public int failureStage;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] socketsInterfaceAcquired;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] utilsInterfaceAcquired;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetEvent
    {
        public uint structSize;
        public int eventType;
        public ulong contextToken;
        public ulong sequence;
        public uint connectionHandle;
        public int oldState;
        public int newState;
        public int endReason;
        public int remoteIdentityType;
        public int reserved0;
        public uint listenSocket;
        public ulong remoteSteamId;
        public long userData;
        public long queuedAtMs;
        public int endDebugTruncated;
        public int reserved1;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
        public byte[] endDebug;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetContextStatus
    {
        public uint structSize;
        public int contextOpen;
        public ulong contextToken;
        public int callbackDeliveryMode;
        public int registeredSinks;
        public int queueDepth;
        public int queueCapacity;
        public int queueHighWater;
        public int droppedEvents;
        public int reserved0;
        public ulong eventsEnqueued;
        public ulong eventsDrained;
        public ulong lastCallbackTickMs;
        public ulong contextOpenedTickMs;
        public ulong successfulOpens;
        public ulong failedOpens;
        public ulong closedContexts;
        public ulong staleCallbackInvocations;
        public ulong eventsAbandoned;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetSocketPairRequest
    {
        public uint structSize;
        public uint abiVersion;
        public ulong contextToken;
        public int useNetworkLoopback;
        public int laneCount;
        public int reserved0;
        public int reserved1;
        public long userData1;
        public long userData2;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public int[] lanePriorities;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public ushort[] laneWeights;
        public int reserved2;
        public int reserved3;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetSocketPairResult
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public uint connection1;
        public uint connection2;
        public int useNetworkLoopback;
        public int lanesConfigured;
        public int lanesRequested;
        public int userDataApplied;
        public int failureStage;
        public int lanesResult;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetConnectionState
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public uint connection;
        public int exists;
        public int state;
        public int endReason;
        public int realtimeStatusOk;
        public int reserved0;
        public ulong userData;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetSendEntry
    {
        public uint connection;
        public int lane;
        public int flags;
        public int reserved0;
        public IntPtr data;
        public int size;
        public int reserved1;
        public long tag;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetSendRequest
    {
        public uint structSize;
        public uint abiVersion;
        public ulong contextToken;
        public IntPtr entries;
        public int entryCount;
        public int deleteFailedMessages;
        public int allocateMode;
        public int reserved0;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetSendResultEntry
    {
        public uint structSize;
        public int reserved0;
        public long tag;
        public long messageNumberOrResult;
        public int allocated;
        public int attempted;
        public int queued;
        public int keptBack;
        public int releasedByBridge;
        public int reserved1;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetSendResult
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public int entriesOffered;
        public int entriesAllocated;
        public int entriesQueued;
        public int entriesFailed;
        public int entriesNotAttempted;
        public int ownedByRuntime;
        public int keptBack;
        public int releasedByBridge;
        public IntPtr entries;
        public int entriesCapacity;
        public int reserved0;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetReceivedMessage
    {
        public uint structSize;
        public uint connection;
        public int lane;
        public int flags;
        public long messageNumber;
        public long connectionUserData;
        public long timeReceivedUsec;
        public long size;
        public int capacity;
        public int copied;
        public int truncated;
        public int reserved0;
        public IntPtr data;
        public int reserved1;
        public int reserved2;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetReceiveRequest
    {
        public uint structSize;
        public uint abiVersion;
        public ulong contextToken;
        public uint connection;
        public uint pollGroup;
        public IntPtr messages;
        public int slotCount;
        public int reserved0;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetReceiveResult
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public int slotsOffered;
        public int messagesReceived;
        public int messagesReleased;
        public int bytesCopied;
        public int truncatedCount;
        public int bytesTruncated;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetLaneStats
    {
        public int pendingUnreliable;
        public int pendingReliable;
        public int sentUnackedReliable;
        public int reserved0;
        public long queueTimeUsec;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetConnectionStats
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public uint connection;
        public int exists;
        public int state;
        public int realtimeOk;
        public int lanesRequested;
        public int lanesReported;
        public int reserved0;
        public int pingMs;
        public float qualityLocal;
        public float qualityRemote;
        public float outPacketsPerSec;
        public float outBytesPerSec;
        public float inPacketsPerSec;
        public float inBytesPerSec;
        public int sendRateBytesPerSecond;
        public int pendingUnreliable;
        public int pendingReliable;
        public int sentUnackedReliable;
        public int maxJitterUsec;
        public int reserved1;
        public long queueTimeUsec;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public EgmNetLaneStats[] lanes;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetMessageCounters
    {
        public uint structSize;
        public int nativeResult;
        public int contextOpen;
        public int reserved0;
        public ulong messagesAllocated;
        public ulong messagesHandedToRuntime;
        public ulong messagesKeptBack;
        public ulong messagesReleasedByBridge;
        public ulong messagesNotAttempted;
        public ulong sendBatches;
        public ulong receiveCalls;
        public ulong messagesReceived;
        public ulong messagesReleasedAfterReceive;
        public ulong bytesReceived;
        public ulong bytesTruncated;
        public ulong freeCallbacksObserved;
        public ulong doubleFreeDetected;
        public ulong foreignFreeCallbacks;
        public ulong liveBuffers;
        public ulong pollGroupsCreated;
        public ulong pollGroupsDestroyed;
        public ulong liveConnections;
        public ulong livePollGroups;
        public ulong connectionsClosedByContext;
        public ulong pollGroupsClosedByContext;
        public ulong listenSocketsCreated;
        public ulong listenSocketsDestroyed;
        public ulong liveListenSockets;
        public ulong listenSocketsClosedByContext;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetLaneConfigRequest
    {
        public int laneCount;
        public int pollGroup;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public int[] lanePriorities;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public ushort[] laneWeights;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetListenRequest
    {
        public uint structSize;
        public uint abiVersion;
        public ulong contextToken;
        public int virtualPort;
        public int minBytesPerSecond;
        public int maxBytesPerSecond;
        public long listenerTag;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetListenResult
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public uint listener;
        public int virtualPort;
        public int userDataApplied;
        public int failureStage;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetConnectRequest
    {
        public uint structSize;
        public uint abiVersion;
        public ulong contextToken;
        public ulong remoteSteamId;
        public long connectionTag;
        public int virtualPort;
        public int allowIce;
        public EgmNetLaneConfigRequest lanes;
        public int minBytesPerSecond;
        public int maxBytesPerSecond;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetConnectResult
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public uint connection;
        public int lanesConfigured;
        public int lanesRequested;
        public int lanesResult;
        public int assignedToPollGroup;
        public int userDataApplied;
        public int failureStage;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetAcceptRequest
    {
        public uint structSize;
        public uint abiVersion;
        public ulong contextToken;
        public uint connection;
        public int allowIce;
        public EgmNetLaneConfigRequest lanes;
        public ulong expectedToken;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetAcceptResult
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public uint connection;
        public int accepted;
        public int acceptResult;
        public int lanesConfigured;
        public int lanesResult;
        public int assignedToPollGroup;
        public int failureStage;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct EgmNetConnectionInfo
    {
        public uint structSize;
        public int nativeResult;
        public ulong contextToken;
        public uint connection;
        public int exists;
        public int state;
        public int remoteIdentityType;
        public int remoteIdentitySize;
        public uint listenSocket;
        public int endReason;
        public int reserved0;
        public long connectionUserData;
        public ulong remoteSteamId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public uint[] addressRemoteIpv6;
        public ushort addressRemotePort;
        public ushort reserved1;
        public uint popRemote;
        public uint popRelay;
        public int flags;
        public int endDebugTruncated;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
        public byte[] endDebug;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
        public byte[] description;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] addressRemoteText;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
        public byte[] detail;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetAbiLayoutDelegate(ref EgmNetAbiLayout outLayout);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_ProbeCapabilitiesDelegate(ref EgmNetProbeInput inProbe, ref EgmNetProbeResult outResult);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetDtoLayoutDelegate(ref EgmNetDtoLayout outLayout);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_OpenContextDelegate(ref EgmNetContextConfig config, ref EgmNetContextInfo outInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_CloseContextDelegate(ulong contextToken);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_DrainEventsDelegate(ulong contextToken, ref EgmNetEvent outEvents, int maxEvents, ref int outCount);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetContextStatusDelegate(ref EgmNetContextStatus outStatus);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_InitRelayDelegate(ulong contextToken, ref int outRelayAvailability, ref int outAuthenticationAvailability);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_CreateSocketPairDelegate(ref EgmNetSocketPairRequest request, ref EgmNetSocketPairResult outResult);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetConnectionStateDelegate(ulong contextToken, uint connection, ref EgmNetConnectionState outState);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_CloseConnectionDelegate(ulong contextToken, uint connection, int endReason, int enableLinger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_SendMessagesDelegate(ref EgmNetSendRequest request, ref EgmNetSendResult outResult);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_ReceiveMessagesDelegate(ref EgmNetReceiveRequest request, ref EgmNetReceiveResult outResult);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_CreatePollGroupDelegate(ulong contextToken, ref uint outPollGroup);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_DestroyPollGroupDelegate(ulong contextToken, uint pollGroup);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_SetConnectionPollGroupDelegate(ulong contextToken, uint connection, uint pollGroup);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetConnectionStatsDelegate(ulong contextToken, uint connection, ref EgmNetConnectionStats outStats);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetMessageCountersDelegate(ref EgmNetMessageCounters outCounters);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_CreateListenSocketP2PDelegate(ref EgmNetListenRequest request, ref EgmNetListenResult outResult);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_CloseListenSocketDelegate(ulong contextToken, uint listener);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_ConnectP2PDelegate(ref EgmNetConnectRequest request, ref EgmNetConnectResult outResult);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_AcceptConnectionDelegate(ref EgmNetAcceptRequest request, ref EgmNetAcceptResult outResult);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetConnectionInfoDelegate(ulong contextToken, uint connection, ref EgmNetConnectionInfo outInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_AllocateConnectionTokenDelegate(ulong contextToken, ref ulong outToken);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_ClaimIncomingConnectionDelegate(ulong contextToken, uint connection, uint listener, long expectedListenerTag, ulong expectedSteamId, ref ulong outToken);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_CloseConnectionCheckedDelegate(ulong contextToken, uint connection, ulong expectedToken, int endReason, int enableLinger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_GetLocalTimestampDelegate(ulong contextToken, ref long outUsec);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int EgmNet_FlushMessagesOnConnectionDelegate(ulong contextToken, uint connection, ulong expectedToken, ref int outSdkResult);

    // 导出面：28 个导出全部按名字解析，缺任何一个都算加载失败（计划 4.4）。
    internal sealed class EgmNetExports
    {
        internal EgmNet_GetAbiLayoutDelegate EgmNet_GetAbiLayout;
        internal EgmNet_ProbeCapabilitiesDelegate EgmNet_ProbeCapabilities;
        internal EgmNet_GetDtoLayoutDelegate EgmNet_GetDtoLayout;
        internal EgmNet_OpenContextDelegate EgmNet_OpenContext;
        internal EgmNet_CloseContextDelegate EgmNet_CloseContext;
        internal EgmNet_DrainEventsDelegate EgmNet_DrainEvents;
        internal EgmNet_GetContextStatusDelegate EgmNet_GetContextStatus;
        internal EgmNet_InitRelayDelegate EgmNet_InitRelay;
        internal EgmNet_CreateSocketPairDelegate EgmNet_CreateSocketPair;
        internal EgmNet_GetConnectionStateDelegate EgmNet_GetConnectionState;
        internal EgmNet_CloseConnectionDelegate EgmNet_CloseConnection;
        internal EgmNet_SendMessagesDelegate EgmNet_SendMessages;
        internal EgmNet_ReceiveMessagesDelegate EgmNet_ReceiveMessages;
        internal EgmNet_CreatePollGroupDelegate EgmNet_CreatePollGroup;
        internal EgmNet_DestroyPollGroupDelegate EgmNet_DestroyPollGroup;
        internal EgmNet_SetConnectionPollGroupDelegate EgmNet_SetConnectionPollGroup;
        internal EgmNet_GetConnectionStatsDelegate EgmNet_GetConnectionStats;
        internal EgmNet_GetMessageCountersDelegate EgmNet_GetMessageCounters;
        internal EgmNet_CreateListenSocketP2PDelegate EgmNet_CreateListenSocketP2P;
        internal EgmNet_CloseListenSocketDelegate EgmNet_CloseListenSocket;
        internal EgmNet_ConnectP2PDelegate EgmNet_ConnectP2P;
        internal EgmNet_AcceptConnectionDelegate EgmNet_AcceptConnection;
        internal EgmNet_GetConnectionInfoDelegate EgmNet_GetConnectionInfo;
        internal EgmNet_AllocateConnectionTokenDelegate EgmNet_AllocateConnectionToken;
        internal EgmNet_ClaimIncomingConnectionDelegate EgmNet_ClaimIncomingConnection;
        internal EgmNet_CloseConnectionCheckedDelegate EgmNet_CloseConnectionChecked;
        internal EgmNet_GetLocalTimestampDelegate EgmNet_GetLocalTimestamp;
        internal EgmNet_FlushMessagesOnConnectionDelegate EgmNet_FlushMessagesOnConnection;

        internal static readonly string[] AllNames = new string[]
        {
            "EgmNet_GetAbiLayout",
            "EgmNet_ProbeCapabilities",
            "EgmNet_GetDtoLayout",
            "EgmNet_OpenContext",
            "EgmNet_CloseContext",
            "EgmNet_DrainEvents",
            "EgmNet_GetContextStatus",
            "EgmNet_InitRelay",
            "EgmNet_CreateSocketPair",
            "EgmNet_GetConnectionState",
            "EgmNet_CloseConnection",
            "EgmNet_SendMessages",
            "EgmNet_ReceiveMessages",
            "EgmNet_CreatePollGroup",
            "EgmNet_DestroyPollGroup",
            "EgmNet_SetConnectionPollGroup",
            "EgmNet_GetConnectionStats",
            "EgmNet_GetMessageCounters",
            "EgmNet_CreateListenSocketP2P",
            "EgmNet_CloseListenSocket",
            "EgmNet_ConnectP2P",
            "EgmNet_AcceptConnection",
            "EgmNet_GetConnectionInfo",
            "EgmNet_AllocateConnectionToken",
            "EgmNet_ClaimIncomingConnection",
            "EgmNet_CloseConnectionChecked",
            "EgmNet_GetLocalTimestamp",
            "EgmNet_FlushMessagesOnConnection",
        };

        internal static bool TryResolve(IntPtr module, out EgmNetExports exports, out string error)
        {
            exports = new EgmNetExports();
            error = null;
            for (int i = 0; i < AllNames.Length; i++)
            {
                if (SteamSocketsPlatform.GetProcAddress(module, AllNames[i]) == IntPtr.Zero)
                {
                    error = "bridge export missing: " + AllNames[i];
                    exports = null;
                    return false;
                }
            }
            exports.EgmNet_GetAbiLayout = (EgmNet_GetAbiLayoutDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetAbiLayout"), typeof(EgmNet_GetAbiLayoutDelegate));
            exports.EgmNet_ProbeCapabilities = (EgmNet_ProbeCapabilitiesDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_ProbeCapabilities"), typeof(EgmNet_ProbeCapabilitiesDelegate));
            exports.EgmNet_GetDtoLayout = (EgmNet_GetDtoLayoutDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetDtoLayout"), typeof(EgmNet_GetDtoLayoutDelegate));
            exports.EgmNet_OpenContext = (EgmNet_OpenContextDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_OpenContext"), typeof(EgmNet_OpenContextDelegate));
            exports.EgmNet_CloseContext = (EgmNet_CloseContextDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_CloseContext"), typeof(EgmNet_CloseContextDelegate));
            exports.EgmNet_DrainEvents = (EgmNet_DrainEventsDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_DrainEvents"), typeof(EgmNet_DrainEventsDelegate));
            exports.EgmNet_GetContextStatus = (EgmNet_GetContextStatusDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetContextStatus"), typeof(EgmNet_GetContextStatusDelegate));
            exports.EgmNet_InitRelay = (EgmNet_InitRelayDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_InitRelay"), typeof(EgmNet_InitRelayDelegate));
            exports.EgmNet_CreateSocketPair = (EgmNet_CreateSocketPairDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_CreateSocketPair"), typeof(EgmNet_CreateSocketPairDelegate));
            exports.EgmNet_GetConnectionState = (EgmNet_GetConnectionStateDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetConnectionState"), typeof(EgmNet_GetConnectionStateDelegate));
            exports.EgmNet_CloseConnection = (EgmNet_CloseConnectionDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_CloseConnection"), typeof(EgmNet_CloseConnectionDelegate));
            exports.EgmNet_SendMessages = (EgmNet_SendMessagesDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_SendMessages"), typeof(EgmNet_SendMessagesDelegate));
            exports.EgmNet_ReceiveMessages = (EgmNet_ReceiveMessagesDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_ReceiveMessages"), typeof(EgmNet_ReceiveMessagesDelegate));
            exports.EgmNet_CreatePollGroup = (EgmNet_CreatePollGroupDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_CreatePollGroup"), typeof(EgmNet_CreatePollGroupDelegate));
            exports.EgmNet_DestroyPollGroup = (EgmNet_DestroyPollGroupDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_DestroyPollGroup"), typeof(EgmNet_DestroyPollGroupDelegate));
            exports.EgmNet_SetConnectionPollGroup = (EgmNet_SetConnectionPollGroupDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_SetConnectionPollGroup"), typeof(EgmNet_SetConnectionPollGroupDelegate));
            exports.EgmNet_GetConnectionStats = (EgmNet_GetConnectionStatsDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetConnectionStats"), typeof(EgmNet_GetConnectionStatsDelegate));
            exports.EgmNet_GetMessageCounters = (EgmNet_GetMessageCountersDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetMessageCounters"), typeof(EgmNet_GetMessageCountersDelegate));
            exports.EgmNet_CreateListenSocketP2P = (EgmNet_CreateListenSocketP2PDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_CreateListenSocketP2P"), typeof(EgmNet_CreateListenSocketP2PDelegate));
            exports.EgmNet_CloseListenSocket = (EgmNet_CloseListenSocketDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_CloseListenSocket"), typeof(EgmNet_CloseListenSocketDelegate));
            exports.EgmNet_ConnectP2P = (EgmNet_ConnectP2PDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_ConnectP2P"), typeof(EgmNet_ConnectP2PDelegate));
            exports.EgmNet_AcceptConnection = (EgmNet_AcceptConnectionDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_AcceptConnection"), typeof(EgmNet_AcceptConnectionDelegate));
            exports.EgmNet_GetConnectionInfo = (EgmNet_GetConnectionInfoDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetConnectionInfo"), typeof(EgmNet_GetConnectionInfoDelegate));
            exports.EgmNet_AllocateConnectionToken = (EgmNet_AllocateConnectionTokenDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_AllocateConnectionToken"), typeof(EgmNet_AllocateConnectionTokenDelegate));
            exports.EgmNet_ClaimIncomingConnection = (EgmNet_ClaimIncomingConnectionDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_ClaimIncomingConnection"), typeof(EgmNet_ClaimIncomingConnectionDelegate));
            exports.EgmNet_CloseConnectionChecked = (EgmNet_CloseConnectionCheckedDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_CloseConnectionChecked"), typeof(EgmNet_CloseConnectionCheckedDelegate));
            exports.EgmNet_GetLocalTimestamp = (EgmNet_GetLocalTimestampDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_GetLocalTimestamp"), typeof(EgmNet_GetLocalTimestampDelegate));
            exports.EgmNet_FlushMessagesOnConnection = (EgmNet_FlushMessagesOnConnectionDelegate)Marshal.GetDelegateForFunctionPointer(
                SteamSocketsPlatform.GetProcAddress(module, "EgmNet_FlushMessagesOnConnection"), typeof(EgmNet_FlushMessagesOnConnectionDelegate));
            return true;
        }
    }

    // DTO 目录：加载时逐个用 EgmNet_GetDtoLayout 与托管声明对照（计划 4.4）。
    internal static class EgmNetDtoCatalog
    {
        internal struct Entry
        {
            internal uint id;
            internal Type type;
            internal Entry(uint id, Type type)
            {
                this.id = id;
                this.type = type;
            }
        }

        internal static readonly Entry[] Entries = new Entry[]
        {
            new Entry((uint)EgmNetDtoId.EGMT_DTO_ABI_FIELD, typeof(EgmNetAbiField)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_ABI_LAYOUT, typeof(EgmNetAbiLayout)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_PROBE_INPUT, typeof(EgmNetProbeInput)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_PROBE_RESULT, typeof(EgmNetProbeResult)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONTEXT_CONFIG, typeof(EgmNetContextConfig)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONTEXT_INFO, typeof(EgmNetContextInfo)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONTEXT_STATUS, typeof(EgmNetContextStatus)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_EVENT, typeof(EgmNetEvent)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_SOCKET_PAIR_REQUEST, typeof(EgmNetSocketPairRequest)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_SOCKET_PAIR_RESULT, typeof(EgmNetSocketPairResult)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONNECTION_STATE, typeof(EgmNetConnectionState)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_SEND_ENTRY, typeof(EgmNetSendEntry)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_SEND_REQUEST, typeof(EgmNetSendRequest)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_SEND_RESULT_ENTRY, typeof(EgmNetSendResultEntry)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_SEND_RESULT, typeof(EgmNetSendResult)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_RECEIVED_MESSAGE, typeof(EgmNetReceivedMessage)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_RECEIVE_REQUEST, typeof(EgmNetReceiveRequest)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_RECEIVE_RESULT, typeof(EgmNetReceiveResult)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_LANE_STATS, typeof(EgmNetLaneStats)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONNECTION_STATS, typeof(EgmNetConnectionStats)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_MESSAGE_COUNTERS, typeof(EgmNetMessageCounters)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_LISTEN_REQUEST, typeof(EgmNetListenRequest)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_LISTEN_RESULT, typeof(EgmNetListenResult)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONNECT_REQUEST, typeof(EgmNetConnectRequest)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONNECT_RESULT, typeof(EgmNetConnectResult)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_ACCEPT_REQUEST, typeof(EgmNetAcceptRequest)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_ACCEPT_RESULT, typeof(EgmNetAcceptResult)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_CONNECTION_INFO, typeof(EgmNetConnectionInfo)),
            new Entry((uint)EgmNetDtoId.EGMT_DTO_LANE_CONFIG_REQUEST, typeof(EgmNetLaneConfigRequest)),
        };
    }
    // </generated:bridge-dto>

    // 加载/校验失败的稳定原因。调用方按它区分"部署或配置问题"（要人能看懂并去修）
    // 与"运行时问题"（可以按 availability 节奏重试），不必解析任何字符串。
    internal enum SteamSocketsNativeFailure
    {
        None = 0,
        PathEmpty,               // 没给出 bridge 路径或受信根目录
        ModuleMissing,           // 路径上不存在文件
        ModuleUntrusted,         // 文件不在受信根目录之下
        StampMissing,            // 缺少 build stamp（拒绝在无法校验时加载）
        StampInvalid,            // stamp 本身读不出来或字段不全
        StampMismatch,           // 磁盘上的 DLL 与 stamp 记录的 size/sha256 不符
        ArchitectureMismatch,    // PE machine 与本进程架构不同
        ModuleLoadFailed,        // LoadLibraryEx 失败（依赖缺失/被占用/签名策略等）
        ModuleIdentityMismatch,  // 实际加载的模块路径与请求路径不一致
        ExportMissing,           // 23 个导出里缺任何一个
        AbiMismatch,             // abiVersion / pointerSize / 关键 DTO 尺寸与托管声明不符
        BuildIdMismatch,         // 运行时报告的 build id 与 stamp 不符
        NativeFailure,           // 布局查询本身返回了非 0 状态
        DtoMismatch,             // 托管 DTO 与 native 布局逐字段对照失败
    }

    // 只做 Win32 调用与 PE 头解析，不含任何 Steam 语义。
    internal static class SteamSocketsPlatform
    {
        internal const int LoadLibrarySearchDllLoadDir = 0x00000100;
        internal const int LoadLibrarySearchSystem32 = 0x00000800;
        internal const uint GetModuleHandlePin = 0x00000001;
        internal const uint GetModuleHandleFromAddress = 0x00000004;

        private const ushort MachineI386 = 0x014c;
        internal const ushort MachineAmd64 = 0x8664;
        private const ushort MachineArm64 = 0xaa64;

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, int flags);

        [DllImport("kernel32.dll", EntryPoint = "GetModuleFileNameW", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint GetModuleFileName(IntPtr module, StringBuilder fileName, uint size);

        // 只按名字查已加载模块：用来证明 Dispose 之后 bridge 真的从进程里卸掉了。
        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr GetModuleHandleW(string fileName);

        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleExW", ExactSpelling = true, SetLastError = true)]
        internal static extern bool GetModuleHandleEx(uint flags, IntPtr address, out IntPtr module);

        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", SetLastError = true)]
        internal static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("kernel32.dll", EntryPoint = "FreeLibrary", SetLastError = true)]
        internal static extern bool FreeLibrary(IntPtr module);

        // 读磁盘上文件的 PE machine。**先看文件再看能不能加载**：架构不符时给出的是
        // "架构不符"，不是被 Windows 拒绝后的通用加载失败。
        internal static ushort ReadFileMachine(string path)
        {
            byte[] header = new byte[1024];
            int read;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                read = stream.Read(header, 0, header.Length);
            }
            if (read < 0x40) return 0;
            if (header[0] != (byte)'M' || header[1] != (byte)'Z') return 0;
            int lfanew = BitConverter.ToInt32(header, 0x3C);
            if (lfanew <= 0 || lfanew + 6 > read) return 0;
            if (header[lfanew] != (byte)'P' || header[lfanew + 1] != (byte)'E' ||
                header[lfanew + 2] != 0 || header[lfanew + 3] != 0) return 0;
            return BitConverter.ToUInt16(header, lfanew + 4);
        }

        // 本进程的 PE machine。优先读自己的主模块（这样 ARM64 主机也能被正确识别）；
        // 读不到时退化成按指针宽度判断，并在注释里保留这个不确定性。
        internal static ushort ReadProcessMachine()
        {
            try
            {
                Process process = Process.GetCurrentProcess();
                if (process != null)
                {
                    ProcessModule module = process.MainModule;
                    if (module != null && !string.IsNullOrEmpty(module.FileName))
                    {
                        ushort machine = ReadFileMachine(module.FileName);
                        if (machine != 0) return machine;
                    }
                }
            }
            catch (Exception)
            {
                // 受限环境下读不到主模块：继续走指针宽度兜底。
            }
            return IntPtr.Size == 8 ? MachineAmd64 : MachineI386;
        }

        internal static string DescribeMachine(ushort machine)
        {
            if (machine == MachineI386) return "x86";
            if (machine == MachineAmd64) return "x64";
            if (machine == MachineArm64) return "arm64";
            return "unknown(0x" + machine.ToString("x4") + ")";
        }

        internal static bool SameDirectory(string path, string directory)
        {
            string fullPath = Path.GetFullPath(path);
            string fullDirectory = Path.GetFullPath(directory);
            if (!fullDirectory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                fullDirectory += Path.DirectorySeparatorChar;
            }
            return fullPath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(Path.GetDirectoryName(fullPath) + Path.DirectorySeparatorChar,
                                 fullDirectory, StringComparison.OrdinalIgnoreCase);
        }
    }

    // 定长 char 数组字段的读取（native 侧一律以 NUL 结尾，未结尾时取满）。
    internal static class SteamSocketsNativeText
    {
        internal static string Read(byte[] fixedText)
        {
            if (fixedText == null || fixedText.Length == 0) return string.Empty;
            int length = 0;
            while (length < fixedText.Length && fixedText[length] != 0) length++;
            if (length == 0) return string.Empty;
            return Encoding.UTF8.GetString(fixedText, 0, length);
        }
    }

    // 游戏 Sockets 绑定将已验证的模块钉驻进程；Dispose 只归还本包装器的加载引用。
    internal sealed class SteamSocketsNative : IDisposable
    {
        internal const string ModuleFileName = "etgm_steamnet_bridge.dll";
        private const string StampSuffix = ".build.txt";
        private const int ModulePathCapacity = 512;

        private IntPtr module;
        private bool disposed;

        private SteamSocketsNative(IntPtr module, string modulePath, uint buildId, string sdkHeaderId, EgmNetExports exports)
        {
            this.module = module;
            this.ModulePath = modulePath;
            this.BuildId = buildId;
            this.SdkHeaderId = sdkHeaderId;
            this.Exports = exports;
        }

        internal string ModulePath { get; private set; }

        // bridge 编译期 build id，与 stamp 对照过：磁盘文件、stamp、运行时报告三者一致。
        internal uint BuildId { get; private set; }

        internal string SdkHeaderId { get; private set; }

        internal EgmNetExports Exports { get; private set; }

        internal bool IsLoaded { get { return module != IntPtr.Zero; } }

        // bridge 放在 Mod 自己的插件依赖目录里：`bridgePath` 必须在 `trustedRoot` 之下，
        // 加载时校验模块真实路径、PE 架构、build id、stamp 与全部 23 个导出。
        internal static bool TryLoad(string bridgePath, string trustedRoot,
            out SteamSocketsNative value, out SteamSocketsNativeFailure failure, out string error, uint gameBuild = 0)
        {
            value = null;
            failure = SteamSocketsNativeFailure.None;
            error = null;

            if (string.IsNullOrEmpty(bridgePath) || string.IsNullOrEmpty(trustedRoot))
            {
                failure = SteamSocketsNativeFailure.PathEmpty;
                error = "bridge path and trusted root are both required";
                return false;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(bridgePath);
            }
            catch (Exception exception)
            {
                failure = SteamSocketsNativeFailure.PathEmpty;
                error = "bridge path is not a valid path: " + exception.Message;
                return false;
            }

            if (!SteamSocketsPlatform.SameDirectory(fullPath, trustedRoot))
            {
                failure = SteamSocketsNativeFailure.ModuleUntrusted;
                error = "bridge is outside the trusted root: " + fullPath;
                return false;
            }

            if (!File.Exists(fullPath))
            {
                failure = SteamSocketsNativeFailure.ModuleMissing;
                error = "bridge module not found: " + fullPath;
                return false;
            }

            string stampPath = fullPath + StampSuffix;
            if (!File.Exists(stampPath))
            {
                failure = SteamSocketsNativeFailure.StampMissing;
                error = "build stamp not found (refusing to load an unverifiable bridge): " + stampPath;
                return false;
            }

            SteamSocketsBuildStamp stamp;
            if (!SteamSocketsBuildStamp.TryRead(stampPath, out stamp, out error))
            {
                failure = SteamSocketsNativeFailure.StampInvalid;
                return false;
            }

            if (gameBuild != 0 && stamp.buildId != gameBuild)
            {
                failure = SteamSocketsNativeFailure.BuildIdMismatch;
                error = string.Format("this plugin requires bridge build {0}, found {1}", gameBuild, stamp.buildId);
                return false;
            }

            long size;
            string digest;
            try
            {
                FileInfo info = new FileInfo(fullPath);
                size = info.Length;
                digest = ComputeSha256(fullPath);
            }
            catch (Exception exception)
            {
                failure = SteamSocketsNativeFailure.StampMismatch;
                error = "bridge file could not be read: " + exception.Message;
                return false;
            }

            if (stamp.moduleBytes != size || !string.Equals(stamp.moduleSha256, digest, StringComparison.OrdinalIgnoreCase))
            {
                failure = SteamSocketsNativeFailure.StampMismatch;
                error = string.Format("bridge does not match its stamp: file {0} bytes sha256 {1}, stamp {2} bytes sha256 {3}",
                    size, digest, stamp.moduleBytes, stamp.moduleSha256);
                return false;
            }

            ushort moduleMachine = SteamSocketsPlatform.ReadFileMachine(fullPath);
            ushort processMachine = SteamSocketsPlatform.ReadProcessMachine();
            if (moduleMachine == 0)
            {
                failure = SteamSocketsNativeFailure.ModuleLoadFailed;
                error = "bridge is not a readable PE image: " + fullPath;
                return false;
            }
            if (moduleMachine != processMachine || (gameBuild != 0 && moduleMachine != SteamSocketsPlatform.MachineAmd64))
            {
                failure = SteamSocketsNativeFailure.ArchitectureMismatch;
                error = string.Format("bridge is {0}, this process is {1}{2}",
                    SteamSocketsPlatform.DescribeMachine(moduleMachine),
                    SteamSocketsPlatform.DescribeMachine(processMachine), gameBuild != 0 ? "; game Sockets requires x64" : "");
                return false;
            }

            IntPtr handle = SteamSocketsPlatform.LoadLibraryEx(fullPath, IntPtr.Zero,
                SteamSocketsPlatform.LoadLibrarySearchDllLoadDir | SteamSocketsPlatform.LoadLibrarySearchSystem32);
            if (handle == IntPtr.Zero)
            {
                failure = SteamSocketsNativeFailure.ModuleLoadFailed;
                error = "LoadLibraryEx failed with win32 error " + Marshal.GetLastWin32Error();
                return false;
            }

            try
            {
                string loadedPath = ModulePathOf(handle);
                if (loadedPath == null || !string.Equals(loadedPath, fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    failure = SteamSocketsNativeFailure.ModuleIdentityMismatch;
                    error = "loaded module path differs from the requested path: " + (loadedPath == null ? "<unreadable>" : loadedPath);
                    return false;
                }

                EgmNetExports exports;
                if (!EgmNetExports.TryResolve(handle, out exports, out error))
                {
                    failure = SteamSocketsNativeFailure.ExportMissing;
                    return false;
                }

                // ABI 对照：先问 bridge 自己的版本与布局，再逐项比对托管声明。
                EgmNetAbiLayout layout = new EgmNetAbiLayout();
                layout.structSize = (uint)Marshal.SizeOf(typeof(EgmNetAbiLayout));
                int result = exports.EgmNet_GetAbiLayout(ref layout);
                if (result != (int)EgmNetResult.EGMT_OK)
                {
                    failure = SteamSocketsNativeFailure.NativeFailure;
                    error = "EgmNet_GetAbiLayout returned " + DescribeResult(result);
                    return false;
                }

                string mismatch = DescribeAbiMismatch(ref layout, stamp);
                if (mismatch != null)
                {
                    failure = SteamSocketsNativeFailure.AbiMismatch;
                    error = mismatch;
                    return false;
                }

                if (layout.buildId != stamp.buildId)
                {
                    failure = SteamSocketsNativeFailure.BuildIdMismatch;
                    error = string.Format("bridge reports build id {0} but the stamp says {1}", layout.buildId, stamp.buildId);
                    return false;
                }

                SteamSocketsNative bound = new SteamSocketsNative(handle, fullPath, layout.buildId, stamp.sdkHeaderId, exports);
                if (!bound.VerifyDtoLayouts(out error))
                {
                    failure = SteamSocketsNativeFailure.DtoMismatch;
                    return false;
                }

                IntPtr pinned;
                if (gameBuild != 0 && !SteamSocketsPlatform.GetModuleHandleEx(
                    SteamSocketsPlatform.GetModuleHandlePin | SteamSocketsPlatform.GetModuleHandleFromAddress,
                    handle, out pinned))
                {
                    failure = SteamSocketsNativeFailure.ModuleLoadFailed;
                    error = "GetModuleHandleExW(PIN) failed with win32 error " + Marshal.GetLastWin32Error();
                    return false;
                }

                value = bound;
                return true;
            }
            catch (Exception exception)
            {
                failure = SteamSocketsNativeFailure.NativeFailure;
                error = "unexpected failure while binding the bridge: " + exception.GetType().Name + ": " + exception.Message;
                return false;
            }
            finally
            {
                // 失败路径必须自己收尾：这里没有别的地方会再碰这个句柄。
                if (failure != SteamSocketsNativeFailure.None || value == null)
                {
                    SteamSocketsPlatform.FreeLibrary(handle);
                }
            }
        }

        // 把 bridge 报的布局与托管声明对照。返回 null 表示一致，否则返回第一条差异。
        private static string DescribeAbiMismatch(ref EgmNetAbiLayout layout, SteamSocketsBuildStamp stamp)
        {
            if (layout.abiVersion != EgmtConstants.EGMT_ABI_VERSION)
            {
                return string.Format("bridge ABI version is {0}, this build expects {1}",
                    layout.abiVersion, EgmtConstants.EGMT_ABI_VERSION);
            }
            if (layout.pointerSize != IntPtr.Size)
            {
                return string.Format("bridge pointer size is {0}, this process uses {1}", layout.pointerSize, IntPtr.Size);
            }
            int probeInputSize = Marshal.SizeOf(typeof(EgmNetProbeInput));
            if (layout.probeInputSize != probeInputSize)
            {
                return string.Format("bridge reports EgmNetProbeInput size {0}, managed declaration is {1}",
                    layout.probeInputSize, probeInputSize);
            }
            int probeResultSize = Marshal.SizeOf(typeof(EgmNetProbeResult));
            if (layout.probeResultSize != probeResultSize)
            {
                return string.Format("bridge reports EgmNetProbeResult size {0}, managed declaration is {1}",
                    layout.probeResultSize, probeResultSize);
            }
            if (stamp.abiVersion != EgmtConstants.EGMT_ABI_VERSION)
            {
                return string.Format("stamp ABI version is {0}, this build expects {1}", stamp.abiVersion, EgmtConstants.EGMT_ABI_VERSION);
            }
            return null;
        }

        // 逐字段对照：dtoSize + fieldCount + 每个字段的名字/尺寸/偏移，全部用
        // Marshal.SizeOf/OffsetOf 从托管声明里量出来（计划 4.4 的对照测试）。
        internal bool VerifyDtoLayouts(out string detail)
        {
            detail = null;
            for (int index = 0; index < EgmNetDtoCatalog.Entries.Length; index++)
            {
                EgmNetDtoCatalog.Entry entry = EgmNetDtoCatalog.Entries[index];
                if (!VerifyDtoLayout(entry.id, entry.type, out detail))
                {
                    return false;
                }
            }
            return true;
        }

        internal bool VerifyDtoLayout(uint dtoId, Type type, out string detail)
        {
            detail = null;
            EgmNetDtoLayout layout = new EgmNetDtoLayout();
            layout.structSize = (uint)Marshal.SizeOf(typeof(EgmNetDtoLayout));
            layout.dtoId = dtoId;
            int result = Exports.EgmNet_GetDtoLayout(ref layout);
            if (result != (int)EgmNetResult.EGMT_OK)
            {
                detail = string.Format("dto {0} ({1}): EgmNet_GetDtoLayout returned {2}",
                    dtoId, type.Name, DescribeResult(result));
                return false;
            }

            int managedSize = Marshal.SizeOf(type);
            if (layout.dtoSize != managedSize)
            {
                detail = string.Format("dto {0} ({1}): bridge size {2}, managed size {3}",
                    dtoId, type.Name, layout.dtoSize, managedSize);
                return false;
            }

            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            if (layout.fieldCount != fields.Length)
            {
                detail = string.Format("dto {0} ({1}): bridge has {2} fields, managed declaration has {3}",
                    dtoId, type.Name, layout.fieldCount, fields.Length);
                return false;
            }

            for (int i = 0; i < fields.Length; i++)
            {
                EgmNetAbiField native = layout.fields[i];
                string nativeName = SteamSocketsNativeText.Read(native.name);
                if (!string.Equals(nativeName, fields[i].Name, StringComparison.Ordinal))
                {
                    detail = string.Format("dto {0} ({1}): field {2} is named '{3}' in the bridge and '{4}' in managed code",
                        dtoId, type.Name, i, nativeName, fields[i].Name);
                    return false;
                }
                int managedFieldSize = ManagedFieldSize(fields[i]);
                if (native.size != managedFieldSize)
                {
                    detail = string.Format("dto {0} ({1}): field {2} '.{3}' is {4} bytes in the bridge and {5} in managed code",
                        dtoId, type.Name, i, nativeName, native.size, managedFieldSize);
                    return false;
                }
                int managedOffset = (int)Marshal.OffsetOf(type, fields[i].Name);
                if (native.offset != managedOffset)
                {
                    detail = string.Format("dto {0} ({1}): field {2} '.{3}' sits at offset {4} in the bridge and {5} in managed code",
                        dtoId, type.Name, i, nativeName, native.offset, managedOffset);
                    return false;
                }
            }
            return true;
        }

        private static int ManagedFieldSize(FieldInfo field)
        {
            Type type = field.FieldType;
            if (!type.IsArray) return Marshal.SizeOf(type);
            int count = 1;
            object[] attributes = field.GetCustomAttributes(typeof(MarshalAsAttribute), false);
            if (attributes.Length > 0)
            {
                count = ((MarshalAsAttribute)attributes[0]).SizeConst;
            }
            return count * Marshal.SizeOf(type.GetElementType());
        }

        // 能力探测：只读查询游戏已经初始化的 runtime，不初始化/不关闭 Steam（计划 4.2）。
        internal int ProbeCapabilities(ulong gameSteamId, out EgmNetProbeResult result)
        {
            EgmNetProbeInput input = new EgmNetProbeInput();
            input.structSize = (uint)Marshal.SizeOf(typeof(EgmNetProbeInput));
            input.abiVersion = EgmtConstants.EGMT_ABI_VERSION;
            input.gameSteamId = gameSteamId;

            result = new EgmNetProbeResult();
            result.structSize = (uint)Marshal.SizeOf(typeof(EgmNetProbeResult));
            return Exports.EgmNet_ProbeCapabilities(ref input, ref result);
        }

        // 连接上下文（计划 6.1 第 2 步）：Mod 打开一次，进程内只允许一个；失败时按现有
        // availability 重试节奏再试。打开只读运行时已初始化的接口并登记回调 sink，
        // 不初始化也不关闭 Steam。
        internal int OpenContext(ulong expectedSteamId, out EgmNetContextInfo info)
        {
            EgmNetContextConfig config = new EgmNetContextConfig();
            config.structSize = (uint)Marshal.SizeOf(typeof(EgmNetContextConfig));
            config.abiVersion = EgmtConstants.EGMT_ABI_VERSION;
            config.expectedSteamId = expectedSteamId;

            info = new EgmNetContextInfo();
            info.structSize = (uint)Marshal.SizeOf(typeof(EgmNetContextInfo));
            return Exports.EgmNet_OpenContext(ref config, ref info);
        }

        internal int CloseContext(ulong contextToken)
        {
            return Exports.EgmNet_CloseContext(contextToken);
        }

        // 旧桥可继续服务原有后端；缺此可选导出只表示不能单独预热中继。
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int WarmRelayAccessDelegate();
        internal T OptionalExport<T>(string name) where T : class
        {
            IntPtr address = SteamSocketsPlatform.GetProcAddress(module, name);
            return address == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        internal int WarmRelayAccess()
        {
            WarmRelayAccessDelegate warm = OptionalExport<WarmRelayAccessDelegate>("EgmNet_WarmRelayAccess");
            return warm == null ? (int)EgmNetResult.EGMT_ERR_STEAM_EXPORT_MISSING : warm();
        }

        // relay / authentication 预热（计划 6.1 第 3 步）。两个 availability 只是上报，
        // 不是成功判据；副作用在进程内只发起一次，重复调用只重新读数。
        internal int InitRelay(ulong contextToken, out int relayAvailability,
            out int authenticationAvailability)
        {
            int relay = 0;
            int authentication = 0;
            int result = Exports.EgmNet_InitRelay(contextToken, ref relay, ref authentication);
            relayAvailability = relay;
            authenticationAvailability = authentication;
            return result;
        }

        internal static string DescribeResult(int result)
        {
            string name = Enum.IsDefined(typeof(EgmNetResult), result)
                ? ((EgmNetResult)result).ToString()
                : "EGMT_ERR_UNKNOWN";
            return name + "(" + result + ")";
        }

        private static string ModulePathOf(IntPtr handle)
        {
            StringBuilder buffer = new StringBuilder(ModulePathCapacity);
            uint length = SteamSocketsPlatform.GetModuleFileName(handle, buffer, (uint)buffer.Capacity);
            return length == 0 ? null : buffer.ToString();
        }

        private static string ComputeSha256(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    text.Append(hash[i].ToString("x2"));
                }
                return text.ToString();
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            IntPtr handle = module;
            module = IntPtr.Zero;
            if (handle != IntPtr.Zero)
            {
                SteamSocketsPlatform.FreeLibrary(handle);
            }
        }
    }

    // build stamp：由 build_bridge.ps1 与 DLL 一起写出（key=value 逐行文本，避免给
    // 产品程序集引入 JSON 依赖）。缺 stamp 时**拒绝加载**——宁可明确报错，也不在
    // 无法校验的情况下把原生代码加载进游戏进程。
    internal struct SteamSocketsBuildStamp
    {
        internal uint buildId;
        internal uint abiVersion;
        internal long moduleBytes;
        internal string moduleSha256;
        internal string sdkHeaderId;

        internal static bool TryRead(string path, out SteamSocketsBuildStamp stamp, out string error)
        {
            stamp = new SteamSocketsBuildStamp();
            error = null;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception exception)
            {
                error = "build stamp could not be read: " + exception.Message;
                return false;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                int separator = line.IndexOf('=');
                if (separator <= 0) continue;
                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (string.Equals(key, "buildId", StringComparison.Ordinal))
                {
                    if (!uint.TryParse(value, out stamp.buildId)) { error = "stamp buildId is not a number: " + value; return false; }
                }
                else if (string.Equals(key, "abiVersion", StringComparison.Ordinal))
                {
                    if (!uint.TryParse(value, out stamp.abiVersion)) { error = "stamp abiVersion is not a number: " + value; return false; }
                }
                else if (string.Equals(key, "moduleBytes", StringComparison.Ordinal))
                {
                    if (!long.TryParse(value, out stamp.moduleBytes)) { error = "stamp moduleBytes is not a number: " + value; return false; }
                }
                else if (string.Equals(key, "moduleSha256", StringComparison.Ordinal)) stamp.moduleSha256 = value;
                else if (string.Equals(key, "sdkHeaderId", StringComparison.Ordinal)) stamp.sdkHeaderId = value;
            }

            if (stamp.buildId == 0 || stamp.abiVersion == 0 || stamp.moduleBytes <= 0 || string.IsNullOrEmpty(stamp.moduleSha256))
            {
                error = "build stamp is incomplete: " + path;
                return false;
            }
            return true;
        }
    }
}
