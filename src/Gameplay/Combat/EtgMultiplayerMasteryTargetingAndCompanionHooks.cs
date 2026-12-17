using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallMasteryTargetingAndCompanionHooks(Harmony harmony, Type hooks)
        {
            MethodInfo roomGetActiveEnemies = AccessTools.Method(
                typeof(RoomHandler),
                "GetActiveEnemies",
                new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            if (roomGetActiveEnemies != null)
            {
                harmony.Patch(roomGetActiveEnemies,
                    prefix: new HarmonyMethod(hooks, "ClientScopedGetActiveEnemiesPrefix"));
            }
            MethodInfo roomGetActiveEnemiesOut = AccessTools.Method(
                typeof(RoomHandler),
                "GetActiveEnemies",
                new Type[] { typeof(RoomHandler.ActiveEnemyType), typeof(List<AIActor>).MakeByRefType() });
            if (roomGetActiveEnemiesOut != null)
            {
                harmony.Patch(roomGetActiveEnemiesOut,
                    prefix: new HarmonyMethod(hooks, "ClientScopedGetActiveEnemiesOutPrefix"));
            }
            Type[] findTargetIterTypes = new Type[]
            {
                typeof(BeeProjectile),
                typeof(SharkProjectile),
                typeof(TigerProjectile)
            };
            for (int i = 0; i < findTargetIterTypes.Length; i++)
            {
                MethodInfo findTarget = AccessTools.Method(findTargetIterTypes[i], "FindTarget", Type.EmptyTypes);
                if (findTarget != null)
                {
                    MethodInfo moveNext = AccessTools.EnumeratorMoveNext(findTarget);
                    if (moveNext != null)
                    {
                        harmony.Patch(moveNext,
                            prefix: new HarmonyMethod(hooks, "ClientProjectileIteratorTargetsPrefix"),
                            finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
                    }
                }
            }
            MethodInfo robotechMove = AccessTools.DeclaredMethod(typeof(RobotechProjectile), "Move", Type.EmptyTypes);
            if (robotechMove != null)
            {
                harmony.Patch(robotechMove,
                    prefix: new HarmonyMethod(hooks, "ClientProjectileTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo homingProjMove = AccessTools.DeclaredMethod(typeof(HomingProjectile), "Move", Type.EmptyTypes);
            if (homingProjMove != null)
            {
                harmony.Patch(homingProjMove,
                    prefix: new HarmonyMethod(hooks, "ClientProjectileTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo boomerangGather = AccessTools.Method(
                typeof(BoomerangProjectile), "GatherTargetEnemies", Type.EmptyTypes);
            if (boomerangGather != null)
            {
                harmony.Patch(boomerangGather,
                    prefix: new HarmonyMethod(hooks, "BeginPlayerTargetCall"),
                    transpiler: new HarmonyMethod(hooks, "PlayerProjectileTargetsTranspiler"),
                    finalizer: new HarmonyMethod(hooks, "EndPlayerTargetCall"));
            }
            MethodInfo bounceAdjustVector = AccessTools.Method(
                typeof(BounceProjModifier),
                "AdjustBounceVector",
                new Type[] { typeof(Projectile), typeof(Vector2), typeof(SpeculativeRigidbody) });
            if (bounceAdjustVector != null)
            {
                harmony.Patch(bounceAdjustVector,
                    prefix: new HarmonyMethod(hooks, "ClientBounceTrackTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo basicBeamHandleFrame = AccessTools.Method(
                typeof(BasicBeamController),
                "HandleBeamFrame",
                new Type[]
                {
                    typeof(Vector2), typeof(Vector2), typeof(bool), typeof(bool), typeof(bool),
                    typeof(PixelCollider).MakeByRefType(), typeof(SpeculativeRigidbody[])
                });
            if (basicBeamHandleFrame != null)
            {
                harmony.Patch(basicBeamHandleFrame,
                    prefix: new HarmonyMethod(hooks, "ClientBasicBeamHomingTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo raidenBeamFrame = AccessTools.Method(
                typeof(RaidenBeamController),
                "HandleBeamFrame",
                new Type[] { typeof(Vector2), typeof(Vector2), typeof(bool) });
            if (raidenBeamFrame != null)
            {
                harmony.Patch(raidenBeamFrame,
                    prefix: new HarmonyMethod(hooks, "ClientAutoLockBeamTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo reverseBeamFrame = AccessTools.Method(
                typeof(ReverseBeamController),
                "HandleBeamFrame",
                new Type[] { typeof(Vector2), typeof(Vector2), typeof(bool) });
            if (reverseBeamFrame != null)
            {
                harmony.Patch(reverseBeamFrame,
                    prefix: new HarmonyMethod(hooks, "ClientAutoLockBeamTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo sharkHandleHit = AccessTools.Method(
                typeof(SharkProjectile),
                "HandleHitEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (sharkHandleHit != null)
            {
                harmony.Patch(sharkHandleHit,
                    prefix: new HarmonyMethod(hooks, "ClientSharkExplosiveCapturePrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientSharkExplosiveCaptureFinalizer"));
            }
            MethodInfo tigerMaybeEat = AccessTools.Method(
                typeof(TigerProjectile),
                "MaybeEatEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody) });
            if (tigerMaybeEat != null)
            {
                harmony.Patch(tigerMaybeEat,
                    prefix: new HarmonyMethod(hooks, "ClientTigerMaybeEatPrefix"));
            }
            MethodInfo angryBulletsHit = AccessTools.Method(
                typeof(ModifyProjectileOnEnemyImpact),
                "HandleProjectileHitEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (angryBulletsHit != null)
            {
                harmony.Patch(angryBulletsHit,
                    prefix: new HarmonyMethod(hooks, "ClientAngryBulletsImpactPrefix"));
            }
            MethodInfo roomGetNearestEnemy = AccessTools.Method(
                typeof(RoomHandler),
                "GetNearestEnemy",
                new Type[] { typeof(Vector2), typeof(float).MakeByRefType(), typeof(bool), typeof(bool) });
            if (roomGetNearestEnemy != null)
            {
                harmony.Patch(roomGetNearestEnemy,
                    prefix: new HarmonyMethod(hooks, "ClientScopedGetNearestEnemyPrefix"));
            }
            MethodInfo roomHasActiveEnemies = AccessTools.Method(
                typeof(RoomHandler),
                "HasActiveEnemies",
                new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            if (roomHasActiveEnemies != null)
            {
                HarmonyMethod hasActivePrefix = new HarmonyMethod(hooks, "ClientScopedHasActiveEnemiesPrefix");
                hasActivePrefix.priority = Priority.First;
                harmony.Patch(roomHasActiveEnemies, prefix: hasActivePrefix);
            }
            MethodInfo orbitalAcquire = AccessTools.Method(typeof(PlayerOrbital), "AcquireTarget", Type.EmptyTypes);
            if (orbitalAcquire != null)
            {
                harmony.Patch(orbitalAcquire,
                    prefix: new HarmonyMethod(hooks, "ClientPlayerOrbitalAcquireTargetPrefix"));
            }
            MethodInfo orbitalFollowerAcquire = AccessTools.Method(
                typeof(PlayerOrbitalFollower), "AcquireTarget", Type.EmptyTypes);
            if (orbitalFollowerAcquire != null)
            {
                harmony.Patch(orbitalFollowerAcquire,
                    prefix: new HarmonyMethod(hooks, "ClientPlayerOrbitalFollowerAcquireTargetPrefix"));
            }
            MethodInfo hoveringUpdatePos = AccessTools.Method(
                typeof(HoveringGunController), "UpdatePosition", Type.EmptyTypes);
            if (hoveringUpdatePos != null)
            {
                harmony.Patch(hoveringUpdatePos,
                    prefix: new HarmonyMethod(hooks, "ClientHoveringGunTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo shootOnGunfire = AccessTools.Method(
                typeof(ShootProjectileOnGunfireDoer),
                "HandleProjectileFired",
                new Type[] { typeof(Projectile) });
            if (shootOnGunfire != null)
            {
                harmony.Patch(shootOnGunfire,
                    prefix: new HarmonyMethod(hooks, "ClientShootOnGunfireTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo shootVolleyObjectUpdate = AccessTools.Method(
                typeof(ShootVolleyFromObjectSynergyProcessor), "Update", Type.EmptyTypes);
            if (shootVolleyObjectUpdate != null)
            {
                harmony.Patch(shootVolleyObjectUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientShootVolleyFromObjectTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo radialBurstNearest = AccessTools.Method(
                typeof(RadialBurstInterface), "GetNearestEnemy", new Type[] { typeof(Vector2) });
            if (radialBurstNearest != null)
            {
                harmony.Patch(radialBurstNearest,
                    prefix: new HarmonyMethod(hooks, "ClientRadialBurstNearestTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
            }
            MethodInfo ambientSynergyUpdate = AccessTools.Method(
                typeof(AmbientProjectileSynergyProcessor), "Update", Type.EmptyTypes);
            if (ambientSynergyUpdate != null)
            {
                harmony.Patch(ambientSynergyUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientAmbientSynergyTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientAmbientSynergyTargetsFinalizer"));
            }
            MethodInfo companionPostProcess = AccessTools.Method(
                typeof(CompanionController),
                "HandleCompanionPostProcessProjectile",
                new Type[] { typeof(Projectile) });
            if (companionPostProcess != null)
            {
                harmony.Patch(companionPostProcess,
                    postfix: new HarmonyMethod(hooks, "CompanionProjectileOwnerNamePostfix"));
            }
            if (basicBeamHandleFrame != null)
            {
                harmony.Patch(basicBeamHandleFrame,
                    prefix: new HarmonyMethod(hooks, "CompanionBeamOwnerNamePrefix"));
            }
            Type[] companionBehaviorTargetTypes = new Type[]
            {
                typeof(CompanionRadialBurstBehavior),
                typeof(CompanionShootsRadialBurstBehavior),
                typeof(TargetEnemiesBehavior)
            };
            for (int i = 0; i < companionBehaviorTargetTypes.Length; i++)
            {
                MethodInfo behaviorUpdate = AccessTools.Method(
                    companionBehaviorTargetTypes[i], "Update", Type.EmptyTypes);
                if (behaviorUpdate != null)
                {
                    harmony.Patch(behaviorUpdate,
                        prefix: new HarmonyMethod(hooks, "ClientCompanionBehaviorRoomTargetsPrefix"),
                        finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
                }
            }
        }
    }
}
