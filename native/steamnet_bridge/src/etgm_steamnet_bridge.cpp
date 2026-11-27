/*
 * etgm_steamnet_bridge.cpp -- SteamNetworkingSockets bridge for the EtG multiplayer mod.
 *
 * Scope of this file in P0.1: prove the runtime-interface gate.
 *   - EgmNet_GetAbiLayout     : native offsets/sizes, so managed code can verify its mirror.
 *   - EgmNet_ProbeCapabilities: read-only probe of the Steam runtime the game already owns.
 *
 * Nothing here creates a context, listener, poll group or connection yet, and nothing
 * here initialises, restarts or shuts down Steam.
 *
 * Two facts about the host runtime were established from the retail binary before this
 * file was written, and the design depends on both:
 *   - the flat wrappers `SteamClient`, `SteamAPI_GetHSteamUser`, `SteamAPI_GetHSteamPipe`
 *     are plain global reads (`mov rax,[rip+..]; ret`), so calling them cannot trigger
 *     `SteamAPI_Init` behind our back;
 *   - `SteamAPI_ISteamClient_GetISteamGenericInterface` exists as a real export, so the
 *     new interfaces are requested through Valve's public path instead of a guessed
 *     ISteamClient vtable slot.
 *
 * See docs/SteamNetworkingSockets迁移进度_2026-09-27.md (P0.0) for the raw evidence.
 */

#define EGMT_BUILDING_BRIDGE 1

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <winver.h>

#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "etgm_steamnet_bridge.h"
#include "etgm_steam_api_loader.h"

#include "steam/isteamnetworkingsockets.h"
#include "steam/isteamnetworkingutils.h"

/* Bump whenever the bridge's own behaviour or reported data changes.  Reported through
 * EgmNetProbeResult::buildId so a stale deployed DLL cannot masquerade as a new one. */
#define EGMT_BUILD_ID 2026112704u

#define EGMT_SDK_HEADERS_ID "SteamworksSDK165:013/004"

/* Interfaces are requested at exactly the version this build was compiled against.  If
 * the runtime does not serve that version the probe reports ApiUnavailable; it never
 * walks backwards to an older version, because a bridge compiled against V012 headers
 * could otherwise call methods that do not exist in the older vtable. */
static const char kSocketsVersionRequested[] = STEAMNETWORKINGSOCKETS_INTERFACE_VERSION;
static const char kUtilsVersionRequested[] = STEAMNETWORKINGUTILS_INTERFACE_VERSION;

/* ------------------------------------------------------------------ helpers */

#define EGMT_TRY_BEGIN      try {
#define EGMT_TRY_END(result)                                                    \
    }                                                                           \
    catch (...)                                                                 \
    {                                                                           \
        (result) = EGMT_ERR_INTERNAL;                                           \
    }                                                                           \
    return (result);

static void EgmCopyText(char* destination, size_t destinationSize, const char* source)
{
    if (!destination || destinationSize == 0)
        return;
    if (!source)
    {
        destination[0] = 0;
        return;
    }
    size_t i = 0;
    while (i + 1 < destinationSize && source[i])
    {
        destination[i] = source[i];
        ++i;
    }
    destination[i] = 0;
}

static void EgmCopyWideText(char* destination, size_t destinationSize, const wchar_t* source)
{
    if (!destination || destinationSize == 0)
        return;
    if (!source)
    {
        destination[0] = 0;
        return;
    }
    /* Diagnostics only: narrow paths are logged, never used to open files.  Non-ASCII
     * bytes become '?' so the text stays valid UTF-8 for the managed logger. */
    size_t i = 0;
    while (i + 1 < destinationSize && source[i])
    {
        wchar_t c = source[i];
        destination[i] = (c > 0 && c < 0x80) ? (char)c : '?';
        ++i;
    }
    destination[i] = 0;
}

static int32_t EgmBridgeArchValue(void)
{
#if defined(_M_X64)
    return EGMT_ARCH_X64;
#elif defined(_M_ARM64)
    return EGMT_ARCH_ARM64;
#elif defined(_M_IX86)
    return EGMT_ARCH_X86;
#else
    return EGMT_ARCH_UNKNOWN;
#endif
}

static const char* EgmArchName(int32_t arch)
{
    switch (arch)
    {
    case EGMT_ARCH_X86:   return "x86";
    case EGMT_ARCH_X64:   return "x64";
    case EGMT_ARCH_ARM64: return "arm64";
    default:              return "unknown";
    }
}

static void EgmFormatModuleVersion(char* destination, size_t destinationSize,
                                   const uint16_t version[4], bool valid)
{
    if (!valid)
    {
        EgmCopyText(destination, destinationSize, "unknown");
        return;
    }
    _snprintf_s(destination, destinationSize, _TRUNCATE, "%u.%u.%u.%u",
                (unsigned)version[0], (unsigned)version[1],
                (unsigned)version[2], (unsigned)version[3]);
}

/* ------------------------------------------------------------------ ABI layout */

/* One line per field of EgmNetProbeResult.  Adding a field to the struct without adding
 * it here changes sizeof(EgmNetProbeResult) while leaving fieldCount alone, and the
 * managed ABI test asserts that sizeof equals the last field's end, so the omission is
 * caught instead of silently accepted. */
#define EGMT_FIELD(name) { #name, (int32_t)sizeof(((EgmNetProbeResult*)0)->name), (int32_t)offsetof(EgmNetProbeResult, name) }

static const EgmNetAbiField kProbeResultFields[] =
{
    EGMT_FIELD(structSize),
    EGMT_FIELD(nativeResult),
    EGMT_FIELD(abiVersion),
    EGMT_FIELD(buildId),
    EGMT_FIELD(bridgeArch),
    EGMT_FIELD(processArch),
    EGMT_FIELD(steamRuntimeOwnedByGame),
    EGMT_FIELD(steamRuntimeModuleLoaded),
    EGMT_FIELD(steamRuntimeModuleInGameDir),
    EGMT_FIELD(steamRuntimeInitialized),
    EGMT_FIELD(callbackDeliveryMode),
    EGMT_FIELD(lanesSupported),
    EGMT_FIELD(failureStage),
    EGMT_FIELD(socketsInterfaceAcquired),
    EGMT_FIELD(utilsInterfaceAcquired),
    EGMT_FIELD(localIdentityAvailable),
    EGMT_FIELD(localIdentityIsSteamId),
    EGMT_FIELD(localIdentityMatchesGame),
    EGMT_FIELD(relayStatusQueried),
    EGMT_FIELD(relayAvailability),
    EGMT_FIELD(authenticationAvailability),
    EGMT_FIELD(reserved0),
    EGMT_FIELD(socketsLocalSteamId),
    EGMT_FIELD(gameLocalSteamId),
    EGMT_FIELD(gameSteamUserId),
    EGMT_FIELD(gameSteamPipeId),
    EGMT_FIELD(runtimeModuleSize),
    EGMT_FIELD(runtimeModuleTimestamp),
    EGMT_FIELD(socketsInterfaceRequested),
    EGMT_FIELD(socketsInterfaceAcquired_Text),
    EGMT_FIELD(utilsInterfaceRequested),
    EGMT_FIELD(utilsInterfaceAcquired_Text),
    EGMT_FIELD(sdkHeaderId),
    EGMT_FIELD(bridgeBuildStamp),
    EGMT_FIELD(bridgeArchText),
    EGMT_FIELD(processArchText),
    EGMT_FIELD(runtimeModuleName),
    EGMT_FIELD(runtimeModuleVersion),
    EGMT_FIELD(runtimeModulePath),
    EGMT_FIELD(gameExecutablePath),
    EGMT_FIELD(detail),
};

static const uint32_t kProbeResultFieldCount =
    (uint32_t)(sizeof(kProbeResultFields) / sizeof(kProbeResultFields[0]));

/* Compile-time guard: the reported struct size must equal the end of the last field. */
typedef char EgmAbiFieldTableCoversAllFields[
    (offsetof(EgmNetProbeResult, detail) + sizeof(((EgmNetProbeResult*)0)->detail)
        == sizeof(EgmNetProbeResult)) ? 1 : -1];

/* ------------------------------------------------------------------ probe core */

struct EgmProbeContext
{
    EgmNetProbeResult* out;
    EtgSteamApi        api;
    ISteamNetworkingSockets* sockets;
    ISteamNetworkingUtils*   utils;
    uint64_t           callerSteamId;    /* trusted local SteamID from the caller, 0 if unknown */
    int32_t            failureStage;
};

static void EgmProbeSetFailure(EgmProbeContext* context, int32_t stage, int32_t result)
{
    context->failureStage = stage;
    context->out->failureStage = stage;
    context->out->nativeResult = result;
}

/* Ask the game-owned runtime for exactly the interface version this build targets.
 * Returns NULL when the runtime does not serve it; the caller must treat that as a hard
 * failure and must not substitute another version. */
static void* EgmRequestInterface(EtgSteamApi* api, int32_t hUser, int32_t hPipe, const char* version)
{
    void* client = api->SteamClient ? api->SteamClient() : NULL;
    if (!client)
        return NULL;
    return api->GetISteamGenericInterface(client, hUser, hPipe, version);
}

/* Note on `localIdentityMatchesGame`: the account check compares the identity the Sockets
 * interface reports against a SteamID the caller already trusts.  Deliberately absent
 * here is any native request for ISteamUser: that would require this file to carry a
 * guessed "SteamUser0NN" version string, and the mod already obtains the game's SteamID
 * through its own Steamworks.NET binding (src/EtgMultiplayerSteamBridge.cs calls
 * SteamUser.GetSteamID()).  The caller passes that value in; native does the comparison
 * and reports the verdict, so no version string is invented on either side. */

static int32_t EgmProbeRun(EgmProbeContext* context)
{
    EgmNetProbeResult* out = context->out;

    /* Defaults for everything we may not get far enough to fill. */
    out->abiVersion = EGMT_ABI_VERSION;
    out->buildId = EGMT_BUILD_ID;
    out->bridgeArch = EgmBridgeArchValue();
    out->processArch = EgmBridgeArchValue();
    out->steamRuntimeOwnedByGame = 1;   /* static fact: the bridge never owns Steam */
    out->steamRuntimeModuleLoaded = 0;
    out->steamRuntimeModuleInGameDir = 0;
    out->steamRuntimeInitialized = 0;
    out->callbackDeliveryMode = (int32_t)EGMT_CALLBACK_MODE_NOT_REGISTERED;
    out->lanesSupported = (int32_t)EGMT_LANES_UNKNOWN;
    out->socketsInterfaceAcquired = 0;
    out->utilsInterfaceAcquired = 0;
    out->localIdentityAvailable = 0;
    out->localIdentityIsSteamId = 0;
    out->localIdentityMatchesGame = -1;   /* -1 = unknown, 0 = mismatch, 1 = match */
    out->relayStatusQueried = 0;
    out->relayAvailability = (int32_t)k_ESteamNetworkingAvailability_NeverTried;
    out->authenticationAvailability = (int32_t)k_ESteamNetworkingAvailability_NeverTried;
    EgmCopyText(out->socketsInterfaceRequested, sizeof(out->socketsInterfaceRequested), kSocketsVersionRequested);
    EgmCopyText(out->utilsInterfaceRequested, sizeof(out->utilsInterfaceRequested), kUtilsVersionRequested);
    EgmCopyText(out->socketsInterfaceAcquired_Text, sizeof(out->socketsInterfaceAcquired_Text), "none");
    EgmCopyText(out->utilsInterfaceAcquired_Text, sizeof(out->utilsInterfaceAcquired_Text), "none");
    EgmCopyText(out->sdkHeaderId, sizeof(out->sdkHeaderId), EGMT_SDK_HEADERS_ID);
    EgmCopyText(out->bridgeBuildStamp, sizeof(out->bridgeBuildStamp), __DATE__ " " __TIME__);
    EgmCopyText(out->bridgeArchText, sizeof(out->bridgeArchText), EgmArchName(out->bridgeArch));
    EgmCopyText(out->processArchText, sizeof(out->processArchText), EgmArchName(out->processArch));

    {
        wchar_t hostPath[MAX_PATH];
        hostPath[0] = 0;
        DWORD n = GetModuleFileNameW(NULL, hostPath, MAX_PATH);
        if (n == 0 || n >= MAX_PATH)
            hostPath[0] = 0;
        EgmCopyWideText(out->gameExecutablePath, sizeof(out->gameExecutablePath), hostPath);
    }

    /* 1. Bind the runtime module.  The module the process already loaded always wins. */
    int32_t loadResult = EtgSteamApiLoad(&context->api, NULL);
    out->steamRuntimeModuleLoaded = context->api.module ? 1 : 0;
    out->steamRuntimeModuleInGameDir = context->api.moduleInHostDirectory ? 1 : 0;
    out->runtimeModuleSize = (uint64_t)context->api.moduleSizeOfImage;
    out->runtimeModuleTimestamp = (uint64_t)context->api.moduleTimeDateStamp;
    EgmCopyText(out->runtimeModuleName, sizeof(out->runtimeModuleName), context->api.moduleFileName[0] ? "steam_api64.dll" : "none");
    EgmFormatModuleVersion(out->runtimeModuleVersion, sizeof(out->runtimeModuleVersion),
                           context->api.fileVersion, context->api.fileVersionValid);
    EgmCopyWideText(out->runtimeModulePath, sizeof(out->runtimeModulePath), context->api.modulePath);
    if (loadResult != EGMT_OK)
    {
        EgmProbeSetFailure(context, EGMT_STAGE_RUNTIME_MODULE, loadResult);
        EgmCopyText(out->detail, sizeof(out->detail),
                    loadResult == EGMT_ERR_UNSUPPORTED_ARCHITECTURE
                        ? "steam_api64.dll architecture does not match this process"
                        : "steam_api64.dll not found in the process or next to the game executable");
        return EGMT_OK;   /* report delivered; caller reads nativeResult */
    }

    /* 2. Only proceed when the game has already initialised Steam.  The handle getters
     *    are plain global reads, so this check cannot start Steam by itself. */
    int32_t hUser = 0;
    int32_t hPipe = 0;
    if (!EtgSteamApiLooksInitialised(&context->api, &hUser, &hPipe))
    {
        EgmProbeSetFailure(context, EGMT_STAGE_RUNTIME_INITIALIZED, EGMT_ERR_STEAM_RUNTIME_NOT_INITIALIZED);
        EgmCopyText(out->detail, sizeof(out->detail),
                    "game has not initialised the Steam runtime: SteamAPI_GetHSteamUser/Pipe are unset or SteamClient() is null");
        return EGMT_OK;
    }
    out->steamRuntimeInitialized = 1;
    out->gameSteamUserId = (uint64_t)hUser;
    out->gameSteamPipeId = (uint64_t)hPipe;

    /* 3. Request the two interfaces.  No fallback, no older version. */
    context->sockets = (ISteamNetworkingSockets*)EgmRequestInterface(&context->api, hUser, hPipe, kSocketsVersionRequested);
    if (!context->sockets)
    {
        EgmProbeSetFailure(context, EGMT_STAGE_SOCKETS_INTERFACE, EGMT_ERR_INTERFACE_UNAVAILABLE);
        _snprintf_s(out->detail, sizeof(out->detail), _TRUNCATE,
                    "runtime did not serve the requested interface; in-process probe of '%s' failed",
                    kSocketsVersionRequested);
        return EGMT_OK;
    }
    out->socketsInterfaceAcquired = 1;
    EgmCopyText(out->socketsInterfaceAcquired_Text, sizeof(out->socketsInterfaceAcquired_Text), kSocketsVersionRequested);

    context->utils = (ISteamNetworkingUtils*)EgmRequestInterface(&context->api, hUser, hPipe, kUtilsVersionRequested);
    if (!context->utils)
    {
        EgmProbeSetFailure(context, EGMT_STAGE_UTILS_INTERFACE, EGMT_ERR_INTERFACE_UNAVAILABLE);
        _snprintf_s(out->detail, sizeof(out->detail), _TRUNCATE,
                    "sockets interface acquired, but in-process probe of '%s' failed",
                    kUtilsVersionRequested);
        return EGMT_OK;
    }
    out->utilsInterfaceAcquired = 1;
    EgmCopyText(out->utilsInterfaceAcquired_Text, sizeof(out->utilsInterfaceAcquired_Text), kUtilsVersionRequested);

    /* 4. Local identity, and whether it is the same account the game is logged in as.
     *    Reading the identity is what proves the interface is bound to this process's
     *    user rather than merely existing. */
    {
        SteamNetworkingIdentity identity;
        memset(&identity, 0, sizeof(identity));
        if (context->sockets->GetIdentity(&identity))
        {
            out->localIdentityAvailable = 1;
            out->localIdentityIsSteamId =
                (identity.m_eType == k_ESteamNetworkingIdentityType_SteamID) ? 1 : 0;
            out->socketsLocalSteamId = identity.GetSteamID64();
        }
        uint64_t gameSteamId = context->callerSteamId;
        out->gameLocalSteamId = gameSteamId;
        if (out->socketsLocalSteamId != 0 && gameSteamId != 0)
            out->localIdentityMatchesGame = (out->socketsLocalSteamId == gameSteamId) ? 1 : 0;
        else
            out->localIdentityMatchesGame = -1;

        if (!out->localIdentityAvailable)
        {
            EgmProbeSetFailure(context, EGMT_STAGE_LOCAL_IDENTITY, EGMT_ERR_INTERNAL);
            EgmCopyText(out->detail, sizeof(out->detail),
                        "sockets interface acquired but GetIdentity() returned false");
            return EGMT_OK;
        }
    }

    /* 5. Relay and authentication readiness.  Read-only: this deliberately does NOT call
     *    InitAuthentication or InitRelayNetworkAccess, which have side effects and belong
     *    to EgmNet_InitRelay. */
    {
        SteamRelayNetworkStatus_t relayStatus;
        memset(&relayStatus, 0, sizeof(relayStatus));
        out->relayAvailability = (int32_t)context->utils->GetRelayNetworkStatus(&relayStatus);
        out->relayStatusQueried = 1;
        out->authenticationAvailability = (int32_t)context->sockets->GetAuthenticationStatus(NULL);
    }

    /* 6. Report the lane capability the way it can honestly be known before a connection
     *    exists: the requested interface generation defines it, and the build-time test
     *    (ConfigureConnectionLanes on a socket pair) is what confirms it at runtime. */
    out->lanesSupported = (int32_t)EGMT_LANES_UNKNOWN;
    out->callbackDeliveryMode = (int32_t)EGMT_CALLBACK_MODE_NOT_REGISTERED;

    {
        char summary[EGMT_MAX_TEXT];
        _snprintf_s(summary, sizeof(summary), _TRUNCATE,
                    "sockets=%s utils=%s user=%d pipe=%d steamid=%llu game=%llu match=%d relay=%d auth=%d",
                    out->socketsInterfaceAcquired_Text, out->utilsInterfaceAcquired_Text,
                    (int)hUser, (int)hPipe,
                    (unsigned long long)out->socketsLocalSteamId,
                    (unsigned long long)out->gameLocalSteamId,
                    (int)out->localIdentityMatchesGame,
                    (int)out->relayAvailability, (int)out->authenticationAvailability);
        EgmCopyText(out->detail, sizeof(out->detail), summary);
    }

    context->failureStage = EGMT_STAGE_NONE;
    out->failureStage = EGMT_STAGE_NONE;
    out->nativeResult = EGMT_OK;
    return EGMT_OK;
}

/* ------------------------------------------------------------------ context */

/* Implementation bounds.  These are not part of the ABI: exceeding one fails loudly
 * instead of silently dropping bookkeeping, so a claim like "no handle was leaked"
 * cannot quietly become untrue. */
#define EGMT_MAX_TRACKED_CONNECTIONS 128
#define EGMT_MAX_TRACKED_POLL_GROUPS 32
#define EGMT_MAX_TRACKED_LISTEN_SOCKETS 16
#define EGMT_MAX_LIVE_BUFFERS 1024
#define EGMT_MAX_RECENT_FREES 256

/*
 * Message ownership bookkeeping.
 *
 * The plan (8.1, 13.1, N06) requires evidence that a message's ownership moves exactly
 * once and that no failure path releases it twice.  A flag in call-local code cannot
 * show that: a submitted message is released later, by the runtime, on a thread the
 * bridge does not control.  So when the caller selects the bridge-owned buffer path
 * (`allocateMode` 1) the bridge installs its own `m_pfnFreeData` and records every
 * buffer it issues.  That callback is the observable end of the ownership chain, and
 * these counters are what the acceptance report quotes.
 *
 * Module-global rather than per-context on purpose: the free callback can run after the
 * context is closed, so the records it feeds must outlive any context.
 */
struct EgmMessageBookkeeping
{
    uint64_t messagesAllocated;
    uint64_t messagesHandedToRuntime;
    uint64_t messagesKeptBack;          /* the runtime left these to the caller */
    uint64_t messagesReleasedByBridge;  /* of those, released here */
    uint64_t messagesNotAttempted;      /* result 0: skipped after a same-connection failure */
    uint64_t sendBatches;
    uint64_t receiveCalls;
    uint64_t messagesReceived;
    uint64_t messagesReleasedAfterReceive;
    uint64_t bytesReceived;
    uint64_t bytesTruncated;
    uint64_t freeCallbacksObserved;     /* a bridge-issued buffer was freed once */
    uint64_t doubleFreeDetected;        /* one buffer freed twice: an ownership bug */
    uint64_t foreignFreeCallbacks;      /* a free for a buffer the bridge never issued */
    uint64_t pollGroupsCreated;
    uint64_t pollGroupsDestroyed;
    uint64_t connectionsClosedByContext;/* leftovers the context had to tear down */
    uint64_t connectionsGoneByContext;  /* handle vanished before teardown; nothing to close */
    uint64_t connectionsMismatchedByContext; /* handle recycled: registration dropped, object untouched */
    uint64_t connectionsCloseFailedByContext; /* CloseConnection refused: registration kept for a retry */
    uint64_t connectionsUnverifiedByContext;  /* legacy entry without ownership evidence; closed anyway */
    uint64_t connectionsMismatchedByCaller;   /* close/send: handle recycled for someone else; refused */
    uint64_t connectionsGoneByCaller;         /* close: handle already gone; stale registration dropped */
    uint64_t connectionsUnverifiedByCaller;   /* close/send: no ownership evidence; acted on anyway */
    uint64_t pollGroupsClosedByContext;
    uint64_t listenSocketsCreated;
    uint64_t listenSocketsDestroyed;
    uint64_t listenSocketsClosedByContext;

