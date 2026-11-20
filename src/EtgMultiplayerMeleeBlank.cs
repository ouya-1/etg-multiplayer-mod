using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallMeleeBlankHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Gun), "HandleHeroSwordSlash"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeleeBlankTranspiler"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(KnifeShieldEffect), "HandleCollision"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeleeBlankTranspiler"));
        }

        private static IEnumerable<CodeInstruction> MeleeBlankTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo death = AccessTools.Method(typeof(Projectile), "DieInAir");
            MethodInfo blank = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MeleeBlankProjectile");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(death))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = blank;
                }
                yield return instruction;
            }
        }

        private static void MeleeBlankProjectile(Projectile projectile, bool suppressInAirEffects,
            bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly)
        {
            EtgMultiplayerPlugin plugin = Instance;
            uint id = 0;
            bool remote = plugin != null && plugin.IsClient
                && plugin.remoteProjectileIds.TryGetValue(projectile, out id);
            projectile.DieInAir(suppressInAirEffects, allowActorSpawns, allowProjectileSpawns, killedEarly);
            if (remote && !plugin.remoteProjectileIds.ContainsKey(projectile)) plugin.QueueProjectileContact(id);
        }
    }
}
