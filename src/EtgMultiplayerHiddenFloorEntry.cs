using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HutongGames.PlayMaker;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo HellEntryCryo = AccessTools.Field(typeof(HellDragZoneController), "m_cryoBool");

        private void InstallHiddenFloorEntryHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerEntered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientHellEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerFrame"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientHellEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleFlightCollider"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Fall"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientPitfallRouteTranspiler"));
        }

        public static bool ClientHellEntryPrefix(HellDragZoneController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            FsmBool cryo = (FsmBool)HellEntryCryo.GetValue(__instance);
            return cryo != null && cryo.Value;
        }

        public static bool ClientSecretFloorEntryPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static IEnumerable<CodeInstruction> ClientPitfallRouteTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo destination = AccessTools.Field(typeof(PlayerController), "LevelToLoadOnPitfall");
            MethodInfo filter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "FilterClientPitfallDestination");
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, destination))
                    yield return new CodeInstruction(OpCodes.Call, filter);
            }
        }

        public static string FilterClientPitfallDestination(string destination)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && plugin.IsClient && destination != "midgamesave"
                ? string.Empty : destination;
        }
    }
}
