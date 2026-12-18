using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EtgmRadialSlowSources : MonoBehaviour
    {
        internal readonly Dictionary<IEnumerator, float> sources = new Dictionary<IEnumerator, float>();
    }

    public partial class EtgMultiplayerPlugin
    {
        public static void NativeRadialSlowPostfix(AIActor target, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return;
            __result = RadialSlowCompositionHelper.ComposeRadialSlow(target, __result);
        }
    }

    internal static class RadialSlowCompositionHelper
    {
        internal static IEnumerator ComposeRadialSlow(AIActor target, IEnumerator routine)
        {
            EtgmRadialSlowSources state = target.gameObject.GetOrAddComponent<EtgmRadialSlowSources>();
            try
            {
                while (target != null)
                {
                    bool running = routine.MoveNext();
                    if (running) state.sources[routine] = target.LocalTimeScale;
                    else state.sources.Remove(routine);
                    float multiplier = state.sources.Count == 0 ? 1f : float.MaxValue;
                    foreach (float contribution in state.sources.Values)
                        multiplier = Mathf.Min(multiplier, contribution);
                    target.LocalTimeScale = multiplier;
                    if (!running) yield break;
                    yield return routine.Current;
                }
            }
            finally
            {
                if (state != null && state.sources.Remove(routine) && target != null)
                {
                    float multiplier = state.sources.Count == 0 ? 1f : float.MaxValue;
                    foreach (float contribution in state.sources.Values)
                        multiplier = Mathf.Min(multiplier, contribution);
                    target.LocalTimeScale = multiplier;
                }
            }
        }
    }
}
