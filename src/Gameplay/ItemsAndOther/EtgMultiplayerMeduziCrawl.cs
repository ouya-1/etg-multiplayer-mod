using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Resolve the authored visual reference without running a behavior. Native
        // MeduziUnderwaterBehavior.Start/Update also writes gameplay; never replay it.
        private static void ApplyMeduziCrawlMaterial(BossChildView part)
        {
            if (part.path != "$etgm-meduzi/crawl/" || part.sprite == null || part.source == null
                || part.source.renderer == null) return;
            if (part.material == null)
            {
                Material source = part.source.renderer.sharedMaterial;
                if (source == null || !source.HasProperty("_ReflectionYOffset")) return;
                // This is the visual-only constant from native Start, not a shader
                // change on the prefab, original actor, or another replica.
                part.material = new Material(source);
                part.material.SetFloat("_ReflectionYOffset", 1000f);
            }
            part.sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE;
            part.sprite.renderer.sharedMaterial = part.material;
        }
    }
}