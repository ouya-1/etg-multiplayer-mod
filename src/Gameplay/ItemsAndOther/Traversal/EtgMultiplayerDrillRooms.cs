using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class DrillRoomSentSequenceCore
    {
        private uint drillRoomSentSequence;

        internal uint Current { get { return drillRoomSentSequence; } }
        internal uint NextForEvent() { return unchecked(++drillRoomSentSequence); }
        internal void ResetForRoomClear() { drillRoomSentSequence = 0; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class DrillTransitionContext
        {
            public PaydayDrillItem Item;
            public RoomHandler Source, Target;
            public Dungeon Dungeon;
            public Chest Chest;
            public int ChestId;
            public Vector2 OriginalChestPosition;
            public Transform OriginalChestParent;
            public readonly List<Transform> MovedObjects = new List<Transform>();
            public readonly Dictionary<int, DrillParticipant> Participants = new Dictionary<int, DrillParticipant>();
            public bool ParticipantsInTarget;
            public bool LocalParticipating;
            public bool ClientLoopPlaying;
            public uint ClientLoopPlayingId;
            public GameObject ClientLoopEmitter;
            public bool LocalEntered;
            public bool LocalShrink;
            public bool LocalCameraHeld;
            public bool Detached;
            public bool Completed;
            public bool RemoteRequested;
            public GameObject DrillVfx;
            public readonly List<KeyValuePair<MonoBehaviour, Coroutine>> ChildCoroutines =
                new List<KeyValuePair<MonoBehaviour, Coroutine>>();
            public DrillRoomEvent? LastChestState;
            public DrillRoomOperation Operation;
        }

        private sealed class DrillTransitionIterator : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin plugin;
            public readonly DrillTransitionContext context;
            private readonly IEnumerator inner;
            public bool OwnsItem;
            private readonly bool root;
            private bool disposed;

            public DrillTransitionIterator(EtgMultiplayerPlugin plugin, DrillTransitionContext context, IEnumerator inner,
                bool root = true)
            {
                this.plugin = plugin;
                this.context = context;
                this.inner = inner;
                this.root = root;
            }

            public object Current
            {
                get
                {
                    IEnumerator child = inner.Current as IEnumerator;
                    return child == null ? inner.Current : new DrillTransitionIterator(plugin, context, child, false);
                }
            }

            public bool MoveNext()
            {
                DrillTransitionContext previous = plugin.activeDrillTransition;
                plugin.activeDrillTransition = context.Detached ? null : context;
                try
                {
                    bool moved = inner.MoveNext();
                    if (root && !context.Detached && context.Target != null)
                        plugin.PublishDrillRoomEvent(DrillRoomOperation.ChestState, context);
                    if (!moved) Dispose();
                    return moved;
                }
                finally { plugin.activeDrillTransition = previous; }
            }

            public void Reset() { inner.Reset(); }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                IDisposable disposable = inner as IDisposable;
                if (disposable != null) disposable.Dispose();
                if (root && !context.Completed && !context.Detached)
                    plugin.RecoverInterruptedDrillTransition(context);
                if (root) plugin.drillTransitions.Remove(this);
                if (root && context.Target != null) plugin.drillHostRooms.Remove(context.Target);
                if (OwnsItem && context.Item != null && context.Item.gameObject != null)
                    UnityEngine.Object.Destroy(context.Item.gameObject);
            }
        }

        private void RecoverInterruptedDrillTransition(DrillTransitionContext context)
        {
            if (context == null || context.Completed || IsClient || !hosting || !sessionStarted || applicationQuitting)
                return;
            if (context.Target != null)
                context.Target.CompletelyPreventLeaving = false;
            if (context.ParticipantsInTarget)
            {
                PublishDrillParticipants(DrillRoomOperation.ParticipantReturn, context);
                context.ParticipantsInTarget = false;
            }
            PublishDrillParticipants(DrillRoomOperation.ParticipantRelease, context);
            PublishDrillParticipants(DrillRoomOperation.ParticipantCameraRelease, context);
            if (context.Chest != null && context.Source != null)
            {
                if (context.OriginalChestParent != null)
                    context.Chest.transform.parent = context.OriginalChestParent;
                context.Chest.transform.position = new Vector3(
                    context.OriginalChestPosition.x, context.OriginalChestPosition.y, context.Chest.transform.position.z);
                if (context.Chest.specRigidbody != null)
                    context.Chest.specRigidbody.Reinitialize();
                if (!context.Source.IsRegistered(context.Chest))
                    context.Source.RegisterInteractable(context.Chest);
                PublishDrillRoomEvent(DrillRoomOperation.ChestState, context);
            }
            context.Completed = true;
            LogBoth("DRILL-RECOVER: restored interrupted drill transition and unlocked fallback room.");
        }

        private static readonly MethodInfo DrillExpandRoom = AccessTools.Method(typeof(PaydayDrillItem), "ExpandRoom");
        private static readonly MethodInfo DrillShrinkRoom = AccessTools.Method(typeof(PaydayDrillItem), "ShrinkRoom");
        private static readonly MethodInfo DrillMoveObject = AccessTools.Method(typeof(PaydayDrillItem), "MoveObjectBetweenRooms");
        private DrillTransitionContext activeDrillTransition;
        private readonly HashSet<DrillTransitionIterator> drillTransitions = new HashSet<DrillTransitionIterator>();
        private readonly Dictionary<RoomHandler, DrillTransitionContext> drillHostRooms =
            new Dictionary<RoomHandler, DrillTransitionContext>();
        private readonly Dictionary<int, DrillTransitionContext> drillClientRooms =
            new Dictionary<int, DrillTransitionContext>();
        // The dungeon keeps the target even after the coroutine removes it from drillHostRooms.
        private readonly HashSet<RoomHandler> drillCombatRooms = new HashSet<RoomHandler>();
        private RoomHandler pendingDrillTarget;
        private readonly List<DrillTransitionContext> pendingDrillChests = new List<DrillTransitionContext>();
        private float nextDrillChestRetry;
        private readonly Dictionary<uint, DrillRoomEvent> pendingDrillRoomEvents =
            new Dictionary<uint, DrillRoomEvent>();
        private readonly byte[] drillRoomAck = DrillRoomWire.BuildAcknowledgement(0, ProtocolRevision);
        private readonly List<DrillRoomEvent> drillRoomHistory = new List<DrillRoomEvent>();
        private readonly List<DrillTransitionContext> drillRoomStates = new List<DrillTransitionContext>();
        private DrillRoomEvent? drillReplayCreation;
        private readonly DrillRoomSentSequenceCore drillRoomSequence = new DrillRoomSentSequenceCore();
        private uint drillRoomSentSequence { get { return drillRoomSequence.Current; } }
        private uint drillRoomAppliedSequence;

        private void InstallDrillRoomHooks(Harmony harmony)
        {
            InstallTeleporterEyeHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Chest), "Interact", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillChestInteractPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PaydayDrillItem), "DoEffect"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillDoEffectPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PaydayDrillItem), "CanBeUsed"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillCanBeUsedPostfix"));
            foreach (string name in new string[] { "HandleSeamlessTransitionToCombatRoom", "HandleTransitionToFallbackCombatRoom" })
            {
                harmony.Patch(AccessTools.Method(typeof(PaydayDrillItem), name),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillTransitionPostfix"));
                Type iterator = null;
                foreach (Type nested in typeof(PaydayDrillItem).GetNestedTypes(BindingFlags.NonPublic))
                    if (nested.Name.StartsWith("<" + name + ">", StringComparison.Ordinal)) iterator = nested;
                harmony.Patch(AccessTools.Method(iterator, "MoveNext"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillParticipantTranspiler"));
            }
            foreach (MethodInfo method in new MethodInfo[] {
                AccessTools.Method(typeof(Dungeon), "RuntimeDuplicateChunk", new Type[] {
                    typeof(IntVector2), typeof(IntVector2), typeof(int), typeof(RoomHandler), typeof(bool) }),
                AccessTools.Method(typeof(Dungeon), "AddRuntimeRoom", new Type[] {
                    typeof(PrototypeDungeonRoom), typeof(Action<RoomHandler>), typeof(DungeonData.LightGenerationStyle) }) })
                harmony.Patch(method,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillRuntimeRoomCreatedPostfix"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillRuntimeRoomTranspiler"));
            harmony.Patch(DrillExpandRoom, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillRoomShapePostfix"));
            harmony.Patch(DrillShrinkRoom, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillRoomShapePostfix"));
        }

        public static void DrillTransitionPostfix(PaydayDrillItem __instance, RoomHandler __0, Chest __1,
            MethodBase __originalMethod, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            DrillTransitionContext context = new DrillTransitionContext {
                Item = __instance, Source = __0, Chest = __1, Dungeon = GameManager.Instance.Dungeon,
                RemoteRequested = plugin.drillRequest.MatchesRemote(__instance),
                ChestId = EnvironmentId(EnvironmentChest, __1), OriginalChestParent = __1.transform.parent,
                OriginalChestPosition = __1.transform.position,
                Operation = __originalMethod.Name == "HandleSeamlessTransitionToCombatRoom"
                    ? DrillRoomOperation.Duplicate : DrillRoomOperation.Fallback
            };
            GameManager manager = GameManager.Instance;
            if (plugin.IsLivingLocalRoomOccupant(manager.PrimaryPlayer) && manager.PrimaryPlayer.CurrentRoom == __0)
                context.Participants[0] = new DrillParticipant {
                    Identity = plugin.participantId, OriginalPosition = manager.PrimaryPlayer.transform.position,
                    Position = manager.PrimaryPlayer.transform.position
                };
            foreach (Peer peer in plugin.remotePlayers.Values)
                if (plugin.CoopSlotConnected(peer.assignedSlot) && plugin.ResolveRemoteRoom(peer) == __0)
                    context.Participants[peer.assignedSlot] = new DrillParticipant {
                        Identity = peer.participantId, OriginalPosition = peer.netPos, Position = peer.netPos
                    };
            DrillTransitionIterator wrapped = new DrillTransitionIterator(plugin, context, __result);
            wrapped.OwnsItem = plugin.drillRequest.MatchesRemote(__instance);
            plugin.drillTransitions.Add(wrapped);
            __result = wrapped;
        }

        public static void DrillRuntimeRoomCreatedPostfix(RoomHandler __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __result == null || __result.area == null) return;
            DrillTransitionContext context = plugin.activeDrillTransition;
            if (plugin.IsClient)
            {
                if (!plugin.drillReplayCreation.HasValue) return;
                DrillRoomEvent creation = plugin.drillReplayCreation.Value;
                if (creation.Operation != DrillRoomOperation.Duplicate && creation.Operation != DrillRoomOperation.Fallback)
                    return;
                if (__result.area.basePosition.x != creation.TargetX || __result.area.basePosition.y != creation.TargetY)
                    return;
            }
            else if (context == null || context.Target != null) return;

            plugin.drillCombatRooms.Add(__result);
            OnDrillRuntimeRoomCreated(__result);
            if (plugin.IsClient) return;
            context.Target = __result;
            plugin.drillHostRooms[__result] = context;
            plugin.drillRoomStates.Add(context);
            plugin.PublishDrillRoomEvent(context.Operation, context);
        }

        public static void DrillRoomShapePostfix(PaydayDrillItem __instance, RoomHandler __0, MethodBase __originalMethod)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillTransitionContext context;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || !plugin.drillHostRooms.TryGetValue(__0, out context) || context.Item != __instance) return;
            plugin.PublishDrillRoomEvent(__originalMethod.Name == "ExpandRoom"
                ? DrillRoomOperation.Expand : DrillRoomOperation.Shrink, context);
        }

        private void PublishDrillRoomEvent(DrillRoomOperation operation, DrillTransitionContext context,
            byte slot = 0, Guid participant = default(Guid), Vector2 playerPosition = default(Vector2))
        {
            RoomHandler source = context.Source, target = context.Target;
            Chest chest = context.Chest;
            Vector3 position = chest.transform.position;
            DrillChestFlags flags = chest.transform.parent == source.hierarchyParent ? DrillChestFlags.SourceParent
                : chest.transform.parent == target.hierarchyParent ? DrillChestFlags.TargetParent : 0;
            if (source.IsRegistered(chest)) flags |= DrillChestFlags.SourceRegistered;
            if (target.IsRegistered(chest)) flags |= DrillChestFlags.TargetRegistered;
            if (chest.IsLocked) flags |= DrillChestFlags.Locked;
            if (chest.PreventFuse) flags |= DrillChestFlags.PreventFuse;
            if (chest.majorBreakable.TemporarilyInvulnerable) flags |= DrillChestFlags.Invulnerable;
            if (position.GetAbsoluteRoom() == target) flags |= DrillChestFlags.InTarget;
            DrillRoomEvent value = new DrillRoomEvent {
                Operation = operation,
                SourceX = source.area.basePosition.x, SourceY = source.area.basePosition.y,
                TargetX = target.area.basePosition.x, TargetY = target.area.basePosition.y,
                Width = target.area.dimensions.x, Height = target.area.dimensions.y,
                ChestId = context.ChestId, ChestX = position.x, ChestY = position.y, ChestZ = position.z,
                ChestFlags = flags, Slot = slot, Participant = participant,
                PlayerX = playerPosition.x, PlayerY = playerPosition.y
            };
            if (operation == DrillRoomOperation.ChestState && context.LastChestState.HasValue)
            {
                DrillRoomEvent previous = context.LastChestState.Value;
                if (previous.ChestX == value.ChestX && previous.ChestY == value.ChestY
                    && previous.ChestZ == value.ChestZ && previous.ChestFlags == value.ChestFlags) return;
            }
            value.Sequence = drillRoomSequence.NextForEvent();
            context.LastChestState = value;
            if (value.Operation == DrillRoomOperation.ChestState && (flags & DrillChestFlags.InTarget) == 0
                && (flags & DrillChestFlags.SourceRegistered) != 0) context.Completed = true;
            drillRoomHistory.Add(value);
        }

        public static IEnumerable<CodeInstruction> DrillRuntimeRoomTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            ConstructorInfo vector = AccessTools.Constructor(typeof(IntVector2), new Type[] { typeof(int), typeof(int) });
            int vectorIndex = 0;
            int originIndex = __originalMethod.Name == "RuntimeDuplicateChunk"
                || __originalMethod.GetParameters()[0].ParameterType == typeof(IntVector2) ? 1 : 2;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.opcode == OpCodes.Call && Equals(copy.operand, vector) && ++vectorIndex == originIndex)
                {
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DrillInitializeDestination");
                }
                MethodInfo method = copy.operand as MethodInfo;
                if (copy.opcode == OpCodes.Call && method != null && method.DeclaringType == typeof(BraveUtility)
                    && method.Name == "MultidimensionalArrayResize" && method.IsGenericMethod
                    && method.GetGenericArguments()[0] == typeof(CellData))
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DrillResizeCells");
                yield return copy;
            }
        }

        public static void DrillInitializeDestination(ref IntVector2 target, int originalX, int originalY)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillRoomEvent? creation = plugin == null ? null : plugin.drillReplayCreation;
            target = creation.HasValue ? new IntVector2(creation.Value.TargetX, creation.Value.TargetY)
                : new IntVector2(originalX, originalY);
        }

        public static CellData[][] DrillResizeCells(CellData[][] cells, int oldWidth, int oldHeight, int newWidth, int newHeight)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillRoomEvent? creation = plugin == null ? null : plugin.drillReplayCreation;
            if (creation.HasValue)
            {
                DrillRoomEvent value = creation.Value;
                int padding = value.Operation == DrillRoomOperation.Duplicate ? 16
                    : value.Operation == DrillRoomOperation.CreepyEye ? 0 : 6;
                newWidth = Math.Max(oldWidth, value.TargetX + value.Width + padding);
                newHeight = Math.Max(oldHeight, value.TargetY + value.Height + padding);
            }
            return BraveUtility.MultidimensionalArrayResize(cells, oldWidth, oldHeight, newWidth, newHeight);
        }

        private void HandleDrillRoomEvent(byte[] packet)
        {
            if (packet[5] == (byte)DrillRoomOperation.Acknowledgement) return;
            DrillRoomEvent value = DrillRoomWire.Read(packet);
            if (value.Sequence > drillRoomAppliedSequence) pendingDrillRoomEvents[value.Sequence] = value;
            else SendDrillRoomAck();
        }

        private void SendDrillRoomAck()
        {
            WriteFloorsWire(drillRoomAck, 8, drillRoomAppliedSequence);
            SendWorldPacket(drillRoomAck, manualPeer);
        }

        private void HandleDrillRoomAcknowledgement(byte[] packet, Peer peer)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (!peer.drillRoomReplayStarted || sequence > drillRoomSentSequence) return;
            int acknowledged = (int)sequence;
            if (acknowledged <= peer.drillRoomAcknowledgedCursor) return;
            peer.drillRoomAcknowledgedCursor = acknowledged;
            peer.drillRoomReplayCursor = Math.Max(peer.drillRoomReplayCursor, acknowledged);
        }

        private void BeginDrillRoomReplay(Peer peer)
        {
            if (peer.drillRoomReplayStarted && !DrillRoomRecoveryActive(peer)) return;
            if (DrillRoomRecoveryActive(peer) && !GunSoulPeerWorldRecoveryReady(peer)) return;
            if (DrillRoomRecoveryActive(peer)) CompleteGunSoulPeerWorldRecovery(peer);
            peer.drillRoomRecoveryAttempt = Guid.Empty;
            peer.drillRoomReplayCut = drillRoomSentSequence;
            peer.drillRoomReplayStarted = true;
            for (int index = drillRoomStates.Count - 1; index >= 0; index--)
            {
                DrillTransitionContext context = drillRoomStates[index];
                DrillParticipant member;
                if (!context.Participants.TryGetValue(peer.assignedSlot, out member) || member.Identity != peer.participantId
                    || (member.State & DrillParticipantState.Entered) == 0
                    || (member.State & DrillParticipantState.InTarget) == 0 && !member.ReturnPending) continue;
                DrillRoomEvent restore = context.LastChestState.Value;
                restore.Operation = DrillRoomOperation.ParticipantRestore;
                restore.Sequence = drillRoomSequence.NextForEvent();
                restore.Slot = (byte)peer.assignedSlot;
                restore.Participant = member.Identity;
                restore.ParticipantState = member.State;
                restore.PlayerX = member.Position.x;
                restore.PlayerY = member.Position.y;
                drillRoomHistory.Add(restore);
                break;
            }
        }

        private bool DrillRoomRecoveryActive(Peer peer)
        {
            return peer.drillRoomReplayStarted && peer.drillRoomRecoveryAttempt != Guid.Empty
                && peer.drillRoomRecoveryAttempt == peer.admissionAttempt;
        }

        private void BeginDrillRoomRecovery(Peer peer)
        {
            peer.drillRoomRecoveryAttempt = peer.admissionAttempt;
            peer.drillRoomReplayCut = drillRoomSentSequence;
            peer.drillRoomReplayStarted = true;
        }

        private void TickDrillRooms()
        {
            TickTeleporterJournalPosition();
            if (!sessionStarted || (CheckpointLocalBlocked
                && !(IsClient && gunSoulWorldRecovering && clientCheckpointBarrier == null))) return;
            GameManager manager = GameManager.Instance;
            if (manager == null || manager.Dungeon == null || manager.IsLoadingLevel) return;
            if (!IsClient)
            {
                foreach (Peer peer in peers.Values)
                {
                    bool recovery = DrillRoomRecoveryActive(peer);
                    if (peer.assignedSlot <= 0 || !peer.drillRoomReplayStarted || peer.lastRx >= PeerTimeout
                        || (!recovery && (peer.loadedFloor != hostFloorCounter || peer.recoveryRequired))) continue;
                    if (peer.drillRoomReplayCursor > peer.drillRoomAcknowledgedCursor
                        && Time.unscaledTime >= peer.drillRoomRetryAt)
                    {
                        peer.drillRoomReplayCursor = peer.drillRoomAcknowledgedCursor;
                        peer.drillRoomRetryAt = Time.unscaledTime + 0.35f;
                    }
                    if (peer.drillRoomReplayCursor == peer.drillRoomAcknowledgedCursor)
                        peer.drillRoomRetryAt = Time.unscaledTime + 0.35f;
                    int limit = recovery ? (int)peer.drillRoomReplayCut : drillRoomHistory.Count;
                    for (int sent = 0; sent < 4 && peer.drillRoomReplayCursor < limit; sent++)
                    {
                        DrillRoomEvent replay = drillRoomHistory[peer.drillRoomReplayCursor];
                        if ((recovery || replay.Sequence <= peer.drillRoomReplayCut)
                            && replay.Operation >= DrillRoomOperation.ParticipantEnter
                            && replay.Operation <= DrillRoomOperation.ParticipantRestore)
                        {
                            replay.Operation = DrillRoomOperation.ChestState;
                            replay.ParticipantState = DrillParticipantState.None;
                        }
                        SendResult result = TrySendWorldPacketToPeer(DrillRoomWire.Build(replay, ProtocolRevision), peer.handle);
                        if (result != SendResult.Sent && result != SendResult.BufferConsumed) break;
                        peer.drillRoomReplayCursor++;
                    }
                }
                return;
            }
            // Apply this tick's newest state before binding a late chest. It may
            // already have returned home, without needing an intermediate VFX.
            ApplyNextDrillRoomEvent(manager);
            if (pendingDrillChests.Count != 0 && Time.unscaledTime >= nextDrillChestRetry)
            {
                nextDrillChestRetry = Time.unscaledTime + 0.25f;
                for (int i = pendingDrillChests.Count - 1; i >= 0; i--)
                    if (BindDrillChest(pendingDrillChests[i])) pendingDrillChests.RemoveAt(i);
            }
        }

        private void ApplyNextDrillRoomEvent(GameManager manager)
        {
            DrillRoomEvent value;
            if (!pendingDrillRoomEvents.TryGetValue(drillRoomAppliedSequence + 1, out value)) return;
            if (gunSoulWorldRecovering && value.Operation >= DrillRoomOperation.ParticipantEnter
                && value.Operation <= DrillRoomOperation.ParticipantRestore) return;
            if (value.Operation == DrillRoomOperation.CreepyEye)
            {
                RoomHandler eye = ReplayDrillTarget(value, manager.Dungeon, null, null);
                if (eye == null) return;
                TeleporterPositionTicket restore = pendingTeleporterJournalPosition;
                if (restore != null)
                {
                    IntVector2 journalCell = restore.snapshot.position.ToIntVector2(VectorConversions.Floor);
                    DungeonData data = manager.Dungeon.data;
                    if (data.CheckInBoundsAndValid(journalCell) && data[journalCell].type == CellType.FLOOR
                        && data[journalCell].parentRoom == eye)
                        StartCoroutine(RestoreTeleporterJournalPosition(restore));
                }
                pendingDrillRoomEvents.Remove(value.Sequence);
                drillRoomAppliedSequence = value.Sequence;
                SendDrillRoomAck();
                return;
            }
            Dungeon dungeon = manager.Dungeon;
            PaydayDrillItem drill;
            int key = NetworkRoomKey(new IntVector2(value.TargetX, value.TargetY));
            RoomHandler target;
            DrillTransitionContext context;
            if (value.Operation == DrillRoomOperation.Duplicate || value.Operation == DrillRoomOperation.Fallback)
            {
                RoomHandler source = null;
                foreach (RoomHandler room in dungeon.data.rooms)
                    if (room.area.basePosition.x == value.SourceX && room.area.basePosition.y == value.SourceY)
                    {
                        source = room;
                        break;
                    }
                drill = (PaydayDrillItem)PickupObjectDatabase.GetById(625);
                if (source == null || drill == null) return;
                target = ReplayDrillTarget(value, dungeon, source, drill);
                if (target == null) return;
                target.CompletelyPreventLeaving = true;
                Pathfinder.Instance.InitializeRegion(dungeon.data, target.area.basePosition, target.area.dimensions);
                context = new DrillTransitionContext {
                    Item = drill, Source = source, Target = target, ChestId = value.ChestId,
                    Operation = value.Operation,
                    OriginalChestPosition = new Vector2(value.ChestX, value.ChestY)
                };
                if (value.Operation == DrillRoomOperation.Duplicate)
                    foreach (string name in (string[])AccessTools.Field(typeof(PaydayDrillItem), "c_rewardRoomObjects").GetValue(drill))
                    {
                        Transform movedObject = source.hierarchyParent.Find(name);
                        if (movedObject != null) context.MovedObjects.Add(movedObject);
                    }
                drillClientRooms[key] = context;
            }
            else
            {
                if (!drillClientRooms.TryGetValue(key, out context) || context.ChestId != value.ChestId) return;
                target = context.Target;
                drill = context.Item;
                if (dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2(value.TargetX, value.TargetY)) != target) return;
                if (value.Operation == DrillRoomOperation.Expand || value.Operation == DrillRoomOperation.Shrink)
                    (value.Operation == DrillRoomOperation.Expand ? DrillExpandRoom : DrillShrinkRoom)
                        .Invoke(drill, new object[] { target });
            }
            bool inTarget = (value.ChestFlags & DrillChestFlags.InTarget) != 0;
            bool wasInTarget = context.LastChestState.HasValue
                && (context.LastChestState.Value.ChestFlags & DrillChestFlags.InTarget) != 0;
            if (inTarget != wasInTarget)
                foreach (Transform movedObject in context.MovedObjects)
                    DrillMoveObject.Invoke(drill, new object[] { movedObject,
                        inTarget ? context.Source : target, inTarget ? target : context.Source });

            context.LastChestState = value;
            // Replay can unlock the chest before the local entity exists.
            if ((value.ChestFlags & DrillChestFlags.Locked) == 0) StopClientDrillLoop(context, manager);
            if (context.Chest != null) ApplyDrillChest(context, wasInTarget);
            else if (!pendingDrillChests.Contains(context) && !BindDrillChest(context))
            {
                if (pendingDrillChests.Count == 0) nextDrillChestRetry = Time.unscaledTime + 0.25f;
                pendingDrillChests.Add(context);
            }
            if (value.Operation == DrillRoomOperation.ChestState && !inTarget
                && (value.ChestFlags & DrillChestFlags.SourceRegistered) != 0) context.Completed = true;
            if (value.Operation >= DrillRoomOperation.ParticipantEnter) ApplyDrillParticipant(value, context);
            pendingDrillRoomEvents.Remove(value.Sequence);
            drillRoomAppliedSequence = value.Sequence;
            SendDrillRoomAck();
        }

        private RoomHandler ReplayDrillTarget(DrillRoomEvent value, Dungeon dungeon, RoomHandler source, PaydayDrillItem drill)
        {
            if (pendingDrillTarget == null)
            {
                drillReplayCreation = value;
                try
                {
                    pendingDrillTarget = value.Operation == DrillRoomOperation.CreepyEye ? CreateTeleporterEyeRoom()
                        : value.Operation == DrillRoomOperation.Duplicate
                            ? dungeon.RuntimeDuplicateChunk(source.area.basePosition,
                                new IntVector2(value.Width, value.Height), 13, source, true)
                            : dungeon.AddRuntimeRoom(drill.GenericFallbackCombatRoom);
                }
                finally { drillReplayCreation = null; }
            }
            // Use the same lookup as GunSoulWorldRoomsReady. A returned but not
            // yet indexed room is not a completed cut; retry the lookup, not creation.
            RoomHandler room = pendingDrillTarget;
            IntVector2 origin = new IntVector2(value.TargetX, value.TargetY);
            if (room == null || room.area.basePosition != origin
                || dungeon.data.GetAbsoluteRoomFromPosition(origin) != room) return null;
            pendingDrillTarget = null;
            return room;
        }

        // Gun Soul shares one named stop across rooms. Null means it hasn't been posted yet.
        private static bool? StopClientDrillLoop(DrillTransitionContext context, GameManager manager, bool? namedStop = null)
        {
            if (!context.ClientLoopPlaying) return namedStop;
            uint playingId = context.ClientLoopPlayingId;
            GameObject emitter = context.ClientLoopEmitter;
            context.ClientLoopPlaying = false;
            context.ClientLoopPlayingId = 0;
            context.ClientLoopEmitter = null;

            bool current = emitter != null && manager != null && manager.gameObject == emitter;
            if (current && !namedStop.HasValue)
                namedStop = AkSoundEngine.PostEvent("Stop_OBJ_paydaydrill_loop_01", emitter) != 0;
            if (!current || namedStop != true) AkSoundEngine.StopPlayingID(playingId);
            return namedStop;
        }

        private bool BindDrillChest(DrillTransitionContext context)
        {
            if (StaticReferenceManager.AllChests == null) return false;
            foreach (Chest chest in StaticReferenceManager.AllChests)
            {
                if (chest == null || EnvironmentId(EnvironmentChest, chest) != context.ChestId) continue;
                context.Chest = chest;
                context.OriginalChestParent = chest.transform.parent;
                ApplyDrillChest(context, false);
                return true;
            }
            return false;
        }

        private void ApplyDrillChest(DrillTransitionContext context, bool wasInTarget)
        {
            DrillRoomEvent value = context.LastChestState.Value;
            Chest sourceChest = context.Chest;
            RoomHandler target = context.Target;
            PaydayDrillItem drill = context.Item;
            DrillChestFlags flags = value.ChestFlags;
            bool inTarget = (flags & DrillChestFlags.InTarget) != 0;
            if (inTarget && !wasInTarget)
            {
                Vector3 offset = (Vector3)AccessTools.Field(typeof(PaydayDrillItem), "m_baseChestOffset").GetValue(drill);
                if (sourceChest.name.Contains("_Red") || sourceChest.name.Contains("_Black"))
                    offset += (Vector3)AccessTools.Field(typeof(PaydayDrillItem), "m_largeChestOffset").GetValue(drill);
                context.DrillVfx = SpawnManager.SpawnVFX(drill.DrillVFXPrefab,
                    new Vector3(value.ChestX, value.ChestY, value.ChestZ) + offset, Quaternion.identity);
                tk2dBaseSprite sprite = context.DrillVfx.GetComponent<tk2dBaseSprite>();
                sprite.HeightOffGround = 1f;
                sprite.UpdateZDepth();
            }
            Transform parent = (flags & DrillChestFlags.SourceParent) != 0 ? context.Source.hierarchyParent
                : (flags & DrillChestFlags.TargetParent) != 0 ? target.hierarchyParent : context.OriginalChestParent;
            Vector3 position = new Vector3(value.ChestX, value.ChestY, value.ChestZ);
            bool moved = sourceChest.transform.position != position || sourceChest.transform.parent != parent;
            sourceChest.transform.position = position;
            sourceChest.transform.parent = parent;
            bool sourceRegistered = (flags & DrillChestFlags.SourceRegistered) != 0;
            if (context.Source.IsRegistered(sourceChest) != sourceRegistered)
            {
                if (sourceRegistered) context.Source.RegisterInteractable(sourceChest);
                else context.Source.DeregisterInteractable(sourceChest);
            }
            bool targetRegistered = (flags & DrillChestFlags.TargetRegistered) != 0;
            if (target.IsRegistered(sourceChest) != targetRegistered)
            {
                if (targetRegistered) target.RegisterInteractable(sourceChest);
                else target.DeregisterInteractable(sourceChest);
            }
            bool preventFuse = (flags & DrillChestFlags.PreventFuse) != 0;
            if (preventFuse && !sourceChest.PreventFuse) sourceChest.ForceKillFuse();
            sourceChest.PreventFuse = preventFuse;
            sourceChest.majorBreakable.TemporarilyInvulnerable = (flags & DrillChestFlags.Invulnerable) != 0;
            bool locked = (flags & DrillChestFlags.Locked) != 0;
            if (sourceChest.IsLocked != locked)
            {
                if (locked) sourceChest.IsLocked = true;
                else
                {
                    sourceChest.ForceUnlock();
                    if (context.DrillVfx != null)
                    {
                        tk2dBaseSprite sprite = context.DrillVfx.GetComponent<tk2dBaseSprite>();
                        drill.DisappearDrillPoof.SpawnAtPosition(sprite.WorldBottomLeft + new Vector2(-0.0625f, 0.25f),
                            0f, null, null, null, 3f);
                        UnityEngine.Object.Destroy(context.DrillVfx);
                        context.DrillVfx = null;
                    }
                    if (context.LocalParticipating)
                        AkSoundEngine.PostEvent("Play_OBJ_item_spawn_01", GameManager.Instance.gameObject);
                }
            }
            if (moved)
            {
                if (sourceChest.specRigidbody != null)
                {
                    sourceChest.specRigidbody.Reinitialize();
                    OnDrillObstacleReinitialized(sourceChest.specRigidbody);
                    if (inTarget && !wasInTarget)
                        PathBlocker.BlockRigidbody(sourceChest.specRigidbody, false);
                }
                if (sourceChest.sprite != null) sourceChest.sprite.UpdateZDepth();
            }
        }

        partial void ReleaseDrillRoomsOnDisconnect()
        {
            if (IsClient && sessionStarted && myFloor > 0 && GameManager.HasInstance
                && GameManager.Instance != null && !GameManager.Instance.IsFoyer)
            {
                pendingDrillRoomEvents.Clear();
                activeDrillTransition = null;
                drillReplayCreation = null;
                bool hadCameraHold = false;
                GameManager gm = GameManager.Instance;
                foreach (DrillTransitionContext context in drillClientRooms.Values)
                {
                    context.LocalShrink = false;
                    if (context.LocalCameraHeld) hadCameraHold = true;
                    StopClientDrillLoop(context, gm);
                    context.LocalCameraHeld = false;
                    context.LocalParticipating = false;
                }
                if (gm.PrimaryPlayer != null)
                    gm.PrimaryPlayer.ClearInputOverride("shrinkage");
                if (hadCameraHold && gm.MainCameraController != null
                    && !clientBossIntro && bossDeathView == null && !bossCameraLeaseApplied
                    && !bossHostManualCamera && !pastSceneActive && !minigameAuthority.IsActive
                    && !IsParallelPunchoutActive())
                {
                    gm.MainCameraController.SetManualControl(false, false);
                }
                return;
            }
            ClearDrillRooms();
        }

        private void ClearDrillRooms()
        {
            deferredTeleporterPosition.Cancel();
            IEnumerable<DrillTransitionContext> contexts = IsClient
                ? (IEnumerable<DrillTransitionContext>)drillClientRooms.Values : drillHostRooms.Values;
            foreach (DrillTransitionContext context in contexts)
            {
                if (context.LocalShrink)
                {
                    ApplyDrillParticipant(new DrillRoomEvent {
                        Operation = DrillRoomOperation.ParticipantRelease, Slot = IsClient ? mySlot : (byte)0,
                        Participant = participantId
                    }, context);
                }
                if (context.LocalCameraHeld) ApplyDrillParticipant(new DrillRoomEvent {
                    Operation = DrillRoomOperation.ParticipantCameraRelease, Slot = IsClient ? mySlot : (byte)0,
                    Participant = participantId
                }, context);
                if (context.DrillVfx != null) UnityEngine.Object.Destroy(context.DrillVfx);
                if (IsClient) StopClientDrillLoop(context, GameManager.HasInstance ? GameManager.Instance : null);
                else if (context.LocalParticipating && GameManager.HasInstance && GameManager.Instance != null)
                    AkSoundEngine.PostEvent("Stop_OBJ_paydaydrill_loop_01", GameManager.Instance.gameObject);
            }
            foreach (DrillTransitionIterator transition in new List<DrillTransitionIterator>(drillTransitions))
            {
                transition.context.Detached = true;
                foreach (KeyValuePair<MonoBehaviour, Coroutine> child in transition.context.ChildCoroutines)
                    if (child.Key != null && child.Value != null) child.Key.StopCoroutine(child.Value);
                if (transition.context.Dungeon != null) transition.context.Dungeon.StopCoroutine(transition);
                transition.Dispose();
            }
            drillTransitions.Clear();
            drillRequest.Clear();
            foreach (Peer peer in peers.Values)
            {
                peer.drillRoomReplayCursor = 0;
                peer.drillRoomAcknowledgedCursor = 0;
                peer.drillRoomRetryAt = 0f;
                peer.drillRoomReplayCut = 0;
                peer.drillRoomReplayStarted = false;
                peer.drillRoomRecoveryAttempt = Guid.Empty;
            }
            drillRoomHistory.Clear();
            drillRoomStates.Clear();
            pendingDrillRoomEvents.Clear();
            drillHostRooms.Clear();
            drillClientRooms.Clear();
            drillCombatRooms.Clear();
            pendingDrillTarget = null;
            pendingDrillChests.Clear();
            nextDrillChestRetry = 0f;
            activeDrillTransition = null;
            drillReplayCreation = null;
            drillRoomAppliedSequence = 0;
            drillRoomSequence.ResetForRoomClear();
        }

        static partial void OnDrillObstacleReinitialized(SpeculativeRigidbody obstacle);
        static partial void OnDrillRuntimeRoomCreated(RoomHandler room);
    }
}
