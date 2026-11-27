// Offline: replace only the module-presence check and import binding. The bridge
// entry, game-handle checks and SDK inline InitRelayNetworkAccess run unchanged.
#define EGMT_BUILDING_BRIDGE 1
#include "etgm_steam_api_loader.h"
#include <wchar.h>
#include <stdio.h>
#include <string.h>
static bool present, haveUser, haveUtils;
static int binds, lookups, warmCalls, statusReads;
static int clientObject;
static HMODULE FakePresent(LPCWSTR name)
{
    return present && !wcscmp(name, L"steam_api64.dll") ? reinterpret_cast<HMODULE>(&clientObject) : NULL;
}
static int32_t FakeLoad(EtgSteamApi*, const wchar_t*);
#define GetModuleHandleW FakePresent
#define EtgSteamApiLoad FakeLoad
#define main UnusedRegistryMain
#include "registry_fixture.cpp"
#undef main
#undef EtgSteamApiLoad
#undef GetModuleHandleW

struct WarmUtils : public StubUtils
{
    bool CheckPingDataUpToDate(float age) override
    {
        ++warmCalls;
        Check("SDK init requested long-lived ping data", age == 1e10f);
        return false; // measurement is still pending
    }
    ESteamNetworkingAvailability GetRelayNetworkStatus(SteamRelayNetworkStatus_t*) override
    {
        ++statusReads;
        return k_ESteamNetworkingAvailability_Attempting;
    }
};
static WarmUtils utils;
static bool EGMT_CALL Running() { return true; }
static int32_t EGMT_CALL User() { return haveUser ? 19 : 0; }
static int32_t EGMT_CALL Pipe() { return 7; }
static void* EGMT_CALL Client() { return &clientObject; }
static void* EGMT_CALL Interface(void* c, int32_t u, int32_t p, const char* name)
{
    ++lookups;
    Check("requested only Utils004 using current game handles", c == &clientObject && u == 19 && p == 7 && !strcmp(name, STEAMNETWORKINGUTILS_INTERFACE_VERSION));
    return haveUtils ? &utils : NULL;
}
static int32_t FakeLoad(EtgSteamApi* api, const wchar_t*)
{
    ++binds;
    memset(api, 0, sizeof(*api));
    api->module = FakePresent(L"steam_api64.dll");
    api->IsSteamRunning = Running; api->GetHSteamUser = User; api->GetHSteamPipe = Pipe;
    api->SteamClient = Client; api->GetISteamGenericInterface = Interface;
    return EGMT_OK;
}
int main()
{
    CheckEq("missing existing runtime", EgmNet_WarmRelayAccess(), EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING);
    CheckEq("no loader for missing runtime", binds, 0);
    present = true;
    CheckEq("game not initialized", EgmNet_WarmRelayAccess(), EGMT_ERR_STEAM_RUNTIME_NOT_INITIALIZED);
    CheckEq("no interface before initialized", lookups, 0);
    haveUser = true;
    CheckEq("optional Utils unavailable", EgmNet_WarmRelayAccess(), EGMT_ERR_INTERFACE_UNAVAILABLE);
    CheckEq("no warmup without Utils", warmCalls, 0);
    haveUtils = true;
    CheckEq("SDK request succeeds while measurement still pending", EgmNet_WarmRelayAccess(), EGMT_OK);
    CheckEq("one SDK request", warmCalls, 1);
    CheckEq("no readiness wait", statusReads, 0);
    Check("no Sockets context opened", !g_context.open);
    printf("Offline warmup C++: checks=%d failures=%d, no Steam runtime or game\n", g_checks, g_failures);
    return g_failures ? 1 : 0;
}
