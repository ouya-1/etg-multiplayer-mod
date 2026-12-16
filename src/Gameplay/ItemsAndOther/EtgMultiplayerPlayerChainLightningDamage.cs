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
        private const byte EnemyHitNativePlayerChainLightning = 8;

        private void InstallPlayerChainLightningDamageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(ChainLightningModifier), "ApplyLinearDamage"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerChainLightningDamageTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PlayerChainLightningDamageTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            FieldInfo damagesPlayers = AccessTools.Field(typeof(ChainLightningModifier), "DamagesPlayers");
            MethodInfo engaged = AccessTools.PropertyGetter(typeof(AIActor), "HasBeenEngaged");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo readEngaged = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerChainLightningEnemyEngaged");
            MethodInfo applyDamage = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPlayerChainLightningDamage");
            bool enemyBranch = true;
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, damagesPlayers))
                    enemyBranch = false;
                MethodInfo replacement = enemyBranch && instruction.Calls(engaged) ? readEngaged
                    : enemyBranch && instruction.Calls(damage) ? applyDamage : null;
                if (replacement == null)
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
        }

        public static bool PlayerChainLightningEnemyEngaged(AIActor actor, ChainLightningModifier modifier)
        {
            EtgMultiplayerPlugin plugin = Instance;
            Projectile projectile = modifier.projectile;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer)
                for (Transform owner = actor.transform; owner != null; owner = owner.parent)
                {
                    NetworkEnemyReplica replica = owner.GetComponent<NetworkEnemyReplica>();
                    if (replica != null) return replica.engaged;
                }
            return actor.HasBeenEngaged;
        }

        public static void ApplyPlayerChainLightningDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps,
            ChainLightningModifier modifier)
        {
            EtgMultiplayerPlugin plugin = Instance;
            Projectile projectile = modifier.projectile;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerChainLightning, ref observation)) return;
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
