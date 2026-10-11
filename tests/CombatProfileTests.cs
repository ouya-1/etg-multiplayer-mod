using System;
using System.Collections.Generic;
using System.Globalization;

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
        private bool profileEnabled;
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
        public static int Main()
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
            CultureInfo prior = CultureInfo.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                p.ReportCombatProfile();
                Check(p.lines.Count == 2, "reports only measured parts");
                Check(p.lines[0] == "PROFILE   combat-part=core n=2 total=5.000ms max=3.000ms peakFrame=123",
                    "window invariant format and identity");
                Check(p.lines[1].Contains("total=13.000ms max=8.000ms peakFrame=234"), "window maximum not sum");
                Check(p.CombatProfileFrameDetails().Contains(" consumablesHud=8.000ms"), "frame invariant format");
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = prior; }
            p.ResetCombatProfileWindow();
            Check(p.combatProfileTotal[0] == 0 && p.combatProfileMax[1] == 0
                && p.combatProfileCount[0] == 0 && p.combatProfilePeakFrame[1] == 0, "window reset all fields");
            Check(p.combatProfileFrame[1] == 8, "window reset preserves frame");
            p.lines.Clear(); p.ReportCombatProfile();
            Check(p.lines.Count == 0, "reset does not repeat stale windows");
            p.ClearCombatProfileFrame();
            p.profileClock.ticks = 1000; p.ProfileCombatBegin();
            for (int i = 0; i < (int)CombatProfilePart.Count; i++)
            {
                p.profileClock.ticks += i + 1;
                p.ProfileCombatMark((CombatProfilePart)i);
                Check(p.combatProfileFrame[i] == i + 1 && p.combatProfileCount[i] == 1, "all slots " + i);
            }
            p.ReportCombatProfile();
            Check(p.lines.Count == 9 && p.lines[8].Contains("combat-part=telegraphs")
                && p.lines[1].Contains("combat-part=consumablesHud")
                && p.lines[2].Contains("combat-part=deathSummary"), "all labels present");
            p.profileEnabled = false;
            int reads = p.profileClock.reads;
            p.ProfileCombatBegin(); p.ProfileCombatMark(CombatProfilePart.Core);
            Check(p.profileClock.reads == reads && p.combatProfileCount[0] == 1, "disable mid window preserves data");
            Console.WriteLine("COMBAT-PROFILE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
