using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Resolve the authored visual reference without running a behavior. Native
        // MeduziUnderwaterBehavior.Start/Update also writes gameplay; never replay it.
        private static tk2dBaseSprite FindMeduziCrawl(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833"
                || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return null;
            Stack<AttackBehaviorBase> pending = new Stack<AttackBehaviorBase>(actor.behaviorSpeculator.AttackBehaviors);
            HashSet<AttackBehaviorBase> visited = new HashSet<AttackBehaviorBase>();
            tk2dBaseSprite result = null;
            while (pending.Count != 0)
            {
                AttackBehaviorBase behavior = pending.Pop();
                if (behavior == null || !visited.Add(behavior)) continue;
                if (visited.Count > 256) return null;
                MeduziUnderwaterBehavior underwater = behavior as MeduziUnderwaterBehavior;
                if (underwater != null && underwater.crawlAnimator != null && underwater.crawlAnimator.sprite != null)
                {
                    tk2dBaseSprite source = underwater.crawlAnimator.sprite;
                    if (result != null && result != source) return null; // Ambiguous authoring: do not guess.
                    result = source;
                }
                IAttackBehaviorGroup group = behavior as IAttackBehaviorGroup;
                if (group != null)
                {
                    if (group.Count < 0 || group.Count > 256) return null;
                    for (int i = 0; i < group.Count; i++) pending.Push(group.GetAttackBehavior(i));
                }
            }
            return result;
        }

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
