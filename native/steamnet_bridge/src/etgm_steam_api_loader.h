/*
 * etgm_steam_api_loader.h -- locate and bind the game's own Steam runtime.
 *
 * Deliberately narrow:
 *   - No import library for steam_api64.dll is used anywhere in the bridge, so the
 *     bridge cannot accidentally hard-link against a Steam runtime whose ABI differs
 *     from the one the game actually loaded.
 *   - The module the process already has loaded always wins.  Only if no such module
 *     exists do we load the copy sitting next to the host executable.  A second copy
 *     under a different name is never created, and the module is never freed: Steam
 *     callbacks and the game's own runtime outlive any Mod-owned code.
 *   - Nothing here initialises, restarts or shuts down Steam.  `EgmProbeTool_*` may
 *     call Init/Shutdown, but only from the standalone diagnostic executable, never
 *     from the bridge that runs inside the game process.
 *
 * Flat `SteamAPI_*` wrappers are used exclusively.  Those are real exports of the
 * runtime (verified against the retail steam_api64.dll export table), which means the
 * bridge never has to assume an ISteamClient vtable slot index.
 */
#ifndef ETGM_STEAM_API_LOADER_H
#define ETGM_STEAM_API_LOADER_H

#include <windows.h>
#include <stdint.h>

#include "etgm_steamnet_bridge.h"

/* Signatures of the flat wrappers we bind.  These are the C ABI of steam_api64.dll's
 * public exports; the SDK's own steam_api.h declares exactly these shapes. */
typedef bool (EGMT_CALL *EtgPfn_IsSteamRunning)(void);
typedef int32_t (EGMT_CALL *EtgPfn_GetHSteamUser)(void);
typedef int32_t (EGMT_CALL *EtgPfn_GetHSteamPipe)(void);
typedef void* (EGMT_CALL *EtgPfn_SteamClient)(void);
typedef void* (EGMT_CALL *EtgPfn_GetISteamGenericInterface)(void* steamClient, int32_t hSteamUser, int32_t hSteamPipe, const char* version);
typedef void* (EGMT_CALL *EtgPfn_GetISteamUser)(void* steamClient, int32_t hSteamUser, int32_t hSteamPipe, const char* version);
typedef uint64_t (EGMT_CALL *EtgPfn_ISteamUserGetSteamID)(void* steamUser);
typedef bool (EGMT_CALL *EtgPfn_Init)(void);
typedef void (EGMT_CALL *EtgPfn_Shutdown)(void);

/* The Steam callback registry.  Declared here as a function pointer rather than called
 * through steam_api_common.h's own declaration, because that header expands S_API to
 * `__declspec(dllimport)` and the bridge deliberately links against no import library. */
typedef void (EGMT_CALL *EtgPfn_RegisterCallback)(void* pCallbackBase, int32_t iCallback);
typedef void (EGMT_CALL *EtgPfn_UnregisterCallback)(void* pCallbackBase);

struct EtgSteamApi
{
    HMODULE module;
    bool     moduleWasAlreadyLoaded;   /* found via GetModuleHandleW, not LoadLibraryW */
    bool     moduleInHostDirectory;    /* file lives next to the host executable */
    bool     machineMatchesHost;       /* PE Machine == host process architecture */
    uint16_t moduleMachine;
    uint32_t moduleSizeOfImage;
    uint32_t moduleTimeDateStamp;
    wchar_t  modulePath[MAX_PATH];
    wchar_t  moduleFileName[MAX_PATH];
    DWORD    moduleFileSizeLow;
    DWORD    moduleFileSizeHigh;
    uint16_t fileVersion[4];           /* a.b.c.d from VS_FIXEDFILEINFO */
    bool     fileVersionValid;

