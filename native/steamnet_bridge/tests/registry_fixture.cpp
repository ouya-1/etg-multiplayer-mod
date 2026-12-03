/*
 * registry_fixture.cpp -- S3-02 executable regression for the native connection registry.
 *
 * The bridge keeps a registry of the connection handles it created, and EgmNet_CloseContext
 * tears down whatever is still in it.  Before S3-02 the registry stored only the handle, so
 * a context close would call CloseConnection() on *any* handle still listed -- including one
 * the runtime had already recycled for a different connection.  The fix stores the
 * connection-generation token next to the handle and checks it before closing, and
 * EgmNet_CloseConnectionChecked retires a superseded registration instead of leaving it for
 * a later context close to act on.
 *
 * This fixture compiles the bridge source directly (`#include "../src/...cpp"`, same
 * translation unit) so it can drive the internal registry and read the internal counters
 * with no ABI surface in between.
 *
 * It is also the *pre-fix* fixture: the assertions that only make sense once the ownership
 * model exists are wrapped in `#ifdef POST_FIX`, and every other assertion uses only the
 * exported API plus statics that exist in both revisions.  Run without -DPOST_FIX against
 * the unfixed source, cases 02, 04 and 05 must fail; run with -DPOST_FIX against the fixed
 * source, all cases must pass.
 */

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "../src/etgm_steamnet_bridge.cpp"

/* The SDK header declares the interface destructor without an inline definition (the real
 * one lives in the Steam runtime).  A test that owns a concrete stub must supply it. */
ISteamNetworkingSockets::~ISteamNetworkingSockets() {}

/* ------------------------------------------------------------------ output */

static int32_t g_checks = 0;
static int32_t g_failures = 0;

static void Check(const char* what, bool ok)
{
    ++g_checks;
    if (!ok)
        ++g_failures;
    printf("    %s %s\n", ok ? "PASS" : "FAIL", what);
}

static void CheckEq(const char* what, long long actual, long long expected)
{
    ++g_checks;
    bool ok = (actual == expected);
    if (!ok)
        ++g_failures;
    printf("    %s %s (expected %lld, got %lld)\n", ok ? "PASS" : "FAIL", what, expected, actual);
}

/* ------------------------------------------------------------------ stub sockets */

/* Only the two calls the teardown path makes matter here: GetConnectionInfo (the ownership
 * check) and CloseConnection (what must or must not be called).  Everything else returns a
 * benign default so the interface can be instantiated. */
struct StubSockets : public ISteamNetworkingSockets
{
    struct Entry
    {
        uint32_t handle;
        int64_t  userData;
        int32_t  state;
    };

    /* One slot per handle, plus room for the refused one: the cap case (08) registers
     * EGMT_MAX_TRACKED_CONNECTIONS connections through this table. */
    Entry   entries[EGMT_MAX_TRACKED_CONNECTIONS + 8];
    int32_t count;

    int32_t closeCalls;
    int32_t lastCloseHandle;

    /* SendMessages() must not be reached at all when the ownership check refuses the
     * batch, so the fixture counts both calls and messages rather than trusting a flag. */
    int32_t sendCalls;
    int32_t sendMessageCount;
    bool mixedSendResults;
    int32_t runtimeReleases;

    bool failInfo;
    bool failClose;

    /* handle returned by the next ConnectP2P, and the user data that connection carries */
    uint32_t connectHandle;
    int64_t  connectUserData;

    StubSockets()
        : count(0), closeCalls(0), lastCloseHandle(0), sendCalls(0), sendMessageCount(0),
          mixedSendResults(false), runtimeReleases(0), failInfo(false), failClose(false),
          connectHandle(0), connectUserData(0)
    {
        memset(entries, 0, sizeof(entries));
    }

    Entry* find(uint32_t handle)
    {
        for (int32_t i = 0; i < count; ++i)
            if (entries[i].handle == handle)
                return &entries[i];
        return NULL;
    }

    void Reset()
    {
        count = 0;
        closeCalls = 0;
        lastCloseHandle = 0;
        sendCalls = 0;
        sendMessageCount = 0;
        mixedSendResults = false;
        runtimeReleases = 0;
        failInfo = false;
        failClose = false;
        connectHandle = 0;
        connectUserData = 0;
        memset(entries, 0, sizeof(entries));
    }

    void add(uint32_t handle, int64_t userData, int32_t state)
    {
        /* One entry per handle: a recycled handle is replaced, not duplicated, so a lookup
         * can never return an object the runtime already handed to someone else. */
        Entry* e = find(handle);
        if (e)
        {
            e->userData = userData;
            e->state = state;
            return;
        }
        entries[count].handle = handle;
        entries[count].userData = userData;
        entries[count].state = state;
        ++count;
    }

    void remove(uint32_t handle)
    {
        for (int32_t i = 0; i < count; ++i)
        {
            if (entries[i].handle == handle)
            {
                entries[i] = entries[count - 1];
                --count;
                return;
            }
        }
    }

    void setUserData(uint32_t handle, int64_t userData)
    {
        Entry* e = find(handle);
        if (e)
            e->userData = userData;
    }

    /* --- the two calls the bridge actually depends on --- */

    bool GetConnectionInfo(HSteamNetConnection hConn, SteamNetConnectionInfo_t* pInfo)
    {
        if (failInfo)
            return false;
        Entry* e = find((uint32_t)hConn);
        if (!e)
            return false;
        memset(pInfo, 0, sizeof(*pInfo));
        pInfo->m_hListenSocket = k_HSteamListenSocket_Invalid;
        pInfo->m_nUserData = e->userData;
        pInfo->m_eState = (ESteamNetworkingConnectionState)e->state;
        return true;
    }

    bool CloseConnection(HSteamNetConnection hPeer, int nReason, const char* pszDebug,
                         bool bEnableLinger)
    {
        (void)nReason;
        (void)pszDebug;
        (void)bEnableLinger;
        if (failClose)
            return false;
        Entry* e = find((uint32_t)hPeer);
        if (!e)
            return false;
        ++closeCalls;
        lastCloseHandle = (int32_t)(uint32_t)hPeer;
        remove((uint32_t)hPeer);
        return true;
    }

    HSteamNetConnection ConnectP2P(const SteamNetworkingIdentity& identityRemote,
                                   int nRemoteVirtualPort, int nOptions,
                                   const SteamNetworkingConfigValue_t* pOptions)
    {
        (void)identityRemote;
        (void)nRemoteVirtualPort;
        (void)nOptions;
        (void)pOptions;
        if (!connectHandle)
            return k_HSteamNetConnection_Invalid;
        add(connectHandle, connectUserData, k_ESteamNetworkingConnectionState_Connected);
        return (HSteamNetConnection)connectHandle;
    }

    /* --- everything else: benign defaults --- */

    HSteamListenSocket CreateListenSocketIP(const SteamNetworkingIPAddr& a, int b,
                                            const SteamNetworkingConfigValue_t* c)
    { (void)a; (void)b; (void)c; return k_HSteamListenSocket_Invalid; }

    HSteamNetConnection ConnectByIPAddress(const SteamNetworkingIPAddr& a, int b,
                                           const SteamNetworkingConfigValue_t* c)
    { (void)a; (void)b; (void)c; return k_HSteamNetConnection_Invalid; }

    HSteamListenSocket CreateListenSocketP2P(int a, int b, const SteamNetworkingConfigValue_t* c)
    { (void)a; (void)b; (void)c; return k_HSteamListenSocket_Invalid; }

    EResult AcceptConnection(HSteamNetConnection hConn)
    { (void)hConn; return k_EResultOK; }

    bool CloseListenSocket(HSteamListenSocket hSocket)
    { (void)hSocket; return false; }

    bool SetConnectionUserData(HSteamNetConnection hPeer, int64 nUserData)
    {
        Entry* e = find((uint32_t)hPeer);
        if (!e)
            return false;
        e->userData = nUserData;
        return true;
    }

    int64 GetConnectionUserData(HSteamNetConnection hPeer)
    {
        Entry* e = find((uint32_t)hPeer);
        return e ? e->userData : -1;
    }

    void SetConnectionName(HSteamNetConnection hPeer, const char* pszName)
    { (void)hPeer; (void)pszName; }

