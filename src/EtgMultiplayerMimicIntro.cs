using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool HasMimicIntro(AIActor actor)
        {
            return actor != null && (actor.EnemyGuid == "d8d651e3484f471ba8a2daa4bf535ce6"
                || actor.EnemyGuid == "abfb454340294a0992f4173d6e5898a8"
                || actor.EnemyGuid == "2ebf8ef6728648089babb507dec4edb7");
        }

        private static VFXPool MimicIntroPool(AIActor actor)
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

        private ChargeOwner TrackMimicIntroOwner(int id, AIActor actor)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()
                || !HasMimicIntro(actor) || actor.CompanionOwner != null || actor.IsGone
                || actor.healthHaver == null || actor.healthHaver.IsDead
                || id < 0 || id > ushort.MaxValue || IsEnemyTombstoned(id)
                || !enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor)
                || state.floor != hostFloorCounter) return null;
            VFXPool pool = MimicIntroPool(actor);
            ChargeOwner owner;
            bool known = chargeOwners.TryGetValue(id, out owner);
            if (known && object.ReferenceEquals(owner.actor, actor)
                && object.ReferenceEquals(owner.mimicIntroPool, pool)) return owner;
            if (!known && (pool == null || chargeOwners.Count >= BeholsterChargeWire.MaxOwners)) return null;
            uint nextId = known ? owner.nextId : 0;
            float visibleAt = known ? owner.visibleAt : -1000f;
            chargeOwners[id] = owner = new ChargeOwner {
                actor = actor, mimicIntroPool = pool, nextId = nextId, visibleAt = visibleAt };
            return owner;
        }

        private void ObserveMimicIntro(int id, AIActor actor)
        {
            ChargeOwner owner = TrackMimicIntroOwner(id, actor);
            if (owner == null) return;
            // A completed native PlayVfx starts a new intro effect generation, even
            // when the pool reuses an object that was still active at the last sample.
            owner.sources.Clear();
            SampleBeholsterCharge(id, owner, true);
        }

        private void RegisterChargeCandidate(int id, EnemyState state)
        {
            AIActor actor = state.actor;
            if (actor.EnemyGuid == CannonbalrogEyeGuid || HasMimicIntro(actor)) chargeCandidates.Add(id);
        }

        private void TrackChargeCandidates()
        {
            chargeIds.Clear();
            foreach (int id in chargeCandidates)
            {
                EnemyState state;
                if (!enemyStates.TryGetValue(id, out state) || state.actor == null)
                {
                    chargeIds.Add(id);
                    continue;
                }
                AIActor actor = state.actor;
                try
                {
                    if (actor.EnemyGuid == CannonbalrogEyeGuid) TrackCannonbalrogEyeOwner(id, actor);
                    else TrackMimicIntroOwner(id, actor);
                }
                catch (Exception e) { ChargeObservationFailed(e); }
            }
            foreach (int id in chargeIds) chargeCandidates.Remove(id);
        }
    }
}
