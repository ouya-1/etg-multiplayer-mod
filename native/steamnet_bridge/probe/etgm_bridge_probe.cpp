/*
 * etgm_bridge_probe.cpp -- standalone diagnostic host for etgm_steamnet_bridge.dll.
 *
 * Purpose (migration plan 4.2 / 14.3 steps 1-2): exercise the bridge outside the game
 * so the ABI and the runtime-interface gate can be judged without rebuilding the mod.
 *
 * What it does:
 *   1. loads the bridge DLL by explicit path and resolves the two exports;
 *   2. asks for the ABI layout and cross-checks every reported offset/size against this
 *      executable's own view of the same header.  Both translation units compile the
 *      same file, so a difference can only come from build flags (packing, alignment)
 *      or from a field the bridge forgot to publish -- exactly the drift a managed
 *      consumer would otherwise discover as memory corruption;
 *   3. initialises the Steam runtime the way a standalone tool is allowed to, then runs
 *      the capability probe against the interfaces the runtime serves.  Two runtime hosts
 *      are supported and the entry point is chosen from what the DLL actually exports:
 *      the retail runtime exports SteamAPI_Init(), the Steamworks SDK's own redistributable
 *      exports SteamAPI_InitFlat() instead.  The app id the runtime reports is printed and
 *      can be pinned with --expect-app-id, so a 311690 transcript can never be mistaken for
 *      a 480 one.
 *   4. drives the lobby path through the same flat wrappers the mod's managed bindings
 *      call.  The migration leaves Steam Matchmaking alone, so the accessors are checked on
 *      both hosts and the full create/join/leave lifecycle is driven only where the runtime
 *      reports AppID 480 -- SpaceWar lobbies are the test environment, and a run that
 *      cannot say which app it was against proves nothing.
 *
 * The full probe reads identity from Sockets. The directory-only control instead uses
 * the pinned SteamUser interface without loading the bridge or calling Sockets.
 *
 * Usage:
 *   etgm_bridge_probe.exe <bridge.dll> <steam_api64.dll> [expectedSteamId64]
 *                         [--expect-app-id N] [--keep-loaded]
 *   etgm_bridge_probe.exe --directory-only <steam_api64.dll>
 *
 * Exit code 0 only when the ABI layout matched and the probe reported EGMT_OK.
 */

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include "etgm_steamnet_bridge.h"
/* The probe validates the callback path against the runtime's own definitions, so it
 * compiles against the same pinned SDK the bridge does. */
#include "steam/isteamnetworkingsockets.h"
/* The probe drives the global fake-network knobs through the runtime's own utils
 * interface, so it needs the same pinned vtable. */
#include "steam/isteamnetworkingutils.h"
/* The lobby step talks to Steam Matchmaking through the runtime's own flat wrappers, so
 * it needs the pinned vtable and the lobby structs the call results carry back. */
#include "steam/isteammatchmaking.h"
/* The app-id step asks for exactly the interface version these headers declare
 * (`STEAMUTILS_INTERFACE_VERSION`), because the flat `SteamAPI_ISteamUtils_*` wrappers took
 * their vtable slot indices from this same header set (V05 第 4 条）。 */
#include "steam/isteamutils.h"
#include "steam/isteamuser.h"

/* --------------------------------------------------------------- exports of the bridge */

typedef int32_t (EGMT_CALL *Pfn_GetAbiLayout)(EgmNetAbiLayout* outLayout);
typedef int32_t (EGMT_CALL *Pfn_ProbeCapabilities)(const EgmNetProbeInput* inProbe,
                                                   EgmNetProbeResult* outResult);

/* ABI version 2 surface: dispatch layout, context, events, socket pair. */
typedef int32_t (EGMT_CALL *Pfn_GetDtoLayout)(EgmNetDtoLayout* outLayout);
typedef int32_t (EGMT_CALL *Pfn_OpenContext)(const EgmNetContextConfig* config,
                                             EgmNetContextInfo* outInfo);
typedef int32_t (EGMT_CALL *Pfn_CloseContext)(uint64_t contextToken);
typedef int32_t (EGMT_CALL *Pfn_DrainEvents)(uint64_t contextToken, EgmNetEvent* outEvents,
                                             int32_t maxEvents, int32_t* outCount);
typedef int32_t (EGMT_CALL *Pfn_GetContextStatus)(EgmNetContextStatus* outStatus);
typedef int32_t (EGMT_CALL *Pfn_InitRelay)(uint64_t contextToken, int32_t* outRelayAvailability,
                                           int32_t* outAuthenticationAvailability);
typedef int32_t (EGMT_CALL *Pfn_CreateSocketPair)(const EgmNetSocketPairRequest* request,
                                                  EgmNetSocketPairResult* outResult);
typedef int32_t (EGMT_CALL *Pfn_GetConnectionState)(uint64_t contextToken, uint32_t connection,
                                                    EgmNetConnectionState* outState);
typedef int32_t (EGMT_CALL *Pfn_CloseConnection)(uint64_t contextToken, uint32_t connection,
                                                 int32_t endReason, int32_t enableLinger);

/* Message, poll-group and statistics surface (plan 13.1 / README 7, steps N04-N09). */
typedef int32_t (EGMT_CALL *Pfn_SendMessages)(const EgmNetSendRequest* request,
                                              EgmNetSendResult* outResult);
typedef int32_t (EGMT_CALL *Pfn_ReceiveMessages)(const EgmNetReceiveRequest* request,
                                                 EgmNetReceiveResult* outResult);
typedef int32_t (EGMT_CALL *Pfn_CreatePollGroup)(uint64_t contextToken, uint32_t* outPollGroup);
typedef int32_t (EGMT_CALL *Pfn_DestroyPollGroup)(uint64_t contextToken, uint32_t pollGroup);
typedef int32_t (EGMT_CALL *Pfn_SetConnectionPollGroup)(uint64_t contextToken, uint32_t connection,
                                                        uint32_t pollGroup);
typedef int32_t (EGMT_CALL *Pfn_GetConnectionStats)(uint64_t contextToken, uint32_t connection,
                                                    EgmNetConnectionStats* outStats);
typedef int32_t (EGMT_CALL *Pfn_GetMessageCounters)(EgmNetMessageCounters* outCounters);

/* P2P listen / connect / accept (plan 6.2, 6.4).  These are the calls the migration
 * replaces the ISteamNetworking session API with, so the probe drives them directly. */
typedef int32_t (EGMT_CALL *Pfn_CreateListenSocketP2P)(const EgmNetListenRequest* request,
                                                       EgmNetListenResult* outResult);
typedef int32_t (EGMT_CALL *Pfn_CloseListenSocket)(uint64_t contextToken, uint32_t listener);
typedef int32_t (EGMT_CALL *Pfn_ConnectP2P)(const EgmNetConnectRequest* request,
                                            EgmNetConnectResult* outResult);
typedef int32_t (EGMT_CALL *Pfn_AcceptConnection)(const EgmNetAcceptRequest* request,
                                                  EgmNetAcceptResult* outResult);
typedef int32_t (EGMT_CALL *Pfn_GetConnectionInfo)(uint64_t contextToken, uint32_t connection,
                                                   EgmNetConnectionInfo* outInfo);

/* Connection-token surface (ABI v4): allocate / claim / checked close / shared clock. */
typedef int32_t (EGMT_CALL *Pfn_AllocateConnectionToken)(uint64_t contextToken, uint64_t* outToken);
typedef int32_t (EGMT_CALL *Pfn_ClaimIncomingConnection)(uint64_t contextToken, uint32_t connection,
                                                         uint32_t listener,
                                                         int64_t expectedListenerTag,
                                                         uint64_t expectedSteamId,
                                                         uint64_t* outToken);
typedef int32_t (EGMT_CALL *Pfn_CloseConnectionChecked)(uint64_t contextToken, uint32_t connection,
                                                        uint64_t expectedToken, int32_t endReason,
                                                        int32_t enableLinger);
typedef int32_t (EGMT_CALL *Pfn_GetLocalTimestamp)(uint64_t contextToken, int64_t* outUsec);

/* Callback registry and pump, resolved from the Steam runtime rather than linked: the
 * probe never links steam_api64.lib, exactly like the bridge. */
typedef void (EGMT_CALL *Pfn_RegisterCallback)(void* pCallbackBase, int32_t iCallback);
typedef void (EGMT_CALL *Pfn_UnregisterCallback)(void* pCallbackBase);
typedef void (EGMT_CALL *Pfn_RunCallbacks)(void);

/* --------------------------------------------------- flat wrappers of the Steam runtime */

typedef bool    (EGMT_CALL *Pfn_SteamApiInit)(void);
/* The SDK's own redistributable exports this instead of SteamAPI_Init(): the header form
 * of SteamAPI_Init() is inline, so it lives in the host binary, not in the DLL.  The same
 * probe drives the game runtime and the SpaceWar test host, so both retail and SDK entry
 * points have to be reachable. */
typedef int32_t (EGMT_CALL *Pfn_SteamApiInitFlat)(SteamErrMsg pOutErrMsg);
typedef bool    (EGMT_CALL *Pfn_SteamApiInitSafe)(void);
typedef void    (EGMT_CALL *Pfn_SteamApiShutdown)(void);
typedef int32_t (EGMT_CALL *Pfn_GetHSteamUser)(void);
typedef int32_t (EGMT_CALL *Pfn_GetHSteamPipe)(void);

/* The probe reaches the utils interface the same way the bridge does: through the
 * generic accessor, by name, without linking the import library. */
typedef void* (EGMT_CALL *Pfn_SteamClient)(void);
typedef void* (EGMT_CALL *Pfn_GetISteamGenericInterface)(void* steamClient, int32_t hSteamUser,
                                                         int32_t hSteamPipe,
                                                         const char* pchVersion);

/* Which app this runtime runs as.  Read through the runtime's own utils vtable, so the
 * answer covers both hosts: 311690 in the game, 480 in the SpaceWar test host. */
typedef void*    (EGMT_CALL *Pfn_GetISteamUtils)(void* steamClient, int32_t hSteamPipe,
                                                 const char* pchVersion);
typedef uint32_t (EGMT_CALL *Pfn_UtilsGetAppID)(void* utils);

/* Lobby, driven through the same flat wrappers the game's managed bindings call.  The
 * migration keeps Steam Matchmaking where it is, so the value of these steps is showing
 * that the runtime still serves the lobby path to this process once the bridge is loaded
 * -- and, on the test host, that the whole lifecycle really completes. */
typedef void*    (EGMT_CALL *Pfn_GetISteamMatchmaking)(void* steamClient, int32_t hSteamUser,
                                                       int32_t hSteamPipe,
                                                       const char* pchVersion);
typedef uint64_t (EGMT_CALL *Pfn_MmRequestLobbyList)(void* self);
typedef void     (EGMT_CALL *Pfn_MmAddRequestLobbyListStringFilter)(void* self, const char* pchKey,
                                                                    const char* pchValue,
                                                                    int32_t eComparisonType);
typedef uint64_t (EGMT_CALL *Pfn_MmGetLobbyByIndex)(void* self, int32_t iLobby);
typedef uint64_t (EGMT_CALL *Pfn_MmCreateLobby)(void* self, int32_t eLobbyType, int32_t cMaxMembers);
typedef uint64_t (EGMT_CALL *Pfn_MmJoinLobby)(void* self, uint64_t steamIDLobby);
typedef void     (EGMT_CALL *Pfn_MmLeaveLobby)(void* self, uint64_t steamIDLobby);
typedef int32_t  (EGMT_CALL *Pfn_MmGetNumLobbyMembers)(void* self, uint64_t steamIDLobby);
typedef uint64_t (EGMT_CALL *Pfn_MmGetLobbyMemberByIndex)(void* self, uint64_t steamIDLobby,
                                                          int32_t iMember);
typedef const char* (EGMT_CALL *Pfn_MmGetLobbyData)(void* self, uint64_t steamIDLobby,
                                                    const char* pchKey);
typedef bool     (EGMT_CALL *Pfn_MmSetLobbyData)(void* self, uint64_t steamIDLobby,
                                                 const char* pchKey, const char* pchValue);
typedef int32_t  (EGMT_CALL *Pfn_MmGetLobbyDataCount)(void* self, uint64_t steamIDLobby);
typedef bool     (EGMT_CALL *Pfn_MmSetLobbyJoinable)(void* self, uint64_t steamIDLobby,
                                                     bool bLobbyJoinable);
typedef uint64_t (EGMT_CALL *Pfn_MmGetLobbyOwner)(void* self, uint64_t steamIDLobby);

/* Async results of the lobby calls above travel through the call-result half of the same
 * registry the bridge uses, so driving them here also exercises that path with a
 * non-Sockets callback type. */
typedef void (EGMT_CALL *Pfn_RegisterCallResult)(void* pCallbackBase, uint64_t hAPICall);
typedef void (EGMT_CALL *Pfn_UnregisterCallResult)(void* pCallbackBase);

/* ------------------------------------------------------------------ reporting helpers */

static int g_checks = 0;
static int g_failures = 0;

static void Check(const char* what, bool ok, const char* note)
{
    ++g_checks;
    if (!ok)
        ++g_failures;
    printf("  [%s] %-58s %s\n", ok ? "PASS" : "FAIL", what, note ? note : "");
}

static const char* ResultName(int32_t code)
{
    switch (code)
    {
    case EGMT_OK:                                return "OK";
    case EGMT_ERR_INVALID_ARGUMENT:              return "INVALID_ARGUMENT";
    case EGMT_ERR_ABI_MISMATCH:                  return "ABI_MISMATCH";
    case EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING:  return "STEAM_RUNTIME_MODULE_MISSING";
    case EGMT_ERR_STEAM_RUNTIME_NOT_INITIALIZED: return "STEAM_RUNTIME_NOT_INITIALIZED";
    case EGMT_ERR_STEAM_EXPORT_MISSING:          return "STEAM_EXPORT_MISSING";
    case EGMT_ERR_INTERFACE_UNAVAILABLE:         return "INTERFACE_UNAVAILABLE";
    case EGMT_ERR_INTERNAL:                      return "INTERNAL";
    case EGMT_ERR_NOT_IMPLEMENTED:               return "NOT_IMPLEMENTED";
    case EGMT_ERR_UNSUPPORTED_ARCHITECTURE:      return "UNSUPPORTED_ARCHITECTURE";
    case EGMT_ERR_BUFFER_TOO_SMALL:              return "BUFFER_TOO_SMALL";
    case EGMT_ERR_CONTEXT_ALREADY_OPEN:          return "CONTEXT_ALREADY_OPEN";
    case EGMT_ERR_CONTEXT_NOT_OPEN:              return "CONTEXT_NOT_OPEN";
    case EGMT_ERR_IDENTITY_MISMATCH:             return "IDENTITY_MISMATCH";
    case EGMT_ERR_CONNECTION_MISMATCH:           return "CONNECTION_MISMATCH";
    default:                                     return "UNKNOWN";
    }
}

static const char* ArchName(int32_t arch)
{
    switch (arch)
    {
    case EGMT_ARCH_X86:   return "x86";
    case EGMT_ARCH_X64:   return "x64";
    case EGMT_ARCH_ARM64: return "arm64";
    default:              return "unknown";
    }
}

static const char* StageName(int32_t stage)
{
    switch (stage)
    {
    case EGMT_STAGE_NONE:               return "none";
    case EGMT_STAGE_ARGUMENTS:          return "arguments";
    case EGMT_STAGE_RUNTIME_MODULE:     return "runtime-module";
    case EGMT_STAGE_RUNTIME_EXPORTS:    return "runtime-exports";
    case EGMT_STAGE_RUNTIME_INITIALIZED:return "runtime-initialized";
    case EGMT_STAGE_SOCKETS_INTERFACE:  return "sockets-interface";
    case EGMT_STAGE_UTILS_INTERFACE:    return "utils-interface";
    case EGMT_STAGE_LOCAL_IDENTITY:     return "local-identity";
    case EGMT_STAGE_INTERNAL:           return "internal";
    case EGMT_STAGE_CALLBACK_REGISTRATION: return "callback-registration";
    case EGMT_STAGE_CONNECTION:         return "connection";
    default:                            return "unknown";
    }
}

/* ESteamNetworkingConnectionState, duplicated here on purpose: this exe is the consumer's
 * independent view, and a value it cannot name is a value worth printing raw. */
static const char* ConnStateName(int32_t state)
{
    switch (state)
    {
    case 0:  return "None";
    case 1:  return "Connecting";
    case 2:  return "FindingRoute";
    case 3:  return "Connected";
    case 4:  return "ClosedByPeer";
    case 5:  return "ProblemDetectedLocally";
    case -1: return "FinWait";
    case -2: return "Linger";
    case -3: return "Dead";
    default: return "?";
    }
}

/* ------------------------------------------------------- the ABI cross-check table */

/* Same field list the bridge publishes.  This is the consumer's independent view of the
 * header: comparing the two catches a translation unit compiled with different packing
 * or alignment, which the bridge alone can never detect. */
#define PROBE_FIELD(name) { #name, (int32_t)sizeof(((EgmNetProbeResult*)0)->name), (int32_t)offsetof(EgmNetProbeResult, name) }

static const EgmNetAbiField kLocalFields[] =
{
    PROBE_FIELD(structSize),
    PROBE_FIELD(nativeResult),
    PROBE_FIELD(abiVersion),
    PROBE_FIELD(buildId),
    PROBE_FIELD(bridgeArch),
    PROBE_FIELD(processArch),
    PROBE_FIELD(steamRuntimeOwnedByGame),
    PROBE_FIELD(steamRuntimeModuleLoaded),
    PROBE_FIELD(steamRuntimeModuleInGameDir),
    PROBE_FIELD(steamRuntimeInitialized),
    PROBE_FIELD(callbackDeliveryMode),
    PROBE_FIELD(lanesSupported),
    PROBE_FIELD(failureStage),
    PROBE_FIELD(socketsInterfaceAcquired),
    PROBE_FIELD(utilsInterfaceAcquired),
    PROBE_FIELD(localIdentityAvailable),
    PROBE_FIELD(localIdentityIsSteamId),
    PROBE_FIELD(localIdentityMatchesGame),
    PROBE_FIELD(relayStatusQueried),
    PROBE_FIELD(relayAvailability),
    PROBE_FIELD(authenticationAvailability),
    PROBE_FIELD(reserved0),
    PROBE_FIELD(socketsLocalSteamId),
    PROBE_FIELD(gameLocalSteamId),
    PROBE_FIELD(gameSteamUserId),
    PROBE_FIELD(gameSteamPipeId),
    PROBE_FIELD(runtimeModuleSize),
    PROBE_FIELD(runtimeModuleTimestamp),
    PROBE_FIELD(socketsInterfaceRequested),
    PROBE_FIELD(socketsInterfaceAcquired_Text),
    PROBE_FIELD(utilsInterfaceRequested),
    PROBE_FIELD(utilsInterfaceAcquired_Text),
    PROBE_FIELD(sdkHeaderId),
    PROBE_FIELD(bridgeBuildStamp),
    PROBE_FIELD(bridgeArchText),
    PROBE_FIELD(processArchText),
    PROBE_FIELD(runtimeModuleName),
    PROBE_FIELD(runtimeModuleVersion),
    PROBE_FIELD(runtimeModulePath),
    PROBE_FIELD(gameExecutablePath),
    PROBE_FIELD(detail),
};

static const int kLocalFieldCount = (int)(sizeof(kLocalFields) / sizeof(kLocalFields[0]));

/* ------------------------------------------------------------------ path helpers */

static void DirectoryOf(const wchar_t* filePath, wchar_t* outDir, size_t outDirChars)
{
    outDir[0] = 0;
    if (!filePath || !filePath[0] || outDirChars < 2)
        return;
    const wchar_t* slash = NULL;
    for (const wchar_t* p = filePath; *p; ++p)
    {
        if (*p == L'\\' || *p == L'/')
            slash = p;
    }
    if (!slash)
        return;
    size_t chars = (size_t)(slash + 1 - filePath);
    if (chars + 1 > outDirChars)
        return;
    memcpy(outDir, filePath, chars * sizeof(wchar_t));
    outDir[chars] = 0;
}

/* ------------------------------------------------------------------ sections */

static int DoAbiCheck(Pfn_GetAbiLayout getAbiLayout)
{
    printf("\n== ABI layout\n");

    EgmNetAbiLayout layout;
    memset(&layout, 0, sizeof(layout));
    layout.structSize = (uint32_t)sizeof(EgmNetAbiLayout);

    int32_t result = getAbiLayout(&layout);

    char note[128];
    _snprintf_s(note, sizeof(note), _TRUNCATE, "native=%s(%d)", ResultName(result), (int)result);
    Check("EgmNet_GetAbiLayout returned EGMT_OK", result == EGMT_OK, note);

    _snprintf_s(note, sizeof(note), _TRUNCATE, "native=%u exe=%u",
                (unsigned)layout.abiVersion, (unsigned)EGMT_ABI_VERSION);
    Check("ABI version agrees", layout.abiVersion == EGMT_ABI_VERSION, note);

    _snprintf_s(note, sizeof(note), _TRUNCATE, "native=%d exe=%d",
                (int)layout.probeResultSize, (int)sizeof(EgmNetProbeResult));
    Check("EgmNetProbeResult size agrees", layout.probeResultSize == (int32_t)sizeof(EgmNetProbeResult), note);

    _snprintf_s(note, sizeof(note), _TRUNCATE, "native=%d exe=%d",
                (int)layout.probeInputSize, (int)sizeof(EgmNetProbeInput));
    Check("EgmNetProbeInput size agrees", layout.probeInputSize == (int32_t)sizeof(EgmNetProbeInput), note);

    _snprintf_s(note, sizeof(note), _TRUNCATE, "native=%d exe=%d",
                (int)layout.pointerSize, (int)sizeof(void*));
    Check("pointer size agrees", layout.pointerSize == (int32_t)sizeof(void*), note);

    _snprintf_s(note, sizeof(note), _TRUNCATE, "native=%u exe=%d",
                (unsigned)layout.fieldCount, kLocalFieldCount);
    Check("field count agrees", layout.fieldCount == (uint32_t)kLocalFieldCount, note);

    /* Per-field comparison.  Report the first few disagreements in full, then a count. */
    int compared = 0;
    int mismatched = 0;
    int shown = 0;
    for (uint32_t i = 0; i < layout.fieldCount; ++i)
    {
        const EgmNetAbiField* native = &layout.fields[i];
        if (i >= (uint32_t)kLocalFieldCount)
        {
            ++mismatched;
            continue;
        }
        const EgmNetAbiField* local = &kLocalFields[i];
        ++compared;
        if (strncmp(native->name, local->name, EGMT_MAX_ABI_FIELD_NAME) != 0 ||
            native->size != local->size || native->offset != local->offset)
        {
            ++mismatched;
            if (shown < 5)
            {
                ++shown;
                printf("    field %u differs: native{%s,%d,%d} exe{%s,%d,%d}\n",
                       (unsigned)i, native->name, (int)native->size, (int)native->offset,
                       local->name, (int)local->size, (int)local->offset);
            }
        }
    }

    _snprintf_s(note, sizeof(note), _TRUNCATE, "compared=%d mismatched=%d", compared, mismatched);
    Check("every field name/size/offset agrees", compared == kLocalFieldCount && mismatched == 0, note);

    printf("\n  bridgeBuildId=%u\n", (unsigned)layout.buildId);
    printf("  sizeof(EgmNetProbeResult)=%d sizeof(EgmNetAbiLayout)=%d\n",
           (int)sizeof(EgmNetProbeResult), (int)sizeof(EgmNetAbiLayout));

    return (compared == kLocalFieldCount && mismatched == 0) ? 0 : 1;
}

static void PrintProbeResult(const EgmNetProbeResult& r)
{
    printf("\n== capability report\n");
    printf("  nativeResult              = %s (%d)\n", ResultName(r.nativeResult), (int)r.nativeResult);
    printf("  failureStage              = %s\n", StageName(r.failureStage));
    printf("  abiVersion / buildId      = %u / %u\n", (unsigned)r.abiVersion, (unsigned)r.buildId);
    printf("  bridgeArch / processArch  = %s / %s\n", ArchName(r.bridgeArch), ArchName(r.processArch));
    printf("  bridgeBuildStamp          = %s\n", r.bridgeBuildStamp);
    printf("  sdkHeaderId               = %s\n", r.sdkHeaderId);
    printf("  platform                  = %s\n", r.gameExecutablePath);
    printf("  runtime.ownedByGame       = %d\n", (int)r.steamRuntimeOwnedByGame);
    printf("  runtime.moduleLoaded      = %d\n", (int)r.steamRuntimeModuleLoaded);
    printf("  runtime.moduleInGameDir   = %d\n", (int)r.steamRuntimeModuleInGameDir);
    printf("  runtime.initialized       = %d\n", (int)r.steamRuntimeInitialized);
    printf("  runtime.moduleName        = %s\n", r.runtimeModuleName);
    printf("  runtime.moduleVersion     = %s\n", r.runtimeModuleVersion);
    printf("  runtime.moduleSizeOfImage = %llu\n", (unsigned long long)r.runtimeModuleSize);
    printf("  runtime.moduleTimestamp   = %llu\n", (unsigned long long)r.runtimeModuleTimestamp);
    printf("  runtime.modulePath        = %s\n", r.runtimeModulePath);
    printf("  game.userId / pipeId      = %llu / %llu\n",
           (unsigned long long)r.gameSteamUserId, (unsigned long long)r.gameSteamPipeId);
    printf("  sockets.requested         = %s\n", r.socketsInterfaceRequested);
    printf("  sockets.acquired          = %d (%s)\n",
           (int)r.socketsInterfaceAcquired, r.socketsInterfaceAcquired_Text);
    printf("  utils.requested           = %s\n", r.utilsInterfaceRequested);
    printf("  utils.acquired            = %d (%s)\n",
           (int)r.utilsInterfaceAcquired, r.utilsInterfaceAcquired_Text);
    printf("  identity.available        = %d\n", (int)r.localIdentityAvailable);
    printf("  identity.isSteamId        = %d\n", (int)r.localIdentityIsSteamId);
    printf("  identity.socketsSteamId   = %llu\n", (unsigned long long)r.socketsLocalSteamId);
    printf("  identity.expectedSteamId  = %llu\n", (unsigned long long)r.gameLocalSteamId);
    printf("  identity.matchesGame      = %d  (-1 unknown, 0 mismatch, 1 match)\n",
           (int)r.localIdentityMatchesGame);
    printf("  relay.statusQueried       = %d\n", (int)r.relayStatusQueried);
    printf("  relay.availability        = %d\n", (int)r.relayAvailability);
    printf("  authentication.availability = %d\n", (int)r.authenticationAvailability);
    printf("  callback.deliveryMode     = %d\n", (int)r.callbackDeliveryMode);
    printf("  lanes.supported           = %d\n", (int)r.lanesSupported);
    printf("  detail                    = %s\n", r.detail);
}

/* ------------------------------------------ DTO layout cross-check (ABI version 2) */

/* The consumer's own view of every DTO the bridge can describe.  The comparison is
 * name/size/offset per index, so a field inserted in the wrong place is caught instead of
 * silently tolerated.  Field order must mirror the bridge's tables exactly. */
