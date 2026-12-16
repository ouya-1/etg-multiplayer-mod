using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string GhostDamageSource = "etgm-ghost";
        private HealthHaver ghostDamageTarget;

        private bool IsGhostDamage(HealthHaver health, string source)
        {
            return ghostDamageTarget == health && source == GhostDamageSource;
        }

        public static bool GhostFinalDamageAllowed(HealthHaver health, float damage, string source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsGhostDamage(health, source)) return true;
            float currentHealth = health.GetCurrentHealth();
            if (!(currentHealth > damage)) return false;
            float remainingHealth = currentHealth - damage;
            if (health.quantizeHealth)
                remainingHealth = BraveMathCollege.QuantizeFloat(remainingHealth, health.quantizedIncrement);
            return Mathf.Clamp(remainingHealth, health.minimumHealth, health.GetMaxHealth()) > 0f;
        }

        public static IEnumerable<CodeInstruction> GhostFinalDamageTranspiler(
            IEnumerable<CodeInstruction> original, ILGenerator generator)
        {
            FieldInfo armorReset = AccessTools.Field(typeof(HealthHaver), "NextDamageIgnoresArmor");
            foreach (CodeInstruction instruction in original)
            {
                yield return new CodeInstruction(instruction);
                if (instruction.opcode != OpCodes.Stfld || !Equals(instruction.operand, armorReset)) continue;
                Label continuation = generator.DefineLabel();
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldarg_3);
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostFinalDamageAllowed"));
                yield return new CodeInstruction(OpCodes.Brtrue, continuation);
                yield return new CodeInstruction(OpCodes.Ret);
                CodeInstruction resume = new CodeInstruction(OpCodes.Nop);
                resume.labels.Add(continuation);
                yield return resume;
            }
        }
    }
}
