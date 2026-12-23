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
        private static readonly FieldInfo GunSoulActiveEnemies = AccessTools.Field(typeof(RoomHandler), "activeEnemies");
        private static readonly FieldInfo GunSoulReinforcements = AccessTools.Field(typeof(RoomHandler), "remainingReinforcementLayers");
        private static readonly FieldInfo GunSoulTriggerMap = AccessTools.Field(typeof(RoomHandler), "eventTriggerMap");

        public static IEnumerable<CodeInstruction> GunSoulWorldTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            Dictionary<MemberInfo, string> sites = new Dictionary<MemberInfo, string> {
                { AccessTools.Field(typeof(DungeonData), "Entrance"), "GunSoulResetTarget" },
                { AccessTools.Field(typeof(ExtraLifeItem), "LastActivatedBonfire"), "GunSoulOriginalBonfire" },
                { AccessTools.Method(typeof(RoomHandler), "GetCenteredVisibleClearSpot", new Type[] { typeof(int), typeof(int) }), "GunSoulResetCell" },
                { AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls"), "GunSoulResetRooms" },
                { AccessTools.Method(typeof(HealthHaver), "set_Armor"), "GunSoulResetArmor" },
                { AccessTools.Method(typeof(GameManager), "ForceUnpause"), "GunSoulResetUnpause" },
                { AccessTools.Method(typeof(PlayerController), "set_CurrentInputState"), "GunSoulResetInput" },
                { AccessTools.Method(typeof(PlayerController), "DoInitialFallSpawn"), "GunSoulResetFallSpawn" },
                { AccessTools.Method(typeof(Pixelator), "FadeToBlack"), "GunSoulResetFade" }
            };
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                string name;
                MemberInfo member = instruction.operand as MemberInfo;
                if (member != null && sites.TryGetValue(member, out name))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), name);
                }
                yield return instruction;
            }
        }

        public static IEnumerable<CodeInstruction> GunSoulRoomTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> body = new List<CodeInstruction>();
            foreach (CodeInstruction instruction in instructions) body.Add(new CodeInstruction(instruction));
            FieldInfo dependencies = AccessTools.Field(typeof(RoomHandler), "DarkSoulsRoomResetDependencies");
            int skip = body.FindIndex(instruction => instruction.LoadsField(dependencies)) - 1;
            if (skip < 1) throw new MissingMemberException("RoomHandler.DarkSoulsRoomResetDependencies");
            object normal = body[skip - 1].operand;
            CodeInstruction player = new CodeInstruction(OpCodes.Ldarg_0);
            player.labels.AddRange(body[0].labels);
            yield return player;
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulRoomShouldReset"));
            yield return new CodeInstruction(OpCodes.Brtrue, normal);
            int placement = body.FindIndex(instruction => instruction.operand is FieldInfo
                && ((FieldInfo)instruction.operand).Name == "IsProceduralRoom") - 2;
            if (placement < 0) throw new MissingMemberException("RoomHandler.IsProceduralRoom");
            int occlusion = body.FindIndex(instruction => instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).Name == "ProcessOcclusionChange") - 5;
            if (occlusion < 0) throw new MissingMemberException("RoomHandler.ProcessOcclusionChange");
            MethodInfo pixels = AccessTools.PropertyGetter(typeof(Pixelator), "Instance");
            while (occlusion >= 0 && !body[occlusion].Calls(pixels)) occlusion--;
            if (occlusion < 0) throw new MissingMemberException("Pixelator.Instance");
            int placementJump = body.FindIndex(placement, instruction =>
                (instruction.opcode == OpCodes.Br || instruction.opcode == OpCodes.Br_S)
                && instruction.operand is Label
                && body[occlusion].labels.Contains((Label)instruction.operand));
            if (placementJump < 0) throw new MissingMemberException("RoomHandler GunSoul placement branch");
            object placementEnd = body[placementJump].operand;
            MethodInfo placeable = AccessTools.Method(typeof(DungeonPlaceable), "InstantiateObject",
                new Type[] { typeof(RoomHandler), typeof(IntVector2), typeof(bool), typeof(bool) });
            MethodInfo actors = AccessTools.Method(typeof(DungeonPlaceableBehaviour), "InstantiateObjectOnlyActors");
            MethodInfo objects = AccessTools.Method(typeof(DungeonPlaceableBehaviour), "InstantiateObject");
            MethodInfo fields = AccessTools.Method(typeof(RoomHandler), "HandleFields");
            for (int index = skip; index < body.Count; index++)
            {
                CodeInstruction instruction = body[index];
                if (index == placement)
                {
                    CodeInstruction scope = new CodeInstruction(OpCodes.Ldarg_0);
                    scope.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return scope;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulReplayPlacement"));
                    yield return new CodeInstruction(OpCodes.Brtrue, placementEnd);
                }
                string adapter = instruction.LoadsField(GunSoulActiveEnemies) ? "GunSoulRoomEnemies"
                    : instruction.Calls(placeable) ? "GunSoulResetPlaceable"
                    : instruction.Calls(actors) ? "GunSoulResetActors"
                    : instruction.Calls(objects) ? "GunSoulResetObjects"
                    : instruction.Calls(fields) ? "GunSoulResetFields" : null;
                if (adapter != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), adapter);
                }
                yield return instruction;
            }
        }

        public static bool GunSoulRoomShouldReset(RoomHandler room)
        {
            return GunSoulResetOwnershipCore.GunSoulRoomShouldReset(room);
        }

        public static List<AIActor> GunSoulRoomEnemies(RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                ? null : (List<AIActor>)GunSoulActiveEnemies.GetValue(room);
        }

        public static void GunSoulResetRooms(RoomHandler room)
        {
            GunSoulResetOwnershipCore.GunSoulResetRooms(room);
        }

        public static GameObject GunSoulResetPlaceable(DungeonPlaceable placeable, RoomHandler room,
            IntVector2 location, bool onlyActors, bool deferConfiguration)
        {
            return GunSoulResetOwnershipCore.GunSoulResetPlaceable(placeable, room, location, onlyActors, deferConfiguration);
        }

        public static GameObject GunSoulResetActors(DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            return GunSoulResetOwnershipCore.GunSoulResetActors(prefab, room, location, deferConfiguration);
        }

        public static GameObject GunSoulResetObjects(DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            return GunSoulResetOwnershipCore.GunSoulResetObjects(prefab, room, location, deferConfiguration);
        }

        public static void GunSoulResetFields(RoomHandler room, PrototypePlacedObjectData placed, GameObject result)
        {
            GunSoulResetOwnershipCore.GunSoulResetFields(room, placed, result);
        }

        public static bool GunSoulReplayPlacement(RoomHandler room)
        {
            return GunSoulResetOwnershipCore.GunSoulReplayPlacement(room);
        }

        public static RoomHandler GunSoulResetTarget(DungeonData data)
        {
            return GunSoulResetOwnershipCore.GunSoulResetTarget(data);
        }

        public static GameObject GunSoulOriginalBonfire()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                ? null : ExtraLifeItem.LastActivatedBonfire;
        }

        public static IntVector2 GunSoulResetCell(RoomHandler room, int width, int height)
        {
            return GunSoulResetOwnershipCore.GunSoulResetCell(room, width, height);
        }

        public static void GunSoulResetArmor(HealthHaver health, float armor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running
                || plugin.gunSoulReset.frame.selected == (plugin.IsClient ? plugin.mySlot : 0)) health.Armor = armor;
        }

        public static void GunSoulResetUnpause(GameManager manager)
        {
            if (Instance == null || Instance.gunSoulReset == null || !Instance.gunSoulReset.running) manager.ForceUnpause();
        }

        public static void GunSoulResetInput(PlayerController player, PlayerInputState state)
        {
            if (Instance == null || Instance.gunSoulReset == null || !Instance.gunSoulReset.running) player.CurrentInputState = state;
        }

        public static void GunSoulResetFallSpawn(PlayerController player, float delay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running)
            {
                if (plugin.gunSoulReset.frame.selected != plugin.mySlot) return;
                GunSoulRecoveryRevival revival = plugin.gunSoulRecoveryRevival;
                IEnumerator native = (IEnumerator)AccessTools.Method(typeof(PlayerController), "HandleFallSpawn")
                    .Invoke(player, new object[] { delay });
                revival.landing = new GunSoulRecoveryNativeIterator(plugin, revival, native);
                player.StartCoroutine(revival.landing);
                return;
            }
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running
                || plugin.gunSoulReset.frame.selected == 0) player.DoInitialFallSpawn(delay);
        }

        public static void GunSoulResetFade(Pixelator pixelator, float duration, bool reverse, float hold)
        {
            GunSoulResetOwnershipCore.GunSoulResetFade(pixelator, duration, reverse, hold);
        }

        static partial void OnGunSoulWorldObstacleReinitialized(object obstacle);

        internal sealed class GunSoulWorldObject
        {
            public GameObject value;
            public RoomHandler room;
            public bool active;
        }

        internal sealed class GunSoulWorldTransfer
        {
            public GunSoulResetWire.Frame frame;
            public List<GunSoulResetWire.Step>[] parts;
            public int received;

            public int MissingPart()
            {
                if (parts != null)
                    for (int index = 0; index < parts.Length; index++)
                        if (parts[index] == null) return index;
                return 0;
            }

            public List<GunSoulResetWire.Step> Steps()
            {
                var result = new List<GunSoulResetWire.Step>();
                foreach (var part in parts) result.AddRange(part);
                return result;
            }
        }

        internal sealed class GunSoulWorldReceipt
        {
            public Guid attempt;
            public uint history, sequence, topologyCut;
            public bool completed;
        }

        private sealed class GunSoulWorldRecoveryState
        {
            public readonly List<GunSoulResetWire.Frame> gunSoulWorldHistory = new List<GunSoulResetWire.Frame>();
            public readonly Dictionary<uint, GunSoulWorldObject> gunSoulWorldObjects = new Dictionary<uint, GunSoulWorldObject>();
            public readonly Dictionary<uint, GunSoulWorldTransfer> gunSoulWorldPending = new Dictionary<uint, GunSoulWorldTransfer>();
            public GunSoulResetWire.Frame gunSoulWorldEnd;
            public uint gunSoulWorldObjectSequence;
            public GunSoulRecovery gunSoulOnlineRevival;
            public bool gunSoulOnlineRevivalFailed;
            public float gunSoulWorldRequestAt;

            private readonly GunSoulWorldReplayProgressCore progress = new GunSoulWorldReplayProgressCore();
            private GunSoulWorldTransfer gunSoulWorldPendingLive;
            private IEnumerator gunSoulWorldRecoveryRoutine;

            internal uint HistoryApplied { get { return progress.HistoryApplied; } }
            internal uint PersonalSequence { get { return progress.PersonalSequence; } }
            internal bool Recovering { get { return progress.Recovering; } }
            internal bool Ready { get { return progress.Ready; } }

            internal void RestorePersonalSequence(uint sequence) { progress.RestorePersonalSequence(sequence); }
            internal void CommitPersonalRevival(uint sequence) { progress.CommitPersonalRevival(sequence); }
            internal void RecordAppliedHistory(uint history) { progress.RecordAppliedHistory(history); }
            internal bool BeginClientRecovery(bool isClient) { return progress.BeginClientRecovery(isClient); }
            internal void FinishReplay() { gunSoulWorldRecoveryRoutine = null; }
            internal void ResumePendingLive(EtgMultiplayerPlugin plugin)
            {
                if (plugin.IsClient && !progress.Recovering && gunSoulWorldPendingLive != null && plugin.GunSoulLivePlayerReady())
                {
                    GunSoulWorldTransfer pending = gunSoulWorldPendingLive;
                    if (pending.frame.phase == 1)
                    {
                        gunSoulWorldPendingLive = null;
                        plugin.gunSoulResetOwnership.HandleGunSoulResetFrame(plugin, pending.frame);
                    }
                    else plugin.BeginGunSoulWorldRecovery();
                }
            }

            internal void ReceiveFrame(EtgMultiplayerPlugin plugin, GunSoulResetWire.Frame frame)
            {
                if (frame.mode == GunSoulResetWire.Live
                    && (gunSoulWorldPendingLive == null || frame.sequence > gunSoulWorldPendingLive.frame.sequence))
                    gunSoulWorldPendingLive = new GunSoulWorldTransfer { frame = frame };
                GunSoulWorldRecoveryFlow.ReceiveFrame(new GunSoulWorldRecoveryPort(plugin), progress, gunSoulWorldPendingLive, frame);
            }

            internal void TickRecovery(EtgMultiplayerPlugin plugin, bool personalReady, bool topologyReady)
            {
                if (!plugin.IsClient || !progress.Recovering || plugin.mySlot == 0 || !plugin.sessionStarted) return;
                GunSoulWorldRecoveryPort port = new GunSoulWorldRecoveryPort(plugin);
                bool sendDue = GunSoulWorldRecoveryFlow.RequestHistory(port, progress, gunSoulWorldPendingLive);
                if (!personalReady || !topologyReady || gunSoulWorldEnd == null || gunSoulWorldRecoveryRoutine != null
                    || plugin.drillRoomAppliedSequence < gunSoulWorldEnd.topologyCut
                    || !GameManager.HasInstance || GameManager.Instance.Dungeon == null || GameManager.Instance.IsLoadingLevel) return;
                GunSoulWorldRecoveryFlow.AdvanceReplay(port, progress, gunSoulWorldPendingLive, sendDue);
            }

            internal void StartReplay(EtgMultiplayerPlugin plugin, GunSoulWorldTransfer transfer, bool history)
            {
                gunSoulWorldRecoveryRoutine = plugin.ReplayGunSoulWorldHistory(transfer, history);
                new GunSoulWorldRecoveryPort(plugin).StartRoutine(gunSoulWorldRecoveryRoutine);
            }

            internal void CompleteRecovery(EtgMultiplayerPlugin plugin)
            {
                progress.CompleteRecovery();
                plugin.gunSoulOnlineReceipt.CompleteRecovery();
                gunSoulOnlineRevivalFailed = false;
                gunSoulWorldPendingLive = null;
                gunSoulWorldEnd = null;
                gunSoulOnlineRevival = null;
            }

            internal void ClearRecovery(EtgMultiplayerPlugin plugin)
            {
                if (gunSoulWorldRecoveryRoutine != null)
                {
                    new GunSoulWorldRecoveryPort(plugin).StopRoutine(gunSoulWorldRecoveryRoutine);
                    ((IDisposable)gunSoulWorldRecoveryRoutine).Dispose();
                    gunSoulWorldRecoveryRoutine = null;
                }
                foreach (var pair in new List<KeyValuePair<uint, GunSoulWorldObject>>(gunSoulWorldObjects))
                    plugin.ApplyGunSoulWorldRetirement(new GunSoulResetWire.Step { kind = 4, objectId = pair.Key });
                gunSoulWorldHistory.Clear();
                gunSoulWorldPending.Clear();
                plugin.gunSoulWorldAppliedPlans.Clear();
                plugin.gunSoulWorldReceipts.Clear();
                plugin.gunSoulRecoveryResults.Clear();
                progress.ClearSequences();
                gunSoulWorldObjectSequence = 0;
                gunSoulOnlineRevival = null;
                gunSoulOnlineRevivalFailed = false;
                CompleteRecovery(plugin);
            }
        }

        private readonly GunSoulWorldRecoveryState gunSoulWorldState = new GunSoulWorldRecoveryState();
        private readonly HashSet<uint> gunSoulWorldAppliedPlans = new HashSet<uint>();
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults = new List<GunSoulResetWire.Frame>();
        private readonly Dictionary<Peer, GunSoulWorldReceipt> gunSoulWorldReceipts = new Dictionary<Peer, GunSoulWorldReceipt>();
        // The reset owner uses this view for replay commands without owning a second state.
        private GunSoulWorldRecoveryState gunSoulWorldProgress { get { return gunSoulWorldState; } }
        private bool gunSoulWorldRecovering { get { return gunSoulWorldProgress.Recovering; } }
        private bool gunSoulWorldRecoveryReady { get { return gunSoulWorldProgress.Ready; } }
        private sealed class GunSoulOnlineWorldReceiptCore
        {
            private bool gunSoulWorldOnlineResultApplied;
            private uint gunSoulWorldOnlineStartSequence;

            internal bool ResultApplied { get { return gunSoulWorldOnlineResultApplied; } }

            internal void BeginRecovery(uint completedSequence)
            {
                gunSoulWorldOnlineStartSequence = completedSequence;
            }

            internal void RestoreJournal(uint? worldSequence)
            {
                gunSoulWorldOnlineStartSequence = worldSequence ?? 0u;
            }

            internal bool AcceptsWorldResult(GunSoulResetWire.Frame frame, byte slot)
            {
                return frame.sequence > gunSoulWorldOnlineStartSequence && (frame.members & (1 << slot)) != 0;
            }

            internal void CommitWorldResult(GunSoulResetWire.Frame latest)
            {
                gunSoulWorldOnlineStartSequence = latest.sequence;
            }

            internal void MarkOnlineResultApplied()
            {
                gunSoulWorldOnlineResultApplied = true;
            }

            internal void CompleteRecovery()
            {
                gunSoulWorldOnlineResultApplied = false;
            }
        }

        private readonly GunSoulOnlineWorldReceiptCore gunSoulOnlineReceipt = new GunSoulOnlineWorldReceiptCore();

        private uint CaptureGunSoulPersonalSequence() { return gunSoulWorldProgress.PersonalSequence; }

        private void RestoreGunSoulPersonalSequence(uint sequence)
        {
            gunSoulWorldProgress.RestorePersonalSequence(sequence);
        }

        private void CommitGunSoulRecoveryRevival(uint sequence) { gunSoulWorldProgress.CommitPersonalRevival(sequence); }

        private bool GunSoulWorldRecoveryReady
        {
            get { return !gunSoulWorldRecovering || gunSoulWorldRecoveryReady; }
        }

        private uint GunSoulWorldRecoveryRevision { get { return gunSoulWorldProgress.HistoryApplied; } }

        private uint? GunSoulWorldRecoveryTopologyCut
        {
            get { return gunSoulWorldState.gunSoulWorldEnd == null ? (uint?)null : gunSoulWorldState.gunSoulWorldEnd.topologyCut; }
        }

        private bool GunSoulLivePlayerReady()
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            return !gunSoulWorldRecovering && !clientRecoveryRequired && !clientHostResumeRequired
                && mySlot != 0 && manager != null && manager.PrimaryPlayer != null
                && !manager.IsLoadingLevel && (gunSoulReset != null || NativeFloorReady(currentFloorDescriptor));
        }

        private void BeginGunSoulWorldRecovery()
        {
            gunSoulResetOwnership.BeginGunSoulWorldRecovery(this);
        }

        private static GunSoulResetWire.Frame CopyGunSoulFrame(GunSoulResetWire.Frame source)
        {
            return GunSoulWorldRecoveryFlow.CopyGunSoulFrame(source);
        }

        private void CaptureGunSoulWorldRetirements()
        {
            GunSoulWorldRecoveryFlow.CaptureRetirements(new GunSoulWorldRecoveryPort(this));
        }

        private void ReceiveGunSoulWorldFrame(GunSoulResetWire.Frame frame)
        {
            gunSoulWorldProgress.ReceiveFrame(this, frame);
        }

        private bool GunSoulWorldRoomsReady(GunSoulResetWire.Frame frame, List<GunSoulResetWire.Step> steps)
        {
            return GunSoulWorldRecoveryFlow.RoomsReady(GameManager.Instance.Dungeon.data, frame, steps);
        }

        private void ApplyGunSoulWorldRetirement(GunSoulResetWire.Step step)
        {
            new GunSoulWorldRecoveryPort(this).Retire(step);
        }

        private IEnumerator ReplayGunSoulWorldHistory(GunSoulWorldTransfer transfer, bool history)
        {
            return gunSoulResetOwnership.ReplayGunSoulWorldHistory(this, transfer, history);
        }

        private void TickGunSoulWorldRecovery(bool personalReady, bool topologyReady)
        {
            gunSoulWorldProgress.TickRecovery(this, personalReady, topologyReady);
        }

        private void TickGunSoulOnlineRecovery() { GunSoulWorldRecoveryFlow.TickOnline(new GunSoulWorldRecoveryPort(this)); }

        private bool GunSoulPeerWorldRecoveryReady(Peer peer)
        {
            return GunSoulWorldRecoveryFlow.PeerReady(new GunSoulWorldRecoveryPort(this), peer);
        }

        private void CompleteGunSoulPeerWorldRecovery(Peer peer)
        {
            GunSoulWorldRecoveryFlow.CompletePeer(new GunSoulWorldRecoveryPort(this), peer);
        }

        private void CompleteGunSoulWorldRecovery()
        {
            gunSoulWorldProgress.CompleteRecovery(this);
        }

        private void ClearGunSoulWorldRecovery()
        {
            gunSoulWorldProgress.ClearRecovery(this);
        }

        // Value-type access to this session's private and native operations, never a second owner.
        internal struct GunSoulWorldRecoveryPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal GunSoulWorldRecoveryPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            private GunSoulWorldRecoveryState State { get { return owner.gunSoulWorldState; } }
            internal const uint PacketMagic = EtgMultiplayerPlugin.Magic;
            internal const byte Revision = EtgMultiplayerPlugin.ProtocolRevision;
            internal GunSoulResetWire.Frame End { get { return State.gunSoulWorldEnd; } set { State.gunSoulWorldEnd = value; } }
            internal float RequestAt { get { return State.gunSoulWorldRequestAt; } set { State.gunSoulWorldRequestAt = value; } }
            internal List<GunSoulResetWire.Frame> History { get { return State.gunSoulWorldHistory; } }
            internal Dictionary<uint, GunSoulWorldTransfer> Pending { get { return State.gunSoulWorldPending; } }
            internal Dictionary<uint, GunSoulWorldObject> Objects { get { return State.gunSoulWorldObjects; } }
            internal Dictionary<Peer, GunSoulWorldReceipt> Receipts { get { return owner.gunSoulWorldReceipts; } }
            internal List<GunSoulResetWire.Frame> Results { get { return owner.gunSoulRecoveryResults; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal uint Sequence { get { return owner.gunSoulSequence; } }
            internal uint CompletedSequence { get { return owner.gunSoulCompletedSequence; } }
            internal uint SentTopology { get { return owner.drillRoomSentSequence; } }
            internal uint AppliedTopology { get { return owner.drillRoomAppliedSequence; } }
            internal uint HistoryApplied { get { return State.HistoryApplied; } }
            internal bool NeedsClientRecovery { get { return owner.clientRecoveryRequired || owner.clientHostResumeRequired; } }
            internal bool WorldReady { get { return owner.gunSoulWorldRecoveryReady; } }
            internal bool ResetInProgress { get { return owner.gunSoulReset != null && owner.gunSoulReset.frame.phase < 3; } }
            internal bool ResetAllowsReceipt { get { return owner.gunSoulReset == null || owner.gunSoulReset.frame.phase == 3; } }
            internal bool PlanApplied(uint sequence) { return owner.gunSoulWorldAppliedPlans.Contains(sequence); }
            internal void Send(byte[] packet) { owner.SendWorldPacket(packet, owner.manualPeer); }
            internal bool RoomsReady(GunSoulResetWire.Frame frame, List<GunSoulResetWire.Step> steps)
            {
                return owner.GunSoulWorldRoomsReady(frame, steps);
            }
            internal void StartReplay(GunSoulWorldTransfer transfer, bool history) { State.StartReplay(owner, transfer, history); }
            internal void StartRoutine(IEnumerator routine) { owner.StartCoroutine(routine); }
            internal void StopRoutine(IEnumerator routine) { owner.StopCoroutine(routine); }

            internal void Retire(GunSoulResetWire.Step step)
            {
                GunSoulWorldObject item;
                if (!Objects.TryGetValue(step.objectId, out item)) return;
                if (item.value != null)
                {
                    if (step.spawnKind != 0) { item.value.SetActive(step.spawnKind == 2); return; }
                    foreach (IPlayerInteractable interactable in item.value.GetInterfacesInChildren<IPlayerInteractable>())
                    {
                        item.room.DeregisterInteractable(interactable);
                        RoomHandler.unassignedInteractableObjects.Remove(interactable);
                    }
                    var triggers = (Dictionary<int, RoomEventTriggerArea>)GunSoulTriggerMap.GetValue(item.room);
                    if (triggers != null)
                        foreach (IEventTriggerable trigger in item.value.GetInterfacesInChildren<IEventTriggerable>())
                            foreach (RoomEventTriggerArea area in triggers.Values) area.events.Remove(trigger);
                    item.value.SetActive(false);
                    UnityEngine.Object.Destroy(item.value);
                }
                Objects.Remove(step.objectId);
            }

            internal bool CanTickOnline
            {
                get { return owner.IsClient && owner.gunSoulWorldRecovering && !NeedsClientRecovery
                    && owner.mySlot != 0 && owner.sessionStarted && GameManager.HasInstance
                    && GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.IsLoadingLevel; }
            }
            internal void Protect() { owner.ProtectForRecovery(); }
            internal void TickOnlineWorld()
            {
                uint? topology = owner.GunSoulWorldRecoveryTopologyCut;
                owner.TickGunSoulWorldRecovery(NativeFloorReady(owner.currentFloorDescriptor),
                    topology.HasValue && owner.drillRoomAppliedSequence >= topology.Value);
            }
            internal bool AcceptsResult(GunSoulResetWire.Frame frame) { return owner.gunSoulOnlineReceipt.AcceptsWorldResult(frame, owner.mySlot); }
            internal bool IsOwnResult(GunSoulResetWire.Frame frame)
            {
                return frame.participant == owner.participantId && frame.deaths == owner.localVitals.deaths
                    && frame.sequence > State.PersonalSequence;
            }
            internal void CommitResult(GunSoulResetWire.Frame frame) { owner.gunSoulOnlineReceipt.CommitWorldResult(frame); }
            internal void MarkResultApplied() { owner.gunSoulOnlineReceipt.MarkOnlineResultApplied(); }

            internal bool RevivePlayer(PlayerController player, GunSoulResetWire.Frame result)
            {
                if (State.gunSoulOnlineRevivalFailed) return false;
                uint sequence = result.sequence;
                Vector3 position = new Vector3(result.cellX + 0.5f, result.cellY + 0.5f, -0.1f);
                GunSoulRecovery saved = owner.gunSoulWorldState.gunSoulOnlineRevival;
                if (saved == null)
                {
                    saved = new GunSoulRecovery {
                        waiting = true, pendingCursedMaximum = owner.localGunSoulCursedMaximum,
                        hollow = player.IsDarkSoulsHollow, cursedMaximum = player.healthHaver.CursedMaximum,
                        personalSequence = owner.gunSoulWorldProgress.PersonalSequence
                    };
                    owner.gunSoulWorldState.gunSoulOnlineRevival = saved;
                }
                if (owner.gunSoulRecoveryRevival != null && owner.gunSoulRecoveryRevival.failed)
                {
                    owner.gunSoulWorldState.gunSoulOnlineRevivalFailed = true;
                    return false;
                }
                uint applied;
                if (!owner.PrepareGunSoulRecoveryRevival(saved, owner.localVitals.deaths, owner.myFloor,
                    sequence, position, out applied)) return false;
                owner.gunSoulWorldState.gunSoulOnlineRevival = null;
                owner.localRecoveryVitals.ClearGunSoulWait();
                if (owner.coopProtectedPlayer == player && owner.coopProtectedPlayerId == player.GetInstanceID())
                    owner.clientRecoveryProgress.InheritCoopProtection(owner.coopSavedPreventDamage);
                owner.coopProtection.ClearIdentity();
                owner.SetLocalDowned(false);
                owner.teamCloneWaitSlot.ClearLocalWait();
                owner.heroSacrificeFlow.RevokeEligibility();
                owner.ReleaseGhostCorpse(owner.mySlot);
                owner.localVitals.health = player.healthHaver.GetCurrentHealth();
                owner.localVitals.maximum = player.healthHaver.GetMaxHealth();
                owner.localVitals.armor = player.healthHaver.Armor;
                owner.localVitals.flags = (byte)(player.IsFalling ? 2 : 0);
                owner.localVitals.sequence++;
                owner.localRecoveryVitals.RequestImmediateReport();
                owner.BeginLocalRecovery();
                owner.ProtectForRecovery();
                return true;
            }

            internal void MovePlayer(PlayerController player, GunSoulResetWire.Frame latest)
            {
                player.transform.position = new Vector3(latest.cellX + 0.5f, latest.cellY + 0.5f, -0.1f);
                player.Reinitialize();
                player.ForceChangeRoom(player.transform.position.GetAbsoluteRoom());
                GameManager.Instance.MainCameraController.ForceToPlayerPosition(player);
                if (owner.localDowned) owner.ApplyCoopDowningNative(player, null);
                Pixelator.Instance.FadeToBlack(0.5f, true);
            }
        }
    }
}
