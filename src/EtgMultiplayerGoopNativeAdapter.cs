using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // R4-C native adapter (plan 7.2).  This is the only place the product touches
    // native goop internals.  Every member is resolved once against the running
    // Assembly-CSharp and checked against the signature the probe recorded
    // (build/_r4_goop_probe.ps1 -> native-members.txt); a member that is missing
    // makes the adapter report unsupported instead of guessing, and no per-frame
    // reflection scan ever happens.
    //
    // The rule for a rebuild: occupancy/neighbors/dirty bins come back through the
    // *native* entry (AddGoopedPosition, with splashes suppressed), and the status
    // is then written onto the record that entry produced.  An ignite is never
    // re-executed to fake "has been burning for 9 s" - the residual timers are
    // restored as values, which is exactly what the native rules read next frame.
    public partial class EtgMultiplayerPlugin
    {
        private struct GoopNativeCell
        {
            public bool occupied;
            public string definitionName;
            public ulong definitionFingerprint;

            // transport projection (GoopCellRecord)
            public byte definitionIndex;
            public byte stateFlags;
            public byte strength;
            public ushort remainingLife;
            public ushort fireTimer;
            public ushort electrifiedTime;
            public ushort freezeTimer;
            public int sourceId;
            public uint frameGooped;

            // native-only values the rules read
            public int baseIndex;
            public int updateBin;
            public int neighborsInt;
            public int neighborsNoDiagonals;
            public int hasBeenFrozen;
            public uint elecTriggerSemaphore;
            public float remainingLifespan;
            public float remainingFireTimer;
            public float remainingFreezeTimer;
            public float remainingElecTimer;
            public float remainingElectrifiedTime;
            public float remainingTimeTilSelfIgnition;
            public float totalOnFireTime;
            public float totalFrozenTime;
            public bool unfrozeLastFrame;
            public bool hasPlayedFireOutro;
            public bool hasFireIntro;
            public bool isOnFire;
            public bool isElectrified;
            public bool isFrozen;
            public bool eternal;
            public bool selfIgnites;
            public bool lifespanOverridden;
        }

        private sealed class GoopNativeLens
        {
            public bool supported;
            public string missing = "";
            public int resolved, required;

            // DeadlyDeadlyGoopManager
            public FieldInfo cells;          // Dictionary<IntVector2, GoopPositionData>
            public FieldInfo positions;      // HashSet<IntVector2>
            public FieldInfo containedActors; // Dictionary<GameActor, ...>
            public MethodInfo setDirty;
            public MethodInfo addPosition;   // AddGoopedPosition(IntVector2, float, bool, int, int)
            public MethodInfo removePosition; // RemoveGoopedPosition(IntVector2)
            public MethodInfo clearCell;     // ForceClearGoopsInCell(IntVector2) - static
            // #254: the two entries the per-cell op kinds replay.  Both are required: a capture/replay
            // path that cannot reach IgniteCell or the static force-clear must report unsupported
            // instead of guessing (the planner's "no reflection fallback" rule).
            public MethodInfo igniteCell;    // IgniteCell(IntVector2) - private instance
            public MethodInfo forceClear;    // ForceClearGoopsInCell(IntVector2) - public static

            // The probe runs before the per-cell Harmony patches. Bind open/native entries on
            // first use after installation; the same lens serves every manager and replay batch.
            private CellCalls calls;
            public CellCalls Calls { get { return calls ?? (calls = new CellCalls(this)); } }

            public sealed class CellCalls
            {
                public delegate void AddCell(DeadlyDeadlyGoopManager manager, IntVector2 cell,
                    float fraction, bool suppressSplashes, int sourceId, int sourceFrameCount);
                public readonly AddCell Add;
                public readonly Action<DeadlyDeadlyGoopManager, IntVector2> Remove, Dirty, Ignite;
                public readonly Action<IntVector2> ForceClear;

                public CellCalls(GoopNativeLens lens)
                {
                    Add = Bind<AddCell>(lens.addPosition);
                    Remove = Bind<Action<DeadlyDeadlyGoopManager, IntVector2>>(lens.removePosition);
                    Dirty = Bind<Action<DeadlyDeadlyGoopManager, IntVector2>>(lens.setDirty);
                    Ignite = Bind<Action<DeadlyDeadlyGoopManager, IntVector2>>(lens.igniteCell);
                    ForceClear = Bind<Action<IntVector2>>(lens.forceClear);
                }

                private static T Bind<T>(MethodInfo method) where T : class
                {
                    return method == null ? null : (T)(object)Delegate.CreateDelegate(typeof(T), method);
                }
            }

            // GoopPositionData
            public FieldInfo baseIndex, updateBin, isOnFire, isElectrified, isFrozen, eternal, selfIgnites,
                lifespanOverridden, fireIntro, fireOutro, unfroze, hasBeenFrozen,
                remainingLifespan, remainingFireTimer, remainingFreezeTimer, remainingElecTimer,
                remainingElectrifiedTime, selfIgnition, totalOnFireTime, totalFrozenTime,
                elecSemaphore, lastSourceId, frameGooped, neighborsInt, neighborsNoDiag;

            // #2005: compiled IL fast reader for GoopNativeTryReadLight (0 reflection / 0 boxing per cell).
            public ReadGoopLightFast readLightFast;
            public ReadGoopAddRefreshFast readAddRefreshFast;
        }

        private delegate bool ReadGoopLightFast(object cellsDict, IntVector2 key, ref GoopNativeLightCell record);
        private delegate void ReadGoopAddRefreshFast(object data, ref GoopNativeAddRefresh record);

        private static GoopNativeLens goopLens;
        private long goopNativeInstalls, goopNativeInstallCells, goopNativeUnsupported;
        // #254: host-side native entry counts for the four per-cell classes, plus the AddGoopPoints
        // invocation count (the ④ class publishes per cell, so its call count is exclusion evidence,
        // not a target count).  They are incremented by the capture hooks in EtgMultiplayerGoop.cs.
        private long goopNativeCellAdds, goopNativeCellRemoves, goopNativeCellIgnites,
            goopNativeCellForceClears, goopNativeCellAddPointsCalls;
        private long goopNativeReads, goopNativeRestores, goopNativeRestoreFails;
        private long goopNativeBlockCells, goopNativeBlockExtras;
        // R2 (plan §3.2): cells removed by the sliceable sweep API (the legacy per-batch
        // authoritative scan reports its removals through goopNativeBlockExtras).
        private long goopNativeSweepRemoves;
        // Round 2: replay ageing (cells whose residual life a replayed op corrected) and the ops/skips
        // that bounded it.
        private long goopReplayAgedCells, goopReplayAgedOps;
        private long goopNativeAgeBoxSkips;
        private const int GoopNativeAgeBoxCap = 4096;
        private float goopNativeInstallMsPeak;
        private double goopNativeInstallMsTotal;
        private bool goopNativeInstalling;
        private long goopNativeEffectsDuringInstall;
        private long goopNativeIgnitions, goopNativeIgnitionsDuringInstall;

        private static FieldInfo GoopField(Type type, string name, List<string> missing)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
            if (field == null) missing.Add(type.Name + "." + name);
            return field;
        }

        private static MethodInfo GoopMethod(Type type, string name, List<string> missing, params Type[] args)
        {
            MethodInfo method = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static, null, args, null);
            if (method == null) missing.Add(type.Name + "." + name + "(" + args.Length + " args)");
            return method;
        }

        // Called once from the goop install path.  A missing member is reported with
        // its name, and the adapter stays off rather than failing later per cell.
        private void ProbeGoopNativeAdapter()
        {
            GoopNativeLens lens = new GoopNativeLens();
            List<string> missing = new List<string>();
            Type manager = typeof(DeadlyDeadlyGoopManager);
            Type data = manager.GetNestedType("GoopPositionData", BindingFlags.Public | BindingFlags.NonPublic);
            if (data == null)
            {
                lens.missing = "DeadlyDeadlyGoopManager+GoopPositionData";
                goopLens = lens;
                goopNativeUnsupported++;
                LogBoth("Goop native adapter unsupported: " + lens.missing);
                return;
            }
            lens.cells = GoopField(manager, "m_goopedCells", missing);
            lens.positions = GoopField(manager, "m_goopedPositions", missing);
            lens.containedActors = GoopField(manager, "m_containedActors", missing);
            lens.setDirty = GoopMethod(manager, "SetDirty", missing, typeof(IntVector2));
            lens.addPosition = GoopMethod(manager, "AddGoopedPosition", missing,
                typeof(IntVector2), typeof(float), typeof(bool), typeof(int), typeof(int));
            lens.removePosition = GoopMethod(manager, "RemoveGoopedPosition", missing, typeof(IntVector2));
            lens.clearCell = GoopMethod(manager, "ForceClearGoopsInCell", missing, typeof(IntVector2));
            lens.forceClear = lens.clearCell;
            lens.igniteCell = GoopMethod(manager, "IgniteCell", missing, typeof(IntVector2));

            lens.baseIndex = GoopField(data, "baseIndex", missing);
            lens.updateBin = GoopField(data, "GoopUpdateBin", missing);
            lens.isOnFire = GoopField(data, "IsOnFire", missing);
            lens.isElectrified = GoopField(data, "IsElectrified", missing);
            lens.isFrozen = GoopField(data, "IsFrozen", missing);
            lens.eternal = GoopField(data, "eternal", missing);
            lens.selfIgnites = GoopField(data, "selfIgnites", missing);
            lens.lifespanOverridden = GoopField(data, "lifespanOverridden", missing);
            lens.fireIntro = GoopField(data, "HasPlayedFireIntro", missing);
            lens.fireOutro = GoopField(data, "HasPlayedFireOutro", missing);
            lens.unfroze = GoopField(data, "unfrozeLastFrame", missing);
            lens.hasBeenFrozen = GoopField(data, "hasBeenFrozen", missing);
            lens.remainingLifespan = GoopField(data, "remainingLifespan", missing);
            lens.remainingFireTimer = GoopField(data, "remainingFireTimer", missing);
            lens.remainingFreezeTimer = GoopField(data, "remainingFreezeTimer", missing);
            lens.remainingElecTimer = GoopField(data, "remainingElecTimer", missing);
            lens.remainingElectrifiedTime = GoopField(data, "remainingElectrifiedTime", missing);
            lens.selfIgnition = GoopField(data, "remainingTimeTilSelfIgnition", missing);
            lens.totalOnFireTime = GoopField(data, "totalOnFireTime", missing);
            lens.totalFrozenTime = GoopField(data, "totalFrozenTime", missing);
            lens.elecSemaphore = GoopField(data, "elecTriggerSemaphore", missing);
            lens.lastSourceId = GoopField(data, "lastSourceID", missing);
            lens.frameGooped = GoopField(data, "frameGooped", missing);
            lens.neighborsInt = GoopField(data, "NeighborsAsInt", missing);
            lens.neighborsNoDiag = GoopField(data, "NeighborsAsIntFuckDiagonals", missing);

            List<FieldInfo> all = new List<FieldInfo>();
            all.AddRange(new FieldInfo[] { lens.cells, lens.positions, lens.containedActors,
                lens.baseIndex, lens.updateBin, lens.isOnFire, lens.isElectrified, lens.isFrozen, lens.eternal,
                lens.selfIgnites, lens.lifespanOverridden, lens.fireIntro, lens.fireOutro, lens.unfroze,
                lens.hasBeenFrozen, lens.remainingLifespan, lens.remainingFireTimer, lens.remainingFreezeTimer,
                lens.remainingElecTimer, lens.remainingElectrifiedTime, lens.selfIgnition, lens.totalOnFireTime,
                lens.totalFrozenTime, lens.elecSemaphore, lens.lastSourceId, lens.frameGooped, lens.neighborsInt,
                lens.neighborsNoDiag });
            List<MethodInfo> methods = new List<MethodInfo>();
            methods.AddRange(new MethodInfo[] { lens.addPosition, lens.removePosition, lens.clearCell,
                lens.igniteCell, lens.setDirty });
            lens.required = all.Count + methods.Count;
            for (int i = 0; i < all.Count; i++) if (all[i] != null) lens.resolved++;
            for (int i = 0; i < methods.Count; i++) if (methods[i] != null) lens.resolved++;
            if (missing.Count > 0)
            {
                lens.missing = string.Join(", ", missing.ToArray());
                lens.supported = false;
                goopNativeUnsupported++;
                LogBoth("Goop native adapter unsupported: missing " + missing.Count + "/" + lens.required
                    + " members: " + lens.missing);
            }
            else
            {
                lens.supported = true;
                lens.readLightFast = BuildGoopLightFastReader(lens, data);
                lens.readAddRefreshFast = BuildGoopAddRefreshReader(lens, data);
                LogBoth("Goop native adapter supported: " + lens.resolved + "/" + lens.required + " members"
                    + (lens.readLightFast != null ? " (fast-il)" : " (reflection)"));
            }
            goopLens = lens;
        }

        internal struct GoopNativeAddRefresh
        {
            public float remainingLifespan;
            public bool lifespanOverridden, hasPlayedFireOutro;
            public int hasBeenFrozen, sourceId;

            public bool SameAs(ref GoopNativeAddRefresh other)
            {
                return remainingLifespan == other.remainingLifespan && lifespanOverridden == other.lifespanOverridden
                    && hasPlayedFireOutro == other.hasPlayedFireOutro && hasBeenFrozen == other.hasBeenFrozen
                    && sourceId == other.sourceId;
            }
        }

        private static ReadGoopAddRefreshFast BuildGoopAddRefreshReader(GoopNativeLens lens, Type dataType)
        {
            FieldInfo[] source = { lens.remainingLifespan, lens.lifespanOverridden, lens.fireOutro, lens.hasBeenFrozen, lens.lastSourceId };
            string[] names = { "remainingLifespan", "lifespanOverridden", "hasPlayedFireOutro", "hasBeenFrozen", "sourceId" };
            Type snapshot = typeof(GoopNativeAddRefresh);
            try
            {
                DynamicMethod method = new DynamicMethod("EtgmReadGoopAddRefresh", typeof(void),
                    new Type[] { typeof(object), snapshot.MakeByRefType() }, typeof(EtgMultiplayerPlugin), true);
                ILGenerator il = method.GetILGenerator();
                for (int index = 0; index < source.Length; index++)
                {
                    FieldInfo target = snapshot.GetField(names[index]);
                    if (target.FieldType != source[index].FieldType) return null;
                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Castclass, dataType);
                    il.Emit(OpCodes.Ldfld, source[index]);
                    il.Emit(OpCodes.Stfld, target);
                }
                il.Emit(OpCodes.Ret);
                return (ReadGoopAddRefreshFast)method.CreateDelegate(typeof(ReadGoopAddRefreshFast));
            }
            catch (Exception) { return null; }
        }

        private static bool GoopReadAddRefresh(object data, out GoopNativeAddRefresh record)
        {
            record = default(GoopNativeAddRefresh);
            GoopNativeLens lens = goopLens;
            if (data == null || lens == null || !lens.supported) return false;
            if (lens.readAddRefreshFast != null) lens.readAddRefreshFast(data, ref record);
            else
            {
                record.remainingLifespan = (float)lens.remainingLifespan.GetValue(data);
                record.lifespanOverridden = (bool)lens.lifespanOverridden.GetValue(data);
                record.hasPlayedFireOutro = (bool)lens.fireOutro.GetValue(data);
                record.hasBeenFrozen = (int)lens.hasBeenFrozen.GetValue(data);
                record.sourceId = (int)lens.lastSourceId.GetValue(data);
            }
            return true;
        }

        private static ReadGoopLightFast BuildGoopLightFastReader(GoopNativeLens lens, Type dataType)
        {
            if (lens == null || lens.cells == null || dataType == null || dataType.IsValueType) return null;
            try
            {
                Type dictType = lens.cells.FieldType;
                MethodInfo tryGetValue = dictType.GetMethod("TryGetValue",
                    new Type[] { typeof(IntVector2), dataType.MakeByRefType() });
                if (tryGetValue == null) return null;
                Type lightType = typeof(GoopNativeLightCell);
                FieldInfo occupiedField = lightType.GetField("occupied");
                if (occupiedField == null) return null;

                FieldInfo[] srcFields = new FieldInfo[] {
                    lens.isOnFire, lens.isElectrified, lens.isFrozen, lens.eternal, lens.selfIgnites,
                    lens.fireIntro, lens.lifespanOverridden, lens.fireOutro, lens.remainingLifespan,
                    lens.remainingFireTimer, lens.remainingElectrifiedTime, lens.remainingFreezeTimer,
                    lens.lastSourceId, lens.selfIgnition, lens.frameGooped, lens.totalOnFireTime,
                    lens.hasBeenFrozen, lens.unfroze
                };
                string[] dstNames = new string[] {
                    "isOnFire", "isElectrified", "isFrozen", "eternal", "selfIgnites",
                    "hasFireIntro", "lifespanOverridden", "hasPlayedFireOutro", "remainingLifespan",
                    "remainingFireTimer", "remainingElectrifiedTime", "remainingFreezeTimer",
                    "sourceId", "remainingTimeTilSelfIgnition", "frameGooped", "totalOnFireTime",
                    "hasBeenFrozen", "unfrozeLastFrame"
                };
                FieldInfo[] dstFields = new FieldInfo[dstNames.Length];
                for (int i = 0; i < dstNames.Length; i++)
                {
                    FieldInfo src = srcFields[i];
                    FieldInfo dst = lightType.GetField(dstNames[i]);
                    if (src == null || dst == null) return null;
                    if (src.FieldType != dst.FieldType
                        && !(src.FieldType == typeof(int) && dst.FieldType == typeof(uint)))
                        return null;
                    dstFields[i] = dst;
                }

                DynamicMethod dm = new DynamicMethod(
                    "EtgmReadGoopLightFast",
                    typeof(bool),
                    new Type[] { typeof(object), typeof(IntVector2), lightType.MakeByRefType() },
                    typeof(EtgMultiplayerPlugin),
                    true);
                ILGenerator il = dm.GetILGenerator();
                LocalBuilder dataLocal = il.DeclareLocal(dataType);
                Label missLabel = il.DefineLabel();

                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, dictType);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldloca_S, dataLocal);
                il.Emit(OpCodes.Callvirt, tryGetValue);
                il.Emit(OpCodes.Brfalse, missLabel);
                il.Emit(OpCodes.Ldloc, dataLocal);
                il.Emit(OpCodes.Brfalse, missLabel);

                il.Emit(OpCodes.Ldarg_2);
                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Stfld, occupiedField);

                for (int i = 0; i < srcFields.Length; i++)
                {
                    il.Emit(OpCodes.Ldarg_2);
                    il.Emit(OpCodes.Ldloc, dataLocal);
                    il.Emit(OpCodes.Ldfld, srcFields[i]);
                    il.Emit(OpCodes.Stfld, dstFields[i]);
                }

                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Ret);

                il.MarkLabel(missLabel);
                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Ret);

                return (ReadGoopLightFast)dm.CreateDelegate(typeof(ReadGoopLightFast));
            }
            catch
            {
                return null;
            }
        }

        private static System.Collections.IDictionary GoopNativeCells(DeadlyDeadlyGoopManager manager)
        {
            if (goopLens == null || !goopLens.supported || manager == null) return null;
            // The declared field type is Dictionary<IntVector2, GoopPositionData>, but
            // GoopPositionData is a nested type the product cannot name at compile
            // time, so the dictionary is reached through IDictionary and every value
            // through the cached FieldInfo.
            return goopLens.cells.GetValue(manager) as System.Collections.IDictionary;
        }

        private bool GoopNativeTryRead(DeadlyDeadlyGoopManager manager, IntVector2 cell, out GoopNativeCell record)
        {
            record = new GoopNativeCell();
            if (goopLens == null || !goopLens.supported || manager == null) return false;
            System.Collections.IDictionary cells = GoopNativeCells(manager);
            if (cells == null) return false;
            object data = cells[cell];
            if (data == null) return false;
            record.occupied = true;
            // R2 (plan §4.4): definitionName/definitionFingerprint had no reader on any path
            // (the wire projection uses definitionIndex; the adapter write uses the flags and
            // timers below), so the per-cell name copy and fingerprint are gone.
            record.baseIndex = (int)goopLens.baseIndex.GetValue(data);
            record.updateBin = (int)goopLens.updateBin.GetValue(data);
            record.isOnFire = (bool)goopLens.isOnFire.GetValue(data);
            record.isElectrified = (bool)goopLens.isElectrified.GetValue(data);
            record.isFrozen = (bool)goopLens.isFrozen.GetValue(data);
            record.eternal = (bool)goopLens.eternal.GetValue(data);
            record.selfIgnites = (bool)goopLens.selfIgnites.GetValue(data);
            record.lifespanOverridden = (bool)goopLens.lifespanOverridden.GetValue(data);
            record.unfrozeLastFrame = (bool)goopLens.unfroze.GetValue(data);
            record.hasPlayedFireOutro = (bool)goopLens.fireOutro.GetValue(data);
            record.hasBeenFrozen = (int)goopLens.hasBeenFrozen.GetValue(data);
            record.remainingLifespan = (float)goopLens.remainingLifespan.GetValue(data);
            record.remainingFireTimer = (float)goopLens.remainingFireTimer.GetValue(data);
            record.remainingFreezeTimer = (float)goopLens.remainingFreezeTimer.GetValue(data);
            record.remainingElecTimer = (float)goopLens.remainingElecTimer.GetValue(data);
            record.remainingElectrifiedTime = (float)goopLens.remainingElectrifiedTime.GetValue(data);
            record.remainingTimeTilSelfIgnition = (float)goopLens.selfIgnition.GetValue(data);
            record.totalOnFireTime = (float)goopLens.totalOnFireTime.GetValue(data);
            record.totalFrozenTime = (float)goopLens.totalFrozenTime.GetValue(data);
            record.elecTriggerSemaphore = (uint)goopLens.elecSemaphore.GetValue(data);
            record.sourceId = (int)goopLens.lastSourceId.GetValue(data);
            record.frameGooped = (uint)(int)goopLens.frameGooped.GetValue(data);
            record.neighborsInt = (int)goopLens.neighborsInt.GetValue(data);
            record.neighborsNoDiagonals = (int)goopLens.neighborsNoDiag.GetValue(data);
            record.hasFireIntro = (bool)goopLens.fireIntro.GetValue(data);
            goopNativeReads++;
            return true;
        }

        private struct GoopNativeLightCell
        {
            public bool occupied;
            public bool isOnFire;
            public bool isElectrified;
            public bool isFrozen;
            public bool eternal;
            public bool selfIgnites;
            public bool hasFireIntro;
            public bool hasPlayedFireOutro;
            public bool lifespanOverridden;
            public float remainingLifespan;
            public float remainingFireTimer;
            public float remainingElectrifiedTime;
            public float remainingFreezeTimer;
            public float remainingTimeTilSelfIgnition;
            public float totalOnFireTime;
            public int sourceId;
            public uint frameGooped;
            public int hasBeenFrozen;
            public bool unfrozeLastFrame;
        }

        private bool GoopNativeTryReadLight(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out GoopNativeLightCell record)
        {
            record = new GoopNativeLightCell();
            if (goopLens == null || !goopLens.supported || manager == null) return false;
            return GoopNativeTryReadLight(GoopNativeCells(manager), cell, out record);
        }

        // R3 (plan §4.4 ③): the cut already holds the manager's map for the whole batch, so the
        // per-cell light read takes it instead of fetching the field again on every cell.
        private bool GoopNativeTryReadLight(System.Collections.IDictionary cells, IntVector2 cell,
            out GoopNativeLightCell record)
        {
            record = new GoopNativeLightCell();
            if (goopLens == null || !goopLens.supported || cells == null) return false;
            if (goopLens.readLightFast != null)
            {
                if (!goopLens.readLightFast(cells, cell, ref record)) return false;
                goopNativeReads++;
                return true;
            }
            object data = cells[cell];
            if (data == null) return false;
            record.occupied = true;
            record.isOnFire = (bool)goopLens.isOnFire.GetValue(data);
            record.isElectrified = (bool)goopLens.isElectrified.GetValue(data);
            record.isFrozen = (bool)goopLens.isFrozen.GetValue(data);
            record.eternal = (bool)goopLens.eternal.GetValue(data);
            record.selfIgnites = (bool)goopLens.selfIgnites.GetValue(data);
            record.hasFireIntro = (bool)goopLens.fireIntro.GetValue(data);
            record.lifespanOverridden = (bool)goopLens.lifespanOverridden.GetValue(data);
            record.hasPlayedFireOutro = (bool)goopLens.fireOutro.GetValue(data);
            record.remainingLifespan = (float)goopLens.remainingLifespan.GetValue(data);
            record.remainingFireTimer = (float)goopLens.remainingFireTimer.GetValue(data);
            record.remainingElectrifiedTime = (float)goopLens.remainingElectrifiedTime.GetValue(data);
            record.remainingFreezeTimer = (float)goopLens.remainingFreezeTimer.GetValue(data);
            record.sourceId = (int)goopLens.lastSourceId.GetValue(data);
            record.remainingTimeTilSelfIgnition = (float)goopLens.selfIgnition.GetValue(data);
            record.frameGooped = (uint)(int)goopLens.frameGooped.GetValue(data);
            record.totalOnFireTime = (float)goopLens.totalOnFireTime.GetValue(data);
            record.hasBeenFrozen = (int)goopLens.hasBeenFrozen.GetValue(data);
            record.unfrozeLastFrame = (bool)goopLens.unfroze.GetValue(data);
            goopNativeReads++;
            return true;
        }

        private GoopCellRecord GoopNativeLightToWire(GoopNativeLightCell cell, ushort definitionIndex)
        {
            GoopCellRecord wire = new GoopCellRecord();
            wire.definitionIndex = (byte)(definitionIndex > 255 ? 255 : definitionIndex);
            byte flags = 0;
            if (cell.isOnFire) flags |= GoopCellFlags.OnFire;
            if (cell.isElectrified) flags |= GoopCellFlags.Electrified;
            if (cell.isFrozen) flags |= GoopCellFlags.Frozen;
            if (cell.eternal) flags |= GoopCellFlags.Eternal;
            if (cell.selfIgnites) flags |= GoopCellFlags.SelfIgnites;
            if (cell.hasFireIntro) flags |= GoopCellFlags.HasFireIntro;
            if (cell.lifespanOverridden) flags |= GoopCellFlags.LifespanOverridden;
            wire.stateFlags = flags;
            wire.strength = 255;
            wire.remainingLife = QuantizeSeconds(cell.remainingLifespan);
            wire.fireTimer = QuantizeSeconds(cell.remainingFireTimer);
            wire.electrifiedTime = QuantizeSeconds(cell.remainingElectrifiedTime);
            wire.freezeTimer = QuantizeSeconds(cell.remainingFreezeTimer);
            wire.selfIgnitionTimer = QuantizeSeconds(cell.remainingTimeTilSelfIgnition);
            wire.totalOnFireTime = cell.totalOnFireTime;
            wire.hasPlayedFireOutro = cell.hasPlayedFireOutro;
            wire.sourceId = cell.sourceId;
            wire.frameGooped = cell.frameGooped;
            return wire;
        }

        // The wire projection of a native cell: quantized timers so two roles can
        // compare on the same host tick instead of on float wall-clock values.
        private GoopCellRecord GoopNativeToWire(GoopNativeCell cell, ushort definitionIndex)
        {
            GoopCellRecord wire = new GoopCellRecord();
            wire.definitionIndex = (byte)(definitionIndex > 255 ? 255 : definitionIndex);
            byte flags = 0;
            if (cell.isOnFire) flags |= GoopCellFlags.OnFire;
            if (cell.isElectrified) flags |= GoopCellFlags.Electrified;
            if (cell.isFrozen) flags |= GoopCellFlags.Frozen;
            if (cell.eternal) flags |= GoopCellFlags.Eternal;
            if (cell.selfIgnites) flags |= GoopCellFlags.SelfIgnites;
            if (cell.hasFireIntro) flags |= GoopCellFlags.HasFireIntro;
            if (cell.lifespanOverridden) flags |= GoopCellFlags.LifespanOverridden;
            wire.stateFlags = flags;
            wire.strength = 255;
            wire.remainingLife = QuantizeSeconds(cell.remainingLifespan);
            wire.fireTimer = QuantizeSeconds(cell.remainingFireTimer);
            wire.electrifiedTime = QuantizeSeconds(cell.remainingElectrifiedTime);
            wire.freezeTimer = QuantizeSeconds(cell.remainingFreezeTimer);
            wire.selfIgnitionTimer = QuantizeSeconds(cell.remainingTimeTilSelfIgnition);
            wire.totalOnFireTime = cell.totalOnFireTime;
            wire.hasPlayedFireOutro = cell.hasPlayedFireOutro;
            wire.sourceId = cell.sourceId;
            wire.frameGooped = cell.frameGooped;
            return wire;
        }

        private static ushort QuantizeSeconds(float seconds)
        {
            if (seconds == float.MaxValue) return ushort.MaxValue;
            if (seconds <= 0f) return 0;
            double ticks = (double)seconds * GoopWire.TicksPerSecond;
            return ticks >= ushort.MaxValue ? ushort.MaxValue : (ushort)ticks;
        }

        // Controlled rebuild: the native entry creates the occupancy (and with it the
        // neighbor masks, dirty bins and mesh path) with splashes/sounds suppressed,
        // then the residual state is written as values.  Nothing here calls ignite,
        // freeze or electrify, so no damage, sound or spawn can happen twice.
        // One cell through the batch path: same add/sweep/write order, so the spike
        // and the baseline install exercise the same native sequence.
        private bool GoopNativeRestore(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            GoopNativeCell record, float radiusFraction, int sourceId, int sourceFrameCount)
        {
            if (goopLens == null || !goopLens.supported || manager == null || !record.occupied)
            {
                goopNativeRestoreFails++;
                return false;
            }
            List<IntVector2> cells = new List<IntVector2>();
            cells.Add(cell);
            List<GoopNativeCell> records = new List<GoopNativeCell>();
            records.Add(record);
            int restored = GoopNativeRestoreBatch(manager, cells, records, sourceId, sourceFrameCount);
            if (restored == 1) goopNativeRestores++;
            return restored == 1;
        }

        // A rebuild writes the values the rules read.  Occupancy itself, the neighbor
        // masks and the update bin belong to the native entry that created the cell;
        // overwriting them with a snapshot would freeze a cache the native path is
        // responsible for keeping consistent.
        // A cell whose fire is already running must not be re-ignited by the native
        // update: measured in the T06 rebuild (fireT 0.038 -> 1.019 at one cell), the
        // update replays the fire intro whenever IsOnFire is set while
        // HasPlayedFireIntro is false, which resets the residual timer to the
        // definition's full duration.  Restoring a running status therefore keeps the
        // intro marked as played; a cell that was *not* burning keeps it false so the
        // real intro still plays once.
        private void GoopNativeWrite(DeadlyDeadlyGoopManager manager, object data, GoopNativeCell record)
        {
            bool wasElectrified = (bool)goopLens.isElectrified.GetValue(data);
            goopLens.isOnFire.SetValue(data, record.isOnFire);
            goopLens.isElectrified.SetValue(data, record.isElectrified);
            if (!record.isElectrified || !wasElectrified)
                goopLens.remainingElecTimer.SetValue(data, 0f);
            goopLens.isFrozen.SetValue(data, record.isFrozen);
            goopLens.eternal.SetValue(data, record.eternal);
            goopLens.selfIgnites.SetValue(data, record.selfIgnites);
            goopLens.lifespanOverridden.SetValue(data, record.lifespanOverridden);
            goopLens.fireIntro.SetValue(data, record.isOnFire ? true : record.hasFireIntro);
            goopLens.fireOutro.SetValue(data, record.hasPlayedFireOutro);
            goopLens.unfroze.SetValue(data, false);
            goopLens.hasBeenFrozen.SetValue(data, record.hasBeenFrozen);
            goopLens.remainingLifespan.SetValue(data, record.remainingLifespan);
            goopLens.remainingFireTimer.SetValue(data, record.remainingFireTimer);
            goopLens.remainingFreezeTimer.SetValue(data, record.remainingFreezeTimer);
            goopLens.remainingElectrifiedTime.SetValue(data, record.remainingElectrifiedTime);
            goopLens.selfIgnition.SetValue(data, record.remainingTimeTilSelfIgnition);
            goopLens.totalOnFireTime.SetValue(data, record.totalOnFireTime);
            goopLens.totalFrozenTime.SetValue(data, record.totalFrozenTime);
            goopLens.elecSemaphore.SetValue(data, record.elecTriggerSemaphore);
            goopLens.lastSourceId.SetValue(data, record.sourceId);
            goopLens.frameGooped.SetValue(data, (int)record.frameGooped);
        }

        // Measured in the T06 spike: one AddGoopedPosition call occupies a whole
        // disc of native cells around the position (13 cells inside a 5x5 window for
        // every radius fraction tried), so a per-cell add is not exact and the
        // fraction is visual-only.  A faithful rebuild is therefore:
        //   add every wanted cell (each add may cover extra neighbours), then remove
        //   every cell inside the restored scope that the host does not have, then
        //   write the per-cell values.
        // The scope matters: a room-scoped baseline must never delete cells of other
        // rooms, so the sweep is limited to the chunks the restored cells live in.
        // (A chunk that is empty on the host but occupied locally is not swept in
        // this revision, because the transport only carries chunks that have cells;
        // recorded as a gap for the R4-G04 clean-floor case.)
        private long GoopNativeChunkKey(int chunkX, int chunkY)
        {
            return ((long)chunkX << 32) ^ (uint)chunkY;
        }

        // `authoritative` = a full floor snapshot: everything the receiver holds that the
        // snapshot does not is stale, including chunks the snapshot has no cell in (the
        // transport cannot list an empty chunk, so a scoped sweep would leave those
        // behind - recorded as a gap before this flag existed).
        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, int sourceId, int sourceFrameCount)
        {
            return GoopNativeRestoreBatch(manager, cells, records, false, sourceId, sourceFrameCount, null, true);
        }

        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, bool authoritative, int sourceId, int sourceFrameCount)
        {
            return GoopNativeRestoreBatch(manager, cells, records, authoritative, sourceId, sourceFrameCount, null, true);
        }

        // `keep` = the cells a *whole* snapshot install will write, across all of its
        // slices.  A slice is authoritative for the snapshot, but only the union of every
        // slice is: without a keep-set, the sweep of slice 2 removes exactly what slice 1
        // just wrote (measured in the T06 baseline check: 387 cells installed, 381 removed
        // as "extras" by the following slices, leaving a handful of cells that then decayed
        // - the product counted 387 while the room's native map held almost nothing).
        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, bool authoritative, int sourceId, int sourceFrameCount,
            HashSet<IntVector2> keep)
        {
            return GoopNativeRestoreBatch(manager, cells, records, authoritative, sourceId, sourceFrameCount,
                keep, true);
        }

        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,
            List<GoopNativeCell> records, bool authoritative, int sourceId, int sourceFrameCount,
            HashSet<IntVector2> keep, bool sweepExtras)
        {
            if (goopLens == null || !goopLens.supported || manager == null) return 0;
            if (cells == null || records == null || cells.Count != records.Count) return 0;
            Dictionary<IntVector2, GoopNativeCell> wanted = new Dictionary<IntVector2, GoopNativeCell>();
            HashSet<long> scopeChunks = new HashSet<long>();
            for (int i = 0; i < cells.Count; i++)
            {
                wanted[cells[i]] = records[i];
                scopeChunks.Add(GoopNativeChunkKey(cells[i].x >> 4, cells[i].y >> 4));
            }
            float started = Time.realtimeSinceStartup;
            goopNativeInstalling = true;
            int restored = 0;
            try
            {
                foreach (KeyValuePair<IntVector2, GoopNativeCell> pair in wanted)
                {
                    goopLens.Calls.Add(manager, pair.Key, 1f, true, sourceId, sourceFrameCount);
                    goopNativeBlockCells++;
                }
                // R2 (plan §4.2): one native map handle per batch, taken after the positions are
                // added so both the (optional) legacy extras scan and the write loop read it
                // through the same object.  sweepExtras=false is the new install write path: it
                // only adds and writes; the extras are removed by the caller's budgeted Sweep.
                System.Collections.IDictionary map = GoopNativeCells(manager);
                if (map != null && sweepExtras && goopLens.removePosition != null)
                {
                    List<IntVector2> extras = new List<IntVector2>();
                    foreach (object key in map.Keys)
                    {
                        IntVector2 cell = (IntVector2)key;
                        if (wanted.ContainsKey(cell)) continue;
                        // A cell another slice of this same install will write is not
                        // an extra: the keep-set is the whole snapshot's cell set.
                        if (keep != null && keep.Contains(cell)) continue;
                        if (!authoritative && scopeChunks != null
                            && !scopeChunks.Contains(GoopNativeChunkKey(cell.x >> 4, cell.y >> 4)))
                            continue;
                        extras.Add(cell);
                    }
                    for (int i = 0; i < extras.Count; i++)
                    {
                        goopLens.Calls.Remove(manager, extras[i]);
                        goopNativeBlockExtras++;
                    }
                }
                foreach (KeyValuePair<IntVector2, GoopNativeCell> pair in wanted)
                {
                    object data = map != null ? map[pair.Key] : null;
                    if (data == null) continue;
                    GoopNativeWrite(manager, data, pair.Value);
                    MarkGoopCellDirty(manager, pair.Key);
                    restored++;
                }
                goopNativeInstalls++;
                goopNativeInstallCells += restored;
                return restored;
            }
            catch (Exception exception)
            {
                goopNativeRestoreFails++;
                LogBoth("Goop native batch restore failed: " + exception.Message);
                return restored;
            }
            finally
            {
                goopNativeInstalling = false;
                float elapsed = (Time.realtimeSinceStartup - started) * 1000f;
                goopNativeInstallMsTotal += elapsed;
                if (elapsed > goopNativeInstallMsPeak) goopNativeInstallMsPeak = elapsed;
            }
        }

        // R2 (plan §3.2): the sweepable half of the old per-batch authoritative scan.  The
        // caller collects a manager's keys once, then removes the cells its claim does not hold
        // at its own pace.  The terminal map equals the legacy union-of-batches sweep.
        private int GoopNativeCollectCells(DeadlyDeadlyGoopManager manager, List<IntVector2> target)
        {
            if (goopLens == null || !goopLens.supported || manager == null) return 0;
            System.Collections.IDictionary map = GoopNativeCells(manager);
            if (map == null) return 0;
            if (target == null) return map.Count;
            foreach (object key in map.Keys) target.Add((IntVector2)key);
            return target.Count;
        }

        // One-cell removal for the budgeted Sweep stage; true when the native call ran.
        private bool GoopNativeRemoveCell(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (goopLens == null || !goopLens.supported || manager == null) return false;
            if (goopLens.removePosition == null) return false;
            System.Collections.IDictionary map = GoopNativeCells(manager);
            if (map == null || !map.Contains(cell)) return false;
            // A sweep removal is a replay of a decision this end already made: the capture gate must
            // not read it as client-authored goop.
            goopCellReplayGuard++;
            try { goopLens.Calls.Remove(manager, cell); }
            finally { if (goopCellReplayGuard > 0) goopCellReplayGuard--; }
            goopNativeSweepRemoves++;
            return true;
        }


        // ---- #254: per-cell replay and pre-state reads ---------------------------------------------

        // Pre-state of one native cell, for the capture side's transition/nesting decisions.  False
        // means the adapter cannot read the map at all (unsupported); the caller publishes
        // conservatively then instead of silently dropping the event.
        internal bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out bool exists, out bool onFire)
        {
            exists = false;
            onFire = false;
            if (goopLens == null || !goopLens.supported || manager == null) return false;
            System.Collections.IDictionary map = GoopNativeCells(manager);
            if (map == null) return false;
            if (goopLens.readLightFast != null)
            {
                GoopNativeLightCell record = new GoopNativeLightCell();
                exists = goopLens.readLightFast(map, cell, ref record);
                onFire = exists && record.isOnFire;
                return true;
            }
            object data = map[cell];
            if (data == null) return true;
            exists = true;
            if (goopLens.isOnFire != null) onFire = (bool)goopLens.isOnFire.GetValue(data);
            return true;
        }

        internal bool GoopNativeCellExists(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            bool exists, onFire;
            return GoopNativeCellState(manager, cell, out exists, out onFire) && exists;
        }

        // The four replay entries.  Each calls the *same* native method the host called, so the
        // receiver's state is produced by the original code rather than a second implementation.
        internal bool GoopReplayCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell, float fraction)
        {
            if (goopLens == null || !goopLens.supported || manager == null || goopLens.addPosition == null)
                return false;
            goopLens.Calls.Add(manager, cell, fraction, false, -1, -1);
            // Native SetDirty owns chunk plus neighbor invalidation. Do not scan or
            // rebuild the room's mesh here; loading is rejected before this replay.
            return true;
        }

        internal bool GoopReplayCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (goopLens == null || !goopLens.supported || manager == null || goopLens.removePosition == null)
                return false;
            goopLens.Calls.Remove(manager, cell);
            return true;
        }

        internal bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (goopLens == null || !goopLens.supported || manager == null || goopLens.igniteCell == null)
                return false;
            // #1995: Native IgniteCell indexes m_goopedCells[cell] without ContainsKey.
            // If the cell is absent on the receiver (e.g., already decayed/cleared), treat it
            // as a benign no-op matching native IgniteGoopCircle rather than throwing
            // KeyNotFoundException and stalling the goop repair cut indefinitely.
            if (!GoopNativeCellExists(manager, cell))
                return true;
            goopLens.Calls.Ignite(manager, cell);
            return true;
        }

        // The force-clear entry is static and carries its argument verbatim (the shipping conversion to
        // a manager-local cell happens inside it), so the replay passes the same IntVector2.
        internal bool GoopReplayCellForceClear(int x, int y)
        {
            if (goopLens == null || !goopLens.supported || goopLens.forceClear == null) return false;
            goopLens.Calls.ForceClear(new IntVector2(x, y));
            return true;
        }

        private void MarkGoopCellDirty(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (goopLens == null || goopLens.setDirty == null) return;
            goopLens.Calls.Dirty(manager, cell);
        }

        private void ClearGoopNativeCells(DeadlyDeadlyGoopManager manager)
        {
            if (goopLens == null || !goopLens.supported || manager == null) return;
            System.Collections.IDictionary cells = GoopNativeCells(manager);
            if (cells == null || cells.Count == 0) return;
            List<IntVector2> keys = new List<IntVector2>();
            foreach (object key in cells.Keys) keys.Add((IntVector2)key);
            // #254 (shipping IL, superseding this comment's earlier reading): the static
            // ForceClearGoopsInCell walks every manager and calls RemoveGoopedPosition, i.e. it
            // clears *occupancy*, not just the effect.  The native removal entry is still the direct
            // way to empty this manager, so it stays the primary path here.  Both calls are replays,
            // so the capture gate is told not to read them as client-authored goop.
            goopCellReplayGuard++;
            try
            {
                for (int i = 0; i < keys.Count; i++)
                {
                    if (goopLens.removePosition != null)
                        goopLens.removePosition.Invoke(manager, new object[] { keys[i] });
                    else
                        goopLens.clearCell.Invoke(manager, new object[] { keys[i] });
                }
            }
            finally { if (goopCellReplayGuard > 0) goopCellReplayGuard--; }
        }

        // ---- replay ageing + the cell-set digest (2026-09-20, round 2) ----

        // A replayed op can only use its transported remainder for the expired sentinel: the native
        // entry starts every cell it creates at that cell's full lifespan.  A replay that arrives
        // `age` seconds late therefore leaves this end holding terrain the authority has already
        // spent - measured as the receiver sweeping ~25k cells as "extras" on the next snapshot
        // (`na=...:blk54870:ex25452`, all three clients alike) and as the four windows showing
        // visibly different amounts of green.  The initial life is deterministic on both ends (both
        // compute the same radial fraction), so `current - age` is the authority's own remainder for
        // that cell.  Only cells stamped in *this* frame are touched - exactly the set this apply
        // just created - so a cell a live op owns keeps its own life, and the scan is bounded by the
        // op's own box instead of the floor's whole cell map.
        internal int GoopNativeAgeCells(DeadlyDeadlyGoopManager manager, GoopOpWire op, float ageSeconds,
            float fullLifespan)
        {
            if (goopLens == null || !goopLens.supported || manager == null || ageSeconds <= 0f) return 0;
            System.Collections.IDictionary map = GoopNativeCells(manager);
            if (map == null || map.Count == 0) return 0;
            float grid = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            if (grid <= 0f) return 0;
            int minX, maxX, minY, maxY;
            if (!GoopOpBox(op, grid, out minX, out maxX, out minY, out maxY)) return 0;
            long boxCells = (long)(maxX - minX + 1) * (maxY - minY + 1);
            if (boxCells > GoopNativeAgeBoxCap) { goopNativeAgeBoxSkips++; return 0; }
            int frame = Time.frameCount;
            int aged = 0;
            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    IntVector2 cell = new IntVector2(x, y);
                    object data = map[cell];
                    if (data == null) continue;
                    if (GoopHasNewerCellCreation(cell, op.opId)) continue;
                    if ((uint)(int)goopLens.frameGooped.GetValue(data) != (uint)frame) continue;
                    if (!GoopOpCoversCell(op, cell, grid)) continue;
                    float remaining = (float)goopLens.remainingLifespan.GetValue(data);
                    if (remaining == float.MaxValue) continue;      // eternal: nothing to age
                    // Never shorten a cell that is already at least as old as the authority's own
                    // remainder: the correction exists to remove the *excess* life a late replay hands
                    // out, so being unable to over-shorten makes it idempotent and safe against a
                    // cell another op in this same frame just refreshed.
                    if (remaining <= fullLifespan - ageSeconds) continue;
                    float next = remaining - ageSeconds;
                    if (next < 0f) next = 0f;
                    goopLens.remainingLifespan.SetValue(data, next);
                    MarkGoopCellDirty(manager, cell);
                    aged++;
                }
            }
            return aged;
        }

        // The box the native entry iterates for this shape, in grid units and rounded outward, so no
        // cell the call could have written is missed.  Removing shapes and the transformations have
        // no creation box of their own: they never stamp `frameGooped`, so they are not aged.
        private static bool GoopOpBox(GoopOpWire op, float grid, out int minX, out int maxX,
            out int minY, out int maxY)
        {
            minX = maxX = minY = maxY = 0;
            if (op.kind == GoopWire.OpAddCell)
            {
                // One cell: the record carries the m_goopedCells key in ax/ay (see the #254 wire
                // contract), so the aging scan is exactly that cell.
                minX = maxX = (int)op.ax;
                minY = maxY = (int)op.ay;
                return true;
            }
            if (op.kind == GoopWire.OpRect)
            {
                minX = Mathf.FloorToInt(Mathf.Min(op.ax, op.bx) / grid);
                maxX = Mathf.CeilToInt(Mathf.Max(op.ax, op.bx) / grid);
                minY = Mathf.FloorToInt(Mathf.Min(op.ay, op.by) / grid);
                maxY = Mathf.CeilToInt(Mathf.Max(op.ay, op.by) / grid);
                return true;
            }
            if (op.kind == GoopWire.OpLine)
            {
                float r = op.cx;
                minX = Mathf.FloorToInt((Mathf.Min(op.ax, op.bx) - r) / grid);
                maxX = Mathf.CeilToInt((Mathf.Max(op.ax, op.bx) + r) / grid) - 1;
                minY = Mathf.FloorToInt((Mathf.Min(op.ay, op.by) - r) / grid);
                maxY = Mathf.CeilToInt((Mathf.Max(op.ay, op.by) + r) / grid) - 1;
                return true;
            }
            if (op.kind == GoopWire.OpCircle || op.kind == GoopWire.OpRing)
            {
                float r = op.kind == GoopWire.OpRing ? op.by : op.bx;
                minX = Mathf.FloorToInt((op.ax - r) / grid);
                maxX = Mathf.CeilToInt((op.ax + r) / grid);
                minY = Mathf.FloorToInt((op.ay - r) / grid);
                maxY = Mathf.CeilToInt((op.ay + r) / grid);
                return true;
            }
            return false;
        }

        // Membership, mirroring the comparisons the native entries make (per-cell grid distance for
        // the round shapes, the point box for rect, the point-to-segment distance for line).
        // A cell this datagram created and that lies inside one of its ops is that op's own cell.
        private static bool GoopOpCoversCell(GoopOpWire op, IntVector2 cell, float grid)
        {
            if (op.kind == GoopWire.OpAddCell)
                return cell.x == (int)op.ax && cell.y == (int)op.ay;
            float x = (float)cell.x * grid, y = (float)cell.y * grid;
            if (op.kind == GoopWire.OpRect)
                return x >= Mathf.Min(op.ax, op.bx) && x <= Mathf.Max(op.ax, op.bx)
                    && y >= Mathf.Min(op.ay, op.by) && y <= Mathf.Max(op.ay, op.by);
            if (op.kind == GoopWire.OpLine)
            {
                float startX = op.ax / grid, startY = op.ay / grid;
                float segmentX = op.bx / grid - startX, segmentY = op.by / grid - startY;
                float lengthSquared = segmentX * segmentX + segmentY * segmentY;
                float progress = lengthSquared == 0f ? 0f : Mathf.Clamp01(
                    ((cell.x - startX) * segmentX + (cell.y - startY) * segmentY) / lengthSquared);
                float distanceX = cell.x - (startX + progress * segmentX);
                float distanceY = cell.y - (startY + progress * segmentY);
                float radius = op.cx / grid;
                return distanceX * distanceX + distanceY * distanceY < radius * radius;
            }
            float dx = (float)cell.x - op.ax / grid;
            float dy = (float)cell.y - op.ay / grid;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            if (op.kind == GoopWire.OpRing) return dist >= op.bx / grid && dist <= op.by / grid;
            return dist < op.bx / grid;
        }

        // The mechanical four-end comparison: per definition, how many cells this end really holds and
        // an order-independent digest of them.  The fixture's `goop=x/y` is a *local apply count*
        // (`window.goopOps = window.goopCells`), so it cannot see a desync at all; this number can, and
        // it compares as text across the four logs.  A cell whose remaining life is already inside the
        // fade tail is excluded, because the game itself stops treating it as goop there
        // (`IsPositionInGoop` reads `remainingLifespan > goopDefinition.fadePeriod`).
        private long goopDigestCells, goopDigestManagers;
        private uint goopDigestSum;
        // Round 3: the same pair over *every* occupied cell, fade tail included, so a four-end
        // comparison can separate "different terrain" from "same terrain at a different fade phase".
        private long goopDigestRawCells;
        private uint goopDigestRawSum;
        // #254 (plan MF5): the fire/electrified/frozen state of every occupied cell, hashed the same
        // way as the occupancy pair.  Two ends can hold the same cells while one of them is burning
        // where the other is not - exactly the divergence a per-cell ignition capture is meant to
        // remove - so the run table compares this pair next to the occupancy pair.
        private long goopDigestStateCells;
        private uint goopDigestStateSum;
        private int goopDigestSampleCount;
        private readonly StringBuilder goopDigestText = new StringBuilder(96);

        private string DescribeGoopCellDigest()
        {
            if (goopLens == null || !goopLens.supported) return "-";
            goopDigestCells = 0; goopDigestManagers = 0; goopDigestSum = 0u; goopDigestSampleCount = 0;
            goopDigestRawCells = 0; goopDigestRawSum = 0u;
            goopDigestStateCells = 0; goopDigestStateSum = 0u;
            goopDigestText.Length = 0;
            try
            {
                List<DeadlyDeadlyGoopManager> all = StaticReferenceManager.AllGoops;
                if (all == null) return "-";
                for (int i = 0; i < all.Count; i++)
                {
                    DeadlyDeadlyGoopManager manager = all[i];
                    if (manager == null || manager.goopDefinition == null) continue;
                    System.Collections.IDictionary map = GoopNativeCells(manager);
                    if (map == null || map.Count == 0) continue;
                    float fade = manager.goopDefinition.fadePeriod;
                    uint nameHash = GoopDigestNameHash(manager.goopDefinition.name);
                    long cells = 0, rawCells = 0, stateCells = 0;
                    uint sum = 0u, rawSum = 0u, stateSum = 0u;
                    foreach (System.Collections.DictionaryEntry entry in map)
                    {
                        object data = entry.Value;
                        if (data == null) continue;
                        IntVector2 cell = (IntVector2)entry.Key;
                        uint h = (uint)cell.x * 73856093u ^ (uint)cell.y * 19349663u ^ nameHash;
                        h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
                        // Round 3: the raw pair counts every occupied cell, so "does this end hold the
                        // same terrain" is answerable without the fade phase entering into it.  The
                        // filtered pair (life above the definition's fade period) is what the game
                        // itself calls goop (`IsPositionInGoop`), and the difference between the two is
                        // the fade tail - the earlier comparison could not tell "192 cells missing" from
                        // "192 cells further into their fade", which is exactly what the boss floor's
                        // 4077 vs 3885 plateau needed.
                        rawSum += h;
                        rawCells++;
                        byte stateBits = (byte)(((bool)goopLens.isOnFire.GetValue(data) ? 1 : 0)
                            | ((bool)goopLens.isElectrified.GetValue(data) ? 2 : 0)
                            | ((bool)goopLens.isFrozen.GetValue(data) ? 4 : 0));
                        uint stateHash = h ^ ((uint)(stateBits * 2654435761u));
                        stateHash *= 2246822519u; stateHash ^= stateHash >> 13;
                        stateSum += stateHash;
                        stateCells++;
                        if ((float)goopLens.remainingLifespan.GetValue(data) <= fade) continue;
                        sum += h;
                        cells++;
                    }
                    goopDigestCells += cells;
                    goopDigestRawCells += rawCells;
                    goopDigestManagers++;
                    goopDigestSum += sum;
                    goopDigestRawSum += rawSum;
                    // The per-definition sample is bounded: at most four definitions, so one diag
                    // line always carries the attribution without growing with the floor.  The lifespan
                    // parameters ride along because the op-expiry arithmetic uses them (`lifespan +
                    // fadePeriod`), and whether the native cell life can exceed that bound is the
                    // question a replay sentinel turns on.
                    if (rawCells == 0 || goopDigestSampleCount >= 4) continue;
                    goopDigestSampleCount++;
                    if (goopDigestText.Length > 0) goopDigestText.Append(',');
                    GoopDefinition definition = manager.goopDefinition;
                    goopDigestText.Append(definition.name).Append('=')
                        .Append(cells).Append('/').Append(sum.ToString("X8"))
                        .Append('/').Append(rawCells).Append('/').Append(rawSum.ToString("X8"))
                        .Append("|L").Append(definition.lifespan.ToString("F1"))
                        .Append("/F").Append(definition.fadePeriod.ToString("F1"))
                        .Append("/R").Append(definition.lifespanRadialReduction.ToString("F1"))
                        .Append("/U").Append(definition.usesLifespan ? "1" : "0");
                }
            }
            catch (Exception exception)
            {
                return "err:" + exception.GetType().Name;
            }
            string sample = goopDigestText.Length == 0 ? "none" : goopDigestText.ToString();
            return goopDigestCells + "/" + goopDigestSum.ToString("X8")
                + "[raw" + goopDigestRawCells + "/" + goopDigestRawSum.ToString("X8")
                + " st" + goopDigestStateCells + "/" + goopDigestStateSum.ToString("X8")
                + " m" + goopDigestManagers + " " + sample + "]";
        }

        // Definition names are few and short; the digest runs once per diag line, so hashing the name
        // per definition (not per cell) is the whole cost.
        private static uint GoopDigestNameHash(string name)
        {
            uint hash = 2166136261u;
            if (name == null) return hash;
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= (byte)(name[i] & 0xFF);
                hash *= 16777619u;
            }
            return hash;
        }


        // ---- #254 capture selftest (PREREG §7) ----------------------------------------------------

        // One injection per run on the host, and only when ETGM_GOOP_CAPTURE_SELFTEST=1.  It is the
        // positive control for the four capture classes: without it a natural count of 0 cannot be
        // told apart from a capture path that never ran.  Every sample is a real native call, so it
        // travels through the same hooks, journal and wire as any other goop change.
        // Returns true only when all four classes have injected at least once over the run (the caller
        // uses that to decide whether this run's positive control is satisfied or must keep retrying).
        // A class that already injected is not injected again: re-running ④ every attempt would open a
        // new cell each time, and ②/③ reuse the free cell ④ created (`goopCellSelfTestCell`) so they
        // retry against that same cell instead of a fresh one.
        private bool RunGoopCellCaptureSelfTest()
        {
            const string tag = " :injected";
            if (goopLens == null || !goopLens.supported)
            {
                if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest" + tag + "=0 (native adapter unsupported)");
                return false;
            }
            float grid = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            List<DeadlyDeadlyGoopManager> all = StaticReferenceManager.AllGoops;
            if (grid <= 0f || all == null)
            {
                if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest" + tag + "=0 (no grid/managers)");
                return false;
            }
            DeadlyDeadlyGoopManager manager = null;
            IntVector2 corner = default(IntVector2);
            IntVector2 free = default(IntVector2);
            bool haveFree = false;
            for (int i = 0; i < all.Count && manager == null; i++)
            {
                DeadlyDeadlyGoopManager candidate = all[i];
                if (candidate == null || candidate.goopDefinition == null) continue;
                System.Collections.IDictionary map = GoopNativeCells(candidate);
                if (map == null || map.Count == 0) continue;
                bool first = true;
                IntVector2 min = default(IntVector2);
                foreach (object key in map.Keys)
                {
                    IntVector2 cell = (IntVector2)key;
                    if (first || cell.x < min.x || (cell.x == min.x && cell.y < min.y))
                    { min = cell; first = false; }
                }
                manager = candidate;
                corner = min;
                IntVector2[] neighbours = new IntVector2[] {
                    new IntVector2(min.x + 1, min.y), new IntVector2(min.x - 1, min.y),
                    new IntVector2(min.x, min.y + 1), new IntVector2(min.x, min.y - 1) };
                for (int n = 0; n < neighbours.Length; n++)
                {
                    if (map.Contains(neighbours[n])) continue;
                    free = neighbours[n];
                    haveFree = true;
                    break;
                }
            }
            if (manager == null)
            {
                if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest" + tag + "=0 (no goop manager with cells)");
                return false;
            }
            if (goopCellSelfTestCellValid) free = goopCellSelfTestCell;
            // ④ AddGoopPoints: the beam's own entry, one point, a radius its bitmap turns into at least
            // the centre cell (RoundToInt(0.6) = 1).  Only while the class is missing; the cell it
            // creates is remembered so ②/③ retry against it instead of opening a new one.
            if (goopCellInjectedAdd == 0)
            {
                if (!haveFree)
                {
                    if (SelfTestAttemptShouldLog())
                        LogBoth("Goop capture selftest ④ FAIL :injNoFreeCell" + tag);
                }
                else
                {
                    List<Vector2> points = new List<Vector2>();
                    points.Add(new Vector2(free.x * grid, free.y * grid));
                    manager.AddGoopPoints(points, grid * 0.6f, Vector2.zero, 0f);
                    if (GoopNativeCellExists(manager, free))
                    {
                        goopCellInjectedAdd++;
                        goopCellInjected++;
                        goopCellSelfTestCell = free;
                        goopCellSelfTestCellValid = true;
                        LogBoth("Goop capture selftest ④ AddCell" + tag + " cell=" + free.x + "," + free.y);
                    }
                    else if (SelfTestAttemptShouldLog())
                        LogBoth("Goop capture selftest ④ FAIL :injAddMiss" + tag);
                }
            }
            // ① IgniteCell: an independent manager with an ignitable definition and the first cell
            // that is not already burning (the transition the capture de-duplicates on).  Only while
            // the class is missing; every attempt re-scans, so a later floor can still land it.
            if (goopCellInjectedIgnite == 0)
            {
                bool ignitable = false, ignited = false;
                for (int i = 0; i < all.Count && !ignited; i++)
                {
                    DeadlyDeadlyGoopManager candidate = all[i];
                    if (candidate == null || candidate.goopDefinition == null
                        || !candidate.goopDefinition.CanBeIgnited) continue;
                    System.Collections.IDictionary map = GoopNativeCells(candidate);
                    if (map == null || map.Count == 0) continue;
                    ignitable = true;
                    int scanned = 0;
                    foreach (object key in map.Keys)
                    {
                        if (scanned >= 16) break;
                        scanned++;
                        IntVector2 cell = (IntVector2)key;
                        object data = map[cell];
                        if (data == null) continue;
                        if (goopLens.isOnFire != null && (bool)goopLens.isOnFire.GetValue(data)) continue;
                        goopLens.igniteCell.Invoke(candidate, new object[] { cell });
                        bool exists, onFire;
                        GoopNativeCellState(candidate, cell, out exists, out onFire);
                        if (onFire)
                        {
                            goopCellInjectedIgnite++;
                            goopCellInjected++;
                            ignited = true;
                            LogBoth("Goop capture selftest ① IgniteCell" + tag + " cell=" + cell.x + "," + cell.y);
                        }
                        else if (SelfTestAttemptShouldLog())
                            LogBoth("Goop capture selftest ① FAIL :injNoIgnitableCell" + tag);
                        break;
                    }
                }
                if (!ignitable && SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest ① FAIL :injNoIgnitable" + tag);
            }
            // ② RemoveGoopedPosition: the cell ④ created, reused across attempts (a no-op when ④ missed).
            if (goopCellInjectedRemove == 0)
            {
                if (goopCellSelfTestCellValid && GoopNativeCellExists(manager, free))
                {
                    goopLens.removePosition.Invoke(manager, new object[] { free });
                    if (!GoopNativeCellExists(manager, free))
                    {
                        goopCellInjectedRemove++;
                        goopCellInjected++;
                        LogBoth("Goop capture selftest ② RemoveCell" + tag + " cell=" + free.x + "," + free.y);
                    }
                    else if (SelfTestAttemptShouldLog())
                        LogBoth("Goop capture selftest ② FAIL :injRemoveSkipped" + tag);
                }
                else if (SelfTestAttemptShouldLog())
                    LogBoth("Goop capture selftest ② FAIL :injRemoveSkipped" + tag);
            }
            // ③ ForceClearGoopsInCell: once per run, called with the sample cell's key as its argument
            // (the op carries that argument verbatim and replays the same call).
            if (goopCellInjectedForceClear == 0)
            {
                IntVector2 target = goopCellSelfTestCellValid ? free : corner;
                goopLens.forceClear.Invoke(null, new object[] { new IntVector2(target.x, target.y) });
                goopCellInjectedForceClear++;
                goopCellInjected++;
                LogBoth("Goop capture selftest ③ ForceClear" + tag + " cell=" + target.x + "," + target.y);
            }
            bool complete = goopCellInjectedAdd > 0 && goopCellInjectedRemove > 0
                && goopCellInjectedIgnite > 0 && goopCellInjectedForceClear > 0;
            if (complete)
                LogBoth("Goop capture selftest done" + tag + "=" + goopCellInjected
                    + " classes=" + (goopCellInjectedAdd > 0 ? 1 : 0) + (goopCellInjectedRemove > 0 ? 1 : 0)
                    + (goopCellInjectedIgnite > 0 ? 1 : 0) + (goopCellInjectedForceClear > 0 ? 1 : 0));
            return complete;
        }

        private string DescribeGoopNative()
        {
            string state = goopLens == null ? "n/a" : (goopLens.supported ? "ok" : "unsupported");
            return "na=" + state + ":" + (goopLens != null ? goopLens.resolved : 0)
                + "/" + (goopLens != null ? goopLens.required : 0)
                + ":rd" + goopNativeReads + ":wr" + goopNativeRestores + ":wf" + goopNativeRestoreFails
                + ":ms" + goopNativeInstallMsPeak.ToString("F1") + ":eff" + goopNativeEffectsDuringInstall
                + ":blk" + goopNativeBlockCells + ":ex" + goopNativeBlockExtras
                + ":swr" + goopNativeSweepRemoves
                + ":ig" + goopNativeIgnitions + "/" + goopNativeIgnitionsDuringInstall
                // #254: the four per-cell native entry counts plus the AddGoopPoints invocation count
                // (④ publishes per cell, so its call count is exclusion evidence).
                + ":nca" + goopNativeCellAdds + ":ncr" + goopNativeCellRemoves
                + ":nci" + goopNativeCellIgnites + ":ncf" + goopNativeCellForceClears
                + ":ncp" + goopNativeCellAddPointsCalls;
        }
    }
}
