using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerCosmicVisual
    {
        private tk2dBaseSprite body;
        private Material material;
        internal Shader OriginalShader, AppliedShader;
        private Texture originalTexture, appliedTexture;

        internal void Apply(tk2dBaseSprite target, PlayerCosmicWire.Frame frame,
            Texture canonical, bool supportsStencil, bool metalSkin)
        {
            bool active = (frame.Flags & PlayerCosmicWire.CanonicalRoot) != 0 && !metalSkin
                && (frame.Shader == PlayerCosmicWire.NoStencilShader
                    || frame.Shader == PlayerCosmicWire.EeveeShader
                        && (frame.Flags & PlayerCosmicWire.CanonicalBinding) != 0);
            if (!active || target == null || target.renderer == null || canonical == null)
            {
                Clear();
                return;
            }
            Material current = target.renderer.material;
            if (body != target || material != current) Clear();
            if (current == null)
            {
                Clear();
                return;
            }
            if (material == null)
            {
                body = target;
                material = current;
                OriginalShader = material.shader;
                originalTexture = material.HasProperty("_EeveeTex") ? material.GetTexture("_EeveeTex") : null;
            }
            Shader shader = ShaderCache.Acquire(!supportsStencil || frame.Shader == PlayerCosmicWire.NoStencilShader
                ? PlayerCosmicWire.NoStencilShader : PlayerCosmicWire.EeveeShader);
            if (shader == null) return;
            material.shader = AppliedShader = shader;
            if (material.HasProperty("_EeveeTex"))
            {
                material.SetTexture("_EeveeTex", canonical);
                appliedTexture = canonical;
            }
        }

        internal void Clear()
        {
            if (material != null)
            {
                if (material.HasProperty("_EeveeTex") && material.GetTexture("_EeveeTex") == appliedTexture)
                    material.SetTexture("_EeveeTex", originalTexture);
                if (material.shader == AppliedShader) material.shader = OriginalShader;
            }
            body = null;
            material = null;
            OriginalShader = AppliedShader = null;
            originalTexture = appliedTexture = null;
        }
    }
}