    bool GetConnectionName(HSteamNetConnection hPeer, char* pszName, int nMaxLen)
    { (void)hPeer; (void)pszName; (void)nMaxLen; return false; }

    EResult SendMessageToConnection(HSteamNetConnection hConn, const void* pData, uint32 cbData,
                                    int nSendFlags, int64* pOutMessageNumber)
    { (void)hConn; (void)pData; (void)cbData; (void)nSendFlags; (void)pOutMessageNumber; return k_EResultOK; }

    /* The bridge must refuse a mismatched batch *before* reaching the SDK, so the stub
     * records every call: "no messages were sent" is then observable rather than inferred. */
    void SendMessages(int nMessages, SteamNetworkingMessage_t** pMessages,
                      int64* pOutMessageNumberOrResult, bool bDeleteFailedMessages)
    {
        ++sendCalls;
        sendMessageCount += nMessages;
        for (int index = 0; index < nMessages; ++index)
        {
            int64 result = mixedSendResults && index > 0
                ? (index == 1 ? -(int64)k_EResultLimitExceeded : 0) : index + 1;
            pOutMessageNumberOrResult[index] = result;
            if (result > 0 || bDeleteFailedMessages)
            {
                pMessages[index]->Release();
                ++runtimeReleases;
                if (!bDeleteFailedMessages) pMessages[index] = NULL;
            }
        }
    }

    EResult FlushMessagesOnConnection(HSteamNetConnection hConn)
    { (void)hConn; return k_EResultOK; }

    int ReceiveMessagesOnConnection(HSteamNetConnection hConn, SteamNetworkingMessage_t** ppOutMessages,
                                    int nMaxMessages)
    { (void)hConn; (void)ppOutMessages; (void)nMaxMessages; return 0; }

    EResult GetConnectionRealTimeStatus(HSteamNetConnection hConn,
                                        SteamNetConnectionRealTimeStatus_t* pStatus,
                                        int nLanes,
                                        SteamNetConnectionRealTimeLaneStatus_t* pLanes)
    { (void)hConn; (void)pStatus; (void)nLanes; (void)pLanes; return k_EResultNoConnection; }

    int GetDetailedConnectionStatus(HSteamNetConnection hConn, char* pszBuf, int cbBuf)
    { (void)hConn; (void)pszBuf; (void)cbBuf; return 0; }

    bool GetListenSocketAddress(HSteamListenSocket hSocket, SteamNetworkingIPAddr* address)
    { (void)hSocket; (void)address; return false; }

    bool CreateSocketPair(HSteamNetConnection* pOutConnection1, HSteamNetConnection* pOutConnection2,
                          bool bUseNetworkLoopback, const SteamNetworkingIdentity* pPeerIdentity1,
                          const SteamNetworkingIdentity* pPeerIdentity2)
    {
        (void)bUseNetworkLoopback; (void)pPeerIdentity1; (void)pPeerIdentity2;
        *pOutConnection1 = 201;
        *pOutConnection2 = 202;
        add(201, 0, k_ESteamNetworkingConnectionState_Connected);
        add(202, 0, k_ESteamNetworkingConnectionState_Connected);
        return true;
    }

    EResult ConfigureConnectionLanes(HSteamNetConnection hConn, int nNumLanes, const int* pLanePriorities,
                                     const uint16* pLaneWeights)
    { (void)hConn; (void)nNumLanes; (void)pLanePriorities; (void)pLaneWeights; return k_EResultOK; }

    bool GetIdentity(SteamNetworkingIdentity* pIdentity)
    { (void)pIdentity; return false; }

    ESteamNetworkingAvailability InitAuthentication()
    { return k_ESteamNetworkingAvailability_NeverTried; }

    ESteamNetworkingAvailability GetAuthenticationStatus(SteamNetAuthenticationStatus_t* pDetails)
    { (void)pDetails; return k_ESteamNetworkingAvailability_NeverTried; }

    HSteamNetPollGroup CreatePollGroup() { return k_HSteamNetPollGroup_Invalid; }

    bool DestroyPollGroup(HSteamNetPollGroup hPollGroup) { (void)hPollGroup; return false; }

    bool SetConnectionPollGroup(HSteamNetConnection hConn, HSteamNetPollGroup hPollGroup)
    { (void)hConn; (void)hPollGroup; return true; }

    int ReceiveMessagesOnPollGroup(HSteamNetPollGroup hPollGroup, SteamNetworkingMessage_t** ppOutMessages,
                                   int nMaxMessages)
    { (void)hPollGroup; (void)ppOutMessages; (void)nMaxMessages; return 0; }

    bool ReceivedRelayAuthTicket(const void* pvTicket, int cbTicket,
                                 SteamDatagramRelayAuthTicket* pOutParsedTicket)
    { (void)pvTicket; (void)cbTicket; (void)pOutParsedTicket; return false; }

    int FindRelayAuthTicketForServer(const SteamNetworkingIdentity& identityGameServer,
                                     int nRemoteVirtualPort, SteamDatagramRelayAuthTicket* pOutParsedTicket)
    { (void)identityGameServer; (void)nRemoteVirtualPort; (void)pOutParsedTicket; return 0; }

    HSteamNetConnection ConnectToHostedDedicatedServer(const SteamNetworkingIdentity& identityTarget,
                                                       int nRemoteVirtualPort, int nOptions,
                                                       const SteamNetworkingConfigValue_t* pOptions)
    { (void)identityTarget; (void)nRemoteVirtualPort; (void)nOptions; (void)pOptions; return k_HSteamNetConnection_Invalid; }

    uint16 GetHostedDedicatedServerPort() { return 0; }

    SteamNetworkingPOPID GetHostedDedicatedServerPOPID() { return 0; }

    EResult GetHostedDedicatedServerAddress(SteamDatagramHostedAddress* pRouting)
    { (void)pRouting; return k_EResultFail; }

    HSteamListenSocket CreateHostedDedicatedServerListenSocket(int nLocalVirtualPort, int nOptions,
                                                               const SteamNetworkingConfigValue_t* pOptions)
    { (void)nLocalVirtualPort; (void)nOptions; (void)pOptions; return k_HSteamListenSocket_Invalid; }

    EResult GetGameCoordinatorServerLogin(SteamDatagramGameCoordinatorServerLogin* pLoginInfo,
                                          int* pcbSignedBlob, void* pBlob)
    { (void)pLoginInfo; (void)pcbSignedBlob; (void)pBlob; return k_EResultFail; }

    HSteamNetConnection ConnectP2PCustomSignaling(ISteamNetworkingConnectionSignaling* pSignaling,
                                                  const SteamNetworkingIdentity* pPeerIdentity,
                                                  int nRemoteVirtualPort, int nOptions,
                                                  const SteamNetworkingConfigValue_t* pOptions)
    { (void)pSignaling; (void)pPeerIdentity; (void)nRemoteVirtualPort; (void)nOptions; (void)pOptions; return k_HSteamNetConnection_Invalid; }

    bool ReceivedP2PCustomSignal(const void* pMsg, int cbMsg,
                                 ISteamNetworkingSignalingRecvContext* pContext)
    { (void)pMsg; (void)cbMsg; (void)pContext; return false; }

    bool GetCertificateRequest(int* pcbBlob, void* pBlob, SteamNetworkingErrMsg& errMsg)
    { (void)pcbBlob; (void)pBlob; (void)errMsg; return false; }

    bool SetCertificate(const void* pCertificate, int cbCertificate, SteamNetworkingErrMsg& errMsg)
    { (void)pCertificate; (void)cbCertificate; (void)errMsg; return false; }

    void ResetIdentity(const SteamNetworkingIdentity* pIdentity) { (void)pIdentity; }

    void RunCallbacks() {}

    bool BeginAsyncRequestFakeIP(int nNumPorts) { (void)nNumPorts; return false; }

    void GetFakeIP(int idxFirstPort, SteamNetworkingFakeIPResult_t* pInfo)
    { (void)idxFirstPort; (void)pInfo; }

    HSteamListenSocket CreateListenSocketP2PFakeIP(int idxFakePort, int nOptions,
                                                   const SteamNetworkingConfigValue_t* pOptions)
    { (void)idxFakePort; (void)nOptions; (void)pOptions; return k_HSteamListenSocket_Invalid; }

