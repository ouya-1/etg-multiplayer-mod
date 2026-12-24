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
        private const byte EnemyHitDevolver = 0x28;
        private DevolverScope devolverScope;
        private HealthHaver devolvingHealth;

        private sealed class DevolverHit
        {
            public int id;
            public byte[] packet;
            public HitTicket ticket;
            public List<Guid> targets;
            public List<FreezeHitAction> effects;
        }

        private sealed class DevolverScope
        {
            public Projectile projectile;
            public bool beam;
            public DevolverScope previous;
            public readonly List<DevolverHit> hits = new List<DevolverHit>();
        }

        private void InstallDevolverHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision"),
                prefix: new HarmonyMethod(typeof(DevolverCollisionHooks), "DevolverProjectilePrefix"),
                transpiler: new HarmonyMethod(typeof(DevolverCollisionHooks), "DevolverTranspiler"),
                finalizer: new HarmonyMethod(typeof(DevolverCollisionHooks), "Finalizer"));
            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), "FrameUpdate"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DevolverBeamPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DevolverScopeFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(DevolverModifier), "HandleHitEnemy"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DevolverTranspiler"));
            InstallFreezeHitHooks(harmony);
            InstallStunHitHooks(harmony);
            InstallHealthEffectHooks(harmony);
        }

        private object BeginDevolverScope(Projectile projectile, bool beam = false, bool collision = false)
        {
            if ((!IsClient && !hosting) || !sessionStarted || settlementPending || settlementFinalized
                || CheckpointLocalBlocked || projectile == null
                || projectile.Owner != GameManager.Instance.PrimaryPlayer) return null;
            bool capture = (collision && projectile.CanTransmogrify) || projectile.GetComponent<DevolverModifier>() != null
                || (!beam && projectile.PossibleSourceGun != null
                    && ((projectile.AppliesCharm && projectile.PossibleSourceGun.PickupObjectId == 200)
                        || (projectile.AppliesCheese && projectile.PossibleSourceGun.PickupObjectId == 626)))
                || projectile.AppliesFreeze || projectile.AppliesStun || projectile.AppliesPoison || projectile.AppliesFire
                || projectile.statusEffectsToApply.Exists(effect => effect is GameActorFreezeEffect
                    || (effect is GameActorHealthEffect && (effect.GetType() == typeof(GameActorHealthEffect)
                        || effect.GetType() == typeof(GameActorFireEffect))));
            if (!capture && beam)
                foreach (PassiveItem item in GameManager.Instance.PrimaryPlayer.passiveItems)
                {
                    BulletStatusEffectItem status = item as BulletStatusEffectItem;
                    ChaosBulletsItem chaos = item as ChaosBulletsItem;
                    if ((status != null && (status.AppliesFreeze || status.AppliesDamageOverTime || status.AppliesFire
                            || status.AppliesTransmog))
                        || (chaos != null && (chaos.FreezeModifierWeight > 0f
                            || chaos.PoisonModifierWeight > 0f || chaos.BurnModifierWeight > 0f
                            || chaos.TransmogrifyModifierWeight > 0f)))
                    {
                        capture = true;
                        break;
                    }
                }
            if (!capture) return null;
            DevolverScope scope = new DevolverScope { projectile = projectile, beam = beam, previous = devolverScope };
            devolverScope = scope;
            return scope;
        }

        private static class DevolverCollisionHooks
        {
            public static void DevolverProjectilePrefix(Projectile __instance, ref object __state)
            {
                if (Instance != null) __state = Instance.BeginDevolverScope(__instance, collision: true);
            }

            public static IEnumerable<CodeInstruction> DevolverTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
            {
                return EtgMultiplayerPlugin.DevolverTranspiler(instructions, original);
            }

            public static Exception Finalizer(object __state, Exception __exception)
            {
                DevolverScopeFinalizer(__state);
                return __exception;
            }
        }

        public static void DevolverBeamPrefix(BasicBeamController __instance, ref object __state)
        {
            if (Instance != null) __state = Instance.BeginDevolverScope(__instance.projectile, true);
        }

        public static void DevolverScopeFinalizer(object __state)
        {
            DevolverScope scope = __state as DevolverScope;
            EtgMultiplayerPlugin plugin = Instance;
            if (scope == null || plugin == null) return;
            plugin.devolverScope = scope.previous;
            plugin.FinishHeldHits(scope.hits, EnemyHitFreeze);
        }

        private bool ShouldHoldDevolverHit(int kind)
        {
            return devolverScope != null && (kind == 0 || kind == EnemyHitDevolver || kind == EnemyHitFreeze);
        }

        private bool HoldDevolverHit(int id, byte[] packet, HitTicket ticket)
        {
            if (!ShouldHoldDevolverHit(packet[6] & 0xFC)) return false;
            devolverScope.hits.Add(new DevolverHit { id = id, packet = packet, ticket = ticket });
            return true;
        }

        // Variable-size effects never borrow ordinary slot storage. Keep a ticket
        // even for a kind-zero capture which ends without any extension.
        private void FinishHeldHits(List<DevolverHit> hits, byte effectKind)
        {
            try
            {
                foreach (DevolverHit hit in hits)
                {
                    PendingEnemyHit owner;
                    if (!IsCurrentHit(hit.ticket, out owner) || !owner.held || owner.poolIndex >= 0
                        || !ActiveHit(owner)) continue;
                    byte[] inner = null;
                    if (hit.effects != null)
                    {
                        if (hit.effects.Count == 0 || hit.effects.Count > (WireProtocol.MaxInnerPayload - 32) / 20
                            || (effectKind != EnemyHitFreeze && hit.effects.Count != 1)
                            || (effectKind == EnemyHitWolf && hit.effects[0].kind != 8)
                            || (effectKind == EnemyHitNativePlayerExplosion && hit.effects[0].kind != 1)) continue;
                        inner = BuildFreezeHitPacket(hit, effectKind);
                    }
                    else if (hit.targets != null)
                    {
                        if (hit.targets.Count == 0 || hit.targets.Count > (WireProtocol.MaxInnerPayload - 32) / 16) continue;
                        inner = new byte[32 + 16 * hit.targets.Count];
                        Array.Copy(hit.packet, inner, 32);
                        inner[6] = (byte)((inner[6] & 3) | EnemyHitDevolver);
                        for (int index = 0; index < hit.targets.Count; index++)
                            Array.Copy(hit.targets[index].ToByteArray(), 0, inner, 32 + index * 16, 16);
                    }
                    byte[] wrapped = inner == null ? null : WrapWorldPacket(inner);
                    if (!IsCurrentHit(hit.ticket, out owner) || !owner.held || !ActiveHit(owner)
                        || (inner != null && wrapped == null)) continue;
                    if (wrapped != null) owner.packet = wrapped;
                    owner.held = false;
                    DispatchInitialHit(hit.ticket, false);
                }
            }
            finally
            {
                // Includes failed wraps and unprepared siblings after an exception.
                // Once finalized, a throwing transport must leave the retry live.
                foreach (DevolverHit hit in hits)
                {
                    PendingEnemyHit owner;
                    if (IsCurrentHit(hit.ticket, out owner) && owner.held) RetireIfCurrent(hit.ticket);
                }
            }
        }

        public static IEnumerable<CodeInstruction> DevolverTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            MethodInfo transform = AccessTools.Method(typeof(AIActor), "Transmogrify");
            // Projectile.OnRigidbodyCollision uses this; DevolverModifier.HandleHitEnemy receives the projectile.
            OpCode loadProjectile = original.DeclaringType == typeof(Projectile) ? OpCodes.Ldarg_0 : OpCodes.Ldarg_1;
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(transform))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction source = new CodeInstruction(loadProjectile);
                source.labels.AddRange(instruction.labels);
                source.blocks.AddRange(instruction.blocks);
                yield return source;
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "DevolverTransmogrify"));
            }
        }

        public static void DevolverTransmogrify(AIActor actor, AIActor target, GameObject effect, Projectile source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || plugin.devolverScope == null || plugin.devolverScope.projectile != source)
            {
                if (plugin != null && plugin.hosting && plugin.sessionStarted
                    && source.Owner == GameManager.Instance.PrimaryPlayer)
                    plugin.TransformDevolverEnemy(actor, target, effect, 0);
                else actor.Transmogrify(target, effect);
                return;
            }
            int id;
            EnemyState enemy;
            if (!plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != plugin.myFloor) return;
            DevolverHit hit = null;
            for (int index = plugin.devolverScope.hits.Count - 1; index >= 0; index--)
                if (plugin.devolverScope.hits[index].id == id)
                {
                    hit = plugin.devolverScope.hits[index];
                    break;
                }
            if (hit == null)
            {
                int before = plugin.devolverScope.hits.Count;
                plugin.QueueEnemyHit(id, enemy, 0f, Vector2.zero, CoreDamageTypes.None,
                    DamageCategory.Normal, false, null, false, EnemyHitDevolver);
                if (plugin.devolverScope.hits.Count == before) return;
                hit = plugin.devolverScope.hits[before];
            }
            if (hit.effects != null) hit.effects.Add(new FreezeHitAction { target = new Guid(target.EnemyGuid) });
            else
            {
                if (hit.targets == null) hit.targets = new List<Guid>();
                hit.targets.Add(new Guid(target.EnemyGuid));
            }
        }

        private static bool DevolverHitPacketValid(byte[] packet)
        {
            return packet.Length >= 48 && packet.Length <= WireProtocol.MaxInnerPayload
                && (packet.Length - 32) % 16 == 0;
        }

        private static string[] ReadDevolverTargets(byte[] packet)
        {
            if ((packet[6] & 0xFC) != EnemyHitDevolver) return null;
            string[] targets = new string[(packet.Length - 32) / 16];
            byte[] guid = new byte[16];
            for (int index = 0; index < targets.Length; index++)
            {
                Array.Copy(packet, 32 + index * 16, guid, 0, 16);
                targets[index] = new Guid(guid).ToString("N");
            }
            return targets;
        }

        private void ApplyRemoteDevolver(AIActor actor, string[] targets, int slot)
        {
            if (targets == null || actor.healthHaver.IsDead) return;
            foreach (string guid in targets)
            {
                AIActor target = EnemyDatabase.GetOrLoadByGuid(guid);
                if (target != null)
                    TransformDevolverEnemy(actor, target,
                        (GameObject)ResourceCache.Acquire("Global VFX/VFX_Item_Spawn_Poof"), slot);
            }
        }

        private void TransformDevolverEnemy(AIActor actor, AIActor target, GameObject effect, int slot)
        {
            HealthHaver previousHealth = devolvingHealth;
            int previous = BeginEffectAttributionScope(slot);
            try
            {
                devolvingHealth = actor.healthHaver;
                actor.Transmogrify(target, effect);
            }
            finally
            {
                EndEffectAttributionScope(previous);
                devolvingHealth = previousHealth;
            }
        }
    }
}
