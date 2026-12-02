using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace UnityEngine { public static class Time { public static int frameCount; } }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Clock
        {
            public long ticks;
            public int reads;
            public long ElapsedTicks { get { reads++; return ticks; } }
        }
        private readonly Clock profileClock = new Clock();
        private bool profileEnabled, verboseLogs, perfReportAlways;
        private double perfFramePluginMs = 37;
        private readonly List<string> lines = new List<string>();
        private double ProfileSeconds(long ticks) { return ticks / 1000.0; }
        private void LogBoth(string text) { lines.Add(text); }
        private static int checks, failures;
        private static void Check(bool pass, string name)
        {
            checks++;
            if (!pass) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private void TimeReports(bool verbose)
        {
            const int windows = 50000;
            verboseLogs = verbose;
            lines.Clear();
            ReportCombatProfile();
            int linesPerWindow = lines.Count;
            int bytesPerWindow = Encoding.UTF8.GetByteCount(string.Join("\r\n", lines) + "\r\n");
            for (int warmup = 0; warmup < 1000; warmup++)
            {
                lines.Clear();
                ReportCombatProfile();
            }
            Stopwatch timer = Stopwatch.StartNew();
            for (int window = 0; window < windows; window++)
            {
                lines.Clear();
                ReportCombatProfile();
            }
            timer.Stop();
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "COMBAT-PROFILE TIMING mode={0} windows={1} elapsedMs={2:0.000} linesPerWindow={3} utf8BytesPerWindow={4}",
                verbose ? "legacy" : "quiet", windows, timer.Elapsed.TotalMilliseconds, linesPerWindow, bytesPerWindow));
        }
        public static int Main(string[] args)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.ProfileCombatBegin();
            p.ProfileCombatMark(CombatProfilePart.Core);
            Check(p.profileClock.reads == 0 && p.combatProfileCount[0] == 0, "disabled has no clock or counters");
            p.profileEnabled = true;
            p.profileClock.ticks = 100;
            p.ProfileCombatBegin();
            UnityEngine.Time.frameCount = 123;
            p.profileClock.ticks = 103; p.ProfileCombatMark(CombatProfilePart.Core);
            p.profileClock.ticks = 108; p.ProfileCombatMark(CombatProfilePart.ConsumablesHud);
            Check(p.combatProfileFrame[0] == 3 && p.combatProfileFrame[1] == 5, "exclusive interval cursor");
            Check(p.combatProfileTotal[0] == 3 && p.combatProfileTotal[1] == 5, "window totals");
            Check(p.combatProfileCount[0] == 1 && p.combatProfileCount[1] == 1, "sample counts");
            Check(p.combatProfileMax[1] == 5 && p.combatProfilePeakFrame[1] == 123, "peak identity");
            Check(p.perfFramePluginMs == 37, "nested does not inflate parent");
            p.ClearCombatProfileFrame();
            Check(p.combatProfileFrame[0] == 0 && p.combatProfileFrame[1] == 0, "frame reset");
            Check(p.combatProfileTotal[0] == 3 && p.combatProfileCount[0] == 1, "frame reset preserves window");
            p.profileClock.ticks = 500; p.ProfileCombatBegin();
            UnityEngine.Time.frameCount = 234;
            p.profileClock.ticks = 502; p.ProfileCombatMark(CombatProfilePart.Core);
            p.profileClock.ticks = 510; p.ProfileCombatMark(CombatProfilePart.ConsumablesHud);
            Check(p.combatProfileTotal[0] == 5 && p.combatProfileTotal[1] == 13, "accumulate frames");
            Check(p.combatProfileMax[0] == 3 && p.combatProfilePeakFrame[0] == 123, "smaller sample retains peak");
            Check(p.combatProfileMax[1] == 8 && p.combatProfilePeakFrame[1] == 234, "larger sample replaces peak");
            p.combatProfileTotal[1] = 13.125;
            p.combatProfileMax[1] = 8.375;
            CultureInfo prior = CultureInfo.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                p.ReportCombatProfile();
                Check(p.lines.Count == 1 && p.lines[0] == "PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):"
                    + " core,2,5.000,3.000,123 consumablesHud,2,13.125,8.375,234",
                    "window invariant format and identity");
                const string legacy = "PROFILE   combat-part=core n=2 total=5.000ms max=3.000ms peakFrame=123\n"
                    + "PROFILE   combat-part=consumablesHud n=2 total=13.125ms max=8.375ms peakFrame=234";
                p.verboseLogs = true;
                p.lines.Clear(); p.ReportCombatProfile();
                Check(string.Join("\n", p.lines) == legacy, "verbose keeps legacy lines exactly");
                p.verboseLogs = false;
                p.perfReportAlways = true;
                p.lines.Clear(); p.ReportCombatProfile();
                Check(string.Join("\n", p.lines) == legacy, "perf keeps legacy lines exactly");
                p.perfReportAlways = false;
                Check(p.CombatProfileFrameDetails().Contains(" consumablesHud=8.000ms"), "frame invariant format");
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = prior; }
            p.ResetCombatProfileWindow();
            Check(p.combatProfileTotal[0] == 0 && p.combatProfileMax[1] == 0
                && p.combatProfileCount[0] == 0 && p.combatProfilePeakFrame[1] == 0, "window reset all fields");
            Check(p.combatProfileFrame[1] == 8, "window reset preserves frame");
            p.lines.Clear(); p.ReportCombatProfile();
            Check(p.lines.Count == 0, "reset does not repeat stale windows");
            p.ProfileCombatBegin(); p.ProfileCombatMark(CombatProfilePart.Telegraphs);
            p.ReportCombatProfile();
            Check(p.lines.Count == 1 && p.lines[0] == "PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame): telegraphs,1,0.000,0.000,0",
                "only measured slot retained even at zero milliseconds");
            p.ResetCombatProfileWindow();
            p.lines.Clear();
            p.ClearCombatProfileFrame();
            p.profileClock.ticks = 1000; p.ProfileCombatBegin();
            for (int i = 0; i < (int)CombatProfilePart.Count; i++)
            {
                p.profileClock.ticks += i + 1;
                p.ProfileCombatMark((CombatProfilePart)i);
                Check(p.combatProfileFrame[i] == i + 1 && p.combatProfileCount[i] == 1, "all slots " + i);
            }
            p.ReportCombatProfile();
            Check(p.lines.Count == 1 && p.lines[0] == "PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):"
                + " core,1,1.000,1.000,234 consumablesHud,1,2.000,2.000,234 deathSummary,1,3.000,3.000,234"
                + " projectiles,1,4.000,4.000,234 playerShots,1,5.000,5.000,234 playerMeshes,1,6.000,6.000,234"
                + " rockets,1,7.000,7.000,234 bossPresentation,1,8.000,8.000,234 telegraphs,1,9.000,9.000,234",
                "all nine parts retain fields and order on one line");
            p.profileEnabled = false;
            int reads = p.profileClock.reads;
            p.ProfileCombatBegin(); p.ProfileCombatMark(CombatProfilePart.Core);
            Check(p.profileClock.reads == reads && p.combatProfileCount[0] == 1, "disable mid window preserves data");
            Console.WriteLine("COMBAT-PROFILE checks=" + checks + " failures=" + failures);
            if (failures == 0 && args.Length == 1 && args[0] == "--timing")
            {
                p.TimeReports(true);
                p.TimeReports(false);
            }
            return failures == 0 ? 0 : 1;
        }
    }
}