    /* Buffers handed out and not yet freed, keyed by address.  `liveTags` carries the
     * caller's tag so an anomaly can be traced back to the send that created it. */
    void*    liveBuffers[EGMT_MAX_LIVE_BUFFERS];
    int64_t  liveTags[EGMT_MAX_LIVE_BUFFERS];
    int32_t  liveCount;

    /* Recently freed addresses, so a second free is reported as a double free rather
     * than as an unknown pointer. */
    void*    recentFrees[EGMT_MAX_RECENT_FREES];
    int32_t  recentFreeHead;
    int32_t  recentFreeCount;
};

static SRWLOCK                g_messageLock = SRWLOCK_INIT;
static EgmMessageBookkeeping  g_messages;

/*
 * Handles this module created and has not yet released.
 *
 * The bridge only ever closes what it created, so this registry is the complete list of
 * its outstanding native resources.  It is what makes two claims checkable rather than
 * assumed: that a context closes leaving nothing behind, and that a stress loop returns
 * to zero.  Registration happens before the handle is returned to the caller, and every
 * close path removes the entry, so a registry that cannot accept a handle is a failure
 * to report rather than something to ignore.
 *
 * Each entry also carries the connection-generation token that was bound to the object
 * when it was created (plan 4.4, R03/R04).  The token is what survives handle recycling:
 * a raw handle the runtime has since handed to someone else no longer carries our token,
 * so a teardown can tell "our connection" from "the same integer, now a different
 * connection" instead of closing whatever happens to sit at that slot.  A token of 0
 * means the caller supplied no ownership evidence (legacy registration); such an entry
 * is still torn down, but it is counted separately so the unverified part is visible.
 */
typedef struct EgmTrackedConnection
{
    uint32_t handle;
    uint64_t token;
} EgmTrackedConnection;

static EgmTrackedConnection g_trackedConnections[EGMT_MAX_TRACKED_CONNECTIONS];
static int32_t  g_trackedConnectionCount;
static uint32_t g_trackedPollGroups[EGMT_MAX_TRACKED_POLL_GROUPS];
static int32_t  g_trackedPollGroupCount;
static uint32_t g_trackedListenSockets[EGMT_MAX_TRACKED_LISTEN_SOCKETS];
static int32_t  g_trackedListenSocketCount;

/*
 * Connection-generation tokens (migration plan 4.4, R03/R04).
 *
 * The bridge allocates the token, the SDK holds the binding in ConnectionUserData and
 * managed code keeps the same value; a raw handle that the runtime has since recycled can
 * therefore never be mistaken for the connection the caller closed.  This is module-level
 * state on purpose, not part of the context: `EgmContextClearOpenState` must not touch it,
 * because a token is never reused within a module instance even across a context reopen,
 * and a failed connection attempt still consumes its token (the counter only moves
 * forward).  It is also not reset anywhere else; the only reset is a fresh module load,
 * which the loader makes impossible in practice by keeping this DLL resident for the
 * process lifetime.
 */
static SRWLOCK  g_connectionTokenLock = SRWLOCK_INIT;
static uint64_t g_nextConnectionToken = 0;

/* Positive tokens only: 0 means "none", -1 is reserved for the SDK, negative values are
 * listen sockets.  The upper bound keeps a token distinguishable from SDK-reserved values
 * and leaves the allocator a failure it can report rather than wrapping. */
static int32_t EgmAllocateConnectionTokenValue(uint64_t* outToken)
{
    if (!outToken)
        return EGMT_ERR_INVALID_ARGUMENT;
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

static int32_t EgmTrackConnection(uint32_t handle, uint64_t token)
{
    int32_t accepted = 0;
    int32_t i;
    AcquireSRWLockExclusive(&g_messageLock);

    /* Idempotent: a handle that is already tracked counts as tracked.  The token Claim
     * path registers the inbound connection, and the legacy Accept path tracks it again;
     * without this the second registration would exhaust the table (and, worse, a later
     * single untrack would leave a phantom entry).  When the earlier registration had no
     * ownership evidence and this one does, the entry is upgraded rather than duplicated:
     * the later call site knows the token the object actually carries. */
    for (i = 0; i < g_trackedConnectionCount; ++i)
    {
        if (g_trackedConnections[i].handle == handle)
        {
            if (g_trackedConnections[i].token == 0 && token != 0)
                g_trackedConnections[i].token = token;
            ReleaseSRWLockExclusive(&g_messageLock);
            return 1;
        }
    }

    if (g_trackedConnectionCount < EGMT_MAX_TRACKED_CONNECTIONS)
    {
        g_trackedConnections[g_trackedConnectionCount].handle = handle;
        g_trackedConnections[g_trackedConnectionCount].token = token;
        ++g_trackedConnectionCount;
        accepted = 1;
    }
    ReleaseSRWLockExclusive(&g_messageLock);
    return accepted;
}

static void EgmUntrackConnection(uint32_t handle)
{
    int32_t i;
    AcquireSRWLockExclusive(&g_messageLock);
    for (i = 0; i < g_trackedConnectionCount; ++i)
    {
        if (g_trackedConnections[i].handle == handle)
        {
            g_trackedConnections[i] = g_trackedConnections[--g_trackedConnectionCount];
            break;
        }
    }
    ReleaseSRWLockExclusive(&g_messageLock);
}

/* Retire the registration for `handle` only if it is ours.
 *
 * Returns 1 when an entry was removed, 0 when the handle was not registered, and -1 when
 * an entry exists but carries a different (non-zero) token: that entry belongs to a newer
 * connection at the same handle slot, so it is left alone.  Used by the checked close path
 * to drop a superseded registration without ever touching the object itself. */
static int32_t EgmUntrackConnectionIfOwned(uint32_t handle, uint64_t token)
{
    int32_t outcome = 0;
    int32_t i;
    AcquireSRWLockExclusive(&g_messageLock);
    for (i = 0; i < g_trackedConnectionCount; ++i)
    {
        if (g_trackedConnections[i].handle == handle)
        {
            if (g_trackedConnections[i].token != 0 && g_trackedConnections[i].token != token)
            {
                outcome = -1;
            }
            else
            {
                g_trackedConnections[i] = g_trackedConnections[--g_trackedConnectionCount];
                outcome = 1;
            }
            break;
        }
    }
    ReleaseSRWLockExclusive(&g_messageLock);
    return outcome;
}

/* Read back the token the registry holds for `handle`.
 *
 * Returns 1 and writes the token when the handle is registered (the token may be 0, which
 * means the entry carries no ownership evidence), 0 and a zeroed `*outToken` when it is
 * not registered at all.  Kept separate from the ownership verdict so call sites that only
 * need the stored token do not pay for a GetConnectionInfo round trip. */
static int32_t EgmLookupConnectionToken(uint32_t handle, uint64_t* outToken)
{
    int32_t found = 0;
    int32_t i;
    if (!outToken)
        return 0;
    *outToken = 0;

    AcquireSRWLockExclusive(&g_messageLock);
    for (i = 0; i < g_trackedConnectionCount; ++i)
    {
        if (g_trackedConnections[i].handle == handle)
        {
            *outToken = g_trackedConnections[i].token;
            found = 1;
            break;
        }
    }
    ReleaseSRWLockExclusive(&g_messageLock);
    return found;
}

/* The four answers the registry can give about a raw handle the caller handed us
 * (plan 4.4, R03/R04).  Internal to this file: the ABI surface must not grow a value it
 * does not already publish. */
enum
{
    EGMT_OWNERSHIP_OWNED = 0,       /* registered, token non-zero, object carries it */
    EGMT_OWNERSHIP_UNVERIFIED = 1,  /* not registered, or registered without a token */
    EGMT_OWNERSHIP_MISMATCH = 2,    /* handle recycled for a different connection */
    EGMT_OWNERSHIP_GONE = 3         /* the runtime no longer knows the handle */
};

/* Decide whether `handle` is still the connection this module created, *before* any
 * caller-initiated action touches the object.
 *
 *   - not registered, or registered with token 0 -> UNVERIFIED: there is no ownership
 *     evidence to check; caller-initiated send/close must refuse the operation.
 *   - GetConnectionInfo fails                    -> the handle is gone; drop the stale
 *     registration and report GONE (nothing left to act on).
 *   - userData != our token                      -> the same integer now belongs to another
 *     connection; retire *our* registration (never a newer one at that slot) and report
 *     MISMATCH, leaving the object untouched.
 *   - otherwise                                  -> OWNED; the token is written back so the
 *     caller can use it.
 *
 * This only inspects and untracks; counting is left to the call site so one verdict can be
 * attributed to the action that observed it.  Like every registry helper it takes
 * `g_messageLock` for the lookup only: the SDK call that follows is deliberately outside
 * the lock, which is why the exported entry points are documented as single-owner APIs. */
static int32_t EgmVerifyConnectionOwnership(ISteamNetworkingSockets* sockets, uint32_t handle,
                                            uint64_t* outToken, ESteamNetworkingConnectionState* outState = NULL)
{
    uint64_t token = 0;
    SteamNetConnectionInfo_t info;

    if (outToken)
        *outToken = 0;
    if (!sockets)
        return EGMT_OWNERSHIP_UNVERIFIED;

    if (!EgmLookupConnectionToken(handle, &token) || token == 0)
        return EGMT_OWNERSHIP_UNVERIFIED;

    memset(&info, 0, sizeof(info));
    if (!sockets->GetConnectionInfo((HSteamNetConnection)handle, &info))
    {
        EgmUntrackConnection(handle);
        return EGMT_OWNERSHIP_GONE;
    }

    if (info.m_nUserData != (int64_t)token)
    {
        EgmUntrackConnectionIfOwned(handle, token);
        return EGMT_OWNERSHIP_MISMATCH;
    }

    if (outToken)
        *outToken = token;
    if (outState)
        *outState = info.m_eState;
    return EGMT_OWNERSHIP_OWNED;
}

static int32_t EgmTrackPollGroup(uint32_t handle)
{
    int32_t accepted = 0;
    AcquireSRWLockExclusive(&g_messageLock);
    if (g_trackedPollGroupCount < EGMT_MAX_TRACKED_POLL_GROUPS)
    {
        g_trackedPollGroups[g_trackedPollGroupCount++] = handle;
        accepted = 1;
    }
    ReleaseSRWLockExclusive(&g_messageLock);
    return accepted;
}

static void EgmUntrackPollGroup(uint32_t handle)
{
    int32_t i;
    AcquireSRWLockExclusive(&g_messageLock);
    for (i = 0; i < g_trackedPollGroupCount; ++i)
    {
        if (g_trackedPollGroups[i] == handle)
        {
            g_trackedPollGroups[i] = g_trackedPollGroups[--g_trackedPollGroupCount];
            break;
        }
    }
    ReleaseSRWLockExclusive(&g_messageLock);
}

static int32_t EgmTrackListenSocket(uint32_t handle)
{
    int32_t accepted = 0;
    AcquireSRWLockExclusive(&g_messageLock);
    if (g_trackedListenSocketCount < EGMT_MAX_TRACKED_LISTEN_SOCKETS)
    {
        g_trackedListenSockets[g_trackedListenSocketCount++] = handle;
        accepted = 1;
    }
    ReleaseSRWLockExclusive(&g_messageLock);
    return accepted;
}

static void EgmUntrackListenSocket(uint32_t handle)
{
    int32_t i;
    AcquireSRWLockExclusive(&g_messageLock);
    for (i = 0; i < g_trackedListenSocketCount; ++i)
    {
        if (g_trackedListenSockets[i] == handle)
        {
            g_trackedListenSockets[i] = g_trackedListenSockets[--g_trackedListenSocketCount];
            break;
        }
    }
    ReleaseSRWLockExclusive(&g_messageLock);
}

/* Take a snapshot of the outstanding handles.  Used by the context teardown, which must
 * close them *after* releasing the context lock: closing a connection queues a status
 * callback, and the sink needs that lock to see that the context is already gone. */
static int32_t EgmSnapshotConnections(EgmTrackedConnection* out, int32_t capacity)
{
    int32_t count;
    AcquireSRWLockExclusive(&g_messageLock);
    count = g_trackedConnectionCount;
    if (count > capacity)
        count = capacity;
    memcpy(out, g_trackedConnections, (size_t)count * sizeof(EgmTrackedConnection));
    ReleaseSRWLockExclusive(&g_messageLock);
    return count;
}

static int32_t EgmSnapshotPollGroups(uint32_t* out, int32_t capacity)
{
    int32_t count;
    AcquireSRWLockExclusive(&g_messageLock);
    count = g_trackedPollGroupCount;
    if (count > capacity)
        count = capacity;
    memcpy(out, g_trackedPollGroups, (size_t)count * sizeof(uint32_t));
    ReleaseSRWLockExclusive(&g_messageLock);
    return count;
}

static int32_t EgmSnapshotListenSockets(uint32_t* out, int32_t capacity)
{
    int32_t count;
    AcquireSRWLockExclusive(&g_messageLock);
    count = g_trackedListenSocketCount;
    if (count > capacity)
        count = capacity;
    memcpy(out, g_trackedListenSockets, (size_t)count * sizeof(uint32_t));
    ReleaseSRWLockExclusive(&g_messageLock);
    return count;
}

/* Bump one bookkeeping counter.  A single helper so no call site can forget the lock. */
static void EgmCountBump(uint64_t* counter, uint64_t delta)
{
    AcquireSRWLockExclusive(&g_messageLock);
    *counter += delta;
    ReleaseSRWLockExclusive(&g_messageLock);
}

/*
 * Tear down one registered connection during context close, and say which of the four
 * possible outcomes it was (plan 4.4, R03/R04).
 *
 * The registry now remembers the token the object carried when we created it, so the
 * teardown no longer has to assume that the integer still names our connection:
 *   - GetConnectionInfo fails            -> the handle is gone; drop the entry, close
 *                                           nothing (`connectionsGoneByContext`).
 *   - userData != our non-zero token     -> the handle was recycled for someone else;
 *                                           drop the stale entry, close nothing
 *                                           (`connectionsMismatchedByContext`).
 *   - token == 0 (legacy, no evidence)   -> keep the historical "close what we registered"
 *                                           behaviour, but count it as unverified so the
 *                                           part that is not ownership-checked is visible.
 *   - ownership verified                 -> CloseConnection(): success drops the entry and
 *                                           counts `connectionsClosedByContext`; failure
 *                                           keeps the entry (`connectionsCloseFailedByContext`)
 *                                           so a later close can retry rather than leak a
 *                                           connection that really is ours.
 *
 * Always called after the context lock is released, matching the other teardown paths.
 */
static int32_t EgmCloseTrackedConnection(ISteamNetworkingSockets* sockets,
                                         EgmTrackedConnection* entry)
{
    SteamNetConnectionInfo_t info;
    memset(&info, 0, sizeof(info));

    if (!sockets->GetConnectionInfo((HSteamNetConnection)entry->handle, &info))
    {
        EgmUntrackConnection(entry->handle);
        EgmCountBump(&g_messages.connectionsGoneByContext, 1);
        return EGMT_OK;
    }

    if (entry->token != 0 && info.m_nUserData != (int64_t)entry->token)
    {
        /* The same handle value now belongs to another connection: dropping the stale
         * registration is the whole fix, and the object must not be touched. */
        EgmUntrackConnection(entry->handle);
        EgmCountBump(&g_messages.connectionsMismatchedByContext, 1);
        return EGMT_OK;
    }

    if (entry->token == 0)
        EgmCountBump(&g_messages.connectionsUnverifiedByContext, 1);

    /* Linger is off: the context is going away, so waiting to flush would be waiting for
     * an owner that no longer exists. */
    if (!sockets->CloseConnection((HSteamNetConnection)entry->handle,
                                  (int)k_ESteamNetConnectionEnd_App_Generic,
                                  "context-close", false))
    {
        EgmCountBump(&g_messages.connectionsCloseFailedByContext, 1);
        return EGMT_ERR_INTERNAL;
    }

    EgmUntrackConnection(entry->handle);
    EgmCountBump(&g_messages.connectionsClosedByContext, 1);
    return EGMT_OK;
}

/* Remember a buffer the runtime will hand back through EgmFreeOwnedBuffer.  Returns 0
 * when the registry is full: bookkeeping that silently stops recording would make the
 * leak claims below unfalsifiable, so the caller refuses the message instead. */
static int32_t EgmMessagesTrackBuffer(void* data, int64_t tag)
{
    int32_t i;
    AcquireSRWLockExclusive(&g_messageLock);
    if (g_messages.liveCount >= EGMT_MAX_LIVE_BUFFERS)
    {
        ReleaseSRWLockExclusive(&g_messageLock);
        return 0;
    }
    i = g_messages.liveCount++;
    g_messages.liveBuffers[i] = data;
    g_messages.liveTags[i] = tag;
    ReleaseSRWLockExclusive(&g_messageLock);
    return 1;
}

static int32_t EgmMessagesWasRecentlyFreed(void* data)
{
    int32_t i;
    int32_t seen = 0;
    for (i = 0; i < g_messages.recentFreeCount; ++i)
    {
        if (g_messages.recentFrees[i] == data)
        {
            seen = 1;
            break;
        }
    }
    return seen;
}

/*
 * `m_pfnFreeData` for messages built on a bridge-owned buffer.
 *
 * The runtime calls this from its own thread -- possibly before SendMessages() has
 * returned -- and may call it again for a later release; the function therefore does
 * nothing but bookkeeping and one free().  A buffer that is not in the live registry is
 * never freed: it is not ours to free, and the anomaly is recorded instead of being
 * turned into heap corruption.
 */
static void EGMT_CALL EgmFreeOwnedBuffer(SteamNetworkingMessage_t* message)
{
    void* data = message ? message->m_pData : NULL;
    int32_t found = 0;
    int32_t i;

    if (!data)
        return;

    AcquireSRWLockExclusive(&g_messageLock);
    for (i = 0; i < g_messages.liveCount; ++i)
    {
        if (g_messages.liveBuffers[i] == data)
        {
            /* Compact by moving the last entry into the hole. */
            g_messages.liveBuffers[i] = g_messages.liveBuffers[g_messages.liveCount - 1];
            g_messages.liveTags[i] = g_messages.liveTags[g_messages.liveCount - 1];
            --g_messages.liveCount;
            found = 1;
            break;
        }
    }

    if (found)
    {
        ++g_messages.freeCallbacksObserved;
        if (g_messages.recentFreeCount < EGMT_MAX_RECENT_FREES)
            g_messages.recentFrees[g_messages.recentFreeCount++] = data;
        else
        {
            g_messages.recentFrees[g_messages.recentFreeHead] = data;
            g_messages.recentFreeHead = (g_messages.recentFreeHead + 1) % EGMT_MAX_RECENT_FREES;
        }
        ReleaseSRWLockExclusive(&g_messageLock);
        free(data);
        return;
    }

    if (EgmMessagesWasRecentlyFreed(data))
        ++g_messages.doubleFreeDetected;
    else
        ++g_messages.foreignFreeCallbacks;
    ReleaseSRWLockExclusive(&g_messageLock);
}

/*
 * Single-process context and the bounded event queue.
 *
 * The context is the only bridge state that outlives one call.  Exactly one can be open
 * per process: the mod owns one transport, and a single owner keeps the "who pumps
 * callbacks" question answerable -- the game's SteamManager.Update calls
 * SteamAPI_RunCallbacks, and the sink below is invoked from there, on that thread.
 *
 * Threading contract: the mod calls these exports from one thread.  Inbound Steam
 * callbacks arrive on whichever thread pumps RunCallbacks, so the queue and every
 * counter are guarded by g_contextLock, and the callback body does nothing but copy a
 * bounded set of fields.  It allocates nothing, logs nothing and never calls the engine.
 */

struct EgmBridgeContext;

/* Registered with the runtime's callback registry for
 * k_iSteamNetworkingSocketsCallbacks + 1.
 *
 * CCallbackBase comes from steam_api_common.h; this class implements the vtable itself
 * rather than deriving from CCallbackImpl, whose destructor calls the dllimport
 * SteamAPI_UnregisterCallback -- the bridge links against no import library, so that
 * symbol must never be referenced.  The sink is a process-lifetime static: Steam's
 * registry keeps the pointer, and it must stay valid even after the mod closes the
 * context. */
class EgmConnectionStatusSink : public CCallbackBase
{
public:
    EgmConnectionStatusSink() : m_context(NULL), m_token(0)
    {
        m_iCallback = (int)SteamNetConnectionStatusChangedCallback_t::k_iCallback;
    }

    void Attach(EgmBridgeContext* context, uint64_t token) { m_context = context; m_token = token; }
    void Detach() { m_context = NULL; m_token = 0; }

    virtual void Run(void* pvParam);
    virtual void Run(void* pvParam, bool bIOFailure, SteamAPICall_t hSteamAPICall);
    virtual int GetCallbackSizeBytes();

private:
    EgmBridgeContext* m_context;
    uint64_t          m_token;   /* context token this sink was attached with */
};

struct EgmBridgeContext
{
    int32_t  opening;      /* 1 while OpenContext is mid-sequence (slot reserved) */
    int32_t  open;         /* 1 while the context answers calls */
    uint64_t token;        /* non-zero while open */
    uint64_t lastClosedToken;
    uint64_t nextSequence; /* per-context event sequence */

    EtgSteamApi              api;
    ISteamNetworkingSockets* sockets;
    ISteamNetworkingUtils*   utils;

    EgmConnectionStatusSink  sink;
    int32_t  sinkRegistered;
    int32_t  deliveryMode;   /* EgmNetCallbackMode */

    EgmNetEvent queue[EGMT_EVENT_QUEUE_CAPACITY];
    int32_t  queueHead;
    int32_t  queueCount;

    uint64_t eventsEnqueued;
    uint64_t eventsDrained;
    uint64_t droppedEvents;
    uint64_t lastCallbackTickMs;
    uint64_t openedTickMs;
    uint64_t successfulOpens;
    uint64_t failedOpens;
    uint64_t closedContexts;
    uint64_t staleCallbackInvocations;
    uint64_t eventsAbandoned;
    int32_t  queueHighWater;
};

static SRWLOCK          g_contextLock = SRWLOCK_INIT;
static EgmBridgeContext g_context;
static uint64_t         g_nextContextToken = 1;

/* Clear the fields that describe an open context.  Deliberately not a memset: the sink
 * object lives in this struct and wiping it would destroy its vtable. */
static void EgmContextClearOpenState(EgmBridgeContext* context)
{
    context->token = 0;
    memset(&context->api, 0, sizeof(context->api));
    context->sockets = NULL;
    context->utils = NULL;
    context->sinkRegistered = 0;
    context->deliveryMode = (int32_t)EGMT_CALLBACK_MODE_NOT_REGISTERED;
    context->queueHead = 0;
    context->queueCount = 0;
    context->nextSequence = 0;
    context->queueHighWater = 0;
    context->sink.Detach();
}

/* Fetch one of the context's interfaces for a token.  Every export that touches Steam
 * state goes through these: the context is the only owner of the interfaces, so a call
 * with a stale token finds nothing rather than reaching a released object. */
static ISteamNetworkingSockets* EgmContextSockets(uint64_t contextToken)
{
    ISteamNetworkingSockets* sockets = NULL;
    AcquireSRWLockExclusive(&g_contextLock);
    if (g_context.open && g_context.token == contextToken)
        sockets = g_context.sockets;
    ReleaseSRWLockExclusive(&g_contextLock);
    return sockets;
}

static ISteamNetworkingUtils* EgmContextUtils(uint64_t contextToken)
{
    ISteamNetworkingUtils* utils = NULL;
    AcquireSRWLockExclusive(&g_contextLock);
    if (g_context.open && g_context.token == contextToken)
        utils = g_context.utils;
    ReleaseSRWLockExclusive(&g_contextLock);
    return utils;
}

static void EgmContextEnqueueEvent(EgmBridgeContext* context,
                                   const SteamNetConnectionStatusChangedCallback_t* callback)
{
    EgmNetEvent* event;

    if (context->queueCount >= EGMT_EVENT_QUEUE_CAPACITY)
    {
        /* The queue is a fixed buffer on purpose: it is written from the callback
         * thread, and an allocation there could fail at the worst possible moment.
         * Dropping is visible through droppedEvents rather than silent. */
        ++context->droppedEvents;
        return;
    }

    event = &context->queue[(context->queueHead + context->queueCount) % EGMT_EVENT_QUEUE_CAPACITY];
    memset(event, 0, sizeof(*event));
    event->structSize = (uint32_t)sizeof(EgmNetEvent);
    event->eventType = (int32_t)EGMT_EVENT_CONNECTION_STATUS_CHANGED;
    event->contextToken = context->token;
    event->sequence = ++context->nextSequence;
    event->connectionHandle = callback->m_hConn;
    event->oldState = (int32_t)callback->m_eOldState;
    event->newState = (int32_t)callback->m_info.m_eState;
    event->endReason = (int32_t)callback->m_info.m_eEndReason;
    event->remoteIdentityType = (int32_t)callback->m_info.m_identityRemote.m_eType;
    event->listenSocket = callback->m_info.m_hListenSocket;
    event->remoteSteamId = callback->m_info.m_identityRemote.GetSteamID64();
    event->userData = (int64_t)callback->m_info.m_nUserData;
    event->queuedAtMs = (int64_t)GetTickCount64();
    {
        size_t i = 0;
        const char* source = callback->m_info.m_szEndDebug;
        while (i + 1 < sizeof(event->endDebug) && source[i])
        {
            event->endDebug[i] = source[i];
            ++i;
        }
        event->endDebug[i] = 0;
        event->endDebugTruncated = source[i] ? 1 : 0;
    }

    ++context->queueCount;
    if (context->queueCount > context->queueHighWater)
        context->queueHighWater = context->queueCount;
    ++context->eventsEnqueued;
    context->lastCallbackTickMs = GetTickCount64();
}

void EgmConnectionStatusSink::Run(void* pvParam)
{
    if (!pvParam)
        return;

    AcquireSRWLockExclusive(&g_contextLock);
    /* Two guards, not one: the pointer says the sink was attached to *this* context, and
     * the token says the context was not closed and reopened in the meantime.  A
     * delivery that fails either check is counted, never enqueued -- a stale event must
     * not be mistaken for one belonging to the current context (plan 7.2). */
    if (m_context == &g_context && g_context.open && m_token == g_context.token)
        EgmContextEnqueueEvent(&g_context, (const SteamNetConnectionStatusChangedCallback_t*)pvParam);
    else
        ++g_context.staleCallbackInvocations;
    ReleaseSRWLockExclusive(&g_contextLock);
}

void EgmConnectionStatusSink::Run(void* pvParam, bool /*bIOFailure*/, SteamAPICall_t /*hSteamAPICall*/)
{
    /* A connection-status callback is not a call result; route it to the same body. */
    Run(pvParam);
}

int EgmConnectionStatusSink::GetCallbackSizeBytes()
{
    return (int)sizeof(SteamNetConnectionStatusChangedCallback_t);
}

/* ------------------------------------------------------------------ DTO layout */

/* One line per field of each DTO the bridge publishes, so managed code can compare
 * Marshal.OffsetOf / Marshal.SizeOf against the native compiler's answer instead of
 * trusting a comment in a header. */
#define EGMT_DTO_FIELD(type, name) \
    { #name, (int32_t)sizeof(((type*)0)->name), (int32_t)offsetof(type, name) }
#define EGMT_DTO_COUNT(array) ((int32_t)(sizeof(array) / sizeof((array)[0])))

static const EgmNetAbiField kAbiFieldDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetAbiField, name),
    EGMT_DTO_FIELD(EgmNetAbiField, size),
    EGMT_DTO_FIELD(EgmNetAbiField, offset),
};