    EResult GetRemoteFakeIPForConnection(HSteamNetConnection hConn, SteamNetworkingIPAddr* pOutAddr)
    { (void)hConn; (void)pOutAddr; return k_EResultFail; }

    ISteamNetworkingFakeUDPPort* CreateFakeUDPPort(int idxFakeServerPort)
    { (void)idxFakeServerPort; return NULL; }
};

/* ------------------------------------------------------------------ stub utils */

/* `EgmNet_SendMessages` needs an `ISteamNetworkingUtils` to allocate the messages, so the
 * send case drives one.  Only AllocateMessage is load-bearing: it must hand back a message
 * whose Release() actually frees, because the bridge releases bridge/runtime-owned messages
 * on the refusal path. */
ISteamNetworkingUtils::~ISteamNetworkingUtils() {}

static int32_t g_utilsAllocations = 0;
static int32_t g_messageReleases = 0;

static void StubMessageRelease(SteamNetworkingMessage_t* message)
{
    ++g_messageReleases;
    if (message->m_pData)
    {
        free(message->m_pData);
        message->m_pData = NULL;
    }
    message->m_cbSize = 0;
    free(message);
}

struct StubUtils : public ISteamNetworkingUtils
{
    SteamNetworkingMessage_t* AllocateMessage(int cbAllocateBuffer)
    {
        SteamNetworkingMessage_t* message =
            (SteamNetworkingMessage_t*)calloc(1, sizeof(SteamNetworkingMessage_t));
        if (!message)
            return NULL;
        message->m_pfnRelease = StubMessageRelease;
        message->m_pfnFreeData = NULL;
        if (cbAllocateBuffer > 0)
        {
            message->m_pData = malloc((size_t)cbAllocateBuffer);
            if (!message->m_pData)
            {
                free(message);
                return NULL;
            }
            message->m_cbSize = cbAllocateBuffer;
        }
        ++g_utilsAllocations;
        return message;
    }

    ESteamNetworkingAvailability GetRelayNetworkStatus(SteamRelayNetworkStatus_t* pDetails)
    { (void)pDetails; return k_ESteamNetworkingAvailability_CannotTry; }

    float GetLocalPingLocation(SteamNetworkPingLocation_t& result)
    { (void)result; return -1.0f; }

    int EstimatePingTimeBetweenTwoLocations(const SteamNetworkPingLocation_t& a,
                                           const SteamNetworkPingLocation_t& b)
    { (void)a; (void)b; return k_nSteamNetworkingPing_Unknown; }

    int EstimatePingTimeFromLocalHost(const SteamNetworkPingLocation_t& remoteLocation)
    { (void)remoteLocation; return k_nSteamNetworkingPing_Unknown; }

    void ConvertPingLocationToString(const SteamNetworkPingLocation_t& location, char* pszBuf,
                                     int cchBufSize)
    { (void)location; if (pszBuf && cchBufSize > 0) pszBuf[0] = '\0'; }

    bool ParsePingLocationString(const char* pszString, SteamNetworkPingLocation_t& result)
    { (void)pszString; (void)result; return false; }

    bool CheckPingDataUpToDate(float flMaxAgeSeconds) { (void)flMaxAgeSeconds; return false; }

    int GetPingToDataCenter(SteamNetworkingPOPID popID, SteamNetworkingPOPID* pViaRelayPoP)
    { (void)popID; if (pViaRelayPoP) *pViaRelayPoP = 0; return k_nSteamNetworkingPing_Unknown; }

    int GetDirectPingToPOP(SteamNetworkingPOPID popID)
    { (void)popID; return k_nSteamNetworkingPing_Unknown; }

    int GetPOPCount() { return 0; }

    int GetPOPList(SteamNetworkingPOPID* list, int nListSz) { (void)list; (void)nListSz; return 0; }

    SteamNetworkingMicroseconds GetLocalTimestamp() { return 0; }

    void SetDebugOutputFunction(ESteamNetworkingSocketsDebugOutputType eDetailLevel,
                                FSteamNetworkingSocketsDebugOutput pfnFunc)
    { (void)eDetailLevel; (void)pfnFunc; }

    ESteamNetworkingFakeIPType GetIPv4FakeIPType(uint32 nIPv4)
    { (void)nIPv4; return k_ESteamNetworkingFakeIPType_NotFake; }

    EResult GetRealIdentityForFakeIP(const SteamNetworkingIPAddr& fakeIP,
                                     SteamNetworkingIdentity* pOutRealIdentity)
    { (void)fakeIP; (void)pOutRealIdentity; return k_EResultFail; }

    bool SetConfigValue(ESteamNetworkingConfigValue eValue, ESteamNetworkingConfigScope eScopeType,
                        intptr_t scopeObj, ESteamNetworkingConfigDataType eDataType,
                        const void* pArg)
    { (void)eValue; (void)eScopeType; (void)scopeObj; (void)eDataType; (void)pArg; return false; }

    ESteamNetworkingGetConfigValueResult GetConfigValue(ESteamNetworkingConfigValue eValue,
                                                        ESteamNetworkingConfigScope eScopeType,
                                                        intptr_t scopeObj,
                                                        ESteamNetworkingConfigDataType* pOutDataType,
                                                        void* pResult, size_t* cbResult)
    {
        (void)eValue; (void)eScopeType; (void)scopeObj; (void)pOutDataType; (void)pResult;
        (void)cbResult;
        return k_ESteamNetworkingGetConfigValue_BadValue;
    }

    const char* GetConfigValueInfo(ESteamNetworkingConfigValue eValue,
                                   ESteamNetworkingConfigDataType* pOutDataType,
                                   ESteamNetworkingConfigScope* pOutScope)
    { (void)eValue; (void)pOutDataType; (void)pOutScope; return NULL; }

    ESteamNetworkingConfigValue IterateGenericEditableConfigValues(ESteamNetworkingConfigValue eCurrent,
                                                                   bool bEnumerateDevVars)
    { (void)eCurrent; (void)bEnumerateDevVars; return k_ESteamNetworkingConfig_Invalid; }

    void SteamNetworkingIPAddr_ToString(const SteamNetworkingIPAddr& addr, char* buf, size_t cbBuf,
                                        bool bWithPort)
    { (void)addr; (void)bWithPort; if (buf && cbBuf > 0) buf[0] = '\0'; }

    bool SteamNetworkingIPAddr_ParseString(SteamNetworkingIPAddr* pAddr, const char* pszStr)
    { (void)pAddr; (void)pszStr; return false; }

    ESteamNetworkingFakeIPType SteamNetworkingIPAddr_GetFakeIPType(const SteamNetworkingIPAddr& addr)
    { (void)addr; return k_ESteamNetworkingFakeIPType_NotFake; }

    void SteamNetworkingIdentity_ToString(const SteamNetworkingIdentity& identity, char* buf,
                                          size_t cbBuf)
    { (void)identity; if (buf && cbBuf > 0) buf[0] = '\0'; }

    bool SteamNetworkingIdentity_ParseString(SteamNetworkingIdentity* pIdentity, const char* pszStr)
    { (void)pIdentity; (void)pszStr; return false; }
};

/* ------------------------------------------------------------------ harness helpers */

static const uint32_t kCtxToken = 0xC0FFEEu;

static void OpenFakeContext(StubSockets* sockets, uint64_t token, ISteamNetworkingUtils* utils = NULL)
{
    AcquireSRWLockExclusive(&g_contextLock);
    g_context.open = 1;
    g_context.opening = 0;
    g_context.token = token;
    g_context.sockets = sockets;
    g_context.utils = utils;
    g_context.sinkRegistered = 0;
    g_context.deliveryMode = (int32_t)EGMT_CALLBACK_MODE_NOT_REGISTERED;
    g_context.queueHead = 0;
    g_context.queueCount = 0;
    g_context.nextSequence = 0;
    memset(&g_context.api, 0, sizeof(g_context.api));
    ReleaseSRWLockExclusive(&g_contextLock);
}

static int32_t TrackedCount(void)
{
    int32_t n;
    AcquireSRWLockExclusive(&g_messageLock);
    n = g_trackedConnectionCount;
    ReleaseSRWLockExclusive(&g_messageLock);
    return n;
}

