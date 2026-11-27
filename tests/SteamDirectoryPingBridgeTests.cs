using System;
using System.IO;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal static class SteamDirectoryPingBridgeTests
    {
        private static int checks;
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
            ++checks;
            Console.WriteLine("PASS " + label);
        }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetAge(int age);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void GetCounts([Out] int[] counts);

        public static int Main(string[] args)
        {
            string mode = args[0], root = args[1];
            string path = Path.Combine(root, SteamSocketsNative.ModuleFileName);
            var ping = new SteamDirectoryPing();
            IntPtr sdk = IntPtr.Zero;
            Check(SteamSocketsPlatform.GetModuleHandleW("steam_api64.dll") == IntPtr.Zero, "process starts without Steam");
            Check(ping.LocalMarker(Path.Combine(root, "no-such-directory")) == "" && ping.Estimate("a", "b", root) < 0,
                "missing bridge is optional");
            ping.Dispose();
            try
            {
                SteamSocketsNative bridge; SteamSocketsNativeFailure failure; string error;
                Check(SteamSocketsNative.TryLoad(path, root, out bridge, out failure, out error), "real trusted loader: " + error);
                using (bridge)
                {
                    bool old = mode == "old";
                    Check(bridge.BuildId == (old ? 2026112702u : uint.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture)), "named bridge build");
                    IntPtr module = SteamSocketsPlatform.GetModuleHandleW(SteamSocketsNative.ModuleFileName);
                    foreach (string name in new[] { "EgmNet_GetLocalPingMarker", "EgmNet_EstimateDirectoryPing" })
                        Check((SteamSocketsPlatform.GetProcAddress(module, name) != IntPtr.Zero) != old, name);
                }
                Check(ping.LocalMarker(root) == "" && ping.Estimate("a", "b", root) < 0, "no SDK or old bridge returns unknown");
                Check(SteamSocketsPlatform.GetModuleHandleW("steam_api64.dll") == IntPtr.Zero, "directory does not load Steam");
                if (mode == "fixture")
                {
                    sdk = SteamSocketsPlatform.LoadLibraryEx(args[2], IntPtr.Zero,
                        SteamSocketsPlatform.LoadLibrarySearchDllLoadDir | SteamSocketsPlatform.LoadLibrarySearchSystem32);
                    Check(sdk != IntPtr.Zero, "fixture SDK loaded explicitly");
                    var setAge = (SetAge)Marshal.GetDelegateForFunctionPointer(SteamSocketsPlatform.GetProcAddress(sdk, "FixtureAge"), typeof(SetAge));
                    var counts = (GetCounts)Marshal.GetDelegateForFunctionPointer(SteamSocketsPlatform.GetProcAddress(sdk, "FixtureCounts"), typeof(GetCounts));
                    setAge(-1); Check(ping.LocalMarker(root) == "", "no local sample");
                    setAge(300); string local = ping.LocalMarker(root);
                    Check(local == "sdk local é", "inclusive freshness boundary, SDK byte roundtrip");
                    setAge(301); Check(ping.LocalMarker(root) == "", "stale sample, no cached local fallback");
                    setAge(0); Check(ping.LocalMarker(root) == local, "fresh sample after stale");
                    using (File.Open(path + ".build.txt", FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        Check(ping.Estimate(local, "sdk remote 雪", root) == 27, "same batch marker, SDK estimate");
                        Check(ping.Estimate(local, "sdk zero", root) == 0, "zero is known");
                        Check(ping.Estimate(local, "sdk no route", root) < 0, "SDK negative result");
                        Check(ping.Estimate(local, "not recognized", root) < 0, "SDK rejected remote");
                        Check(ping.Estimate("not recognized", "sdk remote 雪", root) < 0, "SDK rejected local");
                        Check(ping.Estimate(local, new string('雪', 341), root) == 99, "1023 UTF-8 bytes is allowed");
                        foreach (string invalid in new[] { null, "", "sdk remote 雪\0suffix", new string('x', 1024), new string('雪', 342) })
                            Check(ping.Estimate(local, invalid, root) < 0, "invalid metadata returns unknown");
                    }
                    int[] calls = new int[5]; counts(calls);
                    Check(calls[0] == 4 && calls[1] == 2, "one SDK sample per LocalMarker, only fresh samples converted");
                    Check(calls[2] == 11 && calls[3] == 4, "only valid-sized input parsed, both locations passed to estimator");
                    Check(calls[4] == 0, "no other interface, callback registration, forced refresh or direct-host estimate");
                }
            }
            finally { ping.Dispose(); if (sdk != IntPtr.Zero) SteamSocketsPlatform.FreeLibrary(sdk); }
            Check(SteamSocketsPlatform.GetModuleHandleW(SteamSocketsNative.ModuleFileName) == IntPtr.Zero, "owned bridge unloaded");
            Console.WriteLine("DIRECTORY_PING_BRIDGE_RESULT mode=" + mode + " checks=" + checks);
            return 0;
        }
    }
}
