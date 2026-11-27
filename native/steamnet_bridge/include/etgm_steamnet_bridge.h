/*
 * etgm_steamnet_bridge.h -- C ABI of the EtG multiplayer SteamNetworkingSockets bridge.
 *
 * This header is the ONLY contract between the managed mod (C# 5 / .NET 3.5) and the
 * native SteamNetworkingSockets integration.  Nothing else about the native side is
 * observable from managed code.
 *
 * Rules this ABI must keep (migration plan 4.4 / 4.5):
 *   - Every DTO starts with `structSize` (uint32) and every export validates it.
 *   - All scalar types are fixed width (uint8/uint16/uint32/uint64 + signed variants).
 *     Booleans travel as int32 with explicit 0/1 values; C++ `bool` never appears.
 *   - Explicit `#pragma pack(push, 8)` plus natural alignment, so offsets match
 *     C# `[StructLayout(LayoutKind.Sequential, Pack = 8)]` exactly.
 *   - Calling convention is __cdecl, spelled out per export so a future default
 *     change cannot silently alter it.
 *   - No C++ exception may cross this boundary.  Every export is a try/catch(..)
 *     shell that converts failures into an `int32_t` native result.
 *   - The bridge never initialises or shuts down the Steam runtime.  It borrows the
 *     runtime the game already owns and only asks for interfaces.
 *
 * Managed offsets are verified against native `offsetof()` through
 * `EgmNet_GetAbiLayout`, so a drift breaks a test instead of corrupting memory.
 */
#ifndef ETGM_STEAMNET_BRIDGE_H
#define ETGM_STEAMNET_BRIDGE_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define EGMT_CALL __cdecl

/* Define EGMT_BUILDING_BRIDGE when compiling the bridge itself, EGMT_USING_BRIDGE
 * when consuming it from another module.  A third-party host that just wants the
 * plain declarations can define neither. */
#if defined(EGMT_BUILDING_BRIDGE)
    #define EGMT_API __declspec(dllexport)
#elif defined(EGMT_USING_BRIDGE)
    #define EGMT_API __declspec(dllimport)
#else
    #define EGMT_API
#endif

/* Optional functions are bound by their feature, not by the generated mandatory ABI loader. */
#define EGMT_OPTIONAL_API EGMT_API

/* ABI version reported at runtime.  Bump on any layout or semantic change.
 *
 * 1 -> 2: added the context/event DTOs (EgmNetEvent, EgmNetContextInfo, ...) and the
 *         exports that use them.  Existing DTO layouts were not touched.
 * 2 -> 3: added the message send/receive/lane/statistics DTOs and the P2P
 *         listen/connect/accept/info DTOs plus their exports.  EgmNetMessageCounters
 *         gained listener fields; existing DTO layouts were not otherwise touched.
 * 3 -> 4: added the connection-token surface (EgmNet_AllocateConnectionToken,
 *         EgmNet_ClaimIncomingConnection, EgmNet_CloseConnectionChecked,
 *         EgmNet_GetLocalTimestamp) and the EGMT_ERR_CONNECTION_MISMATCH /
 *         EGMT_ERR_TOKEN_EXHAUSTED results.  No existing DTO layout changed.
 * 4 -> 5: P2P rate/ICE policy in listen/connect/accept requests and owned-connection flush. */
#define EGMT_ABI_VERSION 5u

/* Bound on the fixed diagnostic text fields, mirrored in managed code. */
#define EGMT_MAX_PATH 260
#define EGMT_MAX_TEXT 512
#define EGMT_MAX_VERSION_TEXT 24
#define EGMT_MAX_INTERFACE_TEXT 32
#define EGMT_MAX_MODULE_NAME 32
#define EGMT_MAX_SDK_ID 64
#define EGMT_MAX_ARCH_TEXT 16
#define EGMT_MAX_BUILD_STAMP 24
#define EGMT_MAX_ABI_FIELDS 64
#define EGMT_MAX_ABI_FIELD_NAME 48
#define EGMT_MAX_EVENT_TEXT 128

/* Lanes the bridge API can configure on one connection.  The mod uses four; the bound is
 * higher so an experiment does not need an ABI change. */
#define EGMT_MAX_LANES 8

/* Connection events the bridge will hold before it starts counting drops.  Reported at
 * runtime through EgmNetContextInfo::queueCapacity / EgmNetContextStatus::queueCapacity
 * so managed code never has to assume this number. */
#define EGMT_EVENT_QUEUE_CAPACITY 256

/* Largest batch the bridge will submit to / take out of the runtime in one call.  The
 * mod's pump uses 16 (plan 8.2); the bound is higher so an experiment does not need an
 * ABI change. */
#define EGMT_MAX_SEND_ENTRIES 64
#define EGMT_MAX_RECEIVE_SLOTS 64

/* Native result codes.  Managed code maps these to stable mod-level outcomes;
 * raw OS/HResult values never reach the mod. */
typedef enum EgmNetResult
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
    EGMT_ERR_CONTEXT_ALREADY_OPEN = -11,  /* EgmNet_OpenContext while one is open */
    EGMT_ERR_CONTEXT_NOT_OPEN = -12,      /* stale/zero context token */
    EGMT_ERR_IDENTITY_MISMATCH = -13,     /* runtime account != caller's expected account */
    EGMT_ERR_CONNECTION_MISMATCH = -14,   /* handle is not the object the caller believed */
    EGMT_ERR_TOKEN_EXHAUSTED = -15        /* connection-token allocator reached its bound */
} EgmNetResult;

/* Which step of the probe failed.  Reported even when the overall result is OK
 * (then it is EGMT_STAGE_NONE). */
typedef enum EgmNetFailureStage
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
    EGMT_STAGE_ACCEPT = 13
} EgmNetFailureStage;

typedef enum EgmNetArch
{
    EGMT_ARCH_UNKNOWN = 0,
    EGMT_ARCH_X86 = 1,
    EGMT_ARCH_X64 = 2,
    EGMT_ARCH_ARM64 = 3
} EgmNetArch;

/* How connection callbacks are expected to be delivered.  First version keeps a
 * single delivery path; the value is reported so the mod can refuse to guess. */
typedef enum EgmNetCallbackMode
{
    EGMT_CALLBACK_MODE_UNKNOWN = 0,
    EGMT_CALLBACK_MODE_NOT_REGISTERED = 1,
    EGMT_CALLBACK_MODE_MANUAL_PUMP = 2,
    EGMT_CALLBACK_MODE_GAME_STEAMAPI_PUMP = 3
} EgmNetCallbackMode;

typedef enum EgmNetLaneSupport
{
    EGMT_LANES_UNKNOWN = 0,
    EGMT_LANES_SUPPORTED = 1,
    EGMT_LANES_UNSUPPORTED = 2
} EgmNetLaneSupport;

/*
 * Inputs for the capability probe.
 *
 * `gameSteamId` is the SteamID the caller already trusts for the local player, obtained
 * through the mod's existing Steamworks.NET binding.  It is an input rather than
 * something the bridge fetches natively on purpose: reading ISteamUser from here would
 * require this file to carry a guessed "SteamUser0NN" version string, and the plan
 * forbids inventing interface versions.  Pass 0 when unknown; the probe then reports
 * `localIdentityMatchesGame = -1`.
 */
