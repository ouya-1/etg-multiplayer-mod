using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitNativePlayerInstantEffect = 0x20;

        private void InstallPlayerInstantEffectDamageHooks(Harmony harmony)
        {
            MethodInfo moveNext = AccessTools.EnumeratorMoveNext(
                AccessTools.Method(typeof(InstantProjectileEffectModifier), "Start"));
            HarmonyMethod transpiler = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerInstantEffectTranspiler");
            foreach (CodeInstruction instruction in PatchProcessor.GetOriginalInstructions(moveNext))
            {
                if (instruction.opcode != OpCodes.Ldftn) continue;
                MethodInfo callback = instruction.operand as MethodInfo;
                ParameterInfo[] parameters = callback.GetParameters();
                if (parameters.Length == 2 && parameters[0].ParameterType == typeof(AIActor)
                    && parameters[1].ParameterType == typeof(float))
                    harmony.Patch(callback, transpiler: transpiler);
            }
            harmony.Patch(moveNext, transpiler: transpiler);
        }

        public static IEnumerable<CodeInstruction> PlayerInstantEffectTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            MethodInfo query = AccessTools.Method(typeof(RoomHandler), "ApplyActionToNearbyEnemies",
                new Type[] { typeof(Vector2), typeof(float), typeof(Action<AIActor, float>) });
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            FieldInfo modifier = null;
            if (__originalMethod.DeclaringType != typeof(InstantProjectileEffectModifier))
                foreach (FieldInfo field in __originalMethod.DeclaringType.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (field.FieldType == typeof(InstantProjectileEffectModifier)) modifier = field;
            foreach (CodeInstruction instruction in original)
            {
                string replacement = instruction.Calls(query) ? "PlayerInstantEffectEnemyAction"
                    : instruction.Calls(damage) ? "ApplyPlayerInstantEffectDamage" : null;
                if (replacement == null)
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                if (modifier != null) yield return new CodeInstruction(OpCodes.Ldfld, modifier);
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement));
            }
        }

        public static void PlayerInstantEffectEnemyAction(RoomHandler room, Vector2 position, float radius,
            Action<AIActor, float> action, InstantProjectileEffectModifier modifier)
        {
            Projectile projectile = modifier != null ? modifier.projectile : null;
            if (projectile == null)
            {
                if (room != null) room.ApplyActionToNearbyEnemies(position, radius, action);
                return;
            }
            PlayerProjectileNearbyEnemyAction(room, position, radius, action, projectile);
        }

        public static void ApplyPlayerInstantEffectDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps,
            InstantProjectileEffectModifier modifier)
        {
            EtgMultiplayerPlugin plugin = Instance;
            Projectile projectile = modifier != null ? modifier.projectile : null;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerInstantEffect, ref observation)) return;
            if (plugin != null && plugin.hosting && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer)
            {
                int previous = plugin.applyingEffectAttributionSlot;
                plugin.applyingEffectAttributionSlot = 0;
                try
                {
                    health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                        ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
                }
                finally { plugin.applyingEffectAttributionSlot = previous; }
                return;
            }
            health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
        }
    }
}
