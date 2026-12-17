using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcMuncherCycle
        {
            public EtgMultiplayerPlugin plugin;
            public GunberMuncherController owner;
            public NpcGunPayment payment;
            public object routine;
            public long debitSequence, rewardSequence;
            public int generation;
            public bool pending, moving, completed, failed;
        }

        private static FieldInfo npcMuncherRoutineOwner;
        private static readonly FieldInfo NpcMuncherFirst = AccessTools.Field(typeof(GunberMuncherController), "m_first");
        private static readonly FieldInfo NpcMuncherSecond = AccessTools.Field(typeof(GunberMuncherController), "m_second");
        private sealed class MuncherCyclesState
        {
            public readonly Dictionary<GunberMuncherController, NpcMuncherCycle> npcMuncherCycles =
                new Dictionary<GunberMuncherController, NpcMuncherCycle>();
            public bool npcMuncherCyclesReady;
            public int npcMuncherCycleGeneration;
        }

        private readonly MuncherCyclesState muncherCycles = new MuncherCyclesState();

        partial void InstallNpcMuncherCycleHooks(Harmony harmony)
        {
            Type iterator = null;
            foreach (Type nested in typeof(GunberMuncherController).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                if (nested.Name.StartsWith("<DoReward>", StringComparison.Ordinal))
                {
                    if (iterator != null) throw new InvalidOperationException("Ambiguous Muncher cycle iterator.");
                    iterator = nested;
                }
            if (iterator == null || NpcMuncherFirst == null || NpcMuncherSecond == null)
                throw new MissingMemberException("Muncher cycle metadata.");
            npcMuncherRoutineOwner = null;
            foreach (FieldInfo field in iterator.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (field.FieldType == typeof(GunberMuncherController))
                {
                    if (npcMuncherRoutineOwner != null) throw new InvalidOperationException("Ambiguous Muncher cycle owner.");
                    npcMuncherRoutineOwner = field;
                }
            MethodInfo body = AccessTools.Method(iterator, "MoveNext", Type.EmptyTypes);
            MethodInfo dispose = null;
            foreach (MethodInfo method in iterator.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if ((method.Name == "Dispose" || method.Name == "System.IDisposable.Dispose")
                    && method.GetParameters().Length == 0) dispose = method;
            if (npcMuncherRoutineOwner == null || body == null || body.ReturnType != typeof(bool) || dispose == null)
                throw new MissingMemberException("Muncher cycle MoveNext.");
            harmony.Patch(AccessTools.Method(typeof(GunberMuncherController), "DoReward", new Type[] { typeof(PlayerController) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcMuncherCycleFactory"));
            harmony.Patch(body, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcMuncherCycleMovePrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcMuncherCycleMoveFinalizer"));
            harmony.Patch(dispose, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcMuncherCycleDispose"));
            muncherCycles.npcMuncherCyclesReady = true;
        }

        private bool NpcMuncherCycleCurrent(NpcMuncherCycle cycle)
        {
            NpcMuncherCycle known;
            return cycle.plugin == this && cycle.owner != null
                && cycle.generation == muncherCycles.npcMuncherCycleGeneration
                && muncherCycles.npcMuncherCycles.TryGetValue(cycle.owner, out known) && ReferenceEquals(known, cycle)
                && cycle.payment != null && NpcGunPaymentCurrent(cycle.payment);
        }

        private static bool NpcMuncherSlotsEmpty(GunberMuncherController owner)
        {
            // Check the native fields, not a prefab-id or a destroyed-object equality shortcut.
            return ReferenceEquals(NpcMuncherFirst.GetValue(owner), null)
                && ReferenceEquals(NpcMuncherSecond.GetValue(owner), null);
        }

        private static bool NpcMuncherNativeReusable(GunberMuncherController owner)
        {
            PlayMakerFSM fsm = owner.GetComponent<PlayMakerFSM>();
            if (fsm == null || fsm.FsmVariables == null) return false;
            var usable = fsm.FsmVariables.FindFsmBool("canBeUsed");
            return usable != null && usable.Value;
        }

        partial void CanBeginNpcMuncherPayment(GunberMuncherController owner, ref bool allowed)
        {
            allowed = false;
            if (!muncherCycles.npcMuncherCyclesReady || owner.IsProcessing) return;
            foreach (GunberMuncherController key in new List<GunberMuncherController>(muncherCycles.npcMuncherCycles.Keys))
                if (key == null) muncherCycles.npcMuncherCycles.Remove(key);
            NpcMuncherCycle cycle;
            if (!muncherCycles.npcMuncherCycles.TryGetValue(owner, out cycle))
            {
                allowed = muncherCycles.npcMuncherCycles.Count < 256 && !owner.ShouldGiveReward;
                return;
            }
            if (!NpcMuncherCycleCurrent(cycle) || cycle.failed || cycle.pending || cycle.moving) return;
            if (cycle.completed && !owner.CanBeReused) return;
            allowed = !owner.ShouldGiveReward || (owner.CanBeReused && cycle.completed
                && cycle.debitSequence == cycle.rewardSequence && NpcMuncherSlotsEmpty(owner)
                && NpcMuncherNativeReusable(owner));
        }

        partial void ObserveNpcMuncherPayment(NpcGunPayment payment, bool confirmed)
        {
            GunberMuncherController owner = payment.owner as GunberMuncherController;
            if (owner == null) return;
            NpcMuncherCycle cycle;
            if (!muncherCycles.npcMuncherCycles.TryGetValue(owner, out cycle))
            {
                if (muncherCycles.npcMuncherCycles.Count >= 256) throw new InvalidOperationException("Muncher cycle capacity reached.");
                cycle = new NpcMuncherCycle { plugin = this, owner = owner, generation = muncherCycles.npcMuncherCycleGeneration };
                muncherCycles.npcMuncherCycles.Add(owner, cycle);
            }
            if (!confirmed || !payment.removed || !NpcGunPaymentCurrent(payment) || cycle.pending || cycle.moving)
            {
                cycle.failed = true;
                return;
            }
            cycle.payment = payment;
            cycle.debitSequence++;
            // Consuming another exact gun invalidates the preceding completion's reuse permit.
        }

        public static void NpcMuncherCycleFactory(GunberMuncherController __instance, PlayerController __0, object __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            NpcMuncherCycle cycle;
            if (__instance == null || !plugin.muncherCycles.npcMuncherCycles.TryGetValue(__instance, out cycle)) return;
            try
            {
                if (!plugin.NpcMuncherCycleCurrent(cycle) || cycle.failed || cycle.pending
                    || __result == null || !ReferenceEquals(cycle.payment.player, __0)
                    || !__instance.ShouldGiveReward || __instance.IsProcessing
                    || cycle.debitSequence <= cycle.rewardSequence)
                {
                    cycle.failed = true;
                    return;
                }
                cycle.routine = __result;
                cycle.rewardSequence = cycle.debitSequence;
                cycle.pending = true;
                cycle.completed = false;
            }
            catch (Exception e) { cycle.failed = true; plugin.ReportNpcInteractionError(e); }
        }

        public static void NpcMuncherCycleMovePrefix(object __instance, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            try
            {
                GunberMuncherController owner = npcMuncherRoutineOwner.GetValue(__instance) as GunberMuncherController;
                NpcMuncherCycle cycle;
                if (owner == null || !plugin.muncherCycles.npcMuncherCycles.TryGetValue(owner, out cycle)
                    || !ReferenceEquals(cycle.routine, __instance) || !cycle.pending) return;
                if (cycle.failed || cycle.moving || !plugin.NpcMuncherCycleCurrent(cycle))
                {
                    cycle.failed = true;
                    return;
                }
                cycle.moving = true;
                __state = cycle;
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
        }

        public static Exception NpcMuncherCycleMoveFinalizer(object __state, bool __result, Exception __exception)
        {
            NpcMuncherCycle cycle = __state as NpcMuncherCycle;
            if (cycle == null) return __exception;
            try
            {
                if (__exception != null || !cycle.plugin.NpcMuncherCycleCurrent(cycle)) cycle.failed = true;
                if (!__result)
                {
                    cycle.pending = false;
                    cycle.completed = !cycle.failed && NpcMuncherSlotsEmpty(cycle.owner);
                    if (!cycle.completed) cycle.failed = true;
                }
            }
            catch (Exception e) { cycle.failed = true; cycle.plugin.ReportNpcInteractionError(e); }
            finally { cycle.moving = false; }
            return __exception;
        }

        public static void NpcMuncherCycleDispose(object __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                GunberMuncherController owner = npcMuncherRoutineOwner.GetValue(__instance) as GunberMuncherController;
                NpcMuncherCycle cycle;
                if (owner != null && plugin.muncherCycles.npcMuncherCycles.TryGetValue(owner, out cycle)
                    && ReferenceEquals(cycle.routine, __instance) && cycle.pending)
                {
                    cycle.failed = true;
                    cycle.pending = false;
                }
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
        }

        partial void ResetNpcMuncherCycles()
        {
            muncherCycles.npcMuncherCycleGeneration++;
            muncherCycles.npcMuncherCycles.Clear();
        }
    }
}
