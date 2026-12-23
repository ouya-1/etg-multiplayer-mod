using System.Collections.Generic;
using MeduziAnimationSample = EtgMultiplayer.EtgMultiplayerPlugin.MeduziAnimationSample;

namespace EtgMultiplayer
{
    internal interface IMeduziReplayHost
    {
        // Return true when the sample can leave its replay channel.
        bool AdvanceReplaySample(int id, MeduziAnimationSample sample);
    }

    internal sealed class MeduziReplayCore
    {
        private readonly Dictionary<int, MeduziAnimationSample> meduziUnderwaterSamples = new Dictionary<int, MeduziAnimationSample>();
        private readonly Dictionary<int, MeduziAnimationSample> meduziUnitySamples = new Dictionary<int, MeduziAnimationSample>();
        private readonly List<int> meduziAnimationExpired = new List<int>();
        private int meduziAnimationReplayDepth;

        internal bool IsReplaying { get { return meduziAnimationReplayDepth > 0; } }
        internal void EnterReplay() { meduziAnimationReplayDepth++; }
        internal void ExitReplay() { meduziAnimationReplayDepth--; }

        internal void StoreUnity(int id, MeduziAnimationSample sample)
        {
            meduziUnitySamples[id] = sample;
        }

        internal void StoreUnderwater(int id, MeduziAnimationSample sample)
        {
            meduziUnderwaterSamples[id] = sample;
        }

        internal void Drop(int id)
        {
            meduziUnderwaterSamples.Remove(id);
            meduziUnitySamples.Remove(id);
        }

        internal void ClearSamples()
        {
            meduziUnderwaterSamples.Clear();
            meduziUnitySamples.Clear();
        }

        internal void ClearExpired() { meduziAnimationExpired.Clear(); }

        internal void TickUnderwater(IMeduziReplayHost host)
        {
            Tick(host, meduziUnderwaterSamples);
        }

        internal void TickUnity(IMeduziReplayHost host)
        {
            Tick(host, meduziUnitySamples);
        }

        private void Tick(IMeduziReplayHost host, Dictionary<int, MeduziAnimationSample> samples)
        {
            foreach (KeyValuePair<int, MeduziAnimationSample> entry in samples)
            {
                if (host.AdvanceReplaySample(entry.Key, entry.Value))
                    meduziAnimationExpired.Add(entry.Key);
            }
            for (int i = 0; i < meduziAnimationExpired.Count; i++) samples.Remove(meduziAnimationExpired[i]);
            meduziAnimationExpired.Clear();
        }
    }
}
