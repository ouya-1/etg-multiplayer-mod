using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Pathfinding;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DrillTransitionContext
        {
            public PaydayDrillItem Item;
            public RoomHandler Source;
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
                try { return inner.MoveNext(); }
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
        private DrillTransitionContext activeDrillTransition;
        private readonly Dictionary<RoomHandler, DrillTransitionContext> drillHostRooms =
            new Dictionary<RoomHandler, DrillTransitionContext>();
        private readonly Dictionary<int, RoomHandler> drillClientRooms = new Dictionary<int, RoomHandler>();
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

        public static void DrillTransitionPostfix(PaydayDrillItem __instance, RoomHandler __0,
            MethodBase __originalMethod, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            DrillTransitionContext context = new DrillTransitionContext {
                Item = __instance, Source = __0,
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
            plugin.drillHostRooms[__result] = context;
            plugin.PublishDrillRoomEvent(context.Operation, context.Source, __result);
        }

        public static void DrillRoomShapePostfix(PaydayDrillItem __instance, RoomHandler __0, MethodBase __originalMethod)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DrillTransitionContext context;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || !plugin.drillHostRooms.TryGetValue(__0, out context) || context.Item != __instance) return;
            plugin.PublishDrillRoomEvent(__originalMethod.Name == "ExpandRoom"
                ? DrillRoomOperation.Expand : DrillRoomOperation.Shrink, context.Source, __0);
        }

        private void PublishDrillRoomEvent(DrillRoomOperation operation, RoomHandler source, RoomHandler target)
        {
            BroadcastWorldPacket(DrillRoomWire.Build(new DrillRoomEvent {
                Operation = operation, Sequence = ++drillRoomSentSequence,
                SourceX = source.area.basePosition.x, SourceY = source.area.basePosition.y,
                TargetX = target.area.basePosition.x, TargetY = target.area.basePosition.y,
                Width = target.area.dimensions.x, Height = target.area.dimensions.y
            }, ProtocolRevision));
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
                drillClientRooms[key] = target;
            }
            else
            {
                if (!drillClientRooms.TryGetValue(key, out target)) return;
                (value.Operation == DrillRoomOperation.Expand ? DrillExpandRoom : DrillShrinkRoom)
                    .Invoke(drill, new object[] { target });
            }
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
