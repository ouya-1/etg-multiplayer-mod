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
        private static readonly FieldInfo OrbitalSynergyUpgradeActiveField =
            AccessTools.Field(typeof(PlayerOrbitalItem), "m_synergyUpgradeActive");
        private static readonly FieldInfo OrbitalFollowerOwnerField =
            AccessTools.Field(typeof(PlayerOrbitalFollower), "m_owner");
        private static readonly FieldInfo OrbitalLastExplosionTimeField =
            AccessTools.Field(typeof(PlayerOrbital), "m_lastExplosionTime");
        private static readonly FieldInfo OrbitalDamageOnShotCooldownField =
            AccessTools.Field(typeof(PlayerOrbital), "m_damageOnShotCooldown");
        private static readonly FieldInfo TempOrbitalPlayerField =
            AccessTools.Field(typeof(MultiTemporaryOrbitalLayer), "m_player");
        private static readonly FieldInfo ComplexProjPlayerField =
            AccessTools.Field(typeof(ComplexProjectileModifier), "m_player");
        private static readonly FieldInfo BehaviorBaseAiActorField =
            AccessTools.Field(typeof(BehaviorBase), "m_aiActor");
        private static readonly FieldInfo HungryProjectileField =
            AccessTools.Field(typeof(HungryProjectileModifier), "m_projectile");
        private static readonly FieldInfo HungrySatedField =
            AccessTools.Field(typeof(HungryProjectileModifier), "m_sated");
        private static readonly FieldInfo AuraOnReloadGunField =
            AccessTools.Field(typeof(AuraOnReloadModifier), "m_gun");
        private static readonly FieldInfo AuraOnReloadIndicatorField =
            AccessTools.Field(typeof(AuraOnReloadModifier), "m_radialIndicator");
        private static readonly FieldInfo SackKnightControllerField =
            AccessTools.Field(typeof(SackKnightAttackBehavior), "m_knight");
        private static readonly FieldInfo HammerOwnerField =
            AccessTools.Field(typeof(HammerOfDawnController), "m_owner");
        private static readonly FieldInfo HammerProjectileField =
            AccessTools.Field(typeof(HammerOfDawnController), "m_projectile");
        private static readonly FieldInfo HammerInputScaleField =
            AccessTools.Field(typeof(HammerOfDawnController), "InputScale");
        private static readonly FieldInfo HammerHasDisposedField =
            AccessTools.Field(typeof(HammerOfDawnController), "m_hasDisposed");
        private static readonly FieldInfo BloodthirstPlayerField =
            AccessTools.Field(typeof(Bloodthirst), "m_player");
        private static readonly FieldInfo BloodthirstKillsField =
            AccessTools.Field(typeof(Bloodthirst), "m_currentNumKills");
        private static readonly FieldInfo BloodthirstRequiredField =
            AccessTools.Field(typeof(Bloodthirst), "m_currentNumKillsRequired");
        private static readonly FieldInfo BoomerangThrowerField =
            AccessTools.Field(typeof(BoomerangProjectile), "throwerPlayer");
        private static readonly FieldInfo SpawnOnReloadGunField =
            AccessTools.Field(typeof(SpawnObjectOnReloadPressed), "m_gun");
        private static readonly FieldInfo BasicBeamBonesField =
            AccessTools.Field(typeof(BasicBeamController), "m_bones");
        private static readonly FieldInfo BasicBeamDistanceField =
            AccessTools.Field(typeof(BasicBeamController), "m_currentBeamDistance");
        private static readonly MethodInfo BasicBeamGetBonePosMethod =
            AccessTools.Method(typeof(BasicBeamController), "GetBonePosition");
        private static readonly FieldInfo KthuliberSoulEnemyField =
            AccessTools.Field(typeof(KthuliberProjectileController), "m_soulEnemy");
        private static readonly FieldInfo MicroCuccoOwnerField =
            AccessTools.Field(typeof(MicroCuccoController), "m_owner");
        private static readonly FieldInfo MicroCuccoTargetField =
            AccessTools.Field(typeof(MicroCuccoController), "m_target");
        private static readonly Func<KiPulseItem, int> KiPulseActivated = BuildKiPulseActivatedGetter();
        private static readonly MethodInfo KiPulseActivateMethod =
            AccessTools.Method(typeof(KiPulseItem), "Activate", Type.EmptyTypes);
        private static readonly FieldInfo OnKilledSynergyLastActiveTimeField =
            AccessTools.Field(typeof(OnKilledEnemySynergyProcessor), "m_lastActiveTime");
        private static readonly FieldInfo BreakableShieldOwnerField =
            AccessTools.Field(typeof(BreakableShieldController), "ownerPlayer");
        [ThreadStatic] private static int clientAuthoritativeBulletClearDepth;
        private const int OwnedClientBlinkIteratorCapacity = 64;
        private static readonly HashSet<object> ownedClientBlinkIterators = new HashSet<object>();

        private sealed class ClientBulletContactState
        {
            public uint id;
            public bool isBlocker;
            public bool isPlayerBullet;
            public int preHitHealth;
        }

        private sealed class ClientExplosionCaptureState
        {
            public bool active;
            public PlayerExplosionSource previous;
        }

        [ThreadStatic] private static int clientProjectileRoomTargetsDepth;
        private readonly List<AIActor> clientProjectileRoomTargetsScratch = new List<AIActor>();
        private static readonly Dictionary<Type, FieldInfo> iteratorProjectileOwnerFields =
            new Dictionary<Type, FieldInfo>();
        private static readonly FieldInfo OrbitalCurrentTargetField =
            AccessTools.Field(typeof(PlayerOrbital), "m_currentTarget");
        private static readonly FieldInfo OrbitalRetargetTimerField =
            AccessTools.Field(typeof(PlayerOrbital), "m_retargetTimer");
        private static readonly FieldInfo OrbitalFollowerCurrentTargetField =
            AccessTools.Field(typeof(PlayerOrbitalFollower), "m_currentTarget");
        private static readonly FieldInfo OrbitalFollowerRetargetTimerField =
            AccessTools.Field(typeof(PlayerOrbitalFollower), "m_retargetTimer");
        private static readonly FieldInfo HoveringGunOwnerField =
            AccessTools.Field(typeof(HoveringGunController), "m_owner");
        private static readonly FieldInfo ShootVolleyObjectPlayerField =
            AccessTools.Field(typeof(ShootVolleyFromObjectSynergyProcessor), "m_player");
        private static readonly FieldInfo AmbientSynergyGunField =
            AccessTools.Field(typeof(AmbientProjectileSynergyProcessor), "m_gun");
        private static readonly FieldInfo CompanionControllerOwnerField =
            AccessTools.Field(typeof(CompanionController), "m_owner");
        private static readonly FieldInfo MonsterBallContainsEnemyField =
            AccessTools.Field(typeof(MonsterBallItem), "m_containsEnemy");
        private static readonly FieldInfo MonsterBallStoredGuidField =
            AccessTools.Field(typeof(MonsterBallItem), "m_storedEnemyGuid");
        private static readonly MethodInfo MonsterBallHandleTossedMethod =
            AccessTools.Method(typeof(MonsterBallItem), "HandleTossedBallGrounded", new Type[] { typeof(DebrisObject) });
        private static readonly MethodInfo MonsterBallHandleActiveTossedMethod =
            AccessTools.Method(typeof(MonsterBallItem), "HandleActiveTossedBallGrounded", new Type[] { typeof(DebrisObject) });
        private static readonly PropertyInfo PlayerItemIsCurrentlyActiveProperty =
            AccessTools.Property(typeof(PlayerItem), "IsCurrentlyActive");
        private static readonly MethodInfo PlayerItemApplyCooldownMethod =
            AccessTools.Method(typeof(PlayerItem), "ApplyCooldown", new Type[] { typeof(PlayerController) });
        private static readonly FieldInfo TalkingGunOwnerField =
            AccessTools.Field(typeof(TalkingGunModifier), "m_owner");
        [ThreadStatic] private static int clientReplicaHasActiveEnemiesDepth;
        [ThreadStatic] private static int clientDirectStunForwardDepth;

        [ThreadStatic] private static int clientBeamTransmogItemId;
        private static GameActorCharmEffect cachedStandardCharmEffect;
        private static GameActorSpeedEffect cachedStandardSlowEffect;
        private static readonly Dictionary<int, GameActorSpeedEffect> cachedDynamicSlowEffects =
            new Dictionary<int, GameActorSpeedEffect>();
        private static GameActorFireEffect cachedCompanionIgniteFireEffect;
        private static GameActorHealthEffect cachedSackKnightPoisonEffect;
        private static GameActorCharmEffect cachedMonsterBallCharmEffect;
        private static GoopDefinition cachedHammerFireGoop;

        private readonly HiddenFloorSceneCache hiddenFloorCache = HiddenFloorSceneCache.Shared;
        private bool hiddenFloorHadLivingRemote;
        private bool masteryHiddenFloorTransitionTriggered;
        private readonly HiddenFloorEntryDwell hiddenFloorEntryDwell = new HiddenFloorEntryDwell(MaxPeers + 1);
        private const byte RatPackEatBulletTrapAction = 0xD7;
        private const byte PlayerOrbitalExplosionTrapAction = 0xD3;
        private const byte OrbitalDestroyBulletTrapAction = 0xD2;
        private const byte CompanionRadialIgniteTrapAction = 0xD1;
        private const byte HungryEatBulletTrapAction = 0xD0;
        private const byte AuraOnReloadIgniteTrapAction = 0xCF;
        private const byte AuraOnReloadIgniteSynergyTrapAction = 0xCE;
        private const byte SackKnightPoisonTrapAction = 0xCD;
        private const byte HammerOfDawnFireGoopTrapAction = 0xCC;
        private const byte TrailZoneFireTrapAction = 0xCB;
        private const byte BoomerangStunTrapAction = 0xCA;
        private const byte HeatRingIgniteTrapAction = 0xC9;
        private const byte GoopLineInteractTrapAction = 0xC8;
        private const byte ClearGoopCircleTrapAction = 0xC7;
        private const byte CheeseWheelEatEnemyTrapAction = 0xC6;
        private const byte AppliesGoopDoerTrapAction = 0xC5;
        private const byte BlackRevolverRedirectTrapAction = 0xC4;
        private const byte ClientCharmStatusTrapAction = 0xC3;
        private const byte ClientSpeedStatusTrapAction = 0xC2;
        private const byte ClientBeamTransmogTrapAction = 0xC1;
        private const byte DejamEnemyTrapAction = 0xC0;
        private const byte KatanaChainExplosionTrapAction = 0xBF;
        private const byte ClientShootableProjectileHitTrapAction = 0xBE;
        private const byte MonsterBallCaptureTrapAction = 0xBD;
        private const byte MonsterBallReleaseTrapAction = 0xBC;
        private const byte ClientCheeseStatusTrapAction = 0xB8;
        private readonly Dictionary<int, float> clientCheesePartialAccum = new Dictionary<int, float>();
        private int clientReloadAuraFloor = int.MinValue;
        private readonly Dictionary<int, float> clientReloadAuraPendingDamage = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientReloadAuraLastFlushAt = new Dictionary<int, float>();
        private float clientReloadAuraIgniteLastSentAt = -999f;
        private int clientHammerAuraFloor = int.MinValue;
        private readonly Dictionary<int, float> clientHammerPendingDamage = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientHammerLastFlushAt = new Dictionary<int, float>();
        private float clientHammerGoopLastSentAt = -999f;
        private int clientBloodthirstFloor = int.MinValue;
        private int clientDirectStunFloor = int.MinValue;
        private readonly Dictionary<int, float> clientDirectStunLastSentAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientBloodthirstPendingDamage = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientBloodthirstLastFlushAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientBloodthirstHitAt = new Dictionary<int, float>();
        private int clientBeamGoopFloor = int.MinValue;
        private readonly Dictionary<int, float> clientBeamGoopLastSentAt = new Dictionary<int, float>();
        private readonly List<Vector2> clientBeamGoopScratchBones = new List<Vector2>();
        private int clientGoopDoerFloor = int.MinValue;
        private readonly HashSet<int> clientGoopDoerSentEnemies = new HashSet<int>();
        private int clientBlackRevolverFloor = int.MinValue;
        private readonly HashSet<uint> clientBlackRevolverRedirectedIds = new HashSet<uint>();
        private int clientStatusEffectFloor = int.MinValue;
        private readonly Dictionary<int, float> clientCharmStatusLastSentAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientSpeedStatusLastSentAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientCheeseStatusLastSentAt = new Dictionary<int, float>();
        private int clientBeamTransmogFloor = int.MinValue;
        private readonly HashSet<int> clientBeamTransmogSentEnemies = new HashSet<int>();
        private int clientOnKillSynergyFloor = int.MinValue;
        private readonly Dictionary<int, int> clientOnKillSynergyGunByEnemy = new Dictionary<int, int>();
        private readonly Dictionary<int, float> clientOnKillSynergyAtByEnemy = new Dictionary<int, float>();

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
                    prefix: new HarmonyMethod(hooks, "ClientProjectileTargetsPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientProjectileTargetsScopeFinalizer"));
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
            if (IsClient && sessionStarted && activeItemFairyGrants != 0)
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
            clientReloadAuraFloor = int.MinValue;
            clientReloadAuraPendingDamage.Clear();
            clientReloadAuraLastFlushAt.Clear();
            clientHammerAuraFloor = int.MinValue;
            clientHammerPendingDamage.Clear();
            clientHammerLastFlushAt.Clear();
            clientBloodthirstFloor = int.MinValue;
            clientBloodthirstPendingDamage.Clear();
            clientBloodthirstLastFlushAt.Clear();
            clientBloodthirstHitAt.Clear();
            clientDirectStunFloor = int.MinValue;
            clientDirectStunLastSentAt.Clear();
            clientBeamGoopFloor = int.MinValue;
            clientBeamGoopLastSentAt.Clear();
            clientBeamGoopScratchBones.Clear();
            clientGoopDoerFloor = int.MinValue;
            clientGoopDoerSentEnemies.Clear();
            clientBlackRevolverFloor = int.MinValue;
            clientBlackRevolverRedirectedIds.Clear();
            clientStatusEffectFloor = int.MinValue;
            clientCharmStatusLastSentAt.Clear();
            clientSpeedStatusLastSentAt.Clear();
            ClearClientBleed();
            clientCheeseStatusLastSentAt.Clear();
            clientCheesePartialAccum.Clear();
            clientEmergencyCrateNextSentAt = 0f;
            clientBeamTransmogFloor = int.MinValue;
            clientBeamTransmogSentEnemies.Clear();
            clientOnKillSynergyFloor = int.MinValue;
            clientOnKillSynergyGunByEnemy.Clear();
            clientOnKillSynergyAtByEnemy.Clear();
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

        private static void ClientRatPackEatBulletPrefix(RatPackItem __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            uint projId = 0U;
            plugin.remoteProjectileIds.TryGetValue(__0, out projId);
            if (!MasteryHiddenFloorRules.ShouldSendClientRatPackEatBulletRequest(
                plugin.IsClient, plugin.sessionStarted, __0.Owner is AIActor, projId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                (int)projId, __0.transform.position.XY(), RatPackEatBulletTrapAction);
        }

        private static bool ApplyRatPackEatBulletTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRatPackEatBulletTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RatPackEatBulletTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && ((Vector2)remote.netPos - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 64f)
            {
                state.projectile.DieInAir();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void OrbitalFollowerMicroBlankPostfix(PlayerOrbitalFollower __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = OrbitalFollowerOwnerField != null
                ? OrbitalFollowerOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && !plugin.localDowned && !owner.IsGhost
                && (owner.healthHaver == null || !owner.healthHaver.IsDead);
            if (!MasteryHiddenFloorRules.ShouldEmitOrbitalFollowerMicroBlank(
                plugin.sessionStarted,
                plugin.replayingBlank,
                isLocal,
                __instance.specRigidbody != null,
                __instance.BlankRadius))
            {
                return;
            }
            plugin.EmitLocalBlank(
                __instance.specRigidbody.UnitCenter,
                __instance.BlankRadius,
                0.25f,
                false,
                false,
                false,
                "OwlMicroBlank");
        }

        private static int ResolveOrbitalTriggerExplosionItemId(PlayerOrbital orbital, PlayerController owner)
        {
            if (orbital == null) return 0;
            if (orbital.SourceItem != null) return orbital.SourceItem.PickupObjectId;
            int candidate = 0;
            if (owner != null && owner.passiveItems != null)
            {
                for (int i = 0; i < owner.passiveItems.Count; i++)
                {
                    PlayerOrbitalItem item = owner.passiveItems[i] as PlayerOrbitalItem;
                    if (item == null || item.OrbitalPrefab == null || !item.OrbitalPrefab.ExplodesOnTriggerCollision) continue;
                    if (item.PickupObjectId <= 0 || (candidate != 0 && candidate != item.PickupObjectId)) return 0;
                    candidate = item.PickupObjectId;
                }
            }
            return candidate;
        }

        private static void ClientPlayerOrbitalTriggerExplosionPrefix(PlayerOrbital __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __instance.specRigidbody == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __instance.Owner != null && __instance.Owner == primary;
            float lastTime = OrbitalLastExplosionTimeField != null
                ? (float)OrbitalLastExplosionTimeField.GetValue(__instance) : -999f;
            int sourceItemId = ResolveOrbitalTriggerExplosionItemId(__instance, __instance.Owner);
            if (!MasteryHiddenFloorRules.ShouldSendClientPlayerOrbitalExplosionRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.ExplodesOnTriggerCollision,
                __0.aiActor != null,
                Time.time - lastTime,
                sourceItemId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                sourceItemId, __instance.specRigidbody.UnitCenter, PlayerOrbitalExplosionTrapAction);
        }

        private static bool ApplyPlayerOrbitalExplosionTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsPlayerOrbitalExplosionTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PlayerOrbitalExplosionTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PlayerOrbitalItem item = __instance.EnvironmentPickupPrefab(id) as PlayerOrbitalItem;
            ExplosionData rawData = item != null && item.OrbitalPrefab != null ? item.OrbitalPrefab.TriggerExplosionData : null;
            if (rawData != null)
            {
                ExplosionData data = new ExplosionData();
                data.CopyFrom(rawData);
                data.damageToPlayer = 0f;
                Exploder.Explode(position, data, Vector2.zero);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientNonBlueOrbitalBulletDamagePrefix(PlayerOrbital __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0.OtherRigidbody == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __instance.Owner != null && __instance.Owner == primary;
            float cooldown = OrbitalDamageOnShotCooldownField != null
                ? (float)OrbitalDamageOnShotCooldownField.GetValue(__instance) : 1f;
            int sourceItemId = __instance.SourceItem != null ? __instance.SourceItem.PickupObjectId : 0;
            if (!MasteryHiddenFloorRules.ShouldSendClientNonBlueOrbitalBulletDamage(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.DamagesEnemiesOnShot,
                __0.OtherRigidbody.projectile != null,
                cooldown,
                __instance.DamageToEnemiesOnShot,
                sourceItemId))
            {
                return;
            }
            if (__instance.Owner.CurrentRoom != null)
            {
                plugin.QueueClientRoomReplicaDamage(
                    __instance.Owner.CurrentRoom,
                    __instance.Owner.CenterPosition,
                    100f,
                    __instance.DamageToEnemiesOnShot,
                    CoreDamageTypes.None,
                    false,
                    null);
            }
        }

        private static void ClientMultiTemporaryOrbitalCollisionPrefix(MultiTemporaryOrbitalLayer __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController owner = TempOrbitalPlayerField != null
                ? TempOrbitalPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            AIActor actor = __0.GetComponent<AIActor>();
            if (actor != null)
            {
                if (!MasteryHiddenFloorRules.ShouldSendClientTempOrbitalEnemyDamage(
                    plugin.IsClient, plugin.sessionStarted, isLocal, true, __instance.collisionDamage))
                {
                    return;
                }
                int enemyId;
                EnemyState enemyState;
                if (actor.healthHaver != null
                    && plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemyState)
                    && enemyState.floor == plugin.myFloor)
                {
                    plugin.QueueEnemyHit(
                        enemyId,
                        enemyState,
                        __instance.collisionDamage,
                        Vector2.zero,
                        CoreDamageTypes.None,
                        DamageCategory.Normal,
                        false,
                        null,
                        false,
                        EnemyHitNativePlayerInstantEffect);
                }
                return;
            }
            Projectile proj = __0.GetComponent<Projectile>();
            if (proj != null)
            {
                uint projId = 0U;
                plugin.remoteProjectileIds.TryGetValue(proj, out projId);
                if (!MasteryHiddenFloorRules.ShouldSendClientTempOrbitalDestroyBulletRequest(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    isLocal,
                    !(proj.Owner is PlayerController),
                    projId))
                {
                    return;
                }
                plugin.SendCustomEnvironmentTrapRequest(
                    (int)projId, proj.transform.position.XY(), OrbitalDestroyBulletTrapAction);
            }
        }

        private static bool ApplyOrbitalDestroyBulletTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsOrbitalDestroyBulletTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, OrbitalDestroyBulletTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && ((Vector2)remote.netPos - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 64f)
            {
                state.projectile.DieInAir();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static GameActorFireEffect ResolveCompanionIgniteFireEffect()
        {
            if (cachedCompanionIgniteFireEffect != null) return cachedCompanionIgniteFireEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem item = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (item != null && item.AppliesFire && item.FireModifierEffect != null)
                    {
                        cachedCompanionIgniteFireEffect = item.FireModifierEffect;
                        return cachedCompanionIgniteFireEffect;
                    }
                }
            }
            BulletStatusEffectItem[] bullets = Resources.FindObjectsOfTypeAll<BulletStatusEffectItem>();
            for (int j = 0; j < bullets.Length; j++)
            {
                if (bullets[j] != null && bullets[j].AppliesFire && bullets[j].FireModifierEffect != null)
                {
                    cachedCompanionIgniteFireEffect = bullets[j].FireModifierEffect;
                    return cachedCompanionIgniteFireEffect;
                }
            }
            return null;
        }

        private static void ClientDoRadialIgnitePostfix(GameActorFireEffect __0, Vector3 __1, float __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !IsFinite(__1.x) || !IsFinite(__1.y)) return;
            if (__0 != null && cachedCompanionIgniteFireEffect == null) cachedCompanionIgniteFireEffect = __0;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool withinRange = primary != null
                && ((Vector2)primary.CenterPosition - __1.XY()).sqrMagnitude <= 4096f;
            if (!MasteryHiddenFloorRules.ShouldSendClientCompanionRadialIgniteRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                plugin.replayingTrap,
                __0 != null,
                withinRange,
                __2))
            {
                return;
            }
            int encodedRadius = MasteryHiddenFloorRules.EncodeCompanionIgniteRadius(__2);
            plugin.SendCustomEnvironmentTrapRequest(
                encodedRadius, __1.XY(), CompanionRadialIgniteTrapAction);
        }

        private static bool ApplyCompanionRadialIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsCompanionRadialIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, CompanionRadialIgniteTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorFireEffect fire = ResolveCompanionIgniteFireEffect();
            if (fire != null)
            {
                float radius = MasteryHiddenFloorRules.DecodeClampedCompanionIgniteRadius(id);
                Exploder.DoRadialIgnite(fire, position.ToVector3ZUp(), radius);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ComplexProjMicroBlankPostfix(ComplexProjectileModifier __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !IsFinite(__0.x) || !IsFinite(__0.y)) return;
            PlayerController owner = ComplexProjPlayerField != null
                ? ComplexProjPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && !plugin.localDowned && !owner.IsGhost
                && (owner.healthHaver == null || !owner.healthHaver.IsDead);
            if (!MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(
                plugin.sessionStarted, plugin.replayingBlank, isLocal, true, __instance.BlankRadius))
            {
                return;
            }
            plugin.EmitLocalBlank(__0, __instance.BlankRadius, 0.25f, false, true, true, "BlankBulletsMicroBlank");
        }

        private static void EmitCompanionBehaviorMicroBlank(BehaviorBase behavior, float blankRadius, string label)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || behavior == null) return;
            AIActor aiActor = BehaviorBaseAiActorField != null
                ? BehaviorBaseAiActorField.GetValue(behavior) as AIActor : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            PlayerController owner = aiActor != null ? aiActor.CompanionOwner : null;
            bool isLocal = owner != null && owner == primary && !plugin.localDowned && !owner.IsGhost
                && (owner.healthHaver == null || !owner.healthHaver.IsDead);
            bool hasBody = aiActor != null && aiActor.specRigidbody != null;
            if (!MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(
                plugin.sessionStarted, plugin.replayingBlank, isLocal, hasBody, blankRadius))
            {
                return;
            }
            plugin.EmitLocalBlank(
                aiActor.specRigidbody.UnitCenter, blankRadius, 0.25f, false, false, false, label);
        }

        private static void SackKnightMicroBlankPostfix(SackKnightShieldBehavior __instance)
        {
            if (__instance != null) EmitCompanionBehaviorMicroBlank(__instance, __instance.BlankRadius, "JunkanMicroBlank");
        }

        private static void ShieldPlayerMicroBlankPostfix(ShieldPlayerBehavior __instance)
        {
            if (__instance != null) EmitCompanionBehaviorMicroBlank(__instance, __instance.BlankRadius, "ShieldCompanionMicroBlank");
        }

        private static void PlayerGhostBlankPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            // GhostBlankPrefix suppresses DoGhostBlank for downed network ghosts (so the 5s cooldown
            // is never armed); Harmony postfixes still execute when a prefix returns false, so we
            // must explicitly bail here to prevent infinite ghost blanks on teammates' screens.
            if (IsNetworkGhost(__instance) || __instance.IsGhost || plugin.localDowned) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = primary != null && __instance == primary;
            if (!MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(
                plugin.sessionStarted, plugin.replayingBlank, isLocal, true, 3f))
            {
                return;
            }
            plugin.EmitLocalBlank(__instance.CenterPosition, 3f, 0.25f, false, false, false, "GhostBlank");
        }

        private static void ClientHungryEatBulletPrefix(HungryProjectileModifier __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            bool sated = HungrySatedField != null && (bool)HungrySatedField.GetValue(__instance);
            Projectile ownerProj = HungryProjectileField != null
                ? HungryProjectileField.GetValue(__instance) as Projectile : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocalProj = ownerProj != null && primary != null && ownerProj.Owner == primary;
            uint projId = 0U;
            plugin.remoteProjectileIds.TryGetValue(__0, out projId);
            if (!MasteryHiddenFloorRules.ShouldSendClientHungryEatBulletRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                !sated,
                isLocalProj,
                __0.Owner is AIActor,
                projId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                (int)projId, __0.transform.position.XY(), HungryEatBulletTrapAction);
        }

        private static bool ApplyHungryEatBulletTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsHungryEatBulletTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, HungryEatBulletTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && (position - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 64f)
            {
                state.projectile.DieInAir();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private bool AccumulateAndFlushReplicaAuraDamage(
            RoomHandler room,
            Vector2 center,
            float radius,
            float frameDamage,
            CoreDamageTypes damageTypes,
            ref int trackedFloor,
            Dictionary<int, float> pendingDamage,
            Dictionary<int, float> lastFlushAt)
        {
            if (room == null || radius <= 0f) return false;
            if (trackedFloor != myFloor)
            {
                trackedFloor = myFloor;
                pendingDamage.Clear();
                lastFlushAt.Clear();
            }
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            float sqrRadius = radius * radius;
            float now = Time.unscaledTime;
            bool touchedAny = false;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                if ((actor.CenterPosition - center).sqrMagnitude >= sqrRadius) continue;
                touchedAny = true;
                if (frameDamage <= 0f) continue;
                int id;
                EnemyState enemy;
                if (!TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != myFloor) continue;
                float acc;
                if (!pendingDamage.TryGetValue(id, out acc)) acc = 0f;
                acc += frameDamage;
                float lastFlush;
                if (!lastFlushAt.TryGetValue(id, out lastFlush)) lastFlush = -999f;
                if (MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(acc, now - lastFlush, 1.0f, 0.2f, 0.05f))
                {
                    pendingDamage[id] = 0f;
                    lastFlushAt[id] = now;
                    QueueEnemyHit(id, enemy, acc, Vector2.zero, damageTypes, DamageCategory.Normal,
                        false, null, false, EnemyHitNativePlayerInstantEffect);
                }
                else
                {
                    pendingDamage[id] = acc;
                }
            }
            return touchedAny;
        }

        private static bool ClientAuraOnReloadPrefix(AuraOnReloadModifier __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            Gun gun = AuraOnReloadGunField != null ? AuraOnReloadGunField.GetValue(__instance) as Gun : null;
            if (gun == null) return true;
            PlayerController owner = gun.CurrentOwner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (owner == null || owner != primary || owner.CurrentRoom == null) return false;
            bool synergyActive = __instance.HasRadiusSynergy
                && owner.HasActiveBonusSynergy(__instance.RadiusSynergy);
            float radius = synergyActive ? __instance.RadiusSynergyRadius : __instance.AuraRadius;
            HeatIndicatorController indicator = AuraOnReloadIndicatorField != null
                ? AuraOnReloadIndicatorField.GetValue(__instance) as HeatIndicatorController : null;
            if (indicator != null) indicator.CurrentRadius = radius;
            float frameDamage = __instance.DamagePerSecond * BraveTime.DeltaTime;
            bool hitAny = plugin.AccumulateAndFlushReplicaAuraDamage(
                owner.CurrentRoom,
                owner.CenterPosition,
                radius,
                frameDamage,
                __instance.damageTypes,
                ref plugin.clientReloadAuraFloor,
                plugin.clientReloadAuraPendingDamage,
                plugin.clientReloadAuraLastFlushAt);
            if (hitAny && (__instance.IgnitesEnemies || frameDamage > 0f))
            {
                owner.DidUnstealthyAction();
            }
            float now = Time.unscaledTime;
            float elapsed = now - plugin.clientReloadAuraIgniteLastSentAt;
            if (MasteryHiddenFloorRules.ShouldSendClientAuraOnReloadIgniteRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                true,
                __instance.IgnitesEnemies && __instance.IgniteEffect != null,
                hitAny,
                gun.PickupObjectId,
                elapsed,
                0.4f))
            {
                plugin.clientReloadAuraIgniteLastSentAt = now;
                byte action = synergyActive ? AuraOnReloadIgniteSynergyTrapAction : AuraOnReloadIgniteTrapAction;
                plugin.SendCustomEnvironmentTrapRequest(gun.PickupObjectId, owner.CenterPosition, action);
            }
            return false;
        }

        private static bool ApplyAuraOnReloadIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            bool useSynergyRadius;
            if (__instance == null || !MasteryHiddenFloorRules.IsAuraOnReloadIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                AuraOnReloadIgniteTrapAction,
                AuraOnReloadIgniteSynergyTrapAction,
                id,
                out useSynergyRadius))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PickupObject gunObj = __instance.EnvironmentPickupPrefab(id);
            AuraOnReloadModifier mod = gunObj != null ? gunObj.GetComponent<AuraOnReloadModifier>() : null;
            RoomHandler room = gm.Dungeon.data != null
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2(VectorConversions.Floor))
                    ?? RemoteRoomAt(remote, gm.Dungeon)
                : null;
            if (mod != null && mod.IgnitesEnemies && mod.IgniteEffect != null && room != null)
            {
                float radius = useSynergyRadius && mod.HasRadiusSynergy ? mod.RadiusSynergyRadius : mod.AuraRadius;
                float sqrRadius = radius * radius;
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null
                            || actor.healthHaver.IsDead || actor.IsGone)
                        {
                            continue;
                        }
                        if ((actor.CenterPosition - position).sqrMagnitude < sqrRadius)
                        {
                            actor.ApplyEffect(mod.IgniteEffect);
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static float ComputeSackKnightAttackDamage(
            SackKnightAttackBehavior behavior,
            SackKnightController knight,
            PlayerController companionOwner)
        {
            float damage;
            switch (knight.CurrentForm)
            {
                case SackKnightController.SackKnightPhase.PEASANT:
                case SackKnightController.SackKnightPhase.SQUIRE:
                    damage = behavior.SquireAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.HEDGE_KNIGHT:
                    damage = behavior.HedgeKnightAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.KNIGHT:
                    damage = behavior.KnightAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.KNIGHT_LIEUTENANT:
                    damage = behavior.KnightLieutenantAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.KNIGHT_COMMANDER:
                    damage = behavior.KnightCommanderAttackDamage / 3f;
                    break;
                case SackKnightController.SackKnightPhase.HOLY_KNIGHT:
                    damage = behavior.HolyKnightAttackDamage / 3f;
                    break;
                case SackKnightController.SackKnightPhase.MECHAJUNKAN:
                    damage = behavior.MechAttackDamage;
                    break;
                default:
                    damage = behavior.SquireAttackDamage;
                    break;
            }
            if (companionOwner != null && PassiveItem.IsFlagSetForCharacter(companionOwner, typeof(BattleStandardItem)))
            {
                damage *= BattleStandardItem.BattleStandardCompanionDamageMultiplier;
            }
            return damage;
        }

        private static void ClientSackKnightDoAttackPostfix(SackKnightAttackBehavior __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            AIActor aiActor = BehaviorBaseAiActorField != null
                ? BehaviorBaseAiActorField.GetValue(__instance) as AIActor : null;
            SackKnightController knight = SackKnightControllerField != null
                ? SackKnightControllerField.GetValue(__instance) as SackKnightController : null;
            if (aiActor == null || knight == null || aiActor.specRigidbody == null) return;
            PlayerController owner = aiActor.CompanionOwner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            SpeculativeRigidbody target = aiActor.TargetRigidbody;
            bool validTarget = target != null
                && target.enabled
                && target.CollideWithOthers
                && target.healthHaver != null
                && (target.aiActor == null || !target.aiActor.IsGone);
            float damage = ComputeSackKnightAttackDamage(__instance, knight, owner);
            if (!MasteryHiddenFloorRules.ShouldForwardClientSackKnightAttack(
                plugin.IsClient, plugin.sessionStarted, isLocal, validTarget, damage))
            {
                return;
            }
            if (__instance.PoisonEffectForTrashSynergy != null && cachedSackKnightPoisonEffect == null)
            {
                cachedSackKnightPoisonEffect = __instance.PoisonEffectForTrashSynergy;
            }
            if (knight.CurrentForm == SackKnightController.SackKnightPhase.KNIGHT_COMMANDER
                || knight.CurrentForm == SackKnightController.SackKnightPhase.HOLY_KNIGHT
                || knight.CurrentForm == SackKnightController.SackKnightPhase.ANGELIC_KNIGHT)
            {
                if (owner.CurrentRoom != null)
                {
                    plugin.QueueClientRoomReplicaDamage(
                        owner.CurrentRoom, aiActor.specRigidbody.UnitCenter, 2.5f, damage, CoreDamageTypes.None, false, null);
                }
                return;
            }
            int enemyId;
            EnemyState enemy;
            if (plugin.TryFindEnemy(target.healthHaver, out enemyId, out enemy) && enemy.floor == plugin.myFloor)
            {
                plugin.QueueEnemyHit(
                    enemyId,
                    enemy,
                    damage,
                    aiActor.specRigidbody.Velocity,
                    CoreDamageTypes.None,
                    DamageCategory.Normal,
                    false,
                    null,
                    false,
                    EnemyHitNativePlayerInstantEffect);
                if (owner.HasActiveBonusSynergy(CustomSynergyType.TRASHJUNKAN) && enemyId > 0)
                {
                    plugin.SendCustomEnvironmentTrapRequest(enemyId, target.UnitCenter, SackKnightPoisonTrapAction);
                }
            }
        }

        private static GameActorHealthEffect ResolveSackKnightPoisonEffect()
        {
            if (cachedSackKnightPoisonEffect != null) return cachedSackKnightPoisonEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem item = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (item != null && item.AppliesDamageOverTime && item.HealthModifierEffect != null)
                    {
                        cachedSackKnightPoisonEffect = item.HealthModifierEffect;
                        return cachedSackKnightPoisonEffect;
                    }
                }
            }
            return null;
        }

        private static bool ApplySackKnightPoisonTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSackKnightPoisonTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, SackKnightPoisonTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorHealthEffect poison = ResolveSackKnightPoisonEffect();
            if (poison != null)
            {
                int prevSlot = __instance.applyingHealthHitSlot;
                __instance.applyingHealthHitSlot = slot;
                try
                {
                    state.actor.ApplyEffect(poison);
                }
                finally
                {
                    __instance.applyingHealthHitSlot = prevSlot;
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientHammerOfDawnStartPostfix(HammerOfDawnController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.FireGoop != null && cachedHammerFireGoop == null) cachedHammerFireGoop = __instance.FireGoop;
            PlayerController owner = HammerOwnerField != null
                ? HammerOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            bool disposed = HammerHasDisposedField != null && (bool)HammerHasDisposedField.GetValue(__instance);
            float scale = HammerInputScaleField != null ? (float)HammerInputScaleField.GetValue(__instance) : 1f;
            float radius = __instance.DamageRadius * scale;
            if (!MasteryHiddenFloorRules.ShouldForwardClientHammerOfDawnDamage(
                plugin.IsClient, plugin.sessionStarted, isLocal, disposed, __instance.InitialDamage, radius))
            {
                return;
            }
            Vector2 pos = __instance.transform.position.XY();
            RoomHandler room = pos.GetAbsoluteRoom() ?? owner.CurrentRoom;
            if (room != null)
            {
                plugin.QueueClientRoomReplicaDamage(
                    room, pos, radius, __instance.InitialDamage, CoreDamageTypes.Fire, false, null);
            }
        }

        private static void ClientHammerOfDawnUpdatePostfix(HammerOfDawnController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.FireGoop != null && cachedHammerFireGoop == null) cachedHammerFireGoop = __instance.FireGoop;
            PlayerController owner = HammerOwnerField != null
                ? HammerOwnerField.GetValue(__instance) as PlayerController : null;
            Projectile proj = HammerProjectileField != null
                ? HammerProjectileField.GetValue(__instance) as Projectile : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && proj != null;
            bool disposed = HammerHasDisposedField != null && (bool)HammerHasDisposedField.GetValue(__instance);
            float scale = HammerInputScaleField != null ? (float)HammerInputScaleField.GetValue(__instance) : 1f;
            float radius = __instance.DamageRadius * scale;
            Vector2 pos = __instance.transform.position.XY();
            if (MasteryHiddenFloorRules.ShouldForwardClientHammerOfDawnDamage(
                plugin.IsClient, plugin.sessionStarted, isLocal, disposed, __instance.DamagePerSecond, radius))
            {
                RoomHandler room = pos.GetAbsoluteRoom() ?? owner.CurrentRoom;
                plugin.AccumulateAndFlushReplicaAuraDamage(
                    room,
                    pos,
                    radius,
                    __instance.DamagePerSecond * BraveTime.DeltaTime,
                    CoreDamageTypes.Fire,
                    ref plugin.clientHammerAuraFloor,
                    plugin.clientHammerPendingDamage,
                    plugin.clientHammerLastFlushAt);
            }
            float goopRadius = __instance.FireGoopRadius * scale;
            float now = Time.unscaledTime;
            float elapsed = now - plugin.clientHammerGoopLastSentAt;
            if (MasteryHiddenFloorRules.ShouldSendClientHammerOfDawnGoopRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                disposed,
                __instance.FireGoop != null,
                goopRadius,
                elapsed,
                0.15f))
            {
                plugin.clientHammerGoopLastSentAt = now;
                int encodedRadius = MasteryHiddenFloorRules.EncodeCompanionIgniteRadius(goopRadius);
                plugin.SendCustomEnvironmentTrapRequest(encodedRadius, pos, HammerOfDawnFireGoopTrapAction);
            }
        }

        private static GoopDefinition ResolveHammerFireGoopDefinition()
        {
            if (cachedHammerFireGoop != null) return cachedHammerFireGoop;
            HammerOfDawnController[] hammers = Resources.FindObjectsOfTypeAll<HammerOfDawnController>();
            for (int i = 0; i < hammers.Length; i++)
            {
                if (hammers[i] != null && hammers[i].FireGoop != null)
                {
                    cachedHammerFireGoop = hammers[i].FireGoop;
                    return cachedHammerFireGoop;
                }
            }
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int j = 0; j < PickupObjectDatabase.Instance.Objects.Count; j++)
                {
                    DirectionalAttackActiveItem d = PickupObjectDatabase.Instance.Objects[j] as DirectionalAttackActiveItem;
                    if (d != null && d.doesGoop && d.goopDefinition != null && d.goopDefinition.CanBeIgnited)
                    {
                        cachedHammerFireGoop = d.goopDefinition;
                        return cachedHammerFireGoop;
                    }
                }
            }
            return null;
        }

        private static bool ApplyHammerOfDawnGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsHammerOfDawnGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, HammerOfDawnFireGoopTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GoopDefinition fireGoop = ResolveHammerFireGoopDefinition();
            if (fireGoop != null)
            {
                float radius = MasteryHiddenFloorRules.DecodeClampedCompanionIgniteRadius(id);
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(fireGoop).AddGoopCircle(position, radius, -1, true));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientComplexTrailedSpawnsPrefix(ref Vector2 __1, out Vector2 __state)
        {
            __state = __1;
        }

        private static void ClientComplexTrailedSpawnsPostfix(
            ComplexProjectileModifier __instance,
            Projectile __0,
            ref Vector2 __1,
            Vector2 __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController owner = ComplexProjPlayerField != null
                ? ComplexProjPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && __0.Owner == primary;
            float moved = Vector2.Distance(__state, __1);
            if (!MasteryHiddenFloorRules.ShouldForwardClientComplexTrailDamage(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.TrailedObjectSpawnDistance,
                moved))
            {
                return;
            }
            RoomHandler room = owner.CurrentRoom ?? __1.GetAbsoluteRoom();
            if (room == null) return;
            Vector2 delta = __1 - __state;
            float step = __instance.TrailedObjectSpawnDistance;
            int count = Mathf.Min(16, Mathf.Max(1, Mathf.RoundToInt(moved / step)));
            Vector2 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.right;
            for (int i = 1; i <= count; i++)
            {
                Vector2 pt = __state + dir * (step * (float)i);
                plugin.QueueClientRoomReplicaDamage(
                    room, pt + new Vector2(-0.5f, -1f), 0.75f, 5f, CoreDamageTypes.None, false, null);
            }
        }

        private void TryCreditClientBloodthirstKill(PlayerController local, int enemyId)
        {
            if (local == null || enemyId <= 0 || clientBloodthirstFloor != myFloor) return;
            Bloodthirst bloodthirst = local.GetComponent<Bloodthirst>();
            float hitAt;
            if (bloodthirst == null || !clientBloodthirstHitAt.TryGetValue(enemyId, out hitAt)) return;
            clientBloodthirstHitAt.Remove(enemyId);
            if (!MasteryHiddenFloorRules.ShouldCreditClientBloodthirstKill(
                true, true, Time.unscaledTime - hitAt, 2.0f))
            {
                return;
            }
            if (BloodthirstKillsField == null || BloodthirstRequiredField == null) return;
            int kills = (int)BloodthirstKillsField.GetValue(bloodthirst) + 1;
            int required = (int)BloodthirstRequiredField.GetValue(bloodthirst);
            if (kills >= required)
            {
                kills = 0;
                if (local.healthHaver != null && local.healthHaver.GetCurrentHealthPercentage() < 1f)
                {
                    local.healthHaver.ApplyHealing(0.5f);
                    if (GameManager.HasInstance && GameManager.Instance.BloodthirstOptions != null)
                    {
                        BloodthirstSettings opts = GameManager.Instance.BloodthirstOptions;
                        required = Mathf.Min(opts.NumKillsRequiredCap, required + opts.NumKillsAddedPerHealthGained);
                    }
                    GameObject vfx = BraveResources.Load<GameObject>("Global VFX/VFX_Healing_Sparkles_001");
                    if (vfx != null) local.PlayEffectOnActor(vfx, Vector3.zero);
                    AkSoundEngine.PostEvent("Play_OBJ_med_kit_01", bloodthirst.gameObject);
                }
            }
            BloodthirstKillsField.SetValue(bloodthirst, kills);
            BloodthirstRequiredField.SetValue(bloodthirst, required);
        }

        private static void ClientBloodthirstPostMovementPostfix(Bloodthirst __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !GameManager.HasInstance) return;
            PlayerController owner = BloodthirstPlayerField != null
                ? BloodthirstPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            BloodthirstSettings opts = GameManager.Instance.BloodthirstOptions;
            float radius = opts != null ? opts.Radius : 0f;
            float dps = opts != null ? opts.DamagePerSecond : 0f;
            if (!MasteryHiddenFloorRules.ShouldForwardClientBloodthirstAura(
                plugin.IsClient,
                plugin.sessionStarted,
                owner != null && owner == primary && owner.CurrentRoom != null,
                owner != null && owner.IsGhost,
                owner != null && owner.IsStealthed,
                Dungeon.IsGenerating,
                BraveTime.DeltaTime,
                radius,
                dps))
            {
                return;
            }
            if (plugin.clientBloodthirstFloor != plugin.myFloor)
            {
                plugin.clientBloodthirstFloor = plugin.myFloor;
                plugin.clientBloodthirstPendingDamage.Clear();
                plugin.clientBloodthirstLastFlushAt.Clear();
                plugin.clientBloodthirstHitAt.Clear();
            }
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(owner.CurrentRoom, plugin.clientItemReplicaTargets);
            float sqrRadius = radius * radius;
            float frameDamage = dps * BraveTime.DeltaTime;
            float now = Time.unscaledTime;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || !actor.CanBeBloodthirsted || actor.IsGone
                    || actor.healthHaver == null || actor.healthHaver.IsDead)
                {
                    continue;
                }
                if ((actor.CenterPosition - owner.CenterPosition).sqrMagnitude >= sqrRadius) continue;
                int id;
                EnemyState enemy;
                if (!plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != plugin.myFloor) continue;
                float acc;
                if (!plugin.clientBloodthirstPendingDamage.TryGetValue(id, out acc)) acc = 0f;
                acc += frameDamage;
                float lastFlush;
                if (!plugin.clientBloodthirstLastFlushAt.TryGetValue(id, out lastFlush)) lastFlush = -999f;
                if (MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(acc, now - lastFlush, 1.0f, 0.2f, 0.05f))
                {
                    plugin.clientBloodthirstPendingDamage[id] = 0f;
                    plugin.clientBloodthirstLastFlushAt[id] = now;
                    plugin.clientBloodthirstHitAt[id] = now;
                    plugin.QueueEnemyHit(id, enemy, acc, Vector2.zero, CoreDamageTypes.None,
                        DamageCategory.Normal, false, null, false, EnemyHitNativePlayerInstantEffect);
                }
                else
                {
                    plugin.clientBloodthirstPendingDamage[id] = acc;
                }
            }
        }

        private static void ApplyHostFireEffectToActor(
            EtgMultiplayerPlugin plugin,
            AIActor actor,
            int slot,
            GameActorFireEffect fire)
        {
            if (plugin == null || actor == null || fire == null || !actor.IsNormalEnemy || actor.IsHarmlessEnemy) return;
            int prevSlot = plugin.applyingEffectAttributionSlot;
            plugin.applyingEffectAttributionSlot = slot;
            try
            {
                actor.ApplyEffect(fire);
            }
            finally
            {
                plugin.applyingEffectAttributionSlot = prevSlot;
            }
        }

        private static GameActorFireEffect ResolveStandardFireEffect()
        {
            if (cachedCompanionIgniteFireEffect != null) return cachedCompanionIgniteFireEffect;
            return ResolveCompanionIgniteFireEffect();
        }

        private static void ClientTrailZoneOnSpawnedPostfix(ProjectileTrailDamageZone __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.FireEffect != null && cachedCompanionIgniteFireEffect == null)
            {
                cachedCompanionIgniteFireEffect = __instance.FireEffect;
            }
            if (!MasteryHiddenFloorRules.ShouldSyncClientTrailZone(
                plugin.IsClient, plugin.sessionStarted, __instance.damageToDeal, __instance.AppliesFire))
            {
                return;
            }
            plugin.StartCoroutine(plugin.ClientTrailZoneSyncRoutine(__instance, plugin.myFloor));
        }

        private System.Collections.IEnumerator ClientTrailZoneSyncRoutine(ProjectileTrailDamageZone zone, int startFloor)
        {
            if (zone == null) yield break;
            float elapsed = 0f;
            while (elapsed < zone.delayTime)
            {
                if (!IsClient || !sessionStarted || myFloor != startFloor || zone == null) yield break;
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (!IsClient || !sessionStarted || myFloor != startFloor || zone == null) yield break;
            if (!MasteryHiddenFloorRules.ShouldSyncClientTrailZone(
                IsClient, sessionStarted, zone.damageToDeal, zone.AppliesFire))
            {
                yield break;
            }
            SpeculativeRigidbody srb = zone.GetComponent<SpeculativeRigidbody>();
            if (srb == null || !PhysicsEngine.HasInstance) yield break;
            List<SpeculativeRigidbody> overlaps = PhysicsEngine.Instance.GetOverlappingRigidbodies(srb);
            if (overlaps == null) yield break;
            for (int i = 0; i < overlaps.Count; i++)
            {
                SpeculativeRigidbody other = overlaps[i];
                if (other == null) continue;
                AIActor actor = other.aiActor ?? other.GetComponent<AIActor>();
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                int id;
                EnemyState enemy;
                if (!TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != myFloor) continue;
                if (zone.damageToDeal > 0f)
                {
                    QueueEnemyHit(id, enemy, zone.damageToDeal, Vector2.zero, CoreDamageTypes.Fire,
                        DamageCategory.Normal, false, null, false, EnemyHitNativePlayerInstantEffect);
                }
                if (zone.AppliesFire && zone.FireEffect != null && id > 0)
                {
                    SendCustomEnvironmentTrapRequest(id, actor.CenterPosition, TrailZoneFireTrapAction);
                }
            }
        }

        private static bool ApplyTrailZoneFireTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsTrailZoneFireTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, TrailZoneFireTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            ApplyHostFireEffectToActor(__instance, state.actor, slot, ResolveStandardFireEffect());
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientBoomerangStunPostfix(BoomerangProjectile __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __0.OtherRigidbody == null) return;
            AIActor actor = __0.OtherRigidbody.aiActor;
            if (actor == null || actor.healthHaver == null || actor.behaviorSpeculator == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            PlayerController thrower = BoomerangThrowerField != null
                ? BoomerangThrowerField.GetValue(__instance) as PlayerController : null;
            bool isLocal = primary != null && (__instance.Owner == primary || thrower == primary);
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientBoomerangStunRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, enemyId, __instance.StunDuration))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackEnemyIdAndDurationTenths(enemyId, __instance.StunDuration);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(packed, actor.CenterPosition, BoomerangStunTrapAction);
            }
        }

        private static bool ApplyBoomerangStunTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBoomerangStunTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BoomerangStunTrapAction, id))
            {
                return true;
            }
            int enemyId;
            float duration;
            Peer remote;
            EnemyState state;
            if (!MasteryHiddenFloorRules.TryUnpackEnemyIdAndDurationTenths(id, out enemyId, out duration)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(enemyId, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || state.actor.behaviorSpeculator == null
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (state.actor.behaviorSpeculator.IsStunned)
            {
                state.actor.behaviorSpeculator.UpdateStun(duration);
            }
            else
            {
                state.actor.behaviorSpeculator.Stun(duration);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientHeatRingTriggerPostfix(
            float __0,
            float __1,
            GameActorFireEffect __2,
            tk2dBaseSprite __3)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (__2 != null && cachedCompanionIgniteFireEffect == null) cachedCompanionIgniteFireEffect = __2;
            if (!MasteryHiddenFloorRules.ShouldSendClientHeatRingRequest(
                plugin.IsClient, plugin.sessionStarted, __2 != null && __3 != null, __0, __1))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackRadiusAndDurationTenths(__0, __1);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(packed, __3.WorldCenter, HeatRingIgniteTrapAction);
            }
        }

        private static void ClientTempRadialIgniterStartPostfix(TemporaryRadialIgniter __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.igniteEffect != null && cachedCompanionIgniteFireEffect == null)
            {
                cachedCompanionIgniteFireEffect = __instance.igniteEffect;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientHeatRingRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance.igniteEffect != null,
                __instance.Radius,
                __instance.Lifespan))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackRadiusAndDurationTenths(__instance.Radius, __instance.Lifespan);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    packed, __instance.transform.position.XY(), HeatRingIgniteTrapAction);
            }
        }

        private static bool ApplyHeatRingIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsHeatRingIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, HeatRingIgniteTrapAction, id))
            {
                return true;
            }
            float radius;
            float duration;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (!MasteryHiddenFloorRules.TryUnpackRadiusAndDurationTenths(id, out radius, out duration)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorFireEffect fire = ResolveStandardFireEffect();
            if (fire != null)
            {
                __instance.StartCoroutine(
                    __instance.HostHeatRingIgniteRoutine(__instance.hostFloorCounter, slot, position, radius, duration, fire));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostHeatRingIgniteRoutine(
            int startFloor,
            int slot,
            Vector2 center,
            float radius,
            float duration,
            GameActorFireEffect fire)
        {
            float elapsed = 0f;
            while (elapsed < duration && !IsClient && hosting && sessionStarted
                && hostFloorCounter == startFloor && fire != null)
            {
                elapsed += BraveTime.DeltaTime;
                RoomHandler room = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                    && GameManager.Instance.Dungeon.data != null
                    ? GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                        center.ToIntVector2(VectorConversions.Floor))
                    : null;
                if (room != null)
                {
                    room.ApplyActionToNearbyEnemies(center, radius, delegate(AIActor actor, float dist)
                    {
                        if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone)
                        {
                            ApplyHostFireEffectToActor(this, actor, slot, fire);
                        }
                    });
                }
                yield return null;
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static bool ClientSpawnOnReloadPrefix(
            SpawnObjectOnReloadPressed __instance,
            ref System.Collections.IEnumerator __result)
        {
            if (ClientItemAuthorityPrefix() || __instance == null) return true;
            Gun gun = __instance.GetComponent<Gun>();
            if (gun != null && gun.PickupObjectId == 550) return true;
            GameObject spawnObject = __instance.SpawnObject;
            if (spawnObject == null || spawnObject.GetComponent<Projectile>() != null) return true;
            bool isGoopOrManaged = (gun != null && gun.PickupObjectId == 196)
                || spawnObject.GetComponent<GoopDoer>() != null
                || spawnObject.GetComponent<DeadlyDeadlyGoopManager>() != null
                || spawnObject.GetComponent<GoopPlaceable>() != null
                || spawnObject.GetComponent<TemporaryRadialIgniter>() != null;
            if (!isGoopOrManaged) return true;
            __result = EmptyItemRoutine();
            return false;
        }

        private static void ClientSpawnOnReloadDoSpawnPostfix(
            SpawnObjectOnReloadPressed __instance,
            PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null)
            {
                return;
            }
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__0 != primary) return;
            plugin.StartCoroutine(plugin.ClientSpawnOnReloadIgniteRoutine(__instance, primary, plugin.myFloor));
        }

        private System.Collections.IEnumerator ClientSpawnOnReloadIgniteRoutine(
            SpawnObjectOnReloadPressed trigger,
            PlayerController owner,
            int startFloor)
        {
            if (trigger == null) yield break;
            float wait = trigger.DelayTime;
            if (wait > 0f)
            {
                float ela = 0f;
                while (ela < wait)
                {
                    if (!IsClient || !sessionStarted || myFloor != startFloor || trigger == null) yield break;
                    ela += BraveTime.DeltaTime;
                    yield return null;
                }
            }
            if (!IsClient || !sessionStarted || myFloor != startFloor || trigger == null || owner == null) yield break;
            Gun gun = SpawnOnReloadGunField != null ? SpawnOnReloadGunField.GetValue(trigger) as Gun : null;
            if (gun == null || gun.barrelOffset == null) yield break;
            Vector2 p1 = gun.barrelOffset.position.XY();
            Vector2 delta = (gun.barrelOffset.rotation * Vector3.right * 2.5f).XY();
            float deg = BraveMathCollege.Atan2Degrees(delta);
            int packed = MasteryHiddenFloorRules.PackGoopLineParams(
                MasteryHiddenFloorRules.GoopLineModeIgnite, deg, 2.5f, 2f);
            if (packed > 0)
            {
                SendCustomEnvironmentTrapRequest(packed, p1, GoopLineInteractTrapAction);
            }
        }

        private void SendClientBeamGoopLine(int mode, Vector2 p1, Vector2 p2, float radius)
        {
            Vector2 delta = p2 - p1;
            float len = delta.magnitude;
            if (len <= 0.05f || radius <= 0f) return;
            float deg = BraveMathCollege.Atan2Degrees(delta);
            int packed = MasteryHiddenFloorRules.PackGoopLineParams(mode, deg, len, radius);
            if (packed > 0) SendCustomEnvironmentTrapRequest(packed, p1, GoopLineInteractTrapAction);
        }

        private static void ClientBasicBeamGoopPostfix(BasicBeamController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __instance.projectile == null) return;
            PlayerController owner = __instance.Owner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            CoreDamageTypes dt = __instance.projectile.damageTypes;
            bool isIce = (dt & CoreDamageTypes.Ice) != 0;
            bool isFire = (dt & CoreDamageTypes.Fire) != 0;
            bool isElec = (dt & CoreDamageTypes.Electric) != 0;
            if (!isIce && !isFire && !isElec) return;
            if (plugin.clientBeamGoopFloor != plugin.myFloor)
            {
                plugin.clientBeamGoopFloor = plugin.myFloor;
                plugin.clientBeamGoopLastSentAt.Clear();
            }
            int beamKey = __instance.GetInstanceID();
            float now = Time.unscaledTime;
            float lastSent;
            if (!plugin.clientBeamGoopLastSentAt.TryGetValue(beamKey, out lastSent)) lastSent = -999f;
            if (!MasteryHiddenFloorRules.ShouldSendClientGoopLineRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, 1f, 1f, now - lastSent, 0.15f))
            {
                return;
            }
            LinkedList<BasicBeamController.BeamBone> rawBones = __instance.m_bones;
            if (rawBones == null || rawBones.Count == 0) return;
            List<Vector2> pts = plugin.clientBeamGoopScratchBones;
            pts.Clear();
            for (LinkedListNode<BasicBeamController.BeamBone> node = rawBones.First; node != null; node = node.Next)
            {
                BasicBeamController.BeamBone bone = node.Value;
                if (bone == null) continue;
                pts.Add(__instance.GetBonePosition(bone));
            }
            if (pts.Count == 0) return;
            plugin.clientBeamGoopLastSentAt[beamKey] = now;
            if (pts.Count <= 2)
            {
                if (isIce && __instance.boneType == BasicBeamController.BeamBoneType.Straight)
                {
                    float dist = __instance.ApproximateDistance;
                    if (dist > 0.05f)
                    {
                        Vector2 p2 = pts[0] + BraveMathCollege.DegreesToVector(__instance.transform.eulerAngles.z).normalized * dist;
                        plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeFreeze, pts[0], p2, 1f);
                    }
                }
                return;
            }
            int maxSegments = 4;
            int step = Mathf.Max(1, (pts.Count - 1 + maxSegments - 1) / maxSegments);
            for (int i = 0; i < pts.Count - 1; i += step)
            {
                int nextIdx = Mathf.Min(pts.Count - 1, i + step);
                Vector2 a = pts[i];
                Vector2 b = pts[nextIdx];
                if (isIce) plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeFreeze, a, b, 1f);
                if (isFire) plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeIgnite, a, b, 1f);
                if (isElec) plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeElectrify, a, b, 1f);
            }
        }

        private static bool ApplyGoopLineInteractTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsGoopLineInteractTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, GoopLineInteractTrapAction, id))
            {
                return true;
            }
            int mode;
            float deg;
            float length;
            float radius;
            Peer remote;
            if (!MasteryHiddenFloorRules.TryUnpackGoopLineParams(id, out mode, out deg, out length, out radius)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            Vector2 p2 = position + BraveMathCollege.DegreesToVector(deg) * length;
            if (mode == MasteryHiddenFloorRules.GoopLineModeIgnite)
            {
                DeadlyDeadlyGoopManager.IgniteGoopsLine(position, p2, radius);
            }
            else if (mode == MasteryHiddenFloorRules.GoopLineModeFreeze)
            {
                DeadlyDeadlyGoopManager.FreezeGoopsLine(position, p2, radius);
            }
            else
            {
                DeadlyDeadlyGoopManager.ElectrifyGoopsLine(position, p2, radius);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientGunGoopReloadClearPrefix(Gun __instance, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = __instance.CurrentOwner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            __state = MasteryHiddenFloorRules.ShouldSendClientGoopReloadClearRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                owner != null && owner == primary,
                __instance.GoopReloadsFree,
                owner != null && owner.CurrentGoop != null,
                __instance.IsReloading,
                __instance.reloadTime,
                __instance.IsHeroSword && !__instance.HeroSwordDoesntBlank);
        }

        private static void ClientGunGoopReloadClearPostfix(Gun __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__state || plugin == null || __instance == null) return;
            GameActor owner = __instance.CurrentOwner;
            if (owner != null)
            {
                plugin.SendCustomEnvironmentTrapRequest(20, owner.CenterPosition, ClearGoopCircleTrapAction);
            }
        }

        private static bool ApplyClearGoopCircleTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsClearGoopCircleTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ClearGoopCircleTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float radius = Mathf.Clamp(id / 10f, 0.5f, 8.0f);
            DeadlyDeadlyGoopManager.DelayedClearGoopsInRadius(position, radius);
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static readonly MethodInfo CheeseWheelPreCollisionMethod = AccessTools.Method(
            typeof(CheeseWheelItem), "HandlePrerigidbodyCollision",
            new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider), typeof(SpeculativeRigidbody), typeof(PixelCollider) });
        private static readonly MethodInfo CheeseWheelCollisionMethod = AccessTools.Method(
            typeof(CheeseWheelItem), "HandleRigidbodyCollision",
            new Type[] { typeof(CollisionData) });
        private readonly List<CheeseWheelItem> cheeseCleanupScratch = new List<CheeseWheelItem>();

        private static bool IsActorEligibleForCheeseEat(AIActor actor, bool isPredictedEaten)
        {
            if (actor == null) return false;
            HealthHaver hh = actor.healthHaver;
            return MasteryHiddenFloorRules.CanCheeseWheelEatEnemy(
                actor.IsNormalEnemy,
                hh != null,
                hh != null && hh.IsDead,
                actor.IsGone,
                hh != null && hh.IsVulnerable,
                hh != null && hh.CanCurrentlyBeKilled,
                actor.IsHarmlessEnemy,
                hh != null && hh.IsBoss,
                hh != null && hh.IsSubboss,
                actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL,
                actor.CompanionOwner != null,
                actor.GetComponent<CompanionController>() != null,
                actor.CanTargetPlayers,
                isPredictedEaten);
        }

        private void ForceCleanupSingleCheeseWheel(PlayerController user, CheeseWheelItem item)
        {
            if (item != null)
            {
                bool wasTracked = activeItemLocalCheeses.ContainsKey(item);
                if (!item.IsCurrentlyActive && !wasTracked) return;
                SendCheeseWheelLeaseEnd(item);
                item.IsCurrentlyActive = false;
                if (user != null && user.specRigidbody != null)
                {
                    if (CheeseWheelPreCollisionMethod != null)
                    {
                        SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate preDel =
                            (SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate)Delegate.CreateDelegate(
                                typeof(SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate),
                                item, CheeseWheelPreCollisionMethod, false);
                        if (preDel != null)
                        {
                            user.specRigidbody.OnPreRigidbodyCollision = (SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate)
                                Delegate.Remove(user.specRigidbody.OnPreRigidbodyCollision, preDel);
                        }
                    }
                    if (CheeseWheelCollisionMethod != null)
                    {
                        SpeculativeRigidbody.OnRigidbodyCollisionDelegate colDel =
                            (SpeculativeRigidbody.OnRigidbodyCollisionDelegate)Delegate.CreateDelegate(
                                typeof(SpeculativeRigidbody.OnRigidbodyCollisionDelegate),
                                item, CheeseWheelCollisionMethod, false);
                        if (colDel != null)
                        {
                            user.specRigidbody.OnRigidbodyCollision = (SpeculativeRigidbody.OnRigidbodyCollisionDelegate)
                                Delegate.Remove(user.specRigidbody.OnRigidbodyCollision, colDel);
                        }
                    }
                }
            }
            if (user != null)
            {
                user.SetIsFlying(false, "pacman", false);
                if (user.healthHaver != null) user.healthHaver.IsVulnerable = true;
                user.IsVisible = true;
            }
            if (cheeseSource != null && (user == null || cheeseOwner == null || ReferenceEquals(cheeseOwner, user)))
            {
                GameObject src = cheeseSource;
                if (SpawnManager.HasInstance && SpawnManager.Instance != null) SpawnManager.Despawn(src);
                else UnityEngine.Object.Destroy(src);
                EndPlayerCheeseSource();
            }
        }

        private void ForceCleanupCheeseWheel(PlayerController user, CheeseWheelItem item)
        {
            if (user == null && GameManager.HasInstance && GameManager.Instance != null)
            {
                user = GameManager.Instance.PrimaryPlayer;
            }
            if (item != null)
            {
                ForceCleanupSingleCheeseWheel(user, item);
            }
            else
            {
                cheeseCleanupScratch.Clear();
                foreach (CheeseWheelItem tracked in activeItemLocalCheeses.Keys)
                {
                    if (tracked != null) cheeseCleanupScratch.Add(tracked);
                }
                if (user != null && user.activeItems != null)
                {
                    for (int i = 0; i < user.activeItems.Count; i++)
                    {
                        CheeseWheelItem cw = user.activeItems[i] as CheeseWheelItem;
                        if (cw != null && cw.IsCurrentlyActive && !cheeseCleanupScratch.Contains(cw))
                        {
                            cheeseCleanupScratch.Add(cw);
                        }
                    }
                }
                for (int i = 0; i < cheeseCleanupScratch.Count; i++)
                {
                    ForceCleanupSingleCheeseWheel(user, cheeseCleanupScratch[i]);
                }
                if (cheeseCleanupScratch.Count == 0 && cheeseSource != null)
                {
                    ForceCleanupSingleCheeseWheel(user, null);
                }
                cheeseCleanupScratch.Clear();
            }
            RefreshReplicaContactGateNow(true);
        }

        private static bool ClientCheeseWheelDoEffectPrefix(CheeseWheelItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null)
            {
                return true;
            }
            PlayerController owner = plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != __0 || !plugin.IsManagedActiveProfile(__instance, ActiveProfileCheeseWheel))
            {
                return true;
            }
            if (!__instance.IsCurrentlyActive)
            {
                if (plugin.activeItemLocalCheeses.ContainsKey(__instance))
                {
                    plugin.SendCheeseWheelLeaseEnd(__instance);
                }
                uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileCheeseWheel, __0.CenterPosition, false);
                if (ordinal != 0) plugin.activeItemLocalCheeses[__instance] = ordinal;
            }
            return true;
        }

        private static void ClientCheeseWheelDoEffectPostfix(CheeseWheelItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null)
            {
                return;
            }
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (__0 == primary)
            {
                plugin.RefreshReplicaContactGateNow(true);
            }
        }

        private static bool ClientCheeseWheelOnPreDropPrefix(CheeseWheelItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && __instance != null)
            {
                plugin.ForceCleanupCheeseWheel(__0, __instance);
            }
            return true;
        }

        private static bool ClientCheeseWheelOnDestroyPrefix(PlayerItem __instance)
        {
            CheeseWheelItem cw = __instance as CheeseWheelItem;
            if (cw == null) return true;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient)
            {
                plugin.ForceCleanupCheeseWheel(null, cw);
            }
            return true;
        }

        private static bool ClientCheeseWheelPreCollisionPrefix(CheeseWheelItem __instance, SpeculativeRigidbody __0,
            SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __0 == null || __2 == null)
            {
                return true;
            }
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __0.gameActor != primary) return true;

            AIActor actor = __2.aiActor;
            if (actor != null)
            {
                HealthHaver hh = actor.healthHaver;
                EnemyState enemy = null;
                int enemyId = 0;
                if (hh != null) plugin.TryFindEnemy(hh, out enemyId, out enemy);
                if (actor.IsGone || (hh != null && hh.IsDead) || (enemy != null && enemy.predictedEaten))
                {
                    PhysicsEngine.SkipCollision = true;
                    return false;
                }
                bool isBossOrWall = actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL
                    || (hh != null && hh.IsBoss);
                if (!isBossOrWall
                    && (actor.CompanionOwner != null || !actor.CanTargetPlayers || actor.IsHarmlessEnemy
                        || actor.GetComponent<CompanionController>() != null))
                {
                    PhysicsEngine.SkipCollision = true;
                    return false;
                }
                return true;
            }

            if (__2.healthHaver != null && __2.healthHaver.IsDead)
            {
                PhysicsEngine.SkipCollision = true;
                return false;
            }
            return true;
        }

        private static bool ClientCheeseWheelCollisionPrefix(CheeseWheelItem __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __0 == null || __0.MyRigidbody == null || __0.OtherRigidbody == null)
            {
                return true;
            }
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __0.MyRigidbody.gameActor != primary) return true;

            AIActor actor = __0.OtherRigidbody.aiActor != null
                ? __0.OtherRigidbody.aiActor
                : __0.OtherRigidbody.GetComponent<AIActor>();
            if (actor != null)
            {
                HealthHaver hh = actor.healthHaver;
                if (hh == null || !actor.IsNormalEnemy || hh.IsDead || actor.IsGone || !hh.IsVulnerable)
                {
                    return false;
                }
                int enemyId;
                EnemyState enemy;
                if (!plugin.TryFindEnemy(hh, out enemyId, out enemy) || enemy.floor != plugin.myFloor
                    || !MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(
                        plugin.IsClient, plugin.sessionStarted, true, enemyId))
                {
                    return false;
                }
                if (actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL || hh.IsBoss)
                {
                    plugin.QueueEnemyHit(
                        enemyId,
                        enemy,
                        __instance.BossContactDamage,
                        __0.Normal * -1f,
                        CoreDamageTypes.None,
                        DamageCategory.Normal,
                        false,
                        null,
                        false,
                        EnemyHitNativePlayerInstantEffect);
                    if (__0.MyRigidbody.knockbackDoer != null)
                    {
                        if (actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL)
                            __0.MyRigidbody.knockbackDoer.ApplyKnockback(Vector2.down, 80f);
                        else
                            __0.MyRigidbody.knockbackDoer.ApplyKnockback(__0.Normal, 40f);
                    }
                    __0.MyRigidbody.RegisterTemporaryCollisionException(__0.OtherRigidbody, 0.5f);
                    return false;
                }
                if (!IsActorEligibleForCheeseEat(actor, enemy.predictedEaten))
                {
                    __0.MyRigidbody.RegisterTemporaryCollisionException(__0.OtherRigidbody, 0.5f);
                    return false;
                }
                __0.MyRigidbody.RegisterTemporaryCollisionException(__0.OtherRigidbody, 0.5f);
                if (plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, CheeseWheelEatEnemyTrapAction))
                {
                    enemy.predictedEaten = true;
                    plugin.TrySpawnCheeseSuckVisual(actor, __0.MyRigidbody);
                }
                return false;
            }

            MajorBreakable mb = __0.OtherRigidbody.majorBreakable != null
                ? __0.OtherRigidbody.majorBreakable
                : __0.OtherRigidbody.GetComponent<MajorBreakable>();
            BodyPartController bp = __0.OtherRigidbody.GetComponent<BodyPartController>();
            if (mb != null && bp != null)
            {
                Vector2 normalized = (__0.MyRigidbody.UnitCenter - __0.OtherRigidbody.UnitCenter).normalized;
                if (mb.healthHaver != null)
                {
                    int partEnemyId;
                    EnemyState partEnemy;
                    if (plugin.TryFindEnemy(mb.healthHaver, out partEnemyId, out partEnemy)
                        && partEnemy.floor == plugin.myFloor
                        && MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(
                            plugin.IsClient, plugin.sessionStarted, true, partEnemyId))
                    {
                        plugin.QueueEnemyHit(
                            partEnemyId,
                            partEnemy,
                            __instance.BossContactDamage / 2f,
                            normalized * -1f,
                            CoreDamageTypes.None,
                            DamageCategory.Normal,
                            false,
                            null,
                            false,
                            EnemyHitNativePlayerInstantEffect);
                    }
                    plugin.SendEnvironmentRequest(mb, EnvironmentMajor,
                        __instance.BossContactDamage / 2f, normalized * -1f, false, false, false);
                    if (__0.MyRigidbody.knockbackDoer != null)
                    {
                        __0.MyRigidbody.knockbackDoer.ApplyKnockback(normalized, 40f);
                    }
                    __0.MyRigidbody.RegisterTemporaryCollisionException(__0.OtherRigidbody, 0.5f);
                    return false;
                }
                return true;
            }
            return true;
        }

        private void TryExecuteHostCheeseEat(int id, int slot, uint txn, PeerHandle source, bool allowPendingGrace)
        {
            Peer remote;
            EnemyState state;
            if (IsCoopDown(slot) || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != hostFloorCounter
                || !enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != hostFloorCounter || state.actor == null
                || cheeseConsumedEnemies.Contains(id)
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckUnknown);
                return;
            }
            if (!IsActorEligibleForCheeseEat(state.actor, false))
            {
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckUnknown);
                return;
            }
            if (!HasActiveHostCheeseLease(slot))
            {
                if (allowPendingGrace && TryEnqueuePendingCheeseEat(slot, id, txn, source))
                {
                    return;
                }
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckUnknown);
                return;
            }
            cheeseConsumedEnemies.Add(id);
            int prevSlot = applyingEffectAttributionSlot;
            applyingEffectAttributionSlot = slot;
            try
            {
                KeyBulletManController keyMan = state.actor.GetComponent<KeyBulletManController>();
                if (keyMan != null) keyMan.ForceHandleRewards();
                bool playAudio = (Time.unscaledTime - hostCheeseLastEatAudioAt) >= CheeseEatAudioMinInterval;
                if (playAudio) hostCheeseLastEatAudioAt = Time.unscaledTime;
                state.actor.EraseFromExistenceWithRewards(!playAudio);
            }
            finally
            {
                applyingEffectAttributionSlot = prevSlot;
            }
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckApplied);
        }

        private static bool ApplyCheeseWheelEatEnemyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsCheeseWheelEatEnemyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, CheeseWheelEatEnemyTrapAction, id))
            {
                return true;
            }
            __instance.TryExecuteHostCheeseEat(id, slot, txn, source, true);
            return false;
        }

        private static bool ClientKthuliberSoulCollisionPrefix(
            KthuliberProjectileController __instance,
            SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __2 == null) return true;
            PlayerController collector = __2.GetComponent<PlayerController>();
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            SpeculativeRigidbody soulSrb = KthuliberSoulEnemyField != null
                ? KthuliberSoulEnemyField.GetValue(__instance) as SpeculativeRigidbody : null;
            if (!MasteryHiddenFloorRules.ShouldForwardClientKthuliberSoulDamage(
                plugin.IsClient, plugin.sessionStarted, primary != null && collector == primary, soulSrb != null))
            {
                return true;
            }
            HealthHaver hh = soulSrb.GetComponent<HealthHaver>();
            if (hh != null)
            {
                int soulEnemyId;
                EnemyState soulEnemy;
                if (plugin.TryFindEnemy(hh, out soulEnemyId, out soulEnemy) && soulEnemy.floor == plugin.myFloor)
                {
                    if (!hh.IsBoss)
                    {
                        plugin.QueueEnemyHit(
                            soulEnemyId, soulEnemy, hh.GetMaxHealth(), Vector2.zero,
                            CoreDamageTypes.Void, DamageCategory.Unstoppable, true, null, false,
                            EnemyHitNativePlayerInstantEffect);
                    }
                    else
                    {
                        plugin.QueueEnemyHit(
                            soulEnemyId, soulEnemy, __instance.BossDamage, Vector2.zero,
                            CoreDamageTypes.Void, DamageCategory.Unstoppable, false, null, true,
                            EnemyHitNativePlayerInstantEffect);
                    }
                }
            }
            if (collector.CurrentRoom != null && __instance.DamageToRoom > 0f)
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(collector.CurrentRoom, plugin.clientItemReplicaTargets);
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor actor = targets[i];
                    if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                    int roomEnemyId;
                    EnemyState roomEnemy;
                    if (!plugin.TryFindEnemy(actor.healthHaver, out roomEnemyId, out roomEnemy)
                        || roomEnemy.floor != plugin.myFloor)
                    {
                        continue;
                    }
                    plugin.QueueEnemyHit(
                        roomEnemyId, roomEnemy, __instance.DamageToRoom, Vector2.zero,
                        CoreDamageTypes.Void, DamageCategory.Unstoppable, false, null, false,
                        EnemyHitNativePlayerInstantEffect);
                }
            }
            return true;
        }

        private static bool ClientMicroCuccoUpdatePrefix(MicroCuccoController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController owner = MicroCuccoOwnerField != null
                ? MicroCuccoOwnerField.GetValue(__instance) as PlayerController : null;
            AIActor target = MicroCuccoTargetField != null
                ? MicroCuccoTargetField.GetValue(__instance) as AIActor : null;
            if (target == null || target.healthHaver == null || target.healthHaver.IsDead || __instance.sprite == null)
            {
                return true;
            }
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            float dist = (target.CenterPosition - __instance.sprite.WorldCenter).magnitude;
            float mult = (PassiveItem.IsFlagSetAtAll(typeof(BattleStandardItem))
                && owner != null && owner.CurrentGun != null && owner.CurrentGun.IsLuteCompanionBuff)
                ? BattleStandardItem.BattleStandardCompanionDamageMultiplier : 1f;
            float dmg = mult * __instance.Damage;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(target.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (MasteryHiddenFloorRules.ShouldForwardClientMicroCuccoDamage(
                plugin.IsClient, plugin.sessionStarted, owner != null && owner == primary, enemyId, dist, dmg))
            {
                plugin.QueueEnemyHit(
                    enemyId, enemy, dmg, Vector2.zero, CoreDamageTypes.None, DamageCategory.Normal,
                    false, null, false, EnemyHitNativePlayerInstantEffect);
            }
            return true;
        }

        private static void ClientBonusSpecificDamagePostfix(
            BonusDamageToSpecificEnemies __instance,
            Projectile __0,
            SpeculativeRigidbody __1,
            bool __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __1 == null || __1.aiActor == null
                || __1.aiActor.healthHaver == null)
            {
                return;
            }
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = primary != null && __0.Owner == primary;
            bool guidMatched = __instance.enemyGuids != null
                && Array.IndexOf(__instance.enemyGuids, __1.aiActor.EnemyGuid) != -1;
            float bonus = __0.ModifiedDamage * __instance.damageFraction;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(__1.aiActor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (MasteryHiddenFloorRules.ShouldForwardClientBonusSpecificDamage(
                plugin.IsClient, plugin.sessionStarted, isLocal, __2, guidMatched, enemyId, bonus))
            {
                plugin.QueueEnemyHit(
                    enemyId, enemy, bonus, Vector2.zero, CoreDamageTypes.None, DamageCategory.Normal,
                    false, null, false, EnemyHitNativePlayerInstantEffect);
            }
        }

        private static void ClientAppliesGoopDoerPostfix(
            AppliesGoopDoerModifier __instance,
            Projectile __0,
            SpeculativeRigidbody __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __1 == null) return;
            AIActor actor = __1.aiActor ?? __1.GetComponent<AIActor>();
            if (actor == null || actor.healthHaver == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = primary != null && __0.Owner == primary;
            bool synergyOk = !__instance.IsSynergyContingent
                || (__0.PossibleSourceGun != null && __0.PossibleSourceGun.CurrentOwner == primary
                    && primary != null && primary.HasActiveBonusSynergy(__instance.SynergyToCheck));
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientAppliesGoopDoerRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.goopDefinitionToUse != null,
                synergyOk,
                enemyId))
            {
                return;
            }
            if (plugin.clientGoopDoerFloor != plugin.myFloor)
            {
                plugin.clientGoopDoerFloor = plugin.myFloor;
                plugin.clientGoopDoerSentEnemies.Clear();
            }
            Gun gun = __0.PossibleSourceGun;
            int wire = gun != null ? plugin.EnvironmentWirePickupId(gun.PickupObjectId) : -1;
            if ((gun != null && wire < 0) || !plugin.clientGoopDoerSentEnemies.Add(enemyId)) return;
            plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, AppliesGoopDoerTrapAction, wire);
        }

        private static AppliesGoopDoerModifier FindGoopDoerInModule(ProjectileModule mod)
        {
            if (mod == null || mod.projectiles == null) return null;
            for (int i = 0; i < mod.projectiles.Count; i++)
            {
                Projectile proj = mod.projectiles[i];
                if (proj == null) continue;
                AppliesGoopDoerModifier m = proj.GetComponent<AppliesGoopDoerModifier>();
                if (m != null && m.goopDefinitionToUse != null) return m;
            }
            return null;
        }

        private AppliesGoopDoerModifier ResolveAppliesGoopDoerModifier(int sourceWire)
        {
            if (sourceWire != -1)
            {
                Gun gun = EnvironmentPickupPrefab(sourceWire) as Gun;
                if (gun == null) return null;
                AppliesGoopDoerModifier fromDefault = FindGoopDoerInModule(gun.DefaultModule);
                if (fromDefault != null) return fromDefault;
                if (gun.Volley != null && gun.Volley.projectiles != null)
                {
                    for (int i = 0; i < gun.Volley.projectiles.Count; i++)
                    {
                        AppliesGoopDoerModifier fromVolley = FindGoopDoerInModule(gun.Volley.projectiles[i]);
                        if (fromVolley != null) return fromVolley;
                    }
                }
                return null;
            }
            // With no source gun the native synergy gate cannot pass.
            // Its legacy fallback is meaningful only if every usable effect is the same.
            AppliesGoopDoerModifier unique = null;
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            foreach (AppliesGoopDoerModifier m in HiddenFloorSceneCache.Shared.LoadedGoopCatalog(dungeon, hostFloorCounter, Time.unscaledTime))
            {
                if (m == null || m.IsSynergyContingent || m.goopDefinitionToUse == null) continue;
                if (unique != null && (m.goopDefinitionToUse != unique.goopDefinitionToUse || m.goopRadius != unique.goopRadius)) return null;
                unique = m;
            }
            return unique;
        }

        private static bool ApplyAppliesGoopDoerTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsAppliesGoopDoerTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, AppliesGoopDoerTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            AppliesGoopDoerModifier mod = __instance.ResolveAppliesGoopDoerModifier(BitConverter.ToInt32(packet, 32));
            if (mod == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            EnemyState state;
            if (__instance.enemyStates.TryGetValue(id, out state) && state != null
                && state.floor == __instance.hostFloorCounter && state.actor != null
                && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead)
            {
                GoopDoer[] existing = state.actor.gameObject.GetComponents<GoopDoer>();
                bool alreadyHas = false;
                for (int i = 0; i < existing.Length; i++)
                {
                    if (existing[i] != null && existing[i].updateOnPreDeath
                        && existing[i].goopDefinition == mod.goopDefinitionToUse)
                    {
                        alreadyHas = true;
                        break;
                    }
                }
                if (!alreadyHas)
                {
                    GoopDoer gd = state.actor.gameObject.AddComponent<GoopDoer>();
                    gd.updateTiming = GoopDoer.UpdateTiming.TriggerOnly;
                    gd.updateOnPreDeath = true;
                    gd.goopDefinition = mod.goopDefinitionToUse;
                    gd.defaultGoopRadius = mod.goopRadius;
                    gd.isTimed = true;
                    __instance.RegisterFriendlyGoopDoer(gd);
                }
            }
            else
            {
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(mod.goopDefinitionToUse)
                        .TimedAddGoopCircle(position, mod.goopRadius, 1f));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientBlackRevolverRedirectPrefix(
            Projectile __0,
            GameActor __1,
            Vector2 __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            uint projId = 0U;
            plugin.remoteProjectileIds.TryGetValue(__0, out projId);
            if (!MasteryHiddenFloorRules.ShouldSendClientBlackRevolverRedirectRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __1 == primary,
                !(__0.Owner is PlayerController),
                projId,
                __2.sqrMagnitude))
            {
                return;
            }
            if (plugin.clientBlackRevolverFloor != plugin.myFloor)
            {
                plugin.clientBlackRevolverFloor = plugin.myFloor;
                plugin.clientBlackRevolverRedirectedIds.Clear();
            }
            if (!plugin.clientBlackRevolverRedirectedIds.Add(projId)) return;
            plugin.SendCustomEnvironmentTrapRequest((int)projId, __2.normalized, BlackRevolverRedirectTrapAction);
        }

        private static bool ApplyBlackRevolverRedirectTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBlackRevolverRedirectTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BlackRevolverRedirectTrapAction, id, position.sqrMagnitude))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && ((Vector2)remote.netPos - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 4096f)
            {
                Projectile p = state.projectile;
                p.RemoveBulletScriptControl();
                p.Direction = position.normalized;
                if (p.Owner != null && p.Owner.specRigidbody != null)
                {
                    p.specRigidbody.DeregisterSpecificCollisionException(p.Owner.specRigidbody);
                }
                p.allowSelfShooting = false;
                p.collidesWithPlayer = false;
                p.collidesWithEnemies = true;
                if (p.Speed < 10f) p.Speed = 10f;
                if (p.baseData.damage < ProjectileData.FixedFallbackDamageToEnemies)
                {
                    p.baseData.damage = ProjectileData.FixedFallbackDamageToEnemies;
                }
                p.UpdateCollisionMask();
                p.ResetDistance();
                p.Reflected();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static Func<KiPulseItem, int> BuildKiPulseActivatedGetter()
        {
            try
            {
                FieldInfo field = AccessTools.Field(typeof(KiPulseItem), "m_activated");
                if (field == null || field.IsStatic || field.FieldType != typeof(int)) return null;
                DynamicMethod getter = new DynamicMethod("EtgmKiPulseActivated", typeof(int),
                    new Type[] { typeof(KiPulseItem) }, typeof(KiPulseItem), true);
                ILGenerator il = getter.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ret);
                return (Func<KiPulseItem, int>)getter.CreateDelegate(typeof(Func<KiPulseItem, int>));
            }
            catch (Exception) { return null; }
        }

        private static void ClientKiPulseRollFramePostfix(KiPulseItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null
                || KiPulseActivateMethod == null || KiPulseActivated == null
                || __0.CurrentRollState != PlayerController.DodgeRollState.InAir) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __0 != primary || __instance.IsOnCooldown) return;
            float radius = __instance.DetectionRadius;
            if (!(radius > 0f)) return;
            if (!MasteryHiddenFloorRules.ShouldCheckClientOwnerlessKiPulse(
                plugin.IsClient, plugin.sessionStarted, __0 == primary, __instance.IsOnCooldown,
                KiPulseActivated(__instance), __0.CurrentRollState == PlayerController.DodgeRollState.InAir, radius)) return;
            Vector2 center = __0.CenterPosition;
            for (int i = 0; i < StaticReferenceManager.AllProjectiles.Count; i++)
            {
                Projectile proj = StaticReferenceManager.AllProjectiles[i];
                if (proj == null || proj.Owner != null || !proj.collidesWithPlayer) continue;
                if (!plugin.remoteProjectileIds.ContainsKey(proj)) continue;
                float sqrDist = (proj.transform.position.XY() - center).sqrMagnitude;
                if (sqrDist < radius)
                {
                    System.Collections.IEnumerator routine =
                        KiPulseActivateMethod.Invoke(__instance, null) as System.Collections.IEnumerator;
                    if (routine != null) __instance.StartCoroutine(routine);
                    break;
                }
            }
        }

        private static GameActorCharmEffect ResolveStandardCharmEffect()
        {
            if (cachedStandardCharmEffect != null) return cachedStandardCharmEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem b = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (b != null && b.AppliesCharm && b.CharmModifierEffect != null)
                    {
                        cachedStandardCharmEffect = b.CharmModifierEffect;
                        return cachedStandardCharmEffect;
                    }
                    ChaosBulletsItem c = PickupObjectDatabase.Instance.Objects[i] as ChaosBulletsItem;
                    if (c != null && c.CharmModifierEffect != null)
                    {
                        cachedStandardCharmEffect = c.CharmModifierEffect;
                        return cachedStandardCharmEffect;
                    }
                }
            }
            return null;
        }

        private static GameActorSpeedEffect ResolveStandardSlowEffect()
        {
            if (cachedStandardSlowEffect != null) return cachedStandardSlowEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem b = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (b != null && b.AppliesSpeedModifier && b.SpeedModifierEffect != null)
                    {
                        cachedStandardSlowEffect = b.SpeedModifierEffect;
                        return cachedStandardSlowEffect;
                    }
                    ChaosBulletsItem c = PickupObjectDatabase.Instance.Objects[i] as ChaosBulletsItem;
                    if (c != null && c.SpeedModifierEffect != null)
                    {
                        cachedStandardSlowEffect = c.SpeedModifierEffect;
                        return cachedStandardSlowEffect;
                    }
                }
            }
            return null;
        }

        [HarmonyPriority(Priority.Last)]
        private static bool ClientEnemyStatusEffectPrefix(GameActor __instance, GameActorEffect __0, float __1, Projectile __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            AIActor actor = __instance as AIActor;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || actor == null || actor.CompanionOwner != null) return true;
            int enemyId;
            EnemyState enemy;
            if (!plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) || enemy.floor != plugin.myFloor)
                return true;
            ClientEnemyStatusEffectPostfix(__instance, __0, __1, __2);
            return false;
        }

        private static void ClientEnemyStatusEffectPostfix(
            GameActor __instance,
            GameActorEffect __0,
            float __1,
            Projectile __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted) return;
            AIActor actor = __instance as AIActor;
            if (actor == null || !actor.IsNormalEnemy || actor.IsHarmlessEnemy
                || actor.healthHaver == null || actor.healthHaver.IsDead)
            {
                return;
            }
            if (plugin.clientStatusEffectFloor != plugin.myFloor)
            {
                plugin.clientStatusEffectFloor = plugin.myFloor;
                plugin.clientCharmStatusLastSentAt.Clear();
                plugin.clientSpeedStatusLastSentAt.Clear();
                plugin.ClearClientBleed();
                plugin.clientCheeseStatusLastSentAt.Clear();
                plugin.clientCheesePartialAccum.Clear();
            }
            int enemyId = 0;
            EnemyState enemy;
            if (!plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) || enemy.floor != plugin.myFloor)
            {
                return;
            }
            float now = Time.unscaledTime;
            GameActorCharmEffect charm = __0 as GameActorCharmEffect;
            if (charm != null)
            {
                if (cachedStandardCharmEffect == null) cachedStandardCharmEffect = charm;
                bool isCharmedBow = (__2 != null && __2.PossibleSourceGun != null && __2.PossibleSourceGun.PickupObjectId == 200)
                    || (plugin.devolverScope != null && !plugin.devolverScope.beam
                        && plugin.devolverScope.projectile != null
                        && plugin.devolverScope.projectile.PossibleSourceGun != null
                        && plugin.devolverScope.projectile.PossibleSourceGun.PickupObjectId == 200);
                float lastCharmAt;
                if (!plugin.clientCharmStatusLastSentAt.TryGetValue(enemyId, out lastCharmAt)) lastCharmAt = -999f;
                if (MasteryHiddenFloorRules.ShouldSendClientCharmStatusRequest(
                    plugin.IsClient, plugin.sessionStarted, isCharmedBow, enemyId, now - lastCharmAt, 0.5f))
                {
                    plugin.clientCharmStatusLastSentAt[enemyId] = now;
                    plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, ClientCharmStatusTrapAction);
                }
                return;
            }
            GameActorSpeedEffect speed = __0 as GameActorSpeedEffect;
            if (speed != null)
            {
                if (cachedStandardSlowEffect == null && speed.SpeedMultiplier > 0f && speed.SpeedMultiplier < 1f)
                {
                    cachedStandardSlowEffect = speed;
                }
                float lastSlowAt;
                if (!plugin.clientSpeedStatusLastSentAt.TryGetValue(enemyId, out lastSlowAt)) lastSlowAt = -999f;
                if (MasteryHiddenFloorRules.ShouldSendClientSlowStatusRequest(
                    plugin.IsClient, plugin.sessionStarted, enemyId,
                    speed.SpeedMultiplier, speed.duration, now - lastSlowAt, 0.5f))
                {
                    int packed = MasteryHiddenFloorRules.PackEnemySlowParams(
                        enemyId, speed.SpeedMultiplier, speed.duration);
                    if (packed > 0)
                    {
                        plugin.clientSpeedStatusLastSentAt[enemyId] = now;
                        plugin.SendCustomEnvironmentTrapRequest(packed, actor.CenterPosition, ClientSpeedStatusTrapAction);
                    }
                }
                return;
            }
            GameActorBleedEffect bleed = __0 as GameActorBleedEffect;
            if (bleed != null)
            {
                Gun gun = __2 != null ? __2.PossibleSourceGun : null;
                plugin.ObserveClientBleed(enemyId, gun != null ? plugin.ToWireGunId(gun.PickupObjectId) : NoRemoteGun,
                    __1, now);
                return;
            }
            GameActorCheeseEffect cheese = __0 as GameActorCheeseEffect;
            if (cheese != null)
            {
                if (cachedStandardCheeseEffect == null) cachedStandardCheeseEffect = cheese;
                if (__1 > 0f && __1 < 1f)
                {
                    float accum;
                    plugin.clientCheesePartialAccum.TryGetValue(enemyId, out accum);
                    accum += __1;
                    if (accum < 1f)
                    {
                        plugin.clientCheesePartialAccum[enemyId] = accum;
                        return;
                    }
                    plugin.clientCheesePartialAccum[enemyId] = accum - 1f;
                }
                float lastCheeseAt;
                if (!plugin.clientCheeseStatusLastSentAt.TryGetValue(enemyId, out lastCheeseAt)) lastCheeseAt = -999f;
                if (now - lastCheeseAt >= 0.25f)
                {
                    plugin.clientCheeseStatusLastSentAt[enemyId] = now;
                    plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, ClientCheeseStatusTrapAction);
                }
            }
        }

        private static GameActorCheeseEffect cachedStandardCheeseEffect;

        private static GameActorCheeseEffect ResolveStandardCheeseEffect()
        {
            if (cachedStandardCheeseEffect != null) return cachedStandardCheeseEffect;
            Gun elimentaler = PickupObjectDatabase.GetById(626) as Gun;
            if (elimentaler != null && elimentaler.DefaultModule != null
                && elimentaler.DefaultModule.projectiles != null
                && elimentaler.DefaultModule.projectiles.Count > 0
                && elimentaler.DefaultModule.projectiles[0] != null)
            {
                cachedStandardCheeseEffect = elimentaler.DefaultModule.projectiles[0].cheeseEffect;
            }
            return cachedStandardCheeseEffect;
        }

        private static bool ApplyClientBleedCheeseStatusTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || (direction != ClientBleedStatusTrapAction && direction != ClientCheeseStatusTrapAction)
                || id <= 0)
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (direction == ClientBleedStatusTrapAction)
            {
                float amount;
                GameActorBleedEffect effect;
                // The gun ID is a hint, not host evidence of the peer's source.
                if (!TryReadClientBleed(position, out amount)
                    || (effect = GetClientBleedRuntimeEffect(state.actor, ResolveStandardBleedTemplate())) == null)
                {
                    __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                    return false;
                }
                state.actor.ApplyEffect(effect, amount, null);
            }
            else
            {
                GameActorCheeseEffect effect = ResolveStandardCheeseEffect();
                if (effect != null) state.actor.ApplyEffect(effect, 1f, null);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyClientCharmStatusTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsClientCharmStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ClientCharmStatusTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorCharmEffect charm = ResolveStandardCharmEffect();
            if (charm != null) state.actor.ApplyEffect(charm);
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyClientSpeedStatusTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsClientSlowStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ClientSpeedStatusTrapAction, id))
            {
                return true;
            }
            int enemyId;
            float speedMult;
            float durationSec;
            Peer remote;
            EnemyState state;
            if (!MasteryHiddenFloorRules.TryUnpackEnemySlowParams(id, out enemyId, out speedMult, out durationSec)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(enemyId, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            int key = ((id >> 17) & 0xFFF);
            GameActorSpeedEffect slow;
            if (!cachedDynamicSlowEffects.TryGetValue(key, out slow) || slow == null)
            {
                GameActorSpeedEffect tmpl = ResolveStandardSlowEffect();
                slow = new GameActorSpeedEffect();
                slow.effectIdentifier = "coop_slow_" + key;
                slow.SpeedMultiplier = speedMult;
                slow.duration = durationSec;
                if (tmpl != null)
                {
                    slow.AppliesTint = tmpl.AppliesTint;
                    slow.TintColor = tmpl.TintColor;
                    slow.OverheadVFX = tmpl.OverheadVFX;
                }
                else
                {
                    slow.AppliesTint = true;
                    slow.TintColor = new Color(0.55f, 0.7f, 1f, 0.5f);
                }
                cachedDynamicSlowEffects[key] = slow;
            }
            state.actor.ApplyEffect(slow);
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientBulletStatusBeamTickPrefix(BulletStatusEffectItem __instance, out int __state)
        {
            __state = clientBeamTransmogItemId;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && __instance != null
                && __instance.AppliesTransmog && !string.IsNullOrEmpty(__instance.TransmogTargetGuid))
            {
                clientBeamTransmogItemId = __instance.PickupObjectId;
            }
        }

        private static void ClientChaosBeamTickPrefix(ChaosBulletsItem __instance, out int __state)
        {
            __state = clientBeamTransmogItemId;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && __instance != null
                && __instance.TransmogrifyModifierWeight > 0f
                && !string.IsNullOrEmpty(__instance.TransmogTargetGuid))
            {
                clientBeamTransmogItemId = __instance.PickupObjectId;
            }
        }

        private static void ClientBeamTransmogScopeFinalizer(int __state)
        {
            clientBeamTransmogItemId = __state;
        }

        private static bool ClientBeamTransmogrifyPrefix(AIActor __instance)
        {
            int itemId = clientBeamTransmogItemId;
            EtgMultiplayerPlugin plugin = Instance;
            if (itemId <= 0 || plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || __instance == null || __instance.healthHaver == null)
            {
                return true;
            }
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(__instance.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientBeamTransmogRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                itemId,
                enemyId,
                __instance.healthHaver.IsBoss,
                __instance.IsTransmogrified))
            {
                return true;
            }
            if (plugin.clientBeamTransmogFloor != plugin.myFloor)
            {
                plugin.clientBeamTransmogFloor = plugin.myFloor;
                plugin.clientBeamTransmogSentEnemies.Clear();
            }
            int wire = plugin.EnvironmentWirePickupId(itemId);
            if (wire < 0 || !plugin.clientBeamTransmogSentEnemies.Add(enemyId)) return true;
            plugin.SendCustomEnvironmentTrapRequest(enemyId, __instance.CenterPosition, ClientBeamTransmogTrapAction, wire);
            return true;
        }

        private static bool ApplyClientBeamTransmogTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsClientBeamTransmogTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ClientBeamTransmogTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.healthHaver == null
                || state.actor.healthHaver.IsDead || state.actor.healthHaver.IsBoss
                || state.actor.IsTransmogrified
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f
                || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PickupObject item = __instance.EnvironmentPickupPrefab(BitConverter.ToInt32(packet, 32));
            string guid = null;
            BulletStatusEffectItem statusItem = item as BulletStatusEffectItem;
            ChaosBulletsItem chaosItem = item as ChaosBulletsItem;
            if (statusItem != null && statusItem.AppliesTransmog) guid = statusItem.TransmogTargetGuid;
            else if (chaosItem != null && chaosItem.TransmogrifyModifierWeight > 0f) guid = chaosItem.TransmogTargetGuid;
            if (!string.IsNullOrEmpty(guid))
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(guid);
                if (prefab != null)
                {
                    GameObject poof = (GameObject)ResourceCache.Acquire("Global VFX/VFX_Item_Spawn_Poof");
                    int prevSlot = __instance.applyingEffectAttributionSlot;
                    __instance.applyingEffectAttributionSlot = slot;
                    try
                    {
                        state.actor.Transmogrify(prefab, poof);
                    }
                    finally
                    {
                        __instance.applyingEffectAttributionSlot = prevSlot;
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientDejamEnemyPrefix(
            ModifyProjectileSynergyProcessor __instance,
            Projectile __0,
            SpeculativeRigidbody __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __1 == null || __1.aiActor == null)
            {
                return true;
            }
            AIActor actor = __1.aiActor;
            if (actor.healthHaver == null) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (MasteryHiddenFloorRules.ShouldSendClientDejamEnemyRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __0.Owner == primary,
                __instance.Dejams,
                actor.IsBlackPhantom,
                enemyId))
            {
                plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, DejamEnemyTrapAction);
            }
            return true;
        }

        private static bool ApplyDejamEnemyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsDejamEnemyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DejamEnemyTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (state.actor.IsBlackPhantom) state.actor.UnbecomeBlackPhantom();
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private void TryTriggerClientKatanaChainExplosion(PlayerController local, HealthHaver target)
        {
            if (local == null || local.passiveItems == null) return;
            ComplexProjectileModifier katanaMod = null;
            for (int i = 0; i < local.passiveItems.Count; i++)
            {
                ComplexProjectileModifier mod = local.passiveItems[i] as ComplexProjectileModifier;
                if (mod != null && mod.AddsLinearChainExplosionOnKill)
                {
                    katanaMod = mod;
                    break;
                }
            }
            if (katanaMod == null || !MasteryHiddenFloorRules.ShouldSendClientKatanaChainRequest(
                IsClient, sessionStarted, true, katanaMod.PickupObjectId))
            {
                return;
            }
            Vector2 startPos = target != null && target.aiActor != null
                ? target.aiActor.CenterPosition
                : (target != null ? target.transform.position.XY() : local.CenterPosition);
            Vector2 dir = target != null && target.lastIncurredDamageDirection.sqrMagnitude > 0.0025f
                ? target.lastIncurredDamageDirection.normalized
                : BraveMathCollege.DegreesToVector(local.FacingDirection);
            int packed = MasteryHiddenFloorRules.PackPickupIdAndAngleDeg(
                EnvironmentWirePickupId(katanaMod.PickupObjectId), BraveMathCollege.Atan2Degrees(dir));
            if (packed > 0)
            {
                SendCustomEnvironmentTrapRequest(packed, startPos, KatanaChainExplosionTrapAction);
            }
        }

        private static bool ApplyKatanaChainExplosionTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsKatanaChainExplosionTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, KatanaChainExplosionTrapAction, id))
            {
                return true;
            }
            int pickupId;
            float angleDeg;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (!MasteryHiddenFloorRules.TryUnpackPickupIdAndAngleDeg(id, out pickupId, out angleDeg)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            ComplexProjectileModifier mod = __instance.EnvironmentPickupPrefab(pickupId) as ComplexProjectileModifier;
            if (mod != null && mod.AddsLinearChainExplosionOnKill && mod.LinearChainExplosionData != null
                && mod.LCEChainNumExplosions > 0 && mod.LCEChainDuration > 0f)
            {
                __instance.StartCoroutine(__instance.HostKatanaChainExplosionRoutine(
                    __instance.hostFloorCounter, slot, position, BraveMathCollege.DegreesToVector(angleDeg), mod));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostKatanaChainExplosionRoutine(
            int startFloor,
            int slot,
            Vector2 startPosition,
            Vector2 direction,
            ComplexProjectileModifier mod)
        {
            int count = mod.LCEChainNumExplosions;
            float duration = mod.LCEChainDuration;
            float perTime = duration / (float)count;
            float[] explosionTimes = new float[count];
            explosionTimes[0] = 0f;
            if (count > 1) explosionTimes[1] = perTime;
            for (int i = 2; i < count; i++) explosionTimes[i] = explosionTimes[i - 1] + perTime;

            Vector2 lastValidPosition = startPosition;
            bool hitWall = false;
            int index = 0;
            float elapsed = 0f;
            Vector2 currentDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            RoomHandler currentRoom = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.data != null
                ? GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    startPosition.ToIntVector2(VectorConversions.Floor))
                : null;
            if (currentRoom != null)
            {
                float enemyDist = -1f;
                AIActor nearest = currentRoom.GetNearestEnemyInDirection(
                    startPosition, currentDirection, 35f, out enemyDist, true, null);
                if (nearest != null && enemyDist < 20f)
                {
                    currentDirection = (nearest.CenterPosition - startPosition).normalized;
                }
            }
            while (elapsed < duration && !IsClient && hosting && sessionStarted
                && hostFloorCounter == startFloor && GameManager.HasInstance
                && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
            {
                elapsed += BraveTime.DeltaTime;
                while (index < count && elapsed >= explosionTimes[index])
                {
                    index++;
                    Vector2 targetEnd = startPosition + currentDirection.normalized * mod.LCEChainDistance;
                    Vector2 pt = Vector2.Lerp(startPosition, targetEnd, (float)index / (float)count);
                    IntVector2 cellPos = pt.ToIntVector2(VectorConversions.Floor);
                    if (!GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(cellPos)
                        || GameManager.Instance.Dungeon.data[cellPos].type == CellType.WALL)
                    {
                        hitWall = true;
                    }
                    if (!hitWall) lastValidPosition = pt;
                    int prevSlot = applyingEffectAttributionSlot;
                    applyingEffectAttributionSlot = slot;
                    try
                    {
                        Exploder.Explode(lastValidPosition, mod.LinearChainExplosionData, currentDirection);
                    }
                    finally
                    {
                        applyingEffectAttributionSlot = prevSlot;
                    }
                }
                yield return null;
            }
        }

        private static void ClientOnKilledSynergyHitPostfix(
            OnKilledEnemySynergyProcessor __instance,
            Projectile __0,
            SpeculativeRigidbody __1,
            bool __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __1 == null || __1.aiActor == null
                || __1.aiActor.healthHaver == null)
            {
                return;
            }
            Gun sourceGun = __0.PossibleSourceGun;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = primary != null && sourceGun != null && sourceGun.CurrentOwner == primary;
            bool hasSynergy = isLocal && sourceGun.OwnerHasSynergy(__instance.SynergyToCheck);
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(__1.aiActor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            int gunId = sourceGun != null ? sourceGun.PickupObjectId : 0;
            if (!MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __2,
                __instance.TriggersEvenOnJustDamagedEnemy,
                hasSynergy,
                enemyId,
                gunId))
            {
                return;
            }
            if (plugin.clientOnKillSynergyFloor != plugin.myFloor)
            {
                plugin.clientOnKillSynergyFloor = plugin.myFloor;
                plugin.clientOnKillSynergyGunByEnemy.Clear();
                plugin.clientOnKillSynergyAtByEnemy.Clear();
            }
            plugin.clientOnKillSynergyGunByEnemy[enemyId] = gunId;
            plugin.clientOnKillSynergyAtByEnemy[enemyId] = Time.unscaledTime;
        }

        private static OnKilledEnemySynergyProcessor FindOnKilledSynergyInModule(ProjectileModule mod)
        {
            if (mod == null || mod.projectiles == null) return null;
            for (int i = 0; i < mod.projectiles.Count; i++)
            {
                Projectile p = mod.projectiles[i];
                if (p == null) continue;
                OnKilledEnemySynergyProcessor proc = p.GetComponent<OnKilledEnemySynergyProcessor>();
                if (proc != null && !proc.TriggersEvenOnJustDamagedEnemy) return proc;
            }
            return null;
        }

        private void TryTriggerClientOnKilledSynergy(PlayerController local, HealthHaver target, int enemyId)
        {
            if (local == null || enemyId <= 0 || clientOnKillSynergyFloor != myFloor) return;
            int gunId;
            float hitAt;
            if (!clientOnKillSynergyGunByEnemy.TryGetValue(enemyId, out gunId)
                || !clientOnKillSynergyAtByEnemy.TryGetValue(enemyId, out hitAt))
            {
                return;
            }
            clientOnKillSynergyGunByEnemy.Remove(enemyId);
            clientOnKillSynergyAtByEnemy.Remove(enemyId);
            if (local.inventory == null || local.inventory.AllGuns == null) return;
            Gun gun = null;
            for (int i = 0; i < local.inventory.AllGuns.Count; i++)
            {
                if (local.inventory.AllGuns[i] != null && local.inventory.AllGuns[i].PickupObjectId == gunId)
                {
                    gun = local.inventory.AllGuns[i];
                    break;
                }
            }
            if (gun == null) return;
            OnKilledEnemySynergyProcessor proc = FindOnKilledSynergyInModule(gun.DefaultModule);
            if (proc == null && gun.Volley != null && gun.Volley.projectiles != null)
            {
                for (int j = 0; j < gun.Volley.projectiles.Count; j++)
                {
                    proc = FindOnKilledSynergyInModule(gun.Volley.projectiles[j]);
                    if (proc != null) break;
                }
            }
            if (proc == null || !gun.OwnerHasSynergy(proc.SynergyToCheck)) return;
            float lastActive = OnKilledSynergyLastActiveTimeField != null
                ? (float)OnKilledSynergyLastActiveTimeField.GetValue(null) : -999f;
            if (!MasteryHiddenFloorRules.ShouldTriggerClientOnKilledSynergy(
                true, Time.unscaledTime - hitAt, 2.0f, proc.UsesCooldown, Time.time - lastActive, proc.Cooldown))
            {
                return;
            }
            if (proc.UsesCooldown && OnKilledSynergyLastActiveTimeField != null)
            {
                OnKilledSynergyLastActiveTimeField.SetValue(null, Time.time);
            }
            Vector2 deathPos = target != null && target.specRigidbody != null
                ? target.specRigidbody.UnitCenter
                : (target != null ? target.transform.position.XY() : local.CenterPosition);
            if (proc.DoesRadialBurst && proc.RadialBurst != null)
            {
                proc.RadialBurst.DoBurst(local, deathPos);
            }
            if (proc.DoesRadialSlow && proc.RadialSlow != null)
            {
                RoomHandler room = local.CurrentRoom ?? deathPos.GetAbsoluteRoom();
                proc.RadialSlow.DoRadialSlow(deathPos, room);
            }
            if (proc.AddsDroppedCurrency)
            {
                LootEngine.SpawnCurrency(deathPos, UnityEngine.Random.Range(proc.MinCurrency, proc.MaxCurrency + 1));
            }
            if (proc.SpawnsObject && proc.ObjectToSpawn != null)
            {
                UnityEngine.Object.Instantiate(proc.ObjectToSpawn, deathPos, Quaternion.identity);
            }
        }

        private static void ClientScopedBulletDieInAirPrefix(Projectile __instance, ref uint __state)
        {
            __state = 0u;
            EtgMultiplayerPlugin plugin = Instance;
            uint id;
            if (clientAuthoritativeBulletClearDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null
                && plugin.remoteProjectileIds.TryGetValue(__instance, out id))
            {
                __state = id;
            }
        }

        private static void ClientScopedBulletDieInAirPostfix(Projectile __instance, bool killedEarly, uint __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state != 0u
                && plugin != null
                && plugin.IsClient
                && !plugin.remoteProjectileIds.ContainsKey(__instance))
            {
                plugin.QueueProjectileContact(__state, killedEarly);
            }
        }

        private static void ClientBulletClearScopeFinalizer(bool __state)
        {
            if (__state && clientAuthoritativeBulletClearDepth > 0)
            {
                clientAuthoritativeBulletClearDepth--;
            }
        }

        private static void ClientReloadBlankUpdatePrefix(Gun __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __instance == null) return;
            if (MasteryHiddenFloorRules.ShouldScopeClientReloadBlankUpdate(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance.IsReloading,
                __instance.blankDuringReload,
                __instance.reflectDuringReload,
                primary != null && __instance.CurrentOwner == primary))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientBlinkBulletClearStartPostfix(PlayerController __instance, System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __result == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __instance != primary) return;
            if (ownedClientBlinkIterators.Count >= OwnedClientBlinkIteratorCapacity)
                ownedClientBlinkIterators.Clear();
            ownedClientBlinkIterators.Add(__result);
        }

        private static void ClientBlinkBulletClearPrefix(object __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            bool owned = ownedClientBlinkIterators.Contains(__instance);
            if (MasteryHiddenFloorRules.ShouldScopeClientBlinkBulletClear(
                plugin.IsClient, plugin.sessionStarted, owned))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientBlinkBulletClearPostfix(object __instance, bool __result)
        {
            if (!__result && __instance != null)
                ownedClientBlinkIterators.Remove(__instance);
        }

        private static void ClientExplosionBulletDeletionPrefix(ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (MasteryHiddenFloorRules.ShouldScopeClientExplosionBulletDeletion(
                plugin.IsClient, plugin.sessionStarted))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientBeamBulletClearPrefix(Projectile __instance, Projectile __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientBeamBulletClear(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance != null && plugin.remoteProjectileIds.ContainsKey(__instance),
                primary != null && __0 != null && __0.Owner == primary))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientInstantAllBulletClearPrefix(InstantlyDamageAllProjectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientInstantAllBulletClear(
                plugin.IsClient, plugin.sessionStarted, primary != null && __instance.Owner == primary))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static int clientActiveShieldClearDepth;

        private static void ClientActiveShieldBulletClearPrefix(ActiveShieldItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (primary != null && __instance.LastOwner == primary
                && !primary.HasActiveBonusSynergy(CustomSynergyType.MIRROR_SHIELD))
            {
                clientAuthoritativeBulletClearDepth++;
                clientActiveShieldClearDepth++;
            }
        }

        private static void ClientActiveShieldBulletClearFinalizer()
        {
            if (clientActiveShieldClearDepth > 0)
            {
                clientActiveShieldClearDepth--;
                if (clientAuthoritativeBulletClearDepth > 0) clientAuthoritativeBulletClearDepth--;
            }
        }

        private static void ClientCreateRemoteProjectileShootablePostfix(
            EtgMultiplayerPlugin __instance, NetworkProjectile state, bool __result)
        {
            if (!__result || __instance == null || !__instance.IsClient || !__instance.sessionStarted
                || state == null || state.projectile == null)
            {
                return;
            }
            EnemyState owner;
            bool liveOwner = __instance.enemyStates.TryGetValue(state.owner, out owner) && owner.actor != null;
            Projectile prefab = liveOwner ? __instance.ResolveProjectilePrefab(state, owner) : null;
            if (prefab == null) prefab = __instance.ResolveProjectilePrefab(state, null);
            ProjectileResourceKey key;
            if (prefab == null && __instance.ResolveResourceKey(state, out key))
            {
                __instance.enemyBulletTemplates.TryGetValue(key, out prefab);
            }
            if (prefab == null) return;
            if (MasteryHiddenFloorRules.ShouldRestoreClientShootableEnemyProjectileCollision(
                __instance.IsClient,
                __instance.sessionStarted,
                prefab.collidesWithProjectiles,
                prefab.collidesOnlyWithPlayerProjectiles,
                prefab is RobotechProjectile,
                prefab.projectileHitHealth))
            {
                state.projectile.collidesWithProjectiles = true;
                state.projectile.collidesOnlyWithPlayerProjectiles = true;
                state.projectile.projectileHitHealth = prefab.projectileHitHealth;
                state.projectile.UpdateCollisionMask();
            }
        }

        private static class OrbitalCollisionHooks
        {
            private static void ClientOrbitalShieldOrShootableContactPrefix(
                Projectile __instance, CollisionData rigidbodyCollision, ref ClientBulletContactState __state)
            {
                __state = null;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                    || __instance == null || rigidbodyCollision == null || rigidbodyCollision.OtherRigidbody == null)
                {
                    return;
                }
                uint id;
                if (!plugin.remoteProjectileIds.TryGetValue(__instance, out id) || id == 0u) return;
                SpeculativeRigidbody other = rigidbodyCollision.OtherRigidbody;
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                if (primary == null) return;

                PlayerOrbital orbital = other.GetComponent<PlayerOrbital>();
                bool isLocalOrbital = orbital != null && orbital.Owner == primary;
                BreakableShieldController shield = other.GetComponent<BreakableShieldController>();
                PlayerController shieldOwner = shield != null && BreakableShieldOwnerField != null
                    ? BreakableShieldOwnerField.GetValue(shield) as PlayerController : null;
                bool isLocalShield = shieldOwner != null && shieldOwner == primary;

                if (MasteryHiddenFloorRules.ShouldForwardClientBlockerBulletContact(
                    plugin.IsClient, plugin.sessionStarted, true, isLocalOrbital, isLocalShield))
                {
                    ClientBulletContactState blockerState = new ClientBulletContactState();
                    blockerState.id = id;
                    blockerState.isBlocker = true;
                    __state = blockerState;
                    return;
                }

                Projectile otherProj = other.projectile;
                if (MasteryHiddenFloorRules.ShouldForwardClientShootableProjectileHit(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    true,
                    __instance.collidesWithProjectiles,
                    otherProj != null && otherProj.Owner == primary))
                {
                    ClientBulletContactState hitState = new ClientBulletContactState();
                    hitState.id = id;
                    hitState.isPlayerBullet = true;
                    hitState.preHitHealth = __instance.projectileHitHealth;
                    __state = hitState;
                }
        }

        private static void ClientOrbitalShieldOrShootableContactPostfix(
            Projectile __instance, ClientBulletContactState __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || __state == null || __state.id == 0u) return;
            bool destroyed = __instance == null || !plugin.remoteProjectileIds.ContainsKey(__instance);
            if (__state.isBlocker)
            {
                if (destroyed)
                {
                    plugin.QueueProjectileContact(__state.id, false);
                }
                return;
            }
            if (__state.isPlayerBullet)
            {
                if (destroyed)
                {
                    plugin.QueueProjectileContact(__state.id, true);
                    return;
                }
                int delta = __state.preHitHealth - __instance.projectileHitHealth;
                if (delta > 0)
                {
                    if (delta > 4) delta = 4;
                    plugin.SendCustomEnvironmentTrapRequest(
                        unchecked((int)__state.id), new Vector2(delta, 0f), ClientShootableProjectileHitTrapAction);
                }
            }
        }

        }

        private static bool ApplyClientShootableProjectileHitTrapPrefix(
            EtgMultiplayerPlugin __instance, int id, int slot, uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            int damageSteps = Mathf.RoundToInt(position.x);
            if (__instance == null || !MasteryHiddenFloorRules.IsClientShootableProjectileHitTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                ClientShootableProjectileHitTrapAction,
                id,
                damageSteps))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            uint projId = unchecked((uint)id);
            NetworkProjectile state;
            if (__instance.hostProjectiles.TryGetValue(projId, out state)
                && state != null && state.projectile != null)
            {
                state.projectile.projectileHitHealth -= damageSteps;
                if (state.projectile.projectileHitHealth < 0)
                {
                    __instance.RetireHostProjectileAfterNativeDeath(projId, false, true);
                }
                __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return false;
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
            return false;
        }

        private static bool ClientScopedGetActiveEnemiesPrefix(RoomHandler __instance, ref List<AIActor> __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientProjectileRoomTargetsDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                __result = plugin.PlayerReplicaRoomTargets(__instance, plugin.clientProjectileRoomTargetsScratch);
                return false;
            }
            return true;
        }

        private static bool ClientScopedGetActiveEnemiesOutPrefix(RoomHandler __instance, ref List<AIActor> __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientProjectileRoomTargetsDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                if (__1 == null) __1 = new List<AIActor>();
                plugin.PlayerReplicaRoomTargets(__instance, __1);
                return false;
            }
            return true;
        }

        private static void ClientProjectileTargetsScopeFinalizer(bool __state)
        {
            if (__state && clientProjectileRoomTargetsDepth > 0)
            {
                clientProjectileRoomTargetsDepth--;
            }
        }

        private static Projectile ResolveIteratorProjectileOwner(object iterator)
        {
            if (iterator == null) return null;
            Type iterType = iterator.GetType();
            FieldInfo cached;
            if (!iteratorProjectileOwnerFields.TryGetValue(iterType, out cached))
            {
                FieldInfo[] fields = iterType.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (typeof(Projectile).IsAssignableFrom(fields[i].FieldType))
                    {
                        cached = fields[i];
                        break;
                    }
                }
                iteratorProjectileOwnerFields[iterType] = cached;
            }
            return cached != null ? cached.GetValue(iterator) as Projectile : null;
        }

        private static void ClientProjectileIteratorTargetsPrefix(object __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            Projectile proj = ResolveIteratorProjectileOwner(__instance);
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && proj != null && proj.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientProjectileTargetsPrefix(Projectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientBounceTrackTargetsPrefix(Projectile __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __0.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientBasicBeamHomingTargetsPrefix(BasicBeamController __instance, bool __3, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientBeamRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary,
                __3))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientAutoLockBeamTargetsPrefix(BeamController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientSharkExplosiveCapturePrefix(
            SharkProjectile __instance, ref ClientExplosionCaptureState __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldCaptureClientSharkExplosion(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary,
                primary != null && primary.HasActiveBonusSynergy(CustomSynergyType.EXPLOSIVE_SHARKS)))
            {
                ClientExplosionCaptureState state = new ClientExplosionCaptureState();
                state.active = true;
                state.previous = pendingPlayerExplosionSource;
                pendingPlayerExplosionSource = CapturePlayerExplosionSource(__instance);
                __state = state;
            }
        }

        private static void ClientSharkExplosiveCaptureFinalizer(ClientExplosionCaptureState __state)
        {
            if (__state != null && __state.active)
            {
                pendingPlayerExplosionSource = __state.previous;
            }
        }

        private static bool ClientTigerMaybeEatPrefix(TigerProjectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted)
            {
                return false;
            }
            return true;
        }

        private static bool ClientAngryBulletsImpactPrefix(
            ModifyProjectileOnEnemyImpact __instance, Projectile __0, SpeculativeRigidbody __1, bool __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null
                || !MasteryHiddenFloorRules.ShouldOverrideClientProjectileImpactSeek(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    __instance != null && __instance.ApplyRandomBounceOffEnemy,
                    primary != null && __0 != null && __0.Owner == primary,
                    __1 != null && __1.aiActor != null && __1.aiActor.ParentRoom == null))
            {
                return true;
            }
            PierceProjModifier pierce = __0.gameObject.GetOrAddComponent<PierceProjModifier>();
            pierce.penetratesBreakables = true;
            pierce.penetration++;
            HomingModifier homing = __0.gameObject.GetComponent<HomingModifier>();
            if (homing != null)
            {
                homing.AngularVelocity *= 0.75f;
            }
            Vector2 dirVec = UnityEngine.Random.insideUnitCircle;
            float chance = __instance.ChanceToSeekEnemyOnBounce;
            Gun possibleSourceGun = __0.PossibleSourceGun;
            if (__instance.NormalizeAcrossFireRate && possibleSourceGun != null && possibleSourceGun.DefaultModule != null)
            {
                float fireRate = 1f / possibleSourceGun.DefaultModule.cooldownTime;
                if (possibleSourceGun.Volley != null && possibleSourceGun.Volley.UsesShotgunStyleVelocityRandomizer)
                {
                    fireRate *= Mathf.Max(1, possibleSourceGun.Volley.projectiles.Count);
                }
                chance = Mathf.Clamp01(__instance.ActivationsPerSecond / fireRate);
                chance = Mathf.Max(__instance.MinActivationChance, chance);
            }
            if (UnityEngine.Random.value < chance)
            {
                RoomHandler room = __1.UnitCenter.GetAbsoluteRoom();
                if (room != null)
                {
                    List<AIActor> candidates = plugin.PlayerReplicaRoomTargets(
                        room, plugin.clientProjectileRoomTargetsScratch);
                    AIActor closest = null;
                    float bestSqr = float.MaxValue;
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        AIActor candidate = candidates[i];
                        if (candidate == null || candidate == __1.aiActor || candidate.IsGone
                            || candidate.healthHaver == null || candidate.healthHaver.IsDead
                            || !candidate.healthHaver.IsVulnerable)
                        {
                            continue;
                        }
                        float sqr = (candidate.CenterPosition - __1.UnitCenter).sqrMagnitude;
                        if (sqr < bestSqr)
                        {
                            bestSqr = sqr;
                            closest = candidate;
                        }
                    }
                    if (closest != null)
                    {
                        dirVec = closest.CenterPosition - __0.transform.position.XY();
                    }
                }
            }
            __0.SendInDirection(dirVec, false);
            return false;
        }

        private static bool ClientScopedGetNearestEnemyPrefix(
            RoomHandler __instance, Vector2 __0, ref float __1, bool __2, bool __3, ref AIActor __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientProjectileRoomTargetsDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                __1 = float.MaxValue;
                __result = null;
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(
                    __instance, plugin.clientProjectileRoomTargetsScratch);
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor a = targets[i];
                    if (a == null || a.IsGone || a.healthHaver == null) continue;
                    if ((!__2 && a.healthHaver.IsBoss) || (__3 && a.healthHaver.IsDead)) continue;
                    float dist = Vector2.Distance(__0, a.CenterPosition);
                    if (dist < __1)
                    {
                        __1 = dist;
                        __result = a;
                    }
                }
                return false;
            }
            return true;
        }

        private static bool ClientScopedHasActiveEnemiesPrefix(RoomHandler __instance, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientReplicaHasActiveEnemiesDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(
                    __instance, plugin.clientProjectileRoomTargetsScratch);
                bool found = false;
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor a = targets[i];
                    if (a != null && !a.IsGone && a.healthHaver != null && !a.healthHaver.IsDead)
                    {
                        found = true;
                        break;
                    }
                }
                __result = found;
                return false;
            }
            return true;
        }

        private static AIActor FindNearestOrbitalReplicaTarget(
            EtgMultiplayerPlugin plugin, RoomHandler room, Vector2 origin)
        {
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(
                room, plugin.clientProjectileRoomTargetsScratch);
            AIActor best = null;
            float bestDist = -1f;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.IsGone || !actor.IsWorthShootingAt
                    || actor.specRigidbody == null || actor.healthHaver == null || actor.healthHaver.IsDead)
                {
                    continue;
                }
                float dist = Vector2.Distance(origin, actor.specRigidbody.UnitCenter);
                if (best == null || dist < bestDist)
                {
                    best = actor;
                    bestDist = dist;
                }
            }
            return best;
        }

        private static bool ClientPlayerOrbitalAcquireTargetPrefix(PlayerOrbital __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            RoomHandler room = (__instance != null && __instance.Owner != null) ? __instance.Owner.CurrentRoom : null;
            if (!MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(
                plugin != null && plugin.IsClient,
                plugin != null && plugin.sessionStarted,
                primary != null && __instance != null && __instance.Owner == primary,
                room != null))
            {
                return true;
            }
            if (OrbitalRetargetTimerField != null) OrbitalRetargetTimerField.SetValue(__instance, 0.25f);
            AIActor target = FindNearestOrbitalReplicaTarget(plugin, room, __instance.transform.position.XY());
            if (OrbitalCurrentTargetField != null) OrbitalCurrentTargetField.SetValue(__instance, target);
            return false;
        }

        private static bool ClientPlayerOrbitalFollowerAcquireTargetPrefix(PlayerOrbitalFollower __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            PlayerController owner = __instance != null && OrbitalFollowerOwnerField != null
                ? OrbitalFollowerOwnerField.GetValue(__instance) as PlayerController : null;
            RoomHandler room = owner != null ? owner.CurrentRoom : null;
            if (!MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(
                plugin != null && plugin.IsClient,
                plugin != null && plugin.sessionStarted,
                primary != null && owner == primary,
                room != null))
            {
                return true;
            }
            if (OrbitalFollowerRetargetTimerField != null)
            {
                OrbitalFollowerRetargetTimerField.SetValue(__instance, 0.25f);
            }
            AIActor target = FindNearestOrbitalReplicaTarget(plugin, room, __instance.transform.position.XY());
            if (OrbitalFollowerCurrentTargetField != null) OrbitalFollowerCurrentTargetField.SetValue(__instance, target);
            return false;
        }

        private static void ClientHoveringGunTargetsPrefix(HoveringGunController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = HoveringGunOwnerField != null
                ? HoveringGunOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientShootOnGunfireTargetsPrefix(Projectile __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, primary != null && __0 != null && __0.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientShootVolleyFromObjectTargetsPrefix(
            ShootVolleyFromObjectSynergyProcessor __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = ShootVolleyObjectPlayerField != null
                ? ShootVolleyObjectPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, primary != null && (owner == null || owner == primary)))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientRadialBurstNearestTargetsPrefix(ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, true))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientAmbientSynergyTargetsPrefix(
            AmbientProjectileSynergyProcessor __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            Gun gun = AmbientSynergyGunField != null ? AmbientSynergyGunField.GetValue(__instance) as Gun : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientAmbientSynergyTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && gun != null && gun.CurrentOwner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientAmbientSynergyTargetsFinalizer(bool __state)
        {
            if (__state)
            {
                if (clientProjectileRoomTargetsDepth > 0) clientProjectileRoomTargetsDepth--;
                if (clientReplicaHasActiveEnemiesDepth > 0) clientReplicaHasActiveEnemiesDepth--;
            }
        }

        private static void CompanionProjectileOwnerNamePostfix(CompanionController __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController owner = CompanionControllerOwnerField != null
                ? CompanionControllerOwnerField.GetValue(__instance) as PlayerController
                : (__instance.aiActor != null ? __instance.aiActor.CompanionOwner : null);
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(
                plugin.sessionStarted,
                primary != null && owner == primary,
                __0 != null))
            {
                __0.OwnerName = "primaryplayer";
            }
        }

        private static void CompanionBeamOwnerNamePrefix(BasicBeamController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __instance.projectile == null) return;
            AIActor ownerActor = __instance.Owner as AIActor;
            if (ownerActor == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(
                plugin.sessionStarted,
                primary != null && ownerActor.CompanionOwner == primary,
                __instance.projectile != null))
            {
                __instance.projectile.OwnerName = "primaryplayer";
            }
        }

        private static void ClientCompanionBehaviorRoomTargetsPrefix(BehaviorBase __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || BehaviorBaseAiActorField == null) return;
            AIActor actor = BehaviorBaseAiActorField.GetValue(__instance) as AIActor;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientCompanionRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && actor != null && actor.CompanionOwner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static GameActorCharmEffect ResolveMonsterBallCharmEffect(MonsterBallItem sample)
        {
            if (sample != null && sample.CharmEffect != null)
            {
                cachedMonsterBallCharmEffect = sample.CharmEffect;
                return cachedMonsterBallCharmEffect;
            }
            if (cachedMonsterBallCharmEffect != null) return cachedMonsterBallCharmEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    MonsterBallItem ball = PickupObjectDatabase.Instance.Objects[i] as MonsterBallItem;
                    if (ball != null && ball.CharmEffect != null)
                    {
                        cachedMonsterBallCharmEffect = ball.CharmEffect;
                        return cachedMonsterBallCharmEffect;
                    }
                }
            }
            return null;
        }

        private static int FindEnemyDatabaseEntryIndex(string enemyGuid)
        {
            if (string.IsNullOrEmpty(enemyGuid)) return -1;
            EnemyDatabase db = EnemyDatabase.Instance;
            if (db == null || db.Entries == null) return -1;
            for (int i = 0; i < db.Entries.Count; i++)
            {
                EnemyDatabaseEntry entry = db.Entries[i];
                if (entry != null && entry.myGuid == enemyGuid)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool ClientMonsterBallCapturePrefix(MonsterBallItem __instance, DebrisObject __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __instance == null
                || !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallCapture(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    primary != null && __instance.LastOwner == primary,
                    __0 != null))
            {
                return true;
            }
            if (MonsterBallHandleTossedMethod != null)
            {
                Action<DebrisObject> handler = Delegate.CreateDelegate(
                    typeof(Action<DebrisObject>), __instance, MonsterBallHandleTossedMethod, false) as Action<DebrisObject>;
                if (handler != null)
                {
                    __0.OnGrounded = (Action<DebrisObject>)Delegate.Remove(__0.OnGrounded, handler);
                }
            }
            MonsterBallItem component = __0.GetComponent<MonsterBallItem>();
            if (component != null && component.spriteAnimator != null)
            {
                component.spriteAnimator.Play("monster_ball_open");
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            RoomHandler room = (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                ? __0.transform.position.GetAbsoluteRoom() : null;
            if (room == null) return false;
            Vector2 center = __0.sprite != null ? __0.sprite.WorldCenter : (Vector2)__0.transform.position;
            List<AIActor> candidates = plugin.PlayerReplicaRoomTargets(room, plugin.clientProjectileRoomTargetsScratch);
            AIActor nearest = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                AIActor a = candidates[i];
                if (a == null || a.IsGone || !a.IsNormalEnemy || a.IsHarmlessEnemy
                    || a.healthHaver == null || a.healthHaver.IsDead || a.healthHaver.IsBoss)
                {
                    continue;
                }
                float dist = Vector2.Distance(center, a.CenterPosition);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    nearest = a;
                }
            }
            if (nearest != null && bestDist < 10f)
            {
                int enemyId;
                EnemyState state;
                if (plugin.TryFindEnemy(nearest.healthHaver, out enemyId, out state)
                    && enemyId > 0 && state.floor == plugin.myFloor)
                {
                    if (component != null)
                    {
                        if (MonsterBallContainsEnemyField != null) MonsterBallContainsEnemyField.SetValue(component, true);
                        if (MonsterBallStoredGuidField != null) MonsterBallStoredGuidField.SetValue(component, nearest.EnemyGuid);
                    }
                    LootEngine.DoDefaultItemPoof(nearest.CenterPosition);
                    plugin.SendCustomEnvironmentTrapRequest(
                        enemyId, nearest.CenterPosition, MonsterBallCaptureTrapAction);
                }
            }
            return false;
        }

        private static bool ApplyMonsterBallCaptureTrapPrefix(
            EtgMultiplayerPlugin __instance, int id, int slot, uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsMonsterBallCaptureTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                MonsterBallCaptureTrapAction,
                id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null || state.actor.IsGone
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead || state.actor.healthHaver.IsBoss)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            LootEngine.DoDefaultItemPoof(state.actor.CenterPosition);
            state.actor.EraseFromExistence();
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientMonsterBallReleasePrefix(MonsterBallItem __instance, DebrisObject __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            MonsterBallItem component = __0 != null ? __0.GetComponent<MonsterBallItem>() : null;
            string storedGuid = null;
            if (MonsterBallStoredGuidField != null)
            {
                if (__instance != null) storedGuid = MonsterBallStoredGuidField.GetValue(__instance) as string;
                if (string.IsNullOrEmpty(storedGuid) && component != null)
                {
                    storedGuid = MonsterBallStoredGuidField.GetValue(component) as string;
                }
            }
            if (plugin == null || __instance == null
                || !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallRelease(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    primary != null && __instance.LastOwner == primary,
                    __0 != null,
                    !string.IsNullOrEmpty(storedGuid)))
            {
                return true;
            }
            ResolveMonsterBallCharmEffect(__instance);
            if (MonsterBallHandleActiveTossedMethod != null)
            {
                Action<DebrisObject> handler = Delegate.CreateDelegate(
                    typeof(Action<DebrisObject>), __instance, MonsterBallHandleActiveTossedMethod, false) as Action<DebrisObject>;
                if (handler != null)
                {
                    __0.OnGrounded = (Action<DebrisObject>)Delegate.Remove(__0.OnGrounded, handler);
                }
            }
            if (component != null && component.spriteAnimator != null)
            {
                component.spriteAnimator.Play("monster_ball_open");
            }
            Vector2 dropPos = __0.sprite != null ? __0.sprite.WorldCenter : (Vector2)__0.transform.position;
            int entryIndex = FindEnemyDatabaseEntryIndex(storedGuid);
            if (entryIndex >= 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(entryIndex, dropPos, MonsterBallReleaseTrapAction);
            }
            if (component != null)
            {
                if (MonsterBallContainsEnemyField != null) MonsterBallContainsEnemyField.SetValue(component, false);
                if (MonsterBallStoredGuidField != null) MonsterBallStoredGuidField.SetValue(component, string.Empty);
                if (PlayerItemIsCurrentlyActiveProperty != null)
                {
                    PlayerItemIsCurrentlyActiveProperty.SetValue(component, false, null);
                }
                PlayerController cooldownOwner = __instance.LastOwner != null ? __instance.LastOwner : primary;
                if (PlayerItemApplyCooldownMethod != null && cooldownOwner != null)
                {
                    PlayerItemApplyCooldownMethod.Invoke(component, new object[] { cooldownOwner });
                }
            }
            return false;
        }

        private static bool ApplyMonsterBallReleaseTrapPrefix(
            EtgMultiplayerPlugin __instance, int id, int slot, uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsMonsterBallReleaseTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                MonsterBallReleaseTrapAction,
                id,
                position.x,
                position.y))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            EnemyDatabase db = EnemyDatabase.Instance;
            if (db == null || db.Entries == null || id < 0 || id >= db.Entries.Count || db.Entries[id] == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            AIActor prefab = db.Entries[id].GetPrefab<AIActor>();
            IntVector2 cell = new Vector3(position.x, position.y, 0f).IntXY();
            RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
            if (prefab == null || room == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            IntVector2 spawnCell = room.GetBestRewardLocation(prefab.Clearance, position);
            AIActor spawned = AIActor.Spawn(prefab, spawnCell, room, true);
            GameActorCharmEffect charm = ResolveMonsterBallCharmEffect(null);
            if (spawned != null && charm != null)
            {
                spawned.ApplyEffect(charm);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientHasActiveEnemiesScopeFinalizer(bool __state)
        {
            if (__state && clientReplicaHasActiveEnemiesDepth > 0)
            {
                clientReplicaHasActiveEnemiesDepth--;
            }
        }

        private static bool ClientScopedGetActiveEnemiesCountPrefix(RoomHandler __instance, ref int __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientReplicaHasActiveEnemiesDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(
                    __instance, plugin.clientProjectileRoomTargetsScratch);
                int count = 0;
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor a = targets[i];
                    if (a != null && !a.IsGone && a.healthHaver != null && !a.healthHaver.IsDead)
                    {
                        count++;
                    }
                }
                __result = count;
                return false;
            }
            return true;
        }

        private static PlayerController ResolveActiveSummonLifespanOwner(object iterator)
        {
            if (iterator == null) return null;
            if (!activeSummonLifespanOwnerFieldSearched)
            {
                FieldInfo[] fields = iterator.GetType().GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (fields[i].FieldType == typeof(PlayerController))
                    {
                        activeSummonLifespanOwnerField = fields[i];
                        break;
                    }
                }
                activeSummonLifespanOwnerFieldSearched = true;
            }
            return activeSummonLifespanOwnerField != null
                ? activeSummonLifespanOwnerField.GetValue(iterator) as PlayerController : null;
        }

        private static void ClientActiveSummonCanBeUsedPrefix(PlayerController __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin != null && MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && __0 == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientActiveSummonLifespanPrefix(object __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController owner = ResolveActiveSummonLifespanOwner(__instance);
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientSpawnObjectCanBeUsedPrefix(
            SpawnObjectPlayerItem __instance, PlayerController __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin != null && __instance != null
                && MasteryHiddenFloorRules.ShouldScopeClientSpawnObjectEnemyCheck(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    __instance.RequireEnemiesInRoom,
                    primary != null && __0 == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientCompanionFollowHasEnemiesPrefix(
            CompanionFollowPlayerBehavior __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.DisableInCombat || BehaviorBaseAiActorField == null)
            {
                return;
            }
            AIActor actor = BehaviorBaseAiActorField.GetValue(__instance) as AIActor;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && actor != null && actor.CompanionOwner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientCompanionControllerHasEnemiesPrefix(CompanionController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = CompanionControllerOwnerField != null
                ? CompanionControllerOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientCopCompanionUpdateHasEnemiesPrefix(CompanionController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.IsCop) return;
            PlayerController owner = CompanionControllerOwnerField != null
                ? CompanionControllerOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientTalkingGunHasEnemiesPrefix(TalkingGunModifier __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || TalkingGunOwnerField == null) return;
            PlayerController owner = TalkingGunOwnerField.GetValue(__instance) as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientDirectStunScopeFinalizer(bool __state)
        {
            if (__state && clientDirectStunForwardDepth > 0)
            {
                clientDirectStunForwardDepth--;
            }
        }

        private static void ClientDirectStunForwardPrefix(BehaviorSpeculator __instance, float __0)
        {
            if (clientDirectStunForwardDepth <= 0 || __instance == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            AIActor actor = __instance.aiActor;
            if (actor == null || actor.healthHaver == null) return;
            if (plugin.clientDirectStunFloor != plugin.myFloor)
            {
                plugin.clientDirectStunFloor = plugin.myFloor;
                plugin.clientDirectStunLastSentAt.Clear();
            }
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            float now = Time.unscaledTime;
            float lastSentAt = -999f;
            float prevSent;
            if (enemyId > 0 && plugin.clientDirectStunLastSentAt.TryGetValue(enemyId, out prevSent))
            {
                lastSentAt = prevSent;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                clientDirectStunForwardDepth > 0,
                enemyId,
                actor.healthHaver.IsBoss,
                __0,
                now - lastSentAt,
                0.35f))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackEnemyIdAndDurationTenths(enemyId, __0);
            if (packed > 0)
            {
                plugin.clientDirectStunLastSentAt[enemyId] = now;
                plugin.SendCustomEnvironmentTrapRequest(packed, actor.CenterPosition, BoomerangStunTrapAction);
            }
        }

        private static void ClientInstantAllStunPrefix(InstantlyDamageAllProjectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.AppliesStun) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(
                plugin.IsClient, plugin.sessionStarted, primary != null && __instance.Owner == primary))
            {
                clientDirectStunForwardDepth++;
                __state = true;
            }
        }

        private static void ClientCerebralBoreStunPrefix(CerebralBoreProjectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(
                plugin.IsClient, plugin.sessionStarted, primary != null && __instance.Owner == primary))
            {
                clientDirectStunForwardDepth++;
                __state = true;
            }
        }

        private static void ClientStunCompanionBehaviorPrefix(StunEnemiesBehavior __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || BehaviorBaseAiActorField == null) return;
            AIActor actor = BehaviorBaseAiActorField.GetValue(__instance) as AIActor;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && actor != null && actor.CompanionOwner == primary))
            {
                clientDirectStunForwardDepth++;
                __state = true;
            }
        }
    }
}
