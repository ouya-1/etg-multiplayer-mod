using UnityEngine;

namespace EtgMultiplayer
{
    internal interface IRevivalTraversalHost
    {
        bool RevivalTraversalActive { get; }
        void CaptureRevivalTraversal(GameManager gm);
    }

    internal sealed class RevivalTraversalState
    {
        private int revivalTraversalSamples;
        private float revivalTraversalNextAt;
        private float revivalTraversalUntil;

        internal void Begin()
        {
            revivalTraversalSamples = 20;
            revivalTraversalNextAt = Time.unscaledTime;
            revivalTraversalUntil = Time.unscaledTime + 40f;
        }

        internal void Clear()
        {
            revivalTraversalSamples = 0;
            revivalTraversalNextAt = revivalTraversalUntil = 0f;
        }

        internal void Tick(IRevivalTraversalHost host)
        {
            if (revivalTraversalSamples <= 0) return;
            GameManager gm = GameManager.Instance;
            float now = Time.unscaledTime;
            if (!host.RevivalTraversalActive || gm == null || gm.IsLoadingLevel
                || gm.IsFoyer || now >= revivalTraversalUntil)
            {
                Clear();
                return;
            }
            if (now < revivalTraversalNextAt) return;
            revivalTraversalNextAt = now + 2f;
            revivalTraversalSamples--;
            host.CaptureRevivalTraversal(gm);
        }
    }
}
