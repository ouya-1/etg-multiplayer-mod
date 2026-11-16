using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool droppingGunSoulIntoPile;

        public static void GunSoulRecoveryPickupPrefix(PileOfDarkSoulsPickup __instance,
            PlayerController player, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            if (player != GameManager.Instance.PrimaryPlayer || __instance.TargetPlayerID != player.PlayerIDX
                || (bool)GunSoulPilePickedUp.GetValue(__instance)) return;
            plugin.gunSoulRecoveryPickupActive = true;
            __state = true;
        }

        public static void GunSoulRecoveryPickupPostfix(bool __state)
        {
            if (!__state) return;
            Instance.gunSoulRecoveryPickupActive = false;
            Instance.PersistClientRecovery();
        }

        public static Exception GunSoulRecoveryPickupFinished(Exception __exception, bool __state)
        {
            if (__state && Instance != null) Instance.gunSoulRecoveryPickupActive = false;
            return __exception;
        }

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
            try
            {
                DebrisObject dropped = player.DropPassiveItem(item);
                if (dropped != null) plugin.retiredPickupObjects.Remove(item.GetInstanceID());
                return dropped;
            }
            finally { plugin.droppingGunSoulIntoPile = false; }
        }
    }
}
