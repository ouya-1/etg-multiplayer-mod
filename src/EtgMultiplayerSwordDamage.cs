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
        private const byte EnemyHitNativePlayerSword = 0x80;

        private void InstallSwordDamageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Gun), "DealSwordDamageToEnemy"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SwordDamageTranspiler"));
        }

        public static IEnumerable<CodeInstruction> SwordDamageTranspiler(IEnumerable<CodeInstruction> original,
            ILGenerator generator)
        {
            LocalBuilder projectile = generator.DeclareLocal(typeof(Projectile));
            MethodInfo selectProjectile = AccessTools.Method(typeof(ProjectileModule), "GetCurrentProjectile", Type.EmptyTypes);
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo applyDamage = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplySwordDamage");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(damage))
                {
                    CodeInstruction gun = new CodeInstruction(OpCodes.Ldarg_0);
                    gun.labels.AddRange(instruction.labels);
                    gun.blocks.AddRange(instruction.blocks);
                    yield return gun;
                    yield return new CodeInstruction(OpCodes.Ldloc, projectile);
                    yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)6);
                    yield return new CodeInstruction(OpCodes.Call, applyDamage);
                }
                else
                {
                    yield return instruction;
                    if (instruction.Calls(selectProjectile))
                    {
                        yield return new CodeInstruction(OpCodes.Dup);
                        yield return new CodeInstruction(OpCodes.Stloc, projectile);
                    }
                }
            }
        }

        public static void ApplySwordDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps,
            Gun gun, Projectile projectile, float overrideForce)
        {
            EtgMultiplayerPlugin plugin = Instance;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted
                && GameManager.HasInstance && gun.CurrentOwner != null
                && gun.CurrentOwner == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerSword, ref observation,
                    overrideForce > 0f ? overrideForce : projectile.baseData.force)) return;
            health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
        }
    }
}