typedef struct EgmNetProbeInput
{
    uint32_t structSize;     /* sizeof(EgmNetProbeInput) */
    uint32_t abiVersion;     /* EGMT_ABI_VERSION expected by the caller */
    uint64_t gameSteamId;    /* 0 when the caller has no trusted value */
} EgmNetProbeInput;

/*
 * Capability report.  Field order is chosen so no implicit padding appears; the
 * managed test still checks every offset via EgmNet_GetAbiLayout.
 */
#pragma pack(push, 8)
typedef struct EgmNetProbeResult
{
    uint32_t structSize;                 /* sizeof(EgmNetProbeResult) */
    int32_t  nativeResult;               /* EgmNetResult */

    uint32_t abiVersion;                 /* EGMT_ABI_VERSION of the loaded bridge */
    uint32_t buildId;                    /* monotonic bridge build id */

    int32_t  bridgeArch;                 /* EgmNetArch */
    int32_t  processArch;                /* EgmNetArch */
    int32_t  steamRuntimeOwnedByGame;    /* always 1: the bridge never owns it */
    int32_t  steamRuntimeModuleLoaded;
    int32_t  steamRuntimeModuleInGameDir;
    int32_t  steamRuntimeInitialized;
    int32_t  callbackDeliveryMode;       /* EgmNetCallbackMode */
    int32_t  lanesSupported;             /* EgmNetLaneSupport */
    int32_t  failureStage;               /* EgmNetFailureStage */
    int32_t  socketsInterfaceAcquired;   /* 1 = interface pointer obtained */
    int32_t  utilsInterfaceAcquired;
    int32_t  localIdentityAvailable;
    int32_t  localIdentityIsSteamId;
    int32_t  localIdentityMatchesGame;
    int32_t  relayStatusQueried;
    int32_t  relayAvailability;          /* ESteamNetworkingAvailability value */
    int32_t  authenticationAvailability;
    int32_t  reserved0;

    uint64_t socketsLocalSteamId;
    uint64_t gameLocalSteamId;
    uint64_t gameSteamUserId;
    uint64_t gameSteamPipeId;
    uint64_t runtimeModuleSize;
    uint64_t runtimeModuleTimestamp;     /* FILETIME as uint64, 0 when unknown */

    char     socketsInterfaceRequested[EGMT_MAX_INTERFACE_TEXT];
    char     socketsInterfaceAcquired_Text[EGMT_MAX_INTERFACE_TEXT];
    char     utilsInterfaceRequested[EGMT_MAX_INTERFACE_TEXT];
    char     utilsInterfaceAcquired_Text[EGMT_MAX_INTERFACE_TEXT];
    char     sdkHeaderId[EGMT_MAX_SDK_ID];
    char     bridgeBuildStamp[EGMT_MAX_BUILD_STAMP];
    char     bridgeArchText[EGMT_MAX_ARCH_TEXT];
    char     processArchText[EGMT_MAX_ARCH_TEXT];
    char     runtimeModuleName[EGMT_MAX_MODULE_NAME];
    char     runtimeModuleVersion[EGMT_MAX_VERSION_TEXT];
    char     runtimeModulePath[EGMT_MAX_PATH];
    char     gameExecutablePath[EGMT_MAX_PATH];
    char     detail[EGMT_MAX_TEXT];
} EgmNetProbeResult;

/* One measured field of one DTO, so managed code can compare Marshal.OffsetOf /
 * Marshal.SizeOf against the native compiler instead of trusting a comment. */
typedef struct EgmNetAbiField
{
    char     name[EGMT_MAX_ABI_FIELD_NAME];
    int32_t  size;
    int32_t  offset;
} EgmNetAbiField;

typedef struct EgmNetAbiLayout
{
    uint32_t      structSize;
    uint32_t      abiVersion;
    uint32_t      buildId;
    uint32_t      fieldCount;
    uint32_t      reserved0;
    uint32_t      reserved1;
    int32_t       probeResultSize;
    int32_t       probeInputSize;
    int32_t       pointerSize;
    int32_t       reserved2;
    EgmNetAbiField fields[EGMT_MAX_ABI_FIELDS];
} EgmNetAbiLayout;

/*
 * ---- ABI version 2 additions: dispatch layout query, context and events ----
 *
 * The connection events the bridge observes are delivered by the Steam callback
 * mechanism (`SteamAPI_RegisterCallback`), i.e. they are pumped by whatever code in
 * the host process calls `SteamAPI_RunCallbacks` -- in the game that is
 * SteamManager.Update, and in the standalone probe it is the probe itself.  The
 * callback body copies a bounded set of fields into a fixed-capacity ring buffer and
 * returns; nothing else runs on the callback thread.
 */

/* Identifiers for EgmNet_GetDtoLayout.  One descriptor per DTO means managed code can
 * verify its mirror field by field without a copy of this header. */
typedef enum EgmNetDtoId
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
    EGMT_DTO_LANE_CONFIG_REQUEST = 29
} EgmNetDtoId;

/* Describes one DTO (`dtoId`) the way the running bridge build laid it out. */
typedef struct EgmNetDtoLayout
{
    uint32_t      structSize;    /* in: sizeof(EgmNetDtoLayout) */
    uint32_t      dtoId;         /* in: EgmNetDtoId; echoed back on success */
    uint32_t      abiVersion;    /* out */
    uint32_t      buildId;       /* out */
    int32_t       dtoSize;       /* out: sizeof() of the described DTO */
    int32_t       fieldCount;    /* out: valid entries in fields[] */
    int32_t       maxFields;     /* out: capacity of fields[] (EGMT_MAX_ABI_FIELDS) */
    int32_t       reserved0;
    EgmNetAbiField fields[EGMT_MAX_ABI_FIELDS];
} EgmNetDtoLayout;

/* Configuration for EgmNet_OpenContext.  A NULL config is equivalent to a zeroed one
 * (`expectedSteamId` 0 = no cross-check). */
typedef struct EgmNetContextConfig
{
    uint32_t structSize;        /* sizeof(EgmNetContextConfig) */
    uint32_t abiVersion;        /* EGMT_ABI_VERSION expected by the caller */
    uint32_t flags;             /* reserved capability switches; must be 0 today */
    uint32_t reserved0;
    uint64_t expectedSteamId;   /* optional local-account cross-check; 0 = skip */
} EgmNetContextConfig;

/* Successful result of EgmNet_OpenContext.  Exactly one context can be open per
 * process: the mod owns one transport, and a single owner keeps the "who pumps
 * callbacks" question answerable. */
