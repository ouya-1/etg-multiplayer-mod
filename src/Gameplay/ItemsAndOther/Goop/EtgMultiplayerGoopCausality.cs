using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static bool GoopCausalAddPrefix(IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || plugin.goopState.Causality.AllowsAdd(__0);
        }

        public static void GoopCausalAddWritten(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopState.Causality.RecordWrite(manager, cell, plugin.goopNativeInstalling);
        }

        public static IEnumerable<CodeInstruction> GoopCausalAddTranspiler(IEnumerable<CodeInstruction> original)
        {
            return AddGoopCausalWriteWitnesses(original);
        }

        public static bool GoopCausalRemovePrefix(IntVector2 __0, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin == null || plugin.goopState.Causality.AllowsRemove(__0);
            return __state;
        }

        public static void GoopCausalRemovePostfix(DeadlyDeadlyGoopManager __instance,
            IntVector2 __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null) plugin.goopState.Causality.Remove(__instance, __0);
        }

        public static void GoopCausalClearPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopState.Causality.Clear();
        }
    }

    internal sealed partial class EtgMultiplayerGoopState
    {
        internal readonly GoopCellCausalityState Causality = new GoopCellCausalityState();
    }

    internal sealed class GoopCellCausalityState
    {
        internal ulong OpId { get; set; }
        internal bool Creating { get; set; }

        private struct Creation
        {
            public DeadlyDeadlyGoopManager manager;
            public DeadlyDeadlyGoopManager.GoopPositionData data;
            public ulong opId;
        }

        private readonly Dictionary<IntVector2, Creation> creations =
            new Dictionary<IntVector2, Creation>(EtgMultiplayerPlugin.GoopCellComparer);

        internal bool HasNewerCreation(IntVector2 cell, ulong opId)
        {
            Creation creation;
            if (!creations.TryGetValue(cell, out creation)) return false;
            if (!ReferenceEquals(EtgMultiplayerPlugin.GoopNativeCellData(creation.manager, cell), creation.data))
            {
                creations.Remove(cell);
                return false;
            }
            return creation.opId > opId;
        }

        internal bool AllowsAdd(IntVector2 cell) { return !Creating || !HasNewerCreation(cell, OpId); }
        internal bool AllowsRemove(IntVector2 cell) { return OpId == 0 || !HasNewerCreation(cell, OpId); }

        internal void RecordWrite(DeadlyDeadlyGoopManager manager, IntVector2 cell, bool installing)
        {
            if (!Creating || installing) return;
            var data = EtgMultiplayerPlugin.GoopNativeCellData(manager, cell);
            if (data != null) creations[cell] = new Creation { manager = manager, data = data, opId = OpId };
        }

        internal void Remove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            Creation creation;
            if (creations.TryGetValue(cell, out creation) && ReferenceEquals(creation.manager, manager))
                creations.Remove(cell);
        }

        internal void Clear() { creations.Clear(); }
    }
}
