using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallMasteryStatusAndCollisionHooks(Harmony harmony, Type hooks, MethodInfo applyTrap)
        {
            MethodInfo gameActorApplyEffect = AccessTools.Method(
                typeof(GameActor),
                "ApplyEffect",
                new Type[] { typeof(GameActorEffect), typeof(float), typeof(Projectile) });
            if (gameActorApplyEffect != null)
            {
                harmony.Patch(gameActorApplyEffect, prefix: new HarmonyMethod(hooks, "ClientEnemyStatusEffectPrefix"));
            }
            MethodInfo bulletStatusBeamTick = AccessTools.Method(
                typeof(BulletStatusEffectItem),
                "PostProcessBeamTick",
                new Type[] { typeof(BeamController), typeof(SpeculativeRigidbody), typeof(float) });
            if (bulletStatusBeamTick != null)
            {
                harmony.Patch(bulletStatusBeamTick,
                    prefix: new HarmonyMethod(hooks, "ClientBulletStatusBeamTickPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBeamTransmogScopeFinalizer"));
            }
            MethodInfo chaosBeamTick = AccessTools.Method(
                typeof(ChaosBulletsItem),
                "PostProcessBeamTick",
                new Type[] { typeof(BeamController), typeof(SpeculativeRigidbody), typeof(float) });
            if (chaosBeamTick != null)
            {
                harmony.Patch(chaosBeamTick,
                    prefix: new HarmonyMethod(hooks, "ClientChaosBeamTickPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBeamTransmogScopeFinalizer"));
            }
            MethodInfo aiTransmogrify = AccessTools.Method(
                typeof(AIActor),
                "Transmogrify",
                new Type[] { typeof(AIActor), typeof(GameObject) });
            if (aiTransmogrify != null)
            {
                HarmonyMethod transmogPrefix = new HarmonyMethod(hooks, "ClientBeamTransmogrifyPrefix");
                transmogPrefix.priority = Priority.First;
                harmony.Patch(aiTransmogrify, prefix: transmogPrefix);
            }
            MethodInfo dejamEnemy = AccessTools.Method(
                typeof(ModifyProjectileSynergyProcessor),
                "DejamEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (dejamEnemy != null)
            {
                harmony.Patch(dejamEnemy, prefix: new HarmonyMethod(hooks, "ClientDejamEnemyPrefix"));
            }
            MethodInfo onKillSynergyHit = AccessTools.Method(
                typeof(OnKilledEnemySynergyProcessor),
                "HandleHitEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (onKillSynergyHit != null)
            {
                harmony.Patch(onKillSynergyHit, postfix: new HarmonyMethod(hooks, "ClientOnKilledSynergyHitPostfix"));
            }
            MethodInfo projDieInAir = AccessTools.Method(
                typeof(Projectile),
                "DieInAir",
                new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            if (projDieInAir != null)
            {
                harmony.Patch(projDieInAir,
                    prefix: new HarmonyMethod(hooks, "ClientScopedBulletDieInAirPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientScopedBulletDieInAirPostfix"));
            }
            MethodInfo gunUpdate = AccessTools.Method(typeof(Gun), "Update", Type.EmptyTypes);
            if (gunUpdate != null)
            {
                harmony.Patch(gunUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientReloadBlankUpdatePrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
            }
            MethodInfo blinkBulletClear = AccessTools.Method(
                typeof(PlayerController),
                "DestroyEnemyBulletsInCircleForDuration",
                new Type[] { typeof(Vector2), typeof(float), typeof(float) });
            if (blinkBulletClear != null)
            {
                harmony.Patch(blinkBulletClear,
                    postfix: new HarmonyMethod(hooks, "ClientBlinkBulletClearStartPostfix"));
                MethodInfo blinkMoveNext = AccessTools.EnumeratorMoveNext(blinkBulletClear);
                if (blinkMoveNext != null)
                {
                    harmony.Patch(blinkMoveNext,
                        prefix: new HarmonyMethod(hooks, "ClientBlinkBulletClearPrefix"),
                        postfix: new HarmonyMethod(hooks, "ClientBlinkBulletClearPostfix"),
                        finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
                }
            }
            MethodInfo explosionBulletDeletion = AccessTools.Method(
                typeof(Exploder),
                "HandleBulletDeletionFrames",
                new Type[] { typeof(Vector3), typeof(float), typeof(float) });
            if (explosionBulletDeletion != null)
            {
                MethodInfo explosionBulletMoveNext = AccessTools.EnumeratorMoveNext(explosionBulletDeletion);
                if (explosionBulletMoveNext != null)
                {
                    harmony.Patch(explosionBulletMoveNext,
                        prefix: new HarmonyMethod(hooks, "ClientExplosionBulletDeletionPrefix"),
                        finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
                }
            }
            MethodInfo projBeamCollision = AccessTools.Method(
                typeof(Projectile),
                "BeamCollision",
                new Type[] { typeof(Projectile) });
            if (projBeamCollision != null)
            {
                harmony.Patch(projBeamCollision,
                    prefix: new HarmonyMethod(hooks, "ClientBeamBulletClearPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
            }
            MethodInfo instantAllMove = AccessTools.DeclaredMethod(
                typeof(InstantlyDamageAllProjectile),
                "Move",
                Type.EmptyTypes);
            if (instantAllMove != null)
            {
                harmony.Patch(instantAllMove,
                    prefix: new HarmonyMethod(hooks, "ClientInstantAllBulletClearPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
            }
            MethodInfo activeShieldPrevent = AccessTools.Method(
                typeof(ActiveShieldItem),
                "PreventBulletCollisions");
            if (activeShieldPrevent != null)
            {
                harmony.Patch(activeShieldPrevent,
                    prefix: new HarmonyMethod(hooks, "ClientActiveShieldBulletClearPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientActiveShieldBulletClearFinalizer"));
            }
            MethodInfo createRemoteProjCore = AccessTools.Method(
                hooks,
                "CreateRemoteProjectileCore",
                new Type[] { typeof(NetworkProjectile), typeof(bool) });
            if (createRemoteProjCore != null)
            {
                harmony.Patch(createRemoteProjCore,
                    postfix: new HarmonyMethod(hooks, "ClientCreateRemoteProjectileShootablePostfix"));
            }
            MethodInfo projRigidbodyCollision = AccessTools.Method(
                typeof(Projectile),
                "OnRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (projRigidbodyCollision != null)
            {
                harmony.Patch(projRigidbodyCollision,
                    prefix: new HarmonyMethod(typeof(OrbitalCollisionHooks), "ClientOrbitalShieldOrShootableContactPrefix"),
                    postfix: new HarmonyMethod(typeof(OrbitalCollisionHooks), "ClientOrbitalShieldOrShootableContactPostfix"));
            }
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClientShootableProjectileHitTrapPrefix"));
            }
        }
    }
}