typedef struct EgmNetContextInfo
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;                /* non-zero; never reused within the process */
    uint64_t localSteamId;
    int32_t  callbackDeliveryMode;        /* EgmNetCallbackMode */
    int32_t  callbackRegistrationIssued;  /* 1 once the status sink was handed to Steam */
    int32_t  queueCapacity;               /* events accepted before overflow is counted */
    int32_t  failureStage;                /* EgmNetFailureStage of the last failed open */
    char     socketsInterfaceAcquired[EGMT_MAX_INTERFACE_TEXT];
    char     utilsInterfaceAcquired[EGMT_MAX_INTERFACE_TEXT];
    char     detail[EGMT_MAX_TEXT];
} EgmNetContextInfo;

typedef enum EgmNetEventType
{
    EGMT_EVENT_NONE = 0,
    EGMT_EVENT_CONNECTION_STATUS_CHANGED = 1
} EgmNetEventType;

/*
 * One queued connection-status event.  Only fields the mod can act on are copied; the
 * SDK's own structures never leave native code.
 *
 * `connectionHandle` is the SDK handle the event was raised for.  Bridge-level
 * connection tokens (migration plan 4.4) are introduced together with the connection
 * API that owns them, so nothing here pretends to have one yet.
 */
typedef struct EgmNetEvent
{
    uint32_t structSize;
    int32_t  eventType;            /* EgmNetEventType */
    uint64_t contextToken;
    uint64_t sequence;             /* monotonically increasing within one context */
    uint32_t connectionHandle;     /* HSteamNetConnection */
    int32_t  oldState;             /* ESteamNetworkingConnectionState */
    int32_t  newState;             /* ESteamNetworkingConnectionState */
    int32_t  endReason;            /* ESteamNetConnectionEnd when the state is a close */
    int32_t  remoteIdentityType;   /* ESteamNetworkingIdentityType */
    int32_t  reserved0;
    uint32_t listenSocket;         /* HSteamListenSocket the connection belongs to, 0 if none */
    uint64_t remoteSteamId;        /* 0 when the peer identity is not a SteamID */
    int64_t  userData;             /* connection user data as configured by the creator */
    int64_t  queuedAtMs;           /* GetTickCount64() at the moment the event was copied */
    int32_t  endDebugTruncated;    /* 1 when the SDK's debug text did not fit */
    int32_t  reserved1;
    char     endDebug[EGMT_MAX_EVENT_TEXT];
} EgmNetEvent;

/* Live state of the bridge context.  Readable with or without an open context, so the
 * mod (and the probe) can prove that closing one leaves nothing registered, queued or
 * delivered afterwards. */
typedef struct EgmNetContextStatus
{
    uint32_t structSize;
    int32_t  contextOpen;
    uint64_t contextToken;              /* 0 when no context is open */
    int32_t  callbackDeliveryMode;
    int32_t  registeredSinks;           /* sinks currently registered with the runtime */
    int32_t  queueDepth;
    int32_t  queueCapacity;
    int32_t  queueHighWater;
    int32_t  droppedEvents;             /* events discarded because the queue was full */
    int32_t  reserved0;
    uint64_t eventsEnqueued;
    uint64_t eventsDrained;
    uint64_t lastCallbackTickMs;        /* GetTickCount64() of the newest callback */
    uint64_t contextOpenedTickMs;
    uint64_t successfulOpens;
    uint64_t failedOpens;
    uint64_t closedContexts;
    uint64_t staleCallbackInvocations;  /* deliveries with no matching open context */
    uint64_t eventsAbandoned;           /* still queued when the context was closed */
    char     detail[EGMT_MAX_TEXT];
} EgmNetContextStatus;

/*
 * ---- socket pair (P0.3 / P0.4 evidence path) ----
 *
 * `EgmNet_CreateSocketPair` creates a pair of connected endpoints inside the running
 * runtime.  The migration plan (13.1) uses it to prove, without a second account or a
 * second machine, that message ownership, copy semantics, lane configuration, statistics
 * and teardown behave the way the mod will rely on.
 *
 * Both endpoints are Connected the moment the call returns and the SDK delivers no
 * callback for that transition; the caller therefore learns the pair from this result
 * rather than from the event queue, and must not wait for a Connected event that will
 * never arrive.
 *
 * With `useNetworkLoopback = 0` the pair is an in-memory loopback: fast, no crypto, and
 * NOT a network measurement.  With 1 it goes through 127.0.0.1 with real encryption and
 * honoured fake-lag/fake-loss settings.  The flag travels in the request and is echoed in
 * the result so no log can leave that distinction implicit.
 */
typedef struct EgmNetSocketPairRequest
{
    uint32_t structSize;          /* sizeof(EgmNetSocketPairRequest) */
    uint32_t abiVersion;          /* EGMT_ABI_VERSION expected by the caller */
    uint64_t contextToken;        /* from EgmNet_OpenContext */
    int32_t  useNetworkLoopback;  /* 0 = in-memory, 1 = 127.0.0.1 with crypto */
    int32_t  laneCount;           /* 0 = leave the default single lane, else 1..EGMT_MAX_LANES */
    int32_t  reserved0;
    int32_t  reserved1;
    int64_t  userData1;           /* connection user data for endpoint 1 (0 = leave unset) */
    int64_t  userData2;           /* connection user data for endpoint 2 (0 = leave unset) */
    int32_t  lanePriorities[EGMT_MAX_LANES];  /* lower value = higher priority */
    uint16_t laneWeights[EGMT_MAX_LANES];     /* bandwidth share; 0 entries = equal split */
    int32_t  reserved2;
    int32_t  reserved3;
} EgmNetSocketPairRequest;

typedef struct EgmNetSocketPairResult
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    uint32_t connection1;         /* HSteamNetConnection, non-zero on success */
    uint32_t connection2;
    int32_t  useNetworkLoopback;  /* echo of the request, so logs stay unambiguous */
    int32_t  lanesConfigured;     /* 1 when ConfigureConnectionLanes() succeeded */
    int32_t  lanesRequested;      /* number of lanes the bridge asked for (0 when none) */
    int32_t  userDataApplied;     /* 1 when both user-data writes were accepted */
    int32_t  failureStage;        /* EgmNetFailureStage when the call failed */
    int32_t  lanesResult;         /* EResult from ConfigureConnectionLanes, 0 when not asked */
    char     detail[EGMT_MAX_TEXT];
} EgmNetSocketPairResult;

/* One endpoint's current view of a connection.  `state` is an
 * ESteamNetworkingConnectionState value and is reported as None when the runtime no
 * longer knows the handle (`exists` = 0). */
typedef struct EgmNetConnectionState
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    uint32_t connection;          /* HSteamNetConnection */
    int32_t  exists;              /* 1 when the runtime still knows the connection */
    int32_t  state;               /* ESteamNetworkingConnectionState */
    int32_t  endReason;           /* ESteamNetConnectionEnd, when closed */
    int32_t  realtimeStatusOk;    /* 1 when GetConnectionRealTimeStatus() answered for it */
    int32_t  reserved0;
    uint64_t userData;            /* connection user data as the runtime reports it */
    char     detail[EGMT_MAX_TEXT];
} EgmNetConnectionState;

