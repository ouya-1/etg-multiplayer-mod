using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitNativePlayerKnife = 0x40;

        private void InstallKnifeDamageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "HandleCollision"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KnifeDamageTranspiler"));
        }

        public static IEnumerable<CodeInstruction> KnifeDamageTranspiler(IEnumerable<CodeInstruction> original)
        {
            FieldInfo player = AccessTools.Field(typeof(KnifeShieldEffect), "m_player");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo applyDamage = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyKnifeDamage");
            foreach (CodeInstruction instruction in original)
            {
                if (!instruction.Calls(damage))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                yield return new CodeInstruction(OpCodes.Ldfld, player);
                yield return new CodeInstruction(OpCodes.Call, applyDamage);
            }
        }

        public static void ApplyKnifeDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps,
            PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && player != null
                && GameManager.HasInstance && player == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerKnife, ref observation)) return;
            if (plugin != null && plugin.hosting && plugin.sessionStarted && player != null
                && GameManager.HasInstance && player == GameManager.Instance.PrimaryPlayer)
            {
                int previousSlot = plugin.applyingEffectAttributionSlot;
                plugin.applyingEffectAttributionSlot = 0;
                try
                {
                    health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                        ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
                }
                finally { plugin.applyingEffectAttributionSlot = previousSlot; }
            }
            else health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
        }
    }
}
