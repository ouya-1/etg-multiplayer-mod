using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallMasteryOrbitalAndHitHooks(Harmony harmony, Type hooks)
        {
            MethodInfo orbitalFollowerMicroBlank = AccessTools.Method(typeof(PlayerOrbitalFollower), "DoMicroBlank",
                Type.EmptyTypes);
            if (orbitalFollowerMicroBlank != null)
            {
                harmony.Patch(orbitalFollowerMicroBlank, postfix: new HarmonyMethod(hooks, "OrbitalFollowerMicroBlankPostfix"));
            }
            MethodInfo directionalDoActive = AccessTools.Method(typeof(DirectionalAttackActiveItem), "DoActiveEffect",
                new Type[] { typeof(PlayerController) });
            if (directionalDoActive != null)
            {
                harmony.Patch(directionalDoActive, prefix: new HarmonyMethod(hooks, "ClientDirectionalBarragePrefix"));
            }
            MethodInfo dodgeRollSynergy = AccessTools.Method(typeof(DodgeRollSynergyProcessor), "HandleRollFrame",
                new Type[] { typeof(PlayerController) });
            if (dodgeRollSynergy != null)
            {
                harmony.Patch(dodgeRollSynergy, postfix: new HarmonyMethod(hooks, "ClientDodgeRollSynergyGoopPostfix"));
            }
            MethodInfo gooperSynergy = AccessTools.Method(typeof(GooperSynergyProcessor), "HandleRollFrame",
                new Type[] { typeof(PlayerController) });
            if (gooperSynergy != null)
            {
                harmony.Patch(gooperSynergy, postfix: new HarmonyMethod(hooks, "ClientGooperSynergyGoopPostfix"));
            }
            MethodInfo orbitalTriggerExplosion = AccessTools.Method(typeof(PlayerOrbital), "HandleTriggerCollisionExplosion",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (orbitalTriggerExplosion != null)
            {
                harmony.Patch(orbitalTriggerExplosion, prefix: new HarmonyMethod(hooks, "ClientPlayerOrbitalTriggerExplosionPrefix"));
            }
            MethodInfo orbitalRigidbodyCollision = AccessTools.Method(typeof(PlayerOrbital), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (orbitalRigidbodyCollision != null)
            {
                harmony.Patch(orbitalRigidbodyCollision, prefix: new HarmonyMethod(hooks, "ClientNonBlueOrbitalBulletDamagePrefix"));
            }
            MethodInfo tempOrbitalCollision = AccessTools.Method(typeof(MultiTemporaryOrbitalLayer), "HandleCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (tempOrbitalCollision != null)
            {
                harmony.Patch(tempOrbitalCollision, prefix: new HarmonyMethod(hooks, "ClientMultiTemporaryOrbitalCollisionPrefix"));
            }
            MethodInfo radialIgnite = AccessTools.Method(typeof(Exploder), "DoRadialIgnite",
                new Type[] { typeof(GameActorFireEffect), typeof(Vector3), typeof(float), typeof(VFXPool) });
            if (radialIgnite != null)
            {
                harmony.Patch(radialIgnite, postfix: new HarmonyMethod(hooks, "ClientDoRadialIgnitePostfix"));
            }
            MethodInfo complexMicroBlank = AccessTools.Method(typeof(ComplexProjectileModifier), "DoMicroBlank",
                new Type[] { typeof(Vector2) });
            if (complexMicroBlank != null)
            {
                harmony.Patch(complexMicroBlank, postfix: new HarmonyMethod(hooks, "ComplexProjMicroBlankPostfix"));
            }
            MethodInfo junkanMicroBlank = AccessTools.Method(typeof(SackKnightShieldBehavior), "DoMicroBlank",
                Type.EmptyTypes);
            if (junkanMicroBlank != null)
            {
                harmony.Patch(junkanMicroBlank, postfix: new HarmonyMethod(hooks, "SackKnightMicroBlankPostfix"));
            }
            MethodInfo shieldCompanionBlank = AccessTools.Method(typeof(ShieldPlayerBehavior), "DoMicroBlank",
                Type.EmptyTypes);
            if (shieldCompanionBlank != null)
            {
                harmony.Patch(shieldCompanionBlank, postfix: new HarmonyMethod(hooks, "ShieldPlayerMicroBlankPostfix"));
            }
            MethodInfo ghostBlank = AccessTools.Method(typeof(PlayerController), "DoGhostBlank",
                Type.EmptyTypes);
            if (ghostBlank != null)
            {
                harmony.Patch(ghostBlank, postfix: new HarmonyMethod(hooks, "PlayerGhostBlankPostfix"));
            }
            MethodInfo hungryEatBullet = AccessTools.Method(typeof(HungryProjectileModifier), "EatBullet",
                new Type[] { typeof(Projectile) });
            if (hungryEatBullet != null)
            {
                harmony.Patch(hungryEatBullet, prefix: new HarmonyMethod(hooks, "ClientHungryEatBulletPrefix"));
            }
            MethodInfo auraOnReloadDo = AccessTools.Method(typeof(AuraOnReloadModifier), "DoAura",
                Type.EmptyTypes);
            if (auraOnReloadDo != null)
            {
                harmony.Patch(auraOnReloadDo, prefix: new HarmonyMethod(hooks, "ClientAuraOnReloadPrefix"));
            }
            MethodInfo sackKnightDoAttack = AccessTools.Method(typeof(SackKnightAttackBehavior), "DoAttack",
                Type.EmptyTypes);
            if (sackKnightDoAttack != null)
            {
                harmony.Patch(sackKnightDoAttack, postfix: new HarmonyMethod(hooks, "ClientSackKnightDoAttackPostfix"));
            }
            MethodInfo hammerStart = AccessTools.Method(typeof(HammerOfDawnController), "Start",
                Type.EmptyTypes);
            if (hammerStart != null)
            {
                harmony.Patch(hammerStart, postfix: new HarmonyMethod(hooks, "ClientHammerOfDawnStartPostfix"));
            }
            MethodInfo hammerUpdate = AccessTools.Method(typeof(HammerOfDawnController), "Update",
                Type.EmptyTypes);
            if (hammerUpdate != null)
            {
                harmony.Patch(hammerUpdate, postfix: new HarmonyMethod(hooks, "ClientHammerOfDawnUpdatePostfix"));
            }
            MethodInfo complexTrailedSpawns = AccessTools.Method(typeof(ComplexProjectileModifier), "DoTrailedSpawns",
                new Type[] { typeof(Projectile), typeof(Vector2).MakeByRefType(), typeof(float).MakeByRefType() });
            if (complexTrailedSpawns != null)
            {
                harmony.Patch(complexTrailedSpawns,
                    prefix: new HarmonyMethod(hooks, "ClientComplexTrailedSpawnsPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientComplexTrailedSpawnsPostfix"));
            }
            MethodInfo bloodthirstMove = AccessTools.Method(typeof(Bloodthirst), "HandlePostRigidbodyMovement",
                new Type[] { typeof(SpeculativeRigidbody), typeof(Vector2), typeof(IntVector2) });
            if (bloodthirstMove != null)
            {
                harmony.Patch(bloodthirstMove, postfix: new HarmonyMethod(hooks, "ClientBloodthirstPostMovementPostfix"));
            }
            MethodInfo trailZoneSpawn = AccessTools.Method(typeof(ProjectileTrailDamageZone), "OnSpawned",
                Type.EmptyTypes);
            if (trailZoneSpawn != null)
            {
                harmony.Patch(trailZoneSpawn, postfix: new HarmonyMethod(hooks, "ClientTrailZoneOnSpawnedPostfix"));
            }
            MethodInfo boomerangCollide = AccessTools.Method(typeof(BoomerangProjectile), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (boomerangCollide != null)
            {
                harmony.Patch(boomerangCollide, postfix: new HarmonyMethod(hooks, "ClientBoomerangStunPostfix"));
            }
            MethodInfo heatRingTrigger = AccessTools.Method(typeof(HeatRingModule), "Trigger",
                new Type[] { typeof(float), typeof(float), typeof(GameActorFireEffect), typeof(tk2dBaseSprite) });
            if (heatRingTrigger != null)
            {
                harmony.Patch(heatRingTrigger, postfix: new HarmonyMethod(hooks, "ClientHeatRingTriggerPostfix"));
            }
            MethodInfo tempIgniterStart = AccessTools.Method(typeof(TemporaryRadialIgniter), "Start",
                Type.EmptyTypes);
            if (tempIgniterStart != null)
            {
                harmony.Patch(tempIgniterStart, postfix: new HarmonyMethod(hooks, "ClientTempRadialIgniterStartPostfix"));
            }
            MethodInfo spawnOnReloadDo = AccessTools.Method(typeof(SpawnObjectOnReloadPressed), "DoSpawn",
                new Type[] { typeof(PlayerController), typeof(float) });
            if (spawnOnReloadDo != null)
            {
                harmony.Patch(spawnOnReloadDo, prefix: new HarmonyMethod(hooks, "ClientSpawnOnReloadPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientSpawnOnReloadDoSpawnPostfix"));
            }
            MethodInfo beamHandleGoop = AccessTools.Method(typeof(BasicBeamController), "HandleIgnitionAndFreezing",
                Type.EmptyTypes);
            if (beamHandleGoop != null)
            {
                harmony.Patch(beamHandleGoop, postfix: new HarmonyMethod(hooks, "ClientBasicBeamGoopPostfix"));
            }
            MethodInfo gunReload = AccessTools.Method(typeof(Gun), "Reload", Type.EmptyTypes);
            if (gunReload != null)
            {
                harmony.Patch(gunReload,
                    prefix: new HarmonyMethod(hooks, "ClientGunGoopReloadClearPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientGunGoopReloadClearPostfix"));
            }
            MethodInfo cheeseDoEffect = AccessTools.Method(typeof(CheeseWheelItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (cheeseDoEffect != null)
            {
                harmony.Patch(cheeseDoEffect,
                    prefix: new HarmonyMethod(hooks, "ClientCheeseWheelDoEffectPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientCheeseWheelDoEffectPostfix"));
            }
            MethodInfo cheesePreCollide = AccessTools.Method(typeof(CheeseWheelItem), "HandlePrerigidbodyCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider), typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (cheesePreCollide != null)
            {
                harmony.Patch(cheesePreCollide, prefix: new HarmonyMethod(hooks, "ClientCheeseWheelPreCollisionPrefix"));
            }
            MethodInfo cheeseCollide = AccessTools.Method(typeof(CheeseWheelItem), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (cheeseCollide != null)
            {
                harmony.Patch(cheeseCollide, prefix: new HarmonyMethod(hooks, "ClientCheeseWheelCollisionPrefix"));
            }
            MethodInfo cheesePreDrop = AccessTools.Method(typeof(CheeseWheelItem), "OnPreDrop",
                new Type[] { typeof(PlayerController) });
            if (cheesePreDrop != null)
            {
                harmony.Patch(cheesePreDrop, prefix: new HarmonyMethod(hooks, "ClientCheeseWheelOnPreDropPrefix"));
            }
            MethodInfo playerItemOnDestroy = AccessTools.Method(typeof(PlayerItem), "OnDestroy", Type.EmptyTypes);
            if (playerItemOnDestroy != null)
            {
                harmony.Patch(playerItemOnDestroy, prefix: new HarmonyMethod(hooks, "ClientCheeseWheelOnDestroyPrefix"));
            }
            MethodInfo kthuliberSoul = AccessTools.Method(
                typeof(KthuliberProjectileController),
                "HandlePreRigidbodySoulCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider), typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (kthuliberSoul != null)
            {
                harmony.Patch(kthuliberSoul, prefix: new HarmonyMethod(hooks, "ClientKthuliberSoulCollisionPrefix"));
            }
            MethodInfo microCuccoUpdate = AccessTools.Method(typeof(MicroCuccoController), "Update", Type.EmptyTypes);
            if (microCuccoUpdate != null)
            {
                harmony.Patch(microCuccoUpdate, prefix: new HarmonyMethod(hooks, "ClientMicroCuccoUpdatePrefix"));
            }
            MethodInfo bonusSpecificHit = AccessTools.Method(
                typeof(BonusDamageToSpecificEnemies),
                "HandleHitEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (bonusSpecificHit != null)
            {
                harmony.Patch(bonusSpecificHit, postfix: new HarmonyMethod(hooks, "ClientBonusSpecificDamagePostfix"));
            }
            MethodInfo appliesGoopHit = AccessTools.Method(
                typeof(AppliesGoopDoerModifier),
                "HandleHitEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (appliesGoopHit != null)
            {
                harmony.Patch(appliesGoopHit, prefix: new HarmonyMethod(hooks, "ClientItemAuthorityPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientAppliesGoopDoerPostfix"));
            }
            MethodInfo blackRevolverRedirect = AccessTools.Method(
                typeof(BlackRevolverModifier),
                "RedirectBullet",
                new Type[] { typeof(Projectile), typeof(GameActor), typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float) });
            if (blackRevolverRedirect != null)
            {
                harmony.Patch(blackRevolverRedirect, prefix: new HarmonyMethod(hooks, "ClientBlackRevolverRedirectPrefix"));
            }
            MethodInfo kiPulseRoll = AccessTools.Method(typeof(KiPulseItem), "HandleRollFrame",
                new Type[] { typeof(PlayerController) });
            if (kiPulseRoll != null)
            {
                harmony.Patch(kiPulseRoll, postfix: new HarmonyMethod(hooks, "ClientKiPulseRollFramePostfix"));
            }
        }
    }
}