/*
 * ---- messages: sending, receiving, lanes and statistics (P0.3 second half) ----
 *
 * The migration plan (8.1, 13.1, N04-N06) requires proof of three things that a fake
 * backend cannot show: what the runtime does with message *ownership*, what the
 * per-message send results actually say, and what per-lane statistics look like.
 *
 * `allocateMode` selects how the payload reaches the runtime:
 *
 *   0 - `ISteamNetworkingUtils::AllocateMessage(size)`: the runtime allocates the
 *       buffer and owns it.  This is the efficient path the mod will use.
 *   1 - `AllocateMessage(0)` plus a bridge-owned buffer and a bridge-owned
 *       `m_pfnFreeData`: the runtime calls back into the bridge when the message is
 *       finally released.  That callback is what makes "released exactly once"
 *       observable (see EgmNetMessageCounters::freeCallbacksObserved /
 *       doubleFreeDetected) instead of merely assumed.
 *
 * `m_nUserData` carries the caller's `tag`, which the free callback reports, so a
 * duplicate release of one message is detectable rather than silent.
 */
typedef struct EgmNetSendEntry
{
    uint32_t       connection;   /* HSteamNetConnection to send on */
    int32_t        lane;         /* m_idxLane; 0 unless the connection has lanes */
    int32_t        flags;        /* k_nSteamNetworkingSend_xxx bitmask */
    int32_t        reserved0;
    const uint8_t* data;         /* payload; copied before this call returns */
    int32_t        size;         /* payload bytes */
    int32_t        reserved1;
    int64_t        tag;          /* written to m_nUserData; echoed in the result and by
                                  * the free callback, so a second release of the same
                                  * message is detectable rather than silent */
} EgmNetSendEntry;

typedef struct EgmNetSendRequest
{
    uint32_t               structSize;
    uint32_t               abiVersion;
    uint64_t               contextToken;
    const EgmNetSendEntry* entries;
    int32_t                entryCount;
    int32_t                deleteFailedMessages;  /* bDeleteFailedMessages */
    int32_t                allocateMode;          /* 0 = runtime buffer, 1 = bridge buffer */
    int32_t                reserved0;
} EgmNetSendRequest;

typedef struct EgmNetSendResultEntry
{
    uint32_t structSize;            /* in: sizeof(EgmNetSendResultEntry) */
    int32_t  reserved0;
    int64_t  tag;                    /* echo of EgmNetSendEntry::tag */
    int64_t  messageNumberOrResult;  /* >0 message number, <0 -EResult, 0 not attempted */
    int32_t  allocated;              /* 1 when a message object was obtained */
    int32_t  attempted;              /* 1 when this entry was sent to the runtime */
    int32_t  queued;                 /* 1 when the runtime accepted it */
    int32_t  keptBack;               /* 1 when the runtime left the message to the caller */
    int32_t  releasedByBridge;       /* 1 when the bridge released it after the call */
    int32_t  reserved1;
} EgmNetSendResultEntry;

typedef struct EgmNetSendResult
{
    uint32_t                structSize;
    int32_t                 nativeResult;
    uint64_t                contextToken;
    int32_t                 entriesOffered;
    int32_t                 entriesAllocated;
    int32_t                 entriesQueued;
    int32_t                 entriesFailed;      /* negative per-message result */
    int32_t                 entriesNotAttempted;/* 0 result: skipped after a same-connection failure */
    int32_t                 ownedByRuntime;     /* messages the runtime took over */
    int32_t                 keptBack;           /* messages still pointing back at the caller */
    int32_t                 releasedByBridge;   /* how many of those the bridge released itself */
    EgmNetSendResultEntry*  entries;            /* caller array: entriesCapacity slots */
    int32_t                 entriesCapacity;    /* in: slots available at `entries` */
    int32_t                 reserved0;
    char                    detail[EGMT_MAX_TEXT];
} EgmNetSendResult;

/* One received message, described and copied into the caller's buffer.  The runtime's
 * message object is released before this structure is filled in: the caller never sees
 * a pointer it could release twice (plan 8.1). */
typedef struct EgmNetReceivedMessage
{
    uint32_t structSize;          /* in: sizeof(EgmNetReceivedMessage) */
    uint32_t connection;          /* m_conn: which connection it arrived on */
    int32_t  lane;                /* m_idxLane */
    int32_t  flags;               /* only the Reliable bit is valid for received messages */
    int64_t  messageNumber;       /* m_nMessageNumber, per lane, starting at 1 */
    int64_t  connectionUserData;  /* m_nConnUserData as of receipt */
    int64_t  timeReceivedUsec;    /* m_usecTimeReceived */
    int64_t  size;                /* payload bytes the runtime offered */
    int32_t  capacity;            /* in: bytes available at `data` */
    int32_t  copied;              /* out: bytes copied (0 when truncated) */
    int32_t  truncated;           /* out: 1 when capacity was smaller than size */
    int32_t  reserved0;
    uint8_t* data;                /* in: caller buffer; untouched when truncated */
    int32_t  reserved1;
    int32_t  reserved2;
} EgmNetReceivedMessage;

typedef struct EgmNetReceiveRequest
{
    uint32_t                structSize;
    uint32_t                abiVersion;
    uint64_t                contextToken;
    uint32_t                connection;   /* used when pollGroup is 0 */
    uint32_t                pollGroup;    /* when non-zero, receive across the group */
    EgmNetReceivedMessage*  messages;     /* array of slotCount slots */
    int32_t                 slotCount;
    int32_t                 reserved0;
} EgmNetReceiveRequest;

typedef struct EgmNetReceiveResult
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    int32_t  slotsOffered;
    int32_t  messagesReceived;
    int32_t  messagesReleased;   /* must equal messagesReceived */
    int32_t  bytesCopied;
    int32_t  truncatedCount;
    int32_t  bytesTruncated;     /* payload bytes of the messages that did not fit */
    char     detail[EGMT_MAX_TEXT];
} EgmNetReceiveResult;

typedef struct EgmNetLaneStats
{
    int32_t pendingUnreliable;
    int32_t pendingReliable;
    int32_t sentUnackedReliable;
    int32_t reserved0;
    int64_t queueTimeUsec;
} EgmNetLaneStats;

typedef struct EgmNetConnectionStats
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    uint32_t connection;
    int32_t  exists;              /* 1 when GetConnectionInfo() answered */
    int32_t  state;               /* ESteamNetworkingConnectionState */
    int32_t  realtimeOk;          /* 1 when GetConnectionRealTimeStatus() answered */
    int32_t  lanesRequested;      /* in: capacity of lanes[] */
    int32_t  lanesReported;       /* out: lane entries filled */
    int32_t  reserved0;
    int32_t  pingMs;
    float    qualityLocal;
    float    qualityRemote;
    float    outPacketsPerSec;
    float    outBytesPerSec;
    float    inPacketsPerSec;
    float    inBytesPerSec;
    int32_t  sendRateBytesPerSecond;
    int32_t  pendingUnreliable;
    int32_t  pendingReliable;
    int32_t  sentUnackedReliable;
    int32_t  maxJitterUsec;
    int32_t  reserved1;
    int64_t  queueTimeUsec;       /* connection level: only meaningful without lanes */
    EgmNetLaneStats lanes[EGMT_MAX_LANES];
    char     detail[EGMT_MAX_TEXT];
} EgmNetConnectionStats;

