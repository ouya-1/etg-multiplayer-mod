using UnityEngine;

namespace EtgMultiplayer
{
    internal static class MeduziCrawl
    {
        // Resolve the authored visual reference without running a behavior. Native
        // MeduziUnderwaterBehavior.Start/Update also writes gameplay; never replay it.
        internal static void ApplyMaterial(string path, tk2dSprite sprite, tk2dBaseSprite sourceSprite,
            ref Material material)
        {
            if (path != "$etgm-meduzi/crawl/" || sprite == null || sourceSprite == null
                || sourceSprite.renderer == null) return;
            if (material == null)
            {
                Material source = sourceSprite.renderer.sharedMaterial;
                if (source == null || !source.HasProperty("_ReflectionYOffset")) return;
                // This is the visual-only constant from native Start, not a shader
                // change on the prefab, original actor, or another replica.
                material = new Material(source);
                material.SetFloat("_ReflectionYOffset", 1000f);
            }
            sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE;
            sprite.renderer.sharedMaterial = material;
        }
    }
}