using System;
using System.Globalization;
using System.Text;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum CombatProfilePart
        {
            Core, ConsumablesHud, DeathSummary, Projectiles, PlayerShots, PlayerMeshes, Rockets, BossPresentation, Telegraphs, Count
        }

        private static readonly string[] CombatProfileNames =
            { "core", "consumablesHud", "deathSummary", "projectiles", "playerShots", "playerMeshes", "rockets", "bossPresentation", "telegraphs" };
        private readonly double[] combatProfileFrame = new double[(int)CombatProfilePart.Count];
        private readonly double[] combatProfileTotal = new double[(int)CombatProfilePart.Count];
        private readonly double[] combatProfileMax = new double[(int)CombatProfilePart.Count];
        private readonly long[] combatProfileCount = new long[(int)CombatProfilePart.Count];
        private readonly int[] combatProfilePeakFrame = new int[(int)CombatProfilePart.Count];
        private long combatProfileMark;

        private void ProfileCombatBegin()
        {
            if (profileEnabled) combatProfileMark = profileClock.ElapsedTicks;
        }

        // Nested measurements never enter ProfileMark or perfFramePluginMs:
        // the enclosing combat phase already includes all of this work.
        private void ProfileCombatMark(CombatProfilePart part)
        {
            if (!profileEnabled) return;
            long now = profileClock.ElapsedTicks;
            double ms = ProfileSeconds(now - combatProfileMark) * 1000.0;
            combatProfileMark = now;
            int i = (int)part;
            combatProfileFrame[i] += ms;
            combatProfileTotal[i] += ms;
            combatProfileCount[i]++;
            if (ms > combatProfileMax[i])
            {
                combatProfileMax[i] = ms;
                combatProfilePeakFrame[i] = UnityEngine.Time.frameCount;
            }
        }

        private void ClearCombatProfileFrame()
        {
            Array.Clear(combatProfileFrame, 0, combatProfileFrame.Length);
        }

        private string CombatProfileFrameDetails()
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < CombatProfileNames.Length; i++)
                text.Append(' ').Append(CombatProfileNames[i]).Append('=')
                    .Append(combatProfileFrame[i].ToString("0.000", CultureInfo.InvariantCulture)).Append("ms");
            return text.ToString();
        }

        private void ReportCombatProfile()
        {
            bool detailed = verboseLogs || perfReportAlways;
            StringBuilder packed = null;
            for (int i = 0; i < CombatProfileNames.Length; i++)
            {
                if (combatProfileCount[i] <= 0) continue;
                string total = combatProfileTotal[i].ToString("0.000", CultureInfo.InvariantCulture);
                string max = combatProfileMax[i].ToString("0.000", CultureInfo.InvariantCulture);
                if (detailed)
                {
                    LogBoth("PROFILE   combat-part=" + CombatProfileNames[i]
                        + " n=" + combatProfileCount[i]
                        + " total=" + total + "ms"
                        + " max=" + max + "ms"
                        + " peakFrame=" + combatProfilePeakFrame[i]);
                    continue;
                }
                if (packed == null)
                    packed = new StringBuilder("PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):");
                packed.Append(' ').Append(CombatProfileNames[i]).Append(',')
                    .Append(combatProfileCount[i].ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(total).Append(',').Append(max).Append(',')
                    .Append(combatProfilePeakFrame[i].ToString(CultureInfo.InvariantCulture));
            }
            if (packed != null) LogBoth(packed.ToString());
        }

        private void ResetCombatProfileWindow()
        {
            Array.Clear(combatProfileTotal, 0, combatProfileTotal.Length);
            Array.Clear(combatProfileMax, 0, combatProfileMax.Length);
            Array.Clear(combatProfileCount, 0, combatProfileCount.Length);
            Array.Clear(combatProfilePeakFrame, 0, combatProfilePeakFrame.Length);
        }
    }
}
