using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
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
    }
}