    EtgPfn_IsSteamRunning             IsSteamRunning;
    EtgPfn_GetHSteamUser              GetHSteamUser;
    EtgPfn_GetHSteamPipe              GetHSteamPipe;
    EtgPfn_SteamClient                SteamClient;
    EtgPfn_GetISteamGenericInterface  GetISteamGenericInterface;
    EtgPfn_GetISteamUser              GetISteamUser;
    EtgPfn_ISteamUserGetSteamID       ISteamUserGetSteamID;
    EtgPfn_Init                       Init;      /* probed only; never called by the bridge */
    EtgPfn_Shutdown                   Shutdown;  /* probed only; never called by the bridge */
    EtgPfn_RegisterCallback           RegisterCallback;    /* required by EgmNet_OpenContext */
    EtgPfn_UnregisterCallback         UnregisterCallback;  /* required by EgmNet_CloseContext */
};

/* Where the host executable lives (trailing separator included). */
inline void EtgHostDirectory(wchar_t* outDir, int outDirChars)
{
    outDir[0] = 0;
    DWORD n = GetModuleFileNameW(NULL, outDir, (DWORD)outDirChars);
    if (n == 0 || n >= (DWORD)outDirChars)
    {
        outDir[0] = 0;
        return;
    }
    for (int i = (int)n - 1; i >= 0; --i)
    {
        if (outDir[i] == L'\\' || outDir[i] == L'/')
        {
            outDir[i + 1] = 0;
            return;
        }
    }
    outDir[0] = 0;
}

/* Read the mapped image headers.  Using the in-memory copy means the numbers describe
 * what is actually running, not what is on disk. */
inline bool EtgReadMappedImageInfo(HMODULE mod, uint16_t* outMachine, uint32_t* outSizeOfImage, uint32_t* outTimeDateStamp)
{
    const BYTE* base = (const BYTE*)mod;
    if (!base)
        return false;
    __try
    {
        const IMAGE_DOS_HEADER* dos = (const IMAGE_DOS_HEADER*)base;
        if (dos->e_magic != IMAGE_DOS_SIGNATURE)
            return false;
        if (dos->e_lfanew <= 0)
            return false;
        const IMAGE_NT_HEADERS* nt = (const IMAGE_NT_HEADERS*)(base + dos->e_lfanew);
        if (nt->Signature != IMAGE_NT_SIGNATURE)
            return false;
        if (nt->FileHeader.SizeOfOptionalHeader < sizeof(IMAGE_OPTIONAL_HEADER))
            return false;
        *outMachine = nt->FileHeader.Machine;
        *outSizeOfImage = nt->OptionalHeader.SizeOfImage;
        *outTimeDateStamp = nt->FileHeader.TimeDateStamp;
        return true;
    }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        return false;
    }
}

inline void EtgReadFileVersion(const wchar_t* path, uint16_t out[4], bool* valid)
{
    out[0] = out[1] = out[2] = out[3] = 0;
    *valid = false;
    DWORD dummy = 0;
    DWORD bytes = GetFileVersionInfoSizeW(path, &dummy);
    if (bytes == 0 || bytes > 64 * 1024)
        return;
    BYTE* buffer = (BYTE*)HeapAlloc(GetProcessHeap(), 0, bytes);
    if (!buffer)
        return;
    if (GetFileVersionInfoW(path, 0, bytes, buffer))
    {
        VS_FIXEDFILEINFO* info = NULL;
        UINT infoLen = 0;
        if (VerQueryValueW(buffer, L"\\", (LPVOID*)&info, &infoLen) && info && infoLen >= sizeof(VS_FIXEDFILEINFO))
        {
            out[0] = (uint16_t)HIWORD(info->dwFileVersionMS);
            out[1] = (uint16_t)LOWORD(info->dwFileVersionMS);
            out[2] = (uint16_t)HIWORD(info->dwFileVersionLS);
            out[3] = (uint16_t)LOWORD(info->dwFileVersionLS);
            *valid = true;
        }
    }
    HeapFree(GetProcessHeap(), 0, buffer);
}

