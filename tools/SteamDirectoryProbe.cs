using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Read-only Steam diagnostics. Deliberately exposes no join, leave, create or set-data API.
internal static class SteamDirectoryProbe
{
    private const string Native = "CSteamworks";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetDllDirectory(string path);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] private static extern bool InitSafe();
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern void Shutdown();
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern void RunCallbacks();
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern uint ISteamUtils_GetAppID();
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong ISteamUser_GetSteamID();
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ISteamMatchmaking_RequestLobbyData(ulong lobby);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr ISteamMatchmaking_GetLobbyData(ulong lobby, string key);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong ISteamMatchmaking_GetLobbyOwner(ulong lobby);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ISteamMatchmaking_GetNumLobbyMembers(ulong lobby);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ISteamMatchmaking_GetLobbyMemberLimit(ulong lobby);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern void ISteamMatchmaking_AddRequestLobbyListStringFilter(string key, string value, int comparison);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern void ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable(int slots);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern void ISteamMatchmaking_AddRequestLobbyListDistanceFilter(int distance);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern void ISteamMatchmaking_AddRequestLobbyListResultCountFilter(int count);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong ISteamMatchmaking_RequestLobbyList();
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong ISteamMatchmaking_GetLobbyByIndex(int index);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ISteamUtils_IsAPICallCompleted(ulong call, out bool failed);
    [DllImport(Native, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ISteamUtils_GetAPICallResult(ulong call, IntPtr data, int size, int callback, out bool failed);

    private static string Data(ulong lobby, string key)
    {
        IntPtr ptr = ISteamMatchmaking_GetLobbyData(lobby, key);
        if (ptr == IntPtr.Zero) return "";
        int count = 0;
        while (count < 8192 && Marshal.ReadByte(ptr, count) != 0) count++;
        byte[] bytes = new byte[count];
        Marshal.Copy(ptr, bytes, 0, count);
        return Encoding.UTF8.GetString(bytes).Replace("\r", "\\r").Replace("\n", "\\n");
    }

    private static void Dump(ulong lobby, string source)
    {
        Console.WriteLine("ROOM source={0} id={1} owner={2} members={3} capacity={4}",
            source, lobby, ISteamMatchmaking_GetLobbyOwner(lobby),
            ISteamMatchmaking_GetNumLobbyMembers(lobby), ISteamMatchmaking_GetLobbyMemberLimit(lobby));
        foreach (string key in new[] { "etgm", "etgm_mod", "etgm_discovery", "etgm_proto",
            "etgm_name", "etgm_phase", "etgm_mode", "etgm_visibility" })
            Console.WriteLine("DATA {0}={1}", key, Data(lobby, key));
    }

    private static void Query(ulong target, bool compatible)
    {
        ISteamMatchmaking_AddRequestLobbyListStringFilter("etgm_mod", "etg-multiplayer", 0);
        ISteamMatchmaking_AddRequestLobbyListStringFilter("etgm_discovery", "1", 0);
        if (compatible) ISteamMatchmaking_AddRequestLobbyListStringFilter("etgm_proto", "76", 0);
        ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable(0);
        ISteamMatchmaking_AddRequestLobbyListDistanceFilter(3);
        ISteamMatchmaking_AddRequestLobbyListResultCountFilter(50);
        ulong call = ISteamMatchmaking_RequestLobbyList();
        bool failed;
        Stopwatch timer = Stopwatch.StartNew();
        while (!ISteamUtils_IsAPICallCompleted(call, out failed))
        {
            if (timer.Elapsed.TotalSeconds >= 15) throw new TimeoutException("Lobby list timed out.");
            RunCallbacks();
            Thread.Sleep(50);
        }
        if (failed) throw new IOException("Lobby list API failed.");
        IntPtr buffer = Marshal.AllocHGlobal(4);
        try
        {
            if (!ISteamUtils_GetAPICallResult(call, buffer, 4, 510, out failed) || failed)
                throw new IOException("Lobby list result failed.");
            int count = Marshal.ReadInt32(buffer);
            if (count < 0 || count > 50) throw new IOException("Unexpected lobby count.");
            bool found = false;
            Console.WriteLine("QUERY protocol={0} worldwide=1 count={1}", compatible ? "76" : "any", count);
            for (int i = 0; i < count; i++)
            {
                ulong id = ISteamMatchmaking_GetLobbyByIndex(i);
                Console.WriteLine("RESULT id={0} target={1}", id, id == target);
                if (id == target) { found = true; Dump(id, "public-list"); }
            }
            Console.WriteLine("TARGET_IN_PUBLIC_LIST={0}", found);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static int Main(string[] args)
    {
        if (args.Length != 2) { Console.Error.WriteLine("Usage: SteamDirectoryProbe game-root lobby-id"); return 2; }
        string root = Path.GetFullPath(args[0]);
        ulong lobby;
        if (!ulong.TryParse(args[1], out lobby) || lobby == 0) return 2;
        Directory.SetCurrentDirectory(root);
        if (!SetDllDirectory(Path.Combine(root, "EtG_Data", "Plugins"))) return 2;
        bool initialized = false;
        try
        {
            initialized = InitSafe();
            if (!initialized) throw new IOException("Steam init failed.");
            Console.WriteLine("PROBE utc={0:o} app={1} own={2} mode=read-only-no-join",
                DateTime.UtcNow, ISteamUtils_GetAppID(), ISteamUser_GetSteamID());
            if (ISteamUtils_GetAppID() != 311690) throw new IOException("Wrong Steam app.");
            Query(lobby, true);
            Query(lobby, false);
            bool requested = ISteamMatchmaking_RequestLobbyData(lobby);
            Console.WriteLine("REQUEST_DATA accepted={0}", requested);
            Stopwatch timer = Stopwatch.StartNew();
            while (requested && timer.Elapsed.TotalSeconds < 5)
            {
                RunCallbacks();
                Thread.Sleep(50);
            }
            Dump(lobby, "direct-request");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (initialized) Shutdown(); }
    }
}
