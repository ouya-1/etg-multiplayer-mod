using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class MimicIntro
    {
        internal static bool HasMimicIntro(AIActor actor)
        {
            return actor != null && (actor.EnemyGuid == "d8d651e3484f471ba8a2daa4bf535ce6"
                || actor.EnemyGuid == "abfb454340294a0992f4173d6e5898a8"
                || actor.EnemyGuid == "2ebf8ef6728648089babb507dec4edb7");
        }

        internal static VFXPool MimicIntroPool(AIActor actor)
        {
            if (!HasMimicIntro(actor) || actor.aiAnimator == null || actor.aiAnimator.OtherVFX == null)
                return null;
            VFXPool pool = null;
            bool found = false;
            foreach (AIAnimator.NamedVFXPool entry in actor.aiAnimator.OtherVFX)
            {
                if (entry == null || entry.name != "intro_shoot") continue;
                if (found) return null;
                found = true;
                pool = entry.vfxPool;
            }
            var prefab = SingleChargePrefab(pool);
            if (prefab == null || prefab.name != "VFX_Mimic_Intro_Muzzleflash") return null;
            var sprites = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
            return sprites.Length == 1 && sprites[0] is tk2dSprite ? pool : null;
        }

        internal static GameObject SingleChargePrefab(VFXPool pool)
        {
            return pool != null && pool.effects != null && pool.effects.Length == 1
                && pool.effects[0] != null && pool.effects[0].effects != null
                && pool.effects[0].effects.Length == 1 && pool.effects[0].effects[0] != null
                ? pool.effects[0].effects[0].effect : null;
        }
        internal static void RegisterCandidate(HashSet<int> candidates, int id, AIActor actor, string cannonGuid)
        {
            if (actor.EnemyGuid == cannonGuid || HasMimicIntro(actor)) candidates.Add(id);
        }

        internal interface ICandidateOwner
        {
            AIActor FindActor(int id);
            void TrackCannon(int id, AIActor actor);
            void TrackMimic(int id, AIActor actor);
            void ObservationFailed(Exception error);
        }

        // The caller owns both collections. Defer removals until enumeration finishes.
        internal static void TrackCandidates<T>(HashSet<int> candidates, List<int> removed,
            string cannonGuid, T owner) where T : struct, ICandidateOwner
        {
            removed.Clear();
            foreach (int id in candidates)
            {
                AIActor actor = owner.FindActor(id);
                if (actor == null)
                {
                    removed.Add(id);
                    continue;
                }
                try
                {
                    if (actor.EnemyGuid == cannonGuid) owner.TrackCannon(id, actor);
                    else owner.TrackMimic(id, actor);
                }
                catch (Exception e) { owner.ObservationFailed(e); }
            }
            foreach (int id in removed) candidates.Remove(id);
        }
    }
}
