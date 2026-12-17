using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MeduziReplayCore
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

            internal void TickUnderwater(EtgMultiplayerPlugin plugin)
            {
                Tick(plugin, meduziUnderwaterSamples);
            }

            internal void TickUnity(EtgMultiplayerPlugin plugin)
            {
                Tick(plugin, meduziUnitySamples);
            }

            private void Tick(EtgMultiplayerPlugin plugin, Dictionary<int, MeduziAnimationSample> samples)
            {
                foreach (KeyValuePair<int, MeduziAnimationSample> entry in samples)
                {
                    int id = entry.Key;
                    MeduziAnimationSample sample = entry.Value;
                    AIActor actor;
                    if (!plugin.TryGetBossChildrenActor(id, out actor) || actor == null) continue;
                    // This is only a bounded pending-application retry.  Once applied, the native
                    // AIAnimator advances on its own; no PlayUntil* call occurs in this loop.
                    if (!sample.applied) plugin.TryApplyMeduziAnimation(id, actor, sample);
                    if (sample.kind != MeduziPresentationWire.UnityAnimation)
                    {
                        tk2dSpriteAnimator animator = actor.spriteAnimator;
                        string clip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
                        bool playing = animator != null && animator.IsPlaying(sample.name);
                        if (sample.applied && clip == sample.name) sample.observedClip = true;
                        if (sample.applied && sample.observedClip && !playing) sample.completed = true;
                        if (MeduziAnimationTraceEnabled && Time.unscaledTime - sample.lastTraceAt >= 0.05f)
                        {
                            sample.lastTraceAt = Time.unscaledTime;
                            plugin.LogMeduziBodyFrame(id, actor, sample, playing);
                        }
                    }
                    if (sample.completed || Time.unscaledTime - sample.receivedAt > 5f)
                        meduziAnimationExpired.Add(id);
                }
                for (int i = 0; i < meduziAnimationExpired.Count; i++) samples.Remove(meduziAnimationExpired[i]);
                meduziAnimationExpired.Clear();
            }
        }
    }
}