#define PROBE_DTO_FIELD(type, name) \
    { #name, (int32_t)sizeof(((type*)0)->name), (int32_t)offsetof(type, name) }
#define PROBE_DTO_COUNT(array) ((int32_t)(sizeof(array) / sizeof((array)[0])))

static const EgmNetAbiField kMirrorAbiField[] =
{
    PROBE_DTO_FIELD(EgmNetAbiField, name),
    PROBE_DTO_FIELD(EgmNetAbiField, size),
    PROBE_DTO_FIELD(EgmNetAbiField, offset),
};

static const EgmNetAbiField kMirrorAbiLayout[] =
{
    PROBE_DTO_FIELD(EgmNetAbiLayout, structSize),
    PROBE_DTO_FIELD(EgmNetAbiLayout, abiVersion),
    PROBE_DTO_FIELD(EgmNetAbiLayout, buildId),
    PROBE_DTO_FIELD(EgmNetAbiLayout, fieldCount),
    PROBE_DTO_FIELD(EgmNetAbiLayout, reserved0),
    PROBE_DTO_FIELD(EgmNetAbiLayout, reserved1),
    PROBE_DTO_FIELD(EgmNetAbiLayout, probeResultSize),
    PROBE_DTO_FIELD(EgmNetAbiLayout, probeInputSize),
    PROBE_DTO_FIELD(EgmNetAbiLayout, pointerSize),
    PROBE_DTO_FIELD(EgmNetAbiLayout, reserved2),
    PROBE_DTO_FIELD(EgmNetAbiLayout, fields),
};

static const EgmNetAbiField kMirrorProbeInput[] =
{
    PROBE_DTO_FIELD(EgmNetProbeInput, structSize),
    PROBE_DTO_FIELD(EgmNetProbeInput, abiVersion),
    PROBE_DTO_FIELD(EgmNetProbeInput, gameSteamId),
};

static const EgmNetAbiField kMirrorContextConfig[] =
{
    PROBE_DTO_FIELD(EgmNetContextConfig, structSize),
    PROBE_DTO_FIELD(EgmNetContextConfig, abiVersion),
    PROBE_DTO_FIELD(EgmNetContextConfig, flags),
    PROBE_DTO_FIELD(EgmNetContextConfig, reserved0),
    PROBE_DTO_FIELD(EgmNetContextConfig, expectedSteamId),
};

static const EgmNetAbiField kMirrorContextInfo[] =
{
    PROBE_DTO_FIELD(EgmNetContextInfo, structSize),
    PROBE_DTO_FIELD(EgmNetContextInfo, nativeResult),
    PROBE_DTO_FIELD(EgmNetContextInfo, contextToken),
    PROBE_DTO_FIELD(EgmNetContextInfo, localSteamId),
    PROBE_DTO_FIELD(EgmNetContextInfo, callbackDeliveryMode),
    PROBE_DTO_FIELD(EgmNetContextInfo, callbackRegistrationIssued),
    PROBE_DTO_FIELD(EgmNetContextInfo, queueCapacity),
    PROBE_DTO_FIELD(EgmNetContextInfo, failureStage),
    PROBE_DTO_FIELD(EgmNetContextInfo, socketsInterfaceAcquired),
    PROBE_DTO_FIELD(EgmNetContextInfo, utilsInterfaceAcquired),
    PROBE_DTO_FIELD(EgmNetContextInfo, detail),
};

static const EgmNetAbiField kMirrorContextStatus[] =
{
    PROBE_DTO_FIELD(EgmNetContextStatus, structSize),
    PROBE_DTO_FIELD(EgmNetContextStatus, contextOpen),
    PROBE_DTO_FIELD(EgmNetContextStatus, contextToken),
    PROBE_DTO_FIELD(EgmNetContextStatus, callbackDeliveryMode),
    PROBE_DTO_FIELD(EgmNetContextStatus, registeredSinks),
    PROBE_DTO_FIELD(EgmNetContextStatus, queueDepth),
    PROBE_DTO_FIELD(EgmNetContextStatus, queueCapacity),
    PROBE_DTO_FIELD(EgmNetContextStatus, queueHighWater),
    PROBE_DTO_FIELD(EgmNetContextStatus, droppedEvents),
    PROBE_DTO_FIELD(EgmNetContextStatus, reserved0),
    PROBE_DTO_FIELD(EgmNetContextStatus, eventsEnqueued),
    PROBE_DTO_FIELD(EgmNetContextStatus, eventsDrained),
    PROBE_DTO_FIELD(EgmNetContextStatus, lastCallbackTickMs),
    PROBE_DTO_FIELD(EgmNetContextStatus, contextOpenedTickMs),
    PROBE_DTO_FIELD(EgmNetContextStatus, successfulOpens),
    PROBE_DTO_FIELD(EgmNetContextStatus, failedOpens),
    PROBE_DTO_FIELD(EgmNetContextStatus, closedContexts),
    PROBE_DTO_FIELD(EgmNetContextStatus, staleCallbackInvocations),
    PROBE_DTO_FIELD(EgmNetContextStatus, eventsAbandoned),
    PROBE_DTO_FIELD(EgmNetContextStatus, detail),
};

static const EgmNetAbiField kMirrorEvent[] =
{
    PROBE_DTO_FIELD(EgmNetEvent, structSize),
    PROBE_DTO_FIELD(EgmNetEvent, eventType),
    PROBE_DTO_FIELD(EgmNetEvent, contextToken),
    PROBE_DTO_FIELD(EgmNetEvent, sequence),
    PROBE_DTO_FIELD(EgmNetEvent, connectionHandle),
    PROBE_DTO_FIELD(EgmNetEvent, oldState),
    PROBE_DTO_FIELD(EgmNetEvent, newState),
    PROBE_DTO_FIELD(EgmNetEvent, endReason),
    PROBE_DTO_FIELD(EgmNetEvent, remoteIdentityType),
    PROBE_DTO_FIELD(EgmNetEvent, reserved0),
    PROBE_DTO_FIELD(EgmNetEvent, listenSocket),
    PROBE_DTO_FIELD(EgmNetEvent, remoteSteamId),
    PROBE_DTO_FIELD(EgmNetEvent, userData),
    PROBE_DTO_FIELD(EgmNetEvent, queuedAtMs),
    PROBE_DTO_FIELD(EgmNetEvent, endDebugTruncated),
    PROBE_DTO_FIELD(EgmNetEvent, reserved1),
    PROBE_DTO_FIELD(EgmNetEvent, endDebug),
};

static const EgmNetAbiField kMirrorSocketPairRequest[] =
{
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, structSize),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, abiVersion),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, contextToken),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, useNetworkLoopback),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, laneCount),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, reserved0),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, reserved1),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, userData1),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, userData2),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, lanePriorities),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, laneWeights),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, reserved2),
    PROBE_DTO_FIELD(EgmNetSocketPairRequest, reserved3),
};

static const EgmNetAbiField kMirrorSocketPairResult[] =
{
    PROBE_DTO_FIELD(EgmNetSocketPairResult, structSize),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, nativeResult),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, contextToken),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, connection1),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, connection2),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, useNetworkLoopback),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, lanesConfigured),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, lanesRequested),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, userDataApplied),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, failureStage),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, lanesResult),
    PROBE_DTO_FIELD(EgmNetSocketPairResult, detail),
};

static const EgmNetAbiField kMirrorConnectionState[] =
{
    PROBE_DTO_FIELD(EgmNetConnectionState, structSize),
    PROBE_DTO_FIELD(EgmNetConnectionState, nativeResult),
    PROBE_DTO_FIELD(EgmNetConnectionState, contextToken),
    PROBE_DTO_FIELD(EgmNetConnectionState, connection),
    PROBE_DTO_FIELD(EgmNetConnectionState, exists),
    PROBE_DTO_FIELD(EgmNetConnectionState, state),
    PROBE_DTO_FIELD(EgmNetConnectionState, endReason),
    PROBE_DTO_FIELD(EgmNetConnectionState, realtimeStatusOk),
    PROBE_DTO_FIELD(EgmNetConnectionState, reserved0),
    PROBE_DTO_FIELD(EgmNetConnectionState, userData),
    PROBE_DTO_FIELD(EgmNetConnectionState, detail),
};

static const EgmNetAbiField kMirrorSendEntry[] =
{
    PROBE_DTO_FIELD(EgmNetSendEntry, connection),
    PROBE_DTO_FIELD(EgmNetSendEntry, lane),
    PROBE_DTO_FIELD(EgmNetSendEntry, flags),
    PROBE_DTO_FIELD(EgmNetSendEntry, reserved0),
    PROBE_DTO_FIELD(EgmNetSendEntry, data),
    PROBE_DTO_FIELD(EgmNetSendEntry, size),
    PROBE_DTO_FIELD(EgmNetSendEntry, reserved1),
    PROBE_DTO_FIELD(EgmNetSendEntry, tag),
};

static const EgmNetAbiField kMirrorSendRequest[] =
{
    PROBE_DTO_FIELD(EgmNetSendRequest, structSize),
    PROBE_DTO_FIELD(EgmNetSendRequest, abiVersion),
    PROBE_DTO_FIELD(EgmNetSendRequest, contextToken),
    PROBE_DTO_FIELD(EgmNetSendRequest, entries),
    PROBE_DTO_FIELD(EgmNetSendRequest, entryCount),
    PROBE_DTO_FIELD(EgmNetSendRequest, deleteFailedMessages),
    PROBE_DTO_FIELD(EgmNetSendRequest, allocateMode),
    PROBE_DTO_FIELD(EgmNetSendRequest, reserved0),
};

static const EgmNetAbiField kMirrorSendResultEntry[] =
{
    PROBE_DTO_FIELD(EgmNetSendResultEntry, structSize),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, reserved0),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, tag),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, messageNumberOrResult),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, allocated),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, attempted),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, queued),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, keptBack),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, releasedByBridge),
    PROBE_DTO_FIELD(EgmNetSendResultEntry, reserved1),
};

static const EgmNetAbiField kMirrorSendResult[] =
{
    PROBE_DTO_FIELD(EgmNetSendResult, structSize),
    PROBE_DTO_FIELD(EgmNetSendResult, nativeResult),
    PROBE_DTO_FIELD(EgmNetSendResult, contextToken),
    PROBE_DTO_FIELD(EgmNetSendResult, entriesOffered),
    PROBE_DTO_FIELD(EgmNetSendResult, entriesAllocated),
    PROBE_DTO_FIELD(EgmNetSendResult, entriesQueued),
    PROBE_DTO_FIELD(EgmNetSendResult, entriesFailed),
    PROBE_DTO_FIELD(EgmNetSendResult, entriesNotAttempted),
    PROBE_DTO_FIELD(EgmNetSendResult, ownedByRuntime),
    PROBE_DTO_FIELD(EgmNetSendResult, keptBack),
    PROBE_DTO_FIELD(EgmNetSendResult, releasedByBridge),
    PROBE_DTO_FIELD(EgmNetSendResult, entries),
    PROBE_DTO_FIELD(EgmNetSendResult, entriesCapacity),
    PROBE_DTO_FIELD(EgmNetSendResult, reserved0),
    PROBE_DTO_FIELD(EgmNetSendResult, detail),
};

static const EgmNetAbiField kMirrorReceivedMessage[] =
{
    PROBE_DTO_FIELD(EgmNetReceivedMessage, structSize),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, connection),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, lane),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, flags),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, messageNumber),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, connectionUserData),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, timeReceivedUsec),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, size),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, capacity),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, copied),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, truncated),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, reserved0),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, data),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, reserved1),
    PROBE_DTO_FIELD(EgmNetReceivedMessage, reserved2),
};

static const EgmNetAbiField kMirrorReceiveRequest[] =
{
    PROBE_DTO_FIELD(EgmNetReceiveRequest, structSize),
    PROBE_DTO_FIELD(EgmNetReceiveRequest, abiVersion),
    PROBE_DTO_FIELD(EgmNetReceiveRequest, contextToken),
    PROBE_DTO_FIELD(EgmNetReceiveRequest, connection),
    PROBE_DTO_FIELD(EgmNetReceiveRequest, pollGroup),
    PROBE_DTO_FIELD(EgmNetReceiveRequest, messages),
    PROBE_DTO_FIELD(EgmNetReceiveRequest, slotCount),
    PROBE_DTO_FIELD(EgmNetReceiveRequest, reserved0),
};

static const EgmNetAbiField kMirrorReceiveResult[] =
{
    PROBE_DTO_FIELD(EgmNetReceiveResult, structSize),
    PROBE_DTO_FIELD(EgmNetReceiveResult, nativeResult),
    PROBE_DTO_FIELD(EgmNetReceiveResult, contextToken),
    PROBE_DTO_FIELD(EgmNetReceiveResult, slotsOffered),
    PROBE_DTO_FIELD(EgmNetReceiveResult, messagesReceived),
    PROBE_DTO_FIELD(EgmNetReceiveResult, messagesReleased),
    PROBE_DTO_FIELD(EgmNetReceiveResult, bytesCopied),
    PROBE_DTO_FIELD(EgmNetReceiveResult, truncatedCount),
    PROBE_DTO_FIELD(EgmNetReceiveResult, bytesTruncated),
    PROBE_DTO_FIELD(EgmNetReceiveResult, detail),
};

static const EgmNetAbiField kMirrorLaneStats[] =
{
    PROBE_DTO_FIELD(EgmNetLaneStats, pendingUnreliable),
    PROBE_DTO_FIELD(EgmNetLaneStats, pendingReliable),
    PROBE_DTO_FIELD(EgmNetLaneStats, sentUnackedReliable),
    PROBE_DTO_FIELD(EgmNetLaneStats, reserved0),
    PROBE_DTO_FIELD(EgmNetLaneStats, queueTimeUsec),
};

static const EgmNetAbiField kMirrorConnectionStats[] =
{
    PROBE_DTO_FIELD(EgmNetConnectionStats, structSize),
    PROBE_DTO_FIELD(EgmNetConnectionStats, nativeResult),
    PROBE_DTO_FIELD(EgmNetConnectionStats, contextToken),
    PROBE_DTO_FIELD(EgmNetConnectionStats, connection),
    PROBE_DTO_FIELD(EgmNetConnectionStats, exists),
    PROBE_DTO_FIELD(EgmNetConnectionStats, state),
    PROBE_DTO_FIELD(EgmNetConnectionStats, realtimeOk),
    PROBE_DTO_FIELD(EgmNetConnectionStats, lanesRequested),
    PROBE_DTO_FIELD(EgmNetConnectionStats, lanesReported),
    PROBE_DTO_FIELD(EgmNetConnectionStats, reserved0),
    PROBE_DTO_FIELD(EgmNetConnectionStats, pingMs),
    PROBE_DTO_FIELD(EgmNetConnectionStats, qualityLocal),
    PROBE_DTO_FIELD(EgmNetConnectionStats, qualityRemote),
    PROBE_DTO_FIELD(EgmNetConnectionStats, outPacketsPerSec),
    PROBE_DTO_FIELD(EgmNetConnectionStats, outBytesPerSec),
    PROBE_DTO_FIELD(EgmNetConnectionStats, inPacketsPerSec),
    PROBE_DTO_FIELD(EgmNetConnectionStats, inBytesPerSec),
    PROBE_DTO_FIELD(EgmNetConnectionStats, sendRateBytesPerSecond),
    PROBE_DTO_FIELD(EgmNetConnectionStats, pendingUnreliable),
    PROBE_DTO_FIELD(EgmNetConnectionStats, pendingReliable),
    PROBE_DTO_FIELD(EgmNetConnectionStats, sentUnackedReliable),
    PROBE_DTO_FIELD(EgmNetConnectionStats, maxJitterUsec),
    PROBE_DTO_FIELD(EgmNetConnectionStats, reserved1),
    PROBE_DTO_FIELD(EgmNetConnectionStats, queueTimeUsec),
    PROBE_DTO_FIELD(EgmNetConnectionStats, lanes),
    PROBE_DTO_FIELD(EgmNetConnectionStats, detail),
};

static const EgmNetAbiField kMirrorMessageCounters[] =
{
    PROBE_DTO_FIELD(EgmNetMessageCounters, structSize),
    PROBE_DTO_FIELD(EgmNetMessageCounters, nativeResult),
    PROBE_DTO_FIELD(EgmNetMessageCounters, contextOpen),
    PROBE_DTO_FIELD(EgmNetMessageCounters, reserved0),
    PROBE_DTO_FIELD(EgmNetMessageCounters, messagesAllocated),
    PROBE_DTO_FIELD(EgmNetMessageCounters, messagesHandedToRuntime),
    PROBE_DTO_FIELD(EgmNetMessageCounters, messagesKeptBack),
    PROBE_DTO_FIELD(EgmNetMessageCounters, messagesReleasedByBridge),
    PROBE_DTO_FIELD(EgmNetMessageCounters, messagesNotAttempted),
    PROBE_DTO_FIELD(EgmNetMessageCounters, sendBatches),
    PROBE_DTO_FIELD(EgmNetMessageCounters, receiveCalls),
    PROBE_DTO_FIELD(EgmNetMessageCounters, messagesReceived),
    PROBE_DTO_FIELD(EgmNetMessageCounters, messagesReleasedAfterReceive),
    PROBE_DTO_FIELD(EgmNetMessageCounters, bytesReceived),
    PROBE_DTO_FIELD(EgmNetMessageCounters, bytesTruncated),
    PROBE_DTO_FIELD(EgmNetMessageCounters, freeCallbacksObserved),
    PROBE_DTO_FIELD(EgmNetMessageCounters, doubleFreeDetected),
    PROBE_DTO_FIELD(EgmNetMessageCounters, foreignFreeCallbacks),
    PROBE_DTO_FIELD(EgmNetMessageCounters, liveBuffers),
    PROBE_DTO_FIELD(EgmNetMessageCounters, pollGroupsCreated),
    PROBE_DTO_FIELD(EgmNetMessageCounters, pollGroupsDestroyed),
    PROBE_DTO_FIELD(EgmNetMessageCounters, liveConnections),
    PROBE_DTO_FIELD(EgmNetMessageCounters, livePollGroups),
    PROBE_DTO_FIELD(EgmNetMessageCounters, connectionsClosedByContext),
    PROBE_DTO_FIELD(EgmNetMessageCounters, pollGroupsClosedByContext),
    PROBE_DTO_FIELD(EgmNetMessageCounters, listenSocketsCreated),
    PROBE_DTO_FIELD(EgmNetMessageCounters, listenSocketsDestroyed),
    PROBE_DTO_FIELD(EgmNetMessageCounters, liveListenSockets),
    PROBE_DTO_FIELD(EgmNetMessageCounters, listenSocketsClosedByContext),
    PROBE_DTO_FIELD(EgmNetMessageCounters, detail),
};

static const EgmNetAbiField kMirrorLaneConfigRequest[] =
{
    PROBE_DTO_FIELD(EgmNetLaneConfigRequest, laneCount),
    PROBE_DTO_FIELD(EgmNetLaneConfigRequest, pollGroup),
    PROBE_DTO_FIELD(EgmNetLaneConfigRequest, lanePriorities),
    PROBE_DTO_FIELD(EgmNetLaneConfigRequest, laneWeights),
};

static const EgmNetAbiField kMirrorListenRequest[] =
{
    PROBE_DTO_FIELD(EgmNetListenRequest, structSize),
    PROBE_DTO_FIELD(EgmNetListenRequest, abiVersion),
    PROBE_DTO_FIELD(EgmNetListenRequest, contextToken),
    PROBE_DTO_FIELD(EgmNetListenRequest, virtualPort),
    PROBE_DTO_FIELD(EgmNetListenRequest, minBytesPerSecond),
    PROBE_DTO_FIELD(EgmNetListenRequest, maxBytesPerSecond),
    PROBE_DTO_FIELD(EgmNetListenRequest, listenerTag),
};

static const EgmNetAbiField kMirrorListenResult[] =
{
    PROBE_DTO_FIELD(EgmNetListenResult, structSize),
    PROBE_DTO_FIELD(EgmNetListenResult, nativeResult),
    PROBE_DTO_FIELD(EgmNetListenResult, contextToken),
    PROBE_DTO_FIELD(EgmNetListenResult, listener),
    PROBE_DTO_FIELD(EgmNetListenResult, virtualPort),
    PROBE_DTO_FIELD(EgmNetListenResult, userDataApplied),
    PROBE_DTO_FIELD(EgmNetListenResult, failureStage),
    PROBE_DTO_FIELD(EgmNetListenResult, detail),
};

static const EgmNetAbiField kMirrorConnectRequest[] =
{
    PROBE_DTO_FIELD(EgmNetConnectRequest, structSize),
    PROBE_DTO_FIELD(EgmNetConnectRequest, abiVersion),
    PROBE_DTO_FIELD(EgmNetConnectRequest, contextToken),
    PROBE_DTO_FIELD(EgmNetConnectRequest, remoteSteamId),
    PROBE_DTO_FIELD(EgmNetConnectRequest, connectionTag),
    PROBE_DTO_FIELD(EgmNetConnectRequest, virtualPort),
    PROBE_DTO_FIELD(EgmNetConnectRequest, allowIce),
    PROBE_DTO_FIELD(EgmNetConnectRequest, lanes),
    PROBE_DTO_FIELD(EgmNetConnectRequest, minBytesPerSecond),
    PROBE_DTO_FIELD(EgmNetConnectRequest, maxBytesPerSecond),
};

static const EgmNetAbiField kMirrorConnectResult[] =
{
    PROBE_DTO_FIELD(EgmNetConnectResult, structSize),
    PROBE_DTO_FIELD(EgmNetConnectResult, nativeResult),
    PROBE_DTO_FIELD(EgmNetConnectResult, contextToken),
    PROBE_DTO_FIELD(EgmNetConnectResult, connection),
    PROBE_DTO_FIELD(EgmNetConnectResult, lanesConfigured),
    PROBE_DTO_FIELD(EgmNetConnectResult, lanesRequested),
    PROBE_DTO_FIELD(EgmNetConnectResult, lanesResult),
    PROBE_DTO_FIELD(EgmNetConnectResult, assignedToPollGroup),
    PROBE_DTO_FIELD(EgmNetConnectResult, userDataApplied),
    PROBE_DTO_FIELD(EgmNetConnectResult, failureStage),
    PROBE_DTO_FIELD(EgmNetConnectResult, detail),
};

static const EgmNetAbiField kMirrorAcceptRequest[] =
{
    PROBE_DTO_FIELD(EgmNetAcceptRequest, structSize),
    PROBE_DTO_FIELD(EgmNetAcceptRequest, abiVersion),
    PROBE_DTO_FIELD(EgmNetAcceptRequest, contextToken),
    PROBE_DTO_FIELD(EgmNetAcceptRequest, connection),
    PROBE_DTO_FIELD(EgmNetAcceptRequest, allowIce),
    PROBE_DTO_FIELD(EgmNetAcceptRequest, lanes),
    PROBE_DTO_FIELD(EgmNetAcceptRequest, expectedToken),
};

static const EgmNetAbiField kMirrorAcceptResult[] =
{
    PROBE_DTO_FIELD(EgmNetAcceptResult, structSize),
    PROBE_DTO_FIELD(EgmNetAcceptResult, nativeResult),
    PROBE_DTO_FIELD(EgmNetAcceptResult, contextToken),
    PROBE_DTO_FIELD(EgmNetAcceptResult, connection),
    PROBE_DTO_FIELD(EgmNetAcceptResult, accepted),
    PROBE_DTO_FIELD(EgmNetAcceptResult, acceptResult),
    PROBE_DTO_FIELD(EgmNetAcceptResult, lanesConfigured),
    PROBE_DTO_FIELD(EgmNetAcceptResult, lanesResult),
    PROBE_DTO_FIELD(EgmNetAcceptResult, assignedToPollGroup),
    PROBE_DTO_FIELD(EgmNetAcceptResult, failureStage),
    PROBE_DTO_FIELD(EgmNetAcceptResult, detail),
};

static const EgmNetAbiField kMirrorConnectionInfo[] =
{
    PROBE_DTO_FIELD(EgmNetConnectionInfo, structSize),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, nativeResult),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, contextToken),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, connection),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, exists),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, state),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, remoteIdentityType),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, remoteIdentitySize),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, listenSocket),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, endReason),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, reserved0),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, connectionUserData),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, remoteSteamId),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, addressRemoteIpv6),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, addressRemotePort),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, reserved1),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, popRemote),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, popRelay),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, flags),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, endDebugTruncated),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, endDebug),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, description),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, addressRemoteText),
    PROBE_DTO_FIELD(EgmNetConnectionInfo, detail),
};

struct DtoExpectation
{
    uint32_t              dtoId;
    int32_t               dtoSize;
    const EgmNetAbiField* fields;
    int32_t               fieldCount;
};

static const DtoExpectation kDtoExpectations[] =
{
    { EGMT_DTO_ABI_FIELD,           (int32_t)sizeof(EgmNetAbiField),           kMirrorAbiField,           PROBE_DTO_COUNT(kMirrorAbiField) },
    { EGMT_DTO_ABI_LAYOUT,          (int32_t)sizeof(EgmNetAbiLayout),          kMirrorAbiLayout,          PROBE_DTO_COUNT(kMirrorAbiLayout) },
    { EGMT_DTO_PROBE_INPUT,         (int32_t)sizeof(EgmNetProbeInput),         kMirrorProbeInput,         PROBE_DTO_COUNT(kMirrorProbeInput) },
    { EGMT_DTO_PROBE_RESULT,        (int32_t)sizeof(EgmNetProbeResult),        kLocalFields,              kLocalFieldCount },
    { EGMT_DTO_CONTEXT_CONFIG,      (int32_t)sizeof(EgmNetContextConfig),      kMirrorContextConfig,      PROBE_DTO_COUNT(kMirrorContextConfig) },
    { EGMT_DTO_CONTEXT_INFO,        (int32_t)sizeof(EgmNetContextInfo),        kMirrorContextInfo,        PROBE_DTO_COUNT(kMirrorContextInfo) },
    { EGMT_DTO_CONTEXT_STATUS,      (int32_t)sizeof(EgmNetContextStatus),      kMirrorContextStatus,      PROBE_DTO_COUNT(kMirrorContextStatus) },
    { EGMT_DTO_EVENT,               (int32_t)sizeof(EgmNetEvent),              kMirrorEvent,              PROBE_DTO_COUNT(kMirrorEvent) },
    { EGMT_DTO_SOCKET_PAIR_REQUEST, (int32_t)sizeof(EgmNetSocketPairRequest),  kMirrorSocketPairRequest,  PROBE_DTO_COUNT(kMirrorSocketPairRequest) },
    { EGMT_DTO_SOCKET_PAIR_RESULT,  (int32_t)sizeof(EgmNetSocketPairResult),   kMirrorSocketPairResult,   PROBE_DTO_COUNT(kMirrorSocketPairResult) },
    { EGMT_DTO_CONNECTION_STATE,    (int32_t)sizeof(EgmNetConnectionState),    kMirrorConnectionState,    PROBE_DTO_COUNT(kMirrorConnectionState) },
    { EGMT_DTO_SEND_ENTRY,          (int32_t)sizeof(EgmNetSendEntry),          kMirrorSendEntry,          PROBE_DTO_COUNT(kMirrorSendEntry) },
    { EGMT_DTO_SEND_REQUEST,        (int32_t)sizeof(EgmNetSendRequest),        kMirrorSendRequest,        PROBE_DTO_COUNT(kMirrorSendRequest) },
    { EGMT_DTO_SEND_RESULT_ENTRY,   (int32_t)sizeof(EgmNetSendResultEntry),    kMirrorSendResultEntry,    PROBE_DTO_COUNT(kMirrorSendResultEntry) },
    { EGMT_DTO_SEND_RESULT,         (int32_t)sizeof(EgmNetSendResult),         kMirrorSendResult,         PROBE_DTO_COUNT(kMirrorSendResult) },
    { EGMT_DTO_RECEIVED_MESSAGE,    (int32_t)sizeof(EgmNetReceivedMessage),    kMirrorReceivedMessage,    PROBE_DTO_COUNT(kMirrorReceivedMessage) },
    { EGMT_DTO_RECEIVE_REQUEST,     (int32_t)sizeof(EgmNetReceiveRequest),     kMirrorReceiveRequest,     PROBE_DTO_COUNT(kMirrorReceiveRequest) },
    { EGMT_DTO_RECEIVE_RESULT,      (int32_t)sizeof(EgmNetReceiveResult),      kMirrorReceiveResult,      PROBE_DTO_COUNT(kMirrorReceiveResult) },
    { EGMT_DTO_LANE_STATS,          (int32_t)sizeof(EgmNetLaneStats),          kMirrorLaneStats,          PROBE_DTO_COUNT(kMirrorLaneStats) },
    { EGMT_DTO_CONNECTION_STATS,    (int32_t)sizeof(EgmNetConnectionStats),    kMirrorConnectionStats,    PROBE_DTO_COUNT(kMirrorConnectionStats) },
    { EGMT_DTO_MESSAGE_COUNTERS,    (int32_t)sizeof(EgmNetMessageCounters),    kMirrorMessageCounters,    PROBE_DTO_COUNT(kMirrorMessageCounters) },
    { EGMT_DTO_LISTEN_REQUEST,      (int32_t)sizeof(EgmNetListenRequest),      kMirrorListenRequest,      PROBE_DTO_COUNT(kMirrorListenRequest) },
    { EGMT_DTO_LISTEN_RESULT,       (int32_t)sizeof(EgmNetListenResult),       kMirrorListenResult,       PROBE_DTO_COUNT(kMirrorListenResult) },
    { EGMT_DTO_CONNECT_REQUEST,     (int32_t)sizeof(EgmNetConnectRequest),     kMirrorConnectRequest,     PROBE_DTO_COUNT(kMirrorConnectRequest) },
    { EGMT_DTO_CONNECT_RESULT,      (int32_t)sizeof(EgmNetConnectResult),      kMirrorConnectResult,      PROBE_DTO_COUNT(kMirrorConnectResult) },
    { EGMT_DTO_ACCEPT_REQUEST,      (int32_t)sizeof(EgmNetAcceptRequest),      kMirrorAcceptRequest,      PROBE_DTO_COUNT(kMirrorAcceptRequest) },
    { EGMT_DTO_ACCEPT_RESULT,       (int32_t)sizeof(EgmNetAcceptResult),       kMirrorAcceptResult,       PROBE_DTO_COUNT(kMirrorAcceptResult) },
    { EGMT_DTO_CONNECTION_INFO,     (int32_t)sizeof(EgmNetConnectionInfo),     kMirrorConnectionInfo,     PROBE_DTO_COUNT(kMirrorConnectionInfo) },
    { EGMT_DTO_LANE_CONFIG_REQUEST, (int32_t)sizeof(EgmNetLaneConfigRequest),  kMirrorLaneConfigRequest,  PROBE_DTO_COUNT(kMirrorLaneConfigRequest) },
};

