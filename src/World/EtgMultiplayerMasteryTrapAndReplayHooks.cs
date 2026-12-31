using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallMasteryTrapAndReplayHooks(Harmony harmony, Type hooks, MethodInfo statRecorded, MethodInfo applyTrap)
        {
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyFireplaceExtinguishTrapPrefix"));
            }
            MethodInfo handleBello = AccessTools.Method(hooks, "HandleBelloFiring");
            if (handleBello != null)
            {
                harmony.Patch(handleBello, prefix: new HarmonyMethod(hooks, "WakeBelloBeforeFiringPrefix"));
            }
            sharedKillProgressStats.Add(TrackedStats.ENEMIES_KILLED_WITH_PITS);
            sharedKillProgressStats.Add(TrackedStats.ENEMIES_KILLED_WITH_CHANDELIERS);
            if (ChestExplodeInSadnessMethod != null)
            {
                HarmonyMethod chestTimeoutPrefix = new HarmonyMethod(hooks, "ClientChestFuseTimeoutPrefix");
                chestTimeoutPrefix.priority = Priority.First;
                harmony.Patch(ChestExplodeInSadnessMethod, prefix: chestTimeoutPrefix);
            }
            MethodInfo chestFuseCountdown = AccessTools.Method(typeof(Chest), "HandleExplosionCountdown",
                new Type[] { typeof(ChestFuseController) });
            if (chestFuseCountdown != null)
            {
                harmony.Patch(chestFuseCountdown, postfix: new HarmonyMethod(hooks, "ClientObserveChestFusePostfix"));
            }
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyChestFuseExtinguishTrapPrefix"));
            }
            MethodInfo handleKillProgress = AccessTools.Method(hooks, "HandleEnemyKillProgress");
            if (handleKillProgress != null)
            {
                harmony.Patch(handleKillProgress,
                    prefix: new HarmonyMethod(hooks, "MineCartKillProgressPrefix"),
                    postfix: new HarmonyMethod(hooks, "MineCartKillProgressPostfix"));
            }
            if (statRecorded != null)
            {
                harmony.Patch(statRecorded, postfix: new HarmonyMethod(hooks, "HostPassengerMineCartKillPostfix"));
            }
            MethodInfo tableDestroyPit = AccessTools.Method(typeof(FlippableCover), "DestroyCover",
                new Type[] { typeof(bool), typeof(IntVector2?) });
            if (tableDestroyPit != null)
            {
                harmony.Patch(tableDestroyPit, prefix: new HarmonyMethod(hooks, "TablePitFallPrefix"));
            }
            MethodInfo handleClientPush = AccessTools.Method(hooks, "HandleClientTablePush");
            if (handleClientPush != null)
            {
                harmony.Patch(handleClientPush, postfix: new HarmonyMethod(hooks, "CheckHostTablePitFallPostfix"));
            }
            MethodInfo handleTableFlip = AccessTools.Method(hooks, "HandleTableFlip");
            if (handleTableFlip != null)
            {
                harmony.Patch(handleTableFlip, postfix: new HarmonyMethod(hooks, "CheckClientTablePitFallPostfix"));
            }
            sharedBossFlags.Add(GungeonFlags.ITEMSPECIFIC_HAS_BEEN_PEDESTAL_MIMICKED);
            if (GungeonEggHatchMethod != null)
            {
                HarmonyMethod clientEggHatchPrefix = new HarmonyMethod(hooks, "ClientGungeonEggHatchRequestPrefix");
                clientEggHatchPrefix.priority = Priority.First;
                harmony.Patch(GungeonEggHatchMethod, prefix: clientEggHatchPrefix);
            }
            MethodInfo gungeonEggTrigger = AccessTools.Method(typeof(GungeonEggItem), "HandleTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (gungeonEggTrigger != null)
            {
                HarmonyMethod clientEggTriggerPrefix = new HarmonyMethod(hooks, "ClientGungeonEggTriggerRequestPrefix");
                clientEggTriggerPrefix.priority = Priority.First;
                harmony.Patch(gungeonEggTrigger, prefix: clientEggTriggerPrefix);
            }
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyGungeonEggTrapPrefix"));
            }
            MethodInfo chestOnDamaged = AccessTools.Method(typeof(Chest), "OnDamaged", new Type[] { typeof(float) });
            if (chestOnDamaged != null)
            {
                harmony.Patch(chestOnDamaged,
                    prefix: new HarmonyMethod(hooks, "HostChestMimicPrefirePrefix"),
                    postfix: new HarmonyMethod(hooks, "HostChestMimicPrefirePostfix"));
            }
            MethodInfo pedestalOnDamaged = AccessTools.Method(typeof(RewardPedestal), "OnDamaged", new Type[] { typeof(float) });
            if (pedestalOnDamaged != null)
            {
                harmony.Patch(pedestalOnDamaged,
                    prefix: new HarmonyMethod(hooks, "HostPedestalMimicPrefirePrefix"),
                    postfix: new HarmonyMethod(hooks, "HostPedestalMimicPrefirePostfix"));
            }
            MethodInfo pedestalDoMimic = AccessTools.Method(typeof(RewardPedestal), "DoMimicTransformation",
                new Type[] { typeof(PickupObject) });
            if (pedestalDoMimic != null)
            {
                harmony.Patch(pedestalDoMimic,
                    prefix: new HarmonyMethod(hooks, "ClientBlockPedestalMimicPrefix"),
                    postfix: new HarmonyMethod(hooks, "HostPedestalMimicFlagPostfix"));
            }
            MethodInfo chestForceUnlock = AccessTools.Method(typeof(Chest), "ForceUnlock", Type.EmptyTypes);
            if (chestForceUnlock != null)
            {
                harmony.Patch(chestForceUnlock,
                    prefix: new HarmonyMethod(hooks, "ChestForceUnlockSyncPrefix"),
                    postfix: new HarmonyMethod(hooks, "ChestForceUnlockSyncPostfix"));
            }
            MethodInfo chestBreakLock = AccessTools.Method(typeof(Chest), "BreakLock", Type.EmptyTypes);
            if (chestBreakLock != null)
            {
                harmony.Patch(chestBreakLock,
                    prefix: new HarmonyMethod(hooks, "ChestBreakLockSyncPrefix"),
                    postfix: new HarmonyMethod(hooks, "ChestBreakLockSyncPostfix"));
            }
            MethodInfo chestRevealRainbow = AccessTools.Method(typeof(Chest), "RevealSecretRainbow", Type.EmptyTypes);
            if (chestRevealRainbow != null)
            {
                harmony.Patch(chestRevealRainbow,
                    prefix: new HarmonyMethod(hooks, "ChestRevealRainbowSyncPrefix"),
                    postfix: new HarmonyMethod(hooks, "ChestRevealRainbowSyncPostfix"));
            }
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyChestStateTrapPrefix"));
            }
            MethodInfo tryReplayEnv = AccessTools.Method(hooks, "TryReplayEnvironmentState",
                new Type[] { typeof(byte[]), typeof(Component), typeof(bool) });
            if (tryReplayEnv != null)
            {
                harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, "TryReplayChestStateTrapPrefix"));
                harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, "TryReplayShopStealableTrapPrefix"));
                harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, "TryReplayDecoyEntityTrapPrefix"));
                harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, "TryReplayRadialSlowVisualTrapPrefix"));
            }
            MethodInfo doorCollision = AccessTools.Method(typeof(DungeonDoorController), "OnRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (doorCollision != null)
            {
                harmony.Patch(doorCollision,
                    prefix: new HarmonyMethod(hooks, "DoorKeyBulletCollisionPrefix"),
                    postfix: new HarmonyMethod(hooks, "DoorKeyBulletCollisionPostfix"));
            }
            MethodInfo wallMimicUpdate = AccessTools.Method(typeof(WallMimicController), "Update", Type.EmptyTypes);
            if (wallMimicUpdate != null)
            {
                harmony.Patch(wallMimicUpdate, postfix: new HarmonyMethod(hooks, "WallMimicUpdatePostfix"));
            }
            MethodInfo passiveFlagAll = AccessTools.Method(typeof(PassiveItem), "IsFlagSetAtAll",
                new Type[] { typeof(Type) });
            if (passiveFlagAll != null)
            {
                harmony.Patch(passiveFlagAll, postfix: new HarmonyMethod(hooks, "SharedTeamPassiveFlagPostfix"));
            }
            MethodInfo shouldTakeByRat = AccessTools.Method(typeof(PickupObject), "ShouldBeTakenByRat",
                new Type[] { typeof(Vector2) });
            if (shouldTakeByRat != null)
            {
                harmony.Patch(shouldTakeByRat, postfix: new HarmonyMethod(hooks, "PickupShouldBeTakenByRatPostfix"));
            }
            MethodInfo shopUpdate = AccessTools.Method(typeof(BaseShopController), "Update", Type.EmptyTypes);
            if (shopUpdate != null)
            {
                harmony.Patch(shopUpdate, prefix: new HarmonyMethod(hooks, "KeepBelloActiveForRemotePlayerPrefix"));
            }
            MethodInfo potFairyUpdate = AccessTools.Method(typeof(PotFairyEngageDoer), "Update", Type.EmptyTypes);
            if (potFairyUpdate != null)
            {
                harmony.Patch(potFairyUpdate, prefix: new HarmonyMethod(hooks, "PotFairyPreventLonelySuicidePrefix"));
            }
            MethodInfo demonTrigger = AccessTools.Method(typeof(DemonFaceController), "HandleTrigger",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (demonTrigger != null)
            {
                harmony.Patch(demonTrigger, prefix: new HarmonyMethod(hooks, "DemonFaceCoopEntryPrefix"));
            }
            MethodInfo replayDeathVisuals = AccessTools.Method(hooks, "ReplayEnemyDeathVisuals");
            if (replayDeathVisuals != null)
            {
                harmony.Patch(replayDeathVisuals, postfix: new HarmonyMethod(hooks, "ClientMimicDeathChestBrokenPostfix"));
            }
            MethodInfo handleEnemyHitAck = AccessTools.Method(hooks, "HandleEnemyHitAck", new Type[] { typeof(byte[]) });
            if (handleEnemyHitAck != null)
            {
                harmony.Patch(handleEnemyHitAck, prefix: new HarmonyMethod(hooks, "ClientConfirmedHitCallbacksPrefix"));
            }
            MethodInfo sunglassesUpdate = AccessTools.Method(typeof(SunglassesItem), "Update", Type.EmptyTypes);
            if (sunglassesUpdate != null)
            {
                harmony.Patch(sunglassesUpdate, postfix: new HarmonyMethod(hooks, "SunglassesClearOnlineTimeSlowPostfix"));
            }
            MethodInfo tableTimeSlow = AccessTools.Method(typeof(TableFlipItem), "HandleTimeSlowDuration", Type.EmptyTypes);
            if (tableTimeSlow != null)
            {
                harmony.Patch(tableTimeSlow, prefix: new HarmonyMethod(hooks, "TableFlipSuppressOnlineTimeSlowPrefix"));
            }
            InstallMagazineRackOverrideHooks(harmony);
            MethodInfo magRackEffect = AccessTools.Method(typeof(MagazineRackItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (magRackEffect != null)
            {
                harmony.Patch(magRackEffect, postfix: new HarmonyMethod(hooks, "MagazineRackDoEffectPostfix"));
            }
            MethodInfo bombAppEffect = AccessTools.Method(typeof(BombCompanionAppItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (bombAppEffect != null)
            {
                harmony.Patch(bombAppEffect,
                    transpiler: new HarmonyMethod(hooks, "BombCompanionAppProjectileTranspiler"),
                    postfix: new HarmonyMethod(hooks, "ClientBombCompanionAppDoEffectPostfix"));
            }
            MethodInfo ironCoinEffect = AccessTools.Method(typeof(IronCoinItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (ironCoinEffect != null)
            {
                harmony.Patch(ironCoinEffect, prefix: new HarmonyMethod(hooks, "ClientIronCoinDoEffectPrefix"));
            }
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyMagazineRackTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyBombCompanionAppTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyIronCoinTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyYellowChamberTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyTableTechStunTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyTableTechHeatTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyChaffGrenadeTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyBracketKeyTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyRadialCharmTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyShrinkEnemiesTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyCatThroneCharmTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyAuraSynergyTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyBarrageSynergyTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyBlastBootsTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplySpikedArmorIgniteTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyPinkGuonCharmTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyThrownGoopTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyPassiveGooperTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyWingsRollGoopTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyIgniteGoopCircleTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyProximityMineSpawnTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyRemoteMineDetonateTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyDecoySpawnTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyGrappleHitEnemyTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyTargetedTransmogrifyTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyPuzzleBoxRitualTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyRadialSlowInterfaceTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyRelodestoneStartTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyRelodestoneStopTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyFortuneFavorTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyRatPackEatBulletTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyDirectionalBarrageTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyDodgeRollSynergyGoopTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyGooperSynergyGoopTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyPlayerOrbitalExplosionTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyOrbitalDestroyBulletTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyCompanionRadialIgniteTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyHungryEatBulletTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyAuraOnReloadIgniteTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplySackKnightPoisonTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyHammerOfDawnGoopTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyTrailZoneFireTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyBoomerangStunTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyHeatRingIgniteTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyGoopLineInteractTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClearGoopCircleTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyCheeseWheelEatEnemyTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyAppliesGoopDoerTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyBlackRevolverRedirectTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClientCharmStatusTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClientSpeedStatusTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClientBleedCheeseStatusTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClientTableTechTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClientBeamTransmogTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyDejamEnemyTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyKatanaChainExplosionTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplySupplyDropTrapPrefix"));
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyMirrorInteractTrapPrefix"));
            }
            if (tryReplayEnv != null)
            {
                harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, "TryReplayMagazineRackTrapPrefix"));
            }
        }
    }
}
