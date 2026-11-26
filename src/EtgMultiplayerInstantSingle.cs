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
        private const byte EnemyHitInstantSingle = 0x3C;

        private void InstallInstantSingleHooks(Harmony harmony)
        {
            HarmonyMethod adapter = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "InstantSingleTranspiler");
            harmony.Patch(AccessTools.Method(typeof(InstantDamageOneEnemyProjectile), "Move"), transpiler: adapter);
            harmony.Patch(AccessTools.Method(typeof(InstantDamageOneEnemyProjectile), "ProcessEnemy"), transpiler: adapter);
        }

        public static IEnumerable<CodeInstruction> InstantSingleTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo targets = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies", new[] { typeof(RoomHandler.ActiveEnemyType) });
            MethodInfo active = AccessTools.PropertyGetter(typeof(Behaviour), "isActiveAndEnabled");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new[] { typeof(float), typeof(Vector2),
                typeof(string), typeof(CoreDamageTypes), typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo knockback = AccessTools.Method(typeof(Projectile), "HandleKnockback");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(knockback))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstantSingleKnockback");
                    yield return instruction;
                    continue;
                }
                string replacement = instruction.Calls(targets) ? "PlayerProjectileRoomTargets"
                    : instruction.Calls(active) ? "InstantSingleTargetActive"
                    : instruction.Calls(damage) ? "InstantSingleDamage" : null;
                if (replacement == null) { yield return instruction; continue; }
                CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_0);
                source.labels.AddRange(instruction.labels); source.blocks.AddRange(instruction.blocks);
                yield return source;
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement));
            }
        }

        public static bool InstantSingleTargetActive(Behaviour actor, InstantDamageOneEnemyProjectile source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient && source.Owner is PlayerController
                && source.Owner == GameManager.Instance.PrimaryPlayer && IsNetworkEnemyReplica(actor))
                return actor.gameObject.activeInHierarchy;
            return actor.isActiveAndEnabled;
        }

        public static void InstantSingleDamage(HealthHaver health, float damage, Vector2 direction, string sourceName,
            CoreDamageTypes types, DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps,
            InstantDamageOneEnemyProjectile source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient && source.Owner is PlayerController
                && source.Owner == GameManager.Instance.PrimaryPlayer)
            {
                AIActor target = health.aiActor;
                Vector2 impulse = source.HasFixedKnockbackDirection ? BraveMathCollege.DegreesToVector(source.FixedKnockbackDirection)
                    : (target.CenterPosition - source.Owner.CenterPosition).normalized;
                KnockbackDoer knockback = target.knockbackDoer;
                float force = !Projectile.s_delayPlayerDamage && knockback != null
                    ? source.baseData.force * knockback.deathMultiplier : 0f;
                object observation = null;
                if (!plugin.BeforeEnemyDamage(health, damage, impulse, sourceName, types, category, ignoreFrames, collider,
                    ignoreCaps, EnemyHitInstantSingle, ref observation, force)) return;
            }
            health.ApplyDamage(damage, direction, sourceName, types, category, ignoreFrames, collider, ignoreCaps);
        }

        public static void InstantSingleKnockback(Projectile source, SpeculativeRigidbody body, PlayerController player,
            bool killedTarget, bool alreadyPlayerDelayed)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient && player == GameManager.Instance.PrimaryPlayer
                && IsNetworkEnemyReplica(body)) return;
            source.HandleKnockback(body, player, killedTarget, alreadyPlayerDelayed);
        }
    }
}
