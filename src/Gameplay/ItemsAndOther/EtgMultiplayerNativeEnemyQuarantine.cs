using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Native placement can re-enable renderers after AIActor.OnEnable has returned.
    // Only locally generated client actors receive this component, never replicas.
    public sealed class NativeEnemyQuarantine : MonoBehaviour
    {
        // Displacement OnEnemyEnabled applied; placement configuration undoes it (#343).
        public Vector3 ExileOffset;
        private readonly List<Renderer> renderers = new List<Renderer>();
        private float refreshAt;
        private bool scanRequired = true;

        public void Suppress()
        {
            EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(this);
            GetComponentsInChildren<Renderer>(true, renderers);
            scanRequired = false;
            refreshAt = Time.unscaledTime + 0.5f + (GetInstanceID() & 15) * (0.5f / 16f);
            HideRenderers();
        }

        private void OnTransformChildrenChanged() { scanRequired = true; }

        private void LateUpdate()
        {
            if (scanRequired) Suppress();
            else if (Time.unscaledTime >= refreshAt)
            {
                GetComponentsInChildren<Renderer>(true, renderers);
                refreshAt = Time.unscaledTime + 0.5f + (GetInstanceID() & 15) * (0.5f / 16f);
            }
            HideRenderers();
        }

        private void HideRenderers()
        {
            for (int i = 0; i < renderers.Count; i++)
                if (renderers[i] != null && renderers[i].enabled) renderers[i].enabled = false;
        }
    }
}