static const EgmNetAbiField kAbiLayoutDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetAbiLayout, structSize),
    EGMT_DTO_FIELD(EgmNetAbiLayout, abiVersion),
    EGMT_DTO_FIELD(EgmNetAbiLayout, buildId),
    EGMT_DTO_FIELD(EgmNetAbiLayout, fieldCount),
    EGMT_DTO_FIELD(EgmNetAbiLayout, reserved0),
    EGMT_DTO_FIELD(EgmNetAbiLayout, reserved1),
    EGMT_DTO_FIELD(EgmNetAbiLayout, probeResultSize),
    EGMT_DTO_FIELD(EgmNetAbiLayout, probeInputSize),
    EGMT_DTO_FIELD(EgmNetAbiLayout, pointerSize),
    EGMT_DTO_FIELD(EgmNetAbiLayout, reserved2),
    EGMT_DTO_FIELD(EgmNetAbiLayout, fields),
};

static const EgmNetAbiField kProbeInputDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetProbeInput, structSize),
    EGMT_DTO_FIELD(EgmNetProbeInput, abiVersion),
    EGMT_DTO_FIELD(EgmNetProbeInput, gameSteamId),
};

static const EgmNetAbiField kContextConfigDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetContextConfig, structSize),
    EGMT_DTO_FIELD(EgmNetContextConfig, abiVersion),
    EGMT_DTO_FIELD(EgmNetContextConfig, flags),
    EGMT_DTO_FIELD(EgmNetContextConfig, reserved0),
    EGMT_DTO_FIELD(EgmNetContextConfig, expectedSteamId),
};

static const EgmNetAbiField kContextInfoDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetContextInfo, structSize),
    EGMT_DTO_FIELD(EgmNetContextInfo, nativeResult),
    EGMT_DTO_FIELD(EgmNetContextInfo, contextToken),
    EGMT_DTO_FIELD(EgmNetContextInfo, localSteamId),
    EGMT_DTO_FIELD(EgmNetContextInfo, callbackDeliveryMode),
    EGMT_DTO_FIELD(EgmNetContextInfo, callbackRegistrationIssued),
    EGMT_DTO_FIELD(EgmNetContextInfo, queueCapacity),
    EGMT_DTO_FIELD(EgmNetContextInfo, failureStage),
    EGMT_DTO_FIELD(EgmNetContextInfo, socketsInterfaceAcquired),
    EGMT_DTO_FIELD(EgmNetContextInfo, utilsInterfaceAcquired),
    EGMT_DTO_FIELD(EgmNetContextInfo, detail),
};

static const EgmNetAbiField kContextStatusDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetContextStatus, structSize),
    EGMT_DTO_FIELD(EgmNetContextStatus, contextOpen),
    EGMT_DTO_FIELD(EgmNetContextStatus, contextToken),
    EGMT_DTO_FIELD(EgmNetContextStatus, callbackDeliveryMode),
    EGMT_DTO_FIELD(EgmNetContextStatus, registeredSinks),
    EGMT_DTO_FIELD(EgmNetContextStatus, queueDepth),
    EGMT_DTO_FIELD(EgmNetContextStatus, queueCapacity),
    EGMT_DTO_FIELD(EgmNetContextStatus, queueHighWater),
    EGMT_DTO_FIELD(EgmNetContextStatus, droppedEvents),
    EGMT_DTO_FIELD(EgmNetContextStatus, reserved0),
    EGMT_DTO_FIELD(EgmNetContextStatus, eventsEnqueued),
    EGMT_DTO_FIELD(EgmNetContextStatus, eventsDrained),
    EGMT_DTO_FIELD(EgmNetContextStatus, lastCallbackTickMs),
    EGMT_DTO_FIELD(EgmNetContextStatus, contextOpenedTickMs),
    EGMT_DTO_FIELD(EgmNetContextStatus, successfulOpens),
    EGMT_DTO_FIELD(EgmNetContextStatus, failedOpens),
    EGMT_DTO_FIELD(EgmNetContextStatus, closedContexts),
    EGMT_DTO_FIELD(EgmNetContextStatus, staleCallbackInvocations),
    EGMT_DTO_FIELD(EgmNetContextStatus, eventsAbandoned),
    EGMT_DTO_FIELD(EgmNetContextStatus, detail),
};

static const EgmNetAbiField kEventDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetEvent, structSize),
    EGMT_DTO_FIELD(EgmNetEvent, eventType),
    EGMT_DTO_FIELD(EgmNetEvent, contextToken),
    EGMT_DTO_FIELD(EgmNetEvent, sequence),
    EGMT_DTO_FIELD(EgmNetEvent, connectionHandle),
    EGMT_DTO_FIELD(EgmNetEvent, oldState),
    EGMT_DTO_FIELD(EgmNetEvent, newState),
    EGMT_DTO_FIELD(EgmNetEvent, endReason),
    EGMT_DTO_FIELD(EgmNetEvent, remoteIdentityType),
    EGMT_DTO_FIELD(EgmNetEvent, reserved0),
    EGMT_DTO_FIELD(EgmNetEvent, listenSocket),
    EGMT_DTO_FIELD(EgmNetEvent, remoteSteamId),
    EGMT_DTO_FIELD(EgmNetEvent, userData),
    EGMT_DTO_FIELD(EgmNetEvent, queuedAtMs),
    EGMT_DTO_FIELD(EgmNetEvent, endDebugTruncated),
    EGMT_DTO_FIELD(EgmNetEvent, reserved1),
    EGMT_DTO_FIELD(EgmNetEvent, endDebug),
};

static const EgmNetAbiField kSocketPairRequestDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, structSize),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, abiVersion),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, contextToken),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, useNetworkLoopback),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, laneCount),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, reserved0),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, reserved1),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, userData1),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, userData2),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, lanePriorities),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, laneWeights),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, reserved2),
    EGMT_DTO_FIELD(EgmNetSocketPairRequest, reserved3),
};

static const EgmNetAbiField kSocketPairResultDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetSocketPairResult, structSize),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, nativeResult),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, contextToken),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, connection1),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, connection2),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, useNetworkLoopback),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, lanesConfigured),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, lanesRequested),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, userDataApplied),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, failureStage),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, lanesResult),
    EGMT_DTO_FIELD(EgmNetSocketPairResult, detail),
};

static const EgmNetAbiField kConnectionStateDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetConnectionState, structSize),
    EGMT_DTO_FIELD(EgmNetConnectionState, nativeResult),
    EGMT_DTO_FIELD(EgmNetConnectionState, contextToken),
    EGMT_DTO_FIELD(EgmNetConnectionState, connection),
    EGMT_DTO_FIELD(EgmNetConnectionState, exists),
    EGMT_DTO_FIELD(EgmNetConnectionState, state),
    EGMT_DTO_FIELD(EgmNetConnectionState, endReason),
    EGMT_DTO_FIELD(EgmNetConnectionState, realtimeStatusOk),
    EGMT_DTO_FIELD(EgmNetConnectionState, reserved0),
    EGMT_DTO_FIELD(EgmNetConnectionState, userData),
    EGMT_DTO_FIELD(EgmNetConnectionState, detail),
};

static const EgmNetAbiField kSendEntryDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetSendEntry, connection),
    EGMT_DTO_FIELD(EgmNetSendEntry, lane),
    EGMT_DTO_FIELD(EgmNetSendEntry, flags),
    EGMT_DTO_FIELD(EgmNetSendEntry, reserved0),
    EGMT_DTO_FIELD(EgmNetSendEntry, data),
    EGMT_DTO_FIELD(EgmNetSendEntry, size),
    EGMT_DTO_FIELD(EgmNetSendEntry, reserved1),
    EGMT_DTO_FIELD(EgmNetSendEntry, tag),
};

static const EgmNetAbiField kSendRequestDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetSendRequest, structSize),
    EGMT_DTO_FIELD(EgmNetSendRequest, abiVersion),
    EGMT_DTO_FIELD(EgmNetSendRequest, contextToken),
    EGMT_DTO_FIELD(EgmNetSendRequest, entries),
    EGMT_DTO_FIELD(EgmNetSendRequest, entryCount),
    EGMT_DTO_FIELD(EgmNetSendRequest, deleteFailedMessages),
    EGMT_DTO_FIELD(EgmNetSendRequest, allocateMode),
    EGMT_DTO_FIELD(EgmNetSendRequest, reserved0),
};

static const EgmNetAbiField kSendResultEntryDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetSendResultEntry, structSize),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, reserved0),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, tag),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, messageNumberOrResult),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, allocated),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, attempted),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, queued),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, keptBack),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, releasedByBridge),
    EGMT_DTO_FIELD(EgmNetSendResultEntry, reserved1),
};

static const EgmNetAbiField kSendResultDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetSendResult, structSize),
    EGMT_DTO_FIELD(EgmNetSendResult, nativeResult),
    EGMT_DTO_FIELD(EgmNetSendResult, contextToken),
    EGMT_DTO_FIELD(EgmNetSendResult, entriesOffered),
    EGMT_DTO_FIELD(EgmNetSendResult, entriesAllocated),
    EGMT_DTO_FIELD(EgmNetSendResult, entriesQueued),
    EGMT_DTO_FIELD(EgmNetSendResult, entriesFailed),
    EGMT_DTO_FIELD(EgmNetSendResult, entriesNotAttempted),
    EGMT_DTO_FIELD(EgmNetSendResult, ownedByRuntime),
    EGMT_DTO_FIELD(EgmNetSendResult, keptBack),
    EGMT_DTO_FIELD(EgmNetSendResult, releasedByBridge),
    EGMT_DTO_FIELD(EgmNetSendResult, entries),
    EGMT_DTO_FIELD(EgmNetSendResult, entriesCapacity),
    EGMT_DTO_FIELD(EgmNetSendResult, reserved0),
    EGMT_DTO_FIELD(EgmNetSendResult, detail),
};

static const EgmNetAbiField kReceivedMessageDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetReceivedMessage, structSize),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, connection),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, lane),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, flags),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, messageNumber),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, connectionUserData),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, timeReceivedUsec),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, size),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, capacity),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, copied),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, truncated),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, reserved0),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, data),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, reserved1),
    EGMT_DTO_FIELD(EgmNetReceivedMessage, reserved2),
};

static const EgmNetAbiField kReceiveRequestDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetReceiveRequest, structSize),
    EGMT_DTO_FIELD(EgmNetReceiveRequest, abiVersion),
    EGMT_DTO_FIELD(EgmNetReceiveRequest, contextToken),
    EGMT_DTO_FIELD(EgmNetReceiveRequest, connection),
    EGMT_DTO_FIELD(EgmNetReceiveRequest, pollGroup),
    EGMT_DTO_FIELD(EgmNetReceiveRequest, messages),
    EGMT_DTO_FIELD(EgmNetReceiveRequest, slotCount),
    EGMT_DTO_FIELD(EgmNetReceiveRequest, reserved0),
};

static const EgmNetAbiField kReceiveResultDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetReceiveResult, structSize),
    EGMT_DTO_FIELD(EgmNetReceiveResult, nativeResult),
    EGMT_DTO_FIELD(EgmNetReceiveResult, contextToken),
    EGMT_DTO_FIELD(EgmNetReceiveResult, slotsOffered),
    EGMT_DTO_FIELD(EgmNetReceiveResult, messagesReceived),
    EGMT_DTO_FIELD(EgmNetReceiveResult, messagesReleased),
    EGMT_DTO_FIELD(EgmNetReceiveResult, bytesCopied),
    EGMT_DTO_FIELD(EgmNetReceiveResult, truncatedCount),
    EGMT_DTO_FIELD(EgmNetReceiveResult, bytesTruncated),
    EGMT_DTO_FIELD(EgmNetReceiveResult, detail),
};

static const EgmNetAbiField kLaneStatsDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetLaneStats, pendingUnreliable),
    EGMT_DTO_FIELD(EgmNetLaneStats, pendingReliable),
    EGMT_DTO_FIELD(EgmNetLaneStats, sentUnackedReliable),
    EGMT_DTO_FIELD(EgmNetLaneStats, reserved0),
    EGMT_DTO_FIELD(EgmNetLaneStats, queueTimeUsec),
};

static const EgmNetAbiField kConnectionStatsDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetConnectionStats, structSize),
    EGMT_DTO_FIELD(EgmNetConnectionStats, nativeResult),
    EGMT_DTO_FIELD(EgmNetConnectionStats, contextToken),
    EGMT_DTO_FIELD(EgmNetConnectionStats, connection),
    EGMT_DTO_FIELD(EgmNetConnectionStats, exists),
    EGMT_DTO_FIELD(EgmNetConnectionStats, state),
    EGMT_DTO_FIELD(EgmNetConnectionStats, realtimeOk),
    EGMT_DTO_FIELD(EgmNetConnectionStats, lanesRequested),
    EGMT_DTO_FIELD(EgmNetConnectionStats, lanesReported),
    EGMT_DTO_FIELD(EgmNetConnectionStats, reserved0),
    EGMT_DTO_FIELD(EgmNetConnectionStats, pingMs),
    EGMT_DTO_FIELD(EgmNetConnectionStats, qualityLocal),
    EGMT_DTO_FIELD(EgmNetConnectionStats, qualityRemote),
    EGMT_DTO_FIELD(EgmNetConnectionStats, outPacketsPerSec),
    EGMT_DTO_FIELD(EgmNetConnectionStats, outBytesPerSec),
    EGMT_DTO_FIELD(EgmNetConnectionStats, inPacketsPerSec),
    EGMT_DTO_FIELD(EgmNetConnectionStats, inBytesPerSec),
    EGMT_DTO_FIELD(EgmNetConnectionStats, sendRateBytesPerSecond),
    EGMT_DTO_FIELD(EgmNetConnectionStats, pendingUnreliable),
    EGMT_DTO_FIELD(EgmNetConnectionStats, pendingReliable),
    EGMT_DTO_FIELD(EgmNetConnectionStats, sentUnackedReliable),
    EGMT_DTO_FIELD(EgmNetConnectionStats, maxJitterUsec),
    EGMT_DTO_FIELD(EgmNetConnectionStats, reserved1),
    EGMT_DTO_FIELD(EgmNetConnectionStats, queueTimeUsec),
    EGMT_DTO_FIELD(EgmNetConnectionStats, lanes),
    EGMT_DTO_FIELD(EgmNetConnectionStats, detail),
};

static const EgmNetAbiField kMessageCountersDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetMessageCounters, structSize),
    EGMT_DTO_FIELD(EgmNetMessageCounters, nativeResult),
    EGMT_DTO_FIELD(EgmNetMessageCounters, contextOpen),
    EGMT_DTO_FIELD(EgmNetMessageCounters, reserved0),
    EGMT_DTO_FIELD(EgmNetMessageCounters, messagesAllocated),
    EGMT_DTO_FIELD(EgmNetMessageCounters, messagesHandedToRuntime),
    EGMT_DTO_FIELD(EgmNetMessageCounters, messagesKeptBack),
    EGMT_DTO_FIELD(EgmNetMessageCounters, messagesReleasedByBridge),
    EGMT_DTO_FIELD(EgmNetMessageCounters, messagesNotAttempted),
    EGMT_DTO_FIELD(EgmNetMessageCounters, sendBatches),
    EGMT_DTO_FIELD(EgmNetMessageCounters, receiveCalls),
    EGMT_DTO_FIELD(EgmNetMessageCounters, messagesReceived),
    EGMT_DTO_FIELD(EgmNetMessageCounters, messagesReleasedAfterReceive),
    EGMT_DTO_FIELD(EgmNetMessageCounters, bytesReceived),
    EGMT_DTO_FIELD(EgmNetMessageCounters, bytesTruncated),
    EGMT_DTO_FIELD(EgmNetMessageCounters, freeCallbacksObserved),
    EGMT_DTO_FIELD(EgmNetMessageCounters, doubleFreeDetected),
    EGMT_DTO_FIELD(EgmNetMessageCounters, foreignFreeCallbacks),
    EGMT_DTO_FIELD(EgmNetMessageCounters, liveBuffers),
    EGMT_DTO_FIELD(EgmNetMessageCounters, pollGroupsCreated),
    EGMT_DTO_FIELD(EgmNetMessageCounters, pollGroupsDestroyed),
    EGMT_DTO_FIELD(EgmNetMessageCounters, liveConnections),
    EGMT_DTO_FIELD(EgmNetMessageCounters, livePollGroups),
    EGMT_DTO_FIELD(EgmNetMessageCounters, connectionsClosedByContext),
    EGMT_DTO_FIELD(EgmNetMessageCounters, pollGroupsClosedByContext),
    EGMT_DTO_FIELD(EgmNetMessageCounters, listenSocketsCreated),
    EGMT_DTO_FIELD(EgmNetMessageCounters, listenSocketsDestroyed),
    EGMT_DTO_FIELD(EgmNetMessageCounters, liveListenSockets),
    EGMT_DTO_FIELD(EgmNetMessageCounters, listenSocketsClosedByContext),
    EGMT_DTO_FIELD(EgmNetMessageCounters, detail),
};

static const EgmNetAbiField kLaneConfigRequestDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetLaneConfigRequest, laneCount),
    EGMT_DTO_FIELD(EgmNetLaneConfigRequest, pollGroup),
    EGMT_DTO_FIELD(EgmNetLaneConfigRequest, lanePriorities),
    EGMT_DTO_FIELD(EgmNetLaneConfigRequest, laneWeights),
};