/* Message accounting for the whole bridge module.  Global rather than per-context on
 * purpose: the free callback below can run after the context is closed, so the numbers
 * it feeds must outlive any context.  Readable with no context open. */
typedef struct EgmNetMessageCounters
{
    uint32_t structSize;
    int32_t  nativeResult;
    int32_t  contextOpen;
    int32_t  reserved0;
    uint64_t messagesAllocated;          /* message objects obtained from the runtime */
    uint64_t messagesHandedToRuntime;    /* runtime-owned after SendMessages(); includes failed/skipped if deleteFailedMessages */
    uint64_t messagesKeptBack;           /* left to the caller by the runtime */
    uint64_t messagesReleasedByBridge;   /* of those, released by the bridge */
    uint64_t messagesNotAttempted;       /* skipped after a same-connection failure */
    uint64_t sendBatches;
    uint64_t receiveCalls;
    uint64_t messagesReceived;           /* messages taken out of the runtime */
    uint64_t messagesReleasedAfterReceive;
    uint64_t bytesReceived;
    uint64_t bytesTruncated;
    uint64_t freeCallbacksObserved;      /* bridge-owned payload buffers freed once */
    uint64_t doubleFreeDetected;         /* one tag freed twice: ownership bug */
    uint64_t foreignFreeCallbacks;       /* a free with no tag the bridge ever issued */
    uint64_t liveBuffers;                /* bridge-owned payloads not yet freed: must be 0 */
    uint64_t pollGroupsCreated;
    uint64_t pollGroupsDestroyed;
    uint64_t liveConnections;            /* socket-pair endpoints still open */
    uint64_t livePollGroups;
    uint64_t connectionsClosedByContext; /* leftovers torn down by CloseContext */
    uint64_t pollGroupsClosedByContext;
    uint64_t listenSocketsCreated;            /* P2P listen sockets created */
    uint64_t listenSocketsDestroyed;
    uint64_t liveListenSockets;
    uint64_t listenSocketsClosedByContext;    /* leftovers torn down by CloseContext */
    char     detail[EGMT_MAX_TEXT];
} EgmNetMessageCounters;

/*
 * ---- peer-to-peer listen / connect / accept (P0.4) ----
 *
 * The plan (6.2, 6.4) fixes the shape of both ends: one P2P listen socket on a caller
 * chosen virtual port, outbound connections addressed by the peer's SteamID64, and
 * inbound connections accepted by the app within a second or two of the attempt.  In
 * both directions the connection is put on its lanes and into the poll group *before*
 * the call reports success, so a handle the caller can see is a handle the pump can
 * already read from.
 *
 * `EgmNetLaneConfigRequest` is the shared configuration core.  `laneCount` 0 leaves the
 * connection on the SDK's default single lane; otherwise the bridge calls
 * ConfigureConnectionLanes() with those priorities (lower value = higher priority) and
 * weights (0 lets the SDK divide equally within a priority).  `pollGroup` 0 leaves the
 * connection unassigned.  A connection whose lane or poll-group step fails is closed
 * again, so a reported handle is never half configured.
 */
typedef struct EgmNetLaneConfigRequest
{
    int32_t  laneCount;                       /* 0..EGMT_MAX_LANES */
    int32_t  pollGroup;                       /* optional HSteamNetPollGroup */
    int32_t  lanePriorities[EGMT_MAX_LANES];  /* lower value = higher priority */
    uint16_t laneWeights[EGMT_MAX_LANES];     /* 0 = equal share within a priority */
} EgmNetLaneConfigRequest;

/* Virtual port is not a UDP port and needs no router mapping; both ends must simply
 * agree on the same small integer.  The bridge never chooses it. */
typedef struct EgmNetListenRequest
{
    uint32_t structSize;
    uint32_t abiVersion;
    uint64_t contextToken;
    int32_t  virtualPort;      /* nLocalVirtualPort passed to CreateListenSocketP2P */
    int32_t  minBytesPerSecond; /* 0 leaves the corresponding SDK option unset */
    int32_t  maxBytesPerSecond;
    int64_t  listenerTag;      /* ConnectionUserData the listen socket hands its connections */
} EgmNetListenRequest;

typedef struct EgmNetListenResult
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    uint32_t listener;         /* HSteamListenSocket, non-zero on success */
    int32_t  virtualPort;      /* echo of the request */
    int32_t  userDataApplied;  /* 1 when the accept-time user data was configured */
    int32_t  failureStage;
    char     detail[EGMT_MAX_TEXT];
} EgmNetListenResult;

typedef struct EgmNetConnectRequest
{
    uint32_t structSize;
    uint32_t abiVersion;
    uint64_t contextToken;
    uint64_t remoteSteamId;    /* the peer's SteamID64; the identity is built from it */
    int64_t  connectionTag;    /* ConnectionUserData, i.e. the caller's connection token */
    int32_t  virtualPort;
    int32_t  allowIce;         /* only for a known friend in a friends room */
    EgmNetLaneConfigRequest lanes;
    int32_t  minBytesPerSecond;
    int32_t  maxBytesPerSecond;
} EgmNetConnectRequest;

typedef struct EgmNetConnectResult
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    uint32_t connection;           /* HSteamNetConnection, non-zero on success */
    int32_t  lanesConfigured;      /* 1 when ConfigureConnectionLanes() succeeded */
    int32_t  lanesRequested;
    int32_t  lanesResult;          /* EResult from ConfigureConnectionLanes, 0 when not asked */
    int32_t  assignedToPollGroup;  /* 1 when the poll group assignment was accepted */
    int32_t  userDataApplied;      /* 1 when the connection user-data write was accepted */
    int32_t  failureStage;
    char     detail[EGMT_MAX_TEXT];
} EgmNetConnectResult;

/* An inbound connection stays in Connecting until the app accepts it.  The SDK asks for
 * that answer within a second or two: accept is what sends the acknowledgement, so a
 * late answer is indistinguishable from an unreachable peer. */
typedef struct EgmNetAcceptRequest
{
    uint32_t structSize;
    uint32_t abiVersion;
    uint64_t contextToken;
    uint32_t connection;
    int32_t  allowIce;         /* enable only on this admitted friend, before AcceptConnection */
    EgmNetLaneConfigRequest lanes;
    uint64_t expectedToken;    /* identifies the admitted connection when enabling ICE */
} EgmNetAcceptRequest;

typedef struct EgmNetAcceptResult
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    uint32_t connection;
    int32_t  accepted;             /* 1 when AcceptConnection() returned k_EResultOK */
    int32_t  acceptResult;         /* the raw EResult, 0 when not attempted */
    int32_t  lanesConfigured;
    int32_t  lanesResult;
    int32_t  assignedToPollGroup;
    int32_t  failureStage;
    char     detail[EGMT_MAX_TEXT];
} EgmNetAcceptResult;