static void ClearRegistry(void)
{
    while (TrackedCount() > 0)
    {
        uint32_t handle;
        AcquireSRWLockExclusive(&g_messageLock);
#ifdef POST_FIX
        handle = g_trackedConnections[0].handle;
#else
        handle = g_trackedConnections[0];
#endif
        ReleaseSRWLockExclusive(&g_messageLock);
        EgmUntrackConnection(handle);
    }
}

/* Register a connection through the real export, so the fixture never depends on the
 * registry's internal shape.  Returns the handle the bridge now tracks. */
static uint32_t RegisterViaConnectP2P(StubSockets* sockets, uint64_t tag, uint32_t handle)
{
    EgmNetConnectRequest request;
    EgmNetConnectResult result;
    memset(&request, 0, sizeof(request));
    memset(&result, 0, sizeof(result));

    request.structSize = (uint32_t)sizeof(EgmNetConnectRequest);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = kCtxToken;
    request.remoteSteamId = 76561198000000001ULL;
    request.connectionTag = (int64_t)tag;
    request.virtualPort = 7;
    request.lanes.laneCount = 0;
    request.lanes.pollGroup = 0;

    result.structSize = (uint32_t)sizeof(EgmNetConnectResult);

    sockets->connectHandle = handle;
    sockets->connectUserData = (int64_t)tag;

    int32_t native = EgmNet_ConnectP2P(&request, &result);
    if (native != EGMT_OK)
    {
        printf("    !! EgmNet_ConnectP2P failed: %d (%s)\n", (int)native, result.detail);
        return 0;
    }
    return result.connection;
}

#ifdef POST_FIX
struct Counts
{
    uint64_t closed;
    uint64_t gone;
    uint64_t mismatched;
    uint64_t closeFailed;
    uint64_t unverified;

    /* The caller-side write path (CloseConnection / SendMessages) reports into its own
     * counters: a mismatch found because the *caller* named a recycled handle must not be
     * mixed up with one found during context teardown. */
    uint64_t mismatchedByCaller;
    uint64_t goneByCaller;
    uint64_t unverifiedByCaller;
};

static Counts SnapCounts(void)
{
    Counts c;
    AcquireSRWLockExclusive(&g_messageLock);
    c.closed = g_messages.connectionsClosedByContext;
    c.gone = g_messages.connectionsGoneByContext;
    c.mismatched = g_messages.connectionsMismatchedByContext;
    c.closeFailed = g_messages.connectionsCloseFailedByContext;
    c.unverified = g_messages.connectionsUnverifiedByContext;
    c.mismatchedByCaller = g_messages.connectionsMismatchedByCaller;
    c.goneByCaller = g_messages.connectionsGoneByCaller;
    c.unverifiedByCaller = g_messages.connectionsUnverifiedByCaller;
    ReleaseSRWLockExclusive(&g_messageLock);
    return c;
}
#endif

/* ------------------------------------------------------------------ cases */

/* 01: a registration whose token still matches is closed exactly once and leaves nothing
 * behind. */
