using System;
using System.Globalization;
using System.Text;

namespace EtgMultiplayer
{
    internal enum CombatProfilePart
    {
        Core, ConsumablesHud, DeathSummary, Projectiles, PlayerShots, PlayerMeshes, Rockets, BossPresentation, Telegraphs, Count
    }

    internal sealed class CombatProfile
    {
        private static readonly string[] Names =
            { "core", "consumablesHud", "deathSummary", "projectiles", "playerShots", "playerMeshes", "rockets", "bossPresentation", "telegraphs" };

        private readonly double[] frameMs = new double[(int)CombatProfilePart.Count];
        private readonly double[] totalMs = new double[(int)CombatProfilePart.Count];
        private readonly double[] maxMs = new double[(int)CombatProfilePart.Count];
        private readonly long[] count = new long[(int)CombatProfilePart.Count];
        private readonly int[] peakFrame = new int[(int)CombatProfilePart.Count];
        private long markTicks;

        internal void Begin(long now)
        {
            markTicks = now;
        }

        // Nested samples do not enter the plugin's phase or frame totals a second time.
        internal void Mark(CombatProfilePart part, long now, long frequency, Func<int> currentFrame)
        {
            double ms = (double)(now - markTicks) / frequency * 1000.0;
            markTicks = now;
            int i = (int)part;
            frameMs[i] += ms;
            totalMs[i] += ms;
            count[i]++;
            if (ms > maxMs[i])
            {
                maxMs[i] = ms;
                peakFrame[i] = currentFrame();
            }
        }

        internal void ClearFrame()
        {
            Array.Clear(frameMs, 0, frameMs.Length);
        }

        internal string FrameDetails()
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < Names.Length; i++)
                text.Append(' ').Append(Names[i]).Append('=')
                    .Append(frameMs[i].ToString("0.000", CultureInfo.InvariantCulture)).Append("ms");
            return text.ToString();
        }

        internal void Report(bool detailed, IEtgDiagnosticsSink log)
        {
            StringBuilder packed = null;
            for (int i = 0; i < Names.Length; i++)
            {
                if (count[i] <= 0) continue;
                string total = totalMs[i].ToString("0.000", CultureInfo.InvariantCulture);
                string max = maxMs[i].ToString("0.000", CultureInfo.InvariantCulture);
                if (detailed)
                {
                    log.LogBoth("PROFILE   combat-part=" + Names[i]
                        + " n=" + count[i]
                        + " total=" + total + "ms"
                        + " max=" + max + "ms"
                        + " peakFrame=" + peakFrame[i]);
                    continue;
                }
                if (packed == null)
                    packed = new StringBuilder("PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):");
                packed.Append(' ').Append(Names[i]).Append(',')
                    .Append(count[i].ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(total).Append(',').Append(max).Append(',')
                    .Append(peakFrame[i].ToString(CultureInfo.InvariantCulture));
            }
            if (packed != null) log.LogBoth(packed.ToString());
        }

        internal void ResetWindow()
        {
            Array.Clear(totalMs, 0, totalMs.Length);
            Array.Clear(maxMs, 0, maxMs.Length);
            Array.Clear(count, 0, count.Length);
            Array.Clear(peakFrame, 0, peakFrame.Length);
        }
    }
}