/* One connection as the runtime describes it.  This is where the N10 evidence lives:
 * who the peer actually is, whether the route was found, whether the traffic went
 * through a relay, and why the connection ended.
 *
 * `addressRemoteText` is formatted by the bridge rather than by the SDK's own
 * ToString(), because that helper has no inline definition in the shipping headers.
 */
typedef struct EgmNetConnectionInfo
{
    uint32_t structSize;
    int32_t  nativeResult;
    uint64_t contextToken;
    uint32_t connection;
    int32_t  exists;                 /* 0 when the runtime no longer knows the handle */
    int32_t  state;                  /* ESteamNetworkingConnectionState */
    int32_t  remoteIdentityType;     /* ESteamNetworkingIdentityType */
    int32_t  remoteIdentitySize;     /* m_cbSize of the remote identity */
    uint32_t listenSocket;           /* HSteamListenSocket for inbound, 0 for outbound */
    int32_t  endReason;              /* ESteamNetConnectionEnd */
    int32_t  reserved0;
    int64_t  connectionUserData;
    uint64_t remoteSteamId;          /* 0 when the remote identity is not a SteamID */
    uint32_t addressRemoteIpv6[4];   /* raw bytes of m_addrRemote.m_ipv6 */
    uint16_t addressRemotePort;      /* host byte order, as the SDK stores it */
    uint16_t reserved1;
    uint32_t popRemote;              /* m_idPOPRemote */
    uint32_t popRelay;               /* m_idPOPRelay, non-zero when relayed */
    int32_t  flags;                  /* k_nSteamNetworkConnectionInfoFlags_* */
    int32_t  endDebugTruncated;      /* 1 when the SDK's end debug text did not fit */
    char     endDebug[EGMT_MAX_EVENT_TEXT];
    char     description[EGMT_MAX_EVENT_TEXT];   /* m_szConnectionDescription */
    char     addressRemoteText[EGMT_MAX_TEXT];
    char     detail[EGMT_MAX_TEXT];
} EgmNetConnectionInfo;
#pragma pack(pop)

/*
 * Fill `outLayout` with EGMT_ABI_VERSION, build id, sizeof(EgmNetProbeResult), the
 * sizeof(EgmNetProbeInput), pointer size and the offset/size of every field of
 * EgmNetProbeResult.
 *
 * The caller only has to set `structSize` to its own `sizeof(EgmNetAbiLayout)`; every
 * other member is an output.  Asking the bridge what its version is cannot require the
 * caller to already know that version.
 *
 * Touches no Steam state; safe to call before the probe and even when Steam is
 * absent.  Returns EGMT_OK, or EGMT_ERR_INVALID_ARGUMENT /
 * EGMT_ERR_ABI_MISMATCH (caller's layout structSize differs from this build's).
 */
EGMT_API int32_t EGMT_CALL EgmNet_GetAbiLayout( EgmNetAbiLayout *outLayout );

/*
 * Probe the Steam runtime the host process already owns and report whether the
 * SteamNetworkingSockets / SteamNetworkingUtils interfaces can be obtained.
 *
 * `inProbe` supplies the caller's trusted local SteamID (may be NULL, in which case
 * `localIdentityMatchesGame` is reported as -1/unknown).
 *
 * Never initialises, restarts or shuts down Steam; never falls back to the legacy
 * ISteamNetworking P2P data API.  A failure is reported as a failure.
 *
 * Returns EGMT_OK only when both interfaces were acquired and a local identity was read.
 * Otherwise the returned code is the specific failure and `outResult` is still fully
 * populated so the caller can show a precise reason.
 */
EGMT_API int32_t EGMT_CALL EgmNet_ProbeCapabilities( const EgmNetProbeInput *inProbe,
                                                     EgmNetProbeResult *outResult );

/*
 * Describe one DTO exactly as this build laid it out.  `outLayout->structSize` and
 * `outLayout->dtoId` are inputs; everything else is an output.
 *
 * Returns EGMT_OK, EGMT_ERR_INVALID_ARGUMENT (no pointer / unknown dtoId) or
 * EGMT_ERR_ABI_MISMATCH (caller's EgmNetDtoLayout has a different size).
 */
EGMT_API int32_t EGMT_CALL EgmNet_GetDtoLayout( EgmNetDtoLayout *outLayout );

/*
 * Open the single bridge context: acquire the Sockets/Utils interfaces from the
 * game-owned runtime, verify the local identity, and register the connection-status
 * sink with Steam's callback mechanism.
 *
 * The returned `contextToken` is required by every later call.  Opening a second
 * context while one is open fails; the open sequence acquires the interfaces and
 * verifies the identity *before* anything is registered, so a failure at any stage
 * leaves no sink registered and no queue behind.
 *
 * Never initialises, restarts or shuts down Steam; never falls back to the legacy
 * ISteamNetworking P2P data API.
 */
EGMT_API int32_t EGMT_CALL EgmNet_OpenContext( const EgmNetContextConfig *config,
                                               EgmNetContextInfo *outInfo );

/*
 * Close the context: unregister the sink, then release owned resources. On cleanup
 * failure, return an error and retain the token/interfaces for a bounded caller retry.
 * Only successful cleanup invalidates the token and drops queued events. A call after
 * success fails with EGMT_ERR_CONTEXT_NOT_OPEN. Never unload the module after a failed
 * cleanup while resources remain owned. Never shuts Steam down.
 */
EGMT_API int32_t EGMT_CALL EgmNet_CloseContext( uint64_t contextToken );

/*
 * Copy up to `maxEvents` queued events into `outEvents` and remove them from the queue.
 * `outEvents` must have room for `maxEvents` elements of this build's EgmNetEvent, as
 * reported by EgmNet_GetDtoLayout; the context token ties the caller to the ABI
 * validated when the context was opened.  `outCount` receives the number copied (0 is
 * a normal answer, not an error).
 */
EGMT_API int32_t EGMT_CALL EgmNet_DrainEvents( uint64_t contextToken, EgmNetEvent *outEvents,
                                               int32_t maxEvents, int32_t *outCount );

/* Fill `outStatus` with the live context counters.  Works with no context open. */
EGMT_API int32_t EGMT_CALL EgmNet_GetContextStatus( EgmNetContextStatus *outStatus );

/* Request asynchronous relay access only through the game's initialized Utils interface.
 * No Sockets context, callback, authentication or connection. OK means requested, not ready. */
EGMT_OPTIONAL_API int32_t EGMT_CALL EgmNet_WarmRelayAccess( void );

/* Optional directory operations, independent of the Sockets context. The local call
 * writes the SDK's NUL-terminated UTF-8 string and returns its byte length (excluding
 * NUL), or a negative result when unavailable/stale. Allocate at least 1024 bytes
 * (SDK v1.65 k_cchMaxSteamNetworkingPingLocationString). The estimate consumes two
 * NUL-terminated SDK strings and returns milliseconds or a negative unknown. */
EGMT_OPTIONAL_API int32_t EGMT_CALL EgmNet_GetLocalPingMarker( char *marker, int32_t capacity );
EGMT_OPTIONAL_API int32_t EGMT_CALL EgmNet_EstimateDirectoryPing( const char *localMarker, const char *remoteMarker );

