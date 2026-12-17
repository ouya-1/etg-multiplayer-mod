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
            FieldInfo toggle = AccessTools.Field(typeof(GameStatsManager), "rainbowRunToggled");
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, toggle))
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadNpcRainbowMode"));
            }
        }

        public static bool ReadNpcRainbowMode(bool local)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.IsClient && plugin.sessionStarted && plugin.currentFloorDescriptor != null
                ? plugin.currentFloorDescriptor.rainbow : local;
        }
    }
}