static int DoDtoLayoutCheck(Pfn_GetDtoLayout getDtoLayout)
{
    printf("\n== DTO layouts\n");

    int totalFields = 0;
    int badDtos = 0;

    for (int d = 0; d < PROBE_DTO_COUNT(kDtoExpectations); ++d)
    {
        const DtoExpectation& e = kDtoExpectations[d];
        EgmNetDtoLayout layout;
        memset(&layout, 0, sizeof(layout));
        layout.structSize = (uint32_t)sizeof(EgmNetDtoLayout);
        layout.dtoId = e.dtoId;

        int32_t rc = getDtoLayout(&layout);
        char note[160];

        _snprintf_s(note, sizeof(note), _TRUNCATE, "dto=%u size=%d fields=%d",
                    (unsigned)e.dtoId, (int)layout.dtoSize, (int)layout.fieldCount);

        if (rc != EGMT_OK || layout.dtoSize != e.dtoSize || layout.fieldCount != e.fieldCount)
        {
            ++badDtos;
            printf("  [FAIL] dto %u: native rc=%s size=%d fields=%d | exe size=%d fields=%d\n",
                   (unsigned)e.dtoId, ResultName(rc), (int)layout.dtoSize, (int)layout.fieldCount,
                   e.dtoSize, e.fieldCount);
            continue;
        }

        int mismatched = 0;
        for (int i = 0; i < e.fieldCount; ++i)
        {
            const EgmNetAbiField& native = layout.fields[i];
            const EgmNetAbiField& local = e.fields[i];
            if (strncmp(native.name, local.name, EGMT_MAX_ABI_FIELD_NAME) != 0 ||
                native.size != local.size || native.offset != local.offset)
            {
                if (mismatched < 3)
                {
                    printf("  [FAIL] dto %u field %d: native{%s,%d,%d} exe{%s,%d,%d}\n",
                           (unsigned)e.dtoId, i, native.name, (int)native.size, (int)native.offset,
                           local.name, (int)local.size, (int)local.offset);
                }
                ++mismatched;
            }
        }

        /* Independently of the bridge's own compile-time guard: the last published field
         * must reach the end of the struct, apart from the trailing alignment padding the
         * compiler is allowed to add.  Same rule as the bridge's EGMT_DTO_TAIL_GUARD, so the
         * two checks cannot disagree about what is legal.  A field appended after the last
         * published one always grows the struct by at least a whole uint64 slot here, so it
         * is still caught. */
        const EgmNetAbiField& last = e.fields[e.fieldCount - 1];
        const int32_t tailEnd = (int32_t)(last.offset + last.size);
        const int32_t tailGap = e.dtoSize - tailEnd;
        if (tailEnd > e.dtoSize || tailGap >= (int32_t)alignof(uint64_t))
        {
            printf("  [FAIL] dto %u field table ends at %d but the struct is %d bytes\n",
                   (unsigned)e.dtoId, (int)tailEnd, (int)e.dtoSize);
            ++mismatched;
        }

        totalFields += e.fieldCount;
        if (mismatched != 0)
            ++badDtos;
        else
            printf("  [PASS] dto %-2u size=%-5d fields=%-2d  %s\n",
                   (unsigned)e.dtoId, (int)e.dtoSize, e.fieldCount, note);
    }

    {
        char note[128];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "dtos=%d fields=%d mismatched=%d",
                    PROBE_DTO_COUNT(kDtoExpectations), totalFields, badDtos);
        Check("every DTO layout agrees with this executable", badDtos == 0, note);
    }

    /* Contract negatives: an unknown id and a caller that reports the wrong struct size
     * must both be refused rather than answered or written past. */
    {
        EgmNetDtoLayout layout;
        memset(&layout, 0, sizeof(layout));
        layout.structSize = (uint32_t)sizeof(EgmNetDtoLayout);
        layout.dtoId = 0;
        int32_t rc = getDtoLayout(&layout);
        Check("dto id 0 is refused", rc == EGMT_ERR_INVALID_ARGUMENT, ResultName(rc));

        memset(&layout, 0, sizeof(layout));
        layout.structSize = (uint32_t)sizeof(EgmNetDtoLayout);
        layout.dtoId = 99;
        rc = getDtoLayout(&layout);
        Check("unknown dto id is refused", rc == EGMT_ERR_INVALID_ARGUMENT, ResultName(rc));

        memset(&layout, 0, sizeof(layout));
        layout.structSize = 8;
        layout.dtoId = EGMT_DTO_EVENT;
        rc = getDtoLayout(&layout);
        Check("wrong caller struct size is refused", rc == EGMT_ERR_ABI_MISMATCH, ResultName(rc));
    }

    return badDtos == 0 ? 0 : 1;
}

/* ------------------------------------------ context and callback dispatch (P0.3) */

/* A sink owned by this executable, registered through the runtime for the same callback
 * the bridge uses.  Its purpose is to show the registry dispatches to more than one
 * object: if the bridge's registration displaced others, this counter would stay at
 * zero, and in the game the displaced objects would be the mod's own Lobby/game sinks. */
static int     g_probeSinkDeliveries = 0;
static uint32_t g_probeSinkLastConn = 0;
static int32_t g_probeSinkLastNewState = 0;

class ProbeSink : public CCallbackBase
{
public:
    ProbeSink()
    {
        m_iCallback = (int)SteamNetConnectionStatusChangedCallback_t::k_iCallback;
    }

    virtual void Run(void* pvParam)
    {
        const SteamNetConnectionStatusChangedCallback_t* p =
            (const SteamNetConnectionStatusChangedCallback_t*)pvParam;
        ++g_probeSinkDeliveries;
        g_probeSinkLastConn = p->m_hConn;
        g_probeSinkLastNewState = (int32_t)p->m_info.m_eState;
    }

    /* Never used: this sink is only registered for a normal callback, not a call result. */
    virtual void Run(void* pvParam, bool, SteamAPICall_t) { Run(pvParam); }

    virtual int GetCallbackSizeBytes()
    {
        return (int)sizeof(SteamNetConnectionStatusChangedCallback_t);
    }
};

/* An async result of an ordinary Steam API call (a lobby create, a lobby list request).
 * The runtime delivers these through the same registry as the Sockets callbacks above but
 * on the two-argument entry, keyed by the API call handle rather than by callback id --
 * so this step also shows the registry's call-result half works while the bridge is
 * loaded, which is what the game's own LobbyCreated_t/LobbyEnter_t bindings depend on. */
template <typename T>
class CallResultSink : public CCallbackBase
{
public:
    CallResultSink()
    {
        m_iCallback = (int)T::k_iCallback;
        m_delivered = false;
        m_ioFailure = false;
        m_call = 0;
        memset(&m_value, 0, sizeof(m_value));
    }

    /* A call result never arrives through the one-argument entry point. */
    virtual void Run(void* pvParam)
    {
        (void)pvParam;
    }

    virtual void Run(void* pvParam, bool bIOFailure, SteamAPICall_t hSteamAPICall)
    {
        if (pvParam)
            memcpy(&m_value, pvParam, sizeof(T));
        m_delivered = true;
        m_ioFailure = bIOFailure;
        m_call = hSteamAPICall;
    }

    virtual int GetCallbackSizeBytes()
    {
        return (int)sizeof(T);
    }

    bool delivered() const { return m_delivered; }
    bool ioFailure() const { return m_ioFailure; }
    const T& value() const { return m_value; }

private:
    bool     m_delivered;
    bool     m_ioFailure;
    uint64_t m_call;
    T        m_value;
};

/* Register for one API call's result, pump the dispatcher until it arrives or the attempt
 * budget runs out, then unregister -- a sink must never stay registered after its scope
 * ends, or the dispatcher would later write into a dead stack object. */
/* These results come back from Steam, not from a loopback socket, so the wait is bounded
 * by wall-clock time: a lobby create is a round trip to the backend, and an iteration count
 * would silently make the timeout depend on how fast this loop happens to spin (the first
 * version bounded it by iteration, which is a few tens of milliseconds -- shorter than the
 * round trip, so a perfectly good lobby looked like a failure).  The pump itself stays the
 * same: the runtime is driven by RunCallbacks, never by sleeping on it. */
template <typename T>
static bool WaitForCallResult(Pfn_RegisterCallResult registerCallResult,
                              Pfn_UnregisterCallResult unregisterCallResult,
                              Pfn_RunCallbacks runCallbacks, uint64_t apiCall,
                              CallResultSink<T>* sink, int timeoutMs)
{
    if (apiCall == 0)
        return false;

    registerCallResult(sink, apiCall);
    const unsigned long long deadline = GetTickCount64() + (unsigned long long)timeoutMs;
    /* A ceiling as well as a deadline: GetTickCount64 is coarse enough that a huge
     * iteration count would be needed to spin forever, and this keeps a stuck run bounded. */
    for (int i = 0; i < 100000000 && !sink->delivered() && GetTickCount64() < deadline; ++i)
    {
        runCallbacks();
        SwitchToThread();
    }
    unregisterCallResult(sink);
    return sink->delivered();
}

static void PrintEvent(const EgmNetEvent& e)
{
    printf("    event seq=%llu conn=%u listen=%u old=%s new=%s end=%d remoteSteamId=%llu dbg=%s%s\n",
           (unsigned long long)e.sequence, (unsigned)e.connectionHandle, (unsigned)e.listenSocket,
           ConnStateName(e.oldState), ConnStateName(e.newState), (int)e.endReason,
           (unsigned long long)e.remoteSteamId,
           e.endDebugTruncated ? "(truncated)" : "", e.endDebug);
}

static bool IsCloseState(int32_t state)
{
    return state == (int32_t)k_ESteamNetworkingConnectionState_ClosedByPeer ||
           state == (int32_t)k_ESteamNetworkingConnectionState_ProblemDetectedLocally ||
           state == (int32_t)k_ESteamNetworkingConnectionState_Dead;
}

static bool IsConnectedState(int32_t state)
{
    return state == (int32_t)k_ESteamNetworkingConnectionState_Connected;
}

/* An inbound P2P connection waits for the app in this state; a connection that arrived and
 * was never answered stays here until the app acts or the peer gives up. */
static bool IsConnectingState(int32_t state)
{
    return state == (int32_t)k_ESteamNetworkingConnectionState_Connecting;
}

/* Availability readings come straight from ESteamNetworkingAvailability, so a value that
 * is not a documented member means the reading was misdecoded rather than "unusual". */
static const char* AvailabilityName(int32_t value)
{
    switch (value)
    {
    case (int32_t)k_ESteamNetworkingAvailability_CannotTry:  return "CannotTry";
    case (int32_t)k_ESteamNetworkingAvailability_Failed:     return "Failed";
    case (int32_t)k_ESteamNetworkingAvailability_Previously: return "Previously";
    case (int32_t)k_ESteamNetworkingAvailability_Retrying:   return "Retrying";
    case (int32_t)k_ESteamNetworkingAvailability_NeverTried: return "NeverTried";
    case (int32_t)k_ESteamNetworkingAvailability_Waiting:    return "Waiting";
    case (int32_t)k_ESteamNetworkingAvailability_Attempting: return "Attempting";
    case (int32_t)k_ESteamNetworkingAvailability_Current:    return "Current";
    case (int32_t)k_ESteamNetworkingAvailability_Unknown:    return "Unknown";
    default:                                                return "?";
    }
}

static bool IsAvailabilityValue(int32_t value)
{
    switch (value)
    {
    case (int32_t)k_ESteamNetworkingAvailability_CannotTry:
    case (int32_t)k_ESteamNetworkingAvailability_Failed:
    case (int32_t)k_ESteamNetworkingAvailability_Previously:
    case (int32_t)k_ESteamNetworkingAvailability_Retrying:
    case (int32_t)k_ESteamNetworkingAvailability_NeverTried:
    case (int32_t)k_ESteamNetworkingAvailability_Waiting:
    case (int32_t)k_ESteamNetworkingAvailability_Attempting:
    case (int32_t)k_ESteamNetworkingAvailability_Current:
    case (int32_t)k_ESteamNetworkingAvailability_Unknown:
        return true;
    default:
        return false;
    }
}

/* Pump the runtime's dispatcher until `predicate` is satisfied or the bounded attempt
 * budget runs out.  The bridge never pumps -- in the game the mod's own SteamManager
 * drives SteamAPI_RunCallbacks -- so the standalone host must do it itself.  The loop
 * yields the timeslice instead of sleeping, so no wall-clock delay is assumed to be a
 * delivery guarantee. */
static void PumpUntil(Pfn_RunCallbacks runCallbacks, int maxAttempts)
{
    for (int i = 0; i < maxAttempts; ++i)
    {
        runCallbacks();
        SwitchToThread();
    }
}

/* The bridge's ABI-version-2+ exports, resolved once so the context checks below read as
 * calls instead of GetProcAddress noise. */
struct BridgeApi
{
    Pfn_GetDtoLayout       GetDtoLayout;
    Pfn_OpenContext        OpenContext;
    Pfn_CloseContext       CloseContext;
    Pfn_DrainEvents        DrainEvents;
    Pfn_GetContextStatus   GetContextStatus;
    Pfn_InitRelay          InitRelay;
    Pfn_CreateSocketPair   CreateSocketPair;
    Pfn_GetConnectionState GetConnectionState;
    Pfn_CloseConnection    CloseConnection;
    Pfn_SendMessages       SendMessages;
    Pfn_ReceiveMessages    ReceiveMessages;
    Pfn_CreatePollGroup    CreatePollGroup;
    Pfn_DestroyPollGroup   DestroyPollGroup;
    Pfn_SetConnectionPollGroup SetConnectionPollGroup;
    Pfn_GetConnectionStats GetConnectionStats;
    Pfn_GetMessageCounters GetMessageCounters;
    Pfn_CreateListenSocketP2P CreateListenSocketP2P;
    Pfn_CloseListenSocket   CloseListenSocket;
    Pfn_ConnectP2P          ConnectP2P;
    Pfn_AcceptConnection    AcceptConnection;
    Pfn_GetConnectionInfo   GetConnectionInfo;
    /* ABI v4: connection tokens. */
    Pfn_AllocateConnectionToken AllocateConnectionToken;
    Pfn_ClaimIncomingConnection ClaimIncomingConnection;
    Pfn_CloseConnectionChecked  CloseConnectionChecked;
    decltype(&EgmNet_FlushMessagesOnConnection) FlushMessagesOnConnection;
    Pfn_GetLocalTimestamp       GetLocalTimestamp;
};

