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
        private sealed class CombatProfileState
        {
            public readonly double[] combatProfileFrame = new double[(int)CombatProfilePart.Count];
            public readonly double[] combatProfileTotal = new double[(int)CombatProfilePart.Count];
            public readonly double[] combatProfileMax = new double[(int)CombatProfilePart.Count];
            public readonly long[] combatProfileCount = new long[(int)CombatProfilePart.Count];
            public readonly int[] combatProfilePeakFrame = new int[(int)CombatProfilePart.Count];
            public long combatProfileMark;
        }

        private readonly CombatProfileState combatProfileState = new CombatProfileState();

        private void ProfileCombatBegin()
        {
            if (profileEnabled) combatProfileState.combatProfileMark = profileClock.ElapsedTicks;
        }

        // Nested measurements never enter ProfileMark or perfFramePluginMs:
        // the enclosing combat phase already includes all of this work.
        private void ProfileCombatMark(CombatProfilePart part)
        {
            if (!profileEnabled) return;
            long now = profileClock.ElapsedTicks;
            double ms = ProfileSeconds(now - combatProfileState.combatProfileMark) * 1000.0;
            combatProfileState.combatProfileMark = now;
            int i = (int)part;
            combatProfileState.combatProfileFrame[i] += ms;
            combatProfileState.combatProfileTotal[i] += ms;
            combatProfileState.combatProfileCount[i]++;
            if (ms > combatProfileState.combatProfileMax[i])
            {
                combatProfileState.combatProfileMax[i] = ms;
                combatProfileState.combatProfilePeakFrame[i] = UnityEngine.Time.frameCount;
            }
        }

        private void ClearCombatProfileFrame()
        {
            Array.Clear(combatProfileState.combatProfileFrame, 0, combatProfileState.combatProfileFrame.Length);
        }

        private string CombatProfileFrameDetails()
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < CombatProfileNames.Length; i++)
                text.Append(' ').Append(CombatProfileNames[i]).Append('=')
                    .Append(combatProfileState.combatProfileFrame[i].ToString("0.000", CultureInfo.InvariantCulture)).Append("ms");
            return text.ToString();
        }

        private void ReportCombatProfile()
        {
            bool detailed = verboseLogs || perfReportAlways;
            StringBuilder packed = null;
            for (int i = 0; i < CombatProfileNames.Length; i++)
            {
                if (combatProfileState.combatProfileCount[i] <= 0) continue;
                string total = combatProfileState.combatProfileTotal[i].ToString("0.000", CultureInfo.InvariantCulture);
                string max = combatProfileState.combatProfileMax[i].ToString("0.000", CultureInfo.InvariantCulture);
                if (detailed)
                {
                    LogBoth("PROFILE   combat-part=" + CombatProfileNames[i]
                        + " n=" + combatProfileState.combatProfileCount[i]
                        + " total=" + total + "ms"
                        + " max=" + max + "ms"
                        + " peakFrame=" + combatProfileState.combatProfilePeakFrame[i]);
                    continue;
                }
                if (packed == null)
                    packed = new StringBuilder("PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):");
                packed.Append(' ').Append(CombatProfileNames[i]).Append(',')
                    .Append(combatProfileState.combatProfileCount[i].ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(total).Append(',').Append(max).Append(',')
                    .Append(combatProfileState.combatProfilePeakFrame[i].ToString(CultureInfo.InvariantCulture));
            }
            if (packed != null) LogBoth(packed.ToString());
        }

        private void ResetCombatProfileWindow()
        {
            Array.Clear(combatProfileState.combatProfileTotal, 0, combatProfileState.combatProfileTotal.Length);
            Array.Clear(combatProfileState.combatProfileMax, 0, combatProfileState.combatProfileMax.Length);
            Array.Clear(combatProfileState.combatProfileCount, 0, combatProfileState.combatProfileCount.Length);
            Array.Clear(combatProfileState.combatProfilePeakFrame, 0, combatProfileState.combatProfilePeakFrame.Length);
        }
    }
}
