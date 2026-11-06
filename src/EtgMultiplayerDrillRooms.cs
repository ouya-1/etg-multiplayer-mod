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
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DrillTransitionContext
        {
            public PaydayDrillItem Item;
            public RoomHandler Source, Target;
            public Chest Chest;
            public int ChestId;
            public Transform OriginalChestParent;
            public readonly List<Transform> MovedObjects = new List<Transform>();
            public DrillRoomEvent? LastChestState;
            public DrillRoomOperation Operation;
        }

        private sealed class DrillTransitionIterator : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly DrillTransitionContext context;
            private readonly IEnumerator inner;

            public DrillTransitionIterator(EtgMultiplayerPlugin plugin, DrillTransitionContext context, IEnumerator inner)
            {
                this.plugin = plugin;
                this.context = context;
                this.inner = inner;
            }

            public object Current { get { return inner.Current; } }

            public bool MoveNext()
            {
                DrillTransitionContext previous = plugin.activeDrillTransition;
                plugin.activeDrillTransition = context;
                try
                {
                    bool moved = inner.MoveNext();
                    if (context.Target != null) plugin.PublishDrillRoomEvent(DrillRoomOperation.ChestState, context);
                    return moved;
                }
                finally { plugin.activeDrillTransition = previous; }
            }

            public void Reset() { inner.Reset(); }
            public void Dispose()
            {
                IDisposable disposable = inner as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private static readonly MethodInfo DrillExpandRoom = AccessTools.Method(typeof(PaydayDrillItem), "ExpandRoom");
        private static readonly MethodInfo DrillShrinkRoom = AccessTools.Method(typeof(PaydayDrillItem), "ShrinkRoom");
        private static readonly MethodInfo DrillMoveObject = AccessTools.Method(typeof(PaydayDrillItem), "MoveObjectBetweenRooms");
        private DrillTransitionContext activeDrillTransition;
        private readonly Dictionary<RoomHandler, DrillTransitionContext> drillHostRooms =
            new Dictionary<RoomHandler, DrillTransitionContext>();
        private readonly Dictionary<int, DrillTransitionContext> drillClientRooms =
            new Dictionary<int, DrillTransitionContext>();
        private readonly SortedDictionary<uint, DrillRoomEvent> pendingDrillRoomEvents =
            new SortedDictionary<uint, DrillRoomEvent>();
        private DrillRoomEvent? drillReplayCreation;
        private uint drillRoomSentSequence, drillRoomAppliedSequence;

        private void InstallDrillRoomHooks(Harmony harmony)
        {
            foreach (string name in new string[] { "HandleSeamlessTransitionToCombatRoom", "HandleTransitionToFallbackCombatRoom" })
                harmony.Patch(AccessTools.Method(typeof(PaydayDrillItem), name),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillTransitionPostfix"));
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
                Item = __instance, Source = __0, Chest = __1,
                ChestId = EnvironmentId(EnvironmentChest, __1), OriginalChestParent = __1.transform.parent,
                Operation = __originalMethod.Name == "HandleSeamlessTransitionToCombatRoom"
                    ? DrillRoomOperation.Duplicate : DrillRoomOperation.Fallback
            };
            __result = new DrillTransitionIterator(plugin, context, __result);
        }

        public static void DrillRuntimeRoomCreatedPostfix(RoomHandler __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillTransitionContext context = plugin == null ? null : plugin.activeDrillTransition;
            if (context == null) return;
            context.Target = __result;
            plugin.drillHostRooms[__result] = context;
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

        private void PublishDrillRoomEvent(DrillRoomOperation operation, DrillTransitionContext context)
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
                ChestFlags = flags
            };
            if (operation == DrillRoomOperation.ChestState && context.LastChestState.HasValue)
            {
                DrillRoomEvent previous = context.LastChestState.Value;
                if (previous.ChestX == value.ChestX && previous.ChestY == value.ChestY
                    && previous.ChestZ == value.ChestZ && previous.ChestFlags == value.ChestFlags) return;
            }
            value.Sequence = ++drillRoomSentSequence;
            context.LastChestState = value;
            BroadcastWorldPacket(DrillRoomWire.Build(value, ProtocolRevision));
        }

        public static IEnumerable<CodeInstruction> DrillRuntimeRoomTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            ConstructorInfo vector = AccessTools.Constructor(typeof(IntVector2), new Type[] { typeof(int), typeof(int) });
            int vectorIndex = 0;
            int originIndex = __originalMethod.Name == "RuntimeDuplicateChunk" ? 1 : 2;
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
                int padding = value.Operation == DrillRoomOperation.Duplicate ? 16 : 6;
                newWidth = Math.Max(oldWidth, value.TargetX + value.Width + padding);
                newHeight = Math.Max(oldHeight, value.TargetY + value.Height + padding);
            }
            return BraveUtility.MultidimensionalArrayResize(cells, oldWidth, oldHeight, newWidth, newHeight);
        }

        private void HandleDrillRoomEvent(byte[] packet)
        {
            DrillRoomEvent value = DrillRoomWire.Read(packet);
            if (value.Sequence > drillRoomAppliedSequence) pendingDrillRoomEvents[value.Sequence] = value;
        }

        private void TickDrillRooms()
        {
            if (!IsClient || !sessionStarted || CheckpointLocalBlocked) return;
            GameManager manager = GameManager.Instance;
            if (manager == null || manager.Dungeon == null || manager.IsLoadingLevel) return;
            DrillRoomEvent value;
            if (!pendingDrillRoomEvents.TryGetValue(drillRoomAppliedSequence + 1, out value)) return;
            Dungeon dungeon = manager.Dungeon;
            PaydayDrillItem drill = (PaydayDrillItem)PickupObjectDatabase.GetById(625);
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
                if (source == null) return;
                Chest chest = null;
                foreach (Chest candidate in StaticReferenceManager.AllChests)
                    if (candidate != null && EnvironmentId(EnvironmentChest, candidate) == value.ChestId)
                    {
                        chest = candidate;
                        break;
                    }
                if (chest == null) return;
                drillReplayCreation = value;
                try
                {
                    target = value.Operation == DrillRoomOperation.Duplicate
                        ? dungeon.RuntimeDuplicateChunk(source.area.basePosition,
                            new IntVector2(value.Width, value.Height), 13, source, true)
                        : dungeon.AddRuntimeRoom(drill.GenericFallbackCombatRoom);
                }
                finally { drillReplayCreation = null; }
                target.CompletelyPreventLeaving = true;
                Pathfinder.Instance.InitializeRegion(dungeon.data, target.area.basePosition, target.area.dimensions);
                context = new DrillTransitionContext {
                    Item = drill, Source = source, Target = target, Chest = chest, ChestId = value.ChestId,
                    OriginalChestParent = chest.transform.parent, Operation = value.Operation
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
                if (!drillClientRooms.TryGetValue(key, out context)) return;
                target = context.Target;
                if (value.Operation == DrillRoomOperation.Expand || value.Operation == DrillRoomOperation.Shrink)
                    (value.Operation == DrillRoomOperation.Expand ? DrillExpandRoom : DrillShrinkRoom)
                        .Invoke(drill, new object[] { target });
            }
            Chest sourceChest = context.Chest;
            DrillChestFlags flags = value.ChestFlags;
            bool inTarget = (flags & DrillChestFlags.InTarget) != 0;
            bool wasInTarget = context.LastChestState.HasValue
                && (context.LastChestState.Value.ChestFlags & DrillChestFlags.InTarget) != 0;
            if (inTarget != wasInTarget)
                foreach (Transform movedObject in context.MovedObjects)
                    DrillMoveObject.Invoke(drill, new object[] { movedObject,
                        inTarget ? context.Source : target, inTarget ? target : context.Source });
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
                else sourceChest.ForceUnlock();
            }
            if (moved)
            {
                if (sourceChest.specRigidbody != null)
                {
                    sourceChest.specRigidbody.Reinitialize();
                    if (inTarget && !wasInTarget)
                        PathBlocker.BlockRigidbody(sourceChest.specRigidbody, false);
                }
                if (sourceChest.sprite != null) sourceChest.sprite.UpdateZDepth();
            }
            context.LastChestState = value;
            pendingDrillRoomEvents.Remove(value.Sequence);
            drillRoomAppliedSequence = value.Sequence;
        }

        private void ClearDrillRooms()
        {
            pendingDrillRoomEvents.Clear();
            drillHostRooms.Clear();
            drillClientRooms.Clear();
            activeDrillTransition = null;
            drillReplayCreation = null;
            drillRoomSentSequence = drillRoomAppliedSequence = 0;
        }
    }
}