/*
 * Bind the runtime.
 *
 * `explicitPath` (optional) forces a specific steam_api64.dll.  The standalone probe
 * tool uses it to point at the game installation while running from a build directory.
 * The in-game bridge always passes NULL so the loaded-module rule applies.
 *
 * Returns EGMT_OK, or EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING /
 * EGMT_ERR_STEAM_EXPORT_MISSING / EGMT_ERR_UNSUPPORTED_ARCHITECTURE.  On failure
 * `api` is left with module == NULL except where noted; the caller may still read the
 * informational fields that were successfully filled.
 */
inline int32_t EtgSteamApiLoad(EtgSteamApi* api, const wchar_t* explicitPath)
{
    if (!api)
        return EGMT_ERR_INVALID_ARGUMENT;
    ZeroMemory(api, sizeof(*api));
    api->moduleFileName[0] = 0;

    wchar_t hostDir[MAX_PATH];
    EtgHostDirectory(hostDir, MAX_PATH);

    /* 1. Prefer the module the process already owns. */
    HMODULE mod = GetModuleHandleW(L"steam_api64.dll");
    if (mod)
    {
        api->module = mod;
        api->moduleWasAlreadyLoaded = true;
    }
    else
    {
        wchar_t candidate[MAX_PATH];
        candidate[0] = 0;
        if (explicitPath && explicitPath[0])
        {
            lstrcpynW(candidate, explicitPath, MAX_PATH);
        }
        else if (hostDir[0])
        {
            if (lstrlenW(hostDir) + 14 >= MAX_PATH)
                return EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING;
            lstrcpyW(candidate, hostDir);
            lstrcatW(candidate, L"steam_api64.dll");
        }
        if (!candidate[0])
            return EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING;

        DWORD attrs = GetFileAttributesW(candidate);
        if (attrs == INVALID_FILE_ATTRIBUTES)
            return EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING;

        /* LOAD_WITH_ALTERED_SEARCH_PATH: resolve that file's own dependencies relative
         * to that file, without letting the current directory or PATH redirect us. */
        mod = LoadLibraryExW(candidate, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (!mod)
            return EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING;
        api->module = mod;
        api->moduleWasAlreadyLoaded = false;
    }

    DWORD pathLen = GetModuleFileNameW(mod, api->modulePath, MAX_PATH);
    if (pathLen == 0 || pathLen >= MAX_PATH)
        api->modulePath[0] = 0;
    if (api->modulePath[0])
    {
        const wchar_t* slash = api->modulePath;
        for (const wchar_t* p = api->modulePath; *p; ++p)
        {
            if (*p == L'\\' || *p == L'/')
                slash = p + 1;
        }
        lstrcpynW(api->moduleFileName, slash, MAX_PATH);
        int dirChars = (int)(slash - api->modulePath);
        if (dirChars > 0 && dirChars < MAX_PATH)
        {
            wchar_t fileDir[MAX_PATH];
            lstrcpynW(fileDir, api->modulePath, dirChars + 1);
            api->moduleInHostDirectory = (hostDir[0] && lstrcmpiW(fileDir, hostDir) == 0);
        }
    }

    uint16_t machine = 0;
    uint32_t sizeOfImage = 0;
    uint32_t stamp = 0;
    if (EtgReadMappedImageInfo(mod, &machine, &sizeOfImage, &stamp))
    {
        api->moduleMachine = machine;
        api->moduleSizeOfImage = sizeOfImage;
        api->moduleTimeDateStamp = stamp;
#if defined(_M_X64)
        api->machineMatchesHost = (machine == IMAGE_FILE_MACHINE_AMD64);
#elif defined(_M_ARM64)
        api->machineMatchesHost = (machine == IMAGE_FILE_MACHINE_ARM64);
#elif defined(_M_IX86)
        api->machineMatchesHost = (machine == IMAGE_FILE_MACHINE_I386);
#else
        api->machineMatchesHost = false;
#endif
        if (!api->machineMatchesHost)
            return EGMT_ERR_UNSUPPORTED_ARCHITECTURE;
    }

    if (api->modulePath[0])
    {
        WIN32_FILE_ATTRIBUTE_DATA fad;
        if (GetFileAttributesExW(api->modulePath, GetFileExInfoStandard, &fad))
        {
            api->moduleFileSizeLow = fad.nFileSizeLow;
            api->moduleFileSizeHigh = fad.nFileSizeHigh;
        }
        EtgReadFileVersion(api->modulePath, api->fileVersion, &api->fileVersionValid);
    }

    /* 2. Bind the flat wrappers the bridge actually needs.  Any missing export is a hard
     *    failure: the plan forbids discovering that later, and forbids falling back to
     *    the legacy API. */
#define ETGM_BIND(member, name)                                                    \
    do {                                                                           \
        api->member = (EtgPfn_##member)GetProcAddress(mod, name);                   \
        if (!api->member)                                                          \
            return EGMT_ERR_STEAM_EXPORT_MISSING;                                   \
    } while (0)

    ETGM_BIND(IsSteamRunning, "SteamAPI_IsSteamRunning");
    ETGM_BIND(GetHSteamUser, "SteamAPI_GetHSteamUser");
    ETGM_BIND(GetHSteamPipe, "SteamAPI_GetHSteamPipe");
    ETGM_BIND(SteamClient, "SteamClient");
    ETGM_BIND(GetISteamGenericInterface, "SteamAPI_ISteamClient_GetISteamGenericInterface");
    /* The callback registry is part of the core runtime ABI, present in every runtime
     * this bridge can run against; binding it as required means an exotic runtime is
     * refused at load time instead of at the first connection event. */
    ETGM_BIND(RegisterCallback, "SteamAPI_RegisterCallback");
    ETGM_BIND(UnregisterCallback, "SteamAPI_UnregisterCallback");
#undef ETGM_BIND

    /* Optional.  The local SteamID travels in from the caller (see EgmNetProbeInput), so
     * nothing here requires these; they are bound only so a diagnostic build can read the
     * account straight from the runtime for cross-checking.  SteamAPI_Init/Shutdown are
     * likewise probed and never called: the bridge does not own the runtime's lifetime. */
#define ETGM_BIND_OPTIONAL(member, name)                                           \
    do {                                                                           \
        api->member = (EtgPfn_##member)GetProcAddress(mod, name);                   \
    } while (0)

    ETGM_BIND_OPTIONAL(GetISteamUser, "SteamAPI_ISteamClient_GetISteamUser");
    ETGM_BIND_OPTIONAL(ISteamUserGetSteamID, "SteamAPI_ISteamUser_GetSteamID");
    ETGM_BIND_OPTIONAL(Init, "SteamAPI_Init");
    ETGM_BIND_OPTIONAL(Shutdown, "SteamAPI_Shutdown");
#undef ETGM_BIND_OPTIONAL

    return EGMT_OK;
}

/* True when the runtime looks initialised for this process.  Cheap and side-effect free:
 * SteamAPI_IsSteamRunning only checks the client connection, and the handle getters
 * read process globals. */
inline bool EtgSteamApiLooksInitialised(EtgSteamApi* api, int32_t* outUser, int32_t* outPipe)
{
    if (outUser) *outUser = 0;
    if (outPipe) *outPipe = 0;
    if (!api || !api->module)
        return false;
    if (!api->IsSteamRunning || !api->GetHSteamUser || !api->GetHSteamPipe || !api->SteamClient)
        return false;
    int32_t user = api->GetHSteamUser();
    int32_t pipe = api->GetHSteamPipe();
    if (outUser) *outUser = user;
    if (outPipe) *outPipe = pipe;
    if (user == 0 || pipe == 0)
        return false;
    if (api->SteamClient() == NULL)
        return false;
    return true;
}

#endif /* ETGM_STEAM_API_LOADER_H */
