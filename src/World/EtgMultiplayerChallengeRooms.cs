using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public ChallengeManager Manager;
            public uint Generation;
            public PlayerController[] Subscribers = EmptyRoomSubscribers;
            public PlayerController[] LastSubscribers = EmptyRoomSubscribers;
            public List<PlayerController> SubscriberScratch;
            public bool LocalActive;
            public float StartedAt;
            public readonly List<ChallengeParticipant> Participants = new List<ChallengeParticipant>();
            public readonly List<ChallengeBinding> Bindings = new List<ChallengeBinding>();
            public readonly Dictionary<int, uint> OwnerEvents = new Dictionary<int, uint>();
            public bool ForceStopped;
            public Coroutine Announcement;
        }

        private sealed class ChallengeParticipant
        {
            public int Slot;
            public PlayerController Player;
            public Peer Peer;
            public SpeculativeRigidbody Body;
            public float ReportedEntryAge;
            public float ReportedAt;
            public int ReportedGunCount;
            public Vector2 Position { get { return Player != null ? Player.CenterPosition : Body.UnitCenter; } }
            public float Aim
            {
                get
                {
                    return Player != null ? (Player.CurrentGun != null ? Player.CurrentGun.CurrentAngle
                        : BraveMathCollege.Atan2Degrees(Player.unadjustedAimPoint.XY()))
                        : Peer.remoteGunAngle * (360f / ushort.MaxValue);
                }
            }
            public float EntryAge
            {
                get { return Player != null ? Time.realtimeSinceStartup - Player.RealtimeEnteredCurrentRoom
                    : ReportedEntryAge + Time.realtimeSinceStartup - ReportedAt; }
            }
            public int GunCount { get { return Player != null ? Player.inventory.AllGuns.Count : ReportedGunCount; } }
        }

        private sealed class ChallengeRoomCacheState
        {
            public readonly Dictionary<RoomHandler, List<ChallengeParticipant>> challengeOccupied =
                new Dictionary<RoomHandler, List<ChallengeParticipant>>();
            public readonly Stack<List<ChallengeParticipant>> challengeOccupantLists = new Stack<List<ChallengeParticipant>>();
            public readonly List<ChallengeRoomGroup> challengeGroupTick = new List<ChallengeRoomGroup>();
            public uint challengeGeneration;
            public float challengeProfileTimer;
            public Dungeon challengeSnapshotDungeon;
            public bool challengeSnapshotWasActive;
        }

        private readonly ChallengeRoomCacheState challengeRoomCache = new ChallengeRoomCacheState();

        private void AddChallengeOccupant(RoomHandler room, ChallengeParticipant occupant)
        {
            List<ChallengeParticipant> members;
            if (!challengeRoomCache.challengeOccupied.TryGetValue(room, out members))
            {
                members = challengeRoomCache.challengeOccupantLists.Count == 0 ? new List<ChallengeParticipant>() : challengeRoomCache.challengeOccupantLists.Pop();
                challengeRoomCache.challengeOccupied.Add(room, members);
            }
            members.Add(occupant);
        }

        private sealed class ChallengeBinding
        {
            public ChallengeRoomGroup Group;
            public ChallengeModifier Modifier;
            public ChallengeModifier Prefab;
            public ushort CatalogId;
            public bool Started;
            public bool InvokingLifecycle;
            public PlayerController[] Subscribers;
            public float BlobCooldown;
            public AIBulletBank Bank;
            public Action<Projectile> BankObserver;
            public GameObject KingCrown;
            public AIActor Boss;
            public float BossTimeScale;
            public readonly Dictionary<HealthHaver, bool> DamageOverrides = new Dictionary<HealthHaver, bool>();
            public readonly Dictionary<AttackBehaviorGroup.AttackGroupItem, float> AttackWeights =
                new Dictionary<AttackBehaviorGroup.AttackGroupItem, float>();
            public readonly Dictionary<HighPriestMergoBehavior, float> AttackCooldowns =
                new Dictionary<HighPriestMergoBehavior, float>();
        }

        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<ChallengeModifier, ChallengeBinding> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeBinding>();
        private readonly Dictionary<ChallengeManager, ChallengeRoomGroup> challengeManagerBindings =
            new Dictionary<ChallengeManager, ChallengeRoomGroup>();
        private readonly Dictionary<int, ChallengeParticipant> challengeOwnerProfiles = new Dictionary<int, ChallengeParticipant>();
        private readonly Dictionary<object, RoomHandler> challengeBossRooms = new Dictionary<object, RoomHandler>();
        private uint challengeSnapshotSequence;
        private uint receivedChallengeSnapshot;
        private uint challengeOwnerSequence;
        private float challengeSnapshotTimer;

        private static readonly Type[] RoomChallengeTypes =
        {
            typeof(BestForLastChallengeModifier), typeof(BlobulinAmmoChallengeModifier), typeof(BooRoomChallengeModifier),
            typeof(BossStatuesChallengeModifier), typeof(BreakableProjectileChallengeModifier), typeof(CircleBurstChallengeModifier),
            typeof(CursePotChallengeModifier), typeof(DarknessChallengeModifier), typeof(DemonWallChallengeModifier),
            typeof(DodgeRollGameSpeedChallengeModifier), typeof(DragunRageChallengeModifier), typeof(EnemyDeathBurstChallengeModifier),
            typeof(ExplodingEnemiesChallengeModifier), typeof(FlameTrapChallengeModifier), typeof(FloorShockwaveChallengeModifier),
            typeof(FriendlyFireChallengeModifier), typeof(GunOverheatChallengeModifier), typeof(GunQueueChallengeModifier),
            typeof(HammerTimeChallengeModifier), typeof(HauntedChallengeModifier), typeof(HighPriestChallengeModifier),
            typeof(HighStressChallengeModifier), typeof(KingEnemyChallengeModifier), typeof(PoisonTrailChallengeModifier),
            typeof(SkyRocketChallengeModifier), typeof(ZoneControlChallengeModifier)
        };

        private void InstallNetworkChallengeRoomHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "Start"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeManagerStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "Update"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeManagerUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "EnteredCombat"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeEnteredCombatPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "CleanupChallenges"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeCleanupPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeManagerDestroyPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "ForceStop"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeForceStopPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "TriggerNewChallenges"),
                transpiler: new HarmonyMethod(hooks, "RoomChallengeBindingsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "HandleNewChallengeAnnouncements"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeAnnouncementPrefix"));
            foreach (Type type in RoomChallengeTypes)
            {
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public
                    | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    harmony.Patch(method, prefix: new HarmonyMethod(hooks, "RoomChallengeModifierCallPrefix"),
                        transpiler: new HarmonyMethod(hooks, "RoomChallengeBindingsTranspiler"));
                    if (typeof(IEnumerator).IsAssignableFrom(method.ReturnType))
                        harmony.Patch(AccessTools.EnumeratorMoveNext(method),
                            transpiler: new HarmonyMethod(hooks, "RoomChallengeBindingsTranspiler"));
                }
            }
            foreach (Type controller in new Type[] { typeof(LichDeathController), typeof(MegalichDeathController),
                typeof(InfinilichDeathController) })
            {
                foreach (MethodInfo method in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public
                    | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    harmony.Patch(method, prefix: new HarmonyMethod(hooks, "RoomChallengeBossScopePrefix"),
                        transpiler: new HarmonyMethod(hooks, "RoomChallengeBindingsTranspiler"));
                    if (typeof(IEnumerator).IsAssignableFrom(method.ReturnType))
                        harmony.Patch(AccessTools.EnumeratorMoveNext(method),
                            transpiler: new HarmonyMethod(hooks, "RoomChallengeBindingsTranspiler"));
                }
            }
            harmony.Patch(AccessTools.Method(typeof(GunQueueChallengeModifier), "IsValid"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeGunQueueValidityPrefix"));
            harmony.Patch(AccessTools.Method(typeof(FloorShockwaveChallengeModifier), "LaunchWave"),
                postfix: new HarmonyMethod(hooks, "RoomChallengeStoneWavePostfix"));
            harmony.Patch(AccessTools.Method(typeof(CircleBurstChallengeModifier), "GetAppropriateSpawnPointForChallengeBurst"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeBurstPointPrefix"));
            foreach (Type type in new Type[] { typeof(HauntedChallengeModifier), typeof(ExplodingEnemiesChallengeModifier),
                typeof(EnemyDeathBurstChallengeModifier) })
                harmony.Patch(AccessTools.Method(type, "OnEnemyDamaged"),
                    prefix: new HarmonyMethod(hooks, "RoomChallengeEnemyDamagePrefix"));
            harmony.Patch(AccessTools.Method(typeof(GunOverheatChallengeModifier), "HandleGunReloaded"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeOverheatReloadPrefix"));
            harmony.Patch(AccessTools.Method(typeof(GunOverheatChallengeModifier), "ForceGoop"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeForceGoopPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BlobulinAmmoChallengeModifier), "HandleProjectileDeath"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeBlobImpactPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BlobulinAmmoChallengeModifier), "Update"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeBlobUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(HighPriestChallengeModifier), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeHighPriestDestroyPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(ChallengeManager), "set_SuppressChallengeStart"),
                postfix: new HarmonyMethod(hooks, "RoomChallengeSuppressionPostfix"));
            InstallRoomChallengeConsumerHooks(harmony);
            InstallRoomChallengePlaceableHooks(harmony);
            InstallCircleBurstChallengeHooks(harmony);
            InstallRoomChallengeFriendlyFireHooks(harmony);
        }

        private static ChallengeRoomGroup ChallengeGroupFor(ChallengeModifier modifier)
        {
            ChallengeBinding binding;
            return Instance != null && Instance.challengeModifierBindings.TryGetValue(modifier, out binding)
                ? binding.Group : null;
        }

        private static object ChallengeMethodOwner(object owner)
        {
            if (owner is MonoBehaviour) return owner;
            foreach (FieldInfo field in owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (field.FieldType == owner.GetType().DeclaringType) return field.GetValue(owner);
            return owner;
        }

        private static ChallengeRoomGroup ChallengeOwnerGroup(object owner)
        {
            owner = ChallengeMethodOwner(owner);
            ChallengeModifier modifier = owner as ChallengeModifier;
            if (modifier != null) return ChallengeGroupFor(modifier);
            ChallengeRoomGroup group;
            ChallengeManager manager = owner as ChallengeManager;
            return Instance != null && manager != null && Instance.challengeManagerBindings.TryGetValue(manager, out group)
                ? group : null;
        }

        private static RoomHandler RoomForChallengePlayer(PlayerController player, object owner)
        {
            ChallengeRoomGroup group = ChallengeOwnerGroup(owner);
            return group != null ? group.Room : player.CurrentRoom;
        }

        private static ChallengeManager ManagerForRoomChallenge(object owner)
        {
            ChallengeRoomGroup group = ChallengeOwnerGroup(owner);
            if (group != null) return group.Manager;
            RoomHandler room;
            owner = ChallengeMethodOwner(owner);
            if (Instance != null && Instance.challengeBossRooms.TryGetValue(owner, out room)
                && Instance.challengeRoomGroups.TryGetValue(NetworkRoomKey(room.area.basePosition), out group))
                return group.Manager;
            return ChallengeManager.Instance;
        }

        private static PlayerController[] PlayersForRoomChallenge(GameManager manager, object owner)
        {
            ChallengeModifier modifier = ChallengeMethodOwner(owner) as ChallengeModifier;
            ChallengeBinding binding;
            if (modifier == null || Instance == null || !Instance.challengeModifierBindings.TryGetValue(modifier, out binding))
                return manager.AllPlayers;
            if (modifier is FloorShockwaveChallengeModifier) return binding.Group.Subscribers;
            return binding.Subscribers;
        }

        public static IEnumerable<CodeInstruction> RoomChallengeBindingsTranspiler(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            MethodInfo room = AccessTools.PropertyGetter(typeof(PlayerController), "CurrentRoom");
            MethodInfo players = AccessTools.PropertyGetter(typeof(GameManager), "AllPlayers");
            MethodInfo manager = AccessTools.PropertyGetter(typeof(ChallengeManager), "Instance");
            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo called = instruction.operand as MethodInfo;
                string replacement = instruction.Calls(room) ? "RoomForChallengePlayer"
                    : instruction.Calls(players) ? "PlayersForRoomChallenge"
                    : instruction.Calls(manager) ? "ManagerForRoomChallenge" : null;
                bool instantiate = __originalMethod.Name == "TriggerNewChallenges" && called != null
                    && called.DeclaringType == typeof(UnityEngine.Object) && called.Name == "Instantiate"
                    && called.GetParameters().Length == 1 && called.ReturnType == typeof(GameObject);
                if (instantiate) replacement = "InstantiateRoomChallenge";
                if (replacement != null)
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels);
                    load.blocks.AddRange(instruction.blocks);
                    instruction.labels.Clear();
                    instruction.blocks.Clear();
                    yield return load;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
                if (__originalMethod.DeclaringType == typeof(KingEnemyChallengeModifier)
                    && __originalMethod.Name == "Start" && called != null && called.Name == "PlayEffectOnActor")
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "CaptureRoomChallengeKingCrown"));
                }
            }
        }

        private static GameObject InstantiateRoomChallenge(GameObject prefab, ChallengeManager manager)
        {
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            ChallengeRoomGroup group;
            if (Instance != null && Instance.challengeManagerBindings.TryGetValue(manager, out group))
                Instance.BindRoomChallenge(group, instance.GetComponent<ChallengeModifier>(), prefab.GetComponent<ChallengeModifier>());
            return instance;
        }

        private List<ChallengeModifier> RoomChallengeCatalog(ChallengeManager manager)
        {
            List<ChallengeModifier> catalog = new List<ChallengeModifier>();
            foreach (ChallengeDataEntry entry in manager.PossibleChallenges)
                if (entry.challenge != null && !catalog.Contains(entry.challenge)) catalog.Add(entry.challenge);
            foreach (BossChallengeData boss in manager.BossChallenges)
                foreach (ChallengeModifier modifier in boss.Modifiers)
                    if (modifier != null && !catalog.Contains(modifier)) catalog.Add(modifier);
            return catalog;
        }

        private void BindRoomChallenge(ChallengeRoomGroup group, ChallengeModifier modifier, ChallengeModifier prefab)
        {
            ChallengeBinding binding = new ChallengeBinding
            {
                Group = group, Modifier = modifier, Prefab = prefab,
                CatalogId = (ushort)RoomChallengeCatalog(group.Manager).IndexOf(prefab),
                Subscribers = new PlayerController[0]
            };
            group.Bindings.Add(binding);
            challengeModifierBindings.Add(modifier, binding);
            modifier.enabled = false;
        }

        private static bool OwnerRoomChallenge(ChallengeModifier modifier)
        {
            return modifier is GunQueueChallengeModifier || modifier is HighStressChallengeModifier
                || modifier is FriendlyFireChallengeModifier || modifier is DodgeRollGameSpeedChallengeModifier
                || modifier is DarknessChallengeModifier || modifier is GunOverheatChallengeModifier
                || modifier is BlobulinAmmoChallengeModifier || modifier is BooRoomChallengeModifier;
        }

        private void StartBoundRoomChallenge(ChallengeBinding binding)
        {
            binding.Subscribers = OwnerRoomChallenge(binding.Modifier) ? binding.Group.Subscribers : GameManager.Instance.AllPlayers;
            if (binding.Modifier is KingEnemyChallengeModifier || binding.Modifier is BestForLastChallengeModifier)
                foreach (AIActor actor in binding.Group.Room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All))
                    if (actor != null && actor.healthHaver != null)
                        binding.DamageOverrides[actor.healthHaver] = actor.healthHaver.PreventAllDamage;
            if (binding.Modifier is HighPriestChallengeModifier || binding.Modifier is DragunRageChallengeModifier)
            {
                foreach (AIActor actor in binding.Group.Room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All))
                    if (actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss) binding.Boss = actor;
                if (binding.Boss != null)
                {
                    binding.BossTimeScale = binding.Boss.LocalTimeScale;
                    if (binding.Modifier is HighPriestChallengeModifier && binding.Boss.behaviorSpeculator != null)
                        foreach (AttackBehaviorBase attack in binding.Boss.behaviorSpeculator.AttackBehaviors)
                        {
                            AttackBehaviorGroup attacks = attack as AttackBehaviorGroup;
                            if (attacks == null) continue;
                            foreach (AttackBehaviorGroup.AttackGroupItem entry in attacks.AttackBehaviors)
                            {
                                HighPriestMergoBehavior mergo = entry.Behavior as HighPriestMergoBehavior;
                                if (mergo == null) continue;
                                binding.AttackWeights[entry] = entry.Probability;
                                binding.AttackCooldowns[mergo] = mergo.Cooldown;
                            }
                        }
                }
            }
            binding.Started = true;
            binding.InvokingLifecycle = true;
            try
            {
                MethodInfo start = AccessTools.Method(binding.Modifier.GetType(), "Start");
                if (start != null)
                {
                    IEnumerator routine = start.Invoke(binding.Modifier, null) as IEnumerator;
                    if (routine != null) binding.Modifier.StartCoroutine(routine);
                }
            }
            finally
            {
                binding.InvokingLifecycle = false;
            }
            binding.Modifier.enabled = true;
            ObserveRoomChallengeBank(binding);
        }

        private void StopBoundRoomChallenge(ChallengeBinding binding)
        {
            binding.Modifier.enabled = false;
            binding.Modifier.StopAllCoroutines();
            if (!binding.Started) return;
            binding.InvokingLifecycle = true;
            try
            {
                MethodInfo destroy = AccessTools.Method(binding.Modifier.GetType(), "OnDestroy");
                if (destroy != null) destroy.Invoke(binding.Modifier, null);
            }
            finally
            {
                binding.InvokingLifecycle = false;
                binding.Started = false;
                foreach (KeyValuePair<HealthHaver, bool> original in binding.DamageOverrides)
                    if (original.Key != null) original.Key.PreventAllDamage = original.Value;
                binding.DamageOverrides.Clear();
                if (binding.Bank != null && binding.BankObserver != null)
                    binding.Bank.OnProjectileCreated -= binding.BankObserver;
                binding.BankObserver = null;
                StopRoomChallengeBossEffects(binding);
            }
        }

        private ChallengeRoomGroup CreateRoomChallengeGroup(RoomHandler room, ChallengeManager template, uint generation)
        {
            GameObject source = new GameObject("EtgmChallengeRoom_" + NetworkRoomKey(room.area.basePosition));
            ChallengeManager manager = source.AddComponent<ChallengeManager>();
            manager.ChallengeMode = template.ChallengeMode;
            manager.GunslingTargetRoom = template.GunslingTargetRoom;
            manager.FloorData = template.FloorData;
            manager.PossibleChallenges = template.PossibleChallenges;
            manager.BossChallenges = template.BossChallenges;
            manager.ChallengeBurstClip = template.ChallengeBurstClip;
            manager.ChallengeInSFX = template.ChallengeInSFX;
            ChallengeRoomGroup group = new ChallengeRoomGroup
            {
                Room = room, Manager = manager, Generation = generation, StartedAt = Time.realtimeSinceStartup
            };
            challengeRoomGroups.Add(NetworkRoomKey(room.area.basePosition), group);
            challengeManagerBindings.Add(manager, group);
            return group;
        }

        private void StopRoomChallengeGroup(ChallengeRoomGroup group, bool keepManager)
        {
            SetLocalRoomChallenge(group, false);
            group.Manager.StopAllCoroutines();
            foreach (ChallengeBinding binding in group.Bindings)
            {
                StopBoundRoomChallenge(binding);
                if (AccessTools.Method(binding.Modifier.GetType(), "OnDestroy") == null)
                    challengeModifierBindings.Remove(binding.Modifier);
                UnityEngine.Object.Destroy(binding.Modifier.gameObject);
            }
            group.Bindings.Clear();
            StopRoomChallengePlaceables(group);
            ClearCircleBurstChallenge(group);
            group.Manager.ActiveChallenges.Clear();
            group.OwnerEvents.Clear();
            group.ForceStopped = keepManager;
            if (!keepManager)
            {
                challengeRoomGroups.Remove(NetworkRoomKey(group.Room.area.basePosition));
                UnityEngine.Object.Destroy(group.Manager.gameObject);
            }
            challengeSnapshotTimer = 0f;
        }

        private static readonly PlayerController[] EmptyRoomSubscribers = new PlayerController[0];

        // Bindings can retain a published snapshot across a nested room transition.
        private static PlayerController[] RoomSubscriberSnapshot(ChallengeRoomGroup group, List<PlayerController> local)
        {
            if (local.Count == 0) return EmptyRoomSubscribers;
            PlayerController[] previous = group.LastSubscribers;
            if (previous.Length == local.Count)
            {
                int i = 0;
                while (i < local.Count && ReferenceEquals(previous[i], local[i])) i++;
                if (i == local.Count) return previous;
            }
            group.LastSubscribers = local.ToArray();
            return group.LastSubscribers;
        }

        private void SetLocalRoomChallenge(ChallengeRoomGroup group, bool active)
        {
            if (group.LocalActive == active) return;
            if (!active)
            {
                ReleaseRoomChallengeConsumerLocalState(group);
                if (group.Announcement != null) group.Manager.StopCoroutine(group.Announcement);
                group.Announcement = null;
                foreach (ChallengeBinding binding in group.Bindings)
                {
                    if (OwnerRoomChallenge(binding.Modifier)) StopBoundRoomChallenge(binding);
                    if (!IsClient && binding.Modifier is BooRoomChallengeModifier) binding.Modifier.enabled = true;
                    binding.Modifier.ShatterIcon(group.Manager.ChallengeBurstClip);
                    binding.Modifier.IconLabel = null;
                    binding.Modifier.IconSprite = null;
                    binding.Modifier.IconShattered = false;
                }
                group.LocalActive = false;
                group.Subscribers = EmptyRoomSubscribers;
                return;
            }
            List<PlayerController> local = group.SubscriberScratch ?? new List<PlayerController>();
            group.SubscriberScratch = null;
            foreach (PlayerController player in GameManager.Instance.AllPlayers)
                if (IsLivingLocalRoomOccupant(player) && player.CurrentRoom == group.Room) local.Add(player);
            group.Subscribers = RoomSubscriberSnapshot(group, local);
            local.Clear();
            group.SubscriberScratch = local;
            group.LocalActive = true;
            foreach (ChallengeBinding binding in group.Bindings)
                if (OwnerRoomChallenge(binding.Modifier)) StartBoundRoomChallenge(binding);
            group.Announcement = group.Manager.StartCoroutine((IEnumerator)AccessTools.Method(typeof(ChallengeManager),
                "HandleNewChallengeAnnouncements").Invoke(group.Manager, null));
        }

        private void TickNetworkChallengeRooms(float dt)
        {
            GameManager manager = sessionStarted && GameManager.HasInstance ? GameManager.Instance : null;
            if (!sessionStarted || manager == null || manager.IsLoadingLevel || manager.IsFoyer)
            {
                challengeRoomCache.challengeSnapshotDungeon = null;
                challengeRoomCache.challengeSnapshotWasActive = false;
                return;
            }
            Dungeon currentDungeon = manager.Dungeon != null ? manager.Dungeon : null;
            if (!object.ReferenceEquals(challengeRoomCache.challengeSnapshotDungeon, null)
                && (challengeRoomCache.challengeSnapshotDungeon == null || !object.ReferenceEquals(challengeRoomCache.challengeSnapshotDungeon, currentDungeon)))
            {
                challengeRoomCache.challengeSnapshotDungeon = currentDungeon;
                challengeRoomCache.challengeSnapshotWasActive = false;
                challengeSnapshotTimer = 0f;
            }
            int mode = CaptureRecoveryChallengeMode();
            byte persistent = activeFloorDifficultyRules.ChallengeMode;
            if (hasLockedFloorDifficulty && !DifficultyModesPolicy.ShouldAcceptChallengeSnapshot(persistent, (byte)mode))
            {
                ChallengeManager.ChallengeModeType = (ChallengeModeType)persistent;
                return;
            }
            if (mode == (int)ChallengeModeType.None && challengeRoomGroups.Count == 0
                && (IsClient ? localNpcGunslingTarget == null : !challengeRoomCache.challengeSnapshotWasActive)) return;
            if (!CanCreateEnemyDummies()) return;
            try { TickActiveNetworkChallengeRooms(dt, mode); }
            finally
            {
                challengeRoomCache.challengeGroupTick.Clear();
                foreach (List<ChallengeParticipant> members in challengeRoomCache.challengeOccupied.Values)
                {
                    members.Clear();
                    challengeRoomCache.challengeOccupantLists.Push(members);
                }
                challengeRoomCache.challengeOccupied.Clear();
            }
        }

        private void TickActiveNetworkChallengeRooms(float dt, int mode)
        {
            GameManager manager = GameManager.Instance;
            ChallengeManager root = mode == (int)ChallengeModeType.None
                ? null : ChallengeManager.Instance;
            if (!IsClient && root != null && root.ChallengeMode == ChallengeModeType.GunslingKingTemporary
                && root.GunslingTargetRoom != null
                && !root.GunslingTargetRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
            {
                UnityEngine.Object.Destroy(root.gameObject);
                root = null;
            }
            if (IsClient)
            {
                foreach (ChallengeRoomGroup group in challengeRoomGroups.Values)
                    if (group.LocalActive && (!IsLivingLocalRoomOccupant(manager.PrimaryPlayer)
                        || manager.PrimaryPlayer.CurrentRoom != group.Room)) SetLocalRoomChallenge(group, false);
                foreach (ChallengeRoomGroup group in challengeRoomGroups.Values)
                    SetLocalRoomChallenge(group, IsLivingLocalRoomOccupant(manager.PrimaryPlayer)
                        && manager.PrimaryPlayer.CurrentRoom == group.Room);
            }
            else if (root != null || challengeRoomGroups.Count != 0)
            {
                Dictionary<RoomHandler, List<ChallengeParticipant>> occupied = challengeRoomCache.challengeOccupied;
                foreach (PlayerController player in manager.AllPlayers)
                    if (IsLivingLocalRoomOccupant(player) && player.CurrentRoom != null)
                        AddChallengeOccupant(player.CurrentRoom,
                            new ChallengeParticipant { Slot = mySlot, Player = player, Body = player.specRigidbody });
                foreach (KeyValuePair<int, Peer> pair in remotePlayers)
                {
                    RoomHandler room = ResolveRemoteRoom(pair.Value);
                    SpeculativeRigidbody body;
                    ChallengeParticipant profile;
                    if (room == null || !remoteTargetBodies.TryGetValue(pair.Key, out body)
                        || !challengeOwnerProfiles.TryGetValue(pair.Key, out profile)) continue;
                    AddChallengeOccupant(room, new ChallengeParticipant { Slot = pair.Key, Peer = pair.Value, Body = body,
                        ReportedGunCount = profile.ReportedGunCount, ReportedEntryAge = profile.ReportedEntryAge,
                        ReportedAt = profile.ReportedAt });
                }
                foreach (ChallengeRoomGroup group in challengeRoomGroups.Values) challengeRoomCache.challengeGroupTick.Add(group);
                foreach (ChallengeRoomGroup group in challengeRoomCache.challengeGroupTick)
                {
                    if (root == null)
                    {
                        StopRoomChallengeGroup(group, false);
                        continue;
                    }
                    List<ChallengeParticipant> members;
                    bool eligible = root != null && root.ChallengeMode == group.Manager.ChallengeMode
                        && occupied.TryGetValue(group.Room, out members)
                        && group.Room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                        && manager.CurrentLevelOverrideState != GameManager.LevelOverrideState.CHARACTER_PAST
                        && !manager.InTutorial
                        && (root.ChallengeMode != ChallengeModeType.GunslingKingTemporary
                            || root.GunslingTargetRoom == null || root.GunslingTargetRoom == group.Room);
                    if (!eligible)
                    {
                        if (!group.ForceStopped) StopRoomChallengeGroup(group, false);
                        continue;
                    }
                    group.Participants.Clear();
                    foreach (ChallengeParticipant member in occupied[group.Room]) group.Participants.Add(member);
                    foreach (ChallengeBinding binding in group.Bindings) binding.BlobCooldown -= BraveTime.DeltaTime;
                }
                bool suppressed = root != null && root.SuppressChallengeStart;
                if (root != null && !suppressed && manager.CurrentLevelOverrideState
                    != GameManager.LevelOverrideState.CHARACTER_PAST && !manager.InTutorial)
                {
                    foreach (KeyValuePair<RoomHandler, List<ChallengeParticipant>> room in occupied)
                    {
                        if (challengeRoomGroups.ContainsKey(NetworkRoomKey(room.Key.area.basePosition))
                            || !room.Key.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                            || BossAssemblyHolding(room.Key)
                            || (root.ChallengeMode == ChallengeModeType.GunslingKingTemporary
                                && root.GunslingTargetRoom != null && root.GunslingTargetRoom != room.Key)) continue;
                        ChallengeRoomGroup group = CreateRoomChallengeGroup(room.Key, root, ++challengeRoomCache.challengeGeneration);
                        foreach (ChallengeParticipant member in room.Value) group.Participants.Add(member);
                        int count = 1;
                        GlobalDungeonData.ValidTilesets tileset = manager.Dungeon.tileIndices.tilesetId;
                        ChallengeFloorData floor = null;
                        foreach (ChallengeFloorData data in root.FloorData)
                            if (data.floorID == tileset) { floor = data; break; }
                        if (floor != null) count = UnityEngine.Random.Range(floor.minChallenges, floor.maxChallenges + 1);
                        else
                            switch (tileset)
                            {
                                case GlobalDungeonData.ValidTilesets.GUNGEON: count = 2; break;
                                case GlobalDungeonData.ValidTilesets.MINEGEON: count = 3; break;
                                case GlobalDungeonData.ValidTilesets.CATACOMBGEON: count = 4; break;
                                case GlobalDungeonData.ValidTilesets.FORGEGEON: count = 5; break;
                            }
                        AccessTools.Method(typeof(ChallengeManager), "TriggerNewChallenges").Invoke(group.Manager, new object[] { count });
                        foreach (ChallengeBinding binding in group.Bindings)
                        {
                            if (!OwnerRoomChallenge(binding.Modifier)) StartBoundRoomChallenge(binding);
                            else if (binding.Modifier is BooRoomChallengeModifier) binding.Modifier.enabled = true;
                        }
                        challengeSnapshotTimer = 0f;
                    }
                }
                foreach (ChallengeRoomGroup group in challengeRoomGroups.Values)
                    if (group.LocalActive && (!IsLivingLocalRoomOccupant(manager.PrimaryPlayer)
                        || manager.PrimaryPlayer.CurrentRoom != group.Room)) SetLocalRoomChallenge(group, false);
                foreach (ChallengeRoomGroup group in challengeRoomGroups.Values)
                    if (!group.ForceStopped) SetLocalRoomChallenge(group, IsLivingLocalRoomOccupant(manager.PrimaryPlayer)
                        && manager.PrimaryPlayer.CurrentRoom == group.Room);
            }
            if (!IsClient)
            {
                if (challengeRoomCache.challengeSnapshotDungeon != manager.Dungeon)
                {
                    challengeRoomCache.challengeSnapshotDungeon = manager.Dungeon;
                    challengeRoomCache.challengeSnapshotWasActive = false;
                    challengeSnapshotTimer = 0f;
                }
                if (mode != (int)ChallengeModeType.None)
                {
                    challengeRoomCache.challengeSnapshotWasActive = true;
                    challengeSnapshotTimer = Math.Min(challengeSnapshotTimer, 0.25f);
                }
                if (!challengeRoomCache.challengeSnapshotWasActive) return;
                challengeSnapshotTimer -= dt;
                if (challengeSnapshotTimer <= 0f)
                {
                    challengeSnapshotTimer = mode == (int)ChallengeModeType.None ? 2f : 0.25f;
                    BroadcastRoomChallengeSnapshot();
                }
                return;
            }
            if (mode == (int)ChallengeModeType.None && challengeRoomGroups.Count == 0 && localNpcGunslingTarget == null)
            {
                challengeRoomCache.challengeProfileTimer = 0f;
                return;
            }
            challengeRoomCache.challengeProfileTimer -= dt;
            if (challengeRoomCache.challengeProfileTimer <= 0f)
            {
                challengeRoomCache.challengeProfileTimer = 0.1f;
                PlayerController player = manager.PrimaryPlayer;
                if (localNpcGunslingTarget != null
                    && !localNpcGunslingTarget.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
                    localNpcGunslingTarget = null;
                if (player.CurrentRoom != null)
                    SendWorldPacket(ChallengeRoomWire.WriteEvent(ChallengeRoomWire.OwnerProfile,
                        NetworkRoomKey(player.CurrentRoom.area.basePosition), 0, ++challengeOwnerSequence,
                        (ushort)player.inventory.AllGuns.Count,
                        Time.realtimeSinceStartup - player.RealtimeEnteredCurrentRoom, 0f,
                        localNpcGunslingTarget == null ? 0 : NetworkRoomKey(localNpcGunslingTarget.area.basePosition)), manualPeer);
            }
        }

        private void ClearNetworkChallengeRooms()
        {
            ClearNetworkAdrenaline();
            foreach (ChallengeRoomGroup group in new List<ChallengeRoomGroup>(challengeRoomGroups.Values))
                StopRoomChallengeGroup(group, false);
            ClearAllCircleBurstChallenge();
            ClearChallengeFriendlyFire();
            challengeOwnerProfiles.Clear();
            challengeBossRooms.Clear();
            challengeWaveSequences.Clear();
            challengeWorldEventSequence = 0;
            challengeOwnerSequence = 0;
            challengeSnapshotTimer = challengeRoomCache.challengeProfileTimer = 0f;
            Dungeon currentDungeon = sessionStarted && GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (currentDungeon == null || challengeRoomCache.challengeSnapshotDungeon == null
                || !object.ReferenceEquals(challengeRoomCache.challengeSnapshotDungeon, currentDungeon))
            {
                challengeRoomCache.challengeSnapshotDungeon = null;
                challengeRoomCache.challengeSnapshotWasActive = false;
            }
        }

        public static bool RoomChallengeManagerStartPrefix(ChallengeManager __instance, ref IEnumerator __result)
        {
            if (Instance == null) return true;
            if (!Instance.challengeManagerBindings.ContainsKey(__instance))
            {
                // Start runs after instantiation: mark the actual root, never a room clone
                // or a previous root still waiting for Unity's end-of-frame destruction.
                if (Instance.sessionStarted && (Instance.IsClient || Instance.hostContinuationPending)
                    && __instance.ChallengeMode != ChallengeModeType.GunslingKingTemporary
                    && (byte)__instance.ChallengeMode == Instance.lockedRunDifficultyRules.ChallengeMode)
                    Instance.MarkChallengeRootSkipAttemptIncrement(__instance);
                return true;
            }
            __result = new object[0].GetEnumerator();
            return false;
        }

        public static bool RoomChallengeManagerUpdatePrefix()
        {
            return Instance == null || !Instance.sessionStarted;
        }

        public static bool RoomChallengeEnteredCombatPrefix(ChallengeManager __instance)
        {
            if (Instance == null || !Instance.sessionStarted) return true;
            ChallengeRoomGroup group;
            if (Instance.challengeManagerBindings.TryGetValue(__instance, out group))
            {
                group.ForceStopped = false;
                Instance.StopRoomChallengeGroup(group, false);
            }
            Instance.challengeSnapshotTimer = 0f;
            return false;
        }

        public static bool RoomChallengeCleanupPrefix(ChallengeManager __instance)
        {
            return Instance == null || (!Instance.sessionStarted
                && !Instance.challengeManagerBindings.ContainsKey(__instance));
        }

        public static bool RoomChallengeManagerDestroyPrefix(ChallengeManager __instance)
        {
            if (Instance == null) return true;
            Instance.challengeRootsWithoutAttempt.Remove(__instance);
            if (Instance.challengeManagerBindings.Remove(__instance)) return false;
            if (Instance.sessionStarted) Instance.ClearNetworkChallengeRooms();
            return true;
        }

        public static bool RoomChallengeForceStopPrefix(ChallengeManager __instance)
        {
            if (Instance == null || !Instance.sessionStarted) return true;
            ChallengeRoomGroup group;
            if (Instance.challengeManagerBindings.TryGetValue(__instance, out group))
                Instance.StopRoomChallengeGroup(group, true);
            else if (GameManager.Instance.PrimaryPlayer.CurrentRoom != null && Instance.challengeRoomGroups.TryGetValue(
                NetworkRoomKey(GameManager.Instance.PrimaryPlayer.CurrentRoom.area.basePosition), out group))
                Instance.StopRoomChallengeGroup(group, true);
            return false;
        }

        public static bool RoomChallengeAnnouncementPrefix(ChallengeManager __instance, ref IEnumerator __result)
        {
            ChallengeRoomGroup group;
            if (Instance == null || !Instance.challengeManagerBindings.TryGetValue(__instance, out group)
                || group.LocalActive) return true;
            __result = new object[0].GetEnumerator();
            return false;
        }

        public static bool RoomChallengeModifierCallPrefix(ChallengeModifier __instance, MethodBase __originalMethod)
        {
            ChallengeBinding binding;
            if (Instance == null || !Instance.challengeModifierBindings.TryGetValue(__instance, out binding)) return true;
            if (__originalMethod.Name == "Start") return binding.InvokingLifecycle;
            if (__originalMethod.Name == "OnDestroy")
            {
                if (binding.InvokingLifecycle) return true;
                Instance.challengeModifierBindings.Remove(__instance);
                return false;
            }
            if (__originalMethod.Name == "OnEnemyDamaged")
                return !Instance.IsClient && binding.Started;
            if (__originalMethod.Name == "Update" && __instance is BooRoomChallengeModifier)
                return !Instance.IsClient;
            if (__originalMethod.Name == "LateUpdate" && (__instance is BooRoomChallengeModifier
                || __instance is DarknessChallengeModifier)) return binding.Group.LocalActive;
            return __originalMethod.Name != "Update" && __originalMethod.Name != "LateUpdate" || binding.Started;
        }

        public static void RoomChallengeBossScopePrefix(BraveBehaviour __instance)
        {
            if (Instance != null && Instance.sessionStarted && __instance && __instance.aiActor != null)
                Instance.challengeBossRooms[__instance] = __instance.aiActor.ParentRoom;
        }

        public static void RoomChallengeSuppressionPostfix(ChallengeManager __instance, bool value)
        {
            if (Instance == null || !Instance.sessionStarted || value) return;
            ChallengeRoomGroup group;
            if (Instance.challengeManagerBindings.TryGetValue(__instance, out group) && group.ForceStopped)
                Instance.challengeSnapshotTimer = 0f;
        }

        public static bool RoomChallengeEnemyDamagePrefix(ChallengeModifier __instance, HealthHaver enemyHealth)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            return group == null || (enemyHealth != null && enemyHealth.aiActor != null
                && enemyHealth.aiActor.ParentRoom == group.Room);
        }

        public static bool RoomChallengeGunQueueValidityPrefix(RoomHandler room, ref bool __result)
        {
            if (Instance == null || !Instance.sessionStarted || Instance.IsClient) return true;
            ChallengeRoomGroup group;
            if (!Instance.challengeRoomGroups.TryGetValue(NetworkRoomKey(room.area.basePosition), out group)) return true;
            __result = !room.IsGunslingKingChallengeRoom && group.Participants.Exists(member => member.GunCount > 1);
            return false;
        }

        public static bool RoomChallengeBurstPointPrefix(RoomHandler room, float tooCloseRadius, float tooFarRadius,
            ref IntVector2? __result)
        {
            ChallengeRoomGroup group;
            if (Instance == null || !Instance.challengeRoomGroups.TryGetValue(NetworkRoomKey(room.area.basePosition), out group))
                return true;
            __result = room.GetRandomAvailableCell(IntVector2.One, CellTypes.FLOOR | CellTypes.PIT, true,
                delegate(IntVector2 cell)
                {
                    bool nearParticipant = false;
                    foreach (ChallengeParticipant participant in group.Participants)
                    {
                        float distance = Vector2.Distance(cell.ToCenterVector2(), participant.Position);
                        if (distance < tooCloseRadius) return false;
                        if (distance <= tooFarRadius) nearParticipant = true;
                    }
                    return nearParticipant;
                });
            return false;
        }
    }
}
