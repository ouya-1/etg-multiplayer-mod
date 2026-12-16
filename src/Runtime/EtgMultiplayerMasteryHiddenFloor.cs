using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    // Attached only to the local client's spawned jar, never to the pickup prefab.
    internal sealed class ClientBeeJar : MonoBehaviour
    {
        internal bool Burst;
    }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo MasteryCrestOpenField =
            AccessTools.Field(typeof(CrestDoorController), "m_isOpen");
        private static readonly FieldInfo MasteryCrestCryoField =
            AccessTools.Field(typeof(CrestDoorController), "m_cryoBool");
        private static readonly FieldInfo MasterySecretOpenedField =
            AccessTools.Field(typeof(SecretFloorInteractableController), "m_hasOpened");
        private static readonly FieldInfo MasterySecretLoadingField =
            AccessTools.Field(typeof(SecretFloorInteractableController), "m_isLoading");
        private static readonly FieldInfo MasterySecretCryoField =
            AccessTools.Field(typeof(SecretFloorInteractableController), "m_cryoBool");
        private static readonly MethodInfo MasterySecretValidMethod =
            AccessTools.Method(typeof(SecretFloorInteractableController), "IsValidForUse");
        private static readonly FieldInfo MasteryHellHoleActiveField =
            AccessTools.Field(typeof(HellDragZoneController), "m_holeIsActive");
        private static readonly FieldInfo MasteryHellCryoField =
            AccessTools.Field(typeof(HellDragZoneController), "m_cryoBool");
        private static readonly FieldInfo MasterySellExplodedField =
            AccessTools.Field(typeof(SellCellController), "m_isExploded");
        private static readonly MethodInfo MasterySellWidthMethod =
            AccessTools.Method(typeof(SellCellController), "GetWidth");
        private static readonly MethodInfo MasterySellHeightMethod =
            AccessTools.Method(typeof(SellCellController), "GetHeight");
        private static readonly FieldInfo DemonFaceContainedPlayersField =
            AccessTools.Field(typeof(DemonFaceController), "m_containedPlayers");
        private static readonly MethodInfo DemonFaceHandleEjectionMethod =
            AccessTools.Method(typeof(DemonFaceController), "HandleEjection",
                new Type[] { typeof(PlayerController), typeof(bool) });

        private readonly HiddenFloorSceneCache hiddenFloorCache = HiddenFloorSceneCache.Shared;
        private bool hiddenFloorHadLivingRemote;
        private bool masteryHiddenFloorTransitionTriggered;
        private readonly HiddenFloorEntryDwell hiddenFloorEntryDwell = new HiddenFloorEntryDwell(MaxPeers + 1);

        private void InstallMasteryAndHiddenFloorHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            TryInstallStartupHook("InstallActiveShieldBindingHooks", () => InstallActiveShieldBindingHooks(harmony));
            MethodInfo bossClear = AccessTools.Method(typeof(RoomHandler), "HandleBossClearReward");
            if (bossClear != null)
            {
                harmony.Patch(bossClear,
                    prefix: new HarmonyMethod(hooks, "BossMasteryPerPlayerPrefix"),
                    postfix: new HarmonyMethod(hooks, "BossMasteryPerPlayerPostfix"));
            }
            MethodInfo statRecorded = AccessTools.Method(hooks, "EnemyKillStatRecorded", new Type[] { typeof(TrackedStats) });
            if (statRecorded != null)
            {
                harmony.Patch(statRecorded, prefix: new HarmonyMethod(hooks, "SuppressBroadcastMasteryStatPrefix"));
            }
            InstallMasterySceneHooks(harmony, hooks);
            MethodInfo applyTrap = AccessTools.Method(hooks, "ApplyEnvironmentTrapRequest");
            InstallMasteryTrapAndReplayHooks(harmony, hooks, statRecorded, applyTrap);
            InstallMasteryActiveItemHooks(harmony, hooks);
            InstallMasteryOrbitalAndHitHooks(harmony, hooks);
            InstallMasteryStatusAndCollisionHooks(harmony, hooks, applyTrap);
            InstallMasteryTargetingAndCompanionHooks(harmony, hooks);
            InstallMasteryCaptureAndStunHooks(harmony, hooks, applyTrap);
        }

        private void InstallMasterySceneHooks(Harmony harmony, Type hooks)
        {
            MethodInfo countMastery = AccessTools.Method(hooks, "CountMasteryTokenPickup");
            if (countMastery != null)
            {
                harmony.Patch(countMastery,
                    prefix: new HarmonyMethod(hooks, "CountMasteryTokenPickupPrefix"),
                    postfix: new HarmonyMethod(hooks, "CountMasteryTokenPickupPostfix"));
            }
            MethodInfo materializeLoot = AccessTools.Method(hooks, "MaterializePersonalLoot",
                new Type[] { typeof(PersonalLootTemplate), typeof(int) });
            if (materializeLoot != null)
            {
                harmony.Patch(materializeLoot, prefix: new HarmonyMethod(hooks, "MaterializePersonalLootMasteryPrefix"));
            }
            MethodInfo clearWorldLoot = AccessTools.Method(hooks, "ClearWorldLootState");
            if (clearWorldLoot != null)
            {
                harmony.Patch(clearWorldLoot, postfix: new HarmonyMethod(hooks, "ClearWorldLootMasteryPostfix"));
            }
            MethodInfo ratRequest = AccessTools.Method(hooks, "ApplyRatTrapdoorRequest");
            if (ratRequest != null)
            {
                harmony.Patch(ratRequest, prefix: new HarmonyMethod(hooks, "WakeRatTrapdoorBeforeRequestPrefix"));
            }
            MethodInfo pickupDrop = AccessTools.Method(hooks, "HandlePickupDrop");
            if (pickupDrop != null)
            {
                harmony.Patch(pickupDrop, prefix: new HarmonyMethod(hooks, "WakeSellCellBeforePickupDropPrefix"));
            }
            MethodInfo resolveDoor = AccessTools.Method(hooks, "TryResolveDoorObject");
            if (resolveDoor != null)
            {
                harmony.Patch(resolveDoor, postfix: new HarmonyMethod(hooks, "TryResolveSleepingDoorObjectPostfix"));
            }
            MethodInfo unlockDoor = AccessTools.Method(hooks, "UnlockDoor", new Type[] { typeof(object) });
            if (unlockDoor != null)
            {
                harmony.Patch(unlockDoor, postfix: new HarmonyMethod(hooks, "SettleInactiveDoorUnlockPostfix"));
            }
            MethodInfo hostBlank = AccessTools.Method(hooks, "ExecuteHostBlank");
            if (hostBlank != null)
            {
                harmony.Patch(hostBlank, prefix: new HarmonyMethod(hooks, "WakeSecretWallsBeforeHostBlankPrefix"));
            }
            MethodInfo fireplaceReq = AccessTools.Method(hooks, "ApplyFireplaceRequest");
            if (fireplaceReq != null)
            {
                harmony.Patch(fireplaceReq, prefix: new HarmonyMethod(hooks, "WakeFireplaceBeforeRequestPrefix"));
            }
            MethodInfo simpleSwitch = AccessTools.Method(hooks, "FindSimpleSecretSwitch");
            if (simpleSwitch != null)
            {
                harmony.Patch(simpleSwitch, postfix: new HarmonyMethod(hooks, "FindSleepingSimpleSecretSwitchPostfix"));
            }
            MethodInfo babyJail = AccessTools.Method(hooks, "FindBabyDragunJail");
            if (babyJail != null)
            {
                harmony.Patch(babyJail, postfix: new HarmonyMethod(hooks, "FindSleepingBabyDragunJailPostfix"));
            }
            MethodInfo bossFlagProgress = AccessTools.Method(hooks, "HandleBossFlagProgress");
            if (bossFlagProgress != null)
            {
                harmony.Patch(bossFlagProgress,
                    prefix: new HarmonyMethod(hooks, "ForgeClearBossFlagPrefix"),
                    postfix: new HarmonyMethod(hooks, "ForgeClearBossFlagPostfix"));
            }
            MethodInfo ratHash = AccessTools.Method(typeof(GameManager), "GetHashByComputerID");
            if (ratHash != null)
            {
                harmony.Patch(ratHash, prefix: new HarmonyMethod(hooks, "SharedRatSolutionHashPrefix"));
            }
            MethodInfo teleporterUpdate = AccessTools.Method(typeof(TeleporterController), "Update");
            if (teleporterUpdate != null)
            {
                harmony.Patch(teleporterUpdate, postfix: new HarmonyMethod(hooks, "TeleporterTeammateActivatePostfix"));
            }
            MethodInfo teleporterSetReturn = AccessTools.Method(typeof(TeleporterController), "SetReturnActive");
            if (teleporterSetReturn != null)
            {
                harmony.Patch(teleporterSetReturn, prefix: new HarmonyMethod(hooks, "TeleporterSetReturnActivePrefix"));
            }
            MethodInfo teleporterClearReturn = AccessTools.Method(typeof(TeleporterController), "ClearReturnActive");
            if (teleporterClearReturn != null)
            {
                harmony.Patch(teleporterClearReturn, prefix: new HarmonyMethod(hooks, "TeleporterSetReturnActivePrefix"));
            }
            MethodInfo demonBeam = AccessTools.Method(typeof(DemonFaceController), "HandleBeam",
                new Type[] { typeof(BasicBeamController) });
            if (demonBeam != null)
            {
                harmony.Patch(demonBeam, prefix: new HarmonyMethod(hooks, "DemonFaceWaterBeamPrefix"));
            }
            MethodInfo demonWaterReq = AccessTools.Method(hooks, "ApplyDemonFaceWaterRequest");
            if (demonWaterReq != null)
            {
                harmony.Patch(demonWaterReq, prefix: new HarmonyMethod(hooks, "WakeDemonFaceBeforeWaterRequestPrefix"));
            }
            MethodInfo findShrine = AccessTools.Method(hooks, "FindShrine");
            if (findShrine != null)
            {
                harmony.Patch(findShrine, postfix: new HarmonyMethod(hooks, "WakeSleepingShrinePostfix"));
            }
            MethodInfo chestCarryFind = AccessTools.Method(hooks, "FindChestCarrySource");
            if (chestCarryFind != null)
            {
                harmony.Patch(chestCarryFind, postfix: new HarmonyMethod(hooks, "FindSleepingChestCarrySourcePostfix"));
            }
            MethodInfo truthChestFind = AccessTools.Method(hooks, "FindTruthChest");
            if (truthChestFind != null)
            {
                harmony.Patch(truthChestFind, postfix: new HarmonyMethod(hooks, "FindSleepingTruthChestPostfix"));
            }
            for (int i = 0; i < SecretBulletManFlags.Length; i++)
            {
                sharedBossFlags.Add(SecretBulletManFlags[i]);
            }
            MethodInfo bulletManUpdate = AccessTools.Method(typeof(UnlockPlayableBulletManBehavior), "Update");
            if (bulletManUpdate != null)
            {
                harmony.Patch(bulletManUpdate,
                    prefix: new HarmonyMethod(hooks, "SecretBulletManUpdatePrefix"),
                    postfix: new HarmonyMethod(hooks, "SecretBulletManUpdatePostfix"));
            }
            PatchSleepingEnvFinder(harmony, hooks, "FindHanging", "FindSleepingHangingPostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindTrap", "FindSleepingTrapPostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindCrushDoor", "FindSleepingCrushDoorPostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindAlarmMushroom", "FindSleepingAlarmMushroomPostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindInvisibleBridge", "FindSleepingInvisibleBridgePostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindGungeonEgg", "FindSleepingGungeonEggPostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindFlamePipe", "FindSleepingFlamePipePostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindBrazier", "FindSleepingBrazierPostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindMineCartSwitch", "FindSleepingMineCartSwitchPostfix");
            PatchSleepingEnvFinder(harmony, hooks, "FindColumn", "FindSleepingColumnPostfix");
            MethodInfo applyKickableReq = AccessTools.Method(hooks, "ApplyKickableRequest");
            if (applyKickableReq != null)
            {
                harmony.Patch(applyKickableReq, prefix: new HarmonyMethod(hooks, "WakeKickableBeforeRequestPrefix"));
            }
            MethodInfo applyTorchReq = AccessTools.Method(hooks, "ApplyTorchRequest");
            if (applyTorchReq != null)
            {
                harmony.Patch(applyTorchReq, prefix: new HarmonyMethod(hooks, "WakeTorchBeforeRequestPrefix"));
            }
            MethodInfo torchBeam = AccessTools.Method(typeof(TorchController), "BeamCollision",
                new Type[] { typeof(Projectile) });
            if (torchBeam != null)
            {
                harmony.Patch(torchBeam, prefix: new HarmonyMethod(hooks, "TorchBeamCollisionPrefix"));
            }
            if (MasteryMirrorStartMethod != null)
            {
                harmony.Patch(MasteryMirrorStartMethod, prefix: new HarmonyMethod(hooks, "MirrorStartOncePrefix"));
            }
            MethodInfo mirrorCollision = AccessTools.Method(typeof(MirrorController), "HandleRigidbodyCollisionWithMirror",
                new Type[] { typeof(CollisionData) });
            if (mirrorCollision != null)
            {
                harmony.Patch(mirrorCollision, prefix: new HarmonyMethod(hooks, "MirrorProjectileCollisionPrefix"));
            }
            MethodInfo mirrorInteract = AccessTools.Method(typeof(MirrorController), "Interact",
                new Type[] { typeof(PlayerController) });
            if (mirrorInteract != null)
            {
                harmony.Patch(mirrorInteract, prefix: new HarmonyMethod(hooks, "ClientMirrorInteractPrefix"));
            }
            MethodInfo supplyDropDoEffect = AccessTools.Method(typeof(SupplyDropItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (supplyDropDoEffect != null)
            {
                // DoEffect is void: skipping it alone would still spend a use and start cooldown.
                MethodInfo use = AccessTools.Method(typeof(PlayerItem), "Use",
                    new Type[] { typeof(PlayerController), typeof(float).MakeByRefType() });
                if (use != null)
                    harmony.Patch(use, prefix: new HarmonyMethod(typeof(SupplyDropAdmission), "Prefix") { priority = Priority.Last },
                        finalizer: new HarmonyMethod(typeof(SupplyDropAdmission), "Finalizer"));
                harmony.Patch(supplyDropDoEffect, prefix: new HarmonyMethod(hooks, "ClientSupplyDropDoEffectPrefix"));
            }
            MethodInfo spawnEmergencyCrate = AccessTools.Method(typeof(PlayerController), "SpawnEmergencyCrate",
                new Type[] { typeof(GenericLootTable) });
            if (spawnEmergencyCrate != null)
            {
                harmony.Patch(spawnEmergencyCrate, prefix: new HarmonyMethod(hooks, "ClientSpawnEmergencyCratePrefix"));
            }
            MethodInfo mirrorShatterBreak = AccessTools.Method(hooks, "MirrorShatterBreakPostfix");
            if (mirrorShatterBreak != null)
            {
                harmony.Patch(mirrorShatterBreak, prefix: new HarmonyMethod(hooks, "WakeMirrorBeforeShatterReplayPrefix"));
            }
            MethodInfo findMineCart = AccessTools.Method(hooks, "FindMineCartHandle",
                new Type[] { typeof(int), typeof(Vector2) });
            if (findMineCart != null)
            {
                harmony.Patch(findMineCart, postfix: new HarmonyMethod(hooks, "FindSleepingMineCartHandlePostfix"));
            }
            MethodInfo acceptGunsling = AccessTools.Method(hooks, "AcceptNpcGunslingTarget",
                new Type[] { typeof(int) });
            if (acceptGunsling != null)
            {
                harmony.Patch(acceptGunsling, postfix: new HarmonyMethod(hooks, "AcceptSleepingNpcGunslingTargetPostfix"));
            }
            sharedBossFlags.Add(GungeonFlags.BOSSKILLED_LICH);
            sharedBossFlags.Add(GungeonFlags.BOSSKILLED_BLOCKNER);
            sharedBossFlags.Add(GungeonFlags.FLAG_ROLLED_BARREL_INTO_FIREPLACE);
            MethodInfo kickableUpdate = AccessTools.Method(typeof(KickableObject), "Update");
            if (kickableUpdate != null)
            {
                harmony.Patch(kickableUpdate,
                    prefix: new HarmonyMethod(hooks, "KickableFireplaceFlagPrefix"),
                    postfix: new HarmonyMethod(hooks, "KickableFireplaceFlagPostfix"));
            }
            if (fireplaceExtinguishMethod != null)
            {
                HarmonyMethod clientExtinguishPrefix = new HarmonyMethod(hooks, "ClientFireplaceExtinguishRequestPrefix");
                clientExtinguishPrefix.priority = Priority.First;
                harmony.Patch(fireplaceExtinguishMethod, prefix: clientExtinguishPrefix);
            }
        }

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

        private void InstallMasteryActiveItemHooks(Harmony harmony, Type hooks)
        {
            MethodInfo yellowChamberCombat = AccessTools.Method(typeof(YellowChamberItem), "OnEnteredCombat", Type.EmptyTypes);
            if (yellowChamberCombat != null)
            {
                harmony.Patch(yellowChamberCombat, prefix: new HarmonyMethod(hooks, "ClientYellowChamberEnteredCombatPrefix"));
            }
            MethodInfo onDamagedPassive = AccessTools.Method(typeof(OnDamagedPassiveItem), "PlayerTookDamage",
                new Type[] { typeof(float), typeof(float), typeof(CoreDamageTypes), typeof(DamageCategory), typeof(Vector2) });
            if (onDamagedPassive != null)
            {
                harmony.Patch(onDamagedPassive, postfix: new HarmonyMethod(hooks, "ClientOnDamagedPassivePostfix"));
            }
            MethodInfo auraDo = AccessTools.Method(typeof(AuraItem), "DoAura", Type.EmptyTypes);
            if (auraDo != null)
            {
                harmony.Patch(auraDo, prefix: new HarmonyMethod(hooks, "ClientAuraItemDoAuraPrefix"));
            }
            MethodInfo tableStun = AccessTools.Method(typeof(TableFlipItem), "HandleStunEffect", Type.EmptyTypes);
            if (tableStun != null)
            {
                harmony.Patch(tableStun, postfix: new HarmonyMethod(hooks, "ClientTableTechStunPostfix"));
            }
            MethodInfo tableHeat = AccessTools.Method(typeof(TableFlipItem), "HandleHeatEffects",
                new Type[] { typeof(FlippableCover) });
            if (tableHeat != null)
            {
                harmony.Patch(tableHeat, postfix: new HarmonyMethod(hooks, "ClientTableTechHeatPostfix"));
            }
            MethodInfo chaffHit = AccessTools.Method(typeof(StunEnemiesInRoomItem), "OnHitGround",
                new Type[] { typeof(DebrisObject) });
            if (chaffHit != null)
            {
                harmony.Patch(chaffHit, postfix: new HarmonyMethod(hooks, "ClientChaffGrenadeHitGroundPostfix"));
            }
            MethodInfo shopStealableUpdate = AccessTools.Method(typeof(BaseShopController), "Update", Type.EmptyTypes);
            if (shopStealableUpdate != null)
            {
                harmony.Patch(shopStealableUpdate, postfix: new HarmonyMethod(hooks, "HostShopStealableSyncPostfix"));
            }
            harmony.Patch(AccessTools.Method(typeof(WandOfWonderItem), "CanBeUsed",
                new[] { typeof(PlayerController) }), postfix: new HarmonyMethod(hooks, "ClientWandCanBeUsedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(WandOfWonderItem), "DoEffect",
                new[] { typeof(PlayerController) }), prefix: new HarmonyMethod(hooks, "ClientWandDoEffectPrefix"));
            MethodInfo bottleCanBeUsed = AccessTools.Method(typeof(EmptyBottleItem), "CanBeUsed",
                new Type[] { typeof(PlayerController) });
            if (bottleCanBeUsed != null)
            {
                harmony.Patch(bottleCanBeUsed, postfix: new HarmonyMethod(hooks, "ClientEmptyBottleCanBeUsedPostfix"));
            }
            MethodInfo bottleFullConsumed = AccessTools.Method(typeof(EmptyBottleItem), "BottleFullCanBeConsumed",
                new Type[] { typeof(PlayerController) });
            if (bottleFullConsumed != null)
            {
                harmony.Patch(bottleFullConsumed, postfix: new HarmonyMethod(hooks, "ClientEmptyBottleFullCanBeConsumedPostfix"));
            }
            MethodInfo bottleDoEffect = AccessTools.Method(typeof(EmptyBottleItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (bottleDoEffect != null)
            {
                harmony.Patch(bottleDoEffect, prefix: new HarmonyMethod(hooks, "ClientEmptyBottleDoEffectPrefix"));
            }
            MethodInfo senseDirEffect = AccessTools.Method(typeof(SenseOfDirectionItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (senseDirEffect != null)
            {
                harmony.Patch(senseDirEffect, prefix: new HarmonyMethod(hooks, "ClientSenseOfDirectionDoEffectPrefix"));
            }
            MethodInfo bracketKeyEffect = AccessTools.Method(typeof(DamageEnemiesInRadiusItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            MethodInfo bracketKeyAffect = AccessTools.Method(typeof(DamageEnemiesInRadiusItem), "AffectEnemy");
            if (bracketKeyEffect != null && bracketKeyAffect != null)
            {
                harmony.Patch(bracketKeyAffect, prefix: new HarmonyMethod(hooks, "BracketKeyDamagePrefix"));
                harmony.Patch(bracketKeyEffect, prefix: new HarmonyMethod(hooks, "ClientBracketKeyDoEffectPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBracketKeyDoEffectFinalizer"));
            }
            MethodInfo radialCharmEffect = AccessTools.Method(typeof(AffectEnemiesInRadiusItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (radialCharmEffect != null)
            {
                harmony.Patch(radialCharmEffect, postfix: new HarmonyMethod(hooks, "ClientRadialCharmDoEffectPostfix"));
            }
            MethodInfo shrinkRoomEffect = AccessTools.Method(typeof(AffectEnemiesInRoomItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (shrinkRoomEffect != null)
            {
                harmony.Patch(shrinkRoomEffect, postfix: new HarmonyMethod(hooks, "ClientShrinkEnemiesDoEffectPostfix"));
            }
            MethodInfo spawnCanBeUsed = AccessTools.Method(typeof(SpawnObjectPlayerItem), "CanBeUsed",
                new Type[] { typeof(PlayerController) });
            if (spawnCanBeUsed != null)
            {
                harmony.Patch(spawnCanBeUsed, postfix: new HarmonyMethod(hooks, "ClientSpawnObjectCanBeUsedPostfix"));
            }
            MethodInfo summonCanBeUsed = AccessTools.Method(typeof(ActiveSummonItem), "CanBeUsed",
                new Type[] { typeof(PlayerController) });
            if (summonCanBeUsed != null)
            {
                harmony.Patch(summonCanBeUsed, postfix: new HarmonyMethod(hooks, "ClientActiveSummonCanBeUsedPostfix"));
            }
            MethodInfo summonLifespan = AccessTools.Method(typeof(ActiveSummonItem), "HandleLifespan",
                new Type[] { typeof(GameObject), typeof(PlayerController) });
            if (summonLifespan != null)
            {
                harmony.Patch(summonLifespan, prefix: new HarmonyMethod(hooks, "ClientActiveSummonHandleLifespanPrefix"));
            }
            MethodInfo cardboardBossSight = AccessTools.Method(typeof(CardboardBoxItem), "CanAnyBossSee",
                new Type[] { typeof(PlayerController) });
            if (cardboardBossSight != null)
            {
                harmony.Patch(cardboardBossSight, postfix: new HarmonyMethod(hooks, "ClientCardboardBoxCanAnyBossSeePostfix"));
            }
            MethodInfo wingsUpdate = AccessTools.Method(typeof(WingsItem), "Update", Type.EmptyTypes);
            if (wingsUpdate != null)
            {
                harmony.Patch(wingsUpdate, postfix: new HarmonyMethod(hooks, "ClientWingsUpdatePostfix"));
            }
            MethodInfo auraSynReload = AccessTools.Method(typeof(AuraSynergyProcessor), "HandleReload",
                new Type[] { typeof(PlayerController), typeof(Gun), typeof(bool) });
            if (auraSynReload != null)
            {
                harmony.Patch(auraSynReload, postfix: new HarmonyMethod(hooks, "ClientAuraSynergyReloadPostfix"));
            }
            MethodInfo barrageSyn = AccessTools.Method(typeof(BarrageSynergyProcessor), "DoAmbientTargetedBarrage",
                new Type[] { typeof(PlayerController) });
            if (barrageSyn != null)
            {
                harmony.Patch(barrageSyn, prefix: new HarmonyMethod(hooks, "ClientBarrageSynergyPrefix"));
            }
            MethodInfo downwellRoll = AccessTools.Method(typeof(DownwellBootsItem), "OnRollStarted",
                new Type[] { typeof(PlayerController), typeof(Vector2) });
            if (downwellRoll != null)
            {
                harmony.Patch(downwellRoll, prefix: new HarmonyMethod(hooks, "ClientBlastBootsRollPrefix"));
            }
            MethodInfo spikedCol = AccessTools.Method(typeof(SpikedArmorItem), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (spikedCol != null)
            {
                harmony.Patch(spikedCol, postfix: new HarmonyMethod(hooks, "ClientSpikedArmorCollisionPostfix"));
            }
            MethodInfo pinkGuonHit = AccessTools.Method(typeof(IounStoneOrbitalItem), "OwnerHitByProjectile",
                new Type[] { typeof(Projectile), typeof(PlayerController) });
            if (pinkGuonHit != null)
            {
                harmony.Patch(pinkGuonHit, postfix: new HarmonyMethod(hooks, "ClientPinkGuonHitPostfix"));
            }
            MethodInfo thrownGoopBounce = AccessTools.Method(typeof(ThrownGoopItem), "OnBounced",
                new Type[] { typeof(DebrisObject) });
            if (thrownGoopBounce != null)
            {
                harmony.Patch(thrownGoopBounce, prefix: new HarmonyMethod(hooks, "ClientThrownGoopBouncedPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientThrownGoopBouncedPostfix"));
            }
            MethodInfo passiveGoop = AccessTools.Method(typeof(PassiveGooperItem), "DoGoop", Type.EmptyTypes);
            if (passiveGoop != null)
            {
                harmony.Patch(passiveGoop,
                    prefix: new HarmonyMethod(hooks, "ClientPassiveGooperDoGoopPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientPassiveGooperDoGoopPostfix"));
            }
            MethodInfo wingsGoop = AccessTools.Method(typeof(WingsItem), "DoGoop", Type.EmptyTypes);
            if (wingsGoop != null)
            {
                harmony.Patch(wingsGoop, postfix: new HarmonyMethod(hooks, "ClientWingsDoGoopPostfix"));
            }
            MethodInfo cigBounce = AccessTools.Method(typeof(CigaretteItem), "OnBounced",
                new Type[] { typeof(DebrisObject) });
            if (cigBounce != null)
            {
                harmony.Patch(cigBounce, postfix: new HarmonyMethod(hooks, "ClientCigaretteBouncedPostfix"));
            }
            MethodInfo jetpackUpdate = AccessTools.Method(typeof(JetpackItem), "Update", Type.EmptyTypes);
            if (jetpackUpdate != null)
            {
                harmony.Patch(jetpackUpdate, postfix: new HarmonyMethod(hooks, "ClientJetpackUpdatePostfix"));
            }
            MethodInfo spawnDoSpawn = AccessTools.Method(typeof(SpawnObjectPlayerItem), "DoSpawn",
                new Type[] { typeof(PlayerController), typeof(float) });
            if (spawnDoSpawn != null)
            {
                harmony.Patch(spawnDoSpawn, postfix: new HarmonyMethod(hooks, "ClientSpawnObjectMineOrDecoyPostfix"));
            }
            MethodInfo proximityMineStart = AccessTools.Method(typeof(ProximityMine), "Start", Type.EmptyTypes);
            if (proximityMineStart != null)
            {
                harmony.Patch(proximityMineStart, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyStartPrefix"));
            }
            MethodInfo proximityMineUpdate = AccessTools.Method(typeof(ProximityMine), "Update", Type.EmptyTypes);
            if (proximityMineUpdate != null)
            {
                harmony.Patch(proximityMineUpdate, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyAuthorityPrefix"));
            }
            MethodInfo decoyStart = AccessTools.Method(typeof(Decoy), "Start", Type.EmptyTypes);
            if (decoyStart != null)
            {
                harmony.Patch(decoyStart, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyStartPrefix"));
            }
            MethodInfo decoyOnBreak = AccessTools.Method(typeof(Decoy), "OnBreak", Type.EmptyTypes);
            if (decoyOnBreak != null)
            {
                harmony.Patch(decoyOnBreak, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyAuthorityPrefix"));
            }
            MethodInfo remoteMineDetonate = AccessTools.Method(typeof(RemoteMineItem), "DoActiveEffect",
                new Type[] { typeof(PlayerController) });
            if (remoteMineDetonate != null)
            {
                harmony.Patch(remoteMineDetonate, prefix: new HarmonyMethod(hooks, "ClientRemoteMineDetonatePrefix"));
            }
            MethodInfo grappleImpact = AccessTools.Method(typeof(GrappleModule), "ImpactedRigidbody",
                new Type[] { typeof(CollisionData) });
            if (grappleImpact != null)
            {
                harmony.Patch(grappleImpact, postfix: new HarmonyMethod(hooks, "ClientGrappleImpactedRigidbodyPostfix"));
            }
            MethodInfo targetedDoActive = AccessTools.Method(typeof(TargetedAttackPlayerItem), "DoActiveEffect",
                new Type[] { typeof(PlayerController) });
            if (targetedDoActive != null)
            {
                harmony.Patch(targetedDoActive, prefix: new HarmonyMethod(hooks, "ClientTargetedTransmogrifyPrefix"));
            }
            MethodInfo puzzleCheckRitual = AccessTools.Method(typeof(PuzzleBoxItem), "CheckRitual",
                new Type[] { typeof(PlayerController), typeof(bool) });
            if (puzzleCheckRitual != null)
            {
                harmony.Patch(puzzleCheckRitual, prefix: new HarmonyMethod(hooks, "ClientPuzzleBoxCheckRitualPrefix"));
            }
            MethodInfo radialSlowInterfaceDo = AccessTools.Method(typeof(RadialSlowInterface), "DoRadialSlow",
                new Type[] { typeof(Vector2), typeof(RoomHandler) });
            if (radialSlowInterfaceDo != null)
            {
                harmony.Patch(radialSlowInterfaceDo, prefix: new HarmonyMethod(hooks, "ClientItemAuthorityPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientRadialSlowInterfacePostfix"));
            }
            MethodInfo relodestoneDoEffect = AccessTools.Method(typeof(RelodestoneItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (relodestoneDoEffect != null)
            {
                harmony.Patch(relodestoneDoEffect, postfix: new HarmonyMethod(hooks, "ClientRelodestoneDoEffectPostfix"));
            }
            MethodInfo relodestoneSwitched = AccessTools.Method(typeof(RelodestoneItem), "OnItemSwitched",
                new Type[] { typeof(PlayerController) });
            if (relodestoneSwitched != null)
            {
                harmony.Patch(relodestoneSwitched, prefix: new HarmonyMethod(hooks, "ClientRelodestoneStopPrefix"));
            }
            MethodInfo relodestonePreDrop = AccessTools.Method(typeof(RelodestoneItem), "OnPreDrop",
                new Type[] { typeof(PlayerController) });
            if (relodestonePreDrop != null)
            {
                harmony.Patch(relodestonePreDrop, prefix: new HarmonyMethod(hooks, "ClientRelodestoneStopPrefix"));
            }
            MethodInfo fortuneFavorDoEffect = AccessTools.Method(typeof(FortuneFavorItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (fortuneFavorDoEffect != null)
            {
                harmony.Patch(fortuneFavorDoEffect, postfix: new HarmonyMethod(hooks, "ClientFortuneFavorDoEffectPostfix"));
            }
            MethodInfo ratPackEatBullet = AccessTools.Method(typeof(RatPackItem), "EatBullet",
                new Type[] { typeof(Projectile) });
            if (ratPackEatBullet != null)
            {
                harmony.Patch(ratPackEatBullet, prefix: new HarmonyMethod(hooks, "ClientRatPackEatBulletPrefix"));
            }
            MethodInfo gunDepletionUpdate = AccessTools.Method(typeof(SpawnItemOnGunDepletion), "Update",
                Type.EmptyTypes);
            if (gunDepletionUpdate != null)
            {
                harmony.Patch(gunDepletionUpdate, prefix: new HarmonyMethod(hooks, "ClientGunDepletionChestPrefix"));
            }
            MethodInfo localDepletionChestOpen = AccessTools.Method(typeof(Chest), "Open",
                new Type[] { typeof(PlayerController) });
            if (localDepletionChestOpen != null)
            {
                HarmonyMethod localChestOpenPrefix = new HarmonyMethod(hooks, "ClientLocalGunDepletionChestOpenPrefix");
                localChestOpenPrefix.priority = Priority.First;
                harmony.Patch(localDepletionChestOpen,
                    prefix: localChestOpenPrefix,
                    finalizer: new HarmonyMethod(hooks, "ClientLocalGunDepletionChestOpenFinalizer"));
            }
        }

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

        private static void PatchSleepingEnvFinder(Harmony harmony, Type hooks, string targetName, string postfixName)
        {
            MethodInfo method = AccessTools.Method(hooks, targetName);
            if (method != null)
            {
                harmony.Patch(method, postfix: new HarmonyMethod(hooks, postfixName));
            }
        }

        private void TickMasteryAndHiddenFloor()
        {
            if (IsClient && sessionStarted && activeEffectsState.activeItemFairyGrants != 0)
                CompleteFairyCapture(null);
            TickClientBleed(Time.unscaledTime);
            if (!hosting || !sessionStarted || IsClient) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return;

            TickBossFlawlessTracking(gm.Dungeon);
            TickHiddenFloorForLivingRemotes(gm);
            TickRemoteYellowChamberCharmed();
            ReconcileRemoteGlobalStatPassivesOnHost();
        }

        // #2293: 切层竞态下 TeleporterController.portalVFX 可能已随旧层销毁，防止 HandleTeleport 协程抛出空引用异常。
        private static bool TeleporterSetReturnActivePrefix(TeleporterController __instance)
        {
            if (__instance == null || __instance.portalVFX == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.IsLoadingLevel) return false;
            return true;
        }

        private void ClearMasteryAndHiddenFloorState()
        {
            sleepingGunslingCacheDungeon = null;
            sleepingGunslingCache = null;
            sleepingGunslingNextEmptyScanAt = 0f;
            ClearGunslingNpcCache();
            ownedClientBlinkIterators.Clear();
            ClearMasteryTemplates();
            localMasteryCreditedFloors.Clear();
            localForgeClearCreditedFloors.Clear();
            hiddenFloorCache.Clear();
            hiddenFloorHadLivingRemote = false;
            fireplaceExtinguishRequestAt.Clear();
            clientChestFuseTimedOut.Clear();
            gungeonEggRequestAt.Clear();
            remoteMimicPassiveTrackedFloor = int.MinValue;
            remoteMimicRingHeldOnFloor = false;
            remoteMimicToothHeldOnFloor = false;
            clientMimicChestBrokenFloor = int.MinValue;
            clientMimicChestBrokenIds.Clear();
            localMagazineRackIds.Clear();
            replayedMagazineRackFloor = int.MinValue;
            replayedMagazineRackIds.Clear();
            remoteYellowChamberFloor = int.MinValue;
            remoteYellowChamberCharmed.Clear();
            remoteYellowChamberSlotsScratch.Clear();
            clientAuraFloor = int.MinValue;
            clientAuraPendingDamage.Clear();
            clientAuraLastFlushAt.Clear();
            clientItemReplicaTargets.Clear();
            hostRelodestoneTokens.Clear();
            hostFortuneFavorTokens.Clear();
            clientLocalGunDepletionChestFloor = int.MinValue;
            clientLocalGunDepletionChestIds.Clear();
            ClearMasteryOrbitalDotState();
            ClearMasteryBloodthirstState();
            ClearMasteryDirectStunState();
            ClearMasteryTrailGoopState();
            ClearMasteryStatusState();
            clientEmergencyCrateNextSentAt = 0f;
            ClearMasteryStatusEnemyState();
        }

        private static bool TorchBeamCollisionPrefix(TorchController __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __instance != null
                && MasteryHiddenFloorRules.ShouldRedirectTorchBeamCollision(plugin.sessionStarted, __0 != null))
            {
                SubmitTorchCollision(__instance, __0);
                return false;
            }
            return true;
        }

        private static void DoorKeyBulletCollisionPrefix(DungeonDoorController __instance, out bool __state)
        {
            __state = __instance != null && __instance.isLocked && !__instance.lockIsBusted && !__instance.IsSealed;
        }

        private static void DoorKeyBulletCollisionPostfix(DungeonDoorController __instance,
            CollisionData __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool hasKeyBullet = __0 != null && __0.OtherRigidbody != null
                && __0.OtherRigidbody.GetComponent<KeyBullet>() != null;
            bool hasKeyProjModifier = __0 != null && __0.OtherRigidbody != null
                && __0.OtherRigidbody.GetComponent<KeyProjModifier>() != null;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(
                plugin.sessionStarted, plugin.applyingDoorState, __state,
                __instance != null && !__instance.isLocked, hasKeyBullet, hasKeyProjModifier))
            {
                DoorLockUnlockedPostfix(__instance);
            }
        }

        private static void SunglassesClearOnlineTimeSlowPostfix(SunglassesItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null
                || !MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(plugin.sessionStarted))
            {
                return;
            }
            BraveTime.ClearMultiplier(__instance.gameObject);
        }

        private static System.Collections.IEnumerator EmptyItemRoutine()
        {
            yield break;
        }

        private static bool TableFlipSuppressOnlineTimeSlowPrefix(ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(plugin.sessionStarted))
            {
                return true;
            }
            __result = EmptyItemRoutine();
            return false;
        }

        private static bool ClientItemAuthorityPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted;
        }
    }
}
