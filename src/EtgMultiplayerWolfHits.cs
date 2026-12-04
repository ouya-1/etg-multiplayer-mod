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
        private const byte EnemyHitWolf = 0x30;
        private WolfHitScope wolfHitScope;

        private sealed class WolfHitScope
        {
            public AIActor actor;
            public WolfHitScope previous;
            public readonly List<DevolverHit> hits = new List<DevolverHit>();
        }

        private void InstallWolfHitHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(WolfCompanionAttackBehavior), "EndContinuousUpdate"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "WolfHitPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "WolfHitTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "WolfHitFinalizer"));
        }

        private static void WolfHitPrefix(AIActor ___m_aiActor, ref object __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.settlementPending || plugin.settlementFinalized || plugin.CheckpointLocalBlocked
                || ___m_aiActor.CompanionOwner == null
                || ___m_aiActor.CompanionOwner != GameManager.Instance.PrimaryPlayer) return;
            WolfHitScope scope = new WolfHitScope { actor = ___m_aiActor, previous = plugin.wolfHitScope };
            plugin.wolfHitScope = scope;
            __state = scope;
        }

        private static IEnumerable<CodeInstruction> WolfHitTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage");
            MethodInfo effect = AccessTools.Method(typeof(GameActor), "ApplyEffect");
            foreach (CodeInstruction instruction in instructions)
            {
                bool damageCall = instruction.Calls(damage);
                if (!damageCall && !instruction.Calls(effect))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_0);
                source.labels.AddRange(instruction.labels);
                source.blocks.AddRange(instruction.blocks);
                yield return source;
                yield return new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(BehaviorBase), "m_aiActor"));
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    damageCall ? "ApplyWolfDamage" : "ApplyWolfDebuff"));
            }
        }

        private static void ApplyWolfDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps, AIActor wolf)
        {
            EtgMultiplayerPlugin plugin = Instance;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.wolfHitScope != null
                && ReferenceEquals(plugin.wolfHitScope.actor, wolf)
                && wolf.CompanionOwner != null && wolf.CompanionOwner == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps, EnemyHitWolf, ref observation)) return;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && wolf.CompanionOwner != null && wolf.CompanionOwner == GameManager.Instance.PrimaryPlayer)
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

        private static void ApplyWolfDebuff(GameActor actor, GameActorEffect effect, float partial,
            Projectile sourceProjectile, AIActor wolf)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && wolf != null
                && wolf.CompanionOwner != null && wolf.CompanionOwner == GameManager.Instance.PrimaryPlayer
                && plugin.wolfHitScope == null) return;
            if (plugin != null && plugin.IsClient && plugin.wolfHitScope != null
                && ReferenceEquals(plugin.wolfHitScope.actor, wolf)
                && wolf.CompanionOwner != null && wolf.CompanionOwner == GameManager.Instance.PrimaryPlayer)
            {
                int id;
                EnemyState enemy;
                if (plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) && enemy.floor == plugin.myFloor)
                {
                    DevolverHit hit = null;
                    for (int index = plugin.wolfHitScope.hits.Count - 1; index >= 0; index--)
                        if (plugin.wolfHitScope.hits[index].id == id)
                        {
                            hit = plugin.wolfHitScope.hits[index];
                            break;
                        }
                    if (hit == null)
                    {
                        int before = plugin.wolfHitScope.hits.Count;
                        plugin.QueueEnemyHit(id, enemy, 0f, Vector2.zero, CoreDamageTypes.None,
                            DamageCategory.Normal, false, null, false, EnemyHitWolf);
                        if (plugin.wolfHitScope.hits.Count == before) return;
                        hit = plugin.wolfHitScope.hits[before];
                    }
                    hit.effects = new List<FreezeHitAction>
                    {
                        new FreezeHitAction { kind = 8, target = new Guid(wolf.EnemyGuid) }
                    };
                    return;
                }
            }
            actor.ApplyEffect(effect, partial, sourceProjectile);
        }

        private bool HoldWolfHit(int id, byte[] packet, PendingEnemyHit pending)
        {
            if (wolfHitScope == null || (packet[6] & 0xFC) != EnemyHitWolf) return false;
            wolfHitScope.hits.Add(new DevolverHit { id = id, packet = packet, pending = pending });
            return true;
        }

        private static void WolfHitFinalizer(object __state)
        {
            WolfHitScope scope = __state as WolfHitScope;
            if (scope == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            plugin.wolfHitScope = scope.previous;
            foreach (DevolverHit hit in scope.hits)
            {
                if (hit.effects != null) hit.pending.packet = plugin.WrapWorldPacket(BuildFreezeHitPacket(hit, EnemyHitWolf));
                plugin.SendTo(hit.pending.packet, plugin.manualPeer);
            }
        }

        private static AIActorDebuffEffect ResolveWolfDebuff(Guid companionGuid)
        {
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(companionGuid.ToString("N"));
            if (prefab == null || prefab.behaviorSpeculator == null) return null;
            foreach (AttackBehaviorBase behavior in prefab.behaviorSpeculator.AttackBehaviors)
            {
                WolfCompanionAttackBehavior wolf = behavior as WolfCompanionAttackBehavior;
                if (wolf != null) return wolf.EnemyDebuff;
            }
            return null;
        }
    }
}
