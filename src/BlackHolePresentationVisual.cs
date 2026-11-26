using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class BlackHolePresentationVisual
    {
        internal Material Material;
        private Pixelator pixelator;
        private Vector2 center;

        internal void Apply(BlackHolePresentationWire.Frame frame)
        {
            if (frame.Ended) { Clear(); return; }
            if (Material == null)
            {
                Material = new Material(ShaderCache.Acquire("Brave/Internal/DistortionRadius"));
                pixelator = Pixelator.Instance;
                pixelator.RegisterAdditionalRenderPass(Material);
            }
            center = frame.Center;
            Material.SetFloat("_Strength", frame.Strength);
            Material.SetFloat("_TimePulse", frame.TimePulse);
            Material.SetFloat("_RadiusFactor", frame.RadiusFactor);
            RefreshCenter();
        }

        internal void RefreshCenter()
        {
            if (Material == null) return;
            Vector3 viewport = GameManager.Instance.MainCameraController.Camera.WorldToViewportPoint(center.ToVector3ZUp());
            Material.SetVector("_WaveCenter", new Vector4(viewport.x, viewport.y, 0f, 0f));
        }

        internal void Clear()
        {
            if (Material != null)
            {
                if (pixelator != null) pixelator.DeregisterAdditionalRenderPass(Material);
                Object.Destroy(Material);
            }
            Material = null; pixelator = null;
        }
    }
}
