using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private ulong goopApplyingOpId;
        private bool goopApplyingCreation;
        private readonly Dictionary<IntVector2, GoopCellCreation> goopCellCreations =
            new Dictionary<IntVector2, GoopCellCreation>(GoopCellComparer);

        private struct GoopCellCreation
        {
            public DeadlyDeadlyGoopManager manager;
            public DeadlyDeadlyGoopManager.GoopPositionData data;
            public ulong opId;
        }

        private bool GoopHasNewerCellCreation(IntVector2 cell, ulong opId)
        {
            GoopCellCreation creation;
            if (!goopCellCreations.TryGetValue(cell, out creation)) return false;
            var map = GoopNativeCells(creation.manager);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (map == null || !map.TryGetValue(cell, out data) || !ReferenceEquals(data, creation.data))
            {
                goopCellCreations.Remove(cell);
                return false;
            }
            return creation.opId > opId;
        }

        public static bool GoopCausalAddPrefix(IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.goopApplyingCreation
                || !plugin.GoopHasNewerCellCreation(__0, plugin.goopApplyingOpId);
        }

        public static void GoopCausalAddWritten(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.goopApplyingCreation || plugin.goopNativeInstalling) return;
            var map = GoopNativeCells(manager);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (map == null || !map.TryGetValue(cell, out data) || data == null) return;
            plugin.goopCellCreations[cell] = new GoopCellCreation {
                manager = manager, data = data, opId = plugin.goopApplyingOpId };
        }

        public static IEnumerable<CodeInstruction> GoopCausalAddTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo dirty = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "SetDirty",
                new Type[] { typeof(IntVector2) });
            Type data = typeof(DeadlyDeadlyGoopManager).GetNestedType("GoopPositionData",
                BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo source = AccessTools.Field(data, "lastSourceID");
            MethodInfo written = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GoopCausalAddWritten");
            foreach (CodeInstruction instruction in original)
            {
                yield return instruction;
                if ((instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, source))
                    || instruction.Calls(dirty))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, written);
                }
            }
        }

        public static bool GoopCausalRemovePrefix(IntVector2 __0, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin == null || plugin.goopApplyingOpId == 0
                || !plugin.GoopHasNewerCellCreation(__0, plugin.goopApplyingOpId);
            return __state;
        }

        public static void GoopCausalRemovePostfix(DeadlyDeadlyGoopManager __instance,
            IntVector2 __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GoopCellCreation creation;
            if (__state && plugin != null && plugin.goopCellCreations.TryGetValue(__0, out creation)
                && ReferenceEquals(creation.manager, __instance)) plugin.goopCellCreations.Remove(__0);
        }

        public static void GoopCausalClearPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopCellCreations.Clear();
        }
    }
}
