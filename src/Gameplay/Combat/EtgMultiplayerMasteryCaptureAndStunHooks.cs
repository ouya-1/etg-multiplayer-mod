using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallMasteryCaptureAndStunHooks(Harmony harmony, Type hooks, MethodInfo applyTrap)
        {
            if (MonsterBallHandleTossedMethod != null)
            {
                harmony.Patch(MonsterBallHandleTossedMethod,
                    prefix: new HarmonyMethod(hooks, "ClientMonsterBallCapturePrefix"));
            }
            if (MonsterBallHandleActiveTossedMethod != null)
            {
                harmony.Patch(MonsterBallHandleActiveTossedMethod,
                    prefix: new HarmonyMethod(hooks, "ClientMonsterBallReleasePrefix"));
            }
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyMonsterBallCaptureTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyMonsterBallReleaseTrapPrefix"));
            }
            MethodInfo roomGetActiveEnemiesCount = AccessTools.Method(
                typeof(RoomHandler),
                "GetActiveEnemiesCount",
                new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            if (roomGetActiveEnemiesCount != null)
            {
                HarmonyMethod countPrefix = new HarmonyMethod(hooks, "ClientScopedGetActiveEnemiesCountPrefix");
                countPrefix.priority = Priority.First;
                harmony.Patch(roomGetActiveEnemiesCount, prefix: countPrefix);
            }
            MethodInfo activeSummonCanBeUsed = AccessTools.Method(
                typeof(ActiveSummonItem), "CanBeUsed", new Type[] { typeof(PlayerController) });
            if (activeSummonCanBeUsed != null)
            {
                harmony.Patch(activeSummonCanBeUsed,
                    prefix: new HarmonyMethod(hooks, "ClientActiveSummonCanBeUsedPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientHasActiveEnemiesScopeFinalizer"));
            }
            MethodInfo activeSummonLifespan = AccessTools.Method(
                typeof(ActiveSummonItem),
                "HandleLifespan",
                new Type[] { typeof(GameObject), typeof(PlayerController) });
            if (activeSummonLifespan != null)
            {
                MethodInfo lifespanMoveNext = AccessTools.EnumeratorMoveNext(activeSummonLifespan);
                if (lifespanMoveNext != null)
                {
                    harmony.Patch(lifespanMoveNext,
                        prefix: new HarmonyMethod(hooks, "ClientActiveSummonLifespanPrefix"),
                        finalizer: new HarmonyMethod(hooks, "ClientHasActiveEnemiesScopeFinalizer"));
                }
            }
            MethodInfo spawnObjectCanBeUsed = AccessTools.Method(
                typeof(SpawnObjectPlayerItem), "CanBeUsed", new Type[] { typeof(PlayerController) });
            if (spawnObjectCanBeUsed != null)
            {
                harmony.Patch(spawnObjectCanBeUsed,
                    prefix: new HarmonyMethod(hooks, "ClientSpawnObjectCanBeUsedPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientHasActiveEnemiesScopeFinalizer"));
            }
            MethodInfo companionFollowUpdate = AccessTools.Method(
                typeof(CompanionFollowPlayerBehavior), "Update", Type.EmptyTypes);
            if (companionFollowUpdate != null)
            {
                harmony.Patch(companionFollowUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientCompanionFollowHasEnemiesPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientHasActiveEnemiesScopeFinalizer"));
            }
            MethodInfo companionHasActiveEnemies = AccessTools.Method(
                typeof(CompanionController), "PlayerRoomHasActiveEnemies", Type.EmptyTypes);
            if (companionHasActiveEnemies != null)
            {
                harmony.Patch(companionHasActiveEnemies,
                    prefix: new HarmonyMethod(hooks, "ClientCompanionControllerHasEnemiesPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientHasActiveEnemiesScopeFinalizer"));
            }
            MethodInfo companionUpdate = AccessTools.Method(
                typeof(CompanionController), "Update", Type.EmptyTypes);
            if (companionUpdate != null)
            {
                harmony.Patch(companionUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientCopCompanionUpdateHasEnemiesPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientHasActiveEnemiesScopeFinalizer"));
            }
            MethodInfo talkingGunUpdate = AccessTools.Method(
                typeof(TalkingGunModifier), "Update", Type.EmptyTypes);
            if (talkingGunUpdate != null)
            {
                harmony.Patch(talkingGunUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientTalkingGunHasEnemiesPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientHasActiveEnemiesScopeFinalizer"));
            }
            MethodInfo behaviorStun = AccessTools.Method(
                typeof(BehaviorSpeculator), "Stun", new Type[] { typeof(float), typeof(bool) });
            if (behaviorStun != null)
            {
                HarmonyMethod directStunPrefix = new HarmonyMethod(hooks, "ClientDirectStunForwardPrefix");
                directStunPrefix.priority = Priority.First;
                harmony.Patch(behaviorStun, prefix: directStunPrefix);
            }
            MethodInfo behaviorUpdateStun = AccessTools.Method(
                typeof(BehaviorSpeculator), "UpdateStun", new Type[] { typeof(float) });
            if (behaviorUpdateStun != null)
            {
                HarmonyMethod directUpdateStunPrefix = new HarmonyMethod(hooks, "ClientDirectStunForwardPrefix");
                directUpdateStunPrefix.priority = Priority.First;
                harmony.Patch(behaviorUpdateStun, prefix: directUpdateStunPrefix);
            }
            MethodInfo instantAllProcessEnemy = AccessTools.Method(
                typeof(InstantlyDamageAllProjectile),
                "ProcessEnemy",
                new Type[] { typeof(AIActor), typeof(float) });
            if (instantAllProcessEnemy != null)
            {
                harmony.Patch(instantAllProcessEnemy,
                    prefix: new HarmonyMethod(hooks, "ClientInstantAllStunPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientDirectStunScopeFinalizer"));
            }
            MethodInfo cerebralBoreHandleBoring = AccessTools.Method(
                typeof(CerebralBoreProjectile), "HandleBoring", Type.EmptyTypes);
            if (cerebralBoreHandleBoring != null)
            {
                harmony.Patch(cerebralBoreHandleBoring,
                    prefix: new HarmonyMethod(hooks, "ClientCerebralBoreStunPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientDirectStunScopeFinalizer"));
            }
            MethodInfo stunBehaviorUpdate = AccessTools.Method(
                typeof(StunEnemiesBehavior), "Update", Type.EmptyTypes);
            if (stunBehaviorUpdate != null)
            {
                harmony.Patch(stunBehaviorUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientStunCompanionBehaviorPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientDirectStunScopeFinalizer"));
            }
            MethodInfo stunBehaviorContinuous = AccessTools.Method(
                typeof(StunEnemiesBehavior), "ContinuousUpdate", Type.EmptyTypes);
            if (stunBehaviorContinuous != null)
            {
                harmony.Patch(stunBehaviorContinuous,
                    prefix: new HarmonyMethod(hooks, "ClientStunCompanionBehaviorPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientDirectStunScopeFinalizer"));
            }
        }
    }
}
