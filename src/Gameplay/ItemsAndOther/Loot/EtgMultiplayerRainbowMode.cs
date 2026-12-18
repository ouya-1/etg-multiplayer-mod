using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static IEnumerable<CodeInstruction> NpcRainbowModeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return NpcRainbowModePolicy.Rewrite(instructions);
        }

        public static bool ReadNpcRainbowMode(bool local)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool client = plugin != null && plugin.IsClient;
            bool started = client && plugin.sessionStarted;
            FloorDescriptor floor = started ? plugin.currentFloorDescriptor : null;
            return NpcRainbowModePolicy.Select(local, client, started, floor == null ? (bool?)null : floor.rainbow);
        }
    }

    internal static class NpcRainbowModePolicy
    {
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo toggle = AccessTools.Field(typeof(GameStatsManager), "rainbowRunToggled");
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, toggle))
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadNpcRainbowMode"));
            }
        }

        internal static bool Select(bool local, bool client, bool started, bool? rainbow)
        {
            return client && started && rainbow.HasValue ? rainbow.Value : local;
        }
    }
}