/*
 * Warm up relay access and authentication, and report what the runtime currently says
 * about each (plan 6.1 step 3).  Both actions have side effects, which is why
 * EgmNet_ProbeCapabilities deliberately does not call them:
 *   - `ISteamNetworkingUtils::InitRelayNetworkAccess()` is an inline wrapper around
 *     CheckPingDataUpToDate(1e10f), i.e. "start measuring now";
 *   - `ISteamNetworkingSockets::InitAuthentication()` starts the auth handshake.
 * Only the first call in the process issues them (a mod that reinstalls its bridge must
 * not restart ping measurement); every call reports the current availability, so a caller
 * can watch it advance from Retrying to Current.
 *
 * Availability values are never turned into failures: NeverTried / Retrying are normal
 * answers early on.  `outRelayAvailability` / `outAuthenticationAvailability` may be NULL.
 * Returns EGMT_OK, EGMT_ERR_INVALID_ARGUMENT (token 0) or EGMT_ERR_CONTEXT_NOT_OPEN.
 */
EGMT_API int32_t EGMT_CALL EgmNet_InitRelay( uint64_t contextToken,
                                             int32_t *outRelayAvailability,
                                             int32_t *outAuthenticationAvailability );

/*
 * Create a pair of connected endpoints through the open context's Sockets interface.
 *
 * Both endpoints start Connected and no callback is queued for that transition, so the
 * pair is reported here and never through EgmNet_DrainEvents.  Both handles must be
 * closed by the caller (EgmNet_CloseConnection) to release the pair's resources.
 *
 * `request->useNetworkLoopback` selects in-memory (0) or 127.0.0.1 with real crypto (1);
 * the chosen value is echoed in the result.
 */
EGMT_API int32_t EGMT_CALL EgmNet_CreateSocketPair( const EgmNetSocketPairRequest *request,
                                                    EgmNetSocketPairResult *outResult );

/*
 * Report the current state of one connection handle, and close it.
 *
 * `EgmNet_GetConnectionState` never fails merely because the connection is gone: it
 * reports `exists = 0` with state None, which is what a teardown check needs to read.
 * `EgmNet_CloseConnection` is the only way the bridge closes a connection; it accepts a
 * connection that has already ended (the SDK treats that as freeing the handle).
 *
 * Before closing, the bridge verifies the handle against the registry token bound to the
 * connection when it was created, so a raw handle the runtime has since recycled is never
 * mistaken for ours:
 *
 * - ownership verified (the object still carries our token): the connection is closed;
 *   a failing CloseConnection is reported as EGMT_ERR_INVALID_ARGUMENT.
 * - handle recycled for a different connection: returns EGMT_ERR_CONNECTION_MISMATCH,
 *   retires our stale registration and **does not touch the object** (it is not ours).
 * - handle no longer known to the runtime: returns EGMT_OK (nothing to close) after
 *   dropping the stale registration, matching `EgmNet_CloseConnectionChecked`.
 * - no ownership evidence (never registered, or registered with token 0, the legacy accept
 *   path): the historical "close what was registered" behaviour is kept, and the call is
 *   counted separately so the unverified part stays visible.
 *
 * Single-owner contract: these exports are not a thread-safe API.  They must be called
 * serially by one owner thread (a callback thread only appends to the event queue and never
 * calls an export).  The registry check and the SDK call that follows are not performed
 * under one lock, so two concurrent calls on the same handle are not atomic with respect to
 * each other.
 */
EGMT_API int32_t EGMT_CALL EgmNet_GetConnectionState( uint64_t contextToken, uint32_t connection,
                                                      EgmNetConnectionState *outState );
EGMT_API int32_t EGMT_CALL EgmNet_CloseConnection( uint64_t contextToken, uint32_t connection,
                                                   int32_t endReason, int32_t enableLinger );

/*
 * Submit one batch of messages on the open context.
 *
 * The bridge allocates a message object per entry, copies the payload in (the caller's
 * `data` is never retained), then calls SendMessages() once.  What happens to each
 * message afterwards is decided by `deleteFailedMessages`, exactly as the SDK documents
 * it, and is reported per entry and in aggregate:
 *
 * - `deleteFailedMessages` != 0: the runtime owns every message; the bridge releases
 *   nothing.
 * - `deleteFailedMessages` == 0: the runtime owns the queued ones, and leaves the rest
 *   to the caller; the bridge releases those itself (releasedByBridge) so nothing leaks.
 *
 * `outResult->entries` must point at `entriesCapacity` slots of EgmNetSendResultEntry.
 * Per-entry results are written for every offered entry.
 *
 * Before submitting, the bridge verifies every distinct connection named by the batch
 * against the registry token bound to it when it was created.  A connection whose handle
 * now carries another connection's token (recycled) makes the whole batch fail with
 * EGMT_ERR_CONNECTION_MISMATCH and **nothing is submitted**: the bridge-owned messages are
 * released (keptBack/releasedByBridge) and reported as not attempted, because the payload
 * must not be delivered on someone else's connection.  A handle with no ownership evidence
 * (never registered, or token 0) or one the runtime has already dropped also fails the
 * batch without submission. The same single-owner
 * contract as EgmNet_CloseConnection applies.
 */
EGMT_API int32_t EGMT_CALL EgmNet_SendMessages( const EgmNetSendRequest *request,
                                                EgmNetSendResult *outResult );

/*
 * Take up to `slotCount` messages either from one connection (`connection` non-zero) or
 * from a poll group (`pollGroup` non-zero, `connection` ignored), copy each payload into
 * the slot's buffer, and release the runtime's message before returning.
 *
 * A message larger than its slot's `capacity` is reported with `truncated` = 1 and
 * nothing is copied; it is still released, so the runtime is never left holding it.
 * `outResult->messagesReleased` must equal `messagesReceived`.
 */
EGMT_API int32_t EGMT_CALL EgmNet_ReceiveMessages( const EgmNetReceiveRequest *request,
                                                   EgmNetReceiveResult *outResult );

/*
 * Poll groups: create one, put connections in it, and destroy it.  `pollGroup` 0 in
 * EgmNet_SetConnectionPollGroup removes a connection from its group (the SDK's
 * documented way of leaving none); the bridge's own teardown destroys every group it
 * created, so a closed context leaves no group behind.
 */
EGMT_API int32_t EGMT_CALL EgmNet_CreatePollGroup( uint64_t contextToken, uint32_t *outPollGroup );
EGMT_API int32_t EGMT_CALL EgmNet_DestroyPollGroup( uint64_t contextToken, uint32_t pollGroup );
EGMT_API int32_t EGMT_CALL EgmNet_SetConnectionPollGroup( uint64_t contextToken, uint32_t connection,
                                                          uint32_t pollGroup );

/*
 * Per-connection real-time statistics, including the per-lane breakdown when lanes were
 * configured.  `lanesRequested` is how many lane entries the caller's array can hold;
 * `lanesReported` says how many the runtime filled.  A connection the runtime no longer
 * knows is reported with `exists` = 0 rather than as an error.
 */