static const EgmNetAbiField kListenRequestDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetListenRequest, structSize),
    EGMT_DTO_FIELD(EgmNetListenRequest, abiVersion),
    EGMT_DTO_FIELD(EgmNetListenRequest, contextToken),
    EGMT_DTO_FIELD(EgmNetListenRequest, virtualPort),
    EGMT_DTO_FIELD(EgmNetListenRequest, minBytesPerSecond),
    EGMT_DTO_FIELD(EgmNetListenRequest, maxBytesPerSecond),
    EGMT_DTO_FIELD(EgmNetListenRequest, listenerTag),
};

static const EgmNetAbiField kListenResultDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetListenResult, structSize),
    EGMT_DTO_FIELD(EgmNetListenResult, nativeResult),
    EGMT_DTO_FIELD(EgmNetListenResult, contextToken),
    EGMT_DTO_FIELD(EgmNetListenResult, listener),
    EGMT_DTO_FIELD(EgmNetListenResult, virtualPort),
    EGMT_DTO_FIELD(EgmNetListenResult, userDataApplied),
    EGMT_DTO_FIELD(EgmNetListenResult, failureStage),
    EGMT_DTO_FIELD(EgmNetListenResult, detail),
};

static const EgmNetAbiField kConnectRequestDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetConnectRequest, structSize),
    EGMT_DTO_FIELD(EgmNetConnectRequest, abiVersion),
    EGMT_DTO_FIELD(EgmNetConnectRequest, contextToken),
    EGMT_DTO_FIELD(EgmNetConnectRequest, remoteSteamId),
    EGMT_DTO_FIELD(EgmNetConnectRequest, connectionTag),
    EGMT_DTO_FIELD(EgmNetConnectRequest, virtualPort),
    EGMT_DTO_FIELD(EgmNetConnectRequest, allowIce),
    EGMT_DTO_FIELD(EgmNetConnectRequest, lanes),
    EGMT_DTO_FIELD(EgmNetConnectRequest, minBytesPerSecond),
    EGMT_DTO_FIELD(EgmNetConnectRequest, maxBytesPerSecond),
};

static const EgmNetAbiField kConnectResultDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetConnectResult, structSize),
    EGMT_DTO_FIELD(EgmNetConnectResult, nativeResult),
    EGMT_DTO_FIELD(EgmNetConnectResult, contextToken),
    EGMT_DTO_FIELD(EgmNetConnectResult, connection),
    EGMT_DTO_FIELD(EgmNetConnectResult, lanesConfigured),
    EGMT_DTO_FIELD(EgmNetConnectResult, lanesRequested),
    EGMT_DTO_FIELD(EgmNetConnectResult, lanesResult),
    EGMT_DTO_FIELD(EgmNetConnectResult, assignedToPollGroup),
    EGMT_DTO_FIELD(EgmNetConnectResult, userDataApplied),
    EGMT_DTO_FIELD(EgmNetConnectResult, failureStage),
    EGMT_DTO_FIELD(EgmNetConnectResult, detail),
};

static const EgmNetAbiField kAcceptRequestDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetAcceptRequest, structSize),
    EGMT_DTO_FIELD(EgmNetAcceptRequest, abiVersion),
    EGMT_DTO_FIELD(EgmNetAcceptRequest, contextToken),
    EGMT_DTO_FIELD(EgmNetAcceptRequest, connection),
    EGMT_DTO_FIELD(EgmNetAcceptRequest, allowIce),
    EGMT_DTO_FIELD(EgmNetAcceptRequest, lanes),
    EGMT_DTO_FIELD(EgmNetAcceptRequest, expectedToken),
};

static const EgmNetAbiField kAcceptResultDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetAcceptResult, structSize),
    EGMT_DTO_FIELD(EgmNetAcceptResult, nativeResult),
    EGMT_DTO_FIELD(EgmNetAcceptResult, contextToken),
    EGMT_DTO_FIELD(EgmNetAcceptResult, connection),
    EGMT_DTO_FIELD(EgmNetAcceptResult, accepted),
    EGMT_DTO_FIELD(EgmNetAcceptResult, acceptResult),
    EGMT_DTO_FIELD(EgmNetAcceptResult, lanesConfigured),
    EGMT_DTO_FIELD(EgmNetAcceptResult, lanesResult),
    EGMT_DTO_FIELD(EgmNetAcceptResult, assignedToPollGroup),
    EGMT_DTO_FIELD(EgmNetAcceptResult, failureStage),
    EGMT_DTO_FIELD(EgmNetAcceptResult, detail),
};

static const EgmNetAbiField kConnectionInfoDtoFields[] =
{
    EGMT_DTO_FIELD(EgmNetConnectionInfo, structSize),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, nativeResult),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, contextToken),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, connection),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, exists),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, state),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, remoteIdentityType),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, remoteIdentitySize),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, listenSocket),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, endReason),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, reserved0),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, connectionUserData),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, remoteSteamId),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, addressRemoteIpv6),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, addressRemotePort),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, reserved1),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, popRemote),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, popRelay),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, flags),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, endDebugTruncated),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, endDebug),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, description),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, addressRemoteText),
    EGMT_DTO_FIELD(EgmNetConnectionInfo, detail),
};

struct EgmDtoDescriptor
{
    int32_t                dtoSize;
    const EgmNetAbiField*  fields;
    int32_t                fieldCount;
};

/* Indexed by EgmNetDtoId, so entry 0 exists only to keep the ids aligned with the enum. */
static const EgmDtoDescriptor kDtoDescriptors[] =
{
    { 0, NULL, 0 },
    { (int32_t)sizeof(EgmNetAbiField),          kAbiFieldDtoFields,        EGMT_DTO_COUNT(kAbiFieldDtoFields) },
    { (int32_t)sizeof(EgmNetAbiLayout),         kAbiLayoutDtoFields,       EGMT_DTO_COUNT(kAbiLayoutDtoFields) },
    { (int32_t)sizeof(EgmNetProbeInput),        kProbeInputDtoFields,      EGMT_DTO_COUNT(kProbeInputDtoFields) },
    { (int32_t)sizeof(EgmNetProbeResult),       kProbeResultFields,        EGMT_DTO_COUNT(kProbeResultFields) },
    { (int32_t)sizeof(EgmNetContextConfig),     kContextConfigDtoFields,   EGMT_DTO_COUNT(kContextConfigDtoFields) },
    { (int32_t)sizeof(EgmNetContextInfo),       kContextInfoDtoFields,     EGMT_DTO_COUNT(kContextInfoDtoFields) },
    { (int32_t)sizeof(EgmNetContextStatus),     kContextStatusDtoFields,   EGMT_DTO_COUNT(kContextStatusDtoFields) },
    { (int32_t)sizeof(EgmNetEvent),             kEventDtoFields,           EGMT_DTO_COUNT(kEventDtoFields) },
    { (int32_t)sizeof(EgmNetSocketPairRequest), kSocketPairRequestDtoFields, EGMT_DTO_COUNT(kSocketPairRequestDtoFields) },
    { (int32_t)sizeof(EgmNetSocketPairResult),  kSocketPairResultDtoFields, EGMT_DTO_COUNT(kSocketPairResultDtoFields) },
    { (int32_t)sizeof(EgmNetConnectionState),   kConnectionStateDtoFields, EGMT_DTO_COUNT(kConnectionStateDtoFields) },
    { (int32_t)sizeof(EgmNetSendEntry),         kSendEntryDtoFields,       EGMT_DTO_COUNT(kSendEntryDtoFields) },
    { (int32_t)sizeof(EgmNetSendRequest),       kSendRequestDtoFields,     EGMT_DTO_COUNT(kSendRequestDtoFields) },
    { (int32_t)sizeof(EgmNetSendResultEntry),   kSendResultEntryDtoFields, EGMT_DTO_COUNT(kSendResultEntryDtoFields) },
    { (int32_t)sizeof(EgmNetSendResult),        kSendResultDtoFields,      EGMT_DTO_COUNT(kSendResultDtoFields) },
    { (int32_t)sizeof(EgmNetReceivedMessage),   kReceivedMessageDtoFields, EGMT_DTO_COUNT(kReceivedMessageDtoFields) },
    { (int32_t)sizeof(EgmNetReceiveRequest),    kReceiveRequestDtoFields,  EGMT_DTO_COUNT(kReceiveRequestDtoFields) },
    { (int32_t)sizeof(EgmNetReceiveResult),     kReceiveResultDtoFields,   EGMT_DTO_COUNT(kReceiveResultDtoFields) },
    { (int32_t)sizeof(EgmNetLaneStats),         kLaneStatsDtoFields,       EGMT_DTO_COUNT(kLaneStatsDtoFields) },
    { (int32_t)sizeof(EgmNetConnectionStats),   kConnectionStatsDtoFields, EGMT_DTO_COUNT(kConnectionStatsDtoFields) },
    { (int32_t)sizeof(EgmNetMessageCounters),   kMessageCountersDtoFields, EGMT_DTO_COUNT(kMessageCountersDtoFields) },
    { (int32_t)sizeof(EgmNetListenRequest),     kListenRequestDtoFields,   EGMT_DTO_COUNT(kListenRequestDtoFields) },
    { (int32_t)sizeof(EgmNetListenResult),      kListenResultDtoFields,    EGMT_DTO_COUNT(kListenResultDtoFields) },
    { (int32_t)sizeof(EgmNetConnectRequest),    kConnectRequestDtoFields,  EGMT_DTO_COUNT(kConnectRequestDtoFields) },
    { (int32_t)sizeof(EgmNetConnectResult),     kConnectResultDtoFields,   EGMT_DTO_COUNT(kConnectResultDtoFields) },
    { (int32_t)sizeof(EgmNetAcceptRequest),     kAcceptRequestDtoFields,   EGMT_DTO_COUNT(kAcceptRequestDtoFields) },
    { (int32_t)sizeof(EgmNetAcceptResult),      kAcceptResultDtoFields,    EGMT_DTO_COUNT(kAcceptResultDtoFields) },
    { (int32_t)sizeof(EgmNetConnectionInfo),    kConnectionInfoDtoFields,  EGMT_DTO_COUNT(kConnectionInfoDtoFields) },
    { (int32_t)sizeof(EgmNetLaneConfigRequest), kLaneConfigRequestDtoFields, EGMT_DTO_COUNT(kLaneConfigRequestDtoFields) },
};

static const uint32_t kDtoDescriptorCount =
    (uint32_t)(sizeof(kDtoDescriptors) / sizeof(kDtoDescriptors[0]));

/* Compile-time guards: every DTO must end exactly at its last reported field, so a field
 * added to a struct cannot be published with a stale field table. */
typedef char EgmEventDtoCoversAllFields[
    (offsetof(EgmNetEvent, endDebug) + sizeof(((EgmNetEvent*)0)->endDebug) == sizeof(EgmNetEvent)) ? 1 : -1];
typedef char EgmSocketPairRequestDtoCoversAllFields[
    (offsetof(EgmNetSocketPairRequest, reserved3) + sizeof(((EgmNetSocketPairRequest*)0)->reserved3)
        == sizeof(EgmNetSocketPairRequest)) ? 1 : -1];
typedef char EgmSocketPairResultDtoCoversAllFields[
    (offsetof(EgmNetSocketPairResult, detail) + sizeof(((EgmNetSocketPairResult*)0)->detail)
        == sizeof(EgmNetSocketPairResult)) ? 1 : -1];
typedef char EgmConnectionStateDtoCoversAllFields[
    (offsetof(EgmNetConnectionState, detail) + sizeof(((EgmNetConnectionState*)0)->detail)
        == sizeof(EgmNetConnectionState)) ? 1 : -1];
typedef char EgmContextConfigDtoCoversAllFields[
    (offsetof(EgmNetContextConfig, expectedSteamId) + sizeof(((EgmNetContextConfig*)0)->expectedSteamId)
        == sizeof(EgmNetContextConfig)) ? 1 : -1];
typedef char EgmSendEntryDtoCoversAllFields[
    (offsetof(EgmNetSendEntry, tag) + sizeof(((EgmNetSendEntry*)0)->tag)
        == sizeof(EgmNetSendEntry)) ? 1 : -1];
typedef char EgmSendRequestDtoCoversAllFields[
    (offsetof(EgmNetSendRequest, reserved0) + sizeof(((EgmNetSendRequest*)0)->reserved0)
        == sizeof(EgmNetSendRequest)) ? 1 : -1];
typedef char EgmSendResultEntryDtoCoversAllFields[
    (offsetof(EgmNetSendResultEntry, reserved1) + sizeof(((EgmNetSendResultEntry*)0)->reserved1)
        == sizeof(EgmNetSendResultEntry)) ? 1 : -1];
typedef char EgmSendResultDtoCoversAllFields[
    (offsetof(EgmNetSendResult, detail) + sizeof(((EgmNetSendResult*)0)->detail)
        == sizeof(EgmNetSendResult)) ? 1 : -1];
typedef char EgmReceivedMessageDtoCoversAllFields[
    (offsetof(EgmNetReceivedMessage, reserved2) + sizeof(((EgmNetReceivedMessage*)0)->reserved2)
        == sizeof(EgmNetReceivedMessage)) ? 1 : -1];
typedef char EgmReceiveRequestDtoCoversAllFields[
    (offsetof(EgmNetReceiveRequest, reserved0) + sizeof(((EgmNetReceiveRequest*)0)->reserved0)
        == sizeof(EgmNetReceiveRequest)) ? 1 : -1];
typedef char EgmReceiveResultDtoCoversAllFields[
    (offsetof(EgmNetReceiveResult, detail) + sizeof(((EgmNetReceiveResult*)0)->detail)
        == sizeof(EgmNetReceiveResult)) ? 1 : -1];
typedef char EgmLaneStatsDtoCoversAllFields[
    (offsetof(EgmNetLaneStats, queueTimeUsec) + sizeof(((EgmNetLaneStats*)0)->queueTimeUsec)
        == sizeof(EgmNetLaneStats)) ? 1 : -1];
typedef char EgmConnectionStatsDtoCoversAllFields[
    (offsetof(EgmNetConnectionStats, detail) + sizeof(((EgmNetConnectionStats*)0)->detail)
        == sizeof(EgmNetConnectionStats)) ? 1 : -1];
typedef char EgmMessageCountersDtoCoversAllFields[
    (offsetof(EgmNetMessageCounters, detail) + sizeof(((EgmNetMessageCounters*)0)->detail)
        == sizeof(EgmNetMessageCounters)) ? 1 : -1];
/* The P2P DTOs end in a text field, so their size is rounded up to the struct's
 * alignment; these guards therefore allow exactly that much trailing padding.  A field
 * added after the last reported one still fails them, since the gap it leaves is at
 * least one alignment step wide. */
#define EGMT_DTO_TAIL_GUARD(type, last)                                        \
    typedef char type##DtoCoversAllFields[                                     \
        (offsetof(type, last) + sizeof(((type*)0)->last) <= sizeof(type)       \
         && sizeof(type) - (offsetof(type, last) + sizeof(((type*)0)->last))   \
                < alignof(uint64_t)) ? 1 : -1]

EGMT_DTO_TAIL_GUARD(EgmNetLaneConfigRequest, laneWeights);
EGMT_DTO_TAIL_GUARD(EgmNetListenRequest, listenerTag);
EGMT_DTO_TAIL_GUARD(EgmNetListenResult, detail);
EGMT_DTO_TAIL_GUARD(EgmNetConnectRequest, maxBytesPerSecond);
EGMT_DTO_TAIL_GUARD(EgmNetConnectResult, detail);
EGMT_DTO_TAIL_GUARD(EgmNetAcceptRequest, expectedToken);
EGMT_DTO_TAIL_GUARD(EgmNetAcceptResult, detail);
EGMT_DTO_TAIL_GUARD(EgmNetConnectionInfo, detail);

/* Whether `source` is too long to survive EgmCopyText into `destinationSize`: the same
 * bound the copy uses, asked as a question instead of discovered by comparing text. */
static int32_t EgmTextTruncated(const char* source, size_t sourceCapacity, size_t destinationSize)
{
    size_t i = 0;
    if (!source || destinationSize == 0)
        return 0;
    while (i < sourceCapacity && source[i])
        ++i;
    return (i >= destinationSize) ? 1 : 0;
}

/* Format a SteamNetworkingIPAddr without the SDK's own ToString(): that helper is only
 * declared in the shipping headers, so calling it would leave an unresolved symbol in a
 * module that deliberately does not link the import library. */
static void EgmFormatAddress(const SteamNetworkingIPAddr& address, char* destination,
                             size_t destinationSize)
{
    if (!destination || destinationSize == 0)
        return;

    if (address.IsIPv4())
    {
        uint32 ip = address.GetIPv4();
        _snprintf_s(destination, destinationSize, _TRUNCATE, "%u.%u.%u.%u:%u",
                    (unsigned)((ip >> 24) & 0xffu), (unsigned)((ip >> 16) & 0xffu),
                    (unsigned)((ip >> 8) & 0xffu), (unsigned)(ip & 0xffu),
                    (unsigned)address.m_port);
        return;
    }

    if (address.IsIPv6AllZeros())
    {
        _snprintf_s(destination, destinationSize, _TRUNCATE, "(no address)");
        return;
    }

    _snprintf_s(destination, destinationSize, _TRUNCATE,
                "[%x:%x:%x:%x:%x:%x:%x:%x]:%u",
                (unsigned)((address.m_ipv6[0] << 8) | address.m_ipv6[1]),
                (unsigned)((address.m_ipv6[2] << 8) | address.m_ipv6[3]),
                (unsigned)((address.m_ipv6[4] << 8) | address.m_ipv6[5]),
                (unsigned)((address.m_ipv6[6] << 8) | address.m_ipv6[7]),
                (unsigned)((address.m_ipv6[8] << 8) | address.m_ipv6[9]),
                (unsigned)((address.m_ipv6[10] << 8) | address.m_ipv6[11]),
                (unsigned)((address.m_ipv6[12] << 8) | address.m_ipv6[13]),
                (unsigned)((address.m_ipv6[14] << 8) | address.m_ipv6[15]),
                (unsigned)address.m_port);
}

struct EgmLaneConfigOutcome
{
    int32_t lanesConfigured;      /* 1 when ConfigureConnectionLanes() succeeded */
    int32_t lanesRequested;
    int32_t lanesResult;          /* EResult, 0 when no lanes were asked for */
    int32_t assignedToPollGroup;  /* 1 when the poll group assignment was accepted */
};

/* Shared configuration core for inbound and outbound connections (plan 6.2 / 6.4): lanes
 * first, then the poll group, both before the handle is reported to the caller.
 *
 * The two steps are separate SDK calls and so cannot be atomic.  The caller closes the
 * connection again when either fails, which is what makes "a handle the caller can see is
 * a handle already configured as asked for" true rather than hopeful. */
static void EgmConfigureConnection(ISteamNetworkingSockets* sockets,
                                   HSteamNetConnection connection,
                                   const EgmNetLaneConfigRequest* lanes,
                                   EgmLaneConfigOutcome* out)
{
    out->lanesConfigured = 0;
    out->lanesRequested = 0;
    out->lanesResult = 0;
    out->assignedToPollGroup = 0;

    if (!sockets || !lanes)
        return;

    if (lanes->laneCount >= 1)
    {
        const int*    priorities = lanes->lanePriorities;
        const uint16* weights = lanes->laneWeights;
        int32_t       i = 0;
        int32_t       anyWeight = 0;
        EResult       lanesResult;

        for (i = 0; i < lanes->laneCount; ++i)
        {
            if (lanes->laneWeights[i] != 0)
                anyWeight = 1;
        }
        if (!anyWeight)
            weights = NULL;   /* all-zero means "share equally", i.e. pass no weights */

        lanesResult = sockets->ConfigureConnectionLanes(connection, lanes->laneCount,
                                                        priorities, weights);
        out->lanesRequested = lanes->laneCount;
        out->lanesResult = (int32_t)lanesResult;
        out->lanesConfigured = (lanesResult == k_EResultOK) ? 1 : 0;
    }

    if (lanes->pollGroup != 0)
    {
        out->assignedToPollGroup =
            sockets->SetConnectionPollGroup(connection, (HSteamNetPollGroup)lanes->pollGroup) ? 1 : 0;
    }
    else
    {
        out->assignedToPollGroup = 1;   /* nothing asked for, nothing missing */
    }
}

/* ------------------------------------------------------------------ exports */

