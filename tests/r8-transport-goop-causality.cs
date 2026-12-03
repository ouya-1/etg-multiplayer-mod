using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool goopNativeInstalling;
        private long goopNativeAgeBoxSkips;
        private int goopPrimitiveDepth, goopTransformDepth, goopAddPointsDepth, goopAddPositionDepth,
            goopForceClearDepth, goopCellReplayGuard;
        private static DeadlyDeadlyGoopManager goopTimedRectScope;
        private bool goopRemoveCellPublishable, goopForceClearPublishable, goopAddPointsAuthority;
        private long goopLocalAuthorRejects, goopCellApplySuppressed, goopCellInstallSuppressed,
            goopCellNestedAddPos, goopNativeCellAdds, goopCellAddArgs, goopNativeCellRemoves,
            goopCellRmReadd, goopCellRmOp4, goopCellRmForceClear, goopCellRmOther,
            goopCellRmAbsent, goopCellRmBulkSnapshot, goopNativeCellForceClears;
        private int observedAddPrefixDepth, observedAddPrefixCalls;
#if GOOP_DEPTH_FINALIZERS
        private long goopNativeCellAddPointsCalls, goopNativeReads, goopTransformUnknowns;
#endif

        private static EtgMultiplayerPlugin CausalClient()
        {
            DeadlyDeadlyGoopManager.ClearPerLevelData();
            EtgMultiplayerPlugin client = Client();
            Instance = client;
            Time.frameCount = 100;
#if !GOOP_TYPED_ADAPTER
            goopLens.frameGooped = typeof(DeadlyDeadlyGoopManager.GoopPositionData).GetField("frameGooped");
            goopLens.remainingLifespan = typeof(DeadlyDeadlyGoopManager.GoopPositionData).GetField("remainingLifespan");
            goopLens.setDirty = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "SetDirty");
            goopLens.addPosition = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopedPosition");
            goopLens.removePosition = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "RemoveGoopedPosition", new Type[] { typeof(IntVector2) });
            goopLens.igniteCell = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "IgniteCell");
#if GOOP_OBSERVED_ADD
            Type dataType = typeof(DeadlyDeadlyGoopManager.GoopPositionData);
            goopLens.lifespanOverridden = AccessTools.Field(dataType, "lifespanOverridden");
            goopLens.fireOutro = AccessTools.Field(dataType, "HasPlayedFireOutro");
            goopLens.hasBeenFrozen = AccessTools.Field(dataType, "hasBeenFrozen");
            goopLens.lastSourceId = AccessTools.Field(dataType, "lastSourceID");
            goopLens.readAddRefreshFast = BuildGoopAddRefreshReader(goopLens, dataType);
            if (goopLens.readAddRefreshFast == null) throw new InvalidOperationException("Native Add refresh reader did not bind.");
