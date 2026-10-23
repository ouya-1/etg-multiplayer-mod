using UnityEngine;

namespace EtgMultiplayer
{
    // Native placement can re-enable renderers after AIActor.OnEnable has returned.
    // Only locally generated client actors receive this component, never replicas.
    public sealed class NativeEnemyQuarantine : MonoBehaviour
    {
        // #310：诊断聚合的节流参数（所有流放敌人共享同一条日志）。
        private const float StatInterval = 30f;
        private const int StatMinFrames = 60;

        private Renderer[] renderers;
        private float refreshAt;
        private int warmupFrames = 4;

        // #310 静态计数：每帧只做整数自增，不分配；字符串只在 30 s 窗口里拼一次。
        private static int statFrames;
        private static int statFullRescans;
        private static int statSentinelHits;
        private static int statReenabledFound;
        private static float statNextLogAt;

        public void Suppress()
        {
            statFullRescans++;
            EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(this);
            renderers = GetComponentsInChildren<Renderer>(true);
            refreshAt = Time.unscaledTime + 0.5f;
            HideRenderers();
        }

        private void OnTransformChildrenChanged() { renderers = null; }

        private void LateUpdate()
        {
            statFrames++;
            if (warmupFrames > 0 || renderers == null || Time.unscaledTime >= refreshAt)
            {
                if (warmupFrames > 0) warmupFrames--;
                Suppress();
            }
            // arm 0（默认）：每帧逐 renderer 隐藏，与 #310 之前完全一致。
            else if (!PerfArms.Candidate("C")) HideRenderers();
            // arm C：O(1) 哨兵，只读数组长度与**首个** renderer 的 null/enabled；命中才全量重扫。
            else if (renderers.Length > 0 && (renderers[0] == null || renderers[0].enabled))
            {
                statSentinelHits++;
                Suppress();
            }
            LogStatsIfDue();
        }

        private void HideRenderers()
        {
            if (renderers == null) return;
            int found = 0;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].enabled)
                {
                    renderers[i].enabled = false;
                    found++;
                }
            if (found > 0) statReenabledFound += found;
        }

        private static void LogStatsIfDue()
        {
            if (statFrames < StatMinFrames) return;
            float now = Time.unscaledTime;
            if (now < statNextLogAt) return;
            statNextLogAt = now + StatInterval;
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin == null) return;
            plugin.LogQuarantineStats("QUARANTINE-STATS frames=" + statFrames
                + " fullRescans=" + statFullRescans
                + " sentinelHits=" + statSentinelHits
                + " reenabledFound=" + statReenabledFound);
        }
    }
}