extern "C" {

EGMT_API int32_t EGMT_CALL EgmNet_GetAbiLayout(EgmNetAbiLayout* outLayout)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outLayout)
        {
            result = EGMT_ERR_INVALID_ARGUMENT;
        }
        else if (outLayout->structSize != (uint32_t)sizeof(EgmNetAbiLayout))
        {
            /* This call exists to report the bridge's version, so the caller cannot be
             * required to already know it: `structSize` is the only input.  A caller
             * compiled against a differently sized layout is refused here rather than
             * written past. */
            result = EGMT_ERR_ABI_MISMATCH;
        }
        else
        {
            outLayout->structSize = (uint32_t)sizeof(EgmNetAbiLayout);
            outLayout->abiVersion = EGMT_ABI_VERSION;
            outLayout->buildId = EGMT_BUILD_ID;
            outLayout->fieldCount = kProbeResultFieldCount;
            outLayout->reserved0 = 0;
            outLayout->reserved1 = 0;
            outLayout->probeResultSize = (int32_t)sizeof(EgmNetProbeResult);
            outLayout->probeInputSize = (int32_t)sizeof(EgmNetProbeInput);
            outLayout->pointerSize = (int32_t)sizeof(void*);
            outLayout->reserved2 = 0;
            for (uint32_t i = 0; i < kProbeResultFieldCount && i < EGMT_MAX_ABI_FIELDS; ++i)
                outLayout->fields[i] = kProbeResultFields[i];
            /* Zero the rest so an over-reading caller sees terminators, not stack. */
            for (uint32_t i = kProbeResultFieldCount; i < EGMT_MAX_ABI_FIELDS; ++i)
            {
                memset(outLayout->fields[i].name, 0, sizeof(outLayout->fields[i].name));
                outLayout->fields[i].size = 0;
                outLayout->fields[i].offset = 0;
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_ProbeCapabilities(const EgmNetProbeInput* inProbe,
                                                    EgmNetProbeResult* outResult)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outResult)
        {
            result = EGMT_ERR_INVALID_ARGUMENT;
        }
        else
        {
            uint32_t callerSize = outResult->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetProbeResult))
            {
                /* Too small to hold a correct answer, so nothing is written: a partial fill
                 * would be indistinguishable from a complete one. */
                result = (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
            }
            else
            {
                EgmProbeContext context;
                memset(&context, 0, sizeof(context));
                memset(outResult, 0, sizeof(EgmNetProbeResult));
                outResult->structSize = (uint32_t)sizeof(EgmNetProbeResult);
                outResult->abiVersion = EGMT_ABI_VERSION;
                outResult->buildId = EGMT_BUILD_ID;
                context.out = outResult;
                context.failureStage = EGMT_STAGE_NONE;

                if (!inProbe)
                {
                    /* No trusted SteamID supplied: the account cross-check reports unknown. */
                    context.callerSteamId = 0;
                }
                else if (inProbe->structSize != (uint32_t)sizeof(EgmNetProbeInput) ||
                         inProbe->abiVersion != EGMT_ABI_VERSION)
                {
                    outResult->failureStage = EGMT_STAGE_ARGUMENTS;
                    outResult->nativeResult = EGMT_ERR_ABI_MISMATCH;
                    _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                                "probe input mismatch: caller structSize=%u abiVersion=%u, native expects %u/%u",
                                (unsigned)inProbe->structSize, (unsigned)inProbe->abiVersion,
                                (unsigned)sizeof(EgmNetProbeInput), (unsigned)EGMT_ABI_VERSION);
                    result = EGMT_ERR_ABI_MISMATCH;
                }
                else
                {
                    context.callerSteamId = inProbe->gameSteamId;
                }

                if (result == EGMT_OK)
                {
                    int32_t probeResult = EgmProbeRun(&context);

                    if (probeResult != EGMT_OK)
                    {
                        outResult->failureStage = EGMT_STAGE_INTERNAL;
                        outResult->nativeResult = probeResult;
                        EgmCopyText(outResult->detail, sizeof(outResult->detail),
                                    "probe aborted by an unexpected native condition");
                    }
                    /* Either way, `nativeResult` now holds the specific outcome and the
                     * report is complete, so the caller can show a precise reason rather
                     * than a generic failure. */
                    result = outResult->nativeResult;
                }
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetDtoLayout(EgmNetDtoLayout* outLayout)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outLayout)
        {
            result = EGMT_ERR_INVALID_ARGUMENT;
        }
        else if (outLayout->structSize != (uint32_t)sizeof(EgmNetDtoLayout))
        {
            /* Same rule as the ABI layout call: the caller's own struct size is the only
             * input it has to know, and a mismatch is refused rather than written past. */
            result = EGMT_ERR_ABI_MISMATCH;
        }
        else
        {
            uint32_t dtoId = outLayout->dtoId;
            if (dtoId == 0 || dtoId >= kDtoDescriptorCount || !kDtoDescriptors[dtoId].fields)
            {
                result = EGMT_ERR_INVALID_ARGUMENT;
            }
            else
            {
                const EgmDtoDescriptor* descriptor = &kDtoDescriptors[dtoId];
                int32_t count = descriptor->fieldCount;
                if (count > (int32_t)EGMT_MAX_ABI_FIELDS)
                    count = (int32_t)EGMT_MAX_ABI_FIELDS;

                outLayout->abiVersion = EGMT_ABI_VERSION;
                outLayout->buildId = EGMT_BUILD_ID;
                outLayout->dtoSize = descriptor->dtoSize;
                outLayout->fieldCount = count;
                outLayout->maxFields = (int32_t)EGMT_MAX_ABI_FIELDS;
                outLayout->reserved0 = 0;
                for (int32_t i = 0; i < count; ++i)
                    outLayout->fields[i] = descriptor->fields[i];
                for (int32_t i = count; i < (int32_t)EGMT_MAX_ABI_FIELDS; ++i)
                {
                    memset(outLayout->fields[i].name, 0, sizeof(outLayout->fields[i].name));
                    outLayout->fields[i].size = 0;
                    outLayout->fields[i].offset = 0;
                }
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_OpenContext(const EgmNetContextConfig* config,
                                              EgmNetContextInfo* outInfo)
{
    int32_t result = EGMT_OK;

    /* Filled in on every path, including the failures, so the caller always has the
     * exact stage available for its log. */
    EtgSteamApi               api;
    ISteamNetworkingSockets*  sockets = NULL;
    ISteamNetworkingUtils*    utils = NULL;
    uint64_t                  localSteamId = 0;
    uint64_t                  expectedSteamId = 0;
    int32_t                   stage = EGMT_STAGE_NONE;
    char                      detail[EGMT_MAX_TEXT];
    int32_t                   busy = 0;
    uint64_t                  token = 0;
    int32_t                   registrationIssued = 0;

    memset(&api, 0, sizeof(api));
    detail[0] = 0;

    EGMT_TRY_BEGIN
        if (!outInfo)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outInfo->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetContextInfo))
            {
                /* Too small for a correct answer, so nothing is written at all: a partial
                 * fill would be indistinguishable from a complete one. */
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
            }
        }

        memset(outInfo, 0, sizeof(EgmNetContextInfo));
        outInfo->structSize = (uint32_t)sizeof(EgmNetContextInfo);
        outInfo->queueCapacity = (int32_t)EGMT_EVENT_QUEUE_CAPACITY;
        outInfo->callbackDeliveryMode = (int32_t)EGMT_CALLBACK_MODE_NOT_REGISTERED;
        EgmCopyText(outInfo->socketsInterfaceAcquired, sizeof(outInfo->socketsInterfaceAcquired), "none");
        EgmCopyText(outInfo->utilsInterfaceAcquired, sizeof(outInfo->utilsInterfaceAcquired), "none");

        if (config)
        {
            if (config->structSize != (uint32_t)sizeof(EgmNetContextConfig) ||
                config->abiVersion != EGMT_ABI_VERSION)
            {
                stage = EGMT_STAGE_ARGUMENTS;
                _snprintf_s(detail, sizeof(detail), _TRUNCATE,
                            "context config mismatch: caller structSize=%u abiVersion=%u, native expects %u/%u",
                            (unsigned)config->structSize, (unsigned)config->abiVersion,
                            (unsigned)sizeof(EgmNetContextConfig), (unsigned)EGMT_ABI_VERSION);
                result = EGMT_ERR_ABI_MISMATCH;
            }
            else if (config->flags != 0)
            {
                /* Reserved switches are refused rather than ignored: a caller that sets
                 * one is asking for behaviour this build does not have. */
                stage = EGMT_STAGE_ARGUMENTS;
                _snprintf_s(detail, sizeof(detail), _TRUNCATE,
                            "context config flags=%u are reserved and must be 0",
                            (unsigned)config->flags);
                result = EGMT_ERR_INVALID_ARGUMENT;
            }
            else
            {
                expectedSteamId = config->expectedSteamId;
            }
        }

        /* Reserve the single context slot before doing any work.  The reservation is what
         * makes a concurrent second open fail cleanly instead of racing. */
        if (result == EGMT_OK)
        {
            AcquireSRWLockExclusive(&g_contextLock);
            busy = (g_context.open || g_context.opening) ? 1 : 0;
            if (!busy)
                g_context.opening = 1;
            ReleaseSRWLockExclusive(&g_contextLock);

            if (busy)
            {
                stage = EGMT_STAGE_CALLBACK_REGISTRATION;
                EgmCopyText(detail, sizeof(detail),
                            "a context is already open or being opened in this process");
                result = EGMT_ERR_CONTEXT_ALREADY_OPEN;
            }
        }

        /* Bind and verify the runtime the game already owns, in the same order as the
         * read-only probe: module, initialisation, interfaces, identity, and only then
         * anything that alters process state. */
        if (result == EGMT_OK)
        {
            int32_t loadResult = EtgSteamApiLoad(&api, NULL);
            if (loadResult != EGMT_OK)
            {
                stage = EGMT_STAGE_RUNTIME_MODULE;
                _snprintf_s(detail, sizeof(detail), _TRUNCATE,
                            "steam_api64.dll unavailable (result=%d); the game must supply the runtime",
                            loadResult);
                result = loadResult;
            }
        }

        {
            int32_t hUser = 0;
            int32_t hPipe = 0;
            if (result == EGMT_OK && !EtgSteamApiLooksInitialised(&api, &hUser, &hPipe))
            {
                stage = EGMT_STAGE_RUNTIME_INITIALIZED;
                EgmCopyText(detail, sizeof(detail),
                            "game has not initialised the Steam runtime: GetHSteamUser/Pipe are unset");
                result = EGMT_ERR_STEAM_RUNTIME_NOT_INITIALIZED;
            }
            if (result == EGMT_OK)
            {
                sockets = (ISteamNetworkingSockets*)EgmRequestInterface(&api, hUser, hPipe, kSocketsVersionRequested);
                if (!sockets)
                {
                    stage = EGMT_STAGE_SOCKETS_INTERFACE;
                    _snprintf_s(detail, sizeof(detail), _TRUNCATE,
                                "runtime did not serve '%s'", kSocketsVersionRequested);
                    result = EGMT_ERR_INTERFACE_UNAVAILABLE;
                }
                else
                {
                    EgmCopyText(outInfo->socketsInterfaceAcquired,
                                sizeof(outInfo->socketsInterfaceAcquired), kSocketsVersionRequested);
                }
            }
            if (result == EGMT_OK)
            {
                utils = (ISteamNetworkingUtils*)EgmRequestInterface(&api, hUser, hPipe, kUtilsVersionRequested);
                if (!utils)
                {
                    stage = EGMT_STAGE_UTILS_INTERFACE;
                    _snprintf_s(detail, sizeof(detail), _TRUNCATE,
                                "runtime did not serve '%s'", kUtilsVersionRequested);
                    result = EGMT_ERR_INTERFACE_UNAVAILABLE;
                }
                else
                {
                    EgmCopyText(outInfo->utilsInterfaceAcquired,
                                sizeof(outInfo->utilsInterfaceAcquired), kUtilsVersionRequested);
                }
            }
        }

        /* Identity gate.  The account cross-check is the point of this step: it proves the
         * interfaces are bound to the user the caller believes it is running as, before
         * any sink is installed. */
        if (result == EGMT_OK)
        {
            SteamNetworkingIdentity identity;
            memset(&identity, 0, sizeof(identity));
            if (!sockets->GetIdentity(&identity))
            {
                stage = EGMT_STAGE_LOCAL_IDENTITY;
                EgmCopyText(detail, sizeof(detail),
                            "sockets interface acquired but GetIdentity() returned false");
                result = EGMT_ERR_INTERNAL;
            }
            else
            {
                localSteamId = identity.GetSteamID64();
                if (expectedSteamId != 0 && localSteamId != expectedSteamId)
                {
                    stage = EGMT_STAGE_LOCAL_IDENTITY;
                    _snprintf_s(detail, sizeof(detail), _TRUNCATE,
                                "runtime identity %llu does not match the expected account %llu",
                                (unsigned long long)localSteamId,
                                (unsigned long long)expectedSteamId);
                    result = EGMT_ERR_IDENTITY_MISMATCH;
                }
            }
        }

        /* Publish the context, then register.  Registration is the last step and the only
         * one that changes process-wide Steam state, so every failure above leaves the
         * process exactly as it was. */
        if (result == EGMT_OK)
        {
            AcquireSRWLockExclusive(&g_contextLock);
            EgmContextClearOpenState(&g_context);

            token = g_nextContextToken++;
            if (token == 0)
                token = g_nextContextToken++;   /* 0 means "no context" everywhere */

            g_context.token = token;
            g_context.api = api;
            g_context.sockets = sockets;
            g_context.utils = utils;
            g_context.deliveryMode = (int32_t)EGMT_CALLBACK_MODE_GAME_STEAMAPI_PUMP;
            g_context.sink.Attach(&g_context, token);
            g_context.open = 1;
            g_context.opening = 0;
            g_context.openedTickMs = GetTickCount64();
            ++g_context.successfulOpens;
            ReleaseSRWLockExclusive(&g_contextLock);

            /* The sink is process-lifetime state; only its attachment changes.  Steam's
             * registry keeps this pointer, which is why the object is never destroyed. */
            api.RegisterCallback(&g_context.sink,
                                 (int)SteamNetConnectionStatusChangedCallback_t::k_iCallback);
            registrationIssued = 1;

            AcquireSRWLockExclusive(&g_contextLock);
            g_context.sinkRegistered = 1;
            ReleaseSRWLockExclusive(&g_contextLock);

            outInfo->contextToken = token;
            outInfo->localSteamId = localSteamId;
            outInfo->callbackDeliveryMode = (int32_t)EGMT_CALLBACK_MODE_GAME_STEAMAPI_PUMP;
            outInfo->callbackRegistrationIssued = registrationIssued;
        }
        else
        {
            /* Release the reservation so a later attempt can try again. */
            AcquireSRWLockExclusive(&g_contextLock);
            g_context.opening = 0;
            ++g_context.failedOpens;
            ReleaseSRWLockExclusive(&g_contextLock);
        }

        outInfo->nativeResult = result;
        outInfo->failureStage = stage;
        if (detail[0])
            EgmCopyText(outInfo->detail, sizeof(outInfo->detail), detail);
        else if (result == EGMT_OK)
            _snprintf_s(outInfo->detail, sizeof(outInfo->detail), _TRUNCATE,
                        "context open: token=%llu steamid=%llu mode=%d sinks=%d",
                        (unsigned long long)token, (unsigned long long)localSteamId,
                        (int)EGMT_CALLBACK_MODE_GAME_STEAMAPI_PUMP, registrationIssued);
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_CloseContext(uint64_t contextToken)
{
    int32_t result = EGMT_OK;

    EGMT_TRY_BEGIN
        if (contextToken == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            EtgSteamApi               api;
            int32_t                   registered = 0;
            ISteamNetworkingSockets*  sockets = NULL;
            EgmTrackedConnection      connections[EGMT_MAX_TRACKED_CONNECTIONS];
            uint32_t                  pollGroups[EGMT_MAX_TRACKED_POLL_GROUPS];
            uint32_t                  listenSockets[EGMT_MAX_TRACKED_LISTEN_SOCKETS];
            int32_t                   connectionCount = 0;
            int32_t                   pollGroupCount = 0;
            int32_t                   listenSocketCount = 0;
            int32_t                   i = 0;

            memset(&api, 0, sizeof(api));

            /* Detach the sink before resource cleanup, retaining the context token until
             * all resources close. Any final queued callbacks are abandoned on success. */
            AcquireSRWLockExclusive(&g_contextLock);
            if (!g_context.open || g_context.token != contextToken)
            {
                ReleaseSRWLockExclusive(&g_contextLock);
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            api = g_context.api;
            registered = g_context.sinkRegistered;
            sockets = g_context.sockets;

            /* Retain the token and interfaces until cleanup succeeds. A failed close
             * must be retryable through this export, without manufacturing a new context. */
            g_context.sinkRegistered = 0;
            ReleaseSRWLockExclusive(&g_contextLock);

            if (registered && api.UnregisterCallback)
                api.UnregisterCallback(&g_context.sink);

            /* A context must not leak native resources even if the caller forgot to close
             * them, so whatever is still tracked is torn down here.  This happens *after*
             * the lock is released and after the sink is unregistered: closing a handle
             * queues a status callback, and the sink needs that lock to see that the
             * cleanup has detached the sink. The retained token permits a failed cleanup
             * to be retried by the same serialized owner. */
            if (sockets)
            {
                connectionCount = EgmSnapshotConnections(connections, EGMT_MAX_TRACKED_CONNECTIONS);
                pollGroupCount = EgmSnapshotPollGroups(pollGroups, EGMT_MAX_TRACKED_POLL_GROUPS);

                for (i = 0; i < connectionCount; ++i)
                {
                    /* Ownership is checked inside: a handle that has been recycled for a
                     * different connection is dropped from the registry, not closed. */
                    if (EgmCloseTrackedConnection(sockets, &connections[i]) != EGMT_OK)
                        result = EGMT_ERR_INTERNAL;
                }
                if (result != EGMT_OK) return result;

                for (i = 0; i < pollGroupCount; ++i)
                {
                    if (sockets->DestroyPollGroup((HSteamNetPollGroup)pollGroups[i]))
                    {
                        EgmUntrackPollGroup(pollGroups[i]);
                        EgmCountBump(&g_messages.pollGroupsClosedByContext, 1);
                    }
                    else result = EGMT_ERR_INTERNAL;
                }

                /* Listeners go last: closing one ungracefully closes the connections
                 * that were accepting on it, and those are already accounted for above. */
                listenSocketCount = EgmSnapshotListenSockets(listenSockets,
                                                             EGMT_MAX_TRACKED_LISTEN_SOCKETS);
                for (i = 0; i < listenSocketCount; ++i)
                {
                    if (sockets->CloseListenSocket((HSteamListenSocket)listenSockets[i]))
                    {
                        EgmUntrackListenSocket(listenSockets[i]);
                        EgmCountBump(&g_messages.listenSocketsClosedByContext, 1);
                    }
                    else result = EGMT_ERR_INTERNAL;
                }
            }
            if (result != EGMT_OK) return result;
            AcquireSRWLockExclusive(&g_contextLock);
            g_context.open = 0;
            g_context.opening = 0;
            g_context.eventsAbandoned += (uint64_t)g_context.queueCount;
            g_context.lastClosedToken = contextToken;
            ++g_context.closedContexts;
            EgmContextClearOpenState(&g_context);
            ReleaseSRWLockExclusive(&g_contextLock);
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_DrainEvents(uint64_t contextToken, EgmNetEvent* outEvents,
                                              int32_t maxEvents, int32_t* outCount)
{
    int32_t result = EGMT_OK;
    int32_t copied = 0;

    EGMT_TRY_BEGIN
        if (!outEvents || !outCount || maxEvents <= 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        *outCount = 0;

        /* Each offered slot declares the size of the caller's own EgmNetEvent.  Checking
         * them up front means a caller compiled against a smaller layout is refused
         * before a single element is written. */
        for (int32_t i = 0; i < maxEvents; ++i)
        {
            if (outEvents[i].structSize < (uint32_t)sizeof(EgmNetEvent))
                return EGMT_ERR_BUFFER_TOO_SMALL;
        }

        AcquireSRWLockExclusive(&g_contextLock);
        if (!g_context.open || g_context.token != contextToken)
        {
            ReleaseSRWLockExclusive(&g_contextLock);
            return EGMT_ERR_CONTEXT_NOT_OPEN;
        }

        while (copied < maxEvents && g_context.queueCount > 0)
        {
            outEvents[copied] = g_context.queue[g_context.queueHead];
            g_context.queueHead = (g_context.queueHead + 1) % EGMT_EVENT_QUEUE_CAPACITY;
            --g_context.queueCount;
            ++copied;
        }
        g_context.eventsDrained += (uint64_t)copied;
        ReleaseSRWLockExclusive(&g_contextLock);

        *outCount = copied;
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetContextStatus(EgmNetContextStatus* outStatus)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outStatus)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outStatus->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetContextStatus))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outStatus, 0, sizeof(EgmNetContextStatus));
        outStatus->structSize = (uint32_t)sizeof(EgmNetContextStatus);
        outStatus->queueCapacity = (int32_t)EGMT_EVENT_QUEUE_CAPACITY;

        AcquireSRWLockExclusive(&g_contextLock);
        outStatus->contextOpen = g_context.open ? 1 : 0;
        outStatus->contextToken = g_context.token;
        outStatus->callbackDeliveryMode = g_context.deliveryMode;
        outStatus->registeredSinks = g_context.sinkRegistered;
        outStatus->queueDepth = g_context.queueCount;
        outStatus->queueHighWater = g_context.queueHighWater;
        outStatus->droppedEvents = (int32_t)g_context.droppedEvents;
        outStatus->eventsEnqueued = g_context.eventsEnqueued;
        outStatus->eventsDrained = g_context.eventsDrained;
        outStatus->lastCallbackTickMs = g_context.lastCallbackTickMs;
        outStatus->contextOpenedTickMs = g_context.openedTickMs;
        outStatus->successfulOpens = g_context.successfulOpens;
        outStatus->failedOpens = g_context.failedOpens;
        outStatus->closedContexts = g_context.closedContexts;
        outStatus->staleCallbackInvocations = g_context.staleCallbackInvocations;
        outStatus->eventsAbandoned = g_context.eventsAbandoned;
        ReleaseSRWLockExclusive(&g_contextLock);

        _snprintf_s(outStatus->detail, sizeof(outStatus->detail), _TRUNCATE,
                    "open=%d token=%llu sinks=%d depth=%d high=%d dropped=%d enq=%llu drained=%llu stale=%llu abandoned=%llu",
                    (int)outStatus->contextOpen, (unsigned long long)outStatus->contextToken,
                    (int)outStatus->registeredSinks, (int)outStatus->queueDepth,
                    (int)outStatus->queueHighWater, (int)outStatus->droppedEvents,
                    (unsigned long long)outStatus->eventsEnqueued,
                    (unsigned long long)outStatus->eventsDrained,
                    (unsigned long long)outStatus->staleCallbackInvocations,
                    (unsigned long long)outStatus->eventsAbandoned);
    EGMT_TRY_END(result)
}

/* Menu and directory calls run on the game thread. Bind the existing runtime once;
 * re-read the game's current user/pipe instead of retaining an interface across sessions. */
static int32_t EgmBorrowGameUtils(ISteamNetworkingUtils*& utils)
{
    HMODULE module = GetModuleHandleW(L"steam_api64.dll");
    if (!module) return EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING;
    static EtgSteamApi api;
    if (api.module != module)
    {
        EtgSteamApi loaded;
        int32_t result = EtgSteamApiLoad(&loaded, NULL);
        if (result != EGMT_OK) return result;
        api = loaded;
    }
    int32_t user, pipe;
    if (!EtgSteamApiLooksInitialised(&api, &user, &pipe))
        return EGMT_ERR_STEAM_RUNTIME_NOT_INITIALIZED;
    utils = (ISteamNetworkingUtils*)EgmRequestInterface(&api, user, pipe, kUtilsVersionRequested);
    return utils ? EGMT_OK : EGMT_ERR_INTERFACE_UNAVAILABLE;
}

