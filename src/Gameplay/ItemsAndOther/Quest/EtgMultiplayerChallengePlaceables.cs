using System;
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
        private sealed class ChallengePlaceable
        {
            internal ChallengePlaceableWire.Record Record;
            internal RoomHandler Room;
            internal GameObject Instance;
            internal BasicTrapController Trap;
            internal MinorBreakable Minor;
            internal ForgeHammerController Hammer;
            internal uint Sequence;
            internal float PublishAt;
            internal bool NativeStarted;
        }

        private sealed class ChallengePlaceablesTailState
        {
            public readonly Dictionary<uint, ChallengePlaceable> challengePlaceables = new Dictionary<uint, ChallengePlaceable>();
            public uint nextChallengePlaceable, challengePlaceableSequence;
            public readonly List<ChallengePlaceableWire.Record> challengePlaceableSendScratch = new List<ChallengePlaceableWire.Record>();
        }

        private readonly ChallengePlaceablesTailState challengePlaceablesTailState = new ChallengePlaceablesTailState();
        private readonly Dictionary<BasicTrapController, ChallengePlaceable> challengeFlameTraps =
            new Dictionary<BasicTrapController, ChallengePlaceable>();
        private static readonly FieldInfo ChallengeTrapPhase = AccessTools.Field(typeof(BasicTrapController), "m_state");
        private static readonly FieldInfo ChallengeTrapStateTimer = AccessTools.Field(typeof(BasicTrapController), "m_stateTimer");
        private static readonly FieldInfo ChallengeTrapTriggerTimer = AccessTools.Field(typeof(BasicTrapController), "m_triggerTimer");
        private static readonly FieldInfo ChallengeTrapDisabledTimer = AccessTools.Field(typeof(BasicTrapController), "m_disabledTimer");
        private static readonly MethodInfo ChallengeTrapSetState = AccessTools.PropertySetter(typeof(BasicTrapController), "state");
        private static readonly MethodInfo ChallengeTrapFootprint = AccessTools.Method(typeof(BasicTrapController), "GetPlayerRigidbodyInFootprint");
        private static readonly MethodInfo ChallengeTrapDamage = AccessTools.Method(typeof(BasicTrapController), "Damage");
        private static readonly Array ChallengeTrapStates = Enum.GetValues(ChallengeTrapPhase.FieldType);

        private void InstallRoomChallengePlaceableHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(HammerTimeChallengeModifier), "Start"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeHammerStartPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(BasicTrapController), "Start"),
                postfix: new HarmonyMethod(hooks, "RoomChallengeTrapStartPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BasicTrapController), "Update"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeTrapUpdatePrefix"),
                transpiler: new HarmonyMethod(hooks, "RoomChallengeTrapNearTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BasicTrapController), "TriggerTrap"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeTrapTriggerPrefix"));
            harmony.Patch(ChallengeTrapSetState, postfix: new HarmonyMethod(hooks, "RoomChallengeTrapStatePostfix"));
            harmony.Patch(AccessTools.Method(typeof(GoopPlaceable), "PlayerEntered"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeGoopEnteredPrefix"));
        }

        private GameObject SpawnRoomChallengePlaceable(ChallengeModifier modifier, DungeonPlaceable prefab,
            IntVector2 location, byte kind)
        {
            ChallengeBinding binding = challengeModifierBindings[modifier];
            int variant;
            GameObject instance = prefab.InstantiateObject(binding.Group.Room, location, out variant);
            if (instance == null) return null;
            ChallengePlaceable item = new ChallengePlaceable
            {
                Room = binding.Group.Room, Instance = instance,
                Record = new ChallengePlaceableWire.Record
                {
                    Id = ++challengePlaceablesTailState.nextChallengePlaceable, Room = NetworkRoomKey(binding.Group.Room.area.basePosition),
                    Generation = binding.Group.Generation, CatalogId = binding.CatalogId, Variant = (ushort)variant,
                    Type = kind, Mode = (byte)binding.Group.Manager.ChallengeMode,
                    LocationX = location.x, LocationY = location.y
                },
                Trap = instance.GetComponent<BasicTrapController>(), Minor = instance.GetComponent<MinorBreakable>(),
                Hammer = instance.GetComponent<ForgeHammerController>()
            };
            challengePlaceablesTailState.challengePlaceables.Add(item.Record.Id, item);
            if (item.Trap != null) challengeFlameTraps.Add(item.Trap, item);
            if (item.Minor != null) FreezeEnvironmentId(EnvironmentMinor, item.Minor);
            if (item.Hammer != null)
            {
                HammerTimeChallengeModifier hammerModifier = (HammerTimeChallengeModifier)modifier;
                item.Hammer.MinTimeBetweenAttacks = hammerModifier.MinTimeBetweenAttacks;
                item.Hammer.MaxTimeBetweenAttacks = hammerModifier.MaxTimeBetweenAttacks;
                item.Hammer.PlacedPosition = location + item.Room.area.basePosition;
                RegisterForgeHammer(item.Hammer, item.Room, true);
                ForgeHammerBinding hammer = forgeHammers[item.Hammer];
                hammer.Id = forgeHammerIdCursor.NextId();
                forgeHammerIds.Add(hammer.Id, hammer);
                item.Record.HammerId = hammer.Id;
                item.Hammer.Activate();
            }
            return instance;
        }

        public static bool RoomChallengeHammerStartPrefix(HammerTimeChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (__runOriginal && !Instance.IsClient)
                Instance.SpawnRoomChallengePlaceable(__instance, __instance.HammerPlaceable,
                    group.Room.Epicenter, ChallengePlaceableWire.Hammer);
            return false;
        }

        public static void RoomChallengeTrapStartPostfix(BasicTrapController __instance)
        {
            ChallengePlaceable item;
            if (Instance != null && Instance.challengeFlameTraps.TryGetValue(__instance, out item))
            {
                item.NativeStarted = true;
                if (Instance.IsClient) Instance.ApplyRoomChallengePlaceable(item);
            }
        }

        public static bool RoomChallengeTrapTriggerPrefix(BasicTrapController __instance)
        {
            return Instance == null || !Instance.IsClient || !Instance.challengeFlameTraps.ContainsKey(__instance);
        }

        public static bool RoomChallengeGoopEnteredPrefix(GoopPlaceable __instance)
        {
            if (Instance == null || !Instance.IsClient) return true;
            foreach (ChallengePlaceable item in Instance.challengePlaceablesTailState.challengePlaceables.Values)
                if (item.Instance == __instance.gameObject) return false;
            return true;
        }

        public static bool RoomChallengeTrapUpdatePrefix(BasicTrapController __instance)
        {
            ChallengePlaceable item;
            if (Instance == null || !Instance.IsClient || !Instance.challengeFlameTraps.TryGetValue(__instance, out item))
                return true;
            if (!item.NativeStarted || item.Record.Phase != 2 || Time.timeScale == 0f
                || __instance.damageMethod != BasicTrapController.DamageMethod.PlaceableFootprint) return false;
            SpeculativeRigidbody body = (SpeculativeRigidbody)ChallengeTrapFootprint.Invoke(__instance, null);
            if (body != null)
            {
                bool grounded = body.spriteAnimator.QueryGroundedFrame()
                    && (body.gameActor == null || !body.gameActor.IsFlying);
                if (grounded || __instance.damagesFlyingPlayers) ChallengeTrapDamage.Invoke(__instance, new object[] { body });
            }
            return false;
        }

        public static IEnumerable<CodeInstruction> RoomChallengeTrapNearTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo near = AccessTools.Method(typeof(GameManager), "PlayerIsNearRoom");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(near))
                {
                    CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                    owner.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return owner;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RoomChallengeTrapNearRoom");
                }
                yield return instruction;
            }
        }

        public static bool RoomChallengeTrapNearRoom(GameManager manager, RoomHandler room, BasicTrapController trap)
        {
            if (manager.PlayerIsNearRoom(room)) return true;
            EtgMultiplayerPlugin plugin = Instance;
            bool isProjectileTrap = trap is ProjectileTrapController;
            bool trackedTimer = trap != null && !isProjectileTrap
                && trap.triggerMethod == BasicTrapController.TriggerMethod.Timer;
            if (plugin == null || !plugin.sessionStarted || trap == null) return false;
            // Let an already-triggered regular trap finish resetting even after players leave.
            if (!trackedTimer && plugin.IsRegularBasicTrap(trap)
                && Convert.ToInt32(ChallengeTrapPhase.GetValue(trap)) != 0) return true; // State.Ready = 0.
            if (plugin.IsClient)
                return trackedTimer && !plugin.challengeFlameTraps.ContainsKey(trap)
                    && Convert.ToInt32(ChallengeTrapPhase.GetValue(trap)) != 0;
            // #2293: 主机侧 ProjectileTrapController（含 Rotating Fire 等投射机关）也需感知远端客机在房/邻房，
            // 否则主机不在附近时计时器不推进、TriggerTrap 不触发导致机关哑火。
            if (!plugin.challengeFlameTraps.ContainsKey(trap) && !trackedTimer && !isProjectileTrap)
                return false;
            if (room == null) return false;
            foreach (Peer peer in plugin.remotePlayers.Values)
            {
                RoomHandler occupied = plugin.ResolveRemoteRoom(peer);
                if (occupied != null && (occupied == room
                    || (occupied.connectedRooms != null && occupied.connectedRooms.Contains(room))))
                    return true;
            }
            return false;
        }

        public static void RoomChallengeTrapStatePostfix(BasicTrapController __instance)
        {
            ChallengePlaceable item;
            if (Instance != null && !Instance.IsClient && Instance.challengeFlameTraps.TryGetValue(__instance, out item))
                item.PublishAt = 0f;
        }

        private void TickRoomChallengePlaceables()
        {
            if (!sessionStarted || !CanCreateEnemyDummies() || IsClient) return;
            List<ChallengePlaceableWire.Record> records = challengePlaceablesTailState.challengePlaceableSendScratch;
            records.Clear();
            foreach (ChallengePlaceable item in challengePlaceablesTailState.challengePlaceables.Values)
            {
                if (Time.unscaledTime < item.PublishAt) continue;
                ChallengePlaceableWire.Record record = item.Record;
                if (item.Instance == null) record.Flags |= ChallengePlaceableWire.Gone;
                else
                {
                    Vector3 position = item.Instance.transform.position;
                    record.X = position.x; record.Y = position.y; record.Z = position.z;
                    if (item.Minor != null && item.Minor.IsBroken) record.Flags |= ChallengePlaceableWire.Broken;
                    if (item.Trap != null)
                    {
                        record.Phase = (byte)item.Trap.m_state;
                        record.StateTimer = item.Trap.m_stateTimer;
                        record.TriggerTimer = item.Trap.m_triggerTimer;
                        record.DisabledTimer = item.Trap.m_disabledTimer;
                        if (item.Trap.triggerMethod == BasicTrapController.TriggerMethod.Script)
                            record.Flags |= ChallengePlaceableWire.Stopped;
                    }
                }
                records.Add(record);
                item.PublishAt = Time.unscaledTime + (item.Trap != null && record.Flags == 0 ? 0.05f : 0.75f);
            }
            if (records.Count == 0) return;
            for (int start = 0; start < records.Count; start += ChallengePlaceableWire.MaxRecords)
                BroadcastWorldPacket(ChallengePlaceableWire.Write(++challengePlaceablesTailState.challengePlaceableSequence, ProtocolRevision,
                    records, start, Math.Min(ChallengePlaceableWire.MaxRecords, records.Count - start)));
        }

        private void HandleRoomChallengePlaceables(byte[] packet)
        {
            if (!CanCreateEnemyDummies()) return;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            bool createdHammer = false;
            for (int index = 0; index < packet[6]; index++)
            {
                ChallengePlaceableWire.Record record = ChallengePlaceableWire.Read(packet, index);
                ChallengePlaceable item;
                if (challengePlaceablesTailState.challengePlaceables.TryGetValue(record.Id, out item))
                {
                    if (sequence <= item.Sequence) continue;
                    item.Record = record;
                    item.Sequence = sequence;
                    ApplyRoomChallengePlaceable(item);
                    continue;
                }
                RoomHandler room = GameManager.Instance.Dungeon.data.rooms.Find(
                    candidate => NetworkRoomKey(candidate.area.basePosition) == record.Room);
                if (room == null) continue;
                string path = record.Mode == (byte)ChallengeModeType.ChallengeMegaMode
                    ? "Global Prefabs/_ChallengeMegaManager" : "Global Prefabs/_ChallengeManager";
                ChallengeManager manager = ((GameObject)BraveResources.Load(path)).GetComponent<ChallengeManager>();
                List<ChallengeModifier> catalog = RoomChallengeCatalog(manager);
                if (record.CatalogId >= catalog.Count) continue;
                ChallengeModifier modifier = catalog[record.CatalogId];
                DungeonPlaceable prefab = record.Type == ChallengePlaceableWire.Flame && modifier is FlameTrapChallengeModifier
                    ? ((FlameTrapChallengeModifier)modifier).FlameTrap
                    : record.Type == ChallengePlaceableWire.Curse && modifier is CursePotChallengeModifier
                        ? ((CursePotChallengeModifier)modifier).CursePot
                        : record.Type == ChallengePlaceableWire.Hammer && modifier is HammerTimeChallengeModifier
                            ? ((HammerTimeChallengeModifier)modifier).HammerPlaceable : null;
                if (prefab == null || record.Variant >= prefab.variantTiers.Count) continue;
                item = new ChallengePlaceable { Room = room, Record = record, Sequence = sequence };
                challengePlaceablesTailState.challengePlaceables.Add(record.Id, item);
                if ((record.Flags & (ChallengePlaceableWire.Gone | ChallengePlaceableWire.Broken)) != 0) continue;
                GameObject source = prefab.variantTiers[record.Variant].GetOrLoadPlaceableObject;
                DungeonPlaceableBehaviour behavior = source.GetComponent<DungeonPlaceableBehaviour>();
                IntVector2 location = new IntVector2(record.LocationX, record.LocationY);
                GameObject instance = behavior != null ? behavior.InstantiateObject(room, location)
                    : DungeonPlaceableUtility.InstantiateDungeonPlaceable(source, room, location, false);
                instance.transform.position = new Vector3(record.X, record.Y, record.Z);
                SpeculativeRigidbody body = instance.GetComponentInChildren<SpeculativeRigidbody>();
                if (body != null)
                {
                    body.Reinitialize();
                    OnChallengeObstacleReinitialized(body);
                }
                item.Instance = instance;
                item.Trap = instance.GetComponent<BasicTrapController>();
                item.Minor = instance.GetComponent<MinorBreakable>();
                item.Hammer = instance.GetComponent<ForgeHammerController>();
                if (item.Trap != null) challengeFlameTraps.Add(item.Trap, item);
                if (item.Minor != null) FreezeEnvironmentId(EnvironmentMinor, item.Minor);
                if (item.Hammer != null)
                {
                    item.Hammer.PlacedPosition = location + room.area.basePosition;
                    RegisterForgeHammer(item.Hammer, room, true);
                    ForgeHammerBinding hammer = forgeHammers[item.Hammer];
                    hammer.Id = record.HammerId;
                    forgeHammerIds[record.HammerId] = hammer;
                    createdHammer = true;
                }
                ApplyRoomChallengePlaceable(item);
            }
            if (createdHammer) TickForgeHammers();
        }

        private void ApplyRoomChallengePlaceable(ChallengePlaceable item)
        {
            ChallengePlaceableWire.Record record = item.Record;
            if ((record.Flags & ChallengePlaceableWire.Gone) != 0)
            {
                UnityEngine.Object.Destroy(item.Instance);
                return;
            }
            if (item.Minor != null && (record.Flags & ChallengePlaceableWire.Broken) != 0 && !item.Minor.IsBroken)
            {
                bool previous = environmentState.replayingEnvironment;
                environmentState.replayQueue.BeginEnvironmentReplay();
                try { item.Minor.Break(); }
                finally { environmentState.replayQueue.EndEnvironmentReplay(previous); }
            }
            if (item.Trap == null || !item.NativeStarted) return;
            ChallengeTrapSetState.Invoke(item.Trap, new object[] { ChallengeTrapStates.GetValue(record.Phase) });
            ChallengeTrapStateTimer.SetValue(item.Trap, record.StateTimer);
            ChallengeTrapTriggerTimer.SetValue(item.Trap, record.TriggerTimer);
            ChallengeTrapDisabledTimer.SetValue(item.Trap, record.DisabledTimer);
            if ((record.Flags & ChallengePlaceableWire.Stopped) != 0)
                item.Trap.triggerMethod = BasicTrapController.TriggerMethod.Script;
        }

        private void StopRoomChallengePlaceables(ChallengeRoomGroup group)
        {
            if (IsClient) return;
            int room = NetworkRoomKey(group.Room.area.basePosition);
            foreach (ChallengePlaceable item in challengePlaceablesTailState.challengePlaceables.Values)
                if (item.Record.Room == room && item.Record.Generation == group.Generation)
                {
                    item.PublishAt = 0f;
                    if (item.Hammer == null) continue;
                    item.Hammer.Deactivate();
                    item.Hammer.ForceStop();
                    item.Record.Flags |= ChallengePlaceableWire.Gone;
                    UnityEngine.Object.Destroy(item.Hammer.gameObject);
                }
        }

        private void ClearRoomChallengePlaceables()
        {
            if (IsClient)
                foreach (ChallengePlaceable item in challengePlaceablesTailState.challengePlaceables.Values) UnityEngine.Object.Destroy(item.Instance);
            challengePlaceablesTailState.challengePlaceables.Clear();
            challengeFlameTraps.Clear();
            challengePlaceablesTailState.nextChallengePlaceable = challengePlaceablesTailState.challengePlaceableSequence = 0;
        }

        static partial void OnChallengeObstacleReinitialized(SpeculativeRigidbody obstacle);
    }
}
