using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool droppingGunSoulIntoPile;

        public static IEnumerable<CodeInstruction> GunSoulPileTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo drop = AccessTools.Method(typeof(PlayerController), "DropPassiveItem",
                new System.Type[] { typeof(PassiveItem) });
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (instruction.Calls(drop))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DropGunSoulIntoPile");
                }
                yield return instruction;
            }
        }

        public static DebrisObject DropGunSoulIntoPile(PlayerController player, PassiveItem item)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return player.DropPassiveItem(item);
            plugin.droppingGunSoulIntoPile = true;
            try { return player.DropPassiveItem(item); }
            finally { plugin.droppingGunSoulIntoPile = false; }
        }
    }
}