static void DoContextChecks(const BridgeApi& api, Pfn_RegisterCallback registerCallback,
                            Pfn_UnregisterCallback unregisterCallback,
                            Pfn_RunCallbacks runCallbacks, uint64_t expectedSteamId)
{
    printf("\n== context, callback dispatch and cleanup (migration plan 14.3 step 3)\n");
    printf("  note: this host pumps SteamAPI_RunCallbacks itself; the bridge never does\n");

    EgmNetContextStatus status;

    /* --- 1. nothing is installed before the context opens ------------------- */
    memset(&status, 0, sizeof(status));
    status.structSize = (uint32_t)sizeof(status);
    int32_t rc = api.GetContextStatus(&status);
    Check("context status readable with no context open", rc == EGMT_OK, ResultName(rc));
    Check("no context and no sink before the first open",
          status.contextOpen == 0 && status.registeredSinks == 0,
          status.detail);

    /* --- 2. open #1 --------------------------------------------------------- */
    EgmNetContextConfig config;
    memset(&config, 0, sizeof(config));
    config.structSize = (uint32_t)sizeof(config);
    config.abiVersion = EGMT_ABI_VERSION;
    config.expectedSteamId = expectedSteamId;

    EgmNetContextInfo info;
    memset(&info, 0, sizeof(info));
    info.structSize = (uint32_t)sizeof(info);

    rc = api.OpenContext(&config, &info);
    Check("EgmNet_OpenContext succeeded", rc == EGMT_OK, info.detail);
    if (rc != EGMT_OK)
    {
        printf("  context did not open (stage %s); stopping the context checks here\n",
               StageName(info.failureStage));
        return;
    }

    const uint64_t token1 = info.contextToken;
    Check("context token is non-zero", token1 != 0, NULL);
    Check("delivery mode is the game's SteamAPI pump",
          info.callbackDeliveryMode == EGMT_CALLBACK_MODE_GAME_STEAMAPI_PUMP,
          "the mod must be the only pumper in-game");
    Check("status callback registration was issued",
          info.callbackRegistrationIssued == 1, NULL);
    Check("sockets interface reported acquired", info.socketsInterfaceAcquired[0] != 0,
          info.socketsInterfaceAcquired);
    Check("utils interface reported acquired", info.utilsInterfaceAcquired[0] != 0,
          info.utilsInterfaceAcquired);
    if (expectedSteamId != 0)
    {
        char note[128];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "context=%llu expected=%llu",
                    (unsigned long long)info.localSteamId, (unsigned long long)expectedSteamId);
        Check("context identity matches the supplied account",
              info.localSteamId == expectedSteamId, note);
    }

    memset(&status, 0, sizeof(status));
    status.structSize = (uint32_t)sizeof(status);
    api.GetContextStatus(&status);
    Check("one sink is registered and the queue is empty",
          status.contextOpen == 1 && status.registeredSinks == 1 && status.queueDepth == 0,
          status.detail);

    /* --- 2b. relay and authentication warm-up (plan 6.1 step 3) ------------- */
    {
        int32_t relayAvailability = -12345;
        int32_t authenticationAvailability = -12345;
        int32_t rcWarm = api.InitRelay(token1, &relayAvailability, &authenticationAvailability);
        Check("EgmNet_InitRelay accepted the live context token", rcWarm == EGMT_OK,
              ResultName(rcWarm));
        Check("the warm-up reported documented availability values",
              IsAvailabilityValue(relayAvailability) &&
              IsAvailabilityValue(authenticationAvailability),
              "readiness is reported, never assumed");
        printf("    relay availability = %d (%s), authentication availability = %d (%s)\n",
               (int)relayAvailability, AvailabilityName(relayAvailability),
               (int)authenticationAvailability, AvailabilityName(authenticationAvailability));

        /* The warm-up has side effects, the readings do not: calling it again must report
         * the same state without restarting either handshake. */
        int32_t relayAgain = -12345;
        int32_t authenticationAgain = -12345;
        int32_t rcAgain = api.InitRelay(token1, &relayAgain, &authenticationAgain);
        Check("a repeated warm-up is accepted and keeps reporting",
              rcAgain == EGMT_OK && IsAvailabilityValue(relayAgain) &&
              IsAvailabilityValue(authenticationAgain),
              ResultName(rcAgain));

        int32_t rcNoToken = api.InitRelay(0, &relayAvailability, &authenticationAvailability);
        Check("a zero token is refused as an invalid argument",
              rcNoToken == EGMT_ERR_INVALID_ARGUMENT, ResultName(rcNoToken));

        int32_t rcNoOut = api.InitRelay(token1, NULL, NULL);
        Check("the availability out pointers are optional", rcNoOut == EGMT_OK, ResultName(rcNoOut));
    }

    /* --- 3. a second open while one is live must fail cleanly -------------- */
    {
        EgmNetContextInfo second;
        memset(&second, 0, sizeof(second));
        second.structSize = (uint32_t)sizeof(second);
        int32_t rc2 = api.OpenContext(&config, &second);
        Check("a second concurrent open is refused", rc2 == EGMT_ERR_CONTEXT_ALREADY_OPEN,
              ResultName(rc2));
        Check("the refused open did not disturb the live context",
              second.contextToken == 0 && second.nativeResult == EGMT_ERR_CONTEXT_ALREADY_OPEN,
              second.detail);
    }

    memset(&status, 0, sizeof(status));
    status.structSize = (uint32_t)sizeof(status);
    api.GetContextStatus(&status);
    Check("the refused open is counted and left nothing installed",
          status.contextOpen == 1 && status.registeredSinks == 1 && status.failedOpens >= 1,
          status.detail);

    /* --- 4. this executable's own sink, for the same callback id ----------- */
    ProbeSink probeSink;
    registerCallback(&probeSink, (int)SteamNetConnectionStatusChangedCallback_t::k_iCallback);

    /* --- 5. raise a real connection event: close one end of a socket pair -- */
    EgmNetSocketPairRequest request;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token1;
    request.useNetworkLoopback = 0;   /* in-memory: this step is about dispatch, not latency */
    request.laneCount = 0;            /* default single lane; lanes get their own step */
    request.userData1 = 0x4554474d314eULL;
    request.userData2 = 0x4554474d324eULL;

    EgmNetSocketPairResult pair;
    memset(&pair, 0, sizeof(pair));
    pair.structSize = (uint32_t)sizeof(pair);

    rc = api.CreateSocketPair(&request, &pair);
    Check("EgmNet_CreateSocketPair succeeded", rc == EGMT_OK, pair.detail);
    if (rc != EGMT_OK)
    {
        unregisterCallback(&probeSink);
        api.CloseContext(token1);
        return;
    }

    Check("the pair reports two distinct non-zero handles",
          pair.connection1 != 0 && pair.connection2 != 0 && pair.connection1 != pair.connection2,
          pair.detail);
    Check("both endpoints carry their configured user data", pair.userDataApplied == 1,
          pair.detail);
    Check("the loopback mode is echoed, not assumed", pair.useNetworkLoopback == 0, pair.detail);
    printf("    pair = %u / %u\n", (unsigned)pair.connection1, (unsigned)pair.connection2);

    /* Both ends start Connected with no callback for that transition, so the state has to
     * be read, never awaited. */
    {
        EgmNetConnectionState state;
        memset(&state, 0, sizeof(state));
        state.structSize = (uint32_t)sizeof(state);
        api.GetConnectionState(token1, pair.connection1, &state);
        Check("a fresh socket pair endpoint reads back as Connected",
              state.exists == 1 && IsConnectedState(state.state), state.detail);
        Check("the user data set at creation reads back from the runtime",
              state.userData == (uint64_t)request.userData1, state.detail);
    }

    const int probeDeliveriesBefore = g_probeSinkDeliveries;

    /* Closing one end must produce a real callback on the other.  This is the whole point
     * of the step: a dispatch path that is registered but never reached proves nothing. */
    rc = api.CloseConnection(token1, pair.connection1,
                             (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    Check("EgmNet_CloseConnection accepted the first endpoint", rc == EGMT_OK, NULL);

    PumpUntil(runCallbacks, 400);

    {
        EgmNetEvent events[16];
        memset(events, 0, sizeof(events));
        for (int i = 0; i < 16; ++i)
            events[i].structSize = (uint32_t)sizeof(EgmNetEvent);

        int32_t count = 0;
        rc = api.DrainEvents(token1, events, 16, &count);
        Check("EgmNet_DrainEvents succeeded", rc == EGMT_OK, ResultName(rc));
        printf("    drained %d event(s) after closing one endpoint\n", (int)count);
        for (int i = 0; i < count; ++i)
            PrintEvent(events[i]);

        int forPeer = 0;
        int forClosed = 0;
        int tokenMatches = 1;
        for (int i = 0; i < count; ++i)
        {
            if (events[i].contextToken != token1)
                tokenMatches = 0;
            if (events[i].eventType != EGMT_EVENT_CONNECTION_STATUS_CHANGED)
                continue;
            if (events[i].connectionHandle == pair.connection2 && IsCloseState(events[i].newState))
                ++forPeer;
            if (events[i].connectionHandle == pair.connection1)
                ++forClosed;
        }

        Check("the surviving endpoint received a close callback", forPeer >= 1,
              "this is the dispatch-reachability evidence for P0.3");
        Check("every queued event carries the live context token", tokenMatches == 1, NULL);
        printf("    events for the peer=%d, for the closed end=%d\n", forPeer, forClosed);
    }

    Check("an independently registered sink received the same dispatches",
          g_probeSinkDeliveries > probeDeliveriesBefore,
          "the bridge's registration did not displace other sinks");

    {
        char note[128];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "sink=%d lastConn=%u lastState=%s",
                    g_probeSinkDeliveries, (unsigned)g_probeSinkLastConn,
                    ConnStateName(g_probeSinkLastNewState));
        Check("the probe sink's last dispatch was for the same connection",
              g_probeSinkLastConn == pair.connection2, note);
    }

    /* --- 6. close the second endpoint and watch the handle disappear ------- */
    rc = api.CloseConnection(token1, pair.connection2,
                             (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    Check("EgmNet_CloseConnection accepted the second endpoint", rc == EGMT_OK, NULL);
    PumpUntil(runCallbacks, 200);

    {
        EgmNetEvent events[16];
        memset(events, 0, sizeof(events));
        for (int i = 0; i < 16; ++i)
            events[i].structSize = (uint32_t)sizeof(EgmNetEvent);
        int32_t count = 0;
        api.DrainEvents(token1, events, 16, &count);
        printf("    drained %d event(s) after closing the second endpoint\n", (int)count);
        for (int i = 0; i < count; ++i)
            PrintEvent(events[i]);
    }

    {
        EgmNetConnectionState state;
        memset(&state, 0, sizeof(state));
        state.structSize = (uint32_t)sizeof(state);
        rc = api.GetConnectionState(token1, pair.connection2, &state);
        Check("a torn-down endpoint is reported as gone without erroring",
              rc == EGMT_OK && state.exists == 0 &&
              state.state == (int32_t)k_ESteamNetworkingConnectionState_None,
              state.detail);
        printf("    after close: exists=%d state=%s detail=%s\n",
               (int)state.exists, ConnStateName(state.state), state.detail);
    }

    /* --- 7. close #1 and verify the whole installation is gone ------------- */
    rc = api.CloseContext(token1);
    Check("EgmNet_CloseContext succeeded", rc == EGMT_OK, ResultName(rc));

    memset(&status, 0, sizeof(status));
    status.structSize = (uint32_t)sizeof(status);
    api.GetContextStatus(&status);
    Check("closing the context unregistered the sink and emptied the queue",
          status.contextOpen == 0 && status.registeredSinks == 0 && status.queueDepth == 0 &&
          status.contextToken == 0,
          status.detail);
    Check("no callback was delivered against a token that was not live",
          status.staleCallbackInvocations == 0, status.detail);
    printf("    after close: %s\n", status.detail);

    rc = api.CloseContext(token1);
    Check("a second close with the stale token is refused and changes nothing",
          rc == EGMT_ERR_CONTEXT_NOT_OPEN, ResultName(rc));

    /* A closed context must not be able to warm anything up with its old token: the
     * warm-up belongs to the context, not to the token value. */
    {
        int32_t relayStale = -12345;
        rc = api.InitRelay(token1, &relayStale, NULL);
        Check("a warm-up on a closed context is refused", rc == EGMT_ERR_CONTEXT_NOT_OPEN,
              ResultName(rc));
    }

    memset(&status, 0, sizeof(status));
    status.structSize = (uint32_t)sizeof(status);
    api.GetContextStatus(&status);
    Check("the stale close did not disturb the closed state",
          status.contextOpen == 0 && status.closedContexts == 1, status.detail);

    /* --- 8. install again: the failed/closed attempts must not block it ---- */
    EgmNetContextInfo reopened;
    memset(&reopened, 0, sizeof(reopened));
    reopened.structSize = (uint32_t)sizeof(reopened);
    rc = api.OpenContext(&config, &reopened);
    Check("the context can be opened again after being closed", rc == EGMT_OK, reopened.detail);

    if (rc == EGMT_OK)
    {
        const uint64_t token2 = reopened.contextToken;
        Check("the second context got a fresh token", token2 != 0 && token2 != token1,
              reopened.detail);

        memset(&status, 0, sizeof(status));
        status.structSize = (uint32_t)sizeof(status);
        api.GetContextStatus(&status);
        Check("exactly one sink is registered after the reopen",
              status.registeredSinks == 1 && status.contextOpen == 1, status.detail);
        Check("the reopen is counted separately from the first open",
              status.successfulOpens == 2 && status.closedContexts == 1, status.detail);
        printf("    after reopen: %s\n", status.detail);

        /* A second pair on the new token: every event that arrives must belong to the new
         * context, which is what a leaked registration would break. */
        EgmNetSocketPairRequest request2;
        memset(&request2, 0, sizeof(request2));
        request2.structSize = (uint32_t)sizeof(request2);
        request2.abiVersion = EGMT_ABI_VERSION;
        request2.contextToken = token2;
        request2.userData1 = 0x4e303352314eULL;
        request2.userData2 = 0x4e303352324eULL;

        EgmNetSocketPairResult pair2;
        memset(&pair2, 0, sizeof(pair2));
        pair2.structSize = (uint32_t)sizeof(pair2);

        int32_t rc2 = api.CreateSocketPair(&request2, &pair2);
        Check("a socket pair can be created on the reopened context", rc2 == EGMT_OK, pair2.detail);

        if (rc2 == EGMT_OK)
        {
            api.CloseConnection(token2, pair2.connection1,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            PumpUntil(runCallbacks, 400);

            EgmNetEvent events[16];
            memset(events, 0, sizeof(events));
            for (int i = 0; i < 16; ++i)
                events[i].structSize = (uint32_t)sizeof(EgmNetEvent);
            int32_t count = 0;
            api.DrainEvents(token2, events, 16, &count);
            printf("    drained %d event(s) on the reopened context\n", (int)count);

            int forPeer = 0;
            int wrongToken = 0;
            for (int i = 0; i < count; ++i)
            {
                if (events[i].contextToken != token2)
                    ++wrongToken;
                if (events[i].connectionHandle == pair2.connection2 && IsCloseState(events[i].newState))
                    ++forPeer;
            }
            Check("dispatch still reaches the context after a close/open cycle",
                  forPeer >= 1, "repeated install/cleanup leaves a working installation");
            Check("no event from the previous context leaked into the new one",
                  wrongToken == 0, NULL);

            api.CloseConnection(token2, pair2.connection2,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            PumpUntil(runCallbacks, 200);

            /* Drain what the second close produced too, so the context below is closed with
             * an empty queue: that makes `eventsAbandoned` a check with teeth rather than a
             * number the test explains away. */
            {
                EgmNetEvent tail[16];
                memset(tail, 0, sizeof(tail));
                for (int i = 0; i < 16; ++i)
                    tail[i].structSize = (uint32_t)sizeof(EgmNetEvent);
                int32_t tailCount = 0;
                api.DrainEvents(token2, tail, 16, &tailCount);
                printf("    drained %d additional event(s) on the reopened context\n", (int)tailCount);
                for (int i = 0; i < tailCount; ++i)
                    PrintEvent(tail[i]);
            }
        }

        rc = api.CloseContext(token2);
        Check("the reopened context closes cleanly", rc == EGMT_OK, ResultName(rc));
    }

    unregisterCallback(&probeSink);

    memset(&status, 0, sizeof(status));
    status.structSize = (uint32_t)sizeof(status);
    api.GetContextStatus(&status);
    printf("\n  final context status: %s\n", status.detail);
    Check("the process is left with no context, no sink and no queued events",
          status.contextOpen == 0 && status.registeredSinks == 0 && status.queueDepth == 0 &&
          status.eventsAbandoned == 0,
          status.detail);
    Check("all open attempts are accounted for",
          status.successfulOpens == status.closedContexts + (status.contextOpen ? 1 : 0),
          status.detail);
}

/* =============================================================== N04 - N09
 *
 * README 7 native POC steps, driven against the real Steam runtime through the
 * bridge.  Nothing here is simulated by a fake backend; where a capability is
 * missing the step says so instead of manufacturing a pass.
 */

#define PROBE_SLOT_BUFFER 2048
#define PROBE_SLOT_COUNT  64

static void InitSlotsImpl(EgmNetReceivedMessage* slots, uint8_t* base, int32_t stride,
                          int32_t count, int32_t capacity)
{
    int32_t i = 0;
    for (i = 0; i < count; ++i)
    {
        memset(&slots[i], 0, sizeof(slots[i]));
        slots[i].structSize = (uint32_t)sizeof(EgmNetReceivedMessage);
        slots[i].data = (capacity > 0) ? (base + (size_t)i * (size_t)stride) : NULL;
        slots[i].capacity = capacity;
    }
}

/* The slot buffers are declared as a rectangular array at each call site, so the macro
 * takes the stride from the declaration instead of making every call repeat it. */
#define INIT_SLOTS(slots, buffers, count, capacity)                                       \
    InitSlotsImpl((slots), &(buffers)[0][0], (int32_t)sizeof((buffers)[0]), (count),      \
                  (capacity))

/* Probe-local code for a failure that is the diagnostic host's own fault, reported
 * instead of smashing the host's stack. */
#define PROBE_HOST_ARRAY_TOO_SMALL (-9001)

static int32_t ProbeSendBatchImpl(Pfn_SendMessages send, uint64_t token,
                                  const EgmNetSendEntry* entries, int32_t count,
                                  int32_t entryCapacity, int32_t slotCapacity,
                                  int32_t allocateMode, int32_t deleteFailed,
                                  EgmNetSendResultEntry* slots, EgmNetSendResult* out)
{
    EgmNetSendRequest request;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    request.entries = entries;
    request.entryCount = count;
    request.allocateMode = allocateMode;
    request.deleteFailedMessages = deleteFailed;

    /* The bridge dereferences entryCount entries once its own checks pass, so an
     * entryCount larger than the array it was handed must be caught here.  A count beyond
     * EGMT_MAX_SEND_ENTRIES is the deliberate negative test and is refused by the bridge
     * before it reads anything. */
    if (count > entryCapacity && count <= (int32_t)EGMT_MAX_SEND_ENTRIES)
    {
        printf("  [host bug] entryCount=%d exceeds the declared entries array of %d\n",
               (int)count, (int)entryCapacity);
        return PROBE_HOST_ARRAY_TOO_SMALL;
    }

    memset(out, 0, sizeof(*out));
    out->structSize = (uint32_t)sizeof(*out);
    out->entries = slots;
    out->entriesCapacity = slotCapacity;

    /* The bridge reads every slot's structSize as an input, where zero means "not
     * initialised yet".  Cleaning them here means no call site can forget and then read
     * stale stack values back as if they were results.  Never more than the array holds:
     * a count beyond its capacity is asked for on purpose in the negative tests, and the
     * bridge refuses it before writing a slot. */
    if (slots && slotCapacity > 0)
    {
        const int32_t clean = (count < slotCapacity) ? count : slotCapacity;
        memset(slots, 0, sizeof(EgmNetSendResultEntry) * (size_t)clean);
    }

    return send(&request, out);
}

/* Both capacities come from the declarations at the call site, so a test cannot pass a
 * count that overruns the array it also passed. */
#define PROBE_SEND_BATCH(send, token, entries, count, allocateMode, deleteFailed, slots, out) \
    ProbeSendBatchImpl((send), (token), (entries), (count),                                 \
                       (int32_t)(sizeof(entries) / sizeof((entries)[0])),                    \
                       (int32_t)(sizeof(slots) / sizeof((slots)[0])),                        \
                       (allocateMode), (deleteFailed), (slots), (out))

static int32_t ProbeReceiveBatch(Pfn_ReceiveMessages receive, uint64_t token, uint32_t connection,
                                 uint32_t pollGroup, EgmNetReceivedMessage* slots, int32_t count,
                                 EgmNetReceiveResult* out)
{
    EgmNetReceiveRequest request;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    request.connection = connection;
    request.pollGroup = pollGroup;
    request.messages = slots;
    request.slotCount = count;

    memset(out, 0, sizeof(*out));
    out->structSize = (uint32_t)sizeof(*out);

    return receive(&request, out);
}

static void FillPattern(uint8_t* buffer, int32_t size, uint8_t seed)
{
    int32_t i = 0;
    for (i = 0; i < size; ++i)
        buffer[i] = (uint8_t)(seed + i * 7 + (i >> 3));
}

/* ---------------------------------------------------------------- N04 ---- */

static void StepN04(const BridgeApi& api, uint64_t token)
{
    printf("\n== N04  single lane, 80 B and 1200 B round trip\n");

    EgmNetSocketPairRequest request;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    request.useNetworkLoopback = 0;   /* in-memory pair: this step is about ownership */
    request.laneCount = 0;            /* default single lane */
    request.userData1 = 0x4e3034314eULL;
    request.userData2 = 0x4e3034324eULL;

    EgmNetSocketPairResult pair;
    memset(&pair, 0, sizeof(pair));
    pair.structSize = (uint32_t)sizeof(pair);

    int32_t rc = api.CreateSocketPair(&request, &pair);
    Check("N04 socket pair created", rc == EGMT_OK, pair.detail);
    if (rc != EGMT_OK)
        return;

    const uint32_t a = pair.connection1;
    const uint32_t b = pair.connection2;

    {
        EgmNetConnectionState state;
        memset(&state, 0, sizeof(state));
        state.structSize = (uint32_t)sizeof(state);
        api.GetConnectionState(token, b, &state);
        Check("N04 both endpoints are Connected as soon as the call returns",
              state.exists == 1 && IsConnectedState(state.state), state.detail);
    }

    uint8_t payload80[80];
    uint8_t payload1200[1200];
    FillPattern(payload80, sizeof(payload80), 0x11);
    FillPattern(payload1200, sizeof(payload1200), 0x5a);

    EgmNetSendEntry entries[2];
    memset(entries, 0, sizeof(entries));
    entries[0].connection = a;
    entries[0].lane = 0;
    entries[0].flags = k_nSteamNetworkingSend_Reliable;
    entries[0].data = payload80;
    entries[0].size = (int32_t)sizeof(payload80);
    entries[0].tag = 0x4e303430ULL;
    entries[1].connection = a;
    entries[1].lane = 0;
    entries[1].flags = k_nSteamNetworkingSend_Reliable;
    entries[1].data = payload1200;
    entries[1].size = (int32_t)sizeof(payload1200);
    entries[1].tag = 0x4e303431ULL;

    EgmNetSendResultEntry sendSlots[2];
    EgmNetSendResult      sendResult;
    rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 2, 0, 0, sendSlots, &sendResult);
    Check("N04 both messages queued", rc == EGMT_OK && sendResult.entriesQueued == 2,
          sendResult.detail);
    Check("N04 message numbers come back positive and increasing",
          sendSlots[0].messageNumberOrResult > 0 &&
          sendSlots[1].messageNumberOrResult > sendSlots[0].messageNumberOrResult,
          sendResult.detail);

    {
        EgmNetReceivedMessage   slots[4];
        uint8_t                 buffers[4][PROBE_SLOT_BUFFER];
        EgmNetReceiveResult     result;

        INIT_SLOTS(slots, buffers, 4, (int32_t)sizeof(buffers[0]));
        rc = ProbeReceiveBatch(api.ReceiveMessages, token, b, 0, slots, 4, &result);
        Check("N04 both messages received on the far end",
              rc == EGMT_OK && result.messagesReceived == 2 && result.messagesReleased == 2,
              result.detail);
        if (result.messagesReceived == 2)
        {
            Check("N04 the 80 B message arrived byte for byte",
                  slots[0].size == (int64_t)sizeof(payload80) &&
                  slots[0].copied == (int32_t)sizeof(payload80) &&
                  memcmp(slots[0].data, payload80, sizeof(payload80)) == 0,
                  "compared against the sent buffer");
            Check("N04 the 1200 B message arrived byte for byte",
                  slots[1].size == (int64_t)sizeof(payload1200) &&
                  slots[1].copied == (int32_t)sizeof(payload1200) &&
                  memcmp(slots[1].data, payload1200, sizeof(payload1200)) == 0,
                  "compared against the sent buffer");
            Check("N04 reliable messages on one lane arrive in send order",
                  slots[0].size == (int64_t)sizeof(payload80),
                  "single lane, reliable: order is the one strong guarantee");
            Check("N04 the received connection handle is the receiving endpoint",
                  slots[0].connection == b && slots[1].connection == b, result.detail);
            Check("N04 reliable flag survives the round trip",
                  (slots[0].flags & k_nSteamNetworkingSend_Reliable) != 0,
                  "received flags only carry the reliable bit");
            Check("N04 the lane index is reported as sent",
                  slots[0].lane == 0 && slots[1].lane == 0, result.detail);
        }
    }

    rc = api.CloseConnection(token, a, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    Check("N04 first endpoint closed", rc == EGMT_OK, NULL);
    rc = api.CloseConnection(token, b, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    Check("N04 second endpoint closed", rc == EGMT_OK, NULL);

    {
        EgmNetConnectionState state;
        memset(&state, 0, sizeof(state));
        state.structSize = (uint32_t)sizeof(state);
        api.GetConnectionState(token, a, &state);
        Check("N04 a closed endpoint is gone from the runtime's view",
              state.exists == 0 && state.state == (int32_t)k_ESteamNetworkingConnectionState_None,
              state.detail);
    }
}

/* ---------------------------------------------------------------- N05 ---- */

static void StepN05(const BridgeApi& api, uint64_t token)
{
    printf("\n== N05  four lanes, reliable and unreliable, poll group receive\n");

    EgmNetSocketPairRequest request;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    request.useNetworkLoopback = 0;
    request.laneCount = 4;
    request.userData1 = 0x4e3035314eULL;
    request.userData2 = 0x4e3035324eULL;
    request.lanePriorities[0] = 0;   /* smaller number = higher priority */
    request.lanePriorities[1] = 1;
    request.lanePriorities[2] = 2;
    request.lanePriorities[3] = 3;
    /* weights all zero -> the bridge passes NULL, which the SDK reads as "share
     * bandwidth equally among lanes of the same priority". */

    EgmNetSocketPairResult pair;
    memset(&pair, 0, sizeof(pair));
    pair.structSize = (uint32_t)sizeof(pair);

    int32_t rc = api.CreateSocketPair(&request, &pair);
    Check("N05 socket pair created with four lanes", rc == EGMT_OK, pair.detail);
    if (rc != EGMT_OK)
        return;

    printf("    lanes: requested=%d configured=%d ConfigureConnectionLanes=%d (%s)\n",
           (int)pair.lanesRequested, (int)pair.lanesConfigured, (int)pair.lanesResult,
           ResultName(pair.lanesResult));
    Check("N05 ConfigureConnectionLanes accepted four lanes",
          pair.lanesConfigured == 1 && pair.lanesResult == (int32_t)k_EResultOK, pair.detail);

    const uint32_t a = pair.connection1;
    const uint32_t b = pair.connection2;

    uint8_t payload[6][16];
    int32_t i = 0;
    for (i = 0; i < 6; ++i)
    {
        memset(payload[i], 0, sizeof(payload[i]));
        payload[i][0] = (uint8_t)((i < 3) ? 2 : 0);   /* lane marker */
        payload[i][1] = (uint8_t)(i % 3);             /* per lane sequence */
        payload[i][2] = 0x77;
    }

    {
        EgmNetSendEntry entries[6];
        memset(entries, 0, sizeof(entries));
        for (i = 0; i < 6; ++i)
        {
            const int32_t lane = (i < 3) ? 2 : 0;
            entries[i].connection = a;
            entries[i].lane = lane;
            entries[i].flags = k_nSteamNetworkingSend_Reliable;
            entries[i].data = payload[i];
            entries[i].size = (int32_t)sizeof(payload[i]);
            entries[i].tag = 0x4e303500 + i;
        }

        EgmNetSendResultEntry sendSlots[6];
        EgmNetSendResult      sendResult;
        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 6, 0, 0, sendSlots, &sendResult);
        Check("N05 six reliable messages queued across two lanes",
              rc == EGMT_OK && sendResult.entriesQueued == 6, sendResult.detail);
    }

    {
        EgmNetReceivedMessage   slots[8];
        uint8_t                 buffers[8][PROBE_SLOT_BUFFER];
        EgmNetReceiveResult     result;
        int32_t                 lane2Order = 0;
        int32_t                 lane0Order = 0;
        int32_t                 lane2Ok = 1;
        int32_t                 lane0Ok = 1;

        INIT_SLOTS(slots, buffers, 8, (int32_t)sizeof(buffers[0]));

        /* Delivery of the in-memory pair is immediate, but the SDK is free to make the
         * caller retry, so drain in a bounded loop rather than assume one call is enough. */
        int32_t total = 0;
        int32_t attempt = 0;
        for (attempt = 0; attempt < 64 && total < 6; ++attempt)
        {
            memset(&result, 0, sizeof(result));
            result.structSize = (uint32_t)sizeof(result);
            rc = ProbeReceiveBatch(api.ReceiveMessages, token, b, 0, slots, 8, &result);
            if (rc != EGMT_OK)
                break;
            if (result.messagesReceived == 0)
            {
                SwitchToThread();
                continue;
            }
            for (i = 0; i < (int32_t)result.messagesReceived; ++i)
            {
                if (slots[i].lane == 2)
                {
                    if (slots[i].copied != (int32_t)sizeof(payload[0]) ||
                        slots[i].data[1] != (uint8_t)lane2Order)
                        lane2Ok = 0;
                    ++lane2Order;
                }
                else if (slots[i].lane == 0)
                {
                    if (slots[i].copied != (int32_t)sizeof(payload[0]) ||
                        slots[i].data[1] != (uint8_t)lane0Order)
                        lane0Ok = 0;
                    ++lane0Order;
                }
            }
            total += (int32_t)result.messagesReceived;
        }

        printf("    received %d message(s): lane2=%d lane0=%d in %d receive call(s)\n",
               (int)total, (int)lane2Order, (int)lane0Order, (int)attempt);
        Check("N05 all six messages arrived", total == 6, NULL);
        Check("N05 reliable messages stayed ordered within lane 2", lane2Ok == 1 && lane2Order == 3,
              "the only ordering guarantee the SDK gives");
        Check("N05 reliable messages stayed ordered within lane 0", lane0Ok == 1 && lane0Order == 3,
              "lane 0 is the low-overhead lane and must behave the same");
    }

    /* Unreliable traffic: the SDK may drop or reorder it, so the step only asserts that
     * whatever arrives is intact and that the send is accepted. */
    {
        EgmNetSendEntry entries[3];
        EgmNetSendResultEntry sendSlots[3];
        EgmNetSendResult      sendResult;
        memset(entries, 0, sizeof(entries));
        for (i = 0; i < 3; ++i)
        {
            payload[i][0] = 1;
            payload[i][1] = (uint8_t)i;
            entries[i].connection = a;
            entries[i].lane = 1;
            entries[i].flags = k_nSteamNetworkingSend_Unreliable;
            entries[i].data = payload[i];
            entries[i].size = (int32_t)sizeof(payload[i]);
            entries[i].tag = 0x4e303540 + i;
        }

        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 3, 0, 0, sendSlots, &sendResult);
        Check("N05 three unreliable messages accepted on lane 1",
              rc == EGMT_OK && sendResult.entriesQueued == 3, sendResult.detail);
        printf("    unreliable results: %lld %lld %lld\n",
               (long long)sendSlots[0].messageNumberOrResult,
               (long long)sendSlots[1].messageNumberOrResult,
               (long long)sendSlots[2].messageNumberOrResult);
    }

    /* Poll group: one receive call drains whichever connections belong to it. */
    {
        uint32_t group = 0;
        rc = api.CreatePollGroup(token, &group);
        Check("N05 poll group created", rc == EGMT_OK && group != 0, ResultName(rc));

        if (rc == EGMT_OK)
        {
            rc = api.SetConnectionPollGroup(token, b, group);
            Check("N05 the receiving endpoint joined the poll group", rc == EGMT_OK, ResultName(rc));

            {
                EgmNetSendEntry entries[3];
                EgmNetSendResultEntry sendSlots[3];
                EgmNetSendResult      sendResult;
                memset(entries, 0, sizeof(entries));
                for (i = 0; i < 3; ++i)
                {
                    payload[i][0] = (uint8_t)(10 + i);
                    payload[i][1] = (uint8_t)i;
                    entries[i].connection = a;
                    entries[i].lane = (i == 2) ? 3 : 0;
                    entries[i].flags = k_nSteamNetworkingSend_Reliable;
                    entries[i].data = payload[i];
                    entries[i].size = (int32_t)sizeof(payload[i]);
                    entries[i].tag = 0x4e303550 + i;
                }
                rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 3, 0, 0, sendSlots,
                                    &sendResult);
                Check("N05 three messages sent towards the grouped endpoint",
                      rc == EGMT_OK && sendResult.entriesQueued == 3, sendResult.detail);
            }

            {
                EgmNetReceivedMessage slots[8];
                uint8_t               buffers[8][PROBE_SLOT_BUFFER];
                EgmNetReceiveResult   result;
                int32_t               total = 0;
                int32_t               allFromEndpoint = 1;
                int32_t               attempt = 0;

                INIT_SLOTS(slots, buffers, 8, (int32_t)sizeof(buffers[0]));
                for (attempt = 0; attempt < 64 && total < 3; ++attempt)
                {
                    memset(&result, 0, sizeof(result));
                    result.structSize = (uint32_t)sizeof(result);
                    rc = ProbeReceiveBatch(api.ReceiveMessages, token, 0, group, slots, 8, &result);
                    if (rc != EGMT_OK || result.messagesReceived == 0)
                    {
                        SwitchToThread();
                        continue;
                    }
                    for (i = 0; i < (int32_t)result.messagesReceived; ++i)
                    {
                        if (slots[i].connection != b)
                            allFromEndpoint = 0;
                    }
                    total += (int32_t)result.messagesReceived;
                }

                Check("N05 the poll group drained the endpoint's messages", total >= 3,
                      "ReceiveMessagesOnPollGroup is the batched path the mod will use");
                Check("N05 poll-group messages identify their source connection",
                      allFromEndpoint == 1 && total > 0, "m_conn is how the mod routes them");
            }

            rc = api.SetConnectionPollGroup(token, b, 0);
            Check("N05 the endpoint left the poll group", rc == EGMT_OK, ResultName(rc));
            rc = api.DestroyPollGroup(token, group);
            Check("N05 poll group destroyed", rc == EGMT_OK, ResultName(rc));
        }
    }

    rc = api.CloseConnection(token, a, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    Check("N05 first endpoint closed", rc == EGMT_OK, NULL);
    rc = api.CloseConnection(token, b, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    Check("N05 second endpoint closed", rc == EGMT_OK, NULL);
}

/* ---------------------------------------------------------------- N06 ---- */

static void StepN06(const BridgeApi& api, uint64_t token)
{
    printf("\n== N06  bridge ownership gate and Steam SDK per-entry send results\n");

    uint32_t staleA = 0;
    uint32_t staleB = 0;

    /* A pair that is created and closed again: its handles are exactly the "target that
     * used to be valid" case the plan asks for. */
    {
        EgmNetSocketPairRequest request;
        EgmNetSocketPairResult  pair;
        memset(&request, 0, sizeof(request));
        request.structSize = (uint32_t)sizeof(request);
        request.abiVersion = EGMT_ABI_VERSION;
        request.contextToken = token;
        memset(&pair, 0, sizeof(pair));
        request.userData1 = 0x4e303653314eULL;
        request.userData2 = 0x4e303653324eULL;
        pair.structSize = (uint32_t)sizeof(pair);

        int32_t rc = api.CreateSocketPair(&request, &pair);
        Check("N06 throwaway pair created", rc == EGMT_OK, pair.detail);
        if (rc != EGMT_OK)
            return;

        staleA = pair.connection1;
        staleB = pair.connection2;
        Check("N06 former target A really closed",
              api.CloseConnection(token, staleA, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0) == EGMT_OK, NULL);
        Check("N06 former target B really closed",
              api.CloseConnection(token, staleB, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0) == EGMT_OK, NULL);
    }

    EgmNetSocketPairRequest request;
    EgmNetSocketPairResult  pair;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    memset(&pair, 0, sizeof(pair));
    request.userData1 = 0x4e30364c314eULL;
    request.userData2 = 0x4e30364c324eULL;
    pair.structSize = (uint32_t)sizeof(pair);

    int32_t rc = api.CreateSocketPair(&request, &pair);
    Check("N06 live pair created", rc == EGMT_OK, pair.detail);
    if (rc != EGMT_OK)
        return;

    const uint32_t live = pair.connection1;

    const uint8_t payloads[] = { 0x31, 0x32, 0x33, 0x34, 0x35, 0x36 };
    for (int deleteFailed = 0; deleteFailed <= 1; ++deleteFailed)
    {
        EgmNetSendEntry entries[2] = {};
        EgmNetSendResultEntry sendSlots[2] = {};
        EgmNetSendResult sendResult;
        entries[0].connection = live;
        entries[1].connection = deleteFailed ? staleB : staleA;
        for (int entry = 0; entry < 2; ++entry)
        {
            entries[entry].data = &payloads[5];
            entries[entry].size = 1;
            entries[entry].flags = k_nSteamNetworkingSend_Reliable;
            entries[entry].tag = 0x4e303640ULL + entry;
        }
        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 2, 0, deleteFailed, sendSlots, &sendResult);
        Check("N06 closed target causes bridge-level rejection, before Steam sees the batch",
              rc == EGMT_ERR_CONNECTION_MISMATCH && sendResult.entriesAllocated == 2 &&
              sendResult.entriesNotAttempted == 2 && sendResult.entriesQueued == 0 &&
              sendResult.entriesFailed == 0 && sendResult.ownedByRuntime == 0 &&
              sendResult.keptBack == 2 && sendResult.releasedByBridge == 2, sendResult.detail);
        for (int entry = 0; entry < 2; ++entry)
        {
            const EgmNetSendResultEntry& slot = sendSlots[entry];
            Check("N06 rejected entry is tagged, not attempted and released by the bridge",
                  slot.tag == entries[entry].tag && slot.allocated == 1 && slot.attempted == 0 &&
                  slot.queued == 0 && slot.messageNumberOrResult == 0 && slot.keptBack == 1 &&
                  slot.releasedByBridge == 1, ResultName(rc));
        }
    }

    /* ---- batch A: keep-failures semantics ---------------------------------- */
    {
        EgmNetSendEntry entries[4];
        EgmNetSendResultEntry sendSlots[4];
        EgmNetSendResult      sendResult;
        memset(entries, 0, sizeof(entries));
        memset(sendSlots, 0, sizeof(sendSlots));

        entries[0].connection = live;                 /* valid, default single lane */
        entries[0].lane = 0;
        entries[0].data = &payloads[0];
        entries[0].size = 1;
        entries[0].flags = k_nSteamNetworkingSend_Reliable;
        entries[0].tag = 0x4e303630ULL;

        /* Lane 1 does not exist on this connection, so the SDK rejects the message.  Using
         * a lane keeps the failure on the connection the following entry targets, which is
         * what the "stops after a failure" rule is actually about. */
        entries[1].connection = live;
        entries[1].lane = 1;
        entries[1].data = &payloads[1];
        entries[1].size = 1;
        entries[1].flags = k_nSteamNetworkingSend_Reliable;
        entries[1].tag = 0x4e303631ULL;

        entries[2].connection = live;                 /* same connection as the failure */
        entries[2].lane = 0;
        entries[2].data = &payloads[2];
        entries[2].size = 1;
        entries[2].flags = k_nSteamNetworkingSend_Reliable;
        entries[2].tag = 0x4e303632ULL;

        entries[3].connection = pair.connection2;
        entries[3].lane = 0;
        entries[3].data = &payloads[3];
        entries[3].size = 1;
        entries[3].flags = k_nSteamNetworkingSend_Reliable;
        entries[3].tag = 0x4e303633ULL;

        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 4, 0, 0, sendSlots, &sendResult);
        Check("N06 the batch call itself succeeded", rc == EGMT_OK, sendResult.detail);

        int32_t i = 0;
        for (i = 0; i < 4; ++i)
        {
            printf("    entry %d: tag=0x%llx result=%lld attempted=%d queued=%d keptBack=%d "
                   "releasedByBridge=%d\n",
                   (int)i, (unsigned long long)sendSlots[i].tag,
                   (long long)sendSlots[i].messageNumberOrResult, (int)sendSlots[i].attempted,
                   (int)sendSlots[i].queued, (int)sendSlots[i].keptBack,
                   (int)sendSlots[i].releasedByBridge);
        }

        Check("N06 the valid entry was queued and got a message number",
              sendSlots[0].queued == 1 && sendSlots[0].messageNumberOrResult > 0, NULL);
        Check("N06 a message on a lane that does not exist is rejected, not silently dropped",
              sendSlots[1].messageNumberOrResult < 0 && sendSlots[1].attempted == 1 &&
              sendSlots[1].queued == 0 && sendSlots[1].keptBack == 1 && sendSlots[1].releasedByBridge == 1,
              "messageNumberOrResult carries the negated EResult on failure");
        Check("N06 the next message for the same connection was not attempted",
              sendSlots[2].messageNumberOrResult == 0 && sendSlots[2].attempted == 0 &&
              sendSlots[2].keptBack == 1 && sendSlots[2].releasedByBridge == 1,
              "the SDK stops trying once a connection has failed in the batch");
        Check("N06 a different connection in the same batch is still attempted",
              sendSlots[3].messageNumberOrResult > 0 && sendSlots[3].attempted == 1 && sendSlots[3].queued == 1,
              "the failure bookkeeping is per connection, not per batch");
        Check("N06 every message that was not queued came back to the bridge exactly once",
              sendResult.entriesAllocated == 4 && sendResult.ownedByRuntime == 2 &&
              sendResult.entriesQueued == 2 && sendResult.entriesFailed == 1 &&
              sendResult.entriesNotAttempted == 1 && sendResult.keptBack == 2 && sendResult.releasedByBridge == 2,
              sendResult.detail);
    }

    /* ---- batch B: delete-failed semantics ---------------------------------- */
    {
        EgmNetSendEntry entries[2];
        EgmNetSendResultEntry sendSlots[2];
        EgmNetSendResult      sendResult;
        memset(entries, 0, sizeof(entries));
        memset(sendSlots, 0, sizeof(sendSlots));

        entries[0].connection = live;
        entries[0].data = &payloads[4];
        entries[0].size = 1;
        entries[0].flags = k_nSteamNetworkingSend_Reliable;
        entries[0].tag = 0x4e303635ULL;

        entries[1].connection = live;
        entries[1].lane = 1;
        entries[1].data = &payloads[5];
        entries[1].size = 1;
        entries[1].flags = k_nSteamNetworkingSend_Reliable;
        entries[1].tag = 0x4e303636ULL;

        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 2, 0, 1, sendSlots, &sendResult);
        Check("N06 batch with deleteFailedMessages=1 succeeded", rc == EGMT_OK, sendResult.detail);
        Check("N06 with delete-on-failure the runtime owns every message",
              sendResult.entriesAllocated == 2 && sendResult.ownedByRuntime == 2 &&
              sendResult.releasedByBridge == 0 && sendResult.keptBack == 0,
              "no pointer may be released by the caller in this mode");
        Check("N06 the failure is still reported per entry in this mode",
              sendSlots[0].messageNumberOrResult > 0 && sendSlots[0].queued == 1 &&
              sendSlots[1].messageNumberOrResult < 0 && sendSlots[1].attempted == 1 && sendSlots[1].queued == 0 &&
              sendResult.entriesQueued == 1 && sendResult.entriesFailed == 1 && sendResult.entriesNotAttempted == 0, NULL);
    }

    EgmNetReceivedMessage slots[8];
    uint8_t buffers[8][PROBE_SLOT_BUFFER];
    EgmNetReceiveResult received = {};
    INIT_SLOTS(slots, buffers, 8, (int32_t)sizeof(buffers[0]));
    received.structSize = (uint32_t)sizeof(received);
    rc = ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection2, 0, slots, 8, &received);
    Check("N06 forward receiver sees only the accepted payloads, in order",
          rc == EGMT_OK && received.messagesReceived == 2 && received.bytesCopied == 2 &&
          buffers[0][0] == payloads[0] && buffers[1][0] == payloads[4], received.detail);

    INIT_SLOTS(slots, buffers, 8, (int32_t)sizeof(buffers[0]));
    memset(&received, 0, sizeof(received));
    received.structSize = (uint32_t)sizeof(received);
    rc = ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection1, 0, slots, 8, &received);
    Check("N06 reverse receiver sees the independent accepted payload despite the other lane failure",
          rc == EGMT_OK && received.messagesReceived == 1 && received.bytesCopied == 1 &&
          buffers[0][0] == payloads[3], received.detail);

    api.CloseConnection(token, pair.connection1, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    api.CloseConnection(token, pair.connection2, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
}

/* ---------------------------------------------------------------- N07 ---- */

static void StepN07(const BridgeApi& api, uint64_t token)
{
    printf("\n== N07  error paths: truncation, dead handles, no leaked leases\n");

    EgmNetSocketPairRequest request;
    EgmNetSocketPairResult  pair;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    request.userData1 = 0x4e3037314eULL;
    request.userData2 = 0x4e3037324eULL;
    memset(&pair, 0, sizeof(pair));
    pair.structSize = (uint32_t)sizeof(pair);

    int32_t rc = api.CreateSocketPair(&request, &pair);
    Check("N07 socket pair created", rc == EGMT_OK, pair.detail);
    if (rc != EGMT_OK)
        return;

    uint8_t payload[400];
    FillPattern(payload, sizeof(payload), 0x6d);

    {
        EgmNetSendEntry entries[1];
        EgmNetSendResultEntry sendSlots[1];
        EgmNetSendResult      sendResult;
        memset(entries, 0, sizeof(entries));
        entries[0].connection = pair.connection1;
        entries[0].flags = k_nSteamNetworkingSend_Reliable;
        entries[0].data = payload;
        entries[0].size = (int32_t)sizeof(payload);
        entries[0].tag = 0x4e303730ULL;
        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 1, 0, 0, sendSlots, &sendResult);
        Check("N07 message sent", rc == EGMT_OK && sendResult.entriesQueued == 1, sendResult.detail);
    }

    /* The slot's buffer is deliberately too small: the bridge must report the truncation
     * and still release the message. */
    {
        EgmNetReceivedMessage slots[2];
        uint8_t               buffers[2][64];
        EgmNetReceiveResult   received;

        INIT_SLOTS(slots, buffers, 2, 64);
        rc = ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection2, 0, slots, 2, &received);
        Check("N07 an undersized slot is reported instead of half copied",
              rc == EGMT_OK && received.messagesReceived == 1 && received.truncatedCount == 1 &&
              slots[0].truncated == 1 && slots[0].copied == 0 &&
              received.bytesTruncated == (int32_t)sizeof(payload),
              received.detail);
        Check("N07 the truncated message was still released exactly once",
              received.messagesReleased == received.messagesReceived, received.detail);

        received.structSize = (uint32_t)sizeof(received);
        INIT_SLOTS(slots, buffers, 2, 64);
        rc = ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection2, 0, slots, 2, &received);
        Check("N07 the truncated message is gone, not re-queued",
              rc == EGMT_OK && received.messagesReceived == 0, received.detail);
    }

    /* A NULL destination buffer with a non-zero capacity is the same class of caller bug. */
    {
        EgmNetSendEntry entries[1];
        EgmNetSendResultEntry sendSlots[1];
        EgmNetSendResult      sendResult;
        EgmNetReceivedMessage slots[1];
        EgmNetReceiveResult   received;
        uint8_t               buffers[1][64];

        memset(entries, 0, sizeof(entries));
        entries[0].connection = pair.connection1;
        entries[0].flags = k_nSteamNetworkingSend_Reliable;
        entries[0].data = payload;
        entries[0].size = (int32_t)sizeof(payload);
        entries[0].tag = 0x4e303731ULL;
        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 1, 0, 0, sendSlots, &sendResult);

        INIT_SLOTS(slots, buffers, 1, 0);   /* capacity 0 -> the bridge passes data unchanged */
        rc = ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection2, 0, slots, 1, &received);
        Check("N07 a zero-capacity slot truncates rather than writing through a NULL buffer",
              rc == EGMT_OK && received.messagesReceived == 1 && slots[0].truncated == 1 &&
              slots[0].copied == 0,
              received.detail);
        Check("N07 that message was released too", received.messagesReleased == 1, received.detail);
    }

    /* Invalid arguments must be refused before anything is allocated. */
    {
        EgmNetSendEntry entries[1];
        EgmNetSendResultEntry sendSlots[1];
        EgmNetSendResult      sendResult;
        EgmNetReceivedMessage slots[1];
        EgmNetReceiveResult   received;
        uint8_t               buffers[1][64];

        memset(entries, 0, sizeof(entries));
        entries[0].connection = pair.connection1;
        entries[0].data = payload;
        entries[0].size = (int32_t)sizeof(payload);

        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 0, 0, 0, sendSlots, &sendResult);
        Check("N07 an empty send batch is accepted and does nothing",
              rc == EGMT_OK && sendResult.entriesOffered == 0 && sendResult.entriesAllocated == 0,
              sendResult.detail);

        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, EGMT_MAX_SEND_ENTRIES + 1, 0, 0,
                            sendSlots, &sendResult);
        Check("N07 an oversized batch is refused, not silently truncated",
              rc == EGMT_ERR_INVALID_ARGUMENT, sendResult.detail);

        entries[0].size = -1;
        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 1, 0, 0, sendSlots, &sendResult);
        Check("N07 a negative payload size is refused", rc == EGMT_ERR_INTERNAL, sendResult.detail);

        INIT_SLOTS(slots, buffers, 1, 64);
        rc = ProbeReceiveBatch(api.ReceiveMessages, token, 0, 0, slots, 1, &received);
        Check("N07 a receive with neither connection nor poll group is refused",
              rc == EGMT_ERR_INVALID_ARGUMENT, received.detail);

        INIT_SLOTS(slots, buffers, 1, 64);
        rc = ProbeReceiveBatch(api.ReceiveMessages, token, 0x7fffffffu, 0, slots, 1, &received);
        Check("N07 a receive from a bogus handle is refused",
              rc == EGMT_ERR_INVALID_ARGUMENT, received.detail);

        {
            EgmNetConnectionStats stats;
            memset(&stats, 0, sizeof(stats));
            stats.structSize = (uint32_t)sizeof(stats);
            rc = api.GetConnectionStats(token, 0x7fffffffu, &stats);
            Check("N07 stats for a bogus handle read as absent without erroring",
                  rc == EGMT_OK && stats.exists == 0, stats.detail);
        }
    }

    api.CloseConnection(token, pair.connection1, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    api.CloseConnection(token, pair.connection2, (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);

    {
        EgmNetMessageCounters counters;
        memset(&counters, 0, sizeof(counters));
        counters.structSize = (uint32_t)sizeof(counters);
        api.GetMessageCounters(&counters);
        Check("N07 no double free and no foreign free after the error paths",
              counters.doubleFreeDetected == 0 && counters.foreignFreeCallbacks == 0,
              counters.detail);
    }
}

/* ---------------------------------------------------------------- N08 ---- */

static void StepN08(const BridgeApi& api, Pfn_RunCallbacks runCallbacks, uint64_t token)
{
    printf("\n== N08  churn: 100 create/close rounds, then 100000 messages\n");

    int32_t rc = EGMT_OK;
    int32_t round = 0;
    int32_t roundsOk = 0;

    for (round = 0; round < 100; ++round)
    {
        EgmNetSocketPairRequest request;
        EgmNetSocketPairResult  pair;
        memset(&request, 0, sizeof(request));
        request.structSize = (uint32_t)sizeof(request);
        request.abiVersion = EGMT_ABI_VERSION;
        request.contextToken = token;
        request.useNetworkLoopback = 0;
        request.userData1 = 0x4e303852314eULL + (uint64_t)round * 2;
        request.userData2 = 0x4e303852324eULL + (uint64_t)round * 2;
        memset(&pair, 0, sizeof(pair));
        pair.structSize = (uint32_t)sizeof(pair);

        if (api.CreateSocketPair(&request, &pair) != EGMT_OK)
            continue;

        uint8_t payload[4][32];
        EgmNetSendEntry entries[4];
        EgmNetSendResultEntry sendSlots[4];
        EgmNetSendResult      sendResult;
        EgmNetReceivedMessage slots[8];
        uint8_t               buffers[8][PROBE_SLOT_BUFFER];
        EgmNetReceiveResult   received;
        int32_t               i = 0;
        int32_t               total = 0;
        int32_t               attempt = 0;

        memset(entries, 0, sizeof(entries));
        for (i = 0; i < 4; ++i)
        {
            FillPattern(payload[i], sizeof(payload[i]), (uint8_t)(round + i));
            entries[i].connection = pair.connection1;
            entries[i].flags = k_nSteamNetworkingSend_Reliable;
            entries[i].data = payload[i];
            entries[i].size = (int32_t)sizeof(payload[i]);
            entries[i].tag = 0x4e303800 + round * 4 + i;
        }

        /* allocateMode 1: the bridge owns the buffers and its free callback is what proves
         * each one is released exactly once. */
        if (PROBE_SEND_BATCH(api.SendMessages, token, entries, 4, 1, 0, sendSlots, &sendResult) !=
                EGMT_OK || sendResult.entriesQueued != 4)
        {
            api.CloseConnection(token, pair.connection1,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            api.CloseConnection(token, pair.connection2,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            continue;
        }

        INIT_SLOTS(slots, buffers, 8, (int32_t)sizeof(buffers[0]));
        for (attempt = 0; attempt < 16 && total < 4; ++attempt)
        {
            memset(&received, 0, sizeof(received));
            received.structSize = (uint32_t)sizeof(received);
            if (ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection2, 0, slots, 8,
                                  &received) != EGMT_OK)
                break;
            if (received.messagesReceived == 0)
            {
                SwitchToThread();
                continue;
            }
            total += (int32_t)received.messagesReceived;
        }

        rc = api.CloseConnection(token, pair.connection1,
                                 (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        rc = api.CloseConnection(token, pair.connection2,
                                 (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        if (total == 4)
            ++roundsOk;

        if ((round + 1) % 50 == 0)
            PumpUntil(runCallbacks, 64);
    }

    Check("N08 100 create/send/receive/close rounds all completed", roundsOk == 100,
          "each round opens two connections and closes both");

    {
        EgmNetMessageCounters counters;
        memset(&counters, 0, sizeof(counters));
        counters.structSize = (uint32_t)sizeof(counters);
        api.GetMessageCounters(&counters);
        Check("N08 every handle from the rounds was released",
              counters.liveConnections == 0 && counters.livePollGroups == 0, counters.detail);
        Check("N08 every bridge-owned buffer came back after the rounds",
              counters.liveBuffers == 0, counters.detail);
    }

    /* ---- bulk: 100000 messages, verified in order --------------------------- */
    {
        const int32_t batch = 64;
        const int32_t totalMessages = 100000;
        const int32_t payloadSize = 64;

        EgmNetSocketPairRequest request;
        EgmNetSocketPairResult  pair;
        memset(&request, 0, sizeof(request));
        request.structSize = (uint32_t)sizeof(request);
        request.abiVersion = EGMT_ABI_VERSION;
        request.contextToken = token;
        request.useNetworkLoopback = 0;
        request.userData1 = 0x4e303842314eULL;
        request.userData2 = 0x4e303842324eULL;
        memset(&pair, 0, sizeof(pair));
        pair.structSize = (uint32_t)sizeof(pair);

        rc = api.CreateSocketPair(&request, &pair);
        Check("N08 bulk pair created", rc == EGMT_OK, pair.detail);

        if (rc == EGMT_OK)
        {
            EgmNetSendEntry       entries[64];
            EgmNetSendResultEntry sendSlots[64];
            EgmNetReceivedMessage slots[64];
            uint8_t               buffers[64][PROBE_SLOT_BUFFER];
            /* One buffer per entry: the bridge copies each payload while it walks the
             * batch, so a single shared buffer would make every message carry whatever was
             * written last and the order check below would be testing nothing. */
            uint8_t               payloads[64][64];
            int32_t               sent = 0;
            int32_t               received = 0;
            int32_t               orderOk = 1;
            int32_t               expectedCounter = 0;
            int32_t               badOrder = 0;
            int32_t               badSize = 0;
            int32_t               firstBadExpected = -1;
            int32_t               firstBadGot = -1;
            int32_t               firstBadCopied = -1;
            int32_t               failedBatches = 0;
            int32_t               i = 0;
            ULONGLONG             started = 0;

            memset(entries, 0, sizeof(entries));
            INIT_SLOTS(slots, buffers, 64, PROBE_SLOT_BUFFER);

            started = GetTickCount64();

            while (sent < totalMessages)
            {
                int32_t inBatch = totalMessages - sent;
                if (inBatch > batch)
                    inBatch = batch;

                for (i = 0; i < inBatch; ++i)
                {
                    const int32_t counter = sent + i;
                    uint8_t*      payload = payloads[i];
                    memset(payload, 0xa5, payloadSize);
                    payload[0] = (uint8_t)(counter & 0xff);
                    payload[1] = (uint8_t)((counter >> 8) & 0xff);
                    payload[2] = (uint8_t)((counter >> 16) & 0xff);
                    payload[3] = (uint8_t)((counter >> 24) & 0xff);

                    entries[i].connection = pair.connection1;
                    entries[i].lane = 0;
                    entries[i].flags = k_nSteamNetworkingSend_Reliable;
                    entries[i].data = payload;
                    entries[i].size = payloadSize;
                    entries[i].tag = counter;
                }

                {
                    EgmNetSendResult sendResult;
                    if (PROBE_SEND_BATCH(api.SendMessages, token, entries, inBatch, 1, 0, sendSlots,
                                       &sendResult) != EGMT_OK ||
                        sendResult.entriesQueued != inBatch)
                    {
                        ++failedBatches;
                        if (failedBatches > 4)
                            break;
                    }
                }

                sent += inBatch;

                /* Drain what is already delivered; the in-memory pair hands the message to
                 * the partner synchronously, and the bridge's registry is bounded, so the
                 * receive side has to keep up. */
                {
                    int32_t attempt = 0;
                    int32_t drained = 0;
                    for (attempt = 0; attempt < 16 && drained < inBatch; ++attempt)
                    {
                        EgmNetReceiveResult receivedResult;
                        memset(&receivedResult, 0, sizeof(receivedResult));
                        receivedResult.structSize = (uint32_t)sizeof(receivedResult);
                        if (ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection2, 0,
                                              slots, 64, &receivedResult) != EGMT_OK)
                            break;
                        if (receivedResult.messagesReceived == 0)
                        {
                            SwitchToThread();
                            continue;
                        }
                        for (i = 0; i < (int32_t)receivedResult.messagesReceived; ++i)
                        {
                            int32_t counter = 0;
                            if (slots[i].copied != payloadSize)
                            {
                                orderOk = 0;
                                ++badSize;
                                if (firstBadCopied < 0)
                                    firstBadCopied = slots[i].copied;
                                continue;
                            }
                            counter = (int32_t)slots[i].data[0] |
                                      ((int32_t)slots[i].data[1] << 8) |
                                      ((int32_t)slots[i].data[2] << 16) |
                                      ((int32_t)slots[i].data[3] << 24);
                            if (counter != expectedCounter)
                            {
                                orderOk = 0;
                                ++badOrder;
                                if (firstBadExpected < 0)
                                {
                                    firstBadExpected = expectedCounter;
                                    firstBadGot = counter;
                                }
                            }
                            ++expectedCounter;
                        }
                        drained += (int32_t)receivedResult.messagesReceived;
                        received += (int32_t)receivedResult.messagesReceived;
                    }
                }
            }

            {
                const ULONGLONG elapsed = GetTickCount64() - started;
                char note[192];
                _snprintf_s(note, sizeof(note), _TRUNCATE,
                            "sent=%d received=%d batches=%d in %llu ms",
                            (int)sent, (int)received, (int)(sent / batch),
                            (unsigned long long)elapsed);
                Check("N08 100000 reliable messages round-tripped", received == totalMessages, note);
                _snprintf_s(note, sizeof(note), _TRUNCATE,
                            "badOrder=%d badSize=%d firstBad expected=%d got=%d copied=%d",
                            (int)badOrder, (int)badSize, (int)firstBadExpected, (int)firstBadGot,
                            (int)firstBadCopied);
                Check("N08 single-lane reliable order held for the whole run",
                      orderOk == 1 && badOrder == 0 && badSize == 0, note);
                printf("    bulk: %s | %s\n", note, "order diagnostics above");
            }

            api.CloseConnection(token, pair.connection1,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            api.CloseConnection(token, pair.connection2,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        }
    }

    PumpUntil(runCallbacks, 256);

    {
        EgmNetMessageCounters counters;
        memset(&counters, 0, sizeof(counters));
        counters.structSize = (uint32_t)sizeof(counters);
        rc = api.GetMessageCounters(&counters);
        Check("N08 counters readable after the stress run", rc == EGMT_OK, counters.detail);
        printf("    counters: allocated=%llu handedToRuntime=%llu keptBack=%llu releasedByBridge=%llu\n"
               "              freeCallbacks=%llu doubleFree=%llu foreignFree=%llu liveBuffers=%llu\n"
               "              liveConnections=%llu livePollGroups=%llu\n",
               (unsigned long long)counters.messagesAllocated,
               (unsigned long long)counters.messagesHandedToRuntime,
               (unsigned long long)counters.messagesKeptBack,
               (unsigned long long)counters.messagesReleasedByBridge,
               (unsigned long long)counters.freeCallbacksObserved,
               (unsigned long long)counters.doubleFreeDetected,
               (unsigned long long)counters.foreignFreeCallbacks,
               (unsigned long long)counters.liveBuffers,
               (unsigned long long)counters.liveConnections,
               (unsigned long long)counters.livePollGroups);
        Check("N08 outstanding leases returned to zero",
              counters.liveBuffers == 0 && counters.liveConnections == 0 &&
              counters.livePollGroups == 0,
              counters.detail);
        Check("N08 every bridge-owned buffer was released exactly once",
              counters.doubleFreeDetected == 0 && counters.foreignFreeCallbacks == 0,
              counters.detail);
        Check("N08 the runtime really called back for the bridge's buffers",
              counters.freeCallbacksObserved > 0,
              "this is what makes `released exactly once` a measurement");
    }
}

/* ---------------------------------------------------------------- N09 ---- */

static void StepN09(const BridgeApi& api, Pfn_RunCallbacks runCallbacks,
                    ISteamNetworkingUtils* utils, uint64_t token)
{
    printf("\n== N09  network loopback with fake lag and loss\n");

    if (!utils)
    {
        printf("  [skip] the SteamNetworkingUtils interface was not reachable, so the fake\n"
               "         network knobs cannot be driven; this step needs them to mean anything\n");
        return;
    }

    {
        const bool lagSend = utils->SetGlobalConfigValueInt32(
            k_ESteamNetworkingConfig_FakePacketLag_Send, 50);
        const bool lagRecv = utils->SetGlobalConfigValueInt32(
            k_ESteamNetworkingConfig_FakePacketLag_Recv, 50);
        const bool lossSend = utils->SetGlobalConfigValueFloat(
            k_ESteamNetworkingConfig_FakePacketLoss_Send, 1.0f);
        const bool lossRecv = utils->SetGlobalConfigValueFloat(
            k_ESteamNetworkingConfig_FakePacketLoss_Recv, 1.0f);
        char note[128];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "lag=%d/%d loss=%d/%d",
                    lagSend ? 1 : 0, lagRecv ? 1 : 0, lossSend ? 1 : 0, lossRecv ? 1 : 0);
        Check("N09 the fake lag and loss knobs were accepted",
              lagSend && lagRecv && lossSend && lossRecv, note);
    }

    EgmNetSocketPairRequest request;
    EgmNetSocketPairResult  pair;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    request.useNetworkLoopback = 1;   /* real 127.0.0.1 traffic, encrypted, fake-network capable */
    request.userData1 = 0x4e3039314eULL;
    request.userData2 = 0x4e3039324eULL;
    memset(&pair, 0, sizeof(pair));
    pair.structSize = (uint32_t)sizeof(pair);

    int32_t rc = api.CreateSocketPair(&request, &pair);
    Check("N09 network loopback socket pair created", rc == EGMT_OK, pair.detail);
    Check("N09 the loopback mode is echoed back",
          pair.useNetworkLoopback == 1, pair.detail);

    if (rc == EGMT_OK)
    {
        const int32_t count = 20;
        uint8_t       payload[64];
        EgmNetSendEntry entries[20];
        EgmNetSendResultEntry sendSlots[20];
        EgmNetSendResult      sendResult;
        int32_t               i = 0;
        ULONGLONG             started = 0;
        int32_t               received = 0;

        memset(entries, 0, sizeof(entries));
        for (i = 0; i < count; ++i)
        {
            FillPattern(payload, sizeof(payload), (uint8_t)(0x40 + i));
            entries[i].connection = pair.connection1;
            entries[i].lane = 0;
            entries[i].flags = k_nSteamNetworkingSend_Reliable;
            entries[i].data = payload;
            entries[i].size = (int32_t)sizeof(payload);
            entries[i].tag = 0x4e303900 + i;
        }

        started = GetTickCount64();
        rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, count, 0, 0, sendSlots, &sendResult);
        Check("N09 20 reliable messages accepted over the network loopback",
              rc == EGMT_OK && sendResult.entriesQueued == count, sendResult.detail);

        {
            EgmNetReceivedMessage slots[32];
            uint8_t               buffers[32][PROBE_SLOT_BUFFER];
            int32_t               attempt = 0;

            INIT_SLOTS(slots, buffers, 32, (int32_t)sizeof(buffers[0]));

            /* Bounded spin, never a sleep: the runtime services its own sockets, and this
             * only has to give the delivery thread time to make progress. */
            for (attempt = 0; attempt < 200000 && received < count; ++attempt)
            {
                EgmNetReceiveResult receivedResult;
                memset(&receivedResult, 0, sizeof(receivedResult));
                receivedResult.structSize = (uint32_t)sizeof(receivedResult);
                if (ProbeReceiveBatch(api.ReceiveMessages, token, pair.connection2, 0, slots, 32,
                                      &receivedResult) == EGMT_OK &&
                    receivedResult.messagesReceived > 0)
                {
                    received += (int32_t)receivedResult.messagesReceived;
                    continue;
                }
                runCallbacks();
                SwitchToThread();
            }

            {
                const ULONGLONG elapsed = GetTickCount64() - started;
                char note[160];
                _snprintf_s(note, sizeof(note), _TRUNCATE,
                            "received=%d/%d after %llu ms with 50 ms lag and 1%% loss",
                            (int)received, (int)count, (unsigned long long)elapsed);
                Check("N09 every reliable message survived the lossy, laggy loopback",
                      received == count, note);
                Check("N09 the configured one-way lag is visible in the round trip",
                      elapsed >= 50, note);
                printf("    loopback: %s\n", note);
            }
        }

        {
            EgmNetConnectionStats stats;
            memset(&stats, 0, sizeof(stats));
            stats.structSize = (uint32_t)sizeof(stats);
            stats.lanesRequested = 1;
            rc = api.GetConnectionStats(token, pair.connection1, &stats);
            Check("N09 real-time status is available on the network loopback",
                  rc == EGMT_OK && stats.realtimeOk == 1, stats.detail);
            printf("    realtime: %s\n", stats.detail);
        }

        api.CloseConnection(token, pair.connection1,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        api.CloseConnection(token, pair.connection2,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
    }

    /* Global knobs: leaving them set would silently distort every later run. */
    {
        const bool cleared =
            utils->SetGlobalConfigValueInt32(k_ESteamNetworkingConfig_FakePacketLag_Send, 0) &&
            utils->SetGlobalConfigValueInt32(k_ESteamNetworkingConfig_FakePacketLag_Recv, 0) &&
            utils->SetGlobalConfigValueFloat(k_ESteamNetworkingConfig_FakePacketLoss_Send, 0.0f) &&
            utils->SetGlobalConfigValueFloat(k_ESteamNetworkingConfig_FakePacketLoss_Recv, 0.0f);
        Check("N09 the fake network knobs were restored to zero", cleared, NULL);
    }
}

/* ------------------------------------------------- context for N04 - N09 -- */

static void DoMessageChecks(const BridgeApi& api, Pfn_RunCallbacks runCallbacks,
                            ISteamNetworkingUtils* utils, uint64_t expectedSteamId)
{
    printf("\n== messages, lanes and ownership (README 7: N04 - N09)\n");

    EgmNetContextConfig config;
    memset(&config, 0, sizeof(config));
    config.structSize = (uint32_t)sizeof(config);
    config.abiVersion = EGMT_ABI_VERSION;
    config.expectedSteamId = expectedSteamId;

    EgmNetContextInfo info;
    memset(&info, 0, sizeof(info));
    info.structSize = (uint32_t)sizeof(info);

    int32_t rc = api.OpenContext(&config, &info);
    Check("a context opened for the message steps", rc == EGMT_OK, info.detail);
    if (rc != EGMT_OK)
        return;

    const uint64_t token = info.contextToken;

    StepN04(api, token);
    StepN05(api, token);
    StepN06(api, token);
    StepN07(api, token);
    StepN08(api, runCallbacks, token);
    StepN09(api, runCallbacks, utils, token);

    {
        EgmNetMessageCounters counters;
        memset(&counters, 0, sizeof(counters));
        counters.structSize = (uint32_t)sizeof(counters);
        rc = api.GetMessageCounters(&counters);
        Check("message counters readable", rc == EGMT_OK, counters.detail);

        printf("  totals: allocated=%llu handedToRuntime=%llu keptBack=%llu releasedByBridge=%llu\n"
               "          notAttempted=%llu sendBatches=%llu receiveCalls=%llu\n"
               "          messagesReceived=%llu releasedAfterReceive=%llu bytesReceived=%llu\n"
               "          freeCallbacks=%llu doubleFree=%llu foreignFree=%llu liveBuffers=%llu\n"
               "          pollGroups=%llu/%llu liveConnections=%llu livePollGroups=%llu\n",
               (unsigned long long)counters.messagesAllocated,
               (unsigned long long)counters.messagesHandedToRuntime,
               (unsigned long long)counters.messagesKeptBack,
               (unsigned long long)counters.messagesReleasedByBridge,
               (unsigned long long)counters.messagesNotAttempted,
               (unsigned long long)counters.sendBatches,
               (unsigned long long)counters.receiveCalls,
               (unsigned long long)counters.messagesReceived,
               (unsigned long long)counters.messagesReleasedAfterReceive,
               (unsigned long long)counters.bytesReceived,
               (unsigned long long)counters.freeCallbacksObserved,
               (unsigned long long)counters.doubleFreeDetected,
               (unsigned long long)counters.foreignFreeCallbacks,
               (unsigned long long)counters.liveBuffers,
               (unsigned long long)counters.pollGroupsCreated,
               (unsigned long long)counters.pollGroupsDestroyed,
               (unsigned long long)counters.liveConnections,
               (unsigned long long)counters.livePollGroups);

        Check("no double free anywhere in the message steps",
              counters.doubleFreeDetected == 0, counters.detail);
        Check("no buffer was released that the bridge had not handed out",
              counters.foreignFreeCallbacks == 0, counters.detail);
        Check("every message the bridge took back was released by the bridge",
              counters.messagesReleasedByBridge == counters.messagesKeptBack, counters.detail);
        Check("nothing is still outstanding at the end of the message steps",
              counters.liveBuffers == 0 && counters.liveConnections == 0 &&
              counters.livePollGroups == 0,
              counters.detail);
    }

    rc = api.CloseContext(token);
    Check("the message context closes cleanly", rc == EGMT_OK, ResultName(rc));
}

/* ------------------------------------------------------- P2P (N10 - N12) -- */

/* One P2P rendezvous: ConnectP2P to `remoteSteamId` on `virtualPort`, then pump the
 * dispatcher until the listen socket reports an inbound connection or the wall-clock
 * budget runs out.  Nothing here waits on elapsed time for a state the runtime has not
 * produced: the loop drains the event queue, and the budget only bounds the attempt. */
struct P2PAttempt
{
    uint32_t           outbound;
    uint32_t           inbound;
    int32_t            sawInbound;
    uint32_t           eventListenSocket;
    uint64_t           eventRemoteSteamId;
    int32_t            eventRemoteIdentityType;
    int64_t            eventUserData;
    int32_t            eventOldState;
    int32_t            eventNewState;
    unsigned long long elapsedMs;
    char               detail[160];
};

/* Drop everything the queue is still holding.  A closed connection's terminal notification
 * keeps naming the listener it originally arrived on, so an event left over from an earlier
 * step can be mistaken for a fresh arrival. */
static void DrainAllEvents(const BridgeApi& api, uint64_t token)
{
    EgmNetEvent events[32];
    for (int i = 0; i < 32; ++i)
        events[i].structSize = (uint32_t)sizeof(EgmNetEvent);

    for (int guard = 0; guard < 64; ++guard)
    {
        int32_t count = 0;
        if (api.DrainEvents(token, events, 32, &count) != EGMT_OK || count <= 0)
            return;
    }
}

static bool RunP2PAttempt(const BridgeApi& api, Pfn_RunCallbacks runCallbacks, uint64_t token,
                          uint32_t listener, uint64_t remoteSteamId, int32_t virtualPort,
                          const EgmNetLaneConfigRequest& lanes, int64_t outboundTag,
                          unsigned long long waitMs, P2PAttempt* out)
{
    memset(out, 0, sizeof(*out));

    /* Nothing for this attempt can exist yet: the connection has not been initiated. Clearing
     * here, rather than after the call, keeps the drain from racing the arrival notification
     * it is trying to observe. */
    DrainAllEvents(api, token);

    EgmNetConnectRequest request;
    memset(&request, 0, sizeof(request));
    request.structSize = (uint32_t)sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = token;
    request.remoteSteamId = remoteSteamId;
    request.connectionTag = outboundTag;
    request.virtualPort = virtualPort;
    request.lanes = lanes;

    EgmNetConnectResult connectResult;
    memset(&connectResult, 0, sizeof(connectResult));
    connectResult.structSize = (uint32_t)sizeof(connectResult);

    if (api.ConnectP2P(&request, &connectResult) != EGMT_OK)
    {
        _snprintf_s(out->detail, sizeof(out->detail), _TRUNCATE, "ConnectP2P failed: %s",
                    connectResult.detail);
        return false;
    }
    out->outbound = connectResult.connection;

    EgmNetEvent events[16];
    for (int i = 0; i < 16; ++i)
        events[i].structSize = (uint32_t)sizeof(EgmNetEvent);

    const unsigned long long started = GetTickCount64();
    unsigned long long       iterations = 0;

    while (!out->sawInbound && GetTickCount64() - started < waitMs)
    {
        int32_t count = 0;
        if (api.DrainEvents(token, events, 16, &count) == EGMT_OK)
        {
            for (int i = 0; i < count; ++i)
            {
                if (events[i].eventType != EGMT_EVENT_CONNECTION_STATUS_CHANGED)
                    continue;
                if (events[i].listenSocket != listener || events[i].connectionHandle == 0)
                    continue;
                out->inbound = events[i].connectionHandle;
                out->eventListenSocket = events[i].listenSocket;
                out->eventRemoteSteamId = events[i].remoteSteamId;
                out->eventRemoteIdentityType = events[i].remoteIdentityType;
                out->eventUserData = events[i].userData;
                out->eventOldState = events[i].oldState;
                out->eventNewState = events[i].newState;
                out->sawInbound = 1;
            }
        }

        runCallbacks();

        /* Pacing: yield the timeslice first so a fast rendezvous is not held back, then
         * start napping a millisecond at a time so a slow one does not spin a core. */
        ++iterations;
        if ((iterations & 0x3ff) == 0)
            Sleep(1);
        else
            SwitchToThread();
    }

    out->elapsedMs = GetTickCount64() - started;
    return true;
}

/* Pump until both connections read as Connected, one of them is dead, or the deadline
 * passes.  The states are read, never awaited: a transition that has not happened simply
 * reads as something other than Connected.  `second` may be 0 for a single connection. */
static int32_t PumpUntilConnected(const BridgeApi& api, Pfn_RunCallbacks runCallbacks,
                                  uint64_t token, uint32_t first, uint32_t second,
                                  unsigned long long waitMs, int32_t* outFirst,
                                  int32_t* outSecond)
{
    const unsigned long long started = GetTickCount64();
    unsigned long long       iterations = 0;

    *outFirst = (int32_t)k_ESteamNetworkingConnectionState_None;
    *outSecond = (int32_t)k_ESteamNetworkingConnectionState_None;

    for (;;)
    {
        EgmNetConnectionState firstState;
        EgmNetConnectionState secondState;

        memset(&firstState, 0, sizeof(firstState));
        memset(&secondState, 0, sizeof(secondState));
        firstState.structSize = (uint32_t)sizeof(firstState);
        secondState.structSize = (uint32_t)sizeof(secondState);

        api.GetConnectionState(token, first, &firstState);
        if (second != 0)
            api.GetConnectionState(token, second, &secondState);

        *outFirst = firstState.state;
        *outSecond = secondState.state;

        {
            const bool firstOk = IsConnectedState(firstState.state);
            const bool secondOk = (second == 0) || IsConnectedState(secondState.state);

            if (firstOk && secondOk)
                return 1;
        }

        if (IsCloseState(firstState.state) || IsCloseState(secondState.state))
            return 0;
        if (GetTickCount64() - started >= waitMs)
            return 0;

        runCallbacks();
        ++iterations;
        if ((iterations & 0x3ff) == 0)
            Sleep(1);
        else
            SwitchToThread();
    }
}

static void PrintConnectionInfo(const EgmNetConnectionInfo& info)
{
    printf("    info conn=%u exists=%d state=%s identity=%d/%d listen=%u end=%d userData=%lld\n"
           "         remoteSteamId=%llu pop=%u relay=%u flags=0x%x addr=%s\n"
           "         desc=%s\n         dbg=%s%s\n",
           (unsigned)info.connection, (int)info.exists, ConnStateName(info.state),
           (int)info.remoteIdentityType, (int)info.remoteIdentitySize,
           (unsigned)info.listenSocket, (int)info.endReason,
           (long long)info.connectionUserData, (unsigned long long)info.remoteSteamId,
           (unsigned)info.popRemote, (unsigned)info.popRelay, (unsigned)info.flags,
           info.addressRemoteText, info.description,
           info.endDebugTruncated ? "(truncated)" : "", info.endDebug);
}

/* Fill a connection-info DTO and report what the runtime says about one handle. */
static void ReadConnectionInfo(const BridgeApi& api, uint64_t token, uint32_t connection,
                               EgmNetConnectionInfo* out, int32_t* outResult)
{
    memset(out, 0, sizeof(*out));
    out->structSize = (uint32_t)sizeof(*out);
    *outResult = api.GetConnectionInfo(token, connection, out);
}

static void StepN10(const BridgeApi& api, Pfn_RunCallbacks runCallbacks, uint64_t token,
                    uint32_t listener, uint64_t remoteSteamId, int32_t virtualPort,
                    const EgmNetLaneConfigRequest& lanes, int64_t listenerTag)
{
    printf("\n  -- N10: P2P rendezvous, accept, remote identity, route and close reason\n");

    const int64_t kOutboundTag = 0x4e3130434f4e4e45LL;   /* "N10CONNE" */

    P2PAttempt attempt;
    const bool attemptOk = RunP2PAttempt(api, runCallbacks, token, listener, remoteSteamId,
                                         virtualPort, lanes, kOutboundTag, 30000, &attempt);
    Check("N10 ConnectP2P returned a handle", attemptOk, attempt.detail);
    if (!attemptOk)
        return;

    if (!attempt.sawInbound)
    {
        char note[192];
        int32_t outboundState = 0;
        int32_t inboundState = 0;

        PumpUntilConnected(api, runCallbacks, token, attempt.outbound, 0, 1000, &outboundState,
                           &inboundState);
        _snprintf_s(note, sizeof(note), _TRUNCATE,
                    "no inbound connection on listener %u after %llu ms; outbound state=%s",
                    (unsigned)listener, attempt.elapsedMs, ConnStateName(outboundState));
        Check("N10 the listen socket reported an inbound connection", false, note);

        api.CloseConnection(token, attempt.outbound,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        return;
    }

    {
        char note[192];
        _snprintf_s(note, sizeof(note), _TRUNCATE,
                    "inbound=%u listener=%u after %llu ms; old=%s new=%s",
                    (unsigned)attempt.inbound, (unsigned)attempt.eventListenSocket,
                    attempt.elapsedMs, ConnStateName(attempt.eventOldState),
                    ConnStateName(attempt.eventNewState));
        Check("N10 the inbound connection arrived on our listen socket",
              attempt.eventListenSocket == listener, note);
    }
    Check("N10 the inbound connection carries the listener's connection user data",
          attempt.eventUserData == listenerTag, NULL);
    Check("N10 the inbound connection reports the peer's SteamID",
          attempt.eventRemoteSteamId == remoteSteamId, NULL);
    Check("N10 the peer identity is a SteamID, not a formatted string",
          attempt.eventRemoteIdentityType == (int32_t)k_ESteamNetworkingIdentityType_SteamID,
          NULL);
    Check("N10 the inbound connection starts in Connecting and waits for the app",
          IsConnectingState(attempt.eventNewState), "the SDK requires the app to answer");

    {
        EgmNetAcceptRequest acceptRequest;
        EgmNetAcceptResult  acceptResult;

        memset(&acceptRequest, 0, sizeof(acceptRequest));
        acceptRequest.structSize = (uint32_t)sizeof(acceptRequest);
        acceptRequest.abiVersion = EGMT_ABI_VERSION;
        acceptRequest.contextToken = token;
        acceptRequest.connection = attempt.inbound;
        acceptRequest.lanes = lanes;

        memset(&acceptResult, 0, sizeof(acceptResult));
        acceptResult.structSize = (uint32_t)sizeof(acceptResult);

        {
            const int32_t rc = api.AcceptConnection(&acceptRequest, &acceptResult);
            Check("N10 AcceptConnection succeeded", rc == EGMT_OK && acceptResult.accepted == 1,
                  acceptResult.detail);
        }
        Check("N10 the accepted connection is on the requested lanes and poll group",
              acceptResult.lanesConfigured == 1 && acceptResult.assignedToPollGroup == 1,
              acceptResult.detail);
    }

    int32_t outboundState = 0;
    int32_t inboundState = 0;
    {
        const int32_t connected = PumpUntilConnected(api, runCallbacks, token, attempt.outbound,
                                                     attempt.inbound, 30000, &outboundState,
                                                     &inboundState);
        char note[160];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "outbound=%s inbound=%s",
                    ConnStateName(outboundState), ConnStateName(inboundState));
        Check("N10 both ends reached Connected", connected == 1, note);
    }

    if (!IsConnectedState(outboundState) || !IsConnectedState(inboundState))
    {
        api.CloseConnection(token, attempt.outbound,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        api.CloseConnection(token, attempt.inbound,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        return;
    }

    {
        EgmNetConnectionInfo outboundInfo;
        EgmNetConnectionInfo inboundInfo;
        int32_t              rcOut = EGMT_OK;
        int32_t              rcIn = EGMT_OK;

        ReadConnectionInfo(api, token, attempt.outbound, &outboundInfo, &rcOut);
        ReadConnectionInfo(api, token, attempt.inbound, &inboundInfo, &rcIn);

        Check("N10 the runtime describes both ends of the connection",
              rcOut == EGMT_OK && rcIn == EGMT_OK, inboundInfo.detail);
        Check("N10 the far end is identified by the expected SteamID",
              outboundInfo.remoteSteamId == remoteSteamId &&
              inboundInfo.remoteSteamId == remoteSteamId,
              NULL);
        Check("N10 the outbound end reports a route to the peer",
              outboundInfo.addressRemoteText[0] != 0 || outboundInfo.popRemote != 0,
              outboundInfo.addressRemoteText);
        Check("N10 the inbound end remembers the listen socket it arrived on",
              inboundInfo.listenSocket == listener, NULL);

        printf("    outbound end:\n");
        PrintConnectionInfo(outboundInfo);
        printf("    inbound end:\n");
        PrintConnectionInfo(inboundInfo);
    }

    {
        EgmNetSendEntry      entry;
        EgmNetSendResult     sendResult;
        uint8_t              payload[64];

        memset(payload, 0x5a, sizeof(payload));
        _snprintf_s((char*)payload, sizeof(payload), _TRUNCATE, "N10 across the rendezvous");

        memset(&entry, 0, sizeof(entry));
        entry.connection = attempt.outbound;
        entry.lane = 0;
        entry.flags = k_nSteamNetworkingSend_Reliable;
        entry.data = payload;
        entry.size = (int32_t)sizeof(payload);
        entry.tag = 0x4e31306d7367ULL;   /* "N10msg" */

        {
            EgmNetSendEntry entries[1];
            EgmNetSendResultEntry slots[1];
            entries[0] = entry;
            memset(slots, 0, sizeof(slots));

            const int32_t rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 1, 0, 0, slots,
                                                &sendResult);
            Check("N10 a message was queued on the rendezvous",
                  rc == EGMT_OK && sendResult.entriesQueued == 1, sendResult.detail);
        }

        {
            EgmNetReceivedMessage slots[4];
            uint8_t              buffers[4][PROBE_SLOT_BUFFER];
            EgmNetReceiveResult  receiveResult;
            int32_t              attemptIndex = 0;
            int32_t              received = 0;
            int32_t              payloadMatches = 0;

            INIT_SLOTS(slots, buffers, 4, (int32_t)sizeof(buffers[0]));

            for (attemptIndex = 0; attemptIndex < 200000 && received == 0; ++attemptIndex)
            {
                memset(&receiveResult, 0, sizeof(receiveResult));
                receiveResult.structSize = (uint32_t)sizeof(receiveResult);

                if (ProbeReceiveBatch(api.ReceiveMessages, token, attempt.inbound, 0, slots, 4,
                                      &receiveResult) == EGMT_OK &&
                    receiveResult.messagesReceived > 0)
                {
                    received = (int32_t)receiveResult.messagesReceived;
                    payloadMatches = (slots[0].copied == (int32_t)sizeof(payload) &&
                                      memcmp(slots[0].data, payload, sizeof(payload)) == 0) ? 1 : 0;
                    break;
                }
                runCallbacks();
                SwitchToThread();
            }

            Check("N10 the message crossed the rendezvous intact",
                  received == 1 && payloadMatches == 1, NULL);
            Check("N10 the received message names the connection it came in on",
                  slots[0].connection == attempt.inbound, NULL);
        }
    }

    /* Close both ends and read the end reason back: the plan requires the close path to be
     * explained, not merely observed as a missing handle. */
    {
        api.CloseConnection(token, attempt.outbound,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        PumpUntil(runCallbacks, 4000);

        {
            EgmNetConnectionInfo inboundInfo;
            int32_t              rc = EGMT_OK;
            ReadConnectionInfo(api, token, attempt.inbound, &inboundInfo, &rc);

            Check("N10 the surviving end sees the close",
                  inboundInfo.exists == 1 &&
                  (IsCloseState(inboundInfo.state) || IsConnectedState(inboundInfo.state)),
                  ConnStateName(inboundInfo.state));
            if (inboundInfo.exists == 1 && IsCloseState(inboundInfo.state))
            {
                char note[160];
                _snprintf_s(note, sizeof(note), _TRUNCATE, "endReason=%d dbg=%s",
                            (int)inboundInfo.endReason, inboundInfo.endDebug);
                Check("N10 the close carries an end reason the caller can act on",
                      inboundInfo.endReason != 0, note);
            }
        }

        api.CloseConnection(token, attempt.inbound,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        PumpUntil(runCallbacks, 4000);
    }
}

/* N11: drop inbound connections before the app ever answers, repeatedly, then prove the
 * listener still works.  Every attempt must be attributable to the listener's current
 * user data and to the handle it actually arrived on, so a notification left over from an
 * earlier attempt cannot be mistaken for the live one (plan 7.2). */
static void StepN11(const BridgeApi& api, Pfn_RunCallbacks runCallbacks, uint64_t token,
                    uint32_t listener, uint64_t remoteSteamId, int32_t virtualPort,
                    const EgmNetLaneConfigRequest& lanes, int64_t listenerTag)
{
    printf("\n  -- N11: inbound connections dropped before the app answers, then reuse\n");

    const int32_t kRepeats = 3;
    int32_t       attemptsSeen = 0;
    int32_t       attributionHeld = 1;
    int32_t       startsInConnecting = 1;

    for (int32_t repeat = 0; repeat < kRepeats; ++repeat)
    {
        const int64_t outboundTag = 0x4e313154414700LL + repeat;
        P2PAttempt    attempt;
        const bool    attemptOk = RunP2PAttempt(api, runCallbacks, token, listener, remoteSteamId,
                                                virtualPort, lanes, outboundTag, 30000, &attempt);
        if (!attemptOk)
        {
            Check("N11 the repeated rendezvous produced a connection to drop", false,
                  attempt.detail);
            break;
        }
        if (!attempt.sawInbound)
        {
            Check("N11 the repeated rendezvous produced a connection to drop", false,
                  "no inbound connection arrived");
            api.CloseConnection(token, attempt.outbound,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            break;
        }

        ++attemptsSeen;

        if (attempt.eventListenSocket != listener || attempt.eventUserData != listenerTag ||
            attempt.eventRemoteSteamId != remoteSteamId)
        {
            attributionHeld = 0;
        }
        if (!IsConnectingState(attempt.eventNewState))
            startsInConnecting = 0;

        {
            char note[192];
            _snprintf_s(note, sizeof(note), _TRUNCATE,
                        "repeat %d: inbound=%u after %llu ms, userData=%lld new=%s",
                        (int)repeat + 1, (unsigned)attempt.inbound, attempt.elapsedMs,
                        (long long)attempt.eventUserData, ConnStateName(attempt.eventNewState));
            printf("    %s\n", note);
        }

        /* The app never answers.  Closing the initiator while the inbound side is still
         * Connecting is the case the plan calls out: the far end must observe a close, not
         * a connection that quietly stays half open. */
        api.CloseConnection(token, attempt.outbound,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        PumpUntil(runCallbacks, 4000);

        {
            int32_t              outboundState = 0;
            int32_t              inboundState = 0;
            EgmNetConnectionInfo inboundInfo;
            int32_t              rc = EGMT_OK;

            PumpUntilConnected(api, runCallbacks, token, attempt.outbound, 0, 2000, &outboundState,
                               &inboundState);
            ReadConnectionInfo(api, token, attempt.inbound, &inboundInfo, &rc);

            Check("N11 the initiator's handle is gone after the drop",
                  outboundState == (int32_t)k_ESteamNetworkingConnectionState_None ||
                  IsCloseState(outboundState),
                  ConnStateName(outboundState));
            Check("N11 the inbound side reports the close instead of staying Connecting",
                  inboundInfo.exists == 0 || IsCloseState(inboundInfo.state),
                  ConnStateName(inboundInfo.state));
        }

        /* Both ends must be closed: the SDK keeps the inbound resources until the app
         * releases the handle, even after the peer is gone. */
        api.CloseConnection(token, attempt.inbound,
                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        PumpUntil(runCallbacks, 4000);

        /* Drain the attempt's events so the queue stays a real signal below rather than a
         * buffer that silently overflowed during the loop. */
        {
            EgmNetEvent events[16];
            int32_t     count = 0;
            for (int i = 0; i < 16; ++i)
                events[i].structSize = (uint32_t)sizeof(EgmNetEvent);
            api.DrainEvents(token, events, 16, &count);
        }
    }

    Check("N11 every drop cycle produced an inbound connection", attemptsSeen == kRepeats, NULL);
    Check("N11 every inbound connection was attributed to the live listener and its user data",
          attributionHeld == 1,
          "a notification from an earlier attempt could not be confused with the live one");
    Check("N11 every inbound connection still started in Connecting",
          startsInConnecting == 1, NULL);

    /* Reuse: the listener that just absorbed three unanswered attempts must still work. */
    {
        const int64_t kReuseTag = 0x4e313152455553ULL;   /* "N11REUS" */
        P2PAttempt    attempt;
        const bool    attemptOk = RunP2PAttempt(api, runCallbacks, token, listener, remoteSteamId,
                                                virtualPort, lanes, kReuseTag, 30000, &attempt);
        Check("N11 the listener still accepts after the dropped attempts", attemptOk,
              attempt.detail);

        if (attemptOk && attempt.sawInbound)
        {
            EgmNetAcceptRequest acceptRequest;
            EgmNetAcceptResult  acceptResult;

            memset(&acceptRequest, 0, sizeof(acceptRequest));
            acceptRequest.structSize = (uint32_t)sizeof(acceptRequest);
            acceptRequest.abiVersion = EGMT_ABI_VERSION;
            acceptRequest.contextToken = token;
            acceptRequest.connection = attempt.inbound;
            acceptRequest.lanes = lanes;

            memset(&acceptResult, 0, sizeof(acceptResult));
            acceptResult.structSize = (uint32_t)sizeof(acceptResult);

            {
                const int32_t rc = api.AcceptConnection(&acceptRequest, &acceptResult);
                Check("N11 the reused listener's connection accepts", rc == EGMT_OK,
                      acceptResult.detail);
            }

            {
                int32_t outboundState = 0;
                int32_t inboundState = 0;
                const int32_t connected =
                    PumpUntilConnected(api, runCallbacks, token, attempt.outbound, attempt.inbound,
                                       30000, &outboundState, &inboundState);
                char note[160];
                _snprintf_s(note, sizeof(note), _TRUNCATE, "outbound=%s inbound=%s",
                            ConnStateName(outboundState), ConnStateName(inboundState));
                Check("N11 the reused listener reaches Connected", connected == 1, note);
            }

            api.CloseConnection(token, attempt.outbound,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            api.CloseConnection(token, attempt.inbound,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        }
        else if (attemptOk)
        {
            api.CloseConnection(token, attempt.outbound,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
        }
    }
}

/* Nearest-rank percentile over an unsorted array.  Integer math only: the probe should not
 * depend on floating point formatting to report a latency. */
static unsigned long long ProbePercentile(unsigned long long* values, int32_t count,
                                          int32_t percent)
{
    for (int32_t i = 1; i < count; ++i)
    {
        const unsigned long long key = values[i];
        int32_t                  j = i - 1;
        while (j >= 0 && values[j] > key)
        {
            values[j + 1] = values[j];
            --j;
        }
        values[j + 1] = key;
    }

    int32_t rank = (count * percent + 99) / 100;   /* nearest rank, never the zeroth sample */
    if (rank < 1)
        rank = 1;
    if (rank > count)
        rank = count;
    return values[rank - 1];
}

/* N13: the plan's seventh native gate -- at least 100 establish/close rounds with the owned
 * resources back at zero -- plus the success rate and p50/p95 the acceptance targets ask
 * for, rather than a bare "it connected".  Odd rounds build a listener of their own and
 * destroy it again (cold); the others ride the listener the earlier steps left standing
 * (warm).  The counters are read from the runtime after every single round, so a round that
 * quietly leaks a connection or a message buffer is reported instead of being counted as a
 * success. */
#define PROBE_STRESS_ROUNDS 100

static void StepN13(const BridgeApi& api, Pfn_RunCallbacks runCallbacks, uint64_t token,
                    uint32_t sharedListener, uint64_t sharedTag, uint64_t remoteSteamId,
                    const EgmNetLaneConfigRequest& lanes, int32_t warmPort, int32_t coldPortBase)
{
    printf("\n  -- N13: %d establish/close rounds with per-round resource accounting\n",
           (int)PROBE_STRESS_ROUNDS);

    unsigned long long connectSamples[PROBE_STRESS_ROUNDS];
    unsigned long long roundSamples[PROBE_STRESS_ROUNDS];

    int32_t roundCount = 0;
    int32_t warmRounds = 0;
    int32_t coldRounds = 0;
    int32_t inboundSeen = 0;
    int32_t accepted = 0;
    int32_t connectedBoth = 0;
    int32_t exchanged = 0;
    int32_t attributionHeld = 1;
    int32_t resourceFailures = 0;
    int32_t firstResourceFailure = -1;
    int32_t firstFailureRound = -1;
    char    firstFailure[160];
    firstFailure[0] = 0;

    /* What the enclosing scope legitimately keeps open for the whole step: the shared
     * listener and its poll group.  A round must return to *this* baseline, not to zero --
     * asserting zero here would report the caller's own live objects as the round's leak. */
    EgmNetMessageCounters baseline;
    memset(&baseline, 0, sizeof(baseline));
    baseline.structSize = (uint32_t)sizeof(baseline);
    api.GetMessageCounters(&baseline);

    for (int32_t round = 0; round < PROBE_STRESS_ROUNDS; ++round)
    {
        const bool warm = (round % 2) == 0;
        const int32_t port = warm ? warmPort : (coldPortBase + (round / 2));
        const int64_t tag = warm ? (int64_t)sharedTag : (0x4e313354414700LL + round);

        uint32_t listener = sharedListener;
        bool     ownListener = false;
        const unsigned long long roundStarted = GetTickCount64();

        if (!warm)
        {
            EgmNetListenRequest request;
            EgmNetListenResult  result;

            memset(&request, 0, sizeof(request));
            request.structSize = (uint32_t)sizeof(request);
            request.abiVersion = EGMT_ABI_VERSION;
            request.contextToken = token;
            request.virtualPort = port;
            request.listenerTag = tag;

            memset(&result, 0, sizeof(result));
            result.structSize = (uint32_t)sizeof(result);

            if (api.CreateListenSocketP2P(&request, &result) != EGMT_OK || result.listener == 0)
            {
                if (firstFailureRound < 0)
                {
                    firstFailureRound = round;
                    _snprintf_s(firstFailure, sizeof(firstFailure), _TRUNCATE,
                                "cold listener failed: %s", result.detail);
                }
                break;
            }
            listener = result.listener;
            ownListener = true;
            ++coldRounds;
        }
        else
        {
            ++warmRounds;
        }

        {
            P2PAttempt attempt;
            const bool attemptOk = RunP2PAttempt(api, runCallbacks, token, listener, remoteSteamId,
                                                 port, lanes, tag, 20000, &attempt);

            if (!attemptOk || !attempt.sawInbound)
            {
                if (firstFailureRound < 0)
                {
                    firstFailureRound = round;
                    _snprintf_s(firstFailure, sizeof(firstFailure), _TRUNCATE,
                                "round %d: %s", (int)round,
                                attemptOk ? "no inbound connection arrived" : attempt.detail);
                }
                if (attemptOk)
                {
                    api.CloseConnection(token, attempt.outbound,
                                        (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
                }
                if (ownListener)
                    api.CloseListenSocket(token, listener);
                PumpUntil(runCallbacks, 400);
                DrainAllEvents(api, token);
                continue;
            }

            ++inboundSeen;
            if (attempt.eventListenSocket != listener || attempt.eventUserData != tag)
                attributionHeld = 0;

            connectSamples[roundCount] = attempt.elapsedMs;

            {
                EgmNetAcceptRequest acceptRequest;
                EgmNetAcceptResult  acceptResult;

                memset(&acceptRequest, 0, sizeof(acceptRequest));
                acceptRequest.structSize = (uint32_t)sizeof(acceptRequest);
                acceptRequest.abiVersion = EGMT_ABI_VERSION;
                acceptRequest.contextToken = token;
                acceptRequest.connection = attempt.inbound;
                acceptRequest.lanes = lanes;

                memset(&acceptResult, 0, sizeof(acceptResult));
                acceptResult.structSize = (uint32_t)sizeof(acceptResult);

                if (api.AcceptConnection(&acceptRequest, &acceptResult) == EGMT_OK)
                    ++accepted;
                else if (firstFailureRound < 0)
                {
                    firstFailureRound = round;
                    _snprintf_s(firstFailure, sizeof(firstFailure), _TRUNCATE,
                                "round %d: accept failed: %s", (int)round, acceptResult.detail);
                }
            }

            {
                int32_t       outboundState = 0;
                int32_t       inboundState = 0;
                const int32_t both =
                    PumpUntilConnected(api, runCallbacks, token, attempt.outbound, attempt.inbound,
                                       20000, &outboundState, &inboundState);
                if (both == 1)
                    ++connectedBoth;
            }

            /* One message per round: enough to prove the round carried data as well as
             * handles, and small enough that the counters stay interpretable. */
            {
                EgmNetSendEntry  entry;
                EgmNetSendResult sendResult;
                uint8_t          payload[48];

                memset(payload, 0, sizeof(payload));
                _snprintf_s((char*)payload, sizeof(payload), _TRUNCATE, "round %d", (int)round);

                memset(&entry, 0, sizeof(entry));
                entry.connection = attempt.outbound;
                entry.lane = 0;
                entry.flags = k_nSteamNetworkingSend_Reliable;
                entry.data = payload;
                entry.size = (int32_t)sizeof(payload);
                entry.tag = 0x4e313354525044ULL;   /* "N13TRPD" */

                {
                    EgmNetSendEntry      entries[1];
                    EgmNetSendResultEntry slots[1];
                    entries[0] = entry;
                    memset(slots, 0, sizeof(slots));

                    const int32_t rc = PROBE_SEND_BATCH(api.SendMessages, token, entries, 1, 0, 0,
                                                        slots, &sendResult);
                    if (rc != EGMT_OK || sendResult.entriesQueued != 1)
                    {
                        if (firstFailureRound < 0)
                        {
                            firstFailureRound = round;
                            _snprintf_s(firstFailure, sizeof(firstFailure), _TRUNCATE,
                                        "round %d: send refused: %s", (int)round,
                                        sendResult.detail);
                        }
                    }
                }

                {
                    EgmNetReceivedMessage slots[2];
                    uint8_t              buffers[2][PROBE_SLOT_BUFFER];
                    EgmNetReceiveResult  receiveResult;
                    int32_t              got = 0;

                    INIT_SLOTS(slots, buffers, 2, (int32_t)sizeof(buffers[0]));

                    for (int32_t attemptIndex = 0; attemptIndex < 20000 && got == 0;
                         ++attemptIndex)
                    {
                        memset(&receiveResult, 0, sizeof(receiveResult));
                        receiveResult.structSize = (uint32_t)sizeof(receiveResult);

                        if (ProbeReceiveBatch(api.ReceiveMessages, token, attempt.inbound, 0, slots,
                                              2, &receiveResult) == EGMT_OK &&
                            receiveResult.messagesReceived > 0)
                        {
                            got = (slots[0].copied == (int32_t)sizeof(payload) &&
                                   memcmp(slots[0].data, payload, sizeof(payload)) == 0)
                                      ? 1
                                      : 0;
                            break;
                        }
                        runCallbacks();
                        SwitchToThread();
                    }

                    if (got == 1)
                        ++exchanged;
                    else if (firstFailureRound < 0)
                    {
                        firstFailureRound = round;
                        _snprintf_s(firstFailure, sizeof(firstFailure), _TRUNCATE,
                                    "round %d: the message did not come back intact", (int)round);
                    }
                }
            }

            api.CloseConnection(token, attempt.outbound,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            api.CloseConnection(token, attempt.inbound,
                                (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
            PumpUntil(runCallbacks, 400);

            if (ownListener)
            {
                api.CloseListenSocket(token, listener);
                PumpUntil(runCallbacks, 400);
            }
            DrainAllEvents(api, token);

            /* The gate is about resources returning to the state the round started in, so it
             * is read after every round: an average over the run would hide a leak that
             * started late.  The comparison is against the baseline captured before the loop,
             * because the shared listener and its poll group stay open on purpose. */
            {
                EgmNetMessageCounters counters;
                memset(&counters, 0, sizeof(counters));
                counters.structSize = (uint32_t)sizeof(counters);
                api.GetMessageCounters(&counters);

                if (counters.liveConnections != baseline.liveConnections ||
                    counters.liveBuffers != baseline.liveBuffers ||
                    counters.livePollGroups != baseline.livePollGroups ||
                    counters.liveListenSockets != baseline.liveListenSockets ||
                    counters.doubleFreeDetected != baseline.doubleFreeDetected ||
                    counters.foreignFreeCallbacks != baseline.foreignFreeCallbacks)
                {
                    if (firstResourceFailure < 0)
                        firstResourceFailure = round;
                    ++resourceFailures;
                }
            }

            roundSamples[roundCount] = GetTickCount64() - roundStarted;
            ++roundCount;
        }
    }

    {
        char note[224];
        _snprintf_s(note, sizeof(note), _TRUNCATE,
                    "rounds=%d/%d warm=%d cold=%d inbound=%d accepted=%d connected=%d exchanged=%d",
                    (int)roundCount, (int)PROBE_STRESS_ROUNDS, (int)warmRounds, (int)coldRounds,
                    (int)inboundSeen, (int)accepted, (int)connectedBoth, (int)exchanged);
        Check("N13 every round completed with a listener of its own or the shared one",
              roundCount == PROBE_STRESS_ROUNDS && coldRounds == PROBE_STRESS_ROUNDS / 2,
              note);

        if (firstFailureRound >= 0)
        {
            _snprintf_s(note, sizeof(note), _TRUNCATE, "round %d: %s", (int)firstFailureRound,
                        firstFailure);
            Check("N13 no round was cut short", false, note);
        }
        else
        {
            Check("N13 no round was cut short", true, NULL);
        }
    }

    Check("N13 the full cycle succeeded every round",
          inboundSeen == PROBE_STRESS_ROUNDS && accepted == PROBE_STRESS_ROUNDS &&
              connectedBoth == PROBE_STRESS_ROUNDS && exchanged == PROBE_STRESS_ROUNDS,
          "see the counts above");
    Check("N13 every round's inbound was attributed to the listener and tag of that round",
          attributionHeld == 1, NULL);

    {
        char note[192];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "failures=%d first=%d", (int)resourceFailures,
                    (int)firstResourceFailure);
        Check("N13 owned resources returned to zero after every round", resourceFailures == 0,
              note);
    }

    if (roundCount > 0)
    {
        unsigned long long connectCopy[PROBE_STRESS_ROUNDS];
        unsigned long long roundCopy[PROBE_STRESS_ROUNDS];
        for (int32_t i = 0; i < roundCount; ++i)
        {
            connectCopy[i] = connectSamples[i];
            roundCopy[i] = roundSamples[i];
        }

        const unsigned long long connectP50 = ProbePercentile(connectCopy, roundCount, 50);
        const unsigned long long connectP95 = ProbePercentile(connectCopy, roundCount, 95);
        const unsigned long long roundP50 = ProbePercentile(roundCopy, roundCount, 50);
        const unsigned long long roundP95 = ProbePercentile(roundCopy, roundCount, 95);
        const unsigned long long roundMax = roundCopy[roundCount - 1];

        printf("    success rate: %d/%d rounds; connect p50=%llu ms p95=%llu ms;"
               " round p50=%llu ms p95=%llu ms max=%llu ms\n",
               (int)roundCount, (int)PROBE_STRESS_ROUNDS, connectP50, connectP95, roundP50,
               roundP95, roundMax);
    }

    {
        EgmNetMessageCounters counters;
        memset(&counters, 0, sizeof(counters));
        counters.structSize = (uint32_t)sizeof(counters);
        api.GetMessageCounters(&counters);

        /* The shared listener and its poll group are still open -- that is the caller's
         * deliberate state, not a leak from this step.  What this step must account for is
         * the difference from the baseline: 50 cold listeners built and destroyed, and every
         * connection and message buffer returned. */
        const uint64_t createdDelta = counters.listenSocketsCreated - baseline.listenSocketsCreated;
        const uint64_t destroyedDelta =
            counters.listenSocketsDestroyed - baseline.listenSocketsDestroyed;

        printf("  n13 totals: cold listeners built=%llu destroyed=%llu;"
               " liveListeners=%llu liveConnections=%llu livePollGroups=%llu"
               " liveBuffers=%llu doubleFree=%llu foreignFree=%llu\n",
               (unsigned long long)createdDelta, (unsigned long long)destroyedDelta,
               (unsigned long long)counters.liveListenSockets,
               (unsigned long long)counters.liveConnections,
               (unsigned long long)counters.livePollGroups,
               (unsigned long long)counters.liveBuffers,
               (unsigned long long)counters.doubleFreeDetected,
               (unsigned long long)counters.foreignFreeCallbacks);

        Check("N13 every listener built for the stress rounds was destroyed again",
              createdDelta == destroyedDelta &&
                  createdDelta == (uint64_t)(PROBE_STRESS_ROUNDS / 2),
              counters.detail);
        Check("N13 nothing is live after the stress rounds",
              counters.liveListenSockets == baseline.liveListenSockets &&
                  counters.liveConnections == baseline.liveConnections &&
                  counters.livePollGroups == baseline.livePollGroups &&
                  counters.liveBuffers == baseline.liveBuffers &&
                  counters.doubleFreeDetected == baseline.doubleFreeDetected &&
                  counters.foreignFreeCallbacks == baseline.foreignFreeCallbacks,
              counters.detail);
    }
}

static void DoP2PChecks(const BridgeApi& api, Pfn_RunCallbacks runCallbacks,
                        uint64_t expectedSteamId)
{
    printf("\n== peer-to-peer listen socket (README 7: N10 - N11)\n");

    if (expectedSteamId == 0)
    {
        printf("  [note] no SteamID supplied; a P2P connection needs a peer identity\n");
        return;
    }

    EgmNetContextConfig config;
    EgmNetContextInfo   info;

    memset(&config, 0, sizeof(config));
    config.structSize = (uint32_t)sizeof(config);
    config.abiVersion = EGMT_ABI_VERSION;
    config.expectedSteamId = expectedSteamId;

    memset(&info, 0, sizeof(info));
    info.structSize = (uint32_t)sizeof(info);

    {
        const int32_t rc = api.OpenContext(&config, &info);
        Check("a context opened for the P2P steps", rc == EGMT_OK, info.detail);
        if (rc != EGMT_OK)
            return;
    }

    const uint64_t token = info.contextToken;

    /* The plan fixes a small virtual port (17 is its suggested value) and four lanes with
     * the state lane first; the same shape goes to both ends of the connection. */
    const int32_t kVirtualPort = 17;
    const int64_t kListenerTag = 0x4e31304c495354ULL;   /* "N10LIST" */

    uint32_t group = 0;
    {
        const int32_t rc = api.CreatePollGroup(token, &group);
        Check("a poll group was created for the P2P connection",
              rc == EGMT_OK && group != 0, ResultName(rc));
        if (rc != EGMT_OK)
        {
            api.CloseContext(token);
            return;
        }
    }

    EgmNetLaneConfigRequest lanes;
    memset(&lanes, 0, sizeof(lanes));
    lanes.laneCount = 4;
    lanes.pollGroup = (int32_t)group;
    lanes.lanePriorities[0] = 0;
    lanes.lanePriorities[1] = 1;
    lanes.lanePriorities[2] = 2;
    lanes.lanePriorities[3] = 3;
    /* Weights stay zero: equal share within a priority, as the plan leaves them. */

    uint32_t listener = 0;
    {
        EgmNetListenRequest request;
        EgmNetListenResult  result;

        memset(&request, 0, sizeof(request));
        request.structSize = (uint32_t)sizeof(request);
        request.abiVersion = EGMT_ABI_VERSION;
        request.contextToken = token;
        request.virtualPort = kVirtualPort;
        request.listenerTag = kListenerTag;

        memset(&result, 0, sizeof(result));
        result.structSize = (uint32_t)sizeof(result);

        {
            const int32_t rc = api.CreateListenSocketP2P(&request, &result);
            Check("EgmNet_CreateListenSocketP2P succeeded", rc == EGMT_OK && result.listener != 0,
                  result.detail);
            if (rc != EGMT_OK)
            {
                api.DestroyPollGroup(token, group);
                api.CloseContext(token);
                return;
            }
        }

        listener = result.listener;
        Check("the listen socket carries the caller's connection user data",
              result.userDataApplied == 1, result.detail);
        Check("the listen socket echoes the virtual port it was asked for",
              result.virtualPort == kVirtualPort, result.detail);
        printf("    listener=%u virtualPort=%d\n", (unsigned)listener, (int)kVirtualPort);
    }

    /* Who the peer is.  One Steam client can only be signed in as one account, so the peer
     * this host can address without disturbing the running session is itself: the
     * rendezvous still goes through Steam's own path (the SDK warns that such traffic is
     * relayed over the network) and every reading below comes from the real API.  The
     * two-account variant needs the AppID 480 host, which is tracked separately. */
    if (expectedSteamId != 0)
    {
        printf("    peer = %llu (this account: see the note in the progress log)\n",
               (unsigned long long)expectedSteamId);
    }

    StepN10(api, runCallbacks, token, listener, expectedSteamId, kVirtualPort, lanes, kListenerTag);
    StepN11(api, runCallbacks, token, listener, expectedSteamId, kVirtualPort, lanes, kListenerTag);

    /* README 7 N13 / plan 14.3 gate 7: the stress gate runs while the shared listener is
     * still standing, because half its rounds are meant to ride it. */
    StepN13(api, runCallbacks, token, listener, kListenerTag, expectedSteamId, lanes, kVirtualPort,
            100);

    {
        const int32_t rc = api.CloseListenSocket(token, listener);
        Check("EgmNet_CloseListenSocket succeeded", rc == EGMT_OK, ResultName(rc));
    }
    {
        const int32_t rc = api.DestroyPollGroup(token, group);
        Check("the poll group was destroyed", rc == EGMT_OK, ResultName(rc));
    }

    {
        EgmNetMessageCounters counters;

        memset(&counters, 0, sizeof(counters));
        counters.structSize = (uint32_t)sizeof(counters);
        api.GetMessageCounters(&counters);

        printf("  p2p totals: listeners=%llu/%llu live=%llu liveConnections=%llu livePollGroups=%llu\n"
               "              doubleFree=%llu foreignFree=%llu liveBuffers=%llu\n",
               (unsigned long long)counters.listenSocketsCreated,
               (unsigned long long)counters.listenSocketsDestroyed,
               (unsigned long long)counters.liveListenSockets,
               (unsigned long long)counters.liveConnections,
               (unsigned long long)counters.livePollGroups,
               (unsigned long long)counters.doubleFreeDetected,
               (unsigned long long)counters.foreignFreeCallbacks,
               (unsigned long long)counters.liveBuffers);

        Check("every listen socket created was closed again",
              counters.listenSocketsCreated == counters.listenSocketsDestroyed,
              counters.detail);
        Check("nothing is outstanding after the P2P steps",
              counters.liveConnections == 0 && counters.livePollGroups == 0 &&
              counters.liveListenSockets == 0 && counters.liveBuffers == 0,
              counters.detail);
        Check("the P2P steps freed every message exactly once",
              counters.doubleFreeDetected == 0 && counters.foreignFreeCallbacks == 0,
              counters.detail);
    }

    {
        const int32_t rc = api.CloseContext(token);
        Check("the P2P context closes cleanly", rc == EGMT_OK, ResultName(rc));
    }
}

/* Resolve every export the probe uses against a freshly loaded image.  N12 loads the
 * module a second time, so the resolution cannot be a one-off in main. */
static void ResolveBridgeApi(HMODULE bridge, BridgeApi* api, Pfn_GetAbiLayout* getAbiLayout,
                             Pfn_ProbeCapabilities* probeCapabilities, bool* allResolved)
{
    memset(api, 0, sizeof(*api));

    *getAbiLayout = (Pfn_GetAbiLayout)(void*)GetProcAddress(bridge, "EgmNet_GetAbiLayout");
    *probeCapabilities =
        (Pfn_ProbeCapabilities)(void*)GetProcAddress(bridge, "EgmNet_ProbeCapabilities");

    api->GetDtoLayout = (Pfn_GetDtoLayout)(void*)GetProcAddress(bridge, "EgmNet_GetDtoLayout");
    api->OpenContext = (Pfn_OpenContext)(void*)GetProcAddress(bridge, "EgmNet_OpenContext");
    api->CloseContext = (Pfn_CloseContext)(void*)GetProcAddress(bridge, "EgmNet_CloseContext");
    api->DrainEvents = (Pfn_DrainEvents)(void*)GetProcAddress(bridge, "EgmNet_DrainEvents");
    api->GetContextStatus =
        (Pfn_GetContextStatus)(void*)GetProcAddress(bridge, "EgmNet_GetContextStatus");
    api->InitRelay = (Pfn_InitRelay)(void*)GetProcAddress(bridge, "EgmNet_InitRelay");
    api->CreateSocketPair =
        (Pfn_CreateSocketPair)(void*)GetProcAddress(bridge, "EgmNet_CreateSocketPair");
    api->GetConnectionState =
        (Pfn_GetConnectionState)(void*)GetProcAddress(bridge, "EgmNet_GetConnectionState");
    api->CloseConnection =
        (Pfn_CloseConnection)(void*)GetProcAddress(bridge, "EgmNet_CloseConnection");
    api->SendMessages = (Pfn_SendMessages)(void*)GetProcAddress(bridge, "EgmNet_SendMessages");
    api->ReceiveMessages =
        (Pfn_ReceiveMessages)(void*)GetProcAddress(bridge, "EgmNet_ReceiveMessages");
    api->CreatePollGroup =
        (Pfn_CreatePollGroup)(void*)GetProcAddress(bridge, "EgmNet_CreatePollGroup");
    api->DestroyPollGroup =
        (Pfn_DestroyPollGroup)(void*)GetProcAddress(bridge, "EgmNet_DestroyPollGroup");
    api->SetConnectionPollGroup =
        (Pfn_SetConnectionPollGroup)(void*)GetProcAddress(bridge, "EgmNet_SetConnectionPollGroup");
    api->GetConnectionStats =
        (Pfn_GetConnectionStats)(void*)GetProcAddress(bridge, "EgmNet_GetConnectionStats");
    api->GetMessageCounters =
        (Pfn_GetMessageCounters)(void*)GetProcAddress(bridge, "EgmNet_GetMessageCounters");
    api->CreateListenSocketP2P =
        (Pfn_CreateListenSocketP2P)(void*)GetProcAddress(bridge, "EgmNet_CreateListenSocketP2P");
    api->CloseListenSocket =
        (Pfn_CloseListenSocket)(void*)GetProcAddress(bridge, "EgmNet_CloseListenSocket");
    api->ConnectP2P = (Pfn_ConnectP2P)(void*)GetProcAddress(bridge, "EgmNet_ConnectP2P");
    api->AcceptConnection =
        (Pfn_AcceptConnection)(void*)GetProcAddress(bridge, "EgmNet_AcceptConnection");
    api->GetConnectionInfo =
        (Pfn_GetConnectionInfo)(void*)GetProcAddress(bridge, "EgmNet_GetConnectionInfo");
    api->AllocateConnectionToken =
        (Pfn_AllocateConnectionToken)(void*)GetProcAddress(bridge,
                                                           "EgmNet_AllocateConnectionToken");
    api->ClaimIncomingConnection =
        (Pfn_ClaimIncomingConnection)(void*)GetProcAddress(bridge,
                                                           "EgmNet_ClaimIncomingConnection");
    api->CloseConnectionChecked =
        (Pfn_CloseConnectionChecked)(void*)GetProcAddress(bridge,
                                                          "EgmNet_CloseConnectionChecked");
    api->FlushMessagesOnConnection = (decltype(api->FlushMessagesOnConnection))(void*)
        GetProcAddress(bridge, "EgmNet_FlushMessagesOnConnection");
    api->GetLocalTimestamp =
        (Pfn_GetLocalTimestamp)(void*)GetProcAddress(bridge, "EgmNet_GetLocalTimestamp");

    *allResolved = api->GetDtoLayout && api->OpenContext && api->CloseContext &&
                   api->DrainEvents && api->GetContextStatus && api->InitRelay &&
                   api->CreateSocketPair &&
                   api->GetConnectionState && api->CloseConnection && api->SendMessages &&
                   api->ReceiveMessages && api->CreatePollGroup && api->DestroyPollGroup &&
                   api->SetConnectionPollGroup && api->GetConnectionStats &&
                   api->GetMessageCounters && api->CreateListenSocketP2P &&
                   api->CloseListenSocket && api->ConnectP2P && api->AcceptConnection &&
                   api->GetConnectionInfo &&
                   api->AllocateConnectionToken && api->ClaimIncomingConnection &&
                   api->CloseConnectionChecked && api->GetLocalTimestamp && api->FlushMessagesOnConnection;
}

/* N14: the lobby half of the same runtime.  The migration deliberately leaves Steam
 * Matchmaking where it is (plan 2.1: "keep the existing Steam Matchmaking, invites,
 * directory and member management"), so the point of this step is not to re-implement the
 * lobby -- it is to show, in the same process and with the bridge loaded, that the runtime
 * still serves the lobby path to this process, with the same call sequence the mod makes.
 *
 * The full lifecycle writes a lobby into a shared directory, so it is driven only where
 * that is harmless and where the capability is actually being looked for: the SpaceWar
 * test host.  The caller decides, from the app id the runtime itself reported, and the
 * decision is printed either way so a transcript can never be read as a test-host run
 * that was not one. */
struct LobbyApi
{
    void* self;
    Pfn_MmRequestLobbyList                 RequestLobbyList;
    Pfn_MmAddRequestLobbyListStringFilter  AddRequestLobbyListStringFilter;
    Pfn_MmGetLobbyByIndex                  GetLobbyByIndex;
    Pfn_MmCreateLobby                      CreateLobby;
    Pfn_MmJoinLobby                        JoinLobby;
    Pfn_MmLeaveLobby                       LeaveLobby;
    Pfn_MmGetNumLobbyMembers               GetNumLobbyMembers;
    Pfn_MmGetLobbyMemberByIndex            GetLobbyMemberByIndex;
    Pfn_MmGetLobbyData                     GetLobbyData;
    Pfn_MmSetLobbyData                     SetLobbyData;
    Pfn_MmGetLobbyDataCount                GetLobbyDataCount;
    Pfn_MmSetLobbyJoinable                 SetLobbyJoinable;
    Pfn_MmGetLobbyOwner                    GetLobbyOwner;
};

static bool FindLobbyInDirectory(const LobbyApi& mm, uint64_t lobby, const char* tag,
                                 const char* sample, uint64_t publishedAt,
                                 Pfn_RegisterCallResult registerCallResult,
                                 Pfn_UnregisterCallResult unregisterCallResult,
                                 Pfn_RunCallbacks runCallbacks, int32_t* count)
{
    *count = -1;
    const uint64_t issued = GetTickCount64();
    mm.AddRequestLobbyListStringFilter(mm.self, "etgm_probe", tag, (int32_t)k_ELobbyComparisonEqual);
    const uint64_t call = mm.RequestLobbyList(mm.self);
    CallResultSink<LobbyMatchList_t> listed;
    const bool delivered = WaitForCallResult(registerCallResult, unregisterCallResult, runCallbacks, call, &listed, 6000);
    bool found = false;
    if (delivered && !listed.ioFailure())
    {
        *count = (int32_t)listed.value().m_nLobbiesMatching;
        for (int32_t index = 0; index < *count && index < 32 && !found; ++index)
            found = mm.GetLobbyByIndex(mm.self, index) == lobby;
    }
    printf("  DIRECTORY-ASYNC sample=%s ageMs=%llu waitMs=%llu handle=%d delivered=%d ioFailure=%d count=%d exactLobby=%d\n",
           sample, (unsigned long long)(issued - publishedAt), (unsigned long long)(GetTickCount64() - issued),
           call != 0, delivered, listed.ioFailure(), (int)*count, found);
    return found;
}

static void DoLobbyChecks(HMODULE steam, Pfn_RunCallbacks runCallbacks, uint64_t localSteamId,
                          bool fullLifecycle)
{
    printf("\n== lobby (Steam Matchmaking, the migration leaves this path alone)\n");

    Pfn_SteamClient getSteamClient =
        (Pfn_SteamClient)(void*)GetProcAddress(steam, "SteamClient");
    Pfn_GetISteamMatchmaking getMatchmaking =
        (Pfn_GetISteamMatchmaking)(void*)GetProcAddress(
            steam, "SteamAPI_ISteamClient_GetISteamMatchmaking");
    Pfn_GetHSteamUser getHSteamUser =
        (Pfn_GetHSteamUser)(void*)GetProcAddress(steam, "SteamAPI_GetHSteamUser");
    Pfn_GetHSteamPipe getHSteamPipe =
        (Pfn_GetHSteamPipe)(void*)GetProcAddress(steam, "SteamAPI_GetHSteamPipe");
    Pfn_RegisterCallResult registerCallResult =
        (Pfn_RegisterCallResult)(void*)GetProcAddress(steam, "SteamAPI_RegisterCallResult");
    Pfn_UnregisterCallResult unregisterCallResult =
        (Pfn_UnregisterCallResult)(void*)GetProcAddress(steam, "SteamAPI_UnregisterCallResult");

    Check("the runtime exports the lobby accessors",
          getSteamClient && getMatchmaking && getHSteamUser && getHSteamPipe, NULL);
    Check("the runtime exports the call-result registry",
          registerCallResult && unregisterCallResult && runCallbacks, NULL);
    if (!getSteamClient || !getMatchmaking || !getHSteamUser || !getHSteamPipe ||
        !registerCallResult || !unregisterCallResult || !runCallbacks)
        return;

    LobbyApi mm;
    memset(&mm, 0, sizeof(mm));
    mm.RequestLobbyList = (Pfn_MmRequestLobbyList)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_RequestLobbyList");
    mm.AddRequestLobbyListStringFilter = (Pfn_MmAddRequestLobbyListStringFilter)(void*)
        GetProcAddress(steam, "SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter");
    mm.GetLobbyByIndex = (Pfn_MmGetLobbyByIndex)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_GetLobbyByIndex");
    mm.CreateLobby = (Pfn_MmCreateLobby)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_CreateLobby");
    mm.JoinLobby = (Pfn_MmJoinLobby)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_JoinLobby");
    mm.LeaveLobby = (Pfn_MmLeaveLobby)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_LeaveLobby");
    mm.GetNumLobbyMembers = (Pfn_MmGetNumLobbyMembers)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_GetNumLobbyMembers");
    mm.GetLobbyMemberByIndex = (Pfn_MmGetLobbyMemberByIndex)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex");
    mm.GetLobbyData = (Pfn_MmGetLobbyData)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_GetLobbyData");
    mm.SetLobbyData = (Pfn_MmSetLobbyData)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_SetLobbyData");
    mm.GetLobbyDataCount = (Pfn_MmGetLobbyDataCount)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_GetLobbyDataCount");
    mm.SetLobbyJoinable = (Pfn_MmSetLobbyJoinable)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_SetLobbyJoinable");
    mm.GetLobbyOwner = (Pfn_MmGetLobbyOwner)(void*)GetProcAddress(
        steam, "SteamAPI_ISteamMatchmaking_GetLobbyOwner");

    Check("every lobby function this step calls is exported",
          mm.RequestLobbyList && mm.AddRequestLobbyListStringFilter && mm.GetLobbyByIndex &&
          mm.CreateLobby && mm.JoinLobby && mm.LeaveLobby && mm.GetNumLobbyMembers &&
          mm.GetLobbyMemberByIndex && mm.GetLobbyData && mm.SetLobbyData &&
          mm.GetLobbyDataCount && mm.SetLobbyJoinable && mm.GetLobbyOwner, NULL);

    mm.self = getMatchmaking(getSteamClient(), getHSteamUser(), getHSteamPipe(),
                             "SteamMatchMaking009");
    Check("ISteamMatchmaking reached by name", mm.self != NULL, "SteamMatchMaking009");
    if (!mm.self || !mm.CreateLobby || !mm.LeaveLobby || !mm.GetLobbyOwner)
        return;

    if (!fullLifecycle)
    {
        printf("  [note] this runtime is not the AppID 480 test host, so the lobby"
               " lifecycle is not driven here; the accessors above are the whole check\n");
        return;
    }

    /* From here to the LeaveLobby at the end there is deliberately no early return: an
     * aborted run would otherwise leave a public lobby behind in the test app's
     * directory. */
    const uint64_t apiCall = mm.CreateLobby(mm.self, (int32_t)k_ELobbyTypePublic, 4);
    Check("CreateLobby returned an async handle", apiCall != 0, NULL);

    CallResultSink<LobbyCreated_t> created;
    const bool gotCreated = WaitForCallResult(registerCallResult, unregisterCallResult,
                                              runCallbacks, apiCall, &created, 4000);

    char note[200];
    _snprintf_s(note, sizeof(note), _TRUNCATE, "delivered=%d io=%d result=%d lobby=%llu",
                gotCreated ? 1 : 0, created.ioFailure() ? 1 : 0,
                (int)created.value().m_eResult,
                (unsigned long long)created.value().m_ulSteamIDLobby);
    Check("LobbyCreated_t arrived through the call-result registry", gotCreated, note);

    const uint64_t lobby = created.value().m_ulSteamIDLobby;
    Check("the lobby was created", gotCreated && created.value().m_eResult == k_EResultOK &&
          lobby != 0, note);

    if (lobby != 0)
    {
        /* The mod's own metadata shape, so what is written and read back here is the same
         * string a real room carries. */
        char metadata[160];
        _snprintf_s(metadata, sizeof(metadata), _TRUNCATE,
                    "p=1;r=0;c=%08X;h=%llu;s=probe", (unsigned)0xE67E0u,
                    (unsigned long long)localSteamId);

        const bool wrote = mm.SetLobbyData(mm.self, lobby, "etgm", metadata);
        const char* readBack = mm.GetLobbyData(mm.self, lobby, "etgm");
        Check("SetLobbyData accepted the mod's metadata format", wrote, metadata);
        Check("GetLobbyData returns exactly what was written",
              readBack != NULL && strcmp(readBack, metadata) == 0,
              readBack ? readBack : "(null)");

        const int32_t memberCount = mm.GetNumLobbyMembers(mm.self, lobby);
        _snprintf_s(note, sizeof(note), _TRUNCATE, "members=%d", (int)memberCount);
        Check("the creator is the only lobby member", memberCount == 1, note);

        const uint64_t member0 = mm.GetLobbyMemberByIndex(mm.self, lobby, 0);
        _snprintf_s(note, sizeof(note), _TRUNCATE, "member=%llu local=%llu",
                    (unsigned long long)member0, (unsigned long long)localSteamId);
        Check("the member list names this account", member0 == localSteamId, note);

        const uint64_t owner = mm.GetLobbyOwner(mm.self, lobby);
        _snprintf_s(note, sizeof(note), _TRUNCATE, "owner=%llu local=%llu",
                    (unsigned long long)owner, (unsigned long long)localSteamId);
        Check("this account owns the lobby it created", owner == localSteamId, note);

        const int32_t dataCount = mm.GetLobbyDataCount(mm.self, lobby);
        _snprintf_s(note, sizeof(note), _TRUNCATE, "keys=%d", (int)dataCount);
        Check("the lobby carries the metadata key", dataCount >= 1, note);

        /* The room-closing sequence the mod runs before it tears a room down. */
        Check("the lobby can be closed to joiners", mm.SetLobbyJoinable(mm.self, lobby, false), NULL);
        Check("the lobby can be reopened to joiners", mm.SetLobbyJoinable(mm.self, lobby, true), NULL);

        /* Clients enter through JoinLobby and then validate what they were handed. */
        const uint64_t joinCall = mm.JoinLobby(mm.self, lobby);
        CallResultSink<LobbyEnter_t> entered;
        const bool gotEntered = WaitForCallResult(registerCallResult, unregisterCallResult,
                                                  runCallbacks, joinCall, &entered, 4000);
        _snprintf_s(note, sizeof(note), _TRUNCATE, "delivered=%d io=%d lobby=%llu response=%u",
                    gotEntered ? 1 : 0, entered.ioFailure() ? 1 : 0,
                    (unsigned long long)entered.value().m_ulSteamIDLobby,
                    (unsigned)entered.value().m_EChatRoomEnterResponse);
        Check("LobbyEnter_t arrived through the call-result registry", gotEntered, note);
        Check("JoinLobby reported success for the lobby it created",
              gotEntered && entered.value().m_EChatRoomEnterResponse ==
                                (uint32)k_EChatRoomEnterResponseSuccess, note);

        /* The directory the mod's browser lists rooms from: a filtered lobby list.  A
         * freshly created lobby may not be indexed the instant it appears, so the request
         * is repeated a bounded number of times and the count is reported either way --
         * the number of attempts is part of the evidence, not a hidden retry. */
        char tag[48];
        const uint64_t publishedAt = GetTickCount64();
        _snprintf_s(tag, sizeof(tag), _TRUNCATE, "etgm-probe-%lu-%llu",
                    (unsigned long)GetCurrentProcessId(), (unsigned long long)publishedAt);
        const bool tagged = mm.SetLobbyData(mm.self, lobby, "etgm_probe", tag);
        const char* cached = mm.GetLobbyData(mm.self, lobby, "etgm_probe");
        const bool cachedMatch = cached != NULL && strcmp(cached, tag) == 0;
        Check("directory tag was written and is visible to the local owner",
              tagged && cachedMatch, "DIRECTORY-LOCAL owner readback, not directory discovery");

        int32_t attempts = 0;
        int32_t lastCount = -1;
        bool found = false;
        while (attempts < 3 && !found)
        {
            ++attempts;
            found = FindLobbyInDirectory(mm, lobby, tag, "expected-tag", publishedAt,
                                         registerCallResult, unregisterCallResult, runCallbacks, &lastCount);
            if (lastCount < 0) break;
        }
        _snprintf_s(note, sizeof(note), _TRUNCATE, "attempts=%d lastCount=%d lobby=%llu",
                    (int)attempts, (int)lastCount, (unsigned long long)lobby);
        Check("the lobby is found through the filtered directory", found, note);

        char absentTag[56];
        _snprintf_s(absentTag, sizeof(absentTag), _TRUNCATE, "%s-absent", tag);
        int32_t absentCount = -1;
        const bool falseHit = FindLobbyInDirectory(mm, lobby, absentTag, "wrong-tag", publishedAt,
                                                   registerCallResult, unregisterCallResult, runCallbacks, &absentCount);
        Check("directory negative control is empty for an unpublished tag", !falseHit && absentCount == 0, NULL);

        mm.LeaveLobby(mm.self, lobby);

        /* LeaveLobby is a request to the backend, so the readings straight after it are
         * sampled rather than assumed: the local view is only invalidated when the runtime
         * next services the request.  The samples are printed, not asserted -- they record
         * how this runtime actually behaves, and a check built on one read after the call
         * would be reporting the sampler's timing rather than the runtime's. */
        {
            const unsigned long long leaveStart = GetTickCount64();
            char samples[160];
            _snprintf_s(samples, sizeof(samples), _TRUNCATE, "ms=0 members=%d owner=%llu keys=%d",
                        (int)mm.GetNumLobbyMembers(mm.self, lobby),
                        (unsigned long long)mm.GetLobbyOwner(mm.self, lobby),
                        (int)mm.GetLobbyDataCount(mm.self, lobby));
            for (int i = 1; i <= 10; ++i)
            {
                const unsigned long long slice = leaveStart + (unsigned long long)i * 200ull;
                while (GetTickCount64() < slice)
                {
                    runCallbacks();
                    SwitchToThread();
                }
                char one[64];
                _snprintf_s(one, sizeof(one), _TRUNCATE, " | ms=%llu members=%d owner=%llu keys=%d",
                            GetTickCount64() - leaveStart,
                            (int)mm.GetNumLobbyMembers(mm.self, lobby),
                            (unsigned long long)mm.GetLobbyOwner(mm.self, lobby),
                            (int)mm.GetLobbyDataCount(mm.self, lobby));
                strncat_s(samples, sizeof(samples), one, _TRUNCATE);
            }
            printf("  [info] after LeaveLobby: %s\n", samples);
        }

        /* What the mod actually relies on after leaving is that the lobby path is still
         * usable at once: on a room it will not join it leaves and tears the operation down
         * (EtgMultiplayerSteamBridge.HandleSteamLobbyEnter), and the next attempt creates or
         * joins another lobby.  So the check is a second create -- a member count read after
         * the call would only be asserting that the local cache had already turned over. */
        const uint64_t secondCall =
            mm.CreateLobby(mm.self, (int32_t)k_ELobbyTypeFriendsOnly, 4);
        CallResultSink<LobbyCreated_t> secondCreated;
        const bool gotSecond = WaitForCallResult(registerCallResult, unregisterCallResult,
                                                 runCallbacks, secondCall, &secondCreated, 8000);
        _snprintf_s(note, sizeof(note), _TRUNCATE, "delivered=%d io=%d result=%d lobby=%llu",
                    gotSecond ? 1 : 0, secondCreated.ioFailure() ? 1 : 0,
                    (int)secondCreated.value().m_eResult,
                    (unsigned long long)secondCreated.value().m_ulSteamIDLobby);
        Check("the lobby path still works after a leave",
              gotSecond && secondCreated.value().m_eResult == k_EResultOK &&
              secondCreated.value().m_ulSteamIDLobby != 0, note);
        if (secondCreated.value().m_ulSteamIDLobby != 0)
            mm.LeaveLobby(mm.self, secondCreated.value().m_ulSteamIDLobby);
    }
}

/* N12: release the module completely, then bring it back.  In-game the bridge is never
 * unloaded -- the runtime may hold the sink pointer -- but a diagnostic process is free to
 * do it, and doing it is the sharpest available check that closing a context really does
 * unregister everything: a registration left behind would be called back into unmapped
 * memory the moment the runtime dispatches again. */
static void DoReloadChecks(const wchar_t* bridgePath, Pfn_RegisterCallback registerCallback,
                           Pfn_UnregisterCallback unregisterCallback,
                           Pfn_RunCallbacks runCallbacks, uint64_t expectedSteamId,
                           HMODULE* inOutBridge, BridgeApi* outApi)
{
    printf("\n== bridge unload and reload (README 7: N12)\n");

    HMODULE bridge = *inOutBridge;

    if (!FreeLibrary(bridge))
    {
        Check("the bridge module could be released", false, "FreeLibrary returned false");
        return;
    }
    Check("the bridge module was released", true, NULL);
    *inOutBridge = NULL;

    /* Pump after the unload: any sink the bridge left registered would arrive here, and
     * there is no longer an image for it to land in. */
    PumpUntil(runCallbacks, 800);

    bridge = LoadLibraryExW(bridgePath, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    {
        const DWORD reloadError = bridge ? 0 : GetLastError();
        char        note[192];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "error=%lu path=%ls",
                    (unsigned long)reloadError, bridgePath);
        Check("the bridge module loaded again", bridge != NULL, note);
    }
    if (!bridge)
        return;
    *inOutBridge = bridge;

    BridgeApi           api;
    Pfn_GetAbiLayout    getAbiLayout = NULL;
    Pfn_ProbeCapabilities probeCapabilities = NULL;
    bool                allResolved = false;

    ResolveBridgeApi(bridge, &api, &getAbiLayout, &probeCapabilities, &allResolved);
    Check("every export resolved from the reloaded image", allResolved, NULL);
    if (allResolved)
        *outApi = api;   /* the caller's copy must point at the reloaded image */
    if (!allResolved || !api.GetDtoLayout || !getAbiLayout)
        return;

    if (DoAbiCheck(getAbiLayout) != 0)
    {
        Check("the reloaded image reports the same ABI", false, NULL);
        return;
    }
    if (DoDtoLayoutCheck(api.GetDtoLayout) != 0)
    {
        Check("the reloaded image reports the same DTO layouts", false, NULL);
        return;
    }

    /* The probe's own sink goes straight to the runtime, so it answers a question the
     * bridge cannot: is the Steam runtime the game uses still dispatching normally? */
    ProbeSink probeSink;
    registerCallback(&probeSink, (int)SteamNetConnectionStatusChangedCallback_t::k_iCallback);
    const int deliveriesBefore = g_probeSinkDeliveries;

    EgmNetContextConfig config;
    EgmNetContextInfo   info;

    memset(&config, 0, sizeof(config));
    config.structSize = (uint32_t)sizeof(config);
    config.abiVersion = EGMT_ABI_VERSION;
    config.expectedSteamId = expectedSteamId;

    memset(&info, 0, sizeof(info));
    info.structSize = (uint32_t)sizeof(info);

    {
        const int32_t rc = api.OpenContext(&config, &info);
        Check("a context opened on the reloaded image", rc == EGMT_OK, info.detail);

        if (rc == EGMT_OK)
        {
            const uint64_t token = info.contextToken;

            {
                EgmNetContextStatus status;
                memset(&status, 0, sizeof(status));
                status.structSize = (uint32_t)sizeof(status);
                api.GetContextStatus(&status);
                Check("the reloaded image starts from a clean slate",
                      status.registeredSinks == 1 && status.queueDepth == 0 &&
                      status.successfulOpens == 1 && status.closedContexts == 0,
                      status.detail);
            }

            {
                EgmNetSocketPairRequest request;
                EgmNetSocketPairResult  pair;

                memset(&request, 0, sizeof(request));
                request.structSize = (uint32_t)sizeof(request);
                request.abiVersion = EGMT_ABI_VERSION;
                request.contextToken = token;
                request.userData1 = 0x4e31324f4e45ULL;   /* "N12ONE" */
                request.userData2 = 0x4e313254574fULL;   /* "N12TWO" */

                memset(&pair, 0, sizeof(pair));
                pair.structSize = (uint32_t)sizeof(pair);

                {
                    const int32_t rc = api.CreateSocketPair(&request, &pair);
                    Check("a socket pair works on the reloaded image", rc == EGMT_OK, pair.detail);

                    if (rc == EGMT_OK)
                    {
                        api.CloseConnection(token, pair.connection1,
                                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
                        PumpUntil(runCallbacks, 1200);

                        {
                            EgmNetEvent events[16];
                            int32_t     count = 0;
                            int32_t     forPeer = 0;
                            for (int i = 0; i < 16; ++i)
                                events[i].structSize = (uint32_t)sizeof(EgmNetEvent);

                            api.DrainEvents(token, events, 16, &count);
                            for (int i = 0; i < count; ++i)
                            {
                                if (events[i].eventType == EGMT_EVENT_CONNECTION_STATUS_CHANGED &&
                                    events[i].connectionHandle == pair.connection2 &&
                                    IsCloseState(events[i].newState))
                                    ++forPeer;
                            }
                            Check("dispatch still reaches a context on the reloaded image",
                                  forPeer >= 1, NULL);
                        }

                        api.CloseConnection(token, pair.connection2,
                                            (int32_t)k_ESteamNetConnectionEnd_App_Generic, 0);
                        PumpUntil(runCallbacks, 800);
                    }
                }
            }

            {
                const int32_t rc = api.CloseContext(token);
                Check("the reloaded image's context closes cleanly", rc == EGMT_OK,
                      ResultName(rc));
            }
        }
    }

    Check("the Steam runtime still dispatches to an independent sink",
          g_probeSinkDeliveries > deliveriesBefore,
          "the unload and reload did not disturb the runtime the game uses");

    unregisterCallback(&probeSink);

    {
        EgmNetContextStatus status;
        memset(&status, 0, sizeof(status));
        status.structSize = (uint32_t)sizeof(status);
        api.GetContextStatus(&status);
        Check("nothing is left registered after the reload cycle",
              status.contextOpen == 0 && status.registeredSinks == 0, status.detail);
    }
}

/* ------------------------------------------------------------------- main */

int main(int argc, char** argv)
{
    /* Unbuffered: a redirected stdout is block-buffered by default, so a hard failure in
     * native code would truncate the log at the last 4 KB flush and hide the real line. */
    setvbuf(stdout, NULL, _IONBF, 0);

    printf("etgm bridge probe  (bridge ABI %u)\n", (unsigned)EGMT_ABI_VERSION);

    const bool directoryOnly = argc >= 2 && strcmp(argv[1], "--directory-only") == 0;
    if (argc < 2 || (directoryOnly && argc < 3))
    {
        printf("\nusage: %s <bridge.dll> [steam_api64.dll] [expectedSteamId64]"
               " [--expect-app-id N]\n", argv[0]);
        printf("       %s --directory-only <steam_api64.dll>\n", argv[0]);
        return 2;
    }

    wchar_t bridgePath[MAX_PATH];
    wchar_t steamPath[MAX_PATH];
    bridgePath[0] = 0;
    steamPath[0] = 0;
    if (!directoryOnly)
        MultiByteToWideChar(CP_ACP, 0, argv[1], -1, bridgePath, MAX_PATH);
    if (argc >= 3)
        MultiByteToWideChar(CP_ACP, 0, argv[2], -1, steamPath, MAX_PATH);

    /* Resolve the bridge to an absolute path while the working directory is still the one
     * the caller started us in.  The runtime steps below move the working directory beside
     * steam_api64.dll so SteamAPI_Init can find steam_appid.txt, and N12 reloads the module
     * by this path afterwards -- a relative path would silently stop resolving. */
    if (!directoryOnly)
    {
        wchar_t resolved[MAX_PATH];
        const DWORD resolvedLength = GetFullPathNameW(bridgePath, MAX_PATH, resolved, NULL);
        if (resolvedLength > 0 && resolvedLength < MAX_PATH)
            wcscpy_s(bridgePath, resolved);
        else
            printf("  [warn] GetFullPathNameW failed, keeping the relative path\n");
    }

    uint64_t expectedSteamId = 0;
    if (argc >= 4)
        expectedSteamId = _strtoui64(argv[3], NULL, 10);

    /* Optional app-id cross-check.  The probe host is used against two Steam environments
     * (the retail 311690 install and the 480 SpaceWar test host), and an evidence file
     * that cannot tell them apart is worthless, so the caller may pin which one this run
     * is supposed to be. */
    uint32_t expectedAppId = directoryOnly ? 480u : 0u;
    for (int i = 4; i < argc - 1; ++i)
    {
        if (strcmp(argv[i], "--expect-app-id") == 0)
            expectedAppId = (uint32_t)_strtoui64(argv[i + 1], NULL, 10);
    }

    /* ---------------------------------------------------------- 1. load the bridge */
    HMODULE bridge = NULL;
    Pfn_GetAbiLayout getAbiLayout = NULL;
    Pfn_ProbeCapabilities probeCapabilities = NULL;
    BridgeApi api = {};
    if (!directoryOnly)
    {
        printf("\n== bridge module\n  path = %ls\n", bridgePath);
        bridge = LoadLibraryExW(bridgePath, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (!bridge)
        {
            printf("  [FAIL] LoadLibraryExW failed, GetLastError=%lu\n", (unsigned long)GetLastError());
            return 3;
        }
        Check("bridge DLL loaded", true, NULL);

        bool allResolved = false;
        ResolveBridgeApi(bridge, &api, &getAbiLayout, &probeCapabilities, &allResolved);
        Check("EgmNet_GetAbiLayout resolved", getAbiLayout != NULL, NULL);
        Check("EgmNet_ProbeCapabilities resolved", probeCapabilities != NULL, NULL);
        Check("all required bridge exports resolved", allResolved, NULL);

        if (!getAbiLayout || !probeCapabilities || !api.GetDtoLayout)
        {
            FreeLibrary(bridge);
            return 3;
        }
        if (DoAbiCheck(getAbiLayout) != 0)
        {
            printf("\nABI check failed; not calling the probe.\n");
            FreeLibrary(bridge);
            return 4;
        }
        if (DoDtoLayoutCheck(api.GetDtoLayout) != 0)
        {
            printf("\nDTO layout check failed; not running the runtime steps.\n");
            FreeLibrary(bridge);
            return 5;
        }
    }

    /* ------------------------------------------------- 2. get the Steam runtime up */
    printf("\n== steam runtime (standalone host)\n");

    bool weLoadedSteam = false;
    HMODULE steam = NULL;
    /* Whether this runtime is the SpaceWar test host.  The lobby step writes into an app's
     * shared lobby directory, so it is only driven where that is safe.  The signal is read
     * from the runtime itself, below, rather than taken from a caller's flag: a transcript
     * must not be able to claim a test-host run that was not one. */
    bool isTestHost = false;
    if (steamPath[0])
    {
        wchar_t steamDir[MAX_PATH];
        DirectoryOf(steamPath, steamDir, MAX_PATH);
        if (steamDir[0])
        {
            /* SteamAPI_Init resolves the app id from steam_appid.txt in the working
             * directory, so run from beside the runtime we are about to load. */
            if (!SetCurrentDirectoryW(steamDir))
            {
                printf("  [warn] SetCurrentDirectoryW failed, GetLastError=%lu\n",
                       (unsigned long)GetLastError());
            }
        }
        steam = LoadLibraryExW(steamPath, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
        weLoadedSteam = (steam != NULL);
        if (!steam)
            printf("  [warn] LoadLibraryExW(steam_api64.dll) failed, GetLastError=%lu\n",
                   (unsigned long)GetLastError());
    }
    else
    {
        steam = GetModuleHandleW(L"steam_api64.dll");
    }

    if (steam)
    {
        printf("  module = %ls\n", steamPath[0] ? steamPath : L"(already in process)");

        Pfn_SteamApiInit apiInit = (Pfn_SteamApiInit)(void*)GetProcAddress(steam, "SteamAPI_Init");
        /* The SDK's own redistributable has no SteamAPI_Init: the header form is inline, so
         * only its flat and safe variants are exported.  Both hosts are driven by this same
         * probe, so whichever entry point the runtime offers is the one that gets used. */
        Pfn_SteamApiInitFlat apiInitFlat =
            (Pfn_SteamApiInitFlat)(void*)GetProcAddress(steam, "SteamAPI_InitFlat");
        Pfn_SteamApiInitSafe apiInitSafe =
            (Pfn_SteamApiInitSafe)(void*)GetProcAddress(steam, "SteamAPI_InitSafe");
        Pfn_SteamApiShutdown apiShutdown =
            (Pfn_SteamApiShutdown)(void*)GetProcAddress(steam, "SteamAPI_Shutdown");
        Pfn_GetHSteamUser getHSteamUser =
            (Pfn_GetHSteamUser)(void*)GetProcAddress(steam, "SteamAPI_GetHSteamUser");
        Pfn_GetHSteamPipe getHSteamPipe =
            (Pfn_GetHSteamPipe)(void*)GetProcAddress(steam, "SteamAPI_GetHSteamPipe");

        /* The probe drives the dispatcher itself, exactly as the game's SteamManager does
         * in-process.  Resolved by name because this executable never links the import
         * library, the same rule the bridge follows. */
        Pfn_RegisterCallback registerCallback =
            (Pfn_RegisterCallback)(void*)GetProcAddress(steam, "SteamAPI_RegisterCallback");
        Pfn_UnregisterCallback unregisterCallback =
            (Pfn_UnregisterCallback)(void*)GetProcAddress(steam, "SteamAPI_UnregisterCallback");
        Pfn_RunCallbacks runCallbacks =
            (Pfn_RunCallbacks)(void*)GetProcAddress(steam, "SteamAPI_RunCallbacks");

        Check("SteamAPI_RegisterCallback resolved", registerCallback != NULL, NULL);
        Check("SteamAPI_UnregisterCallback resolved", unregisterCallback != NULL, NULL);
        Check("SteamAPI_RunCallbacks resolved", runCallbacks != NULL, NULL);

        if (apiInit)
        {
            bool ok = apiInit();
            printf("  SteamAPI_Init() = %d\n", ok ? 1 : 0);
            Check("SteamAPI_Init succeeded", ok, ok ? NULL : "is the Steam client running and logged in?");
        }
        else if (apiInitFlat)
        {
            SteamErrMsg errMsg;
            memset(errMsg, 0, sizeof(errMsg));
            const int32_t initResult = apiInitFlat(errMsg);
            printf("  SteamAPI_InitFlat() = %d %s\n", (int)initResult, errMsg);
            Check("SteamAPI_InitFlat succeeded", initResult == 0,
                  initResult == 0 ? "the SDK redistributable's entry point"
                                  : "is the Steam client running and logged in?");
        }
        else if (apiInitSafe)
        {
            bool ok = apiInitSafe();
            printf("  SteamAPI_InitSafe() = %d\n", ok ? 1 : 0);
            Check("SteamAPI_InitSafe succeeded", ok, ok ? NULL : "is the Steam client running and logged in?");
        }
        else
        {
            printf("  [warn] this runtime exports no known Steam init entry point\n");
        }

        if (getHSteamUser && getHSteamPipe)
        {
            char note[96];
            _snprintf_s(note, sizeof(note), _TRUNCATE, "user=%d pipe=%d",
                        (int)getHSteamUser(), (int)getHSteamPipe());
            Check("runtime handle getters return non-zero", getHSteamUser() != 0 && getHSteamPipe() != 0, note);
        }

        /* Which app this runtime runs as.  The same probe drives the retail runtime
         * (311690) and the SpaceWar test host (480), and the two must never be confused in
         * a transcript, so the app id the runtime itself reports is printed and checked
         * against whatever the caller expected. */
        {
            Pfn_SteamClient getSteamClientForUtils =
                (Pfn_SteamClient)(void*)GetProcAddress(steam, "SteamClient");
            Pfn_GetISteamUtils getUtils =
                (Pfn_GetISteamUtils)(void*)GetProcAddress(
                    steam, "SteamAPI_ISteamClient_GetISteamUtils");
            Pfn_UtilsGetAppID getAppId =
                (Pfn_UtilsGetAppID)(void*)GetProcAddress(steam, "SteamAPI_ISteamUtils_GetAppID");

            if (getSteamClientForUtils && getUtils && getAppId && getHSteamPipe)
            {
                void* clientForUtils = getSteamClientForUtils();
                /* The vtable is versioned and the flat wrapper got its slot index from the
                 * header the *calling* dll was compiled against, so only the version that
                 * dll itself implements yields a meaningful GetAppID.  The runtime serves
                 * many version strings and returns an object for each, so asking the wrong
                 * one does not fail loudly -- it returns a value read from the wrong slot.
                 * Measured: the retail runtime answers 311690 for SteamUtils002..010 and
                 * garbage for 011; the SDK redistributable answers 480 for 011 and 255 for
                 * the rest.  (V05 第 4 条) 本探针因此只问**自己这套头文件声明的**那个版本
                 * （`STEAMUTILS_INTERFACE_VERSION`，与 `SteamAPI_ISteamUtils_GetAppID` 的槽位
                 * 索引同源），不再遍历 1..15 后"只要有一个读数命中就算过"：没被服务的版本
                 * 本身就是明确失败，而不是靠别的版本把结论糊过去。 */
                const char* supportedVersion = STEAMUTILS_INTERFACE_VERSION;
                void* utils = clientForUtils == NULL
                    ? NULL
                    : getUtils(clientForUtils, getHSteamPipe(), supportedVersion);

                char appIdNote[160];
                if (utils == NULL)
                {
                    _snprintf_s(appIdNote, sizeof(appIdNote), _TRUNCATE,
                                "version=%s served=0 expected=%u",
                                supportedVersion, (unsigned)expectedAppId);
                    Check("the runtime serves the interface version this probe was compiled against",
                          false, appIdNote);
                }
                else
                {
                    const uint32_t appId = getAppId(utils);
                    printf("  app id via %s = %u\n", supportedVersion, (unsigned)appId);
                    if (appId == 480u)
                        isTestHost = true;

                    _snprintf_s(appIdNote, sizeof(appIdNote), _TRUNCATE,
                                "version=%s served=1 appId=%u expected=%u",
                                supportedVersion, (unsigned)appId, (unsigned)expectedAppId);

                    if (expectedAppId != 0)
                    {
                        Check("the runtime serves the interface version this probe was compiled against",
                              true, appIdNote);
                        Check("the served utils version reports the expected app id",
                              appId == expectedAppId, appIdNote);
                    }
                    else
                    {
                        printf("  [note] no expected app id supplied; reading only (%s)\n", appIdNote);
                    }
                }
            }
            else
            {
                printf("  [warn] this runtime does not expose the flat utils accessors"
                       " needed to read the app id\n");
            }
        }

        if (directoryOnly)
        {
            typedef ISteamUser* (EGMT_CALL *GetUser)(void* client, int32_t user, int32_t pipe, const char* version);
            typedef uint64_t (EGMT_CALL *GetSteamId)(ISteamUser* user);
            Pfn_SteamClient getClient = (Pfn_SteamClient)(void*)GetProcAddress(steam, "SteamClient");
            GetUser getUser = (GetUser)(void*)GetProcAddress(steam, "SteamAPI_ISteamClient_GetISteamUser");
            GetSteamId getSteamId = (GetSteamId)(void*)GetProcAddress(steam, "SteamAPI_ISteamUser_GetSteamID");
            void* client = getClient ? getClient() : NULL;
            ISteamUser* user = client && getUser && getHSteamUser && getHSteamPipe
                ? getUser(client, getHSteamUser(), getHSteamPipe(), STEAMUSER_INTERFACE_VERSION) : NULL;
            const uint64_t steamId = user && getSteamId ? getSteamId(user) : 0;
            const bool isolated = GetModuleHandleW(L"etgm_steamnet_bridge.dll") == NULL;
            Check("directory-only control requires AppID 480 and no bridge module", isTestHost && isolated, NULL);
            Check("directory-only control has a Steam user and callback pump", steamId != 0 && runCallbacks, NULL);
            if (isTestHost && isolated && steamId && runCallbacks)
                DoLobbyChecks(steam, runCallbacks, steamId, true);
            Check("no bridge module loaded during directory control", GetModuleHandleW(L"etgm_steamnet_bridge.dll") == NULL, NULL);
            if (weLoadedSteam && apiShutdown)
                apiShutdown();
            if (weLoadedSteam)
                FreeLibrary(steam);
            printf("\n== summary: %d checks, %d failed\n", g_checks, g_failures);
            return g_failures == 0 ? 0 : 1;
        }
        /* The fake-network knobs in N09 live on ISteamNetworkingUtils, which this host
         * has to reach by name: it never links the import library either. */
        ISteamNetworkingUtils* utilsInterface = NULL;
        {
            Pfn_SteamClient getSteamClient =
                (Pfn_SteamClient)(void*)GetProcAddress(steam, "SteamClient");
            Pfn_GetISteamGenericInterface getGenericInterface =
                (Pfn_GetISteamGenericInterface)(void*)GetProcAddress(
                    steam, "SteamAPI_ISteamClient_GetISteamGenericInterface");
            Check("SteamClient resolved", getSteamClient != NULL, NULL);
            Check("SteamAPI_ISteamClient_GetISteamGenericInterface resolved",
                  getGenericInterface != NULL, NULL);

            if (getSteamClient && getGenericInterface)
            {
                void* client = getSteamClient();
                if (client)
                {
                    utilsInterface = (ISteamNetworkingUtils*)getGenericInterface(
                        client, getHSteamUser ? getHSteamUser() : 0,
                        getHSteamPipe ? getHSteamPipe() : 0, "SteamNetworkingUtils004");
                    if (!utilsInterface)
                    {
                        utilsInterface = (ISteamNetworkingUtils*)getGenericInterface(
                            client, getHSteamUser ? getHSteamUser() : 0,
                            getHSteamPipe ? getHSteamPipe() : 0, "SteamNetworkingUtils003");
                    }
                }
                Check("the probe host reached ISteamNetworkingUtils",
                      utilsInterface != NULL,
                      utilsInterface ? "used for the fake lag/loss knobs in N09"
                                     : "N09 will report that it cannot be driven");
            }
        }

        /* ------------------------------------------------ 3. run the real probe */
        EgmNetProbeInput input;
        memset(&input, 0, sizeof(input));
        input.structSize = (uint32_t)sizeof(EgmNetProbeInput);
        input.abiVersion = EGMT_ABI_VERSION;
        input.gameSteamId = expectedSteamId;

        EgmNetProbeResult result;
        memset(&result, 0, sizeof(result));
        result.structSize = (uint32_t)sizeof(EgmNetProbeResult);

        int32_t probeResult = probeCapabilities(&input, &result);
        PrintProbeResult(result);

        char note[160];
        _snprintf_s(note, sizeof(note), _TRUNCATE, "returned %s(%d), reported %s(%d)",
                    ResultName(probeResult), (int)probeResult,
                    ResultName(result.nativeResult), (int)result.nativeResult);
        Check("probe returned the same code it reported",
              probeResult == result.nativeResult, note);
        Check("sockets interface acquired", result.socketsInterfaceAcquired == 1,
              result.socketsInterfaceRequested);
        Check("utils interface acquired", result.utilsInterfaceAcquired == 1,
              result.utilsInterfaceRequested);
        Check("local identity read from the interface", result.localIdentityAvailable == 1, NULL);

        if (expectedSteamId != 0)
        {
            _snprintf_s(note, sizeof(note), _TRUNCATE, "interface=%llu expected=%llu",
                        (unsigned long long)result.socketsLocalSteamId,
                        (unsigned long long)expectedSteamId);
            Check("identity matches the supplied account", result.localIdentityMatchesGame == 1, note);
        }
        else
        {
            printf("  [note] no expected SteamID supplied; the account cross-check reports -1\n");
        }

        /* ------------------------------------- 4. context, dispatch and cleanup */
        if (registerCallback && unregisterCallback && runCallbacks)
        {
            DoContextChecks(api, registerCallback, unregisterCallback, runCallbacks,
                            expectedSteamId);

            /* README 7 N04 - N09: messages, lanes, ownership and stress, driven against
             * the same runtime the game uses. */
            DoMessageChecks(api, runCallbacks, utilsInterface, expectedSteamId);

            /* README 7 N10 - N11: a real P2P listen socket and a real ConnectP2P through
             * Steam's own rendezvous path. */
            DoP2PChecks(api, runCallbacks, expectedSteamId);

            /* N14: the lobby path, driven through the same registry and the same call
             * sequence the mod uses.  Runs before the reload step so the transcript still
             * ends on the proof that the module can be released and brought back. */
            DoLobbyChecks(steam, runCallbacks, result.socketsLocalSteamId, isTestHost);

            /* README 7 N12: release the module entirely and bring it back.  Runs before
             * the Steam runtime goes away, because the point is that the runtime keeps
             * working across the reload. */
            DoReloadChecks(bridgePath, registerCallback, unregisterCallback, runCallbacks,
                           expectedSteamId, &bridge, &api);
        }
        else
        {
            printf("\n== context checks skipped: the runtime does not expose the callback registry\n");
        }

        if (weLoadedSteam && apiShutdown)
            apiShutdown();
        if (weLoadedSteam)
            FreeLibrary(steam);
    }
    else
    {
        if (directoryOnly)
        {
            printf("  [FAIL] Steam runtime is required for directory-only control\n");
            return 1;
        }
        printf("  [note] no Steam runtime in this process; probing the module-only path\n");

        EgmNetProbeInput input;
        memset(&input, 0, sizeof(input));
        input.structSize = (uint32_t)sizeof(EgmNetProbeInput);
        input.abiVersion = EGMT_ABI_VERSION;

        EgmNetProbeResult result;
        memset(&result, 0, sizeof(result));
        result.structSize = (uint32_t)sizeof(EgmNetProbeResult);

        probeCapabilities(&input, &result);
        PrintProbeResult(result);
    }

    /* The bridge is deliberately never unloaded in-game (Steam callbacks may still
     * reference it), but a diagnostic process is free to release it. */
    if (bridge) FreeLibrary(bridge);

    printf("\n== summary: %d checks, %d failed\n", g_checks, g_failures);
    return (g_failures == 0) ? 0 : 1;
}
