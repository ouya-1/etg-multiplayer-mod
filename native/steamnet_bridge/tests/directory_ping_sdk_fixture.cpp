// Offline steam_api64.dll test double. Reuse the existing SDK-typed StubUtils;
// do not export the registry fixture's copy of the bridge. The managed test loads
// the separately built *product* DLL through its normal trusted loader.
#include "etgm_steamnet_bridge.h"
#define main UnusedRegistryMain
#include "registry_fixture.cpp"
#undef main

static const char kLocal[] = "sdk local \xc3\xa9", kRemote[] = "sdk remote \xe9\x9b\xaa";
static int age, samples, converts, parses, estimates, unexpected;
struct DirectoryUtils : StubUtils
{
    float GetLocalPingLocation(SteamNetworkPingLocation_t& out) override
    { ++samples; out.m_data[0] = 5; return (float)age; }
    void ConvertPingLocationToString(const SteamNetworkPingLocation_t& in, char* out, int capacity) override
    {
        ++converts;
        if (in.m_data[0] == 5 && capacity >= k_cchMaxSteamNetworkingPingLocationString) strcpy_s(out, capacity, kLocal);
        else ++unexpected;
    }
    bool ParsePingLocationString(const char* text, SteamNetworkPingLocation_t& out) override
    {
        ++parses;
        if (!strcmp(text, kLocal)) out.m_data[0] = 5;
        else if (!strcmp(text, kRemote)) out.m_data[0] = 27;
        else if (!strcmp(text, "sdk zero")) out.m_data[0] = 0;
        else if (!strcmp(text, "sdk no route")) out.m_data[0] = 255;
        else if (strlen(text) == k_cchMaxSteamNetworkingPingLocationString - 1) out.m_data[0] = 99;
        else return false;
        return true;
    }
    int EstimatePingTimeBetweenTwoLocations(const SteamNetworkPingLocation_t& a, const SteamNetworkPingLocation_t& b) override
    {
        ++estimates;
        return a.m_data[0] == 5 && b.m_data[0] != 255 ? b.m_data[0] : k_nSteamNetworkingPing_Failed;
    }
    bool CheckPingDataUpToDate(float) override { ++unexpected; return false; }
    int EstimatePingTimeFromLocalHost(const SteamNetworkPingLocation_t&) override { ++unexpected; return -1; }
};
static DirectoryUtils utils;
extern "C" __declspec(dllexport) void FixtureAge(int value) { age = value; }
extern "C" __declspec(dllexport) void FixtureCounts(int* out)
{ out[0] = samples; out[1] = converts; out[2] = parses; out[3] = estimates; out[4] = unexpected; }
extern "C" bool FixtureRunning() { return true; }
extern "C" int FixtureUser() { return 19; }
extern "C" int FixturePipe() { return 7; }
extern "C" void* FixtureClient() { return &utils; }
extern "C" void* FixtureInterface(void* c, int u, int p, const char* name)
{
    if (c == &utils && u == 19 && p == 7 && !strcmp(name, STEAMNETWORKINGUTILS_INTERFACE_VERSION)) return &utils;
    ++unexpected;
    return NULL;
}
extern "C" void FixtureRegister(void*, int) { ++unexpected; }
extern "C" void FixtureUnregister(void*) { ++unexpected; }
#pragma comment(linker, "/export:SteamAPI_IsSteamRunning=FixtureRunning")
#pragma comment(linker, "/export:SteamAPI_GetHSteamUser=FixtureUser")
#pragma comment(linker, "/export:SteamAPI_GetHSteamPipe=FixturePipe")
#pragma comment(linker, "/export:SteamClient=FixtureClient")
#pragma comment(linker, "/export:SteamAPI_ISteamClient_GetISteamGenericInterface=FixtureInterface")
#pragma comment(linker, "/export:SteamAPI_RegisterCallback=FixtureRegister")
#pragma comment(linker, "/export:SteamAPI_UnregisterCallback=FixtureUnregister")
