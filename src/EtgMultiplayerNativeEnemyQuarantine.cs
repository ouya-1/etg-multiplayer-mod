using UnityEngine;

namespace EtgMultiplayer
{
    // Native placement can re-enable renderers after AIActor.OnEnable has returned.
    // Only locally generated client actors receive this component, never replicas.
    public sealed class NativeEnemyQuarantine : MonoBehaviour
    {
        // Displacement OnEnemyEnabled applied; placement configuration undoes it (#343).
        public Vector3 ExileOffset;
        private Renderer[] renderers;
        private float refreshAt;
        private int warmupFrames = 4;

        public void Suppress()
        {
            EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(this);
            renderers = GetComponentsInChildren<Renderer>(true);
            refreshAt = Time.unscaledTime + 0.5f;
            HideRenderers();
        }

        private void OnTransformChildrenChanged() { renderers = null; }

        private void LateUpdate()
        {
            if (warmupFrames > 0 || renderers == null || Time.unscaledTime >= refreshAt)
            {
                if (warmupFrames > 0) warmupFrames--;
                Suppress();
            }
            else HideRenderers();
        }

        private void HideRenderers()
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].enabled) renderers[i].enabled = false;
        }
    }
}
