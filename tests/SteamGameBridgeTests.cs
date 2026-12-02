using System;
using System.IO;

namespace EtgMultiplayer
{
    internal class GameManager { internal static GameManager Options = new GameManager(); internal StringTableManager.GungeonSupportedLanguages CurrentLanguage; }
    internal class StringTableManager { internal enum GungeonSupportedLanguages { CHINESE, ENGLISH } }

    // The runner adds the real CLI selection, game installer and availability detail. Do not
    // open a Steam context: once a current bridge binds, the missing game identity ends the test.
    public partial class EtgMultiplayerPlugin
    {
        private static string root;
        private static string SteamSocketsBridgeRoot() { return root; }
        private static string SteamSocketsBridgePath() { return Path.Combine(root, SteamSocketsNative.ModuleFileName); }
        private static ulong OwnSteamIdValue() { return 0UL; }
        private static bool UiLanguageIsChinese() { return GameManager.Options.CurrentLanguage == StringTableManager.GungeonSupportedLanguages.CHINESE; }
        private bool verboseLogs;
        private static void LogBoth(string text) { }
        private string steamAvailabilityReason = "", steamSocketsFailure, steamSocketsDetail, steamSocketsProbeSummary;
        private SteamSocketsNative steamSocketsNative;
        private ulong steamSocketsContextToken;
        private void UninstallSteamSocketsBackend() { steamSocketsNative.Dispose(); steamSocketsNative = null; }
        private static void Require(bool ok, string detail) { if (!ok) throw new Exception(detail); }

        public static void Main(string[] args)
        {
            var p = new EtgMultiplayerPlugin();
            p.ParseArgs();
            if (args[0] == "cli") {
                Require(ActiveSteamTransportCapability == args[1], "backend was " + ActiveSteamTransportCapability);
                Require(args[2] == (p.pendingConnectEndpoint == null ? "none" : p.pendingConnectEndpoint.ToString()), "UDP startup changed");
            } else {
                root = args[1]; string which = args[0];
                Require(SteamSocketsPlatform.GetModuleHandleW("steam_api64.dll") == IntPtr.Zero, "fixture must not inherit Steam");
                if (which == "current" || which == "old") {
                    SteamSocketsNative native; SteamSocketsNativeFailure reason; string error;
                    Require(SteamSocketsNative.TryLoad(SteamSocketsBridgePath(), root, out native, out reason, out error), "low-level loader: " + error);
                    using (native) Require(native.BuildId.ToString() == args[2], "unexpected input build " + native.BuildId);
                }
                string failure = "";
                try { p.InstallSteamSocketsBackend(); }
                catch (InvalidOperationException e) { failure = e.Message; }
                if (which == "current") {
                    Require(failure.Contains("no local SteamID") && p.steamAvailabilityReason == "", "game loader should accept the current bridge, then wait for identity: " + failure);
                } else {
                    string expected = which == "missing" ? "ModuleMissing" : which == "nostamp" ? "StampMissing" : which == "mixed" ? "StampMismatch" : "BuildIdMismatch";
                    Require(failure.StartsWith("bridge-load:" + expected + ":") && p.steamAvailabilityReason == SteamGameBridge.InstallFailure,
                        "wrong failure class: " + failure + " / " + p.steamAvailabilityReason);
                    Require(ActiveSteamTransportCapability == "sns2", "silently selected Legacy");
                    foreach (var lang in new[]{ StringTableManager.GungeonSupportedLanguages.ENGLISH, StringTableManager.GungeonSupportedLanguages.CHINESE }) {
                        GameManager.Options.CurrentLanguage = lang; string remedy = p.SteamAvailabilityDetail();
                        Require(remedy.Contains("BepInEx/plugins/etgm_native/") && remedy.Contains("etgm_steamnet_bridge.dll.build.txt")
                            && remedy.Contains("-etgm-steam-backend p2p") && remedy.Contains(lang == StringTableManager.GungeonSupportedLanguages.ENGLISH ? "same package" : "同一安装包"), "remedy: " + remedy);
                    }
                }
                IntPtr resident = SteamSocketsPlatform.GetModuleHandleW(SteamSocketsNative.ModuleFileName);
                Require(SteamSocketsPlatform.GetModuleHandleW("steam_api64.dll") == IntPtr.Zero, "game SDK loaded");
                Require((resident != IntPtr.Zero) == (which == "current"), "only a validated game load may stay resident");
                if (which == "current") {
                    SteamSocketsNative native; SteamSocketsNativeFailure reason; string error;
                    Require(SteamSocketsNative.TryLoad(SteamSocketsBridgePath(), root, out native, out reason, out error,
                        SteamGameBridge.RequiredBuild), "cannot rebind the resident module: " + error);
                    native.Dispose();
                    Require(!native.IsLoaded && SteamSocketsPlatform.GetModuleHandleW(SteamSocketsNative.ModuleFileName) == resident,
                        "game wrapper disposal must retain the original mapped module");
                }
            }
            Console.WriteLine("PASS " + string.Join(" ", args));
        }
    }
}