EGMT_API int32_t EGMT_CALL EgmNet_WarmRelayAccess(void)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        ISteamNetworkingUtils* utils;
        result = EgmBorrowGameUtils(utils);
        if (result == EGMT_OK) utils->InitRelayNetworkAccess();
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetLocalPingMarker(char* marker, int32_t capacity)
{
    int32_t result;
    EGMT_TRY_BEGIN
        if (!marker || capacity < k_cchMaxSteamNetworkingPingLocationString) return EGMT_ERR_INVALID_ARGUMENT;
        marker[0] = '\0';
        ISteamNetworkingUtils* utils;
        result = EgmBorrowGameUtils(utils);
        if (result != EGMT_OK) return result;
        SteamNetworkPingLocation_t location;
        float age = utils->GetLocalPingLocation(location);
        // Directory display policy: tolerate normal remeasurement, but don't advertise a
        // route sample from before a long idle/network change. SDK supplies age in seconds.
        if (!(age >= 0.0f && age <= 300.0f)) return k_nSteamNetworkingPing_Unknown;
        utils->ConvertPingLocationToString(location, marker, k_cchMaxSteamNetworkingPingLocationString);
        result = (int32_t)strlen(marker);
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_EstimateDirectoryPing(const char* localMarker, const char* remoteMarker)
{
    int32_t result;
    EGMT_TRY_BEGIN
        if (!localMarker || !remoteMarker) return EGMT_ERR_INVALID_ARGUMENT;
        ISteamNetworkingUtils* utils;
        result = EgmBorrowGameUtils(utils);
        if (result != EGMT_OK) return result;
        SteamNetworkPingLocation_t local, remote;
        if (!utils->ParsePingLocationString(localMarker, local) || !utils->ParsePingLocationString(remoteMarker, remote))
            return k_nSteamNetworkingPing_Unknown;
        result = utils->EstimatePingTimeBetweenTwoLocations(local, remote);
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_InitRelay(uint64_t contextToken,
                                            int32_t* outRelayAvailability,
                                            int32_t* outAuthenticationAvailability)
{
    int32_t result = EGMT_OK;

    /* Only the first call in the process issues the warm-up calls: restarting ping
     * measurement or the auth handshake on every bridge reinstall would throw away
     * progress the runtime already made.  Later calls still report the live values. */
    static volatile LONG relayWarmStarted = 0;
    static volatile LONG authenticationWarmStarted = 0;

    if (outRelayAvailability)
        *outRelayAvailability = (int32_t)k_ESteamNetworkingAvailability_NeverTried;
    if (outAuthenticationAvailability)
        *outAuthenticationAvailability = (int32_t)k_ESteamNetworkingAvailability_NeverTried;

    EGMT_TRY_BEGIN
        if (contextToken == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        /* Copy the interface pointers under the lock, then call with the lock released:
         * the status sink takes the same lock, and a warm-up call may deliver callbacks
         * synchronously.  The interfaces themselves belong to the runtime module, which
         * this bridge never unloads, so they stay valid after the context is closed. */
        ISteamNetworkingSockets* sockets = NULL;
        ISteamNetworkingUtils* utils = NULL;
        {
            AcquireSRWLockExclusive(&g_contextLock);
            if (!g_context.open || g_context.token != contextToken)
            {
                ReleaseSRWLockExclusive(&g_contextLock);
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }
            sockets = g_context.sockets;
            utils = g_context.utils;
            ReleaseSRWLockExclusive(&g_contextLock);
        }

        if (!sockets || !utils)
            return EGMT_ERR_INTERNAL;   /* an open context always carries both interfaces */

        if (utils)
        {
            if (InterlockedCompareExchange(&relayWarmStarted, 1, 0) == 0)
                utils->InitRelayNetworkAccess();
            if (outRelayAvailability)
                *outRelayAvailability = (int32_t)utils->GetRelayNetworkStatus(NULL);
        }

        if (sockets)
        {
            if (InterlockedCompareExchange(&authenticationWarmStarted, 1, 0) == 0)
                sockets->InitAuthentication();
            if (outAuthenticationAvailability)
                *outAuthenticationAvailability = (int32_t)sockets->GetAuthenticationStatus(NULL);
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_CreateSocketPair(const EgmNetSocketPairRequest* request,
                                                   EgmNetSocketPairResult* outResult)
{
    int32_t result = EGMT_OK;

    EGMT_TRY_BEGIN
        if (!request || !outResult)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outResult->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetSocketPairResult))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outResult, 0, sizeof(EgmNetSocketPairResult));
        outResult->structSize = (uint32_t)sizeof(EgmNetSocketPairResult);
        outResult->failureStage = EGMT_STAGE_NONE;

        if (request->structSize != (uint32_t)sizeof(EgmNetSocketPairRequest) ||
            request->abiVersion != EGMT_ABI_VERSION)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "socket pair request mismatch: caller structSize=%u abiVersion=%u, native expects %u/%u",
                        (unsigned)request->structSize, (unsigned)request->abiVersion,
                        (unsigned)sizeof(EgmNetSocketPairRequest), (unsigned)EGMT_ABI_VERSION);
            result = EGMT_ERR_ABI_MISMATCH;
        }
        else if (request->laneCount < 0 || request->laneCount > (int32_t)EGMT_MAX_LANES)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "laneCount=%d is outside 0..%d", (int)request->laneCount, (int)EGMT_MAX_LANES);
            result = EGMT_ERR_INVALID_ARGUMENT;
        }

        if (result != EGMT_OK)
            return result;

        {
            ISteamNetworkingSockets* sockets = NULL;
            HSteamNetConnection       connection1 = k_HSteamNetConnection_Invalid;
            HSteamNetConnection       connection2 = k_HSteamNetConnection_Invalid;

            AcquireSRWLockExclusive(&g_contextLock);
            if (g_context.open && g_context.token == request->contextToken)
                sockets = g_context.sockets;
            ReleaseSRWLockExclusive(&g_contextLock);

            if (!sockets)
            {
                outResult->failureStage = EGMT_STAGE_CONNECTION;
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "no open context owns this token");
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            outResult->contextToken = request->contextToken;
            outResult->useNetworkLoopback = request->useNetworkLoopback ? 1 : 0;

            /* NULL identities: the SDK then assigns each endpoint a generic "localhost"
             * identity, which is the documented behaviour for a socket pair.  A real
             * peer identity belongs to the ConnectP2P path, not to this loopback. */
            if (!sockets->CreateSocketPair(&connection1, &connection2,
                                           request->useNetworkLoopback ? true : false,
                                           NULL, NULL))
            {
                outResult->failureStage = EGMT_STAGE_CONNECTION;
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "CreateSocketPair() returned false");
                return EGMT_ERR_INTERNAL;
            }

            outResult->connection1 = connection1;
            outResult->connection2 = connection2;

            /* Registered before they are handed to the caller: an endpoint that is never
             * closed then shows up as a live handle, and CloseContext can tear it down
             * instead of leaking it.  The token is the user data this call is about to
             * write, so the registry entry predicts what the object will carry. */
            if (!EgmTrackConnection(connection1, (uint64_t)request->userData1)
                || !EgmTrackConnection(connection2, (uint64_t)request->userData2))
            {
                outResult->failureStage = EGMT_STAGE_CONNECTION;
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "connection registry is full; refusing the pair rather than "
                            "handing out handles that cannot be accounted for");
                sockets->CloseConnection(connection1, (int)k_ESteamNetConnectionEnd_App_Generic,
                                         "registry-full", false);
                sockets->CloseConnection(connection2, (int)k_ESteamNetConnectionEnd_App_Generic,
                                         "registry-full", false);
                EgmUntrackConnection(connection1);
                EgmUntrackConnection(connection2);
                return EGMT_ERR_INTERNAL;
            }

            /* Both endpoints are Connected as of the return above and the SDK posts no
             * callback for that transition, so the caller reads the pair from here. */

            if (request->userData1 != 0)
            {
                if (sockets->SetConnectionUserData(connection1, request->userData1))
                    ++outResult->userDataApplied;
            }
            else
            {
                ++outResult->userDataApplied;   /* nothing asked for, nothing missing */
            }
            if (request->userData2 != 0)
            {
                if (sockets->SetConnectionUserData(connection2, request->userData2))
                    ++outResult->userDataApplied;
            }
            else
            {
                ++outResult->userDataApplied;
            }
            outResult->userDataApplied = (outResult->userDataApplied == 2) ? 1 : 0;

            if (request->laneCount >= 1)
            {
                /* A single-lane request is legal but pointless; still issued, because the
                 * point of this call is to prove the API works, not to optimise. */
                const int*    priorities = request->lanePriorities;
                const uint16* weights = request->laneWeights;
                int32_t       i = 0;
                int32_t       anyWeight = 0;

                for (i = 0; i < request->laneCount; ++i)
                {
                    if (request->laneWeights[i] != 0)
                        anyWeight = 1;
                }
                if (!anyWeight)
                    weights = NULL;   /* all-zero means "share equally", i.e. no weights */

                EResult lanesResult = sockets->ConfigureConnectionLanes(
                    connection1, request->laneCount, priorities, weights);
                outResult->lanesRequested = request->laneCount;
                outResult->lanesResult = (int32_t)lanesResult;
                outResult->lanesConfigured = (lanesResult == k_EResultOK) ? 1 : 0;
                if (lanesResult != k_EResultOK)
                    outResult->failureStage = EGMT_STAGE_CONNECTION;
            }

            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "pair=%u/%u loopback=%d lanes=%d result=%d userdata=%d",
                        (unsigned)connection1, (unsigned)connection2,
                        (int)outResult->useNetworkLoopback, (int)outResult->lanesRequested,
                        (int)outResult->lanesResult, (int)outResult->userDataApplied);
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetConnectionState(uint64_t contextToken, uint32_t connection,
                                                     EgmNetConnectionState* outState)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outState || connection == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outState->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetConnectionState))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outState, 0, sizeof(EgmNetConnectionState));
        outState->structSize = (uint32_t)sizeof(EgmNetConnectionState);
        outState->contextToken = contextToken;
        outState->connection = connection;

        {
            ISteamNetworkingSockets* sockets = NULL;
            AcquireSRWLockExclusive(&g_contextLock);
            if (g_context.open && g_context.token == contextToken)
                sockets = g_context.sockets;
            ReleaseSRWLockExclusive(&g_contextLock);

            if (!sockets)
            {
                EgmCopyText(outState->detail, sizeof(outState->detail),
                            "no open context owns this token");
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            {
                SteamNetConnectionInfo_t info;
                memset(&info, 0, sizeof(info));
                if (sockets->GetConnectionInfo(connection, &info))
                {
                    outState->exists = 1;
                    outState->state = (int32_t)info.m_eState;
                    outState->endReason = (int32_t)info.m_eEndReason;
                    outState->userData = (uint64_t)info.m_nUserData;
                }
                else
                {
                    /* The runtime no longer knows the handle.  That is a valid answer for
                     * a teardown check, not an error. */
                    outState->exists = 0;
                    outState->state = (int32_t)k_ESteamNetworkingConnectionState_None;
                }
            }

            {
                SteamNetConnectionRealTimeStatus_t status;
                memset(&status, 0, sizeof(status));
                if (sockets->GetConnectionRealTimeStatus(connection, &status, 0, NULL) == k_EResultOK)
                    outState->realtimeStatusOk = 1;
            }

            _snprintf_s(outState->detail, sizeof(outState->detail), _TRUNCATE,
                        "conn=%u exists=%d state=%d end=%d userdata=%llu rt=%d",
                        (unsigned)connection, (int)outState->exists, (int)outState->state,
                        (int)outState->endReason, (unsigned long long)outState->userData,
                        (int)outState->realtimeStatusOk);
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_CloseConnection(uint64_t contextToken, uint32_t connection,
                                                  int32_t endReason, int32_t enableLinger)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (connection == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            ISteamNetworkingSockets* sockets = NULL;
            AcquireSRWLockExclusive(&g_contextLock);
            if (g_context.open && g_context.token == contextToken)
                sockets = g_context.sockets;
            ReleaseSRWLockExclusive(&g_contextLock);

            if (!sockets)
                return EGMT_ERR_CONTEXT_NOT_OPEN;

            /* Verify the handle still names *our* connection before touching it.  A raw
             * handle the runtime has since recycled must not be closed: that would tear
             * down someone else's connection.  The verdicts mirror the checked close path
             * so both agree on what a mismatch/gone handle means, but they are counted
             * separately (`...ByCaller`) because this is a caller-initiated action. */
            {
                uint64_t token = 0;
                int32_t ownership = EgmVerifyConnectionOwnership(sockets, connection, &token);

                if (ownership == EGMT_OWNERSHIP_MISMATCH)
                {
                    EgmCountBump(&g_messages.connectionsMismatchedByCaller, 1);
                    return EGMT_ERR_CONNECTION_MISMATCH;
                }
                if (ownership == EGMT_OWNERSHIP_GONE)
                {
                    /* Already gone: nothing to close.  The stale registration was dropped
                     * by the verification, which is the whole job. */
                    EgmCountBump(&g_messages.connectionsGoneByCaller, 1);
                    return EGMT_OK;
                }
                if (ownership == EGMT_OWNERSHIP_UNVERIFIED)
                {
                    EgmCountBump(&g_messages.connectionsUnverifiedByCaller, 1);
                    return EGMT_ERR_CONNECTION_MISMATCH;
                }
            }

            /* Only verified ownership reaches this point. Closing a connection that already
             * ended is how its handle gets freed; the SDK ignores the reason and linger
             * flag in that case.  A `false` return therefore means the handle was never
             * valid, which is worth reporting. */
            if (!sockets->CloseConnection(connection, (int)endReason, "etgm-bridge",
                                          enableLinger ? true : false))
                return EGMT_ERR_INVALID_ARGUMENT;

            EgmUntrackConnection(connection);
        }
    EGMT_TRY_END(result)
}

/* Release a message the bridge still owns.
 *
 * For a bridge-owned payload the free is performed here rather than left to Release():
 * Release() would call back into EgmFreeOwnedBuffer, and clearing both fields first keeps
 * that from being counted as a double free.  Doing it explicitly also means the outcome
 * does not depend on whether the runtime happens to invoke m_pfnFreeData during Release.
 */
static void EgmReleaseOwnedMessage(SteamNetworkingMessage_t* message)
{
    if (!message)
        return;
    if (message->m_pfnFreeData == EgmFreeOwnedBuffer)
    {
        EgmFreeOwnedBuffer(message);
        message->m_pData = NULL;
        message->m_cbSize = 0;
        message->m_pfnFreeData = NULL;
    }
    message->Release();
}

/* Fill the exported counters directly under the lock.  The bookkeeping struct is far too
 * large to copy onto the stack just to read it. */
static void EgmFillMessageCounters(EgmNetMessageCounters* outCounters)
{
    AcquireSRWLockExclusive(&g_messageLock);
    outCounters->messagesAllocated = g_messages.messagesAllocated;
    outCounters->messagesHandedToRuntime = g_messages.messagesHandedToRuntime;
    outCounters->messagesKeptBack = g_messages.messagesKeptBack;
    outCounters->messagesReleasedByBridge = g_messages.messagesReleasedByBridge;
    outCounters->messagesNotAttempted = g_messages.messagesNotAttempted;
    outCounters->sendBatches = g_messages.sendBatches;
    outCounters->receiveCalls = g_messages.receiveCalls;
    outCounters->messagesReceived = g_messages.messagesReceived;
    outCounters->messagesReleasedAfterReceive = g_messages.messagesReleasedAfterReceive;
    outCounters->bytesReceived = g_messages.bytesReceived;
    outCounters->bytesTruncated = g_messages.bytesTruncated;
    outCounters->freeCallbacksObserved = g_messages.freeCallbacksObserved;
    outCounters->doubleFreeDetected = g_messages.doubleFreeDetected;
    outCounters->foreignFreeCallbacks = g_messages.foreignFreeCallbacks;
    outCounters->liveBuffers = (uint64_t)(g_messages.liveCount < 0 ? 0 : g_messages.liveCount);
    outCounters->pollGroupsCreated = g_messages.pollGroupsCreated;
    outCounters->pollGroupsDestroyed = g_messages.pollGroupsDestroyed;
    outCounters->connectionsClosedByContext = g_messages.connectionsClosedByContext;
    outCounters->pollGroupsClosedByContext = g_messages.pollGroupsClosedByContext;
    outCounters->listenSocketsCreated = g_messages.listenSocketsCreated;
    outCounters->listenSocketsDestroyed = g_messages.listenSocketsDestroyed;
    outCounters->listenSocketsClosedByContext = g_messages.listenSocketsClosedByContext;
    outCounters->liveConnections = (uint64_t)g_trackedConnectionCount;
    outCounters->livePollGroups = (uint64_t)g_trackedPollGroupCount;
    outCounters->liveListenSockets = (uint64_t)g_trackedListenSocketCount;
    ReleaseSRWLockExclusive(&g_messageLock);
}

EGMT_API int32_t EGMT_CALL EgmNet_SendMessages(const EgmNetSendRequest* request,
                                               EgmNetSendResult* outResult)
{
    int32_t result = EGMT_OK;

    EGMT_TRY_BEGIN
        if (!request || !outResult)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outResult->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetSendResult))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        {
            /* The caller's result array and its capacity are inputs, so read them before
             * the output structure is cleared. */
            EgmNetSendResultEntry* entries = outResult->entries;
            int32_t                capacity = outResult->entriesCapacity;

            memset(outResult, 0, sizeof(EgmNetSendResult));
            outResult->structSize = (uint32_t)sizeof(EgmNetSendResult);
            outResult->contextToken = request->contextToken;
            outResult->entries = entries;
            outResult->entriesCapacity = capacity;

            if (request->structSize != (uint32_t)sizeof(EgmNetSendRequest) ||
                request->abiVersion != EGMT_ABI_VERSION)
            {
                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "send request mismatch: caller structSize=%u abiVersion=%u, native expects %u/%u",
                            (unsigned)request->structSize, (unsigned)request->abiVersion,
                            (unsigned)sizeof(EgmNetSendRequest), (unsigned)EGMT_ABI_VERSION);
                return EGMT_ERR_ABI_MISMATCH;
            }
            if (request->entryCount < 0 || request->entryCount > (int32_t)EGMT_MAX_SEND_ENTRIES)
            {
                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "entryCount=%d is outside 0..%d", (int)request->entryCount,
                            (int)EGMT_MAX_SEND_ENTRIES);
                return EGMT_ERR_INVALID_ARGUMENT;
            }
            if (request->entryCount > 0 && !request->entries)
            {
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "entryCount > 0 but entries is NULL");
                return EGMT_ERR_INVALID_ARGUMENT;
            }
            if (request->allocateMode != 0 && request->allocateMode != 1)
            {
                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "allocateMode=%d is neither 0 (runtime buffer) nor 1 (bridge buffer)",
                            (int)request->allocateMode);
                return EGMT_ERR_INVALID_ARGUMENT;
            }
            if (request->entryCount > 0)
            {
                if (!entries || capacity < request->entryCount)
                {
                    _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                                "outResult->entries needs %d slots, caller supplied %d",
                                (int)request->entryCount, (int)capacity);
                    return EGMT_ERR_BUFFER_TOO_SMALL;
                }
                /* A zero structSize means "not initialised yet"; any other value has to
                 * be this build's, or the caller is compiled against another layout. */
                {
                    int32_t i = 0;
                    for (i = 0; i < request->entryCount; ++i)
                    {
                        uint32_t slotSize = entries[i].structSize;
                        if (slotSize != 0 && slotSize != (uint32_t)sizeof(EgmNetSendResultEntry))
                            return EGMT_ERR_ABI_MISMATCH;
                    }
                }
            }

            outResult->entriesOffered = request->entryCount;

            if (request->entryCount == 0)
            {
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "no entries offered");
                return EGMT_OK;
            }

            {
                ISteamNetworkingUtils*  utils = EgmContextUtils(request->contextToken);
                ISteamNetworkingSockets* sockets = EgmContextSockets(request->contextToken);
                SteamNetworkingMessage_t* messages[EGMT_MAX_SEND_ENTRIES];
                int64_t                   numbers[EGMT_MAX_SEND_ENTRIES];
                int32_t                   allocateFailed = 0;
                int32_t                   i = 0;

                if (!utils || !sockets)
                {
                    EgmCopyText(outResult->detail, sizeof(outResult->detail),
                                "no open context owns this token");
                    return EGMT_ERR_CONTEXT_NOT_OPEN;
                }

                for (i = 0; i < request->entryCount; ++i)
                    messages[i] = NULL;

                /* Allocate every message before submitting any.  An allocation failure is
                 * a bridge-local condition, so it fails the whole batch: half a batch
                 * would leave the caller unable to tell a partial send from a full one. */
                for (i = 0; i < request->entryCount; ++i)
                {
                    const EgmNetSendEntry* entry = &request->entries[i];
                    SteamNetworkingMessage_t* message = NULL;

                    if (entry->size < 0)
                    {
                        allocateFailed = 1;
                        break;
                    }
                    if (entry->lane < 0 || entry->lane > 0xffff)
                    {
                        allocateFailed = 1;
                        break;
                    }

                    if (request->allocateMode == 0)
                    {
                        message = utils->AllocateMessage((int)entry->size);
                        if (message)
                            memcpy(message->m_pData, entry->data, (size_t)entry->size);
                    }
                    else
                    {
                        /* Bridge-owned buffer: the runtime calls EgmFreeOwnedBuffer when
                         * it is done, which is what makes "released exactly once" a fact
                         * this module can report rather than assume. */
                        message = utils->AllocateMessage(0);
                        if (message)
                        {
                            void* buffer = (entry->size > 0) ? malloc((size_t)entry->size) : NULL;
                            if (entry->size > 0 && !buffer)
                            {
                                message->Release();
                                message = NULL;
                            }
                            else if (entry->size > 0 && !EgmMessagesTrackBuffer(buffer, entry->tag))
                            {
                                /* Bookkeeping is full: refuse rather than hand out a
                                 * buffer whose release could not be recognised. */
                                message->Release();
                                free(buffer);
                                message = NULL;
                            }
                            else
                            {
                                if (entry->size > 0)
                                    memcpy(buffer, entry->data, (size_t)entry->size);
                                message->m_pData = buffer;
                                message->m_cbSize = (int)entry->size;
                                message->m_pfnFreeData = EgmFreeOwnedBuffer;
                            }
                        }
                    }

                    if (!message)
                    {
                        allocateFailed = 1;
                        break;
                    }

                    /* Only these four fields may be touched (SDK contract): everything
                     * else AllocateMessage set for us. */
                    message->m_conn = entry->connection;
                    message->m_nFlags = entry->flags;
                    message->m_idxLane = (uint16_t)entry->lane;
                    message->m_nUserData = entry->tag;
                    messages[i] = message;
                }

                if (allocateFailed)
                {
                    for (i = 0; i < request->entryCount; ++i)
                        EgmReleaseOwnedMessage(messages[i]);
                    _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                                "message allocation failed at entry %d", (int)i);
                    return EGMT_ERR_INTERNAL;
                }

                /* Ownership gate (plan 4.4, R03/R04): submit the batch only when every
                 * distinct connection it names is still ours.  One recycled handle means the
                 * SDK would deliver our payload on someone else's connection (or act on a
                 * handle that is not ours at all), so nothing is submitted: the messages the
                 * bridge allocated are released here and the batch reports not-attempted.
                 * Handles with no ownership evidence (never registered, or registered with
                 * token 0) and handles the runtime has already dropped are not grounds to
                 * refuse. Missing ownership is also a refusal, never a permission. */
                {
                    uint32_t seen[EGMT_MAX_SEND_ENTRIES];
                    int32_t  seenCount = 0;
                    int32_t  mismatchSeen = 0;
                    uint32_t mismatchHandle = 0;
                    int32_t  j = 0;

                    for (i = 0; i < request->entryCount; ++i)
                    {
                        uint32_t handle = request->entries[i].connection;
                        uint64_t token = 0;
                        int32_t  alreadySeen = 0;

                        for (j = 0; j < seenCount; ++j)
                        {
                            if (seen[j] == handle)
                            {
                                alreadySeen = 1;
                                break;
                            }
                        }
                        if (alreadySeen)
                            continue;
                        if (seenCount < (int32_t)EGMT_MAX_SEND_ENTRIES)
                            seen[seenCount++] = handle;

                        switch (EgmVerifyConnectionOwnership(sockets, handle, &token))
                        {
                        case EGMT_OWNERSHIP_MISMATCH:
                            EgmCountBump(&g_messages.connectionsMismatchedByCaller, 1);
                            if (!mismatchSeen)
                            {
                                mismatchSeen = 1;
                                mismatchHandle = handle;
                            }
                            break;
                        case EGMT_OWNERSHIP_GONE:
                            EgmCountBump(&g_messages.connectionsGoneByCaller, 1);
                            mismatchSeen = 1;
                            mismatchHandle = handle;
                            break;
                        case EGMT_OWNERSHIP_UNVERIFIED:
                            EgmCountBump(&g_messages.connectionsUnverifiedByCaller, 1);
                            mismatchSeen = 1;
                            mismatchHandle = handle;
                            break;
                        default:
                            break;
                        }
                    }

                    if (mismatchSeen)
                    {
                        for (i = 0; i < request->entryCount; ++i)
                        {
                            EgmNetSendResultEntry* slot = &entries[i];
                            memset(slot, 0, sizeof(*slot));
                            slot->structSize = (uint32_t)sizeof(EgmNetSendResultEntry);
                            slot->tag = request->entries[i].tag;
                            slot->allocated = 1;
                            slot->attempted = 0;
                            slot->keptBack = 1;
                            slot->releasedByBridge = 1;
                            EgmReleaseOwnedMessage(messages[i]);
                            ++outResult->keptBack;
                            ++outResult->releasedByBridge;
                            ++outResult->entriesNotAttempted;
                        }
                        outResult->entriesAllocated = request->entryCount;
                        EgmCountBump(&g_messages.messagesAllocated, (uint64_t)request->entryCount);
                        EgmCountBump(&g_messages.messagesKeptBack, (uint64_t)outResult->keptBack);
                        EgmCountBump(&g_messages.messagesReleasedByBridge, (uint64_t)outResult->releasedByBridge);
                        EgmCountBump(&g_messages.messagesNotAttempted, (uint64_t)outResult->entriesNotAttempted);
                        _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                                    "ownership mismatch on connection %u: batch=%d keptBack=%d released=%d mode=%d",
                                    (unsigned)mismatchHandle, (int)request->entryCount,
                                    (int)outResult->keptBack, (int)outResult->releasedByBridge,
                                    (int)request->allocateMode);
                        return EGMT_ERR_CONNECTION_MISMATCH;
                    }
                }

                for (i = 0; i < request->entryCount; ++i)
                    numbers[i] = 0;

                EgmCountBump(&g_messages.sendBatches, 1);
                EgmCountBump(&g_messages.messagesAllocated, (uint64_t)request->entryCount);

                sockets->SendMessages(request->entryCount, messages, numbers,
                                      request->deleteFailedMessages ? true : false);

                /* Ownership, exactly as the SDK documents it:
                 *  - bDeleteFailedMessages = true : the runtime owns every message and
                 *    the array is unchanged.  Nothing here may be released.
                 *  - bDeleteFailedMessages = false: queued entries have been replaced by
                 *    nullptr.  A pointer still in the array is ours to release. */
                for (i = 0; i < request->entryCount; ++i)
                {
                    EgmNetSendResultEntry* slot = &entries[i];
                    memset(slot, 0, sizeof(*slot));
                    slot->structSize = (uint32_t)sizeof(EgmNetSendResultEntry);
                    slot->tag = request->entries[i].tag;
                    slot->messageNumberOrResult = numbers[i];
                    slot->allocated = 1;

                    if (request->deleteFailedMessages)
                    {
                        slot->attempted = 1;
                        slot->queued = (numbers[i] > 0) ? 1 : 0;
                        ++outResult->ownedByRuntime;
                    }
                    else if (messages[i] == NULL)
                    {
                        slot->attempted = 1;
                        slot->queued = 1;
                        ++outResult->ownedByRuntime;
                    }
                    else
                    {
                        /* Failed, or skipped after a same-connection failure. */
                        slot->attempted = (numbers[i] != 0) ? 1 : 0;
                        slot->keptBack = 1;
                        EgmReleaseOwnedMessage(messages[i]);
                        ++outResult->keptBack;
                        ++outResult->releasedByBridge;
                        slot->releasedByBridge = 1;
                    }

                    if (slot->queued)
                        ++outResult->entriesQueued;
                    else if (numbers[i] < 0)
                        ++outResult->entriesFailed;
                    else if (numbers[i] == 0)
                        ++outResult->entriesNotAttempted;
                }

                outResult->entriesAllocated = request->entryCount;
                EgmCountBump(&g_messages.messagesHandedToRuntime, (uint64_t)outResult->ownedByRuntime);
                EgmCountBump(&g_messages.messagesKeptBack, (uint64_t)outResult->keptBack);
                EgmCountBump(&g_messages.messagesReleasedByBridge, (uint64_t)outResult->releasedByBridge);
                EgmCountBump(&g_messages.messagesNotAttempted, (uint64_t)outResult->entriesNotAttempted);

                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "batch=%d queued=%d failed=%d notAttempted=%d runtimeOwned=%d keptBack=%d released=%d mode=%d",
                            (int)request->entryCount, (int)outResult->entriesQueued,
                            (int)outResult->entriesFailed, (int)outResult->entriesNotAttempted,
                            (int)outResult->ownedByRuntime, (int)outResult->keptBack,
                            (int)outResult->releasedByBridge, (int)request->allocateMode);
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_ReceiveMessages(const EgmNetReceiveRequest* request,
                                                  EgmNetReceiveResult* outResult)
{
    int32_t result = EGMT_OK;

    EGMT_TRY_BEGIN
        if (!request || !outResult)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outResult->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetReceiveResult))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outResult, 0, sizeof(EgmNetReceiveResult));
        outResult->structSize = (uint32_t)sizeof(EgmNetReceiveResult);
        outResult->contextToken = request->contextToken;

        if (request->structSize != (uint32_t)sizeof(EgmNetReceiveRequest) ||
            request->abiVersion != EGMT_ABI_VERSION)
        {
            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "receive request mismatch: caller structSize=%u abiVersion=%u, native expects %u/%u",
                        (unsigned)request->structSize, (unsigned)request->abiVersion,
                        (unsigned)sizeof(EgmNetReceiveRequest), (unsigned)EGMT_ABI_VERSION);
            return EGMT_ERR_ABI_MISMATCH;
        }
        if (!request->messages || request->slotCount <= 0 ||
            request->slotCount > (int32_t)EGMT_MAX_RECEIVE_SLOTS)
        {
            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "slotCount=%d is outside 1..%d (messages=%s)",
                        (int)request->slotCount, (int)EGMT_MAX_RECEIVE_SLOTS,
                        request->messages ? "set" : "NULL");
            return EGMT_ERR_INVALID_ARGUMENT;
        }
        if (request->connection == 0 && request->pollGroup == 0)
        {
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "neither a connection nor a poll group was given");
            return EGMT_ERR_INVALID_ARGUMENT;
        }

        outResult->slotsOffered = request->slotCount;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(request->contextToken);
            SteamNetworkingMessage_t* received[EGMT_MAX_RECEIVE_SLOTS];
            int32_t                   count = 0;
            int32_t                   i = 0;

            if (!sockets)
            {
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "no open context owns this token");
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            {
                int32_t j = 0;
                for (j = 0; j < request->slotCount; ++j)
                {
                    /* 0 means "not initialised yet", the same convention the send path
                     * uses; any other value must match this build's layout. */
                    if (request->messages[j].structSize != 0 &&
                        request->messages[j].structSize != (uint32_t)sizeof(EgmNetReceivedMessage))
                        return EGMT_ERR_ABI_MISMATCH;
                    received[j] = NULL;
                }
            }

            EgmCountBump(&g_messages.receiveCalls, 1);

            if (request->pollGroup != 0)
                count = sockets->ReceiveMessagesOnPollGroup((HSteamNetPollGroup)request->pollGroup,
                                                            received, request->slotCount);
            else
                count = sockets->ReceiveMessagesOnConnection((HSteamNetConnection)request->connection,
                                                             received, request->slotCount);

            if (count < 0)
            {
                /* The SDK documents exactly one negative answer: an invalid handle. */
                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "receive refused: %s handle %u is not valid",
                            request->pollGroup ? "poll group" : "connection",
                            (unsigned)(request->pollGroup ? request->pollGroup : request->connection));
                return EGMT_ERR_INVALID_ARGUMENT;
            }

            outResult->messagesReceived = count;

            for (i = 0; i < count; ++i)
            {
                SteamNetworkingMessage_t* message = received[i];
                EgmNetReceivedMessage*    slot = &request->messages[i];
                int64_t                   size = message->m_cbSize;

                slot->connection = (uint32_t)message->m_conn;
                slot->lane = (int32_t)message->m_idxLane;
                slot->flags = message->m_nFlags;
                slot->messageNumber = message->m_nMessageNumber;
                slot->connectionUserData = message->m_nConnUserData;
                slot->timeReceivedUsec = message->m_usecTimeReceived;
                slot->size = size;
                slot->copied = 0;
                slot->truncated = 0;

                if (size > (int64_t)slot->capacity)
                {
                    /* Reported, not partially copied: a half message would be worse than
                     * none, and the slot's buffer is left untouched. */
                    slot->truncated = 1;
                    ++outResult->truncatedCount;
                    outResult->bytesTruncated += (int32_t)size;
                }
                else if (size > 0 && message->m_pData && slot->data)
                {
                    memcpy(slot->data, message->m_pData, (size_t)size);
                    slot->copied = (int32_t)size;
                    outResult->bytesCopied += (int32_t)size;
                }

                /* Released before this call returns: the caller never receives a pointer
                 * it could release a second time (plan 8.1). */
                message->Release();
                ++outResult->messagesReleased;
            }

            EgmCountBump(&g_messages.messagesReceived, (uint64_t)count);
            EgmCountBump(&g_messages.messagesReleasedAfterReceive, (uint64_t)outResult->messagesReleased);
            EgmCountBump(&g_messages.bytesReceived, (uint64_t)outResult->bytesCopied);
            EgmCountBump(&g_messages.bytesTruncated, (uint64_t)outResult->bytesTruncated);

            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "received=%d released=%d bytes=%d truncated=%d source=%s",
                        (int)outResult->messagesReceived, (int)outResult->messagesReleased,
                        (int)outResult->bytesCopied, (int)outResult->truncatedCount,
                        request->pollGroup ? "pollgroup" : "connection");
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_CreatePollGroup(uint64_t contextToken, uint32_t* outPollGroup)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outPollGroup)
            return EGMT_ERR_INVALID_ARGUMENT;

        *outPollGroup = 0;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
            if (!sockets)
                return EGMT_ERR_CONTEXT_NOT_OPEN;

            {
                HSteamNetPollGroup group = sockets->CreatePollGroup();
                if (group == k_HSteamNetPollGroup_Invalid)
                    return EGMT_ERR_INTERNAL;

                /* Tracked before it is handed out, so a destroy that never happens shows
                 * up as a live handle instead of disappearing. */
                if (!EgmTrackPollGroup((uint32_t)group))
                {
                    sockets->DestroyPollGroup(group);
                    return EGMT_ERR_INTERNAL;
                }

                EgmCountBump(&g_messages.pollGroupsCreated, 1);
                *outPollGroup = (uint32_t)group;
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_DestroyPollGroup(uint64_t contextToken, uint32_t pollGroup)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (pollGroup == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
            if (!sockets)
                return EGMT_ERR_CONTEXT_NOT_OPEN;

            if (!sockets->DestroyPollGroup((HSteamNetPollGroup)pollGroup))
                return EGMT_ERR_INVALID_ARGUMENT;

            EgmUntrackPollGroup(pollGroup);
            EgmCountBump(&g_messages.pollGroupsDestroyed, 1);
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_SetConnectionPollGroup(uint64_t contextToken, uint32_t connection,
                                                         uint32_t pollGroup)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (connection == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
            if (!sockets)
                return EGMT_ERR_CONTEXT_NOT_OPEN;

            /* pollGroup 0 removes the connection from whatever group holds it, which is
             * the SDK's documented way of leaving none assigned. */
            if (!sockets->SetConnectionPollGroup((HSteamNetConnection)connection,
                                                 (HSteamNetPollGroup)pollGroup))
                return EGMT_ERR_INVALID_ARGUMENT;
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetConnectionStats(uint64_t contextToken, uint32_t connection,
                                                     EgmNetConnectionStats* outStats)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outStats || connection == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outStats->structSize;
            int32_t  laneCapacity = 0;
            if (callerSize < (uint32_t)sizeof(EgmNetConnectionStats))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;

            laneCapacity = outStats->lanesRequested;
            if (laneCapacity < 0)
                laneCapacity = 0;
            if (laneCapacity > (int32_t)EGMT_MAX_LANES)
                laneCapacity = (int32_t)EGMT_MAX_LANES;

            memset(outStats, 0, sizeof(EgmNetConnectionStats));
            outStats->structSize = (uint32_t)sizeof(EgmNetConnectionStats);
            outStats->contextToken = contextToken;
            outStats->connection = connection;
            outStats->lanesRequested = laneCapacity;

            {
                ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
                if (!sockets)
                {
                    EgmCopyText(outStats->detail, sizeof(outStats->detail),
                                "no open context owns this token");
                    return EGMT_ERR_CONTEXT_NOT_OPEN;
                }

                {
                    SteamNetConnectionInfo_t info;
                    memset(&info, 0, sizeof(info));
                    if (sockets->GetConnectionInfo(connection, &info))
                    {
                        outStats->exists = 1;
                        outStats->state = (int32_t)info.m_eState;
                    }
                    else
                    {
                        outStats->exists = 0;
                        outStats->state = (int32_t)k_ESteamNetworkingConnectionState_None;
                    }
                }

                {
                    SteamNetConnectionRealTimeStatus_t      status;
                    SteamNetConnectionRealTimeLaneStatus_t  lanes[EGMT_MAX_LANES];
                    EResult                                 statusResult;

                    /* pLanes is only legal when nLanes matches the array, and nLanes 0
                     * with pLanes NULL asks for the connection-level numbers alone. */
                    memset(&status, 0, sizeof(status));
                    memset(lanes, 0, sizeof(lanes));

                    statusResult = sockets->GetConnectionRealTimeStatus(
                        connection, &status, laneCapacity, laneCapacity > 0 ? lanes : NULL);

                    if (statusResult == k_EResultOK)
                    {
                        int32_t i = 0;
                        outStats->realtimeOk = 1;
                        outStats->pingMs = status.m_nPing;
                        outStats->qualityLocal = status.m_flConnectionQualityLocal;
                        outStats->qualityRemote = status.m_flConnectionQualityRemote;
                        outStats->outPacketsPerSec = status.m_flOutPacketsPerSec;
                        outStats->outBytesPerSec = status.m_flOutBytesPerSec;
                        outStats->inPacketsPerSec = status.m_flInPacketsPerSec;
                        outStats->inBytesPerSec = status.m_flInBytesPerSec;
                        outStats->sendRateBytesPerSecond = status.m_nSendRateBytesPerSecond;
                        outStats->pendingUnreliable = status.m_cbPendingUnreliable;
                        outStats->pendingReliable = status.m_cbPendingReliable;
                        outStats->sentUnackedReliable = status.m_cbSentUnackedReliable;
                        outStats->maxJitterUsec = status.m_usecMaxJitter;
                        outStats->queueTimeUsec = status.m_usecQueueTime;
                        outStats->lanesReported = laneCapacity;
                        for (i = 0; i < laneCapacity; ++i)
                        {
                            outStats->lanes[i].pendingUnreliable = lanes[i].m_cbPendingUnreliable;
                            outStats->lanes[i].pendingReliable = lanes[i].m_cbPendingReliable;
                            outStats->lanes[i].sentUnackedReliable = lanes[i].m_cbSentUnackedReliable;
                            outStats->lanes[i].queueTimeUsec = lanes[i].m_usecQueueTime;
                        }
                    }
                    else
                    {
                        /* A stale handle answers NoConnection here; that is a valid
                         * reading during teardown, not a failure of this call. */
                        outStats->realtimeOk = 0;
                        outStats->nativeResult = (int32_t)statusResult;
                    }
                }

                _snprintf_s(outStats->detail, sizeof(outStats->detail), _TRUNCATE,
                            "conn=%u exists=%d state=%d rt=%d lanes=%d/%d pendingR=%d sentUnackedR=%d",
                            (unsigned)connection, (int)outStats->exists, (int)outStats->state,
                            (int)outStats->realtimeOk, (int)outStats->lanesReported,
                            (int)outStats->lanesRequested, (int)outStats->pendingReliable,
                            (int)outStats->sentUnackedReliable);
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetMessageCounters(EgmNetMessageCounters* outCounters)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outCounters)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outCounters->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetMessageCounters))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;

            memset(outCounters, 0, sizeof(EgmNetMessageCounters));
            outCounters->structSize = (uint32_t)sizeof(EgmNetMessageCounters);

            EgmFillMessageCounters(outCounters);

            {
                int32_t open = 0;
                AcquireSRWLockExclusive(&g_contextLock);
                open = g_context.open ? 1 : 0;
                ReleaseSRWLockExclusive(&g_contextLock);
                outCounters->contextOpen = open;
            }

            _snprintf_s(outCounters->detail, sizeof(outCounters->detail), _TRUNCATE,
                        "alloc=%llu handed=%llu kept=%llu releasedByBridge=%llu frees=%llu doubleFree=%llu "
                        "foreignFree=%llu liveBuffers=%llu liveConn=%llu liveGroups=%llu",
                        (unsigned long long)outCounters->messagesAllocated,
                        (unsigned long long)outCounters->messagesHandedToRuntime,
                        (unsigned long long)outCounters->messagesKeptBack,
                        (unsigned long long)outCounters->messagesReleasedByBridge,
                        (unsigned long long)outCounters->freeCallbacksObserved,
                        (unsigned long long)outCounters->doubleFreeDetected,
                        (unsigned long long)outCounters->foreignFreeCallbacks,
                        (unsigned long long)outCounters->liveBuffers,
                        (unsigned long long)outCounters->liveConnections,
                        (unsigned long long)outCounters->livePollGroups);
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetConnectionInfo(uint64_t contextToken, uint32_t connection,
                                                    EgmNetConnectionInfo* outInfo)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outInfo || connection == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outInfo->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetConnectionInfo))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outInfo, 0, sizeof(EgmNetConnectionInfo));
        outInfo->structSize = (uint32_t)sizeof(EgmNetConnectionInfo);
        outInfo->contextToken = contextToken;
        outInfo->connection = connection;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
            if (!sockets)
            {
                EgmCopyText(outInfo->detail, sizeof(outInfo->detail),
                            "no open context owns this token");
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            {
                SteamNetConnectionInfo_t info;
                memset(&info, 0, sizeof(info));
                if (!sockets->GetConnectionInfo((HSteamNetConnection)connection, &info))
                {
                    /* Gone is a reading, not an error: a teardown check asks this
                     * question precisely to see the handle disappear. */
                    outInfo->exists = 0;
                    outInfo->state = (int32_t)k_ESteamNetworkingConnectionState_None;
                    EgmCopyText(outInfo->detail, sizeof(outInfo->detail),
                                "runtime no longer knows this handle");
                    return EGMT_OK;
                }

                outInfo->exists = 1;
                outInfo->state = (int32_t)info.m_eState;
                outInfo->endReason = (int32_t)info.m_eEndReason;
                outInfo->connectionUserData = info.m_nUserData;
                outInfo->listenSocket = (uint32_t)info.m_hListenSocket;
                outInfo->remoteIdentityType = (int32_t)info.m_identityRemote.m_eType;
                outInfo->remoteIdentitySize = (int32_t)info.m_identityRemote.m_cbSize;
                outInfo->remoteSteamId = info.m_identityRemote.GetSteamID64();
                outInfo->popRemote = (uint32_t)info.m_idPOPRemote;
                outInfo->popRelay = (uint32_t)info.m_idPOPRelay;
                outInfo->flags = info.m_nFlags;
                outInfo->addressRemotePort = info.m_addrRemote.m_port;
                memcpy(outInfo->addressRemoteIpv6, info.m_addrRemote.m_ipv6, 16);
                EgmFormatAddress(info.m_addrRemote, outInfo->addressRemoteText,
                                 sizeof(outInfo->addressRemoteText));
                EgmCopyText(outInfo->endDebug, sizeof(outInfo->endDebug), info.m_szEndDebug);
                outInfo->endDebugTruncated = EgmTextTruncated(info.m_szEndDebug,
                                                              sizeof(info.m_szEndDebug),
                                                              sizeof(outInfo->endDebug));
                EgmCopyText(outInfo->description, sizeof(outInfo->description),
                            info.m_szConnectionDescription);
            }

            _snprintf_s(outInfo->detail, sizeof(outInfo->detail), _TRUNCATE,
                        "conn=%u exists=%d state=%d remote=%llu type=%d listen=%u "
                        "pop=%u relay=%u flags=%d end=%d",
                        (unsigned)connection, (int)outInfo->exists, (int)outInfo->state,
                        (unsigned long long)outInfo->remoteSteamId,
                        (int)outInfo->remoteIdentityType, (unsigned)outInfo->listenSocket,
                        (unsigned)outInfo->popRemote, (unsigned)outInfo->popRelay,
                        (int)outInfo->flags, (int)outInfo->endReason);
        }
    EGMT_TRY_END(result)
}