EGMT_API int32_t EGMT_CALL EgmNet_GetConnectionStats( uint64_t contextToken, uint32_t connection,
                                                      EgmNetConnectionStats *outStats );

/*
 * Message accounting for the whole bridge module: what was allocated, handed over, kept
 * back, released, received, and freed through the bridge-owned buffer callback.  This is
 * the evidence that ownership transfers exactly once (plan 13.1).  Readable with no
 * context open, because the free callback can run after the context was closed.
 */
EGMT_API int32_t EGMT_CALL EgmNet_GetMessageCounters( EgmNetMessageCounters *outCounters );

/*
 * Create a P2P listen socket on `virtualPort`.  A virtual port is not a UDP port and
 * needs no router mapping: it is a small integer both ends agree on to tell the
 * application's listen sockets apart, and the SDK's own guidance is to use 0 when there
 * is only one.
 *
 * `listenerTag` is written as the connection user data on the listen socket, so
 * connections accepted from it carry a value the caller chose rather than the SDK's
 * default -1.  The corresponding write is reported through `userDataApplied`, not
 * assumed to have worked.
 *
 * The listener is registered in the bridge's handle table before it is returned, so a
 * context that is closed later tears it down whether or not the caller kept the handle.
 */
EGMT_API int32_t EGMT_CALL EgmNet_CreateListenSocketP2P( const EgmNetListenRequest *request,
                                                         EgmNetListenResult *outResult );

/* Destroy a listen socket.  Connections that were accepting on it are closed
 * ungracefully, which is the SDK's documented behaviour. */
EGMT_API int32_t EGMT_CALL EgmNet_CloseListenSocket( uint64_t contextToken, uint32_t listener );

/*
 * Start an outbound connection to `remoteSteamId` on `virtualPort`.
 *
 * The remote identity is built with SteamNetworkingIdentity::SetSteamID64(); the bridge
 * never assembles an identity out of formatted strings.  The connection is put on its
 * lanes and into its poll group before this call reports success; if either step fails
 * the connection is closed again and the failure is returned, so the caller never
 * receives a half-configured handle.
 *
 * A returned handle means the attempt exists, not that the peer answered: the state is
 * Connecting or FindingRoute until the runtime reports Connected through the event
 * queue.
 */
EGMT_API int32_t EGMT_CALL EgmNet_ConnectP2P( const EgmNetConnectRequest *request,
                                              EgmNetConnectResult *outResult );

/*
 * Accept an inbound connection that the runtime put in Connecting.
 *
 * This is what tells the peer it was heard, so it must happen promptly: the SDK asks
 * for an answer within a second or two, and a connection the app never answers is
 * indistinguishable to the peer from one that cannot be reached.  The connection is put
 * on its lanes and into its poll group after the accept succeeds; if either step fails
 * the connection is closed again rather than handed over half configured.
 */
EGMT_API int32_t EGMT_CALL EgmNet_AcceptConnection( const EgmNetAcceptRequest *request,
                                                    EgmNetAcceptResult *outResult );

/*
 * Who the runtime says the peer is, and how the traffic got there: identity, remote
 * address, listen socket for inbound connections, POPs, relay use and end reason.
 *
 * A handle the runtime no longer knows is reported with `exists` = 0 rather than as an
 * error, which is what a teardown check needs to read.
 */
EGMT_API int32_t EGMT_CALL EgmNet_GetConnectionInfo( uint64_t contextToken, uint32_t connection,
                                                     EgmNetConnectionInfo *outInfo );

/*
 * ---- ABI version 4 additions: connection tokens ----
 *
 * The bridge owns the connection-generation token; the SDK's ConnectionUserData holds the
 * binding and managed code keeps a copy of the same value.  A token is a positive 64-bit
 * value (0 means "none"); -1 is reserved for the SDK and negative values are listen
 * sockets, so tokens are allocated from 1 upward and never reused within a module
 * instance.  The allocator is module-level state and is deliberately *not* reset when a
 * context closes: a failed connection attempt still consumes its token.
 */

/* Allocate the next connection token.  Fails with EGMT_ERR_TOKEN_EXHAUSTED once the
 * value would reach the reserved upper bound.  `contextToken` must name the open context. */
EGMT_API int32_t EGMT_CALL EgmNet_AllocateConnectionToken( uint64_t contextToken,
                                                           uint64_t *outToken );

/*
 * Claim an inbound connection the runtime is offering on `listener`, before the managed
 * IncomingConnection event is raised.
 *
 * The handle is verified against the listener, the listener's connection user data
 * (`expectedListenerTag`) and the peer's SteamID64 (`expectedSteamId`) while it is still
 * Connecting / FindingRoute; only then is a token allocated, written as the connection's
 * ConnectionUserData and registered with the bridge.  On success `outToken` is the value
 * managed code must keep and pass back to EgmNet_CloseConnectionChecked.
 *
 * Returns EGMT_ERR_CONNECTION_MISMATCH when the handle is unknown, already past the
 * pre-accept states, or belongs to a different listener / tag / peer.  A claim that fails
 * consumes its token rather than rolling the allocator back, and the bridge does not close
 * a handle it could not first prove it owned.
 */
EGMT_API int32_t EGMT_CALL EgmNet_ClaimIncomingConnection( uint64_t contextToken,
                                                           uint32_t connection, uint32_t listener,
                                                           int64_t expectedListenerTag,
                                                           uint64_t expectedSteamId,
                                                           uint64_t *outToken );

/*
 * Close a connection only if it still carries `expectedToken`.  If the runtime no longer
 * knows the handle the call returns EGMT_OK (nothing to close, nothing to fix); a handle
 * whose live ConnectionUserData differs from `expectedToken` is refused with
 * EGMT_ERR_CONNECTION_MISMATCH, so a recycled raw handle can never close the wrong
 * connection.
 */
EGMT_API int32_t EGMT_CALL EgmNet_CloseConnectionChecked( uint64_t contextToken,
                                                          uint32_t connection,
                                                          uint64_t expectedToken,
                                                          int32_t endReason, int32_t enableLinger );

/*
 * The SDK's own clock (`ISteamNetworkingUtils::GetLocalTimestamp()`, microseconds).  It is
 * the single time base the runtime, the event timestamps and the mod should share; getting
 * it from the bridge keeps every caller on the same reading.  Returns
 * EGMT_ERR_CONTEXT_NOT_OPEN when the token does not name the open context.
 */
EGMT_API int32_t EGMT_CALL EgmNet_GetLocalTimestamp( uint64_t contextToken, int64_t *outUsec );

/* Flush queued sends on this owned connection. outSdkResult is the SDK EResult
 * (0 if not called); neither a flush nor an accepted send confirms receipt. */
EGMT_API int32_t EGMT_CALL EgmNet_FlushMessagesOnConnection( uint64_t contextToken, uint32_t connection,
                                                           uint64_t expectedToken, int32_t *outSdkResult );

#ifdef __cplusplus
}
#endif

#endif /* ETGM_STEAMNET_BRIDGE_H */
