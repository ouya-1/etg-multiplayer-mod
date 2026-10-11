using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string CannonbalrogEyeGuid = "5e0af7f7d9de4755a68d2fd3bbc15df4";

        private static VFXPool CannonbalrogEyePool(AIActor actor, byte kind)
        {
            if (actor == null || actor.EnemyGuid != CannonbalrogEyeGuid || actor.aiAnimator == null
                || actor.aiAnimator.OtherVFX == null) return null;
            string name = kind == BeholsterChargeWire.CannonEyeFlash ? "eyeflash"
                : (kind == BeholsterChargeWire.CannonEyeLoop ? "shoot_vfx" : null);
            if (name == null) return null;
            VFXPool result = null;
            bool found = false;
            foreach (AIAnimator.NamedVFXPool entry in actor.aiAnimator.OtherVFX)
            {
                if (entry == null || entry.name != name) continue;
                if (found) return null;
                found = true;
                result = entry.vfxPool;
            }
            return result;
        }

        private ChargeOwner TrackCannonbalrogEyeOwner(int id, AIActor actor)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()
                || actor == null || actor.EnemyGuid != CannonbalrogEyeGuid || actor.CompanionOwner != null
                || actor.IsGone || actor.healthHaver == null || actor.healthHaver.IsDead
                || id < 0 || id > ushort.MaxValue || IsEnemyTombstoned(id)
                || !enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor)
                || state.floor != hostFloorCounter) return null;
            ChargeOwner owner;
            bool known = chargeOwners.TryGetValue(id, out owner);
            VFXPool flash = CannonbalrogEyePool(actor, BeholsterChargeWire.CannonEyeFlash);
            VFXPool loop = CannonbalrogEyePool(actor, BeholsterChargeWire.CannonEyeLoop);
            if (known && object.ReferenceEquals(owner.actor, actor)
                && object.ReferenceEquals(owner.cannonEyeFlashPool, flash)
                && object.ReferenceEquals(owner.cannonEyeLoopPool, loop)) return owner;
            if (!known && flash == null && loop == null) return null;
            if (!chargeOwners.ContainsKey(id) && chargeOwners.Count >= BeholsterChargeWire.MaxOwners) return null;
            uint nextId = known ? owner.nextId : 0;
            float visibleAt = known ? owner.visibleAt : -1000f;
            chargeOwners[id] = owner = new ChargeOwner {
                actor = actor, cannonEyeFlashPool = flash, cannonEyeLoopPool = loop,
                nextId = nextId, visibleAt = visibleAt };
            return owner;
        }

        private void TrackCannonbalrogEyeOwners()
        {
            // Native PlayVfx can precede network enrollment. Retained live roots
            // allow the next sample to catch up without replaying native events.
            foreach (var pair in enemyStates)
            {
                AIActor actor = pair.Value.actor;
                if (actor == null || actor.EnemyGuid != CannonbalrogEyeGuid) continue;
                try { TrackCannonbalrogEyeOwner(pair.Key, actor); }
                catch (Exception e) { ChargeObservationFailed(e); }
            }
        }

        private void InstallCannonbalrogEyeHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "PlayVfx",
                new[] { typeof(string), typeof(Vector2?), typeof(Vector2?), typeof(Vector2?) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CannonbalrogEyePostfix"));
        }

        public static void CannonbalrogEyePostfix(AIAnimator __instance, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || !plugin.CanCreateEnemyDummies() || __instance == null
                || (name != "eyeflash" && name != "shoot_vfx" && name != "intro_shoot")) return;
            try
            {
                AIActor actor = __instance.aiActor;
                int id;
                if (actor == null || !object.ReferenceEquals(actor.aiAnimator, __instance)
                    || !plugin.TryFindEnemyActor(actor, out id)) return;
                if (name == "intro_shoot") { plugin.ObserveMimicIntro(id, actor); return; }
                ChargeOwner owner = plugin.TrackCannonbalrogEyeOwner(id, actor);
                if (owner != null) plugin.SampleBeholsterCharge(id, owner, true);
            }
            catch (Exception e) { plugin.ChargeObservationFailed(e); }
        }
    }
}