static const int kDirectIce = k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Private |
                              k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Public;

static int EgmP2POptions(SteamNetworkingConfigValue_t (&options)[4], int64_t tag,
                         int32_t minRate, int32_t maxRate, bool allowIce)
{
    int n = 0;
    options[n++].SetInt64(k_ESteamNetworkingConfig_ConnectionUserData, tag);
    options[n++].SetInt32(k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable,
                          allowIce ? kDirectIce : k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Disable);
    if (minRate > 0) options[n++].SetInt32(k_ESteamNetworkingConfig_SendRateMin, minRate);
    if (maxRate > 0) options[n++].SetInt32(k_ESteamNetworkingConfig_SendRateMax, maxRate);
    return n;
}

EGMT_API int32_t EGMT_CALL EgmNet_CreateListenSocketP2P(const EgmNetListenRequest* request,
                                                        EgmNetListenResult* outResult)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!request || !outResult)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outResult->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetListenResult))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outResult, 0, sizeof(EgmNetListenResult));
        outResult->structSize = (uint32_t)sizeof(EgmNetListenResult);
        outResult->contextToken = request->contextToken;
        outResult->virtualPort = request->virtualPort;

        if (request->structSize != (uint32_t)sizeof(EgmNetListenRequest))
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "EgmNetListenRequest has a different size in this build");
            return EGMT_ERR_ABI_MISMATCH;
        }
        if (request->abiVersion != EGMT_ABI_VERSION)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "abiVersion does not match this build");
            return EGMT_ERR_ABI_MISMATCH;
        }
        if (request->virtualPort < 0 || request->virtualPort > 0xffff)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "virtualPort=%d is outside 0..65535", (int)request->virtualPort);
            return EGMT_ERR_INVALID_ARGUMENT;
        }

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(request->contextToken);
            if (!sockets)
            {
                outResult->failureStage = EGMT_STAGE_LISTEN_SOCKET;
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "no open context owns this token");
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            {
                /* The listener carries the caller's tag as connection user data, so a
                 * connection accepted from it can be attributed to this listener rather
                 * than to the SDK's default -1 (plan 6.2 / 7.2). */
                SteamNetworkingConfigValue_t options[4];
                // An incoming peer has not been admitted or identified as a friend yet.
                int n = EgmP2POptions(options, request->listenerTag, request->minBytesPerSecond,
                                      request->maxBytesPerSecond, false);
                HSteamListenSocket listener = sockets->CreateListenSocketP2P(request->virtualPort, n, options);
                if (listener == k_HSteamListenSocket_Invalid)
                {
                    outResult->failureStage = EGMT_STAGE_LISTEN_SOCKET;
                    EgmCopyText(outResult->detail, sizeof(outResult->detail),
                                "CreateListenSocketP2P() returned an invalid handle");
                    return EGMT_ERR_INTERNAL;
                }

                /* Registered before it is handed out: a listener the caller forgets then
                 * shows up as a live handle and is torn down by CloseContext. */
                if (!EgmTrackListenSocket((uint32_t)listener))
                {
                    sockets->CloseListenSocket(listener);
                    outResult->failureStage = EGMT_STAGE_LISTEN_SOCKET;
                    EgmCopyText(outResult->detail, sizeof(outResult->detail),
                                "listen socket registry is full; refusing the listener rather "
                                "than handing out a handle that cannot be accounted for");
                    return EGMT_ERR_INTERNAL;
                }

                outResult->listener = (uint32_t)listener;
                outResult->userDataApplied = 1;   /* the option went in with the creation call */
                EgmCountBump(&g_messages.listenSocketsCreated, 1);

                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "listener=%u virtualPort=%d tag=%lld",
                            (unsigned)outResult->listener, (int)outResult->virtualPort,
                            (long long)request->listenerTag);
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_CloseListenSocket(uint64_t contextToken, uint32_t listener)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (listener == 0)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
            if (!sockets)
                return EGMT_ERR_CONTEXT_NOT_OPEN;

            if (!sockets->CloseListenSocket((HSteamListenSocket)listener))
                return EGMT_ERR_INVALID_ARGUMENT;

            EgmUntrackListenSocket(listener);
            EgmCountBump(&g_messages.listenSocketsDestroyed, 1);
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_ConnectP2P(const EgmNetConnectRequest* request,
                                            EgmNetConnectResult* outResult)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!request || !outResult)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outResult->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetConnectResult))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outResult, 0, sizeof(EgmNetConnectResult));
        outResult->structSize = (uint32_t)sizeof(EgmNetConnectResult);
        outResult->contextToken = request->contextToken;
        outResult->lanesRequested = request->lanes.laneCount;

        if (request->structSize != (uint32_t)sizeof(EgmNetConnectRequest))
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "EgmNetConnectRequest has a different size in this build");
            return EGMT_ERR_ABI_MISMATCH;
        }
        if (request->abiVersion != EGMT_ABI_VERSION)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "abiVersion does not match this build");
            return EGMT_ERR_ABI_MISMATCH;
        }
        if (request->remoteSteamId == 0)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "remoteSteamId is 0; a P2P connection needs a SteamID64 to address");
            return EGMT_ERR_INVALID_ARGUMENT;
        }
        if (request->lanes.laneCount < 0 || request->lanes.laneCount > (int32_t)EGMT_MAX_LANES)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "laneCount=%d is outside 0..%d", (int)request->lanes.laneCount,
                        (int)EGMT_MAX_LANES);
            return EGMT_ERR_INVALID_ARGUMENT;
        }

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(request->contextToken);
            if (!sockets)
            {
                outResult->failureStage = EGMT_STAGE_CONNECT;
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "no open context owns this token");
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            {
                SteamNetworkingIdentity remote;
                SteamNetworkingConfigValue_t options[4];
                HSteamNetConnection connection = k_HSteamNetConnection_Invalid;
                EgmLaneConfigOutcome laneOutcome;

                /* Built from the 64-bit id, never from a formatted string: the peer is
                 * addressed by SteamID, and that is the identity the far end will see. */
                remote.Clear();
                remote.SetSteamID64(request->remoteSteamId);

                /* The connection token goes in as creation-time configuration so the very
                 * first status callback carries it; a notification that races this call
                 * can then still be attributed (plan 7.2). */
                int n = EgmP2POptions(options, request->connectionTag, request->minBytesPerSecond,
                                      request->maxBytesPerSecond, request->allowIce == 1);
                connection = sockets->ConnectP2P(remote, request->virtualPort, n, options);
                if (connection == k_HSteamNetConnection_Invalid)
                {
                    outResult->failureStage = EGMT_STAGE_CONNECT;
                    EgmCopyText(outResult->detail, sizeof(outResult->detail),
                                "ConnectP2P() returned an invalid handle");
                    return EGMT_ERR_INTERNAL;
                }

                if (!EgmTrackConnection((uint32_t)connection, (uint64_t)request->connectionTag))
                {
                    sockets->CloseConnection(connection, (int)k_ESteamNetConnectionEnd_App_Generic,
                                             "registry-full", false);
                    outResult->failureStage = EGMT_STAGE_CONNECT;
                    EgmCopyText(outResult->detail, sizeof(outResult->detail),
                                "connection registry is full; refusing the connection rather "
                                "than handing out a handle that cannot be accounted for");
                    return EGMT_ERR_INTERNAL;
                }

                outResult->connection = (uint32_t)connection;
                outResult->userDataApplied = (request->connectionTag != 0) ? 1 : 0;

                EgmConfigureConnection(sockets, connection, &request->lanes, &laneOutcome);
                outResult->lanesConfigured = laneOutcome.lanesConfigured;
                outResult->lanesResult = laneOutcome.lanesResult;
                outResult->assignedToPollGroup = laneOutcome.assignedToPollGroup;

                if ((request->lanes.laneCount > 0 && !laneOutcome.lanesConfigured) ||
                    (request->lanes.pollGroup != 0 && !laneOutcome.assignedToPollGroup))
                {
                    /* A handle that is not configured as asked for must not be reported as
                     * success: the caller would send on lanes that do not exist or read
                     * from a poll group it is not in. */
                    sockets->CloseConnection(connection, (int)k_ESteamNetConnectionEnd_App_Generic,
                                             "lane-or-poll-group-failed", false);
                    EgmUntrackConnection((uint32_t)connection);
                    outResult->connection = 0;
                    outResult->failureStage = EGMT_STAGE_CONNECT;
                    _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                                "connection closed again: lanesConfigured=%d lanesResult=%d "
                                "pollGroup=%d assigned=%d",
                                (int)laneOutcome.lanesConfigured, (int)laneOutcome.lanesResult,
                                (int)request->lanes.pollGroup,
                                (int)laneOutcome.assignedToPollGroup);
                    return EGMT_ERR_INTERNAL;
                }

                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "conn=%u remote=%llu vport=%d lanes=%d/%d pollGroup=%d assigned=%d",
                            (unsigned)outResult->connection,
                            (unsigned long long)request->remoteSteamId,
                            (int)request->virtualPort, (int)outResult->lanesConfigured,
                            (int)request->lanes.laneCount, (int)request->lanes.pollGroup,
                            (int)outResult->assignedToPollGroup);
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_AcceptConnection(const EgmNetAcceptRequest* request,
                                                   EgmNetAcceptResult* outResult)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!request || !outResult)
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            uint32_t callerSize = outResult->structSize;
            if (callerSize < (uint32_t)sizeof(EgmNetAcceptResult))
                return (callerSize < 8) ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_BUFFER_TOO_SMALL;
        }

        memset(outResult, 0, sizeof(EgmNetAcceptResult));
        outResult->structSize = (uint32_t)sizeof(EgmNetAcceptResult);
        outResult->contextToken = request->contextToken;
        outResult->connection = request->connection;

        if (request->structSize != (uint32_t)sizeof(EgmNetAcceptRequest))
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "EgmNetAcceptRequest has a different size in this build");
            return EGMT_ERR_ABI_MISMATCH;
        }
        if (request->abiVersion != EGMT_ABI_VERSION)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "abiVersion does not match this build");
            return EGMT_ERR_ABI_MISMATCH;
        }
        if (request->connection == 0)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            EgmCopyText(outResult->detail, sizeof(outResult->detail),
                        "connection is 0");
            return EGMT_ERR_INVALID_ARGUMENT;
        }
        if (request->lanes.laneCount < 0 || request->lanes.laneCount > (int32_t)EGMT_MAX_LANES)
        {
            outResult->failureStage = EGMT_STAGE_ARGUMENTS;
            _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                        "laneCount=%d is outside 0..%d", (int)request->lanes.laneCount,
                        (int)EGMT_MAX_LANES);
            return EGMT_ERR_INVALID_ARGUMENT;
        }

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(request->contextToken);
            if (!sockets)
            {
                outResult->failureStage = EGMT_STAGE_ACCEPT;
                EgmCopyText(outResult->detail, sizeof(outResult->detail),
                            "no open context owns this token");
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            }

            {
                EgmLaneConfigOutcome laneOutcome;
                uint64_t acceptToken = 0;
                if (request->allowIce == 1)
                {
                    // The listener disabled ICE. Override it only on the admitted friend's
                    // connection, while still Connecting and before accepting (Sockets013).
                    if (EgmVerifyConnectionOwnership(sockets, request->connection, &acceptToken) != EGMT_OWNERSHIP_OWNED ||
                        acceptToken != request->expectedToken)
                        return EGMT_ERR_CONNECTION_MISMATCH;
                    ISteamNetworkingUtils* utils = EgmContextUtils(request->contextToken);
                    if (!utils || !utils->SetConnectionConfigValueInt32(request->connection,
                            k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable, kDirectIce))
                    {
                        outResult->failureStage = EGMT_STAGE_ACCEPT;
                        EgmCopyText(outResult->detail, sizeof(outResult->detail), "ICE option refused before AcceptConnection");
                        return EGMT_ERR_INTERNAL;
                    }
                }
                EResult acceptResult = sockets->AcceptConnection((HSteamNetConnection)request->connection);

                outResult->acceptResult = (int32_t)acceptResult;
                outResult->accepted = (acceptResult == k_EResultOK) ? 1 : 0;

                if (acceptResult != k_EResultOK)
                {
                    /* InvalidState is the expected answer when the peer vanished between
                     * the callback being queued and this call; it is reported as-is so the
                     * caller can tell it apart from a malformed handle. */
                    outResult->failureStage = EGMT_STAGE_ACCEPT;
                    _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                                "AcceptConnection() returned k_EResult %d",
                                (int)acceptResult);
                    return (acceptResult == k_EResultInvalidParam)
                               ? EGMT_ERR_INVALID_ARGUMENT : EGMT_ERR_INTERNAL;
                }

                /* Accept is what tells the far end it was heard, so the connection is
                 * already registered by the time that answer is on the wire; a registry
                 * that refuses it must close the connection rather than leave it
                 * unaccounted for.  The ownership token is the one already written onto
                 * the object (Claim writes it before Accept can be called, so the same
                 * handle carries it here); if the read fails or yields 0 the entry is
                 * registered without evidence, exactly as the legacy path did. */
                acceptToken = 0;
                {
                    SteamNetConnectionInfo_t acceptInfo;
                    memset(&acceptInfo, 0, sizeof(acceptInfo));
                    if (sockets->GetConnectionInfo((HSteamNetConnection)request->connection,
                                                   &acceptInfo))
                        acceptToken = (uint64_t)acceptInfo.m_nUserData;
                }
                if (!EgmTrackConnection(request->connection, acceptToken))
                {
                    sockets->CloseConnection((HSteamNetConnection)request->connection,
                                             (int)k_ESteamNetConnectionEnd_App_Generic,
                                             "registry-full", false);
                    outResult->failureStage = EGMT_STAGE_ACCEPT;
                    EgmCopyText(outResult->detail, sizeof(outResult->detail),
                                "connection registry is full; closed the accepted connection "
                                "rather than leaving it unaccounted for");
                    return EGMT_ERR_INTERNAL;
                }

                EgmConfigureConnection(sockets, (HSteamNetConnection)request->connection,
                                       &request->lanes, &laneOutcome);
                outResult->lanesConfigured = laneOutcome.lanesConfigured;
                outResult->lanesResult = laneOutcome.lanesResult;
                outResult->assignedToPollGroup = laneOutcome.assignedToPollGroup;

                if ((request->lanes.laneCount > 0 && !laneOutcome.lanesConfigured) ||
                    (request->lanes.pollGroup != 0 && !laneOutcome.assignedToPollGroup))
                {
                    sockets->CloseConnection((HSteamNetConnection)request->connection,
                                             (int)k_ESteamNetConnectionEnd_App_Generic,
                                             "lane-or-poll-group-failed", false);
                    EgmUntrackConnection(request->connection);
                    outResult->failureStage = EGMT_STAGE_ACCEPT;
                    _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                                "accepted connection closed again: lanesConfigured=%d "
                                "lanesResult=%d pollGroup=%d assigned=%d",
                                (int)laneOutcome.lanesConfigured, (int)laneOutcome.lanesResult,
                                (int)request->lanes.pollGroup,
                                (int)laneOutcome.assignedToPollGroup);
                    return EGMT_ERR_INTERNAL;
                }

                _snprintf_s(outResult->detail, sizeof(outResult->detail), _TRUNCATE,
                            "conn=%u accept=%d lanes=%d/%d pollGroup=%d assigned=%d",
                            (unsigned)request->connection, (int)outResult->acceptResult,
                            (int)outResult->lanesConfigured, (int)request->lanes.laneCount,
                            (int)request->lanes.pollGroup, (int)outResult->assignedToPollGroup);
            }
        }
    EGMT_TRY_END(result)
}

