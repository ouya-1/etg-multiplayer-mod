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
        private static readonly FieldInfo MasteryTeleporterRoomField =
            AccessTools.Field(typeof(TeleporterController), "m_room");
        private static readonly FieldInfo MasteryTeleporterActivatedField =
            AccessTools.Field(typeof(TeleporterController), "m_activated");
        private static readonly MethodInfo MasteryTeleporterActivateMethod =
            AccessTools.Method(typeof(TeleporterController), "Activate");
        private static readonly MethodInfo MasteryMinimapUpdateTeleporterIconMethod =
            AccessTools.Method(typeof(Minimap), "UpdateTeleporterIconForRoom", new Type[] { typeof(RoomHandler) });
        private static readonly MethodInfo MasteryMirrorStartMethod =
            AccessTools.Method(typeof(MirrorController), "Start");
        private static readonly MethodInfo MasteryFlippableCheckPitMethod =
            AccessTools.Method(typeof(FlippableCover), "CheckForPitDeath", new Type[] { typeof(IntVector2) });
        private static readonly FieldInfo MasteryGungeonEggPickedUpField =
            AccessTools.Field(typeof(PlayerItem), "m_pickedUp");
        private static readonly MethodInfo MasteryGungeonEggIsPointOnFireMethod =
            AccessTools.Method(typeof(GungeonEggItem), "IsPointOnFire", new Type[] { typeof(Vector2) });
        private static readonly MethodInfo MasteryGungeonEggCreateRewardMethod =
            AccessTools.Method(typeof(GungeonEggItem), "CreateRewardItem", Type.EmptyTypes);
        private static readonly MethodInfo MasteryGungeonEggDelayedShardsMethod =
            AccessTools.Method(typeof(GungeonEggItem), "HandleDelayedShards", Type.EmptyTypes);
        private static readonly FieldInfo MasteryChestSecretRainbowRevealedField =
            AccessTools.Field(typeof(Chest), "m_secretRainbowRevealed");
        private static readonly FieldInfo WallMimicHiddenField =
            AccessTools.Field(typeof(WallMimicController), "m_isHidden");
        private static readonly FieldInfo WallMimicFacingField =
            AccessTools.Field(typeof(WallMimicController), "m_facingDirection");
        private static readonly FieldInfo WallMimicGoopDoerField =
            AccessTools.Field(typeof(WallMimicController), "m_goopDoer");
        private static readonly MethodInfo WallMimicBecomeMimicMethod =
            AccessTools.Method(typeof(WallMimicController), "BecomeMimic", Type.EmptyTypes);
        private static readonly FieldInfo PickupRatTheftAttemptsField =
            AccessTools.Field(typeof(PickupObject), "m_numberTimesRatTheftAttempted");
        private static readonly Type[] SharedTeamPassiveFlagTypes = new Type[]
        {
            typeof(MimicRingItem),
            typeof(MimicToothNecklaceItem),
            typeof(ChestBrokenImprovementItem),
            typeof(BattleStandardItem),
            typeof(CorpseExplodeActiveItem),
            typeof(RingOfResourcefulRatItem)
        };
        private static readonly Dictionary<Type, int[]> SharedTeamPassiveFlagIds = new Dictionary<Type, int[]>();
        private static bool sharedTeamPassiveFlagIdsBuilt;
        private static readonly FieldInfo BelloTimeSinceLastHitField =
            AccessTools.Field(typeof(BaseShopController), "m_timeSinceLastHit");
        private static readonly FieldInfo BelloPreTeleportTimerField =
            AccessTools.Field(typeof(BaseShopController), "m_preTeleportTimer");
        private static readonly FieldInfo BelloCapableOfBeingStolenField =
            AccessTools.Field(typeof(BaseShopController), "m_capableOfBeingStolenFrom");
        private static readonly FieldInfo PotFairyHasDoneCheckField =
            AccessTools.Field(typeof(PotFairyEngageDoer), "m_hasDonePotCheck");
        private static readonly FieldInfo DemonFaceContainedPlayersField =
            AccessTools.Field(typeof(DemonFaceController), "m_containedPlayers");
        private static readonly MethodInfo DemonFaceHandleEjectionMethod =
            AccessTools.Method(typeof(DemonFaceController), "HandleEjection",
                new Type[] { typeof(PlayerController), typeof(bool) });
        private static readonly FieldInfo PlayerOnDealtDamageField =
            AccessTools.Field(typeof(PlayerController), "OnDealtDamage");
        private static readonly FieldInfo PlayerOnDealtDamageContextField =
            AccessTools.Field(typeof(PlayerController), "OnDealtDamageContext");
        private static readonly FieldInfo PlayerOnKilledEnemyField =
            AccessTools.Field(typeof(PlayerController), "OnKilledEnemy");
        private static readonly FieldInfo PlayerOnKilledEnemyContextField =
            AccessTools.Field(typeof(PlayerController), "OnKilledEnemyContext");
        private static readonly FieldInfo PlayerEnemiesKilledField =
            AccessTools.Field(typeof(PlayerController), "m_enemiesKilled");
        private static readonly FieldInfo PlayerGunGameThresholdField =
            AccessTools.Field(typeof(PlayerController), "m_gunGameDamageThreshold");
        private static readonly FieldInfo MagazineRackInstanceField =
            AccessTools.Field(typeof(MagazineRackItem), "m_instanceRack");
        private static readonly MethodInfo IronCoinSlaughterRoomMethod =
            AccessTools.Method(typeof(IronCoinItem), "SlaughterRoom", new Type[] { typeof(RoomHandler) });
        private static readonly FieldInfo YellowChamberPlayerField =
            AccessTools.Field(typeof(YellowChamberItem), "m_player");
        private static readonly MethodInfo YellowChamberDelayedDestroyMethod =
            AccessTools.Method(typeof(YellowChamberItem), "DelayedDestroyEnemy",
                new Type[] { typeof(AIActor), typeof(tk2dSpriteAnimator) });
        private static readonly MethodInfo AuraGetRangeMultiplierMethod =
            AccessTools.Method(typeof(AuraItem), "GetRangeMultiplier", Type.EmptyTypes);
        private static readonly MethodInfo AuraGetDamageMultiplierMethod =
            AccessTools.Method(typeof(AuraItem), "GetDamageMultiplier", Type.EmptyTypes);
        private static readonly FieldInfo PlayerItemIsCurrentlyActiveField =
            AccessTools.Field(typeof(PlayerItem), "m_isCurrentlyActive");
        private static readonly FieldInfo PlayerItemActiveDurationField =
            AccessTools.Field(typeof(PlayerItem), "m_activeDuration");
        private static readonly FieldInfo PlayerItemActiveElapsedField =
            AccessTools.Field(typeof(PlayerItem), "m_activeElapsed");
        private static readonly FieldInfo ActiveSummonExtantCompanionField =
            AccessTools.Field(typeof(ActiveSummonItem), "m_extantCompanion");
        private static readonly MethodInfo ActiveSummonDestroyCompanionMethod =
            AccessTools.Method(typeof(ActiveSummonItem), "DestroyCompanion", Type.EmptyTypes);
        private static readonly FieldInfo BarrageSynergyGunField =
            AccessTools.Field(typeof(BarrageSynergyProcessor), "m_gun");
        private static readonly MethodInfo BarrageModuleAcquireTargetsMethod =
            AccessTools.Method(typeof(BarrageModule), "AcquireBarrageTargets", new Type[] { typeof(Vector2), typeof(Vector2) });
        private static readonly FieldInfo DownwellCooldownField =
            AccessTools.Field(typeof(DownwellBootsItem), "m_cooldown");
        private static readonly FieldInfo OrbitalSynergyUpgradeActiveField =
            AccessTools.Field(typeof(PlayerOrbitalItem), "m_synergyUpgradeActive");
        private static readonly FieldInfo PassiveGooperCachedGoopField =
            AccessTools.Field(typeof(PassiveGooperItem), "m_cachedGoopType");
        private static readonly FieldInfo JetpackSpriteField =
            AccessTools.Field(typeof(JetpackItem), "instanceJetpackSprite");
        private static readonly FieldInfo RemoteMineExtantEffectField =
            AccessTools.Field(typeof(RemoteMineItem), "m_extantEffect");
        private static readonly FieldInfo GrappleModuleLastUserField =
            AccessTools.Field(typeof(GrappleModule), "m_lastUser");
        private static readonly FieldInfo TargetedAttackReticleField =
            AccessTools.Field(typeof(TargetedAttackPlayerItem), "m_extantReticleQuad");
        private static readonly FieldInfo GunDepletionGunField =
            AccessTools.Field(typeof(SpawnItemOnGunDepletion), "m_gun");
        private static readonly FieldInfo ChestIsMimicField =
            AccessTools.Field(typeof(Chest), "m_isMimic");
        private static readonly FieldInfo ChestIsGlitchChestField =
            AccessTools.Field(typeof(Chest), "m_isGlitchChest");
        private static readonly FieldInfo OrbitalFollowerOwnerField =
            AccessTools.Field(typeof(PlayerOrbitalFollower), "m_owner");
        private static readonly FieldInfo DirectionalIsDoingBarrageField =
            AccessTools.Field(typeof(DirectionalAttackActiveItem), "m_isDoingBarrage");
        private static readonly FieldInfo DodgeRollSynergyItemField =
            AccessTools.Field(typeof(DodgeRollSynergyProcessor), "m_item");
        private static readonly FieldInfo DodgeRollSynergyPlayerField =
            AccessTools.Field(typeof(DodgeRollSynergyProcessor), "m_player");
        private static readonly FieldInfo GooperSynergyItemField =
            AccessTools.Field(typeof(GooperSynergyProcessor), "m_item");
        private static readonly FieldInfo GooperSynergyPlayerField =
            AccessTools.Field(typeof(GooperSynergyProcessor), "m_player");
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
        private static FieldInfo activeSummonLifespanOwnerField;
        private static bool activeSummonLifespanOwnerFieldSearched;
        [ThreadStatic] private static int clientReplicaHasActiveEnemiesDepth;
        [ThreadStatic] private static int clientDirectStunForwardDepth;

        [ThreadStatic] private static int clientBeamTransmogItemId;
        private static GameActorCharmEffect cachedStandardCharmEffect;
        private static GameActorSpeedEffect cachedStandardSlowEffect;
        private static readonly Dictionary<int, GameActorSpeedEffect> cachedDynamicSlowEffects =
            new Dictionary<int, GameActorSpeedEffect>();
        private static GameObject cachedMagazineRackPrefab;
        private static IronCoinItem cachedIronCoinPrefab;
        private static YellowChamberItem cachedYellowChamberPrefab;
        private static TableFlipItem cachedTableStunPrefab;
        private static TableFlipItem cachedTableHeatPrefab;
        private static StunEnemiesInRoomItem cachedChaffGrenadePrefab;
        private static RadialCharmItem cachedRadialCharmPrefab;
        private static ShrinkEnemiesInRoomItem cachedShrinkEnemiesPrefab;
        private static WingsItem cachedCatThronePrefab;
        private static GundromedaStrain cachedGundromedaPrefab;
        private static EnemyBulletSpeedItem cachedEnemyBulletSpeedPrefab;
        private static int[] cachedGundromedaPickupIds;
        private static int[] cachedEnemyBulletSpeedPickupIds;
        private static Dictionary<GoopDefinition, int> thrownGoopPickupIds;
        private static GameActorFireEffect cachedCompanionIgniteFireEffect;
        private static GameActorHealthEffect cachedSackKnightPoisonEffect;
        private static GameActorCharmEffect cachedMonsterBallCharmEffect;
        private static GoopDefinition cachedHammerFireGoop;

        private sealed class BossFlawlessRoomState
        {
            public RoomHandler room;
            public readonly bool[] baselineRecorded = new bool[MaxPeers + 1];
            public readonly bool[] participated = new bool[MaxPeers + 1];
            public readonly bool[] damaged = new bool[MaxPeers + 1];
            public readonly double[] baseDamage = new double[MaxPeers + 1];
            public readonly double[] baseArmor = new double[MaxPeers + 1];
            public readonly int[] baseDeaths = new int[MaxPeers + 1];
            public bool cleared;
        }

        private readonly Dictionary<RoomHandler, BossFlawlessRoomState> bossFlawlessRooms =
            new Dictionary<RoomHandler, BossFlawlessRoomState>();
        private List<AIActor> bossFlawlessEnemiesScratch = new List<AIActor>();
        private readonly Dictionary<RoomHandler, bool[]> bossFlawlessEligibilityByRoom =
            new Dictionary<RoomHandler, bool[]>();
        private readonly Dictionary<string, bool[]> masteryTemplateEligibility =
            new Dictionary<string, bool[]>();
        private readonly HashSet<string> masteryTemplateTokens = new HashSet<string>();
        private readonly HashSet<int> localMasteryCreditedFloors = new HashSet<int>();
        private readonly HashSet<int> localForgeClearCreditedFloors = new HashSet<int>();

        private readonly HiddenFloorSceneCache hiddenFloorCache = HiddenFloorSceneCache.Shared;
        private bool hiddenFloorHadLivingRemote;
        private bool masteryHiddenFloorTransitionTriggered;
        private readonly float[] abbeyRemoteDwell = new float[MaxPeers + 1];
        private readonly float[] secretStairsRemoteDwell = new float[MaxPeers + 1];
        private readonly float[] sellPitRemoteDwell = new float[MaxPeers + 1];
        private const byte FireplaceExtinguishTrapAction = 0xFE;
        private readonly Dictionary<int, float> fireplaceExtinguishRequestAt = new Dictionary<int, float>();
        private const byte ChestFuseExtinguishTrapAction = 0xFD;
        private readonly HashSet<int> clientChestFuseTimedOut = new HashSet<int>();
        private const byte GungeonEggHatchTrapAction = 0xFC;
        private const byte GungeonEggShootTrapAction = 0xFB;
        private readonly Dictionary<int, float> gungeonEggRequestAt = new Dictionary<int, float>();
        private const byte ChestLockUnlockTrapAction = 0xFA;
        private const byte ChestLockBreakTrapAction = 0xF9;
        private const byte ChestSecretRainbowRevealTrapAction = 0xF8;
        private const byte MagazineRackSpawnTrapAction = 0xF7;
        private const byte BombCompanionAppTrapAction = 0xF6;
        private const byte IronCoinTrapAction = 0xF5;
        private const byte YellowChamberCharmTrapAction = 0xF4;
        private const byte TableTechStunTrapAction = 0xF3;
        private const byte TableTechHeatTrapAction = 0xF2;
        private const byte TableTechHeatSynergyTrapAction = 0xF1;
        private const byte ChaffGrenadeTrapAction = 0xF0;
        private const byte BracketKeyTrapAction = 0xEF;
        private const byte RadialCharmTrapAction = 0xEE;
        private const byte ShrinkEnemiesTrapAction = 0xED;
        private const byte CatThroneCharmTrapAction = 0xEC;
        private const byte AuraSynergyTrapAction = 0xEB;
        private const byte BarrageSynergyTrapAction = 0xEA;
        private const byte BlastBootsExplosionTrapAction = 0xE9;
        private const byte SpikedArmorIgniteTrapAction = 0xE8;
        private const byte PinkGuonCharmTrapAction = 0xE7;
        private const byte ThrownGoopTrapAction = 0xE6;
        private const byte PassiveGooperTrapAction = 0xE5;
        private const byte PassiveGooperSynergyTrapAction = 0xE4;
        private const byte WingsRollGoopTrapAction = 0xE3;
        private const byte IgniteGoopCircleTrapAction = 0xE2;
        private const byte ProximityMineSpawnTrapAction = 0xE1;
        private const byte RemoteMineDetonateTrapAction = 0xE0;
        private const byte DecoySpawnTrapAction = 0xDF;
        private const byte GrappleHitEnemyTrapAction = 0xDE;
        private const byte TargetedTransmogrifyTrapAction = 0xDD;
        private const byte PuzzleBoxRitualTrapAction = 0xDC;
        private const byte RadialSlowInterfaceTrapAction = 0xDB;
        private const byte RelodestoneStartTrapAction = 0xDA;
        private const byte RelodestoneStopTrapAction = 0xD9;
        private const byte FortuneFavorTrapAction = 0xD8;
        private const byte RatPackEatBulletTrapAction = 0xD7;
        private const byte DirectionalBarrageStrikeTrapAction = 0xD6;
        private const byte DodgeRollSynergyGoopTrapAction = 0xD5;
        private const byte GooperSynergyGoopTrapAction = 0xD4;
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
        private const byte SupplyDropTrapAction = 0xBB;
        private const byte MirrorInteractTrapAction = 0xBA;
        private const byte ClientBleedStatusTrapAction = 0xB9;
        private const byte ClientCheeseStatusTrapAction = 0xB8;
        private const byte ClientTableFlockingTrapAction = 0xB7;
        private const byte ClientTableRocketTrapAction = 0xB6;
        private const byte ShopStealableOnTrapAction = 0xB5;
        private const byte ShopStealableOffTrapAction = 0xB4;
        private readonly Dictionary<int, bool> hostShopStealableState = new Dictionary<int, bool>();
        private int hostShopStealableFloor = int.MinValue;
        private readonly Dictionary<int, float> clientCheesePartialAccum = new Dictionary<int, float>();
        private static TableFlipItem cachedTableRocketItem;
        private int remoteMimicPassiveTrackedFloor = int.MinValue;
        private bool remoteMimicRingHeldOnFloor;
        private bool remoteMimicToothHeldOnFloor;
        private int clientMimicChestBrokenFloor = int.MinValue;
        private readonly HashSet<int> clientMimicChestBrokenIds = new HashSet<int>();
        private readonly uint[] clientHitCallbackAckRing = new uint[64];
        private int clientHitCallbackAckCursor;
        private uint clientHitCallbackAckEpoch = 0;
        private readonly Dictionary<int, float> localMagazineRackIds = new Dictionary<int, float>();
        private int replayedMagazineRackFloor = int.MinValue;
        private readonly HashSet<int> replayedMagazineRackIds = new HashSet<int>();
        private int remoteYellowChamberFloor = int.MinValue;
        private readonly Dictionary<int, AIActor> remoteYellowChamberCharmed = new Dictionary<int, AIActor>();
        private readonly List<int> remoteYellowChamberSlotsScratch = new List<int>(MaxPeers);
        private int clientAuraFloor = int.MinValue;
        private readonly Dictionary<int, float> clientAuraPendingDamage = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientAuraLastFlushAt = new Dictionary<int, float>();
        private readonly List<AIActor> clientItemReplicaTargets = new List<AIActor>();
        private float appliedRemoteGundromedaFactor = 1f;
        private float appliedRemoteEnemyBulletSpeedFactor = 1f;
        private float clientCatThroneLastSentAt = -999f;
        private float clientPassiveGooperLastSentAt = -999f;
        private float clientWingsGoopLastSentAt = -999f;
        private float clientJetpackIgniteLastSentAt = -999f;
        private readonly Dictionary<int, int> hostRelodestoneTokens = new Dictionary<int, int>();
        private readonly Dictionary<int, int> hostFortuneFavorTokens = new Dictionary<int, int>();
        private int clientLocalGunDepletionChestFloor = int.MinValue;
        private readonly HashSet<int> clientLocalGunDepletionChestIds = new HashSet<int>();
        private float clientDodgeRollSynergyGoopLastSentAt = -999f;
        private float clientGooperSynergyGoopLastSentAt = -999f;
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
        private const float ClientBleedBatchSeconds = 0.25f;
        private const float ClientBleedMaxAmount = 4f;
        private struct ClientBleedBatch
        {
            public double amount;
            public float due;
        }
        private readonly Dictionary<long, ClientBleedBatch> clientBleedBatches = new Dictionary<long, ClientBleedBatch>();
        private readonly List<long> clientBleedDue = new List<long>();
        private readonly Queue<long> clientBleedSentinels = new Queue<long>();
        private readonly Dictionary<int, float> clientCheeseStatusLastSentAt = new Dictionary<int, float>();
        private float clientEmergencyCrateNextSentAt;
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
            MethodInfo applyTrap = AccessTools.Method(hooks, "ApplyEnvironmentTrapRequest");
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

        private static readonly GungeonFlags[] SecretBulletManFlags = new GungeonFlags[]
        {
            GungeonFlags.SECRET_BULLETMAN_SEEN_01,
            GungeonFlags.SECRET_BULLETMAN_SEEN_02,
            GungeonFlags.SECRET_BULLETMAN_SEEN_03,
            GungeonFlags.SECRET_BULLETMAN_SEEN_04,
            GungeonFlags.SECRET_BULLETMAN_SEEN_05
        };

        private static void PatchSleepingEnvFinder(Harmony harmony, Type hooks, string targetName, string postfixName)
        {
            MethodInfo method = AccessTools.Method(hooks, targetName);
            if (method != null)
            {
                harmony.Patch(method, postfix: new HarmonyMethod(hooks, postfixName));
            }
        }

        public static bool SuppressBroadcastMasteryStatPrefix(TrackedStats stat)
        {
            if (stat != TrackedStats.MASTERY_TOKENS_RECEIVED) return true;
            EtgMultiplayerPlugin plugin = Instance;
            return !MasteryHiddenFloorRules.ShouldSuppressBroadcastMasteryStat(plugin != null && plugin.sessionStarted);
        }

        public static void CountMasteryTokenPickupPrefix(EtgMultiplayerPlugin __instance, ref long __state)
        {
            __state = __instance != null ? __instance.masteryTokensCounted : 0L;
        }

        public static void CountMasteryTokenPickupPostfix(EtgMultiplayerPlugin __instance, PlayerController player, long __state)
        {
            if (__instance == null || __instance.masteryTokensCounted <= __state) return;
            __instance.OnLocalMasteryTokenPickedUp(player);
        }

        private void OnLocalMasteryTokenPickedUp(PlayerController player)
        {
            if (!sessionStarted || !IsClient || player == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer != player || gm.Dungeon == null || gm.Dungeon.tileIndices == null) return;
            if (!localMasteryCreditedFloors.Add(myFloor)) return;

            player.MasteryTokensCollectedThisRun++;
            if (GameStatsManager.HasInstance)
            {
                GameStatsManager.Instance.RegisterStatChange(TrackedStats.MASTERY_TOKENS_RECEIVED, 1f);
                GungeonFlags masteryFlag;
                if (TryGetMasteryAchievementFlag(gm.Dungeon.tileIndices.tilesetId, out masteryFlag))
                {
                    GameStatsManager.Instance.SetFlag(masteryFlag, true);
                }
            }
            LogBoth("MASTERY-CLIENT-CREDIT floor=" + myFloor + " count=" + player.MasteryTokensCollectedThisRun);
        }

        private static bool TryGetMasteryAchievementFlag(GlobalDungeonData.ValidTilesets tileset, out GungeonFlags flag)
        {
            switch (tileset)
            {
                case GlobalDungeonData.ValidTilesets.CASTLEGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_CASTLE;
                    return true;
                case GlobalDungeonData.ValidTilesets.GUNGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_GUNGEON;
                    return true;
                case GlobalDungeonData.ValidTilesets.MINEGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_MINES;
                    return true;
                case GlobalDungeonData.ValidTilesets.CATACOMBGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_HOLLOW;
                    return true;
                case GlobalDungeonData.ValidTilesets.FORGEGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_FORGE;
                    return true;
                default:
                    flag = (GungeonFlags)0;
                    return false;
            }
        }

        partial void ObserveBossFlawlessVitals(int slot, PlayerVitals previous, PlayerVitals incoming)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            ReconcileRemoteMimicPassivesOnHost();
            ReconcileRemoteGlobalStatPassivesOnHost();
            if (incoming == null || bossFlawlessRooms.Count == 0) return;
            bool down = (incoming.flags & 1) != 0 || IsSlotDownOrDeadForMastery(slot);
            foreach (KeyValuePair<RoomHandler, BossFlawlessRoomState> entry in bossFlawlessRooms)
            {
                BossFlawlessRoomState state = entry.Value;
                if (state == null || state.cleared || slot < 0 || slot > MaxPeers) continue;
                if (!state.baselineRecorded[slot] || !state.participated[slot] || state.damaged[slot]) continue;
                bool hostDamaged = state.room != null && state.room.PlayerHasTakenDamageInThisRoom;
                if (MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                    incoming.damageTaken, state.baseDamage[slot],
                    incoming.armorLost, state.baseArmor[slot],
                    incoming.deaths, state.baseDeaths[slot],
                    down, slot == 0, hostDamaged))
                {
                    state.damaged[slot] = true;
                }
            }
        }

        private static bool MaterializePersonalLootMasteryPrefix(EtgMultiplayerPlugin __instance,
            PersonalLootTemplate template, int slot)
        {
            if (__instance == null || template == null) return true;
            bool eligible = true;
            __instance.CheckMasterySlotEligibility(template, slot, ref eligible);
            if (eligible) return true;

            Guid owner = __instance.ParticipantForSlot(slot);
            if (owner == Guid.Empty || !template.materializedOwners.Add(owner)) return false;
            if (slot == 0 && template.pedestal != null)
            {
                RoomHandler room = template.position.GetAbsoluteRoom();
                if (room != null)
                {
                    room.DeregisterInteractable(template.pedestal);
                    UnityEngine.Object.Destroy(template.pedestal.gameObject);
                }
            }
            return false;
        }

        public static void ClearWorldLootMasteryPostfix(EtgMultiplayerPlugin __instance)
        {
            if (__instance == null) return;
            __instance.ClearMasteryTemplates();
            if (!__instance.sessionStarted || __instance.IsClient || !__instance.hosting)
            {
                __instance.ResetRemoteGlobalStatPassivesOnHost();
            }
        }

        private void CheckMasterySlotEligibility(PersonalLootTemplate template, int slot, ref bool eligible)
        {
            if (template == null || template.state == null || !sessionStarted || IsClient) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            bool isMasteryToken = masteryTemplateTokens.Contains(template.token)
                || (dungeon != null && dungeon.BossMasteryTokenItemId >= 0
                    && template.bossReward && template.state.pickupId == dungeon.BossMasteryTokenItemId);
            if (!isMasteryToken) return;
            masteryTemplateTokens.Add(template.token);
            bool[] eligibility;
            if (!masteryTemplateEligibility.TryGetValue(template.token, out eligibility))
            {
                RoomHandler room = template.position.GetAbsoluteRoom();
                if (room == null || !bossFlawlessEligibilityByRoom.TryGetValue(room, out eligibility))
                {
                    return;
                }
                masteryTemplateEligibility[template.token] = eligibility;
            }
            bool slotFlawless = slot >= 0 && slot < eligibility.Length && eligibility[slot];
            bool participated = slotFlawless;
            RoomHandler bossRoom = template.position.GetAbsoluteRoom();
            BossFlawlessRoomState tracked;
            if (bossRoom != null && bossFlawlessRooms.TryGetValue(bossRoom, out tracked) && slot >= 0 && slot <= MaxPeers)
            {
                participated = tracked.participated[slot];
            }
            eligible = MasteryHiddenFloorRules.ShouldGrantPersonalMasteryCopy(true, sessionStarted, participated, slotFlawless);
        }

        private void ClearMasteryTemplates()
        {
            bossFlawlessRooms.Clear();
            bossFlawlessEligibilityByRoom.Clear();
            masteryTemplateEligibility.Clear();
            masteryTemplateTokens.Clear();
            masteryHiddenFloorTransitionTriggered = false;
            for (int i = 0; i <= MaxPeers; i++)
            {
                abbeyRemoteDwell[i] = 0f;
                secretStairsRemoteDwell[i] = 0f;
                sellPitRemoteDwell[i] = 0f;
            }
        }

        public static void BossMasteryPerPlayerPrefix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || __instance == null) return;
            if (__instance.PlayerHasTakenDamageInThisRoom) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (gm == null || dungeon == null || dungeon.data == null || dungeon.BossMasteryTokenItemId < 0) return;

            BossFlawlessRoomState state;
            plugin.bossFlawlessRooms.TryGetValue(__instance, out state);
            double dmg, armor;
            int deaths;
            bool hasVitals = plugin.TryReadSlotCumulativeVitals(0, out dmg, out armor, out deaths);
            bool down = plugin.IsSlotDownOrDeadForMastery(0);
            bool participated;
            bool damaged;
            if (state != null && state.baselineRecorded[0])
            {
                participated = state.participated[0];
                damaged = state.damaged[0];
                if (participated && !damaged && hasVitals
                    && MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                        dmg, state.baseDamage[0],
                        armor, state.baseArmor[0],
                        deaths, state.baseDeaths[0],
                        down, true, __instance.PlayerHasTakenDamageInThisRoom))
                {
                    damaged = true;
                    state.damaged[0] = true;
                }
            }
            else
            {
                participated = plugin.IsSlotConnectedInRoom(0, __instance, dungeon) && !down;
                damaged = false;
            }
            bool hostFlawless = MasteryHiddenFloorRules.IsSlotFlawlessForMastery(
                participated, damaged, false, 0, down, __instance.PlayerHasTakenDamageInThisRoom, true);
            if (!hostFlawless)
                __instance.PlayerHasTakenDamageInThisRoom = true;
        }

        public static void BossMasteryPerPlayerPostfix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || __instance == null) return;
            plugin.HandleBossMasteryCleared(__instance);
        }

        private void HandleBossMasteryCleared(RoomHandler bossRoom)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (gm == null || dungeon == null || dungeon.data == null || dungeon.BossMasteryTokenItemId < 0) return;

            BossFlawlessRoomState state;
            bossFlawlessRooms.TryGetValue(bossRoom, out state);
            if (state != null) state.cleared = true;

            bool[] flawless = new bool[MaxPeers + 1];
            bool anyRemoteFlawless = false;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                bool isHost = slot == 0;
                bool participated;
                bool damaged;
                double dmg, armor;
                int deaths;
                bool hasVitals = TryReadSlotCumulativeVitals(slot, out dmg, out armor, out deaths);
                bool down = IsSlotDownOrDeadForMastery(slot);
                if (state != null && state.baselineRecorded[slot])
                {
                    participated = state.participated[slot];
                    damaged = state.damaged[slot];
                    if (participated && !damaged && hasVitals)
                    {
                        if (MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                            dmg, state.baseDamage[slot],
                            armor, state.baseArmor[slot],
                            deaths, state.baseDeaths[slot],
                            down, isHost, bossRoom.PlayerHasTakenDamageInThisRoom))
                        {
                            damaged = true;
                            state.damaged[slot] = true;
                        }
                    }
                }
                else
                {
                    participated = IsSlotConnectedInRoom(slot, bossRoom, dungeon) && !down;
                    damaged = isHost && bossRoom.PlayerHasTakenDamageInThisRoom;
                }
                flawless[slot] = MasteryHiddenFloorRules.IsSlotFlawlessForMastery(
                    participated, damaged, false, 0, down, bossRoom.PlayerHasTakenDamageInThisRoom, isHost);
                if (!isHost && flawless[slot]) anyRemoteFlawless = true;
            }

            bossFlawlessEligibilityByRoom[bossRoom] = flawless;

            int eligibleMask = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (flawless[slot]) eligibleMask |= (1 << slot);
            LogBoth("MASTERY-PER-PLAYER room=" + (bossRoom.GetRoomName() ?? "boss")
                + " hostDamaged=" + bossRoom.PlayerHasTakenDamageInThisRoom
                + " mask=" + eligibleMask);

            bool hostFlawless = !bossRoom.PlayerHasTakenDamageInThisRoom && flawless[0];
            if (!MasteryHiddenFloorRules.ShouldSpawnRemoteOnlyMasteryTemplate(
                sessionStarted, hostFlawless, anyRemoteFlawless, dungeon.HasGivenMasteryToken))
            {
                return;
            }

            PickupObject masteryObj = PickupObjectDatabase.GetById(dungeon.BossMasteryTokenItemId);
            if (masteryObj == null) return;
            PickupState masteryState = CapturePickupState(masteryObj);
            if (masteryState == null) return;

            IntVector2 spot = ResolveMasteryPedestalSpot(bossRoom, dungeon);
            byte variant = ResolveBossPedestalVariant(dungeon);
            dungeon.HasGivenMasteryToken = true;

            string token = "mastery:" + hostFloorCounter + ":" + (++personalLootSequence);
            PersonalLootTemplate template = new PersonalLootTemplate
            {
                state = masteryState,
                token = token,
                position = spot.ToVector2() + new Vector2(0.5f, 0.5f),
                bossReward = true,
                pedestal = null,
                pedestalVariant = variant
            };
            masteryTemplateTokens.Add(token);
            masteryTemplateEligibility[token] = flawless;
            personalLootTemplates.Add(template);
            while (personalLootTemplates.Count > PersonalLootTemplateCapacity)
            {
                personalLootTemplates.RemoveAt(0);
                personalLootTemplateDrops++;
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (flawless[slot]) MaterializePersonalLoot(template, slot);
            }
            LogBoth("MASTERY-REMOTE-ONLY-SPAWN id=" + masteryState.pickupId + " at=" + template.position + " mask=" + eligibleMask);
        }

        private byte ResolveBossPedestalVariant(Dungeon dungeon)
        {
            try
            {
                if (dungeon != null && dungeon.sharedSettingsPrefab != null
                    && dungeon.sharedSettingsPrefab.ChestsForBosses != null)
                {
                    GameObject selected = dungeon.sharedSettingsPrefab.ChestsForBosses.SelectByWeight();
                    RewardPedestal prefab = selected != null ? selected.GetComponent<RewardPedestal>() : null;
                    if (prefab != null)
                    {
                        byte v = PedestalVariant(prefab);
                        if (v != 0) return v;
                    }
                }
            }
            catch (Exception) { }
            return 1;
        }

        private static IntVector2 ResolveMasteryPedestalSpot(RoomHandler bossRoom, Dungeon dungeon)
        {
            IntVector2 zero = IntVector2.Zero;
            if (bossRoom.OverrideBossPedestalLocation.HasValue)
            {
                zero = bossRoom.OverrideBossPedestalLocation.Value;
            }
            else if (!bossRoom.area.IsProceduralRoom && bossRoom.area.runtimePrototypeData != null
                && bossRoom.area.runtimePrototypeData.rewardChestSpawnPosition != IntVector2.NegOne)
            {
                zero = bossRoom.area.basePosition + bossRoom.area.runtimePrototypeData.rewardChestSpawnPosition;
            }
            else
            {
                zero = bossRoom.GetCenteredVisibleClearSpot(2, 2);
            }
            if (dungeon.tileIndices != null && dungeon.tileIndices.tilesetId != GlobalDungeonData.ValidTilesets.FORGEGEON)
            {
                IntVector2 shifted = zero + new IntVector2(1, 0);
                if (shifted.ToVector2().GetAbsoluteRoom() == bossRoom)
                {
                    return shifted;
                }
            }
            if (zero.ToVector2().GetAbsoluteRoom() != bossRoom)
            {
                return bossRoom.GetCenteredVisibleClearSpot(2, 2);
            }
            return zero;
        }

        private bool IsSlotDownOrDeadForMastery(int slot)
        {
            if (slot == 0)
            {
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                return primary == null || primary.IsGhost || primary.healthHaver == null || primary.healthHaver.IsDead;
            }
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null) return true;
            CoopLife life = GetCoopLife(slot);
            if (LifeIsDown(life.phase)) return true;
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 1) != 0) return true;
            return false;
        }

        private bool TryReadSlotCumulativeVitals(int slot, out double damageTaken, out double armorLost, out int deaths)
        {
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null)
            {
                damageTaken = vitals.damageTaken;
                armorLost = vitals.armorLost;
                deaths = vitals.deaths;
                return true;
            }
            damageTaken = 0d;
            armorLost = 0d;
            deaths = 0;
            return false;
        }

        private bool IsSlotConnectedInRoom(int slot, RoomHandler room, Dungeon dungeon)
        {
            if (room == null || dungeon == null || dungeon.data == null) return false;
            if (slot == 0)
            {
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                return primary != null && primary.CurrentRoom == room;
            }
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos || remote.floor != hostFloorCounter)
            {
                return false;
            }
            return RemoteRoomAt(remote, dungeon) == room;
        }

        private static RoomHandler RemoteRoomAt(Peer remote, Dungeon dungeon)
        {
            if (remote == null || !remote.hasPos || dungeon == null || dungeon.data == null) return null;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(remote.netPos.x), Mathf.FloorToInt(remote.netPos.y));
            if (!dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) return null;
            return dungeon.data.GetAbsoluteRoomFromPosition(cell);
        }

        private static RoomHandler ResolveHiddenFloorRoom(Component comp, Dungeon dungeon)
        {
            if (comp == null || dungeon == null || dungeon.data == null) return null;
            RoomHandler room = comp.transform.position.GetAbsoluteRoom();
            if (room != null) return room;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(comp.transform.position.x),
                Mathf.FloorToInt(comp.transform.position.y));
            return dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
        }

        partial void TryWakeCrestDoorRoom(CrestOfferingFrame frame, ref CrestDoorBinding binding)
        {
            if (binding != null || IsClient || !hosting || !sessionStarted) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            CrestDoorController[] doors = HiddenFloorCandidates<CrestDoorController>();
            for (int i = 0; i < doors.Length; i++)
            {
                CrestDoorController door = doors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(CrestDoorWire.EnvironmentKind, door) != frame.door) continue;
                Vector3 position = door.transform.position;
                if (Math.Abs(position.x - frame.x) > 1f / 16f || Math.Abs(position.y - frame.y) > 1f / 16f) continue;
                RoomHandler room = ResolveHiddenFloorRoom(door, gm.Dungeon);
                WakeHiddenFloorRoom(room, door.transform);
                RegisterCrestDoor(door, gm.Dungeon);
                CrestDoorBinding resolved = FindCrestDoor(new CrestDoorEvent { Id = frame.door, X = frame.x, Y = frame.y });
                if (resolved != null)
                {
                    binding = resolved;
                    return;
                }
            }
        }

        partial void CheckCrestOfferingRange(CrestDoorBinding binding, CrestOfferingFrame frame, Vector2 remotePos, ref bool rejected)
        {
            if (binding == null || binding.door == null) return;
            float doorSqrDist = (remotePos - new Vector2(frame.x, frame.y)).sqrMagnitude;
            float altarSqrDist = binding.door.AltarRigidbody != null
                ? (remotePos - binding.door.AltarRigidbody.UnitCenter).sqrMagnitude
                : -1f;
            float nativeDist = -1f;
            try
            {
                nativeDist = binding.door.GetDistanceToPoint(remotePos);
            }
            catch (Exception) { nativeDist = -1f; }
            rejected = !MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(doorSqrDist, altarSqrDist, nativeDist);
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

        private void TickBossFlawlessTracking(Dungeon dungeon)
        {
            if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return;
            for (int i = 0; i < dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = dungeon.data.rooms[i];
                if (room == null) continue;
                byte remoteDoorRevision;
                if (!room.IsSealed && (!remoteEntryDoorRevisions.TryGetValue(room, out remoteDoorRevision)
                    || (remoteDoorRevision & 1) == 0)) continue;
                room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear, ref bossFlawlessEnemiesScratch);
                bool hasBoss = false;
                for (int enemyIndex = 0; enemyIndex < bossFlawlessEnemiesScratch.Count; enemyIndex++)
                {
                    AIActor actor = bossFlawlessEnemiesScratch[enemyIndex];
                    if (actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss && actor.healthHaver.IsAlive)
                    {
                        hasBoss = true;
                        break;
                    }
                }
                if (!hasBoss) continue;

                BossFlawlessRoomState state;
                if (!bossFlawlessRooms.TryGetValue(room, out state))
                {
                    state = new BossFlawlessRoomState { room = room };
                    bossFlawlessRooms[room] = state;
                }
                if (state.cleared) continue;

                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    bool inRoom = IsSlotConnectedInRoom(slot, room, dungeon);
                    bool down = IsSlotDownOrDeadForMastery(slot);
                    double dmg, armor;
                    int deaths;
                    bool hasVitals = TryReadSlotCumulativeVitals(slot, out dmg, out armor, out deaths);
                    if (!state.baselineRecorded[slot])
                    {
                        if (inRoom && !down)
                        {
                            state.baselineRecorded[slot] = true;
                            state.participated[slot] = true;
                            state.baseDamage[slot] = hasVitals ? dmg : 0d;
                            state.baseArmor[slot] = hasVitals ? armor : 0d;
                            state.baseDeaths[slot] = hasVitals ? deaths : 0;
                            if (slot == 0 && room.PlayerHasTakenDamageInThisRoom)
                            {
                                state.damaged[slot] = true;
                            }
                        }
                    }
                    else if (state.participated[slot] && !state.damaged[slot])
                    {
                        if (hasVitals && MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                            dmg, state.baseDamage[slot],
                            armor, state.baseArmor[slot],
                            deaths, state.baseDeaths[slot],
                            down, slot == 0, room.PlayerHasTakenDamageInThisRoom))
                        {
                            state.damaged[slot] = true;
                        }
                        else if (down || (slot == 0 && room.PlayerHasTakenDamageInThisRoom))
                        {
                            state.damaged[slot] = true;
                        }
                    }
                }
            }
            bossFlawlessEnemiesScratch.Clear();
        }

        private void TickHiddenFloorForLivingRemotes(GameManager gm)
        {
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!TryLivingRemotePos(slot, out remote)) continue;
                hiddenFloorCache.RefreshIfNeeded(gm.Dungeon, hostFloorCounter, Time.unscaledTime, false);
                hiddenFloorHadLivingRemote = true;
                WakeOccupiedHiddenFloorRooms(gm.Dungeon);
                TickRemoteHiddenFloorEntries(gm, gm.Dungeon);
                return;
            }
            // No consumer until a living peer returns; don't carry partial stair dwell across the gap.
            if (hiddenFloorHadLivingRemote)
            {
                hiddenFloorHadLivingRemote = false;
                Array.Clear(abbeyRemoteDwell, 0, abbeyRemoteDwell.Length);
                Array.Clear(secretStairsRemoteDwell, 0, secretStairsRemoteDwell.Length);
                Array.Clear(sellPitRemoteDwell, 0, sellPitRemoteDwell.Length);
            }
        }

        private void WakeOccupiedHiddenFloorRooms(Dungeon dungeon)
        {
            for (int i = 0; i < hiddenFloorCache.CrestDoors.Length; i++)
            {
                CrestDoorController door = hiddenFloorCache.CrestDoors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(door, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, door.transform);
                    RegisterCrestDoor(door, dungeon);
                }
            }
            for (int i = 0; i < hiddenFloorCache.SecretInteractables.Length; i++)
            {
                SecretFloorInteractableController secret = hiddenFloorCache.SecretInteractables[i];
                if (secret == null || !secret.gameObject.scene.IsValid()) continue;
                RoomHandler room = secret.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(secret, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, secret.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.Fireplaces.Length; i++)
            {
                FireplaceController fp = hiddenFloorCache.Fireplaces[i];
                if (fp == null || !fp.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(fp, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, fp.transform);
                    RegisterFireplaceBinding(fp, dungeon);
                }
            }
            for (int i = 0; i < hiddenFloorCache.RatTrapdoors.Length; i++)
            {
                ResourcefulRatMinesHiddenTrapdoor trapdoor = hiddenFloorCache.RatTrapdoors[i];
                if (trapdoor == null || !trapdoor.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(trapdoor, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, trapdoor.transform);
                    BindRatTrapdoor(trapdoor);
                }
            }
            for (int i = 0; i < hiddenFloorCache.SellCells.Length; i++)
            {
                SellCellController sell = hiddenFloorCache.SellCells[i];
                if (sell == null || !sell.gameObject.scene.IsValid()) continue;
                RoomHandler room = sell.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(sell, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, sell.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.SimpleSecretSwitches.Length; i++)
            {
                SimpleSecretRoomTrigger sw = hiddenFloorCache.SimpleSecretSwitches[i];
                if (sw == null || !sw.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(sw, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, sw.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.BabyDragunJails.Length; i++)
            {
                BabyDragunJailController jail = hiddenFloorCache.BabyDragunJails[i];
                if (jail == null || !jail.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(jail, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, jail.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.DemonFaces.Length; i++)
            {
                DemonFaceController face = hiddenFloorCache.DemonFaces[i];
                if (face == null || !face.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(face, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, face.transform);
                    EnsureDemonFaceWaterBinding(face, dungeon);
                }
            }
            if (dungeon != null && dungeon.data != null && dungeon.data.rooms != null)
            {
                for (int i = 0; i < dungeon.data.rooms.Count; i++)
                {
                    RoomHandler room = dungeon.data.rooms[i];
                    if (room == null || room.area == null) continue;
                    if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SPECIAL
                        && room.area.PrototypeRoomName == "Black Market"
                        && AnyLivingRemoteInRoom(room, dungeon))
                    {
                        WakeHiddenFloorRoom(room, room.hierarchyParent);
                    }
                }
            }
        }

        private bool AnyLivingRemoteInRoom(RoomHandler room, Dungeon dungeon)
        {
            if (room == null) return false;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos || remote.floor != hostFloorCounter)
                    continue;
                if (IsSlotDownOrDeadForMastery(slot)) continue;
                if (RemoteRoomAt(remote, dungeon) == room) return true;
            }
            return false;
        }

        private void WakeHiddenFloorRoom(RoomHandler room, Transform target)
        {
            if (room != null && room.SetRoomActive(true))
            {
                LogBoth("Woke hidden floor room " + room.GetRoomName() + " for remote interaction.");
            }
            Transform node = target;
            while (node != null)
            {
                if (!node.gameObject.activeSelf)
                {
                    node.gameObject.SetActive(true);
                }
                node = node.parent;
            }
        }

        private void TickRemoteHiddenFloorEntries(GameManager gm, Dungeon dungeon)
        {
            if (hostFloorLoading || masteryHiddenFloorTransitionTriggered
                || settlementPending || settlementFinalized
                || HostResumeRosterPending || hostCheckpointBarrier != null || hostContinuationPending)
            {
                Array.Clear(abbeyRemoteDwell, 0, abbeyRemoteDwell.Length);
                Array.Clear(secretStairsRemoteDwell, 0, secretStairsRemoteDwell.Length);
                Array.Clear(sellPitRemoteDwell, 0, sellPitRemoteDwell.Length);
                return;
            }

            uint abbeySeenMask = 0u;
            for (int i = 0; i < hiddenFloorCache.CrestDoors.Length; i++)
            {
                CrestDoorController door = hiddenFloorCache.CrestDoors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                bool isOpen = MasteryCrestOpenField != null && (bool)MasteryCrestOpenField.GetValue(door);
                FsmBool cryo = MasteryCrestCryoField != null ? MasteryCrestCryoField.GetValue(door) as FsmBool : null;
                bool cryoLocked = cryo != null && cryo.Value;
                bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                    true, sessionStarted, cryoLocked, gm.IsLoadingLevel || hostFloorLoading, masteryHiddenFloorTransitionTriggered);
                if (!canTrigger || !isOpen) continue;

                Vector2 stairsPos = door.specRigidbody != null ? door.specRigidbody.UnitCenter : (Vector2)door.transform.position;
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    Peer remote;
                    if (!TryLivingRemotePos(slot, out remote)) continue;
                    float sqrDist = ((Vector2)remote.netPos - stairsPos).sqrMagnitude;
                    if (MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(canTrigger, isOpen, isOpen, false, sqrDist, 2.56f))
                    {
                        abbeySeenMask |= (1u << slot);
                        abbeyRemoteDwell[slot] += Time.unscaledDeltaTime;
                        if (abbeyRemoteDwell[slot] >= 0.45f)
                        {
                            masteryHiddenFloorTransitionTriggered = true;
                            Pixelator.Instance.FadeToBlack(0.5f);
                            GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.CATHEDRALGEON);
                            gm.DelayedLoadCustomLevel(0.5f, "tt_cathedral");
                            LogBoth("REMOTE-HIDDEN-ENTRY Abbey triggered by slot=" + slot);
                            return;
                        }
                    }
                }
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if ((abbeySeenMask & (1u << slot)) == 0u) abbeyRemoteDwell[slot] = 0f;
            }

            uint secretStairsSeenMask = 0u;
            for (int i = 0; i < hiddenFloorCache.SecretInteractables.Length; i++)
            {
                SecretFloorInteractableController secret = hiddenFloorCache.SecretInteractables[i];
                if (secret == null || !secret.gameObject.scene.IsValid() || string.IsNullOrEmpty(secret.targetLevelName)) continue;
                bool validForUse = MasterySecretValidMethod != null && (bool)MasterySecretValidMethod.Invoke(secret, null);
                bool hasOpened = !secret.IsResourcefulRatPit
                    || (MasterySecretOpenedField != null && (bool)MasterySecretOpenedField.GetValue(secret));
                bool isLoading = MasterySecretLoadingField != null && (bool)MasterySecretLoadingField.GetValue(secret);
                FsmBool cryo = MasterySecretCryoField != null ? MasterySecretCryoField.GetValue(secret) as FsmBool : null;
                bool cryoLocked = cryo != null && cryo.Value;
                bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                    true, sessionStarted, cryoLocked, gm.IsLoadingLevel || hostFloorLoading, masteryHiddenFloorTransitionTriggered);
                if (!canTrigger) continue;

                Vector2 entryPos = secret.specRigidbody != null ? secret.specRigidbody.UnitCenter : (Vector2)secret.transform.position;
                float maxSqrDist = secret.IsResourcefulRatPit ? 2.56f : 2.25f;
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    Peer remote;
                    if (!TryLivingRemotePos(slot, out remote)) continue;
                    float sqrDist = ((Vector2)remote.netPos - entryPos).sqrMagnitude;
                    if (MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(canTrigger, validForUse, hasOpened, isLoading, sqrDist, maxSqrDist))
                    {
                        secretStairsSeenMask |= (1u << slot);
                        secretStairsRemoteDwell[slot] += Time.unscaledDeltaTime;
                        PlayerVitals vitals;
                        bool falling = playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 2) != 0;
                        float requiredDwell = falling ? 0f : (secret.IsResourcefulRatPit ? 0.25f : 0.45f);
                        if (secretStairsRemoteDwell[slot] >= requiredDwell)
                        {
                            masteryHiddenFloorTransitionTriggered = true;
                            if (MasterySecretLoadingField != null) MasterySecretLoadingField.SetValue(secret, true);
                            Pixelator.Instance.FadeToBlack(0.35f);
                            gm.DelayedLoadCustomLevel(0.35f, secret.targetLevelName);
                            LogBoth("REMOTE-HIDDEN-ENTRY SecretFloor target=" + secret.targetLevelName + " slot=" + slot);
                            return;
                        }
                    }
                }
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if ((secretStairsSeenMask & (1u << slot)) == 0u) secretStairsRemoteDwell[slot] = 0f;
            }

            if (dungeon.tileIndices != null && dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CATACOMBGEON)
            {
                uint sellPitSeenMask = 0u;
                for (int i = 0; i < hiddenFloorCache.SellCells.Length; i++)
                {
                    SellCellController sell = hiddenFloorCache.SellCells[i];
                    if (sell == null || !sell.gameObject.scene.IsValid()) continue;
                    bool exploded = MasterySellExplodedField != null && (bool)MasterySellExplodedField.GetValue(sell);
                    bool grateBroken = sell.CellTopSprite == null
                        || (sell.CellTopSprite.CurrentSprite != null
                            && sell.CellTopSprite.CurrentSprite.name == sell.ExplodedSellSpriteName);
                    bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                        true, sessionStarted, false, gm.IsLoadingLevel || hostFloorLoading, masteryHiddenFloorTransitionTriggered);
                    if (!canTrigger || !exploded || !grateBroken) continue;

                    int w = MasterySellWidthMethod != null ? (int)MasterySellWidthMethod.Invoke(sell, null) : 3;
                    int h = MasterySellHeightMethod != null ? (int)MasterySellHeightMethod.Invoke(sell, null) : 3;
                    Vector3 basePos = sell.transform.position;
                    float minX = basePos.x + 1f;
                    float maxX = basePos.x + w;
                    float minY = basePos.y;
                    float maxY = basePos.y + h;

                    for (int slot = 1; slot <= MaxPeers; slot++)
                    {
                        Peer remote;
                        if (!TryLivingRemotePos(slot, out remote)) continue;
                        PlayerVitals vitals;
                        bool falling = playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 2) != 0;
                        if (MasteryHiddenFloorRules.ShouldTriggerRemotePitEntry(
                            canTrigger, exploded && grateBroken, true, true, false,
                            remote.netPos.x, remote.netPos.y, minX, maxX, minY, maxY))
                        {
                            sellPitSeenMask |= (1u << slot);
                            if (!falling)
                            {
                                sellPitRemoteDwell[slot] += Time.unscaledDeltaTime;
                                if (sellPitRemoteDwell[slot] < 2.0f) continue;
                            }
                            sellPitRemoteDwell[slot] = 0f;
                            masteryHiddenFloorTransitionTriggered = true;
                            Pixelator.Instance.FadeToBlack(0.5f, false, 0.5f);
                            gm.DelayedLoadCustomLevel(0.5f, "tt_nakatomi");
                            LogBoth("REMOTE-HIDDEN-ENTRY RnGDept triggered by slot=" + slot + " falling=" + falling);
                            return;
                        }
                    }
                }
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    if ((sellPitSeenMask & (1u << slot)) == 0u) sellPitRemoteDwell[slot] = 0f;
                }
            }

            for (int i = 0; i < hiddenFloorCache.HellDragZones.Length; i++)
            {
                HellDragZoneController hell = hiddenFloorCache.HellDragZones[i];
                if (hell == null || !hell.gameObject.scene.IsValid()) continue;
                bool holeActive = MasteryHellHoleActiveField != null && (bool)MasteryHellHoleActiveField.GetValue(hell);
                bool hasVisited = GameStatsManager.HasInstance
                    && GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.TIMES_REACHED_BULLET_HELL) >= 1f;
                bool paradoxUnlockDrag = gm.PrimaryPlayer != null
                    && gm.PrimaryPlayer.characterIdentity == PlayableCharacters.Eevee
                    && GameStatsManager.HasInstance
                    && GameStatsManager.Instance.AllCorePastsBeaten()
                    && !GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED);
                bool firstTimeEligible = (!hasVisited || paradoxUnlockDrag)
                    && hell.specRigidbody != null && hell.specRigidbody.OnEnterTrigger != null;
                FsmBool cryo = MasteryHellCryoField != null ? MasteryHellCryoField.GetValue(hell) as FsmBool : null;
                bool cryoLocked = cryo != null && cryo.Value;
                bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                    true, sessionStarted, cryoLocked, gm.IsLoadingLevel || hostFloorLoading, masteryHiddenFloorTransitionTriggered);
                if (!canTrigger) continue;

                Vector2 holePos = (holeActive && hell.HoleObject != null)
                    ? (Vector2)hell.HoleObject.transform.position
                    : (hell.specRigidbody != null ? hell.specRigidbody.UnitCenter : (Vector2)hell.transform.position);
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    Peer remote;
                    if (!TryLivingRemotePos(slot, out remote)) continue;
                    float sqrDist = ((Vector2)remote.netPos - holePos).sqrMagnitude;
                    if (MasteryHiddenFloorRules.ShouldTriggerRemoteHellEntry(
                        canTrigger, holeActive, !firstTimeEligible, sqrDist, 6.25f))
                    {
                        masteryHiddenFloorTransitionTriggered = true;
                        if (MasteryHellHoleActiveField != null) MasteryHellHoleActiveField.SetValue(hell, false);
                        Pixelator.Instance.FadeToBlack(0.5f);
                        GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.HELLGEON);
                        gm.DelayedLoadNextLevel(0.5f);
                        LogBoth("REMOTE-HIDDEN-ENTRY BulletHell triggered by slot=" + slot);
                        return;
                    }
                }
            }
        }

        private bool TryLivingRemotePos(int slot, out Peer remote)
        {
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos
                || remote.floor != hostFloorCounter || remote.lastRx >= PeerTimeout
                || Time.unscaledTime - remote.lastPacketTime > 1.5f)
            {
                remote = null;
                return false;
            }
            if (IsSlotDownOrDeadForMastery(slot)) return false;
            return true;
        }

        private static void EnsureDemonFaceWaterBinding(DemonFaceController face, Dungeon dungeon)
        {
            if (face == null || dungeon == null) return;
            for (int i = 0; i < demonFaceWaterBindings.Count; i++)
            {
                DemonFaceWaterBinding existing = demonFaceWaterBindings[i];
                if (existing != null && existing.Face == face && existing.Dungeon == dungeon) return;
            }
            demonFaceWaterBindings.Add(new DemonFaceWaterBinding
            {
                Face = face,
                Dungeon = dungeon,
                Id = EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face)
            });
        }

        private static bool SharedRatSolutionHashPrefix(ref int __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldUseSharedRatSolutionHash(
                plugin.sessionStarted, plugin.wireSessionId != Guid.Empty))
            {
                return true;
            }
            __result = MasteryHiddenFloorRules.ComputeSharedRatSolutionHash(plugin.wireSessionId.ToByteArray());
            return false;
        }

        // #2293: 切层竞态下 TeleporterController.portalVFX 可能已随旧层销毁，防止 HandleTeleport 协程抛出空引用异常。
        private static bool TeleporterSetReturnActivePrefix(TeleporterController __instance)
        {
            if (__instance == null || __instance.portalVFX == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.IsLoadingLevel) return false;
            return true;
        }

        private static void TeleporterTeammateActivatePostfix(TeleporterController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || MasteryTeleporterRoomField == null)
                return;
            // The updating controller can be the old fallback, not the hierarchy's current pad.
            plugin.ReconcileMapTeleporter(MasteryTeleporterRoomField.GetValue(__instance) as RoomHandler);
        }

        private int mapPadLookups, mapPadSceneScans;
        private long mapPadLookupTicks;

        private const float MapPadMissRetrySeconds = 0.5f;

        // A pad can be discovered long before activation or the icon refresh can finish.
        // A managed null is a timed miss; a destroyed Unity object invalidates immediately.
        private sealed class MapPadBinding
        {
            public TeleporterController pad;
            public Transform parent, hierarchy;
            public int childCount;
            public float retryAt;
            public GameObject refreshedIcon;
        }

        private readonly Dictionary<RoomHandler, MapPadBinding> mapPadBindings =
            new Dictionary<RoomHandler, MapPadBinding>();

        private static int MapPadChildCount(RoomHandler room)
        {
            return room.hierarchyParent == null ? -1 : room.hierarchyParent.childCount;
        }

        private MapPadBinding CachedMapPad(RoomHandler room)
        {
            MapPadBinding binding;
            if (!mapPadBindings.TryGetValue(room, out binding)
                || room.hierarchyParent != binding.hierarchy || MapPadChildCount(room) != binding.childCount)
                return null;
            if (ReferenceEquals(binding.pad, null))
                return Time.unscaledTime < binding.retryAt ? binding : null;
            if (binding.pad == null || binding.pad.transform.parent != binding.parent
                || MasteryTeleporterRoomField.GetValue(binding.pad) != room) return null;
            return binding;
        }

        private MapPadBinding DiscoverMapPad(RoomHandler room)
        {
            bool profile = profileEnabled;
            long started = profile ? profileClock.ElapsedTicks : 0L;
            if (profile) mapPadLookups++;
            TeleporterController pad = room.hierarchyParent == null ? null
                : room.hierarchyParent.GetComponentInChildren<TeleporterController>(true);
            if (pad == null)
            {
                if (profile) mapPadSceneScans++;
                List<TeleporterController> pads = room.GetComponentsInRoom<TeleporterController>();
                if (pads != null && pads.Count > 0) pad = pads[0];
            }
            if (profile) mapPadLookupTicks += profileClock.ElapsedTicks - started;
            if (pad == null || MasteryTeleporterRoomField == null
                || MasteryTeleporterRoomField.GetValue(pad) != room) pad = null;

            Transform parent = pad == null ? null : pad.transform.parent;
            MapPadBinding binding;
            if (!mapPadBindings.TryGetValue(room, out binding)
                || !ReferenceEquals(binding.pad, pad) || binding.parent != parent)
            {
                binding = new MapPadBinding { pad = pad, parent = parent };
                mapPadBindings[room] = binding;
            }
            binding.hierarchy = room.hierarchyParent;
            binding.childCount = MapPadChildCount(room);
            if (pad == null) binding.retryAt = Time.unscaledTime + MapPadMissRetrySeconds;
            return binding;
        }

        // A visible room alone returns TeleportersActive even with no registered/active pad.
        private bool HasActiveMapTeleporter(RoomHandler room, bool tutorial)
        {
            Minimap map = Minimap.Instance;
            GameObject icon;
            if (map == null || !map.RoomToTeleportMap.TryGetValue(room, out icon) || icon == null
                || MasteryTeleporterActivatedField == null) return false;
            // Always revalidate selection and dispatch. A nested or count-neutral attachment
            // can escape the cheap hierarchy stamp; publish it for the next eligible repair.
            TeleporterController pad = DiscoverMapPad(room).pad;
            return pad != null && (tutorial || (room.TeleportersActive
                && (bool)MasteryTeleporterActivatedField.GetValue(pad)));
        }

        // Dormant pads never run Update. Reconcile the icon independently of the activation
        // animation; a late registration can install an inactive icon after the reveal.
        private void ReconcileMapTeleporter(RoomHandler room)
        {
            if (!sessionStarted || room == null || !room.RevealedOnMap || room.IsSecretRoom
                || MasteryTeleporterActivatedField == null || MasteryTeleporterActivateMethod == null
                || MasteryMinimapUpdateTeleporterIconMethod == null) return;
            Minimap map = Minimap.Instance;
            GameObject icon;
            if (map == null || !map.RoomToTeleportMap.TryGetValue(room, out icon) || icon == null) return;

            MapPadBinding binding = CachedMapPad(room);
            if (binding != null && (binding.pad == null || (binding.refreshedIcon == icon
                && room.forceTeleportersActive && icon.activeSelf
                && (bool)MasteryTeleporterActivatedField.GetValue(binding.pad)))) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null
                || gunSoulReset != null || gunSoulWorldRecovering || (IsClient && ClientRecoveryBlocked)
                || !IsNetworkRoomAuthoritativelyCleared(room)) return;
            PlayerController[] locals = gm.AllPlayers;
            if (locals != null)
                for (int i = 0; i < locals.Length; i++)
                    if (locals[i] != null && locals[i].IsInCombat) return;
            try
            {
                if (binding == null) binding = DiscoverMapPad(room);
                TeleporterController pad = binding.pad;
                if (pad == null) return;
                // Even an already visible icon needs its pending refresh after a UI block.
                binding.refreshedIcon = null;
                if (!(bool)MasteryTeleporterActivatedField.GetValue(pad))
                {
                    MasteryTeleporterActivateMethod.Invoke(pad, null);
                    if (!(bool)MasteryTeleporterActivatedField.GetValue(pad)) return;
                }

                room.forceTeleportersActive = true;
                if (map.TemporarilyPreventMinimap || (GameUIRoot.Instance != null
                    && GameUIRoot.Instance.DisplayingConversationBar)) return;
                if (!icon.activeSelf) icon.SetActive(true);
                MasteryMinimapUpdateTeleporterIconMethod.Invoke(map, new object[] { room });
                binding.refreshedIcon = icon;
            }
            catch (Exception error)
            {
                // A partially constructed pad must not abort the room-state pass.
                if (Time.unscaledTime < nextTeleporterReconcileLogAt) return;
                nextTeleporterReconcileLogAt = Time.unscaledTime + 5f;
                LogBoth("Map teleporter not ready: " + error.Message);
            }
        }

        private static bool DemonFaceWaterBeamPrefix(DemonFaceController __instance, BasicBeamController __0)
        {
            if (__instance == null || __0 == null) return true;
            EtgMultiplayerPlugin plugin = Instance;
            bool hasWater = __0.projectile != null
                && (__0.projectile.damageTypes | CoreDamageTypes.Water) == __0.projectile.damageTypes;
            if (MasteryHiddenFloorRules.ShouldInterceptClientDemonFaceWaterBeam(
                plugin != null && plugin.IsClient, plugin != null && plugin.sessionStarted, hasWater))
            {
                SubmitDemonFaceWater(__instance);
                return false;
            }
            return true;
        }

        private static void WakeDemonFaceBeforeWaterRequestPrefix(EtgMultiplayerPlugin __instance, DemonFaceWaterEvent value)
        {
            if (__instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            bool alreadyBound = false;
            for (int i = 0; i < demonFaceWaterBindings.Count; i++)
            {
                DemonFaceWaterBinding binding = demonFaceWaterBindings[i];
                if (binding != null && binding.Face != null && binding.Dungeon == gm.Dungeon && binding.Id == value.Id)
                {
                    alreadyBound = true;
                    break;
                }
            }
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, alreadyBound))
            {
                return;
            }
            DemonFaceController[] faces = HiddenFloorCandidates<DemonFaceController>();
            for (int i = 0; i < faces.Length; i++)
            {
                DemonFaceController face = faces[i];
                if (face == null || !face.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face) != value.Id) continue;
                RoomHandler room = ResolveHiddenFloorRoom(face, gm.Dungeon);
                __instance.WakeHiddenFloorRoom(room, face.transform);
                EnsureDemonFaceWaterBinding(face, gm.Dungeon);
                return;
            }
        }

        private static void WakeSleepingShrinePostfix(EtgMultiplayerPlugin __instance, Component __result)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || __result == null || __result.gameObject.activeInHierarchy)
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(__result, gm.Dungeon), __result.transform);
        }

        private static void FindSleepingChestCarrySourcePostfix(EtgMultiplayerPlugin __instance, int id,
            Vector2 position, ref Chest __result)
        {
            if (__instance == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            Chest[] chests = HiddenFloorCandidates<Chest>();
            for (int i = 0; i < chests.Length; i++)
            {
                Chest chest = chests[i];
                if (chest == null || !chest.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentChest, chest) != id) continue;
                Vector2 actual = chest.transform.position;
                if (Math.Abs(actual.x - position.x) > 1.5f
                    || Math.Abs(actual.y - position.y) > 1.5f) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
                __result = chest;
                return;
            }
            MirrorController[] mirrors = HiddenFloorCandidates<MirrorController>();
            for (int i = 0; i < mirrors.Length; i++)
            {
                MirrorController mirror = mirrors[i];
                if (mirror == null || !mirror.gameObject.scene.IsValid() || mirror.ChestSprite != null) continue;
                Vector2 mirrorPos = mirror.transform.position;
                if (!MasteryHiddenFloorRules.IsNearExpectedMirrorChestPosition(
                    mirrorPos.x, mirrorPos.y, position.x, position.y))
                {
                    continue;
                }
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(mirror, gm.Dungeon), mirror.transform);
                if (MasteryMirrorStartMethod != null)
                {
                    try { MasteryMirrorStartMethod.Invoke(mirror, null); }
                    catch (Exception e) { __instance.LogBoth("Mirror wake Start failed: " + e.Message); }
                }
                if (mirror.ChestSprite == null) continue;
                Chest chest = mirror.ChestSprite.GetComponent<Chest>();
                if (chest == null || EnvironmentId(EnvironmentChest, chest) != id) continue;
                Vector2 actual = chest.transform.position;
                if (Math.Abs(actual.x - position.x) > 1.5f
                    || Math.Abs(actual.y - position.y) > 1.5f)
                {
                    continue;
                }
                __result = chest;
                return;
            }
        }

        private static void FindSleepingTruthChestPostfix(int id, ref Chest __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            Chest[] chests = HiddenFloorCandidates<Chest>();
            for (int i = 0; i < chests.Length; i++)
            {
                Chest chest = chests[i];
                if (chest == null || !chest.gameObject.scene.IsValid() || !chest.IsTruthChest) continue;
                if (EnvironmentId(EnvironmentChest, chest) != id) continue;
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
                __result = chest;
                return;
            }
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

        private static void WakeRatTrapdoorBeforeRequestPrefix(EtgMultiplayerPlugin __instance, RatTrapdoorMessage value)
        {
            if (__instance == null || value == null) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                __instance.ratTrapdoors.ContainsKey(value.Id)))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            ResourcefulRatMinesHiddenTrapdoor[] doors = HiddenFloorCandidates<ResourcefulRatMinesHiddenTrapdoor>();
            for (int i = 0; i < doors.Length; i++)
            {
                ResourcefulRatMinesHiddenTrapdoor door = doors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(RatTrapdoorWire.EnvironmentKind, door) != value.Id) continue;
                RoomHandler room = ResolveHiddenFloorRoom(door, gm.Dungeon);
                __instance.WakeHiddenFloorRoom(room, door.transform);
                __instance.BindRatTrapdoor(door);
                return;
            }
        }

        private static void WakeSellCellBeforePickupDropPrefix(EtgMultiplayerPlugin __instance, PeerHandle source)
        {
            if (__instance == null || !__instance.hosting || !__instance.sessionStarted || __instance.IsClient) return;
            Peer connection;
            if (!__instance.peers.TryGetValue(source, out connection) || connection == null || connection.assignedSlot <= 0) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            RoomHandler remoteRoom = RemoteRoomAt(connection, gm.Dungeon);
            if (remoteRoom == null) return;
            __instance.WakeSellCellsInRoom(HiddenFloorCandidates<SellCellController>(), remoteRoom, gm.Dungeon);
        }

        private void WakeSellCellsInRoom(SellCellController[] cells, RoomHandler remoteRoom, Dungeon dungeon)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                SellCellController sell = cells[i];
                if (sell == null || !sell.gameObject.scene.IsValid()) continue;
                RoomHandler sellRoom = sell.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(sell, dungeon);
                if (sellRoom == remoteRoom)
                {
                    WakeHiddenFloorRoom(sellRoom, sell.transform);
                }
            }
        }

        private static void TryResolveSleepingDoorObjectPostfix(EtgMultiplayerPlugin __instance,
            object target, bool __result)
        {
            if (!__result || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted) return;
            BraveBehaviour door = (BraveBehaviour)target;
            if (door.gameObject.activeInHierarchy) return;
            RoomHandler room = ResolveHiddenFloorRoom(door, GameManager.Instance.Dungeon);
            __instance.WakeHiddenFloorRoom(room, door.transform);
        }

        private static void SettleInactiveDoorUnlockPostfix(object target)
        {
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null && interactableLock.gameObject != null
                && !interactableLock.gameObject.activeInHierarchy && !interactableLock.IsLocked)
            {
                if (interactableLock.spriteAnimator != null)
                {
                    interactableLock.spriteAnimator.AnimationCompleted = null;
                    interactableLock.spriteAnimator.Stop();
                }
                interactableLock.gameObject.SetActive(false);
                return;
            }
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null && door.gameObject != null
                && !door.gameObject.activeInHierarchy && !door.isLocked)
            {
                if (door.LockAnimator != null)
                {
                    door.LockAnimator.AnimationCompleted = null;
                    door.LockAnimator.Stop();
                    if (door.LockAnimator.gameObject != null) door.LockAnimator.gameObject.SetActive(false);
                }
                if (door.ChainsAnimator != null)
                {
                    door.ChainsAnimator.AnimationCompleted = null;
                    door.ChainsAnimator.Stop();
                    if (door.ChainsAnimator.gameObject != null) door.ChainsAnimator.gameObject.SetActive(false);
                }
            }
        }

        private static void WakeSecretWallsBeforeHostBlankPrefix(EtgMultiplayerPlugin __instance, PendingBlankReplay pending)
        {
            if (__instance == null || pending == null) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSecretWallsForHostBlank(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, pending.breaksWalls))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(pending.center.x), Mathf.FloorToInt(pending.center.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) return;
            RoomHandler blankRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (blankRoom == null) return;

            __instance.WakeHiddenFloorRoom(blankRoom, null);
            MajorBreakable[] breakables = HiddenFloorCandidates<MajorBreakable>();
            for (int i = 0; i < breakables.Length; i++)
            {
                MajorBreakable mb = breakables[i];
                if (mb == null || !mb.gameObject.scene.IsValid() || !mb.IsSecretDoor || mb.gameObject.activeInHierarchy) continue;
                if (ResolveHiddenFloorRoom(mb, gm.Dungeon) == blankRoom)
                {
                    __instance.WakeHiddenFloorRoom(blankRoom, mb.transform);
                }
            }
        }

        private static void WakeFireplaceBeforeRequestPrefix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            if (__instance == null || packet == null || __instance.IsClient || !__instance.hosting) return;
            if (!__instance.EnvironmentSceneReady()) return;
            FireplaceEvent value = new FireplaceEvent();
            if (!FireplaceWire.TryRead(packet, Magic, ProtocolRevision, true, out value)) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                true, __instance.sessionStarted, FindFireplaceBinding(value) != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            FireplaceController[] fps = HiddenFloorCandidates<FireplaceController>();
            for (int i = 0; i < fps.Length; i++)
            {
                FireplaceController fp = fps[i];
                if (fp == null || !fp.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(FireplaceWire.EnvironmentKind, fp) != value.Id) continue;
                Vector3 position = fp.transform.position;
                if (Math.Abs(position.x - value.X) > 1f / 16f || Math.Abs(position.y - value.Y) > 1f / 16f) continue;
                RoomHandler room = ResolveHiddenFloorRoom(fp, gm.Dungeon);
                __instance.WakeHiddenFloorRoom(room, fp.transform);
                RegisterFireplaceBinding(fp, gm.Dungeon);
            }
        }

        private static void FindSleepingSimpleSecretSwitchPostfix(int id, Vector2 position, ref SimpleSecretRoomTrigger __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __result != null) return;
            bool hostWake = MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __result != null);
            if (!hostWake && !plugin.IsClient) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            SimpleSecretRoomTrigger nearest = null;
            float best = 4f;
            SimpleSecretRoomTrigger[] switches = HiddenFloorCandidates<SimpleSecretRoomTrigger>();
            for (int i = 0; i < switches.Length; i++)
            {
                SimpleSecretRoomTrigger sw = switches[i];
                if (sw == null || !sw.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, sw) == id)
                {
                    nearest = sw;
                    break;
                }
                float sq = ((Vector2)sw.transform.position - position).sqrMagnitude;
                if (sq <= best)
                {
                    best = sq;
                    nearest = sw;
                }
            }
            if (nearest != null)
            {
                if (hostWake)
                    plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
                __result = nearest;
            }
        }

        private static void FindSleepingBabyDragunJailPostfix(int id, Vector2 position, ref BabyDragunJailController __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            BabyDragunJailController nearest = null;
            float best = 4f;
            BabyDragunJailController[] jails = HiddenFloorCandidates<BabyDragunJailController>();
            for (int i = 0; i < jails.Length; i++)
            {
                BabyDragunJailController jail = jails[i];
                if (jail == null || !jail.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, jail) == id)
                {
                    nearest = jail;
                    break;
                }
                float sq = ((Vector2)jail.transform.position - position).sqrMagnitude;
                if (sq <= best)
                {
                    best = sq;
                    nearest = jail;
                }
            }
            if (nearest != null)
            {
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
                __result = nearest;
            }
        }

        private static bool ForgeClearBossFlagPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __state)
        {
            __state = false;
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted || packet == null || packet.Length < 20)
                return true;
            if (packet[5] != 0) return true;
            int rawFlag = BitConverter.ToInt32(packet, 16);
            if (MasteryHiddenFloorRules.IsSecretBulletManFlag(rawFlag))
            {
                __instance.RefreshBossFlagProgressRun();
                if (BitConverter.ToUInt32(packet, 12) == __instance.localOriginBinding)
                {
                    uint secretEventId = BitConverter.ToUInt32(packet, 8);
                    if (!__instance.appliedBossFlagProgress.Contains(secretEventId) && GameStatsManager.HasInstance)
                    {
                        GameStatsManager.Instance.SetNextFlag(
                            GungeonFlags.SECRET_BULLETMAN_SEEN_01,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_02,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_03,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_04,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_05);
                        __instance.appliedBossFlagProgress.Add(secretEventId);
                    }
                    byte[] acknowledgment = new byte[12];
                    Array.Copy(packet, 0, acknowledgment, 0, 12);
                    acknowledgment[4] = MsgBossFlagProgressAck;
                    __instance.SendWorldPacket(acknowledgment, __instance.manualPeer);
                }
                return false;
            }
            if (BitConverter.ToUInt32(packet, 12) != __instance.localOriginBinding) return true;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            __state = !__instance.appliedBossFlagProgress.Contains(eventId);
            return true;
        }

        private static void ForgeClearBossFlagPostfix(EtgMultiplayerPlugin __instance, byte[] packet, bool __state)
        {
            if (!__state || __instance == null || !__instance.IsClient || !__instance.sessionStarted || packet == null || packet.Length < 20)
                return;
            GungeonFlags flag = (GungeonFlags)BitConverter.ToInt32(packet, 16);
            bool isDragunKill = flag == GungeonFlags.BOSSKILLED_DRAGUN || flag == GungeonFlags.BOSSKILLED_HIGHDRAGUN;
            if (!isDragunKill) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || !GameStatsManager.HasInstance) return;

            bool alreadyCredited = __instance.localForgeClearCreditedFloors.Contains(__instance.myFloor);
            bool creditedAny = false;
            if (MasteryHiddenFloorRules.ShouldAwardClientStartingGunFlag(
                true, true, isDragunKill, gm.PrimaryPlayer.HasFiredNonStartingGun, alreadyCredited))
            {
                GameStatsManager.Instance.SetFlag(GungeonFlags.ACHIEVEMENT_STARTING_GUN, true);
                creditedAny = true;
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientEnchantedGunAchievement(
                true, true, isDragunKill, gm.PrimaryPlayer.CharacterUsesRandomGuns, alreadyCredited))
            {
                if (gm.platformInterface != null)
                    gm.platformInterface.AchievementUnlock(Achievement.COMPLETE_GAME_WITH_ENCHANTED_GUN);
                creditedAny = true;
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientChallengeModeAchievement(
                true, true, isDragunKill, ChallengeManager.CHALLENGE_MODE_ACTIVE, alreadyCredited))
            {
                if (gm.platformInterface != null)
                    gm.platformInterface.AchievementUnlock(Achievement.COMPLETE_GAME_WITH_CHALLENGE_MODE);
                creditedAny = true;
            }

            bool hasActiveCompanion = false;
            bool hasSuperSpaceTurtle = false;
            if (gm.PrimaryPlayer.passiveItems != null)
            {
                for (int i = 0; i < gm.PrimaryPlayer.passiveItems.Count; i++)
                {
                    CompanionItem companionItem = gm.PrimaryPlayer.passiveItems[i] as CompanionItem;
                    if (companionItem == null || !companionItem.ExtantCompanion) continue;
                    hasActiveCompanion = true;
                    CompanionController cc = companionItem.ExtantCompanion.GetComponent<CompanionController>();
                    if (cc != null && cc.companionID == CompanionController.CompanionIdentifier.SUPER_SPACE_TURTLE)
                    {
                        hasSuperSpaceTurtle = true;
                    }
                }
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientCompanionSunlightSpearFlag(
                true, true, isDragunKill, hasActiveCompanion, alreadyCredited))
            {
                GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);
                creditedAny = true;
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientDragunWithTurtleFlag(
                true, true, isDragunKill, hasSuperSpaceTurtle, alreadyCredited))
            {
                GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_DRAGUN_WITH_TURTLE, true);
                creditedAny = true;
            }
            if (creditedAny)
            {
                __instance.localForgeClearCreditedFloors.Add(__instance.myFloor);
            }
        }

        private static int CountSecretBulletManFlags()
        {
            if (!GameStatsManager.HasInstance) return 0;
            int count = 0;
            for (int i = 0; i < SecretBulletManFlags.Length; i++)
            {
                if (GameStatsManager.Instance.GetFlag(SecretBulletManFlags[i])) count++;
            }
            return count;
        }

        private static void SecretBulletManUpdatePrefix(ref int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || !GameStatsManager.HasInstance)
            {
                __state = -1;
                return;
            }
            __state = CountSecretBulletManFlags();
        }

        private static void SecretBulletManUpdatePostfix(int __state)
        {
            if (__state < 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !GameStatsManager.HasInstance) return;
            int after = CountSecretBulletManFlags();
            int unlocked = MasteryHiddenFloorRules.SelectNewlyUnlockedSecretBulletManFlagIndex(__state, after);
            if (MasteryHiddenFloorRules.ShouldPublishSparedSecretBulletMan(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, unlocked))
            {
                PublishSharedBossProgress(SecretBulletManFlags[unlocked - 1]);
            }
        }

        private static T FindSleepingEnvTarget<T>(byte envKind, int id, Vector2 position, float maxSqrDistance,
            bool allowNearestFallback) where T : Component
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, false))
            {
                return null;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;

            T nearest = null;
            float best = maxSqrDistance;
            T[] candidates = HiddenFloorCandidates<T>();
            for (int i = 0; i < candidates.Length; i++)
            {
                T item = candidates[i];
                if (item == null || item.transform == null || !item.gameObject.scene.IsValid()) continue;
                float sq = ((Vector2)item.transform.position - position).sqrMagnitude;
                if (!allowNearestFallback && sq > maxSqrDistance) continue;
                if (EnvironmentId(envKind, item) == id)
                {
                    plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(item, gm.Dungeon), item.transform);
                    return item;
                }
                if (allowNearestFallback && sq <= best)
                {
                    best = sq;
                    nearest = item;
                }
            }
            if (nearest != null)
            {
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
            }
            return nearest;
        }

        private static void FindSleepingHangingPostfix(int id, Vector2 position, ref HangingObjectController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<HangingObjectController>(EnvironmentTrap, id, position, 64f, false);
        }

        private static void FindSleepingTrapPostfix(int id, Vector2 position, ref BasicTrapController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<BasicTrapController>(EnvironmentTrap, id, position, 64f, false);
        }

        private static void FindSleepingCrushDoorPostfix(int id, Vector2 position, ref ForgeCrushDoorController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<ForgeCrushDoorController>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingAlarmMushroomPostfix(int id, Vector2 position, ref AlarmMushroom __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<AlarmMushroom>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingInvisibleBridgePostfix(int id, Vector2 position, ref InvisibleBridgeMaker __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<InvisibleBridgeMaker>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingGungeonEggPostfix(int id, Vector2 position, ref GungeonEggItem __result)
        {
            if (__result != null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, false))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            GungeonEggItem nearest = null;
            float best = 9f;
            GungeonEggItem[] eggs = HiddenFloorCandidates<GungeonEggItem>();
            for (int i = 0; i < eggs.Length; i++)
            {
                GungeonEggItem egg = eggs[i];
                if (egg == null || egg.transform == null || !egg.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, egg) == id)
                {
                    plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(egg, gm.Dungeon), egg.transform);
                    __result = egg;
                    return;
                }
                bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(egg);
                if (broken) continue;
                float sq = ((Vector2)egg.transform.position - position).sqrMagnitude;
                if (sq <= best)
                {
                    best = sq;
                    nearest = egg;
                }
            }
            if (nearest != null)
            {
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
                __result = nearest;
            }
        }

        private static void FindSleepingFlamePipePostfix(int id, Vector2 position, ref ForgeFlamePipeController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<ForgeFlamePipeController>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingBrazierPostfix(int id, Vector2 position, ref BrazierController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<BrazierController>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingMineCartSwitchPostfix(int id, Vector2 position, ref MineCartSwitch __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<MineCartSwitch>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingColumnPostfix(int id, Vector2 position, ref BreakableColumn __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<BreakableColumn>(EnvironmentColumn, id, position, 64f, false);
        }

        private static void WakeKickableBeforeRequestPrefix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            if (__instance == null || packet == null || __instance.IsClient || !__instance.hosting
                || !__instance.EnvironmentSceneReady())
            {
                return;
            }
            KickableEvent value;
            if (!KickableWire.TryRead(packet, Magic, ProtocolRevision, true, out value)) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                true, __instance.sessionStarted, FindKickable(value.Id) != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            KickableObject[] items = HiddenFloorCandidates<KickableObject>();
            for (int i = 0; i < items.Length; i++)
            {
                KickableObject item = items[i];
                if (item == null || !item.gameObject.scene.IsValid()) continue;
                MinorBreakable minor = item.GetComponent<MinorBreakable>();
                if (minor == null || ComputeEnvironmentId(EnvironmentMinor, minor) != value.Id) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(item, gm.Dungeon), item.transform);
                KickableStartPostfix(item);
                return;
            }
        }

        private static void EnsureTorchBinding(TorchController torch, Dungeon dungeon)
        {
            if (torch == null || dungeon == null) return;
            for (int i = 0; i < torchBindings.Count; i++)
            {
                TorchBinding existing = torchBindings[i];
                if (existing != null && existing.Torch == torch && existing.Dungeon == dungeon) return;
            }
            torchBindings.Add(new TorchBinding
            {
                Torch = torch,
                Dungeon = dungeon,
                Id = EnvironmentId(TorchWire.EnvironmentKind, torch)
            });
        }

        private static void WakeTorchBeforeRequestPrefix(EtgMultiplayerPlugin __instance, TorchEvent value)
        {
            if (__instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            bool alreadyBound = false;
            for (int i = 0; i < torchBindings.Count; i++)
            {
                TorchBinding binding = torchBindings[i];
                if (binding != null && binding.Torch != null && binding.Dungeon == gm.Dungeon && binding.Id == value.Id)
                {
                    alreadyBound = true;
                    break;
                }
            }
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, alreadyBound))
            {
                return;
            }
            TorchController[] torches = HiddenFloorCandidates<TorchController>();
            for (int i = 0; i < torches.Length; i++)
            {
                TorchController torch = torches[i];
                if (torch == null || !torch.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(TorchWire.EnvironmentKind, torch) != value.Id) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(torch, gm.Dungeon), torch.transform);
                EnsureTorchBinding(torch, gm.Dungeon);
                return;
            }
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

        private static bool MirrorStartOncePrefix(MirrorController __instance)
        {
            if (__instance != null && MasteryHiddenFloorRules.ShouldSkipMirrorStart(__instance.ChestSprite != null))
            {
                return false;
            }
            return true;
        }

        private static bool MirrorProjectileCollisionPrefix(CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient)
            {
                return false;
            }
            Projectile proj = (__0 != null && __0.OtherRigidbody != null) ? __0.OtherRigidbody.projectile : null;
            bool isRemote = plugin != null && proj != null && plugin.remoteProjectileIds.ContainsKey(proj);
            if (MasteryHiddenFloorRules.ShouldSuppressRemoteMirrorCollision(
                plugin != null && plugin.sessionStarted, isRemote))
            {
                return false;
            }
            return true;
        }

        private static bool ClientMirrorInteractPrefix(MirrorController __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || plugin.replayingEnvironment
                || __instance == null)
            {
                return true;
            }
            Vector2 pos = __instance.transform.position;
            if (IsFinite(pos.x) && IsFinite(pos.y))
            {
                plugin.localClientMirrorCursePending.Add(__instance);
                int id = EnvironmentId(EnvironmentChest, __instance.ChestSprite != null ? (Component)__instance.ChestSprite : (Component)__instance);
                plugin.SendCustomEnvironmentTrapRequest(id, pos, MirrorInteractTrapAction);
            }
            return false;
        }

        private static bool ApplyMirrorInteractTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            byte direction, Vector2 position, uint txn, PeerHandle source)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || direction != MirrorInteractTrapAction)
            {
                return true;
            }
            MirrorController best = null;
            float bestDistSq = 16f;
            MirrorController[] mirrors = HiddenFloorCandidates<MirrorController>();
            for (int i = 0; i < mirrors.Length; i++)
            {
                MirrorController candidate = mirrors[i];
                if (candidate == null) continue;
                float distSq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = candidate;
                }
            }
            if (best == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController opener = gm != null ? gm.PrimaryPlayer : null;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(best, gm.Dungeon), best.transform);
            if (best.ChestSprite == null && MasteryMirrorStartMethod != null)
            {
                try { MasteryMirrorStartMethod.Invoke(best, null); }
                catch (Exception e) { __instance.LogBoth("Mirror start wake failed: " + e.Message); }
            }
            RoomHandler mirrorRoom = best.GetAbsoluteParentRoom();
            if (opener != null && best.ChestSprite != null && (mirrorRoom == null || mirrorRoom.IsRegistered(best)))
            {
                __instance.remoteClientMirrorShatters.Add(best);
                try { best.Interact(opener); }
                catch (Exception e)
                {
                    __instance.remoteClientMirrorShatters.Remove(best);
                    __instance.LogBoth("Mirror interact apply failed: " + e.Message);
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static class SupplyDropAdmission
        {
            [ThreadStatic] internal static SupplyDropItem admitted;

            internal static bool Prefix(PlayerItem __instance, PlayerController __0, out SupplyDropItem __state)
            {
                __state = admitted;
                admitted = null;
                SupplyDropItem item = __instance as SupplyDropItem;
                EtgMultiplayerPlugin plugin = Instance;
                if (item == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted
                    || __0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                    || item.IsCurrentlyActive || item.IsOnCooldown || !item.CanBeUsed(__0)) return true;
                if (!plugin.TryAdmitSupplyDrop(item, __0)) return false;
                admitted = item;
                return true;
            }

            internal static void Finalizer(SupplyDropItem __state) { admitted = __state; }
        }

        private bool TryAdmitSupplyDrop(SupplyDropItem item, PlayerController player)
        {
            Vector2 pos = player.CenterPosition;
            int id = item.PickupObjectId;
            if (id <= 0 || id > ushort.MaxValue || !IsFinite(pos.x) || !IsFinite(pos.y)) return false;
            int packed = id | (player.HasActiveBonusSynergy(item.improvementSynergy) ? 0x10000 : 0);
            return SendCustomEnvironmentTrapRequest(packed, pos, SupplyDropTrapAction);
        }

        private static bool ClientSupplyDropDoEffectPrefix(SupplyDropItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null
                || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer) return true;
            // Standalone DoEffect calls have no enclosing Use admission.
            if (SupplyDropAdmission.admitted != __instance && !plugin.TryAdmitSupplyDrop(__instance, __0)) return true;
            AkSoundEngine.PostEvent("Play_OBJ_supplydrop_activate_01", __instance.gameObject);
            return false;
        }

        private const int EmergencyCrateTrapSentinelId = 0x20000;

        private static bool ClientSpawnEmergencyCratePrefix(PlayerController __instance, GenericLootTable overrideTable, ref IntVector2 __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null)
            {
                return true;
            }
            Vector2 pos = __instance.CenterPosition;
            float now = Time.unscaledTime;
            if (IsFinite(pos.x) && IsFinite(pos.y) && now >= plugin.clientEmergencyCrateNextSentAt)
            {
                plugin.clientEmergencyCrateNextSentAt = now + 3f;
                plugin.SendCustomEnvironmentTrapRequest(EmergencyCrateTrapSentinelId, pos, SupplyDropTrapAction);
            }
            __result = __instance.CenterPosition.ToIntVector2(VectorConversions.Floor);
            return false;
        }

        private static bool ApplySupplyDropTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            byte direction, Vector2 position, uint txn, PeerHandle source)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || direction != SupplyDropTrapAction)
            {
                return true;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon == null || dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RoomHandler room = dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2(VectorConversions.Floor));
            if (room == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            int itemId = id & 0xFFFF;
            bool hasSynergy = (id & 0x10000) != 0;
            SupplyDropItem supplyItem = itemId > 0 ? PickupObjectDatabase.GetById(itemId) as SupplyDropItem : null;
            if (supplyItem != null)
            {
                IntVector2 key = SpawnHostEmergencyCrateInRoom(room, supplyItem.itemTableToUse);
                if (hasSynergy)
                {
                    if (dungeon.data.CheckInBoundsAndValid(key)) dungeon.data[key].PreventRewardSpawn = true;
                    IntVector2 key2 = SpawnHostEmergencyCrateInRoom(room, supplyItem.synergyItemTableToUse01);
                    if (dungeon.data.CheckInBoundsAndValid(key2)) dungeon.data[key2].PreventRewardSpawn = true;
                    SpawnHostEmergencyCrateInRoom(room, supplyItem.synergyItemTableToUse02);
                    if (dungeon.data.CheckInBoundsAndValid(key)) dungeon.data[key].PreventRewardSpawn = false;
                    if (dungeon.data.CheckInBoundsAndValid(key2)) dungeon.data[key2].PreventRewardSpawn = false;
                }
            }
            else if (room.ExtantEmergencyCrate == null && !dungeon.SuppressEmergencyCrates)
            {
                SpawnHostEmergencyCrateInRoom(room, null);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static IntVector2 SpawnHostEmergencyCrateInRoom(RoomHandler room, GenericLootTable overrideTable)
        {
            IntVector2 best = room.GetBestRewardLocation(new IntVector2(1, 1));
            GameObject original = (GameObject)BraveResources.Load("EmergencyCrate");
            if (original == null) return best;
            GameObject go = UnityEngine.Object.Instantiate(original);
            EmergencyCrateController crate = go != null ? go.GetComponent<EmergencyCrateController>() : null;
            if (crate != null)
            {
                if (overrideTable != null) crate.gunTable = overrideTable;
                crate.Trigger(new Vector3(-5f, -5f, -5f), best.ToVector3() + new Vector3(15f, 15f, 15f), room, overrideTable == null);
                room.ExtantEmergencyCrate = go;
            }
            return best;
        }

        private static void WakeMirrorBeforeShatterReplayPrefix(MinorBreakable __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null || !__0.IsBroken) return;
            MirrorController mirror = __0.GetComponentInParent<MirrorController>();
            if (mirror == null || mirror.gameObject.activeInHierarchy) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(mirror, gm.Dungeon), mirror.transform);
        }

        private static void FindSleepingMineCartHandlePostfix(EtgMultiplayerPlugin __instance, int key,
            Vector2 position, ref MineCartHandle __result)
        {
            if (__instance == null || key <= 0 || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            MineCartController[] carts = HiddenFloorCandidates<MineCartController>();
            MineCartController found = null;
            bool exactMatch = false;
            MineCartController nearest = null;
            float best = 1f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < carts.Length; i++)
            {
                MineCartController cart = carts[i];
                if (cart == null || !cart.gameObject.scene.IsValid()) continue;
                if (IsMineCartKeyed(cart) && MineCartKey(cart) == key)
                {
                    found = cart;
                    exactMatch = true;
                    break;
                }
                // #1: Forbid binding a cart that already holds a different valid MineCartKey via 1u fallback.
                if (finitePos && !IsMineCartKeyed(cart))
                {
                    float sq = ((Vector2)cart.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = cart;
                    }
                }
            }
            if (found == null) found = nearest;
            if (found == null) return;
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(found, gm.Dungeon), found.transform);
            MineCartHandle handle = new MineCartHandle
            {
                key = key,
                cart = found,
                mover = found.GetComponent<PathMover>(),
                seat = found.attachTransform,
                verified = exactMatch
            };
            if (__instance.mineCartHandles.Count >= MineCartKeyLimit) __instance.mineCartHandles.Clear();
            __instance.mineCartHandles[key] = handle;
            if (exactMatch) __instance.mineCartMissAt.Remove(key);
            __result = handle;
        }

        private static Dungeon sleepingGunslingCacheDungeon;
        private static TalkDoerLite[] sleepingGunslingCache;
        private static float sleepingGunslingNextEmptyScanAt;

        private static bool HasAliveSleepingGunslingNpc(TalkDoerLite[] cache)
        {
            if (cache == null) return false;
            for (int i = 0; i < cache.Length; i++)
                if (cache[i] != null && cache[i].gameObject.scene.IsValid()) return true;
            return false;
        }

        private static void AcceptSleepingNpcGunslingTargetPostfix(EtgMultiplayerPlugin __instance, int targetKey)
        {
            if (__instance == null || targetKey == 0 || !__instance.sessionStarted) return;
            if (!MasteryHiddenFloorRules.ShouldRetrySleepingGunslingTarget(
                __instance.sessionStarted, targetKey != 0,
                CaptureRecoveryChallengeMode() == (int)ChallengeModeType.None))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null) return;
            RoomHandler target = null;
            System.Collections.Generic.List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room != null && NetworkRoomKey(room.area.basePosition) == targetKey)
                {
                    target = room;
                    break;
                }
            }
            if (target == null || !target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) return;
            if (TrapAndNpcLookupRules.NeedsGunslingNpcRescan(
                sleepingGunslingCacheDungeon, gm.Dungeon, sleepingGunslingCache != null,
                HasAliveSleepingGunslingNpc(sleepingGunslingCache),
                Time.unscaledTime, sleepingGunslingNextEmptyScanAt))
            {
                TalkDoerLite[] all = HiddenFloorCandidates<TalkDoerLite>();
                System.Collections.Generic.List<TalkDoerLite> filtered =
                    new System.Collections.Generic.List<TalkDoerLite>(4);
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        TalkDoerLite candidate = all[i];
                        if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                        if (candidate.name == "NPC_GunslingKing" || candidate.name == "NPC_GunslingKing(Clone)")
                            filtered.Add(candidate);
                    }
                }
                sleepingGunslingCache = filtered.ToArray();
                sleepingGunslingCacheDungeon = gm.Dungeon;
                sleepingGunslingNextEmptyScanAt = Time.unscaledTime + 5f;
            }
            for (int i = 0; i < sleepingGunslingCache.Length; i++)
            {
                TalkDoerLite npc = sleepingGunslingCache[i];
                if (npc == null || !npc.gameObject.scene.IsValid()) continue;
                RoomHandler source = npc.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(npc, gm.Dungeon);
                if (source == null) continue;
                RoomHandler original = source.injectionTarget;
                bool matches = original == target;
                bool originalExplored = original != null
                    && original.visibility != RoomHandler.VisibilityStatus.OBSCURED
                    && original.visibility != RoomHandler.VisibilityStatus.REOBSCURED;
                __instance.CheckNpcRoomExplored(original, ref originalExplored);
                if (!matches && original != null && originalExplored
                    && !original.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                    && source.distanceFromEntrance > original.distanceFromEntrance)
                {
                    foreach (RoomHandler connected in source.connectedRooms)
                    {
                        if (connected != null && connected.distanceFromEntrance > source.distanceFromEntrance
                            && connected.EverHadEnemies)
                        {
                            matches = connected == target;
                            break;
                        }
                    }
                }
                if (!matches) continue;
                if (ChallengeManager.Instance == null) return;
                ChallengeManager.ChallengeModeType = ChallengeModeType.GunslingKingTemporary;
                ChallengeManager.Instance.GunslingTargetRoom = target;
                target.IsGunslingKingChallengeRoom = true;
                __instance.challengeSnapshotTimer = 0f;
                return;
            }
        }

        private static void KickableFireplaceFlagPrefix(ref bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || !GameStatsManager.HasInstance)
            {
                __state = true;
                return;
            }
            __state = GameStatsManager.Instance.GetFlag(GungeonFlags.FLAG_ROLLED_BARREL_INTO_FIREPLACE);
        }

        private static void KickableFireplaceFlagPostfix(bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !GameStatsManager.HasInstance) return;
            bool after = GameStatsManager.Instance.GetFlag(GungeonFlags.FLAG_ROLLED_BARREL_INTO_FIREPLACE);
            if (MasteryHiddenFloorRules.ShouldPublishBarrelFireplaceFlag(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __state, after))
            {
                PublishSharedBossProgress(GungeonFlags.FLAG_ROLLED_BARREL_INTO_FIREPLACE);
            }
        }

        private static bool ClientFireplaceExtinguishRequestPrefix(FireplaceController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool fireLit = __instance != null && __instance.FireObject != null && __instance.FireObject.activeSelf;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSendClientFireplaceExtinguishRequest(
                plugin.IsClient, plugin.sessionStarted, plugin.replayingFireplace, fireLit))
            {
                int key = __instance.GetInstanceID();
                float now = Time.unscaledTime;
                float lastAt;
                if (!plugin.fireplaceExtinguishRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.25f)
                {
                    plugin.fireplaceExtinguishRequestAt[key] = now;
                    plugin.SendEnvironmentTrapRequest(__instance, FireplaceExtinguishTrapAction);
                }
            }
            return true;
        }

        private static bool ApplyFireplaceExtinguishTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsFireplaceExtinguishTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, FireplaceExtinguishTrapAction))
            {
                return true;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            FireplaceController[] fps = HiddenFloorCandidates<FireplaceController>();
            FireplaceController fp = null;
            FireplaceController nearest = null;
            float best = 4f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < fps.Length; i++)
            {
                FireplaceController candidate = fps[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, candidate) == id)
                {
                    fp = candidate;
                    break;
                }
                if (finitePos)
                {
                    float sq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = candidate;
                    }
                }
            }
            if (fp == null) fp = nearest;
            if (fp == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)fp.transform.position).sqrMagnitude > 1600f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(fp, gm.Dungeon), fp.transform);
            if (fp.FireObject != null && fp.FireObject.activeSelf && fireplaceExtinguishMethod != null)
            {
                try { fireplaceExtinguishMethod.Invoke(fp, null); }
                catch (Exception e) { __instance.EnvironmentLogThrottled("fireplace-extinguish", "Fireplace extinguish failed: " + e.Message); }
                RegisterFireplaceBinding(fp, gm.Dungeon);
                FireplaceBinding binding = FindFireplaceBinding(fp);
                if (binding != null) __instance.PublishFireplace(binding);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void WakeBelloBeforeFiringPrefix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            if (__instance == null || packet == null || __instance.IsClient
                || !__instance.hosting || !__instance.sessionStarted)
            {
                return;
            }
            int targetShopId = 0;
            bool shouldWake = false;
            BelloFiringFact fact;
            BelloStealFailedFact stealFact;
            if (BelloReactionWire.TryReadFiring(packet, ProtocolRevision, out fact))
            {
                targetShopId = fact.Shop;
                shouldWake = fact.IsFiring;
            }
            else if (BelloReactionWire.TryReadStealFailed(packet, ProtocolRevision, out stealFact))
            {
                targetShopId = stealFact.Shop;
                shouldWake = true;
            }
            else
            {
                return;
            }
            bool loaded = false;
            if (StaticReferenceManager.AllShops != null)
            {
                for (int i = 0; i < StaticReferenceManager.AllShops.Count; i++)
                {
                    BaseShopController s = StaticReferenceManager.AllShops[i];
                    if (s == null || s.cat == null || s.baseShopType != BaseShopController.AdditionalShopType.NONE) continue;
                    if (EnvironmentId(0, s) == targetShopId)
                    {
                        loaded = true;
                        break;
                    }
                }
            }
            if (!MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(
                true, __instance.sessionStarted, shouldWake, targetShopId, loaded))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            BaseShopController[] shops = HiddenFloorCandidates<BaseShopController>();
            for (int i = 0; i < shops.Length; i++)
            {
                BaseShopController shop = shops[i];
                if (shop == null || !shop.gameObject.scene.IsValid() || shop.cat == null
                    || shop.baseShopType != BaseShopController.AdditionalShopType.NONE)
                {
                    continue;
                }
                if (EnvironmentId(0, shop) != targetShopId) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(shop, gm.Dungeon), shop.transform);
                return;
            }
        }

        private static bool ClientChestFuseTimeoutPrefix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient && !plugin.replayingChestFuse
                && __instance != null && !IsNpcPersonalReward(__instance))
            {
                plugin.clientChestFuseTimedOut.Add(__instance.GetInstanceID());
            }
            return true;
        }

        private static void ClientObserveChestFusePostfix(Chest __instance, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __result == null || IsNpcPersonalReward(__instance))
            {
                return;
            }
            plugin.clientChestFuseTimedOut.Remove(__instance.GetInstanceID());
            __result = plugin.ObserveClientChestFuse(__instance, __result);
        }

        private System.Collections.IEnumerator ObserveClientChestFuse(Chest chest, System.Collections.IEnumerator inner)
        {
            while (inner != null && inner.MoveNext())
            {
                yield return inner.Current;
            }
            if (chest == null) yield break;
            int instanceId = chest.GetInstanceID();
            bool timedOut = clientChestFuseTimedOut.Remove(instanceId);
            bool hasFuse = ChestExtantFuseField != null && ChestExtantFuseField.GetValue(chest) != null;
            if (MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(
                IsClient, sessionStarted, chest.IsBroken, chest.IsOpen, chest.PreventFuse, hasFuse, timedOut))
            {
                SendEnvironmentTrapRequest(chest, ChestFuseExtinguishTrapAction);
            }
        }

        private static bool ApplyChestFuseExtinguishTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsChestFuseExtinguishTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ChestFuseExtinguishTrapAction))
            {
                return true;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            Chest chest = FindChestByTrapIdOrPosition(id, position);
            if (chest == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)chest.transform.position).sqrMagnitude > 1600f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
            if (!chest.IsOpen && !chest.IsBroken && ChestExtantFuseField != null
                && ChestExtantFuseField.GetValue(chest) != null)
            {
                chest.ForceKillFuse();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void MineCartKillProgressPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __state)
        {
            __state = false;
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted
                || packet == null || packet.Length < 20)
            {
                return;
            }
            if (BitConverter.ToUInt32(packet, 12) != __instance.localOriginBinding) return;
            if ((TrackedStats)BitConverter.ToInt32(packet, 16) != TrackedStats.ENEMIES_KILLED) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            __state = !__instance.appliedEnemyKillProgress.Contains(eventId);
        }

        private static void MineCartKillProgressPostfix(EtgMultiplayerPlugin __instance, byte[] packet, bool __state)
        {
            if (!__state || __instance == null || packet == null || packet.Length < 20) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            bool newlyApplied = __instance.appliedEnemyKillProgress.Contains(eventId);
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            bool alive = local != null && local.healthHaver != null && local.healthHaver.IsAlive && !local.IsGhost;
            if (GameStatsManager.HasInstance && MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(
                __instance.IsClient, __instance.sessionStarted, true, newlyApplied, alive,
                local != null && local.IsInMinecart, __instance.LocalCartKey()))
            {
                GameStatsManager.Instance.RegisterStatChange(TrackedStats.ENEMIES_KILLED_WHILE_IN_CARTS, 1f);
            }
        }

        private static void HostPassengerMineCartKillPostfix(TrackedStats stat)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !GameStatsManager.HasInstance) return;
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            bool alive = local != null && local.healthHaver != null && local.healthHaver.IsAlive && !local.IsGhost;
            if (MasteryHiddenFloorRules.ShouldCreditHostPassengerMineCartKill(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, stat == TrackedStats.ENEMIES_KILLED,
                alive, local != null && local.IsInMinecart, plugin.LocalCartKey()))
            {
                GameStatsManager.Instance.RegisterStatChange(TrackedStats.ENEMIES_KILLED_WHILE_IN_CARTS, 1f);
            }
        }

        private static void TablePitFallPrefix(FlippableCover __instance, bool fellInPit)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !MasteryHiddenFloorRules.ShouldForwardTablePitFallPose(
                plugin.sessionStarted, fellInPit, __instance.IsFlipped, plugin.replayingTableFlip))
            {
                return;
            }
            if (!plugin.IsClient)
            {
                plugin.PublishTableFlip(__instance);
                return;
            }
            int id = TableId(__instance);
            byte direction;
            uint revision;
            if (id > 0 && plugin.tableDirections.TryGetValue(id, out direction)
                && plugin.tableRevisions.TryGetValue(id, out revision))
            {
                plugin.SendTablePushReport(id, direction, revision, TableWorldPosition(__instance));
            }
        }

        private static void TryCheckTablePitFall(EtgMultiplayerPlugin plugin, byte[] packet)
        {
            if (plugin == null || !plugin.sessionStarted || packet == null
                || packet.Length < TableFlipPacketSize || MasteryFlippableCheckPitMethod == null)
            {
                return;
            }
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (id <= 0 || !IsFinite(position.x) || !IsFinite(position.y)) return;
            FlippableCover table = plugin.FindTable(id, position,
                plugin.IsClient ? EnvironmentSourceState : EnvironmentSourceHostPush);
            if (table == null || !table.IsFlipped || table.IsBroken || table.PreventPitFalls
                || table.specRigidbody == null || !table.specRigidbody.enabled)
            {
                return;
            }
            bool prev = plugin.replayingTableFlip;
            plugin.replayingTableFlip = true;
            try
            {
                MasteryFlippableCheckPitMethod.Invoke(table, new object[] { IntVector2.Zero });
            }
            catch { }
            finally
            {
                plugin.replayingTableFlip = prev;
            }
        }

        private static void CheckHostTablePitFallPostfix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            TryCheckTablePitFall(__instance, packet);
        }

        private static void CheckClientTablePitFallPostfix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            TryCheckTablePitFall(__instance, packet);
        }

        private static bool ClientGungeonEggHatchRequestPrefix(GungeonEggItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(__instance);
            bool pickedUp = MasteryGungeonEggPickedUpField != null && (bool)MasteryGungeonEggPickedUpField.GetValue(__instance);
            if (!MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(
                plugin.IsClient, plugin.sessionStarted, plugin.replayingTrap, broken, pickedUp))
            {
                return true;
            }
            int key = __instance.GetInstanceID();
            float lastAt;
            float now = Time.unscaledTime;
            if (!plugin.gungeonEggRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
            {
                plugin.gungeonEggRequestAt[key] = now;
                plugin.SendEnvironmentTrapRequest(__instance, GungeonEggHatchTrapAction);
            }
            return true;
        }

        private static bool ClientGungeonEggTriggerRequestPrefix(GungeonEggItem __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap)
            {
                return true;
            }
            bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(__instance);
            bool pickedUp = MasteryGungeonEggPickedUpField != null && (bool)MasteryGungeonEggPickedUpField.GetValue(__instance);
            bool pointOnFire = false;
            if (__0 != null && MasteryGungeonEggIsPointOnFireMethod != null)
            {
                object fireResult = MasteryGungeonEggIsPointOnFireMethod.Invoke(__instance, new object[] { __0.UnitCenter });
                pointOnFire = fireResult is bool && (bool)fireResult;
            }
            Projectile proj = __0 != null ? __0.projectile : null;
            PlayerController owner = proj != null ? proj.Owner as PlayerController : null;
            bool isLocalPlayerProjectile = proj != null && !plugin.remoteProjectileIds.ContainsKey(proj)
                && owner != null && !IsNetworkGhost(owner);
            byte action = MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(
                plugin.IsClient, plugin.sessionStarted, plugin.replayingTrap,
                __instance.enabled, broken, pickedUp, pointOnFire, isLocalPlayerProjectile,
                GungeonEggHatchTrapAction, GungeonEggShootTrapAction);
            if (action == 0) return true;
            int key = __instance.GetInstanceID();
            float lastAt;
            float now = Time.unscaledTime;
            if (!plugin.gungeonEggRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
            {
                plugin.gungeonEggRequestAt[key] = now;
                plugin.SendEnvironmentTrapRequest(__instance, action);
            }
            return true;
        }

        private static bool ApplyGungeonEggTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            int action = __instance != null
                ? MasteryHiddenFloorRules.ClassifyHostGungeonEggTrapAction(
                    !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                    direction, GungeonEggHatchTrapAction, GungeonEggShootTrapAction)
                : 0;
            if (action == 0) return true;
            GungeonEggItem egg = FindGungeonEgg(id, position);
            if (egg == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)egg.transform.position).sqrMagnitude > 1600f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(egg, gm.Dungeon), egg.transform);
            }
            bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(egg);
            bool pickedUp = MasteryGungeonEggPickedUpField != null && (bool)MasteryGungeonEggPickedUpField.GetValue(egg);
            if (!broken && !pickedUp && egg.enabled)
            {
                egg.CanBeSold = false;
                egg.IsBeingSold = true;
                if (action == 1)
                {
                    if (GungeonEggHatchMethod != null) GungeonEggHatchMethod.Invoke(egg, null);
                }
                else if (action == 2)
                {
                    if (GungeonEggBrokenField != null) GungeonEggBrokenField.SetValue(egg, true);
                    if (MasteryGungeonEggPickedUpField != null) MasteryGungeonEggPickedUpField.SetValue(egg, true);
                    if (egg.m_numberElapsedFloors > 0)
                    {
                        if (MasteryGungeonEggCreateRewardMethod != null)
                        {
                            MasteryGungeonEggCreateRewardMethod.Invoke(egg, null);
                        }
                    }
                    else
                    {
                        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(egg.GudetamaGuid);
                        if (prefab != null)
                        {
                            AIActor spawned = AIActor.Spawn(prefab, egg.transform.position.XY().ToIntVector2(),
                                egg.transform.position.GetAbsoluteRoom());
                            if (spawned != null)
                            {
                                if (spawned.healthHaver != null) spawned.healthHaver.TriggerInvulnerabilityPeriod(0.5f);
                                spawned.PreventAutoKillOnBossDeath = true;
                            }
                        }
                    }
                    if (egg.spriteAnimator != null) egg.spriteAnimator.PlayAndDestroyObject("gungeon_egg_hatch");
                    if (MasteryGungeonEggDelayedShardsMethod != null)
                    {
                        System.Collections.IEnumerator shards = MasteryGungeonEggDelayedShardsMethod.Invoke(egg, null)
                            as System.Collections.IEnumerator;
                        if (shards != null) egg.StartCoroutine(shards);
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        static partial void IncludeMasteryAchievement(int payload, ref bool allowed)
        {
            allowed |= MasteryHiddenFloorRules.IsAdditionalSharedBossAchievement(payload, (int)Achievement.PREFIRE_ON_MIMIC);
        }

        private static void HostChestMimicPrefirePrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsMimic && !__instance.IsMirrorChest
                && !__instance.pickedUp && !IsNpcPersonalReward(__instance);
        }

        private static void HostChestMimicPrefirePostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted,
                __state, __instance != null && __instance.pickedUp))
            {
                plugin.PublishBossFlagProgress((int)Achievement.PREFIRE_ON_MIMIC, 1);
            }
        }

        private static void HostPedestalMimicPrefirePrefix(RewardPedestal __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsMimic && !__instance.pickedUp;
        }

        private static void HostPedestalMimicPrefirePostfix(RewardPedestal __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted,
                __state, __instance != null && __instance.pickedUp))
            {
                plugin.PublishBossFlagProgress((int)Achievement.PREFIRE_ON_MIMIC, 1);
            }
        }

        private static bool ClientBlockPedestalMimicPrefix(RewardPedestal __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return false;
            if (__instance != null && !IsNpcPersonalReward(__instance) && !plugin.IsReplicaOrConvertedPedestal(__instance))
            {
                plugin.FreezeEnvironmentId(EnvironmentPedestal, __instance);
                int id = EnvironmentId(EnvironmentPedestal, __instance);
                if (id > 0)
                {
                    EnvironmentState state;
                    if (!plugin.environmentStates.TryGetValue(id, out state))
                    {
                        state = new EnvironmentState { id = id, kind = EnvironmentPedestal,
                            position = __instance.transform.position };
                        plugin.environmentStates[id] = state;
                    }
                    state.kind = EnvironmentPedestal;
                    state.revision++;
                    if (state.revision == 0) state.revision = 1;
                    state.destroyed = true;
                    state.coopChest = false;
                    state.chestRevival = false;
                    state.truthChest = false;
                    state.bossRewardChest = null;
                    plugin.PublishEnvironmentState(state, EnvironmentBroken);
                }
            }
            return true;
        }

        private static void HostPedestalMimicFlagPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldPublishPedestalMimicUnlockFlag(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted,
                GameStatsManager.HasInstance && GameStatsManager.Instance.GetFlag(
                    GungeonFlags.ITEMSPECIFIC_HAS_BEEN_PEDESTAL_MIMICKED)))
            {
                plugin.PublishBossFlagProgress((int)GungeonFlags.ITEMSPECIFIC_HAS_BEEN_PEDESTAL_MIMICKED, 0);
            }
        }

        private static Chest FindChestByTrapIdOrPosition(int id, Vector2 position)
        {
            Chest[] chests = HiddenFloorCandidates<Chest>();
            Chest nearest = null;
            float best = 4f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < chests.Length; i++)
            {
                Chest candidate = chests[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, candidate) == id) return candidate;
                if (finitePos)
                {
                    float sq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = candidate;
                    }
                }
            }
            return nearest;
        }

        private void PublishChestStateTrap(Chest chest, byte action)
        {
            if (chest == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, chest);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = chest.transform.position };
                environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = chest.transform.position;
            state.switchDirection = action;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private static bool ChestForceUnlockSyncPrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsLocked && !__instance.IsLockBroken
                && !__instance.pickedUp && !IsNpcPersonalReward(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.IsClient && plugin.sessionStarted
                && !plugin.replayingTrap && !plugin.replayingEnvironment
                && GameManager.HasInstance && GameManager.Instance != null
                && !GameManager.Instance.IsLoadingLevel && !Dungeon.IsGenerating)
            {
                plugin.SendEnvironmentTrapRequest(__instance, ChestLockUnlockTrapAction);
                return false;
            }
            return true;
        }

        private static void ChestForceUnlockSyncPostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !plugin.IsClient && MasteryHiddenFloorRules.ShouldSyncChestStateTrap(
                plugin.sessionStarted, plugin.replayingTrap, plugin.replayingEnvironment,
                __state, __instance != null && !__instance.IsLocked && !__instance.IsLockBroken))
            {
                plugin.PublishChestStateTrap(__instance, ChestLockUnlockTrapAction);
            }
        }

        private static bool ChestBreakLockSyncPrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsLocked && !__instance.IsLockBroken
                && !__instance.pickedUp && !IsNpcPersonalReward(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.IsClient && plugin.sessionStarted
                && !plugin.replayingTrap && !plugin.replayingEnvironment
                && GameManager.HasInstance && GameManager.Instance != null
                && !GameManager.Instance.IsLoadingLevel && !Dungeon.IsGenerating)
            {
                plugin.SendEnvironmentTrapRequest(__instance, ChestLockBreakTrapAction);
                return false;
            }
            return true;
        }

        private static void ChestBreakLockSyncPostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !plugin.IsClient && MasteryHiddenFloorRules.ShouldSyncChestStateTrap(
                plugin.sessionStarted, plugin.replayingTrap, plugin.replayingEnvironment,
                __state, __instance != null && __instance.IsLockBroken))
            {
                plugin.PublishChestStateTrap(__instance, ChestLockBreakTrapAction);
            }
        }

        private static void ChestRevealRainbowSyncPrefix(Chest __instance, out bool __state)
        {
            bool revealed = __instance != null && MasteryChestSecretRainbowRevealedField != null
                && (bool)MasteryChestSecretRainbowRevealedField.GetValue(__instance);
            __state = __instance != null && __instance.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW
                && !__instance.pickedUp && !__instance.IsOpen && !__instance.IsBroken
                && !IsNpcPersonalReward(__instance) && !revealed;
        }

        private static void ChestRevealRainbowSyncPostfix(Chest __instance, bool __state)
        {
            bool nowRevealed = __instance != null && MasteryChestSecretRainbowRevealedField != null
                && (bool)MasteryChestSecretRainbowRevealedField.GetValue(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSyncChestStateTrap(
                plugin.sessionStarted, plugin.replayingTrap, plugin.replayingEnvironment,
                __state, nowRevealed))
            {
                if (plugin.IsClient) plugin.SendEnvironmentTrapRequest(__instance, ChestSecretRainbowRevealTrapAction);
                else plugin.PublishChestStateTrap(__instance, ChestSecretRainbowRevealTrapAction);
            }
        }

        private static bool ApplyChestStateTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            int action = __instance != null
                ? MasteryHiddenFloorRules.ClassifyChestStateTrapAction(
                    !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                    direction, ChestLockUnlockTrapAction, ChestLockBreakTrapAction, ChestSecretRainbowRevealTrapAction)
                : 0;
            if (action == 0) return true;
            Chest chest = FindChestByTrapIdOrPosition(id, position);
            if (chest == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            float maxDistSq = (action == 1 || action == 3) ? 1600f : 64f;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)chest.transform.position).sqrMagnitude > maxDistSq)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
            }
            if (!chest.pickedUp && !chest.IsOpen && !chest.IsBroken)
            {
                if (action == 1 && chest.IsLocked && !chest.IsLockBroken)
                {
                    chest.ForceUnlock();
                }
                else if (action == 2 && chest.IsLocked && !chest.IsLockBroken)
                {
                    chest.BreakLock();
                }
                else if (action == 3 && chest.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW)
                {
                    chest.RevealSecretRainbow();
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool TryReplayChestStateTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || packet == null || packet.Length < EnvironmentPacketSize
                || packet[25] != EnvironmentTrap)
            {
                return true;
            }
            int action = MasteryHiddenFloorRules.ClassifyChestStateTrapAction(
                __instance.IsClient, __instance.sessionStarted, packet[EnvironmentFlipDirectionOffset],
                ChestLockUnlockTrapAction, ChestLockBreakTrapAction, ChestSecretRainbowRevealTrapAction);
            if (action == 0) return true;
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            Chest chest = FindChestByTrapIdOrPosition(id, position);
            if (chest == null)
            {
                __result = false;
                return false;
            }
            bool prev = __instance.replayingTrap;
            __instance.replayingTrap = true;
            try
            {
                if (action == 1 && (chest.IsLocked || chest.IsLockBroken || chest.IsSealed))
                {
                    if (chest.IsLockBroken) chest.IsLockBroken = false;
                    if (chest.IsSealed) chest.IsSealed = false;
                    chest.ForceUnlock();
                }
                else if (action == 2 && !chest.IsLockBroken)
                {
                    chest.BreakLock();
                }
                else if (action == 3 && chest.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW)
                {
                    chest.RevealSecretRainbow();
                }
            }
            finally
            {
                __instance.replayingTrap = prev;
            }
            __result = true;
            return false;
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

        private static int WallMimicDirectionToCardinal(DungeonData.Direction dir)
        {
            switch (dir)
            {
                case DungeonData.Direction.NORTH: return 0;
                case DungeonData.Direction.EAST: return 1;
                case DungeonData.Direction.SOUTH: return 2;
                case DungeonData.Direction.WEST: return 3;
                default: return -1;
            }
        }

        private static void WallMimicUpdatePostfix(WallMimicController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted)
                return;
            if (WallMimicHiddenField == null || WallMimicFacingField == null || WallMimicBecomeMimicMethod == null)
                return;
            bool isHidden = (bool)WallMimicHiddenField.GetValue(__instance);
            if (!isHidden) return;
            if (PassiveItem.IsFlagSetAtAll(typeof(MimicRingItem))) return;
            if (__instance.specRigidbody == null || __instance.specRigidbody.PixelColliders == null
                || __instance.specRigidbody.PixelColliders.Count <= 2)
            {
                return;
            }
            DungeonData.Direction dir = (DungeonData.Direction)WallMimicFacingField.GetValue(__instance);
            int cardinal = WallMimicDirectionToCardinal(dir);
            Vector2 colliderOrigin = __instance.specRigidbody.PixelColliders[2].UnitBottomLeft;
            float minX, minY, maxX, maxY;
            if (!MasteryHiddenFloorRules.TryGetWallMimicWakeBounds(
                colliderOrigin.x, colliderOrigin.y, cardinal, out minX, out minY, out maxX, out maxY))
            {
                return;
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos)
                    continue;
                bool aliveOnFloor = plugin.CoopSlotConnected(slot) && !plugin.IsSlotDownOrDeadForMastery(slot)
                    && remote.floor == plugin.hostFloorCounter;
                if (!MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(
                    true, true, true, false, aliveOnFloor,
                    remote.netPos.x, remote.netPos.y, minX, minY, maxX, maxY))
                {
                    continue;
                }
                GoopDoer goopDoer = WallMimicGoopDoerField != null
                    ? WallMimicGoopDoerField.GetValue(__instance) as GoopDoer : null;
                if (goopDoer != null)
                {
                    Vector2 goopCenter = __instance.specRigidbody.PixelColliders[2].UnitCenter;
                    if (dir == DungeonData.Direction.NORTH)
                    {
                        goopCenter += Vector2.up;
                    }
                    DeadlyDeadlyGoopManager goopManager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(goopDoer.goopDefinition);
                    if (goopManager != null)
                    {
                        goopManager.TimedAddGoopArc(goopCenter, 3f, 90f,
                            DungeonData.GetIntVector2FromDirection(dir).ToVector2(), 0.2f);
                    }
                }
                __instance.StartCoroutine((System.Collections.IEnumerator)WallMimicBecomeMimicMethod.Invoke(__instance, null));
                break;
            }
        }

        private static bool IsSupportedSharedTeamPassiveType(Type flagType)
        {
            for (int i = 0; i < SharedTeamPassiveFlagTypes.Length; i++)
            {
                if (flagType == SharedTeamPassiveFlagTypes[i]) return true;
            }
            return false;
        }

        private static void EnsureSharedTeamPassiveFlagIds()
        {
            if (sharedTeamPassiveFlagIdsBuilt) return;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db == null || db.Objects == null || db.Objects.Count == 0) return;
            List<int>[] buckets = new List<int>[SharedTeamPassiveFlagTypes.Length];
            for (int t = 0; t < SharedTeamPassiveFlagTypes.Length; t++) buckets[t] = new List<int>();
            for (int i = 0; i < db.Objects.Count; i++)
            {
                PickupObject obj = db.Objects[i];
                if (obj == null || obj.PickupObjectId <= 0) continue;
                for (int t = 0; t < SharedTeamPassiveFlagTypes.Length; t++)
                {
                    if (SharedTeamPassiveFlagTypes[t].IsInstanceOfType(obj))
                    {
                        buckets[t].Add(obj.PickupObjectId);
                    }
                }
            }
            SharedTeamPassiveFlagIds.Clear();
            for (int t = 0; t < SharedTeamPassiveFlagTypes.Length; t++)
            {
                SharedTeamPassiveFlagIds[SharedTeamPassiveFlagTypes[t]] = buckets[t].ToArray();
            }
            sharedTeamPassiveFlagIdsBuilt = true;
        }

        private bool RemoteTeamHoldsSharedPassiveType(Type flagType)
        {
            if (flagType == null) return false;
            EnsureSharedTeamPassiveFlagIds();
            int[] ids;
            if (!SharedTeamPassiveFlagIds.TryGetValue(flagType, out ids) || ids == null || ids.Length == 0)
                return false;
            int localSlot = IsClient ? mySlot : 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot) continue;
                if (!IsClient)
                {
                    if (!CoopSlotConnected(slot)) continue;
                }
                else if (slot != 0)
                {
                    Peer remote;
                    if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || remote.lastRx >= PeerTimeout)
                        continue;
                }
                PlayerVitals vitals;
                if (!playerVitals.TryGetValue(slot, out vitals) || vitals == null || string.IsNullOrEmpty(vitals.equipText))
                    continue;
                for (int k = 0; k < ids.Length; k++)
                {
                    if (MasteryHiddenFloorRules.EquipTextContainsPickupId(vitals.equipText, ids[k]))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void SharedTeamPassiveFlagPostfix(Type __0, ref bool __result)
        {
            if (__result || __0 == null || !IsSupportedSharedTeamPassiveType(__0)) return;
            if (!MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName(__0.Name)) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            bool isGenerating = Dungeon.IsGenerating || (!plugin.IsClient && plugin.generationAssemblyOpen);
            if (isGenerating) return;
            bool anyRemoteHolds = plugin.RemoteTeamHoldsSharedPassiveType(__0);
            if (__0 == typeof(RingOfResourcefulRatItem) && !plugin.HasUnusedRatRingChargeOnFloor())
                return;
            if (MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(
                plugin.sessionStarted, isGenerating, __result, true, anyRemoteHolds))
            {
                __result = true;
            }
        }

        private void ReconcileRemoteMimicPassivesOnHost()
        {
            if (IsClient || !hosting || !sessionStarted) return;
            bool isGenerating = Dungeon.IsGenerating || generationAssemblyOpen;
            if (isGenerating) return;
            if (remoteMimicPassiveTrackedFloor != hostFloorCounter)
            {
                remoteMimicPassiveTrackedFloor = hostFloorCounter;
                remoteMimicRingHeldOnFloor = false;
                remoteMimicToothHeldOnFloor = false;
            }
            bool ringNow = RemoteTeamHoldsSharedPassiveType(typeof(MimicRingItem));
            bool toothNow = RemoteTeamHoldsSharedPassiveType(typeof(MimicToothNecklaceItem));
            bool triggerRing = MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(
                true, sessionStarted, isGenerating, remoteMimicRingHeldOnFloor, ringNow);
            bool triggerTooth = MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(
                true, sessionStarted, isGenerating, remoteMimicToothHeldOnFloor, toothNow);
            remoteMimicRingHeldOnFloor = ringNow;
            remoteMimicToothHeldOnFloor = toothNow;
            if (!triggerRing && !triggerTooth) return;
            if (StaticReferenceManager.AllChests == null) return;
            for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
            {
                Chest chest = StaticReferenceManager.AllChests[i];
                if (chest == null || chest.IsOpen || chest.IsBroken) continue;
                bool wasLocked = chest.IsLocked && !chest.IsLockBroken;
                chest.MaybeBecomeMimic();
                if (wasLocked && !chest.IsLocked && !chest.IsLockBroken)
                {
                    PublishChestStateTrap(chest, ChestLockUnlockTrapAction);
                }
            }
        }

        private bool IsRemoteSlotDownForRatTheft(int slot)
        {
            if (!IsClient) return !CoopSlotConnected(slot) || IsSlotDownOrDeadForMastery(slot);
            if (slot != 0)
            {
                Peer remote;
                if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || remote.lastRx >= PeerTimeout)
                    return true;
            }
            if (LifeIsDown(GetCoopLife(slot).phase)) return true;
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 1) != 0) return true;
            return false;
        }

        private static void PickupShouldBeTakenByRatPostfix(PickupObject __instance, Vector2 __0, ref bool __result)
        {
            if (!__result || __instance == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;

            IntVector2 itemCell = __instance.transform.position.IntXY();
            RoomHandler itemRoom = gm.Dungeon.data.CheckInBoundsAndValid(itemCell.x, itemCell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(itemCell) : null;
            int attempts = PickupRatTheftAttemptsField != null
                ? (int)PickupRatTheftAttemptsField.GetValue(__instance) : 0;
            bool isTv = __instance is RobotUnlockTelevisionItem;
            int expectedFloor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter;

            foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
            {
                int slot = kv.Key;
                Peer remote = kv.Value;
                bool aliveOnFloor = remote != null && remote.hasPos && remote.floor == expectedFloor
                    && !plugin.IsRemoteSlotDownForRatTheft(slot);
                if (!aliveOnFloor) continue;
                float sqrDist = ((Vector2)remote.netPos - __0).sqrMagnitude;
                RoomHandler peerRoom = RemoteRoomAt(remote, gm.Dungeon);
                bool sameRoom = itemRoom != null && peerRoom == itemRoom;
                bool connectedRoom = itemRoom != null && peerRoom != null
                    && peerRoom.connectedRooms != null && peerRoom.connectedRooms.Contains(itemRoom);
                if (MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(
                    plugin.sessionStarted, __result, true, sqrDist, sameRoom, connectedRoom, attempts, isTv))
                {
                    __result = false;
                    return;
                }
            }
        }

        private static bool KeepBelloActiveForRemotePlayerPrefix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted)
                return true;
            if (belloStateField == null || belloRoomField == null || belloStateSetter == null) return true;
            int stateVal = Convert.ToInt32(belloStateField.GetValue(__instance));
            if (stateVal != 2 && stateVal != 6) return true;
            RoomHandler shopRoom = belloRoomField.GetValue(__instance) as RoomHandler;
            if (shopRoom == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return true;
            PlayerController local = gm.PrimaryPlayer;
            bool hostAliveInRoom = local != null && local.healthHaver != null && local.healthHaver.IsAlive
                && local.CurrentRoom == shopRoom;
            if (hostAliveInRoom) return true;
            bool anyRemoteAliveInRoom = false;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!plugin.CoopSlotConnected(slot) || plugin.IsSlotDownOrDeadForMastery(slot)) continue;
                if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos
                    || remote.floor != plugin.hostFloorCounter)
                {
                    continue;
                }
                if (RemoteRoomAt(remote, gm.Dungeon) == shopRoom)
                {
                    anyRemoteAliveInRoom = true;
                    break;
                }
            }
            if (!MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(
                true, plugin.sessionStarted, stateVal, hostAliveInRoom, anyRemoteAliveInRoom))
            {
                return true;
            }
            float dt = BraveTime.DeltaTime;
            if (BelloTimeSinceLastHitField != null)
            {
                float sinceHit = (float)BelloTimeSinceLastHitField.GetValue(__instance);
                BelloTimeSinceLastHitField.SetValue(__instance, sinceHit + dt);
            }
            if (stateVal == 2 && BelloPreTeleportTimerField != null)
            {
                float timer = (float)BelloPreTeleportTimerField.GetValue(__instance) + dt;
                BelloPreTeleportTimerField.SetValue(__instance, timer);
                if (timer > 10f)
                {
                    belloStateSetter.Invoke(__instance, new object[] { Enum.ToObject(belloStateField.FieldType, 4) });
                }
            }
            OverridableBool stealable = BelloCapableOfBeingStolenField != null
                ? BelloCapableOfBeingStolenField.GetValue(__instance) as OverridableBool : null;
            if (stealable != null && stealable.UpdateTimers(dt) && local != null)
            {
                local.ForceRefreshInteractable = true;
            }
            return false;
        }

        private static bool PotFairyPreventLonelySuicidePrefix(PotFairyEngageDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted)
                return true;
            bool hasDoneCheck = PotFairyHasDoneCheckField != null && (bool)PotFairyHasDoneCheckField.GetValue(__instance);
            bool bodyEnabled = __instance.specRigidbody != null && __instance.specRigidbody.enabled;
            if (!hasDoneCheck || !bodyEnabled) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return true;
            IntVector2 cell = __instance.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor);
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) return true;
            RoomHandler fairyRoom = gm.Dungeon.GetRoomFromPosition(cell);
            if (fairyRoom == null) return true;
            bool anyRemoteAliveInRoom = false;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!plugin.CoopSlotConnected(slot) || plugin.IsSlotDownOrDeadForMastery(slot)) continue;
                if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos
                    || remote.floor != plugin.hostFloorCounter)
                {
                    continue;
                }
                if (RemoteRoomAt(remote, gm.Dungeon) == fairyRoom)
                {
                    anyRemoteAliveInRoom = true;
                    break;
                }
            }
            return !MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(
                true, plugin.sessionStarted, hasDoneCheck, bodyEnabled, anyRemoteAliveInRoom);
        }

        private static bool DemonFaceCoopEntryPrefix(DemonFaceController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || __0 == null || plugin == null || !plugin.sessionStarted) return true;
            if (DemonFaceHandleEjectionMethod == null) return true;
            PlayerController player = __0.GetComponent<PlayerController>();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (player == null || gm == null || gm.PrimaryPlayer != player || gm.Dungeon == null || gm.Dungeon.data == null)
                return true;
            int localCurse = 0;
            try { localCurse = PlayerStats.GetTotalCurse(); }
            catch (Exception) { }
            bool localQualified = (player.carriedConsumables != null
                    && player.carriedConsumables.Currency >= __instance.RequiredCurrency)
                || (float)localCurse >= __instance.RequiredCurse;
            if (localQualified) return true;

            float teamCurse = (float)localCurse;
            int localSlot = plugin.IsClient ? plugin.mySlot : 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot) continue;
                if (!plugin.IsClient)
                {
                    if (!plugin.CoopSlotConnected(slot)) continue;
                }
                else if (slot != 0)
                {
                    Peer remote;
                    if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || remote.lastRx >= PeerTimeout)
                        continue;
                }
                PlayerVitals vitals;
                if (plugin.playerVitals.TryGetValue(slot, out vitals) && vitals != null)
                {
                    teamCurse += (float)vitals.curse;
                }
            }

            bool teammateInBlackMarket = false;
            int expectedFloor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter;
            foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
            {
                int slot = kv.Key;
                Peer remote = kv.Value;
                if (remote == null || !remote.hasPos || remote.floor != expectedFloor
                    || plugin.IsRemoteSlotDownForRatTheft(slot))
                {
                    continue;
                }
                RoomHandler peerRoom = RemoteRoomAt(remote, gm.Dungeon);
                if (peerRoom != null && peerRoom.area != null
                    && peerRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SPECIAL
                    && peerRoom.area.PrototypeRoomName == "Black Market")
                {
                    teammateInBlackMarket = true;
                    break;
                }
            }

            if (!MasteryHiddenFloorRules.ShouldAllowCoopDemonFaceEntry(
                plugin.sessionStarted, localQualified, teamCurse, __instance.RequiredCurse, teammateInBlackMarket))
            {
                return true;
            }
            List<PlayerController> contained = DemonFaceContainedPlayersField != null
                ? DemonFaceContainedPlayersField.GetValue(__instance) as List<PlayerController> : null;
            if (contained != null && !contained.Contains(player))
            {
                contained.Add(player);
            }
            gm.Dungeon.StartCoroutine((System.Collections.IEnumerator)DemonFaceHandleEjectionMethod.Invoke(
                __instance, new object[] { player, true }));
            return false;
        }

        private static void ClientMimicDeathChestBrokenPostfix(EtgMultiplayerPlugin __instance, EnemyState st)
        {
            if (__instance != null) __instance.HandleClientMimicDeathCleanup(st);
        }

        private void HandleClientMimicDeathCleanup(EnemyState st)
        {
            if (!IsClient || !sessionStarted || st == null || st.actor == null)
                return;
            if (clientMimicChestBrokenFloor != myFloor)
            {
                clientMimicChestBrokenFloor = myFloor;
                clientMimicChestBrokenIds.Clear();
            }
            int actorId = st.actor.GetInstanceID();
            bool already = clientMimicChestBrokenIds.Contains(actorId);
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(
                IsClient, sessionStarted, st.actor.IsMimicEnemy,
                primary != null, primary != null && primary.OnChestBroken != null, already))
            {
                clientMimicChestBrokenIds.Add(actorId);
                primary.OnChestBroken(primary, null);
            }
            if (st.actor.IsMimicEnemy)
            {
                // Restore out-of-combat speed (PlayerController.cs:1735 checks StaticReferenceManager.AllEnemies
                // for IsMimicEnemy && !IsGone) and remove any un-transformed client Chest/Pedestal replica.
                st.actor.IsGone = true;
                try
                {
                    if (StaticReferenceManager.AllEnemies != null)
                        StaticReferenceManager.AllEnemies.Remove(st.actor);
                }
                catch (Exception) { }
            }
        }

        private bool ClientHitCallbackAckSeen(uint sequence)
        {
            // A nested batch can deliver ACK 1 while another sequence is still pending.
            if (clientHitCallbackAckEpoch != sessionEpoch)
            {
                Array.Clear(clientHitCallbackAckRing, 0, clientHitCallbackAckRing.Length);
                clientHitCallbackAckCursor = 0;
                clientHitCallbackAckEpoch = sessionEpoch;
            }
            for (int i = 0; i < clientHitCallbackAckRing.Length; i++)
            {
                if (clientHitCallbackAckRing[i] == sequence) return true;
            }
            clientHitCallbackAckRing[clientHitCallbackAckCursor] = sequence;
            clientHitCallbackAckCursor = (clientHitCallbackAckCursor + 1) % clientHitCallbackAckRing.Length;
            return false;
        }

        private static void ClientConfirmedHitCallbacksPrefix(EtgMultiplayerPlugin __instance, byte[] data)
        {
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted || data == null || data.Length < 22)
                return;
            uint sequence = BitConverter.ToUInt32(data, 8);
            float applied = BitConverter.ToSingle(data, 12);
            float remaining = BitConverter.ToSingle(data, 16);
            int id = BitConverter.ToUInt16(data, 20);
            PendingEnemyHit pending;
            bool hasPending = __instance.TryGetAckHit(sequence, out pending);
            if (hasPending && pending.confirmedCallbacksObserved) return;
            if (!MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(
                __instance.IsClient, __instance.sessionStarted, hasPending,
                applied, IsFinite(applied), IsFinite(remaining),
                hasPending && applied > 0f && __instance.ClientHitCallbackAckSeen(sequence)))
            {
                return;
            }
            pending.confirmedCallbacksObserved = true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local == null || local.IsGhost) return;

            HealthHaver target = null;
            EnemyState enemy;
            if (__instance.enemyStates.TryGetValue(id, out enemy) && enemy != null && enemy.actor != null)
            {
                target = enemy.actor.healthHaver;
            }
            bool fatal = remaining <= 0f;

            try
            {
                Action<PlayerController, float> onDealt = PlayerOnDealtDamageField != null
                    ? PlayerOnDealtDamageField.GetValue(local) as Action<PlayerController, float> : null;
                if (onDealt != null) onDealt(local, applied);
            }
            catch (Exception) { }

            try
            {
                Action<PlayerController, float, bool, HealthHaver> onDealtCtx = PlayerOnDealtDamageContextField != null
                    ? PlayerOnDealtDamageContextField.GetValue(local)
                        as Action<PlayerController, float, bool, HealthHaver> : null;
                if (MasteryHiddenFloorRules.ShouldInvokeClientDealtDamageContextCallback(
                    target != null, onDealtCtx != null))
                {
                    onDealtCtx(local, applied, fatal, target);
                }
            }
            catch (Exception) { }

            try
            {
                if (MasteryHiddenFloorRules.ShouldInvokeClientAnyEnemyDamagedCallback(
                    target != null, local.OnAnyEnemyReceivedDamage != null))
                {
                    local.OnAnyEnemyReceivedDamage(applied, fatal, target);
                }
            }
            catch (Exception) { }

            int kills = local.KillsThisRun;
            if (fatal)
            {
                kills++;
                if (PlayerEnemiesKilledField != null) PlayerEnemiesKilledField.SetValue(local, kills);
            }
            if (local.CharacterUsesRandomGuns)
            {
                float thresholdBefore = PlayerGunGameThresholdField != null
                    ? (float)PlayerGunGameThresholdField.GetValue(local) : 200f;
                float thresholdAfter;
                int swaps = MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(
                    true, fatal, kills, thresholdBefore, applied, out thresholdAfter);
                for (int i = 0; i < swaps; i++)
                {
                    try { local.ChangeToRandomGun(); }
                    catch (Exception) { }
                }
                if (PlayerGunGameThresholdField != null)
                {
                    PlayerGunGameThresholdField.SetValue(local, thresholdAfter);
                }
            }

            if (fatal)
            {
                __instance.TryCreditClientBloodthirstKill(local, id);
                __instance.TryTriggerClientKatanaChainExplosion(local, target);
                __instance.TryTriggerClientOnKilledSynergy(local, target, id);
                try
                {
                    Action<PlayerController> onKilled = PlayerOnKilledEnemyField != null
                        ? PlayerOnKilledEnemyField.GetValue(local) as Action<PlayerController> : null;
                    if (onKilled != null) onKilled(local);
                }
                catch (Exception) { }
                try
                {
                    Action<PlayerController, HealthHaver> onKilledCtx = PlayerOnKilledEnemyContextField != null
                        ? PlayerOnKilledEnemyContextField.GetValue(local) as Action<PlayerController, HealthHaver> : null;
                    if (onKilledCtx != null) onKilledCtx(local, target);
                }
                catch (Exception) { }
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

        private static GameObject ResolveMagazineRackPrefab()
        {
            if (cachedMagazineRackPrefab != null) return cachedMagazineRackPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    MagazineRackItem item = db.Objects[i] as MagazineRackItem;
                    if (item != null && item.MagazineRackPrefab != null)
                    {
                        cachedMagazineRackPrefab = item.MagazineRackPrefab;
                        return cachedMagazineRackPrefab;
                    }
                }
            }
            MagazineRackItem[] loaded = Resources.FindObjectsOfTypeAll<MagazineRackItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && loaded[i].MagazineRackPrefab != null)
                {
                    cachedMagazineRackPrefab = loaded[i].MagazineRackPrefab;
                    return cachedMagazineRackPrefab;
                }
            }
            return null;
        }

        private static IronCoinItem ResolveIronCoinPrefab()
        {
            if (cachedIronCoinPrefab != null) return cachedIronCoinPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    IronCoinItem item = db.Objects[i] as IronCoinItem;
                    if (item != null)
                    {
                        cachedIronCoinPrefab = item;
                        return cachedIronCoinPrefab;
                    }
                }
            }
            IronCoinItem[] loaded = Resources.FindObjectsOfTypeAll<IronCoinItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedIronCoinPrefab = loaded[i];
                    return cachedIronCoinPrefab;
                }
            }
            return null;
        }

        private void PruneLocalMagazineRackIds(float now)
        {
            if (localMagazineRackIds.Count == 0) return;
            List<int> expired = null;
            foreach (KeyValuePair<int, float> kv in localMagazineRackIds)
            {
                if (now - kv.Value > 15f)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++) localMagazineRackIds.Remove(expired[i]);
            }
        }

        private void PublishTransientMagazineRack(Vector2 position, int id)
        {
            if (id <= 0 || !sessionStarted || IsClient) return;
            EnvironmentState transient = new EnvironmentState
            {
                id = id,
                kind = EnvironmentTrap,
                revision = 1,
                position = position,
                switchDirection = MagazineRackSpawnTrapAction
            };
            PublishEnvironmentState(transient, EnvironmentTriggered, MagazineRackSpawnTrapAction);
        }

        private static void MagazineRackDoEffectPostfix(MagazineRackItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            GameObject rack = MagazineRackInstanceField != null
                ? MagazineRackInstanceField.GetValue(__instance) as GameObject : null;
            if (!MasteryHiddenFloorRules.ShouldSyncMagazineRackUse(
                plugin.sessionStarted, plugin.replayingTrap, rack != null))
            {
                return;
            }
            int id = EnvironmentId(EnvironmentTrap, rack.transform);
            if (id <= 0) return;
            if (plugin.IsClient)
            {
                float now = Time.unscaledTime;
                plugin.PruneLocalMagazineRackIds(now);
                plugin.localMagazineRackIds[id] = now;
                plugin.SendEnvironmentTrapRequest(rack.transform, MagazineRackSpawnTrapAction);
            }
            else if (plugin.hosting)
            {
                plugin.PublishTransientMagazineRack(rack.transform.position, id);
            }
        }

        private static bool ApplyMagazineRackTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsMagazineRackTrapAction(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, MagazineRackSpawnTrapAction))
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
            GameObject prefab = ResolveMagazineRackPrefab();
            if (prefab != null)
            {
                GameObject spawned = UnityEngine.Object.Instantiate(prefab, position.ToVector3ZisY(), Quaternion.identity, null);
                int spawnedId = spawned != null ? EnvironmentId(EnvironmentTrap, spawned.transform) : id;
                __instance.PublishTransientMagazineRack(position, spawnedId > 0 ? spawnedId : id);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool TryReplayMagazineRackTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || packet == null || packet.Length < EnvironmentPacketSize
                || packet[25] != EnvironmentTrap || packet[EnvironmentFlipDirectionOffset] != MagazineRackSpawnTrapAction)
            {
                return true;
            }
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (__instance.replayedMagazineRackFloor != __instance.myFloor)
            {
                __instance.replayedMagazineRackFloor = __instance.myFloor;
                __instance.replayedMagazineRackIds.Clear();
            }
            float now = Time.unscaledTime;
            __instance.PruneLocalMagazineRackIds(now);
            float localAt;
            bool isLocalEcho = __instance.localMagazineRackIds.TryGetValue(id, out localAt) && (now - localAt) <= 15f;
            bool alreadyReplayed = __instance.replayedMagazineRackIds.Contains(id);
            if (!MasteryHiddenFloorRules.ShouldReplayMagazineRackTrap(
                __instance.IsClient, __instance.sessionStarted,
                packet[EnvironmentFlipDirectionOffset], MagazineRackSpawnTrapAction,
                isLocalEcho, alreadyReplayed))
            {
                __result = true;
                return false;
            }
            GameObject prefab = ResolveMagazineRackPrefab();
            if (prefab == null)
            {
                __result = false;
                return false;
            }
            __instance.replayedMagazineRackIds.Add(id);
            UnityEngine.Object.Instantiate(prefab, position.ToVector3ZisY(), Quaternion.identity, null);
            __result = true;
            return false;
        }

        private static IEnumerable<CodeInstruction> BombCompanionAppProjectileTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo retire = AccessTools.Method(typeof(Projectile), "DieInAir");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BombCompanionAppRetireProjectile");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(retire))
                {
                    instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        private static void BombCompanionAppRetireProjectile(Projectile projectile, bool suppressInAirEffects,
            bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted
                && (plugin.remoteProjectileIds.ContainsKey(projectile) || plugin.preparedProjectileIds.ContainsKey(projectile))) return;
            projectile.DieInAir(suppressInAirEffects, allowActorSpawns, allowProjectileSpawns, killedEarly);
        }

        private static void RetireBombCompanionAppProjectiles()
        {
            List<Projectile> targets = new List<Projectile>();
            foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
                if (projectile != null && projectile.GetComponent<ExplosiveModifier>() != null) targets.Add(projectile);
            foreach (Projectile projectile in targets)
                if (projectile != null) projectile.DieInAir();
        }

        private static void ClientBombCompanionAppDoEffectPostfix(BombCompanionAppItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSendClientBombCompanionAppRequest(
                plugin.IsClient, plugin.sessionStarted, __0 != null))
            {
                plugin.SendEnvironmentTrapRequest(__0.transform, BombCompanionAppTrapAction);
            }
        }

        private static bool ApplyBombCompanionAppTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBombCompanionAppTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BombCompanionAppTrapAction))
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
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = enemies.Count - 1; i >= 0; i--)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || actor.IsSignatureEnemy) continue;
                        HealthHaver hh = actor.healthHaver;
                        if (hh == null || hh.IsDead || hh.IsBoss) continue;
                        ExplodeOnDeath explode = actor.GetComponent<ExplodeOnDeath>();
                        if (explode != null && !explode.immuneToIBombApp)
                        {
                            hh.ApplyDamage(2.1474836E+09f, Vector2.zero, "iBomb",
                                CoreDamageTypes.None, DamageCategory.Normal, true);
                        }
                    }
                }
                RetireBombCompanionAppProjectiles();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientIronCoinDoEffectPrefix(IronCoinItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null
                || !MasteryHiddenFloorRules.ShouldSendClientIronCoinRequest(
                    plugin.IsClient, plugin.sessionStarted, __0 != null))
            {
                return true;
            }
            if (__instance.OnUsedVFX != null)
            {
                __0.PlayEffectOnActor(__instance.OnUsedVFX, new Vector3(0f, 0.25f, 0f), false);
            }
            plugin.SendEnvironmentTrapRequest(__0.transform, IronCoinTrapAction);
            return false;
        }

        private static bool ApplyIronCoinTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsIronCoinTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, IronCoinTrapAction))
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
            IronCoinItem prefab = ResolveIronCoinPrefab();
            if (prefab != null && IronCoinSlaughterRoomMethod != null && gm.Dungeon.data.rooms != null)
            {
                List<RoomHandler> candidates = new List<RoomHandler>();
                for (int i = 0; i < gm.Dungeon.data.rooms.Count; i++)
                {
                    RoomHandler room = gm.Dungeon.data.rooms[i];
                    if (room == null || room.visibility != RoomHandler.VisibilityStatus.OBSCURED
                        || !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.All))
                    {
                        continue;
                    }
                    if (room.area != null && room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS)
                    {
                        candidates.Add(room);
                    }
                }
                if (candidates.Count > 0)
                {
                    RoomHandler targetRoom = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                    gm.Dungeon.StartCoroutine((System.Collections.IEnumerator)IronCoinSlaughterRoomMethod.Invoke(
                        prefab, new object[] { targetRoom }));
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static YellowChamberItem ResolveYellowChamberPrefab()
        {
            if (cachedYellowChamberPrefab != null) return cachedYellowChamberPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    YellowChamberItem item = db.Objects[i] as YellowChamberItem;
                    if (item != null)
                    {
                        cachedYellowChamberPrefab = item;
                        return cachedYellowChamberPrefab;
                    }
                }
            }
            YellowChamberItem[] loaded = Resources.FindObjectsOfTypeAll<YellowChamberItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedYellowChamberPrefab = loaded[i];
                    return cachedYellowChamberPrefab;
                }
            }
            return null;
        }

        private static TableFlipItem ResolveTableFlipPrefab(bool needStun, bool needHeat)
        {
            if (needStun && cachedTableStunPrefab != null) return cachedTableStunPrefab;
            if (needHeat && cachedTableHeatPrefab != null) return cachedTableHeatPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    TableFlipItem item = db.Objects[i] as TableFlipItem;
                    if (item == null) continue;
                    if (item.TableStunsEnemies && cachedTableStunPrefab == null) cachedTableStunPrefab = item;
                    if (item.TableHeat && cachedTableHeatPrefab == null) cachedTableHeatPrefab = item;
                }
            }
            if ((needStun && cachedTableStunPrefab == null) || (needHeat && cachedTableHeatPrefab == null))
            {
                TableFlipItem[] loaded = Resources.FindObjectsOfTypeAll<TableFlipItem>();
                for (int i = 0; i < loaded.Length; i++)
                {
                    TableFlipItem item = loaded[i];
                    if (item == null) continue;
                    if (item.TableStunsEnemies && cachedTableStunPrefab == null) cachedTableStunPrefab = item;
                    if (item.TableHeat && cachedTableHeatPrefab == null) cachedTableHeatPrefab = item;
                }
            }
            return needStun ? cachedTableStunPrefab : (needHeat ? cachedTableHeatPrefab : null);
        }

        private static StunEnemiesInRoomItem ResolveChaffGrenadePrefab()
        {
            if (cachedChaffGrenadePrefab != null) return cachedChaffGrenadePrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    SpawnObjectPlayerItem spawn = db.Objects[i] as SpawnObjectPlayerItem;
                    if (spawn == null || spawn.objectToSpawn == null) continue;
                    StunEnemiesInRoomItem stun = spawn.objectToSpawn.GetComponent<StunEnemiesInRoomItem>();
                    if (stun != null)
                    {
                        cachedChaffGrenadePrefab = stun;
                        return cachedChaffGrenadePrefab;
                    }
                }
            }
            StunEnemiesInRoomItem[] loaded = Resources.FindObjectsOfTypeAll<StunEnemiesInRoomItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedChaffGrenadePrefab = loaded[i];
                    return cachedChaffGrenadePrefab;
                }
            }
            return null;
        }

        private bool HasClientReplicaInRoom(RoomHandler room)
        {
            if (room == null) return false;
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor != null && actor.healthHaver != null && actor.healthHaver.IsAlive) return true;
            }
            return false;
        }

        private void QueueClientRoomReplicaDamage(
            RoomHandler room,
            Vector2 center,
            float radius,
            float damage,
            CoreDamageTypes damageTypes,
            bool requireNormalNotGone,
            GameObject burstVfx)
        {
            if (room == null || damage <= 0f || radius <= 0f) return;
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            float sqrRadius = radius * radius;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                if (requireNormalNotGone && (!actor.IsNormalEnemy || actor.IsGone)) continue;
                if ((actor.CenterPosition - center).sqrMagnitude >= sqrRadius) continue;
                int id;
                EnemyState enemy;
                if (!TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != myFloor) continue;
                QueueEnemyHit(id, enemy, damage, Vector2.zero, damageTypes, DamageCategory.Normal,
                    false, null, false, EnemyHitNativePlayerInstantEffect);
                if (burstVfx != null) actor.PlayEffectOnActor(burstVfx, Vector3.zero);
            }
        }

        private static bool ClientYellowChamberEnteredCombatPrefix(YellowChamberItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController owner = __instance != null && YellowChamberPlayerField != null
                ? YellowChamberPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool valid = __instance != null && owner != null && owner == primary && owner.CurrentRoom != null;
            float roll = valid ? UnityEngine.Random.value : 1f;
            if (valid && MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(
                plugin.IsClient, plugin.sessionStarted, true, roll, __instance.ChanceToHappen))
            {
                plugin.SendEnvironmentTrapRequest(owner.transform, YellowChamberCharmTrapAction);
            }
            return false;
        }

        private static bool ApplyYellowChamberTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsYellowChamberTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, YellowChamberCharmTrapAction))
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
            if (__instance.remoteYellowChamberFloor != __instance.hostFloorCounter)
            {
                __instance.remoteYellowChamberFloor = __instance.hostFloorCounter;
                __instance.remoteYellowChamberCharmed.Clear();
            }
            AIActor existing;
            if (__instance.remoteYellowChamberCharmed.TryGetValue(slot, out existing)
                && existing != null && existing.healthHaver != null && existing.healthHaver.IsAlive)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return false;
            }
            YellowChamberItem prefab = ResolveYellowChamberPrefab();
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && prefab.CharmEffect != null && room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    List<AIActor> candidates = new List<AIActor>();
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null
                            || actor.healthHaver.IsBoss || actor.IsHarmlessEnemy || actor.IgnoreForRoomClear)
                        {
                            continue;
                        }
                        candidates.Add(actor);
                    }
                    if (candidates.Count > 1)
                    {
                        AIActor chosen = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                        chosen.IgnoreForRoomClear = true;
                        if (chosen.ParentRoom != null) chosen.ParentRoom.ResetEnemyHPPercentage();
                        chosen.ApplyEffect(prefab.CharmEffect);
                        __instance.remoteYellowChamberCharmed[slot] = chosen;
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private void TickRemoteYellowChamberCharmed()
        {
            if (remoteYellowChamberCharmed.Count == 0) return;
            if (remoteYellowChamberFloor != hostFloorCounter)
            {
                remoteYellowChamberFloor = hostFloorCounter;
                remoteYellowChamberCharmed.Clear();
                return;
            }
            remoteYellowChamberSlotsScratch.Clear();
            remoteYellowChamberSlotsScratch.AddRange(remoteYellowChamberCharmed.Keys);
            YellowChamberItem prefab = ResolveYellowChamberPrefab();
            for (int i = 0; i < remoteYellowChamberSlotsScratch.Count; i++)
            {
                int slot = remoteYellowChamberSlotsScratch[i];
                AIActor enemy;
                if (!remoteYellowChamberCharmed.TryGetValue(slot, out enemy)) continue;
                bool alive = enemy != null && enemy.healthHaver != null && enemy.healthHaver.IsAlive;
                if (!alive)
                {
                    remoteYellowChamberCharmed.Remove(slot);
                    continue;
                }
                bool hasRoom = enemy.ParentRoom != null;
                int remaining = hasRoom ? enemy.ParentRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear) : 0;
                if (!MasteryHiddenFloorRules.ShouldEatRemoteYellowChamberEnemy(alive, hasRoom, remaining))
                {
                    continue;
                }
                remoteYellowChamberCharmed.Remove(slot);
                if (enemy.behaviorSpeculator != null) enemy.behaviorSpeculator.Stun(1f);
                if (enemy.knockbackDoer != null) enemy.knockbackDoer.SetImmobile(true, "YellowChamberItem");
                GameObject vfx = (prefab != null && prefab.EraseVFX != null)
                    ? enemy.PlayEffectOnActor(prefab.EraseVFX, new Vector3(0f, -1f, 0f), false) : null;
                tk2dSpriteAnimator vfxAnimator = vfx != null ? vfx.GetComponent<tk2dSpriteAnimator>() : null;
                if (prefab != null && YellowChamberDelayedDestroyMethod != null)
                {
                    enemy.StartCoroutine((System.Collections.IEnumerator)YellowChamberDelayedDestroyMethod.Invoke(
                        prefab, new object[] { enemy, vfxAnimator }));
                }
                else
                {
                    enemy.EraseFromExistence();
                }
            }
        }

        private static void ClientOnDamagedPassivePostfix(OnDamagedPassiveItem __instance, float __0, float __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = owner != null && owner == primary && owner.CurrentRoom != null;
            if (!MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(
                plugin.IsClient, plugin.sessionStarted, __instance.DoesDamageToEnemiesInRoom,
                __instance.DamageToEnemiesInRoom, __0, __1, __instance.DoesEffectOnArmorLoss, hasRoom))
            {
                return;
            }
            plugin.QueueClientRoomReplicaDamage(owner.CurrentRoom, owner.CenterPosition, 100f,
                __instance.DamageToEnemiesInRoom, CoreDamageTypes.None, false, null);
        }

        private static bool ClientAuraItemDoAuraPrefix(AuraItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (owner == null || owner != primary || owner.CurrentRoom == null) return false;
            if (plugin.clientAuraFloor != plugin.myFloor)
            {
                plugin.clientAuraFloor = plugin.myFloor;
                plugin.clientAuraPendingDamage.Clear();
                plugin.clientAuraLastFlushAt.Clear();
            }
            float rangeMult = AuraGetRangeMultiplierMethod != null
                ? (float)AuraGetRangeMultiplierMethod.Invoke(__instance, null) : 1f;
            float dmgMult = AuraGetDamageMultiplierMethod != null
                ? (float)AuraGetDamageMultiplierMethod.Invoke(__instance, null) : 1f;
            float radius = __instance.AuraRadius * rangeMult;
            float dps = __instance.DamagePerSecond * dmgMult;
            float dt = BraveTime.DeltaTime;
            if (!MasteryHiddenFloorRules.ShouldRunClientAuraProxy(
                plugin.IsClient, plugin.sessionStarted, true, radius, dps, dt))
            {
                return false;
            }
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(owner.CurrentRoom, plugin.clientItemReplicaTargets);
            float now = Time.unscaledTime;
            bool didDamage = false;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                int id;
                EnemyState enemy;
                if (!plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != plugin.myFloor) continue;
                float dist = Vector2.Distance(actor.CenterPosition, owner.CenterPosition);
                float frameDamage = MasteryHiddenFloorRules.ComputeAuraFrameDamage(
                    dps, dt, dist, radius, __instance.DamageFallsOffInRadius);
                if (frameDamage <= 0f) continue;
                didDamage = true;
                float acc;
                plugin.clientAuraPendingDamage.TryGetValue(id, out acc);
                acc += frameDamage;
                float lastFlush;
                if (!plugin.clientAuraLastFlushAt.TryGetValue(id, out lastFlush))
                {
                    lastFlush = now;
                    plugin.clientAuraLastFlushAt[id] = now;
                }
                if (MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(acc, now - lastFlush, 1.0f, 0.2f, 0.05f))
                {
                    plugin.QueueEnemyHit(id, enemy, acc, Vector2.zero, __instance.damageTypes,
                        DamageCategory.Normal, false, null, false, EnemyHitNativePlayerInstantEffect);
                    plugin.clientAuraPendingDamage[id] = 0f;
                    plugin.clientAuraLastFlushAt[id] = now;
                }
                else
                {
                    plugin.clientAuraPendingDamage[id] = acc;
                }
            }
            if (didDamage) owner.DidUnstealthyAction();
            return false;
        }

        private static void ClientTableTechStunPostfix(TableFlipItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = owner != null && owner == primary && owner.CurrentRoom != null;
            if (!MasteryHiddenFloorRules.ShouldSendClientTableTechStunRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.TableStunsEnemies, hasRoom))
            {
                return;
            }
            plugin.SendEnvironmentTrapRequest(owner.transform, TableTechStunTrapAction);
        }

        private static bool ApplyTableTechStunTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsTableTechStunTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, TableTechStunTrapAction))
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
            TableFlipItem prefab = ResolveTableFlipPrefab(true, false);
            float chance = prefab != null ? prefab.ChanceToStun : 1f;
            float duration = prefab != null ? prefab.StunDuration : 4f;
            float radius = prefab != null ? prefab.StunRadius : 10f;
            bool allInRoom = prefab == null || prefab.StunsAllEnemiesInRoom;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || actor.healthHaver == null || actor.healthHaver.IsBoss
                            || actor.behaviorSpeculator == null)
                        {
                            continue;
                        }
                        if (UnityEngine.Random.value >= chance) continue;
                        if (allInRoom || Vector2.Distance(actor.CenterPosition, remote.netPos) < radius)
                        {
                            actor.ClearPath();
                            actor.behaviorSpeculator.Interrupt();
                            actor.behaviorSpeculator.Stun(duration);
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientTableTechHeatPostfix(TableFlipItem __instance, FlippableCover __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (!MasteryHiddenFloorRules.ShouldSendClientTableTechHeatRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.TableHeat,
                __0 != null && __0.transform != null, owner != null && owner == primary))
            {
                return;
            }
            bool hasSynergy = owner.HasActiveBonusSynergy(CustomSynergyType.HIDDEN_TECH_FLARE);
            plugin.SendEnvironmentTrapRequest(__0.transform,
                hasSynergy ? TableTechHeatSynergyTrapAction : TableTechHeatTrapAction);
        }

        private static bool ApplyTableTechHeatTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            bool hasSynergy;
            if (__instance == null || !MasteryHiddenFloorRules.IsTableTechHeatTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, TableTechHeatTrapAction, TableTechHeatSynergyTrapAction, out hasSynergy))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            TableFlipItem prefab = ResolveTableFlipPrefab(false, true);
            if (prefab != null && (prefab.TableHeatEffect != null || prefab.TableHeatSynergyEffect != null))
            {
                gm.Dungeon.StartCoroutine(__instance.HostTableTechHeatRoutine(
                    gm.Dungeon, position, prefab, hasSynergy, slot));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostTableTechHeatRoutine(
            Dungeon dungeon, Vector2 position, TableFlipItem prefab, bool hasSynergy, int slot)
        {
            if (dungeon == null || dungeon.data == null || prefab == null) yield break;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            if (!dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) yield break;
            RoomHandler room = dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (room == null) yield break;
            float modRadius = hasSynergy ? prefab.TableHeatSynergyRadius : prefab.TableHeatRadius;
            float duration = prefab.TableHeatDuration;
            GameActorFireEffect effect = (hasSynergy && prefab.TableHeatSynergyEffect != null)
                ? prefab.TableHeatSynergyEffect : prefab.TableHeatEffect;
            HeatIndicatorController indicator = null;
            GameObject indicatorRes = ResourceCache.Acquire("Global VFX/HeatIndicator") as GameObject;
            if (indicatorRes != null)
            {
                GameObject indObj = UnityEngine.Object.Instantiate(indicatorRes, position.ToVector3ZisY(), Quaternion.identity);
                indicator = indObj != null ? indObj.GetComponent<HeatIndicatorController>() : null;
                if (indicator != null) indicator.CurrentRadius = modRadius;
            }
            Action<AIActor, float> auraAction = delegate(AIActor actor, float dist)
            {
                if (actor != null && effect != null) actor.ApplyEffect(effect);
            };
            float elapsed = 0f;
            while (elapsed < duration && dungeon != null && GameManager.HasInstance && GameManager.Instance.Dungeon == dungeon)
            {
                elapsed += BraveTime.DeltaTime;
                int prevSlot = applyingEffectAttributionSlot;
                applyingEffectAttributionSlot = slot;
                try
                {
                    room.ApplyActionToNearbyEnemies(position, modRadius, auraAction);
                }
                finally
                {
                    applyingEffectAttributionSlot = prevSlot;
                }
                yield return null;
            }
            if (indicator != null) indicator.EndEffect();
        }

        private static bool ClientItemAuthorityPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted;
        }

        private static BaseShopController FindShopByTrapIdOrPosition(int id, Vector2 position)
        {
            List<BaseShopController> shops = StaticReferenceManager.AllShops;
            if (shops == null) return null;
            BaseShopController nearest = null;
            float best = 4f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < shops.Count; i++)
            {
                BaseShopController candidate = shops[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, candidate) == id) return candidate;
                if (finitePos)
                {
                    float sq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = candidate;
                    }
                }
            }
            return nearest;
        }

        private static void HostShopStealableSyncPostfix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance == null) return;
            if (plugin.hostShopStealableFloor != plugin.hostFloorCounter)
            {
                plugin.hostShopStealableFloor = plugin.hostFloorCounter;
                plugin.hostShopStealableState.Clear();
            }
            int id = EnvironmentId(EnvironmentTrap, __instance);
            if (id <= 0) return;
            bool stealable = __instance.IsCapableOfBeingStolenFrom;
            bool prev;
            if (!plugin.hostShopStealableState.TryGetValue(id, out prev)) prev = false;
            if (prev == stealable) return;
            plugin.hostShopStealableState[id] = stealable;
            byte action = stealable ? ShopStealableOnTrapAction : ShopStealableOffTrapAction;
            EnvironmentState state;
            if (!plugin.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = __instance.transform.position };
                plugin.environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = __instance.transform.position;
            state.switchDirection = action;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            plugin.PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private static bool TryReplayShopStealableTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted
                || packet == null || packet.Length < EnvironmentPacketSize || packet[25] != EnvironmentTrap)
                return true;
            byte action = packet[EnvironmentFlipDirectionOffset];
            if (action != ShopStealableOnTrapAction && action != ShopStealableOffTrapAction) return true;
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            BaseShopController shop = FindShopByTrapIdOrPosition(id, position);
            if (shop == null)
            {
                __result = false;
                return false;
            }
            shop.SetCapableOfBeingStolenFrom(action == ShopStealableOnTrapAction, "HostShopStealSync");
            __result = true;
            return false;
        }

        private static int hostRadialSlowShopSeq;

        private static readonly MethodInfo RadialTrapProgram =
            AccessTools.Method(typeof(RadialSlowItem), "ProcessTrapSlow");
        private static readonly MethodInfo RadialHammerProgram =
            AccessTools.Method(typeof(RadialSlowItem), "ProcessHammerSlow");
        private static readonly MethodInfo RadialBehaviorProgram =
            AccessTools.Method(typeof(RadialSlowItem), "ProcessBehaviorSpeculatorSlow");
        private static readonly MethodInfo RadialActiveProgram =
            AccessTools.Method(typeof(RadialSlowItem), "HandleActive");

        private static void StartRadialOwnerClock(PlayerItem item, byte active)
        {
            RadialSlowItem slow = item as RadialSlowItem;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (active != 1 || slow == null || slow.IsCurrentlyActive || gm == null || gm.Dungeon == null
                || gm.PrimaryPlayer == null || !gm.PrimaryPlayer.activeItems.Contains(slow)) return;
            PlayerItemActiveElapsedField.SetValue(slow, 0f);
            gm.Dungeon.StartCoroutine((System.Collections.IEnumerator)RadialActiveProgram.Invoke(slow, null));
        }

        // The native Affect* methods would start HandleActive on the host's shared prefab.
        // Run only their world iterators here; return the gate to the owning item instance.
        private byte ApplyManagedRadialSlow(RadialSlowItem control, RoomHandler room, Vector2 origin)
        {
            float radius = control.EffectRadius;
            int gated = 0;
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null)
            {
                foreach (AIActor actor in enemies)
                {
                    if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null
                        || actor.healthHaver.IsDead || actor.IsGone
                        || (actor.CenterPosition - origin).sqrMagnitude > radius * radius) continue;
                    StartCoroutine(ComposeRadialSlow(actor, RadialSlowProgram(actor, control.InTime,
                        control.HoldTime, control.OutTime, control.MaxTimeModifier)));
                    gated++;
                }
            }
            foreach (ProjectileTrapController trap in StaticReferenceManager.AllProjectileTraps)
            {
                if (trap == null || !trap.isActiveAndEnabled || trap.shootPoint == null
                    || Vector2.Distance(origin, trap.shootPoint.position) > radius) continue;
                trap.StartCoroutine((System.Collections.IEnumerator)RadialTrapProgram.Invoke(control, new object[] { trap }));
                gated++;
            }
            foreach (ForgeHammerController hammer in StaticReferenceManager.AllForgeHammers)
            {
                if (hammer == null || !hammer.isActiveAndEnabled || hammer.sprite == null
                    || Vector2.Distance(origin, hammer.sprite.WorldCenter) > radius) continue;
                hammer.StartCoroutine((System.Collections.IEnumerator)RadialHammerProgram.Invoke(control, new object[] { hammer }));
                gated++;
            }
            if (control.AllowStealing && StaticReferenceManager.AllShops != null)
            {
                foreach (BaseShopController shop in StaticReferenceManager.AllShops)
                {
                    if (shop == null || !shop.isActiveAndEnabled || shop.shopkeepFSM == null
                        || Vector2.Distance(origin, shop.CenterPosition) > radius) continue;
                    AIAnimator shopkeep = shop.shopkeepFSM.GetComponent<AIAnimator>();
                    string stealKey = "HostRadialSlowShop_" + (++hostRadialSlowShopSeq);
                    shop.StartCoroutine(HostProcessShopSlow(shop, shopkeep, control.InTime, control.HoldTime,
                        control.OutTime, control.MaxTimeModifier, stealKey));
                    gated++;
                }
            }
            // Native AffectMajorBreakable slows the behavior but does not start HandleActive.
            int affected = gated;
            foreach (MajorBreakable target in StaticReferenceManager.AllMajorBreakables)
            {
                if (target == null || target.specRigidbody == null || target.specRigidbody.PrimaryPixelCollider == null
                    || target.behaviorSpeculator == null
                    || Vector2.Distance(origin, target.specRigidbody.UnitCenter) > radius) continue;
                target.StartCoroutine((System.Collections.IEnumerator)RadialBehaviorProgram.Invoke(control,
                    new object[] { target.behaviorSpeculator }));
                affected++;
            }
            activeItemRadialControlAccepted++;
            activeItemRadialControlTargets += affected;
            return gated > 0 ? (byte)1 : (byte)0;
        }

        private static System.Collections.IEnumerator HostProcessShopSlow(
            BaseShopController target,
            AIAnimator shopkeep,
            float inTime,
            float holdTime,
            float outTime,
            float maxTimeModifier,
            string stealKey)
        {
            if (target == null) yield break;
            target.SetCapableOfBeingStolenFrom(true, stealKey);
            try
            {
                float elapsed = 0f;
                float holdDuration = holdTime + inTime;
                if (holdDuration > 0f)
                {
                    while (elapsed < holdDuration && target != null && !target.WasCaughtStealing)
                    {
                        elapsed += BraveTime.DeltaTime;
                        if (shopkeep != null) shopkeep.FpsScale = maxTimeModifier;
                        yield return null;
                    }
                }
                elapsed = 0f;
                if (outTime > 0f)
                {
                    while (elapsed < outTime && target != null && !target.WasCaughtStealing)
                    {
                        elapsed += BraveTime.DeltaTime;
                        if (shopkeep != null) shopkeep.FpsScale = Mathf.Lerp(maxTimeModifier, 1f, elapsed / outTime);
                        yield return null;
                    }
                }
            }
            finally
            {
                if (shopkeep != null) shopkeep.FpsScale = 1f;
                if (target != null) target.SetCapableOfBeingStolenFrom(false, stealKey);
            }
        }

        private static void ClientChaffGrenadeHitGroundPostfix(StunEnemiesInRoomItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldSendClientChaffGrenadeRequest(
                plugin.IsClient, plugin.sessionStarted, __instance != null && __instance.transform != null))
            {
                return;
            }
            plugin.SendEnvironmentTrapRequest(__instance.transform, ChaffGrenadeTrapAction);
        }

        private static bool ApplyChaffGrenadeTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsChaffGrenadeTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ChaffGrenadeTrapAction))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            StunEnemiesInRoomItem prefab = ResolveChaffGrenadePrefab();
            float duration = prefab != null ? prefab.StunDuration : 5f;
            bool doParticles = prefab == null || prefab.DoChaffParticles;
            bool allowSteal = prefab == null || prefab.AllowStealing;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor != null && actor.behaviorSpeculator != null)
                        {
                            actor.behaviorSpeculator.Stun(duration);
                        }
                    }
                }
                if (doParticles && room.area != null)
                {
                    GlobalSparksDoer.DoRandomParticleBurst(100,
                        room.area.basePosition.ToVector3(),
                        room.area.basePosition.ToVector3() + room.area.dimensions.ToVector3(),
                        Vector3.up / 3f, 180f, 0f, 0.125f, duration, Color.yellow,
                        GlobalSparksDoer.SparksType.FLOATY_CHAFF);
                }
                if (allowSteal && StaticReferenceManager.AllShops != null)
                {
                    List<BaseShopController> shops = StaticReferenceManager.AllShops;
                    for (int j = 0; j < shops.Count; j++)
                    {
                        if (shops[j] != null && shops[j].GetAbsoluteParentRoom() == room)
                        {
                            shops[j].SetCapableOfBeingStolenFrom(true, "StunEnemiesInRoomItem", duration);
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool EligibleRoomItemTarget(AIActor actor, bool fairy)
        {
            if (actor == null || actor.IsGone || actor.healthHaver == null || actor.healthHaver.IsDead) return false;
            if (!fairy) return !actor.healthHaver.IsBoss;
            return actor.encounterTrackable != null && actor.encounterTrackable.journalData != null
                && actor.encounterTrackable.journalData.PrimaryDisplayName == "#GUNFAIRY_ENCNAME";
        }

        private bool HasRoomItemReplica(PlayerItem item, PlayerController user, bool fairy)
        {
            if (user == null || user.CurrentRoom == null || LocalOwnerForActiveItem(item) != user
                || !IsManagedActiveProfile(item, PendingActiveItemRequest.RoomTarget)) return false;
            List<AIActor> targets = PlayerReplicaRoomTargets(user.CurrentRoom, clientItemReplicaTargets);
            foreach (AIActor actor in targets)
                if (EligibleRoomItemTarget(actor, fairy)) return true;
            return false;
        }

        private static void ClientWandCanBeUsedPostfix(WandOfWonderItem __instance, PlayerController __0,
            ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__result && plugin != null) __result = plugin.HasRoomItemReplica(__instance, __0, false);
        }

        private static bool ClientWandDoEffectPrefix(WandOfWonderItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null || plugin.LocalOwnerForActiveItem(__instance) != __0
                || !plugin.IsManagedActiveProfile(__instance, PendingActiveItemRequest.RoomTarget)) return true;
            plugin.SubmitActiveProfile(__instance, PendingActiveItemRequest.RoomTarget, __0.CenterPosition);
            return false;
        }

        private void CompleteFairyCapture(PlayerItem item, byte detail)
        {
            // Only the matched execution invokes this callback. Bank the grant before
            // confirming, even if the original bottle was dropped, filled or destroyed.
            activeItemFairyGrants++;
            CompleteFairyCapture(item as EmptyBottleItem);
        }

        private void CompleteFairyCapture(EmptyBottleItem bottle)
        {
            PlayerController owner = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (activeItemFairyGrants == 0 || owner == null || owner.activeItems == null) return;
            EmptyBottleItem target = null;
            for (int i = 0; i < owner.activeItems.Count; i++)
            {
                EmptyBottleItem held = owner.activeItems[i] as EmptyBottleItem;
                if (held == null || held.Contents != EmptyBottleItem.EmptyBottleContents.NONE) continue;
                target = held;
                if (bottle == null || ReferenceEquals(held, bottle)) break;
            }
            if (target == null) return;
            target.Contents = EmptyBottleItem.EmptyBottleContents.FAIRY;
            activeItemFairyGrants--;
        }

        // Do not remove a replica, predict the bottle contents or roll client loot. Resolve a
        // fresh target from this seat's current room before committing the profile on the host.
        private static Func<byte> PrepareActiveRoomEffect(EtgMultiplayerPlugin plugin, int slot,
            PlayerItem item, Vector2 origin)
        {
            Peer peer;
            if (!plugin.remotePlayers.TryGetValue(slot, out peer) || peer == null || !peer.hasPos
                || peer.floor != plugin.hostFloorCounter || plugin.IsCoopDown(slot)) return null;
            RoomHandler room = plugin.ResolveRemoteRoom(peer);
            if (room == null) return null;
            RadialSlowItem slow = item as RadialSlowItem;
            if (slow != null) return delegate { return plugin.ApplyManagedRadialSlow(slow, room, origin); };
            List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (actors == null) return null;
            if (item is EmptyBottleItem)
            {
                for (int i = actors.Count - 1; i >= 0; i--)
                {
                    AIActor fairy = actors[i];
                    if (EligibleRoomItemTarget(fairy, true))
                        return delegate { fairy.EraseFromExistence(); return 0; };
                }
                return null;
            }
            WandOfWonderItem wand = item as WandOfWonderItem;
            if (wand == null) return null;
            List<AIActor> targets = actors.FindAll(delegate(AIActor actor) { return EligibleRoomItemTarget(actor, false); });
            if (targets.Count == 0) return null;
            return delegate { ApplyRoomWand(wand, room, targets); return 0; };
        }

        // The native ProcessSingleTarget requires a local PlayerController for its spawn room.
        // Use the resolved remote room instead, with the same per-use item/gun limits and rolls.
        private static void ApplyRoomWand(WandOfWonderItem wand, RoomHandler room, List<AIActor> targets)
        {
            int items = 0, guns = 0;
            int first = wand.AffectsAllEnemiesInRoom ? 0 : UnityEngine.Random.Range(0, targets.Count);
            int end = wand.AffectsAllEnemiesInRoom ? targets.Count : first + 1;
            for (int i = first; i < end; i++)
            {
                AIActor actor = targets[i];
                float itemChance = items == wand.MaxItemsPerRoom ? 0f : wand.ItemChance;
                float gunChance = guns == wand.MaxGunsPerRoom ? 0f : wand.GunChance;
                float roll = UnityEngine.Random.value * (itemChance + gunChance + wand.EnemyChance + wand.VanishChance);
                Vector2 center = actor.CenterPosition;
                actor.EraseFromExistence();
                if (wand.OnEffectVFX != null)
                    SpawnManager.SpawnVFX(wand.OnEffectVFX, center, Quaternion.identity);
                if (roll < itemChance)
                {
                    LootEngine.SpawnItem(wand.ItemTable.SelectByWeight(), center, Vector2.up, 1f);
                    items++;
                }
                else if (roll < itemChance + gunChance)
                {
                    LootEngine.SpawnItem(wand.GunTable.SelectByWeight(), center, Vector2.up, 1f);
                    guns++;
                }
                else if (roll < itemChance + gunChance + wand.EnemyChance)
                {
                    List<EnemyDatabaseEntry> candidates = EnemyDatabase.Instance.Entries.FindAll(
                        delegate(EnemyDatabaseEntry entry) { return entry != null && entry.isNormalEnemy && !entry.isInBossTab; });
                    if (candidates.Count != 0)
                    {
                        AIActor prefab = candidates[UnityEngine.Random.Range(0, candidates.Count)].GetPrefab<AIActor>();
                        AIActor.Spawn(prefab, center.ToIntVector2(VectorConversions.Floor), room, true);
                    }
                }
            }
        }

        private static void ClientEmptyBottleCanBeUsedPostfix(EmptyBottleItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __instance == null || __0 == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __0 != primary || __0.CurrentRoom == null) return;
            if (__instance.Contents == EmptyBottleItem.EmptyBottleContents.NONE)
            {
                __result = plugin.HasRoomItemReplica(__instance, __0, true);
                return;
            }
            if (MasteryHiddenFloorRules.ShouldAllowClientEmptyBottleSoulUse(
                plugin.IsClient, plugin.sessionStarted,
                __instance.Contents == EmptyBottleItem.EmptyBottleContents.ENEMY_SOUL,
                plugin.HasClientReplicaInRoom(__0.CurrentRoom)))
            {
                __result = true;
            }
        }

        private static void ClientEmptyBottleFullCanBeConsumedPostfix(EmptyBottleItem __instance, PlayerController __0, ref bool __result)
        {
            ClientEmptyBottleCanBeUsedPostfix(__instance, __0, ref __result);
        }

        private static bool ClientEmptyBottleDoEffectPrefix(EmptyBottleItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || __0 == null) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = __0 == primary && __0.CurrentRoom != null;
            if (__instance.Contents == EmptyBottleItem.EmptyBottleContents.NONE
                && plugin.HasRoomItemReplica(__instance, __0, true))
            {
                plugin.SubmitActiveProfile(__instance, PendingActiveItemRequest.RoomTarget, __0.CenterPosition,
                    true, 0, 0, plugin.CompleteFairyCapture);
                AkSoundEngine.PostEvent("Play_OBJ_bottle_cork_01", __instance.gameObject);
                return false;
            }
            if (MasteryHiddenFloorRules.ShouldSendClientEmptyBottleSoulDamage(
                plugin.IsClient, plugin.sessionStarted,
                __instance.Contents == EmptyBottleItem.EmptyBottleContents.ENEMY_SOUL,
                __instance.SoulDamage, hasRoom))
            {
                plugin.QueueClientRoomReplicaDamage(__0.CurrentRoom, __0.transform.position.XY(),
                    100f, __instance.SoulDamage, CoreDamageTypes.None, true, __instance.OnBurstDamageVFX);
            }
            return true;
        }

        private static bool ClientSenseOfDirectionDoEffectPrefix(SenseOfDirectionItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || __instance == null || __0 == null
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null)
            {
                return true;
            }
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            bool hasExit = false;
            RoomHandler floorBossRoom = null;
            RoomHandler anyBossRoom = null;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.EXIT)
                {
                    hasExit = true;
                    break;
                }
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
                {
                    if (anyBossRoom == null) anyBossRoom = room;
                    if (floorBossRoom == null
                        && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
                    {
                        floorBossRoom = room;
                    }
                }
            }
            bool hasLich = false;
            if (!hasExit && StaticReferenceManager.AllEnemies != null)
            {
                List<AIActor> allEnemies = StaticReferenceManager.AllEnemies;
                for (int j = 0; j < allEnemies.Count; j++)
                {
                    if (allEnemies[j] != null && allEnemies[j].GetComponent<LichDeathController>() != null)
                    {
                        hasLich = true;
                        break;
                    }
                }
            }
            RoomHandler targetRoom = floorBossRoom != null ? floorBossRoom : anyBossRoom;
            if (!MasteryHiddenFloorRules.ShouldUseSenseOfDirectionBossFallback(
                plugin.IsClient, plugin.sessionStarted, hasExit, hasLich, targetRoom != null))
            {
                return true;
            }
            RoomHandler currentRoom = __0.CurrentRoom;
            if (currentRoom != null && targetRoom != currentRoom)
            {
                List<RoomHandler> path = SenseOfDirectionItem.FindPathBetweenNodes(currentRoom, targetRoom, rooms);
                IntVector2 targetCell = __0.CenterPosition.ToIntVector2(VectorConversions.Floor);
                if (path != null && path.Count > 0 && (path[0] != currentRoom || path.Count >= 2))
                {
                    RoomHandler nextRoom = path[0] != currentRoom ? path[0] : path[1];
                    RuntimeExitDefinition exitDef = currentRoom.GetExitDefinitionForConnectedRoom(nextRoom);
                    if (exitDef != null) targetCell = exitDef.GetUpstreamBasePosition();
                }
                Vector2 dir = targetCell.ToCenterVector2() - __0.CenterPosition;
                if (__instance.arrowVFX != null)
                {
                    SpawnManager.SpawnVFX(__instance.arrowVFX,
                        __0.SpriteBottomCenter + dir.ToVector3ZUp().normalized,
                        Quaternion.Euler(0f, 0f, BraveMathCollege.Atan2Degrees(dir)), false);
                }
            }
            return false;
        }

        private static RadialCharmItem ResolveRadialCharmPrefab()
        {
            if (cachedRadialCharmPrefab != null) return cachedRadialCharmPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    RadialCharmItem item = db.Objects[i] as RadialCharmItem;
                    if (item != null)
                    {
                        cachedRadialCharmPrefab = item;
                        return cachedRadialCharmPrefab;
                    }
                }
            }
            RadialCharmItem[] loaded = Resources.FindObjectsOfTypeAll<RadialCharmItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedRadialCharmPrefab = loaded[i];
                    return cachedRadialCharmPrefab;
                }
            }
            return null;
        }

        private static ShrinkEnemiesInRoomItem ResolveShrinkEnemiesPrefab()
        {
            if (cachedShrinkEnemiesPrefab != null) return cachedShrinkEnemiesPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    ShrinkEnemiesInRoomItem item = db.Objects[i] as ShrinkEnemiesInRoomItem;
                    if (item != null)
                    {
                        cachedShrinkEnemiesPrefab = item;
                        return cachedShrinkEnemiesPrefab;
                    }
                }
            }
            ShrinkEnemiesInRoomItem[] loaded = Resources.FindObjectsOfTypeAll<ShrinkEnemiesInRoomItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedShrinkEnemiesPrefab = loaded[i];
                    return cachedShrinkEnemiesPrefab;
                }
            }
            return null;
        }

        private static WingsItem ResolveCatThronePrefab()
        {
            if (cachedCatThronePrefab != null) return cachedCatThronePrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    WingsItem item = db.Objects[i] as WingsItem;
                    if (item != null && item.IsCatThrone)
                    {
                        cachedCatThronePrefab = item;
                        return cachedCatThronePrefab;
                    }
                }
            }
            WingsItem[] loaded = Resources.FindObjectsOfTypeAll<WingsItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && loaded[i].IsCatThrone)
                {
                    cachedCatThronePrefab = loaded[i];
                    return cachedCatThronePrefab;
                }
            }
            return null;
        }

        private static void EnsureGlobalStatPassiveCaches()
        {
            if (cachedGundromedaPickupIds != null && cachedEnemyBulletSpeedPickupIds != null) return;
            List<int> gundromedaIds = new List<int>();
            List<int> speedIds = new List<int>();
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    PickupObject obj = db.Objects[i];
                    if (obj == null || obj.PickupObjectId <= 0) continue;
                    GundromedaStrain g = obj as GundromedaStrain;
                    if (g != null)
                    {
                        if (cachedGundromedaPrefab == null) cachedGundromedaPrefab = g;
                        gundromedaIds.Add(obj.PickupObjectId);
                    }
                    EnemyBulletSpeedItem s = obj as EnemyBulletSpeedItem;
                    if (s != null)
                    {
                        if (cachedEnemyBulletSpeedPrefab == null) cachedEnemyBulletSpeedPrefab = s;
                        speedIds.Add(obj.PickupObjectId);
                    }
                }
            }
            if (cachedGundromedaPrefab == null)
            {
                GundromedaStrain[] loadedG = Resources.FindObjectsOfTypeAll<GundromedaStrain>();
                for (int i = 0; i < loadedG.Length; i++)
                {
                    if (loadedG[i] != null)
                    {
                        cachedGundromedaPrefab = loadedG[i];
                        break;
                    }
                }
            }
            if (cachedEnemyBulletSpeedPrefab == null)
            {
                EnemyBulletSpeedItem[] loadedS = Resources.FindObjectsOfTypeAll<EnemyBulletSpeedItem>();
                for (int i = 0; i < loadedS.Length; i++)
                {
                    if (loadedS[i] != null)
                    {
                        cachedEnemyBulletSpeedPrefab = loadedS[i];
                        break;
                    }
                }
            }
            cachedGundromedaPickupIds = gundromedaIds.ToArray();
            cachedEnemyBulletSpeedPickupIds = speedIds.ToArray();
        }

        private int CountRemotePeersHoldingAnyPickupId(int[] pickupIds)
        {
            if (pickupIds == null || pickupIds.Length == 0) return 0;
            int count = 0;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                PlayerVitals vitals;
                if (!playerVitals.TryGetValue(slot, out vitals) || vitals == null || string.IsNullOrEmpty(vitals.equipText))
                {
                    continue;
                }
                for (int k = 0; k < pickupIds.Length; k++)
                {
                    if (MasteryHiddenFloorRules.EquipTextContainsPickupId(vitals.equipText, pickupIds[k]))
                    {
                        count++;
                        break;
                    }
                }
            }
            return count;
        }

        private void ResetRemoteGlobalStatPassivesOnHost()
        {
            float nextHealth;
            float healthDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                1f, appliedRemoteGundromedaFactor, out nextHealth);
            if (healthDelta != 1f)
            {
                AIActor.HealthModifier *= healthDelta;
                appliedRemoteGundromedaFactor = nextHealth;
            }
            float nextSpeed;
            float speedDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                1f, appliedRemoteEnemyBulletSpeedFactor, out nextSpeed);
            if (speedDelta != 1f)
            {
                Projectile.BaseEnemyBulletSpeedMultiplier *= speedDelta;
                appliedRemoteEnemyBulletSpeedFactor = nextSpeed;
            }
        }

        private void ReconcileRemoteGlobalStatPassivesOnHost()
        {
            if (IsClient || !hosting || !sessionStarted)
            {
                ResetRemoteGlobalStatPassivesOnHost();
                return;
            }
            EnsureGlobalStatPassiveCaches();
            int gundromedaCount = CountRemotePeersHoldingAnyPickupId(cachedGundromedaPickupIds);
            float gundromedaPct = cachedGundromedaPrefab != null ? cachedGundromedaPrefab.percentageHealthReduction : 0.1f;
            float desiredHealthFactor = MasteryHiddenFloorRules.ComputeStackedReductionFactor(gundromedaCount, gundromedaPct);
            float nextHealth;
            float healthDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                desiredHealthFactor, appliedRemoteGundromedaFactor, out nextHealth);
            if (healthDelta != 1f)
            {
                AIActor.HealthModifier *= healthDelta;
                appliedRemoteGundromedaFactor = nextHealth;
            }
            int speedCount = CountRemotePeersHoldingAnyPickupId(cachedEnemyBulletSpeedPickupIds);
            float speedPct = cachedEnemyBulletSpeedPrefab != null ? cachedEnemyBulletSpeedPrefab.percentageSpeedReduction : 0.25f;
            float desiredSpeedFactor = MasteryHiddenFloorRules.ComputeStackedReductionFactor(speedCount, speedPct);
            float nextSpeed;
            float speedDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                desiredSpeedFactor, appliedRemoteEnemyBulletSpeedFactor, out nextSpeed);
            if (speedDelta != 1f)
            {
                Projectile.BaseEnemyBulletSpeedMultiplier *= speedDelta;
                appliedRemoteEnemyBulletSpeedFactor = nextSpeed;
            }
        }

        private bool HasClientRoomClearReplicaInRoom(RoomHandler room)
        {
            if (room == null) return false;
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor != null && actor.healthHaver != null && actor.healthHaver.IsAlive && !actor.IgnoreForRoomClear)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool BracketKeyDamagePrefix(DamageEnemiesInRadiusItem __instance)
        {
            return __instance.PickupObjectId != MasteryHiddenFloorRules.BracketKeyPickupId || ClientItemAuthorityPrefix();
        }

        private static bool ClientBracketKeyDoEffectPrefix(DamageEnemiesInRadiusItem __instance, PlayerController __0,
            ref bool? __state)
        {
            if (BracketKeyDamagePrefix(__instance)) return true;
            if (__0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                || __0.CurrentRoom == null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            Vector2 center = __0.CenterPosition;
            bool sent = plugin.SendCustomEnvironmentTrapRequest(EnvironmentId(EnvironmentTrap, __0.transform),
                center, BracketKeyTrapAction);
            plugin.LogBoth("BRACKET-KEY request slot=" + plugin.mySlot + " center=" + center
                + (sent ? " txn=" + plugin.environmentRequestCounter : " not queued"));
            __state = __instance.PreventsReinforcements;
            __instance.PreventsReinforcements = false;
            clientProjectileRoomTargetsDepth++;
            return true;
        }

        private static void ClientBracketKeyDoEffectFinalizer(DamageEnemiesInRadiusItem __instance, bool? __state)
        {
            if (!__state.HasValue) return;
            clientProjectileRoomTargetsDepth--;
            __instance.PreventsReinforcements = __state.Value;
        }

        private static bool ApplyBracketKeyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBracketKeyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BracketKeyTrapAction))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !IsFinite(position.x) || !IsFinite(position.y)
                || !IsFinite(remote.netPos.x) || !IsFinite(remote.netPos.y)
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.LogBoth("BRACKET-KEY rejected slot=" + slot + " txn=" + txn + " invalid user or center=" + position);
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            // The synced position bounds the request; only the actual cast center selects the room and targets.
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
            DamageEnemiesInRadiusItem prefab = PickupObjectDatabase.HasInstance
                ? PickupObjectDatabase.GetById(MasteryHiddenFloorRules.BracketKeyPickupId) as DamageEnemiesInRadiusItem : null;
            bool missingItem = prefab == null || prefab.PickupObjectId != MasteryHiddenFloorRules.BracketKeyPickupId;
            if (room == null || room.area == null || missingItem)
            {
                __instance.LogBoth("BRACKET-KEY rejected slot=" + slot + " txn=" + txn
                    + (missingItem ? " missing item 439" : " missing room at " + position));
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            bool isBossRoom = room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
            int clearedLayers = 0;
            if (MasteryHiddenFloorRules.ShouldClearReinforcementsForBracketKey(prefab.PreventsReinforcements, isBossRoom))
            {
                // A clear attempt alone is not evidence of an effect. The game may replace the list.
                var layers = GunSoulReinforcements == null ? null
                    : GunSoulReinforcements.GetValue(room) as List<PrototypeRoomObjectLayer>;
                int beforeClear = layers == null ? 0 : layers.Count;
                room.ClearReinforcementLayers();
                if (beforeClear > 0)
                {
                    var remaining = GunSoulReinforcements.GetValue(room) as List<PrototypeRoomObjectLayer>;
                    clearedLayers = Math.Max(0, beforeClear - (remaining == null ? 0 : remaining.Count));
                }
                else if (GunSoulReinforcements == null)
                {
                    __instance.LogBoth("BRACKET-KEY txn=" + txn + " cannot verify reinforcement clear");
                }
            }
            List<AIActor> enemies = new List<AIActor>();
            room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All, ref enemies);
            int damaged = 0;
            int prevSlot = __instance.applyingEffectAttributionSlot;
            __instance.applyingEffectAttributionSlot = slot;
            try
            {
                for (int i = 0; enemies != null && i < enemies.Count; i++)
                {
                    AIActor actor = enemies[i];
                    if (actor == null || !actor.IsNormalEnemy) continue;
                    HealthHaver health = actor.healthHaver;
                    if (health == null || health.IsDead) continue;
                    Vector2 target = actor.CenterPosition;
                    if (!(Vector2.Distance(position, target) <= prefab.EffectRadius)) continue;
                    float before = health.GetCurrentHealth() + health.Armor;
                    health.ApplyDamage(prefab.Damage, Vector2.zero, string.Empty);
                    if (health.GetCurrentHealth() + health.Armor < before) damaged++;
                    if (prefab.OnTargetEffectVFX != null)
                    {
                        SpawnManager.SpawnVFX(prefab.OnTargetEffectVFX, target, Quaternion.identity, false);
                    }
                }
            }
            finally { __instance.applyingEffectAttributionSlot = prevSlot; }
            byte answer = damaged > 0 || clearedLayers > 0 ? EnvironmentAckApplied : EnvironmentAckUnknown;
            __instance.SendEnvironmentAck(source, answer, txn, id, 0f);
            __instance.LogBoth("BRACKET-KEY slot=" + slot + " txn=" + txn + " center=" + position
                + " boss=" + isBossRoom + " damaged=" + damaged + " clearedLayers=" + clearedLayers + " ack=" + answer);
            return false;
        }

        private static void ClientRadialCharmDoEffectPostfix(AffectEnemiesInRadiusItem __instance, PlayerController __0)
        {
            RadialCharmItem charm = __instance as RadialCharmItem;
            if (charm == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = __0 != null && __0 == primary && __0.CurrentRoom != null;
            if (!MasteryHiddenFloorRules.ShouldSendClientRadialCharmRequest(
                plugin.IsClient, plugin.sessionStarted, charm.DoCharm, hasRoom))
            {
                return;
            }
            plugin.SendEnvironmentTrapRequest(__0.transform, RadialCharmTrapAction);
            if (charm.HasProjectileSynergy && charm.SynergyVolley != null
                && __0.HasActiveBonusSynergy(charm.ProjectileSynergyRequired))
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(__0.CurrentRoom, plugin.clientItemReplicaTargets);
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor actor = targets[i];
                    if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null || actor.healthHaver.IsDead)
                    {
                        continue;
                    }
                    if (Vector2.Distance(__0.CenterPosition, actor.CenterPosition) <= charm.EffectRadius)
                    {
                        VolleyUtility.FireVolley(charm.SynergyVolley, __0.CenterPosition,
                            actor.CenterPosition - __0.CenterPosition, __0);
                    }
                }
            }
        }

        private static bool ApplyRadialCharmTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRadialCharmTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RadialCharmTrapAction))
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
            RadialCharmItem prefab = ResolveRadialCharmPrefab();
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && prefab.DoCharm && prefab.CharmEffect != null)
            {
                Vector2 origin = remote.netPos;
                if (room != null)
                {
                    List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                    if (enemies != null)
                    {
                        for (int i = 0; i < enemies.Count; i++)
                        {
                            AIActor actor = enemies[i];
                            if (actor == null || !actor.IsNormalEnemy) continue;
                            if (Vector2.Distance(origin, actor.CenterPosition) <= prefab.EffectRadius)
                            {
                                actor.ApplyEffect(prefab.CharmEffect);
                                if (prefab.OnTargetEffectVFX != null)
                                {
                                    SpawnManager.SpawnVFX(prefab.OnTargetEffectVFX, actor.CenterPosition, Quaternion.identity, false);
                                }
                            }
                        }
                    }
                }
                List<BaseShopController> shops = StaticReferenceManager.AllShops;
                if (shops != null)
                {
                    for (int j = 0; j < shops.Count; j++)
                    {
                        BaseShopController shop = shops[j];
                        if (shop == null) continue;
                        if (Vector2.Distance(origin, shop.CenterPosition) <= prefab.EffectRadius)
                        {
                            FakeGameActorEffectHandler fakeHandler = shop.GetComponentInChildren<FakeGameActorEffectHandler>();
                            if (fakeHandler != null) fakeHandler.ApplyEffect(prefab.CharmEffect);
                            shop.SetCapableOfBeingStolenFrom(true, "RadialCharmItem", prefab.CharmEffect.duration);
                            if (prefab.OnTargetEffectVFX != null)
                            {
                                SpawnManager.SpawnVFX(prefab.OnTargetEffectVFX, shop.CenterPosition, Quaternion.identity, false);
                            }
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientShrinkEnemiesDoEffectPostfix(AffectEnemiesInRoomItem __instance, PlayerController __0)
        {
            ShrinkEnemiesInRoomItem shrink = __instance as ShrinkEnemiesInRoomItem;
            if (shrink == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = __0 != null && __0 == primary && __0.CurrentRoom != null;
            if (MasteryHiddenFloorRules.ShouldSendClientShrinkEnemiesRequest(plugin.IsClient, plugin.sessionStarted, hasRoom))
            {
                plugin.SendEnvironmentTrapRequest(__0.transform, ShrinkEnemiesTrapAction);
            }
        }

        private static bool ApplyShrinkEnemiesTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsShrinkEnemiesTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ShrinkEnemiesTrapAction))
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
            ShrinkEnemiesInRoomItem prefab = ResolveShrinkEnemiesPrefab();
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || actor.healthHaver == null) continue;
                        if (!prefab.AffectsBosses && actor.healthHaver.IsBoss) continue;
                        actor.StartCoroutine(HostShrinkEnemyRoutine(actor, prefab));
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static System.Collections.IEnumerator HostShrinkEnemyRoutine(AIActor target, ShrinkEnemiesInRoomItem prefab)
        {
            if (target == null || prefab == null) yield break;
            Vector2 startScale = target.EnemyScale;
            int cachedLayer = target.gameObject.layer;
            int cachedOutlineLayer = cachedLayer;
            bool depixelate = prefab.DepixelatesTargets;
            if (depixelate)
            {
                int unpix = LayerMask.NameToLayer("Unpixelated");
                target.gameObject.layer = unpix;
                if (target.sprite != null) cachedOutlineLayer = SpriteOutlineManager.ChangeOutlineLayer(target.sprite, unpix);
            }
            target.ClearPath();
            DazedBehavior db = new DazedBehavior
            {
                PointReachedPauseTime = 0.5f,
                PathInterval = 0.5f
            };
            bool modifiedWeight = target.knockbackDoer != null;
            if (modifiedWeight) target.knockbackDoer.weight /= 3f;
            bool modifiedDmg = target.healthHaver != null;
            if (modifiedDmg) target.healthHaver.AllDamageMultiplier *= prefab.DamageMultiplier;
            if (target.behaviorSpeculator != null)
            {
                target.behaviorSpeculator.OverrideBehaviors.Insert(0, db);
                target.behaviorSpeculator.RefreshBehaviors();
            }
            float elapsed = 0f;
            while (target != null && elapsed < prefab.ShrinkTime)
            {
                elapsed += target.LocalDeltaTime;
                target.EnemyScale = Vector2.Lerp(startScale, prefab.TargetScale, elapsed / prefab.ShrinkTime);
                yield return null;
            }
            elapsed = 0f;
            while (target != null && elapsed < prefab.HoldTime)
            {
                elapsed += target.LocalDeltaTime;
                yield return null;
            }
            elapsed = 0f;
            while (target != null && elapsed < prefab.RegrowTime)
            {
                elapsed += target.LocalDeltaTime;
                target.EnemyScale = Vector2.Lerp(prefab.TargetScale, startScale, elapsed / prefab.RegrowTime);
                yield return null;
            }
            if (target != null)
            {
                if (modifiedWeight && target.knockbackDoer != null) target.knockbackDoer.weight *= 3f;
                if (modifiedDmg && target.healthHaver != null) target.healthHaver.AllDamageMultiplier /= prefab.DamageMultiplier;
                if (target.behaviorSpeculator != null)
                {
                    target.behaviorSpeculator.OverrideBehaviors.Remove(db);
                    target.behaviorSpeculator.RefreshBehaviors();
                }
                if (depixelate)
                {
                    target.gameObject.layer = cachedLayer;
                    if (target.sprite != null) SpriteOutlineManager.ChangeOutlineLayer(target.sprite, cachedOutlineLayer);
                }
            }
        }

        private static void ClientSpawnObjectCanBeUsedPostfix(
            SpawnObjectPlayerItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __instance == null || __0 == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __0 != primary || __0.CurrentRoom == null) return;
            bool blockedByCigs = __instance.IsCigarettes && __0.healthHaver != null && !__0.healthHaver.IsVulnerable;
            if (MasteryHiddenFloorRules.ShouldAllowClientSpawnObjectWithEnemiesUse(
                plugin.IsClient, plugin.sessionStarted, __instance.RequireEnemiesInRoom,
                blockedByCigs, plugin.HasClientReplicaInRoom(__0.CurrentRoom)))
            {
                __result = true;
            }
        }

        private static void ClientActiveSummonCanBeUsedPostfix(
            ActiveSummonItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __instance == null || __0 == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __0 != primary || __0.CurrentRoom == null) return;
            if (MasteryHiddenFloorRules.ShouldAllowClientActiveSummonUse(
                plugin.IsClient, plugin.sessionStarted, plugin.HasClientRoomClearReplicaInRoom(__0.CurrentRoom)))
            {
                __result = true;
            }
        }

        private static bool ClientActiveSummonHandleLifespanPrefix(
            ActiveSummonItem __instance, GameObject __0, PlayerController __1, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __1 == null || __1 != primary)
            {
                return true;
            }
            __result = plugin.ClientActiveSummonLifespanRoutine(__instance, __0, __1);
            return false;
        }

        private System.Collections.IEnumerator ClientActiveSummonLifespanRoutine(
            ActiveSummonItem item, GameObject targetCompanion, PlayerController owner)
        {
            if (item == null) yield break;
            if (PlayerItemIsCurrentlyActiveField != null) PlayerItemIsCurrentlyActiveField.SetValue(item, true);
            if (PlayerItemActiveDurationField != null) PlayerItemActiveDurationField.SetValue(item, item.Lifespan);
            if (PlayerItemActiveElapsedField != null) PlayerItemActiveElapsedField.SetValue(item, 0f);
            float elapsed = 0f;
            while (MasteryHiddenFloorRules.ShouldContinueClientActiveSummonLifespan(
                owner != null && owner.CurrentRoom != null,
                owner != null && owner.CurrentRoom != null && HasClientRoomClearReplicaInRoom(owner.CurrentRoom),
                elapsed, item.Lifespan))
            {
                elapsed += BraveTime.DeltaTime;
                if (PlayerItemActiveElapsedField != null) PlayerItemActiveElapsedField.SetValue(item, elapsed);
                yield return null;
            }
            if (PlayerItemIsCurrentlyActiveField != null) PlayerItemIsCurrentlyActiveField.SetValue(item, false);
            GameObject extant = ActiveSummonExtantCompanionField != null
                ? ActiveSummonExtantCompanionField.GetValue(item) as GameObject : null;
            if (extant == targetCompanion && ActiveSummonDestroyCompanionMethod != null)
            {
                ActiveSummonDestroyCompanionMethod.Invoke(item, null);
            }
        }

        private static void ClientCardboardBoxCanAnyBossSeePostfix(
            CardboardBoxItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __0 == null || __0.CurrentRoom == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __0 != primary) return;
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(__0.CurrentRoom, plugin.clientItemReplicaTargets);
            Vector2 playerCenter = __0.CenterPosition;
            int visibilityMask = CollisionMask.StandardEnemyVisibilityMask;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor boss = targets[i];
                if (boss == null || boss.specRigidbody == null || boss.healthHaver == null
                    || !boss.healthHaver.IsBoss || boss.healthHaver.IsDead)
                {
                    continue;
                }
                Vector2 bossCenter = boss.specRigidbody.UnitCenter;
                Vector2 delta = playerCenter - bossCenter;
                RaycastResult rayResult;
                bool hit = PhysicsEngine.Instance.Raycast(bossCenter, delta, delta.magnitude, out rayResult,
                    true, true, visibilityMask, null, false, null, boss.specRigidbody);
                bool seen = hit && rayResult.SpeculativeRigidbody != null && rayResult.SpeculativeRigidbody.gameObject == __0.gameObject;
                RaycastResult.Pool.Free(ref rayResult);
                if (MasteryHiddenFloorRules.ShouldOverrideClientCardboardBossSight(
                    plugin.IsClient, plugin.sessionStarted, __result, seen))
                {
                    __result = true;
                    return;
                }
            }
        }

        private static void ClientWingsUpdatePostfix(WingsItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || !__instance.IsCatThrone || __instance.CatCharmEffect == null
                || __instance.CatThroneCharmGuids == null || __instance.CatThroneCharmGuids.Count == 0)
            {
                return;
            }
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (owner == null || owner != primary || owner.CurrentRoom == null
                || !owner.HasActiveBonusSynergy(CustomSynergyType.TRUE_CAT_KING))
            {
                return;
            }
            float now = Time.unscaledTime;
            if (now - plugin.clientCatThroneLastSentAt < 0.5f) return;
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(owner.CurrentRoom, plugin.clientItemReplicaTargets);
            bool hasCandidate = false;
            string charmId = __instance.CatCharmEffect.effectIdentifier;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                if (!__instance.CatThroneCharmGuids.Contains(actor.EnemyGuid)) continue;
                if (actor.GetEffect(charmId) != null) continue;
                hasCandidate = true;
                break;
            }
            if (MasteryHiddenFloorRules.ShouldSendClientCatThroneCharmRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.IsCatThrone,
                true, hasCandidate, now - plugin.clientCatThroneLastSentAt, 0.5f))
            {
                plugin.clientCatThroneLastSentAt = now;
                plugin.SendEnvironmentTrapRequest(owner.transform, CatThroneCharmTrapAction);
            }
        }

        private static bool ApplyCatThroneCharmTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsCatThroneCharmTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, CatThroneCharmTrapAction))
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
            WingsItem prefab = ResolveCatThronePrefab();
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && prefab.CatCharmEffect != null && prefab.CatThroneCharmGuids != null && room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    string charmId = prefab.CatCharmEffect.effectIdentifier;
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || !prefab.CatThroneCharmGuids.Contains(actor.EnemyGuid)) continue;
                        if (actor.GetEffect(charmId) != null) continue;
                        actor.ApplyEffect(prefab.CatCharmEffect);
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private int EnvironmentWirePickupId(int localId)
        {
            return pickupWireMap != null ? pickupWireMap.ToWirePickupId(localId) : -1;
        }

        private PickupObject EnvironmentPickupPrefab(int wireId)
        {
            int local = pickupWireMap != null ? pickupWireMap.FromWirePickupId(wireId) : -1;
            return local >= 0 && PickupObjectDatabase.HasInstance ? PickupObjectDatabase.GetById(local) : null;
        }

        private bool SendCustomEnvironmentTrapRequest(int customId, Vector2 position, byte direction, int sourceWire = 0)
        {
            // Only these actions name a pickup in @8. Others name entities, native DB entries,
            // quantities or already-packed parameters; never translate those as inventory IDs.
            switch (direction)
            {
                case AuraSynergyTrapAction: case BarrageSynergyTrapAction: case BlastBootsExplosionTrapAction:
                case ThrownGoopTrapAction: case PassiveGooperTrapAction: case PassiveGooperSynergyTrapAction:
                case WingsRollGoopTrapAction: case ProximityMineSpawnTrapAction: case RemoteMineDetonateTrapAction:
                case DecoySpawnTrapAction: case TargetedTransmogrifyTrapAction: case PuzzleBoxRitualTrapAction:
                case RelodestoneStartTrapAction: case FortuneFavorTrapAction: case DodgeRollSynergyGoopTrapAction:
                case GooperSynergyGoopTrapAction: case PlayerOrbitalExplosionTrapAction:
                case AuraOnReloadIgniteTrapAction: case AuraOnReloadIgniteSynergyTrapAction:
                    customId = EnvironmentWirePickupId(customId);
                    break;
            }
            if (customId <= 0 || !TransportReady || !HasManualPeer) return false;
            if (pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity) return false;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return false;
            uint txn = ++environmentRequestCounter;
            if (txn == 0) txn = ++environmentRequestCounter;
            byte[] packet = BuildEnvironmentTrapRequestPacket(customId, position, txn, direction);
            // For these effects @8 is the enemy; @32 identifies the pickup. Only C5/DE permit no source (-1).
            if (direction == AppliesGoopDoerTrapAction || direction == ClientBeamTransmogTrapAction
                || direction == SpikedArmorIgniteTrapAction || direction == PinkGuonCharmTrapAction || direction == GrappleHitEnemyTrapAction)
                ProjectileWire.WriteUInt32(packet, 32, unchecked((uint)sourceWire));
            DispatchEnvironmentRequest(packet, customId, txn);
            // Dispatch may reject a terminal request before registering it or pacing it.
            if (direction == SupplyDropTrapAction || direction == RemoteMineDetonateTrapAction
                || direction == ClientBleedStatusTrapAction)
                return pendingEnvironmentRequests.ContainsKey(txn) || pendingEnvironmentSends.Contains(packet);
            return true;
        }

        private static int ResolveThrownGoopPickupId(ThrownGoopItem thrown)
        {
            if (thrown == null || thrown.goop == null) return 0;
            if (thrownGoopPickupIds == null)
            {
                PickupObjectDatabase db = PickupObjectDatabase.Instance;
                if (db == null || db.Objects == null) return 0;
                thrownGoopPickupIds = new Dictionary<GoopDefinition, int>();
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    SpawnObjectPlayerItem spawn = db.Objects[i] as SpawnObjectPlayerItem;
                    if (spawn == null || spawn.PickupObjectId <= 0 || spawn.objectToSpawn == null) continue;
                    ThrownGoopItem comp = spawn.objectToSpawn.GetComponent<ThrownGoopItem>();
                    if (comp == null || comp.goop == null) continue;
                    // Two pickup prefabs sharing a definition may still have different radii.
                    thrownGoopPickupIds[comp.goop] = thrownGoopPickupIds.ContainsKey(comp.goop) ? 0 : spawn.PickupObjectId;
                }
            }
            int pickupId;
            return thrownGoopPickupIds.TryGetValue(thrown.goop, out pickupId) ? pickupId : 0;
        }

        private static void ClientAuraSynergyReloadPostfix(
            AuraSynergyProcessor __instance, PlayerController __0, Gun __1, bool __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || __1 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            bool hasSynergy = __0 != null && __0.HasActiveBonusSynergy(__instance.RequiredSynergy);
            int gunId = __1.PickupObjectId;
            PlayerController owner = __1.CurrentOwner as PlayerController;
            // A reload press is delivered even on a full clip. Match the first HandleReloadTrigger iteration.
            if (MasteryHiddenFloorRules.ShouldSendClientAuraSynergyRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.TriggeredOnReload, hasSynergy, isLocal, gunId)
                && __1.IsReloading && __1.enabled && owner != null && owner.CurrentRoom != null
                && !Dungeon.IsGenerating && (!__instance.HasOverrideDuration || __instance.OverrideDuration > 0f))
            {
                plugin.SendCustomEnvironmentTrapRequest(gunId, __0.CenterPosition, AuraSynergyTrapAction);
            }
        }

        private static bool ApplyAuraSynergyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsAuraSynergyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, AuraSynergyTrapAction, id))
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
            Gun gunPrefab = __instance.EnvironmentPickupPrefab(id) as Gun;
            if (gunPrefab != null)
            {
                AuraSynergyProcessor[] procs = gunPrefab.GetComponents<AuraSynergyProcessor>();
                for (int i = 0; i < procs.Length; i++)
                {
                    AuraSynergyProcessor proc = procs[i];
                    if (proc == null || !proc.TriggeredOnReload) continue;
                    float duration = proc.HasOverrideDuration ? proc.OverrideDuration : Mathf.Max(0.5f, gunPrefab.reloadTime);
                    gm.Dungeon.StartCoroutine(__instance.HostAuraSynergyRoutine(
                        gm.Dungeon, remote, slot, proc, duration));
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostAuraSynergyRoutine(
            Dungeon dungeon, Peer remote, int slot, AuraSynergyProcessor proc, float duration)
        {
            if (dungeon == null || remote == null || proc == null || duration <= 0f) yield break;
            Action<AIActor, float> apply = delegate(AIActor enemy, float dist)
            {
                if (enemy == null) return;
                if (proc.DoPoison && proc.PoisonEffect != null) enemy.ApplyEffect(proc.PoisonEffect);
                if (proc.DoFreeze && proc.FreezeEffect != null) enemy.ApplyEffect(proc.FreezeEffect, BraveTime.DeltaTime);
                if (proc.DoBurn && proc.FireEffect != null) enemy.ApplyEffect(proc.FireEffect);
                if (proc.DoCharm && proc.CharmEffect != null) enemy.ApplyEffect(proc.CharmEffect);
                if (proc.DoSlow && proc.SpeedEffect != null) enemy.ApplyEffect(proc.SpeedEffect);
                if (proc.DoStun && enemy.behaviorSpeculator != null)
                {
                    if (enemy.behaviorSpeculator.IsStunned) enemy.behaviorSpeculator.UpdateStun(proc.StunDuration);
                    else enemy.behaviorSpeculator.Stun(proc.StunDuration);
                }
            };
            float elapsed = 0f;
            while (elapsed < duration && hosting && sessionStarted && !IsClient
                && GameManager.HasInstance && GameManager.Instance.Dungeon == dungeon
                && CoopSlotConnected(slot) && remote.hasPos && remote.floor == hostFloorCounter)
            {
                elapsed += BraveTime.DeltaTime;
                RoomHandler room = RemoteRoomAt(remote, dungeon);
                if (room != null)
                {
                    int prevSlot = applyingEffectAttributionSlot;
                    applyingEffectAttributionSlot = slot;
                    try
                    {
                        room.ApplyActionToNearbyEnemies(remote.netPos, proc.AuraRadius, apply);
                    }
                    finally
                    {
                        applyingEffectAttributionSlot = prevSlot;
                    }
                }
                yield return null;
            }
        }

        private static bool ClientBarrageSynergyPrefix(BarrageSynergyProcessor __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            Gun gun = BarrageSynergyGunField != null ? BarrageSynergyGunField.GetValue(__instance) as Gun : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary && __0.CurrentRoom != null;
            bool hasReplica = isLocal && plugin.HasClientReplicaInRoom(__0.CurrentRoom);
            int gunId = gun != null ? gun.PickupObjectId : 0;
            if (MasteryHiddenFloorRules.ShouldSendClientBarrageSynergyRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, hasReplica, gunId))
            {
                plugin.SendCustomEnvironmentTrapRequest(gunId, __0.CenterPosition, BarrageSynergyTrapAction);
            }
            return false;
        }

        private static bool ApplyBarrageSynergyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBarrageSynergyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BarrageSynergyTrapAction, id))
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
            Gun gunPrefab = __instance.EnvironmentPickupPrefab(id) as Gun;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (gunPrefab != null && room != null && BarrageModuleAcquireTargetsMethod != null)
            {
                BarrageSynergyProcessor proc = gunPrefab.GetComponent<BarrageSynergyProcessor>();
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (proc != null && proc.Barrage != null && enemies != null && enemies.Count > 0)
                {
                    AIActor target = enemies[UnityEngine.Random.Range(0, enemies.Count)];
                    if (target != null)
                    {
                        Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
                        Vector2 startPoint = target.CenterPosition + -dir * (proc.Barrage.BarrageLength / 2f);
                        List<Vector2> targets = BarrageModuleAcquireTargetsMethod.Invoke(
                            proc.Barrage, new object[] { startPoint, dir }) as List<Vector2>;
                        if (targets != null && targets.Count > 0)
                        {
                            gm.Dungeon.StartCoroutine(__instance.HostBarrageSynergyRoutine(
                                gm.Dungeon, targets, proc.Barrage, slot));
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostBarrageSynergyRoutine(
            Dungeon dungeon, List<Vector2> targets, BarrageModule barrage, int slot)
        {
            if (dungeon == null || targets == null || barrage == null || barrage.barrageExplosionData == null) yield break;
            float delay = barrage.delayBetweenStrikes / Mathf.Max(1, barrage.BarrageColumns);
            for (int i = 0; i < targets.Count; i++)
            {
                if (!hosting || !sessionStarted || IsClient
                    || !GameManager.HasInstance || GameManager.Instance.Dungeon != dungeon)
                {
                    yield break;
                }
                int prevSlot = applyingEffectAttributionSlot;
                applyingEffectAttributionSlot = slot;
                try
                {
                    Exploder.Explode(targets[i], barrage.barrageExplosionData, Vector2.zero);
                }
                finally
                {
                    applyingEffectAttributionSlot = prevSlot;
                }
                yield return new WaitForSeconds(delay);
            }
        }

        private static bool ClientBlastBootsRollPrefix(DownwellBootsItem __instance, PlayerController __0, Vector2 __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            bool hasSynergy = isLocal && __0.HasActiveBonusSynergy(CustomSynergyType.BLASTBOOTS);
            bool hasDownerwell = isLocal && __0.HasActiveBonusSynergy(CustomSynergyType.DOWNERWELL);
            float cooldown = DownwellCooldownField != null ? (float)DownwellCooldownField.GetValue(__instance) : 0f;
            if (MasteryHiddenFloorRules.ShouldSendClientBlastBootsRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, hasSynergy, cooldown, hasDownerwell, __instance.PickupObjectId))
            {
                Vector2 blastPos = __0.CenterPosition + -__1.normalized;
                plugin.SendCustomEnvironmentTrapRequest(__instance.PickupObjectId, blastPos, BlastBootsExplosionTrapAction);
            }
            return true;
        }

        private static bool ApplyBlastBootsTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBlastBootsTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BlastBootsExplosionTrapAction))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            DownwellBootsItem prefab = __instance.EnvironmentPickupPrefab(id) as DownwellBootsItem;
            if (prefab != null && prefab.BlastBootsExplosion != null)
            {
                int prevSlot = __instance.applyingEffectAttributionSlot;
                __instance.applyingEffectAttributionSlot = slot;
                try
                {
                    Exploder.Explode(position, prefab.BlastBootsExplosion, Vector2.zero, null, true);
                }
                finally
                {
                    __instance.applyingEffectAttributionSlot = prevSlot;
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientSpikedArmorCollisionPostfix(SpikedArmorItem __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !__instance.HasIgniteSynergy || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.aiActor == null)
            {
                return;
            }
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            bool synergy = isLocal && owner.HasActiveBonusSynergy(__instance.RequiredSynergy);
            AIActor actor = __0.OtherRigidbody.aiActor;
            if (!actor.IsNormalEnemy || actor.IsHarmlessEnemy || actor.healthHaver == null) return;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor) enemyId = 0;
            if (MasteryHiddenFloorRules.ShouldSendClientSingleEnemyStatusRequest(
                plugin.IsClient, plugin.sessionStarted, synergy, isLocal, enemyId))
            {
                int wire = plugin.EnvironmentWirePickupId(__instance.PickupObjectId);
                if (wire >= 0) plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, SpikedArmorIgniteTrapAction, wire);
            }
        }

        private static bool ApplySpikedArmorIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSingleEnemyStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, SpikedArmorIgniteTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState enemy;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out enemy) || enemy == null
                || enemy.actor == null || enemy.floor != __instance.hostFloorCounter
                || enemy.actor.healthHaver == null || enemy.actor.healthHaver.IsDead)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            SpikedArmorItem prefab = __instance.EnvironmentPickupPrefab(BitConverter.ToInt32(packet, 32)) as SpikedArmorItem;
            if (prefab != null && prefab.IgniteEffect != null && enemy.actor.IsNormalEnemy && !enemy.actor.IsHarmlessEnemy)
            {
                int prevSlot = __instance.applyingEffectAttributionSlot;
                __instance.applyingEffectAttributionSlot = slot;
                try
                {
                    enemy.actor.ApplyEffect(prefab.IgniteEffect);
                }
                finally
                {
                    __instance.applyingEffectAttributionSlot = prevSlot;
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientPinkGuonHitPostfix(IounStoneOrbitalItem __instance, Projectile __0, PlayerController __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !__instance.SynergyCharmsEnemiesOnDamage
                || __0 == null || __0.Owner == null)
            {
                return;
            }
            AIActor actor = __0.Owner as AIActor;
            if (actor == null || actor.healthHaver == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && __1 == owner;
            bool synergy = OrbitalSynergyUpgradeActiveField != null
                && (bool)OrbitalSynergyUpgradeActiveField.GetValue(__instance);
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor) enemyId = 0;
            if (MasteryHiddenFloorRules.ShouldSendClientSingleEnemyStatusRequest(
                plugin.IsClient, plugin.sessionStarted, synergy, isLocal, enemyId))
            {
                int wire = plugin.EnvironmentWirePickupId(__instance.PickupObjectId);
                if (wire >= 0) plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, PinkGuonCharmTrapAction, wire);
            }
        }

        private static bool ApplyPinkGuonCharmTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSingleEnemyStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PinkGuonCharmTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState enemy;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out enemy) || enemy == null
                || enemy.actor == null || enemy.floor != __instance.hostFloorCounter
                || enemy.actor.healthHaver == null || enemy.actor.healthHaver.IsDead)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            IounStoneOrbitalItem prefab = __instance.EnvironmentPickupPrefab(BitConverter.ToInt32(packet, 32)) as IounStoneOrbitalItem;
            if (prefab != null && prefab.SynergyCharmsEnemiesOnDamage && prefab.CharmEffect != null)
            {
                enemy.actor.ApplyEffect(prefab.CharmEffect);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientThrownGoopBouncedPrefix(ThrownGoopItem __instance, DebrisObject __0, out bool __state)
        {
            __state = false;
            if (ClientItemAuthorityPrefix()) return true;
            if (__instance == null || !__instance.CreatesProjectiles) return false;
            ClientBeeJar jar = __instance.GetComponent<ClientBeeJar>();
            if (jar == null) return false;

            // OnHitGround can call OnBounced again. Claim both the burst and its goop request once.
            if (jar.Burst) { __state = true; return false; }
            if (__0 == null || __0.sprite == null) return false;
            jar.Burst = true;
            if (__instance.goop == null) return true;

            // Mixed prefab: the host alone paints goop via the postfix. Mirror only the native burst.
            PlayerController owner = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            int count = __instance.NumProjectiles;
            if (owner == null || owner.specRigidbody == null || count <= 0) return false;
            Projectile source = __instance.UsesSynergyOverrideProjectile && owner.HasActiveBonusSynergy(__instance.SynergyToCheck)
                ? __instance.SynergyProjectile : __instance.SourceProjectile;
            if (source == null) return false;
            float step = 360f / count;
            float start = UnityEngine.Random.Range(0f, step);
            Vector2 center = __0.sprite.WorldCenter;
            for (int i = 0; i < count; i++)
            {
                GameObject spawned = SpawnManager.SpawnProjectile(source.gameObject, center,
                    Quaternion.Euler(0f, 0f, start + step * i));
                Projectile bee = spawned != null ? spawned.GetComponent<Projectile>() : null;
                if (bee == null) continue;
                bee.Owner = owner;
                bee.Shooter = owner.specRigidbody;
                bee.collidesWithPlayer = false;
                bee.collidesWithEnemies = true;
            }
            return false;
        }

        private static void ClientThrownGoopBouncedPostfix(ThrownGoopItem __instance, DebrisObject __0, bool __state)
        {
            if (__state) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || __0 == null || __0.sprite == null) return;
            int spawnId = ResolveThrownGoopPickupId(__instance);
            if (MasteryHiddenFloorRules.ShouldSendClientThrownGoopRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.goop != null, spawnId))
            {
                plugin.SendCustomEnvironmentTrapRequest(spawnId, __0.sprite.WorldCenter, ThrownGoopTrapAction);
            }
        }

        private static bool ApplyThrownGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsThrownGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ThrownGoopTrapAction, id))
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
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            ThrownGoopItem goopItem = spawnPrefab != null && spawnPrefab.objectToSpawn != null
                ? spawnPrefab.objectToSpawn.GetComponent<ThrownGoopItem>() : null;
            if (goopItem != null && goopItem.goop != null)
            {
                DeadlyDeadlyGoopManager mgr = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(goopItem.goop);
                if (mgr != null) __instance.RunWithFriendlyGoopAuthor(() => mgr.TimedAddGoopCircle(position, goopItem.goopRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientPassiveGooperDoGoopPrefix(PassiveGooperItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            if (!__instance.IsDegooperator) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__instance.Owner == null || __instance.Owner != primary) return true;
            return Time.unscaledTime - plugin.clientPassiveGooperLastSentAt >= 0.15f;
        }

        private static void ClientPassiveGooperDoGoopPostfix(PassiveGooperItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && owner.specRigidbody != null;
            bool onDamaged = __instance.condition == PassiveGooperItem.Condition.OnDamaged;
            float now = Time.unscaledTime;
            if (!MasteryHiddenFloorRules.ShouldSendClientPassiveGooperRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.PickupObjectId,
                onDamaged, now - plugin.clientPassiveGooperLastSentAt, 0.15f))
            {
                return;
            }
            GoopDefinition cachedBase = PassiveGooperCachedGoopField != null
                ? PassiveGooperCachedGoopField.GetValue(__instance) as GoopDefinition : null;
            bool synergy = cachedBase != null && __instance.goopType != cachedBase;
            plugin.clientPassiveGooperLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(__instance.PickupObjectId, owner.specRigidbody.UnitCenter,
                synergy ? PassiveGooperSynergyTrapAction : PassiveGooperTrapAction);
        }

        private static bool ApplyPassiveGooperTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            bool useSynergyGoop;
            if (__instance == null || !MasteryHiddenFloorRules.IsPassiveGooperTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PassiveGooperTrapAction, PassiveGooperSynergyTrapAction, id, out useSynergyGoop))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PassiveGooperItem prefab = __instance.EnvironmentPickupPrefab(id) as PassiveGooperItem;
            if (prefab != null)
            {
                if (prefab.IsDegooperator)
                {
                    DeadlyDeadlyGoopManager.DelayedClearGoopsInRadius(position, prefab.goopRadius);
                }
                else
                {
                    GoopDefinition goop = prefab.goopType;
                    if (useSynergyGoop && prefab.Synergies != null && prefab.Synergies.Length > 0
                        && prefab.Synergies[0] != null && prefab.Synergies[0].overrideGoopType != null)
                    {
                        goop = prefab.Synergies[0].overrideGoopType;
                    }
                    if (goop != null)
                    {
                        DeadlyDeadlyGoopManager mgr = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(goop);
                        if (mgr != null)
                        {
                            __instance.RunWithFriendlyGoopAuthor(() =>
                            {
                                if (prefab.condition == PassiveGooperItem.Condition.OnDamaged)
                                    mgr.TimedAddGoopCircle(position, prefab.goopRadius);
                                else
                                    mgr.AddGoopCircle(position, prefab.goopRadius);
                            });
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientWingsDoGoopPostfix(WingsItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && owner.specRigidbody != null;
            float now = Time.unscaledTime;
            if (!MasteryHiddenFloorRules.ShouldSendClientWingsRollGoopRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.RollGoop != null,
                __instance.PickupObjectId, now - plugin.clientWingsGoopLastSentAt, 0.12f))
            {
                return;
            }
            plugin.clientWingsGoopLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, owner.specRigidbody.UnitCenter, WingsRollGoopTrapAction);
        }

        private static bool ApplyWingsRollGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsWingsRollGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, WingsRollGoopTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            WingsItem prefab = __instance.EnvironmentPickupPrefab(id) as WingsItem;
            if (prefab != null && prefab.RollGoop != null)
            {
                DeadlyDeadlyGoopManager mgr = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(prefab.RollGoop);
                if (mgr != null) __instance.RunWithFriendlyGoopAuthor(() => mgr.AddGoopCircle(position, prefab.RollGoopRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientCigaretteBouncedPostfix(CigaretteItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            if (MasteryHiddenFloorRules.ShouldSendClientGoopIgniteRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.transform != null, true))
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    100, __instance.transform.position.XY(), IgniteGoopCircleTrapAction);
            }
        }

        private static void ClientJetpackUpdatePostfix(JetpackItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !__instance.IsCurrentlyActive) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__instance.LastOwner == null || __instance.LastOwner != primary) return;
            tk2dSprite sprite = JetpackSpriteField != null
                ? JetpackSpriteField.GetValue(__instance) as tk2dSprite : null;
            if (sprite == null) return;
            float now = Time.unscaledTime;
            bool throttleOk = now - plugin.clientJetpackIgniteLastSentAt >= 0.2f;
            if (!MasteryHiddenFloorRules.ShouldSendClientGoopIgniteRequest(
                plugin.IsClient, plugin.sessionStarted, true, throttleOk))
            {
                return;
            }
            Vector2 center = sprite.WorldBottomCenter;
            if (DeadlyDeadlyGoopManager.allGoopPositionMap == null
                || DeadlyDeadlyGoopManager.allGoopPositionMap.Count == 0)
            {
                return;
            }
            IntVector2 baseCell = (center / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
            bool hasIgnitableGoop = false;
            for (int dx = -2; dx <= 2 && !hasIgnitableGoop; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    DeadlyDeadlyGoopManager mgr;
                    if (DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(
                        new IntVector2(baseCell.x + dx, baseCell.y + dy), out mgr)
                        && mgr != null && mgr.goopDefinition != null && mgr.goopDefinition.CanBeIgnited)
                    {
                        hasIgnitableGoop = true;
                        break;
                    }
                }
            }
            if (!hasIgnitableGoop) return;
            plugin.clientJetpackIgniteLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(50, center, IgniteGoopCircleTrapAction);
        }

        private static bool ApplyIgniteGoopCircleTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsGoopIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, IgniteGoopCircleTrapAction, id))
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
            DeadlyDeadlyGoopManager.IgniteGoopsCircle(
                position, MasteryHiddenFloorRules.DecodeClampedGoopIgniteRadius(id));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientMineOrDecoyAuthorityPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted;
        }

        private static bool ClientMineOrDecoyStartPrefix(ref System.Collections.IEnumerator __result)
        {
            if (ClientMineOrDecoyAuthorityPrefix()) return true;
            __result = EmptyItemRoutine();
            return false;
        }

        private System.Collections.IEnumerator SendClientMineWhenLandedRoutine(GameObject spawned, int pickupId)
        {
            yield return new WaitForSeconds(0.25f);
            if (spawned == null) yield break;
            if (IsClient && sessionStarted)
                SendCustomEnvironmentTrapRequest(pickupId, spawned.transform.position.XY(), ProximityMineSpawnTrapAction);
            UnityEngine.Object.Destroy(spawned);
        }

        private static void ClientSpawnObjectMineOrDecoyPostfix(SpawnObjectPlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            GameObject spawned = __instance.spawnedPlayerObject;
            if (spawned == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!isLocal) return;
            if (__instance.PickupObjectId == 432 && spawned.GetComponent<ThrownGoopItem>() != null
                && spawned.GetComponent<ClientBeeJar>() == null)
                spawned.AddComponent<ClientBeeJar>();
            if (spawned.GetComponent<ProximityMine>() != null)
            {
                if (MasteryHiddenFloorRules.ShouldSendClientProximityMineSpawnRequest(
                    plugin.IsClient, plugin.sessionStarted, true, true, __instance.PickupObjectId))
                {
                    if (__instance.tossForce > 0f)
                        plugin.StartCoroutine(plugin.SendClientMineWhenLandedRoutine(spawned, __instance.PickupObjectId));
                    else
                    {
                        plugin.SendCustomEnvironmentTrapRequest(
                            __instance.PickupObjectId, spawned.transform.position.XY(), ProximityMineSpawnTrapAction);
                        UnityEngine.Object.Destroy(spawned);
                    }
                }
            }
            else if (spawned.GetComponent<Decoy>() != null)
            {
                if (MasteryHiddenFloorRules.ShouldSendClientDecoySpawnRequest(
                    plugin.IsClient, plugin.sessionStarted, true, true, __instance.PickupObjectId))
                {
                    plugin.SendCustomEnvironmentTrapRequest(
                        __instance.PickupObjectId, spawned.transform.position.XY(), DecoySpawnTrapAction);
                    UnityEngine.Object.Destroy(spawned);
                }
            }
        }

        private static bool ApplyProximityMineSpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsProximityMineSpawnTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ProximityMineSpawnTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            GameObject objPrefab = null;
            if (spawnPrefab != null)
            {
                if (spawnPrefab.objectToSpawn != null && spawnPrefab.objectToSpawn.GetComponent<ProximityMine>() != null)
                    objPrefab = spawnPrefab.objectToSpawn;
                else if (spawnPrefab.SynergyObjectToSpawn != null
                    && spawnPrefab.SynergyObjectToSpawn.GetComponent<ProximityMine>() != null)
                    objPrefab = spawnPrefab.SynergyObjectToSpawn;
            }
            if (objPrefab != null)
            {
                GameObject obj = UnityEngine.Object.Instantiate(objPrefab, position.ToVector3ZUp(), Quaternion.identity);
                tk2dBaseSprite sprite = obj != null ? obj.GetComponent<tk2dBaseSprite>() : null;
                if (sprite != null) sprite.PlaceAtPositionByAnchor(position.ToVector3ZUp(sprite.transform.position.z),
                    tk2dBaseSprite.Anchor.MiddleCenter);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyDecoySpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsDecoySpawnTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DecoySpawnTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            GameObject decoyPrefab = null;
            if (spawnPrefab != null)
            {
                if (spawnPrefab.objectToSpawn != null && spawnPrefab.objectToSpawn.GetComponent<Decoy>() != null)
                    decoyPrefab = spawnPrefab.objectToSpawn;
                else if (spawnPrefab.SynergyObjectToSpawn != null
                    && spawnPrefab.SynergyObjectToSpawn.GetComponent<Decoy>() != null)
                    decoyPrefab = spawnPrefab.SynergyObjectToSpawn;
            }
            if (decoyPrefab != null)
            {
                GameObject obj = UnityEngine.Object.Instantiate(decoyPrefab, position.ToVector3ZUp(), Quaternion.identity);
                tk2dBaseSprite sprite = obj != null ? obj.GetComponent<tk2dBaseSprite>() : null;
                if (sprite != null) sprite.PlaceAtPositionByAnchor(position.ToVector3ZUp(sprite.transform.position.z),
                    tk2dBaseSprite.Anchor.MiddleCenter);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientRemoteMineDetonatePrefix(RemoteMineItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            RemoteMineController mine = RemoteMineExtantEffectField != null
                ? RemoteMineExtantEffectField.GetValue(__instance) as RemoteMineController : null;
            if (isLocal && mine != null && __instance.PickupObjectId <= 0) return false;
            if (MasteryHiddenFloorRules.ShouldSendClientRemoteMineDetonateRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, mine != null, __instance.PickupObjectId))
            {
                Vector2 pos = mine.sprite != null ? mine.sprite.WorldCenter : mine.transform.position.XY();
                // Do not fall through to the native detonation on refusal: leave the mine armed for retry.
                if (!plugin.SendCustomEnvironmentTrapRequest(__instance.PickupObjectId, pos, RemoteMineDetonateTrapAction))
                    return false;
                UnityEngine.Object.Destroy(mine.gameObject);
                RemoteMineExtantEffectField.SetValue(__instance, null);
            }
            return true;
        }

        private static bool ApplyRemoteMineDetonateTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRemoteMineDetonateTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RemoteMineDetonateTrapAction, id))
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
            RemoteMineItem prefab = __instance.EnvironmentPickupPrefab(id) as RemoteMineItem;
            RemoteMineController ctrl = prefab != null && prefab.objectToSpawn != null
                ? prefab.objectToSpawn.GetComponent<RemoteMineController>() : null;
            if (ctrl != null && ctrl.explosionData != null)
            {
                ExplosionData data = new ExplosionData();
                data.CopyFrom(ctrl.explosionData);
                if (data.damageToPlayer > 0f) data.damageToPlayer = 0f;
                int prevSlot = __instance.applyingEffectAttributionSlot;
                __instance.applyingEffectAttributionSlot = slot;
                try
                {
                    Exploder.Explode(position.ToVector3ZUp(), data, Vector2.zero);
                }
                finally
                {
                    __instance.applyingEffectAttributionSlot = prevSlot;
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientGrappleImpactedRigidbodyPostfix(GrappleModule __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __0 == null || __0.OtherRigidbody == null || __0.OtherRigidbody.aiActor == null)
            {
                return;
            }
            PlayerController lastUser = GrappleModuleLastUserField != null
                ? GrappleModuleLastUserField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = lastUser != null && lastUser == primary;
            AIActor actor = __0.OtherRigidbody.aiActor;
            if (actor.healthHaver == null) return;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor) enemyId = 0;
            if (MasteryHiddenFloorRules.ShouldSendClientGrappleHitEnemyRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, enemyId))
            {
                // Both GrapplingHookItem.InitializeModule and TrackInputDirectionalPad.Awake
                // bind the module to the actual pickup's gameObject.
                int wire = -1;
                if (__instance.sourceGameObject != null)
                {
                    PickupObject item = __instance.sourceGameObject.GetComponent<PickupObject>();
                    wire = item != null ? plugin.EnvironmentWirePickupId(item.PickupObjectId) : -1;
                    if (wire < 0) return;
                }
                plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, GrappleHitEnemyTrapAction, wire);
            }
        }

        private static bool ApplyGrappleHitEnemyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsGrappleHitEnemyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, GrappleHitEnemyTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState enemy;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out enemy) || enemy == null
                || enemy.actor == null || enemy.floor != __instance.hostFloorCounter
                || enemy.actor.healthHaver == null || enemy.actor.healthHaver.IsDead)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            int wire = BitConverter.ToInt32(packet, 32);
            float damage = 10f, kbForce = 10f; // Legacy module with no pickup source.
            if (wire != -1)
            {
                PickupObject item = __instance.EnvironmentPickupPrefab(wire);
                GrapplingHookItem hook = item as GrapplingHookItem;
                if (hook != null)
                {
                    damage = hook.DamageToEnemies;
                    kbForce = hook.EnemyKnockbackForce;
                }
                else
                {
                    TrackInputDirectionalPad pad = item is Gun ? item.GetComponent<TrackInputDirectionalPad>() : null;
                    if (pad == null || pad.grappleModule == null)
                    {
                        __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                        return false;
                    }
                    damage = pad.grappleModule.DamageToEnemies;
                    kbForce = pad.grappleModule.EnemyKnockbackForce;
                }
            }
            Vector2 dir = (enemy.actor.CenterPosition - (Vector2)remote.netPos).normalized;
            int prevSlot = __instance.applyingEffectAttributionSlot;
            __instance.applyingEffectAttributionSlot = slot;
            try
            {
                enemy.actor.healthHaver.ApplyDamage(damage, dir, "Grapple");
                if (enemy.actor.knockbackDoer != null) enemy.actor.knockbackDoer.ApplyKnockback(dir, kbForce);
                if (enemy.actor.behaviorSpeculator != null) enemy.actor.behaviorSpeculator.Stun(3f);
            }
            finally
            {
                __instance.applyingEffectAttributionSlot = prevSlot;
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientTargetedTransmogrifyPrefix(TargetedAttackPlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            tk2dBaseSprite reticle = TargetedAttackReticleField != null
                ? TargetedAttackReticleField.GetValue(__instance) as tk2dBaseSprite : null;
            if (isLocal) ActiveAimReticlePostfix(__instance, __0, reticle);
            if (MasteryHiddenFloorRules.ShouldSendClientTargetedTransmogrifyRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.TransmogrifySurvivors,
                !string.IsNullOrEmpty(__instance.TransmogrifyTargetGuid), reticle != null, __instance.PickupObjectId))
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    __instance.PickupObjectId, reticle.WorldCenter, TargetedTransmogrifyTrapAction);
            }
            return true;
        }

        private static bool ApplyTargetedTransmogrifyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsTargetedTransmogrifyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, TargetedTransmogrifyTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            TargetedAttackPlayerItem prefab = __instance.EnvironmentPickupPrefab(id) as TargetedAttackPlayerItem;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && prefab.TransmogrifySurvivors && !string.IsNullOrEmpty(prefab.TransmogrifyTargetGuid) && room != null)
            {
                AIActor transmogPrefab = EnemyDatabase.GetOrLoadByGuid(prefab.TransmogrifyTargetGuid);
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (transmogPrefab != null && enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor != null && actor.HasBeenEngaged && actor.healthHaver != null && actor.IsNormalEnemy
                            && !actor.healthHaver.IsDead && !actor.healthHaver.IsBoss && !actor.IsTransmogrified
                            && UnityEngine.Random.value < prefab.TransmogrifyChance
                            && Vector2.Distance(actor.CenterPosition, position) < prefab.TransmogrifyRadius)
                        {
                            actor.Transmogrify(transmogPrefab, null);
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostPuzzleBoxTimedKillRoutine(AIActor targetActor)
        {
            yield return new WaitForSeconds(60f);
            if (targetActor != null && targetActor.healthHaver != null && targetActor.healthHaver.IsAlive)
            {
                targetActor.EraseFromExistence();
            }
        }

        private static bool ClientPuzzleBoxCheckRitualPrefix(PuzzleBoxItem __instance, PlayerController __0, bool __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            bool hasRoom = isLocal && __0.CurrentRoom != null;
            float roll = UnityEngine.Random.value;
            if (MasteryHiddenFloorRules.ShouldSendClientPuzzleBoxRitualRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, hasRoom, __1,
                __instance.ShouldUseRitualEveryUse, roll, __instance.DemonicRitualChance, __instance.PickupObjectId))
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    __instance.PickupObjectId, __0.CenterPosition, PuzzleBoxRitualTrapAction);
            }
            return false;
        }

        private static bool ApplyPuzzleBoxRitualTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsPuzzleBoxRitualTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PuzzleBoxRitualTrapAction, id))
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
            PuzzleBoxItem prefab = __instance.EnvironmentPickupPrefab(id) as PuzzleBoxItem;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && room != null)
            {
                bool wasUnsealed = !room.IsSealed;
                IntVector2 targetCenter = ((Vector2)remote.netPos).ToIntVector2(VectorConversions.Floor);
                FloodFillUtility.PreprocessContiguousCells(room, targetCenter);
                int spawnedCount = 0;
                float draw = UnityEngine.Random.Range(2f, prefab.MaxEnemiesToSpawn);
                for (int i = 0; i < draw; i++)
                {
                    string guid = prefab.DevilEnemyGuid;
                    if (prefab.AdditionalEnemyGuids != null && prefab.AdditionalEnemyGuids.Length > 0)
                    {
                        int pick = UnityEngine.Random.Range(-1, prefab.AdditionalEnemyGuids.Length);
                        if (pick >= 0) guid = prefab.AdditionalEnemyGuids[pick];
                    }
                    AIActor enemyPrefab = EnemyDatabase.GetOrLoadByGuid(guid);
                    if (enemyPrefab == null) continue;
                    bool checkContiguous = true;
                    Pathfinding.CellValidator cellValidator = delegate(IntVector2 c)
                    {
                        if (checkContiguous && !FloodFillUtility.WasFilled(c)) return false;
                        for (int k = 0; k < enemyPrefab.Clearance.x; k++)
                        {
                            for (int l = 0; l < enemyPrefab.Clearance.y; l++)
                            {
                                if (gm.Dungeon.data.isTopWall(c.x + k, c.y + l)) return false;
                                float dist = IntVector2.Distance(targetCenter, c.x + k, c.y + l);
                                if (dist < 4f || dist > 20f) return false;
                            }
                        }
                        return true;
                    };
                    IntVector2? cell = room.GetRandomAvailableCell(
                        enemyPrefab.Clearance, enemyPrefab.PathableTiles, false, cellValidator);
                    if (!cell.HasValue)
                    {
                        checkContiguous = false;
                        cell = room.GetRandomAvailableCell(
                            enemyPrefab.Clearance, enemyPrefab.PathableTiles, false, cellValidator);
                    }
                    if (cell.HasValue)
                    {
                        AIActor spawned = AIActor.Spawn(enemyPrefab, cell.Value, room, true);
                        if (spawned != null)
                        {
                            spawned.StartCoroutine(__instance.HostPuzzleBoxTimedKillRoutine(spawned));
                            spawnedCount++;
                            spawned.HandleReinforcementFallIntoRoom();
                        }
                    }
                }
                if (spawnedCount > 0)
                {
                    if (room.area != null && room.area.runtimePrototypeData != null && room.area.runtimePrototypeData.roomEvents != null)
                    {
                        bool hasUnseal = false;
                        for (int j = 0; j < room.area.runtimePrototypeData.roomEvents.Count; j++)
                        {
                            RoomEventDefinition ev = room.area.runtimePrototypeData.roomEvents[j];
                            if (ev.condition == RoomEventTriggerCondition.ON_ENEMIES_CLEARED
                                && ev.action == RoomEventTriggerAction.UNSEAL_ROOM)
                            {
                                hasUnseal = true;
                                break;
                            }
                        }
                        if (!hasUnseal)
                        {
                            room.area.runtimePrototypeData.roomEvents.Add(new RoomEventDefinition(
                                RoomEventTriggerCondition.ON_ENEMIES_CLEARED, RoomEventTriggerAction.UNSEAL_ROOM));
                        }
                    }
                    if (wasUnsealed) room.PreventStandardRoomReward = true;
                    room.SealRoom();
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientRadialSlowInterfacePostfix(RadialSlowInterface __instance, Vector2 __0, RoomHandler __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !IsFinite(__0.x) || !IsFinite(__0.y)) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool withinRange = primary != null
                && (primary.CurrentRoom == __1
                    || ((Vector2)primary.CenterPosition - __0).sqrMagnitude <= 4096f);
            if (!MasteryHiddenFloorRules.ShouldSendClientRadialSlowRequest(
                plugin.IsClient, plugin.sessionStarted, plugin.replayingTrap, __1 != null, withinRange))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackRadialSlowParams(
                __instance.RadialSlowInTime,
                __instance.RadialSlowHoldTime,
                __instance.RadialSlowOutTime,
                __instance.RadialSlowTimeModifier,
                __instance.EffectRadius,
                __instance.UpdatesForNewEnemies);
            plugin.SendCustomEnvironmentTrapRequest(packed, __0, RadialSlowInterfaceTrapAction);
        }

        private System.Collections.IEnumerator RadialSlowZoneProgram(AIActor actor, Vector2 center,
            float radius, float inTime, float holdTime, float outTime, float modifier, float elapsed)
        {
            float total = inTime + holdTime + outTime;
            float sqrRadius = radius * radius;
            while (elapsed < total && hosting && !IsClient && sessionStarted && SlowTargetAlive(actor) && !actor.IsGone)
            {
                elapsed += BraveTime.DeltaTime;
                float scale = modifier;
                if ((actor.CenterPosition - center).sqrMagnitude > sqrRadius) scale = 1f;
                else if (elapsed < inTime) scale = Mathf.Lerp(1f, modifier, elapsed / inTime);
                else if (outTime > 0f && elapsed > inTime + holdTime)
                    scale = Mathf.Lerp(modifier, 1f, (elapsed - inTime - holdTime) / outTime);
                actor.LocalTimeScale = scale;
                yield return null;
            }
            // ComposeRadialSlow removes just this contribution on exit.
        }

        private System.Collections.IEnumerator HostRadialSlowNewEnemiesRoutine(
            RoomHandler targetRoom,
            Vector2 center,
            float radius,
            float inTime,
            float holdTime,
            float outTime,
            float timeModifier)
        {
            float totalDuration = inTime + holdTime + outTime;
            if (targetRoom == null || totalDuration <= 0f) yield break;
            float elapsed = 0f;
            Action<AIActor> enemyAdded = delegate(AIActor actor)
            {
                if (!hosting || IsClient || !sessionStarted || actor == null || !actor.IsNormalEnemy
                    || actor.healthHaver == null || actor.healthHaver.IsDead || actor.IsGone)
                {
                    return;
                }
                StartCoroutine(ComposeRadialSlow(actor, RadialSlowZoneProgram(actor, center, radius,
                    inTime, holdTime, outTime, timeModifier, elapsed)));
            };
            targetRoom.OnEnemyRegistered = (Action<AIActor>)Delegate.Combine(targetRoom.OnEnemyRegistered, enemyAdded);
            try
            {
                while (elapsed < totalDuration && hosting && !IsClient && sessionStarted
                    && GameManager.HasInstance && GameManager.Instance.Dungeon != null)
                {
                    elapsed += BraveTime.DeltaTime;
                    yield return null;
                }
            }
            finally
            {
                targetRoom.OnEnemyRegistered = (Action<AIActor>)Delegate.Remove(targetRoom.OnEnemyRegistered, enemyAdded);
            }
        }

        private static bool ApplyRadialSlowInterfaceTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRadialSlowInterfaceTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RadialSlowInterfaceTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float inTime;
            float holdTime;
            float outTime;
            float timeModifier;
            float radius;
            bool updatesForNewEnemies;
            if (!MasteryHiddenFloorRules.TryUnpackRadialSlowParams(
                id, out inTime, out holdTime, out outTime, out timeModifier, out radius, out updatesForNewEnemies))
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                position.ToIntVector2(VectorConversions.Floor)) ?? RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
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
                        __instance.StartCoroutine(__instance.ComposeRadialSlow(actor,
                            __instance.RadialSlowZoneProgram(actor, position, radius,
                                inTime, holdTime, outTime, timeModifier, 0f)));
                    }
                }
                if (updatesForNewEnemies && inTime + holdTime + outTime > 0f)
                {
                    __instance.StartCoroutine(__instance.HostRadialSlowNewEnemiesRoutine(
                        room, position, radius, inTime, holdTime, outTime, timeModifier));
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientRelodestoneDoEffectPostfix(RelodestoneItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !GameManager.HasInstance) return;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            bool isLocal = __0 != null && __0 == primary;
            bool isEndTimes = GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES;
            if (!MasteryHiddenFloorRules.ShouldSendClientRelodestoneStartRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, isEndTimes, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, __0.CenterPosition, RelodestoneStartTrapAction);
        }

        private static void ClientRelodestoneStopPrefix(RelodestoneItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!MasteryHiddenFloorRules.ShouldSendClientRelodestoneStopRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.IsCurrentlyActive, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                1, __0.CenterPosition, RelodestoneStopTrapAction); // Stops the reporting slot's token; no prefab.
        }

        private System.Collections.IEnumerator HostRelodestonePullRoutine(
            int slot,
            int token,
            float duration,
            float effectRadius,
            float gravitationalForce)
        {
            float elapsed = 0f;
            while (elapsed < duration && hosting && !IsClient && sessionStarted && !IsCoopDown(slot))
            {
                int curToken;
                Peer remote;
                if (!hostRelodestoneTokens.TryGetValue(slot, out curToken) || curToken != token
                    || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                    || !remote.hasPos || remote.floor != hostFloorCounter)
                {
                    yield break;
                }
                Vector2 center = remote.netPos;
                System.Collections.ObjectModel.ReadOnlyCollection<Projectile> allProjectiles = StaticReferenceManager.AllProjectiles;
                if (allProjectiles != null)
                {
                    for (int i = allProjectiles.Count - 1; i >= 0; i--)
                    {
                        Projectile projectile = allProjectiles[i];
                        if (projectile == null || projectile.specRigidbody == null) continue;
                        if (projectile.Owner is PlayerController) continue;
                        SpeculativeRigidbody other = projectile.specRigidbody;
                        Vector2 offset = other.UnitCenter - center;
                        float sqrDist = Vector2.SqrMagnitude(offset);
                        if (sqrDist >= effectRadius) continue;
                        if (other.GetComponent<BlackHoleDoer>() != null) continue;
                        ChainLightningModifier chain = projectile.GetComponent<ChainLightningModifier>();
                        if (chain != null) UnityEngine.Object.Destroy(chain);
                        projectile.collidesWithPlayer = false;
                        Vector2 vel = other.Velocity;
                        if (vel == Vector2.zero)
                        {
                            if (!projectile.IsBulletScript) continue;
                            Vector2 toCenter = center - other.UnitCenter;
                            if (toCenter == Vector2.zero)
                                toCenter = new Vector2(UnityEngine.Random.value - 0.5f, UnityEngine.Random.value - 0.5f);
                            vel = toCenter.normalized * 3f;
                        }
                        if (sqrDist < 2f)
                        {
                            projectile.DieInAir();
                            continue;
                        }
                        float dist = Mathf.Sqrt(sqrDist);
                        float falloff = Mathf.Clamp01(1f - dist / effectRadius);
                        float g = gravitationalForce * falloff * falloff;
                        Vector2 accel = (center - other.UnitCenter).normalized * g;
                        float dt = Mathf.Clamp(BraveTime.DeltaTime, 0f, 0.02f);
                        Vector2 nextVel = vel + accel * dt;
                        if (BraveTime.DeltaTime > 0.02f && BraveTime.DeltaTime > 0f)
                        {
                            nextVel *= 0.02f / BraveTime.DeltaTime;
                        }
                        other.Velocity = nextVel;
                        if (projectile.IsBulletScript) projectile.RemoveBulletScriptControl();
                        if (nextVel != Vector2.zero)
                        {
                            projectile.Direction = nextVel.normalized;
                            projectile.Speed = Mathf.Max(3f, nextVel.magnitude);
                            other.Velocity = projectile.Direction * projectile.Speed;
                            if (projectile.shouldRotate && (nextVel.x != 0f || nextVel.y != 0f))
                            {
                                float deg = BraveMathCollege.Atan2Degrees(projectile.Direction);
                                if (!float.IsNaN(deg) && !float.IsInfinity(deg))
                                {
                                    Quaternion rot = Quaternion.Euler(0f, 0f, deg);
                                    if (!float.IsNaN(rot.x) && !float.IsNaN(rot.y))
                                    {
                                        projectile.transform.rotation = rot;
                                    }
                                }
                            }
                        }
                    }
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
        }

        private static bool ApplyRelodestoneStartTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRelodestoneStartTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RelodestoneStartTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RelodestoneItem prefab = __instance.EnvironmentPickupPrefab(id) as RelodestoneItem;
            if (prefab == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float duration = prefab.duration > 0f ? prefab.duration : 3f;
            float effectRadius = prefab.EffectRadius > 0f ? prefab.EffectRadius : 10f;
            float force = prefab.GravitationalForce > 0f ? prefab.GravitationalForce : 500f;
            int prevToken = 0;
            __instance.hostRelodestoneTokens.TryGetValue(slot, out prevToken);
            int nextToken = prevToken + 1;
            __instance.hostRelodestoneTokens[slot] = nextToken;
            __instance.StartCoroutine(__instance.HostRelodestonePullRoutine(
                slot, nextToken, duration, effectRadius, force));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyRelodestoneStopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRelodestoneStopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RelodestoneStopTrapAction, id))
            {
                return true;
            }
            int prevToken = 0;
            __instance.hostRelodestoneTokens.TryGetValue(slot, out prevToken);
            __instance.hostRelodestoneTokens[slot] = prevToken + 1;
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientFortuneFavorDoEffectPostfix(FortuneFavorItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!MasteryHiddenFloorRules.ShouldSendClientFortuneFavorRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, __0.CenterPosition, FortuneFavorTrapAction);
        }

        private static Vector2 FortuneProjectileWorldCenter(Projectile p)
        {
            if (p.sprite != null) return p.sprite.WorldCenter;
            if (p.specRigidbody != null) return p.specRigidbody.UnitCenter;
            return p.transform.position.XY();
        }

        private System.Collections.IEnumerator HostFortuneFavorRoutine(
            int slot,
            int token,
            float duration,
            float pushRadius,
            float secondRadius,
            float finalRadius,
            float pushStrength)
        {
            float elapsed = 0f;
            float innerSqr = pushRadius * pushRadius;
            float outerSqr = secondRadius * secondRadius;
            float finalSqr = finalRadius * finalRadius;
            float pushRadians = pushStrength * ((float)Math.PI / 180f);
            List<Projectile> ensnared = new List<Projectile>();
            List<Vector2> initialDirs = new List<Vector2>();
            while (elapsed < duration && hosting && !IsClient && sessionStarted && !IsCoopDown(slot))
            {
                int curToken;
                Peer remote;
                if (!hostFortuneFavorTokens.TryGetValue(slot, out curToken) || curToken != token
                    || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                    || !remote.hasPos || remote.floor != hostFloorCounter)
                {
                    yield break;
                }
                Vector2 playerCenter = remote.netPos;
                System.Collections.ObjectModel.ReadOnlyCollection<Projectile> allProjectiles = StaticReferenceManager.AllProjectiles;
                if (allProjectiles != null)
                {
                    for (int i = 0; i < allProjectiles.Count; i++)
                    {
                        Projectile projectile = allProjectiles[i];
                        if (projectile == null || projectile.Owner is PlayerController) continue;
                        Vector2 pCenter = FortuneProjectileWorldCenter(projectile);
                        float sqr = Vector2.SqrMagnitude(pCenter - playerCenter);
                        if (sqr < innerSqr && !ensnared.Contains(projectile))
                        {
                            projectile.RemoveBulletScriptControl();
                            ensnared.Add(projectile);
                            initialDirs.Add(projectile.Direction);
                        }
                    }
                }
                for (int j = 0; j < ensnared.Count; j++)
                {
                    Projectile p2 = ensnared[j];
                    if (p2 == null || !p2.gameObject.activeInHierarchy)
                    {
                        ensnared.RemoveAt(j);
                        initialDirs.RemoveAt(j);
                        j--;
                        continue;
                    }
                    Vector2 p2Center = FortuneProjectileWorldCenter(p2);
                    Vector2 toPlayer = playerCenter - p2Center;
                    float sqrDist = Vector2.SqrMagnitude(toPlayer);
                    if (sqrDist > finalSqr)
                    {
                        ensnared.RemoveAt(j);
                        initialDirs.RemoveAt(j);
                        j--;
                        continue;
                    }
                    if (sqrDist > outerSqr)
                    {
                        Vector3 rotOut = Vector3.RotateTowards(
                            new Vector3(p2.Direction.x, p2.Direction.y, 0f),
                            new Vector3(initialDirs[j].x, initialDirs[j].y, 0f),
                            pushRadians * BraveTime.DeltaTime * 0.5f,
                            0f);
                        p2.Direction = new Vector2(rotOut.x, rotOut.y).normalized;
                        continue;
                    }
                    Vector2 away = toPlayer * -1f;
                    float mult = (innerSqr > 0f && sqrDist / innerSqr < 0.75f) ? 3f : 1f;
                    Vector2 targetDir = ((away.normalized + initialDirs[j].normalized) * 0.5f).normalized;
                    Vector3 rot = Vector3.RotateTowards(
                        new Vector3(p2.Direction.x, p2.Direction.y, 0f),
                        new Vector3(targetDir.x, targetDir.y, 0f),
                        pushRadians * BraveTime.DeltaTime * mult,
                        0f);
                    p2.Direction = new Vector2(rot.x, rot.y).normalized;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
        }

        private static bool ApplyFortuneFavorTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsFortuneFavorTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, FortuneFavorTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            FortuneFavorItem prefab = __instance.EnvironmentPickupPrefab(id) as FortuneFavorItem;
            if (prefab == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float duration = prefab.duration > 0f ? prefab.duration : 5f;
            float pushRadius = prefab.pushRadius > 0f ? prefab.pushRadius : 4f;
            float secondRadius = prefab.secondRadius > 0f ? prefab.secondRadius : 6f;
            float finalRadius = prefab.finalRadius > 0f ? prefab.finalRadius : 8f;
            float pushStrength = prefab.pushStrength > 0f ? prefab.pushStrength : 10f;
            int prevToken = 0;
            __instance.hostFortuneFavorTokens.TryGetValue(slot, out prevToken);
            int nextToken = prevToken + 1;
            __instance.hostFortuneFavorTokens[slot] = nextToken;
            __instance.StartCoroutine(__instance.HostFortuneFavorRoutine(
                slot, nextToken, duration, pushRadius, secondRadius, finalRadius, pushStrength));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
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

        private static bool ClientGunDepletionChestPrefix(SpawnItemOnGunDepletion __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.enabled || __instance.UsesSpecificItem)
            {
                return true;
            }
            Gun gun = GunDepletionGunField != null ? GunDepletionGunField.GetValue(__instance) as Gun : null;
            if (gun == null) return true;
            PlayerController owner = gun.CurrentOwner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            bool synergyOk = !__instance.IsSynergyContingent
                || (owner != null && owner.HasActiveBonusSynergy(__instance.SynergyToCheck));
            RoomHandler room = owner != null ? owner.CurrentRoom : null;
            if (!MasteryHiddenFloorRules.ShouldHandleClientGunDepletionChest(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance.enabled,
                __instance.UsesSpecificItem,
                gun.ammo <= 0,
                isLocal,
                synergyOk,
                room != null))
            {
                return true;
            }
            if (!GameManager.HasInstance || GameManager.Instance.RewardManager == null) return true;
            if (plugin.clientLocalGunDepletionChestFloor != plugin.myFloor)
            {
                plugin.clientLocalGunDepletionChestFloor = plugin.myFloor;
                plugin.clientLocalGunDepletionChestIds.Clear();
            }
            IntVector2 cell = room.GetBestRewardLocation(IntVector2.One * 3, RoomHandler.RewardLocationStyle.PlayerCenter);
            Chest chest = GameManager.Instance.RewardManager.SpawnTotallyRandomChest(cell);
            if (chest != null)
            {
                chest.IsLocked = false;
                if (ChestIsMimicField != null) ChestIsMimicField.SetValue(chest, false);
                if (ChestIsGlitchChestField != null) ChestIsGlitchChestField.SetValue(chest, false);
                NpcPersonalRewardSource personal = chest.GetComponent<NpcPersonalRewardSource>();
                if (personal == null) personal = chest.gameObject.AddComponent<NpcPersonalRewardSource>();
                personal.player = owner;
                personal.owner = Guid.Empty;
                plugin.clientLocalGunDepletionChestIds.Add(chest.GetInstanceID());
            }
            if (owner.inventory != null) owner.inventory.RemoveGunFromInventory(gun);
            UnityEngine.Object.Destroy(gun.gameObject);
            return false;
        }

        private static void ClientLocalGunDepletionChestOpenPrefix(Chest __instance, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (plugin.clientLocalGunDepletionChestFloor != plugin.myFloor)
            {
                plugin.clientLocalGunDepletionChestFloor = plugin.myFloor;
                plugin.clientLocalGunDepletionChestIds.Clear();
            }
            int chestInstanceId = __instance.GetInstanceID();
            if (!MasteryHiddenFloorRules.ShouldBypassHostChestOpenForClientLocalChest(
                plugin.IsClient,
                plugin.sessionStarted,
                plugin.replayingEnvironment,
                plugin.clientLocalGunDepletionChestIds.Contains(chestInstanceId)))
            {
                return;
            }
            plugin.replayingEnvironment = true;
            __state = true;
        }

        private static void ClientLocalGunDepletionChestOpenFinalizer(Chest __instance, bool __state)
        {
            if (!__state) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.replayingEnvironment = false;
            if (__instance != null)
            {
                plugin.clientLocalGunDepletionChestIds.Remove(__instance.GetInstanceID());
            }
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

        private static void ClientDirectionalBarragePrefix(DirectionalAttackActiveItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 == primary;
            bool doing = DirectionalIsDoingBarrageField != null && (bool)DirectionalIsDoingBarrageField.GetValue(__instance);
            if (!MasteryHiddenFloorRules.ShouldSendClientDirectionalBarrageRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.doesBarrage,
                doing,
                __instance.PickupObjectId))
            {
                return;
            }
            Vector2 center = __0.CenterPosition;
            Vector2 rawDir = __0.unadjustedAimPoint.XY() - center;
            Vector2 dir = rawDir.sqrMagnitude > 0.0001f ? rawDir.normalized : Vector2.right;
            Vector2 startPoint = center + dir * __instance.startDistance;
            float angleDeg = BraveMathCollege.Atan2Degrees(dir);
            int packed = MasteryHiddenFloorRules.PackDirectionalBarrageParams(
                plugin.EnvironmentWirePickupId(__instance.PickupObjectId), angleDeg, __instance.BarrageColumns);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(packed, startPoint, DirectionalBarrageStrikeTrapAction);
            }
        }

        private System.Collections.IEnumerator HostDirectionalBarrageRoutine(
            List<Vector2> targets,
            ExplosionData explosionData,
            float interval)
        {
            if (targets == null || explosionData == null) yield break;
            float step = interval > 0.01f ? interval : 0.01f;
            for (int i = 0; i < targets.Count; i++)
            {
                if (!hosting || IsClient || !sessionStarted) yield break;
                Exploder.Explode(targets[i], explosionData, Vector2.zero);
                yield return new WaitForSeconds(step);
            }
        }

        private static bool ApplyDirectionalBarrageTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsDirectionalBarrageTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DirectionalBarrageStrikeTrapAction, id))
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
            int pickupId;
            float angleDegrees;
            int cols;
            if (!MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams(id, out pickupId, out angleDegrees, out cols))
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            DirectionalAttackActiveItem prefab = __instance.EnvironmentPickupPrefab(pickupId) as DirectionalAttackActiveItem;
            if (prefab != null && prefab.doesBarrage && prefab.barrageExplosionData != null)
            {
                int baseCols = prefab.BarrageColumns > 0 ? prefab.BarrageColumns : 1;
                float widthScale = cols > baseCols ? (float)cols / (float)baseCols : 1f;
                float initW = prefab.initialWidth * widthScale;
                float finalW = prefab.finalWidth * widthScale;
                float radius = prefab.barrageRadius > 0f ? prefab.barrageRadius : 1.5f;
                float length = prefab.attackLength > 0f ? prefab.attackLength : 10f;
                List<Vector2> targets = new List<Vector2>();
                Quaternion rot = Quaternion.Euler(0f, 0f, angleDegrees);
                for (float d = -radius * 0.5f; d < length; d += radius)
                {
                    float t = Mathf.Clamp01(d / length);
                    float w = Mathf.Lerp(initW, finalW, t);
                    float x = Mathf.Clamp(d, 0f, length);
                    for (int c = 0; c < cols; c++)
                    {
                        float baseY = Mathf.Lerp(-w, w, ((float)c + 1f) / ((float)cols + 1f));
                        float jitterY = UnityEngine.Random.Range(-w / (4f * (float)cols), w / (4f * (float)cols));
                        Vector2 local = new Vector2(x, baseY + jitterY);
                        Vector2 offset = (rot * local).XY();
                        targets.Add(position + offset);
                    }
                }
                ExplosionData data = new ExplosionData();
                data.CopyFrom(prefab.barrageExplosionData);
                data.damageToPlayer = 0f;
                __instance.StartCoroutine(__instance.HostDirectionalBarrageRoutine(
                    targets, data, prefab.delayBetweenStrikes / (float)cols));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientDodgeRollSynergyGoopPostfix(DodgeRollSynergyProcessor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.LeavesGoopTrail) return;
            PlayerController owner = DodgeRollSynergyPlayerField != null
                ? DodgeRollSynergyPlayerField.GetValue(__instance) as PlayerController : null;
            PassiveItem item = DodgeRollSynergyItemField != null
                ? DodgeRollSynergyItemField.GetValue(__instance) as PassiveItem : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null
                && owner == primary
                && owner.HasActiveBonusSynergy(__instance.GoopTrailRequiredSynergy)
                && item != null
                && item.Owner == owner
                && owner.specRigidbody != null;
            float now = Time.unscaledTime;
            float elapsed = now - plugin.clientDodgeRollSynergyGoopLastSentAt;
            if (!MasteryHiddenFloorRules.ShouldSendClientSynergyRollGoopRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.GoopTrailGoop != null,
                item != null ? item.PickupObjectId : 0,
                elapsed,
                0.12f))
            {
                return;
            }
            plugin.clientDodgeRollSynergyGoopLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(
                item.PickupObjectId, owner.specRigidbody.UnitCenter, DodgeRollSynergyGoopTrapAction);
        }

        private static bool ApplyDodgeRollSynergyGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSynergyRollGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DodgeRollSynergyGoopTrapAction, id))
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
            PickupObject itemPrefab = __instance.EnvironmentPickupPrefab(id);
            DodgeRollSynergyProcessor proc = itemPrefab != null
                ? itemPrefab.GetComponent<DodgeRollSynergyProcessor>() : null;
            if (proc != null && proc.GoopTrailGoop != null && proc.GoopTrailRadius > 0f)
            {
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(proc.GoopTrailGoop)
                        .AddGoopCircle(position, proc.GoopTrailRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientGooperSynergyGoopPostfix(GooperSynergyProcessor __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !GameManager.HasInstance || GameManager.Instance.Dungeon == null) return;
            if (GameManager.Instance.IsFoyer || GameManager.Instance.Dungeon.IsEndTimes) return;
            PassiveItem item = GooperSynergyItemField != null
                ? GooperSynergyItemField.GetValue(__instance) as PassiveItem : null;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            bool isLocal = __0 != null
                && __0 == primary
                && item != null
                && __0.specRigidbody != null;
            float now = Time.unscaledTime;
            float elapsed = now - plugin.clientGooperSynergyGoopLastSentAt;
            if (!MasteryHiddenFloorRules.ShouldSendClientSynergyRollGoopRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.goopDefinition != null && __instance.goopRadius > 0f,
                item != null ? item.PickupObjectId : 0,
                elapsed,
                0.12f))
            {
                return;
            }
            plugin.clientGooperSynergyGoopLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(
                item.PickupObjectId, __0.specRigidbody.UnitCenter, GooperSynergyGoopTrapAction);
        }

        private static bool ApplyGooperSynergyGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSynergyRollGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, GooperSynergyGoopTrapAction, id))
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
            PickupObject itemPrefab = __instance.EnvironmentPickupPrefab(id);
            GooperSynergyProcessor proc = itemPrefab != null
                ? itemPrefab.GetComponent<GooperSynergyProcessor>() : null;
            if (proc != null && proc.goopDefinition != null && proc.goopRadius > 0f)
            {
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(proc.goopDefinition)
                        .AddGoopCircle(position, proc.goopRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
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

        private static bool IsValidClientBleedAmount(float amount)
        {
            return amount == -1f || (amount > 0f && amount <= ClientBleedMaxAmount);
        }

        private void ObserveClientBleed(int enemyId, ushort wireGun, float amount, float now)
        {
            if (!IsValidClientBleedAmount(amount)) return;
            long key = ((long)enemyId << 32) | wireGun;
            if (amount == -1f)
            {
                if (!SendCustomEnvironmentTrapRequest(enemyId, new Vector2(amount, wireGun), ClientBleedStatusTrapAction))
                    clientBleedSentinels.Enqueue(key);
                return;
            }
            ClientBleedBatch batch;
            if (!clientBleedBatches.TryGetValue(key, out batch)) batch.due = now + ClientBleedBatchSeconds;
            batch.amount += amount;
            clientBleedBatches[key] = batch;
        }

        private void ClearClientBleed()
        {
            clientBleedBatches.Clear();
            clientBleedDue.Clear();
            clientBleedSentinels.Clear();
        }

        private void TickClientBleed(float now)
        {
            if (clientBleedBatches.Count == 0 && clientBleedSentinels.Count == 0) return;
            if (!IsClient || !sessionStarted || clientStatusEffectFloor != myFloor) ClearClientBleed();
            else FlushClientBleed(now);
        }

        private void FlushClientBleed(float now)
        {
            while (clientBleedSentinels.Count > 0)
            {
                long key = clientBleedSentinels.Peek();
                if (!SendCustomEnvironmentTrapRequest((int)(key >> 32), new Vector2(-1f, (ushort)key),
                    ClientBleedStatusTrapAction)) break;
                clientBleedSentinels.Dequeue();
            }
            clientBleedDue.Clear();
            foreach (KeyValuePair<long, ClientBleedBatch> pair in clientBleedBatches)
                if (now >= pair.Value.due) clientBleedDue.Add(pair.Key);
            for (int i = 0; i < clientBleedDue.Count; i++)
            {
                long key = clientBleedDue[i];
                ClientBleedBatch batch;
                if (!clientBleedBatches.TryGetValue(key, out batch)) continue;
                bool fragment = batch.amount > ClientBleedMaxAmount;
                float amount = fragment ? ClientBleedMaxAmount : (float)batch.amount;
                if (!SendCustomEnvironmentTrapRequest((int)(key >> 32), new Vector2(amount, (ushort)key),
                    ClientBleedStatusTrapAction)) continue;
                if (!fragment) clientBleedBatches.Remove(key);
                else
                {
                    batch.amount -= ClientBleedMaxAmount;
                    clientBleedBatches[key] = batch;
                }
            }
            clientBleedDue.Clear();
        }

        private static bool TryReadClientBleed(Vector2 position, out float amount)
        {
            amount = 0f;
            if (!IsValidClientBleedAmount(position.x) || !IsFinite(position.y)
                || position.y < 0f || position.y > NoRemoteGun || position.y != (ushort)position.y) return false;
            // Preserve the existing full charge for the native projectile sentinel.
            amount = position.x == -1f ? 1f : position.x;
            return true;
        }

        private const string ClientBleedRuntimeIdentifier = "etgmp_client_bleed";
        private static GameActorBleedEffect cachedStandardBleedTemplate;
        private static GameActorCheeseEffect cachedStandardCheeseEffect;

        private static bool IsValidStandardBleedTemplate(GameActorBleedEffect template)
        {
            return template != null && template.vfxChargingReticle != null && template.vfxExplosion != null
                && template.vfxExplosion.GetComponent<HammerOfDawnController>() == null;
        }

        private static GameActorBleedEffect GetClientBleedRuntimeEffect(GameActor actor, GameActorBleedEffect template)
        {
            if (template == null || template.vfxChargingReticle == null || template.vfxExplosion == null) return null;
            // Native accumulation calls the incoming effect, while ticks/removal use the stored effect.
            // Keep both on this actor's instance, separate from any native host-local bleed effect.
            GameActorBleedEffect active = actor.GetEffect(ClientBleedRuntimeIdentifier) as GameActorBleedEffect;
            if (active != null)
                return active.vfxChargingReticle != null && active.vfxExplosion != null ? active : null;
            return new GameActorBleedEffect
            {
                effectIdentifier = ClientBleedRuntimeIdentifier,
                AffectsPlayers = template.AffectsPlayers,
                AffectsEnemies = template.AffectsEnemies,
                resistanceType = template.resistanceType,
                stackMode = template.stackMode,
                duration = template.duration,
                maxStackedDuration = template.maxStackedDuration,
                AppliesTint = template.AppliesTint,
                TintColor = template.TintColor,
                AppliesDeathTint = template.AppliesDeathTint,
                DeathTintColor = template.DeathTintColor,
                AppliesOutlineTint = template.AppliesOutlineTint,
                OutlineTintColor = template.OutlineTintColor,
                OverheadVFX = template.OverheadVFX,
                PlaysVFXOnActor = template.PlaysVFXOnActor,
                ChargeAmount = template.ChargeAmount,
                ChargeDispelFactor = template.ChargeDispelFactor,
                vfxChargingReticle = template.vfxChargingReticle,
                vfxExplosion = template.vfxExplosion
            };
        }

        private static GameActorBleedEffect ResolveStandardBleedTemplate()
        {
            if (cachedStandardBleedTemplate != null && cachedStandardBleedTemplate.vfxChargingReticle != null
                && cachedStandardBleedTemplate.vfxExplosion != null) return cachedStandardBleedTemplate;
            cachedStandardBleedTemplate = null;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            var objects = db == null ? null : db.Objects;
            if (objects == null) return null;
            for (int i = 0; i < objects.Count; i++)
            {
                Gun gun = objects[i] as Gun;
                if (gun == null) continue;
                // Volley already prefers the modified volley over RawSourceVolley.
                // Match DefaultModule's tier and single-module rules without indexing an empty list.
                ProjectileVolleyData volley = gun.Volley;
                ProjectileModule module = gun.singleModule;
                if (volley != null)
                {
                    var modules = volley.projectiles;
                    if (modules == null || modules.Count == 0) continue;
                    module = modules[0];
                    if (volley.ModulesAreTiers)
                    {
                        int tier = gun.CurrentStrengthTier;
                        for (int m = 0; m < modules.Count; m++)
                        {
                            ProjectileModule candidate = modules[m];
                            if (candidate != null && (candidate.CloneSourceIndex < 0 ? m : candidate.CloneSourceIndex) == tier)
                            {
                                module = candidate;
                                break;
                            }
                        }
                    }
                }
                var projectiles = module == null ? null : module.projectiles;
                if (projectiles == null) continue;
                for (int p = 0; p < projectiles.Count; p++)
                {
                    Projectile proj = projectiles[p];
                    GameActorBleedEffect bleed = proj != null && proj.AppliesBleed ? proj.bleedEffect : null;
                    // The unverified source may not start a gun-specific native controller.
                    if (IsValidStandardBleedTemplate(bleed))
                        return cachedStandardBleedTemplate = bleed;
                }
            }
            return null;
        }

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

        public static bool TableRocketPrefix(TableFlipItem __instance, FlippableCover table)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (__instance == null || !__instance.TableBecomesProjectile || table == null) return false;
            int tableId = TableId(table);
            if (tableId > 0)
            {
                Vector2 pos = table.transform != null ? (Vector2)table.transform.position : Vector2.zero;
                plugin.SendCustomEnvironmentTrapRequest(tableId, pos, ClientTableRocketTrapAction);
            }
            return false;
        }

        private static TableFlipItem ResolveTableRocketItem()
        {
            if (cachedTableRocketItem != null) return cachedTableRocketItem;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    TableFlipItem item = db.Objects[i] as TableFlipItem;
                    if (item != null && item.TableBecomesProjectile)
                    {
                        cachedTableRocketItem = item;
                        return cachedTableRocketItem;
                    }
                }
            }
            return null;
        }

        private static bool ApplyClientTableTechTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || (direction != ClientTableFlockingTrapAction && direction != ClientTableRocketTrapAction)
                || id <= 0)
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            FlippableCover cover = __instance.FindEnvironmentObject(id, EnvironmentTableSpawn, position, EnvironmentSourceHostRequest) as FlippableCover;
            TableFlipOrigin origin;
            if (cover == null || !__instance.tableFlipOrigins.TryGetValue(id, out origin) || origin.slot != slot)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (direction == ClientTableFlockingTrapAction)
            {
                RoomHandler room = cover.transform.position.GetAbsoluteRoom();
                if (room != null)
                {
                    TableFlipOrigin? prevChain = __instance.tableChainOrigin;
                    __instance.tableChainOrigin = origin;
                    try
                    {
                        System.Collections.ObjectModel.ReadOnlyCollection<IPlayerInteractable> interactables = room.GetRoomInteractables();
                        if (interactables != null)
                        {
                            for (int i = 0; i < interactables.Count; i++)
                            {
                                if (!room.IsRegistered(interactables[i])) continue;
                                FlippableCover other = interactables[i] as FlippableCover;
                                if (other == null || other == cover || other.IsFlipped || other.IsBroken
                                    || other.IsGilded || other.flipStyle == FlippableCover.FlipStyle.NO_FLIPS)
                                    continue;
                                DungeonData.Direction flipDir = cover.DirectionFlipped;
                                if (other.flipStyle == FlippableCover.FlipStyle.ONLY_FLIPS_LEFT_RIGHT)
                                {
                                    if (flipDir == DungeonData.Direction.NORTH || flipDir == DungeonData.Direction.SOUTH)
                                        flipDir = UnityEngine.Random.value > 0.5f ? DungeonData.Direction.EAST : DungeonData.Direction.WEST;
                                }
                                else if (other.flipStyle == FlippableCover.FlipStyle.ONLY_FLIPS_UP_DOWN)
                                {
                                    if (flipDir == DungeonData.Direction.EAST || flipDir == DungeonData.Direction.WEST)
                                        flipDir = UnityEngine.Random.value > 0.5f ? DungeonData.Direction.NORTH : DungeonData.Direction.SOUTH;
                                }
                                other.Flip(flipDir);
                            }
                        }
                    }
                    finally { __instance.tableChainOrigin = prevChain; }
                }
                __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return false;
            }
            TableFlipItem rocket = ResolveTableRocketItem();
            PlayerController hostPlayer = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (rocket != null && hostPlayer != null && cover.specRigidbody != null
                && cover.specRigidbody.GetComponent<Projectile>() == null)
            {
                PlayerController prevOwner = rocket.m_owner;
                rocket.m_owner = hostPlayer;
                try { rocket.HandleProjectileEffect(cover); }
                finally { rocket.m_owner = prevOwner; }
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