static void Case01(StubSockets* sockets)
{
    printf("  case 01 ownership verified -> one close, registry empty\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    uint64_t token = 0;
    EgmAllocateConnectionTokenValue(&token);
    uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
    Check("connection was handed out", handle == 100);
    CheckEq("registry has one entry", TrackedCount(), 1);

    int32_t before = sockets->closeCalls;
#ifdef POST_FIX
    Counts c0 = SnapCounts();
#endif
    int32_t native = EgmNet_CloseContext(kCtxToken);
    CheckEq("CloseContext returned OK", native, EGMT_OK);
    CheckEq("exactly one CloseConnection", sockets->closeCalls - before, 1);
    CheckEq("registry is empty", TrackedCount(), 0);
#ifdef POST_FIX
    Counts c1 = SnapCounts();
    CheckEq("connectionsClosedByContext", (long long)(c1.closed - c0.closed), 1);
    CheckEq("connectionsMismatchedByContext", (long long)(c1.mismatched - c0.mismatched), 0);
    CheckEq("connectionsGoneByContext", (long long)(c1.gone - c0.gone), 0);
    CheckEq("connectionsCloseFailedByContext", (long long)(c1.closeFailed - c0.closeFailed), 0);
    CheckEq("connectionsUnverifiedByContext", (long long)(c1.unverified - c0.unverified), 0);
#endif
}

/* 02: the handle was recycled -- the object at that index now carries a different token.
 * The context must drop our stale registration and must not close the object. */
static void Case02(StubSockets* sockets)
{
    printf("  case 02 handle reused -> registration dropped, zero closes\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    uint64_t token = 0, otherToken = 0;
    EgmAllocateConnectionTokenValue(&token);
    EgmAllocateConnectionTokenValue(&otherToken);
    uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
    Check("connection was handed out", handle == 100);
    CheckEq("registry has one entry", TrackedCount(), 1);

    /* The runtime recycled handle 100 for a different connection: same integer, different
     * user data. */
    sockets->setUserData(100, (int64_t)otherToken);

    int32_t before = sockets->closeCalls;
#ifdef POST_FIX
    Counts c0 = SnapCounts();
#endif
    int32_t native = EgmNet_CloseContext(kCtxToken);
    CheckEq("CloseContext returned OK", native, EGMT_OK);
    CheckEq("zero CloseConnection calls", sockets->closeCalls - before, 0);
    CheckEq("stale registration dropped", TrackedCount(), 0);
    Check("the recycled object is still present in the SDK", sockets->find(100) != NULL);
#ifdef POST_FIX
    Counts c1 = SnapCounts();
    CheckEq("connectionsMismatchedByContext", (long long)(c1.mismatched - c0.mismatched), 1);
    CheckEq("connectionsClosedByContext", (long long)(c1.closed - c0.closed), 0);
#endif
}

/* 03: GetConnectionInfo says the handle is gone.  Drop the registration, close nothing. */
static void Case03(StubSockets* sockets)
{
    printf("  case 03 handle already gone -> registration dropped, zero closes\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    uint64_t token = 0;
    EgmAllocateConnectionTokenValue(&token);
    uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
    Check("connection was handed out", handle == 100);

    sockets->failInfo = true;
    int32_t before = sockets->closeCalls;
#ifdef POST_FIX
    Counts c0 = SnapCounts();
#endif
    int32_t native = EgmNet_CloseContext(kCtxToken);
    CheckEq("CloseContext returned OK", native, EGMT_OK);
    CheckEq("zero CloseConnection calls", sockets->closeCalls - before, 0);
    CheckEq("registration dropped", TrackedCount(), 0);
    sockets->failInfo = false;
#ifdef POST_FIX
    Counts c1 = SnapCounts();
    CheckEq("connectionsGoneByContext", (long long)(c1.gone - c0.gone), 1);
#endif
}

#if EGMT_BUILD_ID >= 2026120301u
struct CleanupSockets : public StubSockets
{
    int pollCloses = 0, listenCloses = 0;
    bool CloseConnection(HSteamNetConnection peer, int reason, const char* debug, bool linger) override
    {
        return peer != 100 && StubSockets::CloseConnection(peer, reason, debug, linger);
    }
    bool DestroyPollGroup(HSteamNetPollGroup) override { ++pollCloses; return false; }
    bool CloseListenSocket(HSteamListenSocket) override { ++listenCloses; return true; }
};

static void Case04(StubSockets*)
{
    CleanupSockets sockets;
    ClearRegistry();
    OpenFakeContext(&sockets, kCtxToken);
    g_context.sink.Attach(&g_context, kCtxToken);
    uint64_t first = 0, second = 0;
    EgmAllocateConnectionTokenValue(&first);
    EgmAllocateConnectionTokenValue(&second);
    CheckEq("faulting connection registered", RegisterViaConnectP2P(&sockets, first, 100), 100);
    CheckEq("healthy connection registered", RegisterViaConnectP2P(&sockets, second, 101), 101);
    EgmTrackPollGroup(5);
    EgmTrackListenSocket(6);
    CheckEq("failed native connection reports error", EgmNet_CloseContext(kCtxToken), EGMT_ERR_INTERNAL);
    CheckEq("later healthy connection closes", sockets.closeCalls, 1);
    CheckEq("failing poll group still attempted", sockets.pollCloses, 1);
    CheckEq("listener attempted despite previous errors", sockets.listenCloses, 1);
    CheckEq("old connection registrations retired", TrackedCount(), 0);
    uint32_t handles[2];
    CheckEq("failed poll group cannot contaminate next context", EgmSnapshotPollGroups(handles, 2), 0);
    CheckEq("listener registration retired", EgmSnapshotListenSockets(handles, 2), 0);
    Check("failed close still ends the context", !g_context.open && !g_context.opening && !g_context.token);
    CheckEq("old token cannot repeat teardown", EgmNet_CloseContext(kCtxToken), EGMT_ERR_CONTEXT_NOT_OPEN);

    EgmNetContextInfo info = {};
    info.structSize = sizeof(info);
    g_context.opening = 1;
    CheckEq("contender cannot steal a reserved context", EgmNet_OpenContext(NULL, &info), EGMT_ERR_CONTEXT_ALREADY_OPEN);
    CheckEq("contender preserves owner's opening reservation", g_context.opening, 1);
    g_context.opening = 0;
    info.structSize = sizeof(info);
    Check("fresh open reaches runtime instead of busy", EgmNet_OpenContext(NULL, &info) != EGMT_ERR_CONTEXT_ALREADY_OPEN);
    Check("the owner releases its own failed open reservation", !g_context.opening);

    StubUtils utils;
    OpenFakeContext(&sockets, kCtxToken, &utils);
    EgmNetSendEntry entries[2] = {};
    uint8_t payload = 1;
    entries[0].size = 1;
    entries[0].data = &payload;
    entries[1].size = 1;
    EgmNetSendRequest request = {};
    request.structSize = sizeof(request);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = kCtxToken;
    request.entries = entries;
    request.entryCount = 2;
    int32_t allocations = g_utilsAllocations;
    for (int mode = 0; mode < 2; ++mode)
    {
        EgmNetSendResultEntry slots[2] = {};
        EgmNetSendResult result = {};
        result.structSize = sizeof(result);
        result.entries = slots;
        result.entriesCapacity = 2;
        request.allocateMode = mode;
        CheckEq("empty data with a positive size rejects the entire batch", EgmNet_SendMessages(&request, &result), EGMT_ERR_INVALID_ARGUMENT);
        CheckEq("invalid input does not allocate any native messages", g_utilsAllocations, allocations);
    }
    CheckEq("invalid batch cannot reach the SDK", sockets.sendCalls, 0);
    CheckEq("fresh context can be closed", EgmNet_CloseContext(kCtxToken), EGMT_OK);
}
#else
static void Case04(StubSockets* sockets)
{
    printf("  case 04 CloseConnection fails -> registration kept, retryable\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    uint64_t token = 0;
    EgmAllocateConnectionTokenValue(&token);
    uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
    Check("connection was handed out", handle == 100);

    sockets->failClose = true;
    int32_t before = sockets->closeCalls;
#ifdef POST_FIX
    Counts c0 = SnapCounts();
#endif
    int32_t native = EgmNet_CloseContext(kCtxToken);
    CheckEq("CloseContext reports cleanup failure", native, EGMT_ERR_INTERNAL);
    CheckEq("zero successful closes", sockets->closeCalls - before, 0);
    CheckEq("registration kept", TrackedCount(), 1);
#ifdef POST_FIX
    Counts c1 = SnapCounts();
    CheckEq("connectionsCloseFailedByContext", (long long)(c1.closeFailed - c0.closeFailed), 1);
    CheckEq("connectionsClosedByContext", (long long)(c1.closed - c0.closed), 0);
#endif

    /* Reopen and let the retry succeed: the retained entry is ours and must be closed. */
    sockets->failClose = false;
    int32_t before2 = sockets->closeCalls;
#ifdef POST_FIX
    Counts c2 = SnapCounts();
#endif
    int32_t native2 = EgmNet_CloseContext(kCtxToken);
    CheckEq("retry CloseContext returned OK", native2, EGMT_OK);
    CheckEq("retry closed exactly once", sockets->closeCalls - before2, 1);
    CheckEq("registry empty after retry", TrackedCount(), 0);
#ifdef POST_FIX
    Counts c3 = SnapCounts();
    CheckEq("connectionsClosedByContext after retry", (long long)(c3.closed - c2.closed), 1);
#endif
}
#endif

/* 05: EgmNet_CloseConnectionChecked with the wrong token reports a mismatch, closes nothing,
 * and retires our stale registration; with the right token it closes exactly once. */
static void Case05(StubSockets* sockets)
{
    printf("  case 05 checked close: wrong token retires, right token closes\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    uint64_t token = 0, otherToken = 0;
    EgmAllocateConnectionTokenValue(&token);
    EgmAllocateConnectionTokenValue(&otherToken);
    uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
    Check("connection was handed out", handle == 100);
    CheckEq("registry has one entry", TrackedCount(), 1);

    /* The object at that handle now carries a different token, but the caller still holds
     * the token it registered.  The close is refused and our stale registration retires. */
    sockets->setUserData(100, (int64_t)otherToken);
    int32_t before = sockets->closeCalls;
    int32_t native = EgmNet_CloseConnectionChecked(kCtxToken, handle, token, (int32_t)0, 0);
    CheckEq("mismatch reported", native, EGMT_ERR_CONNECTION_MISMATCH);
    CheckEq("zero CloseConnection calls", sockets->closeCalls - before, 0);
    CheckEq("stale registration retired", TrackedCount(), 0);

    /* A registration that has since been taken over by a *newer* token is not retired by a
     * caller claiming an unrelated one: someone else's entry must survive.  Expressing this
     * needs the token-aware helper, so it is a post-fix-only assertion. */
#ifdef POST_FIX
    uint32_t handle3 = RegisterViaConnectP2P(sockets, token, 300);
    Check("third connection was handed out", handle3 == 300);
    uint64_t third = 0;
    EgmAllocateConnectionTokenValue(&third);
    int32_t native3 = EgmNet_CloseConnectionChecked(kCtxToken, handle3, third, (int32_t)0, 0);
    CheckEq("unrelated token still reported as mismatch", native3, EGMT_ERR_CONNECTION_MISMATCH);
    CheckEq("foreign registration kept", TrackedCount(), 1);
    CheckEq("retire that one for real", EgmUntrackConnectionIfOwned(handle3, token), 1);
    CheckEq("registry empty again", TrackedCount(), 0);
#endif

    /* Right token: closes once and untracks. */
    uint32_t handle2 = RegisterViaConnectP2P(sockets, token, 200);
    Check("second connection was handed out", handle2 == 200);
    CheckEq("registry has one entry again", TrackedCount(), 1);
    int32_t before2 = sockets->closeCalls;
    int32_t native2 = EgmNet_CloseConnectionChecked(kCtxToken, handle2, token, (int32_t)0, 0);
    CheckEq("checked close returned OK", native2, EGMT_OK);
    CheckEq("exactly one CloseConnection", sockets->closeCalls - before2, 1);
    CheckEq("registry empty", TrackedCount(), 0);
}

#ifdef POST_FIX
/* 06: a newer registration at the same handle slot is not evicted by retiring an older
 * token.  This can only be expressed once the token-aware helper exists. */
static void Case06(void)
{
    printf("  case 06 retire-if-owned respects a newer registration\n");
    ClearRegistry();

    uint64_t t1 = 0, t2 = 0;
    EgmAllocateConnectionTokenValue(&t1);
    EgmAllocateConnectionTokenValue(&t2);

    CheckEq("track(handle, t1)", EgmTrackConnection(300, t1), 1);
    CheckEq("retire(handle, t2) is refused", EgmUntrackConnectionIfOwned(300, t2), -1);
    CheckEq("entry survived", TrackedCount(), 1);
    CheckEq("retire(absent)", EgmUntrackConnectionIfOwned(999, t1), 0);
    CheckEq("retire(handle, t1)", EgmUntrackConnectionIfOwned(300, t1), 1);
    CheckEq("registry empty", TrackedCount(), 0);
}
#endif

/* 07: a stale context token is refused. */
static void Case07(StubSockets* sockets)
{
    printf("  case 07 stale context token refused\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);
    CheckEq("close with the live token", EgmNet_CloseContext(kCtxToken), EGMT_OK);
    CheckEq("close again with the same token", EgmNet_CloseContext(kCtxToken), EGMT_ERR_CONTEXT_NOT_OPEN);
}

/* 08: the connection registry has a hard cap.  The 129th connection must be refused loudly
 * (and the object the SDK already handed out closed) rather than silently going unaccounted
 * for -- bookkeeping that quietly stops recording would make "no handle was leaked" untrue.
 * This is pre-existing behaviour, so the case runs in both revisions. */
static void Case08(StubSockets* sockets)
{
    printf("  case 08 connection registry cap: 128 accepted, 129th refused\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    int32_t i;
    int32_t accepted = 0;
    for (i = 0; i < EGMT_MAX_TRACKED_CONNECTIONS; ++i)
    {
        uint64_t tag = 0;
        EgmAllocateConnectionTokenValue(&tag);
        uint32_t handle = RegisterViaConnectP2P(sockets, tag, (uint32_t)(100 + i));
        if (handle != (uint32_t)(100 + i))
            break;
        ++accepted;
    }
    CheckEq("all 128 registrations accepted", accepted, EGMT_MAX_TRACKED_CONNECTIONS);
    CheckEq("registry is full", TrackedCount(), EGMT_MAX_TRACKED_CONNECTIONS);

    /* The 129th: the SDK still hands out an object, but the bridge cannot account for it. */
    EgmNetConnectRequest request;
    EgmNetConnectResult result;
    memset(&request, 0, sizeof(request));
    memset(&result, 0, sizeof(result));
    request.structSize = (uint32_t)sizeof(EgmNetConnectRequest);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = kCtxToken;
    request.remoteSteamId = 76561198000000002ULL;
    request.connectionTag = 0x5151;
    request.virtualPort = 7;
    request.lanes.laneCount = 0;
    request.lanes.pollGroup = 0;
    result.structSize = (uint32_t)sizeof(EgmNetConnectResult);

    sockets->connectHandle = 500;
    sockets->connectUserData = 0x5151;

    int32_t closesBefore = sockets->closeCalls;
    int32_t native = EgmNet_ConnectP2P(&request, &result);
    CheckEq("129th connect refused", native, EGMT_ERR_INTERNAL);
    CheckEq("failure stage is connect", (long long)result.failureStage, (long long)EGMT_STAGE_CONNECT);
    Check("detail names the full registry", strstr(result.detail, "registry is full") != NULL);
    CheckEq("the unaccounted object was closed", sockets->closeCalls - closesBefore, 1);
    CheckEq("the refused handle is the one closed", sockets->lastCloseHandle, 500);
    CheckEq("refused connection left nothing behind in the SDK", sockets->find(500) == NULL ? 1 : 0, 1);
    CheckEq("registry still holds exactly the accepted entries", TrackedCount(), EGMT_MAX_TRACKED_CONNECTIONS);
    CheckEq("no handle was handed out for the refused connect", (long long)result.connection, 0);

    /* The full registry still tears down completely. */
    int32_t beforeCtx = sockets->closeCalls;
    int32_t closed = EgmNet_CloseContext(kCtxToken);
    CheckEq("CloseContext on a full registry returned OK", closed, EGMT_OK);
    CheckEq("every tracked connection was closed exactly once", sockets->closeCalls - beforeCtx, EGMT_MAX_TRACKED_CONNECTIONS);
    CheckEq("registry empty after the teardown", TrackedCount(), 0);
}

/* 09: the caller closes a handle the runtime already recycled.  The write path has to check
 * ownership first: report the mismatch, retire our stale registration, and leave the
 * runtime's new object completely alone. */
static void Case09(StubSockets* sockets)
{
    printf("  case 09 close: handle recycled -> mismatch, new object untouched\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    uint64_t token = 0, otherToken = 0;
    EgmAllocateConnectionTokenValue(&token);
    EgmAllocateConnectionTokenValue(&otherToken);

    uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
    CheckEq("connection registered", (long long)handle, 100);
    CheckEq("registry has one entry", TrackedCount(), 1);

    /* That integer now belongs to a different connection (different user data). */
    sockets->setUserData(100, (int64_t)otherToken);

    int32_t before = sockets->closeCalls;
#ifdef POST_FIX
    Counts c0 = SnapCounts();
#endif
    int32_t native = EgmNet_CloseConnection(kCtxToken, 100, 0, 0);
    CheckEq("recycled handle reported as a mismatch", native, EGMT_ERR_CONNECTION_MISMATCH);
    CheckEq("CloseConnection was not called", sockets->closeCalls - before, 0);
    CheckEq("the stale registration was retired", TrackedCount(), 0);
    /* Pre-fix this handle was closed out from under us, so the lookup may be NULL: never
     * dereference it without checking, or a failing run turns into a crash with no verdict. */
    {
        StubSockets::Entry* survivor = sockets->find(100);
        CheckEq("the runtime's new object is still there", survivor == NULL ? 0 : 1, 1);
        CheckEq("its user data is unchanged",
                survivor == NULL ? -1 : (long long)survivor->userData, (long long)otherToken);
        CheckEq("its connection state is unchanged",
                survivor == NULL ? -1 : (long long)survivor->state,
                (long long)k_ESteamNetworkingConnectionState_Connected);
    }
#ifdef POST_FIX
    Counts c1 = SnapCounts();
    CheckEq("connectionsMismatchedByCaller", (long long)(c1.mismatchedByCaller - c0.mismatchedByCaller), 1);
    CheckEq("connectionsGoneByCaller", (long long)(c1.goneByCaller - c0.goneByCaller), 0);
    CheckEq("no context close was recorded", (long long)(c1.closed - c0.closed), 0);
    native = EgmNet_CloseConnection(kCtxToken, 100, 0, 0);
    CheckEq("second close still refused after retirement", native, EGMT_ERR_CONNECTION_MISMATCH);
    CheckEq("second close never touches foreign object", sockets->closeCalls - before, 0);
    Check("foreign connection survives repeat close", sockets->find(100) != NULL);
#endif
}

/* 10: the handle is gone altogether.  There is nothing to close, so the call reports OK and
 * retires the stale registration (the same verdict EgmNet_CloseConnectionChecked gives). */
static void Case10(StubSockets* sockets)
{
    printf("  case 10 close: handle already gone -> OK, registration retired\n");
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken);

    uint64_t token = 0;
    EgmAllocateConnectionTokenValue(&token);

    uint32_t handle = RegisterViaConnectP2P(sockets, token, 200);
    CheckEq("connection registered", (long long)handle, 200);

    /* The runtime forgot the handle outright: GetConnectionInfo cannot find it any more. */
    sockets->remove(200);

    int32_t before = sockets->closeCalls;
#ifdef POST_FIX
    Counts c0 = SnapCounts();
#endif
    int32_t native = EgmNet_CloseConnection(kCtxToken, 200, 0, 0);
    CheckEq("a vanished handle closes as OK", native, EGMT_OK);
    CheckEq("no close was attempted", sockets->closeCalls - before, 0);
    CheckEq("the stale registration was retired", TrackedCount(), 0);
#ifdef POST_FIX
    Counts c1 = SnapCounts();
    CheckEq("connectionsGoneByCaller", (long long)(c1.goneByCaller - c0.goneByCaller), 1);
    CheckEq("connectionsMismatchedByCaller", (long long)(c1.mismatchedByCaller - c0.mismatchedByCaller), 0);
#endif
}

/* 11: a batch that names a recycled handle must not reach the SDK at all -- sending it would
 * put the payload on a stranger's connection.  The bridge releases the messages it allocated
 * and reports the batch as not attempted. */
static void Case11(StubSockets* sockets)
{
    printf("  case 11 send: handle recycled -> mismatch, SDK never called\n");
    StubUtils utils;
    ClearRegistry();
    sockets->Reset();
    OpenFakeContext(sockets, kCtxToken, &utils);

    uint64_t token = 0, otherToken = 0;
    EgmAllocateConnectionTokenValue(&token);
    EgmAllocateConnectionTokenValue(&otherToken);

    uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
    CheckEq("connection registered", (long long)handle, 100);
    sockets->setUserData(100, (int64_t)otherToken);

    static const uint8_t payload[] = { 0x11, 0x22, 0x33, 0x44 };
    EgmNetSendEntry entry;
    memset(&entry, 0, sizeof(entry));
    entry.connection = 100;
    entry.data = payload;
    entry.size = (int32_t)sizeof(payload);
    entry.tag = 0x4242;

    EgmNetSendRequest request;
    EgmNetSendResult result;
    EgmNetSendResultEntry slots[2];
    memset(&request, 0, sizeof(request));
    memset(&result, 0, sizeof(result));
    memset(slots, 0, sizeof(slots));
    request.structSize = (uint32_t)sizeof(EgmNetSendRequest);
    request.abiVersion = EGMT_ABI_VERSION;
    request.contextToken = kCtxToken;
    request.entries = &entry;
    request.entryCount = 1;
    request.deleteFailedMessages = 0;
    request.allocateMode = 0;
    result.structSize = (uint32_t)sizeof(EgmNetSendResult);
    result.entries = slots;
    result.entriesCapacity = 2;
    slots[0].structSize = (uint32_t)sizeof(EgmNetSendResultEntry);

    int32_t beforeClose = sockets->closeCalls;
    int32_t beforeSends = sockets->sendCalls;
    int32_t beforeSent = sockets->sendMessageCount;
#ifdef POST_FIX
    Counts       c0 = SnapCounts();
    uint64_t     kept0, released0, notAttempted0;
    AcquireSRWLockExclusive(&g_messageLock);
    kept0 = g_messages.messagesKeptBack;
    released0 = g_messages.messagesReleasedByBridge;
    notAttempted0 = g_messages.messagesNotAttempted;
    ReleaseSRWLockExclusive(&g_messageLock);
#endif
    int32_t native = EgmNet_SendMessages(&request, &result);
    CheckEq("the batch was refused", native, EGMT_ERR_CONNECTION_MISMATCH);
    CheckEq("the SDK was never called", sockets->sendCalls - beforeSends, 0);
    CheckEq("no message reached the SDK", sockets->sendMessageCount - beforeSent, 0);
    CheckEq("the message was kept back", result.keptBack, 1);
    CheckEq("the message was not attempted", result.entriesNotAttempted, 1);
    CheckEq("the bridge released it itself", result.releasedByBridge, 1);
    CheckEq("the entry slot agrees", slots[0].keptBack, 1);
    CheckEq("the entry slot says not attempted", slots[0].attempted, 0);
    Check("the detail names the mismatched connection",
          strstr(result.detail, "ownership mismatch on connection 100") != NULL);
    CheckEq("the recycled object was not closed", sockets->closeCalls - beforeClose, 0);
    CheckEq("the recycled object survives the batch", sockets->find(100) == NULL ? 0 : 1, 1);
#ifdef POST_FIX
    Counts c1 = SnapCounts();
    CheckEq("connectionsMismatchedByCaller", (long long)(c1.mismatchedByCaller - c0.mismatchedByCaller), 1);
    uint64_t kept1, released1, notAttempted1;
    AcquireSRWLockExclusive(&g_messageLock);
    kept1 = g_messages.messagesKeptBack;
    released1 = g_messages.messagesReleasedByBridge;
    notAttempted1 = g_messages.messagesNotAttempted;
    ReleaseSRWLockExclusive(&g_messageLock);
    CheckEq("messagesKeptBack counted", (long long)(kept1 - kept0), 1);
    CheckEq("messagesReleasedByBridge counted", (long long)(released1 - released0), 1);
    CheckEq("messagesNotAttempted counted", (long long)(notAttempted1 - notAttempted0), 1);
#endif
}

static void Case12(StubSockets* sockets)
{
    printf("  case 12 send: runtime ownership after success, failure and skipped entry\n");
    for (int deleteFailed = 0; deleteFailed <= 1; ++deleteFailed)
    {
        StubUtils utils;
        ClearRegistry();
        sockets->Reset();
        sockets->mixedSendResults = true;
        OpenFakeContext(sockets, kCtxToken, &utils);
        uint64_t token = 0;
        EgmAllocateConnectionTokenValue(&token);
        uint32_t handle = RegisterViaConnectP2P(sockets, token, 100);
        static const uint8_t payload[] = { 1, 2, 3, 4 };
        EgmNetSendEntry entries[3] = {};
        EgmNetSendResultEntry slots[3] = {};
        for (int index = 0; index < 3; ++index)
        {
            entries[index].connection = handle;
            entries[index].data = payload;
            entries[index].size = sizeof(payload);
            entries[index].tag = index + 1;
            slots[index].structSize = sizeof(EgmNetSendResultEntry);
        }
        EgmNetSendRequest request = {};
        request.structSize = sizeof(request);
        request.abiVersion = EGMT_ABI_VERSION;
        request.contextToken = kCtxToken;
        request.entries = entries;
        request.entryCount = 3;
        request.deleteFailedMessages = deleteFailed;
        EgmNetSendResult result = {};
        result.structSize = sizeof(result);
        result.entries = slots;
        result.entriesCapacity = 3;
        EgmNetMessageCounters before = {};
        before.structSize = sizeof(before);
        CheckEq("read counters before send", EgmNet_GetMessageCounters(&before), EGMT_OK);
        int allocationsBefore = g_utilsAllocations;
        int releasesBefore = g_messageReleases;
        CheckEq("mixed batch call succeeds", EgmNet_SendMessages(&request, &result), EGMT_OK);
        int handed = deleteFailed ? 3 : 1;
        int retained = deleteFailed ? 0 : 2;
        CheckEq("SDK called once", sockets->sendCalls, 1);
        CheckEq("SDK saw three messages", sockets->sendMessageCount, 3);
        CheckEq("three real allocations", g_utilsAllocations - allocationsBefore, 3);
        CheckEq("each allocation released once", g_messageReleases - releasesBefore, 3);
        CheckEq("runtime release count", sockets->runtimeReleases, handed);
        CheckEq("result allocations", result.entriesAllocated, 3);
        CheckEq("result queued", result.entriesQueued, 1);
        CheckEq("result LimitExceeded", result.entriesFailed, 1);
        CheckEq("result not attempted", result.entriesNotAttempted, 1);
        CheckEq("result runtime ownership", result.ownedByRuntime, handed);
        CheckEq("result kept back", result.keptBack, retained);
        CheckEq("result bridge releases", result.releasedByBridge, retained);
        CheckEq("success number", slots[0].messageNumberOrResult, 1);
        CheckEq("failed number", slots[1].messageNumberOrResult, -k_EResultLimitExceeded);
        CheckEq("skipped number", slots[2].messageNumberOrResult, 0);
        CheckEq("successful entry queued", slots[0].queued, 1);
        CheckEq("failed entry release", slots[1].releasedByBridge, deleteFailed ? 0 : 1);
        CheckEq("skipped entry release", slots[2].releasedByBridge, deleteFailed ? 0 : 1);
        EgmNetMessageCounters after = {};
        after.structSize = sizeof(after);
        CheckEq("read counters after send", EgmNet_GetMessageCounters(&after), EGMT_OK);
        CheckEq("allocated delta", after.messagesAllocated - before.messagesAllocated, 3);
        CheckEq("handed delta matches runtime ownership",
            after.messagesHandedToRuntime - before.messagesHandedToRuntime, handed);
        CheckEq("bridge release delta", after.messagesReleasedByBridge - before.messagesReleasedByBridge, retained);
        CheckEq("kept back delta", after.messagesKeptBack - before.messagesKeptBack, retained);
        CheckEq("not attempted delta", after.messagesNotAttempted - before.messagesNotAttempted, 1);
        CheckEq("allocated equals handed plus bridge released", after.messagesAllocated - before.messagesAllocated,
            after.messagesHandedToRuntime - before.messagesHandedToRuntime
            + after.messagesReleasedByBridge - before.messagesReleasedByBridge);
    }
}

#ifdef PROBE_REQUEST_FIXTURE
#include "probe_pair_fixture.h"
#include "probe_pair_requests.h"
#endif

#if EGMT_ABI_VERSION >= 5
// Capture options at the SDK call boundary, before the bridge can change the handle.
struct PolicySockets : public StubSockets
{
    int ice, minRate, maxRate, accepts = 0, flushes = 0;
    int64_t tag;
    void Capture(int n, const SteamNetworkingConfigValue_t* options)
    {
        ice = minRate = maxRate = -1;
        tag = 0;
        for (int i = 0; i < n; ++i) {
            const SteamNetworkingConfigValue_t& opt = options[i];
            if (opt.m_eValue == k_ESteamNetworkingConfig_ConnectionUserData && opt.m_eDataType == k_ESteamNetworkingConfig_Int64)
                tag = opt.m_val.m_int64;
            if (opt.m_eDataType != k_ESteamNetworkingConfig_Int32) continue;
            if (opt.m_eValue == k_ESteamNetworkingConfig_SendRateMin) minRate = opt.m_val.m_int32;
            if (opt.m_eValue == k_ESteamNetworkingConfig_SendRateMax) maxRate = opt.m_val.m_int32;
            if (opt.m_eValue == k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable) ice = opt.m_val.m_int32;
        }
    }
    HSteamListenSocket CreateListenSocketP2P(int, int n, const SteamNetworkingConfigValue_t* options) override
    { Capture(n, options); return 15; }
    bool CloseListenSocket(HSteamListenSocket handle) override { return handle == 15; }
    HSteamNetConnection ConnectP2P(const SteamNetworkingIdentity&, int, int n, const SteamNetworkingConfigValue_t* options) override
    { Capture(n, options); add(++connectHandle, tag, k_ESteamNetworkingConnectionState_Connected); return connectHandle; }
    EResult AcceptConnection(HSteamNetConnection) override { ++accepts; return k_EResultOK; }
    EResult FlushMessagesOnConnection(HSteamNetConnection handle) override
    { CheckEq("flush targets owned handle", handle, 1); ++flushes; return k_EResultNoConnection; }
};

struct PolicyUtils : public StubUtils
{
    PolicySockets* sockets;
    bool permit = true;
    int changes = 0;
    bool SetConfigValue(ESteamNetworkingConfigValue key, ESteamNetworkingConfigScope scope, intptr_t target,
                        ESteamNetworkingConfigDataType type, const void* value) override
    {
        Check("enable direct ICE on admitted connection before accept", key == k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable &&
              scope == k_ESteamNetworkingConfig_Connection && target == 3 && type == k_ESteamNetworkingConfig_Int32 &&
              *(const int*)value == (k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Private | k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Public) &&
              sockets->accepts == 0);
        ++changes;
        return permit;
    }
};

static void CaseConnectionPolicy()
{
    ClearRegistry();
    PolicySockets sockets;
    PolicyUtils utils;
    utils.sockets = &sockets;
    OpenFakeContext(&sockets, kCtxToken, &utils);
    EgmNetListenRequest listener = {};
    listener.structSize = sizeof(listener); listener.abiVersion = EGMT_ABI_VERSION; listener.contextToken = kCtxToken;
    listener.listenerTag = -23; listener.maxBytesPerSecond = 900000;
    EgmNetListenResult listening = {}; listening.structSize = sizeof(listening);
    CheckEq("listener succeeds", EgmNet_CreateListenSocketP2P(&listener, &listening), EGMT_OK);
    Check("listener always disables ICE and forwards only configured max", sockets.ice == 0 && sockets.tag == -23 &&
          sockets.minRate == -1 && sockets.maxRate == 900000);
    CheckEq("close listener", EgmNet_CloseListenSocket(kCtxToken, listening.listener), EGMT_OK);
    EgmNetConnectRequest dial = {};
    dial.structSize = sizeof(dial); dial.abiVersion = EGMT_ABI_VERSION; dial.contextToken = kCtxToken;
    dial.remoteSteamId = 123; dial.connectionTag = 30;
    EgmNetConnectResult connected = {}; connected.structSize = sizeof(connected);
    CheckEq("public dial succeeds", EgmNet_ConnectP2P(&dial, &connected), EGMT_OK);
    Check("public dial disables ICE and leaves SDK rates unset", sockets.ice == 0 && sockets.tag == 30 &&
          sockets.minRate == -1 && sockets.maxRate == -1);
    dial.connectionTag = 31; dial.allowIce = 1; dial.minBytesPerSecond = dial.maxBytesPerSecond = 650000;
    CheckEq("friend dial succeeds", EgmNet_ConnectP2P(&dial, &connected), EGMT_OK);
    Check("friend dial enables private/public candidates and fixed rate", sockets.ice == 6 && sockets.tag == 31 &&
          sockets.minRate == 650000 && sockets.maxRate == 650000);
    EgmNetAcceptRequest request = {};
    request.structSize = sizeof(request); request.abiVersion = EGMT_ABI_VERSION; request.contextToken = kCtxToken;
    request.connection = 3; request.allowIce = 1; request.expectedToken = 35;
    sockets.add(3, 34, k_ESteamNetworkingConnectionState_Connecting); EgmTrackConnection(3, 34);
    EgmNetAcceptResult result = {}; result.structSize = sizeof(result);
    CheckEq("no ICE for stale admission", EgmNet_AcceptConnection(&request, &result), EGMT_ERR_CONNECTION_MISMATCH);
    CheckEq("stale admission did not set ICE", utils.changes, 0);
    request.expectedToken = 34; utils.permit = false;
    CheckEq("refused override is reported and not accepted", EgmNet_AcceptConnection(&request, &result), EGMT_ERR_INTERNAL);
    CheckEq("failed override did not accept", sockets.accepts, 0);
    utils.permit = true;
    CheckEq("friend admitted", EgmNet_AcceptConnection(&request, &result), EGMT_OK);
    Check("only explicit permits touched connection ICE", utils.changes == 2 && sockets.accepts == 1);
    sockets.add(4, 36, k_ESteamNetworkingConnectionState_Connecting); EgmTrackConnection(4, 36);
    request.connection = 4; request.allowIce = 0; request.expectedToken = 36;
    CheckEq("default admission succeeds", EgmNet_AcceptConnection(&request, &result), EGMT_OK);
    Check("default admission leaves listener prohibition in place", utils.changes == 2 && sockets.accepts == 2);
    int sdk = 0;
    CheckEq("flush bridge call", EgmNet_FlushMessagesOnConnection(kCtxToken, 1, 30, &sdk), EGMT_OK);
    CheckEq("raw flush EResult preserved", sdk, k_EResultNoConnection);
    CheckEq("stale token cannot flush", EgmNet_FlushMessagesOnConnection(kCtxToken, 1, 31, &sdk), EGMT_ERR_CONNECTION_MISMATCH);
    sockets.find(1)->state = k_ESteamNetworkingConnectionState_ClosedByPeer;
    CheckEq("terminal handle skipped", EgmNet_FlushMessagesOnConnection(kCtxToken, 1, 30, &sdk), EGMT_OK);
    Check("no SDK flush on stale or terminal handle", sdk == 0 && sockets.flushes == 1);
    CheckEq("context cleanup", EgmNet_CloseContext(kCtxToken), EGMT_OK);
}
#endif

/* ------------------------------------------------------------------ main */

int main(void)
{
    StubSockets sockets;

    /* Unbuffered: the pre-fix run is expected to fail, and a crash mid-case would
     * otherwise swallow every line printed before it. */
    setvbuf(stdout, NULL, _IONBF, 0);

    printf("S3-02 native registry fixture (%s)\n",
#ifdef POST_FIX
           "POST_FIX"
#else
           "PRE_FIX"
#endif
    );

    Case01(&sockets);
    Case02(&sockets);
    Case03(&sockets);
    Case04(&sockets);
    Case05(&sockets);
#ifdef POST_FIX
    Case06();
#endif
    Case07(&sockets);
    Case08(&sockets);
    Case09(&sockets);
    Case10(&sockets);
    Case11(&sockets);
    Case12(&sockets);
#if EGMT_ABI_VERSION >= 5
    CaseConnectionPolicy();
#endif
#ifdef PROBE_REQUEST_FIXTURE
    CaseProbeRequests(&sockets);
#endif

    printf("S3-02 native fixture checks=%d failures=%d\n", (int)g_checks, (int)g_failures);
    return g_failures == 0 ? 0 : 1;
}