/* --------------------------------------------------------- connection tokens (ABI v4) */

EGMT_API int32_t EGMT_CALL EgmNet_AllocateConnectionToken(uint64_t contextToken,
                                                          uint64_t* outToken)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outToken)
            return EGMT_ERR_INVALID_ARGUMENT;
        *outToken = 0;
        if (!EgmContextSockets(contextToken))
            return EGMT_ERR_CONTEXT_NOT_OPEN;
        return EgmAllocateConnectionTokenValue(outToken);
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_ClaimIncomingConnection(uint64_t contextToken,
                                                          uint32_t connection, uint32_t listener,
                                                          int64_t expectedListenerTag,
                                                          uint64_t expectedSteamId,
                                                          uint64_t* outToken)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outToken || !connection || !listener
            || expectedListenerTag >= -1 || !expectedSteamId)
            return EGMT_ERR_INVALID_ARGUMENT;
        *outToken = 0;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
            if (!sockets)
                return EGMT_ERR_CONTEXT_NOT_OPEN;

            {
                SteamNetConnectionInfo_t info;
                memset(&info, 0, sizeof(info));

                /* Verify the handle is the object the caller thinks it is *before*
                 * touching it: listener, listener tag, peer SteamID and the pre-accept
                 * states must all agree, or the raw handle may belong to someone else. */
                if (!sockets->GetConnectionInfo(connection, &info))
                    return EGMT_ERR_CONNECTION_MISMATCH;
                if (info.m_hListenSocket != listener
                    || info.m_nUserData != expectedListenerTag
                    || info.m_identityRemote.m_eType != k_ESteamNetworkingIdentityType_SteamID
                    || info.m_identityRemote.GetSteamID64() != expectedSteamId
                    || (info.m_eState != k_ESteamNetworkingConnectionState_Connecting
                        && info.m_eState != k_ESteamNetworkingConnectionState_FindingRoute))
                    return EGMT_ERR_CONNECTION_MISMATCH;
            }

            {
                uint64_t token = 0;
                int32_t rc = EgmAllocateConnectionTokenValue(&token);
                if (rc != EGMT_OK)
                    return rc;

                /* The token becomes the connection's user data, which is what
                 * EgmNet_CloseConnectionChecked later compares against.  A rejected write
                 * means the handle changed under us; refuse rather than bind a token to a
                 * connection we can no longer identify. */
                if (!sockets->SetConnectionUserData(connection, (int64_t)token))
                    return EGMT_ERR_CONNECTION_MISMATCH;

                if (!EgmTrackConnection(connection, token))
                {
                    /* Registration failed, but ownership *is* established by this point
                     * (listener, tag and peer all matched), so closing the handle here is
                     * closing our own connection, not an unproven raw handle. */
                    sockets->CloseConnection(connection,
                                             (int)k_ESteamNetConnectionEnd_App_Generic,
                                             "registry-full", false);
                    return EGMT_ERR_INTERNAL;
                }

                *outToken = token;
                return EGMT_OK;
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_CloseConnectionChecked(uint64_t contextToken,
                                                         uint32_t connection,
                                                         uint64_t expectedToken,
                                                         int32_t endReason, int32_t enableLinger)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!connection || !expectedToken || expectedToken > UINT64_C(0x7ffffffffffffffe))
            return EGMT_ERR_INVALID_ARGUMENT;

        {
            ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
            if (!sockets)
                return EGMT_ERR_CONTEXT_NOT_OPEN;

            {
                SteamNetConnectionInfo_t info;
                memset(&info, 0, sizeof(info));

                if (!sockets->GetConnectionInfo(connection, &info))
                {
                    /* Already gone: nothing to close and nothing to fix.  Dropping the
                     * registry entry keeps a stale handle from lingering there. */
                    EgmUntrackConnection(connection);
                    return EGMT_OK;
                }

                if (info.m_nUserData != (int64_t)expectedToken)
                {
                    /* The handle no longer carries our token, so it may already have been
                     * recycled for a different connection.  Only retire *our* registration
                     * (a reset token, or the exact expected token); never close the object,
                     * because it is not provably ours.  A registration that has since been
                     * re-owned by a newer token is left alone. */
                    EgmUntrackConnectionIfOwned(connection, expectedToken);
                    return EGMT_ERR_CONNECTION_MISMATCH;
                }

                if (!sockets->CloseConnection(connection, (int)endReason, "etgm-bridge",
                                              enableLinger != 0))
                    return EGMT_ERR_INTERNAL;

                EgmUntrackConnection(connection);
                return EGMT_OK;
            }
        }
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_FlushMessagesOnConnection(uint64_t contextToken, uint32_t connection,
                                                            uint64_t expectedToken, int32_t* outSdkResult)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outSdkResult) return EGMT_ERR_INVALID_ARGUMENT;
        *outSdkResult = 0;
        ISteamNetworkingSockets* sockets = EgmContextSockets(contextToken);
        if (!sockets) return EGMT_ERR_CONTEXT_NOT_OPEN;
        uint64_t token = 0;
        ESteamNetworkingConnectionState state;
        if (EgmVerifyConnectionOwnership(sockets, connection, &token, &state) != EGMT_OWNERSHIP_OWNED ||
            token != expectedToken) return EGMT_ERR_CONNECTION_MISMATCH;
        if (state == k_ESteamNetworkingConnectionState_Connected)
            *outSdkResult = (int32_t)sockets->FlushMessagesOnConnection(connection);
    EGMT_TRY_END(result)
}

EGMT_API int32_t EGMT_CALL EgmNet_GetLocalTimestamp(uint64_t contextToken, int64_t* outUsec)
{
    int32_t result = EGMT_OK;
    EGMT_TRY_BEGIN
        if (!outUsec)
            return EGMT_ERR_INVALID_ARGUMENT;
        *outUsec = 0;

        {
            /* A successful open always carries both interfaces, so a token that resolves
             * to neither is simply stale; the (unreachable in practice) case of a context
             * without the utils interface is still reported as such rather than as a
             * closed context. */
            ISteamNetworkingUtils* utils = NULL;

            if (!EgmContextSockets(contextToken))
                return EGMT_ERR_CONTEXT_NOT_OPEN;
            utils = EgmContextUtils(contextToken);
            if (!utils)
                return EGMT_ERR_INTERFACE_UNAVAILABLE;

            *outUsec = (int64_t)utils->GetLocalTimestamp();
            return EGMT_OK;
        }
    EGMT_TRY_END(result)
}

} /* extern "C" */

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH)
    {
        /* No per-thread work, and nothing may be registered on unload: Steam callbacks
         * may still reference code in this module after the mod shuts down, which is why
         * the managed loader keeps this DLL resident for the life of the process. */
        DisableThreadLibraryCalls(module);
    }
    return TRUE;
}