#endif
#endif
            return client;
        }

        private static GoopOpWire CellOp(ulong id, byte kind, IntVector2 cell, ushort definition = 0)
        {
            return new GoopOpWire { opId = id, kind = kind, definitionIndex = definition,
                ax = cell.x, ay = cell.y, remainingTicks = GoopWire.EternalRemainingTicks };
        }

        private static void TimedPartial(byte removal, bool secondManager, bool lostFirst)
        {
            EtgMultiplayerPlugin client = CausalClient();
            DeadlyDeadlyGoopManager oldManager = DeadlyDeadlyGoopManager.Current;
            DeadlyDeadlyGoopManager newManager = secondManager ? new DeadlyDeadlyGoopManager() : oldManager;
            if (secondManager) client.goopDefinitions.Add(newManager.goopDefinition);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.hosting = true;
            host.goopDefinitions.AddRange(client.goopDefinitions);
            IntVector2 fresh = new IntVector2(4, 4), stale = new IntVector2(5, 4);
            BraveTime.scaledTime = 10f;
            GoopRecord(host, oldManager, GoopWire.OpCircle, 1.125f, 1f, .4f, 0f, 0f, -1, false);
            if (!lostFirst) client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 0, 1, 1, false));
            if (!lostFirst) oldManager.Cells[stale].IsFrozen = true;
            BraveTime.scaledTime = 11f;
            if (removal == GoopWire.OpRemoveCircle)
                GoopRecord(host, oldManager, removal, 1.125f, 1f, .4f, 0f, 0f, -1, false);
            else
                GoopRecordCell(host, removal == GoopWire.OpForceClearCell ? null : oldManager, removal,
                    removal == GoopWire.OpForceClearCell ? 1 : fresh.x,
                    removal == GoopWire.OpForceClearCell ? 1 : fresh.y, 0f);
            if (lostFirst)
            {
                BraveTime.scaledTime = 12f;
                byte[] earlyRemoval = host.BuildGoopOps(host.goopJournal, 1, 1, 2, false);
                uint earlySequence;
                List<GoopOpWire> earlyOps;
                GoopWireError earlyError;
                bool liveCreation = GoopWire.TryReadOps(host.BuildGoopOps(host.goopJournal, 0, 1, 1, true),
                    ProtocolRevision, 2, out earlySequence, out earlyOps, out earlyError)
                    && earlyOps.Count == 1 && earlyOps[0].remainingTicks != GoopWire.MissingRemainingTicks;
                client.ReceiveAndDrain(earlyRemoval);
                Check(liveCreation && client.goopUnresolvedOpIds.Contains(1)
                    && client.goopUnresolvedOpIds.Contains(2) && !client.IsGoopOpApplied(2)
                    && oldManager.Cells.Count == 0 && client.appliedGoopOpPrefix == 0,
                    "R8 #860 exact order live Add1 age retained; Remove2 waits before Add3 "
                        + "kind=" + removal + " crossManager=" + secondManager);
            }
            BraveTime.scaledTime = lostFirst ? 12f : 13.9f;
            GoopRecord(host, newManager, GoopWire.OpCircle, 1f, 1f, .125f, 0f, 0f, 33, false);
            client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 2, 1, 3, false));
            Console.WriteLine("R8_TRACE add3 kind=" + removal + " cross=" + secondManager + " lost=" + lostFirst
                + " cells=" + newManager.Cells.Count + " causal=" + client.goopCellCreations.Count
                + " hasNewer=" + client.GoopHasNewerCellCreation(fresh, 2)
                + " faults=" + client.goopOpApplyFaults);
            DeadlyDeadlyGoopManager.GoopPositionData newest = newManager.Cells[fresh];
            newest.remainingLifespan = 1.75f;
            newest.IsFrozen = true;
            newManager.Dirty.Clear();
            oldManager.Dirty.Clear();
            BraveTime.scaledTime = lostFirst ? 12.5f : 14.1f;
            client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, lostFirst ? 0 : 1,
                lostFirst ? 3 : 2, 2, true));
            string label = "kind=" + removal + " crossManager=" + secondManager + " lostFirst=" + lostFirst;
            Check(newManager.Cells.ContainsKey(fresh) && ReferenceEquals(newManager.Cells[fresh], newest)
                && newest.remainingLifespan == 1.75f && newest.IsFrozen && newest.lastSourceID == 33,
                "R8 preserve actual new cell and its age " + label);
            DeadlyDeadlyGoopManager owner;
            Check(DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(fresh, out owner)
                && ReferenceEquals(owner, newManager), "R8 preserve global owner " + label);
            bool deleteStale = removal != GoopWire.OpRemoveCell;
            Check(oldManager.Cells.ContainsKey(stale) == !deleteStale,
                "R8 native deletion clears only intended old remainder " + label);
            Check(!newManager.Dirty.Contains(fresh), "R8 protected cell has no deletion dirty side effect " + label);
            if (deleteStale)
                Check(!DeadlyDeadlyGoopManager.allGoopPositionMap.ContainsKey(stale)
                    && oldManager.Dirty.Contains(stale) && oldManager.m_dirtyFlags[0, 0],
                    "R8 old remainder global map and native dirty flag removed " + label);
            if (ReferenceEquals(oldManager, newManager) && deleteStale)
                Check(newest.neighborGoopData[0] == null && (newest.NeighborsAsInt & 128) == 0,
                    "R8 native removal updates surviving neighbor " + label);
            Check(client.appliedGoopOpPrefix == 3 && client.goopUnresolvedOpIds.Count == 0,
                "R8 actual operations settle after geometry " + label);
            client.Receive(4, true, CellOp(4, GoopWire.OpForceClearCell, new IntVector2(1, 1)));
            Check(!newManager.Cells.ContainsKey(fresh) && !DeadlyDeadlyGoopManager.allGoopPositionMap.ContainsKey(fresh),
                "R8 legitimate later world-cell deletion remains native " + label);
            Check(client.goopAddPositionDepth == 0 && client.goopForceClearDepth == 0
                && client.goopJournal.Count == 0,
                "R8 combined capture and causal hooks balance depths without client publications " + label);
        }

        private static void FailedAndRefreshedCreation()
        {
            IntVector2 cell = new IntVector2(4, 4);
            EtgMultiplayerPlugin client = CausalClient();
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
            client.Receive(1, false, CellOp(1, GoopWire.OpAddCell, cell));
            object original = manager.Cells[cell];
            GameManager.Instance.Dungeon.data.cell.forceDisallowGoop = true;
            DeadlyDeadlyGoopManager rejected = new DeadlyDeadlyGoopManager();
            client.goopDefinitions.Add(rejected.goopDefinition);
            client.Receive(3, false, CellOp(3, GoopWire.OpAddCell, cell, 1));
            Check(!rejected.Cells.ContainsKey(cell) && ReferenceEquals(manager.Cells[cell], original),
                "R8 rejected cross-manager add does not claim existing cell");
            client.Receive(2, true, CellOp(2, GoopWire.OpRemoveCell, cell));
            Check(!manager.Cells.ContainsKey(cell), "R8 failed new add does not suppress old delete");
            GameManager.Instance.Dungeon.data.cell.forceDisallowGoop = false;

            client = CausalClient(); manager = DeadlyDeadlyGoopManager.Current;
            client.Receive(1, false, CellOp(1, GoopWire.OpAddCell, cell));
            original = manager.Cells[cell];
            manager.Cells[cell].remainingLifespan = 1f;
            client.Receive(3, false, CellOp(3, GoopWire.OpAddCell, cell));
            Check(ReferenceEquals(manager.Cells[cell], original) && manager.Cells[cell].frameGooped == 100,
                "R8 same-frame refresh keeps original object and frame");
            client.Receive(2, true, CellOp(2, GoopWire.OpRemoveCell, cell));
            Check(manager.Cells.ContainsKey(cell), "R8 successful refresh protects against old deletion");
            client = CausalClient(); manager = DeadlyDeadlyGoopManager.Current;
            client.Receive(1, false, CellOp(1, GoopWire.OpAddCell, cell));
            client.Receive(3, false, CellOp(3, GoopWire.OpAddCell, cell));
            manager.goopDefinition.usesLifespan = true;
            GoopOpWire older = CellOp(2, GoopWire.OpAddCell, cell);
            older.remainingTicks = GoopWire.TicksPerSecond;
            float before = manager.Cells[cell].remainingLifespan;
            client.GoopNativeAgeCells(manager, older, 1f, 2f);
            Check(manager.Cells[cell].remainingLifespan == before, "R8 replay age cannot shorten newer same-frame refresh");
#if GOOP_TYPED_ADAPTER
            var retained = manager.Cells[cell];
            Check(client.GoopHasNewerCellCreation(cell, 1) && ReferenceEquals(manager.Cells[cell], retained),
                "R8 retained native cell keeps its causal identity");
            manager.Cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData(cell, manager.Cells, 0f);
            Check(!client.GoopHasNewerCellCreation(cell, 1) && client.goopCellCreations.Count == 0,
                "R8 same-key replacement drops stale native identity");
#endif
            manager.Cells.Clear();
            manager.m_goopedPositions.Clear();
            DeadlyDeadlyGoopManager.allGoopPositionMap.Clear();
            Check(!client.GoopHasNewerCellCreation(cell, 1), "R8 replaced native map cell drops stale causal reference");
            client.Receive(4, false, CellOp(4, GoopWire.OpAddCell, cell));
            client.PublishGoopBaselineCut(4);
            Check(client.goopCellCreations.Count == 0 && client.appliedGoopOpPrefix == 4,
                "R8 actual baseline publication clears prior causal ownership");
            client.Receive(5, false, CellOp(5, GoopWire.OpAddCell, cell));
            client.GoopReplayCellRemove(manager, cell);
            Check(client.goopCellCreations.Count == 0 && !manager.Cells.ContainsKey(cell),
                "R8 native deletion outside network replay releases causal cell");
            client.Receive(6, false, CellOp(6, GoopWire.OpAddCell, cell));
            DeadlyDeadlyGoopManager.ClearPerLevelData();
            Check(client.goopCellCreations.Count == 0, "R8 native level clear releases causal cache");
            Check(client.goopApplyingOpId == 0 && !client.goopApplyingCreation && !client.applyingNetworkGoop,
                "R8 application context released after native operations");

            foreach (bool eternal in new bool[] { false, true })
            {
                client = CausalClient(); manager = DeadlyDeadlyGoopManager.Current;
                manager.goopDefinition.eternal = eternal;
                client.Receive(1, false, CellOp(1, GoopWire.OpAddCell, cell));
                if (!eternal) manager.Cells[cell].frameGooped = 200;
                rejected = new DeadlyDeadlyGoopManager();
                client.goopDefinitions.Add(rejected.goopDefinition);
                client.Receive(3, false, CellOp(3, GoopWire.OpAddCell, cell, 1));
                Check(!rejected.Cells.ContainsKey(cell) && !client.GoopHasNewerCellCreation(cell, 2),
                    "R8 native eternal/frame rejection does not claim creation eternal=" + eternal);
                client.Receive(2, true, CellOp(2, GoopWire.OpRemoveCell, cell));
                Check(!manager.Cells.ContainsKey(cell), "R8 rejection preserves legitimate old deletion eternal=" + eternal);
            }

            client = CausalClient(); manager = DeadlyDeadlyGoopManager.Current;
            client.Receive(1, false, CellOp(1, GoopWire.OpAddCell, cell));
            manager.Cells[cell].remainingLifespan = .5f;
            client.Receive(3, false, CellOp(3, GoopWire.OpAddCell, cell));
            client.Receive(2, true, CellOp(2, GoopWire.OpRemoveCell, cell));
            Check(manager.Cells.ContainsKey(cell) && manager.Cells[cell].remainingLifespan == 2f,
                "R8 fade-tail refresh dirties and protects the actual cell");

            client = CausalClient(); manager = DeadlyDeadlyGoopManager.Current;
            client.goopSnapshotRequired = true;
            client.clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
            GoopOpWire live = new GoopOpWire { opId = 3, kind = GoopWire.OpCircle,
                ax = 1f, ay = 1f, bx = .125f, remainingTicks = GoopWire.EternalRemainingTicks };
            client.Receive(3, false, live);
            Check(manager.Cells.ContainsKey(cell) && client.IsGoopOpApplied(3)
                && client.goopUnresolvedOpIds.Contains(1) && client.goopUnresolvedOpIds.Contains(2),
                "R8 new native terrain still crosses unrelated holes and baseline installation");
        }

        private static void ExactRemoveAddReplayOrder()
        {
            EtgMultiplayerPlugin client = CausalClient();
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.hosting = true;
            host.goopDefinitions.Add(manager.goopDefinition);
            IntVector2 overlap = new IntVector2(4, 4), oldRemainder = new IntVector2(5, 4);
            BraveTime.scaledTime = 10f;
            GoopRecord(host, manager, GoopWire.OpCircle, 1.125f, 1f, .4f, 0f, 0f, 11, false);
            Time.frameCount = 99;
            manager.AddGoopCircle(new Vector2(1.125f, 1f), .4f, 11, true, -1);
            Check(manager.Cells.ContainsKey(overlap) && manager.Cells.ContainsKey(oldRemainder)
                && client.goopJournal.Count == 0,
                "R8 exact order seeds native old terrain without admitting its missing op");

            BraveTime.scaledTime = 11f;
            GoopRecord(host, manager, GoopWire.OpRemoveCircle, 1.125f, 1f, .4f, 0f, 0f, -1, false);
            client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 1, 1, 2, false));
            Check(client.goopUnresolvedOpIds.Contains(1) && client.goopUnresolvedOpIds.Contains(2)
                && client.appliedGoopOpPrefix == 0 && manager.Cells.ContainsKey(overlap)
                && manager.Cells.ContainsKey(oldRemainder),
                "R8 exact order Remove2 arrives first and waits without touching existing terrain");

            BraveTime.scaledTime = 13.9f;
            GoopRecord(host, manager, GoopWire.OpCircle, 1f, 1f, .125f, 0f, 0f, 33, false);
            client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 2, 1, 3, false));
            DeadlyDeadlyGoopManager.GoopPositionData newest = manager.Cells[overlap];
            Check(newest.lastSourceID == 33 && newest.frameGooped == Time.frameCount
                && client.IsGoopOpApplied(3) && !client.IsGoopOpApplied(1) && !client.IsGoopOpApplied(2),
                "R8 exact order Add3 applies live before either replayed older operation");

            BraveTime.scaledTime = 14.1f;
            byte[] replay = host.BuildGoopOps(host.goopJournal, 0, 2, 2, true);
            client.ReceiveAndDrain(replay);
            Check(manager.Cells.ContainsKey(overlap) && ReferenceEquals(manager.Cells[overlap], newest)
                && newest.lastSourceID == 33,
                "R8 exact replay Add1 preserves the newer A-overlap cell");
            Check(!manager.Cells.ContainsKey(oldRemainder)
                && !DeadlyDeadlyGoopManager.allGoopPositionMap.ContainsKey(oldRemainder)
                && manager.Dirty.Contains(oldRemainder),
                "R8 exact replay Remove2 deletes the old B remainder through native removal");
            DeadlyDeadlyGoopManager owner;
            Check(DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(overlap, out owner)
                && ReferenceEquals(owner, manager) && client.appliedGoopOpPrefix == 3
                && client.goopUnresolvedOpIds.Count == 0,
                "R8 exact order retains world owner and settles original operation ids");
            Console.WriteLine("R8_EXACT_REMOVE_ADD_REPLAY_ORDER operations=Remove2,Add3,replay:Add1/Remove2"
                + " partialGeometry=true nativeUnityExecution=false");
        }

        public static int RunCausalCases(string scopeNegativeControl)
        {
            Harmony harmony = new Harmony("etgm.r8.goop-causality");
            Type plugin = typeof(EtgMultiplayerPlugin), manager = typeof(DeadlyDeadlyGoopManager);
            harmony.Patch(AccessTools.Method(manager, "SetDirty"),
                postfix: new HarmonyMethod(plugin.GetMethod("RecordNativeDirty")));
#if GOOP_DEPTH_FINALIZERS
            harmony.Patch(AccessTools.Method(manager, "AddGoopedPosition"),
                prefix: new HarmonyMethod(typeof(GoopAddPositionScope), "Prefix"),
                postfix: new HarmonyMethod(typeof(GoopAddPositionScope), "Postfix"),
                finalizer: new HarmonyMethod(typeof(GoopAddPositionScope), "Finalizer"), ilmanipulator: null);
#else
            harmony.Patch(AccessTools.Method(manager, "AddGoopedPosition"),
                prefix: new HarmonyMethod(plugin.GetMethod("GoopAddPositionPrefix")),
                postfix: new HarmonyMethod(plugin.GetMethod("GoopAddPositionPostfix")));
#endif
            harmony.Patch(AccessTools.Method(manager, "AddGoopedPosition"),
                prefix: new HarmonyMethod(plugin.GetMethod("GoopCausalAddPrefix")),
                transpiler: new HarmonyMethod(plugin.GetMethod("GoopCausalAddTranspiler")));
#if GOOP_OBSERVED_ADD
            harmony.Patch(AccessTools.Method(manager, "AddGoopedPosition"),
                transpiler: new HarmonyMethod(plugin.GetMethod("GoopObserveAddTranspiler")));
            if (!GoopAddObservationHook.installed) throw new InvalidOperationException("Native Add observation did not bind.");
#endif
            harmony.Patch(AccessTools.Method(manager, "AddGoopedPosition"),
                prefix: new HarmonyMethod(plugin.GetMethod("ObserveCombinedAddDepth")) { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(manager, "RemoveGoopedPosition", new Type[] { typeof(IntVector2) }),
                prefix: new HarmonyMethod(plugin.GetMethod("GoopRemovePositionPrefix")),
                postfix: new HarmonyMethod(plugin.GetMethod("GoopRemovePositionPostfix")));
            harmony.Patch(AccessTools.Method(manager, "RemoveGoopedPosition", new Type[] { typeof(IntVector2) }),
                prefix: new HarmonyMethod(plugin.GetMethod("GoopCausalRemovePrefix")),
                postfix: new HarmonyMethod(plugin.GetMethod("GoopCausalRemovePostfix")));
#if GOOP_DEPTH_FINALIZERS
            harmony.Patch(AccessTools.Method(manager, "ForceClearGoopsInCell"),
                prefix: new HarmonyMethod(typeof(GoopForceClearScope), "Prefix"),
                postfix: new HarmonyMethod(typeof(GoopForceClearScope), "Postfix"),
                finalizer: new HarmonyMethod(typeof(GoopForceClearScope), "Finalizer"), ilmanipulator: null);
#else
            harmony.Patch(AccessTools.Method(manager, "ForceClearGoopsInCell"),
                prefix: new HarmonyMethod(plugin.GetMethod("GoopForceClearPrefix")),
                postfix: new HarmonyMethod(plugin.GetMethod("GoopForceClearPostfix")));
#endif
            harmony.Patch(AccessTools.Method(manager, "ClearPerLevelData"),
                postfix: new HarmonyMethod(plugin.GetMethod("GoopCausalClearPostfix")));
            foreach (byte removal in new byte[] { GoopWire.OpRemoveCircle, GoopWire.OpRemoveCell, GoopWire.OpForceClearCell })
                foreach (bool crossManager in new bool[] { false, true })
                    foreach (bool lostFirst in new bool[] { false, true }) TimedPartial(removal, crossManager, lostFirst);
            FailedAndRefreshedCreation();
            ExactRemoveAddReplayOrder();
            CombinedHookDepthCases();
#if GOOP_DEPTH_FINALIZERS
            CheckScopeFaults(harmony, scopeNegativeControl);
#endif
            BraveTime.scaledTime = null;
            Console.WriteLine("R8_GOOP_CAUSALITY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }

#if GOOP_DEPTH_FINALIZERS
        private static readonly Exception scopeFault = new InvalidOperationException("R8 scope fault");
        private static MethodBase faultTarget;

        public static void ThrowAfterScopePrefix(MethodBase __originalMethod)
        {
            if (__originalMethod == faultTarget) throw scopeFault;
        }

        private static void CheckScopeFaults(Harmony harmony, string mutant)
        {
            Type managerType = typeof(DeadlyDeadlyGoopManager), pluginType = typeof(EtgMultiplayerPlugin);
            MethodInfo primitive = AccessTools.Method(managerType, "AddGoopCircle");
            MethodInfo transform = AccessTools.Method(managerType, "IgniteGoopLine");
            MethodInfo points = AccessTools.Method(managerType, "AddGoopPoints");
            MethodInfo position = AccessTools.Method(managerType, "AddGoopedPosition");
            MethodInfo force = AccessTools.Method(managerType, "ForceClearGoopsInCell");
            harmony.Patch(primitive, prefix: new HarmonyMethod(typeof(GoopPrimitiveScope), "Prefix"),
                postfix: new HarmonyMethod(pluginType, "GoopCirclePostfix"),
                finalizer: new HarmonyMethod(typeof(GoopPrimitiveScope), "Finalizer"), ilmanipulator: null);
            harmony.Patch(transform, prefix: new HarmonyMethod(typeof(GoopTransformScope), "LinePrefix"),
                postfix: new HarmonyMethod(pluginType, "GoopTransformLinePostfix"),
                finalizer: new HarmonyMethod(typeof(GoopTransformScope), "Finalizer"), ilmanipulator: null);
            harmony.Patch(points, prefix: new HarmonyMethod(pluginType, "GoopAddPointsPrefix"),
                finalizer: new HarmonyMethod(pluginType, "GoopAddPointsFinalizer"));
            MethodInfo[] targets = { primitive, transform, points, position, force };
            string[] labels = { "primitive", "transform", "points", "position", "force" };
            Vector2 zero = new Vector2();
            object[][] arguments = { new object[] { zero, 0f, -1, false, -1 }, new object[] { zero, zero, 0f },
                new object[] { new List<Vector2>(), 0f, zero, 0f },
                new object[] { new IntVector2(9, 9), 0f, false, -1, -1 }, new object[] { new IntVector2(0, 0) } };
            for (int index = 0; index < targets.Length; index++)
            {
                MethodInfo target = targets[index];
                harmony.Patch(target, prefix: new HarmonyMethod(pluginType, "ThrowAfterScopePrefix") { priority = Priority.Last });
                if (labels[index] == mutant) harmony.Unpatch(target, HarmonyPatchType.Finalizer, harmony.Id);
                EtgMultiplayerPlugin host = CausalClient();
                host.hosting = true;
                DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
                if (target == position)
                {
                    goopTimedRectScope = manager;
                    GameManager.Instance.Dungeon.data.cell.OnCellGooped = delegate { throw scopeFault; };
                }
                else faultTarget = target;
                Exception thrown = null;
                try { target.Invoke(manager, arguments[index]); }
                catch (TargetInvocationException error) { thrown = error.InnerException; }
                finally { faultTarget = null; goopTimedRectScope = null; }
                Check(ReferenceEquals(thrown, scopeFault), "R8 scope preserves exception " + labels[index]);
                Check(host.goopPrimitiveDepth == 0 && host.goopTransformDepth == 0 && host.goopAddPointsDepth == 0
                    && host.goopAddPositionDepth == 0 && host.goopForceClearDepth == 0
                    && !host.goopAddPointsAuthority && !host.goopAddObservation.active,
                    "R8 scope unwinds " + labels[index]);
                Check(host.goopJournal.Count == 0, "R8 scope fault cannot publish " + labels[index]);
            }
            EtgMultiplayerPlugin reset = CausalClient();
            reset.goopPrimitiveDepth = reset.goopTransformDepth = reset.goopAddPointsDepth = 2;
            reset.goopAddPositionDepth = reset.goopForceClearDepth = 2;
            reset.goopPrimitiveChanged = reset.goopTransformChanged = reset.goopAddPointsAuthority = true;
            reset.goopForceClearPublishable = reset.goopRemoveCellPublishable = true;
            var resetCell = new IntVector2(0, 0);
            reset.goopAddObservation = new GoopAddObservation { active = true,
                refreshed = new DeadlyDeadlyGoopManager.GoopPositionData(resetCell, DeadlyDeadlyGoopManager.Current.Cells, 0f) };
            goopTimedRectScope = DeadlyDeadlyGoopManager.Current;
            reset.ClearGoopCaptureScopes();
            Check(reset.goopPrimitiveDepth == 0 && reset.goopTransformDepth == 0 && reset.goopAddPointsDepth == 0
                && reset.goopAddPositionDepth == 0 && reset.goopForceClearDepth == 0, "R8 floor reset clears five depths");
            Check(!reset.goopPrimitiveChanged && !reset.goopTransformChanged && !reset.goopAddPointsAuthority
                && !reset.goopForceClearPublishable && !reset.goopRemoveCellPublishable && !reset.goopAddObservation.active
                && reset.goopAddObservation.refreshed == null && goopTimedRectScope == null, "R8 floor reset clears capture state");
        }
#endif

        public static void RecordNativeDirty(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            __instance.Dirty.Add(__0);
        }

        public static void ObserveCombinedAddDepth()
        {
            if (Instance == null) return;
            Instance.observedAddPrefixDepth = Instance.goopAddPositionDepth;
            Instance.observedAddPrefixCalls++;
        }

        private static void CombinedHookDepthCases()
        {
            EtgMultiplayerPlugin client = CausalClient();
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
            IntVector2 cell = new IntVector2(4, 4);
            client.Receive(3, false, CellOp(3, GoopWire.OpAddCell, cell));
            object current = manager.Cells[cell];
            Check(client.goopAddPositionDepth == 0 && client.observedAddPrefixDepth == 1,
                "R8 actual capture prefix/postfix balance on successful native Add");
            foreach (int outerDepth in new int[] { 0, 2 })
            {
                int observedBefore = client.observedAddPrefixCalls;
                client.goopAddPositionDepth = outerDepth;
                client.goopApplyingCreation = true;
                client.goopApplyingOpId = 1;
                bool wouldRun = GoopCausalAddPrefix(cell);
                client.GoopReplayCellAdd(manager, cell, 0f);
                client.goopApplyingCreation = false;
                client.goopApplyingOpId = 0;
                Check(!wouldRun && ReferenceEquals(manager.Cells[cell], current)
                    && client.observedAddPrefixCalls == observedBefore + 1
                    && client.observedAddPrefixDepth == outerDepth + 1
                    && client.goopAddPositionDepth == outerDepth,
                    "R8 Harmony false causal prefix still balances actual void capture hook outer=" + outerDepth);
            }
            client.goopAddPositionDepth = 0;
            client.hosting = true;
            client.goopAddPointsDepth = 1;
            client.goopAddPointsAuthority = true;
            client.GoopReplayCellAdd(manager, new IntVector2(6, 4), 0f);
            client.goopAddPointsDepth = 0;
            client.goopAddPointsAuthority = false;
            Check(client.goopAddPositionDepth == 0 && client.goopJournal.Count == 1
                && client.goopJournal[0].op == GoopWire.OpAddCell,
                "R8 after skipped Add actual host capture remains balanced and publishes once");
        }
    }

    public static class R8GoopCausalityEntry
    {
        public static int Main(string[] arguments)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string path = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            return EtgMultiplayerPlugin.RunCausalCases(arguments[1]);
        }
    }
}
